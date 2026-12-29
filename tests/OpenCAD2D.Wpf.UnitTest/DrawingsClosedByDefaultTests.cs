using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The DRAWINGS list closed until asked for (the file tabs show what is open): no rows made and no folder listed while it
    /// is closed, its rows there at once when it is shown, the drawings gone through as before, and a close button in its
    /// header.
    /// </summary>
    public sealed class DrawingsClosedByDefaultTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static string[] Files(MainViewModel model) =>
            model.FileRows.Where(r => !r.IsHeader).Select(r => Path.GetFileName(r.Path)).ToArray();

        [Fact]
        public void TheListIsClosedInANewWindow_AndAFolderIsNotReadForItUntilItIsShown()
        {
            string a = _folder.Write("a.dxf", TestFiles.Room(out _, out _));
            var model = new MainViewModel();
            model.DrawingsShowOpenOnly = false;

            model.ShowFolder(_folder.FullPath);
            Assert.False(model.IsFileListShown);
            Assert.Empty(model.FileRows);

            // Listed only now: what the folder holds when the list is shown, not what it held when it was named.
            File.Delete(a);
            _folder.Write("b.dxf", TestFiles.Room(out _, out _));
            model.IsFileListShown = true;

            Assert.Equal(new[] { "b.dxf" }, Files(model));
        }

        [Fact]
        public void TheDrawingsOpened_AreGoneThroughWithTheListClosed_AndAreItsRowsWhenItIsShown()
        {
            string a = _folder.Write("a.dxf", TestFiles.Room(out _, out _));
            string b = _folder.Write("b.dxf", TestFiles.Room(out _, out _));
            _folder.Write("c.dxf", TestFiles.Room(out _, out _));
            var model = new MainViewModel();
            model.DrawingsShowOpenOnly = false;
            Assert.True(model.Open(a));
            Assert.True(model.Open(b));

            Assert.Empty(model.FileRows);
            Assert.Equal(new[] { "1 a.dxf", "2 b.dxf" }, model.SwitchWindowsItems().Select(i => i.Header).ToArray());
            model.NextDrawing(1);
            Assert.Equal("a.dxf", Path.GetFileName(model.Document.FileName));
            model.NextDrawing(-1);
            Assert.Equal("b.dxf", Path.GetFileName(model.Document.FileName));

            model.IsFileListShown = true;
            Assert.Equal(new[] { "a.dxf", "b.dxf", "c.dxf" }, Files(model));
            Assert.True(model.FileRows.Single(r => r.Path == Path.GetFullPath(b)).IsCurrent);

            // The rows selected stay selected while the list is closed.
            model.SelectFileRow(model.FileRows.Single(r => r.Path == Path.GetFullPath(a)));
            model.IsFileListShown = false;
            Assert.Empty(model.FileRows);
            model.IsFileListShown = true;
            Assert.Equal("a.dxf", Path.GetFileName(Assert.Single(model.SelectedFileRows).Path));
        }

        [Fact]
        public void DrawingRecoveryLooksInAFolderNamedWhileTheListWasClosed()
        {
            _folder.WriteText("left.dwg_1a2b3c4d.autosave.dxf", "0\nEOF\n");
            var model = new MainViewModel();
            model.ApplySettings(new GlobalSettings { AutosaveFolder = Path.Combine(_folder.FullPath, "autosave") });
            model.ShowFolder(_folder.FullPath);

            model.Execute("DRAWINGRECOVERY");
            Assert.Contains(model.History, line => line.Contains("left.dwg"));
        }

        [Fact]
        public void SettingsOfANewProfile_LeaveTheListClosed_AndSettingsThatLeftItShownShowIt()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "one.json") };
            model.ApplySettings(new GlobalSettings());
            Assert.False(model.IsFileListShown);

            string kept = Path.Combine(_folder.FullPath, "two.json");
            File.WriteAllText(kept, "{ \"window\": { \"drawingsPanel\": true } }");
            var again = new MainViewModel { SettingsPath = kept };
            again.ApplySettings(GlobalSettings.Load(kept));
            Assert.True(again.IsFileListShown);

            // Closed by the user, it is kept closed for the next run: what the window saves.
            again.IsFileListShown = false;
            Assert.False(again.Settings.DrawingsShown);
        }

        // Settings files as 5.1.0 and 6.0.0 wrote them (window.drawings true for whoever never touched it), one that had the list
        // hidden, one docked right, one of a newer version, a damaged one and none: closed once, then as the user leaves it.
        [Theory]
        [InlineData(null)]
        [InlineData(
            "{ \"window\": { \"ribbon\": true, \"properties\": true, \"drawings\": true, \"commandLine\": true } }"
        )]
        [InlineData("{ \"window\": { \"drawings\": false } }")]
        [InlineData("{ \"panels\": { \"fileListOnRight\": true }, \"window\": { \"drawings\": true } }")]
        [InlineData("{ \"window\": { \"drawings\": true, \"later\": 1 }, \"later\": { \"a\": 2 } }")]
        [InlineData("{ damaged")]
        public void OverFiveStarts_TheListIsClosedOnce_ThenAsTheUserLeftIt(string old)
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");

            if (old != null)
            {
                File.WriteAllText(path, old);
            }

            MainViewModel Start()
            {
                var model = new MainViewModel { SettingsPath = path };
                CadAppHost.AttachSettingsPersistence(model);
                model.ApplySettings(GlobalSettings.Load(path));
                return model;
            }

            MainViewModel run = Start();
            Assert.False(run.IsFileListShown);
            run.IsFileListShown = true;

            run = Start();
            Assert.True(run.IsFileListShown);
            run.IsFileListShown = false;

            run = Start();
            Assert.False(run.IsFileListShown);
            run.IsFileListShown = true;

            Assert.True(Start().IsFileListShown);
            Assert.True(Start().IsFileListShown);

            // What 6.0.0 reads of the file it shares, and what a newer version wrote, is left as it was.
            string kept = File.ReadAllText(path);
            Assert.Equal(old?.Contains("\"drawings\"") == true, kept.Contains("\"drawings\""));
            Assert.Equal(old?.Contains("later") == true, kept.Contains("later"));
        }

        [Fact]
        public void ASecondWindow_ThatNeverTouchedTheList_DoesNotCloseItInTheFile()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");

            MainViewModel Start()
            {
                var model = new MainViewModel { SettingsPath = path };
                CadAppHost.AttachSettingsPersistence(model);
                model.ApplySettings(GlobalSettings.Load(path));
                return model;
            }

            Start().IsRibbonShown = false;
            MainViewModel one = Start();
            MainViewModel two = Start();
            one.IsFileListShown = true;
            two.IsPropertiesPanelShown = false;

            Assert.True(Start().IsFileListShown);
        }

        [Fact]
        public void ShownAfterFiftyChanges_TheRowsAreAsTheyStand_AndAHundredTimesLeavesNoRowBehind()
        {
            var model = new MainViewModel();
            model.DrawingsShowOpenOnly = false;
            string[] paths = Enumerable
                .Range(0, 10)
                .Select(i => _folder.Write("d" + i + ".dxf", TestFiles.Room(out _, out _)))
                .ToArray();

            // Fifty changes with the list closed: ten opened, each drawn in, five closed, and files made and deleted.
            foreach (string path in paths)
            {
                Assert.True(model.Open(path));
                model.Execute("LINE");
                model.Execute("0,0");
                model.Execute("10,10");
                model.Execute("");
                Assert.True(model.Document.IsModified);
                model.Execute("QSAVE");
            }

            foreach (string path in paths.Take(5))
            {
                model.ActivateTab(model.FileTabs.Single(t => t.Path == path));
                Assert.True(model.CloseDocument(model.Document));
            }

            for (int i = 0; i < 5; i++)
            {
                File.Delete(paths[i]);
                _folder.Write("n" + i + ".dxf", TestFiles.Room(out _, out _));
            }

            model.ShowFolder(_folder.FullPath);
            Assert.Empty(model.FileRows);
            model.IsFileListShown = true;

            string[] expected = Enumerable
                .Range(5, 5)
                .Select(i => "d" + i + ".dxf")
                .Concat(Enumerable.Range(0, 5).Select(i => "n" + i + ".dxf"))
                .ToArray();
            Assert.Equal(expected, Files(model));
            Assert.Equal(5, model.FileRows.Count(r => r.IsOpen));

            WeakReference[] gone = CloseAndOpen(model, 100);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.Equal(0, gone.Count(r => r.IsAlive));
            Assert.Equal(expected, Files(model));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference[] CloseAndOpen(MainViewModel model, int times)
        {
            var rows = new WeakReference[times];

            for (int i = 0; i < times; i++)
            {
                rows[i] = new WeakReference(model.FileRows[1]);
                model.IsFileListShown = false;
                model.IsFileListShown = true;
            }

            return rows;
        }

        [Fact]
        public void AListOfThreeHundredFiles_MakesOnlyTheRowsInView_AndScrolls()
        {
            for (int i = 0; i < 300; i++)
            {
                _folder.WriteText("f" + i.ToString("000") + ".dxf", "0\nEOF\n");
            }

            OnTab(
                m => m.ViewTab,
                1600,
                (model, workspace, strip) =>
                {
                    model.DrawingsShowOpenOnly = false;
                    model.ShowFolder(_folder.FullPath);
                    model.IsFileListShown = true;
                    Pump(workspace);
                    var list = (ItemsControl)workspace.FindName("FileList");
                    Assert.True(list.Items.Count > 300);
                    Assert.InRange(Descendants(list).OfType<FrameworkElement>().Count(e => e.Name == "Row"), 5, 60);

                    ScrollViewer scroll = Descendants(list).OfType<ScrollViewer>().First();
                    Assert.True(scroll.ScrollableHeight > 1000);
                    scroll.ScrollToEnd();
                    Pump(workspace);
                    workspace.UpdateLayout();
                    Assert.Contains(Descendants(list).OfType<TextBlock>(), t => t.Text == "f299.dxf");
                }
            );
        }

        [Fact]
        public void TheWindowStartsAtTheLeftEdge_AndTheXOfTheHeaderClosesTheList()
        {
            OnTab(
                m => m.ViewTab,
                1600,
                (model, workspace, strip) =>
                {
                    var dock = (FrameworkElement)workspace.FindName("FileListDock");
                    var canvas = workspace.DrawingCanvas;
                    double Left() => canvas.TransformToAncestor(workspace).Transform(new Point(0, 0)).X;

                    Assert.Equal(Visibility.Collapsed, dock.Visibility);
                    Assert.Equal(0.0, Left(), 1);

                    model.IsFileListShown = true;
                    Pump(workspace);
                    Assert.Equal(Visibility.Visible, dock.Visibility);
                    Assert.Equal(288.0, Left(), 1);

                    var close = (Button)workspace.FindName("FileListClose");
                    close.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Pump(workspace);
                    Assert.False(model.IsFileListShown);
                    Assert.Equal(0.0, Left(), 1);
                }
            );
        }
    }
}
