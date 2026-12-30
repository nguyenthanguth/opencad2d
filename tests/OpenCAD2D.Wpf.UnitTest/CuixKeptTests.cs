using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Media.Imaging;
using OpenCAD2D.Plugins;
using OpenCAD2D.Tests;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The books of the customization files (M32): what is loaded, what the settings keep for the next start and what the
    /// ribbon shows agree whatever order things came in; and a picture too large to be an icon is not decoded.
    /// </summary>
    public sealed class CuixKeptTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m32k-" + Guid.NewGuid().ToString("N"));

        public CuixKeptTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private string At(string name) => Path.Combine(_folder, name);

        private static void OnWindowThread(Action body)
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    body();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        // A window as the next start makes it: the settings read, nothing loaded yet.
        private MainViewModel Window(int secureLoad = 0)
        {
            var model = new MainViewModel { SettingsPath = At("settings.json"), ShowMissingShx = null };

            if (File.Exists(At("settings.json")))
            {
                model.ApplySettings(GlobalSettings.Load(At("settings.json")));
            }

            GlobalSettings changed = model.Settings.Clone();
            changed.SecureLoad = secureLoad;
            model.ApplySettings(changed);
            return model;
        }

        // A file of the group named, whose one command is named after the file, so that two files of a group differ.
        private string Cuix(string file, string group) =>
            new CuixFiles(group)
                .Macro("ID_A", file, "^C^CLINE")
                .Menu("PM", file, null, CuixFiles.Item(file, "ID_A"))
                .Write(At(file));

        private static bool Load(MainViewModel model, string path) => model.LoadCustomization(path).Succeeded;

        private static string[] Loaded(MainViewModel model) =>
            model.Customizations.Groups.Select(g => g.Path).ToArray();

        [Fact]
        public void AKeptFile_DoesNotTakeThePlaceOfOneAToolLoadedAtTheStart() =>
            OnWindowThread(() =>
            {
                string old = Cuix("old.cuix", "TOOL");
                Assert.True(Load(Window(), old));
                string newer = Cuix("newer.cuix", "TOOL");

                MainViewModel model = Window();
                Assert.True(((ICadPartialMenus)model).Load(newer));
                model.LoadKeptCustomizations();

                Assert.Equal(new[] { newer }, Loaded(model));
                Assert.Equal(new[] { newer }, model.Settings.CustomizationFiles);
            });

        [Fact]
        public void TwoKeptFilesOfOneGroup_LeaveOne_SoThatUnloadStays() =>
            OnWindowThread(() =>
            {
                string first = Cuix("first.cuix", "TOOL");
                Assert.True(Load(Window(), first));
                File.Move(first, first + ".away");

                MainViewModel second = Window();
                second.LoadKeptCustomizations();
                string newer = Cuix("newer.cuix", "TOOL");
                Assert.True(Load(second, newer));
                File.Move(first + ".away", first);

                MainViewModel third = Window();
                third.LoadKeptCustomizations();
                Assert.Equal(new[] { newer }, Loaded(third));
                Assert.Equal(new[] { newer }, third.Settings.CustomizationFiles);
                Assert.True(third.UnloadCustomization("TOOL").Succeeded);

                MainViewModel fourth = Window();
                fourth.LoadKeptCustomizations();
                Assert.Empty(Loaded(fourth));
            });

        [Fact]
        public void ThreeHundredRandomSteps_LeaveTheSettingsAndTheTabsAgreeing() =>
            OnWindowThread(() =>
            {
                (string File, string Group)[] files =
                {
                    ("a1.cuix", "ALPHA"),
                    ("a2.cuix", "ALPHA"),
                    ("b.cuix", "BETA"),
                    ("c.cuix", "GAMMA"),
                };
                var random = new Random(32);
                MainViewModel model = Window();
                var log = new List<string>();

                for (int step = 0; step < 300; step++)
                {
                    (string file, string group) = files[random.Next(files.Length)];
                    string path = At(file);
                    int what = random.Next(6);
                    log.Add(step + ": " + what + " " + file);

                    switch (what)
                    {
                        case 0:
                        case 1:
                            if (!File.Exists(path))
                            {
                                Cuix(file, group);
                            }

                            model.LoadCustomization(path);
                            break;
                        case 2:
                            model.UnloadCustomization(random.Next(2) == 0 ? group : path);
                            break;
                        case 3:
                            File.Delete(path);
                            break;
                        case 4:
                            // A newer file of the same name.
                            new CuixFiles(group)
                                .Macro("ID_A", "step " + step, "^C^CLINE")
                                .Menu("PM", "M", null, CuixFiles.Item("x", "ID_A"))
                                .Write(path);
                            break;
                        default:
                            model = Window();
                            model.LoadKeptCustomizations();
                            break;
                    }

                    string said = string.Join("\n", log.Skip(Math.Max(0, log.Count - 12)));
                    IReadOnlyList<CadCustomization> groups = model.Customizations.Groups;
                    Assert.True(
                        groups.Select(g => g.Name).Distinct().Count() == groups.Count,
                        "a group twice\n" + said
                    );
                    Assert.True(
                        groups.All(g => model.Settings.CustomizationFiles.Contains(g.Path)),
                        "a loaded file is not kept\n" + said
                    );
                    Assert.True(
                        model.Settings.CustomizationFiles.Distinct(StringComparer.OrdinalIgnoreCase).Count()
                            == model.Settings.CustomizationFiles.Count,
                        "a file kept twice\n" + said
                    );
                    Assert.True(
                        model
                            .PluginTabs.OfType<CadToolRibbonTab>()
                            .Select(t => t.TabHeader)
                            .SequenceEqual(groups.Select(g => g.Name)),
                        "tabs\n" + said
                    );

                    // After a start, what is kept and still there is what is loaded.
                    if (what > 4)
                    {
                        Assert.True(
                            model
                                .Settings.CustomizationFiles.Where(File.Exists)
                                .OrderBy(f => f)
                                .SequenceEqual(groups.Select(g => g.Path).OrderBy(f => f)),
                            "kept and loaded differ after a start\n" + said
                        );
                    }
                }
            });

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LoadAndRemember(MainViewModel model, string path, List<WeakReference> read)
        {
            Assert.True(Load(model, path));
            read.Add(new WeakReference(model.Customizations.Groups.Single().Cuix));
        }

        [Fact]
        public void TenReloads_LeaveNothingOfTheEarlierOnesAlive() =>
            OnWindowThread(() =>
            {
                MainViewModel model = Window();
                var read = new List<WeakReference>();

                for (int i = 0; i < 10; i++)
                {
                    new CuixFiles("TOOL")
                        .Macro("ID_A", "step " + i, "^C^CLINE")
                        .Panel("p", "P", CuixFiles.Row(CuixFiles.Button("ID_A")))
                        .Tab("T", "Tab", "p")
                        .Menu("PM", "M", null, CuixFiles.Item("x", "ID_A"))
                        .Write(At("tool.cuix"));
                    LoadAndRemember(model, At("tool.cuix"), read);
                }

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                Assert.Equal(1, read.Count(r => r.IsAlive));
                GC.KeepAlive(model);
            });

        [Fact]
        public void AKeptFileChangedOnDisk_InAFolderNotTrusted_IsAskedAboutAgain() =>
            OnWindowThread(() =>
            {
                string path = Cuix("tool.cuix", "TOOL");
                MainViewModel first = Window(secureLoad: 1);
                first.LoadSecurity.Ask = _ => CadLoadAnswer.AlwaysLoad;
                Assert.True(Load(first, path));
                first.FlushSettings();

                MainViewModel second = Window(secureLoad: 1);
                int asked = 0;
                second.LoadSecurity.Ask = _ =>
                {
                    asked++;
                    return CadLoadAnswer.DoNotLoad;
                };
                second.LoadKeptCustomizations();
                Assert.Equal(0, asked);
                Assert.Single(Loaded(second));

                new CuixFiles("TOOL")
                    .Macro("ID_A", "other", "^C^CCIRCLE")
                    .Menu("PM", "M", null, CuixFiles.Item("x", "ID_A"))
                    .Write(path);
                MainViewModel third = Window(secureLoad: 1);
                third.LoadSecurity.Ask = second.LoadSecurity.Ask;
                third.LoadKeptCustomizations();

                Assert.Equal(1, asked);
                Assert.Empty(Loaded(third));
                Assert.Contains(path + " was not loaded: it is not in a trusted folder.", third.History);

                MainViewModel strict = Window(secureLoad: 2);
                strict.LoadKeptCustomizations();
                Assert.Empty(Loaded(strict));
            });

        // A grey .png of zeros, written as it is compressed so that the test itself holds only what the file does.
        private static byte[] GreyPng(int size)
        {
            uint Crc(byte[] bytes)
            {
                uint crc = 0xFFFFFFFF;

                foreach (byte b in bytes)
                {
                    crc ^= b;

                    for (int i = 0; i < 8; i++)
                    {
                        crc = (crc >> 1) ^ (0xEDB88320 & (uint)-(int)(crc & 1));
                    }
                }

                return ~crc;
            }

            byte[] Big(uint value) =>
                new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };

            void Chunk(Stream to, string name, byte[] data)
            {
                byte[] all = System.Text.Encoding.ASCII.GetBytes(name).Concat(data).ToArray();
                to.Write(Big((uint)data.Length), 0, 4);
                to.Write(all, 0, all.Length);
                to.Write(Big(Crc(all)), 0, 4);
            }

            using var pixels = new MemoryStream();
            pixels.WriteByte(0x78);
            pixels.WriteByte(0x9C);

            using (var deflate = new DeflateStream(pixels, CompressionLevel.Optimal, true))
            {
                // Each row is its filter byte and its pixels.
                var row = new byte[size + 1];

                for (int y = 0; y < size; y++)
                {
                    deflate.Write(row, 0, row.Length);
                }
            }

            // The check of zlib over nothing but zeros: 1 in the low half, the count of bytes in the high.
            long count = (long)size * (size + 1);
            pixels.Write(Big((uint)((count % 65521 << 16) | 1)), 0, 4);

            using var png = new MemoryStream();
            png.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
            Chunk(png, "IHDR", Big((uint)size).Concat(Big((uint)size)).Concat(new byte[] { 8, 0, 0, 0, 0 }).ToArray());
            Chunk(png, "IDAT", pixels.ToArray());
            Chunk(png, "IEND", Array.Empty<byte>());
            return png.ToArray();
        }

        [Fact]
        public void APictureOfTwentyThousandPixels_IsNotDecoded() =>
            OnWindowThread(() =>
            {
                byte[] bytes = GreyPng(20000);
                // Small enough for the reader to take it: 400 MB of pixels in under 1 MB.
                Assert.InRange(bytes.Length, 1, 1024 * 1024);
                Assert.NotNull(CuixRibbon.Decode(GreyPng(16), "TOOL", "small.png"));
                GC.Collect();
                long before = Process.GetCurrentProcess().PeakWorkingSet64;

                BitmapSource decoded = CuixRibbon.Decode(bytes, "TOOL", "big.png");

                Assert.Null(decoded);
                long grown = Process.GetCurrentProcess().PeakWorkingSet64 - before;
                Assert.True(grown < 200L << 20, (grown >> 20) + " MB");
            });
    }
}
