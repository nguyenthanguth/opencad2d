using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Concurrency and snapshot tests for <see cref="CadToolHost"/>'s tool list: background process-exit and watch
    /// threads call <see cref="CadToolHost.Remove"/> while callers read <see cref="CadToolHost.Tools"/>, register
    /// commands with <see cref="CadToolHost.AddCommandsTo"/>, or shut down with <see cref="CadToolHost.Dispose"/>.
    /// </summary>
    public sealed class ToolHostConcurrencyTests : IDisposable
    {
        private readonly string _root;
        private readonly string _lib;
        private readonly string _toolFolder;
        private readonly string _script;

        public ToolHostConcurrencyTests()
        {
            _root = Path.Combine(Path.GetTempPath(), "OpenCAD2D.ToolHostRace", Guid.NewGuid().ToString("N"));
            _lib = Path.Combine(_root, "lib");
            _toolFolder = Path.Combine(_root, "tool");
            _script = Path.Combine(_root, "one.py");
            Directory.CreateDirectory(_lib);
            Directory.CreateDirectory(_toolFolder);
            File.WriteAllText(_script, "print('hi')\n", new UTF8Encoding(false));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_root, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static PythonEnvironment NoPrepare(CadRemoteToolRun run, Action beforeSwap) =>
            PythonEnvironment.Failed(string.Empty, "no");

        [Fact]
        public void ConcurrentRemove_DuringEnumerationAddCommandsAndDispose_NeverThrowsOrYieldsNull()
        {
            var app = new ToolTestApp();

            for (int round = 0; round < 30; round++)
            {
                var host = new CadToolHost(app, app, _lib, Guid.NewGuid().ToString("N").Substring(0, 8));
                var tools = new List<CadFolderTool>(64);

                for (int i = 0; i < 64; i++)
                {
                    tools.Add(
                        (i & 1) == 0
                            ? host.AddScript(_script, NoPrepare)
                            : host.Add(
                                _toolFolder,
                                NoPrepare,
                                new[] { new CadPluginCommandEntry("CMD" + i, null, null, false) }
                            )
                    );
                }

                var failures = new ConcurrentQueue<Exception>();
                var start = new ManualResetEventSlim(false);
                int done = 0;
                const int removerCount = 4;
                var threads = new List<Thread>();

                for (int r = 0; r < removerCount; r++)
                {
                    int offset = r;
                    var remover = new Thread(() =>
                    {
                        if (!start.Wait(WpfTestSync.GenerousTimeout))
                        {
                            failures.Enqueue(new TimeoutException("The start signal did not come in time."));
                            return;
                        }

                        try
                        {
                            for (int i = offset; i < tools.Count; i += removerCount)
                            {
                                host.Remove(tools[i]);
                            }
                        }
                        catch (Exception ex)
                        {
                            failures.Enqueue(ex);
                        }
                    })
                    {
                        IsBackground = true,
                    };
                    threads.Add(remover);
                }

                for (int r = 0; r < 2; r++)
                {
                    var reader = new Thread(() =>
                    {
                        if (!start.Wait(WpfTestSync.GenerousTimeout))
                        {
                            failures.Enqueue(new TimeoutException("The start signal did not come in time."));
                            return;
                        }

                        try
                        {
                            while (Volatile.Read(ref done) == 0)
                            {
                                List<CadFolderTool> copy = host.Tools.ToList();

                                foreach (CadFolderTool tool in copy)
                                {
                                    Assert.NotNull(tool);
                                }

                                foreach (CadFolderTool tool in host.Tools)
                                {
                                    Assert.NotNull(tool);
                                }

                                host.AddCommandsTo(new CadCommandRegistry());
                            }
                        }
                        catch (Exception ex)
                        {
                            failures.Enqueue(ex);
                        }
                    })
                    {
                        IsBackground = true,
                    };
                    threads.Add(reader);
                }

                foreach (Thread thread in threads)
                {
                    thread.Start();
                }

                start.Set();

                try
                {
                    host.Dispose();
                }
                catch (Exception ex)
                {
                    failures.Enqueue(ex);
                }
                finally
                {
                    Volatile.Write(ref done, 1);

                    foreach (Thread thread in threads)
                    {
                        thread.Join(TimeSpan.FromSeconds(10));
                    }

                    start.Dispose();
                    host.Server.Dispose();
                }

                Assert.Empty(failures);
                Assert.Empty(host.Tools);
                host.Dispose();
            }
        }

        [Fact]
        public void Tools_ReturnsSnapshot_UnaffectedBySubsequentAddAndRemove()
        {
            var app = new ToolTestApp();

            using (var host = new CadToolHost(app, app, _lib, Guid.NewGuid().ToString("N").Substring(0, 8)))
            {
                CadFolderTool first = host.AddScript(_script, NoPrepare);
                IReadOnlyList<CadFolderTool> snapshot = host.Tools;

                CadFolderTool second = host.Add(
                    _toolFolder,
                    NoPrepare,
                    new[] { new CadPluginCommandEntry("SECOND", null, null, false) }
                );
                host.Remove(first);

                Assert.Single(snapshot);
                Assert.Same(first, snapshot[0]);
                Assert.Single(host.Tools);
                Assert.Same(second, host.Tools[0]);
            }
        }

        [Fact]
        public void AddAndAddScript_AfterDispose_ThrowObjectDisposedException()
        {
            var app = new ToolTestApp();
            var host = new CadToolHost(app, app, _lib, Guid.NewGuid().ToString("N").Substring(0, 8));
            host.Dispose();

            Assert.Throws<ObjectDisposedException>(() => host.AddScript(_script, NoPrepare));
            Assert.Throws<ObjectDisposedException>(() =>
                host.Add(_toolFolder, NoPrepare, new[] { new CadPluginCommandEntry("AFTER", null, null, false) })
            );
        }
    }
}
