using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit5 findings in Xrefs (#26-#32, #77-#78, #80-#87, #106-#108).
    /// Row #79 is NOT REAL (measured in AutoCAD 2021: -XREF and -IMAGE split on '=' identically).
    /// </summary>
    public sealed class XrefsAudit5Tests : IDisposable
    {
        private readonly ScratchFolders _scratch = new ScratchFolders();

        public void Dispose() => _scratch.Dispose();

        private string Folder() => _scratch.Make("gh-xr-a5-");

        private static string SaveDrawing(string path, Action<DxfDatabase> build = null, string version = "AC1027")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            DxfDatabase db = version == "AC1027" ? CadTemplate.CreateMetric() : new DxfDatabase(version);
            build?.Invoke(db);
            db.Save(path);
            return path;
        }

        private static string SavePng(string path, int w = 40, int h = 30)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                bitmap.Erase(SKColors.Red);
                using (SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
                {
                    File.WriteAllBytes(path, data.ToArray());
                }
            }

            return path;
        }

        private static string SaveMinimalPdf(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            const string pdf =
                "%PDF-1.4\n"
                + "1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n"
                + "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj\n"
                + "3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 72 72] >> endobj\n"
                + "xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000058 00000 n \n0000000115 00000 n \n"
                + "trailer << /Size 4 /Root 1 0 R >>\nstartxref\n183\n%%EOF\n";
            File.WriteAllText(path, pdf);
            return path;
        }

        // #26: Invalid FileName clears _fileName so SavedPath does not throw
        [Fact]
        public void Row26_InvalidAttachFileNameClearsFileNameSoSavedPathDoesNotThrow()
        {
            string folder = Folder();
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"));
            CadDocument doc = CadDocument.Open(hostPath);
            var req = new CadAttachRequest(doc, CadAttachKind.Xref);

            req.FileName = @"C:\bad|path.dxf";
            Assert.NotNull(req.Error);
            Assert.Equal(string.Empty, req.SavedPath);
        }

        // #27: Nested xref reload works for both OpenCAD2D-attached and AutoCAD-saved relative nested records
        [Fact]
        public void Row27_NestedXrefReloadWorksViaWildcardAndRelativeToParentFolder()
        {
            string folder = Folder();
            string sub = Path.Combine(folder, "sub");
            string detailPath = SaveDrawing(Path.Combine(sub, "detail.dxf"), db =>
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)))
            );
            string planPath = SaveDrawing(Path.Combine(sub, "plan.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref(".\\detail.dxf", "detail"))
                )
            );
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("sub\\plan.dxf", "plan"))
                )
            );

            CadDocument doc = CadDocument.Open(hostPath);
            // Force initial load
            Assert.Equal(2, doc.Xrefs.GetReferences().Count);

            // Modify detail.dxf on disk (longer line + later timestamp)
            SaveDrawing(detailPath, db =>
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(20, 5, 0)));
            });
            File.SetLastWriteTimeUtc(detailPath, DateTime.UtcNow.AddSeconds(5));

            CadCommandSession session = Session(doc);
            Run(session, "-XREF", "R", "detail");
            Assert.DoesNotContain("No matching xref names found.", session.History);
            Assert.Contains("\"detail\" loaded: " + Path.GetFullPath(detailPath), session.History);

            // Case 2: AutoCAD-saved nested xref record in host BlockTable with ".\detail.dxf"
            SaveDrawing(detailPath, db =>
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0)));
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(30, 10, 0)));
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(30, 20, 0)));
            });
            File.SetLastWriteTimeUtc(detailPath, DateTime.UtcNow.AddSeconds(10));
            doc.Database.AttachXref(".\\detail.dxf", "detail");

            CadCommandSession session2 = Session(doc);
            Run(session2, "-XREF", "R", "*");
            Assert.DoesNotContain("\".\\detail.dxf\" cannot be found.", session2.History);
            Assert.Contains("\"detail\" loaded: " + Path.GetFullPath(detailPath), session2.History);
        }

        // #28: Dispose stops watching cleanly, refuses late Watch/WatchFiles=true without leaking watchers or firing FilesChanged, and handles UnauthorizedAccess
        [Fact]
        public async Task Row28_ConcurrentReadAndDisposeDoesNotLeakOrThrow()
        {
            string folder = Folder();
            string gridPath = SaveDrawing(Path.Combine(folder, "grid.dxf"));
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("grid.dxf", "grid"))
                )
            );

            // Deterministic check 1: Watch() called after WatchFiles=false / Dispose() (the exact race window) must not create a watcher or fire FilesChanged
            {
                CadDocument doc = CadDocument.Open(hostPath);
                var lateFired = new ManualResetEventSlim(false);
                doc.Xrefs.FilesChanged += (s, e) => lateFired.Set();
                doc.Xrefs.Read(gridPath);
                doc.Xrefs.Dispose();
                // Enabling WatchFiles after Dispose must stay false, and a late Watch() call must be ignored
                doc.Xrefs.WatchFiles = true;
                Assert.False(doc.Xrefs.WatchFiles);
                doc.Xrefs.Watch(gridPath);
                File.AppendAllText(gridPath, "\n");
                Assert.False(lateFired.Wait(300));
            }

            // Deterministic check 2: Watch() while WatchFiles==false must not attach a watcher
            {
                CadDocument doc = CadDocument.Open(hostPath);
                var fired = new ManualResetEventSlim(false);
                doc.Xrefs.FilesChanged += (s, e) => fired.Set();
                Assert.False(doc.Xrefs.WatchFiles);
                doc.Xrefs.Watch(gridPath);
                File.AppendAllText(gridPath, "\n");
                Assert.False(fired.Wait(300));
                doc.Xrefs.Dispose();
            }

            for (int i = 0; i < 10; i++)
            {
                CadDocument doc = CadDocument.Open(hostPath);
                bool firedAfterDispose = false;
                bool disposed = false;
                doc.Xrefs.FilesChanged += (s, e) =>
                {
                    if (Volatile.Read(ref disposed))
                    {
                        firedAfterDispose = true;
                    }
                };
                doc.Xrefs.WatchFiles = true;
                Task reader = Task.Run(() => doc.Xrefs.Read(gridPath));
                Task disposer = Task.Run(() =>
                {
                    doc.Xrefs.Dispose();
                    Volatile.Write(ref disposed, true);
                });
                await Task.WhenAll(reader, disposer);
                Assert.False(firedAfterDispose);
            }

            // Also verify Watch() handles UnauthorizedAccessException on a restricted folder
            string lockedDir = Path.Combine(folder, "locked-watch");
            Directory.CreateDirectory(lockedDir);
            string lockedDxf = SaveDrawing(Path.Combine(lockedDir, "x.dxf"));
            var rule = new System.Security.AccessControl.FileSystemAccessRule(
                System.Security.Principal.WindowsIdentity.GetCurrent().User,
                System.Security.AccessControl.FileSystemRights.ListDirectory,
                System.Security.AccessControl.AccessControlType.Deny
            );
            System.Security.AccessControl.DirectorySecurity sec = Directory.GetAccessControl(lockedDir);
            sec.AddAccessRule(rule);
            Directory.SetAccessControl(lockedDir, sec);

            try
            {
                CadDocument lockedDoc = CadDocument.Open(hostPath);
                lockedDoc.Xrefs.WatchFiles = true;
                // Must not throw UnauthorizedAccessException when watching restricted folder
                lockedDoc.Xrefs.Read(lockedDxf);
                lockedDoc.Xrefs.Dispose();
            }
            finally
            {
                sec.RemoveAccessRule(rule);
                Directory.SetAccessControl(lockedDir, sec);
            }
        }

        // #29: Indirect circular xref detection (host -> A -> host and host -> A -> B -> A)
        [Fact]
        public void Row29_IndirectCircularXrefsDoNotLoopInGetReferencesOrSucceedInBind()
        {
            string folder = Folder();
            string hostPath = Path.Combine(folder, "host.dxf");
            string aPath = Path.Combine(folder, "a.dxf");
            string bPath = Path.Combine(folder, "b.dxf");

            SaveDrawing(aPath, db =>
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("host.dxf", "host"))
                );
            });
            SaveDrawing(hostPath, db =>
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)));
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("a.dxf", "a")));
            });

            CadDocument doc = CadDocument.Open(hostPath);
            IReadOnlyList<CadExternalReference> refs = doc.Xrefs.GetReferences();
            // Must NOT repeat 'a' under 'host' (3 rows: a, host, a)
            Assert.True(refs.Count <= 2, "Circular reference repeated: " + string.Join(", ", refs.Select(r => r.Name)));

            // -XREF Bind a must refuse circular reference
            CadCommandSession session = Session(doc);
            Run(session, "-XREF", "B", "a");
            Assert.True(doc.Database.BlockTable["a"].IsFromExternalReference);

            // Also A -> B -> A cycle must be refused by Bind
            SaveDrawing(aPath, db =>
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("b.dxf", "b")))
            );
            SaveDrawing(bPath, db =>
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("a.dxf", "a")))
            );
            CadDocument doc2 = CadDocument.Open(hostPath);
            CadCommandSession session2 = Session(doc2);
            Run(session2, "-XREF", "B", "a");
            Assert.True(doc2.Database.BlockTable["a"].IsFromExternalReference);
        }

        // #30: Bad SupportFolders entry does not poison Locate for valid paths
        [Fact]
        public void Row30_BadSupportFolderEntryDoesNotBreakLocateForValidPath()
        {
            string folder = Folder();
            string existing = SaveDrawing(Path.Combine(folder, "existing.dxf"));
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder, "host.dxf"));
            doc.SupportFolders = new[] { null, "\"C:\\Support\"" };

            Assert.Equal(Path.GetFullPath(existing), doc.Xrefs.Locate(existing));
        }

        // #31: IMAGECLIP 0-vertex polyline guard, rotated Rectangular in image axes (refuses collinear & re-asks, keeps Rectangle type 1), self-intersecting checks
        [Fact]
        public void Row31_ImageClipGuardsEmptyPolylineRotatedRectAndSelfIntersection()
        {
            string folder = Folder();
            string png = SavePng(Path.Combine(folder, "logo.png"));
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"));
            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);
            Run(session, "-IMAGE", "A", png, "0,0", "10", "45");
            DxfRasterImage img = Assert.Single(All<DxfRasterImage>(doc.ModelSpace));

            // 1. Empty closed polyline must not throw ArgumentOutOfRangeException (re-prompts Select polyline:)
            var emptyPl = new DxfPolyline { Closed = true };
            doc.Database.ModelSpace.AppendEntity(emptyPl);
            doc.Regen();
            Run(session, "IMAGECLIP", new[] { img.Handle }, "N", "S", new[] { emptyPl.Handle });
            Assert.True(session.IsRunning);
            Assert.Contains("Invalid clipping boundary.", session.History);
            Run(session, Esc);

            // 2. Rectangular clip on 45-deg rotated image: (0,0)-(10,10) lies along the image U axis -> refused and re-asks opposite corner (matching AutoCAD 2021)
            Run(session, "IMAGECLIP", new[] { img.Handle }, "N", "R", P(0, 0), P(10, 10));
            Assert.Contains("Zero size rectangular clipping boundary is not allowed.", session.History);
            Assert.True(session.IsRunning);
            Assert.Contains("Specify opposite corner point", session.PromptText);

            // Giving a valid opposite corner (2,8) completes the command with Rectangular (type 1, 2 vertices in DXF)
            Run(session, P(2, 8));
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Rectangle, img.ClipBoundaryType);
            IReadOnlyList<GeoPoint2> rectPixels = img.GetClipBoundary();
            Assert.Equal(5, rectPixels.Count);
            // Axis-aligned in pixel space: edges alternate horizontal/vertical in pixel coordinates
            Assert.Equal(rectPixels[0].X, rectPixels[1].X, 9);
            Assert.Equal(rectPixels[1].Y, rectPixels[2].Y, 9);
            Assert.Equal(rectPixels[2].X, rectPixels[3].X, 9);
            Assert.Equal(rectPixels[3].Y, rectPixels[4].Y, 9);
            string[] dxfLines = doc.Database.ToText().Replace("\r\n", "\n").Split('\n');
            int imageIdx = Array.LastIndexOf(dxfLines, "IMAGE");
            Assert.True(imageIdx >= 0);
            string code71 = null;
            string code91 = null;

            for (int i = imageIdx + 1; i + 1 < dxfLines.Length && dxfLines[i].Trim() != "0"; i += 2)
            {
                if (dxfLines[i].Trim() == "71")
                {
                    code71 = dxfLines[i + 1].Trim();
                }
                else if (dxfLines[i].Trim() == "91")
                {
                    code91 = dxfLines[i + 1].Trim();
                }
            }

            Assert.Equal("1", code71);
            Assert.Equal("2", code91);

            // 3. AutoCAD 2021 (im53a-acad/probe8.utf8.txt, 40x30 image at (0,0) scale 10 rot 45):
            // (0,0)-(10,0) lies below the image's bottom edge (V < 0), so both corners clamp to pixel Y = 29.5 -> refused with
            // "Zero size rectangular clipping boundary is not allowed." and re-asks opposite corner; (0,10) is accepted as
            // Rectangular (71=1, 91=2) with clamped pixel bounds (-0.5, 1.21573) and (27.7843, 29.5).
            Run(session, "IMAGECLIP", new[] { img.Handle }, "N", "Y", "R", P(0, 0), P(10, 0));
            Assert.True(session.IsRunning);
            Assert.Contains("Zero size rectangular clipping boundary is not allowed.", session.History);
            Assert.Contains("Specify opposite corner point", session.PromptText);

            Run(session, P(0, 10));
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Rectangle, img.ClipBoundaryType);
            IReadOnlyList<GeoPoint2> rect010 = img.GetClipBoundary();
            Assert.Equal(-0.5, rect010.Min(p => p.X), 4);
            Assert.Equal(27.7843, rect010.Max(p => p.X), 3);
            Assert.Equal(1.21573, rect010.Min(p => p.Y), 3);
            Assert.Equal(29.5, rect010.Max(p => p.Y), 4);

            // 4. Self-intersecting Polygonal boundary is accepted by AutoCAD 2021 (while Select polyline refuses it)
            Run(
                session,
                "IMAGECLIP",
                new[] { img.Handle },
                "N",
                "Y",
                "P",
                P(0, 0),
                P(10, 10),
                P(10, 0),
                P(0, 10),
                Enter
            );
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Poly, img.ClipBoundaryType);
        }

        // #32: PlaceImage checks R12 NamedObjectsDictionary, invalid name, non-positive/non-finite scale
        [Fact]
        public void Row32_PlaceImageGuardsR12InvalidNameAndInvalidScale()
        {
            string folder = Folder();
            string png = SavePng(Path.Combine(folder, "logo.png"));

            // R12 drawing has no NamedObjectsDictionary
            string r12Path = Path.Combine(folder, "r12.dxf");
            File.WriteAllText(
                r12Path,
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n"
            );
            CadDocument r12 = CadDocument.From(DxfDatabase.Open(r12Path), "r12.dxf");
            CadCommandSession s1 = Session(r12);
            Run(s1, "-IMAGE", "A", png, "0,0", "1", "0");
            Assert.Empty(All<DxfRasterImage>(r12.ModelSpace));

            // Opened, the drawing is brought to AutoCAD 2018 and takes the image.
            CadDocument opened = CadDocument.Open(r12Path);
            Run(Session(opened), "-IMAGE", "A", png, "0,0", "1", "0");
            Assert.Single(All<DxfRasterImage>(opened.ModelSpace));

            // Invalid name (blank after '=') and invalid scale when !SpecifyScaleOnScreen
            CadDocument doc = CadDocument.Open(SaveDrawing(Path.Combine(folder, "host.dxf")));
            CadCommandSession s2 = Session(doc);
            Run(s2, "-IMAGE", "A", " =" + png, "0,0", "1", "0");
            Assert.Empty(All<DxfRasterImage>(doc.ModelSpace));

            CadCommandSession s3 = Session(doc);
            s3.UiRequested += (sender, e) =>
            {
                if (e.Payload is CadAttachRequest req)
                {
                    req.FileName = png;
                    req.SpecifyPointOnScreen = false;
                    req.SpecifyScaleOnScreen = false;
                    req.Scale = new GeoVector3(0.0, 1.0, 1.0);
                    req.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(s3, "IMAGEATTACH");
            Assert.Empty(All<DxfRasterImage>(doc.ModelSpace));
        }

        // #77: PDF underlay with same name does not interfere with -XREF Detach of nested xref
        [Fact]
        public void Row77_PdfUnderlaySameNameDoesNotInterfereWithXrefDetach()
        {
            string folder = Folder();
            string planPath = SaveDrawing(Path.Combine(folder, "plan.dxf"));
            string sitePath = SaveDrawing(Path.Combine(folder, "site.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("plan.dxf", "plan"))
                )
            );
            string pdfPath = SaveMinimalPdf(Path.Combine(folder, "plan.pdf"));
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"), db =>
            {
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("site.dxf", "site"))
                );
                DxfDBDictionary pdfDict = DxfPdfDefinition.CreatePdfDictionary(db);
                var def = new DxfPdfDefinition(pdfPath, "1");
                pdfDict.SetAt("plan", def);
                db.ModelSpace.AppendEntity(new DxfPdfUnderlay(def));
            });

            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);
            Run(session, "-XREF", "D", "plan");
            Assert.Contains("Xref plan has multiple references. Not detached.", session.History);
        }

        // #78: Direct top-level xref C is not reported orphaned when also nested under unloaded A
        [Fact]
        public void Row78_DirectXrefAlsoNestedUnderUnloadedParentCanStillBeReloaded()
        {
            string folder = Folder();
            string cPath = SaveDrawing(Path.Combine(folder, "c.dxf"));
            string aPath = SaveDrawing(Path.Combine(folder, "a.dxf"), db =>
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("c.dxf", "c")))
            );
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"), db =>
            {
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("a.dxf", "a")));
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(10, 0, 0), db.AttachXref("c.dxf", "c")));
            });

            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);
            Run(session, "-XREF", "U", "a");
            int beforeReload = session.History.Count;
            Run(session, "-XREF", "R", "c");
            string[] reloadOut = session.History.Skip(beforeReload).ToArray();
            Assert.DoesNotContain("\"c\" is orphaned.", reloadOut);
            Assert.Contains("Reload Xref \"c\": c.dxf", reloadOut);
        }

        // #80: -XREF Attach XYZ scale rejects Z == 0
        [Fact]
        public void Row80_XrefAttachXyzScaleRejectsZeroZ()
        {
            string folder = Folder();
            string gridPath = SaveDrawing(Path.Combine(folder, "grid.dxf"));
            CadDocument doc = CadDocument.Open(SaveDrawing(Path.Combine(folder, "host.dxf")));
            CadCommandSession session = Session(doc);

            Run(session, "-XREF", "A", gridPath, "0,0", "XYZ", "1", "1", "0", "0");
            Assert.Contains("Value must be nonzero.", session.History);
            Assert.Empty(All<DxfBlockReference>(doc.ModelSpace));
        }

        // #81: CadXrefBlocks deduplicates diamond graph and marks corrupt unreferenced xref as unresolved
        [Fact]
        public void Row81_CadXrefBlocksDeduplicatesDiamondAndMarksCorruptUnreferencedUnresolved()
        {
            string folder = Folder();
            string cPath = SaveDrawing(Path.Combine(folder, "c.dxf"), db =>
            {
                var bolt = new DxfBlockTableRecord { Name = "BOLT" };
                db.BlockTable.Add(bolt);
                bolt.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 1));
            });
            string aPath = SaveDrawing(Path.Combine(folder, "a.dxf"), db =>
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("c.dxf", "c")))
            );
            string bPath = SaveDrawing(Path.Combine(folder, "b.dxf"), db =>
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("c.dxf", "c")))
            );
            string badPath = Path.Combine(folder, "bad.dxf");
            File.WriteAllText(badPath, "not a dxf");

            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"), db =>
            {
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("a.dxf", "a")));
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(10, 0, 0), db.AttachXref("b.dxf", "b")));
                db.AttachXref("bad.dxf", "bad");
            });

            CadDocument doc = CadDocument.Open(hostPath);
            CadXrefBlocks blocks = CadXrefBlocks.Of(doc);

            Assert.Single(blocks.References, r => r.Key == "c");
            Assert.Single(blocks.Dependents, d => d.Name == "c|BOLT");
            Assert.Contains(blocks.References, r => r.Key == "bad" && r.Value == "unresolved");
        }

        // #82: Unload -> Detach -> Undo preserves IsUnloaded; Bind refuses unloaded nested xref
        [Fact]
        public void Row82_DetachUndoPreservesUnloadedStateAndBindRefusesUnloadedNestedXref()
        {
            string folder = Folder();
            string childPath = SaveDrawing(Path.Combine(folder, "child.dxf"));
            string parentPath = SaveDrawing(Path.Combine(folder, "parent.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("child.dxf", "child"))
                )
            );
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("parent.dxf", "parent"))
                )
            );

            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);
            Run(session, "-XREF", "U", "parent");
            Assert.True(doc.Xrefs.IsUnloaded("parent"));

            Run(session, "-XREF", "D", "parent");
            Assert.True(doc.Undo());
            Assert.True(doc.Xrefs.IsUnloaded("parent"));

            // Reload parent, unload nested child, then try to Bind parent -> must refuse
            Run(session, "-XREF", "R", "parent");
            doc.Xrefs.SetUnloaded("child", true);
            Run(session, "-XREF", "B", "parent");
            Assert.True(doc.Database.BlockTable["parent"].IsFromExternalReference);
        }

        // #83: IMAGECLIP, TRANSPARENCY, and CadImageEditor respect locked layers without empty Undo step
        [Fact]
        public void Row83_ImageClipTransparencyAndEditorRespectLockedLayer()
        {
            string folder = Folder();
            string png = SavePng(Path.Combine(folder, "logo.png"));
            CadDocument doc = CadDocument.Open(SaveDrawing(Path.Combine(folder, "host.dxf")));
            CadCommandSession session = Session(doc);
            Run(session, "-IMAGE", "A", png, "0,0", "10", "0");
            DxfRasterImage img = Assert.Single(All<DxfRasterImage>(doc.ModelSpace));
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LK", IsLocked = true });
            img.Layer = "LK";
            img.IsClipped = true;
            img.ImageTransparency = false;

            CadUndoStep before = doc.NextUndo;
            Run(session, "IMAGECLIP", new[] { img.Handle }, "OFF");
            Assert.True(img.IsClipped);
            Assert.Contains("The image is on a locked layer.", session.History);

            Run(session, "TRANSPARENCY", new[] { img.Handle }, Enter, "ON");
            Assert.False(img.ImageTransparency);

            CadEditResult edit = CadImageEditor.SetShown(doc, new[] { img.Handle }, false);
            Assert.False(edit.Succeeded);

            // The commands that were refused are steps of no edits (AutoCAD 2021 makes one of every command).
            UndoSteps.AssertOnlyEmptyStepsSince(doc, before);
        }

        // #84: Clipped() uses tolerance and checks IsClipInverted
        [Fact]
        public void Row84_ClippedUsesToleranceAndChecksInvert()
        {
            string folder = Folder();
            string png = SavePng(Path.Combine(folder, "logo.png"), 40, 30);
            CadDocument doc = CadDocument.Open(SaveDrawing(Path.Combine(folder, "host.dxf")));
            CadCommandSession session = Session(doc);
            Run(session, "-IMAGE", "A", png, "0,0", "10", "0");
            DxfRasterImage img = Assert.Single(All<DxfRasterImage>(doc.ModelSpace));

            // Nearly whole image within floating-point roundtrip epsilon
            img.SetClipBoundary(
                DxfClipBoundaryType.Rectangle,
                new[]
                {
                    new GeoPoint2(-0.5, -0.5),
                    new GeoPoint2(39.5 + 1E-12, -0.5),
                    new GeoPoint2(39.5 + 1E-12, 29.5),
                    new GeoPoint2(-0.5, 29.5),
                    new GeoPoint2(-0.5, -0.5),
                }
            );
            img.IsClipped = true;
            Assert.False(CadCommands.Clipped(img));

            // AutoCAD 2021 (probe4.utf8.txt:117-169): IMAGECLIP Delete on an inverted clip writes 280=0 and keeps 290=1;
            // the image is no longer clipped (next IMAGECLIP New does not ask "Delete old boundary?").
            img.SetClipBoundaryToWholeImage();
            img.IsClipped = true;
            img.IsClipInverted = true;
            Assert.False(CadCommands.Clipped(img));

            // Active clip boundary (280 = 1) with IsClipInverted = true IS clipped even when boundary covers whole image
            img.SetClipBoundary(
                DxfClipBoundaryType.Rectangle,
                new[]
                {
                    new GeoPoint2(-0.5, -0.5),
                    new GeoPoint2(39.5, -0.5),
                    new GeoPoint2(39.5, 29.5),
                    new GeoPoint2(-0.5, 29.5),
                    new GeoPoint2(-0.5, -0.5),
                }
            );
            img.IsClipped = true;
            img.IsClipInverted = true;
            Assert.True(CadCommands.Clipped(img));
        }

        // #85: Reload of previously NotFound xref prints "loaded:" instead of "has not changed."
        [Fact]
        public void Row85_ReloadOfPreviouslyNotFoundXrefSaysLoadedNotUnchanged()
        {
            string folder = Folder();
            string gridPath = Path.Combine(folder, "grid.dxf");
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("grid.dxf", "grid"))
                )
            );

            CadDocument doc = CadDocument.Open(hostPath);
            Assert.Equal(CadReferenceStatus.NotFound, Assert.Single(doc.Xrefs.GetReferences()).Status);

            SaveDrawing(gridPath);
            CadCommandSession session = Session(doc);
            Run(session, "-XREF", "R", "grid");
            Assert.Contains("\"grid\" loaded: " + Path.GetFullPath(gridPath), session.History);
            Assert.DoesNotContain(Path.GetFullPath(gridPath) + " has not changed.", session.History);
        }

        // #86: Drive-root-relative (\xref\grid.dxf) and drive-relative (C:grid.dxf) are Relative, not Full
        [Fact]
        public void Row86_DriveRootRelativeAndDriveRelativePathsAreNotClassifiedAsFull()
        {
            Assert.Equal(CadPathType.Relative, CadXrefManager.PathTypeOf(@"\xref\grid.dxf"));
            Assert.Equal(CadPathType.Relative, CadXrefManager.PathTypeOf("C:grid.dxf"));
            Assert.Equal(CadPathType.Full, CadXrefManager.PathTypeOf(@"C:\xref\grid.dxf"));
            Assert.Equal(CadPathType.Full, CadXrefManager.PathTypeOf(@"\\server\share\grid.dxf"));
        }

        // #87: JPEG standalone 2-byte marker (TEM 0x01) before SOF0 is skipped properly
        [Fact]
        public void Row87_JpegWithTemStandaloneMarkerBeforeSof0ReadsDimensions()
        {
            string folder = Folder();
            string jpg = Path.Combine(folder, "tem.jpg");
            // SOI (FF D8), TEM (FF 01, standalone 2-byte), SOF0 (FF C0, len=11, prec=8, h=30, w=40, comps=1)
            byte[] bytes =
            {
                0xFF,
                0xD8,
                0xFF,
                0x01,
                0xFF,
                0xC0,
                0x00,
                0x0B,
                0x08,
                0x00,
                0x1E,
                0x00,
                0x28,
                0x01,
                0x01,
                0x11,
                0x00,
                0xFF,
                0xD9,
            };
            File.WriteAllBytes(jpg, bytes);

            Assert.True(CadImageFile.TryRead(jpg, out int width, out int height, out _, out _));
            Assert.Equal(40, width);
            Assert.Equal(30, height);
        }

        // #106: CadImageFile.Bitonals cache is bounded
        [Fact]
        public void Row106_BitonalCacheIsBounded()
        {
            string folder = Folder();
            string png = SavePng(Path.Combine(folder, "b.png"), 4, 4);
            DateTime start = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            for (int i = 0; i < 1100; i++)
            {
                File.SetLastWriteTimeUtc(png, start.AddSeconds(i));
                Assert.False(CadImageFile.IsBitonal(png));
            }

            var field = typeof(CadImageFile).GetField(
                "Bitonals",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static
            );
            var dict = (System.Collections.IDictionary)field.GetValue(null);
            Assert.True(dict.Count <= 1024, "Bitonals grew to " + dict.Count);
        }

        // #107: WatchFiles watches raster image folders too
        [Fact]
        public async Task Row107_WatchFilesRaisesFilesChangedForRasterImages()
        {
            string folder = Folder();
            string imgDir = Path.Combine(folder, "images");
            string png = SavePng(Path.Combine(imgDir, "logo.png"));
            CadDocument doc = CadDocument.Open(SaveDrawing(Path.Combine(folder, "host.dxf")));
            CadCommandSession session = Session(doc);
            Run(session, "-IMAGE", "A", png, "0,0", "10", "0");

            var changed = new TaskCompletionSource<bool>();
            doc.Xrefs.FilesChanged += (s, e) => changed.TrySetResult(true);
            doc.Xrefs.WatchFiles = true;

            try
            {
                SavePng(png, 44, 30);
                Task completed = await Task.WhenAny(changed.Task, Task.Delay(30000));
                Assert.Same(changed.Task, completed);
            }
            finally
            {
                doc.Xrefs.Dispose();
            }
        }

        // #108: Reloading R2018 xref into R2000 host (VISRETAIN=0) does not create empty Undo step, and missing $ACADVER is treated as modern
        [Fact]
        public void Row108_ReloadR2018XrefIntoR2000HostWithVisretain0LeavesAStepOfNoEdits()
        {
            string folder = Folder();
            string refPath = SaveDrawing(
                Path.Combine(folder, "ref.dxf"),
                db =>
                {
                    var wall = new DxfLayerTableRecord { Name = "WALL" };
                    db.LayerTable.Add(wall);
                    db.LayerTable["WALL"].TrueColor = 0x112233;
                    db.LayerTable["WALL"].LineWeight = DxfLineWeight.LineWeight050;
                    db.LayerTable["WALL"].Transparency = new DxfTransparency(127);
                    db.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "WALL" }
                    );
                },
                version: "AC1032"
            );
            string hostPath = SaveDrawing(
                Path.Combine(folder, "host.dxf"),
                db =>
                {
                    db.Visretain = false;
                    db.ModelSpace.AppendEntity(
                        new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("ref.dxf", "ref"))
                    );
                },
                version: "AC1015"
            );

            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);
            // First reload brings ref|WALL into R2000 host (LineWeight comes across; TrueColor and Transparency are R2004+)
            Run(session, "-XREF", "R", "ref");
            DxfLayerTableRecord r2000Layer = doc.Database.LayerTable["ref|WALL"];
            Assert.Equal(DxfLineWeight.LineWeight050, r2000Layer.LineWeight);
            Assert.Null(r2000Layer.TrueColor);
            Assert.Equal(new DxfTransparency(255), r2000Layer.Transparency);
            CadUndoStep afterFirst = doc.NextUndo;

            // Second reload when file unchanged must add no step that edits: its step is empty
            Run(session, "-XREF", "R", "ref");
            UndoSteps.AssertOnlyEmptyStepsSince(doc, afterFirst);

            // A host DXF written without $ACADVER (Version == null) brings R2000 properties (LineWeight, IsPlottable, Description) and creates no empty undo step on re-reload
            var tempHost = new DxfDatabase("AC1032") { Visretain = false };
            tempHost.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), tempHost.AttachXref("ref.dxf", "ref"))
            );
            string noVersionDxf = tempHost
                .ToText()
                .Replace("\r\n", "\n")
                .Replace("  9\n$ACADVER\n  1\nAC1032\n", string.Empty);
            string noVerPath = Path.Combine(folder, "nover.dxf");
            File.WriteAllText(noVerPath, noVersionDxf, new System.Text.UTF8Encoding(false));
            CadDocument noVerDoc = CadDocument.Open(noVerPath);
            Assert.Null(noVerDoc.Database.Version);
            CadCommandSession noVerSession = Session(noVerDoc);
            Run(noVerSession, "-XREF", "R", "ref");
            Assert.True(noVerDoc.Database.LayerTable.Has("ref|WALL"));
            DxfLayerTableRecord brought = noVerDoc.Database.LayerTable["ref|WALL"];
            Assert.Equal(DxfLineWeight.LineWeight050, brought.LineWeight);
            Assert.Null(brought.TrueColor);
            Assert.Equal(new DxfTransparency(255), brought.Transparency);
            CadUndoStep noVerUndo = noVerDoc.NextUndo;
            Run(noVerSession, "-XREF", "R", "ref");
            UndoSteps.AssertOnlyEmptyStepsSince(noVerDoc, noVerUndo);
        }
    }
}
