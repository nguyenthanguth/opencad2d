using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// A dynamic block whose flip moves the INSERT, as AutoCAD's Door sample does: GeometryHelper's own test of it (df4)
    /// built here, the flip made to carry the block's base point parameter, which the library's writer does not write, through
    /// its internals.
    /// </summary>
    internal static class FlipDoorDrawing
    {
        /// <summary>
        /// HINGED, a door 750 wide: its right jamb (750, 0) to (750, -100), its left jamb (0, 0) to (0, -100), its leaf a closed
        /// polyline from the hinge at (0, 0), and the attribute definition FREE at (30, 40). Width stretches the right jamb;
        /// the flip Hinge mirrors leaf and jambs about x 375 and moves the INSERT by 750. One INSERT of it at the origin with
        /// its ATTRIB.
        /// </summary>
        public static DxfDatabase Door(out string insert, bool movesTheInsert = true, bool lockedTag = false)
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "HINGED", Origin = P(0, 0) };
            database.BlockTable.Add(block);
            var jamb = new DxfLine(P(750, 0), P(750, -100));
            var left = new DxfLine(P(0, 0), P(0, -100));
            var leaf = new DxfPolyline();

            foreach (
                GeoPoint2 corner in new[]
                {
                    new GeoPoint2(0, 0),
                    new GeoPoint2(600, 350),
                    new GeoPoint2(620, 310),
                    new GeoPoint2(20, -40),
                }
            )
            {
                leaf.AddVertexAt(leaf.NumberOfVertices, corner, 0, 0, 0);
            }

            leaf.Closed = true;

            foreach (DxfEntity part in new DxfEntity[] { jamb, left, leaf })
            {
                block.AppendEntity(part);
            }

            block.AppendEntity(new DxfAttributeDefinition(P(30, 40), "F0", "FREE", "Free", null) { Height = 5 });

            if (lockedTag)
            {
                block.AppendEntity(
                    new DxfAttributeDefinition(P(500, 60), "H0", "HELD", "Held", null)
                    {
                        Height = 5,
                        LockPositionInBlock = true,
                    }
                );
            }

            DxfBlockLinearParameter width = block.AddLinearParameter("Width", null, P(0, 0), P(750, 0), -10, null);
            block.AddStretchAction(width, new GeoPoint2(700, -150), new GeoPoint2(800, 50), new DxfEntity[] { jamb });
            block.AddFlipAction(
                block.AddFlipParameter("Hinge", null, P(375, -312.5), P(375, 0)),
                new DxfEntity[] { jamb, left, leaf }
            );

            if (movesTheInsert)
            {
                block.AddBasePointParameter(P(0, 0));
                object flip = Node(block, "BLOCKFLIPACTION");
                object basePoint = Node(block, "BLOCKBASEPOINTPARAMETER");
                Carries(flip, basePoint);
                Ties(block, flip, basePoint);
            }

            var placed = new DxfBlockReference(P(0, 0), block);
            database.ModelSpace.AppendEntity(placed);

            foreach (DxfAttributeDefinition definition in block.OfType<DxfAttributeDefinition>())
            {
                var attribute = new DxfAttributeReference();
                attribute.SetAttributeFromBlock(definition, placed.BlockTransform);
                placed.AttributeCollection.AppendAttribute(attribute);
            }

            DxfDatabase again = DxfDatabase.Parse(database.ToText());
            insert = again.ModelSpace.OfType<DxfBlockReference>().Single().Handle;
            return again;
        }

        /// <summary>
        /// Ties an action of the block to its lookup parameter by an edge of the graph, as AutoCAD's Hex Nut (mm) is made: the
        /// lookup then keeps the label last set, and reads an empty text until one is.
        /// </summary>
        public static void TieLookup(DxfBlockTableRecord block, string actionType) =>
            Ties(block, Node(block, actionType), Node(block, "BLOCKLOOKUPPARAMETER"));

        private static GeoPoint3 P(double x, double y) => new GeoPoint3(x, y, 0);

        private static object Get(object target, string name) =>
            target
                .GetType()
                .GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .GetValue(target);

        private static object Call(object target, string name, params object[] args) =>
            target
                .GetType()
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Single(m => m.Name == name && m.GetParameters().Length == args.Length)
                .Invoke(target, args);

        private static List<KeyValuePair<int, string>> Groups(object item) =>
            ((IEnumerable)Call(Get(item, "File"), "TailOf", item, 0))
                .Cast<object>()
                .Select(g => new KeyValuePair<int, string>(
                    Convert.ToInt32(Get(g, "TypeCode"), CultureInfo.InvariantCulture),
                    (string)Get(g, "Value")
                ))
                .ToList();

        private static void Edit(object item, Action<List<KeyValuePair<int, string>>> edit)
        {
            List<KeyValuePair<int, string>> groups = Groups(item);
            edit(groups);
            Call(Get(item, "File"), "ReplaceTail", item, 0, groups);
        }

        private static object Graph(DxfBlockTableRecord block) =>
            Get(block.ExtensionDictionary.GetAt("ACAD_ENHANCEDBLOCK"), "Item");

        private static object Node(DxfBlockTableRecord block, string type)
        {
            object graph = Graph(block);
            return Groups(graph)
                .Where(g => g.Key == 360)
                .Select(g => Call(Get(graph, "File"), "ObjectItem", g.Value))
                .Last(n => (string)Get(n, "Type") == type);
        }

        private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

        private static int Number(string value) => int.Parse(value, CultureInfo.InvariantCulture);

        // The action works on the node's object (71, 330) and carries the node (70, 91).
        private static void Carries(object action, object node)
        {
            string handle = (string)Get(node, "Handle");
            string id = Groups(node).First(g => g.Key == 90).Value.Trim();
            Edit(action, groups =>
            {
                foreach ((int count, int code, string value) in new[] { (71, 330, handle), (70, 91, id) })
                {
                    int at = groups.FindIndex(g => g.Key == count);
                    groups[at] = new KeyValuePair<int, string>(count, Text(Number(groups[at].Value) + 1));
                    groups.Insert(at + 1, new KeyValuePair<int, string>(code, value));
                }
            });
        }

        // An edge of the block's graph from one node to another, after its other edges.
        private static void Ties(DxfBlockTableRecord block, object from, object to) => Edit(Graph(block), groups =>
            {
                int start = groups.FindIndex(g => g.Key == 91);
                int nodes = groups.Count(g => g.Key == 360);
                int edges = start + 8 * nodes;
                int added = (groups.Count - edges) / 10;
                int NodeOf(object node) =>
                    (groups.FindIndex(g => g.Key == 360 && g.Value == (string)Get(node, "Handle")) - start) / 8;
                int a = NodeOf(from);
                int b = NodeOf(to);
                void Put(int at, int value) => groups[at] = new KeyValuePair<int, string>(groups[at].Key, Text(value));
                int lastOut = Number(groups[start + 8 * a + 7].Value);
                int lastIn = Number(groups[start + 8 * b + 5].Value);
                Put(lastOut < 0 ? start + 8 * a + 6 : edges + 10 * lastOut + 8, added);
                Put(start + 8 * a + 7, added);
                Put(lastIn < 0 ? start + 8 * b + 4 : edges + 10 * lastIn + 6, added);
                Put(start + 8 * b + 5, added);
                int[] codes = { 92, 93, 94, 91, 91, 92, 92, 92, 92, 92 };
                int[] values = { added, 0, 1, a, b, lastIn, -1, lastOut, -1, -1 };
                groups.AddRange(codes.Select((code, i) => new KeyValuePair<int, string>(code, Text(values[i]))));
            });
    }
}
