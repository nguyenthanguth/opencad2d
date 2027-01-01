using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>A node of a constraint group as a tool reads it.</summary>
    internal sealed class CadConstraintNode
    {
        internal int Id;
        internal string Class;
        internal int[] Links;

        /// <summary>The object or the point of it the node stands for; null for a constraint.</summary>
        internal CadRef Ref;

        /// <summary>Whether the group made the constraint for itself: a point held to its object.</summary>
        internal bool Implied;

        internal bool Active;

        /// <summary>For a point of an object, the kind of point as the file writes it.</summary>
        internal int PointType;
    }

    /// <summary>
    /// Reads the constraints of a space from the objects AutoCAD 2021 keeps them in (or this presenter wrote, which are the
    /// same): see <see cref="Write"/>. A space whose group holds a kind of node the presenter does not work out (a spline, an
    /// ellipse, a smooth or three-point-angle constraint) is read as far as it goes and marked
    /// <see cref="CadConstraintSet.Refusal"/>, so that nothing writes it again and loses what it did not read.
    /// </summary>
    internal static partial class CadConstraintStore
    {
        private sealed class Raw
        {
            internal int Id;
            internal string Class;
            internal List<int> Links = new List<int>();
            internal int Flags;
            internal List<DxfTypedValue> Body = new List<DxfTypedValue>();

            // What the node means once read.
            internal CadRef Ref;
            internal double[] Cached;
            internal Raw Owner;
            internal int PointType;
            internal bool Axis;
        }

        internal static CadConstraintSet Read(
            DxfDatabase database,
            DxfBlockTableRecord space,
            Func<string, DxfEntity> entityOf,
            bool allowUnsupported = false
        ) => Read(database.File, space, entityOf, allowUnsupported);

        /// <summary>Reads the constraints of a space.</summary>
        /// <param name="file">The drawing's file.</param>
        /// <param name="space">The block of the space.</param>
        /// <param name="entityOf">The object of a handle; null where there is none.</param>
        /// <param name="allowUnsupported">True while following an edit so objects that became unsupported can have their constraints dropped instead of refusing the space.</param>
        /// <returns>The set; empty, with no network, where the space holds none.</returns>
        internal static CadConstraintSet Read(
            DxfFile file,
            DxfBlockTableRecord space,
            Func<string, DxfEntity> entityOf,
            bool allowUnsupported = false
        )
        {
            var set = new CadConstraintSet();
            DxfItem network = NetworkOf(space);

            if (network == null)
            {
                return set;
            }

            set.Network = network.Handle;

            // A block's parameters are tied into its network in ways this writer would not write again.
            if (
                DxfBlockAuthoring
                    .Elements(space)
                    .Exists(e =>
                        e.Item.Type == "BLOCKUSERPARAMETER"
                        || e.Item.Type.EndsWith("CONSTRAINTPARAMETER", StringComparison.Ordinal)
                    )
            )
            {
                set.BlockParameters = true;
                set.Refusal = CadTexts.Get("error.constraint-store.this-block-has-constraint-or-user");
            }

            var groups = new List<DxfItem>();
            var variables = new List<DxfItem>();

            foreach (string handle in CadCenterMarks.ActionsOf(network))
            {
                DxfItem action = file.ObjectItem(handle);

                if (action == null || action.IsRemoved)
                {
                    continue;
                }

                if (action.Type == "ACDBASSOC2DCONSTRAINTGROUP")
                {
                    groups.Add(action);
                }
                else if (action.Type == "ACDBASSOCVARIABLE")
                {
                    variables.Add(action);
                }
            }

            var byHandle = new Dictionary<string, CadParameter>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfItem variable in variables)
            {
                CadParameter parameter = ReadVariable(variable);

                if (parameter == null)
                {
                    // A user parameter of a block may hold a text, which measures nothing.
                    if (!set.BlockParameters)
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-parameter-it-cannot-read"));
                    }

                    continue;
                }

                set.Parameters.Add(parameter);
                byHandle[variable.Handle] = parameter;
            }

            foreach (DxfItem group in groups)
            {
                ReadGroup(file, group, set, byHandle, entityOf, allowUnsupported);
            }

            var measured = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadDimConstraint dim in set.Dimensional)
            {
                measured.Add(dim.Name);
            }

            for (int i = 0; i < set.Parameters.Count; i++)
            {
                CadParameter p = set.Parameters[i];

                if (!measured.Contains(p.Name))
                {
                    set.Parameters[i] = new CadParameter(p.Name, p.Expression, p.Value, true) { Source = p.Source };
                }
            }

            return set;
        }

        private static void Refuse(CadConstraintSet set, string why)
        {
            set.Unread = set.Unread ?? CadTexts.Format("cmd.constraint-store.the-constraints-of-this-space-hold", why);
            set.Refusal = set.Refusal ?? set.Unread;
        }

        /// <summary>As <see cref="CadParameters.VariableOf"/>.</summary>
        internal static (CadParameter Parameter, bool Whole)? VariableOf(DxfDBObject found)
        {
            DxfItem item = found?.Item;

            if (
                item == null
                || item.IsRemoved
                || item.Type != "ACDBASSOCVARIABLE"
                || ReadVariable(item) is not { } read
            )
            {
                return null;
            }

            IReadOnlyList<DxfTypedValue> groups = item.Groups;
            int texts = 0;

            for (int i = CadCenterMarks.Start(groups, "AcDbAssocVariable") + 1; i < groups.Count; i++)
            {
                if (texts == 4)
                {
                    return (read, groups[i].TypeCode == 90);
                }

                texts += groups[i].TypeCode == 1 ? 1 : 0;
            }

            return (read, false);
        }

        private static CadParameter ReadVariable(DxfItem item)
        {
            IReadOnlyList<DxfTypedValue> groups = item.Groups;
            int at = CadCenterMarks.Start(groups, "AcDbAssocVariable");

            if (at < 0)
            {
                return null;
            }

            var texts = new List<string>();
            int i = at + 1;

            while (i < groups.Count && texts.Count < 4)
            {
                if (groups[i].TypeCode == 1)
                {
                    texts.Add(groups[i].Value ?? string.Empty);
                }

                i++;
            }

            if (texts.Count < 4 || i >= groups.Count)
            {
                return null;
            }

            double value;

            if (groups[i].TypeCode == 90 || groups[i].TypeCode == 40)
            {
                if (
                    !double.TryParse(
                        groups[i].Value.Trim(),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out value
                    )
                )
                {
                    return null;
                }
            }
            else
            {
                return null;
            }

            return new CadParameter(texts[0], texts[1], value, false) { Source = item.Handle };
        }

        /// <summary>
        /// The work plane of a group: AutoCAD 2021 keeps every point and direction of its nodes in these axes, which a turned
        /// UCS, or the explode of a turned block, leaves other than the drawing's.
        /// </summary>
        private sealed class WorkPlane
        {
            private readonly double[] _origin = { 0.0, 0.0 };
            private readonly double[] _x = { 1.0, 0.0 };
            private readonly double[] _y = { 0.0, 1.0 };

            // The origin and the two axes are the last three points before the nodes of the group.
            internal WorkPlane(List<double[]> head, bool world)
            {
                World = world;

                if (head.Count >= 3)
                {
                    _origin = head[head.Count - 3];
                    _x = head[head.Count - 2];
                    _y = head[head.Count - 1];
                }
            }

            // Whether the group lies in the world's XY plane, the one the presenter works in.
            internal bool World { get; }

            internal double[] Vector(double[] v) => new[] { v[0] * _x[0] + v[1] * _y[0], v[0] * _x[1] + v[1] * _y[1] };

            internal double[] Point(double[] p)
            {
                double[] to = Vector(p);
                return new[] { to[0] + _origin[0], to[1] + _origin[1] };
            }
        }

        /// <summary>
        /// Whether a group is written as changed and not yet evaluated: the status of its action is 1, as a tool's
        /// constraint leaves it, and AutoCAD 2021's in a drawing saved before the evaluation.
        /// </summary>
        internal static bool Waits(DxfDBObject held)
        {
            if (held?.Item is not { IsRemoved: false } group)
            {
                return false;
            }

            IReadOnlyList<DxfTypedValue> groups = group.Groups;
            // The status is the second number of the action.
            int at = CadCenterMarks.Start(groups, "AcDbAssocAction") + 1;
            return at >= 1 && at < groups.Count && groups[at].TypeCode == 90 && groups[at].Value.Trim() == "1";
        }

        // The nodes of a group as they are written, what each means not yet read; false, and the set refused, where one
        // cannot be read.
        private static bool ParseNodes(
            DxfItem group,
            CadConstraintSet set,
            out WorkPlane plane,
            List<Raw> nodes,
            Dictionary<int, Raw> byId
        )
        {
            plane = null;
            // AutoCAD 2010 lays a group out otherwise than 2013 and later: read as those have it.
            List<DxfTypedValue> head = DxfDynamicProperties.Section(
                DxfVersionConverter
                    .ActionForm(
                        group.Type,
                        group.Groups.Select(g => new KeyValuePair<int, string>(g.TypeCode, g.Value)).ToList(),
                        1027
                    )
                    .ConvertAll(g => new DxfTypedValue(g.Key, g.Value)),
                "AcDbAssocAction"
            );
            int first = head.FindIndex(g => g.TypeCode == 1);

            if (first < 0)
            {
                // An empty constraint group has node count 0 right after the 290 flag and no node class entries.
                int lastFlag = head.FindLastIndex(g => g.TypeCode == 290);

                if (
                    lastFlag >= 0
                    && lastFlag + 1 < head.Count
                    && head[lastFlag + 1].TypeCode == 90
                    && Whole(head[lastFlag + 1], out int nodeCount)
                    && nodeCount == 0
                )
                {
                    return true;
                }

                Refuse(set, CadTexts.Get("cmd.constraint-store.a-group-of-an-older-layout"));
                return false;
            }

            if (first + 1 >= head.Count || head[first + 1].TypeCode != 90)
            {
                Refuse(set, CadTexts.Get("cmd.constraint-store.a-group-of-an-older-layout"));
                return false;
            }

            var listed = new List<KeyValuePair<int, string>>();
            int at = first;

            while (
                at + 1 < head.Count
                && head[at].TypeCode == 1
                && head[at + 1].TypeCode == 90
                && Whole(head[at + 1], out int id)
            )
            {
                listed.Add(new KeyValuePair<int, string>(id, head[at].Value?.Trim() ?? string.Empty));
                at += 2;
            }

            List<DxfTypedValue> before = head.GetRange(0, first);
            plane = new WorkPlane(Points(before), LiesInWorld(before));

            for (int k = 0; k < listed.Count; k++)
            {
                if (!Opens(head, at, listed[k].Key, out int count))
                {
                    Refuse(set, CadTexts.Get("cmd.constraint-store.a-node-it-cannot-read"));
                    return false;
                }

                int data = at + 3 + count;
                int end = head.Count;

                if (k + 1 < listed.Count)
                {
                    end = -1;

                    for (int p = data; p < head.Count && end < 0; p++)
                    {
                        if (Opens(head, p, listed[k + 1].Key, out _))
                        {
                            end = p;
                        }
                    }

                    if (end < 0)
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-node-it-cannot-read"));
                        return false;
                    }
                }

                var node = new Raw
                {
                    Id = listed[k].Key,
                    Class = listed[k].Value,
                    Flags = Whole(head[at + 2 + count], out int flags) ? flags : 0,
                    Body = head.GetRange(data, end - data),
                };

                for (int i = 0; i < count; i++)
                {
                    node.Links.Add(Whole(head[at + 2 + i], out int link) ? link : int.MinValue);
                }

                nodes.Add(node);
                byId[node.Id] = node;
                at = end;
            }

            return true;
        }

        /// <summary>
        /// The nodes of a constraint group as a tool reads them, in the order written: the objects, their points, and the
        /// constraints, those the group makes for itself among them; the helper lines it keeps are left out. A line made
        /// horizontal is the line 1, its ends 2 and 4, what holds them to it 3 and 5, and the constraint 8.
        /// </summary>
        internal static List<CadConstraintNode> Nodes(
            DxfDatabase database,
            DxfDBObject held,
            Func<string, DxfEntity> entityOf
        )
        {
            DxfFile file = database.File;
            DxfItem group = held?.Item;
            var set = new CadConstraintSet();
            var nodes = new List<Raw>();
            var byId = new Dictionary<int, Raw>();
            var made = new List<CadConstraintNode>();

            if (group == null || !ParseNodes(group, set, out WorkPlane plane, nodes, byId))
            {
                return made;
            }

            foreach (Raw node in nodes)
            {
                ReadGeometry(file, node, plane, set, entityOf, true);
            }

            foreach (Raw node in nodes.Where(n => n.Class == "AcConstrainedImplicitPoint"))
            {
                ReadPoint(node, byId, set, true);
            }

            foreach (Raw node in nodes)
            {
                if (node.Class.EndsWith("Line", StringComparison.Ordinal) && node.Class != "AcConstrainedBoundedLine")
                {
                    continue;
                }

                bool geometry = node.Class.StartsWith("AcConstrained", StringComparison.Ordinal);
                made.Add(
                    new CadConstraintNode
                    {
                        Id = node.Id,
                        Class = node.Class,
                        Links = node.Links.ToArray(),
                        Ref = node.Ref,
                        Implied = !geometry && Flag(node, 0, out int own) && own == 1,
                        Active = geometry || !Flag(node, 1, out int active) || active == 1,
                        PointType = node.PointType,
                    }
                );
            }

            return made;
        }

        private static void ReadGroup(
            DxfFile file,
            DxfItem group,
            CadConstraintSet set,
            Dictionary<string, CadParameter> variables,
            Func<string, DxfEntity> entityOf,
            bool allowUnsupported
        )
        {
            var nodes = new List<Raw>();
            var byId = new Dictionary<int, Raw>();

            if (!ParseNodes(group, set, out WorkPlane plane, nodes, byId) || nodes.Count == 0)
            {
                return;
            }

            // Geometry first: the objects, then their implicit points.
            foreach (Raw node in nodes)
            {
                if (!ReadGeometry(file, node, plane, set, entityOf, allowUnsupported))
                {
                    return;
                }
            }

            foreach (Raw node in nodes)
            {
                if (node.Class == "AcConstrainedImplicitPoint" && !ReadPoint(node, byId, set, allowUnsupported))
                {
                    return;
                }
            }

            foreach (Raw node in nodes)
            {
                if (!node.Class.StartsWith("AcConstrained", StringComparison.Ordinal))
                {
                    int known = set.Geometric.Count;
                    ReadConstraint(file, node, plane, byId, set, variables, entityOf);

                    for (int i = known; i < set.Geometric.Count; i++)
                    {
                        set.Geometric[i].Source = node.Id.ToString(CultureInfo.InvariantCulture);
                    }
                }
            }

            set.LacksArm = LacksArm(nodes, plane, set, entityOf);
        }

        /// <summary>
        /// The ends of an angle of three points to which AutoCAD 2021 draws a construction line from the vertex, its AUDIT
        /// erasing or a solve not driving the angle without: of three points on one object each end not joined to the vertex
        /// by the straight segment the vertex is named on; else the end on another object or segment than the vertex's (the
        /// first where both or neither are).
        /// </summary>
        /// <param name="angle">The angle of three points.</param>
        /// <param name="vertex">The shape of the vertex's object.</param>
        /// <returns>The ends, in the order of the angle's references.</returns>
        private static IEnumerable<CadRef> ArmEnds(CadDimConstraint angle, CadShape vertex)
        {
            List<CadRef> refs = angle.Refs;

            if (refs.TrueForAll(r => r.Handle == refs[0].Handle))
            {
                bool straight =
                    vertex.Kind == CadShapeKind.Line
                    || vertex.Kind == CadShapeKind.Polyline && !vertex.IsArc(refs[0].Segment);
                return refs.Skip(1).Where(end => !straight || !end.SameObject(refs[0]));
            }

            bool second = refs[1].SameObject(refs[0]) && !refs[2].SameObject(refs[0]);
            return new[] { refs[second ? 2 : 1] };
        }

        // Whether the construction lines of an angle of three points on one object are short of one Write draws.
        private static bool LacksArm(
            List<Raw> nodes,
            WorkPlane plane,
            CadConstraintSet set,
            Func<string, DxfEntity> entityOf
        )
        {
            foreach (CadDimConstraint c in set.Dimensional)
            {
                if (
                    c.Kind != CadDimKind.Angular
                    || c.Refs.Count != 3
                    || !c.Refs.TrueForAll(r => r.IsPoint && r.Handle == c.Refs[0].Handle)
                    || CadConstraintShapes.Of(entityOf(c.Refs[0].Handle)) is not CadShape shape
                    || CadConstraintShapes.PointOf(shape, c.Refs[0]) is not GeoPoint2 vertex
                )
                {
                    continue;
                }

                foreach (CadRef end in ArmEnds(c, shape))
                {
                    if (CadConstraintShapes.PointOf(shape, end) is not GeoPoint2 at)
                    {
                        continue;
                    }

                    bool drawn = nodes.Exists(node =>
                    {
                        if (node.Class != "AcConstrained2PointsConstructionLine")
                        {
                            return false;
                        }

                        List<double[]> line = Points(node.Body);

                        if (line.Count < 2)
                        {
                            return false;
                        }

                        double[] from = plane.Point(line[0]);
                        double[] way = plane.Vector(line[1]);
                        double dx = at.X - vertex.X;
                        double dy = at.Y - vertex.Y;
                        double size = Math.Sqrt(dx * dx + dy * dy) * Math.Sqrt(way[0] * way[0] + way[1] * way[1]);
                        return Math.Abs(from[0] - vertex.X) + Math.Abs(from[1] - vertex.Y) <= 1E-6
                            && Math.Abs(dx * way[1] - dy * way[0]) <= 1E-6 * size
                            && dx * way[0] + dy * way[1] > 0.0;
                    });

                    if (!drawn)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Whether a constraint group of a space holds an angle of three points: asked of every save, so told from the
        /// classes the group lists, without reading it.
        /// </summary>
        /// <param name="file">The drawing's file.</param>
        /// <param name="space">The space's block.</param>
        /// <returns>True where one does.</returns>
        internal static bool HoldsThreePointAngle(DxfFile file, DxfBlockTableRecord space)
        {
            DxfItem network = NetworkOf(space);

            if (network == null)
            {
                return false;
            }

            var actions = CadCenterMarks.ActionsOf(network).Select(file.ObjectItem).ToList();
            actions.RemoveAll(a => a == null || a.IsRemoved);

            // An angle has a parameter: without one no group is opened.
            return actions.Exists(a => a.Type == "ACDBASSOCVARIABLE")
                && actions.Exists(a =>
                    a.Type == "ACDBASSOC2DCONSTRAINTGROUP"
                    && a.Groups.Any(g => g.TypeCode == 1 && g.Value == "Ac3PointAngleConstraint")
                );
        }

        private static bool Whole(DxfTypedValue group, out int value) =>
            int.TryParse(group.Value?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

        private static bool Real(DxfTypedValue group, out double value) =>
            double.TryParse(group.Value?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        private static bool Opens(List<DxfTypedValue> head, int at, int id, out int count)
        {
            count = 0;

            if (
                at + 1 >= head.Count
                || head[at].TypeCode != 90
                || head[at + 1].TypeCode != 90
                || !Whole(head[at], out int said)
                || said != id
                || !Whole(head[at + 1], out count)
                || count < 0
                || at + 2 + count >= head.Count
            )
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                if (head[at + 2 + i].TypeCode != 90)
                {
                    return false;
                }
            }

            return head[at + 2 + count].TypeCode == 70;
        }

        private static List<double[]> Points(List<DxfTypedValue> body)
        {
            var points = new List<double[]>();

            for (int i = 0; i + 2 < body.Count; i++)
            {
                if (
                    (body[i].TypeCode == 10 || body[i].TypeCode == 11)
                    && body[i + 1].TypeCode == body[i].TypeCode + 10
                    && Real(body[i], out double x)
                    && Real(body[i + 1], out double y)
                )
                {
                    points.Add(new[] { x, y });
                    i += 2;
                }
            }

            return points;
        }

        // Whether the plane of a group, its origin and two axes the last three points before its nodes, is the world's XY.
        private static bool LiesInWorld(List<DxfTypedValue> head)
        {
            int found = 0;

            for (int i = head.Count - 1; i >= 0 && found < 3; i--)
            {
                if (head[i].TypeCode != 30 && head[i].TypeCode != 31)
                {
                    continue;
                }

                if (!Real(head[i], out double z) || Math.Abs(z) > Tolerance.Default.EqualPoint)
                {
                    return false;
                }

                found++;
            }

            return true;
        }

        /// <summary>Reads a node of an object: which object (and segment) it is on and the numbers it holds, where it is one the presenter works out.</summary>
        private static bool ReadGeometry(
            DxfFile file,
            Raw node,
            WorkPlane plane,
            CadConstraintSet set,
            Func<string, DxfEntity> entityOf,
            bool allowUnsupported
        )
        {
            if (!node.Class.StartsWith("AcConstrained", StringComparison.Ordinal))
            {
                return true;
            }

            switch (node.Class)
            {
                case "AcConstrainedBoundedLine":
                case "AcConstrainedCircle":
                case "AcConstrainedArc":
                case "AcConstrainedEllipse":
                case "AcConstrainedBoundedEllipse":
                case "AcConstrainedSpline":
                case "AcConstrainedPoint":
                    break;
                case "AcConstrainedDatumLine":
                    // What a horizontal or vertical constraint of the group is measured along, in the drawing.
                    List<double[]> datum = Points(node.Body);
                    node.Cached = datum.Count >= 2 ? plane.Vector(datum[1]) : null;
                    return true;
                case "AcConstrainedImplicitPoint":
                case "AcConstrained2PointsConstructionLine":
                case "AcHelpParameter":
                    return true;
                default:
                    Refuse(set, CadTexts.Format("cmd.constraint-store.an", node.Class));
                    return false;
            }

            string dependency = node.Body.Count > 0 && node.Body[0].TypeCode == 330 ? node.Body[0].Value.Trim() : "0";
            DxfItem item = file.ObjectItem(dependency);

            if (item == null || item.Type != "ACDBASSOCGEOMDEPENDENCY")
            {
                Refuse(set, CadTexts.Get("cmd.constraint-store.an-object-with-no-dependency"));
                return false;
            }

            IReadOnlyList<DxfTypedValue> g = item.Groups;
            int at = CadCenterMarks.Start(g, "AcDbAssocDependency");

            if (at < 0 || at + 7 >= g.Count || g[at + 7].TypeCode != 330)
            {
                Refuse(set, CadTexts.Get("cmd.constraint-store.a-dependency-it-cannot-read"));
                return false;
            }

            string handle = g[at + 7].Value.Trim().ToUpperInvariant();
            DxfEntity entity = entityOf(handle);
            CadShape shape = CadConstraintShapes.Of(entity);

            if (shape == null)
            {
                if (allowUnsupported)
                {
                    if (plane.World && CadConstraintShapes.IsOffPlane(entity))
                    {
                        set.LeftPlane.Add(handle);
                    }

                    node.Ref = new CadRef(handle, -1, CadPart.Whole);
                    return true;
                }

                Refuse(set, CadTexts.Get("cmd.constraint-store.an-object-it-does-not-work"));
                return false;
            }

            int segment = -1;

            if (shape.Kind == CadShapeKind.Polyline)
            {
                int geom = CadCenterMarks.Start(g, "AcDbAssocGeomDependency");
                int ids = -1;

                for (int i = geom; i >= 0 && i < g.Count; i++)
                {
                    if (g[i].TypeCode == 1 && g[i].Value.Trim() == "AcDbAssocEdgePersSubentId")
                    {
                        ids = i + 1;
                        break;
                    }
                }

                if (ids < 0 || ids + 2 >= g.Count || !Whole(g[ids + 1], out int from) || !Whole(g[ids + 2], out int to))
                {
                    Refuse(set, CadTexts.Get("cmd.constraint-store.a-polyline-edge-it-cannot-read"));
                    return false;
                }

                int[] vertexIds = VertexIdsOf(entity, shape.Vertices);

                segment = SegmentOf(vertexIds, shape.Segments, from, to);

                if (segment < 0)
                {
                    if (allowUnsupported)
                    {
                        node.Ref = new CadRef(handle, -1, CadPart.Whole);
                        return true;
                    }

                    Refuse(set, CadTexts.Get("cmd.constraint-store.a-polyline-edge-it-cannot-find"));
                    return false;
                }
            }

            // A segment bent or straightened since its node was written is no longer what the constraints were made of.
            if (shape.Kind == CadShapeKind.Polyline && shape.IsArc(segment) != (node.Class == "AcConstrainedArc"))
            {
                if (!allowUnsupported)
                {
                    Refuse(set, CadTexts.Get("cmd.constraint-store.a-polyline-segment-whose-shape-has"));
                    return false;
                }

                if (node.Class == "AcConstrainedArc")
                {
                    set.Straightened.Add(handle);
                }

                set.ArcSegments.Add(handle);
                node.Ref = new CadRef(handle, -1, CadPart.Whole);
                return true;
            }

            node.Ref = new CadRef(handle, segment, CadPart.Whole);

            // The helper line AutoCAD ties a constraint of direction to in an ellipse's place: it stands for the ellipse, and
            // the numbers kept for the ellipse are those of its own node.
            if (node.Class == "AcConstrainedBoundedLine" && shape.Kind == CadShapeKind.Ellipse)
            {
                if (SimpleSubent(g) == MinorAxisOfEllipse)
                {
                    Refuse(set, CadTexts.Get("cmd.constraint-store.a-constraint-on-the-minor-axis"));
                    return false;
                }

                node.Axis = true;
                return true;
            }

            List<double[]> p = Points(node.Body);
            bool ellipse = node.Class == "AcConstrainedEllipse" || node.Class == "AcConstrainedBoundedEllipse";

            for (int i = 0; i < p.Count; i++)
            {
                // The second point of an ellipse is its major axis, a vector from its centre.
                p[i] = ellipse && i == 1 ? plane.Vector(p[i]) : plane.Point(p[i]);
            }

            if (node.Class == "AcConstrainedBoundedLine" && p.Count >= 4)
            {
                node.Cached = new[] { p[2][0], p[2][1], p[3][0], p[3][1] };

                // The line of a text is as long as its words; what the text is held by is its place and its direction.
                if (shape.Kind == CadShapeKind.Text)
                {
                    double dx = p[3][0] - p[2][0];
                    double dy = p[3][1] - p[2][1];
                    double length = Math.Sqrt(dx * dx + dy * dy);

                    if (length > 0.0)
                    {
                        double x = p[2][0];
                        double y = p[2][1];

                        // The line of a justified text runs through the point the text is held by, that far along it.
                        if (entity is DxfDBText { IsDefaultAlignment: false } justified)
                        {
                            double along =
                                (justified.AlignmentPoint.X - justified.Position.X) * Math.Cos(justified.Rotation)
                                + (justified.AlignmentPoint.Y - justified.Position.Y) * Math.Sin(justified.Rotation);
                            x += along * dx / length;
                            y += along * dy / length;
                        }

                        node.Cached = new[] { x, y, x + dx / length, y + dy / length };
                    }
                }
            }
            else if (node.Class == "AcConstrainedCircle" && p.Count >= 1)
            {
                node.Cached = new[] { p[0][0], p[0][1], Radius(node.Body) };
            }
            else if (node.Class == "AcConstrainedArc" && p.Count >= 5)
            {
                node.Cached = new[] { p[0][0], p[0][1], Radius(node.Body), p[3][0], p[3][1], p[4][0], p[4][1] };
            }
            else if (ellipse && p.Count >= 2)
            {
                node.Cached = new[] { p[0][0], p[0][1], p[0][0] + p[1][0], p[0][1] + p[1][1], Radius(node.Body) };

                // A bounded one holds its two ends after them.
                if (node.Class == "AcConstrainedBoundedEllipse" && p.Count >= 4)
                {
                    node.Cached = node.Cached.Concat(new[] { p[2][0], p[2][1], p[3][0], p[3][1] }).ToArray();
                }
            }
            else if (node.Class == "AcConstrainedSpline" && p.Count >= 2)
            {
                var ctrl = new double[p.Count * 2];

                for (int i = 0; i < p.Count; i++)
                {
                    ctrl[2 * i] = p[i][0];
                    ctrl[2 * i + 1] = p[i][1];
                }

                node.Cached = ctrl;
            }
            else if (node.Class == "AcConstrainedPoint" && p.Count >= 1)
            {
                node.Cached = new[] { p[0][0], p[0][1] };

                // The point of a text is its start; the line of its words says where the text stood.
                if (shape.Kind == CadShapeKind.Text)
                {
                    node.Ref = new CadRef(handle, -1, CadPart.Start);
                    node.Owner = node;
                    node.PointType = 0;
                    return true;
                }
            }
            else
            {
                Refuse(set, CadTexts.Get("cmd.constraint-store.an-object-it-cannot-read"));
                return false;
            }

            RecordCached(set, shape, segment, node.Cached);
            return true;
        }

        private const int MinorAxisOfEllipse = -91;

        // The third number after AcDbAssocSimplePersSubentId: -90 an ellipse's major axis, -91 its minor one.
        private static int SimpleSubent(IReadOnlyList<DxfTypedValue> g)
        {
            for (int i = 0; i + 3 < g.Count; i++)
            {
                if (g[i].TypeCode == 1 && g[i].Value.Trim() == "AcDbAssocSimplePersSubentId")
                {
                    return Whole(g[i + 3], out int subent) ? subent : 0;
                }
            }

            return 0;
        }

        private static void RecordCached(CadConstraintSet set, CadShape shape, int segment, double[] cached)
        {
            if (cached == null)
            {
                return;
            }

            if (!set.Cached.TryGetValue(shape.Handle, out Dictionary<int, double> map))
            {
                set.Cached[shape.Handle] = map = new Dictionary<int, double>();
            }

            if (shape.Kind == CadShapeKind.Polyline)
            {
                int a = 2 * segment;
                int b = 2 * ((segment + 1) % shape.Vertices);

                // An arc segment's node holds centre, radius and ends; its bulge is told from them, running the way the
                // segment does now.
                int from = shape.IsArc(segment) ? 3 : 0;
                map[a] = cached[from];
                map[a + 1] = cached[from + 1];
                map[b] = cached[from + 2];
                map[b + 1] = cached[from + 3];

                if (from == 3)
                {
                    double bulge = shape.Values[2 * shape.Vertices + segment];
                    double start = Math.Atan2(cached[4] - cached[1], cached[3] - cached[0]);
                    double end = Math.Atan2(cached[6] - cached[1], cached[5] - cached[0]);
                    double sweep = bulge > 0.0 ? end - start : start - end;
                    sweep -= 2.0 * Math.PI * Math.Floor(sweep / (2.0 * Math.PI));
                    map[2 * shape.Vertices + segment] = Math.Sign(bulge) * Math.Tan(sweep / 4.0);
                }

                return;
            }

            for (int i = 0; i < cached.Length; i++)
            {
                map[i] = cached[i];
            }
        }

        private static double Radius(List<DxfTypedValue> body)
        {
            foreach (DxfTypedValue group in body)
            {
                if (group.TypeCode == 40 && Real(group, out double r))
                {
                    return r;
                }
            }

            return 0.0;
        }

        /// <summary>
        /// The identifiers by which a constraint names the vertices of a polyline, nought for one with none: AutoCAD 2021
        /// numbers only the vertices it has constrained (30 and 31 for one side of four). A polyline with none at all has 1,
        /// 2, 3 and on.
        /// </summary>
        // The segment an edge names by the identifiers of its two vertices: the one that runs from the first to the second;
        // else the one that runs the other way, the polyline reversed since, of which AutoCAD 2021 takes start and end as
        // they run now and moves what is joined to them; else the one that starts at the first, a vertex put in on it or its
        // far one taken out, which AutoCAD keeps the constraint on. -1 where the first is gone.
        private static int SegmentOf(int[] ids, int segments, int from, int to)
        {
            for (int i = 0; i < segments; i++)
            {
                if (ids[i] == from && ids[(i + 1) % ids.Length] == to)
                {
                    return i;
                }
            }

            for (int i = 0; i < segments; i++)
            {
                if (ids[i] == to && ids[(i + 1) % ids.Length] == from)
                {
                    return i;
                }
            }

            return Array.IndexOf(ids, from, 0, segments);
        }

        internal static int[] VertexIdsOf(DxfEntity entity, int vertices)
        {
            int[] ids = (entity as DxfPolyline)?.VertexIds();

            if (ids == null || ids.Length != vertices || Array.TrueForAll(ids, id => id == 0))
            {
                ids = Enumerable.Range(1, vertices).ToArray();
            }

            return ids;
        }

        private static bool ReadPoint(Raw node, Dictionary<int, Raw> byId, CadConstraintSet set, bool allowUnsupported)
        {
            // The groups: 330, 90, 280 (the kind of point), 90, 90 (the object's node).
            List<DxfTypedValue> b = node.Body;

            if (
                b.Count < 5
                || !Whole(b[2], out int type)
                || !Whole(b[4], out int owner)
                || !byId.TryGetValue(owner, out Raw of)
                || of.Ref == null
            )
            {
                Refuse(set, CadTexts.Get("cmd.constraint-store.a-point-it-cannot-read"));
                return false;
            }

            CadPart part;

            switch (type)
            {
                case 0:
                    part = CadPart.Start;
                    break;
                case 1:
                    part = CadPart.End;
                    break;
                case 2:
                    part = CadPart.Mid;
                    break;
                case 3:
                    part = CadPart.Center;
                    break;
                case 4:
                {
                    int idx = Whole(b[3], out int pointIdx) ? pointIdx : 0;
                    part = idx == 0 ? CadPart.Start : CadPart.End;
                    break;
                }
                default:
                    Refuse(set, CadTexts.Get("cmd.constraint-store.a-point-of-a-kind-it"));
                    return false;
            }

            // The middle of an arc's curve, which the library moves and the presenter's solver does not.
            if (set.BlockParameters && part == CadPart.Mid && of.Class == "AcConstrainedArc")
            {
                Refuse(set, CadTexts.Get("cmd.constraint-store.the-middle-of-an-arc"));
            }

            // Of an arc segment of a polyline it is not worked out at all: the network stays as it was read.
            if (part == CadPart.Mid && of.Class == "AcConstrainedArc" && of.Ref.Segment >= 0)
            {
                if (!allowUnsupported)
                {
                    Refuse(set, CadTexts.Get("cmd.constraint-store.the-middle-of-an-arc-segment"));
                    return false;
                }

                set.ArcSegments.Add(of.Ref.Handle);
                node.Owner = of;
                node.PointType = type;
                node.Ref = new CadRef(of.Ref.Handle, -1, CadPart.Whole);
                return true;
            }

            // An end of the helper line of an ellipse is no point of the ellipse: nothing of the user's can be tied to it.
            if (of.Axis)
            {
                return true;
            }

            node.Owner = of;
            node.PointType = type;
            node.Ref = of.Ref.Of(part);
            return true;
        }

        private static bool Flag(Raw node, int index, out int value)
        {
            // The flags of a constraint: after its 90, the two 290s.
            int seen = 0;

            foreach (DxfTypedValue group in node.Body)
            {
                if (group.TypeCode == 290)
                {
                    if (seen == index)
                    {
                        return Whole(group, out value);
                    }

                    seen++;
                }
            }

            value = 0;
            return false;
        }

        private static CadRef RefOf(Raw node, bool whole) => node?.Ref;

        private static void ReadConstraint(
            DxfFile file,
            Raw node,
            WorkPlane plane,
            Dictionary<int, Raw> byId,
            CadConstraintSet set,
            Dictionary<string, CadParameter> variables,
            Func<string, DxfEntity> entityOf
        )
        {
            var linked = new List<Raw>();

            foreach (int id in node.Links)
            {
                if (!byId.TryGetValue(id, out Raw other))
                {
                    Refuse(set, CadTexts.Get("cmd.constraint-store.a-constraint-tied-to-a-node"));
                    return;
                }

                linked.Add(other);
            }

            // What AutoCAD makes for its own sake is not the user's: a point held to its object, a polyline's joints.
            bool own = Flag(node, 0, out int mine) && mine == 1;

            switch (node.Class)
            {
                case "AcCenterPointConstraint":
                case "AcMidPointConstraint":
                case "AcHelpParameter":
                case "AcEqualCurvatureConstraint":
                    return;
                case "AcPointCurveConstraint":
                    if (own || linked.Count != 2)
                    {
                        return;
                    }

                    // AutoCAD 2021 lists the curve first where GCCOINCIDENT was given it first, with its Object option.
                    if (linked[0].Ref?.IsPoint == false && linked[1].Ref?.IsPoint == true)
                    {
                        linked.Reverse();
                    }

                    if (
                        linked[0].Ref == null
                        || linked[1].Ref == null
                        || linked[0].Ref.IsPoint == false
                        || linked[1].Ref.IsPoint
                    )
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-point-on-curve-constraint-it"));
                        return;
                    }

                    set.Geometric.Add(
                        new CadGeoConstraint(CadGeoKind.PointOnCurve, new[] { linked[0].Ref, linked[1].Ref })
                    );
                    return;
                case "AcPointCoincidenceConstraint":
                    if (own)
                    {
                        return;
                    }

                    Add(set, CadGeoKind.Coincident, linked, 2);
                    return;
                case "AcColinearConstraint":
                    Add(set, CadGeoKind.Collinear, linked, 2);
                    return;
                case "AcConcentricConstraint":
                    Add(set, CadGeoKind.Concentric, linked, 2);
                    return;
                case "AcParallelConstraint":
                    Add(set, CadGeoKind.Parallel, linked, 2);
                    return;
                case "AcPerpendicularConstraint":
                    Add(set, CadGeoKind.Perpendicular, linked, 2);
                    return;
                case "AcEqualLengthConstraint":
                    Add(set, CadGeoKind.EqualLength, linked, 2);
                    return;
                case "AcEqualRadiusConstraint":
                    Add(set, CadGeoKind.EqualRadius, linked, 2);
                    return;
                case "AcHorizontalConstraint":
                case "AcVerticalConstraint":
                    if (AlongAxis(node, plane, byId) is CadGeoKind along)
                    {
                        Add(set, along, linked, linked.Count);
                    }
                    else
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-horizontal-or-vertical-constraint-along"));
                    }

                    return;
                case "AcSymmetricConstraint":
                    Add(set, CadGeoKind.Symmetric, linked, 3);
                    return;
                case "AcFixedConstraint":
                {
                    if (linked.Count != 1 || linked[0].Ref == null)
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-fix-constraint-it-cannot-read"));
                        return;
                    }

                    double[] place = CachedPlace(linked[0]);

                    if (place == null)
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-fix-constraint-it-cannot-read"));
                        return;
                    }

                    var fix = new CadGeoConstraint(CadGeoKind.Fix, new[] { linked[0].Ref }) { Place = place };
                    set.Geometric.Add(fix);
                    return;
                }

                case "AcTangentConstraint":
                {
                    if (linked.Count != 2 || linked[0].Ref == null || linked[1].Ref == null)
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-tangent-constraint-it-cannot-read"));
                        return;
                    }

                    var tangent = new CadGeoConstraint(CadGeoKind.Tangent, new[] { linked[0].Ref, linked[1].Ref });
                    tangent.Side = SideOf(linked[0], linked[1]);
                    set.Geometric.Add(tangent);
                    return;
                }

                case "AcG2SmoothConstraint":
                {
                    if (linked.Count == 2 && linked[0].Ref != null && linked[1].Ref != null)
                    {
                        set.Geometric.Add(
                            new CadGeoConstraint(CadGeoKind.Smooth, new[] { linked[0].Ref, linked[1].Ref })
                        );
                        return;
                    }

                    // AutoCAD composite AcG2SmoothConstraint links child constraint IDs in its body (coincident/tangent/curvature).
                    var subIds = new List<int>();
                    bool seen90 = false;

                    foreach (DxfTypedValue group in node.Body)
                    {
                        if (group.TypeCode == 90 && Whole(group, out int val))
                        {
                            if (!seen90)
                            {
                                seen90 = true;
                            }
                            else
                            {
                                subIds.Add(val);
                            }
                        }
                    }

                    // First extra 90 is count, followed by child constraint node IDs; find the AcPointCoincidenceConstraint child.
                    for (int idx = 1; idx < subIds.Count; idx++)
                    {
                        if (
                            byId.TryGetValue(subIds[idx], out Raw child)
                            && child.Class == "AcPointCoincidenceConstraint"
                            && child.Links.Count == 2
                            && byId.TryGetValue(child.Links[0], out Raw a)
                            && byId.TryGetValue(child.Links[1], out Raw b)
                            && a.Ref != null
                            && b.Ref != null
                        )
                        {
                            set.Geometric.Add(new CadGeoConstraint(CadGeoKind.Smooth, new[] { a.Ref, b.Ref }));
                            return;
                        }
                    }

                    return;
                }

                case "AcDistanceConstraint":
                case "AcAngleConstraint":
                case "Ac3PointAngleConstraint":
                case "AcRadiusDiameterConstraint":
                    ReadDimension(file, node, plane, linked, set, variables, entityOf);
                    return;
                default:
                    Refuse(set, CadTexts.Format("cmd.constraint-store.an", node.Class));
                    return;
            }
        }

        // Which of the drawing's kinds a horizontal or vertical constraint of a group is: the axis its datum line runs along,
        // the plane's own x or y axis where it names none; null where that slants in the drawing.
        private static CadGeoKind? AlongAxis(Raw node, WorkPlane plane, Dictionary<int, Raw> byId)
        {
            double[] way = null;

            foreach (DxfTypedValue group in node.Body)
            {
                if (
                    group.TypeCode == 90
                    && Whole(group, out int id)
                    && byId.TryGetValue(id, out Raw datum)
                    && datum.Class == "AcConstrainedDatumLine"
                )
                {
                    way = datum.Cached;
                }
            }

            way = way ?? plane.Vector(node.Class == "AcHorizontalConstraint" ? new[] { 1.0, 0.0 } : new[] { 0.0, 1.0 });
            double slant = Tolerance.Default.EqualVector * Math.Sqrt(way[0] * way[0] + way[1] * way[1]);

            if (Math.Abs(way[1]) <= slant)
            {
                return CadGeoKind.Horizontal;
            }

            return Math.Abs(way[0]) <= slant ? CadGeoKind.Vertical : (CadGeoKind?)null;
        }

        private static void Add(CadConstraintSet set, CadGeoKind kind, List<Raw> linked, int count)
        {
            if (linked.Count != count)
            {
                Refuse(set, CadTexts.Format("cmd.constraint-store.a-constraint-it-cannot-read", kind));
                return;
            }

            var refs = new List<CadRef>();

            foreach (Raw node in linked)
            {
                if (node.Ref == null)
                {
                    Refuse(set, CadTexts.Format("cmd.constraint-store.a-constraint-it-cannot-read", kind));
                    return;
                }

                refs.Add(node.Ref);
            }

            // Horizontal or vertical: a line, or two points.
            bool points = linked.Count > 0 && linked[0].Ref.IsPoint;

            if ((kind == CadGeoKind.Horizontal || kind == CadGeoKind.Vertical) && linked.Count == 1 && points)
            {
                Refuse(set, CadTexts.Format("cmd.constraint-store.a-constraint-it-cannot-read", kind));
                return;
            }

            set.Geometric.Add(new CadGeoConstraint(kind, refs));
        }

        private static double[] CachedPlace(Raw node)
        {
            Raw geometry = node.Ref.IsPoint ? node.Owner : node;

            if (geometry?.Cached == null)
            {
                return null;
            }

            var shape = new CadShape("0", ShapeKind(geometry), geometry.Cached);

            // A control point of a spline (the kind 4) is its start or its end.
            CadPart part =
                !node.Ref.IsPoint ? CadPart.Whole
                : node.PointType == 4 ? node.Ref.Part
                : PartOf(node.PointType);
            return CadConstraints.FixPlace(shape, new CadRef("0", -1, part));
        }

        private static CadShapeKind ShapeKind(Raw geometry) =>
            geometry.Class == "AcConstrainedCircle" ? CadShapeKind.Circle
            : geometry.Class == "AcConstrainedArc" ? CadShapeKind.Arc
            : geometry.Class == "AcConstrainedEllipse" || geometry.Class == "AcConstrainedBoundedEllipse"
                ? CadShapeKind.Ellipse
            : geometry.Class == "AcConstrainedSpline" ? CadShapeKind.Spline
            : CadShapeKind.Line;

        private static CadPart PartOf(int type) =>
            type == 0 ? CadPart.Start
            : type == 1 ? CadPart.End
            : type == 2 ? CadPart.Mid
            : CadPart.Center;

        /// <summary>
        /// Which side a tangent was made on, from the numbers its nodes hold: for a line and a circle +1 where the circle's centre
        /// lies to the left of the line, -1 to the right; for two circles 1 where they touch from outside, -1 where the first
        /// holds the second, -2 where the second holds the first.
        /// </summary>
        private static int SideOf(Raw a, Raw b)
        {
            if (a.Cached == null || b.Cached == null)
            {
                return 1;
            }

            Raw line = a.Class == "AcConstrainedBoundedLine" ? a : (b.Class == "AcConstrainedBoundedLine" ? b : null);

            if (line != null)
            {
                Raw round = ReferenceEquals(line, a) ? b : a;
                double[] l = line.Cached;
                double dx = l[2] - l[0];
                double dy = l[3] - l[1];
                double across = dx * (round.Cached[1] - l[1]) - dy * (round.Cached[0] - l[0]);
                return across >= 0.0 ? 1 : -1;
            }

            double dist = Math.Sqrt(
                (a.Cached[0] - b.Cached[0]) * (a.Cached[0] - b.Cached[0])
                    + (a.Cached[1] - b.Cached[1]) * (a.Cached[1] - b.Cached[1])
            );
            double external = a.Cached[2] + b.Cached[2];
            double inside = Math.Abs(a.Cached[2] - b.Cached[2]);

            if (Math.Abs(dist - external) <= Math.Abs(dist - inside))
            {
                return 1;
            }

            return a.Cached[2] >= b.Cached[2] ? -1 : -2;
        }

        private static void ReadDimension(
            DxfFile file,
            Raw node,
            WorkPlane plane,
            List<Raw> linked,
            CadConstraintSet set,
            Dictionary<string, CadParameter> variables,
            Func<string, DxfEntity> entityOf
        )
        {
            // The groups: 90, two 290s, then the handles of the value dependency and the dimension's (340, 340), the kind (280).
            var handles = new List<string>();
            int kind = -1;
            double[] vector = null;
            bool seenKind = false;

            foreach (DxfTypedValue group in node.Body)
            {
                if (group.TypeCode == 340)
                {
                    handles.Add(group.Value.Trim());
                }
                else if (group.TypeCode == 280 && !seenKind && Whole(group, out kind))
                {
                    seenKind = true;
                }
            }

            List<double[]> points = Points(node.Body);

            if (points.Count > 0)
            {
                vector = plane.Vector(points[0]);
            }

            if (handles.Count < 2 || !seenKind)
            {
                Refuse(set, CadTexts.Get("cmd.constraint-store.a-dimensional-constraint-it-cannot-read"));
                return;
            }

            string variable = TargetOf(file, handles[0]);
            string dimension = handles[1] == "0" ? null : TargetOf(file, handles[1]);

            if (variable == null || !variables.TryGetValue(variable, out CadParameter parameter))
            {
                Refuse(set, CadTexts.Get("cmd.constraint-store.a-dimensional-constraint-with-no-parameter"));
                return;
            }

            var refs = new List<CadRef>();

            foreach (Raw l in linked)
            {
                if (l.Ref == null)
                {
                    Refuse(set, CadTexts.Get("cmd.constraint-store.a-dimensional-constraint-it-cannot-read"));
                    return;
                }

                refs.Add(l.Ref);
            }

            CadDimKind dimKind;
            int direction = 1;

            switch (node.Class)
            {
                case "AcDistanceConstraint":
                    if (refs.Count != 2)
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-distance-it-cannot-read"));
                        return;
                    }

                    if (kind == 0)
                    {
                        // Normalize [Line, Point] to [Point, Line] for Point & line aligned distance.
                        if (!refs[0].IsPoint && refs[1].IsPoint)
                        {
                            CadRef swap = refs[0];
                            refs[0] = refs[1];
                            refs[1] = swap;
                        }

                        dimKind = CadDimKind.Aligned;

                        if (refs[0].IsPoint && !refs[1].IsPoint)
                        {
                            double[] pt = CachedPlace(linked[0].Ref.IsPoint ? linked[0] : linked[1]);
                            Raw ln = linked[0].Ref.IsPoint ? linked[1] : linked[0];

                            if (pt != null && ln.Cached != null && ln.Cached.Length >= 4)
                            {
                                double dx = ln.Cached[2] - ln.Cached[0];
                                double dy = ln.Cached[3] - ln.Cached[1];
                                direction = (dx * (pt[1] - ln.Cached[1]) - dy * (pt[0] - ln.Cached[0])) >= 0.0 ? 1 : -1;
                            }
                        }
                        else if (!refs[0].IsPoint && !refs[1].IsPoint)
                        {
                            if (
                                linked[0].Cached != null
                                && linked[0].Cached.Length >= 4
                                && linked[1].Cached != null
                                && linked[1].Cached.Length >= 4
                            )
                            {
                                double dx = linked[0].Cached[2] - linked[0].Cached[0];
                                double dy = linked[0].Cached[3] - linked[0].Cached[1];
                                double bx = (linked[1].Cached[0] + linked[1].Cached[2]) / 2.0;
                                double by = (linked[1].Cached[1] + linked[1].Cached[3]) / 2.0;
                                direction =
                                    (dx * (by - linked[0].Cached[1]) - dy * (bx - linked[0].Cached[0])) >= 0.0 ? 1 : -1;
                            }
                        }
                    }
                    else if (!refs[0].IsPoint || !refs[1].IsPoint)
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-distance-it-cannot-read"));
                        return;
                    }
                    else if (vector != null && Math.Abs(vector[1]) < 1E-9 && Math.Abs(Math.Abs(vector[0]) - 1.0) < 1E-9)
                    {
                        dimKind = CadDimKind.Horizontal;
                        direction = vector[0] < 0.0 ? 1 : -1;
                    }
                    else if (vector != null && Math.Abs(vector[0]) < 1E-9 && Math.Abs(Math.Abs(vector[1]) - 1.0) < 1E-9)
                    {
                        dimKind = CadDimKind.Vertical;
                        direction = vector[1] < 0.0 ? 1 : -1;
                    }
                    else
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-distance-along-a-slanting-direction"));
                        return;
                    }

                    // The library writes the direction of a block's parameter either way along the axis, and AutoCAD 2021 that of
                    // a distance made under a turned UCS: the points say which it is, the vector where they stand level.
                    if (dimKind == CadDimKind.Horizontal || dimKind == CadDimKind.Vertical)
                    {
                        double[] p = CachedPlace(linked[0]);
                        double[] q = CachedPlace(linked[1]);
                        int axis = dimKind == CadDimKind.Horizontal ? 0 : 1;

                        if (p != null && q != null && Math.Abs(q[axis] - p[axis]) > Tolerance.Default.EqualPoint)
                        {
                            direction = q[axis] < p[axis] ? -1 : 1;
                        }
                    }

                    break;
                case "AcAngleConstraint":
                    if (refs.Count != 2 || refs[0].IsPoint || refs[1].IsPoint)
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.an-angle-it-cannot-read"));
                        return;
                    }

                    dimKind = CadDimKind.Angular;

                    // The sector it measures is the 280 (see SectorOf in the writer), which alone tells at a right angle: there
                    // the lines as they are cached hold the value in two. Where they do not hold it in that one, the first that
                    // does.
                    if (
                        linked[0].Cached is double[] one
                        && linked[1].Cached is double[] two
                        && one.Length >= 4
                        && two.Length >= 4
                    )
                    {
                        double between =
                            Math.Atan2(two[3] - two[1], two[2] - two[0]) - Math.Atan2(one[3] - one[1], one[2] - one[0]);
                        int written =
                            kind == 0 ? 1
                            : kind == 1 ? -2
                            : kind == 2 ? -1
                            : 2;
                        double off = Math.IEEERemainder(
                            between * 180.0 / Math.PI - CadDimConstraint.AngleBetween(written, parameter.Value),
                            360.0
                        );
                        direction =
                            Math.Abs(off) * Math.PI / 180.0 <= Tolerance.Default.EqualAngleRad
                                ? written
                                : CadDimConstraint.AngleSector(
                                    between * 180.0 / Math.PI,
                                    parameter.Value,
                                    Tolerance.Default
                                );
                    }

                    break;
                case "Ac3PointAngleConstraint":
                    if (refs.Count != 3 || !refs[0].IsPoint || !refs[1].IsPoint || !refs[2].IsPoint)
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-three-point-angle-it-cannot"));
                        return;
                    }

                    dimKind = CadDimKind.Angular;

                    // The same for an angle of three points, from the vertex to each of the other two.
                    if (
                        CachedPlace(linked[0]) is double[] vertex
                        && CachedPlace(linked[1]) is double[] from
                        && CachedPlace(linked[2]) is double[] to
                    )
                    {
                        double between =
                            Math.Atan2(to[1] - vertex[1], to[0] - vertex[0])
                            - Math.Atan2(from[1] - vertex[1], from[0] - vertex[0]);
                        direction = CadDimConstraint.AngleSector(
                            between * 180.0 / Math.PI,
                            parameter.Value,
                            Tolerance.Default
                        );
                    }

                    break;
                default:
                    if (refs.Count != 1 || refs[0].IsPoint || kind < 0 || kind > 1)
                    {
                        Refuse(set, CadTexts.Get("cmd.constraint-store.a-radius-or-diameter-it-cannot"));
                        return;
                    }

                    dimKind = kind == 1 ? CadDimKind.Diameter : CadDimKind.Radius;
                    break;
            }

            bool isReference = IsWriteValueDependency(file, handles[0]);
            DxfEntity shown = dimension == null ? null : entityOf(dimension);
            set.Dimensional.Add(
                new CadDimConstraint(dimKind, refs, parameter.Name)
                {
                    Direction = direction,
                    DimensionHandle = shown?.Handle,
                    Dynamic =
                        shown == null || string.Equals(shown.Layer, DynamicLayer, StringComparison.OrdinalIgnoreCase),
                    NameFormat = NameFormatOf((shown as DxfDimension)?.DimensionText, parameter.Name),
                    IsReference = isReference,
                    Source = node.Id.ToString(CultureInfo.InvariantCulture),
                }
            );
        }

        private static bool IsWriteValueDependency(DxfFile file, string dependencyHandle)
        {
            DxfItem item = file.ObjectItem(dependencyHandle);

            if (item == null)
            {
                return false;
            }

            int at = CadCenterMarks.Start(item.Groups, "AcDbAssocDependency");

            if (at < 0)
            {
                return false;
            }

            // In AcDbAssocDependency: 90 version, 90 status, 290 isReadDependency, 290 isWriteDependency.
            int seen290 = 0;

            for (int i = at + 1; i < item.Groups.Count && item.Groups[i].TypeCode != 100; i++)
            {
                if (item.Groups[i].TypeCode == 290)
                {
                    if (seen290 == 1)
                    {
                        return Whole(item.Groups[i], out int writeFlag) && writeFlag != 0;
                    }

                    seen290++;
                }
            }

            return false;
        }

        /// <summary>
        /// The name format a dimension's words show: 2 where they hold an equals sign or are none (d1=10.0000), 0 where they are
        /// the name alone, 1 where they are anything else, the value. Outer parentheses of a reference constraint are ignored.
        /// </summary>
        internal static int NameFormatOf(string text, string name)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 2;
            }

            string trimmed = text.Trim();

            if (trimmed.Length >= 2 && trimmed[0] == '(' && trimmed[trimmed.Length - 1] == ')')
            {
                trimmed = trimmed.Substring(1, trimmed.Length - 2).Trim();
            }

            if (string.IsNullOrEmpty(trimmed) || trimmed.IndexOf('=') >= 0)
            {
                return 2;
            }

            return string.Equals(trimmed, name, StringComparison.OrdinalIgnoreCase) ? 0 : 1;
        }

        /// <summary>The layer AutoCAD 2021 draws dynamic dimensional constraints on.</summary>
        internal const string DynamicLayer = "*ADSK_CONSTRAINTS";

        /// <summary>The object a dependency is on: its first 330 after the 90 of -10000, 0 or the like.</summary>
        private static string TargetOf(DxfFile file, string dependency)
        {
            DxfItem item = file.ObjectItem(dependency);

            if (item == null)
            {
                return null;
            }

            int at = CadCenterMarks.Start(item.Groups, "AcDbAssocDependency");
            return at >= 0 && at + 7 < item.Groups.Count && item.Groups[at + 7].TypeCode == 330
                ? item.Groups[at + 7].Value.Trim()
                : null;
        }
    }
}
