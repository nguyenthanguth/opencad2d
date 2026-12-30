using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Layers shown again after they were hidden (LAYERP after LAYISO) take the items of the display list made before they
    /// were hidden, and the list is the one a REGEN makes, item for item, whatever was done in between.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class DisplayLayersShownAgainTests
    {
        private const int Layers = 8;

        private static string Name(int layer) => "L" + layer.ToString(CultureInfo.InvariantCulture);

        // Blocks with entities on several layers and on layer 0, one nested, and references to them among lines and circles.
        private static string Drawing(int seed)
        {
            var random = new Random(seed);
            string layers = string.Concat(Enumerable.Range(1, Layers).Select(i => TestDrawings.Layer(Name(i), i)));
            string Any() => random.Next(5) == 0 ? "0" : Name(1 + random.Next(Layers));
            string blocks =
                TestDrawings.Block(
                    "PART",
                    TestDrawings.Line(0, 0, 10, 0, Any()),
                    TestDrawings.Circle(5, 5, 3, Any()),
                    TestDrawings.Line(0, 0, 0, 8, "0")
                )
                + TestDrawings.Block(
                    "OUTER",
                    TestDrawings.Insert("PART", 1, 1, 1.0, 0.0, Any()),
                    TestDrawings.Line(0, 0, 20, 20, Any())
                );
            var entities = new List<string>();

            for (int i = 0; i < 30; i++)
            {
                string handle = (0x100 + i).ToString("X", CultureInfo.InvariantCulture);
                double x = random.Next(200);
                double y = random.Next(200);

                switch (random.Next(4))
                {
                    case 0:
                        entities.Add(
                            TestDrawings.Line(x, y, x + 15, y + 5, Name(1 + random.Next(Layers)), handle: handle)
                        );
                        break;
                    case 1:
                        entities.Add(TestDrawings.Circle(x, y, 4, Name(1 + random.Next(Layers)), handle: handle));
                        break;
                    default:
                        string block = random.Next(2) == 0 ? "PART" : "OUTER";
                        entities.Add(TestDrawings.Insert(block, x, y, 1.0, 0.0, Any(), handle: handle));
                        break;
                }
            }

            var stream = new MemoryStream();
            TestDrawings.Drawing(layers, blocks, entities.ToArray()).Save(stream);
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        private static CadDocument Open(string text) =>
            CadDocument.Open(new MemoryStream(new UTF8Encoding(false).GetBytes(text)), "layers.dxf");

        // The list a REGEN would make, made beside the document's own, which a REGEN would drop with what it keeps.
        private static DisplayList2 Fresh(CadDocument document, CadSpace space)
        {
            var builder = new DisplayBuilder(document.Database, document);

            if (!space.IsModel)
            {
                builder.UseModel(builder.Build(document.ModelSpace.Block, true));
            }

            return builder.Build(space.Block, space.IsModel);
        }

        private static void AssertSameAsFresh(CadDocument document, CadSpace space, string step)
        {
            DisplayList2 got = document.GetDisplay(space);
            DisplayList2 want = Fresh(document, space);
            List<string> expected = DisplayPatchTests.Describe(want);
            List<string> actual = DisplayPatchTests.Describe(got);

            for (int i = 0; i < Math.Max(expected.Count, actual.Count); i++)
            {
                string left = i < expected.Count ? expected[i] : "(nothing)";
                string right = i < actual.Count ? actual[i] : "(nothing)";

                if (!string.Equals(left, right, StringComparison.Ordinal))
                {
                    Assert.Fail(step + ": line " + i + "\n  kept  " + right + "\n  fresh " + left);
                }
            }

            PickIndex index = document.GetPickIndex(space);
            var other = new PickIndex(want) { ByDrawOrder = index.ByDrawOrder };
            DisplayBox box = want.Bounds;

            if (box.IsEmpty)
            {
                return;
            }

            Assert.Equal(other.Crossing(box), index.Crossing(box));

            for (int i = 0; i < want.Count; i += Math.Max(1, want.Count / 8))
            {
                DisplayBox item = want.Items[i].Bounds;
                double x = (item.MinX + item.MaxX) / 2.0;
                double y = item.MinY;
                Assert.Equal(other.Pick(x, y, 1.0), index.Pick(x, y, 1.0));
                Assert.Equal(other.Window(item), index.Window(item));
            }
        }

        private static string[] ModelHandles(CadDocument document) =>
            document.ModelSpace.Block.Select(e => e.Handle).Where(h => h != null).ToArray();

        private static string Isolate(CadDocument document, CadCommandSession session, Random random)
        {
            string[] handles = ModelHandles(document);
            string handle = handles[random.Next(handles.Length)];
            Run(session, "LAYISO", new[] { handle }, Enter);
            return "LAYISO " + handle;
        }

        private static string Step(CadDocument document, CadCommandSession session, Random random, ref int renamed)
        {
            string layer = Name(1 + random.Next(Layers));
            bool there = document.Database.LayerTable.Has(layer);
            string[] handles = ModelHandles(document);
            CadSpace space = document.CurrentSpace;
            int what = random.Next(24);

            if (!space.IsModel && what >= 3 && what <= 5)
            {
                DxfViewport viewport = CadViewportLayerEditor.LayoutViewports(document).FirstOrDefault();

                if (viewport != null && there)
                {
                    string[] on = { viewport.Handle };

                    if (what == 3)
                    {
                        CadViewportLayerEditor.SetFrozen(document, on, new[] { layer }, random.Next(2) == 0);
                        return "VPLAYER freeze " + layer;
                    }

                    CadViewportLayerEditor.SetColor(
                        document,
                        viewport.Handle,
                        layer,
                        DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + random.Next(7)))
                    );
                    return "VPLAYER colour " + layer;
                }
            }

            switch (what)
            {
                case 0:
                case 1:
                    CadLayerEditor.SetOn(document, layer, random.Next(2) == 0);
                    return "on/off " + layer;
                case 2:
                    CadLayerEditor.SetFrozen(document, layer, random.Next(2) == 0);
                    return "freeze " + layer;
                case 3:
                    CadLayerEditor.SetLocked(document, layer, random.Next(2) == 0);
                    return "lock " + layer;
                case 4:
                    CadLayerEditor.SetColor(document, layer, 1 + random.Next(7));
                    return "colour " + layer;
                case 5:
                    string next = random.Next(2) == 0 ? "R" + renamed++ : Name(1 + random.Next(Layers));
                    CadLayerEditor.Rename(document, layer, next);
                    CadLayerEditor.Rename(document, "R" + random.Next(Math.Max(1, renamed)), layer);
                    return "rename " + layer;
                case 6:
                case 7:
                case 8:
                    return handles.Length == 0 ? "nothing" : Isolate(document, session, random);
                case 9:
                case 10:
                case 11:
                    Run(session, "LAYERP");
                    return "LAYERP";
                case 12:
                    Run(session, "LAYUNISO");
                    return "LAYUNISO";
                case 13:
                    Run(session, random.Next(2) == 0 ? "LAYON" : "LAYTHW");
                    return "LAYON/LAYTHW";
                case 14:
                    document.Undo();
                    return "U";
                case 15:
                    document.Redo();
                    return "REDO";
                case 16:
                    Run(session, "LINE", P(random.Next(200), random.Next(200)), P(random.Next(200), 0), Enter);
                    return "LINE";
                case 17:
                    if (handles.Length > 0 && space.IsModel)
                    {
                        Run(session, "ERASE", new[] { handles[random.Next(handles.Length)] }, Enter);
                    }

                    return "ERASE";
                case 18:
                    if (handles.Length > 0 && space.IsModel)
                    {
                        Run(session, "MOVE", new[] { handles[random.Next(handles.Length)] }, Enter, P(0, 0), P(3, 7));
                    }

                    return "MOVE";
                case 19:
                    if (handles.Length > 0 && space.IsModel)
                    {
                        Run(
                            session,
                            "CHPROP",
                            new[] { handles[random.Next(handles.Length)] },
                            Enter,
                            "LA",
                            layer,
                            Enter
                        );
                        session.Escape();
                    }

                    return "CHPROP " + layer;
                case 20:
                    if (handles.Length > 0 && space.IsModel)
                    {
                        Run(
                            session,
                            "-BLOCK",
                            "PART",
                            "Y",
                            P(0, 0),
                            new[] { handles[random.Next(handles.Length)] },
                            Enter
                        );
                        session.Escape();
                    }

                    return "-BLOCK PART";
                case 21:
                    CadSpace to = document.Spaces[random.Next(Math.Min(2, document.Spaces.Count))];
                    document.ShowSpace(to);
                    return "space " + to.Name;
                case 22:
                    if (handles.Length > 0 && space.IsModel)
                    {
                        Run(session, "DRAWORDER", new[] { handles[random.Next(handles.Length)] }, Enter);
                        Run(session, random.Next(2) == 0 ? "F" : "B");
                        session.Escape();
                    }

                    return "DRAWORDER";
                default:
                    CadLayerEditor.SetTransparency(document, layer, random.Next(2) * 50);
                    return "transparency " + layer;
            }
        }

        private static int Lives(int first, int count)
        {
            int kept = 0;

            for (int life = first; life < first + count; life++)
            {
                var random = new Random(life);
                CadDocument document = Open(Drawing(life));
                CadCommandSession session = Session(document);
                Run(session, "TILEMODE", "0");
                Run(session, "MVIEW", P(0, 0), P(200, 200));
                Run(session, "TILEMODE", "1");
                document.GetDisplay(document.ModelSpace);
                var done = new StringBuilder("life " + life + ":");
                int renamed = 0;

                for (int step = 0; step < 30; step++)
                {
                    done.Append(' ').Append(Step(document, session, random, ref renamed)).Append(';');
                    session.Escape();

                    // Some steps go by with nothing drawn, so that a list stays stale over several.
                    if (random.Next(3) != 0)
                    {
                        kept = Math.Max(kept, document.EarlierDisplayCount);
                        AssertSameAsFresh(document, document.CurrentSpace, done.ToString());
                    }
                }

                AssertSameAsFresh(document, document.ModelSpace, done.ToString());
            }

            return kept;
        }

        // Found by the random lives: what read a name was left out of the list, another layer, switched off, having taken it.
        [Fact]
        public void ALayerSwitchedOffTakingTheNameAShownOneHad_LeavesThatOnesEntitiesDrawn()
        {
            CadDocument document = Open(Drawing(7));
            CadLayerEditor.SetOn(document, "L2", false);
            document.GetDisplay(document.ModelSpace);

            Assert.True(CadLayerEditor.Rename(document, "L1", "R").Succeeded);
            Assert.True(CadLayerEditor.Rename(document, "L2", "L1").Succeeded);

            AssertSameAsFresh(document, document.ModelSpace, "names passed on");
        }

        // Two layers that look the same swap names while a third is off: only the names tell that their entities moved.
        [Fact]
        public void LayersThatLookTheSameSwappingNamesWhileOneIsOff_AreDrawnByTheirNewNames()
        {
            CadDocument document = Open(Drawing(7));
            CadLayerEditor.SetColor(document, "L2", 1);
            document.GetDisplay(document.ModelSpace);
            CadLayerEditor.SetOn(document, "L3", false);
            document.GetDisplay(document.ModelSpace);

            Assert.True(CadLayerEditor.Rename(document, "L1", "R").Succeeded);
            Assert.True(CadLayerEditor.Rename(document, "L2", "L1").Succeeded);
            Assert.True(CadLayerEditor.Rename(document, "R", "L2").Succeeded);
            CadLayerEditor.SetOn(document, "L3", true);

            AssertSameAsFresh(document, document.ModelSpace, "names swapped");
        }

        [Fact]
        public void RandomLives_DrawWhatARegenWouldDraw()
        {
            // Three lists a space are kept at most, and these lives have two or three spaces.
            Assert.InRange(Lives(1, 150), 2, 9);
        }

        private static CadDocument Isolated(out List<DisplayItem2> before)
        {
            CadDocument document = Open(Drawing(7));
            before = document.GetDisplay(document.ModelSpace).Items.ToList();
            string line = document.ModelSpace.Block.OfType<DxfLine>().First().Handle;
            Run(Session(document), "LAYISO", new[] { line }, Enter);
            Assert.True(document.GetDisplay(document.ModelSpace).Count < before.Count);
            return document;
        }

        private static void AssertSameItems(List<DisplayItem2> before, DisplayList2 after)
        {
            Assert.Equal(before.Count, after.Count);

            for (int i = 0; i < before.Count; i++)
            {
                Assert.Same(before[i], after.Items[i]);
            }
        }

        [Fact]
        public void LayerpAfterLayiso_TakesTheItemsDrawnBefore()
        {
            CadDocument document = Isolated(out List<DisplayItem2> before);

            Run(Session(document), "LAYERP");

            AssertSameItems(before, document.GetDisplay(document.ModelSpace));
        }

        [Fact]
        public void TheListALayisoHasJustKept_IsNotWeighedAgainstItself()
        {
            CadDocument document = Isolated(out List<DisplayItem2> _);

            // Weighing a list walks its runs and compares the looks of every layer, 3 ms for 38 000 runs: the list the
            // edit itself kept is the current one, and can be no nearer.
            Assert.Equal(1, document.EarlierDisplayCount);
            Assert.Equal(0, document.EarlierListsWeighed);

            Run(Session(document), "LAYERP");
            document.GetDisplay(document.ModelSpace);
            Assert.Equal(1, document.EarlierListsWeighed);
        }

        [Fact]
        public void Layuniso_ReadsItsStateWithoutTheLibraryIndexingEveryEntityOfTheDrawing()
        {
            CadDocument document = Isolated(out List<DisplayItem2> before);
            DxfDatabase database = document.Database;
            FieldInfo index = typeof(DxfDatabase).GetField("_entities", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(index);
            index.SetValue(database, null);

            // The state names its layers by handle: asked of the library, the first walks every block of the drawing, 450 ms
            // for 38 000 entities, which a LAYUNISO after a U paid.
            Run(Session(document), "LAYUNISO");

            Assert.Null(index.GetValue(database));
            AssertSameItems(before, document.GetDisplay(document.ModelSpace));
        }

        [Theory]
        [InlineData("LAYUNISO")]
        [InlineData("U")]
        [InlineData("LAYON")]
        public void EveryWayOfShowingAgain_TakesTheItemsDrawnBefore(string how)
        {
            CadDocument document = Isolated(out List<DisplayItem2> before);

            if (how == "U")
            {
                Assert.True(document.Undo());
            }
            else
            {
                Run(Session(document), how);
            }

            AssertSameItems(before, document.GetDisplay(document.ModelSpace));
        }

        [Fact]
        public void LayisoTwiceThenLayerpTwice_TakesTheItemsOfEachListBefore()
        {
            CadDocument document = Open(Drawing(7));
            List<DisplayItem2> first = document.GetDisplay(document.ModelSpace).Items.ToList();
            CadCommandSession session = Session(document);
            CadLayerEditor.SetOn(document, "L1", false);
            List<DisplayItem2> second = document.GetDisplay(document.ModelSpace).Items.ToList();
            CadLayerEditor.SetOn(document, "L2", false);
            document.GetDisplay(document.ModelSpace);

            Run(session, "LAYERP");
            AssertSameItems(second, document.GetDisplay(document.ModelSpace));
            Run(session, "LAYERP");
            AssertSameItems(first, document.GetDisplay(document.ModelSpace));
        }

        // A layer off before LAYISO is on after LAYON: the list from before LAYISO, which LAYON draws from, is still there for
        // the second LAYERP, which shows it again.
        [Fact]
        public void LayerpTwiceAfterLayon_TakesTheItemsDrawnBeforeLayiso()
        {
            CadDocument document = Open(Drawing(7));
            CadLayerEditor.SetOn(document, "L4", false);
            List<DisplayItem2> before = document.GetDisplay(document.ModelSpace).Items.ToList();
            CadCommandSession session = Session(document);
            string line = document.ModelSpace.Block.OfType<DxfLine>().First(l => l.Layer != "L4").Handle;
            Run(session, "LAYISO", new[] { line }, Enter);
            document.GetDisplay(document.ModelSpace);
            Run(session, "LAYON");
            document.GetDisplay(document.ModelSpace);

            Run(session, "LAYERP");
            document.GetDisplay(document.ModelSpace);
            Run(session, "LAYERP");

            AssertSameItems(before, document.GetDisplay(document.ModelSpace));
        }

        [Fact]
        public void ALayout_TakesTheItemsDrawnBeforeTheLayerWentOff_AndNotWhereAViewportColoursItOtherwise()
        {
            CadDocument document = Open(Drawing(7));
            CadCommandSession session = Session(document);
            Run(session, "TILEMODE", "0");
            Run(session, "MVIEW", P(0, 0), P(200, 200));
            CadSpace layout = document.CurrentSpace;
            List<DisplayItem2> before = document.GetDisplay(layout).Items.ToList();

            CadLayerEditor.SetOn(document, "L1", false);
            document.GetDisplay(layout);
            Run(session, "LAYERP");
            AssertSameItems(before, document.GetDisplay(layout));

            DxfViewport viewport = CadViewportLayerEditor.LayoutViewports(document).Single();
            CadViewportLayerEditor.SetColor(
                document,
                viewport.Handle,
                "L2",
                DxfColor.FromColorIndex(DxfColorMethod.ByAci, 6)
            );
            CadLayerEditor.SetOn(document, "L1", false);
            document.GetDisplay(layout);
            Run(session, "LAYERP");
            Run(session, "LAYERP");
            AssertSameAsFresh(document, layout, "the override taken back");
        }

        [Fact]
        public void NothingIsKept_WhereMemoryIsShort_OrAfterTheDrawingIsNoLongerInFront()
        {
            CadDocument document = Isolated(out _);
            Assert.Equal(1, document.EarlierDisplayCount);

            document.ForgetEarlierDisplays();
            Assert.Equal(0, document.EarlierDisplayCount);

            document.FreeMemory = () => 100L << 20;
            CadLayerEditor.SetOn(document, "L1", false);
            CadLayerEditor.SetOn(document, "L2", false);
            Assert.Equal(0, document.EarlierDisplayCount);
            AssertSameAsFresh(document, document.ModelSpace, "no memory");
        }

        [Fact]
        public void TheListsKept_AreNoMoreThanThree()
        {
            CadDocument document = Open(Drawing(7));

            for (int i = 1; i <= Layers; i++)
            {
                document.GetDisplay(document.ModelSpace);
                CadLayerEditor.SetOn(document, Name(i), false);
            }

            Assert.Equal(3, document.EarlierDisplayCount);
        }

        // 60 layers, 100 blocks of 40 lines on 4 of them each, 4 000 references: 160 000 items.
        private static CadDocument ManyBlocks()
        {
            string layers = string.Concat(Enumerable.Range(0, 60).Select(i => TestDrawings.Layer("M" + i, 1 + i % 7)));
            var blocks = new StringBuilder();

            for (int b = 0; b < 100; b++)
            {
                blocks.Append(
                    TestDrawings.Block(
                        "B" + b,
                        Enumerable
                            .Range(0, 40)
                            .Select(i => TestDrawings.Line(0, i, 10, i, "M" + (b + i % 4) % 60))
                            .ToArray()
                    )
                );
            }

            string[] inserts = Enumerable
                .Range(0, 4000)
                .Select(i =>
                    TestDrawings.Insert(
                        "B" + i % 100,
                        20 * (i % 80),
                        50 * (i / 80),
                        1.0,
                        0.0,
                        "M" + i % 60,
                        handle: (0x1000 + i).ToString("X", CultureInfo.InvariantCulture)
                    )
                )
                .ToArray();
            return CadDocument.From(TestDrawings.Drawing(layers, blocks.ToString(), inserts), "many.dxf");
        }

        /// <summary>
        /// LAYERP after LAYISO on 4 000 references of 40 lines each is drawn in a quarter of what a REGEN takes or less (a
        /// twentieth when this was written; drawing every reference again takes what a REGEN takes). Both are timed in turns.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void LayerpAfterLayisoOfManyBlocks_IsDrawnInAQuarterOfARegen()
        {
            CadDocument document = ManyBlocks();
            CadCommandSession session = Session(document);
            var regens = new List<double>();
            var shown = new List<double>();

            for (int round = 0; round < 8; round++)
            {
                GC.Collect();
                document.Regen();
                var watch = Stopwatch.StartNew();
                document.GetDisplay(document.ModelSpace);
                regens.Add(watch.Elapsed.TotalMilliseconds);

                Run(session, "LAYISO", new[] { "1000" }, Enter);
                document.GetDisplay(document.ModelSpace);
                Run(session, "LAYERP");
                GC.Collect();
                watch.Restart();
                Assert.Equal(160000, document.GetDisplay(document.ModelSpace).Count);
                shown.Add(watch.Elapsed.TotalMilliseconds);

                if (shown.Min() * 4.0 < regens.Min())
                {
                    return;
                }
            }

            Assert.Fail(
                "REGEN "
                    + string.Join(", ", regens.Select(t => t.ToString("0", CultureInfo.InvariantCulture)))
                    + " ms; shown again "
                    + string.Join(", ", shown.Select(t => t.ToString("0", CultureInfo.InvariantCulture)))
                    + " ms."
            );
        }
    }
}
