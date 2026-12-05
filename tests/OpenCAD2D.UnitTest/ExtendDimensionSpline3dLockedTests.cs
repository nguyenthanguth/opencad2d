using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXTEND of linear/rotated/aligned dimensions, EXTEND of spline-fit 3D polylines, and locked-layer refusal wording
    /// in EXTEND and TRIM, measured against AutoCAD 2021's console (accoreconsole).
    /// </summary>
    public sealed class ExtendDimensionSpline3dLockedTests
    {
        private static CadDocument Drawing(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "extend-misc20.dxf");
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static void UndoesToTheBytes(CadDocument document, string before, string step)
        {
            Assert.Equal(step, document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void ExtendLinearDimension_MovesOriginNearerPickAlongOriginLine_AndRemeasuresInOneUndoStep()
        {
            // AutoCAD 2021 (accoreconsole dim2/dim3): horizontal DIMLINEAR (0,0)-(10,5), dimline (5,20).
            // Extending treats the segment (13)-(14) as the extended line; whichever origin the pick projects closer to
            // moves along that line to the boundary, DimLinePoint updates when XLine2 moves, and measurement updates.
            var right = new DxfLine(new GeoPoint3(25, -20, 0), new GeoPoint3(25, 40, 0));
            var left = new DxfLine(new GeoPoint3(-15, -20, 0), new GeoPoint3(-15, 40, 0));
            var sloped = new DxfLine(new GeoPoint3(20, -10, 0), new GeoPoint3(30, 40, 0));
            var implied = new DxfLine(new GeoPoint3(25, 50, 0), new GeoPoint3(25, 60, 0));
            CadDocument document = Drawing(right, left, sloped, implied);
            Start(document, "DIMLINEAR", P(0, 0), P(10, 5), P(5, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            string handle = dim.Handle;
            string before = document.Database.ToText();

            // Pick near right extension line -> XLine2Point (14) moves to (25, 12.5), DimLinePoint (10) to (25, 20),
            // TextPosition.X moves to midpoint 12.5, Measurement (42) = 25.0.
            Start(document, "EXTEND", "MO", "S", new[] { right.Handle }, Enter, P(10, 12), Enter);
            DxfRotatedDimension afterRight = Entity<DxfRotatedDimension>(document, handle);
            Near(new GeoPoint3(0, 0, 0), afterRight.XLine1Point, 1E-4);
            Near(new GeoPoint3(25, 12.5, 0), afterRight.XLine2Point, 1E-4);
            Near(new GeoPoint3(25, 20, 0), afterRight.DimLinePoint, 1E-4);
            Assert.Equal(12.5, afterRight.TextPosition.X, 3);
            Assert.Equal(25.0, afterRight.Measurement, 4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Pick near left extension line -> XLine1Point (13) moves to (-15, -7.5), DimLinePoint stays (10, 20),
            // TextPosition.X moves to midpoint -2.5, Measurement = 25.0.
            Start(document, "EXTEND", "MO", "S", new[] { left.Handle }, Enter, P(0, 10), Enter);
            DxfRotatedDimension afterLeft = Entity<DxfRotatedDimension>(document, handle);
            Near(new GeoPoint3(-15, -7.5, 0), afterLeft.XLine1Point, 1E-4);
            Near(new GeoPoint3(10, 5, 0), afterLeft.XLine2Point, 1E-4);
            Near(new GeoPoint3(10, 20, 0), afterLeft.DimLinePoint, 1E-4);
            Assert.Equal(-2.5, afterLeft.TextPosition.X, 3);
            Assert.Equal(25.0, afterLeft.Measurement, 4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Pick (2, 20) on dimension line projects closer to (10, 5) than (0, 0) along (0,0)-(10,5), so XLine2 moves.
            Start(document, "EXTEND", "MO", "S", new[] { right.Handle }, Enter, P(2, 20), Enter);
            Near(new GeoPoint3(25, 12.5, 0), Entity<DxfRotatedDimension>(document, handle).XLine2Point, 1E-4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Sloped boundary (20,-10)-(30,40) meets line y = 0.5x at (24.4444, 12.2222).
            Start(document, "EXTEND", "MO", "S", new[] { sloped.Handle }, Enter, P(10, 12), Enter);
            DxfRotatedDimension afterSloped = Entity<DxfRotatedDimension>(document, handle);
            Near(new GeoPoint3(22.0 / 0.9, 11.0 / 0.9, 0), afterSloped.XLine2Point, 1E-4);
            Near(new GeoPoint3(22.0 / 0.9, 20, 0), afterSloped.DimLinePoint, 1E-4);
            Assert.Equal(22.0 / 0.9, afterSloped.Measurement, 4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Edge=None against implied boundary misses; Edge=Extend extends to (25, 12.5).
            CadCommandSession missImplied = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                new[] { implied.Handle },
                Enter,
                "E",
                "N",
                P(10, 12),
                Enter
            );
            Assert.Contains("Path does not intersect with the bounding edge.", missImplied.History);
            Assert.Equal(before, document.Database.ToText());

            Start(document, "EXTEND", "MO", "S", new[] { implied.Handle }, Enter, "E", "E", P(10, 12), Enter);
            Near(new GeoPoint3(25, 12.5, 0), Entity<DxfRotatedDimension>(document, handle).XLine2Point, 1E-4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Boundary only behind the picked direction writes "No edge in that direction.".
            CadCommandSession behind = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                new[] { left.Handle },
                Enter,
                P(10, 12),
                Enter
            );
            Assert.Contains("No edge in that direction.", behind.History);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void ExtendRotatedAndAlignedDimensions_UpdateOriginsDimLineAndMeasurement_AndPreserveCustomText()
        {
            // Vertical DIMLINEAR: (50,0)-(55,10), dimline (70,5), boundary y=25 -> XLine2=(62.5,25), DimLine=(70,25), 42=25.
            var topWall = new DxfLine(new GeoPoint3(40, 25, 0), new GeoPoint3(80, 25, 0));
            CadDocument vertDoc = Drawing(topWall);
            Start(vertDoc, "DIMLINEAR", P(50, 0), P(55, 10), P(70, 5));
            string vertHandle = Assert.Single(All<DxfRotatedDimension>(vertDoc.ModelSpace)).Handle;
            Start(vertDoc, "EXTEND", "MO", "S", new[] { topWall.Handle }, Enter, P(65, 10), Enter);
            DxfRotatedDimension vertAfter = Entity<DxfRotatedDimension>(vertDoc, vertHandle);
            Near(new GeoPoint3(62.5, 25, 0), vertAfter.XLine2Point, 1E-4);
            Near(new GeoPoint3(70, 25, 0), vertAfter.DimLinePoint, 1E-4);
            Assert.Equal(25.0, vertAfter.Measurement, 4);

            // DIMROTATED 30 deg: (0,50)-(10,55), dimline (0,70), boundary x=25 and x=-15 (AutoCAD dim3 T5).
            var rotRight = new DxfLine(new GeoPoint3(25, 40, 0), new GeoPoint3(25, 90, 0));
            var rotLeft = new DxfLine(new GeoPoint3(-15, 30, 0), new GeoPoint3(-15, 90, 0));
            CadDocument rotDoc = Drawing(rotRight, rotLeft);
            Start(rotDoc, "DIMLINEAR", P(0, 50), P(10, 55), "R", "30", P(0, 70));
            DxfRotatedDimension rotDim = Assert.Single(All<DxfRotatedDimension>(rotDoc.ModelSpace));
            string rotHandle = rotDim.Handle;
            GeoPoint3 rotInitDimLine = rotDim.DimLinePoint;
            string rotBefore = rotDoc.Database.ToText();

            // Pick on the 2nd extension line of the 30-deg rotated dimension (runs from (10,55) along (-0.5, 0.866)).
            Start(rotDoc, "EXTEND", "MO", "S", new[] { rotRight.Handle }, Enter, P(5, 63.66), Enter);
            DxfRotatedDimension rotAfter2 = Entity<DxfRotatedDimension>(rotDoc, rotHandle);
            Near(new GeoPoint3(25, 62.5, 0), rotAfter2.XLine2Point, 1E-4);
            Near(new GeoPoint3(15.5024, 78.9503, 0), rotAfter2.DimLinePoint, 1E-3);
            Assert.Equal(27.9006, rotAfter2.Measurement, 3);
            UndoesToTheBytes(rotDoc, rotBefore, "EXTEND");

            // Pick on the 1st extension line (runs from (0,50) along (-0.5, 0.866)).
            Start(rotDoc, "EXTEND", "MO", "S", new[] { rotLeft.Handle }, Enter, P(-2.5, 54.33), Enter);
            DxfRotatedDimension rotAfter1 = Entity<DxfRotatedDimension>(rotDoc, rotHandle);
            Near(new GeoPoint3(-15, 42.5, 0), rotAfter1.XLine1Point, 1E-4);
            Near(rotInitDimLine, rotAfter1.DimLinePoint, 1E-4);
            Assert.Equal(27.9006, rotAfter1.Measurement, 3);
            UndoesToTheBytes(rotDoc, rotBefore, "EXTEND");

            // DIMALIGNED: (50,50)-(60,60), dimline (40,70), boundaries x=80 and x=30 (AutoCAD dim3 T6).
            var aliRight = new DxfLine(new GeoPoint3(80, 50, 0), new GeoPoint3(80, 100, 0));
            var aliLeft = new DxfLine(new GeoPoint3(30, 0, 0), new GeoPoint3(30, 70, 0));
            CadDocument aliDoc = Drawing(aliRight, aliLeft);
            Start(aliDoc, "DIMALIGNED", P(50, 50), P(60, 60), P(40, 70));
            DxfAlignedDimension aliDim = Assert.Single(All<DxfAlignedDimension>(aliDoc.ModelSpace));
            string aliHandle = aliDim.Handle;
            string aliBefore = aliDoc.Database.ToText();

            Start(aliDoc, "EXTEND", "MO", "S", new[] { aliRight.Handle }, Enter, P(58, 62), Enter);
            DxfAlignedDimension aliAfter2 = Entity<DxfAlignedDimension>(aliDoc, aliHandle);
            Near(new GeoPoint3(80, 80, 0), aliAfter2.XLine2Point, 1E-4);
            Near(new GeoPoint3(65, 95, 0), aliAfter2.DimLinePoint, 1E-4);
            Assert.Equal(42.4264, aliAfter2.Measurement, 3);
            UndoesToTheBytes(aliDoc, aliBefore, "EXTEND");

            Start(aliDoc, "EXTEND", "MO", "S", new[] { aliLeft.Handle }, Enter, P(48, 52), Enter);
            DxfAlignedDimension aliAfter1 = Entity<DxfAlignedDimension>(aliDoc, aliHandle);
            Near(new GeoPoint3(30, 30, 0), aliAfter1.XLine1Point, 1E-4);
            Near(new GeoPoint3(45, 75, 0), aliAfter1.DimLinePoint, 1E-4);
            Assert.Equal(42.4264, aliAfter1.Measurement, 3);
            UndoesToTheBytes(aliDoc, aliBefore, "EXTEND");

            // Custom text position stays fixed when extending (AutoCAD dim3 T8).
            var txtWall = new DxfLine(new GeoPoint3(125, 40, 0), new GeoPoint3(125, 90, 0));
            CadDocument txtDoc = Drawing(txtWall);
            Start(txtDoc, "DIMLINEAR", P(100, 50), P(110, 50), P(105, 70));
            string txtHandle = Assert.Single(All<DxfRotatedDimension>(txtDoc.ModelSpace)).Handle;
            Start(txtDoc, "DIMTEDIT", P(105, 70), P(102, 75));
            Start(txtDoc, "EXTEND", "MO", "S", new[] { txtWall.Handle }, Enter, P(110, 60), Enter);
            DxfRotatedDimension txtAfter = Entity<DxfRotatedDimension>(txtDoc, txtHandle);
            Assert.False(txtAfter.UsingDefaultTextPosition);
            Near(new GeoPoint3(102, 75, 0), txtAfter.TextPosition, 1E-3);
            Near(new GeoPoint3(125, 50, 0), txtAfter.XLine2Point, 1E-4);
            Assert.Equal(25.0, txtAfter.Measurement, 4);

            // Oblique DIMLINEAR keeps its slant and updates DimLinePoint along the oblique line (AutoCAD dim3 T7).
            var oblWall = new DxfLine(new GeoPoint3(125, -10, 0), new GeoPoint3(125, 40, 0));
            CadDocument oblDoc = Drawing(oblWall);
            Start(oblDoc, "DIMLINEAR", P(100, 0), P(110, 0), P(105, 20));
            string oblHandle = Assert.Single(All<DxfRotatedDimension>(oblDoc.ModelSpace)).Handle;
            Start(oblDoc, "DIMEDIT", "O", new[] { oblHandle }, Enter, "20");
            // Hover preview returns non-empty display items, and in-command Undo takes back the pick.
            CadCommandSession oblSession = Start(oblDoc, "EXTEND", "MO", "S", new[] { oblWall.Handle }, Enter);
            Assert.NotEmpty(oblSession.Prompt.Preview.Items(P(110, 0)));
            Run(oblSession, P(110, 0), Enter);
            DxfRotatedDimension oblAfter = Entity<DxfRotatedDimension>(oblDoc, oblHandle);
            Near(new GeoPoint3(125, 0, 0), oblAfter.XLine2Point, 1E-4);
            Near(new GeoPoint3(179.9495, 20, 0), oblAfter.DimLinePoint, 1E-3);
            Assert.Equal(25.0, oblAfter.Measurement, 4);

            // Fence and Crossing in EXTEND also extend a linear dimension (AutoCAD dim4 T10).
            var fcWall = new DxfLine(new GeoPoint3(25, -20, 0), new GeoPoint3(25, 40, 0));
            CadDocument fcDoc = Drawing(fcWall);
            Start(fcDoc, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 20));
            string fcHandle = Assert.Single(All<DxfRotatedDimension>(fcDoc.ModelSpace)).Handle;
            string fcBefore = fcDoc.Database.ToText();

            Start(fcDoc, "EXTEND", "MO", "S", new[] { fcWall.Handle }, Enter, "F", P(8, 15), P(8, 25), Enter, Enter);
            Near(new GeoPoint3(25, 0, 0), Entity<DxfRotatedDimension>(fcDoc, fcHandle).XLine2Point, 1E-4);
            UndoesToTheBytes(fcDoc, fcBefore, "EXTEND");

            Start(fcDoc, "EXTEND", "MO", "S", new[] { fcWall.Handle }, Enter, "C", P(7, 15), P(11, 25), Enter);
            Near(new GeoPoint3(25, 0, 0), Entity<DxfRotatedDimension>(fcDoc, fcHandle).XLine2Point, 1E-4);
            UndoesToTheBytes(fcDoc, fcBefore, "EXTEND");

            // Angular dimension is still refused with "Cannot EXTEND this object." (AutoCAD dim4 T9).
            var angWall = new DxfLine(new GeoPoint3(30, -10, 0), new GeoPoint3(30, 30, 0));
            CadDocument angDoc = Drawing(angWall);
            Start(angDoc, "DIMANGULAR", Enter, P(0, 0), P(10, 0), P(0, 10), P(5, 5));
            CadCommandSession angSession = Start(
                angDoc,
                "EXTEND",
                "MO",
                "S",
                new[] { angWall.Handle },
                Enter,
                P(5, 5),
                Enter
            );
            Assert.Contains("Cannot EXTEND this object.", angSession.History);
        }

        [Fact]
        public void ExtendSplineFitThreeDPolyline_AddsControlVertexAndRefitsMatchingAutoCadProbe()
        {
            // AutoCAD 2021 (accoreconsole spl3d): 3DPOLY (0,0,0),(10,5,0),(20,0,0),(30,0,0), PEDIT Spline
            // (SPLINETYPE=6, SPLINESEGS=8 -> 9 fit + 4 control = 13 vertices).
            // EXTEND to x=50 adds control vertex (50,0,0) and refits to 17 fit + 5 control = 22 vertices, end (50,0,0).
            // EXTEND start to x=-20 prepends control vertex (-20,-10,0) and refits to 17 fit + 5 control = 22 vertices.
            var right = new DxfLine(new GeoPoint3(50, -50, 0), new GeoPoint3(50, 50, 0));
            var left = new DxfLine(new GeoPoint3(-20, -50, 0), new GeoPoint3(-20, 50, 0));
            var miss = new DxfLine(new GeoPoint3(50, 10, 0), new GeoPoint3(50, 20, 0));
            var fitted3d = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 5, 0),
                    new GeoPoint3(20, 0, 0),
                    new GeoPoint3(30, 0, 0),
                },
                false
            );
            CadDocument document = Drawing(right, left, miss, fitted3d);
            document.Database.Splinetype = 6;
            document.Database.Splinesegs = 8;
            fitted3d.SplineFit();
            document.Regen();
            string handle = fitted3d.Handle;
            string before = document.Database.ToText();

            // Extend end to x=50
            CadCommandSession endSession = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                new[] { right.Handle },
                Enter,
                P(29.5, 0),
                Enter
            );
            Assert.DoesNotContain("Cannot EXTEND this object.", endSession.History);
            DxfPolyline3d afterEnd = Entity<DxfPolyline3d>(document, handle);
            Assert.Equal(DxfPoly3dType.CubicSplinePoly, afterEnd.PolyType);
            List<DxfPolylineVertex3d> fitEnd = afterEnd.Where(v => v.VertexType == DxfVertex3dType.FitVertex).ToList();
            List<DxfPolylineVertex3d> ctrlEnd = afterEnd
                .Where(v => v.VertexType == DxfVertex3dType.ControlVertex)
                .ToList();
            Assert.Equal(17, fitEnd.Count);
            Assert.Equal(5, ctrlEnd.Count);
            Assert.Equal(22, afterEnd.Count());
            Near(new GeoPoint3(0, 0, 0), fitEnd[0].Position, 1E-4);
            Near(new GeoPoint3(50, 0, 0), fitEnd[fitEnd.Count - 1].Position, 1E-4);
            Near(new GeoPoint3(50, 0, 0), ctrlEnd[ctrlEnd.Count - 1].Position, 1E-4);
            Near(new GeoPoint3(50, 0, 0), afterEnd.EndPoint, 1E-4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Extend start to x=-20 along first control-frame segment (10,5,0)->(0,0,0) -> (-20,-10,0).
            Start(document, "EXTEND", "MO", "S", new[] { left.Handle }, Enter, P(0.5, 0.25), Enter);
            DxfPolyline3d afterStart = Entity<DxfPolyline3d>(document, handle);
            List<DxfPolylineVertex3d> fitStart = afterStart
                .Where(v => v.VertexType == DxfVertex3dType.FitVertex)
                .ToList();
            List<DxfPolylineVertex3d> ctrlStart = afterStart
                .Where(v => v.VertexType == DxfVertex3dType.ControlVertex)
                .ToList();
            Assert.Equal(17, fitStart.Count);
            Assert.Equal(5, ctrlStart.Count);
            Near(new GeoPoint3(-20, -10, 0), fitStart[0].Position, 1E-4);
            Near(new GeoPoint3(-20, -10, 0), ctrlStart[0].Position, 1E-4);
            Near(new GeoPoint3(-20, -10, 0), afterStart.StartPoint, 1E-4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Refits using current SPLINETYPE and SPLINESEGS (AutoCAD spl3d P3: fitted 5/4, extended with 6/8 -> 6/17).
            document.Database.Splinetype = 5;
            document.Database.Splinesegs = 4;
            Entity<DxfPolyline3d>(document, handle).SplineFit();
            document.Regen();
            document.Database.Splinetype = 6;
            document.Database.Splinesegs = 8;
            Start(document, "EXTEND", "MO", "S", new[] { right.Handle }, Enter, P(29.5, 0), Enter);
            DxfPolyline3d refit = Entity<DxfPolyline3d>(document, handle);
            Assert.Equal(DxfPoly3dType.CubicSplinePoly, refit.PolyType);
            Assert.Equal(17, refit.Count(v => v.VertexType == DxfVertex3dType.FitVertex));
            Assert.Equal(5, refit.Count(v => v.VertexType == DxfVertex3dType.ControlVertex));
            Assert.True(document.Undo());

            // Miss ahead writes "Path does not intersect with the bounding edge." (AutoCAD extra.txt).
            CadCommandSession missSession = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                new[] { miss.Handle },
                Enter,
                P(29.5, 0),
                Enter
            );
            Assert.Contains("Path does not intersect with the bounding edge.", missSession.History);

            // Closed spline-fit 3D polyline still refuses with "Cannot extend a closed polyline.".
            var closed3d = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { new GeoPoint3(0, 40, 0), new GeoPoint3(10, 45, 0), new GeoPoint3(20, 40, 0) },
                true
            );
            var closedEdge = new DxfLine(new GeoPoint3(50, -50, 0), new GeoPoint3(50, 50, 0));
            CadDocument closedDoc = Drawing(closedEdge, closed3d);
            closed3d.SplineFit();
            closedDoc.Regen();
            GeoPoint3 onClosed = closed3d.StartPoint;
            CadCommandSession closedSession = Start(
                closedDoc,
                "EXTEND",
                "MO",
                "S",
                new[] { closedEdge.Handle },
                Enter,
                P(onClosed.X, onClosed.Y),
                Enter
            );
            Assert.Contains("Cannot extend a closed polyline.", closedSession.History);
        }

        [Fact]
        public void ExtendAndTrim_OnLockedLayers_WriteAutoCadCountWordingForSingleAndMultiplePicks()
        {
            // AutoCAD 2021 (accoreconsole locked2/extra/quickdim):
            // Single pick on a locked layer -> "1 was on a locked layer." (EXTEND and TRIM, Quick and Standard).
            // Fence / Crossing hitting 1 locked -> "1 was on a locked layer."; 2 locked -> "2 were on a locked layer."
            // (and unlocked objects in the same batch still extend/trim; same locked polyline crossed twice counts as 1).
            // TRIM eRase -> "1 was on a locked layer." / "2 were on a locked layer.".
            var u1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var l1 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0)) { Layer = "LK" };
            var l2 = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0)) { Layer = "LK" };
            var b1 = new DxfLine(new GeoPoint3(20, -10, 0), new GeoPoint3(20, 30, 0));
            var c1 = new DxfLine(new GeoPoint3(5, -10, 0), new GeoPoint3(5, 30, 0));
            var lockedPoly = new DxfPolyline { Layer = "LK" };
            lockedPoly.AddVertexAt(0, P(0, 40), 0, 0, 0);
            lockedPoly.AddVertexAt(1, P(10, 40), 0, 0, 0);
            lockedPoly.AddVertexAt(2, P(10, 50), 0, 0, 0);
            lockedPoly.AddVertexAt(3, P(0, 50), 0, 0, 0);
            CadDocument document = Drawing(u1, l1, l2, b1, c1, lockedPoly);
            document.Database.LayerTable["LK"].IsLocked = true;
            document.Regen();
            string before = document.Database.ToText();

            // Single picks: EXTEND Quick/Standard and TRIM Quick/Standard + Shift-select
            CadCommandSession extQ = Start(document, "EXTEND", "MO", "Q", P(8, 10), Enter);
            Assert.Contains("1 was on a locked layer.", extQ.History);
            Assert.DoesNotContain("Object is on a locked layer.", extQ.History);

            CadCommandSession extS = Start(document, "EXTEND", "MO", "S", new[] { b1.Handle }, Enter, P(8, 10), Enter);
            Assert.Contains("1 was on a locked layer.", extS.History);
            Assert.DoesNotContain("Object is on a locked layer.", extS.History);

            CadCommandSession trmQ = Start(document, "TRIM", "MO", "Q", P(8, 10), Enter);
            Assert.Contains("1 was on a locked layer.", trmQ.History);
            Assert.DoesNotContain("Object is on a locked layer.", trmQ.History);

            CadCommandSession trmS = Start(document, "TRIM", "MO", "S", new[] { c1.Handle }, Enter, P(8, 10), Enter);
            Assert.Contains("1 was on a locked layer.", trmS.History);
            Assert.DoesNotContain("Object is on a locked layer.", trmS.History);

            CadCommandSession trmShift = Start(document, "TRIM", "MO", "Q");
            trmShift.Feed(P(8, 10), true);
            Run(trmShift, Enter);
            Assert.Contains("1 was on a locked layer.", trmShift.History);

            // Fence 1 locked and 2 locked in EXTEND and TRIM
            CadCommandSession extF1 = Start(document, "EXTEND", "MO", "Q", "F", P(8, 8), P(8, 12), Enter, Enter);
            Assert.Contains("1 was on a locked layer.", extF1.History);
            Assert.DoesNotContain("Object is on a locked layer.", extF1.History);

            CadCommandSession extF2 = Start(document, "EXTEND", "MO", "Q", "F", P(8, 8), P(8, 22), Enter, Enter);
            Assert.Contains("2 were on a locked layer.", extF2.History);
            Assert.DoesNotContain("1 was on a locked layer.", extF2.History);

            // Fence hitting the same locked polyline twice counts as 1 object.
            CadCommandSession extFPoly = Start(document, "EXTEND", "MO", "Q", "F", P(5, 38), P(5, 52), Enter, Enter);
            Assert.Contains("1 was on a locked layer.", extFPoly.History);
            Assert.DoesNotContain("2 were on a locked layer.", extFPoly.History);

            // Fence hitting 1 unlocked + 2 locked: extends unlocked line AND reports "2 were on a locked layer.".
            CadCommandSession extFMix = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                new[] { b1.Handle },
                Enter,
                "F",
                P(8, -2),
                P(8, 22),
                Enter,
                Enter
            );
            Assert.Contains("2 were on a locked layer.", extFMix.History);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfLine>(document, u1.Handle).EndPoint, 1E-4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Crossing 2 locked in EXTEND and TRIM
            CadCommandSession extC2 = Start(document, "EXTEND", "MO", "Q", "C", P(7, 8), P(9, 22), Enter);
            Assert.Contains("2 were on a locked layer.", extC2.History);
            Assert.DoesNotContain("1 was on a locked layer.", extC2.History);

            CadCommandSession trmF2 = Start(
                document,
                "TRIM",
                "MO",
                "S",
                new[] { c1.Handle },
                Enter,
                "F",
                P(8, 8),
                P(8, 22),
                Enter,
                Enter
            );
            Assert.Contains("2 were on a locked layer.", trmF2.History);
            Assert.DoesNotContain("1 was on a locked layer.", trmF2.History);

            CadCommandSession trmC2 = Start(
                document,
                "TRIM",
                "MO",
                "S",
                new[] { c1.Handle },
                Enter,
                "C",
                P(7, 8),
                P(9, 22),
                Enter
            );
            Assert.Contains("2 were on a locked layer.", trmC2.History);
            Assert.DoesNotContain("1 was on a locked layer.", trmC2.History);

            // TRIM eRase: 1 locked and 2 locked
            CadCommandSession trmErase1 = Start(document, "TRIM", "MO", "Q", "R", new[] { l1.Handle }, Enter, Enter);
            Assert.Contains("1 was on a locked layer.", trmErase1.History);
            Assert.DoesNotContain("Object is on a locked layer.", trmErase1.History);

            CadCommandSession trmErase2 = Start(
                document,
                "TRIM",
                "MO",
                "Q",
                "R",
                new[] { l1.Handle, l2.Handle },
                Enter,
                Enter
            );
            Assert.Contains("2 were on a locked layer.", trmErase2.History);
            Assert.DoesNotContain("Object is on a locked layer.", trmErase2.History);

            Assert.Equal(before, document.Database.ToText());
        }
    }
}
