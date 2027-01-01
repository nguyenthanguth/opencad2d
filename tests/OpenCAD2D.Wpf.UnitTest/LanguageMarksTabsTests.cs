using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What a click on a tab does, and what the app hands to a dialog of Windows, in the made-up language: the tab opens its
    /// page as in English, and the dialog's title and filter are asked for in the language shown. The windows are never shown.
    /// </summary>
    [Collection(LanguageCollection.Name)]
    public sealed class LanguageMarksTabsTests
    {
        private static void InTheMarks(Action body)
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    LanguageMarks.Load();
                    CadUiLanguage.Use(LanguageMarks.Language);
                    body();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
                finally
                {
                    LanguageMarks.Unload();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }

        private static IEnumerable<RadioButton> Radios(DependencyObject root, string group)
        {
            foreach (DependencyObject child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (child is RadioButton radio && radio.GroupName == group)
                {
                    yield return radio;
                }

                foreach (RadioButton under in Radios(child, group))
                {
                    yield return under;
                }
            }
        }

        // Each tab is chosen as a click chooses it, the last first so that the first is a change too.
        private static void EachOpens(Window window, string group, params Func<bool>[] shown)
        {
            List<RadioButton> tabs = Radios(window, group).ToList();
            Assert.Equal(shown.Length, tabs.Count);

            for (int i = tabs.Count - 1; i >= 0; i--)
            {
                tabs[i].SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                Assert.True(shown[i](), group + " tab " + i + " did not open");
            }
        }

        [Fact]
        public void EveryTabOfThePlotStyleEditorOpens()
        {
            InTheMarks(() =>
            {
                var model = new PlotStyleEditorViewModel(CadPlotStyleFolder.BuiltIn("monochrome.ctb"), null);
                var window = new PlotStyleEditorWindow(model);
                EachOpens(window, "EditorTabs", () => model.IsGeneral, () => model.IsTableView, () => model.IsFormView);
            });
        }

        [Fact]
        public void EveryTabOfACellStyleOpens()
        {
            InTheMarks(() =>
            {
                var model = new TableStyleModifyViewModel(
                    CadDocument.From(CadTemplate.CreateMetric()),
                    "Standard",
                    false
                );
                var window = new TableStyleModifyWindow(model);
                EachOpens(window, "CellTabs", () => model.IsGeneral, () => model.IsText, () => model.IsBorders);
            });
        }

        [Fact]
        public void BothModesOfPurgeOpen()
        {
            using var folder = new TestFolder();
            string settings = System.IO.Path.Combine(folder.FullPath, "settings.json");
            InTheMarks(() =>
            {
                var document = CadDocument.From(CadTemplate.CreateMetric());
                var main = new MainViewModel { ShowMissingShx = null, SettingsPath = settings };
                main.OpenDocument(document);
                PurgeViewModel model = null;
                main.ShowPurge = asked =>
                {
                    model = asked;
                    return true;
                };
                main.Execute("PURGE");
                var window = new PurgeWindow(model);
                EachOpens(window, "Mode", () => model.IsPurgeable, () => model.IsNonPurgeable);
            });
        }

        // The words of a refusal are the engine's: the window asks for them in the language shown.
        [Fact]
        public void TheUcsNoticeSaysTheRefusalInTheLanguage()
        {
            InTheMarks(() =>
            {
                string words = CadTexts.Get("ui.ucs-notice.close");
                var window = new UcsNoticeWindow(new CadUcsDialogError(words, words, words));

                Assert.All(new[] { "TitleText", "MessageText", "DetailText" }, name =>
                    Assert.StartsWith("⟦", ((TextBlock)window.FindName(name)).Text)
                );
                Assert.StartsWith("⟦", window.Title);
            });
        }

        private static void Lay(FrameworkElement element, double width, double height)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
            element.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            element.UpdateLayout();
        }

        private static IEnumerable<T> Under<T>(DependencyObject root)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T below in Under<T>(child))
                {
                    yield return below;
                }
            }
        }

        // The picture is found by what no language changes, the command line of the item, as its header is translated.
        [Fact]
        public void TheViewportConfigurationsKeepTheirPictures()
        {
            InTheMarks(() =>
            {
                var theme = new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/OpenCAD2D.Wpf;component/Themes/Dark.xaml"),
                };

                foreach (ViewportConfigurationItem entry in ViewportConfigurationList.Items)
                {
                    var item = new MenuItem
                    {
                        Style = (Style)theme["GhPictureMenuItem"],
                        Header = CadUiLanguage.Show(entry.Name),
                        CommandParameter = entry.CommandLine,
                    };
                    Lay(item, 300, 40);
                    Assert.Same(ViewportConfigurationList.PictureOf(entry.Name), Under<Image>(item).Single().Source);
                }
            });
        }

        [Fact]
        public void TheRenameAndRenumberViewWindowSaysItsLinesInTheLanguage()
        {
            InTheMarks(() =>
            {
                var model = new RenameRenumberViewDialogViewModel(
                    new[] { new SheetViewEntry("1", "1", "Plan", "S-101 - Plan") },
                    0,
                    (id, number, title) => true
                );
                var window = new RenameRenumberViewWindow(model);
                Lay(window.Body, 500, 400);
                Assert.Contains(Under<TextBlock>(window.Body), t =>
                    t.Text.StartsWith("⟦Sheet:", StringComparison.Ordinal)
                );

                model.Title = string.Empty;
                Lay(window.Body, 500, 400);
                Assert.Contains(Under<TextBlock>(window.Body), t =>
                    t.Text.StartsWith("⟦A view has", StringComparison.Ordinal)
                );
            });
        }

        // A label half as long again, as Russian is, wraps: the box beside it keeps its room and is not cut.
        [Fact]
        public void TheWizardsViewportScaleBoxIsNotCutByALongerLabel()
        {
            using var folder = new TestFolder();
            InTheMarks(() =>
            {
                CadTexts.Add(
                    LanguageMarks.Language.Tag,
                    new System.Text.UTF8Encoding(false).GetBytes(
                        "{\"ui.layout-wizard.viewport-scale\":\"Massstab des Ansichtsfensters im Layout:\"}"
                    )
                );
                CadUiLanguage.Use(CadLanguage.English);
                CadUiLanguage.Use(LanguageMarks.Language);
                var wizard = new LayoutWizardViewModel(
                    new CadLayoutWizardRequest(CadDocument.From(CadTemplate.CreateMetric())),
                    null,
                    folder.FullPath
                );

                while (wizard.Step != LayoutWizardStep.Viewports)
                {
                    wizard.Next();
                }

                var window = new LayoutWizardWindow(wizard);
                var root = (FrameworkElement)window.Content;
                Lay(root, window.Width, double.IsNaN(window.Height) ? 470 : window.Height);
                ComboBox scale = Under<ComboBox>(root).Single(c => ReferenceEquals(c.ItemsSource, wizard.Scales));

                Assert.True(scale.ActualWidth >= 120, "width " + scale.ActualWidth);
                var grid = (Grid)VisualTreeHelper.GetParent(scale);
                double right = scale.TransformToAncestor(grid).Transform(new Point(scale.ActualWidth, 0)).X;
                Assert.True(right <= grid.ActualWidth + 0.5, right + " of " + grid.ActualWidth);

                // Nor is a label cut by its column: each ends where the boxes begin.
                double boxes = scale.TransformToAncestor(grid).Transform(new Point(0, 0)).X;
                Assert.All(grid.Children.OfType<TextBlock>(), label =>
                {
                    Assert.Null(System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(label));
                    Assert.True(label.ActualWidth <= boxes + 0.5, label.Text + " " + label.ActualWidth);
                });
            });
        }

        [Fact]
        public void TheTitleAndFilterOfTheWorkspacesFileDialogsAreInTheLanguage()
        {
            InTheMarks(() =>
            {
                Microsoft.Win32.FileDialog open = CadWorkspace.BuildOpenDialog(null);
                Microsoft.Win32.FileDialog plot = CadWorkspace.BuildPlotFileDialog(null, "plan.pdf");
                Microsoft.Win32.FileDialog image = CadWorkspace.BuildImageFileDialog(null, "plan.png");
                Microsoft.Win32.FileDialog export = CadWorkspace.BuildExportFileDialog(
                    new CadExportJob(
                        CadTexts.Get("cmd.export.export-data"),
                        new[] { "PDF (*.pdf)" },
                        "PDF (*.pdf)",
                        "plan.pdf"
                    )
                );

                Assert.All(
                    new[] { open.Title, plot.Title, image.Title, export.Title, open.Filter, plot.Filter, image.Filter },
                    words => Assert.StartsWith("⟦", words)
                );
            });
        }
    }
}
