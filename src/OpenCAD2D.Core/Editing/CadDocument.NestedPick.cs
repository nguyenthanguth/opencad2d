using System;
using System.Collections.Generic;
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
        ) => NestedFrom(database, null, null, top, at, aperture, entity, out _);

        /// <summary>
        /// The name of the layer a pick on a block reference means for LAYOFF and LAYFRZ, which <see cref="FindNestedPick"/>
        /// gives the object of, but going into an external reference as into a block, as AutoCAD 2021 does: the object of the
        /// drawing it names is on that drawing's layer under the reference's name (<c>grid|WALL</c>), layer 0 staying layer 0.
        /// Block nesting level Block takes the layer of the object itself where it stands in the external reference (not in a
        /// block of it) or is on layer 0, the layer of the innermost block reference it is in otherwise; Entity the layer of
        /// the object itself; None the layer of the reference picked.
        /// </summary>
        /// <param name="top">The reference picked, in a space.</param>
        /// <param name="at">The point it was picked at, in the drawing.</param>
        /// <param name="aperture">How far from an object's box the point still reaches it.</param>
        /// <param name="entity">Whether the object itself is wanted rather than the block reference it is in.</param>
        /// <returns>The layer's name as the drawing's table holds it; where nothing inside the reference is reached, or its
        /// file is not found or is unloaded, the layer of the reference.</returns>
        internal string FindNestedLayer(DxfBlockReference top, GeoPoint2 at, double aperture, bool entity)
        {
            NestedFrom(Database, Xrefs, DrawingFolder, top, at, aperture, entity, out string layer);
            return layer;
        }

        // The descent of FindNestedPick; given the external references of the drawing and its folder it goes into them too, and
        // says the name of the layer it means in the drawing's table.
        private static DxfEntity NestedFrom(
            DxfDatabase database,
            CadXrefManager xrefs,
            string folder,
            DxfBlockReference top,
            GeoPoint2 at,
            double aperture,
            bool entity,
            out string layer
        )
        {
            DxfBlockReference current = top;
            GeoTransform3 outer = GeoTransform3.Identity;
            GeoTransform3 placing = top.BlockTransform;
            string carrier = top.Layer;

            // What the layers of the drawing the objects in hand come from are named after: "" for the drawing itself,
            // "grid|" for the objects of an external reference named grid. Where is that of the reference in hand, inside
            // that of the objects of its block or of the drawing it names.
            string where = string.Empty;

            // The same eight levels as REFEDIT's list of nested references.
            for (int depth = 0; depth < 8; depth++)
            {
                DxfBlockTableRecord block = current.BlockTableRecord;
                DxfBlockTableRecord source = null;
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
                            source = content.Database.ModelSpace;
                            into = outer.Multiply(PlacingOf(current, content));
                            inside = where + block.Name + "|";
                            inXref = true;
                            folder = System.IO.Path.GetDirectoryName(content.FullPath);
                            carrier = null;
                        }
                    }
                }

                if (source == null)
                {
                    layer = NameOf(current.Layer, where);
                    return current;
                }

                DxfEntity best = null;
                double least = double.PositiveInfinity;

                foreach (DxfEntity candidate in Candidates(source, false))
                {
                    if (!IsDrawn(database, candidate, carrier, inside))
                    {
                        continue;
                    }

                    GeoAabb3 box;

                    try
                    {
                        box =
                            candidate is DxfBlockReference reference ? reference.GeometryExtentsBestFit(into)
                            : candidate is DxfDimension dimension ? into.Transform(dimension.GeometricExtents)
                            : candidate.GetTransformedCopy(into).GeometricExtents;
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
                        box.IsEmpty
                        || at.X < box.Min.X - aperture
                        || at.X > box.Max.X + aperture
                        || at.Y < box.Min.Y - aperture
                        || at.Y > box.Max.Y + aperture
                    )
                    {
                        continue;
                    }

                    double area = (box.Max.X - box.Min.X) * (box.Max.Y - box.Min.Y);

                    if (best == null || area < least)
                    {
                        least = area;
                        best = candidate;
                    }
                }

                if (best == null)
                {
                    layer = NameOf(current.Layer, where);
                    return current;
                }

                if (!(best is DxfBlockReference inner))
                {
                    // AutoCAD 2021 (accoreconsole, LAYOFF with Block nesting level Block): an object standing in an external
                    // reference itself, or on layer 0 inside a block of one, gives its own layer, not that of the block.
                    if (entity || inXref || (inside.Length > 0 && best.Layer == "0"))
                    {
                        layer = NameOf(best.Layer, inside);
                        return best;
                    }

                    layer = NameOf(current.Layer, where);
                    return current;
                }

                current = inner;
                carrier = LayerInBlock(inner, carrier, inside);
                outer = into;
                placing = into.Multiply(inner.BlockTransform);
                where = inside;
            }

            layer = NameOf(current.Layer, where);
            return current;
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
