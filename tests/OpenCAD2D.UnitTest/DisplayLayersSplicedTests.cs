using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A layer switched that lies inside blocks patches the runs of the references: hidden, its items are left out; shown, only
    /// its entities are drawn and put where they stand. The list is the one a REGEN makes, item for item, whatever was done in
    /// between.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class DisplayLayersSplicedTests
    {
        private const int Layers = 8;

        private static string Name(int layer) => "L" + layer.ToString(CultureInfo.InvariantCulture);

        private static string Hex(int number) => number.ToString("X", CultureInfo.InvariantCulture);

        // An INSERT with one ATTRIB, as a title block or a bubble has.
        private static string Tagged(
            string block,
            double x,
            double y,
            string layer,
            string valueLayer,
            string handle
        ) =>
            TestDrawings.Entity("INSERT", layer, 256, handle, "66", 1, "2", block, "10", x, "20", y, "30", 0.0)
            + TestDrawings.Entity(
                "ATTRIB",
                valueLayer,
                256,
                null,
                "100",
                "AcDbText",
                "10",
                x + 1.0,
                "20",
                y + 1.0,
                "30",
                0.0,
                "40",
                2.0,
                "1",
                "V" + handle,
                "100",
                "AcDbAttribute",
                "2",
                "TAG",
                "70",
                0
            )
            + TestDrawings.Entity("SEQEND", layer, 256, null);

        // Blocks with entities on several layers and on layer 0, ByBlock colours, nested three deep, an array, values, texts,
        // a hatch's boundary, heights, and references among lines. With padding, the layers that matter stand past the 63 a
        // run tells apart by a bit.
        private static string Drawing(int seed, bool padded)
        {
            var random = new Random(seed * 7919);
            int extra = padded ? 70 : 0;
            string layers =
                string.Concat(Enumerable.Range(1, Layers).Select(i => TestDrawings.Layer(Name(i), i)))
                + string.Concat(Enumerable.Range(0, extra).Select(i => TestDrawings.Layer("P" + i, 3)));
            string Any() => random.Next(5) == 0 ? "0" : Name(1 + random.Next(Layers));
            double High() => random.Next(8) == 0 ? 5.0 : 0.0;
            string Line(double x, double y, double dx, double dy) =>
                TestDrawings.Entity(
                    "LINE",
                    Any(),
                    random.Next(3) == 0 ? 0 : 256,
                    null,
                    "10",
                    x,
                    "20",
                    y,
                    "30",
                    High(),
                    "11",
                    x + dx,
                    "21",
                    y + dy,
                    "31",
                    0.0
                );
            string part =
                Line(0, 0, 10, 0)
                + TestDrawings.Circle(5, 5, 3, Any())
                + TestDrawings.Text(0, 2, 2, "T", Any())
                + Line(0, 0, 0, 8)
                + Line(1, 1, 3, 3);
            string middle =
                TestDrawings.Insert("PART", 1, 1, 1.0, 0.0, Any())
                + Line(0, 0, 20, 20)
                + Tagged("MARK", 3, 3, Any(), Any(), null)
                + TestDrawings.Entity(
                    "INSERT",
                    Any(),
                    256,
                    null,
                    "100",
                    "AcDbMInsertBlock",
                    "2",
                    "MARK",
                    "10",
                    10.0,
                    "20",
                    10.0,
                    "30",
                    0.0,
                    "70",
                    3,
                    "71",
                    2,
                    "44",
                    4.0,
                    "45",
                    4.0
                )
                + TestDrawings.Insert("PART", 8, 0, 0.5, 30.0, Any());
            string blocks =
                TestDrawings.Block("MARK", TestDrawings.Circle(0, 0, 1, Any()), Line(-1, 0, 2, 0))
                + TestDrawings.Block("PART", part)
                + TestDrawings.Block("MIDDLE", middle)
                + TestDrawings.Block("OUTER", TestDrawings.Insert("MIDDLE", 2, 2, 1.0, 0.0, Any()), Line(0, 0, 5, 9));
            var entities = new List<string>();

            for (int i = 0; i < extra; i++)
            {
                entities.Add(TestDrawings.Line(i, -20, i + 0.5, -20, "P" + i, handle: Hex(0x500 + i)));
            }

            for (int i = 0; i < 24; i++)
            {
                string handle = Hex(0x100 + i);
                double x = random.Next(200);
                double y = random.Next(200);

                switch (random.Next(8))
                {
                    case 0:
                        entities.Add(
                            TestDrawings.Line(x, y, x + 15, y + 5, Name(1 + random.Next(Layers)), handle: handle)
                        );
                        break;
                    case 1:
                        entities.Add(Tagged("MARK", x, y, Any(), Any(), handle));
                        break;
                    case 2:
                        entities.Add(TestDrawings.Insert("PART", x, y, 1.0, 0.0, Any(), handle: handle));
                        break;
                    case 3:
                        entities.Add(TestDrawings.Insert("MIDDLE", x, y, 1.0, 0.0, Any(), color: 5, handle: handle));
                        break;
                    default:
                        entities.Add(TestDrawings.Insert("OUTER", x, y, 1.0, 0.0, Any(), handle: handle));
                        break;
                }
            }

            var stream = new MemoryStream();
            TestDrawings.Drawing(layers, blocks, entities.ToArray()).Save(stream);
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        private static CadDocument Open(string text) =>
            CadDocument.Open(new MemoryStream(new UTF8Encoding(false).GetBytes(text)), "spliced.dxf");

        // The drawing with layers off as it opens, a layer not plotted, clipped references, and blocks made of a hatch, a
        // dimension, a leader and a clipped reference.
        private static CadDocument Build(int seed, bool padded, out CadCommandSession session)
        {
            var random = new Random(seed);
            CadDocument document = Open(Drawing(seed, padded));
            CadCommandSession s = session = Session(document);
            void Do(params object[] inputs)
            {
                Run(s, inputs);
                s.Escape();
            }

            string Last() => document.ModelSpace.Block.Last().Handle;
            string Any() => Name(1 + random.Next(Layers));

            void Assign(string handle, string layer) => Do("CHPROP", new[] { handle }, Enter, "LA", layer, Enter);

            // Entities of the space made into a block, referred to twice.
            void Blocked(string name, params string[] handles)
            {
                Do("-BLOCK", name, P(0, 0), handles, Enter);
                Do("-INSERT", name, P(10, 20), "1", "1", "0");
                Assign(Last(), Any());
                Do("-INSERT", name, P(90, 60), "2", "2", "30");
                Assign(Last(), Any());
            }

            Do("PLINE", P(0, 300), P(30, 300), P(30, 330), P(0, 330), "C");
            string rect = Last();
            Assign(rect, Any());
            Do("-HATCH", "P", "ANSI31", "1", "0", "S", new[] { rect }, Enter, Enter);
            string hatch = Last();
            Assign(hatch, Any());
            Do("LINE", P(0, 340), P(30, 340), Enter);
            Assign(Last(), Any());
            Blocked("HATCHED", rect, hatch, Last());

            Do("DIMLINEAR", P(0, 250), P(60, 250), P(30, 270));
            string dimension = Last();
            Assign(dimension, Any());
            Do("LEADER", P(0, 200), P(20, 220), Enter, "Note", Enter);
            Do("CIRCLE", P(5, 5), "4");
            Assign(Last(), Any());
            Blocked("NOTED", dimension, Last());

            Do("DIMLINEAR", P(0, 250), P(60, 250), P(30, 270));

            foreach (
                string insert in document
                    .ModelSpace.Block.OfType<DxfBlockReference>()
                    .Select(e => e.Handle)
                    .Take(2)
                    .ToArray()
            )
            {
                Do("XCLIP", new[] { insert }, Enter, "N", "R", P(-500, -500), P(110, 110));
            }

            Do("-INSERT", "PART", P(0, 0), "1", "1", "0");
            string clipped = Last();
            Do("XCLIP", new[] { clipped }, Enter, "N", "R", P(-2, -2), P(4, 4));
            Blocked("CLIPPED", clipped);

            Do("-LAYER", "P", "N", Any(), Enter);

            for (int i = random.Next(3); i > 0; i--)
            {
                CadLayerEditor.SetOn(document, Any(), false);
            }

            foreach (string name in new[] { "HATCHED", "NOTED", "CLIPPED" })
            {
                Assert.True(document.Database.BlockTable.Has(name), name + " was not made");
            }

            Assert.Contains(document.ModelSpace.Block, e => e is DxfDimension);
            document.Regen();
            return document;
        }

        private static DisplayList2 Fresh(CadDocument document)
        {
            var builder = new DisplayBuilder(document.Database, document, resolveAlpha: document.TransparencyDisplay);
            return builder.Build(document.ModelSpace.Block, true);
        }

        // Item for item what a REGEN makes, with what the items do not show by their properties: the layers of the references
        // they stand in, the insertion points and the heights.
        private static void AssertSameAsFresh(CadDocument document, string step)
        {
            DisplayList2 got = document.GetDisplay(document.ModelSpace);
            DisplayList2 want = Fresh(document);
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

            foreach (DxfLayerTableRecord layer in document.Database.LayerTable)
            {
                var one = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { layer.Name };

                for (int i = 0; i < want.Count; i++)
                {
                    Assert.True(
                        want.Items[i].IsHiddenBy(one) == got.Items[i].IsHiddenBy(one),
                        step + ": item " + i + " and the layer " + layer.Name + " of a reference"
                    );
                }
            }

            foreach (DxfEntity entity in document.ModelSpace.Block)
            {
                Assert.Equal(want.InsertionPointsOf(entity.Handle), got.InsertionPointsOf(entity.Handle));
            }

            Assert.Equal(
                want.TryGetZRange(out double low, out double high),
                got.TryGetZRange(out double a, out double b)
            );
            Assert.Equal(low, a);
            Assert.Equal(high, b);

            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var other = new PickIndex(want) { ByDrawOrder = index.ByDrawOrder };

            if (want.Bounds.IsEmpty)
            {
                return;
            }

            Assert.Equal(other.Crossing(want.Bounds), index.Crossing(want.Bounds));

            for (int i = 0; i < want.Count; i += Math.Max(1, want.Count / 8))
            {
                DisplayBox item = want.Items[i].Bounds;
                double x = (item.MinX + item.MaxX) / 2.0;
                Assert.Equal(other.Pick(x, item.MinY, 1.0), index.Pick(x, item.MinY, 1.0));
                Assert.Equal(other.Window(item), index.Window(item));
            }
        }

        private static string Step(CadDocument document, CadCommandSession session, Random random)
        {
            string layer = Name(1 + random.Next(Layers));
            string[] handles = document.ModelSpace.Block.Select(e => e.Handle).Where(h => h != null).ToArray();
            string handle = handles.Length == 0 ? null : handles[random.Next(handles.Length)];

            switch (random.Next(18))
            {
                case 0:
                case 1:
                case 2:
                    CadLayerEditor.SetOn(document, layer, random.Next(2) == 0);
                    return "on/off " + layer;
                case 3:
                    CadLayerEditor.SetFrozen(document, layer, random.Next(2) == 0);
                    return "freeze " + layer;
                case 4:
                    Run(session, random.Next(2) == 0 ? "LAYON" : "LAYTHW");
                    return "LAYON/LAYTHW";
                case 5:
                    Run(session, "LAYERP");
                    return "LAYERP";
                case 6:
                    document.Regen();
                    return "REGEN";
                case 7:
                    document.ForgetEarlierDisplays();
                    return "forget";
                case 8:
                    document.Undo();
                    return "U";
                case 9:
                    document.Redo();
                    return "REDO";
                case 10:
                    Run(session, "MOVE", new[] { handle }, Enter, P(0, 0), P(3, 7));
                    return "MOVE";
                case 11:
                    Run(session, "ERASE", new[] { handle }, Enter);
                    return "ERASE";
                case 12:
                    Run(session, "LINE", P(random.Next(200), 0), P(random.Next(200), 90), Enter);
                    return "LINE";
                case 13:
                    CadLayerEditor.SetColor(document, layer, 1 + random.Next(7));
                    return "colour " + layer;
                case 14:
                    Run(session, "CHPROP", new[] { handle }, Enter, "LA", layer, Enter);
                    return "CHPROP " + layer;
                case 15:
                    // Several layers at once, one off and another on.
                    CadLayerEditor.SetOn(document, layer, false);
                    CadLayerEditor.SetOn(document, Name(1 + random.Next(Layers)), true);
                    return "off and on " + layer;
                case 16:
                    Run(session, "LAYISO", new[] { handle }, Enter);
                    return "LAYISO";
                default:
                    Run(session, "DRAWORDER", new[] { handle }, Enter);
                    Run(session, random.Next(2) == 0 ? "F" : "B");
                    return "DRAWORDER";
            }
        }

        private static (int Filtered, int Spliced) Lives(int first, int count)
        {
            int filtered = 0,
                spliced = 0;

            for (int life = first; life < first + count; life++)
            {
                var random = new Random(life);
                CadDocument document = Build(life, life % 2 == 0, out CadCommandSession session);
                document.GetDisplay(document.ModelSpace);
                var done = new StringBuilder("life " + life + ":");

                for (int step = 0; step < 24; step++)
                {
                    done.Append(' ').Append(Step(document, session, random)).Append(';');
                    session.Escape();

                    // Some steps go by with nothing drawn, so that a list stays stale over several.
                    if (random.Next(3) != 0)
                    {
                        DisplayList2 list = document.GetDisplay(document.ModelSpace);
                        filtered += list.FilteredRuns;
                        spliced += list.SplicedRuns;
                        AssertSameAsFresh(document, done.ToString());
                    }
                }
            }

            return (filtered, spliced);
        }

        [Fact]
        public void RandomLives_DrawWhatARegenWouldDraw()
        {
            (int filtered, int spliced) = Lives(1, 80);

            Assert.True(filtered > 100, "filtered " + filtered);
            Assert.True(spliced > 100, "spliced " + spliced);
        }

        // A block whose line of one layer is among lines of others, referred to by a reference in the space and by one in a
        // block.
        private static CadDocument Plate(out List<DisplayItem2> all)
        {
            string layers = TestDrawings.Layer("A", 1) + TestDrawings.Layer("B", 2, off: true);
            string blocks =
                TestDrawings.Block(
                    "PLATE",
                    TestDrawings.Line(0, 0, 10, 0, "A"),
                    TestDrawings.Line(0, 1, 10, 1, "B"),
                    TestDrawings.Line(0, 2, 10, 2, "A")
                ) + TestDrawings.Block("PAIR", TestDrawings.Insert("PLATE", 0, 0, layer: "A"));
            var stream = new MemoryStream();
            TestDrawings
                .Drawing(
                    layers,
                    blocks,
                    TestDrawings.Insert("PLATE", 0, 0, handle: "A1"),
                    TestDrawings.Insert("PAIR", 0, 10, handle: "A2")
                )
                .Save(stream);
            CadDocument document = Open(Encoding.UTF8.GetString(stream.ToArray()));
            all = document.GetDisplay(document.ModelSpace).Items.ToList();
            Assert.Equal(4, all.Count);
            return document;
        }

        [Fact]
        public void ALayerOffSinceTheDrawingOpened_SwitchedOn_DrawsItsEntitiesAlone()
        {
            CadDocument document = Plate(out List<DisplayItem2> before);

            CadLayerEditor.SetOn(document, "B", true);
            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            Assert.Equal(2, list.SplicedRuns);
            Assert.Equal(6, list.Count);

            // The items that were there are the same ones, the new ones stand between them as the block orders them.
            Assert.Same(before[0], list.Items[0]);
            Assert.Same(before[1], list.Items[2]);
            Assert.Same(before[2], list.Items[3]);
            Assert.Same(before[3], list.Items[5]);
            AssertSameAsFresh(document, "on");
        }

        [Fact]
        public void ALayerSwitchedOff_LeavesItsItemsOutOfTheRunsAsTheyStand()
        {
            CadDocument document = Plate(out _);
            CadLayerEditor.SetOn(document, "B", true);
            List<DisplayItem2> before = document.GetDisplay(document.ModelSpace).Items.ToList();

            CadLayerEditor.SetOn(document, "B", false);
            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            Assert.Equal(2, list.FilteredRuns);
            Assert.Equal(new[] { before[0], before[2], before[3], before[5] }, list.Items.ToArray());
            AssertSameAsFresh(document, "off");
        }

        // The values of an INSERT go with its insertion points, and a dimension goes whole with its layer: neither is told by
        // the items alone.
        [Theory]
        [InlineData("value")]
        [InlineData("dimension")]
        public void ALayerOfAValueOrADimension_SwitchedOff_DrawsItsReferenceAsARegenDoes(string what)
        {
            CadDocument document = Build(3, false, out CadCommandSession session);
            string layer;

            if (what == "value")
            {
                layer = Name(1);
                var stream = new MemoryStream();
                TestDrawings
                    .Drawing(
                        TestDrawings.Layer(layer, 1),
                        TestDrawings.Block("MARK", TestDrawings.Circle(0, 0, 1, "0")),
                        Tagged("MARK", 0, 0, "0", layer, "A1")
                    )
                    .Save(stream);
                document = Open(Encoding.UTF8.GetString(stream.ToArray()));
            }
            else
            {
                layer = Name(2);
                CadLayerEditor.SetOn(document, layer, true);
                string dimension = document.ModelSpace.Block.OfType<DxfDimension>().Last().Handle;
                Run(session, "CHPROP", new[] { dimension }, Enter, "LA", layer, Enter);
                session.Escape();
            }

            document.GetDisplay(document.ModelSpace);
            CadLayerEditor.SetOn(document, layer, false);

            AssertSameAsFresh(document, what + " off");
            CadLayerEditor.SetOn(document, layer, true);
            document.ForgetEarlierDisplays();
            AssertSameAsFresh(document, what + " on");
        }

        // A clip frame that XCLIPFRAME 0 hides is kept apart from the items, as the extents of a hatch not filled are: a layer it
        // does not stand on is taken out of the run all the same, and the frame stays for the extents.
        [Fact]
        public void ALayerSwitchedOff_InARunThatKeepsAClipFrameApart_LeavesItsItemsOut()
        {
            var stream = new MemoryStream();
            TestDrawings
                .Drawing(
                    TestDrawings.Layer("A", 1) + TestDrawings.Layer("B", 2) + TestDrawings.Layer("C", 3),
                    TestDrawings.Block(
                        "PLATE",
                        TestDrawings.Line(0, 0, 10, 0, "A"),
                        TestDrawings.Line(0, 1, 10, 1, "B")
                    ),
                    TestDrawings.Insert("PLATE", 0, 0, layer: "C", handle: "A1")
                )
                .Save(stream);

            // XCLIPFRAME came with R2004.
            CadDocument document = Open(Encoding.UTF8.GetString(stream.ToArray()).Replace("AC1015", "AC1018"));
            CadCommandSession session = Session(document);
            Run(session, "XCLIP", new[] { "A1" }, Enter, "N", "R", P(-5, -5), P(20, 20));
            session.Escape();
            Run(session, "-BLOCK", "HOLD", P(0, 0), new[] { "A1" }, Enter);
            session.Escape();
            Run(session, "-INSERT", "HOLD", P(0, 0), "1", "1", "0");
            session.Escape();
            document.Database.XclipFrame = 0;
            document.Regen();
            DisplayList2 opened = document.GetDisplay(document.ModelSpace);
            Assert.Equal(1, opened.HiddenClipFrameCount);

            CadLayerEditor.SetOn(document, "B", false);
            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            Assert.Equal(1, list.FilteredRuns);
            Assert.Equal(1, list.HiddenClipFrameCount);
            AssertSameAsFresh(document, "off");

            // The layer of the clipped reference takes its frame with it: the run is filtered of the frame by its chain.
            CadLayerEditor.SetOn(document, "B", true);
            document.ForgetEarlierDisplays();
            document.GetDisplay(document.ModelSpace);
            CadLayerEditor.SetOn(document, "C", false);
            list = document.GetDisplay(document.ModelSpace);

            Assert.Equal(1, list.FilteredRuns);
            Assert.Equal(0, list.HiddenClipFrameCount);
            AssertSameAsFresh(document, "frame's layer off");
        }

        // A table whose block holds two INSERTs with values: the first is walked and drawn, its value adding an insertion point of
        // the table, before the second sends the run to be drawn whole. The points are those of the whole drawing alone.
        [Fact]
        public void ARunThatCannotBeSpliced_KeepsNoInsertionPointOfTheTry()
        {
            var stream = new MemoryStream();
            TestDrawings
                .Drawing(
                    TestDrawings.Layer("A", 1) + TestDrawings.Layer("B", 2),
                    TestDrawings.Block("MARK", TestDrawings.Circle(0, 0, 1, "A")),
                    Tagged("MARK", 0, 0, "B", "A", "A1"),
                    Tagged("MARK", 9, 0, "A", "B", "A2")
                )
                .Save(stream);
            CadDocument document = Open(Encoding.UTF8.GetString(stream.ToArray()));
            CadCommandSession session = Session(document);
            Run(session, "-TABLE", "2", "2", P(0, 100));
            session.Escape();
            DxfTable table = document.ModelSpace.Block.OfType<DxfTable>().Single();

            foreach (DxfBlockReference held in document.ModelSpace.Block.OfType<DxfBlockReference>().ToArray())
            {
                table.BlockTableRecord.AppendEntity((DxfEntity)held.Clone());
                held.Erase();
            }

            CadLayerEditor.SetOn(document, "B", false);
            document.Regen();
            document.GetDisplay(document.ModelSpace);

            CadLayerEditor.SetOn(document, "B", true);
            document.ForgetEarlierDisplays();
            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            Assert.Equal(0, list.SplicedRuns);
            AssertSameAsFresh(document, "on");
        }

        // A tool that overrules nothing but is asked: what is looked at is a list of its own.
        private sealed class Counting : CadDrawOverrules
        {
            public int Asked;

            internal override CadDrawnParts Draw(DxfEntity entity, CadOverruleContext context)
            {
                Asked++;
                return null;
            }
        }

        [Fact]
        public void LayerpWithAToolsOverrule_TakesWhatWasLookedAtBefore()
        {
            var tool = new Counting();
            CadDrawOverrules.Set(tool);

            try
            {
                CadDocument document = Plate(out _);
                CadCommandSession session = Session(document);
                CadLayerEditor.SetOn(document, "B", true);
                List<DisplayItem2> before = document.GetShownDisplay(document.ModelSpace).Items.ToList();
                CadLayerEditor.SetOn(document, "A", false);
                document.GetShownDisplay(document.ModelSpace);
                tool.Asked = 0;

                Run(session, "LAYERP");
                DisplayList2 shown = document.GetShownDisplay(document.ModelSpace);

                Assert.Equal(0, tool.Asked);
                Assert.Equal(before, shown.Items);
            }
            finally
            {
                CadDrawOverrules.Set(null);
            }
        }

        // A layer off from the opening, switched on with a tool's overrule registered: the tool is asked for what is new.
        [Fact]
        public void ALayerSwitchedOnWithAToolsOverrule_AsksItForTheNewEntitiesAlone()
        {
            var tool = new Counting();
            CadDrawOverrules.Set(tool);

            try
            {
                CadDocument document = Plate(out _);
                document.GetShownDisplay(document.ModelSpace);
                tool.Asked = 0;

                CadLayerEditor.SetOn(document, "B", true);
                DisplayList2 shown = document.GetShownDisplay(document.ModelSpace);

                Assert.Equal(6, shown.Count);
                Assert.Equal(2, tool.Asked);
            }
            finally
            {
                CadDrawOverrules.Set(null);
            }
        }

        // A tool that draws each line of layer A as a line of layer C.
        private sealed class Restating : CadDrawOverrules
        {
            internal override CadDrawnParts Draw(DxfEntity entity, CadOverruleContext context) =>
                entity is DxfLine line && line.Layer == "A"
                    ? new CadDrawnParts
                    {
                        Parts = new[]
                        {
                            new CadDrawnPart { Entity = new DxfLine(line.StartPoint, line.EndPoint) { Layer = "C" } },
                        },
                    }
                    : null;
        }

        // What a tool draws of an entity goes with the entity's layer, whatever layers its pieces are on.
        [Fact]
        public void ALayerWhoseEntitiesAToolDrawsOnAnother_SwitchedOff_TakesWhatItDrew()
        {
            CadDrawOverrules.Set(new Restating());

            try
            {
                CadDocument document = Plate(out _);
                Assert.True(CadLayerEditor.Add(document, "C").Succeeded);
                document.Regen();
                Assert.Equal(4, document.GetShownDisplay(document.ModelSpace).Items.Count(i => i.Layer == "C"));
                CadLayerEditor.SetOn(document, "B", true);
                Assert.Equal(6, document.GetShownDisplay(document.ModelSpace).Count);

                CadLayerEditor.SetOn(document, "A", false);

                // The lines of layer B in both references, the one on A among them: what stood for the lines of A went with A.
                DisplayItem2[] left = document.GetShownDisplay(document.ModelSpace).Items.ToArray();
                Assert.Equal(2, left.Length);
                Assert.All(left, i => Assert.Equal("B", i.Layer));
            }
            finally
            {
                CadDrawOverrules.Set(null);
            }
        }

        // A block on a layer that is not plotted plots nothing, what is shown of it later among it.
        [Fact]
        public void AnEntityShownInAReferenceOnALayerNotPlotted_IsNotPlotted()
        {
            var stream = new MemoryStream();
            TestDrawings
                .Drawing(
                    TestDrawings.Layer("A", 1) + TestDrawings.Layer("B", 2, off: true) + TestDrawings.Layer("N", 3),
                    TestDrawings.Block(
                        "PLATE",
                        TestDrawings.Line(0, 0, 10, 0, "A"),
                        TestDrawings.Line(0, 1, 10, 1, "B")
                    ),
                    TestDrawings.Insert("PLATE", 0, 0, layer: "N", handle: "A1")
                )
                .Save(stream);
            CadDocument document = Open(Encoding.UTF8.GetString(stream.ToArray()));
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "P", "N", "N", Enter);
            session.Escape();
            document.Regen();
            Assert.True(Assert.Single(document.GetDisplay(document.ModelSpace).Items).IsNotPlotted);

            CadLayerEditor.SetOn(document, "B", true);
            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            Assert.Equal(1, list.SplicedRuns);
            Assert.All(list.Items, item => Assert.True(item.IsNotPlotted));
            AssertSameAsFresh(document, "not plotted");
        }

        // The points of a dimension in a block, on Defpoints, shown and then the dimension's own layer hidden: they go with
        // the dimension, and the reference keeps what else it holds.
        [Fact]
        public void TheLayerOfADimensionWhosePointsWereShown_SwitchedOff_TakesThePointsWithIt()
        {
            CadDocument document = Open(Drawing(5, false));
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", P(0, 250), P(60, 250), P(30, 270));
            session.Escape();
            string dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single().Handle;
            Run(session, "CHPROP", new[] { dimension }, Enter, "LA", "L1", Enter);
            session.Escape();
            Run(session, "LINE", P(0, 260), P(60, 260), Enter);
            session.Escape();
            string line = document.ModelSpace.Block.Last().Handle;
            Run(session, "-BLOCK", "DIMMED", P(0, 0), new[] { dimension, line }, Enter);
            session.Escape();
            Run(session, "-INSERT", "DIMMED", P(0, 0), "1", "1", "0");
            session.Escape();
            string reference = document.ModelSpace.Block.Last().Handle;
            CadLayerEditor.SetOn(document, "Defpoints", false);
            document.Regen();
            document.GetDisplay(document.ModelSpace);

            CadLayerEditor.SetOn(document, "Defpoints", true);
            Assert.Contains(document.GetDisplay(document.ModelSpace).Items, i => i.Layer == "Defpoints");
            document.ForgetEarlierDisplays();
            CadLayerEditor.SetOn(document, "L1", false);

            Assert.DoesNotContain(document.GetDisplay(document.ModelSpace).Items, i =>
                i.Handle == reference && i.Layer == "Defpoints"
            );
            AssertSameAsFresh(document, "dimension off");
        }

        // 10 blocks of 500 lines, one of them on the layer switched, referred to 200 times: 100 000 items, 200 new.
        private static CadDocument ManyLines()
        {
            string layers = TestDrawings.Layer("A", 1) + TestDrawings.Layer("B", 2, off: true);
            var blocks = new StringBuilder();
            var entities = new List<string>();

            for (int b = 0; b < 10; b++)
            {
                blocks.Append(
                    TestDrawings.Block(
                        "B" + b,
                        Enumerable
                            .Range(0, 500)
                            .Select(i => TestDrawings.Line(0, i, 10, i, i == 250 ? "B" : "A"))
                            .ToArray()
                    )
                );
            }

            for (int i = 0; i < 200; i++)
            {
                entities.Add(
                    TestDrawings.Insert("B" + (i % 10), 20 * (i % 20), 600 * (i / 20), handle: Hex(0x1000 + i))
                );
            }

            var stream = new MemoryStream();
            TestDrawings.Drawing(layers, blocks.ToString(), entities.ToArray()).Save(stream);
            return Open(Encoding.UTF8.GetString(stream.ToArray()));
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void SwitchingOnALayerInsideBlocks_CostsWhatIsNewNotWhatWasThere()
        {
            CadDocument document = ManyLines();
            var regen = new List<double>();
            var on = new List<double>();

            for (int i = 0; i < 5; i++)
            {
                document.Regen();
                var watch = Stopwatch.StartNew();
                document.GetDisplay(document.ModelSpace);
                regen.Add(watch.Elapsed.TotalMilliseconds);

                CadLayerEditor.SetOn(document, "B", true);
                document.ForgetEarlierDisplays();
                watch.Restart();
                DisplayList2 list = document.GetDisplay(document.ModelSpace);
                on.Add(watch.Elapsed.TotalMilliseconds);
                Assert.Equal(100000, list.Count);
                CadLayerEditor.SetOn(document, "B", false);
                document.GetDisplay(document.ModelSpace);
            }

            double whole = regen.OrderBy(x => x).ElementAt(2);
            double patched = on.OrderBy(x => x).ElementAt(2);

            // Drawn whole again, the references cost what a REGEN of the space costs; spliced, under a fifth of it.
            Assert.True(patched < 0.45 * whole, $"the layer on took {patched:F0} ms, a REGEN {whole:F0} ms");
        }
    }
}
