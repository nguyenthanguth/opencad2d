using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The CAD standards dialogs with long lists, and what a screen reader is told of their rows; no window is shown.</summary>
    public sealed class CadStandardsDialogTests
    {
        private static void WithCheck(TestFolder folder, Action<CheckStandardsViewModel> test)
        {
            var standard = new DxfDatabase("AC1027");
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 1000; i++)
            {
                standard.LayerTable.Add(new DxfLayerTableRecord { Name = "S" + i.ToString("0000"), ColorIndex = 1 });
            }

            database.LayerTable.Add(new DxfLayerTableRecord { Name = new string('W', 200), ColorIndex = 3 });
            string dws = Path.Combine(folder.FullPath, "office.dws");
            CadDrawingFile.Save(standard, dws);
            CadDocument document = CadDocument.From(database, Path.Combine(folder.FullPath, "plan.dxf"));
            Assert.True(CadDwsCheck.SetFiles(document, new[] { dws }).Succeeded);
            var model = new CheckStandardsViewModel(new CadCheckStandardsRequest(document), new GlobalSettings());
            model.Start();
            test(model);
        }

        [Fact]
        public void TheListOfAThousandStandardsMakesTheRowsSeenAlone()
        {
            using (var folder = new TestFolder())
            {
                OnSta(() => WithCheck(folder, model =>
                    {
                        var window = new CheckStandardsWindow(model);
                        Layout(window.Body, 600, 620);
                        var list = (ListBox)window.FindName("ReplacementList");

                        Assert.True(list.Items.Count >= 1000);
                        int made = Descendants(list).OfType<ListBoxItem>().Count();
                        Assert.InRange(made, 1, 40);
                    }));
            }
        }

        [Fact]
        public void TheRowsSayWhatTheyShowToAScreenReader()
        {
            using (var folder = new TestFolder())
            {
                OnSta(() => WithCheck(folder, model =>
                    {
                        Assert.Equal("S0000, office", model.Replacements[1].ToString());
                        model.Chosen = model.Replacements[1];
                        Assert.Contains(model.Preview, row => row.ToString() == "Color: current green, standard red");
                        var files = new ConfigureStandardsViewModel(
                            new CadStandardsConfigureRequest(model.Request.Document),
                            new GlobalSettings()
                        );
                        Assert.Equal("1, office", files.Files[0].ToString());
                        Assert.Equal("Dimension Styles", files.Plugins[0].ToString());
                    }));
            }
        }

        private static void Layout(FrameworkElement element, double width, double height)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                yield return child;

                foreach (DependencyObject below in Descendants(child))
                {
                    yield return below;
                }
            }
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
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }
    }
}
