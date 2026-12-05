using System;
using System.Collections.Generic;
using System.IO;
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
    /// Red-first verification tests for audit2 findings in DisplayBuilder, DisplayBuilder.ClipCull,
    /// DisplayBuilder.MText, DisplayBuilder.Ole, DisplayList2, and CadToleranceFrame.
    /// </summary>
    public class DisplayBuilderAudit2Tests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        private static void EnsureDashedLinetype(DxfDatabase db, string name = "DASHED")
        {
            if (db.LinetypeTable.Has(name))
            {
                return;
            }

            var dashed = new DxfLinetypeTableRecord { Name = name, NumDashes = 2 };
            dashed.SetDashLengthAt(0, 12.7);
            dashed.SetDashLengthAt(1, -6.35);
            db.LinetypeTable.Add(dashed);
        }

        // Row 1: Frame.BlockLinetype never set in DrawBlock, DrawXref, BuildTable, DrawAttributes.
        [Fact]
        public void Row01_ByBlockLinetypeInBlockAndAttributes_InheritsInsertLinetype()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            EnsureDashedLinetype(db);

            var dashedLayer = new DxfLayerTableRecord { Name = "DashedLayer", LinetypeName = "DASHED" };
            db.LayerTable.Add(dashedLayer);

            var block = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(block);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Linetype = "ByBlock" };
            block.AppendEntity(line);

            var explicitInsert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Linetype = "DASHED" };
            db.ModelSpace.AppendEntity(explicitInsert);
            var attr = new DxfAttributeReference
            {
                Position = new GeoPoint3(10, 10, 0),
                Height = 5.0,
                Tag = "T",
                TextString = "A",
                Linetype = "ByBlock",
            };
            explicitInsert.AttributeCollection.AppendAttribute(attr);

            var byLayerInsert = new DxfBlockReference(new GeoPoint3(0, 50, 0), block)
            {
                Layer = "DashedLayer",
                Linetype = "ByLayer",
            };
            db.ModelSpace.AppendEntity(byLayerInsert);

            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);

            DisplayPolyline2 explicitLine = Assert.IsType<DisplayPolyline2>(
                Assert.Single(list.Items, i => i.Handle == explicitInsert.Handle && i is DisplayPolyline2)
            );
            Assert.NotNull(explicitLine.Style.Dashes);
            Assert.Equal(2, explicitLine.Style.Dashes.Length);

            DisplayText2 attrItem = Assert.IsType<DisplayText2>(
                Assert.Single(list.Items, i => i.Handle == explicitInsert.Handle && i is DisplayText2)
            );
            Assert.NotNull(attrItem.Style.Dashes);

            DisplayPolyline2 byLayerLine = Assert.IsType<DisplayPolyline2>(
                Assert.Single(list.Items, i => i.Handle == byLayerInsert.Handle && i is DisplayPolyline2)
            );
            Assert.NotNull(byLayerLine.Style.Dashes);
            Assert.Equal(2, byLayerLine.Style.Dashes.Length);
        }

        // Row 2: MINSERT grid angle used own.Rotation instead of array.Rotation (flips 180 deg on negative X scale).
        [Fact]
        public void Row02_MInsertWithNegativeXScale_PlacesCellsAlongArrayRotation()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "CELL" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));

            var array = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), block, 3, 2, 10.0, 10.0)
            {
                ScaleFactors = new GeoVector3(-1.0, 1.0, 1.0),
                Rotation = 0.0,
            };
            db.ModelSpace.AppendEntity(array);

            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            List<DisplayPolyline2> lines = list.Items.OfType<DisplayPolyline2>().ToList();
            Assert.Equal(6, lines.Count);

            // AutoCAD 2021 probe1: EXTMIN=(-1, 0), EXTMAX=(20, 10) (cells along +X/+Y, not -X/-Y).
            Assert.Equal(-1.0, list.Bounds.MinX, 6);
            Assert.Equal(20.0, list.Bounds.MaxX, 6);
            Assert.Equal(0.0, list.Bounds.MinY, 6);
            Assert.Equal(10.0, list.Bounds.MaxY, 6);

            // Also verify ClipCull when nested in a clipped block covering the +X/+Y cells.
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(outer);
            outer.AppendEntity((DxfMInsertBlock)array.Clone());
            var outerIns = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
            db.ModelSpace.AppendEntity(outerIns);
            outerIns.ClipTo(new[] { new GeoPoint2(15, 5), new GeoPoint2(25, 15) }, GeoTransform3.Identity);

            DisplayList2 clipped = new DisplayBuilder(db).Build(db.ModelSpace, true);
            List<DisplayPolyline2> kept = clipped
                .Items.OfType<DisplayPolyline2>()
                .Where(i => i.Handle == outerIns.Handle && !i.IsClipFrame)
                .ToList();
            Assert.NotEmpty(kept);
        }

        // Row 3: AttributeAt for annotative INSERT scaled Position but forgot AlignmentPoint.
        [Fact]
        public void Row03_AnnotativeInsertMiddleCenterAttribute_ScalesAlignmentPoint()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "B3" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            block.Annotative = DxfAnnotativeStates.True;

            db.Cannoscale = "1:50";
            var insert = new DxfBlockReference(new GeoPoint3(300, 1000, 0), block);
            db.ModelSpace.AppendEntity(insert);
            DxfObjectContextCollection scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            insert.AddContext((DxfAnnotationScale)scales.GetContext("1:50"));
            insert.AddContext((DxfAnnotationScale)scales.GetContext("1:100"));

            var attr = new DxfAttributeReference
            {
                Tag = "TAG1",
                TextString = "VAL1",
                Height = 1.0,
                Position = new GeoPoint3(298.167, 1002.5, 0),
                HorizontalMode = DxfTextHorizontalMode.TextCenter,
                VerticalMode = DxfTextVerticalMode.TextVerticalMid,
                AlignmentPoint = new GeoPoint3(300, 1003, 0),
            };
            insert.AttributeCollection.AppendAttribute(attr);

            db.Cannoscale = "1:100";
            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            DisplayText2 drawn = Assert.Single(list.Items.OfType<DisplayText2>());

            // AutoCAD 2021 probe3: factor 2 (1:50 -> 1:100) scales height to 2 and group 11 from (300, 1003) to (300, 1006).
            Assert.Equal(2.0, drawn.Height, 6);
            Assert.Equal(300.0, drawn.X, 6);
            Assert.Equal(1006.0, drawn.Y, 6);
        }

        // Row 26: DrawEntity omitted `shown` when drawing exploded parts of Tolerance/Leader/MLeader/Region/Mline.
        [Fact]
        public void Row26_BeditShownVisibilityState_DrawsInvisibleToleranceAndLeader()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "VISBLK" };
            db.BlockTable.Add(block);

            var tol = new DxfTolerance
            {
                Text = "{\\Fgdt;j}%%v0.1",
                Location = new GeoPoint3(0, 0, 0),
                Visible = false,
            };
            block.AppendEntity(tol);

            var leader = new DxfLeader { Visible = false };
            leader.AppendVertex(new GeoPoint3(10, 0, 0));
            leader.AppendVertex(new GeoPoint3(30, 10, 0));
            block.AppendEntity(leader);

            block.AddVisibilityParameter(
                "Vis",
                string.Empty,
                new GeoPoint3(0, 0, 0),
                new[]
                {
                    new DxfBlockVisibilityState("Hidden", Array.Empty<DxfEntity>()),
                    new DxfBlockVisibilityState("Shown", new DxfEntity[] { tol, leader }),
                }
            );
            tol.Visible = false;
            leader.Visible = false;

            CadDocument document = CadDocument.From(db, "vis.dxf");
            Assert.True(document.OpenBlockEditor("VISBLK").Succeeded);
            Assert.True(document.SetBlockEditorVisibilityState("Shown").Succeeded);

            DisplayList2 list = document.GetDisplay(document.CurrentSpace);
            Assert.Contains(list.Items, i => i.Handle == tol.Handle);
            Assert.Contains(list.Items, i => i.Handle == leader.Handle);
        }

        // Row 27: WidthOf/InkOf/InkHeightOf didn't strip %%u/%%o/%%k; Text() ignored marks for TrueType fonts.
        [Fact]
        public void Row27_TrueTypeTextWithUnderlineCode_MeasuresWithoutCodesAndDrawsUnderline()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var style = new DxfTextStyleTableRecord { Name = "T_ARIAL", FileName = "arial.ttf" };
            db.TextStyleTable.Add(style);

            var plain = new DxfDBText
            {
                TextStyleName = "T_ARIAL",
                Position = new GeoPoint3(0, 0, 0),
                Height = 10.0,
                TextString = "HELLO",
            };
            var underlined = new DxfDBText
            {
                TextStyleName = "T_ARIAL",
                Position = new GeoPoint3(0, 0, 0),
                Height = 10.0,
                TextString = "%%uHELLO%%u",
            };
            db.ModelSpace.AppendEntity(plain);
            db.ModelSpace.AppendEntity(underlined);

            CadDocument document = CadDocument.From(db, "row27.dxf");
            var builder = new DisplayBuilder(db, document);

            // AutoCAD 2021 probe1: textbox and MIRROR(MIRRTEXT=0) for "%%uHELLO%%u" match "HELLO" identically.
            Assert.Equal(builder.WidthOf(plain), builder.WidthOf(underlined), 6);

            bool plainInk = builder.InkOf(plain, out double pStart, out double pLeft, out double pRight);
            bool underInk = builder.InkOf(underlined, out double uStart, out double uLeft, out double uRight);
            Assert.Equal(plainInk, underInk);
            if (plainInk)
            {
                Assert.Equal(pStart, uStart, 6);
                Assert.Equal(pLeft, uLeft, 6);
                Assert.Equal(pRight, uRight, 6);
            }

            DisplayList2 list = builder.Build(db.ModelSpace, true);
            DisplayText2 drawnUnder = list.Items.OfType<DisplayText2>().Single(t => t.Handle == underlined.Handle);
            Assert.Equal("HELLO", drawnUnder.Text);
            Assert.NotNull(drawnUnder.Parts);
            Assert.Contains(drawnUnder.Parts, p => p is DisplayPolyline2);
        }

        // Row 28: MINSERT loop had no cancellation check and no cap on rows * columns.
        [Fact]
        public void Row28_MInsertWithHugeGrid_RespectsCancellationAndCapsTotalCells()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var style = new DxfTextStyleTableRecord { Name = "MISS28", FileName = "nosuch_row28.shx" };
            db.TextStyleTable.Add(style);
            var block = new DxfBlockTableRecord { Name = "TINY" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 1.0,
                    TextStyleName = "MISS28",
                    TextString = "A",
                }
            );

            var huge = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), block, 100, 100, 2.0, 2.0);
            db.ModelSpace.AppendEntity(huge);

            CadDocument document = CadDocument.From(db, "row28.dxf");
            document.Fonts = new CadFonts(new[] { Path.GetTempPath() }, null, null);
            bool missingReported = false;
            document.FontMissing += (_, __) => missingReported = true;

            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                var builder = new DisplayBuilder(db, document) { Cancellation = cts.Token };
                Assert.Throws<OperationCanceledException>(() => builder.Build(db.ModelSpace, true));
            }

            // Cancellation must fire inside the MINSERT loop before drawing cell 0 (not at the end of Patch).
            Assert.False(missingReported);

            // Also verify total cells are capped rather than unbounded (501 x 501 = 251,001 > cap).
            DxfDatabase db2 = CadTemplate.CreateMetric();
            var lineBlock = new DxfBlockTableRecord { Name = "LINECELL" };
            db2.BlockTable.Add(lineBlock);
            lineBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            db2.ModelSpace.AppendEntity(new DxfMInsertBlock(new GeoPoint3(0, 0, 0), lineBlock, 501, 501, 2.0, 2.0));
            DisplayList2 capped = new DisplayBuilder(db2).Build(db2.ModelSpace, true);
            Assert.True(capped.Count <= 250000, $"Expected MINSERT cells to be capped, got {capped.Count}");
        }

        // Row 29: DrawViewport skipped !viewport.On (hiding border) and didn't guard negative Width or NaN.
        [Fact]
        public void Row29_OffViewportDrawsBorderWithEmptyModel_AndInvalidSizesAreSkipped()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            CadDocument document = CadDocument.From(db, "vp.dxf");
            CadSpace layout = document.Spaces[1];

            var offVp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(60, 35, 0),
                Width = 100.0,
                Height = 50.0,
                ViewCenter = new GeoPoint2(50, 50),
                ViewHeight = 100.0,
                On = false,
            };
            layout.Block.AppendEntity(offVp);

            var zeroWidth = new DxfViewport
            {
                CenterPoint = new GeoPoint3(200, 35, 0),
                Width = 0.0,
                Height = 50.0,
                ViewCenter = new GeoPoint2(50, 50),
                ViewHeight = 100.0,
                On = true,
            };
            layout.Block.AppendEntity(zeroWidth);

            DisplayList2 list = document.GetDisplay(layout);

            // AutoCAD 2021 probe2: MVIEW OFF keeps border selectable (SS_OFF_PT=1), hides model inside.
            DisplayViewport2 offDrawn = Assert.Single(list.Items.OfType<DisplayViewport2>(), v =>
                v.Handle == offVp.Handle
            );
            Assert.Empty(offDrawn.Model.Items);
            Assert.Equal(0.0, offDrawn.DistanceTo(10.0, 35.0), 6);

            Assert.DoesNotContain(list.Items, i => i.Handle == zeroWidth.Handle);
        }

        // Row 30: DrawXref discarded section and skipped SectionLevels for tilted XCLIP.
        [Fact]
        public void Row30_XrefWithTiltedXClip_ClipsEachHeightAtItsSection()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gk", "row30-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                DxfDatabase xrefDb = CadTemplate.CreateMetric();
                xrefDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 110, 0), new GeoPoint3(300, 110, 0)));
                xrefDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 90, 50), new GeoPoint3(300, 90, 50)));
                xrefDb.Save(Path.Combine(folder, "child.dxf"));

                double cos30 = Math.Cos(Math.PI / 6.0);
                GeoTransform3 tilted = CadXClips.WorldToClip(
                    new CadUcs(new GeoPoint3(100, 50, 20), GeoVector3.XAxis, new GeoVector3(0.0, cos30, 0.5))
                );

                DxfDatabase hostDb = CadTemplate.CreateMetric();
                DxfBlockTableRecord xrefBlock = hostDb.AttachXref(".\\child.dxf", "child");
                var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), xrefBlock);
                hostDb.ModelSpace.AppendEntity(insert);
                insert.ClipTo(new[] { new GeoPoint2(10, 10), new GeoPoint2(90, 60) }, tilted);
                string hostPath = Path.Combine(folder, "host.dxf");
                hostDb.Save(hostPath);

                CadDocument document = CadDocument.Open(hostPath);
                string handle = All<DxfBlockReference>(document.ModelSpace).Single().Handle;
                List<DisplayItem2> lines = document
                    .GetDisplay(document.ModelSpace)
                    .Items.Where(i => i.Handle == handle && !i.IsClipFrame && i.BlockClip != null)
                    .OrderByDescending(i => i.Bounds.MinY)
                    .ToList();

                Assert.Equal(2, lines.Count);
                // Under a 30-deg tilted XCLIP, Z=0 and Z=50 have different clip Y ranges (~28.87 apart).
                Assert.True(
                    Math.Abs(lines[0].BlockClip.Bounds.MinY - lines[1].BlockClip.Bounds.MinY) > 10.0,
                    $"Expected distinct section Y ranges for Z=0 and Z=50, got {lines[0].BlockClip.Bounds.MinY} and {lines[1].BlockClip.Bounds.MinY}"
                );
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException) { }
            }
        }

        // Row 31: Cancellation not forwarded to XREF and viewport child builders.
        [Fact]
        public void Row31_BuildCancellation_PropagatesToViewportProjectedAndScaledChildBuilders()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var missingStyle = new DxfTextStyleTableRecord { Name = "MISS31", FileName = "nosuch_row31.shx" };
            db.TextStyleTable.Add(missingStyle);

            for (int i = 0; i < 4096; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
            }

            // Entity 4096 triggers FontMissing only if the child builder fails to cancel at index 4095.
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.0,
                    TextStyleName = "MISS31",
                    TextString = "LATE",
                }
            );

            CadDocument document = CadDocument.From(db, "cancelvp.dxf");
            document.Fonts = new CadFonts(new[] { Path.GetTempPath() }, null, null);
            CadSpace layout = document.Spaces[1];
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 100.0,
                Height = 100.0,
                ViewCenter = new GeoPoint2(5, 5),
                ViewHeight = 100.0,
                ViewDirection = new GeoVector3(1, 1, 1),
                On = true,
            };
            layout.Block.AppendEntity(vp);

            // Empty modelCache so FontMissing isn't reported before the cancelled layout build.
            var modelCache = new DisplayList2();
            bool missingReported = false;
            document.FontMissing += (_, __) => missingReported = true;

            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                var builder = new DisplayBuilder(db, document) { Cancellation = cts.Token };
                builder.UseModel(modelCache);
                Assert.Throws<OperationCanceledException>(() => builder.Build(layout.Block, false));
            }

            Assert.False(missingReported);
        }

        // Row 32: Orient fast path skipped m.IsSimilarity check on non-uniformly scaled blocks.
        [Fact]
        public void Row32_NonUniformlyScaledBlock_OrientsTextAndMTextByTransformedBaseline()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "B32" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 10.0,
                    Rotation = Math.PI / 4.0,
                    TextString = "HELLO",
                }
            );
            block.AppendEntity(
                new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 10.0,
                    Direction = new GeoVector3(Math.Cos(Math.PI / 4.0), Math.Sin(Math.PI / 4.0), 0.0),
                    Contents = "WORLD",
                }
            );

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block)
            {
                ScaleFactors = new GeoVector3(2.0, 1.0, 1.0),
                Rotation = 0.0,
            };
            db.ModelSpace.AppendEntity(insert);

            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            List<DisplayText2> texts = list.Items.OfType<DisplayText2>().ToList();
            Assert.Equal(2, texts.Count);

            // AutoCAD 2021 probe1: B32T_AFTER 50=0.463648, B32M_AFTER 50=0.463648 (atan2(1, 2)).
            double expected = Math.Atan2(1.0, 2.0);
            Assert.Equal(expected, texts[0].Rotation, 6);
            Assert.Equal(expected, texts[1].Rotation, 6);
        }

        // Row 33: DisplayList2.Reserve allowed capacities beyond Dictionary max prime / Array.MaxLength and huge extrapolation.
        [Fact]
        public void Row33_DisplayListReserve_ClampsExcessiveExtrapolation()
        {
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.25, null);

            // One run with 500 items and 500 insertions -> extrapolating to 5_000_000 entities would ask for 2.75B (or 2.147B near int.MaxValue).
            list.AddInsertionPoint("H1", 0.0, 0.0);
            for (int i = 0; i < 500; i++)
            {
                list.Add(new DisplayPolyline2(new[] { 0.0, 0.0, 1.0, 0.0 }, false, style, "H1", "0"));
            }

            list.AddRun("H1", 0, 0UL, null);

            // Before fix: items = 500 * 3_900_000 * 1.1 + 16 = 2_145_000_016 (< int.MaxValue!) -> OOM trying to allocate ~17 GB!
            Exception ex = Record.Exception(() => list.Reserve(3_900_000));
            Assert.Null(ex);
        }

        // Row 37: ComputeMTextLocalBox forgot paragraph formatting `\p` (e.g. `\pi500;`).
        [Fact]
        public void Row37_MTextWithParagraphIndentInClippedBlock_IsNotCulled()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "B37" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 1.0,
                    Contents = "\\pi500;HELLO",
                }
            );

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { new GeoPoint2(480, -10), new GeoPoint2(520, 10) }, GeoTransform3.Identity);

            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            Assert.Contains(list.Items, i => i is DisplayText2);
        }

        // Row 39: DrawOle checked frame.BlockName instead of containing space for OLEHIDE.
        [Fact]
        public void Row39_OleInsideBlock_RespectsOleHideOfContainingSpace()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var logo = new DxfBlockTableRecord { Name = "Logo" };
            db.BlockTable.Add(logo);
            var ole = new DxfOle2Frame(OleFrameDisplayTests.RedAndBlueBitmap());
            logo.AppendEntity(ole);
            ole.Position3d = new DxfRectangle3d(
                new GeoPoint3(0, 20, 0),
                new GeoPoint3(40, 20, 0),
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(40, 0, 0)
            );

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), logo));
            CadDocument document = CadDocument.From(db, "oleblk.dxf");
            CadSpace layout = document.Spaces[1];
            layout.Block.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), logo));

            CadCommandSession session = Session(document);
            Run(session, "OLEHIDE", "1"); // Hide in model space, show in paper space.
            Assert.Empty(document.GetDisplay(document.ModelSpace).Items.OfType<DisplayImage2>());
            Assert.Single(document.GetDisplay(layout).Items.OfType<DisplayImage2>());

            Run(session, "OLEHIDE", "2"); // Hide in paper space, show in model space.
            Assert.Single(document.GetDisplay(document.ModelSpace).Items.OfType<DisplayImage2>());
            Assert.Empty(document.GetDisplay(layout).Items.OfType<DisplayImage2>());
        }

        // Row 68: DisplayList2.OwnInsertions shallow-copied Insertions.More, mutating older list.
        [Fact]
        public void Row68_OwnInsertions_DoesNotMutateOlderListMorePoints()
        {
            var older = new DisplayList2();
            older.AddInsertionPoint("H", 1.0, 2.0);
            older.AddInsertionPoint("H", 3.0, 4.0);
            older.AddRun("H", 0, 0UL, null);
            older.AddRun("H", 0, 0UL, null);

            var patched = new DisplayList2(older);
            patched.AddInsertionPoint("H", 5.0, 6.0);

            IReadOnlyList<GeoPoint2> olderPoints = older.InsertionPointsOf("H");
            Assert.Equal(2, olderPoints.Count);
            Assert.Equal(1.0, olderPoints[0].X, 6);
            Assert.Equal(3.0, olderPoints[1].X, 6);
        }

        // Row 69 (DisplayBuilder part): Top-level ByBlock lineweight used hardcoded 0.25 instead of LWDEFAULT.
        [Fact]
        public void Row69_TopLevelByBlockLineWeight_UsesDocumentDefaultLineWeight()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                LineWeight = DxfLineWeight.ByBlock,
            };
            db.ModelSpace.AppendEntity(line);

            CadDocument document = CadDocument.From(db, "lw.dxf");
            document.DefaultLineWeight = 0.50;
            document.Regen();

            DisplayPolyline2 drawn = Assert.IsType<DisplayPolyline2>(
                Assert.Single(document.GetDisplay(document.ModelSpace).Items)
            );
            Assert.Equal(0.50, drawn.Style.LineWeight, 6);
        }

        // Row 71: DrawViewport under scaled/rotated loose transform didn't scale/rotate Width/Height.
        [Fact]
        public void Row71_BuildLooseViewportUnderScaleAndRotation_TransformsFrameSize()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            CadDocument document = CadDocument.From(db, "vp71.dxf");
            CadSpace layout = document.Spaces[1];
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(50, 30, 0),
                Width = 100.0,
                Height = 60.0,
                ViewCenter = new GeoPoint2(50, 50),
                ViewHeight = 120.0,
                On = true,
            };
            layout.Block.AppendEntity(vp);

            var builder = new DisplayBuilder(db, document);
            builder.UseModel(builder.Build(db.ModelSpace, true));

            DisplayViewport2 scaled = Assert.IsType<DisplayViewport2>(
                Assert.Single(builder.BuildLoose(new[] { vp }, Affine2.ScaleRotate(2.0, 2.0, 0.0)))
            );
            Assert.Equal(200.0, scaled.Width, 6);
            Assert.Equal(120.0, scaled.Height, 6);

            DisplayViewport2 rotated = Assert.IsType<DisplayViewport2>(
                Assert.Single(builder.BuildLoose(new[] { vp }, Affine2.ScaleRotate(1.0, 1.0, Math.PI / 2.0)))
            );
            Assert.Equal(60.0, rotated.Width, 6);
            Assert.Equal(100.0, rotated.Height, 6);
        }

        // Row 72: Overflowing LinetypeScale * block scale to +Infinity produced NaN dashes on DOT linetype.
        [Fact]
        public void Row72_InfiniteLinetypeScale_DoesNotProduceNaNDashes()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var dot = new DxfLinetypeTableRecord { Name = "DOTTEST", NumDashes = 2 };
            dot.SetDashLengthAt(0, 0.0);
            dot.SetDashLengthAt(1, -5.0);
            db.LinetypeTable.Add(dot);

            var block = new DxfBlockTableRecord { Name = "BIGSCALE" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0))
                {
                    Linetype = "DOTTEST",
                    LinetypeScale = 1E200,
                }
            );
            db.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), block)
                {
                    ScaleFactors = new GeoVector3(1E200, 1E200, 1.0),
                }
            );

            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            DisplayPolyline2 drawn = Assert.Single(list.Items.OfType<DisplayPolyline2>());
            if (drawn.Style.Dashes != null)
            {
                Assert.All(drawn.Style.Dashes, d => Assert.False(double.IsNaN(d) || double.IsInfinity(d)));
            }
        }

        // Row 74: CadToleranceFrame.Of called Rows(text) before null check and set RowHeight on NaN/Infinity Dimtxt.
        [Fact]
        public void Row74_ToleranceFrame_NullTextOrNonFiniteHeightReturnsZeroDimensions()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var builder = new DisplayBuilder(db);
            DxfDimStyleTableRecord style = db.DimStyleTable[db.Dimstyle];

            CadToleranceFrame nullText = CadToleranceFrame.Of(
                null,
                GeoPoint3.Origin,
                GeoVector3.XAxis,
                GeoVector3.ZAxis,
                style,
                null,
                builder.LayoutOf
            );
            Assert.Empty(nullText.Parts);
            Assert.Equal(0.0, nullText.RowHeight, 6);
            Assert.Equal(0.0, nullText.Height, 6);

            var zeroStyle = new DxfDimStyleTableRecord { Name = "ZERO", Dimtxt = 0.0 };
            CadToleranceFrame zeroFrame = CadToleranceFrame.Of(
                "{\\Fgdt;j}%%v0.1",
                GeoPoint3.Origin,
                GeoVector3.XAxis,
                GeoVector3.ZAxis,
                zeroStyle,
                null,
                builder.LayoutOf
            );
            Assert.Empty(zeroFrame.Parts);
            Assert.Equal(0.0, zeroFrame.RowHeight, 6);
            Assert.Equal(0.0, zeroFrame.Height, 6);

            var overflowStyle = new DxfDimStyleTableRecord
            {
                Name = "INF",
                Dimtxt = 1E308,
                Dimscale = 10.0,
            };
            CadToleranceFrame infFrame = CadToleranceFrame.Of(
                "{\\Fgdt;j}%%v0.1",
                GeoPoint3.Origin,
                GeoVector3.XAxis,
                GeoVector3.ZAxis,
                overflowStyle,
                null,
                builder.LayoutOf
            );
            Assert.Empty(infFrame.Parts);
            Assert.Equal(0.0, infFrame.RowHeight, 6);
            Assert.Equal(0.0, infFrame.Height, 6);
        }
    }
}
