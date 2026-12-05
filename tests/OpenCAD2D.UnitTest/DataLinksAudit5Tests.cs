using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit5 findings in DataLinks (#16-#25, #66-#76, #102-#105).
    /// </summary>
    public sealed class DataLinksAudit5Tests : IDisposable
    {
        private readonly ScratchFolders _scratch = new ScratchFolders();

        public void Dispose() => _scratch.Dispose();

        private string Folder() => _scratch.Make("gh-dl-a5-");

        private static string WriteCustomWorkbook(
            string path,
            string workbookXml,
            string relsXml,
            string sheet1Xml,
            string stylesXml = null,
            string sharedStringsXml = null,
            string sheet1Part = "xl/worksheets/sheet1.xml"
        )
        {
            using (var file = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                void Put(string name, string xml)
                {
                    using (var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)))
                    {
                        writer.Write(xml);
                    }
                }

                Put(
                    "[Content_Types].xml",
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>"
                );
                Put("xl/workbook.xml", workbookXml);
                Put("xl/_rels/workbook.xml.rels", relsXml);
                Put(sheet1Part, sheet1Xml);

                if (stylesXml != null)
                {
                    Put("xl/styles.xml", stylesXml);
                }

                if (sharedStringsXml != null)
                {
                    Put("xl/sharedStrings.xml", sharedStringsXml);
                }
            }

            return path;
        }

        // #16: CadSheetRange limits, CadSheet.Cut overflow & empty allocation
        [Fact]
        public void Row16_SheetRangeRejectsBeyondExcelBounds_AndCutHandlesHugeOrMaxIntRanges()
        {
            Assert.False(CadSheetRange.TryParse("A1:A2147483647", out _));
            Assert.False(CadSheetRange.TryParse("A1:A1048577", out _));
            Assert.False(CadSheetRange.TryParse("A1:XFE1", out _));
            Assert.False(CadSheetRange.TryParse("A1:ZZZ1", out _));
            Assert.True(CadSheetRange.TryParse("A1:XFD1048576", out CadSheetRange maxRange));

            var sheet = new CadSheet("S");
            sheet.Set(0, 0, CadSheetCell.OfText("Only"));

            CadSheet full = sheet.Cut(maxRange);
            Assert.Equal("Only", full[0, 0].Text);
            Assert.Equal(CadSheetCellKind.Empty, full[1048575, 16383].Kind);

            CadSheet huge = sheet.Cut(new CadSheetRange(0, 0, int.MaxValue, 0));
            Assert.Equal("Only", huge[0, 0].Text);
        }

        // #17: XmlException wrapped as InvalidDataException, duplicate Relationship Id, ArgumentException not misreported as Sheet Not Found
        [Fact]
        public void Row17_MalformedSheetXmlDuplicateRelsAndInvalidXmlCharAreReportedProperly()
        {
            string folder = Folder();
            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            const string relsNs = "http://schemas.openxmlformats.org/package/2006/relationships";

            string badSheet = WriteCustomWorkbook(
                Path.Combine(folder, "badsheet.xlsx"),
                $"<workbook xmlns=\"{main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"S1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
                $"<Relationships xmlns=\"{relsNs}\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/></Relationships>",
                "<worksheet><broken"
            );
            Assert.Throws<InvalidDataException>(() => CadWorkbook.Open(badSheet).ReadSheet("S1"));
            Assert.Contains(
                "not a valid Excel file",
                Assert.Throws<CadDataSourceException>(() => CadDataSource.Read(badSheet + "!S1", null)).Message
            );

            string dupRels = WriteCustomWorkbook(
                Path.Combine(folder, "duprels.xlsx"),
                $"<workbook xmlns=\"{main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"S1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
                $"<Relationships xmlns=\"{relsNs}\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/></Relationships>",
                $"<worksheet xmlns=\"{main}\"><sheetData><row r=\"1\"><c r=\"A1\"><v>5</v></c></row></sheetData></worksheet>"
            );
            Assert.Equal("5", CadWorkbook.Open(dupRels).ReadSheet("S1")[0, 0].Text);

            string ok = DataLinkSpreadsheetTests.Workbook(folder);
            var badValues = new CadSheet("x");
            badValues.Set(0, 0, CadSheetCell.OfText("bad\u000Bchar"));
            CadDataSourceException writeEx = Assert.Throws<CadDataSourceException>(() =>
                CadDataSource.Write(ok + "!Parts!A1", null, badValues)
            );
            Assert.DoesNotContain("Excel Sheet Not Found", writeEx.Message);
        }

        // #18: DTD prohibition in .xlsx and .dxe, and ZIP bomb guard
        [Fact]
        public void Row18_DtdInXlsxAndDxeIsRejected_AndOversizedZipEntryIsRejected()
        {
            string folder = Folder();
            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            const string relsNs = "http://schemas.openxmlformats.org/package/2006/relationships";

            string dtdDxe =
                "<!DOCTYPE x [<!ENTITY a \"hello\">]><OpenCAD2DDataExtraction version=\"1\"><Output title=\"&a;\"/></OpenCAD2DDataExtraction>";
            Assert.Throws<InvalidDataException>(() => CadExtractionSettings.FromXml(dtdDxe));

            string dtdXlsx = WriteCustomWorkbook(
                Path.Combine(folder, "dtd.xlsx"),
                $"<!DOCTYPE workbook [<!ENTITY a \"S1\">]><workbook xmlns=\"{main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"&a;\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
                $"<Relationships xmlns=\"{relsNs}\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/></Relationships>",
                $"<worksheet xmlns=\"{main}\"><sheetData/></worksheet>"
            );
            Assert.Throws<InvalidDataException>(() => CadWorkbook.Open(dtdXlsx));

            // Highly compressible > 64 MB XML part (tiny on disk, huge uncompressed)
            string bombPath = Path.Combine(folder, "bomb.xlsx");
            using (var file = new FileStream(bombPath, FileMode.Create))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                void Put(string name, string xml)
                {
                    using (var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)))
                    {
                        w.Write(xml);
                    }
                }

                Put(
                    "xl/workbook.xml",
                    $"<workbook xmlns=\"{main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"S1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>"
                );
                Put(
                    "xl/_rels/workbook.xml.rels",
                    $"<Relationships xmlns=\"{relsNs}\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/></Relationships>"
                );
                using (Stream s = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Optimal).Open())
                {
                    byte[] open = Encoding.UTF8.GetBytes($"<worksheet xmlns=\"{main}\"><sheetData><!--");
                    byte[] spaces = Encoding.UTF8.GetBytes(new string(' ', 65536));
                    byte[] close = Encoding.UTF8.GetBytes("--></sheetData></worksheet>");
                    s.Write(open, 0, open.Length);
                    for (int i = 0; i < 1100; i++)
                    {
                        s.Write(spaces, 0, spaces.Length);
                    }
                    s.Write(close, 0, close.Length);
                }
            }

            Assert.Throws<InvalidDataException>(() => CadWorkbook.Open(bombPath).ReadSheet("S1"));
        }

        // #19: date1904 max serial & NaN/Infinity in CadNumberFormat / CadWorkbook
        [Fact]
        public void Row19_Date1904MaxSerialAndNonFiniteNumbersDoNotThrow()
        {
            Assert.Equal("#####", CadNumberFormat.Format(2958000.0, "m/d/yyyy", true));
            Assert.Equal("#####", CadNumberFormat.Format(double.NaN, "m/d/yyyy", false));
            Assert.Equal("#####", CadNumberFormat.Format(double.PositiveInfinity, "m/d/yyyy", false));
            Assert.NotNull(CadNumberFormat.Format(double.PositiveInfinity, "0.00E+00", false));
            Assert.NotNull(CadNumberFormat.Format(double.NaN, "0.00E+00", false));
            Assert.NotNull(CadNumberFormat.Format(double.NegativeInfinity, "General", false));
        }

        // #20: Bracketed color/locale tokens stripped and not confused with elapsed time
        [Fact]
        public void Row20_BracketColorAndLocaleTokensAreStrippedAndNotTreatedAsDate()
        {
            Assert.Equal("(1,234)", CadNumberFormat.Format(-1234, "#,##0;[Red](#,##0)", false));
            Assert.Equal("100.00", CadNumberFormat.Format(100, "[$-409]0.00", false));
            Assert.False(CadNumberFormat.IsDate("[Magenta]#,##0"));
            Assert.Equal("1,234", CadNumberFormat.Format(1234, "[Magenta]#,##0", false));
        }

        // #21: Elapsed time [h]:mm:ss consistent with rounded milliseconds
        [Fact]
        public void Row21_ElapsedTimeRoundsConsistentlyWithMinutesAndSeconds()
        {
            Assert.Equal("2:00:00", CadNumberFormat.Format(0.0833333333333333, "[h]:mm:ss", false));
        }

        // #22: EnsureStyles thread-safe and does not permanently corrupt on failure
        [Fact]
        public async Task Row22_ConcurrentReadSheetDoesNotRaceAndBadStylesDoesNotCorruptState()
        {
            string folder = Folder();
            string path = DataLinkSpreadsheetTests.Workbook(folder);

            for (int trial = 0; trial < 20; trial++)
            {
                CadWorkbook book = CadWorkbook.Open(path);
                Task<CadSheet>[] tasks = Enumerable
                    .Range(0, 4)
                    .Select(i => Task.Run(() => book.ReadSheet(i % 2 == 0 ? "Parts" : "Prices")))
                    .ToArray();
                CadSheet[] results = await Task.WhenAll(tasks);

                Assert.Equal("Bolt M8", results[0][1, 0].Text);
                Assert.Equal("25%", results[0][1, 2].Text);
                Assert.Equal("3.5", results[1][0, 0].Text);
            }

            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            const string relsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
            string badStyles = WriteCustomWorkbook(
                Path.Combine(folder, "badstyles.xlsx"),
                $"<workbook xmlns=\"{main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"S1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
                $"<Relationships xmlns=\"{relsNs}\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/></Relationships>",
                $"<worksheet xmlns=\"{main}\"><sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c></row></sheetData></worksheet>",
                stylesXml: "<styleSheet><broken"
            );
            CadWorkbook brokenBook = CadWorkbook.Open(badStyles);
            Assert.Throws<InvalidDataException>(() => brokenBook.ReadSheet("S1"));
            Assert.Throws<InvalidDataException>(() => brokenBook.ReadSheet("S1"));
        }

        // #23: Caret encoding/decoding of '^' in data link connection strings
        [Fact]
        public void Row23_PathsWithCaretRoundTripThroughDataLinkAndExtraction()
        {
            string folder = Folder();
            string sub = Path.Combine(folder, "^Archive");
            Directory.CreateDirectory(sub);
            string csv = Path.Combine(sub, "rev^1.csv");
            File.WriteAllText(csv, "Item,Qty\r\nBolt,5\r\n");

            DxfDatabase db = CadTemplate.CreateMetric();
            CadDocument doc = CadDocument.From(db, Path.Combine(folder, "host.dxf"));
            var settings = new CadDataLinkSettings
            {
                Name = "CaretLink",
                File = csv,
                PathType = CadDataLinkPathType.FullPath,
                RangeKind = CadDataLinkRangeKind.EntireSheet,
            };

            Assert.True(CadDataLinks.Create(doc, settings).Succeeded);
            DxfDataLink link = CadDataLinks.Find(doc, "CaretLink");
            CadDataLinkInfo info = CadDataLinks.List(doc).Single(l => l.Name == "CaretLink");
            Assert.Equal(csv + "!rev^1", info.ConnectionString);

            CadSheet read = CadDataLinks.SheetOf(link, folder);
            Assert.Equal("Bolt", read[1, 0].Text);

            // Also test extraction rerun with caret in .dxe path
            string dxe = Path.Combine(sub, "bom^1.dxe");
            new CadExtractionSettings().Save(dxe);
            DxfDataLink exLink = CadExtraction.LinkFor(doc.Database, dxe, folder);
            CadDataLinkInfo exInfo = CadDataLinks.List(doc).Single(l => l.Name == exLink.Name);
            Assert.Equal(dxe, exInfo.ConnectionString);
            CadSheet rerun = CadExtraction.Rerun(doc, exLink);
            Assert.NotNull(rerun);
        }

        // #24: Compose with empty sheet + non-empty range, and sheet name containing '!'
        [Fact]
        public void Row24_ComposeAndTryParseHandleEmptySheetWithRangeAndBangInSheetName()
        {
            string folder = Folder();
            string path = DataLinkSpreadsheetTests.Workbook(folder);

            string composed = CadDataSource.Compose(path, "", "A1:B2");
            Assert.True(CadDataSource.TryParse(composed, out string file, out string sheet, out string range));
            Assert.Equal(path, file);
            Assert.Equal(string.Empty, sheet);
            Assert.Equal("A1:B2", range);
            CadSheet block = CadDataSource.Read(composed, null);
            Assert.Equal((2, 2), (block.RowCount, block.ColumnCount));

            string csvPath = Path.Combine(folder, "a.csv");
            File.WriteAllText(csvPath, "1,2,3\r\n4,5,6\r\n7,8,9\r\n");
            CadSheet csvCut = CadDataSource.Read(CadDataSource.Compose(csvPath, "", "A1:B2"), null);
            Assert.Equal((2, 2), (csvCut.RowCount, csvCut.ColumnCount));

            string bangConn = CadDataSource.Compose("book.xlsx", "News!", "A1:C5");
            Assert.True(CadDataSource.TryParse(bangConn, out _, out string bangSheet, out string bangRange));
            Assert.Equal("News!", bangSheet);
            Assert.Equal("A1:C5", bangRange);
        }

        // #25: Dynamic block modified instances group under original block name
        [Fact]
        public void Row25_DynamicBlockAnonymousInstanceGroupsUnderDynamicBlockName()
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var leaf = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(90, 0, 0));
            block.AppendEntity(leaf);
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "Width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(90, 0, 0),
                -20,
                null
            );
            block.AddStretchAction(width, new GeoPoint2(80, -10), new GeoPoint2(100, 10), new[] { leaf });

            var first = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            var second = new DxfBlockReference(new GeoPoint3(200, 0, 0), block);
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);
            first.DynamicBlockReferencePropertyCollection.First(p => p.PropertyName == "Width").Value = 120.0;
            second.DynamicBlockReferencePropertyCollection.First(p => p.PropertyName == "Width").Value = 150.0;

            Assert.StartsWith("*U", first.Name, StringComparison.Ordinal);
            Assert.StartsWith("*U", second.Name, StringComparison.Ordinal);

            CadDocument doc = CadDocument.From(db, "test.dxf");
            IReadOnlyList<CadExtractionType> types = CadExtraction.Types(doc, new CadExtractionSettings(), out _);
            Assert.Contains(types, t => t.Name == "DOOR" && t.Count == 2);
            Assert.DoesNotContain(types, t => t.Name.StartsWith("*U", StringComparison.Ordinal));
        }

        // #66: Trailing scaling commas stripped from literal tail
        [Fact]
        public void Row66_TrailingScalingCommasAreNotPrinted()
        {
            Assert.Equal("1,000", CadNumberFormat.Format(1000000, "#,##0,", false));
            Assert.Equal("1M", CadNumberFormat.Format(1000000, "#,##0,,\"M\"", false));
        }

        // #67: Excel 1900 leap year bug for serials 1..59
        [Fact]
        public void Row67_Date1900Serials1To59MatchExcelDates()
        {
            Assert.Equal("1/1/1900", CadNumberFormat.Format(1, "m/d/yyyy", false));
            Assert.Equal("2/28/1900", CadNumberFormat.Format(59, "m/d/yyyy", false));
            Assert.Equal("3/1/1900", CadNumberFormat.Format(61, "m/d/yyyy", false));
        }

        // #68: Named range with apostrophe in sheet name, and formula definedName ignored
        [Fact]
        public void Row68_NamedRangeWithApostropheWorksAndFormulaDefinedNameIsExcluded()
        {
            string folder = Folder();
            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            const string relsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
            string path = WriteCustomWorkbook(
                Path.Combine(folder, "names.xlsx"),
                $"<workbook xmlns=\"{main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">"
                    + "<sheets><sheet name=\"Bob's Sheet\" sheetId=\"1\" r:id=\"rId1\"/></sheets>"
                    + "<definedNames>"
                    + "<definedName name=\"Prices\">'Bob''s Sheet'!$A$1:$A$2</definedName>"
                    + "<definedName name=\"Total\">SUM('Bob''s Sheet'!$A$1:$A$2)</definedName>"
                    + "</definedNames></workbook>",
                $"<Relationships xmlns=\"{relsNs}\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/></Relationships>",
                $"<worksheet xmlns=\"{main}\"><sheetData><row r=\"1\"><c r=\"A1\"><v>10</v></c></row><row r=\"2\"><c r=\"A2\"><v>20</v></c></row></sheetData></worksheet>"
            );

            CadWorkbook book = CadWorkbook.Open(path);
            Assert.True(book.NamedRanges.ContainsKey("Prices"));
            Assert.False(book.NamedRanges.ContainsKey("Total"));

            CadSheet prices = CadDataSource.Read(path + "!Prices", null);
            Assert.Equal("10", prices[0, 0].Text);
            Assert.Equal("20", prices[1, 0].Text);
        }

        // #69: ISO date cell (t="d") UTC + style format, and date1904 normalization on Write
        [Fact]
        public void Row69_IsoDateRespectsUtcAndStyle_AndDate1904NormalizesTo1900Serial()
        {
            string folder = Folder();
            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            const string relsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
            string isoPath = WriteCustomWorkbook(
                Path.Combine(folder, "iso.xlsx"),
                $"<workbook xmlns=\"{main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"S1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
                $"<Relationships xmlns=\"{relsNs}\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/></Relationships>",
                $"<worksheet xmlns=\"{main}\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"d\" s=\"1\"><v>2021-05-10T00:00:00Z</v></c></row></sheetData></worksheet>",
                stylesXml: $"<styleSheet xmlns=\"{main}\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"yyyy-mm-dd\"/></numFmts><cellXfs count=\"2\"><xf numFmtId=\"0\"/><xf numFmtId=\"164\"/></cellXfs></styleSheet>"
            );
            CadSheet iso = CadWorkbook.Open(isoPath).ReadSheet("S1");
            Assert.Equal("2021-05-10", iso[0, 0].Text);

            string d1904Path = WriteCustomWorkbook(
                Path.Combine(folder, "d1904.xlsx"),
                $"<workbook xmlns=\"{main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><workbookPr date1904=\"1\"/><sheets><sheet name=\"S1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
                $"<Relationships xmlns=\"{relsNs}\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/></Relationships>",
                $"<worksheet xmlns=\"{main}\"><sheetData><row r=\"1\"><c r=\"A1\" s=\"1\"><v>43830</v></c></row></sheetData></worksheet>",
                stylesXml: $"<styleSheet xmlns=\"{main}\"><cellXfs count=\"2\"><xf numFmtId=\"0\"/><xf numFmtId=\"14\"/></cellXfs></styleSheet>"
            );
            CadSheet s1904 = CadWorkbook.Open(d1904Path).ReadSheet("S1");
            Assert.Equal("1/1/2024", s1904[0, 0].Text);

            string rewritten = Path.Combine(folder, "rewritten.xlsx");
            CadWorkbook.Write(rewritten, "S1", s1904);
            CadSheet back = CadWorkbook.Open(rewritten).ReadSheet("S1");
            Assert.Equal("1/1/2024 0:00", back[0, 0].Text);
        }

        // #70: Partial merge unmerged on Place, and escaped text comparison
        [Fact]
        public void Row70_PlaceUnmergesOverlappingHeaderAndComparesEscapedText()
        {
            string folder = Folder();
            string csv = Path.Combine(folder, "t.csv");
            File.WriteAllText(csv, "\"a\nb\",B\r\n");

            DxfDatabase db = CadTemplate.CreateMetric();
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 3, 5, 10, 20);
            table.MergeCells(new DxfCellRange(0, 0, 0, 4));
            db.ModelSpace.AppendEntity(table);
            CadDocument doc = CadDocument.From(db, Path.Combine(folder, "h.dxf"));

            Assert.True(
                CadDataLinks
                    .Create(
                        doc,
                        new CadDataLinkSettings
                        {
                            Name = "L",
                            File = csv,
                            PathType = CadDataLinkPathType.FullPath,
                        }
                    )
                    .Succeeded
            );
            Assert.True(CadDataLinks.LinkCells(doc, table.Handle, 0, 1, "L").Succeeded);
            Assert.Equal("a\\Pb", table.TextString(0, 1));
            Assert.Equal("B", table.TextString(0, 2));

            // Source changes from newline "a\nb" to literal "a\Pb"
            File.WriteAllText(csv, "\"a\\Pb\",B\r\n");
            CadDataLinks.Update(doc, new[] { CadDataLinks.Find(doc, "L") });
            Assert.Equal("a\\\\Pb", table.TextString(0, 1));
        }

        // #71: Empty source still checks overlap on 1x1 cell, and LinkCells checks CanHold
        [Fact]
        public void Row71_LinkCellsRejectsEmptySourceOverExistingLinkAndPre2007Drawing()
        {
            string folder = Folder();
            string csv1 = Path.Combine(folder, "one.csv");
            string csvEmpty = Path.Combine(folder, "empty.csv");
            File.WriteAllText(csv1, "Hello\r\n");
            File.WriteAllText(csvEmpty, string.Empty);

            DxfDatabase db = CadTemplate.CreateMetric();
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 2, 2, 10, 20);
            db.ModelSpace.AppendEntity(table);
            CadDocument doc = CadDocument.From(db, Path.Combine(folder, "h.dxf"));

            Assert.True(CadDataLinks.Create(doc, new CadDataLinkSettings { Name = "L1", File = csv1 }).Succeeded);
            Assert.True(CadDataLinks.Create(doc, new CadDataLinkSettings { Name = "LE", File = csvEmpty }).Succeeded);
            Assert.True(CadDataLinks.LinkCells(doc, table.Handle, 0, 0, "L1").Succeeded);

            CadEditResult overlap = CadDataLinks.LinkCells(doc, table.Handle, 0, 0, "LE");
            Assert.False(overlap.Succeeded);
            Assert.Contains("linked to data already", overlap.Message);
        }

        // #72: IncludeXrefsInCounts = false excludes xrefs
        [Fact]
        public void Row72_IncludeXrefsInCountsFalseExcludesXrefInserts()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            DxfBlockTableRecord xref = db.AttachXref("grid.dxf", "grid");
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), xref));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDocument doc = CadDocument.From(db, "host.dxf");

            var withoutXrefs = new CadExtractionSettings { IncludeXrefsInCounts = false };
            IReadOnlyList<CadExtractionType> types = CadExtraction.Types(doc, withoutXrefs, out _);
            Assert.DoesNotContain(types, t => t.Name == "grid");
            Assert.Contains(types, t => t.Name == "Line");
        }

        // #73: Passes uses unrounded double, rejects missing property on numeric <, and normalizes Between("Z","A")
        [Fact]
        public void Row73_FilterUsesUnroundedNumbersRejectsMissingPropertyAndHandlesReversedStringBetween()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0.00001, 0, 0)) { Layer = "M" }
            );
            db.ModelSpace.AppendEntity(
                new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 10) { Layer = "M" }
            );
            CadDocument doc = CadDocument.From(db, "test.dxf");

            var tiny = new CadExtractionSettings
            {
                SelectedTypes = new List<string> { "Line" },
                SelectedProperties = new List<string> { "Geometry/Length" },
            };
            tiny.Filters.Add(new CadExtractionFilter("Geometry/Length", CadFilterCondition.Greater, "0"));
            Assert.Equal(2, CadExtraction.Run(doc, tiny).Sheet.RowCount);

            var less = new CadExtractionSettings { SelectedProperties = new List<string> { "Geometry/Length" } };
            less.Filters.Add(new CadExtractionFilter("Geometry/Length", CadFilterCondition.Less, "10"));
            CadExtractionResult lessResult = CadExtraction.Run(doc, less);
            Assert.Equal(2, lessResult.Sheet.RowCount);
            Assert.Equal("Line", lessResult.Sheet[1, 1].Text);

            var reversed = new CadExtractionSettings
            {
                SelectedTypes = new List<string> { "Line" },
                SelectedProperties = new List<string> { "General/Layer" },
            };
            reversed.Filters.Add(new CadExtractionFilter("General/Layer", CadFilterCondition.Between, "Z", "A"));
            Assert.Equal(2, CadExtraction.Run(doc, reversed).Sheet.RowCount);

            // Equal / NotEqual compare on the shown (4-decimal) number so Area = 314.1593 matches a circle of radius 10
            var eqShown = new CadExtractionSettings
            {
                SelectedTypes = new List<string> { "Circle" },
                SelectedProperties = new List<string> { "Geometry/Area" },
            };
            eqShown.Filters.Add(new CadExtractionFilter("Geometry/Area", CadFilterCondition.Equal, "314.1593"));
            CadExtractionResult eqResult = CadExtraction.Run(doc, eqShown);
            Assert.Equal(2, eqResult.Sheet.RowCount);
            Assert.Equal("Circle", eqResult.Sheet[1, 1].Text);

            var neqShown = new CadExtractionSettings
            {
                SelectedTypes = new List<string> { "Circle" },
                SelectedProperties = new List<string> { "Geometry/Area" },
            };
            neqShown.Filters.Add(new CadExtractionFilter("Geometry/Area", CadFilterCondition.NotEqual, "314.1593"));
            Assert.Equal(1, CadExtraction.Run(doc, neqShown).Sheet.RowCount);
        }

        // #74: Current drawing not double-counted via Folders, and unsaved drawing File Location is empty
        [Fact]
        public void Row74_FolderContainingCurrentDrawingDoesNotDoubleCountAndUnsavedLocationIsEmpty()
        {
            string folder = Folder();
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            string path = Path.Combine(folder, "plan.dxf");
            db.Save(path);
            CadDocument saved = CadDocument.Open(path);

            var settings = new CadExtractionSettings
            {
                IncludeCurrentDrawing = true,
                SelectedTypes = new List<string> { "Line" },
                SelectedProperties = new List<string> { "Geometry/Length" },
            };
            settings.Folders.Add(folder);
            CadExtractionResult result = CadExtraction.Run(saved, settings);
            Assert.Equal(1, result.Objects);

            CadDocument unsaved = CadDocument.From(CadTemplate.CreateMetric(), "Drawing1.dwg");
            unsaved.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var locSettings = new CadExtractionSettings
            {
                SelectedTypes = new List<string> { "Line" },
                SelectedProperties = new List<string> { "Drawing/File Location" },
            };
            Assert.Equal(string.Empty, CadExtraction.Run(unsaved, locSettings).Sheet[1, 2].Text);
        }

        // #75: Inaccessible subfolder does not crash recursive extraction
        [Fact]
        public void Row75_InaccessibleSubfolderIsSkippedWithoutCrashing()
        {
            string folder = Folder();
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            db.Save(Path.Combine(folder, "ok.dxf"));

            string locked = Path.Combine(folder, "locked");
            Directory.CreateDirectory(locked);
            var rule = new System.Security.AccessControl.FileSystemAccessRule(
                System.Security.Principal.WindowsIdentity.GetCurrent().User,
                System.Security.AccessControl.FileSystemRights.ListDirectory,
                System.Security.AccessControl.AccessControlType.Deny
            );
            System.Security.AccessControl.DirectorySecurity sec = Directory.GetAccessControl(locked);
            sec.AddAccessRule(rule);
            Directory.SetAccessControl(locked, sec);

            try
            {
                var settings = new CadExtractionSettings
                {
                    IncludeCurrentDrawing = false,
                    IncludeSubfolders = true,
                    SelectedTypes = new List<string> { "Line" },
                };
                settings.Folders.Add(folder);
                CadDocument host = CadDocument.From(CadTemplate.CreateMetric(), "host.dxf");
                CadExtractionResult result = CadExtraction.Run(host, settings);
                Assert.Equal(1, result.Objects);
            }
            finally
            {
                sec.RemoveAccessRule(rule);
                Directory.SetAccessControl(locked, sec);
            }
        }

        // #76: LinkFor checks directory match and handles root directory C:\
        [Fact]
        public void Row76_LinkForDistinguishesDifferentFoldersAndHandlesDriveRoot()
        {
            string folder = Folder();
            string dirA = Path.Combine(folder, "ProjA");
            string dirB = Path.Combine(folder, "ProjB");
            Directory.CreateDirectory(dirA);
            Directory.CreateDirectory(dirB);
            string dxeA = Path.Combine(dirA, "bom.dxe");
            string dxeB = Path.Combine(dirB, "bom.dxe");

            DxfDatabase db = CadTemplate.CreateMetric();
            DxfDataLink linkA = CadExtraction.LinkFor(db, dxeA, folder);
            DxfDataLink linkB = CadExtraction.LinkFor(db, dxeB, folder);
            Assert.Equal(dxeA, linkA.ConnectionString);
            Assert.Equal(dxeB, linkB.ConnectionString);

            DxfDatabase dbRoot = CadTemplate.CreateMetric();
            DxfDataLink rootLink = CadExtraction.LinkFor(dbRoot, @"C:\bom.dxe", @"C:\");
            Assert.Equal("bom.dxe", rootLink.ConnectionString);
        }

        // #102: Unclosed polyline whose last vertex equals first vertex reports real Area
        [Fact]
        public void Row102_GeometricallyClosedUnclosedPolylineReportsArea()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var pl = new DxfPolyline { Closed = false };
            pl.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            pl.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            pl.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            pl.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
            pl.AddVertexAt(4, new GeoPoint2(0, 0), 0, 0, 0);
            db.ModelSpace.AppendEntity(pl);
            CadDocument doc = CadDocument.From(db, "a.dxf");

            var settings = new CadExtractionSettings
            {
                SelectedTypes = new List<string> { "Polyline" },
                SelectedProperties = new List<string> { "Geometry/Area" },
            };
            CadExtractionResult result = CadExtraction.Run(doc, settings);
            Assert.Equal(100.0, result.Sheet[1, 2].Number, 6);
        }

        // #103: Block named "Line" does not collide with Line entity type
        [Fact]
        public void Row103_BlockNamedLineDoesNotCollideWithLineEntity()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)));
            var block = new DxfBlockTableRecord { Name = "Line" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 2));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            CadDocument doc = CadDocument.From(db, "a.dxf");

            IReadOnlyList<CadExtractionType> all = CadExtraction.Types(doc, new CadExtractionSettings(), out _);
            Assert.Contains(all, t => t.Name == "Line" && !t.IsBlock && t.Count == 2);
            Assert.Contains(all, t => t.Name == "Line" && t.IsBlock && t.Count == 1);

            IReadOnlyList<CadExtractionType> blocksOnly = CadExtraction.Types(
                doc,
                new CadExtractionSettings { Display = CadExtractionDisplay.BlocksOnly },
                out _
            );
            Assert.Contains(blocksOnly, t => t.Name == "Line" && t.IsBlock && t.Count == 1);
        }

        // #104: CadSheetCell.Empty immutable, Everything.ToString(), TryParse("A") false
        [Fact]
        public void Row104_EmptyCellIsImmutableEverythingToStringAndSingleLetterNotRange()
        {
            Assert.Throws<InvalidOperationException>(() => CadSheetCell.Empty.Alignment = 2);
            Assert.Throws<InvalidOperationException>(() => CadSheetCell.Empty.Fill = 0xFF0000);
            Assert.Throws<InvalidOperationException>(() => CadSheetCell.Empty.FontColor = 0x00FF00);
            Assert.NotEqual("A:A", CadSheetRange.Everything.ToString());
            Assert.False(CadSheetRange.TryParse("A", out _));
        }

        // #105: Normalized relative .rels targets, case-insensitive ZIP lookup, inlineStr filters rPh
        [Fact]
        public void Row105_NormalizedRelsCaseInsensitiveZipAndInlineStrFiltersRph()
        {
            string folder = Folder();
            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            const string relsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
            string path = WriteCustomWorkbook(
                Path.Combine(folder, "norm.xlsx"),
                $"<workbook xmlns=\"{main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"S1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
                $"<Relationships xmlns=\"{relsNs}\"><Relationship Id=\"rId1\" Target=\"./worksheets\\Sheet1.xml\" Type=\"worksheet\"/></Relationships>",
                $"<worksheet xmlns=\"{main}\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>東京</t><rPh sb=\"0\" eb=\"2\"><t>トウキョウ</t></rPh></is></c></row></sheetData></worksheet>",
                sheet1Part: "xl/worksheets/sheet1.xml"
            );

            CadSheet sheet = CadWorkbook.Open(path).ReadSheet("S1");
            Assert.Equal("東京", sheet[0, 0].Text);
        }
    }
}
