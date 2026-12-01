using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// render_png and export_svg with text full (M3): the canvas draws a text under 5 pixels high as a solid bar, so a note of 150 mm
    /// on a sheet 64 m across at 1 800 pixels (4.2 pixels a line) cannot be read; full draws every text as its letters.
    /// </summary>
    public class McpRenderSmallTextTests
    {
        /// <summary>A line of words 150 mm high at (30 000, 20 000) in a drawing 64 000 by 48 000: a pixel is 35.6 mm, a line 4.2 pixels.</summary>
        private static async Task Note(Bench bench)
        {
            await bench.Add(
                "add_text",
                ("text", "NOTE 123 ABC"),
                ("at", new[] { 30000.0, 20000.0 }),
                ("height", 150.0)
            );
        }

        /// <summary>The pixels of a picture of the whole drawing, 1 800 across, under 128 of grey in the part where the note stands.</summary>
        private static async Task<(int Dark, int Rows, int Ink)> Marks(
            Bench bench,
            params (string Name, object Value)[] extra
        )
        {
            var arguments = new System.Collections.Generic.List<(string, object)>
            {
                ("box", new[] { 0.0, 0.0, 64000.0, 48000.0 }),
                ("width", 1800),
            };
            arguments.AddRange(extra);
            CallToolResult result = await bench.Harness.CallRawAsync("render_png", arguments.ToArray());
            Assert.True(
                result.IsError != true,
                "render_png failed: " + string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text))
            );
            bench.CountCall();

            using SKBitmap bitmap = SKBitmap.Decode(
                Assert.Single(result.Content.OfType<ImageContentBlock>()).DecodedData.ToArray()
            );

            // The note starts at x = 30 000 / 35.56 = 843.75 and is under 40 pixels long; its line is 4 pixels, about row 783 to 788.
            int dark = 0;
            int ink = 0;
            var rows = new System.Collections.Generic.HashSet<int>();

            for (int y = 770; y < 800; y++)
            {
                for (int x = 835; x < 900; x++)
                {
                    SKColor c = bitmap.GetPixel(x, y);
                    int shade = 255 - (c.Red + c.Green + c.Blue) / 3;
                    ink += shade;

                    if (shade > 127)
                    {
                        dark++;
                        rows.Add(y);
                    }
                }
            }

            return (dark, rows.Count, ink);
        }

        [Fact]
        public async Task A_small_text_is_a_solid_bar_by_default_and_its_letters_with_text_full()
        {
            await using Bench bench = await Bench.Start("file");
            await Note(bench);

            (int barDark, int barRows, int barInk) = await Marks(bench);
            (int sameDark, _, int sameInk) = await Marks(bench, ("text", "canvas"));
            (int fullDark, int fullRows, int fullInk) = await Marks(bench, ("text", "full"));

            // The default is the canvas's bar: a solid block some 30 pixels by 4.
            Assert.True(barDark >= 100, "The bar is " + barDark + " dark pixels.");
            Assert.Equal(barDark, sameDark);
            Assert.Equal(barInk, sameInk);
            Assert.InRange(barRows, 3, 6);

            // The letters leave the gaps between them: fewer dark pixels than the bar, and some ink.
            Assert.True(fullInk > 0, "text full drew nothing.");
            Assert.True(
                fullDark < barDark * 0.8,
                "Letters " + fullDark + " dark pixels against the bar's " + barDark + "."
            );
            Assert.True(fullInk < barInk * 0.8, "Letters " + fullInk + " of ink against the bar's " + barInk + ".");
        }

        [Fact]
        public async Task Text_full_draws_a_text_of_under_3_pixels_that_the_canvas_would_leave_out_or_bar()
        {
            await using Bench bench = await Bench.Start("file");

            // 60 mm is 1.7 pixels at 1 800 across 64 m.
            await bench.Add("add_text", ("text", "NOTE 123 ABC"), ("at", new[] { 30000.0, 20000.0 }), ("height", 60.0));

            (int barDark, _, int barInk) = await Marks(bench);
            (_, _, int fullInk) = await Marks(bench, ("text", "full"));

            Assert.True(barInk > 0, "The bar drew nothing.");
            Assert.True(fullInk > 0, "text full drew nothing.");
            Assert.True(fullInk < barInk, "Letters " + fullInk + " of ink against the bar's " + barInk + ".");
        }

        [Fact]
        public async Task A_text_that_is_neither_canvas_nor_full_is_refused_in_words()
        {
            await using Bench bench = await Bench.Start("file");
            await Note(bench);

            string said = await bench.Fail("render_png", ("text", "tiny"));
            Assert.Contains("canvas", said);
            Assert.Contains("full", said);
            Assert.Contains("tiny", said);
            string svg = Path.Combine(TestFolder.Make("svgtextbad"), "never.svg");
            Assert.Contains("full", await bench.Fail("export_svg", ("path", svg), ("text", "tiny")));
            Assert.False(File.Exists(svg));
        }

        [Fact]
        public async Task Export_svg_with_text_full_draws_the_small_text_as_its_letters_not_a_bar()
        {
            await using Bench bench = await Bench.Start("file");
            await Note(bench);
            string folder = TestFolder.Make("svgtext");
            string plain = Path.Combine(folder, "plain.svg");
            string full = Path.Combine(folder, "full.svg");

            await bench.Call(
                "export_svg",
                ("path", plain),
                ("box", new[] { 0.0, 0.0, 64000.0, 48000.0 }),
                ("width", 1800)
            );
            await bench.Call(
                "export_svg",
                ("path", full),
                ("box", new[] { 0.0, 0.0, 64000.0, 48000.0 }),
                ("width", 1800),
                ("text", "full")
            );

            string plainText = File.ReadAllText(plain);
            string fullText = File.ReadAllText(full);
            Assert.DoesNotContain("NOTE 123 ABC", plainText);
            Assert.NotEqual(plainText, fullText);
            Assert.True(fullText.Length > plainText.Length, "The letters are more strokes than the bar.");
        }
    }
}
