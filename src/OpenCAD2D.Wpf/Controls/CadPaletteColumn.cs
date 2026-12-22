using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The palettes docked at one side of the drawing, one under another with a bar between two that drags, and the edge to
    /// the drawing that drags the width of all of them.
    /// </summary>
    internal sealed class CadPaletteColumn : Grid
    {
        private readonly Grid _stack = new Grid();
        private readonly List<CadPaletteFrame> _frames = new List<CadPaletteFrame>();
        private readonly List<Thumb> _bars = new List<Thumb>();

        public CadPaletteColumn()
        {
            Panel = new Border { Width = 312.0, Child = _stack };
            Panel.SetResourceReference(Border.BackgroundProperty, "GhPanel");
            Panel.SetResourceReference(Border.BorderBrushProperty, "GhBorder");
            Edge = new Thumb
            {
                Width = 5.0,
                Cursor = Cursors.SizeWE,
                Template = Clear(),
            };
            Children.Add(Panel);
            Children.Add(Edge);
            Visibility = Visibility.Collapsed;
        }

        /// <summary>Gets the border whose width is the column's.</summary>
        internal Border Panel { get; }

        /// <summary>Gets the edge to the drawing.</summary>
        internal Thumb Edge { get; }

        /// <summary>Gets the palettes shown, from the top.</summary>
        internal IReadOnlyList<CadPaletteFrame> Frames => _frames;

        /// <summary>A bar dragged: which one, from the top, and how far down.</summary>
        internal event Action<int, double> BarDragged;

        /// <summary>A bar let go.</summary>
        internal event Action BarDone;

        /// <summary>
        /// Shows the palettes from the top with their shares of the height, none under 120. A palette that stays is not taken
        /// out of the tree, so it keeps the keyboard.
        /// </summary>
        internal void Show(IReadOnlyList<CadPaletteFrame> frames, IReadOnlyList<double> shares)
        {
            Keep(frames);

            foreach (Thumb bar in _bars)
            {
                _stack.Children.Remove(bar);
            }

            _bars.Clear();
            _frames.Clear();
            _frames.AddRange(frames);
            _stack.RowDefinitions.Clear();

            for (int i = 0; i < frames.Count; i++)
            {
                if (i > 0)
                {
                    _stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    Thumb bar = Bar(i - 1);
                    SetRow(bar, _stack.RowDefinitions.Count - 1);
                    _bars.Add(bar);
                    _stack.Children.Add(bar);
                }

                _stack.RowDefinitions.Add(
                    new RowDefinition
                    {
                        Height = new GridLength(shares[i], GridUnitType.Star),
                        MinHeight = frames.Count > 1 ? CadPaletteLayout.MinHeight : 0.0,
                    }
                );
                SetRow(frames[i], _stack.RowDefinitions.Count - 1);

                if (!_stack.Children.Contains(frames[i]))
                {
                    _stack.Children.Add(frames[i]);
                }
            }

            Visibility = frames.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Takes out the palettes that are not among these, before another column takes them.</summary>
        internal void Keep(IReadOnlyList<CadPaletteFrame> staying)
        {
            foreach (CadPaletteFrame gone in _frames.Where(f => !staying.Contains(f)).ToList())
            {
                _stack.Children.Remove(gone);
                _frames.Remove(gone);
            }
        }

        /// <summary>Gives the palettes shown these shares of the height.</summary>
        internal void SetShares(IReadOnlyList<double> shares)
        {
            for (int i = 0; i < _frames.Count; i++)
            {
                _stack.RowDefinitions[2 * i].Height = new GridLength(shares[i], GridUnitType.Star);
            }
        }

        private Thumb Bar(int index)
        {
            var bar = new Thumb
            {
                Height = CadPaletteLayout.Bar,
                Cursor = Cursors.SizeNS,
                Template = Clear("GhBorder"),
            };
            bar.DragDelta += (s, e) => BarDragged?.Invoke(index, e.VerticalChange);
            bar.DragCompleted += (s, e) => BarDone?.Invoke();
            return bar;
        }

        private static ControlTemplate Clear(string resource = null)
        {
            var border = new FrameworkElementFactory(typeof(Border));

            if (resource == null)
            {
                border.SetValue(Border.BackgroundProperty, System.Windows.Media.Brushes.Transparent);
            }
            else
            {
                border.SetResourceReference(Border.BackgroundProperty, resource);
            }

            return new ControlTemplate(typeof(Thumb)) { VisualTree = border };
        }
    }
}
