using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A long Property Lookup Table: the cells of its rows are made as they are scrolled to.</summary>
    public class LookupTableLongTests
    {
        private static void OnSta(Action act)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    act();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(60)));

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        private static TextBox[] Boxes(LookupTableWindow window) =>
            ((Grid)window.FindName("Inputs"))
                .Children.OfType<TextBox>()
                .Where(c => c.Tag is ValueTuple<int, int>)
                .ToArray();

        [Fact]
        public void TheCellsOfALongTable_AreMadeAsItsRowsAreScrolledTo() =>
            OnSta(() =>
            {
                DxfDatabase database = CadTemplate.CreateMetric();
                var block = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
                database.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
                var model = new MainViewModel();
                model.OpenDocument(CadDocument.From(database, "door.dxf"));

                foreach (
                    string line in new[]
                    {
                        "-BEDIT",
                        "DOOR",
                        "BPARAMETER",
                        "Linear",
                        "0,0",
                        "900,0",
                        "450,-150",
                        "",
                        "BPARAMETER",
                        "looKup",
                        "300,400",
                        "1",
                    }
                )
                {
                    model.Execute(line);
                }

                Exception failure = new InvalidOperationException("The table was not shown.");
                model.ShowLookupTable = dialog =>
                {
                    try
                    {
                        dialog.Add(dialog.Available.Where(c => !c.IsLookup));
                        dialog.Add(dialog.Available.Where(c => c.IsLookup));

                        for (int r = 0; r < 300; r++)
                        {
                            dialog.SetCell(r, 0, (900 + r).ToString());
                        }

                        var window = new LookupTableWindow(dialog);
                        Assert.InRange(Boxes(window).Length, 10, 100);

                        FrameworkElement body = window.Body;
                        window.Content = null;
                        body.DataContext = dialog;
                        body.Measure(new Size(560, 360));
                        body.Arrange(new Rect(0, 0, 560, 360));
                        body.UpdateLayout();

                        // What is being typed in a cell stays while further rows are made.
                        Boxes(window)[0].Text = "typed";
                        var scroll = (ScrollViewer)window.FindName("InputScroll");
                        scroll.ScrollToVerticalOffset(100 * 24);
                        body.UpdateLayout();
                        TextBox[] boxes = Boxes(window);
                        Assert.InRange(boxes.Length, 110, 200);
                        Assert.Equal("typed", boxes[0].Text);
                        Assert.Equal("1000", boxes[100].Text);

                        scroll.ScrollToEnd();
                        body.UpdateLayout();
                        Assert.Equal(301, Boxes(window).Length);
                        failure = null;
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                };

                foreach (string line in new[] { "BACTION", "Lookup", "300,400" })
                {
                    model.Execute(line);
                }

                if (failure != null)
                {
                    ExceptionDispatchInfo.Capture(failure).Throw();
                }
            });
    }
}
