using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a plot puts on the sheet: a picture of an OLE frame kept at 288 dots an inch in a PDF, a fine linetype kept as
    /// dashes at its plotted size (and a zoomed-out one of four dashes drawn solid), a dot of a hatch or a point as wide as the
    /// pen, Scale lineweights as a ratio of the plot scale, the text of a block stretched unevenly as AutoCAD sets it (measured
    /// in AutoCAD 2021 by exploding the block), the islands of a hatch as its style fills them, and a viewport's layer
    /// transparency kept apart from another's.
    /// </summary>
    public class PlotOutputFidelityTests
    {
        private static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;

        private static CadPlotSettings OneToOne() =>
            new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 100, 60),
                FitToPaper = false,
                PaperUnits = 1,
                DrawingUnits = 1,
            };

        /// <summary>The plot of the model space of a drawing as pixels, <paramref name="perMillimetre"/> to the millimetre of the sheet.</summary>
        private static SKBitmap Plotted(CadDocument document, CadPlotSettings settings, double perMillimetre)
        {
            CadPlotPage page = CadPlotPage.Compute(document, document.ModelSpace, settings, DisplayBox.Empty);
            int width = (int)Math.Ceiling(page.SheetWidth * perMillimetre);
            int height = (int)Math.Ceiling(page.SheetHeight * perMillimetre);
            var bitmap = new SKBitmap(width, height);

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.White);
                renderer.RenderPlot(
                    canvas,
                    document,
                    document.ModelSpace,
                    page,
                    settings,
                    new Affine2(perMillimetre, 0.0, 0.0, -perMillimetre, 0.0, height)
                );
            }

            return bitmap;
        }

        /// <summary>How much ink a box of the bitmap holds: each pixel's darkness from 0 (white) to 1 (black), added.</summary>
        private static double Ink(SKBitmap bitmap, int left, int top, int right, int bottom)
        {
            double ink = 0.0;

            for (int y = Math.Max(0, top); y < Math.Min(bitmap.Height, bottom); y++)
            {
                for (int x = Math.Max(0, left); x < Math.Min(bitmap.Width, right); x++)
                {
                    SKColor c = bitmap.GetPixel(x, y);
                    ink += 1.0 - (c.Red + c.Green + c.Blue) / 765.0;
                }
            }

            return ink;
        }

        /// <summary>The pixel column and row of a point of the drawing, on a plot at 1:1 in <paramref name="perMillimetre"/>.</summary>
        private static (int x, int y) Pixel(
            CadDocument document,
            CadPlotSettings settings,
            double perMillimetre,
            double x,
            double y
        )
        {
            CadPlotPage page = CadPlotPage.Compute(document, document.ModelSpace, settings, DisplayBox.Empty);
            double sheetX = page.DrawingToSheet.X(x, y);
            double sheetY = page.DrawingToSheet.Y(x, y);
            double height = Math.Ceiling(page.SheetHeight * perMillimetre);
            return ((int)Math.Round(sheetX * perMillimetre), (int)Math.Round(height - sheetY * perMillimetre));
        }

        private static DxfDatabase Metric(string linetype = null, double dash = 0.0, double gap = 0.0)
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            if (linetype != null)
            {
                var record = new DxfLinetypeTableRecord { Name = linetype, NumDashes = 2 };
                record.SetDashLengthAt(0, dash);
                record.SetDashLengthAt(1, -gap);
                db.LinetypeTable.Add(record);
            }

            return db;
        }

        // ---- O8-07 / LP-20: the picture of an OLE frame in a PDF ----

        [Fact]
        public void APdf_HoldsTheMetafileOfAnOleFrame_At288DotsAnInch()
        {
            if (!IsWindows)
            {
                return;
            }

            byte[] metafile = OleObjects.Presentation(OleObjects.RectangleMetafile(255, 0, 0), 4000, 2000);
            CadDocument document = OleObjects.Drawing(OleObjects.ExcelSheet(metafile), out _);

            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, document, document.ModelSpace, OneToOne(), DisplayBox.Empty);
                string pdf = Encoding.GetEncoding("iso-8859-1").GetString(memory.ToArray());
                MatchCollection widths = Regex.Matches(
                    pdf,
                    @"/Subtype /Image[^>]*?/Width (\d+)|/Width (\d+)[^>]*?/Subtype /Image"
                );
                int across = widths
                    .Cast<Match>()
                    .Select(m => int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value))
                    .DefaultIfEmpty(0)
                    .Max();

                // The metafile is 40 millimetres across at its own size, which is 236 pixels at the 150 dots an inch it is played at on
                // the screen, and the frame is 40 millimetres, 113 points, across: 128 pixels at 72 dots an inch, 512 at 288.
                Assert.True(across >= 400, "the picture is " + across + " pixels across");
            }
        }

        [Fact]
        public void AMetafileOfAPlot_IsPlayedAtTheSizeTheSheetHolds_NotAtItsOwnSizeAt150DotsAnInch()
        {
            if (!IsWindows)
            {
                return;
            }

            // 1.575 inches by 0.7875, 40 by 20 millimetres: 236 by 118 pixels at 150 dots an inch.
            byte[] placeable = OleObjects.Placeable(OleObjects.RectangleMetafile(0, 0, 0));
            BitConverter.GetBytes((short)2268).CopyTo(placeable, 10);
            BitConverter.GetBytes((short)1134).CopyTo(placeable, 12);

            byte[] shown = CadMetafileBitmap.ToPixels(placeable, null, out int width, out int height, out _, 512);
            Assert.NotNull(shown);
            Assert.Equal(236, width);
            Assert.Equal(118, height);

            byte[] plotted = CadMetafileBitmap.ToPixels(placeable, null, out width, out height, out _, 512, true);
            Assert.NotNull(plotted);
            Assert.Equal(512, width);
            Assert.Equal(256, height);

            // Never past the most a side has, whatever is asked: a frame 2 metres across plotted at 288 dots an inch.
            byte[] most = CadMetafileBitmap.ToPixels(placeable, null, out width, out height, out _, 100000, true);
            Assert.NotNull(most);
            Assert.Equal(2048, width);
            Assert.Equal(1024, height);
        }

        // ---- O8-06 / LP-06: dashes at their plotted size ----

        /// <summary>
        /// The ink of a line 40 millimetres long of a pen of 0.05 millimetre, plotted at 5 pixels to the millimetre, in the
        /// linetype given (continuous for none), over the ink of the same line in a continuous one.
        /// </summary>
        private static double Dashed(string linetype, double dash, double gap)
        {
            double Ink(string name, double on, double off)
            {
                DxfDatabase db = Metric(name, on, off);
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(10, 20, 0), new GeoPoint3(50, 20, 0))
                    {
                        Linetype = name ?? "Continuous",
                        LineWeight = DxfLineWeight.LineWeight005,
                    }
                );
                CadDocument document = CadDocument.From(db, "line.dxf");
                CadPlotSettings settings = OneToOne();
                (int x0, int y) = Pixel(document, settings, 5.0, 10, 20);
                (int x1, int _) = Pixel(document, settings, 5.0, 50, 20);

                using (SKBitmap bitmap = Plotted(document, settings, 5.0))
                {
                    return PlotOutputFidelityTests.Ink(bitmap, x0 + 10, y - 3, x1 - 10, y + 3);
                }
            }

            return Ink(linetype, dash, gap) / Ink(null, 0.0, 0.0);
        }

        [Fact]
        public void AFineLinetypePlotted_KeepsItsDashes_WhereItsPeriodIsUnderThreePixels()
        {
            // 0.1 on, 0.4 off: a period of 0.5 millimetre, 2.5 pixels at 5 to the millimetre; with the round ends of the pen the
            // dashes cover 0.15 of each 0.5, 0.3 of the line. It used to plot as one stroke, 1.0.
            Assert.InRange(Dashed("FINE", 0.1, 0.4), 0.1, 0.6);
        }

        [Fact]
        public void APenHidesTheGapsOfAPattern_OnlyWhereItsRoundEndsClosethem()
        {
            // The widest gap against the pen: the ends reach half a width into a gap from each side.
            const CadPlotLineEnd round = CadPlotLineEnd.Round;
            Assert.True(SkiaCanvasRenderer.PenHidesDashes(new[] { 0.4, 0.4 }, 1.0, 1.0, round));
            Assert.True(SkiaCanvasRenderer.PenHidesDashes(new[] { 0.4, 0.4 }, 1.0, 1.0, CadPlotLineEnd.Square));
            Assert.False(SkiaCanvasRenderer.PenHidesDashes(new[] { 0.4, 0.4 }, 1.0, 1.0, CadPlotLineEnd.Butt));
            Assert.False(SkiaCanvasRenderer.PenHidesDashes(new[] { 0.0, 0.5 }, 1.0, 0.35, round));
            Assert.False(SkiaCanvasRenderer.PenHidesDashes(new[] { 0.1, 1.0 }, 1.0, 0.6, round));
            Assert.True(SkiaCanvasRenderer.PenHidesDashes(new[] { 0.1, 1.0 }, 1.0, 1.2, round));

            // An odd pattern is taken twice, so each length is a gap in turn: 0.8 on its own is wider than a pen of 0.6.
            Assert.False(SkiaCanvasRenderer.PenHidesDashes(new[] { 0.8, 0.1, 0.1 }, 1.0, 0.6, round));
            Assert.True(SkiaCanvasRenderer.PenHidesDashes(new[] { 0.8, 0.1, 0.1 }, 1.0, 0.9, round));
        }

        [Fact]
        public void APenOfAMillimetre_DrawsDashesOfAPeriodUnderTwoPenWidthsAsOneStroke()
        {
            // 0.4 on, 0.4 off is 0.8 millimetre; the round ends of a pen 1 millimetre wide close the gaps. The PDF of 200 lines of
            // it is as long as the PDF of the same lines continuous, not a stroke for each of 250 dashes of a line.
            long Size(string linetype, double dash, double gap)
            {
                DxfDatabase db = Metric(linetype, dash, gap);

                for (int i = 0; i < 200; i++)
                {
                    db.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(0, 0.2 * i + 5, 0), new GeoPoint3(100, 0.2 * i + 5, 0))
                        {
                            Linetype = linetype ?? "Continuous",
                            LineWeight = DxfLineWeight.LineWeight100,
                        }
                    );
                }

                CadDocument document = CadDocument.From(db, "pen.dxf");

                using (var memory = new MemoryStream())
                {
                    CadPdfWriter.Write(memory, document, document.ModelSpace, OneToOne(), DisplayBox.Empty);
                    return memory.Length;
                }
            }

            Assert.True(Size("FINE", 0.4, 0.4) < 2 * Size(null, 0.0, 0.0));
        }

        [Fact]
        public void AFineLinetypePlotted_IsSolid_WhereItsPeriodIsBelowWhatAPlotterDraws()
        {
            // A period of 0.02 millimetre is under 2/600 inch (0.085): the line is one stroke.
            Assert.InRange(Dashed("TINY", 0.01, 0.01), 0.95, 1.05);
        }

        [Fact]
        public void TheDashesOfAPlot_AreDecidedOnTheirPlottedLengths_AndTheScreensAreAsTheyWere()
        {
            const double pointsPerMillimetre = 72.0 / 25.4;

            // 0.4 on, 0.4 off, in millimetres on a PDF: 1.13 points each, 2.27 the pair. The screen's rule (clamped to 0.5 and 1,
            // under 3 in all) calls it solid; the plot keeps it, and four parts of 0.2 millimetre likewise.
            Assert.Null(SkiaCanvasRenderer.DashIntervals(new[] { 0.4, 0.4 }, pointsPerMillimetre, out _));
            Assert.NotNull(
                SkiaCanvasRenderer.DashIntervals(new[] { 0.4, 0.4 }, pointsPerMillimetre, out _, pointsPerMillimetre)
            );
            float[] four = SkiaCanvasRenderer.DashIntervals(
                new[] { 0.2, 0.2, 0.2, 0.2 },
                pointsPerMillimetre,
                out double total,
                pointsPerMillimetre
            );
            Assert.NotNull(four);
            Assert.Equal(4, four.Length);
            Assert.Equal(0.2 * pointsPerMillimetre, four[0], 4);
            Assert.Equal(4 * 0.2 * pointsPerMillimetre, total, 4);

            // Under 2/600 inch the plot is solid.
            Assert.Null(
                SkiaCanvasRenderer.DashIntervals(new[] { 0.03, 0.03 }, pointsPerMillimetre, out _, pointsPerMillimetre)
            );
        }

        // ---- LP-07: a dot of a hatch or a point as wide as the pen ----

        [Fact]
        public void ADotOfAHatchPattern_PlotsAsWideAsThePen_NotAsAPixelSquare()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "DOTS");
            hatch.SetPatternDefinitions(
                new[] { new DxfPatternDefinition(0.0, 0.0, 0.0, 0.0, 10.0, new[] { 0.0, -10.0 }) }
            );
            hatch.AppendLoop(
                DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline,
                new[] { new GeoPoint2(5, 5), new GeoPoint2(35, 5), new GeoPoint2(35, 35), new GeoPoint2(5, 35) },
                new[] { 0.0, 0.0, 0.0, 0.0 }
            );
            db.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(db, "dots.dxf");
            CadPlotSettings settings = OneToOne();
            const double perMillimetre = 72.0 / 25.4;
            (int cx, int cy) = Pixel(document, settings, perMillimetre, 10, 10);

            using (SKBitmap bitmap = Plotted(document, settings, perMillimetre))
            {
                // One dot at (10, 10): a pen of 0.25 millimetre is 0.7 of a point, a round dot of 0.4 square points of ink; the
                // square of 1 point it was is 3.
                double ink = Ink(bitmap, cx - 4, cy - 4, cx + 5, cy + 5);
                Assert.InRange(ink, 0.05, 1.5);
            }
        }

        [Fact]
        public void APointOfPdmode0_PlotsAsADotAsWideAsThePen()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.Pdmode = 0;
            db.ModelSpace.AppendEntity(new DxfDBPoint(new GeoPoint3(30, 20, 0)));
            CadDocument document = CadDocument.From(db, "point.dxf");
            CadPlotSettings settings = OneToOne();
            const double perMillimetre = 72.0 / 25.4;
            (int cx, int cy) = Pixel(document, settings, perMillimetre, 30, 20);

            using (SKBitmap bitmap = Plotted(document, settings, perMillimetre))
            {
                // A disc of 3 points across is 7 square points of ink; a pen of 0.25 millimetre makes 0.4.
                double ink = Ink(bitmap, cx - 5, cy - 5, cx + 6, cy + 6);
                Assert.InRange(ink, 0.05, 1.5);
            }
        }

        // ---- LP-05: Scale lineweights as a ratio of the plot scale ----

        /// <summary>The thickness in pixels of the line plotted across x = 30, from 10 to 50 at y = 20, at 10 to the millimetre.</summary>
        private static double Thickness(CadDocument document, CadPlotSettings settings)
        {
            (int x, int y) = Pixel(document, settings, 10.0, 30, 20);

            using (SKBitmap bitmap = Plotted(document, settings, 10.0))
            {
                return Ink(bitmap, x, y - 80, x + 1, y + 80);
            }
        }

        private static CadDocument LineOf(double length, double y, double weight)
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(length, y, 0))
                {
                    LineWeight = (DxfLineWeight)(int)Math.Round(weight * 100.0),
                }
            );
            return CadDocument.From(db, "weight.dxf");
        }

        [Fact]
        public void ScaleLineweights_OnALayoutOfInches_AtOneInchToOneUnit_ScalesBy1()
        {
            CadDocument document = LineOf(100.0, 1.0, 0.5);
            CadPlotSettings settings = OneToOne();
            settings.Window = new DisplayBox(0, 0, 4, 2);
            settings.PaperUnitsKind = DxfPlotPaperUnit.Inches;
            settings.PaperUnits = 25.4;
            settings.DrawingUnits = 1.0;
            settings.ScaleLineweights = true;
            (int x, int y) = Pixel(document, settings, 10.0, 0.0, 1.0);

            // The line is 0.5 millimetre, 5 pixels thick at 10 to the millimetre; once it was scaled 25.4 times.
            using (SKBitmap bitmap = Plotted(document, settings, 10.0))
            {
                double ink = Ink(bitmap, x + 100, 0, x + 101, bitmap.Height);
                Assert.InRange(ink, 4.0, 6.0);
            }
        }

        [Fact]
        public void ScaleLineweights_OnAMillimetreLayout_AtOneToTwo_HalvesTheLineweight()
        {
            CadDocument document = LineOf(100.0, 20.0, 1.0);
            CadPlotSettings settings = OneToOne();
            settings.Window = new DisplayBox(0, 0, 100, 60);
            settings.DrawingUnits = 2.0;
            settings.ScaleLineweights = true;

            // 1 millimetre at 1:2 is 0.5 millimetre, 5 pixels at 10 to the millimetre.
            Assert.InRange(Thickness(document, settings), 4.0, 6.0);
        }

        // ---- O8-11: text in a block stretched unevenly ----

        private static DxfDatabase BlockOf(DxfEntity inside, double x, double y, out DxfBlockReference insert)
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(block);
            block.AppendEntity(inside);
            insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { ScaleFactors = new GeoVector3(x, y, 1.0) };
            db.ModelSpace.AppendEntity(insert);
            return db;
        }

        private static DisplayText2 Drawn(DxfDatabase db, bool plot = false) =>
            new DisplayBuilder(db).Build(db.ModelSpace, true).Items.OfType<DisplayText2>().Single();

        private static DxfDBText Hello(double rotation, double widthFactor = 1.0) =>
            new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "Hello",
                Height = 2.5,
                Rotation = rotation,
                WidthFactor = widthFactor,
                TextStyleName = "Standard",
            };

        [Theory]
        // Measured in AutoCAD 2021: the block exploded, its TEXT read.
        // x, y, rotation (degrees), width factor, then height, width factor, rotation (degrees), oblique (degrees), backward shown.
        // The last two rows are blocks turned over: EXPLODE gives the same height and width factor, with flags in place of drawing
        // the letters backward at the angle half a turn on (and an oblique angle of 0 for the last); the picture is the same.
        [InlineData(2.0, 1.0, 0.0, 1.0, 2.5, 2.0, 0.0, 0.0, false)]
        [InlineData(1.0, 2.0, 0.0, 1.0, 5.0, 0.5, 0.0, 0.0, false)]
        [InlineData(2.0, 1.0, 0.0, 0.8, 2.5, 1.6, 0.0, 0.0, false)]
        [InlineData(2.0, 1.0, 90.0, 1.0, 5.0, 0.5, 90.0, 0.0, false)]
        [InlineData(2.0, 1.0, 30.0, 1.0, 2.773501, 1.625, 16.102114, -33.004492, false)]
        [InlineData(-2.0, 1.0, 0.0, 1.0, 2.5, 2.0, 0.0, 0.0, true)]
        [InlineData(3.0, -2.0, 20.0, 1.0, 5.170843, 1.402519, 166.360961, -14.99, true)]
        public void ATextInABlockStretchedUnevenly_IsDrawnAsTheBlockStretchesIt_AsAutoCadsExplodeWritesIt(
            double x,
            double y,
            double rotation,
            double widthFactor,
            double height,
            double factor,
            double turn,
            double slant,
            bool backward
        )
        {
            DxfDatabase db = BlockOf(Hello(rotation * Math.PI / 180.0, widthFactor), x, y, out _);
            DisplayText2 shown = Drawn(db);

            Assert.Equal(height, shown.Height, 5);
            Assert.Equal(factor, shown.WidthFactor, 5);

            // A block turned over is drawn backward at the angle half a turn on (AutoCAD writes it with its flags and the first
            // angle; the height and the width factor are the same).
            Assert.Equal(backward, shown.IsBackward);
            Assert.Equal(turn * Math.PI / 180.0, shown.Rotation, 5);
            Assert.Equal(slant * Math.PI / 180.0, shown.Oblique, 3);
        }

        [Fact]
        public void AnMTextInABlockStretchedUnevenly_StandsWhereTheBlockPutsItAndIsSetAsItsTextIs()
        {
            DisplayText2 Piece(double x, double y)
            {
                var mtext = new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 2.5,
                    Direction = new GeoVector3(1, 0, 0),
                    Contents = "Hello world",
                    Attachment = DxfAttachmentPoint.TopLeft,
                    Width = 30.0,
                };
                DisplayText2 whole = Drawn(BlockOf(mtext, x, y, out _));
                return Assert.IsType<DisplayText2>(whole.Parts.OfType<DisplayText2>().First());
            }

            DisplayText2 alone = Piece(1.0, 1.0);
            DisplayText2 wide = Piece(2.0, 1.0);
            DisplayText2 tall = Piece(1.0, 2.0);

            // 2 along X and 1 along Y: the same height, twice the width factor, the baseline's place twice as far across.
            Assert.Equal(alone.Height, wide.Height, 6);
            Assert.Equal(alone.WidthFactor * 2.0, wide.WidthFactor, 6);
            Assert.Equal(alone.X * 2.0, wide.X, 6);
            Assert.Equal(alone.Y, wide.Y, 6);

            // 1 along X and 2 along Y: twice the height, half the width factor, the baseline twice as far down.
            Assert.Equal(alone.Height * 2.0, tall.Height, 6);
            Assert.Equal(alone.WidthFactor * 0.5, tall.WidthFactor, 6);
            Assert.Equal(alone.X, tall.X, 6);
            Assert.Equal(alone.Y * 2.0, tall.Y, 6);
        }

        // ---- O8-09: the style of a hatch ----

        /// <summary>
        /// A solid hatch of a style whose loops are the squares given (as minimum X, minimum Y, maximum X, maximum Y): the widths
        /// of the rings it fills, widest first, the area the core's <c>Area</c> says it fills, and the area the rings fill by the
        /// even-odd rule, counted on a grid of points one unit apart over 100 by 100. With <c>flagged</c> the loops are flagged as
        /// AutoCAD flags them (the first external, the second outermost, any other nothing), else nothing is flagged at all.
        /// </summary>
        private static (List<double> widths, double core, double grid) Filled(
            DxfHatchStyle style,
            double[][] loops,
            bool flagged
        )
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");

            for (int i = 0; i < loops.Length; i++)
            {
                double[] box = loops[i];
                DxfHatchLoopTypes kind =
                    !flagged ? DxfHatchLoopTypes.Default
                    : i == 0 ? DxfHatchLoopTypes.External
                    : i == 1 ? DxfHatchLoopTypes.Outermost
                    : DxfHatchLoopTypes.Default;
                hatch.AppendLoop(
                    kind | DxfHatchLoopTypes.Polyline,
                    new[]
                    {
                        new GeoPoint2(box[0], box[1]),
                        new GeoPoint2(box[2], box[1]),
                        new GeoPoint2(box[2], box[3]),
                        new GeoPoint2(box[0], box[3]),
                    },
                    new[] { 0.0, 0.0, 0.0, 0.0 }
                );
            }

            hatch.HatchStyle = style;
            db.ModelSpace.AppendEntity(hatch);
            double core = hatch.Area;
            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            List<double[]> rings = list.Items.OfType<DisplayFill2>().SelectMany(f => f.Rings).ToList();

            // The even-odd area of what is filled, by a grid of points one unit apart, against the core's Area.
            int inside = 0;

            for (int x = 0; x < 100; x++)
            {
                for (int y = 0; y < 100; y++)
                {
                    int holding = rings.Count(r => DisplayItem2.PointInRing(r, x + 0.5, y + 0.5));
                    inside += holding % 2;
                }
            }

            List<double> widths = rings
                .Select(r =>
                {
                    double min = double.MaxValue;
                    double max = double.MinValue;

                    for (int k = 0; k < r.Length; k += 2)
                    {
                        min = Math.Min(min, r[k]);
                        max = Math.Max(max, r[k]);
                    }

                    return max - min;
                })
                .OrderByDescending(w => w)
                .ToList();
            return (widths, core, inside);
        }

        private static List<double> FilledWidths(DxfHatchStyle style, double[][] loops, bool flagged) =>
            Filled(style, loops, flagged).widths;

        private static readonly double[] Outer100 = { 0, 0, 100, 100 };
        private static readonly double[] Island60 = { 20, 20, 80, 80 };
        private static readonly double[] Island20 = { 40, 40, 60, 60 };

        [Fact]
        public void AHatchOfTheNormalStyle_FillsEveryLoopEvenOdd()
        {
            Assert.Equal(
                new[] { 100.0, 60.0, 20.0 },
                FilledWidths(DxfHatchStyle.Normal, new[] { Outer100, Island60, Island20 }, true)
            );
        }

        [Fact]
        public void AHatchOfTheOuterStyle_KeepsTheOutermostLoopAndTheIslandsJustInsideIt()
        {
            // AutoCAD 2021, exploding a hatch of lines: with the loops flagged 1, 18 and 2 the lines of the outer ring only
            // (80, none in the island of 20); flagged 1, 18 and 18 as many as the normal style (89).
            var loops = new[] { Outer100, Island60, Island20 };
            Assert.Equal(new[] { 100.0, 60.0 }, FilledWidths(DxfHatchStyle.Outer, loops, true));
            Assert.Equal(new[] { 100.0, 60.0 }, FilledWidths(DxfHatchStyle.Outer, new[] { Outer100, Island60 }, true));
        }

        [Fact]
        public void AHatchOfTheIgnoreStyle_KeepsTheOutermostLoopAlone()
        {
            // AutoCAD 2021: the lines of the whole square (49), the islands none.
            var loops = new[] { Outer100, Island60, Island20 };
            Assert.Equal(new[] { 100.0 }, FilledWidths(DxfHatchStyle.Ignore, loops, true));
            Assert.Equal(new[] { 100.0 }, FilledWidths(DxfHatchStyle.Ignore, new[] { Outer100, Island60 }, true));
        }

        [Fact]
        public void AHatchWhoseLoopsAreFlaggedNothing_IsFilledByHowDeepEachLoopLies_AsTheCoreCountsIt()
        {
            var loops = new[] { Outer100, Island60, Island20 };
            Assert.Equal(new[] { 100.0, 60.0 }, FilledWidths(DxfHatchStyle.Outer, loops, false));
            Assert.Equal(new[] { 100.0 }, FilledWidths(DxfHatchStyle.Ignore, loops, false));
            Assert.Equal(new[] { 100.0, 60.0, 20.0 }, FilledWidths(DxfHatchStyle.Normal, loops, false));
        }

        [Fact]
        public void AnIslandSharingTwoEdgesWithTheOuterLoop_IsOneLoopDeep_AsTheCoreCountsIt()
        {
            // A square 50 in the corner of one 100: three of its corners and most of its edges lie on the outer loop, and the
            // core's Area takes it off (7 500 at the Outer style, where Ignore fills 10 000); the fill agrees.
            var corner = new[] { 0.0, 0.0, 50.0, 50.0 };
            var loops = new[] { Outer100, corner };

            foreach (bool flagged in new[] { false, true })
            {
                var normal = Filled(DxfHatchStyle.Normal, loops, flagged);
                Assert.Equal(new[] { 100.0, 50.0 }, normal.widths);
                Assert.Equal(7500.0, normal.core, 6);
                Assert.Equal(7500.0, normal.grid, 6);
            }

            var outer = Filled(DxfHatchStyle.Outer, loops, false);
            Assert.Equal(new[] { 100.0, 50.0 }, outer.widths);
            Assert.Equal(outer.core, outer.grid, 6);
            var ignore = Filled(DxfHatchStyle.Ignore, loops, false);
            Assert.Equal(new[] { 100.0 }, ignore.widths);
            Assert.Equal(ignore.core, ignore.grid, 6);
            Assert.Equal(10000.0, ignore.core, 6);
        }

        [Fact]
        public void FiveThousandLoopsOfAHatchFlaggedNothing_AreSortedOutByTheirBoxes_NotByEachAgainstAll()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");

            for (int i = 0; i < 5000; i++)
            {
                double x = i % 100 * 3.0;
                double y = i / 100 * 3.0;
                hatch.AppendLoop(
                    DxfHatchLoopTypes.Polyline,
                    new[]
                    {
                        new GeoPoint2(x, y),
                        new GeoPoint2(x + 2, y),
                        new GeoPoint2(x + 2, y + 2),
                        new GeoPoint2(x, y + 2),
                    },
                    new[] { 0.0, 0.0, 0.0, 0.0 }
                );
            }

            hatch.HatchStyle = DxfHatchStyle.Outer;
            db.ModelSpace.AppendEntity(hatch);
            DisplayList2 list = new DisplayBuilder(db).Build(db.ModelSpace, true);
            Assert.Equal(5000, list.Items.OfType<DisplayFill2>().Sum(f => f.Rings.Count));
        }

        // ---- O8-12: a viewport's layer transparency ----

        [Fact]
        public void TwoViewports_ThatDifferOnlyInALayersTransparency_EachShowTheirOwn()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            Assert.True(CadLayerEditor.SetCurrent(document, "DIM").Succeeded);
            Run(session, "LINE", P(0, 0), P(2000, 1000), Enter);
            Assert.True(CadLayerEditor.SetCurrent(document, "0").Succeeded);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "MV", P(10, 150), P(210, 250));
            List<DxfViewport> viewports = All<DxfViewport>(document.CurrentSpace).Where(v => v.Number != 1).ToList();
            string first = viewports[0].Handle;
            string second = viewports[1].Handle;

            Assert.True(
                CadViewportLayerEditor.SetTransparency(document, first, "DIM", new DxfTransparency(127)).Succeeded
            );
            Assert.True(
                CadViewportLayerEditor.SetTransparency(document, second, "DIM", new DxfTransparency(216)).Succeeded
            );

            DisplayList2 sheet = document.GetPlotDisplay(document.Spaces[1], true);
            DisplayViewport2 one = sheet.Items.OfType<DisplayViewport2>().Single(v => v.Handle == first);
            DisplayViewport2 two = sheet.Items.OfType<DisplayViewport2>().Single(v => v.Handle == second);
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;
            byte alphaOne = one.Model.Items.First(i => i.Handle == line).Style.Alpha;
            byte alphaTwo = two.Model.Items.First(i => i.Handle == line).Style.Alpha;

            Assert.NotEqual(alphaOne, alphaTwo);
        }
    }
}
