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
    /// <summary>
    /// The Property Lookup Table, Add Parameter Properties and Insertion Cycling Order dialogs over their commands, with no
    /// window shown.
    /// </summary>
    public class LookupTableDialogTests
    {
        private static MainViewModel Edit()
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

            return model;
        }

        private static void Run(MainViewModel model, params string[] lines)
        {
            foreach (string line in lines)
            {
                model.Execute(line);
            }
        }

        private static void Draw(FrameworkElement body, Window window, object context, double width, double height)
        {
            window.Content = null;
            body.DataContext = context;
            body.Measure(new Size(width, height));
            body.Arrange(new Rect(0, 0, width, height));
            body.UpdateLayout();
            Assert.True(body.DesiredSize.Height > 100);
        }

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

        [Fact]
        public void BactionLookup_ShowsTheTable_AndOkWritesWhatWasTyped_NotARange() =>
            OnSta(() =>
            {
                MainViewModel model = Edit();
                model.ShowLookupTable = dialog =>
                {
                    dialog.Add(dialog.Available.Where(c => !c.IsLookup));
                    dialog.Add(dialog.Available.Where(c => c.IsLookup));
                    dialog.SetCell(0, 0, "[600,900]");
                    dialog.SetCell(0, 1, "Narrow");
                    Assert.False(dialog.Ok());
                    Assert.StartsWith("A range such as", dialog.Status);
                    dialog.SetCell(0, 0, "900");
                    var window = new LookupTableWindow(dialog);
                    Draw(window.Body, window, dialog, 560, 360);
                    var add = new AddPropertiesWindow(dialog);
                    Draw(add.Body, add, dialog, 400, 330);
                    Assert.True(dialog.Ok());
                };
                Run(model, "BACTION", "Lookup", "300,400");

                string[] rows = null;
                model.ShowLookupTable = dialog => rows = dialog.Rows.Select(r => string.Join("|", r)).ToArray();
                Run(model, "BLOOKUPTABLE", "390,310");

                Assert.Equal(new[] { "900|Narrow", "|" }, rows);
            });

        // The cells of a table's window, those of the input and of the lookup properties alike.
        private static Control[] Cells(LookupTableWindow window) =>
            new[] { "Inputs", "Lookups" }
                .SelectMany(side => ((Grid)window.FindName(side)).Children.OfType<Control>())
                .Where(c => c.Tag is ValueTuple<int, int>)
                .ToArray();

        // What fails inside the window's work is caught by the command: it is kept, and thrown after the command.
        private static void Show(MainViewModel model, Action<LookupTableViewModel> work)
        {
            Exception failure = new InvalidOperationException("The table was not shown.");
            model.ShowLookupTable = dialog =>
            {
                try
                {
                    work(dialog);
                    failure = null;
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            };
            Run(model, "BACTION", "Lookup", "300,400");

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        [Fact]
        public void TabGoesAcrossTheRow_AndARowAddedKeepsTheCellsThere() => OnSta(() => Show(Edit(), dialog =>
                {
                    dialog.Add(dialog.Available.Where(c => !c.IsLookup));
                    dialog.Add(dialog.Available.Where(c => c.IsLookup));
                    var window = new LookupTableWindow(dialog);
                    dialog.SetCell(0, 0, "900");
                    Control[] had = Cells(window);
                    dialog.SetCell(1, 0, "1200");
                    Draw(window.Body, window, dialog, 560, 360);

                    Assert.Equal(
                        new[] { "(0, 0)", "(0, 1)", "(1, 0)", "(1, 1)", "(2, 0)", "(2, 1)" },
                        Cells(window).OrderBy(c => c.TabIndex).Select(c => c.Tag.ToString())
                    );
                    Assert.All(had, cell => Assert.Contains(cell, Cells(window)));

                    dialog.DeleteRow(0);

                    Assert.Equal(
                        new[] { "1200", "" },
                        Cells(window)
                            .OfType<TextBox>()
                            .Where(b => (((int, int))b.Tag).Item2 == 0)
                            .OrderBy(b => (((int, int))b.Tag).Item1)
                            .Select(b => b.Text)
                    );
                }));

        [Fact]
        public void TheRowsHaveOneMenu_ThatActsOnTheRowOfTheCellItIsOpenedOn() => OnSta(() => Show(Edit(), dialog =>
                {
                    dialog.Add(dialog.Available.Where(c => !c.IsLookup));
                    dialog.Add(dialog.Available.Where(c => c.IsLookup));
                    dialog.SetCell(0, 0, "900");
                    dialog.SetCell(1, 0, "1200");
                    var window = new LookupTableWindow(dialog);
                    Control[] cells = Cells(window).OrderBy(c => c.TabIndex).ToArray();
                    ContextMenu menu = cells[0].ContextMenu;
                    Assert.All(cells, cell => Assert.Same(menu, cell.ContextMenu));

                    // Delete row, on the second row of two columns.
                    menu.PlacementTarget = cells[2];
                    ((MenuItem)menu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

                    Assert.Equal(new[] { "900", "" }, dialog.Rows.Select(r => r[0]));
                }));

        [Fact]
        public void AVisibilityStateIsChosenFromAList_AndATableWithNoLookupIsNotSaved() =>
            OnSta(() =>
            {
                MainViewModel model = Edit();
                Run(model, "BPARAMETER", "Visibility", "0,300", "BVSTATE", "New", "Closed", "Show all");
                Show(model, dialog =>
                {
                    dialog.Add(dialog.Available.Where(c => c.Type == "Visibility"));
                    var window = new LookupTableWindow(dialog);
                    dialog.DeleteColumn(dialog.Columns.Count - 1);
                    Assert.False(dialog.Ok());
                    Assert.StartsWith("A lookup table needs a lookup property", dialog.Status);
                    dialog.Add(dialog.Available.Where(c => c.IsLookup));
                    ComboBox list = Cells(window).OfType<ComboBox>().First();
                    Assert.Equal(new[] { "VisibilityState0", "Closed" }, list.Items.Cast<string>());

                    list.SelectedItem = "Closed";
                    dialog.SetCell(0, 1, "Shut");

                    Assert.Equal("Closed", dialog.Rows[0][0]);
                    Assert.True(dialog.Ok());
                });
            });

        [Fact]
        public void Bcycleorder_ShowsTheGrips_AndMoveDownAndOkKeepTheOrder() =>
            OnSta(() =>
            {
                MainViewModel model = Edit();
                model.ShowCycleOrder = dialog =>
                {
                    dialog.MoveDownCommand.Execute(null);
                    var window = new CycleOrderWindow(dialog);
                    Draw(window.Body, window, dialog, 340, 270);
                    dialog.Ok();
                };
                Run(model, "BCYCLEORDER");

                string[] names = null;
                model.ShowCycleOrder = dialog => names = dialog.Rows.Select(r => r.Name).ToArray();
                Run(model, "BCYCLEORDER");

                Assert.Equal(new[] { "Distance1 end", "Distance1 start", "Lookup1" }, names);
            });
    }
}
