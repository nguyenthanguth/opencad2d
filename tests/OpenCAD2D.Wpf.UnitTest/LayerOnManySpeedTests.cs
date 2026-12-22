using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The On bulb of many layers chosen takes about the time of their lock, not the square of their number: of 2 000 layers
    /// it took 1.6 s where the lock takes 0.05 s, the table being walked once for each layer.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class LayerOnManySpeedTests : IDisposable
    {
        private const int Count = 2000;
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void TheOnBulbOf2000LayersChosen_TakesAtMostEightTimesTheirLock()
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < Count; i++)
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "L" + i });
            }

            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write("many.dxf", db)));
            model.AskTurnCurrentLayerOff = question => false;

            using (LayerManagerViewModel manager = model.CreateLayerManager())
            {
                double on = double.MaxValue;
                double locked = double.MaxValue;

                // The best of three, one untimed round of each first.
                for (int run = 0; run < 4; run++)
                {
                    double off = Time(manager, r => r.IsOn = false);
                    Assert.Equal(Count, model.Document.Database.LayerTable.Count(l => l.IsOff));
                    Time(manager, r => r.IsOn = true);
                    double set = Time(manager, r => r.IsLocked = true);
                    Time(manager, r => r.IsLocked = false);

                    if (run > 0)
                    {
                        on = Math.Min(on, off);
                        locked = Math.Min(locked, set);
                    }
                }

                Assert.True(on <= 8.0 * locked, $"On {on:0} ms, lock {locked:0} ms");
            }
        }

        private static double Time(LayerManagerViewModel manager, Action<LayerRowViewModel> click)
        {
            foreach (LayerRowViewModel row in manager.Rows)
            {
                row.IsChosen = true;
            }

            LayerRowViewModel clicked = manager.Rows.Single(r => r.Name == "L0");
            Stopwatch watch = Stopwatch.StartNew();
            click(clicked);
            return watch.Elapsed.TotalMilliseconds;
        }
    }
}
