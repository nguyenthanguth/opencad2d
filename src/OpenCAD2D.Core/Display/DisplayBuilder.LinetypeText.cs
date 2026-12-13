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
                            At = along,
                            Text = text,
                            Style = style?.Name ?? "Standard",
                            Height = (scale > 0.0 ? scale : 1.0) * fixedHeight * factor,
                            Rotation = record.ShapeRotationAt(i),
                            Absolute = record.ShapeIsUcsOrientedAt(i),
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

                var texts = new List<LinetypeSpot>();

                switch (item)
                {
                    case DisplayPolyline2 chain:
                        SpotsAlongChain(chain, style.DashPhase, plan, texts);
                        break;
                    case DisplayArc2 arc:
                        SpotsAlongArc(arc, style.DashPhase, plan, texts);
                        break;
                }

                if (texts.Count == 0)
                {
                    continue;
                }

                DisplayStyle textStyle = PlainStyleOf(style.Rgb, style.LineWeight, style.ColorIndex, style.Alpha);
                var frame = new Frame(Affine2.Identity);

                foreach (LinetypeSpot spot in texts)
                {
                    LinetypeMark mark = spot.Mark;
                    double rotation = mark.Absolute ? mark.Rotation : spot.Angle + mark.Rotation;
                    double cos = Math.Cos(spot.Angle);
                    double sin = Math.Sin(spot.Angle);
                    var text = new DxfDBText
                    {
                        Position = new GeoPoint3(
                            spot.X + mark.X * cos - mark.Y * sin,
                            spot.Y + mark.X * sin + mark.Y * cos,
                            0.0
                        ),
                        TextString = mark.Text,
                        Height = mark.Height,
                        Rotation = rotation,
                        TextStyleName = mark.Style,
                    };
                    DrawText(text, frame, list, textStyle, item.Handle, item.Layer);
                }
            }

            _linetypeTextDone = list.Items.Count;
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
