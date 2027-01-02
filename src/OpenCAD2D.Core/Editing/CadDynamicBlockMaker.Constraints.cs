using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// The constraints of a spec: <c>constraints</c> (geometric), <c>constraintParameters</c> and <c>userParameters</c> of
    /// <c>make_dynamic</c> and <c>change_dynamic</c>, written by the library's <c>Add*</c> calls, and read back as a spec takes
    /// them. A reference names an entity of the block by its index and the part of it: <c>{"entity": 0, "vertex": 1}</c>.
    /// </summary>
    internal static partial class CadDynamicBlockMaker
    {
        private const string ReferenceForm =
            "a reference is {\"entity\": 0} (the entity itself), {\"entity\": 0, \"at\": \"start\", \"end\", \"middle\" or \"centre\"}, {\"entity\": 0, \"vertex\": 1} or {\"entity\": 0, \"segment\": 0} of a polyline"; // not translated: what the MCP server and Remote read

        private sealed class RefSpec
        {
            public int Entity;
            public string At;
            public int? Vertex;
            public int? Segment;
        }

        private sealed class GeometricSpec
        {
            public string Where;
            public DxfGeometricConstraintType Type;
            public List<RefSpec> On;
        }

        private sealed class HeldSpec
        {
            public string Where;
            public DxfConstraintParameterType Type;
            public string Name;
            public string Description;
            public string Expression;
            public List<RefSpec> On;
            public double Offset;
            public int Grips = 1;
            public SetSpec Set;
            public bool Show = true;
        }

        private sealed class UserSpec
        {
            public string Where;
            public DxfUserParameterType Type;
            public string Name;
            public string Description;
            public string Value;
            public bool Show = true;
        }

        private static GeometricSpec ReadGeometric(JsonObject o, string where)
        {
            CheckKeys(o, where, "type", "on");
            string word = Line(o, "type", where, "the kind of constraint"); // not translated: what the MCP server and Remote read

            if (
                !Enum.TryParse(word, true, out DxfGeometricConstraintType type)
                || !Enum.IsDefined(typeof(DxfGeometricConstraintType), type)
                || type == DxfGeometricConstraintType.Symmetric
            )
            {
                throw new ArgumentException(
                    where
                        + " has the type "
                        + word
                        + ": a geometric constraint is coincident, horizontal, vertical, parallel, perpendicular, collinear, equal, tangent, concentric or fix."
                );
            }

            return new GeometricSpec
            {
                Where = where + " (" + word + ")",
                Type = type,
                On = ReadReferences(o, where),
            };
        }

        private static HeldSpec ReadHeld(JsonObject o, string where)
        {
            CheckKeys(
                o,
                where,
                "type",
                "name",
                "on",
                "expression",
                "description",
                "offset",
                "grips",
                "valueSet",
                "showProperties",
                // As get_block tells them: the value is taken where no expression is, the points are where on stands.
                "value",
                "basePoint",
                "endPoint"
            );
            string word = Line(o, "type", where, "the kind of constraint parameter"); // not translated: what the MCP server and Remote read
            DxfConstraintParameterType type;

            switch (Normal(word))
            {
                case "horizontal":
                    type = DxfConstraintParameterType.Horizontal;
                    break;
                case "vertical":
                    type = DxfConstraintParameterType.Vertical;
                    break;
                case "aligned":
                    type = DxfConstraintParameterType.Aligned;
                    break;
                case "angular":
                    type = DxfConstraintParameterType.Angular;
                    break;
                case "radial":
                    type = DxfConstraintParameterType.Radial;
                    break;
                case "diameter":
                case "diametric":
                    type = DxfConstraintParameterType.Diametric;
                    break;
                default:
                    throw new ArgumentException(
                        where
                            + " has the type "
                            + word
                            + ": a constraint parameter is horizontal, vertical, aligned, angular, radial or diameter."
                    );
            }

            var held = new HeldSpec
            {
                Type = type,
                Name = Line(o, "name", where, "its name, as d1"), // not translated: what the MCP server and Remote read
                Description = o.GetString("description") ?? string.Empty,
                Expression = Given(o, "expression", where) ?? Given(o, "value", where),
                On = ReadReferences(o, where),
                Set = Set(o, "valueSet", where),
            };
            held.Where = where + " (" + held.Name + ")";
            int points =
                type == DxfConstraintParameterType.Angular ? 3
                : type == DxfConstraintParameterType.Radial || type == DxfConstraintParameterType.Diametric ? 1
                : 2;

            if (held.On.Count != points)
            {
                throw new ArgumentException(
                    held.Where
                        + " takes "
                        + points.ToString(CultureInfo.InvariantCulture)
                        + (points == 1 ? " reference" : " references")
                        + " in on"
                        + (points == 3 ? ", the vertex first." : ".")
                );
            }

            // The arc of an angle stands a distance above nought from its vertex.
            held.Offset = type == DxfConstraintParameterType.Angular ? 10.0 : 0.0;

            if (o.ContainsKey("offset"))
            {
                held.Offset = Number(o, "offset", held.Where, "how far the dimension line stands off"); // not translated: what the MCP server and Remote read
            }

            if (o.ContainsKey("grips"))
            {
                held.Grips = GripsOf(o, held.Where);
            }

            held.Show = Flag(o, "showProperties", held.Where);
            return held;
        }

        private static int GripsOf(JsonObject o, string where)
        {
            double grips = Number(o, "grips", where, "0, 1 or 2");
            return grips == 0.0 || grips == 1.0 || grips == 2.0
                ? (int)grips
                : throw new ArgumentException(where + ": grips is 0, 1 or 2.");
        }

        private static UserSpec ReadUser(JsonObject o, string where)
        {
            CheckKeys(o, where, "type", "name", "value", "expression", "description", "showProperties");
            string name = Line(o, "name", where, "its name, as Gap"); // not translated: what the MCP server and Remote read
            where += " (" + name + ")";
            string word = o.GetString("type") ?? "real";
            DxfUserParameterType type;

            switch (Normal(word))
            {
                case "real":
                    type = DxfUserParameterType.Real;
                    break;
                case "distance":
                    type = DxfUserParameterType.Distance;
                    break;
                case "area":
                    type = DxfUserParameterType.Area;
                    break;
                case "volume":
                    type = DxfUserParameterType.Volume;
                    break;
                case "angle":
                    type = DxfUserParameterType.Angle;
                    break;
                case "string":
                    type = DxfUserParameterType.Text;
                    break;
                default:
                    throw new ArgumentException(
                        where
                            + " has the type "
                            + word
                            + ": a user parameter is real, distance, area, volume, angle or string."
                    );
            }

            return new UserSpec
            {
                Where = where,
                Type = type,
                Name = name,
                Description = o.GetString("description") ?? string.Empty,
                Value = Given(o, "expression", where)
                    ?? Given(o, "value", where)
                    ?? (
                        type == DxfUserParameterType.Text
                            ? string.Empty
                            : throw new ArgumentException(where + " needs value (a number or an expression).")
                    ),
                Show = Flag(o, "showProperties", where),
            };
        }

        // A number or a text, as the text the library reads; null where the key is left out.
        private static string Given(JsonObject o, string key, string where)
        {
            object value = o.Get(key);

            switch (value)
            {
                case null:
                    return null;
                case string text:
                    return text;
                default:
                    return AsNumber(value, where + ": " + key + " is a number or an expression in a string.") // not translated: what the MCP server and Remote read
                        .ToString("R", CultureInfo.InvariantCulture);
            }
        }

        private static bool Flag(JsonObject o, string key, string where) =>
            o.Get(key) is bool flag ? flag
            : o.Get(key) == null ? true
            : throw new ArgumentException(where + ": " + key + " is true or false.");

        private static List<RefSpec> ReadReferences(JsonObject o, string where)
        {
            JsonArray list = ListOf(o, "on", where, "references");
            string bad = where + ": " + ReferenceForm + ".";

            if (list.Count == 0)
            {
                throw new ArgumentException(where + " needs on, a list of references: " + ReferenceForm + ".");
            }

            return list.Select(item =>
                {
                    if (!(item is JsonObject r))
                    {
                        throw new ArgumentException(bad);
                    }

                    CheckKeys(r, where + ", on,", "entity", "at", "vertex", "segment"); // not translated: what the MCP server and Remote read

                    if (new[] { "at", "vertex", "segment" }.Count(r.ContainsKey) > 1)
                    {
                        throw new ArgumentException(bad);
                    }

                    int Index(string key)
                    {
                        double number = Number(r, key, where, "an index from 0"); // not translated: what the MCP server and Remote read
                        return number >= 0 && number == Math.Floor(number) && number < int.MaxValue
                            ? (int)number
                            : throw new ArgumentException(bad);
                    }

                    return new RefSpec
                    {
                        Entity = Index("entity"),
                        At = r.ContainsKey("at") ? Normal(r.GetString("at")) : null,
                        Vertex = r.ContainsKey("vertex") ? Index("vertex") : (int?)null,
                        Segment = r.ContainsKey("segment") ? Index("segment") : (int?)null,
                    };
                })
                .ToList();
        }

        private static DxfConstraintReference[] ReferencesOf(List<RefSpec> on, string where, List<DxfEntity> entities)
        {
            CheckEntities(on.Select(r => r.Entity), where, entities.Count);
            return on.Select(r =>
                {
                    DxfEntity entity = entities[r.Entity];

                    if (r.Vertex.HasValue || r.Segment.HasValue)
                    {
                        DxfPolyline polyline =
                            entity as DxfPolyline
                            ?? throw new ArgumentException(
                                where
                                    + ": vertex and segment are of a polyline, and entity "
                                    + r.Entity
                                    + " is not one."
                            );
                        return r.Vertex.HasValue
                            ? DxfConstraintReference.Vertex(polyline, r.Vertex.Value)
                            : DxfConstraintReference.Segment(polyline, r.Segment.Value);
                    }

                    switch (r.At)
                    {
                        case null:
                            return DxfConstraintReference.Object(entity);
                        case "start":
                            return DxfConstraintReference.StartOf(entity);
                        case "end":
                            return DxfConstraintReference.EndOf(entity);
                        case "centre":
                        case "center":
                            return DxfConstraintReference.CentreOf(entity);
                        case "middle":
                            return entity is DxfLine line ? DxfConstraintReference.MiddleOf(line)
                                : entity is DxfArc arc ? DxfConstraintReference.MiddleOf(arc)
                                : throw new ArgumentException(
                                    where
                                        + ": the middle is of a line or an arc, and entity "
                                        + r.Entity
                                        + " is neither."
                                );
                        default:
                            throw new ArgumentException(where + ": " + ReferenceForm + ".");
                    }
                })
                .ToArray();
        }

        /// <summary>
        /// Writes the constraints of a spec: the geometric ones, the constraint parameters as the block measures, the user
        /// parameters, then the expressions of the constraint parameters, which may read any of them.
        /// </summary>
        private static void WriteConstraints(DxfBlockTableRecord block, Spec spec, List<DxfEntity> entities)
        {
            foreach (GeometricSpec g in spec.Constraints)
            {
                // Two sides of a polyline joined at their vertex, as get_block tells it: the library joins them itself.
                if (
                    g.Type == DxfGeometricConstraintType.Coincident
                    && g.On.Count == 2
                    && g.On[0].Vertex.HasValue
                    && g.On[0].Vertex == g.On[1].Vertex
                    && g.On[0].Entity == g.On[1].Entity
                )
                {
                    continue;
                }

                Guarded(g.Where, entities, () =>
                    block.AddGeometricConstraint(g.Type, ReferencesOf(g.On, g.Where, entities))
                );
            }

            foreach (HeldSpec h in spec.Held)
            {
                Guarded(h.Where, entities, () =>
                {
                    DxfBlockConstraintParameter made = CadBlockAuthoring.AddConstraintParameter(
                        block,
                        h.Type,
                        h.Name,
                        h.Description,
                        ReferencesOf(h.On, h.Where, entities),
                        h.Offset,
                        h.Set?.ToSet(h.Type == DxfConstraintParameterType.Angular),
                        h.Grips,
                        null
                    );

                    if (!h.Show)
                    {
                        Hide(block, made.Handle);
                    }
                });
            }

            foreach (UserSpec u in spec.Users)
            {
                Guarded(u.Where, entities, () =>
                {
                    if (CadParameters.TakenByAttribute(block, u.Name))
                    {
                        throw new ArgumentException("A parameter with that name already exists in the block.");
                    }

                    DxfBlockUserParameter made = block.AddUserParameter(u.Name, u.Type, u.Value, u.Description);

                    if (!u.Show)
                    {
                        Hide(block, made.NodeHandle);
                    }
                });
            }

            foreach (HeldSpec h in spec.Held.Where(h => !string.IsNullOrWhiteSpace(h.Expression)))
            {
                Guarded(h.Where, entities, () =>
                {
                    DxfBlockConstraintParameter p = HeldNamed(block, h.Name);
                    block.SetConstraintParameter(p, p.Name, p.Description, h.Expression, p.ValueSet, p.Grips);
                });
            }
        }

        private static void Hide(DxfBlockTableRecord block, string handle) =>
            DxfBlockAuthoring.SetShowProperties(
                DxfBlockAuthoring.Elements(block).First(e => e.Handle == handle),
                false
            );

        private static DxfBlockConstraintParameter HeldNamed(DxfBlockTableRecord block, string name) =>
            block.ConstraintParameters.FirstOrDefault(p =>
                string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
            );

        private static DxfBlockUserParameter UserNamed(DxfBlockTableRecord block, string name) =>
            block.UserParameters.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Takes the constraint parameters, the user parameters and the geometric constraints out of a block.</summary>
        private static void EraseConstraints(DxfBlockTableRecord block)
        {
            // What reads a user parameter goes first: the table, then the constraint parameters.
            if (block.ConstraintParameters.Count + block.UserParameters.Count > 0)
            {
                foreach (
                    DxfBlockElement table in DxfBlockAuthoring
                        .Elements(block)
                        .Where(e => e.Kind == DxfBlockElementKind.BlockTable)
                        .ToList()
                )
                {
                    DxfDynamicBlockWriter.Erase(block, table.Node);
                }
            }

            while (block.ConstraintParameters.Count > 0)
            {
                block.RemoveConstraintParameter(block.ConstraintParameters[0]);
            }

            while (block.UserParameters.Count > 0)
            {
                block.RemoveUserParameter(block.UserParameters[0]);
            }

            while (block.GeometricConstraints.Count > 0)
            {
                block.RemoveGeometricConstraint(block.GeometricConstraints[0]);
            }
        }

        /// <summary>The changes of edit_dynamic_block to a constraint parameter or a user parameter, or its removal; false for another name.</summary>
        private static bool ChangeVariable(DxfBlockTableRecord block, JsonObject change, string op, string where)
        {
            if (op == "remove" && change.ContainsKey("constraint"))
            {
                CheckKeys(change, where, "op", "constraint");
                double at = Number(change, "constraint", where, "the place in get_block's list of constraints, from 0"); // not translated: what the MCP server and Remote read

                if (at < 0 || at >= block.GeometricConstraints.Count || at != Math.Floor(at))
                {
                    throw new ArgumentException(
                        "The block has " + block.GeometricConstraints.Count + " geometric constraints, numbered from 0."
                    );
                }

                block.RemoveGeometricConstraint(block.GeometricConstraints[(int)at]);
                return true;
            }

            if ((op != "remove" && op != "change") || !(change.Get("name") is string name))
            {
                return false;
            }

            DxfBlockConstraintParameter held = HeldNamed(block, name);
            DxfBlockUserParameter user = held == null ? UserNamed(block, name) : null;

            if (held == null && user == null)
            {
                return false;
            }

            if (op == "remove")
            {
                CheckKeys(change, where, "op", "name");

                if (held != null)
                {
                    block.RemoveConstraintParameter(held);
                }
                else
                {
                    block.RemoveUserParameter(user);
                }

                return true;
            }

            if (held != null)
            {
                CheckKeys(
                    change,
                    where,
                    "op",
                    "name",
                    "rename",
                    "expression",
                    "description",
                    "valueSet",
                    "grips",
                    "showProperties"
                );
                string rename = change.ContainsKey("rename")
                    ? Line(change, "rename", where, "the new name") // not translated: what the MCP server and Remote read
                    : held.Name;
                DxfBlockConstraintParameter made = block.SetConstraintParameter(
                    held,
                    rename,
                    change.GetString("description") ?? held.Description,
                    Given(change, "expression", where) ?? held.Expression,
                    change.ContainsKey("valueSet")
                        ? Set(change, "valueSet", where)?.ToSet(held.Type == DxfConstraintParameterType.Angular)
                        : held.ValueSet,
                    change.ContainsKey("grips") ? GripsOf(change, where) : held.Grips
                );

                if (change.ContainsKey("showProperties"))
                {
                    DxfBlockAuthoring.SetShowProperties(
                        DxfBlockAuthoring.Elements(block).First(e => e.Handle == made.Handle),
                        Flag(change, "showProperties", where)
                    );
                }

                return true;
            }

            CheckKeys(change, where, "op", "name", "rename", "value", "expression", "description", "showProperties");
            string newName = change.ContainsKey("rename") ? Line(change, "rename", where, "the new name") : user.Name; // not translated: what the MCP server and Remote read

            if (newName != user.Name && CadParameters.TakenByAttribute(block, newName))
            {
                throw new ArgumentException("A parameter with that name already exists in the block.");
            }

            DxfBlockUserParameter set = block.SetUserParameter(
                user,
                newName,
                change.GetString("description") ?? user.Description,
                Given(change, "expression", where)
                    ?? Given(change, "value", where)
                    ?? (
                        // A constant has no expression to keep, and a text none but its value.
                        user.Type == DxfUserParameterType.Text
                        || user.Expression.Length == 0
                            ? Convert.ToString(user.Value, CultureInfo.InvariantCulture)
                            : user.Expression
                    )
            );

            if (change.ContainsKey("showProperties"))
            {
                DxfBlockAuthoring.SetShowProperties(
                    DxfBlockAuthoring.Elements(block).First(e => e.Handle == set.NodeHandle),
                    Flag(change, "showProperties", where)
                );
            }

            return true;
        }

        /// <summary>The names of the parameters of a block whose properties its references do not show.</summary>
        internal static HashSet<string> HiddenIn(DxfBlockTableRecord block) =>
            new HashSet<string>(
                DxfBlockAuthoring.Elements(block).Where(e => !e.ShowProperties).Select(e => e.Name),
                StringComparer.OrdinalIgnoreCase
            );

        /// <summary>
        /// What each constraint parameter of a block is on, by its name, as a spec takes it: the base and the end point, the
        /// vertex before them of an angle, or the arc or circle. One the constraints cannot be read for is left out.
        /// </summary>
        internal static IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object>>> MeasuredBy(
            DxfBlockTableRecord block,
            IReadOnlyDictionary<string, int> places
        )
        {
            var found = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object>>>(
                StringComparer.OrdinalIgnoreCase
            );
            if (block.ConstraintParameters.Count == 0)
            {
                return found;
            }

            Dictionary<string, DxfEntity> own = block
                .Where(e => !e.IsErased)
                .ToDictionary(e => e.Handle, StringComparer.OrdinalIgnoreCase);
            CadConstraintSet set = CadConstraintStore.Read(block.File, block, h =>
                own.TryGetValue(h, out DxfEntity entity) ? entity : null
            );

            foreach (DxfBlockConstraintParameter parameter in block.ConstraintParameters)
            {
                List<CadRef> refs = set
                    .Dimensional.Find(d => string.Equals(d.Name, parameter.Name, StringComparison.OrdinalIgnoreCase))
                    ?.Refs.ToList();

                if (refs == null || refs.Exists(r => !own.ContainsKey(r.Handle)))
                {
                    continue;
                }

                // The file lists the points in an order of its own.
                if (refs.Count > 1)
                {
                    var points = new List<GeoPoint3> { parameter.BasePoint, parameter.EndPoint };

                    if (parameter.Vertex.HasValue)
                    {
                        points.Insert(0, parameter.Vertex.Value);
                    }

                    if (points.Count != refs.Count || refs.Exists(r => !r.IsPoint))
                    {
                        continue;
                    }

                    var ordered = new List<CadRef>();

                    foreach (GeoPoint3 point in points)
                    {
                        CadRef nearest = refs.OrderBy(r =>
                                CadConstraintShapes
                                    .PointOf(CadConstraintShapes.Of(own[r.Handle]), r)
                                    .Value.DistanceTo(new GeoPoint2(point.X, point.Y))
                            )
                            .First();
                        refs.Remove(nearest);
                        ordered.Add(nearest);
                    }

                    refs = ordered;
                }

                found[parameter.Name] = refs.Select(r =>
                        Describe(CadBlockAuthoring.ReferenceOf(own[r.Handle], r), places)
                    )
                    .ToList();
            }

            return found;
        }

        /// <summary>
        /// A reference of a geometric constraint as a spec takes it: the entity by its index of <paramref name="places"/>, and
        /// its part. An entity no index names, as an attribute definition, gives entity -1.
        /// </summary>
        internal static IReadOnlyDictionary<string, object> Describe(
            DxfConstraintReference reference,
            IReadOnlyDictionary<string, int> places
        )
        {
            var made = new Dictionary<string, object>
            {
                ["entity"] = places.TryGetValue(reference.Entity.Handle, out int at) ? at : -1,
            };

            if (reference.Entity is DxfPolyline)
            {
                if (reference.IsVertex)
                {
                    made["vertex"] = reference.SegmentIndex;
                }
                else if (reference.SegmentIndex >= 0)
                {
                    made["segment"] = reference.SegmentIndex;
                }
            }
            else if (reference.Point != DxfConstraintReference.Whole)
            {
                made["at"] =
                    reference.Point == DxfConstraintReference.Start ? "start"
                    : reference.Point == DxfConstraintReference.End ? "end"
                    : reference.Point == DxfConstraintReference.Middle ? "middle"
                    : "centre";
            }

            return made;
        }
    }
}
