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
    /// The associative objects AutoCAD 2021 writes with a center mark or a center line, as its DXF showed them: an
    /// <c>ACDBASSOCACTION</c> in the <c>ACDBASSOCNETWORK</c> of the space (the network in the space's extension dictionary and
    /// in a dictionary of the named objects), its body (<c>AcDbCenterMarkActionBody</c> or <c>AcDbCenterLineActionBody</c>), a
    /// dependency on the INSERT and one on each circle, arc or line (each an <c>ACDBASSOCGEOMDEPENDENCY</c> the object has among
    /// its persistent reactors) with the edge parameter that names it, and the values the picture is drawn from.
    /// </summary>
    internal static partial class CadCenterMarks
    {
        internal const string NetworkKey = "ACAD_ASSOCNETWORK";
        private const string MarkBody = "AcDbCenterMarkActionBody";
        private const string LineBody = "AcDbCenterLineActionBody";
        private const double Unlimited = 1.0E+60;

        private static readonly string[] AssocClasses =
        {
            "ACDBASSOCNETWORK|AcDbAssocNetwork",
            "ACDBASSOCACTION|AcDbAssocAction",
            "ACDBASSOCDEPENDENCY|AcDbAssocDependency",
            "ACDBASSOCGEOMDEPENDENCY|AcDbAssocGeomDependency",
            "ACDBASSOCEDGEACTIONPARAM|AcDbAssocEdgeActionParam",
        };

        /// <summary>The groups of a record written one after another, as the DXF holds them.</summary>
        internal sealed class Gs : List<KeyValuePair<int, string>>
        {
            internal void G(int code, string value) => Add(new KeyValuePair<int, string>(code, value));

            internal void G(int code, int value) => G(code, value.ToString(CultureInfo.InvariantCulture));

            internal void G(int code, double value) => G(code, Numbers.Exact(value + 0.0));

            /// <summary>A point as its three groups: 10, 20 and 30 for a first code of 10.</summary>
            internal void P(int code, double x, double y, double z)
            {
                G(code, x);
                G(code + 10, y);
                G(code + 20, z);
            }

            internal void Emit(DxfFile.Builder b)
            {
                foreach (KeyValuePair<int, string> group in this)
                {
                    b.Group(group.Key, group.Value);
                }
            }
        }

        /// <summary>One value of an action, by name: a real, a text or the handle of the dependency on the INSERT.</summary>
        internal sealed class Value
        {
            internal string Name;
            internal char Kind;
            internal double Real;
            internal string Text;
        }

        /// <summary>One circle, arc or line an action is built on: the entity, how its dependency names the part of it, and the edge it hands the action.</summary>
        internal sealed class Input
        {
            internal DxfEntity Entity;
            internal Gs Subentity = new Gs();
            internal int EdgeType;
            internal Gs Edge = new Gs();
        }

        /// <summary>Whether the drawing can hold the associative objects: an OBJECTS section, handles, and the file version that brought them (R2010, AC1024).</summary>
        internal static bool CanTie(DxfDatabase database) =>
            database.File.HoldsObjects
            && string.CompareOrdinal(database.Version ?? string.Empty, "AC1024") >= 0
            && database.File.WritesHandles;

        /// <summary>Whether the drawing uses R2010 (AC1024) version-1 associative action layout (<c>AcDbAssocParamBasedActionBody</c>) rather than R2013+ version-2.</summary>
        internal static bool IsR2010(DxfDatabase database) =>
            string.CompareOrdinal(database?.Version ?? string.Empty, "AC1027") < 0;

        /// <summary>
        /// Gives the edge and vertex arguments of a drawing of R2010 that hold what R2013 writes the form of R2010, which is
        /// the only one AutoCAD 2021 reads there ("Premature end of object ... drawing discarded"): no number 1 at the head of
        /// AcDbAssocActionParam, and no nought after the last angle of an arc (three reals) or the last parameter of an ellipse
        /// (four). The app wrote center marks and arrays so, and a drawing it saved is cured when it is opened. Nothing else is
        /// changed, and no undo step is made.
        /// </summary>
        /// <param name="database">The drawing.</param>
        internal static void CureR2010Arguments(DxfDatabase database)
        {
            if (!CanTie(database) || !IsR2010(database) || !database.NamedObjectsDictionary.Contains(NetworkKey))
            {
                return;
            }

            DxfFile file = database.File;

            if (
                !(database.NamedObjectsDictionary[NetworkKey] is DxfDBDictionary wrapper)
                || !wrapper.Contains(NetworkKey)
                || wrapper[NetworkKey].Item is not DxfItem top
            )
            {
                return;
            }

            // The network of the drawing lists those of the spaces and blocks, and each of those its actions, which own their
            // arguments themselves or through their bodies.
            foreach (string network in ActionsOf(top))
            {
                if (!(file.ObjectItem(network) is DxfItem held) || held.IsRemoved)
                {
                    continue;
                }

                foreach (string action in ActionsOf(held))
                {
                    foreach (DxfItem owned in Owned(file, file.ObjectItem(action)))
                    {
                        CureArgument(file, owned);

                        foreach (DxfItem deeper in Owned(file, owned))
                        {
                            CureArgument(file, deeper);
                        }
                    }
                }
            }
        }

        private static IEnumerable<DxfItem> Owned(DxfFile file, DxfItem owner) =>
            owner == null || owner.IsRemoved
                ? Enumerable.Empty<DxfItem>()
                : owner
                    .Groups.Where(g => g.TypeCode == 360)
                    .Select(g => file.ObjectItem(g.Value.Trim()))
                    .Where(item => item != null && !item.IsRemoved);

        private static void CureArgument(DxfFile file, DxfItem item)
        {
            if (item.Type != "ACDBASSOCEDGEACTIONPARAM" && item.Type != "ACDBASSOCVERTEXACTIONPARAM")
            {
                return;
            }

            List<KeyValuePair<int, string>> groups = Raw(item);
            int count = groups.Count;
            int at = Start(item.Groups, "AcDbAssocActionParam");

            // R2010: a number and the name. R2013: the number 1, the number and the name.
            if (
                at >= 0
                && at + 2 < groups.Count
                && groups[at].Key == 90
                && groups[at + 1].Key == 90
                && groups[at + 2].Key == 1
            )
            {
                groups.RemoveAt(at);
            }

            int edge = groups.FindIndex(g => g.Key == 100 && g.Value.Trim() == "AcDbAssocEdgeActionParam");

            // An arc (11) has three points and three reals, an ellipse (17) three points and four; a chain has them one after
            // another.
            for (int i = edge + 1; edge >= 0 && i + 9 < groups.Count; i++)
            {
                string kind = groups[i].Value.Trim();

                if (groups[i].Key != 90 || (kind != "11" && kind != "17"))
                {
                    continue;
                }

                int reals = i + 1;

                while (reals < i + 10 && groups[reals].Key == 10 + 10 * ((reals - i - 1) % 3))
                {
                    reals++;
                }

                if (reals != i + 10)
                {
                    continue;
                }

                int expected = kind == "11" ? 3 : 4;
                int found = 0;

                while (reals + found < groups.Count && groups[reals + found].Key == 40)
                {
                    found++;
                }

                if (found == expected + 1)
                {
                    groups.RemoveAt(reals + expected);
                }
            }

            if (groups.Count != count)
            {
                file.ReplaceTail(item, 0, groups);
            }
        }

        /// <summary>
        /// Writes an action tying an INSERT to the circles, arcs or lines it is drawn from, as AutoCAD 2021 writes one: the
        /// networks made where the drawing has none, the action listed in the space's network, its body, the dependencies and
        /// edge parameters, the persistent reactors of the entities and of the INSERT.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="space">The block of the space the INSERT is in.</param>
        /// <param name="body">The type of the action's body.</param>
        /// <param name="inputs">What the picture is drawn from.</param>
        /// <param name="insert">The INSERT.</param>
        /// <param name="values">The action's values, in AutoCAD's order.</param>
        internal static void Tie(
            DxfDatabase database,
            DxfBlockTableRecord space,
            string body,
            IReadOnlyList<Input> inputs,
            DxfBlockReference insert,
            IReadOnlyList<Value> values
        )
        {
            DxfFile file = database.File;

            foreach (string name in AssocClasses)
            {
                string[] parts = name.Split('|');
                file.AddClass(parts[0], parts[1], 1025);
                file.CountClass(parts[0]);
            }

            file.AddClass(body, body, 1025, "AcDbSmartCenter");
            file.CountClass(body);

            DxfItem network = EnsureNetwork(database, space, out DxfItem global);
            int index = HighestIndex(network) + 1;

            // The action first and empty, so that what it owns can name it; written whole at the end.
            DxfItem action = file.AddObject("ACDBASSOCACTION", null, b =>
            {
                b.Group(330, network.Handle);
                b.Group(100, "AcDbAssocAction");
            });
            var bodyGroups = new Gs();
            bodyGroups.G(330, action.Handle);
            bodyGroups.G(100, "AcDbAssocActionBody");
            bodyGroups.G(90, 2);
            bodyGroups.G(100, "AcDbSmartCenterActionBody");
            bodyGroups.G(90, 0);
            DxfItem bodyItem = file.AddObject(body, null, bodyGroups.Emit);

            var dependencies = new List<string>();
            var parameters = new List<string>();
            int order = 0;

            foreach (Input input in inputs)
            {
                order++;
                string previous = LastGeomDependency(file, input.Entity);
                var dependency = new Gs();
                Dependency(dependency, action.Handle, true, input.Entity.Handle, previous, "0", order);
                dependency.G(100, "AcDbAssocGeomDependency");
                dependency.G(90, 0);
                dependency.G(290, 1);
                dependency.AddRange(input.Subentity);
                DxfItem made = file.AddObject("ACDBASSOCGEOMDEPENDENCY", null, dependency.Emit);
                dependencies.Add(made.Handle);

                if (previous != "0" && file.ObjectItem(previous) is DxfItem before)
                {
                    int at = Start(before.Groups, "AcDbAssocDependency");

                    if (at >= 0)
                    {
                        file.SetValueAt(before, at + 10, made.Handle);
                    }
                }

                file.SetReactor(input.Entity.Item, made.Handle, true);

                var edge = new Gs();
                edge.G(330, action.Handle);
                edge.G(100, "AcDbAssocActionParam");

                if (!IsR2010(database))
                {
                    edge.G(90, 1);
                }

                edge.G(90, 0);
                edge.G(1, "InputEdge");
                edge.G(100, "AcDbAssocSingleDependencyActionParam");
                edge.G(90, 0);
                edge.G(330, made.Handle);
                edge.G(100, "AcDbAssocEdgeActionParam");
                edge.G(90, 0);
                edge.G(330, "0");
                edge.G(290, 1);
                edge.G(90, input.EdgeType);
                edge.AddRange(input.Edge);
                parameters.Add(file.AddObject("ACDBASSOCEDGEACTIONPARAM", null, edge.Emit).Handle);
            }

            var onInsert = new Gs();
            Dependency(onInsert, action.Handle, false, insert.Handle, "0", "0", order + 1);
            DxfItem insertDependency = file.AddObject("ACDBASSOCDEPENDENCY", null, onInsert.Emit);
            dependencies.Add(insertDependency.Handle);
            file.SetReactor(insert.Item, insertDependency.Handle, true);

            var whole = new Gs();
            whole.G(5, action.Handle);
            whole.G(330, network.Handle);
            whole.G(100, "AcDbAssocAction");
            whole.G(90, 2);
            whole.G(90, 0);
            whole.G(330, network.Handle);
            whole.G(360, bodyItem.Handle);
            whole.G(90, index);
            whole.G(90, dependencies.Count);
            whole.G(90, dependencies.Count);

            foreach (string handle in dependencies)
            {
                whole.G(360, handle);
            }

            whole.G(90, 0);
            whole.G(90, parameters.Count);

            foreach (string handle in parameters)
            {
                whole.G(360, handle);
            }

            whole.G(90, 0);
            whole.G(90, values.Count);

            foreach (Value value in values)
            {
                WriteValue(whole, value, insertDependency.Handle);
            }

            file.ReplaceTail(action, 0, whole);
            List(file, network, 360, action.Handle);
        }

        private static void Dependency(
            Gs g,
            string action,
            bool geometry,
            string target,
            string previous,
            string next,
            int order
        )
        {
            g.G(330, action);
            g.G(100, "AcDbAssocDependency");
            g.G(90, 2);
            g.G(90, 0);
            g.G(290, 1);
            g.G(290, geometry ? 0 : 1);
            g.G(290, 1);
            g.G(290, 1);
            g.G(90, 0);
            g.G(330, target);
            g.G(290, 0);
            g.G(330, previous);
            g.G(330, next);
            g.G(360, "0");
            g.G(90, order);
        }

        private static void WriteValue(Gs g, Value value, string insertDependency)
        {
            g.G(90, 0);
            g.G(1, value.Name);
            g.G(90, 0);

            if (value.Kind == 'e')
            {
                // The ends of the two lines' directions: what AutoCAD 2021 wrote for every pair, two flags and no object.
                g.G(90, 2);
                g.G(90, 1);
                g.G(330, "0");
                g.G(90, 1);
                g.G(330, "0");
                g.G(330, "0");
                return;
            }

            g.G(90, 1);

            switch (value.Kind)
            {
                case 'd':
                    g.G(40, value.Real);
                    break;
                case 's':
                    g.G(1, value.Text);
                    break;
                default:
                    g.G(330, insertDependency);
                    break;
            }

            g.G(330, "0");
            g.G(330, "0");
        }

        private static Value Real(string name, double value) =>
            new Value
            {
                Name = name,
                Kind = 'd',
                Real = value,
            };

        private static Value Text(string name, string value) =>
            new Value
            {
                Name = name,
                Kind = 's',
                Text = value,
            };

        /// <summary>The handle of the last dependency of the drawing on an entity: the last of its persistent reactors that is a geometry dependency, or 0.</summary>
        private static string LastGeomDependency(DxfFile file, DxfEntity entity)
        {
            string last = "0";

            foreach (string reactor in entity.GetPersistentReactorIds())
            {
                if (
                    file.ObjectItem(reactor) is DxfItem item
                    && !item.IsRemoved
                    && item.Type == "ACDBASSOCGEOMDEPENDENCY"
                )
                {
                    last = item.Handle;
                }
            }

            return last;
        }

        /// <summary>The network of a space, made with the one of the drawing it is listed in where there is none; the network of the drawing too.</summary>
        internal static DxfItem EnsureNetwork(DxfDatabase database, DxfBlockTableRecord space, out DxfItem global)
        {
            DxfFile file = database.File;
            DxfDBDictionary root = database.NamedObjectsDictionary;

            if (!root.Contains(NetworkKey))
            {
                root.Add(NetworkKey, "DICTIONARY", b =>
                {
                    b.Group(100, "AcDbDictionary");
                    b.Group(280, "0");
                    b.Group(281, "1");
                });
            }

            var wrapper = (DxfDBDictionary)root[NetworkKey];
            DxfItem top = wrapper.Contains(NetworkKey) ? wrapper[NetworkKey].Item : null;

            bool r2010 = IsR2010(database);

            if (top == null || top.IsRemoved)
            {
                var made = new Gs();
                Network(made, "0", 0, 330, Array.Empty<string>(), r2010);
                top = wrapper.Add(NetworkKey, "ACDBASSOCNETWORK", made.Emit);
            }

            global = top;
            space.CreateExtensionDictionary();
            DxfDBDictionary extension = space.ExtensionDictionary;

            if (!extension.Contains(NetworkKey))
            {
                extension.Add(NetworkKey, "DICTIONARY", b =>
                {
                    b.Group(100, "AcDbDictionary");
                    b.Group(280, "0");
                    b.Group(281, "1");
                });
            }

            var held = (DxfDBDictionary)extension[NetworkKey];

            if (held.Contains(NetworkKey) && !held[NetworkKey].Item.IsRemoved)
            {
                return held[NetworkKey].Item;
            }

            var own = new Gs();
            Network(own, top.Handle, HighestIndex(top) + 1, 360, Array.Empty<string>(), r2010);
            DxfItem network = held.Add(NetworkKey, "ACDBASSOCNETWORK", own.Emit);
            List(file, top, 330, network.Handle);
            return network;
        }

        /// <summary>The groups of a network that holds the objects given (360 for actions, 330 for the networks of the spaces), as AutoCAD 2021 writes one.</summary>
        private static void Network(
            Gs g,
            string owner,
            int index,
            int code,
            IReadOnlyList<string> held,
            bool r2010 = false
        )
        {
            g.G(100, "AcDbAssocAction");
            g.G(90, r2010 ? 1 : 2);
            g.G(90, 0);
            g.G(330, owner);
            g.G(360, "0");
            g.G(90, index);

            int trailing = r2010 ? 2 : 6;

            for (int i = 0; i < trailing; i++)
            {
                g.G(90, 0);
            }

            g.G(100, "AcDbAssocNetwork");
            g.G(90, 0);
            g.G(90, held.Count);
            g.G(90, held.Count);

            foreach (string handle in held)
            {
                g.G(code, handle);
            }

            g.G(90, 0);
        }

        /// <summary>
        /// Whether an INSERT is a center mark or a centerline: one of the actions it is tied to (<see cref="ActionsOf(DxfFile, DxfEntity)"/>)
        /// has a center mark's or a centerline's body and names the INSERT, the way an array's INSERT is told (<see cref="CadArrays.Find"/>).
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="entity">The entity; anything but an INSERT is not one.</param>
        internal static bool IsMarkOrLine(DxfDatabase database, DxfEntity entity) =>
            entity is DxfBlockReference
            && Holds(database)
            && ActionsOf(database.File, entity)
                .Exists(t => string.Equals(t.InsertHandle, entity.Handle, StringComparison.OrdinalIgnoreCase));

        /// <summary>The handles a network lists, in order.</summary>
        internal static List<string> ActionsOf(DxfItem network)
        {
            var handles = new List<string>();

            if (!Listing(network, out IReadOnlyList<KeyValuePair<int, string>> groups, out int at, out int count))
            {
                return handles;
            }

            for (int i = at + 3; i < at + 3 + count && i < groups.Count; i++)
            {
                handles.Add(groups[i].Value.Trim());
            }

            return handles;
        }

        /// <summary>How many objects a network lists.</summary>
        internal static int Listed(DxfItem network) => Listing(network, out _, out _, out int count) ? count : 0;

        // The groups of a network, as they are being gathered where they are, with where its list begins and how many it says.
        private static bool Listing(
            DxfItem network,
            out IReadOnlyList<KeyValuePair<int, string>> groups,
            out int at,
            out int count
        )
        {
            groups = ListGroups(network, out at);
            count = 0;
            return at >= 0
                && at + 2 < groups.Count
                && int.TryParse(
                    groups[at + 2].Value.Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out count
                );
        }

        private static IReadOnlyList<KeyValuePair<int, string>> ListGroups(DxfItem network, out int at)
        {
            if (_gathered != null && _gathered.Networks.TryGetValue(network, out Pending pending))
            {
                at = pending.At;
                return pending.Groups;
            }

            at = Start(network.Groups, "AcDbAssocNetwork");
            return Raw(network);
        }

        /// <summary>
        /// The highest index the actions of a network have had, which it says before how many it lists: as many as those where
        /// none was taken out, more in a drawing AutoCAD erased a constraint of.
        /// </summary>
        internal static int HighestIndex(DxfItem network)
        {
            if (_gathered != null && _gathered.Networks.TryGetValue(network, out Pending pending))
            {
                return Highest(pending.Groups, pending.At);
            }

            IReadOnlyList<DxfTypedValue> groups = network.Groups;
            int at = Start(groups, "AcDbAssocNetwork");
            return
                at >= 0
                && at + 1 < groups.Count
                && int.TryParse(
                    groups[at + 1].Value.Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int highest
                )
                ? highest
                : 0;
        }

        private static int Highest(IReadOnlyList<KeyValuePair<int, string>> groups, int at) =>
            at >= 0
            && at + 1 < groups.Count
            && int.TryParse(
                groups[at + 1].Value.Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out int highest
            )
                ? highest
                : 0;

        // The networks being listed in and unlisted from, each written once when the gathering ends.
        private sealed class Pending
        {
            public List<KeyValuePair<int, string>> Groups;
            public int At;
        }

        private sealed class Gathering : IDisposable
        {
            public DxfFile File;
            public readonly Dictionary<DxfItem, Pending> Networks = new Dictionary<DxfItem, Pending>();
            public readonly List<DxfItem> Order = new List<DxfItem>();

            public void Dispose()
            {
                _gathered = null;

                foreach (DxfItem network in Order)
                {
                    if (!network.IsRemoved)
                    {
                        File.ReplaceTail(network, 0, Networks[network].Groups);
                    }
                }
            }
        }

        [ThreadStatic]
        private static Gathering _gathered;

        /// <summary>
        /// Until what it returns is disposed, <see cref="List(DxfFile, DxfItem, int, string)"/> and
        /// <see cref="Unlist(DxfFile, DxfItem, string)"/> keep the lists of the networks of a drawing to themselves, and each
        /// network is written once at the end: a command that ties 4,000 arrays wrote the list of them 4,000 times, each time
        /// longer. <see cref="ActionsOf(DxfItem)"/> and <see cref="HighestIndex"/> answer as if it had been written.
        /// Null, to be disposed as well, where one is gathering already.
        /// </summary>
        internal static IDisposable Gather(DxfFile file)
        {
            if (_gathered != null)
            {
                return null;
            }

            return _gathered = new Gathering { File = file };
        }

        // The groups of a network to change, and where its list begins; written with Write.
        private static List<KeyValuePair<int, string>> Open(DxfFile file, DxfItem network, out int at)
        {
            if (
                _gathered != null
                && _gathered.File == file
                && _gathered.Networks.TryGetValue(network, out Pending pending)
            )
            {
                at = pending.At;
                return pending.Groups;
            }

            at = Start(network.Groups, "AcDbAssocNetwork");
            return Raw(network);
        }

        private static void Write(DxfFile file, DxfItem network, List<KeyValuePair<int, string>> groups, int at)
        {
            if (_gathered == null || _gathered.File != file)
            {
                file.ReplaceTail(network, 0, groups);
            }
            else if (!_gathered.Networks.ContainsKey(network))
            {
                _gathered.Networks.Add(network, new Pending { Groups = groups, At = at });
                _gathered.Order.Add(network);
            }
        }

        /// <summary>Lists a handle last in a network's list of objects, the count and the highest index one more, preserving any XData.</summary>
        internal static void List(DxfFile file, DxfItem network, int code, string handle) =>
            List(file, network, code, new[] { handle });

        /// <summary>
        /// Lists handles last in a network's list of objects, in the order given, the count and the highest index one more for
        /// each, the network written once.
        /// </summary>
        internal static void List(DxfFile file, DxfItem network, int code, IReadOnlyList<string> handles)
        {
            List<KeyValuePair<int, string>> groups = Open(file, network, out int at);

            if (
                handles.Count == 0
                || at < 0
                || at + 2 >= groups.Count
                || !int.TryParse(
                    groups[at + 2].Value.Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int count
                )
                || count < 0
                || at + 3 + count > groups.Count
            )
            {
                return;
            }

            int highest = Highest(groups, at);
            groups.InsertRange(at + 3 + count, handles.Select(h => new KeyValuePair<int, string>(code, h)));
            Count(groups, at, highest + handles.Count, count + handles.Count);
            Write(file, network, groups, at);
        }

        private static void Count(List<KeyValuePair<int, string>> groups, int at, int highest, int count)
        {
            groups[at + 1] = new KeyValuePair<int, string>(90, highest.ToString(CultureInfo.InvariantCulture));
            groups[at + 2] = new KeyValuePair<int, string>(90, count.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Takes a handle out of a network's list, the count one less, preserving any XData; the highest index goes with it where
        /// it is the count, and starts again with nothing listed.
        /// </summary>
        internal static void Unlist(DxfFile file, DxfItem network, string handle) =>
            Unlist(file, network, new[] { handle });

        /// <summary>Takes handles out of a network's list, one after another as the one above, the network written once.</summary>
        internal static void Unlist(DxfFile file, DxfItem network, IReadOnlyList<string> handles)
        {
            List<KeyValuePair<int, string>> groups = Open(file, network, out int at);

            if (
                at < 0
                || at + 2 >= groups.Count
                || !int.TryParse(
                    groups[at + 2].Value.Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int count
                )
                || count <= 0
                || at + 3 + count > groups.Count
            )
            {
                return;
            }

            var gone = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
            var kept = new List<KeyValuePair<int, string>>(count);
            int highest = Highest(groups, at);
            int left = count;

            for (int i = at + 3; i < at + 3 + count; i++)
            {
                if (!gone.Remove(groups[i].Value.Trim()))
                {
                    kept.Add(groups[i]);
                    continue;
                }

                highest = highest == left || left == 1 ? left - 1 : highest;
                left--;
            }

            if (left == count)
            {
                return;
            }

            groups.RemoveRange(at + 3, count);
            groups.InsertRange(at + 3, kept);
            Count(groups, at, highest, left);
            Write(file, network, groups, at);
        }

        /// <summary>The groups of a record up to its extended data, the handle (5) first.</summary>
        internal static List<KeyValuePair<int, string>> Raw(DxfItem item)
        {
            var groups = new List<KeyValuePair<int, string>>();

            foreach (DxfTypedValue group in item.Groups)
            {
                if (group.TypeCode == 1001)
                {
                    break;
                }

                groups.Add(new KeyValuePair<int, string>(group.TypeCode, group.Value));
            }

            return groups;
        }

        /// <summary>Where the groups of a subclass begin among a record's groups, just after its marker (100); -1 where it has none.</summary>
        internal static int Start(IReadOnlyList<DxfTypedValue> groups, string marker)
        {
            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i].TypeCode == 100 && groups[i].Value?.Trim() == marker)
                {
                    return i + 1;
                }
            }

            return -1;
        }
    }
}
