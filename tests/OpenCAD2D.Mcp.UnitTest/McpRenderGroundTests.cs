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
    /// render_png and export_svg with a background (M3): white, the default, draws colour 7 black as on paper; dark draws on the
    /// canvas's own ground with colour 7 white, so that the colours made for it (2, yellow, and 9, light grey) read.
    /// </summary>
    public class McpRenderGroundTests
    {
        /// <summary>Three lines 1 000 mm long 50 pixels apart in a box 1 000 across: colour 2, colour 9 and colour 7.</summary>
        private static async Task ThreeLines(Bench bench)
        {
            await bench.Add(
                "add_line",
                ("start", new[] { 0.0, 252.5 }),
                ("end", new[] { 1000.0, 252.5 }),
                ("color", 2)
            );
            await bench.Add(
                "add_line",
                ("start", new[] { 0.0, 502.5 }),
                ("end", new[] { 1000.0, 502.5 }),
                ("color", 9)
            );
            await bench.Add(
                "add_line",
                ("start", new[] { 0.0, 752.5 }),
                ("end", new[] { 1000.0, 752.5 }),
                ("color", 7)
            );
        }

        private static async Task<SKBitmap> Picture(Bench bench, params (string Name, object Value)[] extra)
        {
            var arguments = new List<(string, object)>
            {
                ("box", new[] { 0.0, 0.0, 1000.0, 1000.0 }),
                ("width", 200),
                ("height", 200),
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

        /// <summary>The colour of the picture's pixel in the middle of a line at a height of the box: a line a pixel wide on the centres of its pixels, so that it is not shared by two rows.</summary>
        private static SKColor LineColour(SKBitmap bitmap, double y) =>
            bitmap.GetPixel(100, (int)Math.Floor(200.0 - y * 0.2));

        [Fact]
        public async Task The_default_and_white_draw_colour_7_black_on_a_white_ground_pixel_for_pixel_the_same()
        {
            await using Bench bench = await Bench.Start("file");
            await ThreeLines(bench);

            using SKBitmap plain = await Picture(bench);
            using SKBitmap white = await Picture(bench, ("background", "white"));

            Assert.Equal(new SKColor(255, 255, 255), plain.GetPixel(100, 2));
            Assert.Equal(new SKColor(0, 0, 0), LineColour(plain, 752.5));
            Assert.True(plain.Bytes.SequenceEqual(white.Bytes), "Background white is the default.");
        }

        [Fact]
        public async Task Dark_draws_on_the_canvas_black_with_colour_7_white_and_colours_2_and_9_as_the_canvas_shows_them()
        {
            await using Bench bench = await Bench.Start("file");
            await ThreeLines(bench);

            using SKBitmap dark = await Picture(bench, ("background", "dark"));

            Assert.Equal(new SKColor(0, 0, 0), dark.GetPixel(100, 2));
            Assert.Equal(new SKColor(255, 255, 255), LineColour(dark, 752.5));
            Assert.Equal(new SKColor(255, 255, 0), LineColour(dark, 252.5));
            Assert.Equal(new SKColor(0xC0, 0xC0, 0xC0), LineColour(dark, 502.5));
        }

        [Fact]
        public async Task A_background_that_is_neither_white_nor_dark_is_refused_in_words_and_the_case_does_not_matter()
        {
            await using Bench bench = await Bench.Start("file");
            await ThreeLines(bench);

            string said = await bench.Fail("render_png", ("background", "blue"));
            Assert.Contains("white", said);
            Assert.Contains("dark", said);
            Assert.Contains("blue", said);
            Assert.Contains("white", await bench.Fail("export_svg", ("path", "never.svg"), ("background", "blue")));

            using SKBitmap shouted = await Picture(bench, ("background", "DARK"));
            Assert.Equal(new SKColor(0, 0, 0), shouted.GetPixel(100, 2));
        }

        [Fact]
        public async Task Export_svg_with_dark_draws_the_black_ground_and_white_colour_7_and_the_default_is_unchanged()
        {
            await using Bench bench = await Bench.Start("file");
            await ThreeLines(bench);
            string folder = TestFolder.Make("svgground");
            string plain = Path.Combine(folder, "plain.svg");
            string white = Path.Combine(folder, "white.svg");
            string dark = Path.Combine(folder, "dark.svg");

            await bench.Call("export_svg", ("path", plain), ("width", 400));
            await bench.Call("export_svg", ("path", white), ("width", 400), ("background", "white"));
            await bench.Call("export_svg", ("path", dark), ("width", 400), ("background", "dark"));

            string plainText = File.ReadAllText(plain);
            string darkText = File.ReadAllText(dark);
            Assert.Equal(plainText, File.ReadAllText(white));
            Assert.Contains("<rect fill=\"white\"", plainText);
            Assert.Contains("stroke=\"black\"", plainText);
            Assert.DoesNotContain("stroke=\"white\"", plainText);
            Assert.Contains("stroke=\"yellow\"", plainText);
            Assert.Contains("<rect width=\"400\" height=\"200\"/>", darkText);
            Assert.DoesNotContain("fill=\"white\"", darkText);
            Assert.Contains("stroke=\"white\"", darkText);
            Assert.DoesNotContain("stroke=\"black\"", darkText);
            Assert.Contains("stroke=\"yellow\"", darkText);
        }
    }
}
