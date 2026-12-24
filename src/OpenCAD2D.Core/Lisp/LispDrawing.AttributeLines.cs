using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// An ATTRIB or ATTDEF of several lines as AutoLISP sees it: after the lock of its position come the 71 (2 for an ATTRIB, 4
    /// for an ATTDEF), 72 and alignment point 11 of its lines, then <c>(101 . "Embedded Object")</c> and the groups of the MTEXT
    /// it is made of, which repeat codes of the attribute's own. All measured in AutoCAD 2021's console (2026-12-24).
    /// </summary>
    internal static partial class LispDrawing
    {
        // The groups of the embedded MTEXT in the order AutoCAD 2021's entget lists them, with what it gives a list or a record
        // that leaves one out; null where the value is worked out.
        private static readonly (int Code, object Value)[] EmbeddedOrder =
        {
            (10, null),
            (40, null),
            (41, 0.0),
            (46, 0.0),
            (71, 1),
            (72, 5),
            (3, null),
            (1, string.Empty),
            (7, "Standard"),
            (210, new[] { 0.0, 0.0, 1.0 }),
            (11, null),
            (42, 0.0),
            (43, 0.0),
            (50, null),
            (73, 1),
            (44, 1.0),
        };

        /// <summary>
        /// Takes the groups of its lines out of the list of an ATTRIB or ATTDEF: the 71, 72, 340 and 11 after its subclass marker,
        /// wherever the lock of the position (280) stands among them (the library writes it after them, AutoCAD before), and the
        /// embedded object, from the 101 up to the extended data. Null for a list with no embedded object, which is left as it is.
        /// </summary>
        private static List<KeyValuePair<int, object>> TakeLines(string type, List<KeyValuePair<int, object>> groups)
        {
            int embedded = type == "ATTRIB" || type == "ATTDEF" ? groups.FindIndex(p => p.Key == 101) : -1;

            if (embedded < 0)
            {
                return null;
            }

            int end = groups.FindIndex(embedded, p => p.Key == -3);
            end = end < 0 ? groups.Count : end;
            List<KeyValuePair<int, object>> lines = groups.GetRange(embedded, end - embedded);
            groups.RemoveRange(embedded, end - embedded);
            int marker = groups.FindIndex(p =>
                p.Key == 100 && (p.Value as string)?.StartsWith("AcDbAttribute", StringComparison.Ordinal) == true
            );
            var before = new List<KeyValuePair<int, object>>();

            for (int i = marker < 0 ? embedded : marker + 1; i < embedded; i++)
            {
                if (groups[i].Key == 71 || groups[i].Key == 72 || groups[i].Key == 340 || groups[i].Key == 11)
                {
                    before.Add(groups[i]);
                }
            }

            if (marker >= 0)
            {
                for (int i = embedded - 1; i > marker; i--)
                {
                    if (groups[i].Key == 71 || groups[i].Key == 72 || groups[i].Key == 340 || groups[i].Key == 11)
                    {
                        groups.RemoveAt(i);
                    }
                }
            }

            lines.InsertRange(0, before);
            return lines;
        }

        /// <summary>
        /// The groups an ATTRIB or ATTDEF made of a list is given after its own, from the lines of the list (see
        /// <see cref="TakeLines"/>) and the attribute's own groups: as AutoCAD 2021 gives them, the MTEXT stands at the alignment
        /// point (11, else 10) with the attribute's height, whatever 10 and 40 the list gives it, and is 0 wide where it gives no
        /// width. Null where a value cannot be written.
        /// </summary>
        private static List<KeyValuePair<int, string>> LineGroups(
            string type,
            List<KeyValuePair<int, object>> own,
            List<KeyValuePair<int, object>> lines
        )
        {
            int marker = lines.FindIndex(p => p.Key == 101);
            List<KeyValuePair<int, object>> attribute = lines.GetRange(0, marker);
            List<KeyValuePair<int, object>> given = lines.GetRange(marker + 1, lines.Count - marker - 1);
            object Of(List<KeyValuePair<int, object>> from, int code) => from.FindLast(p => p.Key == code).Value;
            object at = Of(attribute, 11) ?? Of(own, 11) ?? Of(own, 10);

            var made = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(71, type == "ATTDEF" ? 4 : 2),
                LispEntityData.Pair(72, Of(attribute, 72) ?? 0),
                LispEntityData.Pair(11, at),
                LispEntityData.Pair(101, "Embedded Object"),
                LispEntityData.Pair(10, at),
                LispEntityData.Pair(40, Of(own, 40) ?? 2.5),
                LispEntityData.Pair(41, Of(given, 41) ?? 0.0),
                LispEntityData.Pair(46, Of(given, 46) ?? 0.0),
                LispEntityData.Pair(71, Of(given, 71) ?? 1),
                LispEntityData.Pair(72, Of(given, 72) ?? 5),
            };
            made.AddRange(given.FindAll(p => p.Key == 3));
            made.Add(LispEntityData.Pair(1, Of(given, 1) ?? string.Empty));

            // As AutoCAD writes them: the style, the normal and the direction only where they are not the usual ones.
            if (Of(given, 7) is string style && !string.Equals(style, "Standard", StringComparison.OrdinalIgnoreCase))
            {
                made.Add(LispEntityData.Pair(7, style));
            }

            if (Of(given, 210) is double[] normal && !IsAxis(normal, 2))
            {
                made.Add(LispEntityData.Pair(210, normal));
            }

            double[] along =
                Of(given, 11) as double[]
                ?? (Of(given, 50) is double turn ? new[] { Math.Cos(turn), Math.Sin(turn), 0.0 } : null);

            if (along != null && !IsAxis(along, 0))
            {
                made.Add(LispEntityData.Pair(11, along));
            }

            made.Add(LispEntityData.Pair(73, Of(given, 73) ?? 1));
            made.Add(LispEntityData.Pair(44, Of(given, 44) ?? 1.0));
            return LispEntityData.CanWrite(type, made.Where(p => p.Key != 101))
                ? LispEntityData.ToGroups(type, made)
                : null;
        }

        // Where the embedded object of a multiline attribute begins in its record, -1 where it has none.
        private static int IndexOfLines(DxfItem item)
        {
            if (item.Type == "ATTRIB" || item.Type == "ATTDEF")
            {
                for (int i = 0; i < item.Groups.Count && item.Groups[i].TypeCode != 1001; i++)
                {
                    if (item.Groups[i].TypeCode == 101)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        /// <summary>
        /// The embedded object of a multiline attribute after an <c>entmod</c>, as AutoCAD 2021 changes it: a group of its lines
        /// given otherwise than listed replaces the object's, except its point 10 and height 40, which are not taken; a new text or
        /// height of the attribute itself goes into it (the text only from a list with no 101, the height where the list's lines
        /// keep theirs). A list with no 101
        /// changes none of them. Null where a value cannot be written.
        /// </summary>
        private static List<KeyValuePair<int, string>> ChangedLines(
            DxfItem item,
            int at,
            List<KeyValuePair<int, object>> listed,
            List<KeyValuePair<int, object>> given,
            List<KeyValuePair<int, object>> before,
            List<KeyValuePair<int, object>> record
        )
        {
            var tail = new List<KeyValuePair<int, string>>();

            for (int i = at; i < item.Groups.Count && item.Groups[i].TypeCode != 1001; i++)
            {
                tail.Add(new KeyValuePair<int, string>(item.Groups[i].TypeCode, item.Groups[i].Value));
            }

            var changed = new List<KeyValuePair<int, object>>();

            if (given != null)
            {
                // Those before the 101 are the attribute's own 71, 72 and 11, which are not the object's.
                List<KeyValuePair<int, object>> now = given.GetRange(
                    given.FindIndex(p => p.Key == 101) + 1,
                    given.Count - given.FindIndex(p => p.Key == 101) - 1
                );
                int marker = listed.FindIndex(p => p.Key == 101);
                List<KeyValuePair<int, object>> was = listed.GetRange(marker + 1, listed.Count - marker - 1);

                foreach (KeyValuePair<int, object> pair in now)
                {
                    if (
                        Array.FindIndex(EmbeddedOrder, o => o.Code == pair.Key) >= 0
                        && pair.Key != 3
                        && pair.Key != 10
                        && pair.Key != 40
                        && pair.Key != 42
                        && pair.Key != 43
                        && !LispEntityData.SameGroups(now, was, pair.Key)
                    )
                    {
                        changed.Add(pair);
                    }
                }

                // The angle of the direction, turned alone, turns the direction with it.
                if (changed.Exists(p => p.Key == 50) && !changed.Exists(p => p.Key == 11))
                {
                    if (changed.Find(p => p.Key == 50).Value is double turn)
                    {
                        changed.Add(LispEntityData.Pair(11, new[] { Math.Cos(turn), Math.Sin(turn), 0.0 }));
                    }
                }
            }

            // The attribute's own text goes into them only where the list has none of the lines.
            foreach (int code in new[] { 1, 40 })
            {
                if (
                    (code != 1 || given == null)
                    && !changed.Exists(p => p.Key == code)
                    && !LispEntityData.SameGroups(record, before, code)
                )
                {
                    changed.Add(LispEntityData.Pair(code, record.FindLast(p => p.Key == code).Value));
                }
            }

            if (!LispEntityData.CanWrite(item.Type, changed))
            {
                return null;
            }

            foreach (KeyValuePair<int, string> group in LispEntityData.ToGroups(item.Type, changed))
            {
                // A new text takes the place of all the pieces of the old one.
                if (group.Key == 1)
                {
                    tail.RemoveAll(g => g.Key == 3);
                }

                int found = tail.FindIndex(g => g.Key == group.Key);

                if (found >= 0)
                {
                    tail[found] = group;
                    continue;
                }

                int rank = Array.FindIndex(EmbeddedOrder, o => o.Code == group.Key);
                int put = tail.FindIndex(g => Array.FindIndex(EmbeddedOrder, o => o.Code == g.Key) > rank);
                tail.Insert(put < 0 ? tail.Count : put, group);
            }

            return tail;
        }

        // Whether a vector is the unit one of an axis, within the tolerance of vectors.
        private static bool IsAxis(double[] vector, int axis) =>
            vector
                .Select((value, i) => Math.Abs(value - (i == axis ? 1.0 : 0.0)))
                .All(off => off <= Tolerance.DefaultEqualVector);

        /// <summary>Puts the groups of its lines into the record of an attribute just made, before its extended data.</summary>
        private static void WriteLines(DxfItem item, List<KeyValuePair<int, string>> lines)
        {
            int at = 0;

            while (at < item.Groups.Count && item.Groups[at].TypeCode != 1001)
            {
                at++;
            }

            var tail = new List<KeyValuePair<int, string>>(lines);

            for (int i = at; i < item.Groups.Count; i++)
            {
                tail.Add(new KeyValuePair<int, string>(item.Groups[i].TypeCode, item.Groups[i].Value));
            }

            item.File.ReplaceTail(item, at, tail);
        }

        /// <summary>
        /// The groups of its lines as <c>entget</c> lists them after an attribute's own: those of the record before the 101, with
        /// the alignment point of the attribute where the record has none for its lines, then the embedded object's in AutoCAD's order with what it gives where the record has none. An ATTRIB's 42 and 43
        /// are the width and height its words take, as AutoCAD 2021 measures them; an ATTDEF's are 0.
        /// </summary>
        private static List<KeyValuePair<int, object>> ListedLines(
            CadDocument document,
            DxfItem item,
            List<KeyValuePair<int, object>> lines,
            object alignment
        )
        {
            int marker = lines.FindIndex(p => p.Key == 101);
            List<KeyValuePair<int, object>> listed = lines.GetRange(0, marker + 1);

            if (alignment != null && !listed.Exists(p => p.Key == 11))
            {
                listed.Insert(marker, new KeyValuePair<int, object>(11, alignment));
            }
            List<KeyValuePair<int, object>> left = lines.GetRange(marker + 1, lines.Count - marker - 1);
            double[] along =
                left.Find(p => p.Key == 11).Value as double[]
                ?? (
                    left.Find(p => p.Key == 50).Value is double turn
                        ? new[] { Math.Cos(turn), Math.Sin(turn), 0.0 }
                        : new[] { 1.0, 0.0, 0.0 }
                );
            double wide = 0.0;
            double high = 0.0;

            if (DxfEntity.Of(item) is DxfAttributeReference attribute && attribute.MTextAttribute is DxfMText text)
            {
                // The MTEXT is in no file, so it is told which drawing's fonts and style lay it out.
                string style = left.Find(p => p.Key == 7).Value as string ?? "Standard";
                text.MeasuredIn = document.Database;

                if (document.Database.TextStyleTable.Has(style))
                {
                    text.TextStyle = document.Database.TextStyleTable[style];
                }

                MeasureWords(document, text, out wide, out high);
            }

            foreach ((int code, object value) in EmbeddedOrder)
            {
                List<KeyValuePair<int, object>> held = left.FindAll(p => p.Key == code);
                left.RemoveAll(p => p.Key == code);
                object worked =
                    code == 11 ? along
                    : code == 50 ? Math.Atan2(along[1], along[0])
                    : code == 42 ? wide
                    : code == 43 ? high
                    : value;

                if (code == 42 || code == 43 || (held.Count == 0 && worked != null))
                {
                    listed.Add(LispEntityData.Pair(code, worked));
                }
                else
                {
                    listed.AddRange(held);
                }
            }

            // What the order does not name, the columns among it, comes last.
            listed.AddRange(left);
            return listed;
        }
    }
}
