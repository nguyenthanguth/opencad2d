using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The SPATIAL_FILTER of a clip as a tool defines it (OpenCAD2D.Mgd's SpatialFilter): points, the normal and height of
    /// their plane, the planes of the depth, and the two matrices as given, where the library's ClipTo makes them of the
    /// reference's placing.
    /// </summary>
    internal static class CadSpatialClips
    {
        private const string Marker = "AcDbSpatialFilter";

        /// <summary>What a definition says; a plane of null is none.</summary>
        internal sealed class Definition
        {
            internal IReadOnlyList<GeoPoint2> Points;
            internal GeoVector3 Normal;
            internal double Elevation;
            internal double? Front;
            internal double? Back;
            internal bool Enabled;
        }

        /// <summary>
        /// The 3 by 4 matrix, row by row, from the world into the clip system of a plane: its axes by AutoCAD's arbitrary axis
        /// rule, the third row the normal as given, not of length one, as AutoCAD 2021 writes it.
        /// </summary>
        internal static double[] ClipMatrix(GeoVector3 normal, double elevation)
        {
            double length = Math.Sqrt(normal.X * normal.X + normal.Y * normal.Y + normal.Z * normal.Z);
            var unit = new GeoVector3(normal.X / length, normal.Y / length, normal.Z / length);
            GeoVector3 across =
                Math.Abs(unit.X) < 1.0 / 64 && Math.Abs(unit.Y) < 1.0 / 64
                    ? new GeoVector3(unit.Z, 0.0, -unit.X)
                    : new GeoVector3(-unit.Y, unit.X, 0.0);
            double size = Math.Sqrt(across.X * across.X + across.Y * across.Y + across.Z * across.Z);
            var x = new GeoVector3(across.X / size, across.Y / size, across.Z / size);
            var y = new GeoVector3(
                unit.Y * x.Z - unit.Z * x.Y,
                unit.Z * x.X - unit.X * x.Z,
                unit.X * x.Y - unit.Y * x.X
            );
            return new[]
            {
                x.X,
                x.Y,
                x.Z,
                0.0,
                y.X,
                y.Y,
                y.Z,
                0.0,
                normal.X,
                normal.Y,
                normal.Z,
                -elevation * length * length + 0.0,
            };
        }

        /// <summary>
        /// Puts a new filter under a name of a dictionary, its matrix into the block the identity, as AutoCAD 2021 writes a
        /// filter a tool defines. Run inside an edit.
        /// </summary>
        internal static DxfSpatialFilter Add(DxfDBDictionary into, string key, Definition definition)
        {
            List<KeyValuePair<int, string>> groups = StateOf(definition, DxfSpatialFilter.Identity()).Groups();
            into.Add(key, "SPATIAL_FILTER", b =>
            {
                b.Group(100, "AcDbFilter");
                b.Group(100, Marker);

                foreach (KeyValuePair<int, string> group in groups)
                {
                    b.Group(group.Key, group.Value);
                }
            });
            into.Item.File.AddClass("SPATIAL_FILTER", Marker, 0);
            into.Item.File.CountClass("SPATIAL_FILTER");
            return (DxfSpatialFilter)into.GetAt(key);
        }

        /// <summary>
        /// Defines a filter anew: its points, plane, depth and whether it is on, the matrix into the block kept as it was; a
        /// clip turned inside out is turned back. Run inside an edit.
        /// </summary>
        internal static void Redefine(DxfSpatialFilter filter, Definition definition)
        {
            filter.IsInverted = false;
            DxfSpatialFilter.State state = StateOf(definition, filter.InverseBlockTransform.ToArray());
            IReadOnlyList<DxfTypedValue> groups = filter.Item.File.GroupsOf(filter.Item);
            int start = 0;

            while (start < groups.Count && !(groups[start].TypeCode == 100 && groups[start].Value.Trim() == Marker))
            {
                start++;
            }

            filter.Item.File.ReplaceTail(filter.Item, start + 1, state.Groups());
        }

        /// <summary>
        /// Turns a clip inside out, or back. The library draws the slit round the extents of the block the reference names,
        /// which for an external reference holds nothing here: it is drawn round the drawing referenced instead, so that what
        /// lies outside the boundary shows however far it goes. Run inside an edit.
        /// </summary>
        /// <param name="filter">The filter.</param>
        /// <param name="inverted">Whether it hides what the boundary holds.</param>
        /// <param name="document">The drawing's document, which reads the drawings referenced; null for one with none.</param>
        internal static void Invert(DxfSpatialFilter filter, bool inverted, CadDocument document)
        {
            filter.IsInverted = inverted;
            DxfBlockReference reference = inverted ? ReferenceOf(filter) : null;

            if (reference?.BlockTableRecord == null)
            {
                return;
            }

            document ??= CadDocument.From(filter.Item.File.Database);

            if (InvertedRing(document, reference, filter, filter.InvertedBoundary) is IReadOnlyList<GeoPoint2> ring)
            {
                filter.SetPoints(ring);
            }
        }

        /// <summary>
        /// The ring a reference is clipped to as it is shown and picked, in the coordinates of its block
        /// (<see cref="DxfBlockReference.ClipOutline"/>). A clip turned inside out on an external reference is drawn round what
        /// the drawing referenced holds now, as AutoCAD 2021 draws it anew when it reads it: a circle added 2 m away to a
        /// drawing attached at (100, 50) takes the box from (49.75, 9.75)-(1155.25, 895.25) to (-50.25, -75.25)-(3255.25,
        /// 2680.25). The record keeps the points it has.
        /// </summary>
        internal static IReadOnlyList<GeoPoint2> ShownOutline(
            CadDocument document,
            DxfBlockReference reference,
            DxfSpatialFilter filter
        )
        {
            // The block is looked through first: that costs less than reading the filter, and no more than drawing the block.
            if (
                document != null
                && reference.BlockTableRecord is DxfBlockTableRecord block
                && HoldsReferences(block, new HashSet<string>(StringComparer.OrdinalIgnoreCase))
                && InvertedPolygon(filter) is IReadOnlyList<GeoPoint2> polygon
                && InvertedRing(document, reference, filter, polygon) is IReadOnlyList<GeoPoint2> ring
            )
            {
                return ring.Select(p => filter.ToBlock(p)).Select(p => new GeoPoint2(p.X, p.Y)).ToList();
            }

            return reference.ClipOutline;
        }

        // The boundary of a clip turned inside out, flagged (a tool's) or written as its ring alone (XCLIP's); null for another.
        private static IReadOnlyList<GeoPoint2> InvertedPolygon(DxfSpatialFilter filter)
        {
            if (filter.IsInverted)
            {
                return filter.InvertedBoundary;
            }

            IReadOnlyList<GeoPoint2> points = filter.Points;
            return points.Count > 2 && CadXClips.TryUninvert(points, out IReadOnlyList<GeoPoint2> polygon)
                ? polygon
                : null;
        }

        /// <summary>
        /// The ring of a clip turned inside out, round what the drawings the reference names hold; null where no external
        /// reference is in what it places, whose extents the library knows.
        /// </summary>
        internal static IReadOnlyList<GeoPoint2> InvertedRing(
            CadDocument document,
            DxfBlockReference reference,
            DxfSpatialFilter filter,
            IReadOnlyList<GeoPoint2> boundary
        )
        {
            if (
                ReferencedCorners(document, reference) is not List<GeoPoint3> corners
                || !Matrix(filter.InverseBlockTransform).TryGetInverse(out GeoTransform3 outOfBlock, Tolerance.Default)
            )
            {
                return null;
            }

            GeoTransform3 into = Matrix(filter.WorldToClip).Multiply(outOfBlock);
            return RingRound(boundary, corners.Select(into.Transform).ToList());
        }

        /// <summary>The ring of a clip turned inside out round points of its clip system (<see cref="CadXClips.Inverted"/>).</summary>
        internal static IReadOnlyList<GeoPoint2> RingRound(
            IReadOnlyList<GeoPoint2> boundary,
            IReadOnlyList<GeoPoint3> points
        ) =>
            CadXClips.Inverted(
                boundary,
                new GeoPoint2(points.Min(p => p.X), points.Min(p => p.Y)),
                new GeoPoint2(points.Max(p => p.X), points.Max(p => p.Y))
            );

        /// <summary>
        /// The corners of the boxes of what the block of a reference holds, in the block's coordinates (those of the drawing
        /// referenced, for an external reference), where an external reference is among it: its block holds nothing in this
        /// drawing, so that the library's extents of the reference are empty. References nested in it are followed, those to
        /// drawings of their own too. Null where no external reference is in it, or none that is loaded holds anything.
        /// </summary>
        internal static List<GeoPoint3> ReferencedCorners(CadDocument document, DxfBlockReference reference)
        {
            DxfBlockTableRecord block = reference.BlockTableRecord;

            if (block == null || !HoldsReferences(block, new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
            {
                return null;
            }

            var corners = new List<GeoPoint3>();
            Gather(document, block, document.DrawingFolder, GeoTransform3.Identity, corners, 0);
            return corners.Count == 0 ? null : corners;
        }

        // Whether a block is an external reference or places one, however deep.
        private static bool HoldsReferences(DxfBlockTableRecord block, HashSet<string> seen) =>
            block.IsFromExternalReference
            || (
                seen.Add(block.Name)
                && block
                    .OfType<DxfBlockReference>()
                    .Any(r => r.BlockTableRecord != null && HoldsReferences(r.BlockTableRecord, seen))
            );

        // The corners of what a block holds, put through the transformation; the depth ends a chain that goes round.
        private static void Gather(
            CadDocument document,
            DxfBlockTableRecord block,
            string folder,
            GeoTransform3 into,
            List<GeoPoint3> corners,
            int depth
        )
        {
            IEnumerable<(DxfEntity Entity, GeoAabb3? Box)> objects;

            if (block.IsFromExternalReference)
            {
                CadXrefContent content = document.Xrefs.ContentOf(block, folder, out _);

                if (content?.Database == null)
                {
                    return;
                }

                objects = content.BoxedObjects();
                folder = System.IO.Path.GetDirectoryName(content.FullPath);
            }
            else
            {
                objects = block.Select(e => (e, (GeoAabb3?)null));
            }

            foreach ((DxfEntity entity, GeoAabb3? box) in objects)
            {
                if (
                    entity is DxfBlockReference inner
                    && !(entity is DxfMInsertBlock)
                    && inner.BlockTableRecord is DxfBlockTableRecord child
                    && depth < 16
                    && HoldsReferences(child, new HashSet<string>(StringComparer.OrdinalIgnoreCase))
                )
                {
                    CadXrefContent named = child.IsFromExternalReference
                        ? document.Xrefs.ContentOf(child, folder, out _)
                        : null;

                    if (!child.IsFromExternalReference || named?.Database != null)
                    {
                        GeoTransform3 placed = into.Multiply(CadDocument.PlacingOf(inner, named));
                        Gather(document, child, folder, placed, corners, depth + 1);
                    }

                    continue;
                }

                GeoAabb3 extents;

                if (box.HasValue)
                {
                    extents = box.Value;
                }
                else
                {
                    try
                    {
                        extents = entity.GeometricExtents;
                    }
                    catch (InvalidOperationException)
                    {
                        // What has no extents, as a ray, bounds nothing.
                        continue;
                    }
                }

                if (extents.IsEmpty)
                {
                    continue;
                }

                for (int corner = 0; corner < 8; corner++)
                {
                    corners.Add(
                        into.Transform(
                            new GeoPoint3(
                                (corner & 1) == 0 ? extents.Min.X : extents.Max.X,
                                (corner & 2) == 0 ? extents.Min.Y : extents.Max.Y,
                                (corner & 4) == 0 ? extents.Min.Z : extents.Max.Z
                            )
                        )
                    );
                }
            }
        }

        private static GeoTransform3 Matrix(IReadOnlyList<double> rows) =>
            new GeoTransform3(
                new[,]
                {
                    { rows[0], rows[1], rows[2], rows[3] },
                    { rows[4], rows[5], rows[6], rows[7] },
                    { rows[8], rows[9], rows[10], rows[11] },
                    { 0.0, 0.0, 0.0, 1.0 },
                }
            );

        /// <summary>The block reference whose dictionary ACAD_FILTER holds a filter; null for none.</summary>
        internal static DxfBlockReference ReferenceOf(DxfSpatialFilter filter)
        {
            DxfDBObject at = filter;
            DxfDatabase database = filter.Item?.File?.Database;

            // The filter, the dictionary ACAD_FILTER, the extension dictionary, the reference.
            for (int up = 0; up < 3; up++)
            {
                if (
                    database == null
                    || string.IsNullOrEmpty(at.OwnerHandle)
                    || !database.TryGetObject(at.OwnerHandle, out at)
                )
                {
                    return null;
                }
            }

            return at as DxfBlockReference;
        }

        private static DxfSpatialFilter.State StateOf(Definition definition, double[] inverse) =>
            new DxfSpatialFilter.State
            {
                Points = new List<GeoPoint2>(definition.Points),
                Normal = definition.Normal,
                Enabled = definition.Enabled,
                Front = definition.Front,
                Back = definition.Back,
                Inverse = inverse,
                Clip = ClipMatrix(definition.Normal, definition.Elevation),
            };
    }
}
