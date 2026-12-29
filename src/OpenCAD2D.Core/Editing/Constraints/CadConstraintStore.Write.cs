using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Export;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Writes the constraints of a space as AutoCAD 2021 keeps them (read off DXF files it wrote): in the associative network
    /// of the space's block record an <c>ACDBASSOC2DCONSTRAINTGROUP</c> holding the nodes (the geometry, its implicit points
    /// and the constraints between them, each a class, an id, the ids it is tied to and its groups), an
    /// <c>ACDBASSOCGEOMDEPENDENCY</c> for each object or polyline segment tied (a persistent reactor of the object), and for
    /// each dimensional constraint an <c>ACDBASSOCVARIABLE</c> with its value, a value dependency on it and a dependency on
    /// the DIMENSION that shows it. The objects of an earlier write are taken out first, so a write puts the set whole.
    /// </summary>
    internal static partial class CadConstraintStore
    {
        private const string Evaluator = "AcDbCalc:1.0";

        private static readonly string[] Classes =
        {
            "ACDBASSOCNETWORK|AcDbAssocNetwork",
            "ACDBASSOCACTION|AcDbAssocAction",
            "ACDBASSOCDEPENDENCY|AcDbAssocDependency",
            "ACDBASSOCGEOMDEPENDENCY|AcDbAssocGeomDependency",
            "ACDBASSOC2DCONSTRAINTGROUP|AcDbAssoc2dConstraintGroup",
            "ACDBASSOCVARIABLE|AcDbAssocVariable",
            "ACDBASSOCVALUEDEPENDENCY|AcDbAssocValueDependency",
            "ASSOCDIMDEPENDENCYBODY|AcDbAssocDimDependencyBody",
        };

        /// <summary>
        /// Writes a set into the network of a space, the objects an earlier write made taken out. A set with nothing in it
        /// leaves the space with none.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="space">The block of the space.</param>
        /// <param name="set">The constraints.</param>
        /// <param name="shapes">Each object the set ties, by handle, where it stands now.</param>
        /// <param name="entityOf">The object of a handle, for its reactors; the dimensions too.</param>
        /// <param name="widthOf">The width of the words of a TEXT, which the line of its node is as long as; null to guess it.</param>
        internal static void Write(
            DxfDatabase database,
            DxfBlockTableRecord space,
            CadConstraintSet set,
            IReadOnlyDictionary<string, CadShape> shapes,
            Func<string, DxfEntity> entityOf,
            Func<DxfDBText, double> widthOf = null
        )
        {
            // The group, and a parameter written before, keep their records and so their handles, as AutoCAD 2021 keeps them
            // through a solve.
            var kept = new HashSet<string>(
                set.Parameters.Select(p => p.Source).Where(s => s != null),
                StringComparer.OrdinalIgnoreCase
            );
            bool nothing = set.IsEmpty && !set.KeepsGroup;
            Dictionary<string, DxfItem> records = ClearKeeping(database, space, entityOf, nothing ? null : kept);

            if (nothing)
            {
                return;
            }

            DxfFile file = database.File;
            AddClasses(file);
            DxfItem network = CadCenterMarks.EnsureNetwork(database, space, out _);
            set.Network = network.Handle;
            new Writer(file, network, set, shapes, entityOf) { WidthOf = widthOf, Kept = records }.Run();
        }

        private static void AddClasses(DxfFile file)
        {
            foreach (string name in Classes)
            {
                string[] parts = name.Split('|');
                file.AddClass(parts[0], parts[1], 1025);
                file.CountClass(parts[0]);
            }
        }

        /// <summary>A constraint group no network lists yet, as a tool makes one before it says which network is its.</summary>
        internal static DxfDBObject MakeGroup(DxfDatabase database)
        {
            AddClasses(database.File);
            DxfItem item = database.File.AddObject("ACDBASSOC2DCONSTRAINTGROUP", null, b =>
            {
                b.Group(330, "0");
                b.Group(100, "AcDbAssocAction");
            });
            database.TryGetObject(item.Handle, out DxfDBObject made);
            return made;
        }

        /// <summary>Lists a group made by <see cref="MakeGroup"/> in the network of a space, with nothing in it.</summary>
        internal static void ListGroup(DxfDatabase database, DxfBlockTableRecord space, DxfDBObject made)
        {
            DxfItem group = made.Item;
            DxfItem network = CadCenterMarks.EnsureNetwork(database, space, out _);
            var set = new CadConstraintSet { KeepsGroup = true, Network = network.Handle };
            var kept = new Dictionary<string, DxfItem>(StringComparer.OrdinalIgnoreCase) { [group.Handle] = group };
            new Writer(database.File, network, set, new Dictionary<string, CadShape>(), _ => null)
            {
                Kept = kept,
            }.Run();
        }

        /// <summary>Takes every constraint group and variable out of the network of a space, with what they own and the reactors that point at them.</summary>
        internal static void Clear(DxfDatabase database, DxfBlockTableRecord space, Func<string, DxfEntity> entityOf) =>
            ClearKeeping(database, space, entityOf, null);

        // As Clear, but where keep is given the first group and the variables it names are left and returned by their
        // handles, to be written again.
        private static Dictionary<string, DxfItem> ClearKeeping(
            DxfDatabase database,
            DxfBlockTableRecord space,
            Func<string, DxfEntity> entityOf,
            ISet<string> keep
        )
        {
            var left = new Dictionary<string, DxfItem>(StringComparer.OrdinalIgnoreCase);
            DxfItem network = NetworkOf(space);

            if (network == null)
            {
                return left;
            }

            DxfFile file = database.File;

            var gone = new List<string>();
            var records = new List<DxfItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in CadCenterMarks.ActionsOf(network))
            {
                DxfItem action = file.ObjectItem(handle);

                // A damaged network may list one twice.
                if (action == null || action.IsRemoved || !seen.Add(handle))
                {
                    continue;
                }

                if (action.Type == "ACDBASSOC2DCONSTRAINTGROUP" || action.Type == "ACDBASSOCVARIABLE")
                {
                    foreach (string dependency in DependenciesOf(action))
                    {
                        RemoveDependency(file, dependency, entityOf);
                    }

                    gone.Add(handle);

                    if (
                        keep != null
                        && (
                            action.Type == "ACDBASSOCVARIABLE"
                                ? keep.Contains(handle)
                                : !left.Values.Any(i => i.Type == action.Type)
                        )
                    )
                    {
                        left[handle] = action;
                    }
                    else
                    {
                        records.Add(action);
                    }
                }
            }

            CadCenterMarks.Unlist(file, network, gone);

            foreach (DxfItem record in records)
            {
                file.RemoveRecord(record);
            }

            return left;
        }

        /// <summary>
        /// Gives each vertex of a light polyline the id AutoCAD names its edges by (group 91 of the vertex, 1 to the count where
        /// it has none): an edge of a constraint is written as the ids of its two vertices, and AutoCAD drops a constraint on an
        /// edge it cannot find by them.
        /// </summary>
        internal static void EnsureVertexIds(DxfFile file, DxfEntity polyline)
        {
            List<KeyValuePair<int, string>> raw = CadCenterMarks.Raw(polyline.Item);
            int vertices = 0;
            int idCount = 0;
            int maxId = 0;
            bool inside = false;

            for (int i = 0; i < raw.Count; i++)
            {
                if (raw[i].Key == 100 && raw[i].Value.Trim() == "AcDbPolyline")
                {
                    inside = true;
                }
                else if (inside && raw[i].Key == 100)
                {
                    inside = false;
                }
                else if (inside && raw[i].Key == 20 && i > 0 && raw[i - 1].Key == 10)
                {
                    vertices++;
                }
                else if (inside && raw[i].Key == 91)
                {
                    idCount++;

                    if (
                        int.TryParse(raw[i].Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
                        && v > maxId
                    )
                    {
                        maxId = v;
                    }
                }
            }

            if (vertices == 0 || idCount >= vertices)
            {
                return;
            }

            var written = new List<KeyValuePair<int, string>>(raw.Count + (vertices - idCount));
            int nextId = maxId;
            inside = false;

            for (int i = 0; i < raw.Count; i++)
            {
                written.Add(raw[i]);

                if (raw[i].Key == 100 && raw[i].Value.Trim() == "AcDbPolyline")
                {
                    inside = true;
                }
                else if (inside && raw[i].Key == 100)
                {
                    inside = false;
                }
                else if (inside && raw[i].Key == 20 && i > 0 && raw[i - 1].Key == 10)
                {
                    bool hasId = false;

                    for (int j = i + 1; j < raw.Count && raw[j].Key != 10 && raw[j].Key != 100; j++)
                    {
                        if (raw[j].Key == 91)
                        {
                            hasId = true;
                            break;
                        }
                    }

                    if (!hasId)
                    {
                        nextId++;
                        written.Add(new KeyValuePair<int, string>(91, nextId.ToString(CultureInfo.InvariantCulture)));
                    }
                }
            }

            file.ReplaceTail(polyline.Item, 0, written);
        }

        /// <summary>The network of a space, where it holds one; null otherwise.</summary>
        internal static DxfItem NetworkOf(DxfBlockTableRecord space)
        {
            DxfDBObject entry = DxfDynamicProperties.Entry(space?.ExtensionDictionary, "ACAD_ASSOCNETWORK");
            DxfDBObject network = DxfDynamicProperties.Entry(entry as DxfDBDictionary, "ACAD_ASSOCNETWORK");
            return network?.Item != null && network.Item.Type == "ACDBASSOCNETWORK" ? network.Item : null;
        }

        /// <summary>The dependencies a group or a variable owns, by handle.</summary>
        private static List<string> DependenciesOf(DxfItem action)
        {
            var handles = new List<string>();
            IReadOnlyList<DxfTypedValue> groups = action.Groups;

            if (action.Type == "ACDBASSOC2DCONSTRAINTGROUP")
            {
                int at = CadCenterMarks.Start(groups, "AcDbAssocAction");

                if (at < 0)
                {
                    return handles;
                }

                // The plane's three points, then 360 0, then the count and the handles.
                for (int i = at; i + 1 < groups.Count; i++)
                {
                    if (
                        groups[i].TypeCode == 360
                        && groups[i].Value.Trim() == "0"
                        && i + 1 < groups.Count
                        && groups[i + 1].TypeCode == 90
                        && i > at + 12
                        && groups[i - 1].TypeCode == 30
                    )
                    {
                        if (
                            int.TryParse(
                                groups[i + 1].Value.Trim(),
                                NumberStyles.Integer,
                                CultureInfo.InvariantCulture,
                                out int count
                            )
                        )
                        {
                            for (int k = 0; k < count && i + 2 + k < groups.Count; k++)
                            {
                                handles.Add(groups[i + 2 + k].Value.Trim());
                            }
                        }

                        break;
                    }
                }
            }
            else
            {
                int at = CadCenterMarks.Start(groups, "AcDbAssocVariable");

                // Two 90s and four 1s ... the value, then the count of dependencies with each handle and its flag.
                if (at >= 0)
                {
                    int i = at + 1;
                    int texts = 0;

                    while (i < groups.Count && texts < 4)
                    {
                        if (groups[i].TypeCode == 1)
                        {
                            texts++;
                        }

                        i++;
                    }

                    // The value (90 or 40), two flags, then the count.
                    i += 3;

                    if (
                        i < groups.Count
                        && groups[i].TypeCode == 90
                        && int.TryParse(
                            groups[i].Value.Trim(),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out int count
                        )
                    )
                    {
                        for (int k = 0; k < count && i + 1 + 2 * k < groups.Count; k++)
                        {
                            handles.Add(groups[i + 1 + 2 * k].Value.Trim());
                        }
                    }
                }
            }

            return handles;
        }

        private static void RemoveDependency(DxfFile file, string handle, Func<string, DxfEntity> entityOf)
        {
            DxfItem dependency = file.ObjectItem(handle);

            if (dependency == null || dependency.IsRemoved)
            {
                return;
            }

            IReadOnlyList<DxfTypedValue> groups = dependency.Groups;
            int at = CadCenterMarks.Start(groups, "AcDbAssocDependency");

            if (at >= 0 && at + 12 < groups.Count)
            {
                string target = groups[at + 7].Value.Trim();
                string previous = groups[at + 9].Value.Trim();
                string next = groups[at + 10].Value.Trim();
                string body = groups[at + 11].Value.Trim();

                if (previous != "0" && file.ObjectItem(previous) is DxfItem before)
                {
                    int b = CadCenterMarks.Start(before.Groups, "AcDbAssocDependency");

                    if (b >= 0)
                    {
                        file.SetValueAt(before, b + 10, next);
                    }
                }

                if (next != "0" && file.ObjectItem(next) is DxfItem after)
                {
                    int a = CadCenterMarks.Start(after.Groups, "AcDbAssocDependency");

                    if (a >= 0)
                    {
                        file.SetValueAt(after, a + 9, previous);
                    }
                }

                DxfEntity entity = entityOf(target);

                if (entity != null)
                {
                    file.SetReactor(entity.Item, handle, false);
                }
                else if (file.ObjectItem(target) is DxfItem other)
                {
                    file.SetReactor(other, handle, false);
                }

                if (body != "0" && file.ObjectItem(body) is DxfItem bodyItem)
                {
                    file.RemoveRecord(bodyItem);
                }
            }

            file.RemoveRecord(dependency);
        }

        /// <summary>Whether a value is kept as a whole number: it is one, and the expression that came to it holds nothing but whole numbers and + - *.</summary>
        internal static bool IsWhole(double value, string expression)
        {
            if (Math.Abs(value - Math.Round(value)) > 1E-12 || Math.Abs(value) > 1E9)
            {
                return false;
            }

            foreach (char c in expression ?? string.Empty)
            {
                if (c == '.' || c == '/' || c == '^' || c == '%' || c == '(')
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>One node of a constraint group: its class, its id, the ids it is tied to, its flags and its own groups.</summary>
        private sealed class Node
        {
            internal int Id;
            internal string Class;
            internal List<int> Links = new List<int>();
            internal int Flags;
            internal CadCenterMarks.Gs Body = new CadCenterMarks.Gs();
        }

        /// <summary>The nodes of one object or polyline segment.</summary>
        private sealed class Geometry
        {
            // The helper line on the major axis of an ellipse, once a constraint of direction needs it.
            internal Node Axis;
            internal Node Own;
            internal Node Start;
            internal Node End;
            internal Node Mid;
            internal Node Center;

            // The point of a text AutoCAD 2021 keeps beside the line of its words.
            internal Node Point;
            internal CadShape Shape;
            internal string Handle;
            internal int Segment;
        }

        private sealed class Writer
        {
            private readonly DxfFile _file;
            private readonly DxfItem _network;
            private readonly CadConstraintSet _set;
            private readonly IReadOnlyDictionary<string, CadShape> _shapes;
            private readonly Func<string, DxfEntity> _entityOf;
            private readonly List<Node> _nodes = new List<Node>();
            private readonly Dictionary<string, Geometry> _geometry = new Dictionary<string, Geometry>(
                StringComparer.Ordinal
            );
            private readonly List<string> _dependencies = new List<string>();
            private readonly Dictionary<string, string> _geomDependency = new Dictionary<string, string>(
                StringComparer.Ordinal
            );
            private readonly Dictionary<string, string> _variableOf = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase
            );
            private readonly Dictionary<string, DxfItem> _variableItems = new Dictionary<string, DxfItem>(
                StringComparer.OrdinalIgnoreCase
            );
            private readonly Dictionary<string, List<string>> _owned = new Dictionary<string, List<string>>(
                StringComparer.OrdinalIgnoreCase
            );

            // The variable of a handle and the parameter of a name, looked up once for each of thousands.
            private readonly Dictionary<string, string> _nameOf = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase
            );
            private readonly Dictionary<string, CadParameter> _parameters = new Dictionary<string, CadParameter>(
                StringComparer.OrdinalIgnoreCase
            );
            private DxfItem _group;
            private int _next = 1;
            private int _order;
            private Node _datumX;
            private Node _datumY;

            internal Writer(
                DxfFile file,
                DxfItem network,
                CadConstraintSet set,
                IReadOnlyDictionary<string, CadShape> shapes,
                Func<string, DxfEntity> entityOf
            )
            {
                _file = file;
                _network = network;
                _set = set;
                _shapes = shapes;
                _entityOf = entityOf;
            }

            internal Func<DxfDBText, double> WidthOf { get; set; }

            /// <summary>The records taken out of the network, by their handles, to be written again.</summary>
            internal Dictionary<string, DxfItem> Kept { get; set; }

            internal void Run()
            {
                // The variables first, empty, so that what depends on them can name them; the group the same.
                foreach (CadParameter parameter in _set.Parameters)
                {
                    // A record kept is written over whole with the others, its reactors put back after.
                    if (parameter.Source == null || !Kept.TryGetValue(parameter.Source, out DxfItem item))
                    {
                        item = _file.AddObject("ACDBASSOCVARIABLE", null, b =>
                        {
                            b.Group(330, _network.Handle);
                            b.Group(100, "AcDbAssocAction");
                        });
                    }

                    // Of two parameters that say one record only the first writes over it.
                    Kept.Remove(item.Handle);
                    parameter.Source = item.Handle;
                    _variableItems[parameter.Name] = item;
                    _nameOf[item.Handle] = parameter.Name;

                    // Of two of one name in a damaged drawing the first is the one the name means, as in the set.
                    if (!_parameters.ContainsKey(parameter.Name))
                    {
                        _parameters.Add(parameter.Name, parameter);
                    }

                    _owned[parameter.Name] = new List<string>();
                }

                bool hasGroup = _set.KeepsGroup || _set.Geometric.Count > 0 || _set.Dimensional.Count > 0;

                if (hasGroup)
                {
                    _group = Kept.Values.FirstOrDefault(i => i.Type == "ACDBASSOC2DCONSTRAINTGROUP")
                        ?? _file.AddObject("ACDBASSOC2DCONSTRAINTGROUP", null, b =>
                        {
                            b.Group(330, _network.Handle);
                            b.Group(100, "AcDbAssocAction");
                        });
                    Kept.Remove(_group.Handle);

                    foreach (CadGeoConstraint constraint in _set.Geometric)
                    {
                        AddGeometric(constraint);
                    }

                    foreach (CadDimConstraint constraint in _set.Dimensional)
                    {
                        AddDimensional(constraint);
                    }

                    WriteGroup();
                }

                WriteVariables();

                // Listed in one write of the network: one for each rewrote its whole list for each.
                List<string> listed = _set.Parameters.Select(p => p.Source).ToList();

                if (hasGroup)
                {
                    listed.Add(_group.Handle);
                }

                CadCenterMarks.List(_file, _network, 360, listed);

                // A group kept where the set has no constraint any more.
                foreach (DxfItem record in Kept.Values)
                {
                    _file.RemoveRecord(record);
                }
            }

            #region Nodes

            private Node NewNode(string cls, int flags)
            {
                var node = new Node
                {
                    Id = _next++,
                    Class = cls,
                    Flags = flags,
                };
                _nodes.Add(node);
                return node;
            }

            private static void Tie(Node constraint, params Node[] tied)
            {
                foreach (Node node in tied)
                {
                    constraint.Links.Add(node.Id);
                    node.Links.Add(constraint.Id);
                }
            }

            private static string KeyOf(CadRef r) =>
                r.Handle.ToUpperInvariant() + "#" + r.Segment.ToString(CultureInfo.InvariantCulture);

            private Geometry GeometryOf(CadRef r)
            {
                string key = KeyOf(r);

                if (_geometry.TryGetValue(key, out Geometry found))
                {
                    return found;
                }

                CadShape shape = _shapes[r.Handle];
                var geometry = new Geometry
                {
                    Shape = shape,
                    Handle = r.Handle,
                    Segment = r.Segment,
                };
                // Of a text AutoCAD 2021 keeps two: that of its point, made first, and that of the line of its words.
                string placed = shape.Kind == CadShapeKind.Text ? AddGeomDependency(r, (3, -1)) : null;
                string dependency =
                    shape.Kind == CadShapeKind.Text ? AddGeomDependency(r, (6, -90)) : AddGeomDependency(r);
                // An arc segment of a polyline is written as an arc, clockwise where its bulge is below nought.
                bool arcSegment = shape.Kind == CadShapeKind.Polyline && shape.IsArc(r.Segment);
                double turn = arcSegment && shape.Values[2 * shape.Vertices + r.Segment] < 0.0 ? -1.0 : 1.0;
                bool line =
                    shape.Kind == CadShapeKind.Line
                    || (shape.Kind == CadShapeKind.Polyline && !arcSegment)
                    || shape.Kind == CadShapeKind.Text;
                string cls =
                    line ? "AcConstrainedBoundedLine"
                    : shape.Kind == CadShapeKind.Circle ? "AcConstrainedCircle"
                    : shape.Kind == CadShapeKind.Arc || arcSegment ? "AcConstrainedArc"
                    : shape.Kind == CadShapeKind.Ellipse ? "AcConstrainedEllipse"
                    : "AcConstrainedSpline";
                DxfEllipse bounded =
                    shape.Kind == CadShapeKind.Ellipse && _entityOf(r.Handle) is DxfEllipse of && !of.Closed
                        ? of
                        : null;

                if (bounded != null)
                {
                    cls = "AcConstrainedBoundedEllipse";
                }

                if (shape.Kind == CadShapeKind.Text)
                {
                    // AutoCAD 2021 numbers the point of a text before the line of its words.
                    geometry.Point = NewNode("AcConstrainedPoint", 1);
                }

                geometry.Own = NewNode(cls, 1);
                _geometry[key] = geometry;
                CadCenterMarks.Gs g = geometry.Own.Body;
                double[] v = arcSegment ? shape.RoundOf(r).Values : shape.Values;
                if (!line)
                {
                    g.G(330, dependency);
                    g.G(90, 0);
                }

                if (shape.Kind == CadShapeKind.Text)
                {
                    TextNodes(geometry, placed, dependency, v);
                    return geometry;
                }

                if (line)
                {
                    GeoPoint2 p = CadConstraintShapes.PointOf(shape, r.Of(CadPart.Start)).Value;
                    GeoPoint2 q = CadConstraintShapes.PointOf(shape, r.Of(CadPart.End)).Value;
                    BoundedLine(g, dependency, p, q);
                }
                else if (shape.Kind == CadShapeKind.Ellipse)
                {
                    g.P(10, v[0], v[1], 0.0);
                    g.P(11, v[2] - v[0], v[3] - v[1], 0.0);
                    g.G(40, v[4]);

                    if (bounded != null)
                    {
                        GeoPoint2 start = OnEllipse(v, bounded.StartAngle);
                        GeoPoint2 end = OnEllipse(v, bounded.EndAngle);
                        g.P(10, start.X, start.Y, 0.0);
                        g.P(11, end.X, end.Y, 0.0);
                    }
                }
                else if (shape.Kind == CadShapeKind.Spline)
                {
                    SplineNodes(geometry, (DxfSpline)_entityOf(r.Handle), v);
                    return geometry;
                }
                else
                {
                    g.P(10, v[0], v[1], 0.0);
                    g.P(10, 0.0, 0.0, turn);
                    g.P(10, turn, 0.0, 0.0);
                    g.G(40, v[2]);
                    g.G(40, 0.0);
                    g.G(40, 2.0 * Math.PI);
                    g.G(40, 0.0);

                    if (shape.Kind == CadShapeKind.Arc || arcSegment)
                    {
                        g.P(10, v[3], v[4], 0.0);
                        g.P(11, v[5], v[6], 0.0);
                    }
                }

                if (line)
                {
                    geometry.Start = Implicit(geometry, 0, "AcPointCurveConstraint");
                    geometry.End = Implicit(geometry, 1, "AcPointCurveConstraint");
                    JoinPolyline(r, shape);
                }
                else
                {
                    if (shape.Kind == CadShapeKind.Arc || arcSegment || bounded != null)
                    {
                        geometry.Start = Implicit(geometry, 0, "AcPointCurveConstraint");
                        geometry.End = Implicit(geometry, 1, "AcPointCurveConstraint");
                    }

                    geometry.Center = Implicit(geometry, 3, "AcCenterPointConstraint");

                    if (arcSegment)
                    {
                        JoinPolyline(r, shape);
                    }
                }

                return geometry;
            }

            // The point of an ellipse at an angle from its major axis, of the numbers of its shape.
            private static GeoPoint2 OnEllipse(double[] v, double angle)
            {
                double x = v[2] - v[0];
                double y = v[3] - v[1];
                double t = Math.Atan2(Math.Sin(angle) / v[4], Math.Cos(angle));
                double c = Math.Cos(t);
                double s = Math.Sin(t) * v[4];
                return new GeoPoint2(v[0] + x * c - y * s, v[1] + y * c + x * s);
            }

            // A text as AutoCAD 2021 writes it: the point it is placed by, a line along its baseline as long as its words (an
            // MTEXT's column), the line's ends, and the point held to an end of the line, or to the line between them.
            private void TextNodes(Geometry geometry, string placed, string dependency, double[] v)
            {
                DxfEntity entity = _entityOf(geometry.Handle);
                var at = new GeoPoint2(v[0], v[1]);
                GeoPoint2 from = at;
                var way = new GeoVector2(v[2] - v[0], v[3] - v[1]);
                way = way * (1.0 / way.Length);
                double wide = WordsWide(entity);

                // AutoCAD 2021 draws the line of a justified text through the point it is held by, not along the baseline,
                // and ends it there for a text justified right, aligned or fit.
                if (entity is DxfDBText { IsDefaultAlignment: false } text)
                {
                    var start = new GeoPoint2(text.Position.X, text.Position.Y);
                    from = at + way * Dot(start - at, way);
                }

                GeoPoint2 to = from + way * wide;

                if (
                    entity is DxfDBText
                    {
                        HorizontalMode: DxfTextHorizontalMode.TextRight
                            or DxfTextHorizontalMode.TextAlign
                            or DxfTextHorizontalMode.TextFit,
                    }
                )
                {
                    to = at;
                }

                if (entity is DxfMText mtext)
                {
                    // The column of an attachment to the middle or the right of the words starts before the point.
                    double back = (((int)mtext.Attachment - 1) % 3) * wide / 2.0;
                    from = from - way * back;
                    to = to - way * back;
                }

                CadCenterMarks.Gs point = geometry.Point.Body;
                point.G(330, placed);
                point.G(90, 0);
                point.P(10, at.X, at.Y, 0.0);
                BoundedLine(geometry.Own.Body, dependency, from, to);
                geometry.Start = Implicit(geometry, 0, "AcPointCurveConstraint", 0);
                geometry.End = Implicit(geometry, 1, "AcPointCurveConstraint", 0);
                Node end =
                    (at - from).Length <= 1E-6 ? geometry.Start
                    : (at - to).Length <= 1E-6 ? geometry.End
                    : null;
                Node tie = NewNode(end != null ? "AcPointCoincidenceConstraint" : "AcPointCurveConstraint", 0);
                Plain(tie, 1, 0);

                if (end != null)
                {
                    Tie(tie, end, geometry.Point);
                }
                else
                {
                    Tie(tie, geometry.Own, geometry.Point);
                }
            }

            private static double Dot(GeoVector2 a, GeoVector2 b) => a.X * b.X + a.Y * b.Y;

            private double WordsWide(DxfEntity entity)
            {
                double wide = 0.0;
                double height = 1.0;
                int letters = 1;

                if (entity is DxfMText mtext)
                {
                    wide = mtext.Width > 0.0 ? mtext.Width : mtext.ActualWidth;
                    height = mtext.TextHeight;
                    letters = mtext.Text.Length;
                }
                else if (entity is DxfDBText text)
                {
                    wide = WidthOf?.Invoke(text) ?? 0.0;
                    height = text.Height;
                    letters = text.TextString.Length;
                }

                // A text of no words still has a direction.
                return wide > 0.0 ? wide : Math.Max(1.0, 0.6 * height * letters);
            }

            // A spline as AutoCAD 2021 writes it: its degree, knots, weights and control points, and a point of the kind 4
            // for each control point.
            private void SplineNodes(Geometry geometry, DxfSpline spline, double[] v)
            {
                DxfNurbsData data = spline.NurbsData;
                CadCenterMarks.Gs g = geometry.Own.Body;
                g.G(70, 0);
                g.G(70, 0);
                g.G(90, data.Degree);
                g.G(40, 0.0);
                int count = v.Length / 2;
                IReadOnlyList<double> knots = data.GetKnots();
                IReadOnlyList<double> weights = data.GetWeights();
                Sized(g, knots?.Count ?? 0);

                foreach (double knot in knots ?? Array.Empty<double>())
                {
                    g.G(40, knot);
                }

                Sized(g, weights?.Count ?? 0);

                foreach (double weight in weights ?? Array.Empty<double>())
                {
                    g.G(40, weight);
                }

                Sized(g, count);

                for (int i = 0; i < count; i++)
                {
                    g.P(10, v[2 * i], v[2 * i + 1], 0.0);
                }

                g.G(90, count);

                for (int i = 0; i < count; i++)
                {
                    Node point = NewNode("AcConstrainedImplicitPoint", 1);
                    point.Body.G(330, "0");
                    point.Body.G(90, 0);
                    point.Body.G(280, 4);
                    point.Body.G(90, i);
                    point.Body.G(90, geometry.Own.Id);
                    g.G(90, point.Id);

                    if (i == 0)
                    {
                        geometry.Start = point;
                    }
                    else if (i == count - 1)
                    {
                        geometry.End = point;
                    }
                }
            }

            // How many an array of a node holds, has room for and grows by.
            private static void Sized(CadCenterMarks.Gs g, int count)
            {
                g.G(90, count);
                g.G(90, count == 0 ? 0 : Math.Max(8, count));
                g.G(90, 8);
            }

            // What a constraint of direction ties: the object's node, and for an ellipse the line on its major axis, as
            // AutoCAD 2021 writes it; tied to the ellipse's own node, AutoCAD drops the whole network.
            private Node DirectionOf(CadRef r)
            {
                Geometry geometry = GeometryOf(r);
                return geometry.Shape.Kind == CadShapeKind.Ellipse
                    ? geometry.Axis ?? (geometry.Axis = AxisOf(r, geometry))
                    : geometry.Own;
            }

            // The helper line from one end of the major axis to the other, held to the ellipse by a dependency of its own: each
            // end is a point on the ellipse at a help parameter, pi at its start and 0 at its end.
            private Node AxisOf(CadRef r, Geometry ellipse)
            {
                double[] v = ellipse.Shape.Values;
                // The major axis of an ellipse; -91 is its minor one.
                string dependency = AddGeomDependency(r, (6, -90));
                var axis = new Geometry { Own = NewNode("AcConstrainedBoundedLine", 1) };
                double mx = v[2] - v[0];
                double my = v[3] - v[1];
                BoundedLine(axis.Own.Body, dependency, new GeoPoint2(v[0] - mx, v[1] - my), new GeoPoint2(v[2], v[3]));
                Node start = Implicit(axis, 0, "AcPointCurveConstraint", 0);
                Node end = Implicit(axis, 1, "AcPointCurveConstraint", 0);

                foreach ((Node point, double at) in new[] { (end, 0.0), (start, Math.PI) })
                {
                    Node held = NewNode("AcPointCurveConstraint", 0);
                    held.Body.G(90, 0);
                    held.Body.G(290, 1);
                    held.Body.G(290, 0);
                    Node parameter = NewNode("AcHelpParameter", 4);
                    parameter.Body.G(40, at);
                    parameter.Body.G(290, 1);
                    Tie(held, point, ellipse.Own);
                    parameter.Links.Add(ellipse.Own.Id);
                    ellipse.Own.Links.Add(parameter.Id);
                    Tie(held, parameter);
                }

                return axis.Own;
            }

            private static void BoundedLine(CadCenterMarks.Gs g, string dependency, GeoPoint2 p, GeoPoint2 q)
            {
                double length = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
                double dx = length > 1E-12 ? (q.X - p.X) / length : 1.0;
                double dy = length > 1E-12 ? (q.Y - p.Y) / length : 0.0;
                g.G(330, dependency);
                g.G(90, 0);
                g.P(10, p.X, p.Y, 0.0);
                g.P(10, dx, dy, 0.0);
                g.G(290, 0);
                g.P(10, p.X, p.Y, 0.0);
                g.P(11, q.X, q.Y, 0.0);
            }

            /// <summary>An implicit point of a geometry and the constraint that holds it to its object.</summary>
            private Node Implicit(Geometry owner, int type, string holder, int second = 1)
            {
                Node point = NewNode("AcConstrainedImplicitPoint", 1);
                point.Body.G(330, "0");
                point.Body.G(90, 0);
                point.Body.G(280, type);
                point.Body.G(90, -1);
                point.Body.G(90, owner.Own.Id);
                Node held = NewNode(holder, 0);
                held.Body.G(90, 0);
                held.Body.G(290, 1);
                held.Body.G(290, second);
                Tie(held, point, owner.Own);
                return point;
            }

            /// <summary>The point of a part of a geometry: its start, end, middle or centre, the middle made where first asked for.</summary>
            private Node PointOf(CadRef r)
            {
                Geometry geometry = GeometryOf(r);

                switch (r.Part)
                {
                    case CadPart.Start:
                        // The start of a text is the point it is held by, not the start of the line of its words.
                        return geometry.Point ?? geometry.Start;
                    case CadPart.End:
                        return geometry.End;
                    case CadPart.Center:
                        return geometry.Center;
                    default:
                        if (geometry.Mid == null)
                        {
                            // AutoCAD 2021 holds a middle point to the curve as well as to its middle.
                            geometry.Mid = Implicit(geometry, 2, "AcPointCurveConstraint");
                            Node middle = NewNode("AcMidPointConstraint", 0);
                            Plain(middle, 1);
                            Tie(middle, geometry.Mid, geometry.Own);
                        }

                        return geometry.Mid;
                }
            }

            /// <summary>
            /// A polyline's segments are joined where they meet: a segment made after its neighbour is held to it by a coincident
            /// constraint AutoCAD marks as its own (the first flag 1), which a constraint of the user's is not.
            /// </summary>
            private void JoinPolyline(CadRef r, CadShape shape)
            {
                if (shape.Kind != CadShapeKind.Polyline)
                {
                    return;
                }

                int count = shape.Segments;

                // The segment before and the one after. Which is which is not told from their numbers: of a polyline of two
                // segments the one after the first is also the one before it going round, and a later segment made first
                // was held by the wrong ends, which AutoCAD 2021's AUDIT counts as an error in a DWG.
                foreach (
                    (int neighbour, bool before) in new[]
                    {
                        (r.Segment - 1 < 0 && shape.Closed ? count - 1 : r.Segment - 1, true),
                        (r.Segment + 1 < count ? r.Segment + 1 : (shape.Closed ? 0 : -1), false),
                    }
                )
                {
                    if (neighbour < 0 || neighbour == r.Segment)
                    {
                        continue;
                    }

                    string other = r.Handle.ToUpperInvariant() + "#" + neighbour.ToString(CultureInfo.InvariantCulture);

                    if (!_geometry.TryGetValue(other, out Geometry near))
                    {
                        continue;
                    }

                    Geometry mine = _geometry[KeyOf(r)];
                    Node joined = NewNode("AcPointCoincidenceConstraint", 0);
                    joined.Body.G(90, 0);
                    joined.Body.G(290, 1);
                    joined.Body.G(290, 1);

                    if (before)
                    {
                        Tie(joined, near.End, mine.Start);
                    }
                    else
                    {
                        // The one made first is named first, as AutoCAD 2021 names them.
                        Tie(joined, near.Start, mine.End);
                    }
                }
            }

            private Node Datum(bool horizontal)
            {
                if (horizontal && _datumX != null)
                {
                    return _datumX;
                }

                if (!horizontal && _datumY != null)
                {
                    return _datumY;
                }

                // Both datum lines are made together, the x axis first, as AutoCAD 2021 makes them.
                _datumX = NewDatum(true);
                _datumY = NewDatum(false);
                return horizontal ? _datumX : _datumY;
            }

            private Node NewDatum(bool horizontal)
            {
                Node datum = NewNode("AcConstrainedDatumLine", 0);
                datum.Body.G(330, "0");
                datum.Body.G(90, 0);
                datum.Body.P(10, 0.0, 0.0, 0.0);
                datum.Body.P(10, horizontal ? 1.0 : 0.0, horizontal ? 0.0 : 1.0, 0.0);
                return datum;
            }

            /// <summary>Makes the nodes of what a constraint ties before the constraint's own, as AutoCAD numbers them.</summary>
            private void Prepare(IEnumerable<CadRef> refs)
            {
                foreach (CadRef r in refs)
                {
                    if (r.IsPoint)
                    {
                        PointOf(r);
                    }
                    else
                    {
                        GeometryOf(r);
                    }
                }
            }

            private void AddGeometric(CadGeoConstraint c)
            {
                Prepare(c.Refs);

                switch (c.Kind)
                {
                    case CadGeoKind.Coincident:
                    {
                        Node n = NewNode("AcPointCoincidenceConstraint", 0);
                        Plain(n, 0);
                        Tie(n, PointOf(c.Refs[0]), PointOf(c.Refs[1]));
                        break;
                    }

                    case CadGeoKind.PointOnCurve:
                    {
                        Node n = NewNode("AcPointCurveConstraint", 0);
                        Plain(n, 0);
                        Tie(n, PointOf(c.Refs[0]), GeometryOf(c.Refs[1]).Own);
                        break;
                    }

                    case CadGeoKind.Fix:
                    {
                        Node n = NewNode("AcFixedConstraint", 0);
                        Plain(n, 0);
                        Node held = c.Refs[0].IsPoint ? PointOf(c.Refs[0]) : GeometryOf(c.Refs[0]).Own;
                        Tie(n, held);

                        // AutoCAD 2021 marks the point GCFIX holds.
                        if (held.Class == "AcConstrainedImplicitPoint")
                        {
                            held.Flags = 0;
                        }

                        break;
                    }

                    case CadGeoKind.Horizontal:
                    case CadGeoKind.Vertical:
                    {
                        bool horizontal = c.Kind == CadGeoKind.Horizontal;

                        if (c.Refs.Count == 1)
                        {
                            Node tiedTo = DirectionOf(c.Refs[0]);
                            Node datum = Datum(horizontal);
                            Node n = NewNode(horizontal ? "AcHorizontalConstraint" : "AcVerticalConstraint", 0);
                            Plain(n, 0);
                            n.Body.G(90, datum.Id);
                            Tie(n, tiedTo);
                            break;
                        }

                        Node first = PointOf(c.Refs[0]);
                        Node second = PointOf(c.Refs[1]);
                        Node dat = Datum(horizontal);
                        Node through = NewNode("AcConstrained2PointsConstructionLine", 0);
                        CadShape s = _shapes[c.Refs[0].Handle];
                        GeoPoint2 at = CadConstraintShapes.PointOf(s, c.Refs[0]) ?? default;
                        through.Body.G(330, "0");
                        through.Body.G(90, 0);
                        through.Body.P(10, at.X, at.Y, 0.0);
                        through.Body.P(10, horizontal ? 1.0 : 0.0, horizontal ? 0.0 : 1.0, 0.0);

                        foreach (Node end in new[] { first, second })
                        {
                            Node held = NewNode("AcPointCurveConstraint", 0);
                            Plain(held, 1);
                            Tie(held, end, through);
                        }

                        Node tied = NewNode(horizontal ? "AcHorizontalConstraint" : "AcVerticalConstraint", 0);
                        Plain(tied, 0);
                        tied.Body.G(90, dat.Id);
                        Tie(tied, first, second);
                        break;
                    }

                    case CadGeoKind.Symmetric:
                    {
                        Node n = NewNode("AcSymmetricConstraint", 0);
                        Plain(n, 0);
                        bool points = c.Refs[0].IsPoint;
                        Tie(
                            n,
                            points ? PointOf(c.Refs[0]) : GeometryOf(c.Refs[0]).Own,
                            points ? PointOf(c.Refs[1]) : GeometryOf(c.Refs[1]).Own,
                            DirectionOf(c.Refs[2])
                        );
                        break;
                    }

                    case CadGeoKind.Smooth:
                    {
                        Node n = NewNode("AcG2SmoothConstraint", 0);
                        Plain(n, 0);
                        Tie(n, PointOf(c.Refs[0]), PointOf(c.Refs[1]));
                        break;
                    }

                    default:
                    {
                        string cls;

                        switch (c.Kind)
                        {
                            case CadGeoKind.Collinear:
                                cls = "AcColinearConstraint";
                                break;
                            case CadGeoKind.Concentric:
                                cls = "AcConcentricConstraint";
                                break;
                            case CadGeoKind.Parallel:
                                cls = "AcParallelConstraint";
                                break;
                            case CadGeoKind.Perpendicular:
                                cls = "AcPerpendicularConstraint";
                                break;
                            case CadGeoKind.Tangent:
                                cls = "AcTangentConstraint";
                                break;
                            case CadGeoKind.EqualLength:
                                cls = "AcEqualLengthConstraint";
                                break;
                            default:
                                cls = "AcEqualRadiusConstraint";
                                break;
                        }

                        bool directions =
                            c.Kind == CadGeoKind.Collinear
                            || c.Kind == CadGeoKind.Parallel
                            || c.Kind == CadGeoKind.Perpendicular;
                        Node one = directions ? DirectionOf(c.Refs[0]) : GeometryOf(c.Refs[0]).Own;
                        Node two = directions ? DirectionOf(c.Refs[1]) : GeometryOf(c.Refs[1]).Own;
                        Node n = NewNode(cls, 0);
                        Plain(n, 0);
                        Tie(n, one, two);
                        break;
                    }
                }
            }

            /// <summary>The groups every constraint node has: a 90, and two flags, the first 1 where AutoCAD made the constraint itself and the second 0 for a reference constraint.</summary>
            private static void Plain(Node n, int own, int active = 1)
            {
                n.Body.G(90, 0);
                n.Body.G(290, own);
                n.Body.G(290, active);
            }

            private Node NodeFor(CadRef r) => r.IsPoint ? PointOf(r) : GeometryOf(r).Own;

            private Node AddDimensional(CadDimConstraint c)
            {
                // The segments of an angle of three points on one polyline are written from the last to the first, as
                // AutoCAD 2021 writes them; from the first, it turns another point than the one picked third.
                if (
                    c.Kind == CadDimKind.Angular
                    && c.Refs.Count == 3
                    && c.Refs.All(r =>
                        r.Segment >= 0 && string.Equals(r.Handle, c.Refs[0].Handle, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    foreach (CadRef r in c.Refs.OrderByDescending(r => r.Segment))
                    {
                        GeometryOf(r);
                    }
                }

                Prepare(c.Refs);
                CadParameter parameter = _parameters[c.Name];
                DxfItem variable = _variableItems[c.Name];
                string valueDependency = AddValueDependency(
                    variable.Handle,
                    _group.Handle,
                    parameter.Value,
                    parameter.Expression,
                    0,
                    c.IsReference
                );
                string dimensionDependency = c.DimensionHandle == null ? "0" : AddDimensionDependency(c);
                int active = c.IsReference ? 0 : 1;
                Node n;

                switch (c.Kind)
                {
                    case CadDimKind.Horizontal:
                    case CadDimKind.Vertical:
                    case CadDimKind.Aligned:
                        n = NewNode("AcDistanceConstraint", 0);
                        Plain(n, 0, active);
                        n.Body.G(340, valueDependency);
                        n.Body.G(340, dimensionDependency);

                        if (c.Kind == CadDimKind.Aligned)
                        {
                            n.Body.G(280, 0);
                        }
                        else
                        {
                            n.Body.G(280, 1);
                            double s = c.Direction >= 0 ? -1.0 : 1.0;
                            n.Body.P(
                                10,
                                c.Kind == CadDimKind.Horizontal ? s : 0.0,
                                c.Kind == CadDimKind.Vertical ? s : 0.0,
                                0.0
                            );
                        }

                        Tie(n, NodeFor(c.Refs[0]), NodeFor(c.Refs[1]));
                        break;
                    case CadDimKind.Angular:
                        if (c.Refs.Count == 3)
                        {
                            foreach (CadRef end in ArmEnds(c, _shapes[c.Refs[0].Handle]))
                            {
                                ArmLine(c.Refs[0], end);
                            }

                            n = NewNode("Ac3PointAngleConstraint", 0);
                            Plain(n, 0, active);
                            n.Body.G(340, valueDependency);
                            n.Body.G(340, dimensionDependency);
                            n.Body.G(280, ThreePointSectorOf(c));
                            Tie(n, PointOf(c.Refs[0]), PointOf(c.Refs[1]), PointOf(c.Refs[2]));
                            break;
                        }

                        n = NewNode("AcAngleConstraint", 0);
                        Plain(n, 0, active);
                        n.Body.G(340, valueDependency);
                        n.Body.G(340, dimensionDependency);
                        n.Body.G(280, SectorOf(c));
                        Tie(n, GeometryOf(c.Refs[0]).Own, GeometryOf(c.Refs[1]).Own);
                        break;
                    default:
                        n = NewNode("AcRadiusDiameterConstraint", 0);
                        Plain(n, 0, active);
                        n.Body.G(340, valueDependency);
                        n.Body.G(340, dimensionDependency);
                        n.Body.G(280, c.Kind == CadDimKind.Diameter ? 1 : 0);
                        Tie(n, GeometryOf(c.Refs[0]).Own);
                        break;
                }

                return n;
            }

            // The line from the vertex of an angle of three points to one of its ends.
            private void ArmLine(CadRef vertex, CadRef end)
            {
                Node from = PointOf(vertex);
                Node to = PointOf(end);
                Node arm = NewNode("AcConstrained2PointsConstructionLine", 0);
                GeoPoint2 v = CadConstraintShapes.PointOf(_shapes[vertex.Handle], vertex) ?? default;
                GeoPoint2 e = CadConstraintShapes.PointOf(_shapes[end.Handle], end) ?? default;
                arm.Body.G(330, "0");
                arm.Body.G(90, 0);
                arm.Body.P(10, v.X, v.Y, 0.0);
                arm.Body.P(10, e.X - v.X, e.Y - v.Y, 0.0);

                foreach (Node point in new[] { from, to })
                {
                    Node held = NewNode("AcPointCurveConstraint", 0);
                    Plain(held, 1);
                    Tie(held, point, arm);
                }
            }

            // The sector of an angle as AutoCAD 2021 writes it for lines of 0 and 45 degrees: 0 for 45 from the first to the
            // second, 1 for 135, 2 for 45 with the slanting line picked first, 3 for 135 so. Its AUDIT erases the dimension of
            // a constraint that says another.
            private static int SectorOf(CadDimConstraint c) =>
                c.Direction switch
                {
                    -2 => 1,
                    -1 => 2,
                    2 => 3,
                    _ => 0,
                };

            // The sector of an angle of three points: as that of two lines, 0 counterclockwise and 2 clockwise, but 3 and 1
            // where one of its two rays, along a straight segment of the polyline all three points are on, runs against the
            // segment (the point is its start, the vertex its end). AutoCAD 2021 writes 1 for the corner of an L measured
            // clockwise; with 2 it drops the constraint of a DXF and reports the one of a DWG.
            private int ThreePointSectorOf(CadDimConstraint c)
            {
                CadShape shape = _shapes[c.Refs[0].Handle];

                if (shape.Kind != CadShapeKind.Polyline || !c.Refs.TrueForAll(r => r.Handle == c.Refs[0].Handle))
                {
                    return SectorOf(c);
                }

                // A ray drawn as a construction line runs from the vertex to its point, against nothing.
                List<CadRef> arms = ArmEnds(c, shape).ToList();

                bool Against(CadRef end)
                {
                    if (arms.Contains(end))
                    {
                        return false;
                    }

                    GeoPoint2? vertex = CadConstraintShapes.PointOf(shape, c.Refs[0]);
                    GeoPoint2? point = CadConstraintShapes.PointOf(shape, end);

                    for (int i = 0; vertex.HasValue && point.HasValue && i < shape.Segments; i++)
                    {
                        var a = new GeoPoint2(shape.Values[2 * i], shape.Values[2 * i + 1]);
                        int next = (i + 1) % shape.Vertices;
                        var b = new GeoPoint2(shape.Values[2 * next], shape.Values[2 * next + 1]);

                        if (!shape.IsArc(i) && (a - point.Value).Length <= 1E-9 && (b - vertex.Value).Length <= 1E-9)
                        {
                            return true;
                        }
                    }

                    return false;
                }

                bool clockwise = c.Direction < 0;
                return Against(c.Refs[1]) != Against(c.Refs[2]) ? (clockwise ? 1 : 3)
                    : clockwise ? 2
                    : 0;
            }

            #endregion

            #region Dependencies

            private static void Dependency(
                CadCenterMarks.Gs g,
                string owner,
                bool[] flags,
                int status,
                string target,
                string previous,
                string next,
                string body,
                int order,
                int priority
            )
            {
                g.G(330, owner);
                g.G(100, "AcDbAssocDependency");
                g.G(90, 2);
                g.G(90, status);

                foreach (bool flag in flags)
                {
                    g.G(290, flag ? 1 : 0);
                }

                g.G(90, priority);
                g.G(330, target);
                g.G(290, 0);
                g.G(330, previous);
                g.G(330, next);
                g.G(360, body);
                g.G(90, order);
            }

            // A part of an object a constraint names by two numbers: the major axis of an ellipse, the point of a text or the
            // line of its words.
            private string AddGeomDependency(CadRef r, (int Kind, int Index)? part = null)
            {
                DxfEntity entity = _entityOf(r.Handle);

                if (r.Segment >= 0)
                {
                    EnsureVertexIds(_file, entity);
                }

                string previous = LastDependency(entity);
                var g = new CadCenterMarks.Gs();
                Dependency(
                    g,
                    _group.Handle,
                    new[] { true, true, true, true },
                    0,
                    r.Handle,
                    previous,
                    "0",
                    "0",
                    ++_order,
                    -10000
                );
                g.G(100, "AcDbAssocGeomDependency");
                g.G(90, 0);
                g.G(290, 1);

                if (r.Segment >= 0)
                {
                    // The vertices with no identifier are given one, as AutoCAD 2021 numbers those of a side it constrains.
                    int[] ids = ((DxfPolyline)entity).IdentifyVertices();
                    int count = ids.Length;
                    g.G(1, "AcDbAssocEdgePersSubentId");
                    g.G(90, 0);
                    g.G(90, ids[r.Segment]);
                    g.G(90, ids[(r.Segment + 1) % count]);
                }
                else if (part != null)
                {
                    g.G(1, "AcDbAssocSimplePersSubentId");
                    g.G(90, 1);
                    g.G(90, part.Value.Kind);
                    g.G(90, part.Value.Index);
                    g.G(290, 0);
                }
                else
                {
                    g.G(1, "AcDbAssocSingleEdgePersSubentId");
                }

                g.G(290, 0);
                DxfItem made = _file.AddObject("ACDBASSOCGEOMDEPENDENCY", null, g.Emit);
                Chain(previous, made.Handle);
                _file.SetReactor(entity.Item, made.Handle, true);
                _dependencies.Add(made.Handle);
                return made.Handle;
            }

            private string AddValueDependency(
                string target,
                string owner,
                double value,
                string expression,
                int order,
                bool isReference = false
            )
            {
                string previous = "0";
                bool byGroup = order <= 0;

                if (_owned.TryGetValue(NameOf(target), out List<string> before) && before.Count > 0)
                {
                    previous = before[before.Count - 1];
                }

                var g = new CadCenterMarks.Gs();
                Dependency(
                    g,
                    owner,
                    isReference ? new[] { false, true, true, true } : new[] { true, false, true, true },
                    0,
                    target,
                    previous,
                    "0",
                    "0",
                    byGroup ? ++_order : order,
                    0
                );
                g.G(100, "AcDbAssocValueDependency");
                g.G(90, 0);
                g.G(1, string.Empty);
                Number(g, value, expression);
                DxfItem made = _file.AddObject("ACDBASSOCVALUEDEPENDENCY", null, g.Emit);
                Chain(previous, made.Handle);

                if (_owned.TryGetValue(NameOf(target), out List<string> list))
                {
                    list.Add(made.Handle);
                }

                _file.SetReactor(_file.ObjectItem(target), made.Handle, true);

                if (byGroup)
                {
                    _dependencies.Add(made.Handle);
                }

                return made.Handle;
            }

            private string NameOf(string variableHandle) =>
                _nameOf.TryGetValue(variableHandle, out string name) ? name : string.Empty;

            private string AddDimensionDependency(CadDimConstraint c)
            {
                DxfEntity dimension = _entityOf(c.DimensionHandle);
                DxfItem dependency = _file.AddObject("ACDBASSOCDEPENDENCY", null, b =>
                {
                    b.Group(330, _group.Handle);
                    b.Group(100, "AcDbAssocDependency");
                });
                string text = (dimension as DxfDimension)?.DimensionText ?? string.Empty;
                DxfItem body = _file.AddObject("ASSOCDIMDEPENDENCYBODY", null, b =>
                {
                    b.Group(330, dependency.Handle);
                    b.Group(100, "AcDbAssocDependencyBody");
                    b.Group(90, "1");
                    b.Group(100, "AcDbImpAssocDimDependencyBodyBase");
                    b.Group(90, "1");
                    b.Group(1, text);
                    b.Group(100, "AcDbAssocDimDependencyBody");
                    b.Group(90, "1");
                });
                var g = new CadCenterMarks.Gs();
                g.G(5, dependency.Handle);
                Dependency(
                    g,
                    _group.Handle,
                    new[] { false, true, true, true },
                    0,
                    c.DimensionHandle,
                    "0",
                    "0",
                    body.Handle,
                    ++_order,
                    0
                );
                _file.ReplaceTail(dependency, 0, g);

                if (dimension != null)
                {
                    _file.SetReactor(dimension.Item, dependency.Handle, true);
                }

                _dependencies.Add(dependency.Handle);
                return dependency.Handle;
            }

            /// <summary>The last dependency on an object, which a new one follows in the chain; "0" where there is none.</summary>
            private string LastDependency(DxfEntity entity)
            {
                string last = "0";

                foreach (string reactor in entity.GetPersistentReactorIds())
                {
                    if (
                        _file.ObjectItem(reactor) is DxfItem item
                        && !item.IsRemoved
                        && item.Type == "ACDBASSOCGEOMDEPENDENCY"
                    )
                    {
                        last = item.Handle;
                    }
                }

                return last;
            }

            /// <summary>Makes a dependency the next of the one before it in a chain.</summary>
            private void Chain(string previous, string made)
            {
                if (previous != "0" && _file.ObjectItem(previous) is DxfItem before)
                {
                    int at = CadCenterMarks.Start(before.Groups, "AcDbAssocDependency");

                    if (at >= 0)
                    {
                        _file.SetValueAt(before, at + 10, made);
                    }
                }
            }

            private static void Number(CadCenterMarks.Gs g, double value, string expression)
            {
                if (IsWhole(value, expression))
                {
                    g.G(90, (int)Math.Round(value));
                }
                else
                {
                    g.G(40, value);
                }
            }

            #endregion

            #region Records

            private void WriteGroup()
            {
                var g = new CadCenterMarks.Gs();
                g.G(5, _group.Handle);
                Hung(g, _group);
                g.G(330, _network.Handle);
                g.G(100, "AcDbAssocAction");
                g.G(90, 2);
                // The status of the action: 1 for one changed and waiting to be evaluated.
                g.G(90, _set.Unevaluated ? 1 : 0);
                g.G(330, _network.Handle);
                g.G(360, "0");
                g.G(90, CadCenterMarks.HighestIndex(_network) + _set.Parameters.Count + 1);
                g.G(90, _dependencies.Count);

                for (int i = 0; i < 5; i++)
                {
                    g.G(90, 0);
                }

                g.G(90, 2);
                g.G(70, 0);
                g.P(10, 0.0, 0.0, 0.0);
                g.P(10, 1.0, 0.0, 0.0);
                g.P(10, 0.0, 1.0, 0.0);
                g.G(360, "0");
                g.G(90, _dependencies.Count);

                foreach (string handle in _dependencies)
                {
                    g.G(360, handle);
                }

                int last = _nodes.Count == 0 ? 0 : _nodes[_nodes.Count - 1].Id;
                g.G(90, last);
                g.G(90, 0);
                g.G(90, 0);
                g.G(290, 0);
                g.G(90, _nodes.Count);

                foreach (Node node in _nodes)
                {
                    g.G(1, node.Class);
                    g.G(90, node.Id);
                }

                foreach (Node node in _nodes)
                {
                    g.G(90, node.Id);
                    g.G(90, node.Links.Count);

                    foreach (int link in node.Links)
                    {
                        g.G(90, link);
                    }

                    g.G(70, node.Flags);
                    g.AddRange(node.Body);
                }

                _file.ReplaceTail(_group, 0, InVersion(_group, g));
            }

            // The groups of an action as the drawing's version lays them out: AutoCAD 2021 cannot open a file of R2010 that
            // holds a constraint group as R2013 has it.
            private List<KeyValuePair<int, string>> InVersion(DxfItem action, List<KeyValuePair<int, string>> groups) =>
                CadCenterMarks.IsR2010(_file.Database)
                    ? DxfVersionConverter.ActionForm(action.Type, groups, 1024)
                    : groups;

            private void WriteVariables()
            {
                int index = CadCenterMarks.HighestIndex(_network);
                var made = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

                // A parameter made of others: a value dependency of its own on each name its expression reads, made for all
                // of them first, so that the tails written below name them and the reactors are put in after.
                foreach (CadParameter parameter in _set.Parameters)
                {
                    DxfItem item = _variableItems[parameter.Name];
                    var depends = new List<string>();

                    foreach (string name in CadConstraintExpression.NamesIn(parameter.Expression))
                    {
                        if (_variableItems.TryGetValue(name, out DxfItem read) && !ReferenceEquals(read, item))
                        {
                            CadParameter source = _parameters[name];
                            depends.Add(
                                AddValueDependency(
                                    read.Handle,
                                    item.Handle,
                                    source.Value,
                                    source.Expression,
                                    depends.Count + 1
                                )
                            );
                        }
                    }

                    made[parameter.Name] = depends;
                }

                foreach (CadParameter parameter in _set.Parameters)
                {
                    index++;
                    DxfItem item = _variableItems[parameter.Name];
                    List<string> depends = made[parameter.Name];
                    var g = new CadCenterMarks.Gs();
                    g.G(5, item.Handle);
                    Hung(g, item);
                    g.G(330, _network.Handle);
                    g.G(100, "AcDbAssocAction");
                    g.G(90, 2);
                    g.G(90, 0);
                    g.G(330, _network.Handle);
                    g.G(360, "0");
                    g.G(90, index);
                    g.G(90, depends.Count);

                    for (int i = 0; i < 5; i++)
                    {
                        g.G(90, 0);
                    }

                    g.G(100, "AcDbAssocVariable");
                    g.G(90, 2);
                    g.G(1, parameter.Name);
                    g.G(
                        1,
                        IsPlainNumber(parameter) && !IsWhole(parameter.Value, parameter.Expression) && !parameter.IsUser
                            ? Plain(parameter.Value)
                            : parameter.Expression
                    );
                    g.G(1, Evaluator);
                    g.G(1, string.Empty);
                    Number(g, parameter.Value, parameter.Expression);
                    g.G(290, 0);
                    g.G(290, 0);
                    g.G(90, depends.Count);

                    for (int i = 0; i < depends.Count; i++)
                    {
                        g.G(360, depends[i]);
                        g.G(90, i);
                    }

                    _file.ReplaceTail(item, 0, InVersion(item, g));
                }

                // The reactors of each variable, the dependencies on it: written after the tails, which replace them.
                foreach (CadParameter parameter in _set.Parameters)
                {
                    foreach (string dependency in _owned[parameter.Name])
                    {
                        _file.SetReactor(_variableItems[parameter.Name], dependency, true);
                    }
                }
            }

            // The groups an application hung on a record that is written over: its reactors and its extension dictionary.
            private static void Hung(CadCenterMarks.Gs g, DxfItem item)
            {
                bool braced = false;

                foreach (DxfTypedValue group in item.Groups)
                {
                    braced |= group.TypeCode == 102 && group.Value.Trim().StartsWith("{", StringComparison.Ordinal);

                    if (braced)
                    {
                        g.Add(new KeyValuePair<int, string>(group.TypeCode, group.Value));
                        braced = !(group.TypeCode == 102 && group.Value.Trim() == "}");
                    }
                }
            }

            private static bool IsPlainNumber(CadParameter parameter) =>
                string.IsNullOrEmpty(parameter.Expression)
                || double.TryParse(parameter.Expression, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

            private static string Plain(double value) =>
                Math.Round(value, 10).ToString("0.##########", CultureInfo.InvariantCulture);

            #endregion
        }
    }
}
