using System;
using System.IO;
using System.IO.Packaging;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The Start tab with recent drawings whose files are gone, on a share that is not there.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class StartTabSpeedTests
    {
        private static readonly DateTime Opened = new DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);

        [Fact]
        [Trait("Category", "Timing")]
        public void FiftyDrawings_SomeOnAShareThatIsGone_HoldTheWindowUpNotAtAll()
        {
            OnWindowThread(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                using var folder = new TestFolder();
                var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                GlobalSettings settings = model.Settings.Clone();
                settings.RecentFilesCount = 9;

                // Nine are listed at most unless pinned: the fifty are all pinned.

                for (int i = 0; i < 50; i++)
                {
                    string path =
                        i % 2 == 0
                            ? @"\\no-such-server\share\plan" + i + ".dxf"
                            : Path.Combine(folder.FullPath, "plan" + i + ".dxf");
                    settings.NoteFileOpened(path, Opened.AddMinutes(i));
                    settings.SetFilePinned(path, true);
                }

                var watch = System.Diagnostics.Stopwatch.StartNew();
                model.ApplySettings(settings);
                model.ShowRecentLargeCommand.Execute(null);
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    Layout(workspace);
                    model.RecentSort = 2;
                    model.RecentSearch = "plan1";
                    Layout(workspace);
                    Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), "took " + watch.Elapsed);
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TwentyFiveDrawingsOnAServerThatDoesNotAnswer_DoNotKeepTheOthersFromBeingRead()
        {
            OnWindowThread(() =>
            {
                using var folder = new TestFolder();
                var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                GlobalSettings settings = model.Settings.Clone();

                // An address of the block 10.255.255 that nothing answers; Windows takes some 20 s to give it up.
                string gone = @"\\10.255.255." + (2 + Math.Abs(Guid.NewGuid().GetHashCode() % 250)) + @"\share\";

                for (int i = 0; i < 50; i++)
                {
                    string name = "plan" + i + ".dxf";
                    string path = i % 2 == 0 ? gone + name : folder.Write(name, TestFiles.Room(out _, out _));
                    settings.NoteFileOpened(path, Opened.AddMinutes(i));
                    settings.SetFilePinned(path, true);
                }

                model.ApplySettings(settings);

                // As the cards ask: every file at once, those on the server first and last.
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var all = System.Linq.Enumerable.ToArray(
                    System.Linq.Enumerable.Select(model.RecentDocuments, d => (d.Path, Read: d.WhenRead()))
                );
                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), "asked in " + watch.Elapsed);

                foreach ((string path, System.Threading.Tasks.Task read) in all)
                {
                    if (!path.StartsWith(gone, StringComparison.Ordinal))
                    {
                        Assert.True(read.Wait(TimeSpan.FromSeconds(8)), path + " not read after " + watch.Elapsed);
                    }
                }

                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), "took " + watch.Elapsed);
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
