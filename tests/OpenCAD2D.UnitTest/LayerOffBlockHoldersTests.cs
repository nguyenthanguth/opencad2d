using System;
using System.Collections.Generic;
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
    /// A dimension and a table on a layer off show what their blocks hold on other layers, as a block reference does: AutoCAD
    /// 2021 (accoreconsole, 2026-12-31) picks and plots the lines of such a block moved to a layer C, and takes the block
    /// reference as the last object selected.
    /// </summary>
    public sealed class LayerOffBlockHoldersTests
    {
        private static CadDocument Make()
        {
            var stream = new MemoryStream();
            TestDrawings
                .Drawing(
                    TestDrawings.Layer("HOST", 1) + TestDrawings.Layer("C", 3) + TestDrawings.Layer("OTH", 5),
                    TestDrawings.Block("ONC", TestDrawings.Line(0, 0, 10, 0, "C"))
                        + TestDrawings.Block("BARE", TestDrawings.Line(0, 0, 10, 0, "0"))
                )
                .Save(stream);
            return CadDocument.Open(
                new MemoryStream(new UTF8Encoding(false).GetBytes(Encoding.UTF8.GetString(stream.ToArray()))),
                "holders.dxf"
            );
        }

        private static string Do(CadDocument document, CadCommandSession session, params object[] inputs)
        {
            Run(session, inputs);
            session.Escape();
            return document.ModelSpace.Block.Last().Handle;
        }

        private static string Change(CadDocument document, CadCommandSession session, string handle, string layer)
        {
            Run(session, "CHPROP", new[] { handle }, Enter, "LA", layer, Enter);
            session.Escape();
            return handle;
        }

        // A dimension on HOST, the first line of whose block is moved to C; the rest stays on layer 0 and Defpoints.
        private static string Dimension(CadDocument document, CadCommandSession session, double y)
        {
            string handle = Do(document, session, "DIMLINEAR", P(0, y), P(60, y), P(30, y + 20));
            Change(document, session, handle, "HOST");
            var dimension = (DxfDimension)document.FindEntity(handle);
            dimension.DimBlock.Cast<DxfEntity>().First(e => e is DxfLine).Layer = "C";
            document.Regen();
            return handle;
        }

        private static string Table(CadDocument document, CadCommandSession session, double y)
        {
            string handle = Do(document, session, "-TABLE", "2", "2", P(100, y));
            Change(document, session, handle, "HOST");
            var table = (DxfTable)document.FindEntity(handle);
            table.BlockTableRecord.Cast<DxfEntity>().First(e => e is DxfLine).Layer = "C";
            document.Regen();
            return handle;
        }

        private static DisplayItem2[] Of(CadDocument document, string handle) =>
            document.GetDisplay(document.ModelSpace).Items.Where(i => i.Handle == handle).ToArray();

        private static void AssertSameAsFresh(CadDocument document, string step)
        {
            DisplayList2 got = document.GetDisplay(document.ModelSpace);
            var builder = new DisplayBuilder(document.Database, document, resolveAlpha: document.TransparencyDisplay);
            DisplayList2 want = builder.Build(document.ModelSpace.Block, true);
            Assert.True(
                DisplayPatchTests.Describe(want).SequenceEqual(DisplayPatchTests.Describe(got)),
                step + ": not what a drawing anew gives"
            );

            foreach (DxfEntity entity in document.ModelSpace.Block)
            {
                Assert.True(
                    want.InsertionPointsOf(entity.Handle).SequenceEqual(got.InsertionPointsOf(entity.Handle)),
                    step + ": insertion points of " + entity.Handle
                );
            }

            foreach (DxfLayerTableRecord layer in document.Database.LayerTable)
            {
                var one = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { layer.Name };
                Assert.True(
                    want.Items.Select(i => i.IsHiddenBy(one)).SequenceEqual(got.Items.Select(i => i.IsHiddenBy(one))),
                    step + ": the layers of references, " + layer.Name
                );
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ADimensionOrTableOnALayerOff_ShowsWhatItsBlockHoldsOnOthers(bool table)
        {
            CadDocument document = Make();
            CadCommandSession session = Session(document);
            string handle = table ? Table(document, session, 0) : Dimension(document, session, 0);
            int all = Of(document, handle).Length;

            Assert.True(CadLayerEditor.SetOn(document, "HOST", false).Succeeded);
            DisplayItem2 kept = Assert.Single(Of(document, handle));
            Assert.Equal("C", kept.Layer);
            // VPLAYER's freeze of the holder's layer takes it too.
            Assert.True(kept.IsHiddenBy(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "HOST" }));
            Assert.Empty(document.GetDisplay(document.ModelSpace).InsertionPointsOf(handle));
            AssertSameAsFresh(document, "off");

            Assert.True(CadLayerEditor.SetFrozen(document, "HOST", true).Succeeded);
            Assert.Empty(Of(document, handle));
            AssertSameAsFresh(document, "frozen");

            Assert.True(CadLayerEditor.SetFrozen(document, "HOST", false).Succeeded);
            Assert.True(CadLayerEditor.SetOn(document, "HOST", true).Succeeded);
            Assert.Equal(all, Of(document, handle).Length);
            AssertSameAsFresh(document, "on");
        }

        // Gone into through a layer off, then the layer of what shows switched off too: the run is filtered to nothing.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ThenWhatShowsSwitchedOff_LeavesNothing(bool table)
        {
            CadDocument document = Make();
            CadCommandSession session = Session(document);
            string handle = table ? Table(document, session, 0) : Dimension(document, session, 0);
            Assert.True(CadLayerEditor.SetOn(document, "HOST", false).Succeeded);
            Assert.Single(Of(document, handle));

            Assert.True(CadLayerEditor.SetOn(document, "C", false).Succeeded);

            Assert.Equal(1, document.GetDisplay(document.ModelSpace).FilteredRuns);
            Assert.Empty(Of(document, handle));
            Assert.Empty(document.GetDisplay(document.ModelSpace).InsertionPointsOf(handle));
            AssertSameAsFresh(document, "off");
            Assert.True(CadLayerEditor.SetOn(document, "C", true).Succeeded);
            Assert.Single(Of(document, handle));
            AssertSameAsFresh(document, "C on");
        }

        // A dimension in a block, on the layer of the INSERT: its block's line on C stays and its definition points go with
        // it, whether Defpoints is shown or not.
        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void ADimensionInABlockOnALayerOff_WithDefpointsShownOrNot(bool defpointsOff, bool cOffToo)
        {
            CadDocument document = Make();
            CadCommandSession session = Session(document);
            string held = Dimension(document, session, 0);
            Change(document, session, held, "0");
            Run(session, "-BLOCK", "HELD", P(0, 0), new[] { held }, Enter);
            session.Escape();
            string insert = Do(document, session, "-INSERT", "HELD", P(0, 0), "1", "1", "0");
            Change(document, session, insert, "HOST");
            Assert.True(CadLayerEditor.SetOn(document, "Defpoints", !defpointsOff).Succeeded);
            document.Regen();
            document.GetDisplay(document.ModelSpace);

            if (cOffToo)
            {
                Assert.True(CadLayerEditor.SetOn(document, "C", false).Succeeded);
                AssertSameAsFresh(document, "C off");
            }

            Assert.True(CadLayerEditor.SetOn(document, "HOST", false).Succeeded);
            Assert.Equal(cOffToo ? 0 : 1, Of(document, insert).Length);
            AssertSameAsFresh(document, "HOST off");
            Assert.True(CadLayerEditor.SetOn(document, "HOST", true).Succeeded);
            AssertSameAsFresh(document, "HOST on");
        }

        // The insertion points of values in a dimension's block stand before the dimension's own, not behind it: the run is
        // drawn again, not filtered.
        [Fact]
        public void ADimensionWithAValueInItsBlock_KeepsTheInsertionPointsOfAFreshList()
        {
            CadDocument document = Make();
            CadCommandSession session = Session(document);
            string handle = Do(document, session, "DIMLINEAR", P(0, 0), P(60, 0), P(30, 20));
            var value = new DxfBlockReference(new GeoPoint3(5, 40, 0), document.Database.BlockTable["BARE"]);
            ((DxfDimension)document.FindEntity(handle)).DimBlock.AppendEntity(value);
            var attribute = new DxfAttributeReference
            {
                Tag = "T",
                TextString = "v",
                Height = 2.0,
                Layer = "C",
            };
            attribute.Position = new GeoPoint3(5, 45, 0);
            value.AttributeCollection.AppendAttribute(attribute);
            document.Regen();
            Assert.Equal(2, document.GetDisplay(document.ModelSpace).InsertionPointsOf(handle).Count);

            Assert.True(CadLayerEditor.SetOn(document, "C", false).Succeeded);

            AssertSameAsFresh(document, "C off");
        }

        [Fact]
        public void ABlockReferenceOnALayerOff_IsDrawnForAWalkOverManyObjects()
        {
            CadDocument document = Make();
            CadCommandSession session = Session(document);
            string handle = Do(document, session, "-INSERT", "ONC", P(0, 0), "1", "1", "0");
            Change(document, session, handle, "HOST");
            Assert.True(CadLayerEditor.SetOn(document, "HOST", false).Succeeded);
            DxfEntity insert = document.FindEntity(handle);

            Assert.True(CadDocument.DrawnTest(document.Database)(insert));

            Assert.True(CadLayerEditor.SetFrozen(document, "HOST", true).Succeeded);
            Assert.False(CadDocument.DrawnTest(document.Database)(insert));
        }

        // FIND that ignores hidden objects finds the values an INSERT on a layer off still shows: those on other layers.
        [Fact]
        public void Find_TakesTheShownValuesOfAReferenceOnALayerOff()
        {
            CadDocument document = Make();
            CadCommandSession session = Session(document);
            string handle = Do(document, session, "-INSERT", "BARE", P(0, 0), "1", "1", "0");
            var insert = (DxfBlockReference)document.FindEntity(handle);

            foreach (string layer in new[] { "C", "0" })
            {
                var attribute = new DxfAttributeReference
                {
                    Tag = "T",
                    TextString = "Bolt " + layer,
                    Height = 2.0,
                };
                insert.AttributeCollection.AppendAttribute(attribute);
                attribute.Layer = layer;
            }

            Change(document, session, handle, "HOST");
            string Found() =>
                string.Join(" ", CadFind.Find(document, "Bolt", null, CadFindScope.CurrentSpace).Select(r => r.Text));
            Assert.Equal("Bolt C Bolt 0", Found());

            Assert.True(CadLayerEditor.SetOn(document, "HOST", false).Succeeded);
            Assert.Equal("Bolt C", Found());

            Assert.True(CadLayerEditor.SetFrozen(document, "HOST", true).Succeeded);
            Assert.Equal(string.Empty, Found());
        }

        // AutoCAD's (ssget "_L") takes an INSERT on a layer off that shows its content; one that shows nothing is passed over.
        [Fact]
        public void TheLastObject_IsAReferenceOnALayerOffThatShowsSomething()
        {
            CadDocument document = Make();
            CadCommandSession session = Session(document);
            string line = Do(document, session, "LINE", P(0, 50), P(10, 50), Enter);
            string shows = Change(
                document,
                session,
                Do(document, session, "-INSERT", "ONC", P(0, 0), "1", "1", "0"),
                "HOST"
            );
            string bare = Change(
                document,
                session,
                Do(document, session, "-INSERT", "BARE", P(0, 9), "1", "1", "0"),
                "HOST"
            );
            Assert.Equal(bare, document.LastSelectableHandle());

            Assert.True(CadLayerEditor.SetOn(document, "HOST", false).Succeeded);
            Assert.Equal(shows, document.LastSelectableHandle());

            Assert.True(CadLayerEditor.SetFrozen(document, "HOST", true).Succeeded);
            Assert.Equal(line, document.LastSelectableHandle());
        }

        // What AutoCAD 2021 takes by a pick on the line on C of an INSERT on HOST switched off: LAYLCK and LAYDEL the
        // reference's layer, LAYOFF at the Entity nesting level the line's own.
        [Theory]
        [InlineData("LAYLCK", "HOST:off,locked C:on")]
        [InlineData("-LAYDEL", "HOST:gone C:on")]
        [InlineData("LAYOFF", "HOST:off C:off")]
        [InlineData("LAYISO", "HOST:off C:on")]
        public void TheOtherLayerCommandsOnWhatStays(string command, string after)
        {
            CadDocument document = Make();
            CadCommandSession session = Session(document);
            Change(document, session, Do(document, session, "-INSERT", "ONC", P(0, 0), "1", "1", "0"), "HOST");
            CadLayerEditor.SetCurrent(document, "OTH");
            CadLayerEditor.SetOn(document, "HOST", false);

            object[] inputs =
                command == "LAYOFF" ? new object[] { command, "S", "B", "E", P(5, 0), Enter }
                : command == "-LAYDEL" ? new object[] { command, P(5, 0), Enter, "Y" }
                : command == "LAYISO" ? new object[] { command, P(5, 0), Enter, "LAYUNISO" }
                : new object[] { command, P(5, 0) };
            Run(session, inputs);
            session.Escape();

            string State(string name) =>
                !document.Database.LayerTable.Has(name)
                    ? name + ":gone"
                    : name
                        + (document.Database.LayerTable[name].IsOff ? ":off" : ":on")
                        + (document.Database.LayerTable[name].IsLocked ? ",locked" : string.Empty);

            Assert.Equal(after, State("HOST") + " " + State("C"));
        }

        [Fact]
        public void RandomLivesOfDimensionsAndTables_DrawWhatARegenWouldDraw()
        {
            string[] names = { "HOST", "C", "OTH" };

            for (int seed = 0; seed < 60; seed++)
            {
                var random = new Random(seed);
                CadDocument document = Make();
                CadCommandSession session = Session(document);
                string dimension = Dimension(document, session, 0);
                string table = Table(document, session, 100);
                string nested = Dimension(document, session, 200);
                Run(session, "-BLOCK", "HELD", P(0, 0), new[] { nested }, Enter);
                session.Escape();
                string insert = Do(document, session, "-INSERT", "HELD", P(0, 0), "1", "1", "0");
                Change(document, session, insert, seed % 2 == 0 ? "OTH" : "HOST");
                document.Regen();
                document.GetDisplay(document.ModelSpace);
                var done = new StringBuilder("seed " + seed + ":");

                for (int step = 0; step < 14; step++)
                {
                    string name = names[random.Next(names.Length)];
                    int what = random.Next(5);

                    if (what == 4)
                    {
                        document.Undo();
                        done.Append(" U");
                    }
                    else if (what < 2)
                    {
                        CadLayerEditor.SetOn(document, name, what == 0);
                        done.Append(' ').Append(name).Append(what == 0 ? " on" : " off");
                    }
                    else
                    {
                        CadLayerEditor.SetFrozen(document, name, what == 2);
                        done.Append(' ').Append(name).Append(what == 2 ? " frozen" : " thawed");
                    }

                    AssertSameAsFresh(document, done.ToString());
                }
            }
        }
    }
}
