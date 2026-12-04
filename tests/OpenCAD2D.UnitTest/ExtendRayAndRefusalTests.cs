using System;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXTEND of a RAY (its start end) and refusal wording for non-extendable curves (CIRCLE, XLINE, closed curves),
    /// measured against AutoCAD 2021's console (accoreconsole).
    /// </summary>
    public sealed class ExtendRayAndRefusalTests
    {
        private static CadDocument Drawing(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "extend-ray.dxf");
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void ExtendRay_RunsItsStartBackToTheNearestBoundary_AndSecondPickRunsToNext()
        {
            // AutoCAD 2021: RAY from (0,0) along (1,0) with lines at x=-10 and x=-20; pick at (5,0) moves BasePoint
            // to (-10,0), second pick far along the ray at (100,0) moves BasePoint to (-20,0).
            var ray = new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };
            var nearWall = new DxfLine(new GeoPoint3(-10, -20, 0), new GeoPoint3(-10, 20, 0));
            var farWall = new DxfLine(new GeoPoint3(-20, -20, 0), new GeoPoint3(-20, 20, 0));
            CadDocument document = Drawing(ray, nearWall, farWall);
            string before = document.Database.ToText();

            Start(document, "EXTEND", P(5, 0), Enter);
            DxfRay afterFirst = Entity<DxfRay>(document, ray.Handle);
            Near(new GeoPoint3(-10, 0, 0), afterFirst.BasePoint);
            Assert.True(afterFirst.UnitDir.IsEqualTo(new GeoVector3(1, 0, 0), Tight));

            // Picking far along the ray still extends its start end, skipping the boundary already at BasePoint.
            Start(document, "EXTEND", P(100, 0), Enter);
            DxfRay afterSecond = Entity<DxfRay>(document, ray.Handle);
            Near(new GeoPoint3(-20, 0, 0), afterSecond.BasePoint);
            Assert.True(afterSecond.UnitDir.IsEqualTo(new GeoVector3(1, 0, 0), Tight));

            // Two EXTEND runs undo cleanly back to the original drawing.
            Assert.Equal("EXTEND", document.NextUndo.Name);
            Assert.True(document.Undo());
            Near(new GeoPoint3(-10, 0, 0), Entity<DxfRay>(document, ray.Handle).BasePoint);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void ExtendRay_WithEdgeExtendAndShiftInTrim_RunsStartBackToBoundary()
        {
            // AutoCAD 2021: Standard mode with Edge=Extend extends RAY (0,200) along (1,0) to implied line at x=-15.
            var ray = new DxfRay { BasePoint = new GeoPoint3(0, 200, 0), UnitDir = new GeoVector3(1, 0, 0) };
            var shortEdge = new DxfLine(new GeoPoint3(-15, 210, 0), new GeoPoint3(-15, 230, 0));
            CadDocument document = Drawing(ray, shortEdge);

            Start(document, "EXTEND", "O", "S", new[] { shortEdge.Handle }, Enter, "E", "E", P(5, 200), Enter);
            Near(new GeoPoint3(-15, 200, 0), Entity<DxfRay>(document, ray.Handle).BasePoint);

            // Shift-select in TRIM runs EXTEND on the ray as well.
            var ray2 = new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };
            var wall = new DxfLine(new GeoPoint3(-10, -20, 0), new GeoPoint3(-10, 20, 0));
            CadDocument document2 = Drawing(ray2, wall);
            CadCommandSession session = Start(document2, "TRIM");
            session.Feed(P(5, 0), true);
            Run(session, Enter);
            Near(new GeoPoint3(-10, 0, 0), Entity<DxfRay>(document2, ray2.Handle).BasePoint);
        }

        [Fact]
        public void ExtendRay_WithNoBoundaryBehindStart_WritesMissMessageAndLeavesRayUnchanged()
        {
            // AutoCAD 2021: boundary only in front of BasePoint (+5) or off-line (-30, 450..460) writes
            // "Object does not intersect an edge." and leaves BasePoint unchanged.
            var ray = new DxfRay { BasePoint = new GeoPoint3(0, 100, 0), UnitDir = new GeoVector3(1, 0, 0) };
            var frontWall = new DxfLine(new GeoPoint3(5, 90, 0), new GeoPoint3(5, 110, 0));
            var offLine = new DxfLine(new GeoPoint3(-30, 450, 0), new GeoPoint3(-30, 460, 0));
            CadDocument document = Drawing(ray, frontWall, offLine);

            CadCommandSession session = Start(document, "EXTEND", P(2, 100), Enter);

            Assert.Contains("Object does not intersect an edge.", session.History);
            Near(new GeoPoint3(0, 100, 0), Entity<DxfRay>(document, ray.Handle).BasePoint);
        }

        [Fact]
        public void ExtendRefusedCurves_CircleXlineAndClosedCurves_WriteAutoCadCapitals()
        {
            // AutoCAD 2021 prints "Cannot EXTEND this object." (capitals) for CIRCLE, XLINE, closed ELLIPSE,
            // closed SPLINE, and closed LWPOLYLINE.
            var boundary = new DxfLine(new GeoPoint3(30, -50, 0), new GeoPoint3(30, 50, 0));
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5);
            var xline = new DxfXline { BasePoint = new GeoPoint3(0, 30, 0), UnitDir = new GeoVector3(1, 0, 0) };
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 60, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(10, 0, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            var closedPolyline = new DxfPolyline { Closed = true };
            closedPolyline.AddVertexAt(0, P(0, 100), 0, 0, 0);
            closedPolyline.AddVertexAt(1, P(10, 100), 0, 0, 0);
            closedPolyline.AddVertexAt(2, P(10, 110), 0, 0, 0);
            DxfSpline closedSpline = new DxfCircle(new GeoPoint3(0, 140, 0), new GeoVector3(0, 0, 1), 5).Spline;
            CadDocument document = Drawing(boundary, circle, xline, ellipse, closedPolyline, closedSpline);

            foreach (GeoPoint2 pick in new[] { P(5, 0), P(5, 30), P(10, 60), P(5, 100), P(5, 140) })
            {
                CadCommandSession session = Start(document, "EXTEND", pick, Enter);
                Assert.Contains("Cannot EXTEND this object.", session.History);
                Assert.DoesNotContain("Cannot extend this object.", session.History);
            }
        }

        [Fact]
        public void ExtendClosedOldStyleAndThreeDPolylines_WriteCannotExtendAClosedPolyline()
        {
            // AutoCAD 2021 prints "Cannot extend a closed polyline." for a closed 3DPOLY and a closed old-style 2D
            // POLYLINE (PLINETYPE 0), whereas a closed LWPOLYLINE prints "Cannot EXTEND this object.".
            var boundary = new DxfLine(new GeoPoint3(50, -50, 0), new GeoPoint3(50, 100, 0));
            var closed3d = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0) },
                true
            );
            var closedHeavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(0, 30, 0), new GeoPoint3(10, 30, 0), new GeoPoint3(10, 40, 0) },
                0.0,
                true,
                0,
                0,
                new double[3]
            );
            CadDocument document = Drawing(boundary, closed3d, closedHeavy);

            foreach (GeoPoint2 pick in new[] { P(5, 0), P(5, 30) })
            {
                CadCommandSession session = Start(document, "EXTEND", pick, Enter);
                Assert.Contains("Cannot extend a closed polyline.", session.History);
                Assert.DoesNotContain("Cannot EXTEND this object.", session.History);
            }
        }

        [Fact]
        public void ExtendRefusedNonCurveObjects_TextMtextBlockReferenceAndOthers_WriteAutoCadCapitals()
        {
            // AutoCAD 2021 prints "Cannot EXTEND this object." (capitals) for non-curve objects such as TEXT, MTEXT,
            // INSERT (block reference), HATCH, POINT, SOLID, LEADER, WIPEOUT, ATTDEF, and radial/diameter DIMENSION,
            // in both Quick and Standard modes (and Shift-select in TRIM).
            var database = new DxfDatabase("AC1027");
            var boundary = new DxfLine(new GeoPoint3(50, -50, 0), new GeoPoint3(50, 350, 0));
            database.ModelSpace.AppendEntity(boundary);

            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 5,
                TextString = "HELLO",
            };
            database.ModelSpace.AppendEntity(text);

            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 30, 0),
                TextHeight = 5,
                Width = 20,
                Contents = "WORLD",
            };
            database.ModelSpace.AppendEntity(mtext);

            var block = new DxfBlockTableRecord { Name = "B1" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 60, 0), block);
            database.ModelSpace.AppendEntity(insert);

            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(DxfHatchLoopTypes.External, new[] { P(0, 90), P(10, 90), P(10, 100), P(0, 100) }, null);
            database.ModelSpace.AppendEntity(hatch);

            var point = new DxfDBPoint(new GeoPoint3(5, 130, 0));
            database.ModelSpace.AppendEntity(point);

            var solid = new DxfSolid(
                new GeoPoint3(0, 160, 0),
                new GeoPoint3(10, 160, 0),
                new GeoPoint3(0, 170, 0),
                new GeoPoint3(10, 170, 0)
            );
            database.ModelSpace.AppendEntity(solid);

            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(0, 200, 0));
            leader.AppendVertex(new GeoPoint3(10, 200, 0));
            database.ModelSpace.AppendEntity(leader);

            var attdef = new DxfAttributeDefinition
            {
                Position = new GeoPoint3(0, 230, 0),
                Height = 5,
                Tag = "T",
                Prompt = "P",
                TextString = "DEF",
            };
            database.ModelSpace.AppendEntity(attdef);

            var dimCircle = new DxfCircle(new GeoPoint3(0, 270, 0), GeoVector3.ZAxis, 5);
            database.ModelSpace.AppendEntity(dimCircle);

            database.LayerTable.Add(new DxfLayerTableRecord { Name = "LCK", IsLocked = true });
            var lockedText = new DxfDBText
            {
                Position = new GeoPoint3(0, 310, 0),
                Height = 5,
                TextString = "LOCK",
                Layer = "LCK",
            };
            database.ModelSpace.AppendEntity(lockedText);

            CadDocument document = CadDocument.From(database, "extend-noncurve.dxf");
            document.Regen();
            Start(document, "DIMRADIUS", P(5, 270), P(15, 270));
            Start(document, "WIPEOUT", P(0, 340), P(10, 340), P(10, 350), P(0, 350), Enter);

            // Confirm the radial dimension pick (14, 270) hits the dimension (well off the circle at x<=5)
            // and the wipeout pick (5, 340) hits the wipeout itself.
            string dimPick = document.GetPickIndex(document.ModelSpace).Pick(14, 270, 1.0)[0];
            Assert.IsType<DxfRadialDimension>(document.FindEntity(dimPick));
            string wipeoutPick = document.GetPickIndex(document.ModelSpace).Pick(5, 340, 1.0)[0];
            Assert.IsType<DxfWipeout>(document.FindEntity(wipeoutPick));

            GeoPoint2[] picks =
            {
                P(2, 2),
                P(3, 28),
                P(5, 60),
                P(5, 95),
                P(5, 130),
                P(5, 165),
                P(5, 200),
                P(2, 232),
                P(14, 270),
                P(5, 340),
            };

            // Standard mode
            foreach (GeoPoint2 pick in picks)
            {
                CadCommandSession session = Start(
                    document,
                    "EXTEND",
                    "MO",
                    "S",
                    new[] { boundary.Handle },
                    Enter,
                    pick,
                    Enter
                );
                Assert.Contains("Cannot EXTEND this object.", session.History);
                Assert.DoesNotContain(session.History, line =>
                    line.IndexOf("cannot be extended", StringComparison.OrdinalIgnoreCase) >= 0
                );
            }

            // Quick mode on TEXT and INSERT
            foreach (GeoPoint2 pick in new[] { P(2, 2), P(5, 60) })
            {
                CadCommandSession session = Start(document, "EXTEND", "MO", "Q", pick, Enter);
                Assert.Contains("Cannot EXTEND this object.", session.History);
                Assert.DoesNotContain(session.History, line =>
                    line.IndexOf("cannot be extended", StringComparison.OrdinalIgnoreCase) >= 0
                );
            }

            // Shift-select in TRIM on INSERT
            CadCommandSession trimShift = Start(document, "TRIM");
            trimShift.Feed(P(5, 60), true);
            Run(trimShift, Enter);
            Assert.Contains("Cannot EXTEND this object.", trimShift.History);
            Assert.DoesNotContain(trimShift.History, line =>
                line.IndexOf("cannot be extended", StringComparison.OrdinalIgnoreCase) >= 0
            );

            // Locked layer check still precedes non-extendable refusal.
            CadCommandSession lockedSession = Start(document, "EXTEND", P(2, 312), Enter);
            Assert.Contains("Object is on a locked layer.", lockedSession.History);
            Assert.DoesNotContain("Cannot EXTEND this object.", lockedSession.History);
        }

        [Fact]
        public void ExtendFallbackCurveFailure_WritesCapitals_SplineFit3dPolylineNotExtendedYet()
        {
            // Leftover gap: AutoCAD 2021 extends a spline-fit 3D polyline (adding control vertex (50, 0) and refitting),
            // whereas OpenCAD2D does not extend spline-fit 3D polylines yet and hits ExtendCurve's catch-all fallback.
            // This test pins the fallback's capitals wording ("Cannot EXTEND this object.", not lowercase) until
            // spline-fit 3D polyline extension is implemented.
            var boundary = new DxfLine(new GeoPoint3(50, -50, 0), new GeoPoint3(50, 50, 0));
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
            fitted3d.ConvertToPolyType(DxfPoly3dType.CubicSplinePoly);
            CadDocument document = Drawing(boundary, fitted3d);

            CadCommandSession session = Start(document, "EXTEND", P(28, 0), Enter);
            Assert.Contains("Cannot EXTEND this object.", session.History);
            Assert.DoesNotContain("Cannot extend this object.", session.History);
        }
    }
}
