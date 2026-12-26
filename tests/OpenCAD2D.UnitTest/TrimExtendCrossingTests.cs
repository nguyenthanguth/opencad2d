using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The crossing box and the fence of TRIM and EXTEND as AutoCAD 2021 takes them (measured in accoreconsole): the box is a
    /// closed fence, each side that crosses an object picking it there, an object wholly inside it is not taken, and an EXTEND
    /// runs each end of an object on once.
    /// </summary>
    public class TrimExtendCrossingTests
    {
        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static CadDocument With(params DxfEntity[] entities)
        {
            CadDocument document = Blank();

            foreach (DxfEntity entity in entities)
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            return document;
        }

        // Each row is what AutoCAD 2021 leaves of a line cut at x = 30 and x = 60: the sides are taken clockwise from the first
        // corner, so from a lower corner the span to the left goes first, and from an upper one the middle span, after which
        // the piece that ends at the edge has nothing to trim.
        [Theory]
        [InlineData(10, -3, 40, 3, false)]
        [InlineData(40, -3, 10, 3, false)]
        [InlineData(10, 3, 40, -3, true)]
        [InlineData(40, 3, 10, -3, true)]
        public void A_box_takes_the_crossings_of_its_sides_in_turn(
            double x1,
            double y1,
            double x2,
            double y2,
            bool stays
        )
        {
            DxfLine line = Line(0, 0, 100, 0);
            DxfLine first = Line(30, -25, 30, 25);
            DxfLine second = Line(60, -25, 60, 25);
            CadDocument document = With(line, first, second);

            // Standard mode with the two edges picked, so that the box trims the line alone.
            var edges = new[] { first.Handle, second.Handle };
            Run(Session(document), "TRIM", "MO", "S", "T", edges, Enter, "C", P(x1, y1), P(x2, y2), Enter);

            var spans = new System.Collections.Generic.List<double>();

            foreach (DxfEntity entity in document.Database.ModelSpace)
            {
                if (entity is DxfLine piece && piece.StartPoint.Y == piece.EndPoint.Y)
                {
                    spans.Add(piece.StartPoint.X);
                }
            }

            spans.Sort();
            Assert.Equal(stays ? new[] { 0.0, 60.0 } : new[] { 60.0 }, spans);
        }

        [Fact]
        public void An_object_wholly_inside_a_box_is_not_taken()
        {
            DxfLine line = Line(0, 0, 100, 0);
            CadDocument document = With(line, Line(30, -25, 30, 25), Line(60, -25, 60, 25));

            Run(Session(document), "TRIM", "C", P(-5, -2), P(105, 2), Enter);

            Near(new GeoPoint3(0, 0, 0), line.StartPoint, 1E-6);
            Near(new GeoPoint3(100, 0, 0), line.EndPoint, 1E-6);
        }

        [Theory]
        [InlineData("box", 90.0, 95.0, 0.0, 110.0)]
        [InlineData("box", 40.0, 60.0, -10.0, 110.0)]
        [InlineData("fence", 90.0, 95.0, 0.0, 110.0)]
        public void An_EXTEND_runs_each_end_on_once(string mode, double x1, double x2, double start, double end)
        {
            DxfLine line = Line(0, 0, 100, 0);
            CadDocument document = With(
                line,
                Line(110, -25, 110, 25),
                Line(120, -25, 120, 25),
                Line(-10, -25, -10, 25),
                Line(-20, -25, -20, 25)
            );

            if (mode == "box")
            {
                Run(Session(document), "EXTEND", "C", P(x1, -3), P(x2, 3), Enter);
            }
            else
            {
                Run(Session(document), "EXTEND", "F", P(x1, 3), P(x1, -3), P(x2, -3), P(x2, 3), Enter, Enter);
            }

            Near(new GeoPoint3(start, 0, 0), line.StartPoint, 1E-6);
            Near(new GeoPoint3(end, 0, 0), line.EndPoint, 1E-6);
        }

        [Theory]
        [InlineData("TRIM")]
        [InlineData("EXTEND")]
        public void A_box_over_many_cuts_is_undone_and_done_again(string command)
        {
            DxfLine line = Line(0, 0, 50, 0);
            DxfLine first = Line(30, -25, 30, 25);
            DxfLine second = Line(60, -25, 60, 25);
            CadDocument document = With(line, first, second);
            CadCommandSession session = Session(document);
            var edges = new[] { first.Handle, second.Handle };
            double[] Ends() =>
                All<DxfLine>(document.ModelSpace)
                    .Where(l => l.StartPoint.Y == l.EndPoint.Y)
                    .SelectMany(l => new[] { l.StartPoint.X, l.EndPoint.X })
                    .OrderBy(x => x)
                    .ToArray();
            double[] before = Ends();
            double x = command == "TRIM" ? 10 : 40;

            Run(
                session,
                command,
                "MO",
                "S",
                command == "TRIM" ? "T" : "B",
                edges,
                Enter,
                "C",
                P(x, -3),
                P(x + 8, 3),
                Enter
            );
            double[] after = Ends();
            Assert.NotEqual(before, after);

            Run(session, "U");
            Assert.Equal(before, Ends());
            Run(session, "REDO");
            Assert.Equal(after, Ends());
        }

        // AutoCAD 2021: a box over a block's line, two of its sides crossing it, says once that TRIM cannot cut it, and
        // EXTEND says so at each crossing.
        [Theory]
        [InlineData("TRIM", "Cannot TRIM this object.", 1)]
        [InlineData("EXTEND", "Cannot EXTEND this object.", 2)]
        public void A_block_the_box_crosses_twice_is_answered_as_AutoCad_does(string command, string words, int times)
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "B" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(Line(0, 0, 100, 0));
            document.Database.ModelSpace.AppendEntity(new DxfBlockReference(GeoPoint3.Origin, block));
            CadCommandSession session = Session(document);

            Run(session, command, "C", P(10, -10), P(30, 30), Enter);

            Assert.Equal(times, session.History.Count(l => l == words));
        }
    }
}
