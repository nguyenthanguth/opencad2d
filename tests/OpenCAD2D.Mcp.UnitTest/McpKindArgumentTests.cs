using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The table describe_kinds gives is written by hand: this test holds it to the tools it names both ways, so that a
    /// renamed, dropped, or newly added argument or <c>add_*</c> tool cannot leave the table out of step.
    /// </summary>
    public class McpKindArgumentTests
    {
        private static async Task<(
            List<string> Wrong,
            List<string> Missing,
            int CheckedKinds
        )> AuditKindArgumentsAsync()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            JsonNode kinds = await harness.CallAsync("describe_kinds");
            var tools = (await harness.Client.ListToolsAsync()).ToDictionary(t => t.Name, StringComparer.Ordinal);
            int checkedKinds = 0;
            var wrong = new List<string>();
            var missing = new List<string>();
            var writtenTools = new HashSet<string>(StringComparer.Ordinal);

            foreach (JsonNode row in kinds.AsArray())
            {
                string written = (string)row["written"];

                if (written == null)
                {
                    continue;
                }

                string[] names = written.Split(',').Select(n => n.Trim()).ToArray();
                var known = new HashSet<string>(StringComparer.Ordinal);

                foreach (string name in names)
                {
                    writtenTools.Add(name);
                    Assert.True(
                        tools.ContainsKey(name),
                        (string)row["kind"] + " is written by " + name + ", not a tool."
                    );

                    foreach (
                        JsonProperty property in tools[name].JsonSchema.GetProperty("properties").EnumerateObject()
                    )
                    {
                        known.Add(property.Name);
                    }
                }

                if (row["arguments"] == null)
                {
                    continue;
                }

                var listed = row["arguments"].AsArray().Select(a => (string)a).ToHashSet(StringComparer.Ordinal);

                foreach (string argument in listed.Where(a => !known.Contains(a)))
                {
                    wrong.Add(
                        (string)row["kind"] + " names the argument " + argument + " which " + written + " has not."
                    );
                }

                foreach (string property in known.Where(p => !listed.Contains(p)))
                {
                    missing.Add((string)row["kind"] + " misses the argument " + property + " of " + written + ".");
                }

                checkedKinds++;
            }

            foreach (
                string addTool in tools
                    .Keys.Where(n => n.StartsWith("add_", StringComparison.Ordinal))
                    .OrderBy(n => n, StringComparer.Ordinal)
            )
            {
                if (!writtenTools.Contains(addTool))
                {
                    missing.Add("describe_kinds does not name " + addTool + ".");
                }
            }

            return (wrong, missing, checkedKinds);
        }

        [Fact]
        public async Task The_arguments_describe_kinds_names_are_arguments_of_the_tools_that_write_the_kind()
        {
            (List<string> wrong, _, int checkedKinds) = await AuditKindArgumentsAsync();
            Assert.Empty(wrong);
            Assert.True(checkedKinds > 10);
        }

        [Fact]
        public async Task Every_add_tool_and_its_arguments_are_listed_by_describe_kinds()
        {
            (_, List<string> missing, _) = await AuditKindArgumentsAsync();
            Assert.Empty(missing);
        }
    }
}
