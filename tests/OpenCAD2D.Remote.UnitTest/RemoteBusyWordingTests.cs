using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Every Remote operation that refuses a busy drawing (commit, make, pick, snapshot, reset, switching layout, undo, redo and
    /// beginning an undo group) answers with <see cref="CadRemoteServer.BusyWords"/>: the same sentence naming the user's command,
    /// the program's run or the open edit group.
    /// </summary>
    public class RemoteBusyWordingTests
    {
        private sealed class Scene : IDisposable
        {
            public readonly Harness Harness = new Harness();
            public readonly TestHost Host = new TestHost();
            public readonly CadDocument Document;
            public readonly CadRemoteDocument Remote;
            public readonly CadRemoteSnapshot Snapshot;

            public Scene()
            {
                var db = new DxfDatabase("AC1027");
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                Document = Host.Add(CadDocument.From(db, "A-101.dxf"));
                Harness.Serve(Host);
                Remote = Harness.Connect().Documents.Single();
                Snapshot = Remote.TakeSnapshot();
            }

            public IReadOnlyList<(string Kind, string Nothing, Action Call)> Operations() =>
                new (string, string, Action)[] { ("commit", "Nothing was changed.", () =>
                    {
                        Remote.Insert(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0)));
                        Remote.CommitChanges();
                    }), ("make", "Nothing was changed.", () => Remote.Make("current_layer", new[] { new KeyValuePair<string, object>("name", "0") })), ("pick", "Nothing was picked.", () => Remote.PickPoint("Pick a point")), ("snapshot", "No snapshot was taken.", () => Remote.TakeSnapshot()), ("reset", "Nothing was reset.", () => Remote.Reset(Snapshot)), ("currentLayout", "The layout was not switched.", () => Remote.CurrentLayout = "Layout1"), ("sheets/add", "The layout was not added.", () => Remote.AddLayout("Sheet9", "ISO A3", true)), ("sheets/setup", "The layout was not set up.", () => Remote.SetPageSetup("Layout1", "ISO A3", null, null, null, null)), ("sheets/viewport", "The viewport was not added.", () => Remote.AddViewport("Layout1", new[] { 10.0, 10.0, 100.0, 80.0 }, "1:1", null, null)), ("close", "Nothing was closed.", () => Remote.Close(true)), ("undo", "Nothing was undone.", () => Remote.Undo()), ("redo", "Nothing was redone.", () => Remote.Redo()), ("undoGroup", "Nothing was grouped.", () => Remote.BeginUndoGroup()) };

            public void Dispose() => Harness.Dispose();
        }

        [Fact]
        public void WhileACommandOfTheUserRuns_EveryBusyRefusalUsesBusyWords()
        {
            using (var scene = new Scene())
            {
                Assert.False(scene.Remote.SendCommand("LINE 0,0", TimeSpan.Zero).Completed);

                foreach ((string kind, string nothing, Action call) in scene.Operations())
                {
                    CadRemoteException refused = Assert.Throws<CadRemoteException>(call);
                    string expected = CadRemoteServer.BusyWords("LINE", nothing);
                    Assert.True(
                        string.Equals(expected, refused.Message, StringComparison.Ordinal),
                        kind + ": expected \"" + expected + "\", got \"" + refused.Message + "\""
                    );
                }

                scene.Host.OnAppThread(() => scene.Host.SessionOf(scene.Document).Escape());
            }
        }

        [Fact]
        public void WhileAProgramsRunHasTheDrawing_EveryBusyRefusalUsesBusyWords()
        {
            using (var scene = new Scene())
            {
                CadRemoteServer tools = scene.Harness.ServeTools(scene.Host);
                CadCommand command = tools.CreateRunCommand("STAIRSPY", false, tools.IssueToken(), run => { });
                CadCommandSession session = scene.Host.SessionOf(scene.Document);
                Assert.True(scene.Host.OnAppThread(() => session.Begin(command)));

                foreach ((string kind, string nothing, Action call) in scene.Operations())
                {
                    CadRemoteException refused = Assert.Throws<CadRemoteException>(call);
                    string expected = CadRemoteServer.BusyWords("STAIRSPY", nothing, true);
                    Assert.True(
                        string.Equals(expected, refused.Message, StringComparison.Ordinal),
                        kind + ": expected \"" + expected + "\", got \"" + refused.Message + "\""
                    );
                }

                scene.Host.OnAppThread(() => session.Escape());
            }
        }

        [Fact]
        public void WhileAnEditGroupIsOpenWithNoCommand_EveryBusyRefusalUsesBusyWords()
        {
            using (var scene = new Scene())
            {
                scene.Host.OnAppThread(() => scene.Document.BeginGroup("EDIT"));

                foreach ((string kind, string nothing, Action call) in scene.Operations())
                {
                    CadRemoteException refused = Assert.Throws<CadRemoteException>(call);
                    string expected = CadRemoteServer.BusyWords(null, nothing);
                    Assert.True(
                        string.Equals(expected, refused.Message, StringComparison.Ordinal),
                        kind + ": expected \"" + expected + "\", got \"" + refused.Message + "\""
                    );
                }

                scene.Host.OnAppThread(() => scene.Document.CancelGroup());
            }
        }
    }
}
