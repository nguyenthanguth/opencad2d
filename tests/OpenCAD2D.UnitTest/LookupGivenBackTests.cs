using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a dynamic block's description says of a Property Lookup Table, handed back to <c>edit_dynamic_block</c> as it stands,
    /// gives the same table: a cell of the block's own value, a point's two inputs, a table of two lookup properties; and what
    /// the edit refuses rather than lose.
    /// </summary>
    public class LookupGivenBackTests
    {
        /// <summary>A block B of a line 89 long and a mark above it, made dynamic by the spec.</summary>
        private static CadDocument Block(string spec)
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord
            {
                Name = "B",
                Origin = new GeoPoint3(0, 0, 0),
                Units = DxfUnits.Millimeters,
            };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(89, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(40, 10, 0), new GeoPoint3(50, 10, 0)));
            CadDocument document = CadDocument.From(database, "b.dxf");
            CadMake.Run(
                document,
                "make_dynamic",
                new CadMakeArgs().Set("block", "B").Set("spec", PlainBlockDrawings.Json(spec))
            );
            return document;
        }

        private static void Edit(CadDocument document, string changes) =>
            CadDynamicBlockMaker.Edit(document, "B", PlainBlockDrawings.Json(changes));

        private static CadDynamicParameterInfo Parameter(CadDocument document, string label) =>
            CadDynamicBlocks.Describe(document, "B").Parameters.Single(p => p.Labels[0] == label);

        private static string[] Rows(CadDocument document, string label) =>
            Parameter(document, label).LookupRows.Select(r => r.Label + "=" + string.Join("|", r.Cells)).ToArray();

        // The table as get_block gives it, written as the change that hands it back.
        private static string GivenBack(CadDocument document, string label)
        {
            CadDynamicParameterInfo info = Parameter(document, label);
            IEnumerable<string> rows = info.LookupRows.Select(r =>
                "{'label': '"
                + r.Label
                + "', 'values': ["
                + string.Join(", ", r.Cells.Select((c, i) => "'" + info.CellShown(i, c) + "'"))
                + "]}"
            );

            return "[{'op': 'change', 'name': '"
                + label
                + "', 'inputs': ["
                + string.Join(", ", info.LookupColumns.Select(c => "'" + c + "'"))
                + "], 'rows': ["
                + string.Join(", ", rows)
                + "]}]";
        }

        private const string Width =
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [89, 0],"
            + " 'valueSet': {'values': [89, 200]}},"
            + " {'kind': 'lookup', 'label': 'Size', 'at': [0, 30], 'inputs': ['W'],"
            + " 'rows': [{'label': 'Own', 'values': [89]}, {'label': 'Big', 'values': [200]}]}],"
            + " 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [0], 'frame': [80, -5, 95, 5]}]}";

        [Fact]
        public void ACellOfTheBlocksOwnValue_WrittenAsAutoCadWritesIt_IsGivenBack()
        {
            // AutoCAD writes 89.00000000000000 and leaves the block's own 89 out of the stored value list.
            string text = Block(Width).Database.ToText().Replace("\r\n", "\n");
            Assert.Contains("\n302\n89\n", text);
            Assert.Contains("\n175\n2\n144\n89\n144\n200\n", text);
            text = text.Replace("\n175\n2\n144\n89\n144\n200\n", "\n175\n1\n144\n200\n");
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(text.Replace("\n302\n89\n", "\n302\n89.00000000000000\n")),
                "b.dxf"
            );
            Assert.Equal(new[] { "Own=89.00000000000000", "Big=200" }, Rows(document, "Size"));

            Edit(document, GivenBack(document, "Size"));

            Assert.Equal(new[] { "Own=89.00000000000000", "Big=200" }, Rows(document, "Size"));
        }

        [Fact]
        public void APointsTwoInputs_AreNamedAndGivenBack()
        {
            CadDocument document = Block(
                "{'parameters': [{'kind': 'point', 'label': 'Q', 'at': [89, 0]},"
                    + " {'kind': 'lookup', 'label': 'Size', 'at': [0, 30], 'inputs': ['Q X', 'Q Y'],"
                    + " 'rows': [{'label': 'Here', 'values': [89, 0]}, {'label': 'Up', 'values': [89, 25]}]}],"
                    + " 'actions': [{'kind': 'move', 'parameter': 'Q', 'entities': [1]}]}"
            );
            Assert.Equal(new[] { "Q X", "Q Y" }, Parameter(document, "Size").LookupColumns);
            string[] had = Rows(document, "Size");

            Edit(document, GivenBack(document, "Size"));

            Assert.Equal(had, Rows(document, "Size"));
        }

        private const string Hand =
            "{'parameters': [{'kind': 'flip', 'label': 'Hand', 'from': [40, -10], 'to': [40, 20]},"
            + " {'kind': 'lookup', 'label': 'Size', 'at': [0, 30], 'inputs': ['Hand'],"
            + " 'rows': [{'label': 'Left', 'values': ['Not flipped']}, {'label': 'Right', 'values': ['Flipped']}]}],"
            + " 'actions': [{'kind': 'flip', 'parameter': 'Hand', 'entities': [1]}]}";

        [Theory]
        [InlineData("'Flipped,Not flipped'")]
        [InlineData("'0, 1'")]
        [InlineData("[0, 1]")]
        public void AListOfBothStatesOfAFlip_IsRefused(string value)
        {
            CadDocument document = Block(Hand);
            string[] had = Rows(document, "Size");

            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                Edit(
                    document,
                    "[{'op': 'change', 'name': 'Size', 'rows': [{'label': 'Both', 'values': [" + value + "]}]}]"
                )
            );

            Assert.Contains("Size: row 1: Hand does not take ", refused.Message);
            Assert.Equal(had, Rows(document, "Size"));
        }

        [Fact]
        public void AListOfBothStatesOfAFlip_TypedInTheTableWindow_FailsItsAudit()
        {
            CadDocument document = Block(Hand);
            CadCommandSession session = Session(document);
            session.Tolerance = GeometryHelper.Tolerance.Default;
            Run(session, "-BEDIT", "B");
            GeoPoint2 at = document
                .BlockEditor.Glyphs.Single(g => g.Label.StartsWith("Lookup") && !g.IsParameter)
                .Bolt.Value;
            string audit = null;

            void Change(object sender, CadUiRequestEventArgs e)
            {
                var table = (CadLookupTableRequest)e.Payload;
                table.Rows[0][0] = "Flipped, Not flipped";
                audit = table.Audit(out _, out _);
                e.Handled = true;
            }

            session.UiRequested += Change;
            Run(session, "BLOOKUPTABLE", FormattableString.Invariant($"{at.X},{at.Y}"));

            Assert.Equal("Invalid data for cell.", audit);
        }

        [Fact]
        public void NoRows_AndACycleOrderOfNothing_AreRefused_AndAnEmptyOrderClears()
        {
            CadDocument document = Block(Width);
            Edit(document, "[{'op': 'cycleOrder', 'grips': ['W end']}]");
            string[] had = Rows(document, "Size");

            InvalidOperationException rows = Assert.Throws<InvalidOperationException>(() =>
                Edit(document, "[{'op': 'change', 'name': 'Size', 'rows': []}]")
            );
            InvalidOperationException order = Assert.Throws<InvalidOperationException>(() =>
                Edit(document, "[{'op': 'cycleOrder', 'grips': null}]")
            );

            Assert.Equal("Size: rows replaces every row of the table, and needs one at least.", ErrorOf(rows));
            Assert.Contains("[] leaves none to cycle.", order.Message);
            Assert.Equal(had, Rows(document, "Size"));
            DxfBlockTableRecord block = document.Database.BlockTable["B"];
            Assert.Equal(new[] { "W end" }, CadDynamicBlockInfo.CyclingOrderOf(block));

            Edit(document, "[{'op': 'cycleOrder', 'grips': []}]");

            Assert.Empty(CadDynamicBlockInfo.CyclingOrderOf(document.Database.BlockTable["B"]));
        }

        // The message without the change's place before it.
        private static string ErrorOf(Exception refused) =>
            refused.Message.Substring(refused.Message.IndexOf("Size:", StringComparison.Ordinal));

        [Fact]
        public void ATableOfTwoLookupProperties_IsGivenBack_AndOneLeftOutIsRefused()
        {
            CadDocument document = TwoLookups();
            CadDynamicParameterInfo size = Parameter(document, "Size");
            Assert.Equal(new[] { "W", "Lookup1" }, size.LookupColumns);
            string[] had = Rows(document, "Size");
            Assert.Equal(new[] { "Own=89|Plain", "Big=200|Strong" }, had);

            Edit(document, GivenBack(document, "Size"));

            Assert.Equal(had, Rows(document, "Size"));

            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
                Edit(
                    document,
                    "[{'op': 'change', 'name': 'Size', 'inputs': ['W'], 'rows': [{'label': 'A', 'values': [89]}]}]"
                )
            );

            Assert.Contains("the table looks up Lookup1 too", refused.Message);
            Assert.Equal(had, Rows(document, "Size"));
        }

        // The table of Size given a column of a second lookup parameter, one with no action, in BLOOKUPTABLE's window.
        private static CadDocument TwoLookups()
        {
            CadDocument document = Block(
                "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [89, 0]},"
                    + " {'kind': 'lookup', 'label': 'Size', 'at': [0, 30], 'inputs': ['W'],"
                    + " 'rows': [{'label': 'Own', 'values': [89]}, {'label': 'Big', 'values': [200]}]}],"
                    + " 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [0], 'frame': [80, -5, 95, 5]}]}"
            );
            CadCommandSession session = Session(document);
            session.Tolerance = GeometryHelper.Tolerance.Default;
            Run(session, "-BEDIT", "B", "BPARAMETER", "looKup", "60,30", EditingDrawings.Enter);

            void Change(object sender, CadUiRequestEventArgs e)
            {
                var table = (CadLookupTableRequest)e.Payload;
                table.AddColumn(table.Available.Single(c => c.IsLookup));
                // The new column is an input of this table: the second property's text in each row.
                int added = table.Columns.Count - 1;
                table.Rows[0][added] = "Plain";
                table.Rows[1][added] = "Strong";
                Assert.Equal("No errors found.", table.Audit(out _, out _));
                table.Action = CadDialogAction.Ok;
                e.Handled = true;
            }

            session.UiRequested += Change;
            GeoPoint2 at = document
                .BlockEditor.Glyphs.Where(g => g.Label.StartsWith("Lookup") && !g.IsParameter)
                .First()
                .Bolt.Value;
            Run(session, "BLOOKUPTABLE", FormattableString.Invariant($"{at.X},{at.Y}"));
            session.UiRequested -= Change;
            Run(session, "BSAVE", "BCLOSE");
            return document;
        }

        [Fact]
        public void TheGripsGoBackToTheirPlaces_WithResetGrips()
        {
            // Both grips of W moved to x 7000, as MOVE of a grip leaves one.
            string text = Block(Width).Database.ToText().Replace("\r\n", "\n");
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(GripX.Replace(text, m => m.Groups[1].Value + "7000")),
                "b.dxf"
            );
            Assert.Equal(new[] { 7000.0, 7000.0 }, GripsX(document));

            Edit(document, "[{'op': 'change', 'name': 'W', 'resetGrips': true}]");

            Assert.Equal(new[] { 0.0, 89.0 }, GripsX(document));
        }

        // A linear grip's record up to its location's x.
        private static readonly Regex GripX = new Regex(
            "(\n *0\nBLOCKLINEARGRIP\n.*?\n1010\n)([^\n]*)",
            RegexOptions.Singleline
        );

        private static double[] GripsX(CadDocument document) =>
            GripX
                .Matches(document.Database.ToText().Replace("\r\n", "\n"))
                .Cast<Match>()
                .Select(m => double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))
                .OrderBy(x => x)
                .ToArray();

        [Fact]
        public void ALabelWithASpaceAfterIt_IsGivenBackWithIt()
        {
            // AutoCAD's Roller Bearing - Metric has the label "440 lbs ".
            string text = Block(Width).Database.ToText().Replace("\r\n", "\n");
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(text.Replace("\n302\nBig\n", "\n302\nBig \n")),
                "b.dxf"
            );
            Assert.Equal(new[] { "Own=89", "Big =200" }, Rows(document, "Size"));

            Edit(document, GivenBack(document, "Size"));

            Assert.Equal(new[] { "Own=89", "Big =200" }, Rows(document, "Size"));
        }

        [Fact]
        public void ALookupReadsAVisibilityStateAndAFlip_MadeWithTheSpec()
        {
            CadDocument document = Block(
                "{'parameters': [{'kind': 'flip', 'label': 'Hand', 'from': [40, -10], 'to': [40, 20]},"
                    + " {'kind': 'visibility', 'label': 'Vis', 'at': [0, 0], 'states': [{'name': 'A', 'entities': [0]},"
                    + " {'name': 'B', 'entities': [1]}]},"
                    + " {'kind': 'lookup', 'label': 'Size', 'at': [0, 30], 'inputs': ['Vis', 'Hand'],"
                    + " 'rows': [{'label': 'One', 'values': ['a', 'Not flipped']},"
                    + " {'label': 'Two', 'values': ['B', 1]}]}],"
                    + " 'actions': [{'kind': 'flip', 'parameter': 'Hand', 'entities': [1]}]}"
            );

            CadDynamicParameterInfo size = Parameter(document, "Size");

            Assert.Equal(
                new[] { "A|Not flipped", "B|Flipped" },
                size.LookupRows.Select(r => string.Join("|", r.Cells.Select((c, i) => size.CellShown(i, c))))
            );
        }
    }
}
