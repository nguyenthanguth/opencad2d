using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Geometry;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using Xunit;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What follows the cursor: PointFilter, PointMonitor and Rollover (m24/ACAD.md).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class PointerTests : Drawings
    {
        private readonly Editor _editor;
        private readonly List<Action> _undo = new();

        public PointerTests()
        {
            _editor = new ApplicationServices.Document(Session).Editor;

            // As the app says which command line is shown, where no command runs.
            CadCodeHost.ActiveSession = () => Session;
        }

        public override void Dispose()
        {
            _undo.ForEach(u => u());
            CadCodeHost.ActiveSession = null;
            base.Dispose();
        }

        private void Monitor(PointMonitorEventHandler handler)
        {
            _editor.PointMonitor += handler;
            _undo.Add(() => _editor.PointMonitor -= handler);
        }

        private void Filter(PointFilterEventHandler handler)
        {
            _editor.PointFilter += handler;
            _undo.Add(() => _editor.PointFilter -= handler);
        }

        private GeoPoint2 Move(double x, double y, string under = null) =>
            Session.WatchCursor(
                new CadPointAt
                {
                    Raw = new GeoPoint2(x, y),
                    Computed = new GeoPoint2(x, y),
                    Aperture = 0.5,
                    UnitsPerPixel = 0.1,
                },
                under
            );

        [Fact]
        public void TheMonitorSeesTheCursorAndTheObjectUnderIt_AndWhatItDrawsGoesAtTheNextMove()
        {
            string id = Append(Db, NewLine(0)).Handle.ToString();
            bool draws = true;
            Monitor(
                (_, e) =>
                {
                    int picked = e.Context.GetPickedEntities().Length;
                    e.AppendToolTipText("at " + e.Context.RawPoint.X + " on " + picked);

                    if (draws)
                    {
                        e.Context.DrawContext.Geometry.Circle(e.Context.ComputedPoint, 1, Vector3d.ZAxis);
                    }
                }
            );

            Move(5, 0, id);
            Assert.Equal("at 5 on 1", Session.PointSeen.ToolTip);
            Assert.Single(Session.PointSeen.Items);
            draws = false;
            Move(50, 0);
            Assert.Equal("at 50 on 0", Session.PointSeen.ToolTip);
            Assert.Null(Session.PointSeen.Items);
        }

        [Fact]
        public void AThrowingHandlerStopsNeitherTheCursorNorTheOthers()
        {
            int seen = 0;
            Monitor((_, _) => throw new InvalidOperationException("boom"));
            Monitor((_, _) => seen++);
            Move(1, 1);
            Move(2, 2);
            Assert.Equal(2, seen);
            Assert.Contains(Session.History, line => line.Contains("boom"));
        }

        [Fact]
        public void TheFilterPutsAnotherPointInPlaceOfATypedOne_AndMayAskAgain()
        {
            bool retry = false;
            Filter(
                (_, e) =>
                {
                    Point3d p = e.Context.ComputedPoint;
                    e.Result.NewPoint = new Point3d(Math.Round(p.X), Math.Round(p.Y), 0);
                    e.Result.Retry = retry;
                }
            );
            Tool.Type(Session, "LINE", "0.2,0.1", "4.8,0.3", "");
            Assert.Equal(
                "0 5",
                Document
                    .Database.ModelSpace.OfType<GeometryHelper.Dxf.DxfLine>()
                    .Select(l => l.StartPoint.X + " " + l.EndPoint.X)
                    .Single()
            );

            retry = true;
            Tool.Type(Session, "LINE", "1,1", "9,9");
            Assert.True(Session.IsRunning);
            retry = false;
            Tool.Type(Session, Tool.Esc);
            Assert.Single(Entities());
            Assert.Equal(new GeoPoint2(3, 3), Move(3.4, 3.4));
        }

        [Fact]
        public void TheMonitorIsRaisedForEveryPointTaken_AndSaysSo()
        {
            var points = new List<string>();
            Monitor(
                (_, e) =>
                    points.Add(
                        e.Context.ComputedPoint.X + " " + ((e.Context.History & PointHistoryBits.FromKeyboard) != 0)
                    )
            );
            Tool.Type(Session, "LINE", "1,0", "2,0", "");
            Assert.Equal(new[] { "1 True", "2 True" }, points);
            Assert.False(_editor.MouseHasMoved);
            Move(1, 1);
            Assert.True(_editor.MouseHasMoved);
        }

        [Fact]
        public void RolloverTellsOfAnObjectOnce_AndForcedPickCounts()
        {
            var id = Append(Db, NewLine(0));
            var rolled = new List<OpenCAD2D.DatabaseServices.ObjectId>();
            RolloverEventHandler handler = (_, e) => rolled.Add(e.Picked.GetObjectIds()[0]);
            _editor.Rollover += handler;
            _undo.Add(() => _editor.Rollover -= handler);
            Move(1, 0, id.Handle.ToString());
            Move(2, 0, id.Handle.ToString());
            Move(2, 9);
            Assert.Equal(new[] { id }, rolled);
            Assert.Equal(1, _editor.TurnForcedPickOn());
            Assert.Equal(2, _editor.TurnForcedPickOn());
            Assert.Equal(1, _editor.TurnForcedPickOff());
            Assert.Equal(0, _editor.TurnForcedPickOff());
            Assert.Equal(0, _editor.TurnForcedPickOff());
        }
    }
}
