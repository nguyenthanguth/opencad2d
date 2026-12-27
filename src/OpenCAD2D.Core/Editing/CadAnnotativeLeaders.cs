using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// An annotative LEADER at an annotation scale. Its record holds the sizes on the sheet and a DIMSCALE of nought, and each
    /// scale it is shown at holds its own points in a context: the first, the vertices between and the last, without the end of
    /// the hook line. AutoCAD 2021 draws it by the context of the scale shown: an arrow of 2.5 is 125 long at 1:50, and its hook
    /// runs 125 back from the last point.
    /// </summary>
    internal static class CadAnnotativeLeaders
    {
        private const string Marker = "AcDbAnnotScaleObjectContextData";
        private const string ContextType = "ACDB_LEADEROBJECTCONTEXTDATA_CLASS";

        /// <summary>The scale the drawing shows a leader at: CANNOSCALE in model space, 1:1 on a sheet; null where it has none.</summary>
        internal static DxfAnnotationScale ShownScale(DxfLeader leader)
        {
            DxfDatabase database = leader.IsResident ? leader.Item.File.Database : null;

            if (database == null)
            {
                return null;
            }

            bool isModel = !(leader.BlockName ?? string.Empty).StartsWith(
                "*Paper_Space",
                StringComparison.OrdinalIgnoreCase
            );
            return DxfObjectContextCollection.Find(database, isModel ? database.Cannoscale : "1:1");
        }

        /// <summary>
        /// A leader as it stands at a scale: a copy in no file with the DIMSCALE of the scale and the points of its context; the
        /// leader itself where it is not annotative.
        /// </summary>
        internal static DxfLeader At(DxfLeader leader, DxfAnnotationScale scale, bool allVisible)
        {
            if (scale == null || !IsSized(leader))
            {
                return leader;
            }

            double ratio = DisplayBuilder.ScaleRatioOf(scale);
            var copy = (DxfLeader)leader.Clone();
            copy.Dimscale = ratio;

            if (!TryContext(leader, scale, allVisible, out DxfItem context))
            {
                return copy;
            }

            List<GeoPoint3> points = Points(context, out GeoVector3 direction, out bool left);

            if (points.Count < 2)
            {
                return copy;
            }

            // The hook runs from the last point back along the direction, as long as the arrow.
            if (HasHook(leader, points.Count))
            {
                double length = leader.Dimasz * ratio;
                points.Insert(points.Count - 1, points[points.Count - 1] + direction * (left ? length : -length));
            }

            SetVertices(copy, points);
            return copy;
        }

        /// <summary>The leader as the drawing shows it now (<see cref="At"/> <see cref="ShownScale"/>).</summary>
        internal static DxfLeader Shown(DxfLeader leader) =>
            IsSized(leader) ? At(leader, ShownScale(leader), true) : leader;

        /// <summary>
        /// Changes the vertices of a leader as it is shown: the record takes those of the shown scale first, the change is made
        /// on it, and the context of the shown scale takes the new ones, as AutoCAD 2021's grips change the scale shown alone.
        /// </summary>
        internal static T Edit<T>(DxfLeader leader, Func<DxfLeader, T> change)
        {
            DxfAnnotationScale scale = IsSized(leader) ? ShownScale(leader) : null;

            if (scale == null || !TryContext(leader, scale, true, out DxfItem context))
            {
                return change(leader);
            }

            // The context of the default scale is written by the library from the record: it keeps its own points.
            var kept = new List<KeyValuePair<DxfItem, List<KeyValuePair<int, string>>>>();

            foreach (DxfItem other in Contexts(leader))
            {
                if (other != context)
                {
                    kept.Add(new KeyValuePair<DxfItem, List<KeyValuePair<int, string>>>(other, Data(other, out _)));
                }
            }

            SetVertices(leader, Vertices(At(leader, scale, true)));
            T result = change(leader);
            Keep(leader, context);

            foreach (KeyValuePair<DxfItem, List<KeyValuePair<int, string>>> one in kept)
            {
                Data(one.Key, out int start);

                if (start >= 0)
                {
                    one.Key.File.ReplaceTail(one.Key, start, one.Value);
                }
            }

            return result;
        }

        /// <summary>
        /// Moves the arrow of a leader at every scale it is shown at, as AutoCAD 2021 moves it with the object it is tied to;
        /// the other points of each scale stay. The library takes a vertex to the default scale alone.
        /// </summary>
        internal static void MoveArrow(DxfLeader leader, GeoPoint3 to)
        {
            if (!IsSized(leader))
            {
                leader.SetVertexAt(0, to);
                return;
            }

            var kept = new List<KeyValuePair<DxfItem, List<KeyValuePair<int, string>>>>();

            foreach (DxfItem context in Contexts(leader))
            {
                kept.Add(new KeyValuePair<DxfItem, List<KeyValuePair<int, string>>>(context, Data(context, out _)));
            }

            leader.SetVertexAt(0, to);

            foreach (KeyValuePair<DxfItem, List<KeyValuePair<int, string>>> one in kept)
            {
                Data(one.Key, out int start);

                if (start < 0)
                {
                    continue;
                }

                foreach (
                    KeyValuePair<int, string> coordinate in new[]
                    {
                        Coordinate(10, to.X),
                        Coordinate(20, to.Y),
                        Coordinate(30, to.Z),
                    }
                )
                {
                    int at = one.Value.FindIndex(g => g.Key == coordinate.Key);

                    if (at >= 0)
                    {
                        one.Value[at] = coordinate;
                    }
                }

                one.Key.File.ReplaceTail(one.Key, start, one.Value);
            }
        }

        /// <summary>Whether a leader is annotative and sized by the scale shown, its points held in a context a scale.</summary>
        internal static bool IsSized(DxfLeader leader) =>
            leader?.Item != null && leader.Annotative == DxfAnnotativeStates.True && leader.Dimscale == 0.0;

        private static bool TryContext(
            DxfLeader leader,
            DxfAnnotationScale scale,
            bool allVisible,
            out DxfItem context
        ) => DisplayBuilder.TryResolveScaleContext(leader, scale, allVisible, ContextType, ContextType, out context);

        private static IEnumerable<DxfItem> Contexts(DxfLeader leader)
        {
            DxfDBDictionary scales = DisplayBuilder.ScaleContextsOf(leader);

            if (scales == null)
            {
                yield break;
            }

            foreach (DxfDBDictionaryEntry entry in scales)
            {
                if (entry.Value?.Item != null)
                {
                    yield return entry.Value.Item;
                }
            }
        }

        // The groups of a context after the scale it points at (340): the count of the points (70), the points (10), the
        // direction (11), the side of the hook (290) and the offsets (12, 13).
        private static List<KeyValuePair<int, string>> Data(DxfItem context, out int start)
        {
            List<DxfTypedValue> tail = context.File.TailOf(context, 0);
            bool inside = false;
            start = -1;

            for (int i = 0; i < tail.Count && start < 0; i++)
            {
                if (tail[i].TypeCode == 100)
                {
                    inside = tail[i].Value.Trim() == Marker;
                }
                else if (inside && tail[i].TypeCode == 340)
                {
                    start = i + 1;
                }
            }

            return start < 0
                ? new List<KeyValuePair<int, string>>()
                : tail.Skip(start).Select(g => new KeyValuePair<int, string>(g.TypeCode, g.Value)).ToList();
        }

        private static double Number(string value) =>
            double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                ? number
                : 0.0;

        private static List<GeoPoint3> Points(DxfItem context, out GeoVector3 direction, out bool left)
        {
            var points = new List<double[]>();
            var way = new[] { 1.0, 0.0, 0.0 };
            left = false;

            foreach (KeyValuePair<int, string> group in Data(context, out _))
            {
                switch (group.Key)
                {
                    case 10:
                        points.Add(new[] { Number(group.Value), 0.0, 0.0 });
                        break;
                    case 20 when points.Count > 0:
                        points[points.Count - 1][1] = Number(group.Value);
                        break;
                    case 30 when points.Count > 0:
                        points[points.Count - 1][2] = Number(group.Value);
                        break;
                    case 11:
                        way[0] = Number(group.Value);
                        break;
                    case 21:
                        way[1] = Number(group.Value);
                        break;
                    case 31:
                        way[2] = Number(group.Value);
                        break;
                    case 290:
                        left = group.Value.Trim() == "1";
                        break;
                }
            }

            direction = new GeoVector3(way[0], way[1], way[2]);
            return points.Select(p => new GeoPoint3(p[0], p[1], p[2])).ToList();
        }

        // Whether the record lists the end of a hook line among its vertices, which a context of as many points less one does not.
        private static bool HasHook(DxfLeader leader, int contextPoints) =>
            leader.NumVertices == contextPoints + 1 && leader.Item.File.ValueOf(leader.Item, 75)?.Trim() != "0";

        private static List<GeoPoint3> Vertices(DxfLeader leader) =>
            Enumerable.Range(0, leader.NumVertices).Select(leader.VertexAt).ToList();

        internal static void SetVertices(DxfLeader leader, List<GeoPoint3> points)
        {
            for (int i = 0; i < points.Count; i++)
            {
                if (i < leader.NumVertices)
                {
                    leader.SetVertexAt(i, points[i]);
                }
                else
                {
                    leader.AppendVertex(points[i]);
                }
            }

            while (leader.NumVertices > points.Count && leader.NumVertices > 2)
            {
                leader.RemoveLastVertex();
            }
        }

        // The context takes the vertices of the record, the end of its hook line left out, and its other groups stay.
        private static void Keep(DxfLeader leader, DxfItem context)
        {
            List<KeyValuePair<int, string>> data = Data(context, out int start);

            if (start < 0)
            {
                return;
            }

            int count = data.Count(g => g.Key == 10);
            List<GeoPoint3> points = Vertices(leader);

            if (HasHook(leader, count))
            {
                points.RemoveAt(points.Count - 2);
            }

            var groups = new List<KeyValuePair<int, string>>
            {
                new KeyValuePair<int, string>(70, points.Count.ToString(CultureInfo.InvariantCulture)),
            };

            foreach (GeoPoint3 point in points)
            {
                groups.Add(Coordinate(10, point.X));
                groups.Add(Coordinate(20, point.Y));
                groups.Add(Coordinate(30, point.Z));
            }

            groups.AddRange(data.Where(g => g.Key != 70 && g.Key != 10 && g.Key != 20 && g.Key != 30));
            context.File.ReplaceTail(context, start, groups);
        }

        private static KeyValuePair<int, string> Coordinate(int code, double value) =>
            new KeyValuePair<int, string>(code, value.ToString("R", CultureInfo.InvariantCulture));

        /// <summary>The points of one scale a leader is shown at, as its context holds them: the end of the hook line left out.</summary>
        internal sealed class ScalePoints
        {
            /// <summary>The scale of the context; null where the drawing lists it no more.</summary>
            internal DxfAnnotationScale Scale { get; set; }

            /// <summary>Whether the context is the default one, which the library writes from the record.</summary>
            internal bool IsDefault { get; set; }

            /// <summary>The arrow, the vertices between and the end.</summary>
            internal List<GeoPoint3> Points { get; set; }

            /// <summary>The horizontal direction (11).</summary>
            internal GeoVector3 Direction { get; set; }

            /// <summary>Whether the words stand left of the end (290).</summary>
            internal bool Left { get; set; }

            /// <summary>The offset of a block's insertion (12).</summary>
            internal GeoVector3 BlockOffset { get; set; }

            /// <summary>The offset of the words (13).</summary>
            internal GeoVector3 Offset { get; set; }

            /// <summary>The context's record.</summary>
            internal DxfItem Context { get; set; }
        }

        /// <summary>The points of every scale an annotative leader has a context for.</summary>
        internal static List<ScalePoints> Scales(DxfLeader leader)
        {
            var scales = new List<ScalePoints>();
            DxfDatabase database = leader.IsResident ? leader.Item.File.Database : null;

            if (database == null)
            {
                return scales;
            }

            foreach (DxfItem context in Contexts(leader))
            {
                List<GeoPoint3> points = Points(context, out GeoVector3 direction, out bool left);

                if (points.Count < 2)
                {
                    continue;
                }

                string handle = null;
                bool isDefault = false;
                string marker = null;

                foreach (DxfTypedValue group in context.File.TailOf(context, 0))
                {
                    if (group.TypeCode == 100)
                    {
                        marker = group.Value.Trim();
                    }
                    else if (group.TypeCode == 290 && marker == "AcDbObjectContextData")
                    {
                        isDefault = group.Value.Trim() == "1";
                    }
                    else if (group.TypeCode == 340 && marker == Marker && handle == null)
                    {
                        handle = group.Value.Trim();
                    }
                }

                var offsets = new double[6];

                foreach (KeyValuePair<int, string> group in Data(context, out _))
                {
                    int at = Array.IndexOf(new[] { 12, 22, 32, 13, 23, 33 }, group.Key);

                    if (at >= 0)
                    {
                        offsets[at] = Number(group.Value);
                    }
                }

                scales.Add(
                    new ScalePoints
                    {
                        Scale = new DxfObjectContextCollection(database)
                            .OfType<DxfAnnotationScale>()
                            .FirstOrDefault(s => string.Equals(s.Handle, handle, StringComparison.OrdinalIgnoreCase)),
                        IsDefault = isDefault,
                        Points = points,
                        Direction = direction,
                        Left = left,
                        BlockOffset = new GeoVector3(offsets[0], offsets[1], offsets[2]),
                        Offset = new GeoVector3(offsets[3], offsets[4], offsets[5]),
                        Context = context,
                    }
                );
            }

            return scales;
        }

        /// <summary>Writes the points, the direction and the side of one scale into its context, its other groups kept.</summary>
        internal static void Write(ScalePoints scale)
        {
            List<KeyValuePair<int, string>> data = Data(scale.Context, out int start);

            if (start < 0)
            {
                return;
            }

            var groups = new List<KeyValuePair<int, string>>
            {
                new KeyValuePair<int, string>(70, scale.Points.Count.ToString(CultureInfo.InvariantCulture)),
            };

            foreach (GeoPoint3 point in scale.Points)
            {
                groups.Add(Coordinate(10, point.X));
                groups.Add(Coordinate(20, point.Y));
                groups.Add(Coordinate(30, point.Z));
            }

            foreach (KeyValuePair<int, string> group in data)
            {
                switch (group.Key)
                {
                    case 70:
                    case 10:
                    case 20:
                    case 30:
                        continue;
                    case 11:
                        groups.Add(Coordinate(11, scale.Direction.X));
                        break;
                    case 21:
                        groups.Add(Coordinate(21, scale.Direction.Y));
                        break;
                    case 31:
                        groups.Add(Coordinate(31, scale.Direction.Z));
                        break;
                    case 290:
                        groups.Add(new KeyValuePair<int, string>(290, scale.Left ? "1" : "0"));
                        break;
                    default:
                        groups.Add(group);
                        break;
                }
            }

            scale.Context.File.ReplaceTail(scale.Context, start, groups);
        }
    }
}
