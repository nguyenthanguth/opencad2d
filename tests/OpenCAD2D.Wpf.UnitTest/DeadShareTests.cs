using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using OpenCAD2D;
using OpenCAD2D.SheetSets;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A menu or a dialog that looks into a folder on a share that is gone: the window is not held for the 20 seconds Windows
    /// takes to give up, and clicking again starts nothing more. The share is a folder of the test that a slow probe names a
    /// server, never a real one.
    /// </summary>
    public sealed class DeadShareTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c39-" + Guid.NewGuid().ToString("N"));
        private readonly string _share;
        private readonly ManualResetEventSlim _answer = new ManualResetEventSlim(false);
        private readonly Func<string, string> _serverOf = CadShareProbe.Shared.ServerOf;
        private readonly Func<string, bool> _reach = CadShareProbe.Shared.Reach;
        private int _asked;

        public DeadShareTests()
        {
            _share = Path.Combine(_folder, "share");
            Directory.CreateDirectory(_share);
            Func<string, string> serverOf = _serverOf;
            Func<string, bool> reach = _reach;
            string share = _share;
            CadShareProbe.Shared.ServerOf = path =>
                path.StartsWith(share, StringComparison.OrdinalIgnoreCase) ? share : serverOf(path);
            CadShareProbe.Shared.Reach = server =>
            {
                if (server != share)
                {
                    return reach(server);
                }

                Interlocked.Increment(ref _asked);
                _answer.Wait(60000);
                return true;
            };
        }

        public void Dispose()
        {
            _answer.Set();
            CadShareProbe.Shared.ServerOf = _serverOf;
            CadShareProbe.Shared.Reach = _reach;
            Directory.Delete(_folder, true);
        }

        private string Put(string name)
        {
            string path = Path.Combine(_share, name);
            File.WriteAllText(path, "AutoCAD-86 shapes 1.0");
            return path;
        }

        [Fact]
        public void TheProbeWaitsOnce_AndAsksTheServerOnceWhileItIsSilent()
        {
            var probe = new CadShareProbe(TimeSpan.MaxValue) { ServerOf = p => "server" };
            int asked = 0;
            probe.Reach = s =>
            {
                Interlocked.Increment(ref asked);
                _answer.Wait(60000);
                return true;
            };

            Assert.False(probe.Answers("a"));
            for (int i = 0; i < 20; i++)
            {
                Assert.False(probe.Answers("b"));
            }

            Assert.Equal(1, asked);
            _answer.Set();
            Assert.True(SpinWait.SpinUntil(() => probe.Answers("c"), 30000));
            Assert.Equal(1, asked);
        }

        [Fact]
        public async Task TheTemplateMenuOpensAtOnce_AndTheTemplatesComeWhenTheFolderIsRead()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };
            GlobalSettings settings = model.Settings.Clone();
            settings.TemplateFolder = _share;
            model.ApplySettings(settings);
            string found = Path.Combine(_share, "mm.dwt");
            int reads = 0;
            model.TemplateReader = (named, folder) =>
            {
                Interlocked.Increment(ref reads);
                _answer.Wait(60000);
                return (null, new[] { found });
            };

            IReadOnlyList<CadMenuItemViewModel> first = null;
            Task<IReadOnlyList<CadMenuItemViewModel>> rest = null,
                restAgain = null;
            first = model.StartTemplateMenuAtOnce(out rest);
            model.StartTemplateMenuAtOnce(out restAgain);

            // Returned while the read is still held: the menu did not wait for the folder.
            Assert.False(_answer.IsSet);
            Assert.Equal(
                new[] { "Reading the template folder…", "Browse templates…  ·  Ctrl+Shift+N" },
                first.Where(i => !i.IsSeparator).Select(i => i.Header)
            );
            Assert.False(first[0].IsEnabled);
            Assert.NotNull(rest);
            Assert.NotNull(restAgain);
            _answer.Set();
            Assert.Contains(await rest, i => i.Header == "mm.dwt");
            Assert.Contains(await restAgain, i => i.Header == "mm.dwt");

            // Two clicks, one read.
            Assert.Equal(1, reads);

            // What was read is known the next time, also while the folder is read again.
            _answer.Reset();
            IReadOnlyList<CadMenuItemViewModel> known = model.StartTemplateMenuAtOnce(out rest);
            Assert.Contains(known, i => i.Header == "mm.dwt");
            _answer.Set();
            await rest;
        }

        [Fact]
        public void TheMenuFilledAgainKeepsTheItemsThatStay()
        {
            // An item taken out of an open menu takes the keyboard focus and the chosen row with it.
            Exception failed = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    int ran = 0;
                    CadMenuItemViewModel Item(string header, bool? ticked = null) =>
                        new CadMenuItemViewModel(header, () => ran++, isChecked: ticked);

                    ContextMenu menu = CadMenus.Make(new[] { Item("b.dwt"), Item("Reading"), Item("Browse") });
                    object b = menu.Items[0],
                        browse = menu.Items[2];

                    CadMenus.Refill(
                        menu,
                        new[] { Item("a.dwt"), Item("b.dwt", true), CadMenuItemViewModel.Separator(), Item("Browse") }
                    );

                    Assert.Equal(
                        new[] { "a.dwt", "b.dwt", null, "Browse" },
                        menu.Items.Cast<object>().Select(i => (i as MenuItem)?.Header as string)
                    );
                    Assert.Same(b, menu.Items[1]);
                    Assert.Same(browse, menu.Items[3]);
                    Assert.True(((MenuItem)menu.Items[1]).IsChecked);
                    ((MenuItem)menu.Items[3]).Command.Execute(null);
                    Assert.Equal(1, ran);
                }
                catch (Exception exception)
                {
                    failed = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failed);
        }

        [Fact]
        public void APlotStyleListDoesNotWaitForASilentShare()
        {
            Put("office.ctb");
            List<string> list = null;

            list = PlotDialogViewModel.StyleSheetsOf(_share, false, null);

            Assert.DoesNotContain("office.ctb", list);
            _answer.Set();
            Assert.True(
                SpinWait.SpinUntil(
                    () => PlotDialogViewModel.StyleSheetsOf(_share, false, null).Contains("office.ctb"),
                    30000
                )
            );
        }

        [Fact]
        public void TheStylesManagerDoesNotWaitForASilentShare()
        {
            Put("office.ctb");

            var list = new PlotStylesManagerViewModel(_share, false);

            Assert.Empty(list.Items);
            _answer.Set();
            Assert.True(
                SpinWait.SpinUntil(
                    () =>
                    {
                        list.Refresh();
                        return list.Items.Count == 1;
                    },
                    30000
                )
            );
        }

        [Fact]
        public void TheFontListDoesNotWaitForASilentShare()
        {
            Put("office.shx");

            Assert.Empty(TextStyleViewModel.ShxFiles(new[] { _share }));
            Assert.Empty(TextStyleViewModel.ShxFiles(new[] { _share }));
            Assert.Equal(1, _asked);
        }

        [Fact]
        public void TheDesignCenterDoesNotWaitForASilentShare()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };

            var palette = new DesignCenterViewModel(model, new[] { _share });

            Assert.DoesNotContain(palette.Roots, n => n.Path == _share);
        }

        [Fact]
        public void AShareThatTookLongIsWaitedForLongerTheNextTime()
        {
            var probe = new CadShareProbe(TimeSpan.Zero) { ServerOf = p => "server" };
            int asked = 0;
            probe.Reach = s =>
            {
                Thread.Sleep(Interlocked.Increment(ref asked) == 1 ? 2000 : 900);
                return true;
            };

            Assert.False(probe.Answers("a"));

            // It answered in 2 s, so 900 ms is waited for: not left out for as long as it is slow.
            Assert.True(SpinWait.SpinUntil(() => probe.Answers("b"), 30000));
        }

        [Fact]
        public void SelectTemplateAndTheStylesManagerSayThatTheFolderHasNotAnswered()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };
            GlobalSettings settings = model.Settings.Clone();
            settings.TemplateFolder = _share;
            model.ApplySettings(settings);
            SelectTemplateViewModel shown = null;
            model.ShowSelectTemplate = dialog =>
            {
                shown = dialog;
                return false;
            };

            model.NewDrawingChoosingTemplate();
            var styles = new PlotStylesManagerViewModel(_share, false);

            Assert.Contains("has not answered", shown.EmptyText);
            Assert.Contains("has not answered", styles.Summary);
            _answer.Set();
            Assert.True(
                SpinWait.SpinUntil(
                    () =>
                    {
                        styles.Refresh();
                        return !styles.Summary.Contains("has not answered");
                    },
                    30000
                )
            );
            model.NewDrawingChoosingTemplate();
            Assert.StartsWith("No template in this folder.", shown.EmptyText);
        }

        [Fact]
        public void TheHistoryOfDesignCenterDoesNotWaitForASilentShare()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };
            model.NoteDesignCenterVisit(Put("visited.dxf"));
            var palette = new DesignCenterViewModel(model, new string[0]);

            palette.Tab = "History";

            Assert.Empty(palette.Roots);
        }

        [Fact]
        public void TheSheetSetPaletteKeepsItsTreeWhileItsShareIsSilent()
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                var manager = new SheetSetManagerViewModel(new MainViewModel());
                Assert.True(manager.OpenSet(file.Path));
                SheetSetNodeViewModel sheet = manager.Rows.First(n => n.IsSheet && !n.IsMissing);
                File.Delete(sheet.Found.DrawingFile);
                Func<string, string> serverOf = CadShareProbe.Shared.ServerOf;
                CadShareProbe.Shared.ServerOf = path =>
                    path.StartsWith(kit.Folder, StringComparison.OrdinalIgnoreCase) ? _share : serverOf(path);

                // As the window does each time it is activated, and as a click on a sheet does.
                manager.Refresh();
                sheet.IsSelected = true;

                Assert.False(sheet.IsMissing);
                Assert.DoesNotContain(manager.Details, d => d.Value.Contains("does not exist"));
                Assert.Contains(manager.Details, d => d.Value.Contains("has not answered"));
                _answer.Set();
                Assert.True(
                    SpinWait.SpinUntil(
                        () =>
                        {
                            manager.Refresh();
                            return sheet.IsMissing;
                        },
                        30000
                    )
                );
            }
        }

        [Fact]
        public void SelectTemplateAndItsFileDialogsDoNotWaitForASilentShare()
        {
            Put("mm.dwt");
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };
            GlobalSettings settings = model.Settings.Clone();
            settings.TemplateFolder = _share;
            model.ApplySettings(settings);
            SelectTemplateViewModel shown = null;
            model.ShowSelectTemplate = dialog =>
            {
                shown = dialog;
                return false;
            };

            model.NewDrawingChoosingTemplate();

            Assert.Empty(shown.Templates);
            Assert.Null(CadFolderDialog.ExistingFolder(_share));
            Assert.Null(CadGetFileDialog.SafeExistingDirectory(Path.Combine(_share, "a.dxf")));
        }
    }
}
