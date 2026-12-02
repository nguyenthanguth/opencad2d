using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The <c>copy</c> tool, and the other tools that type a command and pick objects, in a drawing with an object the user has
    /// selected: the typed command takes that selection ("1 found") before the tool's handles, so COPY waited at the base point
    /// and refused the handles. <c>copy</c> now goes through the app's edit API, and a tool that types a command asks it to start
    /// with no selection implied.
    /// </summary>
    public class McpCopySelectionTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        public static IEnumerable<object[]> CountsAndCopyModes =>
            new[] { new object[] { 1, 0 }, new object[] { 3, 0 }, new object[] { 1, 1 }, new object[] { 3, 1 } };

        private static string[] Strings(JsonNode array) => array.AsArray().Select(n => (string)n).ToArray();

        /// <summary>Adds four lines, line i from (0, 10 i) to (50, 10 i), and gives their handles.</summary>
        private static async Task<string[]> FourLines(Bench bench)
        {
            var lines = new List<string>();

            for (int i = 0; i < 4; i++)
            {
                lines.Add(
                    await bench.Add("add_line", ("start", new[] { 0.0, 10.0 * i }), ("end", new[] { 50.0, 10.0 * i }))
                );
            }

            return lines.ToArray();
        }

        private static CadRemoteDocument AppDocument(Bench bench) =>
            ((RemoteBackend)bench.Harness.Session.Backend).Document;

        /// <summary>Sets COPYMODE the way a user does, by typing it.</summary>
        private static void SetCopyMode(Bench bench, int mode) =>
            ((IDrawingEditing)bench.Harness.Session.Backend).Run(
                new CommandScript().Word("COPYMODE").Word(mode.ToString())
            );

        private static string[] SelectedInApp(Bench bench)
        {
            CadRemoteDocument document = AppDocument(bench);
            return document.GetSelectedObjects().Select(document.HandleOf).ToArray();
        }

        [Theory]
        [MemberData(nameof(CountsAndCopyModes))]
        public async Task Copy_in_an_app_takes_the_handles_it_is_given_while_the_user_has_another_object_selected(
            int count,
            int copyMode
        )
        {
            await using Bench bench = await Bench.Start("app");
            string[] lines = await FourLines(bench);
            SetCopyMode(bench, copyMode);
            AppDocument(bench).Select(new[] { lines[3] });

            JsonNode copied = await bench.Call(
                "copy",
                ("handles", lines.Take(count).ToArray()),
                ("displacements", new[] { new[] { 0.0, 100.0 } })
            );

            string[] created = Strings(copied["created"]);
            Assert.Equal(count, created.Length);
            Assert.Empty(created.Intersect(lines, StringComparer.OrdinalIgnoreCase));
            Assert.Empty(copied["erased"].AsArray());
            Assert.Empty(copied["changed"].AsArray());
            JsonNode[] now = await bench.Entities("LINE");
            Assert.Equal(4 + count, now.Length);

            for (int i = 0; i < count; i++)
            {
                double[] copy = Bench.LineEnds(now.Single(l => (string)l["handle"] == created[i]));
                Assert.Equal(10.0 * i + 100.0, copy[1], 3);
                Assert.Equal(50.0, copy[2], 3);
            }

            // The user's selection is still the one object, and the tool wrote nothing on the command line.
            Assert.Equal(new[] { lines[3] }, SelectedInApp(bench));
            Assert.False(AppDocument(bench).GetHistory(1).IsRunning);

            await bench.Call("undo");
            Assert.Equal(4, await bench.Count("LINE"));
            Assert.Equal(new[] { lines[3] }, SelectedInApp(bench));
        }

        [Theory]
        [MemberData(nameof(CountsAndCopyModes))]
        public async Task Copy_in_a_file_gives_the_same_copies_whatever_COPYMODE_is(int count, int copyMode)
        {
            await using Bench bench = await Bench.Start("file");
            string[] lines = await FourLines(bench);
            SetCopyMode(bench, copyMode);

            JsonNode copied = await bench.Call(
                "copy",
                ("handles", lines.Take(count).ToArray()),
                ("displacements", new[] { new[] { 0.0, 100.0 } })
            );

            string[] created = Strings(copied["created"]);
            Assert.Equal(count, created.Length);
            Assert.Equal(4 + count, await bench.Count("LINE"));
            await bench.Call("undo");
            Assert.Equal(4, await bench.Count("LINE"));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Copy_with_two_displacements_makes_two_copies_of_each_object_in_one_undo_step(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string[] lines = await FourLines(bench);

            JsonNode copied = await bench.Call(
                "copy",
                ("handles", new[] { lines[0], lines[1] }),
                ("displacements", new[] { new[] { 0.0, 100.0 }, new[] { 0.0, 200.0 } })
            );

            // The copies are in the order of the displacements, then of the objects.
            string[] created = Strings(copied["created"]);
            Assert.Equal(4, created.Length);
            JsonNode[] now = await bench.Entities("LINE");
            Assert.Equal(8, now.Length);
            double[] heights = created
                .Select(h => Bench.LineEnds(now.Single(l => (string)l["handle"] == h))[1])
                .ToArray();
            Assert.Equal(new[] { 100.0, 110.0, 200.0, 210.0 }, heights.Select(y => Math.Round(y, 3)).ToArray());

            await bench.Call("undo");
            Assert.Equal(4, await bench.Count("LINE"));
        }

        [Fact]
        public async Task Mirror_in_an_app_takes_its_handles_while_the_user_has_another_object_selected()
        {
            await using Bench bench = await Bench.Start("app");
            string[] lines = await FourLines(bench);
            AppDocument(bench).Select(new[] { lines[3] });

            JsonNode mirrored = await bench.Call(
                "mirror",
                ("handles", new[] { lines[0], lines[1] }),
                ("line_start", new[] { 0.0, 0.0 }),
                ("line_end", new[] { 0.0, 100.0 })
            );

            Assert.Equal(2, mirrored["created"].AsArray().Count);
            Assert.Equal(6, await bench.Count("LINE"));
            Assert.Equal(new[] { lines[3] }, SelectedInApp(bench));
        }

        [Fact]
        public async Task Explode_and_erase_by_typing_in_an_app_leave_the_users_selection_alone()
        {
            await using Bench bench = await Bench.Start("app");
            string[] lines = await FourLines(bench);
            string rectangle = await bench.Add(
                "add_rectangle",
                ("corner1", new[] { 100.0, 0.0 }),
                ("corner2", new[] { 150.0, 20.0 })
            );
            AppDocument(bench).Select(new[] { lines[3] });

            JsonNode exploded = await bench.Call("explode", ("handles", new[] { rectangle }));

            Assert.Equal(4, exploded["created"].AsArray().Count);
            Assert.Equal(new[] { rectangle }, Strings(exploded["erased"]));
            Assert.Equal(new[] { lines[3] }, SelectedInApp(bench));
        }

        [Fact]
        public async Task An_app_that_announced_no_ignoreSelection_is_not_typed_to_while_the_user_has_a_selection()
        {
            await using Bench bench = await Bench.Start("app");
            string[] lines = await FourLines(bench);
            AppDocument(bench).Select(new[] { lines[3] });

            // The same drawing, asked as an app of an older version is: it announces no feature.
            var old = new RemoteBackend(AppDocument(bench)) { HasFeature = feature => false };
            CommandScript script = new CommandScript().Word("ERASE").Pick(new[] { lines[0] }).Enter();

            int typed = AppDocument(bench).GetHistory(1).Total;
            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => old.Run(script));

            Assert.Contains("Deselect the objects selected in the app (Esc), or update the app.", refused.Message);
            Assert.Equal(4, await bench.Count("LINE"));
            Assert.Equal(typed, AppDocument(bench).GetHistory(1).Total);
            Assert.Equal(new[] { lines[3] }, SelectedInApp(bench));

            // With nothing selected it types as the earlier versions did.
            AppDocument(bench).Select(Array.Empty<string>());
            old.Run(script);
            Assert.Equal(3, await bench.Count("LINE"));
        }

        [Fact]
        public async Task An_app_that_announced_ignoreSelection_is_typed_to_and_keeps_the_users_selection()
        {
            await using Bench bench = await Bench.Start("app");
            string[] lines = await FourLines(bench);
            AppDocument(bench).Select(new[] { lines[3] });
            var announced = new RemoteBackend(AppDocument(bench))
            {
                HasFeature = feature => feature == "ignoreSelection",
            };

            announced.Run(new CommandScript().Word("ERASE").Pick(new[] { lines[0] }).Enter());

            Assert.Equal(3, await bench.Count("LINE"));
            Assert.Equal(new[] { lines[3] }, SelectedInApp(bench));
        }
    }
}
