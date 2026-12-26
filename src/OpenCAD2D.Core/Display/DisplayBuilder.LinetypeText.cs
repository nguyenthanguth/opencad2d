using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The text of a complex linetype (GAS_LINE's GAS, HOT_WATER_SUPPLY's HW): a line, a polyline, an arc or a circle drawn in
    /// one has the words set along it, as texts of the display list, so that the canvas and every plot and export draw them as
    /// they draw any text. The shapes of a complex linetype (those of TRACKS or BATTING, taken from an SHX file) are not drawn.
    /// </summary>
    internal sealed partial class DisplayBuilder
    {
        /// <summary>The most texts one item of the list gets: a pattern a thousandth of its line's length would set words no one could read.</summary>
        private const int MostLinetypeTexts = 4000;

        /// <summary>A text of a linetype's pattern, in the units of the display at the scale the pattern was made for.</summary>
        private sealed class LinetypeMark
        {
            /// <summary>The place along the pattern the text is set at: the end of the dash or gap that carries it.</summary>
            public double At;

            public string Text;
            public string Style;

            /// <summary>The height of the letters.</summary>
            public double Height;

            /// <summary>The turn of the text, in radians: from the line, or from the X axis where <see cref="Absolute"/>.</summary>
            public double Rotation;

            public bool Absolute;

            /// <summary>Whether the text is kept upright (the U of a linetype file): turned half round about its middle where its direction points to the left.</summary>
            public bool Upright;

            /// <summary>The offset of the text's start along the line and to its left.</summary>
            public double X;

            public double Y;
        }

        private sealed class LinetypePlan
        {
            /// <summary>The length of the pattern, the lengths of its dashes and gaps together.</summary>
            public double Length;

            public readonly List<LinetypeMark> Marks = new List<LinetypeMark>();
        }

        // What the arrays of scaled dashes stand for: the texts of the linetype they were made from, found by the array itself, so
        // that an item's style leads to them. Static, as the array of one builder is the style of an item of another's list.
        private static readonly ConditionalWeakTable<double[], LinetypePlan> s_linetypeText =
            new ConditionalWeakTable<double[], LinetypePlan>();

        private static int s_anyLinetypeText;

        // Where the texts of the list being built have been set up to: an entity drawn inside a block is drawn by the same call
        // that draws the block's reference, which must not set its texts a second time.
        private DisplayList2 _linetypeTextList;
        private int _linetypeTextDone;

        /// <summary>
        /// Notes the texts of a linetype that has any, against the array of its dashes scaled by <paramref name="factor"/>.
        /// A linetype with no text is left as it is.
        /// </summary>
        private void NoteLinetypeText(string linetype, double factor, double[] scaled)
        {
            try
            {
                DxfLinetypeTableRecord record = _database.LinetypeTable[linetype];
                var plan = new LinetypePlan();
                double along = 0.0;

                // The dashes of the display start where the pattern's first dash does (a leading gap is moved to the end), so
                // the places of the texts count from there.
                double start = PatternStartOf(record) * factor;

                for (int i = 0; i < record.NumDashes; i++)
                {
                    along += Math.Abs(record.DashLengthAt(i)) * factor;
                    string text = record.TextAt(i);

                    if (string.IsNullOrEmpty(text) || !(along >= 0.0) || double.IsInfinity(along))
                    {
                        continue;
                    }

                    DxfTextStyleTableRecord style = record.ShapeStyleAt(i);
                    double scale = record.ShapeScaleAt(i);
                    double fixedHeight = style != null && style.TextSize > 0.0 ? style.TextSize : 1.0;
                    GeoVector2 offset = record.ShapeOffsetAt(i);
                    plan.Marks.Add(
                        new LinetypeMark
                        {
                            At = along - start,
                            Text = text,
                            Style = style?.Name ?? "Standard",
                            Height = (scale > 0.0 ? scale : 1.0) * fixedHeight * factor,
                            Rotation = record.ShapeRotationAt(i),
                            Absolute = record.ShapeIsUcsOrientedAt(i),
                            Upright = record.ShapeIsUprightAt(i),
                            X = offset.X * factor,
                            Y = offset.Y * factor,
                        }
                    );
                }

                if (plan.Marks.Count == 0 || !(along > 0.0))
                {
                    return;
                }

                plan.Length = along;

                foreach (LinetypeMark mark in plan.Marks)
                {
                    mark.At = ((mark.At % along) + along) % along;
                }

                s_linetypeText.Remove(scaled);
                s_linetypeText.Add(scaled, plan);
                System.Threading.Volatile.Write(ref s_anyLinetypeText, 1);
            }
            catch (Exception)
            {
                // A linetype whose texts cannot be read is drawn with dashes alone.
            }
        }

        /// <summary>
        /// How far along a linetype (in its own units) the pattern of the display starts: <see cref="DashesOf"/> begins at the first
        /// run that is drawn, moving a leading gap to the end, and joins a last run to the first of its kind. A pattern whose first
        /// run is a gap of 4 starts 4 on; one of a dash 6, a gap 6 and a dash 2 starts 8 on, where its last dash begins.
        /// </summary>
        private static double PatternStartOf(DxfLinetypeTableRecord record)
        {
            var runs = new List<double>();
            bool firstOn = true;
            bool lastOn = true;

            for (int i = 0; i < record.NumDashes; i++)
            {
                double raw = record.DashLengthAt(i);

                if (double.IsNaN(raw) || double.IsInfinity(raw))
                {
                    return 0.0;
                }

                bool on = raw >= 0.0;
                double length = Math.Abs(raw);

                if (runs.Count == 0)
                {
                    firstOn = on;
                    lastOn = on;
                    runs.Add(length);
                }
                else if (on == lastOn)
                {
                    runs[runs.Count - 1] += length;
                }
                else
                {
                    lastOn = on;
                    runs.Add(length);
                }
            }

            if (runs.Count < 2)
            {
                return 0.0;
            }

            if (runs.Count % 2 != 0 && firstOn)
            {
                double total = 0.0;

                foreach (double run in runs)
                {
                    total += run;
                }

                return total - runs[runs.Count - 1];
            }

            return firstOn ? 0.0 : runs[0];
        }

        /// <summary>
        /// Sets the words of the complex linetypes along the items of the list from <paramref name="from"/> on that are drawn in
        /// one: their texts follow them in the list, with the handle, the layer and the colour of the item.
        /// </summary>
        private void AddLinetypeText(DisplayList2 list, int from)
        {
            if (!ReferenceEquals(_linetypeTextList, list))
            {
                _linetypeTextList = list;
                _linetypeTextDone = 0;
            }

            int end = list.Items.Count;

            for (int i = Math.Max(from, _linetypeTextDone); i < end; i++)
            {
                DisplayItem2 item = list.Items[i];
                DisplayStyle style = item.Style;

                if (style?.Dashes == null || !s_linetypeText.TryGetValue(style.Dashes, out LinetypePlan plan))
                {
                    continue;
                }

                AddLinetypeTextOf(list, item, style, plan, style.DashPhase, style.ViewportDashes != null);
            }

            _linetypeTextDone = list.Items.Count;
        }

        /// <summary>
        /// Sets the words of a linetype along one item, from <paramref name="phase"/> along its pattern, and adds them to
        /// <paramref name="list"/> with the handle, the layer and the colour of the item.
        /// </summary>
        /// <param name="list">The list to add the texts to.</param>
        /// <param name="item">The line or arc.</param>
        /// <param name="style">The style of the item, which the colour of the texts is taken from.</param>
        /// <param name="plan">The texts of the pattern, at the scale the item is drawn at.</param>
        /// <param name="phase">How far along the pattern the item starts.</param>
        /// <param name="laidOut">Whether the texts are those of a pattern laid out for the list: a viewport that does not draw it so leaves them out.</param>
        private void AddLinetypeTextOf(
            DisplayList2 list,
            DisplayItem2 item,
            DisplayStyle style,
            LinetypePlan plan,
            double phase,
            bool laidOut
        )
        {
            var texts = new List<LinetypeSpot>();

            switch (item)
            {
                case DisplayPolyline2 chain:
                    SpotsAlongChain(chain, phase, plan, texts);
                    break;
                case DisplayArc2 arc:
                    SpotsAlongArc(arc, phase, plan, texts);
                    break;
            }

            if (texts.Count == 0)
            {
                return;
            }

            DisplayStyle textStyle = WithPlotStyle(
                PlainStyleOf(style.Rgb, style.LineWeight, style.ColorIndex, style.Alpha),
                style.PlotStyle
            );
            var frame = new Frame(Affine2.Identity);

            // A text is laid out once for each turn it has on this item (all along a straight line, each place of an arc) at the
            // origin, and moved to its places: the layout of the letters is the cost, and moving a text only adds to its numbers.
            var laid = new Dictionary<LinetypeLayoutKey, DisplayText2>();

            foreach (LinetypeSpot spot in texts)
            {
                LinetypeMark mark = spot.Mark;
                double rotation = mark.Absolute ? mark.Rotation : spot.Angle + mark.Rotation;
                double cos = Math.Cos(spot.Angle);
                double sin = Math.Sin(spot.Angle);
                bool flipped = mark.Upright && Math.Cos(rotation) < -1E-9;
                var key = new LinetypeLayoutKey(mark, rotation, flipped);

                if (!laid.TryGetValue(key, out DisplayText2 prototype))
                {
                    prototype = LayLinetypeText(mark, rotation, flipped, textStyle, item, frame);
                    laid[key] = prototype;
                }

                if (prototype == null)
                {
                    continue;
                }

                // A text kept upright is turned half round about its middle: the same place, read the other way.
                DisplayItem2 placed = prototype.Moved(
                    spot.X + mark.X * cos - mark.Y * sin,
                    spot.Y + mark.X * sin + mark.Y * cos
                );

                if (placed != null)
                {
                    // A text at the places of a laid-out pattern is told from the others, for a viewport that draws it from the start.
                    if (laidOut && placed is DisplayText2 linetypeText)
                    {
                        linetypeText.IsLinetypeText = true;
                    }

                    list.Add(placed);
                }
            }
        }

        /// <summary>
        /// The words of the complex linetypes of a list, set again for a viewport that makes the patterns <paramref name="factor"/>
        /// times as long: each dashed item has its pattern laid out along it at that length (<see cref="DashPlacement.Item"/>) and its
        /// texts set at the places of the new layout, the letters as many times as high. Null where the list has none.
        /// </summary>
        /// <param name="source">The display list of a space.</param>
        /// <param name="factor">What the patterns are multiplied by in the viewport.</param>
        private DisplayList2 LinetypeTextsAt(DisplayList2 source, double factor)
        {
            if (
                System.Threading.Volatile.Read(ref s_anyLinetypeText) == 0
                || !(factor > 0.0)
                || double.IsInfinity(factor)
            )
            {
                return null;
            }

            var texts = new DisplayList2 { WordsAfter = new List<int>() };
            var tolerance = s_dashTolerance;
            double[] lastDashes = null;
            bool lastHasText = false;

            IReadOnlyList<DisplayItem2> items = source.Items;

            for (int i = 0; i < items.Count; i++)
            {
                DisplayItem2 item = items[i];
                DisplayStyle style = item.Style;
                DashSpan span = style?.Span;

                if (span == null || style.ViewportDashes == null || !(item is DisplayPolyline2 || item is DisplayArc2))
                {
                    continue;
                }

                if (!ReferenceEquals(lastDashes, style.ViewportDashes))
                {
                    lastDashes = style.ViewportDashes;
                    lastHasText = s_linetypeText.TryGetValue(lastDashes, out _);
                }

                if (!lastHasText)
                {
                    continue;
                }

                double length = DashPlacement.LengthOf(item);
                DashItemLayout layout = DashPlacement.Item(
                    style.ViewportDashes,
                    span.Closed,
                    double.IsNaN(span.Total) ? length : span.Total,
                    span.Along,
                    double.IsNaN(span.Origin) ? DashPlacement.FirstSegmentOf(item, -1) : span.Origin,
                    length,
                    factor,
                    tolerance
                );

                if (layout.Continuous)
                {
                    continue;
                }

                double[] dashes = ScaledDashesOf(style.ViewportDashes, factor * layout.Scale);

                if (s_linetypeText.TryGetValue(dashes, out LinetypePlan plan))
                {
                    AddLinetypeTextOf(
                        texts,
                        item,
                        style,
                        plan,
                        DashPlacement.Settle(layout.Phase, DashPlacement.PeriodOf(dashes)),
                        false
                    );

                    while (texts.WordsAfter.Count < texts.Count)
                    {
                        texts.WordsAfter.Add(i);
                    }
                }
            }

            return texts.Count == 0 ? null : texts;
        }

        /// <summary>
        /// The words of the complex linetypes of a display list, set for a viewport that makes the patterns <paramref name="factor"/>
        /// times as long. Made by a builder of its own, as the list is read by whatever draws it.
        /// </summary>
        /// <param name="source">The display list of a space.</param>
        /// <param name="factor">What the patterns are multiplied by in the viewport.</param>
        /// <param name="document">The document the list is of, which the text styles are read from.</param>
        /// <param name="isPlot">Whether the list is drawn for a plot.</param>
        /// <param name="resolveAlpha">Whether the transparency of the items is resolved, as a plot with transparency does.</param>
        internal static DisplayList2 LinetypeTextsOf(
            DisplayList2 source,
            double factor,
            CadDocument document,
            bool isPlot,
            bool resolveAlpha
        ) =>
            document == null
                ? null
                : new DisplayBuilder(document.Database, document, resolveAlpha, isPlot).LinetypeTextsAt(source, factor);

        /// <summary>What decides the layout of a text of a pattern on one item: the text, its turn, and whether it is turned over.</summary>
        private readonly struct LinetypeLayoutKey : IEquatable<LinetypeLayoutKey>
        {
            private readonly LinetypeMark _mark;
            private readonly long _rotation;
            private readonly bool _flipped;

            public LinetypeLayoutKey(LinetypeMark mark, double rotation, bool flipped)
            {
                _mark = mark;
                _rotation = BitConverter.DoubleToInt64Bits(rotation);
                _flipped = flipped;
            }

            public bool Equals(LinetypeLayoutKey other) =>
                ReferenceEquals(_mark, other._mark) && _rotation == other._rotation && _flipped == other._flipped;

            public override bool Equals(object obj) => obj is LinetypeLayoutKey other && Equals(other);

            public override int GetHashCode() =>
                (RuntimeHelpers.GetHashCode(_mark) * 397) ^ _rotation.GetHashCode() ^ (_flipped ? 1 : 0);
        }

        /// <summary>
        /// A text of a pattern laid out at the origin, turned by <paramref name="rotation"/>: or, where it is <paramref name="flipped"/>
        /// (a text kept upright on a line that runs to the left), turned half round about the middle of its ink, which is its
        /// place moved by twice the middle's distance from its start along its own axes. Null where it has nothing to draw.
        /// </summary>
        private DisplayText2 LayLinetypeText(
            LinetypeMark mark,
            double rotation,
            bool flipped,
            DisplayStyle style,
            DisplayItem2 item,
            Frame frame
        )
        {
            double x = 0.0;
            double y = 0.0;
            double turn = rotation;

            if (flipped)
            {
                var plain = new DxfDBText
                {
                    Position = new GeoPoint3(0.0, 0.0, 0.0),
                    TextString = mark.Text,
                    Height = mark.Height,
                    TextStyleName = mark.Style,
                };
                double middleX = InkOf(plain, out _, out double left, out double right)
                    ? (left + right) / 2.0
                    : WidthOf(plain) / 2.0;
                double middleY = InkHeightOf(plain, out double bottom, out double top)
                    ? (bottom + top) / 2.0
                    : mark.Height / 2.0;
                double cos = Math.Cos(rotation);
                double sin = Math.Sin(rotation);
                x = 2.0 * (middleX * cos - middleY * sin);
                y = 2.0 * (middleX * sin + middleY * cos);
                turn = rotation + Math.PI;
            }

            var text = new DxfDBText
            {
                Position = new GeoPoint3(x, y, 0.0),
                TextString = mark.Text,
                Height = mark.Height,
                Rotation = turn,
                TextStyleName = mark.Style,
            };
            var scratch = new DisplayList2();
            DrawText(text, frame, scratch, style, item.Handle, item.Layer);
            return scratch.Items.Count == 1 ? scratch.Items[0] as DisplayText2 : null;
        }

        /// <summary>A place a text is set at: a point of the line and the direction the line runs there.</summary>
        private readonly struct LinetypeSpot
        {
            public LinetypeSpot(LinetypeMark mark, double x, double y, double angle)
            {
                Mark = mark;
                X = x;
                Y = y;
                Angle = angle;
            }

            public LinetypeMark Mark { get; }

            public double X { get; }

            public double Y { get; }

            public double Angle { get; }
        }

        /// <summary>The places along a stretch of line from <paramref name="start"/> to <paramref name="start"/> + <paramref name="length"/> along the pattern that texts are set at, by order of place.</summary>
        private static IEnumerable<KeyValuePair<double, LinetypeMark>> MarksWithin(
            LinetypePlan plan,
            double start,
            double length,
            int room
        )
        {
            if (!(plan.Length > 0.0) || !(length > 0.0) || length / plan.Length * plan.Marks.Count > room)
            {
                yield break;
            }

            var found = new List<KeyValuePair<double, LinetypeMark>>();

            foreach (LinetypeMark mark in plan.Marks)
            {
                double n = Math.Ceiling((start - mark.At) / plan.Length);

                for (double at = mark.At + n * plan.Length; at < start + length; at += plan.Length)
                {
                    found.Add(new KeyValuePair<double, LinetypeMark>(at - start, mark));
                }
            }

            found.Sort(
                (a, b) =>
                {
                    int byAt = a.Key.CompareTo(b.Key);
                    return byAt != 0 ? byAt : string.CompareOrdinal(a.Value.Text, b.Value.Text);
                }
            );

            foreach (KeyValuePair<double, LinetypeMark> pair in found)
            {
                yield return pair;
            }
        }

        private static void SpotsAlongChain(
            DisplayPolyline2 chain,
            double phase,
            LinetypePlan plan,
            List<LinetypeSpot> into
        )
        {
            int count = chain.Count;
            int segments = chain.Closed ? count : count - 1;
            double done = phase;

            for (int s = 0; s < segments; s++)
            {
                double x0 = chain.VertexX(s);
                double y0 = chain.VertexY(s);
                double x1 = chain.VertexX((s + 1) % count);
                double y1 = chain.VertexY((s + 1) % count);
                double length = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));

                if (!(length > 0.0) || double.IsInfinity(length))
                {
                    continue;
                }

                double angle = Math.Atan2(y1 - y0, x1 - x0);

                foreach (
                    KeyValuePair<double, LinetypeMark> pair in MarksWithin(
                        plan,
                        done,
                        length,
                        MostLinetypeTexts - into.Count
                    )
                )
                {
                    double t = pair.Key / length;
                    into.Add(new LinetypeSpot(pair.Value, x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, angle));
                }

                done += length;
            }
        }

        private static void SpotsAlongArc(DisplayArc2 arc, double phase, LinetypePlan plan, List<LinetypeSpot> into)
        {
            double length = Math.Abs(arc.Sweep) * arc.Radius;

            if (!(length > 0.0) || double.IsInfinity(length) || !(arc.Radius > 0.0))
            {
                return;
            }

            double direction = arc.Sweep < 0.0 ? -1.0 : 1.0;

            foreach (KeyValuePair<double, LinetypeMark> pair in MarksWithin(plan, phase, length, MostLinetypeTexts))
            {
                double angle = arc.Start + direction * pair.Key / arc.Radius;
                into.Add(
                    new LinetypeSpot(
                        pair.Value,
                        arc.Cx + arc.Radius * Math.Cos(angle),
                        arc.Cy + arc.Radius * Math.Sin(angle),
                        angle + direction * Math.PI / 2.0
                    )
                );
            }
        }
    }
}
