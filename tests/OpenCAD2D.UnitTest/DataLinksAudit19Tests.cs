using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for the verified audit19 findings in DataLinks.</summary>
    public sealed class DataLinksAudit19Tests : IDisposable
    {
        private readonly ScratchFolders _scratch = new ScratchFolders();

        public void Dispose() => _scratch.Dispose();

        private string Folder() => _scratch.Make("gh-dl-a19-");

        // #14: Date serials at the DateTime.MaxValue boundary must return "#####", never throw
        [Fact]
        public void Row14_DateFormatAtMaxDateBoundaryReturnsHashesInsteadOfThrowing()
        {
            Assert.Equal("#####", CadNumberFormat.Format(2958466.0, "m/d/yyyy", false));
            Assert.Equal("#####", CadNumberFormat.Format(2958465.999999995, "m/d/yyyy", false));
            Assert.Equal("#####", CadNumberFormat.Format(2957004.0, "m/d/yyyy", true));
        }

        // #15: Number formatting handles >15 scientific decimals, >=100 decimals, double.Epsilon, and E- sign
        [Fact]
        public void Row15_NumberFormatHandlesExtremeDecimalsEpsilonAndEMinus()
        {
            Assert.Equal("1.2300000000000000E+00", CadNumberFormat.Format(1.23, "0.0000000000000000E+00", false));
            Assert.Equal(
                "1.23" + new string('0', 98),
                CadNumberFormat.Format(1.23, "0." + new string('0', 100), false)
            );
            Assert.Equal("4.94E-324", CadNumberFormat.Format(double.Epsilon, "0.00E+00", false));
            Assert.Equal("1.23E03", CadNumberFormat.Format(1234.5, "0.00E-00", false));
            Assert.Equal("1.23E-03", CadNumberFormat.Format(0.0012345, "0.00E-00", false));
        }

        // #16: General inside multi-section, color-tagged, or prefixed format codes formats the number
        [Fact]
        public void Row16_GeneralInsideSectionFormatsNumberInsteadOfLiteralWord()
        {
            Assert.Equal("42.5", CadNumberFormat.Format(42.5, "[Red]General", false));
            Assert.Equal("-42.5", CadNumberFormat.Format(-42.5, "[Red]General", false));
            Assert.Equal("42.5", CadNumberFormat.Format(42.5, "General;General;\"-\"", false));
            Assert.Equal("-42.5", CadNumberFormat.Format(-42.5, "General;-General;\"-\"", false));
            Assert.Equal("-", CadNumberFormat.Format(0.0, "General;-General;\"-\"", false));
            Assert.Equal("Qty: 42.5", CadNumberFormat.Format(42.5, "\"Qty: \"General", false));
        }

        // #36: CadDataLinkInfo.Message unescapes DXF caret sequences
        [Fact]
        public void Row36_DataLinkInfoMessageUnescapesCarets()
        {
            string folder = Folder();
            string sub = Path.Combine(folder, "^Archive");
            Directory.CreateDirectory(sub);
            string csv = Path.Combine(sub, "rev^1.csv");
            File.WriteAllText(csv, "A,B\r\n1,2\r\n");

            var doc = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(folder, "host.dxf"));
            Assert.True(CadDataLinks.Create(doc, new CadDataLinkSettings { Name = "CaretLink", File = csv }).Succeeded);
            DxfDataLink link = CadDataLinks.Find(doc, "CaretLink");
            File.Delete(csv);

            CadDataLinks.Update(doc, new[] { link });
            CadDataLinkInfo info = Assert.Single(CadDataLinks.List(doc));
            Assert.DoesNotContain("^^", info.Message);
            Assert.Contains(csv, info.Message);
        }

        // #37: Quoted or escaped @ and % do not trigger text-mode or percent scaling
        [Fact]
        public void Row37_QuotedOrEscapedAtAndPercentAreTreatedAsLiterals()
        {
            Assert.Equal("@12.50", CadNumberFormat.Format(12.5, "\"@\"0.00", false));
            Assert.Equal("@12.50", CadNumberFormat.Format(12.5, "\\@0.00", false));
            Assert.Equal("50.0%", CadNumberFormat.Format(50.0, "0.0\"%\"", false));
            Assert.Equal("50.0%", CadNumberFormat.Format(50.0, "0.0\\%", false));
        }

        // #38: Date AfterHour/BeforeSecond skips quoted strings, escapes, and bracket tags
        [Fact]
        public void Row38_DateMonthMinuteDisambiguationSkipsLiteralsAndBrackets()
        {
            // Serial 45000 = 2023-03-15 00:00:00
            Assert.Equal("2023-03 sales", CadNumberFormat.Format(45000.0, "yyyy-mm \"sales\"", false));
            Assert.Equal("03/15/2023", CadNumberFormat.Format(45000.0, "[$-fr-CH]mm/dd/yyyy", false));
            // 12:25
            Assert.Equal("12 hr 25", CadNumberFormat.Format(0.5 + 25.0 / 1440.0, "h\" hr \"mm", false));
        }

        // #39: CSV parser rejects malformed comma grouping like "255,0,0", "10,20", "3,14", "1,,000"
        [Fact]
        public void Row39_CsvRejectsNonThousandsCommaStringsAsNumbers()
        {
            CadSheet sheet = CadCsvFile.Parse("\"255,0,0\",\"10,20\",\"3,14\",\"1,,000\",\"1,234.5\"\r\n", "S");
            Assert.Equal(CadSheetCellKind.Text, sheet[0, 0].Kind);
            Assert.Equal("255,0,0", sheet[0, 0].Text);
            Assert.Equal(CadSheetCellKind.Text, sheet[0, 1].Kind);
            Assert.Equal(CadSheetCellKind.Text, sheet[0, 2].Kind);
            Assert.Equal(CadSheetCellKind.Text, sheet[0, 3].Kind);
            Assert.Equal(CadSheetCellKind.Number, sheet[0, 4].Kind);
            Assert.Equal(1234.5, sheet[0, 4].Number, 9);
        }

        // #40: Dynamic block angular properties are extracted in degrees
        [Fact]
        public void Row40_ExtractionConvertsDynamicBlockAngularPropertyToDegrees()
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "OC_ROT", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0));
            block.AppendEntity(line);
            DxfBlockRotationParameter rot = block.AddRotationParameter(
                "Angle",
                "Rotation",
                new GeoPoint3(0, 0, 0),
                30,
                0
            );
            block.AddRotateAction(rot, new[] { line });
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            CadDocument doc = CadDocument.From(db, "rot.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(doc, new[] { insert.Handle }, "Angle", "90").Succeeded);

            var settings = new CadExtractionSettings
            {
                SelectedTypes = new List<string> { "OC_ROT" },
                SelectedProperties = new List<string> { "Dynamic Block/Angle" },
            };
            CadExtractionResult result = CadExtraction.Run(doc, settings);
            Assert.Equal("90", result.Sheet[1, 2].Text);
            Assert.Equal(90.0, result.Sheet[1, 2].Number, 6);
        }

        // #41: Non-Count filters run before combining identical rows
        [Fact]
        public void Row41_ExtractionAppliesNonCountFiltersBeforeCombiningRows()
        {
            CadExtractionResult RunOrder(double firstLen, double secondLen)
            {
                var db = new DxfDatabase("AC1032");
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(firstLen, 0, 0)));
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(secondLen, 10, 0)));
                var doc = CadDocument.From(db, "order.dxf");
                var settings = new CadExtractionSettings
                {
                    SelectedTypes = new List<string> { "Line" },
                    SelectedProperties = new List<string> { "Geometry/Length" },
                    CombineIdenticalRows = true,
                };
                settings.Filters.Add(
                    new CadExtractionFilter("Geometry/Length", CadFilterCondition.Greater, "10.00002")
                );
                return CadExtraction.Run(doc, settings);
            }

            CadExtractionResult r1 = RunOrder(10.00001, 10.00004);
            CadExtractionResult r2 = RunOrder(10.00004, 10.00001);

            Assert.Equal(2, r1.Sheet.RowCount);
            Assert.Equal("1", r1.Sheet[1, 0].Text);
            Assert.Equal(2, r2.Sheet.RowCount);
            Assert.Equal("1", r2.Sheet[1, 0].Text);
        }

        // #42: CadExtraction.Types merges block names case-insensitively and ignores erased ATTDEFs
        [Fact]
        public void Row42_ExtractionTypesMergesBlockCaseAndIgnoresErasedAttdefs()
        {
            string folder = Folder();
            var dbA = new DxfDatabase("AC1032");
            var doorA = new DxfBlockTableRecord { Name = "Door" };
            dbA.BlockTable.Add(doorA);
            doorA.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            dbA.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), doorA));

            // Unused block with only an erased attribute definition
            var erasedAttrBlock = new DxfBlockTableRecord { Name = "GhostAttr" };
            dbA.BlockTable.Add(erasedAttrBlock);
            var attdef = new DxfAttributeDefinition
            {
                Tag = "OLD",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            erasedAttrBlock.AppendEntity(attdef);
            attdef.Erase();

            var dbB = new DxfDatabase("AC1032");
            var doorB = new DxfBlockTableRecord { Name = "DOOR" };
            dbB.BlockTable.Add(doorB);
            doorB.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            dbB.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), doorB));
            string fileB = Path.Combine(folder, "b.dxf");
            CadDocument.From(dbB, fileB).SaveAs(fileB);

            var docA = CadDocument.From(dbA, Path.Combine(folder, "a.dxf"));
            var settings = new CadExtractionSettings
            {
                IncludeCurrentDrawing = true,
                UsedOnly = false,
                Display = CadExtractionDisplay.BlocksOnly,
            };
            settings.Files.Add(fileB);

            IReadOnlyList<CadExtractionType> types = CadExtraction.Types(docA, settings, out _);
            CadExtractionType door = Assert.Single(types, t =>
                string.Equals(t.Name, "Door", StringComparison.OrdinalIgnoreCase)
            );
            Assert.Equal(2, door.Count);

            var runSettings = new CadExtractionSettings
            {
                IncludeCurrentDrawing = true,
                SelectedTypes = new List<string> { door.Name },
                SelectedProperties = new List<string> { "General/Layer" },
            };
            runSettings.Files.Add(fileB);
            CadExtractionResult extracted = CadExtraction.Run(docA, runSettings);
            Assert.Equal(2, extracted.Objects);

            settings.BlocksWithAttributesOnly = true;
            IReadOnlyList<CadExtractionType> withAttrs = CadExtraction.Types(docA, settings, out _);
            Assert.DoesNotContain(withAttrs, t => t.Name == "GhostAttr");
        }

        // #43: Update deduplicates handles; Write skips empty ApplyEdit when outcome.Count == 0
        [Fact]
        public void Row43_DataLinkUpdateDeduplicatesAndWriteSkipsEmptyEdit()
        {
            string folder = Folder();
            string csv = Path.Combine(folder, "data.csv");
            File.WriteAllText(csv, "A,B\r\n1,2\r\n");
            string host = Path.Combine(folder, "host.dxf");

            var doc = CadDocument.From(new DxfDatabase("AC1032"), host);
            Assert.True(
                CadDataLinks
                    .Create(
                        doc,
                        new CadDataLinkSettings
                        {
                            Name = "ReadOnly",
                            File = csv,
                            AllowWritingToSource = false,
                        }
                    )
                    .Succeeded
            );
            DxfDataLink readOnlyLink = CadDataLinks.Find(doc, "ReadOnly");
            File.Delete(csv);

            CadDataLinkRun upd = CadDataLinks.Update(doc, new[] { readOnlyLink, readOnlyLink });
            Assert.Equal(0, upd.Succeeded);
            Assert.Equal(1, upd.Failed);

            doc.SaveAs(host);
            Assert.False(doc.IsModified);
            // Reload so CanUndo starts false
            var clean = CadDocument.Open(host);
            DxfDataLink reloadedLink = CadDataLinks.Find(clean, "ReadOnly");
            CadDataLinkRun wr = CadDataLinks.Write(clean, new[] { reloadedLink });
            Assert.Equal(0, wr.Succeeded);
            Assert.Equal(0, wr.Failed);
            Assert.Equal(1, wr.NotAllowed);
            Assert.False(clean.CanUndo);
            Assert.False(clean.IsModified);
        }

        // #44: Workbook rejects NaN/Infinity in <v> and validates WriteBack bounds
        [Fact]
        public void Row44_WorkbookHandlesNonFiniteCellsAndValidatesWriteBackBounds()
        {
            string folder = Folder();
            string path = Path.Combine(folder, "nan.xlsx");
            var sheet = new CadSheet("Sheet1");
            sheet.Set(0, 0, new CadSheetCell(CadSheetCellKind.Number, "NaN", double.NaN));
            sheet.Set(0, 1, new CadSheetCell(CadSheetCellKind.Number, "Infinity", double.PositiveInfinity));
            CadWorkbook.Write(path, "Sheet1", sheet);

            CadSheet read = CadWorkbook.Open(path).ReadSheet("Sheet1");
            Assert.Equal("#NUM!", read[0, 0].Text);
            Assert.Equal("#NUM!", read[0, 1].Text);

            var small = new CadSheet("S");
            small.Set(0, 0, CadSheetCell.OfText("X"));
            Assert.Throws<ArgumentOutOfRangeException>(() => CadWorkbook.WriteBack(path, "Sheet1", -1, 0, small));
            Assert.Throws<ArgumentOutOfRangeException>(() => CadWorkbook.WriteBack(path, "Sheet1", 0, -1, small));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CadWorkbook.WriteBack(path, "Sheet1", CadSheetRange.MostRows, 0, small)
            );
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CadWorkbook.WriteBack(path, "Sheet1", 0, CadSheetRange.MostColumns, small)
            );
        }

        // #64: Extraction filter rejects NaN/Infinity as numeric and does not string-compare non-numeric cells against numeric bounds
        [Fact]
        public void Row64_ExtractionFilterRejectsNaNAndNonNumericCellsAgainstNumericBounds()
        {
            var db = new DxfDatabase("AC1032");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));

            var block = new DxfBlockTableRecord { Name = "PART" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            insert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference
                {
                    Tag = "COST",
                    TextString = "TBD",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.5,
                }
            );
            db.ModelSpace.AppendEntity(insert);
            var doc = CadDocument.From(db, "flt.dxf");

            var nanSettings = new CadExtractionSettings
            {
                SelectedTypes = new List<string> { "Line" },
                SelectedProperties = new List<string> { "Geometry/Length" },
            };
            nanSettings.Filters.Add(new CadExtractionFilter("Geometry/Length", CadFilterCondition.Greater, "NaN"));
            Assert.Equal(1, CadExtraction.Run(doc, nanSettings).Sheet.RowCount);

            var textVsNum = new CadExtractionSettings
            {
                SelectedTypes = new List<string> { "PART" },
                SelectedProperties = new List<string> { "Attribute/COST" },
            };
            textVsNum.Filters.Add(new CadExtractionFilter("Attribute/COST", CadFilterCondition.Greater, "100"));
            Assert.Equal(1, CadExtraction.Run(doc, textVsNum).Sheet.RowCount);

            // Text property reading as a number compared against a non-numeric bound keeps word comparison (layer "100" < "A").
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "100" });
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(5, 10, 0)) { Layer = "100" });
            var numTextVsWord = new CadExtractionSettings
            {
                SelectedTypes = new List<string> { "Line" },
                SelectedProperties = new List<string> { "General/Layer" },
                ExtractFromBlocks = false,
            };
            numTextVsWord.Filters.Add(new CadExtractionFilter("General/Layer", CadFilterCondition.Less, "A"));
            CadExtractionResult layerResult = CadExtraction.Run(doc, numTextVsWord);
            Assert.Contains(
                Enumerable.Range(1, layerResult.Sheet.RowCount - 1).Select(r => layerResult.Sheet[r, 2].Text),
                name => name == "100"
            );
        }

        // #65: CadSheetRange.TryParse only accepts $ before column letters or row digits
        [Fact]
        public void Row65_SheetRangeRejectsMisplacedDollarSigns()
        {
            Assert.True(CadSheetRange.TryParse("$A$1:$D$10", out _));
            Assert.True(CadSheetRange.TryParse("$A:$D", out _));
            Assert.True(CadSheetRange.TryParse("A$1", out _));
            Assert.True(CadSheetRange.TryParse("$A1", out _));

            Assert.False(CadSheetRange.TryParse("A$1$2", out _));
            Assert.False(CadSheetRange.TryParse("A$B1", out _));
            Assert.False(CadSheetRange.TryParse("$$$A$$$1$$$", out _));
            Assert.False(CadSheetRange.TryParse("A$", out _));
            Assert.False(CadSheetRange.TryParse("$$A1", out _));
        }
    }
}
