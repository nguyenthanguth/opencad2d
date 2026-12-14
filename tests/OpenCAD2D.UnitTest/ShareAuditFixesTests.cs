using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenCAD2D.Share;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    public sealed class ShareAuditFixesTests : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "oc2d-share-audit-" + Guid.NewGuid().ToString("N")
        );

        public ShareAuditFixesTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_root))
                {
                    foreach (string file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            File.SetAttributes(file, FileAttributes.Normal);
                        }
                        catch { }
                    }

                    Directory.Delete(_root, true);
                }
            }
            catch { }
        }

        private static ShareTool MakeTool(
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

        // Mimics a stalled body stream: ReadAsync ignores CancellationToken and optionally ignores Dispose() too.
        private sealed class TokenIgnoringStream : Stream
        {
            private readonly bool _unblockOnDispose;
            private readonly TaskCompletionSource<int> _unblock = new TaskCompletionSource<int>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            private readonly TaskCompletionSource<bool> _readEntered = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );

            public TokenIgnoringStream(bool unblockOnDispose = true)
            {
                _unblockOnDispose = unblockOnDispose;
            }

            public Task ReadEntered => _readEntered.Task;

            public void Release() => _unblock.TrySetResult(0);

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush() { }

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override async Task<int> ReadAsync(
                byte[] buffer,
                int offset,
                int count,
                CancellationToken cancellationToken
            )
            {
                _readEntered.TrySetResult(true);
                await _unblock.Task.ConfigureAwait(false);

                if (_unblockOnDispose)
                {
                    throw new ObjectDisposedException(nameof(TokenIgnoringStream));
                }

                return 0;
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                if (_unblockOnDispose)
                {
                    _unblock.TrySetResult(0);
                }

                base.Dispose(disposing);
            }
        }

        private sealed class ThrowingStreamContent : HttpContent
        {
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context) =>
                throw new NotSupportedException();

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }

            protected override Task<Stream> CreateContentReadStreamAsync() =>
                Task.FromException<Stream>(new HttpRequestException("stream failed"));
        }

        [Fact]
        public async Task ShareClient_StalledBodyReadOnNet48_TimesOutAndHonorsCancellation()
        {
            var timeoutStream = new TokenIgnoringStream();
            var cancelStream = new TokenIgnoringStream();
            int call = 0;

            using (
                var http = new HttpClient(
                    new DelegateHandler(
                        (_, __) =>
                        {
                            Stream body = Interlocked.Increment(ref call) == 1 ? timeoutStream : cancelStream;
                            return Task.FromResult(
                                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) }
                            );
                        }
                    )
                )
            )
            {
                var client = new ShareClient(http, ShareLink.Site, TimeSpan.FromMilliseconds(150));
                Task<ShareTool> timedOut = client.FindAsync("https://opencad2d.com/share/stairs");
                // The watchdogs are wide so a loaded machine cannot win the race; a pass still takes well under a second.
                Task completed = await Task.WhenAny(timedOut, Task.Delay(30000));
                Assert.Same(timedOut, completed);
                await Assert.ThrowsAsync<ShareException>(() => timedOut);

                using (var cts = new CancellationTokenSource())
                {
                    var slowClient = new ShareClient(http, ShareLink.Site, TimeSpan.FromSeconds(60));
                    var file = new ShareFile(
                        "a.lsp",
                        10,
                        new string('a', 64),
                        new Uri("https://opencad2d.com/api/files/a.lsp")
                    );
                    Task<string> cancelled = slowClient.DownloadAsync(file, Path.Combine(_root, "out.lsp"), cts.Token);
                    Task entered = await Task.WhenAny(cancelStream.ReadEntered, Task.Delay(30000));
                    Assert.Same(cancelStream.ReadEntered, entered);
                    cts.Cancel();

                    Task done = await Task.WhenAny(cancelled, Task.Delay(30000));
                    Assert.Same(cancelled, done);
                    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
                }
            }

            // ReadAsStreamAsync throwing HttpRequestException should be wrapped as ShareException.
            using (
                var http = new HttpClient(
                    new DelegateHandler(
                        (_, __) =>
                            Task.FromResult(
                                new HttpResponseMessage(HttpStatusCode.OK) { Content = new ThrowingStreamContent() }
                            )
                    )
                )
            )
            {
                var client = new ShareClient(http, ShareLink.Site, TimeSpan.FromSeconds(5));
                await Assert.ThrowsAsync<ShareException>(() => client.FindAsync("https://opencad2d.com/share/stairs"));
            }
        }

        [Fact]
        public async Task ShareClient_UninterruptibleStalledBodyRead_TimesOutAndHonorsCancellation()
        {
            var timeoutStream = new TokenIgnoringStream(unblockOnDispose: false);
            var cancelStream = new TokenIgnoringStream(unblockOnDispose: false);
            int call = 0;

            try
            {
                using (
                    var http = new HttpClient(
                        new DelegateHandler(
                            (_, __) =>
                            {
                                Stream body = Interlocked.Increment(ref call) == 1 ? timeoutStream : cancelStream;
                                return Task.FromResult(
                                    new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) }
                                );
                            }
                        )
                    )
                )
                {
                    var client = new ShareClient(http, ShareLink.Site, TimeSpan.FromMilliseconds(150));
                    Task<ShareTool> timedOut = client.FindAsync("https://opencad2d.com/share/stairs");
                    Task completed = await Task.WhenAny(timedOut, Task.Delay(30000));
                    Assert.Same(timedOut, completed);
                    await Assert.ThrowsAsync<ShareException>(() => timedOut);

                    using (var cts = new CancellationTokenSource())
                    {
                        var slowClient = new ShareClient(http, ShareLink.Site, TimeSpan.FromSeconds(60));
                        var file = new ShareFile(
                            "a.lsp",
                            10,
                            new string('a', 64),
                            new Uri("https://opencad2d.com/api/files/a.lsp")
                        );
                        Task<string> cancelled = slowClient.DownloadAsync(
                            file,
                            Path.Combine(_root, "out-uninterruptible.lsp"),
                            cts.Token
                        );
                        Task entered = await Task.WhenAny(cancelStream.ReadEntered, Task.Delay(30000));
                        Assert.Same(cancelStream.ReadEntered, entered);
                        cts.Cancel();

                        Task done = await Task.WhenAny(cancelled, Task.Delay(30000));
                        Assert.Same(cancelled, done);
                        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
                    }
                }
            }
            finally
            {
                timeoutStream.Release();
                cancelStream.Release();
            }
        }

        [Fact]
        public void ShareLinkAndTool_RejectNonMatchingPortAndUserInfo()
        {
            Assert.False(ShareLink.TryGetSlug("https://opencad2d.com:8443/share/stairs", ShareLink.Site, out _));
            Assert.False(ShareLink.TryGetSlug("https://user@opencad2d.com/share/stairs", ShareLink.Site, out _));

            string jsonBadPort =
                "{\"slug\":\"stairs\",\"name\":\"Stairs\",\"kind\":\"lisp\",\"version\":{\"number\":\"1.0\"},\"files\":[{\"name\":\"a.lsp\",\"size\":1,\"sha256\":\""
                + new string('a', 64)
                + "\",\"url\":\"https://opencad2d.com:8443/api/files/a.lsp\"}]}";
            Assert.Throws<ShareException>(() => ShareTool.Parse(jsonBadPort, ShareLink.Site, "stairs"));

            string jsonUserInfo =
                "{\"slug\":\"stairs\",\"name\":\"Stairs\",\"kind\":\"lisp\",\"version\":{\"number\":\"1.0\"},\"files\":[{\"name\":\"a.lsp\",\"size\":1,\"sha256\":\""
                + new string('a', 64)
                + "\",\"url\":\"https://user@opencad2d.com/api/files/a.lsp\"}]}";
            Assert.Throws<ShareException>(() => ShareTool.Parse(jsonUserInfo, ShareLink.Site, "stairs"));
        }

        [Fact]
        public async Task ShareInstaller_ConcurrentInstallsDoNotDeleteEachOthersStagingWork()
        {
            byte[] contentA = Encoding.UTF8.GetBytes("(princ \"A\")");
            byte[] contentB = Encoding.UTF8.GetBytes("(princ \"B\")");
            string shaA = ShareClient.Sha256Of(contentA);
            string shaB = ShareClient.Sha256Of(contentB);

            var downloadAStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseA = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            using (
                var http = new HttpClient(
                    new DelegateHandler(
                        async (req, ct) =>
                        {
                            if (req.RequestUri.AbsolutePath.EndsWith("/a.lsp", StringComparison.Ordinal))
                            {
                                downloadAStarted.TrySetResult(true);
                                await releaseA.Task.ConfigureAwait(false);
                                return new HttpResponseMessage(HttpStatusCode.OK)
                                {
                                    Content = new ByteArrayContent(contentA),
                                };
                            }

                            return new HttpResponseMessage(HttpStatusCode.OK)
                            {
                                Content = new ByteArrayContent(contentB),
                            };
                        }
                    )
                )
            )
            {
                // A is parked until B has installed and this limit runs meanwhile, so it is a hang guard, not a speed check.
                var client = new ShareClient(http, ShareLink.Site, TimeSpan.FromMinutes(5));
                string stage = Path.Combine(_root, ".share-tmp");
                ShareTool toolA = MakeTool("tool-a", "1.0", ("a.lsp", contentA.Length, shaA));
                ShareTool toolB = MakeTool("tool-b", "1.0", ("b.lsp", contentB.Length, shaB));

                Task<ShareInstalled> installA = ShareInstaller.InstallAsync(
                    client,
                    toolA,
                    Path.Combine(_root, "tool-a"),
                    stage
                );
                await downloadAStarted.Task;

                // While A is mid-download, B runs and calls CleanLeftovers(stage).
                ShareInstalled installedB = await ShareInstaller.InstallAsync(
                    client,
                    toolB,
                    Path.Combine(_root, "tool-b"),
                    stage
                );
                releaseA.TrySetResult(true);

                ShareInstalled installedA = await installA;
                Assert.True(File.Exists(Path.Combine(installedA.Folder, "a.lsp")));
                Assert.True(File.Exists(Path.Combine(installedB.Folder, "b.lsp")));
            }
        }

        [Fact]
        public async Task ShareInstaller_EdgeCases_SlugMismatchReadOnlyCleanupEmptyZipDuplicateZip()
        {
            byte[] lspBytes = Encoding.UTF8.GetBytes("(defun c:hi () (princ))");
            string lspSha = ShareClient.Sha256Of(lspBytes);

            byte[] emptyZip;
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true)) { }
                emptyZip = ms.ToArray();
            }

            string emptyZipSha = ShareClient.Sha256Of(emptyZip);

            using (
                var http = new HttpClient(
                    new DelegateHandler(
                        (req, ct) =>
                        {
                            byte[] payload = req.RequestUri.AbsolutePath.EndsWith(
                                ".zip",
                                StringComparison.OrdinalIgnoreCase
                            )
                                ? emptyZip
                                : lspBytes;
                            return Task.FromResult(
                                new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) }
                            );
                        }
                    )
                )
            )
            {
                var client = new ShareClient(http, ShareLink.Site, TimeSpan.FromSeconds(10));
                string stage = Path.Combine(_root, ".share-tmp");

                // (1) Installing slug "tool-new" over a folder containing another slug "tool-old" must not delete tool-old's files or report tool-old's version.
                string target = Path.Combine(_root, "shared-folder");
                ShareTool oldTool = MakeTool("tool-old", "1.0", ("old.lsp", lspBytes.Length, lspSha));
                await ShareInstaller.InstallAsync(client, oldTool, target, stage);

                // (2) Mark old.lsp read-only so we also verify Settle clears ReadOnly when updating.
                File.SetAttributes(Path.Combine(target, "old.lsp"), FileAttributes.ReadOnly);

                ShareTool newTool = MakeTool("tool-new", "2.0", ("new.lsp", lspBytes.Length, lspSha));
                ShareInstalled installed = await ShareInstaller.InstallAsync(client, newTool, target, stage);
                Assert.Null(installed.PreviousVersion);
                Assert.True(File.Exists(Path.Combine(target, "old.lsp")));
                Assert.Empty(Directory.GetDirectories(stage));

                // (3) Tool containing only an empty zip must be refused.
                ShareTool emptyZipTool = MakeTool("empty-zip", "1.0", ("pkg.zip", emptyZip.Length, emptyZipSha));
                await Assert.ThrowsAsync<ShareException>(() =>
                    ShareInstaller.InstallAsync(client, emptyZipTool, Path.Combine(_root, "empty-zip"), stage)
                );

                // (4) Duplicate zip names differing only in case must be refused.
                ShareTool dupZipTool = MakeTool(
                    "dup-zip",
                    "1.0",
                    ("Pkg.zip", emptyZip.Length, emptyZipSha),
                    ("pkg.zip", emptyZip.Length, emptyZipSha)
                );
                await Assert.ThrowsAsync<ShareException>(() =>
                    ShareInstaller.InstallAsync(client, dupZipTool, Path.Combine(_root, "dup-zip"), stage)
                );
            }
        }

        [Fact]
        public void ShareCopy_ManifestInvalidPathsAndDuplicateFiles()
        {
            string sha = new string('a', 64);
            string folder = Path.Combine(_root, "copy-check");
            Directory.CreateDirectory(folder);

            ShareTool tool = MakeTool("stairs", "1.0", ("a.lsp", 1, sha), ("b.lsp", 1, new string('b', 64)));

            // (1) Invalid path char or rooted path in manifest paths must be ignored/rejected cleanly (NotOnThisPc, no ArgumentException).
            File.WriteAllText(
                Path.Combine(folder, ShareManifest.FileName),
                "{\"slug\":\"stairs\",\"version\":\"1.0\",\"files\":[{\"name\":\"a.lsp\",\"sha256\":\""
                    + sha
                    + "\"}],\"paths\":[{\"path\":\"bad|name\",\"sha256\":\""
                    + sha
                    + "\"}]}"
            );
            Assert.Equal(ShareCopyState.NotOnThisPc, ShareCopy.Check(tool, folder).State);

            File.WriteAllText(
                Path.Combine(folder, ShareManifest.FileName),
                "{\"slug\":\"stairs\",\"version\":\"1.0\",\"files\":[{\"name\":\"a.lsp\",\"sha256\":\""
                    + sha
                    + "\"}],\"paths\":[{\"path\":\"C:/Windows/win.ini\",\"sha256\":\""
                    + sha
                    + "\"}]}"
            );
            Assert.Equal(ShareCopyState.NotOnThisPc, ShareCopy.Check(tool, folder).State);

            // (2) Duplicate entries in manifest.Files must not match a distinct 2-file tool as Same.
            byte[] aBytes = Encoding.UTF8.GetBytes("x");
            string aSha = ShareClient.Sha256Of(aBytes);
            File.WriteAllBytes(Path.Combine(folder, "a.lsp"), aBytes);
            ShareTool dupTool = MakeTool("stairs", "1.0", ("a.lsp", 1, aSha), ("b.lsp", 1, new string('b', 64)));
            File.WriteAllText(
                Path.Combine(folder, ShareManifest.FileName),
                "{\"slug\":\"stairs\",\"version\":\"1.0\",\"files\":["
                    + "{\"name\":\"a.lsp\",\"sha256\":\""
                    + aSha
                    + "\"},"
                    + "{\"name\":\"a.lsp\",\"sha256\":\""
                    + aSha
                    + "\"}],\"paths\":[{\"path\":\"a.lsp\",\"sha256\":\""
                    + aSha
                    + "\"}]}"
            );
            Assert.NotEqual(ShareCopyState.Same, ShareCopy.Check(dupTool, folder).State);
        }

        [Fact]
        public async Task ShareLinkAndClient_RejectsDeviceNameSlugsAndAcceptsUtf8BomJson()
        {
            // (1) Windows reserved device names are rejected as slugs.
            Assert.False(ShareLink.IsSlug("con"));
            Assert.False(ShareLink.IsSlug("nul"));
            Assert.False(ShareLink.IsSlug("com1"));
            Assert.False(ShareLink.IsSlug("lpt9"));

            // (2) UTF-8 BOM JSON is accepted by ShareClient.FindAsync.
            string json =
                "{\"slug\":\"stairs\",\"name\":\"Stairs\",\"kind\":\"lisp\",\"version\":{\"number\":\"1.0\"},\"files\":[{\"name\":\"a.lsp\",\"size\":1,\"sha256\":\""
                + new string('a', 64)
                + "\",\"url\":\"https://opencad2d.com/api/files/a.lsp\"}]}";
            byte[] bomBytes = Encoding.UTF8.GetPreamble();
            byte[] bodyBytes = new UTF8Encoding(false).GetBytes(json);
            var payload = new byte[bomBytes.Length + bodyBytes.Length];
            Buffer.BlockCopy(bomBytes, 0, payload, 0, bomBytes.Length);
            Buffer.BlockCopy(bodyBytes, 0, payload, bomBytes.Length, bodyBytes.Length);

            using (
                var http = new HttpClient(
                    new DelegateHandler(
                        (_, __) =>
                            Task.FromResult(
                                new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) }
                            )
                    )
                )
            )
            {
                var client = new ShareClient(http, ShareLink.Site, TimeSpan.FromSeconds(5));
                ShareTool tool = await client.FindAsync("https://opencad2d.com/share/stairs");
                Assert.Equal("stairs", tool.Slug);
            }
        }
    }
}
