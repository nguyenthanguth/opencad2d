using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Two copies of the app and the lists they keep: what one adds or takes away stays when the other saves after it, and of a
    /// value both changed the last one's is kept; the settings (kept CUIX files, the Startup Suite, recent files, palettes
    /// open) and the tool palettes.
    /// </summary>
    public sealed class TwoRunningCopiesListTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c80-two-" + Guid.NewGuid().ToString("N"));

        public TwoRunningCopiesListTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private string At(string name) => Path.Combine(_folder, name);

        [Fact]
        public void TheListsOfTheSettings_AreMergedAtASave()
        {
            string path = At("settings.json");
            var first = new GlobalSettings
            {
                CustomizationFiles = new[] { At("old.cuix") },
                LispStartupSuite = new[] { At("old.lsp") },
            };
            first.Save(path);
            GlobalSettings second = GlobalSettings.Load(path);

            first.CustomizationFiles = new[] { At("old.cuix"), At("a.cuix") };
            first.LispStartupSuite = new[] { At("a.lsp") };
            first.SaveChanged(path);
            second.CustomizationFiles = new[] { At("old.cuix"), At("b.cuix") };
            second.PythonStartupSuite = new[] { At("b.py") };
            second.SaveChanged(path);

            GlobalSettings read = GlobalSettings.Load(path);
            Assert.Equal(
                new[] { At("a.cuix"), At("b.cuix"), At("old.cuix") },
                read.CustomizationFiles.OrderBy(p => p, StringComparer.Ordinal)
            );
            Assert.Equal(new[] { At("a.lsp") }, read.LispStartupSuite);
            Assert.Equal(new[] { At("b.py") }, read.PythonStartupSuite);
        }

        private static string[] Palettes(string path) =>
            CadToolPalettes
                .Load(path)
                .Palettes.Select(p => p.Name + ": " + string.Join(",", p.Tools.Select(t => t.Name)))
                .ToArray();

        [Fact]
        public void TheToolPalettes_AreMergedAtASave()
        {
            string path = At("ToolPalettes.json");
            var made = CadToolPalettes.Load(path);

            foreach (CadToolPalette palette in made.Palettes.ToList())
            {
                made.Remove(palette);
            }

            made.Add("Shared").Add(CadTool.ForCommand("Old", "LINE"));
            made.Add("Gone");
            made.Touch();
            made.Save(path);

            CadToolPalettes first = CadToolPalettes.Load(path);
            CadToolPalettes second = CadToolPalettes.Load(path);

            first.Palettes[0].Add(CadTool.ForCommand("First", "CIRCLE"));
            first.Add("Of first");
            first.Remove(first.Palettes[1]);
            first.Save(path);
            second.Palettes[0].Add(CadTool.ForCommand("Second", "ARC"));
            second.Add("Of second");
            second.Save(path);

            Assert.Equal(new[] { "Shared: Old,First,Second", "Of first: ", "Of second: " }, Palettes(path));

            // The second saves again: what it never had is not taken for what it took away.
            second.Palettes[0].Remove(second.Palettes[0].Tools[0]);
            second.Touch();
            second.Save(path);

            Assert.Equal(new[] { "Shared: First,Second", "Of first: ", "Of second: " }, Palettes(path));
        }

        [Fact]
        public void TwoCopiesSavingAtOnce_LoseNothing_AndADamagedFileIsWrittenAgain()
        {
            string path = At("ToolPalettes.json");
            CadToolPalettes made = CadToolPalettes.Load(path);
            made.Touch();
            made.Save(path);
            CadToolPalettes[] copies = { CadToolPalettes.Load(path), CadToolPalettes.Load(path) };
            var failures = new Exception[2];
            var threads = new System.Threading.Thread[2];

            for (int k = 0; k < 2; k++)
            {
                int copy = k;
                threads[k] = new System.Threading.Thread(() =>
                {
                    try
                    {
                        for (int i = 0; i < 20; i++)
                        {
                            copies[copy].Add("copy " + copy + " palette " + i);
                            copies[copy].Save(path);

                            // Longer than the 30 ms a waiting copy sleeps between two tries: a copy that saves again at once can
                            // keep the lock from the other for the 3 s it waits, on a slow disk.
                            System.Threading.Thread.Sleep(50);
                        }
                    }
                    catch (Exception e)
                    {
                        failures[copy] = e;
                    }
                });
                threads[k].Start();
            }

            foreach (System.Threading.Thread thread in threads)
            {
                thread.Join();
            }

            Assert.All(failures, Assert.Null);
            Assert.Equal(
                40,
                CadToolPalettes.Load(path).Palettes.Count(p => p.Name.StartsWith("copy ", StringComparison.Ordinal))
            );

            File.WriteAllText(path, "{ damaged");
            copies[0].Add("after the damage");
            copies[0].Save(path);

            Assert.Contains(CadToolPalettes.Load(path).Palettes, p => p.Name == "after the damage");
        }
    }
}
