using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// How the pen of a copy or a preview the canvas draws over the drawing differs from one solid pixel: the dashes of its
    /// linetype and the width of its line weight, as <see cref="DisplayStyle"/> holds them and the canvas's renderer draws them.
    /// A HIDDEN line moved by MOVE drags dashed, and a polyline of 0.70 mm with LWDISPLAY on drags 2.6 pixels wide (0.70 mm at 96
    /// dots per inch). Two looks with the same width and the same dashes are one, so that the lines that share them are drawn
    /// with one pen.
    /// </summary>
    internal sealed class PenLook
    {
        /// <summary>The most looks one drag or preview tells apart; a line that would be a 65th is drawn solid, as before.</summary>
        internal const int Limit = 64;

        private const double Same = 1E-9;

        /// <summary>Makes a look.</summary>
        /// <param name="lineWeight">The line weight in millimetres, nought for the thinnest line.</param>
        /// <param name="dashes">The dash pattern in drawing units, or null for a continuous line.</param>
        public PenLook(double lineWeight, double[] dashes)
        {
            LineWeight = lineWeight;
            Dashes = dashes != null && dashes.Length > 0 ? dashes : null;
        }

        /// <summary>Gets the line weight in millimetres, nought for the thinnest line.</summary>
        public double LineWeight { get; }

        /// <summary>Gets the dash pattern in drawing units, or null for a continuous line.</summary>
        public double[] Dashes { get; }

        /// <summary>
        /// Gets the style of an item whose pen is more than a solid pixel: a line, a polyline or an arc, or a ray of a preview
        /// (a ray a command drags stays solid), with a linetype or a line weight; null for any other item, and for one drawn
        /// with neither. A text, a fill and a viewport frame are drawn as they were.
        /// </summary>
        /// <param name="item">The display item.</param>
        public static DisplayStyle StyleOf(DisplayItem2 item)
        {
            DisplayStyle style = item.Style;

            if (
                style == null
                || !(item is DisplayPolyline2 || item is DisplaySegments2 || item is DisplayArc2 || item is DisplayRay2)
            )
            {
                return null;
            }

            return style.LineWeight > 0.0 || (style.Dashes != null && style.Dashes.Length > 0) ? style : null;
        }

        /// <summary>
        /// Gets how wide the pen draws, in WPF units: the line weight as the canvas draws it (<see cref="SkiaCanvasRenderer.LineWidth"/>,
        /// which is a pixel with line weights off and never under the minimum line width), and one unit at the least.
        /// </summary>
        /// <param name="options">The options the canvas draws with.</param>
        /// <param name="scale">The device pixels to one WPF unit.</param>
        public double Width(CanvasOptions options, double scale) =>
            Math.Max(1.0, SkiaCanvasRenderer.LineWidth(options, LineWeight) / scale);

        /// <summary>
        /// Gets the dashes of a pen of a width, in multiples of that width as WPF takes them, from the pattern laid out at a zoom
        /// as the canvas's renderer lays it out (<see cref="SkiaCanvasRenderer.DashIntervals"/>); null for a continuous line.
        /// </summary>
        /// <param name="pixelsPerUnit">The device pixels to one drawing unit.</param>
        /// <param name="scale">The device pixels to one WPF unit.</param>
        /// <param name="width">The width of the pen, in WPF units.</param>
        public DashStyle DashStyleFor(double pixelsPerUnit, double scale, double width)
        {
            if (Dashes == null || !(scale > 0.0) || !(width > 0.0))
            {
                return null;
            }

            float[] pixels = SkiaCanvasRenderer.DashIntervals(Dashes, pixelsPerUnit, out _);

            if (pixels == null)
            {
                return null;
            }

            var intervals = new double[pixels.Length];

            for (int i = 0; i < pixels.Length; i++)
            {
                intervals[i] = pixels[i] / scale / width;
            }

            return new DashStyle(intervals, 0.0);
        }

        // Whether a style has this look's width and dashes, which compares them without making a look of the style.
        private bool Matches(DisplayStyle style)
        {
            if (Math.Abs(LineWeight - style.LineWeight) > Same)
            {
                return false;
            }

            double[] other = style.Dashes != null && style.Dashes.Length > 0 ? style.Dashes : null;

            if (ReferenceEquals(Dashes, other))
            {
                return true;
            }

            if (Dashes == null || other == null || Dashes.Length != other.Length)
            {
                return false;
            }

            for (int i = 0; i < Dashes.Length; i++)
            {
                if (Math.Abs(Dashes[i] - other[i]) > Same * (1.0 + Math.Abs(Dashes[i])))
                {
                    return false;
                }
            }

            return true;
        }

        // A number the styles of the same look share: the line weight to a thousandth of a millimetre and the first length of the dashes to a thousandth.
        private static int HashOf(DisplayStyle style)
        {
            double[] dashes = style.Dashes;
            int dashed = dashes != null && dashes.Length > 0 ? dashes.Length * 31 + (int)(dashes[0] * 1000.0) : 0;
            return dashed * 7919 + (int)(style.LineWeight * 1000.0);
        }

        /// <summary>
        /// The looks of the styles of one drag or one preview, numbered from 1 in the order they first come (0 is the solid pixel).
        /// Each line of a dashed drawing has a style of its own, so a style is looked up by the one before it first, then by a
        /// number its width and dashes give, compared without making a look.
        /// </summary>
        internal sealed class Table
        {
            private readonly List<PenLook> _looks = new List<PenLook>();
            private readonly List<int> _next = new List<int>();
            private readonly Dictionary<int, int> _first = new Dictionary<int, int>();
            private DisplayStyle _last;
            private int _lastId;

            /// <summary>Gets the looks, the first of them numbered 1.</summary>
            public IReadOnlyList<PenLook> Looks => _looks;

            /// <summary>Gets the number of a style's look: 0 for none (no style, or more looks than <see cref="Limit"/>).</summary>
            /// <param name="style">The style, or null.</param>
            public int IdOf(DisplayStyle style)
            {
                if (style == null)
                {
                    return 0;
                }

                if (ReferenceEquals(style, _last))
                {
                    return _lastId;
                }

                int hash = HashOf(style);
                int id = 0;

                if (_first.TryGetValue(hash, out int at))
                {
                    for (int look = at; look != 0; look = _next[look - 1])
                    {
                        if (_looks[look - 1].Matches(style))
                        {
                            id = look;
                            break;
                        }
                    }
                }

                if (id == 0 && _looks.Count < Limit)
                {
                    _looks.Add(new PenLook(style.LineWeight, style.Dashes));
                    id = _looks.Count;
                    _next.Add(_first.TryGetValue(hash, out int head) ? head : 0);
                    _first[hash] = id;
                }

                _last = style;
                _lastId = id;
                return id;
            }
        }
    }
}
