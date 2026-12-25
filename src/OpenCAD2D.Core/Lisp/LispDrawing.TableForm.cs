using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The lists of a table (ACAD_TABLE) in a drawing of R2000 or R2004. AutoCAD 2021 holds a table of any drawing in the form of
    /// R2007 and later, each cell with its value (301 CELL_VALUE to 304 ACVALUE_END), and so <c>entget</c> gives it: 251 groups of
    /// a table of 4 rows and 3 columns of a drawing of R2004, where the file has 163. The library's converter of versions turns
    /// the record one way and the other.
    /// </summary>
    internal static partial class LispDrawing
    {
        // The newest version: what AutoCAD's lists are of.
        private const string ListedVersion = "AC1032";

        // Whether a table of the drawing is written in the form of before R2007.
        private static bool HoldsOldTables(CadDocument document) =>
            string.CompareOrdinal(document.Database.Version, "AC1021") < 0;

        /// <summary>
        /// The groups <c>entget</c> reads of an object: those the file holds, but for a table of a drawing before R2007 those of the
        /// form of R2018.
        /// </summary>
        private static IReadOnlyList<DxfTypedValue> ListedGroups(CadDocument document, DxfItem item)
        {
            if (item.Type != "ACAD_TABLE" || !HoldsOldTables(document))
            {
                return item.Groups;
            }

            List<KeyValuePair<int, string>> up = TableInForm(
                document,
                Pairs(item),
                document.Database.Version,
                ListedVersion
            );
            return up == null ? item.Groups : up.Select(g => DxfTypedValue.Read(g.Key, g.Value)).ToList();
        }

        /// <summary>
        /// The groups <c>entmod</c> writes to a table of a drawing before R2007, of the list it was given in the form of R2018; the
        /// groups as they are for every other object; null where the converter gives no table back. The older form does not come
        /// back whole from the newer one (a cell's field is held in objects beside the table), so the drawing's own record is
        /// written, with those groups alone that the change turns into others.
        /// </summary>
        private static List<KeyValuePair<int, string>> WrittenGroups(
            CadDocument document,
            DxfItem item,
            List<KeyValuePair<int, string>> listed,
            List<KeyValuePair<int, string>> groups
        )
        {
            if (item.Type != "ACAD_TABLE" || !HoldsOldTables(document))
            {
                return groups;
            }

            string version = document.Database.Version;
            List<KeyValuePair<int, string>> was = TableInForm(document, listed, ListedVersion, version);
            List<KeyValuePair<int, string>> now = TableInForm(document, groups, ListedVersion, version);

            if (now == null)
            {
                return null;
            }

            // The head stays as the drawing holds it: the converter drops the extension dictionary.
            List<KeyValuePair<int, string>> written = Pairs(item).TakeWhile(g => g.Key != 100).ToList();
            List<KeyValuePair<int, string>> own = Pairs(item).SkipWhile(g => g.Key != 100).ToList();
            was = was?.SkipWhile(g => g.Key != 100).ToList();
            now = now.SkipWhile(g => g.Key != 100).ToList();

            // Cells added or taken away: the record is the converter's.
            written.AddRange(
                was == null || was.Count != own.Count || now.Count != own.Count
                    ? now
                    : own.Select((g, i) => was[i].Equals(now[i]) ? g : now[i])
            );
            return written;
        }

        private static IEnumerable<KeyValuePair<int, string>> Pairs(DxfItem item) =>
            item.Groups.Select(g => new KeyValuePair<int, string>(g.TypeCode, g.Value));

        // A table's record in another version's form: a file of that record and of what its extension dictionary owns, where the
        // older form keeps the numbers and the rest of the newer one, converted. Null where the converter turns the table into
        // something else.
        private static List<KeyValuePair<int, string>> TableInForm(
            CadDocument document,
            IEnumerable<KeyValuePair<int, string>> groups,
            string from,
            string to
        )
        {
            var table = groups.Where(g => g.Key != 0).ToList();
            var text = new StringBuilder("0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\n");
            text.Append(from).Append("\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n");
            Append(text, "ACAD_TABLE", table);
            text.Append("0\nENDSEC\n0\nSECTION\n2\nOBJECTS\n");
            int at = table.FindIndex(g => g.Key == 102 && g.Value == "{ACAD_XDICTIONARY");
            var owned = new Queue<string>();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (at >= 0 && at + 1 < table.Count)
            {
                owned.Enqueue(table[at + 1].Value.Trim());
            }

            while (owned.Count > 0)
            {
                string handle = owned.Dequeue();

                if (!taken.Add(handle) || !(FindItem(document, handle) is DxfItem item))
                {
                    continue;
                }

                List<KeyValuePair<int, string>> held = Pairs(item).Where(g => g.Key != 0).ToList();
                Append(text, item.Type, held);

                foreach (KeyValuePair<int, string> group in held.Where(g => g.Key is 350 or 360))
                {
                    owned.Enqueue(group.Value.Trim());
                }
            }

            text.Append("0\nENDSEC\n0\nEOF\n");
            int target = int.Parse(to.Substring(2), System.Globalization.CultureInfo.InvariantCulture);
            var read = new StringReader(DxfVersionConverter.Convert(text.ToString(), target, null));
            var turned = new List<KeyValuePair<int, string>>();
            bool inside = false;

            for (string code = read.ReadLine(); code != null; code = read.ReadLine())
            {
                int number = int.Parse(code.Trim(), System.Globalization.CultureInfo.InvariantCulture);
                string value = read.ReadLine();

                if (number == 0)
                {
                    if (inside)
                    {
                        return turned;
                    }

                    inside = value == "ACAD_TABLE";
                }
                else if (inside)
                {
                    turned.Add(new KeyValuePair<int, string>(number, value));
                }
            }

            return null;
        }

        private static void Append(StringBuilder text, string type, List<KeyValuePair<int, string>> groups)
        {
            text.Append("0\n").Append(type).Append('\n');

            foreach (KeyValuePair<int, string> group in groups)
            {
                text.Append(group.Key).Append('\n').Append(group.Value).Append('\n');
            }
        }
    }
}
