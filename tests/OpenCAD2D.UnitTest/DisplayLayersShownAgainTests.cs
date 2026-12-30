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

        // Found by the random lives of the review: undone, a rename gives its name back to a layer merged away before it,
        // which looks as the layer renamed did. Only the name the rename gave tells that what a list kept drew under it is on
        // another layer.
        [Fact]
        public void ARenameUndoneThatGivesItsNameBackToAMergedLayer_DrawsTheEntitiesByTheOldName()
        {
            CadDocument document = Open(Drawing(7));
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "N", "R", Enter);
            CadLayerEditor.SetColor(document, "L1", 7);
            Assert.True(CadLayerEditor.Merge(document, new[] { "R" }, "L3").Succeeded);
            Assert.True(CadLayerEditor.Rename(document, "L1", "R").Succeeded);
            document.GetDisplay(document.ModelSpace);
            CadLayerEditor.SetOn(document, "L4", false);
            document.GetDisplay(document.ModelSpace);

            document.Undo();
            document.Undo();
            document.Undo();

            Assert.True(document.Database.LayerTable.Has("R"));
            AssertSameAsFresh(document, document.ModelSpace, "rename undone");
        }

        // A default lineweight is read when a list is made: the lists kept from before are of the one set then.
        [Fact]
        public void LwdefaultChangedWhileALayerIsOff_IsTheLineweightOfTheEntitiesShownAgain()
        {
            CadDocument document = Open(Drawing(7));
            string handle = document.ModelSpace.Block.OfType<DxfLine>().First().Handle;
            var line = (DxfLine)document.FindEntity(handle);
            string layer = line.Layer;
            CadLayerEditor.SetLineWeight(document, layer, DxfLineWeight.LineWeight050);
            line.LineWeight = DxfLineWeight.ByLineWeightDefault;
            document.Regen();
            document.GetDisplay(document.ModelSpace);
            CadLayerEditor.SetOn(document, layer, false);
            document.GetDisplay(document.ModelSpace);

            document.DefaultLineWeight = 1.0;
            CadLayerEditor.SetOn(document, layer, true);

            DisplayItem2 shown = document.GetDisplay(document.ModelSpace).Items.First(i => i.Handle == handle);
            Assert.Equal(1.0, shown.Style.LineWeight);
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

        // A list may hold about 1 KB an item beside the one shown: it is kept only where that leaves 1.5 GB free.
        [Fact]
        public void AListIsKept_OnlyWhereWhatItMayHoldLeavesMemoryFree()
        {
            CadDocument document = Open(Drawing(7));
            long items = document.GetDisplay(document.ModelSpace).Count;

            document.FreeMemory = () => (1536L << 20) + (items * 1024L) - 1L;
            CadLayerEditor.SetOn(document, "L1", false);
            Assert.Equal(0, document.EarlierDisplayCount);

            CadLayerEditor.SetOn(document, "L1", true);
            document.GetDisplay(document.ModelSpace);
            document.FreeMemory = () => (1536L << 20) + (items * 1024L);
            CadLayerEditor.SetOn(document, "L1", false);
            Assert.Equal(1, document.EarlierDisplayCount);
        }

        // Memory may run short long after a list was kept: the next edit lets go of it, whatever it edits.
        [Fact]
        public void TheListsKept_AreLetGoByTheNextEditWhereMemoryHasRunShort()
        {
            CadDocument document = Isolated(out _);
            Assert.Equal(1, document.EarlierDisplayCount);

            document.FreeMemory = () => 100L << 20;
            Run(Session(document), "LINE", P(0, 0), P(10, 10), Enter);

            Assert.Equal(0, document.EarlierDisplayCount);
            AssertSameAsFresh(document, document.ModelSpace, "memory ran short");
        }

        // A plot's list is patched from the one kept: stopped, or the canvas painting while the host is asked, leaves the lists
        // kept and shown as they were.
        [Fact]
        public void APlotStoppedOrPaintedOver_WhileItsListIsMadeOfAKeptOne_LeavesEveryListRight()
        {
            CadDocument document = Isolated(out _);
            Run(Session(document), "LAYERP");
            var progress = new CadProgress();

            using (CadProgressMeter meter = progress.Start("Plotting", null, true))
            {
                meter.Cancel();

                try
                {
                    document.GetDisplayUnder(document.ModelSpace, meter);
                }
                catch (OperationCanceledException) { }
            }

            AssertSameAsFresh(document, document.ModelSpace, "stopped");

            string line = document.ModelSpace.Block.OfType<DxfLine>().First().Handle;
            Run(Session(document), "LAYISO", new[] { line }, Enter);
            document.GetDisplay(document.ModelSpace);
            Run(Session(document), "LAYERP");
            int now = 0;
            bool painted = false;
            var asked = new CadProgress { Clock = () => now += 100 };
            asked.CancelPoll = () =>
            {
                painted = true;
                AssertSameAsFresh(document, document.ModelSpace, "painted while asked");
                return false;
            };

            using (CadProgressMeter meter = asked.Start("Plotting", null, true))
            {
                document.GetDisplayUnder(document.ModelSpace, meter);
            }

            Assert.True(painted || document.KeepsDisplay(document.ModelSpace));
            AssertSameAsFresh(document, document.ModelSpace, "painted over");
        }

        // A property of a layer shown, changed while another is off: the list kept drew the layer as it was.
        [Theory]
        [InlineData("linetype")]
        [InlineData("lineweight")]
        [InlineData("colour")]
        public void APropertyOfALayerChangedWhileAnotherIsOff_IsDrawnWhenThatOneIsShownAgain(string what)
        {
            var database = TestDrawings.DrawingWithLinetypes(
                TestDrawings.Linetype("CENTER", 12.0, -2.0, 2.0, -2.0),
                TestDrawings.Layer("L1", 1) + TestDrawings.Layer("L2", 2),
                string.Empty,
                TestDrawings.Line(0, 0, 100, 0, "L1"),
                TestDrawings.Line(0, 10, 100, 10, "L2")
            );
            CadDocument document = CadDocument.From(database, "properties.dxf");
            document.GetDisplay(document.ModelSpace);
            CadLayerEditor.SetOn(document, "L2", false);
            document.GetDisplay(document.ModelSpace);

            CadEditResult changed =
                what == "linetype" ? CadLayerEditor.SetLinetype(document, "L1", "CENTER")
                : what == "lineweight" ? CadLayerEditor.SetLineWeight(document, "L1", DxfLineWeight.LineWeight100)
                : CadLayerEditor.SetColor(document, "L1", 5);
            Assert.True(changed.Succeeded);
            document.GetDisplay(document.ModelSpace);
            CadLayerEditor.SetOn(document, "L2", true);

            AssertSameAsFresh(document, document.ModelSpace, what);
        }

        // REGEN draws everything anew, with what was read since (OLEHIDE, the view a point of a relative size takes): no list
        // made before it stands for one after.
        [Fact]
        public void Regen_LetsGoOfTheListsKept()
        {
            CadDocument document = Isolated(out _);
            Assert.Equal(1, document.EarlierDisplayCount);

            document.Regen();

            Assert.Equal(0, document.EarlierDisplayCount);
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

        // LAYERP's layers are found by one walk of the table: each name looked up walks it, 290 ms for 366 layers and 9 million
        // records read for the 3 000 here.
        [Fact]
        [Trait("Category", "Timing")]
        public void LayerpOfThousandsOfLayers_FindsThemInOneWalk()
        {
            const int count = 3000;
            string layers = string.Concat(
                Enumerable.Range(1, count).Select(i => TestDrawings.Layer(Name(i), 1 + (i % 7)))
            );
            string[] lines = Enumerable.Range(1, count).Select(i => TestDrawings.Line(0, i, 10, i, Name(i))).ToArray();
            string text;

            using (var stream = new MemoryStream())
            {
                TestDrawings.Drawing(layers, string.Empty, lines).Save(stream);
                text = Encoding.UTF8.GetString(stream.ToArray());
            }

            CadDocument document = Open(text);
            CadCommandSession session = Session(document);
            string handle = document.ModelSpace.Block.First().Handle;
            var best = TimeSpan.MaxValue;

            for (int i = 0; i < 3; i++)
            {
                Run(session, "LAYISO", new[] { handle }, Enter);
                var watch = Stopwatch.StartNew();
                Run(session, "LAYERP");
                watch.Stop();
                best = watch.Elapsed < best ? watch.Elapsed : best;
            }

            Assert.True(best.TotalMilliseconds < 500, "LAYERP took " + best.TotalMilliseconds + " ms");
        }

        // A clip that is not turned inside out needs no look through the block it clips: with 20 000 references in the block,
        // looking through it for each of 200 clipped references read 4 million of them at every REGEN.
        [Fact]
        [Trait("Category", "Timing")]
        public void TheOutlineOfAClippedReference_IsFoundWithoutWalkingItsBlock()
        {
            string blocks =
                TestDrawings.Block("BIT", TestDrawings.Line(0, 0, 1, 1))
                + TestDrawings.Block(
                    "MANY",
                    Enumerable.Range(0, 20000).Select(i => TestDrawings.Insert("BIT", i % 100, i / 100)).ToArray()
                );
            string text;

            using (var stream = new MemoryStream())
            {
                TestDrawings
                    .Drawing(string.Empty, blocks, TestDrawings.Insert("MANY", 0, 0, handle: "A1"))
                    .Save(stream);
                text = Encoding.UTF8.GetString(stream.ToArray());
            }

            CadDocument document = Open(text);
            Run(Session(document), "XCLIP", new[] { "A1" }, Enter, "N", "R", P(0, 0), P(10, 10));
            var reference = (DxfBlockReference)document.FindEntity("A1");
            DxfSpatialFilter filter = reference.SpatialFilter;
            Assert.NotNull(CadSpatialClips.ShownOutline(document, reference, filter));

            var watch = Stopwatch.StartNew();

            for (int i = 0; i < 200; i++)
            {
                CadSpatialClips.ShownOutline(document, reference, filter);
            }

            Assert.True(watch.ElapsedMilliseconds < 100, "200 outlines took " + watch.ElapsedMilliseconds + " ms");
        }
    }
}
