using System;
using System.Collections.Generic;
using System.Linq;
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
