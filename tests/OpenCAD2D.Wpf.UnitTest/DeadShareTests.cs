using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
