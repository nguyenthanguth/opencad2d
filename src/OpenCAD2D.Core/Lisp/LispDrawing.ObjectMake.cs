using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The other objects <c>entmake</c> and <c>entmakex</c> make (see <see cref="TryMakeObject"/>): a SCALE, a DICTIONARYVAR, a
    /// MLINESTYLE, a GROUP, a MATERIAL, an IMAGEDEF, a MLEADERSTYLE, a TABLESTYLE, a PLOTSETTINGS, a DBCOLOR, a FIELD, a SORTENTSTABLE, a
    /// LAYOUT, a VISUALSTYLE, an IDBUFFER and a LAYER_FILTER, each from the list AutoCAD 2021's console took (2026-12-22), with the defaults it
    /// gave what the list left out. Like an XRECORD each is made with no owner, and <c>dictadd</c> puts it in its dictionary.
    /// </summary>
    internal static partial class LispDrawing
    {
        // Each type entmake makes into an object of the OBJECTS section, with the subclass marker its list must have.
        private static readonly string[][] MadeObjects =
        {
            new[] { "XRECORD", "AcDbXrecord" },
            new[] { "DICTIONARY", "AcDbDictionary" },
            new[] { "SCALE", "AcDbScale" },
            new[] { "DICTIONARYVAR", "DictionaryVariables" },
            new[] { "MLINESTYLE", "AcDbMlineStyle" },
            new[] { "GROUP", "AcDbGroup" },
            new[] { "MATERIAL", "AcDbMaterial" },
            new[] { "IMAGEDEF", "AcDbRasterImageDef" },
            new[] { "MLEADERSTYLE", "AcDbMLeaderStyle" },
            new[] { "TABLESTYLE", "AcDbTableStyle" },
            new[] { "PLOTSETTINGS", "AcDbPlotSettings" },
            new[] { "DBCOLOR", "AcDbColor" },
            new[] { "FIELD", "AcDbField" },
            new[] { "SORTENTSTABLE", "AcDbSortentsTable" },
            new[] { "LAYOUT", "AcDbPlotSettings" },
            new[] { "VISUALSTYLE", "AcDbVisualStyle" },
            new[] { "IDBUFFER", "AcDbIdBuffer" },
            new[] { "LAYER_FILTER", "AcDbFilter" },
        };

        /// <summary>The groups of an object made of the body of a list, its marker apart; null for a list that makes nothing.</summary>
        private static List<KeyValuePair<int, string>> ObjectGroups(
            CadDocument document,
            DrawingState state,
            string type,
            List<LispCons> body
        )
        {
            // A LAYOUT has two subclasses, and so has a LAYER_FILTER.
            if (type == "LAYOUT")
            {
                return LayoutGroups(document, state, body);
            }

            if (type == "LAYER_FILTER")
            {
                return LayerFilterGroups(body);
            }

            var given = new List<KeyValuePair<int, object>>(body.Count);

            foreach (LispCons group in body)
            {
                int code = (int)group.Car;

                if (!TryKind(code, out DataKind kind))
                {
                    return null;
                }

                // A style takes a real for a 32-bit integer as an entity does.
                object value =
                    kind == DataKind.Long
                    && group.Cdr is double real
                    && type.EndsWith("STYLE", StringComparison.Ordinal)
                        ? LispEntityData.CutToInteger(real)
                        : ValueOfData(group, kind);

                if (!LispEntityData.IsStorable(type, code, value))
                {
                    return null;
                }

                given.Add(KeptFlag(type, LispEntityData.Pair(code, value)));
            }

            List<KeyValuePair<int, object>> made =
                type == "SCALE" ? ScaleGroups(given)
                : type == "DICTIONARYVAR" ? VariableGroups(given)
                : type == "MLINESTYLE" ? MlineStyleGroups(document, given)
                : type == "GROUP" ? GroupGroups(document, state, given)
                : type == "IMAGEDEF" ? ImageDefinitionGroups(given)
                : type == "MLEADERSTYLE" ? MultileaderStyleGroups(given)
                : type == "TABLESTYLE" ? TableStyleGroups(document, given)
                : type == "PLOTSETTINGS" ? PlotSettingsGroups(given)
                : type == "DBCOLOR" ? ColourGroups(given)
                : type == "FIELD" ? FieldGroups(given)
                : type == "SORTENTSTABLE" ? SortentsGroups(document, given)
                : type == "VISUALSTYLE" ? VisualStyleGroups(given)
                : type == "IDBUFFER" ? IdBufferGroups(given)
                : MaterialGroups(given);
            return made == null ? null : LispEntityData.ToGroups(type, made);
        }

        // A LAYOUT: the groups of a PLOTSETTINGS, then (100 . "AcDbLayout") and the layout's own with AutoCAD 2021's defaults,
        // its block record 0 at the end: the layout has no block, and AutoCAD lists it as "Block name: <Empty>" (c56). Without
        // the second marker, or with another group, nothing is made.
        private static List<KeyValuePair<int, string>> LayoutGroups(
            CadDocument document,
            DrawingState state,
            List<LispCons> body
        )
        {
            int at = body.FindIndex(g => IsMarker(g, "AcDbLayout"));
            List<KeyValuePair<int, string>> plot =
                at < 0 ? null : ObjectGroups(document, state, "PLOTSETTINGS", body.GetRange(0, at));

            if (plot == null)
            {
                return null;
            }

            var made = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(1, string.Empty),
                LispEntityData.Pair(70, 1),
                LispEntityData.Pair(71, -1),
                LispEntityData.Pair(10, new[] { 0.0, 0.0, 0.0 }),
                LispEntityData.Pair(11, new[] { 12.0, 9.0, 0.0 }),
                LispEntityData.Pair(12, new[] { 0.0, 0.0, 0.0 }),
                LispEntityData.Pair(14, new[] { 0.0, 0.0, 0.0 }),
                LispEntityData.Pair(15, new[] { 0.0, 0.0, 0.0 }),
                LispEntityData.Pair(146, 0.0),
                LispEntityData.Pair(13, new[] { 0.0, 0.0, 0.0 }),
                LispEntityData.Pair(16, new[] { 1.0, 0.0, 0.0 }),
                LispEntityData.Pair(17, new[] { 0.0, 1.0, 0.0 }),
                LispEntityData.Pair(76, 0),
            };

            foreach (LispCons group in body.Skip(at + 1))
            {
                int code = (int)group.Car;
                int place = made.FindIndex(p => p.Key == code);

                if (place < 0 || !TryKind(code, out DataKind kind))
                {
                    return null;
                }

                object value = ValueOfData(group, kind);

                if (!LispEntityData.IsStorable("LAYOUT", code, value))
                {
                    return null;
                }

                made[place] = LispEntityData.Pair(code, value);
            }

            made.Add(LispEntityData.Pair(330, new LispEntityName("0")));
            plot.Add(new KeyValuePair<int, string>(100, "AcDbLayout"));
            plot.AddRange(LispEntityData.ToGroups("LAYOUT", made));
            return plot;
        }

        private static bool IsMarker(LispCons group, string marker) =>
            (int)group.Car == 100 && string.Equals(group.Cdr as string, marker, StringComparison.OrdinalIgnoreCase);

        // A LAYER_FILTER: (100 . "AcDbLayerFilter") and the names of its layers (8).
        private static List<KeyValuePair<int, string>> LayerFilterGroups(List<LispCons> body)
        {
            if (body.Count == 0 || !IsMarker(body[0], "AcDbLayerFilter"))
            {
                return null;
            }

            var made = new List<KeyValuePair<int, string>> { new(100, "AcDbLayerFilter") };

            foreach (LispCons group in body.Skip(1))
            {
                if (
                    (int)group.Car != 8
                    || group.Cdr is not string name
                    || !LispEntityData.IsStorable("LAYER_FILTER", 8, name)
                )
                {
                    return null;
                }

                made.Add(new KeyValuePair<int, string>(8, name));
            }

            return made;
        }

        // An IDBUFFER: the objects (330) it holds.
        private static List<KeyValuePair<int, object>> IdBufferGroups(List<KeyValuePair<int, object>> given) =>
            given.Exists(p => p.Key != 330) ? null : given;

        // The groups AutoCAD 2021 gives a VISUALSTYLE made of its name and type alone (c56), "code value" each, in its order.
        private const string VisualStyleDefaults =
            "177 3;291 0;70 58;90 2;176 1;90 2;176 1;90 0;176 1;90 0;176 1;40 0.6;176 1;40 30.0;176 1;"
            + "62 7;420 16777215;176 1;90 1;176 1;90 4;176 1;62 7;176 1;62 257;176 1;90 1;176 1;90 1;"
            + "176 1;40 1.0;176 1;90 8;176 1;62 7;176 1;40 1.0;176 1;90 1;176 1;90 6;176 1;90 2;176 1;"
            + "62 7;176 1;90 5;176 1;90 0;176 1;90 0;176 1;290 0;176 1;90 1;176 1;40 0.0;176 1;90 0;176 1;"
            + "290 0;176 1;290 1;176 1;290 1;176 1;290 0;176 1;290 0;176 1;290 0;176 1;290 0;176 1;290 0;"
            + "176 1;290 0;176 1;90 50;176 1;40 0.0;176 1;40 1.0;176 1;90 0;176 1;62 18;420 0;176 1;90 50;"
            + "176 1;90 3;176 1;62 5;420 255;176 1;290 0;176 1;90 50;176 1;90 50;176 1;90 50;176 1;290 0;"
            + "176 1;90 50;176 1;62 256;176 0;40 1.0;176 0;90 2;176 1;1 strokes_ogs.tif;176 1;290 0;176 1;"
            + "40 1.0;176 1;40 1.0;176 1;";

        // A VISUALSTYLE takes its name (2, empty where none is given) and type (70, 7) and no other group; the rest is
        // AutoCAD 2021's list of a style made in a program, whatever the type (c56).
        private static List<KeyValuePair<int, object>> VisualStyleGroups(List<KeyValuePair<int, object>> given)
        {
            if (given.Exists(p => p.Key != 2 && p.Key != 70))
            {
                return null;
            }

            var made = new List<KeyValuePair<int, object>>();
            Take(made, given, 2, string.Empty);
            Take(made, given, 70, 7);

            foreach (string group in VisualStyleDefaults.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int space = group.IndexOf(' ');
                int code = int.Parse(group.Substring(0, space), CultureInfo.InvariantCulture);
                string text = group.Substring(space + 1);
                object value =
                    code == 1 ? text
                    : code == 40 ? double.Parse(text, CultureInfo.InvariantCulture)
                    : int.Parse(text, CultureInfo.InvariantCulture);
                made.Add(LispEntityData.Pair(code, value));
            }

            return made;
        }

        // A FIELD: its evaluator 1 and code 2, the counts and states with AutoCAD 2021's defaults, then its cached value
        // ACFD_FIELD_VALUE, empty where the list gives no data type (90 after the 7), else the text given. Another data type
        // than text, and a list with child fields (360) or objects (331), was not measured and makes nothing (console, 2026-12-25).
        private static List<KeyValuePair<int, object>> FieldGroups(List<KeyValuePair<int, object>> given)
        {
            if (given.Exists(p => p.Key is 331 or 360))
            {
                return null;
            }

            int at = given.FindIndex(p => p.Key == 7);
            List<KeyValuePair<int, object>> field = at < 0 ? given : given.GetRange(0, at);
            List<KeyValuePair<int, object>> value = at < 0 ? new() : given.GetRange(at, given.Count - at);
            int type = value.Exists(p => p.Key == 90) ? (int)value.Find(p => p.Key == 90).Value : 0;

            if (type != 0 && type != 4)
            {
                return null;
            }

            var made = new List<KeyValuePair<int, object>>();

            foreach (
                (int code, object otherwise) in new (int, object)[]
                {
                    (1, string.Empty),
                    (2, string.Empty),
                    (90, 0),
                    (97, 0),
                    (91, 63),
                    (92, 0),
                    (94, 0),
                    (95, 1),
                    (96, 0),
                    (300, string.Empty),
                }
            )
            {
                Take(made, field, code, otherwise);
            }

            made.Add(LispEntityData.Pair(93, 0));
            made.Add(LispEntityData.Pair(7, "ACFD_FIELD_VALUE"));

            if (type == 0)
            {
                made.Add(LispEntityData.Pair(93, 3));
                made.Add(LispEntityData.Pair(90, 0));
            }
            else
            {
                Take(made, value, 93, 0);
                made.Add(LispEntityData.Pair(90, type));
                Take(made, value, 1, string.Empty);
            }

            made.Add(LispEntityData.Pair(94, 0));
            made.Add(LispEntityData.Pair(300, string.Empty));
            made.Add(LispEntityData.Pair(302, string.Empty));
            made.Add(LispEntityData.Pair(304, "ACVALUE_END"));
            Take(made, value, 301, string.Empty);
            Take(made, value, 98, 0);
            return made;
        }

        // A SORTENTSTABLE lists the block its 330 names and the pairs of that block's own table, whatever pairs the list gives;
        // with no block it lists an owner of 0 and no pair (console, 2026-12-25).
        private static List<KeyValuePair<int, object>> SortentsGroups(
            CadDocument document,
            List<KeyValuePair<int, object>> given
        )
        {
            string block = (given.FindLast(p => p.Key == 330).Value as LispEntityName)?.Handle;
            var made = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(330, new LispEntityName(block ?? "0")),
            };
            DxfItem record = block == null ? null : FindItem(document, block);
            string dictionary = record == null ? null : document.Database.File.ExtensionDictionaryOf(record);
            string table = EntriesByName(document, dictionary).Find(e => e.Key == "ACAD_SORTENTS").Value;

            if (table != null && document.Database.File.ObjectItem(table) is DxfItem sorted)
            {
                bool body = false;

                foreach (DxfTypedValue group in sorted.Groups)
                {
                    if (body && group.TypeCode == 331)
                    {
                        made.Add(LispEntityData.Pair(331, new LispEntityName(group.Value.Trim())));
                    }
                    else if (body && group.TypeCode == 5)
                    {
                        made.Add(LispEntityData.Pair(5, group.Value.Trim()));
                    }

                    body |= group.TypeCode == 100;
                }
            }

            return made;
        }

        // AutoCAD 2021 keeps of a flag what it has bits for, in entmake and entmod: a scale's 290 and a group's 71 are 0 or 1, a
        // group's 70 its first two bits. It does not open a DXF with another 290 of a scale.
        private static KeyValuePair<int, object> KeptFlag(string type, KeyValuePair<int, object> pair)
        {
            if (pair.Value is int flag)
            {
                if ((type == "SCALE" && pair.Key == 290) || (type == "GROUP" && pair.Key == 71))
                {
                    return LispEntityData.Pair(pair.Key, flag == 0 ? 0 : 1);
                }

                if (type == "GROUP" && pair.Key == 70)
                {
                    return LispEntityData.Pair(pair.Key, flag & 3);
                }
            }

            return pair;
        }

        // Adds the last value the list gives a code, or the default where it gives none; nothing where there is neither.
        private static void Take(
            List<KeyValuePair<int, object>> into,
            List<KeyValuePair<int, object>> given,
            int code,
            object otherwise = null
        )
        {
            int at = given.FindLastIndex(p => p.Key == code);
            object value = at < 0 ? otherwise : given[at].Value;

            if (value != null)
            {
                into.Add(LispEntityData.Pair(code, value));
            }
        }

        // A SCALE takes its five groups and is nil without any of them; any other group is left out.
        private static List<KeyValuePair<int, object>> ScaleGroups(List<KeyValuePair<int, object>> given)
        {
            var made = new List<KeyValuePair<int, object>>();

            foreach (int code in new[] { 70, 300, 140, 141, 290 })
            {
                Take(made, given, code);
            }

            return made.Count == 5 ? made : null;
        }

        // A DICTIONARYVAR has the flag 280, 0 where none is given, and its value where one is.
        private static List<KeyValuePair<int, object>> VariableGroups(List<KeyValuePair<int, object>> given)
        {
            var made = new List<KeyValuePair<int, object>>();
            Take(made, given, 280, 0);
            Take(made, given, 1);
            return made;
        }

        // Whether the start and end angles (51, 52) a multiline style's list gives are within 10 to 170 degrees, as AutoCAD
        // 2021 takes them in entmake and entmod; it does not open a file with another.
        private static bool MlineAnglesInRange(List<KeyValuePair<int, object>> given) =>
            given.All(p =>
                (p.Key != 51 && p.Key != 52)
                || Convert.ToDouble(p.Value) >= Math.PI / 18.0 - 1E-12
                    && Convert.ToDouble(p.Value) <= 17.0 * Math.PI / 18.0 + 1E-12
            );

        // A MLINESTYLE: the groups before the first element are the style's, 71 says how many elements (49, 62, 6) are read,
        // which are listed by their offsets from the highest down, a later one before an earlier of the same offset; an element
        // is ByBlock and Continuous where the list does not say, as it is where its linetype is not loaded.
        private static List<KeyValuePair<int, object>> MlineStyleGroups(
            CadDocument document,
            List<KeyValuePair<int, object>> given
        )
        {
            int first = given.FindIndex(p => p.Key == 49);
            List<KeyValuePair<int, object>> style = first < 0 ? given : given.GetRange(0, first);
            var made = new List<KeyValuePair<int, object>>();
            Take(made, style, 2, string.Empty);
            Take(made, style, 70, 0);
            Take(made, style, 3, string.Empty);
            Take(made, style, 62, 256);
            ResetColourPast257(made, 256);
            Take(made, style, 51, Math.PI / 2);
            Take(made, style, 52, Math.PI / 2);

            int wanted = (int?)given.FindLast(p => p.Key == 71).Value ?? 0;
            var read = new List<List<KeyValuePair<int, object>>>();

            for (int i = first; i >= 0 && i < given.Count && read.Count < wanted; )
            {
                int next = given.FindIndex(i + 1, p => p.Key == 49);
                List<KeyValuePair<int, object>> element = given.GetRange(i, (next < 0 ? given.Count : next) - i);
                var elements = new List<KeyValuePair<int, object>>(3);
                Take(elements, element, 49);
                Take(elements, element, 62, 0);
                ResetColourPast257(elements, 0);
                Take(elements, element, 6, "Continuous");
                var linetype = (string)elements[2].Value;

                if (!CadLinetypes.CanBeGiven(document.Database, linetype))
                {
                    elements[2] = LispEntityData.Pair(6, "Continuous");
                }

                read.Add(elements);
                i = next;
            }

            made.Add(LispEntityData.Pair(71, read.Count));
            made.AddRange(
                read.Select((element, at) => (element, at))
                    .OrderByDescending(e => Convert.ToDouble(e.element[0].Value))
                    .ThenByDescending(e => e.at)
                    .SelectMany(e => e.element)
            );
            return MlineAnglesInRange(made) ? made : null;
        }

        // AutoCAD 2021 lists a colour past 257 as the default: 256 for a multiline style's fill, 0 for an element's.
        private static void ResetColourPast257(List<KeyValuePair<int, object>> groups, int otherwise)
        {
            if ((int)groups[groups.Count - 1].Value > 257)
            {
                groups[groups.Count - 1] = LispEntityData.Pair(62, otherwise);
            }
        }

        // A GROUP: its description where one is given, 70, 71 (selectable unless the list says not) and its members, each an
        // entity of the drawing, by the name it has now where it was restored or moved since its name was taken.
        private static List<KeyValuePair<int, object>> GroupGroups(
            CadDocument document,
            DrawingState state,
            List<KeyValuePair<int, object>> given
        )
        {
            var made = new List<KeyValuePair<int, object>>();
            Take(made, given, 300);
            Take(made, given, 70, 0);
            Take(made, given, 71, 1);

            foreach (KeyValuePair<int, object> member in given.Where(p => p.Key == 340))
            {
                string handle = state.Resolve(((LispEntityName)member.Value).Handle, document);

                if (document.FindEntity(handle) == null)
                {
                    return null;
                }

                made.Add(LispEntityData.Pair(340, new LispEntityName(handle)));
            }

            return made;
        }

        // An IMAGEDEF takes the path (1), the pixels (10), the size of a pixel (11), and the flags (280, 281) its list gives;
        // AutoCAD 2021 gives an empty path, 1 by 1 pixels of no size and flags of nought to what it does not. It also reads the
        // pixels of a file it finds, which the list's are kept in place of here.
        private static List<KeyValuePair<int, object>> ImageDefinitionGroups(List<KeyValuePair<int, object>> given)
        {
            var made = new List<KeyValuePair<int, object>>();
            Take(made, given, 90, 0);
            Take(made, given, 1, string.Empty);
            Take(made, given, 10, new[] { 1.0, 1.0 });
            Take(made, given, 11, new[] { 0.0, 0.0 });
            Take(made, given, 280, 0);
            Take(made, given, 281, 0);
            return made;
        }

        // A PLOTSETTINGS takes the groups of a page setup in AutoCAD's order with its defaults, keeping their values as they are
        // but two: of the flags (70) the bits AutoCAD has (-1 is 32511), and a scale of nought (142) is 1. A group a page setup
        // does not have makes nothing. The plotter of a list without one is the None device; AutoCAD 2021 puts the system's there.
        private static List<KeyValuePair<int, object>> PlotSettingsGroups(List<KeyValuePair<int, object>> given)
        {
            var made = new List<KeyValuePair<int, object>>();

            void Text(int code, string otherwise = "") => Take(made, given, code, otherwise);
            void Real(int code, double otherwise = 0.0) => Take(made, given, code, otherwise);
            void Short(int code, int otherwise = 0) => Take(made, given, code, otherwise);

            Text(1);
            Text(2, CadPlotSettings.NoneDevice);
            Text(4);

            for (int code = 40; code <= 49; code++)
            {
                Real(code);
            }

            Real(140);
            Real(141);
            Real(142, 1.0);
            Real(143, 1.0);
            Short(70, 688);
            Short(72);
            Short(73);
            Short(74, 5);
            Text(7);
            Short(75, 16);
            Real(147, 1.0);
            Short(76);
            Short(77, 2);
            Short(78, 300);
            Real(148);
            Real(149);

            if (given.Exists(p => !made.Exists(m => m.Key == p.Key)))
            {
                return null;
            }

            int flags = made.FindIndex(p => p.Key == 70);
            made[flags] = LispEntityData.Pair(70, (int)made[flags].Value & 0x7EFF);
            int scale = made.FindIndex(p => p.Key == 142);

            if ((double)made[scale].Value == 0.0)
            {
                made[scale] = LispEntityData.Pair(142, 1.0);
            }

            return made;
        }

        // A DBCOLOR is read in the order of the list, as AutoCAD 2021 reads it, and lists 62, then 420 and 430 where it keeps
        // them. A 62 sets the index colour (256 where none is given or it is past 256) and drops the two others; a true colour
        // (420) is taken only after a 62, and gives the nearest index; a book colour's name (430) only after a true colour, and
        // only with the $ between book and colour; a 430 ahead of the true colour ends the reading. Other groups are left out.
        private static List<KeyValuePair<int, object>> ColourGroups(List<KeyValuePair<int, object>> given)
        {
            int index = 256;
            int? rgb = null;
            string name = null;
            bool indexed = false;

            foreach (KeyValuePair<int, object> pair in given)
            {
                if (pair.Key == 62)
                {
                    index = (int)pair.Value > 256 ? 256 : (int)pair.Value;
                    rgb = null;
                    name = null;
                    indexed = true;
                }
                else if (pair.Key == 420 && indexed)
                {
                    rgb = (int)pair.Value & 0xFFFFFF;
                    index = DxfColor
                        .FromRgb((byte)(rgb.Value >> 16), (byte)(rgb.Value >> 8), (byte)rgb.Value)
                        .ColorIndex;
                }
                else if (pair.Key == 430)
                {
                    if (rgb == null)
                    {
                        break;
                    }

                    name = pair.Value is string text && text.IndexOf('$') >= 0 ? text : name;
                }
            }

            var made = new List<KeyValuePair<int, object>> { LispEntityData.Pair(62, index) };

            if (rgb != null)
            {
                made.Add(LispEntityData.Pair(420, rgb.Value));
            }

            if (name != null)
            {
                made.Add(LispEntityData.Pair(430, name));
            }

            return made;
        }

        // The groups that say where each of a material's maps comes from.
        private static readonly int[] MapSources = { 72, 77, 171, 175, 179, 273 };

        // A MATERIAL has a name; each group given takes the place of the default of its code, the first 43 the first of the
        // matrix, and a code a material does not have makes nothing. An ambient, diffuse or specular colour (90, 91, 92) is
        // left as it is while its method (70, 71, 76) is that of the object's own colour.
        private static List<KeyValuePair<int, object>> MaterialGroups(List<KeyValuePair<int, object>> given)
        {
            // A map's source other than the scene (0) or a file (1) is not held by DWG here: AutoCAD does not open the file.
            if (
                !given.Exists(p => p.Key == 1)
                || given.Exists(p => MapSources.Contains(p.Key) && p.Value is int from && from != 0 && from != 1)
            )
            {
                return null;
            }

            List<KeyValuePair<int, object>> made = DefaultMaterial();
            var next = new Dictionary<int, int>();

            foreach (KeyValuePair<int, object> pair in given)
            {
                next.TryGetValue(pair.Key, out int from);
                int at = made.FindIndex(from, p => p.Key == pair.Key);

                if (at < 0)
                {
                    return null;
                }

                made[at] = pair;
                next[pair.Key] = at + 1;
            }

            foreach ((int colour, int method) in new[] { (90, 70), (91, 71), (92, 76) })
            {
                if ((int)made.Find(p => p.Key == method).Value == 0)
                {
                    made[made.FindIndex(p => p.Key == colour)] = LispEntityData.Pair(colour, NoColour);
                }
            }

            return made;
        }

        // The colour value of a material that has none of its own.
        private const int NoColour = -1040187392;

        // The groups AutoCAD 2021 gives a material made with a name alone, in its order.
        private static List<KeyValuePair<int, object>> DefaultMaterial()
        {
            var groups = new List<KeyValuePair<int, object>>(256);

            void G(int code, object value) => groups.Add(LispEntityData.Pair(code, value));

            // A 4 by 4 matrix, the identity.
            void Matrix(int code)
            {
                for (int i = 0; i < 16; i++)
                {
                    G(code, i % 5 == 0 ? 1.0 : 0.0);
                }
            }

            // A map: its blend factor, projection, tiling and auto transform, then its matrix.
            void Map(int blend, int source, int file, int projection, int tiling, int transform, int matrix)
            {
                G(blend, 1.0);
                G(source, 1);
                G(file, string.Empty);
                G(projection, 2);
                G(tiling, 1);
                G(transform, 1);
                Matrix(matrix);
            }

            G(1, string.Empty);
            G(2, string.Empty);
            G(70, 0);
            G(40, 1.0);
            G(90, NoColour);
            G(71, 0);
            G(41, 1.0);
            G(91, NoColour);
            Map(42, 72, 3, 73, 74, 75, 43);
            G(44, 0.5);
            G(76, 0);
            G(45, 1.0);
            G(92, NoColour);
            Map(46, 77, 4, 78, 79, 170, 47);
            Map(48, 171, 6, 172, 173, 174, 49);
            G(140, 1.0);
            Map(141, 175, 7, 176, 177, 178, 142);
            Map(143, 179, 8, 270, 271, 272, 144);
            G(145, 1.0);
            G(146, 1.0);

            // The normal map has its method (273) where the others have a blend factor.
            G(273, 0);
            G(9, string.Empty);
            G(274, 2);
            G(275, 1);
            G(276, 1);
            Matrix(147);
            G(148, 0.0);
            G(149, 0.0);
            G(468, 0.0);
            G(93, 0);
            G(94, 127);
            G(282, 0);
            return groups;
        }

        // What an object made needs beside its record: its class listed, and each member of a GROUP told of it.
        private static void CompleteMadeObject(CadDocument document, DxfItem item)
        {
            DxfFile file = document.Database.File;

            switch (item.Type)
            {
                case "SCALE":
                    file.AddClass("SCALE", "AcDbScale", 1153);
                    break;
                case "DICTIONARYVAR":
                    file.AddClass("DICTIONARYVAR", "AcDbDictionaryVar", 0);
                    break;
                case "IMAGEDEF":
                    file.AddClass("IMAGEDEF", "AcDbRasterImageDef", 0);
                    break;
                case "MATERIAL":
                    file.AddClass("MATERIAL", "AcDbMaterial", 1153);
                    break;
                case "MLEADERSTYLE":
                    file.AddClass("MLEADERSTYLE", "AcDbMLeaderStyle", 4095);
                    break;
                case "TABLESTYLE":
                    file.AddClass("TABLESTYLE", "AcDbTableStyle", 4095);
                    break;
                case "PLOTSETTINGS":
                    file.AddClass("PLOTSETTINGS", "AcDbPlotSettings", 0);
                    break;
                case "DBCOLOR":
                    file.AddClass("DBCOLOR", "AcDbColor", 0);
                    break;
                case "FIELD":
                    file.AddClass("FIELD", "AcDbField", 1152);
                    break;
                case "SORTENTSTABLE":
                    file.AddClass("SORTENTSTABLE", "AcDbSortentsTable", 0);
                    break;
                case "LAYOUT":
                    file.AddClass("LAYOUT", "AcDbLayout", 0);
                    break;
                case "VISUALSTYLE":
                    file.AddClass("VISUALSTYLE", "AcDbVisualStyle", 4095);
                    break;
                case "IDBUFFER":
                    file.AddClass("IDBUFFER", "AcDbIdBuffer", 0);
                    break;
                case "LAYER_FILTER":
                    file.AddClass("LAYER_FILTER", "AcDbLayerFilter", 0);
                    break;
                case "GROUP":
                    foreach (DxfTypedValue group in item.Groups.Where(g => g.TypeCode == 340))
                    {
                        file.SetReactor(document.FindEntity(group.Value.Trim()).Item, item.Handle, true);
                    }

                    break;
            }
        }
    }
}
