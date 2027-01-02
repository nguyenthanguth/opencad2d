using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The draw commands: LINE, PLINE, CIRCLE, ARC, RECTANG, ELLIPSE, POINT, TEXT, MTEXT, MLEADER, MVIEW.</summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Line(CadCommandContext c)
        {
            var points = new List<GeoPoint3>();
            var made = new List<string>();
            CadDeferredSnap deferred = null;

            // What was drawn last before this LINE and after each line of it, put back where U takes a line back: a line of no length
            // leaves what it found, so that it is not read from the lines.
            Dictionary<string, double> before = KeepLastDrawn(c.Session);

            // The line from a point to the next, added and remembered for ARC and the next LINE to go on from; false where none was.
            bool Draw(GeoPoint3 last, GeoPoint3 next)
            {
                string handle = AddedHandle(c.Apply(null, s => s.Append(c.Space, Current(c, new DxfLine(last, next)))));

                if (handle == null)
                {
                    return false;
                }

                made.Add(handle);
                points.Add(next);
                RememberLast(c, P2(next), RanAlong(c, last, next), false, next.Z);
                return true;
            }

            while (true)
            {
                while (points.Count == 0)
                {
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-point")).WithDeferredSnap();

                    if (c.Input.IsPoint)
                    {
                        deferred = c.Input.Snap?.DeferredSnap;
                        points.Add(InputPoint3(c));
                    }
                    else if (c.Input.IsNone)
                    {
                        if (c.Remembered("draw.last", 0.0) == 0.0)
                        {
                            c.Write(CadTexts.Get("cmd.draw.no-line-or-arc-to-continue"));
                            continue;
                        }

                        // On from the end of the line, arc or polyline drawn last, as AutoCAD 2021 goes on: from a line with the next point
                        // asked; from an arc with the length of the line asked, which leaves along the way the arc ended.
                        var from2 = new GeoPoint2(c.Remembered("draw.last.x", 0.0), c.Remembered("draw.last.y", 0.0));
                        double fromZ = c.Remembered("draw.last.z", DrawingElevation(c));
                        GeoPoint3 from = P3(from2, fromZ);
                        GeoVector2 way = c.Session.LastSegment.Value;
                        points.Add(from);
                        c.Session.SetLastPoint(from);

                        if (c.Remembered("draw.last.arc", 0.0) != 0.0)
                        {
                            yield return CadPrompt.ForDistance(CadTexts.Get("cmd.draw.length-of-line"), from2);

                            if (c.Input.Kind != CadInputKind.Number)
                            {
                                yield break;
                            }

                            GeoPoint2 reached2 = from2 + way * c.Input.Number;

                            if (Draw(from, P3(reached2, fromZ)))
                            {
                                if (Math.Abs(c.Input.Number) <= c.Session.Tolerance.EqualPoint)
                                {
                                    c.Write(
                                        CadTexts.Line(
                                            "cmd.draw.zero-length-line-created-at",
                                            Length(c, from2.X),
                                            Length(c, from2.Y),
                                            Length(c, fromZ)
                                        )
                                    );
                                }

                                c.Session.SetLastPoint(P3(reached2, fromZ));
                            }
                        }
                    }
                    else
                    {
                        yield break;
                    }
                }

                GeoPoint3 last = points[points.Count - 1];
                string[] keywords = made.Count >= 2 ? new[] { "Close", "Undo" } : new[] { "Undo" };
                // LASTPOINT as it is before this answer: TAN or PER deferred has left it, and @dx,dy counts from it.
                GeoPoint2 lastBefore = c.Session.CurveFrom;
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.common.specify-next-point"), P2(last), keywords)
                    .FromZ(last.Z)
                    .WithDeferredFrom(deferred);

                if (c.Input.IsPoint)
                {
                    GeoPoint3 next = InputPoint3(c);

                    if (deferred != null)
                    {
                        if (c.Input.Snap?.DeferredStart is GeoPoint2 pairStart)
                        {
                            last = P3(pairStart, last.Z);
                            points[points.Count - 1] = last;
                        }
                        else
                        {
                            // A TAN or PER clicked on a second object that forms no pair with the first has no line.
                            // A point of an ellipse or a spline is a point, the deferred object is solved against it.
                            bool unpaired =
                                c.Input.Snap?.FromLastPoint != true
                                && (
                                    c.Input.Snap?.Kind == CadSnapKind.Tangent
                                    || c.Input.Snap?.Kind == CadSnapKind.Perpendicular
                                );
                            // @dx,dy gives the line's direction and length, not its end: AutoCAD 2021 takes the object where
                            // a line of that direction touches it or leaves it square, and has no such line off a straight one.
                            GeoVector2? typed = TypedOffset(c, lastBefore);
                            GeoPoint2? resolved =
                                typed.HasValue ? CadCalcSnap.DeferredAlong(c.Session, deferred, typed.Value)
                                : unpaired ? null
                                : CadCalcSnap.SnapDeferred(
                                    c.Session,
                                    deferred.Kind,
                                    deferred.Handle,
                                    deferred.ViewportHandle,
                                    deferred.Pick,
                                    P2(next)
                                );

                            if (resolved.HasValue)
                            {
                                last = P3(resolved.Value, last.Z);
                                points[points.Count - 1] = last;

                                if (typed.HasValue)
                                {
                                    next = P3(resolved.Value + typed.Value, next.Z);
                                    c.Session.SetLastPoint(next);
                                }
                            }
                            else if (typed.HasValue || unpaired || deferred.Kind == CadSnapKind.Tangent)
                            {
                                // As AutoCAD 2021 answers a point inside the circle: asked again, the object still held.
                                c.Write(
                                    deferred.Kind == CadSnapKind.Tangent
                                        ? CadTexts.Get("cmd.draw.no-tangent-possible")
                                        : CadTexts.Get("cmd.draw.line-specification-not-valid")
                                );
                                continue;
                            }
                        }

                        deferred = null;
                    }

                    Draw(last, next);
                }
                else if (c.Input.Is("Undo"))
                {
                    if (made.Count == 0)
                    {
                        c.Write(CadTexts.Get("cmd.common.already-undone"));
                        points.Clear();
                        deferred = null;
                        continue;
                    }

                    EraseAll(c, new[] { made[made.Count - 1] });
                    made.RemoveAt(made.Count - 1);
                    points.RemoveAt(points.Count - 1);

                    // The vertex left last is the last point again, as AutoCAD 2021 measures @5,0 from it. The next LINE goes on
                    // from what was drawn before only where no segment is left: after 0,0 10,0 20,5 U it goes on from 20,5.
                    c.Session.SetLastPoint(points[points.Count - 1]);

                    if (made.Count == 0)
                    {
                        PutBackLastDrawn(c.Session, before);
                    }
                }
                else if (c.Input.Is("Close"))
                {
                    GeoPoint3 first = points[0];

                    if (
                        AddedHandle(c.Apply(null, s => s.Append(c.Space, Current(c, new DxfLine(last, first))))) != null
                    )
                    {
                        RememberLast(c, P2(first), RanAlong(c, last, first), false, first.Z);
                    }

                    yield break;
                }
                else
                {
                    yield break;
                }
            }
        }

        /// <summary>The offset of a point typed as @dx,dy or @distance&lt;angle from <paramref name="from"/>; null for any other.</summary>
        private static GeoVector2? TypedOffset(CadCommandContext c, GeoPoint2 from)
        {
            if (c.Input.Snap != null || c.Input.Text?.TrimStart().StartsWith("@", StringComparison.Ordinal) != true)
            {
                return null;
            }

            GeoVector2 offset = c.Input.Point - from;
            return offset.Length > c.Session.Tolerance.EqualPoint ? offset : (GeoVector2?)null;
        }

        private static IEnumerable<CadPrompt> Circle(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.draw.specify-center-point-for-circle"),
                null,
                new[] { "3P", "2P", "Ttr (tan tan radius)" }
            );
            GeoPoint2 center;
            double radius;
            double elevation = DrawingElevation(c);

            if (c.Input.Is("Ttr (tan tan radius)"))
            {
                var touches = new List<Touch>();

                foreach (
                    string message in new[]
                    {
                        CadTexts.Get("cmd.draw.specify-point-on-object-for-first"),
                        CadTexts.Get("cmd.draw.specify-point-on-object-for-second"),
                    }
                )
                {
                    foreach (CadPrompt prompt in AskTouch(c, message, null, touches, true))
                    {
                        yield return prompt;
                    }

                    if (touches.Count == 0 || touches[touches.Count - 1].Asked != message)
                    {
                        yield break;
                    }
                }

                double last = c.Remembered("circle", 0.0);

                // The circle of the radius touching both, of the centres the shapes moved by it either way cross, the one whose
                // points of touching lie nearest the picks, as FILLET finds its arc.
                bool Touching(double r, out GeoPoint2 at) =>
                    Tangent(
                        touches[0].Shape,
                        touches[0].Pick,
                        touches[1].Shape,
                        touches[1].Pick,
                        r,
                        c.Session.Tolerance,
                        out at,
                        out _,
                        out _,
                        true
                    );

                // No base point: a point answered asks "Specify second point:" and the two are the radius apart, as AutoCAD 2021 asks
                // it, and so there is no circle to preview at the cursor; a radius of nought or less (or Enter with none remembered)
                // is refused and asked again.
                do
                {
                    yield return CadPrompt.ForDistance(
                        CadTexts.Get("cmd.draw.specify-radius-of-circle"),
                        null,
                        null,
                        last > 0.0 ? Length(c, last) : null
                    );
                } while (NotPositive(c, last, CadTexts.Get("cmd.common.requires-distance-or-two-points")));

                radius = c.Input.Kind == CadInputKind.Number ? c.Input.Number : last;

                if (!(radius > c.Session.Tolerance.EqualPoint) || !Guard.IsFinite(radius))
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    yield break;
                }

                if (!Touching(radius, out center))
                {
                    c.Write(CadTexts.Get("cmd.draw.circle-does-not-exist"));
                    yield break;
                }

                elevation = CircleElevation(c, touches);
            }
            else if (c.Input.Is("2P"))
            {
                // TAN at either end takes the object, and the diameter ends square on it, as AutoCAD 2021 draws it. PER is not
                // put off, as LINE's is: its end is the foot from the point before, at once.
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.draw.specify-first-end-point-of-circles"))
                    .WithDeferredSnap(true);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 a = c.Input.Point;
                CadDeferredSnap first = c.Input.Snap?.DeferredSnap;
                elevation = PointElevation(c);

                if (first?.Kind == CadSnapKind.Perpendicular)
                {
                    a = FootAtOnce(c, first, a, elevation);
                    first = null;
                }

                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.draw.specify-second-end-point-of-circles"), a)
                    .WithDeferredSnap(true)
                    .Previewing(CadPreview.MakingOne(c, input =>
                        {
                            GeoPoint2 from = DiameterEnd(c, first, input.Point, a);
                            var mid = new GeoPoint2(
                                from.X + (input.Point.X - from.X) / 2.0,
                                from.Y + (input.Point.Y - from.Y) / 2.0
                            );
                            double r = (input.Point - from).Length / 2.0;
                            return
                                Guard.IsFinite(mid.X)
                                && Guard.IsFinite(mid.Y)
                                && Guard.IsFinite(r)
                                && r > c.Session.Tolerance.EqualPoint
                                ? MakeCircle(c, mid, r, elevation)
                                : null;
                        }));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 b = c.Input.Point;
                CadDeferredSnap second = c.Input.Snap?.DeferredSnap;

                if (second?.Kind == CadSnapKind.Perpendicular)
                {
                    b = FootAtOnce(c, second, b, elevation);
                    second = null;
                }

                if (first != null && second != null)
                {
                    // Both ends on objects: the segment square to both, two parallel or crossing lines having none or too many.
                    if (
                        !CadCalcSnap.ResolveDeferredPair(
                            c.Session,
                            new CadDeferredSnap(
                                CadSnapKind.Perpendicular,
                                first.Handle,
                                first.Pick,
                                first.ViewportHandle
                            ),
                            CadSnapKind.Perpendicular,
                            new[] { (second.Handle, second.ViewportHandle) },
                            second.Pick,
                            out a,
                            out b,
                            out _
                        )
                    )
                    {
                        bool lines =
                            TouchedAt(c, first.Pick, first) is DxfLine && TouchedAt(c, second.Pick, second) is DxfLine;
                        c.Write(
                            lines
                                ? CadTexts.Get("cmd.draw.diameter-cant-be-tangent-to-two")
                                : CadTexts.Get("cmd.draw.circle-does-not-exist")
                        );
                        yield break;
                    }
                }
                else
                {
                    a = DiameterEnd(c, first, b, a);
                    b = DiameterEnd(c, second, a, b);
                }

                center = new GeoPoint2(a.X + (b.X - a.X) / 2.0, a.Y + (b.Y - a.Y) / 2.0);
                radius = (b - a).Length / 2.0;

                if (
                    !(radius > c.Session.Tolerance.EqualPoint)
                    || !Guard.IsFinite(radius)
                    || !Guard.IsFinite(center.X)
                    || !Guard.IsFinite(center.Y)
                )
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    yield break;
                }
            }
            else if (c.Input.Is("3P"))
            {
                // Each point a point on the circle, or, typed _tan before it is picked, a line, an arc or a circle it touches, as
                // the Draw ribbon's Tan, Tan, Tan runs CIRCLE 3P with a tangent snap at each.
                var touches = new List<Touch>();
                string[] messages =
                {
                    CadTexts.Get("cmd.draw.specify-first-point-on-circle"),
                    CadTexts.Get("cmd.draw.specify-second-point-on-circle"),
                    CadTexts.Get("cmd.draw.specify-third-point-on-circle"),
                };

                // The circle of the two given and the third at the cursor, as it is made once the third is given.
                DxfEntity Third(Touch third)
                {
                    var three = new List<Touch>(touches) { third };
                    return CircleOf(three, c.Session.Tolerance, out GeoPoint2 at, out double r) && r > 0.0
                        ? MakeCircle(c, at, r, CircleElevation(c, three))
                        : null;
                }

                for (int i = 0; i < 3; i++)
                {
                    foreach (
                        CadPrompt prompt in AskTouch(
                            c,
                            messages[i],
                            i == 0 ? (GeoPoint2?)null : touches[i - 1].Pick,
                            touches,
                            false,
                            i == 2 ? Third : (Func<Touch, DxfEntity>)null
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (touches.Count == i)
                    {
                        if (i == 2)
                        {
                            c.Write(CadTexts.Get("cmd.draw.circle-does-not-exist"));
                        }

                        yield break;
                    }
                }

                if (!CircleOf(touches, c.Session.Tolerance, out center, out radius))
                {
                    c.Write(
                        touches.TrueForAll(t => t.Shape == null)
                            ? CadTexts.Get("cmd.common.invalid-mark")
                            : CadTexts.Get("cmd.draw.circle-does-not-exist")
                    );
                    yield break;
                }

                elevation = CircleElevation(c, touches);
            }
            else if (c.Input.IsPoint)
            {
                center = c.Input.Point;
                elevation = PointElevation(c);
                GeoPoint2 at = center;
                double last = c.Remembered("circle", 0.0);
                string offered = last > 0.0 ? Length(c, last) : null;

                // A radius of nought or less (or Enter with none remembered) is refused, as AutoCAD 2021 refuses it, and asked again.
                do
                {
                    yield return CadPrompt
                        .ForDistance(
                            CadTexts.Get("cmd.draw.specify-radius-of-circle"),
                            center,
                            new[] { "Diameter" },
                            offered
                        )
                        .Refusing(CadTexts.Get("error.draw.requires-numeric-radius-point-on-circumference"))
                        .Previewing(
                            CadPreview.MakingOne(
                                c,
                                input => input.Number > 0.0 ? MakeCircle(c, at, input.Number, elevation) : null,
                                true
                            )
                        );
                } while (NotPositive(c, last, CadTexts.Get("cmd.draw.requires-numeric-radius-point-on-circumference")));

                if (c.Input.Is("Diameter"))
                {
                    do
                    {
                        yield return CadPrompt
                            .ForDistance(
                                CadTexts.Get("cmd.draw.specify-diameter-of-circle"),
                                center,
                                null,
                                last > 0.0 && Guard.IsFinite(2.0 * last) ? Length(c, 2.0 * last) : null
                            )
                            .Refusing(CadTexts.Get("cmd.common.requires-distance-or-second-point"))
                            .Previewing(
                                CadPreview.MakingOne(
                                    c,
                                    input =>
                                        input.Number > 0.0 ? MakeCircle(c, at, input.Number / 2.0, elevation) : null,
                                    true
                                )
                            );
                    } while (NotPositive(c, last, CadTexts.Get("cmd.common.requires-distance-or-second-point")));

                    radius = c.Input.Kind == CadInputKind.Number ? c.Input.Number / 2.0 : last;
                }
                else
                {
                    radius = c.Input.Kind == CadInputKind.Number ? c.Input.Number : last;
                }
            }
            else
            {
                yield break;
            }

            if (
                !(radius > c.Session.Tolerance.EqualPoint)
                || !Guard.IsFinite(radius)
                || !Guard.IsFinite(center.X)
                || !Guard.IsFinite(center.Y)
            )
            {
                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                yield break;
            }

            c.Remember("circle", radius);
            GeoPoint2 middle = center;
            double r = radius;
            double z = elevation;
            c.Apply(null, s => s.Append(c.Space, MakeCircle(c, middle, r, z)));
        }

        /// <summary>
        /// Says "Value must be positive and nonzero." of a number answered that is nought or less, which the prompt asks again,
        /// as AutoCAD 2021 asks the radius and the diameter of a circle again.
        /// </summary>
        private static bool NotPositive(CadCommandContext c)
        {
            if (c.Input.Kind != CadInputKind.Number || c.Input.Number > 0.0)
            {
                return false;
            }

            c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
            return true;
        }

        /// <summary>
        /// <see cref="NotPositive(CadCommandContext)"/>, also refusing Enter with <paramref name="missingMessage"/> when no
        /// positive default <paramref name="offered"/> is available.
        /// </summary>
        private static bool NotPositive(CadCommandContext c, double offered, string missingMessage)
        {
            if (c.Input.IsNone && offered <= 0.0)
            {
                c.Write(missingMessage);
                return true;
            }

            return NotPositive(c);
        }

        /// <summary>
        /// The end of CIRCLE 2P's diameter on an object taken by TAN or PER, measured from the other end: the foot near the pick.
        /// <paramref name="otherwise"/> where the end was a point.
        /// </summary>
        private static GeoPoint2 DiameterEnd(
            CadCommandContext c,
            CadDeferredSnap taken,
            GeoPoint2 other,
            GeoPoint2 otherwise
        ) =>
            taken == null
                ? otherwise
                : CadCalcSnap.SnapDeferred(
                    c.Session,
                    CadSnapKind.Perpendicular,
                    taken.Handle,
                    taken.ViewportHandle,
                    taken.Pick,
                    other
                ) ?? otherwise;

        // The foot of the point before on the object PER took, which is LASTPOINT from then on; the point picked where the
        // object has no foot.
        private static GeoPoint2 FootAtOnce(CadCommandContext c, CadDeferredSnap taken, GeoPoint2 picked, double z)
        {
            GeoPoint2 foot = CadCalcSnap.SnapDeferred(
                c.Session,
                CadSnapKind.Perpendicular,
                taken.Handle,
                taken.ViewportHandle,
                taken.Pick,
                c.Session.CurveFrom
            ) ?? picked;
            c.Session.SetLastPoint(new GeoPoint3(foot.X, foot.Y, z));
            return foot;
        }

        /// <summary>The circle CIRCLE makes, and previews, of a centre, radius and world elevation, in the current layer and colour.</summary>
        private static DxfCircle MakeCircle(CadCommandContext c, GeoPoint2 center, double radius, double z) =>
            Current(c, new DxfCircle(new GeoPoint3(center.X, center.Y, z), Up, radius));

        /// <summary>The circle through three points, or through some and touching the objects of the others.</summary>
        private static bool CircleOf(
            List<Touch> touches,
            Tolerance tolerance,
            out GeoPoint2 center,
            out double radius
        ) =>
            touches.TrueForAll(t => t.Shape == null)
                ? CadGrips.CircleThrough(touches[0].Pick, touches[1].Pick, touches[2].Pick, out center, out radius)
                : CircleTouching(touches, tolerance, out center, out radius);

        /// <summary>
        /// ELLIPSE, whole or an Arc of it, by the ends of one axis or by its centre and one end, then the other axis's half or a
        /// rotation; the major axis runs from the centre to the first end of an axis given, and an arc's start and end angles are
        /// counter-clockwise from it, as AutoCAD's (a longer other axis turns the major axis a quarter turn, and the angles with it).
        /// Parameter asks the start and the end as the eccentric angle (0 to 90 on an ellipse 10 by 6 ends at its minor axis), and the
        /// end is kept past the start, past 2 pi where it falls there: angles 300 and 100 are the parameters 5.04586 and 7.95939.
        /// </summary>
        private static IEnumerable<CadPrompt> Ellipse(CadCommandContext c)
        {
            bool asPolyline = PlineEllipse(c.Session);
            yield return CadPrompt.ForPoint(
                asPolyline
                    ? CadTexts.Get("cmd.draw.specify-axis-endpoint-of-elliptical-arc")
                    : CadTexts.Get("cmd.draw.specify-axis-endpoint-of-ellipse"),
                null,
                asPolyline ? new[] { "Center" } : new[] { "Arc", "Center" }
            );
            bool arc = !asPolyline && c.Input.Is("Arc");
            GeoPoint2 center;
            GeoVector2 half;
            GeoVector2 axis;
            double elevation;

            if (arc)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.draw.specify-axis-endpoint-of-elliptical-arc"),
                    null,
                    new[] { "Center" }
                );
            }

            if (c.Input.Is("Center"))
            {
                yield return CadPrompt.ForPoint(
                    arc
                        ? CadTexts.Get("cmd.draw.specify-center-of-elliptical-arc")
                        : CadTexts.Get("cmd.draw.specify-center-of-ellipse")
                );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                center = c.Input.Point;
                elevation = PointElevation(c);
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.draw.specify-endpoint-of-axis"), center);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                half = c.Input.Point - center;
                axis = half;
            }
            else if (c.Input.IsPoint)
            {
                GeoPoint2 a = c.Input.Point;
                elevation = PointElevation(c);
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.draw.specify-other-endpoint-of-axis"), a);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                center = new GeoPoint2(a.X + (c.Input.Point.X - a.X) / 2.0, a.Y + (c.Input.Point.Y - a.Y) / 2.0);
                half = c.Input.Point - center;
                axis = a - center;
            }
            else
            {
                yield break;
            }

            if (
                !Guard.IsFinite(center.X)
                || !Guard.IsFinite(center.Y)
                || !Guard.IsFinite(half.Length)
                || half.Length <= c.Session.Tolerance.EqualPoint
            )
            {
                c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                yield break;
            }

            // The ellipse of the other axis's half, from the start angle to the end angle about its major axis, as it is previewed
            // and made; none where the other axis has no length. The major axis runs from the centre to the first end of an axis
            // given, as AutoCAD takes it, or, where the other axis is the longer, a quarter turn from there.
            GeoPoint2 middle = center;
            GeoVector2 first = axis;

            GeoVector2 MajorOf(double length) =>
                length > first.Length ? new GeoVector2(-first.Y, first.X) / first.Length * length : first;

            double RatioOf(double length) => Math.Min(length, first.Length) / Math.Max(length, first.Length);

            DxfEllipse Make(double length, double from, double to, bool part)
            {
                if (!(length > c.Session.Tolerance.EqualPoint) || !Guard.IsFinite(length))
                {
                    return null;
                }

                double ratio = RatioOf(length);

                if (!(ratio > 0.0) || !Guard.IsFinite(ratio))
                {
                    return null;
                }

                // The longer half is the major axis; the shorter lies square to it. The ellipse measures its parameters from it.
                GeoVector2 major = MajorOf(length);

                if (!Guard.IsFinite(major.X) || !Guard.IsFinite(major.Y))
                {
                    return null;
                }

                DxfEllipse made = Current(
                    c,
                    new DxfEllipse(
                        P3(middle, elevation),
                        new GeoVector3(0.0, 0.0, 1.0),
                        new GeoVector3(major.X, major.Y, 0.0),
                        ratio,
                        0.0,
                        2.0 * Math.PI
                    )
                );

                // The parameters are written as given, the end past 2 pi where it falls there, as AutoCAD keeps them.
                if (part)
                {
                    made.StartParam = from;
                    made.EndParam = to;
                }

                return made;
            }

            DxfEntity MakePreviewOrFinal(double length, double from, double to, bool part) =>
                asPolyline
                    ? (DxfEntity)EllipsePolyline(c, middle, first, length, elevation)
                    : Make(length, from, to, part);

            // The parameter of the point at an angle from the major axis, from nought up to 2 pi, and the angle of the point at a
            // parameter.
            double ParameterAt(double length, double angle) =>
                Turned(Math.Atan2(Math.Sin(angle), RatioOf(length) * Math.Cos(angle)));

            double AngleAt(double length, double parameter) =>
                Turned(Math.Atan2(RatioOf(length) * Math.Sin(parameter), Math.Cos(parameter)));

            // The end of an arc is always past its start, by the difference taken in one turn; an end on the start is a whole turn.
            double Past(double from, double to)
            {
                double span = Turned(to - from);
                return from + (span < 1E-12 || span > 2.0 * Math.PI - 1E-9 ? 2.0 * Math.PI : span);
            }

            yield return CadPrompt
                .ForDistance(CadTexts.Get("cmd.draw.specify-distance-to-other-axis"), center, new[] { "Rotation" })
                .PositiveOnly()
                .Previewing(
                    CadPreview.MakingOne(
                        c,
                        input => MakePreviewOrFinal(Math.Abs(input.Number), 0.0, 2.0 * Math.PI, false),
                        true
                    )
                );
            double other;

            if (c.Input.Is("Rotation"))
            {
                yield return CadPrompt
                    .ForAngle(CadTexts.Get("cmd.draw.specify-rotation-around-major-axis"), center)
                    .Turning()
                    .Previewing(
                        CadPreview.MakingOne(
                            c,
                            input =>
                                Math.Abs(Math.Cos(input.Number)) < Math.Cos(89.4 * Math.PI / 180.0)
                                    ? null
                                    : MakePreviewOrFinal(
                                        first.Length * Math.Abs(Math.Cos(input.Number)),
                                        0.0,
                                        2.0 * Math.PI,
                                        false
                                    ),
                            true
                        )
                    );

                // AutoCAD takes a rotation below 89.4 degrees, the other half the first's times its cosine.
                if (
                    c.Input.Kind != CadInputKind.Number
                    || Math.Abs(Math.Cos(c.Input.Number)) < Math.Cos(89.4 * Math.PI / 180.0)
                )
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    yield break;
                }

                other = half.Length * Math.Abs(Math.Cos(c.Input.Number));
            }
            else if (c.Input.Kind == CadInputKind.Number)
            {
                other = c.Input.Number;
            }
            else
            {
                yield break;
            }

            if (other <= c.Session.Tolerance.EqualPoint)
            {
                c.Write(CadTexts.Get("cmd.draw.invalid-the-other-axis-has-no"));
                yield break;
            }

            double start = 0.0;
            double end = 2.0 * Math.PI;

            if (arc)
            {
                // An angle typed is from the major axis, which is the first axis end where the other axis is the shorter, clockwise
                // with ANGDIR 1; one picked is the way to the point, made from the major axis too (the session gives a pick at these
                // prompts less ANGBASE, which is put back here). A parameter is typed in degrees as the eccentric angle of the
                // ellipse, which Parameter at either prompt asks for until Angle goes back; a point picked is taken as the angle to it
                // in both. The start and end are kept as parameters, the end past the start.
                GeoVector2 major = MajorOf(other);
                double fromUcs = c.Session.Ucs.AngleToUcs(Math.Atan2(major.Y, major.X)) - c.Database.Angbase;
                bool byParameter = false;

                while (true)
                {
                    yield return (
                        byParameter
                            ? CadPrompt.ForAngle(
                                CadTexts.Get("cmd.draw.specify-start-parameter"),
                                center,
                                new[] { "Angle" }
                            )
                            : CadPrompt.ForAngle(
                                CadTexts.Get("cmd.draw.specify-start-angle"),
                                center,
                                new[] { "Parameter" }
                            )
                    )
                        .Turning()
                        .Previewing(CadPreview.MakingOne(c, input => Make(other, 0.0, 2.0 * Math.PI, false), true));

                    if (c.Input.Is(byParameter ? "Angle" : "Parameter"))
                    {
                        byParameter = !byParameter;
                        continue;
                    }

                    break;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                bool startTyped = c.Session.IsTypedAngle(c.Input);
                start =
                    byParameter && startTyped
                        ? Turned(c.Input.Number)
                        : ParameterAt(other, startTyped ? c.Input.Number : c.Input.Number - fromUcs);
                double begin = start;

                while (true)
                {
                    yield return (
                        byParameter
                            ? CadPrompt.ForAngle(
                                CadTexts.Get("cmd.draw.specify-end-parameter"),
                                center,
                                new[] { "Angle", "Included angle" }
                            )
                            : CadPrompt.ForAngle(
                                CadTexts.Get("cmd.draw.specify-end-angle"),
                                center,
                                new[] { "Parameter", "Included angle" }
                            )
                    )
                        .Turning()
                        .Previewing(
                            CadPreview.MakingOne(
                                c,
                                input =>
                                    Make(other, begin, Past(begin, ParameterAt(other, input.Number - fromUcs)), true),
                                true
                            )
                        );

                    if (c.Input.Is(byParameter ? "Angle" : "Parameter"))
                    {
                        byParameter = !byParameter;
                        continue;
                    }

                    break;
                }

                double reached;

                if (c.Input.Is("Included angle"))
                {
                    yield return CadPrompt
                        .ForAngle(
                            CadTexts.Get("cmd.draw.specify-included-angle-for-arc"),
                            center,
                            null,
                            CadUnits.Angle(Math.PI, c.Database.Aunits == 4 ? 1 : c.Database.Aunits, c.Database.Auprec)
                        )
                        .Turning()
                        .Previewing(
                            CadPreview.MakingOne(
                                c,
                                input =>
                                    Make(other, begin, Past(begin, ParameterAt(other, input.Number - fromUcs)), true),
                                true
                            )
                        );

                    // An included angle typed is added to the start where the start is measured: as an angle, or as a parameter.
                    bool includedTyped = c.Session.IsTypedAngle(c.Input);
                    reached =
                        c.Input.IsNone ? begin + Math.PI
                        : c.Input.Kind != CadInputKind.Number ? double.NaN
                        : !includedTyped ? ParameterAt(other, c.Input.Number - fromUcs)
                        : byParameter ? begin + c.Input.Number
                        : ParameterAt(other, AngleAt(other, begin) + c.Input.Number);
                }
                else
                {
                    bool endTyped = c.Session.IsTypedAngle(c.Input);
                    reached =
                        c.Input.Kind != CadInputKind.Number ? double.NaN
                        : byParameter && endTyped ? Turned(c.Input.Number)
                        : ParameterAt(other, endTyped ? c.Input.Number : c.Input.Number - fromUcs);
                }

                if (double.IsNaN(reached))
                {
                    yield break;
                }

                end = Past(begin, reached);
            }

            DxfEntity entity = MakePreviewOrFinal(other, start, end, arc);

            if (entity == null)
            {
                c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                yield break;
            }

            c.Apply(null, s => s.Append(c.Space, entity));
        }

        /// <summary>
        /// Builds AutoCAD 2021's 16-vertex closed heavy 2D polyline approximation of an ellipse (<c>PELLIPSE = 1</c>):
        /// eight vertices at 45-degree multiples counter-clockwise from <paramref name="first"/>, each octant fitted by
        /// <see cref="DxfPolylineFit.Biarc"/> using the exact ellipse tangents.
        /// </summary>
        private static DxfPolyline2d EllipsePolyline(
            CadCommandContext c,
            GeoPoint2 center,
            GeoVector2 first,
            double other,
            double elevation
        )
        {
            if (!(other > c.Session.Tolerance.EqualPoint) || !Guard.IsFinite(other))
            {
                return null;
            }

            double firstLength = first.Length;
            GeoVector2 second = new GeoVector2(-first.Y / firstLength * other, first.X / firstLength * other);

            if (!Guard.IsFinite(second.X) || !Guard.IsFinite(second.Y))
            {
                return null;
            }

            var octPoints = new GeoPoint2[8];
            var octTangents = new GeoVector2[8];

            for (int k = 0; k < 8; k++)
            {
                double theta = k * (Math.PI / 4.0);
                double cos = Math.Cos(theta);
                double sin = Math.Sin(theta);
                octPoints[k] = new GeoPoint2(
                    center.X + cos * first.X + sin * second.X,
                    center.Y + cos * first.Y + sin * second.Y
                );
                GeoVector2 tangent = new GeoVector2(-sin * first.X + cos * second.X, -sin * first.Y + cos * second.Y);
                octTangents[k] = tangent / tangent.Length;
            }

            var polyline = new DxfPolyline2d { Closed = true, Elevation = elevation };

            for (int k = 0; k < 8; k++)
            {
                int next = (k + 1) & 7;
                bool odd = (k & 1) != 0;
                double angle = odd ? Turned(Math.Atan2(octTangents[k].Y, octTangents[k].X)) : 0.0;

                if (
                    DxfPolylineFit.Biarc(
                        octPoints[k],
                        octTangents[k],
                        octPoints[next],
                        octTangents[next],
                        out GeoPoint2 joint,
                        out double firstBulge,
                        out double secondBulge
                    )
                )
                {
                    var vertex = new DxfVertex2d(P3(octPoints[k], elevation), firstBulge, 0.0, 0.0, angle);

                    if (odd)
                    {
                        vertex.TangentUsed = true;
                    }

                    polyline.AppendVertex(vertex);
                    polyline.AppendVertex(new DxfVertex2d(P3(joint, elevation), secondBulge, 0.0, 0.0, angle));
                }
                else
                {
                    var vertex = new DxfVertex2d(P3(octPoints[k], elevation), 0.0, 0.0, 0.0, angle);

                    if (odd)
                    {
                        vertex.TangentUsed = true;
                    }

                    polyline.AppendVertex(vertex);
                }
            }

            return Current(c, polyline);
        }

        /// <summary>POINT: one point object where the point is given, drawn as the drawing's PDMODE says.</summary>
        private static IEnumerable<CadPrompt> Point(CadCommandContext c)
        {
            c.Write(
                CadTexts.Format(
                    "cmd.draw.current-point-modes-pdmode-pdsize",
                    c.Database.Pdmode.ToString(CultureInfo.InvariantCulture),
                    Length(c, c.Database.Pdsize)
                )
            );
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.draw.specify-a-point"));

            if (c.Input.IsPoint)
            {
                GeoPoint3 at = InputPoint3(c);
                c.Apply(null, s => s.Append(c.Space, Current(c, new DxfDBPoint(at))));
            }
        }

        private static readonly ConditionalWeakTable<CadCommandSession, string> MLeaderBlockOverrides =
            new ConditionalWeakTable<CadCommandSession, string>();

        private static readonly double[] MLeaderAllowedAngles = { 15.0, 30.0, 45.0, 60.0, 90.0, 180.0 };

        private static bool TryMatchMLeaderAngle(double degrees, out double matched)
        {
            foreach (double allowed in MLeaderAllowedAngles)
            {
                if (Math.Abs(degrees - allowed) <= 1E-6)
                {
                    matched = allowed;
                    return true;
                }
            }

            matched = 0.0;
            return false;
        }

        private static string MLeaderOrderDefaultName(int code)
        {
            switch (code)
            {
                case 0:
                    return "leader arrowHead first"; // not translated: a keyword
                case 1:
                    return "leader Landing first"; // not translated: a keyword
                case 2:
                    return "Content first"; // not translated: a keyword
                default:
                    return "Options";
            }
        }

        /// <summary>
        /// The MTEXT editor of a multileader's words: at the landing or the box corner, in the style's text height and text
        /// style, at the scale the multileader is drawn by.
        /// </summary>
        private static CadInPlaceEdit MLeaderWordsEdit(
            DxfMLeaderStyle style,
            double scale,
            GeoPoint2 at,
            double width
        ) =>
            new CadInPlaceEdit(
                CadInPlaceKind.MText,
                null,
                string.Empty,
                at,
                style.TextHeight * scale,
                0.0,
                width,
                style.TextStyle != null ? style.TextStyle.Name : "Standard",
                1
            );

        /// <summary>
        /// The words of a multileader, asked as AutoCAD asks them: the MTEXT editor opens at <paramref name="edit"/>, and a line
        /// typed at the prompt (a script, AutoLISP, a program) is the answer all the same. Where the style has default text,
        /// "Overwrite default text" comes first.
        /// </summary>
        private static IEnumerable<CadPrompt> AskMLeaderWords(
            CadCommandContext c,
            string defaultText,
            CadInPlaceEdit edit,
            Action<string> accept
        )
        {
            if (!string.IsNullOrEmpty(defaultText))
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.draw.overwrite-default-text"),
                    new[] { "Yes", "No" },
                    "No"
                );

                if (c.Input.Is("No") || c.Input.IsNone)
                {
                    accept(defaultText);
                    yield break;
                }

                if (!c.Input.Is("Yes"))
                {
                    yield break;
                }
            }

            yield return CadPrompt.ForInPlaceEdit(CadTexts.Get("cmd.draw.enter-text"), edit);

            if (c.Input.Kind == CadInputKind.Text && c.Input.Text.Length > 0)
            {
                accept(c.Input.Text);
            }
        }

        private static IEnumerable<CadPrompt> MLeader(CadCommandContext c)
        {
            bool needsStandard = !HasMLeaderStyle(c.Database);

            if (needsStandard && string.CompareOrdinal(c.Database.Version ?? string.Empty, "AC1021") < 0)
            {
                c.Write(CadTexts.Get("cmd.draw.the-drawing-has-no-multileader-style"));
                yield break;
            }

            string style = CadMLeaderStyleEditor.Current(c.Database);
            DxfMLeaderStyle Style() =>
                CadMLeaderStyleEditor.Find(c.Database, style) ?? CadMLeaderStyleEditor.StandardApart(c.Database);

            DxfMLeaderStyle initial = Style();
            int order = (int)c.Remembered("mleader.order", 0.0);
            bool leaderTypeSet = c.Remembered("mleader.leaderType.set", 0.0) != 0.0;
            bool contentTypeSet = c.Remembered("mleader.contentType.set", 0.0) != 0.0;
            bool useLandingSet = c.Remembered("mleader.useLanding.set", 0.0) != 0.0;
            bool landingDistSet = c.Remembered("mleader.landingDist.set", 0.0) != 0.0;
            bool maxPointsSet = c.Remembered("mleader.maxPoints.set", 0.0) != 0.0;
            bool firstAngleSet = c.Remembered("mleader.firstAngle.set", 0.0) != 0.0;
            bool secondAngleSet = c.Remembered("mleader.secondAngle.set", 0.0) != 0.0;
            DxfLeaderType leaderType = leaderTypeSet
                ? (DxfLeaderType)(int)c.Remembered("mleader.leaderType", (double)initial.LeaderLineType)
                : initial.LeaderLineType;
            DxfContentType contentType = contentTypeSet
                ? (DxfContentType)(int)c.Remembered("mleader.contentType", (double)initial.ContentType)
                : initial.ContentType;
            bool useLanding = useLandingSet ? c.Remembered("mleader.useLanding", 1.0) != 0.0 : initial.EnableLanding;
            double landingDist = landingDistSet
                ? c.Remembered("mleader.landingDist", initial.DoglegLength)
                : initial.DoglegLength;
            int maxPoints = maxPointsSet
                ? (int)c.Remembered("mleader.maxPoints", initial.MaxLeaderSegmentsPoints)
                : initial.MaxLeaderSegmentsPoints;
            double styleFirstAngle = CadMLeaderStyleEditor.ConstraintDegrees(initial.FirstSegmentAngleConstraint);
            double styleSecondAngle = CadMLeaderStyleEditor.ConstraintDegrees(initial.SecondSegmentAngleConstraint);
            double firstAngle = firstAngleSet ? c.Remembered("mleader.firstAngle", styleFirstAngle) : styleFirstAngle;
            double secondAngle = secondAngleSet
                ? c.Remembered("mleader.secondAngle", styleSecondAngle)
                : styleSecondAngle;
            string blockOverride = MLeaderBlockOverrides.TryGetValue(c.Session, out string rememberedBlock)
                ? rememberedBlock
                : null;

            bool overwriteDefaultInContentFirst = false;
            GeoPoint2 firstPicked = default;
            double elevation = DrawingElevation(c);

            string OrderDefault(int promptSlot) =>
                MLeaderOrderDefaultName((int)c.Remembered("mleader.default." + promptSlot, 3.0));

            void RememberOrderDefault(int promptSlot, int keywordCode) =>
                c.Remember("mleader.default." + promptSlot, keywordCode);

            // AutoCAD 2021's first prompt offers the order the parts are asked in and Options, remembering the order chosen
            // and the last keyword picked at each of the four first-prompts (arrowhead, landing, MText content, block content)
            // independently (01b-mleader.utf8.txt:417, 737, 864).
            while (true)
            {
                int shownOrder = order == 2 && contentType == DxfContentType.NoneContent ? 0 : order;
                int promptSlot = shownOrder == 2 && contentType == DxfContentType.BlockContent ? 3 : shownOrder;
                string firstDefault = OrderDefault(promptSlot);
                string styleDefaultText = Style().DefaultMText?.Contents;
                bool hasDefaultTextInContentFirst =
                    shownOrder == 2
                    && contentType == DxfContentType.MTextContent
                    && !string.IsNullOrEmpty(styleDefaultText)
                    && !overwriteDefaultInContentFirst;

                if (shownOrder == 1)
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.draw.specify-leader-landing-location"),
                            null,
                            new[] { "leader arrowHead first", "Content first", "Options" },
                            firstDefault
                        )
                        .Refusing(CadTexts.Get("error.draw.invalid-input"));
                }
                else if (shownOrder == 2)
                {
                    if (contentType == DxfContentType.MTextContent)
                    {
                        if (hasDefaultTextInContentFirst)
                        {
                            yield return CadPrompt
                                .ForPoint(
                                    CadTexts.Get("cmd.draw.specify-insertion-point-for-text"),
                                    null,
                                    new[] { "OVerwrite", "leader arrowHead first", "leader Landing first", "Options" },
                                    firstDefault
                                )
                                .Refusing(CadTexts.Get("error.draw.invalid-input"));
                        }
                        else
                        {
                            yield return CadPrompt.ForPoint(
                                CadTexts.Get("cmd.draw.specify-first-corner-of-text"),
                                null,
                                new[] { "leader arrowHead first", "leader Landing first", "Options" },
                                firstDefault
                            );
                        }
                    }
                    else
                    {
                        yield return CadPrompt
                            .ForPoint(
                                CadTexts.Get("cmd.draw.specify-insertion-point-for-block"),
                                null,
                                new[] { "leader arrowHead first", "leader Landing first", "Options" },
                                firstDefault
                            )
                            .Refusing(CadTexts.Get("error.draw.invalid-input"));
                    }
                }
                else
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.draw.specify-leader-arrowhead-location"),
                            null,
                            new[] { "leader Landing first", "Content first", "Options" },
                            firstDefault
                        )
                        .Refusing(CadTexts.Get("error.draw.invalid-input"));
                }

                if (c.Input.Is("OVerwrite"))
                {
                    overwriteDefaultInContentFirst = true;
                    continue;
                }

                if (c.Input.Is("leader arrowHead first"))
                {
                    RememberOrderDefault(promptSlot, 0);
                    order = 0;
                    c.Remember("mleader.order", 0.0);
                    continue;
                }

                if (c.Input.Is("leader Landing first"))
                {
                    RememberOrderDefault(promptSlot, 1);
                    order = 1;
                    c.Remember("mleader.order", 1.0);
                    continue;
                }

                if (c.Input.Is("Content first"))
                {
                    RememberOrderDefault(promptSlot, 2);

                    if (contentType == DxfContentType.NoneContent)
                    {
                        continue;
                    }

                    order = 2;
                    c.Remember("mleader.order", 2.0);
                    continue;
                }

                if (c.Input.Is("Options") || (c.Input.IsNone && firstDefault == "Options"))
                {
                    RememberOrderDefault(promptSlot, 3);
                    string optDefault = "eXit options"; // not translated: a keyword
                    string[] optionWords =
                    {
                        "Leader type", // not translated: a keyword
                        "leader lAnding", // not translated: a keyword
                        "Content type", // not translated: a keyword
                        "Maxpoints",
                        "First angle", // not translated: a keyword
                        "Second angle", // not translated: a keyword
                        "eXit options", // not translated: a keyword
                    };

                    while (true)
                    {
                        yield return CadPrompt.ForKeyword(
                            CadTexts.Get("cmd.common.enter-an-option"),
                            optionWords,
                            optDefault
                        );

                        if (c.Input.Is("Leader type"))
                        {
                            string currentLeader =
                                leaderType == DxfLeaderType.SplineLeader ? "sPline"
                                : leaderType == DxfLeaderType.InVisibleLeader ? "None"
                                : "Straight";
                            yield return CadPrompt.ForKeyword(
                                CadTexts.Get("cmd.draw.select-a-leader-type"),
                                new[] { "Straight", "sPline", "None" },
                                currentLeader
                            );

                            if (c.Input.Is("Straight"))
                            {
                                leaderType = DxfLeaderType.StraightLeader;
                            }
                            else if (c.Input.Is("sPline"))
                            {
                                leaderType = DxfLeaderType.SplineLeader;
                            }
                            else if (c.Input.Is("None"))
                            {
                                leaderType = DxfLeaderType.InVisibleLeader;
                                order = 2;
                                c.Remember("mleader.order", 2.0);
                            }

                            leaderTypeSet = true;
                            c.Remember("mleader.leaderType.set", 1.0);
                            c.Remember("mleader.leaderType", (double)leaderType);
                            optDefault = "Leader type"; // not translated: a keyword
                            continue;
                        }

                        if (c.Input.Is("leader lAnding"))
                        {
                            yield return CadPrompt.ForKeyword(
                                CadTexts.Get("cmd.draw.use-landing"),
                                new[] { "Yes", "No" },
                                useLanding ? "Yes" : "No"
                            );
                            useLanding = !c.Input.Is("No");
                            useLandingSet = true;
                            c.Remember("mleader.useLanding.set", 1.0);
                            c.Remember("mleader.useLanding", useLanding ? 1.0 : 0.0);

                            if (useLanding)
                            {
                                while (true)
                                {
                                    yield return CadPrompt.ForDistance(
                                        CadTexts.Get("cmd.draw.specify-fixed-landing-distance"),
                                        null,
                                        null,
                                        Length(c, landingDist)
                                    );

                                    if (c.Input.IsNone)
                                    {
                                        break;
                                    }

                                    if (c.Input.Kind == CadInputKind.Number)
                                    {
                                        if (c.Input.Number < 0.0)
                                        {
                                            c.Write(CadTexts.Get("cmd.common.value-positive"));
                                            continue;
                                        }

                                        landingDist = c.Input.Number;
                                        landingDistSet = true;
                                        c.Remember("mleader.landingDist.set", 1.0);
                                        c.Remember("mleader.landingDist", landingDist);
                                        break;
                                    }

                                    break;
                                }
                            }

                            optDefault = "leader lAnding"; // not translated: a keyword
                            continue;
                        }

                        if (c.Input.Is("Content type"))
                        {
                            string currentContent =
                                contentType == DxfContentType.BlockContent ? "Block"
                                : contentType == DxfContentType.NoneContent ? "None"
                                : "Mtext";
                            yield return CadPrompt.ForKeyword(
                                CadTexts.Get("cmd.draw.select-a-content-type"),
                                new[] { "Block", "Mtext", "None" },
                                currentContent
                            );

                            if (c.Input.Is("Block"))
                            {
                                while (true)
                                {
                                    yield return CadPrompt.ForString(
                                        CadTexts.Get("cmd.draw.enter-block-name"),
                                        blockOverride
                                    );

                                    if (
                                        c.Input.IsNone
                                        && blockOverride != null
                                        && c.Database.BlockTable.Has(blockOverride)
                                    )
                                    {
                                        contentType = DxfContentType.BlockContent;
                                        break;
                                    }

                                    if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Trim().Length == 0)
                                    {
                                        break;
                                    }

                                    string typedBlock = c.Input.Text.Trim();

                                    if (!c.Database.BlockTable.Has(typedBlock))
                                    {
                                        c.Write(CadTexts.Get("cmd.draw.invalid-input"));
                                        continue;
                                    }

                                    blockOverride = c.Database.BlockTable[typedBlock].Name;
                                    MLeaderBlockOverrides.Remove(c.Session);
                                    MLeaderBlockOverrides.Add(c.Session, blockOverride);
                                    contentType = DxfContentType.BlockContent;
                                    break;
                                }
                            }
                            else if (c.Input.Is("None"))
                            {
                                contentType = DxfContentType.NoneContent;
                            }
                            else if (c.Input.Is("Mtext"))
                            {
                                contentType = DxfContentType.MTextContent;
                            }

                            contentTypeSet = true;
                            c.Remember("mleader.contentType.set", 1.0);
                            c.Remember("mleader.contentType", (double)contentType);
                            optDefault = "Content type"; // not translated: a keyword
                            continue;
                        }

                        if (c.Input.Is("Maxpoints"))
                        {
                            while (true)
                            {
                                yield return CadPrompt
                                    .ForInteger(
                                        CadTexts.Get("cmd.draw.enter-the-maximum-points-for-leader"),
                                        null,
                                        maxPoints.ToString(CultureInfo.InvariantCulture)
                                    )
                                    .Refusing(CadTexts.Get("error.draw.requires-a-positive-integer"));

                                if (c.Input.Kind == CadInputKind.Number)
                                {
                                    int asked = (int)c.Input.Number;

                                    if (asked < 0)
                                    {
                                        c.Write(CadTexts.Get("cmd.common.value-positive"));
                                        continue;
                                    }

                                    if (asked == 1)
                                    {
                                        c.Write(CadTexts.Get("cmd.draw.invalid-input"));
                                        continue;
                                    }

                                    maxPoints = asked;
                                    maxPointsSet = true;
                                    c.Remember("mleader.maxPoints.set", 1.0);
                                    c.Remember("mleader.maxPoints", maxPoints);
                                    break;
                                }

                                break;
                            }

                            optDefault = "Maxpoints";
                            continue;
                        }

                        if (c.Input.Is("First angle") || c.Input.Is("Second angle"))
                        {
                            bool isFirst = c.Input.Is("First angle");
                            string anglePrompt = isFirst
                                ? CadTexts.Get("cmd.draw.enter-first-angle-constraint")
                                : CadTexts.Get("cmd.draw.enter-second-angle-constraint");
                            double currentAngle = isFirst ? firstAngle : secondAngle;

                            while (true)
                            {
                                yield return CadPrompt.ForAngle(anglePrompt, null, null, Number(currentAngle)).Plain();

                                if (c.Input.IsNone)
                                {
                                    break;
                                }

                                if (c.Input.Kind == CadInputKind.Number)
                                {
                                    double typedDegrees = c.Input.Number * 180.0 / Math.PI;

                                    if (!TryMatchMLeaderAngle(typedDegrees, out double matched))
                                    {
                                        c.Write(CadTexts.Get("cmd.draw.invalid-input"));
                                        continue;
                                    }

                                    if (isFirst)
                                    {
                                        firstAngle = matched;
                                        firstAngleSet = true;
                                        c.Remember("mleader.firstAngle.set", 1.0);
                                        c.Remember("mleader.firstAngle", firstAngle);
                                    }
                                    else
                                    {
                                        secondAngle = matched;
                                        secondAngleSet = true;
                                        c.Remember("mleader.secondAngle.set", 1.0);
                                        c.Remember("mleader.secondAngle", secondAngle);
                                    }

                                    break;
                                }

                                break;
                            }

                            optDefault = isFirst ? "First angle" : "Second angle"; // not translated: a keyword
                            continue;
                        }

                        break;
                    }

                    // Exiting Options with both Leader type = None and Content type = None ends only this run and resets
                    // the placement order so the next MLEADER opens at its arrowhead prompt (AutoCAD 2021 ml.txt).
                    if (leaderType == DxfLeaderType.InVisibleLeader && contentType == DxfContentType.NoneContent)
                    {
                        order = 0;
                        c.Remember("mleader.order", 0.0);
                        yield break;
                    }

                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                if (leaderType == DxfLeaderType.InVisibleLeader && contentType == DxfContentType.NoneContent)
                {
                    yield break;
                }

                firstPicked = c.Input.Point;
                elevation = PointElevation(c);
                order = shownOrder;
                break;
            }

            // The scale MLEADERSCALE gives (or the annotation scale for an annotative style), as AutoCAD 2021 draws in it.
            double scale = MLeaderScale(
                c.Database,
                Style(),
                c.Document.ActiveViewport,
                c.Space.IsModel,
                out bool annotative
            );

            bool none = contentType == DxfContentType.NoneContent;
            string block =
                contentType == DxfContentType.BlockContent
                    ? (blockOverride ?? (Style().Block != null ? Style().Block.Name : null))
                    : null;
            string defaultText = Style().DefaultMText?.Contents;
            string words = null;
            var values = new List<string>();
            double? textWidth = null;
            GeoPoint2? blockInsertion = null;
            var vertices = new List<GeoPoint2>();
            GeoPoint2 arrow = default;
            GeoPoint2 landing = default;

            GeoPoint2 Held(GeoPoint2 origin, GeoPoint2 target, double stepDegrees) =>
                HeldToAngle(origin, target, stepDegrees * Math.PI / 180.0, c.Session.Ucs, c.Session.Tolerance);

            double SegmentStepFromArrow(int segmentIndexFromArrow) =>
                maxPoints == 0 ? 0.0
                : segmentIndexFromArrow == 0 ? firstAngle
                : segmentIndexFromArrow == 1 ? secondAngle
                : 0.0;

            DxfEntity PreviewMLeader(GeoPoint2 fromArrow, GeoPoint2 toLanding)
            {
                if ((toLanding - fromArrow).Length <= c.Session.Tolerance.EqualPoint)
                {
                    return null;
                }

                DxfMLeaderStyle previewed = Style();
                DxfMLeader made = CadMLeaderStyleEditor.MakeLanded(
                    previewed,
                    scale,
                    P3(fromArrow, elevation),
                    P3(toLanding, elevation),
                    none ? null : " ",
                    c.Database
                );

                if (leaderTypeSet)
                {
                    made.LeaderLineType = leaderType;
                }

                if (useLandingSet)
                {
                    made.EnableLanding = useLanding;
                    made.EnableDogleg = useLanding;
                }

                if (landingDistSet && useLanding)
                {
                    made.DoglegLength = landingDist;
                }

                return Current(c, made);
            }

            // Collects backward vertices from a landing/content point to the arrowhead (used by Landing first and Content first).
            IEnumerable<CadPrompt> CollectBackwardVertices(
                GeoPoint2 initialBase,
                Func<GeoPoint2, GeoPoint2> resolveLanding,
                List<GeoPoint2> collected,
                Action<GeoPoint2> acceptLanding
            )
            {
                if (maxPoints == 0)
                {
                    GeoPoint2 prev = initialBase;
                    bool landingResolved = false;

                    while (true)
                    {
                        yield return CadPrompt
                            .ForPoint(CadTexts.Get("cmd.common.specify-next-point"), prev, new[] { "End" }, "End")
                            .Refusing(CadTexts.Get("error.draw.invalid-input"));

                        if (c.Input.IsPoint)
                        {
                            GeoPoint2 picked = c.Input.Point;

                            if (!landingResolved)
                            {
                                acceptLanding(resolveLanding(picked));
                                landingResolved = true;
                            }

                            collected.Add(picked);
                            prev = picked;
                            continue;
                        }

                        if ((c.Input.Is("End") || c.Input.IsNone) && collected.Count >= 1)
                        {
                            yield break;
                        }

                        collected.Clear();
                        yield break;
                    }
                }

                int totalPicks = maxPoints - 1;
                GeoPoint2 currentBase = initialBase;

                for (int pick = 1; pick <= totalPicks; pick++)
                {
                    int remaining = totalPicks - pick;
                    double step = SegmentStepFromArrow(remaining);
                    string promptText =
                        remaining == 0
                            ? CadTexts.Get("cmd.draw.specify-leader-arrowhead-location")
                            : CadTexts.Get("cmd.common.specify-next-point");
                    CadPrompt prompt = CadPrompt
                        .ForPoint(promptText, currentBase)
                        .Refusing(CadTexts.Get("error.draw.invalid-input"));

                    if (pick == 1)
                    {
                        prompt = prompt.Previewing(CadPreview.MakingOne(c, input =>
                            {
                                GeoPoint2 previewLanding = resolveLanding(input.Point);
                                return PreviewMLeader(Held(previewLanding, input.Point, step), previewLanding);
                            }));
                    }

                    yield return prompt;

                    if (!c.Input.IsPoint)
                    {
                        collected.Clear();
                        yield break;
                    }

                    if (pick == 1)
                    {
                        GeoPoint2 resolved = resolveLanding(c.Input.Point);
                        acceptLanding(resolved);
                        currentBase = resolved;
                    }

                    GeoPoint2 constrained = Held(currentBase, c.Input.Point, step);
                    collected.Add(constrained);
                    currentBase = constrained;
                }
            }

            if (order == 0)
            {
                // Arrowhead first.
                arrow = firstPicked;
                vertices.Add(arrow);

                if (maxPoints == 0)
                {
                    while (true)
                    {
                        GeoPoint2 prev = vertices[vertices.Count - 1];
                        yield return CadPrompt
                            .ForPoint(CadTexts.Get("cmd.common.specify-next-point"), prev, new[] { "End" }, "End")
                            .Refusing(CadTexts.Get("error.draw.invalid-input"));

                        if (c.Input.IsPoint)
                        {
                            // Maxpoints = 0 disables angle constraints in AutoCAD 2021 (probe3b AH_STR_M0_F45_S30).
                            vertices.Add(c.Input.Point);
                            continue;
                        }

                        if ((c.Input.Is("End") || c.Input.IsNone) && vertices.Count >= 2)
                        {
                            break;
                        }

                        yield break;
                    }

                    landing = vertices[vertices.Count - 1];
                }
                else
                {
                    while (vertices.Count < maxPoints - 1)
                    {
                        GeoPoint2 prev = vertices[vertices.Count - 1];
                        double step = SegmentStepFromArrow(vertices.Count - 1);
                        yield return CadPrompt
                            .ForPoint(CadTexts.Get("cmd.common.specify-next-point"), prev)
                            .Refusing(CadTexts.Get("error.draw.invalid-input"));

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }

                        vertices.Add(Held(prev, c.Input.Point, step));
                    }

                    GeoPoint2 lastPt = vertices[vertices.Count - 1];
                    double finalStep = SegmentStepFromArrow(vertices.Count - 1);
                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.draw.specify-leader-landing-location"), lastPt)
                        .Refusing(CadTexts.Get("error.draw.invalid-input"))
                        .Previewing(
                            CadPreview.MakingOne(c, input =>
                                PreviewMLeader(arrow, Held(lastPt, input.Point, finalStep))
                            )
                        );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    landing = Held(lastPt, c.Input.Point, finalStep);
                    vertices.Add(landing);
                }

                if (block != null && c.Database.BlockTable.Has(block))
                {
                    foreach (CadPrompt prompt in AttributeValues(c, c.Database.BlockTable[block], values))
                    {
                        yield return prompt;
                    }
                }
                else if (!none)
                {
                    foreach (
                        CadPrompt prompt in AskMLeaderWords(
                            c,
                            defaultText,
                            MLeaderWordsEdit(Style(), scale, landing, 0.0),
                            w => words = w
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (words == null)
                    {
                        yield break;
                    }
                }
            }
            else if (order == 1)
            {
                // Landing first.
                landing = firstPicked;
                var backward = new List<GeoPoint2>();

                foreach (CadPrompt prompt in CollectBackwardVertices(landing, _ => landing, backward, l => landing = l))
                {
                    yield return prompt;
                }

                if (backward.Count == 0)
                {
                    yield break;
                }

                for (int i = backward.Count - 1; i >= 0; i--)
                {
                    vertices.Add(backward[i]);
                }

                vertices.Add(landing);
                arrow = vertices[0];

                if (block != null && c.Database.BlockTable.Has(block))
                {
                    foreach (CadPrompt prompt in AttributeValues(c, c.Database.BlockTable[block], values))
                    {
                        yield return prompt;
                    }
                }
                else if (!none)
                {
                    foreach (
                        CadPrompt prompt in AskMLeaderWords(
                            c,
                            defaultText,
                            MLeaderWordsEdit(Style(), scale, landing, 0.0),
                            w => words = w
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (words == null)
                    {
                        yield break;
                    }
                }
            }
            else
            {
                // Content first (also used when Leader type is None and content is Mtext or Block).
                DxfMLeaderStyle activeStyle = Style();
                bool effectiveDogleg = useLandingSet ? useLanding : activeStyle.EnableDogleg;
                double effectiveDoglegLen = landingDistSet ? landingDist : activeStyle.DoglegLength;

                if (block != null && c.Database.BlockTable.Has(block))
                {
                    blockInsertion = firstPicked;

                    foreach (CadPrompt prompt in AttributeValues(c, c.Database.BlockTable[block], values))
                    {
                        yield return prompt;
                    }

                    if (leaderType == DxfLeaderType.InVisibleLeader)
                    {
                        arrow = firstPicked;
                        landing = firstPicked;
                    }
                    else
                    {
                        DxfBlockTableRecord blockRecord = c.Database.BlockTable[block];
                        var backward = new List<GeoPoint2>();

                        foreach (
                            CadPrompt prompt in CollectBackwardVertices(
                                firstPicked,
                                picked =>
                                    BlockContentLanding(
                                        blockRecord,
                                        activeStyle,
                                        scale,
                                        effectiveDogleg,
                                        effectiveDoglegLen,
                                        firstPicked,
                                        picked
                                    ),
                                backward,
                                l => landing = l
                            )
                        )
                        {
                            yield return prompt;
                        }

                        if (backward.Count == 0)
                        {
                            yield break;
                        }

                        for (int i = backward.Count - 1; i >= 0; i--)
                        {
                            vertices.Add(backward[i]);
                        }

                        vertices.Add(landing);
                        arrow = vertices[0];
                    }
                }
                else
                {
                    double boxLeft;
                    double boxRight;
                    double boxTop;

                    if (!string.IsNullOrEmpty(defaultText) && !overwriteDefaultInContentFirst)
                    {
                        boxLeft = firstPicked.X;
                        boxRight = firstPicked.X;
                        boxTop = firstPicked.Y;
                        words = defaultText;
                    }
                    else
                    {
                        yield return CadPrompt
                            .ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), firstPicked)
                            .Refusing(CadTexts.Get("cmd.common.point-or-option"));

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }

                        GeoPoint2 opposite = c.Input.Point;
                        boxLeft = Math.Min(firstPicked.X, opposite.X);
                        boxRight = Math.Max(firstPicked.X, opposite.X);
                        boxTop = Math.Max(firstPicked.Y, opposite.Y);
                        textWidth = Math.Abs(opposite.X - firstPicked.X);

                        yield return CadPrompt.ForInPlaceEdit(
                            CadTexts.Get("cmd.draw.enter-text"),
                            MLeaderWordsEdit(activeStyle, scale, new GeoPoint2(boxLeft, boxTop), boxRight - boxLeft)
                        );

                        if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Length == 0)
                        {
                            yield break;
                        }

                        words = c.Input.Text;
                    }

                    double back = (activeStyle.LandingGap + (effectiveDogleg ? effectiveDoglegLen : 0.0)) * scale;
                    double scaledHeight = activeStyle.TextHeight * scale;
                    string textStyleName = activeStyle.TextStyle != null ? activeStyle.TextStyle.Name : "Standard";
                    CadMLeaderStyleEditor.MeasureMLeaderWords(
                        c.Database,
                        textStyleName,
                        words,
                        scaledHeight,
                        out double measuredWidth,
                        out double measuredTall,
                        out double depth
                    );
                    double actualWidth =
                        measuredWidth > 0.0
                            ? (
                                textWidth.HasValue && textWidth.Value > 0.0
                                    ? Math.Min(measuredWidth, textWidth.Value)
                                    : measuredWidth
                            )
                            : (textWidth ?? 0.0);
                    double leftBelow = CadMLeaderStyleEditor.TextAttachmentBelow(
                        activeStyle.GetTextAttachmentType(DxfLeaderDirectionType.LeftLeader),
                        words,
                        scaledHeight,
                        1.0,
                        depth,
                        measuredTall
                    );
                    double rightBelow = CadMLeaderStyleEditor.TextAttachmentBelow(
                        activeStyle.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader),
                        words,
                        scaledHeight,
                        1.0,
                        depth,
                        measuredTall
                    );
                    double midX = actualWidth > 0.0 ? boxLeft + (actualWidth / 2.0) : (boxLeft + boxRight) / 2.0;
                    double equalPoint = c.Session.Tolerance.EqualPoint;

                    GeoPoint2 MTextContentLanding(GeoPoint2 picked)
                    {
                        double side = picked.X <= midX + equalPoint ? 1.0 : -1.0;
                        return side > 0.0
                            ? new GeoPoint2(boxLeft - back, boxTop - leftBelow)
                            : new GeoPoint2(boxLeft + actualWidth + back, boxTop - rightBelow);
                    }

                    if (leaderType == DxfLeaderType.InVisibleLeader)
                    {
                        landing = new GeoPoint2(boxLeft - back, boxTop - leftBelow);
                        arrow = landing;
                    }
                    else
                    {
                        var anchor = new GeoPoint2(midX, boxTop - leftBelow);
                        var backward = new List<GeoPoint2>();

                        foreach (
                            CadPrompt prompt in CollectBackwardVertices(anchor, MTextContentLanding, backward, l =>
                                landing = l
                            )
                        )
                        {
                            yield return prompt;
                        }

                        if (backward.Count == 0)
                        {
                            yield break;
                        }

                        for (int i = backward.Count - 1; i >= 0; i--)
                        {
                            vertices.Add(backward[i]);
                        }

                        vertices.Add(landing);
                        arrow = vertices[0];
                    }
                }
            }

            // A drawing that can hold multileaders is given Standard once the multileader is ready to be made, so that Esc at any
            // prompt leaves no undo step with a style nobody asked for.
            if (!HasMLeaderStyle(c.Database))
            {
                c.Document.EnsureNamedObjectsDictionary();
                CadEditRecord madeStandard = CadMLeaderStyleEditor.NewStandardRecord();
                c.Apply(new[] { madeStandard }, s => CadMLeaderStyleEditor.MakeStandard(s, madeStandard));
            }

            string name = CadMLeaderStyleEditor.Current(c.Database);
            GeoPoint3 arrow3 = P3(arrow, elevation);
            GeoPoint3 landing3 = P3(landing, elevation);

            // Drawn in the current multileader style (CMLEADERSTYLE, else Standard): its text height, landing, arrows and the
            // rest of its values, as AutoCAD's MLEADER draws one. A scale other than the style's is the multileader's own (its
            // bit 24), as AutoCAD 2021 writes MLEADERSCALE 2 in a style of scale 5.
            c.Apply(null, s =>
            {
                DxfMLeaderStyle found = CadMLeaderStyleEditor.Find(s.Database, name);
                GeoPoint3? sideReference =
                    vertices.Count > 2 ? P3(vertices[vertices.Count - 2], elevation) : (GeoPoint3?)null;
                DxfMLeader made = BuildMLeader(
                    s,
                    c.Space,
                    found,
                    scale,
                    arrow3,
                    landing3,
                    none ? null : words,
                    values,
                    annotative,
                    contentTypeSet ? contentType : (DxfContentType?)null,
                    block,
                    blockInsertion.HasValue ? P3(blockInsertion.Value, elevation) : (GeoPoint3?)null,
                    leaderTypeSet ? leaderType : (DxfLeaderType?)null,
                    useLandingSet ? useLanding : (bool?)null,
                    landingDistSet && useLanding ? landingDist : (double?)null,
                    sideReference,
                    c.Session.Tolerance
                );

                if (textWidth.HasValue && textWidth.Value > 0.0 && made.MText != null)
                {
                    DxfMText mtext = made.MText;
                    mtext.Width = textWidth.Value;
                    made.MText = mtext;
                }

                if (vertices.Count > 2 && made.LeaderLineCount > 0)
                {
                    int lineIndex = 0;
                    int existingCount = made.VerticesCount(lineIndex);

                    if (existingCount >= 2)
                    {
                        for (int i = 1; i < vertices.Count - 1; i++)
                        {
                            made.AddFirstVertex(lineIndex, arrow3);
                        }

                        for (int i = 0; i < vertices.Count - 1; i++)
                        {
                            made.SetVertex(lineIndex, i, P3(vertices[i], elevation));
                        }
                    }
                }
            });
        }

        /// <summary>
        /// Derives the leader landing point for a block placed at <paramref name="insertion"/> in MLEADER's Content-first
        /// mode (matching AutoCAD 2021's <c>mleader-r2.txt</c>: a radius-2 circle block at (20, 10) with arrow (0, 0) and
        /// dogleg 0.36 lands at (17.64, 10)).
        /// </summary>
        private static GeoPoint2 BlockContentLanding(
            DxfBlockTableRecord block,
            DxfMLeaderStyle style,
            double scale,
            bool useDogleg,
            double doglegLength,
            GeoPoint2 insertion,
            GeoPoint2 arrow
        )
        {
            double side = insertion.X >= arrow.X ? 1.0 : -1.0;
            double dogleg = useDogleg ? doglegLength * scale : 0.0;

            if (style.BlockConnectionType == DxfBlockConnectionType.ConnectBase)
            {
                return new GeoPoint2(insertion.X - side * dogleg, insertion.Y);
            }

            double blockScale = style.BlockScale.X * scale;
            double minX = 0.0;
            double maxX = 0.0;
            double minY = 0.0;
            double maxY = 0.0;
            bool boxed = false;

            foreach (DxfEntity entity in block)
            {
                if (entity is DxfAttributeDefinition)
                {
                    continue;
                }

                GeoAabb3 box;

                try
                {
                    box = entity.GeometricExtents;
                }
                catch (InvalidOperationException)
                {
                    continue;
                }

                minX = boxed ? Math.Min(minX, box.Min.X) : box.Min.X;
                maxX = boxed ? Math.Max(maxX, box.Max.X) : box.Max.X;
                minY = boxed ? Math.Min(minY, box.Min.Y) : box.Min.Y;
                maxY = boxed ? Math.Max(maxY, box.Max.Y) : box.Max.Y;
                boxed = true;
            }

            double meet = side > 0.0 ? minX : maxX;
            return new GeoPoint2(
                insertion.X - side * dogleg + blockScale * meet,
                insertion.Y + blockScale * (minY + maxY) / 2.0
            );
        }

        /// <summary>
        /// Resolves the drawing scale and annotative state for a new multileader in <paramref name="style"/>:
        /// <paramref name="explicitScale"/> where given, else <see cref="CadMLeaderStyleEditor.ScaleOf"/> when
        /// <paramref name="useStyleScale"/> is set (falling back to the viewport scale or 1), else
        /// <see cref="CadMLeaderStyleEditor.NewScale"/>; an annotative style draws at the annotation scale of
        /// <paramref name="isModel"/> (probe GHAN4: 40 of 50 at 1:50).
        /// </summary>
        internal static double MLeaderScale(
            DxfDatabase database,
            DxfMLeaderStyle style,
            DxfViewport through,
            bool isModel,
            out bool annotative,
            double? explicitScale = null,
            bool useStyleScale = false
        )
        {
            double scale;

            if (explicitScale.HasValue)
            {
                scale = explicitScale.Value;
            }
            else if (useStyleScale)
            {
                double styleScale = CadMLeaderStyleEditor.ScaleOf(style);

                if (styleScale > 0.0 && !double.IsInfinity(styleScale))
                {
                    scale = styleScale;
                }
                else
                {
                    double paper = through?.CustomScale ?? 0.0;
                    scale =
                        style.Annotative != DxfAnnotativeStates.True && paper > 0.0 && !double.IsInfinity(1.0 / paper)
                            ? 1.0 / paper
                            : 1.0;
                }
            }
            else
            {
                scale = CadMLeaderStyleEditor.NewScale(database, style, through);
            }

            DxfAnnotationScale annotation =
                style.Annotative == DxfAnnotativeStates.True ? CurrentScale(database, isModel) : null;
            annotative = annotation != null;

            if (annotation != null && 1.0 / annotation.Scale > 0.0 && !double.IsInfinity(1.0 / annotation.Scale))
            {
                scale = 1.0 / annotation.Scale;
            }

            return scale;
        }

        /// <summary>
        /// Builds and appends a multileader in <paramref name="space"/> using <paramref name="found"/>, setting block content,
        /// attribute references, scale override, landed words, block matrix and annotative state as <c>MLEADER</c> does,
        /// keeping the value of the <c>CMLEADERSTYLE</c> variable without creating <c>Standard</c> (an unset variable can leave an
        /// empty <c>AcDbVariableDictionary</c> and its <c>DICTIONARYVAR</c> class, which AutoCAD drawings carry anyway). Used by
        /// both <c>MLEADER</c> and <see cref="CadMake"/> <c>add_mleader</c>.
        /// </summary>
        internal static DxfMLeader BuildMLeader(
            CadEditScope scope,
            CadSpace space,
            DxfMLeaderStyle found,
            double scale,
            GeoPoint3 arrow,
            GeoPoint3 landing,
            string text,
            IReadOnlyList<string> attributeValues,
            bool annotative,
            DxfContentType? contentOverride = null,
            string blockOverride = null,
            GeoPoint3? blockInsertionOverride = null,
            DxfLeaderType? leaderTypeOverride = null,
            bool? useLandingOverride = null,
            double? landingDistOverride = null,
            GeoPoint3? sideReference = null,
            Tolerance? tolerance = null
        )
        {
            DxfContentType effectiveContent = contentOverride ?? found.ContentType;
            bool none = effectiveContent == DxfContentType.NoneContent;
            string blockName =
                effectiveContent == DxfContentType.BlockContent
                    ? (blockOverride ?? (found.Block != null ? found.Block.Name : null))
                    : null;
            string words = !none && blockName == null ? text : null;
            DxfMLeader mleader = CadMLeaderStyleEditor.Make(found, scale, arrow, landing, words);
            CurrentIn(scope.Database, mleader);

            string effectiveStyle;

            try
            {
                effectiveStyle = scope.Database.MLeaderstyle;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                effectiveStyle = null;
            }

            bool swapStyle = !string.Equals(effectiveStyle, found.Name, StringComparison.OrdinalIgnoreCase);
            string storedStyle = swapStyle ? scope.Database.Variable("CMLEADERSTYLE") : null;

            if (swapStyle)
            {
                scope.Database.MLeaderstyle = found.Name;
            }

            try
            {
                scope.Append(space, mleader);
            }
            finally
            {
                if (swapStyle)
                {
                    if (storedStyle != null)
                    {
                        scope.Database.SetVariable("CMLEADERSTYLE", storedStyle);
                    }
                    else
                    {
                        DxfDBDictionary named = scope.Database.NamedObjectsDictionary;

                        if (
                            named != null
                            && named.Contains("AcDbVariableDictionary")
                            && named["AcDbVariableDictionary"] is DxfDBDictionary vars
                            && vars.Contains("CMLEADERSTYLE")
                        )
                        {
                            vars.Remove("CMLEADERSTYLE");
                        }
                    }
                }
            }

            mleader.MLeaderStyle = found.Name;

            // The block taken first, so that the style gives it its scale, colour and connection, then placed past the
            // landing and given its leader and the values of its attributes.
            DxfBlockTableRecord record =
                blockName != null && scope.Database.BlockTable.Has(blockName)
                    ? scope.Database.BlockTable[blockName]
                    : null;

            if (record != null)
            {
                mleader.BlockContent = record;
            }

            mleader.SetFromStyle();

            if (leaderTypeOverride.HasValue)
            {
                mleader.LeaderLineType = leaderTypeOverride.Value;
            }

            if (useLandingOverride.HasValue)
            {
                mleader.EnableLanding = useLandingOverride.Value;
                mleader.EnableDogleg = useLandingOverride.Value;
            }

            if (landingDistOverride.HasValue)
            {
                mleader.DoglegLength = landingDistOverride.Value;
            }

            if (record != null)
            {
                // Drop any leader added by Make when a non-block style is overridden to Block so PlaceBlock sets
                // BlockPosition with zero leaders (avoiding BlockPosition's delta-shift on an existing landing).
                while (mleader.LeaderCount > 0)
                {
                    mleader.RemoveLeader(0);
                }

                mleader.ContentType = DxfContentType.BlockContent;
                mleader.BlockContent = record;

                if (mleader.LeaderLineType == DxfLeaderType.InVisibleLeader)
                {
                    mleader.BlockPosition = blockInsertionOverride ?? landing;
                }
                else
                {
                    CadMLeaderStyleEditor.PlaceBlock(mleader, record, arrow, landing);
                }

                List<DxfAttributeDefinition> definitions = Definitions(record);

                for (int i = 0; i < definitions.Count; i++)
                {
                    string value =
                        attributeValues != null && i < attributeValues.Count
                            ? attributeValues[i]
                            : definitions[i].TextString;
                    mleader.SetBlockAttribute(
                        definitions[i],
                        new DxfAttributeReference { Tag = definitions[i].Tag, TextString = value }
                    );
                }
            }

            if (none)
            {
                mleader.ContentType = DxfContentType.NoneContent;
            }

            if (Math.Abs(scale - found.Scale) > 1E-9)
            {
                mleader.Scale = scale;
            }

            // The words, at their scale, landed where the second point says, measured by the drawing's fonts.
            if (words != null)
            {
                CadMLeaderStyleEditor.LandWords(
                    mleader,
                    arrow,
                    landing,
                    scope.Database,
                    found,
                    sideReference,
                    tolerance
                );
                mleader.AsTheCommandMakesIt(found.Scale, annotative);
            }

            // Leader type None carries no leader root in AutoCAD 2021 (mleader-r2.txt has no 302 LEADER{).
            if (mleader.LeaderLineType == DxfLeaderType.InVisibleLeader)
            {
                while (mleader.LeaderCount > 0)
                {
                    mleader.RemoveLeader(0);
                }
            }

            // A block's matrix holds the scale and the place it stands at, as AutoCAD 2021's MLEADER writes it.
            if (record != null)
            {
                mleader.WriteBlockMatrix();
            }

            if (annotative)
            {
                mleader.Annotative = DxfAnnotativeStates.True;
            }

            return mleader;
        }

        /// <summary>MLEADERSTYLE (MLS): the window's Multileader Style Manager; with no window, the current style said.</summary>
        private static IEnumerable<CadPrompt> MLeaderStyleDialog(CadCommandContext c)
        {
            if (!c.Session.Request("MLEADERSTYLE", c.Document))
            {
                c.Write(
                    CadTexts.Format(
                        "cmd.draw.current-multileader-style-the-multileader-style",
                        CadMLeaderStyleEditor.Current(c.Database)
                    )
                );
            }

            yield break;
        }

        private static readonly string[] MViewOptions =
        {
            "ON",
            "OFF",
            "Fit",
            "Shadeplot",
            "Lock",
            "NEw",
            "NAmed",
            "Object",
            "Polygonal",
            "Restore",
            "LAyer",
            "2",
            "3",
            "4",
        };

        private static readonly string[] MViewShadePlotOptions =
        {
            "As Displayed", // not translated: a keyword
            "Wireframe",
            "Hidden",
            "Visual styles", // not translated: a keyword
            "Rendered",
        };

        private static readonly string[] MViewVisualStyleOptions =
        {
            "Wireframe",
            "Hidden",
            "Realistic",
            "Conceptual",
            "Shaded",
            "shaded with Edges", // not translated: a keyword
            "shades of Grey", // not translated: a keyword
            "SKetchy",
            "X-ray",
            "Other",
        };

        /// <summary>AutoCAD 2021's 9 built-in 3D visual styles: canonical name, group 70 type code and the 28 head properties.</summary>
        private static readonly (string Name, int TypeCode, string Head)[] MViewBuiltInVisualStyles =
        {
            ("Conceptual", 9, "3 2 0 0 0.6 30.0 7,16777215 2 2 7 257 1 1 179.0 8 7 1.0 1 6 2 7 3 0 0 0 1 0.0 0"),
            ("Hidden", 6, "1 2 2 0 0.6 30.0 7,16777215 2 2 7 257 2 1 40.0 0 257 1.0 1 6 2 7 3 0 0 0 1 0.0 0"),
            ("Realistic", 8, "2 3 0 2 0.6 30.0 7,16777215 0 0 7 257 1 1 1.0 8 257 1.0 1 6 2 7 3 0 0 0 13 0.0 0"),
            ("Shaded", 27, "2 2 1 2 0.6 30.0 7,16777215 0 4 7 257 1 1 1.0 8 257 1.0 1 6 2 8,7895160 3 0 0 0 5 0.0 0"),
            (
                "Shaded with edges", // not translated: a keyword
                26,
                "2 2 1 2 0.6 30.0 7,16777215 1 2 7 257 2 1 1.0 8 257 1.0 1 6 2 7 3 0 0 0 5 0.0 0"
            ),
            ("Shades of Gray", 23, "2 2 3 0 0.6 30.0 7,16777215 2 2 7 7 1 1 40.0 8 7 1.0 1 6 2 7 3 0 0 0 1 0.0 0"), // not translated: the name of a visual style of the drawing
            ("Sketchy", 24, "1 2 2 0 0.6 30.0 7,16777215 2 2 7 7 1 1 40.0 11 7 1.0 1 6 2 7 6 0 0 0 1 0.0 0"),
            ("Wireframe", 5, "0 2 0 0 0.6 30.0 7,16777215 1 4 7 257 1 1 1.0 0 257 1.0 1 6 2 7 3 0 0 0 1 0.0 0"),
            ("X-Ray", 25, "2 2 1 1 0.5 30.0 7,16777215 1 0 7 257 1 1 1.0 8 7 1.0 1 6 2 7 3 0 0 0 13 0.0 0"),
        };

        /// <summary>A viewport to create on the current layout: its paper frame and optional explicit model view.</summary>
        private readonly struct MViewSpec
        {
            public MViewSpec(
                DisplayBox frame,
                GeoPoint2? viewCenter = null,
                double? viewHeight = null,
                DxfViewTableRecord turned = null,
                bool locked = false
            )
            {
                Turned = turned;
                Locked = locked;
                Frame = frame;
                ViewCenter = viewCenter;
                ViewHeight = viewHeight;
            }

            public DisplayBox Frame { get; }

            public GeoPoint2? ViewCenter { get; }

            public double? ViewHeight { get; }

            // The named view whose target and twist the viewport takes, as AutoCAD gives them to one it restores a view in.
            public DxfViewTableRecord Turned { get; }

            // Whether the viewport comes with its display locked, as AutoCAD's MVIEW NEw and NAmed make theirs.
            public bool Locked { get; }
        }

        /// <summary>
        /// MVIEW: creates and configures layout viewports in the layout shown (two corners, Fit, Object, Polygonal, 2/3/4,
        /// Restore, NEw, NAmed, ON/OFF, Lock, Shadeplot and LAyer); worked through a viewport (MSPACE) it asks on the paper,
        /// as <see cref="OnThePaper"/> says. Refused on the Model tab.
        /// </summary>
        private static IEnumerable<CadPrompt> MView(CadCommandContext c) => OnThePaper(c, MViewOnPaper(c));

        private static IEnumerable<CadPrompt> MViewOnPaper(CadCommandContext c)
        {
            if (c.Document.CurrentSpace.IsModel)
            {
                c.Write(CadTexts.Get("cmd.common.not-in-model-tab"));
                yield break;
            }

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.draw.specify-corner-of-viewport"),
                    null,
                    MViewOptions,
                    "Fit"
                );

                if (c.Input.IsPoint)
                {
                    GeoPoint2 a = c.Input.Point;
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), a);

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 b = c.Input.Point;
                    var frame = new DisplayBox(
                        Math.Min(a.X, b.X),
                        Math.Min(a.Y, b.Y),
                        Math.Max(a.X, b.X),
                        Math.Max(a.Y, b.Y)
                    );
                    CreateMViewViewports(c, new[] { new MViewSpec(frame) });
                    yield break;
                }

                if (c.Input.Is("Fit"))
                {
                    CreateMViewViewports(c, new[] { new MViewSpec(c.Space.PrintableBounds) });
                    yield break;
                }

                if (c.Input.Is("Object"))
                {
                    // A closed polyline, circle, ellipse, spline or region becomes the viewport: its frame the box of the object, the
                    // object its border, as AutoCAD 2021's MVIEW Object makes one.
                    DxfEntity picked = null;
                    GeoAabb3 box = default;

                    while (picked == null)
                    {
                        yield return CadPrompt.ForEntity(CadTexts.Get("cmd.draw.select-object-to-clip-viewport"));

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        DxfEntity candidate = c.Document.FindEntity(c.Input.Handles[0]);
                        string why =
                            candidate == null
                                ? CadTexts.Get("cmd.draw.invalid-viewport-clip-object")
                                : CadViewportClips.WhyNotMakeViewport(candidate, c.Space, out box);

                        if (why != null)
                        {
                            c.Write(why);
                            continue;
                        }

                        picked = candidate;
                    }

                    var frame = new DisplayBox(box.Min.X, box.Min.Y, box.Max.X, box.Max.Y);
                    CreateMViewViewports(c, new[] { new MViewSpec(frame) }, clipHandle: picked.Handle);
                    yield break;
                }

                if (c.Input.Is("Polygonal"))
                {
                    // The points of a polygon as PLINE asks them, as VPCLIP's Polygonal does: a closed polyline of them becomes the
                    // viewport's border and its frame the box of it. AutoCAD 2021 made the polyline before the viewport.
                    var points = new List<GeoPoint2>();
                    var bulges = new List<double>();

                    foreach (CadPrompt prompt in ClipPolygon(c, points, bulges))
                    {
                        yield return prompt;
                    }

                    if (points.Count < 3)
                    {
                        yield break;
                    }

                    var polygonal = new DxfPolyline();

                    for (int i = 0; i < points.Count; i++)
                    {
                        polygonal.AddVertexAt(i, points[i], bulges[i], 0.0, 0.0);
                    }

                    polygonal.Closed = true;

                    if (!DxfViewport.CanClip(polygonal, out GeoAabb3 box))
                    {
                        c.Write(CadTexts.Get("cmd.draw.clip-object-must-be-closed"));
                        yield break;
                    }

                    var frame = new DisplayBox(box.Min.X, box.Min.Y, box.Max.X, box.Max.Y);
                    CreateMViewViewports(c, new[] { new MViewSpec(frame) }, polygonal: polygonal);
                    yield break;
                }

                if (c.Input.Is("ON") || c.Input.Is("OFF"))
                {
                    bool turnOn = c.Input.Is("ON");
                    var handles = new List<string>();

                    foreach (CadPrompt prompt in SelectMViewTargets(c, handles))
                    {
                        yield return prompt;
                    }

                    if (handles.Count > 0)
                    {
                        c.OpenUndoStep();
                        Said(
                            c,
                            CadPropertyEditor.Set(
                                c.Document,
                                handles,
                                "On", // not translated: the property's name, which the editor is asked by
                                turnOn ? "Yes" : "No"
                            )
                        );
                    }

                    yield break;
                }

                if (c.Input.Is("Lock"))
                {
                    bool lockOn;

                    while (true)
                    {
                        yield return CadPrompt.ForKeyword(
                            CadTexts.Get("cmd.draw.viewport-view-locking"),
                            new[] { "ON", "OFF" }
                        );

                        if (c.Input.Is("ON") || c.Input.Is("OFF"))
                        {
                            lockOn = c.Input.Is("ON");
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.common.invalid-option"));
                    }

                    var handles = new List<string>();

                    foreach (CadPrompt prompt in SelectMViewTargets(c, handles))
                    {
                        yield return prompt;
                    }

                    if (handles.Count > 0)
                    {
                        c.OpenUndoStep();
                        Said(
                            c,
                            CadPropertyEditor.Set(
                                c.Document,
                                handles,
                                "Display locked", // not translated: the property's name, which the editor is asked by
                                lockOn ? "Yes" : "No"
                            )
                        );
                    }

                    yield break;
                }

                if (c.Input.Is("Shadeplot"))
                {
                    foreach (CadPrompt prompt in MViewShadePlot(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (c.Input.Is("LAyer"))
                {
                    bool reset;

                    while (true)
                    {
                        yield return CadPrompt
                            .ForKeyword(
                                CadTexts.Get("cmd.draw.reset-viewport-layer-property-overrides-back"),
                                new[] { "Yes", "No" }
                            )
                            .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

                        if (c.Input.Is("Yes") || c.Input.Is("No"))
                        {
                            reset = c.Input.Is("Yes");
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.common.yes-or-no"));
                    }

                    if (!reset)
                    {
                        // AutoCAD 2021 returns to the main MVIEW prompt when LAyer is answered No.
                        continue;
                    }

                    var handles = new List<string>();

                    foreach (CadPrompt prompt in SelectMViewTargets(c, handles))
                    {
                        yield return prompt;
                    }

                    if (handles.Count > 0)
                    {
                        c.OpenUndoStep();
                        var allLayers = new List<string>();

                        foreach (DxfLayerTableRecord layer in c.Database.LayerTable)
                        {
                            if (!layer.IsErased)
                            {
                                allLayers.Add(layer.Name);
                            }
                        }

                        foreach (string handle in handles)
                        {
                            CadViewportLayerEditor.RemoveOverrides(c.Document, allLayers, handle, c.Command.Name);
                        }
                    }

                    yield break;
                }

                if (c.Input.Is("2") || c.Input.Is("3") || c.Input.Is("4"))
                {
                    int count = int.Parse(c.Input.Text, CultureInfo.InvariantCulture);

                    foreach (CadPrompt prompt in MViewMultiple(c, count))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (c.Input.Is("Restore"))
                {
                    foreach (CadPrompt prompt in MViewRestore(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (c.Input.Is("NEw"))
                {
                    foreach (CadPrompt prompt in MViewNew(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (c.Input.Is("NAmed"))
                {
                    foreach (CadPrompt prompt in MViewNamed(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                yield break;
            }
        }

        private static IEnumerable<CadPrompt> SelectMViewTargets(CadCommandContext c, List<string> handles)
        {
            yield return CadPrompt.ForSelection();

            if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles == null)
            {
                yield break;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in c.Input.Handles)
            {
                if (
                    c.Document.FindEntity(handle) is DxfViewport viewport
                    && !viewport.IsErased
                    && viewport.Number != 1
                    && ReferenceEquals(c.Document.FindSpace(viewport.Handle), c.Space)
                    && seen.Add(viewport.Handle)
                )
                {
                    handles.Add(viewport.Handle);
                }
            }
        }

        private static IEnumerable<CadPrompt> MViewShadePlot(CadCommandContext c)
        {
            yield return CadPrompt
                .ForKeyword(CadTexts.Get("cmd.draw.shade-plot"), MViewShadePlotOptions, "As Displayed")
                .Abbreviating(new[] { "As Displayed" }, new[] { "A" }); // not translated: a keyword

            if (c.Input.Kind != CadInputKind.Keyword && !c.Input.IsNone)
            {
                yield break;
            }

            DxfShadePlotType shadePlot;
            string visualStyleName = null;

            if (c.Input.Is("Wireframe"))
            {
                shadePlot = DxfShadePlotType.Wireframe;
            }
            else if (c.Input.Is("Hidden"))
            {
                shadePlot = DxfShadePlotType.Hidden;
            }
            else if (c.Input.Is("Rendered"))
            {
                shadePlot = DxfShadePlotType.Rendered;
            }
            else if (c.Input.Is("Visual styles"))
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    MViewVisualStyleOptions,
                    "Realistic"
                );

                if (c.Input.Kind != CadInputKind.Keyword && !c.Input.IsNone)
                {
                    yield break;
                }

                string wanted = c.Input.IsNone ? "Realistic" : c.Input.Text;

                if (c.Input.Is("Other"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForKeywordOrText(
                            CadTexts.Get("cmd.draw.enter-a-visual-style-name-or"),
                            new[] { "?" },
                            null
                        );

                        if (c.Input.Is("?"))
                        {
                            foreach (string name in ListVisualStyleNames(c.Database))
                            {
                                c.Write("  \"" + name + "\"");
                            }

                            continue;
                        }

                        if (c.Input.IsNone)
                        {
                            continue;
                        }

                        string typed = Typed(c);

                        if (typed == null)
                        {
                            yield break;
                        }

                        if (CanResolveVisualStyle(c.Database, typed))
                        {
                            wanted = typed;
                            break;
                        }

                        c.Write(CadTexts.Format("cmd.draw.the-visual-style-does-not-exist", typed));
                    }
                }

                shadePlot = DxfShadePlotType.VisualStyle;
                visualStyleName = wanted;
            }
            else
            {
                shadePlot = DxfShadePlotType.AsDisplayed;
            }

            var handles = new List<string>();

            foreach (CadPrompt prompt in SelectMViewTargets(c, handles))
            {
                yield return prompt;
            }

            if (handles.Count == 0)
            {
                yield break;
            }

            if (visualStyleName == null)
            {
                c.OpenUndoStep();
                Said(
                    c,
                    CadPropertyEditor.Set(
                        c.Document,
                        handles,
                        "Shade plot", // not translated: the property's name, which the editor is asked by
                        CadProperties.ShadePlotText(shadePlot)
                    )
                );
                yield break;
            }

            if (!c.Database.File.Supports(1021))
            {
                c.Write(CadTexts.Get("cmd.draw.a-drawing-before-r2007-holds-no"));
                yield break;
            }

            foreach (string handle in handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity != null && CadLayerEditor.IsLocked(c.Database, entity.Layer))
                {
                    c.Write(
                        CadTexts.Line("cmd.draw.the-is-on-a-locked-layer", CadDocument.KindName(entity), entity.Handle)
                    );
                    yield break;
                }
            }

            string targetLabel = CadProperties.ShadePlotText(DxfShadePlotType.VisualStyle);
            var records = new List<CadEditRecord>(handles.Count);

            foreach (string handle in handles)
            {
                var viewport = (DxfViewport)c.Document.FindEntity(handle);
                records.Add(
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        handle,
                        "Shade plot", // not translated: the name of an edit, read by programs
                        CadProperties.ShadePlotText(viewport.ShadePlot),
                        targetLabel
                    )
                );
            }

            c.Apply(records, s =>
            {
                DxfDBObject style = EnsureVisualStyle(s.Database, visualStyleName);

                foreach (string handle in handles)
                {
                    var viewport = (DxfViewport)s.Document.FindEntity(handle);
                    viewport.SetShadePlot(DxfShadePlotType.VisualStyle, style);
                    viewport.HiddenLinesRemoved = false;
                }
            });
        }

        private static bool CanResolveVisualStyle(DxfDatabase database, string name) =>
            FindVisualStyle(database, name) != null || TryFindBuiltInVisualStyle(name, out _, out _, out _);

        private static bool TryFindBuiltInVisualStyle(
            string name,
            out string canonicalName,
            out int typeCode,
            out string head
        )
        {
            canonicalName = null;
            typeCode = 0;
            head = null;

            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            string candidate = name.Trim();

            if (string.Equals(candidate, "shades of Grey", StringComparison.OrdinalIgnoreCase))
            {
                candidate = "Shades of Gray"; // not translated: the name of a visual style of the drawing
            }

            foreach ((string styleName, int code, string props) in MViewBuiltInVisualStyles)
            {
                if (string.Equals(styleName, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    canonicalName = styleName;
                    typeCode = code;
                    head = props;
                    return true;
                }
            }

            return false;
        }

        private static IReadOnlyList<string> ListVisualStyleNames(DxfDatabase database)
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach ((string styleName, _, _) in MViewBuiltInVisualStyles)
            {
                names.Add(styleName);
            }

            DxfDBDictionary dict = database?.VisualStyleDictionary;

            if (dict != null)
            {
                foreach (DxfDBDictionaryEntry entry in dict)
                {
                    if (
                        !string.IsNullOrWhiteSpace(entry.Key)
                        && !string.Equals(entry.Key, "2dWireframe", StringComparison.OrdinalIgnoreCase)
                        && !IsInternalVisualStyle(entry.Value)
                    )
                    {
                        names.Add(entry.Key);
                    }
                }
            }

            return new List<string>(names);
        }

        private static bool IsInternalVisualStyle(DxfDBObject style)
        {
            if (style?.Item == null)
            {
                return false;
            }

            foreach (DxfTypedValue group in style.Item.Groups)
            {
                if (group.TypeCode == 291)
                {
                    return group.Value.Trim() == "1";
                }
            }

            return false;
        }

        private static DxfDBObject FindVisualStyle(DxfDatabase database, string name)
        {
            DxfDBDictionary dict = database?.VisualStyleDictionary;

            if (dict == null || string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string candidate = name.Trim();

            if (string.Equals(candidate, "shades of Grey", StringComparison.OrdinalIgnoreCase))
            {
                candidate = "Shades of Gray"; // not translated: the name of a visual style of the drawing
            }

            foreach (DxfDBDictionaryEntry entry in dict)
            {
                if (string.Equals(entry.Key, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.Value;
                }
            }

            if (string.Equals(candidate, "Wireframe", StringComparison.OrdinalIgnoreCase))
            {
                foreach (DxfDBDictionaryEntry entry in dict)
                {
                    if (
                        string.Equals(entry.Key, "3dWireframe", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(entry.Key, "2dWireframe", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return entry.Value;
                    }
                }
            }

            return null;
        }

        private static DxfDBObject EnsureVisualStyle(DxfDatabase database, string name)
        {
            DxfDBObject existing = FindVisualStyle(database, name);

            if (existing != null)
            {
                return existing;
            }

            if (!TryFindBuiltInVisualStyle(name, out string canonicalName, out int typeCode, out string head))
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.draw.the-visual-style-does-not-exist-2", name)
                );
            }

            if (database.VisualStyleDictionary == null)
            {
                database.NamedObjectsDictionary.SetAt("ACAD_VISUALSTYLE", new DxfDBDictionary());
            }

            DxfDBDictionary dict = database.VisualStyleDictionary;
            DxfFile file = dict.Item.File;
            DxfDatabase convertedDb = BuildVisualStyleViaLibrary(
                canonicalName,
                typeCode,
                head,
                DxfVersions.Number(file.CurrentVersion())
            );
            DxfDBObject source = convertedDb.VisualStyleDictionary.GetAt(canonicalName);
            file.AddClass("VISUALSTYLE", "AcDbVisualStyle", 4095);
            dict.Add(canonicalName, "VISUALSTYLE", b => CopySubclassGroups(source.Item, "AcDbVisualStyle", b.Group));
            file.CountClass("VISUALSTYLE");
            DxfDBObject created = dict.GetAt(canonicalName);

            if (source.ExtensionDictionary?.GetAt("ACAD_XREC_ROUNDTRIP") is DxfDBObject roundTrip)
            {
                created.CreateExtensionDictionary();
                created.ExtensionDictionary.Add("ACAD_XREC_ROUNDTRIP", "XRECORD", b =>
                    CopySubclassGroups(roundTrip.Item, "AcDbXrecord", b.Group)
                );
            }

            return created;
        }

        /// <summary>
        /// Builds a built-in visual style through GeometryHelper's own version converter: seeds the 28-property R2010
        /// head using <see cref="DwgObjectReader.VisualStyleCodes2010"/>, converts to R2013+ so GeometryHelper supplies
        /// its 30-property tail, and converts down to <paramref name="targetVersion"/> when older so GeometryHelper
        /// generates the version's exact form and <c>ACAD_XREC_ROUNDTRIP</c> record.
        /// </summary>
        private static DxfDatabase BuildVisualStyleViaLibrary(
            string canonicalName,
            int typeCode,
            string head,
            int targetVersion
        )
        {
            var seed = new DxfDatabase("AC1024");
            seed.NamedObjectsDictionary.SetAt("ACAD_VISUALSTYLE", new DxfDBDictionary());
            DxfDBDictionary seedDict = seed.VisualStyleDictionary;
            seedDict.Item.File.AddClass("VISUALSTYLE", "AcDbVisualStyle", 4095);
            int[] codes = DwgObjectReader.VisualStyleCodes2010;
            string kinds = DwgObjectReader.VisualStyleKinds;
            string[] tokens = head.Split(' ');
            seedDict.Add(canonicalName, "VISUALSTYLE", b =>
            {
                b.Group(100, "AcDbVisualStyle");
                b.Group(2, canonicalName);
                b.Group(70, typeCode.ToString(CultureInfo.InvariantCulture));
                b.Group(177, "2");
                b.Group(291, "0");

                for (int i = 0; i < codes.Length; i++)
                {
                    string value = tokens[i];
                    int code = codes[i];

                    if (kinds[i] == '6')
                    {
                        int comma = value.IndexOf(',');
                        b.Group(code, comma >= 0 ? value.Substring(0, comma) : value);

                        if (comma >= 0)
                        {
                            b.Group(code + 358, value.Substring(comma + 1));
                        }
                    }
                    else
                    {
                        b.Group(code, value);
                    }

                    b.Group(176, "1");
                }
            });
            seedDict.Item.File.CountClass("VISUALSTYLE");

            string dxf2010;
            using (var memory = new MemoryStream())
            {
                seed.SaveState(memory);
                dxf2010 = Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
            }

            string dxf2013 = DxfVersionConverter.Convert(dxf2010, 1027, null);
            string dxfTarget =
                targetVersion >= 1027 ? dxf2013 : DxfVersionConverter.Convert(dxf2013, targetVersion, null);

            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(dxfTarget), false))
            {
                return DxfDatabase.OpenState(stream);
            }
        }

        private static void CopySubclassGroups(DxfItem source, string marker, Action<int, string> add)
        {
            bool copying = false;

            foreach (DxfTypedValue group in source.Groups)
            {
                if (!copying)
                {
                    if (group.TypeCode == 100 && group.Value.Trim() == marker)
                    {
                        copying = true;
                        add(100, marker);
                    }

                    continue;
                }

                add(group.TypeCode, group.Value);
            }
        }

        private static IEnumerable<CadPrompt> AskMViewArea(CadCommandContext c, Ref<DisplayBox> area)
        {
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.common.specify-first-corner"),
                null,
                new[] { "Fit" },
                "Fit"
            );

            if (c.Input.Is("Fit") || c.Input.IsNone)
            {
                area.Value = c.Space.PrintableBounds;
                yield break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 a = c.Input.Point;
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), a);

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 b = c.Input.Point;
            area.Value = new DisplayBox(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }

        private static IEnumerable<CadPrompt> MViewMultiple(CadCommandContext c, int count)
        {
            string arrangement = string.Empty;

            if (count == 2)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.draw.enter-viewport-arrangement"),
                    new[] { "Horizontal", "Vertical" },
                    "Vertical"
                );

                if (c.Input.Kind != CadInputKind.Keyword && !c.Input.IsNone)
                {
                    yield break;
                }

                arrangement = c.Input.IsNone ? "Vertical" : c.Input.Text;
            }
            else if (count == 3)
            {
                yield return CadPrompt
                    .ForKeyword(
                        CadTexts.Get("cmd.draw.enter-viewport-arrangement"),
                        new[] { "Horizontal", "Vertical", "Above", "Below", "Left", "Right" },
                        "Right"
                    )
                    .BreakingBeforeKeywords();

                if (c.Input.Kind != CadInputKind.Keyword && !c.Input.IsNone)
                {
                    yield break;
                }

                arrangement = c.Input.IsNone ? "Right" : c.Input.Text;
            }

            IReadOnlyList<DisplayBox> pieces = CadTiledViewports.SplitPieces(count, arrangement);

            if (pieces == null || pieces.Count == 0)
            {
                yield break;
            }

            var area = new Ref<DisplayBox> { Value = DisplayBox.Empty };

            foreach (CadPrompt prompt in AskMViewArea(c, area))
            {
                yield return prompt;
            }

            if (area.Value.IsEmpty)
            {
                yield break;
            }

            // Create the secondary pieces first and the dominant piece (index 0) last so the newest viewport matches AutoCAD 2021.
            var specs = new List<MViewSpec>(pieces.Count);

            for (int i = 1; i < pieces.Count; i++)
            {
                specs.Add(new MViewSpec(MapNormalized(area.Value, pieces[i])));
            }

            specs.Add(new MViewSpec(MapNormalized(area.Value, pieces[0])));
            CreateMViewViewports(c, specs);
        }

        private static IEnumerable<CadPrompt> MViewRestore(CadCommandContext c)
        {
            CadTiledViewports tiled = c.Document.TiledViewports;
            IReadOnlyList<CadTiledViewport> tiles;

            while (true)
            {
                yield return CadPrompt
                    .ForKeywordOrText(
                        CadTexts.Get("cmd.draw.enter-viewport-configuration-name-or"),
                        new[] { "?" },
                        "*Active"
                    )
                    .KeepingSpacesWhenTyped();

                if (c.Input.Is("?"))
                {
                    foreach (CadPrompt prompt in VportsList(c, tiled))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                string name = Typed(c) ?? "*Active";
                tiles = string.Equals(name, "*Active", StringComparison.OrdinalIgnoreCase)
                    ? tiled.Tiles
                    : tiled.Saved(name);

                if (tiles != null && tiles.Count > 0)
                {
                    break;
                }

                c.Write(CadTexts.Format("cmd.draw.cannot-find-viewport-configuration", name));
            }

            var area = new Ref<DisplayBox> { Value = DisplayBox.Empty };

            foreach (CadPrompt prompt in AskMViewArea(c, area))
            {
                yield return prompt;
            }

            if (area.Value.IsEmpty)
            {
                yield break;
            }

            var specs = new List<MViewSpec>(tiles.Count);

            foreach (CadTiledViewport tile in tiles)
            {
                var norm = new DisplayBox(tile.Left, tile.Bottom, tile.Right, tile.Top);
                specs.Add(new MViewSpec(MapNormalized(area.Value, norm)));
            }

            CreateMViewViewports(c, specs);
        }

        private static IEnumerable<CadPrompt> MViewNew(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 a = c.Input.Point;
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), a);

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 b = c.Input.Point;

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.draw.specify-first-corner-or-press-enter"))
                    .Refusing(CadTexts.Get("cmd.common.invalid-window"));

                if (c.Input.IsNone)
                {
                    break;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                a = c.Input.Point;
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), a);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                b = c.Input.Point;
            }

            double modelWidth = Math.Abs(b.X - a.X);
            double modelHeight = Math.Abs(b.Y - a.Y);

            if (!(modelWidth > 0.0) || !(modelHeight > 0.0))
            {
                c.Write(CadTexts.Get("cmd.draw.invalid-the-corners-lie-in-a"));
                yield break;
            }

            yield return CadPrompt.ForPoint(
                CadTexts.Prompt("cmd.draw.specify-location-of-view-or", null, "<Right-click to change scale>")
            );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            DisplayBox sheet = c.Space.PaperBounds.IsEmpty ? c.Space.PrintableBounds : c.Space.PaperBounds;
            DisplayBox frame = SizedFrameAt(c.Database, sheet, c.Input.Point, modelWidth, modelHeight);
            var viewCenter = new GeoPoint2((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0);
            CreateMViewViewports(c, new[] { new MViewSpec(frame, viewCenter, modelHeight, locked: true) });
        }

        private static IEnumerable<CadPrompt> MViewNamed(CadCommandContext c)
        {
            DxfViewTableRecord view;

            while (true)
            {
                yield return CadPrompt
                    .ForKeywordOrText(CadTexts.Get("cmd.draw.enter-view-name-to-insert-or"), new[] { "?" }, null)
                    .KeepingSpacesWhenTyped();

                if (c.Input.Is("?"))
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.draw.enter-view-name-s-to-list"), "*");
                    ListViews(c, Typed(c) ?? "*");
                    continue;
                }

                string name = Typed(c);

                if (name == null)
                {
                    yield break;
                }

                DxfViewTableRecord found = CadNamedViews.Find(c, name);

                if (found != null && !found.IsPaperspaceView)
                {
                    view = found;
                    break;
                }

                c.Write(CadTexts.Format("cmd.draw.cannot-find-view", name));
            }

            yield return CadPrompt.ForPoint(
                CadTexts.Prompt("cmd.draw.specify-location-of-view-or", null, "<Right-click to change scale>")
            );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            double viewHeight = view.Height > 0.0 ? view.Height : 1.0;
            double viewWidth = view.Width > 0.0 ? view.Width : viewHeight;
            DisplayBox sheet = c.Space.PaperBounds.IsEmpty ? c.Space.PrintableBounds : c.Space.PaperBounds;
            DisplayBox frame = SizedFrameAt(c.Database, sheet, c.Input.Point, viewWidth, viewHeight);
            CreateMViewViewports(c, new[] { new MViewSpec(frame, view.CenterPoint, viewHeight, view, true) });
        }

        private static DisplayBox MapNormalized(DisplayBox area, DisplayBox normalized) =>
            new DisplayBox(
                area.MinX + normalized.MinX * area.Width,
                area.MinY + normalized.MinY * area.Height,
                area.MinX + normalized.MaxX * area.Width,
                area.MinY + normalized.MaxY * area.Height
            );

        /// <summary>
        /// AutoCAD 2021's MVIEW NEw / NAmed default frame: largest scale &lt;= 1:1 from the drawing's scale list
        /// whose scaled view fits within 0.45 * sheet width and 0.95 * sheet height (within tolerance), centred at the picked point.
        /// </summary>
        private static DisplayBox SizedFrameAt(
            DxfDatabase database,
            DisplayBox sheet,
            GeoPoint2 center,
            double modelWidth,
            double modelHeight
        )
        {
            double scale = PickAutoViewScale(database, sheet, modelWidth, modelHeight);
            double w = modelWidth * scale;
            double h = modelHeight * scale;
            return new DisplayBox(center.X - w / 2.0, center.Y - h / 2.0, center.X + w / 2.0, center.Y + h / 2.0);
        }

        private static double PickAutoViewScale(
            DxfDatabase database,
            DisplayBox sheet,
            double modelWidth,
            double modelHeight
        )
        {
            // Tolerance in paper units (inches or millimetres): AutoCAD 2021 measurements bound it between 1.1e-7
            // (Letter 10.99999976 in accepts 4.95 at 1:1) and ~0.005 (Microsoft Print to PDF A3 419.988983 mm rejects 189).
            const double FitTolerance = 1e-6;
            double maxW = sheet.Width * 0.45;
            double maxH = sheet.Height * 0.95;

            if (!(maxW > 0.0) || !(maxH > 0.0))
            {
                return 1.0;
            }

            var candidates = new List<double>();
            List<DxfAnnotationScale> defined = Scales(database);

            if (defined.Count > 0)
            {
                foreach (DxfAnnotationScale entry in defined)
                {
                    if (entry.PaperUnits > 0.0 && entry.DrawingUnits > 0.0)
                    {
                        candidates.Add(entry.PaperUnits / entry.DrawingUnits);
                    }
                }
            }
            else
            {
                foreach (CadScaleListRow entry in DefaultScales(database))
                {
                    if (entry.PaperUnits > 0.0 && entry.DrawingUnits > 0.0)
                    {
                        candidates.Add(entry.PaperUnits / entry.DrawingUnits);
                    }
                }
            }

            double best = 0.0;
            double smallest = double.PositiveInfinity;

            foreach (double scale in candidates)
            {
                if (scale > 0.0 && scale <= 1.0 + 1e-12)
                {
                    if (scale < smallest)
                    {
                        smallest = scale;
                    }

                    if (
                        modelWidth * scale <= maxW + FitTolerance
                        && modelHeight * scale <= maxH + FitTolerance
                        && scale > best
                    )
                    {
                        best = scale;
                    }
                }
            }

            if (best > 0.0)
            {
                return best;
            }

            if (!double.IsInfinity(smallest) && smallest > 0.0)
            {
                return smallest;
            }

            double fallback = Math.Min(1.0, Math.Min(maxW / modelWidth, maxH / modelHeight));
            return fallback > 0.0 ? fallback : 1.0;
        }

        // The view of a new viewport of a frame that shows all of what model space holds.
        private static void FitModel(DisplayBox model, DisplayBox frame, out GeoPoint2 center, out double height)
        {
            center = new GeoPoint2(0.0, 0.0);
            height = 1.0;

            if (!model.IsEmpty)
            {
                center = new GeoPoint2((model.MinX + model.MaxX) / 2.0, (model.MinY + model.MaxY) / 2.0);
                double fits = Math.Max(model.Height, model.Width * frame.Height / frame.Width);
                height = fits > 0.0 ? fits : 1.0;
            }
        }

        /// <summary>
        /// Gives a layout made by a program the viewport of model space AutoCAD 2021 gives a new one (LAYOUTCREATEVIEWPORT):
        /// over its printable area, showing all of model space, as MVIEW Fit makes one.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="layout">The layout, its viewport of the sheet made already.</param>
        internal static void AddModelViewport(CadDocument document, DxfLayout layout)
        {
            DisplayBox frame = CadSpace.PrintableBox(layout);

            if (frame.IsEmpty)
            {
                frame = CadSpace.SheetBox(layout);
            }

            if (frame.IsEmpty || !(frame.Width > 0.0) || !(frame.Height > 0.0))
            {
                return;
            }

            DisplayBox model = document.GetDisplay(document.ModelSpace).ExtentsBounds;
            FitModel(
                model.IsEmpty ? CadLimits.ModelBox(document) : model,
                frame,
                out GeoPoint2 center,
                out double height
            );
            var viewport = new DxfViewport();
            CurrentIn(document.Database, viewport);
            layout.BlockTableRecord.AppendEntity(viewport);
            viewport.CenterPoint = new GeoPoint3((frame.MinX + frame.MaxX) / 2.0, (frame.MinY + frame.MaxY) / 2.0, 0.0);
            viewport.Width = frame.Width;
            viewport.Height = frame.Height;
            viewport.ViewCenter = center;
            viewport.ViewHeight = height;
            viewport.On = true;
            document.Ucs.CopyModelIconTo(viewport);
        }

        private static void CreateMViewViewports(
            CadCommandContext c,
            IReadOnlyList<MViewSpec> specs,
            DxfPolyline polygonal = null,
            string clipHandle = null,
            CadSpace space = null
        )
        {
            foreach (MViewSpec spec in specs)
            {
                if (spec.Frame.Width <= 0.0 || spec.Frame.Height <= 0.0)
                {
                    c.Write(CadTexts.Get("cmd.draw.invalid-the-corners-lie-in-a"));
                    return;
                }
            }

            // The viewport shows all of model space, as AutoCAD's MVIEW zooms a new viewport to the extents (or to
            // LIMMIN..LIMMAX when model space is empty), unless an explicit view (NEw/NAmed) was supplied.
            DisplayBox model = c.Document.GetDisplay(c.Document.ModelSpace).ExtentsBounds;

            if (model.IsEmpty)
            {
                model = CadLimits.ModelBox(c.Document);
            }

            space = space ?? c.Space;
            // The layer snapshot of a named view changes layers of the drawing beside those frozen in the viewport.
            List<CadEditRecord> snapshots = specs
                .Where(s => s.Turned != null && CadNamedViews.HasSnapshot(c.Database, s.Turned))
                .Select(s => CadNamedViews.SnapshotRecord(s.Turned))
                .ToList();
            c.Apply(snapshots, s =>
            {
                // A layout never shown has no viewport 1 for its sheet yet; AutoCAD gives it one before the first of its own.
                int before = space.Layout.GetViewports().Count;
                DxfViewport sheet = space.Layout.Initialize();

                if (space.Layout.GetViewports().Count > before)
                {
                    s.Added(space, sheet);
                }

                DxfEntity border = polygonal == null ? null : s.Append(space, Current(c, polygonal));

                foreach (MViewSpec spec in specs)
                {
                    DisplayBox frame = spec.Frame;
                    double viewHeight;
                    GeoPoint2 viewCenter;

                    if (spec.ViewCenter.HasValue && spec.ViewHeight.HasValue && spec.ViewHeight.Value > 0.0)
                    {
                        viewCenter = spec.ViewCenter.Value;
                        viewHeight = spec.ViewHeight.Value;
                    }
                    else
                    {
                        FitModel(model, frame, out viewCenter, out viewHeight);
                    }

                    var viewport = new DxfViewport();
                    s.Append(space, Current(c, viewport));
                    viewport.CenterPoint = new GeoPoint3(
                        (frame.MinX + frame.MaxX) / 2.0,
                        (frame.MinY + frame.MaxY) / 2.0,
                        0.0
                    );
                    viewport.Width = frame.Width;
                    viewport.Height = frame.Height;
                    viewport.ViewCenter = viewCenter;
                    viewport.ViewHeight = viewHeight;
                    viewport.On = true;

                    if (spec.Turned != null)
                    {
                        viewport.ViewTarget = spec.Turned.Target;
                        viewport.TwistAngle = spec.Turned.ViewTwist;
                    }

                    s.Document.Ucs.CopyModelIconTo(viewport);

                    if (border != null)
                    {
                        viewport.ClipTo(border);
                    }
                    else if (clipHandle != null)
                    {
                        viewport.ClipTo(s.Document.FindEntity(clipHandle));
                    }

                    // The layers frozen in new viewports (New VP Freeze, VPLAYER Vpvisdflt) were frozen in this one as it was
                    // appended, as AutoCAD freezes them.
                    if (spec.Turned != null)
                    {
                        CadNamedViews.GiveViewport(c, spec.Turned, viewport, false);
                    }

                    // Last, as a locked viewport's view is not to be set.
                    viewport.Locked = spec.Locked;
                }
            });
        }

        /// <summary>Whether the drawing has the multileader style a new MULTILEADER takes, which the library reads but does not write.</summary>
        private static bool HasMLeaderStyle(DxfDatabase database)
        {
            try
            {
                DxfDBDictionary styles = database.MLeaderStyleDictionary;
                return styles != null
                    && CadMLeaderStyleEditor.Find(database, CadMLeaderStyleEditor.Current(database)) != null;
            }
            catch (Exception e)
                when (e is InvalidOperationException
                    || e is ArgumentException
                    || e is KeyNotFoundException
                    || e is NotSupportedException
                )
            {
                return false;
            }
        }

        private static string TextStyle(CadCommandContext c)
        {
            string name;

            try
            {
                name = c.Database.Textstyle;
            }
            catch (Exception e)
                when (e is InvalidOperationException
                    || e is ArgumentException
                    || e is KeyNotFoundException
                    || e is NotSupportedException
                )
            {
                return null;
            }

            return !string.IsNullOrEmpty(name) && c.Database.TextStyleTable.Has(name) ? name : null;
        }

        /// <summary>The record of the style a new text is written in: the current one, else Standard; null where the drawing has neither.</summary>
        private static DxfTextStyleTableRecord StyleRecord(CadCommandContext c, string style)
        {
            string name = style ?? "Standard";
            return c.Database.TextStyleTable.Has(name) ? c.Database.TextStyleTable[name] : null;
        }

        private static double TextSize(CadCommandContext c)
        {
            try
            {
                double size = c.Database.Textsize;
                return size > 0.0 ? size : 2.5;
            }
            catch (Exception e)
                when (e is InvalidOperationException
                    || e is ArgumentException
                    || e is KeyNotFoundException
                    || e is NotSupportedException
                )
            {
                return 2.5;
            }
        }

        /// <summary>
        /// A text height typed in TEXT, MTEXT, ATTDEF or FIELD: the drawing's <c>$TEXTSIZE</c> becomes it, as AutoCAD 2021 sets
        /// TEXTSIZE, so that the next of them, the TEXTSIZE variable and the Text Height box all give the one height. A height
        /// not above nought is left out. The change is an edit of the command, so one U takes it back with the rest.
        /// </summary>
        private static void SetTextSizeTyped(CadCommandContext c, double height)
        {
            double old = TextSize(c);

            if (height > 0.0 && !double.IsInfinity(height) && Math.Abs(old - height) > 1E-9)
            {
                c.Apply(
                    new[]
                    {
                        new CadEditRecord(
                            CadEditRecordKind.SettingChanged,
                            null,
                            "$TEXTSIZE",
                            Values(old),
                            Values(height)
                        ),
                    },
                    s => s.Database.Textsize = height
                );
            }
        }
    }
}
