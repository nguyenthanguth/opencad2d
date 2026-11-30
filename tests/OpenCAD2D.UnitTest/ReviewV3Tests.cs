using System;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The faults of the second annotation review (V3): a data link that grows past the end of its table, a dimension blocked
    /// from the origin, a date at the edge of what DateTime holds, a number literal past a double.
    /// </summary>
    public class ReviewV3Tests
    {
        private static CadDocument LinkedTable(
            int rows,
            int columns,
            string csv,
            int row,
            int column,
            out string handle,
            out string file
        )
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-v3-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            file = Path.Combine(folder, "parts.csv");
            File.WriteAllText(file, csv);
            var database = new DxfDatabase("AC1032");

            if (database.TableStyleDictionary == null)
            {
                database.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            }

            database.TableStyleDictionary.SetAt("Standard", new DxfTableStyle());
            var table = new DxfTable(new GeoPoint3(0, 0, 0), rows, columns, 9.0, 30.0);
            database.ModelSpace.AppendEntity(table);
            CadDocument document = CadDocument.From(database, "plan.dxf");
            handle = table.Handle;
            Assert.True(
                CadDataLinks.Create(document, new CadDataLinkSettings { Name = "Parts", File = file }).Succeeded
            );
            Assert.True(CadDataLinks.LinkCells(document, handle, row, column, "Parts").Succeeded);
            return document;
        }

        private static DxfTable Table(CadDocument document, string handle) => (DxfTable)document.FindEntity(handle);

        // M1

        [Fact]
        public void ALinkThatGrowsPastTheEndOfATable_PutsRowsInAfterItsBlock_AsASmallerGrowthDoes()
        {
            CadDocument document = LinkedTable(
                6,
                2,
                "Mark,Qty\r\nB-12,2\r\n",
                1,
                0,
                out string handle,
                out string file
            );
            Assert.True(CadTableEditor.SetText(document, handle, 5, 0, "Total").Succeeded);
            Assert.True(CadTableEditor.InsertFormula(document, handle, 5, 1, "=Sum(B3:B5)").Succeeded);

            File.WriteAllText(file, "Mark,Qty\r\nB-12,2\r\nB-13,3\r\nB-14,4\r\nB-15,5\r\nB-16,6\r\n");
            Assert.Equal(1, CadDataLinks.Update(document, new[] { CadDataLinks.Find(document, "Parts") }).Succeeded);

            DxfTable grown = Table(document, handle);
            Assert.Equal(10, grown.NumRows);
            Assert.Equal("B-16", grown.TextString(6, 0));
            Assert.Equal("Total", grown.TextString(9, 0));
            Assert.Equal("=Sum(B3:B9)", grown.GetFormula(9, 1, 0));

            Assert.True(document.Undo());
            Assert.Equal(6, Table(document, handle).NumRows);
            Assert.Equal("Total", Table(document, handle).TextString(5, 0));
        }

        [Fact]
        public void ALinkThatGrowsPastTheLastColumnOfATable_PutsColumnsInAfterItsBlock_AsASmallerGrowthDoes()
        {
            CadDocument document = LinkedTable(
                3,
                4,
                "Mark,Qty\r\nB-12,2\r\n",
                0,
                0,
                out string handle,
                out string file
            );
            Assert.True(CadTableEditor.SetText(document, handle, 0, 2, "X").Succeeded);
            Assert.True(CadTableEditor.SetText(document, handle, 0, 3, "Y").Succeeded);
            Assert.True(CadTableEditor.InsertFormula(document, handle, 2, 0, "=D1").Succeeded);

            File.WriteAllText(file, "Mark,Qty,A,B,C\r\nB-12,2,a,b,c\r\n");
            Assert.Equal(1, CadDataLinks.Update(document, new[] { CadDataLinks.Find(document, "Parts") }).Succeeded);

            DxfTable grown = Table(document, handle);
            Assert.Equal(7, grown.NumColumns);
            Assert.Equal("C", grown.TextString(0, 4));
            Assert.Equal("X", grown.TextString(0, 5));
            Assert.Equal("Y", grown.TextString(0, 6));
            Assert.Equal("=G1", grown.GetFormula(2, 0, 0));
        }

        // M2

        private static CadCommandSession Start(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        /// <summary>The ends of the lines of a dimension's picture, as text.</summary>
        private static string[] Picture(DxfDimension dimension) =>
            dimension
                .DimBlock.OfType<DxfLine>()
                .Select(l =>
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "{0:0.###},{1:0.###};{2:0.###},{3:0.###}",
                        l.StartPoint.X,
                        l.StartPoint.Y,
                        l.EndPoint.X,
                        l.EndPoint.Y
                    )
                )
                .ToArray();

        [Fact]
        public void ADimensionBlockedFromTheOrigin_HasAPictureOfItsOwn_SoMovingTheOriginalLeavesTheBlocksAlone()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "dim.dxf");
            CadCommandSession session = Start(document);
            Run(session, "DIMLINEAR", P(100, 0), P(160, 0), P(130, -20));
            DxfDimension original = Assert.Single(All<DxfDimension>(document.ModelSpace));

            Run(
                session,
                "-BLOCK",
                "BB",
                "mOde",
                "Retain",
                "0,0",
                document.ModelSpace.Block.Select(e => e.Handle).ToArray(),
                Enter
            );

            DxfDimension copy = Assert.Single(document.Database.BlockTable["BB"].OfType<DxfDimension>());
            Assert.NotEqual(original.DimBlock.Name, copy.DimBlock.Name);
            string[] before = Picture(copy);
            Assert.NotEmpty(before);

            Run(session, "MOVE", new[] { original.Handle }, Enter, P(0, 0), P(50, 0));

            Assert.Equal(before, Picture(copy));
        }

        [Fact]
        public void ADimensionInABlockDefinition_ShowsAsSharingThePictureItDrawsWith()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "dim.dxf");
            Run(Start(document), "DIMLINEAR", P(100, 0), P(160, 0), P(130, -20));
            DxfDimension original = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Assert.False(CadPropertyEditor.SharesPicture(document.Database, original, original.DimBlock));

            var block = new DxfBlockTableRecord { Name = "BB" };
            document.Database.BlockTable.Add(block);
            var copy = (DxfDimension)original.Clone();
            copy.DimBlock = original.DimBlock;
            block.AppendEntity(copy);

            Assert.True(CadPropertyEditor.SharesPicture(document.Database, original, original.DimBlock));
        }

        // V4 M1: a table blocked in a turned UCS

        private static CadDocument WithTable()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var table = new DxfTable(new GeoPoint3(100, 50, 0), 3, 2, 10, 40);
            database.ModelSpace.AppendEntity(table);
            table.SetTextString(1, 0, "AB");
            table.RecomputeTableBlock();
            return CadDocument.From(database, "t.dxf");
        }

        private static System.Collections.Generic.List<string> Drawn(CadDocument document) =>
            PreviewTests
                .Shapes(document.GetDisplay(document.ModelSpace).Items)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();

        private static string[] Handles(CadDocument document) =>
            document.ModelSpace.Block.Select(e => e.Handle).ToArray();

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ATableConvertedToABlock_IsDrawnWhereItWas_AlsoInATurnedUcs(bool turned)
        {
            CadDocument document = WithTable();
            CadCommandSession session = Start(document);

            if (turned)
            {
                Run(session, "UCS", "Z", "30");
            }

            System.Collections.Generic.List<string> before = Drawn(document);

            Run(session, "-BLOCK", "BB", "mOde", "Convert to block", "0,0", Handles(document), Enter);

            Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(before, Drawn(document));
        }

        [Fact]
        public void ATableKeptByRetainInATurnedUcs_HasAPictureOfItsOwn_AndAnInsertOfTheBlockIsDrawnAsItWas()
        {
            CadDocument document = WithTable();
            CadCommandSession session = Start(document);
            Run(session, "UCS", "Z", "30");
            System.Collections.Generic.List<string> before = Drawn(document);

            Run(session, "-BLOCK", "BB", "mOde", "Retain", "0,0", Handles(document), Enter);

            DxfTable original = Assert.Single(All<DxfTable>(document.ModelSpace));
            DxfTable copy = Assert.Single(document.Database.BlockTable["BB"].OfType<DxfTable>());
            Assert.NotEqual(original.BlockTableRecord.Name, copy.BlockTableRecord.Name);
            Assert.Equal(before, Drawn(document));

            Run(session, "-INSERT", "BB", "0,0", "1", "1", "0");
            System.Collections.Generic.List<string> inserted = Drawn(document);

            foreach (string shape in before)
            {
                inserted.Remove(shape);
            }

            Assert.Equal(before, inserted);
        }

        // V4 M2: an OLE frame blocked in a turned UCS

        [Fact]
        public void AnOleFrameBlockedInATurnedUcs_IsKeptUprightInTheBlock_NotRefused()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out _);
            CadCommandSession session = Start(document);
            Run(session, "UCS", "Z", "30");

            Run(session, "-BLOCK", "BB", "mOde", "Convert to block", "5,5", Handles(document), Enter);

            Assert.True(document.Database.BlockTable.Has("BB"));
            DxfOle2Frame inside = Assert.Single(document.Database.BlockTable["BB"].OfType<DxfOle2Frame>());

            // The base point 5,5 is typed in the UCS turned 30 degrees: world (1.830, 6.830). The centre (30, 30) seen from it in
            // the UCS's axes is (35.981, 5.981), the frame still 40 by 20.
            double cos = Math.Cos(Math.PI / 6.0);
            double sin = Math.Sin(Math.PI / 6.0);
            double fromX = 30.0 - ((5.0 * cos) - (5.0 * sin));
            double fromY = 30.0 - ((5.0 * sin) + (5.0 * cos));
            GeoAabb3 box = inside.GeometricExtents;
            Assert.Equal((fromX * cos) + (fromY * sin), (box.Min.X + box.Max.X) / 2.0, 6);
            Assert.Equal((fromY * cos) - (fromX * sin), (box.Min.Y + box.Max.Y) / 2.0, 6);
            Assert.Equal(40.0, box.Max.X - box.Min.X, 6);
            Assert.Equal(20.0, box.Max.Y - box.Min.Y, 6);
        }

        [Fact]
        public void AnOleFrameWrittenByWblockInATurnedUcs_IsInTheFile_NotRefused()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-v3-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = OleFrameDisplayTests.Drawing(out _);
                CadCommandSession session = Start(document);
                Run(session, "UCS", "Z", "30");
                string file = Path.Combine(folder, "ole.dxf");

                Run(session, "-WBLOCK", file, Enter, "5,5", Handles(document), Enter);

                Assert.True(File.Exists(file));
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        // V4 L1: UNGROUP offers the groups in the order of the objects selected

        private static CadDocument TwoGroups(string first, string second, out string[] lines)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var made = new System.Collections.Generic.List<string>();

            for (int i = 0; i < 4; i++)
            {
                var line = new DxfLine(new GeoPoint3(0, i * 10, 0), new GeoPoint3(10, i * 10, 0));
                database.ModelSpace.AppendEntity(line);
                made.Add(line.Handle);
            }

            lines = made.ToArray();
            CadDocument document = CadDocument.From(database, "groups.dxf");
            CadCommandSession session = Session(document);
            document.PickStyle = 0;
            Run(session, "-GROUP", Enter, first, "", new[] { lines[0], lines[1] }, Enter);
            Run(session, "-GROUP", Enter, second, "", new[] { lines[2], lines[3] }, Enter);
            document.PickStyle = 1;
            return document;
        }

        [Theory]
        [InlineData("G1", "G2", "G2")]
        [InlineData("G2", "G1", "G1")]
        [InlineData("ZZ", "AA", "AA")]
        public void UngroupOfAPreselection_OffersTheGroupOfTheFirstObjectSelectedFirst(
            string first,
            string second,
            string exploded
        )
        {
            // The lines a, b are in the group made first, c, d in the one made second; the selection starts at d, so that it is
            // the group made second that comes first, as AutoCAD's probes u1, u4 and u6 offer it.
            CadDocument document = TwoGroups(first, second, out string[] h);
            document.Selection.Set(new[] { h[3], h[2], h[1], h[0] });
            CadCommandSession session = Session(document);

            Run(session, "UNGROUP");
            Assert.Equal("Object is a member of more than one group [Accept/Next] <Accept>:", session.PromptText);
            Run(session, Enter);

            Assert.False(document.Database.GroupDictionary.Contains(exploded));
            Assert.Single(document.Groups());
        }

        [Fact]
        public void UngroupOfAPick_OffersTheGroupsInTheOrderOfTheObjectsGiven_TheFirstOneFirst()
        {
            CadDocument document = TwoGroups("ZZ", "AA", out string[] h);
            CadCommandSession session = Session(document);

            Run(session, "UNGROUP", new[] { h[0], h[1], h[2], h[3] });
            Run(session, Enter);

            Assert.False(document.Database.GroupDictionary.Contains("ZZ"));
            Assert.True(document.Database.GroupDictionary.Contains("AA"));
        }

        // L1

        [Theory]
        [InlineData("$(edtime,5373485,YYYY)")]
        [InlineData("$(edtime,5373484.99999999,YYYY)")]
        [InlineData("$(edtime,5373484.9999999,YYYY-MO-DD HH:MM:SS)")]
        [InlineData("$(edtime,1721426,YYYY)")]
        [InlineData("$(edtime,1721425.99999999,YYYY)")]
        [InlineData("$(edtime,1721425.9999999,YYYY)")]
        public void AnEdtimeAtTheEdgeOfWhatDateTimeHolds_NeverThrows(string expression)
        {
            var diesel = new CadDiesel(name => null, new DateTime(2026, 11, 17), CultureInfo.InvariantCulture);
            string shown = null;

            Assert.Null(Record.Exception(() => shown = diesel.Evaluate(expression)));
            Assert.NotNull(shown);
        }

        [Fact]
        public void AnEdtimeOneDayPastTheLastDate_IsTheEdtimeError()
        {
            var diesel = new CadDiesel(name => null, new DateTime(2026, 11, 17), CultureInfo.InvariantCulture);

            Assert.Equal(" $(EDTIME,??) ", diesel.Evaluate("$(edtime,5373485,YYYY)"));
        }

        // L2

        [Theory]
        [InlineData("1/1e400")]
        [InlineData("1e400")]
        [InlineData("2*1e999")]
        [InlineData("-1e400")]
        public void ANumberLiteralPastADouble_IsNoNumberInAFieldFormula_OnEveryRuntime(string formula)
        {
            Assert.False(CadFieldFormula.TryEvaluate(formula, out _, out _));
        }

        [Theory]
        [InlineData("1/1e400")]
        [InlineData("1e400")]
        [InlineData("2*1e999")]
        public void ANumberLiteralPastADouble_IsNoNumberInATableFormula_OnEveryRuntime(string formula)
        {
            Assert.False(CadTableFormula.TryEvaluate(formula, (r, c) => null, (r, c) => false, 6, 5, out _, out _));
        }
    }
}
