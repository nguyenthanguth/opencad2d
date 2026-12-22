using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>PLOTSTYLE's dialog, its logic answered here in place of the window, and the Plot Style box's Select Plot Style...</summary>
    public sealed class PlotStyleSelectTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        /// <summary>A drawing of named plot styles whose model layout names monochrome.stb, with a line.</summary>
        private MainViewModel Opened(out string line)
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));

            foreach (DxfLayout layout in db.Layouts.Where(l => l.ModelType || l.LayoutName == "Model"))
            {
                layout.CurrentStyleSheet = "monochrome.stb";
            }

            var drawn = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(drawn);
            line = drawn.Handle;
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write("plot-style.dxf", db)));
            return model;
        }

        private static string Table(MainViewModel model) => CadCurrentPlotStyle.TableName(model.Document);

        [Fact]
        public void WithNothingSelected_TheDialogIsCurrentPlotStyle_AndListsTheTableChosen()
        {
            MainViewModel model = Opened(out _);
            int asked = 0;
            model.ShowSelectPlotStyle = dialog =>
            {
                asked++;
                Assert.Equal("Current Plot Style", dialog.Title);
                Assert.Equal("Current plot style:", dialog.Label);
                Assert.Equal("ByLayer", dialog.Original);
                Assert.Equal("ByLayer", dialog.SelectedStyle);
                Assert.Equal(new[] { "ByLayer", "ByBlock", "Normal", "Style 1" }, dialog.Styles);
                Assert.Equal("Attached to: Model", dialog.AttachedTo);
                Assert.Equal("monochrome.stb", dialog.StyleSheet);
                Assert.Contains("None", dialog.StyleSheets);
                Assert.All(dialog.StyleSheets.Skip(1), n => Assert.EndsWith(".stb", n));
                Assert.True(dialog.CanEditStyleSheet);

                dialog.SelectedStyle = "Style 1";
                dialog.StyleSheet = "None";
                Assert.Equal(new[] { "ByLayer", "ByBlock", "Normal" }, dialog.Styles);
                Assert.Null(dialog.SelectedStyle);
                Assert.False(dialog.CanEditStyleSheet);

                dialog.StyleSheet = "monochrome.stb";
                dialog.SelectedStyle = "Style 1";
                dialog.Accept();
                return true;
            };

            model.Execute("PLOTSTYLE");

            Assert.Equal(1, asked);
            Assert.Equal("Style 1", model.CurrentPlotStyle);
            Assert.Equal("monochrome.stb", Table(model));
            Assert.True(model.Document.Undo());
            Assert.Equal("ByLayer", model.CurrentPlotStyle);
            Assert.False(model.Document.CanUndo);
        }

        [Fact]
        public void WithAnObjectSelected_TheDialogIsSelectPlotStyle_AndOkChangesTableAndObjectInOneStep()
        {
            MainViewModel model = Opened(out string line);
            model.ShowSelectPlotStyle = dialog =>
            {
                Assert.Equal("Select Plot Style", dialog.Title);
                Assert.Equal("Original:", dialog.Label);
                Assert.Equal("ByLayer", dialog.Original);
                dialog.StyleSheet = "None";
                dialog.SelectedStyle = "Normal";
                dialog.Accept();
                return true;
            };
            model.Document.Selection.Set(new[] { line });

            model.Execute("PLOTSTYLE");

            Assert.Equal("Normal", model.CurrentPlotStyle);
            Assert.Equal("", Table(model));
            Assert.Equal("ByLayer", CadCurrentPlotStyle.Text(model.Document.Database));
            Assert.True(model.Document.Undo());
            Assert.Equal("monochrome.stb", Table(model));
            Assert.Equal("ByLayer", model.CurrentPlotStyle);
            Assert.False(model.Document.CanUndo);
        }

        [Fact]
        public void Cancel_AndAnOkThatChoosesNothingNew_LeaveNoUndoStep()
        {
            MainViewModel model = Opened(out _);
            bool ok = false;
            model.ShowSelectPlotStyle = dialog =>
            {
                if (ok)
                {
                    dialog.Accept();
                }
                else
                {
                    dialog.SelectedStyle = "Normal";
                    dialog.StyleSheet = "None";
                }

                return ok;
            };

            model.Execute("PLOTSTYLE");
            ok = true;
            model.Execute("PLOTSTYLE");

            Assert.Equal("monochrome.stb", Table(model));
            Assert.Equal("ByLayer", model.CurrentPlotStyle);
            UndoSteps.AssertNoEdit(model.Document);
        }

        [Fact]
        public void ATableSavedAsFromTheEditor_IsListed()
        {
            MainViewModel model = Opened(out _);
            string folder = Path.Combine(_folder.FullPath, "styles");
            Directory.CreateDirectory(folder);
            CadPlotStyleFolder.EnsureBuiltIns(folder);
            model.Document.PlotStyleFolder = folder;
            string[] listed = null;
            string chosen = null;
            model.ShowSelectPlotStyle = dialog =>
            {
                dialog.ShowStyleEditor = editor => editor.SaveAs(Path.Combine(folder, "mine.stb"));
                int raised = 0;
                dialog.PropertyChanged += (s, e) => raised += e.PropertyName == nameof(dialog.StyleSheets) ? 1 : 0;
                Assert.True(dialog.EditStyleSheet());
                Assert.Equal(1, raised);
                listed = dialog.StyleSheets.ToArray();
                chosen = dialog.StyleSheet;
                return false;
            };

            model.Execute("PLOTSTYLE");

            Assert.Contains("mine.stb", listed);
            Assert.Equal("monochrome.stb", chosen);
        }

        [Fact]
        public void InTheBlockEditor_AttachedToNamesTheLayoutWhoseTableChanges()
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            var block = new DxfBlockTableRecord { Name = "DOOR" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0)));
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write("door.dxf", db)));
            model.Execute("-BEDIT");
            model.Execute("DOOR");
            Assert.NotNull(model.Document.BlockEditor);
            string attached = null;
            model.ShowSelectPlotStyle = dialog =>
            {
                attached = dialog.AttachedTo;
                return false;
            };

            model.Execute("PLOTSTYLE");

            Assert.Equal("Attached to: Model", attached);
        }

        [Fact]
        public void TheStyleListTakesTheFocus_ScrolledToTheSelectedStyle_AndLongNamesAreTrimmedWithATooltip()
        {
            MainViewModel model = Opened(out _);
            string folder = Path.Combine(_folder.FullPath, "styles");
            Directory.CreateDirectory(folder);
            var lines = new System.Text.StringBuilder();
            CadPlotStyleSheet sheet = CadPlotStyleFolder.BuiltIn("monochrome.stb");

            for (int i = 2; i <= 40; i++)
            {
                sheet.AddStyle("Style " + i);
            }

            sheet.Save(Path.Combine(folder, "many.stb"));
            model.Document.PlotStyleFolder = folder;
            CadPlotSettings.LayoutOf(model.Document, model.Document.CurrentSpace).CurrentStyleSheet = "many.stb";
            Assert.True(CadCurrentPlotStyle.Set(model.Document, "Style 40").Succeeded);
            PlotStyleSelectViewModel dialog = null;
            model.ShowSelectPlotStyle = d =>
            {
                dialog = d;
                return false;
            };
            model.Execute("PLOTSTYLE");

            OnSta(() =>
            {
                var window = new PlotStyleSelectWindow(dialog);
                Layout(window);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Layout(window);

                var list = (ListBox)window.FindName("StyleList");
                var item = (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem("Style 40");
                Assert.NotNull(item);
                Assert.Same(item, FocusManager.GetFocusedElement(window));

                foreach (string name in new[] { "OriginalText", "AttachedText" })
                {
                    var text = (TextBlock)window.FindName(name);
                    Assert.Equal(TextTrimming.CharacterEllipsis, text.TextTrimming);
                    Assert.Equal(text.Text, text.ToolTip);
                }
            });
        }

        private static void Layout(Window window)
        {
            var root = (FrameworkElement)window.Content;
            root.Measure(new Size(420, 420));
            root.Arrange(new Rect(0, 0, 420, 420));
            root.UpdateLayout();
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception e)
                {
                    failure = e;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new Exception("The STA test failed.", failure);
            }
        }

        [Fact]
        public void SelectPlotStyle_TheLastItemOfTheBox_OpensTheDialog_AndTheBoxKeepsItsStyle()
        {
            MainViewModel model = Opened(out _);
            int asked = 0;
            model.ShowSelectPlotStyle = dialog =>
            {
                asked++;
                return false;
            };

            Assert.Equal("Select Plot Style...", model.CurrentPlotStyleOptions.Last());
            model.CurrentPlotStyle = "Select Plot Style...";

            // Opened once the box has finished its pick.
            ColorBoxMoreColorsReopenTests.Drain();

            Assert.Equal(1, asked);
            Assert.Equal("ByLayer", model.CurrentPlotStyle);
            UndoSteps.AssertNoEdit(model.Document);
        }
    }
}
