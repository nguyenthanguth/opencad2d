using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The buttons of the Text Editor tab and the Table Cell tab that were greyed for good, because the style of a ribbon
    /// button set IsEnabled to false and that outranks the state of the command: each is enabled as its command says, and
    /// each starts its command.
    /// </summary>
    public sealed class RibbonDeadButtonsTests
    {
        private static readonly string[] EditorButtons =
        {
            "Mask",
            "Field",
            "Edit Dictionaries",
            "Find & Replace",
            "Import Text",
        };

        private static readonly string[] TableCellButtons = { "Link Cell", "Download from Source", "Upload to Source" };

        [Fact]
        public void TheTextEditorTabsMaskFieldDictionariesFindAndImportButtons_AreEnabled()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "notes.dxf"), "notes.dxf");
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    model.StartCommand("MTEXT");
                    model.Execute("0,100");
                    model.Execute("200,40");
                    Assert.Same(model.TextEditorTab, model.SelectedTab);
                    Layout(workspace, 2300);

                    RibbonStrip strip = Descendants(workspace)
                        .OfType<RibbonStrip>()
                        .Single(s => ReferenceEquals(s.DataContext, model.TextEditorTab.TabContent));
                    AssertEnabledAsTheirCommandsSay(strip, EditorButtons);
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        [Fact]
        public void TheTableCellTabsLinkDownloadAndUploadButtons_AreEnabled()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "table.dxf"), "table.dxf");
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    model.ShowInsertTable = dialog =>
                    {
                        dialog.Columns = "3";
                        dialog.ColumnWidth = "40";
                        dialog.DataRows = "2";
                        dialog.Ok();
                        return true;
                    };
                    model.Execute("TABLE");
                    model.Execute("0,0");
                    model.Escape();
                    string handle = model.Document.ModelSpace.Block.OfType<DxfTable>().Single().Handle;
                    model.ShowTableCell(new TableCellViewModel(model, handle, 0, 0));
                    Assert.Same(model.TableCellTab, model.SelectedTab);
                    Layout(workspace, 2300);

                    TableCellRibbon ribbon = Descendants(workspace).OfType<TableCellRibbon>().Single();
                    AssertEnabledAsTheirCommandsSay(ribbon, TableCellButtons);
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        /// <summary>The named buttons are there and enabled, and no button of the root with a command is greyed by its style.</summary>
        private static void AssertEnabledAsTheirCommandsSay(DependencyObject root, string[] names)
        {
            List<ButtonBase> buttons = Descendants(root).OfType<ButtonBase>().Where(b => b.Command != null).ToList();

            foreach (string name in names)
            {
                ButtonBase button = buttons.FirstOrDefault(b => Equals(b.Content, name));
                Assert.True(button != null, name + " is not on the tab.");
                Assert.True(
                    button.Command.CanExecute(button.CommandParameter),
                    name + " cannot run, so this test says nothing of it."
                );
                Assert.True(button.IsEnabled, name + " is greyed though its command can run.");
            }

            foreach (ButtonBase button in buttons)
            {
                // A button an own binding greys is meant; one the style greys (its IsEnabled setter) is the fault.
                bool greyedByStyle =
                    !button.IsEnabled
                    && button.Command.CanExecute(button.CommandParameter)
                    && DependencyPropertyHelper.GetValueSource(button, UIElement.IsEnabledProperty).BaseValueSource
                        == BaseValueSource.Style;
                Assert.False(greyedByStyle, button.Content + " (" + button.ToolTip + ") is greyed by its style.");
            }
        }

        private static void Layout(FrameworkElement element, double width)
        {
            element.Measure(new Size(width, 960));
            element.Arrange(new Rect(0, 0, width, 960));
            element.UpdateLayout();
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                yield return child;

                foreach (DependencyObject inner in Descendants(child))
                {
                    yield return inner;
                }
            }
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    // Registers the pack scheme, which the XAML of the controls is loaded through, with no Application running.
                    _ = PackUriHelper.UriSchemePack;
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }
    }
}
