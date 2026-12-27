using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Measuring MTEXT, TEXT, dimension words, font metrics and outlines across many threads at once gives the exact
    /// same numbers as measuring each one alone, even with fresh faces and documents each round and concurrent TrueType
    /// catalog scans.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // Takes the measure away: a plot of another test leaves it set for the process.
    public sealed class TextMeasureConcurrencyTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;

        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;

        public TextMeasureConcurrencyTests()
        {
            CadTrueTypeFonts.MeasureWidth = null;
            CadTextInk.CanvasEm = null;
        }

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTextInk.CanvasEm = _em;
        }

        private readonly struct Snapshot : IEquatable<Snapshot>
        {
            internal Snapshot(
                double plateWidth,
                double platePartFactor,
                double narrowMTextWidth,
                double narrowMTextFactor,
                double builtInMTextWidth,
                double arialTextWidth,
                double builtInTextWidth,
                double dim100Width,
                double dim100Tall,
                double dimHanWidth,
                double dimHanTall,
                double dimEmptyWidth,
                double dimEmptyTall,
                double metricsWidth,
                int outlineContours
            )
            {
                PlateWidth = plateWidth;
                PlatePartFactor = platePartFactor;
                NarrowMTextWidth = narrowMTextWidth;
                NarrowMTextFactor = narrowMTextFactor;
                BuiltInMTextWidth = builtInMTextWidth;
                ArialTextWidth = arialTextWidth;
                BuiltInTextWidth = builtInTextWidth;
                Dim100Width = dim100Width;
                Dim100Tall = dim100Tall;
                DimHanWidth = dimHanWidth;
                DimHanTall = dimHanTall;
                DimEmptyWidth = dimEmptyWidth;
                DimEmptyTall = dimEmptyTall;
                MetricsWidth = metricsWidth;
                OutlineContours = outlineContours;
            }

            internal double PlateWidth { get; }

            internal double PlatePartFactor { get; }

            internal double NarrowMTextWidth { get; }

            internal double NarrowMTextFactor { get; }

            internal double BuiltInMTextWidth { get; }

            internal double ArialTextWidth { get; }

            internal double BuiltInTextWidth { get; }

            internal double Dim100Width { get; }

            internal double Dim100Tall { get; }

            internal double DimHanWidth { get; }

            internal double DimHanTall { get; }

            internal double DimEmptyWidth { get; }

            internal double DimEmptyTall { get; }

            internal double MetricsWidth { get; }

            internal int OutlineContours { get; }

            private static bool Same(double a, double b) =>
                BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

            public bool Equals(Snapshot other) =>
                Same(PlateWidth, other.PlateWidth)
                && Same(PlatePartFactor, other.PlatePartFactor)
                && Same(NarrowMTextWidth, other.NarrowMTextWidth)
                && Same(NarrowMTextFactor, other.NarrowMTextFactor)
                && Same(BuiltInMTextWidth, other.BuiltInMTextWidth)
                && Same(ArialTextWidth, other.ArialTextWidth)
                && Same(BuiltInTextWidth, other.BuiltInTextWidth)
                && Same(Dim100Width, other.Dim100Width)
                && Same(Dim100Tall, other.Dim100Tall)
                && Same(DimHanWidth, other.DimHanWidth)
                && Same(DimHanTall, other.DimHanTall)
                && Same(DimEmptyWidth, other.DimEmptyWidth)
                && Same(DimEmptyTall, other.DimEmptyTall)
                && Same(MetricsWidth, other.MetricsWidth)
                && OutlineContours == other.OutlineContours;

            public override bool Equals(object obj) => obj is Snapshot other && Equals(other);

            public override int GetHashCode() => OutlineContours;

            public override string ToString() =>
                $"PLATE=({PlateWidth:R}, partW={PlatePartFactor:R}), ROMANS=({NarrowMTextWidth:R}, w={NarrowMTextFactor:R}), "
                + $"BuiltInMText={BuiltInMTextWidth:R}, ArialText={ArialTextWidth:R}, BuiltInText={BuiltInTextWidth:R}, "
                + $"Dim100=({Dim100Width:R}x{Dim100Tall:R}), DimHan=({DimHanWidth:R}x{DimHanTall:R}), "
                + $"DimEmpty=({DimEmptyWidth:R}x{DimEmptyTall:R}), Metrics={MetricsWidth:R}, Contours={OutlineContours}";
        }

        private static DisplayText2 BuildMText(
            string contents,
            Action<DxfDatabase, DxfMText> more = null,
            CadFonts fonts = null
        )
        {
            var database = new DxfDatabase("AC1018");
            var mtext = new DxfMText
            {
                Contents = contents,
                Location = new GeoPoint3(10, 20, 0),
                TextHeight = 2.5,
            };
            database.ModelSpace.AppendEntity(mtext);
            more?.Invoke(database, mtext);
            CadDocument document = CadDocument.From(database);

            if (fonts != null)
            {
                document.Fonts = fonts;
            }

            return Assert.IsType<DisplayText2>(Assert.Single(document.GetDisplay(document.ModelSpace).Items));
        }

        private static Snapshot MeasureOnce(string arialPath)
        {
            DisplayText2 plate = BuildMText(@"\W0.8000;PLATE");
            double platePartFactor = Assert.IsType<DisplayText2>(Assert.Single(plate.Parts)).WidthFactor;

            DisplayText2 narrow = BuildMText(@"ROMANS", (db, mt) =>
            {
                var style = new DxfTextStyleTableRecord { Name = "OC_NARROW", FileName = "romans.shx" };
                db.TextStyleTable.Add(style);
                style.XScale = 0.75;
                mt.TextStyleName = "OC_NARROW";
            });

            DisplayText2 builtInMText = BuildMText(@"PLATE 100", fonts: new CadFonts(null, CadFonts.BuiltInName, null));

            var textDb = new DxfDatabase("AC1018");
            var arialStyle = new DxfTextStyleTableRecord { Name = "OC_ARIAL", FileName = "arial.ttf" };
            textDb.TextStyleTable.Add(arialStyle);
            arialStyle.Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
            var arialTextEntity = new DxfDBText
            {
                TextString = "PLATE 100",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                TextStyleName = "OC_ARIAL",
            };
            textDb.ModelSpace.AppendEntity(arialTextEntity);
            var shxTextEntity = new DxfDBText
            {
                TextString = "PLATE 100",
                Position = new GeoPoint3(0, 10, 0),
                Height = 2.5,
            };
            textDb.ModelSpace.AppendEntity(shxTextEntity);
            CadDocument textDoc = CadDocument.From(textDb);
            textDoc.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            DisplayText2[] texts = textDoc.GetDisplay(textDoc.ModelSpace).Items.OfType<DisplayText2>().ToArray();
            double arialTextWidth = texts[0].EstimatedWidth;
            double builtInTextWidth = texts[1].EstimatedWidth;

            var dimDb = new DxfDatabase("AC1018");
            var probeStyle = new DxfTextStyleTableRecord { Name = "Probe", FileName = "arial.ttf" };
            dimDb.TextStyleTable.Add(probeStyle);
            CadDocument dimDoc = CadDocument.From(dimDb, "probe.dxf");
            GC.KeepAlive(dimDoc);
            Assert.True(CadDimensionWords.TryMeasure(probeStyle, "100", 2.5, out double dim100W, out double dim100H));
            Assert.True(CadDimensionWords.TryMeasure(probeStyle, "中", 2.5, out double dimHanW, out double dimHanH));
            Assert.True(CadDimensionWords.TryMeasure(probeStyle, "∅", 2.5, out double dimEmptyW, out double dimEmptyH));

            double metricsWidth = CadFontMetrics.Of(arialPath)?.Width("PLATE 100") ?? 0.0;
            List<double[]> contours = CadTextOutlines.Contours(texts[0]);

            return new Snapshot(
                plate.EstimatedWidth,
                platePartFactor,
                narrow.EstimatedWidth,
                narrow.WidthFactor,
                builtInMText.EstimatedWidth,
                arialTextWidth,
                builtInTextWidth,
                dim100W,
                dim100H,
                dimHanW,
                dimHanH,
                dimEmptyW,
                dimEmptyH,
                metricsWidth,
                contours?.Count ?? -1
            );
        }

        [Fact]
        public void AnMTextLaidOutWhileTheCanvasMeasureIsSet_IsLaidOutAgainByTheNewMeasure()
        {
            Func<string, bool, bool, string, double> wide = (name, bold, italic, letters) => 2.0 * letters.Length;

            // The measure changes while the words are being laid out, as the first picture of another drawing sets it from another
            // thread.
            CadTrueTypeFonts.MeasureWidth = (name, bold, italic, letters) =>
            {
                CadTrueTypeFonts.MeasureWidth = wide;
                return letters.Length;
            };
            var database = new DxfDatabase("AC1018");
            // A font of no file anywhere, so that the letters are as wide as the canvas's measure says.
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NoFile", FileName = "oc-no-such.shx" });
            database.ModelSpace.AppendEntity(
                new DxfMText
                {
                    Contents = "ROMANS",
                    Location = new GeoPoint3(10, 20, 0),
                    TextHeight = 2.5,
                    TextStyleName = "NoFile",
                }
            );
            CadDocument document = CadDocument.From(database);
            document.GetDisplay(document.ModelSpace);

            document.Regen();
            DisplayText2 shown = Assert.IsType<DisplayText2>(
                Assert.Single(document.GetDisplay(document.ModelSpace).Items)
            );

            // Six letters, each two heights wide by the measure now set, 2.5 high.
            Assert.Equal(30.0, shown.EstimatedWidth, 9);
        }

        [Fact]
        public async Task MeasuringTheSameTextsAndDimensionsAcrossManyThreads_MatchesSingleThreadedBaselineExactly()
        {
            string arialPath = CadTrueTypeFonts.PathOf("Arial", false, false);
            Snapshot baseline = MeasureOnce(arialPath);

            const int threads = 12;
            const int rounds = 15;
            var mismatches = new List<string>();
            var gate = new object();

            using (var barrier = new Barrier(threads))
            {
                Task[] workers = Enumerable
                    .Range(0, threads)
                    .Select(t =>
                        Task.Factory.StartNew(
                            () =>
                            {
                                for (int r = 0; r < rounds; r++)
                                {
                                    barrier.SignalAndWait();

                                    if (t == 0 && r % 5 == 0)
                                    {
                                        _ = CadTrueTypeFonts.Scan();
                                    }

                                    Snapshot actual = MeasureOnce(arialPath);

                                    if (!actual.Equals(baseline))
                                    {
                                        lock (gate)
                                        {
                                            mismatches.Add($"thread={t} round={r}: expected {baseline}, got {actual}");
                                        }
                                    }
                                }
                            },
                            CancellationToken.None,
                            TaskCreationOptions.LongRunning,
                            TaskScheduler.Default
                        )
                    )
                    .ToArray();

                await Task.WhenAll(workers);
            }

            // The whole list as the message: the collection form of Assert.Empty cuts each line at 50 characters.
            Assert.True(mismatches.Count == 0, string.Join(Environment.NewLine, mismatches));
        }
    }
}
