using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The dashes of model space seen through a layout viewport whose pattern is not the one the display list laid out: AutoCAD 2021
    /// (PDF plots of accoreconsole, DWG To PDF, A3 layout with a viewport at 1:2 and one at 2:1, PSLTSCALE 0 and 1, MSLTSCALE 0 and 1,
    /// LTSCALE 1 and 10; DASHED lines, a circle, GAS_LINE) lays the pattern out along each line and curve at the length the pattern has
    /// in the viewport: with PSLTSCALE 1 the dashes of a linetype are the same on the sheet whatever the viewport's scale, so in model
    /// units they are 1 / scale as long; with PSLTSCALE 0 they are as long as in model space. MSLTSCALE has no say there. The
    /// numbers of each test are those of the plot, in model units, read for the end of every dash.
    /// </summary>
    public class Par3ViewportDashTests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        /// <summary>
        /// A layout with a viewport 400 by 80 on the sheet whose model space has one red line (or a circle) in a linetype, rendered 6
        /// pixels to the millimetre of the sheet. Gives the bitmap and what takes a model point to its pixel.
        /// </summary>
        private sealed class Sheet : IDisposable
        {
            public SKBitmap Bitmap;
            public Affine2 ToScreen;
            public CadDocument Document;
            public DisplayViewport2 Viewport;
            public double Scale;

            public void Dispose() => Bitmap.Dispose();
        }

        private static Sheet ThroughAViewport(
            Func<DxfEntity> entity,
            string linetype,
            double scale,
            int pslt,
            double ltscale,
            double viewHeight,
            double centerX,
            int msltscale = 0
        )
        {
            CadDocument document = Par2DashPlacementTests.Document(ltscale, linetype);
            CadAnnotationScale.EnsureList(document.Database);
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            DxfEntity model = entity();
            model.Linetype = linetype;
            model.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            var viewport = new DxfViewport();

            document.ApplyEdit("setup", null, s =>
            {
                s.Append(document.ModelSpace, model);

                if (!layout.Block.OfType<DxfViewport>().Any())
                {
                    s.Append(layout, new DxfViewport { Width = 297, Height = 210 });
                }

                viewport.SetDatabaseDefaults(s.Database);
                s.Append(layout, viewport);
                viewport.CenterPoint = new GeoPoint3(200, viewHeight * scale / 2.0, 0);
                viewport.Width = 400;
                viewport.Height = viewHeight * scale;
                viewport.ViewCenter = new GeoPoint2(centerX, 0);
                viewport.ViewHeight = viewHeight;
                viewport.On = true;
            });
            CadCommandSession session = Session(document);
            Run(session, "TILEMODE", "0");
            Run(session, "PSLTSCALE", pslt.ToString());
            Run(session, "MSLTSCALE", msltscale.ToString());

            DisplayViewport2 drawn = Assert.Single(document.GetDisplay(layout).Items.OfType<DisplayViewport2>(), v =>
                v.Handle == viewport.Handle
            );
            double sheetHeight = viewHeight * scale;
            var view = new CadView(2400, (int)Math.Ceiling(sheetHeight * 6.0));
            view.ZoomTo(new DisplayBox(0.0, 0.0, 400.0, sheetHeight), 0.0);
            var bitmap = new SKBitmap(
                2400,
                (int)Math.Ceiling(sheetHeight * 6.0),
                SKColorType.Rgba8888,
                SKAlphaType.Premul
            );

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.Render(
                    canvas,
                    document,
                    layout,
                    view,
                    new CanvasOptions { Background = 0x000000, Paper = 0x000000 }
                );
            }

            return new Sheet
            {
                Bitmap = bitmap,
                ToScreen = drawn.ModelToPaper.Then(view.DrawingToScreen),
                Document = document,
                Viewport = drawn,
                Scale = scale,
            };
        }

        private static bool Red(SKColor c) => c.Red >= 64 && c.Green < 32 && c.Blue < 32;

        /// <summary>Whether the pixels round a model point hold red.</summary>
        private static bool InkedAt(Sheet sheet, double x, double y)
        {
            int px = (int)Math.Round(sheet.ToScreen.X(x, y));
            int py = (int)Math.Round(sheet.ToScreen.Y(x, y));

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int qx = px + dx;
                    int qy = py + dy;

                    if (
                        qx >= 0
                        && qy >= 0
                        && qx < sheet.Bitmap.Width
                        && qy < sheet.Bitmap.Height
                        && Red(sheet.Bitmap.GetPixel(qx, qy))
                    )
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>The stretches along a path, from its start, that are inked, read every 0.05 of the sheet's millimetre.</summary>
        private static List<(double From, double To)> InkedRuns(
            Sheet sheet,
            Func<double, (double X, double Y)> at,
            double length
        )
        {
            double step = 0.05 / sheet.Scale;
            var runs = new List<(double From, double To)>();
            double? start = null;

            for (double s = 0.0; s <= length + step / 2.0; s += step)
            {
                (double x, double y) = at(Math.Min(s, length));
                bool ink = InkedAt(sheet, x, y);

                if (ink && start == null)
                {
                    start = s;
                }
                else if (!ink && start != null)
                {
                    runs.Add((start.Value, s - step));
                    start = null;
                }
            }

            if (start != null)
            {
                runs.Add((start.Value, length));
            }

            return runs;
        }

        private static void AssertRuns(
            string label,
            (double From, double To)[] expected,
            List<(double From, double To)> actual,
            Sheet sheet,
            double sheetTolerance = 0.45
        )
        {
            // A stroke is a pixel wide at 6 to the millimetre, and the pixels round a point are read: 0.45 of the sheet's millimetre.
            double tolerance = sheetTolerance / sheet.Scale;
            string shown = string.Join(" ", actual.Select(r => r.From.ToString("0.00") + "-" + r.To.ToString("0.00")));
            Assert.True(expected.Length == actual.Count, label + ": " + shown);

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.True(
                    Math.Abs(expected[i].From - actual[i].From) <= tolerance
                        && Math.Abs(expected[i].To - actual[i].To) <= tolerance,
                    label + " dash " + i + ": " + shown
                );
            }
        }

        private static (double From, double To)[] Runs(string runs) =>
            runs.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(r => r.Split('-'))
                .Select(p =>
                    (
                        double.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture),
                        double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture)
                    )
                )
                .ToArray();

        private static void AssertLine(
            string linetype,
            double length,
            double scale,
            int pslt,
            double ltscale,
            string expected,
            int msltscale = 0
        )
        {
            using (
                Sheet sheet = ThroughAViewport(
                    () => Par2DashPlacementTests.Line(0, 0, length, 0),
                    linetype,
                    scale,
                    pslt,
                    ltscale,
                    20.0,
                    length / 2.0,
                    msltscale
                )
            )
            {
                AssertRuns(
                    $"{linetype} {length} at scale {scale}, PSLTSCALE {pslt}, LTSCALE {ltscale}, MSLTSCALE {msltscale}",
                    Runs(expected),
                    InkedRuns(sheet, s => (s, 0.0), length),
                    sheet
                );
            }
        }

        // PSLTSCALE 1, LTSCALE 1, 2:1 (the pattern, 19.05 on the sheet, is 9.525 on the model): from the AutoCAD plot.
        [Fact]
        public void ADashedLine30Long_InAViewportAtTwoToOneWithPsltscaleOne_HasItsPatternLaidOutAtHalfItsLength()
        {
            AssertLine("DASHED", 30, 2.0, 1, 1.0, "0-3.87 7.04-13.39 16.57-22.92 26.09-30");
        }

        [Fact]
        public void ADashedLine63Point5Long_InAViewportAtTwoToOneWithPsltscaleOne_StartsItsFirstDashAtTheStart()
        {
            // 63.5 is six patterns of 9.525 and a dash (6.35): the first dash starts at 0 and the last ends at the end.
            AssertLine(
                "DASHED",
                63.5,
                2.0,
                1,
                1.0,
                "0-6.35 9.52-15.87 19.05-25.4 28.57-34.92 38.1-44.45 47.62-53.97 57.15-63.5"
            );
        }

        [Fact]
        public void ADashedLine100Long_InAViewportAtTwoToOneWithPsltscaleOne_HasItsFirstDashCut()
        {
            // 100 is ten patterns of 9.525 and 4.75: the pattern starts (4.75 - 6.35) / 2 = 0.8 before the line.
            AssertLine(
                "DASHED",
                100,
                2.0,
                1,
                1.0,
                "0-5.54 8.72-15.07 18.24-24.59 27.77-34.12 37.29-43.64 46.82-53.17 56.34-62.69 65.87-72.22 75.39-81.74 84.92-91.27 94.44-100"
            );
        }

        // PSLTSCALE 1, LTSCALE 1, 1:2 (the pattern is 38.1 on the model): from the AutoCAD plot.
        [Fact]
        public void ADashedLineShorterThanThePatternOfTheViewport_IsDrawnContinuous()
        {
            // 30 is shorter than 38.1: the whole line, though the pattern of the display list (19.05) would cut it into two dashes.
            AssertLine("DASHED", 30, 0.5, 1, 1.0, "0-30");
        }

        [Fact]
        public void ADashedLine47Point6Long_InAViewportAtOneToTwoWithPsltscaleOne_HasItsGapDrawnOnAtTheStart()
        {
            // 47.6 is one pattern of 38.1 and 9.5: the pattern starts (9.5 - 25.4) / 2 = 7.95 before the line; a dash 0 to 17.4,
            // a gap 12.7 and a dash to the end (it ends at 47.55 and the end is 0.05 away: drawn on).
            AssertLine("DASHED", 47.6, 0.5, 1, 1.0, "0-17.4 30.1-47.6");
        }

        // PSLTSCALE 0: the pattern is the model's whatever the scale of the viewport.
        [Theory]
        [InlineData(0.5)]
        [InlineData(2.0)]
        public void ADashedLine100Long_InAViewportWithPsltscaleZero_IsLaidOutAsItIsInModelSpace(double scale)
        {
            AssertLine(
                "DASHED",
                100,
                scale,
                0,
                1.0,
                "0-8.725 15.075-27.775 34.125-46.825 53.175-65.875 72.225-84.925 91.275-100"
            );
        }

        // LTSCALE 10.
        [Fact]
        public void ADashedLine195Long_InAViewportAtTwoToOneWithPsltscaleOneAndLtscaleTen_IsLaidOutAtThePatternOf95()
        {
            // The pattern, 190.5 on the sheet, is 95.25 on the model, its dash 63.5: 195 is two patterns and 4.5; it starts
            // (4.5 - 63.5) / 2 = 29.5 before the line.
            AssertLine("DASHED", 195, 2.0, 1, 10.0, "0-33.99 65.74-129.24 160.99-195");
        }

        [Fact]
        public void ADashedLine100Long_InAViewportAtTwoToOneWithPsltscaleOneAndLtscaleTen_HasItsFirstDashCut()
        {
            AssertLine("DASHED", 100, 2.0, 1, 10.0, "0-34.12 65.87-100");
        }

        [Fact]
        public void ADashedLine195Long_InAViewportWithPsltscaleZeroAndLtscaleTen_IsLaidOutAtThePatternOf190()
        {
            AssertLine("DASHED", 195, 2.0, 0, 10.0, "0-65.74 129.24-195");
            AssertLine("DASHED", 150, 2.0, 0, 10.0, "0-150");
        }

        [Fact]
        public void MsltscaleHasNoSayInAViewport()
        {
            // The AutoCAD plots with MSLTSCALE 1 (and an annotation scale of 1:4 in model space) are those of MSLTSCALE 0.
            AssertLine(
                "DASHED",
                63.5,
                2.0,
                1,
                1.0,
                "0-6.35 9.52-15.87 19.05-25.4 28.57-34.92 38.1-44.45 47.62-53.97 57.15-63.5",
                msltscale: 1
            );
            AssertLine("DASHED", 47.6, 0.5, 1, 1.0, "0-17.4 30.1-47.6", msltscale: 1);
        }

        // A circle: the pattern squeezed to go round a whole number of times.
        [Fact]
        public void ACircleOfRadius15_InAViewportAtTwoToOneWithPsltscaleOne_GoesRoundTenPatterns()
        {
            // 94.25 round is 9.9 patterns of 9.525: 10, each 9.425 with a dash of 6.283, from angle 0.
            using (
                Sheet sheet = ThroughAViewport(
                    () => new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 15.0),
                    "DASHED",
                    2.0,
                    1,
                    1.0,
                    35.0,
                    0.0
                )
            )
            {
                double r = 15.0;
                List<(double From, double To)> runs = InkedRuns(
                    sheet,
                    s => (r * Math.Cos(s / r), r * Math.Sin(s / r)),
                    2.0 * Math.PI * r - 0.5
                );
                AssertRuns(
                    "circle 15 at 2:1",
                    Runs(
                        "0-6.29 9.43-15.72 18.87-25.16 28.3-34.59 37.72-44 47.15-53.43 56.56-62.84 65.97-72.25 75.4-81.68 84.82-91.12"
                    ),
                    runs,
                    sheet
                );
            }
        }

        [Fact]
        public void ACircleOfRadius15_InAViewportAtOneToTwoWithPsltscaleOne_GoesRoundTwoPatterns()
        {
            // 94.25 round is 2.5 patterns of 38.1: 2, each 47.12 with a dash of 31.42.
            using (
                Sheet sheet = ThroughAViewport(
                    () => new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 15.0),
                    "DASHED",
                    0.5,
                    1,
                    1.0,
                    90.0,
                    0.0
                )
            )
            {
                double r = 15.0;
                List<(double From, double To)> runs = InkedRuns(
                    sheet,
                    s => (r * Math.Cos(s / r), r * Math.Sin(s / r)),
                    2.0 * Math.PI * r - 0.5
                );
                AssertRuns("circle 15 at 1:2", Runs("0-31.42 47.12-78.54"), runs, sheet);
            }
        }

        // GAS_LINE: the words follow the layout.
        [Fact]
        public void TheGasTexts_InAViewportAtTwoToOneWithPsltscaleOne_AreSetAtThePlacesOfTheNewLayoutAtHalfTheHeight()
        {
            // 150 long, the pattern 12.065 with GAS 8.89 into it: the pattern starts (5.22 - 6.35) / 2 = 0.565 before the line, so GAS
            // is at 8.89 - 0.565 - 1.27 = 7.055, 19.12 ... (the plot: 7.04, 19.11, 31.17, 43.24, 55.30, 67.37, 79.43, 91.50).
            CadDocument document = Par2DashPlacementTests.Document(1.0, "GAS_LINE");
            DxfLine line = Par2DashPlacementTests.Line(0, 0, 150, 0);
            line.Linetype = "GAS_LINE";
            document.Database.ModelSpace.AppendEntity(line);
            DisplayList2 model = new DisplayBuilder(document.Database, document).Build(
                document.Database.ModelSpace,
                true
            );
            DisplayList2 words = DisplayBuilder.LinetypeTextsOf(model, 0.5, document, false, false);

            Assert.NotNull(words);
            DisplayText2[] texts = words.Items.OfType<DisplayText2>().OrderBy(t => t.X).ToArray();
            Assert.Equal(12, texts.Length);
            Assert.All(texts, t => Assert.Equal("GAS", t.Text));
            Assert.All(texts, t => Assert.False(t.IsLinetypeText));
            Assert.All(texts, t => Assert.Equal(1.27, t.Height, 9));
            Assert.All(texts, t => Assert.Equal(-0.635, t.Y, 9));
            double[] plot = { 7.04, 19.11, 31.17, 43.24, 55.30, 67.37, 79.43, 91.50 };

            for (int i = 0; i < plot.Length; i++)
            {
                Assert.True(Math.Abs(plot[i] - texts[i].X) <= 0.05, "text " + i + " at " + texts[i].X);
            }
        }

        [Fact]
        public void TheGasTexts_InAViewportAtOneToTwoWithPsltscaleOne_AreSetAtTwiceTheHeight()
        {
            // The pattern 48.26 with GAS 35.56 into it: it starts (5.22 - 25.4) / 2 = 10.09 before the line, so GAS is at
            // 35.56 - 10.09 - 5.08 = 20.39 and 68.65 (the plot: 20.36 and 68.62), at a height of 5.08.
            CadDocument document = Par2DashPlacementTests.Document(1.0, "GAS_LINE");
            DxfLine line = Par2DashPlacementTests.Line(0, 0, 150, 0);
            line.Linetype = "GAS_LINE";
            document.Database.ModelSpace.AppendEntity(line);
            DisplayList2 model = new DisplayBuilder(document.Database, document).Build(
                document.Database.ModelSpace,
                true
            );
            DisplayText2[] texts = DisplayBuilder
                .LinetypeTextsOf(model, 2.0, document, false, false)
                .Items.OfType<DisplayText2>()
                .OrderBy(t => t.X)
                .ToArray();

            Assert.Equal(3, texts.Length);
            Assert.All(texts, t => Assert.Equal(5.08, t.Height, 9));
            Assert.True(Math.Abs(20.36 - texts[0].X) <= 0.05, "at " + texts[0].X);
            Assert.True(Math.Abs(68.62 - texts[1].X) <= 0.05, "at " + texts[1].X);
        }

        [Fact]
        public void AGasLineShorterThanThePatternOfTheViewport_HasNoTexts()
        {
            // 20 long is continuous in a viewport at 1:2 (the pattern is 48.26 there).
            CadDocument document = Par2DashPlacementTests.Document(1.0, "GAS_LINE");
            DxfLine line = Par2DashPlacementTests.Line(0, 0, 20, 0);
            line.Linetype = "GAS_LINE";
            document.Database.ModelSpace.AppendEntity(line);
            DisplayList2 model = new DisplayBuilder(document.Database, document).Build(
                document.Database.ModelSpace,
                true
            );

            Assert.Null(DisplayBuilder.LinetypeTextsOf(model, 2.0, document, false, false));
        }

        [Fact]
        public void TheGasTextsOfAViewportAtTwoToOne_AreDrawnWhereTheNewLayoutSetsThem()
        {
            // The texts the list set for its own layout are left out of the viewport; those of the viewport's are drawn: ink above
            // and below a GAS_LINE 100 long that is drawn with its dashes laid out again.
            using (
                Sheet sheet = ThroughAViewport(
                    () => Par2DashPlacementTests.Line(0, 0, 100, 0),
                    "GAS_LINE",
                    2.0,
                    1,
                    1.0,
                    20.0,
                    50.0
                )
            )
            {
                int ink = 0;

                for (double x = 0.0; x <= 100.0; x += 0.1)
                {
                    int px = (int)Math.Round(sheet.ToScreen.X(x, 0.0));
                    int py = (int)Math.Round(sheet.ToScreen.Y(x, 0.0));

                    for (int dy = 6; dy <= 20; dy++)
                    {
                        if (Red(sheet.Bitmap.GetPixel(px, py + dy)) || Red(sheet.Bitmap.GetPixel(px, py - dy)))
                        {
                            ink++;
                            break;
                        }
                    }
                }

                Assert.True(ink > 20, "columns with ink beside the line: " + ink);
            }
        }

        /// <summary>
        /// A viewport that multiplies the patterns by a factor lays each item out along the stretch it belongs to at the length of
        /// the pattern there, which is what model space does with a linetype scale of the same factor: for every kind of entity the
        /// dashes of the viewport (<see cref="DashPlacement.Item"/>) are those of a display list built at that LTSCALE.
        /// </summary>
        [Theory]
        [InlineData(0.5)]
        [InlineData(2.0)]
        [InlineData(0.3)]
        public void EveryKindOfEntity_HasInAViewportTheDashesOfModelSpaceAtTheScaledPattern(double factor)
        {
            var entities = new Dictionary<string, Func<DxfEntity>>
            {
                ["line"] = () => Par2DashPlacementTests.Line(3, 4, 133, 54),
                ["short line"] = () => Par2DashPlacementTests.Line(3, 4, 23, 4),
                ["arc"] = () => new DxfArc(new GeoPoint3(10, 10, 0), 40.0, 0.2, 2.9),
                ["circle"] = () => new DxfCircle(new GeoPoint3(10, 10, 0), GeoVector3.ZAxis, 23.0),
                ["open polyline"] = () =>
                    Par2DashPlacementTests.Polyline(false, true, new double[] { 0, 0, 40, 0, 70, 30, 120, 30 }),
                ["polyline with an arc"] = () =>
                    Par2DashPlacementTests.Polyline(
                        false,
                        true,
                        new double[] { 0, 0, 40, 0, 70, 30, 120, 30 },
                        new[] { 0.0, 0.6, 0.0, 0.0 }
                    ),
                ["closed polyline"] = () =>
                    Par2DashPlacementTests.Polyline(true, true, new double[] { 0, 0, 60, 0, 60, 33, 0, 33 }),
                ["closed polyline with an arc"] = () =>
                    Par2DashPlacementTests.Polyline(
                        true,
                        true,
                        new double[] { 0, 0, 60, 0, 60, 33, 0, 33 },
                        new[] { 0.0, 0.5, 0.0, 0.0 }
                    ),
                ["polyline per segment"] = () =>
                    Par2DashPlacementTests.Polyline(false, false, new double[] { 0, 0, 55, 0, 55, 47, 120, 90 }),
                ["closed polyline per segment"] = () =>
                    Par2DashPlacementTests.Polyline(true, false, new double[] { 0, 0, 55, 0, 55, 47, 0, 47 }),
            };

            foreach (KeyValuePair<string, Func<DxfEntity>> pair in entities)
            {
                DisplayList2 viewport = Par2DashPlacementTests.Drawn(pair.Value(), "DASHED", 1.0);
                DisplayList2 model = Par2DashPlacementTests.Drawn(pair.Value(), "DASHED", factor);
                DisplayItem2[] seen = viewport.Items.Where(i => i is DisplayPolyline2 || i is DisplayArc2).ToArray();
                DisplayItem2[] expected = model.Items.Where(i => i is DisplayPolyline2 || i is DisplayArc2).ToArray();
                Assert.True(
                    seen.Length == expected.Length,
                    pair.Key + ": " + seen.Length + " items, " + expected.Length
                );

                for (int i = 0; i < seen.Length; i++)
                {
                    DisplayStyle style = seen[i].Style;
                    Assert.NotNull(style.Span);
                    double length = Par2DashPlacementTests.LengthOf(seen[i]);
                    DashItemLayout layout = DashPlacement.Item(
                        style.ViewportDashes,
                        style.Span.Closed,
                        double.IsNaN(style.Span.Total) ? length : style.Span.Total,
                        style.Span.Along,
                        double.IsNaN(style.Span.Origin) ? DashPlacement.FirstSegmentOf(seen[i], -1) : style.Span.Origin,
                        length,
                        factor,
                        Tol
                    );

                    // What the viewport draws the item with: no dashes, or the pattern at its length, as the renderer sets it.
                    if (layout.Continuous)
                    {
                        seen[i].Restyle(new DisplayStyle(style.Rgb, style.LineWeight, null));
                    }
                    else
                    {
                        double[] dashes = style.ViewportDashes.Select(d => d * factor * layout.Scale).ToArray();
                        seen[i]
                            .Restyle(
                                new DisplayStyle(
                                    style.Rgb,
                                    style.LineWeight,
                                    dashes,
                                    DashPlacement.Settle(layout.Phase, DashPlacement.PeriodOf(dashes)),
                                    layout.ExtendStart,
                                    layout.ExtendEnd
                                )
                            );
                    }
                }

                // Compared item by item, as the items are in the same order and of the same lengths.
                Assert.True(
                    ItemsAgree(seen, expected, factor, out string why),
                    pair.Key + " at a factor of " + factor + ": " + why
                );
            }
        }

        private static bool ItemsAgree(DisplayItem2[] seen, DisplayItem2[] expected, double factor, out string why)
        {
            why = null;

            for (int i = 0; i < seen.Length; i++)
            {
                List<(double From, double To)> a = Par2DashPlacementTests.RunsOf(seen[i]);
                List<(double From, double To)> b = Par2DashPlacementTests.RunsOf(expected[i]);

                // An item of a pattern that is continuous in the viewport has a style without dashes in the display list.
                if (seen[i].Style.Dashes == null || expected[i].Style.Dashes == null)
                {
                    double length = Par2DashPlacementTests.LengthOf(seen[i]);

                    if ((seen[i].Style.Dashes == null) != (expected[i].Style.Dashes == null))
                    {
                        why = "item " + i + " of " + length.ToString("0.00") + " is continuous in only one";
                        return false;
                    }

                    continue;
                }

                if (a.Count != b.Count)
                {
                    why =
                        "item "
                        + i
                        + ": "
                        + string.Join(" ", a.Select(r => r.From.ToString("0.000") + "-" + r.To.ToString("0.000")))
                        + " against "
                        + string.Join(" ", b.Select(r => r.From.ToString("0.000") + "-" + r.To.ToString("0.000")));
                    return false;
                }

                for (int k = 0; k < a.Count; k++)
                {
                    if (Math.Abs(a[k].From - b[k].From) > 0.02 || Math.Abs(a[k].To - b[k].To) > 0.02)
                    {
                        why =
                            "item "
                            + i
                            + ": "
                            + string.Join(" ", a.Select(r => r.From.ToString("0.000") + "-" + r.To.ToString("0.000")))
                            + " against "
                            + string.Join(" ", b.Select(r => r.From.ToString("0.000") + "-" + r.To.ToString("0.000")));
                        return false;
                    }
                }
            }

            return true;
        }
    }
}
