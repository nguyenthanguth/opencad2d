using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// DIMARC, the arc length dimension, and its picture, as AutoCAD 2021 makes and draws them: the length of an arc, or of a
    /// part of it, along an arc of its own with the arc symbol of DIMARCSYM, stored as the library's
    /// <see cref="DxfArcDimension"/>.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// The angle of sweep from which the extension lines of an arc length dimension run from the centre, not along the middle
        /// of the arc: 90 degrees less a millionth of a radian, as AutoCAD 2021 takes it (arcs from 0 to 1.570796 radians, which
        /// are 0.3 millionths short of 90 degrees, and on down to 1.0 millionths short, run from the centre; 1.1 short does not).
        /// </summary>
        private const double RadialFrom = Math.PI / 2.0 - 1E-6;

        /// <summary>
        /// The angle of sweep from which an arc length dimension is laid out as past a half turn: half a turn less a thousandth of a
        /// millionth of a radian (arcs from 10 degrees of 179.9999 degrees, 1.7 millionths short, are not, those of 180 degrees
        /// through ten-decimal radians, 0.00001 millionths over, are).
        /// </summary>
        private const double ReflexFrom = Math.PI - 1E-9;

        /// <summary>
        /// <see cref="ReflexFrom"/> for an arc that starts at 0 degrees, which AutoCAD 2021 keeps laid out as under half a turn
        /// until it is a few millionths of a radian over (the arcs of 1 from 0 through 180.0001 degrees, 1.7 millionths over, are
        /// still, through 180.001, 17 millionths, are not; from any other start, 10 to 350 degrees, 180 degrees already is not).
        /// </summary>
        private const double ReflexFromZero = Math.PI + 5E-6;

        /// <summary>
        /// DIMARC: an arc or the arc segment of a polyline (picked on it), then where the dimension goes, with Mtext and Text for
        /// its words, Angle for theirs, Partial for the length between two points of the arc, and Leader (No leader) for a leader
        /// from the words to the arc, offered where the arc sweeps more than 90 degrees. A point in the sector the arc does not
        /// sweep dimensions the rest of its circle. The dimension is tied to the arc, or to the segment by its marker, as
        /// AutoCAD 2021 ties it (<see cref="CadDimAssociation.ArcLengthEnds"/>).
        /// </summary>
        private static IEnumerable<CadPrompt> DimArc(CadCommandContext c)
        {
            DxfDimStyleTableRecord style = DimStyle(c, CadDimStyleKind.Linear);

            if (style == null)
            {
                c.Write(CadTexts.Get("cmd.common.no-dimension-style"));
                yield break;
            }

            DxfEntity picked;
            DxfViewport throughVp = null;
            GeoPoint2 center;
            GeoPoint2 modelCenter;
            double radius;
            double start;
            double modelStart;
            double sweep;
            int marker = 0;

            while (true)
            {
                yield return CadPrompt
                    .ForEntity(CadTexts.Get("cmd.dimension-arc.select-arc-or-polyline-arc-segment"))
                    .ThroughViewports()
                    .MissingQuietly();

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                picked = c.Document.FindEntity(c.Input.Handles[0]);
                KeepObjectHeights(c, picked);
                DxfViewport vp =
                    c.Input.ViewportHandle != null
                        ? c.Document.FindEntity(c.Input.ViewportHandle) as DxfViewport
                        : null;

                if (picked is DxfArc arc && arc.Radius > c.Session.Tolerance.EqualPoint)
                {
                    modelCenter = new GeoPoint2(arc.Center.X, arc.Center.Y);
                    modelStart = arc.StartAngle;
                    sweep = Turned(arc.EndAngle - arc.StartAngle);
                    sweep = sweep <= 1E-12 ? 2.0 * Math.PI : sweep;

                    if (vp != null)
                    {
                        throughVp = vp;
                        center = CadViewports.ToPaper(vp, modelCenter);
                        radius = arc.Radius * CadDimAssociation.ViewportScale(vp);
                        GeoPoint2 startPaper = CadViewports.ToPaper(vp, P2(arc.StartPoint));
                        start = Math.Atan2(startPaper.Y - center.Y, startPaper.X - center.X);
                    }
                    else
                    {
                        center = modelCenter;
                        radius = arc.Radius;
                        start = modelStart;
                    }

                    break;
                }

                GeoPoint2? pickedModel = c.Input.IsPickedAt
                    ? (vp != null ? CadViewports.ToModel(vp, c.Input.Point) : c.Input.Point)
                    : (GeoPoint2?)null;

                if (
                    picked is DxfPolyline polyline
                    && CadDimAssociation.ArcSegmentAt(
                        polyline,
                        pickedModel,
                        out modelCenter,
                        out double modelRadius,
                        out modelStart,
                        out sweep,
                        out marker
                    )
                )
                {
                    // The arc segment of a polyline picked, measured as an arc: a segment of a polyline runs the way its bulge says,
                    // but the arc is taken counter-clockwise from its start, as AutoCAD 2021 writes it.
                    if (vp != null)
                    {
                        throughVp = vp;
                        center = CadViewports.ToPaper(vp, modelCenter);
                        radius = modelRadius * CadDimAssociation.ViewportScale(vp);
                        GeoPoint2 startOnModel = new GeoPoint2(
                            modelCenter.X + modelRadius * Math.Cos(modelStart),
                            modelCenter.Y + modelRadius * Math.Sin(modelStart)
                        );
                        GeoPoint2 startPaper = CadViewports.ToPaper(vp, startOnModel);
                        start = Math.Atan2(startPaper.Y - center.Y, startPaper.X - center.X);
                    }
                    else
                    {
                        center = modelCenter;
                        radius = modelRadius;
                        start = modelStart;
                    }

                    break;
                }

                c.Write(CadTexts.Get("cmd.dimension-arc.object-selected-is-not-an-arc"));
            }

            ApplyViewportScale(style, throughVp);

            double arcStart = start;
            double arcSweep = sweep;
            string text = null;
            bool textGiven = false;
            double? textAngle = null;
            bool leader = false;
            bool partial = false;

            // The angles of the dimension's first and second points: the arc's start and end, or the points of a part, the one
            // further along the arc first; and the parameters of the part's points in the order they were given.
            double[] ends = { start, start + sweep };
            double[] parameters = null;

            while (true)
            {
                var keywords = new List<string> { "Mtext", "Text", "Angle", "Partial" };

                if (sweep > Math.PI / 2.0 + 1E-9)
                {
                    keywords.Add(leader ? "No leader" : "Leader"); // not translated: a keyword
                }

                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.dimension-arc.specify-arc-length-dimension-location"),
                    center,
                    keywords
                );

                if (c.Input.Is("Mtext") || c.Input.Is("Text"))
                {
                    double shownStart = start;
                    double shownSweep = sweep;
                    ArcLengthSpanAt(
                        center,
                        c.Session.Cursor,
                        c.Session.Tolerance.EqualPoint,
                        ref shownStart,
                        ref shownSweep
                    );
                    yield return DimTextPrompt(c, style, radius * shownSweep);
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
                            CadTexts.Get("cmd.dimension-arc.specify-angle-of-dimension-text"),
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

                if (c.Input.Is("Leader") || c.Input.Is("No leader"))
                {
                    leader = c.Input.Is("Leader");
                    continue;
                }

                if (c.Input.Is("Partial"))
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.dimension-arc.specify-first-point-for-arc-length")
                    );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 first = c.Input.Point;
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.dimension-arc.specify-second-point-for-arc-length"),
                        first
                    );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    // The part between the two points, each taken to the arc square to it, the way the arc runs.
                    double a = Turned(Math.Atan2(first.Y - center.Y, first.X - center.X) - arcStart);
                    double b = Turned(Math.Atan2(c.Input.Point.Y - center.Y, c.Input.Point.X - center.X) - arcStart);

                    if (Math.Abs(a - b) <= 1E-12)
                    {
                        c.Write(CadTexts.Get("cmd.dimension-arc.invalid-the-two-points-are-one"));
                        yield break;
                    }

                    // AutoCAD 2021 writes the point further along the arc as the first (group 13) and the other as the second,
                    // and the parameters (groups 40 and 41) of the points in the order given, counted on from the arc's start.
                    ends = new[] { arcStart + Math.Max(a, b), arcStart + Math.Min(a, b) };
                    parameters = new[] { arcStart + a, arcStart + b };
                    start = arcStart + Math.Min(a, b);
                    sweep = Math.Abs(a - b);
                    partial = true;
                    continue;
                }

                break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 placedAt = c.Input.Point;
            GeoPoint2? textAt = null;

            if (IsExplodedDim(c))
            {
                if (!textGiven)
                {
                    double shownStart = start;
                    double shownSweep = sweep;
                    ArcLengthSpanAt(center, placedAt, c.Session.Tolerance.EqualPoint, ref shownStart, ref shownSweep);
                    yield return DimTextPrompt(c, style, radius * shownSweep);
                    ReadDimText(c, ref text);
                }

                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.dimension-arc.enter-text-location-or-press-enter"));

                if (c.Input.IsPoint)
                {
                    textAt = c.Input.Point;
                }
            }

            string handle = MakeArcLength(
                c,
                style,
                center,
                radius,
                start,
                sweep,
                ends,
                parameters,
                placedAt,
                text,
                textAngle,
                partial,
                leader,
                textAt
            );

            // Tied to the arc, the ends of its length and its centre, as AutoCAD 2021 ties an arc length dimension.
            if (handle != null && c.Document.FindEntity(handle) is DxfArcDimension made)
            {
                DxfOsnapPointRef[] ties;

                if (throughVp != null)
                {
                    DxfArcDimension arcDim = partial
                        ? new DxfArcDimension(
                            P3(CadViewports.ToModel(throughVp, P2(made.CenterPoint))),
                            P3(CadViewports.ToModel(throughVp, P2(made.XLine1Point))),
                            P3(CadViewports.ToModel(throughVp, P2(made.XLine2Point))),
                            P3(CadViewports.ToModel(throughVp, P2(made.ArcPoint))),
                            string.Empty,
                            null
                        )
                        {
                            IsPartial = true,
                        }
                        : null;
                    ties = CadDimAssociation.WithViewport(
                        CadDimAssociation.ArcLengthEnds(picked, marker, modelCenter, modelStart, arcSweep, arcDim),
                        throughVp
                    );
                }
                else
                {
                    ties = CadDimAssociation.ArcLengthEnds(picked, marker, center, arcStart, arcSweep, made);
                }

                CadDimAssociation.Tie(c, handle, ties);
            }
        }

        /// <summary>
        /// The arc sector measured when the location lies at <paramref name="location"/>: a point outside the arc's
        /// sweep switches to the rest of the circle, and a point on <paramref name="center"/> switches to the rest of
        /// the circle when the sweep is below 180 degrees (keeping sweeps of 180 degrees or more), matching AutoCAD 2021.
        /// Shared by <see cref="DimArc"/>'s text prompt and <see cref="MakeArcLength"/>.
        /// </summary>
        private static void ArcLengthSpanAt(
            GeoPoint2 center,
            GeoPoint2? location,
            double equalPoint,
            ref double start,
            ref double sweep
        )
        {
            if (!location.HasValue || !(sweep < 2.0 * Math.PI))
            {
                return;
            }

            if ((location.Value - center).Length <= equalPoint)
            {
                if (sweep < Math.PI - 1E-9)
                {
                    start += sweep;
                    sweep = 2.0 * Math.PI - sweep;
                }

                return;
            }

            double toward = Turned(Math.Atan2(location.Value.Y - center.Y, location.Value.X - center.X) - start);

            if (toward > sweep)
            {
                start += sweep;
                sweep = 2.0 * Math.PI - sweep;
            }
        }

        /// <summary>
        /// Makes an arc length dimension of an arc about a centre from an angle through a sweep, its own arc through a point; its
        /// words given or the measurement, turned where <paramref name="textAngle"/> says. A point outside the sector of the
        /// sweep dimensions the rest of the circle, as AutoCAD 2021 does. Its first and second points stand at the angles of
        /// <paramref name="ends"/> whichever part is measured, as AutoCAD 2021 writes them: the arc's start and end for the rest
        /// of its circle too, and a part's points in the order they were given. Returns the dimension's handle, null where none
        /// was made.
        /// </summary>
        private static string MakeArcLength(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            GeoPoint2 center,
            double radius,
            double start,
            double sweep,
            double[] ends,
            double[] parameters,
            GeoPoint2 location,
            string text,
            double? textAngle,
            bool partial,
            bool leader,
            GeoPoint2? textAt = null
        )
        {
            ArcLengthSpanAt(center, location, c.Session.Tolerance.EqualPoint, ref start, ref sweep);

            double distance = Math.Max(((textAt ?? location) - center).Length, 1E-9);
            ArcLengthPlace(center, radius, start, sweep, distance, false, out GeoPoint2 arcPoint);
            GeoPoint2 first = center + Heading(ends[0]) * radius;
            GeoPoint2 second = center + Heading(ends[1]) * radius;

            // As AutoCAD 2021 writes one: the angles of the ends as its parameters (40, 41) and its ends as the leader's points
            // (16, 17), whether partial or with a leader or not.
            var made = new DxfArcDimension(P3(center), P3(first), P3(second), P3(arcPoint), text ?? string.Empty, null)
            {
                IsPartial = partial,
                ArcStartParam = parameters?[0] ?? Turned(ends[0]),
                ArcEndParam = parameters?[1] ?? Turned(ends[1]),
                Leader1Point = P3(first),
                Leader2Point = P3(second),
            };

            string words = Words(c, style, made, radius * sweep, text, string.Empty);

            if (!IsExplodedDim(c))
            {
                c.Write(CadTexts.Format("cmd.common.dimension-text", DimTextDefault(c, style, radius * sweep, false)));
            }
            double textHeight = TextHeight(c, style);
            List<DxfEntity> picture = ArcLength(
                style,
                DrawnScale(c, style),
                textHeight,
                center,
                radius,
                start,
                sweep,
                distance,
                words,
                style.Dimarcsym,
                textAngle,
                leader,
                out bool led,
                out bool wordsFirst,
                textAt
            );

            if (picture == null)
            {
                c.Write(CadTexts.Get("cmd.dimension-arc.invalid-the-arc-has-no-length"));
                return null;
            }

            made.HasLeader = led;

            // Where the words do not fit between the extension lines the arc point goes two thirds of the way along, not a third.
            if (wordsFirst)
            {
                ArcLengthPlace(center, radius, start, sweep, distance, true, out arcPoint);
                made.ArcPoint = P3(arcPoint);
            }

            // The text's point where the words stand, as AutoCAD writes it, the words not taken as moved by hand.
            DxfMText placedWords = picture.OfType<DxfMText>().FirstOrDefault();

            if (placedWords != null)
            {
                made.TextPosition = placedWords.Location;
                made.UsingDefaultTextPosition = true;
            }

            if (textAngle.HasValue)
            {
                made.TextRotation = StoredTextRotation(made, textAngle);
            }

            picture = PlacedByHand(c, style, made, picture, textAt ?? location, textHeight);
            return AddedHandle(Place(c, style, textHeight, made, picture));
        }

        /// <summary>
        /// Where the arc of an arc length dimension runs, its centre and radius, for a dimension whose point is a distance from
        /// the centre, and its arc point, as AutoCAD 2021 stores it: the point of the dimension's arc the third of the way along
        /// the arc measured comes to along its extension line, two thirds where its words stand nearer the first end than the
        /// middle (<paramref name="wordsFirst"/>): outside past the first end, or by the first ray. Below 90 degrees of sweep, the extension lines run along the middle of the arc (the
        /// bisector), and a dimension nearer the centre than the arc has an arc as big as the arc measured, moved in along the
        /// bisector; one further out has its arc about the centre. The share is counted between where the extension lines meet it,
        /// each from where its origin stands (<paramref name="ends"/>, on the arc where null): the arc of 50 from 10 to 40
        /// degrees put 70 out has them at 14.35 and 35.65 degrees, its arc point at 21.45; with its second origin dragged 2 out,
        /// that extension line meets the arc further round, and the arc point goes with it. From 90 degrees up the extension
        /// lines run from the centre, the dimension's arc about the same centre.
        /// </summary>
        private static bool ArcLengthPlace(
            GeoPoint2 center,
            double radius,
            double start,
            double sweep,
            double distance,
            bool wordsFirst,
            out GeoPoint2 arcPoint,
            GeoPoint2[] ends = null
        )
        {
            bool radial = sweep >= RadialFrom;
            double share = wordsFirst ? 2.0 / 3.0 : 1.0 / 3.0;
            GeoVector2 bisector = Heading(start + sweep / 2.0);

            if (radial)
            {
                arcPoint = center + Heading(start + sweep * share) * distance;
            }
            else
            {
                GeoPoint2 middle = distance >= radius ? center : center + bisector * (distance - radius);
                double size = Math.Max(distance, radius);
                GeoPoint2 first = AlongTo(ends?[0] ?? center + Heading(start) * radius, bisector, middle, size);
                GeoPoint2 second = AlongTo(
                    ends?[1] ?? center + Heading(start + sweep) * radius,
                    bisector,
                    middle,
                    size
                );
                double from = Math.Atan2(first.Y - middle.Y, first.X - middle.X);
                double turn = Turned(Math.Atan2(second.Y - middle.Y, second.X - middle.X) - from);
                turn = turn <= 1E-12 ? sweep : turn;
                arcPoint = middle + Heading(from + turn * share) * size;
            }

            return radial;
        }

        /// <summary>
        /// The arc point of an arc length dimension whose words are put by hand, as AutoCAD 2021 writes it when the dimension
        /// is made under DIMUPT and after DIMTEDIT: two thirds of the way along where the point stands nearer the first end of
        /// the arc measured than its second, else a third, as far out as the point. Of an arc of 90 degrees from 0, words put at
        /// (40, 8) give the arc point at 60 degrees. Under DIMTMOVE 1 and 2 (<paramref name="through"/> false) the arc keeps its
        /// radius and only the point goes round it. Its own where the dimension measures no arc.
        /// </summary>
        private static GeoPoint3 ArcLengthPointByWords(DxfArcDimension dimension, GeoPoint2 at, bool through = true)
        {
            if (!ArcLengthSector(dimension, out double radius, out double start, out double sweep, out _, out _))
            {
                return dimension.ArcPoint;
            }

            GeoPoint2 center = P2(dimension.CenterPoint);
            double around = Math.Atan2(at.Y - center.Y, at.X - center.X);
            GeoPoint2[] ends = ArcLengthEnds(
                center,
                radius,
                start,
                sweep,
                new[] { P2(dimension.XLine1Point), P2(dimension.XLine2Point) }
            );
            double size = through ? (at - center).Length : (P2(dimension.ArcPoint) - center).Length;
            bool first = NearerFirstEnd(center, radius, start, sweep, size, ends, around);
            GeoVector2 old = P2(dimension.ArcPoint) - center;

            // Moved in along the middle of the arc, the dimension's arc runs not through the point but as far from the centre as
            // the point is, on the way of the old arc point: an arc of 40 through 40 degrees, its arc point 5.09 degrees off the
            // middle, and words put 24 out has its arc centre moved 16.04, not 16.
            if (through && sweep < RadialFrom && size < radius && old.Length > 1E-12)
            {
                GeoVector2 bisector = Heading(start + sweep / 2.0);
                double along = Dot(old, bisector) * (size / old.Length);
                double disc = along * along - size * size + radius * radius;

                if (along > 0.0 && disc >= 0.0)
                {
                    size = radius + along - Math.Sqrt(disc);
                }
            }

            ArcLengthPlace(center, radius, start, sweep, size, first, out GeoPoint2 arcPoint, ends);
            return P3(arcPoint);
        }

        /// <summary>
        /// Whether words standing at an angle from the centre of the arc measured are nearer the first end of the drawn arc than
        /// its second, as AutoCAD 2021 chooses two thirds or a third for the arc point of words put by hand. The ends are those
        /// of the dimension's own arc, where the extension lines meet it: below 90 degrees, with the two origins 27 and 29 from
        /// the centre at 1.5 and 88.6 degrees and the arc 38 out, they stand at 15.8 and 76.3 degrees, and words at 45.9 degrees
        /// are nearer the first (the middle of the arc measured, 45.1, would have them nearer the second). Words on the very
        /// middle are not nearer the first.
        /// </summary>
        private static bool NearerFirstEnd(
            GeoPoint2 center,
            double radius,
            double start,
            double sweep,
            double distance,
            GeoPoint2[] ends,
            double around
        )
        {
            double from = start;
            double turn = sweep;

            if (sweep < RadialFrom)
            {
                GeoVector2 bisector = Heading(start + sweep / 2.0);
                GeoPoint2 middle = distance >= radius ? center : center + bisector * (distance - radius);
                double size = Math.Max(distance, radius);
                GeoPoint2 first = AlongTo(ends[0], bisector, middle, size);
                GeoPoint2 second = AlongTo(ends[1], bisector, middle, size);
                from = Math.Atan2(first.Y - middle.Y, first.X - middle.X);
                turn = Turned(Math.Atan2(second.Y - middle.Y, second.X - middle.X) - from);
                turn = turn <= 1E-12 ? sweep : turn;
            }

            return ApartRoundTheCircle(around, from) < ApartRoundTheCircle(around, from + turn) - 1E-9;
        }

        /// <summary>Where a line from a point along a way meets a circle, the nearer of the two; the point itself where it misses.</summary>
        private static GeoPoint2 AlongTo(GeoPoint2 point, GeoVector2 way, GeoPoint2 center, double radius)
        {
            GeoVector2 d = point - center;
            double b = Dot(d, way);
            double disc = b * b - (Dot(d, d) - radius * radius);

            if (disc < 0.0)
            {
                return point;
            }

            double root = Math.Sqrt(disc);
            double t1 = -b + root;
            double t2 = -b - root;
            return point + way * (Math.Abs(t1) <= Math.Abs(t2) ? t1 : t2);
        }

        /// <summary>
        /// The picture of an arc length dimension, as AutoCAD 2021 draws it: the extension lines from the ends of the length,
        /// along the middle of the arc below 90 degrees of sweep and from the centre from 90 up; its own arc, arrowheads and words
        /// laid out as an angle's (<see cref="Angular"/>), between where the extension lines meet it; and the arc symbol of
        /// DIMARCSYM, 0 before the words as they read, 1 over them, 2 none. A leader, where asked for and the dimension's arc is
        /// outside the arc measured, runs from that arc at the words down to the arc measured, an arrowhead at its end.
        /// </summary>
        /// <remarks>
        /// The arc symbol scales with the words' height <c>t</c> as the font measures it: before them, half a circle of 0.8 t
        /// about a point t before their start and 0.4 t below their middle; over them, an arc through 0.75 t either side of
        /// their middle at 0.8 t up and 1.1 t up over it. An arc of 30 from 20 to 60 degrees dimensioned 40 out has its words
        /// "21" 41.88 out at 40 degrees, the symbol before them, its extension lines from 0.625 off the arc along 40 degrees.
        /// </remarks>
        internal static List<DxfEntity> ArcLength(
            DxfDimStyleTableRecord style,
            double dimscale,
            double textHeight,
            GeoPoint2 center,
            double radius,
            double start,
            double sweep,
            double distance,
            string words,
            int symbol,
            double? textAngle,
            bool leader,
            out bool led,
            out bool wordsFirst,
            GeoPoint2? textAt = null,
            GeoPoint2[] origins = null
        )
        {
            led = false;
            wordsFirst = false;
            Sizes(
                style,
                dimscale,
                textHeight,
                out double scale,
                out double arrow,
                out double height,
                out _,
                out double offset,
                out double beyond
            );
            bool radial = ArcLengthPlace(center, radius, start, sweep, distance, false, out _);
            GeoVector2 bisector = Heading(start + sweep / 2.0);
            GeoPoint2 middle = radial || distance >= radius ? center : center + bisector * (distance - radius);
            double size = radial || distance >= radius ? distance : radius;
            GeoPoint2[] ends = ArcLengthEnds(center, radius, start, sweep, origins);
            var tips = new GeoPoint2[2];

            for (int i = 0; i < 2; i++)
            {
                tips[i] = radial
                    ? center + Heading(i == 0 ? start : start + sweep) * size
                    : AlongTo(ends[i], bisector, middle, size);
            }

            double from = Math.Atan2(tips[0].Y - middle.Y, tips[0].X - middle.X);
            double turn = Turned(Math.Atan2(tips[1].Y - middle.Y, tips[1].X - middle.X) - from);
            turn = turn <= 1E-12 ? sweep : turn;
            WordsWidth(style, words, height, out double tall);
            double before = symbol == 0 ? 1.8 * tall : 0.0;
            double[] near = { radial ? radius : size, radial ? (ends[1] - center).Length : size };
            // Below 90 degrees the extension lines run along the bisector, drawn below; the angle's own are left out.
            double[] far = radial ? (double[])near.Clone() : new[] { double.PositiveInfinity, double.PositiveInfinity };
            List<DxfEntity> picture = AngularLaidOut(
                style,
                dimscale,
                textHeight,
                middle,
                size,
                from,
                turn,
                near,
                far,
                words,
                textAt,
                before,
                textAngle,
                out _,
                out wordsFirst,
                true,
                symbol == 1 ? 0.3 * tall : 0.0,
                nearerThanMeasured: distance < (radial ? Math.Min(radius, (ends[1] - center).Length) : radius),
                turnsAbout: center,
                // Words that follow the arc turn with the bisector, whatever the middle of the drawn arc.
                wordsLean: radial ? 0.0 : Math.IEEERemainder(start + sweep / 2.0 - (from + turn / 2.0), 2.0 * Math.PI),
                reach: radial ? null : (double?)Math.Max((ends[0] - middle).Length, (ends[1] - middle).Length)
            );

            if (picture == null)
            {
                return null;
            }

            picture.RemoveAll(e => e is DxfDBPoint);
            bool[] suppressed = { style.Dimse1, style.Dimse2 };

            for (int i = 0; i < 2 && !radial; i++)
            {
                // Along the bisector, from DIMEXO off the arc measured (DIMFXL short of the dimension's arc under DIMFXLON) to DIMEXE
                // past the dimension's arc.
                GeoVector2 run = tips[i] - ends[i];
                double length = run.Length;
                // A dimension put on its arc has no run: AutoCAD 2021 draws the extension lines in from the ends where the arrowheads
                // fit between them, out where they do not.
                GeoVector2 way =
                    length > 1E-9 ? run / length
                    : 2.0 * size * Math.Sin(Math.Min(turn, Math.PI) / 2.0) >= 2.0 * arrow ? -bisector
                    : bisector;
                double first = ExtensionStart(style, dimscale > 0.0 ? dimscale : 1.0, offset, length);

                if (!suppressed[i] && length + beyond > first)
                {
                    picture.Add(
                        Tag(
                            Lined(
                                new DxfLine(P3(ends[i] + way * first), P3(tips[i] + way * beyond)),
                                style.Dimclre,
                                style.Dimlwe,
                                i == 0 ? style.Dimltex1 : style.Dimltex2
                            ),
                            i == 0 ? CadStylePart.ExtensionLine1 : CadStylePart.ExtensionLine2
                        )
                    );
                }
            }

            DxfMText text = picture.OfType<DxfMText>().FirstOrDefault();

            // Words of no height draw no arc symbol: a zero-radius arc is no shape, and AutoCAD 2021 draws none with no words.
            if (text != null && symbol != 2 && tall > 0.0)
            {
                // Under DIMTXTDIRECTION the words run the other way, and AutoCAD 2021 turns the symbol half round about their middle
                // with them: it stands at their other end, or under them for DIMARCSYM 1.
                double turned = style.Dimtxtdirection ? text.Rotation - Math.PI : text.Rotation;
                var x = new GeoVector2(Math.Cos(turned), Math.Sin(turned));
                var y = new GeoVector2(-x.Y, x.X);
                double width = WordsWidth(style, words, height, out _);
                GeoPoint2 at = P2(text.Location);
                DxfArc mark =
                    symbol == 0
                        ? new DxfArc(
                            P3(at - x * (width / 2.0 + tall) - y * (0.4 * tall)),
                            0.8 * tall,
                            Turned(turned),
                            Turned(turned + Math.PI)
                        )
                        : new DxfArc(
                            P3(at + y * (0.0125 * tall)),
                            1.0875 * tall,
                            Turned(turned + Math.Atan2(0.7875, 0.75)),
                            Turned(turned + Math.PI - Math.Atan2(0.7875, 0.75))
                        );
                Picture(mark);
                Tag(mark, CadStylePart.ArcSymbol);
                mark.LineWeight = style.Dimlwd;
                mark.Linetype = "Continuous";

                if (style.Dimclrt != null && !style.Dimclrt.IsByBlock)
                {
                    mark.Color = style.Dimclrt;
                }

                picture.Insert(picture.IndexOf(text) + 1, mark);
            }

            // The leader from the dimension's arc at the middle of its sweep to the arc measured, where it is outside that arc.
            if (leader && sweep > Math.PI / 2.0 + 1E-9 && size > radius)
            {
                GeoVector2 at = Heading(from + turn / 2.0);
                GeoPoint2 leaderFrom = middle + at * size;
                GeoPoint2 leaderTo = center + at * radius;
                led = true;
                picture.Add(
                    Tag(
                        Lined(new DxfLine(P3(leaderFrom), P3(leaderTo)), style.Dimclrd, style.Dimlwd, style.Dimltype),
                        CadStylePart.TextLeader
                    )
                );
                AddArrow(picture, style, DxfDimArrowFlag.FirstArrow, leaderTo, -at, arrow, allowTicks: false);
            }

            ArcLengthPlace(center, radius, start, sweep, distance, wordsFirst, out GeoPoint2 arcPoint, ends);
            picture.Add(Definition(center));
            picture.Add(Definition(ends[0]));
            picture.Add(Definition(ends[1]));
            picture.Add(Definition(arcPoint));
            return picture;
        }

        /// <summary>
        /// Where the extension lines of an arc length start: the ends of the arc measured, or the origin that lies that way from
        /// the centre, whichever of the two it is after a MIRROR. The second origin may stand nearer the centre or further out
        /// than the first, after STRETCH or a grip of one end: AutoCAD 2021 draws its extension line from where it is, while the
        /// length stays the first end's radius times the sweep. Ends at 27.67 and 23.21 from the centre, 0.774 apart, read 21.43.
        /// </summary>
        private static GeoPoint2[] ArcLengthEnds(
            GeoPoint2 center,
            double radius,
            double start,
            double sweep,
            GeoPoint2[] origins
        )
        {
            var ends = new[] { center + Heading(start) * radius, center + Heading(start + sweep) * radius };

            for (int i = 0; i < 2 && origins != null; i++)
            {
                GeoVector2 way = Heading(i == 0 ? start : start + sweep);

                foreach (GeoPoint2 origin in origins)
                {
                    GeoVector2 to = origin - center;

                    if (Dot(to, way) > 0.0 && Math.Abs(to.X * way.Y - to.Y * way.X) <= 1E-6 * to.Length)
                    {
                        ends[i] = origin;
                    }
                }
            }

            return ends;
        }

        /// <summary>
        /// The arc an arc length dimension of the drawing measures and how far out it was put, from its points: the radius, the
        /// sweep from the first point to the second on the side of the arc point (else from the second to the first, as
        /// <paramref name="rest"/> says), and the distance its arc point was put at; false where the points give no arc.
        /// <paramref name="radiusNow"/> is the radius the arc has come to where the dimension follows it: a dimension moved in
        /// along the bisector has its distance worked out from the arc point it holds and that radius.
        /// </summary>
        private static bool ArcLengthSector(
            DxfArcDimension dimension,
            out double radius,
            out double start,
            out double sweep,
            out double distance,
            out bool rest,
            double? radiusNow = null
        )
        {
            radius = 0.0;
            start = 0.0;
            sweep = 0.0;
            distance = 0.0;
            rest = false;

            if (
                !IsFinitePoint(dimension.CenterPoint)
                || !IsFinitePoint(dimension.XLine1Point)
                || !IsFinitePoint(dimension.XLine2Point)
                || !IsFinitePoint(dimension.ArcPoint)
            )
            {
                return false;
            }

            GeoPoint2 center = P2(dimension.CenterPoint);
            GeoPoint2 first = P2(dimension.XLine1Point);
            GeoPoint2 second = P2(dimension.XLine2Point);
            GeoPoint2 arcPoint = P2(dimension.ArcPoint);

            if (!IsFiniteSpan(center, first) || !IsFiniteSpan(center, second) || !IsFiniteSpan(center, arcPoint))
            {
                return false;
            }

            radius = (first - center).Length;

            if (!(radius > 1E-12) || !((arcPoint - center).Length > 1E-12))
            {
                return false;
            }

            // The sweep from the first point to the second on the side of the arc point, else from the second to the first.
            start = Math.Atan2(first.Y - center.Y, first.X - center.X);
            sweep = Turned(Math.Atan2(second.Y - center.Y, second.X - center.X) - start);
            sweep = sweep <= 1E-12 ? 2.0 * Math.PI : sweep;

            // The arc point of a dimension moved in along the middle of the arc stands on that arc, whose centre is not the arc's
            // (the arc of 1 through 20 degrees from 10, put 1.2 out and scaled by 5, has it at 6 degrees from its centre, the
            // sector 10 to 30), so it is placed about that arc's centre.
            GeoPoint2 about = center;

            if (sweep < RadialFrom && (arcPoint - center).Length < radius)
            {
                GeoVector2 bisector = Heading(start + sweep / 2.0);
                GeoVector2 d = arcPoint - center;
                double along = Dot(d, bisector);
                double disc = along * along - Dot(d, d) + radius * radius;

                if (along > 0.0 && disc >= 0.0)
                {
                    about = center + bisector * (along - Math.Sqrt(disc));
                }
            }

            if (Turned(Math.Atan2(arcPoint.Y - about.Y, arcPoint.X - about.X) - start) > sweep)
            {
                start += sweep;
                sweep = 2.0 * Math.PI - sweep;
                rest = true;
            }
            else if (2.0 * Math.PI - sweep < RadialFrom && (arcPoint - center).Length < radius)
            {
                // A partial arc (whose endpoints are written reversed) or the minor complement of a >270 deg arc moved
                // inside along its bisector has its arc point shifted about that minor arc's displaced centre.
                double compStart = start + sweep;
                double compSweep = 2.0 * Math.PI - sweep;
                GeoVector2 bisector = Heading(compStart + compSweep / 2.0);
                GeoVector2 d = arcPoint - center;
                double along = Dot(d, bisector);
                double disc = along * along - Dot(d, d) + radius * radius;

                if (along > 0.0 && disc >= 0.0)
                {
                    GeoPoint2 compAbout = center + bisector * (along - Math.Sqrt(disc));

                    if (Turned(Math.Atan2(arcPoint.Y - compAbout.Y, arcPoint.X - compAbout.X) - compStart) <= compSweep)
                    {
                        start = compStart;
                        sweep = compSweep;
                        rest = true;
                    }
                }
            }

            // The length is read on the end the sweep starts at: an end of 4.76 and one of 36.13 from the centre, the arc point
            // on the side that runs from the second to the first, give AutoCAD 2021 185.16, the second's radius times 293.67 degrees.
            if (rest && !((radius = (second - center).Length) > 1E-12))
            {
                return false;
            }

            // The distance the dimension was put at: its arc's radius, or, for one moved in along the bisector, the arc's radius
            // and how far it was moved in.
            distance = (arcPoint - center).Length;
            double arcNow = radiusNow ?? radius;

            if (sweep < RadialFrom && distance < arcNow)
            {
                // As AutoCAD 2021 reads it after a scale: the arc of 1 through 80 degrees from 10, put 0.8 out, scaled by 1.5 about
                // its centre has its arc point 0.8264 from the centre (0.8346 worked out on the first radius), and scaled by 0.1
                // 0.8067, the radius of the arc point it held, not 0.8.
                GeoVector2 bisector = Heading(start + sweep / 2.0);
                GeoVector2 d = arcPoint - center;
                double along = Dot(d, bisector);
                double disc = along * along - Dot(d, d) + arcNow * arcNow;
                distance = arcNow + along - Math.Sqrt(Math.Max(0.0, disc));
            }

            return true;
        }

        /// <summary>
        /// Where the arc point of an arc length dimension goes when the ends of its length and its centre move to the points
        /// given, as AutoCAD 2021 moves it with the arc it is tied to: put as far out as it was, a third of the way along the
        /// arc measured as the command puts it, two thirds where the words stand nearer the first end than the middle now
        /// (<paramref name="wordsFirst"/>),
        /// the same side of the ends (<see cref="ArcLengthPlace"/>). The arc of 50 about (1500, -2000) from 0 to 120 degrees
        /// dimensioned 80 out keeps its arc point (1561.284, -1948.577) when the arc is scaled by 1.5 about its centre; the arc
        /// point as it is where the points give no arc.
        /// </summary>
        internal static GeoPoint3 ArcLengthPointAt(
            DxfArcDimension dimension,
            GeoPoint3 center,
            GeoPoint3 first,
            GeoPoint3 second,
            bool wordsFirst
        )
        {
            GeoPoint2 c = P2(center);
            double radius = (P2(first) - c).Length;

            if (
                !ArcLengthSector(dimension, out _, out _, out _, out double distance, out bool rest, radius)
                || radius <= 1E-12
            )
            {
                return dimension.ArcPoint;
            }

            double start = Math.Atan2(first.Y - center.Y, first.X - center.X);
            double sweep = Turned(Math.Atan2(second.Y - center.Y, second.X - center.X) - start);
            sweep = sweep <= 1E-12 ? 2.0 * Math.PI : sweep;

            if (rest)
            {
                start += sweep;
                sweep = 2.0 * Math.PI - sweep;
            }

            ArcLengthPlace(c, radius, start, sweep, distance, wordsFirst, out GeoPoint2 arcPoint);
            return new GeoPoint3(arcPoint.X, arcPoint.Y, dimension.ArcPoint.Z);
        }

        /// <summary>
        /// Whether the words of an arc length dimension of the drawing stand nearer the first end than the middle of the arc as
        /// its picture lays them out from its points now (outside past the first end, or inside by the first ray); false where
        /// the points give no arc.
        /// </summary>
        internal static bool ArcLengthWordsFirst(DxfArcDimension dimension)
        {
            DxfDimStyleTableRecord data = dimension.GetDimstyleData();
            return ArcLengthPicture(dimension, data, data.Dimtxt, out bool first) != null && first;
        }

        /// <summary>The picture of an arc length dimension of the drawing from its points; null where they give no arc.</summary>
        private static List<DxfEntity> ArcLengthPicture(
            DxfArcDimension dimension,
            DxfDimStyleTableRecord style,
            double textHeight,
            out bool wordsFirst
        )
        {
            GeoPoint2 center = P2(dimension.CenterPoint);
            wordsFirst = false;

            if (
                !ArcLengthSector(
                    dimension,
                    out double radius,
                    out double start,
                    out double sweep,
                    out double distance,
                    out _
                )
            )
            {
                return null;
            }

            int symbol;

            try
            {
                symbol = dimension.Dimarcsym;
            }
            catch (InvalidOperationException)
            {
                symbol = style.Dimarcsym;
            }

            double? turned = ExplicitTextRotation(dimension);
            GeoPoint2? placed = dimension.UsingDefaultTextPosition ? (GeoPoint2?)null : P2(dimension.TextPosition);
            var origins = new[] { P2(dimension.XLine1Point), P2(dimension.XLine2Point) };
            List<DxfEntity> picture = ArcLength(
                style,
                style.Dimscale,
                textHeight,
                center,
                radius,
                start,
                sweep,
                distance,
                Formatted(dimension, radius * sweep, string.Empty),
                symbol,
                turned,
                dimension.HasLeader,
                out _,
                out wordsFirst,
                placed,
                origins
            );

            DxfMText words = picture?.OfType<DxfMText>().FirstOrDefault();

            if (words != null)
            {
                GeoPoint2[] ends = ArcLengthEnds(center, radius, start, sweep, origins);
                ArcLengthPlace(center, radius, start, sweep, distance, false, out GeoPoint2 oneThird, ends);
                ArcLengthPlace(center, radius, start, sweep, distance, true, out GeoPoint2 twoThirds, ends);
                ArcFits.Remove(words);
                // The third points are found on the dimension arc by ArcLengthPlace; 1E-5 of its distance (looser than the angular
                // 1E-6 of the arc length) absorbs the round-off of that placement.
                bool? placedFirst = null;

                // Words placed by hand: two thirds where they stand nearer the first end than the second. So are the words of
                // an arc whose ends stand at different distances: turned with the bisector, they stand off its middle.
                if (placed.HasValue || Math.Abs((ends[0] - center).Length - (ends[1] - center).Length) > 1E-9)
                {
                    GeoPoint2 stand = placed ?? P2(words.Location);
                    double around = Math.Atan2(stand.Y - center.Y, stand.X - center.X);
                    placedFirst = NearerFirstEnd(center, radius, start, sweep, distance, ends, around);
                }

                ArcFits.Add(
                    words,
                    new ArcFit(oneThird, twoThirds, wordsFirst, Math.Max(1E-4, distance * 1E-5), placedFirst)
                );
            }

            return picture;
        }
    }
}
