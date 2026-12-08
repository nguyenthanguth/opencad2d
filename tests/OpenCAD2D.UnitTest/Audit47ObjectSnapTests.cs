using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit47 object snap parity against AutoCAD 2021 (rows 1, 2, 3, 4, 5, 13, 16, 17, 18, 21).
    /// </summary>
    public class Audit47ObjectSnapTests
    {
        private static CadCommandSession OpenSession(DxfDatabase database, double aperture = 1.0)
        {
            CadDocument document = CadDocument.From(database, "snap47.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.SnapAperture = aperture;
            // Size CommandView (942x534) so APERTURE=10 pixels equals `aperture` drawing units, matching AutoCAD ZOOM.
            double viewHeight = 53.4 * aperture;
            Run(session, "ZOOM", "C", "0,0", viewHeight.ToString("R", CultureInfo.InvariantCulture));
            return session;
        }

        private static double[] EvalPoint(CadCommandSession session, string form)
        {
            string line = Run(session, form).History.Last().Trim();

            if (string.Equals(line, "nil", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string inner = line.Trim('(', ')');
            string[] parts = inner.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        }

        private static void AssertPointNear(double[] actual, double x, double y, double z, int digits = 3)
        {
            Assert.NotNull(actual);
            Assert.Equal(3, actual.Length);
            Assert.Equal(x, actual[0], digits);
            Assert.Equal(y, actual[1], digits);
            Assert.Equal(z, actual[2], digits);
        }

        private static void AssertPointWithin(double[] actual, double x, double y, double z, double tolerance)
        {
            Assert.NotNull(actual);
            Assert.Equal(3, actual.Length);
            Assert.True(Math.Abs(actual[0] - x) <= tolerance, $"X expected {x} +/- {tolerance}, actual {actual[0]}");
            Assert.True(Math.Abs(actual[1] - y) <= tolerance, $"Y expected {y} +/- {tolerance}, actual {actual[1]}");
            Assert.True(Math.Abs(actual[2] - z) <= tolerance, $"Z expected {z} +/- {tolerance}, actual {actual[2]}");
        }

        #region Row 1: Ellipse, elliptical arc, and spline object snaps

        [Fact]
        public void Row01_FullEllipse_SnapsCenterQuadrantTangentPerpendicular_AndNotGeometricCenter()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(
                new DxfEllipse(
                    new GeoPoint3(60, 0, 0),
                    new GeoVector3(0, 0, 1),
                    new GeoVector3(6, 0, 0),
                    0.5,
                    0.0,
                    2.0 * Math.PI
                )
            );
            db.ModelSpace.AppendEntity(
                new DxfEllipse(
                    new GeoPoint3(130, 40, 0),
                    new GeoVector3(0, 0, 1),
                    new GeoVector3(6, 0, 0),
                    0.5,
                    0.0,
                    2.0 * Math.PI
                )
            );
            CadCommandSession session = OpenSession(db, aperture: 1.0);
            Run(session, "(setvar \"OSMODE\" 0)");

            // AutoCAD 2021 (06-osnap-geometry): CEN, QUA, GCE=NIL on full ellipse.
            AssertPointNear(EvalPoint(session, "(osnap '(66.0 0.2 0.0) \"cen\")"), 60.0, 0.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(65.8 0.2 0.0) \"qua\")"), 66.0, 0.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(60.2 2.8 0.0) \"qua\")"), 60.0, 3.0, 0.0);
            Assert.Null(EvalPoint(session, "(osnap '(65.8 0.2 0.0) \"gce\")"));

            // AutoCAD 2021 (07-deep-probes): TAN from (120,40) -> (126.4000,42.4000); PER from (132,50) -> (131.2485,42.9343).
            Run(session, "(setvar \"LASTPOINT\" '(120.0 40.0 0.0))");
            AssertPointNear(EvalPoint(session, "(osnap '(130.0 43.0 0.0) \"tan\")"), 126.4, 42.4, 0.0);

            Run(session, "(setvar \"LASTPOINT\" '(132.0 50.0 0.0))");
            AssertPointNear(EvalPoint(session, "(osnap '(132.0 43.0 0.0) \"per\")"), 131.2485, 42.9343, 0.0);
        }

        [Fact]
        public void Row01_RotatedEllipticalArc_SnapsCenterEndMidAndAxisQuadrants()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(
                new DxfEllipse(
                    new GeoPoint3(80, 0, 0),
                    new GeoVector3(0, 0, 1),
                    new GeoVector3(6.0 * Math.Cos(Math.PI / 6.0), 6.0 * Math.Sin(Math.PI / 6.0), 0),
                    0.5,
                    0.0,
                    Math.PI / 2.0
                )
            );
            CadCommandSession session = OpenSession(db, aperture: 1.0);

            // AutoCAD 2021 (06-osnap-geometry:203-225).
            AssertPointNear(EvalPoint(session, "(osnap '(85.0 3.0 0.0) \"cen\")"), 80.0, 0.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(85.1 3.0 0.0) \"end\")"), 85.1962, 3.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(78.5 2.5 0.0) \"end\")"), 78.5, 2.5981, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(82.2 3.8 0.0) \"mid\")"), 81.8828, 3.8726, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(85.1 3.0 0.0) \"qua\")"), 85.1962, 3.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(78.5 2.5 0.0) \"qua\")"), 78.5, 2.5981, 0.0);
        }

        [Fact]
        public void Row01_Spline_SnapsMidTangentPerpendicular_AndClosedSplineHasNoGce()
        {
            var db = new DxfDatabase("AC1027");
            CadCommandSession session = OpenSession(db, aperture: 1.5);
            Run(session, "(setvar \"OSMODE\" 0)");

            // Symmetric fit spline (0,20)-(5,25)-(10,20): AutoCAD 2021 MID = (5,25).
            Run(session, "SPLINE", "0,20", "5,25", "10,20", Enter);
            AssertPointNear(EvalPoint(session, "(osnap '(5.0 24.5 0.0) \"mid\")"), 5.0, 25.0, 0.0);

            // Asymmetric fit spline (0,50)-(2,54)-(10,50): MID is chord-length midpoint, TAN/PER match AutoCAD 2021 to 1E-4.
            Run(session, "SPLINE", "0,50", "2,54", "10,50", Enter);
            AssertPointWithin(EvalPoint(session, "(osnap '(4.0 53.5 0.0) \"mid\")"), 4.3525, 54.0808, 0.0, 1.5E-4);

            Run(session, "(setvar \"LASTPOINT\" '(0.0 55.0 0.0))");
            AssertPointWithin(EvalPoint(session, "(osnap '(3.0 54.2 0.0) \"tan\")"), 3.6117, 54.3034, 0.0, 1.5E-4);

            Run(session, "(setvar \"LASTPOINT\" '(5.0 60.0 0.0))");
            AssertPointWithin(EvalPoint(session, "(osnap '(4.0 54.2 0.0) \"per\")"), 3.7126, 54.2823, 0.0, 1.5E-4);

            // Closed spline has no GCE (AutoCAD 2021 probe2: SPL_CLOSED_GCE => NIL).
            Run(session, "SPLINE", "20,20", "30,20", "30,30", "20,30", "C", Enter);
            Assert.Null(EvalPoint(session, "(osnap '(25.0 20.1 0.0) \"gce\")"));
        }

        [Fact]
        public void Row01_ZigZagSpline_NearestSnap_NeverReturnsPointFartherThanSegmentFoot()
        {
            var db = new DxfDatabase("AC1027");
            var fit = new List<GeoPoint3>(81);

            for (int i = 0; i < 81; i++)
            {
                fit.Add(new GeoPoint3(2.0 * i, (i % 2) * 4.0, 0.0));
            }

            db.ModelSpace.AppendEntity(new DxfSpline { FitData = new DxfFitData(fit, 3, 0.0) });
            CadCommandSession session = OpenSession(db, aperture: 1.0);
            Run(session, "(setvar \"OSMODE\" 0)");

            foreach (double x in new[] { 41.0, 81.0, 100.5, 121.0 })
            {
                double[] pt = EvalPoint(session, $"(osnap '({x} 0.05 0.0) \"nea\")");
                Assert.NotNull(pt);
                double dist = Math.Sqrt(Math.Pow(pt[0] - x, 2) + Math.Pow(pt[1] - 0.05, 2));
                Assert.True(dist <= 0.89, $"x={x}: nearest ({pt[0]:F4}, {pt[1]:F4}) is {dist:F4} from cursor (> 0.89)");
            }
        }

        #endregion

        #region Row 2: HATCH snap and OSOPTIONS

        [Fact]
        public void Row02_Osoptions_ControlsPatternHatchSnapping_WhileSolidHatchNeverSnaps()
        {
            var db = new DxfDatabase("AC1027");
            var patternHatch = new DxfHatch();
            patternHatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            patternHatch.PatternAngle = 0.0;
            patternHatch.PatternSpace = 2.0;
            patternHatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(10, 0), new GeoPoint2(10, 10), new GeoPoint2(0, 10) },
                null
            );
            db.ModelSpace.AppendEntity(patternHatch);

            var solidHatch = new DxfHatch();
            solidHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            solidHatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(20, 0), new GeoPoint2(30, 0), new GeoPoint2(30, 10), new GeoPoint2(20, 10) },
                null
            );
            db.ModelSpace.AppendEntity(solidHatch);

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(5, -2, 0), new GeoPoint3(5, 12, 0)));

            CadCommandSession session = OpenSession(db, aperture: 1.0);

            // OSOPTIONS bounds 0..7.
            Run(session, "OSOPTIONS", "-1");
            Assert.Equal("Requires an integer between 0 and 7.", session.History.Last());
            Run(session, "8");
            Assert.Equal("Requires an integer between 0 and 7.", session.History.Last());
            Run(session, "1");

            // OSOPTIONS=1 ignores pattern hatch (AutoCAD 2021 09-hatch-snap-pickstyle:162-178).
            Assert.Null(EvalPoint(session, "(osnap '(0.2 2.0 0.0) \"end\")"));
            Assert.Null(EvalPoint(session, "(osnap '(2.0 2.0 0.0) \"mid\")"));
            Assert.Null(EvalPoint(session, "(osnap '(2.0 2.0 0.0) \"nea\")"));
            Assert.Null(EvalPoint(session, "(osnap '(5.0 2.0 0.0) \"int\")"));

            // OSOPTIONS=0 snaps to pattern hatch lines (END, MID, NEA, INT, PER), never GCE.
            Run(session, "(setvar \"OSOPTIONS\" 0)");
            AssertPointNear(EvalPoint(session, "(osnap '(0.2 2.0 0.0) \"end\")"), 0.0, 2.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(2.0 2.0 0.0) \"mid\")"), 5.0, 2.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(2.0 2.1 0.0) \"nea\")"), 2.0, 2.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(5.0 2.0 0.0) \"int\")"), 5.0, 2.0, 0.0);
            Run(session, "(setvar \"LASTPOINT\" '(3.0 5.0 0.0))");
            AssertPointNear(EvalPoint(session, "(osnap '(3.0 2.0 0.0) \"per\")"), 3.0, 2.0, 0.0);
            Assert.Null(EvalPoint(session, "(osnap '(2.0 2.0 0.0) \"gce\")"));

            // SOLID hatch returns NIL for both OSOPTIONS=0 and OSOPTIONS=1.
            foreach (int oo in new[] { 0, 1 })
            {
                Run(session, "(setvar \"OSOPTIONS\" " + oo + ")");
                Assert.Null(EvalPoint(session, "(osnap '(20.2 0.2 0.0) \"end\")"));
                Assert.Null(EvalPoint(session, "(osnap '(25.0 0.2 0.0) \"mid\")"));
                Assert.Null(EvalPoint(session, "(osnap '(25.0 0.2 0.0) \"gce\")"));
                Assert.Null(EvalPoint(session, "(osnap '(22.0 0.1 0.0) \"nea\")"));
            }
        }

        #endregion

        #region Row 3: GCE on closed polylines with bulges and LISP (osnap)

        [Fact]
        public void Row03_ClosedPolylineWithBulges_GivesAnalyticalGce_AndLispOsnapTakesGcePrefixes()
        {
            var db = new DxfDatabase("AC1027");
            var poly = new DxfPolyline { Closed = true };
            poly.AddVertexAt(0, new GeoPoint2(20, 20), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(30, 20), 1.0, 0.0, 0.0);
            poly.AddVertexAt(2, new GeoPoint2(30, 30), 0.0, 0.0, 0.0);
            poly.AddVertexAt(3, new GeoPoint2(20, 30), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(poly);

            var circlePoly = new DxfPolyline { Closed = true };
            circlePoly.AddVertexAt(0, new GeoPoint2(40, 20), 1.0, 0.0, 0.0);
            circlePoly.AddVertexAt(1, new GeoPoint2(50, 20), 1.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(circlePoly);

            CadCommandSession session = OpenSession(db, aperture: 1.0);

            // AutoCAD 2021 (06-osnap-geometry:263-265): (27.0082, 25.0000, 0.0000).
            AssertPointNear(EvalPoint(session, "(osnap '(25.0 20.2 0.0) \"gce\")"), 27.0082, 25.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(34.8 25.0 0.0) \"gce\")"), 27.0082, 25.0, 0.0);

            // AutoCAD 2021 (probe2): 2-vertex bulge circle, prefixes gce/gcen/gcenter work, geometric is NIL.
            AssertPointNear(EvalPoint(session, "(osnap '(45.0 15.1 0.0) \"gce\")"), 45.0, 20.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(45.0 15.1 0.0) \"gcen\")"), 45.0, 20.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(45.0 15.1 0.0) \"gcenter\")"), 45.0, 20.0, 0.0);
            Assert.Null(EvalPoint(session, "(osnap '(45.0 15.1 0.0) \"geometric\")"));
        }

        [Fact]
        public void Row03_BlockReferenceGce_ReturnsNilForFourLines_AndReturnsCentroidForClosedPolylinesInBlock()
        {
            var db = new DxfDatabase("AC1027");

            // 1. Block of 4 separate LINEs forming a 10x10 square inserted at (300, 300): AutoCAD 2021 probe9 => NIL.
            var blkLines = new DxfBlockTableRecord { Name = "BLK_LINES" };
            db.BlockTable.Add(blkLines);
            blkLines.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            blkLines.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0)));
            blkLines.AppendEntity(new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(0, 10, 0)));
            blkLines.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(0, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(300, 300, 0), blkLines));

            // 2. Block holding one closed straight LWPOLYLINE inserted at (350, 300): AutoCAD 2021 probe9 => (355, 305, 0).
            var blkPline = new DxfBlockTableRecord { Name = "BLK_PLINE" };
            db.BlockTable.Add(blkPline);
            var sq = new DxfPolyline { Closed = true };
            sq.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            sq.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 0.0, 0.0);
            sq.AddVertexAt(2, new GeoPoint2(10, 10), 0.0, 0.0, 0.0);
            sq.AddVertexAt(3, new GeoPoint2(0, 10), 0.0, 0.0, 0.0);
            blkPline.AppendEntity(sq);
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(350, 300, 0), blkPline));

            // 3. Block holding one closed 2-vertex bulge LWPOLYLINE inserted at (400, 300): AutoCAD 2021 probe9 => (405, 300, 0).
            var blkBulge = new DxfBlockTableRecord { Name = "BLK_BULGE" };
            db.BlockTable.Add(blkBulge);
            var bulgeCircle = new DxfPolyline { Closed = true };
            bulgeCircle.AddVertexAt(0, new GeoPoint2(0, 0), 1.0, 0.0, 0.0);
            bulgeCircle.AddVertexAt(1, new GeoPoint2(10, 0), 1.0, 0.0, 0.0);
            blkBulge.AppendEntity(bulgeCircle);
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(400, 300, 0), blkBulge));

            CadCommandSession session = OpenSession(db, aperture: 1.5);
            Run(session, "(setvar \"OSMODE\" 0)");

            Assert.Null(EvalPoint(session, "(osnap '(305.0 300.1 0.0) \"gce\")"));
            AssertPointNear(EvalPoint(session, "(osnap '(355.0 300.1 0.0) \"gce\")"), 355.0, 305.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(405.0 295.1 0.0) \"gce\")"), 405.0, 300.0, 0.0);
        }

        #endregion

        #region Row 4: OSNAPCOORD, -OSNAP in Core, and typed overrides in Core

        [Fact]
        public void Row04_Osnapcoord_ControlsRunningOsnapOnTypedAndScriptCoordinates()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadCommandSession session = OpenSession(db, aperture: 1.0);

            // Bounds 0..2, default 2.
            Assert.Equal("2", session.Registry.FindVariable("OSNAPCOORD").GetValue(session));
            Run(session, "OSNAPCOORD", "-1");
            Assert.Equal("Requires an integer between 0 and 2.", session.History.Last());
            Run(session, "3");
            Assert.Equal("Requires an integer between 0 and 2.", session.History.Last());
            Run(session, "2");

            // LISP (command): OSNAPCOORD 0 -> snaps; 1 -> raw; 2 -> snaps (AutoCAD 2021 05-osnap-modes-vars:274-290).
            Run(session, "(setvar \"OSMODE\" 1)");
            Run(session, "(setvar \"OSNAPCOORD\" 0)", "(command \"_.ID\" \"0.2,0.1\")");
            Assert.Equal(0.0, session.LastPoint.X, 4);
            Assert.Equal(0.0, session.LastPoint.Y, 4);

            Run(session, "(setvar \"OSNAPCOORD\" 1)", "(command \"_.ID\" \"0.2,0.1\")");
            Assert.Equal(0.2, session.LastPoint.X, 4);
            Assert.Equal(0.1, session.LastPoint.Y, 4);

            Run(session, "(setvar \"OSNAPCOORD\" 2)", "(command \"_.ID\" \"0.2,0.1\")");
            Assert.Equal(0.0, session.LastPoint.X, 4);
            Assert.Equal(0.0, session.LastPoint.Y, 4);

            // Keyboard input with OSNAPCOORD=2 ignores running OSMODE; with OSNAPCOORD=0 snaps.
            Run(session, "ID", "0.2,0.1");
            Assert.Equal(0.2, session.LastPoint.X, 4);
            Assert.Equal(0.1, session.LastPoint.Y, 4);

            Run(session, "(setvar \"OSNAPCOORD\" 0)", "ID", "0.2,0.1");
            Assert.Equal(0.0, session.LastPoint.X, 4);
            Assert.Equal(0.0, session.LastPoint.Y, 4);

            // Miss falls back to typed point; bit 16384 disables running osnap.
            Run(session, "(command \"_.ID\" \"50,50\")");
            Assert.Equal(50.0, session.LastPoint.X, 4);
            Assert.Equal(50.0, session.LastPoint.Y, 4);

            Run(session, "(setvar \"OSMODE\" 16385)", "(command \"_.ID\" \"0.2,0.1\")");
            Assert.Equal(0.2, session.LastPoint.X, 4);
            Assert.Equal(0.1, session.LastPoint.Y, 4);
        }

        [Fact]
        public void Row04_MinusOsnapAndTypedOverrides_WorkInCoreSession_OffAndEmptyEnterClearOsmode()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadCommandSession session = OpenSession(db, aperture: 1.0);

            Run(session, "(setvar \"OSMODE\" 35)", "_.-OSNAP", "OFF");
            Assert.Equal("0", session.Registry.FindVariable("OSMODE").GetValue(session));

            Run(session, "(setvar \"OSMODE\" 35)", "_.-OSNAP", Enter);
            Assert.Equal("0", session.Registry.FindVariable("OSMODE").GetValue(session));

            Run(session, "(setvar \"OSMODE\" 16385)", "_.-OSNAP", "MID");
            Assert.Contains("Current osnap modes: End", session.History);
            Assert.Equal("2", session.Registry.FindVariable("OSMODE").GetValue(session));

            // Core TypedWordTaker accepts _END and _NON (and _NON prints no " of").
            Run(session, "(setvar \"OSMODE\" 1)", "(setvar \"OSNAPCOORD\" 0)");
            Run(session, "ID");
            Assert.True(session.FeedTyped("_NON"));
            Assert.Equal("Specify point: _non", session.History.Last());
            Run(session, "0.2,0.1");
            Assert.Equal(0.2, session.LastPoint.X, 4);
            Assert.Equal(0.1, session.LastPoint.Y, 4);

            Run(session, "(setvar \"OSMODE\" 0)", "ID");
            Assert.True(session.FeedTyped("_END"));
            Run(session, "0.2,0.1");
            Assert.Equal(0.0, session.LastPoint.X, 4);
            Assert.Equal(0.0, session.LastPoint.Y, 4);
        }

        #endregion

        #region Row 5: Deferred PER/TAN and typed _PER/_TAN with no base point

        [Fact]
        public void Row05_DeferredTangentAndPerpendicular_AndIdWithLastPoint_MatchAutoCad2021()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(130, 0, 0), new GeoVector3(0, 0, 1), 5));
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(150, 0, 0), new GeoVector3(0, 0, 1), 10));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(110, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(170, -10, 0), new GeoPoint3(170, 10, 0)));
            CadCommandSession session = OpenSession(db, aperture: 2.0);
            Run(session, "(setvar \"OSMODE\" 0)");

            // 1. LINE _TAN -> _TAN between two circles of different radii (AutoCAD probe: (128.7500,4.8412) -> (147.5000,9.6825)).
            Run(session, "LINE");
            Assert.True(session.FeedTyped("_TAN"));
            Run(session, "130,5");
            Assert.True(session.FeedTyped("_TAN"));
            Run(session, "150,10", Enter);
            DxfLine tanTan = All<DxfLine>(session.Document.ModelSpace).Last();
            Assert.Equal(128.75, tanTan.StartPoint.X, 3);
            Assert.Equal(4.8412, tanTan.StartPoint.Y, 3);
            Assert.Equal(147.5, tanTan.EndPoint.X, 3);
            Assert.Equal(9.6825, tanTan.EndPoint.Y, 3);

            // 2. LINE _TAN -> plain point (AutoCAD probe: (127.8606,4.5192) -> (150,15)).
            Run(session, "LINE");
            Assert.True(session.FeedTyped("_TAN"));
            Run(session, "130,5", "150,15", Enter);
            DxfLine tanPt = All<DxfLine>(session.Document.ModelSpace).Last();
            Assert.Equal(127.8606, tanPt.StartPoint.X, 3);
            Assert.Equal(4.5192, tanPt.StartPoint.Y, 3);
            Assert.Equal(150.0, tanPt.EndPoint.X, 3);
            Assert.Equal(15.0, tanPt.EndPoint.Y, 3);

            // 3. LINE _PER -> plain point (AutoCAD probe: (108,0) -> (108,10)).
            Run(session, "LINE");
            Assert.True(session.FeedTyped("_PER"));
            Run(session, "105,0", "108,10", Enter);
            DxfLine perPt = All<DxfLine>(session.Document.ModelSpace).Last();
            Assert.Equal(108.0, perPt.StartPoint.X, 3);
            Assert.Equal(0.0, perPt.StartPoint.Y, 3);
            Assert.Equal(108.0, perPt.EndPoint.X, 3);
            Assert.Equal(10.0, perPt.EndPoint.Y, 3);

            // 4. LINE _TAN -> _PER (AutoCAD probe: (130,5) -> (170,5)).
            Run(session, "LINE");
            Assert.True(session.FeedTyped("_TAN"));
            Run(session, "130,5");
            Assert.True(session.FeedTyped("_PER"));
            Run(session, "170,5", Enter);
            DxfLine tanPer = All<DxfLine>(session.Document.ModelSpace).Last();
            Assert.Equal(130.0, tanPer.StartPoint.X, 3);
            Assert.Equal(5.0, tanPer.StartPoint.Y, 3);
            Assert.Equal(170.0, tanPer.EndPoint.X, 3);
            Assert.Equal(5.0, tanPer.EndPoint.Y, 3);

            // 5. ID _PER and ID _TAN with no prompt base point use LASTPOINT (AutoCAD 07-deep-probes:698-706 & probe:675-685).
            Run(session, "(setvar \"LASTPOINT\" '(150.0 5.0 0.0))", "ID");
            Assert.True(session.FeedTyped("_PER"));
            Run(session, "105,0");
            Assert.Equal(150.0, session.LastPoint.X, 3);
            Assert.Equal(0.0, session.LastPoint.Y, 3);

            Run(session, "(setvar \"LASTPOINT\" '(120.0 0.0 0.0))", "ID");
            Assert.True(session.FeedTyped("_TAN"));
            Run(session, "130,5");
            Assert.Equal(127.5, session.LastPoint.X, 3);
            Assert.Equal(4.3301, session.LastPoint.Y, 3);

            // 6. LINE _TAN on empty space refuses with "No found for specified point." + "Invalid point.".
            Run(session, "LINE");
            Assert.True(session.FeedTyped("_TAN"));
            Run(session, "500,500");
            Assert.Contains("No found for specified point.", session.History);
            Assert.Equal("Invalid point.", session.History.Last());
            Assert.Equal("Specify first point:", session.PromptText);
        }

        #endregion

        #region Row 13: INS snap on DIMENSION text

        [Fact]
        public void Row13_InsertionSnap_FindsDimensionTextInsertionPoint()
        {
            var db = new DxfDatabase("AC1027");
            CadCommandSession session = OpenSession(db, aperture: 2.0);
            Run(session, "(setvar \"OSMODE\" 0)");

            // DIMTAD 0 with DIMTXT 0.18 and DIMASZ 0.18 (matching AutoCAD 2021's imperial Standard dimstyle in probe8-dim):
            // text fits centred on the dimension line, giving exact INS = (5.0, 45.0, 0.0).
            Run(
                session,
                "(setvar \"DIMTAD\" 0)",
                "(setvar \"DIMTXT\" 0.18)",
                "(setvar \"DIMASZ\" 0.18)",
                "DIMLINEAR",
                "0,40",
                "10,40",
                "5,45"
            );
            AssertPointWithin(EvalPoint(session, "(osnap '(5.0 45.2 0.0) \"ins\")"), 5.0, 45.0, 0.0, 1E-4);

            // DIMTAD 1 (text above dimension line): INS matches the dimension's TextPosition (group 11) with one INS point.
            Run(session, "(setvar \"DIMTAD\" 1)", "DIMLINEAR", "20,40", "30,40", "25,45");
            DxfDimension dimAbove = session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();
            AssertPointWithin(
                EvalPoint(session, "(osnap '(25.0 45.2 0.0) \"ins\")"),
                dimAbove.TextPosition.X,
                dimAbove.TextPosition.Y,
                dimAbove.TextPosition.Z,
                1E-4
            );
            Assert.Single(
                session.Document.GetPickIndex(session.Document.ModelSpace).List.InsertionPointsOf(dimAbove.Handle)
            );

            // Multi-run \X override (<>\Xbelow): renders two separate DisplayText2 items (above and below the line), yet
            // registers a single INS point at TextPosition (group 11), matching AutoCAD 2021.
            Run(session, "(setvar \"DIMTAD\" 0)", "DIMLINEAR", "40,40", "50,40", "T", "<>\\Xbelow", "45,45");
            DxfDimension dimMulti = session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();
            DisplayList2 modelList = session.Document.GetPickIndex(session.Document.ModelSpace).List;
            int textRunCount = modelList.Items.OfType<DisplayText2>().Count(t => t.Handle == dimMulti.Handle);
            Assert.True(textRunCount > 1, "Expected \\X dimension override to emit multiple DisplayText2 items.");
            Assert.Single(modelList.InsertionPointsOf(dimMulti.Handle));
            AssertPointWithin(
                EvalPoint(session, "(osnap '(45.0 45.2 0.0) \"ins\")"),
                dimMulti.TextPosition.X,
                dimMulti.TextPosition.Y,
                dimMulti.TextPosition.Z,
                1E-4
            );
        }

        #endregion

        #region Row 16: 3D Z preserved on Object Snap and skew INT rejected

        [Fact]
        public void Row16_ThreeDGeometry_PreservesZ_AndSkewLinesRejectIntWhileAppTakesTopZ()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 5)));
            // Skew pair A: Z=0 then Z=10 -> APP takes Z=10.
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 40, 0), new GeoPoint3(110, 50, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 50, 10), new GeoPoint3(110, 40, 10)));
            // Skew pair B: Z=10 then Z=0 -> APP takes Z=0.
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(120, 50, 10), new GeoPoint3(130, 40, 10)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(120, 40, 0), new GeoPoint3(130, 50, 0)));
            // Coplanar pair at Z=5 -> INT returns (145,45,5).
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(140, 40, 5), new GeoPoint3(150, 50, 5)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(140, 50, 5), new GeoPoint3(150, 40, 5)));
            // Point, circle, elevated polyline at Z=7.
            db.ModelSpace.AppendEntity(new DxfDBPoint(new GeoPoint3(160, 40, 7)));
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(180, 40, 7), new GeoVector3(0, 0, 1), 5));
            var pl = new DxfPolyline { Closed = true, Elevation = 7.0 };
            pl.AddVertexAt(0, new GeoPoint2(190, 40), 0, 0, 0);
            pl.AddVertexAt(1, new GeoPoint2(200, 40), 0, 0, 0);
            pl.AddVertexAt(2, new GeoPoint2(200, 50), 0, 0, 0);
            pl.AddVertexAt(3, new GeoPoint2(190, 50), 0, 0, 0);
            db.ModelSpace.AppendEntity(pl);

            CadCommandSession session = OpenSession(db, aperture: 1.0);

            AssertPointNear(EvalPoint(session, "(osnap '(9.5 0.1 0.0) \"end\")"), 10.0, 0.0, 5.0);
            AssertPointNear(EvalPoint(session, "(osnap '(5.1 0.2 0.0) \"mid\")"), 5.0, 0.0, 2.5);
            AssertPointNear(EvalPoint(session, "(osnap '(3.0 0.3 0.0) \"nea\")"), 3.0, 0.0, 1.5);

            Assert.Null(EvalPoint(session, "(osnap '(105.0 45.0 0.0) \"int\")"));
            AssertPointNear(EvalPoint(session, "(osnap '(105.0 45.0 0.0) \"app\")"), 105.0, 45.0, 10.0);
            AssertPointNear(EvalPoint(session, "(osnap '(125.0 45.0 0.0) \"app\")"), 125.0, 45.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(145.0 45.0 0.0) \"int\")"), 145.0, 45.0, 5.0);

            AssertPointNear(EvalPoint(session, "(osnap '(160.1 40.1 0.0) \"nod\")"), 160.0, 40.0, 7.0);
            AssertPointNear(EvalPoint(session, "(osnap '(185.0 40.1 0.0) \"cen\")"), 180.0, 40.0, 7.0);
            AssertPointNear(EvalPoint(session, "(osnap '(185.0 40.1 0.0) \"qua\")"), 185.0, 40.0, 7.0);
            AssertPointNear(EvalPoint(session, "(osnap '(190.1 40.1 0.0) \"end\")"), 190.0, 40.0, 7.0);
            AssertPointNear(EvalPoint(session, "(osnap '(195.0 40.1 0.0) \"gce\")"), 195.0, 45.0, 7.0);
        }

        [Fact]
        public void Row16_BlockReferenceIntersection_UsesTransformedSubEntityWorldZ_NotInsertOriginZ()
        {
            var db = new DxfDatabase("AC1027");

            // Case 1: block line at local Z = -5 inserted at Z = +5 -> world Z = 0, meets Z = 0 line at (50, 0, 0).
            var blockMatch = new DxfBlockTableRecord { Name = "BLK_Z_MATCH" };
            db.BlockTable.Add(blockMatch);
            blockMatch.AppendEntity(new DxfLine(new GeoPoint3(-5, 0, -5), new GeoPoint3(5, 0, -5)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(50, 0, 5), blockMatch));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(50, -5, 0), new GeoPoint3(50, 5, 0)));

            // Case 2: block line at local Z = 100 inserted at Z = 0 -> world Z = 100, skew to Z = 0 line -> INT is nil.
            var blockSkew = new DxfBlockTableRecord { Name = "BLK_Z_SKEW" };
            db.BlockTable.Add(blockSkew);
            blockSkew.AppendEntity(new DxfLine(new GeoPoint3(-5, 0, 100), new GeoPoint3(5, 0, 100)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(80, 0, 0), blockSkew));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(80, -5, 0), new GeoPoint3(80, 5, 0)));

            CadCommandSession session = OpenSession(db, aperture: 1.5);
            Run(session, "(setvar \"OSMODE\" 0)", "(setvar \"OSNAPZ\" 0)");

            // AutoCAD 2021: INS takes INSERT's own Position.Z (5.0), while END and INT take the block line's world Z (0.0).
            AssertPointNear(EvalPoint(session, "(osnap '(50.1 0.1 0.0) \"ins\")"), 50.0, 0.0, 5.0);
            AssertPointNear(EvalPoint(session, "(osnap '(55.1 0.1 0.0) \"end\")"), 55.0, 0.0, 0.0);
            AssertPointNear(EvalPoint(session, "(osnap '(50.1 0.1 0.0) \"int\")"), 50.0, 0.0, 0.0);
            Assert.Null(EvalPoint(session, "(osnap '(80.1 0.1 0.0) \"int\")"));

            // Command-line ID _INS on the 3D INSERT also reports Position.Z = 5.0000 via PointElevation.
            Run(session, "ID");
            Assert.True(session.FeedTyped("_INS"));
            Run(session, "50.1,0.1");
            Assert.Contains("Z = 5.0000", session.History.Last());
        }

        #endregion

        #region Row 17: PICKSTYLE in LISP setvar vs SETVAR command

        [Fact]
        public void Row17_PickstyleInLisp_AcceptsOutOfRangeIntegerWithoutChangingValue_WhileSetvarRejects()
        {
            var db = new DxfDatabase("AC1027");
            CadCommandSession session = OpenSession(db);

            // AutoCAD 2021 (probe3): (setvar "PICKSTYLE" -1) returns -1 and leaves PICKSTYLE unchanged; same for 4.
            Run(session, "(setvar \"PICKSTYLE\" 2)");
            Assert.Equal("-1", Run(session, "(setvar \"PICKSTYLE\" -1)").History.Last().Trim());
            Assert.Equal("2", Run(session, "(getvar \"PICKSTYLE\")").History.Last().Trim());

            Run(session, "(setvar \"PICKSTYLE\" 1)");
            Assert.Equal("4", Run(session, "(setvar \"PICKSTYLE\" 4)").History.Last().Trim());
            Assert.Equal("1", Run(session, "(getvar \"PICKSTYLE\")").History.Last().Trim());

            // Command-line SETVAR still rejects out-of-range values.
            Run(session, "SETVAR", "PICKSTYLE", "-1");
            Assert.Equal("Requires an integer between 0 and 3.", session.History.Last());
            Run(session, Esc);
        }

        #endregion

        #region Row 18: STATUS shows bits 1024 and 16384

        [Theory]
        [InlineData(0, "Object snap modes:    None")]
        [InlineData(1024, "Object snap modes:    Gcenter")]
        [InlineData(1025, "Object snap modes:    Endpoint, Gcenter")]
        [InlineData(16384, "Object snap modes:")]
        [InlineData(16385, "Object snap modes:    Endpoint,")]
        [InlineData(16387, "Object snap modes:    Endpoint, Midpoint,")]
        public void Row18_Status_DisplaysOsmodeBits1024And16384AsAutoCad2021(int osmode, string expectedLine)
        {
            var db = new DxfDatabase("AC1027");
            CadCommandSession session = OpenSession(db);

            Run(session, "(setvar \"OSMODE\" " + osmode + ")", "STATUS");

            Assert.Contains(expectedLine, session.History);
        }

        #endregion
    }
}
