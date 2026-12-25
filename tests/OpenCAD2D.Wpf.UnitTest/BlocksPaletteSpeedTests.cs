using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Blocks palette left open over a drawing of 5 000 blocks, and over one of 100 000 lines: it realises only the rows
    /// seen, a LINE costs what it costs with the palette closed, and a new block whose tile is seen is listed and asked for
    /// its picture without the whole drawing being written.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class BlocksPaletteSpeedTests
    {
        private readonly ITestOutputHelper _output;

        /// <summary>Makes the tests with xUnit's output.</summary>
        public BlocksPaletteSpeedTests(ITestOutputHelper output) => _output = output;

        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(5000, 0, 200.0)]
        [InlineData(1, 100000, 300.0)]
        public void ThePaletteLeftOpenCostsTheCommandsLittle(int blocks, int lines, double limit) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    DxfDatabase database = CadTemplate.CreateMetric();

                    for (int i = 0; i < blocks; i++)
                    {
                        var record = new DxfBlockTableRecord
                        {
                            Name = "BLOCK_" + i.ToString("0000"),
                            Units = DxfUnits.Millimeters,
                        };
                        database.BlockTable.Add(record);
                        record.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 10.0));
                    }

                    for (int i = 0; i < lines; i++)
                    {
                        database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 100, 0)));
                    }

                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    BlocksPaletteWindow window = null;
                    model.ShowBlocksPalette = palette =>
                    {
                        window = BlocksPaletteWindow.Open(null, model, palette, w =>
                            new WindowInteropHelper(w).EnsureHandle()
                        );
                        return true;
                    };
                    Assert.True(model.Open(folder.Write("many.dxf", database)));

                    try
                    {
                        double closed = Line(model);
                        double madeClosed = Make(model, null, "A_CLOSED", out double closedCycles);

                        var watch = Stopwatch.StartNew();
                        model.Execute("I");
                        Lay(window);
                        double opened = watch.Elapsed.TotalMilliseconds;
                        Drawn(window);
                        int realised = RibbonWave4Harness
                            .Descendants((FrameworkElement)window.Content)
                            .OfType<Button>()
                            .Count(b => b.DataContext is BlockTileViewModel);

                        double open = Line(model);
                        (BlockPictureCache cache, int texts) = TextsTaken(model.Document.Database);
                        double madeOpen = Make(model, window, "A_OPEN", out double openCycles);

                        _output.WriteLine(
                            FormattableString.Invariant(
                                $"TIMES {blocks} blocks, {lines} lines: opened {opened:F0} ms, {realised} tiles realised; LINE {closed:F2} ms closed, {open:F2} ms open; a block made {madeClosed:F0} ms closed, {madeOpen:F0} ms open ({closedCycles / 1e6:F0} and {openCycles / 1e6:F0} million cycles)"
                            )
                        );
                        Assert.InRange(realised, 1, 90);
                        Assert.True(open <= closed * 4.0 + 2.0, "LINE " + closed + " ms closed, " + open + " ms open");

                        // The fault guarded, the whole drawing written for the picture of a block made, is asked of the cache
                        // itself: the cache is the one the palette drew its first tiles from, or one that took no text. The
                        // limit is one of the window thread's own cycles, which what else the machine runs does not
                        // stretch: in milliseconds it failed on a busy machine (239 ms against 200, 32 alone).
                        (BlockPictureCache after, int textsAfter) = TextsTaken(model.Document.Database);
                        Assert.True(
                            textsAfter == (ReferenceEquals(after, cache) ? texts : 0),
                            "the drawing was written for a block made with the palette open"
                        );
                        double spent = openCycles / SpeedGuard.CyclesPerMillisecond();
                        Assert.True(spent < limit, "a block made took " + spent + " ms of the window's thread");
                    }
                    finally
                    {
                        BlocksPaletteWindow.ClosePalette();
                    }
                }
            });

        // The picture cache of a drawing as it stands and how many times the drawing was written for it; none and 0 where
        // no cache was ever made.
        private static (BlockPictureCache, int) TextsTaken(DxfDatabase database)
        {
            object caches = typeof(BlockPictureCache)
                .GetField("Caches", BindingFlags.NonPublic | BindingFlags.Static)
                .GetValue(null);
            var known = (ConditionalWeakTable<DxfDatabase, BlockPictureCache>)caches;
            return known.TryGetValue(database, out BlockPictureCache cache) ? (cache, cache.Texts) : (null, 0);
        }

        // The quickest of three blocks made, each named to stand among the first tiles, and listed where the palette is open.
        private static double Make(MainViewModel model, BlocksPaletteWindow window, string name, out double cycles)
        {
            double made = double.MaxValue;
            cycles = double.MaxValue;

            for (int k = 0; k < 3; k++)
            {
                model.Execute("CIRCLE");
                model.Execute("0,0");
                model.Execute("5");
                var watch = new Stopwatch();
                double ran = SpeedGuard.Cycles(() =>
                {
                    watch.Start();

                    foreach (string line in new[] { "-BLOCK", name + k, "0,0", "L", "" })
                    {
                        model.Execute(line);
                    }

                    if (window != null)
                    {
                        Lay(window);
                    }
                    else
                    {
                        Pump();
                    }

                    watch.Stop();
                });

                cycles = Math.Min(cycles, ran);
                made = Math.Min(made, watch.Elapsed.TotalMilliseconds);

                if (window != null)
                {
                    Assert.Contains(window.Model.Tiles, t => t.Name == name + k);
                    Drawn(window);
                }
            }

            return made;
        }

        // Waits for the pictures of the tiles seen, so that the copy of the drawing is held as a user would have it.
        private static void Drawn(BlocksPaletteWindow window)
        {
            var wait = Stopwatch.StartNew();
            BlockTileViewModel[] seen = RibbonWave4Harness
                .Descendants((FrameworkElement)window.Content)
                .OfType<Button>()
                .Select(b => b.DataContext)
                .OfType<BlockTileViewModel>()
                .ToArray();

            while (seen.Any(t => t.LoadedPicture == null) && wait.Elapsed.TotalSeconds < 60)
            {
                Thread.Sleep(20);
                Pump();
            }
        }

        // The median of 21 lines drawn, each with the window's queue emptied after it.
        private static double Line(MainViewModel model)
        {
            var times = new double[21];

            for (int i = 0; i < times.Length; i++)
            {
                var watch = Stopwatch.StartNew();

                foreach (string line in new[] { "LINE", "0,0", "10," + i, "" })
                {
                    model.Execute(line);
                }

                Pump();
                times[i] = watch.Elapsed.TotalMilliseconds;
            }

            Array.Sort(times);
            return times[times.Length / 2];
        }

        private static void Pump() =>
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static void Lay(BlocksPaletteWindow window)
        {
            Pump();
            var root = (FrameworkElement)window.Content;
            root.Measure(new Size(440, 800));
            root.Arrange(new Rect(0, 0, 440, 800));
            root.UpdateLayout();
        }
    }
}
