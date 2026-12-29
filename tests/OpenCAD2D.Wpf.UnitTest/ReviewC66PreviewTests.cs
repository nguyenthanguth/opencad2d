using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The preview of the style dialogs under a hand that does two things at once (the wheel, a key or Fit while it drags), and
    /// its layout: the words of the field stand under the frame, not on the drawing, and the magnifier covers no lit part.
    /// </summary>
    public sealed class ReviewC66PreviewTests
    {
        private static void OnView(double width, double height, Action<DimStyleEditViewModel, StylePreviewView> test) =>
            PythonWindowKit.OnWindowThread(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "review.dxf");
                var editor = new DimStyleEditViewModel(
                    document,
                    DimStyleEditMode.Modify,
                    CadDimStyleEditor.Current(document.Database)
                )
                {
                    Tab = "Lines",
                };
                var view = new StylePreviewView { Model = editor.PreviewModel, DpiOverride = 1.0 };
                view.Measure(new Size(width, height));
                view.Arrange(new Rect(0, 0, width, height));
                view.Redraw();
                test(editor, view);
            });

        private static void Send(StylePreviewView view, RoutedEvent routed, Point at)
        {
            view.Pointer = _ => at;
            MouseEventArgs args =
                routed == UIElement.MouseMoveEvent ? new MouseEventArgs(Mouse.PrimaryDevice, 0)
                : routed == UIElement.MouseWheelEvent ? new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120)
                : new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left);
            args.RoutedEvent = routed;
            view.RaiseEvent(args);
        }

        private static Point Shown(StylePreviewView view, Point at)
        {
            view.View.ScreenToDrawing(at.X, at.Y, out double x, out double y);
            return new Point(x, y);
        }

        private static void Focus(DimStyleEditViewModel editor, string tab, string key, StylePreviewView view)
        {
            editor.Tab = tab;
            editor.SetFocused(editor.Fields.First(f => f.PreviewKey == key), true);
            view.Redraw();
        }

        [Fact]
        public void TheWheelTurnedInADragZoomsAtThePointerAndTheDragGoesOn()
        {
            OnView(432, 340, (editor, view) =>
            {
                var from = new Point(200, 170);
                Point drawing = Shown(view, from);

                Send(view, UIElement.MouseDownEvent, from);
                Send(view, UIElement.MouseMoveEvent, new Point(230, 170));
                Send(view, UIElement.MouseWheelEvent, new Point(230, 170));
                Send(view, UIElement.MouseMoveEvent, new Point(240, 180));

                Point under = Shown(view, new Point(240, 180));
                Assert.Equal(drawing.X, under.X, 6);
                Assert.Equal(drawing.Y, under.Y, 6);
                Assert.Equal(120.0, editor.PreviewModel.ZoomPercent);
                Send(view, UIElement.MouseUpEvent, new Point(240, 180));
            });
        }

        [Fact]
        public void FitInADragShowsAllAndTheNextMoveGoesOnFromThere()
        {
            OnView(432, 340, (editor, view) =>
            {
                Send(view, UIElement.MouseDownEvent, new Point(200, 170));
                Send(view, UIElement.MouseMoveEvent, new Point(300, 170));
                view.Fit();
                Point drawing = Shown(view, new Point(300, 170));
                Send(view, UIElement.MouseMoveEvent, new Point(310, 175));

                Point under = Shown(view, new Point(310, 175));
                Assert.Equal(drawing.X, under.X, 6);
                Assert.Equal(drawing.Y, under.Y, 6);
                Send(view, UIElement.MouseUpEvent, new Point(310, 175));
            });
        }

        [Fact]
        public void APartClickedRightAfterADragGoesToItsFieldThoughThePointerDidNotMoveAgain()
        {
            OnView(432, 340, (editor, view) =>
            {
                string asked = null;
                editor.PreviewModel.FieldRequested += (s, key) => asked = key;
                CadStyleSample sample = editor.PreviewModel.Sample;
                CadDocument document = CadStylePreview.DocumentOf(sample, editor.PreviewModel.Fonts);
                string arrow = sample.Parts.First(p => p.Part == CadStylePart.Arrow2).Handles[0];
                DisplayItem2 item = document.GetDisplay(document.ModelSpace).Items.First(i => i.Handle == arrow);
                view.View.DrawingToPixel(
                    (item.Bounds.MinX + item.Bounds.MaxX) / 2.0,
                    (item.Bounds.MinY + item.Bounds.MaxY) / 2.0,
                    out double x,
                    out double y
                );
                var from = new Point(x, y);
                Point to = from + new Vector(30, 20);

                Send(view, UIElement.MouseMoveEvent, from);
                Send(view, UIElement.MouseDownEvent, from);
                Send(view, UIElement.MouseMoveEvent, to);
                Send(view, UIElement.MouseUpEvent, to);
                Send(view, UIElement.MouseDownEvent, to);
                Send(view, UIElement.MouseUpEvent, to);

                Assert.NotNull(asked);
            });
        }

        [Fact]
        public void NoWordsOfAFieldAreLaidOnTheDrawing()
        {
            OnView(432, 340, (editor, view) =>
            {
                // "Every part · DIMSCALE = 1" stood in the lower left corner, filled in the lit colour.
                Focus(editor, "Fit", "DIMSCALE", view);
                var target = new RenderTargetBitmap(432, 340, 96, 96, PixelFormats.Pbgra32);
                target.Render(view);
                var corner = new byte[4];
                target.CopyPixels(new Int32Rect(11, 340 - 18, 1, 1), corner, 4, 0);
                Assert.Equal((0, 0, 0), (corner[0], corner[1], corner[2]));
            });
        }

        [Fact]
        public void TheMagnifierGoesOnceTheUserHasZoomedToTwiceFit()
        {
            OnView(432, 340, (editor, view) =>
            {
                Focus(editor, "Lines", "DIMEXO", view);
                Assert.NotNull(view.Magnified);

                view.ZoomAtDip(new Point(216, 170), 1.9);
                Assert.NotNull(view.Magnified);

                view.ZoomAtDip(new Point(216, 170), 2.0 / 1.9);
                Assert.Null(view.Magnified);

                view.Fit();
                Assert.NotNull(view.Magnified);
            });
        }

        [Theory]
        [InlineData(298, 166)]
        [InlineData(298, 188)]
        [InlineData(432, 340)]
        public void TheMagnifierCoversNoLitPartOfAnyField(double width, double height)
        {
            OnView(width, height, (editor, view) =>
            {
                var covered = new List<string>();
                var shown = 0;

                foreach (string tab in editor.TabChips.Select(t => t.Name).ToList())
                {
                    editor.Tab = tab;

                    foreach (
                        string key in editor
                            .Fields.Where(f => f.Kind != DimFieldKind.Header)
                            .Select(f => f.PreviewKey)
                            .ToList()
                    )
                    {
                        Focus(editor, tab, key, view);

                        if (view.Magnified == null)
                        {
                            continue;
                        }

                        shown++;
                        CadStyleSample sample = editor.PreviewModel.Sample;
                        CadDocument document = CadStylePreview.DocumentOf(sample, editor.PreviewModel.Fonts);

                        foreach (DisplayItem2 item in document.GetDisplay(document.ModelSpace).Items)
                        {
                            view.View.DrawingToPixel(item.Bounds.MinX, item.Bounds.MaxY, out double x0, out double y0);
                            view.View.DrawingToPixel(item.Bounds.MaxX, item.Bounds.MinY, out double x1, out double y1);

                            if (
                                editor.PreviewModel.LitHandles.Contains(item.Handle)
                                && view.InsetFrame.IntersectsWith(new Rect(new Point(x0, y0), new Point(x1, y1)))
                            )
                            {
                                covered.Add($"{key}: {view.InsetFrame}");
                                break;
                            }
                        }
                    }
                }

                Assert.Empty(covered);
                Assert.True(shown >= 5, "magnified " + shown);
            });
        }

        [Fact]
        public void AClickOnTheGroundOfThePreviewKeepsTheFieldLit()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var model = new MainViewModel();
                model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "review.dxf"));
                DimStyleEditViewModel dims = model.CreateDimStyleManager().CreateModify();
                var window = new DimStyleEditWindow(dims);

                try
                {
                    FrameworkElement body = window.Body;
                    window.Content = null;
                    body.DataContext = dims;
                    body.Measure(new Size(860, 660));
                    body.Arrange(new Rect(0, 0, 860, 660));
                    body.UpdateLayout();
                    DimFieldViewModel exe = dims.Fields.First(f => f.PreviewKey == "DIMEXE");
                    System.Windows.Controls.TextBox box = Descendants<System.Windows.Controls.TextBox>(body)
                        .First(t => ReferenceEquals(t.DataContext, exe));
                    StylePreviewView view = Descendants<StylePreviewView>(body).Single();

                    void Change(UIElement on, RoutedEvent routed, IInputElement old, IInputElement next) =>
                        on.RaiseEvent(
                            new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, old, next)
                            {
                                RoutedEvent = routed,
                            }
                        );

                    Change(box, Keyboard.GotKeyboardFocusEvent, null, box);
                    Change(box, Keyboard.LostKeyboardFocusEvent, box, view);
                    Change(view, Keyboard.GotKeyboardFocusEvent, box, view);
                    Assert.Same(exe, dims.ActiveField);

                    // The focus going on from the preview to something that is no field lets the field go.
                    Change(view, Keyboard.LostKeyboardFocusEvent, view, null);
                    Assert.Null(dims.ActiveField);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Theory]
        [InlineData("Text", "DIMTXT", "Text height  DIMTXT = 2.5")]
        [InlineData("Fit", "DIMATFIT", "Either the text or the arrows, whichever fits best")]
        [InlineData("Alternate units", "DIMPOST\\X", "DIMPOST\\X = After primary value · 28,38")]
        public void TheLineUnderTheFrameIsNotCut_AndItsTooltipSaysItWhole(string tab, string key, string shown)
        {
            OnView(432, 340, (editor, view) =>
            {
                var panel = new StylePreviewPanel { Model = editor.PreviewModel };
                panel.Measure(new Size(300, 220));
                panel.Arrange(new Rect(0, 0, 300, 220));
                panel.UpdateLayout();
                editor.Tab = tab;
                editor.SetFocused(editor.Fields.First(f => f.PreviewKey == key), true);

                var line = (System.Windows.Controls.TextBlock)panel.FindName("LineText");
                Assert.Equal(shown, line.Text);
                Assert.Equal(editor.PreviewModel.FieldLine, line.ToolTip);
                Assert.Equal(Visibility.Visible, line.Visibility);
            });
        }

        [Fact]
        public void TheMultileaderWindowsMagnifierStandsUnderTheLine_AndNothingMovesAsFieldsAreChosen()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var model = new MainViewModel();
                model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "review.dxf"));
                MLeaderStyleEditViewModel editor = model.CreateMLeaderStyleManager().CreateModify();
                var window = new MLeaderStyleEditWindow(editor);

                try
                {
                    FrameworkElement body = window.Body;
                    window.Content = null;
                    body.DataContext = editor;

                    void Settle()
                    {
                        body.Measure(new Size(960, 660));
                        body.Arrange(new Rect(0, 0, 960, 660));
                        body.UpdateLayout();
                    }

                    editor.Tab = "Content";
                    Settle();
                    StylePreviewView view = Descendants<StylePreviewView>(body).Single();
                    var inset = Descendants<StylePreviewInsetView>(body).Single();
                    double frame = view.ActualHeight;

                    editor.SetFocused(editor.Fields.First(f => f.PreviewKey == "LandingGap"), true);
                    view.Redraw();
                    Settle();
                    Assert.NotNull(view.Magnified);
                    Assert.Equal(new Rect(0, 0, 132, 100), view.InsetFrame);
                    Assert.True(inset.IsVisible || inset.Visibility == Visibility.Visible);
                    Assert.True(
                        inset.TranslatePoint(new Point(), body).Y > view.TranslatePoint(new Point(), body).Y + frame
                    );
                    Assert.Equal(frame, view.ActualHeight);

                    editor.SetFocused(editor.Fields.First(f => f.PreviewKey == "TextColor"), true);
                    view.Redraw();
                    Settle();
                    Assert.Null(view.Magnified);
                    Assert.Equal(frame, view.ActualHeight);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        private static IEnumerable<T> Descendants<T>(DependencyObject parent)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T deeper in Descendants<T>(child))
                {
                    yield return deeper;
                }
            }
        }
    }
}
