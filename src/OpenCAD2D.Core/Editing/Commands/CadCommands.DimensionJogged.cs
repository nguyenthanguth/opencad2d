using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>DIMJOGGED: a jogged radius, its line drawn from a centre put in place of one off the drawing.</summary>
    /// <remarks>
    /// As AutoCAD 2021 draws it: the line from the centre drawn runs parallel to the radius, jogs across to it at DIMJOGANG
    /// and runs on along it to the arrowhead at the rim. The jog's middle is its point, half way between the radius and its
    /// parallel. A circle of 50 about the origin, its centre drawn at (0, -100), its words put at (30, 0) and its jog at
    /// (15, -50) has its lines from (0, -100) to (65, -100), on to (-35, 0) and on to the arrowhead's back at (47.5, 0).
    /// </remarks>
    internal static partial class CadCommands
    {
        /// <summary>
        /// DIMJOGGED: an arc or a circle, the centre drawn in its place, where the words go (Mtext and Text for them, Angle for
        /// theirs), then where the line jogs. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> DimJogged(CadCommandContext c)
        {
            DxfDimStyleTableRecord style = DimStyle(c, CadDimStyleKind.Radius);

            if (style == null)
            {
                c.Write(CadTexts.Get("cmd.common.no-dimension-style"));
                yield break;
            }

            DxfEntity picked = null;
            DxfViewport throughVp = null;
            GeoPoint2 center = default;
            double radius = 0.0;

            foreach (
                CadPrompt prompt in PickArcOrCircle(
                    c,
                    null,
                    (entity, origin, r, _) =>
                    {
                        picked = entity;
                        center = new GeoPoint2(origin.X, origin.Y);
                        radius = r;
                    },
                    vp => throughVp = vp
                )
            )
            {
                yield return prompt;
            }

            if (picked == null)
            {
                yield break;
            }

            ApplyViewportScale(style, throughVp);

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.dimension-jogged.specify-center-location-override"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 over = c.Input.Point;
            string text = null;
            double? textAngle = null;

            if (IsExplodedDim(c))
            {
                yield return DimTextPrompt(c, style, radius);
                ReadDimText(c, ref text);
            }
            else
            {
                c.Write(CadTexts.Format("cmd.common.dimension-text", DimTextDefault(c, style, radius, false)));
            }

            while (true)
            {
                string words = text;
                double? turned = textAngle;
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.dimension-jogged.specify-dimension-line-location"),
                        center,
                        new[] { "Mtext", "Text", "Angle" }
                    )
                    .Previewing(
                        DimPreview(c, style, input =>
                            JoggedMade(
                                c,
                                style,
                                center,
                                radius,
                                over,
                                input.Point,
                                Middle2(over, input.Point),
                                words,
                                turned,
                                out _
                            )
                        )
                    );

                if (c.Input.Is("Mtext") || c.Input.Is("Text"))
                {
                    yield return DimTextPrompt(c, style, radius);
                    ReadDimText(c, ref text);
                    continue;
                }

                if (c.Input.Is("Angle"))
                {
                    var askedAngle = new Ref<double?>();

                    foreach (
                        CadPrompt prompt in AskDimAngle(
                            c,
                            CadTexts.Get("cmd.dimension-jogged.specify-angle-of-dimension-text"),
                            null,
                            askedAngle
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (askedAngle.Value.HasValue)
                    {
                        textAngle = TextAngle(c, askedAngle.Value.Value);
                    }

                    continue;
                }

                break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 location = c.Input.Point;
            string given = text;
            double? angle = textAngle;
            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.dimension-jogged.specify-jog-location"), location)
                .Previewing(
                    DimPreview(c, style, input =>
                        JoggedMade(c, style, center, radius, over, location, input.Point, given, angle, out _)
                    )
                );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            List<DxfEntity> picture = JoggedMade(
                c,
                style,
                center,
                radius,
                over,
                location,
                c.Input.Point,
                text,
                textAngle,
                out DxfDimension made
            );

            if (picture == null || made == null)
            {
                c.Write(CadTexts.Get("cmd.dimension-jogged.invalid-the-dimension-cannot-be-drawn"));
                yield break;
            }

            // AutoCAD 2021 writes DIMJOGANG on every jogged radius, the style's own too: 1070 50, 1040 45,
            // and ties its center to the circle or arc under DIMASSOC 2.
            CadDimAssociation.Tie(
                c,
                AddedHandle(Place(c, style, TextHeight(c, style), made, picture, always: 50)),
                CadDimAssociation.WithViewport(CadDimAssociation.CenterOf(picked), throughVp)
            );
        }

        private static GeoPoint2 Middle2(GeoPoint2 a, GeoPoint2 b) =>
            new GeoPoint2((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0);

        /// <summary>
        /// The picture of a jogged radius of a circle, its words put at a point and its jog given at another, and the dimension
        /// it is the picture of, as DIMJOGGED makes them (<see cref="JogPlaces"/>).
        /// </summary>
        private static List<DxfEntity> JoggedMade(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            GeoPoint2 center,
            double radius,
            GeoPoint2 over,
            GeoPoint2 location,
            GeoPoint2 jogGiven,
            string text,
            double? textAngle,
            out DxfDimension made
        )
        {
            made = null;

            if (
                !IsFinitePoint(P3(center))
                || !IsFinitePoint(P3(over))
                || !IsFinitePoint(P3(location))
                || !IsFinitePoint(P3(jogGiven))
                || !IsFiniteSpan(center, over)
                || !IsFiniteSpan(center, location)
                || !IsFiniteSpan(center, jogGiven)
                || !IsFiniteNumber(radius)
                || radius <= 0.0
            )
            {
                return null;
            }

            double textHeight = TextHeight(c, style);
            var probe = new DxfRadialDimensionLarge(
                P3(center),
                P3(center),
                P3(over),
                P3(over),
                0.0,
                text ?? string.Empty,
                null
            );
            string words = PartedAtX(Words(c, style, probe, radius, text, "R"));
            Sizes(
                style,
                DrawnScale(c, style),
                textHeight,
                out double scale,
                out double arrow,
                out double height,
                out double gap,
                out _,
                out _
            );
            double width = WordsWidth(style, words, height, out double tall);
            JogPlaces(
                center,
                radius,
                over,
                location,
                jogGiven,
                style.Dimjogang,
                arrow,
                gap,
                width,
                style.Dimtad,
                style.Dimtmove,
                style.Dimtih,
                tall,
                c.Session.Tolerance.EqualPoint,
                out GeoPoint2 chord,
                out GeoPoint2 jog,
                out GeoPoint2 at
            );

            if (
                !IsFinitePoint(P3(chord))
                || !IsFinitePoint(P3(jog))
                || !IsFinitePoint(P3(at))
                || !IsFiniteSpan(center, chord)
                || !IsFiniteSpan(center, jog)
                || !IsFiniteSpan(center, at)
            )
            {
                return null;
            }

            // AutoCAD 2021 writes nought for the jog's angle and draws it at DIMJOGANG.
            var jogged = new DxfRadialDimensionLarge(
                P3(center),
                P3(chord),
                P3(over),
                P3(jog),
                0.0,
                text ?? string.Empty,
                null
            )
            {
                TextPosition = P3(at),
            };
            List<DxfEntity> picture = Jogged(
                style,
                DrawnScale(c, style),
                textHeight,
                center,
                chord,
                over,
                jog,
                at,
                words,
                textAngle,
                true
            );

            if (picture == null)
            {
                return null;
            }

            made = jogged;
            return WithTextAngle(style, made, picture, textAngle);
        }

        /// <summary>
        /// Where DIMJOGGED puts the chord point, the jog and the words, as AutoCAD 2021 puts them. The words stay where they are
        /// put if they fall on the same side of the rim as the foot of the centre drawn on the radius through them (and, where
        /// that centre is on the radius, not past it); else they go three quarters of the way from the centre drawn to the rim
        /// where they were put, and the radius turns through them: words put 80 out at 14.04 degrees about a circle of 50, the
        /// centre drawn 100 below, stand at (36.38, -15.905), the radius at -23.61 degrees. The jog's middle lies half way
        /// between the radius and its parallel through the centre drawn, as far from a point on that middle line as the point
        /// given is: the point where a line from the centre drawn at the jog's angle, leaning away from the rim, meets it. Words
        /// the jog would leave off the line stand past the arrowhead, a gap clear. Words given an angle of their own
        /// (DIMTEDIT's angle) stand as level ones do, on the line where DIMTAD is 1 or 4, and the line breaks about
        /// their box as it lies: words stood upright on a radius at -23.5 degrees take 2.07 of it either side.
        /// </summary>
        internal static void JogPlaces(
            GeoPoint2 center,
            double radius,
            GeoPoint2 over,
            GeoPoint2 location,
            GeoPoint2 jogGiven,
            double jogAngle,
            double arrow,
            double gap,
            double width,
            int tad,
            int tmove,
            bool levelWords,
            double height,
            double tolerance,
            out GeoPoint2 chord,
            out GeoPoint2 jog,
            out GeoPoint2 words
        )
        {
            GeoVector2 u = UnitOf(location - center);
            double tOver = Dot(over - center, u);
            double tWords = (location - center).Length;
            bool onRadius = Math.Abs(Dot(over - center, new GeoVector2(-u.Y, u.X))) <= 1E-9;
            words = location;

            if (onRadius && tOver > radius && tWords > tOver)
            {
                // Past the centre drawn on the radius itself: the jog half way between it and the rim, the words an arrowhead,
                // a gap and half their width from the jog toward the rim, as AutoCAD 2021 draws words put 120 out under a
                // centre drawn 100 out.
                chord = center + u * radius;
                double half = (radius + tOver) / 2.0;
                jog = center + u * half;
                words = center + u * (half - (arrow + gap + width / 2.0));
                return;
            }

            // Words exactly on the rim count as inside it: put on the rim of a circle of 20 at 30 degrees with the centre drawn 100
            // below (the j2 probes, 16 of 16), AutoCAD 2021 keeps them where they are, as for words 0.01 inside.
            if ((tWords > radius + tolerance) != (tOver > radius) || Math.Abs(tOver - radius) <= tolerance)
            {
                GeoPoint2 rim = center + u * radius;
                GeoPoint2 instead = over + (rim - over) * 0.75;

                if ((instead - center).Length > 1E-9)
                {
                    words = instead;
                    u = UnitOf(instead - center);
                }
            }

            chord = center + u * radius;
            jog = JogOn(center, radius, u, over, jogGiven, jogAngle);

            if (Math.Abs(Dot(over - center, new GeoVector2(-u.Y, u.X))) <= 1E-9)
            {
                return;
            }

            // The words kept on the line between the rim and the end of the jog.
            JogFrame(center, radius, u, over, jog, jogAngle, out _, out GeoPoint2 back, out _);
            double tBack = Dot(back - center, u);
            double t = Dot(words - center, u);

            if (t < Math.Min(tBack, radius) - 1E-9 || t > Math.Max(tBack, radius) + 1E-9)
            {
                double way = tBack >= radius ? 1.0 : -1.0;
                // DIMTIH keeps the words level, on a line that is not level, where their reach along it is the box's chord (see Jogged).
                bool level = levelWords && Math.Abs(u.Y) > 1E-9;
                bool onLine = tad == 0 || (level && (tad == 1 || tad == 4));
                double reach = level ? Chord(width, height, gap, -Math.Atan2(u.Y, u.X)) : width / 2.0 + gap;
                double past = radius + way * (arrow + (onLine ? gap : 0.0) + reach);
                double half = (radius + way * arrow + tBack) / 2.0;
                words = center + u * (way > 0.0 ? Math.Min(past, half) : Math.Max(past, half));
                return;
            }

            // Words whose box reaches back over the jog's end and out past the rim stand half way between that end and the
            // arrowhead: "R21.12" put 16.9 out of a circle of 21.12, the jog's end 11.09 out, stands 14.85 out, where one put
            // 17.25 out, clear of the jog's end, or 14.78 out, short of the rim, stays. Only under DIMTMOVE 0: under 1 and 2
            // AutoCAD 2021 leaves them where they were put.
            if (tmove == 0)
            {
                bool level = levelWords && Math.Abs(u.Y) > 1E-9;
                double reach = level ? Chord(width, height, gap, -Math.Atan2(u.Y, u.X)) : width / 2.0 + gap;

                if (tBack < radius && t - reach < tBack - 1E-9 && t + reach > radius + 1E-9)
                {
                    words = center + u * ((radius - arrow + tBack) / 2.0);
                }
            }
        }

        /// <summary>
        /// The jog of a jogged radius whose line runs along <paramref name="u"/>, given at a point: on the middle line between the
        /// radius and its parallel through the centre drawn, as AutoCAD 2021 puts it; on the radius where the centre drawn is on it.
        /// </summary>
        internal static GeoPoint2 JogOn(
            GeoPoint2 center,
            double radius,
            GeoVector2 u,
            GeoPoint2 over,
            GeoPoint2 given,
            double jogAngle
        )
        {
            var n = new GeoVector2(-u.Y, u.X);
            double h = Dot(over - center, n);
            double tGiven = Dot(given - center, u);

            if (Math.Abs(h) <= 1E-9)
            {
                return center + u * tGiven;
            }

            double tOver = Dot(over - center, u);
            double sign = radius >= tOver ? 1.0 : -1.0;
            double reach = JogReach(h, jogAngle);
            double tFrom = tOver - sign * reach;
            double off = Dot(given - center, n) - h / 2.0;
            double t = tFrom + sign * Math.Sqrt((tGiven - tFrom) * (tGiven - tFrom) + off * off);
            return center + u * t + n * (h / 2.0);
        }

        /// <summary>How far along the radius half the jog runs: half the gap between the radius and its parallel, over the tangent of the jog's angle.</summary>
        internal static double JogReach(double h, double jogAngle)
        {
            double tangent = Math.Tan(jogAngle > 1E-9 && jogAngle < Math.PI ? jogAngle : Math.PI / 4.0);
            return Math.Abs(tangent) > 1E6 ? 0.0 : Math.Abs(h) / (2.0 * Math.Abs(tangent));
        }

        /// <summary>
        /// The ends of a jog: <paramref name="front"/> on the parallel through the centre drawn, toward the rim from the jog's
        /// middle, and <paramref name="back"/> on the radius, away from it; the jog's middle itself for both where the centre
        /// drawn is on the radius. <paramref name="side"/> is 1 where the line runs out from the end of the jog to the rim.
        /// </summary>
        private static void JogFrame(
            GeoPoint2 center,
            double radius,
            GeoVector2 u,
            GeoPoint2 over,
            GeoPoint2 jog,
            double jogAngle,
            out GeoPoint2 front,
            out GeoPoint2 back,
            out double side
        )
        {
            var n = new GeoVector2(-u.Y, u.X);
            double h = Dot(over - center, n);
            double tOver = Dot(over - center, u);
            double sign = radius >= tOver ? 1.0 : -1.0;
            // A jog whose radius DIMTEDIT turned away from it is not half way between the two any more: AutoCAD 2021 runs it
            // from the radius to the same distance past its middle, and on from there to the centre drawn.
            double twice = 2.0 * Dot(jog - center, n);

            if (Math.Abs(h) > 1E-9 && Math.Abs(twice - h) > 1E-9)
            {
                h = twice;
            }

            double reach = Math.Abs(h) <= 1E-9 ? 0.0 : JogReach(h, jogAngle);
            front = jog + u * (sign * reach) + n * (h / 2.0);
            back = jog - u * (sign * reach) - n * (h / 2.0);
            double tBack = Dot(back - center, u);
            side = radius >= tBack ? 1.0 : -1.0;
        }

        /// <summary>
        /// The picture of a jogged radius, as AutoCAD 2021 draws it: the line from the centre drawn along the radius's parallel to
        /// the jog, across at DIMJOGANG to the radius and on to the back of the arrowhead at the rim; the words at their point,
        /// on the line for DIMTAD 0 (the line broken a gap clear of them), above it as they read for the others.
        /// </summary>
        internal static List<DxfEntity> Jogged(
            DxfDimStyleTableRecord style,
            double dimscale,
            double textHeight,
            GeoPoint2 center,
            GeoPoint2 chord,
            GeoPoint2 over,
            GeoPoint2 jog,
            GeoPoint2 at,
            string words,
            double? turned = null,
            bool free = false
        )
        {
            if (
                !IsFinitePoint(P3(center))
                || !IsFinitePoint(P3(chord))
                || !IsFinitePoint(P3(over))
                || !IsFinitePoint(P3(jog))
                || !IsFinitePoint(P3(at))
                || !IsFiniteSpan(center, chord)
                || !IsFiniteSpan(center, over)
                || !IsFiniteSpan(center, jog)
                || !IsFiniteSpan(center, at)
            )
            {
                return null;
            }

            words = PartedAtX(words);
            double radius = (chord - center).Length;
            Sizes(
                style,
                dimscale,
                textHeight,
                out double scale,
                out double arrow,
                out double height,
                out double gap,
                out _,
                out _
            );
            var picture = new List<DxfEntity>();
            GeoVector2 toward =
                radius > 1E-12 ? chord - center
                : (at - center).Length > 1E-12 ? at - center
                : (over - center).Length > 1E-12 ? over - center
                : new GeoVector2(1.0, 0.0);
            GeoVector2 u = toward / toward.Length;
            double angle = Readable(Math.Atan2(u.Y, u.X));
            // DIMTIH keeps the words level, on the line when it is not level, as AutoCAD 2021 draws them (see FreeRadial).
            bool level = !turned.HasValue && style.Dimtih && Math.Abs(Math.Sin(angle)) > 1E-9;
            double wordsAngle = turned ?? (level ? 0.0 : angle);
            // Words that lie across the line: level on a line that is not, or turned to an angle of their own.
            bool across = level || (turned.HasValue && Math.Abs(Math.Sin(wordsAngle - angle)) > 1E-9);
            DxfEntity text = Words(style, default, wordsAngle, height, words, scale);
            double width = WordsWidth(style, words, height, out height);
            JogFrame(
                center,
                radius,
                u,
                over,
                jog,
                style.Dimjogang,
                out GeoPoint2 front,
                out GeoPoint2 back,
                out double side
            );
            bool hasTicks = HasTicks(style);
            string arrowName = ArrowOf(style, DxfDimArrowFlag.FirstArrow);
            // DIMDLE runs the line on past a tick, one of DIMTSZ or an arrowhead block that is a tick.
            bool ticked = hasTicks || CadArrowheads.IsTick(arrowName);
            double dle = ticked ? Math.Max(0.0, style.Dimdle) * scale : 0.0;
            GeoPoint2 arrowBack =
                ticked ? chord + u * (side * dle)
                : CadArrowheads.TakesNoRoom(arrowName) ? chord
                : chord - u * (side * arrow);
            // DIMSD1 alone takes the arrowhead, the jog and the line to the centre drawn: AutoCAD 2021 leaves the line from the
            // back of the jog to the chord point alone.
            bool first = style.Dimsd1 && !style.Dimsd2;

            if (first)
            {
                arrowBack = chord;
            }

            var lines = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();

            if (!first && (front - back).Length > 1E-9)
            {
                if ((front - over).Length > 1E-9)
                {
                    lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(over, front));
                }

                lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(front, back));
            }
            else if (!first && (back - over).Length > 1E-9)
            {
                lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(over, back));
            }

            var run = new List<KeyValuePair<GeoPoint2, GeoPoint2>>
            {
                new KeyValuePair<GeoPoint2, GeoPoint2>(back, arrowBack),
            };
            // Words put by hand under DIMTMOVE 2 stand at their point, as AutoCAD 2021 draws them: on the line, which breaks
            // about them, where the point is on it, else free of it with the line whole.
            bool loose = free && style.Dimtmove == 2;
            // Loose words that read along the line break it whatever DIMTAD says where their box and the gap reach it: "R40" 2.5
            // high breaks it 1.9 off and leaves it whole 1.92 off.
            double offLine = Math.Abs(u.X * (at - center).Y - u.Y * (at - center).X);
            bool onLine =
                loose && !across
                    ? offLine <= height / 2.0 + gap + 1E-6
                    : style.Dimtad == 0
                        || (across && (style.Dimtad == 1 || style.Dimtad == 4))
                        || (loose && offLine <= 1E-6);
            GeoPoint2 wordsAt = at;
            GeoPoint2 tick2 = back;
            // Words put by hand on a line of DIMTAD 0 whose box, grown by the gap, does not reach it leave it whole, as AutoCAD
            // 2021 draws them: words 2.5 high put 7 off the radius stand there with the radius unbroken.
            double reach = across
                ? (width / 2.0 + gap) * Math.Abs(Math.Sin(wordsAngle - Math.Atan2(u.Y, u.X)))
                    + (height / 2.0 + gap) * Math.Abs(Math.Cos(wordsAngle - Math.Atan2(u.Y, u.X)))
                : height / 2.0 + gap;
            bool clear = onLine && free && !loose && offLine > reach + 1E-6;

            if (onLine && !clear)
            {
                double along = Dot(at - center, u);
                // Words across the line take out of it what runs through their box grown by the gap.
                double half = across ? Chord(width, height, gap, wordsAngle - Math.Atan2(u.Y, u.X)) : width / 2.0 + gap;

                // Words whose box straddles the rim leave the line a box all on their side of their point, not about it, as AutoCAD
                // 2021 breaks it: "R8" of a circle of 20 put 21.795 out (the box would run from 18.044 to 25.544) has the line gone
                // from 21.795 to 29.295. Words exactly on the rim are inside it: their box goes to the inside.
                if (along - half < radius - 1E-9 && along + half > radius + 1E-9)
                {
                    along += along > radius + 1E-9 ? half : -half;
                }
                else if (!ticked)
                {
                    // Words whose box straddles the back of the jog leave it likewise, all on the chord's side of it.
                    double behind = Dot(back - center, u);

                    if (along - half < behind - 1E-9 && along + half > behind + 1E-9)
                    {
                        along += side * half;
                    }
                }

                if (hasTicks)
                {
                    // Under DIMTSZ > 0, AutoCAD 2021 draws a second oblique tick at the inner text break (or at back when
                    // unbroken) and pulls the inner segment back from that tick by DIMDLE while extending chord by DIMDLE.
                    double tBack = Dot(back - center, u);
                    double tMin = Math.Min(tBack, radius);
                    double tMax = Math.Max(tBack, radius);

                    if (along + half > tMin + 1E-9 && along - half < tMax - 1E-9)
                    {
                        if (along - half < tBack - 1E-9 && along + half > tBack + 1E-9)
                        {
                            along += side * half;
                        }

                        double tInner = along - side * half;
                        double tOuter = along + side * half;
                        double tTick2 =
                            side > 0.0
                                ? Math.Max(tBack, Math.Min(radius, tInner))
                                : Math.Min(tBack, Math.Max(radius, tInner));
                        tick2 = center + u * tTick2;
                        run.Clear();
                        GeoPoint2 innerEnd = tick2 - u * (side * dle);

                        if ((innerEnd - back).Length > 1E-9)
                        {
                            run.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(back, innerEnd));
                        }

                        if (side * (Dot(arrowBack - center, u) - tOuter) > 1E-9)
                        {
                            run.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(center + u * tOuter, arrowBack));
                        }
                    }
                }
                else
                {
                    GeoPoint2 middle = center + u * along;
                    run = Broken(run, middle, u, half);

                    // Words reaching past the back of the arrowhead: AutoCAD 2021 still draws the line from the back out to the edge of
                    // their box on the far side, over the arrowhead (a radius of 8 at 30 degrees, "R8" put 4 out: from 5.5 to 6.708).
                    double end = Dot(arrowBack - center, u);

                    if (along - half < end - 1E-9 && along + half > end + 1E-9)
                    {
                        // Out to that edge, but not past the chord point.
                        double edge = Dot(back - center, u) < end ? along + half : along - half;

                        if (side * (edge - radius) > 0.0)
                        {
                            edge = radius;
                        }

                        run.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(arrowBack, center + u * edge));
                    }

                    KeepStub(run, back, arrowBack, arrow);
                }
            }
            else if (!loose && !clear)
            {
                var reads = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
                var above = new GeoVector2(-reads.Y, reads.X);
                double way = style.Dimtad == 4 ? -1.0 : 1.0;

                // DIMTAD 2 stands them over a line that slopes up as it reads and under one that slopes down or lies level.
                if (style.Dimtad == 2)
                {
                    way = u.X * u.Y > 1E-9 || Math.Abs(u.X) <= 1E-9 ? 1.0 : -1.0;
                    // Counted from over the line as the words read.
                    way *= u.X * reads.X + u.Y * reads.Y < 0.0 ? -1.0 : 1.0;
                }

                // A basic box (DIMGAP below nought) stands the words a gap further off, as those of an angle.
                double lift = gap + height / 2.0;

                // Level words off a slanting line under DIMTAD 2 and 3 clear it by their whole box, as it reaches across it.
                if (level && (style.Dimtad == 2 || style.Dimtad == 3))
                {
                    lift = (width / 2.0 + gap) * Math.Abs(u.Y) + (height / 2.0 + gap) * Math.Abs(u.X);
                }

                wordsAt = at + above * (way * (lift + (style.Dimgap < 0.0 ? gap : 0.0)));
            }

            // Words put by hand over or under the line are recorded by the point of the line they stand by.
            if (free && !loose && (wordsAt - at).Length > 1E-9)
            {
                RecordWordsBy((DxfMText)text, at);
            }

            lines.AddRange(run);
            // Its dimension line suppressed takes the line and its arrowhead, as a radius's does.
            bool bare = style.Dimsd1 && style.Dimsd2;

            if (bare)
            {
                lines.Clear();
            }

            foreach (KeyValuePair<GeoPoint2, GeoPoint2> line in lines)
            {
                if ((line.Value - line.Key).Length > 1E-9)
                {
                    bool isJog = Tagging && (line.Key - front).Length <= 1E-9 && (line.Value - back).Length <= 1E-9;
                    picture.Add(
                        Tag(
                            Lined(
                                new DxfLine(P3(line.Key), P3(line.Value)),
                                style.Dimclrd,
                                style.Dimlwd,
                                style.Dimltype
                            ),
                            isJog ? CadStylePart.Jog : CadStylePart.DimensionLine1
                        )
                    );
                }
            }

            if (!bare && !first)
            {
                AddArrow(picture, style, DxfDimArrowFlag.FirstArrow, chord, u * side, arrow);
            }

            if (hasTicks && !bare && !first)
            {
                AddArrow(picture, style, DxfDimArrowFlag.SecondArrow, tick2, -u * side, arrow);
            }
            ((DxfMText)text).Location = P3(wordsAt);
            picture.Add(text);
            AddFrame(picture, style, wordsAt, ((DxfMText)text).Rotation, width, height, gap);
            picture.Add(Definition(chord));
            picture.Add(Definition(over));
            picture.Add(Definition(jog));
            return picture;
        }

        /// <summary>
        /// Keeps the line from the back of the jog an arrowhead long however near the words break it, or all of it where it is
        /// shorter, as AutoCAD 2021 draws it: words on a radius of 20 that reach back past the jog still leave 2.5 of line at
        /// DIMASZ 2.5.
        /// </summary>
        private static void KeepStub(
            List<KeyValuePair<GeoPoint2, GeoPoint2>> run,
            GeoPoint2 back,
            GeoPoint2 arrowBack,
            double arrow
        )
        {
            double length = (arrowBack - back).Length;

            if (length <= 1E-9)
            {
                return;
            }

            double stub = Math.Min(arrow, length);
            int at = run.FindIndex(piece => (piece.Key - back).Length <= 1E-9);

            if (at >= 0 && (run[at].Value - back).Length >= stub - 1E-9)
            {
                return;
            }

            if (at >= 0)
            {
                run.RemoveAt(at);
            }

            run.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(back, back + (arrowBack - back) * (stub / length)));
        }

        /// <summary>The picture of a jogged radius of the drawing from its points, its words at its text's point.</summary>
        private static List<DxfEntity> JoggedPicture(
            DxfRadialDimensionLarge dimension,
            DxfDimStyleTableRecord style,
            double textHeight
        )
        {
            GeoPoint2 center = P2(dimension.Center);
            GeoPoint2 chord = P2(dimension.ChordPoint);
            double radius = (chord - center).Length;
            GeoPoint2 at = P2(dimension.TextPosition);

            // Words at their default place are recorded where they stand, above the radius for DIMTAD 1 and 4; they are laid
            // out again from the point of the radius beside them.
            if (dimension.UsingDefaultTextPosition && radius > 1E-12)
            {
                GeoVector2 u = (chord - center) / radius;
                at = center + u * Dot(at - center, u);
            }

            return Jogged(
                style,
                style.Dimscale,
                textHeight,
                center,
                chord,
                P2(dimension.OverrideCenter),
                P2(dimension.JogPoint),
                at,
                Formatted(dimension, radius, "R"),
                ExplicitTextRotation(dimension),
                !dimension.UsingDefaultTextPosition
            );
        }

        /// <summary>
        /// Writes into a jogged radius what dragging one of its grips does: the chord point (0) turns the radius about the centre,
        /// the words with it; the centre drawn (1) moves; the jog (2) goes where it is dragged; the words (3) move and the radius
        /// turns through them. The jog is then put back half way between the radius and its parallel, as DIMJOGGED puts it.
        /// Under the chord point and the words the jog stays as far along from half the centre drawn as it was. A grip
        /// (<paramref name="grip"/>, which STRETCH moving the point is too) of the chord point or of the drawn centre brings the
        /// words a tenth of the way to the jog's end on the radius (<see cref="SettleJoggedWords"/>). The words' grip dragged
        /// outside the circle changes nothing, as in AutoCAD 2021: of a radius of 31.99, a drag to 41.1 from the centre.
        /// </summary>
        internal static void MoveJogged(DxfRadialDimensionLarge jogged, int gripIndex, GeoPoint2 to, bool grip = false)
        {
            GeoPoint2 center = P2(jogged.Center);
            GeoPoint2 chord = P2(jogged.ChordPoint);
            double radius = (chord - center).Length;

            if (grip && gripIndex == 3 && (to - center).Length > radius + GeometryHelper.Tolerance.Default.EqualPoint)
            {
                return;
            }

            GeoPoint2 over = P2(jogged.OverrideCenter);
            GeoPoint2 jog = P2(jogged.JogPoint);
            GeoPoint2 words = P2(jogged.TextPosition);
            GeoVector2 u = UnitOf(chord - center);
            var across = new GeoVector2(-u.Y, u.X);
            double height = Dot(over - center, across);
            double along = Dot(jog - center, u);
            double off = Dot(jog - center, across);
            bool midway = Math.Abs(off - height / 2.0) <= GeometryHelper.Tolerance.Default.EqualPoint;
            double kept = along - Dot(over - center, u) / 2.0;

            switch (gripIndex)
            {
                case 0:
                    GeoVector2 delta0 = to - center;
                    GeoVector2 turned = delta0.Length > 1E-12 ? delta0 / delta0.Length : u;
                    double turn = Math.Atan2(turned.Y, turned.X) - Math.Atan2(u.Y, u.X);
                    // A grip brings the words towards the jog first, by the radius as it lies before the turn.
                    if (grip)
                    {
                        SettleJoggedWords(jogged, keepSide: true);
                        words = P2(jogged.TextPosition);
                    }

                    GeoVector2 out0 = words - center;

                    words =
                        center
                        + new GeoVector2(
                            out0.X * Math.Cos(turn) - out0.Y * Math.Sin(turn),
                            out0.X * Math.Sin(turn) + out0.Y * Math.Cos(turn)
                        );
                    u = turned;
                    break;
                case 1:
                    over = to;
                    break;
                case 2:
                    jog = to;
                    break;
                default:
                    words = to;
                    GeoVector2 delta3 = to - center;

                    if (delta3.Length > 1E-12)
                    {
                        u = delta3 / delta3.Length;
                    }

                    break;
            }

            jogged.ChordPoint = new GeoPoint3(center.X + u.X * radius, center.Y + u.Y * radius, jogged.ChordPoint.Z);
            jogged.OverrideCenter = new GeoPoint3(over.X, over.Y, jogged.OverrideCenter.Z);
            // The centre drawn dragged puts the jog half way from it to the chord point, as AutoCAD 2021 does.
            var turnedAcross = new GeoVector2(-u.Y, u.X);
            GeoPoint2 put =
                gripIndex == 1
                    ? new GeoPoint2((over.X + center.X + u.X * radius) / 2.0, (over.Y + center.Y + u.Y * radius) / 2.0)
                : (gripIndex == 0 || gripIndex == 3) && midway
                    ? center
                        + u * (kept + Dot(over - center, u) / 2.0)
                        + turnedAcross * (Dot(over - center, turnedAcross) / 2.0)
                : JogOn(center, radius, u, over, jog, jogged.GetDimstyleData().Dimjogang);
            jogged.JogPoint = new GeoPoint3(put.X, put.Y, jogged.JogPoint.Z);

            // The words' grip brings words short of the jog past its end as DIMTEDIT does, by the jog where it now is; it
            // leaves those near the arc where they are put. Level words (DIMTIH) stay.
            if (grip && gripIndex == 3 && jogged.Dimtmove == 0 && radius > 1E-12)
            {
                DxfDimStyleTableRecord data = ShownStyle(jogged);
                double distance = (words - center).Length;

                if (!data.Dimtih && distance > 1E-12)
                {
                    words = PastJog(jogged, data, radius, (words - center) / distance, words);
                }
            }

            jogged.TextPosition = new GeoPoint3(words.X, words.Y, jogged.TextPosition.Z);

            if (grip && gripIndex == 1)
            {
                SettleJoggedWords(jogged);
            }
        }

        /// <summary>
        /// Puts the words of a jogged radius where AutoCAD 2021 puts them once its drawn centre or its chord point was moved by
        /// a grip or by STRETCH, whatever DIMTMOVE says and whether they were put by hand or not: on the radius, a tenth of the
        /// way to the jog's end on it (the end away from the rim) as measured from where they stood. The drawn centre moved is
        /// measured by the jog where it now is; the chord point, before the radius turns. A radius of 30 with the jog ending
        /// 13.37 from the chord point and words 7.98 from it has them at 8.52; words put 16.7 from it, off the radius by 5.2,
        /// go to 8.48 (13.37 less 0.9 times their distance of 5.42 from the jog's end). Words past the jog's end come back to
        /// the chord point's side of it under the drawn centre's grip, and stay past it under the chord point's
        /// (<paramref name="keepSide"/>): 17 from the chord point and the jog ending 14.6 from it, they go to 16.76.
        /// </summary>
        internal static void SettleJoggedWords(DxfRadialDimensionLarge jogged, bool keepSide = false)
        {
            GeoPoint2 center = P2(jogged.Center);
            GeoPoint2 chord = P2(jogged.ChordPoint);
            double radius = (chord - center).Length;

            if (radius <= 1E-12)
            {
                return;
            }

            GeoVector2 u = (chord - center) / radius;
            var across = new GeoVector2(-u.Y, u.X);
            GeoPoint2 words = P2(jogged.TextPosition);

            // Words at their default place are recorded where they stand, off the radius for DIMTAD 1 and 4.
            if (jogged.UsingDefaultTextPosition)
            {
                words = center + u * Dot(words - center, u);
            }

            GeoPoint2 jog = P2(jogged.JogPoint);
            double end = Dot(jog - center, u) - JogReach(2.0 * Dot(jog - center, across), ShownStyle(jogged).Dimjogang);
            double way = keepSide && Dot(words - center, u) < end ? -1.0 : 1.0;
            GeoPoint2 at = center + u * (end + way * CadGrips.GripReach * (words - (center + u * end)).Length);
            jogged.TextPosition = new GeoPoint3(at.X, at.Y, jogged.TextPosition.Z);
        }
    }
}
