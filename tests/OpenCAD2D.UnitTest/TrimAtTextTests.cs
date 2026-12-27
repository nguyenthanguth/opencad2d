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

        // AutoCAD 2021 runs the sides of a frame on for TRIM alone: EXTEND stops at the frame itself and passes its sides' run.
        [Theory]
        [InlineData(-100.0, -200.0, -100.0, -150.0, -150.0)]
        [InlineData(-200.0, 50.0, -150.0, 50.0, 50.0)]
        public void EXTEND_runs_no_side_of_a_frame_on_with_edgemode_1(
            double x0,
            double y0,
            double x1,
            double y1,
            double end
        )
        {
            var (document, s) = With(Text("ABCDEFGH"));
            DxfLine line = Line(document, x0, y0, x1, y1);
            Run(s, "SETVAR", "TRIMEXTENDMODE", "0");
            Run(s, "SETVAR", "EDGEMODE", "1");

            Run(s, "EXTEND", Enter, P(x1, y1), Enter);

            Assert.Equal(end, ((DxfLine)document.FindEntity(line.Handle)).EndPoint.Y, 6);
            Assert.Equal(x1, ((DxfLine)document.FindEntity(line.Handle)).EndPoint.X, 6);
        }

        // An MTEXT inside a block cuts by its width and height themselves, and its sides run on for nothing.
        [Theory]
        [InlineData(0, 0.0, 0.0)]
        [InlineData(1, 0.0, 0.0)]
        // Turned by half a radian, the box along the axes round it: its upper left corner is 10.34 sin 0.5 left of its start.
        [InlineData(0, 0.5, -4.958)]
        public void An_mtext_of_a_block_cuts_by_the_box_round_its_width_and_height(
            int edgeMode,
            double turn,
            double left
        )
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var block = new DxfBlockTableRecord { Name = "MB" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(
                new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 10.0,
                    Attachment = DxfAttachmentPoint.BottomLeft,
                    Contents = "ABCDEFGH",
                    Rotation = turn,
                }
            );
            document.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            DxfLine line = Line(document, -60, 5, -20, 5);
            DxfLine beside = Line(document, -100, -40, -100, 60);
            CadCommandSession s = Session(document);
            Run(s, "SETVAR", "TRIMEXTENDMODE", "0");
            Run(s, "SETVAR", "EDGEMODE", edgeMode.ToString());

            Run(s, "EXTEND", Enter, P(-22, 5), Enter);
            string words = All<DxfBlockReference>(document.ModelSpace).Single().Handle;
            Run(s, "TRIM", new[] { words }, Enter, P(-100, 40), Enter);

            Assert.Equal(left, ((DxfLine)document.FindEntity(line.Handle)).EndPoint.X, 3);
            Assert.Equal(60.0, ((DxfLine)document.FindEntity(beside.Handle)).EndPoint.Y, 6);
        }

        // "D" of the test's font is a half circle below the baseline, 6 wide and 3 deep at a height of 10. Slanted by 30
        // degrees textbox gives (-1.73, -3) to (6, 0), and the frame stands 0.75 round that: AutoCAD 2021 extends to -2.48 and 6.75.
        [Fact]
        public void A_slanted_text_of_an_shx_font_cuts_by_the_frame_round_its_slanted_ink()
        {
            using var folder = new FontFolder();
            folder.Write("test.shx", ShxFiles.Unifont());
            DxfDBText words = Text("D");
            words.Oblique = System.Math.PI / 6.0;
            var (document, s) = With(words);
            document.Fonts = new CadFonts(new[] { folder.FullPath }, null, null);
            document.Database.TextStyleTable["Standard"].FileName = "test.shx";
            DxfLine left = Line(document, -60, -1.5, -20, -1.5);

            Run(s, "EXTEND", P(-21, -1.5), Enter);

            Assert.Equal(-2.48, ((DxfLine)document.FindEntity(left.Handle)).EndPoint.X, 2);
        }

        // Words that run past the width they wrap at are cut by that width all the same, set about the attachment.
        [Theory]
        [InlineData(DxfAttachmentPoint.TopLeft, -3.3333, 33.3333)]
        [InlineData(DxfAttachmentPoint.TopCenter, -18.3333, 18.3333)]
        [InlineData(DxfAttachmentPoint.TopRight, -33.3333, 3.3333)]
        public void An_mtext_wider_than_its_wrap_width_cuts_by_the_width(
            DxfAttachmentPoint attachment,
            double left,
            double right
        )
        {
            var words = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 10.0,
                Width = 30.0,
                Attachment = attachment,
                Contents = "ABCDEFGH",
            };
            var (document, s) = With(words);
            DxfLine before = Line(document, -200, -3, -150, -3);
            DxfLine after = Line(document, 200, -3, 150, -3);

            Run(s, "EXTEND", P(-151, -3), Enter);
            Run(s, "EXTEND", P(151, -3), Enter);

            Assert.Equal(left, ((DxfLine)document.FindEntity(before.Handle)).EndPoint.X, 3);
            Assert.Equal(right, ((DxfLine)document.FindEntity(after.Handle)).EndPoint.X, 3);
        }

        // Written backward between two points (Fit), the words run from the first to the second all the same and are turned
        // over their baseline: the frame of "ABCDEFGH" 10 high fitted from 0 to 60 reaches -13.24 to 6.17 then.
        [Fact]
        public void A_backward_text_of_fit_cuts_from_its_first_point_to_its_second()
        {
            DxfDBText words = Text("Agpq");
            words.HorizontalMode = DxfTextHorizontalMode.TextFit;
            words.AlignmentPoint = new GeoPoint3(60, 0, 0);
            words.WidthFactor = 1.839;
            words.IsMirroredInX = true;
            var (document, s) = With(words);
            DxfLine right = Line(document, 200, 3, 150, 3);
            DxfLine below = Line(document, 10, -60, 10, -40);

            Run(s, "EXTEND", P(151, 3), Enter);
            Run(s, "EXTEND", P(10, -41), Enter);

            Assert.Equal(61.39, ((DxfLine)document.FindEntity(right.Handle)).EndPoint.X, 1);
            Assert.Equal(-13.23, ((DxfLine)document.FindEntity(below.Handle)).EndPoint.Y, 1);
        }

        // The frame of a block's words reaches past what the block draws: a line that passes between the two must not skip
        // the reference, nor one reference farther off be met first, where a drawing has two references or more. Scaled 2 and
        // turned over, nested, and scaled unevenly.
        [Theory]
        [InlineData(1.0, 1.0, false)]
        [InlineData(2.0, 2.0, false)]
        [InlineData(-1.0, 1.0, false)]
        [InlineData(1.0, 1.0, true)]
        [InlineData(1.0, 2.0, false)]
        public void A_line_past_the_ink_of_a_blocks_words_meets_their_frame_beside_other_references(
            double x,
            double y,
            bool nested
        )
        {
            double End(int references)
            {
                CadDocument document = Blank();
                document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
                var block = new DxfBlockTableRecord { Name = "TB" };
                document.Database.BlockTable.Add(block);
                block.AppendEntity(Text("ABCDEFGH"));

                if (nested)
                {
                    var outer = new DxfBlockTableRecord { Name = "OUT" };
                    document.Database.BlockTable.Add(outer);
                    outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
                    block = outer;
                }

                for (int i = 0; i < references; i++)
                {
                    document.Database.ModelSpace.AppendEntity(
                        new DxfBlockReference(new GeoPoint3(300.0 * i, 0, 0), block)
                        {
                            ScaleFactors = new GeoVector3(x, y, 1.0),
                        }
                    );
                }

                // 1.2 of the 2.585 of the frame above the letters.
                DxfLine line = Line(document, -400, 11.4 * y, -380, 11.4 * y);
                CadCommandSession s = Session(document);
                Run(s, "SETVAR", "TRIMEXTENDMODE", "1", "EXTEND", P(-382, 11.4 * y), Enter);
                return line.EndPoint.X;
            }

            double alone = End(1);
            Assert.InRange(alone, -300.0, 0.0);
            Assert.Equal(alone, End(3), 9);
        }

        // An attribute shown of an inserted block cuts as a TEXT; an invisible one does not.
        [Theory]
        [InlineData(false, -2.61)]
        [InlineData(true, -20.0)]
        public void An_attribute_of_a_block_reference_cuts_by_its_frame(bool invisible, double end)
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var block = new DxfBlockTableRecord { Name = "AB" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, -100, 0), new GeoPoint3(1, -100, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            document.Database.ModelSpace.AppendEntity(insert);
            insert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference
                {
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 10.0,
                    Tag = "T",
                    TextString = "ABCDEFGH",
                    Invisible = invisible,
                }
            );
            DxfLine line = Line(document, -60, 3, -20, 3);

            Run(Session(document), "EXTEND", P(-22, 3), Enter);

            Assert.Equal(end, ((DxfLine)document.FindEntity(line.Handle)).EndPoint.X, 2);
        }
    }
}
