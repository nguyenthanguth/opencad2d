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
    /// TOLERANCE, an IMAGE, a MULTILEADER, an ACAD_TABLE and a REGION. The record holds the list's own groups from its
    /// subclass marker on, with what AutoCAD 2021's console filled in where the list left a group out (2026-12-23).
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
                // Its groups are filled by section (see FilledLeader).
                Body = Array.Empty<KeyValuePair<int, object>>(),
            },
            new EntityKind
            {
                Type = "ACAD_TABLE",
                Marker = "AcDbBlockReference",
                Body = Array.Empty<KeyValuePair<int, object>>(),
                Enough = IsEvenTable,
            },
            new EntityKind
            {
                Type = "REGION",
                Marker = "AcDbModelerGeometry",
                Body = Array.Empty<KeyValuePair<int, object>>(),
                // Without the lines of its solid (1) AutoCAD 2021 answers as if it had made one and lists nothing.
                Enough = body => HasSolidLines(body) && !HasMarker(body, "AcDb3dSolid"),
            },
            new EntityKind
            {
                Type = "BODY",
                Marker = "AcDbModelerGeometry",
                Body = Array.Empty<KeyValuePair<int, object>>(),
                Enough = body => HasSolidLines(body) && !HasMarker(body, "AcDb3dSolid"),
            },
            new EntityKind
            {
                Type = "3DSOLID",
                Marker = "AcDbModelerGeometry",
                Body = Array.Empty<KeyValuePair<int, object>>(),
                // With its AcDb3dSolid marker AutoCAD 2021 also wants the 2 and the 350 of its own list, whatever they hold.
                // Our list of a solid of a drawing of R2007 or R2010 has no 2, and of one before R2007 none of the three.
                Enough = body =>
                    HasSolidLines(body) && (!HasMarker(body, "AcDb3dSolid") || body.Exists(p => p.Key == 350)),
            },
        };

        // A region, body or solid is its modeler's version (70), which is 1, and the lines of its solid (1, with 3 for a long
        // one). The first number of the first line is the version, 22300 the newest AutoCAD 2021 reads, the second how many
        // records there are, each ending in #.
        // AutoCAD 2021 makes an empty solid of lines cut short, and opens no DWG that holds them.
        private static bool HasSolidLines(List<KeyValuePair<int, object>> body)
        {
            if (
                !body.Exists(p => p.Key == 1)
                || !body.Exists(p => p.Key == 70 && p.Value is int version && version == 1)
            )
            {
                return false;
            }

            List<string> lines = body.Where(p => p.Key == 1 || p.Key == 3)
                .Select(p => DxfUnknownEntity.Plain((string)p.Value))
                .ToList();
            string[] head = Words(lines[0]);

            if (
                head.Length < 2
                || !int.TryParse(head[0], NumberStyles.None, CultureInfo.InvariantCulture, out int modeler)
                || modeler > 22300
                || !int.TryParse(head[1], NumberStyles.None, CultureInfo.InvariantCulture, out int count)
            )
            {
                return false;
            }

            // The two lines after the first name the program and the tolerances.
            string[][] records = string.Concat(lines.Skip(3)).Split('#').Select(Words).ToArray();
            return records.Length > count && HangsTogether(records);
        }

        private static string[] Words(string line) => line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        // Whether each record of a solid that is reached from its body names one of the next kind, by its number ($4): a body
        // a lump, a lump a shell, a shell a face or a wire, a loop a coedge and a coedge an edge.
        private static bool HangsTogether(string[][] records)
        {
            string KindOf(string[] record)
            {
                string name = record.Length == 0 ? string.Empty : record[0];
                return name.Substring(name.LastIndexOf('-') + 1);
            }

            int first = Array.FindIndex(records, r => KindOf(r) == "body");

            if (first < 0)
            {
                return false;
            }

            var seen = new HashSet<int> { first };
            var open = new Stack<int>(seen);

            while (open.Count > 0)
            {
                string[] record = records[open.Pop()];
                bool found = false;
                string kind = KindOf(record);
                string next =
                    kind == "body" ? "lump"
                    : kind == "lump" ? "shell"
                    : kind == "shell" ? "face wire subshell"
                    : kind == "loop" ? "coedge"
                    : kind == "coedge" ? "edge"
                    : null;

                foreach (string word in record.Where(w => w[0] == '$'))
                {
                    if (
                        !int.TryParse(word.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int to)
                        || to >= records.Length
                    )
                    {
                        continue;
                    }

                    found |= next != null && Array.IndexOf(next.Split(' '), KindOf(records[to])) >= 0;

                    if (seen.Add(to))
                    {
                        open.Push(to);
                    }
                }

                if (next != null && !found)
                {
                    return false;
                }
            }

            return true;
        }

        // Whether the lines of a solid read as one: not where a record names one that is not of the kind it needs.
        private static bool ReadsAsSolid(DxfDatabase fragment) =>
            fragment
                .ModelSpace.OfType<DxfUnknownEntity>()
                .All(solid =>
                    solid.GetWireframe(0, Tolerance.Default) is DxfWireframe wires
                    && !wires.Skipped.Any(s => s.Key == "ACIS data" || s.Key == "face of no surface")
                );

        /// <summary>Whether a type is one whose list carries a solid of the modeler.</summary>
        internal static bool IsSolidType(string type) => type == "REGION" || type == "BODY" || type == "3DSOLID";

        // Takes the groups of the solid out of the changes to a region, body or solid; false where the list has it with its
        // marker and AutoCAD 2021 can read no solid of it. Without the marker AutoCAD passes over the lines it gives. The solid
        // makes the entity the lines are of; it is null where they are as they were, or passed over.
        private static bool TakeSolidLines(
            CadCommandSession session,
            string type,
            List<KeyValuePair<int, object>> given,
            List<KeyValuePair<int, object>> listed,
            List<KeyValuePair<int, object>> changes,
            out Placement solid
        )
        {
            bool OfLines(KeyValuePair<int, object> p) => p.Key == 1 || p.Key == 3 || p.Key == 70;

            solid = null;
            changes.RemoveAll(p => OfLines(p) || p.Key == 290 || p.Key == 2 || p.Key == 350);
            EntityKind kind = EntityKindOf(type);

            if (!HasMarker(given, kind.Marker) || given.Where(OfLines).SequenceEqual(listed.Where(OfLines)))
            {
                return true;
            }

            List<KeyValuePair<int, object>> body = KindBody(session.Document, kind, given);
            solid = body == null ? null : PrepareKind(session, kind, "0", new List<KeyValuePair<int, object>>(), body);
            return solid != null;
        }

        // Gives an entity the solid of one made of other lines, as the drawing's version holds it, and erases that one.
        private static void GiveSolid(DxfItem item, DxfEntity made)
        {
            DxfFile file = item.File;
            byte[] sab = file.AcisData(made.Handle);

            if (sab == null)
            {
                List<KeyValuePair<int, string>> groups = item.Groups.Select(g => LineOf(g)).ToList();
                int at = groups.FindIndex(g => g.Key == 70) + 1;
                groups.RemoveAll(g => g.Key == 1 || g.Key == 3);
                groups.InsertRange(at, made.Item.Groups.Where(g => g.TypeCode == 1 || g.TypeCode == 3).Select(LineOf));
                file.ReplaceTail(item, 0, groups);
            }
            else if (!file.SetAcisData(item.Handle, sab))
            {
                file.AddAcisData(item.Handle, sab);
            }

            made.Erase();
        }

        private static KeyValuePair<int, string> LineOf(DxfTypedValue group) =>
            new KeyValuePair<int, string>(group.TypeCode, group.Value);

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
                Has(14),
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
                    // A flag (290 to 299) is 0 or 1 in a file: AutoCAD 2021 refuses a DXF with any other.
                    body.Add(
                        pair.Key >= 290 && pair.Key <= 299 && pair.Value is int flag && flag != 0
                            ? new KeyValuePair<int, object>(pair.Key, 1)
                            : pair
                    );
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

            // AutoCAD 2021 gives a TOLERANCE of a style the drawing does not have its current one, and its direction at a
            // length of one.
            string current = string.IsNullOrEmpty(document.Database.Dimstyle) ? "Standard" : document.Database.Dimstyle;

            if (kind.Type == "TOLERANCE")
            {
                body.RemoveAll(p => p.Key == 3 && FindTableRecord(document, "DIMSTYLE", p.Value as string) == null);
                UnitDirection(body);
            }

            // The solid is made from the lines; a 290 and its GUID (2) say it is in the data store of the drawing it was in.
            // The solid's history (350) names an object of the drawing it was in; AutoCAD 2021's copy has none.
            if (IsSolidType(kind.Type))
            {
                body.RemoveAll(p =>
                    p.Key == 290 || p.Key == 2 || p.Key == 350 || (p.Key == 100 && !kind.Marker.Equals(p.Value))
                );

                // AutoCAD 2021 discards a DXF of R2007 or R2010 whose solid has no history; an older one has none written.
                if (kind.Type == "3DSOLID")
                {
                    body.Add(LispEntityData.Pair(100, "AcDb3dSolid"));
                    body.Add(LispEntityData.Pair(350, "0"));
                }
            }

            if (kind.Type == "MULTILEADER")
            {
                return FilledLeader(document, body);
            }

            if (kind.Type == "ACAD_TABLE")
            {
                return FilledTable(document, body);
            }

            // The fields of a WIPEOUT and an IMAGE are read in order, whatever order the list has them in.
            if (kind.Type == "WIPEOUT" || kind.Type == "IMAGE")
            {
                body = body.OrderBy(p => p.Key == 100 ? -1 : SlotOf(kind.Body, p.Key)).ToList();
            }

            Fill(body, kind.Body);

            if (kind.Type == "TOLERANCE" && !body.Exists(p => p.Key == 3))
            {
                body.Insert(body.FindIndex(p => p.Key == 100) + 1, new KeyValuePair<int, object>(3, current));
            }

            return (kind.Type != "WIPEOUT" && kind.Type != "IMAGE") || GiveBoundary(document, kind.Type, body)
                ? body
                : null;
        }

        private static int SlotOf(IReadOnlyList<KeyValuePair<int, object>> order, int code)
        {
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i].Key == code)
                {
                    return i;
                }
            }

            return order.Count;
        }

        /// <summary>Puts the defaults of the order the list lacks before the first group the order has later.</summary>
        private static void Fill(List<KeyValuePair<int, object>> body, IReadOnlyList<KeyValuePair<int, object>> order)
        {
            for (int slot = 0; slot < order.Count; slot++)
            {
                int code = order[slot].Key;
                object value = order[slot].Value;

                if (value == null || body.Exists(p => p.Key == code))
                {
                    continue;
                }

                int before = body.FindIndex(p =>
                {
                    int at = SlotOf(order, p.Key);
                    return at < order.Count && at > slot;
                });
                body.Insert(before < 0 ? body.Count : before, new KeyValuePair<int, object>(code, value));
            }
        }

        private static void UnitDirection(List<KeyValuePair<int, object>> body)
        {
            int at = body.FindIndex(p => p.Key == 11);

            if (at >= 0 && body[at].Value is double[] given)
            {
                double length = Math.Sqrt(given.Sum(c => c * c));

                if (length > Tolerance.Default.EqualPoint)
                {
                    body[at] = new KeyValuePair<int, object>(11, given.Select(c => c / length).ToArray());
                }
            }
        }

        // A rectangle (71 = 1) has two corners (14) or more, a polygon (71 = 2) three. AutoCAD 2021 crashes opening a file
        // that holds an image of no boundary, and gives an image of a list without one the rectangle of all its pixels (13,
        // else those of its definition); with no pixels to give it, as of a wipeout with no boundary, there is nothing to make.
        private static bool GiveBoundary(CadDocument document, string type, List<KeyValuePair<int, object>> body)
        {
            int kind = body.FindLast(p => p.Key == 71).Value as int? ?? 0;
            int corners = body.Count(p => p.Key == 14);
            int countAt = body.FindIndex(p => p.Key == 91);

            if ((kind == 1 && corners >= 2) || (kind == 2 && corners >= 3))
            {
                body[countAt] = new KeyValuePair<int, object>(91, corners);
                return true;
            }

            if (type != "IMAGE")
            {
                return false;
            }

            int pixelsAt = body.FindIndex(p => p.Key == 13);
            var pixels = body[pixelsAt].Value as double[];

            if (pixels == null || pixels[0] <= 0 || pixels[1] <= 0)
            {
                pixels = DefinedPixels(document, body.Find(p => p.Key == 340).Value);

                if (pixels == null)
                {
                    return false;
                }

                body[pixelsAt] = new KeyValuePair<int, object>(13, pixels);
            }

            body.RemoveAll(p => p.Key == 14);
            body[body.FindIndex(p => p.Key == 71)] = new KeyValuePair<int, object>(71, 1);
            countAt = body.FindIndex(p => p.Key == 91);
            body[countAt] = new KeyValuePair<int, object>(91, 2);
            body.Insert(countAt + 1, new KeyValuePair<int, object>(14, new[] { -0.5, -0.5 }));
            body.Insert(countAt + 2, new KeyValuePair<int, object>(14, new[] { pixels[0] - 0.5, pixels[1] - 0.5 }));
            return true;
        }

        private static double[] DefinedPixels(CadDocument document, object name)
        {
            DxfItem definition = name is LispEntityName entity ? FindItem(document, entity.Handle) : null;

            if (definition?.Type != "IMAGEDEF")
            {
                return null;
            }

            double Of(int code) =>
                double.TryParse(
                    definition.Groups.FirstOrDefault(g => g.TypeCode == code).Value,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double real
                )
                    ? real
                    : 0.0;

            double wide = Of(10);
            double high = Of(20);
            return wide > 0 && high > 0 ? new[] { wide, high } : null;
        }

        // The rows (91) and columns (92) of a table have a height (141) and a width (142) each, and a cell (171) for each of
        // them: the library cannot draw another, and an edit it fails takes the whole routine back.
        private static bool IsEvenTable(List<KeyValuePair<int, object>> body)
        {
            int at = body.FindIndex(p => p.Key == 100 && "AcDbTable".Equals(p.Value as string));

            if (at < 0 || !body.Exists(p => p.Key == 10))
            {
                return false;
            }

            List<KeyValuePair<int, object>> table = body.Skip(at).ToList();
            double rows = table.Exists(p => p.Key == 91) ? Convert.ToDouble(table.Find(p => p.Key == 91).Value) : 0;
            double columns = table.Exists(p => p.Key == 92) ? Convert.ToDouble(table.Find(p => p.Key == 92).Value) : 0;
            return table.Count(p => p.Key == 141) == rows
                && table.Count(p => p.Key == 142) == columns
                && table.Count(p => p.Key == 171) == rows * columns;
        }

        // What AutoCAD 2021 fills in of a table's groups, those of the block reference and those of the table up to the
        // heights of its rows. A list that names its table's block is a copy of a table, whose reference stays as it is; it
        // gets the table's groups all the same, for AutoCAD 2021 crashes listing a table of a DWG that has no style (342).
        private static List<KeyValuePair<int, object>> FilledTable(
            CadDocument document,
            List<KeyValuePair<int, object>> body
        )
        {
            int split = body.FindIndex(p => p.Key == 100 && "AcDbTable".Equals(p.Value as string));
            int cells = body.FindIndex(split, p => p.Key == 141 || p.Key == 142 || p.Key == 171);
            cells = cells < 0 ? body.Count : cells;
            List<KeyValuePair<int, object>> reference = body.GetRange(0, split);
            List<KeyValuePair<int, object>> table = body.GetRange(split, cells - split);
            if (!HasTableBlock(document, body))
            {
                Fill(
                    reference,
                    new[]
                    {
                        Has(2),
                        Has(10),
                        Has(41, 1.0),
                        Has(42, 1.0),
                        Has(43, 1.0),
                        Has(50, 0.0),
                        Has(70, 0),
                        Has(71, 0),
                        Has(44, 0.0),
                        Has(45, 0.0),
                        Has(210, new[] { 0.0, 0.0, 1.0 }),
                    }
                );
            }

            string style = CadTableStyleEditor
                .Find(document.Database, CadTableStyleEditor.Current(document.Database))
                ?.Handle;
            Fill(
                table,
                new[]
                {
                    Has(280, 0),
                    Has(342, style == null ? null : new LispEntityName(style)),
                    Has(343),
                    Has(11, new[] { 1.0, 0.0, 0.0 }),
                    Has(90, 22),
                    Has(91, 0),
                    Has(92, 0),
                    Has(93, 0),
                    Has(94, 0),
                    Has(95, 0),
                    Has(96, 0),
                }
            );
            return reference.Concat(table).Concat(body.Skip(cells)).ToList();
        }

        // Whether a table's list names a block of its own that is in the drawing, by name (2) and record (343).
        private static bool HasTableBlock(CadDocument document, List<KeyValuePair<int, object>> body) =>
            body.Find(p => p.Key == 343).Value is LispEntityName record
            && FindItem(document, record.Handle) is DxfItem named
            && named.Type == "BLOCK_RECORD"
            && string.Equals(
                named.Groups.FirstOrDefault(g => g.TypeCode == 2).Value?.Trim(),
                body.Find(p => p.Key == 2).Value as string,
                StringComparison.OrdinalIgnoreCase
            );

        // AutoCAD 2021 reads the groups of a MLINE's vertices in order, as many as the counts say: each of the 72 vertices has
        // its point, its two directions (11, 12, 13) and for each of the 73 elements the parameters of its line (74 and as
        // many 41) and of its fill (75 and as many 42). With a group left out it reads what is not there, and crashes in
        // entmake or opening the file. A 75 it may be without, which it takes as none.
        private static bool FitElements(List<KeyValuePair<int, object>> body)
        {
            int at = body.FindIndex(p => p.Key == 11);
            int vertices = body.FindLast(p => p.Key == 72).Value as int? ?? 0;

            if (at < 0)
            {
                return vertices == 0 && !body.Exists(p => p.Key == 74 || p.Key == 41 || p.Key == 75 || p.Key == 42);
            }

            int elements = body.FindLast(p => p.Key == 73).Value as int? ?? 0;

            bool Next(int code)
            {
                if (at < body.Count && body[at].Key == code)
                {
                    at++;
                    return true;
                }

                return false;
            }

            bool Parameters(int countCode, int code)
            {
                int count = at < body.Count && body[at].Key == countCode ? body[at].Value as int? ?? -1 : -1;

                if (count < 0)
                {
                    return false;
                }

                for (at++; count > 0 && Next(code); count--) { }

                return count == 0;
            }

            if (elements <= 0 || body.Count(p => p.Key == 11) != vertices)
            {
                return false;
            }

            for (int vertex = 0; vertex < vertices; vertex++)
            {
                if (!Next(11) || !Next(12) || !Next(13))
                {
                    return false;
                }

                for (int element = 0; element < elements; element++)
                {
                    if (!Parameters(74, 41))
                    {
                        return false;
                    }

                    if (at == body.Count || body[at].Key != 75)
                    {
                        body.Insert(at, new KeyValuePair<int, object>(75, 0));
                    }

                    if (!Parameters(75, 42))
                    {
                        return false;
                    }
                }
            }

            return at == body.Count;
        }

        // Whether the element data of an entmod's list, or of the record it makes, fit its counts (see FitElements). With a
        // group taken away AutoCAD 2021 reads what is not there, and with every 74 and 41 away it crashes.
        private static bool MlineElementsFit(List<KeyValuePair<int, object>> pairs)
        {
            int from = pairs.FindIndex(p => p.Key == 100 && "AcDbMline".Equals(p.Value as string));
            List<KeyValuePair<int, object>> body = pairs
                .Skip(Math.Max(from, 0))
                .TakeWhile(p => p.Key != -3 && p.Key < 1000)
                .Where(p => !LispEntityData.IsHeadCode(p.Key))
                .ToList();
            return FitElements(body);
        }

        // AutoCAD 2021 makes a MLINE of the style a list names by its object (340) or, without that, by its name (2), and none
        // of a list that names no style; the 340 is added where the list has the name alone.
        private static bool NameMultilineStyle(CadDocument document, List<KeyValuePair<int, object>> body)
        {
            if (!FitElements(body))
            {
                return false;
            }

            int at = body.FindIndex(p => p.Key == 340);

            if (at >= 0)
            {
                if (
                    !(body[at].Value is LispEntityName entity)
                    || FindItem(document, entity.Handle)?.Type != "MLINESTYLE"
                )
                {
                    return false;
                }

                NameStyle(document, body, entity.Handle);
                return true;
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

        // The name (2) of a MLINE is that of the style its 340 is, whatever the list says.
        private static void NameStyle(CadDocument document, List<KeyValuePair<int, object>> body, string handle)
        {
            DxfMlineStyle style = document
                .Database.MLStyleDictionary?.Select(e => e.Value as DxfMlineStyle)
                .FirstOrDefault(s => s != null && string.Equals(s.Handle, handle, StringComparison.OrdinalIgnoreCase));

            if (style == null)
            {
                return;
            }

            int named = body.FindIndex(p => p.Key == 2);

            if (named < 0)
            {
                body.Insert(
                    body.FindIndex(p => p.Key == 340),
                    new KeyValuePair<int, object>(2, style.Name.ToUpperInvariant())
                );
            }
            else if (!string.Equals(body[named].Value as string, style.Name, StringComparison.OrdinalIgnoreCase))
            {
                body[named] = new KeyValuePair<int, object>(2, style.Name.ToUpperInvariant());
            }
        }

        // Whether the library takes the entity into a drawing of this version: it refuses a wipeout of no boundary (which
        // AutoCAD 2021 makes, and crashes opening the file it saves it in) and a region whose solid it cannot read. Asked of a
        // drawing of its own first, since a refusal inside the edit takes the whole command back.
        private static bool Takes(CadDocument document, DxfDatabase fragment)
        {
            try
            {
                var trial = new DxfDatabase(document.Database.File.Version ?? "AC1032");

                // The trial has no linetypes but its own: that of the entity is asked of the drawing when it is placed.
                foreach (DxfEntity entity in fragment.ModelSpace)
                {
                    if (!string.IsNullOrEmpty(entity.Linetype) && !trial.LinetypeTable.Has(entity.Linetype))
                    {
                        trial.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = entity.Linetype });
                    }
                }

                fragment.WblockCloneObjects(fragment.ModelSpace.ToList(), trial.ModelSpace);

                foreach (DxfTable table in trial.ModelSpace.OfType<DxfTable>().ToList())
                {
                    table.RecomputeTableBlock();
                }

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
                // The solid of a region is lines, which a DXF of R2010 has and the copy turns into what the drawing's version
                // holds: from one of R2013, a drawing of R2013 would keep the lines, and AutoCAD 2021 refuse the file.
                fragment = DxfDatabase.Parse(Wrap(text.ToString(), IsSolidType(kind.Type) ? "AC1024" : "AC1027"));
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("LispDrawing: entmake could not read the entity it was given.", exception);
                return null;
            }

            Placement copy = PlaceFragment(fragment);

            if (
                copy == null
                || (IsSolidType(kind.Type) && !ReadsAsSolid(fragment))
                || !Takes(session.Document, fragment)
            )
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

                // A solid keeps the groups of the copy, which has it as this drawing's version writes it.
                if (IsSolidType(kind.Type))
                {
                    return made;
                }

                // The head of the copy stays (its space, 67, among it); the groups of its subclasses are the list's.
                int from = 0;

                while (
                    from < item.Groups.Count
                    && !(item.Groups[from].TypeCode == 100 && item.Groups[from].Value.Trim() != "AcDbEntity")
                )
                {
                    from++;
                }

                file.ReplaceTail(item, from, LispEntityData.ToGroups(kind.Type, named).ToList());

                if (made is DxfTable drawn && !HasTableBlock(s.Document, named))
                {
                    CadTableEditor.RedrawKeepingRows(drawn, s.Document);
                }

                return made;
            };
        }
    }
}
