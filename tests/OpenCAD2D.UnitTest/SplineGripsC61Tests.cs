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
    /// The grips of a closed spline by control vertices. SPLINE's closed one has a grip on each of its 8 control points and
    /// keeps its seam smooth under grips, STRETCH and SPLINEDIT, as AutoCAD 2021's console did (GetGripPoints,
    /// MoveGripPointsAt and SPLINEDIT on its own spline: the numbers here are its). A periodic one, whose curvature passes
    /// the seam too, has the grips of one period.
    /// </summary>
    public sealed class SplineGripsC61Tests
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

        private const string Made = "-2.5,4 0,0 10,0 15,8 10,16 0,16 -5,8 -2.5,4";

        // As AutoCAD 2021 writes SPLINE Method CV, the six points of Period, Close.
        private static DxfSpline Closed(CadDocument document)
        {
            var points = new List<GeoPoint3> { new GeoPoint3(-2.5, 4, 0) };
            points.AddRange(Period);
            points.Add(new GeoPoint3(-2.5, 4, 0));
            var spline = new DxfSpline(
                3,
                false,
                true,
                true,
                points,
                new[] { 0.0, 0, 0, 0, 1, 2, 3, 4, 5, 5, 5, 5 },
                null,
                0,
                0
            );
            document.Database.ModelSpace.AppendEntity(spline);
            return spline;
        }

        // A drawing read with the periodic cubic of the six points and the knots 0 to 6 as AutoCAD 2021 writes one to a DXF,
        // one period: flags 2048 (periodic), 2 and 1 (closed).
        private static CadDocument PeriodicDrawing(out string handle)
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

            for (int k = 0; k <= 6; k++)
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
            return CadDocument.From(DxfDatabase.Parse(text), "periodic.dxf");
        }

        private static CadDocument Drawing(bool periodic, out string handle)
        {
            if (periodic)
            {
                CadDocument read = PeriodicDrawing(out handle);
                Assert.True(Spline(read, handle).IsPeriodic);
                return read;
            }

            CadDocument document = Blank();
            handle = Closed(document).Handle;
            return document;
        }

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

        private static List<GeoPoint3> Grips(CadDocument document, string handle) =>
            CadGrips
                .Of(document.FindEntity(handle))
                .Where(g => g.Kind == CadGripKind.Vertex)
                .Select(g => new GeoPoint3(g.Point.X, g.Point.Y, 0))
                .ToList();

        private static void Seamed(DxfSpline spline)
        {
            Assert.True(spline.Closed);
            double start = spline.StartParam;
            double end = spline.EndParam;
            Near(spline.GetPointAtParameter(start), spline.GetPointAtParameter(end), 1E-9);
            GeoVector3 first = spline.GetFirstDerivative(start);
            GeoVector3 last = spline.GetFirstDerivative(end);
            Assert.True(first.Subtract(last).Length < 1E-9, "the seam has a kink: " + first + " and " + last);
        }

        [Fact]
        public void TheGripsAreAllPointsOfAClosedSpline_AndOnePeriodOfAPeriodicOne()
        {
            CadDocument closed = Drawing(false, out string one);
            CadDocument periodic = Drawing(true, out string other);

            Assert.Equal(Made, Text(Grips(closed, one)));
            Assert.Equal(Text(Period), Text(Grips(periodic, other)));
        }

        [Theory]
        [InlineData(0, "0.5,6 3,2 10,0 15,8 10,16 0,16 -2,10 0.5,6")]
        [InlineData(1, "-1,5 3,2 10,0 15,8 10,16 0,16 -5,8 -1,5")]
        [InlineData(2, "-2.5,4 0,0 13,2 15,8 10,16 0,16 -5,8 -2.5,4")]
        [InlineData(6, "-1,5 0,0 10,0 15,8 10,16 0,16 -2,10 -1,5")]
        [InlineData(7, "0.5,6 3,2 10,0 15,8 10,16 0,16 -2,10 0.5,6")]
        public void DraggingAGripOfAClosedSpline_MovesWhatAutoCadMoves(int grip, string expected)
        {
            CadDocument document = Drawing(false, out string handle);
            string before = document.Database.ToText();
            GeoPoint3 was = Grips(document, handle)[grip];

            Assert.True(CadGrips.Drag(document, handle, grip, P(was.X + 3, was.Y + 2)).Succeeded);

            Assert.Equal(expected, Text(Spline(document, handle).ControlPoints));
            Seamed(Spline(document, handle));
            string after = document.Database.ToText();
            AssertReopens(document);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
            Assert.True(document.Redo());
            Assert.Equal(after, document.Database.ToText());
        }

        [Theory]
        [InlineData(new[] { 0, 1 }, "0.5,6 3,2 10,0 15,8 10,16 0,16 -2,10 0.5,6")]
        [InlineData(new[] { 1, 6 }, "0.5,6 3,2 10,0 15,8 10,16 0,16 -2,10 0.5,6")]
        [InlineData(new[] { 0, 3 }, "0.5,6 3,2 10,0 18,10 10,16 0,16 -2,10 0.5,6")]
        [InlineData(new[] { 1, 2 }, "-1,5 3,2 13,2 15,8 10,16 0,16 -5,8 -1,5")]
        [InlineData(new[] { 6, 7 }, "0.5,6 1.5,1 10,0 15,8 10,16 0,16 -0.5,11 0.5,6")]
        public void DraggingGripsOfAClosedSplineAtOnce_MovesWhatAutoCadMoves(int[] grips, string expected)
        {
            CadDocument document = Drawing(false, out string handle);

            Assert.True(CadGrips.DragMany(document, handle, grips, new GeoVector2(3, 2)).Succeeded);

            Assert.Equal(expected, Text(Spline(document, handle).ControlPoints));
        }

        [Fact]
        public void StretchOfAWindowAboutTheSeamAndItsNeighbour_MovesThemOnce()
        {
            CadDocument document = Drawing(false, out string handle);

            // The window holds (-2.5, 4), both ends of the seam, and (0, 0).
            Run(Session(document), "STRETCH", "C", P(1, 5), P(-3, -2), Enter, P(0, 0), P(3, 2));

            Assert.Equal("0.5,6 3,2 10,0 15,8 10,16 0,16 -2,10 0.5,6", Text(Spline(document, handle).ControlPoints));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        [InlineData(5)]
        public void DraggingAGripOfAPeriodicSpline_KeepsItPeriodic(int grip)
        {
            CadDocument document = Drawing(true, out string handle);

            Assert.True(CadGrips.Drag(document, handle, grip, P(-20, -20)).Succeeded);

            Assert.True(Spline(document, handle).IsPeriodic);
            Seamed(Spline(document, handle));
            GeoPoint3[] expected = (GeoPoint3[])Period.Clone();
            expected[grip] = new GeoPoint3(-20, -20, 0);
            Assert.Equal(Text(expected), Text(Grips(document, handle)));
        }

        [Fact]
        public void StretchOfAWindowAboutTwoPointsOfAPeriod_MovesThem_AndKeepsTheSeam()
        {
            CadDocument document = Drawing(true, out string handle);

            // The window holds (0, 0) and (-5, 8), one at each side of the seam.
            Run(Session(document), "STRETCH", "C", P(2, 10), P(-8, -2), Enter, P(0, 0), P(-30, 0));

            Seamed(Spline(document, handle));
            Assert.Equal("-30,0 10,0 15,8 10,16 0,16 -35,8", Text(Grips(document, handle)));
        }

        [Theory]
        // Move vertex, the first: the seam and both its neighbours go by the same step.
        [InlineData(0, -3, -3, "-3,-3 -0.5,-7 10,0 15,8 10,16 0,16 -5.5,1 -3,-3")]
        // Next once: a neighbour of the seam, which stays in the middle of its two neighbours.
        [InlineData(1, 33, 33, "14,20.5 33,33 10,0 15,8 10,16 0,16 -5,8 14,20.5")]
        [InlineData(5, 33, 33, "-2.5,4 0,0 10,0 15,8 10,16 33,33 -5,8 -2.5,4")]
        [InlineData(6, 33, 33, "16.5,16.5 0,0 10,0 15,8 10,16 0,16 33,33 16.5,16.5")]
        public void SplineditMoveVertex_HoldsTheSeamAsAutoCad(int nexts, double x, double y, string expected)
        {
            CadDocument document = Drawing(false, out string handle);
            var inputs = new List<object> { "SPLINEDIT", new[] { handle }, "E", "M" };

            for (int i = 0; i < nexts; i++)
            {
                inputs.Add("N");
            }

            inputs.AddRange(new object[] { P(x, y), "X", "X", "X" });
            Run(Session(document), inputs.ToArray());

            DxfSpline spline = Spline(document, handle);
            Assert.Equal(expected, Text(spline.ControlPoints));
            Seamed(spline);
        }

        [Fact]
        public void RemovingAndAddingAVertexOfAPeriodicSpline_KeepsItPeriodic()
        {
            CadDocument document = Drawing(true, out string handle);

            Assert.True(CadGrips.RemoveVertex(document, handle, 0).Succeeded);
            Assert.True(Spline(document, handle).IsPeriodic);
            Seamed(Spline(document, handle));
            Assert.Equal(Text(Period.Skip(1)), Text(Grips(document, handle)));

            Assert.True(CadGrips.AddVertex(document, handle, 4, P(0, -6)).Succeeded);
            Assert.True(Spline(document, handle).IsPeriodic);
            Seamed(Spline(document, handle));
            Assert.Equal(Text(Period.Skip(1)) + " 0,-6", Text(Grips(document, handle)));
            AssertReopens(document);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        [InlineData(5)]
        public void RefiningAVertexOfAPeriodicSpline_KeepsItsShapeAndItsSeam(int grip)
        {
            CadDocument document = Drawing(true, out string handle);
            DxfSpline was = (DxfSpline)Spline(document, handle).Clone();

            Assert.True(CadGrips.RefineSplineVertex(document, handle, grip).Succeeded);

            DxfSpline spline = Spline(document, handle);
            Seamed(spline);
            Assert.Equal(7, Grips(document, handle).Count);

            for (int i = 0; i <= 60; i++)
            {
                double t = 6.0 * i / 60;
                Near(was.GetPointAtParameter(t), spline.GetPointAtParameter(t), 1E-9);
            }
        }
    }
}
