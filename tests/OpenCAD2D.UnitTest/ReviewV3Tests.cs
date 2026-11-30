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
    public class ReviewV3Tests : IDisposable
    {
        private readonly ScratchFolders _scratch = new ScratchFolders();

        public void Dispose() => _scratch.Dispose();

        private CadDocument LinkedTable(
            int rows,
            int columns,
            string csv,
            int row,
            int column,
            out string handle,
            out string file
        )
        {
            string folder = _scratch.Make("gh-v3-");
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

        // V4 L1: UNGROUP and GROUPEDIT offer the groups as AutoCAD does

        private static CadDocument LinesInGroups(
            string first,
            int[] inFirst,
            string second,
            int[] inSecond,
            out string[] lines
        )
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var made = new System.Collections.Generic.List<string>();

            for (int i = 0; i < 4; i++)
            {
                var line = new DxfLine(new GeoPoint3(0, i * 10, 0), new GeoPoint3(10, i * 10, 0));
                database.ModelSpace.AppendEntity(line);
                made.Add(line.Handle);
            }

            string[] handles = made.ToArray();
            lines = handles;
            CadDocument document = CadDocument.From(database, "groups.dxf");
            CadCommandSession session = Session(document);
            document.PickStyle = 0;
            Run(session, "-GROUP", Enter, first, "", inFirst.Select(i => handles[i]).ToArray(), Enter);
            Run(session, "-GROUP", Enter, second, "", inSecond.Select(i => handles[i]).ToArray(), Enter);
            document.PickStyle = 1;
            return document;
        }

        [Theory]
        [InlineData("G1", "G2", false, "G2")]
        [InlineData("ZZ", "AA", false, "AA")]
        [InlineData("G2", "G1", true, "G2")]
        public void UngroupOfAPreselection_OffersTheGroupOfTheNewestObjectFirst(
            string first,
            string second,
            bool firstHoldsTheNewer,
            string exploded
        )
        {
            // AutoCAD 2021, probes u1, u4 and u6 (four lines a, b, c, d made in turn, all selected, PICKSTYLE 1): the group of d is
            // offered first, whichever group was made first and whatever the names.
            CadDocument document = LinesInGroups(
                first,
                firstHoldsTheNewer ? new[] { 2, 3 } : new[] { 0, 1 },
                second,
                firstHoldsTheNewer ? new[] { 0, 1 } : new[] { 2, 3 },
                out string[] h
            );
            document.Selection.Set(new[] { h[0], h[1], h[2], h[3] });
            CadCommandSession session = Session(document);

            Run(session, "UNGROUP");
            Assert.Equal("Object is a member of more than one group [Accept/Next] <Accept>:", session.PromptText);
            Run(session, Enter);

            Assert.False(document.Database.GroupDictionary.Contains(exploded));
            Assert.Single(document.Groups());
        }

        [Theory]
        [InlineData("GA", "GZ", "GZ")]
        [InlineData("GZ", "GA", "GA")]
        public void UngroupOfOneObjectInTwoGroups_OffersTheGroupMadeLastFirst_WhateverTheNames(
            string first,
            string second,
            string exploded
        )
        {
            // AutoCAD 2021 (accoreconsole, PICKSTYLE 1, a click on the line c that both groups hold): the group made second comes first.
            CadDocument document = LinesInGroups(first, new[] { 2, 3 }, second, new[] { 0, 2 }, out string[] h);
            CadCommandSession session = Session(document);

            Run(session, "UNGROUP", new[] { h[2] });
            Assert.Equal("Object is a member of more than one group [Accept/Next] <Accept>:", session.PromptText);
            Run(session, Enter);

            Assert.False(document.Database.GroupDictionary.Contains(exploded));
            Assert.Single(document.Groups());
        }

        [Fact]
        public void GroupEditOfOneObjectInTwoGroups_OffersTheGroupMadeLastFirst()
        {
            CadDocument document = LinesInGroups("GA", new[] { 2, 3 }, "GZ", new[] { 0, 2 }, out string[] h);
            CadCommandSession session = Session(document);

            Run(session, "GROUPEDIT", new[] { h[2] });
            Run(session, Enter);
            Run(session, "REName", "NEWNAME", Enter);

            Assert.True(document.Database.GroupDictionary.Contains("NEWNAME"));
            Assert.True(document.Database.GroupDictionary.Contains("GA"));
            Assert.False(document.Database.GroupDictionary.Contains("GZ"));
        }

        // Review round 3

        [Fact]
        public void ATableBlockedByAMoveAlone_KeepsThePictureItHas_NotOneDrawnAnewFromItsCells()
        {
            CadDocument document = WithTable();
            DxfTable table = Assert.Single(All<DxfTable>(document.ModelSpace));

            // A mark in the picture that no drawing of the table from its cells would make.
            table.BlockTableRecord.AppendEntity(new DxfLine(new GeoPoint3(1, 1, 0), new GeoPoint3(2, 2, 0)));
            CadCommandSession session = Start(document);
            System.Collections.Generic.List<string> before = Drawn(document);

            Run(session, "-BLOCK", "BB", "mOde", "Convert to block", "105,50", Handles(document), Enter);

            Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(before, Drawn(document));
        }

        [Fact]
        public void ALinkThatGrowsWhereRowsCannotBePutInAfterItsBlock_IsRefused_AndTheRowsBelowAreNotWrittenOver()
        {
            CadDocument made = LinkedTable(6, 2, "Mark,Qty\r\nB-12,2\r\n", 1, 0, out string handle, out string file);
            Assert.True(CadTableEditor.SetText(made, handle, 5, 0, "Total").Succeeded);

            // The table as a file whose record holds no row heights keeps its cells but cannot take rows in.
            string[] lines = made.Database.ToText().Replace("\r\n", "\n").Split('\n');
            var kept = new System.Collections.Generic.List<string>();
            bool inTable = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() == "0")
                {
                    inTable = lines[i + 1].Trim() == "ACAD_TABLE";
                }

                if (!(inTable && lines[i].Trim() == "141"))
                {
                    kept.Add(lines[i]);
                    kept.Add(lines[i + 1]);
                }
            }

            CadDocument document = CadDocument.From(DxfDatabase.Parse(string.Join("\n", kept) + "\n"), "plan.dxf");
            DxfTable table = Assert.Single(All<DxfTable>(document.ModelSpace));
            Assert.False(table.CanInsertRow(3));
            DxfDataLink link = CadDataLinks.Find(document, "Parts");
            Assert.NotNull(link);

            File.WriteAllText(file, "Mark,Qty\r\nB-12,2\r\nB-13,3\r\nB-14,4\r\nB-15,5\r\nB-16,6\r\n");
            CadDataLinkRun run = CadDataLinks.Update(document, new[] { link });

            Assert.Equal(0, run.Succeeded);
            Assert.Equal(1, run.Failed);
            Assert.Equal("Total", Assert.Single(All<DxfTable>(document.ModelSpace)).TextString(5, 0));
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
