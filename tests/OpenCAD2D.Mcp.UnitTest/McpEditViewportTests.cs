using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// edit_viewport (N2): a viewport of a layout changed in place, as the Properties palette and the grips change it, in one
    /// undo step, in a drawing file and in a drawing of an app.
    /// </summary>
    public class McpEditViewportTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        private static void Near(double expected, double actual) => Assert.Equal(expected, actual, 3);

        private static DxfViewport Viewport(Bench bench, string layout, string handle) =>
            McpLayoutTests
                .Snapshot(bench)
                .Spaces.Single(s => string.Equals(s.Name, layout, StringComparison.OrdinalIgnoreCase))
                .Block.OfType<DxfViewport>()
                .Single(v => !v.IsErased && string.Equals(v.Handle, handle, StringComparison.OrdinalIgnoreCase));

        /// <summary>A sheet with one viewport 200 by 140 at 1:10, its frame [10, 10, 210, 150], showing model space about (500, 300).</summary>
        private static async Task<string> Sheet(Bench bench)
        {
            await bench.Call("add_layer", ("name", "Notes"));
            await bench.Call("add_layer", ("name", "Dims"));
            await bench.Add("add_rectangle", ("corner1", new[] { 0.0, 0.0 }), ("corner2", new[] { 1000.0, 600.0 }));
            await bench.Call("create_layout", ("name", "S1"), ("paper", "ISO A3"));
            await bench.Call("create_layout", ("name", "S2"), ("paper", "ISO A3"));
            JsonNode made = await bench.Call(
                "add_viewport",
                ("layout", "S1"),
                ("frame", new[] { 10.0, 10.0, 210.0, 150.0 }),
                ("scale", 10.0),
                ("center", new[] { 500.0, 300.0 })
            );
            return (string)made["handles"][0];
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_frame_moves_and_resizes_the_viewport_and_keeps_the_scale_and_the_model_still_on_the_sheet_in_one_undo_step(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            string handle = await Sheet(bench);

            JsonNode answer = await bench.Call(
                "edit_viewport",
                ("handle", handle),
                ("frame", new[] { 20.0, 30.0, 120.0, 100.0 })
            );

            Assert.Equal(1, (int)answer["changed"]);
            DxfViewport v = Viewport(bench, "S1", handle);
            Near(70.0, v.CenterPoint.X);
            Near(65.0, v.CenterPoint.Y);
            Near(100.0, v.Width);
            Near(70.0, v.Height);
            Near(0.1, v.CustomScale);

            // The model stands still on the sheet: its point (500, 300) was at (110, 80) and is there still, so the view's centre
            // moved by the step of the frame's centre, (-40, -15) of the sheet, over the scale.
            Near(100.0, v.ViewCenter.X);
            Near(150.0, v.ViewCenter.Y);
            Near(110.0, OnSheet(v, 500.0, 300.0).X);
            Near(80.0, OnSheet(v, 500.0, 300.0).Y);

            // The corners may be given in either order.
            await bench.Call("edit_viewport", ("handle", handle), ("frame", new[] { 120.0, 100.0, 20.0, 30.0 }));
            Near(100.0, Viewport(bench, "S1", handle).Width);

            // One undo step each: the first call's frame is back after one undo of the second, and the first one after two.
            await bench.Call("undo");
            v = Viewport(bench, "S1", handle);
            Near(70.0, v.CenterPoint.X);
            await bench.Call("undo");
            v = Viewport(bench, "S1", handle);
            Near(110.0, v.CenterPoint.X);
            Near(80.0, v.CenterPoint.Y);
            Near(200.0, v.Width);
            Near(140.0, v.Height);
            Near(0.1, v.CustomScale);
        }

        /// <summary>Where a point of model space is on the sheet through a viewport at its scale, untwisted.</summary>
        private static (double X, double Y) OnSheet(DxfViewport v, double x, double y) =>
            (
                v.CenterPoint.X + (x - v.ViewCenter.X) * v.CustomScale,
                v.CenterPoint.Y + (y - v.ViewCenter.Y) * v.CustomScale
            );

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Trimming_an_edge_leaves_the_model_where_it_was_on_the_sheet_and_center_and_scale_given_win(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            string handle = await Sheet(bench);

            // The right edge from 210 to 190: what showed at the left of the viewport shows there still.
            await bench.Call("edit_viewport", ("handle", handle), ("frame", new[] { 10.0, 10.0, 190.0, 150.0 }));
            DxfViewport v = Viewport(bench, "S1", handle);
            Near(180.0, v.Width);
            Near(140.0, v.Height);
            Near(0.1, v.CustomScale);
            Near(110.0, OnSheet(v, 500.0, 300.0).X);
            Near(80.0, OnSheet(v, 500.0, 300.0).Y);
            Near(400.0, v.ViewCenter.X);
            Near(300.0, v.ViewCenter.Y);

            // A centre given with the frame wins: the frame's middle shows model (500, 300).
            await bench.Call(
                "edit_viewport",
                ("handle", handle),
                ("frame", new[] { 10.0, 10.0, 110.0, 80.0 }),
                ("center", new[] { 500.0, 300.0 })
            );
            v = Viewport(bench, "S1", handle);
            Near(500.0, v.ViewCenter.X);
            Near(300.0, v.ViewCenter.Y);
            Near(60.0, OnSheet(v, 500.0, 300.0).X);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task The_view_centre_and_scale_change_with_center_and_scale_and_the_frame_stays(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string handle = await Sheet(bench);

            await bench.Call("edit_viewport", ("handle", handle), ("center", new[] { 100.0, 50.0 }));
            DxfViewport v = Viewport(bench, "S1", handle);
            Near(100.0, v.ViewCenter.X);
            Near(50.0, v.ViewCenter.Y);
            Near(0.1, v.CustomScale);
            Near(200.0, v.Width);

            // A frame and a scale together: the view the scale asks for is of the new frame.
            await bench.Call(
                "edit_viewport",
                ("handle", handle),
                ("frame", new[] { 10.0, 10.0, 110.0, 80.0 }),
                ("scale", 20.0)
            );
            v = Viewport(bench, "S1", handle);
            Near(100.0, v.Width);
            Near(0.05, v.CustomScale);
            Near(-400.0, v.ViewCenter.X);
            Near(-300.0, v.ViewCenter.Y);
            await bench.Call("undo");
            Near(200.0, Viewport(bench, "S1", handle).Width);
            Near(0.1, Viewport(bench, "S1", handle).CustomScale);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Layers_are_frozen_and_thawed_in_this_viewport_alone_in_the_same_step(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string handle = await Sheet(bench);
            JsonNode other = await bench.Call(
                "add_viewport",
                ("layout", "S2"),
                ("frame", new[] { 10.0, 10.0, 100.0, 100.0 }),
                ("scale", 10.0)
            );

            await bench.Call("edit_viewport", ("handle", handle), ("freeze_layers", new[] { "Notes", "dims" }));
            Assert.Equal(
                new[] { "Dims", "Notes" },
                Viewport(bench, "S1", handle).GetFrozenLayers().Select(l => l.Name).OrderBy(n => n).ToArray()
            );
            Assert.Empty(Viewport(bench, "S2", (string)other["handles"][0]).GetFrozenLayers());

            await bench.Call(
                "edit_viewport",
                ("handle", handle),
                ("thaw_layers", new[] { "Notes" }),
                ("frame", new[] { 10.0, 10.0, 60.0, 60.0 })
            );
            Assert.Equal(
                new[] { "Dims" },
                Viewport(bench, "S1", handle).GetFrozenLayers().Select(l => l.Name).ToArray()
            );
            Near(50.0, Viewport(bench, "S1", handle).Width);

            // The thaw and the frame are one step.
            await bench.Call("undo");
            Near(200.0, Viewport(bench, "S1", handle).Width);
            Assert.Equal(
                new[] { "Dims", "Notes" },
                Viewport(bench, "S1", handle).GetFrozenLayers().Select(l => l.Name).OrderBy(n => n).ToArray()
            );
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_locked_viewport_keeps_its_view_unless_locked_false_comes_with_the_change_and_its_frame_may_change(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            string handle = await Sheet(bench);

            await bench.Call("edit_viewport", ("handle", handle), ("locked", true));
            Assert.True(Viewport(bench, "S1", handle).Locked);

            // The view (centre or scale) is refused, and a refused call changes nothing, its frame included.
            string refused = await bench.Fail(
                "edit_viewport",
                ("handle", handle),
                ("frame", new[] { 10.0, 10.0, 60.0, 60.0 }),
                ("scale", 20.0)
            );
            Assert.Contains("locked", refused);
            Assert.Contains(
                "locked",
                await bench.Fail("edit_viewport", ("handle", handle), ("center", new[] { 1.0, 2.0 }))
            );
            Assert.Contains(
                "locked",
                await bench.Fail("edit_viewport", ("handle", handle), ("scale", 20.0), ("locked", true))
            );
            DxfViewport v = Viewport(bench, "S1", handle);
            Near(200.0, v.Width);
            Near(0.1, v.CustomScale);

            // The frame of a locked viewport may be stretched, as AutoCAD lets it: the scale stays, the viewport stays locked.
            await bench.Call("edit_viewport", ("handle", handle), ("frame", new[] { 10.0, 10.0, 110.0, 80.0 }));
            v = Viewport(bench, "S1", handle);
            Near(100.0, v.Width);
            Near(0.1, v.CustomScale);
            Assert.True(v.Locked);

            // locked false in the same call unlocks first, then the view changes; the viewport stays unlocked.
            await bench.Call("edit_viewport", ("handle", handle), ("scale", 20.0), ("locked", false));
            v = Viewport(bench, "S1", handle);
            Near(0.05, v.CustomScale);
            Assert.False(v.Locked);

            // locked true with a view change: the view changes, then the viewport is locked.
            await bench.Call(
                "edit_viewport",
                ("handle", handle),
                ("scale", 10.0),
                ("center", new[] { 200.0, 100.0 }),
                ("locked", true)
            );
            v = Viewport(bench, "S1", handle);
            Near(0.1, v.CustomScale);
            Near(200.0, v.ViewCenter.X);
            Assert.True(v.Locked);

            // The whole of it is one step: undo takes the scale, the centre and the lock back.
            await bench.Call("undo");
            v = Viewport(bench, "S1", handle);
            Near(0.05, v.CustomScale);
            Assert.False(v.Locked);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_handle_that_is_not_a_viewport_or_a_viewport_of_another_layout_is_refused(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string handle = await Sheet(bench);
            string line = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 }));

            Assert.Contains(
                "not a viewport",
                await bench.Fail("edit_viewport", ("handle", line), ("frame", new[] { 0.0, 0.0, 10.0, 10.0 }))
            );
            Assert.Contains(
                "FFFFF",
                await bench.Fail("edit_viewport", ("handle", "FFFFF"), ("frame", new[] { 0.0, 0.0, 10.0, 10.0 }))
            );
            Assert.Contains(
                "S2",
                await bench.Fail("edit_viewport", ("handle", handle), ("layout", "S2"), ("locked", true))
            );

            await bench.Call("edit_viewport", ("handle", handle), ("layout", "s1"), ("locked", true));
            Assert.True(Viewport(bench, "S1", handle).Locked);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_call_that_asks_nothing_or_something_wrong_is_refused_in_words_and_changes_nothing(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            string handle = await Sheet(bench);

            Assert.Contains("Give", await bench.Fail("edit_viewport", ("handle", handle)));
            Assert.Contains(
                "four numbers",
                await bench.Fail("edit_viewport", ("handle", handle), ("frame", new[] { 0.0, 0.0, 10.0 }))
            );
            Assert.Contains(
                "width and a height",
                await bench.Fail("edit_viewport", ("handle", handle), ("frame", new[] { 5.0, 5.0, 5.0, 50.0 }))
            );
            Assert.Contains("scale", await bench.Fail("edit_viewport", ("handle", handle), ("scale", 0.0)));
            Assert.Contains("[x, y]", await bench.Fail("edit_viewport", ("handle", handle), ("center", new[] { 5.0 })));
            Assert.Contains(
                "Nope",
                await bench.Fail("edit_viewport", ("handle", handle), ("freeze_layers", new[] { "Nope" }))
            );
            Assert.Contains(
                "Notes",
                await bench.Fail(
                    "edit_viewport",
                    ("handle", handle),
                    ("freeze_layers", new[] { "Notes" }),
                    ("thaw_layers", new[] { "notes" })
                )
            );
            Near(200.0, Viewport(bench, "S1", handle).Width);
            Assert.Empty(Viewport(bench, "S1", handle).GetFrozenLayers());
        }

        [Fact]
        public async Task A_read_only_server_refuses_edit_viewport()
        {
            await using Bench bench = await Bench.Start("file", readOnly: true);

            Assert.Contains(
                "--read-only",
                await bench.Fail("edit_viewport", ("handle", "1"), ("frame", new[] { 0.0, 0.0, 10.0, 10.0 }))
            );
        }
    }
}
