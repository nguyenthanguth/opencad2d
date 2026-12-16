using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// FIND with "Search blocks" reads the texts of a block once, not once for each INSERT of it (pfd1): the same texts come out,
    /// in the same order, with the same INSERT and block named for each. Here the results over nested blocks, attributes,
    /// dimensions, MTEXT, tables and multileaders in blocks, an external reference, hidden things and blocks that hold each
    /// other are those the walk of every INSERT gave, line for line, and Replace All of them is one undo step.
    /// </summary>
    public class FindBlocksOnceTests
    {
        private readonly ITestOutputHelper _output;

        public FindBlocksOnceTests(ITestOutputHelper output) => _output = output;

        /// <summary>A result as one line, the handles of the objects named by the labels given to them.</summary>
        private static string Line(CadFindResult result, IReadOnlyDictionary<string, string> labels)
        {
            string Name(string handle) =>
                handle != null && labels.TryGetValue(handle, out string label) ? label : handle;

            return string.Join(
                "|",
                Name(result.Handle),
                result.Location,
                result.ObjectType,
                result.Text,
                result.Count,
                Name(result.Target),
                result.Row + "," + result.Column,
                result.Part,
                result.CanReplace
            );
        }

        private static DxfBlockTableRecord NewBlock(DxfDatabase database, string name)
        {
            var block = new DxfBlockTableRecord { Name = name };
            database.BlockTable.Add(block);
            return block;
        }

        private static T Put<T>(DxfBlockTableRecord space, Dictionary<string, string> labels, string label, T entity)
            where T : DxfEntity
        {
            space.AppendEntity(entity);
            labels[entity.Handle] = label;
            return entity;
        }

        private static DxfAlignedDimension Dimension(DxfDatabase database, double y, string words) =>
            new DxfAlignedDimension(
                new GeoPoint3(0, y, 0),
                new GeoPoint3(125, y, 0),
                new GeoPoint3(60, y + 5, 0),
                words,
                null
            )
            {
                DimBlock = NewBlock(database, "*D"),
            };

        /// <summary>
        /// LEAF holds a text, an MTEXT with formatting, a dimension that reads its measure, a table, a multileader, a text on a frozen
        /// layer and an attribute definition, every one with M20 in it; ASSY holds a text and three INSERTs of LEAF, one on a frozen
        /// layer; the model holds two INSERTs of ASSY, three of LEAF (one with a visible attribute and one hidden), an external
        /// reference and a text.
        /// </summary>
        private static CadDocument Plan(out Dictionary<string, string> labels)
        {
            DxfDatabase database = EditingDrawings.BlankWithMLeaderStyle().Database;
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "FROZ", IsFrozen = true });
            labels = new Dictionary<string, string>(StringComparer.Ordinal);

            DxfBlockTableRecord leaf = NewBlock(database, "LEAF");
            Put(leaf, labels, "leafText", new DxfDBText { TextString = "Leaf M20 and M20", Height = 2.5 });
            Put(leaf, labels, "leafMText", new DxfMText { Contents = "{\\fArial|b1;Plate M20}", TextHeight = 2.5 });
            Put(leaf, labels, "leafDim", Dimension(database, 20, "<> M20 TYP"));
            Put(leaf, labels, "leafMeasured", Dimension(database, 40, string.Empty));
            var table = Put(leaf, labels, "leafTable", new DxfTable(new GeoPoint3(0, 60, 0), 2, 2, 8, 30));
            table.SetTextString(0, 0, "Item");
            table.SetTextString(0, 1, "M20 bolt");
            table.SetTextString(1, 1, "M20 nut and M20 washer");
            var note = Put(leaf, labels, "leafNote", new DxfMLeader());
            note.MText = new DxfMText
            {
                Contents = "Note M20",
                Location = new GeoPoint3(10, 100, 0),
                TextHeight = 2.5,
            };
            Put(
                leaf,
                labels,
                "leafFrozen",
                new DxfDBText
                {
                    TextString = "Frozen M20",
                    Height = 2.5,
                    Layer = "FROZ",
                }
            );
            Put(
                leaf,
                labels,
                "leafDef",
                new DxfAttributeDefinition(new GeoPoint3(0, 5, 0), "DEFM20", "TAGM20", "PromptM20", null)
                {
                    Height = 2.5,
                }
            );

            DxfBlockTableRecord assy = NewBlock(database, "ASSY");
            Put(assy, labels, "assyText", new DxfDBText { TextString = "Assy M20", Height = 2.5 });
            Put(assy, labels, "assyLeaf1", new DxfBlockReference(new GeoPoint3(0, 0, 0), leaf));
            Put(assy, labels, "assyLeaf2", new DxfBlockReference(new GeoPoint3(200, 0, 0), leaf));
            Put(
                assy,
                labels,
                "assyFrozenLeaf",
                new DxfBlockReference(new GeoPoint3(400, 0, 0), leaf) { Layer = "FROZ" }
            );

            DxfBlockTableRecord model = database.ModelSpace;
            Put(model, labels, "assy1", new DxfBlockReference(new GeoPoint3(0, 0, 0), assy));
            Put(model, labels, "assy2", new DxfBlockReference(new GeoPoint3(1000, 0, 0), assy));
            Put(model, labels, "leaf1", new DxfBlockReference(new GeoPoint3(0, 500, 0), leaf));

            DxfBlockReference leaf2 = Put(
                model,
                labels,
                "leaf2",
                new DxfBlockReference(new GeoPoint3(300, 500, 0), leaf)
            );
            DxfBlockReference leaf3 = Put(
                model,
                labels,
                "leaf3",
                new DxfBlockReference(new GeoPoint3(600, 500, 0), leaf)
            );

            foreach (DxfBlockReference insert in new[] { leaf2, leaf3 })
            {
                var attribute = new DxfAttributeReference();
                attribute.SetAttributeFromBlock(leaf.OfType<DxfAttributeDefinition>().Single(), insert.BlockTransform);
                attribute.TextString = insert == leaf2 ? "Attr M20 two" : "Attr M20 three";
                attribute.Invisible = insert == leaf3;
                insert.AttributeCollection.AppendAttribute(attribute);
                labels[attribute.Handle] = insert == leaf2 ? "attrTwo" : "attrThree";
            }

            DxfBlockTableRecord xref = database.AttachXref("plan.dwg", "XREF_PLAN");
            xref.AppendEntity(new DxfDBText { TextString = "Xref M20", Height = 2.5 });
            Put(model, labels, "xref", new DxfBlockReference(new GeoPoint3(0, 900, 0), xref));
            Put(model, labels, "top", new DxfDBText { TextString = "Top M20", Height = 2.5 });

            return CadDocument.From(database, "find-blocks.dxf");
        }

        private string[] Lines(
            CadDocument document,
            string what,
            CadFindOptions options,
            IReadOnlyDictionary<string, string> labels
        )
        {
            string[] lines = CadFind
                .Find(document, what, options, CadFindScope.EntireDrawing)
                .Select(result => Line(result, labels))
                .ToArray();
            _output.WriteLine(
                "== "
                    + what
                    + " "
                    + options.SearchBlocks
                    + options.IgnoreHidden
                    + options.WholeWords
                    + options.UseWildcards
                    + options.Text
                    + options.DimensionText
                    + options.TableText
                    + options.BlockAttributes
            );
            foreach (string line in lines)
            {
                _output.WriteLine("            \"" + line.Replace("\\", "\\\\") + "\",");
            }

            return lines;
        }

        [Fact]
        public void Find_OverNestedBlocks_GivesEachInsertTheMatchesOfItsBlock_InTheOrderOfTheWalk()
        {
            CadDocument document = Plan(out Dictionary<string, string> labels);

            string[] lines = Lines(document, "M20", new CadFindOptions(), labels);
            Assert.Equal(Expected.Nested, lines);
        }

        [Fact]
        public void Find_WithBlocksNotSearched_GivesOnlyTheAttributesAndTheSpaces()
        {
            CadDocument document = Plan(out Dictionary<string, string> labels);

            string[] lines = Lines(document, "M20", new CadFindOptions { SearchBlocks = false }, labels);

            Assert.Equal(Expected.NoBlocks, lines);
        }

        [Fact]
        public void Find_WithHiddenThingsSearchedToo_GivesTheFrozenLayerAndTheHiddenAttribute()
        {
            CadDocument document = Plan(out Dictionary<string, string> labels);

            string[] lines = Lines(document, "M20", new CadFindOptions { IgnoreHidden = false }, labels);

            Assert.Equal(Expected.Hidden, lines);
        }

        [Fact]
        public void Find_WithTextTypesLeftOut_GivesTheOthersOfEachBlockOnly()
        {
            CadDocument document = Plan(out Dictionary<string, string> labels);

            string[] dimensions = Lines(
                document,
                "M20",
                new CadFindOptions
                {
                    Text = false,
                    TableText = false,
                    BlockAttributes = false,
                },
                labels
            );
            string[] tables = Lines(
                document,
                "M20",
                new CadFindOptions
                {
                    Text = false,
                    DimensionText = false,
                    BlockAttributes = false,
                },
                labels
            );

            Assert.Equal(Expected.DimensionsOnly, dimensions);
            Assert.Equal(Expected.TablesOnly, tables);
        }

        [Fact]
        public void Find_WithWholeWordsAndWildcards_GivesWhatItGaveForEachInsert()
        {
            CadDocument document = Plan(out Dictionary<string, string> labels);

            string[] words = Lines(document, "M20", new CadFindOptions { WholeWords = true, MatchCase = true }, labels);
            string[] wild = Lines(document, "M2?*t", new CadFindOptions { UseWildcards = true }, labels);

            Assert.Equal(Expected.WholeWords, words);
            Assert.Equal(Expected.Wild, wild);
        }

        [Fact]
        public void ReplaceAll_OverTheResultsOfManyInserts_ChangesEachTextOnce_InOneUndoStep()
        {
            CadDocument document = Plan(out _);
            var options = new CadFindOptions();
            IReadOnlyList<CadFindResult> found = CadFind.Find(document, "M20", options, CadFindScope.EntireDrawing);
            CadUndoStep before = document.NextUndo;

            Assert.True(CadFind.ReplaceAll(document, found, "M20", "M24", options).Succeeded);

            Assert.Equal("FIND", document.NextUndo.Name);
            Assert.NotSame(before, document.NextUndo);
            Assert.Empty(CadFind.Find(document, "M20", options, CadFindScope.EntireDrawing));
            IReadOnlyList<CadFindResult> now = CadFind.Find(document, "M24", options, CadFindScope.EntireDrawing);
            Assert.Equal(found.Count, now.Count);
            Assert.Equal(found.Select(r => r.Count), now.Select(r => r.Count));
            Assert.Equal(found.Select(r => r.Handle), now.Select(r => r.Handle));
            Assert.Equal(
                found.Select(r => r.Location + "|" + r.Text.Replace("M20", "M24")),
                now.Select(r => r.Location + "|" + r.Text)
            );
        }

        [Fact]
        public void ReplaceAll_InATable_ChangesEachCell_AndDrawsTheTableWithTheNewWords()
        {
            var database = new DxfDatabase("AC1027");
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 4, 3, 8, 40);
            database.ModelSpace.AppendEntity(table);
            string[] words =
            {
                "Item",
                "Size",
                "Note",
                "Bolt M20",
                "M20 x 60",
                "keep",
                "Nut M20",
                "plain",
                "M20 M20",
                "end",
                "last",
                "M20",
            };

            for (int i = 0; i < words.Length; i++)
            {
                table.SetTextString(i / 3, i % 3, words[i]);
            }

            CadDocument document = CadDocument.From(database, "table-replace.dxf");
            var options = new CadFindOptions();
            IReadOnlyList<CadFindResult> found = CadFind.Find(document, "M20", options, CadFindScope.EntireDrawing);
            Assert.Equal(5, found.Count);
            CadUndoStep before = document.NextUndo;

            Assert.True(CadFind.ReplaceAll(document, found, "M20", "M24", options).Succeeded);

            Assert.Equal(
                words.Select(w => w.Replace("M20", "M24")).ToArray(),
                Enumerable.Range(0, words.Length).Select(i => table.TextString(i / 3, i % 3)).ToArray()
            );
            string[] drawn = table.BlockTableRecord.OfType<DxfMText>().Select(m => m.Contents).ToArray();
            Assert.Contains("Bolt M24", drawn);
            Assert.Contains("M24 x 60", drawn);
            Assert.Contains("Nut M24", drawn);
            Assert.Contains("M24 M24", drawn);
            Assert.DoesNotContain(drawn, d => d.Contains("M20"));
            Assert.Equal("FIND", document.NextUndo.Name);
            Assert.NotSame(before, document.NextUndo);

            Assert.True(document.Undo());
            var back = (DxfTable)document.FindEntity(table.Handle);
            Assert.Equal("Bolt M20", back.TextString(1, 0));
            Assert.Equal("M20 M20", back.TextString(2, 2));
        }

        /// <summary>A drawing whose blocks hold each other, as a damaged file can: A holds a text, an INSERT of itself and one of B; B a text and one of A.</summary>
        private static CadDocument Loops(out Dictionary<string, string> labels)
        {
            string a = TestDrawings.Block(
                "A",
                TestDrawings.Text(0, 0, 2.5, "A M20", handle: "A1"),
                TestDrawings.Insert("A", 20, 0, handle: "A2"),
                TestDrawings.Insert("B", 40, 0, handle: "A3")
            );
            string b = TestDrawings.Block(
                "B",
                TestDrawings.Text(0, 0, 2.5, "B M20", handle: "B1"),
                TestDrawings.Insert("A", 20, 0, handle: "B2")
            );
            DxfDatabase database = TestDrawings.Drawing(
                null,
                a + b,
                TestDrawings.Insert("A", 0, 0, handle: "M1"),
                TestDrawings.Insert("B", 100, 0, handle: "M2"),
                TestDrawings.Insert("A", 200, 0, handle: "M3")
            );
            labels = new Dictionary<string, string>(StringComparer.Ordinal);
            return CadDocument.From(database, "loops.dxf");
        }

        [Fact]
        public void Find_OverBlocksThatHoldEachOther_GivesWhatTheWalkOfEachInsertGave()
        {
            CadDocument document = Loops(out Dictionary<string, string> labels);

            string[] lines = Lines(document, "M20", new CadFindOptions(), labels);

            Assert.Equal(Expected.Loops, lines);
        }

        /// <summary>A drawing of 15 blocks, each with a text and an INSERT of the next: the walk goes 12 deep and no further.</summary>
        private static CadDocument Chain(out Dictionary<string, string> labels)
        {
            var blocks = new System.Text.StringBuilder();

            for (int i = 0; i < 15; i++)
            {
                string next = i < 14 ? TestDrawings.Insert("N" + (i + 1), 10, 0, handle: "I" + i) : string.Empty;
                blocks.Append(
                    TestDrawings.Block(
                        "N" + i,
                        TestDrawings.Text(0, 0, 2.5, "Level " + i + " M20", handle: "T" + i),
                        next
                    )
                );
            }

            DxfDatabase database = TestDrawings.Drawing(
                null,
                blocks.ToString(),
                TestDrawings.Insert("N0", 0, 0, handle: "M1"),
                TestDrawings.Insert("N3", 0, 100, handle: "M2"),
                TestDrawings.Insert("N0", 0, 200, handle: "M3")
            );
            labels = new Dictionary<string, string>(StringComparer.Ordinal);
            return CadDocument.From(database, "chain.dxf");
        }

        [Fact]
        public void Find_OverAChainOfBlocksDeeperThanTheLimit_StopsAtTheLimitForEveryWayIn()
        {
            CadDocument document = Chain(out Dictionary<string, string> labels);

            string[] lines = Lines(document, "M20", new CadFindOptions(), labels);

            Assert.Equal(Expected.Chain, lines);
        }

        /// <summary>The results the walk of every INSERT gave before a block was read once, as the first test of each reads them: the INSERT, the block, the kind, the words, how many times, the object, the cell, the part, whether Replace may change it.</summary>
        private static class Expected
        {
            internal static readonly string[] Nested =
            {
                "assy1|ASSY|Text|Assy M20|1|assyText|-1,-1||True",
                "assy1|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy1|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy1|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy1|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy2|ASSY|Text|Assy M20|1|assyText|-1,-1||True",
                "assy2|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy2|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy2|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy2|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf1|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "leaf1|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "leaf1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf2|Model|Attribute|Attr M20 two|1|attrTwo|-1,-1||True",
                "leaf2|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "leaf2|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "leaf2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf3|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "leaf3|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "leaf3|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf3|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf3|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "top|Model|Text|Top M20|1|top|-1,-1||True",
            };

            internal static readonly string[] NoBlocks =
            {
                "leaf2|Model|Attribute|Attr M20 two|1|attrTwo|-1,-1||True",
                "top|Model|Text|Top M20|1|top|-1,-1||True",
            };

            internal static readonly string[] Hidden =
            {
                "assy1|ASSY|Text|Assy M20|1|assyText|-1,-1||True",
                "assy1|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy1|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy1|LEAF|Text|Frozen M20|1|leafFrozen|-1,-1||True",
                "assy1|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy1|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy1|LEAF|Text|Frozen M20|1|leafFrozen|-1,-1||True",
                "assy1|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy1|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy1|LEAF|Text|Frozen M20|1|leafFrozen|-1,-1||True",
                "assy2|ASSY|Text|Assy M20|1|assyText|-1,-1||True",
                "assy2|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy2|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy2|LEAF|Text|Frozen M20|1|leafFrozen|-1,-1||True",
                "assy2|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy2|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy2|LEAF|Text|Frozen M20|1|leafFrozen|-1,-1||True",
                "assy2|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy2|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy2|LEAF|Text|Frozen M20|1|leafFrozen|-1,-1||True",
                "leaf1|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "leaf1|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "leaf1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf1|LEAF|Text|Frozen M20|1|leafFrozen|-1,-1||True",
                "leaf2|Model|Attribute|Attr M20 two|1|attrTwo|-1,-1||True",
                "leaf2|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "leaf2|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "leaf2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf2|LEAF|Text|Frozen M20|1|leafFrozen|-1,-1||True",
                "leaf3|Model|Attribute|Attr M20 three|1|attrThree|-1,-1||True",
                "leaf3|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "leaf3|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "leaf3|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf3|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf3|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf3|LEAF|Text|Frozen M20|1|leafFrozen|-1,-1||True",
                "top|Model|Text|Top M20|1|top|-1,-1||True",
            };

            internal static readonly string[] DimensionsOnly =
            {
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf3|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf3|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
            };

            internal static readonly string[] TablesOnly =
            {
                "assy1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf3|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
            };

            internal static readonly string[] WholeWords =
            {
                "assy1|ASSY|Text|Assy M20|1|assyText|-1,-1||True",
                "assy1|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy1|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy1|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy1|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy2|ASSY|Text|Assy M20|1|assyText|-1,-1||True",
                "assy2|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy2|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "assy2|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "assy2|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "assy2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf1|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "leaf1|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "leaf1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf1|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf1|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf2|Model|Attribute|Attr M20 two|1|attrTwo|-1,-1||True",
                "leaf2|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "leaf2|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "leaf2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf2|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf2|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "leaf3|LEAF|Text|Leaf M20 and M20|2|leafText|-1,-1||True",
                "leaf3|LEAF|MText|Plate M20|1|leafMText|-1,-1||True",
                "leaf3|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf3|LEAF|Table cell|M20 nut and M20 washer|2|leafTable|1,1||True",
                "leaf3|LEAF|Multileader|Note M20|1|leafNote|-1,-1||True",
                "top|Model|Text|Top M20|1|top|-1,-1||True",
            };

            internal static readonly string[] Wild =
            {
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Table cell|M20 nut and M20 washer|1|leafTable|1,1||True",
                "assy1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy1|LEAF|Table cell|M20 nut and M20 washer|1|leafTable|1,1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|1|leafTable|1,1||True",
                "assy2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "assy2|LEAF|Table cell|M20 nut and M20 washer|1|leafTable|1,1||True",
                "leaf1|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf1|LEAF|Table cell|M20 nut and M20 washer|1|leafTable|1,1||True",
                "leaf2|Model|Attribute|Attr M20 two|1|attrTwo|-1,-1||True",
                "leaf2|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf2|LEAF|Table cell|M20 nut and M20 washer|1|leafTable|1,1||True",
                "leaf3|LEAF|Dimension|125.0000 M20 TYP|1|leafDim|-1,-1||True",
                "leaf3|LEAF|Table cell|M20 nut and M20 washer|1|leafTable|1,1||True",
            };

            internal static readonly string[] Loops =
            {
                "M1|A|Text|A M20|1|A1|-1,-1||True",
                "M1|B|Text|B M20|1|B1|-1,-1||True",
                "M2|B|Text|B M20|1|B1|-1,-1||True",
                "M2|A|Text|A M20|1|A1|-1,-1||True",
                "M3|A|Text|A M20|1|A1|-1,-1||True",
                "M3|B|Text|B M20|1|B1|-1,-1||True",
            };

            internal static readonly string[] Chain =
            {
                "M1|N0|Text|Level 0 M20|1|T0|-1,-1||True",
                "M1|N1|Text|Level 1 M20|1|T1|-1,-1||True",
                "M1|N2|Text|Level 2 M20|1|T2|-1,-1||True",
                "M1|N3|Text|Level 3 M20|1|T3|-1,-1||True",
                "M1|N4|Text|Level 4 M20|1|T4|-1,-1||True",
                "M1|N5|Text|Level 5 M20|1|T5|-1,-1||True",
                "M1|N6|Text|Level 6 M20|1|T6|-1,-1||True",
                "M1|N7|Text|Level 7 M20|1|T7|-1,-1||True",
                "M1|N8|Text|Level 8 M20|1|T8|-1,-1||True",
                "M1|N9|Text|Level 9 M20|1|T9|-1,-1||True",
                "M1|N10|Text|Level 10 M20|1|T10|-1,-1||True",
                "M1|N11|Text|Level 11 M20|1|T11|-1,-1||True",
                "M2|N3|Text|Level 3 M20|1|T3|-1,-1||True",
                "M2|N4|Text|Level 4 M20|1|T4|-1,-1||True",
                "M2|N5|Text|Level 5 M20|1|T5|-1,-1||True",
                "M2|N6|Text|Level 6 M20|1|T6|-1,-1||True",
                "M2|N7|Text|Level 7 M20|1|T7|-1,-1||True",
                "M2|N8|Text|Level 8 M20|1|T8|-1,-1||True",
                "M2|N9|Text|Level 9 M20|1|T9|-1,-1||True",
                "M2|N10|Text|Level 10 M20|1|T10|-1,-1||True",
                "M2|N11|Text|Level 11 M20|1|T11|-1,-1||True",
                "M2|N12|Text|Level 12 M20|1|T12|-1,-1||True",
                "M2|N13|Text|Level 13 M20|1|T13|-1,-1||True",
                "M2|N14|Text|Level 14 M20|1|T14|-1,-1||True",
                "M3|N0|Text|Level 0 M20|1|T0|-1,-1||True",
                "M3|N1|Text|Level 1 M20|1|T1|-1,-1||True",
                "M3|N2|Text|Level 2 M20|1|T2|-1,-1||True",
                "M3|N3|Text|Level 3 M20|1|T3|-1,-1||True",
                "M3|N4|Text|Level 4 M20|1|T4|-1,-1||True",
                "M3|N5|Text|Level 5 M20|1|T5|-1,-1||True",
                "M3|N6|Text|Level 6 M20|1|T6|-1,-1||True",
                "M3|N7|Text|Level 7 M20|1|T7|-1,-1||True",
                "M3|N8|Text|Level 8 M20|1|T8|-1,-1||True",
                "M3|N9|Text|Level 9 M20|1|T9|-1,-1||True",
                "M3|N10|Text|Level 10 M20|1|T10|-1,-1||True",
                "M3|N11|Text|Level 11 M20|1|T11|-1,-1||True",
            };
        }
    }
}
