using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// <see cref="CadRemoteDocument.Undo"/>, <see cref="CadRemoteDocument.Redo"/>, <see cref="CadRemoteDocument.BeginUndoGroup"/>
    /// and <see cref="CadRemoteDocument.EndUndoGroup"/>, which use the undo list of the app with nothing written on its command
    /// line, and the offset of a curve through a point or with its source erased. The drawing: a line from (0, 0) to (100, 0).
    /// </summary>
    public class RemoteUndoTests
    {
        private sealed class Scene : IDisposable
        {
            private readonly Harness _harness = new Harness();
            public readonly TestHost Host = new TestHost();
            public readonly CadDocument Document;
            public readonly CadApplication App;
            public readonly CadRemoteDocument Remote;
            public readonly string Line;

            public Scene()
            {
                var db = new DxfDatabase("AC1027");
                var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
                db.ModelSpace.AppendEntity(line);
                Line = line.Handle;
                Document = Host.Add(CadDocument.From(db, "A-101.dxf"));
                _harness.Serve(Host);
                App = _harness.Connect();
                Remote = App.Documents.Single();
            }

            /// <summary>The lines of the model space that are not erased.</summary>
            public DxfLine[] Lines =>
                Host.OnAppThread(() =>
                    Document.Database.ModelSpace.OfType<DxfLine>().Where(l => !l.IsErased).ToArray()
                );

            /// <summary>The lines the command line of the drawing holds.</summary>
            public int History => Host.OnAppThread(() => Host.SessionOf(Document).History.Count);

            /// <summary>Adds a line from (0, y) to (10, y) in one commit.</summary>
            public void AddLine(double y)
            {
                Remote.Insert(new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)));
                Remote.CommitChanges();
            }

            public void Dispose() => _harness.Dispose();
        }

        [Fact]
        public void TheFeaturesOfTheApp_NameUndoRedoUndoGroupAndOffsetThrough()
        {
            Assert.Contains("undo", RemoteFeatures.All);
            Assert.Contains("redo", RemoteFeatures.All);
            Assert.Contains("undoGroup", RemoteFeatures.All);
            Assert.Contains("offsetThrough", RemoteFeatures.All);

            using (var scene = new Scene())
            {
                Assert.Contains("undo", scene.App.Features);
                Assert.Contains("undoGroup", scene.App.Features);
            }
        }

        [Fact]
        public void UndoStopsAtTheStartOfAnOpenGroup_AsUDoes()
        {
            using (var scene = new Scene())
            {
                scene.AddLine(20);
                scene.Remote.BeginUndoGroup();
                scene.AddLine(40);

                Assert.True(scene.Remote.Undo().Done);
                Assert.False(scene.Remote.Undo().Done);
                Assert.Equal(2, scene.Lines.Length);

                scene.Remote.EndUndoGroup();
                Assert.True(scene.Remote.Undo().Done);
            }
        }

        [Fact]
        public void UndoTakesBackTheLastCommit_AndRedoPutsItAgain_WithNothingOnTheCommandLine()
        {
            using (var scene = new Scene())
            {
                scene.AddLine(20);
                int history = scene.History;
                Assert.Equal(2, scene.Lines.Length);

                CadRemoteUndoResult undone = scene.Remote.Undo();

                Assert.True(undone.Done);
                Assert.Equal("REMOTE", undone.Name);
                Assert.Single(scene.Lines);

                CadRemoteUndoResult redone = scene.Remote.Redo();

                Assert.True(redone.Done);
                Assert.Equal("REMOTE", redone.Name);
                Assert.Equal(2, scene.Lines.Length);

                // Nothing is left to put again: the answer says so, and the drawing stays as it was.
                CadRemoteUndoResult none = scene.Remote.Redo();
                Assert.False(none.Done);
                Assert.Equal(string.Empty, none.Name);
                Assert.Equal(2, scene.Lines.Length);
                Assert.Equal(history, scene.History);
            }
        }

        [Fact]
        public void UndoAtTheBeginningOfTheList_TakesNothingBack()
        {
            using (var scene = new Scene())
            {
                CadRemoteUndoResult none = scene.Remote.Undo();

                Assert.False(none.Done);
                Assert.Equal(string.Empty, none.Name);
                Assert.Single(scene.Lines);
            }
        }

        [Fact]
        public void UndoOfSeveralSteps_TakesThemBackNewestFirst_AndNamesThem()
        {
            using (var scene = new Scene())
            {
                scene.AddLine(20);
                scene.AddLine(30);
                scene.AddLine(40);

                CadRemoteUndoResult undone = scene.Remote.Undo(2);

                Assert.True(undone.Done);
                Assert.Equal("REMOTE REMOTE", undone.Name);
                Assert.Equal(new[] { 0.0, 20.0 }, scene.Lines.Select(l => l.StartPoint.Y).OrderBy(y => y));
                Assert.Throws<CadRemoteException>(() => scene.Remote.Undo(0));
                Assert.Throws<CadRemoteException>(() => scene.Remote.Undo(1001));
            }
        }

        [Fact]
        public void CommitsBetweenBeginAndEndOfAGroup_AreTakenBackAndPutAgainAsOneStep()
        {
            using (var scene = new Scene())
            {
                int history = scene.History;
                scene.Remote.BeginUndoGroup();
                scene.AddLine(20);
                scene.AddLine(30);
                scene.Remote.EndUndoGroup();
                Assert.Equal(3, scene.Lines.Length);

                CadRemoteUndoResult undone = scene.Remote.Undo();

                Assert.True(undone.Done);
                Assert.StartsWith("GROUP", undone.Name, StringComparison.Ordinal);
                Assert.Single(scene.Lines);
                Assert.True(scene.Remote.Redo().Done);
                Assert.Equal(3, scene.Lines.Length);
                Assert.Equal(history, scene.History);

                // The group is closed: the next two commits are two steps again.
                scene.AddLine(40);
                scene.AddLine(50);
                Assert.True(scene.Remote.Undo().Done);
                Assert.Equal(4, scene.Lines.Length);
            }
        }

        [Fact]
        public void WhileACommandOfTheUserRuns_UndoRedoAndBeginAreRefused_NamingIt_AndEndIsNot()
        {
            using (var scene = new Scene())
            {
                scene.AddLine(20);
                scene.Remote.Undo();
                scene.Remote.SendCommand("LINE 0,100", TimeSpan.Zero);
                int history = scene.History;

                foreach (
                    Action ask in new Action[]
                    {
                        () => scene.Remote.Undo(),
                        () => scene.Remote.Redo(),
                        () => scene.Remote.BeginUndoGroup(),
                    }
                )
                {
                    CadRemoteException refused = Assert.Throws<CadRemoteException>(ask);
                    Assert.Contains("The app is busy with a command of the user: LINE", refused.Message);
                    Assert.Contains("A command is running in the app", refused.Message);
                }

                // The group a program opened can always be closed; the command goes on where it was.
                scene.Remote.EndUndoGroup();
                Assert.True(scene.Remote.GetHistory(1).IsRunning);
                Assert.Equal(history, scene.History);

                scene.Host.OnAppThread(() => scene.Host.SessionOf(scene.Document).Escape());
                Assert.True(scene.Remote.Redo().Done);
            }
        }

        [Fact]
        public void AnOffsetThroughAPoint_ComesBackAsTheCurveThroughIt_AndKeepsTheSource()
        {
            using (var scene = new Scene())
            {
                var line = (DxfLine)scene.Remote.GetObject(scene.Line);
                int history = scene.History;

                IReadOnlyList<DxfCurve> made = scene.Remote.Offset(line, new GeoPoint2(50, 30), false);

                DxfLine through = Assert.IsType<DxfLine>(Assert.Single(made));
                Assert.Equal(30.0, through.StartPoint.Y, 6);
                Assert.Equal(30.0, through.EndPoint.Y, 6);
                Assert.Equal(2, scene.Lines.Length);
                Assert.Equal(history, scene.History);
            }
        }

        [Fact]
        public void AnOffsetThroughAPoint_WithTheSourceErased_IsOneUndoStep()
        {
            using (var scene = new Scene())
            {
                var line = (DxfLine)scene.Remote.GetObject(scene.Line);

                IReadOnlyList<DxfCurve> made = scene.Remote.Offset(line, new GeoPoint2(50, -30), true);

                Assert.Single(made);
                DxfLine kept = Assert.Single(scene.Lines);
                Assert.Equal(-30.0, kept.StartPoint.Y, 6);
                Assert.True(scene.Remote.Undo().Done);
                DxfLine back = Assert.Single(scene.Lines);
                Assert.Equal(scene.Line, back.Handle);
                Assert.Equal(0.0, back.StartPoint.Y, 6);
            }
        }

        [Fact]
        public void AnOffsetByADistanceWithTheSourceErased_ReplacesTheCurve_AndOneThroughItsOwnPointRefuses()
        {
            using (var scene = new Scene())
            {
                IReadOnlyList<string> made = scene.Remote.OffsetHandle(scene.Line, 10.0, new GeoPoint2(50, 5), true);

                string handle = Assert.Single(made);
                DxfLine now = Assert.Single(scene.Lines);
                Assert.Equal(handle, now.Handle);
                Assert.Equal(10.0, now.StartPoint.Y, 6);

                // A point on the curve names no side, as it does not for OFFSET.
                Assert.Throws<CadRemoteException>(() =>
                    scene.Remote.OffsetHandle(handle, null, new GeoPoint2(50, 10), false)
                );
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    scene.Remote.OffsetHandle(handle, 0.0, new GeoPoint2(50, 20), false)
                );
                Assert.Single(scene.Lines);
            }
        }

        [Fact]
        public void AnUndoThatRanOutOfSteps_HasToldTheEndOfTheList_SoATypedUSaysNothingToUndo()
        {
            using (var scene = new Scene())
            {
                // The one undo asked for is the program's telling that the list is at its beginning, as U's own "Everything has been undone".
                Assert.False(scene.Remote.Undo().Done);

                CadRemoteTyped typed = scene.Remote.TypeScript("U\n", false);

                Assert.Contains(typed.Output, l => l.Contains("Nothing to undo"));
                Assert.DoesNotContain(typed.Output, l => l.Contains("Everything has been undone"));
            }
        }

        [Fact]
        public void AnUndoOfMoreStepsThanThereAre_HasToldTheEndOfTheList_AndARedoMakesItTellableAgain()
        {
            using (var scene = new Scene())
            {
                scene.AddLine(20);

                CadRemoteUndoResult undone = scene.Remote.Undo(3);

                Assert.True(undone.Done);
                Assert.Equal("REMOTE", undone.Name);
                Assert.Contains(scene.Remote.TypeScript("U\n", false).Output, l => l.Contains("Nothing to undo"));

                // A redo puts a step again: the list's beginning is told anew when it is reached.
                Assert.True(scene.Remote.Redo().Done);
                Assert.True(scene.Remote.Undo().Done);
                Assert.DoesNotContain(scene.Remote.TypeScript("U\n", false).Output, l => l.Contains("Nothing to undo"));
            }
        }

        [Fact]
        public void TheBusySentence_NamesTheUsersCommand_AProgramsRun_OrAnOpenEditGroup()
        {
            string users = CadRemoteServer.BusyWords("LINE", "Nothing was undone.");
            Assert.StartsWith("The app is busy with a command of the user: LINE.", users, StringComparison.Ordinal);
            Assert.EndsWith("Nothing was undone.", users, StringComparison.Ordinal);

            string run = CadRemoteServer.BusyWords("STAIRSPY", "Nothing was undone.", true);
            Assert.StartsWith("The app is busy with a command: STAIRSPY.", run, StringComparison.Ordinal);
            Assert.DoesNotContain("of the user", run);

            // A group of edits open with no command current is not "a command of the user: a command".
            string group = CadRemoteServer.BusyWords(null, "Nothing was undone.");
            Assert.StartsWith(
                "The app is busy: the drawing is in the middle of an edit group.",
                group,
                StringComparison.Ordinal
            );
            Assert.DoesNotContain("of the user", group);

            foreach (string sentence in new[] { users, run, group })
            {
                Assert.Contains("A command is running in the app", sentence);
            }
        }

        [Fact]
        public void WhileAProgramsRunHasTheDrawing_UndoSaysItIsACommandAndNotTheUsers()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(CadDocument.From(new DxfDatabase("AC1027"), "A-101.dxf"));
                harness.Serve(host);
                CadRemoteServer tools = harness.ServeTools(host);
                CadCommand command = tools.CreateRunCommand("STAIRSPY", false, tools.IssueToken(), run => { });
                CadCommandSession session = host.SessionOf(document);
                Assert.True(host.OnAppThread(() => session.Begin(command)));
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() => remote.Undo());

                Assert.StartsWith(
                    "The app is busy with a command: STAIRSPY.",
                    refused.Message,
                    StringComparison.Ordinal
                );
                Assert.Contains("A command is running in the app", refused.Message);
                Assert.DoesNotContain("of the user", refused.Message);
                host.OnAppThread(() => session.Escape());
            }
        }
    }
}
