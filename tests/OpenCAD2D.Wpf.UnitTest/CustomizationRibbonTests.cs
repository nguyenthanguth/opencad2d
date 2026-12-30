using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Plugins;
using OpenCAD2D.Tests;
using OpenCAD2D.Wpf.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The customization files of tools in the window (M32): CUILOAD, their tabs and the panel Menus, the macros a click runs,
    /// CUIUNLOAD, what is loaded again at the next start and what a .bundle brings.
    /// </summary>
    public sealed class CustomizationRibbonTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m32w-" + Guid.NewGuid().ToString("N"));

        public CustomizationRibbonTests() => Directory.CreateDirectory(_folder);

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
            string room = At("room.dxf");

            if (!File.Exists(room))
            {
                TestFiles.Room(out _, out _).Save(room);
            }

            Assert.True(model.Open(room));
            return model;
        }

        private static void Type(MainViewModel model, params string[] lines)
        {
            foreach (string line in lines)
            {
                model.Session.Feed(line);
            }
        }

        private static List<CadToolRibbonTab> Tabs(MainViewModel model) =>
            model.PluginTabs.OfType<CadToolRibbonTab>().ToList();

        private static List<ToolRibbonItemViewModel> Items(ToolRibbonPanelViewModel panel) =>
            panel.Rows.SelectMany(r => r.Items).ToList();

        private static int Circles(MainViewModel model) =>
            model.Document.Database.ModelSpace.OfType<DxfCircle>().Count();

        [Fact]
        public void CuiLoad_ShowsATabOfTheGroup_WhoseMenusRunTheirMacros() =>
            OnWindowThread(() =>
            {
                string path = CuixFiles.Steelwork().Write(At("steelwork.cuix"));
                MainViewModel model = Window();

                Type(model, "CUILOAD", path);

                Assert.Contains("Customization group STEELWORK loaded: 2 menus, 4 commands.", model.Session.History);
                CadToolRibbonTab tab = Assert.Single(Tabs(model));
                Assert.Equal("STEELWORK", tab.TabHeader);
                Assert.Equal("STEELWORK", model.UnloadableCustomizationOf(tab).Name);
                ToolRibbonPanelViewModel panel = Assert.Single(tab.View.Panels);
                Assert.Equal("Menus", panel.Title);
                List<ToolRibbonItemViewModel> menus = Items(panel);
                Assert.Equal(new[] { "Members", "Help" }, menus.Select(m => m.Text));
                Assert.All(menus, m => Assert.True(m.IsLarge && m.HasImage && !m.IsSplit));
                Assert.Equal(new[] { "Column", "Beam", "", "Bolt groups" }, menus[0].Choices.Select(c => c.Text));
                Assert.True(menus[0].Choices[2].IsSeparator);

                int before = Circles(model);
                menus[0].Choices[0].Run();

                Assert.Equal(before + 1, Circles(model));
                Assert.False(model.Session.IsRunning);
                menus[0].Choices[3].Children.Single().Run();
                Assert.Equal(before + 2, Circles(model));
                Assert.Equal("CIRCLE", model.Document.NextUndo.Name);
                model.Document.Undo();
                Assert.Equal(before + 1, Circles(model));
                model.Document.Redo();
                Assert.Equal(before + 2, Circles(model));

                menus[1].Choices[0].Run();
                Assert.Contains(model.Session.History, l => l.Contains("Unknown command \"NOSUCHCOMMAND\""));
            });

        [Fact]
        public void WhatCuiLoadBrought_ComesBackAtTheNextStart_UntilCuiUnload() =>
            OnWindowThread(() =>
            {
                string path = CuixFiles.Steelwork().Write(At("steelwork.cuix"));
                MainViewModel first = Window();
                Type(first, "MENULOAD", path);
                Assert.Equal(new[] { path }, GlobalSettings.Load(At("settings.json")).CustomizationFiles);

                MainViewModel second = Window();
                second.LoadKeptCustomizations();

                Assert.Single(Tabs(second));
                Type(second, "CUIUNLOAD", "STEELWORK");
                Assert.Empty(Tabs(second));
                Assert.Contains("Customization group STEELWORK unloaded.", second.Session.History);
                Assert.Empty(GlobalSettings.Load(At("settings.json")).CustomizationFiles);
                Type(second, "MENUUNLOAD", "STEELWORK");
                Assert.Contains("Customization group STEELWORK is not loaded.", second.Session.History);
            });

        [Fact]
        public void AKeptFile_IsLoadedOnceTheWindowIsUp_AndNotSaidTwice() =>
            OnWindowThread(() =>
            {
                string path = CuixFiles.Steelwork().Write(At("steelwork.cuix"));
                Type(Window(), "CUILOAD", path);
                var manager = new CadPluginManager(
                    new CadPluginAssemblyLoader(),
                    At("Plugins"),
                    At("plugins.json"),
                    At("copies")
                );
                MainViewModel model = Window();

                try
                {
                    model.UsePlugins(manager, loadAtStart: true);

                    Assert.Empty(Tabs(model));
                    Pump();
                    Assert.Single(Tabs(model));

                    // A tool that loaded it as it started: nothing more is said.
                    model.LoadKeptCustomizations();
                    Assert.DoesNotContain(model.History, l => l.Contains("loaded already"));
                }
                finally
                {
                    manager.Dispose();
                }
            });

        private static void Pump()
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(
                DispatcherPriority.ContextIdle,
                new Action(() => frame.Continue = false)
            );
            Dispatcher.PushFrame(frame);
        }

        [Fact]
        public void AFileThatIsGone_IsSaidAtTheStart_KeptAndForgottenByCuiUnload() =>
            OnWindowThread(() =>
            {
                string path = CuixFiles.Steelwork().Write(At("steelwork.cuix"));
                Type(Window(), "CUILOAD", path);
                File.Delete(path);

                MainViewModel model = Window();
                model.LoadKeptCustomizations();

                Assert.Contains("Customization file " + path + " was not found.", model.History);
                Assert.Single(model.Settings.CustomizationFiles);
                Type(model, "CUIUNLOAD", "steelwork.cuix");
                Assert.Empty(model.Settings.CustomizationFiles);
            });

        [Fact]
        public void ANewerFileOfTheGroup_TakesItsPlace_AndTheTabShownStaysShown() =>
            OnWindowThread(() =>
            {
                MainViewModel model = Window();
                Type(model, "CUILOAD", CuixFiles.Steelwork().Write(At("steelwork.cuix")));
                Type(
                    model,
                    "CUILOAD",
                    new CuixFiles("OTHER")
                        .Macro("ID_A", "Alpha", "^C^CLINE")
                        .Menu("PM", "Other", null, CuixFiles.Item("Alpha", "ID_A"))
                        .Write(At("other.cuix"))
                );
                model.SelectedTab = Tabs(model)[0];

                Type(model, "CUILOAD", CuixFiles.Steelwork().Macro("ID_New", "New", "LINE").Write(At("newer.cuix")));

                Assert.Equal(new[] { "STEELWORK", "OTHER" }, Tabs(model).Select(t => t.TabHeader));
                Assert.Same(Tabs(model)[0], model.SelectedTab);
                Assert.Equal(new[] { At("newer.cuix"), At("other.cuix") }, model.Settings.CustomizationFiles);
            });

        [Fact]
        public void TheRibbonOfTheFile_StandsAsDrawn_WithMenusLast() =>
            OnWindowThread(() =>
            {
                var file = new CuixFiles("STEEL")
                    .Macro("ID_A", "Alpha", "^C^C_CIRCLE;0,0;1;", help: "The help of alpha")
                    .Macro("ID_B", "Beta", "^C^C_CIRCLE;0,0;2;")
                    .Panel(
                        "P1",
                        "Members",
                        CuixFiles.Row(
                            CuixFiles.Button("ID_A", "LargeWithText", "Alpha"),
                            CuixFiles.SubPanel(
                                CuixFiles.Row(CuixFiles.Button("ID_B", "SmallWithText", "Beta")),
                                CuixFiles.Row(CuixFiles.Toggle("ID_B", "Snap")),
                                CuixFiles.Row(
                                    CuixFiles.Split(
                                        "Bolts",
                                        "SplitFollow",
                                        CuixFiles.Button("ID_A", "SmallWithText", "Two"),
                                        CuixFiles.Button("ID_B", "SmallWithText", "Four")
                                    )
                                )
                            )
                        ),
                        CuixFiles.Break,
                        CuixFiles.Row(CuixFiles.Button("ID_B", "SmallWithoutText", "Slid"))
                    )
                    .Panel("P2", "Lists", CuixFiles.Row(CuixFiles.Button("ID_B")))
                    .Tab("T1", "Steel plan", "P1", "P2")
                    .Tab("T2", "Steel lists", "P2")
                    .Menu("PM", "Members", null, CuixFiles.Item("Alpha", "ID_A"));
                MainViewModel model = Window();

                Type(model, "CUILOAD", file.Write(At("steel.cuix")));

                Assert.Equal(new[] { "Steel plan", "Steel lists" }, Tabs(model).Select(t => t.TabHeader));
                IReadOnlyList<ToolRibbonPanelViewModel> panels = Tabs(model)[0].View.Panels;
                Assert.Equal(new[] { "Members", "Lists", "Menus" }, panels.Select(p => p.Title));
                Assert.Equal(new[] { "Lists" }, Tabs(model)[1].View.Panels.Select(p => p.Title));
                List<ToolRibbonItemViewModel> row = Items(panels[0]);
                Assert.Equal("Alpha", row[0].ToolTipInfo.Title);
                Assert.Equal("The help of alpha", row[0].ToolTipInfo.Content);
                Assert.True(panels[0].HasSlideOut);
                List<ToolRibbonItemViewModel> small = row[1].Rows.SelectMany(r => r.Items).ToList();
                Assert.Equal(3, small.Count);

                // A toggle stays down until clicked again.
                small[1].RunCommand.Execute(null);
                Assert.True(small[1].IsChecked);
                small[1].RunCommand.Execute(null);
                Assert.False(small[1].IsChecked);

                // A split button that follows shows the one picked and runs it.
                ToolRibbonItemViewModel split = small[2];
                Assert.True(split.IsSplit);
                Assert.Equal("Two", split.Text);
                split.Choices[1].Run();
                Assert.Equal("Four", split.Text);
                int before = Circles(model);
                split.RunCommand.Execute(null);
                Assert.Equal(before + 1, Circles(model));
                Assert.Equal(2.0, model.Document.Database.ModelSpace.OfType<DxfCircle>().Last().Radius, 9);

                ToolRibbonItemViewModel menus = Assert.Single(Items(panels[2]));
                Assert.Equal("Menus", menus.Text);
                Assert.Equal("Members", Assert.Single(menus.Choices).Text);
                Assert.Equal("Alpha", menus.Choices[0].Children.Single().Text);
            });

        [Fact]
        public void APicture_IsReadWithItsClearColour_AndWhereThereIsNoneALetterStands() =>
            OnWindowThread(() =>
            {
                var file = new CuixFiles("ICONS")
                    .Macro("ID_A", "Alpha", "^C^CLINE", "a.bmp", "a.bmp")
                    .Macro("ID_B", "Beta", "^C^CLINE", "RCDATA_16_LINE", "RCDATA_32_LINE")
                    .Macro("ID_C", "Gamma", "^C^CLINE", "c.png", "c.png")
                    .Part("a.bmp", Bmp())
                    .Part("c.png", Png())
                    .Panel(
                        "P",
                        "P",
                        CuixFiles.Row(CuixFiles.Button("ID_A"), CuixFiles.Button("ID_B"), CuixFiles.Button("ID_C"))
                    )
                    .Tab("T", "Icons", "P");
                MainViewModel model = Window();

                Type(model, "CUILOAD", file.Write(At("icons.cuix")));

                List<ToolRibbonItemViewModel> row = Items(Tabs(model)[0].View.Panels[0]);
                var bmp = Assert.IsAssignableFrom<BitmapSource>(row[0].Image);
                var pixels = new byte[2 * 4];
                new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0).CopyPixels(
                    new System.Windows.Int32Rect(0, 0, 2, 1),
                    pixels,
                    8,
                    0
                );
                Assert.Equal(0, pixels[3]);
                Assert.Equal(new byte[] { 0, 0, 255, 255 }, pixels.Skip(4));
                Assert.IsType<DrawingImage>(row[1].Image);
                Assert.Equal(32, Assert.IsAssignableFrom<BitmapSource>(row[2].Image).PixelWidth);
            });

        [Fact]
        public void ABundlesCuix_ComesWithTheBundle_AndCuiUnloadLeavesIt() =>
            OnWindowThread(() =>
            {
                string bundle = At("Bundles/S.bundle");
                CuixFiles.Steelwork().Write(Path.Combine(bundle, "Contents", "s.cuix"));
                File.WriteAllText(
                    Path.Combine(bundle, "PackageContents.xml"),
                    "<ApplicationPackage Name=\"Stairs\"><Components>"
                        + "<ComponentEntry ModuleName=\"./Contents/s.cuix\"/></Components></ApplicationPackage>"
                );
                var manager = new CadPluginManager(
                    new CadPluginAssemblyLoader(),
                    At("Plugins"),
                    At("plugins.json"),
                    At("copies")
                );
                manager.BundleFolders.Add(At("Bundles"));
                MainViewModel model = Window();

                try
                {
                    model.UsePlugins(manager, loadAtStart: true);

                    Assert.Single(Tabs(model));
                    Assert.Empty(model.Settings.CustomizationFiles);
                    Type(model, "CUIUNLOAD", "STEELWORK");
                    Assert.Single(Tabs(model));
                    Assert.Null(model.UnloadableCustomizationOf(Tabs(model)[0]));
                    using var dialog = new AppLoadViewModel(model);
                    AppLoadRow row = dialog.Rows.Single(r => r.Name == "s.cuix");
                    Assert.Equal("Stairs: loaded", row.BadgeText);
                    Assert.False(row.CanChangeOn);
                }
                finally
                {
                    manager.Dispose();
                }
            });

        [Fact]
        public void AFileNotInATrustedFolder_IsNotLoadedUnderSecureLoad1() =>
            OnWindowThread(() =>
            {
                string path = CuixFiles.Steelwork().Write(At("steelwork.cuix"));
                MainViewModel model = Window(secureLoad: 1);

                Type(model, "CUILOAD", path);

                Assert.Contains(path + " was not loaded: it is not in a trusted folder.", model.Session.History);
                Assert.Empty(Tabs(model));
            });

        [Fact]
        public void TheDialog_LoadsAndUnloads() =>
            OnWindowThread(() =>
            {
                string path = CuixFiles.Steelwork().Write(At("steelwork.cuix"));
                MainViewModel model = Window();
                CustomizationsViewModel shown = null;
                model.ShowCustomizations = dialog =>
                {
                    shown = dialog;
                    return true;
                };

                model.Execute("CUILOAD");

                Assert.NotNull(shown);
                Assert.False(model.Session.IsRunning);
                Assert.False(shown.LoadCommand.CanExecute(null));
                shown.AskFile = typed => path;
                shown.BrowseCommand.Execute(null);
                shown.LoadCommand.Execute(null);
                CustomizationRow row = Assert.Single(shown.Groups);
                Assert.Equal("STEELWORK", row.Name);
                Assert.Equal(path, row.Where);
                Assert.Same(row, shown.Selected);
                shown.UnloadCommand.Execute(null);
                Assert.Empty(shown.Groups);
                Assert.Empty(Tabs(model));
                Assert.False(shown.UnloadCommand.CanExecute(null));
            });

        [Fact]
        public void AScript_IsAskedOnTheCommandLine_WhereTheWindowHasADialog() =>
            OnWindowThread(() =>
            {
                string path = CuixFiles.Steelwork().Write(At("with space", "steelwork.cuix"));
                MainViewModel model = Window();
                model.ShowCustomizations = dialog => throw new InvalidOperationException("no dialog in a routine");

                model.Execute("(command \"_.CUILOAD\" \"" + path.Replace('\\', '/') + "\")");

                Assert.Single(Tabs(model));
                model.Execute("(command \"_.CUIUNLOAD\" \"STEELWORK\")");
                Assert.Empty(Tabs(model));
            });

        private string At(string folder, string name) => Path.Combine(_folder, folder, name);

        // A 2 by 1 .bmp of 24 bits: AutoCAD's clear grey, then red.
        private static byte[] Bmp()
        {
            var bytes = new byte[54 + 8];
            bytes[0] = (byte)'B';
            bytes[1] = (byte)'M';
            BitConverter.GetBytes(bytes.Length).CopyTo(bytes, 2);
            BitConverter.GetBytes(54).CopyTo(bytes, 10);
            BitConverter.GetBytes(40).CopyTo(bytes, 14);
            BitConverter.GetBytes(2).CopyTo(bytes, 18);
            BitConverter.GetBytes(1).CopyTo(bytes, 22);
            BitConverter.GetBytes((short)1).CopyTo(bytes, 26);
            BitConverter.GetBytes((short)24).CopyTo(bytes, 28);
            new byte[] { 192, 192, 192, 0, 0, 255 }.CopyTo(bytes, 54);
            return bytes;
        }

        private static byte[] Png()
        {
            var pixels = new byte[32 * 32 * 4];
            var picture = BitmapSource.Create(32, 32, 96, 96, PixelFormats.Bgra32, null, pixels, 128);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));

            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                return stream.ToArray();
            }
        }
    }
}
