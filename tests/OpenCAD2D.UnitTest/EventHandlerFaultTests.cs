using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A handler of a plugin that throws must not reach the window or end the app: <see cref="CadDocument.Changed"/> is raised
    /// one handler at a time (the fault is written to the command line and the next handler is called, the edit and its undo
    /// step stay whole), the handler of the OLE watch on its timer thread is isolated the same way, and the Remote server's
    /// release of a closed client's dry runs does not die with the dispatcher at exit.
    /// </summary>
    public sealed class EventHandlerFaultTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private static string[] Lines(CadCommandSession session) => session.History.Select(l => l.TrimEnd()).ToArray();

        [Fact]
        public void AChangedHandlerThatThrows_IsWrittenToTheCommandLine_AndTheNextHandlerAndTheCommandGoOn()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            int second = 0;
            doc.Changed += PluginLikeHandler.Throwing<
                EventHandler<CadDocumentChangedEventArgs>,
                InvalidOperationException
            >("plugin boom");
            doc.Changed += (s, e) => second++;

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Single(All<DxfLine>(doc.ModelSpace));
            Assert.False(session.IsRunning);
            Assert.True(second > 0);
            Assert.Contains("; error in event handler: plugin boom", Lines(session));
            Assert.True(doc.CanUndo);
        }

        [Fact]
        public void AChangedHandlerThatThrows_DoesNotStopACommandEndedByEsc()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            int second = 0;
            doc.Changed += PluginLikeHandler.Throwing<
                EventHandler<CadDocumentChangedEventArgs>,
                InvalidOperationException
            >("plugin boom");
            doc.Changed += (s, e) => second++;

            Run(session, "LINE", P(0, 0), P(10, 0));
            Run(session, Esc);

            // As AutoCAD: the segment drawn stays.
            Assert.Single(All<DxfLine>(doc.ModelSpace));
            Assert.False(session.IsRunning);
            Assert.False(doc.IsInGroup);
            Assert.True(second > 0);
        }

        [Fact]
        public void AChangedHandlerThatThrows_DoesNotStopUndoOrTheStepBeforeIt()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            doc.Changed += PluginLikeHandler.Throwing<
                EventHandler<CadDocumentChangedEventArgs>,
                InvalidOperationException
            >("plugin boom");

            Run(session, "U");
            Assert.Empty(All<DxfLine>(doc.ModelSpace));
            Run(session, "REDO");
            Assert.Single(All<DxfLine>(doc.ModelSpace));
            Run(session, "CIRCLE", P(0, 0), P(5, 0));

            Assert.Single(All<DxfCircle>(doc.ModelSpace));
            Assert.Contains("; error in event handler: plugin boom", Lines(session));
        }

        [Fact]
        public void AChangedHandlerOfAPluginNamedLikeTheApp_IsStillIsolated()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            int second = 0;
            doc.Changed += PluginLikeHandler.ThrowingFromAssembly<
                EventHandler<CadDocumentChangedEventArgs>,
                InvalidOperationException
            >("OpenCAD2D.Stairs", "stairs boom");
            doc.Changed += PluginLikeHandler.ThrowingFromAssembly<
                EventHandler<CadDocumentChangedEventArgs>,
                InvalidOperationException
            >("GeometryHelperTools", "tools boom");
            doc.Changed += (s, e) => second++;

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Single(All<DxfLine>(doc.ModelSpace));
            Assert.True(second > 0);
            Assert.Contains("; error in event handler: stairs boom", Lines(session));
            Assert.Contains("; error in event handler: tools boom", Lines(session));
        }

        [Fact]
        public void AChangedHandlerOfTheAppItself_ThatThrows_StillReachesTheCaller()
        {
            // A lambda of this assembly is the app's own by its assembly: the isolation is for what comes from outside.
            CadDocument doc = Blank();
            doc.Changed += (s, e) => throw new InvalidOperationException("app boom");

            InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => doc.Regen());

            Assert.Equal("app boom", thrown.Message);
        }

        [Fact]
        public void AnOutOfMemoryOfAChangedHandler_IsNotSwallowed()
        {
            CadDocument doc = Blank();
            int second = 0;
            doc.Changed += PluginLikeHandler.Throwing<EventHandler<CadDocumentChangedEventArgs>, OutOfMemoryException>(
                "no memory"
            );
            doc.Changed += (s, e) => second++;

            Assert.Throws<OutOfMemoryException>(() => doc.Regen());
            Assert.Equal(0, second);
        }

        [Fact]
        public void AnOutOfMemoryOfAnObjectEventHandler_IsNotSwallowed()
        {
            CadDocument doc = Blank();
            doc.ObjectAppended += PluginLikeHandler.Throwing<EventHandler<CadObjectEventArgs>, OutOfMemoryException>(
                "no memory"
            );
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));

            Assert.Throws<OutOfMemoryException>(() => doc.ApplyEdit("EDIT", null, s => s.Append(doc.ModelSpace, line)));
        }

        [Fact]
        public void AChangedHandlerThatThrows_IsAlsoIsolatedWhereTheDocumentIsSaved()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gk", "eventfault-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument doc = Blank();
                int second = 0;
                doc.Changed += PluginLikeHandler.Throwing<
                    EventHandler<CadDocumentChangedEventArgs>,
                    InvalidOperationException
                >("plugin boom");
                doc.Changed += (s, e) => second++;

                doc.SaveAs(Path.Combine(folder, "a.dxf"));

                Assert.True(File.Exists(Path.Combine(folder, "a.dxf")));
                Assert.Equal(1, second);
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException) { }
            }
        }

        [Collection(OleOpenFolderCollection.Name)]
        public sealed class OleWatchHandler : IDisposable
        {
            private readonly string _folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "oleeventfault-" + Guid.NewGuid().ToString("N")
            );

            public OleWatchHandler()
            {
                Directory.CreateDirectory(_folder);
                CadOleFrames.OpenFolder = Path.Combine(_folder, "ole");
                CadOleWatch.PollMilliseconds = 20;
            }

            public void Dispose()
            {
                CadOleFrames.OpenFolder = null;
                CadOleWatch.PollMilliseconds = 500;
                WaitingRoutines.EndAll();

                try
                {
                    Directory.Delete(_folder, true);
                }
                catch (IOException) { }
            }

            [Fact]
            public void AHandlerOfTheOleWatchThatThrows_DoesNotEndTheTimerThread_AndTheNextHandlerIsCalled()
            {
                byte[] initial = new byte[1024];
                initial[0] = (byte)'P';
                initial[1] = (byte)'K';
                initial[2] = 3;
                initial[3] = 4;
                byte[] updated = (byte[])initial.Clone();
                updated[4] = 2;
                CadDocument doc = OleObjects.Drawing(
                    OleObjects.ExcelSheet(
                        OleObjects.Presentation(OleObjects.RectangleMetafile(255, 0, 0), 16193, 503),
                        initial
                    ),
                    out DxfOle2Frame frame
                );
                CadCommandSession session = Session(doc);
                string opened = null;
                session.UiRequested += (s, e) =>
                {
                    if (e.Name == "OPENDOCUMENT")
                    {
                        opened = (string)e.Payload;
                        e.Handled = true;
                    }
                };
                Run(session, "OLEOPEN", new[] { frame.Handle }, Enter);
                Assert.NotNull(opened);
                Exception unhandled = null;
                using (var heard = new ManualResetEventSlim(false))
                {
                    UnhandledExceptionEventHandler watch = (s, e) => unhandled = e.ExceptionObject as Exception;
                    AppDomain.CurrentDomain.UnhandledException += watch;

                    try
                    {
                        doc.OleWatch.Changed += PluginLikeHandler.Throwing<EventHandler, InvalidOperationException>(
                            "subscriber fault"
                        );
                        doc.OleWatch.Changed += (s, e) => heard.Set();

                        File.WriteAllBytes(opened + ".tmp", updated);
                        File.Delete(opened);
                        File.Move(opened + ".tmp", opened);
                        File.SetLastWriteTimeUtc(opened, DateTime.UtcNow.AddSeconds(5));

                        Assert.True(heard.Wait(10000));
                        Thread.Sleep(200);
                        Assert.Null(unhandled);
                    }
                    finally
                    {
                        AppDomain.CurrentDomain.UnhandledException -= watch;
                        doc.OleWatch.Dispose();
                    }
                }
            }
        }

        private sealed class Host : ICadRemoteHost
        {
            private readonly List<CadDocument> _docs = new List<CadDocument>();
            private readonly Dictionary<CadDocument, CadCommandSession> _sessions =
                new Dictionary<CadDocument, CadCommandSession>();

            public string Title => "OpenCAD2D";

            public IReadOnlyList<CadDocument> Documents => _docs;

            public CadDocument ActiveDocument { get; private set; }

            public CadDocument Add(CadDocument doc)
            {
                _docs.Add(doc);
                _sessions[doc] = Session(doc);
                ActiveDocument = doc;
                return doc;
            }

            public CadDocument Open(string path) => Add(CadDocument.Open(path));

            public CadDocument New(string template) => Add(Blank());

            public void Activate(CadDocument document) => ActiveDocument = document;

            public void Close(CadDocument document) => _docs.Remove(document);

            public CadCommandSession SessionOf(CadDocument document) => _sessions[document];

            public void Type(CadDocument document, string line) => _sessions[document].FeedLine(line);

            public void Save(CadDocument document) => document.Save();

            public void SaveAs(CadDocument document, string path, string version) =>
                document.SaveAs(path, version, null);
        }

        // A dispatcher like the window's after its shutdown: it refuses work the way Dispatcher.Invoke does, with a TaskCanceledException.
        private sealed class ShutDownDispatcher : ICadRemoteDispatcher
        {
            public volatile bool ShutDown;

            public void Invoke(Action action)
            {
                if (ShutDown)
                {
                    throw new TaskCanceledException(
                        "The operation was canceled because the Dispatcher is shutting down."
                    );
                }

                action();
            }
        }

        private static string Request(Stream pipe, string json)
        {
            byte[] body = Encoding.UTF8.GetBytes(json);
            pipe.Write(BitConverter.GetBytes(body.Length), 0, 4);
            pipe.Write(body, 0, body.Length);
            pipe.Flush();
            byte[] head = new byte[4];
            int read = 0;

            while (read < 4)
            {
                read += pipe.Read(head, read, 4 - read);
            }

            byte[] answer = new byte[BitConverter.ToInt32(head, 0)];
            read = 0;

            while (read < answer.Length)
            {
                read += pipe.Read(answer, read, answer.Length - read);
            }

            return Encoding.UTF8.GetString(answer);
        }

        [Fact]
        public void AClientThatLeavesHoldingADryRun_AfterTheDispatcherHasShutDown_DoesNotEndTheProcess()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gk", "remotefault-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            Exception unhandled = null;
            UnhandledExceptionEventHandler watch = (s, e) => unhandled = e.ExceptionObject as Exception;
            AppDomain.CurrentDomain.UnhandledException += watch;

            try
            {
                var host = new Host();
                CadDocument doc = host.Add(Blank());
                var dispatcher = new ShutDownDispatcher();

                using (
                    var server = new CadRemoteServer(
                        host,
                        dispatcher,
                        folder,
                        Guid.NewGuid().ToString("N").Substring(0, 8)
                    )
                )
                {
                    server.Start();

                    using (var pipe = new NamedPipeClientStream(".", server.PipeName, PipeDirection.InOut))
                    {
                        pipe.Connect(3000);
                        Request(pipe, "{\"id\":1,\"op\":\"documents\"}");
                        Request(pipe, "{\"id\":2,\"op\":\"dryRun\",\"doc\":1,\"action\":\"begin\"}");
                        Assert.True(doc.IsDryRun);
                        dispatcher.ShutDown = true;
                    }

                    // The thread of the connection ends its release of the dry run, refused by the dispatcher.
                    Thread.Sleep(1000);
                    Assert.Null(unhandled);
                }
            }
            finally
            {
                AppDomain.CurrentDomain.UnhandledException -= watch;

                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException) { }
            }
        }
    }
}
