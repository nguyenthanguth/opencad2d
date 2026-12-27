using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Changing <see cref="CadTrueTypeFonts.MeasureWidth"/> (as <see cref="CadRender.Prepare"/> does when a process moves
    /// from headless to canvas measuring) refreshes cached text ink and dimension word measurements instead of serving
    /// stale values from before the change. Runs in <c>OpenCAD2D.Wpf.UnitTest</c> because that suite is non-parallel.
    /// </summary>
    public sealed class TextMeasureCacheTests
    {
        [Fact]
        public void CadTextInk_ReusedFaceAcrossMeasureWidthChange_RefreshesDrawFactorAndMissingGlyphs()
        {
            Func<string, bool, bool, string, double> was = CadTrueTypeFonts.MeasureWidth;

            try
            {
                CadTrueTypeFonts.MeasureWidth = null;
                var arial = new CadFontFace("Arial", null, null, null);
                var romans = new CadFontFace("romans.shx", null, null, null);

                CadTextInk arialOff = CadTextInk.Of(arial, false, false);
                CadTextInk romansOff = CadTextInk.Of(romans, false, false);
                int i = 0;
                CadTextInk.Letter hanOff = arialOff.Next("中", ref i);
                int j = 0;
                CadTextInk.Letter rOff = romansOff.Next("R", ref j);

                Assert.Equal(1.0, arialOff.DrawFactor, 9);
                Assert.Equal(3.2821 / 2.5, hanOff.Top, 9);
                Assert.Equal(0.6, rOff.Advance, 9);

                // The canvas's own measure is the file's (the factor 1), so a factor to refresh takes a measure 2
                // percent wider.
                CadTrueTypeFonts.MeasureWidth = (name, bold, italic, text) =>
                    1.02 * SkiaCanvasRenderer.MeasureWidth(name, bold, italic, text);

                CadTextInk freshArial = CadTextInk.Of(new CadFontFace("Arial", null, null, null), false, false);
                CadTextInk freshRomans = CadTextInk.Of(new CadFontFace("romans.shx", null, null, null), false, false);
                CadTextInk reusedArial = CadTextInk.Of(arial, false, false);
                CadTextInk reusedRomans = CadTextInk.Of(romans, false, false);

                Assert.Equal(freshArial.DrawFactor, reusedArial.DrawFactor, 9);
                Assert.NotEqual(1.0, reusedArial.DrawFactor, 6);

                int k1 = 0;
                int k2 = 0;
                CadTextInk.Letter freshHan = freshArial.Next("中", ref k1);
                CadTextInk.Letter reusedHan = reusedArial.Next("中", ref k2);
                Assert.Equal(freshHan.Top, reusedHan.Top, 9);
                Assert.Equal(freshHan.Advance, reusedHan.Advance, 9);

                int m1 = 0;
                int m2 = 0;
                CadTextInk.Letter freshR = freshRomans.Next("R", ref m1);
                CadTextInk.Letter reusedR = reusedRomans.Next("R", ref m2);
                Assert.Equal(freshR.Advance, reusedR.Advance, 9);
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = was;
            }
        }

        [Fact]
        public void CadDimensionWords_ReusedDocumentFontsAcrossMeasureWidthChange_RefreshesCachedWidth_AndKeepsTheHeight()
        {
            Func<string, bool, bool, string, double> was = CadTrueTypeFonts.MeasureWidth;

            try
            {
                CadTrueTypeFonts.MeasureWidth = null;
                var database = new DxfDatabase("AC1018");
                var style = new DxfTextStyleTableRecord { Name = "Probe", FileName = "arial.ttf" };
                database.TextStyleTable.Add(style);
                CadDocument document = CadDocument.From(database, "probe.dxf");
                GC.KeepAlive(document);

                Assert.True(
                    CadDimensionWords.TryMeasure(style, "中", 2.5, out double wideBefore, out double tallBefore, out _)
                );
                Assert.Equal(3.2821, tallBefore, 4);

                CadTrueTypeFonts.MeasureWidth = SkiaCanvasRenderer.MeasureWidth;

                var freshDb = new DxfDatabase("AC1018");
                var freshStyle = new DxfTextStyleTableRecord { Name = "Probe", FileName = "arial.ttf" };
                freshDb.TextStyleTable.Add(freshStyle);
                CadDocument freshDoc = CadDocument.From(freshDb, "fresh.dxf");
                GC.KeepAlive(freshDoc);

                Assert.True(
                    CadDimensionWords.TryMeasure(
                        freshStyle,
                        "中",
                        2.5,
                        out double expectedWide,
                        out double expectedTall,
                        out _
                    )
                );
                Assert.True(
                    CadDimensionWords.TryMeasure(style, "中", 2.5, out double reusedWide, out double reusedTall, out _)
                );

                Assert.Equal(expectedTall, reusedTall, 9);
                Assert.Equal(expectedWide, reusedWide, 9);
                Assert.NotEqual(wideBefore, reusedWide, 3);

                // The height is AutoCAD's with the canvas's measure too, as a dimension stands above its line by it.
                Assert.Equal(tallBefore, reusedTall, 3);
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = was;
            }
        }

        [Fact]
        public async Task CadTextInk_UnderConcurrentMeasureWidthChanges_EachInstanceIsSelfConsistent()
        {
            Func<string, bool, bool, string, double> was = CadTrueTypeFonts.MeasureWidth;

            try
            {
                CadTrueTypeFonts.MeasureWidth = null;
                CadTextInk baselineNull = CadTextInk.Of(new CadFontFace("Arial", null, null, null), false, false);
                double nullDrawFactor = baselineNull.DrawFactor;
                int a = 0;
                double nullHanTop = baselineNull.Next("中", ref a).Top;

                CadTrueTypeFonts.MeasureWidth = SkiaCanvasRenderer.MeasureWidth;
                CadTextInk baselineSkia = CadTextInk.Of(new CadFontFace("Arial", null, null, null), false, false);
                double skiaDrawFactor = baselineSkia.DrawFactor;
                int b = 0;
                double skiaHanTop = baselineSkia.Next("中", ref b).Top;

                var mismatches = new List<string>();
                var gate = new object();
                const int threads = 12;
                const int rounds = 200;

                using (var barrier = new Barrier(threads))
                {
                    Task[] workers = Enumerable
                        .Range(0, threads)
                        .Select(t =>
                            Task.Run(() =>
                            {
                                for (int r = 0; r < rounds; r++)
                                {
                                    barrier.SignalAndWait();

                                    if (t == 0)
                                    {
                                        CadTrueTypeFonts.MeasureWidth =
                                            (r % 2 == 0)
                                                ? null
                                                : (Func<string, bool, bool, string, double>)
                                                    SkiaCanvasRenderer.MeasureWidth;
                                        continue;
                                    }

                                    CadTextInk ink = CadTextInk.Of(
                                        new CadFontFace("Arial", null, null, null),
                                        false,
                                        false
                                    );
                                    double drawFactor = ink.DrawFactor;
                                    int idx = 0;
                                    double hanTop = ink.Next("中", ref idx).Top;

                                    bool isNull =
                                        BitConverter.DoubleToInt64Bits(drawFactor)
                                            == BitConverter.DoubleToInt64Bits(nullDrawFactor)
                                        && BitConverter.DoubleToInt64Bits(hanTop)
                                            == BitConverter.DoubleToInt64Bits(nullHanTop);
                                    bool isSkia =
                                        BitConverter.DoubleToInt64Bits(drawFactor)
                                            == BitConverter.DoubleToInt64Bits(skiaDrawFactor)
                                        && BitConverter.DoubleToInt64Bits(hanTop)
                                            == BitConverter.DoubleToInt64Bits(skiaHanTop);

                                    if (!isNull && !isSkia)
                                    {
                                        lock (gate)
                                        {
                                            mismatches.Add(
                                                $"thread={t} round={r}: mixed DrawFactor={drawFactor:R} HanTop={hanTop:R}"
                                            );
                                        }
                                    }
                                }
                            })
                        )
                        .ToArray();

                    await Task.WhenAll(workers);
                }

                Assert.Empty(mismatches);
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = was;
            }
        }

        [Fact]
        public void CadTextInk_ReadsMsPGothic_TheSecondFaceOfItsCollection_AsWideAsTheCanvasDrawsIt()
        {
            string fontsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

            if (!System.IO.File.Exists(System.IO.Path.Combine(fontsFolder, "msgothic.ttc")))
            {
                return;
            }

            Func<string, bool, bool, string, double> was = CadTrueTypeFonts.MeasureWidth;

            try
            {
                CadTrueTypeFonts.MeasureWidth = SkiaCanvasRenderer.MeasureWidth;
                CadTextInk ink = CadTextInk.Of(new CadFontFace("MS PGothic", null, null, null), false, false);
                int a = 0;
                int b = 0;
                int c = 0;
                double wi = ink.Next("i", ref a).Advance;
                double w0 = ink.Next("0", ref b).Advance;
                double ww = ink.Next("W", ref c).Advance;

                Assert.True(ink.IsRead, "Expected MS PGothic, face 1 of msgothic.ttc, to be read from its file.");
                Assert.True(
                    wi < w0 && w0 < ww,
                    $"Expected proportional MS PGothic advances i < 0 < W, got i={wi:F4}, 0={w0:F4}, W={ww:F4}."
                );
                Assert.Equal(SkiaCanvasRenderer.MeasureWidth("MS PGothic", false, false, "i"), wi, 0.01);
                Assert.Equal(SkiaCanvasRenderer.MeasureWidth("MS PGothic", false, false, "0"), w0, 0.01);
                Assert.Equal(SkiaCanvasRenderer.MeasureWidth("MS PGothic", false, false, "W"), ww, 0.01);
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = was;
            }
        }
    }
}
