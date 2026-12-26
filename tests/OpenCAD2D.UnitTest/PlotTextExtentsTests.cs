using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The area that Extents takes for a drawing whose outermost objects are texts, against AutoCAD 2021: EXTMIN and EXTMAX
    /// of accoreconsole for one TEXT or MTEXT alone, 10 high at (100, 100). -PLOT of Extents fitted to the paper plots that
    /// very box. A TrueType text takes its font's cell (Arial: 2.960 below the baseline, 12.647 above) along its advances.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // Sets the canvas's measure, which other tests read as none.
    public sealed class PlotTextExtentsTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;

        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTextInk.CanvasEm = _em;
        }

        private const string Words = "AgWMWq jyf_|";

        // AutoCAD rounds to six places; a canvas's own advances differ from the file's by less than this.
        private const double Slack = 0.02;

        private static CadDocument Drawing(string font, params DxfEntity[] entities)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Under test", FileName = font });

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);

                if (entity is DxfMText mtext)
                {
                    mtext.TextStyleName = "Under test";
                }
                else if (entity is DxfDBText text)
                {
                    text.TextStyleName = "Under test";
                }
            }

            CadDocument document = CadDocument.From(database, "text.dxf");
            CadRender.Prepare(document);
            document.Regen();
            return document;
        }

        private static DxfDBText Text(string words, double degrees = 0.0, double oblique = 0.0) =>
            new DxfDBText
            {
                Position = new GeoPoint3(100, 100, 0),
                Height = 10.0,
                TextString = words,
                Rotation = degrees * Math.PI / 180.0,
                Oblique = oblique * Math.PI / 180.0,
            };

        private static DisplayBox Plotted(CadDocument document) =>
            CadPlotPage
                .Compute(
                    document,
                    document.ModelSpace,
                    new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true },
                    DisplayBox.Empty
                )
                .Area;

        private static void Same(DisplayBox box, double minX, double minY, double maxX, double maxY)
        {
            string found = $"{box.MinX:F4} {box.MinY:F4} {box.MaxX:F4} {box.MaxY:F4}";
            Assert.True(
                Math.Abs(box.MinX - minX) < Slack
                    && Math.Abs(box.MinY - minY) < Slack
                    && Math.Abs(box.MaxX - maxX) < Slack
                    && Math.Abs(box.MaxY - maxY) < Slack,
                $"expected {minX} {minY} {maxX} {maxY}, found {found}"
            );
        }

        [Theory]
        [InlineData(Words, 0, 0, 99.9795, 97.0396, 192.1146, 112.6467)]
        [InlineData("illil.", 0, 0, 100.0, 97.0396, 119.3997, 112.6467)]
        [InlineData("jjj", 0, 0, 99.3588, 97.0396, 109.3111, 112.6467)]
        [InlineData(Words, 30, 0, 93.6589, 97.4260, 181.2538, 157.0096)]
        [InlineData("AgTf", 0, 30, 98.2703, 97.0396, 137.2879, 112.6467)]
        [InlineData("TTT", 0, 45, 97.0396, 97.0396, 138.2469, 112.6467)]
        public void ATrueTypeTextAloneIsPlottedInAutoCadsExtents(
            string words,
            double degrees,
            double oblique,
            double minX,
            double minY,
            double maxX,
            double maxY
        )
        {
            CadDocument document = Drawing("arial.ttf", Text(words, degrees, oblique));

            Same(Plotted(document), minX, minY, maxX, maxY);
        }

        [Theory]
        [InlineData(DxfTextHorizontalMode.TextCenter, 53.9325, 146.0675)]
        [InlineData(DxfTextHorizontalMode.TextRight, 7.8649, 100.0)]
        public void AJustifiedTextIsPlottedAboutItsPoint(DxfTextHorizontalMode mode, double minX, double maxX)
        {
            DxfDBText text = Text(Words);
            text.HorizontalMode = mode;
            text.AlignmentPoint = new GeoPoint3(100, 100, 0);
            CadDocument document = Drawing("arial.ttf", text);

            Same(Plotted(document), minX, 97.0396, maxX, 112.6467);
        }

        [Fact]
        public void AnMTextWiderThanItsWordsIsPlottedByItsWords()
        {
            var text = new DxfMText
            {
                Location = new GeoPoint3(100, 100, 0),
                TextHeight = 10.0,
                Width = 300.0,
                Contents = "Ag WW",
            };
            CadDocument document = Drawing("arial.ttf", text);

            Same(Plotted(document), 99.9795, 87.0396, 147.3397, 102.6467);
        }

        [Fact]
        public void AnAttributeDefinitionIsPlottedByItsTagsLetters()
        {
            var tag = new DxfAttributeDefinition(new GeoPoint3(100, 100, 0), "", "IIIIII", "", null) { Height = 10.0 };
            var text = Text("IIIIII");
            CadDocument ofTag = Drawing("arial.ttf", tag);
            CadDocument ofText = Drawing("arial.ttf", text);

            DisplayBox expected = Plotted(ofText);
            Same(Plotted(ofTag), expected.MinX, expected.MinY, expected.MaxX, expected.MaxY);
            Assert.True(expected.Width < 30.0, $"{expected.Width}");
        }

        [Fact]
        public void ZoomExtentsWritesTheSameBoxToExtMinAndExtMax()
        {
            CadDocument document = Drawing("arial.ttf", Text(Words));
            var editor = new CadEditor(new CadCommandSession(document));

            editor.ZoomExtents();

            GeoPoint3 min = document.Database.Extmin;
            GeoPoint3 max = document.Database.Extmax;
            Same(new DisplayBox(min.X, min.Y, max.X, max.Y), 99.9795, 97.0396, 192.1146, 112.6467);
        }

        [Fact]
        public void WmfOutAndSvgOutPagesHoldTheTextsBox()
        {
            CadDocument document = Drawing("arial.ttf", Text(Words));

            CadVectorPicture picture = CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty);

            Same(picture.Box, 99.9795, 97.0396, 192.1146, 112.6467);
        }

        [Fact]
        public void TextsInsideTheOtherGeometryLeaveThePlotAsItWas()
        {
            DxfEntity[] Frame() =>
                new DxfEntity[]
                {
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(400, 0, 0)),
                    new DxfLine(new GeoPoint3(400, 0, 0), new GeoPoint3(400, 300, 0)),
                };
            var settings = new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true };
            CadDocument bare = Drawing("arial.ttf", Frame());
            CadDocument written = Drawing("arial.ttf", Frame().Concat(new[] { Text(Words) }).ToArray());

            CadPlotPage without = CadPlotPage.Compute(bare, bare.ModelSpace, settings, DisplayBox.Empty);
            CadPlotPage with = CadPlotPage.Compute(written, written.ModelSpace, settings, DisplayBox.Empty);

            Assert.Equal(without.Area, with.Area);
            Assert.Equal(without.Scale, with.Scale);
            Assert.Equal(without.DrawingToSheet, with.DrawingToSheet);
        }

        /// <summary>
        /// The picture of a fitted plot of one text has all of its letters: the ink is as wide against its height as AutoCAD's
        /// textbox of the words (90.860 by 13.110), which a letter cut off at a side would make narrower.
        /// </summary>
        [Fact]
        public void APlottedPictureOfOneTextHasAllItsLetters()
        {
            CadDocument document = Drawing("arial.ttf", Text(Words));
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Extents,
                FitToPaper = true,
                Centered = true,
                DeviceName = CadPlotSettings.PngDevice,
                Paper = CadPaper.Pixels(1200, 800),
            };
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");

            try
            {
                CadRasterWriter.WritePlot(path, document, document.ModelSpace, settings, DisplayBox.Empty);

                using (SKBitmap bitmap = SKBitmap.Decode(path))
                {
                    int left = bitmap.Width;
                    int right = -1;
                    int top = bitmap.Height;
                    int bottom = -1;

                    for (int y = 0; y < bitmap.Height; y++)
                    {
                        for (int x = 0; x < bitmap.Width; x++)
                        {
                            if (bitmap.GetPixel(x, y).Red < 160)
                            {
                                left = Math.Min(left, x);
                                right = Math.Max(right, x);
                                top = Math.Min(top, y);
                                bottom = Math.Max(bottom, y);
                            }
                        }
                    }

                    double ratio = (right - left + 1.0) / (bottom - top + 1.0);
                    Assert.True(
                        Math.Abs(ratio - (90.860 / 13.110)) < 0.1,
                        $"ink {left}..{right} x {top}..{bottom} of {bitmap.Width} x {bitmap.Height}, ratio {ratio:F3}"
                    );
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// The plotted area of an SHX text is the box of its strokes, level, turned and leaned, as EXTMIN and EXTMAX of
        /// AutoCAD 2021 are: no room for the advance after the last letter, nor under a baseline nothing reaches below.
        /// </summary>
        [Theory]
        [InlineData(0, 0)]
        [InlineData(30, 0)]
        [InlineData(0, 30)]
        public void AnShxTextIsPlottedByItsStrokes(double degrees, double oblique)
        {
            CadDocument document = Drawing(CadFonts.BuiltInName, Text(Words, degrees, oblique));
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, f => f == "Arial");

            DisplayBox area = Plotted(document);
            DisplayText2 shown = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();

            Assert.NotEmpty(shown.Strokes);
            DisplayBox strokes = DisplayBox.Empty;

            foreach (double[] stroke in shown.Strokes)
            {
                for (int i = 0; i + 1 < stroke.Length; i += 2)
                {
                    strokes = strokes.Add(stroke[i], stroke[i + 1]);
                }
            }

            Assert.Equal(strokes, area);
        }

        /// <summary>A drawing of "Label 0 AgWq" on layer 0 and a line on layer L1, inside the text's box.</summary>
        private static CadDocument WithALayer(int fillers = 0)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Under test", FileName = "arial.ttf" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1" });
            var text = Text("Label 0 AgWq");
            database.ModelSpace.AppendEntity(text);
            text.TextStyleName = "Under test";

            for (int i = 0; i <= fillers; i++)
            {
                var line = new DxfLine(new GeoPoint3(110, 101, 0), new GeoPoint3(120, 102, 0)) { Layer = "0" };
                database.ModelSpace.AppendEntity(line);
                line.Layer = i == 0 ? "L1" : "0";
            }

            CadDocument document = CadDocument.From(database, "layers.dxf");
            CadRender.Prepare(document);
            document.Regen();
            return document;
        }

        private static DisplayBox ExtentsOf(CadDocument document) =>
            document.GetDisplay(document.ModelSpace).ExtentsBounds;

        /// <summary>
        /// A display list made from an older one (a layer switched, an object drawn) knows it holds texts, as one built from
        /// the start does.
        /// </summary>
        [Fact]
        public void TheExtentsOfAListPatchedFromAnotherAreThoseOfAListBuiltAnew()
        {
            CadDocument document = WithALayer();
            var session = new CadCommandSession(document);
            DisplayBox first = ExtentsOf(document);
            Same(first, 100.0, 97.0396, 187.76, 112.6467);
            string[][] steps =
            {
                new[] { "-LAYER", "OFF", "L1", "" },
                new[] { "-LAYER", "ON", "L1", "" },
                new[] { "-LAYER", "FREEZE", "L1", "" },
                new[] { "-LAYER", "THAW", "L1", "" },
                new[] { "U" },
                new[] { "LINE", "110,100", "115,105", "" },
                new[] { "-LAYER", "OFF", "L1", "" },
            };

            foreach (string[] step in steps)
            {
                foreach (string input in step)
                {
                    session.Feed(input);
                }

                DisplayBox patched = ExtentsOf(document);
                DisplayBox guess = document.GetDisplay(document.ModelSpace).Bounds;
                Assert.True(
                    Math.Abs(patched.MinY - first.MinY) < Slack && Math.Abs(patched.MaxX - first.MaxX) < Slack,
                    $"after {string.Join(" ", step)}: {patched.MinX} {patched.MinY} {patched.MaxX} {patched.MaxY} (guess {guess.MaxX})"
                );
            }

            DisplayBox last = ExtentsOf(document);
            document.Regen();
            Assert.Equal(ExtentsOf(document), last);
        }

        /// <summary>The same for a list long enough (over 131 072 runs) to be patched on several threads.</summary>
        [Fact]
        public void ALongListPatchedKeepsTheExtentsOfItsTexts()
        {
            CadDocument document = WithALayer(140_000);
            var session = new CadCommandSession(document);
            DisplayBox first = ExtentsOf(document);

            foreach (string input in new[] { "-LAYER", "OFF", "L1", "" })
            {
                session.Feed(input);
            }

            Same(ExtentsOf(document), first.MinX, first.MinY, first.MaxX, first.MaxY);
        }

        private static (int Left, int Right, int Top, int Bottom, int Width) Ink(string path, bool dark)
        {
            using (SKBitmap bitmap = SKBitmap.Decode(path))
            {
                int left = bitmap.Width;
                int right = -1;
                int top = bitmap.Height;
                int bottom = -1;

                for (int y = 0; y < bitmap.Height; y++)
                {
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        if (dark ? bitmap.GetPixel(x, y).Red < 160 : bitmap.GetPixel(x, y).Red > 100)
                        {
                            left = Math.Min(left, x);
                            right = Math.Max(right, x);
                            top = Math.Min(top, y);
                            bottom = Math.Max(bottom, y);
                        }
                    }
                }

                return (left, right, top, bottom, bitmap.Width);
            }
        }

        // Faces with no diameter sign of their own and no font linked to them that has one. Tahoma has such a link
        // (ALetterTakenFromALinkedFontIsDrawnAsWideAsItIsMeasured).
        public static IEnumerable<object[]> Faces() =>
            new[] { "arial.ttf", "times.ttf", "calibri.ttf" }.Select(f => new object[] { f });

        /// <summary>
        /// %%c is measured as the face's U+00D8 where the face has no U+2205, as AutoCAD 2021 draws it, so it is drawn as
        /// that too: the canvas is as wide as the measure.
        /// </summary>
        [Theory]
        [MemberData(nameof(Faces))]
        public void TheDiameterSignIsDrawnAsWideAsItIsMeasured(string font)
        {
            CadDocument document = Drawing(font, Text("%%c%%c%%c40"));
            CadDocument plain = Drawing(font, Text("\u00D8\u00D8\u00D840"));

            DisplayText2 shown = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();
            double drawn = CadTrueTypeFonts.MeasureWidth(shown.FontName, false, false, shown.Text);
            double expected = CadTrueTypeFonts.MeasureWidth(shown.FontName, false, false, "\u00D8\u00D8\u00D840");

            Assert.Equal(expected, drawn, 6);
            Same(Plotted(document), Plotted(plain).MinX, Plotted(plain).MinY, Plotted(plain).MaxX, Plotted(plain).MaxY);
        }

        /// <summary>The last figure of "%%c%%c%%c40" is on the picture of a fitted plot, not cut off at its edge.</summary>
        [Theory]
        [MemberData(nameof(Faces))]
        public void APlottedPictureOfDiametersIsThePictureOfTheirSlashedOs(string font)
        {
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Extents,
                FitToPaper = true,
                Centered = true,
                DeviceName = CadPlotSettings.PngDevice,
                Paper = CadPaper.Pixels(1200, 800),
            };
            string one = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
            string other = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");

            try
            {
                CadDocument document = Drawing(font, Text("%%c%%c%%c40"));
                CadDocument plain = Drawing(font, Text("\u00D8\u00D8\u00D840"));
                CadRasterWriter.WritePlot(one, document, document.ModelSpace, settings, DisplayBox.Empty);
                CadRasterWriter.WritePlot(other, plain, plain.ModelSpace, settings, DisplayBox.Empty);

                Assert.Equal(Ink(other, true), Ink(one, true));
            }
            finally
            {
                File.Delete(one);
                File.Delete(other);
            }
        }

        // Tahoma has no diameter sign: a TEXT draws that of MS UI Gothic, which Windows links to it. AutoCAD 2021's textbox
        // of "%%c%%c%%c40" 100 high is (0, -2.0819) to (350.9066, 102.0148), and of "%%c%%c%%c" 206.313 wide (probe l2/ac/f6).
        // The extents run to the last figure's advance, 356.48.
        [Fact]
        public void ALetterTakenFromALinkedFontIsDrawnAsWideAsItIsMeasured()
        {
            CadDocument document = Drawing("tahoma.ttf", Text("%%c%%c%%c40"));

            DisplayBox plotted = Plotted(document);
            Assert.InRange(plotted.MaxX, 135.63, 135.67);

            DisplayText2 words = Assert.Single(document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>());

            using (var renderer = new SkiaCanvasRenderer())
            {
                double[] x = renderer
                    .LetterRings(words, new CanvasOptions())
                    .SelectMany(r => r.Where((v, i) => i % 2 == 0))
                    .ToArray();
                Assert.InRange(x.Max(), 135.07, 135.11);
            }

            double[] outlines = CadTextOutlines
                .Contours(words)
                .SelectMany(r => r.Where((v, i) => i % 2 == 0))
                .ToArray();
            Assert.InRange(outlines.Max(), 135.07, 135.11);
        }

        /// <summary>PNGOUT with no window writes the extents: every letter of one text, as wide against its height as AutoCAD's textbox.</summary>
        [Fact]
        public void PngOutWithNoWindowHoldsEveryLetter()
        {
            CadDocument document = Drawing("arial.ttf", Text(Words));
            var session = new CadCommandSession(document);
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "IMAGEOUT")
                {
                    CadRasterWriter.Write(document, e.Image);
                    e.Handled = true;
                }
            };

            try
            {
                foreach (string input in new[] { "FILEDIA", "0", "PNGOUT", path, "" })
                {
                    session.Feed(input);
                }

                var ink = Ink(path, false);
                double ratio = (ink.Right - ink.Left + 1.0) / (ink.Bottom - ink.Top + 1.0);
                Assert.True(
                    Math.Abs(ratio - (90.860 / 13.110)) < 0.1,
                    $"ink {ink.Left}..{ink.Right} x {ink.Top}..{ink.Bottom} of {ink.Width}, ratio {ratio:F3}"
                );
            }
            finally
            {
                File.Delete(path);
            }
        }

        // The picture draws Tahoma's %%c in MS UI Gothic too: the ink is as wide against its height as AutoCAD 2021's textbox
        // of "%%c%%c%%c40" 100 high, 350.9066 by 104.0967 (probe l2/ac/f6); with a slashed O of Tahoma's it is 4.2.
        [Fact]
        public void PngOutDrawsTheLinkedDiameterSignOfTahoma()
        {
            CadDocument document = Drawing("tahoma.ttf", Text("%%c%%c%%c40"));
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");

            try
            {
                var session = new CadCommandSession(document);
                session.UiRequested += (sender, e) =>
                {
                    if (e.Name == "IMAGEOUT")
                    {
                        CadRasterWriter.Write(document, e.Image);
                        e.Handled = true;
                    }
                };

                foreach (string input in new[] { "FILEDIA", "0", "PNGOUT", path, "" })
                {
                    session.Feed(input);
                }

                var ink = Ink(path, false);
                double ratio = (ink.Right - ink.Left + 1.0) / (ink.Bottom - ink.Top + 1.0);
                Assert.True(
                    Math.Abs(ratio - (350.9066 / 104.0967)) < 0.05,
                    $"ink {ink.Left}..{ink.Right} x {ink.Top}..{ink.Bottom} of {ink.Width}, ratio {ratio:F3}"
                );
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void StatusGivesTheExtentsOfTheTextsLetters()
        {
            CadDocument document = Drawing("arial.ttf", Text(Words));
            var session = new CadCommandSession(document);

            session.Feed("STATUS");

            string uses = string.Join("\n", session.History);
            Assert.Contains("99.9795", uses);
            Assert.Contains("192.1146", uses);
        }

        /// <summary>An SHX run of spaces alone takes no room: {\C1;     }Ag begins where its A does.</summary>
        [Fact]
        public void ARunOfSpacesOfAnShxFontTakesNoRoom()
        {
            var text = new DxfMText
            {
                Location = new GeoPoint3(100, 100, 0),
                TextHeight = 10.0,
                Contents = "{\\C1;     }Ag",
            };
            CadDocument document = Drawing(CadFonts.BuiltInName, text);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, f => f == "Arial");

            DisplayBox area = Plotted(document);

            Assert.True(area.MinX > 120.0, $"{area.MinX}");
        }

        /// <summary>SVGOUT writes the diameter sign as the letter drawn, and TXTEXP's outlines are that letter's.</summary>
        [Fact]
        public void TheDiameterSignIsWrittenAndOutlinedAsTheSlashedO()
        {
            CadDocument document = Drawing("arial.ttf", Text("%%c40"));
            CadDocument plain = Drawing("arial.ttf", Text("\u00D840"));

            byte[] written = CadSvgWriter.Write(
                CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty)
            );
            DisplayText2 shown = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();
            DisplayText2 slashed = plain.GetDisplay(plain.ModelSpace).Items.OfType<DisplayText2>().Single();

            Assert.Contains(">\u00D840</text>", System.Text.Encoding.UTF8.GetString(written));
            Assert.Equal(CadTextOutlines.Contours(slashed), CadTextOutlines.Contours(shown));
        }
    }
}
