using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The dimensions made in a row: DIMCONTINUE, DIMBASELINE and QDIM.</summary>
    /// <remarks>
    /// Each dimension is made as the DIM commands make one, with its picture in a block of its own: QDIM's in the current
    /// dimension style, DIMCONTINUE's and DIMBASELINE's in the style and with the overrides of the dimension they go on from,
    /// as AutoCAD 2021 makes them. DIMCONTINUE and DIMBASELINE go on from the last linear, ordinate or angular dimension of
    /// the space, or one selected: a row of 100 and 200 from (0, 0) along a dimension line 30 below gives, continued to (300, 0), a dimension of 200 on the
    /// same line; based on it, a dimension of 300 from (0, 0) on a line DIMDLI further out. Of an ordinate dimension, either
    /// gives another from the same origin along the same axis, its leader ending level with the last's. The whole run is one
    /// undo step, and Undo inside takes back the last dimension made, as AutoCAD's.
    /// </remarks>
    internal static partial class CadCommands
    {
        /// <summary>Where a row of dimensions goes on from: the line or the arc of the last, and the origin the next one starts at.</summary>
        private sealed class Chain
        {
            public bool Angular { get; set; }

            /// <summary>Whether the row is of ordinate dimensions, each from <see cref="Origin"/>, its leader ending level with the last's.</summary>
            public bool Ordinate { get; set; }

            /// <summary>Whether an ordinate row measures along the X axis of its system.</summary>
            public bool AlongX { get; set; }

            /// <summary>How far the system of an ordinate row is turned, in radians.</summary>
            public double Turn { get; set; }

            /// <summary>Where the leader of the last ordinate dimension ends.</summary>
            public GeoPoint2 LeaderEnd { get; set; }

            /// <summary>The direction measured along, in radians, of a linear row.</summary>
            public double Angle { get; set; }

            /// <summary>A point of the dimension line of a linear row.</summary>
            public GeoPoint2 Line { get; set; }

            /// <summary>The vertex of an angular row.</summary>
            public GeoPoint2 Vertex { get; set; }

            /// <summary>The radius of the arc of an angular row.</summary>
            public double Radius { get; set; }

            /// <summary>The origin the next dimension starts from: the last second origin, or the base of a baseline row.</summary>
            public GeoPoint2 Origin { get; set; }

            /// <summary>What <see cref="Origin"/> is tied to, as the first point of the next dimension; null where it is tied to nothing.</summary>
            public DxfOsnapPointRef OriginTie { get; set; }

            /// <summary>What the vertex of an angular row is tied to, as the third point of the next dimension; null for none.</summary>
            public DxfOsnapPointRef VertexTie { get; set; }

            /// <summary>The dimension the row goes on from, whose style and overrides it is drawn in.</summary>
            public DxfDimension Base { get; set; }

            public Chain Copy() => (Chain)MemberwiseClone();
        }

        private static IEnumerable<CadPrompt> DimContinue(CadCommandContext c) => DimChain(c, false);

        private static IEnumerable<CadPrompt> DimBaseline(CadCommandContext c) => DimChain(c, true);

        /// <summary>
        /// DIMCONTINUE and DIMBASELINE: from the last linear or angular dimension of the space, else one selected, a dimension
        /// to each second origin given, continued from the last one's second extension line on the same line, or from the base
        /// extension line on a line DIMDLI further out each time. <paramref name="fromDim"/> runs them as DIM's Baseline and
        /// Continue do, which always ask for the extension line origin to go on from (Baseline and Continue turn one into the
        /// other there) and give a baseline row an Offset. <paramref name="seed"/> is the dimension a grip's Continue Dimension
        /// or Baseline Dimension goes on from, <paramref name="seedOrigin"/> the extension line origin of it the row starts at:
        /// "** CONTINUE DIMENSION **" or "** BASELINE DIMENSION **" and "Specify endpoint of dimension line:" with Undo only,
        /// as AutoCAD 2021's grip table words them; it ends at Enter or Esc.
        /// </summary>
        private static IEnumerable<CadPrompt> DimChain(
            CadCommandContext c,
            bool baseline,
            bool fromDim = false,
            DxfDimension seed = null,
            GeoPoint2? seedOrigin = null
        )
        {
            if (DimStyle(c, null) == null)
            {
                c.Write(CadTexts.Get("cmd.common.no-dimension-style"));
                yield break;
            }

            DxfDimension last = null;

            foreach (DxfEntity entity in c.Space.Block)
            {
                if (
                    entity is DxfDimension dimension
                    && !dimension.IsErased
                    && (IsChained(dimension) || dimension is DxfOrdinateDimension)
                )
                {
                    last = dimension;
                }
            }

            Chain chain =
                seed != null ? ChainOf(seed, seedOrigin, baseline, ShownState(c.Document, seed))
                : last == null || fromDim ? null
                : ChainOf(last, null, baseline, ShownState(c.Document, last));
            KeepOrigins(c, chain?.Base);
            double? offset = null;

            if (seed != null)
            {
                if (chain == null)
                {
                    c.Write(CadTexts.Get("cmd.dimension-chain.dimension-must-be-linear-ordinate-or"));
                    yield break;
                }

                c.Write(
                    baseline
                        ? CadTexts.Get("cmd.dimension-chain.baseline-dimension")
                        : CadTexts.Get("cmd.dimension-chain.continue-dimension")
                );
            }

            var made = new List<IReadOnlyList<string>>();
            var before = new List<Chain>();

            while (true)
            {
                int first = baseline ? 0 : 279;

                if (chain == null)
                {
                    yield return fromDim
                        ? CadPrompt.ForEntity(
                            baseline
                                ? CadTexts.Get("cmd.dimension-chain.select-extension-line-origin-as-baseline")
                                : CadTexts.Get("cmd.dimension-chain.select-extension-line-origin-to-continue"),
                            new[] { baseline ? "Continue" : "Baseline" }
                        )
                        : CadPrompt.ForEntity(
                            baseline
                                ? CadTexts.Get("cmd.dimension-chain.select-base-dimension")
                                : CadTexts.Get("cmd.dimension-chain.select-continued-dimension")
                        );

                    if (fromDim && (c.Input.Is("Baseline") || c.Input.Is("Continue")))
                    {
                        baseline = c.Input.Is("Baseline");
                        continue;
                    }

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    DxfDimension picked = c.Document.FindEntity(c.Input.Handles[0]) as DxfDimension;
                    chain =
                        picked == null || !(IsChained(picked) || picked is DxfOrdinateDimension)
                            ? null
                            : ChainOf(
                                picked,
                                c.Input.IsPickedAt ? c.Input.Point : (GeoPoint2?)null,
                                baseline,
                                ShownState(c.Document, picked)
                            );

                    if (chain == null)
                    {
                        c.Write(CadTexts.Get("cmd.dimension-chain.dimension-must-be-linear-ordinate-or"));
                    }

                    KeepOrigins(c, chain?.Base);
                    continue;
                }

                // AutoCAD 2021 (DIMCONTINUEMODE 1) draws the row in the style of the dimension it goes on from, with its overrides
                // and its DIMSCALE, on its layer whatever layer is current or DIMLAYER names, and DIMCONTINUE each linear and
                // angular dimension of it with DIMTMOVE 1 where that is nought, written first (279 1, then 40, 41 and 176 the base
                // has): words too wide for a short one stand over its line past a leader. Under DIMCONTINUEMODE 0 it draws the row
                // in the current style with its overrides and DIMSCALE, on the current layer whatever DIMLAYER names, DIMCONTINUE
                // still writing 279 1.
                bool fromBase = ContinuesFromBase(c);
                CadDimStyleKind? kind = CadDimStyleEditor.KindOf(chain.Base);
                DxfDimStyleTableRecord style = fromBase ? RowStyle(c, chain.Base) : DimStyle(c, kind);
                DxfDimStyleTableRecord moving = fromBase ? RowStyle(c, chain.Base) : DimStyle(c, kind);
                string layer = fromBase ? chain.Base?.Layer : c.Database.Clayer;

                if (!baseline && moving.Dimtmove == 0)
                {
                    moving.Keep(DxfDimVariable.Named("Dimtmove"), 1);
                }

                double spacing = baseline
                    ? offset ?? c.Database.Dimdli * BaselineScale(c, fromBase ? chain.Base : null, style, kind)
                    : 0.0;
                Chain from = chain;

                // The dimension the point at the cursor would add to the row, as it is added.
                CadPreview shown = DimPreview(c, style, input =>
                {
                    Chain after = ChainNext(from, spacing, input.Point);
                    return from.Ordinate
                            ? OrdinateMade(
                                c,
                                style,
                                from.AlongX,
                                from.Origin,
                                from.Turn,
                                input.Point,
                                after.LeaderEnd,
                                null,
                                null,
                                out _,
                                out _
                            )
                        : from.Angular
                            ? AngularDimensionMade(
                                c,
                                moving,
                                from.Vertex,
                                from.Origin,
                                input.Point,
                                after.Radius,
                                out _,
                                out _
                            )
                        : LinearDimensionMade(
                            c,
                            moving,
                            from.Angle,
                            from.Origin,
                            input.Point,
                            after.Line,
                            out _,
                            out _
                        );
                });
                yield return (
                    chain.Ordinate
                        ? (
                            seed != null
                                ? CadPrompt.ForPoint(
                                    CadTexts.Get("cmd.dimension-chain.specify-feature-location"),
                                    null,
                                    new[] { "Undo" }
                                )
                                : CadPrompt.ForPoint(
                                    CadTexts.Get("cmd.dimension-chain.specify-feature-location"),
                                    null,
                                    new[] { "Undo", "Select" },
                                    "Select"
                                )
                        )
                    : seed != null
                        ? CadPrompt.ForPoint(
                            CadTexts.Get("cmd.dimension-chain.specify-endpoint-of-dimension-line"),
                            chain.Origin,
                            new[] { "Undo" }
                        )
                    : CadPrompt.ForPoint(
                        CadTexts.Get("cmd.dimension-chain.specify-second-extension-line-origin"),
                        chain.Origin,
                        fromDim && baseline ? new[] { "Select", "Offset", "Undo" } : new[] { "Select", "Undo" },
                        "Select"
                    )
                ).Previewing(shown);

                if (c.Input.IsPoint)
                {
                    GeoPoint2 pickedPoint = c.Input.Point;
                    CadSnapResult pickedSnap = c.Input.Snap;
                    Chain next = ChainNext(chain, spacing, pickedPoint);
                    string handle;
                    string overrideText = null;
                    var stepAdded = new List<string>();

                    if (IsExplodedDim(c))
                    {
                        string defaultText = null;
                        List<DxfEntity> probe = null;

                        if (chain.Ordinate)
                        {
                            probe = OrdinateMade(
                                c,
                                style,
                                chain.AlongX,
                                chain.Origin,
                                chain.Turn,
                                pickedPoint,
                                next.LeaderEnd,
                                null,
                                null,
                                out _,
                                out defaultText
                            );
                        }
                        else if (chain.Angular)
                        {
                            probe = AngularDimensionMade(
                                c,
                                moving,
                                chain.Vertex,
                                chain.Origin,
                                pickedPoint,
                                next.Radius,
                                out _,
                                out defaultText
                            );
                        }
                        else
                        {
                            probe = LinearDimensionMade(
                                c,
                                moving,
                                chain.Angle,
                                chain.Origin,
                                pickedPoint,
                                next.Line,
                                out _,
                                out defaultText
                            );
                        }

                        if (probe != null)
                        {
                            yield return DimTextPrompt(defaultText);
                            ReadDimText(c, ref overrideText);
                        }
                    }

                    // AutoCAD 2021 ties the new dimension's second point to what it was snapped to, and its first to what the
                    // origin it starts from was tied to: DIMCONTINUE the last one's second, DIMBASELINE the base's first.
                    DxfOsnapPointRef snapped =
                        chain.Ordinate || chain.Angular
                            ? CadDimAssociation.FromSnap(c.Document, 1, pickedSnap)
                            : CadDimAssociation.FromSnap(c.Document, 1, pickedSnap, chain.Origin, chain.OriginTie);

                    if (chain.Ordinate)
                    {
                        handle = OrdinateDimension(
                            c,
                            style,
                            chain.AlongX,
                            chain.Origin,
                            chain.Turn,
                            pickedPoint,
                            next.LeaderEnd,
                            overrideText,
                            null,
                            true,
                            layer,
                            added: stepAdded
                        );
                    }
                    else if (chain.Angular)
                    {
                        handle = AngularDimension(
                            c,
                            moving,
                            chain.Vertex,
                            chain.Origin,
                            pickedPoint,
                            next.Radius,
                            true,
                            first,
                            layer,
                            overrideText,
                            added: stepAdded
                        );
                    }
                    else
                    {
                        handle = LinearDimension(
                            c,
                            moving,
                            chain.Angle,
                            chain.Origin,
                            pickedPoint,
                            next.Line,
                            true,
                            first,
                            layer,
                            overrideText,
                            added: stepAdded
                        );
                    }

                    if (handle != null || stepAdded.Count > 0)
                    {
                        if (handle != null)
                        {
                            CadDimAssociation.Tie(
                                c,
                                handle,
                                chain.Ordinate
                                    ? new[] { snapped }
                                    : new[] { chain.OriginTie, snapped, chain.Angular ? chain.VertexTie : null }
                            );
                        }

                        if (!baseline && !chain.Ordinate)
                        {
                            next.Origin = pickedPoint;
                            next.OriginTie = CadDimAssociation.Renumbered(snapped, 0);
                        }

                        made.Add(stepAdded.Count > 0 ? (IReadOnlyList<string>)stepAdded : new[] { handle });
                        before.Add(chain);
                        chain = next;
                    }
                }
                else if (c.Input.Is("Undo"))
                {
                    if (made.Count == 0)
                    {
                        c.Write(CadTexts.Get("cmd.common.nothing-to-undo"));
                        continue;
                    }

                    EraseAll(c, made[made.Count - 1]);
                    made.RemoveAt(made.Count - 1);
                    chain = before[before.Count - 1];
                    before.RemoveAt(before.Count - 1);
                }
                else if (fromDim && baseline && c.Input.Is("Offset"))
                {
                    yield return CadPrompt.ForDistance(CadTexts.Get("cmd.common.specify-offset-distance"));

                    if (c.Input.Kind == CadInputKind.Number && c.Input.Number >= 0.0)
                    {
                        offset = c.Input.Number;
                    }
                }
                else if (c.Input.Is("Select"))
                {
                    chain = null;
                }
                else
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// The row after a dimension to a point: an ordinate one's leader ending level with the last's, an angular one's arc and
        /// a linear one's line the spacing farther out (nought for a continued row).
        /// </summary>
        private static Chain ChainNext(Chain chain, double spacing, GeoPoint2 point)
        {
            Chain next = chain.Copy();

            if (chain.Ordinate)
            {
                // Continued or based alike, an ordinate dimension measures from the same origin, its leader ending level with the last's.
                GeoVector2 square = chain.AlongX
                    ? new GeoVector2(-Math.Sin(chain.Turn), Math.Cos(chain.Turn))
                    : new GeoVector2(Math.Cos(chain.Turn), Math.Sin(chain.Turn));
                double across = (chain.LeaderEnd - point).X * square.X + (chain.LeaderEnd - point).Y * square.Y;
                next.LeaderEnd = point + square * across;
            }
            else if (chain.Angular)
            {
                next.Radius = chain.Radius + spacing;
            }
            else
            {
                var along = new GeoVector2(Math.Cos(chain.Angle), Math.Sin(chain.Angle));
                var square = new GeoVector2(-along.Y, along.X);
                double side = (chain.Line - chain.Origin).X * square.X + (chain.Line - chain.Origin).Y * square.Y;
                next.Line = chain.Line + square * (side < 0.0 ? -spacing : spacing);
            }

            return next;
        }

        /// <summary>Whether a dimension is one a row goes on from: a linear (rotated or aligned) or an angular one.</summary>
        private static bool IsChained(DxfDimension dimension) =>
            dimension is DxfRotatedDimension
            || dimension is DxfAlignedDimension
            || dimension is DxfPoint3AngularDimension
            || dimension is DxfLineAngularDimension2;

        /// <summary>
        /// Whether DIMCONTINUE and DIMBASELINE draw a row in the style, scale and layer of the dimension it goes on from
        /// (DIMCONTINUEMODE 1, as the session starts), or in the current ones (0).
        /// </summary>
        private static bool ContinuesFromBase(CadCommandContext c) => c.Remembered("dimcontinuemode", 1.0) != 0.0;

        /// <summary>
        /// The variables a row is drawn by, as AutoCAD 2021 takes them under DIMCONTINUEMODE 1: the style of the dimension it
        /// goes on from and that dimension's overrides, whatever style is current; the current ones where its style is gone. A
        /// row based on a dimension made with DIMASZ 0.3 over Standard writes <c>41 0.3</c> again.
        /// </summary>
        private static DxfDimStyleTableRecord RowStyle(CadCommandContext c, DxfDimension from)
        {
            string name = from?.DimensionStyleName;

            if (string.IsNullOrEmpty(name) || !c.Database.DimStyleTable.Has(name))
            {
                return DimStyle(c, CadDimStyleEditor.KindOf(from));
            }

            DxfDimStyleTableRecord drawn = from.GetDimstyleData();
            drawn.Name = c.Database.DimStyleTable[name].Name;

            // An annotative style's row is drawn at the annotation scale whatever its record's DIMSCALE, as AutoCAD 2021
            // continues a dimension in an annotative ABC$0: its words 125 high at 1:50.
            double? annotation = AnnotationDimscale(c, drawn);

            if (annotation.HasValue)
            {
                drawn.Dimscale = annotation.Value;
            }

            return drawn;
        }

        /// <summary>
        /// The scale of $DIMDLI between the lines of DIMBASELINE, as AutoCAD 2021 spaces them: the annotation scale where the
        /// current style is annotative, whatever the base or a child style is (3.75 at 1:50 gives 187.5); else the DIMSCALE of
        /// <paramref name="from"/>, the base under DIMCONTINUEMODE 1 (a base in an annotative style gives 3.75 where its
        /// DIMSCALE is 1); else, under DIMCONTINUEMODE 0 (<paramref name="from"/> null), the current DIMSCALE, that of the
        /// child style of <paramref name="kind"/> where there is one.
        /// </summary>
        private static double BaselineScale(
            CadCommandContext c,
            DxfDimension from,
            DxfDimStyleTableRecord style,
            CadDimStyleKind? kind
        )
        {
            double? current = AnnotationDimscale(c, null);

            if (current.HasValue)
            {
                return current.Value;
            }

            if (from != null && c.Database.DimStyleTable.Has(from.DimensionStyleName ?? string.Empty))
            {
                double own = from.GetDimstyleData().Dimscale;
                return own > 0.0 ? own : LeaderScale(c);
            }

            // An annotative child's annotation scale is not the spacing's: its own DIMSCALE is.
            return AnnotationDimscale(c, style).HasValue
                ? LeaderScale(c, CadDimStyleEditor.KindData(c.Database, NamedDimStyle(c), kind).Dimscale)
                : DrawnScale(c, style);
        }

        /// <summary>
        /// The row a dimension starts: its line or arc, and the origin the next dimension starts from, its second (continued) or
        /// first (baseline) extension line's, or the one nearer the point it was picked at; null where it cannot be read.
        /// </summary>
        private static Chain ChainOf(DxfDimension dimension, GeoPoint2? pick, bool baseline, ScaleState shown = null)
        {
            GeoPoint2 first;
            GeoPoint2 second;
            var chain = new Chain { Base = dimension };

            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                    first = P2(rotated.XLine1Point);
                    second = P2(rotated.XLine2Point);
                    chain.Angle = rotated.Rotation;
                    chain.Line = P2(shown?.Point(10, rotated.DimLinePoint) ?? rotated.DimLinePoint);
                    break;
                case DxfAlignedDimension aligned:
                    first = P2(aligned.XLine1Point);
                    second = P2(aligned.XLine2Point);

                    if ((second - first).Length <= 1E-12)
                    {
                        return null;
                    }

                    chain.Angle = Math.Atan2(second.Y - first.Y, second.X - first.X);
                    chain.Line = P2(shown?.Point(10, aligned.DimLinePoint) ?? aligned.DimLinePoint);
                    break;
                case DxfOrdinateDimension ordinate:
                    chain.Ordinate = true;
                    chain.AlongX = ordinate.UsingXAxis;
                    chain.Turn = -ordinate.HorizontalRotation;
                    chain.Origin = P2(ordinate.Origin);
                    chain.LeaderEnd = P2(ordinate.LeaderEndPoint);
                    return chain;
                default:
                    if (!AngularRays(dimension, out GeoPoint2 vertex, out first, out second, out double radius, shown))
                    {
                        return null;
                    }

                    chain.Angular = true;
                    chain.Vertex = vertex;
                    chain.Radius = radius;
                    break;
            }

            if (pick.HasValue)
            {
                chain.Origin = (pick.Value - first).Length < (pick.Value - second).Length ? first : second;
            }
            else
            {
                chain.Origin = baseline ? first : second;
            }

            chain.OriginTie = CadDimAssociation.TiedAt(dimension, chain.Origin, 0);
            chain.VertexTie = chain.Angular ? CadDimAssociation.TiedAt(dimension, chain.Vertex, 2) : null;
            return chain;
        }

        /// <summary>
        /// The vertex of an angular dimension, a point on each ray of the angle it measures (the first counter-clockwise from
        /// the second) and the radius of its arc; false where it measures nothing.
        /// </summary>
        private static bool AngularRays(
            DxfDimension dimension,
            out GeoPoint2 vertex,
            out GeoPoint2 first,
            out GeoPoint2 second,
            out double radius,
            ScaleState shown = null
        )
        {
            vertex = default;
            first = default;
            second = default;
            radius = 0.0;
            DxfLine line1 = null;
            DxfLine line2 = null;
            var points = new GeoPoint2[2];
            GeoPoint2 arc;

            switch (dimension)
            {
                case DxfPoint3AngularDimension three:
                    vertex = P2(three.CenterPoint);
                    points[0] = P2(three.XLine1Point);
                    points[1] = P2(three.XLine2Point);
                    arc = P2(shown?.Point(10, three.ArcPoint) ?? three.ArcPoint);
                    break;
                case DxfLineAngularDimension2 two:
                    line1 = new DxfLine(two.XLine1Start, two.XLine1End);
                    line2 = new DxfLine(two.XLine2Start, two.XLine2End);

                    if (
                        line1.StartPoint.DistanceTo(line1.EndPoint) <= 1E-12
                        || line2.StartPoint.DistanceTo(line2.EndPoint) <= 1E-12
                        || !Meet(line1, line2, new Tolerance(1E-9, 1E-9), out vertex)
                    )
                    {
                        return false;
                    }

                    arc = P2(shown?.Point(16, two.ArcPoint) ?? two.ArcPoint);
                    break;
                default:
                    return false;
            }

            radius = (arc - vertex).Length;

            if (
                radius <= 1E-12
                || (line1 == null && ((points[0] - vertex).Length <= 1E-12 || (points[1] - vertex).Length <= 1E-12))
            )
            {
                return false;
            }

            var rays = new GeoVector2[2];
            var near = new double[2];
            var far = new double[2];
            AngularSector(line1, line2, vertex, points, arc, rays, near, far, out _, out double sweep);

            if (sweep <= 1E-12)
            {
                return false;
            }

            first = vertex + rays[0] * (far[0] > 0.0 ? far[0] : radius);
            second = vertex + rays[1] * (far[1] > 0.0 ? far[1] : radius);
            return true;
        }

        /// <summary>
        /// Makes a rotated dimension from one origin to another along a direction, its line through a point, as DIMLINEAR makes
        /// one; "Dimension text = ..." written where <paramref name="echo"/> says, the override of the group
        /// <paramref name="first"/> written before the rest, on <paramref name="layer"/> where one is given, as a row goes on its
        /// base's. The handle of the dimension, or null where it measures nothing or was not made.
        /// </summary>
        private static string LinearDimension(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            double angle,
            GeoPoint2 p1,
            GeoPoint2 p2,
            GeoPoint2 onLine,
            bool echo,
            int first = 0,
            string layer = null,
            string text = null,
            bool allowExplode = true,
            List<string> added = null
        )
        {
            List<DxfEntity> picture = LinearDimensionMade(
                c,
                style,
                angle,
                p1,
                p2,
                onLine,
                out DxfDimension made,
                out string words,
                text
            );

            if (picture == null)
            {
                if (echo)
                {
                    c.Write(CadTexts.Get("cmd.dimension-chain.invalid-the-dimension-measures-nothing"));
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
                first,
                onLayer: layer,
                allowExplode: allowExplode
            );
            CollectAdded(placed, added);
            return AddedHandle(placed);
        }

        /// <summary>The picture of the rotated dimension <see cref="LinearDimension"/> makes, and the dimension; null where it measures nothing.</summary>
        private static List<DxfEntity> LinearDimensionMade(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            double angle,
            GeoPoint2 p1,
            GeoPoint2 p2,
            GeoPoint2 onLine,
            out DxfDimension made,
            out string words,
            string text = null
        )
        {
            var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            double measured = Math.Abs((p2 - p1).X * along.X + (p2 - p1).Y * along.Y);
            made = null;
            words = null;

            if (measured <= c.Session.Tolerance.EqualPoint)
            {
                return null;
            }

            GeoPoint2 q1 = Foot(p1, onLine, along, 0.0);
            GeoPoint2 q2 = Foot(p2, onLine, along, 0.0);
            made = new DxfRotatedDimension(angle, P3(p1), P3(p2), P3(q2), text ?? string.Empty, null);
            string drawnWords = Words(c, style, made, measured, text, string.Empty);
            words = DimTextDefault(c, style, measured, false);
            double textHeight = TextHeight(c, style);
            return Linear(style, DrawnScale(c, style), textHeight, p1, p2, q1, q2, drawnWords);
        }

        /// <summary>
        /// Makes a three-point angular dimension about a vertex between two points, of the smaller of the two angles they make,
        /// its arc at a radius, the override of the group <paramref name="first"/> written before the rest, on
        /// <paramref name="layer"/> where one is given; the handle of the dimension, or null where it measures nothing.
        /// </summary>
        private static string AngularDimension(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            GeoPoint2 vertex,
            GeoPoint2 a,
            GeoPoint2 b,
            double radius,
            bool echo,
            int first = 0,
            string layer = null,
            string text = null,
            bool allowExplode = true,
            List<string> added = null
        )
        {
            List<DxfEntity> picture = AngularDimensionMade(
                c,
                style,
                vertex,
                a,
                b,
                radius,
                out DxfDimension made,
                out string words,
                text
            );

            if (picture == null)
            {
                if (echo)
                {
                    c.Write(CadTexts.Get("cmd.dimension-chain.invalid-the-angle-measures-nothing"));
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
                first,
                onLayer: layer,
                allowExplode: allowExplode
            );
            CollectAdded(placed, added);
            return AddedHandle(placed);
        }

        /// <summary>The picture of the angular dimension <see cref="AngularDimension"/> makes, and the dimension; null where it measures nothing.</summary>
        private static List<DxfEntity> AngularDimensionMade(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            GeoPoint2 vertex,
            GeoPoint2 a,
            GeoPoint2 b,
            double radius,
            out DxfDimension made,
            out string words,
            string text = null
        )
        {
            made = null;
            words = null;

            if (
                (a - vertex).Length <= c.Session.Tolerance.EqualPoint
                || (b - vertex).Length <= c.Session.Tolerance.EqualPoint
                || radius <= c.Session.Tolerance.EqualPoint
            )
            {
                return null;
            }

            double a1 = Math.Atan2(a.Y - vertex.Y, a.X - vertex.X);
            double a2 = Math.Atan2(b.Y - vertex.Y, b.X - vertex.X);
            double turn = CadGrips.Sweep(a1, a2);
            double middle = turn <= Math.PI ? a1 + turn / 2.0 : a2 + (2.0 * Math.PI - turn) / 2.0;
            GeoPoint2 arc = vertex + new GeoVector2(Math.Cos(middle), Math.Sin(middle)) * radius;
            var rays = new GeoVector2[2];
            var near = new double[2];
            var far = new double[2];
            AngularSector(null, null, vertex, new[] { a, b }, arc, rays, near, far, out double from, out double sweep);

            if (sweep <= c.Session.Tolerance.EqualAngleRad / 1000.0)
            {
                return null;
            }

            made = new DxfPoint3AngularDimension(P3(vertex), P3(a), P3(b), P3(arc), text ?? string.Empty, null);
            string drawnWords = Words(c, style, made, sweep, text, string.Empty);
            words = DimTextDefault(c, style, sweep, angular: true);
            double textHeight = TextHeight(c, style);
            return Angular(style, DrawnScale(c, style), textHeight, vertex, radius, from, sweep, near, far, drawnWords);
        }

        /// <summary>The linear/ordinate modes QDIM remembers between runs (AutoCAD 2021 does not remember Radius or Diameter).</summary>
        private static readonly string[] QuickRememberedModes = { "Continuous", "Staggered", "Baseline", "Ordinate" };

        /// <summary>
        /// QDIM: dimensions of the geometry selected, made at once where the dimension line is put: Continuous, a row end to
        /// end; Staggered, pairs from the outside in, nested DIMDLI apart; Baseline, each from the first point (or the datum);
        /// Ordinate, an ordinate dimension of each from the datum (or the origin of the UCS), its leader ending on the line;
        /// Radius and Diameter, one of each circle and arc. The points are the ends of lines, the vertices of polylines, the
        /// centres of circles and arcs, and the origins of existing linear or ordinate dimensions (which are replaced on placement),
        /// measured level or upright by where the line is put, as DIMLINEAR measures.
        /// </summary>
        private static IEnumerable<CadPrompt> QuickDimension(CadCommandContext c)
        {
            DxfDimStyleTableRecord style = DimStyle(c, CadDimStyleKind.Linear);

            if (style == null)
            {
                c.Write(CadTexts.Get("cmd.common.no-dimension-style"));
                yield break;
            }

            string priority = c.Remembered("qdim.priority", 0.0) >= 0.5 ? "Intersection" : "Endpoint";
            c.Write(CadTexts.Format("cmd.dimension-chain.associative-dimension-priority", priority));
            yield return CadPrompt
                .ForSelection(CadTexts.Get("cmd.dimension-chain.select-geometry-to-dimension"))
                .ReturningOnEscape();

            if (c.Input.Kind != CadInputKind.Selection)
            {
                if (c.Input.IsEscape)
                {
                    c.Write(CadTexts.Get("cmd.dimension-chain.no-objects-found-to-dimension"));
                }

                yield break;
            }

            var points = new List<GeoPoint2>();
            var round = new List<DxfCurve>();
            var replaced = new List<string>();
            bool sawDimension = false;

            // What each point is tied to, as AutoCAD 2021's QDIM ties it: the ends of lines, the vertices of polylines, the
            // centres of circles and arcs, and existing ties on edited linear/ordinate dimensions.
            var ties = new Dictionary<GeoPoint2, DxfOsnapPointRef>();

            void Add(GeoPoint2 point, DxfOsnapPointRef tie)
            {
                points.Add(point);

                if (tie != null && !ties.ContainsKey(point))
                {
                    ties[point] = tie;
                }
            }

            foreach (string handle in c.Input.Handles)
            {
                switch (c.Document.FindEntity(handle))
                {
                    case DxfLine line:
                        DxfOsnapPointRef[] ends = CadDimAssociation.LineEnds(line);
                        Add(P2(line.StartPoint), ends[0]);
                        Add(P2(line.EndPoint), ends[1]);
                        break;
                    case DxfPolyline polyline:
                        for (int i = 0; i < polyline.NumberOfVertices; i++)
                        {
                            Add(polyline.GetPoint2dAt(i), CadDimAssociation.VertexOf(polyline, i));
                        }

                        break;
                    case DxfCircle circle:
                        Add(P2(circle.Center), CadDimAssociation.CenterOf(circle)[0]);
                        round.Add(circle);
                        break;
                    case DxfArc arc:
                        Add(P2(arc.Center), CadDimAssociation.CenterOf(arc)[0]);
                        round.Add(arc);
                        break;
                    case DxfRotatedDimension rotated:
                    {
                        GeoPoint2 p1 = P2(rotated.XLine1Point);
                        GeoPoint2 p2 = P2(rotated.XLine2Point);
                        Add(p1, CadDimAssociation.TiedAt(rotated, p1, 0));
                        Add(p2, CadDimAssociation.TiedAt(rotated, p2, 1));
                        replaced.Add(rotated.Handle);
                        break;
                    }
                    case DxfAlignedDimension aligned:
                    {
                        GeoPoint2 p1 = P2(aligned.XLine1Point);
                        GeoPoint2 p2 = P2(aligned.XLine2Point);
                        Add(p1, CadDimAssociation.TiedAt(aligned, p1, 0));
                        Add(p2, CadDimAssociation.TiedAt(aligned, p2, 1));
                        replaced.Add(aligned.Handle);
                        break;
                    }
                    case DxfOrdinateDimension ordinate:
                    {
                        GeoPoint2 feature = P2(ordinate.DefiningPoint);
                        Add(feature, CadDimAssociation.TiedAt(ordinate, feature, 1));
                        replaced.Add(ordinate.Handle);
                        break;
                    }
                    case DxfDimension _:
                        sawDimension = true;
                        break;
                }
            }

            if (points.Count == 0)
            {
                c.Write(
                    sawDimension
                        ? CadTexts.Get("cmd.dimension-chain.invalid-number-of-dimension-points-found")
                        : CadTexts.Get("cmd.dimension-chain.no-objects-found-to-dimension")
                );
                yield break;
            }

            int rememberedIndex = (int)Math.Round(c.Remembered("qdim.mode", 0.0));
            string mode =
                points.Count == 1 && round.Count == 1
                    ? "Radius"
                    : QuickRememberedModes[
                        rememberedIndex >= 0 && rememberedIndex < QuickRememberedModes.Length ? rememberedIndex : 0
                    ];
            GeoPoint2? datum = null;
            string[] keywords =
            {
                "Continuous",
                "Staggered",
                "Baseline",
                "Ordinate",
                "Radius",
                "Diameter",
                "datumPoint",
                "Edit",
                "seTtings",
            };

            // The variables of the dimensions of the mode, those of the child style of its kind.
            DxfDimStyleTableRecord Shown() =>
                mode == "Radius" ? DimStyle(c, CadDimStyleKind.Radius)
                : mode == "Diameter" ? DimStyle(c, CadDimStyleKind.Diameter)
                : mode == "Ordinate" ? DimStyle(c, CadDimStyleKind.Ordinate)
                : style;

            // The dimensions put at a point, made; or, given a list, their pictures added to it, as the row previews at the cursor.
            int Dimensioned(GeoPoint2 location, List<DxfEntity> preview)
            {
                if (mode != "Radius" && mode != "Diameter")
                {
                    return QuickLinear(
                        c,
                        style,
                        points,
                        ties,
                        datum,
                        location,
                        mode,
                        priority == "Intersection",
                        preview
                    );
                }

                int count = 0;
                DxfDimStyleTableRecord radial = Shown();

                foreach (DxfCurve curve in round)
                {
                    count += RadialOf(c, radial, curve, location, mode == "Diameter", preview) ? 1 : 0;
                }

                return count;
            }

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.dimension-chain.specify-dimension-line-position"), null, keywords, mode)
                    .Previewing(DimPreview(c, Shown(), input =>
                        {
                            var preview = new List<DxfEntity>();
                            return Dimensioned(input.Point, preview) > 0 ? preview : null;
                        }));

                if (c.Input.IsPoint)
                {
                    break;
                }

                if (
                    c.Input.Is("Continuous")
                    || c.Input.Is("Staggered")
                    || c.Input.Is("Baseline")
                    || c.Input.Is("Ordinate")
                    || c.Input.Is("Radius")
                    || c.Input.Is("Diameter")
                )
                {
                    mode = c.Input.Text;
                }
                else if (c.Input.Is("datumPoint"))
                {
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.dimension-chain.select-new-datum-point"));

                    if (c.Input.IsPoint)
                    {
                        datum = c.Input.Point;
                    }
                }
                else if (c.Input.Is("Edit"))
                {
                    bool removing = true;

                    while (true)
                    {
                        yield return removing
                            ? CadPrompt.ForPoint(
                                CadTexts.Get("cmd.dimension-chain.indicate-dimension-point-to-remove"),
                                null,
                                new[] { "Add", "eXit" },
                                "eXit"
                            )
                            : CadPrompt.ForPoint(
                                CadTexts.Get("cmd.dimension-chain.indicate-dimension-point-to-add"),
                                null,
                                new[] { "Remove", "eXit" },
                                "eXit"
                            );

                        if (c.Input.IsPoint && removing)
                        {
                            int nearest = Nearest(points, c.Input.Point);

                            if (
                                nearest >= 0
                                && (points[nearest] - c.Input.Point).Length
                                    <= Math.Max(c.Session.PickAperture, c.Session.Tolerance.EqualPoint)
                            )
                            {
                                GeoPoint2 gone = points[nearest];
                                points.RemoveAll(p => (p - gone).Length <= c.Session.Tolerance.EqualPoint);
                                c.Write(CadTexts.Get("cmd.dimension-chain.one-dimension-point-removed"));
                            }
                            else
                            {
                                c.Write(CadTexts.Get("cmd.dimension-chain.no-dimension-point-there"));
                            }
                        }
                        else if (c.Input.IsPoint)
                        {
                            points.Add(c.Input.Point);
                            c.Write(CadTexts.Get("cmd.dimension-chain.one-dimension-point-added"));
                        }
                        else if (c.Input.Is("Add") || c.Input.Is("Remove"))
                        {
                            removing = c.Input.Is("Remove");
                        }
                        else
                        {
                            break;
                        }
                    }
                }
                else if (c.Input.Is("seTtings"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.dimension-chain.associative-dimension-priority-2"),
                        new[] { "Endpoint", "Intersection" },
                        priority
                    );

                    if (c.Input.Is("Endpoint") || c.Input.Is("Intersection"))
                    {
                        priority = c.Input.Is("Intersection") ? "Intersection" : "Endpoint";
                        c.Remember("qdim.priority", priority == "Intersection" ? 1.0 : 0.0);
                    }
                }
                else
                {
                    yield break;
                }
            }

            // All the dimensions are one change of the drawing, as AutoCAD makes them in one go: the 500 of a QDIM took 15 s made
            // as 1,000 changes on a drawing of 309 000 entities, each announced to every part of the window.
            int madeCount = 0;
            CadEditResult together = c.ApplyTogether(() => madeCount = Dimensioned(c.Input.Point, null));

            if (!together.Succeeded)
            {
                yield break;
            }

            if (madeCount == 0)
            {
                c.Write(CadTexts.Get("cmd.dimension-chain.no-dimensions-made-the-geometry-selected"));
                yield break;
            }

            if (replaced.Count > 0)
            {
                IReadOnlyList<string> unlocked = c.Unlocked(replaced);

                if (unlocked.Count > 0)
                {
                    EraseAll(c, unlocked);
                }
            }

            int nextModeIndex = Array.IndexOf(QuickRememberedModes, mode);

            if (nextModeIndex >= 0)
            {
                c.Remember("qdim.mode", nextModeIndex);
            }
        }

        private static int Nearest(List<GeoPoint2> points, GeoPoint2 to)
        {
            int nearest = -1;

            for (int i = 0; i < points.Count; i++)
            {
                if (nearest < 0 || (points[i] - to).Length < (points[nearest] - to).Length)
                {
                    nearest = i;
                }
            }

            return nearest;
        }

        /// <summary>
        /// The linear dimensions of QDIM: the points ordered along the axis the line is put across (level where it lies above
        /// or below them, upright where to a side), those within the tolerance of one another along it taken as one, then
        /// dimensioned as the mode says. The number made; given a list to preview into, the number whose pictures were added to
        /// it instead.
        /// </summary>
        private static int QuickLinear(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            List<GeoPoint2> points,
            Dictionary<GeoPoint2, DxfOsnapPointRef> ties,
            GeoPoint2? datum,
            GeoPoint2 location,
            string mode,
            bool preferIntersection = false,
            List<DxfEntity> preview = null
        )
        {
            if (points.Count == 0)
            {
                return 0;
            }

            CadUcs ucs = c.Session.Ucs;
            var local = new List<GeoPoint2>();
            double minX = double.MaxValue;
            double minY = double.MaxValue;
            double maxX = double.MinValue;
            double maxY = double.MinValue;

            foreach (GeoPoint2 point in points)
            {
                GeoPoint2 u = ucs.ToUcs(point);
                local.Add(u);
                minX = Math.Min(minX, u.X);
                minY = Math.Min(minY, u.Y);
                maxX = Math.Max(maxX, u.X);
                maxY = Math.Max(maxY, u.Y);
            }

            GeoPoint2 at = ucs.ToUcs(location);
            bool level =
                LinearAngle(new GeoPoint2(minX, minY), new GeoPoint2(maxX, maxY), at, includeEdge: false) == 0.0;
            // AutoCAD 2021 writes QDIM's upright dimensions at 270 degrees in the UCS (normalised to [0, 360) in world space).
            double angle = Turned(ucs.AngleToWorld(level ? 0.0 : 3.0 * Math.PI / 2.0));

            double across = level ? at.Y : at.X;
            // Ordered along the axis measured, then nearest the dimension line across it, then across, then as given;
            // one point kept of those the tolerance makes one.
            var order = new List<int>();

            for (int i = 0; i < local.Count; i++)
            {
                order.Add(i);
            }

            order.Sort(
                (i, j) =>
                {
                    int byAlong = (level ? local[i].X : local[i].Y).CompareTo(level ? local[j].X : local[j].Y);

                    if (byAlong != 0)
                    {
                        return byAlong;
                    }

                    double ai = level ? local[i].Y : local[i].X;
                    double aj = level ? local[j].Y : local[j].X;
                    int byNearLine = Math.Abs(ai - across).CompareTo(Math.Abs(aj - across));

                    if (byNearLine != 0)
                    {
                        return byNearLine;
                    }

                    int byAcross = ai.CompareTo(aj);
                    return byAcross != 0 ? byAcross : i.CompareTo(j);
                }
            );

            var row = new List<GeoPoint2>();
            double tolAlong = c.Session.Tolerance.EqualPoint;
            int idx = 0;

            while (idx < order.Count)
            {
                // Cluster consecutive points whose along-axis coordinates lie within Tolerance.EqualPoint, then pick the
                // point nearest the dimension line (full tie-break: distance to across, across, along, original index).
                double clusterStart = level ? local[order[idx]].X : local[order[idx]].Y;
                int best = order[idx];
                double bestAlong = clusterStart;
                double bestAcross = level ? local[best].Y : local[best].X;
                double bestNear = Math.Abs(bestAcross - across);
                idx++;

                while (idx < order.Count)
                {
                    int cand = order[idx];
                    double candAlong = level ? local[cand].X : local[cand].Y;

                    if (candAlong - clusterStart > tolAlong)
                    {
                        break;
                    }

                    double candAcross = level ? local[cand].Y : local[cand].X;
                    double candNear = Math.Abs(candAcross - across);
                    int cmp = candNear.CompareTo(bestNear);

                    if (cmp == 0)
                    {
                        cmp = candAcross.CompareTo(bestAcross);
                    }

                    if (cmp == 0)
                    {
                        cmp = candAlong.CompareTo(bestAlong);
                    }

                    if (cmp == 0)
                    {
                        cmp = cand.CompareTo(best);
                    }

                    if (cmp < 0)
                    {
                        best = cand;
                        bestAlong = candAlong;
                        bestAcross = candAcross;
                        bestNear = candNear;
                    }

                    idx++;
                }

                row.Add(points[best]);
            }

            if (row.Count == 0)
            {
                return 0;
            }

            // Lines further out are put away from the points: up or right where the line is put above or to the right of their middle.
            double middle = level ? (minY + maxY) / 2.0 : (minX + maxX) / 2.0;
            GeoVector2 square = new GeoVector2(-Math.Sin(angle), Math.Cos(angle)) * (across >= middle ? 1.0 : -1.0);
            double spacing = style.Dimdli * DrawnScale(c, style);
            int made = 0;

            // Ties a dimension made to what its points are tied to, numbered from the first given; false where none was made.
            bool Tied(string handle, int first, params GeoPoint2[] tied)
            {
                if (handle == null)
                {
                    return false;
                }

                var references = new DxfOsnapPointRef[tied.Length];

                for (int i = 0; i < tied.Length; i++)
                {
                    if (!ties.TryGetValue(tied[i], out DxfOsnapPointRef tie))
                    {
                        continue;
                    }

                    DxfOsnapPointRef upgraded =
                        preferIntersection && !string.IsNullOrEmpty(tie.ObjectHandle)
                            ? CadDimAssociation.IntersectionAt(
                                c.Document,
                                first + i,
                                c.Document.FindEntity(tie.ObjectHandle),
                                tied[i]
                            )
                            : null;
                    references[i] = upgraded ?? CadDimAssociation.Renumbered(tie, first + i);
                }

                CadDimAssociation.Tie(c, handle, references);
                return true;
            }

            // One rotated dimension of the row, made and tied; or, for a preview, its picture added to the list.
            bool Measured(GeoPoint2 p1, GeoPoint2 p2, GeoPoint2 onLine, int? dimjust = null)
            {
                DxfDimStyleTableRecord used = style;

                if (dimjust.HasValue)
                {
                    used = DimStyle(c, CadDimStyleKind.Linear);
                    used.Keep(DxfDimVariable.Named("Dimjust"), dimjust.Value);
                }

                if (preview == null)
                {
                    return Tied(LinearDimension(c, used, angle, p1, p2, onLine, false, allowExplode: false), 0, p1, p2);
                }

                List<DxfEntity> picture = LinearDimensionMade(c, used, angle, p1, p2, onLine, out _, out _);
                preview.AddRange(picture ?? new List<DxfEntity>());
                return picture != null;
            }

            switch (mode)
            {
                case "Ordinate":
                    // From the datum, else the origin of the UCS: along X where the line is put above or below the points, each
                    // leader ending on it; else along Y.
                    GeoPoint2 zero = datum ?? new GeoPoint2(ucs.Origin.X, ucs.Origin.Y);
                    DxfDimStyleTableRecord ordinate = DimStyle(c, CadDimStyleKind.Ordinate);

                    foreach (GeoPoint2 point in row)
                    {
                        GeoPoint2 u = ucs.ToUcs(point);
                        GeoPoint2 end = ucs.ToWorld(level ? new GeoPoint2(u.X, at.Y) : new GeoPoint2(at.X, u.Y));
                        if (preview == null)
                        {
                            made += Tied(
                                OrdinateDimension(
                                    c,
                                    ordinate,
                                    level,
                                    zero,
                                    ucs.Angle,
                                    point,
                                    end,
                                    null,
                                    null,
                                    false,
                                    allowExplode: false
                                ),
                                1,
                                point
                            )
                                ? 1
                                : 0;
                        }
                        else if ((end - point).Length > c.Session.Tolerance.EqualPoint)
                        {
                            preview.AddRange(
                                OrdinateMade(c, ordinate, level, zero, ucs.Angle, point, end, null, null, out _, out _)
                            );
                            made++;
                        }
                    }

                    break;
                case "Baseline":
                {
                    double AlongOf(GeoPoint2 p)
                    {
                        GeoPoint2 u = ucs.ToUcs(p);
                        return level ? u.X : u.Y;
                    }

                    double tol = c.Session.Tolerance.EqualPoint;
                    GeoPoint2 origin = row[0];
                    double originAlong = AlongOf(origin);

                    if (datum.HasValue)
                    {
                        // AutoCAD 2021 (05-round2:213-490): Baseline snaps datumPoint to the first row point whose
                        // along-axis coordinate is at or after datumAlong (within tolerance), clamping to the last row
                        // point when datumAlong lies past all points.
                        double datumAlong = AlongOf(datum.Value);
                        origin = row[row.Count - 1];
                        originAlong = AlongOf(origin);

                        foreach (GeoPoint2 candidate in row)
                        {
                            double ca = AlongOf(candidate);

                            if (ca >= datumAlong - tol)
                            {
                                origin = candidate;
                                originAlong = ca;
                                break;
                            }
                        }
                    }

                    // AutoCAD 2021 (03b:653-705, 02:356-408) steps baseline dimensions independently outward on each side of the datum.
                    var left = new List<GeoPoint2>();
                    var right = new List<GeoPoint2>();

                    foreach (GeoPoint2 point in row)
                    {
                        double pa = AlongOf(point);

                        if (pa < originAlong - tol)
                        {
                            left.Add(point);
                        }
                        else if (pa > originAlong + tol)
                        {
                            right.Add(point);
                        }
                    }

                    int stepLeft = 0;

                    for (int k = left.Count - 1; k >= 0; k--)
                    {
                        if (Measured(origin, left[k], location + square * (spacing * stepLeft)))
                        {
                            made++;
                            stepLeft++;
                        }
                    }

                    int stepRight = 0;

                    for (int k = 0; k < right.Count; k++)
                    {
                        if (Measured(origin, right[k], location + square * (spacing * stepRight)))
                        {
                            made++;
                            stepRight++;
                        }
                    }

                    break;
                }
                case "Staggered":
                    // AutoCAD 2021 (08:1147-1166, 02:185-317): with an odd point count, drops the last point and pairs the even prefix.
                    int even = (row.Count / 2) * 2;

                    for (int i = even / 2 - 1, step2 = 0; i >= 0; i--)
                    {
                        // AutoCAD 2021 keeps the innermost staggered dimension centred and alternates DIMJUST 2 and 1 outward.
                        int? just = step2 == 0 ? (int?)null : (step2 % 2 == 1 ? 2 : 1);

                        if (Measured(row[i], row[even - 1 - i], location + square * (spacing * step2), just))
                        {
                            made++;
                            step2++;
                        }
                    }

                    break;
                default:
                    for (int i = 0; i + 1 < row.Count; i++)
                    {
                        made += Measured(row[i], row[i + 1], location) ? 1 : 0;
                    }

                    break;
            }

            return made;
        }

        /// <summary>
        /// A radius or a diameter of a circle or an arc for QDIM, its line toward the point the dimensions are put at; given a
        /// list to preview into, its picture added to it instead.
        /// </summary>
        private static bool RadialOf(
            CadCommandContext c,
            DxfDimStyleTableRecord style,
            DxfCurve curve,
            GeoPoint2 location,
            bool diameter,
            List<DxfEntity> preview = null
        )
        {
            GeoPoint2 center;
            double radius;

            if (curve is DxfCircle circle)
            {
                center = P2(circle.Center);
                radius = circle.Radius;
            }
            else
            {
                var arc = (DxfArc)curve;
                center = P2(arc.Center);
                radius = arc.Radius;
            }

            GeoVector2 toward = location - center;

            if (toward.Length <= c.Session.Tolerance.EqualPoint)
            {
                toward = new GeoVector2(1.0, 0.0);
            }

            GeoVector2 unit = toward / toward.Length;
            double textHeight = TextHeight(c, style);
            double scale = DrawnScale(c, style);
            GeoPoint2 chord = center + unit * radius;
            GeoPoint2 far = center - unit * radius;
            double leader = 2.0 * ArrowSize(style, scale);
            // AutoCAD 2021 (03b:946, 1006) writes LeaderLength = 0.0 (group 40) and non-default text flag (70 = 164 / 163).
            DxfDimension made = diameter
                ? (DxfDimension)new DxfDiametricDimension(P3(chord), P3(far), 0.0, string.Empty, null)
                : new DxfRadialDimension(P3(center), P3(chord), 0.0, string.Empty, null);
            string words = Words(c, style, made, diameter ? 2.0 * radius : radius, null, DimensionPrefix(made));
            List<DxfEntity> picture = Radial(
                style,
                DrawnScale(c, style),
                textHeight,
                center,
                radius,
                chord,
                far,
                chord + unit * leader,
                diameter,
                words
            );
            GeoPoint3? placedWords = RecordedPoint(picture);

            if (placedWords.HasValue)
            {
                made.TextPosition = placedWords.Value;
                made.UsingDefaultTextPosition = false;
            }

            if (preview != null)
            {
                preview.AddRange(picture);
                return true;
            }

            string handle = AddedHandle(Place(c, style, textHeight, made, picture, allowExplode: false));

            if (handle == null)
            {
                return false;
            }

            CadDimAssociation.Tie(c, handle, CadDimAssociation.CenterOf(curve));
            return true;
        }
    }
}
