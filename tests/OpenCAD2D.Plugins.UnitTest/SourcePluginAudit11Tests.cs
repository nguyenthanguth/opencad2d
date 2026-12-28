using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;
using Xunit;
#if NET8_0_OR_GREATER
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
#else
using System.Reflection.Emit;
#endif

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// Regression tests for audit11 plugin loader, project reader, package cache and restorer findings (#6, #14, #39, #40).
    /// </summary>
    public sealed class SourcePluginAudit11Tests : IDisposable
    {
        private readonly PluginFiles _files = new PluginFiles();

        public void Dispose() => _files.Dispose();

#if !NET8_0_OR_GREATER
        [Fact]
        public void AssemblyResolve_WithByteLoadedRequestingAssembly_ReturnsNullInsteadOfThrowing()
        {
            string uniqueName = "Audit11ByteLoaded_" + Guid.NewGuid().ToString("N");
            string dllName = uniqueName + ".dll";
            AssemblyBuilder builder = AppDomain.CurrentDomain.DefineDynamicAssembly(
                new AssemblyName(uniqueName),
                AssemblyBuilderAccess.Save,
                _files.Root
            );
            builder.DefineDynamicModule(uniqueName, dllName);
            builder.Save(dllName);

            byte[] bytes = File.ReadAllBytes(Path.Combine(_files.Root, dllName));
            Assembly fromBytes = Assembly.Load(bytes);

            Assert.False(fromBytes.IsDynamic);
            Assert.Equal(string.Empty, fromBytes.Location);

            MethodInfo resolve = typeof(CadPluginAssemblyLoader).GetMethod(
                "Resolve",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(resolve);
            var handler = (ResolveEventHandler)Delegate.CreateDelegate(typeof(ResolveEventHandler), resolve);

            Assembly result = handler(
                null,
                new ResolveEventArgs("Missing.Audit11.Assembly, Version=1.0.0.0", fromBytes)
            );

            Assert.Null(result);
        }
#endif

#if NET8_0_OR_GREATER
        [Fact]
        public async Task PackageRestorer_StalledHttpServer_TimesOutInsteadOfHanging()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var accepted = new List<TcpClient>();
            using var stop = new CancellationTokenSource();
            Task acceptLoop = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        TcpClient client = await listener.AcceptTcpClientAsync(stop.Token);
                        lock (accepted)
                        {
                            accepted.Add(client);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (SocketException)
                    {
                        break;
                    }
                }
            });

            try
            {
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                string url = "http://127.0.0.1:" + port + "/v3/index.json";
                var restorer = new CadPackageRestorer(url, Path.Combine(_files.Root, "packages"))
                {
                    IdleTimeout = TimeSpan.FromMilliseconds(400),
                };
                var errors = new List<CadPluginError>();
                var requests = new[] { new CadPackageRequest("Foo", "1.0.0", 5, 6) };

                Task<List<CadPackageEntry>> work = OwnThread.Run(() =>
                    restorer.Resolve("Stairs", "Stairs.csproj", requests, errors)
                );

                Task finished = await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(10)));
                Assert.True(ReferenceEquals(finished, work), "Resolve hung waiting on a stalled HTTP server.");
                CadPackageSourceException ex = await Assert.ThrowsAsync<CadPackageSourceException>(() => work);
                Assert.Equal("The request timed out.", ex.Message);
            }
            finally
            {
                stop.Cancel();
                listener.Stop();
                await acceptLoop;
                lock (accepted)
                {
                    foreach (TcpClient client in accepted)
                    {
                        client.Dispose();
                    }
                }
            }
        }

        [Fact]
        public async Task PackageRestorer_SlowDripServer_CompletesWhenBytesKeepArrivingPastIdleTimeout()
        {
            var feed = new SourcePluginFeed(Path.Combine(_files.Root, "drip-feed"));
            feed.AddLibrary("Foo", "1.0.0", "1.0");
            byte[] nupkgBytes = File.ReadAllBytes(Directory.GetFiles(feed.Folder, "*.nupkg").Single());

            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var stop = new CancellationTokenSource();

            string serviceIndex =
                "{\"version\":\"3.0.0\",\"resources\":[{\"@id\":\"http://127.0.0.1:"
                + port
                + "/flat/\",\"@type\":\"PackageBaseAddress/3.0.0\"}]}"
                + new string(' ', 60);
            string versionsJson = "{\"versions\":[\"1.0.0\"]}";

            Task server = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    TcpClient client;

                    try
                    {
                        client = await listener.AcceptTcpClientAsync(stop.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (SocketException)
                    {
                        break;
                    }

                    using (client)
                    using (NetworkStream stream = client.GetStream())
                    {
                        string requestLine = await ReadRequestLineAsync(stream, stop.Token);

                        if (string.IsNullOrEmpty(requestLine))
                        {
                            continue;
                        }

                        string path = requestLine.Split(' ')[1];
                        byte[] bodyBytes;
                        string contentType;
                        bool drip;

                        if (string.Equals(path, "/v3/index.json", StringComparison.OrdinalIgnoreCase))
                        {
                            bodyBytes = Encoding.UTF8.GetBytes(serviceIndex);
                            contentType = "application/json";
                            drip = true;
                        }
                        else if (string.Equals(path, "/flat/foo/index.json", StringComparison.OrdinalIgnoreCase))
                        {
                            bodyBytes = Encoding.UTF8.GetBytes(versionsJson);
                            contentType = "application/json";
                            drip = false;
                        }
                        else
                        {
                            bodyBytes = nupkgBytes;
                            contentType = "application/octet-stream";
                            drip = false;
                        }

                        byte[] headerBytes = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 200 OK\r\nContent-Type: "
                                + contentType
                                + "\r\nContent-Length: "
                                + bodyBytes.Length
                                + "\r\nConnection: close\r\n\r\n"
                        );
                        await stream.WriteAsync(headerBytes, 0, headerBytes.Length, stop.Token);

                        if (drip)
                        {
                            for (int i = 0; i < bodyBytes.Length; i++)
                            {
                                await stream.WriteAsync(bodyBytes, i, 1, stop.Token);
                                await stream.FlushAsync(stop.Token);
                                await Task.Delay(5, stop.Token);
                            }
                        }
                        else
                        {
                            await stream.WriteAsync(bodyBytes, 0, bodyBytes.Length, stop.Token);
                            await stream.FlushAsync(stop.Token);
                        }
                    }
                }
            });

            try
            {
                string url = "http://127.0.0.1:" + port + "/v3/index.json";
                var restorer = new CadPackageRestorer(url, Path.Combine(_files.Root, "packages"))
                {
                    IdleTimeout = TimeSpan.FromMilliseconds(400),
                };
                var errors = new List<CadPluginError>();
                var requests = new[] { new CadPackageRequest("Foo", "1.0.0", 5, 6) };

                var watch = Stopwatch.StartNew();
                List<CadPackageEntry> resolved = await Task.Run(() =>
                    restorer.Resolve("Stairs", "Stairs.csproj", requests, errors)
                );
                watch.Stop();

                Assert.True(
                    watch.Elapsed > restorer.IdleTimeout,
                    "Expected transfer to run longer than IdleTimeout (" + watch.Elapsed + ")."
                );
                Assert.Empty(errors);
                CadPackageEntry entry = Assert.Single(resolved);
                Assert.Equal("Foo", entry.Id);
                Assert.Equal("1.0.0", entry.Version);
            }
            finally
            {
                stop.Cancel();
                listener.Stop();
                await server;
            }
        }

        private static async Task<string> ReadRequestLineAsync(NetworkStream stream, CancellationToken token)
        {
            var received = new List<byte>();
            var one = new byte[1];
            string firstLine = null;

            while (true)
            {
                int count = await stream.ReadAsync(one, 0, 1, token);

                if (count == 0)
                {
                    break;
                }

                received.Add(one[0]);
                int n = received.Count;

                if (firstLine == null && n >= 2 && received[n - 2] == '\r' && received[n - 1] == '\n')
                {
                    firstLine = Encoding.ASCII.GetString(received.ToArray(), 0, n - 2);
                }

                if (
                    n >= 4
                    && received[n - 4] == '\r'
                    && received[n - 3] == '\n'
                    && received[n - 2] == '\r'
                    && received[n - 1] == '\n'
                )
                {
                    break;
                }
            }

            return firstLine;
        }

        [Fact]
        public void PluginProject_ReadSources_ExcludesCapitalizedBinAndObjFolders()
        {
            string folder = Path.Combine(_files.Root, "case-bin-obj");
            string csproj = SourceProject.Folder(folder, SourceProject.Csproj(), "Commands.cs", SourceProject.Stairs());
            SourceProject.Write(
                Path.Combine(folder, "Obj", "Debug", "net8.0"),
                "Generated.AssemblyInfo.cs",
                "[assembly: System.Reflection.AssemblyTitleAttribute(\"Dup\")]\n"
            );
            SourceProject.Write(
                Path.Combine(folder, "Bin", "Release"),
                "Stale.cs",
                "namespace Stale { public class Old { } }\n"
            );

            var errors = new List<CadPluginError>();
            var warnings = new List<string>();
            CadPluginProject project = CadPluginProject.Read(csproj, errors, warnings);

            Assert.Empty(errors);
            Assert.Equal(new[] { "Commands.cs" }, project.Sources.Select(s => s.Name).ToArray());
        }

        [Fact]
        public void PluginProject_Inside_AcceptsFilesUnderDriveRootFolder()
        {
            string folder = Path.Combine(_files.Root, "root-check");
            string csproj = SourceProject.Folder(folder, SourceProject.Csproj(), "Commands.cs", SourceProject.Stairs());
            CadPluginProject project = CadPluginProject.Read(csproj, new List<CadPluginError>(), new List<string>());

            PropertyInfo folderProp = typeof(CadPluginProject).GetProperty(
                "Folder",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            MethodInfo insideMethod = typeof(CadPluginProject).GetMethod(
                "Inside",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(folderProp);
            Assert.NotNull(insideMethod);

            folderProp.SetValue(project, @"D:\");
            var inside = (string)insideMethod.Invoke(project, new object[] { "Commands.cs" });
            var self = (string)insideMethod.Invoke(project, new object[] { "." });
            var outside = (string)insideMethod.Invoke(project, new object[] { @"C:\Other\Commands.cs" });

            Assert.Equal(@"D:\Commands.cs", inside);
            Assert.Null(self);
            Assert.Null(outside);
        }

        [Theory]
        [InlineData("[{\"id\":null,\"version\":\"1.0.0\"}]")]
        [InlineData("[{\"id\":\"Foo\",\"version\":null}]")]
        [InlineData("[{\"id\":\"Foo\",\"version\":\"not-a-version\"}]")]
        public void PackageSet_CorruptCacheJson_ReResolvesInsteadOfThrowing(string corruptJson)
        {
            var feed = new SourcePluginFeed(Path.Combine(_files.Root, "feed"));
            feed.AddLibrary("Foo", "1.0.0", "1.0");
            string folder = Path.Combine(_files.Root, "dev", "Stairs");
            SourceProject.Write(folder, "Commands.cs", SourceProject.Stairs());
            string csproj = SourceProject.Write(
                folder,
                "Stairs.csproj",
                SourceProject.Csproj(items: new[] { "<PackageReference Include=\"Foo\" Version=\"1.0.0\" />" })
            );

            string pluginCache = Path.Combine(_files.CacheFolder, "Stairs");
            Directory.CreateDirectory(pluginCache);
            string listPath = Path.Combine(pluginCache, CadPackageSet.ListFileName(File.ReadAllBytes(csproj)));
            File.WriteAllText(listPath, corruptJson, new UTF8Encoding(false));

            var restorer = new CadPackageRestorer(feed.Folder, Path.Combine(_files.Root, "packages"));
            var compiler = new CadPluginCompiler(_files.CacheFolder, restorer) { ConfirmDownload = (n, p) => true };

            CadPluginBuild build = compiler.Compile("Stairs", csproj);

            Assert.True(build.Succeeded, string.Join("\n", build.Errors));
        }

        [Fact]
        public void PackageRestorer_IsComplete_WithMalformedVersion_ReturnsFalse()
        {
            var restorer = new CadPackageRestorer(
                Path.Combine(_files.Root, "feed"),
                Path.Combine(_files.Root, "packages")
            );

            Assert.False(restorer.IsComplete("Foo", "not-a-version", null));
            Assert.False(restorer.IsComplete("Foo", null, null));
            Assert.False(restorer.IsComplete(null, "1.0.0", null));
        }
#endif
    }
}
