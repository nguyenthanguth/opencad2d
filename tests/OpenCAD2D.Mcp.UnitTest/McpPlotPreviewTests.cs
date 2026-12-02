using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// render_png and export_svg with plot_preview (N3): the picture of what a plot draws, with no layer that is off the plot,
    /// the plot style table of the page setup (or plot_style) and white paper, where the default picture is the canvas's.
    /// </summary>
    public class McpPlotPreviewTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        /// <summary>
        /// A sheet A3 with a viewport frame [20, 20, 220, 150] on Defpoints (off the plot) at 1:10 about the model point (500, 310),
        /// showing a red line (layer Red, colour 1) at model y 300 and a red line on a layer that is off the plot at model y 360.
        /// At 2 pixels to the millimetre the frame's left side is at column 40, the red line on row 426, the other on row 414.
        /// </summary>
        private static async Task Sheet(Bench bench)
        {
            await bench.Call("add_layer", ("name", "Defpoints"), ("plot", false));
            await bench.Call("add_layer", ("name", "Red"), ("color", 1));
            await bench.Call("add_layer", ("name", "Hid"), ("color", 1), ("plot", false));
            await bench.Add(
                "add_line",
                ("start", new[] { 400.0, 300.0 }),
                ("end", new[] { 600.0, 300.0 }),
                ("layer", "Red")
            );
            await bench.Add(
                "add_line",
                ("start", new[] { 400.0, 360.0 }),
                ("end", new[] { 600.0, 360.0 }),
                ("layer", "Hid")
            );
            await bench.Call("create_layout", ("name", "S1"), ("paper", "ISO A3"));
            await bench.Call(
                "add_viewport",
                ("layout", "S1"),
                ("frame", new[] { 20.0, 20.0, 220.0, 150.0 }),
                ("scale", 10.0),
                ("center", new[] { 500.0, 310.0 }),
                ("layer", "Defpoints")
            );
        }

        private static async Task<SKBitmap> Picture(Bench bench, params (string Name, object Value)[] extra)
        {
            var arguments = new List<(string, object)>
            {
                ("layout", "S1"),
                ("box", new[] { 0.0, 0.0, 420.0, 297.0 }),
                ("width", 840),
                ("height", 594),
            };
            arguments.AddRange(extra);
            CallToolResult result = await bench.Harness.CallRawAsync("render_png", arguments.ToArray());
            Assert.True(
                result.IsError != true,
                "render_png failed: " + string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text))
            );
            bench.CountCall();
            return SKBitmap.Decode(Assert.Single(result.Content.OfType<ImageContentBlock>()).DecodedData.ToArray());
        }

        /// <summary>Whether any pixel of the columns and rows is not paper white.</summary>
        private static bool Inked(SKBitmap picture, int x0, int x1, int y0, int y1)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (picture.GetPixel(x, y) != new SKColor(255, 255, 255))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Whether any pixel has a colour: its red, green and blue are not all the same.</summary>
        private static bool Coloured(SKBitmap picture)
        {
            for (int y = 0; y < picture.Height; y++)
            {
                for (int x = 0; x < picture.Width; x++)
                {
                    SKColor c = picture.GetPixel(x, y);

                    if (c.Red != c.Green || c.Green != c.Blue)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // The frame's left side, away from what the viewport shows, and the two lines in the middle of it.
        private static bool Frame(SKBitmap p) => Inked(p, 38, 42, 320, 540);

        private static bool RedLine(SKBitmap p) => Inked(p, 220, 260, 424, 428);

        private static bool HiddenLine(SKBitmap p) => Inked(p, 220, 260, 412, 416);

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_viewport_frame_on_a_layer_that_is_off_the_plot_is_drawn_without_the_preview_and_not_with_it(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await Sheet(bench);

            using SKBitmap plain = await Picture(bench);
            using SKBitmap preview = await Picture(bench, ("plot_preview", true));

            Assert.True(Frame(plain), "The frame of the viewport is drawn on the canvas.");
            Assert.False(Frame(preview), "The frame is on Defpoints, which a plot leaves out.");

            // What the viewport shows is plotted whatever layer its frame is on.
            Assert.True(RedLine(plain));
            Assert.True(RedLine(preview));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_layer_with_plottable_false_is_drawn_without_the_preview_and_not_with_it(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await Sheet(bench);

            using SKBitmap plain = await Picture(bench);
            using SKBitmap preview = await Picture(bench, ("plot_preview", true));

            Assert.True(HiddenLine(plain), "The line on the layer that is off the plot is drawn on the canvas.");
            Assert.False(HiddenLine(preview));
            Assert.True(RedLine(preview));

            // The same in model space: the picture of the space as it is plotted.
            CallToolResult model = await bench.Harness.CallRawAsync(
                "render_png",
                ("box", new[] { 350.0, 280.0, 650.0, 380.0 }),
                ("width", 600),
                ("height", 200),
                ("plot_preview", true)
            );
            using SKBitmap modelPreview = SKBitmap.Decode(
                Assert.Single(model.Content.OfType<ImageContentBlock>()).DecodedData.ToArray()
            );
            // The box is 380 down to 280 at 2 pixels to the unit: model y 300 is row 160 and y 360 is row 40.
            Assert.True(Inked(modelPreview, 150, 450, 158, 162), "The line on Red is plotted.");
            Assert.False(Inked(modelPreview, 150, 450, 38, 42), "The line on the layer that is off the plot is not.");
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task The_plot_style_makes_the_preview_black_or_grey_and_none_keeps_the_colours(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await Sheet(bench);

            using SKBitmap plain = await Picture(bench);
            using SKBitmap none = await Picture(bench, ("plot_preview", true), ("plot_style", "none"));
            using SKBitmap mono = await Picture(bench, ("plot_preview", true), ("plot_style", "monochrome.ctb"));
            using SKBitmap grey = await Picture(bench, ("plot_preview", true), ("plot_style", "GRAYSCALE.ctb"));

            Assert.True(Coloured(plain), "The canvas draws colour 1 in red.");
            Assert.True(Coloured(none), "None keeps the colours of the objects.");
            Assert.False(Coloured(mono), "Monochrome has no coloured pixel.");
            Assert.False(Coloured(grey), "Grayscale has no coloured pixel.");
            Assert.True(RedLine(mono) && RedLine(grey));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task The_picture_without_the_preview_is_the_picture_the_renderer_makes_byte_for_byte(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await Sheet(bench);
            CadDocument document = McpLayoutTests.Snapshot(bench);
            string file = Path.Combine(TestFolder.Make("previewsame"), "direct.png");
            CadRender.WritePng(
                file,
                document,
                new CadRenderOptions
                {
                    Layout = "S1",
                    Box = new DisplayBox(0.0, 0.0, 420.0, 297.0),
                    Width = 840,
                    Height = 594,
                    Background = 0xFFFFFF,
                }
            );
            using SKBitmap direct = SKBitmap.Decode(file);

            using SKBitmap omitted = await Picture(bench);
            using SKBitmap off = await Picture(bench, ("plot_preview", false));

            Assert.True(
                direct.Bytes.SequenceEqual(omitted.Bytes),
                "The picture with no plot_preview is the renderer's."
            );
            Assert.True(direct.Bytes.SequenceEqual(off.Bytes), "plot_preview false is the same.");
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task The_plot_itself_leaves_out_a_layer_that_is_off_the_plot_and_a_viewport_frame_on_one(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("add_layer", ("name", "Defpoints"), ("plot", false));
            await bench.Call("add_layer", ("name", "Red"), ("color", 1));
            await bench.Call("add_layer", ("name", "Green"), ("color", 3), ("plot", false));
            await bench.Add(
                "add_line",
                ("start", new[] { 400.0, 300.0 }),
                ("end", new[] { 600.0, 300.0 }),
                ("layer", "Red")
            );
            await bench.Add(
                "add_line",
                ("start", new[] { 400.0, 360.0 }),
                ("end", new[] { 600.0, 360.0 }),
                ("layer", "Green")
            );
            await bench.Call("create_layout", ("name", "S1"), ("paper", "ISO A3"));
            await bench.Call(
                "add_viewport",
                ("layout", "S1"),
                ("frame", new[] { 20.0, 20.0, 220.0, 150.0 }),
                ("scale", 10.0),
                ("center", new[] { 500.0, 310.0 }),
                ("layer", "Defpoints")
            );
            string path = Path.Combine(TestFolder.Make("plotoff"), "s1.pdf");

            await bench.Call("plot_pdf", ("path", path), ("layout", "S1"));

            List<(int R, int G, int B)> strokes = Assert.Single(PdfStrokes.Pages(File.ReadAllBytes(path)));
            Assert.Contains((255, 0, 0), strokes);
            Assert.DoesNotContain((0, 255, 0), strokes);
            Assert.DoesNotContain((128, 128, 128), strokes);
        }

        [Fact]
        public async Task A_plot_style_with_no_preview_an_unknown_one_and_a_dark_ground_are_refused_in_words()
        {
            await using Bench bench = await Bench.Start("file");
            await Sheet(bench);

            Assert.Contains(
                "plot_preview",
                await bench.Fail("render_png", ("layout", "S1"), ("plot_style", "monochrome.ctb"))
            );
            string unknown = await bench.Fail(
                "render_png",
                ("layout", "S1"),
                ("plot_preview", true),
                ("plot_style", "colour.ctb")
            );
            Assert.Contains("colour.ctb", unknown);
            Assert.Contains("monochrome.ctb", unknown);
            Assert.Contains(
                "white",
                await bench.Fail("render_png", ("layout", "S1"), ("plot_preview", true), ("background", "dark"))
            );
        }

        [Fact]
        public async Task Export_svg_takes_plot_preview_and_plot_style_as_render_png_does()
        {
            await using Bench bench = await Bench.Start("file");
            await Sheet(bench);
            string folder = TestFolder.Make("previewsvg");
            string plain = Path.Combine(folder, "plain.svg");
            string preview = Path.Combine(folder, "preview.svg");
            string mono = Path.Combine(folder, "mono.svg");

            await bench.Call("export_svg", ("path", plain), ("layout", "S1"), ("width", 840));
            await bench.Call("export_svg", ("path", preview), ("layout", "S1"), ("width", 840), ("plot_preview", true));
            await bench.Call(
                "export_svg",
                ("path", mono),
                ("layout", "S1"),
                ("width", 840),
                ("plot_preview", true),
                ("plot_style", "monochrome.ctb")
            );

            string plainText = File.ReadAllText(plain);
            string previewText = File.ReadAllText(preview);
            string monoText = File.ReadAllText(mono);
            string red = "stroke=\"red\"";
            Assert.Contains(red, plainText);
            Assert.NotEqual(plainText.Length, previewText.Length);
            Assert.DoesNotContain(red, monoText);
            Assert.Contains(
                "plot_preview",
                await bench.Fail("export_svg", ("path", Path.Combine(folder, "x.svg")), ("plot_style", "none"))
            );
        }
    }
}
