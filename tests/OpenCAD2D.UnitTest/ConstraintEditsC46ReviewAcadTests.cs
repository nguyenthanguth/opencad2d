using System;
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
    /// What the review of the constraints through TRIM, EXTEND, BREAK, FILLET, CHAMFER and SCALE measured in AutoCAD 2021
    /// (accoreconsole, 2026-12-28): an equal length goes with a line that is cut, the segments of a polyline keep their
    /// constraints and dimensions through every cut, and a SCALE keeps a length, a horizontal and a vertical distance.
    /// </summary>
    public sealed class ConstraintEditsC46ReviewAcadTests : IDisposable
    {
        private readonly ScratchFolders _folders = new ScratchFolders();

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            _folders.Dispose();
        }

        private static (CadDocument, CadCommandSession) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return (document, session);
        }

        private static T Add<T>(CadDocument document, T entity)
            where T : DxfEntity
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity;
        }

        private static DxfLine Line(CadDocument document, double x0, double y0, double x1, double y1) =>
            Add(document, new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y1, 0)));

        private static DxfPolyline Polyline(CadDocument document, params double[] xy)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < xy.Length / 2; i++)
            {
                polyline.AddVertexAt(i, P(xy[2 * i], xy[2 * i + 1]), 0, 0, 0);
            }

            return Add(document, polyline);
        }

        private static CadConstraintSet Constraints(CadDocument document) =>
            CadConstraints.Open(document, document.ModelSpace).Set;

        private static void Runs(DxfLine line, double x0, double y0, double x1, double y1)
        {
            Near(P(x0, y0), P(line.StartPoint.X, line.StartPoint.Y), 1E-3);
            Near(P(x1, y1), P(line.EndPoint.X, line.EndPoint.Y), 1E-3);
        }

        private static void Through(DxfPolyline polyline, params double[] xy)
        {
            Assert.Equal(xy.Length / 2, polyline.NumberOfVertices);

            for (int i = 0; i < xy.Length / 2; i++)
            {
                Near(P(xy[2 * i], xy[2 * i + 1]), polyline.GetPoint2dAt(i), 1E-3);
            }
        }

        // Each constraint as its kind and the segments it is on, in the order of the pieces.
        private static string[] Told(CadDocument document)
        {
            CadConstraintSet set = Constraints(document);
            Assert.Null(set.Refusal);
            string[] handles = document
                .ModelSpace.Block.Where(e => !e.IsErased && !(e is DxfDimension))
                .Select(e => e.Handle)
                .ToArray();
            string Ref(CadRef r) => Array.IndexOf(handles, r.Handle) + "." + r.Segment + "." + r.Part;

            return set
                .Geometric.Select(g => g.Kind + " " + string.Join(" ", g.Refs.Select(Ref)))
                .Concat(set.Dimensional.Select(d => d.Kind + " " + string.Join(" ", d.Refs.Select(Ref))))
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToArray();
        }

        [Theory]
        [InlineData("TRIM")]
        [InlineData("BREAKATPOINT")]
        [InlineData("EXTEND")]
        [InlineData("FILLET")]
        public void ACutLine_LosesItsEqualLength_AndTheOtherLineStays(string command)
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine cut = Line(document, 0, 0, 100, 0);
            DxfLine other = Line(document, 0, 40, 100, 40);

            if (command == "TRIM")
            {
                Line(document, 60, -30, 60, 30);
            }
            else if (command == "EXTEND")
            {
                Line(document, 160, -30, 160, 30);
            }
            else if (command == "FILLET")
            {
                Line(document, 100, 0, 100, 30);
            }

            Run(session, "GCEQUAL", P(50, 40), P(50, 0));

            switch (command)
            {
                case "TRIM":
                case "EXTEND":
                    Run(session, command, P(90, 0), Enter);
                    break;
                case "BREAKATPOINT":
                    Run(session, command, P(40, 0), P(40, 0));
                    break;
                default:
                    Run(session, command, "Radius", "10", P(50, 0), P(100, 20));
                    break;
            }

            Runs(other, 0, 40, 100, 40);
            Assert.Empty(Constraints(document).Geometric);
            Assert.Contains("1 constraint(s) removed", session.History);

            Assert.True(document.Undo());
            Assert.Single(Constraints(document).Geometric);
            Runs(document.ModelSpace.Block.OfType<DxfLine>().First(), 0, 0, 100, 0);
            Assert.True(document.Redo());
            Assert.Empty(Constraints(document).Geometric);
        }

        // (0, 0) (100, 0) (100, 50) (160, 50): level, upright, level, with the first and the last length. The last length
        // names (100, 50) on the upright segment, which GCVERTICAL is on already, as AutoCAD 2021 (accoreconsole, 2026-12-28).
        private static (CadDocument, CadCommandSession, DxfPolyline) Steps(double? edge = null)
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, 0, 0, 100, 0, 100, 50, 160, 50);

            // The edge EXTEND runs to is drawn before any command reads the drawing.
            if (edge is double x)
            {
                Line(document, x, -30, x, 30);
            }

            Run(session, "GCHORIZONTAL", P(30, 0));
            Run(session, "GCVERTICAL", P(100, 25));
            Run(session, "GCHORIZONTAL", P(130, 50));
            Run(session, "DCALIGNED", "Object", P(30, 0), P(30, -20), Enter);
            Run(session, "DCALIGNED", "Object", P(130, 50), P(130, 70), Enter);
            return (document, session, polyline);
        }

        [Theory]
        [InlineData("FILLET")]
        [InlineData("CHAMFER")]
        public void ACornerOfAPolyline_KeepsTheConstraintsOfItsSegments(string command)
        {
            (CadDocument document, CadCommandSession session, _) = Steps();

            if (command == "FILLET")
            {
                Run(session, command, "Radius", "10", P(80, 0), P(100, 20));
            }
            else
            {
                Run(session, command, "Distance", "10", "10", P(80, 0), P(100, 20));
            }

            Assert.Equal(
                new[]
                {
                    "Aligned 0.2.End 0.3.End",
                    "Horizontal 0.0.Whole",
                    "Horizontal 0.3.Whole",
                    "Vertical 0.2.Whole",
                },
                Told(document)
            );
            Assert.Contains("1 constraint(s) removed", session.History);

            Assert.True(document.Undo());
            Assert.Equal(5, Told(document).Length);
            Assert.True(document.Redo());
            Assert.Equal(4, Told(document).Length);
        }

        [Fact]
        public void APolylineFilletedWhole_KeepsTheConstraintsOfItsSegments()
        {
            (CadDocument document, CadCommandSession session, _) = Steps();

            Run(session, "FILLET", "Radius", "10", "Polyline", P(80, 0));

            Assert.Equal(
                new[] { "Horizontal 0.0.Whole", "Horizontal 0.4.Whole", "Vertical 0.2.Whole" },
                Told(document)
            );
            Assert.Contains("2 constraint(s) removed", session.History);
        }

        [Fact]
        public void AnExtendedEndOfAPolyline_TakesOnlyTheDimensionThere()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline) = Steps(-40);

            Run(session, "EXTEND", P(10, 0), Enter);

            Through(polyline, -40, 0, 100, 0, 100, 50, 160, 50);
            Assert.Equal(
                new[]
                {
                    "Aligned 0.1.End 0.2.End",
                    "Horizontal 0.0.Whole",
                    "Horizontal 0.2.Whole",
                    "Vertical 0.1.Whole",
                },
                Told(document)
            );
        }

        [Fact]
        public void ABrokenPolyline_TakesADimensionToTheNewPiece()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Polyline(document, 0, 0, 100, 0, 100, 50, 160, 50);
            // Between the two ends, which come to lie on two pieces.
            Run(session, "DCALIGNED", P(0, 0), P(160, 50), P(60, 60), Enter);
            Run(session, "DCALIGNED", "Object", P(130, 50), P(130, 70), Enter);

            Run(session, "BREAKATPOINT", P(40, 0), P(40, 0));

            Assert.Equal(new[] { "Aligned 0.0.Start 1.2.End", "Aligned 1.2.Start 1.2.End" }, Told(document));
            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfDimension>().Count(d => !d.IsErased));
        }

        [Fact]
        public void ABrokenPolyline_TakesTheRadiusOfAnArcSegmentToTheNewPiece()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, 0, 0, 100, 0, 110, 10, 110, 40);
            polyline.SetBulgeAt(1, Math.Tan(Math.PI / 8));
            Run(session, "GCHORIZONTAL", P(30, 0));
            Run(session, "DCRADIUS", P(107.07107, 2.92893), P(130, 0), Enter);

            Run(session, "BREAKATPOINT", P(40, 0), P(40, 0));

            Assert.Equal(new[] { "Horizontal 0.0.Whole", "Radius 1.1.Whole" }, Told(document));
        }

        [Fact]
        public void ATrimmedSegmentOfAPolyline_LosesItsEqualLength()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Polyline(document, 0, 0, 100, 0, 100, 50);
            DxfLine other = Line(document, 0, 90, 100, 90);
            Line(document, 60, -30, 60, 30);
            Run(session, "GCEQUAL", P(30, 0), P(50, 90));

            Run(session, "TRIM", P(30, 0), Enter);

            Runs(other, 0, 90, 100, 90);
            Assert.Empty(Constraints(document).Geometric);
        }

        // The direction of the construction line in the text of a DXF, as the pair of its two numbers.
        private static string Arm(string x, string y) => " 10\n40\n 20\n0\n 30\n0\n 10\n" + x + "\n 20\n" + y + "\n";

        // Releases to 5.1.0 drew the line of an angle of three points to the point along the vertex's own segment; AutoCAD
        // 2021 asks for the other one.
        [Theory]
        [InlineData("save", false)]
        [InlineData("save", true)]
        [InlineData("copy", false)]
        [InlineData("wblock", false)]
        public void AnAngleWithoutItsArm_IsRepairedAsTheDrawingIsWritten(string how, bool inBlock)
        {
            string folder = _folders.Make("c46-arm-");
            (CadDocument document, CadCommandSession session) = Start();

            if (inBlock)
            {
                Run(session, "BEDIT", "B1", "PLINE", P(0, 0), P(40, 0), P(60, 30), Enter);
            }
            else
            {
                Polyline(document, 0, 0, 40, 0, 60, 30);
            }

            Run(session, "DCANGULAR", "3Point", P(40, 0), P(0, 0), P(60, 30), P(30.6, 17.7), Enter);

            if (inBlock)
            {
                Run(session, "BSAVE", "BCLOSE", "-INSERT", "B1", P(0, 0), "1", "1", "0");
            }

            string made = Path.Combine(folder, "made.dxf");
            document.SaveAs(made);
            string text = File.ReadAllText(made).Replace("\r\n", "\n");
            Assert.Contains(Arm("20", "30"), text);
            File.WriteAllText(made, text.Replace(Arm("20", "30"), Arm("-40", "0")));

            CadDocument old = CadDocument.From(CadDrawingFile.Open(made), "made.dxf");
            string written = Path.Combine(folder, "written.dxf");

            if (how == "save")
            {
                old.SaveAs(written);
            }
            else if (how == "copy")
            {
                old.SaveCopy(written, null);
            }
            else
            {
                CadCommandSession other = Session(old);
                Run(other, "-WBLOCK", written, "*");
            }

            string repaired = File.ReadAllText(written).Replace("\r\n", "\n");
            Assert.Contains(Arm("20", "30"), repaired);
            Assert.DoesNotContain(Arm("-40", "0"), repaired);
        }

        // AutoCAD keeps the start of a line or segment, or what GCFIX holds, and moves the other end.
        [Theory]
        [InlineData("DCHORIZONTAL", false, "2", 20, 20, 50, 60)]
        [InlineData("DCVERTICAL", false, "2", 20, 20, 80, 40)]
        [InlineData("DCHORIZONTAL", true, "2", 20, 20, 50, 60)]
        [InlineData("DCHORIZONTAL", false, "0.5", 5, 5, 35, 15)]
        public void Scale_KeepsAHorizontalOrVerticalDistance(
            string command,
            bool endFirst,
            string by,
            double x0,
            double y0,
            double x1,
            double y1
        )
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine line = Line(document, 10, 10, 40, 30);

            if (endFirst)
            {
                Run(session, command, P(40, 30), P(10, 10), P(25, 0), Enter);
            }
            else
            {
                Run(session, command, "Object", P(25, 20), P(25, 0), Enter);
            }

            Run(session, "SCALE", new[] { line.Handle }, Enter, P(0, 0), by);

            Runs(line, x0, y0, x1, y1);
            Assert.True(document.Undo());
            Runs(document.ModelSpace.Block.OfType<DxfLine>().Single(), 10, 10, 40, 30);
            Assert.True(document.Redo());
            Runs(document.ModelSpace.Block.OfType<DxfLine>().Single(), x0, y0, x1, y1);
        }

        [Fact]
        public void Scale_KeepsBothDistancesOfALine()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine line = Line(document, 10, 10, 40, 30);
            Run(session, "DCHORIZONTAL", "Object", P(25, 20), P(25, 0), Enter);
            Run(session, "DCVERTICAL", "Object", P(25, 20), P(0, 20), Enter);

            Run(session, "SCALE", new[] { line.Handle }, Enter, P(0, 0), "2");

            Runs(line, 20, 20, 50, 40);
        }

        [Theory]
        // The end fixed: the start moves along the direction from where the scale put it.
        [InlineData(39, 29.3, 7.751, 13.8755, 40, 30)]
        [InlineData(11, 10.7, 10, 10, 39.3396, 30.9568)]
        public void Scale_HoldsTheFixedEndOfADimensionedLine(
            double atX,
            double atY,
            double x0,
            double y0,
            double x1,
            double y1
        )
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine line = Line(document, 10, 10, 40, 30);
            Run(session, "GCFIX", P(atX, atY));
            Run(session, "DCALIGNED", "Object", P(25, 20), P(20, 30), Enter);

            Run(session, "SCALE", new[] { line.Handle }, Enter, P(0, 0), "2");

            Runs(line, x0, y0, x1, y1);
        }

        // The last dimension made is met first, from its segment's start; the next starts from the vertex that is placed.
        [Theory]
        [InlineData(false, 50, 20, 80, 20, 80, 40)]
        [InlineData(true, 20, 20, 50, 20, 50, 40)]
        public void Scale_KeepsTheLengthsOfTwoSegments(
            bool uprightFirst,
            double x0,
            double y0,
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, 10, 10, 40, 10, 40, 30);
            GeoPoint2[] picks = { P(25, 10), P(40, 20) };

            foreach (GeoPoint2 pick in uprightFirst ? Enumerable.Reverse(picks) : picks)
            {
                Run(session, "DCALIGNED", "Object", pick, P(pick.X + 20, pick.Y - 10), Enter);
            }

            Run(session, "SCALE", new[] { polyline.Handle }, Enter, P(0, 0), "2");

            Through(polyline, x0, y0, x1, y1, x2, y2);
        }

        // Between two objects the point picked first moves and the other object stays as scaled.
        [Theory]
        [InlineData(40, 30, 70, 50, 20, 20, 110, 80, 140, 100)]
        [InlineData(70, 50, 40, 30, 20, 20, 80, 60, 110, 80)]
        public void Scale_OfTwoObjectsWithADistanceBetweenThem_MovesThePointPickedFirst(
            double firstX,
            double firstY,
            double secondX,
            double secondY,
            double x0,
            double y0,
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine one = Line(document, 10, 10, 40, 30);
            DxfLine two = Line(document, 70, 50, 90, 90);
            Run(session, "DCALIGNED", P(firstX, firstY), P(secondX, secondY), P(50, 60), Enter);

            Run(session, "SCALE", new[] { one.Handle, two.Handle }, Enter, P(0, 0), "2");

            Runs(one, x0, y0, x1, y1);
            Runs(two, x2, y2, 180, 180);
        }
    }
}
