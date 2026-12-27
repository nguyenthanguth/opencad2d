using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Start tab's contents (design StartTab): the recent drawings searched by name and folder and sorted, the pinned ones
    /// first, the templates under New, and files that are gone holding nobody up.
    /// </summary>
    public class StartTabTests
    {
        private static readonly DateTime Opened = new DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);

        private static MainViewModel Model(TestFolder folder, params (string Name, int Kilobytes)[] files)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            GlobalSettings settings = model.Settings.Clone();

            for (int i = 0; i < files.Length; i++)
            {
                string path = Path.Combine(folder.FullPath, files[i].Name);
                Directory.CreateDirectory(Path.GetDirectoryName(path));

                if (files[i].Kilobytes > 0)
                {
                    File.WriteAllBytes(path, new byte[files[i].Kilobytes * 1024]);
                }

                settings.NoteFileOpened(path, Opened.AddMinutes(i));
            }

            model.ApplySettings(settings);
            return model;
        }

        private static string[] Names(System.Collections.Generic.IEnumerable<RecentDocumentViewModel> files) =>
            files.Select(f => f.Name).ToArray();

        [Fact]
        public async System.Threading.Tasks.Task TheSearchLeavesTheNameOrFolderTyped_AndTheSortKeepsThePinnedFirst()
        {
            using var folder = new TestFolder();
            MainViewModel model = Model(
                folder,
                ("house\\plan.dxf", 3),
                ("house\\section.dxf", 9),
                ("site\\axis.dxf", 1),
                ("site\\gone.dxf", 0)
            );

            Assert.Equal(new[] { "gone.dxf", "axis.dxf", "section.dxf", "plan.dxf" }, Names(model.StartRecent));
            model.RecentSearch = "SITE";
            Assert.Equal(new[] { "gone.dxf", "axis.dxf" }, Names(model.StartRecent));
            model.RecentSearch = "sect";
            Assert.Equal(new[] { "section.dxf" }, Names(model.StartRecent));
            model.RecentSearch = "nothing of this";
            Assert.True(model.IsStartSearchEmpty);
            model.RecentSearch = string.Empty;

            model.RecentSort = 1;
            Assert.Equal(new[] { "axis.dxf", "gone.dxf", "plan.dxf", "section.dxf" }, Names(model.StartRecent));
            model.RecentSort = 2;
            await model.RecentSorted;
            Assert.Equal(new[] { "section.dxf", "plan.dxf", "axis.dxf", "gone.dxf" }, Names(model.StartRecent));

            model.RecentDocuments.Single(d => d.Name == "axis.dxf").PinCommand.Execute(null);
            await model.RecentSorted;
            Assert.Equal(new[] { "axis.dxf" }, Names(model.StartPinned));
            Assert.Equal(new[] { "section.dxf", "plan.dxf", "gone.dxf" }, Names(model.StartRecent));

            // The sort is kept in the settings.
            Assert.Equal(2, model.Settings.RecentSort);
        }

        [Fact]
        public void TheTemplateList_TicksQnewsOwn_AndEndsWithBrowse()
        {
            using var folder = new TestFolder();
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            File.WriteAllText(Path.Combine(folder.FullPath, "A1 sheet.dwt"), string.Empty);
            File.WriteAllText(Path.Combine(folder.FullPath, "mm.dwt"), string.Empty);
            GlobalSettings settings = model.Settings.Clone();
            settings.TemplateFolder = folder.FullPath;
            settings.QnewTemplate = "mm.dwt";
            model.ApplySettings(settings);

            var items = model.StartTemplateMenu();

            Assert.Equal(
                new[] { "A1 sheet.dwt", "mm.dwt", string.Empty, "Browse templates…  ·  Ctrl+Shift+N" },
                items.Select(i => i.Header).ToArray()
            );
            Assert.Equal(new[] { false, true }, items.Take(2).Select(i => i.IsChecked).ToArray());
        }

        [Fact]
        public void EscEmptiesTheSearch_PPinsThePicture_AndThePictureIsDrawn()
        {
            OnWindowThread(() =>
            {
                using var folder = new TestFolder();
                _ = PackUriHelper.UriSchemePack;
                MainViewModel model = Model(
                    folder,
                    ("house\\Plan.dxf", 3),
                    ("house\\Details.dxf", 2),
                    ("house\\Section A.dxf", 9),
                    ("house\\Elevation north.dxf", 1),
                    ("house\\Roof.dxf", 1),
                    ("house\\Stair 1.dxf", 1),
                    ("house\\Foundation.dxf", 1),
                    ("site\\Site.dxf", 1),
                    ("site\\Survey.dxf", 1)
                );
                model.RecentDocuments.Single(d => d.Name == "Plan.dxf").PinCommand.Execute(null);
                model.RecentDocuments.Single(d => d.Name == "Details.dxf").PinCommand.Execute(null);
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    Layout(workspace);
                    var start = (CadStartTab)workspace.FindName("StartScreenScroll");
                    var search = (TextBox)start.FindName("SearchBox");
                    search.Text = "plan";
                    Assert.Equal("plan", model.RecentSearch);
                    Assert.True(start.HandleKey(Key.Escape, search));
                    Assert.Equal(string.Empty, model.RecentSearch);

                    RecentDocumentViewModel roof = model.RecentDocuments.Single(d => d.Name == "Roof.dxf");
                    var card = new Button { DataContext = roof };
                    Assert.True(start.HandleKey(Key.P, card));
                    Assert.Contains("Roof.dxf", Names(model.StartPinned));
                    model.RecentDocuments.Single(d => d.Name == "Roof.dxf").PinCommand.Execute(null);

                    model.ShowRecentLargeCommand.Execute(null);
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        private static void Layout(FrameworkElement element)
        {
            element.Measure(new Size(1400, 760));
            element.Arrange(new Rect(0, 0, 1400, 760));
            element.UpdateLayout();
        }

        private static void OnWindowThread(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }
    }
}
