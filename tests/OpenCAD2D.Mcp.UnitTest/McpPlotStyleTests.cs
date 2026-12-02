using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The stroke colours of each page of a PDF the plotter wrote, read from the page's content stream.</summary>
    internal static class PdfStrokes
    {
        /// <summary>For each page that draws anything, the colours its strokes are set to (<c>r g b RG</c>) as 0 to 255 in the order drawn.</summary>
        public static IReadOnlyList<List<(int R, int G, int B)>> Pages(byte[] pdf)
        {
            Encoding latin = Encoding.GetEncoding(28591);
            var pages = new List<List<(int, int, int)>>();

            foreach (
                Match stream in Regex.Matches(
                    latin.GetString(pdf),
                    "stream\r?\n(.*?)endstream",
                    RegexOptions.Singleline
                )
            )
            {
                byte[] bytes = latin.GetBytes(stream.Groups[1].Value);
                string inflated;

                if (bytes.Length < 3)
                {
                    continue;
                }

                try
                {
                    using (var from = new MemoryStream(bytes, 2, bytes.Length - 2))
                    using (var deflate = new DeflateStream(from, CompressionMode.Decompress))
                    using (var to = new MemoryStream())
                    {
                        deflate.CopyTo(to);
                        inflated = latin.GetString(to.ToArray());
                    }
                }
                catch (InvalidDataException)
                {
                    continue;
                }

                var colours = new List<(int, int, int)>();

                foreach (
                    Match m in Regex.Matches(
                        inflated,
                        @"([0-9.]+) ([0-9.]+) ([0-9.]+) RG",
                        RegexOptions.CultureInvariant
                    )
                )
                {
                    colours.Add((Channel(m.Groups[1].Value), Channel(m.Groups[2].Value), Channel(m.Groups[3].Value)));
                }

                if (colours.Count > 0)
                {
                    pages.Add(colours);
                }
            }

            return pages;
        }

        private static int Channel(string text) =>
            (int)Math.Round(double.Parse(text, CultureInfo.InvariantCulture) * 255.0, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// plot_pdf and publish_pdf with plot_style (N1): the plot style table of this output alone, as PLOT's plot style table
    /// is, so that a drawing in colour is plotted black or in greys with no layer changed.
    /// </summary>
    public class McpPlotStyleTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        /// <summary>A red layer (colour 1) with a line of its own colour and a line of a direct colour 3 (green).</summary>
        private static async Task RedAndGreen(Bench bench)
        {
            await bench.Call("add_layer", ("name", "Red"), ("color", 1));
            await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 }), ("layer", "Red"));
            await bench.Add(
                "add_line",
                ("start", new[] { 0.0, 10.0 }),
                ("end", new[] { 100.0, 10.0 }),
                ("layer", "Red"),
                ("color", 3)
            );
        }

        private static async Task<IReadOnlyList<List<(int R, int G, int B)>>> Plot(
            Bench bench,
            string folder,
            string name,
            params (string Name, object Value)[] more
        )
        {
            string path = Path.Combine(folder, name + ".pdf");
            var arguments = new List<(string, object)> { ("path", path) };
            arguments.AddRange(more);
            await bench.Call("plot_pdf", arguments.ToArray());
            return PdfStrokes.Pages(File.ReadAllBytes(path));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Monochrome_plots_every_stroke_black_a_layer_colour_and_a_direct_colour_alike_and_changes_no_layer(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await RedAndGreen(bench);
            string folder = TestFolder.Make("plotstyle");

            // The plot as it is today draws the red of the layer and the green of the direct colour.
            List<(int R, int G, int B)> plain = Assert.Single(await Plot(bench, folder, "plain"));
            Assert.Contains((255, 0, 0), plain);
            Assert.Contains((0, 255, 0), plain);

            List<(int R, int G, int B)> mono = Assert.Single(
                await Plot(bench, folder, "mono", ("plot_style", "monochrome.ctb"))
            );

            // The writer sets a colour once for the strokes that follow it, so two black lines are one setting.
            Assert.All(mono, c => Assert.Equal((0, 0, 0), c));
            JsonNode layers = (await bench.Call("list_layers"))["layers"];
            Assert.Equal(1, (int)layers.AsArray().Single(l => (string)l["name"] == "Red")["color"]);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Grayscale_plots_the_grey_of_each_colour_and_none_keeps_the_colours(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await RedAndGreen(bench);
            string folder = TestFolder.Make("plotstyle");

            List<(int R, int G, int B)> grey = Assert.Single(
                await Plot(bench, folder, "grey", ("plot_style", "grayscale.ctb"))
            );

            Assert.Equal(2, grey.Count);
            Assert.All(grey, c => Assert.True(c.R == c.G && c.G == c.B, "Not a grey: " + c));

            // 0.299 of 255 is 76 and 0.587 of 255 is 150: red and green come out as their brightness.
            Assert.Contains((76, 76, 76), grey);
            Assert.Contains((150, 150, 150), grey);

            List<(int R, int G, int B)> none = Assert.Single(await Plot(bench, folder, "none", ("plot_style", "none")));
            Assert.Contains((255, 0, 0), none);
            Assert.Contains((0, 255, 0), none);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_plot_style_changes_no_page_setup_and_leaves_nothing_to_undo(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await RedAndGreen(bench);
            await bench.Call("create_layout", ("name", "S1"), ("paper", "ISO A3"));
            string folder = TestFolder.Make("plotstyle");
            CadDocument before = McpLayoutTests.Snapshot(bench);
            string styleBefore = CadPlotSettings.Read(before, before.Spaces.Single(s => s.Name == "S1")).StyleSheet;
            string text = before.Database.ToText();

            await Plot(bench, folder, "one", ("layout", "S1"), ("plot_style", "monochrome.ctb"));

            CadDocument after = McpLayoutTests.Snapshot(bench);
            Assert.Equal(styleBefore, CadPlotSettings.Read(after, after.Spaces.Single(s => s.Name == "S1")).StyleSheet);
            Assert.Equal(text, after.Database.ToText());
            Assert.Equal(2, await bench.Count("LINE"));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task An_unknown_plot_style_is_refused_with_the_names_there_are_and_no_file(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await RedAndGreen(bench);
            string path = Path.Combine(TestFolder.Make("plotstyle"), "never", "unknown.pdf");

            string refused = await bench.Fail("plot_pdf", ("path", path), ("plot_style", "colour.ctb"));

            Assert.Contains("colour.ctb", refused);
            Assert.Contains("monochrome.ctb", refused);
            Assert.Contains("grayscale.ctb", refused);
            Assert.Contains("none", refused);
            Assert.False(File.Exists(path));
            Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
        }

        [Fact]
        public async Task The_name_of_a_table_is_found_with_letters_of_either_case_and_a_stb_is_one_too()
        {
            await using Bench bench = await Bench.Start("file");
            await RedAndGreen(bench);
            string folder = TestFolder.Make("plotstyle");

            List<(int R, int G, int B)> mono = Assert.Single(
                await Plot(bench, folder, "upper", ("plot_style", "MONOCHROME.CTB"))
            );
            Assert.All(mono, c => Assert.Equal((0, 0, 0), c));
            List<(int R, int G, int B)> named = Assert.Single(
                await Plot(bench, folder, "named", ("plot_style", "monochrome.stb"))
            );
            Assert.NotEmpty(named);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Publish_takes_a_plot_style_for_every_sheet_and_a_sheet_may_have_its_own(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await RedAndGreen(bench);
            string folder = TestFolder.Make("plotstyle");
            var sheets = new JsonArray(
                new JsonObject { ["layout"] = "Model" },
                new JsonObject { ["layout"] = "Model", ["scale"] = "1:2" }
            );

            string every = Path.Combine(folder, "every.pdf");
            await bench.Call("publish_pdf", ("path", every), ("sheets", sheets), ("plot_style", "monochrome.ctb"));
            IReadOnlyList<List<(int R, int G, int B)>> pages = PdfStrokes.Pages(File.ReadAllBytes(every));
            Assert.Equal(2, pages.Count);
            Assert.All(pages, page => Assert.All(page, c => Assert.Equal((0, 0, 0), c)));

            // The sheet's own style wins over the call's: the second sheet is plotted in its colours.
            var own = new JsonArray(
                new JsonObject { ["layout"] = "Model" },
                new JsonObject
                {
                    ["layout"] = "Model",
                    ["scale"] = "1:2",
                    ["plot_style"] = "none",
                }
            );
            string mixed = Path.Combine(folder, "mixed.pdf");
            await bench.Call("publish_pdf", ("path", mixed), ("sheets", own), ("plot_style", "monochrome.ctb"));
            pages = PdfStrokes.Pages(File.ReadAllBytes(mixed));
            Assert.Equal(2, pages.Count);
            Assert.All(pages[0], c => Assert.Equal((0, 0, 0), c));
            Assert.Contains((255, 0, 0), pages[1]);

            // An unknown name, of the call or of a sheet, refuses the whole publish and writes nothing.
            string never = Path.Combine(folder, "never", "x.pdf");
            string refusedAll = await bench.Fail(
                "publish_pdf",
                ("path", never),
                ("sheets", sheets),
                ("plot_style", "nope.ctb")
            );
            Assert.Contains("nope.ctb", refusedAll);
            Assert.Contains("monochrome.ctb", refusedAll);
            string refusedSheet = await bench.Fail(
                "publish_pdf",
                ("path", never),
                (
                    "sheets",
                    new JsonArray(
                        new JsonObject { ["layout"] = "Model" },
                        new JsonObject { ["layout"] = "Model", ["plot_style"] = "nope.ctb" }
                    )
                )
            );
            Assert.Contains("Sheet 2", refusedSheet);
            Assert.Contains("nope.ctb", refusedSheet);
            Assert.False(Directory.Exists(Path.GetDirectoryName(never)));
        }
    }
}
