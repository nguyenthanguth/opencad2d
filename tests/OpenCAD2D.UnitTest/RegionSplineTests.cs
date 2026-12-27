using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regions edged by splines in the commands, with the curves AutoCAD 2021's console was asked about: the closed spline
    /// through (0, 0), (20, 5), (25, 20), (10, 30) and (-5, 15), and the open one through (0, 0), (10, 8), (20, 8) and (30, 0)
    /// closed by a line. AutoCAD's own MASSPROP integrates a spline to some 6 parts in 100 000; where its figure differs from
    /// the integral of the curve, the integral is asked for and AutoCAD's is said.
    /// </summary>
    public class RegionSplineTests
    {
        private static CadDocument Drawing(out CadCommandSession session, string version = "AC1027")
        {
            CadDocument document = CadDocument.From(new DxfDatabase(version), "plan.dxf");
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            return document;
        }

        private static string Last(CadDocument document) => document.ModelSpace.Block.Last().Handle;

        private static DxfUnknownEntity Region(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfUnknownEntity>().Single(e => e.DxfName == "REGION");

        private static void DrawClosedSpline(CadCommandSession session)
        {
            Run(session, "SPLINE", P(0, 0), P(20, 5), P(25, 20), P(10, 30), P(-5, 15), "C");

            // The tangent AutoCAD asks for at the end is answered with Enter.
            if (session.IsRunning)
            {
                Run(session, Enter);
            }
        }

        private static string ClosedSpline(CadDocument document, CadCommandSession session)
        {
            DrawClosedSpline(session);
            return Last(document);
        }

        private static string[] OpenSplineAndLine(CadDocument document, CadCommandSession session)
        {
            Run(session, "SPLINE", P(0, 0), P(10, 8), P(20, 8), P(30, 0), Enter);
            string spline = Last(document);
            Run(session, "LINE", P(30, 0), P(0, 0), Enter);
            return new[] { spline, Last(document) };
        }

        private static DxfSpline Square(double side)
        {
            // Degree 1: the spline is the polygon of its control points, so every figure of it is known by hand. The knots are
            // far from even, so that a corner falls inside any even cut of the parameter.
            var points = new[]
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(side, 0, 0),
                new GeoPoint3(side, side, 0),
                new GeoPoint3(0, side, 0),
                new GeoPoint3(0, 0, 0),
            };
            return new DxfSpline(1, false, false, false, points, new[] { 0.0, 0, 1, 10, 10.5, 11, 11 }, null, 0, 0);
        }

        private static string[] MassProp(CadCommandSession session, string handle)
        {
            int from = session.History.Count;
            Run(session, "MASSPROP", new[] { handle }, Enter, "N");
            return session
                .History.Skip(from)
                .SkipWhile(h => !h.StartsWith(" -----", StringComparison.Ordinal))
                .ToArray();
        }

        /// <summary>The number on the line of the report that starts so, or on the line below it.</summary>
        private static double Figure(string[] report, string starts, int below = 0)
        {
            int at = Array.FindIndex(report, l => l.StartsWith(starts, StringComparison.Ordinal));
            string line = report[at + below];
            return double.Parse(line.Substring(line.IndexOf(':', 20) + 1).Trim(), CultureInfo.InvariantCulture);
        }

        [Fact]
        public void Region_OfAClosedSpline_IsMeasured_ItsBoxThatOfTheControlPoints()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "REGION", new[] { ClosedSpline(document, session) }, Enter);

            Assert.Contains("1 loop extracted.", session.History);
            Assert.Contains("1 Region created.", session.History);
            string[] report = MassProp(session, Region(document).Handle);

            // AutoCAD 2021 wrote 741.6562, (9.5327, 14.3693), 197694.9136 and this box.
            Assert.Equal("Area:                    741.6566", report[1]);
            Assert.Equal("Perimeter:               97.4076", report[2]);
            Assert.Equal("Bounding box:         X: -7.8784  --  29.3815", report[3]);
            Assert.Equal("                      Y: -2.1545  --  35.3752", report[4]);
            Assert.Equal("Centroid:             X: 9.5332", report[5]);
            Assert.Equal("                      Y: 14.3693", report[6]);
            Assert.InRange(Figure(report, "Moments of inertia:"), 197694.9136 - 1.0, 197694.9136 + 1.0);
        }

        [Fact]
        public void Region_OfAnOpenSplineAndALine_IsOneRegion_AndUndoneAndRedone()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "REGION", OpenSplineAndLine(document, session), Enter);

            Assert.True(document.Undo());
            Assert.Empty(document.ModelSpace.Block.OfType<DxfUnknownEntity>());
            Assert.True(document.Redo());

            // AutoCAD 2021's report.
            string[] report = MassProp(session, Region(document).Handle);
            Assert.Equal("Area:                    178.9332", report[1]);
            Assert.Equal("Perimeter:               66.0721", report[2]);
            Assert.Equal("Moments of inertia:   X: 3272.2781", report[7]);
            Assert.Equal("                      Y: 48297.4249", report[8]);
            Assert.Equal("Product of inertia:  XY: -9614.7904", report[9]);
        }

        [Theory]
        [InlineData("UNION", 235.4818)]
        [InlineData("SUBTRACT", 122.3845)]
        [InlineData("INTERSECT", 56.5487)]
        public void Booleans_OfASplineRegionAndACircle_HaveAutoCadsAreas(string command, double area)
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "REGION", OpenSplineAndLine(document, session), Enter);
            string a = Region(document).Handle;
            Run(session, "CIRCLE", P(15, 0), "6");
            Run(session, "REGION", new[] { Last(document) }, Enter);
            string b = Last(document);

            if (command == "SUBTRACT")
            {
                Run(session, command, new[] { a }, Enter, new[] { b }, Enter);
            }
            else
            {
                Run(session, command, new[] { a, b }, Enter);
            }

            Assert.Equal(area, Region(document).GetRegionShape().Area, 4);
        }

        [Fact]
        public void Region_OfASplineThatCrossesItself_SaysAutoCadsWords_AndLeavesTheDrawing()
        {
            var database = new DxfDatabase("AC1027");
            var points = new[]
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(20, 20, 0),
                new GeoPoint3(20, 0, 0),
                new GeoPoint3(0, 20, 0),
                new GeoPoint3(0, 0, 0),
            };
            var eight = new DxfSpline(3, false, true, false, points, new[] { 0.0, 0, 0, 0, 1, 2, 2, 2, 2 }, null, 0, 0);
            database.ModelSpace.AppendEntity(eight);
            CadDocument document = CadDocument.From(database, "plan.dxf");
            CadCommandSession session = Session(document);
            string before = document.Database.ToText();

            Run(session, "REGION", new[] { eight.Handle }, Enter);

            int said = session.History.ToList().IndexOf("1 closed, degenerate or unsupported object rejected.");
            Assert.True(said >= 0, string.Join("\n", session.History));
            Assert.Equal("0 loops extracted.", session.History[said + 1]);
            Assert.Equal("0 Regions created.", session.History[said + 2]);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void Region_OfAStraightSplineAndALine_SaysTheEdgesAreColinear()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "SPLINE", P(0, 0), P(10, 0), P(20, 0), P(30, 0), Enter);
            string spline = Last(document);
            Run(session, "LINE", P(30, 0), P(0, 0), Enter);
            Run(session, "REGION", new[] { spline, Last(document) }, Enter);

            Assert.Contains("All open edges cannot be colinear.", session.History);
            Assert.Contains("0 Regions created.", session.History);
        }

        [Fact]
        public void MassProp_IntegratesASplineKnotSpanByKnotSpan()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(
                DxfUnknownEntity.CreateRegion(
                    DxfRegionShape.Create(new[] { Square(100) }, null, Tolerance.Default),
                    database
                )
            );
            CadDocument document = CadDocument.From(database, "plan.dxf");
            CadCommandSession session = Session(document);

            string[] report = MassProp(session, Region(document).Handle);

            Assert.Contains("Area:                    10000.0000", report);
            Assert.Contains("Perimeter:               400.0000", report);
            Assert.Contains("Centroid:             X: 50.0000", report);
            Assert.Contains("                      Y: 50.0000", report);
            Assert.Contains("Moments of inertia:   X: 33333333.3333", report);
            Assert.Contains("Product of inertia:  XY: -25000000.0000", report);
        }

        // MOVE, SCALE and MIRROR give AutoCAD 2021's boxes. After ROTATE it gives -13.0161 to 15.5464, the box of the curve
        // itself; the box here stays that of the control points, as for a region not turned.
        [Theory]
        [InlineData("MOVE", 92.1216, 129.3815, 109.5327, 64.3693)]
        [InlineData("ROTATE", -16.0372, 17.4734, 1.0709, 17.2106)]
        [InlineData("SCALE", -19.6960, 73.4537, 23.8318, 35.9233)]
        [InlineData("MIRROR", -2.1545, 35.3752, 14.3693, 9.5327)]
        public void ASplineRegionMovedOrTurned_KeepsItsBoxAndCentroidWithIt(
            string command,
            double low,
            double high,
            double x,
            double y
        )
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "REGION", new[] { ClosedSpline(document, session) }, Enter);
            string region = Region(document).Handle;

            switch (command)
            {
                case "MOVE":
                    Run(session, "MOVE", new[] { region }, Enter, P(0, 0), P(100, 50));
                    break;
                case "ROTATE":
                    Run(session, "ROTATE", new[] { region }, Enter, P(0, 0), "30");
                    break;
                case "SCALE":
                    Run(session, "SCALE", new[] { region }, Enter, P(0, 0), "2.5");
                    break;
                default:
                    Run(session, "MIRROR", new[] { region }, Enter, P(0, 0), P(1, 1), "Y");
                    break;
            }

            string[] report = MassProp(session, Region(document).Handle);

            Assert.Contains(
                string.Format(CultureInfo.InvariantCulture, "Bounding box:         X: {0:F4}  --  {1:F4}", low, high),
                report
            );
            Assert.InRange(Figure(report, "Centroid:"), x - 0.0015, x + 0.0015);
            Assert.InRange(Figure(report, "Centroid:", 1), y - 0.0015, y + 0.0015);
        }

        [Fact]
        public void ListAreaHatchAndExplode_TakeASplineRegion()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "REGION", new[] { ClosedSpline(document, session) }, Enter);
            string region = Region(document).Handle;

            Run(session, "AREA", "O", new[] { region });
            Assert.Contains(session.History, l => l.StartsWith("Area = 741.6566", StringComparison.Ordinal));

            // LIST's box is that of the curve, as AutoCAD's: -5.4440 to 25.4767.
            Run(session, "LIST", new[] { region }, Enter);
            string said = string.Join("\n", session.History);
            Assert.Contains("Area: 741.6566", said);
            Assert.Contains("Lower Bound X = -5.4440", said);

            Run(session, "-HATCH", "P", "ANSI31", "1", "0", "S", new[] { region }, Enter, Enter);
            DxfHatch hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Contains(hatch.GetLoopAt(0).Curves, c => c is GeoSpline3);

            Run(session, "EXPLODE", new[] { region }, Enter);
            Assert.Empty(document.ModelSpace.Block.OfType<DxfUnknownEntity>());
            Assert.Single(document.ModelSpace.Block.OfType<DxfSpline>());
        }

        [Fact]
        public void BoundaryOfTypeRegion_PickedInsideASpline_MakesTheRegionOfTheSpline()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            DrawClosedSpline(session);
            Run(session, "-BOUNDARY", "A", "O", "R", "", P(10, 10), Enter);

            Assert.True(document.ModelSpace.Block.Any(e => e.DxfName == "REGION"), string.Join("\n", session.History));
            Assert.Equal(741.6566, Region(document).GetRegionShape().Area, 4);
        }

        [Theory]
        [InlineData(16, 7528.05)]
        [InlineData(40, 7588.78)]
        public void BoundaryOfTypeRegion_PickedInsideASplineOfManyTeeth_MakesTheRegionOfTheCurve(int teeth, double area)
        {
            // A wheel of teeth between the radii 35 and 65. The 64 points the finder draws the spline through cut its teeth
            // off: they close 7 652 of the 16 teeth, 1.6 parts in 100 more than the curve. AutoCAD 2021 keeps a REGION of
            // 7528.059 (16 teeth) and 7588.781 (40) where -HATCH picks the centre with HPBOUNDRETAIN 1.
            var points = new GeoPoint3[2 * teeth + 1];

            for (int i = 0; i <= 2 * teeth; i++)
            {
                double angle = Math.PI * (i % (2 * teeth)) / teeth;
                double radius = i % 2 == 0 ? 65.0 : 35.0;
                points[i] = new GeoPoint3(radius * Math.Cos(angle), radius * Math.Sin(angle), 0);
            }

            double[] knots = Enumerable
                .Range(0, points.Length + 4)
                .Select(k => (double)Math.Max(0, Math.Min(points.Length - 3, k - 3)))
                .ToArray();
            CadDocument document = Drawing(out CadCommandSession session);
            document.ModelSpace.Block.AppendEntity(
                new DxfSpline(3, false, false, false, points, knots, null, 1E-10, 1E-10)
            );

            Run(session, "HPBOUND", "0", "-BOUNDARY", P(0, 0), Enter);

            Assert.Contains("BOUNDARY created 1 region", session.History);
            Assert.InRange(Region(document).GetRegionShape().Area, area - 0.05, area + 0.05);
        }

        [Fact]
        public void HatchEdit_RecreatesASplineHatchBoundaryAsARegion()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            string spline = ClosedSpline(document, session);
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", "S", new[] { spline }, Enter, Enter);
            string hatch = Last(document);
            Run(session, "-HATCHEDIT", new[] { hatch }, "B", "R", "N");

            Assert.Equal(741.6566, Region(document).GetRegionShape().Area, 4);
        }

        [Fact]
        public void AViewportClippedByASplineRegion_ShowsTheShapeOfTheSpline()
        {
            CadDocument document = Blank();
            document.CurrentSpace = document.Spaces[1];
            CadCommandSession session = Session(document);
            Run(session, "MV", P(-50, -50), P(150, 150));
            string viewport = All<DxfViewport>(document.CurrentSpace).Last().Handle;

            // The region is made by the library, so that the test is of the clip alone.
            DxfRegionShape shape = DxfRegionShape.Create(new[] { Square(100) }, null, Tolerance.Default);
            DxfUnknownEntity region = DxfUnknownEntity.CreateRegion(shape, document.Database);
            document.CurrentSpace.Block.AppendEntity(region);
            document = CadDocument.From(document.Database, "plan.dxf");
            document.CurrentSpace = document.Spaces[1];
            session = Session(document);

            Run(session, "VPCLIP", new[] { viewport }, new[] { region.Handle });

            DisplayClip2 outline = CadViewportClips.OutlineOf(Entity<DxfViewport>(document, viewport));
            double area = 0.0;

            for (int i = 0; i < outline.Count; i++)
            {
                int j = (i + 1) % outline.Count;
                area += (outline.X(i) * outline.Y(j)) - (outline.X(j) * outline.Y(i));
            }

            // The square of 100 is the whole of it; the chord from the start of the spline to its end had nothing in it.
            Assert.Equal(10000.0, Math.Abs(area) / 2.0, 3);
        }

        [Theory]
        [InlineData("AC1024", ".dxf")]
        [InlineData("AC1032", ".dxf")]
        [InlineData("AC1024", ".dwg")]
        [InlineData("AC1032", ".dwg")]
        public void ASplineRegion_IsReadBackFromDxfAndDwg(string version, string extension)
        {
            CadDocument document = Drawing(out CadCommandSession session, version);
            Run(session, "REGION", new[] { ClosedSpline(document, session) }, Enter);
            string folder = Path.Combine(Path.GetTempPath(), "c31-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "region" + extension);
                CadDrawingFile.Save(document.Database, path);

                Assert.Equal(741.6566, Region(CadDocument.Open(path)).GetRegionShape().Area, 4);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
