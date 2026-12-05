using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// publish_pdf (M4): several sheets to one PDF of a page each, as PUBLISH to a multi-sheet PDF, so that the frames KT-01 to
    /// KT-07 drawn side by side in one model space are printed one to a page at 1:100.
    /// </summary>
    public class McpPublishPdfTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        /// <summary>Three frames 30 000 by 15 000 apart by 50 000 in model space, each with its own words.</summary>
        private static async Task ThreeFrames(Bench bench)
        {
            for (int i = 0; i < 3; i++)
            {
                double x = 50000.0 * i;
                await bench.Add(
                    "add_rectangle",
                    ("corner1", new[] { x, 0.0 }),
                    ("corner2", new[] { x + 30000.0, 15000.0 })
                );
                await bench.Add(
                    "add_text",
                    ("text", "KTFRAME" + (i + 1).ToString(CultureInfo.InvariantCulture)),
                    ("at", new[] { x + 1000.0, 7000.0 }),
                    ("height", 1000.0)
                );
            }
        }

        private static JsonObject Frame(int index) =>
            new JsonObject
            {
                ["box"] = new JsonArray(50000.0 * index - 500.0, -500.0, 50000.0 * index + 30500.0, 15500.0),
                ["scale"] = "1:100",
                ["paper"] = "A3",
            };

        private static JsonArray Sheets(params JsonObject[] sheets) => new JsonArray(sheets.Cast<JsonNode>().ToArray());

        /// <summary>The sheet size of each page of a PDF in points, as its MediaBoxes give it.</summary>
        private static List<(double Width, double Height)> PageSizes(string path) =>
            Regex
                .Matches(
                    Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(path)),
                    @"/MediaBox\s*\[\s*0\s+0\s+([0-9.]+)\s+([0-9.]+)\s*\]"
                )
                .Cast<Match>()
                .Select(m =>
                    (
                        double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                        double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)
                    )
                )
                .ToList();

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Three_box_sheets_at_1_to_100_on_A3_are_one_PDF_of_three_pages_each_with_only_its_own_words(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await ThreeFrames(bench);
            string path = Path.Combine(TestFolder.Make("publish3"), "kt.pdf");

            JsonNode answer = await bench.Call(
                "publish_pdf",
                ("path", path),
                ("sheets", Sheets(Frame(0), Frame(1), Frame(2)))
            );

            Assert.Equal(path, (string)answer["path"]);
            Assert.True((long)answer["bytes"] > 0);
            JsonArray pages = answer["pages"].AsArray();
            Assert.Equal(3, pages.Count);
            IReadOnlyList<string> words = PdfWords.Pages(File.ReadAllBytes(path));
            Assert.Equal(3, words.Count);

            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(i + 1, (int)pages[i]["page"]);
                Assert.Equal("Model", (string)pages[i]["layout"]);
                Assert.Equal(420.0, (double)pages[i]["sheet"][0], 3);
                Assert.Equal(297.0, (double)pages[i]["sheet"][1], 3);
                Assert.Equal("1:100", (string)pages[i]["scale"]);
                Assert.Equal(50000.0 * i - 500.0, (double)pages[i]["area"][0], 3);
                Assert.Equal(50000.0 * i + 30500.0, (double)pages[i]["area"][2], 3);

                for (int other = 0; other < 3; other++)
                {
                    string frame = "KTFRAME" + (other + 1).ToString(CultureInfo.InvariantCulture);

                    if (other == i)
                    {
                        Assert.Contains(frame, words[i]);
                    }
                    else
                    {
                        Assert.DoesNotContain(frame, words[i]);
                    }
                }
            }

            List<(double Width, double Height)> sizes = PageSizes(path);
            Assert.Equal(3, sizes.Count);

            foreach ((double width, double height) in sizes)
            {
                // An A3 sheet turned across, 420 by 297 mm, is 1190.55 by 841.89 points.
                Assert.Equal(1190.55, width, 0);
                Assert.Equal(841.89, height, 0);
            }
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Two_layouts_are_a_PDF_of_two_pages_and_a_sheet_of_a_page_setup_keeps_its_own_sheet(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("create_layout", ("name", "First"));
            await bench.Call("create_layout", ("name", "Second"));
            await bench.Add(
                "add_text",
                ("text", "ONFIRST"),
                ("at", new[] { 20.0, 100.0 }),
                ("height", 5.0),
                ("layout", "First")
            );
            await bench.Add(
                "add_text",
                ("text", "ONSECOND"),
                ("at", new[] { 20.0, 100.0 }),
                ("height", 5.0),
                ("layout", "Second")
            );
            string path = Path.Combine(TestFolder.Make("publishlayouts"), "two.pdf");

            JsonNode answer = await bench.Call(
                "publish_pdf",
                ("path", path),
                (
                    "sheets",
                    Sheets(
                        new JsonObject { ["layout"] = "First" },
                        new JsonObject
                        {
                            ["layout"] = "second",
                            ["paper"] = "A4",
                            ["scale"] = "1:2",
                        }
                    )
                )
            );

            JsonArray pages = answer["pages"].AsArray();
            Assert.Equal(2, pages.Count);
            Assert.Equal("First", (string)pages[0]["layout"]);
            Assert.Equal("Second", (string)pages[1]["layout"]);
            IReadOnlyList<string> words = PdfWords.Pages(File.ReadAllBytes(path));
            Assert.Equal(2, words.Count);
            Assert.Contains("ONFIRST", words[0]);
            Assert.DoesNotContain("ONSECOND", words[0]);
            Assert.Contains("ONSECOND", words[1]);
            Assert.DoesNotContain("ONFIRST", words[1]);
            Assert.Equal(2, PageSizes(path).Count);

            // The first keeps the sheet and scale its setup has; the second is A4 at 1:2 for this publish alone.
            Assert.Equal(420.0, (double)pages[0]["sheet"][0], 3);
            Assert.Equal(297.0, (double)pages[0]["sheet"][1], 3);
            Assert.Equal("1:1", (string)pages[0]["scale"]);
            Assert.Equal(297.0, (double)pages[1]["sheet"][0], 3);
            Assert.Equal(210.0, (double)pages[1]["sheet"][1], 3);
            Assert.Equal("1:2", (string)pages[1]["scale"]);
        }

        [Fact]
        public async Task A_sheet_that_is_wrong_refuses_the_whole_call_by_its_place_and_makes_no_file_and_no_folder()
        {
            await using Bench bench = await Bench.Start("file");
            await ThreeFrames(bench);
            string folder = Path.Combine(TestFolder.Make("publishbad"), "never", "made");
            string path = Path.Combine(folder, "bad.pdf");
            var cases = new (JsonObject Third, string Says)[]
            {
                (new JsonObject { ["layout"] = "Nowhere" }, "no layout named Nowhere"),
                (new JsonObject { ["box"] = new JsonArray(0.0, 0.0, 100.0) }, "four numbers"),
                (new JsonObject { ["box"] = new JsonArray(100.0, 0.0, 100.0, 50.0) }, "wider than 0.001"),
                (new JsonObject { ["scale"] = "1:100", ["fit"] = true }, "scale or fit, not both"),
                (new JsonObject { ["paper"] = "A9" }, "A9"),
                (new JsonObject { ["scale"] = "big" }, "big"),
            };

            foreach ((JsonObject third, string says) in cases)
            {
                string refused = await bench.Fail(
                    "publish_pdf",
                    ("path", path),
                    ("sheets", Sheets(Frame(0), Frame(1), JsonNode.Parse(third.ToJsonString()).AsObject()))
                );

                Assert.Contains("Sheet 3", refused);
                Assert.Contains(says, refused);
            }

            Assert.False(File.Exists(path), "A PDF was written for a publish refused.");
            Assert.False(Directory.Exists(Path.GetDirectoryName(folder)), "The folder was made for a publish refused.");
        }

        [Fact]
        public async Task Sheets_that_are_none_or_too_many_or_one_missing_are_refused_in_words()
        {
            await using Bench bench = await Bench.Start("file");
            await ThreeFrames(bench);
            string path = Path.Combine(TestFolder.Make("publishcount"), "count.pdf");

            Assert.Contains("1 to 100", await bench.Fail("publish_pdf", ("path", path), ("sheets", new JsonArray())));
            JsonNode[] many = Enumerable.Range(0, 101).Select(i => (JsonNode)Frame(0)).ToArray();
            Assert.Contains(
                "100 sheets at most",
                await bench.Fail("publish_pdf", ("path", path), ("sheets", new JsonArray(many)))
            );
            Assert.Contains(
                "sheets",
                await bench.Fail("publish_pdf", ("path", path), ("sheets", new JsonArray(Frame(0), null)))
            );
            Assert.False(File.Exists(path));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task An_empty_model_space_publishes_a_blank_page_with_null_area(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("create_layout", ("name", "Full"));
            await bench.Add(
                "add_text",
                ("text", "ONFULL"),
                ("at", new[] { 20.0, 100.0 }),
                ("height", 5.0),
                ("layout", "Full")
            );
            string path = Path.Combine(TestFolder.Make("publishempty"), "empty.pdf");

            // The model space holds nothing: the second sheet, with no box, publishes a blank A3 page with null area.
            JsonNode answer = await bench.Call(
                "publish_pdf",
                ("path", path),
                ("sheets", Sheets(new JsonObject { ["layout"] = "Full" }, new JsonObject()))
            );

            Assert.True(File.Exists(path));
            JsonArray pages = answer["pages"].AsArray();
            Assert.Equal(2, pages.Count);
            Assert.Equal("Full", (string)pages[0]["layout"]);
            Assert.NotNull(pages[0]["area"]);
            Assert.Equal("Model", (string)pages[1]["layout"]);
            Assert.Equal(420.0, (double)pages[1]["sheet"][0], 3);
            Assert.Equal(297.0, (double)pages[1]["sheet"][1], 3);
            Assert.Null(pages[1]["area"]);

            List<(double Width, double Height)> sizes = PageSizes(path);
            Assert.Equal(2, sizes.Count);
            Assert.Equal(1190.55, sizes[1].Width, 0);
            Assert.Equal(841.89, sizes[1].Height, 0);

            IReadOnlyList<string> words = PdfWords.Pages(File.ReadAllBytes(path));
            Assert.Contains("ONFULL", Assert.Single(words));
        }

        [Fact]
        public async Task A_file_that_is_there_is_refused_unless_overwrite_and_the_PDF_is_replaced_with_it()
        {
            await using Bench bench = await Bench.Start("file");
            await ThreeFrames(bench);
            string path = Path.Combine(TestFolder.Make("publishoverwrite"), "kt.pdf");
            await bench.Call("publish_pdf", ("path", path), ("sheets", Sheets(Frame(0))));

            Assert.Contains(
                "overwrite",
                await bench.Fail("publish_pdf", ("path", path), ("sheets", Sheets(Frame(0), Frame(1))))
            );
            Assert.Single(PageSizes(path));

            await bench.Call(
                "publish_pdf",
                ("path", path),
                ("sheets", Sheets(Frame(0), Frame(1))),
                ("overwrite", true)
            );
            Assert.Equal(2, PageSizes(path).Count);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_read_only_server_refuses_it_and_writes_nothing(string mode)
        {
            await using Bench bench = await Bench.Start(mode, readOnly: true);
            string folder = Path.Combine(TestFolder.Make("publishreadonly"), "never");
            string path = Path.Combine(folder, "ro.pdf");

            string refused = await bench.Fail("publish_pdf", ("path", path), ("sheets", Sheets(Frame(0))));

            Assert.Contains("--read-only", refused);
            Assert.False(Directory.Exists(folder));
        }

        [Fact]
        public async Task It_is_written_last_in_a_plan_after_the_edits_and_refused_in_the_middle_of_one()
        {
            await using Bench bench = await Bench.Start("file");
            await ThreeFrames(bench);
            string folder = TestFolder.Make("publishplan");
            string path = Path.Combine(folder, "plan.pdf");
            JsonNode sheets = Sheets(Frame(0), Frame(3));

            JsonNode middle = await bench.Harness.CallAsync(
                "run_plan",
                (
                    "steps",
                    new JsonArray(
                        new JsonObject
                        {
                            ["tool"] = "publish_pdf",
                            ["arguments"] = new JsonObject { ["path"] = path, ["sheets"] = sheets.DeepClone() },
                        },
                        new JsonObject { ["tool"] = "info" }
                    )
                )
            );
            Assert.False((bool)middle["ok"]);
            Assert.Contains("only as its last step", (string)middle["steps"][0]["error"]);
            Assert.False(File.Exists(path));

            // The frame added by the plan's own first step is on the fourth page's window, and the file is written after it.
            JsonNode last = await bench.Harness.CallAsync(
                "run_plan",
                (
                    "steps",
                    new JsonArray(
                        new JsonObject
                        {
                            ["tool"] = "add_text",
                            ["arguments"] = new JsonObject
                            {
                                ["text"] = "ADDEDINPLAN",
                                ["at"] = new JsonArray(150000.0 + 1000.0, 7000.0),
                                ["height"] = 1000.0,
                            },
                        },
                        new JsonObject
                        {
                            ["tool"] = "publish_pdf",
                            ["arguments"] = new JsonObject { ["path"] = path, ["sheets"] = sheets.DeepClone() },
                        }
                    )
                )
            );

            Assert.True((bool)last["ok"], last.ToJsonString());
            Assert.Equal(2, last["steps"][1]["result"]["pages"].AsArray().Count);
            IReadOnlyList<string> words = PdfWords.Pages(File.ReadAllBytes(path));
            Assert.Contains("KTFRAME1", words[0]);
            Assert.Contains("ADDEDINPLAN", words[1]);
        }

        [Fact]
        public async Task The_tool_says_what_a_sheet_is_and_the_server_has_the_tool()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            string description = (await harness.Client.ListToolsAsync())
                .Single(t => t.Name == "publish_pdf")
                .Description;

            Assert.Contains("ONE PDF", description);
            Assert.Contains("PUBLISH", description);
            Assert.Contains("plot_pdf", description);
            Assert.Contains("--read-only", description);
        }
    }
}
