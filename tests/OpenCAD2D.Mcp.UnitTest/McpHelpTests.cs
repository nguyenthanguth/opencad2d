using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The guide the server carries: the help tool, the guide resources, the instructions that point at them and the README beside the exe.</summary>
    public class McpHelpTests
    {
        private static string FolderOfSolution()
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "OpenCAD2D.slnx")))
                {
                    return folder.FullName;
                }
            }
            throw new InvalidOperationException(
                "The folder of OpenCAD2D.slnx is not above " + AppContext.BaseDirectory + "."
            );
        }

        private static string[] GuideLines() =>
            File.ReadAllText(Path.Combine(FolderOfSolution(), "docs", "presenter", "mcp.md"))
                .Replace("\r\n", "\n")
                .Split('\n');

        /// <summary>The ## headings of the guide on disk, found apart from the code under test (a line in a fenced block is no heading).</summary>
        private static List<string> GuideHeadings()
        {
            var headings = new List<string>();
            bool fenced = false;

            foreach (string line in GuideLines())
            {
                if (line.StartsWith("```", StringComparison.Ordinal))
                {
                    fenced = !fenced;
                }
                else if (!fenced && line.StartsWith("## ", StringComparison.Ordinal))
                {
                    headings.Add(line.Substring(3).Trim());
                }
            }

            return headings;
        }

        /// <summary>The text of every fenced json block of a Markdown page.</summary>
        private static List<string> JsonBlocks(string markdown)
        {
            var blocks = new List<string>();
            StringBuilder current = null;

            foreach (string line in markdown.Split('\n'))
            {
                if (current == null && line.StartsWith("```json", StringComparison.Ordinal))
                {
                    current = new StringBuilder();
                }
                else if (current != null && line.StartsWith("```", StringComparison.Ordinal))
                {
                    blocks.Add(current.ToString());
                    current = null;
                }
                else
                {
                    current?.Append(line).Append('\n');
                }
            }

            return blocks;
        }

        private static async Task<string> HelpAsync(McpHarness harness, string topic = null)
        {
            CallToolResult result =
                topic == null
                    ? await harness.CallRawAsync("help")
                    : await harness.CallRawAsync("help", ("topic", topic));
            Assert.False(
                result.IsError == true,
                "help failed: " + string.Join("\n", result.Content.OfType<TextContentBlock>().Select(t => t.Text))
            );
            return string.Join("\n", result.Content.OfType<TextContentBlock>().Select(t => t.Text));
        }

        [Fact]
        public void The_topic_ids_are_the_slugs_of_the_headings_of_the_guide_in_order_after_the_overview()
        {
            List<string> headings = GuideHeadings();

            Assert.Equal(headings.Count + 1, McpGuide.Topics.Count);
            Assert.Equal("overview", McpGuide.Topics[0].Id);
            Assert.Equal(headings, McpGuide.Topics.Skip(1).Select(t => t.Heading).ToList());
            Assert.Equal(headings.Select(McpGuide.Slug).ToList(), McpGuide.Topics.Skip(1).Select(t => t.Id).ToList());
            Assert.Equal("registering-it", McpGuide.Topics[1].Id);
            Assert.Contains("placing-annotation-measure-find-room-score-refine", McpGuide.Topics.Select(t => t.Id));
            Assert.Equal(McpGuide.Topics.Count, McpGuide.Topics.Select(t => t.Id).Distinct().Count());
        }

        [Fact]
        public void The_guide_built_into_the_exe_is_the_guide_on_disk()
        {
            Assert.Equal(string.Join("\n", GuideLines()), McpGuide.Text);
        }

        [Fact]
        public async Task Help_with_no_topic_lists_every_topic_and_says_how_to_ask_for_one()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            string list = await HelpAsync(harness);

            foreach (GuideTopic topic in McpGuide.Topics)
            {
                Assert.Contains(topic.Id + " \u2014 " + topic.Heading, list);
            }
            Assert.Contains("help(topic=", list);
        }

        [Fact]
        public async Task Help_with_a_topic_gives_that_section_and_nothing_of_the_next()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            string section = await HelpAsync(harness, "registering-it");

            Assert.StartsWith("## Registering it\n", section);
            Assert.Contains("Claude Desktop", section);
            Assert.Contains("The five arguments:", section);
            Assert.DoesNotContain("## Two ways to get a drawing", section);
            Assert.DoesNotContain("What it works on", section);
            Assert.Equal(McpGuide.Find("registering-it").Markdown, section);
        }

        [Fact]
        public async Task Help_gives_the_overview_before_the_first_heading_and_takes_any_case()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            string overview = await HelpAsync(harness, "overview");

            Assert.StartsWith("# Letting an AI agent drive OpenCAD2D (MCP)", overview);
            Assert.DoesNotContain("## Registering it", overview);
            Assert.Equal(await HelpAsync(harness, "safety"), await HelpAsync(harness, " Safety "));
        }

        [Fact]
        public async Task Help_with_an_unknown_topic_is_refused_and_lists_the_topics()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            string refusal = await harness.FailAsync("help", ("topic", "no-such-topic"));

            Assert.Contains("no topic 'no-such-topic'", refusal);
            foreach (GuideTopic topic in McpGuide.Topics)
            {
                Assert.Contains(topic.Id, refusal);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public async Task Help_works_with_no_drawing_open_on_a_read_only_server_and_attached_to_no_app(
            bool readOnly,
            bool attach
        )
        {
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions
                {
                    ReadOnly = readOnly,
                    Attach = attach,
                    RemoteFolder = attach ? TestFolder.Make("help-noapp") : null,
                }
            );

            Assert.Contains("registering-it", await HelpAsync(harness));
            Assert.StartsWith("## Safety\n", await HelpAsync(harness, "safety"));
        }

        [Fact]
        public async Task Help_is_marked_read_only_and_the_instructions_point_at_it()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            McpClientTool help = (await harness.Client.ListToolsAsync()).Single(t => t.Name == "help");

            Assert.True(help.ProtocolTool.Annotations.ReadOnlyHint);
            Assert.Contains("call help", harness.Client.ServerInstructions);
            Assert.Contains("opencad2d://guide", harness.Client.ServerInstructions);
        }

        [Fact]
        public async Task The_resources_list_has_the_guide_and_one_for_each_topic()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { ReadOnly = true });

            IList<McpClientResource> resources = await harness.Client.ListResourcesAsync();

            Assert.Equal(
                new[] { "opencad2d://guide" }.Concat(McpGuide.Topics.Select(t => "opencad2d://guide/" + t.Id)).ToList(),
                resources.Select(r => r.Uri).ToList()
            );
            Assert.All(resources, r => Assert.Equal("text/markdown", r.MimeType));
        }

        [Fact]
        public async Task Reading_a_resource_gives_its_markdown()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            ReadResourceResult whole = await harness.Client.ReadResourceAsync("opencad2d://guide");
            ReadResourceResult safety = await harness.Client.ReadResourceAsync("opencad2d://guide/safety");
            ReadResourceResult overview = await harness.Client.ReadResourceAsync("opencad2d://guide/overview");

            var wholeText = Assert.IsType<TextResourceContents>(Assert.Single(whole.Contents));
            Assert.Equal("text/markdown", wholeText.MimeType);
            Assert.Equal(McpGuide.Text, wholeText.Text);
            Assert.Equal(
                McpGuide.Find("safety").Markdown,
                Assert.IsType<TextResourceContents>(Assert.Single(safety.Contents)).Text
            );
            Assert.Equal(
                McpGuide.Find("overview").Markdown,
                Assert.IsType<TextResourceContents>(Assert.Single(overview.Contents)).Text
            );
        }

        [Fact]
        public async Task Reading_an_unknown_resource_is_refused_as_not_found_and_names_the_uri()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            McpProtocolException refused = await Assert.ThrowsAsync<McpProtocolException>(() =>
                harness.Client.ReadResourceAsync("opencad2d://guide/no-such-topic").AsTask()
            );

            Assert.Equal(McpErrorCode.ResourceNotFound, refused.ErrorCode);
            Assert.Contains("opencad2d://guide/no-such-topic", refused.Message);
        }

        [Fact]
        public void Two_headings_that_are_equal_get_ids_that_end_in_1_and_2_as_the_web_page_anchors_do()
        {
            IReadOnlyList<GuideTopic> topics = McpGuide.Split(
                Lines(
                    "# Title",
                    "",
                    "intro",
                    "",
                    "## Same",
                    "",
                    "one",
                    "",
                    "## Other",
                    "",
                    "two",
                    "",
                    "## Same",
                    "",
                    "three",
                    "",
                    "## Same",
                    "",
                    "four"
                )
            );

            Assert.Equal(new[] { "overview", "same", "other", "same-1", "same-2" }, topics.Select(t => t.Id).ToArray());
            Assert.Equal(Lines("## Same", "", "three"), topics[3].Markdown);
        }

        [Fact]
        public void A_heading_line_inside_a_fenced_block_is_no_heading_and_only_the_same_fence_closes_it()
        {
            IReadOnlyList<GuideTopic> topics = McpGuide.Split(
                Lines(
                    "# Title",
                    "",
                    "## One",
                    "",
                    "  ```",
                    "## not a heading",
                    "  ```",
                    "",
                    "~~~",
                    "```",
                    "## still inside",
                    "~~~",
                    "",
                    "## Two"
                )
            );

            Assert.Equal(new[] { "overview", "one", "two" }, topics.Select(t => t.Id).ToArray());
            Assert.Contains("## still inside", topics[1].Markdown);
            Assert.Contains("## not a heading", topics[1].Markdown);
        }

        private static string Lines(params string[] lines) => string.Join("\n", lines);

        [Fact]
        public void The_readme_beside_the_exe_names_the_five_arguments_the_help_tool_and_the_guide_link()
        {
            string beside = Path.Combine(AppContext.BaseDirectory, "OpenCAD2D.Mcp.Readme.md");
            Assert.True(
                File.Exists(beside),
                "OpenCAD2D.Mcp.Readme.md is not in the output of OpenCAD2D.Mcp: " + beside
            );

            string source = Path.Combine(FolderOfSolution(), "src", "OpenCAD2D.Mcp", "OpenCAD2D.Mcp.Readme.md");
            string readme = File.ReadAllText(source).Replace("\r\n", "\n");

            Assert.Equal(readme, File.ReadAllText(beside).Replace("\r\n", "\n"));
            List<string> blocks = JsonBlocks(readme);
            Assert.Equal(2, blocks.Count);
            foreach (string block in blocks)
            {
                using JsonDocument document = JsonDocument.Parse(block);
                JsonElement server = document.RootElement.GetProperty("mcpServers").GetProperty("opencad2d");
                Assert.EndsWith("OpenCAD2D.Mcp.exe", server.GetProperty("command").GetString());
                Assert.StartsWith("--", server.GetProperty("args")[0].GetString());
            }
            foreach (string argument in new[] { "--file", "--attach", "--pid", "--allow-scripts", "--read-only" })
            {
                Assert.Contains("`" + argument, readme);
            }
            Assert.Contains("https://nguyenthanguth.github.io/opencad2d/guides/presenter/mcp.html", readme);
            Assert.Contains("opencad2d://guide", readme);
            Assert.Contains("help", readme);
            Assert.Contains("OpenCAD2D.Mcp.exe", readme);
            Assert.True(readme.Split('\n').Length < 80, "OpenCAD2D.Mcp.Readme.md is meant to stay under 80 lines.");
        }
    }
}
