using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The column letters and row numbers round a broken table, as AutoCAD 2021 draws them: on every piece, the numbers
    /// going on from piece to piece, and a click on a band picking the column or the row of that piece. The table has 8 rows
    /// 20 high and columns of 30, 35 and 40, broken at a height of 65 with a spacing of 40: three pieces of rows 1 to 3, 4
    /// to 6 and 7 to 8 at x = 0, 145 and 290.
    /// </summary>
    public sealed class BrokenTableBandTests
    {
        private const int Width = 1000;
        private const int Height = 600;
        private const int Band = 0x5B6573;

        private static void OnCanvas(bool labels, Action<MainViewModel, CadCanvas> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    var database = new DxfDatabase("AC1032");
                    var table = new DxfTable(new GeoPoint3(0, 0, 0), 8, 3, 20.0, 35.0);
                    database.ModelSpace.AppendEntity(table);
                    table.SetColumnWidth(0, 30.0);
                    table.SetColumnWidth(2, 40.0);
                    table.RecomputeTableBlock();
                    table.BreakEnabled = true;
                    table.TableBreakHeight = 65.0;
                    table.BreakSpacing = 40.0;
                    table.RepeatTopLabels = labels;
                    table.RecomputeTableBlock();
                    var model = new MainViewModel();
                    model.OpenDocument(CadDocument.From(database, "bands.dxf"));
                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                        CellClicked = (point, shift) => model.SelectTableCellAt(point, shift),
                        CellOutline = () => model.TableCellOutline(),
                        CellsLetGo = () => model.ClearTableCell(),
                    };
                    Wire(model, canvas);
                    canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                    canvas.Measure(new Size(Width, Height));
                    canvas.Arrange(new Rect(0, 0, Width, Height));
                    canvas.RenderNow();
                    model.View.ZoomTo(model.Document.GetDisplay(model.Space).Bounds, 0.08);
                    model.NotifyViewChangedByUser();
                    canvas.RenderNow();
                    test(model, canvas);
                    canvas.Dispose();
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

        // As CadWorkspace wires the canvas; by name, so that the tests can be seen red without what is new.
        private static void Wire(MainViewModel model, CadCanvas canvas)
        {
            var bands = typeof(CadCanvas).GetProperty("CellBands");
            var clicked = typeof(CadCanvas).GetProperty("CellBandClicked");

            if (bands == null || clicked == null)
            {
                return;
            }

            bands.SetValue(
                canvas,
                Delegate.CreateDelegate(bands.PropertyType, model, typeof(MainViewModel).GetMethod("TableCellBands"))
            );
            clicked.SetValue(
                canvas,
                Delegate.CreateDelegate(
                    clicked.PropertyType,
                    model,
                    typeof(MainViewModel).GetMethod("SelectTableCells")
                )
            );
        }

        private static Point At(CadCanvas canvas, double x, double y) => CanvasMouseTests.At(canvas, x, y);

        private static int[] Pixels(CadCanvas canvas, double zoom = 1.0)
        {
            canvas.RenderNow();
            canvas.UpdateLayout();
            var bitmap = new RenderTargetBitmap(
                (int)(Width * zoom),
                (int)(Height * zoom),
                96 * zoom,
                96 * zoom,
                PixelFormats.Pbgra32
            );
            bitmap.Render(canvas);
            string folder = Environment.GetEnvironmentVariable("C35_OUT");

            if (folder != null)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));

                using (
                    var file = System.IO.File.Create(
                        System.IO.Path.Combine(
                            folder,
                            "bands_" + (int)(zoom * 100) + "_" + Guid.NewGuid().ToString("N") + ".png"
                        )
                    )
                )
                {
                    encoder.Save(file);
                }
            }

            var pixels = new int[bitmap.PixelWidth * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
            return pixels;
        }

        // How many pixels of a box are the indicator colour, or the amber of the range.
        private static int Count(int[] pixels, Point from, double width, double height, int colour)
        {
            int count = 0;

            for (int y = (int)Math.Round(from.Y); y < (int)Math.Round(from.Y + height); y++)
            {
                for (int x = (int)Math.Round(from.X); x < (int)Math.Round(from.X + width); x++)
                {
                    count += (pixels[y * Width + x] & 0xFFFFFF) == colour ? 1 : 0;
                }
            }

            return count;
        }

        // The band over the middle of column B of a piece, and the band left of a row's middle.
        private static Point OverB(CadCanvas canvas, double piece) =>
            new Point(At(canvas, piece + 47.5, 0).X, At(canvas, piece + 47.5, 0).Y - 8);

        private static Point LeftOfRow(CadCanvas canvas, double piece, int row) =>
            new Point(At(canvas, piece, -20 * row - 10).X - 11, At(canvas, piece, -20 * row - 10).Y);

        private static bool Banded(int[] pixels, Point at) =>
            Count(pixels, new Point(at.X - 8, at.Y - 5), 16, 10, Band) > 30;

        [Fact]
        public void EveryPieceHasItsLettersAndNumbers()
        {
            OnCanvas(false, (model, canvas) =>
            {
                // Cell B5, in the second piece.
                Assert.True(model.SelectTableCellAt(new GeoPoint2(192.5, -30), false));
                Assert.Equal(4, model.TableCell.Range.TopRow);
                int[] pixels = Pixels(canvas);
                Pixels(canvas, 2.0);

                Assert.True(Banded(pixels, LeftOfRow(canvas, 0, 1)), "rows of the first piece");
                Assert.True(Banded(pixels, LeftOfRow(canvas, 145, 0)), "rows of the second piece");
                Assert.True(Banded(pixels, LeftOfRow(canvas, 290, 1)), "rows of the third piece");

                // Column A's letter band over each piece, and nothing below the last piece's two rows.
                foreach (double piece in new[] { 0.0, 145.0, 290.0 })
                {
                    Point a = At(canvas, piece + 6, 0);
                    Assert.True(Count(pixels, new Point(a.X - 5, a.Y - 13), 10, 10, Band) > 50, "letters " + piece);
                }

                Assert.False(Banded(pixels, LeftOfRow(canvas, 290, 2)));
            });
        }

        [Theory]
        // The first piece holds the merged title, to which a range grows as a dragged one does.
        [InlineData(0.0, 0, 0, 2, 2)]
        [InlineData(145.0, 3, 1, 5, 1)]
        [InlineData(290.0, 6, 1, 7, 1)]
        public void AClickOnALetterPicksTheColumnOfThatPiece(double piece, int top, int left, int bottom, int right)
        {
            OnCanvas(false, (model, canvas) =>
            {
                Assert.True(model.SelectTableCellAt(new GeoPoint2(10, -30), false));

                CanvasMouseTests.Click(canvas, OverB(canvas, piece));

                Assert.NotNull(model.TableCell);
                DxfCellRange range = model.TableCell.Range;
                Assert.Equal(
                    (top, left, bottom, right),
                    (range.TopRow, range.LeftColumn, range.BottomRow, range.RightColumn)
                );
            });
        }

        [Theory]
        // Row 3 of the first piece: beside row 2, the one selected, stands the grip of its left side.
        [InlineData(0.0, 2, 2)]
        [InlineData(145.0, 0, 3)]
        [InlineData(290.0, 1, 7)]
        public void AClickOnANumberPicksThatRow(double piece, int place, int row)
        {
            OnCanvas(false, (model, canvas) =>
            {
                Assert.True(model.SelectTableCellAt(new GeoPoint2(10, -30), false));

                CanvasMouseTests.Click(canvas, LeftOfRow(canvas, piece, place));

                Assert.NotNull(model.TableCell);
                DxfCellRange range = model.TableCell.Range;
                Assert.Equal((row, 0, row, 2), (range.TopRow, range.LeftColumn, range.BottomRow, range.RightColumn));
            });
        }

        [Fact]
        public void TheLabelsRepeatedOverAPieceHaveNoNumber()
        {
            OnCanvas(true, (model, canvas) =>
            {
                DxfTable table = model.Document.ModelSpace.Block.OfType<DxfTable>().Single();
                var bands = CadTableEditor.Pieces(table);
                Assert.True(bands.Count > 1 && bands[0].First > 0, "labels repeated");
                Assert.True(model.SelectTableCellAt(new GeoPoint2(10, -50), false));
                DxfCellRange before = model.TableCell.Range;

                // A click beside a repeated label picks nothing and keeps the cells.
                CanvasMouseTests.Click(canvas, LeftOfRow(canvas, 145, 0));
                Assert.NotNull(model.TableCell);
                Assert.Equal(before.TopRow, model.TableCell.Range.TopRow);

                // The first row under the labels of the second piece is the piece's first of its own.
                CanvasMouseTests.Click(canvas, LeftOfRow(canvas, 145, bands[0].First));
                Assert.Equal(bands[1].First, model.TableCell.Range.TopRow);
            });
        }
    }
}
