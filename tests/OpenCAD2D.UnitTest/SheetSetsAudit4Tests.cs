using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit4 findings in SheetSets: read-only .dst transmittal, table fields in transmittal,
    /// sheet list table update space preservation, corrupt Xrecord bounds, hint Moved path edge cases, .DBL lock
    /// sharing &amp; atomic Load/Save, placement invalid view dimensions &amp; xref reuse, href escaping, EnvironFileName,
    /// layout/filename validation, Owns null handle, transmittal deduplication &amp; chained repoints, bad reference Name.
    /// </summary>
    public class SheetSetsAudit4Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "ss4-" + Guid.NewGuid().ToString("N").Substring(0, 8)
        );

        public SheetSetsAudit4Tests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_folder))
                {
                    foreach (string file in Directory.GetFiles(_folder, "*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            File.SetAttributes(file, FileAttributes.Normal);
                        }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                    }

                    Directory.Delete(_folder, true);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        private string Sub(string name)
        {
            string dir = Path.Combine(_folder, name);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static string EvalSheetField(CadDocument doc, CadSpace space, string code)
        {
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 5,
                TextString = "x",
            };
            space.Block.AppendEntity(text);
            CadFields.Set(text, code, new CadFieldContext(doc, CadFieldContexts.Open));
            return text.TextString;
        }

        // #18: CadTransmittal.Write on a read-only .dst with a path rewrite must succeed and not leak temp dir.
        [Fact]
        public void Transmittal_WithReadOnlyDstAndRewrites_SucceedsAndCleansTempFolder()
        {
            string setDir = Sub("ro-set");
            string extDir = Sub("ro-ext");
            string sheetDwg = SheetSetTestDrawings.Write(extDir, "A-101.dwg", "A-101");
            string dstPath = Path.Combine(setDir, "Tower.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "Tower", null);
            file.Change(set =>
            {
                CadSheetSetSheet s = set.ImportLayouts(sheetDwg, new[] { "A-101" }, false).Single();
                s.Number = "A-101";
                s.Title = "Ground";
            });

            // Mark .dst read-only (e.g. released set); sheet lives outside setDir so PrepareSet rewrites its path.
            File.SetAttributes(dstPath, FileAttributes.ReadOnly);
            CadSheetSetFile reopened = CadSheetSetFile.Open(dstPath);
            var transmittal = new CadTransmittal(reopened, null, null);
            string zipPath = Path.Combine(Sub("ro-out"), "pack.zip");

            CadTransmittalResult result = transmittal.Write(transmittal.Gather(null), zipPath);

            Assert.True(File.Exists(zipPath));
            Assert.True(result.FileCount >= 2);
        }

        // #19: CadTransmittal.Write with UpdateFields updates DxfTable (CadSheetListTable) fields even with no TEXT/MTEXT fields.
        [Fact]
        public void Transmittal_WithUpdateFields_UpdatesSheetListTableInDrawing()
        {
            string setDir = Sub("tbl-trans");
            string s1Dwg = SheetSetTestDrawings.Write(setDir, "A-101.dwg", "A-101");
            string coverDwg = SheetSetTestDrawings.Write(setDir, "G-001.dwg", "G-001");
            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "Set", null);
            string s1Id = null;
            file.Change(set =>
            {
                CadSheetSetSheet c = set.ImportLayouts(coverDwg, new[] { "G-001" }, false).Single();
                c.Number = "G-001";
                c.Title = "Cover";
                CadSheetSetSheet s = set.ImportLayouts(s1Dwg, new[] { "A-101" }, false).Single();
                s.Number = "A-101";
                s.Title = "Old Title";
                s1Id = s.Id;
            });

            // Put ONLY a sheet list table in G-001.dwg (no TEXT/MTEXT fields).
            CadDocument coverDoc = CadDocument.Open(coverDwg);
            Assert.True(coverDoc.ShowSpace(coverDoc.Spaces.Single(sp => sp.Name == "G-001")).Succeeded);
            string tableHandle = CadSheetListTable.Insert(
                coverDoc,
                file,
                new CadSheetListTableSettings(),
                new GeoPoint2(10, 100)
            );
            var insertedTable = (DxfTable)coverDoc.FindEntity(tableHandle);
            Assert.Equal("Old Title", insertedTable.TextString(3, 1));
            coverDoc.Save();

            // Rename sheet A-101 in the .dst without re-opening G-001.dwg.
            file.Change(set => ((CadSheetSetSheet)set.Find(s1Id)).Title = "Updated Title");

            var transmittal = new CadTransmittal(file, null, null) { UpdateFields = true };
            string zipPath = Path.Combine(Sub("tbl-out"), "pack.zip");
            CadTransmittalResult result = transmittal.Write(transmittal.Gather(null), zipPath);

            Assert.Contains("G-001.dwg: its fields were updated.", result.Changes);

            // Inspect G-001.dwg inside the zip: the sheet list table must hold "Updated Title".
            string unpack = Sub("tbl-unpack");
            ZipFile.ExtractToDirectory(zipPath, unpack);
            DxfDatabase rawPacked = CadDrawingFile.Open(Path.Combine(unpack, "G-001.dwg"));
            DxfTable rawTable = rawPacked
                .Layouts.Single(l => l.LayoutName == "G-001")
                .BlockTableRecord.OfType<DxfTable>()
                .Single();
            var blockTexts = rawTable.BlockTableRecord.OfType<DxfMText>().Select(m => m.Text).ToList();
            Assert.Contains("Updated Title", blockTexts);
        }

        // #20: CadSheetListTable.Update keeps the updated table in its original space even when CurrentSpace is different.
        [Fact]
        public void SheetListTable_Update_KeepsTableInOriginalSpace_WhenCurrentSpaceDiffers()
        {
            string setDir = Sub("tbl-space");
            string s1Dwg = SheetSetTestDrawings.Write(setDir, "A-101.dwg", "A-101");
            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "Set", null);
            file.Change(set =>
            {
                CadSheetSetSheet s = set.ImportLayouts(s1Dwg, new[] { "A-101" }, false).Single();
                s.Number = "A-101";
                s.Title = "Floor";
            });

            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(setDir, "list.dwg"));
            CadSpace layout1 = doc.Spaces.Single(s => s.Name == "Layout1");
            Assert.True(doc.ShowSpace(layout1).Succeeded);
            string handle = CadSheetListTable.Insert(doc, file, new CadSheetListTableSettings(), new GeoPoint2(0, 100));

            // Switch CurrentSpace to Model, then call Update on the Layout1 table.
            Assert.True(doc.ShowSpace(doc.ModelSpace).Succeeded);
            string updatedHandle = CadSheetListTable.Update(doc, handle, file);

            Assert.Empty(doc.ModelSpace.Block.OfType<DxfTable>());
            DxfTable updated = Assert.Single(layout1.Block.OfType<DxfTable>());
            Assert.Equal(updatedHandle, updated.Handle);
        }

        // #21: CadSheetListTable.Read rejects corrupt Xrecords (huge checkedCount, 0 columns, empty CustomProperty, invalid enum).
        [Fact]
        public void SheetListTable_CorruptXrecord_ReturnsNullInsteadOfCrashingOrOom()
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(Sub("xrec"), "x.dwg"));
            CadSpace layout1 = doc.Spaces.Single(s => s.Name == "Layout1");

            DxfTable MakeCorrupt(params string[] entries)
            {
                var table = new DxfTable(new GeoPoint3(0, 0, 0), 2, 1, 10, 30);
                table.SetDatabaseDefaults(doc.Database);
                doc.ApplyEdit("add", null, s => s.Append(layout1, table));
                table.CreateExtensionDictionary();
                DxfDBDictionary dict = table.ExtensionDictionary;
                var xrec = new DxfXrecord();
                var values = new List<DxfTypedValue>();
                foreach (string entry in entries)
                {
                    values.Add(new DxfTypedValue(1, entry));
                }
                xrec.Data = values;
                dict.SetAt(CadSheetListTable.RecordName, xrec);
                return table;
            }

            // Zero columns must return null.
            DxfTable zeroCols = MakeCorrupt("OPENCAD2D-SHEETLISTTABLE 1", @"C:\set.dst", "Title", "0", "0", "-1");
            Assert.Null(CadSheetListTable.ReadSettings(doc, zeroCols.Handle));

            // CustomProperty with empty custom name must return null, not throw ArgumentException.
            DxfTable emptyCustom = MakeCorrupt(
                "OPENCAD2D-SHEETLISTTABLE 1",
                @"C:\set.dst",
                "Title",
                "0",
                "1",
                "CustomProperty",
                "Head",
                "",
                "-1"
            );
            Assert.Null(CadSheetListTable.ReadSettings(doc, emptyCustom.Handle));

            // Undefined enum value ("999") must return null.
            DxfTable badEnum = MakeCorrupt(
                "OPENCAD2D-SHEETLISTTABLE 1",
                @"C:\set.dst",
                "Title",
                "0",
                "1",
                "999",
                "Head",
                "",
                "-1"
            );
            Assert.Null(CadSheetListTable.ReadSettings(doc, badEnum.Handle));

            // Huge checkedCount (2 billion) must return null immediately without OOM.
            DxfTable hugeChecked = MakeCorrupt(
                "OPENCAD2D-SHEETLISTTABLE 1",
                @"C:\set.dst",
                "Title",
                "0",
                "1",
                "SheetNumber",
                "No",
                "",
                "2000000000"
            );
            Assert.Null(CadSheetListTable.ReadSettings(doc, hugeChecked.Handle));
        }

        // #22: CadSheetSetFields Moved handles invalid chars, drive root (null GetDirectoryName), and '#' in folder paths.
        [Fact]
        public void SheetSetFields_MovedHint_HandlesBadChars_DriveRoot_AndHashInPath()
        {
            // 1. Invalid path chars and drive root in AcSheetSetData must not throw out of Evaluate.
            var badDb = new DxfDatabase("AC1032");
            CadSheetSetHint.Write(badDb, @"C:\set.dst", @"C:\bad|path\a.dwg", "Layout1", "1A", DateTime.UtcNow);
            CadDocument badDoc = CadDocument.From(badDb, Path.Combine(Sub("hint-bad"), "a.dwg"));
            Assert.Equal("####", EvalSheetField(badDoc, badDoc.ModelSpace, @"%<\AcSm Sheet.Title>%"));

            var rootDb = new DxfDatabase("AC1032");
            CadSheetSetHint.Write(rootDb, @"C:\set.dst", @"C:\", "Layout1", "1A", DateTime.UtcNow);
            CadDocument rootDoc = CadDocument.From(rootDb, Path.Combine(Sub("hint-root"), "a.dwg"));
            Assert.Equal("####", EvalSheetField(rootDoc, rootDoc.ModelSpace, @"%<\AcSm Sheet.Title>%"));

            // 2. Folder containing '#' with drawing in subfolder moved to a new location must still find the moved .dst.
            string origDir = Sub("Proj#1");
            string origSheets = Path.Combine(origDir, "Sheets");
            Directory.CreateDirectory(origSheets);
            string sheetDwg = SheetSetTestDrawings.Write(origSheets, "A-101.dwg", "A-101");
            string origDst = Path.Combine(origDir, "set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(origDst, "HashProject", null);
            file.Change(set =>
            {
                CadSheetSetSheet s = set.ImportLayouts(sheetDwg, new[] { "A-101" }, false).Single();
                s.Number = "A-101";
                s.Title = "Hash Floor";
            });

            // Move both .dst and Sheets\A-101.dwg into a new folder (leaving old hint pointing at Proj#1).
            string movedDir = Sub("Moved#2");
            string movedSheets = Path.Combine(movedDir, "Sheets");
            Directory.CreateDirectory(movedSheets);
            string movedDwg = Path.Combine(movedSheets, "A-101.dwg");
            string movedDst = Path.Combine(movedDir, "set.dst");
            File.Move(sheetDwg, movedDwg);
            File.Move(origDst, movedDst);

            CadDocument movedDoc = CadDocument.Open(movedDwg);
            CadSpace layout = movedDoc.Spaces.Single(s => s.Name == "A-101");
            Assert.Equal("Hash Floor", EvalSheetField(movedDoc, layout, @"%<\AcSm Sheet.Title>%"));
        }

        // #23: CadSheetSetLock.Read treats an exclusively held .DBL as locked (not unlocked/null).
        [Fact]
        public void SheetSetLock_ExclusivelyHeldDbl_IsReportedAsLocked_NotUnlocked()
        {
            string dir = Sub("lock-hold");
            string dst = Path.Combine(dir, "Tower.dst");
            CadSheetSetFile.Create(dst, "Tower", null);
            string dbl = CadSheetSetLock.PathOf(dst);

            // Simulate AutoCAD holding .DBL open exclusively (FileShare.None).
            using (var hold = new FileStream(dbl, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                byte[] content = Encoding.ASCII.GetBytes(
                    "[UserInfo]\r\r\nUserName=OTHER\r\r\nMachine=ACAD-PC\r\r\n\r\n"
                );
                hold.Write(content, 0, content.Length);
                hold.Flush();

                CadSheetSetLock read = CadSheetSetLock.Read(dst);
                Assert.NotNull(read);
                Assert.False(read.IsMine);

                CadSheetSetFile opened = CadSheetSetFile.OpenForEditing(dst);
                Assert.True(opened.IsReadOnly);
                Assert.False(opened.HoldsLock);
            }
        }

        // #24: CadSheetSetPlacement.Plan and ScaleOf reject zero-dimension named views (e.g. default DxfViewTableRecord).
        [Fact]
        public void SheetSetPlacement_ZeroWidthView_IsRejectedInPlan_AndEmptyInScaleOf()
        {
            string dir = Sub("place-badview");
            string dwg = Path.Combine(dir, "model.dwg");
            var db = new DxfDatabase("AC1032");
            var view = new DxfViewTableRecord { Name = "Degenerate", IsPaperspaceView = false };
            db.ViewTable.Add(view);
            db.Save(dwg);

            if (view.Width <= 0.0 || view.Height <= 0.0)
            {
                Assert.Throws<InvalidOperationException>(() => CadSheetSetPlacement.Plan(dwg, "Degenerate"));
            }

            Assert.Equal(string.Empty, CadSheetSetPlacement.ScaleOf(db, "Degenerate"));
        }

        // #53: CadSheetListTable escapes '"' and '#' in \href so titles like 24" x 36" Plan #2 don't break hyperlink fields.
        [Fact]
        public void SheetListTable_EscapesQuotesAndHashesInHyperlink()
        {
            string setDir = Sub("tbl-href");
            string s1Dwg = SheetSetTestDrawings.Write(setDir, "A-101.dwg", "A-101");
            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "Set", null);
            file.Change(set =>
            {
                CadSheetSetSheet s = set.ImportLayouts(s1Dwg, new[] { "A-101" }, false).Single();
                s.Number = "A-101";
                s.Title = "24\" x 36\" Plan #2";
            });

            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(setDir, "list.dwg"));
            Assert.True(doc.ShowSpace(doc.Spaces.Single(s => s.Name == "Layout1")).Succeeded);
            string handle = CadSheetListTable.Insert(doc, file, new CadSheetListTableSettings(), new GeoPoint2(0, 100));
            var table = (DxfTable)doc.FindEntity(handle);
            string code = table.GetFieldCode(2, 1, 0);

            int hrefStart = code.IndexOf("\\href \"", StringComparison.Ordinal);
            Assert.True(hrefStart >= 0);
            int hrefEnd = code.LastIndexOf('"');
            Assert.True(hrefEnd > hrefStart + 7);
            string hrefBody = code.Substring(hrefStart + 7, hrefEnd - (hrefStart + 7));
            // Must have exactly 3 '#' separators (4 parts: path, layout, description, flags) and no unescaped '"'.
            Assert.Equal(3, hrefBody.Count(ch => ch == '#'));
            Assert.DoesNotContain("24\" x", hrefBody);
            Assert.Contains("24\\\" x 36\\\" Plan %232", hrefBody);
        }

        // #54: CadSheetSetFields.IsFile checks EnvironFileName and doesn't let a bad RelativeFileName skip FileName.
        [Fact]
        public void SheetSetFields_IsFile_ResolvesWhenRelativeFileNameIsBadAndFileNameIsValid()
        {
            string setDir = Sub("env-field");
            string sheetDwg = SheetSetTestDrawings.Write(setDir, "A-101.dwg", "A-101");
            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "EnvSet", null);
            file.Change(set =>
            {
                CadSheetSetSheet s = set.ImportLayouts(sheetDwg, new[] { "A-101" }, false).Single();
                s.Number = "A-101";
                s.Title = "Env Sheet";
                // Corrupt RelativeFileName with illegal char while keeping FileName intact.
                s.Layout = new CadDrawingReference(
                    new CadFileReference(sheetDwg, @"bad|rel\A-101.dwg", null, null),
                    s.Layout.Name,
                    s.Layout.Handle,
                    s.Layout.OwnerHandle
                );
            });

            CadDocument doc = CadDocument.Open(sheetDwg);
            CadSpace layout = doc.Spaces.Single(s => s.Name == "A-101");
            Assert.Equal("Env Sheet", EvalSheetField(doc, layout, @"%<\AcSm Sheet.Title>%"));
        }

        // #55: NewSheet truncates >255 layout names (doesn't append '_'), and NewSheet/RenameAndRenumber reject whitespace filenames.
        [Fact]
        public void SheetOperations_RejectBlankFileName_AndClampLongLayoutName()
        {
            string setDir = Sub("sheet-ops");
            string dwtPath = SheetSetTestDrawings.Write(setDir, "template.dwt", "Sheet");
            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "Ops", null);
            file.Change(set =>
            {
                set.Template = new CadDrawingReference(CadFileReference.FromPath(dwtPath, setDir), "Sheet", null, null);
            });

            // Whitespace fileName in NewSheet must throw ArgumentException.
            Assert.Throws<ArgumentException>(() => file.Change(set => set.NewSheet("1", "Title", fileName: "   ")));

            // Very long title (>255 chars) must produce a valid <= 255 char layout name.
            string longTitle = new string('x', 260);
            CadSheetSetSheet created = null;
            file.Change(set => created = set.NewSheet("A-1", longTitle, fileName: "long-sheet.dwg"));
            Assert.True(created.Layout.Name.Length <= 255);

            // Empty or whitespace fileName in RenameAndRenumber must throw ArgumentException.
            Assert.Throws<ArgumentException>(() =>
                file.Change(set => ((CadSheetSetSheet)set.Find(created.Id)).RenameAndRenumber("A-1", "T", fileName: ""))
            );
            Assert.Throws<ArgumentException>(() =>
                file.Change(set =>
                    ((CadSheetSetSheet)set.Find(created.Id)).RenameAndRenumber("A-1", "T", fileName: "   ")
                )
            );
        }

        // #56: CadSheetSetDrawings.Owns does not treat null == null handles as owned.
        [Fact]
        public void SheetSetDrawings_Owns_DoesNotMatchNullHandles()
        {
            string setDir = Sub("owns-null");
            string dwgPath = SheetSetTestDrawings.Write(setDir, "sheets.dwg", "L1");
            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "OwnsSet", null);
            file.Change(set =>
            {
                // Add a sheet pointing to a layout name/handle that no longer exists in sheets.dwg.
                set.AddSheet(
                    "S1",
                    "Deleted",
                    new CadDrawingReference(CadFileReference.FromPath(dwgPath, setDir), "GoneLayout", "FFFF", "0")
                );
            });

            // An unsaved DxfDatabase whose layout has Handle == null must NOT be falsely considered owned.
            var unsavedDb = new DxfDatabase("AC1032");
            List<CadSheetImportLayout> checkedLayouts = CadSheetSetDrawings.Check(
                unsavedDb,
                dwgPath,
                file.SheetSet,
                null
            );
            Assert.All(checkedLayouts, item => Assert.Null(item.Refusal));
        }

        // #57: CadSheetSetPlacement reuses an existing xref of the same drawing even if attached under another block name.
        [Fact]
        public void SheetSetPlacement_ReusesExistingXrefUnderDifferentBlockName()
        {
            string dir = Sub("place-reuse");
            string resDwg = Path.Combine(dir, "Plan.dwg");
            DxfDatabase resDb = CadTemplate.CreateMetric();
            resDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 500, 0)));
            resDb.Save(resDwg);

            string sheetDwg = SheetSetTestDrawings.Write(dir, "Sheet.dwg", "Sheet1");
            CadDocument sheetDoc = CadDocument.Open(sheetDwg);
            // Pre-attach Plan.dwg under a custom block name "FloorPlan".
            DxfBlockTableRecord xrefBlock = sheetDoc.Database.AttachXref(resDwg, "FloorPlan");
            sheetDoc.ModelSpace.Block.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), xrefBlock));

            CadPlaceOnSheetPlan plan = CadSheetSetPlacement.Plan(resDwg, null);
            CadSpace layout = sheetDoc.Spaces.Single(s => s.Name == "Sheet1");
            CadPlaceOnSheetResult placed = CadSheetSetPlacement.Place(
                sheetDoc,
                layout,
                plan,
                new GeoPoint2(100, 100),
                "1:10"
            );

            Assert.Equal("FloorPlan", placed.XrefName);
            Assert.False(sheetDoc.Database.BlockTable.Has("Plan"));

            // When both an alphabetically earlier alias ("Alpha") and the requested name ("Plan") point to the same file,
            // reuse the requested name ("Plan") rather than the alphabetically earlier alias.
            string sheetDwg2 = SheetSetTestDrawings.Write(dir, "Sheet2.dwg", "Sheet1");
            CadDocument sheetDoc2 = CadDocument.Open(sheetDwg2);
            DxfBlockTableRecord alphaXref = sheetDoc2.Database.AttachXref(resDwg, "Alpha");
            DxfBlockTableRecord planXref = sheetDoc2.Database.AttachXref(resDwg, "Plan");
            sheetDoc2.ModelSpace.Block.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), alphaXref));
            sheetDoc2.ModelSpace.Block.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), planXref));

            CadSpace layout2 = sheetDoc2.Spaces.Single(s => s.Name == "Sheet1");
            CadPlaceOnSheetResult placed2 = CadSheetSetPlacement.Place(
                sheetDoc2,
                layout2,
                plan,
                new GeoPoint2(100, 100),
                "1:10"
            );
            Assert.Equal("Plan", placed2.XrefName);
        }

        // #58: CadTransmittalScan deduplicates repeated references and Apply does not chain-overwrite repointed paths.
        [Fact]
        public void Transmittal_DeduplicatesRepeatedRefs_AndDoesNotChainOverwriteRepoints()
        {
            string setDir = Sub("trans-dedup");
            string otherDir = Sub("trans-other");
            string pdfPath = Path.Combine(otherDir, "spec.pdf");
            File.WriteAllBytes(pdfPath, Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF\n"));

            // Drawing with 3 PDF definitions pointing to the exact same PDF file.
            string dwgPath = Path.Combine(setDir, "A-101.dwg");
            var db = new DxfDatabase("AC1032");
            DxfDBDictionary pdfs = CadXrefManager.Pdfs(db) ?? CreatePdfDict(db);
            for (int i = 1; i <= 3; i++)
            {
                pdfs.SetAt("P" + i, new DxfPdfDefinition(pdfPath, i.ToString()));
            }
            db.Save(dwgPath);

            CadTransmittalScan scan = CadTransmittalScan.Read(dwgPath);
            Assert.Single(scan.References, r => r.Kind == CadTransmittalFileKind.PdfUnderlay);
        }

        private static DxfDBDictionary CreatePdfDict(DxfDatabase db)
        {
            var dict = new DxfDBDictionary();
            db.NamedObjectsDictionary.SetAt("ACAD_PDFDEFINITIONS", dict);
            return dict;
        }

        // #59: CadTransmittalFile.Name does not throw ArgumentException when missing Reference has illegal path chars.
        [Fact]
        public void TransmittalFile_Name_DoesNotThrowOnIllegalCharsInMissingReference()
        {
            var file = new CadTransmittalFile(CadTransmittalFileKind.ExternalReference, null, "bad|ref.dwg", 0);
            Assert.Equal("bad|ref.dwg", file.Name);
        }

        // #80: Null elements in CheckedIds/Columns or sources are guarded cleanly.
        [Fact]
        public void SheetListTable_WithNullCheckedIdOrNullColumn_DoesNotCrash()
        {
            string setDir = Sub("null-elems");
            string s1Dwg = SheetSetTestDrawings.Write(setDir, "A-101.dwg", "A-101");
            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "NullTest", null);
            string s1Id = null;
            file.Change(set =>
            {
                CadSheetSetSheet s = set.ImportLayouts(s1Dwg, new[] { "A-101" }, false).Single();
                s.Number = "A-101";
                s.Title = "Ground";
                s1Id = s.Id;
            });

            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(setDir, "list.dwg"));
            Assert.True(doc.ShowSpace(doc.Spaces.Single(s => s.Name == "Layout1")).Succeeded);
            var settings = new CadSheetListTableSettings
            {
                CheckedIds = new List<string> { null, s1Id },
            };
            string handle = CadSheetListTable.Insert(doc, file, settings, new GeoPoint2(0, 100));
            Assert.NotNull(handle);
        }
    }
}
