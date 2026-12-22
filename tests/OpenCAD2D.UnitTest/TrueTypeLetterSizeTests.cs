using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A theory of fonts Windows brings, skipped with the reason where the machine has not every
    /// one.</summary>
    internal sealed class InstalledFontTheoryAttribute : TheoryAttribute
    {
        public InstalledFontTheoryAttribute(params string[] families) => Skip = InstalledFonts.Missing(families);
    }

    /// <summary>A fact of fonts Windows brings, skipped with the reason where the machine has not every one.</summary>
    internal sealed class InstalledFontFactAttribute : FactAttribute
    {
        public InstalledFontFactAttribute(params string[] families) => Skip = InstalledFonts.Missing(families);
    }

    internal static class InstalledFonts
    {
        /// <summary>Why a test of these families is skipped; null where the machine has them all.</summary>
        public static string Missing(string[] families)
        {
            string[] missing = families
                .Where(f => !CadTrueTypeFonts.Families.Contains(f, StringComparer.OrdinalIgnoreCase))
                .ToArray();
            return missing.Length == 0 ? null : "This computer has no font " + string.Join(", ", missing) + ".";
        }
    }

    /// <summary>
    /// The size TrueType letters are drawn at, against AutoCAD 2021: a text's height is the top of the capital A of the
    /// font's file, whatever the font. The numbers are read out of AutoCAD's plot (DWG To PDF, 1:1, 2400 dpi) of texts
    /// 10 high.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // Sets the canvas's measure, which other tests read as none.
    public class TrueTypeLetterSizeTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;

        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTextInk.CanvasEm = _em;
        }

        private static DisplayText2 Text(
            string value,
            string font,
            double height,
            bool bold = false,
            bool italic = false,
            int horizontal = 0
        ) =>
            new DisplayText2(value, 0.0, 0.0, height, 0.0, 1.0, horizontal, 0, null, null, null, font, 0.0)
            {
                IsBold = bold,
                IsItalic = italic,
            };

        /// <summary>The ink of a text 10 high as the canvas sets it, taken 100 times as large so that hinting does not
        /// round it.</summary>
        private static (double Left, double Right, double Bottom, double Top) Ink(
            string value,
            string font,
            bool bold = false,
            bool italic = false,
            string drawingFont = "Arial"
        )
        {
            using (var renderer = new SkiaCanvasRenderer())
            {
                double left = double.MaxValue;
                double right = double.MinValue;
                double bottom = double.MaxValue;
                double top = double.MinValue;

                foreach (
                    double[] ring in renderer.LetterRings(
                        Text(value, font, 1000.0, bold, italic),
                        new CanvasOptions { FontName = drawingFont }
                    )
                )
                {
                    for (int i = 0; i + 1 < ring.Length; i += 2)
                    {
                        left = Math.Min(left, ring[i]);
                        right = Math.Max(right, ring[i]);
                        bottom = Math.Min(bottom, ring[i + 1]);
                        top = Math.Max(top, ring[i + 1]);
                    }
                }

                return (left / 100.0, right / 100.0, bottom / 100.0, top / 100.0);
            }
        }

        [Theory]
        [InlineData("arial.ttf", "A", 10.00)]
        [InlineData("arial.ttf", "H", 10.00)]
        [InlineData("times.ttf", "A", 10.00)]
        [InlineData("times.ttf", "H", 9.78)]
        [InlineData("calibri.ttf", "A", 10.04)]
        [InlineData("cour.ttf", "A", 10.00)]
        [InlineData("tahoma.ttf", "A", 10.01)]
        [InlineData("Times New Roman", "A", 10.00)]
        public void ATextsHeightIsTheTopOfTheFontsCapitalA(string font, string letter, double autoCad)
        {
            (double _, double _, double bottom, double top) = Ink(letter, font);

            Assert.InRange(top - bottom, autoCad - 0.03, autoCad + 0.03);
        }

        [Theory]
        [InlineData("arial.ttf", false, false, 95.27)]
        [InlineData("times.ttf", false, false, 91.91)]
        [InlineData("cour.ttf", false, false, 133.66)]
        [InlineData("verdana.ttf", false, false, 104.06)]
        [InlineData("segoeui.ttf", false, false, 95.71)]
        public void AWordIsAsWideAsAutoCadPlotsIt(string font, bool bold, bool italic, double autoCad)
        {
            (double left, double right, double _, double _) = Ink("Handgloves100", font, bold, italic);

            Assert.InRange(right - left, autoCad - 0.1, autoCad + 0.1);
        }

        [Theory]
        [InlineData("timesbd.ttf", true, false, 51.13)]
        [InlineData("timesi.ttf", false, true, 49.01)]
        [InlineData("courbd.ttf", true, false, 59.79)]
        public void ABoldOrItalicFaceTakesItsOwnCapitalA(string font, bool bold, bool italic, double autoCad)
        {
            (double left, double right, double _, double _) = Ink("AHxg10", font, bold, italic);

            Assert.InRange(right - left, autoCad - 0.1, autoCad + 0.1);
        }

        [Theory]
        [InlineData("arial.ttf", 95.27)]
        [InlineData("times.ttf", 91.91)]
        [InlineData("cour.ttf", 133.66)]
        public void TheCanvasesMeasureIsTheFilesOwnSoNothingIsCorrectedTwice(string font, double autoCad)
        {
            CadTrueTypeFonts.MeasureWidth = SkiaCanvasRenderer.MeasureWidth;
            CadTextInk ink = CadTextInk.Of(new CadFontFace(font, null, null, null), false, false);
            double advances = 0.0;
            int at = 0;

            while (at < "Handgloves100".Length)
            {
                advances += ink.Next("Handgloves100", ref at).Advance;
            }

            // The advances are a little over the ink: the bearings of the first and the last letter.
            Assert.InRange(
                10.0 * SkiaCanvasRenderer.MeasureWidth(font, false, false, "Handgloves100"),
                autoCad,
                autoCad + 3.0
            );
            Assert.InRange(ink.DrawFactor, 0.995, 1.005);
            Assert.InRange(
                SkiaCanvasRenderer.MeasureWidth(font, false, false, "Handgloves100") / advances,
                0.995,
                1.005
            );
        }

        [Theory]
        [InlineData("NoSuchFontOfThisMachine")]
        [InlineData("nosuchfont.ttf")]
        public void AFontTheMachineHasNotIsDrawnInArialAtArialsSize(string font)
        {
            (double _, double _, double bottom, double top) = Ink("A", font);

            Assert.InRange(top - bottom, 9.97, 10.03);
        }

        [Fact]
        public void AnShxFontDrawnInTheCanvasesFontKeepsTheSizeItHad()
        {
            // Drawn in Arial at a height over 0.72 of an em: 1466 / 2048 / 0.72 of the height.
            (double _, double _, double bottom, double top) = Ink("A", "txt.shx");

            Assert.InRange(top - bottom, 9.93, 9.96);
        }

        [Fact]
        public void TheCanvasFillsATextAsHighAsItsOutlines()
        {
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Face", FileName = "cour.ttf" });
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "A",
                    Height = 10.0,
                    Position = new GeoPoint3(5, 5, 0),
                    TextStyleName = "Face",
                }
            );
            CadDocument document = CadDocument.From(database);

            // 50 pixels a millimetre: the A is 500 pixels high, where a height over 0.72 of an em drew 397.
            CadRenderImage image = CadRender.Draw(
                document,
                new CadRenderOptions
                {
                    Box = new DisplayBox(0.0, 0.0, 20.0, 20.0),
                    Width = 1000,
                    Height = 1000,
                    EveryTextInLetters = true,
                }
            );
            var rows = new List<int>();

            for (int y = 0; y < image.Height; y++)
            {
                for (int x = 0; x < image.Width; x++)
                {
                    if (image.Rgb[3 * (y * image.Width + x)] > 127)
                    {
                        rows.Add(y);
                        break;
                    }
                }
            }

            Assert.InRange(rows.Count, 498, 502);
        }

        [Fact]
        public void TheVectorWritersEmIsTheFontsOwn()
        {
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Face", FileName = "times.ttf" });
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "one",
                    Height = 10.0,
                    TextStyleName = "Face",
                }
            );
            CadDocument document = CadDocument.From(database);

            CadVectorPicture picture = CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty);

            // Times New Roman's A reaches 1387 of its em's 2048 units up.
            CadVectorText text = Assert.IsType<CadVectorText>(Assert.Single(picture.Items));
            Assert.Equal(10.0 * 2048.0 / 1387.0, text.Em, 6);
        }

        // The families only their files name (MatchFamily gives no face for them) and the files of their regular faces.
        [InstalledFontTheory("Calibri Light", "Franklin Gothic Medium", "Segoe UI Light")]
        [InlineData("Calibri Light", "calibril.ttf")]
        [InlineData("Franklin Gothic Medium", "framd.ttf")]
        [InlineData("Segoe UI Light", "segoeuil.ttf")]
        public void AFamilyOnlyItsFileNamesIsDrawnInItsOwnFace(string family, string file)
        {
            (double _, double capRight, double bottom, double top) = Ink("A", family);
            Assert.InRange(top - bottom, 9.95, 10.05);

            (double left, double right, double _, double _) = Ink("Handgloves100", family);
            (double fileLeft, double fileRight, double _, double _) = Ink("Handgloves100", file);
            Assert.Equal(fileRight - fileLeft, right - left, 2);
            Assert.Equal(
                SkiaCanvasRenderer.MeasureWidth(file, false, false, "Handgloves100"),
                SkiaCanvasRenderer.MeasureWidth(family, false, false, "Handgloves100"),
                4
            );
        }

        [InstalledFontFact("Courier New")]
        public void AFontTheMachineHasNotIsSizedByTheDrawingFontItIsDrawnIn()
        {
            (double _, double _, double bottom, double top) = Ink(
                "A",
                "NoSuchFontOfThisMachine",
                drawingFont: "Courier New"
            );

            Assert.InRange(top - bottom, 9.95, 10.05);
        }

        [InstalledFontFact("MS PGothic")]
        public void CoresEmIsTheCanvasesForAFontWhoseFileCoreDoesNotRead()
        {
            // MS PGothic is a later face of msgothic.ttc: the canvas reads its A off the face, 1.4545 heights to the
            // em.
            CadRender.Prepare(CadDocument.From(CadTemplate.CreateMetric()));
            double canvas = SkiaCanvasRenderer.EmPerHeightOf(
                SkiaCanvasRenderer.DrawnFace("MS PGothic", "Arial", false, false),
                "MS PGothic"
            );

            Assert.NotEqual(CadTextInk.UnreadEmPerHeight, canvas, 3);
            Assert.Equal(canvas, CadTextInk.EmPerHeight("MS PGothic", false, false), 6);
        }

        [InstalledFontFact("MS PGothic")]
        public void TheVectorPicturesSecondRunStartsWhereTheFirstOnesLettersEnd()
        {
            var database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(
                new DxfMText
                {
                    Contents = @"{\fMS PGothic|b0|i0;Handgloves{\C1;Handgloves}}",
                    TextHeight = 10.0,
                    Attachment = DxfAttachmentPoint.TopLeft,
                }
            );
            CadDocument document = CadDocument.From(database);
            CadRender.Prepare(document);

            CadVectorText[] runs = CadVectorPicture
                .Of(document, document.ModelSpace, null, DisplayBox.Empty)
                .Items.OfType<CadVectorText>()
                .OrderBy(t => t.X)
                .ToArray();

            Assert.Equal(2, runs.Length);

            // The first run's letters at the em the writers are given, taken 100 times as large.
            using (var font = new SKFont(SkiaCanvasRenderer.DrawnFace("MS PGothic", "Arial", false, false)))
            {
                font.Size = (float)(runs[0].Em * 100.0);
                Assert.Equal(font.MeasureText("Handgloves") / 100.0, runs[1].X - runs[0].X, 0.1);
            }
        }

        [InstalledFontTheory("Courier New", "Calibri Light")]
        [InlineData("Courier New")]
        [InlineData("Calibri Light")]
        public void APlotStampsHeightIsTheCapitalAToo(string font)
        {
            var stamp = new CadPlotStamp
            {
                FontName = font,
                TextHeight = 10.0,
                Units = CadPlotStampUnits.Millimeters,
            };

            CadDocument document = CadDocument.From(CadTemplate.CreateMetric());
            CadPlotSettings settings = CadPlotSettings.Read(document, document.ModelSpace);
            CadPlotPage page = CadPlotPage.Compute(document, document.ModelSpace, settings, DisplayBox.Empty);

            using (var bitmap = new SKBitmap(600, 600))
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.White);
                CadPlotStampPainter.Draw(canvas, stamp, new[] { "A" }, page, Affine2.ScaleRotate(10.0, 10.0, 0.0));
                var rows = new List<int>();

                for (int y = 0; y < bitmap.Height; y++)
                {
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        if (bitmap.GetPixel(x, y).Red < 128)
                        {
                            rows.Add(y);
                            break;
                        }
                    }
                }

                Assert.InRange(rows.Count, 98, 102);
            }
        }

        [InstalledFontFact("Calibri Light")]
        public void AFamilyOnlyItsFileNamesIsNotReportedMissing()
        {
            var database = CadTemplate.CreateMetric();

            foreach (string family in new[] { "Calibri Light", "NoSuchFontOfThisMachine" })
            {
                var style = new DxfTextStyleTableRecord { Name = family };
                database.TextStyleTable.Add(style);
                style.Font = new DxfFontDescriptor(family, false, false, 0, 34);
                database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        TextString = "A",
                        Height = 10.0,
                        TextStyleName = family,
                    }
                );
            }

            CadDocument document = CadDocument.From(database);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, SkiaCanvasRenderer.HasFamily);

            Assert.Equal(new[] { "NoSuchFontOfThisMachine" }, document.FindMissingTrueTypeFonts());
        }
    }
}
