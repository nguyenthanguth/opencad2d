using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <content>
    /// An input method of the Text Services Framework (the Japanese, Chinese and Telex keyboards of Windows) is heard by WPF,
    /// which raises the text composition events; an older one through IMM32 sends the window its WM_IME messages. Both show
    /// the letters the same way.
    ///
    /// Composing with an input method (Vietnamese Telex, Japanese, Chinese): the letters stand at the caret in the text's own
    /// font, height and colour, the words after them moved along, underlined; the clause being converted 2 px, converted
    /// letters 1 px, those not yet converted dashed. They are no part of the MTEXT until finished. Esc drops them and leaves
    /// the editor open; Enter or Tab finishes them and does not go to the next cell; a click elsewhere finishes them first.
    /// The candidate list is Windows' own, put below the line at the first letter composed.
    /// </content>
    public sealed partial class CadMTextEditBox
    {
        private const double CandidateGap = 4.0;
        private static readonly DashStyle Unconverted = Frozen(new DashStyle(new[] { 3.0, 2.0 }, 0.0));

        private byte[] _attributes = Array.Empty<byte>();
        private HwndSource _imeSource;
        private Rect _placed = Rect.Empty;

        // The context of the message being handled, or of the window: what a commit or Esc is answered on.
        private Func<ICadImeContext> _imeContext;

        // The composition WPF tells of, and the one the editor ended itself, whose result is not typed a second time.
        private TextComposition _composition;
        private TextComposition _ended;

        private bool IsComposing => _model != null && _model.Editor.Composing.Length > 0;

        private static DashStyle Frozen(DashStyle style)
        {
            style.Freeze();
            return style;
        }

        private void HearTextCompositions()
        {
            AddHandler(TextCompositionManager.TextInputStartEvent, new TextCompositionEventHandler(OnComposed));
            AddHandler(TextCompositionManager.TextInputUpdateEvent, new TextCompositionEventHandler(OnComposed));
        }

        private void OnComposed(object sender, TextCompositionEventArgs e)
        {
            if (_model == null || ReferenceEquals(e.TextComposition, _ended))
            {
                return;
            }

            _composition = e.TextComposition;
            string text = e.TextComposition.CompositionText;

            // WPF says neither the clause nor the caret: the letters are underlined as not yet converted, the caret after them.
            Compose(text, text?.Length ?? 0, null);

            if (IsComposing && _imeContext != null)
            {
                ICadImeContext context = _imeContext();
                PlaceCandidates(context);
                (context as IDisposable)?.Dispose();
            }
        }

        // Whether text typed is the result of a composition the editor ended itself; else the composition is over.
        private bool EndsComposition(TextCompositionEventArgs e)
        {
            if (ReferenceEquals(e.TextComposition, _ended))
            {
                _ended = null;
                return true;
            }

            _composition = null;

            // A composition ended with nothing: the letters were taken back.
            if (IsComposing && string.IsNullOrEmpty(e.Text))
            {
                Compose(string.Empty, 0, null);
            }

            return false;
        }

        // Has WPF's composition end; what it types then is already in the editor, or was dropped.
        private void EndTextComposition()
        {
            if (_composition != null)
            {
                _ended = _composition;
                _composition = null;
                _ended.Complete();
            }
        }

        /// <summary>Shows letters being composed, with the attribute of each as the input method gives it.</summary>
        internal void Compose(string text, int caret, byte[] attributes)
        {
            if (_model == null)
            {
                return;
            }

            _attributes = attributes ?? Array.Empty<byte>();
            _model.Editor.Compose(text, caret);
            InvalidateVisual();
        }

        /// <summary>Gets where the first letter being composed stands: its left, and its line's top and foot; empty with none.</summary>
        internal Rect CompositionLine()
        {
            Relayout();

            if (!IsComposing || _layout == null || _layout.LineCount == 0)
            {
                return Rect.Empty;
            }

            int first = _model.Editor.SelectionStart;
            int line = _layout.LineOfPlace(first);
            double left = PixelX(_layout.XOf(first));
            double right = PixelX(_layout.RightOf(first + _model.Editor.Composing.Length - 1));
            return new Rect(
                new Point(left, PixelY(_layout.TopOf(line))),
                new Point(Math.Max(left, right), PixelY(_layout.BottomOf(line)))
            );
        }

        /// <summary>A message of the input method; true where it is taken and Windows is not to draw the letters itself.</summary>
        internal bool HandleImeMessage(int message, long lParam, ICadImeContext context)
        {
            if (_model == null)
            {
                return false;
            }

            switch (message)
            {
                case CadImeContext.StartComposition:
                    return true;
                case CadImeContext.EndComposition:
                    Compose(string.Empty, 0, null);
                    _placed = Rect.Empty;
                    return true;
                case CadImeContext.Composition:
                    if ((lParam & CadImeContext.ResultString) != 0)
                    {
                        _model.Editor.Type(context.Text(CadImeContext.ResultString));
                    }

                    if ((lParam & CadImeContext.CompositionString) != 0)
                    {
                        Compose(context.Text(CadImeContext.CompositionString), context.Caret(), context.Attributes());
                        PlaceCandidates(context);
                    }
                    else if ((lParam & CadImeContext.ResultString) == 0)
                    {
                        // Neither: the letters were all taken back.
                        Compose(string.Empty, 0, null);
                    }

                    return true;
                default:
                    return false;
            }
        }

        // Tells Windows where the letters stand, in the window's pixels, again after a zoom, a pan or a scroll.
        private void PlaceCandidates(ICadImeContext context)
        {
            Rect line = CompositionLine();

            if (line.IsEmpty)
            {
                return;
            }

            Matrix device = Matrix.Identity;
            Rect inWindow = line;

            if (_imeSource?.RootVisual is Visual root && _imeSource.CompositionTarget != null)
            {
                device = _imeSource.CompositionTarget.TransformToDevice;
                inWindow = TransformToAncestor(root).TransformBounds(line);
            }

            _placed = line;
            var below = new Point(inWindow.Left, inWindow.Bottom + CandidateGap);
            context.Place(device.Transform(below), Rect.Transform(inWindow, device));
        }

        private void HearInputMethod()
        {
            _imeSource = PresentationSource.FromVisual(this) as HwndSource;

            if (_imeSource == null)
            {
                return;
            }

            IntPtr window = _imeSource.Handle;
            _imeContext = () => new CadImeContext(window);
            _imeSource.AddHook(OnImeMessage);
            LayoutUpdated += OnImeLayoutUpdated;
        }

        private void LeaveInputMethod()
        {
            FinishComposition();
            _imeSource?.RemoveHook(OnImeMessage);
            LayoutUpdated -= OnImeLayoutUpdated;
            _imeSource = null;
            _imeContext = null;
        }

        private IntPtr OnImeMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == CadImeContext.SetContext)
            {
                handled = true;
                return CadImeContext.DefWindowProc(
                    window,
                    message,
                    wParam,
                    new IntPtr(lParam.ToInt64() & ~CadImeContext.ShowCompositionWindow)
                );
            }

            if (
                message == CadImeContext.StartComposition
                || message == CadImeContext.EndComposition
                || message == CadImeContext.Composition
            )
            {
                using var context = new CadImeContext(window);
                handled = HandleImeMessage(message, lParam.ToInt64(), context);
            }

            return IntPtr.Zero;
        }

        private void OnImeLayoutUpdated(object sender, EventArgs e)
        {
            if (IsComposing && CompositionLine() != _placed && _imeContext != null)
            {
                ICadImeContext context = _imeContext();
                PlaceCandidates(context);
                (context as IDisposable)?.Dispose();
            }
        }

        /// <summary>Keeps the letters being composed as they stand, and has the input method let go of them.</summary>
        private void FinishComposition()
        {
            if (_model != null && _model.Editor.CommitComposition())
            {
                EndTextComposition();
                DropInInputMethod();
            }
        }

        private void DropInInputMethod()
        {
            if (_imeContext != null)
            {
                ICadImeContext context = _imeContext();
                context.Cancel();
                (context as IDisposable)?.Dispose();
            }
        }

        // Esc, Enter and Tab while letters are composed are the composition's, where the input method did not take them.
        private bool HandleComposingKey(Key key)
        {
            if (!IsComposing)
            {
                return false;
            }

            switch (key)
            {
                case System.Windows.Input.Key.Escape:
                    Compose(string.Empty, 0, null);
                    EndTextComposition();
                    DropInInputMethod();
                    return true;
                case System.Windows.Input.Key.Enter:
                case System.Windows.Input.Key.Tab:
                    FinishComposition();
                    return true;
                default:
                    return false;
            }
        }

        private void DrawComposition(DrawingContext dc)
        {
            if (!IsComposing || _layout.LineCount == 0)
            {
                return;
            }

            int first = _model.Editor.SelectionStart;

            for (int i = 0; i < _model.Editor.Composing.Length; i++)
            {
                // ATTR_TARGET_CONVERTED 1 and ATTR_TARGET_NOTCONVERTED 3 are the clause being converted; 2 is converted.
                int attribute = i < _attributes.Length ? _attributes[i] : 0;
                int place = first + i;
                int line = _layout.LineOfPlace(place);
                var pen = new Pen(BrushOf(DefaultRgb, true), attribute == 1 || attribute == 3 ? 2.0 : 1.0);

                if (attribute != 1 && attribute != 2 && attribute != 3)
                {
                    pen.DashStyle = Unconverted;
                }

                double y = PixelY(_layout.BaselineOf(line)) + 3.0;
                dc.DrawLine(
                    pen,
                    new Point(PixelX(_layout.XOf(place)), y),
                    new Point(PixelX(_layout.RightOf(place)), y)
                );
            }
        }
    }
}
