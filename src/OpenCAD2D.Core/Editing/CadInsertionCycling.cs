using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The points of a dynamic block that insertion cycling goes through, as AutoCAD 2021 keeps them on the grips of the
    /// evaluation graph: a grip cycles where its 280 is 1, and its 93 is its place in the order, -1 for none given.
    /// </summary>
    internal static class CadInsertionCycling
    {
        /// <summary>
        /// The points of the cycling grips of a block, in the block's coordinates: by their places, those of no place after
        /// them in the order of the graph; none for a block that is not dynamic.
        /// </summary>
        internal static List<GeoPoint3> PointsOf(DxfBlockTableRecord block)
        {
            var found = new List<KeyValuePair<int, GeoPoint3>>();
            DxfDBObject graph = DxfDynamicProperties.Entry(block.ExtensionDictionary, "ACAD_ENHANCEDBLOCK");

            if (graph?.Item == null || graph.Item.Type != "ACAD_EVALUATION_GRAPH")
            {
                return new List<GeoPoint3>();
            }

            foreach (DxfTypedValue group in graph.Item.Groups)
            {
                if (
                    group.TypeCode != 360
                    || !(graph.Item.File.ObjectItem(group.Value) is DxfItem node)
                    || !node.Type.EndsWith("GRIP", StringComparison.Ordinal)
                )
                {
                    continue;
                }

                List<DxfTypedValue> grip = DxfDynamicProperties.Section(node.Groups, "AcDbBlockGrip");

                if (
                    DxfDynamicProperties.Text(grip, 280)?.Trim() == "1"
                    && Number(grip, 1010, out double x)
                    && Number(grip, 1020, out double y)
                    && Number(grip, 1030, out double z)
                )
                {
                    int place = Number(grip, 93, out double given) && given >= 0.0 ? (int)given : int.MaxValue;
                    found.Add(new KeyValuePair<int, GeoPoint3>(place, new GeoPoint3(x, y, z)));
                }
            }

            // OrderBy keeps the order of the graph between grips of one place.
            return found.OrderBy(p => p.Key).Select(p => p.Value).ToList();
        }

        private static bool Number(List<DxfTypedValue> groups, int code, out double value)
        {
            value = 0.0;
            return double.TryParse(
                    DxfDynamicProperties.Text(groups, code)?.Trim(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out value
                )
                && Math.Abs(value) <= double.MaxValue;
        }
    }
}
