using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// <c>CancelUndoGroup</c>: a program whose work failed in the middle of an undo group takes the group's steps back and forgets
    /// them, as the file backend's cancelled group does, instead of leaving the half of the work as one step of the user's list.
    /// The drawing: a line from (0, 0) to (100, 0) and one more line the user made, as the first step.
    /// </summary>
    public class Fp8UndoGroupCancelTests
    {
        private sealed class Scene : IDisposable
        {
            private readonly Harness _harness = new Harness();
            public readonly TestHost Host = new TestHost();
            public readonly CadDocument Document;
            public readonly CadApplication App;
            public readonly CadRemoteDocument Remote;

            public Scene()
            {
                var db = new DxfDatabase("AC1027");
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                Document = Host.Add(CadDocument.From(db, "A-101.dxf"));
                _harness.Serve(Host);
                App = _harness.Connect();
                Remote = App.Documents.Single();
                AddLine(10);
            }

            public int LineCount =>
                Host.OnAppThread(() => Document.Database.ModelSpace.OfType<DxfLine>().Count(l => !l.IsErased));

            public bool IsGroupOpen => Host.OnAppThread(() => Document.IsUndoGroupOpen);

            public bool CanRedo => Host.OnAppThread(() => Document.CanRedo);

            /// <summary>The drawing as a second client of the app sees it.</summary>
            public CadRemoteDocument Second() => _harness.Connect().Documents.Single();

            public void AddLine(double y)
            {
                Remote.Insert(new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)));
                Remote.CommitChanges();
            }

            public void Dispose() => _harness.Dispose();
        }

        [Fact]
        public void TheAppAnnouncesTheCancelOfAnUndoGroup()
        {
            Assert.Contains("undoGroupCancel", RemoteFeatures.All);
        }

        [Fact]
        public void ACancelledGroupTakesAllItsStepsBack_AndLeavesNothingToRedo()
        {
            using (var scene = new Scene())
            {
                Assert.Equal(2, scene.LineCount);
                scene.Remote.BeginUndoGroup();
                scene.AddLine(20);
                scene.AddLine(30);
                Assert.Equal(4, scene.LineCount);

                Assert.True(scene.Remote.CancelUndoGroup());

                Assert.Equal(2, scene.LineCount);
                Assert.False(scene.IsGroupOpen);
                Assert.False(scene.CanRedo);

                // What the user did before the group is still the step one U takes back.
                Assert.True(scene.Remote.Undo().Done);
                Assert.Equal(1, scene.LineCount);
            }
        }

        [Fact]
        public void ACancelledGroupThatMadeNothing_TakesNothingBackOfWhatCameBefore()
        {
            using (var scene = new Scene())
            {
                scene.Remote.BeginUndoGroup();

                Assert.False(scene.Remote.CancelUndoGroup());

                Assert.False(scene.IsGroupOpen);
                Assert.Equal(2, scene.LineCount);
            }
        }

        [Fact]
        public void ACancelWithNoGroupOpen_DoesNothing()
        {
            using (var scene = new Scene())
            {
                Assert.False(scene.Remote.CancelUndoGroup());
                Assert.Equal(2, scene.LineCount);
            }
        }

        [Fact]
        public void ACancelWhileACommandOfTheUserRuns_EndsTheGroupAndTakesNothingBack()
        {
            using (var scene = new Scene())
            {
                scene.Remote.BeginUndoGroup();
                scene.AddLine(20);
                Assert.False(scene.Remote.SendCommand("LINE 0,0", TimeSpan.Zero).Completed);

                Assert.False(scene.Remote.CancelUndoGroup());

                Assert.False(scene.IsGroupOpen);
                Assert.Equal(3, scene.LineCount);
            }
        }

        [Fact]
        public void ASecondBeginOfTheSameClient_ClosesTheFirstGroup_AndACancelTakesBackTheSecondAlone()
        {
            using (var scene = new Scene())
            {
                scene.Remote.BeginUndoGroup();
                scene.AddLine(20);
                scene.Remote.BeginUndoGroup();
                scene.AddLine(30);
                Assert.Equal(4, scene.LineCount);

                Assert.True(scene.Remote.CancelUndoGroup());

                // The line of the first group stays, as a step of its own that U takes back.
                Assert.Equal(3, scene.LineCount);
                Assert.False(scene.IsGroupOpen);
                Assert.True(scene.Remote.Undo().Done);
                Assert.Equal(2, scene.LineCount);
            }
        }

        [Fact]
        public void TheGroupOfAnotherClient_IsNotCancelledByThisOne()
        {
            using (var scene = new Scene())
            {
                scene.Remote.BeginUndoGroup();
                scene.AddLine(20);

                // A second client began no group: its cancel takes nothing back, and the group of the first stays open.
                CadRemoteDocument other = scene.Second();
                Assert.False(other.CancelUndoGroup());
                Assert.True(scene.IsGroupOpen);
                Assert.Equal(3, scene.LineCount);
            }
        }
    }
}
