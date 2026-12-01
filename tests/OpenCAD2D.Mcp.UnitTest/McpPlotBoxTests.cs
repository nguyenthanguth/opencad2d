using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// plot_pdf with a box (M2): a Window plot, as AutoCAD's PLOT with the plot area Window, so that one drawing of a model space
    /// that holds several can be plotted on its own at its scale.
    /// </summary>
    public class McpPlotBoxTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        /// <summary>Two frames 30 000 by 15 000 apart in model space, each with its own words: the first about (15 000, 7 500), the second 50 000 on.</summary>
        private static async Task TwoFrames(Bench bench)
        {
            await bench.Add("add_rectangle", ("corner1", new[] { 0.0, 0.0 }), ("corner2", new[] { 30000.0, 15000.0 }));
            await bench.Add("add_text", ("text", "FIRSTFRAME"), ("at", new[] { 1000.0, 7000.0 }), ("height", 1000.0));
            await bench.Add(
                "add_rectangle",
                ("corner1", new[] { 50000.0, 0.0 }),
                ("corner2", new[] { 80000.0, 15000.0 })
            );
            await bench.Add("add_text", ("text", "SECONDFRAME"), ("at", new[] { 51000.0, 7000.0 }), ("height", 1000.0));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_box_plots_one_frame_of_a_model_space_at_1_to_100_with_only_its_own_words(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await TwoFrames(bench);
            string folder = TestFolder.Make("plotbox");

            JsonNode first = await bench.Call(
                "plot_pdf",
                ("path", Path.Combine(folder, "first.pdf")),
                ("box", new[] { -500.0, -500.0, 30500.0, 15500.0 }),
                ("scale", "1:100"),
                ("paper", "A3")
            );
            JsonNode second = await bench.Call(
                "plot_pdf",
                ("path", Path.Combine(folder, "second.pdf")),
                ("box", new[] { 49500.0, -500.0, 80500.0, 15500.0 }),
                ("scale", "1:100"),
                ("paper", "A3")
            );

            string firstWords = PdfWords.Of(File.ReadAllBytes((string)first["path"]));
            string secondWords = PdfWords.Of(File.ReadAllBytes((string)second["path"]));
            Assert.Contains("FIRSTFRAME", firstWords);
            Assert.DoesNotContain("SECONDFRAME", firstWords);
            Assert.Contains("SECONDFRAME", secondWords);
            Assert.DoesNotContain("FIRSTFRAME", secondWords);
            Assert.Equal("1:100", (string)first["scale"]);
            Assert.Equal(420.0, (double)first["sheet"][0], 3);
            Assert.Equal(297.0, (double)first["sheet"][1], 3);
            Assert.Equal(-500.0, (double)first["area"][0], 3);
            Assert.Equal(30500.0, (double)first["area"][2], 3);
            Assert.Equal(49500.0, (double)second["area"][0], 3);
            Assert.Equal(80500.0, (double)second["area"][2], 3);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_box_with_fit_fills_the_sheet_with_the_box_and_a_box_of_a_layout_is_in_paper_millimetres(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await TwoFrames(bench);
            string folder = TestFolder.Make("plotboxfit");

            // The first frame with its margin is 31 000 across: the 410 mm printable width of an A3 sheet is 1:75.6098 of it.
            JsonNode fitted = await bench.Call(
                "plot_pdf",
                ("path", Path.Combine(folder, "fit.pdf")),
                ("box", new[] { -500.0, -500.0, 30500.0, 15500.0 }),
                ("fit", true)
            );
            Assert.Equal("1:75.6098", (string)fitted["scale"]);
            Assert.DoesNotContain("SECONDFRAME", PdfWords.Of(File.ReadAllBytes((string)fitted["path"])));

            await bench.Call("create_layout", ("name", "Sheet1"));
            await bench.Add(
                "add_text",
                ("text", "LEFTWORDS"),
                ("at", new[] { 20.0, 100.0 }),
                ("height", 5.0),
                ("layout", "Sheet1")
            );
            await bench.Add(
                "add_text",
                ("text", "RIGHTWORDS"),
                ("at", new[] { 300.0, 100.0 }),
                ("height", 5.0),
                ("layout", "Sheet1")
            );
            JsonNode sheet = await bench.Call(
                "plot_pdf",
                ("path", Path.Combine(folder, "sheet.pdf")),
                ("layout", "Sheet1"),
                ("box", new[] { 0.0, 80.0, 150.0, 130.0 })
            );
            string words = PdfWords.Of(File.ReadAllBytes((string)sheet["path"]));
            Assert.Contains("LEFTWORDS", words);
            Assert.DoesNotContain("RIGHTWORDS", words);
        }

        [Fact]
        public async Task A_box_that_is_not_four_numbers_or_has_no_area_is_refused_in_words_and_makes_no_folder()
        {
            await using Bench bench = await Bench.Start("file");
            await TwoFrames(bench);
            string folder = Path.Combine(TestFolder.Make("plotboxbad"), "never", "made");
            string path = Path.Combine(folder, "bad.pdf");

            Assert.Contains(
                "four numbers",
                await bench.Fail("plot_pdf", ("path", path), ("box", new[] { 0.0, 0.0, 100.0 }))
            );
            Assert.Contains(
                "wider than 0.001",
                await bench.Fail("plot_pdf", ("path", path), ("box", new[] { 100.0, 0.0, 100.0, 50.0 }))
            );
            Assert.Contains(
                "higher than 0.001",
                await bench.Fail("plot_pdf", ("path", path), ("box", new[] { 0.0, 50.0, 100.0, 50.0005 }))
            );
            Assert.False(Directory.Exists(Path.GetDirectoryName(folder)), "The folder was made for a plot refused.");
        }

        [Fact]
        public async Task A_box_given_by_swapped_corners_is_the_same_window_as_export_svg_takes_it()
        {
            await using Bench bench = await Bench.Start("file");
            await TwoFrames(bench);
            string folder = TestFolder.Make("plotboxswap");

            JsonNode plotted = await bench.Call(
                "plot_pdf",
                ("path", Path.Combine(folder, "swapped.pdf")),
                ("box", new[] { 30500.0, 15500.0, -500.0, -500.0 }),
                ("scale", "1:100")
            );

            Assert.Equal(new[] { -500.0, -500.0, 30500.0, 15500.0 }, plotted["area"].AsArray().Select(v => (double)v));
            string words = PdfWords.Of(File.ReadAllBytes((string)plotted["path"]));
            Assert.Contains("FIRSTFRAME", words);
            Assert.DoesNotContain("SECONDFRAME", words);
        }

        [Fact]
        public void The_plot_of_2_2_0_with_six_arguments_is_still_there_for_plugins_built_against_it()
        {
            System.Reflection.MethodInfo old = typeof(CadPlot).GetMethod(
                "WritePdf",
                new[]
                {
                    typeof(string),
                    typeof(CadDocument),
                    typeof(string),
                    typeof(string),
                    typeof(string),
                    typeof(bool),
                }
            );

            Assert.NotNull(old);
        }

        [Fact]
        public async Task The_tool_says_what_a_box_is()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            string description = (await harness.Client.ListToolsAsync()).Single(t => t.Name == "plot_pdf").Description;

            Assert.Contains("box", description);
            Assert.Contains("Window", description);
            Assert.Contains("a space never set up does", description);
        }
    }
}
