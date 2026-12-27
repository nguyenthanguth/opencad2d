using System;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The Block Properties Table of BTABLE and its Add Parameter Properties, with no window shown.</summary>
    public class BlockTableDialogTests
    {
        private static MainViewModel Edit()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord
            {
                Name = "DOOR",
                Origin = new GeoPoint3(0, 0, 0),
                Units = DxfUnits.Millimeters,
            };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(10, 10, 0), "D1", "MARK", "Mark", null) { Height = 5 }
            );
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "door.dxf"));
            Run(model, "-BEDIT", "DOOR", "BPARAMETER", "Linear", "0,0", "900,0", "450,-150", "");
            return model;
        }

        private static void Run(MainViewModel model, params string[] lines)
        {
            foreach (string line in lines)
            {
                model.Execute(line);
            }
        }

        // What fails inside the window's work is caught by the command: it is kept, and thrown after the command.
        private static void Show(MainViewModel model, Action<BlockTableViewModel> work, params string[] lines)
        {
            Exception failure = new InvalidOperationException("The table was not shown.");
            model.ShowBlockTable = dialog =>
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
            Run(model, lines.Length == 0 ? new[] { "BTABLE" } : lines);

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        private static void Make(MainViewModel model, Action<BlockTableViewModel> work) =>
            Show(model, work, "BTABLE", "300,-300", "1");

        private static void Draw(FrameworkElement body, Window window, object context, double width, double height)
        {
            window.Content = null;
            body.DataContext = context;
            body.Measure(new Size(width, height));
            body.Arrange(new Rect(0, 0, width, height));
            body.UpdateLayout();
            Assert.True(body.DesiredSize.Height > 100);
        }

        private static Control[] Cells(BlockTableWindow window) =>
            ((Grid)window.FindName("Table"))
                .Children.OfType<Control>()
                .Where(c => c.Tag is ValueTuple<int, int>)
                .OrderBy(c => c.TabIndex)
                .ToArray();

        private static string[] Texts(BlockTableWindow window) =>
            Cells(window).OfType<TextBox>().Select(b => b.Text).ToArray();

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

        private static void AddAll(BlockTableViewModel dialog) => dialog.Add(dialog.Available);

        [Fact]
        public void TheCellsFollowTheRows_AndAColumnMovedOrDeleted() => OnSta(() => Make(Edit(), dialog =>
                {
                    var window = new BlockTableWindow(dialog);
                    Assert.Empty(Cells(window));
                    AddAll(dialog);
                    dialog.Paste(0, 0, "900\tA");
                    Assert.Equal(new[] { "900", "A", "", "" }, Texts(window));

                    dialog.MoveColumn(1, -1);
                    Assert.Equal(new[] { "A", "900", "", "" }, Texts(window));

                    dialog.DeleteColumn(0);
                    Assert.Equal(new[] { "900", "" }, Texts(window));
                }));

        [Fact]
        public void RowsPastedFromASpreadsheet_GoIntoTheCells_AndOkMakesTheTable() =>
            OnSta(() =>
            {
                MainViewModel model = Edit();
                Make(model, dialog =>
                {
                    AddAll(dialog);
                    dialog.Paste(0, 0, "900\tA\r\n1200\tB\textra\r\n");
                    Assert.Equal(new[] { "900|A", "1200|B", "|" }, dialog.Rows.Select(r => string.Join("|", r)));
                    Assert.True(dialog.Ok());
                });
                string[] rows = null;
                Show(model, dialog => rows = dialog.Rows.Select(r => string.Join("|", r)).ToArray());
                Assert.Equal(new[] { "900|A", "1200|B", "|" }, rows);
            });

        [Fact]
        public void ATableWithAFault_FramesTheCell_AndIsClosedUnsavedOnlyOnAYes() => OnSta(() => Make(Edit(), dialog =>
                {
                    AddAll(dialog);
                    dialog.Paste(0, 0, "900\tA\nwide\tB");
                    var window = new BlockTableWindow(dialog);
                    string asked = null;
                    dialog.ConfirmClose = text =>
                    {
                        asked = text;
                        return false;
                    };

                    Assert.False(dialog.Ok());

                    Assert.Equal("Row 2, Distance1: a cell value is blank or invalid.", dialog.Status);
                    Assert.Contains("Close dialog anyway?", asked);
                    Assert.Equal(new Thickness(1), Cells(window)[2].BorderThickness);
                    Assert.Equal(new Thickness(0, 0, 1, 1), Cells(window)[0].BorderThickness);
                }));

        [Fact]
        public void TheDefaultValueOfAColumn_IsChosenFromItsValues() => OnSta(() => Make(Edit(), dialog =>
                {
                    AddAll(dialog);
                    dialog.Paste(0, 0, "900\tA\n1200\tB");
                    var window = new BlockTableWindow(dialog);
                    var box = (TextBox)window.FindName("DefaultBox");

                    Assert.Equal("Last Value", box.Text);
                    Assert.Equal(new[] { "Last Value", "900", "1200" }, dialog.DefaultChoices(0));
                    dialog.SetDefault(0, "1200");
                    Assert.Equal("1200", dialog.DefaultOf(0));
                    dialog.SetDefault(0, "Last Value");
                    Assert.Equal("Last Value", dialog.DefaultOf(0));
                }));

        [Fact]
        public void ADoubleClickOnTheTablesSymbol_OpensTheTable() =>
            OnSta(() =>
            {
                MainViewModel model = Edit();
                Make(model, dialog =>
                {
                    AddAll(dialog);
                    dialog.Paste(0, 0, "900\tA");
                    Assert.True(dialog.Ok());
                });
                string handle = model.Document.BlockEditor.Elements.Single(e => e.TypeName == "Block table").Handle;
                BlockTableViewModel opened = null;
                model.ShowBlockTable = dialog => opened = dialog;

                Assert.True(model.DoubleClickEditAt(handle));

                Assert.NotNull(opened);
                Assert.Equal("Block Table1", opened.TableName);
            });

        [Fact]
        public void RowsPasted_AreShownOnce_NotOnceForEachRowAdded() => OnSta(() => Make(Edit(), dialog =>
                {
                    AddAll(dialog);
                    var window = new BlockTableWindow(dialog);
                    int shown = 0;
                    dialog.Changed += (sender, e) => shown++;

                    dialog.Paste(0, 0, string.Join("\n", Enumerable.Range(1, 300).Select(i => i + "\tD" + i)));

                    Assert.Equal(1, shown);
                    Assert.Equal(301, dialog.Rows.Count);
                    Assert.Equal(new[] { "300", "D300", "", "" }, Texts(window).Skip(598));
                }));

        // The pictures compared with the board are written where OPENCAD2D_SHOTS names a folder.
        [Fact]
        public void TheDialogs_AreDrawn() => OnSta(() => Make(Edit(), dialog =>
                {
                    var add = new AddPropertiesWindow(dialog);
                    Draw(add.Body, add, dialog, 400, 330);
                    Picture(add.Body, "add.png");
                    AddAll(dialog);
                    dialog.Paste(0, 0, "900\tD1\n1200\tD2\nwide\tD3");
                    var window = new BlockTableWindow(dialog);
                    dialog.Audit();
                    Draw(window.Body, window, dialog, 600, 360);
                    Picture(window.Body, "table.png");
                }));

        private static void Picture(FrameworkElement body, string name)
        {
            string folder = Environment.GetEnvironmentVariable("OPENCAD2D_SHOTS");

            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            var bitmap = new RenderTargetBitmap(
                (int)body.ActualWidth,
                (int)body.ActualHeight,
                96,
                96,
                PixelFormats.Pbgra32
            );
            bitmap.Render(body);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using (FileStream stream = File.Create(Path.Combine(folder, name)))
            {
                encoder.Save(stream);
            }
        }
    }
}
