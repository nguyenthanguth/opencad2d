using System;
using System.IO;
using System.Linq;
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
