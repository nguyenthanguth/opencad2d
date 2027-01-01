using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The ordinate dimensions: DIMORDINATE, and the picture of an ordinate dimension.</summary>
    /// <remarks>
    /// An ordinate dimension measures how far a point stands from the origin of the UCS along its X axis (an X datum) or its Y
    /// axis (a Y datum), as AutoCAD's: the point (300, 40) in the world measures 300 along X, its leader running from the
    /// point square to the axis measured, jogged where it ends to one side, and the words past its end.
    /// </remarks>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> DimOrdinate(CadCommandContext c) => DimOrdinateFrom(c, null);

        /// <summary>
        /// DIMORDINATE: the feature location (or the one given), then the leader endpoint, an X datum where the leader runs more
        /// along Y than along X, else a Y datum, as AutoCAD decides; Xdatum and Ydatum say which, Mtext and Text give the words
        /// (&lt;&gt; for the measurement), Angle turns them. When <paramref name="fromDim"/> is true (DIM's Ordinate option),
        /// loops "Specify feature location or [Undo]:" with Undo at the leader endpoint prompt cancelling that feature point
        /// and Undo or Enter at the feature prompt returning to DIM.
        /// </summary>
        private static IEnumerable<CadPrompt> DimOrdinateFrom(
            CadCommandContext c,
            GeoPoint2? given,
            bool fromDim = false
        )
        {
            DxfDimStyleTableRecord style = DimStyle(c, CadDimStyleKind.Ordinate);

            if (style == null)
            {
                c.Write(CadTexts.Get("cmd.common.no-dimension-style"));
                yield break;
            }

            while (true)
            {
                GeoPoint2 feature;
                GeoPoint2? last = null;

                if (given.HasValue)
                {
                    feature = given.Value;
                    given = null;
                }
                else
                {
                    last = c.Session.LastPoint;
                    yield return (
                        fromDim
                            ? CadPrompt.ForPoint(
                                CadTexts.Get("cmd.dimension-ordinate.specify-feature-location"),
                                null,
                                new[] { "Undo" }
                            )
                            : CadPrompt.ForPoint(CadTexts.Get("cmd.dimension-ordinate.specify-feature-location"))
                    )
                        .SnappingFrom(last.Value)
                        .Refusing(CadTexts.Get("error.dimension-ordinate.invalid-point-input"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    feature = c.Input.Point;
                }

                // The feature is the ordinate's point 1, tied as AutoCAD 2021 ties it (group 90 of its DIMASSOC 2): a perpendicular or a
                // tangent drawn from the last point, which is not tied with it.
                DxfOsnapPointRef tied = CadDimAssociation.WithoutLastPoint(
                    CadDimAssociation.FromSnap(c.Document, 1, c.Input.Snap, last)
                );
                DxfViewport throughVp =
                    tied?.ViewportHandle != null ? c.Document.FindEntity(tied.ViewportHandle) as DxfViewport : null;
                DxfDimStyleTableRecord effectiveStyle = style;

                if (throughVp != null)
                {
                    effectiveStyle = DimStyle(c, CadDimStyleKind.Ordinate);
                    ApplyViewportScale(effectiveStyle, throughVp);
                }

                if (!fromDim && c.Database.DimAssoc == 2 && tied == null)
                {
                    c.Write(CadTexts.Get("cmd.dimension-ordinate.non-associative-dimension-created"));
                }

                bool? xDatum = null;
                string text = null;
                bool textGiven = false;
                double? turn = null;
                string[] leaderKeywords = fromDim
                    ? new[] { "Xdatum", "Ydatum", "Mtext", "Text", "Angle", "Undo" }
                    : new[] { "Xdatum", "Ydatum", "Mtext", "Text", "Angle" };

                while (true)
                {
                    // The dimension the leader's end at the cursor would make, along the axis the leader's way chooses unless one was.
                    string words = text;
                    bool? chosen = xDatum;
                    double? turned = turn;
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.dimension-ordinate.specify-leader-endpoint"),
                            feature,
                            leaderKeywords
                        )
                        .Refusing(CadTexts.Get("error.dimension-ordinate.invalid-point-input"))
                        .Previewing(DimPreview(c, effectiveStyle, input =>
                            {
                                CadUcs system = c.Session.Ucs;
                                GeoVector2 way = system.ToUcs(input.Point - feature);

                                return (input.Point - feature).Length <= c.Session.Tolerance.EqualPoint
                                    ? null
                                    : OrdinateMade(
                                        c,
                                        effectiveStyle,
                                        chosen ?? Math.Abs(way.Y) > Math.Abs(way.X),
                                        throughVp != null
                                            ? P2(CadDimAssociation.ModelUcsOriginOnSheet(throughVp))
                                            : new GeoPoint2(system.Origin.X, system.Origin.Y),
                                        system.Angle,
                                        feature,
                                        input.Point,
                                        words,
                                        turned,
                                        out _,
                                        out _
                                    );
                            }));

                    if (c.Input.Is("Xdatum") || c.Input.Is("Ydatum"))
                    {
                        xDatum = c.Input.Is("Xdatum");
                        continue;
                    }

                    if (c.Input.Is("Mtext") || c.Input.Is("Text"))
                    {
                        CadUcs system = c.Session.Ucs;
                        bool along = xDatum
                            ?? (
                                !c.Session.Cursor.HasValue
                                || Math.Abs(system.ToUcs(c.Session.Cursor.Value - feature).Y)
                                    > Math.Abs(system.ToUcs(c.Session.Cursor.Value - feature).X)
                            );
                        GeoPoint2 local = system.ToUcs(feature);
                        yield return DimTextPrompt(c, style, Math.Abs(along ? local.X : local.Y));
                        ReadDimText(c, ref text);
                        textGiven = true;
                        continue;
                    }

                    if (c.Input.Is("Angle"))
                    {
                        var askedAngle = new Ref<double?>();

                        foreach (
                            CadPrompt prompt in AskDimAngle(
                                c,
                                CadTexts.Get("cmd.dimension-ordinate.specify-angle-of-dimension-text"),
                                null,
                                askedAngle
                            )
                        )
                        {
                            yield return prompt;
                        }

                        if (askedAngle.Value.HasValue)
                        {
                            turn = TextAngle(c, askedAngle.Value.Value);
                        }

                        continue;
                    }

                    break;
                }

                if (fromDim && c.Input.Is("Undo"))
                {
                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                CadUcs ucs = c.Session.Ucs;
                GeoPoint2 end = c.Input.Point;
                GeoVector2 leader = ucs.ToUcs(end - feature);
                bool alongX = xDatum ?? Math.Abs(leader.Y) > Math.Abs(leader.X);
                GeoPoint2 origin =
                    throughVp != null
                        ? P2(CadDimAssociation.ModelUcsOriginOnSheet(throughVp))
                        : new GeoPoint2(ucs.Origin.X, ucs.Origin.Y);

                if (IsExplodedDim(c) && !textGiven)
                {
                    GeoPoint2 local = ucs.ToUcs(feature);
                    yield return DimTextPrompt(c, effectiveStyle, Math.Abs(alongX ? local.X : local.Y));
                    ReadDimText(c, ref text);
                }

                DxfOsnapPointRef[] ordinateTies =
                    throughVp != null && tied != null
                        ? new[] { CadDimAssociation.OrdinateOrigin(throughVp), tied }
                        : new[] { tied };
                CadDimAssociation.Tie(
                    c,
                    OrdinateDimension(c, effectiveStyle, alongX, origin, ucs.Angle, feature, end, text, turn, true),
                    ordinateTies
                );

                if (!fromDim)
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// Makes an ordinate dimension of a point from an origin, along the X (or the Y) axis of a system turned by
        /// <paramref name="turn"/>, its leader ending at a point; its words given or the measurement, turned where
        /// <paramref name="textAngle"/> says; on <paramref name="layer"/> where one is given, as a row goes on its base's. The
        /// handle of the dimension, or null where it was not made.
        /// </summary>
        private static string OrdinateDimension(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            bool xDatum,
            GeoPoint2 origin,
            double turn,
            GeoPoint2 feature,
            GeoPoint2 end,
            string text,
            double? textAngle,
            bool echo,
            string layer = null,
            bool allowExplode = true,
            List<string> added = null
        )
        {
            List<DxfEntity> picture = OrdinateMade(
                c,
                style,
                xDatum,
                origin,
                turn,
                feature,
                end,
                text,
                textAngle,
                out DxfOrdinateDimension made,
                out string words
            );

            if (picture == null)
            {
                if (echo)
                {
                    c.Write(CadTexts.Get("cmd.dimension-ordinate.invalid-the-leader-has-no-length"));
                }

                return null;
            }

            if (echo && !(allowExplode && IsExplodedDim(c)))
            {
                c.Write(CadTexts.Format("cmd.common.dimension-text", words));
            }

            CadEditResult placed = Place(
                c,
                style,
                TextHeight(c, style),
                made,
                picture,
                onLayer: layer,
                allowExplode: allowExplode
            );
            CollectAdded(placed, added);
            return AddedHandle(placed);
        }

        /// <summary>
        /// The picture of an ordinate dimension and the dimension, as <see cref="OrdinateDimension"/> adds them and the prompt
        /// of the leader's end previews them; null where the leader has no length.
        /// </summary>
        private static List<DxfEntity> OrdinateMade(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            bool xDatum,
            GeoPoint2 origin,
            double turn,
            GeoPoint2 feature,
            GeoPoint2 end,
            string text,
            double? textAngle,
            out DxfOrdinateDimension made,
            out string words
        )
        {
            made = null;
            words = null;

            if ((end - feature).Length <= c.Session.Tolerance.EqualPoint)
            {
                return null;
            }

            made = new DxfOrdinateDimension(xDatum, P3(feature), P3(end), text ?? string.Empty, null)
            {
                Origin = P3(origin),
            };

            if (turn != 0.0)
            {
                made.HorizontalRotation = WholeTurnRadians(-turn);
            }

            var axis = xDatum
                ? new GeoVector2(Math.Cos(turn), Math.Sin(turn))
                : new GeoVector2(-Math.Sin(turn), Math.Cos(turn));
            double measured = Math.Abs((feature - origin).X * axis.X + (feature - origin).Y * axis.Y);
            string drawnWords = Words(c, style, made, measured, text, string.Empty);
            words = DimTextDefault(c, style, measured, false);
            // Words turned to an angle of their own are one text of two lines, as of a linear dimension.
            drawnWords = textAngle.HasValue ? PartedAtX(drawnWords) : drawnWords;
            double textHeight = TextHeight(c, style);
            return WithTextAngle(
                style,
                made,
                Ordinate(style, DrawnScale(c, style), textHeight, origin, feature, end, xDatum, turn, drawnWords),
                textAngle
            );
        }

        // The width of words parted at \X, the wider of the two texts, and how high each is laid out.
        private static double PartedWidth(
            DxfDimStyleTableRecord style,
            string over,
            string under,
            double height,
            out double overHeight,
            out double underHeight
        )
        {
            overHeight = underHeight = height;
            double first = string.IsNullOrEmpty(over) ? 0.0 : WordsWidth(style, over, height, out overHeight);
            double second = string.IsNullOrEmpty(under) ? 0.0 : WordsWidth(style, under, height, out underHeight);
            return Math.Max(first, second);
        }

        /// <summary>
        /// The picture of an ordinate dimension, as AutoCAD 2021 draws it: the leader from DIMEXO off the point square to the axis
        /// measured, a jog to the side of its end two arrowheads before it and a last leg of two arrowheads to its end (one
        /// straight line where its end is in line with the point; under DIMFXLON the first leg, or the one line, DIMFXL long up to
        /// the jog or the end), and the words past the end along the leader, DIMGAP off it,
        /// turned along it, an X datum's a quarter turn more; where DIMTAD is not 0 the leader runs on under them and they stand
        /// beside it by DIMGAP and half their height (below it for 4); words moved free under DIMTMOVE 2 (<paramref name="free"/>)
        /// leave it ending at its end.
        /// </summary>
        /// <remarks>
        /// An X datum of the point (300, 40) with its leader ending at (310, 80), arrowheads of 2.5: the leader runs up from
        /// (300, 40.625) to (300, 70), across to (310, 75) and up to (310, 80), as AutoCAD 2021 draws it.
        /// </remarks>
        internal static List<DxfEntity> Ordinate(
            DxfDimStyleTableRecord style,
            double dimscale,
            double textHeight,
            GeoPoint2 origin,
            GeoPoint2 feature,
            GeoPoint2 end,
            bool xDatum,
            double turn,
            string words,
            bool free = false,
            GeoPoint2? placed = null
        )
        {
            Sizes(
                style,
                dimscale,
                textHeight,
                out double scale,
                out double arrow,
                out double height,
                out double gap,
                out double offset,
                out _
            );
            // Words parted at \X are two texts, one each side of the leader, as of a linear dimension and as AutoCAD 2021
            // writes them: "50" at 50.18 and "below" at 49.82 about a leader at 50.
            bool split = TrySplitDimensionX(words, out string over, out string under);

            if (split && HasAlignmentCode(over) && !HasAlignmentCode(under))
            {
                under = over.Substring(0, 4) + under;
            }

            var picture = new List<DxfEntity>();
            var x = new GeoVector2(Math.Cos(turn), Math.Sin(turn));
            var y = new GeoVector2(-Math.Sin(turn), Math.Cos(turn));
            GeoVector2 square = xDatum ? y : x;
            GeoVector2 measured = xDatum ? x : y;
            double reach = (end - feature).X * square.X + (end - feature).Y * square.Y;
            double aside = (end - feature).X * measured.X + (end - feature).Y * measured.Y;
            // With words placed by hand the leader runs toward them, whichever side of the point its end is on.
            double toward = placed.HasValue
                ? (placed.Value - feature).X * square.X + (placed.Value - feature).Y * square.Y
                : reach;
            GeoVector2 way = toward < 0.0 ? -square : square;
            double leg = 2.0 * arrow;
            double first = Math.Max(leg, Math.Abs(reach) - 2.0 * leg);

            // The words read along the leader as AutoCAD turns them, not turned to read from below: 120 degrees in a UCS turned 30.
            double angle = Turned(turn + (xDatum ? Math.PI / 2.0 : 0.0));
            DxfEntity text = Words(style, default, angle, height, split ? over : words, scale);
            DxfEntity second = split ? Words(style, default, angle, height, under, scale) : null;
            // The words laid out as high as the font measures them, past the height their text is written with.
            double overHeight = height;
            double underHeight = height;
            double width;

            if (split)
            {
                width = PartedWidth(style, over, under, height, out overHeight, out underHeight);
                height = overHeight + underHeight + 2.0 * gap;
            }
            else
            {
                width = WordsWidth(style, words, height, out height);
            }

            int tad = style.Dimtad;
            GeoPoint2 jogged = end - way * leg;
            GeoPoint2 last = tad != 0 && !free ? end + way * (gap + width) : end;

            if (Math.Abs(aside) <= 1E-9)
            {
                // Under DIMFXLON the line runs DIMFXL back from its end at the words, as AutoCAD 2021 draws it.
                double start = ExtensionStart(style, scale, offset, (last - feature).Length);
                picture.Add(
                    Lined(new DxfLine(P3(feature + way * start), P3(last)), style.Dimclre, style.Dimlwe, style.Dimltex2)
                );
            }
            else
            {
                // Under DIMFXLON the first leg runs DIMFXL back from the jog, no nearer the point than DIMEXO, as AutoCAD 2021
                // draws it: the jog at 939.28 and DIMFXL 10 start it at 929.28, DIMFXL 50 at DIMEXO off the point.
                double from = ExtensionStart(style, scale, offset, first);
                picture.Add(
                    Lined(
                        new DxfLine(P3(feature + way * from), P3(feature + way * first)),
                        style.Dimclre,
                        style.Dimlwe,
                        style.Dimltex2
                    )
                );
                picture.Add(
                    Lined(
                        new DxfLine(P3(feature + way * first), P3(jogged)),
                        style.Dimclre,
                        style.Dimlwe,
                        style.Dimltex2
                    )
                );
                picture.Add(Lined(new DxfLine(P3(jogged), P3(last)), style.Dimclre, style.Dimlwe, style.Dimltex2));
            }

            var above = new GeoVector2(-Math.Sin(angle), Math.Cos(angle));
            double lift =
                tad == 0 || split ? 0.0
                : tad == 4 ? -(gap + height / 2.0)
                : gap + height / 2.0;
            // A box round the words (DIMGAP below nought) stands off the line they are beside: the words another gap off.
            lift += style.Dimgap < 0.0 ? Math.Sign(lift) * gap : 0.0;
            GeoPoint2 wordsAt = end + way * (gap + width / 2.0) + above * lift;

            if (split)
            {
                // Each text stands off the leader by the gap; the point between them is the words'.
                foreach (
                    (DxfEntity part, double off) in new[]
                    {
                        (text, gap + overHeight / 2.0),
                        (second, -(gap + underHeight / 2.0)),
                    }
                )
                {
                    ((DxfMText)part).Location = P3(wordsAt + above * off);
                    WordsStarts.Add((DxfMText)part, new StrongBox<GeoPoint3>(P3(wordsAt)));
                    picture.Add(part);
                }
            }
            else
            {
                ((DxfMText)text).Location = P3(wordsAt);
                picture.Add(text);
            }

            GeoPoint2 boxed = split ? wordsAt + above * ((overHeight - underHeight) / 2.0) : wordsAt;
            AddFrame(picture, style, boxed, angle, width, height, gap);
            picture.Add(Definition(feature));
            picture.Add(Definition(end));
            picture.Add(Definition(origin));
            return picture;
        }

        /// <summary>The picture of an ordinate dimension of the drawing from its points.</summary>
        private static List<DxfEntity> OrdinatePicture(
            DxfDimension dimension,
            DxfDimStyleTableRecord style,
            double textHeight,
            DxfOrdinateDimension ordinate
        )
        {
            if (
                !IsFinitePoint(ordinate.Origin)
                || !IsFinitePoint(ordinate.DefiningPoint)
                || !IsFinitePoint(ordinate.LeaderEndPoint)
                || !IsFiniteNumber(ordinate.HorizontalRotation)
            )
            {
                return null;
            }

            GeoPoint2 feature = P2(ordinate.DefiningPoint);
            GeoPoint2 end = P2(ordinate.LeaderEndPoint);

            if (!IsFiniteSpan(feature, end) || (end - feature).Length <= 1E-12)
            {
                return null;
            }

            string own = Formatted(dimension, ordinate.Measurement, string.Empty);
            return Ordinate(
                style,
                style.Dimscale,
                textHeight,
                P2(ordinate.Origin),
                feature,
                end,
                ordinate.UsingXAxis,
                -ordinate.HorizontalRotation,
                ExplicitTextRotation(dimension) == null ? own : PartedAtX(own),
                !dimension.UsingDefaultTextPosition && style.Dimtmove == 2,
                dimension.UsingDefaultTextPosition || style.Dimtmove == 2
                    ? (GeoPoint2?)null
                    : P2(dimension.TextPosition)
            );
        }
    }
}
