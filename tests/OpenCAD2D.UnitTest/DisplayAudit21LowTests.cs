using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Red-first verification tests for audit21 LOW (size S) findings in <c>src/OpenCAD2D.Core/Display/</c>.
    /// </summary>
    public class DisplayAudit21LowTests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        // Row #59 (LOW): DisplayClip2 rejects null elements in others and handles nested Others recursively.
        [Fact]
        public void Row59_DisplayClip2WithNullOtherOrNestedOthers_ValidatesAndRecurses()
        {
            Assert.Throws<ArgumentException>(() =>
                new DisplayClip2(
                    new double[] { 0, 0, 10, 0, 10, 10, 0, 10 },
                    new double[4],
                    new DisplayClip2[] { null }
                )
            );

            // Nested hole inside a face inside Others: (5,5) is inside outer [0..20], inside hole [2..8],
            // and inside nested island [4..6] -> odd number of rings (3) => Contains(5, 5) == true.
            var island = new DisplayClip2(new double[] { 4, 4, 6, 4, 6, 6, 4, 6 }, new double[4]);
            var holeWithIsland = new DisplayClip2(
                new double[] { 2, 2, 8, 2, 8, 8, 2, 8 },
                new double[4],
                new[] { island }
            );
            var outer = new DisplayClip2(
                new double[] { 0, 0, 20, 0, 20, 20, 0, 20 },
                new double[4],
                new[] { holeWithIsland }
            );
            Assert.True(outer.Contains(5, 5));
            Assert.False(outer.Contains(3, 3));
            Assert.True(
                Math.Abs(outer.DistanceToEdge(5, 5) - 1.0) <= Tol.EqualPoint,
                $"Expected distance 1.0 to nested island edge, got {outer.DistanceToEdge(5, 5)}"
            );
            Assert.Equal(3, outer.FlattenAll(0.01).Count);
        }

        // Row #60 (LOW): CadToleranceFrame skips zero-width degenerate outline for blank rows.
        [Fact]
        public void Row60_CadToleranceFrameWithBlankMiddleRow_DoesNotEmitZeroWidthOutline()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var builder = new DisplayBuilder(db);
            var style = new DxfDimStyleTableRecord
            {
                Name = "S",
                Dimtxt = 2.5,
                Dimscale = 1.0,
            };

            CadToleranceFrame frame = CadToleranceFrame.Of(
                "0.1\n\n0.2",
                GeoPoint3.Origin,
                GeoVector3.XAxis,
                GeoVector3.ZAxis,
                style,
                null,
                t => builder.LayoutOf(t)
            );

            // 3 rows for height, but only 2 non-empty row outlines (no 0-width degenerate 2-vertex polyline for blank row).
            Assert.Equal(3, frame.RowWidths.Count);
            Assert.Equal(2, frame.OutlineCount);
        }

        // Row #62 (LOW): DisplayText2 guards widthFactor = NaN; DisplaySegments2 Bounds ignores incomplete trailing coords.
        [Fact]
        public void Row62_DisplayText2NaNWidthFactorAndDisplaySegments2TrailingCoords_ProduceValidBounds()
        {
            var text = new DisplayText2("A", 0, 0, 10, 0, double.NaN, 0, 0, null, "1", "0", null, 0);
            Assert.False(text.Bounds.IsEmpty);
            Assert.False(double.IsNaN(text.Bounds.MaxX));

            var segs = new DisplaySegments2(new double[] { 0, 0, 10, 0, 1000, 1000 }, null, "2", "0");
            Assert.Equal(1, segs.Count);
            Assert.True(
                segs.Bounds.MaxX <= 10.0 + Tol.EqualPoint,
                $"Bounds.MaxX included orphan point: {segs.Bounds.MaxX}"
            );
            Assert.True(segs.Bounds.MaxY <= Tol.EqualPoint, $"Bounds.MaxY included orphan point: {segs.Bounds.MaxY}");
        }

        // Row #63 (LOW): SectionLevels.Parts uses parameter-span-relative tolerance instead of absolute 1E-9.
        [Fact]
        public void Row63_SplineWithTinyParamDomainCrossingTiltedXClipPrism_IsStillSplit()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "TINY" };
            db.BlockTable.Add(block);
            // Degree-1 spline physically spanning (-10, 0, 0) to (10, 0, 10) (not flat -> prism cut),
            // but with knot domain [0, 5E-10] <= 1E-9 so absolute 1E-9 param tolerance drops every cut!
            var spline = new DxfSpline(
                1,
                false,
                false,
                false,
                new[] { new GeoPoint3(-10, 0, 0), new GeoPoint3(10, 0, 10) },
                new[] { 0.0, 0.0, 5e-10, 5e-10 },
                new[] { 1.0, 1.0 },
                1e-9,
                1e-9
            );
            block.AppendEntity(spline);

            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);
            insert.ClipTo(
                new[] { new GeoPoint2(0, -100), new GeoPoint2(100, 100) },
                CadXClips.WorldToClip(
                    new CadUcs(GeoPoint3.Origin, GeoVector3.XAxis, new GeoVector3(0.0, Math.Cos(Math.PI / 6.0), 0.5))
                )
            );

            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            DisplayPolyline2 line = list.Items.OfType<DisplayPolyline2>().Single(p => !p.IsClipFrame);
            // Must be clipped at x = 0 (leaving [0, 10]), not kept whole [-10, 10] or dropped.
            Assert.True(
                line.Bounds.MinX >= -0.01,
                $"Spline with tiny knot domain was not split: MinX = {line.Bounds.MinX}"
            );
            Assert.True(line.Bounds.MaxX >= 9.9, $"Expected MaxX ~10, got {line.Bounds.MaxX}");
        }

        // Row #64 (LOW): Guard NaN/Infinity in AddPdfItem (huge scale overflowing placement.Unit to +Infinity).
        [Fact]
        public void Row64_PdfUnderlayWithHugeScaleAndDashedStroke_DoesNotProduceInfinityDashes()
        {
            string tempDir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "a21dsp-row64-" + Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(tempDir);

            try
            {
                string pdfPath = System.IO.Path.Combine(tempDir, "dash.pdf");
                byte[] pdf = PdfTestFile.OnePage("[3 2] 1 d 0 0 m 10 10 l S", box: "[0 0 72 72]");
                System.IO.File.WriteAllBytes(pdfPath, pdf);

                CadDocument doc = Blank();
                DxfDatabase db = doc.Database;
                var def = new DxfPdfDefinition(pdfPath, "1");
                DxfPdfDefinition.CreatePdfDictionary(db).SetAt("D", def);
                var underlay = new DxfPdfUnderlay(def)
                {
                    Position = GeoPoint3.Origin,
                    ScaleFactors = new GeoVector3(1e308, 1e308, 1.0),
                };
                db.ModelSpace.AppendEntity(underlay);

                DisplayList2 list = new DisplayBuilder(db, doc).Build(db.ModelSpace, true);

                foreach (DisplayItem2 item in list.Items)
                {
                    if (item.Style?.Dashes != null)
                    {
                        Assert.All(item.Style.Dashes, d => Assert.False(double.IsNaN(d) || double.IsInfinity(d)));
                    }
                }
            }
            finally
            {
                if (System.IO.Directory.Exists(tempDir))
                {
                    System.IO.Directory.Delete(tempDir, true);
                }
            }
        }

        // Row #65 (LOW): DrawBlock, DrawInsert (MINSERT in BuildLoose without silent cap) and DrawAttributes propagate cancellation.
        [Fact]
        public void Row65_DrawAttributesDoesNotSwallowCancellation_AndDrawBlockChecksCancellation()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "BLK" };
            db.BlockTable.Add(block);

            // (1) Put 600 entities in the block so DrawBlock hits the periodic cancellation check.
            for (int i = 0; i < 600; i++)
            {
                block.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
            }

            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);

            // Cancel token while building -> BuildLoose must throw OperationCanceledException when DrawBlock runs.
            var cts = new CancellationTokenSource();
            cts.Cancel();
            var builder = new DisplayBuilder(db) { Cancellation = cts.Token };
            Assert.Throws<OperationCanceledException>(() => builder.BuildLoose(new DxfEntity[] { insert }));

            // (2) MINSERT draws every cell (no silent cap) and cancels cleanly in BuildLoose on huge counts.
            var unit = new DxfBlockTableRecord { Name = "UNIT" };
            db.BlockTable.Add(unit);
            unit.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1, 0, 0)));
            var minsert = new DxfMInsertBlock(GeoPoint3.Origin, unit, 10, 10, 5, 5);
            db.ModelSpace.AppendEntity(minsert);
            Assert.Equal(100, new DisplayBuilder(db).BuildLoose(new DxfEntity[] { minsert }).Count);

            var huge = new DxfMInsertBlock(GeoPoint3.Origin, unit, short.MaxValue, short.MaxValue, 1, 1);
            Assert.Throws<OperationCanceledException>(() => builder.BuildLoose(new DxfEntity[] { huge }));

            // (3) DrawAttributes propagates OperationCanceledException rather than swallowing it.
            var attrRef = new DxfBlockReference(GeoPoint3.Origin, unit);
            var attr = new DxfAttributeReference
            {
                Tag = "T",
                TextString = "V",
                Height = 2.5,
                Position = GeoPoint3.Origin,
            };
            attrRef.AttributeCollection.AppendAttribute(attr);
            db.ModelSpace.AppendEntity(attrRef);

            System.Reflection.MethodInfo drawAttributes = typeof(DisplayBuilder).GetMethod(
                "DrawAttributes",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
            );
            Type frameType = typeof(DisplayBuilder).GetNestedType("Frame", System.Reflection.BindingFlags.NonPublic);
            object rootFrame = Activator.CreateInstance(frameType, Affine2.Identity, 0.25);
            var tie = Assert.Throws<System.Reflection.TargetInvocationException>(() =>
                drawAttributes.Invoke(
                    builder,
                    new object[]
                    {
                        attrRef,
                        rootFrame,
                        new DisplayList2(),
                        "1",
                        "0",
                        new DisplayStyle(0xFFFFFF, 0.25, null),
                        1.0,
                    }
                )
            );
            Assert.IsType<OperationCanceledException>(tie.InnerException);
        }

        // Row #66 (LOW): _sawAnnotative resets at start of Patch; BuildLoose updates _pointViewHeight for PDSIZE <= 0;
        // _referenced refreshes on reloaded XREF database; _runReads deduplicates handles case-insensitively.
        [Fact]
        public void Row66_PatchResetsAnnotativeSeen_AndBuildLooseUsesDocumentPointViewHeight()
        {
            // (1) Reusing one DisplayBuilder to Patch after erasing the only annotative entity must reset AnnotativeSeen to false.
            CadDocument doc = Blank();
            DxfDatabase db = doc.Database;
            DxfObjectContextCollection scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            var s1 = new DxfAnnotationScale
            {
                Name = "1:1",
                PaperUnits = 1,
                DrawingUnits = 1,
            };
            scales.AddContext(s1);
            db.Cannoscale = "1:1";

            var annText = new DxfDBText
            {
                TextString = "A",
                Height = 5,
                Position = GeoPoint3.Origin,
            };
            db.ModelSpace.AppendEntity(annText);
            annText.Annotative = DxfAnnotativeStates.True;
            annText.AddContext(s1);

            var builder = new DisplayBuilder(db, doc);
            DisplayList2 first = builder.Build(db.ModelSpace, true);
            Assert.True(first.AnnotativeSeen);

            annText.Erase();
            DisplayList2 second = builder.Build(db.ModelSpace, true);
            Assert.False(second.AnnotativeSeen);

            // (2) Fresh builder calling BuildLoose with PDMODE=3, PDSIZE=-5 must use PointViewHeight (200 -> size=10), not 1.0 (size=0.05).
            CadDocument doc2 = Blank();
            doc2.Database.Pdmode = 3;
            doc2.Database.Pdsize = -5.0;
            doc2.PointViewHeight = 200.0;
            var pt = new DxfDBPoint(GeoPoint3.Origin);
            doc2.Database.ModelSpace.AppendEntity(pt);

            var looseBuilder = new DisplayBuilder(doc2.Database, doc2);
            IReadOnlyList<DisplayItem2> looseItems = looseBuilder.BuildLoose(new DxfEntity[] { pt });
            DisplayBox box = looseItems.Aggregate(DisplayBox.Empty, (acc, it) => acc.Union(it.Bounds));
            Assert.True(box.Height > 5.0, $"Expected point symbol height ~10.0, got {box.Height}");

            // (3) Reusing one DisplayBuilder after an XREF is reloaded (same block name + path, new Database) must draw the new database.
            string tempDir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "a21dsp-row66-" + Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(tempDir);

            try
            {
                string xrefPath = System.IO.Path.Combine(tempDir, "part.dxf");
                DxfDatabase partV1 = CadTemplate.CreateMetric();
                partV1.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)));
                partV1.Save(xrefPath);

                CadDocument host = CadDocument.From(
                    CadTemplate.CreateMetric(),
                    System.IO.Path.Combine(tempDir, "host.dxf")
                );
                CadCommandSession session = Session(host);
                Run(session, "-XREF", "A", xrefPath, P(0, 0), Enter, Enter, Enter);

                var xrefBuilder = new DisplayBuilder(host.Database, host);
                DisplayList2 beforeReload = xrefBuilder.Build(host.Database.ModelSpace, true);
                Assert.True(
                    Math.Abs(beforeReload.Bounds.MaxX - 10.0) <= 0.1,
                    $"Expected initial XREF MaxX ~10, got {beforeReload.Bounds.MaxX}"
                );

                DxfDatabase partV2 = CadTemplate.CreateMetric();
                partV2.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(99, 0, 0)));
                partV2.Save(xrefPath);

                Run(session, "-XREF", "R", "part");
                DisplayList2 afterReload = xrefBuilder.Build(host.Database.ModelSpace, true);
                Assert.True(
                    Math.Abs(afterReload.Bounds.MaxX - 99.0) <= 0.1,
                    $"Expected reloaded XREF MaxX ~99, got {afterReload.Bounds.MaxX}"
                );
            }
            finally
            {
                if (System.IO.Directory.Exists(tempDir))
                {
                    System.IO.Directory.Delete(tempDir, true);
                }
            }

            // (4) _runReads deduplicates handles case-insensitively and promotes existing entries to own reads.
            var caseBuilder = new DisplayBuilder(db, doc);
            System.Reflection.FieldInfo buildingField = typeof(DisplayBuilder).GetField(
                "_building",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
            );
            System.Reflection.FieldInfo runReadsField = typeof(DisplayBuilder).GetField(
                "_runReads",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
            );
            System.Reflection.FieldInfo runOwnReadsField = typeof(DisplayBuilder).GetField(
                "_runOwnReads",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
            );
            System.Reflection.MethodInfo readMethod = typeof(DisplayBuilder).GetMethod(
                "Read",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
            );
            buildingField.SetValue(caseBuilder, new DisplayList2());
            readMethod.Invoke(caseBuilder, new object[] { "ab", false });
            readMethod.Invoke(caseBuilder, new object[] { "AB", true });
            var reads = (List<string>)runReadsField.GetValue(caseBuilder);
            int ownReads = (int)runOwnReadsField.GetValue(caseBuilder);
            Assert.Single(reads);
            Assert.Equal(1, ownReads);
        }
    }
}
