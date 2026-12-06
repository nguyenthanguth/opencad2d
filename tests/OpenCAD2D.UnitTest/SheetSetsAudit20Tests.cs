using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit20 findings in SheetSets (#8, #9, #10, #11, #36, #37, #38, #39, #58, #59, #67).
    /// </summary>
    public sealed class SheetSetsAudit20Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "ss20-" + Guid.NewGuid().ToString("N").Substring(0, 8)
        );

        public SheetSetsAudit20Tests()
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

        private static byte[] ReadEntry(ZipArchive archive, string entryName)
        {
            ZipArchiveEntry entry = archive.GetEntry(entryName);
            Assert.NotNull(entry);
            using (Stream stream = entry.Open())
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                return buffer.ToArray();
            }
        }

        // #8: CadSheetSetPlacement.Plan rejects overflowing named view extents and non-finite model space bounds.
        [Fact]
        public void Placement_PlanRejectsOverflowingNamedView_AndNonFiniteModelBounds()
        {
            string dir = Sub("place-badviews");
            string dxf = Path.Combine(dir, "views.dxf");
            var db = new DxfDatabase("AC1032");
            db.ViewTable.Add(
                new DxfViewTableRecord
                {
                    Name = "OverflowBox",
                    IsPaperspaceView = false,
                    CenterPoint = new GeoPoint2(1.5e308, 0.0),
                    Width = 1.5e308,
                    Height = 10.0,
                }
            );
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-1e308, 0, 0), new GeoPoint3(-1e308, 100, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(1e308, 0, 0), new GeoPoint3(1e308, 100, 0)));
            db.Save(dxf);

            Assert.Throws<InvalidOperationException>(() => CadSheetSetPlacement.Plan(dxf, "OverflowBox"));
            Assert.Throws<InvalidOperationException>(() => CadSheetSetPlacement.Plan(dxf, null));
        }

        // #9: CadFileReference.Resolve and CadTransmittal normalize raw paths so .dst rewrites match and ZIP has no duplicate entries.
        [Fact]
        public void FileReferenceAndTransmittal_NormalizeRawPaths_RewriteDstAndAvoidDuplicates()
        {
            string setDir = Sub("norm-set");
            Directory.CreateDirectory(Path.Combine(setDir, "Sub"));
            string dwgPath = SheetSetTestDrawings.Write(setDir, "A-101.dwg", "A-101");
            string rawSlashPath = setDir.Replace('\\', '/') + "/Sub/../A-101.dwg";

            var rawRef = new CadFileReference(rawSlashPath, null, null, null);
            Assert.Equal(Path.GetFullPath(dwgPath), rawRef.Resolve(setDir));

            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "Set", null);
            file.Change(set =>
            {
                set.AddSheet("A-101", "Raw Sheet", new CadDrawingReference(rawRef, "A-101", null, null));
                set.AddSheet(
                    "A-102",
                    "Clean Sheet",
                    new CadDrawingReference(CadFileReference.FromPath(dwgPath, setDir), "A-101", null, null)
                );
            });

            var transmittal = new CadTransmittal(file, null, null) { UpdateFields = false };
            IReadOnlyList<CadTransmittalFile> gathered = transmittal.Gather(null);

            Assert.Single(gathered, f => f.Name.Equals("A-101.dwg", StringComparison.OrdinalIgnoreCase));

            string zipPath = Path.Combine(Sub("norm-out"), "pack.zip");
            transmittal.Write(gathered, zipPath);

            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                Assert.Single(archive.Entries, e => e.FullName.Equals("A-101.dwg", StringComparison.OrdinalIgnoreCase));
            }

            string unpacked = Sub("norm-unpack");
            ZipFile.ExtractToDirectory(zipPath, unpacked);
            CadSheetSetFile packedSet = CadSheetSetFile.Open(Path.Combine(unpacked, "Set.dst"));
            CadSheetSetSheet rawSheet = packedSet.SheetSet.Sheets.Single(s => s.Number == "A-101");
            Assert.Equal(@".\A-101.dwg", rawSheet.Layout.File.RelativeFileName);
        }

        // #10: CadSheetListTable escapes field markers (%< and >%) inside \href so titles containing them evaluate cleanly.
        [Fact]
        public void SheetListTable_EscapesFieldMarkersInHref_ForTitlesWithDelimiters()
        {
            string setDir = Sub("tbl-markers");
            string d1 = SheetSetTestDrawings.Write(setDir, "A-101.dwg", "A-101");
            string d2 = SheetSetTestDrawings.Write(setDir, "A-102.dwg", "A-102");
            string d3 = SheetSetTestDrawings.Write(setDir, "A-103.dwg", "A-103");
            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "Set", null);
            string id2 = null;
            file.Change(set =>
            {
                CadSheetSetSheet s1 = set.ImportLayouts(d1, new[] { "A-101" }, false).Single();
                s1.Number = "A-101";
                s1.Title = "Slope >% 5";

                CadSheetSetSheet s2 = set.ImportLayouts(d2, new[] { "A-102" }, false).Single();
                s2.Number = "A-102";
                s2.Title = "Grade %< 2";
                id2 = s2.Id;

                CadSheetSetSheet s3 = set.ImportLayouts(d3, new[] { "A-103" }, false).Single();
                s3.Number = "A-103";
                s3.Title = "Edge ># 3";
            });

            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(setDir, "list.dwg"));
            Assert.True(doc.ShowSpace(doc.Spaces.Single(s => s.Name == "Layout1")).Succeeded);
            string handle = CadSheetListTable.Insert(doc, file, new CadSheetListTableSettings(), new GeoPoint2(0, 100));
            var table = (DxfTable)doc.FindEntity(handle);

            Assert.Equal("Slope >% 5", table.TextString(2, 1));
            Assert.Equal("Grade %< 2", table.TextString(3, 1));
            Assert.Equal("Edge ># 3", table.TextString(4, 1));

            file.Change(set => ((CadSheetSetSheet)set.Find(id2)).Title = "Grade %< 9");
            Assert.True(CadTableEditor.UpdateFields(doc, table) > 0);
            Assert.Equal("Grade %< 9", table.TextString(3, 1));
        }

        // #11: CadDstXml rejects excessively deeply nested XML without StackOverflowException.
        [Fact]
        public void DstXml_RejectsDeeplyNestedSubsets_WithoutStackOverflow()
        {
            string dir = Sub("deep-dst");
            string dstPath = Path.Combine(dir, "deep.dst");
            const int depth = 15000;
            var xml = new StringBuilder();
            xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n");
            xml.Append("<AcSmDatabase clsid=\"g2162C6B6-0CE4-40E8-912B-46F59DFDF826\" ID=\"g0001\">");
            xml.Append(
                "<AcSmSheetSet clsid=\"gB20534F2-0978-418C-8D14-2E6928A077ED\" ID=\"g0002\" propname=\"SheetSet\" vt=\"13\">"
            );
            for (int i = 0; i < depth; i++)
            {
                xml.Append("<AcSmSubset clsid=\"g076D548F-B0F5-4FE1-B35D-7F7B73B8D322\" ID=\"gS")
                    .Append(i)
                    .Append("\">");
            }
            for (int i = 0; i < depth; i++)
            {
                xml.Append("</AcSmSubset>");
            }
            xml.Append("</AcSmSheetSet></AcSmDatabase>\r\n");
            File.WriteAllBytes(dstPath, CadDstCodec.Encode(xml.ToString()));

            Assert.Throws<FormatException>(() => CadSheetSetFile.Open(dstPath));

            // Moderately nested subsets (50 levels) round-trip cleanly across XML save, table insert, publish, and eTransmit.
            string okDir = Sub("deep-ok");
            string okDwg = SheetSetTestDrawings.Write(okDir, "Leaf.dwg", "Leaf");
            string okDst = Path.Combine(okDir, "Nested.dst");
            CadSheetSetFile okFile = CadSheetSetFile.Create(okDst, "Nested", null);
            okFile.Change(set =>
            {
                CadSheetSubset current = set;
                for (int i = 0; i < 50; i++)
                {
                    current = current.AddSubset("Level" + i);
                }

                CadSheetSetSheet leaf = current.ImportLayouts(okDwg, new[] { "Leaf" }, false).Single();
                leaf.Number = "L-50";
                leaf.Title = "Deep Leaf";
            });

            CadSheetSetFile reopened = CadSheetSetFile.Open(okDst);
            CadSheetSetPublish pub = CadSheetSetPublish.Create(reopened.SheetSet, null, null, null, null);
            Assert.Single(pub.List.Sheets);
            Assert.Equal("L-50 Deep Leaf", pub.List.Sheets[0].Name);

            CadDocument tableDoc = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(okDir, "tbl.dwg"));
            Assert.True(tableDoc.ShowSpace(tableDoc.Spaces.Single(s => s.Name == "Layout1")).Succeeded);
            var tableSettings = new CadSheetListTableSettings { IncludeSubsetHeaders = true };
            string tableHandle = CadSheetListTable.Insert(tableDoc, reopened, tableSettings, new GeoPoint2(0, 100));
            var table = (DxfTable)tableDoc.FindEntity(tableHandle);
            Assert.Equal("Level0", table.TextString(2, 0));
            Assert.Equal("Level49", table.TextString(51, 0));
            Assert.Equal("L-50", table.TextString(52, 0));

            var trans = new CadTransmittal(reopened, null, null) { UpdateFields = false };
            string zipPath = Path.Combine(Sub("deep-ok-out"), "nested.zip");
            CadTransmittalResult res = trans.Write(trans.Gather(null), zipPath);
            Assert.True(File.Exists(zipPath));
            Assert.Equal(2, res.FileCount);
        }

        // #36: CadSheetView.NamedView follows sheet file rename and eTransmit relocation.
        [Fact]
        public void SheetViewNamedView_FollowsFileRename_AndTransmittalRelocation()
        {
            string setDir = Sub("view-rename");
            string oldDwg = SheetSetTestDrawings.Write(setDir, "A-101 Old.dwg", "A-101");
            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "Set", null);
            file.Change(set =>
            {
                CadSheetSetSheet s = set.ImportLayouts(oldDwg, new[] { "A-101" }, false).Single();
                s.Number = "A-101";
                s.Title = "Old";
                s.AddView(
                    "1",
                    "Plan",
                    new CadDrawingReference(CadFileReference.FromPath(oldDwg, setDir), "Plan", "1A", "2"),
                    null
                );
            });

            file.Change(set => set.Sheets.Single().RenameAndRenumber("A-101", "New", fileName: "A-101 New.dwg"));

            string newDwg = Path.Combine(setDir, "A-101 New.dwg");
            CadSheetView renamedView = file.SheetSet.Sheets.Single().Views.Single();
            Assert.Equal(newDwg, renamedView.NamedView.File.Resolve(file.Folder), ignoreCase: true);

            // External sheet relocated to Files\ in eTransmit must also rewrite its view's NamedView.
            string setDir2 = Sub("view-trans-set");
            string extDir = Sub("view-trans-ext");
            string extDwg = SheetSetTestDrawings.Write(extDir, "E-101.dwg", "E-101");
            string dst2 = Path.Combine(setDir2, "Set2.dst");
            CadSheetSetFile file2 = CadSheetSetFile.Create(dst2, "Set2", null);
            file2.Change(set =>
            {
                CadSheetSetSheet s = set.ImportLayouts(extDwg, new[] { "E-101" }, false).Single();
                s.Number = "E-101";
                s.Title = "Ext";
                s.AddView(
                    "1",
                    "Detail",
                    new CadDrawingReference(CadFileReference.FromPath(extDwg, setDir2), "Detail", "2A", "2"),
                    null
                );
            });

            var transmittal = new CadTransmittal(file2, null, null) { UpdateFields = false };
            string zipPath = Path.Combine(Sub("view-trans-out"), "pack.zip");
            transmittal.Write(transmittal.Gather(null), zipPath);

            string unpacked = Sub("view-trans-unpack");
            ZipFile.ExtractToDirectory(zipPath, unpacked);
            Directory.Delete(extDir, true);

            CadSheetSetFile packed = CadSheetSetFile.Open(Path.Combine(unpacked, "Set2.dst"));
            CadSheetView packedView = packed.SheetSet.Sheets.Single().Views.Single();
            Assert.Equal(@".\Files\E-101.dwg", packedView.NamedView.File.RelativeFileName);
            Assert.Equal(
                Path.Combine(unpacked, "Files", "E-101.dwg"),
                packedView.NamedView.File.Resolve(packed.Folder),
                ignoreCase: true
            );
        }

        // #37: CadSheetSetLock.Release does not delete .DBL while another writer holds it open, and Read retries exclusive creation deterministically.
        [Fact]
        public void SheetSetLock_ReleaseDoesNotDeleteUnderConcurrentWriter_AndReadRetriesBriefExclusiveWrite()
        {
            string dir = Sub("lock-race");
            string dst = Path.Combine(dir, "Tower.dst");
            CadSheetSetFile.Create(dst, "Tower", null);
            string dbl = CadSheetSetLock.PathOf(dst);

            // (c) Another writer holds .DBL open for write: Release must NOT delete it out from under the writer.
            CadSheetSetLock.Take(dst);
            using (
                var writer = new FileStream(
                    dbl,
                    FileMode.Open,
                    FileAccess.ReadWrite,
                    FileShare.ReadWrite | FileShare.Delete
                )
            )
            {
                Assert.False(CadSheetSetLock.Release(dst));
                Assert.True(File.Exists(dbl));
            }

            Assert.True(CadSheetSetLock.Release(dst));
            Assert.False(File.Exists(dbl));

            // (a) Exclusive lock creation by another user: Read hits sharing violation on attempt 0, retries once the writer closes, and reads the real owner.
            using (var opened = new ManualResetEventSlim(false))
            using (var release = new ManualResetEventSlim(false))
            using (var closed = new ManualResetEventSlim(false))
            {
                Exception threadError = null;
                var writerThread = new Thread(() =>
                {
                    try
                    {
                        using (
                            var exclusive = new FileStream(dbl, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                        )
                        {
                            opened.Set();
                            if (!release.Wait(30000))
                            {
                                throw new TimeoutException("Timed out waiting for Read retry signal.");
                            }

                            byte[] other = CadSheetSetLock.Bytes("OTHERUSER", "OTHERPC");
                            exclusive.Write(other, 0, other.Length);
                        }
                    }
                    catch (Exception e)
                    {
                        threadError = e;
                    }
                    finally
                    {
                        closed.Set();
                    }
                })
                {
                    IsBackground = true,
                };

                writerThread.Start();
                Assert.True(opened.Wait(30000), "Writer thread did not open .DBL in time.");

                int retries = 0;
                CadSheetSetLock observed = CadSheetSetLock.Read(dst, () =>
                {
                    retries++;
                    release.Set();
                    Assert.True(closed.Wait(30000), "Writer thread did not close .DBL in time.");
                });

                Assert.True(closed.Wait(30000), "Writer thread did not exit in time.");
                Assert.Null(threadError);
                Assert.Equal(1, retries);
                Assert.NotNull(observed);
                Assert.Equal("OTHERUSER", observed.UserName);
                Assert.Equal("OTHERPC", observed.Machine);
            }
        }

        // #38: CadSheetView.Category returns null cleanly after view or owning sheet is removed.
        [Fact]
        public void SheetView_CategoryReturnsNullWhenDetached()
        {
            string dir = Sub("detached-cat");
            CadSheetSetFile file = CadSheetSetFile.Create(Path.Combine(dir, "Set.dst"), "Set", null);
            CadSheetView removedView = null;
            CadSheetView viewOnRemovedSheet = null;
            file.Change(set =>
            {
                CadViewCategory cat = set.AddViewCategory("Plans", null);
                CadSheetSetSheet s1 = set.AddSheet("A-1", "One", null);
                removedView = s1.AddView("1", "V1", null, cat);
                Assert.Equal(cat.Id, removedView.Category.Id);
                s1.RemoveView(removedView);

                CadSheetSetSheet s2 = set.AddSheet("A-2", "Two", null);
                viewOnRemovedSheet = s2.AddView("2", "V2", null, cat);
                set.Remove(s2);
            });

            Assert.Null(removedView.Category);
            Assert.Null(viewOnRemovedSheet.Category);
        }

        // #39: CadFileReference.RelativeTo strips \\?\ and \\?\UNC\ prefixes before splitting segments.
        [Fact]
        public void FileReference_RelativeTo_StripsExtendedLengthPrefixes()
        {
            Assert.Equal(@".\A-101.dwg", CadFileReference.RelativeTo(@"C:\Sheets", @"\\?\C:\Sheets\A-101.dwg"));
            Assert.Equal(@".\A-101.dwg", CadFileReference.RelativeTo(@"\\?\C:\Sheets", @"C:\Sheets\A-101.dwg"));
            Assert.Equal(@".\b.dwg", CadFileReference.RelativeTo(@"\\?\UNC\srv\share\a", @"\\srv\share\a\b.dwg"));
            Assert.Equal(@"..\c.dwg", CadFileReference.RelativeTo(@"\\srv\share\a\sub", @"\\?\UNC\srv\share\a\c.dwg"));
        }

        // #58: CadSheetListColumn.Of validates enum values, and illegal path chars in document.FileName don't throw.
        [Fact]
        public void SheetListColumnAndFields_ValidateEnumAndGuardIllegalDocumentFileName()
        {
            Assert.Throws<ArgumentException>(() => CadSheetListColumn.Of((CadSheetListData)999));
            Assert.Throws<ArgumentException>(() => CadSheetListColumn.Of((CadSheetListData)999, "Bad"));

            string setDir = Sub("bad-docname");
            string sheetDwg = SheetSetTestDrawings.Write(setDir, "A-101.dwg", "A-101");
            string dstPath = Path.Combine(setDir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "Set", null);
            file.Change(set =>
            {
                CadSheetSetSheet s = set.ImportLayouts(sheetDwg, new[] { "A-101" }, false).Single();
                s.Number = "A-101";
                s.Title = "Ground";
            });

            var db = new DxfDatabase("AC1032");
            CadSheetSetHint.Write(db, dstPath, sheetDwg, "A-101", "1A", DateTime.UtcNow);
            CadDocument doc = CadDocument.From(db, "Untitled | 1");
            CadSpace layout1 = doc.Spaces.Single(s => s.Name == "Layout1");
            Assert.True(doc.ShowSpace(layout1).Succeeded);

            string handle = CadSheetListTable.Insert(doc, file, new CadSheetListTableSettings(), new GeoPoint2(0, 100));
            Assert.NotNull(handle);
            Assert.Equal("Ground", EvalSheetField(doc, layout1, @"%<\AcSm Sheet.Title>%"));
        }

        // #59: DeleteCustomProperty null check, PageSetupStyleTables trim, FIELDEVAL=0 transmittal, missing ID attributes.
        [Fact]
        public void LowAudit59_DeleteNull_TrimStyleTable_FieldEvalZero_AndMissingIds()
        {
            string dir = Sub("low59");
            string dst = Path.Combine(dir, "Set.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dst, "Set", null);

            // (b) DeleteCustomProperty(null) outside Change throws ArgumentNullException, not InvalidOperationException.
            Assert.Throws<ArgumentNullException>(() => file.SheetSet.DeleteCustomProperty(null));

            // (c) PageSetupStyleTables trims whitespace around CurrentStyleSheet.
            var setupDb = new DxfDatabase("AC1032");
            var setups = new DxfDBDictionary();
            setupDb.NamedObjectsDictionary.SetAt("ACAD_PLOTSETTINGS", setups);
            var ps = new DxfPlotSettings();
            setups.SetAt("S1", ps);
            ps.CurrentStyleSheet = " monochrome.ctb ";
            IReadOnlyList<string> tables = CadTransmittalScan.PageSetupStyleTables(setupDb);
            Assert.Equal(new[] { "monochrome.ctb" }, tables);

            // (d) PrepareDrawing with FIELDEVAL=0 and 0 repoints copies original and does not log fields updated.
            string fDir = Sub("low59-fe0");
            string fDwg = SheetSetTestDrawings.Write(fDir, "F-1.dwg", "F-1");
            CadDocument fDoc = CadDocument.Open(fDwg);
            var text = new DxfDBText { Position = new GeoPoint3(0, 0, 0), Height = 5 };
            fDoc.ModelSpace.Block.AppendEntity(text);
            CadFields.Set(text, @"%<\AcVar Date \f ""yyyy"">%", new CadFieldContext(fDoc, CadFieldContexts.Open));
            CadFields.SetEval(fDoc.Database, 0);
            fDoc.SaveAs(fDwg);
            byte[] originalBytes = File.ReadAllBytes(fDwg);

            var singleTransmittal = new CadTransmittal(fDwg, null, null) { UpdateFields = true };
            string fZip = Path.Combine(Sub("low59-out"), "fe0.zip");
            CadTransmittalResult fRes = singleTransmittal.Write(singleTransmittal.Gather(null), fZip);
            Assert.DoesNotContain(fRes.Changes, c => c.Contains("fields were updated"));
            using (ZipArchive archive = ZipFile.OpenRead(fZip))
            {
                Assert.Equal(originalBytes, ReadEntry(archive, "F-1.dwg"));
            }

            // (a) Missing ID attributes on subsets/sheets must not collide via null == null.
            string mDir = Sub("low59-nullid");
            string d1 = SheetSetTestDrawings.Write(mDir, "S1.dwg", "S1");
            string d2 = SheetSetTestDrawings.Write(mDir, "S2.dwg", "S2");
            string d3 = SheetSetTestDrawings.Write(mDir, "S3.dwg", "S3");
            string t1 = SheetSetTestDrawings.Write(mDir, "T1.dwt", "T1");
            string t2 = SheetSetTestDrawings.Write(mDir, "T2.dwt", "T2");
            string mDst = Path.Combine(mDir, "MissingIds.dst");
            CadSheetSetFile mFile = CadSheetSetFile.Create(mDst, "MainSet", null);
            string keptSheetId = null;
            mFile.Change(set =>
            {
                CadSheetSubset sub1 = set.AddSubset("SubOne");
                sub1.Template = new CadDrawingReference(CadFileReference.FromPath(t1, mDir), "T1", null, null);
                CadSheetSetSheet s1 = sub1.ImportLayouts(d1, new[] { "S1" }, false).Single();
                s1.Number = "S1";
                s1.Title = "One";
                keptSheetId = s1.Id;

                CadSheetSubset sub2 = set.AddSubset("SubTwo");
                sub2.Template = new CadDrawingReference(CadFileReference.FromPath(t2, mDir), "T2", null, null);
                CadSheetSetSheet s2 = sub2.ImportLayouts(d2, new[] { "S2" }, false).Single();
                s2.Number = "S2";
                s2.Title = "Two";

                CadSheetSetSheet s3 = sub2.ImportLayouts(d3, new[] { "S3" }, false).Single();
                s3.Number = "S3";
                s3.Title = "Three";
            });

            // Strip ID attributes from the sheet set, both subsets, and sheets S2 and S3 on disk.
            string xmlText = CadDstCodec.Decode(File.ReadAllBytes(mDst));
            XDocument xdoc = CadDstXml.Parse(xmlText);
            xdoc.Root.Element("AcSmSheetSet").Attribute("ID")?.Remove();
            foreach (XElement sub in xdoc.Descendants("AcSmSubset"))
            {
                sub.Attribute("ID")?.Remove();
            }
            foreach (XElement sh in xdoc.Descendants("AcSmSheet"))
            {
                if ((string)sh.Attribute("ID") != keptSheetId)
                {
                    sh.Attribute("ID")?.Remove();
                }
            }
            File.WriteAllBytes(mDst, CadDstCodec.Encode(CadDstXml.Write(xdoc)));

            CadSheetSetFile broken = CadSheetSetFile.Open(mDst);
            CadSheetSetSheet onlyS2NoId = broken.SheetSet.AllSheets().Single(s => s.Number == "S2");
            Assert.Null(onlyS2NoId.Id);

            // Selecting a sheet whose ID was stripped must NOT pull in S1 or S3 (whose ID is also null).
            CadSheetSetPublish pub = CadSheetSetPublish.Create(broken.SheetSet, new[] { onlyS2NoId }, null, null, null);
            Assert.Single(pub.List.Sheets);
            Assert.Equal("S2 Two", pub.List.Sheets[0].Name);

            // Transmittal Gather(null) must include BOTH templates T1.dwt and T2.dwt and label SubOne/SubTwo accurately.
            var mTrans = new CadTransmittal(broken, null, null) { UpdateFields = false };
            IReadOnlyList<CadTransmittalFile> allFiles = mTrans.Gather(null);
            Assert.Contains(allFiles, f => f.Name.Equals("T1.dwt", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(allFiles, f => f.Name.Equals("T2.dwt", StringComparison.OrdinalIgnoreCase));
            CadTransmittalFile t1File = allFiles.Single(f =>
                f.Name.Equals("T1.dwt", StringComparison.OrdinalIgnoreCase)
            );
            Assert.Contains(t1File.UsedBy, u => u.Contains("SubOne"));

            // Transmittal Gather selecting only S2 (null ID) must NOT include S1.dwg or S3.dwg.
            IReadOnlyList<CadTransmittalFile> oneFiles = mTrans.Gather(new[] { onlyS2NoId });
            Assert.Contains(oneFiles, f => f.Name.Equals("S2.dwg", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(oneFiles, f => f.Name.Equals("S1.dwg", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(oneFiles, f => f.Name.Equals("S3.dwg", StringComparison.OrdinalIgnoreCase));
        }

        // #67 & S1/S2: CadSheetSetDrawings.Save keeps read-only target refusal via CadDrawingFile.WriteAtomically,
        // and CadTransmittal.Write records each rewrite once even on CadSettingsFile.Replacing's ACL fallback.
        [Fact]
        public void SheetSetDrawingsSaveRefusesReadOnly_AndTransmittalWriteDoesNotDuplicateChangesOnAclFallback()
        {
            string dir = Sub("save-ro");
            string roDwg = SheetSetTestDrawings.Write(dir, "ro.dwg", "Sheet1");
            File.SetAttributes(roDwg, FileAttributes.ReadOnly);
            DxfDatabase db = SheetSetTestDrawings.Build("Sheet1");
            Assert.Throws<UnauthorizedAccessException>(() => CadSheetSetDrawings.Save(db, roDwg, true));

            string setDir = Sub("acl-set");
            string extDir = Sub("acl-ext");
            string extDwg = SheetSetTestDrawings.Write(extDir, "E-1.dwg", "E-1");
            string dstPath = Path.Combine(setDir, "Acl.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dstPath, "Acl", null);
            file.Change(set =>
            {
                CadSheetSetSheet s = set.ImportLayouts(extDwg, new[] { "E-1" }, false).Single();
                s.Number = "E-1";
                s.Title = "External";
            });

            string outDir = Sub("acl-out");
            string zipPath = Path.Combine(outDir, "pack.zip");
            File.WriteAllBytes(zipPath, Encoding.ASCII.GetBytes("old"));

            var deny = new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User,
                FileSystemRights.CreateFiles,
                InheritanceFlags.None,
                PropagationFlags.None,
                AccessControlType.Deny
            );
            var folderInfo = new DirectoryInfo(outDir);
            DirectorySecurity security = folderInfo.GetAccessControl();
            security.AddAccessRule(deny);
            folderInfo.SetAccessControl(security);

            CadTransmittalResult result;
            try
            {
                var transmittal = new CadTransmittal(file, null, null) { UpdateFields = false };
                result = transmittal.Write(transmittal.Gather(null), zipPath);
            }
            finally
            {
                security.RemoveAccessRule(deny);
                folderInfo.SetAccessControl(security);
            }

            Assert.Single(result.Changes);
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                Assert.NotNull(archive.GetEntry("Files/E-1.dwg"));
                Assert.NotNull(archive.GetEntry("Acl.dst"));
            }
        }
    }
}
