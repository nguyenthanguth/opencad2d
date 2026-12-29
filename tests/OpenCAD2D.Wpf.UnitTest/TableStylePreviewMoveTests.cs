using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The preview of a table style moved and zoomed as that of a dimension style, and its words under the frame instead of
    /// chips on the drawing.
    /// </summary>
    public sealed class TableStylePreviewMoveTests
    {
        private static TableStyleModifyViewModel Dialog()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "tables.dxf");
            CadTableStyleEditor.AddStandard(document);
            return new TableStyleModifyViewModel(document, "Standard", false);
        }

        private static void OnView(Action<TableStyleModifyViewModel, TableStylePreview> test) =>
            PythonWindowKit.OnWindowThread(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                TableStyleModifyViewModel model = Dialog();
                var view = new TableStylePreview
                {
                    Settings = model.Settings,
                    Model = model.Preview,
                    DpiOverride = 1.0,
                };
                view.Measure(new Size(328, 240));
                view.Arrange(new Rect(0, 0, 328, 240));
                test(model, view);
            });

        private static void Send(
            TableStylePreview view,
            RoutedEvent routed,
            Point at,
            MouseButton button = MouseButton.Left,
            int clicks = 1
        )
        {
            view.Pointer = _ => at;
            MouseEventArgs args;

            if (routed == UIElement.MouseMoveEvent)
            {
                args = new MouseEventArgs(Mouse.PrimaryDevice, 0);
            }
            else if (routed == UIElement.MouseWheelEvent)
            {
                args = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120);
            }
            else
            {
                args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button);
                typeof(MouseButtonEventArgs).GetProperty("ClickCount").SetValue(args, clicks);
            }

            args.RoutedEvent = routed;
            view.RaiseEvent(args);
        }

        // Where the table starts down the middle of the frame, as the rows found under the points tell.
        private static double Top(TableStylePreview view)
        {
            for (double y = 0; y < 240; y += 0.25)
            {
                if (view.HitTest(new Point(164, y)).Part != TablePart.None)
                {
                    return y;
                }
            }

            return double.NaN;
        }

        [Theory]
        [InlineData(MouseButton.Left)]
        [InlineData(MouseButton.Middle)]
        public void ADragMovesTheTable_AndIsNoClick(MouseButton button)
        {
            OnView(
                (model, view) =>
                {
                    string picked = model.CellStyle;
                    double top = Top(view);

                    Send(view, UIElement.MouseDownEvent, new Point(164, 60), button);
                    Send(view, UIElement.MouseMoveEvent, new Point(164, 90), button);
                    Send(view, UIElement.MouseUpEvent, new Point(164, 90), button);

                    Assert.Equal(top + 30.0, Top(view), 0);
                    Assert.Equal(picked, model.CellStyle);
                }
            );
        }

        [Fact]
        public void TheWheelZoomsAtThePointer_ADoubleClickShowsAll_AndSomeOfTheTableStaysInSight()
        {
            OnView(
                (model, view) =>
                {
                    double scale = view.Scale;
                    double top = Top(view);

                    Send(view, UIElement.MouseWheelEvent, new Point(164, top));
                    Assert.Equal(1.2 * scale, view.Scale, 9);
                    Assert.Equal(top, Top(view), 0);

                    Send(view, UIElement.MouseDownEvent, new Point(100, 100));
                    Send(view, UIElement.MouseMoveEvent, new Point(100, 5000));
                    Send(view, UIElement.MouseUpEvent, new Point(100, 5000));
                    Assert.InRange(Top(view), 200.0, 217.0);

                    Send(view, UIElement.MouseDownEvent, new Point(100, 100), MouseButton.Left, 2);
                    Assert.Equal(scale, view.Scale, 9);
                    Assert.Equal(top, Top(view), 0);
                }
            );
        }

        [Fact]
        public void TheKeysMoveZoomAndShowAll()
        {
            OnView(
                (model, view) =>
                {
                    double top = Top(view);

                    void Press(Key key)
                    {
                        var args = new KeyEventArgs(Keyboard.PrimaryDevice, new NoSource(), 0, key)
                        {
                            RoutedEvent = UIElement.KeyDownEvent,
                        };
                        view.RaiseEvent(args);
                        Assert.True(args.Handled);
                    }

                    Assert.True(view.Focusable);
                    Press(Key.Down);
                    Assert.Equal(top + 32.0, Top(view), 0);
                    Press(Key.OemPlus);
                    Assert.Equal(1.2, view.Zoom, 9);
                    Press(Key.Home);
                    Assert.Equal(1.0, view.Zoom, 9);
                    Assert.Equal(top, Top(view), 0);
                }
            );
        }

        private sealed class NoSource : PresentationSource
        {
            public override Visual RootVisual
            {
                get => null;
                set { }
            }

            public override bool IsDisposed => false;

            protected override CompositionTarget GetCompositionTargetCore() => null;
        }

        [Fact]
        public void TheMagnifierGoesOnceTheTableIsZoomedToTwiceFit()
        {
            OnView(
                (model, view) =>
                {
                    model.SetFocused("HorizontalMargin", true);
                    var target = new RenderTargetBitmap(328, 240, 96, 96, PixelFormats.Pbgra32);

                    void Draw()
                    {
                        view.InvalidateVisual();
                        view.UpdateLayout();
                        target.Render(view);
                    }

                    Draw();
                    Assert.False(view.InsetFrame.IsEmpty);
                    view.ZoomAtDip(new Point(164, 120), 2.0);
                    Draw();
                    Assert.True(view.InsetFrame.IsEmpty);
                }
            );
        }

        [Fact]
        public void TheWordsOfTheFieldStandUnderTheFrames_AndNoChipIsLaidOnTheTable()
        {
            OnView(
                (model, view) =>
                {
                    Assert.Equal(string.Empty, model.Preview.TableLine);

                    model.SetFocused("Direction", true);
                    Assert.Equal("Table direction = Down ↓", model.Preview.TableLine);
                    Assert.Equal(string.Empty, model.Preview.CellLine);
                    view.InvalidateVisual();
                    view.UpdateLayout();
                    var target = new RenderTargetBitmap(328, 240, 96, 96, PixelFormats.Pbgra32);
                    target.Render(view);
                    var corner = new byte[4];
                    target.CopyPixels(new Int32Rect(12, 240 - 16, 1, 1), corner, 4, 0);
                    Assert.Equal((255, 255, 255), (corner[0], corner[1], corner[2]));
                    model.SetFocused("Direction", false);

                    model.SetFocused("HorizontalMargin", true);
                    Assert.Equal("Horizontal margin = 1.5 · words centred", model.Preview.TableLine);
                    Assert.Equal("Horizontal margin = 1.5 · words centred", model.Preview.CellLine);
                    var said = new List<string>();
                    model.Preview.PropertyChanged += (s, e) => said.Add(e.PropertyName);
                    model.HorizontalMargin = "2";
                    Assert.Contains("TableLine", said);
                    Assert.Equal("Horizontal margin = 2 · words centred", model.Preview.CellLine);
                    model.SetFocused("HorizontalMargin", false);

                    model.SetFocused("Fill", true);
                    Assert.Equal("Fill color  Suppressed", model.Preview.TableLine);
                }
            );
        }

        [Fact]
        public void TheModifyDialogHasALineUnderEachPreview_AndNothingMovesAsFieldsAreChosen()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                TableStyleModifyViewModel model = Dialog();
                var window = new TableStyleModifyWindow(model);

                try
                {
                    FrameworkElement body = window.Body;
                    window.Content = null;
                    body.DataContext = model;

                    void Settle()
                    {
                        body.Measure(new Size(window.Width, window.Height));
                        body.Arrange(new Rect(0, 0, window.Width, window.Height));
                        body.UpdateLayout();
                    }

                    Settle();
                    var table = (TextBlock)window.FindName("TableLine");
                    var cell = (TextBlock)window.FindName("CellLine");
                    Point at = cell.TranslatePoint(new Point(), body);

                    model.SetFocused("HorizontalMargin", true);
                    Settle();

                    Assert.Equal("Horizontal margin = 1.5 · words centred", table.Text);
                    Assert.Equal("Horizontal margin = 1.5 · words centred", cell.Text);
                    Assert.Equal(at, cell.TranslatePoint(new Point(), body));
                    Assert.True(cell.ActualHeight > 0 && at.Y + cell.ActualHeight <= window.Height, at.ToString());
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
