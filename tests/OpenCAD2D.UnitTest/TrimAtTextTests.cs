using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A TEXT and an MTEXT cut TRIM and EXTEND by the frame round their words, as AutoCAD 2021 (accoreconsole, 2026-12-27):
    /// of a TEXT the box <c>(textbox)</c> gives, widened by a quarter of the box's own height on every side.
    /// </summary>
    public class TrimAtTextTests
    {
        private static (CadDocument, CadCommandSession) With(DxfEntity words)
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            document.Database.ModelSpace.AppendEntity(words);
            var s = Session(document);
            Run(s, "SETVAR", "TRIMEXTENDMODE", "1");
            return (document, s);
        }

        private static DxfDBText Text(string words) =>
            new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 10.0,
                TextString = words,
            };

        private static DxfLine Line(CadDocument document, double x0, double y0, double x1, double y1)
        {
            var line = new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y1, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        private static List<double> Xs(CadDocument document) =>
            All<DxfLine>(document.ModelSpace)
                .SelectMany(l => new[] { l.StartPoint.X, l.EndPoint.X })
                .OrderBy(x => x)
                .ToList();

        // "ABCDEFGH" 10 high of arial.ttf is (-0.02, -0.17) to (76.49, 10.17): 2.585 round it.
        [Fact]
        public void A_line_through_a_text_is_trimmed_at_the_frame_round_its_words()
        {
            var (document, s) = With(Text("ABCDEFGH"));
            Line(document, -60, 3, 150, 3);
            Line(document, 15, -60, 15, 60);

            // Inside the words, between the vertical line and the frame's right side.
            Run(s, "TRIM", P(20, 3), Enter);

            List<double> xs = Xs(document);
            Assert.Equal(79.08, xs[4], 1);
            Assert.Equal(150.0, xs[5], 6);

            Run(s, "TRIM", P(15, 3), Enter);
            Assert.Contains(All<DxfLine>(document.ModelSpace), l =>
                System.Math.Abs(l.StartPoint.Y + 2.756) < 0.01 || System.Math.Abs(l.EndPoint.Y + 2.756) < 0.01
            );
        }

        [Fact]
        public void A_line_is_extended_to_the_frame_of_a_text()
        {
            var (document, s) = With(Text("ABCDEFGH"));
            DxfLine line = Line(document, -60, 3, -20, 3);

            Run(s, "EXTEND", P(-22, 3), Enter);

            Assert.Equal(-2.61, ((DxfLine)document.FindEntity(line.Handle)).EndPoint.X, 2);
        }

        [Fact]
        public void A_text_picked_as_an_edge_and_a_text_of_a_block_cut_by_their_frames()
        {
            DxfDBText words = Text("ABCDEFGH");
            var (document, s) = With(words);
            DxfLine line = Line(document, -60, 3, -20, 3);
            Run(s, "SETVAR", "TRIMEXTENDMODE", "0");

            Run(s, "EXTEND", new[] { words.Handle }, Enter, P(-22, 3), Enter);

            Assert.Equal(-2.61, ((DxfLine)document.FindEntity(line.Handle)).EndPoint.X, 2);

            CadDocument other = Blank();
            other.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var block = new DxfBlockTableRecord { Name = "TB" };
            other.Database.BlockTable.Add(block);
            block.AppendEntity(Text("ABCDEFGH"));
            other.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            DxfLine second = Line(other, -60, 3, -20, 3);

            Run(Session(other), "EXTEND", P(-22, 3), Enter);

            Assert.Equal(-2.61, ((DxfLine)other.FindEntity(second.Handle)).EndPoint.X, 2);
        }

        // With EDGEMODE 1 the sides of the frame run on: a line far to the left is cut where the top side would be.
        [Fact]
        public void The_sides_of_a_texts_frame_run_on_with_edgemode_1()
        {
            DxfDBText words = Text("ABCDEFGH");
            var (document, s) = With(words);
            DxfLine line = Line(document, -100, -40, -100, 60);
            Run(s, "SETVAR", "TRIMEXTENDMODE", "0");
            Run(s, "SETVAR", "EDGEMODE", "1");

            Run(s, "TRIM", new[] { words.Handle }, Enter, P(-100, 40), Enter);

            Assert.Equal(12.76, ((DxfLine)document.FindEntity(line.Handle)).EndPoint.Y, 2);
        }

        [Fact]
        public void An_mtext_cuts_by_its_width_and_height_with_a_third_of_the_letters_height_round_them()
        {
            var words = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 10.0,
                Width = 80.0,
                Contents = "ABCDEF",
            };
            var (document, s) = With(words);
            Line(document, -60, -5, 150, -5);
            Line(document, 15, -60, 15, 60);

            Run(s, "TRIM", P(20, -5), Enter);

            Assert.Equal(83.3333, Xs(document)[4], 3);
        }

        [Fact]
        public void A_fence_across_a_text_refuses_the_text_and_cuts_the_rest()
        {
            DxfDBText words = Text("ABCDEFGH");
            var (document, s) = With(words);
            Line(document, -60, 3, 150, 3);
            Line(document, 100, -60, 100, 60);

            Run(s, "TRIM", "Fence", P(40, -30), P(40, 30), P(120, 30), P(120, -10), Enter, Enter);

            Assert.DoesNotContain(s.History, line => line.Contains("*Error*"));
            Assert.False(document.FindEntity(words.Handle).IsErased);
            Assert.Equal(100.0, Xs(document).Max(), 6);
        }

        // A spline that runs on past where it has been already is extended to itself, as AutoCAD 2021 does.
        [Fact]
        public void A_spline_is_extended_to_itself()
        {
            var spline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(-33.148, 10.762, 0),
                    new GeoPoint3(3.706214585, 32.5821757647, 0),
                    new GeoPoint3(66.218637041, 69.5937376941, 0),
                    new GeoPoint3(41.0626255404, -61.3677841082, 0),
                    new GeoPoint3(40.1746438857, -3.528603239, 0),
                    new GeoPoint3(39.756, 23.74, 0),
                },
                new[]
                {
                    0.0,
                    0,
                    0,
                    0,
                    84.65891538402608,
                    143.5991498592875,
                    196.1731603397451,
                    196.1731603397451,
                    196.1731603397451,
                    196.1731603397451,
                },
                null,
                1e-10,
                1e-10
            );
            var (document, s) = With(spline);

            Run(s, "SETVAR", "TRIMEXTENDMODE", "0");
            Run(s, "EXTEND", new[] { spline.Handle }, Enter, P(spline.EndPoint.X, spline.EndPoint.Y), Enter);

            // Its straight run on from the end meets the curve again at about (39.5, 40).
            DxfSpline after = All<DxfSpline>(document.ModelSpace).Single();
            Assert.Equal(39.98, after.EndPoint.Y, 1);
        }
    }
}
