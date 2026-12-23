using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The entities <c>entmake</c> makes from the groups as they are (see <see cref="PrepareKind"/>): an MLINE, a WIPEOUT, a
    /// TOLERANCE, an IMAGE, a MULTILEADER, an ACAD_TABLE and a REGION. The record holds the list's own groups from its subclass marker on, with what AutoCAD 2021's
    /// console filled in where the list left a group out (2026-12-23).
    /// </summary>
    internal static partial class LispDrawing
    {
        private sealed class EntityKind
        {
            internal string Type;

            internal string Marker;

            /// <summary>The groups of the body in AutoCAD's order with what a list that leaves one out gets; null where it gets none.</summary>
            internal KeyValuePair<int, object>[] Body;

            /// <summary>Whether the groups have what the entity cannot be made without; null where the marker is enough.</summary>
            internal Predicate<List<KeyValuePair<int, object>>> Enough;
        }

        private static readonly double[] KindZero = { 0.0, 0.0, 0.0 };

        private static KeyValuePair<int, object> Has(int code, object value = null) =>
            new KeyValuePair<int, object>(code, value);

        private static readonly EntityKind[] EntityKinds =
        {
            new EntityKind
            {
                Type = "MLINE",
                Marker = "AcDbMline",
                Body = new[]
                {
                    Has(2, "STANDARD"),
                    Has(340),
                    Has(40, 1.0),
                    Has(70, 0),
                    Has(71, 0),
                    Has(72, 0),
                    Has(73, 0),
                    Has(10, KindZero),
                    Has(210, KindZero),
                },
            },
            new EntityKind
            {
                Type = "WIPEOUT",
                Marker = "AcDbWipeout",
                Body = RasterBody(new[] { 1.0, 1.0 }),
            },
            new EntityKind
            {
                Type = "IMAGE",
                Marker = "AcDbRasterImage",
                Body = RasterBody(new[] { 0.0, 0.0 }),
            },
            new EntityKind
            {
                Type = "TOLERANCE",
                Marker = "AcDbFcf",
                // The dimension style (3) is the drawing's current one.
                Body = new[]
                {
                    Has(3),
                    Has(10, KindZero),
                    Has(1, string.Empty),
                    Has(210, new[] { 0.0, 0.0, 1.0 }),
                    Has(11, new[] { 1.0, 0.0, 0.0 }),
                },
            },
            new EntityKind
            {
                Type = "MULTILEADER",
                Marker = "AcDbMLeader",
                Body = Array.Empty<KeyValuePair<int, object>>(),
                // AutoCAD 2021 also makes one of the marker alone, of a text and leader of its own; this does not.
                Enough = body => body.Exists(p => p.Key == 300 && "CONTEXT_DATA{".Equals(p.Value as string)),
            },
            new EntityKind
            {
                Type = "ACAD_TABLE",
                Marker = "AcDbBlockReference",
                Body = Array.Empty<KeyValuePair<int, object>>(),
                Enough = body =>
                    body.Exists(p => p.Key == 100 && "AcDbTable".Equals(p.Value as string))
                    && body.Exists(p => p.Key == 10),
            },
            new EntityKind
            {
                Type = "REGION",
                Marker = "AcDbModelerGeometry",
                Body = Array.Empty<KeyValuePair<int, object>>(),
                // Without the lines of its solid (1) AutoCAD 2021 answers as if it had made one and lists nothing.
                Enough = body => body.Exists(p => p.Key == 70) && body.Exists(p => p.Key == 1),
            },
        };

        /// <summary>The body of a WIPEOUT and of an IMAGE, which differ in the pixels (13) a list that gives none makes.</summary>
        private static KeyValuePair<int, object>[] RasterBody(double[] pixels) =>
            new[]
            {
                Has(90, 0),
                Has(10, KindZero),
                Has(11, new[] { 1.0, 0.0, 0.0 }),
                Has(12, new[] { 0.0, 1.0, 0.0 }),
                Has(13, pixels),
                Has(340, "0"),
                Has(70, 7),
                Has(280, 0),
                Has(281, 50),
                Has(282, 50),
                Has(283, 0),
                Has(290, 0),
                Has(360, "0"),
                Has(71, 0),
                Has(91, 0),
            };

        private static EntityKind EntityKindOf(string type) => Array.Find(EntityKinds, k => k.Type == type);

        /// <summary>
        /// The groups of the body of the list of a kind: those from its subclass marker on, without the head groups, which a list
        /// may give anywhere, and with those AutoCAD fills in put where its list has them; null where the list lacks what the
        /// entity cannot be made without.
        /// </summary>
        private static List<KeyValuePair<int, object>> KindBody(
            CadDocument document,
            EntityKind kind,
            List<KeyValuePair<int, object>> given
        )
        {
            var body = new List<KeyValuePair<int, object>>();
            int at = given.FindIndex(p => p.Key == 100 && kind.Marker.Equals(p.Value as string));

            for (int i = at; i >= 0 && i < given.Count && given[i].Key != -3; i++)
            {
                KeyValuePair<int, object> pair = given[i];

                if (pair.Key >= 0 && !LispEntityData.IsHeadCode(pair.Key))
                {
                    body.Add(pair);
                }
            }

            if (
                at < 0
                || (kind.Enough != null && !kind.Enough(body))
                || (kind.Type == "MLINE" && !NameMultilineStyle(document, body))
            )
            {
                return null;
            }

            // AutoCAD 2021 gives a TOLERANCE of a style the drawing does not have its current one.
            string current = string.IsNullOrEmpty(document.Database.Dimstyle) ? "Standard" : document.Database.Dimstyle;

            if (kind.Type == "TOLERANCE")
            {
                body.RemoveAll(p => p.Key == 3 && FindTableRecord(document, "DIMSTYLE", p.Value as string) == null);
            }

            for (int slot = 0; slot < kind.Body.Length; slot++)
            {
                int code = kind.Body[slot].Key;
                object value = kind.Type == "TOLERANCE" && code == 3 ? current : kind.Body[slot].Value;

                if (value == null || body.Exists(p => p.Key == code))
                {
                    continue;
                }

                // Before the first group the order has later.
                int before = body.FindIndex(p => Array.FindIndex(kind.Body, k => k.Key == p.Key) > slot);
                body.Insert(before < 0 ? body.Count : before, new KeyValuePair<int, object>(code, value));
            }

            return body;
        }

        // AutoCAD 2021 makes a MLINE of the style a list names by its object (340) or, without that, by its name (2), and none
        // of a list that names no style; the 340 is added where the list has the name alone.
        private static bool NameMultilineStyle(CadDocument document, List<KeyValuePair<int, object>> body)
        {
            int at = body.FindIndex(p => p.Key == 340);

            if (at >= 0)
            {
                return body[at].Value is LispEntityName entity
                    && FindItem(document, entity.Handle)?.Type == "MLINESTYLE";
            }

            int named = body.FindIndex(p => p.Key == 2);
            DxfMlineStyle style =
                named < 0 || document.Database.MLStyleDictionary == null
                    ? null
                    : document
                        .Database.MLStyleDictionary.Select(e => e.Value as DxfMlineStyle)
                        .FirstOrDefault(s =>
                            s != null
                            && string.Equals(s.Name, body[named].Value as string, StringComparison.OrdinalIgnoreCase)
                        );

            if (style == null)
            {
                // A drawing without a style gets STANDARD when the entity is placed, as the MLINE command gives it.
                return named >= 0
                    && string.Equals(body[named].Value as string, "Standard", StringComparison.OrdinalIgnoreCase);
            }

            body.Insert(named + 1, new KeyValuePair<int, object>(340, new LispEntityName(style.Handle)));
            return true;
        }

        // Whether the library takes the entity into a drawing of this version: it refuses a wipeout of no boundary (which
        // AutoCAD 2021 makes, and crashes opening the file it saves it in) and a region whose solid it cannot read. Asked of a
        // drawing of its own first, since a refusal inside the edit takes the whole command back.
        private static bool Takes(CadDocument document, DxfDatabase fragment)
        {
            try
            {
                var trial = new DxfDatabase(document.Database.File.Version ?? "AC1032");
                fragment.WblockCloneObjects(fragment.ModelSpace.ToList(), trial.ModelSpace);
                return true;
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("LispDrawing: entmake cannot add the entity it was given.", exception);
                return false;
            }
        }

        /// <summary>
        /// The placement of an entity of a kind: the record is read from a small DXF of its groups and copied in, and then given
        /// its groups again in the drawing, where the objects they name (a multiline's style, an image's definition) are. An image
        /// with a definition gets an IMAGEDEF_REACTOR of its own, as AutoCAD gives it, whatever 360 the list has.
        /// </summary>
        private static Placement PrepareKind(
            CadCommandSession session,
            EntityKind kind,
            string layer,
            List<KeyValuePair<int, object>> look,
            List<KeyValuePair<int, object>> body
        )
        {
            var head = new List<KeyValuePair<int, string>>
            {
                new KeyValuePair<int, string>(100, "AcDbEntity"),
                new KeyValuePair<int, string>(8, layer),
            };
            head.AddRange(LispEntityData.ToGroups(kind.Type, look));
            var text = new System.Text.StringBuilder();
            WriteGroup(text, 0, kind.Type);

            foreach (KeyValuePair<int, string> group in head.Concat(LispEntityData.ToGroups(kind.Type, body)))
            {
                WriteGroup(text, group.Key, group.Value);
            }

            DxfDatabase fragment;

            try
            {
                fragment = DxfDatabase.Parse(Wrap(text.ToString()));
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("LispDrawing: entmake could not read the entity it was given.", exception);
                return null;
            }

            Placement copy = PlaceFragment(fragment);

            if (copy == null || !Takes(session.Document, fragment))
            {
                return null;
            }

            return (s, block, space) =>
            {
                if (kind.Type == "MLINE" && !body.Exists(p => p.Key == 340))
                {
                    CadCommands.EnsureStandardMlineStyle(s.Database);
                    DxfMlineStyle standard = (DxfMlineStyle)s.Database.MLStyleDictionary.GetAt("Standard");
                    body.Insert(
                        body.FindIndex(p => p.Key == 2) + 1,
                        new KeyValuePair<int, object>(340, new LispEntityName(standard.Handle))
                    );
                }

                DxfEntity made = copy(s, block, space);

                if (made == null)
                {
                    return null;
                }

                DxfItem item = made.Item;
                DxfFile file = item.File;
                var named = new List<KeyValuePair<int, object>>(body);

                if (kind.Type == "IMAGE")
                {
                    int definitionAt = named.FindIndex(p => p.Key == 340);
                    DxfItem definition = named[definitionAt].Value is LispEntityName name
                        ? FindItem(s.Document, name.Handle)
                        : null;
                    int reactorAt = named.FindIndex(p => p.Key == 360);
                    named[reactorAt] = new KeyValuePair<int, object>(
                        360,
                        definition?.Type == "IMAGEDEF" ? file.AddImageReactor(item, definition) : "0"
                    );
                }

                int from = 0;

                while (from < item.Groups.Count && item.Groups[from].TypeCode != 100)
                {
                    from++;
                }

                file.ReplaceTail(item, from, head.Concat(LispEntityData.ToGroups(kind.Type, named)).ToList());
                return made;
            };
        }
    }
}
