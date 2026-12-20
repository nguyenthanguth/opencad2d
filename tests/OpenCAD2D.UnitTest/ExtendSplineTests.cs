using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXTEND and TRIM shift-extend of open SPLINEs (fit-point, cubic/quadratic/rational CV, Standard/Quick/Edge=Extend,
    /// preview, miss wording and undo), measured against AutoCAD 2021's console (accoreconsole).
    /// </summary>
    public sealed class ExtendSplineTests
    {
        private static CadDocument Drawing(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "extend-spline.dxf");
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfSpline NaturalFitSpline()
        {
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0), new GeoPoint3(20, 0, 0) },
                3,
                1E-10
            );
            return spline;
        }

        private static DxfSpline CubicCv(double uMax) =>
            new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(5, 10, 0),
                    new GeoPoint3(15, 10, 0),
                    new GeoPoint3(20, 0, 0),
                },
                new[] { 0.0, 0, 0, 0, uMax, uMax, uMax, uMax },
                null,
                1E-10,
                1E-9
            );

        [Fact]
        public void ExtendFitSpline_AtEndThenAgainAndAtStart_MatchesAutoCad2021AndUndoesCleanly()
        {
            // AutoCAD 2021: fit spline (0,0)-(10,10)-(20,0) extended to x=25 -> 5 to 8 CPs, end (25,-7.5),
            // then x=35 -> 11 CPs, end (35,-22.5), then start to x=-5 -> 14 CPs, start (-5,-7.5); handle kept.
            DxfSpline spline = NaturalFitSpline();
            IReadOnlyList<GeoPoint3> originalCps = spline.ControlPoints;
            var wall25 = new DxfLine(new GeoPoint3(25, -50, 0), new GeoPoint3(25, 50, 0));
            var wall35 = new DxfLine(new GeoPoint3(35, -50, 0), new GeoPoint3(35, 50, 0));
            var wallNeg5 = new DxfLine(new GeoPoint3(-5, -50, 0), new GeoPoint3(-5, 50, 0));
            CadDocument document = Drawing(spline, wall25, wall35, wallNeg5);
            string handle = spline.Handle;
            string before = document.Database.ToText();

            Start(document, "EXTEND", P(19, 2), Enter);
            DxfSpline after1 = Entity<DxfSpline>(document, handle);
            Assert.Equal(8, after1.NumControlPoints);
            Near(new GeoPoint3(25, -7.5, 0), after1.EndPoint);
            Assert.Equal(2.5 * Math.Sqrt(200.0), after1.EndParam, 6);

            for (int i = 0; i < originalCps.Count; i++)
            {
                Assert.Equal(
                    BitConverter.DoubleToInt64Bits(originalCps[i].X),
                    BitConverter.DoubleToInt64Bits(after1.ControlPoints[i].X)
                );
                Assert.Equal(
                    BitConverter.DoubleToInt64Bits(originalCps[i].Y),
                    BitConverter.DoubleToInt64Bits(after1.ControlPoints[i].Y)
                );
            }

            // Preview of hovering near the end returns the extended spline without modifying the drawing.
            CadCommandSession previewSession = Start(document, "EXTEND");
            Assert.NotNull(previewSession.Prompt.Preview);
            Assert.NotEmpty(previewSession.Prompt.Preview.Items(P(22, -3)));
            Assert.Equal(8, Entity<DxfSpline>(document, handle).NumControlPoints);
            Run(previewSession, Enter);

            Start(document, "EXTEND", P(22, -3), Enter);
            DxfSpline after2 = Entity<DxfSpline>(document, handle);
            Assert.Equal(11, after2.NumControlPoints);
            Near(new GeoPoint3(35, -22.5, 0), after2.EndPoint);

            Start(document, "EXTEND", P(1, 2), Enter);
            DxfSpline after3 = Entity<DxfSpline>(document, handle);
            Assert.Equal(14, after3.NumControlPoints);
            Near(new GeoPoint3(-5, -7.5, 0), after3.StartPoint);
            Near(new GeoPoint3(35, -22.5, 0), after3.EndPoint);

            // The EXTEND the preview was shown for and Enter ended is a step of no edits between the first and the second
            // (AutoCAD 2021 makes one of every command), so four steps are taken back.
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void ExtendCubicQuadraticAndRationalCvSplines_MatchAutoCad2021()
        {
            // Cubic CV [0..1] to x=22: 4 -> 7 CPs, end (22, -5.5043637961), end knot 1.1584060633.
            DxfSpline c1 = CubicCv(1.0);
            var wall22 = new DxfLine(new GeoPoint3(22, -50, 0), new GeoPoint3(22, 50, 0));
            CadDocument doc1 = Drawing(c1, wall22);
            Start(doc1, "EXTEND", P(19, 2), Enter);
            DxfSpline c1After = Entity<DxfSpline>(doc1, c1.Handle);
            Assert.Equal(7, c1After.NumControlPoints);
            Near(new GeoPoint3(22.0, -5.5043637961, 0), c1After.EndPoint);
            Assert.Equal(1.1584060633, c1After.EndParam, 6);

            // Cubic CV [0..10] to x=25: 2 new spans (4 -> 10 CPs), end (25, -11.3416407865).
            DxfSpline c10 = CubicCv(10.0);
            var wall25 = new DxfLine(new GeoPoint3(25, -50, 0), new GeoPoint3(25, 50, 0));
            CadDocument doc10 = Drawing(c10, wall25);
            Start(doc10, "EXTEND", P(19, 2), Enter);
            DxfSpline c10After = Entity<DxfSpline>(doc10, c10.Handle);
            Assert.Equal(10, c10After.NumControlPoints);
            Near(new GeoPoint3(25.0, -11.3416407865, 0), c10After.EndPoint);
            Assert.Equal(13.5569401311, c10After.EndParam, 6);

            // Quadratic CV [0..2] to x=25: elevates to degree 3, 7 CPs, end (25, -6.2291666667).
            var quad = new DxfSpline(
                2,
                false,
                false,
                false,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0), new GeoPoint3(20, 0, 0) },
                new[] { 0.0, 0, 0, 2, 2, 2 },
                null,
                1E-10,
                1E-9
            );
            CadDocument docQ = Drawing(quad, new DxfLine(new GeoPoint3(25, -50, 0), new GeoPoint3(25, 50, 0)));
            Start(docQ, "EXTEND", P(19, 1), Enter);
            DxfSpline qAfter = Entity<DxfSpline>(docQ, quad.Handle);
            Assert.Equal(3, qAfter.Degree);
            Assert.Equal(7, qAfter.NumControlPoints);
            Near(new GeoPoint3(25.0, -6.2291666667, 0), qAfter.EndPoint);

            // Rational cubic (weights 2,3,4,0.5) to x=25: 7 CPs, end (25, -10.2582300510), weights kept + 0.5 appended.
            var rat = new DxfSpline(
                3,
                true,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(5, 10, 0),
                    new GeoPoint3(15, 10, 0),
                    new GeoPoint3(20, 0, 0),
                },
                new[] { 0.0, 0, 0, 0, 1, 1, 1, 1 },
                new[] { 2.0, 3.0, 4.0, 0.5 },
                1E-10,
                1E-9
            );
            CadDocument docR = Drawing(rat, new DxfLine(new GeoPoint3(25, -50, 0), new GeoPoint3(25, 50, 0)));
            Start(docR, "EXTEND", P(19, 2), Enter);
            DxfSpline rAfter = Entity<DxfSpline>(docR, rat.Handle);
            Assert.Equal(7, rAfter.NumControlPoints);
            Assert.True(rAfter.IsRational);
            Near(new GeoPoint3(25.0, -10.2582300510, 0), rAfter.EndPoint);
            Assert.Equal(new[] { 2.0, 3.0, 4.0, 0.5, 0.5, 0.5, 0.5 }, rAfter.Weights);
        }

        [Fact]
        public void TrimShiftExtendAndEdgeExtend_ExtendOpenSplineToBoundary()
        {
            // Shift-select in TRIM extends an open spline to a boundary.
            DxfSpline spline = NaturalFitSpline();
            var wall = new DxfLine(new GeoPoint3(25, -50, 0), new GeoPoint3(25, 50, 0));
            CadDocument doc = Drawing(spline, wall);
            CadCommandSession session = Start(doc, "TRIM");
            session.Feed(P(19, 2), true);
            Run(session, Enter);
            Near(new GeoPoint3(25, -7.5, 0), Entity<DxfSpline>(doc, spline.Handle).EndPoint);

            // Standard mode with Edge=Extend extends an open spline to an implied short edge.
            DxfSpline spline2 = NaturalFitSpline();
            var shortEdge = new DxfLine(new GeoPoint3(25, 10, 0), new GeoPoint3(25, 30, 0));
            CadDocument doc2 = Drawing(spline2, shortEdge);
            Start(doc2, "EXTEND", "O", "S", "B", new[] { shortEdge.Handle }, Enter, "E", "E", P(19, 2), Enter);
            Near(new GeoPoint3(25, -7.5, 0), Entity<DxfSpline>(doc2, spline2.Handle).EndPoint);
        }

        [Fact]
        public void ExtendOpenSpline_WhenPathMissesBoundary_WritesMissMessageAndLeavesUnchanged()
        {
            // Natural fit spline with an off-path short edge writes AutoCAD 2021's miss message.
            DxfSpline fit = NaturalFitSpline();
            var offWall = new DxfLine(new GeoPoint3(25, 10, 0), new GeoPoint3(25, 30, 0));
            CadDocument doc1 = Drawing(fit, offWall);
            CadCommandSession s1 = Start(doc1, "EXTEND", P(19, 2), Enter);
            Assert.Contains("Object does not intersect an edge.", s1.History);
            Assert.DoesNotContain("Cannot EXTEND this object.", s1.History);
            Assert.DoesNotContain("Path does not intersect with the bounding edge.", s1.History);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfSpline>(doc1, fit.Handle).EndPoint);

            // Cubic CV [0..1] whose C2 extension curves back before x=25 also misses with AutoCAD 2021's message.
            DxfSpline c1 = CubicCv(1.0);
            var farWall = new DxfLine(new GeoPoint3(25, -50, 0), new GeoPoint3(25, 50, 0));
            CadDocument doc2 = Drawing(c1, farWall);
            CadCommandSession s2 = Start(doc2, "EXTEND", P(19, 2), Enter);
            Assert.Contains("Object does not intersect an edge.", s2.History);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfSpline>(doc2, c1.Handle).EndPoint);

            // AutoCAD 2021 case M: multi-span degree-1 CV spline (3+ CPs) refuses at its end with the miss message and stays unchanged.
            var deg1Multi = new DxfSpline(
                1,
                false,
                false,
                false,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0), new GeoPoint3(20, 0, 0) },
                new[] { 0.0, 0, 1, 2, 2 },
                null,
                1E-10,
                1E-9
            );
            var deg1MultiStart = (DxfSpline)deg1Multi.Clone();
            CadDocument doc3 = Drawing(deg1Multi, new DxfLine(new GeoPoint3(25, -50, 0), new GeoPoint3(25, 50, 0)));
            CadCommandSession s3 = Start(doc3, "EXTEND", P(18, 2), Enter);
            Assert.Contains("Object does not intersect an edge.", s3.History);
            DxfSpline deg1After = Entity<DxfSpline>(doc3, deg1Multi.Handle);
            Assert.Equal(3, deg1After.NumControlPoints);
            Near(new GeoPoint3(20, 0, 0), deg1After.EndPoint);

            // AutoCAD 2021 case M2: the start of the same multi-span degree-1 spline extends to x=-5 (4 CPs, start (-5,-5)).
            CadDocument doc3Start = Drawing(
                deg1MultiStart,
                new DxfLine(new GeoPoint3(-5, -50, 0), new GeoPoint3(-5, 50, 0))
            );
            Start(doc3Start, "EXTEND", P(0.5, 0.5), Enter);
            DxfSpline deg1StartAfter = Entity<DxfSpline>(doc3Start, deg1MultiStart.Handle);
            Assert.Equal(4, deg1StartAfter.NumControlPoints);
            Near(new GeoPoint3(-5, -5, 0), deg1StartAfter.StartPoint);

            // A 2-CP degree-1 spline still extends to x=25 as AutoCAD 2021 does.
            var deg1Two = new DxfSpline(
                1,
                false,
                false,
                false,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0) },
                new[] { 0.0, 0, 1, 1 },
                null,
                1E-10,
                1E-9
            );
            CadDocument doc4 = Drawing(deg1Two, new DxfLine(new GeoPoint3(25, -50, 0), new GeoPoint3(25, 50, 0)));
            Start(doc4, "EXTEND", P(18, 0), Enter);
            DxfSpline deg1TwoAfter = Entity<DxfSpline>(doc4, deg1Two.Handle);
            Assert.Equal(3, deg1TwoAfter.NumControlPoints);
            Near(new GeoPoint3(25, 0, 0), deg1TwoAfter.EndPoint);
        }
    }
}
