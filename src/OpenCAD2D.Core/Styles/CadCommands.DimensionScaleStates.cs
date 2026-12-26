using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Export;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What each annotation scale of a dimension holds for itself, as AutoCAD 2021 keeps it (probed in its console on dimensions
    /// of 1:50, the default, 1:100 and 1:20): the words and whether they were put there, their angle, and the points of its
    /// kind - the line point of a linear one, the arc point of an angle, the chord point of a radius. The record of the file
    /// holds the default's; an edit made at another scale is made on the record as that scale shows the dimension, and written
    /// back into that scale's context alone.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>A scale's own part of a dimension, read from the record or from a context and given to the record.</summary>
        internal sealed class ScaleState
        {
            /// <summary>The middle of the words.</summary>
            internal GeoPoint3 Words { get; set; }

            /// <summary>Whether the words were put where they are.</summary>
            internal bool Placed { get; set; }

            /// <summary>The angle of the words, in radians.</summary>
            internal double Rotation { get; set; }

            /// <summary>The values of the points, by the record's groups (10, 20 and 30 for the point of group 10).</summary>
            internal Dictionary<int, double> Points { get; } = new Dictionary<int, double>();

            /// <summary>The point of the record's group <paramref name="code"/>, else <paramref name="otherwise"/>.</summary>
            internal GeoPoint3 Point(int code, GeoPoint3 otherwise) =>
                Points.TryGetValue(code, out double x) && Points.TryGetValue(code + 10, out double y)
                    ? new GeoPoint3(x, y, Points.TryGetValue(code + 20, out double z) ? z : otherwise.Z)
                    : otherwise;

            internal void SetPoint(int code, GeoPoint3 point)
            {
                Points[code] = point.X;
                Points[code + 10] = point.Y;
                Points[code + 20] = point.Z;
            }
        }

        /// <summary>The groups of the record the points of a dimension's context are, in the order the context numbers them.</summary>
        private static int[] ContextRecordCodes(DxfDimension dimension) =>
            dimension is DxfRadialDimensionLarge ? new[] { 15, 13, 14 }
            : dimension is DxfRadialDimension ? new[] { 15 }
            : dimension is DxfDiametricDimension ? new[] { 15, 10 }
            : dimension is DxfLineAngularDimension2 ? new[] { 16 }
            : dimension is DxfOrdinateDimension ? new[] { 10, 14 }
            : new[] { 10 };

        /// <summary>What the record holds now.</summary>
        internal static ScaleState StateOfRecord(DxfDimension dimension)
        {
            var state = new ScaleState
            {
                Words = dimension.TextPosition,
                Placed = !dimension.UsingDefaultTextPosition,
                Rotation = dimension.TextRotation,
            };
            var codes = new HashSet<int>(ContextRecordCodes(dimension).SelectMany(c => new[] { c, c + 10, c + 20 }));

            foreach (DxfTypedValue group in dimension.Item.File.GroupsOf(dimension.Item))
            {
                if (
                    codes.Contains(group.TypeCode)
                    && !state.Points.ContainsKey(group.TypeCode)
                    && double.TryParse(group.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                )
                {
                    state.Points[group.TypeCode] = value;
                }
            }

            return state;
        }

        /// <summary>What a context of one of the scales holds; what it lacks is the record's.</summary>
        internal static ScaleState StateOfContext(DxfDimension dimension, DxfItem context)
        {
            ScaleState state = StateOfRecord(dimension);
            Dictionary<int, string> values = ReadContextValues(
                context,
                "AcDbDimensionObjectContextData",
                new[] { 10, 20, 294, 140 }
            );

            if (values.ContainsKey(10) && values.ContainsKey(20))
            {
                var axes = new DxfOcsTransform.Axes(dimension.Normal);
                GeoPoint3 own = state.Words;
                double z = axes.FromWorld(new GeoVector3(own.X, own.Y, own.Z)).Z;
                GeoVector3 world = axes.ToWorld(
                    new GeoVector3(ContextNumber(values, 10, 0.0), ContextNumber(values, 20, 0.0), z)
                );
                state.Words = new GeoPoint3(world.X, world.Y, world.Z);
                state.Placed = ContextNumber(values, 294, 1.0) == 0.0;
                state.Rotation = ContextNumber(values, 140, state.Rotation);
            }

            foreach (KeyValuePair<int, double> point in ContextPoints(context, dimension))
            {
                state.Points[point.Key] = point.Value;
            }

            return state;
        }

        /// <summary>
        /// Gives the record what a scale holds. What the record holds already, within the tolerance, is left as it is written.
        /// </summary>
        internal static void LoadState(DxfDimension dimension, ScaleState state)
        {
            double near = Tolerance.Default.EqualPoint;

            if ((dimension.TextPosition - state.Words).Length > near)
            {
                dimension.TextPosition = state.Words;
            }

            if (dimension.UsingDefaultTextPosition == state.Placed)
            {
                dimension.UsingDefaultTextPosition = !state.Placed;
            }

            if (Math.Abs(dimension.TextRotation - state.Rotation) > Tolerance.Default.EqualVector)
            {
                dimension.TextRotation = state.Rotation;
            }

            DxfItem record = dimension.Item;
            IReadOnlyList<DxfTypedValue> groups = record.File.GroupsOf(record);

            foreach (KeyValuePair<int, double> point in state.Points.OrderBy(p => p.Key))
            {
                for (int i = 0; i < groups.Count; i++)
                {
                    if (groups[i].TypeCode == point.Key)
                    {
                        if (!Numbers.TryRead(groups[i].Value, out double held) || Math.Abs(held - point.Value) > near)
                        {
                            record.File.SetValueAt(record, i, Numbers.Exact(point.Value + 0.0));
                        }

                        break;
                    }
                }
            }
        }

        /// <summary>
        /// A scale's points kept true to what all scales share: the line point of a linear or aligned dimension where its
        /// second extension line meets the line through the point it had (its own distance out, whatever the origins do), the
        /// chord point of a radius or a diameter on the circle, in the direction it had. A point that is there already is left as
        /// it is written.
        /// </summary>
        private static void Follow(DxfDimension dimension, ScaleState state, double radius)
        {
            double near = Tolerance.Default.EqualPoint;

            if (dimension is DxfRotatedDimension || dimension is DxfAlignedDimension)
            {
                GeoPoint2 p1;
                GeoPoint2 p2;
                GeoVector2 along;
                GeoPoint3 stored = state.Point(10, default(GeoPoint3));

                if (dimension is DxfRotatedDimension rotated)
                {
                    p2 = P2(rotated.XLine2Point);
                    double angle = LineAngleOf(rotated);
                    along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
                }
                else
                {
                    var aligned = (DxfAlignedDimension)dimension;
                    p1 = P2(aligned.XLine1Point);
                    p2 = P2(aligned.XLine2Point);
                    GeoVector2 span = p2 - p1;

                    if (span.Length <= near)
                    {
                        return;
                    }

                    along = span / span.Length;
                }

                GeoPoint2 foot = Foot(p2, P2(stored), along, ObliqueOf(dimension));

                if (IsFiniteNumber(foot.X) && IsFiniteNumber(foot.Y) && (foot - P2(stored)).Length > near)
                {
                    state.SetPoint(10, new GeoPoint3(foot.X, foot.Y, stored.Z));
                }
            }
            else if (dimension is DxfRadialDimension round && radius > near)
            {
                GeoPoint3 chord = state.Point(15, round.ChordPoint);
                ScaleChord(chord, round.Center, radius, out GeoPoint3 on);

                if ((P2(on) - P2(chord)).Length > near)
                {
                    state.SetPoint(15, on);
                }
            }
            else if (dimension is DxfDiametricDimension across && radius > near)
            {
                GeoPoint3 chord = state.Point(15, across.ChordPoint);
                GeoPoint3 far = state.Point(10, across.FarChordPoint);
                GeoPoint3 center = MiddleOf(across);
                var own = new GeoPoint3((chord.X + far.X) / 2.0, (chord.Y + far.Y) / 2.0, chord.Z);

                // The direction is that of the scale's own two points, its centre theirs.
                ScaleChord(
                    new GeoPoint3(chord.X - own.X + center.X, chord.Y - own.Y + center.Y, chord.Z),
                    center,
                    radius,
                    out GeoPoint3 on
                );

                if ((P2(on) - P2(chord)).Length > near)
                {
                    state.SetPoint(15, on);
                    state.SetPoint(10, new GeoPoint3(2.0 * center.X - on.X, 2.0 * center.Y - on.Y, far.Z));
                }
            }
        }

        private static void ScaleChord(GeoPoint3 point, GeoPoint3 center, double radius, out GeoPoint3 on)
        {
            GeoVector2 way = P2(point) - P2(center);
            on =
                way.Length <= 1E-12
                    ? point
                    : new GeoPoint3(
                        center.X + way.X / way.Length * radius,
                        center.Y + way.Y / way.Length * radius,
                        point.Z
                    );
        }

        /// <summary>The radius of the circle a radius or a diameter measures, as its record holds it; nought for another kind.</summary>
        private static double RadiusOf(DxfDimension dimension) =>
            dimension is DxfRadialDimension radial ? (P2(radial.ChordPoint) - P2(radial.Center)).Length
            : dimension is DxfDiametricDimension diametric
                ? (P2(diametric.ChordPoint) - P2(diametric.FarChordPoint)).Length / 2.0
            : 0.0;

        /// <summary>The contexts of a dimension by the handle of their scale.</summary>
        private static Dictionary<string, DxfItem> ContextItems(DxfDimension dimension)
        {
            var items = new Dictionary<string, DxfItem>(StringComparer.OrdinalIgnoreCase);

            foreach (AnnotationScaleContextInfo context in ReadAnnotationScaleContexts(dimension))
            {
                if (context.ScaleHandle != null)
                {
                    items[context.ScaleHandle] = context.Item;
                }
            }

            return items;
        }

        /// <summary>
        /// Writes into a context the points and the words' flags the record holds. The library takes an angle's arc point from
        /// group 16, which is a 2-line angle's; a 3-point angle's is its group 10, written here (AutoCAD 2021: the arc point
        /// of each scale in its context, not nought).
        /// </summary>
        private static void WritePoints(DxfDimension dimension, string key)
        {
            dimension.SetDimensionPoints(key);

            if (dimension is DxfPoint3AngularDimension three)
            {
                dimension.SetDimensionArc(key, three.ArcPoint);
            }
        }

        /// <summary>The words of a dimension in the plane of its normal, as a context holds them.</summary>
        private static GeoPoint3 WordsInPlane(DxfDimension dimension)
        {
            GeoPoint3 at = dimension.TextPosition;
            GeoVector3 plane = new DxfOcsTransform.Axes(dimension.Normal).FromWorld(new GeoVector3(at.X, at.Y, at.Z));
            return new GeoPoint3(plane.X, plane.Y, plane.Z);
        }

        /// <summary>
        /// Makes a change of a dimension at the annotation scale of its space, as AutoCAD 2021 does: the record given what the
        /// context of that scale holds, the change made, and what a scale holds for itself written into that context alone, the
        /// record's part of the other scales put back. The change may draw the dimension; the caller draws it again after. A
        /// dimension of one scale, or shown at its default, is changed as it stands.
        /// </summary>
        internal static void AtShownScale(CadDocument document, DxfDimension dimension, Action change)
        {
            if (
                !HoldsContexts(dimension)
                || !(CurrentContext(document, dimension) is AnnotationScaleContextInfo current)
                || current.IsDefault
            )
            {
                change();
                return;
            }

            ScaleState record = StateOfRecord(dimension);
            ScaleState before = StateOfContext(dimension, current.Item);
            List<KeyValuePair<DxfItem, List<KeyValuePair<int, string>>>> others = ReadAnnotationScaleContexts(dimension)
                .Where(c => c.Item != current.Item)
                .Select(c => new KeyValuePair<DxfItem, List<KeyValuePair<int, string>>>(
                    c.Item,
                    c.Item.File.TailOf(c.Item, 0)
                        .Select(g => new KeyValuePair<int, string>(g.TypeCode, g.Value))
                        .ToList()
                ))
                .ToList();
            DxfBlockTableRecord own = dimension.DimBlock;
            DxfDBObject.DimensionPicture? shown = dimension
                .DimensionPictures()
                .Where(p => string.Equals(p.Scale.Handle, current.ScaleHandle, StringComparison.OrdinalIgnoreCase))
                .Select(p => (DxfDBObject.DimensionPicture?)p)
                .FirstOrDefault();
            LoadState(dimension, before);

            // The record shows the scale's picture too: what a change reads of the picture is read of that one.
            if (shown?.Block != null)
            {
                dimension.DimBlock = shown.Value.Block;
            }

            change();

            if (own != null)
            {
                dimension.DimBlock = own;
            }

            string key = shown?.Key;

            if (key != null)
            {
                dimension.SetDimensionWords(key, WordsInPlane(dimension));
                WritePoints(dimension, key);
            }

            foreach (KeyValuePair<DxfItem, List<KeyValuePair<int, string>>> other in others)
            {
                other.Key.File.ReplaceTail(other.Key, 0, other.Value);
            }

            // A circle the change grew or shrank is every scale's.
            double radius = RadiusOf(dimension);
            LoadState(dimension, record);
            Follow(dimension, record, radius);
            LoadState(dimension, record);
        }

        /// <summary>
        /// The dimension's part of the annotation scale of its space, read and not written, for what shows the dimension as that
        /// scale has it (the grips, STRETCH's windows); null where the record says it.
        /// </summary>
        internal static ScaleState ShownState(CadDocument document, DxfDimension dimension) =>
            HoldsContexts(dimension)
            && CurrentContext(document, dimension) is AnnotationScaleContextInfo current
            && !current.IsDefault
                ? StateOfContext(dimension, current.Item)
                : null;

        // Contexts hang from an extension dictionary: asked first, as reading whether an object is annotative costs a stretch of
        // 2,000 dimensions a sixth of its time.
        private static bool HoldsContexts(DxfDimension dimension) =>
            dimension.Item.File.ExtensionDictionaryOf(dimension.Item) != null;

        /// <summary>
        /// The variables a dimension's words are laid out by at the annotation scale of its space: DIMSCALE one over the scale
        /// for an annotative one, whose own is nought.
        /// </summary>
        internal static DxfDimStyleTableRecord ShownStyle(DxfDimension dimension)
        {
            DxfDimStyleTableRecord data = dimension.GetDimstyleData();

            if (dimension.Annotative == DxfAnnotativeStates.True && dimension.Item.File.Database != null)
            {
                bool isModel = !(dimension.BlockName ?? string.Empty).StartsWith(
                    "*Paper_Space",
                    StringComparison.OrdinalIgnoreCase
                );

                if (TryScaleRatio(CurrentScale(dimension.Item.File.Database, isModel), out double ratio))
                {
                    data.Dimscale = ratio;
                    DrawnAnnotative(data);
                }
            }

            return data;
        }

        /// <summary>
        /// Takes a scale from an annotative object, as OBJECTSCALE Delete does. A dimension that loses its default scale takes
        /// the words, their angle and its line of the next, as AutoCAD 2021 rewrites the record.
        /// </summary>
        internal static void RemoveScaleFrom(DxfEntity entity, DxfAnnotationScale scale)
        {
            var dimension = entity as DxfDimension;
            bool wasDefault =
                dimension != null
                && ReadAnnotationScaleContexts(dimension)
                    .Any(c =>
                        c.IsDefault && string.Equals(c.ScaleHandle, scale.Handle, StringComparison.OrdinalIgnoreCase)
                    );
            entity.RemoveContext(scale);

            if (wasDefault && dimension.Annotative == DxfAnnotativeStates.True)
            {
                foreach (AnnotationScaleContextInfo context in ReadAnnotationScaleContexts(dimension))
                {
                    if (context.IsDefault)
                    {
                        LoadState(dimension, StateOfContext(dimension, context.Item));
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// The scales of an annotative dimension out of an exploded block, moved as the block was placed: the piece is moved
        /// before it is in the drawing, which leaves its contexts where the block's definition has them. An item of an
        /// associative array is placed again within its block, so its scales all take the record's.
        /// </summary>
        private static void FollowExplodedContexts(DxfDimension dimension, DxfBlockReference insert)
        {
            if (dimension.Annotative != DxfAnnotativeStates.True)
            {
                return;
            }

            if (CadArrays.Find(insert.Item.File.Database, insert) == null)
            {
                dimension.TransformDimensionContexts(insert.BlockTransform);
                return;
            }

            foreach (DxfDBObject.DimensionPicture held in dimension.DimensionPictures())
            {
                dimension.SetDimensionWords(held.Key, WordsInPlane(dimension));
                WritePoints(dimension, held.Key);
            }
        }

        /// <summary>
        /// Gives the annotative dimensions copied into another drawing the pictures of their scales: the contexts are copied
        /// with their blocks' names alone, and AutoCAD 2021 refuses a DXF whose context names a block it has not ("Invalid
        /// dimension block name."). The default scale takes the dimension's own block, each other one a block of its own,
        /// drawn from what its context holds.
        /// </summary>
        private static void DrawContextPictures(DxfDatabase database)
        {
            var dimensions = new List<DxfDimension>();

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                dimensions.AddRange(
                    block
                        .OfType<DxfDimension>()
                        .Where(d => d.Annotative == DxfAnnotativeStates.True && d.DimBlock != null)
                );
            }

            foreach (DxfDimension dimension in dimensions)
            {
                // Read from the contexts themselves: the library lists no picture for a scale whose block is missing.
                IReadOnlyList<AnnotationScaleContextInfo> contexts = ReadAnnotationScaleContexts(dimension);

                if (contexts.All(held => Named(database, held.Item)))
                {
                    continue;
                }

                foreach (AnnotationScaleContextInfo held in contexts)
                {
                    DxfBlockTableRecord picture = dimension.DimBlock;

                    if (!held.IsDefault)
                    {
                        picture = new DxfBlockTableRecord { Name = "*D" };
                        database.BlockTable.Add(picture);
                    }

                    WriteContextValues(
                        held.Item,
                        "AcDbDimensionObjectContextData",
                        new Dictionary<int, string> { [2] = picture.Name }
                    );
                }

                RedrawAnnotative(dimension, database);
            }
        }

        /// <summary>Whether the block a context of a dimension names is in the drawing.</summary>
        private static bool Named(DxfDatabase database, DxfItem context) =>
            ReadContextValues(context, "AcDbDimensionObjectContextData", new[] { 2 }).TryGetValue(2, out string name)
            && database.BlockTable.Has(name.Trim());

        /// <summary>
        /// ANNORESET of a dimension: every scale given the words, their angle and the points of the current one, then drawn
        /// again.
        /// </summary>
        private static void ResetDimensionScales(
            DxfDimension dimension,
            DxfDatabase database,
            DxfAnnotationScale current
        )
        {
            Dictionary<string, DxfItem> items = ContextItems(dimension);

            if (current.Handle != null && items.TryGetValue(current.Handle, out DxfItem shown))
            {
                LoadState(dimension, StateOfContext(dimension, shown));

                foreach (DxfDBObject.DimensionPicture held in dimension.DimensionPictures())
                {
                    dimension.SetDimensionWords(held.Key, WordsInPlane(dimension));
                    WritePoints(dimension, held.Key);
                }
            }

            RedrawAnnotative(dimension, database);
        }
    }
}
