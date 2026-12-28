using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Annotative dimensions: a dimension drawn by an annotative style, or made annotative from its Properties, holds a picture
    /// block for each scale it is shown at (a context of its own, as AutoCAD 2021 writes it), laid out again at that scale by
    /// the builders that draw a dimension afresh, and drawn at the annotation scale of the space.
    /// </summary>
    internal static partial class CadCommands
    {
        // The variables AutoCAD 2021 gives a dimension made annotative from its Properties, in the order it writes them: each
        // size, which is paper units under an annotative dimension, set to the size it was drawn at over the scale.
        private static readonly string[] AnnotativeSizes =
        {
            "Dimgap",
            "Dimcen",
            "Dimexo",
            "Dimexe",
            "Dimasz",
            "Dimtxt",
        };

        /// <summary>
        /// Where an angular or arc length dimension's default arc point (group 10) stands for a picture: one third of the way
        /// round when the words fit in the middle or toward the second ray, two thirds when they go outside or beside the first
        /// ray.
        /// </summary>
        private sealed class ArcFit
        {
            internal ArcFit(
                GeoPoint2 oneThird,
                GeoPoint2 twoThirds,
                bool useTwoThirds,
                double tolerance,
                bool? placedTwoThirds = null
            )
            {
                Dragged = placedTwoThirds ?? useTwoThirds ? twoThirds : oneThird;
                OneThird = oneThird;
                TwoThirds = twoThirds;
                UseTwoThirds = useTwoThirds;
                Tolerance = tolerance;
            }

            /// <summary>Where a grip leaves the arc point: with words placed by hand by the end they are nearer.</summary>
            internal GeoPoint2 Dragged { get; }

            internal GeoPoint2 OneThird { get; }

            internal GeoPoint2 TwoThirds { get; }

            internal bool UseTwoThirds { get; }

            internal double Tolerance { get; }

            internal GeoPoint3? Fit(GeoPoint3 arc)
            {
                GeoPoint2 current = P2(arc);

                if ((current - OneThird).Length > Tolerance && (current - TwoThirds).Length > Tolerance)
                {
                    return null;
                }

                GeoPoint2 target = UseTwoThirds ? TwoThirds : OneThird;
                return new GeoPoint3(target.X, target.Y, arc.Z);
            }
        }

        // The fit of the arc of each angular or arc length picture, by its words.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DxfMText, ArcFit> ArcFits =
            new System.Runtime.CompilerServices.ConditionalWeakTable<DxfMText, ArcFit>();

        /// <summary>
        /// Returns the fitted default arc point (group 10) for <paramref name="arc"/> from <paramref name="picture"/>'s
        /// recorded <see cref="ArcFit"/> when <paramref name="arc"/> sits at one third or two thirds of the sweep; null
        /// otherwise (leaving a grip-placed arc point untouched).
        /// </summary>
        private static GeoPoint3? FittedArcPoint(GeoPoint3 arc, List<DxfEntity> picture)
        {
            DxfMText words = picture.OfType<DxfMText>().FirstOrDefault();
            return words != null && ArcFits.TryGetValue(words, out ArcFit fit) ? fit.Fit(arc) : null;
        }

        /// <summary>
        /// Writes what AutoCAD 2021 writes past the picture once a grip of a dimension was dragged: the arc point of an angle
        /// or an arc length a third (or two thirds) round its arc, and the words of a radius or a diameter on the line they
        /// stand by. The picture stands as it is drawn but for the definition point of the arc.
        /// </summary>
        internal static void SettleDragged(DxfDimension dimension, int gripIndex)
        {
            switch (dimension)
            {
                // An arc length's words dragged under DIMTMOVE 0 leave its arc point where they put it.
                case DxfPoint3AngularDimension _:
                case DxfLineAngularDimension2 _:
                case DxfArcDimension _ when gripIndex <= 2 || dimension.Dimtmove != 0:
                {
                    DxfMText words = dimension.DimBlock?.OfType<DxfMText>().FirstOrDefault(m => !m.IsErased);

                    if (words == null || !ArcFits.TryGetValue(words, out ArcFit fit))
                    {
                        return;
                    }

                    GeoPoint3 was =
                        dimension is DxfPoint3AngularDimension one ? one.ArcPoint
                        : dimension is DxfLineAngularDimension2 lines ? lines.ArcPoint
                        : ((DxfArcDimension)dimension).ArcPoint;
                    var to = new GeoPoint3(fit.Dragged.X, fit.Dragged.Y, was.Z);

                    if ((P2(was) - fit.Dragged).Length <= fit.Tolerance)
                    {
                        return;
                    }

                    if (dimension is DxfPoint3AngularDimension three)
                    {
                        three.ArcPoint = to;
                    }
                    else if (dimension is DxfLineAngularDimension2 two)
                    {
                        two.ArcPoint = to;
                    }
                    else
                    {
                        ((DxfArcDimension)dimension).ArcPoint = to;
                    }

                    // The block's definition point goes with it: the arc through either is the same one.
                    DxfDBPoint point = dimension
                        .DimBlock.OfType<DxfDBPoint>()
                        .LastOrDefault(p => !p.IsErased && (P2(p.Position) - P2(was)).Length <= fit.Tolerance);

                    if (point != null)
                    {
                        point.Position = new GeoPoint3(to.X, to.Y, point.Position.Z);
                    }

                    return;
                }

                case DxfRadialDimension radial:
                    RecordOnRadius(dimension, P2(radial.Center), P2(radial.ChordPoint), gripIndex != 2);
                    return;
                case DxfDiametricDimension diametric:
                    GeoPoint2 near = P2(diametric.ChordPoint),
                        far = P2(diametric.FarChordPoint);
                    var middle = new GeoPoint2((near.X + far.X) / 2.0, (near.Y + far.Y) / 2.0);
                    RecordOnRadius(dimension, middle, near, gripIndex != 2);
                    return;
            }
        }

        /// <summary>
        /// Runs an ordinate dimension's leader to the words placed by hand once its feature or its words were dragged, before
        /// it is drawn, as AutoCAD 2021 does under DIMTMOVE 0 and 1.
        /// </summary>
        internal static void LeadOrdinate(DxfDimension dimension, int gripIndex)
        {
            if (
                dimension is DxfOrdinateDimension ordinate
                && (gripIndex == 0 || gripIndex == 3)
                && !dimension.UsingDefaultTextPosition
                && dimension.Dimtmove != 2
            )
            {
                ordinate.LeaderEndPoint = P3(LeaderEndUnder(ordinate, P2(ordinate.TextPosition)));
            }
        }

        // Words of a radius or a diameter drawn inside the circle away from the point they were dragged to are recorded
        // where they are drawn, taken back onto the radial line, as AutoCAD 2021 writes group 11; under a grip of a chord
        // point or of the centre (outside), words outside the circle too.
        private static void RecordOnRadius(DxfDimension dimension, GeoPoint2 center, GeoPoint2 chord, bool outside)
        {
            DxfMText words = dimension.DimBlock?.OfType<DxfMText>().FirstOrDefault(m => !m.IsErased);
            double radius = (chord - center).Length;

            if (words == null || dimension.UsingDefaultTextPosition || dimension.Dimtmove == 2 || radius <= 1E-12)
            {
                return;
            }

            GeoPoint3 placed = dimension.PicturePlacing(dimension.DimBlock).Transform(words.Location);
            var drawn = new GeoPoint2(placed.X, placed.Y);
            GeoVector2 along = (chord - center) / radius;
            GeoVector2 off = drawn - center;

            // Level words stand off no radial line; words outside the circle keep the point they were dragged to.
            if (
                (!outside && off.Length >= radius)
                || Math.Abs(Math.Sin(words.Rotation - Math.Atan2(along.Y, along.X))) > 1E-6
            )
            {
                return;
            }

            GeoPoint2 recorded = center + along * (off.X * along.X + off.Y * along.Y);

            if ((recorded - P2(dimension.TextPosition)).Length > Tolerance.Default.EqualPoint)
            {
                dimension.TextPosition = new GeoPoint3(recorded.X, recorded.Y, dimension.TextPosition.Z);
            }
        }

        /// <summary>Gets one over an annotation scale's ratio when it is a finite number above nought.</summary>
        private static bool TryScaleRatio(DxfAnnotationScale scale, out double ratio)
        {
            ratio = scale != null && scale.Scale > 0.0 ? 1.0 / scale.Scale : 0.0;
            return ratio > 0.0 && !double.IsInfinity(ratio);
        }

        /// <summary>
        /// The DIMSCALE a dimension is drawn by where the style it is drawn in is annotative: one over the annotation scale of
        /// the space (50 at 1:50 in model space, 1 in a layout), whatever the header's DIMSCALE says, as AutoCAD 2021 does;
        /// null where that style is not annotative or the drawing has no such scale. The style is the one
        /// <paramref name="drawn"/> names, else the current one: a kind's child decides for itself, so that an annotative
        /// ABC$0 under a plain ABC draws words of 2.5 as 125 at 1:50.
        /// </summary>
        private static double? AnnotationDimscale(CadCommandContext c, DxfDimStyleTableRecord drawn)
        {
            DxfDimStyleTableRecord style =
                drawn != null && c.Database.DimStyleTable.Has(drawn.Name)
                    ? c.Database.DimStyleTable[drawn.Name]
                    : NamedDimStyle(c);

            if (style == null || style.Annotative != DxfAnnotativeStates.True)
            {
                return null;
            }

            DxfAnnotationScale scale = CurrentScale(c.Database, c.Space.IsModel);
            return TryScaleRatio(scale, out double ratio) ? ratio : (double?)null;
        }

        /// <summary>
        /// Makes a dimension just drawn by an annotative style annotative at the scale it was drawn at, as AutoCAD 2021 does for
        /// DIMLINEAR, DIMALIGNED, DIMRADIUS, DIMDIAMETER, DIMANGULAR and DIMORDINATE: its extended data and its default context,
        /// whose block is the picture drawn. A dimension of another kind keeps the picture and is not annotative here.
        /// </summary>
        private static void MakeAnnotativeAsStyled(
            CadCommandContext c,
            DxfDimension dimension,
            DxfDimStyleTableRecord style
        )
        {
            if (style == null || style.Annotative != DxfAnnotativeStates.True || !dimension.CanHoldDimensionContexts())
            {
                return;
            }

            DxfAnnotationScale scale = CurrentScale(c.Database, c.Space.IsModel);

            if (scale != null)
            {
                // AutoCAD 2021 writes an angular dimension of an annotative style with DIMSCALE 0 as an override of its own (the
                // extended data DSTYLE {40 0.0}, probe GHA3); a linear, radius or ordinate one has none.
                if (dimension is DxfPoint3AngularDimension || dimension is DxfLineAngularDimension2)
                {
                    dimension.WriteOverride(DxfDimVariable.Named("Dimscale"), 0.0);
                }

                dimension.MakeDimensionAnnotative(scale);
                WriteDefaultArc(dimension, scale);
            }
        }

        /// <summary>
        /// Makes a dimension annotative at the scale of its space from its Properties, as AutoCAD 2021 does (probe GHAN4: a
        /// DIMLINEAR of the style Standard, 0.18 high, at 1:50): its DIMSCALE written as an override of 0 and each size (the gap
        /// 147, the centre mark 141, the extension offset 42 and extension 44, the arrowhead 41 and the text 140) as an override
        /// of the size it was drawn at over the scale (0.0036 for 0.18 at 1:50), so that its picture is as it was; its default
        /// context is the scale, holding its picture.
        /// </summary>
        internal static string MakeDimensionAnnotative(DxfDatabase database, DxfDimension dimension, bool isModel)
        {
            if (!dimension.CanHoldDimensionContexts())
            {
                return "A "
                    + CadDocument.KindName(dimension)
                    + " is not made annotative here: it is of a kind the presenter has no annotative picture of yet.";
            }

            DxfAnnotationScale scale = CurrentScale(database, isModel);

            if (!TryScaleRatio(scale, out double ratio))
            {
                return "The drawing has no annotation scale to make it annotative at.";
            }

            DxfDimStyleTableRecord data = dimension.GetDimstyleData();
            double drawn = PositiveScale(data.Dimscale);

            foreach (string name in AnnotativeSizes)
            {
                DxfDimVariable variable = DxfDimVariable.Named(name);
                DxfDimStyleTableRecord one = dimension.GetDimstyleData();
                one.Keep(variable, (double)data.Get(variable) * drawn / ratio);
                dimension.SetDimstyleData(one);
            }

            DxfDimStyleTableRecord zero = dimension.GetDimstyleData();
            zero.Keep(DxfDimVariable.Named("Dimscale"), 0.0);
            dimension.SetDimstyleData(zero);
            dimension.MakeDimensionAnnotative(scale);
            WriteDefaultArc(dimension, scale);
            return null;
        }

        /// <summary>The arc point of a 3-point angle in the context a dimension made annotative is given, which the library leaves at nought.</summary>
        private static void WriteDefaultArc(DxfDimension dimension, DxfAnnotationScale scale)
        {
            if (!(dimension is DxfPoint3AngularDimension three))
            {
                return;
            }

            foreach (DxfDBObject.DimensionPicture held in dimension.DimensionPictures())
            {
                if (held.Scale.Handle == scale.Handle)
                {
                    dimension.SetDimensionArc(held.Key, three.ArcPoint);
                }
            }
        }

        /// <summary>
        /// Shows an annotative dimension at another scale, as AutoCAD 2021's OBJECTSCALE does: a picture block of its own laid
        /// out at the scale by the builders that draw it afresh (the arrowheads, words, gaps and extension lines of that
        /// scale, the words at their default place there), and a context that names it and the middle of its words. A
        /// dimension of the scale already is left.
        /// </summary>
        internal static void AddDimensionScale(DxfDatabase database, DxfDimension dimension, DxfAnnotationScale scale)
        {
            if (dimension.HasContext(scale))
            {
                return;
            }

            if (!dimension.CanHoldDimensionContexts())
            {
                throw new NotSupportedException(
                    "A "
                        + CadDocument.KindName(dimension)
                        + " is not shown at a second scale here: it is of a kind the presenter lays out at one scale only."
                );
            }

            // What the new scale takes of the default's is read from the record, which is put back as it was.
            ScaleState record = StateOfRecord(dimension);
            List<DxfEntity> picture = PictureAtScale(dimension, scale);

            if (picture == null)
            {
                throw new NotSupportedException(
                    "A " + CadDocument.KindName(dimension) + " is not laid out at a second scale here."
                );
            }

            var block = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(block);

            // Read before the parts are turned into a plane seen from below, which the context's words are not.
            GeoPoint3? words = ContextWordsOf(dimension, picture);

            // Words the default holds put somewhere are the new scale's where they are (AutoCAD 2021 copies them), but for a
            // radius or a diameter whose words the new size takes elsewhere: the context holds where they are then, at their
            // default place where that is where they are.
            bool placed = !dimension.UsingDefaultTextPosition;
            bool verbatim = placed;

            if (
                placed
                && (dimension is DxfRadialDimension || dimension is DxfDiametricDimension)
                && RecordedPoint(picture) is GeoPoint3 by
                && (P2(by) - P2(dimension.TextPosition)).Length > Tolerance.Default.EqualPoint
            )
            {
                dimension.UsingDefaultTextPosition = true;
                List<DxfEntity> usual = PictureAtScale(dimension, scale);
                placed = !(
                    usual != null
                    && ContextWordsOf(dimension, usual) is GeoPoint3 there
                    && words.HasValue
                    && (P2(there) - P2(words.Value)).Length <= Tolerance.Default.EqualPoint
                );
                dimension.UsingDefaultTextPosition = !placed;
                verbatim = false;
                words = placed ? by : words;
            }

            if (!placed)
            {
                UpdateFittedArcPoint(dimension, picture);
            }

            AngularDefinitionPoints(dimension, picture);

            if (dimension.Normal.Z < 0.0)
            {
                PlacePictureInOcs(dimension.Normal, picture);
            }

            DropLineweights(database.File, picture);
            Fill(block, picture);

            if (TryScaleRatio(scale, out double ratio))
            {
                BreakAgain(dimension, block, ratio);
            }

            dimension.AddDimensionContext(
                scale,
                block,
                verbatim ? WordsInPlane(dimension) : words ?? dimension.TextPosition
            );

            foreach (DxfDBObject.DimensionPicture held in dimension.DimensionPictures())
            {
                if (held.Block == block)
                {
                    WritePoints(dimension, held.Key);
                }
            }

            LoadState(dimension, record);
        }

        /// <summary>
        /// The point a context records for words at their default place in a picture: the middle of the words of a radius or a
        /// diameter, as its record holds it (AutoCAD 2021 writes (3619.74, 1825.04) for "R10.00" above its line at 1:2), else
        /// what <c>RecordedPoint</c> says.
        /// </summary>
        private static GeoPoint3? ContextWordsOf(DxfDimension dimension, List<DxfEntity> picture) =>
            (dimension is DxfRadialDimension || dimension is DxfDiametricDimension)
            && picture.FindAll(e => e is DxfMText).Count == 1
                ? ((DxfMText)picture.Find(e => e is DxfMText)).Location
                : RecordedPoint(picture);

        /// <summary>
        /// Draws every picture of an annotative dimension anew, each block at the scale of its context, as <see cref="Redraw(DxfDimension, DxfDatabase, HashSet{string}, Action)"/>
        /// draws a dimension of one, from what that context holds for itself (the record for the default): words put somewhere
        /// stay there at their scale alone, the middle of words at their default place is written into their context, and the
        /// record's words and measurement are those of the default.
        /// </summary>
        private static bool RedrawAnnotative(
            DxfDimension dimension,
            DxfDatabase database = null,
            HashSet<string> sharedPictures = null
        )
        {
            var drawn = new List<KeyValuePair<DxfDBObject.DimensionPicture, List<DxfEntity>>>();
            var states = new List<ScaleState>();
            Dictionary<string, DxfItem> items = ContextItems(dimension);
            ScaleState record = StateOfRecord(dimension);
            double radius = RadiusOf(dimension);
            DxfBlockTableRecord own = dimension.DimBlock;

            try
            {
                foreach (DxfDBObject.DimensionPicture held in dimension.DimensionPictures())
                {
                    if (held.Block == null || !held.Block.IsAnonymous)
                    {
                        return false;
                    }

                    ScaleState state = record;

                    if (!held.IsDefault && items.TryGetValue(held.Scale.Handle, out DxfItem context))
                    {
                        LoadState(dimension, record);
                        state = StateOfContext(dimension, context);
                        Follow(dimension, state, radius);
                    }

                    LoadState(dimension, state);

                    // What a builder reads of the old picture (the landing of a radius's words) is this scale's.
                    dimension.DimBlock = held.Block;
                    List<DxfEntity> picture = PictureAtScale(dimension, held.Scale);

                    if (picture == null)
                    {
                        return false;
                    }

                    states.Add(state);
                    drawn.Add(new KeyValuePair<DxfDBObject.DimensionPicture, List<DxfEntity>>(held, picture));
                }
            }
            finally
            {
                if (own != null)
                {
                    dimension.DimBlock = own;
                }

                LoadState(dimension, record);
            }

            if (
                database != null
                && dimension.DimBlock != null
                && dimension.DimBlock.IsAnonymous
                && IsSharedPicture(database, dimension, dimension.DimBlock, sharedPictures)
            )
            {
                GiveNewPicture(database, dimension);
                CopyContextPictures(database, dimension, dimension.DimBlock);
                IReadOnlyList<DxfDBObject.DimensionPicture> refreshed = dimension.DimensionPictures();

                for (int i = 0; i < drawn.Count && i < refreshed.Count; i++)
                {
                    drawn[i] = new KeyValuePair<DxfDBObject.DimensionPicture, List<DxfEntity>>(
                        refreshed[i],
                        drawn[i].Value
                    );
                }
            }

            dimension.ClearDimBlockPosition();

            // The default last, so that the record is left as it holds it.
            foreach (int index in Enumerable.Range(0, drawn.Count).OrderBy(i => drawn[i].Key.IsDefault).ThenBy(i => i))
            {
                KeyValuePair<DxfDBObject.DimensionPicture, List<DxfEntity>> pair = drawn[index];
                LoadState(dimension, states[index]);

                foreach (DxfEntity old in pair.Key.Block.ToList())
                {
                    old.Erase();
                }

                GeoPoint3? words = ContextWordsOf(dimension, pair.Value);

                if (pair.Key.IsDefault)
                {
                    Recorded(dimension, pair.Value);
                }
                else
                {
                    // Each scale's arc point where its own words fit, and its DEFPOINTS points, as the default's are written.
                    if (dimension.UsingDefaultTextPosition)
                    {
                        UpdateFittedArcPoint(dimension, pair.Value);
                    }

                    AngularDefinitionPoints(dimension, pair.Value);
                }

                if (dimension.Normal.Z < 0.0)
                {
                    PlacePictureInOcs(dimension.Normal, pair.Value);
                }

                Fill(pair.Key.Block, pair.Value);

                if (!dimension.UsingDefaultTextPosition)
                {
                    dimension.SetDimensionWords(pair.Key.Key, WordsInPlane(dimension));
                }
                else if (words.HasValue)
                {
                    dimension.SetDimensionWords(pair.Key.Key, words.Value);
                }

                WritePoints(dimension, pair.Key.Key);

                if (TryScaleRatio(pair.Key.Scale, out double ratio))
                {
                    BreakAgain(dimension, pair.Key.Block, ratio);
                }
            }

            return true;
        }

        /// <summary>The picture of a dimension at a scale of the drawing's list, its variables read as <see cref="Redraw(DxfDimension, DxfDatabase, HashSet{string}, Action)"/> reads them, DIMSCALE one over the scale.</summary>
        private static List<DxfEntity> PictureAtScale(DxfDimension dimension, DxfAnnotationScale scale)
        {
            if (!TryScaleRatio(scale, out double ratio))
            {
                return null;
            }

            DxfDimStyleTableRecord data = dimension.GetDimstyleData();
            data.Dimscale = ratio;
            DrawnAnnotative(data);
            return Picture(dimension, data, data.Dimtxt);
        }

        /// <summary>
        /// Gives the copy of an annotative dimension a picture of its own for each scale, as COPY gives it one for the default: the
        /// block of each context copied and named by the copy's context, the default's context naming the block the copy's record
        /// does. Without it a copy and its original share the pictures of the other scales, and a move of the one moves the other's.
        /// </summary>
        internal static void CopyContextPictures(DxfDatabase database, DxfDimension copy, DxfBlockTableRecord own)
        {
            if (copy.Annotative != DxfAnnotativeStates.True)
            {
                return;
            }

            foreach (DxfDBObject.DimensionPicture picture in copy.DimensionPictures())
            {
                if (picture.IsDefault)
                {
                    copy.SetContextBlock(picture.Key, own);
                    continue;
                }

                // A scale of a dimension of another drawing that came with no picture of its own.
                if (picture.Block == null)
                {
                    continue;
                }

                var extra = new DxfBlockTableRecord { Name = "*D" };
                database.BlockTable.Add(extra);

                foreach (DxfEntity part in picture.Block)
                {
                    if (!part.IsErased)
                    {
                        extra.AppendEntity(part.Clone());
                    }
                }

                copy.SetContextBlock(picture.Key, extra);
            }
        }

        /// <summary>Appends a picture's entities to a block, each on layer 0 where it names none.</summary>
        private static void Fill(DxfBlockTableRecord block, List<DxfEntity> picture)
        {
            foreach (DxfEntity entity in picture)
            {
                if (entity.Layer == null || entity.Layer.Length == 0)
                {
                    entity.Layer = "0";
                }

                block.AppendEntity(entity);
            }
        }
    }
}
