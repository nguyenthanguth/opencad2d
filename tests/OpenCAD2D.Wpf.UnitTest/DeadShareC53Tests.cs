using System;
using System.IO;
using System.Linq;
using System.Threading;
using OpenCAD2D;
using OpenCAD2D.SheetSets;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// QNEW, GETFILED, a file dropped on APPLOAD and the Sheet Set Manager on a share that is gone. The share is a folder of
    /// the test that the probe is told to take for a server, never a real one.
    /// </summary>
    public sealed class DeadShareC53Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c53-" + Guid.NewGuid().ToString("N"));
        private readonly string _share;
        private readonly ManualResetEventSlim _answer = new ManualResetEventSlim(false);
        private readonly Func<string, string> _serverOf = CadShareProbe.Shared.ServerOf;
        private readonly Func<string, bool> _reach = CadShareProbe.Shared.Reach;

        public DeadShareC53Tests()
        {
            _share = Path.Combine(_folder, "share");
            Directory.CreateDirectory(_share);
        }

        public void Dispose()
        {
            _answer.Set();
            CadShareProbe.Shared.ServerOf = _serverOf;
            CadShareProbe.Shared.Reach = _reach;
            Directory.Delete(_folder, true);
        }

        private void Silence(string folder)
        {
            Func<string, string> serverOf = _serverOf;
            Func<string, bool> reach = _reach;
            CadShareProbe.Shared.ServerOf = path =>
                path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) ? folder : serverOf(path);
            CadShareProbe.Shared.Reach = server =>
            {
                if (server != folder)
                {
                    return reach(server);
                }

                _answer.Wait(60000);
                return true;
            };
        }

        private MainViewModel Model() => new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };

        private static string Said(MainViewModel model) => string.Join("\n", model.History.Select(h => h.ToString()));

        [Fact]
        public void QnewWithItsTemplateOnASilentShare_TakesTheBuiltInOneAndSaysSo()
        {
            string template = Path.Combine(_share, "mm.dwt");
            var source = CadDocument.From(CadTemplate.CreateMetric(), "mm");
            source.SaveAs(Path.Combine(_folder, "mm.dwg"));
            File.Copy(Path.Combine(_folder, "mm.dwg"), template);
            MainViewModel model = Model();
            GlobalSettings settings = model.Settings.Clone();
            settings.QnewTemplate = template;
            model.ApplySettings(settings);
            Silence(_share);

            CadDocument made = model.NewDrawing();

            Assert.NotNull(made);
            Assert.DoesNotContain("Started from the template", Said(model));
            Assert.Contains("has not answered yet.", Said(model));
        }

        [Fact]
        public void GetfiledStartingOnASilentShare_OffersTheNameAlone()
        {
            Silence(_share);

            CadGetFileDialog.StartOf(
                new CadGetFileRequest("Open", Path.Combine(_share, "plan.dwg"), "dwg", 0),
                out string folder,
                out string name
            );

            Assert.Equal(string.Empty, folder);
            Assert.Equal("plan.dwg", name);
        }

        [Fact]
        public void AFileDroppedOnApploadFromASilentShare_IsSaidNotLoaded()
        {
            string lisp = Path.Combine(_share, "c53.lsp");
            File.WriteAllText(lisp, "(princ)");
            MainViewModel model = Model();
            model.NewDrawing();
            var appload = new AppLoadViewModel(model);
            Silence(_share);

            appload.LoadDropped(new[] { lisp });

            Assert.Contains("was not loaded. The server", Said(model));
        }

        [Fact]
        public void ASheetsDrawingOnAServerOfItsOwn_IsSaidNotAnswered()
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                var manager = new SheetSetManagerViewModel(Model());
                Assert.True(manager.OpenSet(file.Path));
                SheetSetNodeViewModel sheet = manager.Rows.First(n => n.IsSheet && !n.IsMissing);

                // The drawings lie on another server than the set: a folder of its own stands for it.
                string drawing = sheet.Found.DrawingFile;
                Silence(drawing);

                manager.Refresh();
                sheet = manager.Rows.First(n => n.Id == sheet.Id);
                sheet.IsSelected = true;

                Assert.True(sheet.IsMissing);
                Assert.Contains(manager.Details, d => d.Value.Contains("has not answered yet."));
            }
        }

        private string Drawing(string folder)
        {
            string file = Path.Combine(folder, "a.dwg");
            CadDocument.From(CadTemplate.CreateMetric(), "a").SaveAs(file);
            return file;
        }

        // A drawing whose Model space plots by a table of a plot style folder that does not answer.
        private CadDocument ByASilentTable(out string file)
        {
            file = Path.Combine(_folder, "site.dxf");
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "site");
            CadSpace space = document.ModelSpace;
            CadPlotSettings settings = CadPlotSettings.Read(document, space);
            settings.StyleSheet = "company.ctb";
            Assert.True(settings.ApplyTo(document, space).Succeeded);
            document.SaveAs(file);
            document.PlotStyleFolder = _share;
            Silence(_share);
            return document;
        }

        [Fact]
        public void OpenOfADrawingOnASilentShare_SaysSo()
        {
            string file = Drawing(_share);
            MainViewModel model = Model();
            Silence(_share);

            Assert.False(model.Open(file));

            Assert.Contains("Cannot open " + file + ": The server ", Said(model));
        }

        [Fact]
        public void ADrawingDroppedFromASilentShare_IsSaidNotOpened()
        {
            string file = Drawing(_share);
            MainViewModel model = Model();
            model.NewDrawing();
            Silence(_share);

            model.DropFiles(new[] { file });

            Assert.Contains("a.dwg was not opened. The server ", Said(model));
            Assert.Empty(model.Document.ModelSpace.Block);
        }

        [Fact]
        public void ThePlotDialogsNote_SaysTheTableIsNotRead()
        {
            CadDocument document = ByASilentTable(out _);
            var job = new CadPlotJob(
                document.ModelSpace,
                CadPlotSettings.Read(document, document.ModelSpace),
                DisplayBox.Empty,
                null
            );
            var dialog = new PlotDialogViewModel(document, job, false, new IPlotPrinter[0]);

            Assert.Equal(
                "The plot style table company.ctb is not read: The server "
                    + _share
                    + " has not answered yet. The plot is made without it.",
                dialog.StyleNote
            );
        }

        [Fact]
        public void ThePlotDialogOfADrawingOnASilentShare_ListsTheFoldersTables_AndIsNotHeld()
        {
            string tables = Path.Combine(_folder, "styles");
            Directory.CreateDirectory(tables);
            File.WriteAllText(Path.Combine(tables, "office.ctb"), string.Empty);
            string file = Drawing(_share);
            CadDocument document = CadDocument.Open(file);
            document.PlotStyleFolder = tables;
            var job = new CadPlotJob(
                document.ModelSpace,
                CadPlotSettings.Read(document, document.ModelSpace),
                DisplayBox.Empty,
                null
            );
            int asked = 0;
            Silence(_share);
            Func<string, bool> reach = CadShareProbe.Shared.Reach;
            CadShareProbe.Shared.Reach = server =>
            {
                if (server == _share)
                {
                    Interlocked.Increment(ref asked);
                }

                return reach(server);
            };

            var dialog = new PlotDialogViewModel(document, job, false, new IPlotPrinter[0]);
            dialog.StyleSheet = "monochrome.ctb";

            Assert.Contains("office.ctb", dialog.StyleSheets);
            _ = dialog.StyleTable;
            _ = dialog.StyleNote;
            Assert.Equal(1, asked);
        }

        [Fact]
        public void PublishWithATableOfASilentShare_SaysSoForTheSheet()
        {
            CadDocument current = ByASilentTable(out string site);
            var list = new CadPublishList(current);
            list.Options.IncludeLayouts = false;
            list.Options.FileName = Path.Combine(_folder, "set.pdf");
            list.AddDrawing(site, out string problem);
            Assert.Null(problem);

            CadPublishResult result = CadPublisher.Publish(list, null);

            Assert.Contains(result.Messages, m => m.Contains("company.ctb is not read: The server "));
            Assert.DoesNotContain(result.Messages, m => m.Contains("is not in the plot style folder"));
        }

        [Fact]
        public void ASheetSetOnASilentShare_IsNotOpened()
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                MainViewModel model = Model();
                var manager = new SheetSetManagerViewModel(model);
                Silence(kit.Folder);

                Assert.False(manager.OpenSet(file.Path));
                Assert.Contains("has not answered yet.", Said(model));
            }
        }
    }
}
