using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The canvas's part of what tools show over the drawing (transients). Those whose pixels do not meet are drawn together,
    /// each colour as one figure, which gives the same picture as one by one: 1,000 short lines apart from one another took
    /// about 18 ms a frame drawn one by one.
    /// </summary>
    public sealed partial class CadCanvas
    {
        // The side of a square of the grid that finds which transients meet, and how many squares a box may cover before it
        // is taken to meet all, in WPF units.
        private const double TransientCell = 32.0;
        private const int TransientCells = 256;
        private const int TransientItems = 64;

        /// <summary>What tools show over the drawing (transients), the lowest first; a highlighted one in the colour of the selection.</summary>
        private void DrawTransients(DrawingContext dc, CadView view, double scale)
        {
            IReadOnlyList<CadTransient> shown = Document == null ? null : CadTransients.Shown?.Invoke(Document);

            if (shown == null || WorkSpace == null)
            {
                return;
            }

            DisplayBox grown = view.VisibleBox.Inflate(4.0 * scale / view.PixelsPerUnit);

            foreach (TransientGroup group in TransientGroups(shown, view, scale))
            {
                DrawLoose(dc, view, scale, group.Items, grown, false, group.Tint);
            }
        }

        // A key of two numbers: the default hash of a long is the two exclusive-ored, the same all along a diagonal.
        private sealed class SquareKeys : IEqualityComparer<long>
        {
            public static readonly SquareKeys Instance = new SquareKeys();

            public bool Equals(long x, long y) => x == y;

            public int GetHashCode(long key) => unchecked(((int)(key >> 32) * 397) ^ (int)key);
        }

        // What is drawn at once: transients of one tint and one order of colours that meet no other of the group, in the order
        // the groups are drawn.
        private sealed class TransientGroup
        {
            public int Layer;
            public int? Tint;
            public readonly List<DisplayItem2> Items = new List<DisplayItem2>();
        }

        /// <summary>Whether each transient is drawn by itself, which a test compares the picture with.</summary>
        internal bool DrawsTransientsOneByOne { get; set; }

        /// <summary>How many figures the transients of a list are drawn in, for a test.</summary>
        internal int TransientDraws(IReadOnlyList<CadTransient> shown, CadView view) =>
            TransientGroups(shown, view, PixelScale).Count;

        // Each transient on the layer above the highest of the earlier ones it meets, so that two that share a pixel are
        // drawn in their order; a layer's transients of one tint are one group.
        private List<TransientGroup> TransientGroups(IReadOnlyList<CadTransient> shown, CadView view, double scale)
        {
            var groups = new List<TransientGroup>();
            var open = new Dictionary<(long, string), TransientGroup>();
            var grid = new Dictionary<long, List<KeyValuePair<Rect, int>>>(SquareKeys.Instance);
            var boxes = new List<Rect>();
            var looks = new PenLook.Table();
            var figures = new List<KeyValuePair<int, int>>();
            int top = -1;
            int floor = 0;

            foreach (CadTransient transient in shown)
            {
                if (transient.Items.Count == 0)
                {
                    continue;
                }

                int layer = floor;
                boxes.Clear();
                figures.Clear();
                bool alone = DrawsTransientsOneByOne || !TransientBoxes(transient, view, scale, looks, boxes, figures);

                if (alone)
                {
                    layer = top + 1;
                    floor = layer + 1;
                }
                else
                {
                    foreach (Rect box in boxes)
                    {
                        Squares(box, out int left, out int up, out int right, out int down);

                        for (int x = left; x <= right; x++)
                        {
                            for (int y = up; y <= down; y++)
                            {
                                if (!grid.TryGetValue(Square(x, y), out List<KeyValuePair<Rect, int>> there))
                                {
                                    continue;
                                }

                                for (int i = 0; i < there.Count; i++)
                                {
                                    KeyValuePair<Rect, int> other = there[i];

                                    if (other.Value >= layer && other.Key.IntersectsWith(box))
                                    {
                                        layer = other.Value + 1;
                                    }
                                }
                            }
                        }
                    }

                    foreach (Rect box in boxes)
                    {
                        Squares(box, out int left, out int up, out int right, out int down);

                        for (int x = left; x <= right; x++)
                        {
                            for (int y = up; y <= down; y++)
                            {
                                if (!grid.TryGetValue(Square(x, y), out List<KeyValuePair<Rect, int>> there))
                                {
                                    grid[Square(x, y)] = there = new List<KeyValuePair<Rect, int>>(4);
                                }

                                there.Add(new KeyValuePair<Rect, int>(box, layer));
                            }
                        }
                    }
                }

                top = Math.Max(top, layer);
                int? tint = transient.Highlight ? Options.SelectionColor : (int?)null;
                long key = ((long)layer << 1) | (transient.Highlight ? 1L : 0L);

                (long, string) kind = (key, OrderOf(figures, transient.Highlight));

                if (!open.TryGetValue(kind, out TransientGroup group))
                {
                    group = new TransientGroup { Layer = layer, Tint = tint };
                    open[kind] = group;
                    groups.Add(group);
                }

                group.Items.AddRange(transient.Items);
            }

            // By layer, and within one by when the group was begun.
            var order = new List<KeyValuePair<long, TransientGroup>>(groups.Count);

            for (int i = 0; i < groups.Count; i++)
            {
                order.Add(new KeyValuePair<long, TransientGroup>(((long)groups[i].Layer << 32) | (uint)i, groups[i]));
            }

            order.Sort((a, b) => a.Key.CompareTo(b.Key));
            return order.ConvertAll(pair => pair.Value);
        }

        // A colour's figures are drawn in the order the colours first come, and so are its linetypes and weights: a transient
        // where either is two or more has an order of its own, which its lines lie in, and is drawn only with those of the
        // same order. Nothing for the others, whose picture no order changes.
        private static string OrderOf(List<KeyValuePair<int, int>> figures, bool tinted)
        {
            bool several = false;

            for (int i = 1; i < figures.Count && !several; i++)
            {
                for (int k = 0; k < i; k++)
                {
                    bool sameColour = tinted || figures[i].Key == figures[k].Key;

                    several |=
                        !sameColour
                        || (figures[i].Value != 0 && figures[k].Value != 0 && figures[i].Value != figures[k].Value);
                }
            }

            if (!several)
            {
                return string.Empty;
            }

            var order = new StringBuilder();

            foreach (KeyValuePair<int, int> figure in figures)
            {
                order.Append(tinted ? 0 : figure.Key).Append(':').Append(figure.Value).Append(' ');
            }

            return order.ToString();
        }

        // The boxes on the screen that hold every pixel a transient paints, and the colours and looks of its items in the order
        // they first come; false where no such boxes are had (a viewport, a
        // ray, very many items, a very large box, or more line types and weights than one figure tells apart), so that it is
        // drawn by itself, over all before it and under all after. So no group holds more looks than the frame's table.
        private bool TransientBoxes(
            CadTransient transient,
            CadView view,
            double scale,
            PenLook.Table looks,
            List<Rect> boxes,
            List<KeyValuePair<int, int>> figures
        )
        {
            foreach (DisplayItem2 item in WithRuns(transient.Items))
            {
                if (item is DisplayViewport2 || item is DisplayRay2 || boxes.Count >= TransientItems)
                {
                    return false;
                }

                double width = 1.0;
                int look = 0;
                DisplayStyle style = PenLook.StyleOf(item);

                if (style != null)
                {
                    int id = looks.IdOf(style);

                    if (id != 0)
                    {
                        look = id;
                        width = looks.Looks[id - 1].Width(Options, scale);
                    }
                    else if (looks.Looks.Count >= PenLook.Limit)
                    {
                        return false;
                    }
                }

                var figure = new KeyValuePair<int, int>(item.Style?.Rgb ?? 0xFFFFFF, look);

                if (!figures.Contains(figure))
                {
                    figures.Add(figure);
                }

                DisplayBox bounds = item.Bounds;

                if (bounds.IsEmpty)
                {
                    continue;
                }

                // A text's glyphs may reach past its box, by less than its height.
                if (item is DisplayText2)
                {
                    bounds = bounds.Inflate(Math.Min(bounds.Width, bounds.Height));
                }

                var box = new Rect(ToScreen(view, new GeoPoint2(bounds.MinX, bounds.MinY), scale), new Size(0, 0));
                box.Union(ToScreen(view, new GeoPoint2(bounds.MaxX, bounds.MinY), scale));
                box.Union(ToScreen(view, new GeoPoint2(bounds.MaxX, bounds.MaxY), scale));
                box.Union(ToScreen(view, new GeoPoint2(bounds.MinX, bounds.MaxY), scale));

                // Half the pen and a pixel of antialiasing; where lines join, a mitre may reach ten halves of the pen.
                bool joins =
                    (item is DisplayPolyline2 chain && (chain.Count > 2 || chain.Closed)) || item is DisplayText2;
                double margin = joins ? (5.0 * width) + 2.0 : (0.5 * width) + 1.5;
                box.Inflate(margin, margin);

                if (!(box.Width * box.Height <= TransientCell * TransientCell * TransientCells))
                {
                    return false;
                }

                boxes.Add(box);
            }

            return true;
        }

        // The squares of the grid a box covers, and the key of one.
        private static void Squares(Rect box, out int left, out int up, out int right, out int down)
        {
            left = (int)Math.Floor(box.Left / TransientCell);
            up = (int)Math.Floor(box.Top / TransientCell);
            right = (int)Math.Floor(box.Right / TransientCell);
            down = (int)Math.Floor(box.Bottom / TransientCell);
        }

        private static long Square(int x, int y) => ((long)x << 32) | (uint)y;
    }
}
