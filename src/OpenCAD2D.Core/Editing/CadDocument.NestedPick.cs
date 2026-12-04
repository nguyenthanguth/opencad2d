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
        )
        {
            DxfBlockReference current = top;
            GeoTransform3 placing = top.BlockTransform;
            string carrier = top.Layer;

            // The same eight levels as REFEDIT's list of nested references.
            for (int depth = 0; depth < 8; depth++)
            {
                DxfBlockTableRecord block = current.BlockTableRecord;

                if (block == null || block.IsFromExternalReference || current is DxfMInsertBlock)
                {
                    return current;
                }

                DxfEntity best = null;
                double least = double.MaxValue;

                foreach (DxfEntity candidate in Candidates(block, false))
                {
                    if (!IsDrawn(database, candidate, carrier))
                    {
                        continue;
                    }

                    GeoAabb3 box;

                    try
                    {
                        box =
                            candidate is DxfBlockReference reference ? reference.GeometryExtentsBestFit(placing)
                            : candidate is DxfDimension dimension ? TransformBox(dimension.GeometricExtents, placing)
                            : candidate.GetTransformedCopy(placing).GeometricExtents;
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

                    if (area < least)
                    {
                        least = area;
                        best = candidate;
                    }
                }

                if (best == null)
                {
                    return current;
                }

                if (!(best is DxfBlockReference inner))
                {
                    return entity ? best : current;
                }

                current = inner;
                carrier = LayerInBlock(inner, carrier);
                placing = placing.Multiply(inner.BlockTransform);
            }

            return current;
        }

        /// <summary>The axis-aligned box enclosing the eight corners of <paramref name="box"/> after <paramref name="transform"/>.</summary>
        internal static GeoAabb3 TransformBox(GeoAabb3 box, GeoTransform3 transform)
        {
            if (box.IsEmpty)
            {
                return box;
            }

            double[] xs = { box.Min.X, box.Max.X };
            double[] ys = { box.Min.Y, box.Max.Y };
            double[] zs = { box.Min.Z, box.Max.Z };
            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double minZ = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;
            double maxZ = double.NegativeInfinity;

            for (int ix = 0; ix < 2; ix++)
            {
                for (int iy = 0; iy < 2; iy++)
                {
                    for (int iz = 0; iz < 2; iz++)
                    {
                        GeoPoint3 p = transform.Transform(new GeoPoint3(xs[ix], ys[iy], zs[iz]));
                        if (p.X < minX)
                            minX = p.X;
                        if (p.Y < minY)
                            minY = p.Y;
                        if (p.Z < minZ)
                            minZ = p.Z;
                        if (p.X > maxX)
                            maxX = p.X;
                        if (p.Y > maxY)
                            maxY = p.Y;
                        if (p.Z > maxZ)
                            maxZ = p.Z;
                    }
                }
            }

            return new GeoAabb3(new GeoPoint3(minX, minY, minZ), new GeoPoint3(maxX, maxY, maxZ));
        }

        /// <summary>The layer an object of a block is drawn on: its own, or where that is layer 0 the layer of the reference it is in.</summary>
        internal static string LayerInBlock(DxfEntity entity, string carrier) =>
            carrier != null && string.Equals(entity.Layer, "0", StringComparison.Ordinal) ? carrier : entity.Layer;

        /// <summary>
        /// Whether an object of a block is drawn: not made invisible, and on a layer that is on and thawed, as AutoCAD's nested
        /// pick reaches only what is drawn. A layer the drawing does not hold is taken as drawn.
        /// </summary>
        internal static bool IsDrawn(DxfDatabase database, DxfEntity entity, string carrier)
        {
            if (!entity.Visible)
            {
                return false;
            }

            string name = LayerInBlock(entity, carrier);

            if (string.IsNullOrEmpty(name) || !database.LayerTable.Has(name))
            {
                return true;
            }

            DxfLayerTableRecord layer = database.LayerTable[name];
            return !layer.IsOff && !layer.IsFrozen;
        }
    }
}
