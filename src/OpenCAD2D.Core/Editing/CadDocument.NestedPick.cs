using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The object inside a block reference that a point reaches, which LAYOFF and LAYFRZ take the layer of by their Block
    /// selection setting.
    /// </summary>
    public sealed partial class CadDocument
    {
        /// <summary>
        /// The object a pick on a block reference means at a nesting level, as AutoCAD 2021's LAYOFF and LAYFRZ take it: going
        /// down from the reference, at each block the object whose box, put where the references draw it, holds the point within
        /// the aperture, the smallest where several do and the first of the block on a tie (the way REFEDIT's nested pick takes
        /// one); a reference it finds is gone into, an object that is none ends the descent. Block nesting level Block takes the
        /// reference the object is in, the innermost; Entity the object itself; None the reference picked.
        /// </summary>
        /// <param name="database">The drawing, whose layers say which objects are drawn: one on a frozen or switched-off layer
        /// (layer 0 inside a block being the layer of the reference it is in), or made invisible, is not reached.</param>
        /// <param name="top">The reference picked, in a space.</param>
        /// <param name="at">The point it was picked at, in the drawing.</param>
        /// <param name="aperture">How far from an object's box the point still reaches it.</param>
        /// <param name="entity">Whether the object itself is wanted rather than the reference it is in.</param>
        /// <returns>The object; <paramref name="top"/> where nothing inside it is reached, or the block is an external
        /// reference's or an array's, whose objects are not gone into.</returns>
        internal static DxfEntity FindNestedPick(
            DxfDatabase database,
            DxfBlockReference top,
            GeoPoint2 at,
            double aperture,
            bool entity
        ) => NestedFrom(database, null, null, top, at, aperture, entity, out _, out _);

        /// <summary>
        /// The name of the layer a pick on a block reference means for LAYOFF and LAYFRZ, which <see cref="FindNestedPick"/>
        /// gives the object of, but going into an external reference as into a block, as AutoCAD 2021 does: the object of the
        /// drawing it names is on that drawing's layer under the reference's name (<c>grid|WALL</c>), layer 0 staying layer 0, and an
        /// external reference inside that drawing is gone into the same way, its layers named after it (<c>column|WALL</c>).
        /// Block nesting level Block takes the layer of the object itself where it stands in the external reference (not in a
        /// block of it), the layer of the innermost block reference it is in otherwise whatever layer the object is on (a line on
        /// layer 0 in a block on FURN of grid: <c>grid|FURN</c>; where that block is itself on layer 0, in a block on FURN, layer
        /// 0); Entity the layer of the object itself; None the layer of the reference picked.
        /// </summary>
        /// <param name="top">The reference picked, in a space.</param>
        /// <param name="at">The point it was picked at, in the drawing.</param>
        /// <param name="aperture">How far from an object's box the point still reaches it.</param>
        /// <param name="entity">Whether the object itself is wanted rather than the block reference it is in.</param>
        /// <param name="holder">The layer of the reference the object is in, the innermost, named as the layer is (<c>a|FURN</c>
        /// for one placed in the external reference a on FURN, the layer of <paramref name="top"/> for one placed in the drawing):
        /// what a layer the drawing has no record of falls back to.</param>
        /// <returns>The layer's name as the drawing's table holds it; where nothing inside the reference is reached, or its
        /// file is not found or is unloaded, the layer of the reference.</returns>
        internal string FindNestedLayer(
            DxfBlockReference top,
            GeoPoint2 at,
            double aperture,
            bool entity,
            out string holder
        )
        {
            NestedFrom(Database, Xrefs, DrawingFolder, top, at, aperture, entity, out string layer, out holder);
            return layer;
        }

        // The descent of FindNestedPick; given the external references of the drawing and its folder it goes into them too, and
        // says the name of the layer it means in the drawing's table, and the layer of the reference the object is in. A text is
        // reached anywhere on its box where the drawing's fonts are known (that is, where the references are given, as for LAYOFF),
        // at its point alone where they are not (the pick of a snap or of nentselp).
        private static DxfEntity NestedFrom(
            DxfDatabase database,
            CadXrefManager xrefs,
            string folder,
            DxfBlockReference top,
            GeoPoint2 at,
            double aperture,
            bool entity,
            out string layer,
            out string holder
        )
        {
            using (var measures = new TextMeasures(xrefs?.Document))
            {
                return NestedFrom(database, xrefs, folder, top, at, aperture, entity, measures, out layer, out holder);
            }
        }

        private static DxfEntity NestedFrom(
            DxfDatabase database,
            CadXrefManager xrefs,
            string folder,
            DxfBlockReference top,
            GeoPoint2 at,
            double aperture,
            bool entity,
            TextMeasures measures,
            out string layer,
            out string holder
        )
        {
            DxfBlockReference current = top;
            GeoTransform3 outer = GeoTransform3.Identity;
            GeoTransform3 placing = top.BlockTransform;
            string carrier = top.Layer;

            // What the layers of the drawing the objects in hand come from are named after: "" for the drawing itself,
            // "grid|" for the objects of an external reference named grid, as the layer table and the display name them (the
            // objects of a reference inside grid are "column|", not "grid|column|": AutoCAD 2021 names a nested one so).
            // Where is that of the reference in hand, inside that of the objects of its block or of the drawing it names.
            string where = string.Empty;

            // The drawing the objects in hand are in: the host's, or the one the last external reference gone into names.
            DxfDatabase owner = database;

            // The same eight levels as REFEDIT's list of nested references.
            for (int depth = 0; depth < 8; depth++)
            {
                DxfBlockTableRecord block = current.BlockTableRecord;
                DxfBlockTableRecord source = null;
                CadXrefContent opened = null;
                GeoTransform3 into = placing;
                string inside = where;
                bool inXref = false;

                if (block != null && !(current is DxfMInsertBlock))
                {
                    if (!block.IsFromExternalReference)
                    {
                        source = block;
                    }
                    else
                    {
                        CadXrefContent content = xrefs?.ContentOf(block, folder, out _);

                        if (content != null)
                        {
                            opened = content;
                            source = content.Database.ModelSpace;
                            into = outer.Multiply(PlacingOf(current, content));
                            inside = block.Name + "|";
                            inXref = true;
                            folder = System.IO.Path.GetDirectoryName(content.FullPath);
                            carrier = null;
                        }
                    }
                }

                if (source == null)
                {
                    layer = holder = NameOf(current.Layer, where);
                    return current;
                }

                DxfEntity best = null;
                double least = double.PositiveInfinity;

                // The objects of a drawing an external reference names come with their boxes in its own coordinates, worked out
                // once: a pick skips at once those that, moved to where the reference draws them, are not near the point, and
                // copies and places only the rest.
                IEnumerable<(DxfEntity Entity, GeoAabb3? Known)> pool =
                    opened != null
                        ? opened
                            .BoxedObjects()
                            .Select(b => (b.Entity, measures.CoarseBoxOf(b.Entity, b.Box, opened.Database)))
                        : Candidates(source, false).Select(e => (e, (GeoAabb3?)null));
                owner = opened != null ? opened.Database : owner;

                foreach ((DxfEntity candidate, GeoAabb3? known) in pool)
                {
                    if (known is GeoAabb3 kept)
                    {
                        GeoAabb3 coarse = kept.IsEmpty ? kept : kept.TransformBy(into);

                        if (
                            coarse.IsEmpty
                            || at.X < coarse.Min.X - aperture
                            || at.X > coarse.Max.X + aperture
                            || at.Y < coarse.Min.Y - aperture
                            || at.Y > coarse.Max.Y + aperture
                        )
                        {
                            continue;
                        }
                    }

                    if (!IsDrawn(database, candidate, carrier, inside))
                    {
                        continue;
                    }

                    GeoAabb3 box;
                    bool unbounded = false;

                    try
                    {
                        if (
                            xrefs != null
                            && candidate is DxfBlockReference nested
                            && !(nested is DxfMInsertBlock)
                            && nested.BlockTableRecord != null
                            && nested.BlockTableRecord.IsFromExternalReference
                        )
                        {
                            // A reference to an external reference of its own: its block holds no shape here, so it is
                            // boxed by the drawing it names, as REFEDIT boxes it.
                            CadXrefContent below = xrefs.ContentOf(nested.BlockTableRecord, folder, out _);

                            if (below == null)
                            {
                                continue;
                            }

                            GeoAabb3? model = below.ModelBox();
                            unbounded = model == null;
                            box = unbounded
                                ? GeoAabb3.Empty
                                : model.Value.TransformBy(into.Multiply(PlacingOf(nested, below)));
                        }
                        else
                        {
                            box =
                                candidate is DxfBlockReference reference ? measures.ExtentsOf(reference, into, owner)
                                : candidate is DxfDimension dimension ? into.Transform(dimension.GeometricExtents)
                                : measures.ExtentsOf(candidate, into, owner);
                        }
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException
                            || exception is InvalidOperationException
                            || exception is NotSupportedException
                        )
                    {
                        // An object that cannot be placed is not one the pick can reach.
                        continue;
                    }

                    if (
                        !unbounded
                        && (
                            box.IsEmpty
                            || at.X < box.Min.X - aperture
                            || at.X > box.Max.X + aperture
                            || at.Y < box.Min.Y - aperture
                            || at.Y > box.Max.Y + aperture
                        )
                    )
                    {
                        continue;
                    }

                    double area = unbounded ? double.MaxValue : (box.Max.X - box.Min.X) * (box.Max.Y - box.Min.Y);

                    if (best == null || area < least)
                    {
                        least = area;
                        best = candidate;
                    }
                }

                if (best == null)
                {
                    layer = holder = NameOf(current.Layer, where);
                    return current;
                }

                if (!(best is DxfBlockReference inner))
                {
                    // AutoCAD 2021 (accoreconsole, LAYOFF with Block nesting level Block): an object standing in an external
                    // reference itself gives its own layer, layer 0 too; one inside a block of it gives the layer of that block's
                    // reference, whatever layer the object is on (a line on layer 0 in a block on FURN of grid: grid|FURN), however
                    // deep the reference is nested.
                    if (entity || inXref)
                    {
                        layer = NameOf(best.Layer, inside);
                        holder = NameOf(current.Layer, where);
                        return best;
                    }

                    layer = holder = NameOf(current.Layer, where);
                    return current;
                }

                current = inner;
                carrier = LayerInBlock(inner, carrier, inside);
                outer = into;
                placing = into.Multiply(inner.BlockTransform);
                where = inside;
            }

            layer = holder = NameOf(current.Layer, where);
            return current;
        }

        /// <summary>
        /// The words of the texts a pick measures, in the fonts of the document that shows the drawing: the drawing of a text (the
        /// host's, or one an external reference names) is lent them once for the pick, whatever number of texts it meets, and the
        /// box of what a block holds is worked out once for each block, whatever number of references to it there are.
        /// </summary>
        private sealed class TextMeasures : IDisposable
        {
            private readonly CadDocument _document;
            private readonly Dictionary<DxfDatabase, IDisposable> _lent = new Dictionary<DxfDatabase, IDisposable>();
            private readonly Dictionary<DxfBlockTableRecord, bool> _holds = new Dictionary<DxfBlockTableRecord, bool>();
            private readonly HashSet<DxfBlockTableRecord> _walking = new HashSet<DxfBlockTableRecord>();
            private readonly HashSet<DxfBlockTableRecord> _boxing = new HashSet<DxfBlockTableRecord>();
            private bool _met;
            private readonly Dictionary<DxfBlockTableRecord, GeoAabb3> _boxes =
                new Dictionary<DxfBlockTableRecord, GeoAabb3>();

            internal TextMeasures(CadDocument document)
            {
                _document = document;
            }

            /// <summary>
            /// The box the pool of a drawing's objects is first sifted by: that of a text taken from where it is placed and how many
            /// letters it has (a box that holds its words however the fonts draw them, as the hatch finder takes it); that of a
            /// reference to a block that holds a text, the box of what the block holds, measured once for the block, put where the
            /// reference places it, not the point the drawing's extents give for it before its fonts are known; any other object keeps
            /// the box it has.
            /// </summary>
            internal GeoAabb3? CoarseBoxOf(DxfEntity entity, GeoAabb3? known, DxfDatabase owner)
            {
                if (_document == null)
                {
                    return known;
                }

                if (
                    (entity is DxfDBText || entity is DxfMText)
                    && CadBoundaryFinder.CoarseTextBox(entity, out DisplayBox coarse)
                )
                {
                    return new GeoAabb3(
                        new GeoPoint3(coarse.MinX, coarse.MinY, 0.0),
                        new GeoPoint3(coarse.MaxX, coarse.MaxY, 0.0)
                    );
                }

                if (
                    !(entity is DxfBlockReference reference)
                    || reference is DxfMInsertBlock
                    || !Holds(reference.BlockTableRecord, 0)
                )
                {
                    return known;
                }

                try
                {
                    return Placed(HeldBox(reference.BlockTableRecord, owner), reference.BlockTransform);
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    // What cannot be measured is not sifted out: its box is the one it has.
                    return null;
                }
            }

            /// <summary>The extents of an object put where a reference draws it; a text, or a block that holds one, measured in its drawing's fonts where they are known.</summary>
            internal GeoAabb3 ExtentsOf(DxfEntity entity, GeoTransform3 into, DxfDatabase owner)
            {
                if (_document != null && (entity is DxfDBText || entity is DxfMText))
                {
                    Lend(owner);
                }

                if (
                    _document != null
                    && entity is DxfBlockReference reference
                    && !(reference is DxfMInsertBlock)
                    && Holds(reference.BlockTableRecord, 0)
                )
                {
                    return Placed(HeldBox(reference.BlockTableRecord, owner), into.Multiply(reference.BlockTransform));
                }

                return entity is DxfBlockReference placed
                    ? placed.GeometryExtentsBestFit(into)
                    : entity.GetTransformedCopy(into).GeometricExtents;
            }

            // The box of what a block holds, in the block's own coordinates, its texts by their words: worked out once.
            private GeoAabb3 HeldBox(DxfBlockTableRecord block, DxfDatabase owner)
            {
                if (_boxes.TryGetValue(block, out GeoAabb3 kept))
                {
                    return kept;
                }

                if (!_boxing.Add(block))
                {
                    // A block that inserts itself, through others or not, adds nothing to its own box here.
                    _met = true;
                    return GeoAabb3.Empty;
                }

                Lend(owner);
                bool metBefore = _met;
                _met = false;
                GeoAabb3 whole = GeoAabb3.Empty;

                foreach (DxfEntity inner in block)
                {
                    if (inner.IsErased || inner is DxfAttributeDefinition)
                    {
                        continue;
                    }

                    GeoAabb3 box =
                        inner is DxfBlockReference nested
                        && !(nested is DxfMInsertBlock)
                        && Holds(nested.BlockTableRecord, 0)
                            ? Placed(HeldBox(nested.BlockTableRecord, owner), nested.BlockTransform)
                        : inner is DxfBlockReference other ? other.GeometryExtentsBestFit(GeoTransform3.Identity)
                        : inner.GeometricExtents;

                    if (!box.IsEmpty)
                    {
                        whole = whole.Union(box);
                    }
                }

                _boxing.Remove(block);

                if (!_met)
                {
                    _boxes[block] = whole;
                }

                _met |= metBefore;
                return whole;
            }

            // A box moved by a transform; an empty one stays empty.
            private static GeoAabb3 Placed(GeoAabb3 box, GeoTransform3 transform) =>
                box.IsEmpty ? box : box.TransformBy(transform);

            // Lends the fonts of a drawing, once for the pick.
            private void Lend(DxfDatabase owner)
            {
                if (!_lent.ContainsKey(owner))
                {
                    _lent.Add(owner, new Lisp.LispActiveX.MeasuringScope(_document, owner));
                }
            }

            // Whether a block holds a text, or a reference to a block that holds one, down the four levels the pick goes below it.
            // What is known of a block is kept only where it is the whole answer: a yes always, a no only where the walk was not
            // cut short by the four levels, or by the block inserting itself, as the same block reached from further up has less
            // of the four levels left to see its text with.
            private bool Holds(DxfBlockTableRecord block, int depth) => Holds(block, depth, out _);

            private bool Holds(DxfBlockTableRecord block, int depth, out bool whole)
            {
                whole = true;

                if (block == null)
                {
                    return false;
                }

                if (_holds.TryGetValue(block, out bool held))
                {
                    return held;
                }

                if (depth >= 4 || !_walking.Add(block))
                {
                    whole = false;
                    return false;
                }

                bool complete = true;

                foreach (DxfEntity inner in block)
                {
                    if (inner is DxfDBText || inner is DxfMText)
                    {
                        held = true;
                        break;
                    }

                    if (inner is DxfBlockReference reference)
                    {
                        if (Holds(reference.BlockTableRecord, depth + 1, out bool innerWhole))
                        {
                            held = true;
                            break;
                        }

                        complete &= innerWhole;
                    }
                }

                _walking.Remove(block);
                whole = held || complete;

                if (whole)
                {
                    _holds[block] = held;
                }

                return held;
            }

            public void Dispose()
            {
                foreach (IDisposable scope in _lent.Values)
                {
                    scope.Dispose();
                }
            }
        }

        /// <summary>The name a layer of an object has in the drawing's table: layer 0 is layer 0, any other under the name of the external reference its drawing is read as, <c>grid|WALL</c>; the layer itself for an object of the drawing.</summary>
        private static string NameOf(string layer, string prefix) =>
            prefix.Length == 0 || string.Equals(layer, "0", StringComparison.Ordinal) ? layer : prefix + layer;

        /// <summary>The layer an object of a block is drawn on: its own, or where that is layer 0 the layer of the reference it is in.</summary>
        internal static string LayerInBlock(DxfEntity entity, string carrier) =>
            LayerInBlock(entity, carrier, string.Empty);

        // As above for an object of a drawing an external reference names, whose layers are in the table under prefix.
        private static string LayerInBlock(DxfEntity entity, string carrier, string prefix) =>
            carrier != null && string.Equals(entity.Layer, "0", StringComparison.Ordinal)
                ? carrier
                : NameOf(entity.Layer, prefix);

        /// <summary>
        /// Whether an object of a block is drawn: not made invisible, and on a layer that is on and thawed, as AutoCAD's nested
        /// pick reaches only what is drawn. A layer the drawing does not hold is taken as drawn.
        /// </summary>
        internal static bool IsDrawn(DxfDatabase database, DxfEntity entity, string carrier) =>
            IsDrawn(database, entity, carrier, string.Empty);

        /// <summary>
        /// A test of whether an object is drawn, as <see cref="IsDrawn(DxfDatabase, DxfEntity, string)"/> says it, for a walk over
        /// many objects of one drawing: the layers are read once into a name map that answers for each object, with each
        /// layer's IsOff and IsFrozen kept in it, so that no object asks the layer table at all. The drawing's layers are
        /// not to change while the test is in use.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The test.</returns>
        internal static Func<DxfEntity, bool> DrawnTest(DxfDatabase database)
        {
            var hidden = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                string layerName = layer.Name;

                // The first of two layers named alike but for their case is the one a name finds.
                if (layerName != null && !hidden.ContainsKey(layerName))
                {
                    hidden.Add(layerName, layer.IsOff || layer.IsFrozen);
                }
            }

            return entity =>
            {
                if (!entity.Visible)
                {
                    return false;
                }

                string name = LayerInBlock(entity, null);

                return string.IsNullOrEmpty(name) || !hidden.TryGetValue(name.Trim(), out bool off) || !off;
            };
        }

        // As above for an object of a drawing an external reference names, whose layers are in the table under prefix.
        private static bool IsDrawn(DxfDatabase database, DxfEntity entity, string carrier, string prefix)
        {
            if (!entity.Visible)
            {
                return false;
            }

            string name = LayerInBlock(entity, carrier, prefix);

            if (string.IsNullOrEmpty(name) || !database.LayerTable.Has(name))
            {
                return true;
            }

            DxfLayerTableRecord layer = database.LayerTable[name];
            return !layer.IsOff && !layer.IsFrozen;
        }
    }
}
