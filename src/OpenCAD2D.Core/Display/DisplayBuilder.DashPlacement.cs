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
        private Dictionary<ContinuousStyleKey, DisplayStyle> _continuousStyles;

        /// <summary>
        /// Whether the dashes of an entity are laid out by <see cref="PlaceDashes"/>: a line, an arc, a circle, an ellipse, a
        /// spline, a helix or a polyline, that is not a piece cut from a longer one (a piece goes on with the pattern of the whole).
        /// </summary>
        private static bool DashesPlaced(DxfEntity entity) =>
            (
                entity is DxfLine
                || entity is DxfArc
                || entity is DxfCircle
                || entity is DxfEllipse
                || entity is DxfSpline
                || entity is DxfHelix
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
                            entity is DxfCircle
                            || (
                                !(entity is DxfSpline || entity is DxfHelix) && entity is DxfCurve curve && curve.Closed
                            )
                        );
                }

                Tolerance tolerance = s_dashTolerance;

                // A polyline shorter than a pattern of nothing but dots has one at each vertex, as its segments laid out alone have.
                if (polyline && !separate && ShorterThanItsDots(style.Dashes, items, tolerance))
                {
                    separate = true;
                    closed = false;
                }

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
                    double length = DashPlacement.LengthOf(item);

                    // A closed polyline's pattern starts at its second vertex: where its first segment ends.
                    double origin = closed && polyline ? DashPlacement.FirstSegmentOf(item, _firstEdgeEnd) : 0.0;
                    DashSpan span = closed
                        ? (
                            !polyline ? DashSpan.Curve
                            : item is DisplayPolyline2 { IsSampled: true } && _firstEdgeEnd >= 1
                                ? new DashSpan(true, length, 0.0, origin)
                            : DashSpan.Polygon
                        )
                        : DashSpan.Open;
                    item.Restyle(StyleOfItem(style, closed, span, length, 0.0, length, origin, tolerance));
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

        private static bool ShorterThanItsDots(double[] dashes, List<DisplayItem2> items, Tolerance tolerance)
        {
            for (int i = 0; i < dashes.Length; i += 2)
            {
                if (dashes[i] > 0.0)
                {
                    return false;
                }
            }

            double total = 0.0;

            foreach (DisplayItem2 item in items)
            {
                if (!(item is DisplayPolyline2 || item is DisplayArc2))
                {
                    return false;
                }

                total += DashPlacement.LengthOf(item);
            }

            return total < DashPlacement.PeriodOf(dashes) - tolerance.EqualPoint;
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
            item.Restyle(OpenStyleOf(style, length, s_dashTolerance));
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
                double length = DashPlacement.LengthOf(item);

                if (!(length >= 0.0) || double.IsInfinity(length))
                {
                    placed.AddRange(items);
                    return;
                }

                total += length;
            }

            // A closed polyline's pattern starts at its second vertex: where its first segment ends.
            double origin = closed && polyline ? DashPlacement.FirstSegmentOf(items[0], _firstEdgeEnd) : 0.0;
            double along = 0.0;

            for (int i = 0; i < items.Count; i++)
            {
                DisplayItem2 item = items[i];
                double length = DashPlacement.LengthOf(item);
                item.Restyle(
                    StyleOfItem(
                        style,
                        closed,
                        new DashSpan(closed, total, along, origin),
                        total,
                        along,
                        length,
                        origin,
                        tolerance
                    )
                );
                placed.Add(item);
                along += length;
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

            item.Restyle(SegmentStyleOf(style, DashPlacement.LengthOf(item), tolerance));
            placed.Add(item);
        }

        private DisplayStyle SegmentStyleOf(DisplayStyle style, double length, Tolerance tolerance)
        {
            if (!(length >= 0.0) || double.IsInfinity(length))
            {
                return style;
            }

            return OpenStyleOf(style, length, tolerance);
        }

        /// <summary>
        /// The style of an item that is a stretch of its own, open: a line, an arc, a segment. The layout of the stretch is the layout
        /// of the item (the case of <see cref="StyleOfItem"/> with nothing before it and nothing after it, which most items are).
        /// </summary>
        private DisplayStyle OpenStyleOf(DisplayStyle style, double length, Tolerance tolerance)
        {
            DashLayout layout = DashPlacement.Open(style.Dashes, length, tolerance);
            return layout.Continuous
                ? ContinuousStyleOf(style, DashSpan.Open)
                : PlacedStyleOf(style, style.Dashes, layout.Phase, layout.Extend, layout.ExtendEnd, DashSpan.Open);
        }

        /// <summary>
        /// The style of an item that has the part of a stretch its pattern is laid out along: the pattern as the stretch's layout
        /// puts it on the item (<see cref="DashPlacement.Item"/>), or no dashes where the stretch is shorter than one pattern.
        /// </summary>
        private DisplayStyle StyleOfItem(
            DisplayStyle style,
            bool closed,
            DashSpan span,
            double total,
            double along,
            double length,
            double origin,
            Tolerance tolerance
        )
        {
            DashItemLayout layout = DashPlacement.Item(
                style.Dashes,
                closed,
                total,
                along,
                origin,
                length,
                1.0,
                tolerance
            );

            if (layout.Continuous)
            {
                return ContinuousStyleOf(style, span);
            }

            double[] dashes = layout.Scale == 1.0 ? style.Dashes : ScaledDashesOf(style.Dashes, layout.Scale);

            // The stretch drawn on at each end goes on into the next item where an item is shorter than it.
            return PlacedStyleOf(
                style,
                dashes,
                DashPlacement.Mod(layout.Phase, DashPlacement.PeriodOf(dashes)),
                layout.ExtendStart,
                layout.ExtendEnd,
                span
            );
        }

        // Where, among the points of the first chain AddArcChain makes of a polyline, the first edge ends (its second vertex).
        private int _firstEdgeEnd = -1;

        /// <summary>The style of an entity's items with its pattern starting part way along and its ends drawn on, and the stretch the pattern was laid out along, which a viewport lays it out along again.</summary>
        private DisplayStyle PlacedStyleOf(
            DisplayStyle style,
            double[] dashes,
            double phase,
            double extendStart,
            double extendEnd,
            DashSpan span
        )
        {
            double period = DashPlacement.PeriodOf(dashes);

            if (period > 0.0)
            {
                phase = DashPlacement.Mod(DashPlacement.Quantised(phase, period), period);
            }

            // The span of an item that is part of a stretch is its own, and so is its style: it is not kept, where it would fill the
            // table of the styles that the lines which come after it share (8 192 pieces of polylines, and every line has a style of its own).
            if (!span.IsShared)
            {
                return new DisplayStyle(style.Rgb, style.LineWeight, dashes, phase, extendStart, extendEnd)
                {
                    ColorIndex = style.ColorIndex,
                    PlotStyle = style.PlotStyle,
                    Alpha = style.Alpha,
                    ViewportDashes = style.Dashes,
                    Span = span,
                };
            }

            var key = new PlacedStyleKey(style, dashes, phase, extendStart, extendEnd, span);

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
                    PlotStyle = style.PlotStyle,
                    Alpha = style.Alpha,
                    ViewportDashes = style.Dashes,
                    Span = span,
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

        /// <summary>The style of a line too short for its pattern: no dashes, drawn whole; inside a viewport it keeps its pattern and its stretch.</summary>
        private DisplayStyle ContinuousStyleOf(DisplayStyle style, DashSpan span)
        {
            // The span of an item that is part of a stretch is its own: its style is too, and is not kept to share.
            bool shared = span.IsShared;
            _continuousStyles = _continuousStyles ?? new Dictionary<ContinuousStyleKey, DisplayStyle>();
            var key = new ContinuousStyleKey(style, span);

            if (shared && _continuousStyles.TryGetValue(key, out DisplayStyle found))
            {
                found.Reused = true;
            }
            else
            {
                found = new DisplayStyle(style.Rgb, style.LineWeight, null)
                {
                    ColorIndex = style.ColorIndex,
                    PlotStyle = style.PlotStyle,
                    Alpha = style.Alpha,
                    ViewportDashes = style.Dashes,
                    Span = span,
                };

                if (shared && _continuousStyles.Count < MostPlacedStyles)
                {
                    _continuousStyles[key] = found;
                }
            }

            return found;
        }

        /// <summary>The style of an entity and the span of the item: what decides a style of dashes left off.</summary>
        private readonly struct ContinuousStyleKey : IEquatable<ContinuousStyleKey>
        {
            private readonly DisplayStyle _style;
            private readonly DashSpan _span;

            public ContinuousStyleKey(DisplayStyle style, DashSpan span)
            {
                _style = style;
                _span = span;
            }

            public bool Equals(ContinuousStyleKey other) =>
                ReferenceEquals(_style, other._style) && ReferenceEquals(_span, other._span);

            public override bool Equals(object obj) => obj is ContinuousStyleKey other && Equals(other);

            public override int GetHashCode() =>
                (RuntimeHelpers.GetHashCode(_style) * 397) ^ RuntimeHelpers.GetHashCode(_span);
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
            private readonly DashSpan _span;

            public PlacedStyleKey(
                DisplayStyle style,
                double[] dashes,
                double phase,
                double extendStart,
                double extendEnd,
                DashSpan span
            )
            {
                _style = style;
                _dashes = dashes;
                _phase = BitConverter.DoubleToInt64Bits(phase);
                _start = BitConverter.DoubleToInt64Bits(extendStart);
                _end = BitConverter.DoubleToInt64Bits(extendEnd);
                _span = span;
            }

            public bool Equals(PlacedStyleKey other) =>
                ReferenceEquals(_style, other._style)
                && ReferenceEquals(_dashes, other._dashes)
                && _phase == other._phase
                && _start == other._start
                && _end == other._end
                && ReferenceEquals(_span, other._span);

            public override bool Equals(object obj) => obj is PlacedStyleKey other && Equals(other);

            public override int GetHashCode() =>
                (
                    (((RuntimeHelpers.GetHashCode(_style) * 397) ^ RuntimeHelpers.GetHashCode(_dashes)) * 397)
                    ^ _phase.GetHashCode()
                ) * 397
                ^ (_start.GetHashCode() * 31)
                ^ _end.GetHashCode()
                ^ RuntimeHelpers.GetHashCode(_span);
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
