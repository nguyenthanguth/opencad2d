using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Package u56c: spaces typed character by character in the title search box, the application-menu search box and the
    /// Publish dialog's Output folder and File name boxes (with <see cref="PublishViewModel.FileNameHint"/> updated); pinning
    /// twice in the same open application menu; disabled DWF/DWFx export entries with their reason; Drawing Utilities running
    /// nothing on header click; the Exit button tooltip; and <see cref="ToolTipService.ShowOnDisabledProperty"/> on Publish's
    /// Number of copies box.
    /// </summary>
    public sealed class TextBoxesAndAppMenuTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void TitleBarSearch_TypedCharacterByCharacter_KeepsSpacesAndFindsCircle()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                MainViewModel model = Opened();
                var box = new TextBox();
                box.SetBinding(
                    TextBox.TextProperty,
                    new Binding(nameof(MainViewModel.TitleSearchText))
                    {
                        Source = model,
                        Mode = BindingMode.TwoWay,
                        UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged,
                    }
                );

                string typed = TypeCharacters(box, "draw circle");

                Assert.Equal("draw circle", typed);
                Assert.Equal("draw circle", model.TitleSearchText);
                Assert.True(model.IsTitleSearching);
                Assert.Contains(model.TitleSearchResults, r => r.Command == "CIRCLE");

                box.Text = "   ";
                Assert.Equal("   ", model.TitleSearchText);
                Assert.False(model.IsTitleSearching);
                Assert.Empty(model.TitleSearchResults);
            });
        }

        [Fact]
        public void AppMenuSearch_TypedCharacterByCharacter_KeepsSpacesAndFindsCircle()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                MainViewModel model = Opened();
                AppMenuViewModel menu = model.CreateAppMenu();
                var view = new AppMenuView { DataContext = menu };
                view.Measure(new Size(620, 600));
                view.Arrange(new Rect(0, 0, 620, 600));
                view.UpdateLayout();
                var box = (TextBox)view.FindName("SearchBox");

                string typed = TypeCharacters(box, "draw circle");

                Assert.Equal("draw circle", typed);
                Assert.Equal("draw circle", menu.SearchText);
                Assert.True(menu.IsSearching);
                Assert.False(menu.IsRecentShown);
                Assert.Contains(menu.SearchResults, r => r.Command == "CIRCLE");

                box.Text = "   ";
                Assert.Equal("   ", menu.SearchText);
                Assert.False(menu.IsSearching);
                Assert.True(menu.IsRecentShown);
                Assert.Empty(menu.SearchResults);
            });
        }

        [Fact]
        public void PublishOutputFolderAndFileName_TypedCharacterByCharacter_KeepSpacesAndRaiseFileNameHint()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                CadPublishList list = PublishList();
                var dialog = new PublishViewModel(list);
                int hintChanged = 0;
                dialog.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(PublishViewModel.FileNameHint))
                    {
                        hintChanged++;
                    }
                };

                var window = new PublishWindow(dialog);
                FrameworkElement body = window.Body;
                object context = window.DataContext;
                window.Content = null;
                body.DataContext = context;
                body.Measure(new Size(800, 640));
                body.Arrange(new Rect(0, 0, 800, 640));
                body.UpdateLayout();

                TextBox folderBox = RibbonTabHarness
                    .Descendants(body)
                    .OfType<TextBox>()
                    .Single(t => AutomationProperties.GetName(t) == "Output folder");
                TextBox fileBox = RibbonTabHarness
                    .Descendants(body)
                    .OfType<TextBox>()
                    .Single(t => AutomationProperties.GetName(t) == "File name");

                string folder = TypeCharacters(folderBox, @"D:\My Drawings");
                Assert.Equal(@"D:\My Drawings", folder);
                Assert.Equal(@"D:\My Drawings", dialog.OutputFolder);
                Assert.True(hintChanged > 0);
                int afterFolder = hintChanged;
                Assert.Equal(@"D:\My Drawings\plan.pdf", dialog.FileNameHint);

                string file = TypeCharacters(fileBox, "Floor Plan");
                Assert.Equal("Floor Plan", file);
                Assert.Equal("Floor Plan", dialog.FileName);
                Assert.True(hintChanged > afterFolder);
                Assert.Equal(@"D:\My Drawings\Floor Plan.pdf", dialog.FileNameHint);

                // Leading and trailing spaces stay as typed in the boxes while the options and hint trim them.
                folderBox.Text = @" D:\My Drawings ";
                fileBox.Text = " Floor Plan ";
                Assert.Equal(@" D:\My Drawings ", dialog.OutputFolder);
                Assert.Equal(" Floor Plan ", dialog.FileName);
                Assert.Equal(@"D:\My Drawings", list.Options.OutputFolder);
                Assert.Equal("Floor Plan", list.Options.FileName);
                Assert.Equal(@"D:\My Drawings\Floor Plan.pdf", dialog.FileNameHint);

                window.Close();
            });
        }

        [Fact]
        public void PinTwiceInTheSameAppMenu_PinsThenUnpins_AndRaisesRecentDocuments()
        {
            string first = _folder.Write("first.dxf", TestFiles.Room(out _, out _));
            string second = _folder.Write("second.dxf", TestFiles.Room(out _, out _));
            var model = new MainViewModel();
            Assert.True(model.Open(first));
            Assert.True(model.Open(second));
            model.CloseAllDocuments();

            AppMenuViewModel menu = model.CreateAppMenu();
            int raised = 0;
            menu.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(AppMenuViewModel.RecentDocuments))
                {
                    raised++;
                }
            };

            RecentDocumentViewModel row = menu.RecentDocuments[0];
            Assert.False(row.IsPinned);
            Assert.Equal("Pin", row.PinText);

            row.PinCommand.Execute(null);

            Assert.Equal(1, raised);
            RecentDocumentViewModel pinned = menu.RecentDocuments[0];
            Assert.NotSame(row, pinned);
            Assert.Equal(row.Path, pinned.Path);
            Assert.True(pinned.IsPinned);
            Assert.Equal("Unpin", pinned.PinText);

            pinned.PinCommand.Execute(null);

            Assert.Equal(2, raised);
            RecentDocumentViewModel unpinned = menu.RecentDocuments.Single(d => d.Path == row.Path);
            Assert.False(unpinned.IsPinned);
            Assert.Equal("Pin", unpinned.PinText);
            Assert.False(model.HasPinnedDocuments);

            // Once the menu closes by choosing an item, later changes to recent documents stop notifying it.
            menu.Choose(menu.Items.Single(i => i.Key == "new").Items[0]);
            int afterClose = raised;
            model.PinRecent(model.RecentDocuments[0], true);
            Assert.Equal(afterClose, raised);
        }

        [Fact]
        public void ExportDwfAndDwfx_AreDisabledInTheAppMenu_WithTheRibbonsReason()
        {
            MainViewModel model = Opened();
            AppMenuViewModel menu = model.CreateAppMenu();
            int closed = 0;
            menu.Chosen += (s, e) => closed++;
            AppMenuItemViewModel export = menu.Items.Single(i => i.Key == "export");
            AppMenuItemViewModel dwf = export.Items.Single(i => i.Name == "DWF");
            AppMenuItemViewModel dwfx = export.Items.Single(i => i.Name == "DWFx");

            Assert.False(dwf.IsEnabled);
            Assert.False(dwfx.IsEnabled);
            Assert.False(dwf.Command.CanExecute(null));
            Assert.False(dwfx.Command.CanExecute(null));
            Assert.Contains("no DWF writer yet", dwf.Description, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Export PDF", dwf.Description, StringComparison.Ordinal);
            Assert.Contains("no DWFx writer yet", dwfx.Description, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Export PDF", dwfx.Description, StringComparison.Ordinal);

            int before = model.History.Count;
            menu.Choose(dwf);
            menu.Choose(dwfx);
            Assert.Equal(before, model.History.Count);
            Assert.Equal(0, closed);
            Assert.DoesNotContain("Command: EXPORTDWF", model.History);
            Assert.DoesNotContain("Command: EXPORTDWFX", model.History);
        }

        [Fact]
        public void DrawingUtilitiesHeader_HasNoDefaultRun_WithOrWithoutADrawing()
        {
            var start = new MainViewModel();
            AppMenuViewModel startMenu = start.CreateAppMenu();
            int closed = 0;
            startMenu.Chosen += (s, e) => closed++;
            AppMenuItemViewModel startUtilities = startMenu.Items.Single(i => i.Key == "utilities");

            Assert.True(startUtilities.IsEnabled);
            Assert.False(startUtilities.Command.CanExecute(null));
            int before = start.History.Count;
            startUtilities.Command.Execute(null);
            startMenu.Choose(startUtilities);

            Assert.Equal(before, start.History.Count);
            Assert.False(start.IsCommandRunning);
            Assert.Equal(0, closed);
            Assert.Same(startUtilities, startMenu.ShownItem);

            // With a drawing open, clicking the header also runs nothing and shows its list instead.
            MainViewModel model = Opened();
            AppMenuViewModel menu = model.CreateAppMenu();
            menu.Chosen += (s, e) => closed++;
            AppMenuItemViewModel utilities = menu.Items.Single(i => i.Key == "utilities");
            before = model.History.Count;
            utilities.Command.Execute(null);
            menu.Choose(utilities);

            Assert.Equal(before, model.History.Count);
            Assert.False(model.IsCommandRunning);
            Assert.Equal(0, closed);
            Assert.Same(utilities, menu.ShownItem);
        }

        [Fact]
        public void ExitButton_HasAToolTip()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                AppMenuViewModel menu = new MainViewModel().CreateAppMenu("OpenCAD2D");
                var appMenu = new AppMenuView { DataContext = menu };
                appMenu.Measure(new Size(620, 600));
                appMenu.Arrange(new Rect(0, 0, 620, 600));
                appMenu.UpdateLayout();

                Button exit = RibbonTabHarness
                    .Descendants(appMenu)
                    .OfType<Button>()
                    .Single(b => ReferenceEquals(b.Command, menu.ExitCommand));
                var exitTip = Assert.IsType<string>(exit.ToolTip);
                Assert.False(string.IsNullOrWhiteSpace(exitTip));
                Assert.Contains("QUIT", exitTip, StringComparison.Ordinal);
            });
        }

        [Fact]
        public void PublishCopiesBox_ShowsItsToolTipWhenDisabled()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var publish = new PublishViewModel(PublishList());
                var window = new PublishWindow(publish);
                FrameworkElement body = window.Body;
                object context = window.DataContext;
                window.Content = null;
                body.DataContext = context;
                body.Measure(new Size(800, 640));
                body.Arrange(new Rect(0, 0, 800, 640));
                body.UpdateLayout();

                TextBox copies = RibbonTabHarness
                    .Descendants(body)
                    .OfType<TextBox>()
                    .Single(t => AutomationProperties.GetName(t) == "Number of copies");
                Assert.False(copies.IsEnabled);
                Assert.True(ToolTipService.GetShowOnDisabled(copies));
                Assert.Equal("1 to 99; only a sheet printed has copies", copies.ToolTip);

                window.Close();
            });
        }

        private MainViewModel Opened()
        {
            string room = _folder.Write("room-" + Guid.NewGuid().ToString("N") + ".dxf", TestFiles.Room(out _, out _));
            var model = new MainViewModel();
            Assert.True(model.Open(room));
            return model;
        }

        private CadPublishList PublishList()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 500, 0)));
            string path = Path.Combine(_folder.FullPath, "plan.dxf");
            CadDocument document = CadDocument.From(database, path);
            document.SaveAs(path);
            var list = new CadPublishList(document);
            list.AddCurrentDrawing();
            return list;
        }

        private static string TypeCharacters(TextBox box, string text)
        {
            foreach (char ch in text)
            {
                box.CaretIndex = box.Text.Length;
                box.SelectedText = ch.ToString();
                box.CaretIndex = box.Text.Length;
            }

            return box.Text;
        }
    }
}
