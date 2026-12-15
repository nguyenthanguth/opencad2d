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
    /// Regression tests for audit 9 findings in draw and PEDIT commands, verified against AutoCAD 2021.
    /// </summary>
    public sealed class DrawAudit9Tests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        // --- HIGH rows ---

        [Fact]
        public void Row18_EllipseArc_TypedNonDecimalAngles_AreTreatedAsTypedAnglesNotPoints()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: ELLIPSE A C 0,0 10,10 5 0 I 100g -> (41 . 0.0) (42 . 1.5708) (90 degrees).
            Run(session, "ELLIPSE", "A", "C", "0,0", "10,10", "5", "0", "I", "100g");
            DxfEllipse gradArc = Assert.Single(All<DxfEllipse>(document.ModelSpace));
            Assert.Equal(0.0, gradArc.StartParam, 6);
            Assert.Equal(Math.PI / 2.0, gradArc.EndParam, 6);

            // Grads for both start angle and included angle: AutoCAD 2021 -> (41 . 1.5708) (42 . 3.14159).
            Run(session, "ELLIPSE", "A", "C", "0,0", "10,0", "5", "100g", "I", "100g");
            DxfEllipse bothGrads = All<DxfEllipse>(document.ModelSpace).Last();
            Assert.Equal(Math.PI / 2.0, bothGrads.StartParam, 6);
            Assert.Equal(Math.PI, bothGrads.EndParam, 6);

            // Radians and << override in Parameter mode.
            Run(session, "ELLIPSE", "A", "C", "0,0", "10,10", "5", "P", "0", "I", "1.5707963267948966r");
            DxfEllipse radParam = All<DxfEllipse>(document.ModelSpace).Last();
            Assert.Equal(0.0, radParam.StartParam, 6);
            Assert.Equal(Math.PI / 2.0, radParam.EndParam, 6);

            Run(session, "ELLIPSE", "A", "C", "0,0", "10,10", "5", "0", "I", "<<90");
            DxfEllipse overrideAngle = All<DxfEllipse>(document.ModelSpace).Last();
            Assert.Equal(0.0, overrideAngle.StartParam, 6);
            Assert.Equal(Math.PI / 2.0, overrideAngle.EndParam, 6);

            // Negative included angle matches AutoCAD 2021: 0 -> 3*pi/2 (270 degrees CCW).
            Run(session, "ELLIPSE", "A", "C", "0,0", "10,0", "5", "0", "I", "-90");
            DxfEllipse negIncluded = All<DxfEllipse>(document.ModelSpace).Last();
            Assert.Equal(0.0, negIncluded.StartParam, 6);
            Assert.Equal(1.5 * Math.PI, negIncluded.EndParam, 6);
        }

        [Fact]
        public void Row19_ArcStartEndRadius_HugeRadiusOverflow_IsRejectedWithoutCorruptedArc()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021 (accoreconsole): 1e308 typed has an exponent past 99 and is no number at the radius prompt, which asks
            // again; a one and 200 or 308 noughts is a number, and its radius overflows: *Invalid* and no arc.
            Run(session, "ARC", "0,0", "E", "10,0", "R", "1e308");
            Assert.Equal("Requires numeric distance or second point.", session.History.Last());
            Assert.True(session.IsRunning);
            session.Escape();
            Assert.Empty(All<DxfArc>(document.ModelSpace));

            foreach (
                string radius in new[]
                {
                    "1" + new string('0', 200),
                    "1" + new string('0', 308),
                    "-1" + new string('0', 308),
                }
            )
            {
                Run(session, "ARC", "0,0", "E", "10,0", "R", radius);
                Assert.False(session.IsRunning);
                Assert.Empty(All<DxfArc>(document.ModelSpace));
            }

            // Center, Start, Chord Length with huge radius overflow.
            Run(session, "ARC", "C", "0,0", "1" + new string('0', 308) + ",0", "L", "10");
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfArc>(document.ModelSpace));
        }

        [Fact]
        public void Row19_76_77_ShallowAndNearFullArcs_AreDrawnMatchingAutoCad2021()
        {
            // Measured in AutoCAD 2021 (.claude/tmp/review-a9drw-acad/r1.console.txt):
            // 1. ARC 0,0 E 10,0 R 1000 -> centre (5, 999.987), R 1000, 50=4.70739, 51=4.71739
            CadDocument doc1 = Blank();
            Start(doc1, "ARC", "0,0", "E", "10,0", "R", "1000");
            DxfArc a1 = Assert.Single(All<DxfArc>(doc1.ModelSpace));
            Near(new GeoPoint3(5.0, Math.Sqrt(1000.0 * 1000.0 - 25.0), 0.0), a1.Center, 1E-6);
            Assert.Equal(1000.0, a1.Radius, 6);
            Assert.Equal(4.70739, a1.StartAngle, 4);
            Assert.Equal(4.71739, a1.EndAngle, 4);

            // 2. ARC 0,0 E 10,0 R -1000 -> centre (5, -999.987), R 1000, 50=1.5758, 51=1.5658
            CadDocument doc2 = Blank();
            Start(doc2, "ARC", "0,0", "E", "10,0", "R", "-1000");
            DxfArc a2 = Assert.Single(All<DxfArc>(doc2.ModelSpace));
            Near(new GeoPoint3(5.0, -Math.Sqrt(1000.0 * 1000.0 - 25.0), 0.0), a2.Center, 1E-6);
            Assert.Equal(1000.0, a2.Radius, 6);
            Assert.Equal(1.5758, a2.StartAngle, 4);
            Assert.Equal(1.5658, a2.EndAngle, 4);

            // 3. ARC C 0,0 10,0 L 0.1 -> R 10, 50=0, 51=0.01
            CadDocument doc3 = Blank();
            Start(doc3, "ARC", "C", "0,0", "10,0", "L", "0.1");
            DxfArc a3 = Assert.Single(All<DxfArc>(doc3.ModelSpace));
            Assert.Equal(10.0, a3.Radius, 6);
            Assert.Equal(0.0, a3.StartAngle, 6);
            Assert.Equal(0.01, a3.EndAngle, 4);

            // 4. ARC C 0,0 10,0 10,-0.05 (359.7 deg) -> R 10, 50=0, 51=6.27819
            CadDocument doc4 = Blank();
            Start(doc4, "ARC", "C", "0,0", "10,0", "10,-0.05");
            DxfArc a4 = Assert.Single(All<DxfArc>(doc4.ModelSpace));
            Assert.Equal(10.0, a4.Radius, 6);
            Assert.Equal(0.0, a4.StartAngle, 6);
            Assert.Equal(6.27819, a4.EndAngle, 4);

            // 5. ARC C 0,0 10,0 10,0.05 (0.29 deg small arc, not a full turn) -> R 10, 50=0, 51=0.00499996
            CadDocument doc5 = Blank();
            Start(doc5, "ARC", "C", "0,0", "10,0", "10,0.05");
            DxfArc a5 = Assert.Single(All<DxfArc>(doc5.ModelSpace));
            Assert.Equal(10.0, a5.Radius, 6);
            Assert.Equal(0.0, a5.StartAngle, 6);
            Assert.Equal(Math.Atan2(0.05, 10.0), a5.EndAngle, 6);

            // 6. PLINE 0,10 A CE 0,0 0.05,10 (359.7 deg) -> arc segment with bulge 800.006
            CadDocument doc6 = Blank();
            Start(doc6, "PLINE", "0,10", "A", "CE", "0,0", "0.05,10", Enter);
            DxfPolyline p6 = Assert.Single(All<DxfPolyline>(doc6.ModelSpace));
            Assert.Equal(800.006, p6.GetBulgeAt(0), 2);

            // 7. PLINE 10,0 A CE 0,0 L 0.1 -> arc segment with bulge 0.00250002
            CadDocument doc7 = Blank();
            Start(doc7, "PLINE", "10,0", "A", "CE", "0,0", "L", "0.1", Enter);
            DxfPolyline p7 = Assert.Single(All<DxfPolyline>(doc7.ModelSpace));
            Assert.Equal(0.00250002, p7.GetBulgeAt(0), 6);
        }

        [Fact]
        public void Row21_PeditJoinAndEditVertex_WithZeroVertexPolylines_DoNotCrash()
        {
            CadDocument document = Blank();
            string empty2d = null;
            string empty3d = null;
            document.ApplyEdit("Add empty polylines", null, s =>
            {
                var p0 = new DxfPolyline();
                s.Append(document.ModelSpace, p0);
                empty2d = p0.Handle;

                var p1 = new DxfPolyline();
                p1.AddVertexAt(0, P(0, 0), 0.0, 0.0, 0.0);
                p1.AddVertexAt(1, P(10, 0), 0.0, 0.0, 0.0);
                s.Append(document.ModelSpace, p1);

                var p3 = new DxfPolyline3d(DxfPoly3dType.SimplePoly, Array.Empty<GeoPoint3>(), false);
                s.Append(document.ModelSpace, p3);
                empty3d = p3.Handle;
            });

            CadCommandSession session = Start(document);

            // PEDIT Multiple Join with a 0-vertex 2D polyline in the selection set.
            Run(session, "PEDIT", "M", "ALL", Enter, "J", "0", Enter);
            Assert.Contains("0 segments added to polyline", session.History);
            Assert.False(session.IsRunning);

            // PEDIT Edit vertex on a 0-vertex 2D polyline returns cleanly to options without crashing.
            document.Selection.Set(new[] { empty2d });
            Run(session, "PEDIT", "E");
            Assert.True(session.IsRunning);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // PEDIT Edit vertex on a 0-vertex 3D polyline returns cleanly to options without crashing.
            document.Selection.Set(new[] { empty3d });
            Run(session, "PEDIT", "E");
            Assert.True(session.IsRunning);
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        // --- MEDIUM rows ---

        [Fact]
        public void Row50_PeditMultipleJoinExtend_HandlesTangentSlopAndNearFullTurnCutback()
        {
            // (1) Tangent line to an arc circle with floating-point outward slop (off = r + 1e-13 -> r^2 - off^2 < 0).
            CadDocument doc1 = Blank();
            doc1.ApplyEdit("Add tangent arc and line", null, s =>
            {
                // Semicircle from (10, 0) to (-10, 0), center (0, 0), radius 10 (top half, bulge = 1).
                var arcPoly = new DxfPolyline();
                arcPoly.AddVertexAt(0, P(10, 0), Math.Tan(Math.PI / 8.0), 0.0, 0.0);
                arcPoly.AddVertexAt(1, P(0, 10), 0.0, 0.0, 0.0);
                s.Append(doc1.ModelSpace, arcPoly);

                // Horizontal line slightly above y = 10 by 1e-13 (tangent within EqualPoint), ending at (-1, 10 + 1e-13).
                var linePoly = new DxfPolyline();
                linePoly.AddVertexAt(0, P(-1, 10.0 + 1E-13), 0.0, 0.0, 0.0);
                linePoly.AddVertexAt(1, P(-10, 10.0 + 1E-13), 0.0, 0.0, 0.0);
                s.Append(doc1.ModelSpace, linePoly);
            });

            CadCommandSession session1 = Start(doc1);
            Run(session1, "PEDIT", "M", "ALL", Enter, "J", "J", "E", "5", Enter, Enter);
            Assert.Single(All<DxfPolyline>(doc1.ModelSpace));

            // (2) Arc cut back to its own start point with tiny negative angle slop (-1e-13 rad -> wraps to 2*pi - 1e-13):
            // arcPoly has an earlier segment from (-100, 0) to (10, 0) so its two ends are (-100, 0) and (0, 10).
            // The last segment is a CCW arc from (10, 0) to (0, 10) (center (0, 0), radius 10).
            // linePoly runs from (10, -1e-12) to (20, -1e-12), so the closest endpoint pair is atEnd=true (gap 14.14 <= 20).
            // Extending the arc's end (0, 10) to meet linePoly hits (10, -1e-12) at angle -1e-13 from segment start (10, 0),
            // which must be rejected as degenerate (NaN) rather than joining with a ~4e13 bulge.
            CadDocument doc2 = Blank();
            doc2.ApplyEdit("Add arc and line meeting just before arc start", null, s =>
            {
                var arcPoly = new DxfPolyline();
                arcPoly.AddVertexAt(0, P(-100, 0), 0.0, 0.0, 0.0);
                arcPoly.AddVertexAt(1, P(10, 0), Math.Tan(Math.PI / 8.0), 0.0, 0.0);
                arcPoly.AddVertexAt(2, P(0, 10), 0.0, 0.0, 0.0);
                s.Append(doc2.ModelSpace, arcPoly);

                var linePoly = new DxfPolyline();
                linePoly.AddVertexAt(0, P(10, -1E-12), 0.0, 0.0, 0.0);
                linePoly.AddVertexAt(1, P(20, -1E-12), 0.0, 0.0, 0.0);
                s.Append(doc2.ModelSpace, linePoly);
            });

            CadCommandSession session2 = Start(doc2);
            Run(session2, "PEDIT", "M", "ALL", Enter, "J", "J", "E", "20", Enter, Enter);
            Assert.Equal(2, All<DxfPolyline>(doc2.ModelSpace).Count);
            foreach (DxfPolyline poly in All<DxfPolyline>(doc2.ModelSpace))
            {
                for (int i = 0; i < poly.NumberOfVertices; i++)
                {
                    Assert.True(Math.Abs(poly.GetBulgeAt(i)) < 1E6, "Degenerate bulge produced: " + poly.GetBulgeAt(i));
                }
            }

            // (3) PeditCircle checks sagitta (|bulge| * chord / 2) against EqualPoint rather than bulge against EqualVector:
            // a 1000 mm chord with bulge 1e-5 has a 0.005 mm sagitta and stays an arc when extended in PEDIT Multiple Join.
            CadDocument doc3 = Blank();
            doc3.ApplyEdit("Add shallow 1000mm arc and line", null, s =>
            {
                var shallowArc = new DxfPolyline();
                shallowArc.AddVertexAt(0, P(0, 0), 1E-5, 0.0, 0.0);
                shallowArc.AddVertexAt(1, P(1000, 0), 0.0, 0.0, 0.0);
                s.Append(doc3.ModelSpace, shallowArc);

                var linePoly = new DxfPolyline();
                linePoly.AddVertexAt(0, P(1010, -5), 0.0, 0.0, 0.0);
                linePoly.AddVertexAt(1, P(1010, -1), 0.0, 0.0, 0.0);
                s.Append(doc3.ModelSpace, linePoly);
            });

            CadCommandSession session3 = Start(doc3);
            Run(session3, "PEDIT", "M", "ALL", Enter, "J", "J", "E", "20", Enter, Enter);
            DxfPolyline joined = Assert.Single(All<DxfPolyline>(doc3.ModelSpace));
            Assert.True(
                joined.GetBulgeAt(0) > 1E-5,
                "Expected shallow 1000 mm arc (bulge 1e-5) to remain an arc after extend join, got bulge "
                    + joined.GetBulgeAt(0)
            );
        }

        [Fact]
        public void Row52_Pedit3dEditVertex_MoveAndInsert_RespectElevationAndSnappedZ()
        {
            CadDocument document = Blank();
            string polyHandle = null;
            string lineHandle = null;
            document.ApplyEdit("Add 3D polyline and Z=50 line", null, s =>
            {
                var poly = new DxfPolyline3d(
                    DxfPoly3dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 10) },
                    false
                );
                s.Append(document.ModelSpace, poly);
                polyHandle = poly.Handle;

                var line = new DxfLine(new GeoPoint3(5, 5, 50), new GeoPoint3(20, 5, 50));
                s.Append(document.ModelSpace, line);
                lineHandle = line.Handle;
            });

            // AutoCAD 2021: with ELEVATION = 10, moving vertex to 2D point 5,5 sets Z = 10.
            document.Database.Elevation = 10.0;
            CadCommandSession session = Start(document);
            document.Selection.Set(new[] { polyHandle });
            Run(session, "PEDIT", "E", "M", "5,5", "X", Enter);
            DxfPolyline3d movedElev = Assert.Single(All<DxfPolyline3d>(document.ModelSpace));
            Near(new GeoPoint3(5, 5, 10), movedElev.First().Position, 1E-9);

            // Snapping to a 3D entity endpoint at Z = 50 (with OSNAPZ = 0) preserves Z = 50 for both Move and Insert.
            document.Database.Elevation = 0.0;
            document.Selection.Set(new[] { polyHandle });
            Run(session, "PEDIT", "E", "M");
            session.Feed(new CadSnapResult(CadSnapKind.Endpoint, new GeoPoint2(5, 5), lineHandle), false);
            Run(session, "I");
            session.Feed(new CadSnapResult(CadSnapKind.Endpoint, new GeoPoint2(20, 5), lineHandle), false);
            Run(session, "X", Enter);

            List<DxfPolylineVertex3d> vertices = Assert.Single(All<DxfPolyline3d>(document.ModelSpace)).ToList();
            Near(new GeoPoint3(5, 5, 50), vertices[0].Position, 1E-9);
            Near(new GeoPoint3(20, 5, 50), vertices[1].Position, 1E-9);
        }

        [Fact]
        public void Row76_ArcCenterStartEnd_EndOnRayFromCenterThroughStart_IsRejected()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: ARC C 0,0 10,0 20,0 -> *Invalid*, no arc created.
            Run(session, "ARC", "C", "0,0", "10,0", "20,0");
            Assert.Contains("*Invalid*", session.History);
            Assert.Empty(All<DxfArc>(document.ModelSpace));

            // Start, End, Center with collinear center on the same ray from center through start and end.
            Run(session, "ARC", "10,0", "E", "20,0", "0,0");
            Assert.Empty(All<DxfArc>(document.ModelSpace));
        }

        [Fact]
        public void Row77_PlineArcCenter_EndpointEqualToCenter_IsRejected()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: PLINE 0,10 A CE 0,0 0,0 -> *Invalid*, no arc added.
            Run(session, "PLINE", "0,10", "A", "CE", "0,0", "0,0", Enter);
            Assert.Contains("*Invalid*", session.History);
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
        }

        [Fact]
        public void Row78_XlineAngleReference_IgnoresAngbaseAndRespectsAngdir()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "LINE", "0,0", "10,0", Enter);

            // AutoCAD 2021: ANGBASE = 90, XLINE A R <pick horizontal line>, type 0 -> direction (1, 0, 0).
            document.Database.Angbase = Math.PI / 2.0;
            Run(session, "XLINE", "A", "R", P(5, 0), "0", P(0, 5), Enter);
            DxfXline parallel = Assert.Single(All<DxfXline>(document.ModelSpace));
            Near(
                new GeoPoint3(1, 0, 0),
                new GeoPoint3(parallel.UnitDir.X, parallel.UnitDir.Y, parallel.UnitDir.Z),
                1E-9
            );

            // AutoCAD 2021: ANGBASE = 90, type 30 -> direction (cos 30, sin 30, 0).
            Run(session, "XLINE", "A", "R", P(5, 0), "30", P(0, 5), Enter);
            DxfXline turned = All<DxfXline>(document.ModelSpace).Last();
            Near(
                new GeoPoint3(Math.Cos(Math.PI / 6.0), Math.Sin(Math.PI / 6.0), 0),
                new GeoPoint3(turned.UnitDir.X, turned.UnitDir.Y, turned.UnitDir.Z),
                1E-9
            );

            // AutoCAD 2021: ANGBASE = 0, ANGDIR = 1, type 30 -> direction (cos 30, -sin 30, 0).
            document.Database.Angbase = 0.0;
            document.Database.Angdir = true;
            Run(session, "XLINE", "A", "R", P(5, 0), "30", P(0, 5), Enter);
            DxfXline clockwise = All<DxfXline>(document.ModelSpace).Last();
            Near(
                new GeoPoint3(Math.Cos(Math.PI / 6.0), -Math.Sin(Math.PI / 6.0), 0),
                new GeoPoint3(clockwise.UnitDir.X, clockwise.UnitDir.Y, clockwise.UnitDir.Z),
                1E-9
            );
        }

        [Fact]
        public void Row79_XlineBisect_EndPointAtVertex_IsRejectedAndReprompts()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: XLINE B 0,0 0,10 0,0 -> *Invalid* and stays at "Specify angle end point:".
            Run(session, "XLINE", "B", "0,0", "0,10", "0,0");
            Assert.Contains("*Invalid*", session.History);
            Assert.Empty(All<DxfXline>(document.ModelSpace));
            Assert.True(session.IsRunning);
            Assert.Equal("Specify angle end point:", session.PromptText);

            // A valid end point afterward creates the bisector along the 45-degree diagonal.
            Run(session, "10,0", Enter);
            DxfXline xline = Assert.Single(All<DxfXline>(document.ModelSpace));
            double s = Math.Sqrt(0.5);
            Assert.Equal(s, Math.Abs(xline.UnitDir.X), 9);
            Assert.Equal(xline.UnitDir.X, xline.UnitDir.Y, 9);
            Assert.Equal(0.0, xline.UnitDir.Z, 9);
        }

        [Fact]
        public void Row80_Trace_Reversing180Degrees_DoesNotCreateBowtieSolid()
        {
            CadDocument document = Blank();
            Start(document, "TRACE", "4", "0,0", "100,0", "0,0", Enter);

            List<DxfSolid> solids = All<DxfSolid>(document.ModelSpace);
            Assert.Equal(2, solids.Count);

            // AutoCAD 2021:
            // Solid 0: (0, 2), (0, -2), (100, 2), (100, -2)
            // Solid 1: (100, -2), (100, 2), (0, -2), (0, 2)
            Near(new GeoPoint3(0, 2, 0), solids[0].GetPointAt(0), 1E-9);
            Near(new GeoPoint3(0, -2, 0), solids[0].GetPointAt(1), 1E-9);
            Near(new GeoPoint3(100, 2, 0), solids[0].GetPointAt(2), 1E-9);
            Near(new GeoPoint3(100, -2, 0), solids[0].GetPointAt(3), 1E-9);

            Near(new GeoPoint3(100, -2, 0), solids[1].GetPointAt(0), 1E-9);
            Near(new GeoPoint3(100, 2, 0), solids[1].GetPointAt(1), 1E-9);
            Near(new GeoPoint3(0, -2, 0), solids[1].GetPointAt(2), 1E-9);
            Near(new GeoPoint3(0, 2, 0), solids[1].GetPointAt(3), 1E-9);
        }

        [Fact]
        public void Row81_RectangArea_WhenFilletOrChamferDoesNotFit_ProducesExactRequestedArea()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: F=10 does not fit L=10 -> plain 10x10 rectangle, area = 100.
            Run(session, "RECTANG", "F", "10", "0,0", "A", "100", "L", "10");
            DxfPolyline r1 = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.Equal(100.0, r1.Area, 4);

            // AutoCAD 2021: F=4 fits given L=10 (2*4 <= 10), but (50 + cut)/10 < 8 -> plain 10x5 rectangle, area = 50.
            Run(session, "RECTANG", "F", "4", "0,0", "A", "50", "L", "10");
            DxfPolyline r2 = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.Equal(50.0, r2.Area, 4);

            // AutoCAD 2021: F=4 fits both sides for A=100, L=10 -> filleted 10 x 11.37345, area = 100.
            Run(session, "RECTANG", "F", "4", "0,0", "A", "100", "L", "10");
            DxfPolyline r3 = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.Equal(100.0, r3.Area, 4);

            // AutoCAD 2021: C=6x6 does not fit L=10 -> plain 10x10 rectangle, area = 100.
            Run(session, "RECTANG", "C", "6", "6", "0,0", "A", "100", "L", "10");
            DxfPolyline r4 = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.Equal(100.0, r4.Area, 4);

            // AutoCAD 2021: C=3x4 fits L=10, but (30 + 24)/10 = 5.4 < 7 -> plain 10x3 rectangle, area = 30.
            Run(session, "RECTANG", "C", "3", "4", "0,0", "A", "30", "L", "10");
            DxfPolyline r5 = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.Equal(30.0, r5.Area, 4);
        }

        [Fact]
        public void Row86_SnapZ_OnClosingSegmentOfClosed3dPolyline_InterpolatesZ()
        {
            CadDocument document = Blank();
            string polyHandle = null;
            document.ApplyEdit("Add closed 3D polyline", null, s =>
            {
                var poly = new DxfPolyline3d(
                    DxfPoly3dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 10) },
                    true
                );
                s.Append(document.ModelSpace, poly);
                polyHandle = poly.Handle;
            });

            CadCommandSession session = Start(document);
            Run(session, "POINT");
            session.Feed(new CadSnapResult(CadSnapKind.Midpoint, new GeoPoint2(5, 5), polyHandle), false);

            DxfDBPoint pt = Assert.Single(All<DxfDBPoint>(document.ModelSpace));
            Near(new GeoPoint3(5, 5, 5), pt.Position, 1E-9);
        }

        [Fact]
        public void Row87_Circle_FreshSessionEnterAtRadiusDiameterOrTtr_RefusesAndReprompts()
        {
            // (1) Radius prompt on fresh session (no remembered radius).
            CadDocument doc1 = Blank();
            CadCommandSession s1 = Start(doc1, "CIRCLE", "0,0", Enter);
            Assert.True(s1.IsRunning);
            Assert.StartsWith("Specify radius of circle", s1.PromptText);
            Assert.Equal("Requires numeric radius, point on circumference, or \"D\".", s1.History.Last());
            Run(s1, "5");
            Assert.Equal(5.0, Assert.Single(All<DxfCircle>(doc1.ModelSpace)).Radius, 9);

            // (2) Diameter prompt on fresh session.
            CadDocument doc2 = Blank();
            CadCommandSession s2 = Start(doc2, "CIRCLE", "0,0", "D", Enter);
            Assert.True(s2.IsRunning);
            Assert.StartsWith("Specify diameter of circle", s2.PromptText);
            Assert.Equal("Requires numeric distance or second point.", s2.History.Last());
            Run(s2, "10");
            Assert.Equal(5.0, Assert.Single(All<DxfCircle>(doc2.ModelSpace)).Radius, 9);

            // (3) Ttr radius prompt on fresh session (Enter and invalid text each refuse once).
            CadDocument doc3 = Blank();
            CadCommandSession s3 = Start(doc3);
            Run(s3, "LINE", "0,0", "10,0", Enter, "LINE", "0,0", "0,10", Enter);
            Run(s3, "CIRCLE", "T", P(5, 0), P(0, 5), Enter);
            Assert.True(s3.IsRunning);
            Assert.StartsWith("Specify radius of circle", s3.PromptText);
            Assert.Equal("Requires numeric distance or two points.", s3.History.Last());
            Assert.Equal(1, s3.History.Count(l => l == "Requires numeric distance or two points."));
            Run(s3, "abc");
            Assert.Equal(2, s3.History.Count(l => l == "Requires numeric distance or two points."));
            Run(s3, "3");
            Assert.Equal(3.0, Assert.Single(All<DxfCircle>(doc3.ModelSpace)).Radius, 9);
        }
    }
}
