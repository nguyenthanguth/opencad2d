using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using OpenCAD2D.Tests;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A kept CUIX costs the start no more than 50 ms (M32): its reading, its tabs and their pictures.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class CustomizationSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public CustomizationSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        [Trait("Category", "Timing")]
        public void AKeptFileOf300Commands_IsLoadedAtTheStartUnder50ms()
        {
            string folder = Path.Combine(Path.GetTempPath(), "m32k-" + Guid.NewGuid().ToString("N"));
            Exception failure = null;

            try
            {
                var file = new CuixFiles("BIG");

                for (int i = 0; i < 300; i++)
                {
                    file.Macro("ID_" + i, "Command " + i, "^C^CLINE");
                }

                for (int t = 0; t < 4; t++)
                {
                    for (int p = 0; p < 5; p++)
                    {
                        file.Panel(
                            "P" + t + p,
                            "Panel " + p,
                            CuixFiles.Row(
                                Enumerable
                                    .Range(0, 6)
                                    .Select(b => CuixFiles.Button("ID_" + (t * 30 + p * 6 + b)))
                                    .ToArray()
                            )
                        );
                    }

                    file.Tab("T" + t, "Tab " + t, Enumerable.Range(0, 5).Select(p => "P" + t + p).ToArray());
                }

                for (int m = 0; m < 6; m++)
                {
                    file.Menu(
                        "PM" + m,
                        "Menu " + m,
                        null,
                        Enumerable
                            .Range(0, 30)
                            .Select(i => CuixFiles.Item("Item " + i, "ID_" + (120 + m * 30 + i)))
                            .ToArray()
                    );
                }

                string path = file.Write(Path.Combine(folder, "big.cuix"));
                Thread thread = WpfTestSync.NewThread(() =>
                {
                    try
                    {
                        var times = new double[6];

                        for (int i = 0; i < times.Length; i++)
                        {
                            var model = new MainViewModel { SettingsPath = Path.Combine(folder, "settings.json") };
                            GlobalSettings changed = model.Settings.Clone();
                            changed.SecureLoad = 0;
                            changed.CustomizationFiles = new[] { path };
                            model.ApplySettings(changed);
                            var clock = Stopwatch.StartNew();
                            model.LoadKeptCustomizations();
                            times[i] = clock.Elapsed.TotalMilliseconds;
                            Assert.Equal(4, model.PluginTabs.Count);
                        }

                        double median = times.Skip(1).OrderBy(x => x).ElementAt(2);
                        _output.WriteLine("first {0:0.0} ms, median of 5 after it {1:0.0} ms", times[0], median);
                        Assert.True(median < 50, median + " ms");
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                WpfTestSync.JoinOrFail(thread);
                Assert.Null(failure);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
