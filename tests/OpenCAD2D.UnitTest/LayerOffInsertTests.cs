using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A layer that is off hides what lies on it, not the whole of a block reference that stands on it, as AutoCAD 2021
    /// (accoreconsole, 2026-12-31): an INSERT on HOST off still shows, picks, snaps and plots what its block holds on a layer
    /// C, and hides what it holds on layer 0; frozen, HOST hides all of it. A dimension and a table are the same by their
    /// blocks (<see cref="LayerOffBlockHoldersTests"/>): one whose block is all on layer 0 goes whole either way.
    /// </summary>
    public sealed class LayerOffInsertTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "layeroffinsert-" + Guid.NewGuid().ToString("N")
        );

        public LayerOffInsertTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private const string Layers = "HOST C OTH";

        private static string LayerTables() =>
            string.Concat(Layers.Split(' ').Select((n, i) => TestDrawings.Layer(n, i + 1)));

        private static string Line(string layer, double y, string handle = null) =>
            TestDrawings.Line(0, y, 10, y, layer, handle: handle);

        private static string Attribute(string layer, double x, double y, string tag) =>
            TestDrawings.Entity(
                "ATTRIB",
                layer,
                256,
                null,
                "100",
                "AcDbText",
                "10",
                x,
                "20",
                y,
                "30",
                0.0,
                "40",
                2.0,
                "1",
                tag,
                "100",
                "AcDbAttribute",
                "2",
                tag,
                "70",
                0
            );

        private static string Tagged(
            string block,
            double x,
            double y,
            string layer,
            string handle,
            params string[] on
        ) =>
            TestDrawings.Entity("INSERT", layer, 256, handle, "66", 1, "2", block, "10", x, "20", y, "30", 0.0)
            + string.Concat(on.Select((l, i) => Attribute(l, x, y + 3.0 * (i + 1), "T" + i)))
            + TestDrawings.Entity("SEQEND", layer, 256, null);

        // B1 holds a line on layer 0 and one on C, 10 apart; NEST three of B1: on layer 0, on C and on HOST.
        private static string Blocks() =>
            TestDrawings.Block("B1", Line("0", 0), Line("C", 10))
            + TestDrawings.Block(
                "NEST",
                TestDrawings.Insert("B1", 0, 0, layer: "0"),
                TestDrawings.Insert("B1", 100, 0, layer: "C"),
                TestDrawings.Insert("B1", 200, 0, layer: "HOST")
            )
            + TestDrawings.Block("BARE", Line("0", 0));

        private static CadDocument Open(string text) =>
            CadDocument.Open(new MemoryStream(new UTF8Encoding(false).GetBytes(text)), "off.dxf");

        private static CadDocument Make(params string[] entities)
        {
            var stream = new MemoryStream();
            TestDrawings.Drawing(LayerTables(), Blocks(), entities).Save(stream);
            return Open(Encoding.UTF8.GetString(stream.ToArray()));
        }

        private static DisplayList2 Display(CadDocument document) => document.GetDisplay(document.ModelSpace);

        // The layer and the place of each item: "C@0,10 0@..." in the order of the list.
        private static string Shown(CadDocument document) =>
            string.Join(
                " ",
                Display(document)
                    .Items.Select(i =>
                        i.Layer
                        + "@"
                        + Math.Round(i.Bounds.MinX).ToString(CultureInfo.InvariantCulture)
                        + ","
                        + Math.Round(i.Bounds.MinY).ToString(CultureInfo.InvariantCulture)
                    )
            );

        private static void Switch(CadDocument document, string layer, string how)
        {
            if (how == "off")
            {
                CadLayerEditor.SetOn(document, layer, false);
            }
            else
            {
                Assert.True(CadLayerEditor.SetFrozen(document, layer, true).Succeeded);
            }
        }

        [Theory]
        // An INSERT on HOST.
        [InlineData("B1", "HOST", "off", "C@0,10")]
        [InlineData("B1", "HOST", "frozen", "")]
        [InlineData("B1", "C", "off", "HOST@0,0")]
        [InlineData("B1", "C", "frozen", "HOST@0,0")]
        // The nested ones: on layer 0, on C and on HOST, inside an INSERT on HOST.
        [InlineData("NEST", "HOST", "off", "C@0,10 C@100,0 C@100,10 C@200,10")]
        [InlineData("NEST", "HOST", "frozen", "")]
        [InlineData("NEST", "C", "off", "HOST@0,0 HOST@200,0")]
        public void AnInsertOnHost_ShowsWhatIsNotOnTheLayerOff(string block, string layer, string how, string shown)
        {
            CadDocument document = Make(TestDrawings.Insert(block, 0, 0, layer: "HOST", handle: "A1"));
            Display(document);

            Switch(document, layer, how);
            Assert.Equal(shown, Shown(document));

            // The same where the drawing opens so.
            document.ForgetEarlierDisplays();
            document.Regen();
            Assert.Equal(shown, Shown(document));
        }

        // The inner INSERT stands on HOST inside an INSERT on OTH.
        [Theory]
        [InlineData("off", "OTH@0,0 C@0,10 C@100,0 C@100,10 C@200,10")]
        [InlineData("frozen", "OTH@0,0 C@0,10 C@100,0 C@100,10")]
        public void AnInsertOnHostInsideAnotherOnOth(string how, string shown)
        {
            CadDocument document = Make(TestDrawings.Insert("NEST", 0, 0, layer: "OTH", handle: "A1"));
            Switch(document, "HOST", how);
            Assert.Equal(shown, Shown(document));
        }

        [Theory]
        // The attributes: on layer 0, on C and on HOST of an INSERT on HOST; on HOST of one on OTH.
        [InlineData("off", "C@0,6 OTH@20,9 OTH@40,0")]
        [InlineData("frozen", "OTH@40,0")]
        public void TheValuesOfAnInsert(string how, string shown)
        {
            CadDocument document = Make(
                Tagged("BARE", 0, 0, "HOST", "A1", "0", "C"),
                Tagged("BARE", 20, 0, "HOST", "A2", "0", "0", "OTH"),
                Tagged("BARE", 40, 0, "OTH", "A3", "HOST")
            );
            Switch(document, "HOST", how);
            Assert.Equal(shown, Shown(document));
        }

        [Theory]
        [InlineData("off", 2)]
        [InlineData("frozen", 0)]
        public void AMultipleInsert(string how, int items)
        {
            CadDocument document = Make(
                TestDrawings.Entity(
                    "INSERT",
                    "HOST",
                    256,
                    "A1",
                    "100",
                    "AcDbMInsertBlock",
                    "2",
                    "B1",
                    "10",
                    0.0,
                    "20",
                    0.0,
                    "30",
                    0.0,
                    "70",
                    2,
                    "71",
                    1,
                    "44",
                    50.0,
                    "45",
                    0.0
                )
            );
            Switch(document, "HOST", how);
            Assert.Equal(items, Display(document).Count);
            Assert.All(Display(document).Items, i => Assert.Equal("C", i.Layer));
        }

        // A clipped reference on HOST off: the clip holds, its frame goes with HOST.
        [Fact]
        public void AClippedInsert_KeepsItsClipAndLosesItsFrame()
        {
            CadDocument document = Make(TestDrawings.Insert("B1", 0, 0, layer: "HOST", handle: "A1"));
            CadCommandSession session = Session(document);
            Run(session, "XCLIP", new[] { "A1" }, Enter, "N", "R", P(-5, -5), P(6, 15));
            session.Escape();
            Assert.Contains(Display(document).Items, i => i.IsClipFrame);

            CadLayerEditor.SetOn(document, "HOST", false);
            DisplayList2 list = Display(document);

            Assert.DoesNotContain(list.Items, i => i.IsClipFrame);
            DisplayItem2 line = Assert.Single(list.Items);
            Assert.Equal("C", line.Layer);
            Assert.Empty(document.GetPickIndex(document.ModelSpace).Crossing(new DisplayBox(8, 9, 9, 11)));
            Assert.Single(document.GetPickIndex(document.ModelSpace).Crossing(new DisplayBox(2, 9, 3, 11)));
        }

        private string Grid()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "C" });
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0)) { Layer = "C" }
            );
            string path = Path.Combine(_folder, "grid.dxf");
            database.Save(path);
            return path;
        }

        [Theory]
        [InlineData("off", "grid|C@0,10")]
        [InlineData("frozen", "")]
        public void AnExternalReference(string how, string shown)
        {
            string host = Path.Combine(_folder, "host.dxf");
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HOST" });
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), database.AttachXref(Grid(), "grid")) { Layer = "HOST" }
            );
            database.Save(host);
            CadDocument document = CadDocument.Open(host);
            Assert.Equal(2, Display(document).Count);

            Switch(document, "HOST", how);
            Assert.Equal(shown, Shown(document));
        }

        // A dimension on C in a block: shown with HOST off; a dimension on HOST itself, its block all on layer 0 and
        // Defpoints, is gone, its points on Defpoints too, and so is such a table.
        [Theory]
        [InlineData("off")]
        [InlineData("frozen")]
        public void DimensionsAndTables(string how)
        {
            CadDocument document = Make();
            CadCommandSession session = Session(document);

            void Do(params object[] inputs)
            {
                Run(session, inputs);
                session.Escape();
            }

            string Last() => document.ModelSpace.Block.Last().Handle;

            Do("DIMLINEAR", P(0, 250), P(60, 250), P(30, 270));
            string held = Last();
            Do("CHPROP", new[] { held }, Enter, "LA", "C", Enter);
            Do("-BLOCK", "DIMB", P(0, 0), new[] { held }, Enter);
            Do("-INSERT", "DIMB", P(0, 0), "1", "1", "0");
            string inside = Last();
            Do("CHPROP", new[] { inside }, Enter, "LA", "HOST", Enter);
            Do("DIMLINEAR", P(100, 250), P(160, 250), P(130, 270));
            Do("CHPROP", new[] { Last() }, Enter, "LA", "HOST", Enter);
            string dimension = Last();
            Do("-TABLE", "2", "2", P(0, 100));
            Do("CHPROP", new[] { Last() }, Enter, "LA", "HOST", Enter);
            string table = Last();

            Switch(document, "HOST", how);
            string[] shown = Display(document).Items.Select(i => i.Handle).Distinct().ToArray();

            Assert.DoesNotContain(dimension, shown);
            Assert.DoesNotContain(table, shown);
            Assert.Equal(how == "off", shown.Contains(inside));
        }

        // A multileader with a block for its content on HOST: the content on C stays, the leader and the content on 0 go.
        [Theory]
        [InlineData("off", true)]
        [InlineData("frozen", false)]
        public void AMultileaderWithBlockContent(string how, bool stays)
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Session(document);
            CadLayerEditor.Add(document, "HOST");
            CadLayerEditor.Add(document, "C");

            void Do(params object[] inputs)
            {
                Run(session, inputs);
                session.Escape();
            }

            Do("LINE", P(0, 0), P(10, 0), Enter);
            string plain = document.ModelSpace.Block.Last().Handle;
            Do("LINE", P(0, 5), P(10, 5), Enter);
            string other = document.ModelSpace.Block.Last().Handle;
            Do("CHPROP", new[] { other }, Enter, "LA", "C", Enter);
            Do("-BLOCK", "MC", P(0, 0), new[] { plain, other }, Enter);
            CadLayerEditor.SetCurrent(document, "HOST");
            Do("MLEADER", "O", "C", "B", "MC", "X", P(100, 100), P(130, 120));
            string leader = document.ModelSpace.Block.OfType<DxfMLeader>().Single().Handle;
            CadLayerEditor.SetCurrent(document, "0");
            Assert.Contains(Display(document).Items, i => i.Handle == leader && i.Layer == "C");

            Switch(document, "HOST", how);
            DisplayItem2[] items = Display(document).Items.Where(i => i.Handle == leader).ToArray();

            Assert.Equal(stays, items.Length > 0);
            Assert.All(items, i => Assert.Equal("C", i.Layer));
        }

        // No plot on HOST: nothing of the INSERT is plotted, what it holds on C neither.
        [Fact]
        public void AnInsertOnALayerNotPlotted_OffToo_PlotsNothing()
        {
            CadDocument document = Make(TestDrawings.Insert("B1", 0, 0, layer: "HOST", handle: "A1"));
            Run(Session(document), "-LAYER", "P", "N", "HOST", Enter).Escape();
            CadLayerEditor.SetOn(document, "HOST", false);

            Assert.True(Assert.Single(Display(document).Items).IsNotPlotted);
        }

        // A viewport that freezes HOST shows nothing of the INSERT, HOST off or not.
        [Fact]
        public void TheLayerFrozenInAViewport_HidesTheContentToo()
        {
            CadDocument document = Make(TestDrawings.Insert("B1", 0, 0, layer: "HOST", handle: "A1"));
            CadLayerEditor.SetOn(document, "HOST", false);
            var frozen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "HOST" };

            Assert.True(Assert.Single(Display(document).Items).IsHiddenBy(frozen));
        }

        [Fact]
        public void WhatStaysIsPickedAndSnappedTo_AndItsInsertionPoint()
        {
            CadDocument document = Make(TestDrawings.Insert("B1", 0, 0, layer: "HOST", handle: "A1"));
            CadLayerEditor.SetOn(document, "HOST", false);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Equal(new[] { "A1" }, index.Pick(5, 10, 0.5));
            Assert.Empty(index.Pick(5, 0, 0.5));
            var snap = new ObjectSnap(Tight) { Modes = CadSnapModes.Endpoint };
            Assert.Equal(CadSnapKind.Endpoint, snap.Snap(index, P(10.2, 10), 0.5).Kind);
            Assert.Equal(CadSnapKind.None, snap.Snap(index, P(10.2, 0), 0.5).Kind);
            Assert.Single(Display(document).InsertionPointsOf("A1"));
        }

        // Object snap and the nested pick reach into a nested INSERT on the layer off too: here the inner ones stand on layer 0
        // and on HOST of an INSERT on HOST.
        [Theory]
        [InlineData(10, 10)]
        [InlineData(210, 10)]
        public void WhatStaysInANestedInsert_IsSnappedToAndPickedInside(double x, double y)
        {
            CadDocument document = Make(TestDrawings.Insert("NEST", 0, 0, layer: "HOST", handle: "A1"));
            CadLayerEditor.SetOn(document, "HOST", false);
            var snap = new ObjectSnap(Tight) { Modes = CadSnapModes.Endpoint };

            CadSnapResult found = snap.Snap(document.GetPickIndex(document.ModelSpace), P(x + 0.2, y), 0.5);

            Assert.Equal(CadSnapKind.Endpoint, found.Kind);
            DxfBlockReference top = Entity<DxfBlockReference>(document, "A1");
            Assert.Equal("C", document.FindNestedObject(top, P(x - 5.0, y), 0.5)?.Entity.Layer);
        }

        [Fact]
        public void AnInsertThatShowsNothing_KeepsNoInsertionPoint()
        {
            CadDocument document = Make(TestDrawings.Insert("BARE", 0, 0, layer: "HOST", handle: "A1"));
            Display(document);
            CadLayerEditor.SetOn(document, "HOST", false);

            Assert.Equal(0, Display(document).Count);
            Assert.Empty(Display(document).InsertionPointsOf("A1"));
        }

        // The layer of the content switched on after a REGEN with both off: the reference is drawn then, and not before.
        [Fact]
        public void TheContentsLayerSwitchedOn_WithTheInsertsLayerOff_DrawsIt()
        {
            CadDocument document = Make(TestDrawings.Insert("NEST", 0, 0, layer: "HOST", handle: "A1"));
            CadLayerEditor.SetOn(document, "HOST", false);
            CadLayerEditor.SetOn(document, "C", false);
            document.Regen();
            Assert.Equal(0, Display(document).Count);

            CadLayerEditor.SetOn(document, "C", true);
            Assert.Equal("C@0,10 C@100,0 C@100,10 C@200,10", Shown(document));
            CadLayerEditor.SetOn(document, "HOST", true);
            Assert.Equal(6, Display(document).Count);
        }

        [Theory]
        // AutoCAD 2021: the Block nesting level takes the INSERT's layer, whatever the object picked inside it is on.
        [InlineData("LAYOFF", "HOST")]
        [InlineData("LAYFRZ", "HOST")]
        public void TheLayerCommandsOnWhatStays(string command, string layer)
        {
            CadDocument document = Make(TestDrawings.Insert("B1", 0, 0, layer: "HOST", handle: "A1"));
            CadLayerEditor.SetCurrent(document, "OTH");
            CadLayerEditor.SetOn(document, "HOST", false);
            CadCommandSession session = Session(document);
            Run(session, command, P(5, 10));
            session.Escape();

            DxfLayerTableRecord[] hidden = document
                .Database.LayerTable.Cast<DxfLayerTableRecord>()
                .Where(l => l.IsOff || l.IsFrozen)
                .ToArray();
            Assert.Equal(layer, Assert.Single(hidden).Name);
            Assert.Equal(command == "LAYFRZ", hidden[0].IsFrozen);
        }

        // A run filtered keeps the insertion points of the values that stay: the reference's own, and one of each value.
        [Fact]
        public void TheValuesOfAnInsert_AreFilteredWithTheirInsertionPoints()
        {
            CadDocument document = Make(Tagged("B1", 0, 0, "HOST", "A1", "0", "C", "OTH"));
            Assert.Equal(4, Display(document).InsertionPointsOf("A1").Count);

            foreach ((string layer, int items, int points) in new[] { ("HOST", 3, 3), ("C", 1, 2), ("OTH", 0, 0) })
            {
                CadLayerEditor.SetOn(document, layer, false);
                DisplayList2 list = Display(document);

                Assert.Equal(1, list.FilteredRuns);
                Assert.Equal(items, list.Count);
                Assert.Equal(points, list.InsertionPointsOf("A1").Count);
                AssertSameAsFresh(document, layer + " off");
            }
        }

        // The frame XCLIPFRAME 0 hides is kept apart from the items: a run filtered drops it by the layers it stood under,
        // here the frame of the clipped INSERT on layer 0, which takes HOST, and keeps that of the one on C.
        [Fact]
        public void AHiddenClipFrameInAReferenceOnALayerOff_IsFilteredByItsLayers()
        {
            // XCLIPFRAME came with R2004.
            var stream = new MemoryStream();
            TestDrawings
                .Drawing(
                    LayerTables(),
                    Blocks(),
                    TestDrawings.Insert("B1", 0, 0, layer: "0", handle: "A1"),
                    TestDrawings.Insert("B1", 50, 0, layer: "C", handle: "A2")
                )
                .Save(stream);
            CadDocument document = Open(Encoding.UTF8.GetString(stream.ToArray()).Replace("AC1015", "AC1018"));
            CadCommandSession session = Session(document);
            Run(session, "XCLIP", new[] { "A1", "A2" }, Enter, "N", "R", P(-5, -5), P(70, 15));
            session.Escape();
            Run(session, "-BLOCK", "HOLD", P(0, 0), new[] { "A1", "A2" }, Enter);
            session.Escape();
            Run(session, "-INSERT", "HOLD", P(0, 0), "1", "1", "0");
            session.Escape();
            Run(session, "CHPROP", new[] { document.ModelSpace.Block.Last().Handle }, Enter, "LA", "HOST", Enter);
            session.Escape();
            document.Database.XclipFrame = 0;
            document.Regen();
            Assert.Equal(2, Display(document).HiddenClipFrameCount);

            CadLayerEditor.SetOn(document, "HOST", false);
            DisplayList2 list = Display(document);

            Assert.Equal(1, list.FilteredRuns);
            Assert.Equal(1, list.HiddenClipFrameCount);
            DisplayBox kept = list.Bounds;
            AssertSameAsFresh(document, "HOST off");
            document.Regen();
            Assert.Equal(Display(document).Bounds, kept);
        }

        // A hatch at FILLMODE 0 draws nothing and keeps its extents apart: a run filtered drops them by the layers the hatch
        // stood under.
        [Theory]
        [InlineData("HOST", 50.0)]
        [InlineData("C", 30.0)]
        public void TheExtentsOfAHatchNotFilled_AreFilteredByItsLayers(string off, double maxX)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HOST" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "C" });
            var block = new DxfBlockTableRecord { Name = "H" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0)) { Layer = "C" });

            foreach ((string layer, double x) in new[] { ("0", 20.0), ("C", 40.0) })
            {
                var hatch = new DxfHatch { Layer = layer };
                hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
                hatch.AppendLoop(
                    DxfHatchLoopTypes.External,
                    new[]
                    {
                        new GeoPoint2(x, 0),
                        new GeoPoint2(x + 10, 0),
                        new GeoPoint2(x + 10, 10),
                        new GeoPoint2(x, 10),
                    },
                    new[] { 0.0, 0.0, 0.0, 0.0 }
                );
                block.AppendEntity(hatch);
            }

            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Layer = "HOST" });
            database.Fillmode = false;
            CadDocument document = CadDocument.From(database);
            Assert.Equal(50.0, Display(document).Bounds.MaxX, 9);

            CadLayerEditor.SetOn(document, off, false);
            DisplayList2 list = Display(document);

            Assert.Equal(1, list.FilteredRuns);
            Assert.Equal(maxX, list.Bounds.MaxX, 9);
            AssertSameAsFresh(document, off + " off");
            DisplayBox kept = list.Bounds;
            document.Regen();
            Assert.Equal(Display(document).Bounds, kept);
        }

        // Content ByBlock under a reference takes the layer's looks: a layer given others in the same step as it is switched
        // off or on is drawn anew, not filtered.
        [Theory]
        [InlineData("colour", false)]
        [InlineData("plot", false)]
        [InlineData("weight", false)]
        [InlineData("colour", true)]
        [InlineData("plot", true)]
        [InlineData("weight", true)]
        public void TheInsertsLayerChangedAsItIsSwitched_IsDrawnAnew(string what, bool on)
        {
            var stream = new MemoryStream();
            TestDrawings
                .Drawing(
                    LayerTables(),
                    // Colour and lineweight ByBlock on layer C.
                    TestDrawings.Block(
                        "K",
                        Line("0", 0),
                        TestDrawings.Entity(
                            "LINE",
                            "C",
                            0,
                            null,
                            "370",
                            -2,
                            "10",
                            0.0,
                            "20",
                            5.0,
                            "11",
                            10.0,
                            "21",
                            5.0
                        )
                    ),
                    TestDrawings.Insert("K", 0, 0, layer: "HOST", handle: "A1")
                )
                .Save(stream);
            CadDocument document = Open(Encoding.UTF8.GetString(stream.ToArray()));

            if (on)
            {
                CadLayerEditor.SetOn(document, "HOST", false);
                document.ForgetEarlierDisplays();
                document.Regen();
            }

            Display(document);
            CadEditResult changed =
                what == "colour" ? CadLayerEditor.SetColor(document, "HOST", 6)
                : what == "plot" ? CadLayerEditor.SetPlottable(document, "HOST", false)
                : CadLayerEditor.SetLineWeight(document, "HOST", DxfLineWeight.LineWeight100);
            Assert.True(changed.Succeeded);
            CadLayerEditor.SetOn(document, "HOST", on);

            AssertSameAsFresh(document, what);
        }

        // SELECTSIMILAR takes a reference on a layer off where it shows something, as a click does.
        [Fact]
        public void SelectSimilar_LeavesAnInsertThatShowsNothing()
        {
            CadDocument document = Make(
                TestDrawings.Insert("B1", 0, 0, layer: "HOST", handle: "A1"),
                TestDrawings.Insert("BARE", 0, 30, layer: "HOST", handle: "A2"),
                TestDrawings.Insert("B1", 0, 60, layer: "HOST", handle: "A3")
            );
            CadLayerEditor.SetOn(document, "HOST", false);

            Assert.Equal(
                new[] { "A1", "A3" },
                CadSelectSimilar.Find(document, document.ModelSpace, new[] { "A1" }, CadSelectSimilar.Layer)
            );
        }

        // Item for item what a REGEN makes, through switching, freezing, editing and undo, with attributes, clips, nesting,
        // multiple inserts, dimensions, a drawing referenced and a viewport.
        private CadDocument Life(int seed, out CadCommandSession session)
        {
            var random = new Random(seed * 31 + 7);
            const int Count = 6;
            string Name(int i) => "L" + i.ToString(CultureInfo.InvariantCulture);
            string Any() => random.Next(3) == 0 ? "0" : Name(1 + random.Next(Count));
            string Some(double y) => Line(Any(), y);

            string blocks =
                TestDrawings.Block("BARE", Line("0", 0), Line("0", 1))
                + TestDrawings.Block("PART", Some(0), Some(1), TestDrawings.Circle(5, 5, 2, Any()), Some(2))
                + TestDrawings.Block(
                    "MID",
                    TestDrawings.Insert("PART", 0, 20, layer: Any()),
                    Some(3),
                    Tagged("BARE", 30, 0, Any(), null, Any(), Any()),
                    TestDrawings.Insert("BARE", 0, 30, layer: Any())
                )
                + TestDrawings.Block(
                    "OUT",
                    TestDrawings.Insert("MID", 3, 3, layer: Any()),
                    Some(4),
                    TestDrawings.Entity(
                        "INSERT",
                        Any(),
                        256,
                        null,
                        "100",
                        "AcDbMInsertBlock",
                        "2",
                        "PART",
                        "10",
                        50.0,
                        "20",
                        0.0,
                        "30",
                        0.0,
                        "70",
                        2,
                        "71",
                        2,
                        "44",
                        12.0,
                        "45",
                        12.0
                    )
                );
            var entities = new List<string>();

            for (int i = 0; i < 18; i++)
            {
                string handle = (0x100 + i).ToString("X", CultureInfo.InvariantCulture);
                double x = random.Next(300);
                double y = random.Next(300);
                string[] names = { "BARE", "PART", "MID", "OUT", "OUT" };

                entities.Add(
                    random.Next(6) == 0
                        ? Tagged("BARE", x, y, Any(), handle, Any(), Any())
                        : TestDrawings.Insert(names[random.Next(names.Length)], x, y, layer: Any(), handle: handle)
                );
            }

            // In every other life the layers that matter stand past the 63 a run tells apart by a bit.
            int padding = seed % 2 == 0 ? 70 : 0;

            for (int i = 0; i < padding; i++)
            {
                string pad = "P" + i.ToString(CultureInfo.InvariantCulture);
                entities.Insert(i, TestDrawings.Line(i, -20, i + 0.5, -20, pad, handle: (0x500 + i).ToString("X")));
            }

            var stream = new MemoryStream();
            TestDrawings
                .Drawing(
                    string.Concat(Enumerable.Range(0, padding).Select(i => TestDrawings.Layer("P" + i, 3)))
                        + string.Concat(Enumerable.Range(1, Count).Select(i => TestDrawings.Layer(Name(i), i))),
                    blocks,
                    entities.ToArray()
                )
                .Save(stream);
            string path = Path.Combine(_folder, "life" + seed.ToString(CultureInfo.InvariantCulture) + ".dxf");
            File.WriteAllBytes(path, stream.ToArray());
            CadDocument document = CadDocument.Open(path);
            CadCommandSession s = session = Session(document);

            void Do(params object[] inputs)
            {
                Run(s, inputs);
                s.Escape();
            }

            string Last() => document.ModelSpace.Block.Last().Handle;

            // A drawing referenced, on a layer of this one, and a clipped copy of it.
            for (int i = 0; i < 2; i++)
            {
                if (random.Next(2) == 0)
                {
                    CadLayerEditor.SetCurrent(document, Name(1 + random.Next(Count)));
                    Do("-XREF", "A", Grid(), P(400 + 40 * i, 0), Enter, Enter, Enter);
                }
            }

            CadLayerEditor.SetCurrent(document, "0");

            foreach (
                string insert in document
                    .ModelSpace.Block.OfType<DxfBlockReference>()
                    .Select(e => e.Handle)
                    .Where(_ => random.Next(6) == 0)
                    .ToArray()
            )
            {
                Do("XCLIP", new[] { insert }, Enter, "N", "R", P(-500, -500), P(150, 150));
            }

            Do("DIMLINEAR", P(0, 250), P(60, 250), P(30, 270));
            string dimension = Last();
            Do("CHPROP", new[] { dimension }, Enter, "LA", Name(1 + random.Next(Count)), Enter);
            Do("-BLOCK", "DIMB", P(0, 0), new[] { dimension }, Enter);
            Do("-INSERT", "DIMB", P(10, 20), "1", "1", "0");
            Do("CHPROP", new[] { Last() }, Enter, "LA", Name(1 + random.Next(Count)), Enter);

            for (int i = 1; i <= Count; i++)
            {
                if (random.Next(4) == 0)
                {
                    Switch(document, Name(i), random.Next(2) == 0 ? "off" : "frozen");
                }
            }

            document.Regen();
            return document;
        }

        private static string Step(CadDocument document, CadCommandSession session, Random random)
        {
            string layer = "L" + (1 + random.Next(6)).ToString(CultureInfo.InvariantCulture);
            string[] handles = document.ModelSpace.Block.Select(e => e.Handle).Where(h => h != null).ToArray();
            string handle = handles.Length == 0 ? null : handles[random.Next(handles.Length)];

            switch (random.Next(16))
            {
                case 0:
                case 1:
                case 2:
                case 3:
                    CadLayerEditor.SetOn(document, layer, random.Next(2) == 0);
                    return "on/off " + layer;
                case 4:
                case 5:
                    CadLayerEditor.SetFrozen(document, layer, random.Next(2) == 0);
                    return "freeze " + layer;
                case 6:
                    Run(session, random.Next(2) == 0 ? "LAYON" : "LAYTHW");
                    return "LAYON/LAYTHW";
                case 7:
                    Run(session, "LAYERP");
                    return "LAYERP";
                case 8:
                    document.Regen();
                    return "REGEN";
                case 9:
                    document.ForgetEarlierDisplays();
                    return "forget";
                case 10:
                    document.Undo();
                    return "U";
                case 11:
                    document.Redo();
                    return "REDO";
                case 12:
                    Run(session, "MOVE", new[] { handle }, Enter, P(0, 0), P(3, 7));
                    return "MOVE";
                case 13:
                    Run(session, "CHPROP", new[] { handle }, Enter, "LA", layer, Enter);
                    return "CHPROP " + layer;
                case 14:
                    Run(session, "LAYISO", new[] { handle }, Enter);
                    return "LAYISO";
                default:
                    Run(session, "ERASE", new[] { handle }, Enter);
                    return "ERASE";
            }
        }

        private static void AssertSameAsFresh(CadDocument document, string step)
        {
            DisplayList2 got = Display(document);
            var builder = new DisplayBuilder(document.Database, document, resolveAlpha: document.TransparencyDisplay);
            DisplayList2 want = builder.Build(document.ModelSpace.Block, true);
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
                Assert.True(
                    want.InsertionPointsOf(entity.Handle).SequenceEqual(got.InsertionPointsOf(entity.Handle)),
                    step + ": insertion points of " + entity.Handle
                );
            }

            Assert.Equal(want.HiddenClipFrameCount, got.HiddenClipFrameCount);
            Assert.Equal(
                want.TryGetZRange(out double low, out double high),
                got.TryGetZRange(out double a, out double b)
            );
            Assert.Equal(low, a);
            Assert.Equal(high, b);

            if (want.Bounds.IsEmpty)
            {
                return;
            }

            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var other = new PickIndex(want) { ByDrawOrder = index.ByDrawOrder };
            Assert.Equal(other.Crossing(want.Bounds), index.Crossing(want.Bounds));

            for (int i = 0; i < want.Count; i += Math.Max(1, want.Count / 8))
            {
                DisplayBox item = want.Items[i].Bounds;
                double x = (item.MinX + item.MaxX) / 2.0;
                Assert.Equal(other.Pick(x, item.MinY, 1.0), index.Pick(x, item.MinY, 1.0));
                Assert.Equal(other.Window(item), index.Window(item));
            }
        }

        // The number of lives and the first seed may be given (OPENCAD2D_LIVES, "first:count") for a long run of them.
        [Fact]
        public void RandomLives_DrawWhatARegenWouldDraw()
        {
            string[] asked = (Environment.GetEnvironmentVariable("OPENCAD2D_LIVES") ?? "1:60").Split(':');
            int first = int.Parse(asked[0], CultureInfo.InvariantCulture);
            int count = int.Parse(asked[1], CultureInfo.InvariantCulture);
            int filtered = 0,
                spliced = 0;

            for (int life = first; life < first + count; life++)
            {
                var random = new Random(life);
                CadDocument document = Life(life, out CadCommandSession session);
                Display(document);
                var done = new StringBuilder("life " + life + ":");

                for (int step = 0; step < 24; step++)
                {
                    done.Append(' ').Append(Step(document, session, random)).Append(';');
                    session.Escape();

                    // Some steps go by with nothing drawn, so that a list stays stale over several.
                    if (random.Next(3) != 0)
                    {
                        DisplayList2 list = Display(document);
                        filtered += list.FilteredRuns;
                        spliced += list.SplicedRuns;
                        AssertSameAsFresh(document, done.ToString());
                    }
                }
            }

            Assert.True(count < 20 || (filtered > 0 && spliced > 0), $"filtered {filtered}, spliced {spliced}");
        }
    }
}
