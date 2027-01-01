using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The dimension commands: DIMLINEAR, DIMALIGNED, DIMRADIUS, DIMDIAMETER, DIMANGULAR.</summary>
    /// <remarks>
    /// The library does not draw a dimension: what draws one is its block (<c>*D1</c>), which AutoCAD draws and names itself.
    /// So a dimension is made with its picture (its extension lines, dimension line, arrowheads as SOLIDs, its words as an
    /// MTEXT and its points of definition on Defpoints, from the drawing's current dimension variables) in an anonymous
    /// block added as <c>*D</c>, which the block table names as AutoCAD names its own, the first <c>*D</c> number the drawing
    /// has not. The height of the words is the style's DIMTXT, or the host's default where it sets one ("dim.text.height" of
    /// <see cref="CadCommandSession.Remembered"/>), written then as an override of the dimension.
    /// </remarks>
    internal static partial class CadCommands
    {
        /// <summary>The start of words a linear picture stands past a leader, kept with their MTEXT for <see cref="Recorded"/>.</summary>
        private static readonly ConditionalWeakTable<DxfMText, StrongBox<GeoPoint3>> WordsStarts =
            new ConditionalWeakTable<DxfMText, StrongBox<GeoPoint3>>();

        /// <summary>
        /// The parts of a sample dimension's picture each of its entities is (<see cref="CadStyleSample"/>), kept with the entity
        /// while <see cref="Tagging"/> is on, which only the builder of the style previews' samples turns on: the DIM commands
        /// tag nothing and pay for no table.
        /// </summary>
        private static readonly ConditionalWeakTable<DxfEntity, StrongBox<CadStylePart[]>> PartTags =
            new ConditionalWeakTable<DxfEntity, StrongBox<CadStylePart[]>>();

        [ThreadStatic]
        private static bool _tagging;

        /// <summary>Gets or sets whether the builders of a picture tag the entities they make with their parts on this thread (see <see cref="PartsOfEntity"/>).</summary>
        internal static bool Tagging
        {
            get => _tagging;
            set => _tagging = value;
        }

        /// <summary>Gives an entity of a picture a part, besides those it has, while <see cref="Tagging"/> is on; the entity itself.</summary>
        private static T Tag<T>(T entity, CadStylePart part)
            where T : DxfEntity
        {
            if (!_tagging)
            {
                return entity;
            }

            if (!PartTags.TryGetValue(entity, out StrongBox<CadStylePart[]> box))
            {
                PartTags.Add(entity, new StrongBox<CadStylePart[]>(new[] { part }));
            }
            else if (Array.IndexOf(box.Value, part) < 0)
            {
                var more = new CadStylePart[box.Value.Length + 1];
                box.Value.CopyTo(more, 0);
                more[more.Length - 1] = part;
                box.Value = more;
            }

            return entity;
        }

        /// <summary>Gives an entity of a picture each of the parts, as <see cref="Tag{T}(T, CadStylePart)"/> gives one; null for none.</summary>
        private static T Tag<T>(T entity, CadStylePart[] parts)
            where T : DxfEntity
        {
            if (_tagging && parts != null)
            {
                foreach (CadStylePart part in parts)
                {
                    Tag(entity, part);
                }
            }

            return entity;
        }

        /// <summary>The parts of an entity of a picture, in the order they were given; none for an entity no builder tagged.</summary>
        internal static CadStylePart[] PartsOfEntity(DxfEntity entity) =>
            PartTags.TryGetValue(entity, out StrongBox<CadStylePart[]> box) ? box.Value : Array.Empty<CadStylePart>();

        /// <summary>
        /// Which halves of a dimension line a segment is part of, for the entities of a sample, the line running
        /// <paramref name="length"/> from <paramref name="start"/> along <paramref name="way"/>: the first half before its middle,
        /// the second after it, both for a segment that spans the middle; a segment off the line (the leader and the landing words
        /// are put out on) is <see cref="CadStylePart.TextLeader"/>. Null where nothing is tagged.
        /// </summary>
        private static CadStylePart[] LineParts(
            GeoPoint2 a,
            GeoPoint2 b,
            GeoPoint2 start,
            GeoVector2 way,
            double length
        )
        {
            if (!_tagging)
            {
                return null;
            }

            double eps = 1E-9 * Math.Max(1.0, length);
            double off = Math.Max(Math.Abs(Cross(way, a - start)), Math.Abs(Cross(way, b - start)));

            if (off > eps)
            {
                return new[] { CadStylePart.TextLeader };
            }

            double ta = Dot(a - start, way);
            double tb = Dot(b - start, way);
            double middle = length / 2.0;
            return Math.Max(ta, tb) <= middle + eps ? new[] { CadStylePart.DimensionLine1 }
                : Math.Min(ta, tb) >= middle - eps ? new[] { CadStylePart.DimensionLine2 }
                : new[] { CadStylePart.DimensionLine1, CadStylePart.DimensionLine2 };
        }

        /// <summary>Keeps the point a dimension records its words by (group 11), for <see cref="Recorded"/>, where it is not their middle.</summary>
        private static void RecordWordsBy(DxfMText words, GeoPoint2 point)
        {
            WordsStarts.Remove(words);
            WordsStarts.Add(words, new StrongBox<GeoPoint3>(P3(point)));
        }

        private static readonly string[] DimLineLocationKeywords = { "Mtext", "Text", "text aNgle", "Undo" };
        private static readonly string[] DimTextAngleKeywords = { "Mtext", "Text", "Angle" };
        private static readonly string[] DimAngularLocationKeywords = { "Mtext", "Text", "Angle", "Quadrant" };

        private static IEnumerable<CadPrompt> DimLinear(CadCommandContext c) => DimLine(c, false);

        private static IEnumerable<CadPrompt> DimAligned(CadCommandContext c) => DimLine(c, true);

        private static IEnumerable<CadPrompt> DimRotated(CadCommandContext c) => DimLine(c, false, askAngle: true);

        /// <summary>
        /// DIMLINEAR, DIMALIGNED and DIM's two-origin linear branch: two origins (or a line selected for DIMLINEAR and
        /// DIMALIGNED), then where the line goes, with AutoCAD 2021's prompts and options: Mtext and Text ask for the
        /// words, Angle (text aNgle in DIM) turns them, and DIMLINEAR's Horizontal, Vertical and Rotated set the angle of
        /// the line, Rotated 30 measuring 0,0 to 100,0 as 86.6025. DIM gives the first origin it was answered with as
        /// <paramref name="first"/>, and the last point before it as <paramref name="lastBefore"/>, asking the second
        /// origin with [Undo] and the location with [Mtext/Text/text aNgle/Undo] (no H/V/R). A perpendicular or a tangent
        /// snapped at the first origin is drawn from the last point given before it, as AutoCAD 2021 draws it, and tied
        /// with that point as its last point. DIMROTATED (<paramref name="askAngle"/>) asks the angle of the line before
        /// the first origin, 0 on Enter, and the location with [Mtext/Text/Angle], as AutoCAD 2021 does.
        /// </summary>
        private static IEnumerable<CadPrompt> DimLine(
            CadCommandContext c,
            bool aligned,
            GeoPoint2? first = null,
            GeoPoint2? lastBefore = null,
            bool askAngle = false
        )
        {
            DxfDimStyleTableRecord style = DimStyle(c, CadDimStyleKind.Linear);

            if (style == null)
            {
                c.Write(CadTexts.Get("cmd.common.no-dimension-style"));
                yield break;
            }

            GeoPoint2 last = lastBefore ?? c.Session.LastPoint;
            bool fromDim = first.HasValue;
            GeoPoint2 p1;
            GeoPoint2 p2 = default;
            var tied = new DxfOsnapPointRef[2];
            DxfCircle pickedCircle = null;
            DxfViewport selectedViewport = null;
            var inside = new List<CadDimAssociation.Leaf>();
            double? fixedAngle = null;
            bool rotated = false;

            if (askAngle)
            {
                var asked = new Ref<double?>();

                foreach (
                    CadPrompt prompt in AskDimAngle(
                        c,
                        CadTexts.Get("cmd.dimension.specify-angle-of-dimension-line"),
                        Number(0.0),
                        asked
                    )
                )
                {
                    yield return prompt;
                }

                fixedAngle = asked.Value ?? 0.0;
                rotated = true;
            }

            if (fromDim)
            {
                p1 = first.Value;
                // DIM gives its own answer as the first origin, whose snap is still the input here.
                tied[0] = CadDimAssociation.FromSnap(c.Document, 0, c.Input.Snap, last);
            }
            else
            {
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.dimension.specify-first-extension-line-origin-or"),
                        null,
                        null,
                        "select object"
                    )
                    .Refusing(CadTexts.Get("error.dimension.invalid-point-input"))
                    .SnappingFrom(last);

                if (c.Input.IsPoint)
                {
                    p1 = c.Input.Point;
                    tied[0] = CadDimAssociation.FromSnap(c.Document, 0, c.Input.Snap, last);
                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.dimension.specify-second-extension-line-origin"), p1)
                        .Refusing(CadTexts.Get("error.dimension.invalid-point-input"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    p2 = c.Input.Point;
                    tied[1] = CadDimAssociation.FromSnap(c.Document, 1, c.Input.Snap, p1, tied[0]);

                    // Points that hold on to no object make a dimension nothing follows, as AutoCAD 2021 says before it asks the place.
                    if (c.Database.DimAssoc == 2 && tied[0] == null && tied[1] == null)
                    {
                        c.Write(CadTexts.Get("cmd.dimension.non-associative-dimension-created"));
                    }
                }
                else
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForEntity(CadTexts.Get("cmd.dimension.select-object-to-dimension"))
                            .ThroughViewports();

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        DxfViewport vp =
                            c.Input.ViewportHandle != null
                                ? c.Document.FindEntity(c.Input.ViewportHandle) as DxfViewport
                                : null;
                        DxfEntity picked = Dimensioned(c, vp, inside, out bool scaled);
                        GeoPoint2? pickedAt = c.Input.IsPickedAt
                            ? (vp != null ? CadViewports.ToModel(vp, c.Input.Point) : c.Input.Point)
                            : (GeoPoint2?)null;

                        if (TryDimObject(c, picked, pickedAt, aligned, out p1, out p2, out tied, out pickedCircle))
                        {
                            if (vp != null)
                            {
                                selectedViewport = vp;
                                p1 = CadViewports.ToPaper(vp, p1);
                                p2 = CadViewports.ToPaper(vp, p2);
                                tied = CadDimAssociation.WithViewport(tied, vp);
                                ApplyViewportScale(style, vp);
                            }

                            break;
                        }

                        c.Write(
                            scaled && picked is DxfBlockReference
                                ? CadDimAssociation.NotPermitted
                                : CadTexts.Get("cmd.dimension.object-selected-is-not-a-line")
                        );
                    }
                }

                if ((p2 - p1).Length <= c.Session.Tolerance.EqualPoint)
                {
                    c.Write(CadTexts.Get("cmd.dimension.invalid-the-two-origins-are-one"));
                    yield break;
                }
            }

            string text = null;
            bool textGiven = false;
            double? textAngle = null;
            bool needSecond = fromDim;

            while (true)
            {
                if (needSecond)
                {
                    // AutoCAD 2021's DIM asks the second origin with [Undo]; Undo returns to DIM's main prompt.
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.dimension.specify-second-extension-line-origin"),
                        p1,
                        new[] { "Undo" }
                    );

                    if (c.Input.Is("Undo") || !c.Input.IsPoint)
                    {
                        yield break;
                    }

                    p2 = c.Input.Point;
                    tied[1] = CadDimAssociation.FromSnap(c.Document, 1, c.Input.Snap, p1, tied[0]);

                    if ((p2 - p1).Length <= c.Session.Tolerance.EqualPoint)
                    {
                        c.Write(CadTexts.Get("cmd.dimension.invalid-the-two-origins-are-one"));
                        yield break;
                    }

                    needSecond = false;
                }

                CadPrompt location;

                if (fromDim)
                {
                    // AutoCAD 2021's DIM linear branch asks this one-line prompt without "or", never offers H/V/R,
                    // and refuses unrecognised text silently by re-asking with no message.
                    location = CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.dimension.specify-dimension-line-location-or-second"),
                            p2,
                            DimLineLocationKeywords
                        )
                        .WithoutOr()
                        .Refusing(string.Empty);
                }
                else
                {
                    // AutoCAD 2021's options: DIMALIGNED puts [Mtext/Text/Angle] on a second line; DIMLINEAR puts
                    // [Mtext/Text/Angle/Horizontal/Vertical/Rotated] on a second line until Horizontal or Vertical
                    // fixes the axis, then [Mtext/Text/Angle] on one line.
                    bool fixedByHV = fixedAngle.HasValue && !rotated;
                    string[] keywords =
                        aligned || fixedByHV || askAngle
                            ? DimTextAngleKeywords
                            : new[] { "Mtext", "Text", "Angle", "Horizontal", "Vertical", "Rotated" };
                    location = CadPrompt
                        .ForPoint(CadTexts.Get("cmd.dimension.specify-dimension-line-location"), p2, keywords)
                        .Refusing(CadTexts.Get("error.dimension.invalid-point-input"));

                    if (!fixedByHV && !askAngle)
                    {
                        location.BreakingBeforeKeywords();
                    }
                }

                GeoPoint2 second = p2;
                string words = text;
                double? fixedTo = fixedAngle;
                bool isRotated = rotated;
                double? turned = textAngle;

                yield return location.Previewing(DimPreview(c, style, input =>
                    {
                        GeoPoint2 a = p1;
                        GeoPoint2 b = second;

                        if (pickedCircle != null)
                        {
                            CircleOrigins(c, pickedCircle, input.Point, fixedTo, out a, out b);
                        }

                        return LinearMade(
                            c,
                            style,
                            aligned,
                            a,
                            b,
                            input.Point,
                            words,
                            fixedTo,
                            turned,
                            out _,
                            out _,
                            isRotated
                        );
                    }));

                if (c.Input.Is("Mtext") || c.Input.Is("Text"))
                {
                    double measured = LinearPromptMeasurement(c, aligned, p1, p2, fixedAngle, rotated, pickedCircle);
                    yield return DimTextPrompt(c, style, measured);
                    ReadDimText(c, ref text);
                    textGiven = true;
                    continue;
                }

                if (c.Input.Is(fromDim ? "text aNgle" : "Angle"))
                {
                    var askedAngle = new Ref<double?>();

                    foreach (
                        CadPrompt prompt in AskDimAngle(
                            c,
                            CadTexts.Get("cmd.dimension.specify-angle-of-dimension-text"),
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

                if (fromDim && c.Input.Is("Undo"))
                {
                    needSecond = true;
                    continue;
                }

                // DIMROTATED offers none of Horizontal, Vertical and Rotated.
                if (!fromDim && c.Input.Is("Horizontal"))
                {
                    fixedAngle = 0.0;
                    rotated = false;
                    continue;
                }

                if (!fromDim && c.Input.Is("Vertical"))
                {
                    fixedAngle = Math.PI / 2.0;
                    rotated = false;
                    continue;
                }

                if (!fromDim && c.Input.Is("Rotated"))
                {
                    // The angle of the line in the UCS, 0 on Enter, as AutoCAD 2021 asks it.
                    var askedLineAngle = new Ref<double?>();

                    foreach (
                        CadPrompt prompt in AskDimAngle(
                            c,
                            CadTexts.Get("cmd.dimension.specify-angle-of-dimension-line"),
                            Number(0.0),
                            askedLineAngle
                        )
                    )
                    {
                        yield return prompt;
                    }

                    fixedAngle = askedLineAngle.Value ?? 0.0;
                    rotated = true;
                    continue;
                }

                break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 placedAt = c.Input.Point;

            if (fromDim && c.Database.DimAssoc == 2 && tied[0] == null && tied[1] == null)
            {
                c.Write(CadTexts.Get("cmd.dimension.non-associative-dimension-created"));
            }

            if (pickedCircle != null)
            {
                if (selectedViewport != null)
                {
                    GeoPoint2 placedModel = CadViewports.ToModel(selectedViewport, placedAt);
                    CircleOrigins(c, pickedCircle, placedModel, fixedAngle, out GeoPoint2 mp1, out GeoPoint2 mp2);
                    p1 = CadViewports.ToPaper(selectedViewport, mp1);
                    p2 = CadViewports.ToPaper(selectedViewport, mp2);
                    tied = CadDimAssociation.WithViewport(CircleTies(c, pickedCircle, mp1, mp2), selectedViewport);
                }
                else
                {
                    CircleOrigins(c, pickedCircle, placedAt, fixedAngle, out p1, out p2);
                    tied = CircleTies(c, pickedCircle, p1, p2);
                    KeepCircleHeights(c, pickedCircle, p1, p2);
                }
            }

            tied = CadDimAssociation.Nest(tied, inside);

            if (IsExplodedDim(c) && !fromDim && !textGiven)
            {
                LinearDimensionAngle(c, aligned, p1, p2, placedAt, fixedAngle, rotated, out double measured);
                yield return DimTextPrompt(c, style, measured);
                ReadDimText(c, ref text);
            }

            CadDimAssociation.Tie(
                c,
                MakeLinear(c, style, aligned, p1, p2, placedAt, text, fixedAngle, textAngle, rotated),
                tied
            );
        }

        /// <summary>
        /// The two origins and associative ties of an object picked at DIMLINEAR or DIMALIGNED's <c>&lt;select object&gt;</c>:
        /// a line, the picked segment of a light polyline (<see cref="SideAt"/>), an arc (its chord ends) or a circle (its
        /// diameter through the pick for DIMALIGNED, and along the dimension line direction for DIMLINEAR).
        /// </summary>
        private static bool TryDimObject(
            CadCommandContext c,
            DxfEntity entity,
            GeoPoint2? pickedAt,
            bool aligned,
            out GeoPoint2 p1,
            out GeoPoint2 p2,
            out DxfOsnapPointRef[] tied,
            out DxfCircle linearCircle
        )
        {
            p1 = default;
            p2 = default;
            tied = new DxfOsnapPointRef[2];
            linearCircle = null;
            KeepObjectHeights(c, entity);

            // A segment of a 3D polyline is dimensioned as a line, and tied to the vertex it starts at.
            if (entity is DxfPolyline3d path && pickedAt.HasValue)
            {
                if (
                    !CadDimAssociation.TrySegmentAt(
                        path,
                        pickedAt.Value,
                        out DxfPolylineVertex3d start,
                        out DxfLine side
                    )
                )
                {
                    return false;
                }

                p1 = P2(side.StartPoint);
                p2 = P2(side.EndPoint);
                tied = CadDimAssociation.SegmentEnds(path, start, side);
                return true;
            }

            if (entity is DxfLine line)
            {
                p1 = P2(line.StartPoint);
                p2 = P2(line.EndPoint);
                tied = CadDimAssociation.LineEnds(line);
                NearerFirst(pickedAt, ref p1, ref p2, tied);
                return true;
            }

            if (entity is DxfPolyline polyline && Flat(polyline))
            {
                GeoPoint2 at = pickedAt
                    ?? (polyline.NumberOfVertices > 0 ? P2(polyline.GetPoint3dAt(0)) : GeoPoint2.Origin);
                DxfEntity side = SideAt(polyline, at, c.Session.Tolerance, out int segment);

                if (side is DxfLine segLine)
                {
                    p1 = P2(segLine.StartPoint);
                    p2 = P2(segLine.EndPoint);
                    tied = CadDimAssociation.SideEnds(polyline, segLine, segment + 1);
                    NearerFirst(pickedAt, ref p1, ref p2, tied);
                    return true;
                }

                if (side is DxfArc segArc)
                {
                    p1 = P2(segArc.StartPoint);
                    p2 = P2(segArc.EndPoint);
                    tied = CadDimAssociation.PolylineArcEnds(polyline, segment + 1);
                    NearerFirst(pickedAt, ref p1, ref p2, tied);
                    return true;
                }

                return false;
            }

            if (entity is DxfArc arc && Flat(arc))
            {
                p1 = P2(arc.StartPoint);
                p2 = P2(arc.EndPoint);
                DxfOsnapPointRef[] ends = CadDimAssociation.ArcEnds(arc);
                tied = new[] { ends[0], ends[1] };
                NearerFirst(pickedAt, ref p1, ref p2, tied);
                return true;
            }

            if (entity is DxfCircle circle && Flat(circle) && circle.Radius > c.Session.Tolerance.EqualPoint)
            {
                CircleDiameter(circle, pickedAt ?? P2(circle.Center), out p1, out p2);

                if (!aligned)
                {
                    linearCircle = circle;
                }
                else
                {
                    tied = CircleTies(c, circle, p1, p2);
                    KeepCircleHeights(c, circle, p1, p2);
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// For an angle of two lines, 1 where its first line (groups 13 and 14) runs away from the vertex and -1 where it runs
        /// toward it; null for any other dimension.
        /// </summary>
        private static double? FirstLineWay(DxfDimension dimension, GeoPoint2 vertex)
        {
            if (!(dimension is DxfLineAngularDimension2 two))
            {
                return null;
            }

            GeoPoint2 start = P2(two.XLine1Start);
            GeoPoint2 end = P2(two.XLine1End);
            return (end - vertex).Length < (start - vertex).Length ? -1.0 : 1.0;
        }

        /// <summary>
        /// The way from an extension line to the words over it (DIMJUST 3 and 4), square to the angle they are turned to, as
        /// AutoCAD 2021 has it: back along <paramref name="along"/>, the dimension line (an angle's chord), as its words read,
        /// left of a level one and below an upright one (on along it under DIMTAD 4, the words' offset turned round by the
        /// caller); under DIMTAD 2 back along it where the line stands to its left (<paramref name="up"/> is the way the
        /// extension line runs), on where to its right.
        /// </summary>
        private static GeoVector2 BesideExtension(
            double turned,
            GeoVector2 along,
            GeoVector2 up,
            int tad,
            bool seenFromBelow
        )
        {
            var beside = new GeoVector2(-Math.Sin(turned), Math.Cos(turned));
            bool forward = tad == 2 ? Cross(along, up) >= 0.0 : along.X > 1E-9 || (along.X >= -1E-9 && along.Y > 0.0);

            // In a plane seen from below the picture is laid out in the mirror of what AutoCAD 2021 goes by: left and
            // right change, and so does the side the line stands on; an upright line keeps its own.
            if (seenFromBelow && (tad == 2 || Math.Abs(along.X) > 1E-9))
            {
                forward = !forward;
            }

            return (beside.X * along.X + beside.Y * along.Y > 0.0) == forward ? -beside : beside;
        }

        /// <summary>
        /// Puts the end of a picked object nearer the pick first, as AutoCAD 2021 does: a line from (0, 0) to (40, 0) picked at
        /// x = 36 has its first origin at (40, 0); picked at its middle it keeps the line's start.
        /// </summary>
        private static void NearerFirst(
            GeoPoint2? pickedAt,
            ref GeoPoint2 p1,
            ref GeoPoint2 p2,
            DxfOsnapPointRef[] tied
        )
        {
            if (
                !pickedAt.HasValue
                || (pickedAt.Value - p2).Length >= (pickedAt.Value - p1).Length - Tolerance.Default.EqualPoint
            )
            {
                return;
            }

            (p1, p2) = (p2, p1);
            DxfOsnapPointRef first = tied[1] == null ? null : CadDimAssociation.AsPoint(tied[1], 0);
            tied[1] = tied[0] == null ? null : CadDimAssociation.AsPoint(tied[0], 1);
            tied[0] = first;
        }

        /// <summary>
        /// The object picked to dimension: the entity, or for an INSERT the line, arc, circle or polyline it draws nearest the
        /// pick, as AutoCAD 2021 takes it, kept in <paramref name="inside"/> to name it in the dimension's ties. An INSERT scaled
        /// differently in X, Y and Z is returned itself, with <paramref name="scaled"/>.
        /// </summary>
        private static DxfEntity Dimensioned(
            CadCommandContext c,
            DxfViewport through,
            List<CadDimAssociation.Leaf> inside,
            out bool scaled
        )
        {
            DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);
            scaled = false;

            if (picked is DxfBlockReference insert && !(insert is DxfMInsertBlock) && c.Input.IsPickedAt)
            {
                GeoPoint2 at = through != null ? CadViewports.ToModel(through, c.Input.Point) : c.Input.Point;
                CadDimAssociation.Leaf leaf = CadDimAssociation.PickInside(c.Document, insert, at, out scaled);

                if (leaf != null)
                {
                    inside.Add(leaf);
                    return leaf.World;
                }
            }

            return picked;
        }

        /// <summary>
        /// Two opposite ends of a circle's diameter: the first brought onto the circle towards <paramref name="towards"/>
        /// (<see cref="OnCircle"/>), the second mirrored through the centre.
        /// </summary>
        private static void CircleDiameter(DxfCircle circle, GeoPoint2 towards, out GeoPoint2 p1, out GeoPoint2 p2)
        {
            GeoPoint2 center = P2(circle.Center);
            p1 = OnCircle(center, circle.Radius, towards);
            p2 = center + (center - p1);
        }

        /// <summary>
        /// The diameter ends of a circle for DIMLINEAR: along the horizontal, vertical or rotated direction in the UCS, as
        /// AutoCAD 2021 places them so a circle always measures its diameter regardless of where it was picked.
        /// </summary>
        private static void CircleOrigins(
            CadCommandContext c,
            DxfCircle circle,
            GeoPoint2 location,
            double? fixedAngle,
            out GeoPoint2 p1,
            out GeoPoint2 p2
        )
        {
            GeoPoint2 center = P2(circle.Center);
            CadUcs ucs = c.Session.Ucs;
            GeoPoint2 uCenter = ucs.ToUcs(center);
            GeoPoint2 uLocation = ucs.ToUcs(location);
            double ucsAngle = fixedAngle
                ?? (Math.Abs(uLocation.X - uCenter.X) > Math.Abs(uLocation.Y - uCenter.Y) ? Math.PI / 2.0 : 0.0);
            double worldAngle = ucs.AngleToWorld(ucsAngle);
            CircleDiameter(circle, center + new GeoVector2(Math.Cos(worldAngle), Math.Sin(worldAngle)), out p1, out p2);
        }

        private static DxfOsnapPointRef[] CircleTies(
            CadCommandContext c,
            DxfCircle circle,
            GeoPoint2 p1,
            GeoPoint2 p2
        ) => new[] { CadDimAssociation.QuadrantOf(circle, 0, p1), CadDimAssociation.QuadrantOf(circle, 1, p2) };

        /// <summary>
        /// Makes a linear (or an aligned) dimension of two origins, its line through a point, as DIMLINEAR and DIMALIGNED make
        /// it; its words given or the measurement, turned where <paramref name="textAngle"/> says. The handle of the dimension,
        /// or null where it measures nothing.
        /// </summary>
        private static string MakeLinear(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            bool aligned,
            GeoPoint2 p1,
            GeoPoint2 p2,
            GeoPoint2 location,
            string text,
            double? fixedAngle,
            double? textAngle,
            bool rotated = false
        )
        {
            List<DxfEntity> picture = LinearMade(
                c,
                style,
                aligned,
                p1,
                p2,
                location,
                text,
                fixedAngle,
                textAngle,
                out DxfDimension made,
                out string words,
                rotated
            );

            if (picture == null)
            {
                c.Write(CadTexts.Get("cmd.dimension.invalid-the-dimension-measures-nothing"));
                return null;
            }

            if (!IsExplodedDim(c))
            {
                c.Write(CadTexts.Format("cmd.common.dimension-text", words));
            }

            return AddedHandle(Place(c, style, TextHeight(c, style), made, picture));
        }

        /// <summary>
        /// The picture of a linear (or an aligned) dimension of two origins, its line through a point, and the dimension it is
        /// the picture of, as <see cref="MakeLinear"/> adds them and the prompt of the line's place previews them; null where
        /// it measures nothing. <paramref name="words"/> receives the formatted measured value reported on the command line.
        /// </summary>
        private static List<DxfEntity> LinearMade(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            bool aligned,
            GeoPoint2 p1,
            GeoPoint2 p2,
            GeoPoint2 location,
            string text,
            double? fixedAngle,
            double? textAngle,
            out DxfDimension made,
            out string words,
            bool rotated = false
        )
        {
            // A linear dimension measures along the X or Y axis of the UCS, as AutoCAD's: in a UCS turned 30 degrees it is a
            // rotated dimension of 30 or 120 degrees. Unfixed (base 0) and Rotated (base R) both pick base or base + 90 by
            // where the dimension line goes; explicit Horizontal and Vertical stay fixed.
            double equal = c.Session.Tolerance.EqualPoint;
            double angle = LinearDimensionAngle(c, aligned, p1, p2, location, fixedAngle, rotated, out double measured);
            var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            made = null;
            words = null;

            if (aligned && measured <= equal)
            {
                return null;
            }

            GeoPoint2 q1 = location + along * ((p1 - location).X * along.X + (p1 - location).Y * along.Y);
            GeoPoint2 q2 = location + along * ((p2 - location).X * along.X + (p2 - location).Y * along.Y);
            made = aligned
                ? (DxfDimension)new DxfAlignedDimension(P3(p1), P3(p2), P3(q2), text ?? string.Empty, null)
                : new DxfRotatedDimension(angle, P3(p1), P3(p2), P3(q2), text ?? string.Empty, null);
            string drawnWords = Words(c, style, made, measured, text, string.Empty);
            words = DimTextDefault(c, style, measured, false);
            double textHeight = TextHeight(c, style);
            return PlacedByHand(
                c,
                style,
                made,
                WithTextAngle(
                    style,
                    made,
                    Linear(
                        style,
                        DrawnScale(c, style),
                        textHeight,
                        p1,
                        p2,
                        q1,
                        q2,
                        drawnWords,
                        turned: textAngle,
                        lineAngle: angle
                    ),
                    textAngle
                ),
                location,
                textHeight
            );
        }

        /// <summary>
        /// Under DIMUPT the point that places the dimension line places the words too, as AutoCAD 2021 makes a linear, aligned,
        /// angular or arc length dimension: what it makes is what DIMTEDIT to that point gives, whatever DIMJUST says. The
        /// words of a line 40 long given at 8 along it stand there, the record's group 11 at the point and 128 added to its 70.
        /// An angle's arc point goes two thirds or a third of the way round, as DIMTEDIT writes it.
        /// </summary>
        private static List<DxfEntity> PlacedByHand(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            DxfDimension made,
            List<DxfEntity> picture,
            GeoPoint2 at,
            double textHeight
        )
        {
            if (!style.Dimupt || picture == null)
            {
                return picture;
            }

            at = OffExtensionLines(made, style, DrawnScale(c, style), picture, at);

            switch (made)
            {
                case DxfPoint3AngularDimension three:
                    three.ArcPoint = ArcPointByWords(made, three.ArcPoint, at, true);
                    break;
                case DxfLineAngularDimension2 two:
                    two.ArcPoint = ArcPointByWords(made, two.ArcPoint, at, true);
                    break;
                case DxfArcDimension length:
                    length.ArcPoint = ArcLengthPointByWords(length, at);
                    break;
            }

            made.TextPosition = P3(at);
            made.UsingDefaultTextPosition = false;

            // A dimension in no drawing yet writes its words by AutoCAD's own variables: laid out by a copy given the style's.
            var probe = (DxfDimension)made.Clone();
            probe.SetDimstyleData(style);

            // A negative DIMLFAC scales the measurement in a layout alone, and the copy is in none.
            if (!c.Space.IsModel && style.Dimlfac < 0.0)
            {
                DxfDimStyleTableRecord own = probe.GetDimstyleData();
                own.Dimlfac = -style.Dimlfac;
                probe.SetDimstyleData(own);
            }

            return Picture(probe, style, textHeight) ?? picture;
        }

        /// <summary>
        /// The preview of the dimension the point at the cursor would make: its picture, each part on the layer and in the
        /// colour the dimension gives it once made, as a picture of layer 0 and colour ByBlock takes the dimension's.
        /// </summary>
        private static CadPreview DimPreview(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            Func<CadInput, List<DxfEntity>> picture
        )
        {
            string dimLayer = c.Session.DimLayer;
            string layer =
                !string.IsNullOrEmpty(dimLayer) && c.Database.LayerTable.Has(dimLayer)
                    ? c.Database.LayerTable[dimLayer].Name
                : !string.IsNullOrEmpty(dimLayer) && CadLayerEditor.IsLayerName(dimLayer) ? dimLayer
                : c.Database.Clayer;
            return CadPreview.Making(c, input =>
            {
                List<DxfEntity> parts = picture(input);

                if (parts == null)
                {
                    return null;
                }

                if (style != null)
                {
                    Dressed(style, parts);
                }

                AsMade(parts, layer, DxfColor.ByLayer, "ByLayer", DxfLineWeight.ByLayer);
                return parts;
            });
        }

        // The parts of a picture stand on layer 0 with colour ByBlock: shown as the dimension they are of would make them.
        private static void AsMade(
            List<DxfEntity> parts,
            string layer,
            DxfColor color,
            string linetype,
            DxfLineWeight weight
        )
        {
            foreach (DxfEntity part in parts)
            {
                if (string.IsNullOrEmpty(part.Layer) || part.Layer == "0")
                {
                    part.Layer = layer;
                }

                if (part.Color.IsByBlock)
                {
                    part.Color = color;
                }

                if (string.Equals(part.Linetype, "ByBlock", StringComparison.OrdinalIgnoreCase))
                {
                    part.Linetype = linetype;
                }

                if (part.LineWeight == DxfLineWeight.ByBlock)
                {
                    part.LineWeight = weight;
                }
            }
        }

        /// <summary>
        /// The picture of a dimension that may be in no drawing, from its points and the variables it reads, each part on the
        /// dimension's layer, colour, linetype and lineweight: what a tool's jig shows of a dimension it drags. An aligned
        /// dimension of (0, 0) to (100, 0) with the line through (0, 20) gives its lines, arrows and words "100". Null for a kind
        /// that has no picture here. The dimension is not changed, and nothing is added to the drawing.
        /// </summary>
        internal static List<DxfEntity> LoosePicture(DxfDimension dimension)
        {
            var probe = (DxfDimension)dimension.Clone();
            DxfDimStyleTableRecord style = dimension.GetDimstyleData();
            probe.SetDimstyleData(style);
            List<DxfEntity> parts = Picture(probe, style, style.Dimtxt);

            if (parts != null)
            {
                Dressed(style, parts);
                string layer = string.IsNullOrEmpty(dimension.Layer) ? "0" : dimension.Layer;
                AsMade(parts, layer, dimension.Color, dimension.Linetype, dimension.LineWeight);
            }

            return parts;
        }

        /// <summary>Gives a dimension to be made the angle its words were given (Text angle), and turns its picture's words and any DIMGAP&lt;0 frame to match.</summary>
        private static List<DxfEntity> WithTextAngle(
            DxfDimStyleTableRecord style,
            DxfDimension made,
            List<DxfEntity> picture,
            double? textAngle
        )
        {
            if (picture == null)
            {
                return null;
            }

            if (textAngle.HasValue)
            {
                made.TextRotation = StoredTextRotation(made, textAngle);

                for (int i = 0; i < picture.Count; i++)
                {
                    if (!(picture[i] is DxfMText words))
                    {
                        continue;
                    }

                    double oldRotation = words.Rotation;
                    words.Rotation = textAngle.Value;
                    double delta = textAngle.Value - oldRotation;

                    if (style != null && style.Dimgap < 0.0 && Math.Abs(delta) > 1E-12 && i + 4 < picture.Count)
                    {
                        bool hasFrame = true;

                        for (int k = 1; k <= 4; k++)
                        {
                            if (!(picture[i + k] is DxfLine))
                            {
                                hasFrame = false;
                                break;
                            }
                        }

                        if (hasFrame)
                        {
                            GeoPoint2 pivot = P2(words.Location);
                            double cos = Math.Cos(delta);
                            double sin = Math.Sin(delta);

                            for (int k = 1; k <= 4; k++)
                            {
                                var side = (DxfLine)picture[i + k];
                                GeoVector2 s = P2(side.StartPoint) - pivot;
                                GeoVector2 e = P2(side.EndPoint) - pivot;
                                side.StartPoint = new GeoPoint3(
                                    pivot.X + s.X * cos - s.Y * sin,
                                    pivot.Y + s.X * sin + s.Y * cos,
                                    side.StartPoint.Z
                                );
                                side.EndPoint = new GeoPoint3(
                                    pivot.X + e.X * cos - e.Y * sin,
                                    pivot.Y + e.X * sin + e.Y * cos,
                                    side.EndPoint.Z
                                );
                            }
                        }
                    }
                }
            }

            return picture;
        }

        /// <summary>Applies a viewport's trans-spatial linear scale (<c>-ViewHeight / Height</c>) to a local dimension style copy.</summary>
        private static void ApplyViewportScale(DxfDimStyleTableRecord style, DxfViewport viewport)
        {
            double? factor = CadDimAssociation.TransSpaceDimlfac(viewport);

            if (factor.HasValue)
            {
                style.Keep(DxfDimVariable.Named("Dimlfac"), factor.Value);
            }
        }

        /// <summary>
        /// Prompts for an arc or circle until a valid one is selected or the prompt ends (Enter/Esc), writing
        /// <c>Object selected is not a circle or arc.</c> on any other entity. Reused by DIMRADIUS, DIMDIAMETER,
        /// DIMJOGGED and DIMCENTER.
        /// </summary>
        private static IEnumerable<CadPrompt> PickArcOrCircle(
            CadCommandContext c,
            string missText,
            Action<DxfEntity, GeoPoint3, double, GeoPoint2?> found,
            Action<DxfViewport> onViewport = null,
            List<CadDimAssociation.Leaf> inside = null
        )
        {
            while (true)
            {
                CadPrompt prompt = CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-arc-or-circle"));

                if (onViewport != null)
                {
                    prompt.ThroughViewports();
                }

                if (missText == null)
                {
                    prompt.MissingQuietly();
                }
                else
                {
                    prompt.MissingWith(missText);
                }

                yield return prompt;

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                GeoPoint2? pickedAt = c.Input.IsPickedAt ? c.Input.Point : (GeoPoint2?)null;
                DxfViewport vp =
                    onViewport != null && c.Input.ViewportHandle != null
                        ? c.Document.FindEntity(c.Input.ViewportHandle) as DxfViewport
                        : null;
                bool scaled = false;
                DxfEntity picked =
                    inside == null ? c.Document.FindEntity(c.Input.Handles[0]) : Dimensioned(c, vp, inside, out scaled);

                if (scaled && picked is DxfBlockReference)
                {
                    c.Write(CadDimAssociation.NotPermitted);
                    continue;
                }

                double scale = CadDimAssociation.ViewportScale(vp);

                KeepObjectHeights(c, picked);

                if (picked is DxfCircle circle && circle.Radius > c.Session.Tolerance.EqualPoint)
                {
                    GeoPoint3 center = vp != null ? P3(CadViewports.ToPaper(vp, P2(circle.Center))) : circle.Center;
                    onViewport?.Invoke(vp);
                    found(picked, center, circle.Radius * scale, pickedAt);
                    yield break;
                }

                if (picked is DxfArc arc && arc.Radius > c.Session.Tolerance.EqualPoint)
                {
                    GeoPoint3 center = vp != null ? P3(CadViewports.ToPaper(vp, P2(arc.Center))) : arc.Center;
                    onViewport?.Invoke(vp);
                    found(picked, center, arc.Radius * scale, pickedAt);
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.dimension.object-selected-is-not-a-circle"));
            }
        }

        private static IEnumerable<CadPrompt> DimRadial(CadCommandContext c, bool diameter)
        {
            DxfDimStyleTableRecord style = DimStyle(c, diameter ? CadDimStyleKind.Diameter : CadDimStyleKind.Radius);

            if (style == null)
            {
                c.Write(CadTexts.Get("cmd.common.no-dimension-style"));
                yield break;
            }

            // AutoCAD 2021 makes each radius and diameter with DIMUPT on, and writes it: 288 1.
            style.Keep(DxfDimVariable.Named("Dimupt"), true);

            DxfEntity picked = null;
            DxfViewport throughVp = null;
            GeoPoint2? pickedAt = null;
            GeoPoint2 center = default;
            double radius = 0.0;
            var inside = new List<CadDimAssociation.Leaf>();

            foreach (
                CadPrompt prompt in PickArcOrCircle(
                    c,
                    null,
                    (entity, origin, r, at) =>
                    {
                        picked = entity;
                        center = new GeoPoint2(origin.X, origin.Y);
                        radius = r;
                        pickedAt = at;
                    },
                    vp => throughVp = vp,
                    inside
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

            double measured = diameter ? 2.0 * radius : radius;
            string text = null;
            double? textAngle = null;

            if (IsExplodedDim(c))
            {
                yield return DimTextPrompt(c, style, measured);
                ReadDimText(c, ref text);
            }
            else
            {
                c.Write(CadTexts.Format("cmd.common.dimension-text", DimTextDefault(c, style, measured, false)));
            }

            while (true)
            {
                string words = text;
                double? turned = textAngle;
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.dimension.specify-dimension-line-location"),
                        center,
                        DimTextAngleKeywords
                    )
                    .Refusing(CadTexts.Get("error.dimension.invalid-point-input"))
                    .Previewing(
                        DimPreview(c, style, input =>
                            RadialMade(c, style, center, radius, diameter, input.Point, words, turned, pickedAt, out _)
                        )
                    );

                if (c.Input.Is("Mtext") || c.Input.Is("Text"))
                {
                    yield return DimTextPrompt(c, style, measured);
                    ReadDimText(c, ref text);
                    continue;
                }

                if (c.Input.Is("Angle"))
                {
                    var askedAngle = new Ref<double?>();

                    foreach (
                        CadPrompt prompt in AskDimAngle(
                            c,
                            CadTexts.Get("cmd.dimension.specify-angle-of-dimension-text"),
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

            CadDimAssociation.Tie(
                c,
                MakeRadial(c, style, center, radius, diameter, c.Input.Point, text, textAngle, pickedAt),
                CadDimAssociation.WithViewport(
                    CadDimAssociation.Nest(CadDimAssociation.CenterOf(picked), inside),
                    throughVp
                )
            );
        }

        /// <summary>
        /// Makes a radius (or a diameter) dimension of a circle, its line toward a point, as DIMRADIUS and DIMDIAMETER make it;
        /// its words given or the measurement, turned where <paramref name="textAngle"/> says. The handle of the dimension.
        /// </summary>
        /// <remarks>
        /// As AutoCAD 2021 makes it under the style's DIMTMOVE: 0 turns the line toward the point; 1 and 2 keep it through the
        /// point the circle was picked at (<paramref name="pickedAt"/>, toward the point where it was given by its handle), the
        /// words for 1 slid along the line to where the point falls on it, for 2 standing at the point itself. A circle of 20
        /// picked at 30 degrees, the point 45 out at 70, has its line at 70 degrees for 0; at 30 for 1, the words 34.47 out
        /// along it; at 30 for 2, the words at the point, the line from the centre to the back of the arrowhead inside.
        /// </remarks>
        private static string MakeRadial(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            GeoPoint2 center,
            double radius,
            bool diameter,
            GeoPoint2 location,
            string text,
            double? textAngle,
            GeoPoint2? pickedAt = null
        )
        {
            List<DxfEntity> picture = RadialMade(
                c,
                style,
                center,
                radius,
                diameter,
                location,
                text,
                textAngle,
                pickedAt,
                out DxfDimension made
            );
            return AddedHandle(Place(c, style, TextHeight(c, style), made, picture));
        }

        /// <summary>
        /// The picture of a radius (or a diameter) dimension of a circle, its line toward a point (or through the point the
        /// circle was picked at, under DIMTMOVE 1 and 2), and the dimension it is the picture of, as <see cref="MakeRadial"/>
        /// adds them and the prompt of the line's place previews them.
        /// </summary>
        private static List<DxfEntity> RadialMade(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            GeoPoint2 center,
            double radius,
            bool diameter,
            GeoPoint2 location,
            string text,
            double? textAngle,
            GeoPoint2? pickedAt,
            out DxfDimension made
        )
        {
            double measured = diameter ? 2.0 * radius : radius;
            int move = style.Dimtmove;
            GeoVector2 toward =
                move != 0 && pickedAt.HasValue && (pickedAt.Value - center).Length > c.Session.Tolerance.EqualPoint
                    ? pickedAt.Value - center
                    : location - center;

            if (toward.Length <= c.Session.Tolerance.EqualPoint)
            {
                toward = new GeoVector2(1.0, 0.0);
            }

            GeoVector2 unit = toward / toward.Length;
            GeoPoint2 chord = center + unit * radius;
            GeoPoint2 far = center - unit * radius;
            // AutoCAD 2021 writes a leader of nought for every radius and diameter it makes.
            made = diameter
                ? (DxfDimension)new DxfDiametricDimension(P3(chord), P3(far), 0.0, text ?? string.Empty, null)
                : new DxfRadialDimension(P3(center), P3(chord), 0.0, text ?? string.Empty, null);
            string words = Words(c, style, made, measured, text, DimensionPrefix(made));
            double textHeight = TextHeight(c, style);

            // Words of DIMTMOVE 2 stand where put; of 1 where the point falls on a line kept apart from it.
            GeoPoint2 along = center + unit * ((location - center).X * unit.X + (location - center).Y * unit.Y);

            // Level words under DIMTMOVE 1 slide to where the point is level with the line, not to the foot of the point on it:
            // AutoCAD 2021 runs the line of a circle picked at 30 degrees, the point put 40 degrees off it, on to the height of the
            // point, and the words stand level there.
            if (move == 1 && !style.Dimtix && (style.Dimtoh || style.Dimtih) && Math.Abs(unit.Y) > 1E-9)
            {
                double level = (location.Y - center.Y) / unit.Y;

                if (level >= radius - 1E-10 ? style.Dimtoh : style.Dimtih)
                {
                    along = center + unit * level;
                }
            }

            // DIMTIX keeps the words at their default place next to the rim wherever the point was put, under DIMTMOVE 1 and 2 as 0.
            bool free = move == 2 && !style.Dimtix;
            bool slid = move == 1 && !style.Dimtix && (along - location).Length > c.Session.Tolerance.EqualPoint;
            GeoPoint2 wordsAt = slid ? along : location;

            // Words slid onto the line outside the rim still keep the room next to it: AutoCAD 2021 holds "R20" put 20.3 out
            // off the line it was picked on, DIMTMOVE 1, 20.9794 out on it and writes it with the words at their default place.
            List<DxfEntity> picture = RadialLaidOut(
                style,
                DrawnScale(c, style),
                textHeight,
                center,
                radius,
                chord,
                far,
                wordsAt,
                diameter,
                words,
                slid && (wordsAt - center).X * unit.X + (wordsAt - center).Y * unit.Y < radius - 1E-10,
                free,
                out bool atPoint,
                turned: textAngle
            );

            // Under DIMTMOVE 1 AutoCAD 2021 records level words by the point they were put at, where the leader ends: "R20" put
            // 40 out at 30 degrees in acad.dwt's Standard writes (34.641, 20), its words level past a landing. Words along the
            // line are recorded by the point of it they stand by, which the fit may move off the point put.
            if (move == 1 && !slid)
            {
                foreach (DxfEntity entity in picture)
                {
                    if (entity is DxfMText mtext && Math.Abs(Math.Sin(mtext.Rotation)) <= 1E-9)
                    {
                        RecordWordsBy(mtext, wordsAt);
                    }
                }
            }

            // Where the words stand at the point put (not where the fit, DIMTIX or the room next to the rim put them) AutoCAD 2021
            // writes the dimension with flag 128: 164 for "R20" put 35 out at 18.9 degrees under DIMATFIT 3, group 11 the point
            // of the line they stand by; and 36 where the fit put them, group 11 their middle.
            if (atPoint)
            {
                made.TextPosition = free ? P3(wordsAt) : RecordedPoint(picture) ?? P3(wordsAt);
                made.UsingDefaultTextPosition = false;
            }
            else
            {
                // At their default place the words are recorded by their middle.
                foreach (DxfEntity entity in picture)
                {
                    if (entity is DxfMText mtext)
                    {
                        WordsStarts.Remove(mtext);
                    }
                }
            }

            return WithTextAngle(style, made, picture, textAngle);
        }

        private static IEnumerable<CadPrompt> DimAngular(CadCommandContext c) => DimAngularFrom(c, null, null, null);

        /// <summary>
        /// What DIM's angular dimension of an arc gives back to DIM: the option it was answered with to go back to the radius or
        /// the diameter of the arc (Radius, Diameter), and the words and the angle of the words it was given on the way.
        /// </summary>
        private sealed class DimBack
        {
            internal string Switch;
            internal string Text;
            internal double? TextAngle;
        }

        /// <summary>
        /// DIMANGULAR: an arc, a circle and a second point, two lines or a vertex and two points, then where the arc goes. DIM
        /// gives the object it was answered with as <paramref name="given"/>, and the second line where one was picked as
        /// <paramref name="secondGiven"/>, and the command goes on from there. DIM's angle of an arc gives the <paramref name="back"/>
        /// it keeps its words in: it asks "Specify angular dimension location or [Radius/Diameter/Mtext/Text/text aNgle/Undo]:" and
        /// answers Radius or Diameter by handing control back to DIM's radius or diameter prompt. DIM's line-then-line path sets
        /// <paramref name="fromDim"/> so it keeps its existing <c>[Text]</c> prompt without DIMANGULAR's extra options.
        /// Where DIM took the object or the second line from the side of a polyline, <paramref name="givenSide"/> and <paramref name="secondSide"/>
        /// say which, and the ties name that polyline and the side's marker.
        /// </summary>
        private static IEnumerable<CadPrompt> DimAngularFrom(
            CadCommandContext c,
            DxfEntity given,
            DxfLine secondGiven,
            DimBack back,
            bool fromDim = false,
            PolySide givenSide = null,
            PolySide secondSide = null
        )
        {
            DxfDimStyleTableRecord style = DimStyle(c, CadDimStyleKind.Angular);

            if (style == null)
            {
                c.Write(CadTexts.Get("cmd.common.no-dimension-style"));
                yield break;
            }

            GeoPoint2 vertex = default;
            DxfLine first = null;
            DxfArc tiedArc = null;
            DxfLine second = null;
            DxfLine firstGeom = null;
            DxfLine secondGeom = null;
            DxfViewport throughVp = null;

            // The two rays the angle lies between, and the stretch of each its object covers, as distances from the vertex.
            var rays = new GeoVector2[2];
            var near = new double[2];
            var far = new double[2];
            var points = new GeoPoint2[2];
            var snapped = new DxfOsnapPointRef[3];
            var inside = new List<CadDimAssociation.Leaf>();

            bool IsAngularObject(DxfEntity entity) =>
                (entity is DxfArc a && a.Normal.Z > 0.0 && a.Radius > c.Session.Tolerance.EqualPoint)
                || (entity is DxfCircle ci && ci.Normal.Z > 0.0 && ci.Radius > c.Session.Tolerance.EqualPoint)
                || entity is DxfLine;

            DxfEntity picked = given;

            while (picked == null)
            {
                yield return CadPrompt
                    .ForEntity(CadTexts.Get("cmd.dimension.select-arc-circle-line-or"), null, "specify vertex")
                    .ThroughViewports();

                if (c.Input.Kind == CadInputKind.Selection)
                {
                    DxfViewport at =
                        c.Input.ViewportHandle != null
                            ? c.Document.FindEntity(c.Input.ViewportHandle) as DxfViewport
                            : null;
                    DxfEntity candidate = Dimensioned(c, at, inside, out bool scaled);

                    if (IsAngularObject(candidate))
                    {
                        picked = candidate;
                        throughVp = at;
                        break;
                    }

                    c.Write(
                        scaled && candidate is DxfBlockReference
                            ? CadDimAssociation.NotPermitted
                            : CadTexts.Get("cmd.dimension.object-selected-is-not-a-line")
                    );
                    continue;
                }

                break;
            }

            if (picked != null)
            {
                if (!IsAngularObject(picked))
                {
                    c.Write(CadTexts.Get("cmd.dimension.object-selected-is-not-a-line"));
                    yield break;
                }

                KeepObjectHeights(c, picked);

                if (picked is DxfArc arc)
                {
                    vertex =
                        throughVp != null
                            ? CadViewports.ToPaper(throughVp, P2(arc.Center))
                            : new GeoPoint2(arc.Center.X, arc.Center.Y);
                    points[0] =
                        throughVp != null
                            ? CadViewports.ToPaper(throughVp, P2(arc.StartPoint))
                            : new GeoPoint2(arc.StartPoint.X, arc.StartPoint.Y);
                    points[1] =
                        throughVp != null
                            ? CadViewports.ToPaper(throughVp, P2(arc.EndPoint))
                            : new GeoPoint2(arc.EndPoint.X, arc.EndPoint.Y);
                    tiedArc = arc;
                }
                else if (picked is DxfCircle circle)
                {
                    // The angle of a circle runs from the point it was picked at, about its center, to a second point, each
                    // brought onto the circle, as AutoCAD 2021 makes it.
                    double scale = CadDimAssociation.ViewportScale(throughVp);
                    vertex =
                        throughVp != null
                            ? CadViewports.ToPaper(throughVp, P2(circle.Center))
                            : new GeoPoint2(circle.Center.X, circle.Center.Y);
                    GeoPoint2 pickedAt = c.Input.IsPickedAt ? c.Input.Point : vertex;
                    points[0] = OnCircle(vertex, circle.Radius * scale, pickedAt);
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.dimension.specify-second-angle-endpoint"),
                        vertex
                    );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    points[1] = OnCircle(vertex, circle.Radius * scale, c.Input.Point);

                    if (throughVp != null)
                    {
                        snapped = CadDimAssociation.WithViewport(
                            CadDimAssociation.CircleAngle(
                                c.Document,
                                circle,
                                CadViewports.ToModel(throughVp, points[0]),
                                CadViewports.ToModel(throughVp, points[1]),
                                null
                            ),
                            throughVp
                        );
                    }
                    else
                    {
                        snapped = CadDimAssociation.CircleAngle(c.Document, circle, points[0], points[1], c.Input.Snap);
                    }
                }
                else
                {
                    var line = (DxfLine)picked;
                    first = line;
                    DxfLine other = secondGiven;
                    DxfViewport secondVp = throughVp;

                    while (other == null)
                    {
                        yield return CadPrompt
                            .ForEntity(CadTexts.Get("cmd.common.select-second-line"))
                            .ThroughViewports();

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        DxfViewport at =
                            c.Input.ViewportHandle != null
                                ? c.Document.FindEntity(c.Input.ViewportHandle) as DxfViewport
                                : null;
                        DxfEntity secondPicked = Dimensioned(c, at, inside, out _);
                        other = secondPicked as DxfLine;

                        // AutoCAD 2021 (03-m10-m9-qdim:124-129, 05b-nits:92-100): picking a POINT re-prompts silently,
                        // while other non-line objects (arc, circle, ...) write "Object selected is not a line." and re-prompt.
                        if (other == null && !(secondPicked is DxfDBPoint))
                        {
                            c.Write(CadTexts.Get("cmd.dimension.object-selected-is-not-a-line-2"));
                        }
                        else if (other != null)
                        {
                            secondVp = at;
                        }
                    }

                    // The line selected second is the dimension's first (groups 13 and 14), as AutoCAD 2021 writes it whichever
                    // way the lines run, whichever was drawn first and wherever the arc goes.
                    first = other;
                    second = line;
                    DxfLine PaperLine(DxfLine src, DxfViewport vp) =>
                        vp == null
                            ? src
                            : new DxfLine(
                                P3(CadViewports.ToPaper(vp, P2(src.StartPoint))),
                                P3(CadViewports.ToPaper(vp, P2(src.EndPoint)))
                            );
                    firstGeom = PaperLine(first, secondVp);
                    secondGeom = PaperLine(second, throughVp);

                    if (
                        throughVp == null
                        || secondVp == null
                        || !string.Equals(throughVp.Handle, secondVp.Handle, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        if (throughVp != null || secondVp != null)
                        {
                            // Mixed viewports or mixed paper/model: leave untied.
                            first = null;
                            second = null;
                            throughVp = null;
                        }
                    }

                    if (
                        !TryAlong(firstGeom, c.Session.Tolerance.EqualPoint, out _)
                        || !TryAlong(secondGeom, c.Session.Tolerance.EqualPoint, out _)
                    )
                    {
                        c.Write(CadTexts.Get("cmd.dimension.zero-length-line"));
                        yield break;
                    }

                    if (ReferenceEquals(other, line) || !Meet(firstGeom, secondGeom, c.Session.Tolerance, out vertex))
                    {
                        c.Write(CadTexts.Get("cmd.dimension.lines-are-parallel"));
                        yield break;
                    }
                }
            }
            else if (c.Input.IsNone)
            {
                // A perpendicular or a tangent at the vertex is drawn from the last point, at the ends from the vertex, each
                // tied with the point it was drawn from, as AutoCAD 2021 ties them.
                GeoPoint2 last = c.Session.LastPoint;
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.common.specify-angle-vertex"))
                    .Refusing(CadTexts.Get("error.dimension.invalid-point-input"))
                    .SnappingFrom(last);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                vertex = c.Input.Point;
                snapped[2] = CadDimAssociation.FromSnap(c.Document, 2, c.Input.Snap, last);

                for (int i = 0; i < 2; i++)
                {
                    yield return CadPrompt
                        .ForPoint(
                            i == 0
                                ? CadTexts.Get("cmd.dimension.specify-first-angle-endpoint")
                                : CadTexts.Get("cmd.dimension.specify-second-angle-endpoint"),
                            vertex
                        )
                        .Refusing(CadTexts.Get("error.dimension.invalid-point-input"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    points[i] = c.Input.Point;
                    snapped[i] = CadDimAssociation.FromSnap(c.Document, i, c.Input.Snap, vertex, snapped[2]);
                }

                if (
                    (points[0] - vertex).Length <= c.Session.Tolerance.EqualPoint
                    || (points[1] - vertex).Length <= c.Session.Tolerance.EqualPoint
                )
                {
                    c.Write(CadTexts.Get("cmd.dimension.arc-endpoints-equal"));
                    yield break;
                }

                if (c.Database.DimAssoc == 2 && snapped[0] == null && snapped[1] == null && snapped[2] == null)
                {
                    c.Write(CadTexts.Get("cmd.dimension.non-associative-dimension-created"));
                }
            }
            else
            {
                yield break;
            }

            string text = back?.Text;
            bool textGiven = text != null;
            double? textAngle = back?.TextAngle;
            GeoPoint2? quadrant = null;

            // The picture of the angular dimension of an arc through a point, and the dimension, as it is previewed and made;
            // null where it measures nothing.
            List<DxfEntity> AngularMade(
                GeoPoint2 location,
                string typed,
                GeoPoint2? lockedQuadrant,
                double? turned,
                out DxfDimension made,
                out string words
            )
            {
                double radius = (location - vertex).Length;
                GeoPoint2 sectorPoint = lockedQuadrant ?? location;
                double a1 = Math.Atan2(points[0].Y - vertex.Y, points[0].X - vertex.X);

                // Two points along one ray measure nothing wherever the arc is put, its point on the ray as far out as the point
                // given, as AutoCAD 2021 makes it: of (100, 0) and (200, 0) about (0, 0) put at (-150, 20), (151.328, 0).
                bool oneRay =
                    firstGeom == null
                    && tiedArc == null
                    && OneRay(a1, Math.Atan2(points[1].Y - vertex.Y, points[1].X - vertex.X))
                    && (points[0] - vertex).Length > c.Session.Tolerance.EqualPoint
                    && (points[1] - vertex).Length > c.Session.Tolerance.EqualPoint;

                if (oneRay)
                {
                    sectorPoint = vertex + new GeoVector2(Math.Cos(a1), Math.Sin(a1)) * radius;
                }

                AngularSector(
                    firstGeom,
                    secondGeom,
                    vertex,
                    points,
                    sectorPoint,
                    rays,
                    near,
                    far,
                    out double from,
                    out double sweep
                );
                made = null;
                words = null;

                if (
                    (!oneRay && sweep <= c.Session.Tolerance.EqualAngleRad / 1000.0)
                    || radius <= c.Session.Tolerance.EqualPoint
                )
                {
                    return null;
                }

                // The arc goes through the point a third of the way round from where it starts, as far out as the point given, as
                // AutoCAD 2021 writes it: put at (50, 550) in the right angle at (0, 500), it passes (61.237, 535.355).
                GeoPoint2 arc =
                    vertex + new GeoVector2(Math.Cos(from + sweep / 3.0), Math.Sin(from + sweep / 3.0)) * radius;
                made =
                    firstGeom != null
                        ? (DxfDimension)
                            new DxfLineAngularDimension2(
                                firstGeom.StartPoint,
                                firstGeom.EndPoint,
                                secondGeom.StartPoint,
                                secondGeom.EndPoint,
                                P3(arc),
                                typed ?? string.Empty,
                                null
                            )
                        : new DxfPoint3AngularDimension(
                            P3(vertex),
                            P3(points[0]),
                            P3(points[1]),
                            P3(arc),
                            typed ?? string.Empty,
                            null
                        );
                string drawnWords = Words(c, style, made, sweep, typed, string.Empty);
                words = DimTextDefault(c, style, sweep, angular: true);
                List<DxfEntity> laid = AngularLaidOut(
                    style,
                    DrawnScale(c, style),
                    TextHeight(c, style),
                    vertex,
                    radius,
                    from,
                    sweep,
                    near,
                    far,
                    drawnWords,
                    lockedQuadrant.HasValue ? location : (GeoPoint2?)null,
                    0.0,
                    turned,
                    out bool wordsOutside,
                    out _,
                    twoLines: FirstLineWay(made, vertex)
                );

                bool twoThirds = wordsOutside;

                // Under DIMJUST 1 to 4 the side follows the ray the words are by, whether they fit or not, as AutoCAD 2021
                // writes it: two thirds round for words nearer the first ray.
                if (style.Dimjust != 0 && laid?.OfType<DxfMText>().FirstOrDefault() is DxfMText justified)
                {
                    double around = Math.Atan2(justified.Location.Y - vertex.Y, justified.Location.X - vertex.X);
                    twoThirds = ApartRoundTheCircle(around, from) < ApartRoundTheCircle(around, from + sweep) - 1E-9;
                }

                if (!twoThirds && lockedQuadrant.HasValue)
                {
                    double delta = AlongSweep(Math.Atan2(location.Y - vertex.Y, location.X - vertex.X), from) - from;
                    double past = delta - sweep;
                    double before = 2.0 * Math.PI - delta;
                    twoThirds = past > 0.0 && before < past - 1E-9;
                }

                // Where its words do not fit between the extension lines, or a locked Quadrant location lies outside the sector
                // strictly nearer its first ray than its second, AutoCAD 2021 writes the arc point two thirds of the way round,
                // not a third: an angle of 20 degrees at 1 with its arc put 1.2 out, in text 0.18 high, has it at 13.33 degrees
                // from its first ray.
                if (twoThirds)
                {
                    GeoPoint2 outer =
                        vertex
                        + new GeoVector2(Math.Cos(from + sweep * 2.0 / 3.0), Math.Sin(from + sweep * 2.0 / 3.0))
                            * radius;

                    if (made is DxfLineAngularDimension2 twoLines)
                    {
                        twoLines.ArcPoint = P3(outer);
                    }
                    else
                    {
                        ((DxfPoint3AngularDimension)made).ArcPoint = P3(outer);
                    }
                }

                if (lockedQuadrant.HasValue)
                {
                    made.TextPosition = P3(location);
                    made.UsingDefaultTextPosition = false;
                    // AutoCAD 2021 (01b:457, 03:188-189, 01:662-664): locking Quadrant always writes ACAD_DSTYLE_DIMANGULAR_EXTENSION.
                    made.XData = new[]
                    {
                        new DxfTypedValue(1001, "ACAD_DSTYLE_DIMANGULAR_EXTENSION"),
                        new DxfTypedValue(1070, "387"),
                        new DxfTypedValue(1070, "1"),
                    };
                }

                List<DxfEntity> drawn = PlacedByHand(
                    c,
                    style,
                    made,
                    WithTextAngle(style, made, laid, turned),
                    location,
                    TextHeight(c, style)
                );
                AngularDefinitionPoints(made, drawn);
                return drawn;
            }

            while (true)
            {
                string shown = text;
                GeoPoint2? lockedQuadrant = quadrant;
                double? turned = textAngle;
                CadPrompt ask =
                    back != null
                        ? CadPrompt.ForPoint(
                            CadTexts.Get("cmd.dimension.specify-angular-dimension-location"),
                            vertex,
                            new[] { "Radius", "Diameter", "Mtext", "Text", "text aNgle", "Undo" }
                        )
                    : fromDim
                        ? CadPrompt.ForPoint(
                            CadTexts.Get("cmd.dimension.specify-dimension-arc-line-location"),
                            vertex,
                            new[] { "Text" }
                        )
                    : CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.dimension.specify-dimension-arc-line-location"),
                            vertex,
                            DimAngularLocationKeywords
                        )
                        .Refusing(CadTexts.Get("error.dimension.invalid-point-input"));
                yield return ask.Previewing(
                    DimPreview(c, style, input => AngularMade(input.Point, shown, lockedQuadrant, turned, out _, out _))
                );

                if (c.Input.Is("Text") || (!fromDim && c.Input.Is("Mtext")))
                {
                    double sweep = AngularPromptMeasurement(c, first, second, tiedArc, vertex, points, quadrant);
                    yield return DimTextPrompt(c, style, sweep, angular: true);
                    ReadDimText(c, ref text);
                    textGiven = true;
                    continue;
                }

                if (back != null ? c.Input.Is("text aNgle") : !fromDim && c.Input.Is("Angle"))
                {
                    var askedAngle = new Ref<double?>();

                    foreach (
                        CadPrompt prompt in AskDimAngle(
                            c,
                            CadTexts.Get("cmd.dimension.specify-angle-of-dimension-text"),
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

                if (back == null && !fromDim && c.Input.Is("Quadrant"))
                {
                    // AutoCAD 2021 silently re-asks "Specify quadrant:" on invalid text or Enter until a point is given.
                    while (true)
                    {
                        yield return CadPrompt
                            .ForPoint(CadTexts.Get("cmd.dimension.specify-quadrant"), vertex)
                            .Refusing(string.Empty);

                        if (c.Input.IsPoint)
                        {
                            quadrant = c.Input.Point;
                            break;
                        }

                        if (c.Input.IsNone)
                        {
                            continue;
                        }

                        yield break;
                    }

                    continue;
                }

                if (back != null && (c.Input.Is("Radius") || c.Input.Is("Diameter")))
                {
                    back.Switch = c.Input.Is("Diameter") ? "Diameter" : "Radius";
                    back.Text = text;
                    back.TextAngle = textAngle;
                    yield break;
                }

                break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 placedAt = c.Input.Point;
            List<DxfEntity> picture = AngularMade(
                placedAt,
                text,
                quadrant,
                textAngle,
                out DxfDimension made,
                out string words
            );

            if (picture == null)
            {
                c.Write(CadTexts.Get("cmd.dimension.invalid-the-angle-measures-nothing"));
                yield break;
            }

            if (IsExplodedDim(c) && back == null && !fromDim)
            {
                if (!textGiven)
                {
                    yield return DimTextPrompt(c, style, made.Measurement, angular: true);
                    ReadDimText(c, ref text);
                }

                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.dimension.enter-text-location-or-press-enter"));

                if (c.Input.IsPoint)
                {
                    // AutoCAD 2021 keeps the sector chosen by placedAt (or Quadrant) and takes only the radius and
                    // text position from the text location point, drawing a whole arc when the text falls outside.
                    picture = AngularMade(c.Input.Point, text, quadrant ?? placedAt, textAngle, out made, out words);
                }
                else
                {
                    picture = AngularMade(placedAt, text, quadrant, textAngle, out made, out words);
                }

                if (picture == null)
                {
                    c.Write(CadTexts.Get("cmd.dimension.invalid-the-angle-measures-nothing"));
                    yield break;
                }
            }
            else if (!IsExplodedDim(c))
            {
                c.Write(CadTexts.Format("cmd.common.dimension-text", words));
            }

            string handle = AddedHandle(Place(c, style, TextHeight(c, style), made, picture));

            CadDimAssociation.Tie(
                c,
                handle,
                CadDimAssociation.Nest(
                    tiedArc != null
                        ? givenSide != null
                            ? CadDimAssociation.PolylineArcAngleEnds(givenSide.Polyline, givenSide.Marker)
                            : CadDimAssociation.WithViewport(CadDimAssociation.ArcEnds(tiedArc), throughVp)
                        : first != null
                            ? CadDimAssociation.WithViewport(
                                CadDimAssociation.TwoLines(
                                    first,
                                    second,
                                    secondSide?.Polyline,
                                    secondSide?.Marker ?? 0,
                                    givenSide?.Polyline,
                                    givenSide?.Marker ?? 0
                                ),
                                throughVp
                            )
                            : snapped,
                    inside
                )
            );
        }

        /// <summary>
        /// The angle an angular dimension measures, from where its arc is put: of two lines, the one of their four angles the
        /// point lies in, each ray taking the line that runs along it; of a vertex and two points, the angle between them or the
        /// one outside it. The rays and how far along each its object reaches are written into the arrays given.
        /// </summary>
        private static void AngularSector(
            DxfLine first,
            DxfLine second,
            GeoPoint2 vertex,
            GeoPoint2[] points,
            GeoPoint2 location,
            GeoVector2[] rays,
            double[] near,
            double[] far,
            out double from,
            out double sweep
        )
        {
            double towards = Math.Atan2(location.Y - vertex.Y, location.X - vertex.X);

            if (first != null)
            {
                // Of the four angles two lines make, the one the arc is put in.
                GeoVector2 u1 = Along(first);
                GeoVector2 u2 = Along(second);
                from = 0.0;
                sweep = 0.0;

                foreach (double s1 in new[] { 1.0, -1.0 })
                {
                    foreach (double s2 in new[] { 1.0, -1.0 })
                    {
                        Sector(u1 * s1, u2 * s2, out double a, out double b, out double turn);

                        if (CadGrips.Sweep(a, towards) <= turn)
                        {
                            from = a;
                            sweep = turn;
                            rays[0] = new GeoVector2(Math.Cos(a), Math.Sin(a));
                            rays[1] = new GeoVector2(Math.Cos(b), Math.Sin(b));
                        }
                    }
                }

                // Each ray takes the line that runs along it.
                for (int i = 0; i < 2; i++)
                {
                    DxfLine along =
                        Math.Abs(Cross(rays[i], Along(first))) <= Math.Abs(Cross(rays[i], Along(second)))
                            ? first
                            : second;
                    Reach(along, vertex, rays[i], out near[i], out far[i]);
                }
            }
            else
            {
                double a1 = Math.Atan2(points[0].Y - vertex.Y, points[0].X - vertex.X);
                double a2 = Math.Atan2(points[1].Y - vertex.Y, points[1].X - vertex.X);
                double turn = CadGrips.Sweep(a1, a2);

                // Two points along one ray from the vertex with the arc on it measure nothing, the arc a point of the ray, as
                // AutoCAD 2021 measures them; with the arc off the ray they measure the whole turn.
                if (OneRay(a1, a2) && OneRay(a1, towards))
                {
                    from = a1;
                    sweep = 0.0;
                    rays[0] = rays[1] = new GeoVector2(Math.Cos(a1), Math.Sin(a1));
                    near[0] = far[0] = (points[0] - vertex).Length;
                    near[1] = far[1] = (points[1] - vertex).Length;
                    return;
                }

                bool inside = CadGrips.Sweep(a1, towards) <= turn;
                from = inside ? a1 : a2;
                sweep = inside ? turn : 2.0 * Math.PI - turn;
                rays[0] = new GeoVector2(Math.Cos(from), Math.Sin(from));
                rays[1] = new GeoVector2(Math.Cos(from + sweep), Math.Sin(from + sweep));
                GeoPoint2 p0 = inside ? points[0] : points[1];
                GeoPoint2 p1 = inside ? points[1] : points[0];
                near[0] = far[0] = (p0 - vertex).Length;
                near[1] = far[1] = (p1 - vertex).Length;
            }
        }

        /// <summary>Whether two angles are of one ray, a thousandth of the default angle tolerance apart at most.</summary>
        private static bool OneRay(double a, double b)
        {
            double turn = CadGrips.Sweep(a, b);
            double least = Tolerance.Default.EqualAngleRad / 1000.0;
            return turn <= least || turn >= 2.0 * Math.PI - least;
        }

        private static bool TryAlong(DxfLine line, double equalPoint, out GeoVector2 unit)
        {
            var way = new GeoVector2(line.EndPoint.X - line.StartPoint.X, line.EndPoint.Y - line.StartPoint.Y);
            double length = way.Length;

            if (!(length > equalPoint) || double.IsInfinity(length))
            {
                unit = default;
                return false;
            }

            unit = way / length;
            return true;
        }

        private static GeoVector2 Along(DxfLine line) => TryAlong(line, 1E-12, out GeoVector2 unit) ? unit : default;

        private static double Cross(GeoVector2 a, GeoVector2 b) => a.X * b.Y - a.Y * b.X;

        /// <summary>
        /// A point brought onto a circle along the line from its center, as AutoCAD 2021 takes the points of the angle of a
        /// circle: (200, 25.2) on the circle of 25 about (200, 0) is (200, 25); the point at angle nought for the center itself.
        /// </summary>
        private static GeoPoint2 OnCircle(GeoPoint2 center, double radius, GeoPoint2 point)
        {
            GeoVector2 way = point - center;
            double far = way.Length;
            return far > 0.0 ? center + way * (radius / far) : center + new GeoVector2(radius, 0.0);
        }

        /// <summary>Where two lines, drawn on as far as needed, meet; false where they are parallel or zero-length within the tolerance.</summary>
        internal static bool Meet(DxfLine a, DxfLine b, Tolerance tolerance, out GeoPoint2 point)
        {
            point = default;

            if (
                !TryAlong(a, tolerance.EqualPoint, out GeoVector2 r)
                || !TryAlong(b, tolerance.EqualPoint, out GeoVector2 s)
            )
            {
                return false;
            }

            var p = new GeoPoint2(a.StartPoint.X, a.StartPoint.Y);
            var q = new GeoPoint2(b.StartPoint.X, b.StartPoint.Y);
            double d = Cross(r, s);

            if (!(Math.Abs(d) > tolerance.EqualVector))
            {
                return false;
            }

            double t = Cross(q - p, s) / d;
            point = p + r * t;
            return IsFinitePoint(P3(point));
        }

        /// <summary>The smaller angle between two ways, counter-clockwise from <paramref name="from"/> to <paramref name="to"/> angles.</summary>
        private static void Sector(GeoVector2 u, GeoVector2 v, out double from, out double to, out double sweep)
        {
            double a = Math.Atan2(u.Y, u.X);
            double b = Math.Atan2(v.Y, v.X);
            double turn = CadGrips.Sweep(a, b);

            if (turn <= Math.PI)
            {
                from = a;
                to = b;
                sweep = turn;
            }
            else
            {
                from = b;
                to = a;
                sweep = 2.0 * Math.PI - turn;
            }
        }

        /// <summary>How far along a ray from the vertex a line reaches, nearest and farthest, nought where it reaches back past the vertex.</summary>
        private static void Reach(DxfLine line, GeoPoint2 vertex, GeoVector2 ray, out double near, out double far)
        {
            double s = (line.StartPoint.X - vertex.X) * ray.X + (line.StartPoint.Y - vertex.Y) * ray.Y;
            double e = (line.EndPoint.X - vertex.X) * ray.X + (line.EndPoint.Y - vertex.Y) * ray.Y;
            near = Math.Max(0.0, Math.Min(s, e));
            far = Math.Max(0.0, Math.Max(s, e));
        }

        private static double Turned(double angle)
        {
            angle -= Math.Floor(angle / (2.0 * Math.PI)) * 2.0 * Math.PI;
            return angle >= 2.0 * Math.PI ? 0.0 : angle;
        }

        /// <summary>
        /// The variables a dimension to be made is drawn by, as AutoCAD 2021 draws a new one: the drawing's current ones (its
        /// header's), named as the style it is drawn in (see <see cref="NamedDimStyle"/>), the child style of its
        /// <paramref name="kind"/> where there is one (see <see cref="CadDimStyleEditor.KindData"/>), DIMSCALE the scale it is drawn by
        /// (see <see cref="Dimscale"/>); null where the drawing has no style. <c>Place</c> writes each other than the
        /// style's as an override: DIMASZ 5 typed over a style of 2.5 draws arrowheads 5 long and writes <c>1070 41, 1040 5</c>.
        /// Where <c>$DIMSTYLE</c> names no style of the drawing, the header is drawn by all the same, in the style fallen back
        /// on, each variable other than that style's written as an override.
        /// </summary>
        private static DxfDimStyleTableRecord DimStyle(CadCommandContext c, CadDimStyleKind? kind)
        {
            DxfDimStyleTableRecord style = NamedDimStyle(c);

            if (style == null)
            {
                return null;
            }

            DxfDimStyleTableRecord drawn = CadDimStyleEditor.KindData(c.Database, style, kind);
            double? annotation = AnnotationDimscale(c, drawn);
            drawn.Keep(DxfDimVariable.Named("Dimscale"), annotation ?? LeaderScale(c, drawn.Dimscale));

            if (annotation.HasValue)
            {
                DrawnAnnotative(drawn);
            }

            return drawn;
        }

        /// <summary>
        /// The current dimension style of the drawing (the one the header's <c>$DIMSTYLE</c> names), else Standard, else the
        /// first; null where it has none. A drawing of R12 is drawn in as any other: AutoCAD 2021 opens it and dimensions it.
        /// </summary>
        private static DxfDimStyleTableRecord NamedDimStyle(CadCommandContext c)
        {
            string name = null;

            try
            {
                name = c.Database.Dimstyle;
            }
            catch (Exception)
            {
                name = null;
            }

            DxfDimStyleTableRecord style =
                string.IsNullOrEmpty(name) || !c.Database.DimStyleTable.Has(name)
                    ? null
                    : c.Database.DimStyleTable[name];

            if (style == null && c.Database.DimStyleTable.Has("Standard"))
            {
                style = c.Database.DimStyleTable["Standard"];
            }

            if (style == null)
            {
                foreach (DxfDimStyleTableRecord any in c.Database.DimStyleTable)
                {
                    return any;
                }
            }

            return style;
        }

        /// <summary>
        /// AutoCAD 2021's projection cutoff at or below which a linear dimension treats the origins as having zero span along an
        /// axis (measured in accoreconsole: at most 1e-6 flips unconditionally across scales 1..1000).
        /// </summary>
        private const double LinearZeroProjection = 1E-6;

        /// <summary>
        /// The angle in the UCS a linear dimension (unfixed at <paramref name="baseAngle"/> = 0, or Rotated at
        /// <paramref name="baseAngle"/>) takes from where its line is put, as AutoCAD 2021 chooses it: in the frame turned by
        /// <paramref name="baseAngle"/>, it flips to <paramref name="baseAngle"/> + 90 degrees when the two origins have zero
        /// projection along <paramref name="baseAngle"/> (at most <paramref name="equal"/>) or when <paramref name="location"/>
        /// lies outside (or, when <paramref name="includeEdge"/> is true, on the edge of) their span along
        /// <paramref name="baseAngle"/> and strictly inside their span across it; otherwise it stays at
        /// <paramref name="baseAngle"/>.
        /// </summary>
        internal static double LinearAngle(
            GeoPoint2 p1,
            GeoPoint2 p2,
            GeoPoint2 location,
            double baseAngle = 0.0,
            double equal = LinearZeroProjection,
            bool includeEdge = true
        )
        {
            double cos = Math.Cos(baseAngle);
            double sin = Math.Sin(baseAngle);
            double u1 = p1.X * cos + p1.Y * sin;
            double u2 = p2.X * cos + p2.Y * sin;
            double v1 = -p1.X * sin + p1.Y * cos;
            double v2 = -p2.X * sin + p2.Y * cos;

            if (Math.Abs(u2 - u1) <= equal && Math.Abs(v2 - v1) > equal)
            {
                return baseAngle + Math.PI / 2.0;
            }

            if (Math.Abs(v2 - v1) <= equal)
            {
                return baseAngle;
            }

            double u = location.X * cos + location.Y * sin;
            double v = -location.X * sin + location.Y * cos;
            double uMin = Math.Min(u1, u2);
            double uMax = Math.Max(u1, u2);
            double vMin = Math.Min(v1, v2);
            double vMax = Math.Max(v1, v2);
            bool outsideU = includeEdge ? (u <= uMin || u >= uMax) : (u < uMin || u > uMax);
            bool insideV = v > vMin && v < vMax;
            return outsideU && insideV ? baseAngle + Math.PI / 2.0 : baseAngle;
        }

        /// <summary>
        /// Prompts for a dimension's text override with an already-formatted default value
        /// (<c>Enter dimension text &lt;100.0000&gt;:</c>).
        /// </summary>
        private static CadPrompt DimTextPrompt(string defaultText) =>
            CadPrompt
                .ForString(CadTexts.Get("cmd.dimension.enter-dimension-text"), defaultText)
                .AllowingSpaces()
                .KeepingWhitespaceOnly();

        /// <summary>
        /// Prompts for a dimension's text override, offering the measured value formatted as AutoCAD 2021 offers it
        /// (<c>Enter dimension text &lt;100.0000&gt;:</c>); after the Mtext option the words are edited in the MTEXT editor
        /// (<see cref="DimMTextPrompt"/>), after Text one typed line. Reuses <see cref="DxfDimFormat"/> with the style's
        /// DIMLUNIT/DIMDEC/DIMZIN/DIMLFAC or DIMAUNIT/DIMADEC/DIMZIN (omitting DIMPOST, DIMDSEP, DIMRND, DIMALT, MTEXT
        /// fraction stacking, and prefix or degree symbols, matching AutoCAD 2021).
        /// </summary>
        private static CadPrompt DimTextPrompt(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            double measured,
            bool angular = false
        )
        {
            string defaultText = DimTextDefault(c, style, measured, angular);
            return c.Input.Is("Mtext")
                ? DimMTextPrompt(c, style, CadTexts.Format("cmd.dimension.enter-dimension-text-2", defaultText))
                : DimTextPrompt(defaultText);
        }

        /// <summary>
        /// Asks a dimension's words in the MTEXT editor, as AutoCAD opens it for the Mtext option and for DIMEDIT New: the editor
        /// holds <c>&lt;&gt;</c>, the measurement, at the cursor (the middle of the view where there is none), in the style's
        /// text height and text style. A line typed at the prompt (a script, AutoLISP, a program) is the answer all the same;
        /// Enter keeps the measurement.
        /// </summary>
        /// <param name="c">The command's context.</param>
        /// <param name="style">The dimension style; null for the drawing's own text style and height.</param>
        /// <param name="message">The prompt, with the default it shows.</param>
        private static CadPrompt DimMTextPrompt(CadCommandContext c, DxfDimStyleTableRecord style, string message)
        {
            CadView view = c.Session.View;
            GeoPoint2 at = c.Session.Cursor
                ?? (view != null ? new GeoPoint2(view.CenterX, view.CenterY) : new GeoPoint2(0.0, 0.0));
            double height =
                style != null ? WordsHeight(style, TextHeight(c, style), DrawnScale(c, style)) : c.Database.Dimtxt;
            var edit = new CadInPlaceEdit(
                CadInPlaceKind.MText,
                null,
                "<>",
                at,
                height,
                0.0,
                0.0,
                style?.Dimtxsty?.Name ?? "Standard",
                1
            );
            return CadPrompt.ForInPlaceEdit(message, edit).KeepingWhitespaceOnly();
        }

        /// <summary>Prompts for a dimension's text angle (<c>Specify angle of dimension text:</c>).</summary>
        private static CadPrompt DimTextAnglePrompt() =>
            CadPrompt.ForAngle(CadTexts.Get("cmd.dimension.specify-angle-of-dimension-text"));

        /// <summary>
        /// Asks a dimension angle prompt (text angle or rotated dimension-line angle), refusing non-numeric text with
        /// <c>"Invalid Input."</c> and looping, matching AutoCAD 2021.
        /// </summary>
        private static IEnumerable<CadPrompt> AskDimAngle(
            CadCommandContext c,
            string message,
            string defaultValue,
            Ref<double?> result
        )
        {
            while (true)
            {
                yield return CadPrompt.ForAngle(message, null, null, defaultValue).AcceptingText();

                if (c.Input.Kind == CadInputKind.Text)
                {
                    c.Write(CadTexts.Get("cmd.dimension.invalid-input"));
                    continue;
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    result.Value = c.Input.Number;
                }

                yield break;
            }
        }

        /// <summary>Reads the answer to <see cref="DimTextAnglePrompt"/> into <paramref name="textAngle"/>.</summary>
        private static void ReadDimTextAngle(CadCommandContext c, ref double? textAngle)
        {
            if (c.Input.Kind == CadInputKind.Number)
            {
                textAngle = TextAngle(c, c.Input.Number);
            }
        }

        /// <summary>
        /// Reads the answer to <see cref="DimTextPrompt(string)"/>: typed text becomes the override, while Enter restores the
        /// associative measurement (empty override), matching AutoCAD 2021.
        /// </summary>
        private static void ReadDimText(CadCommandContext c, ref string text)
        {
            if (c.Input.Kind == CadInputKind.Text)
            {
                text = c.Input.Text;
            }
            else if (c.Input.IsNone)
            {
                text = null;
            }
        }

        /// <summary>
        /// Formats a dimension measurement for the <c>Enter dimension text &lt;...&gt;:</c> prompt default as
        /// AutoCAD 2021 formats it, reusing the dimension's own formatter (<see cref="DxfDimFormat"/>): lengths by
        /// DIMLFAC (<see cref="DxfDimFormat.ScaleLength"/>), DIMLUNIT (6 as decimal), DIMDEC and DIMZIN without
        /// DIMPOST/DIMDSEP/DIMRND/DIMALT or MTEXT fraction stacking; angles by DIMAUNIT, DIMADEC (DIMDEC at -1) and
        /// DIMZIN (with <c>d</c> in DMS and no degree sign in decimal degrees, matching AutoCAD 2021).
        /// </summary>
        private static string DimTextDefault(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            double measured,
            bool angular
        )
        {
            int dimzin = style.Dimzin;

            if (angular)
            {
                int mode = style.Dimaunit >= 0 && style.Dimaunit <= 3 ? style.Dimaunit : 0;
                int places = Math.Max(0, Math.Min(8, style.Dimadec < 0 ? style.Dimdec : style.Dimadec));
                int azin = ((dimzin & 4) != 0 ? 1 : 0) | ((dimzin & 8) != 0 ? 2 : 0);
                string formatted = DxfDimFormat.Angle(Math.Abs(measured), mode, places, azin, '.');
                return mode == 1 ? formatted.Replace("\u00B0", "d") : formatted.Replace("\u00B0", string.Empty);
            }

            double scaled = DxfDimFormat.ScaleLength(Math.Abs(measured), style.Dimlfac, !c.Space.IsModel);
            int units = style.Dimlunit >= 1 && style.Dimlunit <= 5 ? style.Dimlunit : 2;
            int decimals = Math.Max(0, Math.Min(8, style.Dimdec));
            return DxfDimFormat.Length(scaled, units, decimals, dimzin, '.', 2, 1.0);
        }

        /// <summary>
        /// The world angle and measured length of a linear (or aligned) dimension from its two origins, placement point
        /// (null before placement when no cursor is available, falling back to the origins' midpoint), and
        /// Horizontal/Vertical/Rotated constraint. Shared by <see cref="LinearMade"/> and
        /// <see cref="LinearPromptMeasurement"/> so the prompt and picture never drift.
        /// </summary>
        private static double LinearDimensionAngle(
            CadCommandContext c,
            bool aligned,
            GeoPoint2 p1,
            GeoPoint2 p2,
            GeoPoint2? location,
            double? fixedAngle,
            bool rotated,
            out double measured
        )
        {
            double zeroProjection = Math.Min(c.Session.Tolerance.EqualPoint, LinearZeroProjection);
            double angle;

            if (aligned)
            {
                angle = Math.Atan2(p2.Y - p1.Y, p2.X - p1.X);
            }
            else
            {
                CadUcs ucs = c.Session.Ucs;
                double ucsAngle =
                    fixedAngle.HasValue && !rotated
                        ? fixedAngle.Value
                        : LinearAngle(
                            ucs.ToUcs(p1),
                            ucs.ToUcs(p2),
                            ucs.ToUcs(location ?? new GeoPoint2((p1.X + p2.X) / 2.0, (p1.Y + p2.Y) / 2.0)),
                            fixedAngle ?? 0.0,
                            zeroProjection
                        );
                angle = Turned(ucs.AngleToWorld(ucsAngle));
            }

            measured = Math.Abs((p2 - p1).X * Math.Cos(angle) + (p2 - p1).Y * Math.Sin(angle));

            if (!aligned && measured <= zeroProjection)
            {
                measured = 0.0;
            }

            return angle;
        }

        /// <summary>
        /// The length offered at DIMLINEAR, DIMALIGNED or DIM's <c>Enter dimension text</c> prompt before placement.
        /// </summary>
        private static double LinearPromptMeasurement(
            CadCommandContext c,
            bool aligned,
            GeoPoint2 p1,
            GeoPoint2 p2,
            double? fixedAngle,
            bool rotated,
            DxfCircle pickedCircle
        )
        {
            if (pickedCircle != null)
            {
                return 2.0 * pickedCircle.Radius;
            }

            LinearDimensionAngle(c, aligned, p1, p2, c.Session.Cursor, fixedAngle, rotated, out double measured);
            return measured;
        }

        /// <summary>
        /// The angle (in radians) offered at DIMANGULAR or DIM's <c>Enter dimension text</c> prompt before placement.
        /// </summary>
        private static double AngularPromptMeasurement(
            CadCommandContext c,
            DxfLine first,
            DxfLine second,
            DxfArc tiedArc,
            GeoPoint2 vertex,
            GeoPoint2[] points,
            GeoPoint2? quadrant = null
        )
        {
            GeoPoint2? toward = quadrant ?? c.Session.Cursor;

            if (toward.HasValue && (toward.Value - vertex).Length > c.Session.Tolerance.EqualPoint)
            {
                AngularSector(
                    first,
                    second,
                    vertex,
                    points,
                    toward.Value,
                    new GeoVector2[2],
                    new double[2],
                    new double[2],
                    out _,
                    out double cursorSweep
                );
                return cursorSweep;
            }

            if (tiedArc != null)
            {
                return CadGrips.Sweep(tiedArc.StartAngle, tiedArc.EndAngle);
            }

            if (first != null)
            {
                GeoVector2 u1 = Along(first);
                GeoVector2 u2 = Along(second);
                double dot = Math.Abs(u1.X * u2.X + u1.Y * u2.Y);
                return Math.Acos(Math.Max(0.0, Math.Min(1.0, dot)));
            }

            double a1 = Math.Atan2(points[0].Y - vertex.Y, points[0].X - vertex.X);
            double a2 = Math.Atan2(points[1].Y - vertex.Y, points[1].X - vertex.X);
            double sweep = CadGrips.Sweep(a1, a2);
            return sweep > Math.PI ? 2.0 * Math.PI - sweep : sweep;
        }

        /// <summary>The words a dimension shows: the measurement as the style writes it, put in the place of a &lt;&gt; of text typed.</summary>
        private static string Words(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            DxfDimension dimension,
            double measured,
            string typed,
            string prefix
        ) => FormatDimensionWords(dimension, measured, typed, prefix, style, !c.Space.IsModel);

        /// <summary>The words a dimension shows in model space (used by style sample previews).</summary>
        private static string Words(
            DxfDimStyleTableRecord style,
            DxfDimension dimension,
            double measured,
            string typed,
            string prefix
        ) => FormatDimensionWords(dimension, measured, typed, prefix, style);

        /// <summary>
        /// The default kind prefix AutoCAD 2021 places on a dimension's formatted measurement (<c>"R"</c> on a radius or
        /// jogged radius, <c>"\u2205"</c> (<c>∅</c>) on a diameter, <c>null</c> on every other kind).
        /// </summary>
        internal static string DimensionPrefix(DxfDimension dimension) =>
            dimension is DxfDiametricDimension ? "\u2205"
            : dimension is DxfRadialDimension || dimension is DxfRadialDimensionLarge ? "R"
            : null;

        /// <summary>
        /// Formats a dimension's displayed text via GeometryHelper's
        /// <see cref="DxfDimFormat.Text(string, double, bool, bool, Func{string, object}, string)"/>, reading either
        /// <paramref name="style"/> (for creation before the dimension is in a drawing) or <paramref name="dimension"/>'s
        /// own overrides and style. Passing <paramref name="prefix"/> to it places the prefix after any leading
        /// <c>\A1;</c>/<c>\A2;</c> tolerance alignment code, applies it to alternate units when <c>DIMALT</c> is on,
        /// and suppresses it whenever <c>DIMPOST</c>/<c>DIMAPOST</c> carries its placeholder (<c>&lt;&gt;</c>/<c>[]</c>).
        /// </summary>
        internal static string FormatDimensionWords(
            DxfDimension dimension,
            double measured,
            string typed,
            string prefix,
            DxfDimStyleTableRecord style = null,
            bool? inPaperSpace = null
        )
        {
            if (typed == " ")
            {
                return string.Empty;
            }

            bool angular = dimension is DxfPoint3AngularDimension || dimension is DxfLineAngularDimension2;
            string kindPrefix = string.IsNullOrEmpty(prefix) ? null : prefix;

            try
            {
                if (double.IsNaN(measured) || double.IsInfinity(measured))
                {
                    throw new ArgumentOutOfRangeException(nameof(measured));
                }

                DxfDimension source = dimension;

                if (style != null)
                {
                    dimension.DimensionStyleName = style.Name;

                    // A dimension in no drawing yet reads AutoCAD's own variables, not its style's: the measurement is written by a
                    // copy given the style's variables as its own, as the dimension reads them once it is in the drawing.
                    var probe = (DxfDimension)dimension.Clone();
                    probe.SetDimstyleData(style);
                    source = probe;
                }

                bool paperSpace = inPaperSpace
                    ?? (
                        dimension.Owner is DxfBlockTableRecord owner
                        && owner.IsLayout
                        && !string.Equals(owner.Name, "*Model_Space", StringComparison.OrdinalIgnoreCase)
                    );
                return DxfDimFormat.Text(
                    typed,
                    measured,
                    angular,
                    paperSpace,
                    name => source.Get(DxfDimVariable.Named(name)),
                    kindPrefix
                );
            }
            catch (Exception ex)
                when (ex is ArgumentException || ex is InvalidOperationException || ex is FormatException)
            {
                double fallback = angular ? measured * 180.0 / Math.PI : measured;
                string number = (kindPrefix ?? string.Empty) + fallback.ToString("0.##", CultureInfo.InvariantCulture);

                if (string.IsNullOrEmpty(typed))
                {
                    return number;
                }

                int at = typed.IndexOf("<>", StringComparison.Ordinal);
                return at < 0 ? typed : typed.Substring(0, at) + number + typed.Substring(at + 2);
            }
        }

        // The words of a dimension parted at the first \X, whatever stands before it: AutoCAD 2021 parts "a\\Xb" too, into
        // "a\" and "b", and prints a second \X as it is typed.
        private static bool TrySplitDimensionX(string words, out string above, out string below)
        {
            int at = words == null ? -1 : words.IndexOf("\\X", StringComparison.Ordinal);
            above = at < 0 ? words : words.Substring(0, at);
            below = at < 0 ? null : words.Substring(at + 2);
            return at >= 0;
        }

        // Words parted at \X as two paragraphs of one text, for the pictures that stand both parts in one place.
        private static string PartedAtX(string words) =>
            TrySplitDimensionX(words, out string above, out string below) ? above + "\\P" + below : words;

        // Whether words begin with an alignment code, \A0; to \A2;.
        private static bool HasAlignmentCode(string words) =>
            words.Length >= 4 && words.StartsWith("\\A", StringComparison.Ordinal) && words[3] == ';';

        /// <summary>
        /// The picture of a linear dimension: the extension lines (each left out where DIMSE1 or DIMSE2 says), the dimension
        /// line (each half left out where DIMSD1 or DIMSD2 says, run on by DIMDLE past ticks), two arrowheads of the style and
        /// the words, placed as AutoCAD places them from the style's variables (see <see cref="LinearLayout"/>).
        /// </summary>
        /// <remarks>
        /// <paramref name="placed"/> is the text's point of words put somewhere by hand (DIMTEDIT), which the words stand by as
        /// the style's DIMTMOVE says (see <see cref="PlaceMoved"/>); they are not moved outside. <paramref name="jog"/> is the
        /// point of a jog of DIMJOGLINE on the line, drawn <paramref name="jogHeight"/> high. <paramref name="turned"/> is the
        /// angle the words were turned to (DIMLINEAR's Angle, DIMEDIT Rotate), in radians from the x axis; null for none.
        /// <paramref name="seenFromBelow"/> says the dimension's normal points down, which changes the side words over an
        /// extension line take.
        /// </remarks>
        internal static List<DxfEntity> Linear(
            DxfDimStyleTableRecord style,
            double dimscale,
            double textHeight,
            GeoPoint2 p1,
            GeoPoint2 p2,
            GeoPoint2 q1,
            GeoPoint2 q2,
            string words,
            GeoPoint2? placed = null,
            GeoPoint2? jog = null,
            double jogHeight = 0.0,
            double? turned = null,
            bool flipFirst = false,
            bool flipSecond = false,
            double? lineAngle = null,
            bool seenFromBelow = false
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
                out double beyond
            );
            var picture = new List<DxfEntity>();
            double span = (q2 - q1).Length;
            GeoVector2 along =
                span > 1E-12 ? (q2 - q1) / span
                : lineAngle.HasValue ? new GeoVector2(Math.Cos(lineAngle.Value), Math.Sin(lineAngle.Value))
                : new GeoVector2(1.0, 0.0);
            double angle = Math.Atan2(along.Y, along.X);

            // The words read from the left or from below, as AutoCAD turns them.
            if (angle > Math.PI / 2.0 + UprightSlack || angle <= -Math.PI / 2.0 + UprightSlack)
            {
                angle += Math.PI;
            }

            bool suppressedWords = string.IsNullOrEmpty(words);
            string aboveWords = null;
            string belowWords = null;
            bool splitX = !suppressedWords && TrySplitDimensionX(words, out aboveWords, out belowWords);

            // Words turned to an angle of their own are one text of two lines, "a\Pb", as AutoCAD 2021 writes them.
            if (splitX && turned.HasValue)
            {
                words = aboveWords + "\\P" + belowWords;
                splitX = false;
            }

            // The words of a tolerance or of limits begin with the alignment code of DIMTOLJ; AutoCAD 2021 writes it before
            // the second line too.
            if (splitX && HasAlignmentCode(aboveWords) && !HasAlignmentCode(belowWords))
            {
                belowWords = aboveWords.Substring(0, 4) + belowWords;
            }

            double textDrawHeight = height;
            double aboveHeight = height;
            double belowHeight = height;
            double width;

            if (suppressedWords)
            {
                width = 0.0;
            }
            else if (splitX)
            {
                width = PartedWidth(style, aboveWords, belowWords, textDrawHeight, out aboveHeight, out belowHeight);

                // The two lines are laid out as one block, one over the other with the gap each side of the line between them:
                // AutoCAD 2021 clears, breaks and boxes by the height of the block.
                height = aboveHeight + belowHeight + 2.0 * Math.Abs(gap);
            }
            else
            {
                // The words laid out as high as the font measures them, past the height their text is written with.
                width = WordsWidth(style, words, textDrawHeight, out height);
            }

            DxfEntity text = suppressedWords
                ? null
                : Words(style, default, angle, textDrawHeight, splitX ? aboveWords : words, scale);

            // Level words put past an extension line take the dimension line with them, to run through the start of their landing.
            if (
                placed.HasValue
                && !suppressedWords
                && TryLanding(style, placed.Value, q1, q2, along, width, gap, arrow, turned, out Landing standing)
            )
            {
                var across = new GeoVector2(-along.Y, along.X);
                GeoVector2 shift = across * Dot(standing.Bend - q1, across);
                q1 += shift;
                q2 += shift;
            }

            LinearLayout layout = LayOut(
                style,
                p1,
                p2,
                q1,
                q2,
                along,
                angle,
                width,
                height,
                gap,
                arrow,
                beyond,
                placed,
                turned,
                splitX,
                seenFromBelow
            );

            if (suppressedWords)
            {
                layout.Break = 0.0;
            }

            if (layout.Slide != 0.0)
            {
                // Turned words put past an end under DIMTMOVE 0: the dimension line, its extension lines and what stands on it move
                // out along its normal and the words stay (see PlaceMoved).
                var slide = new GeoVector2(-along.Y, along.X) * layout.Slide;
                q1 += slide;
                q2 += slide;
                layout.Middle += slide;

                for (int i = 0; i < layout.Outside.Count; i++)
                {
                    layout.Outside[i] = new KeyValuePair<GeoPoint2, GeoPoint2>(
                        layout.Outside[i].Key + slide,
                        layout.Outside[i].Value + slide
                    );
                }
            }

            bool[] suppressed = { style.Dimse1, style.Dimse2 };
            int side = 0;

            // A point on the dimension line has its extension line too, from DIMEXO to DIMEXE past it, as AutoCAD 2021 draws it:
            // square to the line, up for a level line and to the left for an upright one, whichever way the line was given and
            // wherever the other point stands; under DIMFXLON each starts DIMFXL short of the dimension line (see ExtensionStart).
            double half = Math.Atan2(along.Y, along.X);
            half += half < -Tolerance.Default.EqualVector ? Math.PI : 0.0;
            half -= half > Math.PI - Tolerance.Default.EqualVector ? Math.PI : 0.0;
            var onLineWay = new GeoVector2(-Math.Sin(half), Math.Cos(half));

            foreach (
                KeyValuePair<GeoPoint2, GeoPoint2> pair in new[]
                {
                    new KeyValuePair<GeoPoint2, GeoPoint2>(p1, q1),
                    new KeyValuePair<GeoPoint2, GeoPoint2>(p2, q2),
                }
            )
            {
                GeoVector2 up = pair.Value - pair.Key;
                double length = up.Length;

                double longer = layout.OverExtension == side + 1 ? layout.Longer : 0.0;
                double start = ExtensionStart(style, scale, offset, length);

                // Under DIMFXLON a line run on to the words over it (DIMJUST 3 and 4) keeps DIMFXL short of its new end, as
                // AutoCAD 2021 draws it: with DIMFXL 1 and DIMEXE 1.25 it is 2.25 long however far it runs.
                if (style.DimfxlenOn && longer > 0.0)
                {
                    start = Math.Max(start, length + longer - style.Dimfxlen * scale);
                }

                if (length + beyond > start - longer && !suppressed[side])
                {
                    GeoVector2 unit = length > Tolerance.Default.EqualPoint ? up / length : onLineWay;
                    picture.Add(
                        Tag(
                            Lined(
                                new DxfLine(P3(pair.Key + unit * start), P3(pair.Value + unit * (beyond + longer))),
                                style.Dimclre,
                                style.Dimlwe,
                                side == 0 ? style.Dimltex1 : style.Dimltex2
                            ),
                            side == 0 ? CadStylePart.ExtensionLine1 : CadStylePart.ExtensionLine2
                        )
                    );
                }

                side++;
            }

            // The line between the extension lines, drawn where the arrowheads stand inside or DIMTOFL says, broken about words
            // centred on it and at a jog; and outside, the short lines the arrowheads stand on and the line run on to words there.
            var segments = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();

            // With its arrowheads left out by DIMSOXD and one half suppressed, the line stays whole, the words on it or not
            // (AutoCAD 2021: "8" on a line of 8 under DIMTIX and DIMSD1).
            bool wholeLine = layout.ArrowsSuppressed && style.Dimsd1 != style.Dimsd2;

            if (wholeLine)
            {
                segments.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(q1, q2));
            }
            else if (layout.SuppressedSpanLine.HasValue)
            {
                segments.Add(layout.SuppressedSpanLine.Value);
            }
            else if (
                layout.ArrowsInside
                || (style.Dimtofl && !(style.Dimsd1 || style.Dimsd2))
                || (
                    style.Dimtofl
                    && style.Dimsd1 != style.Dimsd2
                    && !suppressedWords
                    && layout.Break <= 0.0
                    && layout.OverExtension == 0
                    && Between(layout.At, q1, along, span)
                )
            )
            {
                GeoPoint2? splitFirst = null;
                GeoPoint2? splitSecond = null;

                if (style.Dimsd1 != style.Dimsd2)
                {
                    if (layout.Break > 0.0)
                    {
                        splitFirst = layout.Middle;
                        splitSecond = layout.Middle;
                    }
                    else if (layout.OverExtension == 0)
                    {
                        GeoPoint2 textFoot = Foot(layout.At, q1, along, 0.0);
                        double tText = Dot(textFoot - q1, along);

                        if (tText >= -1E-9 && tText <= span + 1E-9)
                        {
                            double under = Parallel(layout.Angle, angle)
                                ? width / 2.0 + gap
                                : Reach(width, height, gap, layout.Angle - angle) / 2.0;
                            splitFirst = textFoot + along * under;
                            splitSecond = textFoot - along * under;
                        }
                    }
                }

                bool hasTicks = Ticked(style);
                bool extendFirst =
                    !hasTicks
                    || !layout.Outside.Exists(s => (s.Key - q1).Length <= 1E-9 || (s.Value - q1).Length <= 1E-9);
                bool extendSecond =
                    !hasTicks
                    || !layout.Outside.Exists(s => (s.Key - q2).Length <= 1E-9 || (s.Value - q2).Length <= 1E-9);

                DimensionLine(
                    segments,
                    style,
                    q1,
                    q2,
                    along,
                    scale,
                    layout.ArrowsInside ? arrow : 0.0,
                    splitFirst,
                    splitSecond,
                    extendFirst,
                    extendSecond
                );

                if (layout.Doubled)
                {
                    segments.AddRange(new List<KeyValuePair<GeoPoint2, GeoPoint2>>(segments));
                }
            }

            if (!wholeLine && !suppressedWords && layout.Break > 0.0)
            {
                segments = Broken(segments, layout.Middle, along, layout.Break);
            }

            int jogFrom = segments.Count;
            int jogTo = segments.Count;

            double? jogged =
                jog.HasValue && jogHeight > 0.0
                    ? JogPlace(
                        layout,
                        jog.Value,
                        q1,
                        q2,
                        along,
                        Room(style, 0, arrow),
                        Room(style, 1, arrow),
                        jogHeight
                    )
                    : null;

            if (jogged.HasValue)
            {
                GeoPoint2 at = q1 + along * jogged.Value;
                segments = Broken(segments, at, along, jogHeight / 2.0);
                // A jog beside the words or at an end leaves no piece of no length there.
                segments.RemoveAll(l => (l.Value - l.Key).Length <= NearZero);
                jogFrom = segments.Count;
                var square = new GeoVector2(-along.Y, along.X);

                // AutoCAD 2021's jog: a jog 3.75 high about x = 25 runs 23.125, 24.375 up 1.875, 25.625 down 1.875, 26.875.
                GeoPoint2[] zigzag =
                {
                    at - along * (jogHeight / 2.0),
                    at - along * (jogHeight / 6.0) + square * (jogHeight / 2.0),
                    at + along * (jogHeight / 6.0) - square * (jogHeight / 2.0),
                    at + along * (jogHeight / 2.0),
                };

                for (int i = 0; i + 1 < zigzag.Length; i++)
                {
                    segments.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(zigzag[i], zigzag[i + 1]));
                }

                jogTo = segments.Count;
            }

            // The pieces of a half suppressed are final: no line of them is joined to a short line outside below.
            bool pieced = false;

            if (!suppressedWords && !flipFirst && !flipSecond && jogHeight <= 0.0 && !turned.HasValue)
            {
                if (SuppressedPieces(style, layout, q1, q2, along, width, gap, arrow) is var pieces && pieces != null)
                {
                    segments = pieces;
                    pieced = true;
                }
            }

            // An arrowhead flipped (Flip Arrow of the grip menu, groups 74 and 75) stands on the other side of its extension line,
            // as AutoCAD 2021 draws it (probed in its console on dimensions of 100, 12, 1 and 0.3 with DIMASZ 0.18): from inside,
            // outside with a line an arrowhead long beyond it, the dimension line drawn from its tip to where it would have
            // begun; from outside, inside with a line an arrowhead long on inward from its back, the short line it stood on
            // taken away, or where the line is run on to words there, drawn from the tip to it. Ticks and the arrowheads that
            // take no room stay.
            bool[] flips = { flipFirst, flipSecond };
            DxfDimArrowFlag[] ends = { DxfDimArrowFlag.FirstArrow, DxfDimArrowFlag.SecondArrow };
            var inside = new[] { layout.ArrowsInside, layout.ArrowsInside };

            for (int end = 0; end < 2 && !layout.ArrowsSuppressed; end++)
            {
                if (
                    (end == 0 && style.Dimsd1)
                    || (end == 1 && style.Dimsd2)
                    || !flips[end]
                    || HasTicks(style)
                    || CadArrowheads.TakesNoRoom(ArrowOf(style, ends[end]))
                )
                {
                    continue;
                }

                GeoPoint2 tip = end == 0 ? q1 : q2;
                GeoVector2 outward = end == 0 ? -along : along;
                inside[end] = !layout.ArrowsInside;

                if (layout.ArrowsInside)
                {
                    segments.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(tip, tip - outward * arrow));
                    layout.Outside.Add(
                        new KeyValuePair<GeoPoint2, GeoPoint2>(tip + outward * arrow, tip + outward * (2.0 * arrow))
                    );
                    continue;
                }

                GeoPoint2 stood = tip + outward * arrow;

                if (layout.Tailed[end])
                {
                    layout.Outside.RemoveAll(s =>
                        (s.Key - stood).Length <= 1E-9 && (s.Value - (tip + outward * (2.0 * arrow))).Length <= 1E-9
                    );
                }
                else if (layout.Outside.Exists(s => (s.Key - stood).Length <= 1E-9))
                {
                    segments.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(tip, stood));
                }

                layout.Outside.Add(
                    new KeyValuePair<GeoPoint2, GeoPoint2>(tip - outward * arrow, tip - outward * (2.0 * arrow))
                );
            }

            foreach (KeyValuePair<GeoPoint2, GeoPoint2> segment in layout.Outside)
            {
                segments.Add(segment);
            }

            // A line run on to words put past an arrowhead outside begins at the back of that head, one line with the short
            // line it stands on, as AutoCAD 2021 draws it after DIMTEDIT.
            for (int end = 0; end < 2 && placed.HasValue && !pieced; end++)
            {
                GeoPoint2 tip = end == 0 ? q1 : q2;
                GeoVector2 outward = end == 0 ? -along : along;
                // The short line of a head that takes no room starts at the extension line itself.
                GeoPoint2 back = CadArrowheads.TakesNoRoom(ArrowOf(style, ends[end])) ? tip : tip + outward * arrow;
                int tail = segments.FindIndex(s =>
                    (s.Key - back).Length <= 1E-9 && (s.Value - (back + outward * arrow)).Length <= 1E-9
                );
                // The run line may be drawn from the words to the arrowhead: it is turned to start at the tip.
                for (int i = 0; i < segments.Count && layout.Put.HasValue; i++)
                {
                    if ((segments[i].Value - tip).Length <= 1E-9 && Dot(segments[i].Key - tip, outward) > 1E-9)
                    {
                        segments[i] = new KeyValuePair<GeoPoint2, GeoPoint2>(segments[i].Value, segments[i].Key);
                    }
                }

                int run = segments.FindIndex(s =>
                    (s.Key - tip).Length <= 1E-9 && Dot(s.Value - back, outward) > arrow + 1E-9
                );

                // One that reaches no further than the short line is that line: words just past a dimension too short for its
                // arrowheads stand 2 of them, the gap and half their width out.
                int within = segments.FindIndex(s =>
                    (s.Key - tip).Length <= 1E-9
                    && Dot(s.Value - tip, outward) > 1E-9
                    && Dot(s.Value - back, outward) <= arrow + 1E-9
                    && Math.Abs(Cross(s.Value - tip, along)) <= 1E-9
                );

                if (layout.Tailed[end] && tail >= 0 && within >= 0 && tail != within && layout.Put.HasValue)
                {
                    segments.RemoveAt(within);
                    jogFrom -= within < jogFrom ? 1 : 0;
                    jogTo -= within < jogTo ? 1 : 0;
                }
                else if (layout.Tailed[end] && tail >= 0 && run >= 0 && tail != run)
                {
                    segments[run] = new KeyValuePair<GeoPoint2, GeoPoint2>(back, segments[run].Value);
                    segments.RemoveAt(tail);
                    jogFrom -= tail < jogFrom ? 1 : 0;
                    jogTo -= tail < jogTo ? 1 : 0;
                }
            }

            for (int i = 0; i < segments.Count; i++)
            {
                KeyValuePair<GeoPoint2, GeoPoint2> segment = segments[i];

                if (span <= 1E-12 && (segment.Value - segment.Key).Length <= 1E-12)
                {
                    continue;
                }

                picture.Add(
                    Tag(
                        Lined(
                            new DxfLine(P3(segment.Key), P3(segment.Value)),
                            style.Dimclrd,
                            style.Dimlwd,
                            style.Dimltype
                        ),
                        i >= jogFrom && i < jogTo
                            ? new[] { CadStylePart.Jog }
                            : LineParts(segment.Key, segment.Value, q1, along, (q2 - q1).Length)
                    )
                );
            }

            if (!layout.ArrowsSuppressed)
            {
                if (!style.Dimsd1)
                {
                    AddArrow(picture, style, DxfDimArrowFlag.FirstArrow, q1, inside[0] ? -along : along, arrow);
                }

                if (!style.Dimsd2)
                {
                    AddArrow(picture, style, DxfDimArrowFlag.SecondArrow, q2, inside[1] ? along : -along, arrow);
                }
            }

            if (!suppressedWords)
            {
                var mtext = (DxfMText)text;

                if (layout.Angle != angle)
                {
                    mtext.Rotation = layout.Angle < 0.0 ? layout.Angle + 2.0 * Math.PI : layout.Angle;
                }

                if (splitX)
                {
                    var textUp = new GeoVector2(-Math.Sin(layout.Angle), Math.Cos(layout.Angle));
                    double step = Math.Abs(gap);
                    // The point of the words is the middle between the two lines (the words are not lifted off the line, see
                    // LayOut). Words at the end of a leader start at its end, each line on its own.
                    GeoVector2 Aligned(string line)
                    {
                        if (!layout.LeaderWay.HasValue)
                        {
                            return new GeoVector2(0.0, 0.0);
                        }

                        double own = string.IsNullOrEmpty(line) ? 0.0 : WordsWidth(style, line, textDrawHeight, out _);
                        return layout.LeaderWay.Value * ((own - width) / 2.0);
                    }

                    GeoPoint2 center = layout.At;
                    mtext.Location = P3(center + Aligned(aboveWords) + textUp * (step + aboveHeight / 2.0));
                    picture.Add(mtext);

                    var belowText = (DxfMText)Words(
                        style,
                        center + Aligned(belowWords) - textUp * (step + belowHeight / 2.0),
                        layout.Angle,
                        textDrawHeight,
                        belowWords,
                        scale
                    );
                    picture.Add(belowText);
                }
                else
                {
                    mtext.Location = P3(layout.At);
                    picture.Add(text);
                }
                if (layout.Start.HasValue)
                {
                    WordsStarts.Add(mtext, new StrongBox<GeoPoint3>(P3(layout.Start.Value)));
                }
                else if (splitX)
                {
                    // Two lines are recorded (group 11) by the point between them, not by the middle of the first.
                    WordsStarts.Add(mtext, new StrongBox<GeoPoint3>(P3(layout.At)));
                }

                // The box round two lines is round them as they stand, whose lines need not be as high as each other.
                var rise = new GeoVector2(-Math.Sin(mtext.Rotation), Math.Cos(mtext.Rotation));
                GeoPoint2 boxed = splitX ? layout.At + rise * ((aboveHeight - belowHeight) / 2.0) : layout.At;
                AddFrame(picture, style, boxed, mtext.Rotation, width, height, gap);
            }

            picture.Add(Definition(p1));
            picture.Add(Definition(p2));
            picture.Add(Definition(q2));
            return picture;
        }

        /// <summary>
        /// Where along the line from its first end the jog of DIMJOGLINE is drawn, as AutoCAD 2021 places it: at the foot of
        /// its point, kept clear of the arrowheads and of words that break the line, beside them (after them for a point past
        /// their gap), or on the other side where only that has the room. A line 40 long with a jog 3.75 high has
        /// it from 4.375 to 35.625.
        /// Null for none: where there is no room; where words put by hand turned the arrowheads out; on an unbroken line with
        /// the point nearer the far end than an arrowhead and half the jog (the near end for words past the first one); and
        /// with words past the second end for a point past it.
        /// </summary>
        private static double? JogPlace(
            LinearLayout layout,
            GeoPoint2 point,
            GeoPoint2 q1,
            GeoPoint2 q2,
            GeoVector2 along,
            double firstArrow,
            double secondArrow,
            double height
        )
        {
            double length = Dot(q2 - q1, along);
            double low = firstArrow + height / 2.0;
            double high = length - secondArrow - height / 2.0;
            double foot = Dot(point - q1, along);
            bool broken = layout.Break > 0.0;
            bool before = layout.Put < 0.0;

            if (
                layout.TurnedOut
                || high < low - NearZero
                || !broken && (before ? foot < low - NearZero : foot > high + NearZero)
                || layout.Put > length && foot > length + NearZero
            )
            {
                return null;
            }

            double at = Math.Max(low, Math.Min(foot, high));
            double words = Dot(layout.Middle - q1, along);
            double reach = layout.Break + height / 2.0;

            if (!broken || at <= words - reach || at >= words + reach)
            {
                return at;
            }

            bool fitsBefore = words - reach >= low - NearZero;
            bool fitsAfter = words + reach <= high + NearZero;

            // None for a point past an end whose side of the words has no room.
            if (foot < 0.0 && !fitsBefore || foot > length && !fitsAfter)
            {
                return null;
            }

            return fitsAfter && (!fitsBefore || foot > words + layout.Break + NearZero) ? words + reach
                : fitsBefore ? words - reach
                : (double?)null;
        }

        /// <summary>What the arrowhead of an end (0 or 1) takes of the line: none for a tick or one of no size.</summary>
        private static double Room(DxfDimStyleTableRecord style, int end, double arrow) =>
            Ticked(style)
            || CadArrowheads.TakesNoRoom(
                ArrowOf(style, end == 0 ? DxfDimArrowFlag.FirstArrow : DxfDimArrowFlag.SecondArrow)
            )
                ? 0.0
                : arrow;

        /// <summary>Moves the short line outside an end, from an arrowhead out to two, back to the tip itself.</summary>
        private static void FromTip(
            List<KeyValuePair<GeoPoint2, GeoPoint2>> lines,
            GeoPoint2 tip,
            GeoVector2 outward,
            double arrow
        )
        {
            int tail = lines.FindIndex(l =>
                (l.Key - (tip + outward * arrow)).Length <= NearZero
                && (l.Value - (tip + outward * (2.0 * arrow))).Length <= NearZero
            );

            if (tail >= 0)
            {
                lines[tail] = new KeyValuePair<GeoPoint2, GeoPoint2>(tip, tip + outward * arrow);
            }
        }

        /// <summary>The landing of level words put past an extension line of a linear dimension (see <see cref="TryLanding"/>).</summary>
        private readonly struct Landing
        {
            internal Landing(GeoPoint2 tip, GeoPoint2 bend, GeoVector2 way)
            {
                Tip = tip;
                Bend = bend;
                Way = way;
            }

            /// <summary>The end of the dimension line the line is run on from.</summary>
            internal GeoPoint2 Tip { get; }

            /// <summary>Where the landing starts, the point the dimension line runs through.</summary>
            internal GeoPoint2 Bend { get; }

            /// <summary>The way the landing runs, level: away from the dimension.</summary>
            internal GeoVector2 Way { get; }
        }

        /// <summary>
        /// The landing AutoCAD 2021 draws under level words (DIMTOH) put past an extension line of a slanting or upright
        /// dimension line, DIMTMOVE 0: from the words' point (group 11) back by DIMGAP and half their width, and an arrowhead
        /// more on the line (DIMTAD 0), is the start of the landing, which the dimension line is moved to run through. "50.00"
        /// 2.5 high put at (170, 181.275) of a line from (98.488, 131.391) has its landing from (165, 181.275) to the right.
        /// The landing runs the way the line leaves the dimension, and on an upright line right where it leaves upward, left
        /// where it leaves downward. False where the words are not level, or stand between the extension lines.
        /// </summary>
        private static bool TryLanding(
            DxfDimStyleTableRecord style,
            GeoPoint2 placed,
            GeoPoint2 q1,
            GeoPoint2 q2,
            GeoVector2 along,
            double width,
            double gap,
            double arrow,
            double? wordsAngle,
            out Landing landing
        )
        {
            landing = default;

            // On a level line level words stand along it, with no landing.
            if (!style.Dimtoh || style.Dimtmove != 0 || wordsAngle.HasValue || Math.Abs(along.Y) <= 1E-9)
            {
                return false;
            }

            double at = (placed - q1).X * along.X + (placed - q1).Y * along.Y;
            double run = (q2 - q1).X * along.X + (q2 - q1).Y * along.Y;

            if (at >= Math.Min(0.0, run) - 1E-9 && at <= Math.Max(0.0, run) + 1E-9)
            {
                return false;
            }

            bool before = at < Math.Min(0.0, run);
            GeoVector2 outward = before ? -along : along;
            double side =
                outward.X > 1E-9 ? 1.0
                : outward.X < -1E-9 ? -1.0
                : outward.Y < 0.0 ? -1.0
                : 1.0;
            var way = new GeoVector2(side, 0.0);
            double beside = gap + width / 2.0 + (style.Dimtad == 0 ? arrow : 0.0);
            landing = new Landing(before == run >= 0.0 ? q1 : q2, placed - way * beside, way);
            return true;
        }

        /// <summary>Where the parts of a linear dimension stand, as <see cref="LayOut"/> works them out.</summary>
        private sealed class LinearLayout
        {
            /// <summary>The middle of the words.</summary>
            public GeoPoint2 At { get; set; }

            /// <summary>Where words past a leader start, level with their middle, which AutoCAD records as their point; null for others.</summary>
            public GeoPoint2? Start { get; set; }

            /// <summary>The angle the words are turned to, in radians.</summary>
            public double Angle { get; set; }

            public bool ArrowsInside { get; set; }

            /// <summary>Whether the arrowheads are left out, as DIMSOXD leaves them out where they do not fit.</summary>
            public bool ArrowsSuppressed { get; set; }

            /// <summary>
            /// For text-outside layouts where the opposite half is suppressed by <c>DIMSD1</c>/<c>DIMSD2</c> and text stands
            /// on the reading side, the single dimension line AutoCAD 2021 draws from the kept end (or the back of its
            /// inside arrowhead) across the span; null otherwise.
            /// </summary>
            public KeyValuePair<GeoPoint2, GeoPoint2>? SuppressedSpanLine { get; set; }

            /// <summary>Where words put by hand stand along the line from its first end; null for words placed by the fit.</summary>
            public double? Put { get; set; }

            /// <summary>The line run on from an end to words past it, one of <see cref="Outside"/>; null for none.</summary>
            public KeyValuePair<GeoPoint2, GeoPoint2>? Leader { get; set; }

            /// <summary>Whether the fit moved the words past an extension line.</summary>
            public bool FitOutside { get; set; }

            /// <summary>Whether the fit moved the words over the line, as DIMTMOVE 1 and 2 have it.</summary>
            public bool Over { get; set; }

            /// <summary>Whether the words stand on a level landing.</summary>
            public bool Landed { get; set; }

            /// <summary>Whether the words put by hand stand off the line, over or under it.</summary>
            public bool Lifted { get; set; }

            /// <summary>Whether words put by hand near an end turned the arrowheads out.</summary>
            public bool TurnedOut { get; set; }

            /// <summary>The point of the line the words stand centred on, and half the length taken out of the line for them; nought for none.</summary>
            public GeoPoint2 Middle { get; set; }

            public double Break { get; set; }

            /// <summary>Whether the line between the extension lines is drawn twice, as AutoCAD 2021 draws it for turned words (see PlaceMoved).</summary>
            public bool Doubled { get; set; }

            /// <summary>How far the dimension line and what stands on it are moved out along its normal, from where the words' point puts them.</summary>
            public double Slide { get; set; }

            /// <summary>The extension line the words stand over (DIMJUST 3 or 4), 1 or 2; nought for none.</summary>
            public int OverExtension { get; set; }

            /// <summary>How much further that extension line runs, on under the words.</summary>
            public double Longer { get; set; }

            /// <summary>Whether each arrowhead outside has its short line (an arrowhead long) among <see cref="Outside"/>, where it is not the line run on to words.</summary>
            public bool[] Tailed { get; } = new bool[2];

            /// <summary>
            /// For words at the end of a leader, the way they run from its end (a unit vector); null for words held by their
            /// middle. Each line of two-line words starts at that end.
            /// </summary>
            public GeoVector2? LeaderWay { get; set; }

            /// <summary>The lines outside the extension lines: those the arrowheads stand on, and the line run on to words there.</summary>
            public List<KeyValuePair<GeoPoint2, GeoPoint2>> Outside { get; } =
                new List<KeyValuePair<GeoPoint2, GeoPoint2>>();
        }

        /// <summary>
        /// Works out where the words and the arrowheads of a linear dimension stand, from the style's variables, as AutoCAD 2021
        /// draws them. DIMTAD puts the words on the line, breaking it by DIMGAP about them (0), above it (1, and JIS, 3), on the
        /// side away from the points measured (2) or below it (4). Words kept level by DIMTIH on a line that is not level stand
        /// on it for 0, 1 and 4, and off it, clear of it by DIMGAP, for 2 and 3. DIMJUST puts them in the middle (0), next to
        /// the first or the second extension line (1, 2), or over and along one of them (3, 4). Where the words and the
        /// arrowheads do not both fit between the extension lines, DIMTIX keeps the words inside (DIMSOXD then leaves out
        /// arrowheads that do not fit), else DIMATFIT moves both out (0), the arrowheads first (1), the words first (2), or (3)
        /// the words where the arrowheads fit, else the arrowheads; words outside stand past the second extension line (the
        /// first for DIMJUST 1), the line run on to them, and words kept level by DIMTOH stand on a level landing, or with none
        /// past the end of a line within 15 degrees of level. DIMTVP with
        /// DIMTAD 0 lifts the words by that many times their height, off the line as DIMTAD 1 puts them from 0.7 up; a DIMGAP
        /// below nought, the box round the words, keeps words above the line clear of it by the gap again. Words turned to an
        /// angle of their own (<paramref name="wordsAngle"/>, DIMLINEAR's Angle) stand centred on the line whatever DIMTAD says,
        /// the line broken where their turned box and the gap cross it: "100" 5.25 wide and 2.5 high turned 45 breaks it 2.65
        /// each side of its middle. They fit between the extension lines by the reach of their box, grown by the gap, along the
        /// line, not by that chord (turned 30 "100" needs 7.55, turned 60 6.56); with the arrowheads by the reach or the chord
        /// and the arrowheads, whichever is more. Outside they stand on the line, half the chord past an arrowhead (two where the
        /// arrowheads are out); under DIMTMOVE 1 on a level landing, turned about the middle of its start.
        /// </summary>
        /// <remarks>
        /// With arrowheads of 2.5 and DIMGAP 0.625, a dimension of 100 has its words "100", 5.3 wide, in the middle; of 5, its
        /// words "5" inside and its arrowheads outside on lines 2.5 long; of 7, under DIMATFIT 3, its arrowheads inside and its
        /// words 3.9 past the second extension line, as AutoCAD 2021 draws them. Words need their width and DIMGAP each side
        /// between the extension lines, on the line or above it; the arrowheads two lengths and two DIMGAPs, 6.25 (a dimension
        /// of 6.24 has them outside, of 6.26 inside); ticks, and the other arrowheads that take no room
        /// (<see cref="CadArrowheads.TakesNoRoom"/>), never move out.
        /// </remarks>
        private static LinearLayout LayOut(
            DxfDimStyleTableRecord style,
            GeoPoint2 p1,
            GeoPoint2 p2,
            GeoPoint2 q1,
            GeoPoint2 q2,
            GeoVector2 along,
            double angle,
            double width,
            double height,
            double gap,
            double arrow,
            double beyond,
            GeoPoint2? placed,
            double? wordsAngle,
            bool split,
            bool seenFromBelow
        )
        {
            var layout = new LinearLayout { Angle = angle };
            double length = (q2 - q1).Length;
            int tad = style.Dimtad;
            int just = style.Dimjust;
            bool box = style.Dimgap < 0.0;

            // DIMTVP with DIMTAD 0 lifts the words by that many times their height: from 0.7 up they stand off the line as
            // DIMTAD 1 puts them, below that on it, the line broken about them.
            double raised = tad == 0 ? style.Dimtvp * height : 0.0;

            if (tad == 0 && Math.Abs(style.Dimtvp) >= 0.7)
            {
                tad = 1;
                raised = 0.0;
            }

            // The ticks of DIMTSZ and the arrowhead blocks that are ticks: they take no room, but where the words leave them
            // none, AutoCAD 2021 draws them outside as it does arrowheads, on lines an arrowhead long.
            bool hasTicks = Ticked(style);
            bool ticks =
                hasTicks
                || (
                    CadArrowheads.TakesNoRoom(ArrowOf(style, DxfDimArrowFlag.FirstArrow))
                    && CadArrowheads.TakesNoRoom(ArrowOf(style, DxfDimArrowFlag.SecondArrow))
                );
            double inside = wordsAngle ?? (style.Dimtih ? 0.0 : angle);
            bool level = Parallel(inside, angle);

            // Words turned to an angle of their own stand centred on the line whatever DIMTAD says, the line broken about their
            // turned box, as AutoCAD 2021 draws them: turned 45 or 30, along the line or across it alike.
            bool centred = tad == 0 || wordsAngle.HasValue || (!level && (tad == 1 || tad == 4));
            double half = Chord(width, height, gap, inside - angle);
            double needText = centred ? 2.0 * half : width + 2.0 * gap;

            // Turned words alone fit between the extension lines by the reach of their box (grown by the gap) along the line, not by
            // the chord the line takes through it: "100" 5.28 wide and 2.55 high, DIMGAP 0.625, turned 30 needs 7.55, turned 60 6.56.
            double needAlone = wordsAngle.HasValue || !level ? Reach(width, height, gap, inside - angle) : needText;
            // The room each arrowhead takes of the line: none for a tick or for one of no size (Dot small, None).
            double firstRoom =
                hasTicks || CadArrowheads.TakesNoRoom(ArrowOf(style, DxfDimArrowFlag.FirstArrow)) ? 0.0 : arrow;
            double secondRoom =
                hasTicks || CadArrowheads.TakesNoRoom(ArrowOf(style, DxfDimArrowFlag.SecondArrow)) ? 0.0 : arrow;

            // Ticks, and the arrowheads that take no room, want the gap either side of words on the line: "3" 1.64 wide under
            // DIMGAP 0.625 keeps them in from 4.14. One arrowhead with room and one without want the one and the gaps: a
            // closed filled one and None, 2.5 long, stay in on a line of 3.8, not of 3.5.
            double needArrows = ticks ? (centred ? 2.0 * gap : 0.0) : firstRoom + secondRoom + 2.0 * gap;
            double needBoth = centred ? needText + needArrows : Math.Max(needText, needArrows);

            // Turned words and the arrowheads both fit where the words fit alone and the line through them leaves room for the arrowheads:
            // a long word turned 10 needs its reach and the arrowheads (25.8 for "12345.6789"), turned 60 only its reach (12.9).
            if (wordsAngle.HasValue || !level)
            {
                needBoth = Math.Max(needBoth, needAlone);
            }

            bool textInside;
            bool arrowsInside;

            if (placed.HasValue || just == 3 || just == 4)
            {
                textInside = true;

                // Words put past an extension line under DIMATFIT 0 and 1 turn the arrowheads out however long the line is, as
                // AutoCAD 2021 draws them after DIMTEDIT, under every DIMTMOVE and with DIMTIX too.
                bool past =
                    placed.HasValue
                    && style.Dimatfit < 2
                    && !HasTicks(style)
                    && (Dot(placed.Value - q1, along) < -NearZero || Dot(placed.Value - q1, along) > length + NearZero);
                arrowsInside = needArrows <= length && !past;
            }
            else if (style.Dimtix || needBoth <= length)
            {
                textInside = true;
                arrowsInside = needBoth <= length;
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
                        textInside = needAlone <= length;
                        arrowsInside = false;
                        break;
                    case 2:
                        textInside = false;
                        arrowsInside = needArrows <= length;
                        break;
                    default:
                        arrowsInside = needArrows <= length && !(needAlone > needArrows && needAlone <= length);
                        textInside = !arrowsInside && needAlone <= length;
                        break;
                }
            }

            layout.ArrowsInside = arrowsInside;
            // Words put between the lines by hand, on a line shorter than two arrowheads and two gaps, and hanging past one
            // of them, turn arrowheads that take no room out as well: tails both sides, the line left whole.
            bool hanging = false;

            if (
                placed.HasValue
                && ticks
                && !HasTicks(style)
                && centred
                && style.Dimtmove == 0
                && length < 2.0 * (arrow + gap)
            )
            {
                double stands = Dot(placed.Value - q1, along);
                double hang = width / 2.0 + gap;
                hanging =
                    stands >= -NearZero
                    && stands <= length + NearZero
                    && (stands < hang || stands > length - hang)
                    && 2.0 * hang < length;
                arrowsInside &= !hanging;
                layout.ArrowsInside = arrowsInside;
            }

            // DIMSOXD leaves out the arrowheads that would stand outside while the words stay between the extension lines,
            // DIMTIX or not. Words put past an extension line under DIMTMOVE 0 keep them.
            bool between =
                !placed.HasValue
                || style.Dimtmove != 0
                || (Dot(placed.Value - q1, along) >= -NearZero && Dot(placed.Value - q1, along) <= length + NearZero);
            layout.ArrowsSuppressed = !arrowsInside && style.Dimsoxd && between && (style.Dimtix || textInside);
            bool arrowsOut = !arrowsInside && !layout.ArrowsSuppressed && !ticks;
            var readable = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            var above = new GeoVector2(-readable.Y, readable.X);

            // A plane seen from below is laid out here in the mirror of the UCS it was made in: above a level or slanted line is
            // above it there too, but left of an upright one is right, where AutoCAD 2021 keeps it left.
            if (seenFromBelow && Math.Abs(readable.X) <= 1E-9)
            {
                above = -above;
            }

            var middle = new GeoPoint2((q1.X + q2.X) / 2.0, (q1.Y + q2.Y) / 2.0);

            // Words above the line stand clear of it by the gap, and a box round them (DIMGAP below nought) by the gap again.
            double lift = tad != style.Dimtad ? style.Dimtvp * height : gap + height / 2.0 + (box ? gap : 0.0);

            // Two lines (\X) stand one each side of the line: their point is on it, whatever would lift one line off it. Where the
            // arrowheads are judged they still count as words off the line, as AutoCAD 2021 keeps them in under DIMTMOVE 0 and 1.
            double judged = tad == 0 ? raised : lift;

            if (split)
            {
                lift = 0.0;
            }
            int outerSide = just == 1 || style.Dimsd2 ? 1 : 2;
            double outward2 = style.Dimtoh || wordsAngle.HasValue ? 0.0 : angle;

            // Words moved out by the fit go over the line where DIMTMOVE is 1 or 2, not beside it past an extension line, level
            // where DIMTOH keeps them so.
            bool over = !textInside && !placed.HasValue && style.Dimtmove != 0;

            // A tick takes none of its line, which runs an arrowhead out from the extension line itself.
            bool tailed = arrowsOut || (ticks && !arrowsInside && !layout.ArrowsSuppressed);
            double tailFrom = hasTicks ? 0.0 : arrow;

            for (int end = 1; end <= 2 && tailed; end++)
            {
                if ((end == 1 && style.Dimsd1) || (end == 2 && style.Dimsd2))
                {
                    continue;
                }

                // The short line an arrowhead or tick outside stands on, an arrowhead long; on the side of words outside the line run on
                // to them is drawn instead.
                if (textInside || over || end != outerSide)
                {
                    GeoPoint2 tip = end == 1 ? q1 : q2;
                    GeoVector2 outward = end == 1 ? -along : along;
                    // A head that takes no room (Dot small, None) has its line from the extension line itself.
                    double from = CadArrowheads.TakesNoRoom(
                        ArrowOf(style, end == 1 ? DxfDimArrowFlag.FirstArrow : DxfDimArrowFlag.SecondArrow)
                    )
                        ? 0.0
                        : tailFrom;
                    layout.Outside.Add(
                        new KeyValuePair<GeoPoint2, GeoPoint2>(tip + outward * from, tip + outward * (from + arrow))
                    );
                    layout.Tailed[end - 1] = true;
                }
            }

            // Off the line words stand above it by the gap and half their height, or as DIMTAD puts them; on it (DIMTAD 0) only by
            // DIMTVP.
            double offLine = tad == 0 ? raised : Side(tad, above, p1, p2, middle) * lift;
            double judgedOffLine = tad == 0 ? raised : Side(tad, above, p1, p2, middle) * judged;

            // Two lines on a line are broken about only where one line would be: DIMTAD 2 and 3 leave the line whole.
            bool breaks = !split || tad == 0 || tad == 1 || tad == 4;

            // Turned words stand on the line, but where DIMTVP is not nought they are lifted off it: by DIMTVP times their height for
            // DIMTAD 0, else (to the side DIMTAD says) by the reach of their turned box across the line where they stand between the
            // extension lines (3.28 for "100" turned 30), and by the gap and half their height where they stand outside.
            double Lifted(GeoVector2 up, bool within) =>
                !wordsAngle.HasValue || Math.Abs(style.Dimtvp) <= NearZero ? 0.0
                : style.Dimtad == 0 ? style.Dimtvp * height
                : Side(style.Dimtad, up, p1, p2, middle)
                    * (
                        within
                            ? (width / 2.0 + gap) * Math.Abs(Math.Sin(inside - angle))
                                + (height / 2.0 + gap) * Math.Abs(Math.Cos(inside - angle))
                            : gap + height / 2.0
                    );

            if (placed.HasValue)
            {
                // Words put between the extension lines under DIMTIH stand level on the line, which is broken a gap clear of
                // them, as AutoCAD 2021 draws them after DIMTEDIT Left and Right on a slanted line.
                double put = (placed.Value - q1).X * along.X + (placed.Value - q1).Y * along.Y;
                layout.Put = put;
                layout.Lifted = tad != 0;
                // Words between the lines of a dimension too short for its arrowheads that would break all of it away leave it
                // whole: "2" on a line of 2.
                bool whole =
                    !HasTicks(style)
                    && (ticks || needArrows > length)
                    && 2.0 * half >= length
                    && put > NearZero
                    && put < length - NearZero;
                // Arrowheads DIMSOXD left out leave the line whole too under words hanging past one of its ends.
                whole |=
                    layout.ArrowsSuppressed
                    && put > NearZero
                    && put < length - NearZero
                    && (put < width / 2.0 + gap || put > length - width / 2.0 - gap);

                if (style.Dimtmove == 0 && !level && !wordsAngle.HasValue && put >= -1E-9 && put <= length + 1E-9)
                {
                    layout.Angle = inside;
                    layout.At = q1 + along * put;
                    layout.Middle = layout.At;
                    layout.Break = breaks && !whole && !hanging ? half : 0.0;

                    // Under DIMTAD 2 and 3 one line stands off the line, on the side DIMTAD says, by half the reach of its level box
                    // across it, which leaves it whole: "30" on a line at 30 degrees 2.85 out from the point given, at 60
                    // degrees 3.04. Two lines (\X) stay on the point, one each side of the line (AutoCAD 2021).
                    if ((tad == 2 || tad == 3) && !split)
                    {
                        double halfReach = Reach(width, height, gap, inside - angle - Math.PI / 2.0) / 2.0;
                        layout.At += above * (Side(tad, above, p1, p2, middle) * halfReach);
                        layout.Break = 0.0;
                    }

                    return layout;
                }

                if (TryLanding(style, placed.Value, q1, q2, along, width, gap, arrow, wordsAngle, out Landing landing))
                {
                    // DIMTAD 2 keeps them on the side of the landing the line stands on, away from the points.
                    double off =
                        tad == 0 ? raised
                        : tad == 2 ? Side(tad, new GeoVector2(0.0, 1.0), p1, p2, middle) * lift
                        : tad == 4 ? -lift
                        : lift;
                    double run = tad == 0 ? arrow : width + gap;
                    layout.Angle = 0.0;
                    layout.At = placed.Value + new GeoVector2(0.0, off);
                    layout.Outside.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(landing.Tip, landing.Bend));
                    layout.Outside.Add(
                        new KeyValuePair<GeoPoint2, GeoPoint2>(landing.Bend, landing.Bend + landing.Way * run)
                    );
                    layout.Landed = true;
                    return layout;
                }

                // Words moved free of their line (DIMTMOVE 1 and 2) are levelled by DIMTIH between the extension lines and near
                // the line, else by DIMTOH, as AutoCAD 2021 does (measured): near is nearer than DIMGAP, half the words' height and
                // DIMEXE, or than an arrowhead where that is longer (3.125 for words 2.5 high in ISO sizes). Under 1 words
                // levelled on a slanting line are placed as words turned level are: on a level landing, or on the line run on
                // to their level.
                double end = (q2 - q1).X * along.X + (q2 - q1).Y * along.Y;
                double sideways = Math.Abs((placed.Value - q1).X * along.Y - (placed.Value - q1).Y * along.X);
                bool near =
                    put >= Math.Min(0.0, end) - 1E-9
                    && put <= Math.Max(0.0, end) + 1E-9
                    && sideways < Math.Max(arrow, gap + height / 2.0 + beyond) - 1E-9;
                bool flat = !wordsAngle.HasValue && (near ? style.Dimtih : style.Dimtoh);
                bool levelled = style.Dimtmove == 1 && flat && !Parallel(0.0, angle);

                PlaceMoved(
                    layout,
                    style.Dimtmove,
                    placed.Value,
                    q1,
                    q2,
                    along,
                    readable,
                    above,
                    middle,
                    width,
                    height,
                    gap,
                    arrow,
                    tad == 0 || wordsAngle.HasValue,
                    tad == 0,
                    wordsAngle.HasValue ? Lifted(above, true)
                        : !levelled ? offLine
                        : tad == 0 ? raised
                        : tad == 4 ? -lift
                        : lift,
                    style.Dimtxtdirection,
                    !ticks,
                    beyond,
                    wordsAngle.HasValue ? half
                        : levelled ? Chord(width, height, gap, -angle)
                        : (double?)null,
                    levelled ? 0.0 : inside,
                    split ? judgedOffLine : (double?)null,
                    flat && style.Dimtmove == 2 && !Parallel(0.0, angle)
                        ? Chord(width, height, gap, -angle)
                        : (double?)null,
                    style.Dimsd1 || style.Dimsd2
                );

                // Turned out, a head that takes no room has its line from the extension line itself here too.
                if (layout.TurnedOut)
                {
                    if (firstRoom == 0.0)
                    {
                        FromTip(layout.Outside, q1, -along, arrow);
                    }

                    if (secondRoom == 0.0)
                    {
                        FromTip(layout.Outside, q2, along, arrow);
                    }
                }

                // Words moved free of their line leave it whole where the arrowheads stand outside.
                if (whole || hanging || style.Dimtmove != 0 && !layout.ArrowsInside && !(style.Dimsd1 || style.Dimsd2))
                {
                    layout.Break = 0.0;
                }

                if (flat && style.Dimtmove != 0)
                {
                    layout.Angle = 0.0;
                }
                else if (style.Dimtmove == 1 && !wordsAngle.HasValue)
                {
                    layout.Angle = angle;
                }

                return layout;
            }

            layout.Over = over;
            layout.FitOutside = !textInside;

            if (over)
            {
                // Over the line, on the side away from the points: DIMEXE, one and a half DIMGAP and half the words' height
                // out, their height more where they stand below it as they read, no nearer than an arrowhead. DIMTMOVE 2 puts the
                // words' middle there; 1 a leader's end, a third as far along again, then a landing on to the words (two gaps
                // long, the words past a gap, on it for DIMTAD 0; under them, as wide as they are and a gap each side). Words
                // DIMTOH keeps level stand DIMEXE, half DIMGAP and their height out, square off the middle of the line, and under
                // 1 the leader runs square to the line and the landing level, on away from the line. AutoCAD 2021 draws the line
                // between the extension lines again for the leader where the arrowheads stand outside.
                var points = new GeoPoint2((p1.X + p2.X) / 2.0, (p1.Y + p2.Y) / 2.0);
                double side = (middle - points).X * above.X + (middle - points).Y * above.Y < 0.0 ? -1.0 : 1.0;
                bool levelled = style.Dimtoh || wordsAngle.HasValue;
                double clearance = levelled ? beyond + gap / 2.0 + height : beyond + 1.5 * gap + height / 2.0;
                double off = Math.Max(arrow, side > 0.0 ? clearance : clearance + height);
                layout.Angle = wordsAngle ?? outward2;

                // Turned words stand centred on the line, whatever DIMTAD says, and as levelled ones out: the leader square to
                // the line, the landing level, the words turned about the middle of their start.
                if (wordsAngle.HasValue)
                {
                    offLine = Lifted(above, false);
                }

                if (style.Dimtmove == 2)
                {
                    layout.At = middle + above * (side * off);
                    return layout;
                }

                GeoPoint2 knee = middle + readable * (levelled ? 0.0 : 0.3 * off) + above * (side * off);
                GeoVector2 landing = readable;
                GeoVector2 upward = above;

                if (!Parallel(outward2, angle))
                {
                    landing = new GeoVector2(knee.X < middle.X - 1E-9 ? -1.0 : 1.0, 0.0);
                    upward = new GeoVector2(0.0, 1.0);
                    offLine =
                        wordsAngle.HasValue ? Lifted(upward, false)
                        : tad == 0 ? raised
                        : Side(tad, upward, p1, p2, middle) * lift;
                }

                bool onLanding = tad == 0;
                double start2 = onLanding ? 3.0 * gap : gap;

                // No further out than an arrowhead and a gap, the words stand centred where they would start, with no leader. So
                // do turned words whose box is so high that half of it, (W/2 + gap) sin t + (H/2 + gap) cos t, reaches twice as far
                // as the leader would rise: "1234567890" turned 60 on a line of 5 has 9.67 against 2 x 4.117, and AutoCAD 2021 draws
                // no leader and puts their middle at (3.125, 34.117); 13 digits turned 30 (8.14) keep theirs, 14 (8.62) lose it.
                double wordsTurn = wordsAngle ?? outward2;
                bool tooHigh =
                    levelled
                    && (width / 2.0 + gap) * Math.Abs(Math.Sin(wordsTurn - angle))
                        + (height / 2.0 + gap) * Math.Abs(Math.Cos(wordsTurn - angle))
                        >= 2.0 * off;

                if (off <= arrow + gap || tooHigh)
                {
                    // Level or turned words with no leader of their own: the line is run on to the level of the knee the leader would
                    // have had, where that level lies beyond the nearer end, and a level landing leaves from there (an arrowhead
                    // long for turned words, whose middle stands a gap and half their width past it).
                    if (tooHigh && Math.Abs(along.Y) > 1E-9)
                    {
                        double reachLevel = (knee.Y - q1.Y) / along.Y;
                        bool pastSecond = reachLevel > length / 2.0;
                        double run = pastSecond ? reachLevel - length : -reachLevel;

                        if (run > NearZero)
                        {
                            GeoPoint2 endPoint = pastSecond ? q2 : q1;
                            GeoVector2 runs = pastSecond ? along : -along;
                            double least = arrowsOut ? 2.0 * arrow : arrow;
                            GeoPoint2 bend = endPoint + runs * Math.Max(run, least);

                            if (!arrowsOut || run > 2.0 * arrow)
                            {
                                layout.Outside.Add(
                                    new KeyValuePair<GeoPoint2, GeoPoint2>(
                                        endPoint + runs * (arrowsOut ? 2.0 * arrow : 0.0),
                                        bend
                                    )
                                );
                            }

                            layout.Outside.Add(
                                new KeyValuePair<GeoPoint2, GeoPoint2>(
                                    bend,
                                    bend
                                        + landing
                                            * (onLanding || wordsAngle.HasValue ? arrow : arrow + width + 2.0 * gap)
                                )
                            );
                            layout.At = bend + landing * (arrow + gap + width / 2.0) + upward * offLine;
                            layout.Start = wordsAngle.HasValue
                                ? (GeoPoint2?)null
                                : bend + landing * (arrow + gap) + upward * offLine;
                            return layout;
                        }
                    }

                    layout.At = knee + landing * start2 + upward * offLine;

                    if (tooHigh && arrowsOut && Math.Abs(along.Y) > 1E-9)
                    {
                        layout.Outside.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(q1, q2));
                    }

                    return layout;
                }

                layout.Outside.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(middle, knee));
                layout.Outside.Add(
                    new KeyValuePair<GeoPoint2, GeoPoint2>(
                        knee,
                        knee + landing * (onLanding ? 2.0 * gap : width + 2.0 * gap)
                    )
                );
                // Turned words are held by the middle of their start: their middle is half their width on, the way they are turned
                // (the other way for words read right to left, or for a landing that runs left).
                var turn = new GeoVector2(Math.Cos(inside), Math.Sin(inside));
                layout.At = wordsAngle.HasValue
                    ? knee
                        + landing * start2
                        + (style.Dimtxtdirection != (landing.X < -1E-9) ? -turn : turn) * (width / 2.0)
                        + upward * offLine
                    : knee + landing * (start2 + width / 2.0) + upward * offLine;
                layout.Start = knee + landing * start2 + upward * offLine;
                layout.LeaderWay = wordsAngle.HasValue ? (GeoVector2?)null : landing;

                if (arrowsOut)
                {
                    layout.Outside.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(q1, q2));
                }

                return layout;
            }

            if (just == 3 || just == 4)
            {
                // Over an extension line: along it, past its end by DIMEXE, DIMGAP and half the words; beside it on the side
                // above them, the extension line run on under them, or with DIMTAD 0 on it.
                GeoPoint2 foot = just == 3 ? q1 : q2;
                GeoVector2 up = foot - (just == 3 ? p1 : p2);
                GeoVector2 unit = up.Length > 1E-12 ? up / up.Length : new GeoVector2(-along.Y, along.X);
                double turned = Math.Atan2(unit.Y, unit.X);

                if (turned > Math.PI / 2.0 + 1E-9 || turned <= -Math.PI / 2.0 + 1E-9)
                {
                    turned += Math.PI;
                }

                // Slanted words of a plane seen from below read the other way, as AutoCAD 2021 writes them.
                if (seenFromBelow && Math.Abs(unit.X) > 1E-9 && Math.Abs(unit.Y) > 1E-9)
                {
                    turned += Math.PI;
                }

                GeoVector2 beside = BesideExtension(turned, along, up, tad, seenFromBelow);

                layout.OverExtension = just - 2;

                // Turned words stand on the extension line itself, its end run on by nothing, whatever DIMTAD says.
                bool onIt = tad == 0 || wordsAngle.HasValue;
                layout.Longer = onIt ? 0.0 : width + 2.0 * gap;
                layout.Angle = wordsAngle ?? turned;
                layout.At =
                    foot
                    + unit * (beyond + gap + width / 2.0)
                    + beside
                        * (
                            onIt ? 0.0
                            : tad == 4 ? -lift
                            : lift
                        );
                return layout;
            }

            if (textInside)
            {
                // Next to an extension line, an arrowhead and DIMGAP in from it past the half of the line their box takes, where
                // that much fits; else in the middle. Words kept level off a slanting line take their box's reach along it: "40"
                // on a line at 80 degrees under DIMTAD 2 stands 5.056 along it, at 30 degrees 5.967.
                double from = half + gap + (ticks && !hasTicks ? 0.0 : arrow);
                // Centred between the backs of the arrowheads, as AutoCAD 2021 centres them: a closed filled one and a Dot small
                // 2.5 long put "45" of a line 45 long 1.25 towards the dot.
                GeoPoint2 on =
                    just == 1 && 2.0 * from <= length ? q1 + along * from
                    : just == 2 && 2.0 * from <= length ? q2 - along * from
                    : arrowsInside ? middle + along * ((firstRoom - secondRoom) / 2.0)
                    : middle;
                layout.Angle = inside;

                if (centred)
                {
                    layout.At =
                        wordsAngle.HasValue ? on + above * Lifted(above, true)
                        : level ? on + above * raised
                        : on;

                    // Words forced inside that do not fit leave the line whole.
                    if (needText <= length)
                    {
                        layout.Middle = on;
                        layout.Break = half;
                    }
                }
                else
                {
                    // Level words off a slanting line stand clear of it by DIMGAP, their box square to it.
                    double off =
                        split ? 0.0
                        : level ? lift
                        : (width / 2.0 + gap) * Math.Abs(Math.Sin(inside - angle))
                            + (height / 2.0 + gap) * Math.Abs(Math.Cos(inside - angle));
                    layout.At = on + above * (Side(tad, above, p1, p2, middle) * off);
                }

                return layout;
            }

            // Outside, past the extension line on the words' side: the line runs on under words above it, or up to words on it;
            // words kept level off a slanting line stand on a level landing from the end of the line run on.
            GeoPoint2 start = outerSide == 1 ? q1 : q2;
            GeoVector2 away = outerSide == 1 ? -along : along;
            bool outerSuppressed = (outerSide == 1 && style.Dimsd1) || (outerSide == 2 && style.Dimsd2);
            bool otherSuppressed = (outerSide == 1 && style.Dimsd2) || (outerSide == 2 && style.Dimsd1);
            bool suppressedBackLine = !outerSuppressed && otherSuppressed && outerSide == (along.Y < -1E-9 ? 1 : 2);
            double keptTrim =
                arrowsInside
                && !hasTicks
                && !CadArrowheads.TakesNoRoom(
                    ArrowOf(style, outerSide == 1 ? DxfDimArrowFlag.FirstArrow : DxfDimArrowFlag.SecondArrow)
                )
                    ? arrow
                    : 0.0;
            // The line to words outside starts an arrowhead out where the head there takes room.
            double outerArrow =
                arrowsOut
                && !CadArrowheads.TakesNoRoom(
                    ArrowOf(style, outerSide == 1 ? DxfDimArrowFlag.FirstArrow : DxfDimArrowFlag.SecondArrow)
                )
                    ? arrow
                    : 0.0;
            double clear = tailed ? 2.0 * arrow : arrow;
            layout.Angle = outward2;

            if (wordsAngle.HasValue)
            {
                // Turned words stand centred on the line past its end, half the chord the line takes through them from where the
                // line stops: "100" turned 30 on a line of 7 with its arrowheads in stands 2.5 and 3.77 past the second line.
                layout.Angle = inside;

                // On a slanting line the words stand level with the end of what is drawn, half the chord on, the way the line runs
                // out (left or right, and on an upright line the way the points run), as AutoCAD 2021 lays them.
                var runs = new GeoVector2(
                    away.X < -1E-9 ? -1.0
                        : away.X > 1E-9 ? 1.0
                        : away.Y < 0.0 ? -1.0
                        : 1.0,
                    0.0
                );
                var upright = new GeoVector2(0.0, 1.0);
                layout.At = start + away * clear + runs * half + upright * Lifted(upright, false);

                if (suppressedBackLine)
                {
                    if (arrowsOut)
                    {
                        layout.Outside.Add(
                            new KeyValuePair<GeoPoint2, GeoPoint2>(start + away * outerArrow, start + away * clear)
                        );
                    }

                    bool landed = Math.Abs(away.Y) > Math.Sin(Math.PI / 12.0) + 1E-12;
                    double turnHalf = Chord(width, height, gap, landed ? inside : inside - angle);
                    double backReach =
                        2.0 * length + clear + 2.0 * (turnHalf + (landed ? arrow : 0.0)) * Math.Abs(away.X);
                    layout.SuppressedSpanLine = new KeyValuePair<GeoPoint2, GeoPoint2>(
                        start - away * keptTrim,
                        start - away * backReach
                    );
                }
                else if (!outerSuppressed)
                {
                    layout.Outside.Add(
                        new KeyValuePair<GeoPoint2, GeoPoint2>(start + away * outerArrow, start + away * clear)
                    );
                }

                return layout;
            }

            if (!Parallel(outward2, angle))
            {
                GeoPoint2 bend = start + away * clear;
                // On an upright line the landing runs the way the points run: left where they run down, right where they run up,
                // on either side of it, as AutoCAD 2021 lands it.
                var flat = new GeoVector2(
                    away.X < -1E-9 ? -1.0
                        : away.X > 1E-9 ? 1.0
                        : away.Y < 0.0 ? -1.0
                        : 1.0,
                    0.0
                );
                var up2 = new GeoVector2(0.0, 1.0);

                // A line within 15 degrees of level has no landing: the words stand a gap past its end, level with it, as
                // AutoCAD 2021 draws them at 5, 10 and 15 degrees and from 165 to 195; from 15.01 degrees on they stand past an
                // arrowhead's landing (DIMTAD 0) or over a landing as wide as they are.
                bool landed = Math.Abs(away.Y) > Math.Sin(Math.PI / 12.0) + 1E-12;
                double landing =
                    !landed ? 0.0
                    : tad == 0 ? arrow
                    : width + gap + (box ? gap : 0.0);

                if (suppressedBackLine)
                {
                    if (arrowsOut && clear > arrow)
                    {
                        layout.Outside.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(start + away * outerArrow, bend));
                    }

                    double backReach =
                        2.0 * length
                        + clear
                        + (width + 2.0 * gap + (tad == 0 ? 2.0 * landing : 0.0)) * Math.Abs(away.X);
                    layout.SuppressedSpanLine = new KeyValuePair<GeoPoint2, GeoPoint2>(
                        start - away * keptTrim,
                        start - away * backReach
                    );
                }
                else if (!outerSuppressed)
                {
                    if (clear > (arrowsOut ? arrow : 0.0))
                    {
                        layout.Outside.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(start + away * outerArrow, bend));
                    }

                    if (landed)
                    {
                        layout.Outside.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(bend, bend + flat * landing));
                    }
                }

                layout.At =
                    tad == 0
                        ? bend + flat * (landing + gap + width / 2.0)
                        : bend + flat * (gap + width / 2.0) + up2 * (Side(tad, up2, p1, p2, middle) * lift);
                return layout;
            }

            bool onLine = tad == 0;
            double centre = clear + width / 2.0 + gap;
            double reach = onLine ? clear : centre + width / 2.0 + gap;
            layout.At =
                start + away * centre + (onLine ? above * raised : above * (Side(tad, above, p1, p2, middle) * lift));

            if (suppressedBackLine)
            {
                if (arrowsOut)
                {
                    layout.Outside.Add(
                        new KeyValuePair<GeoPoint2, GeoPoint2>(start + away * outerArrow, start + away * clear)
                    );
                }

                double backReach = 2.0 * length + reach + width + 2.0 * gap;
                layout.SuppressedSpanLine = new KeyValuePair<GeoPoint2, GeoPoint2>(
                    start - away * keptTrim,
                    start - away * backReach
                );
            }
            else if (!outerSuppressed)
            {
                layout.Leader = new KeyValuePair<GeoPoint2, GeoPoint2>(start + away * outerArrow, start + away * reach);
                layout.Outside.Add(layout.Leader.Value);
            }

            return layout;
        }

        /// <summary>
        /// Where the words of a linear dimension moved by DIMTEDIT stand, about their text's point, as AutoCAD 2021 draws them.
        /// Under DIMTMOVE 0 the dimension line runs through the point and the words stand there as in the middle: above the line
        /// by the gap and half their height, or on it for DIMTAD 0, the line broken a gap clear of them; past an end the line
        /// runs on under them to a gap beyond them, or up to a gap short of words on it. Under 2 the words' middle is the point,
        /// the line broken where it runs through them. Under 1 they stand there too (above it, but for DIMTAD 0) until the point
        /// is as far from the line as DIMGAP and the larger of an arrowhead and half the words' height with DIMEXE; then a leader runs from
        /// the middle of the line to a gap short of the point, three for DIMTAD 0, and a landing on away from the middle, under
        /// words above it (as wide as they are and a gap each side) or two gaps up to words on it, the words starting at the
        /// point. "100" moved 10 above the line 10 left of its middle has a leader to 0.625 short of the point and a landing
        /// 6.53 long, the words above it. Words read from right to left (<paramref name="backward"/>, DIMTXTDIRECTION) stand on
        /// the other side of the point there, as AutoCAD 2021 puts them. Words whose box (their width and a gap each side) reaches
        /// within an arrowhead of an extension line are laid again: under 0 a point before the first line (or past the second) goes
        /// out beside it, the line run back to the words, and a point on the first line itself goes past the second; words on the
        /// line between the lines turn the arrowheads out, the line left whole where the break would take only one of its ends. "100"
        /// 6.53 wide with its gaps put 3 before the first extension line of a line 100 long stands 5.765 before it. Under 1 the line
        /// is run on to words past an end only once they stand clear of an arrowhead's length from it. Turned words
        /// (<paramref name="turnedHalf"/>, half the chord the line takes through them, in place of half their width and a gap)
        /// turn the arrowheads out within an arrowhead and that half of an extension line, whatever their height, and under 1 stand on a level landing, turned about
        /// the point they were put at.
        /// </summary>
        private static void PlaceMoved(
            LinearLayout layout,
            int move,
            GeoPoint2 at,
            GeoPoint2 q1,
            GeoPoint2 q2,
            GeoVector2 along,
            GeoVector2 readable,
            GeoVector2 above,
            GeoPoint2 middle,
            double width,
            double height,
            double gap,
            double arrow,
            bool onLine,
            bool onLanding,
            double offLine,
            bool backward,
            bool arrowheads,
            double beyond,
            double? turnedHalf = null,
            double turnedAngle = 0.0,
            double? judgedOffLine = null,
            double? levelHalf = null,
            bool suppressed = false
        )
        {
            double t = (at - q1).X * along.X + (at - q1).Y * along.Y;
            GeoPoint2 foot = q1 + along * t;
            double across = (at - foot).X * above.X + (at - foot).Y * above.Y;
            double half = turnedHalf ?? width / 2.0 + gap;
            bool crossing = Math.Abs(across) < height / 2.0 + gap;
            double length = (q2 - q1).Length;

            // Words that reach within an arrowhead of an extension line (their box, DIMGAP wide each side, over the arrowhead's
            // length either side of the line) are laid again, as AutoCAD 2021 draws them.
            bool zoned = arrowheads && layout.ArrowsInside;
            double zone = arrow + half;

            // Turned words put past an end under DIMTMOVE 0 are laid by AutoCAD 2021 with the chord the line takes through them taken
            // level, not along the line: the line ends where the words' level, a chord (along x) short of their point, would put
            // it, so only the part of the chord along the line (its cosine) shortens the line, and the rest of it moves the whole
            // dimension line out sideways (Slide). "100" turned 20 on a line of 40 at 30 degrees, put 8 past its end: a chord of 3.3153
            // makes the line 36.6577 off, 1.6577 further out than the point, ending 2.8711 short of the point's level.
            double slant = turnedHalf.HasValue ? Math.Abs(along.X) : 1.0;
            double edge = arrow + half * slant;
            // Words touching an arrowhead's length from the first extension line count as within it under 1, not under the others, and
            // not at the second, as AutoCAD 2021 draws them.
            double slack = move == 1 ? NearZero : -NearZero;
            bool turnedOut = false;

            // Turned words put over or under the line under DIMTMOVE 1 break it where it runs through their box (half their width
            // and the gap along them, half their height and the gap across) by the chord through their middle, centred on the middle
            // of what the line takes of the box, not on the foot of their point: "100" turned 20 on a line at 30 degrees breaks it
            // 6.63 wide centred 0.18 further on for words 1 under it, 1.69 and 2.37 further for words 2 and 2.25 over it.
            bool chord = false;
            double chordMiddle = 0.0;

            if (move == 1 && turnedHalf.HasValue)
            {
                var wordsAlong = new GeoVector2(Math.Cos(turnedAngle), Math.Sin(turnedAngle));
                var wordsAcross = new GeoVector2(-wordsAlong.Y, wordsAlong.X);
                var toBox = at - q1;
                chord = LineThroughBox(
                    new GeoVector2(
                        along.X * wordsAlong.X + along.Y * wordsAlong.Y,
                        along.X * wordsAcross.X + along.Y * wordsAcross.Y
                    ),
                    new GeoVector2(
                        toBox.X * wordsAlong.X + toBox.Y * wordsAlong.Y,
                        toBox.X * wordsAcross.X + toBox.Y * wordsAcross.Y
                    ),
                    width / 2.0 + gap,
                    height / 2.0 + gap,
                    out double enters,
                    out double leaves
                );
                chordMiddle = (enters + leaves) / 2.0;

                // Only what the line has of the box counts: a box that meets it past an end leaves it whole.
                chord = chord && leaves > NearZero && enters < length - NearZero;
            }

            if (zoned && move == 0)
            {
                // Under 0 the point past an end and within the zone is moved out to the zone's edge on its side (the point on the
                // first extension line itself to the second one's), the dimension line then running on under the words.
                if (t < NearZero && t > -edge)
                {
                    t = t < -NearZero ? -edge : length + edge;
                }
                else if (t > length - NearZero && t < length + edge)
                {
                    t = length + edge;
                }

                foot = q1 + along * t;
            }

            // Turned words too wide for the line, that take both ends of it between the arrowheads, leave them and the line as they are, as
            // AutoCAD 2021 draws them, and so do level words with a suppressed half of the line (DIMSD1, DIMSD2).
            bool covers =
                (turnedHalf.HasValue || suppressed)
                && zoned
                && 2.0 * half > length
                && Takes(t, half, arrow)
                && Takes(t, half, length - arrow);

            // Where the chord's break would take part of an arrowhead the arrowheads turn out, and the line stays whole.
            bool inZone = chord
                ? chordMiddle - half < arrow - NearZero || chordMiddle + half > length - arrow + NearZero
                : t < zone + slack || t > length - zone + NearZero;

            if (zoned && !covers && t > NearZero && t < length - NearZero && inZone)
            {
                // Words on the line, between the extension lines and in the zone, turn the arrowheads out (and leave the line
                // whole under 1 and 2); words above it, clear of the arrowheads, do not.
                double judged = judgedOffLine ?? offLine;
                double centre = move == 0 ? judged : across + (move == 1 ? judged : 0.0);

                if (chord || Math.Abs(centre) < height / 2.0 + gap - NearZero)
                {
                    turnedOut = true;
                    layout.TurnedOut = true;

                    // Turned words on the middle of a short slanting line under DIMTMOVE 1 that turn its arrowheads out: AutoCAD 2021
                    // draws the line between the extension lines twice, on top of itself (a line of 7.2 at 30 degrees, "100" turned
                    // 20 or 90), but not a level one.
                    layout.Doubled = move == 1 && turnedHalf.HasValue && Math.Abs(along.Y) > NearZero;
                    layout.ArrowsInside = false;
                    layout.Outside.Add(
                        new KeyValuePair<GeoPoint2, GeoPoint2>(q1 - along * arrow, q1 - along * (2.0 * arrow))
                    );
                    layout.Outside.Add(
                        new KeyValuePair<GeoPoint2, GeoPoint2>(q2 + along * arrow, q2 + along * (2.0 * arrow))
                    );
                    layout.Tailed[0] = true;
                    layout.Tailed[1] = true;
                }
            }

            // The line the words may break: from arrowhead to arrowhead, or whole where they are turned out.
            double first = layout.ArrowsInside && arrowheads ? arrow : 0.0;

            if (move == 0)
            {
                layout.At = foot + above * offLine;
                double reach = (onLine ? -half : half) * slant;

                if (onLine && !covers && !(zoned && Straddles(t, half, first, length - first)))
                {
                    layout.Middle = foot;
                    layout.Break = half;
                }

                // The line runs on to words past an end only where they stand clear of the arrowhead's length from it.
                if (t > length && t + reach > length && (!zoned || t - half * slant >= length + arrow - NearZero))
                {
                    layout.Leader = new KeyValuePair<GeoPoint2, GeoPoint2>(q2, q1 + along * (t + reach));
                    layout.Outside.Add(layout.Leader.Value);
                    layout.Slide = turnedHalf.HasValue ? Slide(along, along, half) : 0.0;
                }
                else if (t < 0.0 && t - reach < 0.0 && (!zoned || t + half * slant <= -arrow + NearZero))
                {
                    layout.Leader = new KeyValuePair<GeoPoint2, GeoPoint2>(q1 + along * (t - reach), q1);
                    layout.Outside.Add(layout.Leader.Value);
                    layout.Slide = turnedHalf.HasValue ? Slide(-along, along, half) : 0.0;
                }

                return;
            }

            // Turned words put near an end of the line, over it or past it, under DIMTMOVE 1: where the level of their point lies beyond
            // the level of that end (the line, run on, reaches it), AutoCAD 2021 draws one of two leaders, the shorter: the line run on
            // from its end to that level and a level landing back from there to the words (the run and the landing together), or the
            // straight leader from the middle of the line to the point. Words within the leader's reach of the line (their point DIMGAP
            // and an arrowhead or half their height and DIMEXE over it, the least a leader is drawn from) are run to whatever the
            // length. Every size of the style leaves the choice as it is, and so does the distance of the line from its points: the
            // slope, the length and where the point lies decide it. An upright line of 40 with the words 8 past its end is run on
            // up to 45 across and has the leader from the middle beyond, 60 at 5 past and 36.67 at 12; a line of 40 at 30 degrees
            // is run on up to 5.5 across with the words 8 past. The landing is never shorter than an arrowhead and neither is the
            // run: a run of 2.04 on a line at 140 degrees is made 2.5, the landing and the words moving with its end. "100" put 8
            // past the end of an upright line of 40 and 5 over it has its line run on to 48 and a landing of 2.5 (the words move
            // out by 0.765); on a line at 30 degrees the landing is 6.735 and they stay. The run is made for words between the
            // extension lines too, where the level of their point lies beyond that of the nearer end: "100" put 2 along a line
            // of 40 at 30 degrees and 3 under it has the line run on backwards 3.196 and a landing of 2.735.
            bool beyondEnds = t > length - NearZero || t < -NearZero;
            bool inReach = Math.Abs(across) < gap + Math.Max(arrow, height / 2.0 + beyond) - NearZero;

            if (move == 1 && turnedHalf.HasValue && inReach && beyondEnds && Math.Abs(along.Y) <= NearZero)
            {
                // A level line has no level of its own to run on to: the words put past an end within the leader's reach are laid on
                // the line (their point as high as it, whatever its distance, as AutoCAD 2021 draws them: "100" turned 20, put 8 past
                // the end of a line of 40 and 2 over it, is centred at (48, 30)) and the line is run on to a gap short of them.
                GeoPoint2 end = t > length / 2.0 ? q2 : q1;
                GeoVector2 on = t > length / 2.0 ? along : -along;
                double reachTo = (at - end).X * on.X - (width / 2.0 + gap);

                if (reachTo > NearZero)
                {
                    layout.Outside.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(end, end + on * reachTo));
                }

                layout.At = new GeoPoint2(at.X, end.Y + offLine);
                return;
            }

            if (move == 1 && turnedHalf.HasValue)
            {
                for (int tip = 0; tip < 2; tip++)
                {
                    GeoVector2 on = tip == 0 ? along : -along;
                    GeoPoint2 end = tip == 0 ? q2 : q1;
                    double run = Math.Abs(on.Y) > NearZero ? (at.Y - end.Y) / on.Y : 0.0;

                    if (run <= NearZero)
                    {
                        continue;
                    }

                    GeoPoint2 bend = end + on * run;

                    if (!inReach && run + Math.Abs(bend.X - at.X) >= (at - middle).Length - NearZero)
                    {
                        continue;
                    }

                    double need = width / 2.0 + gap;
                    double side = bend.X >= at.X ? 1.0 : -1.0;
                    double landing = Math.Max(arrow, Math.Abs(bend.X - at.X) - need);
                    // Arrowheads out of the line stand on a line of their own, and the run is at least that far: two arrowheads.
                    bool standing = arrowheads && !layout.ArrowsInside;
                    double least = standing ? 2.0 * arrow : arrow;
                    GeoVector2 shift = on * Math.Max(0.0, least - run);
                    var stop = new GeoPoint2(bend.X - side * landing, bend.Y);

                    if (!standing || run > least + NearZero)
                    {
                        layout.Outside.Add(
                            new KeyValuePair<GeoPoint2, GeoPoint2>(standing ? end + on * least : end, bend + shift)
                        );
                    }

                    // Under words level on a slanting line that stand off it (DIMTAD 1 to 4) the landing runs on to their far
                    // edge: words turned level are never off the line (onLine), only words DIMTIH levels.
                    GeoPoint2 finish = onLine ? stop : new GeoPoint2(stop.X - side * 2.0 * need, stop.Y);
                    layout.Outside.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(bend + shift, finish + shift));
                    layout.At = new GeoPoint2(stop.X - side * need, stop.Y + offLine) + shift;
                    layout.Doubled = false;
                    return;
                }
            }

            if (move == 1 && Math.Abs(across) >= gap + Math.Max(arrow, height / 2.0 + beyond) - NearZero)
            {
                // A line too short for its arrowheads (under 6.25 for arrowheads of 2.5) is drawn twice for turned words with the
                // leader from its middle, as AutoCAD 2021 draws it on a slanting line (probe tw30: lines of 3, 5 and 6 at six slopes,
                // 58 of 58 of those with the leader from the middle), where the line run on is drawn once.
                if (turnedHalf.HasValue && arrowheads && !layout.ArrowsInside && Math.Abs(along.Y) > NearZero)
                {
                    layout.Doubled = true;
                }

                // Turned words are held on a level landing, running the way the point lies from the middle of the line.
                GeoVector2 away =
                    turnedHalf.HasValue ? new GeoVector2((at - middle).X >= 0.0 ? 1.0 : -1.0, 0.0)
                    : (at - middle).X * readable.X + (at - middle).Y * readable.Y >= 0.0 ? readable
                    : -readable;
                GeoPoint2 knee = at - away * (onLanding ? 3.0 * gap : gap);
                layout.Outside.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(middle, knee));
                layout.Outside.Add(
                    new KeyValuePair<GeoPoint2, GeoPoint2>(
                        knee,
                        knee + away * (onLanding ? 2.0 * gap : width + 2.0 * gap)
                    )
                );
                // Words read from right to left (DIMTXTDIRECTION) stand on the other side of the point, as AutoCAD 2021 puts them.
                // Turned words are held by the middle of their start, the point itself, and run on the way they are turned (back
                // where the landing runs left, or for words read right to left).
                var turn = new GeoVector2(Math.Cos(turnedAngle), Math.Sin(turnedAngle));
                layout.At = turnedHalf.HasValue
                    ? at
                        + (backward != (away.X < -NearZero) ? -turn : turn) * (width / 2.0)
                        + new GeoVector2(0.0, offLine)
                    : at + (backward ? -away : away) * (width / 2.0) + above * offLine;
                layout.LeaderWay = turnedHalf.HasValue ? (GeoVector2?)null : (backward ? -away : away);
                return;
            }

            layout.At = move == 1 ? at + above * offLine : at;

            // Words put past the end of the line, on its way, under DIMTMOVE 1: the line runs on from the end to them, to the near
            // edge of words on it, and under words off it to their far edge, a gap past each, as AutoCAD 2021 draws it: "100" 5
            // wide put 20 past the end of a line 100 long has its line run on from 100 to 116.875 (on it), 123.125 (above it).
            // Words nearer an end than an arrowhead's length leave the line as it is.
            if (move == 1)
            {
                double reachEnd = onLine ? -half : half;

                if (t > length && t + reachEnd > length && (!zoned || t - half > length + arrow + NearZero))
                {
                    layout.Leader = new KeyValuePair<GeoPoint2, GeoPoint2>(q2, q1 + along * (t + reachEnd));
                    layout.Outside.Add(layout.Leader.Value);
                }
                else if (t < 0.0 && t - reachEnd < 0.0 && (!zoned || t + half < -arrow - NearZero))
                {
                    layout.Leader = new KeyValuePair<GeoPoint2, GeoPoint2>(q1 + along * (t - reachEnd), q1);
                    layout.Outside.Add(layout.Leader.Value);
                }
            }

            // Level words put by DIMTMOVE 2 over a slanting line break it where it runs through their box, grown by the gap, by the
            // chord through their middle, centred on what the line has of the box: "30" on a line at 30 degrees, its point 0.63
            // off it, breaks it 5.57 wide centred 0.15 on from the foot of the point, as AutoCAD 2021 draws it.
            if (levelHalf.HasValue)
            {
                GeoVector2 toBox = at - q1;
                chord = LineThroughBox(
                    along,
                    toBox,
                    width / 2.0 + gap,
                    height / 2.0 + gap,
                    out double enters,
                    out double leaves
                );
                chordMiddle = (enters + leaves) / 2.0;
                chord = chord && leaves > NearZero && enters < length - NearZero;
                half = levelHalf.Value;
            }

            double breakAt = chord ? chordMiddle : t;

            if (
                (levelHalf.HasValue || (move == 1 && turnedHalf.HasValue) ? chord : crossing)
                && (move == 2 || onLine)
                && !turnedOut
                && !covers
                && !(zoned && Straddles(breakAt, half, first, length - first))
            )
            {
                layout.Middle = chord ? q1 + along * chordMiddle : foot;
                layout.Break = half;
            }
        }

        /// <summary>
        /// How far AutoCAD 2021 moves the dimension line out along its normal for turned words past its end, which lie the way
        /// <paramref name="away"/> runs: the chord <paramref name="half"/> laid level, towards the right of the end (towards the
        /// way the line runs up where it is upright), puts the line its sine to the line's slope off the point's level.
        /// </summary>
        private static double Slide(GeoVector2 away, GeoVector2 along, double half) =>
            (
                away.X < -1E-9 ? -1.0
                : away.X > 1E-9 ? 1.0
                : away.Y < 0.0 ? -1.0
                : 1.0
            )
            * half
            * along.Y;

        /// <summary>The distance below which words are on an extension line, as AutoCAD 2021 reads their point.</summary>
        private const double NearZero = 1E-9;

        /// <summary>
        /// How far past upright a dimension line still reads from below, in radians: AutoCAD 2021 reads a line 60 long
        /// leaning 1E-5 past it from the bottom, one leaning 1E-4 from the top.
        /// </summary>
        private const double UprightSlack = 1E-6;

        /// <summary>
        /// Whether the length <paramref name="half"/> either side of <paramref name="centre"/> takes in one end of the line from
        /// <paramref name="from"/> to <paramref name="to"/> and not the other: AutoCAD 2021 leaves such a line whole.
        /// </summary>
        private static bool Straddles(double centre, double half, double from, double to) =>
            Takes(centre, half, from) != Takes(centre, half, to);

        /// <summary>Whether the length <paramref name="half"/> either side of <paramref name="centre"/> takes in <paramref name="at"/>, by more than the tolerance.</summary>
        private static bool Takes(double centre, double half, double at) =>
            centre - half < at - NearZero && centre + half > at + NearZero;

        /// <summary>Whether words turned to one angle run along a line at another, either way.</summary>
        private static bool Parallel(double words, double line) => Math.Abs(Math.Sin(words - line)) <= 1E-9;

        /// <summary>
        /// Half the length of a line through the middle of words, at an angle to them, that lies within their box grown by the
        /// gap: half their width and the gap for a line along them.
        /// </summary>
        private static double Chord(double width, double height, double gap, double turn)
        {
            double along = Math.Abs(Math.Cos(turn));
            double across = Math.Abs(Math.Sin(turn));
            double a = along > 1E-9 ? (width / 2.0 + gap) / along : double.MaxValue;
            double b = across > 1E-9 ? (height / 2.0 + gap) / across : double.MaxValue;
            return Math.Min(a, b);
        }

        /// <summary>
        /// Whether a line through the origin along <paramref name="way"/> runs through a box with sides along the axes, its
        /// middle at <paramref name="middle"/>, <paramref name="halfWidth"/> and <paramref name="halfHeight"/> either side of it,
        /// and where along the line it enters and leaves: a box 7.6 by 3.75 centred (-3, -5.2) is crossed by the line at 30
        /// degrees from -7.85 to -6.64.
        /// </summary>
        private static bool LineThroughBox(
            GeoVector2 way,
            GeoVector2 middle,
            double halfWidth,
            double halfHeight,
            out double enters,
            out double leaves
        )
        {
            enters = double.NegativeInfinity;
            leaves = double.PositiveInfinity;
            double[] direction = { way.X, way.Y };
            double[] centre = { middle.X, middle.Y };
            double[] half = { halfWidth, halfHeight };

            for (int i = 0; i < 2; i++)
            {
                if (Math.Abs(direction[i]) < 1E-12)
                {
                    if (Math.Abs(centre[i]) >= half[i])
                    {
                        return false;
                    }

                    continue;
                }

                double a = (centre[i] - half[i]) / direction[i];
                double b = (centre[i] + half[i]) / direction[i];
                enters = Math.Max(enters, Math.Min(a, b));
                leaves = Math.Min(leaves, Math.Max(a, b));
            }

            return leaves - enters > 1E-9;
        }

        /// <summary>
        /// How far the box of words, grown by the gap each side, reaches along a line at an angle to them: the width and the
        /// height of the box, each over the cosine and the sine of the turn.
        /// </summary>
        private static double Reach(double width, double height, double gap, double turn) =>
            (width + 2.0 * gap) * Math.Abs(Math.Cos(turn)) + (height + 2.0 * gap) * Math.Abs(Math.Sin(turn));

        /// <summary>
        /// The side of the dimension line words off it stand on, toward <paramref name="above"/> (1) or away from it (-1): above
        /// for DIMTAD 1 and JIS (3), below for 4, and for 2 on the side away from the points measured.
        /// </summary>
        private static double Side(int tad, GeoVector2 above, GeoPoint2 p1, GeoPoint2 p2, GeoPoint2 middle)
        {
            switch (tad)
            {
                case 2:
                    var measured = new GeoPoint2((p1.X + p2.X) / 2.0, (p1.Y + p2.Y) / 2.0);
                    return (middle - measured).X * above.X + (middle - measured).Y * above.Y < 0.0 ? -1.0 : 1.0;
                case 4:
                    return -1.0;
                default:
                    return 1.0;
            }
        }

        /// <summary>Takes the length of the line within <paramref name="half"/> of a point on it out of segments along it.</summary>
        private static List<KeyValuePair<GeoPoint2, GeoPoint2>> Broken(
            List<KeyValuePair<GeoPoint2, GeoPoint2>> segments,
            GeoPoint2 at,
            GeoVector2 along,
            double half
        )
        {
            var kept = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();

            foreach (KeyValuePair<GeoPoint2, GeoPoint2> segment in segments)
            {
                double s = (segment.Key - at).X * along.X + (segment.Key - at).Y * along.Y;
                double e = (segment.Value - at).X * along.X + (segment.Value - at).Y * along.Y;
                double low = Math.Min(s, e);
                double high = Math.Max(s, e);

                if (high <= -half || low >= half)
                {
                    kept.Add(segment);
                    continue;
                }

                GeoPoint2 lowPoint = s <= e ? segment.Key : segment.Value;
                GeoPoint2 highPoint = s <= e ? segment.Value : segment.Key;

                if (low < -half)
                {
                    kept.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(lowPoint, at - along * half));
                }

                if (high > half)
                {
                    kept.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(at + along * half, highPoint));
                }
            }

            return kept;
        }

        /// <summary>Whether the style draws oblique ticks of DIMTSZ instead of arrowheads (DIMTSZ &gt; 0).</summary>
        private static bool HasTicks(DxfDimStyleTableRecord style) => style.Dimtsz > 0.0;

        /// <summary>Whether both ends of a dimension line are ticks: those of DIMTSZ, or arrowhead blocks that are ticks.</summary>
        private static bool Ticked(DxfDimStyleTableRecord style) =>
            HasTicks(style)
            || (
                CadArrowheads.IsTick(ArrowOf(style, DxfDimArrowFlag.FirstArrow))
                && CadArrowheads.IsTick(ArrowOf(style, DxfDimArrowFlag.SecondArrow))
            );

        /// <summary>Effective arrowhead/tick size: 2 * DIMTSZ * scale when DIMTSZ &gt; 0, else DIMASZ * scale.</summary>
        private static double ArrowSize(DxfDimStyleTableRecord style, double scale) =>
            HasTicks(style) ? 2.0 * style.Dimtsz * scale : style.Dimasz * scale;

        /// <summary>The sizes of a picture: the style's times the scale of <paramref name="dimscale"/>, a DIMSCALE of nought or less drawn as 1.</summary>
        private static void Sizes(
            DxfDimStyleTableRecord style,
            double dimscale,
            double textHeight,
            out double scale,
            out double arrow,
            out double height,
            out double gap,
            out double offset,
            out double beyond
        )
        {
            scale = dimscale > 0.0 ? dimscale : 1.0;
            arrow = ArrowSize(style, scale);
            height = WordsHeight(style, textHeight, scale);
            gap = Math.Abs(style.Dimgap) * scale;
            offset = style.Dimexo * scale;
            beyond = style.Dimexe * scale;
        }

        /// <summary>
        /// The height of the words of a dimension in drawing units: the text style's own height where it has one, which
        /// AutoCAD 2021 writes as it is under any DIMSCALE (3 under DIMSCALE 2) and times the annotation scale of an
        /// annotative style (6 at 1:2); else <paramref name="textHeight"/> times the scale.
        /// </summary>
        private static double WordsHeight(DxfDimStyleTableRecord style, double textHeight, double scale)
        {
            double own = 0.0;

            try
            {
                own = style.Dimtxsty?.TextSize ?? 0.0;
            }
            catch (Exception)
            {
                // A style that names a text style that cannot be read has no height of its own.
            }

            if (!(own > 0.0))
            {
                return textHeight * scale;
            }

            return AnnotativeData.TryGetValue(style, out _) ? own * scale : own;
        }

        // The variables a dimension is drawn by are a copy of its style that does not say whether the style is annotative,
        // and the copy, in no drawing, cannot be told: those of an annotative one are kept here for WordsHeight.
        private static readonly ConditionalWeakTable<DxfDimStyleTableRecord, object> AnnotativeData =
            new ConditionalWeakTable<DxfDimStyleTableRecord, object>();

        private static void DrawnAnnotative(DxfDimStyleTableRecord data) => AnnotativeData.GetValue(data, _ => data);

        /// <summary>
        /// Where an extension line starts, as a distance along it from the point it is drawn from, the dimension line or arc
        /// <paramref name="length"/> away: DIMEXO off the point; under DIMFXLON, DIMFXL by the scale short of the dimension line,
        /// though no nearer the point than DIMEXO, nor than the dimension line where that is nearer still, as AutoCAD 2021 draws
        /// it. Points 50 below the line, DIMFXL 10 and DIMEXO 0.625 start at 40; DIMFXL 49.5 at 0.625; DIMFXL 49 at 1.
        /// </summary>
        private static double ExtensionStart(
            DxfDimStyleTableRecord style,
            double scale,
            double offset,
            double length
        ) => style.DimfxlenOn ? Math.Max(length - style.Dimfxlen * scale, Math.Min(offset, length)) : offset;

        /// <summary>A closed filled arrowhead with its tip at a point, pointing a way, a third as wide as long, as AutoCAD's.</summary>
        private static DxfEntity Arrowhead(GeoPoint2 tip, GeoVector2 way, double size)
        {
            GeoPoint2 back = tip - way * size;
            var side = new GeoVector2(-way.Y, way.X) * (size / 6.0);
            return Picture(new DxfSolid(P3(tip), P3(back + side), P3(back - side)));
        }

        /// <summary>
        /// The arrowhead of one end as the style draws it (DIMBLK, or DIMBLK1 and DIMBLK2 where DIMSAH parts them): an INSERT
        /// of the arrow's block at the tip, scaled by the size and turned to point the way, as AutoCAD 2021 draws it, where the
        /// drawing has the block (<c>_ArchTick</c>, or a user's). Closed filled where the style names none, and its shape drawn
        /// into the picture (<see cref="CadArrowheads"/>) where the drawing has no block of it.
        /// </summary>
        private static void AddArrow(
            List<DxfEntity> picture,
            DxfDimStyleTableRecord style,
            DxfDimArrowFlag which,
            GeoPoint2 tip,
            GeoVector2 way,
            double size,
            bool allowTicks = true
        )
        {
            CadStylePart end = which == DxfDimArrowFlag.FirstArrow ? CadStylePart.Arrow1 : CadStylePart.Arrow2;

            if (HasTicks(style))
            {
                if (allowTicks)
                {
                    double tickAngle = Readable(Math.Atan2(way.Y, way.X));
                    var tickWay = new GeoVector2(Math.Cos(tickAngle), Math.Sin(tickAngle));

                    foreach (DxfEntity part in CadArrowheads.Shape("_OBLIQUE", tip, tickWay, size))
                    {
                        // AutoCAD 2021 draws a tick as a line of the current linetype, not ByBlock as an arrowhead's block.
                        part.Linetype = "ByLayer";
                        picture.Add(Tag(Lined(part, style.Dimclrd, style.Dimlwd), end));
                    }
                }
                else
                {
                    picture.Add(Tag(Lined(Arrowhead(tip, way, size), style.Dimclrd, DxfLineWeight.ByLayer), end));
                }

                return;
            }

            string name = ArrowOf(style, which);
            DxfBlockTableRecord block = ArrowBlockOf(style, which);

            if (block != null)
            {
                var insert = new DxfBlockReference(P3(tip), block)
                {
                    ScaleFactors = new GeoVector3(size, size, size),
                    Rotation = Turned(Math.Atan2(way.Y, way.X)),
                };
                picture.Add(Tag(Lined(Picture(insert), style.Dimclrd, style.Dimlwd), end));
                return;
            }

            if (name.Length == 0)
            {
                picture.Add(Tag(Lined(Arrowhead(tip, way, size), style.Dimclrd, DxfLineWeight.ByLayer), end));
                return;
            }

            foreach (DxfEntity part in CadArrowheads.Shape(name, tip, way, size))
            {
                picture.Add(Tag(Lined(part, style.Dimclrd, style.Dimlwd), end));
            }
        }

        /// <summary>
        /// The block an arrowhead of a style is inserted as, as AutoCAD 2021 inserts it in the picture: a user arrow, or one of
        /// AutoCAD's own (<c>_ArchTick</c>) whose block the drawing has, with something in it. Null for closed filled, for
        /// none, for a block that is not in a drawing and for one that cannot be read.
        /// </summary>
        private static DxfBlockTableRecord ArrowBlockOf(DxfDimStyleTableRecord style, DxfDimArrowFlag which)
        {
            try
            {
                DxfBlockTableRecord block = NamedArrow(style, which);
                return
                    CadArrowheads.IsUser(block)
                    || (
                        block?.Handle != null
                        && ArrowOf(style, which).Length > 0
                        && System.Linq.Enumerable.Any(block, e => !e.IsErased)
                    )
                    ? block
                    : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The block name of an arrowhead of a style, upper case: empty for closed filled and for one that cannot be read.</summary>
        private static string ArrowOf(DxfDimStyleTableRecord style, DxfDimArrowFlag which)
        {
            try
            {
                return (NamedArrow(style, which)?.Name ?? string.Empty).ToUpperInvariant();
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        // The arrowhead block of one end. Under DIMSAH an end that names none takes DIMBLK's, as AutoCAD 2021 draws it: DIMBLK
        // _ARCHTICK, DIMBLK1 "." and DIMBLK2 _DOT give a tick at the first end and a dot at the second.
        private static DxfBlockTableRecord NamedArrow(DxfDimStyleTableRecord style, DxfDimArrowFlag which) =>
            style.GetArrow(which) ?? (style.Dimsah ? style.Dimblk : null);

        // Whether words stand between the two extension lines: where they do over the line, AutoCAD 2021 keeps the line of a
        // dimension that has one of its two halves suppressed and its arrowheads outside, as far as the words reach.
        private static bool Between(GeoPoint2 words, GeoPoint2 q1, GeoVector2 along, double span)
        {
            double t = Dot(Foot(words, q1, along, 0.0) - q1, along);
            return t >= -1E-9 && t <= span + 1E-9;
        }

        /// <summary>
        /// The lines of a linear dimension with DIMSD1 or DIMSD2 set whose words were put by hand or stand past an extension
        /// line, where they are not the halves <see cref="DimensionLine"/> leaves; null where those are right. AutoCAD 2021
        /// draws them so (measured on dimensions of 3400, 600, 250 and 100 with arrowheads of 50, under DIMTAD 0 and 1 and
        /// DIMTMOVE 0 to 2). Of a line 3400 long with words put past the second extension line and the line run on to them,
        /// DIMSD2 leaves one line from 50 to the words; DIMSD1 leaves the line run on and a piece from 3300 to 3350. With words
        /// off the line under DIMTMOVE 1 or 2, DIMSD1 leaves a piece from 3350 to 3400 and DIMSD2 the line from 50 to 3400.
        /// Both set leave no line at all. Ticks and arrowheads that take no room, level words on a landing and DIMJUST 1 to 4
        /// are left as they were. <paramref name="layout"/>'s lines outside are taken into what is returned.
        /// </summary>
        private static List<KeyValuePair<GeoPoint2, GeoPoint2>> SuppressedPieces(
            DxfDimStyleTableRecord style,
            LinearLayout layout,
            GeoPoint2 q1,
            GeoPoint2 q2,
            GeoVector2 along,
            double width,
            double gap,
            double arrow
        )
        {
            bool first = style.Dimsd1;
            bool second = style.Dimsd2;

            if (
                !(first || second)
                || style.Dimjust == 1
                || style.Dimjust > 2
                || layout.Landed
                || layout.ArrowsSuppressed
                || Ticked(style)
                || CadArrowheads.TakesNoRoom(ArrowOf(style, DxfDimArrowFlag.FirstArrow))
                || CadArrowheads.TakesNoRoom(ArrowOf(style, DxfDimArrowFlag.SecondArrow))
            )
            {
                return null;
            }

            var pieces = new List<KeyValuePair<GeoPoint2, GeoPoint2>>();
            double length = (q2 - q1).Length;
            double? t = layout.Put;

            void Add(double from, double to) =>
                pieces.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(q1 + along * from, q1 + along * to));

            // Whether a line outside is the short one an arrowhead turned out stands on.
            bool Tail(KeyValuePair<GeoPoint2, GeoPoint2> line)
            {
                double from = Dot(line.Key - q1, along);
                double to = Dot(line.Value - q1, along);
                return Math.Abs(Cross(line.Key - q1, along)) <= 1E-6
                    && Math.Abs(Cross(line.Value - q1, along)) <= 1E-6
                    && (
                        (Math.Abs(from + arrow) <= 1E-6 && Math.Abs(to + 2.0 * arrow) <= 1E-6)
                        || (Math.Abs(from - length - arrow) <= 1E-6 && Math.Abs(to - length - 2.0 * arrow) <= 1E-6)
                    );
            }

            // What stands outside but those, which the pieces are made of anew.
            void Keep()
            {
                foreach (KeyValuePair<GeoPoint2, GeoPoint2> line in layout.Outside)
                {
                    if (!Tail(line))
                    {
                        pieces.Add(line);
                    }
                }
            }

            // A leader, or the line run on to words past an end.
            bool run = layout.Outside.Exists(line => !Tail(line));
            // Words over the line by their point, between the extension lines and held by no leader.
            bool under =
                t.HasValue
                && layout.Lifted
                && style.Dimtmove != 2
                && layout.Break <= 0.0
                && layout.ArrowsInside
                && !run
                && t.Value >= -NearZero
                && t.Value <= length + NearZero;
            // Words break the line only between its ends.
            bool breaks = layout.Break > 0.0 && t >= -NearZero && t <= length + NearZero;
            bool free = layout.Over || (t.HasValue && style.Dimtmove != 0 && !under && !layout.TurnedOut && !breaks);
            bool placedPast = t.HasValue && style.Dimtmove == 0 && (t.Value < 0.0 || t.Value > length);
            bool fitPast = !t.HasValue && !layout.Over && layout.FitOutside && layout.ArrowsInside;

            if (first && second)
            {
                // Nothing at all.
            }
            else if (t.HasValue && !layout.ArrowsInside && !layout.TurnedOut && style.Dimtmove != 2)
            {
                // Arrowheads turned out, words put by hand under DIMTMOVE 0 and one half suppressed: past the suppressed
                // end one line runs from the other extension line on to them, and between the lines, over the line, from the
                // other extension line to their far side. The rest is left as it was.
                double reach = width / 2.0 + gap;

                if (style.Dimtmove != 0)
                {
                    return null;
                }

                pieces.AddRange(layout.Outside.Where(Tail));

                if (second ? t.Value > length + NearZero : t.Value < -NearZero)
                {
                    double far = t.Value;
                    bool found = false;

                    foreach (KeyValuePair<GeoPoint2, GeoPoint2> line in layout.Outside.Where(l => !Tail(l)))
                    {
                        double a = Dot(line.Key - q1, along);
                        double b = Dot(line.Value - q1, along);
                        far =
                            !found ? (second ? Math.Max(a, b) : Math.Min(a, b))
                            : second ? Math.Max(far, Math.Max(a, b))
                            : Math.Min(far, Math.Min(a, b));
                        found = true;
                    }

                    if (!found)
                    {
                        return null;
                    }

                    Add(second ? 0.0 : length, far);
                }
                else if (layout.Lifted && t.Value > NearZero && t.Value < length - NearZero)
                {
                    Add(second ? 0.0 : t.Value - reach, second ? t.Value + reach : length);
                }
                else
                {
                    return null;
                }
            }
            else if (free)
            {
                bool past = t.HasValue && t.Value > length + NearZero;
                bool before = !t.HasValue || t.Value < -NearZero;
                double tip = layout.ArrowsInside ? 0.0 : 2.0 * arrow;

                if (first && layout.ArrowsInside)
                {
                    Add(length - (past ? 2.0 * arrow : arrow), length - (past ? arrow : 0.0));
                }
                else if (first)
                {
                    Add(length, length + tip);
                    Add(length + arrow, length + 2.0 * arrow);
                }
                else if (layout.ArrowsInside)
                {
                    Add(arrow, length);

                    if (before)
                    {
                        Add(0.0, 2.0 * arrow);
                    }
                }
                else
                {
                    // Free words past the second end leave the first arrowhead its own short line, an arrowhead out.
                    double head = past && style.Dimtmove == 2 ? arrow : 0.0;
                    Add(-arrow - head, -head);
                    Add(0.0, length + tip);
                }

                // Under DIMTMOVE 1 the line is drawn whole again for the leader.
                if (
                    style.Dimtmove == 1
                    && run
                    && !layout.Outside.Exists(l => (l.Key - q1).Length <= 1E-6 && (l.Value - q2).Length <= 1E-6)
                )
                {
                    Add(0.0, length);
                }

                // The line run on to words past an end goes with that end's half.
                if (
                    layout.Leader.HasValue && (Dot(layout.Leader.Value.Key - q1, along) > length / 2.0 ? second : first)
                )
                {
                    layout.Outside.Remove(layout.Leader.Value);
                }

                Keep();
            }
            else if (layout.TurnedOut)
            {
                if (first)
                {
                    Add(-2.0 * arrow, length);
                    Add(length + arrow, length + 2.0 * arrow);
                }
                else
                {
                    Add(-2.0 * arrow, -arrow);
                }
            }
            else if (placedPast || fitPast)
            {
                if (!layout.Leader.HasValue)
                {
                    return null;
                }

                KeyValuePair<GeoPoint2, GeoPoint2> leader = layout.Leader.Value;
                double a = Dot(leader.Key - q1, along);
                double b = Dot(leader.Value - q1, along);
                bool atSecond = Math.Max(a, b) > length;
                double far = atSecond ? Math.Max(a, b) : Math.Min(a, b);
                bool own = atSecond ? second : first;

                // The words' own end suppressed: one line from the other arrowhead on to them. Past the first extension line
                // where the arrowheads fit the words' side is the first: a fitted dimension of DIMSD1 alone never gets here.
                if (own)
                {
                    Add(atSecond ? arrow : length - arrow, far);
                }
                else if (fitPast && atSecond)
                {
                    return null;
                }
                else
                {
                    pieces.Add(leader);
                    Add(atSecond ? length - 2.0 * arrow : arrow, atSecond ? length - arrow : 2.0 * arrow);
                }
            }
            else if (!t.HasValue && !layout.FitOutside && !layout.ArrowsInside && layout.Break > 0.0)
            {
                // Words between the extension lines with the arrowheads turned out.
                if (first)
                {
                    Add(length, length + 2.0 * arrow);
                    Add(length + arrow, length + 2.0 * arrow);
                }
                else
                {
                    Add(-2.0 * arrow, -arrow);
                }
            }
            else if (under)
            {
                // The half left reaches under the words, past an arrowhead's tip where they do.
                double reach = width / 2.0 + gap;

                if (first)
                {
                    Add(t.Value - reach, length - arrow);
                }
                else
                {
                    Add(arrow, t.Value + reach);
                }
            }
            else
            {
                return null;
            }

            layout.Outside.Clear();
            return pieces;
        }

        /// <summary>
        /// The dimension line between its two ends: whole, or the half of each end DIMSD1 or DIMSD2 leaves; run on past an end
        /// by DIMDLE where that end is a tick, as AutoCAD runs it. Where the arrowheads stand inside, the line starts at the back
        /// of each, <paramref name="arrow"/> in from its tip, but for one that takes no room (<see cref="CadArrowheads.TakesNoRoom"/>).
        /// </summary>
        private static void DimensionLine(
            List<KeyValuePair<GeoPoint2, GeoPoint2>> segments,
            DxfDimStyleTableRecord style,
            GeoPoint2 q1,
            GeoPoint2 q2,
            GeoVector2 along,
            double scale,
            double arrow,
            GeoPoint2? splitFirst = null,
            GeoPoint2? splitSecond = null,
            bool extendFirst = true,
            bool extendSecond = true
        )
        {
            double dle = Math.Max(0.0, style.Dimdle) * scale;
            bool hasTicks = HasTicks(style);
            string firstName = ArrowOf(style, DxfDimArrowFlag.FirstArrow);
            string secondName = ArrowOf(style, DxfDimArrowFlag.SecondArrow);
            bool tickFirst = (hasTicks || CadArrowheads.IsTick(firstName)) && dle > 0.0 && extendFirst;
            bool tickSecond = (hasTicks || CadArrowheads.IsTick(secondName)) && dle > 0.0 && extendSecond;
            GeoPoint2 a =
                tickFirst ? q1 - along * dle
                : hasTicks || CadArrowheads.TakesNoRoom(firstName) ? q1
                : q1 + along * arrow;
            GeoPoint2 b =
                tickSecond ? q2 + along * dle
                : hasTicks || CadArrowheads.TakesNoRoom(secondName) ? q2
                : q2 - along * arrow;
            bool first = !style.Dimsd1;
            bool second = !style.Dimsd2;
            var middle = new GeoPoint2((q1.X + q2.X) / 2.0, (q1.Y + q2.Y) / 2.0);

            if (first && second)
            {
                segments.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(a, b));
            }
            else if (first)
            {
                GeoPoint2 fromFirst = tickFirst ? q1 : a;

                if (tickFirst)
                {
                    segments.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(q1, q1 - along * dle));
                }

                GeoPoint2 stop = splitFirst ?? middle;
                // The words may reach past where the suppressed arrowhead would have stood, as AutoCAD 2021 lets them.
                double limit = Dot(q2 - fromFirst, along);
                double run = Math.Min(Dot(stop - fromFirst, along), limit);

                if (run > 1E-12)
                {
                    segments.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(fromFirst, fromFirst + along * run));
                }
            }
            else if (second)
            {
                GeoPoint2 toSecond = tickSecond ? q2 : b;

                if (tickSecond)
                {
                    segments.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(q2, q2 + along * dle));
                }

                GeoPoint2 start = splitSecond ?? middle;
                double limit = Dot(toSecond - q1, along);
                double from = Math.Max(Dot(start - q1, along), 0.0);

                if (limit - from > 1E-12)
                {
                    segments.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(q1 + along * from, toSecond));
                }
            }
        }

        /// <summary>
        /// Leaves the parts of a picture with no lineweight (ByLayer, no group 370) where the drawing is older than R2000 (AC1015), which has no
        /// lineweights: a dimension made in a drawing of R12, or of no version, takes none, not even ByBlock.
        /// </summary>
        internal static void DropLineweights(DxfFile file, List<DxfEntity> picture)
        {
            if (file.Supports(1015))
            {
                return;
            }

            foreach (DxfEntity entity in picture)
            {
                entity.Item.Lineweight = null;
            }
        }

        /// <summary>
        /// Gives a part of the picture the colour, lineweight and linetype of the style (DIMCLRD, DIMLWD, DIMLTYPE; DIMCLRE,
        /// DIMLWE, DIMLTEX1/DIMLTEX2 for the extension lines) as AutoCAD 2021 writes them into a dimension's block: ByBlock,
        /// the default, is written too (colour 62 = 0, lineweight 370 = -2, linetype BYBLOCK), so a red dimension's lines are
        /// red whatever its layer's colour. A linetype the style does not name leaves the part ByLayer.
        /// </summary>
        private static T Lined<T>(
            T entity,
            DxfColor color,
            DxfLineWeight weight,
            DxfLinetypeTableRecord linetype = null
        )
            where T : DxfEntity
        {
            entity.Color = color ?? DxfColor.ByBlock;
            entity.LineWeight = weight;

            if (linetype != null && !string.IsNullOrEmpty(linetype.Name))
            {
                entity.Linetype = linetype.Name;
            }

            return entity;
        }

        /// <summary>The words of the dimension: an MTEXT in the style's text style (DIMTXSTY) and text colour (DIMCLRT), centred on its point.</summary>
        private static DxfEntity Words(
            DxfDimStyleTableRecord style,
            GeoPoint2 at,
            double angle,
            double height,
            string words,
            double scale
        )
        {
            var text = new DxfMText
            {
                Location = P3(at),
                TextHeight = height > 0.0 ? height : 2.5 * scale,
                Attachment = DxfAttachmentPoint.MiddleCenter,
                Contents = BlockWords(style, words),
            };
            text.Rotation = angle < 0.0 ? angle + 2.0 * Math.PI : angle;
            string textStyle = null;

            try
            {
                textStyle = style.Dimtxsty?.Name;
            }
            catch (Exception)
            {
                textStyle = null;
            }

            if (
                !string.IsNullOrEmpty(textStyle)
                && !string.Equals(textStyle, text.TextStyleName, StringComparison.OrdinalIgnoreCase)
            )
            {
                text.TextStyleName = textStyle;
            }

            Picture(text);
            DxfColor color = style.Dimclrt;

            if (color != null && !color.IsByBlock)
            {
                text.Color = color;
            }

            return Tag(text, CadStylePart.Text);
        }

        /// <summary>
        /// The words as the MTEXT of a dimension's block holds them: after the alignment code of DIMTOLJ, <c>\A1;60.00</c> for
        /// the 1 of most styles and nothing for 0, as AutoCAD 2021 writes them. With a tolerance or limits
        /// (<c>DIMTOL</c>, <c>DIMLIM</c>) the words already begin with the code, and are kept.
        /// </summary>
        internal static string BlockWords(DxfDimStyleTableRecord style, string words)
        {
            if (words == null || style.Dimtol || style.Dimlim)
            {
                return words;
            }

            int just = style.Dimtolj;
            return just == 1 || just == 2 ? "\\A" + just.ToString(CultureInfo.InvariantCulture) + ";" + words : words;
        }

        /// <summary>
        /// Dresses the words of a picture as the dimension's variables say, as AutoCAD 2021 writes them into its block: DIMTFILL's
        /// mask behind them, the MTEXT's background 1.25 times their height, of the drawing's background for 1 (written as the
        /// index 9 and 200,200,200, as AutoCAD writes it) and of DIMTFILLCLR for 2 (by layer where it is by layer or by block);
        /// and under DIMTXTDIRECTION the words turned half round, as a dimension reading from right to left has them, a level
        /// one's at 180 degrees and an upright one's at 270, where they stand unchanged.
        /// </summary>
        internal static void Dressed(DxfDimStyleTableRecord style, List<DxfEntity> picture)
        {
            int fill = style.Dimtfill;
            DxfColor colour = fill == 2 ? style.Dimtfillclr : null;
            bool backward = style.Dimtxtdirection;

            foreach (DxfEntity entity in picture)
            {
                if (!(entity is DxfMText words))
                {
                    continue;
                }

                if (backward)
                {
                    words.Rotation = Turned(words.Rotation + Math.PI);
                }

                if (fill != 1 && fill != 2)
                {
                    continue;
                }

                words.BackgroundFill = true;
                words.BackgroundScaleFactor = 1.25;
                Tag(words, CadStylePart.TextFill);

                if (fill == 1)
                {
                    words.UseBackgroundColor = true;
                    words.BackgroundFillColor = DxfColor.OfRgb(0xC8C8C8, null, 9);
                }
                else if (colour != null && !colour.IsByBlock)
                {
                    words.BackgroundFillColor = colour;
                }
            }
        }

        /// <summary>
        /// Writes into a dimension the middle of its words (group 11), where they stand at their default place, and its
        /// measurement (42, scaled by DIMLFAC for lengths — negative factor taken as its magnitude in paper space and 1 in model
        /// space, unrounded by DIMRND, unchanged on angles), as AutoCAD 2021 writes them with the block it draws: a DIMLINEAR of
        /// 0,0 to 100,0 with its line 20 above and DIMTAD 0 has 50,20 and 100 (or 50 with DIMLFAC 0.5). Words of a linear
        /// dimension the fit moves past a leader under DIMTMOVE 1 are written by their start instead, level with their middle:
        /// the "0.5000" of a continued dimension of 0.5 in acad.dwt's Standard, its middle at (100.8933, 20.4088), writes
        /// (100.52, 20.4088). A dimension whose words were put somewhere keeps their point.
        /// </summary>
        private static void Recorded(DxfDimension dimension, List<DxfEntity> picture)
        {
            if (dimension.UsingDefaultTextPosition)
            {
                // A radius or a diameter at its default place is recorded by the middle of its words, as its command records
                // it, not by the point of the line they stand by; words parted in two by \X are recorded by that point.
                GeoPoint3? recorded =
                    (dimension is DxfRadialDimension || dimension is DxfDiametricDimension)
                    && picture.FindAll(e => e is DxfMText).Count == 1
                        ? picture.Find(e => e is DxfMText) is DxfMText one
                            ? one.Location
                            : (GeoPoint3?)null
                        : RecordedPoint(picture);

                if (recorded.HasValue)
                {
                    dimension.TextPosition = recorded.Value;
                    dimension.UsingDefaultTextPosition = true;
                }

                UpdateFittedArcPoint(dimension, picture);
            }

            AngularDefinitionPoints(dimension, picture);
            double measured = dimension.RecordedMeasurement;

            if (!double.IsNaN(measured) && !double.IsInfinity(measured))
            {
                dimension.WriteMeasurement(measured);
            }
        }

        /// <summary>
        /// The points of an angle's picture on the Defpoints layer, those its record holds, as AutoCAD 2021 writes them: the
        /// vertex, the two points measured and the arc point of a 3-point angle or an arc length; the arc point and the ends of
        /// both lines of a 2-line one. The arc point is the one just recorded, not the one the words stand by: words of an arc
        /// length put by hand leave the point where the record has it.
        /// </summary>
        private static void AngularDefinitionPoints(DxfDimension dimension, List<DxfEntity> picture)
        {
            GeoPoint3[] points;

            switch (dimension)
            {
                case DxfPoint3AngularDimension three:
                    points = new[] { three.CenterPoint, three.XLine1Point, three.XLine2Point, three.ArcPoint };
                    break;
                case DxfLineAngularDimension2 two:
                    points = new[] { two.ArcPoint, two.XLine2Start, two.XLine1Start, two.XLine1End, two.XLine2End };
                    break;
                case DxfArcDimension length:
                    points = new[] { length.CenterPoint, length.XLine1Point, length.XLine2Point, length.ArcPoint };
                    break;
                default:
                    return;
            }

            picture.RemoveAll(e => e is DxfDBPoint);
            foreach (GeoPoint3 point in points)
            {
                picture.Add(Definition(P2(point)));
            }
        }

        /// <summary>
        /// Updates an angular or arc length dimension's default arc point (group 10) between one third and two thirds of
        /// its sweep when <see cref="Redraw(DxfDimension, DxfDatabase, HashSet{string}, Action)"/> changes whether the words fit
        /// between the extension lines, matching AutoCAD 2021 on <c>-DIMSTYLE Apply</c>, <c>DIMOVERRIDE</c>, and
        /// <c>DIMTEDIT</c> justification.
        /// </summary>
        private static void UpdateFittedArcPoint(DxfDimension dimension, List<DxfEntity> picture)
        {
            switch (dimension)
            {
                case DxfArcDimension arcLength:
                {
                    GeoPoint3? fitted = FittedArcPoint(arcLength.ArcPoint, picture);

                    if (fitted.HasValue)
                    {
                        arcLength.ArcPoint = fitted.Value;
                    }

                    break;
                }
                case DxfPoint3AngularDimension three:
                {
                    GeoPoint3? fitted = FittedArcPoint(three.ArcPoint, picture);

                    if (fitted.HasValue)
                    {
                        three.ArcPoint = fitted.Value;
                    }

                    break;
                }
                case DxfLineAngularDimension2 two:
                {
                    GeoPoint3? fitted = FittedArcPoint(two.ArcPoint, picture);

                    if (fitted.HasValue)
                    {
                        two.ArcPoint = fitted.Value;
                    }

                    break;
                }
            }
        }

        /// <summary>The point a picture's words are recorded by (group 11): their start where one was kept, else their middle; null with no words.</summary>
        private static GeoPoint3? RecordedPoint(List<DxfEntity> picture)
        {
            foreach (DxfEntity entity in picture)
            {
                if (entity is DxfMText words)
                {
                    return WordsStarts.TryGetValue(words, out StrongBox<GeoPoint3> start)
                        ? start.Value
                        : words.Location;
                }
            }

            return null;
        }

        private static DxfEntity Definition(GeoPoint2 at) =>
            Tag(Picture(new DxfDBPoint(P3(at)) { Layer = "Defpoints" }), CadStylePart.DefinitionPoint);

        private static T Picture<T>(T entity)
            where T : DxfEntity
        {
            entity.Color = DxfColor.ByBlock;
            return entity;
        }

        /// <summary>
        /// The height of the text of a dimension to be made, before the style's scale: the host's default where it gives one
        /// ("dim.text.height"), else the style's DIMTXT.
        /// </summary>
        private static double TextHeight(CadCommandContext c, DxfDimStyleTableRecord style) =>
            c.Remembered("dim.text.height", style.Dimtxt);

        /// <summary>
        /// The DIMSCALE a dimension to be made is drawn by, as AutoCAD 2021 takes it: the drawing's current one, its header's
        /// <c>$DIMSCALE</c>, and not its style's, where it is above nought; with nought, one over the scale of the viewport
        /// model space is worked through (2 through one of 1:2), else 1, as a leader takes it. <c>Place</c> writes it as an
        /// override where it is not the style's. DIMSCALE 100 typed with the style's 1 draws arrowheads of 2.5 as 250.
        /// </summary>
        private static double Dimscale(CadCommandContext c) => AnnotationDimscale(c, null) ?? LeaderScale(c);

        /// <summary>
        /// The DIMSCALE a dimension drawn by <paramref name="style"/> is drawn by: the style's, where it is above nought, as
        /// <see cref="DimStyle"/> gives the current one and a row its base's (DIMCONTINUE from a dimension of DIMSCALE 2 draws
        /// at 2 whatever is current); else one over the annotation scale where that style is annotative, else as
        /// <see cref="Dimscale"/>.
        /// </summary>
        private static double DrawnScale(CadCommandContext c, DxfDimStyleTableRecord style) =>
            style.Dimscale > 0.0 ? style.Dimscale : AnnotationDimscale(c, style) ?? LeaderScale(c);

        /// <summary>Whether DIMASSOC is 0 (create exploded dimension entities directly in space).</summary>
        private static bool IsExplodedDim(CadCommandContext c) => c.Database.DimAssoc == 0;

        /// <summary>Appends every entity handle added by a dimension placement edit to <paramref name="added"/>.</summary>
        private static void CollectAdded(CadEditResult result, List<string> added)
        {
            if (added == null || result == null || !result.Succeeded)
            {
                return;
            }

            foreach (CadEditRecord record in result.Records)
            {
                if (record.Kind == CadEditRecordKind.Added && !string.IsNullOrEmpty(record.Handle))
                {
                    added.Add(record.Handle);
                }
            }
        }

        /// <summary>
        /// Adds a dimension with its picture to the space: the picture appended to an anonymous block *D, which the block
        /// table names as AutoCAD names its own (*D1, *D2), and given to the dimension as its block, and each variable it is
        /// drawn by (<paramref name="style"/>, the text height given) written as an override where it is not its style's;
        /// the variable of the group <paramref name="first"/> written before the rest, and that of <paramref name="always"/>
        /// written whatever the style has, as AutoCAD 2021's DIMCONTINUE writes DIMTMOVE and DIMJOGGED DIMJOGANG. The dimension
        /// goes on the current layer, or DIM's LAyer; on <paramref name="onLayer"/> where one is given, as a row goes on its
        /// base's. Under DIMASSOC 0 (when <paramref name="allowExplode"/> is true), appends the non-Defpoints picture entities
        /// directly to the space on the target layer with ByBlock properties resolved to ByLayer.
        /// </summary>
        private static CadEditResult Place(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            double textHeight,
            DxfDimension dimension,
            List<DxfEntity> picture,
            int first = 0,
            int always = 0,
            string onLayer = null,
            bool allowExplode = true
        )
        {
            CadSpace space = c.Space;
            string layer = onLayer ?? c.Session.DimLayer;
            double scale = DrawnScale(c, style);
            Dressed(style, picture);
            ToElevation(c, dimension, picture);

            if (allowExplode && IsExplodedDim(c))
            {
                return c.Apply(null, s =>
                {
                    // The parts take what the dimension would have had: the current layer, or DIM's, and the current
                    // colour, linetype and lineweight, as AutoCAD 2021 gives them.
                    CurrentIn(s.Database, dimension);
                    dimension.Layer =
                        !string.IsNullOrEmpty(layer) && s.Database.LayerTable.Has(layer) ? layer : s.Database.Clayer;
                    // In a turned UCS the parts are those of the dimension drawn there, its words level with its axes.
                    List<DxfEntity> drawn = IsTurned(c.Session.Ucs)
                        ? DrawnThere(c, s.Database, space, style, dimension, picture, textHeight, scale, first, always)
                        : picture;
                    List<DxfEntity> parts = drawn
                        .Where(e =>
                            !(
                                e is DxfDBPoint
                                && string.Equals(e.Layer, "Defpoints", StringComparison.OrdinalIgnoreCase)
                            )
                        )
                        .ToList();

                    foreach (DxfEntity entity in parts)
                    {
                        entity.Layer = dimension.Layer;

                        if (entity.Color == null)
                        {
                            entity.Color = DxfColor.ByBlock;
                        }
                    }

                    TakeFromDimension(dimension, style, parts);

                    // A current linetype goes over the style's, which EXPLODE keeps (AutoCAD 2021, DIMLTYPE CENTER and
                    // ByLayer under CELTYPE HIDDEN: every part HIDDEN).
                    bool current = !string.Equals(dimension.Linetype, "ByLayer", StringComparison.OrdinalIgnoreCase);

                    foreach (DxfEntity entity in parts)
                    {
                        if (current)
                        {
                            entity.Linetype = dimension.Linetype;
                        }

                        space.Block.AppendEntity(entity);
                        s.Added(space, entity);
                    }
                });
            }

            return c.Apply(null, s =>
            {
                var block = new DxfBlockTableRecord { Name = "*D" };
                s.Database.BlockTable.Add(block);
                DropLineweights(s.Database.File, picture);

                foreach (DxfEntity entity in picture)
                {
                    if (entity.Layer == null || entity.Layer.Length == 0)
                    {
                        entity.Layer = "0";
                    }

                    block.AppendEntity(entity);
                }

                DxfDimStyleTableRecord named = s.Database.DimStyleTable.Has(style.Name)
                    ? s.Database.DimStyleTable[style.Name]
                    : NamedDimStyle(c);
                dimension.DimensionStyle = named;
                dimension.DimBlock = block;
                dimension.Layer = s.Database.Clayer;
                space.Block.AppendEntity(dimension);
                CurrentIn(s.Database, dimension);

                // DIM's Layer (AutoCAD's DIMLAYER) creates a missing valid layer with default properties on placement,
                // as AutoCAD 2021 does (04-detail-check:479-494, 05-round2:51-74); a row's base layer is used when present.
                if (!string.IsNullOrEmpty(onLayer))
                {
                    if (s.Database.LayerTable.Has(onLayer))
                    {
                        dimension.Layer = s.Database.LayerTable[onLayer].Name;
                    }
                }
                else if (
                    !string.IsNullOrEmpty(layer)
                    && (s.Database.LayerTable.Has(layer) || CadLayerEditor.IsLayerName(layer))
                )
                {
                    dimension.Layer = CadCenterMarks.LayerFor(s.Database, layer);
                }

                // Each variable the picture is drawn by other than the style's is an override, as AutoCAD 2021 writes them, so
                // that a CAD drawing the dimension again from its variables draws it as its picture has it.
                Override(
                    dimension,
                    named,
                    style,
                    named.Annotative == DxfAnnotativeStates.True && dimension.CanHoldDimensionContexts()
                        ? named.Dimscale
                        : scale,
                    textHeight,
                    first,
                    always
                );
                Recorded(dimension, picture);
                RenewDefinitionPoints(dimension, block, picture);
                TurnWithUcs(c, s.Database, dimension);
                MakeAnnotativeAsStyled(c, dimension, named);

                if (!string.IsNullOrEmpty(dimension.DimensionText) && dimension.DimensionText.Contains("%<\\"))
                {
                    CadFields.Set(dimension, dimension.DimensionText, FieldContext(c.Session, CadFieldContexts.Demand));
                }

                s.Added(space, dimension);
            });
        }

        /// <summary>
        /// Gives the block of an angle or an arc length just made the points on Defpoints that <see cref="Recorded"/> wrote,
        /// those AutoCAD 2021 writes: a 3-point angle of (80, 0) and (56.569, 56.569) about (0, 0) with its arc 60 out has
        /// the vertex, the two points and the arc point (57.956, 15.529), not the ends of its arc.
        /// </summary>
        private static void RenewDefinitionPoints(
            DxfDimension dimension,
            DxfBlockTableRecord block,
            List<DxfEntity> picture
        )
        {
            if (
                !(
                    dimension is DxfPoint3AngularDimension
                    || dimension is DxfLineAngularDimension2
                    || dimension is DxfArcDimension
                )
            )
            {
                return;
            }

            foreach (DxfDBPoint old in block.OfType<DxfDBPoint>().ToList())
            {
                old.Erase();
            }

            foreach (DxfDBPoint point in picture.OfType<DxfDBPoint>())
            {
                if (string.IsNullOrEmpty(point.Layer))
                {
                    point.Layer = "0";
                }

                block.AppendEntity(point);
            }
        }

        /// <summary>
        /// Puts a new dimension, made on the floor, where AutoCAD 2021 has it: its line, words and picture at the elevation
        /// drawn at (the UCS origin's height and ELEVATION), the origins of its extension lines at the heights of the points
        /// given for them (typed 0,0,3 under a UCS 5 up: 8), an ordinate's datum at the UCS origin.
        /// </summary>
        private static void ToElevation(CadCommandContext c, DxfDimension dimension, List<DxfEntity> picture)
        {
            double elevation = DrawingElevation(c);

            // The two lines an angular dimension is made of are already at their own heights, which it keeps.
            var lines = dimension as DxfLineAngularDimension2;
            (GeoPoint3, GeoPoint3, GeoPoint3, GeoPoint3)? kept =
                lines == null ? null : (lines.XLine1Start, lines.XLine1End, lines.XLine2Start, lines.XLine2End);

            if (elevation != 0.0)
            {
                GeoTransform3 lift = GeoTransform3.Translation(new GeoVector3(0.0, 0.0, elevation));
                dimension.TransformBy(lift);

                foreach (DxfEntity part in picture)
                {
                    part.TransformBy(lift);
                }
            }

            GeoPoint3 AtHeight(GeoPoint3 point)
            {
                for (int i = c.PointHeights.Count - 1; i >= 0; i--)
                {
                    GeoPoint3 given = c.PointHeights[i];

                    if (
                        Math.Abs(given.X - point.X) <= c.Session.Tolerance.EqualPoint
                        && Math.Abs(given.Y - point.Y) <= c.Session.Tolerance.EqualPoint
                    )
                    {
                        return new GeoPoint3(point.X, point.Y, given.Z);
                    }
                }

                return point;
            }

            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                    rotated.XLine1Point = AtHeight(rotated.XLine1Point);
                    rotated.XLine2Point = AtHeight(rotated.XLine2Point);
                    break;
                case DxfAlignedDimension aligned:
                    aligned.XLine1Point = AtHeight(aligned.XLine1Point);
                    aligned.XLine2Point = AtHeight(aligned.XLine2Point);
                    break;
                case DxfPoint3AngularDimension three:
                    three.XLine1Point = AtHeight(three.XLine1Point);
                    three.XLine2Point = AtHeight(three.XLine2Point);
                    three.CenterPoint = AtHeight(three.CenterPoint);
                    break;
                case DxfLineAngularDimension2 angle:
                    (angle.XLine1Start, angle.XLine1End, angle.XLine2Start, angle.XLine2End) = kept.Value;
                    break;
                // A radius, a diameter and an arc length stand at the height of the circle they are of.
                case DxfRadialDimension radial:
                    radial.Center = AtHeight(radial.Center);
                    radial.ChordPoint = new GeoPoint3(radial.ChordPoint.X, radial.ChordPoint.Y, radial.Center.Z);
                    break;
                case DxfDiametricDimension diametric:
                    var middle = new GeoPoint3(
                        (diametric.ChordPoint.X + diametric.FarChordPoint.X) / 2.0,
                        (diametric.ChordPoint.Y + diametric.FarChordPoint.Y) / 2.0,
                        diametric.ChordPoint.Z
                    );
                    double height = AtHeight(middle).Z;
                    diametric.ChordPoint = new GeoPoint3(diametric.ChordPoint.X, diametric.ChordPoint.Y, height);
                    diametric.FarChordPoint = new GeoPoint3(
                        diametric.FarChordPoint.X,
                        diametric.FarChordPoint.Y,
                        height
                    );
                    break;
                case DxfArcDimension length:
                    length.CenterPoint = AtHeight(length.CenterPoint);
                    double at = length.CenterPoint.Z;
                    length.XLine1Point = new GeoPoint3(length.XLine1Point.X, length.XLine1Point.Y, at);
                    length.XLine2Point = new GeoPoint3(length.XLine2Point.X, length.XLine2Point.Y, at);
                    break;
                case DxfOrdinateDimension ordinate:
                    ordinate.Origin = new GeoPoint3(ordinate.Origin.X, ordinate.Origin.Y, c.Session.Ucs.Origin.Z);
                    ordinate.DefiningPoint = AtHeight(ordinate.DefiningPoint);
                    ordinate.LeaderEndPoint = AtHeight(ordinate.LeaderEndPoint);
                    break;
            }
        }

        // The heights of an object picked to dimension, which its dimension's points stand at, as AutoCAD 2021 keeps them: a
        // line from (0, 0, 7) to (50, 0, 9) has its origins at 7 and 9 and the line at the elevation.
        private static void KeepObjectHeights(CadCommandContext c, DxfEntity picked)
        {
            switch (picked)
            {
                case DxfLine line:
                    c.PointHeights.Add(line.StartPoint);
                    c.PointHeights.Add(line.EndPoint);
                    break;
                case DxfCircle circle:
                    c.PointHeights.Add(circle.Center);
                    break;
                case DxfArc arc:
                    c.PointHeights.Add(arc.Center);
                    c.PointHeights.Add(arc.StartPoint);
                    c.PointHeights.Add(arc.EndPoint);
                    break;
                case DxfPolyline polyline:
                    for (int i = 0; i < polyline.NumberOfVertices; i++)
                    {
                        c.PointHeights.Add(polyline.GetPoint3dAt(i));
                    }

                    break;
                case DxfPolyline3d path:
                    foreach (DxfPolylineVertex3d vertex in path)
                    {
                        c.PointHeights.Add(vertex.Position);
                    }

                    break;
            }
        }

        // The ends of a picked circle's diameter stand at its height, as the points of any picked object do.
        private static void KeepCircleHeights(CadCommandContext c, DxfCircle circle, GeoPoint2 p1, GeoPoint2 p2)
        {
            c.PointHeights.Add(new GeoPoint3(p1.X, p1.Y, circle.Center.Z));
            c.PointHeights.Add(new GeoPoint3(p2.X, p2.Y, circle.Center.Z));
        }

        // The origins of a dimension a row goes on from, whose heights the next one takes over.
        private static void KeepOrigins(CadCommandContext c, DxfDimension from)
        {
            switch (from)
            {
                case DxfRotatedDimension rotated:
                    c.PointHeights.Add(rotated.XLine1Point);
                    c.PointHeights.Add(rotated.XLine2Point);
                    break;
                case DxfAlignedDimension aligned:
                    c.PointHeights.Add(aligned.XLine1Point);
                    c.PointHeights.Add(aligned.XLine2Point);
                    break;
                case DxfPoint3AngularDimension three:
                    c.PointHeights.Add(three.XLine1Point);
                    c.PointHeights.Add(three.XLine2Point);
                    c.PointHeights.Add(three.CenterPoint);
                    break;
            }
        }

        /// <summary>Whether a new dimension is drawn along the axes of a UCS turned about Z (see <see cref="TurnWithUcs"/>).</summary>
        private static bool IsTurned(CadUcs ucs) => ucs.IsPlanar && Math.Abs(Math.Sin(ucs.Angle / 2.0)) > 1E-9;

        /// <summary>
        /// Copies of the picture a dimension would have in a turned UCS, for one DIMASSOC 0 makes as parts: the dimension is
        /// put into the drawing, drawn there as <see cref="TurnWithUcs"/> draws it, and taken out again with its block.
        /// </summary>
        private static List<DxfEntity> DrawnThere(
            CadCommandContext c,
            DxfDatabase database,
            CadSpace space,
            DxfDimStyleTableRecord style,
            DxfDimension dimension,
            List<DxfEntity> picture,
            double textHeight,
            double scale,
            int first,
            int always
        )
        {
            var block = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(block);
            DxfDimStyleTableRecord named = database.DimStyleTable.Has(style.Name)
                ? database.DimStyleTable[style.Name]
                : NamedDimStyle(c);
            dimension.DimensionStyle = named;
            dimension.DimBlock = block;
            space.Block.AppendEntity(dimension);
            Override(dimension, named, style, scale, textHeight, first, always);
            Recorded(dimension, picture);
            TurnWithUcs(c, database, dimension);
            List<DxfEntity> drawn = block.Count() == 0 ? picture : block.Select(e => (DxfEntity)e.Clone()).ToList();
            dimension.Erase();
            block.Erase();
            return drawn;
        }

        /// <summary>
        /// Writes group 51 of a dimension made in a turned UCS, as AutoCAD 2021 writes it, and draws its picture again along
        /// that system's axes, so that its words read as they do there: a UCS turned 160 degrees writes 200. The words' turn of
        /// DIMTEDIT Angle (53), given in the UCS, keeps the direction it is drawn in. An ordinate dimension writes its own.
        /// </summary>
        private static void TurnWithUcs(CadCommandContext c, DxfDatabase database, DxfDimension dimension)
        {
            CadUcs ucs = c.Session.Ucs;

            if (dimension is DxfOrdinateDimension || !IsTurned(ucs))
            {
                return;
            }

            double horizontal = WholeTurnRadians(-ucs.Angle);

            if (dimension.TextRotation != 0.0)
            {
                dimension.TextRotation = WholeTurnRadians(dimension.TextRotation + horizontal);
            }

            dimension.HorizontalRotation = horizontal;
            Redraw(dimension, database);
        }

        /// <summary>
        /// Writes every variable a new dimension is drawn by where it is not its style's, as AutoCAD 2021 writes them, in the
        /// order of their groups as a leader's (see <see cref="VariablesByGroup"/>): DIMSCALE (40) as the scale it is drawn by,
        /// DIMASZ (41), DIMEXO (42), DIMTAD (77), DIMTXT (140) as the text height given, DIMGAP (147), DIMCLRD (176), DIMCLRT
        /// (178), DIMDEC (271), DIMBLK (342, <c>1005</c> and the handle of <c>_Dot</c>), DIMLWD (371) and each other. A variable
        /// the drawing's version cannot hold is left out, as SAVEAS leaves it. The variable of the group <paramref name="first"/>
        /// goes before the rest (DIMCONTINUE's DIMTMOVE: <c>279 41 176</c>), and that of <paramref name="always"/> is written
        /// even where it is the style's (DIMJOGGED's DIMJOGANG, 50).
        /// </summary>
        private static void Override(
            DxfDimension dimension,
            DxfDimStyleTableRecord style,
            DxfDimStyleTableRecord drawn,
            double scale,
            double textHeight,
            int first,
            int always
        )
        {
            var order = new List<DxfDimVariable>(VariablesByGroup);
            int lead = first == 0 ? -1 : order.FindIndex(v => v.Code == first);

            if (lead > 0)
            {
                DxfDimVariable moved = order[lead];
                order.RemoveAt(lead);
                order.Insert(0, moved);
            }

            foreach (DxfDimVariable variable in order)
            {
                object wanted =
                    variable.Code == 40 ? scale
                    : variable.Code == 140 ? textHeight
                    : drawn.Get(variable);

                if (variable.Code == always)
                {
                    try
                    {
                        dimension.WriteOverride(variable, wanted);
                    }
                    catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
                    {
                        GeometryHelperLog.Debug(
                            "DIM: the override of " + variable.Name.ToUpperInvariant() + " is left out: " + e.Message
                        );
                    }

                    continue;
                }

                if (
                    wanted == null && variable.Kind == DxfDimKind.TextStyle
                    || variable.SameValue(wanted, style.Get(variable))
                )
                {
                    continue;
                }

                // One variable at a time, so that each is written last, in the order of the groups.
                DxfDimStyleTableRecord one = dimension.GetDimstyleData();
                one.Keep(variable, wanted);

                try
                {
                    dimension.SetDimstyleData(one);
                }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
                {
                    GeometryHelperLog.Debug(
                        "DIM: the override of " + variable.Name.ToUpperInvariant() + " is left out: " + e.Message
                    );
                }
            }
        }
    }
}
