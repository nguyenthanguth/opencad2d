using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// ARC every way AutoCAD 2021 draws one: through three points; by its start, centre and end, included angle or chord length,
    /// the centre first if asked; by its start and end and the included angle, the direction it leaves the start or the radius;
    /// and on from the end of the line, arc or polyline drawn last, Enter at the first prompt. Counter-clockwise unless Ctrl is held as the
    /// last point is picked, or ANGDIR turns the angles typed clockwise. The prompt of the last point previews the arc the
    /// point at the cursor would give, made as the arc is made.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string HoldCtrl = CadTexts.Get("cmd.draw-arc.hold-ctrl");

        private static IEnumerable<CadPrompt> Arc(CadCommandContext c)
        {
            // TAN and PER at the start are measured from the last point at once, as PLINE's are.
            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.draw-arc.specify-start-point-of-arc"), null, new[] { "Center" })
                .SnappingFrom(c.Session.LastPoint);

            if (c.Input.IsNone)
            {
                // On from the end of the line or arc drawn last, leaving it the way that one ended.
                GeoVector2? going = c.Session.LastSegment;

                if (going == null)
                {
                    c.Write(CadTexts.Get("cmd.draw-arc.no-line-or-arc-to-continue"));
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    yield break;
                }

                var from = new GeoPoint2(c.Remembered("draw.last.x", 0.0), c.Remembered("draw.last.y", 0.0));
                double fromZ = c.Remembered("draw.last.z", DrawingElevation(c));
                GeoVector2 way = going.Value;
                yield return CadPrompt
                    .ForPoint(CadTexts.Format("cmd.draw-arc.specify-end-point-of-arc", HoldCtrl), from)
                    .Previewing(CadPreview.MakingOne(c, input => ArcLeavingOf(c, from, way, input.Point, fromZ)));

                if (c.Input.IsPoint)
                {
                    ArcLeaving(c, from, c.Input.Control ? way * -1.0 : way, c.Input.Point, fromZ);
                }

                yield break;
            }

            GeoPoint2 start;
            GeoPoint2 center;
            double elevation;

            if (c.Input.Is("Center"))
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.draw-arc.specify-center-point-of-arc"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                center = c.Input.Point;
                elevation = PointElevation(c);
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.draw-arc.specify-start-point-of-arc"), center);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                start = c.Input.Point;
            }
            else if (c.Input.IsPoint)
            {
                start = c.Input.Point;
                elevation = PointElevation(c);
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.draw-arc.specify-second-point-of-arc"),
                    start,
                    new[] { "Center", "End" }
                );

                if (c.Input.Is("End"))
                {
                    foreach (CadPrompt prompt in ArcByEnds(c, start, elevation))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (c.Input.IsPoint)
                {
                    GeoPoint2 second = c.Input.Point;
                    GeoPoint2 first = start;

                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.draw-arc.specify-end-point-of-arc-2"), second)
                        .Previewing(
                            CadPreview.MakingOne(c, input => ArcThrough(c, first, second, input.Point, elevation))
                        );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 last = c.Input.Point;

                    if (
                        CadGrips.ArcThrough(start, second, last, out GeoPoint2 through, out double radius, out _, out _)
                    )
                    {
                        if (
                            AddedHandle(
                                c.Apply(null, s => s.Append(c.Space, ArcThrough(c, first, second, last, elevation)))
                            ) != null
                        )
                        {
                            // Drawn counter-clockwise where the second point lies left of the way from the start to the end.
                            GeoVector2 outward = (last - through) / radius;
                            bool ccw = Cross(last - start, second - start) < 0.0;
                            RememberLast(
                                c,
                                last,
                                ccw ? new GeoVector2(-outward.Y, outward.X) : new GeoVector2(outward.Y, -outward.X),
                                true,
                                elevation
                            );
                        }

                        yield break;
                    }

                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    yield break;
                }

                if (!c.Input.Is("Center"))
                {
                    yield break;
                }

                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.draw-arc.specify-center-point-of-arc"), start);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                center = c.Input.Point;
            }
            else
            {
                yield break;
            }

            foreach (CadPrompt prompt in ArcByCenter(c, start, center, elevation))
            {
                yield return prompt;
            }
        }

        /// <summary>The arc through three points, as ARC makes it; null where they lie in a line.</summary>
        private static DxfArc ArcThrough(
            CadCommandContext c,
            GeoPoint2 start,
            GeoPoint2 second,
            GeoPoint2 last,
            double elevation
        ) =>
            CadGrips.ArcThrough(
                start,
                second,
                last,
                out GeoPoint2 through,
                out double radius,
                out double a0,
                out double a1
            )
                ? Current(c, new DxfArc(P3(through, elevation), radius, a0, a1))
                : null;

        /// <summary>The arc of a start and a centre known: to the way of an end point, through an included angle, or to a chord's length.</summary>
        private static IEnumerable<CadPrompt> ArcByCenter(
            CadCommandContext c,
            GeoPoint2 start,
            GeoPoint2 center,
            double elevation
        )
        {
            double radius = (start - center).Length;

            if (radius <= c.Session.Tolerance.EqualPoint)
            {
                c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                yield break;
            }

            double a0 = Math.Atan2(start.Y - center.Y, start.X - center.X);
            yield return CadPrompt
                .ForPoint(
                    CadTexts.Format("cmd.draw-arc.specify-end-point-of-arc", HoldCtrl),
                    center,
                    new[] { "Angle", "chord Length" }
                )
                .Refusing(CadTexts.Get("cmd.common.2d-point-or-option"))
                .Previewing(
                    CadPreview.MakingOne(
                        c,
                        input => MakeArc(c, center, radius, a0, SweepTo(c, center, a0, input.Point, false), elevation),
                        true
                    )
                );
            double sweep;

            if (c.Input.IsPoint)
            {
                sweep = SweepTo(c, center, a0, c.Input.Point, c.Input.Control);

                if (NoArc(c, sweep))
                {
                    yield break;
                }
            }
            else if (c.Input.Is("Angle"))
            {
                yield return CadPrompt
                    .ForAngle(CadTexts.Format("cmd.draw-arc.specify-included-angle", HoldCtrl), center)
                    .Turning()
                    .Previewing(
                        CadPreview.MakingOne(
                            c,
                            input => MakeArc(c, center, radius, a0, Included(c, input, false), elevation),
                            true
                        )
                    );

                if (c.Input.Kind != CadInputKind.Number || !IncludedAngle(c, out sweep))
                {
                    yield break;
                }
            }
            else if (c.Input.Is("chord Length"))
            {
                yield return CadPrompt
                    .ForDistance(CadTexts.Format("cmd.draw-arc.specify-length-of-chord", HoldCtrl), start)
                    .Refusing(CadTexts.Get("cmd.common.requires-distance-or-second-point"))
                    .RefusingNumbers(2)
                    .Previewing(
                        CadPreview.MakingOne(
                            c,
                            input =>
                                MakeArc(c, center, radius, a0, ChordSweep(c, radius, input.Number, false), elevation),
                            true
                        )
                    );

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                sweep = ChordSweep(c, radius, c.Input.Number, c.Input.Control);

                if (NoArc(c, sweep))
                {
                    yield break;
                }
            }
            else
            {
                yield break;
            }

            AddArc(c, center, radius, a0, sweep, elevation);
        }

        /// <summary>
        /// The sweep from the start angle about a centre to the way of an end, counter-clockwise; with Ctrl the other way round
        /// to it. NaN where the end is the centre or lies on the ray from the centre through the start within point tolerance.
        /// </summary>
        private static double SweepTo(CadCommandContext c, GeoPoint2 center, double a0, GeoPoint2 end, bool control)
        {
            GeoVector2 way = end - center;
            double tol = c.Session.Tolerance.EqualPoint;

            if (way.Length <= tol)
            {
                return double.NaN;
            }

            // Refuse an end that lies on the ray from the centre through the start, measured as a point distance.
            double cos = Math.Cos(a0);
            double sin = Math.Sin(a0);
            double along = way.X * cos + way.Y * sin;
            double across = way.X * sin - way.Y * cos;

            if (along > 0.0 && Math.Abs(across) <= tol)
            {
                return double.NaN;
            }

            double sweep = Turn(Math.Atan2(way.Y, way.X) - a0);

            if (sweep <= 0.0 || sweep >= 2.0 * Math.PI)
            {
                return double.NaN;
            }

            return control ? sweep - 2.0 * Math.PI : sweep;
        }

        /// <summary>The sweep a chord's length cuts off a circle, the longer arc for a length below nought; NaN where the chord does not fit.</summary>
        private static double ChordSweep(CadCommandContext c, double radius, double chord, bool control)
        {
            double absChord = Math.Abs(chord);
            double halfChord = absChord / 2.0;

            if (
                absChord <= c.Session.Tolerance.EqualPoint
                || double.IsInfinity(radius)
                || halfChord > radius + c.Session.Tolerance.EqualPoint / 2.0
            )
            {
                return double.NaN;
            }

            double half = Math.Asin(Math.Min(1.0, halfChord / radius));

            if (half <= 0.0 || double.IsNaN(half))
            {
                return double.NaN;
            }

            double sweep = chord > 0.0 ? 2.0 * half : 2.0 * Math.PI - 2.0 * half;

            if (sweep <= AngleEpsilon || sweep >= 2.0 * Math.PI - AngleEpsilon)
            {
                return double.NaN;
            }

            return control ? -sweep : sweep;
        }

        /// <summary>The arc of a start and an end known: about a centre picked, through an included angle, leaving the start a way, or of a radius.</summary>
        private static IEnumerable<CadPrompt> ArcByEnds(CadCommandContext c, GeoPoint2 start, double elevation)
        {
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.draw-arc.specify-end-point-of-arc-2"), start);

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 end = c.Input.Point;
            GeoVector2 chord = end - start;
            double length = chord.Length;

            if (length <= c.Session.Tolerance.EqualPoint)
            {
                c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                yield break;
            }

            yield return CadPrompt
                .ForPoint(
                    CadTexts.Format("cmd.draw-arc.specify-center-point-of-arc-2", HoldCtrl),
                    end,
                    new[] { "Angle", "Direction", "Radius" }
                )
                .Previewing(
                    CadPreview.MakingOne(c, input => ArcAbout(c, start, end, input.Point, false, elevation), true)
                );
            double sweep;

            if (c.Input.IsPoint)
            {
                // About the centre picked, from the start to the way of the end, as with the centre second.
                DxfArc about = ArcAbout(c, start, end, c.Input.Point, c.Input.Control, elevation);

                if (about == null)
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    yield break;
                }

                GeoPoint2 center = c.Input.Point;
                double a0 = Math.Atan2(start.Y - center.Y, start.X - center.X);
                AddArc(c, center, (start - center).Length, a0, SweepTo(c, center, a0, end, c.Input.Control), elevation);
                yield break;
            }

            if (c.Input.Is("Angle"))
            {
                yield return CadPrompt
                    .ForAngle(CadTexts.Format("cmd.draw-arc.specify-included-angle", HoldCtrl), start)
                    .Turning()
                    .Previewing(
                        CadPreview.MakingOne(
                            c,
                            input => ArcOfEnds(c, start, end, Included(c, input, false), elevation),
                            true
                        )
                    );

                if (c.Input.Kind != CadInputKind.Number || !IncludedAngle(c, out sweep))
                {
                    yield break;
                }
            }
            else if (c.Input.Is("Direction"))
            {
                yield return CadPrompt
                    .ForAngle(CadTexts.Format("cmd.draw-arc.specify-tangent-direction-for-the-start", HoldCtrl), start)
                    .Previewing(
                        CadPreview.MakingOne(
                            c,
                            input => ArcLeavingOf(c, start, Direction(c, input.Number, chord, false), end, elevation),
                            true
                        )
                    );

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                ArcLeaving(c, start, Direction(c, c.Input.Number, chord, c.Input.Control), end, elevation);
                yield break;
            }
            else if (c.Input.Is("Radius"))
            {
                yield return CadPrompt
                    .ForDistance(CadTexts.Format("cmd.draw-arc.specify-radius-of-arc", HoldCtrl), end)
                    .Refusing(CadTexts.Get("cmd.common.requires-distance-or-second-point"))
                    .RefusingNumbers(2)
                    .Previewing(
                        CadPreview.MakingOne(
                            c,
                            input => ArcOfEnds(c, start, end, RadiusSweep(c, length, input.Number, false), elevation),
                            true
                        )
                    );

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                sweep = RadiusSweep(c, length, c.Input.Number, c.Input.Control);

                if (NoArc(c, sweep))
                {
                    yield break;
                }
            }
            else
            {
                yield break;
            }

            ArcOfEnds(c, start, end, sweep, elevation, true);
        }

        /// <summary>The arc of a start and an end about a centre picked, as ARC makes it; null where the centre is either end.</summary>
        private static DxfArc ArcAbout(
            CadCommandContext c,
            GeoPoint2 start,
            GeoPoint2 end,
            GeoPoint2 center,
            bool control,
            double elevation
        )
        {
            double radius = (start - center).Length;

            if (radius <= c.Session.Tolerance.EqualPoint || (end - center).Length <= c.Session.Tolerance.EqualPoint)
            {
                return null;
            }

            double a0 = Math.Atan2(start.Y - center.Y, start.X - center.X);
            return MakeArc(c, center, radius, a0, SweepTo(c, center, a0, end, control), elevation);
        }

        /// <summary>The way an arc leaves its start at an angle answered, mirrored over the chord where Ctrl was held.</summary>
        private static GeoVector2 Direction(CadCommandContext c, double number, GeoVector2 chord, bool control)
        {
            double angle = c.Session.Ucs.AngleToWorld(number);
            var way = new GeoVector2(Math.Cos(angle), Math.Sin(angle));

            // Ctrl takes the arc mirrored over its chord, leaving the start the way mirrored too.
            if (control)
            {
                GeoVector2 along = chord / chord.Length;
                way = along * (2.0 * Dot(way, along)) - way;
            }

            return way;
        }

        /// <summary>The sweep of the arc of a radius between two ends a length apart, the longer for a radius below nought; NaN where the radius is too short or degenerates the arc.</summary>
        private static double RadiusSweep(CadCommandContext c, double length, double radius, bool control)
        {
            // A radius typed below nought takes the longer of the two arcs, as AutoCAD's.
            double halfChord = length / 2.0;
            double absRadius = Math.Abs(radius);

            if (absRadius < halfChord - c.Session.Tolerance.EqualPoint || double.IsInfinity(absRadius))
            {
                return double.NaN;
            }

            double half = Math.Asin(Math.Min(1.0, halfChord / absRadius));

            if (half <= 0.0 || double.IsNaN(half))
            {
                return double.NaN;
            }

            double sweep = radius > 0.0 ? 2.0 * half : 2.0 * Math.PI - 2.0 * half;

            if (sweep <= AngleEpsilon || sweep >= 2.0 * Math.PI - AngleEpsilon)
            {
                return double.NaN;
            }

            double tan = Math.Tan(sweep / 2.0);
            double offset = tan == 0.0 ? double.NaN : halfChord / tan;

            if (double.IsNaN(offset) || double.IsInfinity(offset) || double.IsInfinity(offset * offset))
            {
                return double.NaN;
            }

            return control ? -sweep : sweep;
        }

        /// <summary>
        /// The arc of a sweep from a start to an end: the centre on the left of the chord for a counter-clockwise sweep below a
        /// half turn, the half chord over the tangent of half the sweep from its middle. Added where <paramref name="add"/>;
        /// null for a sweep of NaN.
        /// </summary>
        private static DxfArc ArcOfEnds(
            CadCommandContext c,
            GeoPoint2 start,
            GeoPoint2 end,
            double sweep,
            double elevation,
            bool add = false
        )
        {
            if (double.IsNaN(sweep) || sweep == 0.0)
            {
                return null;
            }

            double tan = Math.Tan(sweep / 2.0);

            if (tan == 0.0 || double.IsNaN(tan))
            {
                return null;
            }

            GeoVector2 chord = end - start;
            double length = chord.Length;
            var middle = new GeoPoint2((start.X + end.X) / 2.0, (start.Y + end.Y) / 2.0);
            var left = new GeoVector2(-chord.Y, chord.X) / length;
            GeoPoint2 centre = middle + left * (length / 2.0 / tan);
            double radius = (start - centre).Length;

            if (
                double.IsNaN(centre.X)
                || double.IsInfinity(centre.X)
                || double.IsNaN(centre.Y)
                || double.IsInfinity(centre.Y)
                || double.IsNaN(radius)
                || double.IsInfinity(radius)
            )
            {
                return null;
            }

            double from = Math.Atan2(start.Y - centre.Y, start.X - centre.X);

            if (add)
            {
                AddArc(c, centre, radius, from, sweep, elevation);
                return null;
            }

            return MakeArc(c, centre, radius, from, sweep, elevation);
        }

        /// <summary>
        /// The included angle answered, in radians, counter-clockwise where above nought, clockwise with ANGDIR 1, and the other
        /// way where Ctrl was held; false, said so, for none or a whole turn.
        /// </summary>
        private static bool IncludedAngle(CadCommandContext c, out double sweep)
        {
            sweep = Included(c, c.Input, c.Input.Control);

            if (NoArc(c, sweep))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// An included angle answered, turned by Ctrl (the session has counted a typed one by ANGDIR); NaN for none or a whole
        /// turn. An angle picked is taken from 0 up to a whole turn, as AutoCAD 2021 does: ARC 100,0 C 0,0 A with the point
        /// 0,-100 picked makes the arc 0 to 270 degrees, not 90 degrees clockwise; a negative angle typed (-90) stays clockwise.
        /// </summary>
        private static double Included(CadCommandContext c, CadInput input, bool control)
        {
            double sweep = input.IsPickedAt ? CadUnits.NormalizeAngle(input.Number) : input.Number;

            if (control)
            {
                sweep = -sweep;
            }

            return Math.Abs(sweep) <= AngleEpsilon || Math.Abs(sweep) >= 2.0 * Math.PI - AngleEpsilon
                ? double.NaN
                : sweep;
        }

        /// <summary>The arc that leaves a point a way and ends at another, as ARC goes on from the last line; said so where the end lies on that way.</summary>
        private static void ArcLeaving(
            CadCommandContext c,
            GeoPoint2 start,
            GeoVector2 way,
            GeoPoint2 end,
            double elevation
        )
        {
            if (!Leaving(c, start, way, end, out GeoPoint2 center, out double radius, out double sweep))
            {
                c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                return;
            }

            AddArc(c, center, radius, Math.Atan2(start.Y - center.Y, start.X - center.X), sweep, elevation);
        }

        /// <summary>The arc that leaves a point a way and ends at another, as <see cref="ArcLeaving"/> makes it; null where the end lies on that way.</summary>
        private static DxfArc ArcLeavingOf(
            CadCommandContext c,
            GeoPoint2 start,
            GeoVector2 way,
            GeoPoint2 end,
            double elevation
        ) =>
            Leaving(c, start, way, end, out GeoPoint2 center, out double radius, out double sweep)
                ? MakeArc(c, center, radius, Math.Atan2(start.Y - center.Y, start.X - center.X), sweep, elevation)
                : null;

        /// <summary>The centre, radius and sweep of the arc that leaves a point a way and ends at another; false where the end lies on that way.</summary>
        private static bool Leaving(
            CadCommandContext c,
            GeoPoint2 start,
            GeoVector2 way,
            GeoPoint2 end,
            out GeoPoint2 center,
            out double radius,
            out double sweep
        )
        {
            GeoVector2 chord = end - start;
            double length = chord.Length;
            double turn = Math.Atan2(way.X * chord.Y - way.Y * chord.X, Dot(way, chord));
            center = start;
            radius = 0.0;
            sweep = 0.0;

            if (
                length <= c.Session.Tolerance.EqualPoint
                || Math.Abs(Math.Sin(turn)) * length <= c.Session.Tolerance.EqualPoint
            )
            {
                return false;
            }

            // The sweep is twice the turn from the way to the chord; the centre lies across the way, on the side the arc bends to.
            sweep = 2.0 * turn;
            radius = length / (2.0 * Math.Abs(Math.Sin(turn)));
            GeoVector2 unit = way / way.Length;
            GeoVector2 across = turn > 0.0 ? new GeoVector2(-unit.Y, unit.X) : new GeoVector2(unit.Y, -unit.X);
            center = start + across * radius;

            if (
                !Guard.IsFinite(sweep)
                || Math.Abs(sweep) <= AngleEpsilon
                || Math.Abs(sweep) >= 2.0 * Math.PI - AngleEpsilon
                || !Guard.IsFinite(radius)
                || !(radius > c.Session.Tolerance.EqualPoint)
                || !Guard.IsFinite(center.X)
                || !Guard.IsFinite(center.Y)
            )
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// The arc of a centre and radius from an angle through a sweep, counter-clockwise where above nought, as the DXF holds
        /// every arc counter-clockwise, in the current layer and colour, as ARC makes and previews it; null for a sweep of NaN.
        /// </summary>
        private static DxfArc MakeArc(
            CadCommandContext c,
            GeoPoint2 center,
            double radius,
            double from,
            double sweep,
            double elevation
        )
        {
            if (
                !Guard.IsFinite(sweep)
                || !Guard.IsFinite(radius)
                || !(radius > c.Session.Tolerance.EqualPoint)
                || !Guard.IsFinite(center.X)
                || !Guard.IsFinite(center.Y)
            )
            {
                return null;
            }

            double a0 = Turn(sweep >= 0.0 ? from : from + sweep);
            double a1 = Turn(sweep >= 0.0 ? from + sweep : from);
            double span = Turn(a1 - a0);

            if (span <= 0.0 || span >= 2.0 * Math.PI)
            {
                return null;
            }

            return Current(c, new DxfArc(P3(center, elevation), radius, a0, a1));
        }

        /// <summary>
        /// Adds the arc of a centre and radius from an angle through a sweep (<see cref="MakeArc"/>);
        /// the end it was drawn to is kept for an arc or a line to go on from.
        /// </summary>
        private static void AddArc(
            CadCommandContext c,
            GeoPoint2 center,
            double radius,
            double from,
            double sweep,
            double elevation
        )
        {
            DxfArc made = MakeArc(c, center, radius, from, sweep, elevation);

            if (made == null)
            {
                c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                return;
            }

            string handle = AddedHandle(c.Apply(null, s => s.Append(c.Space, made)));

            if (handle != null)
            {
                double at = from + sweep;
                var point = new GeoPoint2(center.X + radius * Math.Cos(at), center.Y + radius * Math.Sin(at));
                var way =
                    sweep >= 0.0
                        ? new GeoVector2(-Math.Sin(at), Math.Cos(at))
                        : new GeoVector2(Math.Sin(at), -Math.Cos(at));
                RememberLast(c, point, way, true, elevation);
            }
        }

        /// <summary>
        /// Keeps the end of the line, arc or polyline segment drawn last and the way it left it, which ARC goes on from at Enter
        /// and the first arc segment of PLINE starts along, as AutoCAD 2021 starts it; and whether it was an arc, after which LINE
        /// asks the length of the line it goes on with along it.
        /// </summary>
        private static void RememberLast(CadCommandContext c, GeoPoint2 end, GeoVector2 way, bool arc, double z)
        {
            double length = way.Length;

            if (length <= 0.0)
            {
                return;
            }

            c.Remember("draw.last", 1.0);
            c.Remember("draw.last.x", end.X);
            c.Remember("draw.last.y", end.Y);
            c.Remember("draw.last.z", z);
            c.Remember("draw.last.dx", way.X / length);
            c.Remember("draw.last.dy", way.Y / length);
            c.Remember("draw.last.arc", arc ? 1.0 : 0.0);
        }

        // The way a line from a point to the next leaves it for RememberLast. AutoCAD 2021 takes the X axis of the UCS for one
        // of no length, and for one that rises or falls: LASTANGLE reads 0 after a LINE from 0,0,0 to 10,10,5.
        private static GeoVector2 RanAlong(CadCommandContext c, GeoPoint3 from, GeoPoint3 to)
        {
            double rise = c.Session.Ucs.ToUcs(to).Z - c.Session.Ucs.ToUcs(from).Z;
            GeoVector2 way = P2(to) - P2(from);

            if (Math.Abs(rise) <= c.Session.Tolerance.EqualPoint && way.Length > c.Session.Tolerance.EqualPoint)
            {
                return way;
            }

            GeoVector3 across = c.Session.Ucs.XAxis;
            return new GeoVector2(across.X, across.Y);
        }

        private static readonly string[] LastDrawnKeys =
        {
            "draw.last",
            "draw.last.x",
            "draw.last.y",
            "draw.last.z",
            "draw.last.dx",
            "draw.last.dy",
            "draw.last.arc",
        };

        /// <summary>The end and the way of the line, arc or polyline segment drawn last as they stand now, for <see cref="PutBackLastDrawn"/>; a key not set is left out.</summary>
        private static Dictionary<string, double> KeepLastDrawn(CadCommandSession session)
        {
            var kept = new Dictionary<string, double>();

            foreach (string key in LastDrawnKeys)
            {
                if (session.Remembered.TryGetValue(key, out double value))
                {
                    kept[key] = value;
                }
            }

            return kept;
        }

        /// <summary>
        /// Puts back what <see cref="KeepLastDrawn"/> kept, where U took back every segment a command drew, or a whole LINE, ARC or
        /// 3DPOLY: the line, arc or polyline segment drawn before it is the one a later LINE or ARC goes on from.
        /// </summary>
        private static void PutBackLastDrawn(CadCommandSession session, Dictionary<string, double> kept)
        {
            foreach (string key in LastDrawnKeys)
            {
                if (kept.TryGetValue(key, out double value))
                {
                    session.Remembered[key] = value;
                }
                else
                {
                    session.Remembered.Remove(key);
                }
            }
        }
    }
}
