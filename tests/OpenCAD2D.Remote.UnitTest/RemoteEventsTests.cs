using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// The event log a program polls (EV-7): <c>GetEvents(since, max, kinds)</c> over the pipe, against a host with no window. The
    /// app records nothing until the first call, numbers what it records and keeps the last 10 000.
    /// </summary>
    public class RemoteEventsTests
    {
        private static CadDocument Blank(string name) => CadDocument.From(new DxfDatabase("AC1027"), name);

        /// <summary>A host that also gives the server the object the window raises the events of the drawings on.</summary>
        private sealed class WindowHost : ICadRemoteHost, ICadRemoteDocumentEvents
        {
            public readonly TestHost Inner = new TestHost();

            public WindowHost(CadDocuments documents = null)
            {
                DocumentEvents = documents ?? new CadDocuments(null, null);
            }

            public CadDocuments DocumentEvents { get; }

            public string Title => Inner.Title;

            public IReadOnlyList<CadDocument> Documents => Inner.Documents;

            public CadDocument ActiveDocument => Inner.ActiveDocument;

            public CadDocument Open(string path) => Inner.Open(path);

            public CadDocument New(string template) => Inner.New(template);

            public void Activate(CadDocument document) => Inner.Activate(document);

            public CadCommandSession SessionOf(CadDocument document) => Inner.SessionOf(document);

            public void Type(CadDocument document, string line) => Inner.Type(document, line);

            public void Save(CadDocument document) => Inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                Inner.SaveAs(document, path, version);

            public void Close(CadDocument document) => Inner.Close(document);
        }

        private static string Handle(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfEntity>().Single(e => !e.IsErased).Handle;

        [Fact]
        public void ALineTyped_IsLoggedAsCommandWillStart_ObjectAppended_AndCommandEnded_InThatOrder()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                long start = app.GetEvents().Next;

                drawing.SendCommand("LINE 0,0 100,0\n\n");
                CadRemoteEvents read = app.GetEvents(start);

                string[] kinds = read.Events.Select(e => e.Kind).ToArray();
                Assert.Equal(new[] { "commandWillStart", "objectAppended", "commandEnded" }, kinds);
                Assert.Equal("LINE", read.Events[0].Command);
                Assert.Equal(Handle(document), read.Events[1].Handle);
                Assert.Equal("LINE", read.Events[1].Entity);
                Assert.Equal("edit", read.Events[1].Cause);
                Assert.Null(read.Events[1].Table);
                Assert.Equal("LINE", read.Events[2].Command);
                Assert.All(read.Events, e => Assert.Equal("A-101.dxf", e.Document));
                Assert.All(read.Events, e => Assert.Equal(string.Empty, e.Path));
                Assert.Equal(
                    Enumerable.Range((int)start + 1, 3).Select(i => (long)i).ToArray(),
                    read.Events.Select(e => e.Sequence).ToArray()
                );
                Assert.Equal(read.Events[2].Sequence, read.Next);
                Assert.False(read.Dropped);
                Assert.All(read.Events, e =>
                    Assert.InRange(e.Time, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(1))
                );
                Assert.Empty(app.GetEvents(read.Next).Events);
            }
        }

        [Fact]
        public void TheAppRecordsNothingUntilTheFirstCall_AndTheFirstCallReturnsNoPast()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();

                drawing.SendCommand("LINE 0,0 100,0\n\n");
                CadRemoteEvents first = app.GetEvents();
                drawing.SendCommand("LINE 0,10 100,10\n\n");
                CadRemoteEvents second = app.GetEvents(first.Next);

                Assert.Empty(first.Events);
                Assert.Equal(0, first.Next);
                Assert.Equal(3, second.Events.Count);
                Assert.Equal(1, second.Events[0].Sequence);
            }
        }

        [Fact]
        public void AnAppThatLogsAnnouncesTheFeatureEvents()
        {
            using (var harness = new Harness())
            {
                harness.Serve(new TestHost());

                Assert.Contains("events", harness.Connect().Features);
            }
        }

        [Fact]
        public void AnEditCommitted_IsLoggedWithNoCommandAroundIt_AndAVariableSetNamesTheVariable()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                long start = app.GetEvents().Next;

                drawing.Insert(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                drawing.CommitChanges();
                drawing.SetVariable("REVCLOUDMINARCLENGTH", 2.5);
                CadRemoteEvents read = app.GetEvents(start);

                Assert.Equal(
                    new[] { "objectAppended", "systemVariableChanged" },
                    read.Events.Select(e => e.Kind).ToArray()
                );
                Assert.Equal(Handle(document), read.Events[0].Handle);
                Assert.Equal("REVCLOUDMINARCLENGTH", read.Events[1].Variable);
                Assert.Null(read.Events[1].Handle);
                Assert.Null(read.Events[1].Erased);
            }
        }

        [Fact]
        public void AnObjectErasedAndBroughtBackByU_IsLoggedWithErasedTrueThenFalse_AndTheCause()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                drawing.SendCommand("LINE 0,0 100,0\n\n");
                string handle = Handle(document);
                long start = app.GetEvents().Next;

                drawing.Delete(handle);
                drawing.CommitChanges();
                drawing.Undo();
                CadRemoteEvents read = app.GetEvents(start, kinds: new[] { "objectErased" });

                Assert.Equal(2, read.Events.Count);
                Assert.True(read.Events[0].Erased);
                Assert.Equal("edit", read.Events[0].Cause);
                Assert.False(read.Events[1].Erased);
                Assert.Equal("undo", read.Events[1].Cause);
                Assert.All(read.Events, e => Assert.Equal(handle, e.Handle));
            }
        }

        [Fact]
        public void MaxCutsAnAnswer_AndNextReadsOnWithNothingMissedOrRepeated()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                app.GetEvents();
                drawing.SendCommand("LINE 0,0 100,0\n\n");
                drawing.SendCommand("LINE 0,5 100,5\n\n");
                var numbers = new List<long>();
                long since = 0;

                for (int i = 0; i < 10; i++)
                {
                    CadRemoteEvents page = app.GetEvents(since, 4);
                    numbers.AddRange(page.Events.Select(e => e.Sequence));
                    since = page.Next;

                    if (page.Events.Count == 0)
                    {
                        break;
                    }
                }

                Assert.Equal(new long[] { 1, 2, 3, 4, 5, 6 }, numbers.ToArray());
                Assert.Equal(6, since);
            }
        }

        [Fact]
        public void TheKindsAskedForAreTheOnlyOnesGiven_AndAKindNobodyLogsIsRefusedWithTheList()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                app.GetEvents();
                drawing.SendCommand("LINE 0,0 100,0\n\n");

                CadRemoteEvents only = app.GetEvents(0, 1000, new[] { "commandEnded", "COMMANDWILLSTART" });
                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.GetEvents(0, 10, new[] { "idle" })
                );

                Assert.Equal(new[] { "commandWillStart", "commandEnded" }, only.Events.Select(e => e.Kind).ToArray());
                Assert.Equal(3, only.Next);
                Assert.Contains("There is no event kind idle", refused.Message);
                Assert.Contains("objectAppended", refused.Message);
            }
        }

        [Fact]
        public void ASinceBelowZero_AndAMaxOutsideOneToAThousand_AreRefusedBeforeTheyAreSent()
        {
            using (var harness = new Harness())
            {
                harness.Serve(new TestHost());
                CadApplication app = harness.Connect();

                Assert.Throws<ArgumentOutOfRangeException>(() => app.GetEvents(-1));
                Assert.Throws<ArgumentOutOfRangeException>(() => app.GetEvents(0, 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => app.GetEvents(0, 1001));
            }
        }

        [Fact]
        public void WhenTheRingGoesRound_TheAnswerSaysEventsWereDroppedAndStartsAtTheOldestKept()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                app.GetEvents();
                CadEventLog log = CadEventRecorder.For(host).Log;

                for (int i = 0; i < CadEventLog.DefaultCapacity + 5; i++)
                {
                    log.Add(
                        new CadLoggedEvent
                        {
                            Kind = "commandEnded",
                            Document = "A-101.dxf",
                            Command = "C" + i,
                        }
                    );
                }

                CadRemoteEvents behind = app.GetEvents(2, 3);
                CadRemoteEvents current = app.GetEvents(CadEventLog.DefaultCapacity + 2, 10);

                Assert.True(behind.Dropped);
                Assert.Equal(new long[] { 6, 7, 8 }, behind.Events.Select(e => e.Sequence).ToArray());
                Assert.Equal(8, behind.Next);
                Assert.False(current.Dropped);
                Assert.Equal(3, current.Events.Count);
                Assert.Equal(CadEventLog.DefaultCapacity + 5, current.Next);
            }
        }

        [Fact]
        public void TheServerOfTheTools_ReadsTheSameLogAsTheAppsOwnServer()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadRemoteServer tools = harness.ServeTools(host);
                CadApplication app = harness.Connect();
                CadApplication tool = harness.ConnectTool(tools, tools.IssueToken());
                app.GetEvents();

                app.Documents.Single().SendCommand("LINE 0,0 100,0\n\n");
                CadRemoteEvents seenByTool = tool.GetEvents();

                Assert.Equal(
                    new[] { "commandWillStart", "objectAppended", "commandEnded" },
                    seenByTool.Events.Select(e => e.Kind).ToArray()
                );
                Assert.Equal(app.GetEvents().Next, seenByTool.Next);
            }
        }

        [Fact]
        public void ADrawingTheHostListsAfterTheLogStarted_IsListenedToFromItsFirstCommand()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                app.GetEvents();

                CadRemoteDocument made = app.New();
                made.SendCommand("LINE 0,0 100,0\n\n");
                CadRemoteEvents read = app.GetEvents();

                Assert.Equal(
                    new[] { "commandWillStart", "objectAppended", "commandEnded" },
                    read.Events.Select(e => e.Kind).ToArray()
                );
                Assert.All(read.Events, e => Assert.Equal(made.Name, e.Document));
            }
        }

        [Fact]
        public void AWindowsDocumentEvents_AreLogged_AndIdleIsNot()
        {
            using (var harness = new Harness())
            {
                var host = new WindowHost();
                CadDocument document = host.Inner.Add(Blank("A-101.dxf"));

                // The harness serves a TestHost only, so this server is made here and stopped with the test.
                using (
                    var server = new CadRemoteServer(
                        host,
                        new InlineDispatcher(host.Inner.Gate),
                        harness.Folder,
                        "window"
                    )
                )
                {
                    server.Start();
                    CadApplication app = harness.Connect();
                    app.GetEvents();

                    host.Inner.OnAppThread(() =>
                    {
                        host.DocumentEvents.RaiseToBeActivated(document);
                        host.DocumentEvents.RaiseCreated(document);
                        host.DocumentEvents.RaiseActivated(document);
                        host.DocumentEvents.RaiseIdle();
                        host.DocumentEvents.RaiseBeginQuit();
                        host.DocumentEvents.RaiseToBeDestroyed(document);
                        host.DocumentEvents.RaiseDestroyed(document);
                    });
                    CadRemoteEvents read = app.GetEvents();

                    Assert.Equal(
                        new[]
                        {
                            "documentToBeActivated",
                            "documentCreated",
                            "documentActivated",
                            "beginQuit",
                            "documentToBeDestroyed",
                            "documentDestroyed",
                        },
                        read.Events.Select(e => e.Kind).ToArray()
                    );
                    Assert.Equal("A-101.dxf", read.Events[0].Document);
                    Assert.Equal(string.Empty, read.Events[3].Document);
                    Assert.Equal(string.Empty, read.Events[3].Path);
                    Assert.Equal("A-101.dxf", read.Events[5].Document);
                    Assert.Equal("A-101.dxf", read.Events[5].File);
                }
            }
        }

        [Fact]
        public void TwoHostsOverTheSameDocuments_AsTheWindowMakesForItsTwoServers_LogIntoOneRing()
        {
            using (var harness = new Harness())
            {
                var appHost = new WindowHost();
                appHost.Inner.Add(Blank("A-101.dxf"));
                var toolHost = new WindowHost(appHost.DocumentEvents);
                var dispatcher = new InlineDispatcher(appHost.Inner.Gate);

                using (var app = new CadRemoteServer(appHost, dispatcher, harness.Folder, "window"))
                using (var tools = new CadRemoteServer(toolHost, dispatcher, "tools", true))
                {
                    app.Start();
                    tools.Start();
                    CadApplication client = harness.Connect();
                    CadApplication tool = harness.ConnectTool(tools, tools.IssueToken());
                    client.GetEvents();

                    client.Documents.Single().SendCommand("LINE 0,0 100,0\n\n");

                    Assert.Same(CadEventRecorder.For(appHost), CadEventRecorder.For(toolHost));
                    Assert.Equal(3, tool.GetEvents().Events.Count);
                }
            }
        }

        private static CadRemoteEvents Typed(Harness harness, string text, params string[] kinds)
        {
            var host = new TestHost();
            host.Add(Blank("A-101.dxf"));
            harness.Serve(host);
            CadApplication app = harness.Connect();
            app.GetEvents();
            app.Documents.Single().SendCommand(text);
            return app.GetEvents(0, 1000, kinds);
        }

        [Fact]
        public void ALayerMade_IsLoggedAsATableRecord_WithItsTableAndName_AndNoEntity()
        {
            using (var harness = new Harness())
            {
                CadRemoteEvents read = Typed(harness, "-LAYER\nM\nWALLS\n\n", "objectAppended");

                CadRemoteEvent layer = Assert.Single(read.Events);
                Assert.Equal("LAYER", layer.Table);
                Assert.Equal("WALLS", layer.Name);
                Assert.Null(layer.Entity);
                Assert.Null(layer.Block);
                Assert.False(string.IsNullOrEmpty(layer.Handle));
                Assert.Equal("edit", layer.Cause);
            }
        }

        [Fact]
        public void ABlockMade_IsLoggedWithItsRecord_AndEachEntityInsideItNamesItsBlock()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                drawing.SendCommand("LINE 0,0 100,0\n\n");
                app.GetEvents();

                drawing.SendCommand("-BLOCK\nB1\n0,0\nALL\n\n");
                CadRemoteEvents read = app.GetEvents(0, 1000, new[] { "objectAppended", "objectErased" });

                CadRemoteEvent record = Assert.Single(read.Events, e => e.Table == "BLOCK_RECORD");
                Assert.Equal("B1", record.Name);
                Assert.Null(record.Entity);
                CadRemoteEvent inside = Assert.Single(read.Events, e => e.Block != null);
                Assert.Equal("B1", inside.Block);
                Assert.Equal("objectAppended", inside.Kind);
                Assert.Equal("LINE", inside.Entity);
                Assert.Null(inside.Table);
                Assert.Null(inside.Name);
            }
        }

        [Fact]
        public void ALineOfAutoLisp_IsLoggedWithItsFirstLine_CutAtTwoHundredCharactersWithNoPairOfSurrogatesSplit()
        {
            using (var harness = new Harness())
            {
                string longLine = "(setq s \"" + new string('a', 300) + "\")";
                string pairAt199 = "(setq s \"" + new string('b', 190) + "\U0001F600" + new string('c', 50) + "\")";

                CadRemoteEvents read = Typed(
                    harness,
                    "(setq n 1)\n" + longLine + "\n" + pairAt199 + "\n",
                    "lispWillStart"
                );

                Assert.Equal(3, read.Events.Count);
                Assert.Equal("(setq n 1)", read.Events[0].Text);
                Assert.Equal(200, read.Events[1].Text.Length);
                Assert.Equal(longLine.Substring(0, 200), read.Events[1].Text);
                Assert.Equal(199, read.Events[2].Text.Length);
                Assert.Equal(pairAt199.Substring(0, 199), read.Events[2].Text);
                Assert.False(char.IsHighSurrogate(read.Events[2].Text[198]));
                Assert.Null(read.Events[0].Command);
            }
        }

        [Fact]
        public void AnObjectErasedByU_IsLoggedErasedWithTheCauseUndo_AndNoEntityToRead()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                app.GetEvents();
                drawing.SendCommand("LINE 0,0 100,0\n\n");
                string handle = Handle(document);

                drawing.Undo();
                CadRemoteEvents read = app.GetEvents(0, 1000, new[] { "objectErased" });

                CadRemoteEvent erased = Assert.Single(read.Events);
                Assert.Equal(handle, erased.Handle);
                Assert.True(erased.Erased);
                Assert.Equal("undo", erased.Cause);
                Assert.Null(erased.Entity);
                Assert.Null(erased.Table);
            }
        }

        [Fact]
        public void ASaveIsLoggedWithTheFilesFullPath()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                app.GetEvents();
                string path = System.IO.Path.Combine(harness.Folder, "saved.dxf");

                drawing.SaveAs(path);
                CadRemoteEvents read = app.GetEvents(0, 1000, new[] { "beginSave", "saveComplete" });

                Assert.Equal(new[] { "beginSave", "saveComplete" }, read.Events.Select(e => e.Kind).ToArray());
                Assert.All(read.Events, e => Assert.Equal(path, e.File));

                // The drawing has a file now: its events carry the path, as the documents request gives it.
                Assert.Equal(path, read.Events[1].Path);
                Assert.Equal("saved.dxf", read.Events[1].Document);
            }
        }
    }
}
