using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenCAD2D.Share;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit22 findings in Settings, Security and Share
    /// (rows #4, #5, #24, #25, #26, #27, #28, #29, #30, #31, #41, #42, #43, #44).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Audit22SettingsSecurityShareTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "oc2d-a22set-" + Guid.NewGuid().ToString("N"));

        public Audit22SettingsSecurityShareTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            DeleteTreeSafe(_root);
        }

        private static void DeleteTreeSafe(string folder)
        {
            try
            {
                string longFolder = CadPaths.ToExtendedPath(folder);

                if (!Directory.Exists(longFolder))
                {
                    return;
                }

                var info = new DirectoryInfo(longFolder);

                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    Directory.Delete(longFolder, false);
                    return;
                }

                foreach (string sub in Directory.GetDirectories(longFolder))
                {
                    DeleteTreeSafe(sub);
                }

                foreach (string file in Directory.GetFiles(longFolder))
                {
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                    }
                    catch { }
                }

                try
                {
                    File.SetAttributes(longFolder, FileAttributes.Normal);
                    Directory.Delete(longFolder, false);
                }
                catch { }
            }
            catch { }
        }

        private static bool TryCreateJunction(string linkPath, string targetPath)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c mklink /J \"" + linkPath + "\" \"" + targetPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using (Process process = Process.Start(psi))
            {
                process.WaitForExit(10000);
                return process.ExitCode == 0;
            }
        }

        #region Row #4 — Deeply nested JSON depth limit

        [Fact]
        public void Row04_DeeplyNestedJson_IsRejectedWithoutOverflowInIsWholeLoadFromJsonAndPeek()
        {
            // Use depth 200 (safe from crashing testhost before the fix, well above the 64-level cap).
            const int depth = 200;
            var sb = new StringBuilder();

            for (int i = 0; i < depth; i++)
            {
                sb.Append("{\"a\":");
            }

            sb.Append("1");
            sb.Append('}', depth);
            string deep = sb.ToString();
            byte[] bytes = Encoding.UTF8.GetBytes(deep);

            Assert.False(CadSettingsFile.IsWhole(bytes));

            string path = Path.Combine(_root, "deep.json");
            File.WriteAllBytes(path, bytes);

            GlobalSettings loaded = GlobalSettings.Load(path);
            Assert.True(loaded.DidNotParse);
            Assert.True(File.Exists(path + ".bad"));

            Assert.Null(GlobalSettings.PeekMainWindow(path));
            Assert.Throws<FormatException>(() => GlobalSettings.FromJson(deep));

            // Extreme nesting (10,000 levels) is rejected without overflowing the stack.
            string extreme = new string('[', 10000) + new string(']', 10000);
            byte[] extremeBytes = Encoding.UTF8.GetBytes(extreme);
            Assert.False(CadSettingsFile.IsWhole(extremeBytes));
            string extremePath = Path.Combine(_root, "extreme.json");
            File.WriteAllBytes(extremePath, extremeBytes);
            Assert.True(GlobalSettings.Load(extremePath).DidNotParse);
            Assert.Null(GlobalSettings.PeekMainWindow(extremePath));
            Assert.Throws<FormatException>(() => GlobalSettings.FromJson(extreme));
        }

        #endregion

        #region Row #5 — WithLockCore must not retry exceptions thrown by work()

        [Fact]
        public void Row05_WithLock_DoesNotRetryIOExceptionOrUnauthorizedAccessFromWork()
        {
            string path = Path.Combine(_root, "work-fail.json");
            File.WriteAllText(path, "{}");

            int ioCalls = 0;
            Assert.Throws<IOException>(() => CadSettingsFile.WithLock(path, () =>
                {
                    ioCalls++;
                    throw new IOException("disk full");
                }));
            Assert.Equal(1, ioCalls);

            int authCalls = 0;
            Assert.Throws<UnauthorizedAccessException>(() => CadSettingsFile.WithLock(path, () =>
                {
                    authCalls++;
                    throw new UnauthorizedAccessException("target is read-only");
                }));
            Assert.Equal(1, authCalls);
        }

        #endregion

        #region Row #24 — ShareInstaller concurrency, cumulative zip limits, and reparse points

        private sealed class DelegateHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;

            public DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
            {
                _send = send;
            }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken
            ) => _send(request, cancellationToken);
        }

        private static ShareTool MakeShareTool(
            string slug,
            string version,
            params (string name, long size, string sha)[] files
        )
        {
            string filesJson = string.Join(
                ",",
                files.Select(f =>
                    "{\"name\":\""
                    + f.name
                    + "\",\"size\":"
                    + f.size
                    + ",\"sha256\":\""
                    + f.sha
                    + "\",\"url\":\"https://opencad2d.com/api/files/"
                    + f.name
                    + "\"}"
                )
            );
            string json =
                "{\"slug\":\""
                + slug
                + "\",\"name\":\""
                + slug
                + "\",\"kind\":\"lisp\",\"version\":{\"number\":\""
                + version
                + "\"},\"files\":["
                + filesJson
                + "]}";
            return ShareTool.Parse(json, ShareLink.Site, slug);
        }

        private static byte[] MakeZip(params (string name, byte[] data)[] entries)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
                {
                    foreach ((string name, byte[] data) in entries)
                    {
                        ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);

                        using (Stream s = entry.Open())
                        {
                            s.Write(data, 0, data.Length);
                        }
                    }
                }

                return ms.ToArray();
            }
        }

        [Fact]
        public async Task Row24_ShareInstaller_ConcurrentInstallsToSameFolder_SerializeCleanly()
        {
            string toolFolder = Path.Combine(_root, "tool-concurrent");
            string staging = Path.Combine(_root, ".stage");
            byte[] v1Bytes = Encoding.UTF8.GetBytes("(princ \"v1\")\n");
            byte[] v2Bytes = Encoding.UTF8.GetBytes("(princ \"v2\")\n");
            string sha1 = ShareClient.Sha256Of(v1Bytes);
            string sha2 = ShareClient.Sha256Of(v2Bytes);
            ShareTool tool1 = MakeShareTool("stairs", "1.0", ("stairs.lsp", v1Bytes.Length, sha1));
            ShareTool tool2 = MakeShareTool("stairs", "2.0", ("stairs.lsp", v2Bytes.Length, sha2));

            // Pre-install once so Swap exercises the old->aside + ready->folder path.
            using (
                var http = new HttpClient(
                    new DelegateHandler(
                        (req, ct) =>
                        {
                            byte[] body = req.RequestUri.AbsolutePath.EndsWith("v2.lsp", StringComparison.Ordinal)
                                ? v2Bytes
                                : v1Bytes;
                            return Task.FromResult(
                                new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                            );
                        }
                    )
                )
            )
            {
                var client = new ShareClient(http);
                ShareTool tool2b = MakeShareTool("stairs", "2.0", ("v2.lsp", v2Bytes.Length, sha2));
                await ShareInstaller.InstallAsync(client, tool1, toolFolder, staging);

                // Run 8 overlapping installs targeting the same toolFolder simultaneously.
                Task<ShareInstalled>[] runs = Enumerable
                    .Range(0, 8)
                    .Select(i =>
                        Task.Run(() =>
                            ShareInstaller.InstallAsync(client, (i % 2 == 0) ? tool1 : tool2b, toolFolder, staging)
                        )
                    )
                    .ToArray();

                await Task.WhenAll(runs);
            }

            Assert.True(
                File.Exists(Path.Combine(toolFolder, "stairs.lsp")) || File.Exists(Path.Combine(toolFolder, "v2.lsp"))
            );
            Assert.Empty(Directory.GetFiles(toolFolder, "*.local-*"));
        }

        [Fact]
        public async Task Row24_ShareInstaller_EnforcesCumulativeUnpackedSizeAndEntryCountAcrossZips()
        {
            string toolFolder = Path.Combine(_root, "tool-zip-limits");
            string staging = Path.Combine(_root, ".stage-zip");

            // 1) Two zips each unpacking to 40 MB -> 80 MB cumulative > 64 MB limit.
            byte[] fortyMb = new byte[40 * 1024 * 1024];
            for (int i = 0; i < fortyMb.Length; i++)
            {
                fortyMb[i] = (byte)' ';
            }

            byte[] zip1 = MakeZip(("part1.txt", fortyMb));
            byte[] zip2 = MakeZip(("part2.txt", fortyMb));
            string sha1 = ShareClient.Sha256Of(zip1);
            string sha2 = ShareClient.Sha256Of(zip2);
            ShareTool bigTool = MakeShareTool("big", "1.0", ("a.zip", zip1.Length, sha1), ("b.zip", zip2.Length, sha2));

            using (
                var http = new HttpClient(
                    new DelegateHandler(
                        (req, ct) =>
                        {
                            byte[] body = req.RequestUri.AbsolutePath.EndsWith("a.zip", StringComparison.Ordinal)
                                ? zip1
                                : zip2;
                            return Task.FromResult(
                                new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                            );
                        }
                    )
                )
            )
            {
                var client = new ShareClient(http);
                await Assert.ThrowsAsync<ShareException>(() =>
                    ShareInstaller.InstallAsync(client, bigTool, toolFolder, staging)
                );
            }

            // 2) A zip with > 2000 tiny entries is rejected.
            (string, byte[])[] manyEntries = Enumerable
                .Range(0, 2100)
                .Select(i => ("f" + i + ".txt", Array.Empty<byte>()))
                .ToArray();
            byte[] manyZip = MakeZip(manyEntries);
            string manySha = ShareClient.Sha256Of(manyZip);
            ShareTool manyTool = MakeShareTool("many", "1.0", ("many.zip", manyZip.Length, manySha));

            using (
                var http = new HttpClient(
                    new DelegateHandler(
                        (req, ct) =>
                            Task.FromResult(
                                new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(manyZip) }
                            )
                    )
                )
            )
            {
                var client = new ShareClient(http);
                await Assert.ThrowsAsync<ShareException>(() =>
                    ShareInstaller.InstallAsync(client, manyTool, toolFolder, staging)
                );
            }
        }

        [Fact]
        public async Task Row24_ShareInstaller_CarryOverSkipsDirectoryJunctionAndPreservesTarget()
        {
            string outside = Path.Combine(_root, "outside-secret");
            Directory.CreateDirectory(outside);
            string secretFile = Path.Combine(outside, "secret.txt");
            File.WriteAllText(secretFile, "do-not-copy-or-delete");

            string toolFolder = Path.Combine(_root, "tool-junction");
            Directory.CreateDirectory(toolFolder);
            string junction = Path.Combine(toolFolder, "linked");
            Assert.True(TryCreateJunction(junction, outside));

            byte[] code = Encoding.UTF8.GetBytes("(princ)\n");
            string sha = ShareClient.Sha256Of(code);
            ShareTool tool = MakeShareTool("jtool", "1.0", ("jtool.lsp", code.Length, sha));

            using (
                var http = new HttpClient(
                    new DelegateHandler(
                        (req, ct) =>
                            Task.FromResult(
                                new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(code) }
                            )
                    )
                )
            )
            {
                var client = new ShareClient(http);
                await ShareInstaller.InstallAsync(client, tool, toolFolder, Path.Combine(_root, ".stage-j"));
            }

            Assert.False(File.Exists(Path.Combine(toolFolder, "linked", "secret.txt")));
            Assert.True(File.Exists(secretFile));
            Assert.Equal("do-not-copy-or-delete", File.ReadAllText(secretFile));
        }

        #endregion

        #region Row #25 — XML 1.0 forbidden control chars in GlobalSettings

        [Fact]
        public void Row25_GlobalSettings_RoundTripsXmlForbiddenControlCharactersWithoutResetOrCrash()
        {
            string path = Path.Combine(_root, "ctrl.json");
            var settings = new GlobalSettings { UiFont = "Consolas" };
            settings.SetLispEnvironment(new[] { new KeyValuePair<string, string>("CTRL", "a\u0001b\u0007c\u001fd") });
            settings.Save(path);

            GlobalSettings loaded = GlobalSettings.Load(path);
            Assert.False(loaded.DidNotParse);
            Assert.False(File.Exists(path + ".bad"));
            Assert.Equal("Consolas", loaded.UiFont);
            Assert.Equal("a\u0001b\u0007c\u001fd", loaded.LispEnvironment["CTRL"]);

            // SaveChanged and WithChangesAppliedTo must not throw XmlException/ArgumentException.
            string baseline = loaded.ToJson();
            loaded.Grid = !loaded.Grid;
            loaded.SaveChanged(path);

            GlobalSettings target = GlobalSettings.Load(path);
            GlobalSettings merged = loaded.WithChangesAppliedTo(baseline, target);
            Assert.Equal("a\u0001b\u0007c\u001fd", merged.LispEnvironment["CTRL"]);
        }

        #endregion

        #region Row #26 — IsFullyQualifiedPath validation

        [Theory]
        [InlineData(@"Ä:\temp")]
        [InlineData(@"\\?\rel")]
        [InlineData(@"\\?\UNC\srv")]
        [InlineData(@"\\.\PhysicalDrive0")]
        [InlineData(@"\\.\CON")]
        [InlineData(@"\\ \ ")]
        [InlineData(@"\\server\   \sub")]
        public void Row26_IsFullyQualifiedPath_RejectsNonAsciiDriveMalformedExtendedDeviceAndBlankUnc(string path)
        {
            Assert.False(CadSettingsFile.IsFullyQualifiedPath(path));
        }

        [Theory]
        [InlineData(@"C:\temp")]
        [InlineData(@"D:/tools/sub")]
        [InlineData(@"\\server\share")]
        [InlineData(@"\\server\share\sub")]
        [InlineData(@"\\?\C:\temp")]
        [InlineData(@"\\?\UNC\server\share\dir")]
        public void Row26_IsFullyQualifiedPath_AcceptsValidDriveUncAndExtendedPaths(string path)
        {
            Assert.True(CadSettingsFile.IsFullyQualifiedPath(path));
        }

        #endregion

        #region Row #27 — LongIfNeeded for 248-char folders, Replacing, KeepAside, and \\.\ paths

        [Fact]
        public void Row27_LongIfNeeded_HandlesDevicePrefixAndLongFolderSaveReplaceAndKeepAside()
        {
            // \\.\C:\... over 260 chars must NOT become \\?\UNC\.\C:\...
            string longDevice = @"\\.\C:\" + new string('a', 260) + @"\settings.json";
            string extended = CadSettingsFile.LongIfNeeded(longDevice);
            Assert.StartsWith(@"\\?\C:\", extended, StringComparison.Ordinal);
            Assert.DoesNotContain(@"UNC\.\", extended, StringComparison.Ordinal);

            // Folder >= 248 chars (and file > 260 chars) on net48: Save, Load, and KeepAside all succeed.
            string dir = _root;
            while (dir.Length < 252)
            {
                dir = Path.Combine(dir, "longdir_1234567890_abcdefghij");
            }

            string file = Path.Combine(dir, "settings.json");
            Assert.True(dir.Length >= 248);
            Assert.True(file.Length >= 260);

            var settings = new GlobalSettings { UiFont = "LongPathFont" };
            settings.Save(file);

            GlobalSettings loaded = GlobalSettings.Load(file);
            Assert.False(loaded.DidNotParse);
            Assert.Equal("LongPathFont", loaded.UiFont);

            // KeepAside on a long path must create the .bad file without failing.
            string longFile = CadSettingsFile.LongIfNeeded(file);
            File.WriteAllText(longFile, "{broken");
            CadSettingsFile.KeepAside(file);
            Assert.True(File.Exists(CadSettingsFile.LongIfNeeded(file + ".bad")));
        }

        #endregion

        #region Row #28 — IsWhole negative depth / null and non-object JSON roots

        [Fact]
        public void Row28_IsWhole_RejectsNullNegativeDepthAndTrailingBraces()
        {
            Assert.False(CadSettingsFile.IsWhole(null));
            Assert.False(CadSettingsFile.IsWhole(Encoding.UTF8.GetBytes("}{")));
            Assert.False(CadSettingsFile.IsWhole(Encoding.UTF8.GetBytes("{\"appearance\":{\"grid\":true}}}{")));
            Assert.False(CadSettingsFile.IsWhole(Encoding.UTF8.GetBytes("{\"a\":1}{\"b\":2}")));
        }

        [Theory]
        [InlineData("null")]
        [InlineData("123")]
        [InlineData("true")]
        [InlineData("\"abc\"")]
        [InlineData("[]")]
        public void Row28_GlobalSettingsLoad_RejectsNonObjectRootAndKeepsBadCopy(string json)
        {
            string path = Path.Combine(_root, "non-object-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, json);

            GlobalSettings loaded = GlobalSettings.Load(path);

            Assert.True(loaded.DidNotParse);
            Assert.True(File.Exists(path + ".bad"));
        }

        #endregion

        #region Row #29 — Lock split-brain on delete-pending and parent directory junction

        [Fact]
        public async Task Row29_WithLock_DeletePendingBeyond150ms_DoesNotFallBackToNamedMutexAndSplitBrain()
        {
            string path = Path.Combine(_root, "splitbrain.json");
            File.WriteAllText(path, "{}");
            string lockPath = path + ".lock";

            // Create lockPath with DeleteOnClose while holding a FILE_SHARE_DELETE handle, then close the
            // DeleteOnClose handle so lockPath enters Windows delete-pending state until releaseAvHandle fires.
            using (var deletePendingReady = new ManualResetEventSlim(false))
            using (var releaseAvHandle = new ManualResetEventSlim(false))
            using (var avHandleClosed = new ManualResetEventSlim(false))
            using (var releaseB = new ManualResetEventSlim(false))
            using (var cStarting = new ManualResetEventSlim(false))
            using (var cEnteredWork = new ManualResetEventSlim(false))
            {
                var bEnteredWork = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                int inWork = 0;
                int maxConcurrent = 0;
                int denialCalls = 0;

                Task holder = OwnThread.Run(() =>
                {
                    try
                    {
                        FileStream creator = new FileStream(
                            lockPath,
                            FileMode.OpenOrCreate,
                            FileAccess.ReadWrite,
                            FileShare.ReadWrite | FileShare.Delete,
                            1,
                            FileOptions.DeleteOnClose
                        );
                        using (
                            var avHandle = new FileStream(
                                lockPath,
                                FileMode.Open,
                                FileAccess.Read,
                                FileShare.ReadWrite | FileShare.Delete
                            )
                        )
                        {
                            creator.Dispose(); // lockPath is now delete-pending until avHandle closes!
                            deletePendingReady.Set();
                            Assert.True(releaseAvHandle.Wait(30000));
                        }
                    }
                    finally
                    {
                        avHandleClosed.Set();
                    }
                });

                Assert.True(deletePendingReady.Wait(30000));

                Task taskB = OwnThread.Run(() =>
                {
                    CadSettingsFile.WithLockCore(
                        path,
                        () =>
                        {
                            int cur = Interlocked.Increment(ref inWork);
                            if (cur > Volatile.Read(ref maxConcurrent))
                            {
                                Interlocked.Exchange(ref maxConcurrent, cur);
                            }

                            bEnteredWork.TrySetResult(true);
                            Assert.True(releaseB.Wait(30000));
                            Interlocked.Decrement(ref inWork);
                        },
                        openLock: null,
                        elapsedMilliseconds: () =>
                        {
                            int call = Interlocked.Increment(ref denialCalls);

                            if (call == 1)
                            {
                                return 0;
                            }

                            if (call == 2)
                            {
                                // Past the 150 ms short retry window: WithLockCore must probe CanCreateSiblingFile and
                                // keep retrying lockPath instead of falling back to WithNamedMutex.
                                return 200;
                            }

                            // Reached only when WithLockCore retried past 150 ms; release the delete-pending handle now.
                            releaseAvHandle.Set();
                            Assert.True(avHandleClosed.Wait(30000));
                            return 210;
                        }
                    );
                });

                try
                {
                    // If WithLockCore wrongly fell back to WithNamedMutex on denial #2, taskB enters work() before
                    // releaseAvHandle is set, so unblock holder once B is inside work() so C can race for .lock.
                    Task enteredOrFailed = await Task.WhenAny(bEnteredWork.Task, taskB, Task.Delay(30000));
                    if (enteredOrFailed == taskB)
                    {
                        await taskB;
                    }

                    Assert.Same(bEnteredWork.Task, enteredOrFailed);
                    releaseAvHandle.Set();
                    await holder;

                    Task taskC = OwnThread.Run(() =>
                    {
                        cStarting.Set();
                        CadSettingsFile.WithLock(path, () =>
                        {
                            int cur = Interlocked.Increment(ref inWork);
                            if (cur > Volatile.Read(ref maxConcurrent))
                            {
                                Interlocked.Exchange(ref maxConcurrent, cur);
                            }

                            cEnteredWork.Set();
                            Interlocked.Decrement(ref inWork);
                        });
                    });

                    Assert.True(cStarting.Wait(30000));

                    // Give C a brief chance to enter concurrently if B only held the named mutex instead of .lock.
                    cEnteredWork.Wait(100);
                    releaseB.Set();
                    await Task.WhenAll(taskB, taskC);
                }
                finally
                {
                    releaseAvHandle.Set();
                    releaseB.Set();
                }

                Assert.Equal(1, maxConcurrent);
            }
        }

        [Fact]
        public void Row29_FallbackMutexNameAndIsLeftAlone_ResolveParentDirectoryJunction()
        {
            string realDir = Path.Combine(_root, "real-dir");
            string linkDir = Path.Combine(_root, "link-dir");
            Directory.CreateDirectory(realDir);
            Assert.True(TryCreateJunction(linkDir, realDir));

            string realFile = Path.Combine(realDir, "settings.json");
            string linkFile = Path.Combine(linkDir, "settings.json");
            File.WriteAllText(realFile, "{}");

            Assert.Equal(CadSettingsFile.FallbackMutexName(realFile), CadSettingsFile.FallbackMutexName(linkFile));
            Assert.True(CadSettingsFile.IsLeftAlone(linkFile, realFile));
            Assert.True(CadSettingsFile.IsLeftAlone(realFile, linkFile));
        }

        #endregion

        #region Row #30 — CadSupportFolders.FolderOfCodeBase and ProgramFolderOf fallbacks

        [Fact]
        public void Row30_FolderOfCodeBaseAndProgramFolderOf_HandleLocalhostSingleFileAndLongPath()
        {
            string folder = CadSupportFolders.FolderOfCodeBase("file://localhost/C:/App/OpenCAD2D.Core.dll");
            Assert.Equal(@"C:\App", folder);

            // .NET 8 single-file: CodeBase throws NotSupportedException -> falls back to Location.
            string fallbackDir = Path.Combine(_root, "loc-fallback");
            Directory.CreateDirectory(fallbackDir);
            string fromLocation = CadSupportFolders.ProgramFolderOf(
                () => throw new NotSupportedException("single-file"),
                () => Path.Combine(fallbackDir, "OpenCAD2D.Core.dll")
            );
            Assert.Equal(fallbackDir, fromLocation);

            // PathTooLongException must return null instead of poisoning Lazy<CadSupportFolders>.
            string onTooLong = CadSupportFolders.ProgramFolderOf(
                () => throw new PathTooLongException("too long"),
                () => throw new PathTooLongException("too long")
            );
            Assert.Null(onTooLong);
        }

        #endregion

        #region Row #41 — CadLoadSecurity.ProgramFolder matches CadSupportFolders.Default.ProgramFolder

        private sealed class HostedDomainProbe : MarshalByRefObject
        {
            public string[] Probe(string coreDllPath, string geometryHelperDllPath)
            {
                AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
                {
                    string name = new AssemblyName(args.Name).Name;

                    if (string.Equals(name, "GeometryHelper", StringComparison.OrdinalIgnoreCase))
                    {
                        return Assembly.LoadFrom(geometryHelperDllPath);
                    }

                    string candidate = Path.Combine(Path.GetDirectoryName(coreDllPath), name + ".dll");
                    return File.Exists(candidate) ? Assembly.LoadFrom(candidate) : null;
                };

                Assembly core = Assembly.LoadFrom(coreDllPath);
                Type supportType = core.GetType("OpenCAD2D.CadSupportFolders", throwOnError: true);
                object defaultSupport = supportType.GetProperty("Default").GetValue(null);
                string supportFolder = (string)supportType.GetProperty("ProgramFolder").GetValue(defaultSupport);

                Type secType = core.GetType("OpenCAD2D.CadLoadSecurity", throwOnError: true);
                string secProgram = (string)secType.GetProperty("ProgramFolder").GetValue(null);
                object sec = Activator.CreateInstance(secType);
                string sampleLisp = Path.Combine(supportFolder, "Lisps", "DrawingInfo.lsp");
                bool trusted = (bool)secType.GetMethod("IsTrusted").Invoke(sec, new object[] { sampleLisp });

                return new[] { supportFolder, secProgram, trusted ? "true" : "false" };
            }
        }

        [Fact]
        public void Row41_CadLoadSecurityProgramFolder_MatchesDllFolderWhenHostBaseDirectoryDiffers()
        {
            string hostBase = Path.Combine(_root, "host-base");
            Directory.CreateDirectory(hostBase);
            string coreDll = typeof(CadLoadSecurity).Assembly.Location;
            string ghDll = typeof(GeometryHelper.GeometryHelperLog).Assembly.Location;

            var setup = new AppDomainSetup { ApplicationBase = hostBase };
            AppDomain domain = AppDomain.CreateDomain("a22-row41-probe", null, setup);

            try
            {
                var probe = (HostedDomainProbe)
                    domain.CreateInstanceFromAndUnwrap(
                        typeof(HostedDomainProbe).Assembly.Location,
                        typeof(HostedDomainProbe).FullName
                    );
                string[] result = probe.Probe(coreDll, ghDll);

                Assert.Equal(result[0], result[1], StringComparer.OrdinalIgnoreCase);
                Assert.Equal("true", result[2]);
            }
            finally
            {
                AppDomain.Unload(domain);
            }
        }

        #endregion

        #region Row #42 — ShareInstaller and ShareCopy drive-root handling

        [Fact]
        public async Task Row42_ShareInstallerAndManifest_DoNotTurnDriveRootIntoDriveRelativePath()
        {
            Assert.Equal(@"C:\", ShareInstaller.NormalizeFolder(@"C:\"));
            Assert.True(ShareManifest.IsSafeRelativePath("a.lsp", @"C:\", @"C:\"));

            byte[] code = Encoding.UTF8.GetBytes("(princ)\n");
            string sha = ShareClient.Sha256Of(code);
            ShareTool tool = MakeShareTool("roottool", "1.0", ("a.lsp", code.Length, sha));
            string driveRoot = Path.GetPathRoot(_root);
            string strayStage = Path.Combine(Directory.GetCurrentDirectory(), ShareInstaller.StageFolder);
            bool hadStrayStage = Directory.Exists(strayStage);

            try
            {
                using (
                    var http = new HttpClient(
                        new DelegateHandler(
                            (req, ct) =>
                                Task.FromResult(
                                    new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(code) }
                                )
                        )
                    )
                )
                using (var cts = new CancellationTokenSource())
                {
                    cts.Cancel();
                    var client = new ShareClient(http);

                    // Record the exception first so the drive-relative staging check runs even if a different exception is thrown.
                    Exception caught = await Record.ExceptionAsync(() =>
                        ShareInstaller.InstallAsync(client, tool, driveRoot, Path.Combine(_root, ".stage-r"), cts.Token)
                    );
                    bool createdStrayStage = !hadStrayStage && Directory.Exists(strayStage);
                    Assert.False(
                        createdStrayStage,
                        "A drive root must not turn into a drive-relative path that stages in CWD."
                    );
                    ShareException ex = Assert.IsType<ShareException>(caught);
                    Assert.Contains(driveRoot, ex.Message, StringComparison.OrdinalIgnoreCase);
                }
            }
            finally
            {
                if (!hadStrayStage && Directory.Exists(strayStage))
                {
                    DeleteTreeSafe(strayStage);
                }
            }
        }

        #endregion

        #region Row #43 — CadTemplate.Find template folder precedence and dotted names

        [Fact]
        public void Row43_TemplateFind_ChecksTemplateFolderBeforeCwdAndAppendsDwtForDottedNames()
        {
            string templates = Path.Combine(_root, "templates");
            Directory.CreateDirectory(templates);

            // 1) Dotted name "v1.2" resolves "v1.2.dwt" in template folder.
            string dotted = Path.Combine(templates, "v1.2.dwt");
            File.WriteAllText(dotted, "x");
            Assert.Equal(dotted, CadTemplate.Find("v1.2", templates));

            // 2) Bare name prefers template folder over CWD (matching DrawingTemplates/README.txt).
            string uniqueName = "plan_a22_row43_" + Guid.NewGuid().ToString("N");
            string inTemplates = Path.Combine(templates, uniqueName + ".dwt");
            File.WriteAllText(inTemplates, "from-templates");

            string cwdDir = Path.Combine(_root, "cwd");
            Directory.CreateDirectory(cwdDir);
            File.WriteAllText(Path.Combine(cwdDir, uniqueName + ".dwt"), "from-cwd");
            string prevCwd = Environment.CurrentDirectory;

            try
            {
                Environment.CurrentDirectory = cwdDir;
                Assert.Equal(inTemplates, CadTemplate.Find(uniqueName, templates));
            }
            finally
            {
                Environment.CurrentDirectory = prevCwd;
            }
        }

        #endregion

        #region Row #44 — GlobalSettings snaps null, commandUses array, TryParseHex, MergeChanged case-insensitivity

        [Fact]
        public void Row44_GlobalSettings_EdgeCasesSnapsNullCommandUsesArrayTryParseHexAndMergeChanged()
        {
            // (1) "snaps": null keeps default snaps instead of turning all snaps off; "commandUses": [5] creates no fake "ITEM" key.
            GlobalSettings defaults = new GlobalSettings();
            GlobalSettings fromNullSnaps = GlobalSettings.FromJson("{\"canvas\":{\"snaps\":null},\"commandUses\":[5]}");
            Assert.Equal(defaults.Snaps, fromNullSnaps.Snaps);
            Assert.Empty(fromNullSnaps.CommandUses);

            // (2) TryParseHex rejects multiple '#' and internal spaces.
            Assert.False(GlobalSettings.TryParseHex("###FFFFFF", out _));
            Assert.False(GlobalSettings.TryParseHex("# 12345", out _));
            Assert.True(GlobalSettings.TryParseHex("#1A2b3C", out int rgb));
            Assert.Equal(0x1A2B3C, rgb);

            // (4) MergeChanged compares case-insensitive dictionary keys without losing another instance's edit.
            string path = Path.Combine(_root, "merge-case.json");
            var initial = new GlobalSettings();
            initial.SetLispEnvironment(new[] { new KeyValuePair<string, string>("Foo", "1") });
            initial.Save(path);

            GlobalSettings instanceA = GlobalSettings.Load(path);
            GlobalSettings instanceB = GlobalSettings.Load(path);

            // Instance B updates "Foo" -> "2" and saves.
            instanceB.SetLispEnvironment(new[] { new KeyValuePair<string, string>("Foo", "2") });
            instanceB.SaveChanged(path);

            // Instance A only changes key casing to "foo" with unchanged value "1" (and changes another setting).
            instanceA.SetLispEnvironment(new[] { new KeyValuePair<string, string>("foo", "1") });
            instanceA.Grid = !instanceA.Grid;
            instanceA.SaveChanged(path);

            GlobalSettings reloaded = GlobalSettings.Load(path);
            Assert.Equal("2", reloaded.LispEnvironment["Foo"]);
        }

        #endregion

        #region Round 2 — Lenient settings values, per-entry map resilience, stale read-only lock, async Share lock timeout

        [Fact]
        public void Round2_GlobalSettings_ReadsLenientScalarSpellingsAndKeepsGoodMapEntries()
        {
            string json =
                "{"
                + "\"canvas\":{\"aperturePixels\":\"12\",\"snaps\":null},"
                + "\"fonts\":{\"fontMap\":5,\"substitutions\":{\"romans.shx\":\"isocp.shx\",\"bad\":null,\"nested\":{\"x\":1}}},"
                + "\"support\":{"
                + "\"lispEnvironment\":{\"A\":\"1\",\"B\":2,\"BAD_NULL\":null,\"BAD_ARR\":[1,2]},"
                + "\"knownApplications\":{\"C:\\\\tools\\\\a.lsp\":\"AA\",\"C:\\\\tools\\\\bad.lsp\":null}"
                + "},"
                + "\"shortcuts\":{"
                + "\"aliases\":{\"L\":\"LINE\",\"BAD\":null},"
                + "\"keys\":{\"F3\":\"OSNAP\",\"BAD\":{\"x\":1}}"
                + "},"
                + "\"commandUses\":{\"LINE\":\"4\",\"BAD\":\"not-a-number\"},"
                + "\"recentFiles\":[{\"path\":\"C:\\\\work\\\\a.dwg\",\"opened\":\"2026-01-01T00:00:00Z\",\"pinned\":\"true\"}]"
                + "}";

            GlobalSettings loaded = GlobalSettings.FromJson(json);

            // Scalar spellings the legacy XElement reader accepted still read identically:
            Assert.Equal(12, loaded.AperturePixels);
            Assert.Equal("5", loaded.FontMapFile);
            Assert.Equal(4, loaded.CommandUses["LINE"]);
            Assert.Single(loaded.RecentFiles);
            Assert.True(loaded.RecentFiles[0].IsPinned);
            Assert.Equal("1", loaded.LispEnvironment["A"]);
            Assert.Equal("2", loaded.LispEnvironment["B"]);

            // One invalid (null or non-scalar) entry in a map does not drop the valid sibling entries:
            Assert.False(loaded.LispEnvironment.ContainsKey("BAD_NULL"));
            Assert.False(loaded.LispEnvironment.ContainsKey("BAD_ARR"));
            Assert.Equal("isocp.shx", loaded.FontSubstitutions["romans.shx"]);
            Assert.False(loaded.FontSubstitutions.ContainsKey("bad"));
            Assert.Equal("AA", loaded.KnownApplications[@"C:\tools\a.lsp"]);
            Assert.False(loaded.KnownApplications.ContainsKey(@"C:\tools\bad.lsp"));
            Assert.Equal("LINE", loaded.Aliases["L"]);
            Assert.Equal("OSNAP", loaded.Keys["F3"]);

            // #44 still holds: null or non-scalar whole values fall back to their defaults.
            Assert.Equal(new GlobalSettings().Snaps, loaded.Snaps);
            Assert.Equal(string.Empty, GlobalSettings.FromJson("{\"fonts\":{\"fontMap\":null}}").FontMapFile);
            Assert.Equal(string.Empty, GlobalSettings.FromJson("{\"fonts\":{\"fontMap\":{\"x\":1}}}").FontMapFile);
        }

        [Fact]
        public void Round2_WithLock_StaleReadOnlyLockFileFailsAfter150msInsteadOfWaiting3Seconds()
        {
            string path = Path.Combine(_root, "readonly-lock.json");
            File.WriteAllText(path, "{}");
            string lockPath = path + ".lock";
            File.WriteAllText(lockPath, "stale");
            File.SetAttributes(lockPath, FileAttributes.ReadOnly);

            try
            {
                long now = 0;
                int clockReads = 0;
                Assert.Throws<UnauthorizedAccessException>(() =>
                    CadSettingsFile.WithLockCore(
                        path,
                        () => { },
                        null,
                        () =>
                        {
                            clockReads++;
                            now = clockReads == 1 ? 0 : 160 + (clockReads - 2) * 500;
                            return now;
                        }
                    )
                );
                // Must stop right after the 150 ms window (2 clock reads, now = 160 ms), not keep probing until 3 000 ms.
                Assert.Equal(2, clockReads);
                Assert.Equal(160, now);
            }
            finally
            {
                File.SetAttributes(lockPath, FileAttributes.Normal);
                File.Delete(lockPath);
            }
        }

        [Fact]
        public async Task Round2_ShareInstaller_AcquireFolderLockAsyncThrowsShareExceptionOnTimeout()
        {
            string toolFolder = Path.Combine(_root, "tool-lock-timeout");
            Directory.CreateDirectory(toolFolder);

            using (await ShareInstaller.AcquireFolderLockAsync(toolFolder, CancellationToken.None, 500))
            {
                ShareException ex = await Assert.ThrowsAsync<ShareException>(() =>
                    ShareInstaller.AcquireFolderLockAsync(toolFolder, CancellationToken.None, 60)
                );
                Assert.Contains("did not finish in time", ex.Message, StringComparison.OrdinalIgnoreCase);
            }
        }

        #endregion
    }
}
