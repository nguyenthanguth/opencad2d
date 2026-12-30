using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using OpenCAD2D.Plugins;
using OpenCAD2D.Tests;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A CUIX of 500 macros and 20 tabs is read under 100 ms (M32).</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class CuixSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public CuixSpeedTests(ITestOutputHelper output) => _output = output;

        /// <summary>500 macros, 20 tabs of 5 panels of 5 buttons, and 10 menus of 50 items.</summary>
        internal static CuixFiles Big()
        {
            var file = new CuixFiles("BIG");

            for (int i = 0; i < 500; i++)
            {
                file.Macro(
                    "ID_" + i,
                    "Command " + i,
                    "^C^C_CIRCLE;0,0;" + (i + 1) + ";",
                    "s.bmp",
                    "l.bmp",
                    "Help " + i
                );
            }

            for (int tab = 0; tab < 20; tab++)
            {
                var panels = new string[5];

                for (int p = 0; p < 5; p++)
                {
                    panels[p] = "P" + tab + "_" + p;
                    file.Panel(
                        panels[p],
                        "Panel " + p,
                        CuixFiles.Row(
                            Enumerable
                                .Range(0, 5)
                                .Select(b => CuixFiles.Button("ID_" + (tab * 25 + p * 5 + b)))
                                .ToArray()
                        )
                    );
                }

                file.Tab("T" + tab, "Tab " + tab, panels);
            }

            for (int m = 0; m < 10; m++)
            {
                file.Menu(
                    "PM" + m,
                    "Menu " + m,
                    null,
                    Enumerable.Range(0, 50).Select(i => CuixFiles.Item("Item " + i, "ID_" + (m * 50 + i))).ToArray()
                );
            }

            return file.Part("s.bmp", new byte[822]).Part("l.bmp", new byte[3126]);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AFileOf500MacrosAnd20Tabs_IsReadUnder100ms()
        {
            string folder = Path.Combine(Path.GetTempPath(), "m32s-" + Guid.NewGuid().ToString("N"));

            try
            {
                string path = Big().Write(Path.Combine(folder, "big.cuix"));
                var clock = new Stopwatch();
                var times = new double[6];

                for (int i = 0; i < times.Length; i++)
                {
                    clock.Restart();
                    Assert.True(CadCuix.TryRead(path, out CadCuix cuix, out string refused), refused);
                    times[i] = clock.Elapsed.TotalMilliseconds;
                    Assert.Equal((500, 20, 10), (cuix.Macros.Count, cuix.Tabs.Count, cuix.Menus.Count));
                }

                double median = times.Skip(1).OrderBy(t => t).ElementAt(2);
                _output.WriteLine("first {0:0.0} ms, median of 5 after it {1:0.0} ms", times[0], median);
                Assert.True(median < 100, median + " ms");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
