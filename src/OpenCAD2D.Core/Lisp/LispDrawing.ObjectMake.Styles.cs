using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The multileader style and the table style <c>entmake</c> and <c>entmakex</c> make (see <see cref="ObjectGroups"/>), which
    /// a routine copies with <c>entget</c> and puts in ACAD_MLEADERSTYLE or ACAD_TABLESTYLE with <c>dictadd</c>. Each group of
    /// the list takes the place of the default of its code, in AutoCAD's order, whatever order the list has them in; the
    /// defaults are those AutoCAD 2021's console gave a list of the subclass marker alone (2026-12-24).
    /// </summary>
    internal static partial class LispDrawing
    {
        // The colour value a multileader style has where it is given none: ByLayer as a raw colour.
        private const int RawByLayer = -1073741824;

        // A second marker, another type and a 999 make AutoCAD 2021 make no style.
        private static bool IsNoStyleGroup(int code) => code == 0 || code == 100 || code == 999;

        // A MLEADERSTYLE. A description (3) sets 295, as AutoCAD 2021 does; a group it does not have is left out.
        private static List<KeyValuePair<int, object>> MultileaderStyleGroups(List<KeyValuePair<int, object>> given)
        {
            var none = new LispEntityName("0");
            var made = new List<KeyValuePair<int, object>>();

            foreach (
                (int code, object value) in new (int, object)[]
                {
                    (179, 2),
                    (170, 2),
                    (171, 1),
                    (172, 0),
                    (90, 2),
                    (40, 0.0),
                    (41, 0.0),
                    (173, 1),
                    (91, RawByLayer),
                    (340, none),
                    (92, -2),
                    (290, 1),
                    (42, 0.4),
                    (291, 1),
                    (43, 2.0),
                    (3, string.Empty),
                    (341, none),
                    (44, 0.18),
                    (300, string.Empty),
                    (342, none),
                    (174, 7),
                    (178, 6),
                    (175, 0),
                    (176, 0),
                    (93, RawByLayer),
                    (45, 0.2),
                    (292, 0),
                    (297, 0),
                    (46, 5.0),
                    (343, none),
                    (94, RawByLayer),
                    (47, 1.0),
                    (49, 1.0),
                    (140, 1.0),
                    (293, 1),
                    (141, 0.0),
                    (294, 1),
                    (177, 0),
                    (142, 1.0),
                    (295, 0),
                    (296, 0),
                    (143, 0.125),
                    (271, 0),
                    (272, 9),
                    (273, 9),
                    (298, 1),
                }
            )
            {
                made.Add(LispEntityData.Pair(code, value));
            }

            void Put(int code, object value)
            {
                int at = made.FindIndex(p => p.Key == code);

                if (at >= 0)
                {
                    made[at] = LispEntityData.Pair(code, value);
                }
            }

            foreach (KeyValuePair<int, object> pair in given)
            {
                if (IsNoStyleGroup(pair.Key))
                {
                    return null;
                }

                object value = pair.Value;

                if (pair.Key >= 290 && pair.Key <= 299)
                {
                    value = (int)value == 0 ? 0 : 1;
                }
                else if ((pair.Key == 91 || pair.Key == 93 || pair.Key == 94) && !IsRawColour((int)value))
                {
                    continue;
                }

                Put(pair.Key, value);

                if (pair.Key == 3)
                {
                    Put(295, 1);
                }
            }

            return made;
        }

        // A raw colour has its method in its high byte, 0xC0 (ByLayer) to 0xC8 (none); AutoCAD 2021 leaves out any other.
        private static bool IsRawColour(int colour)
        {
            int method = (colour >> 24) & 0xFF;
            return method >= 0xC0 && method <= 0xC8;
        }

        // A TABLESTYLE: its own groups, which count wherever the list has them, and three cells (data, title and header), each
        // begun by its text style (7): a list's groups of a cell before the first 7, and those of a fourth cell, are left out.
        // The first 280 is the version, which must be 0, the second whether the title is left out. A true colour (420 to 427)
        // counts right after its colour (62 to 69) alone, which gets its nearest index. A description, a margin or a style read
        // upwards given sets the bit 8 of the flags (71).
        private static List<KeyValuePair<int, object>> TableStyleGroups(
            CadDocument document,
            List<KeyValuePair<int, object>> given
        )
        {
            var head = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(280, 0),
                LispEntityData.Pair(3, string.Empty),
                LispEntityData.Pair(70, 0),
                LispEntityData.Pair(71, 0),
                LispEntityData.Pair(40, 0.06),
                LispEntityData.Pair(41, 0.06),
                LispEntityData.Pair(280, 0),
                LispEntityData.Pair(281, 0),
            };
            var cells = new[] { TableStyleCell(0.18, 2), TableStyleCell(0.25, 5), TableStyleCell(0.18, 5) };
            var textStyles = new string[cells.Length];
            var trueColours = new Dictionary<int, int>[] { new(), new(), new() };
            var filled = new bool[cells.Length];
            var fillSaid = new bool[cells.Length];
            int cell = -1;
            int flags280 = 0;
            int previous = 0;

            foreach (KeyValuePair<int, object> pair in given)
            {
                int code = pair.Key;
                bool follows = code == previous + 358;
                previous = code;

                if (IsNoStyleGroup(code))
                {
                    return null;
                }

                if (code == 3 || code == 40 || code == 41 || (code == 70 && (int)pair.Value == 1))
                {
                    head[3] = LispEntityData.Pair(71, (int)head[3].Value | 8);
                }

                if (code == 280)
                {
                    int flag = (int)pair.Value == 0 ? 0 : 1;

                    if (flags280 == 0 && flag != 0)
                    {
                        return null;
                    }

                    if (flags280++ == 1)
                    {
                        head[6] = LispEntityData.Pair(280, flag);
                    }
                }
                else if (code == 3)
                {
                    head[1] = pair;
                }
                else if (code == 70)
                {
                    head[2] = LispEntityData.Pair(70, (int)pair.Value == 1 ? 1 : 0);
                }
                else if (code == 71)
                {
                    head[3] = pair;
                }
                else if (code == 40 || code == 41)
                {
                    // A negative margin is the default.
                    head[code - 36] = LispEntityData.Pair(code, (double)pair.Value >= 0 ? pair.Value : 0.06);
                }
                else if (code == 281)
                {
                    head[7] = LispEntityData.Pair(281, (int)pair.Value == 0 ? 0 : 1);
                }
                else if (code == 7)
                {
                    if (++cell < cells.Length)
                    {
                        textStyles[cell] = FindTableRecord(document, "STYLE", (string)pair.Value)
                            ?.Groups.FirstOrDefault(g => g.TypeCode == 2)
                            .Value?.Trim();
                    }
                }
                else if (cell >= 0 && cell < cells.Length && (follows || code < 420 || code > 427))
                {
                    // A fill colour (63) turns the fill on (283) where the cell's list says neither way.
                    filled[cell] |= code == 63;
                    fillSaid[cell] |= code == 283;
                    PutCellGroup(cells[cell], trueColours[cell], pair);
                }
            }

            var made = new List<KeyValuePair<int, object>>(head);

            for (int i = 0; i < cells.Length; i++)
            {
                if (textStyles[i] != null)
                {
                    made.Add(LispEntityData.Pair(7, textStyles[i]));
                }

                if (filled[i] && !fillSaid[i])
                {
                    cells[i][cells[i].FindIndex(p => p.Key == 283)] = LispEntityData.Pair(283, 1);
                }

                foreach (KeyValuePair<int, object> group in cells[i])
                {
                    made.Add(group);

                    if (trueColours[i].TryGetValue(group.Key, out int colour))
                    {
                        made.Add(LispEntityData.Pair(group.Key + 358, colour));
                    }
                }
            }

            return made;
        }

        // The groups of one cell of a table style after its text style: the text, the fill, the data type and format, then the
        // lineweight (274 to 279), visibility (284 to 289) and colour (64 to 69) of its six borders.
        private static List<KeyValuePair<int, object>> TableStyleCell(double height, int alignment)
        {
            var groups = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(140, height),
                LispEntityData.Pair(170, alignment),
                LispEntityData.Pair(62, 0),
                LispEntityData.Pair(63, 7),
                LispEntityData.Pair(283, 0),
                LispEntityData.Pair(90, 512),
                LispEntityData.Pair(91, 0),
                LispEntityData.Pair(1, string.Empty),
            };

            for (int border = 0; border < 6; border++)
            {
                groups.Add(LispEntityData.Pair(274 + border, -2));
                groups.Add(LispEntityData.Pair(284 + border, 1));
                groups.Add(LispEntityData.Pair(64 + border, 0));
            }

            return groups;
        }

        private static void PutCellGroup(
            List<KeyValuePair<int, object>> cell,
            Dictionary<int, int> trueColours,
            KeyValuePair<int, object> pair
        )
        {
            int code = pair.Key;
            object value = pair.Value;

            if (code >= 420 && code <= 427)
            {
                int colour = (int)value & 0xFFFFFF;
                int of = code - 358;
                trueColours[of] = colour;
                int nearest = DxfColor.FromRgb((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour).ColorIndex;
                cell[cell.FindIndex(p => p.Key == of)] = LispEntityData.Pair(of, nearest);
                return;
            }

            int at = cell.FindIndex(p => p.Key == code);

            if (at < 0)
            {
                return;
            }

            if (code == 283 || (code >= 284 && code <= 289))
            {
                value = (int)value == 0 ? 0 : 1;
            }
            else if (code >= 62 && code <= 69)
            {
                value = (int)value > 257 ? 256 : value;
                trueColours.Remove(code);
            }

            cell[at] = LispEntityData.Pair(code, value);
        }
    }
}
