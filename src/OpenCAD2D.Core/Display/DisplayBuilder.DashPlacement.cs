using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Where the dashes of a line, an arc, a circle, an ellipse, a spline or a polyline start, as AutoCAD 2021 lays them out
    /// (<see cref="DashPlacement"/>): the items an entity makes are kept apart from the list, given the phase of the pattern at
    /// their start and the stretches at their ends that are drawn on, and then added.
    /// </summary>
    internal sealed partial class DisplayBuilder
    {
        /// <summary>The most styles of dashes laid out that a build keeps to share: a drawing of lines of a hundred lengths makes a hundred.</summary>
        private const int MostPlacedStyles = 8192;

        // The tolerance lengths of patterns are compared by, taken once: asking for the default costs some 70 ns.
        private static readonly Tolerance s_dashTolerance = Tolerance.Default;

        // The items of the entity being laid out, kept off the list until they have their styles, and the items to add.
        private readonly List<DisplayItem2> _placing = new List<DisplayItem2>();
        private readonly List<DisplayItem2> _placed = new List<DisplayItem2>();

        private Dictionary<PlacedStyleKey, DisplayStyle> _placedStyles;
        private Dictionary<ScaledDashesKey, double[]> _scaledDashes;
        private Dictionary<DisplayStyle, DisplayStyle> _continuousStyles;

        /// <summary>
        /// Whether the dashes of an entity are laid out by <see cref="PlaceDashes"/>: a line, an arc, a circle, an ellipse, a
        /// spline or a polyline, that is not a piece cut from a longer one (a piece goes on with the pattern of the whole).
        /// </summary>
        private static bool DashesPlaced(DxfEntity entity) =>
            (
                entity is DxfLine
                || entity is DxfArc
                || entity is DxfCircle
                || entity is DxfEllipse
                || entity is DxfSpline
                || entity is DxfPolyline
                || entity is DxfPolyline2d
            ) && !IsCutPiece(entity);

        private static bool IsCutPiece(DxfEntity entity) =>
            System.Threading.Volatile.Read(ref s_anyCut) != 0 && s_cutParents.TryGetValue(entity, out _);

        /// <summary>
        /// Gives the items an entity made (kept in <see cref="_placing"/>) their dashes, and adds them to the list. A polyline with
        /// PLINEGEN off has each of its segments laid out alone (an arc segment too), one with it on all of it as one; a closed
        /// one starts its pattern at its second vertex. A closed spline is laid out as an open one, as AutoCAD lays it out.
        /// </summary>
        /// <param name="entity">The entity the items are of.</param>
        /// <param name="list">The list to add them to.</param>
        /// <param name="style">The style of the entity, with its dashes.</param>
        private void PlaceDashes(DxfEntity entity, DisplayList2 list, DisplayStyle style)
        {
            List<DisplayItem2> items = _placing;
            List<DisplayItem2> placed = _placed;

            try
            {
                int count = items.Count;

                if (count == 0)
                {
                    return;
                }

                // A line or an arc, which nearly every dashed entity is, is neither closed nor a polyline: the other kinds are not asked.
                bool polyline = false;
                bool separate = false;
                bool closed = false;

                if (!(entity is DxfLine) && !(entity is DxfArc))
                {
                    polyline = entity is DxfPolyline || entity is DxfPolyline2d;
                    separate =
                        polyline
                        && !(
                            entity is DxfPolyline lightweight
                                ? lightweight.Plinegen
                                : ((DxfPolyline2d)entity).LinetypeGenerationOn
                        );
                    closed =
                        !separate
                        && (
                            entity is DxfCircle || (!(entity is DxfSpline) && entity is DxfCurve curve && curve.Closed)
                        );
                }

                Tolerance tolerance = s_dashTolerance;

                // The item that most entities make alone, which needs no breaking up into segments.
                if (
                    count == 1
                    && (
                        items[0] is DisplayArc2
                        || (items[0] is DisplayPolyline2 only && (!separate || only.IsSampled || only.Count <= 2))
                    )
                )
                {
                    DisplayItem2 item = items[0];
                    double length = LengthOf(item);
                    DashLayout layout = closed
                        ? DashPlacement.Closed(style.Dashes, length, tolerance)
                        : DashPlacement.Open(style.Dashes, length, tolerance);

                    if (layout.Continuous)
                    {
                        item.Restyle(ContinuousStyleOf(style));
                    }
                    else
                    {
                        double[] dashes =
                            layout.Scale == 1.0 ? style.Dashes : ScaledDashesOf(style.Dashes, layout.Scale);
                        double phase = layout.Phase;

                        // A closed polyline's pattern starts at its second vertex: where its first segment ends.
                        if (closed && polyline)
                        {
                            phase = Mod(-FirstSegmentOf(item, _firstEdgeEnd), length);
                        }

                        item.Restyle(
                            PlacedStyleOf(style, dashes, Mod(phase, PeriodOf(dashes)), layout.Extend, layout.ExtendEnd)
                        );
                    }

                    list.Add(item);
                    return;
                }

                foreach (DisplayItem2 item in items)
                {
                    if (!(item is DisplayPolyline2) && !(item is DisplayArc2))
                    {
                        // Items that are not lines or arcs (the fill of a solid) have no pattern to lay out.
                        foreach (DisplayItem2 each in items)
                        {
                            list.Add(each);
                        }

                        return;
                    }
                }

                placed.Clear();

                if (separate)
                {
                    foreach (DisplayItem2 item in items)
                    {
                        PlaceSegments(item, style, tolerance, placed);
                    }
                }
                else
                {
                    PlaceWhole(items, style, closed, polyline, tolerance, placed);
                }

                foreach (DisplayItem2 item in placed)
                {
                    list.Add(item);
                }
            }
            finally
            {
                items.Clear();
                placed.Clear();
                _firstEdgeEnd = -1;
            }
        }

        /// <summary>
        /// Adds a LINE with its pattern laid out along it, without keeping its item apart from the list: the line that nearly every
        /// dashed entity is.
        /// </summary>
        private void AddPlacedLine(
            GeoLine3 line,
            Affine2 m,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layer
        )
        {
            double x0 = m.X(line.StartPoint.X, line.StartPoint.Y);
            double y0 = m.Y(line.StartPoint.X, line.StartPoint.Y);
            double x1 = m.X(line.EndPoint.X, line.EndPoint.Y);
            double y1 = m.Y(line.EndPoint.X, line.EndPoint.Y);
            var item = new DisplayPolyline2(x0, y0, x1, y1, style, handle, layer);
            double length = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            DashLayout layout = DashPlacement.Open(style.Dashes, length, s_dashTolerance);

            if (layout.Continuous)
            {
                item.Restyle(ContinuousStyleOf(style));
            }
            else if (layout.Phase != 0.0 || layout.Extend != 0.0 || layout.ExtendEnd != 0.0)
            {
                item.Restyle(PlacedStyleOf(style, style.Dashes, layout.Phase, layout.Extend, layout.ExtendEnd));
            }

            list.Add(item);
        }

        /// <summary>Lays the pattern out along all the items as one stretch.</summary>
        private void PlaceWhole(
            List<DisplayItem2> items,
            DisplayStyle style,
            bool closed,
            bool polyline,
            Tolerance tolerance,
            List<DisplayItem2> placed
        )
        {
            double total = 0.0;

            foreach (DisplayItem2 item in items)
            {
                double length = LengthOf(item);

                if (!(length >= 0.0) || double.IsInfinity(length))
                {
                    placed.AddRange(items);
                    return;
                }

                total += length;
            }

            DashLayout layout = closed
                ? DashPlacement.Closed(style.Dashes, total, tolerance)
                : DashPlacement.Open(style.Dashes, total, tolerance);
            double[] dashes = layout.Scale == 1.0 ? style.Dashes : ScaledDashesOf(style.Dashes, layout.Scale);
            double period = PeriodOf(dashes);

            // A closed polyline's pattern starts at its second vertex: where its first segment ends.
            double origin = closed && polyline ? FirstSegmentOf(items[0], _firstEdgeEnd) : 0.0;
            double along = 0.0;

            for (int i = 0; i < items.Count; i++)
            {
                DisplayItem2 item = items[i];
                DisplayStyle styled;

                if (layout.Continuous)
                {
                    styled = ContinuousStyleOf(style);
                }
                else
                {
                    double phase = closed ? Mod(along - origin, total) : layout.Phase + along;
                    double length = LengthOf(item);

                    // The stretch drawn on at each end goes on into the next item where an item is shorter than it.
                    styled = PlacedStyleOf(
                        style,
                        dashes,
                        Mod(phase, period),
                        Math.Max(0.0, Math.Min(length, layout.Extend - along)),
                        Math.Max(0.0, Math.Min(length, layout.ExtendEnd - (total - along - length)))
                    );
                }

                item.Restyle(styled);
                placed.Add(item);
                along += LengthOf(item);
            }
        }

        /// <summary>Lays the pattern out along each segment of a polyline alone: the item as one segment, or a chain of straight ones as each of them.</summary>
        private void PlaceSegments(
            DisplayItem2 item,
            DisplayStyle style,
            Tolerance tolerance,
            List<DisplayItem2> placed
        )
        {
            if (item is DisplayPolyline2 chain && !chain.IsSampled && chain.Count > 2)
            {
                int count = chain.Count;
                int segments = chain.Closed ? count : count - 1;

                for (int s = 0; s < segments; s++)
                {
                    int next = (s + 1) % count;
                    double x0 = chain.VertexX(s);
                    double y0 = chain.VertexY(s);
                    double x1 = chain.VertexX(next);
                    double y1 = chain.VertexY(next);
                    double length = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));

                    // A segment of no length draws nothing: with round caps a plot would make a dot of it.
                    if (!(length > tolerance.EqualPoint))
                    {
                        continue;
                    }

                    DisplayStyle styled = SegmentStyleOf(style, length, tolerance);
                    placed.Add(new DisplayPolyline2(x0, y0, x1, y1, styled, chain.Handle, chain.Layer));
                }

                return;
            }

            item.Restyle(SegmentStyleOf(style, LengthOf(item), tolerance));
            placed.Add(item);
        }

        private DisplayStyle SegmentStyleOf(DisplayStyle style, double length, Tolerance tolerance)
        {
            if (!(length >= 0.0) || double.IsInfinity(length))
            {
                return style;
            }

            DashLayout layout = DashPlacement.Open(style.Dashes, length, tolerance);
            return layout.Continuous
                ? ContinuousStyleOf(style)
                : PlacedStyleOf(style, style.Dashes, layout.Phase, layout.Extend, layout.ExtendEnd);
        }

        /// <summary>The length of an item along its way, in drawing units: a chain through its vertices (back to the first where closed), an arc along its curve.</summary>
        private static double LengthOf(DisplayItem2 item)
        {
            if (item is DisplayArc2 arc)
            {
                return Math.Abs(arc.Sweep) * arc.Radius;
            }

            var chain = (DisplayPolyline2)item;
            int count = chain.Count;
            double sum = 0.0;

            for (int i = 0; i + 1 < count; i++)
            {
                double dx = chain.VertexX(i + 1) - chain.VertexX(i);
                double dy = chain.VertexY(i + 1) - chain.VertexY(i);
                sum += Math.Sqrt(dx * dx + dy * dy);
            }

            if (chain.Closed && count > 2)
            {
                double dx = chain.VertexX(0) - chain.VertexX(count - 1);
                double dy = chain.VertexY(0) - chain.VertexY(count - 1);
                sum += Math.Sqrt(dx * dx + dy * dy);
            }

            return sum;
        }

        /// <summary>
        /// The length of the first segment of the item a polyline starts with: an arc's length, a chain's first side; for a chain of
        /// samples, the length of the samples that make its first edge (<paramref name="firstEdgeEnd"/> is where the first edge ends
        /// among them, as <see cref="AddArcChain"/> noted it; the first side where it is not known).
        /// </summary>
        private static double FirstSegmentOf(DisplayItem2 item, int firstEdgeEnd)
        {
            if (item is DisplayArc2)
            {
                return LengthOf(item);
            }

            var chain = (DisplayPolyline2)item;

            if (chain.Count < 2)
            {
                return 0.0;
            }

            int end = chain.IsSampled && firstEdgeEnd >= 1 && firstEdgeEnd < chain.Count ? firstEdgeEnd : 1;
            double sum = 0.0;

            for (int i = 0; i < end; i++)
            {
                double dx = chain.VertexX(i + 1) - chain.VertexX(i);
                double dy = chain.VertexY(i + 1) - chain.VertexY(i);
                sum += Math.Sqrt(dx * dx + dy * dy);
            }

            return sum;
        }

        // Where, among the points of the first chain AddArcChain makes of a polyline, the first edge ends (its second vertex).
        private int _firstEdgeEnd = -1;

        private static double PeriodOf(double[] dashes)
        {
            double sum = 0.0;

            foreach (double dash in dashes)
            {
                sum += dash;
            }

            return sum;
        }

        private static double Mod(double value, double modulus) =>
            modulus > 0.0 ? value - Math.Floor(value / modulus) * modulus : 0.0;

        /// <summary>The style of an entity's items with its pattern starting part way along and its ends drawn on; the entity's own where it starts the pattern and draws nothing on.</summary>
        private DisplayStyle PlacedStyleOf(
            DisplayStyle style,
            double[] dashes,
            double phase,
            double extendStart,
            double extendEnd
        )
        {
            double period = PeriodOf(dashes);

            if (period > 0.0)
            {
                phase = Mod(DashPlacement.Quantised(phase, period), period);
            }

            if (ReferenceEquals(dashes, style.Dashes) && phase == 0.0 && extendStart == 0.0 && extendEnd == 0.0)
            {
                return style;
            }

            var key = new PlacedStyleKey(style, dashes, phase, extendStart, extendEnd);

            // The entities that follow one another are mostly alike: the style made last is the answer again.
            if (_lastPlacedStyle != null && _lastPlacedKey.Equals(key))
            {
                _lastPlacedStyle.Reused = true;
                return _lastPlacedStyle;
            }

            _placedStyles = _placedStyles ?? new Dictionary<PlacedStyleKey, DisplayStyle>();

            if (_placedStyles.TryGetValue(key, out DisplayStyle found))
            {
                found.Reused = true;
            }
            else
            {
                found = new DisplayStyle(style.Rgb, style.LineWeight, dashes, phase, extendStart, extendEnd)
                {
                    ColorIndex = style.ColorIndex,
                    Alpha = style.Alpha,
                    ViewportDashes = style.Dashes,
                };

                if (_placedStyles.Count < MostPlacedStyles)
                {
                    _placedStyles[key] = found;
                }
            }

            _lastPlacedKey = key;
            _lastPlacedStyle = found;
            return found;
        }

        private PlacedStyleKey _lastPlacedKey;
        private DisplayStyle _lastPlacedStyle;

        /// <summary>The style of a line too short for its pattern: no dashes, drawn whole; inside a viewport it keeps its pattern.</summary>
        private DisplayStyle ContinuousStyleOf(DisplayStyle style)
        {
            _continuousStyles = _continuousStyles
                ?? new Dictionary<DisplayStyle, DisplayStyle>(StyleReferenceComparer.Instance);

            if (_continuousStyles.TryGetValue(style, out DisplayStyle found))
            {
                found.Reused = true;
            }
            else
            {
                found = new DisplayStyle(style.Rgb, style.LineWeight, null)
                {
                    ColorIndex = style.ColorIndex,
                    Alpha = style.Alpha,
                    ViewportDashes = style.Dashes,
                };

                if (_continuousStyles.Count < MostPlacedStyles)
                {
                    _continuousStyles[style] = found;
                }
            }

            return found;
        }

        private sealed class StyleReferenceComparer : IEqualityComparer<DisplayStyle>
        {
            internal static readonly StyleReferenceComparer Instance = new StyleReferenceComparer();

            public bool Equals(DisplayStyle x, DisplayStyle y) => ReferenceEquals(x, y);

            public int GetHashCode(DisplayStyle obj) => RuntimeHelpers.GetHashCode(obj);
        }

        /// <summary>The dashes of a pattern multiplied by a scale, the array shared by every entity that scales the same pattern the same; the texts of its linetype follow it.</summary>
        private double[] ScaledDashesOf(double[] dashes, double scale)
        {
            var key = new ScaledDashesKey(dashes, scale);
            _scaledDashes = _scaledDashes ?? new Dictionary<ScaledDashesKey, double[]>();

            if (_scaledDashes.TryGetValue(key, out double[] found))
            {
                return found;
            }

            found = new double[dashes.Length];

            for (int i = 0; i < dashes.Length; i++)
            {
                found[i] = dashes[i] * scale;
            }

            if (s_linetypeText.TryGetValue(dashes, out LinetypePlan plan))
            {
                var scaled = new LinetypePlan { Length = plan.Length * scale };

                foreach (LinetypeMark mark in plan.Marks)
                {
                    scaled.Marks.Add(
                        new LinetypeMark
                        {
                            At = mark.At * scale,
                            Text = mark.Text,
                            Style = mark.Style,
                            Height = mark.Height * scale,
                            Rotation = mark.Rotation,
                            Absolute = mark.Absolute,
                            Upright = mark.Upright,
                            X = mark.X * scale,
                            Y = mark.Y * scale,
                        }
                    );
                }

                s_linetypeText.Remove(found);
                s_linetypeText.Add(found, scaled);
            }

            if (_scaledDashes.Count < MostPlacedStyles)
            {
                _scaledDashes[key] = found;
            }

            return found;
        }

        /// <summary>What decides a style of laid-out dashes: the style of the entity, the dashes, and the bits of the phase and of the two stretches.</summary>
        private readonly struct PlacedStyleKey : IEquatable<PlacedStyleKey>
        {
            private readonly DisplayStyle _style;
            private readonly double[] _dashes;
            private readonly long _phase;
            private readonly long _start;
            private readonly long _end;

            public PlacedStyleKey(
                DisplayStyle style,
                double[] dashes,
                double phase,
                double extendStart,
                double extendEnd
            )
            {
                _style = style;
                _dashes = dashes;
                _phase = BitConverter.DoubleToInt64Bits(phase);
                _start = BitConverter.DoubleToInt64Bits(extendStart);
                _end = BitConverter.DoubleToInt64Bits(extendEnd);
            }

            public bool Equals(PlacedStyleKey other) =>
                ReferenceEquals(_style, other._style)
                && ReferenceEquals(_dashes, other._dashes)
                && _phase == other._phase
                && _start == other._start
                && _end == other._end;

            public override bool Equals(object obj) => obj is PlacedStyleKey other && Equals(other);

            public override int GetHashCode() =>
                (
                    (((RuntimeHelpers.GetHashCode(_style) * 397) ^ RuntimeHelpers.GetHashCode(_dashes)) * 397)
                    ^ _phase.GetHashCode()
                ) * 397
                ^ (_start.GetHashCode() * 31)
                ^ _end.GetHashCode();
        }

        /// <summary>A pattern and the bits of the scale it is multiplied by.</summary>
        private readonly struct ScaledDashesKey : IEquatable<ScaledDashesKey>
        {
            private readonly double[] _dashes;
            private readonly long _scale;

            public ScaledDashesKey(double[] dashes, double scale)
            {
                _dashes = dashes;
                _scale = BitConverter.DoubleToInt64Bits(scale);
            }

            public bool Equals(ScaledDashesKey other) =>
                ReferenceEquals(_dashes, other._dashes) && _scale == other._scale;

            public override bool Equals(object obj) => obj is ScaledDashesKey other && Equals(other);

            public override int GetHashCode() => (RuntimeHelpers.GetHashCode(_dashes) * 397) ^ _scale.GetHashCode();
        }
    }
}
