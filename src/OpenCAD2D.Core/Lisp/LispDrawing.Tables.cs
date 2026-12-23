using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>tblsearch</c>, <c>tblnext</c> and <c>tblobjname</c>: the records of the drawing's tables as the short lists AutoLISP
    /// gives them (a layer is <c>(0 . "LAYER") (2 . name) (70 . flags) (62 . colour) (6 . linetype)</c>; its whole record, with the
    /// owner, the handle and the subclass markers, is the <c>entget</c> of the name <c>tblobjname</c> gives). The table and the
    /// record are named in any case.
    /// </summary>
    internal static partial class LispDrawing
    {
        // The tables AutoLISP knows, by the name it calls them and the name the drawing's file has.
        private static readonly string[][] TableNames =
        {
            new[] { "LAYER", "LAYER" },
            new[] { "LTYPE", "LTYPE" },
            new[] { "STYLE", "STYLE" },
            new[] { "VIEW", "VIEW" },
            new[] { "UCS", "UCS" },
            new[] { "VPORT", "VPORT" },
            new[] { "APPID", "APPID" },
            new[] { "DIMSTYLE", "DIMSTYLE" },
            new[] { "BLOCK", "BLOCK_RECORD" },
        };

        // The codes of a dimension style's list in the order AutoCAD 2021 gives them (q5): the variables that came with R13
        // and the text style of DIMTXSTY.
        private static readonly int[] DimstyleCodes =
        {
            3,
            4,
            5,
            6,
            7,
            40,
            41,
            42,
            43,
            44,
            45,
            46,
            47,
            48,
            140,
            141,
            142,
            143,
            144,
            145,
            146,
            147,
            71,
            72,
            73,
            74,
            75,
            76,
            77,
            78,
            170,
            171,
            172,
            173,
            174,
            175,
            176,
            177,
            178,
            270,
            271,
            272,
            273,
            274,
            340,
            275,
            280,
            281,
            282,
            283,
            284,
            285,
            286,
            287,
            288,
        };

        private sealed class TableState
        {
            internal Dictionary<string, int> Next { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        private sealed class TableSnapshot
        {
            internal int EditCount { get; set; }

            internal int NamesVersion { get; set; }

            internal int RecordCount { get; set; }

            internal int BlocksFreed { get; set; }

            internal int RemovedCount { get; set; }

            internal List<DxfItem> All { get; set; }

            internal List<DxfItem> Walk { get; set; }

            internal Dictionary<string, int> AllIndex { get; set; }

            internal Dictionary<string, int> WalkIndex { get; set; }
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
            LispInterpreter,
            TableState
        > TableStates = new System.Runtime.CompilerServices.ConditionalWeakTable<LispInterpreter, TableState>();

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
            DxfFile,
            Dictionary<string, TableSnapshot>
        > TableCaches = new System.Runtime.CompilerServices.ConditionalWeakTable<
            DxfFile,
            Dictionary<string, TableSnapshot>
        >();

        static partial void RegisterTables(LispInterpreter lisp, CadCommandSession session)
        {
            DrawingState state = StateOf(lisp);
            TableState walk = TableStates.GetValue(lisp, _ => new TableState());

            lisp.Define("TBLSEARCH", 2, 3, a =>
            {
                string tableText = LispInterpreter.Str(a[0]);
                string name = LispPrinter.Store(LispInterpreter.Str(a[1]));
                string table = RequireTableName(tableText, a);
                bool setNext = a.Length > 2 && a[2] != null;
                return lisp.OnOwner(() => TableSearch(session, walk, a, table, name, setNext));
            });
            lisp.Define("TBLNEXT", 1, 2, a =>
            {
                string tableText = LispInterpreter.Str(a[0]);
                bool rewind = a.Length > 1 && a[1] != null;
                string table = RequireTableName(tableText, new object[] { a[0], lisp.Bool(rewind) });
                return lisp.OnOwner(() => TableNext(session, walk, a, table, rewind));
            });
            lisp.Define("TBLOBJNAME", 2, 2, a =>
            {
                string tableText = LispInterpreter.Str(a[0]);
                string name = LispPrinter.Store(LispInterpreter.Str(a[1]));

                if (!TryTableName(tableText, out string table))
                {
                    return null;
                }

                return lisp.OnOwner(() => TableObject(session, a, table, name));
            });
        }

        private static bool TryTableName(string text, out string table)
        {
            foreach (string[] names in TableNames)
            {
                if (string.Equals(names[0], text, StringComparison.OrdinalIgnoreCase))
                {
                    table = names[0];
                    return true;
                }
            }

            table = null;
            return false;
        }

        /// <summary>The upper case name of the table an argument gives; the error of AutoCAD 2021 for one it has not.</summary>
        private static string RequireTableName(string text, object[] shownArguments)
        {
            if (TryTableName(text, out string table))
            {
                return table;
            }

            // AutoCAD 2021 (q5, audit34): (tblsearch "FOO" "x") gives AutoCAD rejected function: invalid table function argument(s): "FOO" "x"
            var shown = new List<string>();

            foreach (object argument in shownArguments)
            {
                shown.Add(LispInterpreter.Print(argument, true));
            }

            throw new LispException(
                "AutoCAD rejected function: invalid table function argument(s): " + string.Join(" ", shown)
            );
        }

        private static string FileNameOf(string table)
        {
            foreach (string[] names in TableNames)
            {
                if (names[0] == table)
                {
                    return names[1];
                }
            }

            return table;
        }

        /// <summary>
        /// Cached snapshot of a table's live records and name-to-index maps, made again when the file was written and a record may
        /// have been added, erased or renamed since, avoiding O(T^2) repeated scans across <c>tblnext</c> and <c>tblsearch</c>.
        /// </summary>
        private static TableSnapshot SnapshotOf(CadDocument document, string table)
        {
            DxfFile file = document.Database.File;
            int editCount = file.EditCount;
            Dictionary<string, TableSnapshot> perTable = TableCaches.GetValue(file, _ => new Dictionary<
                string,
                TableSnapshot
            >(StringComparer.Ordinal));

            if (perTable.TryGetValue(table, out TableSnapshot cached) && cached.EditCount == editCount)
            {
                return cached;
            }

            List<DxfItem> raw = file.TableItems(FileNameOf(table));

            // A write that leaves the names as they were (an entity of a block definition changed, a layer given a colour) keeps
            // the snapshot: a walk of the blocks that changes each does not list them all again at every step. Any edit that may
            // add, erase or rename a record makes it again: one that writes a table record unmarked (TableNamesVersion), an undo
            // or a redo, a record added or a block freed.
            if (
                cached != null
                && cached.NamesVersion == document.TableNamesVersion
                && cached.RecordCount == raw.Count
                && cached.BlocksFreed == file.BlocksFreed
                && cached.RemovedCount == file.RemovedCount
            )
            {
                cached.EditCount = editCount;
                return cached;
            }

            var all = new List<DxfItem>(raw.Count);
            var allIndex = new Dictionary<string, int>(raw.Count, StringComparer.OrdinalIgnoreCase);
            bool splitWalk = table == "LTYPE" || table == "VPORT";
            List<DxfItem> walk = splitWalk ? new List<DxfItem>(raw.Count) : all;
            Dictionary<string, int> walkIndex = splitWalk
                ? new Dictionary<string, int>(raw.Count, StringComparer.OrdinalIgnoreCase)
                : allIndex;

            for (int i = 0; i < raw.Count; i++)
            {
                DxfItem item = raw[i];

                if (item.IsRemoved)
                {
                    continue;
                }

                string name = NameOfRecord(item);

                if (
                    table == "BLOCK"
                    && (
                        string.Equals(name, "*Model_Space", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, "*Paper_Space", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    continue;
                }

                int atAll = all.Count;
                all.Add(item);

                if (!allIndex.ContainsKey(name))
                {
                    allIndex.Add(name, atAll);
                }

                if (splitWalk)
                {
                    if (
                        (
                            table == "LTYPE"
                            && (
                                string.Equals(name, "ByBlock", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                            )
                        ) || (table == "VPORT" && string.Equals(name, "*Active", StringComparison.OrdinalIgnoreCase))
                    )
                    {
                        continue;
                    }

                    int atWalk = walk.Count;
                    walk.Add(item);

                    if (!walkIndex.ContainsKey(name))
                    {
                        walkIndex.Add(name, atWalk);
                    }
                }
            }

            var made = new TableSnapshot
            {
                EditCount = editCount,
                NamesVersion = document.TableNamesVersion,
                RecordCount = raw.Count,
                BlocksFreed = file.BlocksFreed,
                RemovedCount = file.RemovedCount,
                All = all,
                Walk = walk,
                AllIndex = allIndex,
                WalkIndex = walkIndex,
            };
            perTable[table] = made;
            return made;
        }

        /// <summary>
        /// The records of a table, in the order of the table: the blocks of model space and paper space are not among them, and
        /// for <c>tblnext</c> (<paramref name="walking"/>) neither are the linetypes ByBlock and ByLayer, which AutoCAD 2021's
        /// walk of the linetypes leaves out (the dump of every routine run lists Continuous alone).
        /// </summary>
        private static List<DxfItem> RecordsOf(CadDocument document, string table, bool walking = false)
        {
            TableSnapshot snapshot = SnapshotOf(document, table);
            return walking ? snapshot.Walk : snapshot.All;
        }

        internal static string NameOfRecord(DxfItem item)
        {
            foreach (DxfTypedValue group in item.Groups)
            {
                if (group.TypeCode == 2)
                {
                    return group.Value.Trim();
                }
            }

            return string.Empty;
        }

        private static int IndexOfRecord(List<DxfItem> records, string name)
        {
            string trimmed = name.Trim();

            for (int i = 0; i < records.Count; i++)
            {
                if (string.Equals(NameOfRecord(records[i]), trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Gives the list of a symbol table the count of the records it has now (group 70), as AutoCAD 2021 counts them: not
        /// the linetypes ByBlock and ByLayer, nor the blocks of model space and the first paper space. The file's own count is
        /// that of the day it was written.
        /// </summary>
        private static void CountRecords(CadDocument document, List<KeyValuePair<int, object>> pairs)
        {
            string table = pairs.Find(p => p.Key == 2).Value as string;
            int at = pairs.FindIndex(p => p.Key == 70);

            if (table == null || at < 0)
            {
                return;
            }

            table = table.ToUpperInvariant();
            int count = RecordsOf(document, table == "BLOCK_RECORD" ? "BLOCK" : table, table == "LTYPE").Count;
            pairs[at] = LispEntityData.Pair(70, count);
        }

        private static object TableSearch(
            CadCommandSession session,
            TableState walk,
            object[] arguments,
            string table,
            string name,
            bool setNext
        )
        {
            TableSnapshot snapshot = SnapshotOf(session.Document, table);
            string trimmed = name.Trim();

            if (!snapshot.AllIndex.TryGetValue(trimmed, out int at))
            {
                return null;
            }

            if (setNext)
            {
                // The next record is the one after it in the walk of the table.
                if (snapshot.WalkIndex.TryGetValue(trimmed, out int walkAt))
                {
                    walk.Next[table] = walkAt + 1;
                }
                else if (table == "LTYPE")
                {
                    // AutoCAD 2021 (audit64 [tbls-ltype-bylayer-setnext]): ByLayer and ByBlock leave tblnext at the end (nil).
                    walk.Next[table] = snapshot.Walk.Count;
                }
                else
                {
                    // AutoCAD 2021 (VPORT "*Active"): advance to the first walkable record following it in the table.
                    int nextWalk = snapshot.Walk.Count;

                    for (int i = at + 1; i < snapshot.All.Count; i++)
                    {
                        if (snapshot.WalkIndex.TryGetValue(NameOfRecord(snapshot.All[i]), out int found))
                        {
                            nextWalk = found;
                            break;
                        }
                    }

                    walk.Next[table] = nextWalk;
                }
            }

            return RecordList(session.Document, table, snapshot.All[at]);
        }

        private static object TableNext(
            CadCommandSession session,
            TableState walk,
            object[] arguments,
            string table,
            bool rewind
        )
        {
            if (rewind)
            {
                walk.Next[table] = 0;
            }

            List<DxfItem> records = SnapshotOf(session.Document, table).Walk;
            walk.Next.TryGetValue(table, out int next);

            if (next >= records.Count)
            {
                return null;
            }

            walk.Next[table] = next + 1;
            return RecordList(session.Document, table, records[next]);
        }

        private static object TableObject(CadCommandSession session, object[] arguments, string table, string name)
        {
            string trimmed = name.Trim();

            // A block gives the name of its BLOCK entity, whose entget is the list of the block's beginning (AutoCAD 2021, console,
            // l2p pa), not that of its record; *Model_Space and *Paper_Space are reachable by tblobjname even though tblsearch hides them.
            if (table == "BLOCK")
            {
                foreach (DxfFileBlock block in session.Document.Database.File.Blocks.Values)
                {
                    if (
                        block.Head != null
                        && !block.Head.IsRemoved
                        && !string.IsNullOrEmpty(block.Head.Handle)
                        && string.Equals(block.Name, trimmed, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return new LispEntityName(block.Head.Handle);
                    }
                }
            }

            TableSnapshot snapshot = SnapshotOf(session.Document, table);

            if (!snapshot.AllIndex.TryGetValue(trimmed, out int at))
            {
                return null;
            }

            return new LispEntityName(snapshot.All[at].Handle);
        }

        #region Making a record

        // The subclass marker each table's record has after AcDbSymbolTableRecord.
        private static readonly string[][] RecordMarkers =
        {
            new[] { "LAYER", "AcDbLayerTableRecord" },
            new[] { "LTYPE", "AcDbLinetypeTableRecord" },
            new[] { "STYLE", "AcDbTextStyleTableRecord" },
            new[] { "APPID", "AcDbRegAppTableRecord" },
            new[] { "DIMSTYLE", "AcDbDimStyleTableRecord" },
            new[] { "UCS", "AcDbUCSTableRecord" },
            new[] { "VIEW", "AcDbViewTableRecord" },
            new[] { "VPORT", "AcDbViewportTableRecord" },
        };

        /// <summary>Whether a type is a record of a table, which <c>entmake</c> makes by its own rules: all of AutoCAD's but BLOCK_RECORD, which it refuses.</summary>
        private static bool IsRecordType(string type) =>
            type == "BLOCK_RECORD" || Array.Exists(RecordMarkers, m => m[0] == type);

        /// <summary>
        /// Makes a record of a table from a list, as <c>entmake</c> does (AutoCAD 2021, l2p pa and p2): the list has both subclass
        /// markers, AcDbSymbolTableRecord and the table's own, and a name no record of the table has and a record can have; else
        /// nil, silently. A layer that names a linetype that is not loaded writes <c>Error: Undefined line type NOSUCH in
        /// LayerTableRecord GHL4</c> with no line break and gives nil. What the list gives not is what a record made by the
        /// commands has (a layer is colour 7, Continuous). The change is one step with the form, and <c>entlast</c> is as it was.
        /// </summary>
        private static object MakeRecord(
            LispInterpreter lisp,
            CadCommandSession session,
            string type,
            List<KeyValuePair<int, object>> given,
            object list
        )
        {
            string[] kind = Array.Find(RecordMarkers, m => m[0] == type);
            string name = given.FindLast(p => p.Key == 2).Value as string;

            if (
                kind == null
                || !HasMarker(given, "AcDbSymbolTableRecord")
                || !HasMarker(given, kind[1])
                || name == null
            )
            {
                return null;
            }

            if (!CadLayerEditor.IsLayerName(name))
            {
                return null;
            }

            try
            {
                DxfSymbolTable.CheckName(name, nameof(name));
            }
            catch (ArgumentException)
            {
                return null;
            }

            CadDocument document = session.Document;

            if (FindTableRecord(document, type, name) != null)
            {
                return null;
            }

            RejectInvalidNegativeGroups(given);

            if (!TryXdata(lisp, document, given, out XdataChange xdata))
            {
                return null;
            }

            if (xdata != null && XdataExceedsLimit(lisp, xdata.Written))
            {
                return null;
            }

            // AutoCAD 2021 (accoreconsole): entmake of UCS with extended data (-3) returns nil.
            if (xdata != null && type == "UCS")
            {
                return null;
            }

            DxfDatabase database = document.Database;
            int flags = given.FindLast(p => p.Key == 70).Value is int own ? own : 0;
            var rest = given.FindAll(p =>
                p.Key >= 0
                && p.Key != 0
                && p.Key != 2
                && p.Key != 5
                && p.Key != 70
                && p.Key != 100
                && p.Key != 102
                && p.Key != 105
                && p.Key != 330
            );
            Action<CadEditScope> make;

            try
            {
                switch (type)
                {
                    case "LAYER":
                        string linetype = rest.FindLast(p => p.Key == 6).Value as string ?? "Continuous";

                        if (!CadLinetypes.CanBeGiven(database, linetype))
                        {
                            lisp.Write("Error: Undefined line type " + linetype + " in LayerTableRecord " + name);
                            return null;
                        }

                        DxfLayerTableRecord layer = NewLayer(name, linetype, flags, rest);
                        make = s => s.Database.LayerTable.Add(layer);
                        break;
                    case "STYLE":
                        DxfTextStyleTableRecord style = NewTextStyle(name, flags, rest);
                        make = s => s.Database.TextStyleTable.Add(style);
                        break;
                    case "LTYPE":
                        make = Linetype(name, flags, rest);
                        break;
                    default:
                        make = Raw(type, kind[1], name, flags, rest);
                        break;
                }
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                GeometryHelperLog.Debug(
                    "LispDrawing: entmake of a " + type + " record was refused: " + exception.Message
                );
                return null;
            }

            if (make == null)
            {
                return null;
            }

            Action<CadEditScope> action =
                xdata == null
                    ? make
                    : s =>
                    {
                        make(s);
                        DxfItem created = FindTableRecord(s.Document, type, name);

                        if (created != null)
                        {
                            WriteXdata(created.File, created, xdata);
                        }
                    };

            session.OpenLispStep();
            session.HoldLispStep();
            var made = new CadEditRecord(CadEditRecordKind.TableChanged, null, "New " + type, null, name)
            {
                // A layer made draws nothing, unless an entity already drawn named it (see CadDocument.Changed).
                AddsLayer = type == "LAYER",
            };
            Action<CadEditScope> applied = action;

            // A dimension style made is read by no entity but a leader or a tolerance that named it before: no other list is dropped.
            if (type == "DIMSTYLE")
            {
                applied = s =>
                {
                    action(s);
                    made.Redrawn = CadDimStyleEditor.ReadersOf(s.Document, name, made.Property);
                };
            }

            CadEditResult result = session.Apply("ENTMAKE", new[] { made }, applied);
            return result.Succeeded ? list : null;
        }

        private static bool HasMarker(List<KeyValuePair<int, object>> given, string marker) =>
            given.Exists(p =>
                p.Key == 100
                && p.Value is string text
                && string.Equals(text, marker, StringComparison.OrdinalIgnoreCase)
            );

        private static double RealOf(List<KeyValuePair<int, object>> groups, int code, double otherwise) =>
            TryReal(LastOf(groups, code), out double real) ? real : otherwise;

        /// <summary>Splits a layer's DXF group 62 colour into its ACI index (1 to 255) and off flag; false for out-of-range values including <see cref="int.MinValue"/>.</summary>
        private static bool TryLayerColour(int colour, out int index, out bool isOff)
        {
            if (colour == int.MinValue)
            {
                index = 0;
                isOff = false;
                return false;
            }

            int abs = Math.Abs(colour);

            if (abs < 1 || abs > 255)
            {
                index = 0;
                isOff = false;
                return false;
            }

            index = abs;
            isOff = colour < 0;
            return true;
        }

        /// <summary>Whether a DXF group 370 value is a valid lineweight for a layer (excludes ByLayer -1 and ByBlock -2).</summary>
        private static bool IsLayerLineWeight(int weight) =>
            weight != (int)DxfLineWeight.ByLayer && weight != (int)DxfLineWeight.ByBlock && IsEntityLineWeight(weight);

        private static DxfItem FindTableRecord(CadDocument document, string type, string name)
        {
            TableSnapshot snapshot = SnapshotOf(document, type);
            return snapshot.AllIndex.TryGetValue(name.Trim(), out int index) ? snapshot.All[index] : null;
        }

        /// <summary>A layer of a list: its colour (a negative one is turned off), flags 1 (frozen) and 4 (locked), lineweight and whether it is plotted; the colour 7 and plotted where the list gives none.</summary>
        private static DxfLayerTableRecord NewLayer(
            string name,
            string linetype,
            int flags,
            List<KeyValuePair<int, object>> rest
        )
        {
            int colour = rest.FindLast(p => p.Key == 62).Value is int given ? given : 7;

            if (!TryLayerColour(colour, out int colourIndex, out bool isOff))
            {
                throw new ArgumentException(
                    "A layer colour of " + colour.ToString(CultureInfo.InvariantCulture) + " is out of range."
                );
            }

            var layer = new DxfLayerTableRecord
            {
                Name = name,
                ColorIndex = colourIndex,
                LinetypeName = linetype,
                IsOff = isOff,
                IsFrozen = (flags & 1) != 0,
                IsLocked = (flags & 4) != 0,
            };

            if (rest.FindLast(p => p.Key == 370).Value is int weight)
            {
                if (!IsLayerLineWeight(weight))
                {
                    throw new ArgumentException(
                        "A lineweight of " + weight.ToString(CultureInfo.InvariantCulture) + " is not one."
                    );
                }

                layer.LineWeight = (DxfLineWeight)weight;
            }

            if (rest.FindLast(p => p.Key == 290).Value is int plotted)
            {
                layer.IsPlottable = plotted != 0;
            }

            return layer;
        }

        /// <summary>Wraps a text style's obliquing angle in radians into (-pi, pi], so e.g. 2*pi - 15 deg maps to -15 deg.</summary>
        private static double WrapObliqueAngle(double angle)
        {
            const double Turn = 2.0 * Math.PI;
            double wrapped = angle % Turn;

            if (wrapped > Math.PI)
            {
                wrapped -= Turn;
            }
            else if (wrapped <= -Math.PI)
            {
                wrapped += Turn;
            }

            return wrapped;
        }

        /// <summary>A text style of a list: its font file (txt where none), big font, fixed height, width, slant (in radians, as the list of AutoCAD gives it) and the vertical flag.</summary>
        private static DxfTextStyleTableRecord NewTextStyle(
            string name,
            int flags,
            List<KeyValuePair<int, object>> rest
        )
        {
            // AutoCAD 2021: a STYLE with the shape-file bit (1) in group 70 cannot be made via entmake.
            if ((flags & 1) != 0)
            {
                throw new ArgumentException("A shape-file text style cannot be created via entmake.");
            }

            string fileName = rest.FindLast(p => p.Key == 3).Value as string ?? "txt";
            string bigFont = rest.FindLast(p => p.Key == 4).Value as string ?? string.Empty;

            if (!LispEntityData.IsStorable("STYLE", 3, fileName) || !LispEntityData.IsStorable("STYLE", 4, bigFont))
            {
                throw new ArgumentException("A text style font file name cannot hold a control character.");
            }

            var style = new DxfTextStyleTableRecord
            {
                Name = name,
                FileName = fileName,
                BigFontFileName = bigFont,
                TextSize = RealOf(rest, 40, 0.0),
                XScale = RealOf(rest, 41, 1.0),
                ObliquingAngle = WrapObliqueAngle(RealOf(rest, 50, 0.0)),
                IsVertical = (flags & 4) != 0,
            };

            if (rest.FindLast(p => p.Key == 71).Value is int generation)
            {
                style.FlagBits = (byte)generation;
            }

            return style;
        }

        /// <summary>
        /// A linetype of a list: its description, the length of its pattern and the groups of its dashes, a 74 (0) given after each
        /// dash that gives none, as AutoCAD writes them.
        /// </summary>
        private static Action<CadEditScope> Linetype(string name, int flags, List<KeyValuePair<int, object>> rest)
        {
            string description = rest.FindLast(p => p.Key == 3).Value as string ?? string.Empty;

            if (!LispEntityData.IsStorable("LTYPE", 3, description))
            {
                return null;
            }

            List<KeyValuePair<int, object>> pattern = rest.FindAll(p =>
                p.Key != 3 && p.Key != 72 && p.Key != 73 && p.Key != 40
            );
            var withKinds = new List<KeyValuePair<int, object>>(pattern.Count + 4);

            for (int i = 0; i < pattern.Count; i++)
            {
                withKinds.Add(pattern[i]);

                if (pattern[i].Key == 49 && !(i + 1 < pattern.Count && pattern[i + 1].Key == 74))
                {
                    withKinds.Add(LispEntityData.Pair(74, 0));
                }
            }

            int count = rest.FindLast(p => p.Key == 73).Value is int dashes
                ? dashes
                : withKinds.FindAll(p => p.Key == 49).Count;
            double length = 0.0;

            foreach (KeyValuePair<int, object> dash in withKinds)
            {
                if (dash.Key == 49)
                {
                    length += Math.Abs(
                        dash.Value is double real ? real
                        : dash.Value is int whole ? whole
                        : 0.0
                    );
                }
            }

            length = RealOf(rest, 40, length);

            if (!LispEntityData.IsStorable("LTYPE", 40, length) || !LispEntityData.CanWrite("LTYPE", withKinds))
            {
                return null;
            }

            List<KeyValuePair<int, string>> groups = LispEntityData.ToGroups("LTYPE", withKinds);
            return s =>
            {
                if (s.Database.File.AddLinetype(name, flags, description, length, count, groups) == null)
                {
                    throw new InvalidOperationException("The drawing has no table of linetypes.");
                }
            };
        }

        /// <summary>
        /// A record that is written as its groups are given, after its name and flags: an application, a dimension style (whose
        /// groups 270 and 287 are the file's 277 and 289, and whose block names 5, 6 and 7 are left to the commands of the arrowheads),
        /// a UCS, a view or a viewport. A UCS has (79 . 0) (146 . 0) and a view (281 . 0) (72 . 0) as the commands make them.
        /// </summary>
        private static Action<CadEditScope> Raw(
            string table,
            string marker,
            string name,
            int flags,
            List<KeyValuePair<int, object>> rest
        )
        {
            var groups = new List<KeyValuePair<int, object>>();

            foreach (KeyValuePair<int, object> pair in rest)
            {
                if (table == "DIMSTYLE" && IsDimStyleArrowBlockCode(pair.Key))
                {
                    continue;
                }

                int code = table == "DIMSTYLE" ? DimStyleFileCode(pair.Key) : pair.Key;
                groups.Add(LispEntityData.Pair(code, pair.Value));
            }

            if (table == "UCS")
            {
                AddMissing(groups, 79, 0);
                AddMissing(groups, 146, 0.0);
            }
            else if (table == "VIEW")
            {
                AddMissing(groups, 281, 0);
                AddMissing(groups, 72, 0);
            }

            if (!LispEntityData.CanWrite(table, groups))
            {
                return null;
            }

            List<KeyValuePair<int, string>> text = LispEntityData.ToGroups(table, groups);
            return s =>
            {
                DxfItem item = s.Database.File.AddTableRecord(table, marker, b =>
                {
                    b.Group(2, name);
                    b.Group(70, flags);

                    foreach (KeyValuePair<int, string> group in text)
                    {
                        b.Group(group.Key, group.Value);
                    }
                });

                if (item == null)
                {
                    throw new InvalidOperationException("The drawing has no " + table + " table.");
                }

                if (table == "DIMSTYLE")
                {
                    DxfDimStyleTable.ListHandle(s.Database.File, item.Handle, true);
                }
            };
        }

        #endregion

        #region The lists

        /// <summary>The short list of a record: its type, name and flags first, then what the table's record holds.</summary>
        private static object RecordList(CadDocument document, string table, DxfItem item)
        {
            var pairs = new List<KeyValuePair<int, object>> { LispEntityData.Pair(0, table) };

            switch (table)
            {
                case "DIMSTYLE":
                    pairs.AddRange(DimstyleGroups(document, item));
                    break;
                case "BLOCK":
                    pairs.AddRange(BlockGroups(document, item));
                    break;
                case "LAYER":
                    pairs.AddRange(Kept(item, c => c == 2 || c == 70 || c == 62 || c == 6));
                    break;
                case "UCS":
                    // AutoCAD 2021 (l2p pa): (79 . 0) (146 . 0.0) follow the axes, the record has them or not.
                    pairs.AddRange(
                        Kept(item, c => c == 2 || c == 70 || c == 10 || c == 11 || c == 12 || c == 79 || c == 146)
                    );
                    AddMissing(pairs, 79, 0);
                    AddMissing(pairs, 146, 0.0);
                    break;
                case "VIEW":
                    // AutoCAD 2021 (l2p pa): the groups below 100 but 73, with (72 . 0) after (71 . 0), then the view's own UCS (110, 111,
                    // 112) and (79 . 0) (146 . 0.0), which the record has or not.
                    pairs.AddRange(Kept(item, c => c < 100 && c != 73 && c != 79));
                    int after = pairs.FindLastIndex(p => p.Key == 71);

                    if (!pairs.Exists(p => p.Key == 72))
                    {
                        pairs.Insert(after < 0 ? pairs.Count : after + 1, LispEntityData.Pair(72, 0));
                    }

                    pairs.AddRange(Kept(item, c => c == 110 || c == 111 || c == 112 || c == 79 || c == 146));
                    AddMissing(pairs, 110, new[] { 0.0, 0.0, 0.0 });
                    AddMissing(pairs, 111, new[] { 1.0, 0.0, 0.0 });
                    AddMissing(pairs, 112, new[] { 0.0, 1.0, 0.0 });
                    AddMissing(pairs, 79, 0);
                    AddMissing(pairs, 146, 0.0);
                    EnsureTable2DPoints(table, pairs);
                    break;
                case "VPORT":
                    // AutoCAD 2021 (audit64 [tbls-vport-act], [vport-vp1-tbls]): codes < 100 excluding 60, 61, 63, 65 and 79,
                    // followed by (65 . 1) and the viewport's UCS (110, 111, 112, 79, 146); points 10..15 stay 2D.
                    pairs.AddRange(Kept(item, c => c < 100 && c != 60 && c != 61 && c != 63 && c != 65 && c != 79));
                    pairs.AddRange(Kept(item, c => c == 65));
                    AddMissing(pairs, 65, 1);
                    pairs.AddRange(Kept(item, c => c == 110 || c == 111 || c == 112 || c == 79 || c == 146));
                    AddMissing(pairs, 110, new[] { 0.0, 0.0, 0.0 });
                    AddMissing(pairs, 111, new[] { 1.0, 0.0, 0.0 });
                    AddMissing(pairs, 112, new[] { 0.0, 1.0, 0.0 });
                    AddMissing(pairs, 79, 0);
                    AddMissing(pairs, 146, 0.0);
                    EnsureTable2DPoints(table, pairs);
                    break;
                case "LTYPE":
                    // AutoCAD 2021 (l2p pa): no group 74 where it is 0, as every dash of a plain linetype has it.
                    pairs.AddRange(
                        Kept(item, c => true).FindAll(p => !(p.Key == 74 && p.Value is int kind && kind == 0))
                    );
                    break;
                case "STYLE":
                    // AutoCAD 2021 (l2p p3): the obliquing is in radians (0.261799 for 15 degrees), the file has it in degrees.
                    foreach (KeyValuePair<int, object> pair in Kept(item, c => true))
                    {
                        pairs.Add(StyleSlantToRadians(pair));
                    }

                    break;
                default:
                    pairs.AddRange(Kept(item, c => true));
                    break;
            }

            var items = new List<object>(pairs.Count);

            foreach (KeyValuePair<int, object> pair in pairs)
            {
                items.Add(LispEntityData.ToItem(pair));
            }

            return LispInterpreter.ListOf(items);
        }

        /// <summary>
        /// The tail of a layer's list as AutoCAD 2021 gives it (console, l2p2 pf): the plot flag (290, 1 where the record has none), the
        /// lineweight (370, -3 for the default one), the plot style (390) and the material (347) and visual style (348) objects,
        /// in that order after the colour and linetype. The presenter keeps no material or visual style object, so where the record
        /// names none the two are the name of no object (handle 0): <c>entget</c> of it is nil, as AutoCAD's is for 348.
        /// </summary>
        internal static void CompleteLayer(List<KeyValuePair<int, object>> pairs)
        {
            var tail = new Dictionary<int, object>();

            foreach (int code in new[] { 290, 370, 390, 347, 348 })
            {
                int at = pairs.FindIndex(p => p.Key == code);

                if (at >= 0)
                {
                    tail[code] = pairs[at].Value;
                    pairs.RemoveAt(at);
                }
            }

            pairs.Add(LispEntityData.Pair(290, tail.TryGetValue(290, out object plot) ? plot : 1));
            pairs.Add(LispEntityData.Pair(370, tail.TryGetValue(370, out object weight) ? weight : -3));

            if (tail.TryGetValue(390, out object style))
            {
                pairs.Add(LispEntityData.Pair(390, style));
            }

            pairs.Add(
                LispEntityData.Pair(
                    347,
                    tail.TryGetValue(347, out object material) ? material : new LispEntityName("0")
                )
            );
            pairs.Add(
                LispEntityData.Pair(348, tail.TryGetValue(348, out object visual) ? visual : new LispEntityName("0"))
            );
        }

        /// <summary>Keeps VIEW (10) and VPORT (10..15) points 2D in <c>tblsearch</c>/<c>tblnext</c> even when a file stored a Z coordinate.</summary>
        private static void EnsureTable2DPoints(string table, List<KeyValuePair<int, object>> pairs)
        {
            for (int i = 0; i < pairs.Count; i++)
            {
                KeyValuePair<int, object> pair = pairs[i];

                if (LispEntityData.IsTable2DPoint(table, pair.Key) && pair.Value is double[] pt && pt.Length > 2)
                {
                    pairs[i] = LispEntityData.Pair(pair.Key, new[] { pt[0], pt[1] });
                }
            }
        }

        /// <summary>Puts a group last where the list has none of its code.</summary>
        private static void AddMissing(List<KeyValuePair<int, object>> pairs, int code, object value)
        {
            if (!pairs.Exists(p => p.Key == code))
            {
                pairs.Add(LispEntityData.Pair(code, value));
            }
        }

        /// <summary>The groups of a record as the file holds them, without its handle, owner, subclass markers and reactors, those a test lets through.</summary>
        private static List<KeyValuePair<int, object>> Kept(DxfItem item, Func<int, bool> wanted)
        {
            var kept = new List<KeyValuePair<int, object>>();

            foreach (KeyValuePair<int, object> pair in LispEntityData.Read(item.Groups, item.Type))
            {
                if (
                    pair.Key == 5
                    || pair.Key == 105
                    || pair.Key == 330
                    || pair.Key == 100
                    || pair.Key == 102
                    || pair.Key == 360
                )
                {
                    continue;
                }

                if (wanted(pair.Key))
                {
                    kept.Add(pair);
                }
            }

            return kept;
        }

        /// <summary>A block's name, flags (1 anonymous, 2 attributes, 4 external reference), description, base point and the name of its first entity.</summary>
        private static List<KeyValuePair<int, object>> BlockGroups(CadDocument document, DxfItem item)
        {
            string name = NameOfRecord(item);
            DxfBlockTableRecord block = document.Database.BlockTable.Has(name)
                ? document.Database.BlockTable[name] as DxfBlockTableRecord
                : null;
            int flags = 0;
            double[] origin = { 0.0, 0.0, 0.0 };
            object first = null;

            if (block != null)
            {
                flags =
                    (block.IsAnonymous ? 1 : 0)
                    | (block.HasAttributeDefinitions ? 2 : 0)
                    | (block.IsFromExternalReference ? 4 : 0);
                origin = new[] { block.Origin.X, block.Origin.Y, block.Origin.Z };

                foreach (DxfItem entity in Items(block))
                {
                    first = new LispEntityName(entity.Handle);
                    break;
                }
            }

            // AutoCAD 2021 (l2p pa, D1108): the description (4) follows the flags, empty where the block has none.
            var groups = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(2, name),
                LispEntityData.Pair(70, flags),
                LispEntityData.Pair(4, block?.Comments ?? string.Empty),
                LispEntityData.Pair(10, origin),
            };

            // A block with no entity names its ENDBLK (AutoCAD 2021, console, l2p2 pf).
            first = first ?? EndOf(document, name);

            if (first != null)
            {
                groups.Add(LispEntityData.Pair(-2, first));
            }

            return groups;
        }

        /// <summary>
        /// The groups of a dimension style in the order of AutoCAD 2021's list (q5): the variables of R13 with the value the style
        /// has or AutoCAD's own where it gives none, the block names (5, 6, 7) as text, the old DIMUNIT (270) of DIMLUNIT, and the
        /// text style of DIMTXSTY (340) as an entity name.
        /// </summary>
        private static List<KeyValuePair<int, object>> DimstyleGroups(CadDocument document, DxfItem item)
        {
            var groups = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(2, NameOfRecord(item)),
                LispEntityData.Pair(70, FlagsOf(item)),
            };
            var record = (DxfDimStyleTableRecord)document.Database.DimStyleTable[NameOfRecord(item)];

            foreach (int code in DimstyleCodes)
            {
                switch (code)
                {
                    case 5:
                    case 6:
                    case 7:
                        string handle = record.Text(
                            DxfDimVariable.Named(
                                code == 5 ? "Dimblk"
                                : code == 6 ? "Dimblk1"
                                : "Dimblk2"
                            )
                        );
                        groups.Add(LispEntityData.Pair(code, BlockNameOf(document, handle)));
                        break;
                    case 340:
                        string style = record.Text(DxfDimVariable.Named("Dimtxsty"));
                        groups.Add(
                            LispEntityData.Pair(
                                340,
                                new LispEntityName(string.IsNullOrWhiteSpace(style) ? "0" : style.Trim())
                            )
                        );
                        break;
                    default:
                        DxfDimVariable variable = DxfDimVariable.OfCode(DimStyleFileCode(code), false);
                        groups.Add(LispEntityData.Pair(code, DimstyleValue(record, variable)));
                        break;
                }
            }

            return groups;
        }

        private static int FlagsOf(DxfItem item)
        {
            foreach (DxfTypedValue group in item.Groups)
            {
                if (group.TypeCode == 70)
                {
                    return int.TryParse(group.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int flags)
                        ? flags
                        : 0;
                }
            }

            return 0;
        }

        private static string BlockNameOf(CadDocument document, string handle)
        {
            if (string.IsNullOrWhiteSpace(handle))
            {
                return string.Empty;
            }

            DxfItem block = FindItem(document, handle.Trim());

            if (block == null)
            {
                return string.Empty;
            }

            // The name AutoCAD lists for an arrowhead of its own is its block's without the underscore: None, Dot, ArchTick.
            string name = NameOfRecord(block);
            return document.Database.BlockTable.Has(name)
                ? CadArrowheads.ListedName(document.Database.BlockTable[name])
                : name;
        }

        private static object DimstyleValue(DxfDimStyleTableRecord record, DxfDimVariable variable)
        {
            string text = record.Text(variable) ?? variable.Fallback;

            switch (variable.Kind)
            {
                case DxfDimKind.Real:
                case DxfDimKind.Angle:
                    return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double real)
                        ? real
                        : 0.0;
                case DxfDimKind.Text:
                    return text ?? string.Empty;
                default:
                    return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int whole)
                        ? whole
                        : 0;
            }
        }

        private static bool IsDimStyleArrowBlockCode(int code) => code == 5 || code == 6 || code == 7;

        private static int DimStyleFileCode(int code) =>
            code == 270 ? 277
            : code == 287 ? 289
            : code;

        private static KeyValuePair<int, object> StyleSlantToRadians(KeyValuePair<int, object> pair) =>
            pair.Key == 50 && pair.Value is double degrees ? LispEntityData.Pair(50, degrees * Math.PI / 180.0) : pair;

        #endregion
    }
}
