using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An <c>ssget</c> filter that names only the type, the layer and groups of how an object is drawn (colour 62, linetype 6,
    /// lineweight 370, thickness 39, linetype scale 48, visibility 60, true colour 420, shadow mode 284) or the applications with
    /// extended data, judges each object on those groups read from its record, not on the whole list <c>entget</c> gives. Each test
    /// gives a random filter to the object and to the same filter put in an OR with a group of 410 that no object has, which makes
    /// the whole list be read, and the two answers are the same, for every object of every space, of the blocks, and for the
    /// attributes of a reference and the vertices of a polyline.
    /// </summary>
    public sealed class Sp11SsgetNamedGroupsTests : IDisposable
    {
        private static readonly Tolerance Tolerance = new Tolerance(1E-9, 1E-9);

        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>A drawing of 240 objects of every kind of record, in model space, a layout and a block, each given some of the groups of how it is drawn at random, a third of them extended data.</summary>
        internal static CadCommandSession Drawn(int seed, out List<string> handles)
        {
            var random = new Random(seed);
            var db = new DxfDatabase("AC1027");
            CadLinetypes.Add(db, CadLinetypeFile.ParsePattern("DASHED2", "Dashed", "A,10,-5"));
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "A", ColorIndex = 1 });
            db.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "B",
                    ColorIndex = 5,
                    LinetypeName = "DASHED2",
                }
            );
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "A" });
            box.AppendEntity(new DxfCircle(new GeoPoint3(5, 5, 0), new GeoVector3(0, 0, 1), 3.0) { ColorIndex = 3 });
            CadDocument document = CadDocument.From(db, "sp11.dxf");
            CadCommandSession session = Session(document);

            foreach (string app in new[] { "APPX", "APPY", "APPXY" })
            {
                Value(session, "(regapp \"" + app + "\")");
            }

            string[] layers = { "0", "A", "B" };
            string[] linetypes = { "DASHED2", "BYLAYER", "BYBLOCK", "Continuous" };
            string[] apps = { "APPX", "APPY", "APPXY" };

            for (int i = 0; i < 240; i++)
            {
                var groups = new List<string>();
                string body;

                switch (i % 6)
                {
                    case 0:
                        body = "(0 . \"LINE\") (10 0.0 " + i + ".0 0.0) (11 5.0 " + i + ".0 0.0)";
                        break;
                    case 1:
                        body = "(0 . \"CIRCLE\") (10 20.0 " + i + ".0 0.0) (40 . 2.5)";
                        break;
                    case 2:
                        body = "(0 . \"TEXT\") (10 40.0 " + i + ".0 0.0) (40 . 2.5) (1 . \"Words " + i + "\")";
                        break;
                    case 3:
                        body = "(0 . \"POINT\") (10 60.0 " + i + ".0 0.0)";
                        break;
                    case 4:
                        body = "(0 . \"ARC\") (10 80.0 " + i + ".0 0.0) (40 . 2.5) (50 . 0.0) (51 . 1.5)";
                        break;
                    default:
                        body = "(0 . \"LINE\") (10 90.0 " + i + ".0 0.0) (11 95.0 " + i + ".0 0.0)";
                        break;
                }

                if (random.Next(3) > 0)
                {
                    groups.Add("(8 . \"" + layers[random.Next(layers.Length)] + "\")");
                }

                if (random.Next(2) == 0)
                {
                    groups.Add("(62 . " + new[] { 1, 2, 3, 7, 256, 0, 250 }[random.Next(7)] + ")");
                }

                if (random.Next(3) == 0)
                {
                    groups.Add("(6 . \"" + linetypes[random.Next(linetypes.Length)] + "\")");
                }

                if (random.Next(3) == 0)
                {
                    groups.Add("(370 . " + new[] { -3, -2, -1, 0, 25, 50 }[random.Next(6)] + ")");
                }

                if (random.Next(4) == 0)
                {
                    groups.Add(
                        "(39 . "
                            + new[] { 0.0, 2.0, 5.0 }[random.Next(3)].ToString("0.0###", CultureInfo.InvariantCulture)
                            + ")"
                    );
                }

                if (random.Next(4) == 0)
                {
                    groups.Add(
                        "(48 . "
                            + new[] { 0.5, 1.0, 2.0 }[random.Next(3)].ToString("0.0###", CultureInfo.InvariantCulture)
                            + ")"
                    );
                }

                if (random.Next(5) == 0)
                {
                    groups.Add("(60 . 1)");
                }

                if (random.Next(5) == 0)
                {
                    groups.Add("(420 . " + new[] { 255, 65280, 16711680 }[random.Next(3)] + ")");
                }

                string xdata =
                    random.Next(3) == 0
                        ? " (-3 (\"" + apps[random.Next(apps.Length)] + "\" (1000 . \"x\")))"
                        : string.Empty;
                string made = Value(session, "(entmakex '(" + body + " " + string.Join(" ", groups) + xdata + "))");
                Assert.True(
                    made.StartsWith("<Entity", StringComparison.Ordinal),
                    made + " for " + body + " " + string.Join(" ", groups) + xdata
                );
            }

            // A reference with attributes, and a polyline of vertices: items that are not entities of a space.
            var title = new DxfBlockTableRecord { Name = "TITLE", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(title);
            var definition = new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "V", "T1", "Tag", null);
            title.AppendEntity(definition);
            var insert = new DxfBlockReference(new GeoPoint3(200, 0, 0), title) { Layer = "B", ColorIndex = 2 };
            db.ModelSpace.AppendEntity(insert);

            for (int a = 0; a < 3; a++)
            {
                var attribute = new DxfAttributeReference();
                attribute.SetAttributeFromBlock(definition, insert.BlockTransform);
                attribute.TextString = "A" + a;
                attribute.ColorIndex = a + 1;
                insert.AttributeCollection.AppendAttribute(attribute);
            }

            Value(
                session,
                "(progn (entmake '((0 . \"POLYLINE\") (66 . 1) (70 . 0) (62 . 4))) (setq i 0)"
                    + " (while (< i 5) (entmake (list '(0 . \"VERTEX\") (cons 62 (1+ i)) (list 10 (float i) 0.0 0.0))) (setq i (1+ i)))"
                    + " (entmake (quote ((0 . \"SEQEND\")))) t)"
            );

            // A line in the layout, as the groups of its record hold them, and the objects of the block.
            DxfBlockTableRecord sheet = db.PaperSpace;
            sheet.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(80, 0, 0)) { Layer = "A", ColorIndex = 1 }
            );
            sheet.AppendEntity(new DxfCircle(new GeoPoint3(5, 5, 0), new GeoVector3(0, 0, 1), 3.0) { Layer = "B" });

            string all = Value(
                session,
                "(progn (setq e (entnext) l \"\") (while e (setq l (strcat l (if (cdr (assoc 5 (entget e))) (cdr (assoc 5 (entget e))) \"-\") \" \") e (entnext e))) l)"
            );
            handles = all.Split(new[] { (char)32, (char)10, (char)13, (char)34 }, StringSplitOptions.RemoveEmptyEntries)
                .Where(h => h != "-")
                .ToList();

            foreach (DxfBlockTableRecord block in new[] { box, title, sheet })
            {
                foreach (DxfEntity entity in block)
                {
                    if (!string.IsNullOrEmpty(entity.Handle) && !handles.Contains(entity.Handle))
                    {
                        handles.Add(entity.Handle);
                    }
                }
            }

            return session;
        }

        // ---- random filters ---------------------------------------------------------------------------------------------

        private static readonly string[] Relations = { "=", "/=", "<", ">", "<=", ">=", "*", "&", "&=" };

        private static LispCons Pair(int code, object value) => new LispCons(code, value);

        private static object Leaf(Random random, List<object> items)
        {
            string[] types =
            {
                "LINE",
                "CIRCLE",
                "TEXT",
                "POINT",
                "ARC",
                "INSERT",
                "ATTRIB",
                "VERTEX",
                "LINE,CIRCLE",
                "*",
                "L*",
            };
            string[] layers = { "0", "A", "B", "a", "[AB]", "*", "Z" };
            string[] linetypes = { "DASHED2", "dashed*", "BYLAYER", "BYBLOCK", "Continuous", "*", "NOPE" };
            int[] integers = { -3, -2, -1, 0, 1, 2, 3, 5, 7, 25, 50, 250, 256, 255, 65280 };
            double[] reals = { 0.0, 0.5, 1.0, 2.0, 5.0 };
            int[] codes = { 0, 8, 62, 6, 370, 39, 48, 60, 420, 284, -3, 62, 8, 0 };
            int code = codes[random.Next(codes.Length)];
            object value;

            switch (code)
            {
                case 0:
                    value = types[random.Next(types.Length)];
                    break;
                case 8:
                    value = layers[random.Next(layers.Length)];
                    break;
                case 6:
                    value = linetypes[random.Next(linetypes.Length)];
                    break;
                case 39:
                case 48:
                    value = reals[random.Next(reals.Length)];
                    break;
                case -3:
                    value = new LispCons(
                        new LispCons(new[] { "APPX", "APPY", "APP*", "APPXY", "NOPE" }[random.Next(5)], null),
                        null
                    );
                    break;
                default:
                    value = integers[random.Next(integers.Length)];
                    break;
            }

            if (code != -3 && random.Next(3) == 0)
            {
                items.Add(Pair(-4, Relations[random.Next(Relations.Length)]));
            }

            items.Add(Pair(code, value));
            return value;
        }

        private static void Node(Random random, List<object> items, int depth)
        {
            int kind = depth >= 3 ? 0 : random.Next(7);

            if (kind <= 2)
            {
                Leaf(random, items);
                return;
            }

            string op =
                kind == 3 ? "AND"
                : kind == 4 ? "OR"
                : kind == 5 ? "XOR"
                : "NOT";
            int count =
                op == "XOR" ? 2
                : op == "NOT" ? 1
                : 1 + random.Next(3);
            items.Add(Pair(-4, "<" + op));

            for (int i = 0; i < count; i++)
            {
                Node(random, items, depth + 1);
            }

            items.Add(Pair(-4, op + ">"));
        }

        private static object AsList(IEnumerable<object> items)
        {
            object list = null;

            foreach (object item in items.Reverse())
            {
                list = new LispCons(item, list);
            }

            return list;
        }

        [Fact]
        public void AFilterOfTheGroupsOfHowAnObjectIsDrawn_GivesTheAnswerTheWholeListGives_ForEveryObject()
        {
            CadCommandSession session = Drawn(20261220, out List<string> handles);
            Assert.True(handles.Count > 240, "the drawing has " + handles.Count + " objects");
            var random = new Random(8675309);
            int forms = 0;
            int named = 0;
            int kept = 0;
            int dropped = 0;

            while (forms < 600)
            {
                var items = new List<object>();
                int top = 1 + random.Next(3);

                for (int i = 0; i < top; i++)
                {
                    Node(random, items, 0);
                }

                if (
                    !LispSelectionFilter.TryParse(AsList(items), Tolerance, out LispSelectionFilter filter)
                    || filter == null
                )
                {
                    continue;
                }

                // The same filter in an OR with a group no object has: 410 is no group a filter of the narrow kind names.
                var wrapped = new List<object> { Pair(-4, "<OR"), Pair(-4, "<AND") };
                wrapped.AddRange(items);
                wrapped.Add(Pair(-4, "AND>"));
                wrapped.Add(Pair(410, "NOPE-NEVER"));
                wrapped.Add(Pair(-4, "OR>"));
                Assert.True(LispSelectionFilter.TryParse(AsList(wrapped), Tolerance, out LispSelectionFilter whole));
                forms++;
                named += filter.CanReadNamedOnly(true) ? 1 : 0;
                Assert.False(whole.CanReadNamedOnly(true));

                foreach (string handle in handles)
                {
                    bool narrow = LispDrawing.Accepted(session, filter, handle);
                    bool full = LispDrawing.Accepted(session, whole, handle);
                    Assert.True(
                        narrow == full,
                        "Filter "
                            + string.Join(
                                " ",
                                items.Cast<LispCons>().Select(c => "(" + c.Car + " . " + Show(c.Cdr) + ")")
                            )
                            + " on "
                            + handle
                            + ": "
                            + narrow
                            + " on the groups named, "
                            + full
                            + " on the whole list"
                    );

                    if (narrow)
                    {
                        kept++;
                    }
                    else
                    {
                        dropped++;
                    }
                }
            }

            Assert.True(named > 150, "only " + named + " of the filters were of the narrow kind");
            Assert.True(kept > 2000 && dropped > 2000, kept + " objects kept, " + dropped + " dropped");
        }

        private static string Show(object value) =>
            value is LispCons cell
                ? "(" + Show(cell.Car) + " ...)"
                : Convert.ToString(value, CultureInfo.InvariantCulture);
    }
}
