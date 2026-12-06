using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Red-first verification tests for audit21 MEDIUM findings (#17-#37) in <c>src/OpenCAD2D.Core/Display/</c>.
    /// </summary>
    public class DisplayAudit21MediumTests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        private static bool Near(double a, double b) => Math.Abs(a - b) <= Tol.EqualPoint;

        // Row #17 (MEDIUM): CadToleranceFrame orthonormalizes direction/normal, guards zero/collinear vectors,
        // and sets DxfSolid.Normal = z for runout symbols on tilted planes.
        [Fact]
        public void Row17_CadToleranceFrameNonOrthogonalAndTiltedPlane_OrthonormalizesAndSetsSolidNormal()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var builder = new DisplayBuilder(db);
            var style = new DxfDimStyleTableRecord
            {
                Name = "S",
                Dimtxt = 2.5,
                Dimscale = 1.0,
            };

            // (1) direction not perpendicular to normal -> frame outline must still be produced.
            CadToleranceFrame skewed = CadToleranceFrame.Of(
                @"{\Fgdt;j}%%v0.1",
                GeoPoint3.Origin,
                new GeoVector3(1, 0, 1),
                GeoVector3.ZAxis,
                style,
                null,
                t => builder.LayoutOf(t)
            );
            Assert.True(skewed.OutlineCount >= 1, $"Expected outline >= 1, got {skewed.OutlineCount}");

            // (2) zero normal and collinear direction must not throw or produce NaN.
            CadToleranceFrame zeroNormal = CadToleranceFrame.Of(
                @"0.1",
                GeoPoint3.Origin,
                GeoVector3.XAxis,
                new GeoVector3(0, 0, 0),
                style,
                null,
                t => builder.LayoutOf(t)
            );
            Assert.True(zeroNormal.OutlineCount >= 1);

            CadToleranceFrame collinear = CadToleranceFrame.Of(
                @"0.1",
                GeoPoint3.Origin,
                GeoVector3.ZAxis,
                GeoVector3.ZAxis,
                style,
                null,
                t => builder.LayoutOf(t)
            );
            Assert.True(collinear.OutlineCount >= 1);

            // (3) tilted plane with runout symbol ('h') -> DxfSolid.Normal must match tilted normal.
            var tiltedNormal = new GeoVector3(0, 0.6, 0.8);
            CadToleranceFrame tilted = CadToleranceFrame.Of(
                @"{\Fgdt;h}%%v0.1",
                GeoPoint3.Origin,
                GeoVector3.XAxis,
                tiltedNormal,
                style,
                null,
                t => builder.LayoutOf(t)
            );
            DxfSolid solid = tilted.Parts.OfType<DxfSolid>().First();
            Assert.True(
                solid.Normal.IsEqualTo(tiltedNormal, Tol),
                $"Expected solid normal {tiltedNormal}, got {solid.Normal}"
            );
        }

        // Row #18 (MEDIUM): DisplayText2.Touches uses rotated frame and Parts instead of unrotated AABB (AutoCAD 2021 verified).
        [Fact]
        public void Row18_DisplayText2Touches_RotatedAndMultilineMText_IgnoresEmptyAabbCorners()
        {
            var rotated = new DisplayText2("HELLO WORLD", 0, 0, 10, Math.PI / 4, 1, 0, 0, null, "1", "0", null, 0);
            // AutoCAD 2021 PROBE18_TEXT_MISS=0, PROBE18_TEXT_HIT=1
            Assert.False(rotated.Touches(new DisplayBox(35, 1, 45, 10)));
            Assert.True(rotated.Touches(new DisplayBox(10, 10, 20, 20)));

            // 2-line MTEXT with Parts: line 1 wide (0..100, y=40..50), line 2 short (0..10, y=20..30).
            var line1 = new DisplayText2("LONG FIRST LINE", 0, 40, 10, 0, 1, 0, 0, null, "2", "0", null, 0);
            var line2 = new DisplayText2("A", 0, 20, 10, 0, 1, 0, 0, null, "2", "0", null, 0);
            var mtext = new DisplayText2("LONG FIRST LINE\nA", 0, 50, 10, 0, 1, 0, 3, null, "2", "0", null, 0);
            mtext.SetParts(new DisplayItem2[] { line1, line2 });

            // Empty bottom-right corner below line 1, right of "A": AutoCAD PROBE18_MTEXT_EMPTYCORNER=0
            Assert.False(mtext.Touches(new DisplayBox(60, 20, 80, 30)));
            Assert.True(mtext.Touches(new DisplayBox(60, 42, 80, 48)));
        }

        // Row #19 (MEDIUM): DisplayBox.IsEmpty must treat NaN coordinates as empty so Union is not poisoned.
        [Fact]
        public void Row19_DisplayBoxWithNaN_IsEmptyAndDoesNotPoisonUnion()
        {
            DisplayBox b = DisplayBox.Empty.Add(double.NaN, 0.0);
            Assert.True(b.IsEmpty);
            Assert.Equal(0.0, b.Width);

            DisplayBox valid = new DisplayBox(0, 0, 10, 10);
            DisplayBox merged = valid.Union(b);
            Assert.False(double.IsNaN(merged.MinX));
            Assert.True(Near(0.0, merged.MinX) && Near(10.0, merged.MaxX));
        }

        // Row #20 (MEDIUM): DisplayArc2.Flatten guards tolerance <= 0 and NaN.
        [Fact]
        public void Row20_DisplayArc2Flatten_NonPositiveOrNaNTolerance_FallsBackToFineSteps()
        {
            var circle = new DisplayArc2(0, 0, 10, 0, 2 * Math.PI, null, "1", "0");
            double[] neg = circle.Flatten(-0.1);
            double[] nan = circle.Flatten(double.NaN);

            Assert.True(neg.Length > 8, $"Expected > 8 coords for negative tolerance, got {neg.Length}");
            Assert.True(nan.Length > 8, $"Expected > 8 coords for NaN tolerance, got {nan.Length}");
        }

        // Row #21 & D1 (MEDIUM): DisplayClipRegion.SegmentMeets guards NaN and empty box (shared with SegmentTouchesBox).
        [Fact]
        public void Row21_DisplayClipRegionSegmentMeets_NaNOrEmptyBox_ReturnsFalse()
        {
            var box = new DisplayBox(0, 0, 10, 10);
            Assert.False(DisplayClipRegion.SegmentMeets(box, double.NaN, 0, 1, 0));
            Assert.False(DisplayClipRegion.SegmentMeets(DisplayBox.Empty, 0, 0, 10, 10));
        }

        // Row #22 (MEDIUM): TryBulgeArc guards bulge == 0, NaN, Infinity, huge chord; NaN bulge doesn't poison bounds.
        [Fact]
        public void Row22_TryBulgeArc_ZeroNaNOrHugeInputs_ReturnsFalseAndDoesNotPoisonBounds()
        {
            Assert.False(DisplayItem2.TryBulgeArc(0, 0, 10, 0, 0.0, out _, out _, out _, out _, out _));
            Assert.False(DisplayItem2.TryBulgeArc(0, 0, 10, 0, double.NaN, out _, out _, out _, out _, out _));
            Assert.False(DisplayItem2.TryBulgeArc(0, 0, 1e200, 0, 1.0, out _, out _, out _, out _, out _));

            // Huge bulge 1e16: must return finite radius or false, never NaN/negative/bogus huge radius from tan(pi).
            if (DisplayItem2.TryBulgeArc(0, 0, 10, 0, 1e16, out double cx, out double cy, out double r, out _, out _))
            {
                Assert.False(double.IsNaN(cx) || double.IsInfinity(cx));
                Assert.False(double.IsNaN(cy) || double.IsInfinity(cy));
                Assert.True(r > 0.0 && !double.IsInfinity(r));
            }

            // Polyline with NaN bulge in DXF must not poison DisplayList2.Bounds with NaN.
            string dxf =
                "  0\nSECTION\n  2\nENTITIES\n"
                + "  0\nLWPOLYLINE\n  8\n0\n 90\n2\n 70\n0\n 10\n0.0\n 20\n0.0\n 42\nNaN\n 10\n10.0\n 20\n0.0\n 42\n0.0\n"
                + "  0\nENDSEC\n  0\nEOF\n";
            using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(dxf)))
            {
                CadDocument doc = CadDocument.Open(ms, "row22.dxf");
                DisplayList2 list = new DisplayBuilder(doc.Database, doc).Build(doc.Database.ModelSpace, true);
                Assert.False(double.IsNaN(list.Bounds.MinX));
                Assert.False(double.IsNaN(list.Bounds.MaxX));
            }
        }

        // Row #23 (MEDIUM): DisplayList2.SourceSpace holds a WeakReference so a closed DxfDatabase can be GC'd.
        [Fact]
        public void Row23_DisplayList2SourceSpace_DoesNotPinClosedDxfDatabase()
        {
            DisplayList2 list = BuildAndDropDatabase(out WeakReference dbRef);

            for (int i = 0; i < 4 && dbRef.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Assert.NotNull(list);
            Assert.False(dbRef.IsAlive, "DxfDatabase was still retained via DisplayList2.SourceSpace.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static DisplayList2 BuildAndDropDatabase(out WeakReference dbRef)
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            dbRef = new WeakReference(db);
            return list;
        }

        // Row #24 (MEDIUM): CutCurve must check IsInsideSlab at midpoint when GetSplitCurves returns < 2 for an open curve.
        [Fact]
        public void Row24_CutCurveOpenArcOutsideClipDepthTouchingFrontPlaneAtEndpoint_IsHidden()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "B" };
            db.BlockTable.Add(block);
            // Open vertical arc (normal = (0, 1, 0)) whose plane is XZ: center (0, 0, 30), radius 20.
            // Starts at angle -pi/2 -> Z = 10 - 1e-11 (barely grazing Front = 10), sweeps to +pi/2 -> Z = 50 (outside slab Z <= 10).
            var arc = new DxfArc(new GeoPoint3(0, 0, 30 - 1e-11), new GeoVector3(0, 1, 0), 20.0, 0.0, Math.PI);
            // Actually place arc in XZ plane so Z goes from 10 - 1e-11 (at start) up to 50 (outside Front = 10).
            // With Normal = (0, -1, 0), OCS X = (1, 0, 0), OCS Y = (0, 0, 1).
            var arcOutside = new DxfArc(
                new GeoPoint3(0, 0, 30.0 - 1e-11),
                new GeoVector3(0, -1, 0),
                20.0,
                -Math.PI / 2.0,
                Math.PI / 2.0
            );
            block.AppendEntity(arcOutside);

            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { new GeoPoint2(-100, -100), new GeoPoint2(100, 100) }, GeoTransform3.Identity);
            insert.SpatialFilter.FrontClip = 10.0;
            insert.SpatialFilter.BackClip = -100.0;

            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            // Only the clip frame (if any) may appear; the arc itself lies at Z in [10, 50] outside Front=10 and must be hidden.
            Assert.DoesNotContain(list.Items, item => !item.IsClipFrame);
        }

        // Row #25 (MEDIUM): Patch must not reuse an already-matched run (met[found]) on duplicate handles.
        [Fact]
        public void Row25_PatchWithDuplicateHandleThroughByHandleLookup_DoesNotDuplicateOlderEntity()
        {
            // Build a DXF with 20 erased-later entities + entity A (handle "10") at x=0..10.
            var sb = new StringBuilder();
            sb.Append("  0\nSECTION\n  2\nENTITIES\n");
            sb.Append("  0\nLINE\n  5\n10\n  8\n0\n 10\n0.0\n 20\n0.0\n 30\n0.0\n 11\n10.0\n 21\n0.0\n 31\n0.0\n");

            for (int i = 0; i < 20; i++)
            {
                string h = (0x20 + i).ToString("X");
                sb.Append(
                    $"  0\nLINE\n  5\n{h}\n  8\n0\n 10\n{i}.0\n 20\n5.0\n 30\n0.0\n 11\n{i + 1}.0\n 21\n5.0\n 31\n0.0\n"
                );
            }

            sb.Append("  0\nENDSEC\n  0\nEOF\n");
            CadDocument doc1;

            using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(sb.ToString())))
            {
                doc1 = CadDocument.Open(ms, "row25a.dxf");
            }

            DisplayList2 older = new DisplayBuilder(doc1.Database, doc1).Build(doc1.Database.ModelSpace, true);

            // Second drawing simulates >16 erased entities (forcing byHandle lookup) AND two entities sharing handle "10":
            // entity A at x=0..10 and entity C at x=500..600.
            string dxf2 =
                "  0\nSECTION\n  2\nENTITIES\n"
                + "  0\nLINE\n  5\n10\n  8\n0\n 10\n0.0\n 20\n0.0\n 30\n0.0\n 11\n10.0\n 21\n0.0\n 31\n0.0\n"
                + "  0\nLINE\n  5\n10\n  8\n0\n 10\n500.0\n 20\n0.0\n 30\n0.0\n 11\n600.0\n 21\n0.0\n 31\n0.0\n"
                + "  0\nENDSEC\n  0\nEOF\n";

            using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(dxf2)))
            {
                CadDocument doc2 = CadDocument.Open(ms, "row25b.dxf");
                DisplayList2 patched = new DisplayBuilder(doc2.Database, doc2).Patch(
                    doc2.Database.ModelSpace,
                    true,
                    older,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                    0
                );

                Assert.Contains(patched.Items, item => item.Bounds.MaxX >= 599.0);
            }
        }

        // Row #26 (MEDIUM): TryPatchInPlace must check ListsLinkedColumns on newly appended entities too.
        [Fact]
        public void Row26_TryPatchInPlaceWithNewlyAppendedLinkedColumnMText_DoesNotDuplicateColumns()
        {
            CadDocument doc = Blank();
            DxfDatabase db = doc.Database;
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            DisplayList2 older = new DisplayBuilder(db, doc).Build(db.ModelSpace, true);

            // Append a parent MTEXT + linked column child MTEXT without naming them in handles, forcing TryPatchInPlace's added>0 path.
            var parent = new DxfMText
            {
                Location = new GeoPoint3(20, 20, 0),
                TextHeight = 5.0,
                Width = 40.0,
                Contents = "Column 1 text",
            };
            var child = new DxfMText
            {
                Location = new GeoPoint3(70, 20, 0),
                TextHeight = 5.0,
                Width = 40.0,
                Contents = "Column 2 text",
            };
            db.ModelSpace.AppendEntity(parent);
            db.ModelSpace.AppendEntity(child);

            // Mark child as a linked column of parent via ACAD_MTEXT_COLUMNS_BEGIN/END XDATA.
            parent.XData = new[]
            {
                new DxfTypedValue(1001, "ACAD"),
                new DxfTypedValue(1000, "ACAD_MTEXT_COLUMNS_BEGIN"),
                new DxfTypedValue(1005, child.Handle),
                new DxfTypedValue(1000, "ACAD_MTEXT_COLUMNS_END"),
            };

            DisplayList2 patched = new DisplayBuilder(db, doc).Patch(db.ModelSpace, true, older, null, 0);
            DisplayList2 rebuilt = new DisplayBuilder(db, doc).Build(db.ModelSpace, true);

            // TryPatchInPlace must NOT have run (child must not be drawn as an independent entity, and SourceSpace must be null).
            Assert.False(patched.PatchedInPlace);
            Assert.Null(patched.SourceSpace);
            Assert.Equal(rebuilt.Count, patched.Count);
        }

        // Row #27 (MEDIUM): ReadPattern must include dz in diagonal, guard NaN offset/dash, and treat empty extents as Empty.
        [Fact]
        public void Row27_ReadPatternVerticalHatchAndNaNOffset_GuardsWithoutHangOrCrash()
        {
            var readPattern = typeof(DisplayBuilder).GetMethod(
                "ReadPattern",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static
            );

            // (1) Vertical hatch (Normal = (0, 1, 0)) spanning dz = 100000 with spacing = 0.001:
            // Must be caught immediately by the dz-inclusive diagonal guard and return Solid without OOM/hang.
            DxfDatabase db = CadTemplate.CreateMetric();
            var vertical = new DxfHatch { Normal = new GeoVector3(0, 1, 0) };
            vertical.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            vertical.PatternSpace = 0.001;
            vertical.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(1, 0), new GeoPoint2(1, 100000), new GeoPoint2(0, 100000) },
                null
            );
            db.ModelSpace.AppendEntity(vertical);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            object result = readPattern.Invoke(null, new object[] { vertical });
            sw.Stop();
            string kind = result.GetType().GetProperty("Kind").GetValue(result).ToString();
            Assert.Equal("Solid", kind);
            Assert.True(sw.ElapsedMilliseconds < 2000, $"Vertical hatch guard took {sw.ElapsedMilliseconds} ms");

            // (2) Vertical hatch along X normal (dx = 0, dy = 1, dz = 100000) also caught by dz-inclusive diagonal guard.
            DxfDatabase db2 = CadTemplate.CreateMetric();
            var vertical2 = new DxfHatch { Normal = new GeoVector3(1, 0, 0) };
            vertical2.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            vertical2.PatternSpace = 0.001;
            vertical2.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(1, 0), new GeoPoint2(1, 100000), new GeoPoint2(0, 100000) },
                null
            );
            db2.ModelSpace.AppendEntity(vertical2);
            object res2 = readPattern.Invoke(null, new object[] { vertical2 });
            string kind2 = res2.GetType().GetProperty("Kind").GetValue(res2).ToString();
            Assert.Equal("Solid", kind2);
        }

        // Row #28 (MEDIUM): AddWide clamps arc half-width to radius (matching AutoCAD 2021) and falls back to straight on TryBulgeArc false.
        [Fact]
        public void Row28_WidePolylineArcHalfWidthExceedingRadius_ClampsToRadiusMatchingAutoCad2021()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            // Semicircle in y >= 0: from (2,0) to (0,0) with bulge=+1 (center (1,0), r=1), width=3.0 (half-width=1.5 > r=1).
            var pl = new DxfPolyline(2);
            pl.AddVertexAt(0, new GeoPoint2(2.0, 0.0), 1.0, 3.0, 3.0);
            pl.AddVertexAt(1, new GeoPoint2(0.0, 0.0), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(pl);

            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            DisplayFill2 fill = list.Items.OfType<DisplayFill2>().Single();

            // AutoCAD 2021 PROBE4 CASE_A_EXT = ((-1.0, 0.0), (3.0, 2.0)); never protrudes below y = 0.
            Assert.True(fill.Bounds.MinY >= -Tol.EqualPoint, $"MinY protruded below 0: {fill.Bounds.MinY}");
            Assert.True(Near(-1.0, fill.Bounds.MinX), $"MinX was {fill.Bounds.MinX}");
            Assert.True(Near(3.0, fill.Bounds.MaxX), $"MaxX was {fill.Bounds.MaxX}");
            Assert.True(Near(2.0, fill.Bounds.MaxY), $"MaxY was {fill.Bounds.MaxY}");
        }

        // Row #29 (MEDIUM): WIPEOUTFRAME = 2 (ACAD_WIPEOUT_VARS group 70 = 2) marks wipeout frame IsNotPlotted = true.
        [Fact]
        public void Row29_WipeoutFrame2_MarksWipeoutBorderIsNotPlotted()
        {
            // Build a minimal DXF with ACAD_WIPEOUT_VARS group 70 = 2 and a WIPEOUT entity.
            DxfDatabase db = CadTemplate.CreateMetric();
            var wipeout = new DxfWipeout();
            wipeout.SetFrom(
                new[]
                {
                    new GeoPoint2(0, 0),
                    new GeoPoint2(10, 0),
                    new GeoPoint2(10, 10),
                    new GeoPoint2(0, 10),
                    new GeoPoint2(0, 0),
                },
                GeoVector3.ZAxis
            );
            db.ModelSpace.AppendEntity(wipeout);
            DxfWipeoutVariables vars = DxfWipeoutVariables.GetWipeoutVariables(db);
            vars.ShowFrames = true;

            // Round-trip through DXF text replacing group 70 = 1 with 70 = 2 in WIPEOUTVARIABLES.
            string dxfText;
            using (var ms = new MemoryStream())
            {
                db.Save(ms);
                dxfText = Encoding.UTF8.GetString(ms.ToArray());
            }

            int idx = dxfText.LastIndexOf("AcDbWipeoutVariables", StringComparison.Ordinal);
            Assert.True(idx >= 0);
            int g70 = dxfText.IndexOf(" 70\n1\n", idx, StringComparison.Ordinal);
            Assert.True(g70 >= 0);
            dxfText = dxfText.Substring(0, g70) + " 70\n2\n" + dxfText.Substring(g70 + 6);

            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(dxfText)))
            {
                CadDocument doc = CadDocument.Open(ms, "row29.dxf");
                DisplayList2 list = new DisplayBuilder(doc.Database, doc).Build(doc.Database.ModelSpace, true);
                DisplayPolyline2 frame = list.Items.OfType<DisplayPolyline2>().Single();
                Assert.True(frame.IsNotPlotted, "Wipeout frame with WIPEOUTFRAME=2 should have IsNotPlotted == true.");
            }
        }

        // Row #30 (MEDIUM): Inverted PDFCLIP outer ring must enclose both the page and clip ring vertices outside [-w, 2w].
        [Fact]
        public void Row30_InvertedPdfClipExtendingBeyondTwicePageSize_StillHidesClippedRegion()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "a21dsp-row30-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                string pdfPath = Path.Combine(tempDir, "inv.pdf");
                // Page 72x72 pt = 1x1 inch.
                byte[] pdf = PdfTestFile.OnePage("10 10 m 60 60 l S", box: "[0 0 72 72]");
                File.WriteAllBytes(pdfPath, pdf);

                CadDocument document = Blank();
                DxfDatabase db = document.Database;
                db.Insunits = DxfUnits.Inches;
                var def = new DxfPdfDefinition(pdfPath, "1");
                DxfPdfDefinition.CreatePdfDictionary(db).SetAt("INV", def);

                var underlay = new DxfPdfUnderlay(def)
                {
                    Position = GeoPoint3.Origin,
                    ScaleFactors = new GeoVector3(1, 1, 1),
                    IsClipped = true,
                    IsClipInverted = true,
                };
                // Inverted clip polygon with a vertex at (3.5, 0.5) > 2*w (= 2.0).
                underlay.SetClipBoundary(
                    new[]
                    {
                        new GeoPoint2(0.2, 0.2),
                        new GeoPoint2(3.5, 0.2),
                        new GeoPoint2(3.5, 0.8),
                        new GeoPoint2(0.2, 0.8),
                    }
                );
                db.ModelSpace.AppendEntity(underlay);

                DisplayList2 list = new DisplayBuilder(db, document).Build(db.ModelSpace, true);
                DisplayClipRegion clip = list.Items.First(i => i.BlockClip != null).BlockClip;

                // Point (3.0, 0.5) is INSIDE the inverted clip polygon -> must be EXCLUDED (Contains == false).
                Assert.False(clip.Contains(3.0, 0.5), "Point inside inverted PDFCLIP beyond 2*w must be clipped out.");
                // Point (0.1, 0.5) is on the page OUTSIDE the inverted clip polygon -> must be VISIBLE (Contains == true).
                Assert.True(clip.Contains(0.1, 0.5), "Point on page outside inverted PDFCLIP must stay visible.");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        // Row #31 & D2 (MEDIUM): Missing PDF underlay label must be IsNotPlotted and handle >4-vertex clip polygons via AddCornerLabel.
        [Fact]
        public void Row31_MissingPdfUnderlayWithPentagonClip_LabelIsNotPlottedAndHorizontal()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            db.Insunits = DxfUnits.Inches;
            var def = new DxfPdfDefinition(@"C:\nonexistent-a21dsp\missing.pdf", "1");
            DxfPdfDefinition.CreatePdfDictionary(db).SetAt("MISS", def);

            var underlay = new DxfPdfUnderlay(def)
            {
                Position = GeoPoint3.Origin,
                ScaleFactors = new GeoVector3(10, 10, 1),
                IsClipped = true,
            };
            // 5-vertex polygon clip
            underlay.SetClipBoundary(
                new[]
                {
                    new GeoPoint2(0, 0),
                    new GeoPoint2(10, 0),
                    new GeoPoint2(12, 5),
                    new GeoPoint2(5, 10),
                    new GeoPoint2(0, 8),
                }
            );
            db.ModelSpace.AppendEntity(underlay);

            DisplayList2 list = new DisplayBuilder(db, document).Build(db.ModelSpace, true);
            DisplayText2 label = list.Items.OfType<DisplayText2>().Single();

            Assert.True(label.IsNotPlotted, "Missing PDF filename label must not be plotted.");
            Assert.True(Near(0.0, label.Rotation), $"Expected horizontal label (0 rad), got {label.Rotation}");
        }

        // Row #32 (MEDIUM): SectionLevels.Enter must not overflow (long)Math.Round(height * 1E6) at |height| > 9.22E12.
        [Fact]
        public void Row32_SectionLevelsAtHugeHeights_DoesNotCollideInCache()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "HUGE" };
            db.BlockTable.Add(block);
            // Tilted XCLIP prism rotated 30 deg about X: prism normal is (0, -sin30, cos30),
            // so at Z = h the section center shifts to y = -h * tan(30 deg).
            double tan30 = Math.Tan(Math.PI / 6.0);
            double z1 = 1e13;
            double z2 = 2e13;
            double y1 = -z1 * tan30;
            double y2 = -z2 * tan30;
            block.AppendEntity(new DxfLine(new GeoPoint3(0, y1, z1), new GeoPoint3(10, y1, z1)));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, y2, z2), new GeoPoint3(10, y2, z2)));

            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);
            insert.ClipTo(
                new[] { new GeoPoint2(-100, -100), new GeoPoint2(100, 100) },
                CadXClips.WorldToClip(
                    new CadUcs(GeoPoint3.Origin, GeoVector3.XAxis, new GeoVector3(0.0, Math.Cos(Math.PI / 6.0), 0.5))
                )
            );

            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            List<DisplayPolyline2> lines = list.Items.OfType<DisplayPolyline2>().Where(p => !p.IsClipFrame).ToList();

            // Both lines lie right at the center of the tilted prism at their respective heights, so BOTH must survive!
            Assert.Equal(2, lines.Count);
            Assert.NotSame(lines[0].BlockClip, lines[1].BlockClip);
        }

        // Row #33 (MEDIUM): TryPlaneOf uses ReadForDisplay().At (AlignmentPoint) for right-aligned DxfDBText in Clipdepth.
        [Fact]
        public void Row33_RightAlignedTextInClipDepthBlock_UsesAlignmentPointPlane()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            // Point style at a missing SHX font so GeometricExtents is empty and TryStrip falls back to TryPlaneOf.
            var style = new DxfTextStyleTableRecord { Name = "MISSING_SHX", FileName = "nonexistent_a21dsp.shx" };
            db.TextStyleTable.Add(style);

            var block = new DxfBlockTableRecord { Name = "TXTBLK" };
            db.BlockTable.Add(block);
            // Position is at (0, 0, 0), AlignmentPoint is at (1000, 1000, 0) in a tilted Clipdepth slab.
            var text = new DxfDBText
            {
                TextString = "HI",
                Height = 5.0,
                TextStyleName = "MISSING_SHX",
                Position = new GeoPoint3(0, 0, 0),
                HorizontalMode = DxfTextHorizontalMode.TextRight,
                AlignmentPoint = new GeoPoint3(1000, 1000, 0),
            };
            block.AppendEntity(text);

            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);
            // Tilted XCLIP prism rotated 30 deg about X with Clipdepth:
            // At (1000, 1000, 0), slab height along normal (0, -0.5, cos30) is -500;
            // at (0, 0, 0), slab height is 0. Put slab in [-510, -490] so ONLY (1000, 1000, 0) is inside!
            insert.ClipTo(
                new[] { new GeoPoint2(-2000, -2000), new GeoPoint2(2000, 2000) },
                CadXClips.WorldToClip(
                    new CadUcs(GeoPoint3.Origin, GeoVector3.XAxis, new GeoVector3(0.0, Math.Cos(Math.PI / 6.0), 0.5))
                )
            );
            insert.SpatialFilter.FrontClip = -490.0;
            insert.SpatialFilter.BackClip = -510.0;

            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            Assert.Contains(list.Items, item => item is DisplayText2);
        }

        // Row #34 (MEDIUM): ShxBox resets Normal and alignment before GeometricExtents; InkOf checks NamesTrueType.
        [Fact]
        public void Row34_ShxBoxWithRightAlignOrFlippedNormalAndInkOfMissingShx_ProduceAccurateBounds()
        {
            using (var folder = new FontFolder())
            {
                folder.Write("test.shx", ShxFiles.Unifont());
                CadDocument document = Blank();
                document.Fonts = new CadFonts(new[] { folder.FullPath }, null, null, f => f == "Arial");
                DxfDatabase db = document.Database;

                // (1) Right-aligned SHX text vs left-aligned SHX text: InkOf must not double-shift or flip on Normal=(0,0,-1).
                var shxStyle = new DxfTextStyleTableRecord { Name = "SHX1", FileName = "test.shx" };
                db.TextStyleTable.Add(shxStyle);
                var leftText = new DxfDBText
                {
                    TextString = "III",
                    Height = 10.0,
                    TextStyleName = "SHX1",
                    Position = GeoPoint3.Origin,
                };
                var rightText = new DxfDBText
                {
                    TextString = "III",
                    Height = 10.0,
                    TextStyleName = "SHX1",
                    Position = GeoPoint3.Origin,
                    HorizontalMode = DxfTextHorizontalMode.TextRight,
                    AlignmentPoint = new GeoPoint3(100, 0, 0),
                };
                var flippedText = new DxfDBText
                {
                    TextString = "III",
                    Height = 10.0,
                    TextStyleName = "SHX1",
                    Normal = new GeoVector3(0, 0, -1),
                    Position = GeoPoint3.Origin,
                };
                db.ModelSpace.AppendEntity(leftText);
                db.ModelSpace.AppendEntity(rightText);
                db.ModelSpace.AppendEntity(flippedText);

                var builder = new DisplayBuilder(db, document);
                Assert.True(builder.InkOf(leftText, out _, out double lLeft, out double lRight));
                Assert.True(builder.InkOf(rightText, out _, out double rLeft, out double rRight));
                Assert.True(
                    Near(lRight - lLeft, rRight - rLeft),
                    $"Width mismatch: {lRight - lLeft} vs {rRight - rLeft}"
                );
                Assert.True(Near(0.0, rRight), $"Right-aligned rRight should be ~0, got {rRight}");

                Assert.True(builder.InkOf(flippedText, out _, out double fLeft, out double fRight));
                Assert.True(
                    Near(lLeft, fLeft) && Near(lRight, fRight),
                    $"Flipped normal SHX text gave left={fLeft}, right={fRight} vs {lLeft}, {lRight}"
                );

                // (2) Style naming a missing SHX font (not TrueType) -> InkOf must return false (matching InkHeightOf).
                var missingShx = new DxfTextStyleTableRecord
                {
                    Name = "MISS_SHX",
                    FileName = "no_such_font_a21dsp.shx",
                };
                db.TextStyleTable.Add(missingShx);
                var missingText = new DxfDBText
                {
                    TextString = "ABC",
                    Height = 10.0,
                    TextStyleName = "MISS_SHX",
                    Position = GeoPoint3.Origin,
                };
                db.ModelSpace.AppendEntity(missingText);
                Assert.False(builder.InkOf(missingText, out _, out _, out _));
            }
        }

        // Row #35 (MEDIUM): Viewport color override on XREF-dependent layer must survive when VISRETAIN = 0.
        [Fact]
        public void Row35_Visretain0ViewportColorOverrideOnXrefLayer_KeepsViewportColor()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "a21dsp-row35-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                // Child XREF drawing with layer WALLS in blue (ACI 5).
                string childPath = Path.Combine(tempDir, "grid.dxf");
                DxfDatabase childDb = CadTemplate.CreateMetric();
                childDb.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS", ColorIndex = 5 });
                childDb.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "WALLS" }
                );
                childDb.Save(childPath);

                // Host drawing with VISRETAIN = 0, attaching grid.dxf, and paper-space viewport overriding grid|WALLS to red (ACI 1).
                DxfDatabase hostDb = CadTemplate.CreateMetric();
                hostDb.ModelSpace.AppendEntity(
                    new DxfBlockReference(GeoPoint3.Origin, hostDb.AttachXref(".\\grid.dxf", "grid"))
                );
                string text = hostDb.ToText();
                int table = text.IndexOf("  0\nTABLE\n  2\nLAYER\n", StringComparison.Ordinal);
                int end = text.IndexOf("  0\nENDTAB\n", table, StringComparison.Ordinal);
                const string depRecord =
                    "  0\nLAYER\n  5\nFFF1\n330\n2\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n  2\ngrid|WALLS\n 70\n48\n 62\n5\n  6\nContinuous\n370\n-3\n";
                string hostPath = Path.Combine(tempDir, "host.dxf");
                File.WriteAllText(hostPath, text.Insert(end, depRecord));
                CadDocument hostDoc = CadDocument.Open(hostPath);
                hostDoc.Database.Visretain = false;
                DxfLayerTableRecord depLayer = hostDoc.Database.LayerTable["grid|WALLS"];
                Assert.True(depLayer.IsDependent);
                depLayer.XData = new[]
                {
                    new DxfTypedValue(1001, "AcXRefLayerPropertyOverride"),
                    new DxfTypedValue(1071, "0"),
                };

                // Create paper-space viewport (append overall #1 first if missing so vp gets Number 2) with color override = Red (ACI 1).
                DxfBlockTableRecord paper = hostDoc.Database.PaperSpace;

                if (!paper.OfType<DxfViewport>().Any())
                {
                    paper.AppendEntity(new DxfViewport { Width = 297, Height = 210 });
                }

                var vp = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(100, 100, 0),
                    Width = 100,
                    Height = 100,
                    ViewCenter = new GeoPoint2(50, 0),
                    ViewHeight = 100,
                    On = true,
                };
                paper.AppendEntity(vp);
                DxfLayerViewportProperties vpProps = depLayer.GetViewportOverrides(vp);
                vpProps.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1); // Red = 0xFF0000

                var paperBuilder = new DisplayBuilder(hostDoc.Database, hostDoc);
                paperBuilder.Build(hostDoc.Database.ModelSpace, true);
                DisplayList2 paperList = paperBuilder.Build(paper, false);
                DisplayViewport2 drawnVp = paperList.Items.OfType<DisplayViewport2>().First(v => v.Model.Count > 0);
                DisplayPolyline2 xrefLine = drawnVp.Model.Items.OfType<DisplayPolyline2>().Single();

                Assert.Equal(0xFF0000, xrefLine.Style.Rgb);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        // Row #36 (MEDIUM): Wide DxfPolyline and DxfDBPoint (PDMODE != 0) must use _projection in 3D viewports.
        [Fact]
        public void Row36_Front3DViewportWithWidePolylineAndPdmodePoint_PreservesZHeightAndSize()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.Pdmode = 3; // X mark
            db.Pdsize = 4.0;

            var pl = new DxfPolyline(2) { Elevation = 50.0 };
            pl.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 2.0, 2.0);
            pl.AddVertexAt(1, new GeoPoint2(20, 0), 0.0, 2.0, 2.0);
            db.ModelSpace.AppendEntity(pl);

            var pt = new DxfDBPoint(new GeoPoint3(10, 0, 50));
            db.ModelSpace.AppendEntity(pt);

            DxfBlockTableRecord paper = db.PaperSpace;

            if (!paper.OfType<DxfViewport>().Any())
            {
                paper.AppendEntity(new DxfViewport { Width = 297, Height = 210 });
            }

            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 100,
                Height = 100,
                ViewDirection = new GeoVector3(0, -1, 0), // Front view: world Z maps to view Y!
                ViewTarget = GeoPoint3.Origin,
                ViewCenter = new GeoPoint2(10, 50),
                ViewHeight = 100,
                On = true,
            };
            paper.AppendEntity(vp);

            var paperBuilder = new DisplayBuilder(db);
            paperBuilder.Build(db.ModelSpace, true);
            DisplayList2 paperList = paperBuilder.Build(paper, false);
            DisplayViewport2 drawnVp = paperList.Items.OfType<DisplayViewport2>().First(v => v.Model.Count > 0);

            // Both the wide polyline and the point are at Z = 50 -> in Front view they must appear at Y = 50 (not Y = 0).
            DisplayItem2 polyItem = drawnVp.Model.Items.First(i => i.Handle == pl.Handle);
            Assert.True(Near(50.0, polyItem.Bounds.MinY), $"Wide polyline projected Y was {polyItem.Bounds.MinY}");

            List<DisplayItem2> ptItems = drawnVp.Model.Items.Where(i => i.Handle == pt.Handle).ToList();
            Assert.NotEmpty(ptItems);
            DisplayBox ptBox = ptItems.Aggregate(DisplayBox.Empty, (acc, it) => acc.Union(it.Bounds));
            Assert.True(
                Near(50.0, (ptBox.MinY + ptBox.MaxY) / 2.0),
                $"Point projected center Y was {(ptBox.MinY + ptBox.MaxY) / 2.0}"
            );
            Assert.True(ptBox.Height >= 3.5, $"Point symbol collapsed in Front view: height={ptBox.Height}");
        }

        // Row #37 (MEDIUM): ComputeMTextLocalBox accounts for style ObliquingAngle and large BackgroundScaleFactor.
        [Fact]
        public void Row37_ClipCulledMTextWithHighObliqueOrLargeBackgroundMask_IsNotCulled()
        {
            using (var folder = new FontFolder())
            {
                folder.Write("test.shx", ShxFiles.Unifont());
                CadDocument doc = Blank();
                doc.Fonts = new CadFonts(new[] { folder.FullPath }, null, null, f => f == "Arial");
                DxfDatabase db = doc.Database;
                var slantedStyle = new DxfTextStyleTableRecord
                {
                    Name = "SLANT85",
                    FileName = "test.shx",
                    ObliquingAngle = 1.48,
                };
                db.TextStyleTable.Add(slantedStyle);

                var block = new DxfBlockTableRecord { Name = "MTBLK" };
                db.BlockTable.Add(block);
                var slantedMText = new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 10.0,
                    Width = 0.0,
                    Contents = "I",
                    TextStyleName = "SLANT85",
                };
                block.AppendEntity(slantedMText);

                var insert = new DxfBlockReference(GeoPoint3.Origin, block);
                db.ModelSpace.AppendEntity(insert);
                // With ObliquingAngle = 1.48 rad (~85 deg), SHX stroke of "I" reaches x = 10 * tan(1.48) ~ 114.3,
                // well beyond unslanted reach (~90). Place XCLIP at x in [100, 120].
                insert.ClipTo(new[] { new GeoPoint2(100, -20), new GeoPoint2(120, 20) }, GeoTransform3.Identity);

                DisplayList2 list = new DisplayBuilder(db, doc).Build(db.ModelSpace, true);
                Assert.Contains(list.Items, item => !item.IsClipFrame);
            }
        }
    }
}
