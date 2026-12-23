using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Windows;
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
