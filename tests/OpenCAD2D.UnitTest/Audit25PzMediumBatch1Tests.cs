using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public class Audit25PzMediumBatch1Tests
    {
        private static CadDocument LayoutWithLockedViewport(
            out DxfViewport viewport,
            out DxfLine modelLine,
            bool locked = true
        )
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(990, 990, 0), new GeoPoint3(1010, 1010, 0));
            document.ApplyEdit("add-line", null, s => s.Append(document.ModelSpace, line));
            modelLine = line;
            CadCommandSession session = Session(document);
            Run(session, "CTAB", "Layout1");

            // Ensure a single layout viewport showing model (1000,1000) at paper (100,100) with scale 1:1.
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 80,
                Height = 60,
                ViewCenter = new GeoPoint2(1000, 1000),
                ViewHeight = 60,
                On = true,
                Locked = locked,
            };
            document.ApplyEdit("add-vp", null, s => s.Append(document.CurrentSpace, vp));
            viewport = (DxfViewport)document.FindEntity(vp.Handle);
            document.WorkThrough(viewport.Handle, "MSPACE");
            return document;
        }

        // #59a: ZOOM Object in MSPACE through a locked viewport zooms paper view to model object's paper projection.
        [Fact]
        public void Zoom_ObjectThroughLockedViewport_ZoomsPaperViewToProjectedObject()
        {
            CadDocument document = LayoutWithLockedViewport(out _, out DxfLine modelLine, locked: true);
            CadCommandSession session = Session(document);
            CadView view = session.CommandView;
            view.ZoomTo(new DisplayBox(0, 0, 500, 500), 0.0);
            DisplayBox before = view.VisibleBox;

            Run(session, "ZOOM", "O", new[] { modelLine.Handle }, Enter);

            Assert.False(session.IsRunning);
            DisplayBox after = view.VisibleBox;
            Assert.NotEqual(before, after);
            double cx = (after.MinX + after.MaxX) * 0.5;
            double cy = (after.MinY + after.MaxY) * 0.5;
            Assert.InRange(cx, 95.0, 105.0);
            Assert.InRange(cy, 95.0, 105.0);
        }

        // #59b: ZOOM Center in MSPACE through a locked viewport maps model center to paper coordinates.
        [Fact]
        public void Zoom_CenterThroughLockedViewport_MapsCenterToPaperCoordinates()
        {
            CadDocument document = LayoutWithLockedViewport(out _, out _, locked: true);
            CadCommandSession session = Session(document);
            CadView view = session.CommandView;
            view.ZoomTo(new DisplayBox(0, 0, 500, 500), 0.0);

            Run(session, "ZOOM", "C", P(1000, 1000), "50");

            Assert.False(session.IsRunning);
            DisplayBox after = view.VisibleBox;
            double cx = (after.MinX + after.MaxX) * 0.5;
            double cy = (after.MinY + after.MaxY) * 0.5;
            Assert.InRange(cx, 95.0, 105.0);
            Assert.InRange(cy, 95.0, 105.0);
        }

        // #60: Unlocked viewport ZOOM Scale/Center refuses height overflow (+Infinity) and underflow (0.0); ZOOM Center 2-point pick sets height.
        [Fact]
        public void Zoom_UnlockedViewportExtremeScaleAndCenterTwoPointPick_GuardsViewHeightAndMeasuresDistance()
        {
            CadDocument document = LayoutWithLockedViewport(out DxfViewport vp, out _, locked: false);
            CadCommandSession session = Session(document);
            double originalHeight = vp.ViewHeight;

            Run(session, "ZOOM", "0." + new string('0', 307) + "1X");
            Assert.False(session.IsRunning);
            double h1 = ((DxfViewport)document.FindEntity(vp.Handle)).ViewHeight;
            Assert.True(h1 > 0.0 && !double.IsInfinity(h1) && !double.IsNaN(h1));
            Assert.Equal(originalHeight, h1, 6);

            Run(session, "ZOOM", "1" + new string('0', 308) + "X");
            Assert.False(session.IsRunning);
            double h2 = ((DxfViewport)document.FindEntity(vp.Handle)).ViewHeight;
            Assert.True(h2 > 0.0 && !double.IsInfinity(h2) && !double.IsNaN(h2));
            Assert.Equal(originalHeight, h2, 6);

            // ZOOM Center with two picked points sets ViewHeight to distance between them (25).
            Run(session, "ZOOM", "C", P(1000, 1000), P(0, 0), P(0, 25));
            Assert.False(session.IsRunning);
            Assert.Equal(25.0, ((DxfViewport)document.FindEntity(vp.Handle)).ViewHeight, 6);
        }

        // #61: PAN with moved UCS and Enter at second point uses UCS displacement, not WCS coordinates.
        [Fact]
        public void Pan_EnterAtSecondPointUnderMovedUcs_UsesUcsDisplacement()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadView view = session.CommandView;
            view.ZoomTo(new DisplayBox(-50, -50, 150, 150), 0.0);
            Run(session, "UCS", P(100, 0), Enter);
            DisplayBox before = view.VisibleBox;
            double beforeCx = (before.MinX + before.MaxX) * 0.5;

            Run(session, "-PAN", "10,0", Enter);

            Assert.False(session.IsRunning);
            DisplayBox after = view.VisibleBox;
            double afterCx = (after.MinX + after.MaxX) * 0.5;
            Assert.Equal(beforeCx - 10.0, afterCx, 6);
        }

        // #66: XLINE Offset with 2-point distance overflowing to +Infinity must be rejected and not crash DxfXline.
        [Fact]
        public void Xline_OffsetTwoPointsOverflowingInfinity_RefusesDistance()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.ApplyEdit("add-line", null, s => s.Append(document.ModelSpace, line));
            CadCommandSession session = Session(document);

            Run(session, "XLINE", "O", P(0, 0), P(1e155, 0), "5", new[] { line.Handle }, P(5, 5), Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(CadCommandOutcome.Completed, session.LastOutcome);
            Assert.Single(All<DxfXline>(document.ModelSpace));
        }

        // #68a: REVCLOUD Modify on flat CCW rectangle erasing top edge produces outward bulges (positive on CCW loop).
        [Fact]
        public void Revcloud_ModifyFlatPolylineErasingFromEnd_KeepsOutwardBulgeOrientation()
        {
            CadDocument document = Blank();
            var rect = new DxfPolyline { Closed = true };
            rect.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            rect.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            rect.AddVertexAt(2, new GeoPoint2(100, 60), 0, 0, 0);
            rect.AddVertexAt(3, new GeoPoint2(0, 60), 0, 0, 0);
            document.ApplyEdit("add-rect", null, s => s.Append(document.ModelSpace, rect));

            CadCommandSession session = Session(document);
            // S = (0,10) (param ~3.833), E = (100,10) (param ~1.167), path goes over top through (50,80), pick top (50,60) to erase.
            // Picked (50,60) has param 2.5, which lies in (to=1.167 .. from=3.833), so erasesFromStart == false!
            Run(
                session,
                "REVCLOUDARCVARIANCE",
                "0",
                "REVCLOUD",
                "A",
                "10",
                "M",
                P(0, 10),
                P(50, 80),
                P(100, 10),
                P(50, 60),
                "N"
            );

            Assert.False(session.IsRunning);
            DxfPolyline cloud = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            // For a CCW loop (area > 0), outward revision cloud arcs have positive bulge!
            double newArcBulge = Enumerable
                .Range(0, cloud.NumberOfVertices)
                .Select(i => cloud.GetBulgeAt(i))
                .First(b => Math.Abs(b) > 1E-6);
            Assert.True(newArcBulge > 0.0, $"Expected positive (outward) bulge, got {newArcBulge}");
        }

        // #68b: CCW polygonal REVCLOUD at large coordinates (1e10, 1e10) avoids shoelace cancellation and keeps positive outward bulge.
        [Fact]
        public void Revcloud_AtLargeCoordinates_ProducesOutwardBulges()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            double x0 = 1e10;
            double y0 = 1e10;

            Run(
                session,
                "REVCLOUDARCVARIANCE",
                "0",
                "REVCLOUD",
                "A",
                "10",
                "P",
                P(x0, y0),
                P(x0 + 50, y0),
                P(x0 + 50, y0 + 50),
                P(x0, y0 + 50),
                Enter
            );

            Assert.False(session.IsRunning);
            DxfPolyline cloud = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            double firstBulge = cloud.GetBulgeAt(0);
            Assert.True(firstBulge > 0.0, $"Expected positive (outward) bulge at 1e10, got {firstBulge}");
        }

        // #70: SPLINEDIT Refine -> Add outside parameter range must preserve HasFitData and not push empty undo mark; Join no-op must not break Undo.
        [Fact]
        public void Splinedit_RefineAddAtEndpointAndNoOpJoin_PreserveFitDataAndUndoStack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SPLINE", P(0, 0), P(10, 0), P(20, 10), Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.True(spline.HasFitData);

            // Edit vertex -> Add at (-5,0) projects to StartParam (not strictly inside): must keep HasFitData!
            Run(session, "SPLINEDIT", new[] { spline.Handle }, "E", "A", P(-5, 0), Enter, "X", "X");
            Assert.False(session.IsRunning);
            Assert.True(((DxfSpline)document.FindEntity(spline.Handle)).HasFitData);

            // Add a disjoint line, then in SPLINEDIT: Fit tolerance = 0.2, then Join (0 joined), then Undo -> must undo Fit tolerance!
            var disjoint = new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(10, 100, 0));
            document.ApplyEdit("add-line", null, s => s.Append(document.ModelSpace, disjoint));

            Run(
                session,
                "SPLINEDIT",
                new[] { spline.Handle },
                "F",
                "L",
                "0.2",
                "X",
                "J",
                new[] { disjoint.Handle },
                Enter,
                "U",
                "X"
            );
            Assert.False(session.IsRunning);
            Assert.Equal(0.0, ((DxfSpline)document.FindEntity(spline.Handle)).FitTolerance, 6);
        }

        // #72: WIPEOUT Frames choosing current value on clean drawing must not dirty undo/IsModified.
        [Fact]
        public void Wipeout_FramesKeepingCurrentValue_DoesNotCreateEmptyUndoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.False(document.CanUndo);
            Assert.False(document.IsModified);

            Run(session, "WIPEOUT", "F", Enter);

            Assert.False(session.IsRunning);
            Assert.False(document.CanUndo);
            Assert.False(document.IsModified);
        }
    }
}
