using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What C61's review measured in AutoCAD 2021's console: SPLINEDIT on a periodic spline walks one period, a closed spline
    /// parted at its seam is open, STRETCH of a closed spline of fit points, and when JOIN fills gaps.
    /// </summary>
    public sealed class ReviewC61Tests
    {
        private static readonly GeoPoint3[] Period =
        {
            new GeoPoint3(0, 0, 0),
            new GeoPoint3(10, 0, 0),
            new GeoPoint3(15, 8, 0),
            new GeoPoint3(10, 16, 0),
            new GeoPoint3(0, 16, 0),
            new GeoPoint3(-5, 8, 0),
        };

        private const string Six = "0,0 10,0 15,8 10,16 0,16 -5,8";

        private static CadDocument Periodic(int[] knots, out string handle)
        {
            var database = new DxfDatabase("AC1032");
            var line = new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(101, 101, 0));
            database.ModelSpace.AppendEntity(line);
            string text = database.ToText().Replace("\r\n", "\n");
            int at = text.IndexOf("  0\nLINE\n", StringComparison.Ordinal);
            int owner = text.IndexOf("\n330\n", at, StringComparison.Ordinal) + 5;
            var record = new StringBuilder("  0\nSPLINE\n  5\nF00\n330\n");
            record.Append(text.Substring(owner, text.IndexOf('\n', owner) - owner));
            record.Append("\n100\nAcDbEntity\n  8\n0\n100\nAcDbSpline\n 70\n2051\n 71\n3\n 72\n7\n 73\n6\n 74\n0\n");

            foreach (int k in knots)
            {
                record.Append(" 40\n").Append(k).Append(".0\n");
            }

            foreach (GeoPoint3 p in Period)
            {
                record.Append(FormattableString.Invariant($" 10\n{p.X}\n 20\n{p.Y}\n 30\n0.0\n"));
            }

            text = text.Insert(at, record.ToString());
            int seed = text.IndexOf("$HANDSEED\n  5\n", StringComparison.Ordinal) + 15;
            text = text.Substring(0, seed) + "FFF" + text.Substring(text.IndexOf('\n', seed));
            handle = "F00";
            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "periodic.dxf");
            Assert.True(Spline(document, handle).IsPeriodic);
            return document;
        }

        private static readonly int[] Even = { 0, 1, 2, 3, 4, 5, 6 };
        private static readonly int[] Uneven = { 0, 1, 3, 4, 6, 7, 10 };

        private static DxfSpline Spline(CadDocument document, string handle) => (DxfSpline)document.FindEntity(handle);

        private static string Text(IEnumerable<GeoPoint3> points) =>
            string.Join(
                " ",
                points.Select(p =>
                    p.X.ToString("0.####", CultureInfo.InvariantCulture)
                    + ","
                    + p.Y.ToString("0.####", CultureInfo.InvariantCulture)
                )
            );

        private static string Knots(IEnumerable<double> knots) =>
            string.Join(" ", knots.Select(k => k.ToString("0.###", CultureInfo.InvariantCulture)));

        // One period's knots of a periodic spline, the clamped ones being those unwound.
        private static string PeriodKnots(DxfSpline spline)
        {
            Assert.True(CadGrips.TryPeriod(spline, out List<double> period, out _, out _));
            return Knots(period);
        }

        private static void Edit(CadDocument document, string handle, params object[] inputs)
        {
            string before = document.Database.ToText();
            var all = new List<object> { "SPLINEDIT", new[] { handle }, "E" };
            all.AddRange(inputs);
            CadCommandSession session = Session(document);
            Run(session, all.ToArray());
            Assert.DoesNotContain(session.History, line => line.Contains("*Error*"));
            string after = document.Database.ToText();
            AssertReopens(document);

            while (document.Undo()) { }

            Assert.Equal(before, document.Database.ToText());

            while (document.Redo()) { }

            Assert.Equal(after, document.Database.ToText());
        }

        [Theory]
        [InlineData(0, "3,2 10,0 15,8 10,16 0,16 -5,8")]
        [InlineData(1, "0,0 3,2 15,8 10,16 0,16 -5,8")]
        [InlineData(5, "0,0 10,0 15,8 10,16 0,16 3,2")]
        public void SplineditMoveOfAPeriodicSpline_MovesAPointOfThePeriod(int nexts, string expected)
        {
            CadDocument document = Periodic(Even, out string handle);
            var inputs = new List<object> { "M" };
            inputs.AddRange(Enumerable.Repeat((object)"N", nexts));
            inputs.AddRange(new object[] { P(3, 2), "X", "X", "X" });

            Edit(document, handle, inputs.ToArray());

            Assert.True(Spline(document, handle).IsPeriodic);
            Assert.Equal(expected, Text(Spline(document, handle).GetGripPoints()));
        }

        [Theory]
        [InlineData(0, "10,0 15,8 10,16 0,16 -5,8", "1 3 4 6 7 10")]
        [InlineData(2, "0,0 10,0 10,16 0,16 -5,8", "0 1 4 6 7 10")]
        [InlineData(5, "0,0 10,0 15,8 10,16 0,16", "0 1 3 4 6 10")]
        public void SplineditDeleteOfAPeriodicSpline_TakesTheKnotOfTheSameIndex(
            int vertex,
            string expected,
            string knots
        )
        {
            CadDocument document = Periodic(Uneven, out string handle);

            Edit(document, handle, "D", P(Period[vertex].X, Period[vertex].Y), Enter, "X", "X");

            Assert.True(Spline(document, handle).IsPeriodic);
            Assert.Equal(expected, Text(Spline(document, handle).GetGripPoints()));
            Assert.Equal(knots, PeriodKnots(Spline(document, handle)));
        }

        [Theory]
        [InlineData(14, 4, "0,0 10,0 14,4 15,8 10,16 0,16 -5,8", "0 1 2 3 3.582 4 5 6")]
        [InlineData(5, -1, "0,0 5,-1 10,0 15,8 10,16 0,16 -5,8", "0 1 2 2.5 3 4 5 6")]
        [InlineData(-4, 4, "-4,4 0,0 10,0 15,8 10,16 0,16 -5,8", "0 1 1.418 2 3 4 5 6")]
        [InlineData(-4, 11, "0,0 10,0 15,8 10,16 0,16 -4,11 -5,8", "0 0.676 1 2 3 4 5 6")]
        public void SplineditAddToAPeriodicSpline_PutsThePointPickedIn(
            double x,
            double y,
            string expected,
            string knots
        )
        {
            CadDocument document = Periodic(Even, out string handle);

            Edit(document, handle, "A", P(x, y), Enter, "X", "X");

            Assert.True(Spline(document, handle).IsPeriodic);
            Assert.Equal(expected, Text(Spline(document, handle).GetGripPoints()));
            Assert.Equal(knots, PeriodKnots(Spline(document, handle)));
        }

        [Fact]
        public void SplineditWeightOfAPeriodicSpline_KeepsItPeriodic()
        {
            CadDocument document = Periodic(Even, out string handle);

            Edit(document, handle, "W", "2", "X", "X", "X");

            DxfSpline spline = Spline(document, handle);
            Assert.True(spline.IsPeriodic);
            Assert.Equal(Six, Text(spline.GetGripPoints()));
            Assert.True(CadGrips.TryPeriod(spline, out _, out _, out List<double> weights));
            Assert.Equal("2 1 1 1 1 1", Knots(weights));
        }

        [Fact]
        public void RemoveVertexOfAPeriodicSpline_TakesTheKnotOfTheSameIndex()
        {
            CadDocument document = Periodic(Uneven, out string handle);

            Assert.True(CadGrips.RemoveVertex(document, handle, 1).Succeeded);

            Assert.Equal("0 3 4 6 7 10", PeriodKnots(Spline(document, handle)));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        public void DraggingAGripOfAPeriodicSplineByItsIndex_MovesThatPoint(int grip)
        {
            CadDocument document = Periodic(Even, out string handle);
            GeoPoint3 was = Period[grip];

            Assert.True(CadGrips.DragMany(document, handle, new[] { grip }, new GeoVector2(3, 2)).Succeeded);

            Assert.True(Spline(document, handle).IsPeriodic);
            Assert.Equal(
                Text(new[] { new GeoPoint3(was.X + 3, was.Y + 2, 0) }),
                Text(new[] { Spline(document, handle).GetGripPoints()[grip] })
            );
        }

        // AutoCAD 2021: a closed spline by control vertices with a corner at its seam, one end moved by its grip.
        private static CadDocument Cornered(out string handle)
        {
            CadDocument document = Blank();
            var points = new[]
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(10, 0, 0),
                new GeoPoint3(15, 8, 0),
                new GeoPoint3(10, 16, 0),
                new GeoPoint3(0, 16, 0),
                new GeoPoint3(-5, 8, 0),
                new GeoPoint3(-8, 2, 0),
                new GeoPoint3(0, 0, 0),
            };
            var spline = new DxfSpline(
                3,
                false,
                true,
                false,
                points,
                new[] { 0.0, 0, 0, 0, 1, 2, 3, 4, 5, 5, 5, 5 },
                null,
                0,
                0
            );
            document.Database.ModelSpace.AppendEntity(spline);
            handle = spline.Handle;
            return document;
        }

        [Theory]
        [InlineData(new[] { 0 }, false)]
        [InlineData(new[] { 7 }, false)]
        [InlineData(new[] { 0, 1 }, false)]
        [InlineData(new[] { 0, 7 }, true)]
        [InlineData(new[] { 1 }, true)]
        public void MovingOneEndOfACornerAtTheSeam_OpensTheSpline(int[] grips, bool closed)
        {
            CadDocument document = Cornered(out string handle);
            string before = document.Database.ToText();

            CadEditResult result =
                grips.Length == 1
                    ? CadGrips.Drag(document, handle, grips[0], P(3, 2))
                    : CadGrips.DragMany(document, handle, grips, new GeoVector2(3, 2));

            Assert.True(result.Succeeded);
            Assert.Equal(closed, Spline(document, handle).Closed);
            AssertReopens(document);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void StretchAndSplineditOfOneEndOfACornerAtTheSeam_OpenTheSpline()
        {
            CadDocument stretched = Cornered(out string handle);
            Run(Session(stretched), "STRETCH", "C", P(1, 1), P(-1, -1), Enter, P(0, 0), P(3, 2));
            // The window holds both ends, which stay together.
            Assert.True(Spline(stretched, handle).Closed);

            CadDocument edited = Cornered(out handle);
            Edit(edited, handle, "M", P(3, 2), "X", "X", "X");
            Assert.False(Spline(edited, handle).Closed);
        }

        // SPLINE Fit, Close of AutoCAD 2021: its first point twice among the fit points, closed and not periodic.
        private static CadDocument Fitted(out string handle)
        {
            CadDocument document = Blank();
            Run(Session(document), "SPLINE", P(0, 0), P(10, 0), P(15, 8), P(10, 16), P(0, 16), P(-5, 8), "C", Enter);
            handle = document.ModelSpace.Block.OfType<DxfSpline>().Single().Handle;
            Assert.True(Spline(document, handle).Closed);
            return document;
        }

        [Theory]
        // The window about (0, 0) holds both grips of the seam: it stays closed, seven fit points still.
        [InlineData(1, 1, -1, -1, true, "3,2 10,0 15,8 10,16 0,16 -5,8 3,2")]
        [InlineData(9, 1, 11, -1, true, "0,0 13,2 15,8 10,16 0,16 -5,8 0,0")]
        public void StretchOfAClosedFitSpline_MovesItsFitPoints(
            double x1,
            double y1,
            double x2,
            double y2,
            bool closed,
            string fit
        )
        {
            CadDocument document = Fitted(out string handle);

            Run(Session(document), "STRETCH", "C", P(x1, y1), P(x2, y2), Enter, P(0, 0), P(3, 2));

            DxfSpline spline = Spline(document, handle);
            Assert.False(spline.IsPeriodic);
            Assert.Equal(closed, spline.Closed);
            Assert.Equal(fit, Text(spline.FitPoints));
            AssertReopens(document);
        }

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static DxfArc Arc(double x, double r, double a, double b) =>
            new DxfArc(new GeoPoint3(x, 0, 0), r, a, b);

        private static CadCommandSession Join(params DxfEntity[] entities)
        {
            CadDocument document = Blank();

            foreach (DxfEntity entity in entities)
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            string before = document.Database.ToText();
            CadCommandSession session = Session(document);
            Run(session, "JOIN", entities.Select(e => e.Handle).ToArray(), Enter);
            Assert.DoesNotContain(session.History, line => line.Contains("*Error*"));
            string after = document.Database.ToText();
            AssertReopens(document);

            if (after != before)
            {
                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());
                Assert.True(document.Redo());
                Assert.Equal(after, document.Database.ToText());
            }

            return session;
        }

        private static DxfLine G1 => Line(0, 0, 10, 0);
        private static DxfLine G2 => Line(20, 0, 30, 0);

        [Fact]
        public void JoinOfGappedLinesWithAnyOtherObject_JoinsNothing()
        {
            DxfEntity[] others =
            {
                Line(50, 9, 60, 19),
                Line(0, 20, 10, 20),
                new DxfCircle(new GeoPoint3(55, 9, 0), GeoVector3.ZAxis, 5),
                new DxfDBPoint(new GeoPoint3(70, 9, 0)),
                Arc(55, 5, 0, 1),
            };

            foreach (DxfEntity other in others)
            {
                CadCommandSession session = Join(G1, G2, other);

                Assert.Contains("0 objects joined, 3 objects discarded from the operation", session.History);
            }
        }

        [Fact]
        public void JoinOfTwoPairsOfGappedLines_JoinsNothing()
        {
            CadCommandSession session = Join(G1, G2, Line(0, 20, 10, 20), Line(20, 20, 30, 20));

            Assert.Contains("0 objects joined, 4 objects discarded from the operation", session.History);
        }

        [Fact]
        public void JoinOfTouchingLinesWithAnUnrelatedOne_MakesAPolyline()
        {
            CadCommandSession session = Join(G1, Line(10, 0, 20, 0), Line(50, 9, 60, 19));

            Assert.Contains(
                "2 objects converted to 1 polyline, 1 object discarded from the operation",
                session.History
            );
        }

        [Fact]
        public void JoinOfGappedArcsWithALine_JoinsNothing()
        {
            CadCommandSession session = Join(Arc(0, 5, 0, 1), Arc(0, 5, 2, 3), Line(50, 9, 60, 19));

            Assert.Contains("0 objects joined, 3 objects discarded from the operation", session.History);
        }

        [Fact]
        public void JoinOfGappedCollinearLinesAlone_FillsTheGaps()
        {
            CadCommandSession session = Join(G1, G2, Line(40, 0, 50, 0));

            Assert.Contains("3 lines joined into 1 line", session.History);
        }

        [Theory]
        [InlineData(1, 1E-12, "1 arc joined to source", 0.0, 3.0)]
        [InlineData(2, 1E-11, "1 arc joined to source", 0.0, 3.0)]
        public void JoinToAnArcOfNoRadius_TakesAnotherOfNoRadiusAboutItsCentre(
            int unused,
            double radius,
            string said,
            double start,
            double end
        )
        {
            Assert.True(unused > 0);
            CadDocument document = Blank();
            DxfArc source = Arc(10, 1E-12, 0, 1);
            DxfArc other = Arc(10, radius, 2, 3);
            document.Database.ModelSpace.AppendEntity(source);
            document.Database.ModelSpace.AppendEntity(other);
            string before = document.Database.ToText();
            CadCommandSession session = Session(document);

            Run(session, "JOIN", new[] { source.Handle }, Enter, new[] { other.Handle }, Enter);

            Assert.DoesNotContain(session.History, line => line.Contains("*Error*"));
            Assert.True(session.History.Contains(said), string.Join(" | ", session.History));
            var left = Assert.Single(document.ModelSpace.Block.OfType<DxfArc>(), a => !a.IsErased);
            Assert.Equal(start, left.StartAngle, 9);
            Assert.Equal(end, left.EndAngle, 9);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void JoinToAnArcOfNoRadius_LeavesAnArcThatHasOne()
        {
            CadDocument document = Blank();
            DxfArc source = Arc(10, 1E-12, 0, 1);
            DxfArc other = Arc(10, 5, 2, 3);
            document.Database.ModelSpace.AppendEntity(source);
            document.Database.ModelSpace.AppendEntity(other);
            string before = document.Database.ToText();
            CadCommandSession session = Session(document);

            Run(session, "JOIN", new[] { source.Handle }, Enter, new[] { other.Handle }, Enter);

            Assert.DoesNotContain(session.History, line => line.Contains("*Error*"));
            Assert.Equal(before, document.Database.ToText());
        }
    }
}
