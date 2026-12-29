using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The pictures of the round dimensions, radius, diameter and angular, laid out from the style as AutoCAD 2021 lays them
    /// out: where the words stand by DIMTAD, DIMTVP, DIMJUST, DIMTIH and DIMTOH, what moves out where they do not fit (DIMATFIT,
    /// DIMTIX, DIMSOXD, DIMTOFL), the centre mark of DIMCEN, and the box of a DIMGAP below nought.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// Makes words placed by hand outside a circle default words again where a chord point's grip brought them within the
        /// default distance, as AutoCAD 2021 does under DIMTMOVE 0 and 1 and DIMATFIT 3: words 40 out of a radius of 30 come
        /// to 36, inside the 38.6 the style puts them at, and are its words again.
        /// </summary>
        internal static void ReturnWordsToDefault(DxfDimension dimension, GeoPoint2 center, double radius)
        {
            if (dimension.UsingDefaultTextPosition || dimension.Dimtmove == 2)
            {
                return;
            }

            DxfDimStyleTableRecord style = dimension.GetDimstyleData();

            // Under DIMATFIT 0 to 2 the default words go where the fit puts them, inside as a rule: placed words stay placed.
            if (style.Dimatfit != 3)
            {
                return;
            }

            Sizes(
                style,
                style.Dimscale,
                style.Dimtxt,
                out _,
                out double arrow,
                out double height,
                out double gap,
                out _,
                out _
            );
            var at = new GeoPoint2(dimension.TextPosition.X, dimension.TextPosition.Y);
            double distance = (at - center).Length;

            if (!(distance > radius))
            {
                return;
            }

            double along = (at.Y - center.Y) / distance;
            double room = gap;

            if (style.Dimtoh && Math.Abs(along) > 1E-9)
            {
                // Level words stand past their landing: two arrowheads, and on a line that runs down their height (DIMTAD 1, 4).
                room = (style.Dimtad == 1 || style.Dimtad == 4) && along < 0.0 ? height : 0.0;
            }
            else
            {
                bool diameter = dimension is DxfDiametricDimension;
                string words = Formatted(dimension, diameter ? 2.0 * radius : radius, DimensionPrefix(dimension));
                room += WordsWidth(style, words, height, out _) / 2.0;
            }

            if (distance < radius + 2.0 * arrow + room - 1E-9)
            {
                dimension.UsingDefaultTextPosition = true;
            }
        }

        /// <summary>
        /// The picture of a radius or a diameter, as AutoCAD 2021 draws it from where its line was put. Put outside the circle,
        /// the words stand there: the arrowhead outside the rim, pointing in, the line from its back to the words, and inside
        /// the line from the centre (or the far rim, with the far arrowhead outside it) to the rim where DIMTOFL is on, else the
        /// centre mark of DIMCEN. Put inside, DIMATFIT 3 keeps the words there, no nearer the rim than two arrowheads and DIMGAP,
        /// with one arrowhead inside the rim; DIMATFIT 0 to 2 put them in the middle of the radius line (of the diameter, at the
        /// centre between two arrowheads) where they fit, else outside past the rim, two arrowheads clear of it, the arrowheads
        /// outside too unless DIMATFIT 2 keeps them in. DIMTIX under DIMATFIT 3 puts the words outside next to the rim wherever the
        /// point was, as the fit does (a diameter's far arrowhead outside with them, on its line, where DIMTOFL is on, else the
        /// centre marked); under DIMATFIT 0 to 2 it keeps the words inside however tight the radius, the arrowhead going out
        /// with its short line where it does not fit with them.
        /// </summary>
        /// <remarks>
        /// A radius of 20 drawn with ISO-25's sizes and its line put 45 from the centre has its arrowhead from 20 to 22.5 out,
        /// its line from 22.5 on under the words and a line from the centre to the rim; put 8 from the centre, its arrowhead
        /// from 20 in to 17.5 and its line from 17.5 to past the words. The words stand on the line (DIMTAD 0, the line stopped
        /// short of them), above it as they read (1, 2, 3) or below (4); kept level (DIMTOH outside, DIMTIH inside) they stand on
        /// a level landing from the end of the line. <paramref name="placed"/> says the words were put by hand (DIMTEDIT): they
        /// stay where they are put along the line (under DIMATFIT 0 to 2 and DIMTMOVE 0 at the point itself inside the circle, the
        /// line whole to the arrowhead, and outside where the fit puts them past the rim, the arrowhead outside but for DIMATFIT 2:
        /// "R20" of a circle of 20 put 25 out stands 28.6 out; under DIMATFIT 3 no nearer the rim than the fit puts them). <paramref name="free"/> says they were put off it under DIMTMOVE 2: they stand
        /// at <paramref name="location"/> itself, turned along the line, and the line is drawn inside as though they were not
        /// there, from the centre (the back of the far arrowhead) to the back of the arrowhead inside the rim, broken where it
        /// runs through them. Words put past the rim stand no nearer it than two arrowheads and the gap and half their width (two
        /// arrowheads where they are level), so acad.dwt's "R20.0000" put 20.5 out stands 20.979 out; on a line exactly level the level words
        /// stand along it with no landing, and on an exactly upright one the landing runs left where the line runs down.
        /// Level words (DIMTAD 1 and 4) off a line that runs down keep the height of the words more room past two arrowheads, outside
        /// the rim and in; level words on a line within 15 degrees of level stand past the point with no landing, inside as outside.
        /// Whether the words fit a radius is the room their box takes along its line, grown by the gap (its width along a level
        /// line, the length the box reaches along a slanting one that DIMTIH keeps level): words on the line need the chord of
        /// the line through the box and an arrowhead and two gaps to stay in with the arrowhead out, and three arrowheads past the
        /// chord to keep the arrowhead in as well; "R15" of Arial 2.5 high keeps its words in from a radius of 10.5 and its
        /// arrowhead in from 14.74. A diameter's words on its line need the chord and two arrowheads and two gaps along it.
        /// </remarks>
        internal static List<DxfEntity> Radial(
            DxfDimStyleTableRecord style,
            double dimscale,
            double textHeight,
            GeoPoint2 center,
            double radius,
            GeoPoint2 chord,
            GeoPoint2 far,
            GeoPoint2 location,
            bool diameter,
            string words,
            bool placed = false,
            bool free = false,
            GeoVector2? direction = null,
            double? turned = null,
            double stood = 0.0
        ) =>
            RadialLaidOut(
                style,
                dimscale,
                textHeight,
                center,
                radius,
                chord,
                far,
                location,
                diameter,
                words,
                placed,
                free,
                out _,
                direction,
                turned,
                stood
            );

        /// <summary>
        /// <see cref="Radial"/>, and whether its words stand where the line was put, which AutoCAD 2021 records by flag 128 of
        /// group 70 (164 and 163 against 36 and 35). They do not where the fit (DIMATFIT 0 to 2 under DIMTMOVE 0) or DIMTIX put
        /// them, nor where the room next to the rim pushed them out: "R20" put 20.3 out of a circle of 20 stands 20.979 out, and
        /// is a 36. Words put inside are recorded as put even where they are held back from the rim.
        /// </summary>
        internal static List<DxfEntity> RadialLaidOut(
            DxfDimStyleTableRecord style,
            double dimscale,
            double textHeight,
            GeoPoint2 center,
            double radius,
            GeoPoint2 chord,
            GeoPoint2 far,
            GeoPoint2 location,
            bool diameter,
            string words,
            bool placed,
            bool free,
            out bool atPoint,
            GeoVector2? direction = null,
            double? turned = null,
            double stood = 0.0
        )
        {
            atPoint = false;
            // AutoCAD 2021 writes a second line at \X, and stands words parted so on their line, not above it; where it places
            // them itself along a line outside the circle it writes them as two, one over the line and one under it.
            bool parted = TrySplitDimensionX(words, out string over, out string under);
            words = parted ? over + "\\P" + under : words;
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
            GeoVector2 u = radius > 1E-12 ? (chord - center) / radius : direction ?? new GeoVector2(1.0, 0.0);
            double along = (location - center).X * u.X + (location - center).Y * u.Y;
            double aligned = Readable(Math.Atan2(u.Y, u.X));
            DxfMText text = (DxfMText)Words(style, default, aligned, height, words, scale);
            // The words laid out as high as the font measures them, past the height their text is written with.
            double written = height;
            double width = WordsWidth(style, words, height, out height);
            bool hasTicks = HasTicks(style);
            // AutoCAD 2021 draws the arrowhead of a radius, and that of a diameter at the point picked, with the second of the
            // two (DIMBLK2 under DIMSAH).
            string nearName = ArrowOf(style, DxfDimArrowFlag.SecondArrow);
            string farName = ArrowOf(style, DxfDimArrowFlag.FirstArrow);
            double trim = hasTicks || CadArrowheads.TakesNoRoom(nearName) ? 0.0 : arrow;
            double farTrim = hasTicks || CadArrowheads.TakesNoRoom(farName) ? 0.0 : arrow;

            if (free)
            {
                atPoint = !style.Dimtix;
                return FreeRadial(
                    style,
                    picture,
                    text,
                    center,
                    chord,
                    far,
                    location,
                    u,
                    aligned,
                    diameter,
                    width,
                    height,
                    gap,
                    arrow,
                    trim,
                    farTrim,
                    scale
                );
            }

            // Words turned to an angle of their own are laid out as level ones are, inside and outside, by their width as
            // though they were not turned, as AutoCAD 2021 draws them: "R6" turned 30 degrees stands past a landing.
            bool levelIn = style.Dimtih || turned.HasValue;
            bool levelOut = style.Dimtoh || turned.HasValue;
            // Turned words on a radius that lies level are not lifted off it, whatever DIMTAD says: they stand on the line, which
            // stops where it meets their box, turned and grown by the gap ("R10" 2.5 high turned 30 degrees, DIMGAP 0.625, its
            // middle 36 out along the x axis: the line ends 3.803 short of it, as AutoCAD 2021 draws it).
            bool lying = turned.HasValue && Math.Abs(u.Y) <= 1E-9;
            var words2 = new RoundWords(
                style,
                scale,
                height,
                gap,
                lying ? 2.0 * (Chord(width, height, gap, turned.Value) - gap) : width,
                turned.HasValue,
                stood,
                lying
            );
            var lines = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();
            bool arrowOut;
            bool farArrow = false;
            bool farOut = false;
            bool nearArrow = true;
            bool single = false;
            bool tixOut = false;
            bool pushedOut = false;
            // Words put past the rim that the room next to it pushed further out.
            bool pushedPast = false;
            bool textOut;
            double at;
            // Under DIMTMOVE 1 and DIMATFIT 2 or 3 DIMJUST 3 and 4 strip words pushed past the rim of their short lines too.
            bool stripped = style.Dimjust >= 3 && style.Dimtmove == 1 && style.Dimatfit >= 2;
            // DIMJUST 1 and 2 stand the words the fit places by the first extension line, a radius's centre or a diameter's far
            // end, or by the rim; 3 and 4, over an extension line, take no room on the dimension line.
            bool byFirst = style.Dimjust == 1;
            bool justified = byFirst || style.Dimjust == 2;
            bool overExtension = style.Dimjust >= 3;
            // Under 3 and 4 AutoCAD 2021 draws both dimension lines whatever DIMSD1 and DIMSD2 say.
            bool sd1 = style.Dimsd1 && !overExtension;
            bool sd2 = style.Dimsd2 && !overExtension;
            // Under DIMJUST 1 a radius whose words left no room for its arrowhead keeps it in, its line run to the rim.
            bool keptIn = false;
            // Under DIMJUST 1 AutoCAD 2021 takes a radius's lines the other way about through the fit and DIMTIX: DIMSD1 alone
            // takes nothing away, and DIMSD2 alone the line past the words with its arrowhead, or the line inside the circle.
            bool cutBySd2 = false;

            // Under DIMATFIT 0 to 2 a radius's words go where the fit puts them however far out the line was put, as AutoCAD 2021
            // draws them: "R20" put 35 out stands in the middle of the radius.
            bool fitted =
                !placed && style.Dimatfit != 3 && (style.Dimtmove == 0 || (style.Dimtix && style.Dimtmove == 2));

            bool pastRim = along >= radius - 1E-10;
            bool flatLine = Math.Abs(u.Y) <= 1E-9;

            // Level words off a line that runs down, DIMTAD 1 or 4: AutoCAD 2021 keeps room for one more line of words, their height,
            // past two arrowheads outside the rim and inside it, where DIMTAD 0 and a line running up keep the two: "R20" of Arial
            // 0.18 high put 20.3 out straight down, level, DIMTAD 1, has its landing 20.5438 out.
            bool lower = (style.Dimtad == 1 || style.Dimtad == 4) && u.Y < -1E-9;
            double beyond = levelOut && !flatLine ? 0.0 : words2.Beside;

            // The room the words take along the line: their box grown by the gap, as long as the box reaches along the line where
            // they are kept level across it (DIMTIH), and as the line runs through the box's middle.
            bool across = levelIn && !flatLine;
            double boxWidth = width + 2.0 * gap;
            double reachAlong = across ? boxWidth * Math.Abs(u.X) + (height + 2.0 * gap) * Math.Abs(u.Y) : boxWidth;
            double chordAlong = across ? 2.0 * Chord(width, height, gap, Math.Atan2(u.Y, u.X)) : boxWidth;

            // Words put by hand under DIMATFIT 0 to 2 (DIMTEDIT) stand at the point put inside the circle, the line whole from the
            // centre to the arrowhead, and past the rim where the fit puts them, the arrowhead outside but for DIMATFIT 2 keeping
            // it in: "R20" of a circle of 20 put 15 out stands 15 out, put 25 out 28.75 out.
            bool fitPlaced = placed && style.Dimatfit != 3 && style.Dimtmove == 0;

            if (fitPlaced)
            {
                single = false;
                textOut = pastRim;
                double needArrows =
                    hasTicks || (CadArrowheads.TakesNoRoom(nearName) && CadArrowheads.TakesNoRoom(farName))
                        ? 0.0
                        : 2.0 * arrow + 2.0 * gap;
                arrowOut =
                    pastRim && !(style.Dimatfit == 2 && (diameter ? 2.0 * radius >= needArrows : radius >= trim + gap));
                at = !pastRim
                    ? along
                    : Math.Max(
                        along,
                        radius
                            + (arrowOut ? 2.0 * arrow : trim)
                            + (levelOut && !flatLine ? (lower ? height : 0.0) : words2.Beside)
                    );
                farArrow = diameter;
                farOut = arrowOut;
                atPoint = true;
            }
            else if (pastRim && !fitted && !(style.Dimtix && !placed))
            {
                arrowOut = true;
                textOut = true;
                // Words put within the arrowhead's room of the rim stand where the fit would put them past it: AutoCAD 2021
                // keeps "R25" put 25.25 out where it stands put 33.9 out, its arrowhead and two gaps clear of the rim.
                at =
                    placed && style.Dimtmove != 0
                        ? along
                        : Math.Max(
                            along,
                            radius
                                + (
                                    levelOut && !flatLine
                                        ? 2.0 * arrow + (lower ? height : 0.0)
                                        : 2.0 * arrow + words2.Beside
                                )
                        );
                farArrow = diameter && style.Dimtofl;
                farOut = true;
                atPoint = (placed || !style.Dimtix) && at <= along + 1E-9;
                pushedPast = !atPoint;
                pushedOut =
                    !placed
                    && !atPoint
                    && WordsStayWithTheLine(
                        diameter ? 2.0 * radius : radius,
                        reachAlong,
                        chordAlong,
                        diameter
                            ? (
                                hasTicks || (CadArrowheads.TakesNoRoom(nearName) && CadArrowheads.TakesNoRoom(farName))
                                    ? 0.0
                                    : 2.0 * arrow + 2.0 * gap
                            )
                            : trim + 2.0 * gap
                    );
            }
            else if (!placed && style.Dimtix && !fitted && !overExtension)
            {
                arrowOut = true;
                textOut = true;
                tixOut = true;
                at =
                    radius
                    + (levelIn && !flatLine ? 2.0 * arrow + (lower ? height : 0.0) : 2.0 * arrow + words2.Beside);
                farArrow = diameter && style.Dimtofl;
                farOut = true;
            }
            // DIMTIX under DIMJUST 3 and 4 keeps the words inside, where the fit puts them.
            else if (placed || (!(style.Dimtix && overExtension) && (style.Dimatfit == 3 || style.Dimtmove == 1)))
            {
                arrowOut = false;
                textOut = false;
                single = true;
                at = Math.Min(
                    along,
                    radius - (levelIn && !flatLine ? 2.0 * arrow + (lower ? height : 0.0) : 2.0 * arrow + words2.Beside)
                );
                atPoint = !style.Dimtix || style.Dimtmove == 0;
            }
            else if (!diameter)
            {
                // The words fit where the radius takes them and a gap each side along the line, the arrowhead not counted, as
                // AutoCAD 2021 fits "R6" 4.03 wide in a radius of 6 and not "R5" in one of 5 (words kept level across a slanting line
                // take the box's reach along it); on the line (DIMTAD 0) they need the arrowhead and two gaps more to stay in
                // with the arrowhead going out, and three arrowheads past their chord to keep it in.
                bool on = words2.On(levelIn && !flatLine);
                double within = on ? chordAlong + trim + 2.0 * gap : reachAlong;
                double inside = on ? Math.Max(within, chordAlong + 3.0 * trim) : reachAlong;
                double fits = style.Dimatfit == 1 ? reachAlong : within;
                // Under DIMJUST 3 and 4 the words take no room: they go out, but for DIMATFIT 1, only where the radius does not
                // hold the arrowhead and two gaps ("R2.4" goes out under DIMASZ 2.5 and DIMGAP 0.625, "R4" does not).
                bool crowded = overExtension && !(radius > trim + 2.0 * gap + 1E-9);
                // DIMTIX keeps the words inside however tight the radius, the arrowhead going out where they leave it no room.
                textOut = !style.Dimtix && (overExtension ? crowded && style.Dimatfit != 1 : !(radius > fits + 1E-9));
                // Under DIMJUST 3 and 4 the arrowhead goes out only for words on the line or in a radius too small for it: "R5"
                // above the line of a radius of 5 keeps it in.
                arrowOut =
                    textOut ? !(style.Dimatfit == 2 && radius > trim + 2.0 * gap + 1E-9)
                    : overExtension ? crowded || (on && !(radius > inside + 1E-9))
                    : !(radius > inside + 1E-9);
                at =
                    textOut ? radius + (arrowOut ? 2.0 * arrow : trim) + beyond
                    : overExtension ? (radius - (crowded ? 0.0 : trim)) / 2.0
                    : (radius - (arrowOut && !(radius > within + 1E-9) ? 0.0 : trim)) / 2.0;

                if (!textOut && justified)
                {
                    // An arrowhead and a gap past the centre, or as far short of the rim, but no further over than the middle of
                    // the line mirrors: "R8" of a radius of 8 stands 5.25 out under DIMJUST 1 and 2.75 under 2. The room is the
                    // chord of the line through their box, and a tick's is twice DIMTSZ. Under DIMJUST 1 the arrowhead stays in.
                    double clear = arrow + gap + chordAlong / 2.0;
                    at = byFirst ? Math.Min(clear, radius - at) : Math.Max(radius - clear, at);
                    keptIn = byFirst && arrowOut && !(radius > within + 1E-9);
                    arrowOut = arrowOut && !byFirst;
                }
            }
            else
            {
                // The words take their width and a gap each side along the line; on it (DIMTAD 0) they take the arrowheads' room
                // and two gaps more as well, through their middle, as AutoCAD 2021 draws them: "%%c6" 4.357 wide fits a diameter of 6
                // under DIMATFIT 1, but with its arrowheads under DIMATFIT 0 not even one of 9.
                double needArrows =
                    hasTicks || (CadArrowheads.TakesNoRoom(nearName) && CadArrowheads.TakesNoRoom(farName))
                        ? 0.0
                        : 2.0 * arrow + 2.0 * gap;
                bool both =
                    2.0 * radius
                    > (
                        words2.On(levelIn && !flatLine)
                            ? chordAlong + 2.0 * arrow + (needArrows > 0.0 ? 2.0 * gap : 0.0)
                            : Math.Max(reachAlong, needArrows)
                    ) + 1E-9;
                // Under DIMJUST 3 and 4 the words take no room, as a radius's: only a diameter too small for its two arrowheads
                // and two gaps sends them out, DIMATFIT 1 keeping them in.
                bool crowded = overExtension && !(2.0 * radius > needArrows + 1E-9);
                textOut =
                    !style.Dimtix
                    && (
                        overExtension
                            ? crowded && style.Dimatfit != 1
                            : !both && !(style.Dimatfit == 1 && 2.0 * radius > reachAlong + 1E-9)
                    );
                // Under DIMJUST 3 and 4 the arrowheads go out where the diameter does not hold them, or where words on the line
                // leave them no room but leave some of the line to show, DIMATFIT 2 or not.
                arrowOut = overExtension
                    ? crowded
                        || (
                            words2.On(levelIn && !flatLine)
                            && chordAlong / 2.0 < radius - 1e-9
                            && chordAlong / 2.0 + trim > radius + 1e-9
                        )
                    : !both && !(style.Dimatfit == 2 && 2.0 * radius >= needArrows && !style.Dimtix);
                at = !textOut ? 0.0 : radius + (arrowOut ? 2.0 * arrow : trim) + beyond;

                if (!textOut && justified)
                {
                    // As a radius's, the far end its first: "%%c40" above a diameter of 40 stands 13.1 from the centre.
                    double clear = Math.Max(0.0, radius - arrow - gap - chordAlong / 2.0);
                    at = byFirst ? -clear : clear;
                }
                farArrow = true;
                farOut = arrowOut;
            }

            // Words kept level on a line exactly level are the words that stand along it: no landing, as AutoCAD 2021 draws them.
            bool level = (textOut && !tixOut ? levelOut : levelIn) && !flatLine;
            GeoPoint2 knee = center + u * at;
            GeoPoint2 back = arrowOut ? (textOut || diameter ? chord + u * trim : chord) : chord - u * trim;
            GeoPoint2 wordsAt;
            double angle = aligned;

            if (textOut && !pastRim && !tixOut)
            {
                // Moved out past the rim: the line from the rim (or the back of an arrowhead outside) to the words.
                double clear = arrowOut ? 2.0 * arrow : trim;
                GeoPoint2 bend = chord + u * clear;
                GeoPoint2 start = arrowOut ? back : chord;
                wordsAt = words2.Along(lines, start, bend, u, level, true, ref angle, clearOfBend: true);
            }
            else if (textOut)
            {
                // The line of words outside with the arrowhead in starts at the rim, past the arrowhead.
                int before = lines.Count;
                wordsAt = words2.Along(
                    lines,
                    arrowOut ? back : chord,
                    knee,
                    u,
                    level,
                    !tixOut,
                    ref angle,
                    clearOfBend: false,
                    pushed: pushedOut && !overExtension
                );

                // Under DIMJUST 3 and 4 AutoCAD 2021 draws no line out to words pushed past the rim, only the arrowhead's short
                // line, to twice its length out, and a level landing. Words turned along the line and standing off it keep it.
                // Under DIMTMOVE 1 and DIMATFIT 2 or 3 there is no short line either, whichever side of the line they stand.
                if (pushedPast && overExtension && (stripped || level || words2.On(level)) && lines.Count > before)
                {
                    lines.RemoveRange(before, level ? lines.Count - before - 1 : lines.Count - before);

                    if (arrow > 1E-12 && !stripped)
                    {
                        lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(chord + u * trim, chord + u * (2.0 * arrow)));
                    }
                }
            }
            else if (single)
            {
                // Inside where they were put: the line from the back of the arrowhead in to the words. Where they stand on it
                // (DIMTAD 0) in a diameter, DIMSD2 leaves the arrowhead out and the line in, as AutoCAD 2021 draws it.
                if (diameter && sd2 && words2.On(level))
                {
                    nearArrow = false;
                }

                wordsAt = words2.Along(
                    lines,
                    back,
                    knee,
                    -u,
                    level,
                    false,
                    ref angle,
                    clearOfBend: false,
                    lineLength: style.Dimtmove == 1 ? double.PositiveInfinity : (diameter ? 2.0 * radius : radius),
                    leftTheLine: style.Dimtmove == 1
                        && along < -1E-9
                        && (!diameter || (location - center).Length > radius + 1E-9)
                );
            }
            else if (diameter && !arrowOut)
            {
                // Inside between two arrowheads: the line from the back of one to the back of the other, broken about words on it.
                double dle = hasTicks ? Math.Max(0.0, style.Dimdle) * scale : 0.0;
                GeoPoint2 farBack = dle > 0.0 ? far - u * dle : far + u * farTrim;
                GeoPoint2 nearBack = dle > 0.0 ? chord + u * dle : back;

                if (sd1 && sd2)
                {
                    var scratch = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();
                    wordsAt = words2.Centred(scratch, farBack, nearBack, knee, u, level, ref angle);
                    nearArrow = false;
                    farArrow = false;
                }
                else if (sd1 || sd2)
                {
                    var halves = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();
                    wordsAt = words2.Centred(
                        halves,
                        dle > 0.0 ? far : farBack,
                        dle > 0.0 ? chord : nearBack,
                        knee,
                        u,
                        level,
                        ref angle
                    );

                    if (halves.Count == 2)
                    {
                        if (sd1)
                        {
                            if (dle > 0.0)
                            {
                                lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(chord, chord + u * dle));
                            }

                            lines.Add(halves[1]);
                            farArrow = false;
                        }
                        else
                        {
                            if (dle > 0.0)
                            {
                                lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(far, far - u * dle));
                            }

                            lines.Add(halves[0]);
                            nearArrow = false;
                        }
                    }
                    else if (dle > 0.0)
                    {
                        lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(farBack, nearBack));
                    }
                    else
                    {
                        lines.AddRange(halves);
                    }
                }
                else
                {
                    int before = lines.Count;
                    wordsAt = words2.Centred(lines, farBack, nearBack, knee, u, level, ref angle);

                    // Under DIMJUST 3 and 4 words that take all of the line leave it whole.
                    if (overExtension && lines.Count == before)
                    {
                        lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(farBack, nearBack));
                    }
                }
            }
            else if (diameter)
            {
                // Inside with the arrowheads outside: the words at the centre, DIMTOFL's line through from rim to rim, broken
                // about words on it (DIMTAD 0) as AutoCAD 2021 breaks it, a gap clear of them.
                var through = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();
                wordsAt = words2.Centred(through, far, chord, center, u, level, ref angle);

                // DIMTIX words that take all of the line leave it whole, as they do a radius's, and so do those of DIMJUST 3 and 4.
                if ((style.Dimtix || overExtension) && through.Count == 0)
                {
                    through.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(far, chord));
                }

                if (style.Dimtofl)
                {
                    lines.AddRange(through);
                }
            }
            else
            {
                // In the middle of the radius line, which runs whole from the centre to the arrowhead.
                int before = lines.Count;
                double dle = hasTicks && !arrowOut ? Math.Max(0.0, style.Dimdle) * scale : 0.0;
                bool splitDle = dle > 0.0 && !arrowOut && sd1;
                GeoPoint2 startAt = splitDle ? center : (dle > 0.0 ? center - u * dle : center);
                GeoPoint2 endAt =
                    splitDle ? chord
                    : dle > 0.0 ? chord + u * dle
                    : keptIn ? chord
                    : back;
                wordsAt = words2.Centred(lines, startAt, endAt, knee, u, level, ref angle);

                // DIMTIX words on the line that take all of it leave it whole; the arrowhead outside, DIMTOFL off, no line at all.
                // So does a box of words under DIMJUST 3 and 4 that reaches behind the centre.
                if (overExtension && at < chordAlong / 2.0)
                {
                    lines.RemoveRange(before, lines.Count - before);
                }

                if ((style.Dimtix || (overExtension && at < chordAlong / 2.0)) && lines.Count == before)
                {
                    lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(startAt, endAt));
                }

                // Words under DIMJUST 1 that reach over the arrowhead kept inside have the line from its back to their end.
                double past = at + chordAlong / 2.0;

                if (byFirst && !sd2 && !keptIn && !textOut && words2.On(levelIn && !flatLine) && past > radius - trim)
                {
                    lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(center + u * (radius - trim), center + u * past));
                }

                if (arrowOut && !style.Dimtofl)
                {
                    lines.RemoveRange(before, lines.Count - before);
                }
                else if (byFirst && !arrowOut && sd2 && !sd1 && words2.On(levelIn && !flatLine))
                {
                    if (lines.Count - before == 2)
                    {
                        lines.RemoveAt(before + 1);
                    }

                    cutBySd2 = true;
                }
                else if (!arrowOut && sd1 && !byFirst && lines.Count - before == 2)
                {
                    lines.RemoveAt(before);

                    if (dle > 0.0)
                    {
                        lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(chord, chord + u * dle));
                    }
                }
                else if (splitDle && lines.Count - before == 1)
                {
                    lines[before] = new KeyValuePair<GeoPoint2, GeoPoint2>(center - u * dle, chord + u * dle);
                }
            }

            // DIMTIX under DIMJUST 3 and 4 leaves no line beside words standing off it, as AutoCAD 2021 draws them.
            if (overExtension && style.Dimtix && !placed && !fitted && !words2.On(levelIn && !flatLine))
            {
                lines.Clear();
            }

            // Under DIMJUST 1 a radius has no arrowhead where its words stand inside at the point put, past the rim under
            // DIMTMOVE 2 or DIMTIX, or on its line pushed past the rim. A tick stays.
            if (byFirst && !diameter && !hasTicks)
            {
                nearArrow = !(
                    cutBySd2
                    || single
                    || (textOut && (style.Dimtmove == 2 || tixOut))
                    || (pushedOut && words2.On(level))
                );
            }

            // Words put past the rim by hand whose arrowhead DIMATFIT 2 keeps inside have its line inside too, DIMTOFL off or not.
            bool drawnIn = style.Dimtofl || (fitPlaced && textOut && !arrowOut);

            // The line the other side of the circle: from the centre, or the far rim, to the rim (DIMTOFL).
            if (drawnIn && textOut && !(byFirst && !diameter && sd2 && tixOut))
            {
                GeoPoint2 inner = arrowOut ? chord : chord - u * trim;
                GeoPoint2 from = diameter ? (farOut ? far : far + u * farTrim) : center;
                lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(from, inner));
            }

            if (
                farArrow
                && farOut
                && !(pushedPast && stripped)
                && arrow > 1E-12
                && !hasTicks
                && !CadArrowheads.TakesNoRoom(farName)
            )
            {
                lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(far - u * arrow, far - u * (2.0 * arrow)));
            }

            // The short line the arrowhead outside stands on, where the words stand inside the diameter.
            if (arrowOut && !textOut && arrow > 1E-12 && !hasTicks && !CadArrowheads.TakesNoRoom(nearName))
            {
                lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(chord + u * arrow, chord + u * (2.0 * arrow)));
            }

            // A radius or a diameter with both its dimension lines suppressed, DIMSD1 and DIMSD2 (the palette's Dim line Off),
            // keeps neither line nor arrowhead, its words inside or outside, as AutoCAD 2021 draws it; not under DIMJUST 3 and 4.
            if (sd1 && sd2)
            {
                lines.Clear();
                nearArrow = false;
                farArrow = false;
            }

            foreach (KeyValuePair<GeoPoint2, GeoPoint2> line in lines)
            {
                if (radius <= 1E-12 && (line.Value - line.Key).Length <= 1E-12)
                {
                    continue;
                }

                picture.Add(
                    Tag(
                        Lined(new DxfLine(P3(line.Key), P3(line.Value)), style.Dimclrd, style.Dimlwd, style.Dimltype),
                        RadialParts(line.Key, line.Value, center, u, diameter)
                    )
                );
            }

            if (nearArrow)
            {
                AddArrow(picture, style, DxfDimArrowFlag.SecondArrow, chord, arrowOut ? -u : u, arrow);
            }

            if (farArrow)
            {
                AddArrow(picture, style, DxfDimArrowFlag.FirstArrow, far, farOut ? u : -u, arrow);
            }

            if (parted)
            {
                wordsAt = words2.Standing;
            }

            text.Location = P3(wordsAt);
            text.Rotation = angle < 0.0 ? angle + 2.0 * Math.PI : angle;
            picture.Add(text);
            AddFrame(picture, style, wordsAt, angle, width, height, gap);

            if (parted && !placed && textOut && !level)
            {
                var up = new GeoVector2(-Math.Sin(angle), Math.Cos(angle));
                WordsWidth(style, over, written, out double overHeight);
                WordsWidth(style, under, written, out double underHeight);
                text.Contents = BlockWords(style, over);
                text.Location = P3(wordsAt + up * (gap + overHeight / 2.0));
                var second = (DxfMText)Words(style, default, angle, written, under, scale);
                second.Location = P3(wordsAt - up * (gap + underHeight / 2.0));
                picture.Add(second);
                // The record holds the point of the line between the two.
                RecordWordsBy(text, wordsAt);
            }

            // AutoCAD 2021 records words standing off their line by the point of the line they stand by: "R20" above a
            // radius's line put 40 out at 30 degrees under DIMTAD 1 writes (34.641, 20) as group 11, its middle 0.18 above.
            if ((words2.Standing - wordsAt).Length > 1E-12)
            {
                RecordWordsBy(text, words2.Standing);
            }

            // The centre mark where the line stands outside and none is drawn through the circle.
            if ((textOut || (arrowOut && !diameter)) && !drawnIn)
            {
                AddCenterMark(picture, style, center, radius, scale);
            }

            picture.Add(Definition(diameter ? far : center));
            picture.Add(Definition(chord));
            return picture;
        }

        /// <summary>
        /// Whether the words of a radius or a diameter put out past the rim stand with the line, on its landing (they fit the
        /// line and the arrowheads do not take their place), rather than above a landing of their own. AutoCAD 2021 fits the
        /// words and the arrowheads to the line (<paramref name="line"/>, the radius or the diameter) the way it does for
        /// DIMATFIT 3: the words fit where the line is longer than the room they reach along it
        /// (<paramref name="reach"/>), the arrowheads where it is longer than <paramref name="arrows"/>, both where it is
        /// longer than the arrowheads and the chord of the line through the words' box (<paramref name="chord"/>). Where both
        /// fit, or the arrowheads fit and are the larger of the two (a tie goes to them), the words stand above their own
        /// landing: with Arial 2.5 high and DIMASZ 2.5, "R8" at 60 degrees stands on the landing and "R10" at 45 above one,
        /// "%%c6" straight up on it and "%%c7" above one.
        /// </summary>
        private static bool WordsStayWithTheLine(double line, double reach, double chord, double arrows)
        {
            if (!(line > reach + 1E-9) || line > chord + arrows + 1E-9)
            {
                return false;
            }

            return !(line > arrows + 1E-9 && arrows >= reach - 1E-9);
        }

        /// <summary>
        /// The picture of a radius or a diameter whose words were put off its line under DIMTMOVE 2, as AutoCAD 2021 draws it:
        /// the words at their point, turned along the line, or level under DIMTIH; the line inside from the centre, or the back
        /// of the far arrowhead, to the back of the arrowhead inside the rim, taken out where it runs through them for DIMGAP and
        /// half their width either side, or as much of it as runs through their box grown by DIMGAP where they are level. A
        /// diameter of 40 at 30 degrees with "%%c40" put 8 out along its line has its line from 17.5 back to 4.229 and from
        /// 11.771 on to 17.5.
        /// </summary>
        private static List<DxfEntity> FreeRadial(
            DxfDimStyleTableRecord style,
            List<DxfEntity> picture,
            DxfMText text,
            GeoPoint2 center,
            GeoPoint2 chord,
            GeoPoint2 far,
            GeoPoint2 location,
            GeoVector2 u,
            double angle,
            bool diameter,
            double width,
            double height,
            double gap,
            double arrow,
            double trim,
            double farTrim,
            double scale
        )
        {
            GeoPoint2 from = diameter ? far + u * farTrim : center;
            var lines = new List<KeyValuePair<GeoPoint2, GeoPoint2>>
            {
                new KeyValuePair<GeoPoint2, GeoPoint2>(from, chord - u * trim),
            };
            // Under DIMJUST 1 a radius's words ahead of its centre leave the arrowhead out, and its line outside; a tick stays.
            bool headless = !diameter && style.Dimjust == 1 && !HasTicks(style) && Dot(location - center, u) > 0.0;
            double across = Cross(u, location - center);
            bool onLine = Math.Abs(across) < height / 2.0 + gap;
            double along = (location - center).X * u.X + (location - center).Y * u.Y;
            double reach = (chord - center).Length;
            // The stretch of the line their box grown by the gap takes: words turned along it take their width and a gap either
            // side of their middle.
            double enters = along - width / 2.0 - gap;
            double leaves = along + width / 2.0 + gap;

            // DIMTIH keeps free words level, inside the circle or out, as AutoCAD 2021 draws them whatever DIMTOH says.
            if (style.Dimtih)
            {
                angle = 0.0;

                // Level words stand on a slanting line wherever it runs through their box grown by the gap, which is further off
                // than the box's half height: a diameter of 40 at 30 degrees with "%%c40" put 6 out at 240 degrees, 3 off the line,
                // has its line broken about them (the box reaches 3.5 across it), and AutoCAD 2021 breaks it by the length the words
                // take (below) about the middle of what the line takes of their box, not about the foot of their middle.
                if (LineThroughBox(u, location - center, width / 2.0 + gap, height / 2.0 + gap, out enters, out leaves))
                {
                    onLine = true;
                    along = (enters + leaves) / 2.0;
                }
                else
                {
                    onLine = false;
                }
            }

            double lineAngle = Math.Atan2(u.Y, u.X);
            double half = style.Dimtih ? Chord(width, height, gap, angle - lineAngle) : width / 2.0 + gap;
            // Over a rim from outside, or inside reaching the rim (a diameter's the back of its arrowhead); over a radius's
            // centre by half their width, the gap and an arrowhead, level or not (AutoCAD 2021 pushes "R25" put 6 out under
            // DIMASZ 2.5, not 7), but not once they stand behind it: where their box takes the line from a quarter of a unit
            // behind the centre to an arrowhead and a half past it ("R8" and "R20" put every 0.5 along and across the line,
            // level and turned, 6 differing of 340; before, words 6 behind the centre pushed the arrowhead out too). Behind the
            // centre means behind it by any length: a radius of 20 with "R20" level put 4 behind it and on its line, whose box
            // takes the line to 0.25 short of the centre, keeps the arrowhead in, and one whose box reaches 0.011 past it pushes
            // it out (0.066 short keeps it; td3: 6 differing of 760 down to 0). Words whose point is within two arrowheads of the
            // centre push it out as well, where the box takes the line further out than an arrowhead and a half: "R20" put 4
            // along and 3 across (5.0 from the centre) pushes the arrowhead out, put 5 along (5.83) or 2 across and 5 along (5.39)
            // does not.
            bool overRim = along - half <= reach && along + half >= (diameter ? reach - trim : reach);
            bool overFarRim = diameter && along + half >= -reach && along - half <= -(reach - farTrim);
            bool pushed =
                onLine
                && (
                    overRim
                    || overFarRim
                    || (
                        !diameter
                        && leaves >= -1E-9
                        && (enters <= 1.5 * trim || (location - center).Length <= 2.0 * trim + 1E-9)
                    )
                );

            if (pushed)
            {
                // Words on the line over a rim, or over a radius's centre, put the arrowheads outside, pointing in, each on a
                // line an arrowhead long; DIMTOFL runs the line whole from the centre, or the far rim, to the rim, else the
                // centre is marked. AutoCAD 2021 draws "R20" so put 1 out under ISO-25 and 19.4 to 20.6 out under acad.dwt's
                // Standard; put 8 out the arrowhead stays inside and the line is broken about the words.
                lines = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();

                if (style.Dimtofl)
                {
                    lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(diameter ? far : center, chord));
                }

                if (trim > 0.0 && !headless)
                {
                    lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(chord + u * trim, chord + u * (2.0 * trim)));
                }

                if (diameter && farTrim > 0.0)
                {
                    lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(far - u * farTrim, far - u * (2.0 * farTrim)));
                }
            }
            else if (onLine && (diameter || leaves > 1E-9))
            {
                // A radius's line starts at the centre: words whose box takes the line only behind it leave it whole.
                GeoPoint2 foot = center + u * along;
                lines = Broken(lines, foot, u, half);

                // Words reaching past the back of a radius's arrowhead short of the rim: AutoCAD 2021 still draws the line
                // from the back of the arrowhead out to their end, over the arrowhead.
                if (along + half > reach - trim && along - half < reach - trim)
                {
                    lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(chord - u * trim, foot + u * half));
                }
            }

            // Both dimension lines suppressed leave the words, their frame and the centre mark alone here too, but under
            // DIMJUST 3 and 4, which draw them.
            bool bare = style.Dimsd1 && style.Dimsd2 && style.Dimjust < 3;

            if (bare)
            {
                lines.Clear();
            }

            foreach (KeyValuePair<GeoPoint2, GeoPoint2> line in lines)
            {
                if ((chord - center).Length <= 1E-12 && (line.Value - line.Key).Length <= 1E-12)
                {
                    continue;
                }

                picture.Add(
                    Tag(
                        Lined(new DxfLine(P3(line.Key), P3(line.Value)), style.Dimclrd, style.Dimlwd, style.Dimltype),
                        RadialParts(line.Key, line.Value, center, u, diameter)
                    )
                );
            }

            if (!bare)
            {
                if (!headless)
                {
                    AddArrow(picture, style, DxfDimArrowFlag.SecondArrow, chord, pushed ? -u : u, arrow);
                }

                if (diameter)
                {
                    AddArrow(picture, style, DxfDimArrowFlag.FirstArrow, far, pushed ? u : -u, arrow);
                }
            }

            text.Location = P3(location);
            text.Rotation = angle < 0.0 ? angle + 2.0 * Math.PI : angle;
            picture.Add(text);
            AddFrame(picture, style, location, angle, width, height, gap);

            if (pushed && !style.Dimtofl)
            {
                AddCenterMark(picture, style, center, reach, scale);
            }

            picture.Add(Definition(diameter ? far : center));
            picture.Add(Definition(chord));
            return picture;
        }

        /// <summary>
        /// The centre mark of DIMCEN about a centre, along the axes: a cross DIMCEN long each way, and where DIMCEN is below
        /// nought centre lines from twice its length out to its length past the rim, where the radius is over twice it, as AutoCAD
        /// 2021 draws them.
        /// </summary>
        private static void AddCenterMark(
            List<DxfEntity> picture,
            DxfDimStyleTableRecord style,
            GeoPoint2 center,
            double radius,
            double scale
        )
        {
            double mark = Math.Abs(style.Dimcen) * scale;

            if (mark <= 0.0)
            {
                return;
            }

            var x = new GeoVector2(1.0, 0.0);
            var y = new GeoVector2(0.0, 1.0);
            picture.Add(
                Tag(
                    Lined(new DxfLine(P3(center - x * mark), P3(center + x * mark)), style.Dimclre, style.Dimlwe),
                    CadStylePart.CentreMark
                )
            );
            picture.Add(
                Tag(
                    Lined(new DxfLine(P3(center - y * mark), P3(center + y * mark)), style.Dimclre, style.Dimlwe),
                    CadStylePart.CentreMark
                )
            );

            if (style.Dimcen < 0.0 && CentreLinesFit(radius, mark))
            {
                foreach (GeoVector2 way in new[] { -x, x, -y, y })
                {
                    picture.Add(
                        Tag(
                            Lined(
                                new DxfLine(P3(center + way * (2.0 * mark)), P3(center + way * (radius + mark))),
                                style.Dimclre,
                                style.Dimlwe
                            ),
                            CadStylePart.CentreMark
                        )
                    );
                }
            }
        }

        /// <summary>
        /// The box of a DIMGAP below nought round the words: four lines DIMGAP clear of them, from the lower left as they read,
        /// as AutoCAD 2021 draws it; none where DIMGAP is nought or more.
        /// </summary>
        private static void AddFrame(
            List<DxfEntity> picture,
            DxfDimStyleTableRecord style,
            GeoPoint2 at,
            double angle,
            double width,
            double height,
            double gap
        )
        {
            if (!(style.Dimgap < 0.0))
            {
                return;
            }

            foreach (DxfLine side in Frame(at, angle, width, height, gap))
            {
                picture.Add(Tag(Lined(side, style.Dimclrd, style.Dimlwd), CadStylePart.TextFrame));
            }
        }

        /// <summary>
        /// Which half of a radius or a diameter's line a segment is part of, for the entities of a sample: all of a radius's line is
        /// the first (the line to its arrowhead at the rim); a diameter's first half runs from its centre to the rim the first
        /// arrowhead is on, the second the other way; a segment across the centre is both. Null where nothing is tagged.
        /// </summary>
        private static CadStylePart[] RadialParts(
            GeoPoint2 a,
            GeoPoint2 b,
            GeoPoint2 center,
            GeoVector2 u,
            bool diameter
        )
        {
            if (!Tagging || !diameter)
            {
                return Tagging ? new[] { CadStylePart.DimensionLine1 } : null;
            }

            double ta = Dot(a - center, u);
            double tb = Dot(b - center, u);
            double eps = 1E-9 * Math.Max(1.0, (a - b).Length);
            return Math.Min(ta, tb) >= -eps ? new[] { CadStylePart.DimensionLine1 }
                : Math.Max(ta, tb) <= eps ? new[] { CadStylePart.DimensionLine2 }
                : new[] { CadStylePart.DimensionLine1, CadStylePart.DimensionLine2 };
        }

        /// <summary>
        /// Which half of an angle's dimension arc an arc from one angle to another is part of, for the entities of a sample: the
        /// first before the angle <paramref name="middle"/>, the second after it, both for an arc across it. Null where nothing is tagged.
        /// </summary>
        private static CadStylePart[] ArcParts(double from, double to, double middle)
        {
            if (!Tagging)
            {
                return null;
            }

            const double Eps = 1E-9;
            return Math.Max(from, to) <= middle + Eps ? new[] { CadStylePart.DimensionLine1 }
                : Math.Min(from, to) >= middle - Eps ? new[] { CadStylePart.DimensionLine2 }
                : new[] { CadStylePart.DimensionLine1, CadStylePart.DimensionLine2 };
        }

        /// <summary>The four sides of the box round words centred on a point, turned to an angle, a gap clear of them.</summary>
        internal static List<DxfLine> Frame(GeoPoint2 at, double angle, double width, double height, double gap)
        {
            var x = new GeoVector2(Math.Cos(angle), Math.Sin(angle)) * (width / 2.0 + gap);
            var y = new GeoVector2(-Math.Sin(angle), Math.Cos(angle)) * (height / 2.0 + gap);
            GeoPoint2[] corners = { at - x - y, at + x - y, at + x + y, at - x + y };
            var sides = new List<DxfLine>();

            for (int i = 0; i < 4; i++)
            {
                sides.Add(new DxfLine(P3(corners[i]), P3(corners[(i + 1) % 4])));
            }

            return sides;
        }

        /// <summary>
        /// Where the words of a round dimension stand about a line, from DIMTAD, DIMTVP and the gap: on it, above it as they read,
        /// or below; and kept level, on a level landing.
        /// </summary>
        private sealed class RoundWords
        {
            private readonly int _tad;
            private readonly double _lift;
            private readonly double _onOffset;
            private readonly double _gap;
            private readonly double _width;
            private readonly double _height;
            private readonly bool _box;
            private readonly double _arrow;
            private readonly bool _bendRecorded;
            private readonly bool _turned;
            private readonly double _stood;

            internal RoundWords(
                DxfDimStyleTableRecord style,
                double scale,
                double height,
                double gap,
                double width,
                bool turned = false,
                double stood = 0.0,
                bool lying = false
            )
            {
                _turned = turned;
                _stood = stood;
                _arrow = ArrowSize(style, scale);
                _bendRecorded = style.Dimtmove == 1;
                _tad = lying ? 0 : style.Dimtad;
                _box = style.Dimgap < 0.0;
                _gap = gap;
                _width = width;
                _height = height;
                _lift = gap + height / 2.0 + (_box ? gap : 0.0);

                // DIMTVP with DIMTAD 0: the words that far above the line, times their height; from 0.7 up they stand off it.
                if (_tad == 0 && Math.Abs(style.Dimtvp) >= 0.7)
                {
                    _tad = 1;
                    _lift = style.Dimtvp * height;
                }
                else if (_tad == 0)
                {
                    _onOffset = style.Dimtvp * height;
                }
            }

            /// <summary>How far past the bend the middle of words beside a line stands: DIMGAP and half their width.</summary>
            internal double Beside => _gap + _width / 2.0;

            /// <summary>The point of their line or landing the words last laid out stand by: their middle without their lift off it.</summary>
            internal GeoPoint2 Standing { get; private set; }

            /// <summary>Whether the words stand on the line: DIMTAD 0, and for words kept level inside, DIMTAD 1 and 4 as well.</summary>
            internal bool On(bool levelInside) => _tad == 0 || (levelInside && (_tad == 1 || _tad == 4));

            private double Side => _tad == 4 ? -1.0 : 1.0;

            /// <summary>
            /// Whether level words inside a radius or a diameter (DIMTAD 1 and 4) keep to its line, standing level with a landing an
            /// arrowhead long, or leave it for a wider landing, above or below. AutoCAD 2021 keeps them where the line, whole, has
            /// room for two arrowheads, 0.3 of an arrowhead more as the line leans from upright (over the first 22 degrees), 1.125
            /// of the words' height on a line that runs down and, on a slanting line, the width of the words times the cosine of
            /// its lean (0.3 plus 0.65 of the cosine more, 0.4 on a line that runs down) and a gap times the cosine and a quarter:
            /// a radius of 8 with "R8" (4.04 wide) at 30 degrees does not keep them (it would need 5.75 + 3.02 + 0.7), at 60
            /// degrees it does (5.75 + 1.26 + 0.47). On a line within 15 degrees of level only two arrowheads and the height
            /// count. Fitted over the 17 000 pictures of t9, t10 and t11 (words "R5" to "R55.5555", DIMASZ 1.5 to 4, DIMGAP 0.3
            /// to 1.5, DIMTXT 1.8 to 3.5, at 20 to 340 degrees): 244 of them it gets wrong where the width and a gap times the
            /// cosine got 758 (the pictures that differed from AutoCAD's: 34 of 1 292, 216 of 6 438 and 554 of 9 460 before, 19,
            /// 80 and 140 now). A line within 15 degrees of level of exactly that length does not keep them: a radius of 5 under
            /// DIMASZ 2.5 or of 8 under DIMASZ 4, put at half the radius 10, 170, 190 and 350 degrees, with words 1.8, 2.5 and 3.5
            /// high, left them off the line 14 times of 16 (the two that kept them are float noise in AutoCAD); steeper, at 90
            /// degrees, all 4 kept them.
            /// </summary>
            private bool KeepsToLine(double lineLength, double across, bool runsDown, bool nearlyLevel)
            {
                // The lean from upright takes the room in over its first 22 degrees (a line more upright than that keeps its words
                // with little more than the two arrowheads).
                double ramp = Math.Min(1.0, across / 0.375);
                double need = nearlyLevel
                    ? 2.0 * _arrow + (runsDown ? _height : 0.0)
                    : 2.0 * _arrow
                        + 0.3 * _arrow * ramp
                        + (runsDown ? 1.125 * _height : 0.0)
                        + _width * across * (0.3 + across * (runsDown ? 0.4 : 0.65))
                        + _gap * (across + 0.25 * ramp);
                return nearlyLevel ? lineLength > need + 1E-9 : !(lineLength < need - 1E-9);
            }

            /// <summary>
            /// Words at the end of a line from <paramref name="start"/> that runs <paramref name="way"/> to <paramref name="bend"/>:
            /// along it, on it (the line stopped a gap short of them) or beside it (run on under them); or kept level on a landing.
            /// <paramref name="lineLength"/> is the length of the whole line the words are inside, the radius or the diameter, for
            /// level words under DIMTAD 1 and 4 inside it: they keep to the line only where it has the room (see
            /// <see cref="KeepsToLine"/>), else they stand above a landing.
            /// </summary>
            internal GeoPoint2 Along(
                List<KeyValuePair<GeoPoint2, GeoPoint2>> lines,
                GeoPoint2 start,
                GeoPoint2 bend,
                GeoVector2 way,
                bool level,
                bool outside,
                ref double angle,
                bool clearOfBend,
                bool pushed = false,
                double lineLength = double.PositiveInfinity,
                bool leftTheLine = false
            )
            {
                // Level words pushed out past the rim by the room next to it stand on their landing under DIMTAD 1 and 4 as under 0.
                // Level words turned to an angle of their own stand past their landing as words on the line do, whatever DIMTAD
                // says, as AutoCAD 2021 draws them.
                bool on = On(level && !outside) || (level && (_turned || (pushed && (_tad == 1 || _tad == 4))));
                bool nearly = Math.Abs(way.Y) < Math.Sin(Math.PI / 12.0) - 1E-9;
                bool inside =
                    level
                    && !_turned
                    && !outside
                    && (_tad == 1 || _tad == 4)
                    && (leftTheLine || !double.IsPositiveInfinity(lineLength));

                if (inside)
                {
                    // way runs from the words toward the centre, so a line that runs down has way.Y above nought.
                    on = !leftTheLine && KeepsToLine(lineLength, Math.Abs(way.X), way.Y > 1E-9, nearly);
                }

                bool wide = inside && !on && !nearly && !leftTheLine;

                if (level)
                {
                    angle = 0.0;
                    // On an upright line the landing runs left where the line runs down, right where it runs up, as AutoCAD 2021
                    // lands it.
                    double flat =
                        way.X < -1E-9 ? -1.0
                        : way.X > 1E-9 ? 1.0
                        : way.Y < 0.0 ? -1.0
                        : 1.0;
                    // Words put beside their landing stay on the side and as far along as they were.
                    var x = new GeoVector2(
                        _stood < 0.0 ? -1.0
                            : _stood > 0.0 ? 1.0
                            : flat,
                        0.0
                    );
                    var up = new GeoVector2(0.0, 1.0);

                    if ((bend - start).Length > 1E-12)
                    {
                        lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(start, bend));
                    }

                    // On a line within 15 degrees of level (not exactly 15), outside or inside for words on the line, as AutoCAD 2021
                    // draws them: words on it have no landing, standing a gap past the bend, and words off it the landing under them;
                    // both are recorded by the bend.
                    bool nearlyLevel = (outside || on || inside || _tad == 2 || _tad == 3) && nearly;

                    // Words put further along stay there, and the landing runs to them.
                    double middleAlong = Math.Max((on || wide ? _arrow : 0.0) + _gap + _width / 2.0, Math.Abs(_stood));

                    if (nearlyLevel && on)
                    {
                        double run = Math.Max(_gap + _width / 2.0, Math.Abs(_stood));
                        Standing = _stood == 0.0 ? bend : bend + x * run;
                        return bend + x * run + up * _onOffset;
                    }

                    // Words inside that left the line stand where they stood on it, an arrowhead and a gap past its end, above a
                    // landing run on under them.
                    double landing = on
                        ? middleAlong - _gap - _width / 2.0
                        : middleAlong + _width / 2.0 + (_box ? _gap : 0.0);

                    if (landing > 1E-12)
                    {
                        lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(bend, bend + x * landing));
                    }
                    GeoPoint2 wordsMiddle = bend + x * middleAlong;
                    Standing = (nearlyLevel && _stood == 0.0) || _bendRecorded ? bend : wordsMiddle;
                    GeoPoint2 at = wordsMiddle + (on ? up * _onOffset : up * (Side * _lift));

                    return at;
                }

                var readable = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
                var above = new GeoVector2(-readable.Y, readable.X);
                GeoPoint2 middle = clearOfBend ? bend + way * (_gap + _width / 2.0) : bend;
                Standing = middle;

                if (on)
                {
                    GeoPoint2 end = middle - way * (_gap + _width / 2.0);

                    if ((end - start).X * way.X + (end - start).Y * way.Y > 1E-12)
                    {
                        lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(start, end));
                    }

                    return middle + above * _onOffset;
                }

                lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(start, middle + way * (_gap + _width / 2.0)));
                return middle + above * (Side * _lift);
            }

            /// <summary>
            /// Words at a point of a line drawn whole from <paramref name="from"/> to <paramref name="to"/>: above it, or on it with
            /// the line broken about them; kept level, on it where they stand on a slanting line (DIMTAD 0, 1, 4), else clear of it.
            /// </summary>
            internal GeoPoint2 Centred(
                List<KeyValuePair<GeoPoint2, GeoPoint2>> lines,
                GeoPoint2 from,
                GeoPoint2 to,
                GeoPoint2 at,
                GeoVector2 way,
                bool level,
                ref double angle
            )
            {
                double lineAngle = angle;

                if (level)
                {
                    angle = 0.0;
                }

                var readable = new GeoVector2(Math.Cos(lineAngle), Math.Sin(lineAngle));
                var above = new GeoVector2(-readable.Y, readable.X);
                bool on = On(level);
                double half = level ? Chord(_width, _height, _gap, angle - lineAngle) : _width / 2.0 + _gap;
                var whole = new List<KeyValuePair<GeoPoint2, GeoPoint2>>
                {
                    new KeyValuePair<GeoPoint2, GeoPoint2>(from, to),
                };
                lines.AddRange(on ? Broken(whole, at, way, half) : whole);
                Standing = at;

                if (on)
                {
                    return at + above * _onOffset;
                }

                double off = level
                    ? (_width / 2.0 + _gap) * Math.Abs(Math.Sin(angle - lineAngle))
                        + (_height / 2.0 + _gap) * Math.Abs(Math.Cos(angle - lineAngle))
                    : _lift;
                return at + above * (Side * off);
            }
        }

        /// <summary>
        /// The picture of an angular dimension, as AutoCAD 2021 lays it out: the arc about the vertex from the back of one
        /// arrowhead to the back of the other (the arrowheads set along their chords), the extension lines from the objects out
        /// to the arc or in to it, and the words in the middle of the arc, next to the second ray for DIMJUST 1 or the first for
        /// 2: on the arc, which is broken about them (DIMTAD 0), on the outer side as they read (1, 3), the inner (4), or the
        /// side away from the points measured (2); kept level by DIMTIH. Where both do not fit along the chord, DIMTIX keeps
        /// them inside (DIMSOXD then leaves the arrowheads and the arc out), else DIMATFIT moves both out (0), the arrowheads
        /// (1), the words (2), or (3) the words where they fit, else the arrowheads; words outside stand past the first ray (the
        /// second for DIMJUST 1), the arc run on and a line along it to them, kept level by DIMTOH on a level landing.
        /// </summary>
        /// <remarks>
        /// <para>
        /// With ISO-25's sizes, an angle of 60 degrees with its arc 30 from the vertex has its arc from 4.78 to 55.22 degrees and
        /// its words "60" 31.9 out at 30 degrees; an angle of 8 degrees at 20 has its arrowheads outside on arcs two arrowheads
        /// long, its words outside past the first ray. The words fit where the chord takes them and two gaps (four on the arc),
        /// the arrowheads where it takes two of them, both where it takes the words and the arrowheads.
        /// </para>
        /// <para>
        /// <paramref name="placed"/> is where the words were put by hand (DIMTEDIT): for DIMTMOVE 0 a point of the arc, the words
        /// standing on it there as in the middle of the arc (above it as they read for DIMTAD 1, "60%%d" put 50 out at 30
        /// degrees centred 51.9 out); for 2 the words' own point, turned along the arc; for 1 the words' point too, level, with a
        /// leader from the middle of the arc and a landing an arrowhead long.
        /// </para>
        /// <para>
        /// An arc length dimension draws by it too (<see cref="ArcLength"/>): <paramref name="before"/> is the room its arc
        /// symbol takes before the words as they read, which the words need to fit and the arc is broken for, and
        /// <paramref name="turned"/> the angle its words were given (Angle), at which they stand on the arc, broken about them.
        /// </para>
        /// </remarks>
        internal static List<DxfEntity> Angular(
            DxfDimStyleTableRecord style,
            double dimscale,
            double textHeight,
            GeoPoint2 vertex,
            double radius,
            double from,
            double sweep,
            double[] near,
            double[] far,
            string words,
            GeoPoint2? placed = null,
            double before = 0.0,
            double? turned = null
        ) =>
            AngularLaidOut(
                style,
                dimscale,
                textHeight,
                vertex,
                radius,
                from,
                sweep,
                near,
                far,
                words,
                placed,
                before,
                turned,
                out _,
                out _
            );

        // The outer edge of the band round an angle's arc in which words put under DIMTMOVE 1 get no leader is a length plus a
        // multiple of the landing, both read from these tables where the point lies in a direction whose cosine from the vertex's
        // level is 0, 0.35, 0.7, 0.87, 0.95 and 1 (fitted to AutoCAD 2021's pictures; see AngularLaidOut).
        private static readonly double[] BandCosines = { 0.0, 0.35, 0.7, 0.87, 0.95, 1.0 };
        private static readonly double[] BandOuterLengths = { 1.219, 1.19, 1.0, 0.979, 0.959, 1.271 };
        private static readonly double[] BandOuterLandings = { 0.527, 0.601, 0.868, 0.993, 1.072, 0.978 };

        /// <summary>
        /// The outer edge of the leader band of an angle's words, off the arc, for a point in the direction whose cosine from the
        /// vertex's level is <paramref name="leans"/> and a landing <paramref name="landing"/> long, both tables read between
        /// their knots; the table's lengths are those of DIMSCALE 1, <paramref name="unit"/> times them at another.
        /// </summary>
        private static double BandOuterEdge(double leans, double landing, double unit)
        {
            int i = 1;

            while (i < BandCosines.Length - 1 && leans > BandCosines[i])
            {
                i++;
            }

            double t = Math.Min(
                Math.Max((leans - BandCosines[i - 1]) / (BandCosines[i] - BandCosines[i - 1]), 0.0),
                1.0
            );
            double length = BandOuterLengths[i - 1] + (BandOuterLengths[i] - BandOuterLengths[i - 1]) * t;
            double landings = BandOuterLandings[i - 1] + (BandOuterLandings[i] - BandOuterLandings[i - 1]) * t;
            return length * unit + landing * landings;
        }

        // How far the band's edges move for each unit of DIMEXE past the 1.25 the band was fitted with, by the cosine of the direction
        // from the vertex's level: 1.0 beside the vertex, 1.7 above it, and less on the left of the vertex in between (probed with
        // DIMEXE 1.25 and 2.5, at 240 and 30 out: the edges moved 1.25 beside the vertex and 2.0 above it for the 1.25 more).
        private static readonly double[] ExeCosines = { 0.0, 0.174, 0.342, 0.5, 0.643, 0.766, 0.94, 1.0 };
        private static readonly double[] ExeReachRight = { 1.70, 1.692, 1.648, 1.566, 1.424, 1.255, 1.134, 1.0 };
        private static readonly double[] ExeReachLeft = { 1.65, 1.594, 1.429, 1.295, 1.149, 1.098, 1.134, 1.0 };

        // An arc this many landings out or more has the leader of its words read by WordsStayOnTheArc, a nearer one by the fit: the
        // nearest arcs AutoCAD 2021 was probed on for the rule are 1.4 landings out (8 out for "60°" of 2.5-high words in SHX, a
        // landing of 5.83).
        private const double NearestArc = 1.3;

        // The arcs this many landings out or more need nothing of NearCorrections: the table of ArcCorrections was fitted at 30 out,
        // 5.14 landings of 5.83.
        private const double FarArc = 5.14;

        // What AutoCAD 2021's band of an angle's words has over WordsStayOnTheArc's distances, in units of the landing's sagitta
        // (room * room / radius), by the direction of the point from the vertex at every 10 degrees from 0, the point inside the
        // circle or outside it; read between the nodes, for an angle whose first ray stands at 0 degrees (OrientedCorrections has
        // the others). Chosen to leave the fewest probes wrong (see WordsStayOnTheArc).
        private static readonly double[,] ArcCorrections =
        {
            { -0.05, -0.10 }, // 0
            { -0.10, 0.00 }, // 10
            { -0.10, 0.30 }, // 20
            { -0.10, 0.20 }, // 30
            { 0.30, 0.15 }, // 40
            { 0.25, 0.05 }, // 50
            { 0.10, 0.05 }, // 60
            { 0.00, 0.00 }, // 70
            { -0.20, -0.10 }, // 80
            { -0.20, -0.10 }, // 90
            { -0.45, -0.10 }, // 100
            { -0.45, -0.10 }, // 110
            { -0.25, 0.00 }, // 120
            { -0.05, 0.35 }, // 130
            { 0.10, 0.00 }, // 140
            { 0.05, 0.50 }, // 150
            { 0.00, 0.00 }, // 160
            { -0.30, -0.25 }, // 170
            { -0.25, -0.10 }, // 180
            { 0.35, 0.10 }, // 190
            { 0.35, 0.35 }, // 200
            { 0.35, 0.25 }, // 210
            { 0.25, 0.25 }, // 220
            { 0.00, 0.10 }, // 230
            { -0.35, 0.00 }, // 240
            { -0.45, -0.10 }, // 250
            { -0.50, -0.20 }, // 260
            { -0.15, 0.00 }, // 270
            { -0.20, -0.10 }, // 280
            { 0.00, 0.00 }, // 290
            { 0.10, 0.05 }, // 300
            { 0.15, 0.15 }, // 310
            { 0.25, 0.25 }, // 320
            { 0.25, 0.40 }, // 330
            { 0.00, 0.20 }, // 340
            { 0.00, 0.10 }, // 350
        };

        /// <summary>
        /// The row of the table for a first ray, by the direction of a point from the vertex and the side of the circle, read
        /// between the nodes of 10 degrees and between the first rays of 15: the table of ArcCorrections for a first ray at 0,
        /// OrientedCorrections at 15, 30, ... 345 degrees.
        /// </summary>
        private static double ArcCorrection(GeoPoint2 vertex, GeoPoint2 at, bool inside, double firstRay)
        {
            int side = inside ? 0 : 1;
            double degrees = Math.Atan2(at.Y - vertex.Y, at.X - vertex.X) * 180.0 / Math.PI;

            if (degrees < 0.0)
            {
                degrees += 360.0;
            }

            double place = degrees / 10.0;
            int i = Math.Min((int)Math.Floor(place), ArcCorrections.GetLength(0) - 1);
            double t = place - i;
            double ray = firstRay * 180.0 / Math.PI / 15.0;
            ray -= 24.0 * Math.Floor(ray / 24.0);
            int one = Math.Min((int)Math.Floor(ray), 23);
            double between = ray - one;
            double Row(int slice) =>
                slice == 0
                    ? ArcCorrections[i, side] * (1.0 - t) + ArcCorrections[(i + 1) % 36, side] * t
                    : OrientedCorrections[(slice - 1) * 36 + i, side] * (1.0 - t)
                        + OrientedCorrections[(slice - 1) * 36 + (i + 1) % 36, side] * t;

            return between < 1E-9 ? Row(one) : Row(one) * (1.0 - between) + Row((one + 1) % 24) * between;
        }

        /// <summary>
        /// The correction an arc under <see cref="FarArc"/> landings out has besides (NearCorrections by direction, read between
        /// the nodes of 10 degrees), in units of the landing's sagitta.
        /// </summary>
        private static double NearCorrection(GeoPoint2 vertex, GeoPoint2 at, bool inside)
        {
            int side = inside ? 0 : 1;
            double degrees = Math.Atan2(at.Y - vertex.Y, at.X - vertex.X) * 180.0 / Math.PI;

            if (degrees < 0.0)
            {
                degrees += 360.0;
            }

            double place = degrees / 10.0;
            int i = Math.Min((int)Math.Floor(place), NearCorrections.GetLength(0) - 1);
            double t = place - i;
            return NearCorrections[i, side] * (1.0 - t)
                + NearCorrections[(i + 1) % NearCorrections.GetLength(0), side] * t;
        }

        /// <summary>
        /// The correction words wider or narrower than "60°" have besides (WidthCorrections by direction, read between the nodes of
        /// 10 degrees), in units of the landing's sagitta. <paramref name="excess"/> is how far the landing of the words is over
        /// the landing of "60°" in the same style, as a share of the latter: the table of each node of <c>WidthNodes</c> is the one
        /// words of that excess had, nought at no excess, and the corrections are read linearly between the nodes by the excess
        /// and held at the last, as at the narrowest.
        /// </summary>
        private static double WidthCorrection(GeoPoint2 vertex, GeoPoint2 at, bool inside, double excess)
        {
            if (Math.Abs(excess) < 1E-9)
            {
                return 0.0;
            }

            int side = inside ? 0 : 1;
            double degrees = Math.Atan2(at.Y - vertex.Y, at.X - vertex.X) * 180.0 / Math.PI;

            if (degrees < 0.0)
            {
                degrees += 360.0;
            }

            double place = degrees / 10.0;
            int i = Math.Min((int)Math.Floor(place), 35);
            double t = place - i;
            double Node(int k) =>
                WidthCorrections[k * 36 + i, side] * (1.0 - t) + WidthCorrections[k * 36 + (i + 1) % 36, side] * t;
            int last = WidthNodes.Length - 1;

            if (excess < 0.0)
            {
                return Node(0) * Math.Min(1.0, excess / WidthNodes[0]);
            }

            if (excess <= WidthNodes[1])
            {
                return Node(1) * excess / WidthNodes[1];
            }

            if (excess >= WidthNodes[last])
            {
                return Node(last);
            }

            int j = 2;

            while (excess > WidthNodes[j])
            {
                j++;
            }

            double between = (excess - WidthNodes[j - 1]) / (WidthNodes[j] - WidthNodes[j - 1]);
            return Node(j - 1) * (1.0 - between) + Node(j) * between;
        }

        // The correction above is in full on arcs up to this many landings out and falls off as one over the radius beyond: the
        // 240 out arcs of AutoCAD 2021 (43 landings of 5.6) have 0.37 of it: the table fitted at 30 out left 6 of 6 499 probes
        // wrong (Arial 7) and 10 of 6 984 (Arial 14) there, where 0.37 of it leaves 4 (Arial 4) and 6 (Arial 10).
        private const double FullCorrection = 16.0;

        // How much of the room the symbol takes on wide sweeps (AngularLaidOut, symbolBend) is lost for each unit DIMGAP is past
        // half the words' height, and gained for each unit short of it.
        private const double GapBend = 4.3;

        /// <summary>
        /// Whether the words of an angle put at <paramref name="at"/> get no leader: AutoCAD 2021 keeps them on its arc where some
        /// point of the circle (<paramref name="radius"/> about <paramref name="vertex"/>) has the sum of its distances to two
        /// opposite corners of the box the words and their landing take no more than twice that box's half width
        /// <paramref name="room"/> (half the words, a gap and an arrowhead) and DIMEXE (<paramref name="beyond"/>), and
        /// <see cref="ArcCorrection"/> (the nearer the arc, the more of the landing's sagitta). The box is
        /// <paramref name="room"/> either side of the point and half <paramref name="height"/> up and down, and the diagonal runs
        /// up to the right where the point lies right of and above the arc's middle (<paramref name="middle"/>), or left of and
        /// below it, else down to the right.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Probed with "60°" put every 0.25 round an angle of 60 degrees at 240 out (24 056 probes of eight styles): 142 wrong,
        /// where the fit of the nearer arcs was 3.8 per cent off.
        /// </para>
        /// <para>
        /// The curve of the arc enters as AutoCAD 2021 draws it: the distance from a corner to a point of the circle is the
        /// corner's distance from the circle (its distance from the vertex less the radius) and the chord at the radius between
        /// their directions, as if the circle were unrolled, not the straight distance between them; and the diagonal of the box
        /// is flatter by 0.7 of the sagitta <c>room * room / radius</c> of a landing, up or down (the sagitta of the tables below is
        /// that of "60°", the <paramref name="reference"/>, times <paramref name="room"/> over the radius). AutoCAD 2021's band of the
        /// words "60°" is centred out of the circle by about half that sagitta (0.6 out at 30 out, 0.37 at 45, 0.2 at 90,
        /// where the words stand above the vertex, none where they stand beside it), where the sum of straight distances had it
        /// centred on the circle.
        /// </para>
        /// <para>
        /// What that left on the arcs nearer than 5.5 landings (30 out for "60°" of 2.5-high words is 5.4 of Arial's landing of
        /// 5.58, and 4.0 of a landing of 7.5 for 4-high words) is the same sagitta again, by the direction of the point: AutoCAD
        /// 2021's band is up to 0.35 of it wider than the rule inside the circle near 40 and 200 degrees, and up to 0.5 narrower
        /// near 100 and 260 degrees, so <see cref="ArcCorrection"/> adds that (at every 10 degrees, inside and outside the
        /// circle) to the twice the half width; the band narrows as the point rises from the vertex's level to the height of the
        /// arc's middle (by 1.6 sagittas on the left inside, 0.7 on the left outside and 0.9 on the right outside, and wider by
        /// 1.0 on the right inside, times the rise over the middle's rise), and the diagonal turns over at that height, the
        /// height itself included. All of these are in units of the landing's sagitta and so fall away as one over the radius:
        /// they move the band 0.06 at 240 out. Of AutoCAD 2021's pictures of an angle of 60 degrees, the probes where the
        /// leader presence differed (the exact directions 30, 90, 150, 270 and 330 degrees left out), before and now: 30 out
        /// 106 of 6 984 (12 styles) and 63 (Arial 103 and 57), 58 of 5 670 and 29 (Arial 82 and 17), 130 of 6 860 and 93 (Arial
        /// 108 and 75); 38 out 66 of 6 499 and 19, 45 out 92 and 19 of 6 984 (Arial 75 and 24), 60 out 69 and 21, 90 out 28 and 6,
        /// 240 out 8 and 6 (Arial 6 and 7; the 12 styles 18 and 10, Arial 10 and 14: probes within 0.03 of the edge, where the
        /// correction is least sure; <see cref="FullCorrection"/> takes them to 4, 4, 6 and 10), and 2 and 1 of the 3 492 along
        /// 240 out (2 now).
        /// </para>
        /// <para>
        /// Under 5.1 landings out (<see cref="FarArc"/>) the table of <see cref="NearCorrections"/> and the scalars of
        /// <see cref="NearNarrowing"/> are added in, times how far the landing is over the radius past 1 / 5.14; fitted to AutoCAD
        /// 2021's pictures of an angle from 0 at 8, 10, 12, 14, 16 and 20 out (1.4 to 3.4 landings of SHX's 5.83), 17 612 probes:
        /// 1 238 wrong with the first table alone, 1 060 by the fit of the nearer arcs, 415 now. The arcs of 30 out with a longer
        /// landing have it too: e8 63 to 48 of 6 984, aq 93 to 75 and taq 75 to 63 of 6 860.
        /// </para>
        /// <para>
        /// That fit saw one landing (SHX's 5.83), and the table lost on arcs of other landings (te11 24 to 26 of 6 984). It is
        /// fitted again across landings: the rings of 8 to 20 out and, with DIMASZ 4, DIMTXT 4 and 1.8 and DIMSCALE 2 (SHX) and
        /// Arial 2.5 and 4 high and at DIMSCALE 2, rings 1.5 to 4.5 landings out (o6, to6: 114 000 probes), and the arcs of 30 and
        /// 45 out (e8, te8, aq, taq, e11, te11) with the rings of 8 to 20 out weighted up. Probes wrong now (before): 8 to 20 out
        /// 432 (413), SHX's other landings 1 486 (1 590), Arial 951 (1 029); e8 37 (48) of 6 984, te8 38 (50), e11 14 (18), te11 22
        /// (26), aq 78 (75), taq 61 (63). A second table in the square of how far the landing is over the radius takes the
        /// 3 310 of these probes to 2 920 where this takes them to 3 109, but neither carries over to the DIMTXT 4 rings held out
        /// of a fit (1 050 wrong with the old table, 1 128 and 1 098): the words 4 high with arrowheads of 2.5 are not a bigger
        /// landing of the same shape, so that is left.
        /// </para>
        /// <para>
        /// The tables are those of an angle whose first ray stands at 0 degrees; the band of one that stands elsewhere is another
        /// (up to 2.5 wider or 1.75 narrower on some directions, in blocks that hold over several first rays): the table of
        /// <see cref="OrientedCorrections"/> for each first ray at 15 degrees' steps (<paramref name="firstRay"/>, read linearly
        /// between them) replaces ArcCorrections, fitted to 79 000 probes at 30 out. The probes wrong: 709 of 36 278 (first rays
        /// at 30 to 330 degrees) are 27, 741 of 42 874 (at 15 degrees' steps from 0) are 43; read from the first rays of 30
        /// degrees' steps only, the 15 between them had 731 of 39 576 and have 275; at 60 out, 161 of 13 192 and 81.
        /// </para>
        /// <para>
        /// An angle of another size is read by the table of the angle of 60 degrees with the same middle: <paramref name="firstRay"/>
        /// is the direction 30 degrees before the arc's middle (the first ray itself where the angle is 60 degrees wide). Probed
        /// with "30°", "90°", "120°" and "150°" put every 0.25 at 36 directions round angles of those sizes from 0, 45, 90, ... 315
        /// degrees, the arc 30 out (26 384 probes of each size), the probes wrong when read by the first ray are 188, 208, 722 and
        /// 848, and 13, 25, 349 and 380 read by the middle; read by the second ray 192, 187, 616 and 838, and an index moved
        /// from the middle by a twentieth of the sweep's excess over 60 degrees leaves 44 to 59 wrong at 30 and 90 degrees, by a
        /// fifth 65 to 101. The 1.4 per cent left at 120 and 150 degrees is the words' width, not the angle: "120°" (7.08 wide,
        /// 4 characters) put round an angle of 60 degrees has 371 of 25 481 wrong, where "60°" has 27 of 36 278.
        /// </para>
        /// <para>
        /// Words wider or narrower than "60°" have another band: <paramref name="reference"/> is the landing of "60°" in the same
        /// style (half its width, a gap and an arrowhead), and the sagitta the tables are in units of is the product of it and
        /// <paramref name="room"/> over the radius, which is the old <c>room * room / radius</c> where the words are "60°"
        /// (nothing that was probed with them moves). By how far <paramref name="room"/> is over it, as a share of it,
        /// <see cref="WidthCorrection"/> adds the table of <c>WidthCorrections</c> read between its nodes: "6°" (3.33 wide, 0.18
        /// under), "120°" (7.08, 0.14 over), "60.0°", "60.00°", "60.000°", "60.0000°" and "60.000000°" (0.29, 0.46, 0.64, 0.82
        /// and 1.18 over, held beyond), SHX and Arial together, one table of 36 directions for every first ray (a table fitted
        /// to the first rays 0, 90, 180 and 270
        /// of "120°" took the probes wrong at the first rays 45, 135, 225 and 315 from 138 to 84 of 13 192, 166 to 88 at its own;
        /// a second table by the direction from the arc's middle took its own to 60 and the others back to 106, and a table for
        /// each first ray took each to a fifth of its probes wrong, which the 45 degrees between them cannot show to carry).
        /// Probed with the angle of 60 degrees from 0, 45, ... 315, the arc 30 out, words put every 0.25 at 36 directions
        /// (17 680 probes each from d -7 to 9, "120°" 26 384 from -12 to 12; the wide words 8 704 more from 8.25 to 16 out),
        /// the probes wrong before and now (SHX, then Arial): "6°" 141 and 182 to 94 and 70, "120°" 373 and 255 to 217 and 168,
        /// "60.0°" 666 and 469 to 309 and 245, "60.00°" 858 and 767 to 411 and 362, "60.000°" 1 218 and 998 to 560 and 469,
        /// "60.0000°" 2 127 and 1 491 to 788 and 606, "60.000000°" (first rays 0, 90, 180 and 270, from -7 to 16) 1 771 and 1 379
        /// to 505 and 445; the "60.0000°" words of the arcs of 30, 45 and 60 out (the first ray 0) are as many or fewer.
        /// </para>
        /// </remarks>
        private static bool WordsStayOnTheArc(
            GeoPoint2 vertex,
            double radius,
            GeoPoint2 middle,
            GeoPoint2 at,
            double room,
            double height,
            double beyond,
            double firstRay,
            double reference
        )
        {
            double lift =
                ((at.X > middle.X) == (at.Y > middle.Y - 1E-9) ? 1.0 : -1.0)
                * (height / 2.0 - 0.7 * room * room / radius);
            double firstX = at.X - room - vertex.X;
            double firstY = at.Y - lift - vertex.Y;
            double secondX = at.X + room - vertex.X;
            double secondY = at.Y + lift - vertex.Y;
            double firstOut = Math.Sqrt(firstX * firstX + firstY * firstY) - radius;
            double secondOut = Math.Sqrt(secondX * secondX + secondY * secondY) - radius;
            double firstAround = Math.Atan2(firstY, firstX);
            double secondAround = Math.Atan2(secondY, secondX);
            double Sum(double angle)
            {
                double a = 2.0 * radius * Math.Sin((angle - firstAround) / 2.0);
                double b = 2.0 * radius * Math.Sin((angle - secondAround) / 2.0);
                return Math.Sqrt(firstOut * firstOut + a * a) + Math.Sqrt(secondOut * secondOut + b * b);
            }

            // Only the circle within twice the ellipse's half length and the height of the point can reach it: sampled there.
            const int Samples = 800;
            double foot = Math.Atan2(at.Y - vertex.Y, at.X - vertex.X);
            double reach = Math.Min(Math.PI, 1.2 * (2.0 * (room + beyond) + height) / radius);
            double step = 2.0 * reach / Samples;
            double best = double.MaxValue;
            double at0 = foot;

            for (int i = 0; i <= Samples; i++)
            {
                double angle = foot - reach + i * step;
                double s = Sum(angle);

                if (s < best)
                {
                    best = s;
                    at0 = angle;
                }
            }

            double low = at0 - step;
            double high = at0 + step;

            for (int i = 0; i < 40; i++)
            {
                double one = low + (high - low) / 3.0;
                double two = high - (high - low) / 3.0;

                if (Sum(one) < Sum(two))
                {
                    high = two;
                }
                else
                {
                    low = one;
                }
            }

            // The sum is held to 0.04 less than twice the half width and DIMEXE, which is where AutoCAD's edges lay between the
            // probes (0.25 apart) of 12 sets: the 0.04 took 568 wrong probes of 77 000 to 474.
            double away = Math.Sqrt((at.X - vertex.X) * (at.X - vertex.X) + (at.Y - vertex.Y) * (at.Y - vertex.Y));
            bool inside = away < radius;
            double rise = at.Y - vertex.Y;
            double middleRise = middle.Y - vertex.Y;
            double lower = middleRise > 1E-9 && rise > 0.0 && rise < middleRise - 1E-9 ? rise / middleRise : 0.0;
            double narrowing =
                inside ? (at.X < vertex.X ? -1.6 : 1.0)
                : at.X < vertex.X ? -0.7
                : -0.9;
            double sagitta = reference * room / radius;
            double excess = reference > 1E-9 ? (room - reference) / reference : 0.0;
            double correction =
                (
                    ArcCorrection(vertex, at, inside, firstRay)
                    + narrowing * lower
                    + WidthCorrection(vertex, at, inside, excess)
                )
                * sagitta
                * Math.Min(1.0, FullCorrection * room / radius);
            double nearness = Math.Max(0.0, room / radius - 1.0 / FarArc);

            if (nearness > 0.0)
            {
                int quarter = (inside ? 0 : 2) + (at.X < vertex.X ? 0 : 1);
                correction +=
                    (NearCorrection(vertex, at, inside) + NearNarrowing[quarter] * lower) * sagitta * nearness;
            }

            return Math.Min(best, Sum((low + high) / 2.0)) <= 2.0 * (room + beyond) - 0.04 + correction + 1E-9;
        }

        /// <summary>
        /// The edge of the leader band for words exactly above or below the vertex: <paramref name="reference"/> for the words
        /// "60°" (5.42 wide, 2.5 high) with DIMGAP 0.625, DIMASZ 2.5 and DIMEXE 1.25 at DIMSCALE 1, and from it
        /// <paramref name="halfWords"/> a unit of the words' half width and a gap, 1.13 a unit of DIMASZ and DIMEXE together, and
        /// 0.09 a unit of their height (probed over eight styles, arcs of 240 out: the edges ran within 0.15 of that line).
        /// </summary>
        private static double StraightEdge(
            double reference,
            double halfWords,
            double scale,
            double width,
            double gap,
            double arrow,
            double beyond,
            double height
        ) =>
            reference * scale
            + halfWords * (width / 2.0 + gap - 3.3333 * scale)
            + 1.13 * (arrow + beyond - 3.75 * scale)
            + 0.09 * (height - 2.5 * scale);

        private static double ExeReach(double leans, bool left)
        {
            double[] reach = left ? ExeReachLeft : ExeReachRight;
            int i = 1;

            while (i < ExeCosines.Length - 1 && leans > ExeCosines[i])
            {
                i++;
            }

            double t = Math.Min(Math.Max((leans - ExeCosines[i - 1]) / (ExeCosines[i] - ExeCosines[i - 1]), 0.0), 1.0);
            return reach[i - 1] + (reach[i] - reach[i - 1]) * t;
        }

        /// <summary>
        /// What level words of an angle or an arc length dimension, standing on its arc, take of the arc, as AutoCAD 2021 counts it: their
        /// width (the symbol before them counted) times the sine of the direction <paramref name="toward"/> of the arc's middle,
        /// plus their height times its cosine, each grown by a gap either side, plus a gap at either end of the arc.
        /// </summary>
        /// <remarks>
        /// Words 0.75 wide and 0.18 high, the symbol before them 0.33, DIMGAP 0.09, at 30 degrees: (0.75 + 0.33 + 0.18) times 0.5
        /// plus (0.18 + 0.18) times 0.87 plus 0.18, 1.12.
        /// </remarks>
        private static double LevelRoom(double width, double height, double gap, double toward) =>
            (width + 2.0 * gap) * Math.Abs(Math.Sin(toward))
            + (height + 2.0 * gap) * Math.Abs(Math.Cos(toward))
            + 2.0 * gap;

        /// <summary>
        /// <see cref="Angular"/>, and whether its words stand past the first ray, where they did not fit between the extension
        /// lines (and were not put by hand): AutoCAD 2021 writes the arc point of such an angle two thirds of the way round, not a
        /// third. Words past the second ray (DIMJUST 1), and words moved out over the middle of the arc (DIMTMOVE 1 and 2), keep
        /// it at a third.
        /// The words kept level by DIMTIH fit by what they take of the chord across the turn of the arc.
        /// For an arc length dimension (<paramref name="arcLength"/>) words outside stand level past the first end (the second
        /// for DIMJUST 1), the room of the arc symbol (<paramref name="before"/>) between the landing and them; words inside stand
        /// beside the ray DIMJUST names by what they take of the chord, and <paramref name="wordsFirst"/> says whether they stand
        /// nearer the first end than the middle of the arc, where AutoCAD 2021 writes its arc point two thirds of the way round, not a
        /// third. <paramref name="over"/> is the room the arc symbol takes above the words (DIMARCSYM 1), added to their height.
        /// <paramref name="wordsLean"/> turns words that follow the arc by so much from the tangent where they stand: an arc length
        /// below 90 degrees with its two ends at different distances from the centre draws its arc between extension lines that
        /// run along the bisector, and AutoCAD 2021 turns the words with the bisector, not with the drawn arc's middle (ends 22
        /// and 17 from the centre at 131 and 181 degrees: words standing at 154.6 degrees round are turned as at 156.3).
        /// <paramref name="reach"/> is how far the points measured lie from the vertex where <paramref name="far"/> does not say
        /// it: an arc length's ends from the centre of its dimension's arc, which below 90 degrees is not the centre of theirs.
        /// </summary>
        /// <remarks>
        /// Words with a text angle are fitted and led out as level ones are, then turned by it. Words put by hand leave the
        /// arrowheads where words at their default place would ("60°" of an angle of 60 degrees put 10.6 out keeps them
        /// outside), with DIMUPT too. Past half a turn, with the words off the arc and one of
        /// DIMSD1 and DIMSD2 set, the arc is not split: where the middle of the angle is above the vertex, or level with it on
        /// the left, DIMSD1 leaves it whole and DIMSD2 an arrowhead's length at the first end; else DIMSD1 leaves that length at
        /// the second end and DIMSD2 the whole (200 degrees from 100, DIMSD1, arc 25 out, arrowheads 2.5: 288.5 to 294.3).
        /// </remarks>
        internal static List<DxfEntity> AngularLaidOut(
            DxfDimStyleTableRecord style,
            double dimscale,
            double textHeight,
            GeoPoint2 vertex,
            double radius,
            double from,
            double sweep,
            double[] near,
            double[] far,
            string words,
            GeoPoint2? placed,
            double before,
            double? turned,
            out bool wordsOutside,
            out bool wordsFirst,
            bool arcLength = false,
            double over = 0.0,
            double? twoLines = null,
            bool nearerThanMeasured = false,
            GeoPoint2? turnsAbout = null,
            double wordsLean = 0.0,
            double? reach = null
        )
        {
            wordsFirst = false;
            // Words parted by \X stand on the arc, not above it, as AutoCAD 2021 draws them.
            bool parted = TrySplitDimensionX(words, out string aboveArc, out string belowArc);
            words = parted ? aboveArc + "\\P" + belowArc : words;
            Sizes(
                style,
                dimscale,
                textHeight,
                out double scale,
                out double arrow,
                out double height,
                out double gap,
                out double offset,
                out double beyond
            );
            var picture = new List<DxfEntity>();
            double to = from + sweep;
            bool[] suppressed = { style.Dimse1, style.Dimse2 };

            // The middle of the points measured, where the extension lines start, from the vertex: words of DIMTAD 2 stand on
            // the side of the arc away from it.
            var measured = new GeoVector2(0.0, 0.0);
            var extensions = new DxfLine[2];

            for (int i = 0; i < 2; i++)
            {
                double angle = i == 0 ? from : to;
                var ray = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
                measured =
                    measured
                    + ray
                        * (
                            (
                                radius > far[i] ? far[i]
                                : radius < near[i] ? near[i]
                                : radius
                            ) / 2.0
                        );

                if (suppressed[i])
                {
                    continue;
                }

                // From DIMEXO off the object to DIMEXE past the arc, wherever that is any length, as a linear dimension's: an arc
                // 20.3 from the vertex through points 20 out has its extension lines from 20.625 to 21.55, as AutoCAD 2021 draws.
                // Under DIMFXLON they start DIMFXL short of the arc, as a linear dimension's do.
                if (radius >= far[i])
                {
                    double start = far[i] + ExtensionStart(style, scale, offset, radius - far[i]);

                    if (radius + beyond > start)
                    {
                        picture.Add(
                            Tag(
                                Lined(
                                    extensions[i] = new DxfLine(
                                        P3(vertex + ray * start),
                                        P3(vertex + ray * (radius + beyond))
                                    ),
                                    style.Dimclre,
                                    style.Dimlwe,
                                    i == 0 ? style.Dimltex1 : style.Dimltex2
                                ),
                                i == 0 ? CadStylePart.ExtensionLine1 : CadStylePart.ExtensionLine2
                            )
                        );
                    }
                }
                else if (
                    radius < near[i]
                    && radius - beyond < near[i] - ExtensionStart(style, scale, offset, near[i] - radius)
                )
                {
                    picture.Add(
                        Tag(
                            Lined(
                                extensions[i] = new DxfLine(
                                    P3(
                                        vertex
                                            + ray * (near[i] - ExtensionStart(style, scale, offset, near[i] - radius))
                                    ),
                                    P3(vertex + ray * (radius - beyond))
                                ),
                                style.Dimclre,
                                style.Dimlwe,
                                i == 0 ? style.Dimltex1 : style.Dimltex2
                            ),
                            i == 0 ? CadStylePart.ExtensionLine1 : CadStylePart.ExtensionLine2
                        )
                    );
                }
            }

            bool hasTicks = HasTicks(style);
            string firstName = ArrowOf(style, DxfDimArrowFlag.FirstArrow);
            string secondName = ArrowOf(style, DxfDimArrowFlag.SecondArrow);
            bool noRoom = hasTicks || (CadArrowheads.TakesNoRoom(firstName) && CadArrowheads.TakesNoRoom(secondName));
            double trim1 = hasTicks || CadArrowheads.TakesNoRoom(firstName) ? 0.0 : arrow;
            double trim2 = hasTicks || CadArrowheads.TakesNoRoom(secondName) ? 0.0 : arrow;
            double turn = ChordTurn(radius, arrow);
            double chord = sweep < Math.PI ? 2.0 * radius * Math.Sin(sweep / 2.0) : 2.0 * radius;
            DxfMText text = (DxfMText)Words(style, default, 0.0, height, words, scale);
            double written = height;
            // The words laid out as high as the font measures them, past the height their text is written with.
            double width = WordsWidth(style, words, height, out height);
            var round = new RoundWords(style, scale, height, gap, width);
            // Words turned to an angle of their own are fitted and led out as level ones are, by their width as though they were
            // not turned, as AutoCAD 2021 draws them.
            bool levelInside = style.Dimtih || turned.HasValue;
            bool levelOutside = style.Dimtoh || turned.HasValue;
            bool onInside = round.On(style.Dimtih) || turned.HasValue;
            // What the words and arrowheads are fitted against is, for words on the arc and for an arc length, the chord and a
            // third of what the arc has beyond it, which matters from wide sweeps on: probed with arcs of 1 from 90 to 165
            // degrees, the chord that first took the words (DIMARCSYM 2) ran from 1.09 to 0.99, within 0.01 of this; by the
            // chord alone it came 0.04 to 0.14 too high.
            // Words of an angle off the arc (DIMTAD, DIMTIH off) have the chord alone: "150.00°" of Arial 2.5 high, DIMADEC 2,
            // is between the rays of 150 degrees from a radius of 6.6, not 5.9 (its arrowheads from 7.7), as AutoCAD 2021
            // draws it.
            double third = arcLength || onInside || levelInside || sweep >= Math.PI ? 1.0 / 3.0 : 0.0;
            double room = chord + (radius * sweep - chord) * third;
            // The words between the arrowheads have what is left of the sweep once each arrowhead has taken its turn of the arc,
            // fitted the same way: probed over arcs of 1 from 90 to 165 degrees (tar24, DIMARCSYM 2), the distance that first
            // took the words and both arrowheads ran 0.125 to 0.08 nearer the vertex than the words and the arrowheads laid end
            // to end.
            double between =
                sweep - (trim1 > 0.0 ? ChordTurn(radius, trim1) : 0.0) - (trim2 > 0.0 ? ChordTurn(radius, trim2) : 0.0);
            double roomBetween =
                between <= 0.0 ? 0.0
                : between < Math.PI
                    ? 2.0 * radius * Math.Sin(between / 2.0)
                        + (radius * between - 2.0 * radius * Math.Sin(between / 2.0)) * third
                : 2.0 * radius + (radius * between - 2.0 * radius) * third;
            double needText = width + before + 2.0 * gap + (onInside ? 2.0 * gap : 0.0);
            double needArrows = noRoom ? 0.0 : 2.0 * arrow;
            double needBoth = needText + needArrows;

            if (levelInside)
            {
                // The words of an angle or an arc length dimension, with the symbol, stand level where DIMTIH keeps them so: what
                // they take of the arc is their width times the sine of the direction of the arc's middle and their height
                // times its cosine, each grown by a gap either side, and a gap at either end of the arc more (LevelRoom), as
                // measured by where AutoCAD 2021 stands them beside a ray. Probed with arcs of 10 put 12 out, the chord that
                // first took the words ran from 0.57 at 1.6 degrees to 1.43 at 92, within 0.01 of this (before, joined at 45
                // degrees, 0.04), and from 0.375 to 2.35 as DIMGAP went from 0.045 to 0.4. The symbol over the words
                // (DIMARCSYM 1) adds 0.3 of their height (over). An angle of three points was probed alike (rays 10 long, the
                // arc 12 out, chords of 0.2 to 1.6: 4 of 432 differed, now none). Words not on the arc (DIMTAD 2 and 3) take
                // the same without the gap at either end of the arc: probed with arcs of 10 put 12 out (DIMTAD 2, DIMGAP 0.045
                // to 0.4, text 0.18 and 0.36 high, words of 1 to 6 characters, arcs from 0 to 150 degrees: 8 600 pictures), the
                // chord that first took them was linear in the width and gaps as the sine and the height and gaps as the
                // cosine, within 0.02.
                double toward = from + sweep / 2.0 - (turned ?? 0.0);

                if (onInside)
                {
                    needText = LevelRoom(width + before, height + over, gap, toward);
                }
                else
                {
                    needText =
                        needText * Math.Abs(Math.Sin(toward))
                        + (height + over + 2.0 * gap) * Math.Abs(Math.Cos(toward));
                }

                needBoth = needText + needArrows;
            }

            // Words of an arc length dimension with the arc symbol before them need more than the room left between the
            // arrowheads to stand there with them: probed with arcs of 10 put 12 out (DIMASZ 0.09 to 0.5, chords of 0.1 to
            // 2.5), 0.8 of their height more where they run along the chord (aligned, or level where the arc runs level, at 90
            // degrees), none where they run across it (level, at 0 to 45), and none on wide sweeps (arcs of 1 from 90 degrees
            // on); 0.147 for text 0.18 high. Without the symbol they need none.
            double bothExtra = 0.0;

            // Only words on the arc want it: an arc length of 19.63 with its words under it (DIMTAD 4) keeps them and both
            // arrowheads between its extension lines, as AutoCAD 2021 draws it.
            if (arcLength && onInside && !turned.HasValue && before > 0.0)
            {
                double alongChord = levelInside ? LevelAlongChord(from + sweep / 2.0, width + before + 2.0 * gap) : 1.0;
                bothExtra = 0.85 * height * alongChord * Math.Max(0.0, 1.0 - sweep / (Math.PI / 2.0));

                if (levelInside && sweep >= Math.PI / 2.0)
                {
                    // Past 90 degrees the room is still wanted for a while, by a window that has moved on to smaller directions of
                    // the arc's middle as the sweep widens, 0.214 degrees for each degree of sweep from 13 (the arcs of 10 above):
                    // probed with arcs of 1 from 0 to 180 degrees by 2.5, sweeps 100 and 110, DIMARCSYM 0, put 0.5 to 1.4 out by
                    // 0.02, both arrowheads came in 0.04 to 0.06 further out than the words alone gave them room for the middle
                    // directions 56 to 83 degrees at 100 degrees of sweep and 55 to 80 at 110 (0.45 of the words' height, 0.39), and
                    // none from 120 on (the arc from 10 to 130 put 0.7 out takes them as it should). Probed again with the put
                    // distance by 0.01 (arcs of 1 from 0 to 60 degrees by 5, sweeps 90.01 to 98 and from 20 to 30 degrees, sweeps 98 to
                    // 114, 5 151 pictures; DIMARCSYM 0), both arrowheads came in 0.01 to 0.04 earlier than that across the window, but
                    // not within 5 degrees of its edges (from 7.5 to 10 degrees and from 30 to 32.5 for the sweep of 100): the amount
                    // is 0.55 of it, 0.2475 of the words' height at 100 degrees, with the whole of it at the edges. 248 of the 5 151
                    // differed, now 171.
                    double degrees = sweep * 180.0 / Math.PI;
                    double wanted = Math.Max(0.0, 0.45 - 0.006 * (degrees - 100.0));
                    double box = width + before + 2.0 * gap;
                    double moved = 0.214 * (degrees - 13.2);
                    double window = LevelAlongChord(from + sweep / 2.0, box, moved);
                    double inner = LevelAlongChord(from + sweep / 2.0, box, moved, 5.0);
                    bothExtra = degrees >= 116.0 ? 0.0 : height * wanted * (0.55 * window + 0.45 * (window - inner));
                }
            }

            // From 90 degrees up, the symbol before the words takes more and more room as the sweep widens, by the words' height
            // and, for level words, the sine of the direction of the arc's middle: probed with arcs of 1, 3 and 10 from 10 and 55
            // degrees, sweeps 100 to 165, text 0.18, 0.36 and 1.8 high (the arcs of 1 put 0.3 to 2.3 out by 0.01; 10 for the text
            // 1.8, scaled with it), the distance that first took the words ran later than the room gave it, for text 0.36 by
            // 0.03 at 100 degrees to 0.09 at 165, about ten times as much for 1.8 as for 0.18 and the same for any radius, and the
            // room it missed, over the height and the sine, was 0.09 at 100 degrees, 0.13 at 120, 0.18 at 135, 0.24 at 150 and
            // 0.32 at 165 for text 0.18 (half as much again for 0.36, which this leaves; the arc of 1 through 150 degrees put 0.7
            // out has "2.6180" in, as AutoCAD 2021 does, from 0.68 before).
            double symbolBend = 0.0;

            if (arcLength && !turned.HasValue && before > 0.0 && sweep >= RadialFrom)
            {
                double tallest = before / 1.8;
                double past = sweep - 100.0 * Math.PI / 180.0;
                double sine = levelInside ? Math.Abs(Math.Sin(from + sweep / 2.0)) : 1.0;
                double size = Math.Max(0.0, tallest + GapBend * (written / 2.0 - gap));
                symbolBend = Math.Max(0.0, 0.092 + 0.0602 * past + 0.124 * past * past) * sine * size;
            }

            double needFit = needText + symbolBend;

            // An arc of more than half a turn keeps its words in once the arc beyond the half turn is two gaps long, whatever
            // the words, the arrowheads or the symbol take: probed with arcs of 1 from 0 degrees, sweeps 204 to 222, DIMGAP 0.09
            // and 0.18, DIMTXT 0.18 and 0.36, DIMASZ 0.18 and 0.36, the distance that first took the words (those that would not
            // fit between the rays) ran with radius times the sweep past 180 degrees at 0.1805 for DIMGAP 0.09 and 0.36 for 0.18
            // in every one of them.
            bool reflex =
                arcLength && !turned.HasValue && sweep >= (Math.Abs(from) < 1E-12 ? ReflexFromZero : ReflexFrom);
            bool pastHalf = reflex && radius * (sweep - Math.PI) >= 2.005 * gap;
            bool pastBoth = reflex && radius * (sweep - Math.PI) >= 2.005 * gap + 1.003 * needArrows;

            // What the words along the arc take is fitted a little differently on wide sweeps than the room of the chord and a third of
            // the arc it leaves (above): probed with arcs of 1 from 0 degrees, sweeps 181 to 225, the distance put out by 0.01, DIMJUST 0,
            // DIMTIH off, text 0.18 and 0.36 high, DIMASZ 0.18 and 0.36, DIMGAP 0.09 and 0.18, with the arc symbol before the words and
            // without (4 880 pictures), AutoCAD took the words in (with the arrowheads outside) and then the arrowheads in as well at a
            // distance that left the words short of room, or with room to spare, by an amount that followed the width of the words
            // and DIMGAP: the arc of 1 through 200 degrees with the symbol keeps its arrowheads between the rays from 0.65 out, not
            // from 0.67 (the room asked for 0.046 to 0.071 more than it gave), and without the symbol it takes the words in from 0.47,
            // not 0.45, and its arrowheads from 0.50. Each amount is the least squares fit of those thresholds, to about 0.02.
            // Of the 5 508 pictures of the first probe (the distance by 0.01, text 0.18) 228 differed from AutoCAD's before, 111 now, the
            // rest the words by a ray standing a few thousandths off; of the 4 880 of the second 209 differed, now 55.
            double extraRoom = 0.0;
            double extraBetween = 0.0;

            if (reflex && !levelInside && onInside && sweep <= 230.0 * Math.PI / 180.0)
            {
                double degreesOfSweep = (sweep * 180.0 / Math.PI) - 200.0;

                if (before > 0.0)
                {
                    extraRoom = scale * (0.1203 - 0.0027 * degreesOfSweep) - 0.2691 * width + 0.3819 * gap;
                    extraBetween = 0.071 * scale - 0.329 * gap + 0.053 * needArrows;
                }
                else
                {
                    extraRoom = scale * (-0.0268 - 0.0015 * degreesOfSweep) - 0.1927 * width + 1.3309 * gap;
                    extraBetween = 0.012 * scale - 0.11 * width + 0.79 * gap;
                }
            }
            else if (
                arcLength
                && !turned.HasValue
                && style.Dimjust != 0
                && sweep >= RadialFrom
                && sweep <= 140.5 * Math.PI / 180.0
            )
            {
                // The words by a ray (DIMJUST 1 and 2) on sweeps of 90 to 140 degrees come in with the arrowheads a step of the put
                // distance sooner than the room asks: probed with arcs of 1 and 3 from 10 degrees, put 0.8 to 1 times the radius out by
                // 0.01, level and aligned words with the symbol, aligned ones took the words in and the arrowheads from 0.011 less room,
                // level ones the arrowheads from 0.02 less for DIMJUST 1 and none for 2 (the arc of 1 from 10 through 130 degrees keeps
                // its level words and both arrowheads between the rays from 0.95 out, as AutoCAD does, the arrowheads outside from 0.94 down).
                extraRoom = !levelInside ? 0.011 * scale : 0.0;
                extraBetween =
                    !levelInside ? 0.011 * scale
                    : style.Dimjust == 1 ? 0.02 * scale
                    : 0.0;
            }

            double needInRoom = needFit - extraRoom;
            double needInBetween = needFit - extraBetween;

            bool textInside;
            bool arrowsInside;
            bool arrowsLeftOut = false;
            // DIMJUST 3 and 4 put an angle's words, or an arc length's, over an extension line, not on the arc; words put by hand
            // stay where put. An arc length's line is the ray from the arc's centre through its end of the dimension's arc.
            bool overExtension = !placed.HasValue && (style.Dimjust == 3 || style.Dimjust == 4);

            // Words put by DIMTEDIT leave the arrowheads where words at their default place would (AutoCAD 2021: an angle of 60
            // degrees 10.6 out keeps them outside, the words and the arrowheads being too long for it), and so do words put under
            // DIMUPT when it is made.
            if (style.Dimsd1 && style.Dimsd2)
            {
                textInside = true;
                arrowsInside = false;
            }
            else if (style.Dimtix)
            {
                textInside = true;
                bool arrowsFit = needArrows <= room;
                arrowsInside = !arcLength || !onInside || arrowsFit;
                arrowsLeftOut = (arcLength ? !arrowsFit : needBoth > room) && style.Dimsoxd;
            }
            else if (overExtension)
            {
                textInside = true;
                arrowsInside = needArrows <= room;
            }
            else if ((needInBetween + bothExtra <= roomBetween) || pastBoth)
            {
                textInside = true;
                arrowsInside = true;
            }
            else
            {
                switch (style.Dimatfit)
                {
                    case 0:
                        textInside = false;
                        arrowsInside = false;
                        break;
                    case 1:
                        textInside = needInRoom <= room;
                        arrowsInside = false;
                        break;
                    case 2:
                        textInside = false;
                        arrowsInside = needArrows <= room;
                        break;
                    default:
                        // Where each fits but not both, AutoCAD 2021 keeps the one that takes more room between the rays:
                        // arcs of 10 put 12 out, DIMASZ 0.5 (1 for two arrowheads) and words 0.79 with their gaps, the arrowheads
                        // from a chord of 1.0 to 1.8 with the words outside, those under DIMASZ 0.36 (0.72) leaving the words in.
                        bool arrowsFirst = needArrows <= room && needArrows > needFit && needFit > roomBetween;
                        textInside = (needInRoom <= room && !arrowsFirst) || pastHalf;
                        arrowsInside = !textInside && needArrows <= room;
                        break;
                }
            }

            // An angle's arrowheads that do not fit are left out under DIMSOXD, DIMTIX or not (AutoCAD 2021).
            arrowsLeftOut |= !arcLength && !arrowsInside && style.Dimsoxd && !(style.Dimsd1 && style.Dimsd2);
            textInside |= placed.HasValue;
            wordsOutside = !placed.HasValue && !textInside;

            // Where the words stand, and the arc and the lines that go with them.
            var arcs = new List<KeyValuePair<double, double>>();
            var lines = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();
            GeoPoint2 at;
            double textAngle;
            int tad = style.Dimtad == 0 && Math.Abs(style.Dimtvp) >= 0.7 ? 1 : style.Dimtad;
            double lift =
                parted ? 0.0
                : tad != style.Dimtad ? style.Dimtvp * height
                : gap + height / 2.0 + (style.Dimgap < 0.0 ? gap : 0.0);
            double onOffset = tad == 0 ? style.Dimtvp * height : 0.0;
            GeoVector2 away = Heading(from + sweep / 2.0) * radius - measured;
            double middle = from + sweep / 2.0;
            double breakFrom = 0.0;
            double breakTo = 0.0;
            double textTheta = middle;
            bool overArc = false;

            if (placed.HasValue && style.Dimtmove == 0)
            {
                // Put by hand with the arc moving with them: the arc runs through their point, and they stand on it there as
                // in the middle of the arc, above it as they read for DIMTAD 1, on it for 0 with the arc broken about them.
                double theta = Math.Atan2(placed.Value.Y - vertex.Y, placed.Value.X - vertex.X);
                // An arc length's words turn about the centre of the arc measured, wherever its dimension's arc has its own.
                GeoPoint2 about = turnsAbout ?? vertex;
                double aside = Math.Atan2(placed.Value.Y - about.Y, placed.Value.X - about.X);
                double tangent = Readable(aside + Math.PI / 2.0);
                var up = new GeoVector2(-Math.Sin(tangent), Math.Cos(tangent));
                // An arc length's words under DIMTAD 2 stand off its arc on the side away from the arc measured: outward where
                // the dimension's arc is the further out, inward where it is nearer the centre. An angle's go by the points measured.
                double upSide =
                    tad == 4 ? -1.0
                    : tad == 2 && arcLength ? Sign(Dot(up, Heading(aside)) * (nearerThanMeasured ? -1.0 : 1.0))
                    : tad == 2
                        ? Sign(
                            Dot(up, Heading(theta)) * (!twoLines.HasValue && radius < near[0] - NearZero ? -1.0 : 1.0)
                        )
                    : 1.0;

                if (levelInside)
                {
                    textAngle = turned ?? 0.0;
                    double off =
                        ((width + before) / 2.0 + gap) * Math.Abs(Math.Sin(tangent))
                        + (height / 2.0 + gap) * Math.Abs(Math.Cos(tangent));
                    at = onInside ? placed.Value : placed.Value + up * (upSide * off);
                }
                else
                {
                    textAngle = tangent;
                    at = onInside ? placed.Value + up * onOffset : placed.Value + up * (upSide * lift);
                }

                if (onInside && arrowsInside)
                {
                    double thetaAlong = AlongSweep(theta, from);
                    double symbolUp = levelInside && !turned.HasValue ? over : 0.0;
                    GeoPoint2 middleOfAll =
                        at
                        - Heading(textAngle) * (before / 2.0)
                        + new GeoVector2(-Math.Sin(textAngle), Math.Cos(textAngle)) * (symbolUp / 2.0);
                    LevelBreak(
                        vertex,
                        radius,
                        middleOfAll,
                        textAngle,
                        width + before,
                        height + symbolUp,
                        gap,
                        thetaAlong,
                        out breakFrom,
                        out breakTo
                    );

                    // Words on the arc that cut into an arrowhead's room send the arrowheads outside, the arc drawn whole: "60%%d"
                    // put 6 degrees from the first ray of an angle of 60 at 35 stands there, as AutoCAD 2021 draws it.
                    if (
                        CutsArrows(
                            breakFrom,
                            breakTo,
                            thetaAlong,
                            from,
                            to,
                            from + (trim1 > 0.0 ? ChordTurn(radius, trim1) : 0.0),
                            to - (trim2 > 0.0 ? ChordTurn(radius, trim2) : 0.0)
                        )
                    )
                    {
                        arrowsInside = false;
                        breakFrom = 0.0;
                        breakTo = 0.0;
                    }
                }
            }
            else if (placed.HasValue)
            {
                at = placed.Value;
                double toward = Math.Atan2(at.Y - vertex.Y, at.X - vertex.X);
                textAngle = Readable(toward + wordsLean + Math.PI / 2.0);

                // Free words (DIMTMOVE 2) stand level where DIMTIH keeps them so, outside the arc too, as AutoCAD 2021 writes
                // them after DIMTEDIT; else they turn about the vertex, an arc length's about the centre of the arc measured.
                if (style.Dimtmove == 2 && !turned.HasValue)
                {
                    GeoPoint2 about = turnsAbout ?? vertex;
                    textAngle = style.Dimtih
                        ? 0.0
                        : Readable(Math.Atan2(at.Y - about.Y, at.X - about.X) + Math.PI / 2.0);
                }

                if (style.Dimtmove == 1)
                {
                    // A leader from the middle of the arc to a landing an arrowhead long, the words level past it.
                    textAngle = 0.0;
                    GeoPoint2 start = vertex + Heading(middle) * radius;

                    // Words put near the arc have no leader, as AutoCAD 2021 draws them: probed with words every 0.05 off an arc of 30
                    // in 26 styles (DIMASZ 1.5, 2.5 and 4, DIMTXT 2.5 and 4, DIMGAP 0.3, 0.625 and 1.5, "60%%d" with 0 to 6 decimals),
                    // the leader appears once the point is far enough off the arc, as far as the landing (half the words, the gap
                    // and an arrowhead) leans: it counts in full for words level with the vertex and by half for words above or
                    // below it.
                    // The band follows the direction the point lies in from the vertex, and is not the same either side of the arc:
                    // probed with "60%%d" put every 0.25 to 0.5 round an angle of 60 degrees at 20 directions or 72 (SHX and Arial,
                    // DIMASZ 1.5 to 4, DIMTXT 1.8 to 4, DIMGAP 0.3 to 1.5, DIMADEC 0 and 4), the outside edge is a length (1.0 to
                    // 1.3) plus 0.53 to 1.07 landings by the cosine of the direction (tables), the inside edge 0.94 plus up to 2.0
                    // more as the cosine falls, plus the landing times the cosine, and the inside edge above or below the vertex
                    // is 2.9 whatever the words. Arial words 2.5 high with a landing of 5.58 have their edges 6.7 out and 6.5 in
                    // beside the vertex, 4.2 out and 2.9 in above it, 6.5 out at 30 degrees (the leader appears from 6.6 there); a
                    // longer landing moves the outside edge a unit for a unit beside the vertex and half a unit above it, and taller
                    // words narrow the inside by 0.2 a unit of height. The band jumps where the point crosses the height of the
                    // arc's middle: probed every 0.1 across it at five distances either side of the arc of 30 (an angle of 60
                    // degrees) the leader came and went at exactly that height, and between the height of the vertex and it the
                    // band narrows as the point rises: outside by 0.18 landings, inside on the left of the vertex by 0.23 and on
                    // the right wider by 0.18. Refitted over 30 000 probes; it is a fit, not a rule (no box of the words against
                    // the arc, rays or arrowheads followed both edges): a5 49 differing of 2 938 to 33, a7 101 of 5 832 to 71, and
                    // the styles above by a quarter. Probed at arcs of 240 out, where the circle is nearly straight, the rule
                    // is the sum of a circle point's distances to two opposite corners of the words' box grown by the landing
                    // staying within twice that half width and DIMEXE, with the curve of the arc in it, and what the nearer
                    // arcs showed besides, as WordsStayOnTheArc has it: it is read from 2.5 landings out (30 out with DIMSCALE 2
                    // is the nearest probed), where it beats this fit in every style (30 out: 106 wrong
                    // of 6 984 here, 63 there, and 58 of 5 670 and 130 of 6 860 against 29 and 93). The fit stays for arc
                    // length dimensions and arcs nearer than that.
                    double distance = (at - vertex).Length;
                    double offArc = distance - radius;
                    double leans = distance > 1E-12 ? Math.Abs(at.X - vertex.X) / distance : 1.0;
                    double landingLen = width / 2.0 + gap + arrow;
                    double middleRise = start.Y - vertex.Y;
                    double rise = at.Y - vertex.Y;
                    bool below = middleRise > 1E-9 && rise > 0.0 && rise < middleRise - 1E-9;
                    double lower = below ? rise / middleRise : 0.0;
                    double innerShift =
                        !below ? 0.0
                        : at.X < vertex.X ? -0.233 * lower
                        : 0.18;
                    // The fit is of DIMSCALE 1 and DIMEXE 1.25: its lengths grow with the scale, and each unit of DIMEXE past it
                    // moves both edges by ExeReach units.
                    double exeMore = ExeReach(leans, at.X < vertex.X) * (beyond - 1.25 * scale);
                    double outerEdge =
                        BandOuterEdge(leans, landingLen, scale)
                        - 0.182 * landingLen * lower
                        + 0.024 * (height - 2.5 * scale)
                        + exeMore;
                    double innerEdge =
                        0.94 * scale
                        - 0.207 * (height - 2.5 * scale)
                        + 1.997 * scale * Math.Pow(Math.Max(0.0, 1.0 - leans), 2.145)
                        + landingLen * (leans + innerShift)
                        + exeMore;

                    // Words exactly above or below the vertex, under DIMTAD 1 and 4, are the one direction AutoCAD 2021 draws another
                    // leader for: its landing runs under (over) the words, from a gap past them on the side the leader comes from to
                    // their far end, and the band is as wide as it is a little off level (StraightEdge: 6.36 out and 5.83 in for
                    // "60°", moving with the words, DIMASZ, DIMEXE and DIMSCALE).
                    bool straight = Math.Abs(at.X - vertex.X) < 1E-9 && (style.Dimtad == 1 || style.Dimtad == 4);

                    if (
                        (at - start).Length > gap + height / 2.0
                        && (
                            straight
                                ? offArc > StraightEdge(6.356, 0.48, scale, width, gap, arrow, beyond, height)
                                    || offArc < -StraightEdge(5.831, 0.456, scale, width, gap, arrow, beyond, height)
                            : !arcLength && radius >= NearestArc * landingLen
                                ? !WordsStayOnTheArc(
                                    vertex,
                                    radius,
                                    start,
                                    at,
                                    landingLen,
                                    height,
                                    beyond,
                                    middle - Math.PI / 6.0,
                                    WordsWidth(style, "60%%d", written, out _) / 2.0 + gap + arrow
                                )
                            : offArc > outerEdge || offArc < -innerEdge
                        )
                    )
                    {
                        double flat = at.X >= start.X ? 1.0 : -1.0;

                        if (straight)
                        {
                            double under = at.Y + (style.Dimtad == 4 ? lift : -lift);
                            var knee = new GeoPoint2(at.X - flat * (width / 2.0 + gap), under);
                            lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(start, knee));
                            lines.Add(
                                new KeyValuePair<GeoPoint2, GeoPoint2>(
                                    knee,
                                    new GeoPoint2(at.X + flat * width / 2.0, under)
                                )
                            );
                        }
                        else
                        {
                            // An arc length's symbol stands before words read from the left, between them and their landing.
                            double reachBack = width / 2.0 + gap + arrow + (flat > 0.0 ? before : 0.0);
                            GeoPoint2 knee = at - new GeoVector2(flat, 0.0) * reachBack;
                            lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(start, knee));
                            lines.Add(
                                new KeyValuePair<GeoPoint2, GeoPoint2>(knee, knee + new GeoVector2(flat, 0.0) * arrow)
                            );
                        }
                    }
                    else if (straight)
                    {
                        // Without a leader such words stand a gap and half their height above (below) the point, as above their landing.
                        at += new GeoVector2(0.0, style.Dimtad == 4 ? -lift : lift);
                    }
                }

                // Words put on the arc, free or level, break it about them, as words in the middle of it do, and send the arrowheads
                // outside where they cut into their room.
                if (arrowsInside)
                {
                    double thetaAt = AlongSweep(Math.Atan2(at.Y - vertex.Y, at.X - vertex.X), from);
                    LevelBreak(vertex, radius, at, textAngle, width, height, gap, thetaAt, out breakFrom, out breakTo);

                    if (
                        CutsArrows(
                            breakFrom,
                            breakTo,
                            thetaAt,
                            from,
                            to,
                            from + (trim1 > 0.0 ? ChordTurn(radius, trim1) : 0.0),
                            to - (trim2 > 0.0 ? ChordTurn(radius, trim2) : 0.0)
                        )
                    )
                    {
                        arrowsInside = false;
                        breakFrom = 0.0;
                        breakTo = 0.0;
                    }
                }
            }
            else if (overExtension)
            {
                // Over the first extension line (DIMJUST 3) or the second, along it past the arc by DIMEXE, DIMGAP and half the
                // words, on the side a linear dimension has them with the chord between the arrow tips for its line, and the
                // extension line run on to their far end, as AutoCAD 2021 draws them: "90%%d" 4.9 wide over the first ray of an
                // angle of 90 at 30, its points at 60, stands 4.33 nearer the vertex than the arc and 1.90 into the angle, the
                // line run 6.78 past the arc.
                int side = style.Dimjust - 3;
                var ray = Heading(side == 0 ? from : to);
                GeoPoint2 foot = vertex + ray * radius;
                // Away from the points the line comes from: toward the vertex where the arc is short of them. Within the line of an
                // angle of two lines, the way its first line was drawn (13 to 14) for DIMJUST 3, the other way for 4.
                GeoVector2 unit =
                    radius < near[side] - NearZero ? -ray
                    : radius > far[side] + NearZero || !twoLines.HasValue ? ray
                    : ray * (side == 0 ? twoLines.Value : -twoLines.Value);
                double readable = Readable(Math.Atan2(unit.Y, unit.X));
                GeoVector2 beside = BesideExtension(
                    readable,
                    (Heading(to) - Heading(from)) * radius,
                        // Under DIMTAD 2 from the vertex for an angle of two lines, and for one of three by the point on the first
                        // ray round the sweep, over either line: with that point 40 out and the arc at 30, away from it.
                        twoLines.HasValue
                            ? ray
                        : radius < near[0] - NearZero ? -ray
                        : ray,
                    tad,
                    false
                );

                bool onIt = tad == 0 || turned.HasValue;
                // Words moved off the arc by DIMATFIT 0 under DIMTMOVE 1 and 2, the arrowheads outside, stand on the line.
                double off =
                    onIt || (!arrowsInside && style.Dimtmove != 0 && style.Dimatfit == 0) ? 0.0
                    : tad == 4 ? -lift
                    : lift;
                textAngle = turned ?? readable;
                // An arc length's symbol is put before the words where they stand, and takes no room of its own here.
                at = foot + unit * (beyond + gap + width / 2.0) + beside * off;
                wordsFirst = side == 0;

                if (extensions[side] is DxfLine extension && !onIt)
                {
                    GeoPoint2 past = foot + unit * (beyond + width + gap);
                    extension.EndPoint = P3(past);

                    // Under DIMFXLON a line run on to the words keeps DIMFXL short of its new end.
                    if (style.DimfxlenOn && style.Dimfxlen * scale < (past - P2(extension.StartPoint)).Length)
                    {
                        extension.StartPoint = P3(past - unit * (style.Dimfxlen * scale));
                    }
                }
            }
            else if (textInside)
            {
                // In the middle of the arc, or next to a ray for DIMJUST 1 and 2 where the words fit there.
                // An arc length dimension's words stand an arrowhead and a gap from the ray, then half of what the fit asked for
                // (the gaps round them, the symbol before them and the turn of the arc counted), measured along the arc, even
                // where that carries them past its middle: probed with the words turned (DIMASZ 0.09 to 0.36, DIMGAP 0.045 to 0.2,
                // text 0.18 and 0.36 high, DIMDEC 0 to 6) they stood within 0.001 of it.
                // Words kept level stand by what their box takes along the arc where it runs through its middle, not what the fit
                // asked for: probed with arcs of 3 put 1.2 out (sweeps 18 to 70 from 10, 100 and 200 degrees, with and without the
                // symbol) and arcs of 10 put 1.2 out (DIMASZ 0.09 to 0.36, DIMGAP 0.045 to 0.2, text 0.18 and 0.36), the room
                // was linear in the width the symbol and the words take, as the sine of the direction of the arc's middle, plus the
                // height as its cosine (each grown by a gap either side), plus a gap at either end of the arc, within 0.002.
                // Aligned words above or below the arc (DIMTAD 1 and the like) leave no gap round them at all.
                double placeNeed = needText;

                // An angle's level words off the arc leave none either (DIMJUST 1 and 2).
                if (!turned.HasValue && (!levelInside || !arcLength) && !onInside)
                {
                    placeNeed = needText - 2.0 * gap;
                }

                double along = arrow + gap + placeNeed / 2.0;
                double side =
                    arcLength ? Math.Min(along / radius, Math.PI)
                    // An angle's words stand by their ray where the arc beside them is too short for both ends as well.
                    : along < 2.0 * radius ? ChordTurn(radius, along)
                    : 0.0;

                if (side > 0.0 && side < Math.PI && (style.Dimjust == 1 || style.Dimjust == 2))
                {
                    // AutoCAD 2021 lays the arrowhead and the half of the words' box next to it by chords, not arcs, so the words
                    // stand a cube of each over 24 radii squared further along: the arc of 3 through 40 degrees put 2.4 out, DIMJUST
                    // 1, aligned words "2.0944" 0.75 wide with the symbol before them and arrowheads 0.18, stand 0.00125 further
                    // (0.00053 for arrowheads 0.5 less 0.18 cubed over 216), each half of the box 0.63 (the words and the symbol
                    // over two, and a gap) or, kept level, its half along the arc as it lies there.
                    double lies = from + sweep / 2.0;
                    double half =
                        levelInside && !turned.HasValue
                            ? (
                                (width + before + 2.0 * gap) * Math.Abs(Math.Sin(lies))
                                + (height + over + 2.0 * gap) * Math.Abs(Math.Cos(lies))
                            ) / 2.0
                            : (width + before) / 2.0 + gap;
                    // That is the first term of the chords' own turn, which the small arcs need whole where the words stand on the arc:
                    // the arrowhead, the gap after it, the half of the box (the gap in it) and the gap besides it each laid by a chord
                    // of its own: the arc of 1 from 0 to 225 degrees put 0.3 out, DIMJUST 1, aligned words "3.9270" 0.75 wide, stand
                    // 170.5 degrees from the second ray as AutoCAD 2021 draws them (the cube put them 166.5, 4 degrees off, and turned
                    // them 4 degrees too far), at 0.45 out 108.0 (the cube 107.6) and at 0.8 out to 0.03 degrees. Words above the arc
                    // (DIMTAD 1) stand as the cube of the arrowhead and the half with its gap has them (arcs of 3 put 1.5 and 2.4 out).
                    double piece = Math.Min(half, placeNeed / 2.0);
                    double rest = placeNeed / 2.0 - piece;
                    double chords =
                        (
                            twoLines.HasValue && tad != 0
                                ? ChordTurn(radius, arrow + gap)
                                : ChordTurn(radius, arrow) + ChordTurn(radius, gap)
                        )
                        + ChordTurn(radius, piece)
                        + (rest > 0.0 ? ChordTurn(radius, rest) : 0.0);

                    if (
                        (onInside || !arcLength)
                        && Math.Max(Math.Max(arrow, gap), Math.Max(piece, rest)) < 2.0 * radius
                        && chords < Math.PI
                    )
                    {
                        side = chords;
                    }
                    else
                    {
                        side += (arrow * arrow * arrow + half * half * half) / (24.0 * radius * radius * radius);
                    }
                }
                double theta =
                    side > 0.0 && style.Dimjust == 1 ? to - side
                    : side > 0.0 && style.Dimjust == 2 ? from + side
                    : middle;
                textTheta = theta;
                wordsFirst = theta < middle - 1E-9;
                double tangent = Readable(theta + wordsLean + Math.PI / 2.0);

                if (style.Dimjust == 1 || style.Dimjust == 2)
                {
                    // Words by a ray read the way those in the middle of the arc would, whichever way their own tangent points:
                    // "3.6652" aligned by the second ray of an arc of 3 from 135 to 205 degrees, its tangent there at 276 degrees,
                    // is turned to 96 by AutoCAD 2021, as the middle's at 260 is turned to 80.
                    double own = theta + wordsLean + Math.PI / 2.0;
                    double across = middle + wordsLean + Math.PI / 2.0;
                    tangent =
                        Math.Atan2(Math.Sin(own), Math.Cos(own))
                        + (Math.Cos(Readable(across) - across) < 0.0 ? Math.PI : 0.0);
                }

                GeoPoint2 point = vertex + Heading(theta) * radius;
                var up = new GeoVector2(-Math.Sin(tangent), Math.Cos(tangent));
                double upSide =
                    tad == 4 ? -1.0
                    // For an angle's words by either ray, the side of the arc away from the point measured on the first ray round
                    // the sweep: a 3-point angle with that point 40 out and its arc at 30 stands them inside under DIMJUST 1 and 2.
                    : tad == 2 && !arcLength && side > 0.0 && (style.Dimjust == 1 || style.Dimjust == 2)
                        ? Sign(
                            Dot(up, Heading(theta)) * (!twoLines.HasValue && radius < near[0] - NearZero ? -1.0 : 1.0)
                        )
                    : tad == 2 ? Sign(Dot(up, away))
                    : 1.0;

                if (turned.HasValue)
                {
                    textAngle = turned.Value;
                    at = point;
                }
                else if (levelInside)
                {
                    textAngle = 0.0;

                    // Words off the arc (DIMTAD 2 and 3) stand with the symbol clear of it too, so half of its room more along the
                    // box: the symbol before words put at 4 degrees stands 0.165 further out, 0.013 at 94; over the words (half of
                    // its 0.054) 0.027 at 94 degrees and 0.002 at 4 (probed).
                    // An angle's words by a ray stand as far off the arc as those in the middle of it would.
                    double lean = arcLength ? tangent : middle + Math.PI / 2.0;
                    double off =
                        ((width + before) / 2.0 + gap) * Math.Abs(Math.Sin(lean))
                        + ((height + over) / 2.0 + gap) * Math.Abs(Math.Cos(lean));
                    at = onInside ? point : point + up * (upSide * off);
                }
                else
                {
                    textAngle = tangent;
                    at = onInside ? point + up * onOffset : point + up * (upSide * lift);
                }

                // The arc broken about the words on it, and about the symbol before them.
                if ((onInside || turned.HasValue) && arrowsInside)
                {
                    // The symbol over level words (DIMARCSYM 1) takes the arc out above them as far as it stands.
                    double symbolUp = levelInside && !turned.HasValue ? over : 0.0;
                    GeoPoint2 middleOfAll =
                        at
                        - Heading(textAngle) * (before / 2.0)
                        + new GeoVector2(-Math.Sin(textAngle), Math.Cos(textAngle)) * (symbolUp / 2.0);
                    LevelBreak(
                        vertex,
                        radius,
                        middleOfAll,
                        textAngle,
                        width + before,
                        height + symbolUp,
                        gap,
                        theta,
                        out breakFrom,
                        out breakTo
                    );

                    // Words by a ray (DIMJUST 1 and 2) whose break reaches an arrowhead's room send both arrowheads outside, the arc
                    // not drawn: "4.1888" level by the second ray of an arc of 3 from 10 to 90 degrees stands with the arc leaving
                    // its box just where the arrowhead's back is, and AutoCAD 2021 draws the arrowheads outside from 80 degrees of
                    // sweep (the arrowhead in at 75, the break ending 2.9 degrees short of it).
                    if (
                        ((!turned.HasValue && (style.Dimjust == 1 || style.Dimjust == 2)) || arcLength && style.Dimtix)
                        && CutsArrows(
                            breakFrom,
                            breakTo,
                            AlongSweep(theta, from),
                            from,
                            to,
                            from + (trim1 > 0.0 ? ChordTurn(radius, trim1) : 0.0),
                            to - (trim2 > 0.0 ? ChordTurn(radius, trim2) : 0.0)
                        )
                    )
                    {
                        arrowsInside = false;
                        arrowsLeftOut = style.Dimtix && style.Dimsoxd;
                        breakFrom = 0.0;
                        breakTo = 0.0;
                    }
                }
            }
            else if (style.Dimtmove != 0 && !turned.HasValue)
            {
                // Over the arc where DIMTMOVE is 1 or 2, out along the middle of the sweep, as AutoCAD 2021 puts words the fit
                // moved out: turned along the arc there, or level where DIMTOH keeps them so. Under 1 a leader runs from the arc
                // to two arrowheads past it, or past the farthest point measured, and on by the words' height for words reading
                // toward the vertex not on the line (DIMTAD 0); turned words stand a gap and half their height beyond, level
                // ones beside a landing. Under 2 the words' middle stands two arrowheads past the arc, or, where the points lie
                // beyond it, a gap past where their box first fits between the extension lines, no further than the farthest
                // point: "8%%d" over an angle of 8 degrees at 20, its points 40 out, at 32.04. Level words there stand clear by
                // what their box, grown by the gap, takes of the middle ray, and at least two gaps past the arc: "25%%d" 10 high
                // over an arc of 60 through points 40 out stands at 80 whichever way the angle points, one over an arc of 30 at
                // 53.75 where its middle is at 12.5 degrees. Words over the arc stay in the middle of it, and AutoCAD 2021 writes
                // its arc point a third of the way round.
                GeoVector2 outward = Heading(middle);
                overArc = true;
                double along = Readable(middle + wordsLean + Math.PI / 2.0);
                textAngle = levelOutside ? 0.0 : along;
                // Level words read upward: toward the vertex below it, not level with it.
                bool towardVertex = levelOutside
                    ? outward.Y < -NearZero
                    : Dot(new GeoVector2(-Math.Sin(along), Math.Cos(along)), outward) < 0.0;
                double farthest = reach ?? 0.0;

                for (int i = 0; i < 2 && !reach.HasValue; i++)
                {
                    farthest = Math.Max(farthest, double.IsInfinity(far[i]) ? near[i] : far[i]);
                }

                if (style.Dimtmove == 1)
                {
                    double knee = Math.Max(radius, farthest) + 2.0 * arrow + (towardVertex && tad != 0 ? height : 0.0);
                    GeoPoint2 start = vertex + outward * radius;

                    if (!levelOutside)
                    {
                        lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(start, vertex + outward * knee));
                        at = vertex + outward * (knee + gap + height / 2.0);
                    }
                    else
                    {
                        // The leader of level words leans from the middle toward the side its landing goes, a quarter of the
                        // drawn arc's sweep, where the arc is no nearer the vertex than the points measured: an angle of 20
                        // degrees from 50, its arc 60 out past points 40 out, has its leader at 55 degrees, one with its arc 39
                        // out straight along 60.
                        double toward = middle;

                        if (radius >= farthest - NearZero)
                        {
                            double quarter = from + sweep / 4.0;
                            toward = Math.Sin(quarter) * Math.Cos(quarter) >= 0.0 ? quarter : from + sweep * 0.75;
                        }

                        var x = new GeoVector2(Math.Cos(toward) > NearZero ? 1.0 : -1.0, 0.0);
                        GeoPoint2 corner = start + Heading(toward) * (knee - radius);
                        bool on = round.On(false);
                        double upSide =
                            tad == 4 ? -1.0
                            : tad == 2 ? Sign(away.Y)
                            : 1.0;
                        // An arc length's symbol is not counted: it stands before the words, over the leader if need be.
                        lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(start, corner));
                        lines.Add(
                            new KeyValuePair<GeoPoint2, GeoPoint2>(corner, corner + x * (on ? arrow : width + gap))
                        );
                        at =
                            corner
                            + x * ((on ? arrow : 0.0) + gap + width / 2.0)
                            + new GeoVector2(0.0, 1.0) * (on ? onOffset : upSide * lift);
                        double around = Math.Atan2(at.Y - vertex.Y, at.X - vertex.X);
                        wordsFirst = ApartRoundTheCircle(around, from) < ApartRoundTheCircle(around, to) - 1E-9;
                    }
                }
                else
                {
                    double across = height / 2.0 + gap;
                    double beside = width / 2.0 + gap;
                    double clear = radius + 2.0 * arrow;

                    if (levelOutside)
                    {
                        // The box of level words, the arc symbol with them, along the middle ray and across it.
                        double halfWidth = (width + before) / 2.0 + gap;
                        double halfHeight = across;
                        double cos = Math.Abs(Math.Cos(middle));
                        double sin = Math.Abs(Math.Sin(middle));
                        across = halfWidth * cos + halfHeight * sin;
                        beside = halfWidth * sin + halfHeight * cos;
                    }

                    if (farthest > radius + NearZero)
                    {
                        double fits = sweep < Math.PI ? beside / Math.Tan(sweep / 2.0) : 0.0;
                        clear = Math.Max(clear, Math.Min(fits, farthest) + across);
                    }
                    else if (levelOutside)
                    {
                        clear = Math.Max(clear, radius + 2.0 * gap + across);
                    }

                    at = vertex + outward * clear;
                }
            }
            else
            {
                // Outside past the first ray (the second for DIMJUST 1): the arc run on, then a line along it to the words.
                bool second = style.Dimjust == 1;
                bool arrowsBeside = false;
                // Level words past a half turn that the arrowheads inside would stand too near send the arrowheads outside as well:
                // probed with arcs of 1 from 0 to 355 degrees by 5, sweeps 181 to 250, put 0.3 to 1.2 out, with and without the
                // symbol, and by the text, arrowhead and gap sizes (1 929 pictures with the words outside, 669 of them with the
                // arrowheads out too), they went out where the words' box (the symbol before them counted) came within 0.9 gaps of
                // an arrowhead standing in and the arc's middle pointed, to the half turn, from a direction on: 101.5 degrees for
                // a box (the words, the symbol and two gaps) 0.93 wide, 30 degrees less for each unit wider, and 40 more for each
                // unit the radius is past 0.3 (all measured at text 0.18 high, here in text heights). 41 of the 1 929 differed
                // from that, 669 from keeping the arrowheads in.
                if (arrowsInside && arcLength && !turned.HasValue && style.Dimtoh && reflex && !second && !noRoom)
                {
                    double flatNow = -GoesRight(from, sweep);
                    double upNow =
                        tad == 4 ? -1.0
                        : tad == 2 ? Sign(away.Y)
                        : 1.0;
                    double shiftNow = round.On(false) ? onOffset : upNow * lift;
                    GeoPoint2 beside =
                        vertex
                        + Heading(from - ChordTurn(radius, arrow)) * radius
                        + new GeoVector2(flatNow * (arrow + gap + before + width / 2.0), shiftNow);
                    double middleDegrees = middle * 180.0 / Math.PI;
                    middleDegrees -= Math.Floor(middleDegrees / 180.0) * 180.0;
                    double lowest =
                        101.5 - 5.5 * ((width + before + 2.0 * gap) / height - 5.06) + 7.35 * (radius / height - 1.63);

                    if (sweep < 185.0 * Math.PI / 180.0)
                    {
                        // Just past the half turn it is not lower than 100.2: the arc of 1 from 10 degrees through 180, 180.0001
                        // and 180.01 (a middle at exactly 100), put 0.3 to 0.51 out, keeps the arrowheads in, through 181 (100.5) it
                        // takes them out.
                        lowest = Math.Max(lowest, 100.2);
                    }

                    if (
                        middleDegrees >= lowest
                        && (
                            ArrowHeadNear(
                                vertex,
                                radius,
                                from,
                                1.0,
                                trim1,
                                beside.X - width / 2.0 - before,
                                beside.Y - height / 2.0,
                                beside.X + width / 2.0,
                                beside.Y + height / 2.0,
                                0.9 * gap
                            )
                            || ArrowHeadNear(
                                vertex,
                                radius,
                                to,
                                -1.0,
                                trim2,
                                beside.X - width / 2.0 - before,
                                beside.Y - height / 2.0,
                                beside.X + width / 2.0,
                                beside.Y + height / 2.0,
                                0.9 * gap
                            )
                        )
                    )
                    {
                        arrowsInside = false;
                        arrowsBeside = true;
                    }
                }

                // The landing of such words stays an arrowhead from the arc with the arrowheads outside beside it, as with them in:
                // the arc of 1 from 20 degrees through 181, put 0.3 out, has its landing 14.9 degrees before the first ray.
                double clear =
                    !arrowsInside && !arrowsBeside ? 2.0 * arrow
                    : noRoom && !hasTicks ? 0.0
                    : arrow;
                double run = clear > 0.0 ? ChordTurn(radius, clear) : 0.0;
                double end = second ? to + run : from - run;

                if (run > 0.0)
                {
                    arcs.Add(
                        second ? new KeyValuePair<double, double>(to, end) : new KeyValuePair<double, double>(end, from)
                    );
                }

                GeoPoint2 point = vertex + Heading(end) * radius;
                GeoVector2 way = second
                    ? new GeoVector2(-Math.Sin(end), Math.Cos(end))
                    : new GeoVector2(Math.Sin(end), -Math.Cos(end));

                // Turned along the arc there, read the way words in the middle of the arc would read.
                double across = middle + wordsLean - Math.PI / 2.0;
                double tangent =
                    end + wordsLean - Math.PI / 2.0 + (Math.Cos(Readable(across) - across) < 0.0 ? Math.PI : 0.0);
                var up = new GeoVector2(-Math.Sin(tangent), Math.Cos(tangent));
                // Turned words led out level stand on their landing whatever DIMTAD says, as AutoCAD 2021 draws them.
                bool on = round.On(false) || turned.HasValue;

                if (levelOutside)
                {
                    // Level words run out the way the arc runs on there, left or right, as AutoCAD 2021 puts those of an angle
                    // whose first ray points at -5 degrees to the left, and at 100 degrees to the right.
                    textAngle = turned ?? 0.0;
                    double flat = way.X < -1E-9 ? -1.0 : 1.0;

                    if (!arcLength && !second)
                    {
                        // The words of an angle, though, go by where its arc point stands, two thirds round: to the right where that is
                        // more than 0.05 above the vertex, else to the left. Probed with the first ray from -3 to 5 degrees and from
                        // 180 on, the arc 12 out (the change came at the arc point's 0.24 degrees, 0.05 up) and again with it 24 and 120
                        // out (0.05 up at 0.12 and 0.024 degrees).
                        flat = (Heading(from + sweep * 2.0 / 3.0) * radius).Y > 0.05 ? 1.0 : -1.0;
                    }

                    if (arcLength)
                    {
                        // An arc length dimension's go by the direction of its first end (the arc's start): to the right where it
                        // points up from the horizontal, to the left where it points down, the other way round past the second
                        // ray (DIMJUST 1); and the room of the arc symbol stands before the words on either side of the landing.
                        flat = GoesRight(from, sweep);
                        flat = second ? -flat : flat;

                        if (reflex && !second)
                        {
                            // Past a half turn they go the other way, by the sign of the sine of the same direction: probed with
                            // arcs of 1 from 0 to 180 degrees by 30 and from 0 to 350 by 10, sweeps 181 to 300, put 0.3 to 1.2 out,
                            // in 770 pictures with the words outside the end was always the first and the words went the other way
                            // in 768. Where the arc point stands is told below, by where the words end up.
                            flat = -flat;
                        }
                    }

                    var x = new GeoVector2(flat, 0.0);
                    double upSide =
                        tad == 4 ? -1.0
                        : tad == 2 ? Sign(away.Y)
                        : 1.0;
                    lines.Add(
                        new KeyValuePair<GeoPoint2, GeoPoint2>(
                            point,
                            point + x * (on ? arrow : arrow + width + 2.0 * gap)
                        )
                    );
                    at =
                        point
                        + x * (arrow + gap + (arcLength ? before : 0.0) + width / 2.0)
                        + new GeoVector2(0.0, 1.0) * (on ? onOffset : upSide * lift);
                }
                else
                {
                    textAngle = tangent;
                    double upSide =
                        tad == 4 ? -1.0
                        : tad == 2 ? Sign(Dot(up, away))
                        : 1.0;

                    if (!on)
                    {
                        lines.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(point, point + way * (width + 2.0 * gap)));
                    }

                    at = point + way * (gap + width / 2.0) + up * (on ? onOffset : upSide * lift);
                }

                // AutoCAD 2021 writes the arc point two thirds of the way round where the middle of the words stands nearer the
                // first end of the arc than the second, a third where it stands nearer the second, by the angle about the vertex
                // each end is from it the short way round, whichever end they hang on to: words run on so far past the first ray
                // that they stand nearer the second keep the third. Past a half turn (the words stand in the half turn left over,
                // or, with their box all but in, a hair inside the arc) this was probed with arcs of 1 from 0, 100 and 250
                // degrees, sweeps 181 to 250, put 0.3 to 0.8 out by 0.01, aligned (DIMJUST 0, 1 and 2), DIMARCSYM 2 and 0, and
                // with the words level: all of the 1 969 pictures with the words outside, where a third (two thirds for aligned
                // words, a third for DIMJUST 1) whatever the distance had 36 of 72 wrong in the first and 6 to 20 of 326 to 556
                // in the others. Level words by the second end of such an arc (DIMTOH, DIMJUST 1) keep the third.
                double around = Math.Atan2(at.Y - vertex.Y, at.X - vertex.X);
                wordsFirst =
                    !(arcLength && reflex && style.Dimtoh && second)
                    && ApartRoundTheCircle(around, from) < ApartRoundTheCircle(around, to) - 1E-9;
            }

            // Words outside the extension lines send an angle's arc point two thirds of the way round only past the first ray.
            wordsOutside &= wordsFirst;

            // DIMSD1 and DIMSD2 take their own side away where the words stand between the extension lines, or were put by hand
            // with the arrowheads in; where the fit moved the words out, and with the arrowheads out under words put by hand,
            // only the two together take anything, as AutoCAD 2021 draws it. Under words over an extension line one alone takes
            // nothing.
            bool sided =
                !overExtension && (textInside ? arrowsInside || !placed.HasValue : arrowsInside && placed.HasValue);
            bool dropFirst = style.Dimsd1 && (style.Dimsd2 || sided);
            bool dropSecond = style.Dimsd2 && (style.Dimsd1 || sided);

            if (arrowsLeftOut)
            {
                // DIMSOXD leaves out the arrowheads that do not fit and the arcs they stand on; the arc between the rays stays
                // (under DIMTIX only with the words on the arc, along it, and neither half suppressed), as AutoCAD 2021 draws an angle of 17 degrees 10 out, broken about words on it and whole
                // where DIMSD1 or DIMSD2 suppresses one half. An arc length keeps none.
                if (
                    !arcLength
                    && !(style.Dimsd1 && style.Dimsd2)
                    && (!style.Dimtix || style.Dimtad == 0 && !(style.Dimsd1 || style.Dimsd2 || style.Dimtih))
                )
                {
                    if (
                        !(style.Dimsd1 || style.Dimsd2)
                        && breakTo > breakFrom
                        && breakTo > from
                        && breakFrom < to
                        && (breakFrom > from || breakTo < to)
                    )
                    {
                        if (breakFrom > from + 1E-12)
                        {
                            arcs.Add(new KeyValuePair<double, double>(from, breakFrom));
                        }

                        if (breakTo < to - 1E-12)
                        {
                            arcs.Add(new KeyValuePair<double, double>(breakTo, to));
                        }
                    }
                    else
                    {
                        arcs.Add(new KeyValuePair<double, double>(from, to));
                    }
                }
            }
            else if (arrowsInside)
            {
                double a = from + (trim1 > 0.0 ? ChordTurn(radius, trim1) : 0.0);
                double b = to - (trim2 > 0.0 ? ChordTurn(radius, trim2) : 0.0);
                bool keepFirst = !dropFirst;
                bool keepSecond = !dropSecond;

                if (!keepFirst && !keepSecond)
                {
                    // Both dimension arc halves suppressed by DIMSD1 and DIMSD2.
                }
                else if (b > a + 1E-12 && breakTo > breakFrom && breakTo > a && breakFrom < b)
                {
                    if (keepFirst && breakFrom > a + 1E-12)
                    {
                        arcs.Add(new KeyValuePair<double, double>(a, breakFrom));
                    }

                    if (keepSecond && breakTo < b - 1E-12)
                    {
                        arcs.Add(new KeyValuePair<double, double>(breakTo, b));
                    }
                }
                else if ((!keepFirst || !keepSecond) && b > a - 1E-12)
                {
                    // Past half a turn, with the words off the arc, AutoCAD 2021 does not split it: with the middle of the angle
                    // above the vertex, or level with it on the left, DIMSD1 leaves it whole and DIMSD2 leaves a piece an
                    // arrowhead long at the first end; else DIMSD1 leaves that piece at the second end and DIMSD2 the whole (angles
                    // of 180.01 to 340 degrees; at 179 one half goes, as it says, and at 180 exactly AutoCAD goes by the last digit
                    // of its sum, one half here).
                    if (!arcLength && sweep > Math.PI + 1E-9 && b > a + 1E-12)
                    {
                        GeoVector2 heading = Heading(from + sweep / 2.0);
                        bool above = heading.Y > 1E-9 || (heading.Y >= -1E-9 && heading.X < 0.0);

                        if (above == keepSecond)
                        {
                            arcs.Add(new KeyValuePair<double, double>(a, b));
                        }
                        else if (above)
                        {
                            arcs.Add(new KeyValuePair<double, double>(a, a + (a - from)));
                        }
                        else
                        {
                            arcs.Add(new KeyValuePair<double, double>(b - (to - b), b));
                        }
                    }
                    else if (b > a + 1E-12)
                    {
                        double underHalf =
                            textInside && !overExtension && !onInside && !turned.HasValue && radius > 1E-12
                                ? ((width + before) / 2.0 + gap) / radius
                                : 0.0;

                        if (keepFirst)
                        {
                            double endArc = Math.Min(b, textTheta + underHalf);

                            if (endArc > a + 1E-12)
                            {
                                arcs.Add(new KeyValuePair<double, double>(a, endArc));
                            }
                        }
                        else
                        {
                            double startArc = Math.Max(a, textTheta - underHalf);

                            if (b > startArc + 1E-12)
                            {
                                arcs.Add(new KeyValuePair<double, double>(startArc, b));
                            }
                        }
                    }
                }
                else if (Math.Abs(b - a) > 1E-12)
                {
                    // Under DIMTIX on a narrow angle AutoCAD 2021 draws the arc from the first arrowhead's back to the second's
                    // even where a > b (e.g. 8 deg at R=20 draws 7.167 to 0.833), with DIMSD1 or DIMSD2 alone too; only an
                    // exact zero-sweep arc is skipped.
                    arcs.Add(new KeyValuePair<double, double>(a, b));
                }
            }
            else
            {
                // The arrowheads outside on arcs of their own, back to back with them, and the arc between by DIMTOFL, or always
                // under words over the arc, as AutoCAD 2021 draws it. A side DIMSD1 or DIMSD2 takes away (dropFirst,
                // dropSecond) has no arc and no arrowhead; the arc between goes only with both.
                if (!(style.Dimsd1 && style.Dimsd2))
                {
                    if (!dropFirst && turn > 1E-12 && !hasTicks && !CadArrowheads.TakesNoRoom(firstName))
                    {
                        arcs.Add(new KeyValuePair<double, double>(from - 2.0 * turn, from - turn));
                    }

                    if (!dropSecond && turn > 1E-12 && !hasTicks && !CadArrowheads.TakesNoRoom(secondName))
                    {
                        arcs.Add(new KeyValuePair<double, double>(to + turn, to + 2.0 * turn));
                    }

                    if ((style.Dimtofl || overArc) && to - from > 1E-12)
                    {
                        arcs.Add(new KeyValuePair<double, double>(from, to));
                    }
                }
            }

            foreach (KeyValuePair<double, double> arc in arcs)
            {
                if (Math.Abs(arc.Value - arc.Key) <= 1E-12)
                {
                    continue;
                }

                picture.Add(
                    Tag(
                        Lined(
                            new DxfArc(P3(vertex), radius, Turned(arc.Key), Turned(arc.Value)),
                            style.Dimclrd,
                            style.Dimlwd,
                            style.Dimltype
                        ),
                        ArcParts(arc.Key, arc.Value, middle)
                    )
                );
            }

            foreach (KeyValuePair<GeoPoint2, GeoPoint2> line in lines)
            {
                picture.Add(
                    Tag(
                        Lined(new DxfLine(P3(line.Key), P3(line.Value)), style.Dimclrd, style.Dimlwd, style.Dimltype),
                        CadStylePart.TextLeader
                    )
                );
            }

            GeoPoint2 start2 = vertex + Heading(from) * radius;
            GeoPoint2 end2 = vertex + Heading(to) * radius;

            if (!arrowsLeftOut)
            {
                // Each arrowhead along the chord from its back on the arc to its tip on the ray; one that takes no room, as a tick,
                // along the arc at its tip, as AutoCAD 2021 turns it.
                double sign = arrowsInside ? 1.0 : -1.0;
                GeoVector2 firstWay =
                    hasTicks || CadArrowheads.TakesNoRoom(firstName)
                        ? new GeoVector2(Math.Sin(from), -Math.Cos(from)) * sign
                        : UnitOf(start2 - (vertex + Heading(from + sign * turn) * radius));
                GeoVector2 secondWay =
                    hasTicks || CadArrowheads.TakesNoRoom(secondName)
                        ? new GeoVector2(-Math.Sin(to), Math.Cos(to)) * sign
                        : UnitOf(end2 - (vertex + Heading(to - sign * turn) * radius));

                if (!dropFirst)
                {
                    AddArrow(picture, style, DxfDimArrowFlag.FirstArrow, start2, firstWay, arrow, allowTicks: false);
                }

                if (!dropSecond)
                {
                    AddArrow(picture, style, DxfDimArrowFlag.SecondArrow, end2, secondWay, arrow, allowTicks: false);
                }
            }

            text.Location = P3(at);
            text.Rotation = textAngle < 0.0 ? textAngle + 2.0 * Math.PI : textAngle;
            picture.Add(text);
            AddFrame(picture, style, at, textAngle, width, height, gap);
            picture.Add(Definition(vertex));
            picture.Add(Definition(start2));
            picture.Add(Definition(end2));
            return picture;
        }

        /// <summary>
        /// Whether level words, the symbol of an arc length dimension before them, lie along the arc's chord as AutoCAD 2021 counts
        /// it for the room both arrowheads need beside them: 1 for an arc whose middle points within a window about 90 degrees
        /// (the upper half) or 275 (the lower), 0 elsewhere, falling over 1.5 degrees at either edge. The window is narrower
        /// for a longer box (<paramref name="box"/>, the words, the symbol and two gaps): 74.6 to 101.6 degrees for 1.26 (and
        /// 259 to 288), 64 to 114 for 0.58. <paramref name="inset"/> takes that many degrees off either edge.
        /// </summary>
        /// <remarks>
        /// Probed with arcs of 10 from 64 to 104 and 170 to 345 degrees put 12 out (DIMASZ 0.2 and 0.36, chords 1.5 to 2.7 by
        /// 0.01): the chord that first took both arrowheads with the words ran 0.12 later than the chord that took them alone
        /// for arcs from 69 to 95 degrees, and no later for those from 64 to 67 and from 96 on (the middle of an arc of 2.3
        /// across is 6.6 degrees on from where it starts); in the lower half it came at 255 and went at 285. It was 0.12 at 90
        /// degrees and none at 60, not a power of the sine. Words of a single digit (box 0.58, arcs of 10 from 0 to 175 degrees)
        /// had it from 65 to 110: the window's half width is fitted as 4.65 degrees and 11.15 over the box, its middle as 91
        /// less 2.3 times the box, from those two.
        /// </remarks>
        private static double LevelAlongChord(double toward, double box, double moved = 0.0, double inset = 0.0)
        {
            double degrees = toward * 180.0 / Math.PI;
            degrees -= Math.Floor(degrees / 360.0) * 360.0;
            double half = 4.65 + 11.15 / Math.Max(box, 0.1) - inset;
            double centre = 91.0 - 2.3 * box - moved;
            return Math.Max(
                Window(degrees, centre - half, centre + half),
                Window(degrees, centre + 185.4 - half, centre + 185.4 + half)
            );
        }

        /// <summary>1 between two angles, falling to 0 over 1.5 degrees outside them.</summary>
        private static double Window(double degrees, double low, double high) =>
            Math.Max(0.0, Math.Min(1.0, Math.Min((degrees - low + 0.75) / 1.5, (high + 0.75 - degrees) / 1.5)));

        /// <summary>How far apart two directions are the short way round: up to half a turn.</summary>
        private static double ApartRoundTheCircle(double a, double b) =>
            Math.Abs(Math.IEEERemainder(a - b, 2.0 * Math.PI));

        /// <summary>The angle about the centre of a chord of a length on a circle of a radius: half a turn for a chord past its width.</summary>
        private static double ChordTurn(double radius, double length) =>
            2.0 * Math.Asin(Math.Min(1.0, length / (2.0 * radius)));

        private static GeoVector2 Heading(double angle) => new GeoVector2(Math.Cos(angle), Math.Sin(angle));

        private static GeoVector2 UnitOf(GeoVector2 v) => v.Length > 1E-12 ? v / v.Length : new GeoVector2(1.0, 0.0);

        private static double Sign(double value) => value < 0.0 ? -1.0 : 1.0;

        /// <summary>
        /// Whether words standing on the arc, broken between two angles, cut into the room of an arrowhead at either end: the words'
        /// middle (<paramref name="theta"/>) between the rays, their break reaching back past where an arrowhead's back is.
        /// </summary>
        private static bool CutsArrows(
            double breakFrom,
            double breakTo,
            double theta,
            double from,
            double to,
            double firstBack,
            double secondBack
        ) =>
            breakTo > breakFrom
            && theta > from + 1E-9
            && theta < to - 1E-9
            && ((breakFrom < firstBack && breakTo > from) || (breakTo > secondBack && breakFrom < to));

        /// <summary>
        /// 1 where the level words of an arc length dimension outside the arc go to the right of their landing, -1 to the left:
        /// by the sine of the direction a third of the way round the arc, to the right where it points up.
        /// </summary>
        private static double GoesRight(double from, double sweep)
        {
            double goes = from + sweep / 3.0;
            double s = Math.Sin(goes);
            return s > 1E-9 || (s >= -1E-9 && Math.Cos(goes) > 0.0) ? 1.0 : -1.0;
        }

        /// <summary>
        /// Whether an arrowhead standing in at the end of the arc (<paramref name="angle"/>, its back <paramref name="sign"/> times
        /// its length along the arc) comes within <paramref name="within"/> of the box of words: the arrowhead a triangle a third
        /// as wide as it is long.
        /// </summary>
        private static bool ArrowHeadNear(
            GeoPoint2 vertex,
            double radius,
            double angle,
            double sign,
            double length,
            double left,
            double bottom,
            double right,
            double top,
            double within
        )
        {
            if (length <= 0.0)
            {
                return false;
            }

            GeoPoint2 tip = vertex + Heading(angle) * radius;
            GeoPoint2 back = vertex + Heading(angle + sign * ChordTurn(radius, length)) * radius;
            GeoVector2 along = UnitOf(tip - back);
            GeoVector2 side = new GeoVector2(-along.Y, along.X) * (length / 6.0);
            GeoPoint2[] corners = { tip, back + side, back - side };

            for (int i = 0; i < 3; i++)
            {
                GeoPoint2 p = corners[i];
                GeoVector2 s = corners[(i + 1) % 3] - p;

                for (int k = 0; k <= 16; k++)
                {
                    GeoPoint2 q = p + s * (k / 16.0);
                    double dx = Math.Max(Math.Max(left - q.X, q.X - right), 0.0);
                    double dy = Math.Max(Math.Max(bottom - q.Y, q.Y - top), 0.0);

                    if (Math.Sqrt(dx * dx + dy * dy) < within)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>An angle brought within a turn above <paramref name="from"/>, so that it can be compared with the sweep that starts there.</summary>
        private static double AlongSweep(double angle, double from)
        {
            double turn = 2.0 * Math.PI;
            double a = angle - from;
            a -= Math.Floor(a / turn) * turn;
            return from + a;
        }

        /// <summary>
        /// The angles about the vertex between which an arc through words centred on it is taken out: where the arc leaves the
        /// box of the words grown by the gap, either side of the angle of the words.
        /// </summary>
        private static void LevelBreak(
            GeoPoint2 vertex,
            double radius,
            GeoPoint2 at,
            double angle,
            double width,
            double height,
            double gap,
            double theta,
            out double low,
            out double high
        )
        {
            var x = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            var y = new GeoVector2(-x.Y, x.X);
            double a = width / 2.0 + gap;
            double b = height / 2.0 + gap;
            low = theta;
            high = theta;
            double lowest = double.MaxValue;
            double highest = double.MinValue;

            // Each side of the box, as a + s t for t from 0 to 1, meets the circle where |a + s t - vertex| = radius.
            GeoPoint2[] corners = { at - x * a - y * b, at + x * a - y * b, at + x * a + y * b, at - x * a + y * b };

            for (int i = 0; i < 4; i++)
            {
                GeoPoint2 p = corners[i];
                GeoVector2 s = corners[(i + 1) % 4] - p;
                GeoVector2 d = p - vertex;
                double qa = Dot(s, s);
                double qb = 2.0 * Dot(d, s);
                double qc = Dot(d, d) - radius * radius;
                double disc = qb * qb - 4.0 * qa * qc;

                if (qa <= 1E-24 || disc < 0.0)
                {
                    continue;
                }

                foreach (
                    double t in new[] { (-qb - Math.Sqrt(disc)) / (2.0 * qa), (-qb + Math.Sqrt(disc)) / (2.0 * qa) }
                )
                {
                    if (t < -1E-12 || t > 1.0 + 1E-12)
                    {
                        continue;
                    }

                    GeoPoint2 q = p + s * t;
                    double off = Math.IEEERemainder(Math.Atan2(q.Y - vertex.Y, q.X - vertex.X) - theta, 2.0 * Math.PI);
                    lowest = Math.Min(lowest, off);
                    highest = Math.Max(highest, off);
                }
            }

            // An arc that leaves the point at the words' angle outside their box (its corner clipped by the circle) is broken only
            // where the circle meets the box: "60%%d" of 3 wide, a gap of 1.5, put 5 off an arc of 30 at 30 degrees, from 29.45 to 29.53.
            if (lowest > highest)
            {
                return;
            }

            low = theta + lowest;
            high = theta + highest;
        }
    }
}
