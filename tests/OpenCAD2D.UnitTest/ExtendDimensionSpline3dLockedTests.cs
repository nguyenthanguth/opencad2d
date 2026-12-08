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
            // TextPosition.X moves to midpoint 12.5, Measurement (42) = 25.0. Not associative: nothing is untied.
            CadCommandSession extendRight = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                "B",
                new[] { right.Handle },
                Enter,
                P(10, 12),
                Enter
            );
            Assert.DoesNotContain("Dimension extension disassociated.", extendRight.History);
            DxfRotatedDimension afterRight = Entity<DxfRotatedDimension>(document, handle);
            Near(new GeoPoint3(0, 0, 0), afterRight.XLine1Point, 1E-4);
            Near(new GeoPoint3(25, 12.5, 0), afterRight.XLine2Point, 1E-4);
            Near(new GeoPoint3(25, 20, 0), afterRight.DimLinePoint, 1E-4);
            Assert.Equal(12.5, afterRight.TextPosition.X, 3);
            Assert.Equal(25.0, afterRight.Measurement, 4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Pick near left extension line -> XLine1Point (13) moves to (-15, -7.5), DimLinePoint stays (10, 20),
            // TextPosition.X moves to midpoint -2.5, Measurement = 25.0.
            Start(document, "EXTEND", "MO", "S", "B", new[] { left.Handle }, Enter, P(0, 10), Enter);
            DxfRotatedDimension afterLeft = Entity<DxfRotatedDimension>(document, handle);
            Near(new GeoPoint3(-15, -7.5, 0), afterLeft.XLine1Point, 1E-4);
            Near(new GeoPoint3(10, 5, 0), afterLeft.XLine2Point, 1E-4);
            Near(new GeoPoint3(10, 20, 0), afterLeft.DimLinePoint, 1E-4);
            Assert.Equal(-2.5, afterLeft.TextPosition.X, 3);
            Assert.Equal(25.0, afterLeft.Measurement, 4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Pick (2, 20) on dimension line projects closer to (10, 5) than (0, 0) along (0,0)-(10,5), so XLine2 moves.
            Start(document, "EXTEND", "MO", "S", "B", new[] { right.Handle }, Enter, P(2, 20), Enter);
            Near(new GeoPoint3(25, 12.5, 0), Entity<DxfRotatedDimension>(document, handle).XLine2Point, 1E-4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Sloped boundary (20,-10)-(30,40) meets line y = 0.5x at (24.4444, 12.2222).
            Start(document, "EXTEND", "MO", "S", "B", new[] { sloped.Handle }, Enter, P(10, 12), Enter);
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
                "B",
                new[] { implied.Handle },
                Enter,
                "E",
                "N",
                P(10, 12),
                Enter
            );
            Assert.Contains("Path does not intersect with the bounding edge.", missImplied.History);
            Assert.Equal(before, document.Database.ToText());

            Start(document, "EXTEND", "MO", "S", "B", new[] { implied.Handle }, Enter, "E", "E", P(10, 12), Enter);
            Near(new GeoPoint3(25, 12.5, 0), Entity<DxfRotatedDimension>(document, handle).XLine2Point, 1E-4);
            UndoesToTheBytes(document, before, "EXTEND");

            // Boundary only behind the picked direction writes "No edge in that direction.".
            CadCommandSession behind = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                "B",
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
            Start(vertDoc, "EXTEND", "MO", "S", "B", new[] { topWall.Handle }, Enter, P(65, 10), Enter);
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
            Start(rotDoc, "EXTEND", "MO", "S", "B", new[] { rotRight.Handle }, Enter, P(5, 63.66), Enter);
            DxfRotatedDimension rotAfter2 = Entity<DxfRotatedDimension>(rotDoc, rotHandle);
            Near(new GeoPoint3(25, 62.5, 0), rotAfter2.XLine2Point, 1E-4);
            Near(new GeoPoint3(15.5024, 78.9503, 0), rotAfter2.DimLinePoint, 1E-3);
            Assert.Equal(27.9006, rotAfter2.Measurement, 3);
            UndoesToTheBytes(rotDoc, rotBefore, "EXTEND");

            // Pick on the 1st extension line (runs from (0,50) along (-0.5, 0.866)).
            Start(rotDoc, "EXTEND", "MO", "S", "B", new[] { rotLeft.Handle }, Enter, P(-2.5, 54.33), Enter);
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

            Start(aliDoc, "EXTEND", "MO", "S", "B", new[] { aliRight.Handle }, Enter, P(58, 62), Enter);
            DxfAlignedDimension aliAfter2 = Entity<DxfAlignedDimension>(aliDoc, aliHandle);
            Near(new GeoPoint3(80, 80, 0), aliAfter2.XLine2Point, 1E-4);
            Near(new GeoPoint3(65, 95, 0), aliAfter2.DimLinePoint, 1E-4);
            Assert.Equal(42.4264, aliAfter2.Measurement, 3);
            UndoesToTheBytes(aliDoc, aliBefore, "EXTEND");

            Start(aliDoc, "EXTEND", "MO", "S", "B", new[] { aliLeft.Handle }, Enter, P(48, 52), Enter);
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
            Start(txtDoc, "EXTEND", "MO", "S", "B", new[] { txtWall.Handle }, Enter, P(110, 60), Enter);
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
            CadCommandSession oblSession = Start(oblDoc, "EXTEND", "MO", "S", "B", new[] { oblWall.Handle }, Enter);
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

            Start(
                fcDoc,
                "EXTEND",
                "MO",
                "S",
                "B",
                new[] { fcWall.Handle },
                Enter,
                "F",
                P(8, 15),
                P(8, 25),
                Enter,
                Enter
            );
            Near(new GeoPoint3(25, 0, 0), Entity<DxfRotatedDimension>(fcDoc, fcHandle).XLine2Point, 1E-4);
            UndoesToTheBytes(fcDoc, fcBefore, "EXTEND");

            Start(fcDoc, "EXTEND", "MO", "S", "B", new[] { fcWall.Handle }, Enter, "C", P(7, 15), P(11, 25), Enter);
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
                "B",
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
                "B",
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
            Start(document, "EXTEND", "MO", "S", "B", new[] { left.Handle }, Enter, P(0.5, 0.25), Enter);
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
            Start(document, "EXTEND", "MO", "S", "B", new[] { right.Handle }, Enter, P(29.5, 0), Enter);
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
                "B",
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
                "B",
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

            CadCommandSession extS = Start(
                document,
                "EXTEND",
                "MO",
                "S",
                "B",
                new[] { b1.Handle },
                Enter,
                P(8, 10),
                Enter
            );
            Assert.Contains("1 was on a locked layer.", extS.History);
            Assert.DoesNotContain("Object is on a locked layer.", extS.History);

            CadCommandSession trmQ = Start(document, "TRIM", "MO", "Q", P(8, 10), Enter);
            Assert.Contains("1 was on a locked layer.", trmQ.History);
            Assert.DoesNotContain("Object is on a locked layer.", trmQ.History);

            CadCommandSession trmS = Start(
                document,
                "TRIM",
                "MO",
                "S",
                "T",
                new[] { c1.Handle },
                Enter,
                P(8, 10),
                Enter
            );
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
                "B",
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
                "T",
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
                "T",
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

        [Fact]
        public void ExtendAssociativeLinearDimension_UntiesOnlyMovedOriginAndWritesMessage_AtBothEnds()
        {
            // AutoCAD 2021 (accoreconsole r1.out, DIMASSOC 2):
            // Case A: LINE (0,0)-(10,0), DIMLINEAR snapped to both ends, dimline (5,20), boundary x=25, EXTEND pick (10,12):
            //   writes "Dimension extension disassociated.", 14->(25,0), 42=25.0, only 14 untied.
            //   MOVE line by (0,3) -> 13=(0,3), 14=(25,0), 10=(25,23).
            // Case B: LINE (0,60)-(10,60), DIMLINEAR snapped to both ends, dimline (5,80), boundary x=-15, EXTEND pick (0,70):
            //   writes "Dimension extension disassociated.", 13->(-15,60), 42=25.0, only 13 untied.
            //   MOVE line by (0,3) -> 13=(-15,60), 14=(10,63), 10=(10,83).
            var snaps = new ObjectSnap(Tolerance.Default) { Modes = CadSnapModes.Endpoint };
            Action<CadCommandSession, GeoPoint2> snap = (s, cursor) =>
            {
                CadSnapResult hit = snaps.Snap(s.Document.GetPickIndex(s.Document.ModelSpace), cursor, 2.0);
                Assert.NotEqual(CadSnapKind.None, hit.Kind);
                Assert.True(s.Feed(hit, false));
            };

            // Case A: extend XLine2 (PointIndex 1), keeping XLine1 (PointIndex 0) tied.
            var right = new DxfLine(new GeoPoint3(25, -20, 0), new GeoPoint3(25, 40, 0));
            var farRight = new DxfLine(new GeoPoint3(35, -20, 0), new GeoPoint3(35, 40, 0));
            var farLeft = new DxfLine(new GeoPoint3(-15, -20, 0), new GeoPoint3(-15, 40, 0));
            CadDocument docA = Drawing(right, farRight, farLeft);
            CadCommandSession setupA = Start(docA, "LINE", P(0, 0), P(10, 0), Enter);
            string lineA = All<DxfLine>(docA.ModelSpace)
                .Single(l => Math.Abs(l.StartPoint.X) < 1E-6 && Math.Abs(l.EndPoint.X - 10.0) < 1E-6)
                .Handle;
            Run(setupA, "DIMLINEAR");
            snap(setupA, P(0.1, 0));
            snap(setupA, P(9.9, 0));
            Run(setupA, P(5, 20));
            DxfRotatedDimension dimA = Assert.Single(All<DxfRotatedDimension>(docA.ModelSpace));
            string dimAHandle = dimA.Handle;
            Assert.NotNull(dimA.DimAssoc);
            Assert.Equal(2, dimA.DimAssoc.PointReferences.Count);
            string beforeA = docA.Database.ToText();

            CadCommandSession extA = Start(
                docA,
                "EXTEND",
                "MO",
                "S",
                "B",
                new[] { right.Handle },
                Enter,
                P(10, 12),
                Enter
            );
            Assert.Contains("Dimension extension disassociated.", extA.History);
            DxfRotatedDimension afterExtA = Entity<DxfRotatedDimension>(docA, dimAHandle);
            Near(new GeoPoint3(0, 0, 0), afterExtA.XLine1Point, 1E-4);
            Near(new GeoPoint3(25, 0, 0), afterExtA.XLine2Point, 1E-4);
            Near(new GeoPoint3(25, 20, 0), afterExtA.DimLinePoint, 1E-4);
            Assert.Equal(25.0, afterExtA.Measurement, 4);
            Assert.NotNull(afterExtA.DimAssoc);
            DxfOsnapPointRef keptA = Assert.Single(afterExtA.DimAssoc.PointReferences);
            Assert.Equal(0, keptA.PointIndex);
            Assert.Equal(lineA, keptA.ObjectHandle);

            // Undo of EXTEND restores both references byte-exact, then redo back to test MOVE.
            UndoesToTheBytes(docA, beforeA, "EXTEND");
            Assert.True(docA.Redo());

            // Extending the already-untied origin again writes no disassociation message and keeps PointIndex 0.
            CadCommandSession extAAgain = Start(
                docA,
                "EXTEND",
                "MO",
                "S",
                "B",
                new[] { farRight.Handle },
                Enter,
                P(25, 12),
                Enter
            );
            Assert.DoesNotContain("Dimension extension disassociated.", extAAgain.History);
            Assert.Equal(
                0,
                Assert.Single(Entity<DxfRotatedDimension>(docA, dimAHandle).DimAssoc.PointReferences).PointIndex
            );
            Assert.True(docA.Undo());

            // MOVE line by (0, 3): 13 follows to (0, 3), 14 stays at (25, 0), 10 follows to (25, 23).
            docA.Selection.Set(new[] { lineA });
            Start(docA, "MOVE", P(0, 0), P(0, 3));
            DxfRotatedDimension afterMoveA = Entity<DxfRotatedDimension>(docA, dimAHandle);
            Near(new GeoPoint3(0, 3, 0), afterMoveA.XLine1Point, 1E-4);
            Near(new GeoPoint3(25, 0, 0), afterMoveA.XLine2Point, 1E-4);
            Near(new GeoPoint3(25, 23, 0), afterMoveA.DimLinePoint, 1E-4);
            Assert.Equal(25.0, afterMoveA.Measurement, 4);

            // Extending the remaining tied origin (13) releases DimAssoc completely and writes
            // "Dimension disassociated." (AutoCAD 2021 accoreconsole: 2-of-2 -> 1-of-2 writes
            // "Dimension extension disassociated."; 1-of-2 -> 0-of-2 writes "Dimension disassociated.").
            CadCommandSession extALast = Start(
                docA,
                "EXTEND",
                "MO",
                "S",
                "B",
                new[] { farLeft.Handle },
                Enter,
                P(0, 12),
                Enter
            );
            Assert.Contains("Dimension disassociated.", extALast.History);
            Assert.Null(Entity<DxfRotatedDimension>(docA, dimAHandle).DimAssoc);

            // Case B: extend XLine1 (PointIndex 0), keeping XLine2 (PointIndex 1) tied.
            var left = new DxfLine(new GeoPoint3(-15, 40, 0), new GeoPoint3(-15, 100, 0));
            CadDocument docB = Drawing(left);
            CadCommandSession setupB = Start(docB, "LINE", P(0, 60), P(10, 60), Enter);
            string lineB = All<DxfLine>(docB.ModelSpace)
                .Single(l => Math.Abs(l.StartPoint.X) < 1E-6 && Math.Abs(l.EndPoint.X - 10.0) < 1E-6)
                .Handle;
            Run(setupB, "DIMLINEAR");
            snap(setupB, P(0.1, 60));
            snap(setupB, P(9.9, 60));
            Run(setupB, P(5, 80));
            DxfRotatedDimension dimB = Assert.Single(All<DxfRotatedDimension>(docB.ModelSpace));
            string dimBHandle = dimB.Handle;
            Assert.NotNull(dimB.DimAssoc);
            Assert.Equal(2, dimB.DimAssoc.PointReferences.Count);

            CadCommandSession extB = Start(
                docB,
                "EXTEND",
                "MO",
                "S",
                "B",
                new[] { left.Handle },
                Enter,
                P(0, 70),
                Enter
            );
            Assert.Contains("Dimension extension disassociated.", extB.History);
            DxfRotatedDimension afterExtB = Entity<DxfRotatedDimension>(docB, dimBHandle);
            Near(new GeoPoint3(-15, 60, 0), afterExtB.XLine1Point, 1E-4);
            Near(new GeoPoint3(10, 60, 0), afterExtB.XLine2Point, 1E-4);
            Near(new GeoPoint3(10, 80, 0), afterExtB.DimLinePoint, 1E-4);
            Assert.Equal(25.0, afterExtB.Measurement, 4);
            Assert.NotNull(afterExtB.DimAssoc);
            DxfOsnapPointRef keptB = Assert.Single(afterExtB.DimAssoc.PointReferences);
            Assert.Equal(1, keptB.PointIndex);
            Assert.Equal(lineB, keptB.ObjectHandle);

            // MOVE line by (0, 3): 13 stays at (-15, 60), 14 follows to (10, 63), 10 follows to (10, 83).
            docB.Selection.Set(new[] { lineB });
            Start(docB, "MOVE", P(0, 0), P(0, 3));
            DxfRotatedDimension afterMoveB = Entity<DxfRotatedDimension>(docB, dimBHandle);
            Near(new GeoPoint3(-15, 60, 0), afterMoveB.XLine1Point, 1E-4);
            Near(new GeoPoint3(10, 63, 0), afterMoveB.XLine2Point, 1E-4);
            Near(new GeoPoint3(10, 83, 0), afterMoveB.DimLinePoint, 1E-4);
            Assert.Equal(25.0, afterMoveB.Measurement, 4);
        }

        [Fact]
        public void ExtendAndTrim_FenceAcrossLockedNonCurves_CountsEachLockedObjectOnce()
        {
            // AutoCAD 2021 (accoreconsole r2.out):
            // TEXT "HI" at (205, 10), height 2, on locked layer LK.
            // EXTEND Quick Fence (205.5, 9)-(205.5, 13) -> "1 was on a locked layer." (and same in TRIM).
            var text = new DxfDBText
            {
                Position = new GeoPoint3(205, 10, 0),
                Height = 2.0,
                TextString = "HI",
                Layer = "LK",
            };
            var anchor = new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(210, 0, 0));
            CadDocument document = Drawing(text, anchor);
            var block = new DxfBlockTableRecord { Name = "B_LOCKED" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(204, 16, 0), new GeoPoint3(208, 16, 0)));
            document.Database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Layer = "LK" }
            );
            document.Database.LayerTable["LK"].IsLocked = true;
            document.Regen();
            string before = document.Database.ToText();

            // Fence over locked TEXT alone -> 1 in EXTEND and in TRIM.
            CadCommandSession extText = Start(
                document,
                "EXTEND",
                "MO",
                "Q",
                "F",
                P(205.5, 9),
                P(205.5, 13),
                Enter,
                Enter
            );
            Assert.Contains("1 was on a locked layer.", extText.History);

            CadCommandSession trmText = Start(
                document,
                "TRIM",
                "MO",
                "Q",
                "F",
                P(205.5, 9),
                P(205.5, 13),
                Enter,
                Enter
            );
            Assert.Contains("1 was on a locked layer.", trmText.History);

            // Multi-segment fence crossing the same locked TEXT twice counts it once.
            CadCommandSession extTextTwice = Start(
                document,
                "EXTEND",
                "MO",
                "Q",
                "F",
                P(205.5, 9),
                P(205.5, 13),
                P(206.0, 9),
                Enter,
                Enter
            );
            Assert.Contains("1 was on a locked layer.", extTextTwice.History);
            Assert.DoesNotContain("2 were on a locked layer.", extTextTwice.History);

            // Fence over both locked TEXT and locked INSERT -> 2 in EXTEND and in TRIM.
            CadCommandSession extBoth = Start(
                document,
                "EXTEND",
                "MO",
                "Q",
                "F",
                P(205.5, 9),
                P(205.5, 18),
                Enter,
                Enter
            );
            Assert.Contains("2 were on a locked layer.", extBoth.History);

            CadCommandSession trmBoth = Start(
                document,
                "TRIM",
                "MO",
                "Q",
                "F",
                P(205.5, 9),
                P(205.5, 18),
                Enter,
                Enter
            );
            Assert.Contains("2 were on a locked layer.", trmBoth.History);

            Assert.Equal(before, document.Database.ToText());
        }
    }
}
