using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit19 findings in Xrefs (#17-#20, #45-#48, #66-#67).
    /// </summary>
    public sealed class XrefsAudit19Tests : IDisposable
    {
        private readonly ScratchFolders _scratch = new ScratchFolders();

        public void Dispose() => _scratch.Dispose();

        private string Folder() => _scratch.Make("gh-xr-a19-");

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

        // #17: -XREF Unload supports nested xrefs without a host BlockTable record (both by name and with '*')
        [Fact]
        public void Row17_UnloadXrefsSupportsNestedXrefsByNameAndWildcard()
        {
            string folder = Folder();
            SaveDrawing(Path.Combine(folder, "detail.dxf"), db =>
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)))
            );
            SaveDrawing(Path.Combine(folder, "plan.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("detail.dxf", "detail"))
                )
            );
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("plan.dxf", "plan"))
                )
            );

            // Direct unload of nested xref "detail"
            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);
            Run(session, "-XREF", "U", "detail");
            Assert.DoesNotContain("No matching xref names found.", session.History);
            Assert.Contains("\"detail\" is unloaded.", session.History);
            Assert.True(doc.Xrefs.IsUnloaded("detail"));
            Assert.False(doc.Xrefs.IsUnloaded("plan"));

            // Reload detail, then -XREF Unload * unloads both plan and detail (not reporting detail as orphaned)
            Run(session, "-XREF", "R", "detail");
            Assert.False(doc.Xrefs.IsUnloaded("detail"));

            int beforeWild = session.History.Count;
            Run(session, "-XREF", "U", "*");
            string[] wildOut = session.History.Skip(beforeWild).ToArray();
            Assert.True(doc.Xrefs.IsUnloaded("plan"));
            Assert.True(doc.Xrefs.IsUnloaded("detail"));
            Assert.Contains("\"plan\" is unloaded.", wildOut);
            Assert.Contains("\"detail\" is unloaded.", wildOut);
            Assert.DoesNotContain("\"detail\" is orphaned.", wildOut);
        }

        // #18: -XREF Bind * does not call top-level PlanBind on a 0-INSERT nested xref BTR using the host folder
        [Fact]
        public void Row18_BindWildcardResolvesZeroInsertNestedBtrFromParentFolder()
        {
            string folder = Folder();
            string sub = Path.Combine(folder, "sub");
            SaveDrawing(Path.Combine(sub, "detail.dxf"), db =>
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)))
            );
            SaveDrawing(Path.Combine(sub, "plan.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref(@".\detail.dxf", "detail"))
                )
            );
            // Host attaches sub\plan.dxf AND carries AutoCAD's 0-INSERT BTR for nested "detail" with relative path ".\detail.dxf"
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"), db =>
            {
                DxfBlockTableRecord planBtr = db.AttachXref(@"sub\plan.dxf", "plan");
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), planBtr));
                db.AttachXref(@".\detail.dxf", "detail");
            });

            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);
            Run(session, "-XREF", "B", "*");

            Assert.DoesNotContain(session.History, l =>
                l.IndexOf("currently not found", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Assert.False(doc.Database.BlockTable["plan"].IsFromExternalReference);
            Assert.False(doc.Database.BlockTable["detail"].IsFromExternalReference);
        }

        // #19: Display Enter(CadXrefContent) blocks circular self-reference back to HostFilePath
        [Fact]
        public void Row19_DisplayBlocksCircularReferenceBackToHostDrawing()
        {
            string folder = Folder();
            string hostPath = Path.Combine(folder, "host.dxf");
            string aPath = Path.Combine(folder, "a.dxf");

            SaveDrawing(aPath, db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(100, 0, 0), db.AttachXref("host.dxf", "host"))
                )
            );
            SaveDrawing(hostPath, db =>
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("a.dxf", "a")));
            });

            CadDocument doc = CadDocument.Open(hostPath);
            int lineCount = doc.GetDisplay(doc.ModelSpace).Items.OfType<DisplayPolyline2>().Count();
            Assert.Equal(1, lineCount);
        }

        // #20: Failed read and detached xref do not stay permanently stale in _loaded cache
        [Fact]
        public void Row20_FailedReadAndDetachedXrefRefreshCacheOnReattach()
        {
            string folder = Folder();
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"));
            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);

            // (1) Attach broken file -> fails; fix file -> re-attaching succeeds
            string brokenPath = Path.Combine(folder, "broken.dxf");
            File.WriteAllText(brokenPath, "corrupt not a dxf");
            var badReq = new CadAttachRequest(doc, CadAttachKind.Xref) { FileName = brokenPath };
            Assert.NotNull(badReq.Error);

            SaveDrawing(brokenPath, db =>
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)))
            );
            var fixedReq = new CadAttachRequest(doc, CadAttachKind.Xref) { FileName = brokenPath };
            Assert.Null(fixedReq.Error);
            Assert.NotNull(fixedReq.Drawing);

            // (2) Attach mm file -> Detach -> rewrite as Meters -> Attach again gets fresh UnitFactor=1000 and Loaded status
            string aPath = SaveDrawing(Path.Combine(folder, "a.dxf"), db =>
            {
                db.Insunits = DxfUnits.Millimeters;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            });
            Run(session, "-XREF", "A", aPath, "0,0", "1", "1", "0");
            Assert.Single(All<DxfBlockReference>(doc.ModelSpace));

            Run(session, "-XREF", "D", "a");
            Assert.Empty(All<DxfBlockReference>(doc.ModelSpace));

            SaveDrawing(aPath, db =>
            {
                db.Insunits = DxfUnits.Meters;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)));
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 20, 0)));
            });

            var reattachReq = new CadAttachRequest(doc, CadAttachKind.Xref) { FileName = aPath };
            Assert.Null(reattachReq.Error);
            Assert.Equal(1000.0, reattachReq.UnitFactor, 6);

            Run(session, "-XREF", "A", aPath, "0,0", "1", "1", "0");
            CadExternalReference row = Assert.Single(doc.Xrefs.GetReferences());
            Assert.Equal(CadReferenceStatus.Loaded, row.Status);
        }

        // #45: CadXrefBlocks.Of skips images/PDFs before calling Word() so unreferenced images are never parsed as DXF
        [Fact]
        public void Row45_CadXrefBlocksSkipsUnreferencedImageWithoutReadingItAsDxf()
        {
            string folder = Folder();
            string pngPath = SavePng(Path.Combine(folder, "logo.png"));
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"));
            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);

            Run(session, "-IMAGE", "A", pngPath, "0,0", "1", "0");
            DxfRasterImage img = Assert.Single(All<DxfRasterImage>(doc.ModelSpace));
            Run(session, "ERASE", "ALL", "");
            Assert.Empty(All<DxfRasterImage>(doc.ModelSpace));

            CadXrefBlocks blocks = CadXrefBlocks.Of(doc);
            Assert.Empty(blocks.References);
            Assert.False(doc.Xrefs.TryGetLoaded(pngPath, out _));
        }

        // #46: AskPlacing transforms Corner vector to UCS and sets default Z scale to Math.Abs(x)
        [Fact]
        public void Row46_XrefAttachCornerUsesUcsAndNegativeXUsesPositiveZ()
        {
            string folder = Folder();
            string gridPath = SaveDrawing(Path.Combine(folder, "grid.dxf"));
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"));
            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);

            // Negative X scale (-2), Y scale (1) -> Z scale = Math.Abs(-2) = 2 (measured in AutoCAD 2021)
            Run(session, "-XREF", "A", gridPath, "0,0", "-2", "1", "0");
            DxfBlockReference negX = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Assert.Equal(-2.0, negX.ScaleFactors.X, 6);
            Assert.Equal(1.0, negX.ScaleFactors.Y, 6);
            Assert.Equal(2.0, negX.ScaleFactors.Z, 6);

            // UCS rotated 90 deg, Corner (2,3) in UCS -> ScaleFactors = (2, 3, 2) (measured in AutoCAD 2021)
            Run(session, "UCS", "Z", "90");
            Run(session, "-XREF", "A", "grid.dxf", "0,0", "Corner", "2,3", "0");
            DxfBlockReference corner = All<DxfBlockReference>(doc.ModelSpace).Last();
            Assert.Equal(2.0, corner.ScaleFactors.X, 6);
            Assert.Equal(3.0, corner.ScaleFactors.Y, 6);
            Assert.Equal(2.0, corner.ScaleFactors.Z, 6);
        }

        // #47: -IMAGE Attach and -XREF Attach reject zero/negative scale factors instead of silently using default 1
        [Fact]
        public void Row47_ImageAndXrefAttachRefuseInvalidScaleInsteadOfSilentDefault()
        {
            string folder = Folder();
            string pngPath = SavePng(Path.Combine(folder, "logo.png"));
            string gridPath = SaveDrawing(Path.Combine(folder, "grid.dxf"));
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"));
            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);

            // -IMAGE Attach: -5 and 0 refused with "Value must be positive and nonzero.", then 2 accepted
            int beforeImg = session.History.Count;
            Run(session, "-IMAGE", "A", pngPath, "0,0", "-5", "0", "2", "0");
            string[] imgOut = session.History.Skip(beforeImg).ToArray();
            Assert.Contains("Value must be positive and nonzero.", imgOut);
            DxfRasterImage img = Assert.Single(All<DxfRasterImage>(doc.ModelSpace));
            Assert.Equal(2.0, img.Width, 6);

            // -XREF Attach: Y scale 0 refused with "Value must be nonzero.", then 3 accepted
            int beforeY = session.History.Count;
            Run(session, "-XREF", "A", gridPath, "0,0", "1", "0", "3", "0");
            string[] yOut = session.History.Skip(beforeY).ToArray();
            Assert.Contains("Value must be nonzero.", yOut);
            DxfBlockReference insY = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Assert.Equal(3.0, insY.ScaleFactors.Y, 6);

            // -XREF Attach: Scale option 0 refused with "Value must be nonzero.", then 4 accepted
            int beforeS = session.History.Count;
            Run(session, "-XREF", "A", "grid.dxf", "Scale", "0", "4", "10,0", "0");
            string[] sOut = session.History.Skip(beforeS).ToArray();
            Assert.Contains("Value must be nonzero.", sOut);
            DxfBlockReference insS = All<DxfBlockReference>(doc.ModelSpace).Last();
            Assert.Equal(4.0, insS.ScaleFactors.X, 6);
            Assert.Equal(4.0, insS.ScaleFactors.Y, 6);
            Assert.Equal(4.0, insS.ScaleFactors.Z, 6);
        }

        // #48: Attaching an already-defined but unloaded xref reloads it consistently (matching AutoCAD 2021) and Undo restores unloaded
        [Fact]
        public void Row48_ReattachingUnloadedXrefReloadsConsistentlyAndUndoRestoresUnloaded()
        {
            string folder = Folder();
            string gridPath = SaveDrawing(Path.Combine(folder, "grid.dxf"), db =>
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "WALL" }
                );
            });
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"));
            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);

            Run(session, "-XREF", "A", gridPath, "0,0", "1", "1", "0");
            Run(session, "-XREF", "U", "grid");
            Assert.True(doc.Xrefs.IsUnloaded("grid"));
            Assert.False(doc.Database.BlockTable["grid"].IsResolved);

            // Re-attaching an unloaded xref in AutoCAD 2021 reloads it: prints Attach/loaded and restores IsResolved & !IsUnloaded together
            int beforeReattach = session.History.Count;
            Run(session, "-XREF", "A", gridPath, "100,0", "1", "1", "0");
            string[] reattachOut = session.History.Skip(beforeReattach).ToArray();
            Assert.Contains(reattachOut, l => l.StartsWith("Attach Xref \"grid\":", StringComparison.Ordinal));
            Assert.Contains("\"grid\" loaded: " + gridPath, reattachOut);
            Assert.False(doc.Xrefs.IsUnloaded("grid"));
            Assert.True(doc.Database.BlockTable["grid"].IsResolved);
            Assert.True(doc.Database.LayerTable["grid|WALL"].IsResolved);

            // Undo puts it back to unloaded and unresolved (measured in AutoCAD 2021)
            Run(session, "U");
            Assert.True(doc.Xrefs.IsUnloaded("grid"));
            Assert.False(doc.Database.BlockTable["grid"].IsResolved);
        }

        // #66: Nested xref name colliding with a normal host block is refused with AutoCAD 2021's name-conflict error
        [Fact]
        public void Row66_NestedXrefConflictingWithNormalHostBlockIsRefusedMatchingAutoCad()
        {
            string folder = Folder();
            SaveDrawing(Path.Combine(folder, "detail.dxf"), db =>
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)) { Layer = "WALL" }
                );
            });
            string planPath = SaveDrawing(Path.Combine(folder, "plan.dxf"), db =>
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref(@".\detail.dxf", "detail"))
                )
            );

            // (1) -XREF Attach plan.dxf into a host that already has a normal block "detail" is refused
            string attachHostPath = SaveDrawing(Path.Combine(folder, "host-attach.dxf"), db =>
            {
                var normal = new DxfBlockTableRecord { Name = "detail" };
                db.BlockTable.Add(normal);
                normal.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            });
            CadDocument attachDoc = CadDocument.Open(attachHostPath);
            CadCommandSession attachSession = Session(attachDoc);
            Run(attachSession, "-XREF", "A", planPath);
            Assert.Contains(
                "** Error: Name conflict between nested Xref \"detail\" and a normal block in the current drawing.",
                attachSession.History
            );
            Assert.Empty(All<DxfBlockReference>(attachDoc.ModelSpace));

            // (2) Opening a host that already has normal block "detail" and attaches plan.dxf:
            // -XREF Reload plan reports the name conflict; -XREF Reload detail reports No matching xref names found; no detail|WALL layer.
            string hostPath = SaveDrawing(Path.Combine(folder, "host.dxf"), db =>
            {
                var normal = new DxfBlockTableRecord { Name = "detail" };
                db.BlockTable.Add(normal);
                normal.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));

                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), db.AttachXref("plan.dxf", "plan"))
                );
            });

            CadDocument doc = CadDocument.Open(hostPath);
            CadCommandSession session = Session(doc);

            int beforePlan = session.History.Count;
            Run(session, "-XREF", "R", "plan");
            string[] planOut = session.History.Skip(beforePlan).ToArray();
            Assert.Contains(
                "** Error: Name conflict between nested Xref \"detail\" and a normal block in the current drawing.",
                planOut
            );

            int beforeDetail = session.History.Count;
            Run(session, "-XREF", "R", "detail");
            string[] detailOut = session.History.Skip(beforeDetail).ToArray();
            Assert.Contains("No matching xref names found.", detailOut);
            Assert.False(doc.Database.LayerTable.Has("detail|WALL"));
        }

        // #67: Truncated JPEG SOF segment (length < 7) is rejected instead of reading into next marker
        [Fact]
        public void Row67_TruncatedJpegSofSegmentReturnsFalse()
        {
            byte[] truncated = { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x02, 0xFF, 0xC1, 0x00, 0x0B, 0x08 };
            string file = Path.Combine(Folder(), "bad.jpg");
            File.WriteAllBytes(file, truncated);

            Assert.False(CadImageFile.TryRead(file, out _, out _, out _, out _));
        }

        // Audit28 row 18: -XREF Attach re-prompts on X=0, zero Corner and bad text, matching AutoCAD 2021.
        [Fact]
        public void XrefAttach_ZeroScaleZeroCornerAndBadText_RepromptLikeAutoCad2021()
        {
            string folder = Folder();
            string gridPath = SaveDrawing(Path.Combine(folder, "grid.dxf"));
            CadDocument doc = CadDocument.Open(SaveDrawing(Path.Combine(folder, "host.dxf")));
            CadCommandSession session = Session(doc);

            // Typed X = 0 prints "Value must be nonzero." and re-prompts instead of exiting.
            int beforeZero = session.History.Count;
            Run(session, "-XREF", "A", gridPath, "0,0", "0", "2", "3", "0");
            string[] zeroOut = session.History.Skip(beforeZero).ToArray();
            Assert.Contains("Value must be nonzero.", zeroOut);
            DxfBlockReference first = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Assert.Equal(2.0, first.ScaleFactors.X, 6);
            Assert.Equal(3.0, first.ScaleFactors.Y, 6);
            Assert.Equal(2.0, first.ScaleFactors.Z, 6);

            // Corner option with zero X span prints "Value must be nonzero." and re-prompts.
            int beforeCorner = session.History.Count;
            Run(session, "-XREF", "A", "grid.dxf", "10,0", "C", "10,5", "15,8", "0");
            string[] cornerOut = session.History.Skip(beforeCorner).ToArray();
            Assert.Contains("Value must be nonzero.", cornerOut);
            DxfBlockReference second = All<DxfBlockReference>(doc.ModelSpace).Last();
            Assert.Equal(5.0, second.ScaleFactors.X, 6);
            Assert.Equal(8.0, second.ScaleFactors.Y, 6);
            Assert.Equal(5.0, second.ScaleFactors.Z, 6);

            // Non-numeric text and direct zero-width corner re-prompt, then negative X scale is accepted (Z = |X|).
            int beforeBad = session.History.Count;
            Run(session, "-XREF", "A", "grid.dxf", "20,0", "abc", "20,5", "-2", "3", "0");
            string[] badOut = session.History.Skip(beforeBad).ToArray();
            Assert.Contains("X2D corner point, or option keyword.", badOut);
            Assert.Contains("Value must be nonzero.", badOut);
            DxfBlockReference third = All<DxfBlockReference>(doc.ModelSpace).Last();
            Assert.Equal(-2.0, third.ScaleFactors.X, 6);
            Assert.Equal(3.0, third.ScaleFactors.Y, 6);
            Assert.Equal(2.0, third.ScaleFactors.Z, 6);
        }

        // Audit28 row 18 (round 2): Enter at Corner's "Specify opposite corner:" falls through to X=1 and asks Y.
        [Fact]
        public void XrefAttach_CornerEnter_FallsThroughToUnitXAndAsksYLikeAutoCad2021()
        {
            string folder = Folder();
            string gridPath = SaveDrawing(Path.Combine(folder, "grid.dxf"));
            CadDocument doc = CadDocument.Open(SaveDrawing(Path.Combine(folder, "host.dxf")));
            CadCommandSession session = Session(doc);

            Run(session, "-XREF", "A", gridPath, "10,0", "C", "", "3", "0");
            DxfBlockReference attached = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Assert.Equal(1.0, attached.ScaleFactors.X, 6);
            Assert.Equal(3.0, attached.ScaleFactors.Y, 6);
            Assert.Equal(1.0, attached.ScaleFactors.Z, 6);
        }

        // Audit28 row 18 (round 2): a corner on a turned UCS axis (residual ~1e-16) is refused with "Value must be nonzero." and re-prompts.
        [Fact]
        public void XrefAttach_RotatedUcsAxisCorner_RefusedWithinToleranceAndRepromptsLikeAutoCad2021()
        {
            string folder = Folder();
            string gridPath = SaveDrawing(Path.Combine(folder, "grid.dxf"));
            CadDocument doc = CadDocument.Open(SaveDrawing(Path.Combine(folder, "host.dxf")));
            CadCommandSession session = Session(doc);

            Run(session, "UCS", "Z", "17");
            int before = session.History.Count;
            Run(session, "-XREF", "A", gridPath, "0,0", "C", "3,0", "3,4", "0");
            string[] output = session.History.Skip(before).ToArray();
            Assert.Contains("Value must be nonzero.", output);
            DxfBlockReference attached = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));
            Assert.Equal(3.0, attached.ScaleFactors.X, 6);
            Assert.Equal(4.0, attached.ScaleFactors.Y, 6);
            Assert.Equal(3.0, attached.ScaleFactors.Z, 6);
        }
    }
}
