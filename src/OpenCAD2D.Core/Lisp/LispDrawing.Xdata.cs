using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The extended data of an object as AutoLISP sees it: <c>regapp</c>, which registers the application name that data is
    /// kept under, <c>xdroom</c> and <c>xdsize</c>, which count its bytes against the 16 383 an object may hold, and the rules
    /// <c>entmod</c> and <c>entmake</c> follow for a group -3 (AutoCAD 2021, probes x1 to x3 of C4b): an application not
    /// registered is refused with <c>Invalid application name in 1001 group</c>, the data written is put first among the
    /// object's, and an application given with nothing after its name loses its data.
    /// </summary>
    internal static partial class LispDrawing
    {
        /// <summary>The bytes of extended data an object may hold.</summary>
        private const int XdataLimit = 16383;

        /// <summary>The maximum character length AutoCAD 2021 accepts in an XDATA group 1000 string.</summary>
        private const int XdataMaxStringLength = 255;

        /// <summary>The byte length above which AutoCAD 2021 writes a warning for an XDATA group 1004 binary chunk.</summary>
        private const int XdataWarnBinaryBytes = 127;

        /// <summary>The maximum byte length encodable in an XDATA group 1004 binary chunk length byte.</summary>
        private const int XdataMaxBinaryBytes = 255;

        static partial void RegisterXdata(LispInterpreter lisp, CadCommandSession session)
        {
            DrawingState state = StateOf(lisp);

            lisp.Define("REGAPP", 1, 1, a => RegApp(lisp, session, LispInterpreter.Str(a[0])));
            lisp.Define("XDROOM", 1, 1, a =>
            {
                LispEntityName name = NameOf(a[0]);
                return lisp.OnOwner(() => XdRoom(session, state, name));
            });
            lisp.Define("XDSIZE", 1, 1, a => lisp.OnOwner(() => XdSize(session, a[0])));
        }

        #region regapp

        /// <summary>
        /// <c>(regapp name)</c>: adds the name to the table of applications. Gives the name where it was added, and nil where the
        /// table has it already (letters of either case the same) or the name cannot be one (empty, or with one of
        /// <c>&lt; &gt; / \ " : ; ? * | , = `</c> in it); AutoCAD 2021, probe x1.
        /// </summary>
        private static object RegApp(LispInterpreter lisp, CadCommandSession session, string name)
        {
            var given = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(0, "APPID"),
                LispEntityData.Pair(100, "AcDbSymbolTableRecord"),
                LispEntityData.Pair(100, "AcDbRegAppTableRecord"),
                LispEntityData.Pair(2, name),
                LispEntityData.Pair(70, 0),
            };

            // A name with one of the characters no table takes is nil, a comma and a semicolon among them (probe x1).
            if (name.IndexOfAny(new[] { '<', '>', '/', '\\', '"', ':', ';', '?', '*', '|', ',', '=', '`' }) >= 0)
            {
                return null;
            }

            return lisp.OnOwner(() => MakeRecord(lisp, session, "APPID", given, name));
        }

        #endregion

        #region xdroom and xdsize

        /// <summary>
        /// <c>(xdroom ename)</c>: how many bytes of extended data an object can still take, 16 383 less what it holds, as
        /// <see cref="XdataSize(IReadOnlyList{DxfTypedValue})"/> counts it; nil for a name that names nothing. An entity, a record
        /// of a table and an object of the OBJECTS section all take it (probe x1: a layer with a 12-byte text gives 16 371).
        /// </summary>
        private static object XdRoom(CadCommandSession session, DrawingState state, LispEntityName name)
        {
            DxfItem item = FindItem(session.Document, state.Resolve(name.Handle, session.Document));
            return item == null ? null : (object)(XdataLimit - XdataSize(item.File.XDataOf(item)));
        }

        /// <summary>
        /// The bytes the extended data of a record takes, as AutoCAD counts them (probes x1 to x3): an application with any data
        /// takes 3 for its name and then each group takes its code and its value: a string 3 and two for each character, a
        /// brace 2, a layer's name 3, binary data 2 and a byte for each two digits, a handle 9, a point, a world position,
        /// displacement or direction 25, a real, distance or scale 9, an integer 3 and a long 5. The text "B-12" under one
        /// application takes 3 + 3 + 2 * 4 = 14.
        /// </summary>
        private static int XdataSize(IReadOnlyList<DxfTypedValue> groups)
        {
            int total = 0;
            int application = 0;

            foreach (DxfTypedValue group in groups)
            {
                if (group.TypeCode == 1001)
                {
                    total += application > 0 ? 3 + application : 0;
                    application = 0;
                    continue;
                }

                string value = group.TypeCode == 1000 ? DxfReader.Carets(group.Value) : group.Value;
                application += GroupSize(group.TypeCode, value);
            }

            return total + (application > 0 ? 3 + application : 0);
        }

        /// <summary>The bytes of one group of extended data: <see cref="XdataSize(IReadOnlyList{DxfTypedValue})"/> says what each takes; the second and third coordinates of a point take none of their own.</summary>
        private static int GroupSize(int code, string value)
        {
            switch (code)
            {
                case 1000:
                    return 3 + 2 * value.Length;
                case 1002:
                    return 2;
                case 1003:
                    return 3;
                case 1004:
                    return 2 + value.Trim().Length / 2;
                case 1005:
                    return 9;
                case 1010:
                case 1011:
                case 1012:
                case 1013:
                    return 25;
                case 1040:
                case 1041:
                case 1042:
                    return 9;
                case 1070:
                    return 3;
                case 1071:
                    return 5;
                default:
                    return 0;
            }
        }

        /// <summary>
        /// <c>(xdsize list)</c>: the bytes a list of extended data would take, the list as the value of a group -3 is,
        /// <c>(("APP" (1000 . "abc")))</c>. nil where an application is not registered or a layer is not in the drawing. A list
        /// that is not made of applications and groups of the right kinds is <c>bad xdata list</c> with the list, and binary data
        /// of other characters than hexadecimal digits is <c>invalid character in 1004 group</c> (probes x1 to x3). The list
        /// <c>(("APPA" (1000 . "abc")))</c> takes 12, <c>(("APPA"))</c> takes none.
        /// </summary>
        private static object XdSize(CadCommandSession session, object list)
        {
            // AutoCAD 2021 accepts both bare (("APP" ...)) and the (-3 ("APP" ...)) form returned by (assoc -3 (entget e '("*"))).
            object body = list is LispCons head && head.Car is int code && code == -3 ? head.Cdr : list;

            if (!TryApplications(body, out List<KeyValuePair<string, List<KeyValuePair<int, object>>>> applications))
            {
                throw new LispException("bad xdata list: " + LispInterpreter.Print(list, true));
            }

            CadDocument document = session.Document;
            var sizes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, List<KeyValuePair<int, object>>> application in applications)
            {
                foreach (KeyValuePair<int, object> entry in application.Value)
                {
                    if (entry.Key == 1004 && !IsHex((string)entry.Value))
                    {
                        throw new LispException("invalid character in 1004 group");
                    }
                }
            }

            foreach (KeyValuePair<string, List<KeyValuePair<int, object>>> application in applications)
            {
                if (!IsRegistered(document, application.Key))
                {
                    return null;
                }

                string current = application.Key;
                int data = 0;

                foreach (KeyValuePair<int, object> entry in application.Value)
                {
                    if (entry.Key == 1001)
                    {
                        string other = (string)entry.Value;

                        if (!IsRegistered(document, other))
                        {
                            return null;
                        }

                        // A segment closed by a nested 1001 is non-trailing and takes its 3-byte header even with no data groups.
                        sizes[current] = 3 + data;
                        current = other;
                        data = 0;
                        continue;
                    }

                    if (entry.Key == 1003 && !document.Database.LayerTable.Has((string)entry.Value))
                    {
                        return null;
                    }

                    data += entry.Value is string text
                        ? GroupSize(entry.Key, text)
                        : GroupSize(entry.Key, string.Empty);
                }

                // The trailing segment of an application entry takes 0 bytes when it has no groups after its 1001 header.
                sizes[current] = data > 0 ? 3 + data : 0;
            }

            int total = 0;

            foreach (int size in sizes.Values)
            {
                total += size;
            }

            return total;
        }

        /// <summary>Whether the table of applications has a name, letters of either case the same.</summary>
        private static bool IsRegistered(CadDocument document, string name) =>
            FindTableRecord(document, "APPID", name) != null;

        private static bool IsHex(string text)
        {
            foreach (char c in text.Trim())
            {
                if (!Uri.IsHexDigit(c))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The applications of a list of extended data, each its name and its groups as pairs of a code and a value (a string, a
        /// number, or the three coordinates of a point); false for a list that is not one: an item that is not a name followed by
        /// groups, a code outside 1000 to 1071 or one that holds no value (1006 to 1009, 1014 to 1039, 1043 to 1069), or a value
        /// of the wrong kind for its code.
        /// </summary>
        private static bool TryApplications(
            object list,
            out List<KeyValuePair<string, List<KeyValuePair<int, object>>>> applications
        )
        {
            applications = new List<KeyValuePair<string, List<KeyValuePair<int, object>>>>();
            object cell = list;

            while (cell is LispCons item)
            {
                if (!(item.Car is LispCons entry) || !(entry.Car is string name))
                {
                    return false;
                }

                var groups = new List<KeyValuePair<int, object>>();
                object rest = entry.Cdr;

                while (rest is LispCons next)
                {
                    if (!TryGroup(next.Car, out KeyValuePair<int, object> group))
                    {
                        return false;
                    }

                    groups.Add(group);
                    rest = next.Cdr;
                }

                if (rest != null)
                {
                    return false;
                }

                applications.Add(new KeyValuePair<string, List<KeyValuePair<int, object>>>(name, groups));
                cell = item.Cdr;
            }

            return cell == null && applications.Count > 0;
        }

        /// <summary>A group of extended data of a list: its code and its value, a string, a real or whole number, or a point as three coordinates; false where it is no group of 1000 to 1071 or its value is of another kind.</summary>
        private static bool TryGroup(object item, out KeyValuePair<int, object> group)
        {
            group = default;

            if (!(item is LispCons cons) || !(cons.Car is int code))
            {
                return false;
            }

            object value = cons.Cdr;

            switch (code)
            {
                case 1000:
                case 1001:
                case 1002:
                case 1003:
                case 1004:
                case 1005:
                    if (!(value is string))
                    {
                        return false;
                    }

                    break;
                case 1010:
                case 1011:
                case 1012:
                case 1013:
                    var coordinates = new List<double>(3);
                    object cell = value;

                    while (cell is LispCons next)
                    {
                        if (next.Car is int whole)
                        {
                            coordinates.Add(whole);
                        }
                        else if (next.Car is double real)
                        {
                            coordinates.Add(real);
                        }
                        else
                        {
                            return false;
                        }

                        cell = next.Cdr;
                    }

                    if (cell != null || coordinates.Count < 2 || coordinates.Count > 3)
                    {
                        return false;
                    }

                    value = new[] { coordinates[0], coordinates[1], coordinates.Count > 2 ? coordinates[2] : 0.0 };
                    break;
                case 1040:
                case 1041:
                case 1042:
                    if (value is int integer)
                    {
                        value = (double)integer;
                    }
                    else if (!(value is double))
                    {
                        return false;
                    }

                    break;
                case 1071:
                    if (value is int)
                    {
                        break;
                    }

                    if (
                        value is double realLong
                        && !double.IsNaN(realLong)
                        && !double.IsInfinity(realLong)
                        && realLong >= int.MinValue
                        && realLong <= int.MaxValue
                    )
                    {
                        value = (int)realLong;
                        break;
                    }

                    return false;
                case 1070:
                    if (!(value is int shortValue))
                    {
                        return false;
                    }

                    value = (int)unchecked((short)shortValue);
                    break;
                default:
                    return false;
            }

            group = LispEntityData.Pair(code, value);
            return true;
        }

        #endregion

        #region A group -3 of entmod and entmake

        /// <summary>The extended data a list given to <c>entmod</c> or <c>entmake</c> asks to be written: the groups of the last group -3, and the names every group -3 gave.</summary>
        private sealed class XdataChange
        {
            /// <summary>The groups to write, the application of each opened by its 1001, those with no data left out.</summary>
            internal List<DxfTypedValue> Written { get; } = new List<DxfTypedValue>();

            /// <summary>The applications whose data the object loses before these are written: every one a group -3 names.</summary>
            internal HashSet<string> Named { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Reads the groups -3 of a list given to <c>entmod</c> or <c>entmake</c> (probes x1 to x3 and audit71). A value that
        /// is no list of applications is the error <c>bad DXF group: (-3 ...)</c> and non-hex group 1004 is <c>invalid
        /// character in 1004 group</c>. An application not in the table writes <c>Invalid application name in 1001 group</c>, a
        /// missing 1003 layer <c>Invalid layer name in 1003 group</c>, a code of no meaning (1099) <c>Unrecognized field
        /// type</c>, a 1002 string other than exact <c>"{"</c> or <c>"}"</c> <c>Unrecognized control type</c>, unbalanced braces
        /// <c>Improper nesting in application data.</c>, and duplicate application names (case-insensitive, including via nested
        /// 1001 or multiple -3 groups), group 1000 strings over 255 characters, group 1004 chunks over 255 bytes or missing
        /// non-zero 1005 handles write nothing; all return false (nil). A valid 1004 chunk of 128..255 bytes writes
        /// <c>Binary data chunk length &gt; 127 was ignored.</c> and keeps the bytes. Where the list has several groups -3 with
        /// distinct applications, the last is written and every named application loses its old data. Callers then check total
        /// size with <see cref="XdataExceedsLimit"/> (<c>Too much extended object data - ignored</c>). True with a null change
        /// for a list with none.
        /// </summary>
        private static bool TryXdata(
            LispInterpreter lisp,
            CadDocument document,
            List<KeyValuePair<int, object>> given,
            out XdataChange change
        )
        {
            change = null;

            foreach (KeyValuePair<int, object> pair in given)
            {
                if (pair.Key != -3)
                {
                    continue;
                }

                change = change ?? new XdataChange();
                change.Written.Clear();

                if (pair.Value == null)
                {
                    continue;
                }

                if (HasUnknownCode(pair.Value))
                {
                    lisp.Write("Unrecognized field type");
                    return false;
                }

                if (!TryApplications(pair.Value, out var applications))
                {
                    throw new LispException(
                        "bad DXF group: " + LispInterpreter.Print(new LispCons(-3, pair.Value), true)
                    );
                }

                // Validate binary hex strings (1004) and storable values.
                foreach (KeyValuePair<string, List<KeyValuePair<int, object>>> application in applications)
                {
                    foreach (KeyValuePair<int, object> entry in application.Value)
                    {
                        if (entry.Key == 1004 && !IsHex((string)entry.Value))
                        {
                            throw new LispException("invalid character in 1004 group");
                        }

                        if (!LispEntityData.IsStorable(string.Empty, entry.Key, entry.Value))
                        {
                            return false;
                        }
                    }
                }

                foreach (KeyValuePair<string, List<KeyValuePair<int, object>>> application in applications)
                {
                    if (!IsRegistered(document, application.Key))
                    {
                        lisp.Write("Invalid application name in 1001 group");
                        return false;
                    }

                    if (ValidateBraces(application.Value) is string braceProblem)
                    {
                        lisp.Write(braceProblem);
                        return false;
                    }
                }

                // Validate application uniqueness, nested 1001 names, 1000/1004 limits, 1003 layers and 1005 handles
                // before emitting any 1004 > 127 warning so a rejected -3 writes no stray warning.
                foreach (KeyValuePair<string, List<KeyValuePair<int, object>>> application in applications)
                {
                    if (!ValidateApplication(lisp, document, change, application))
                    {
                        return false;
                    }
                }

                foreach (KeyValuePair<string, List<KeyValuePair<int, object>>> application in applications)
                {
                    AddApplication(lisp, document, change, application);
                }
            }

            return true;
        }

        /// <summary>Whether a list of extended data has a group whose code is 1000 or more and none of those that hold a value (1000 to 1005, 1010 to 1013, 1040 to 1042, 1070, 1071).</summary>
        private static bool HasUnknownCode(object list)
        {
            for (object cell = list; cell is LispCons item; cell = item.Cdr)
            {
                if (!(item.Car is LispCons entry))
                {
                    continue;
                }

                for (object rest = entry.Cdr; rest is LispCons next; rest = next.Cdr)
                {
                    if (next.Car is LispCons group && group.Car is int code && code >= 1000 && !IsXdataCode(code))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsXdataCode(int code) =>
            (code >= 1000 && code <= 1005)
            || (code >= 1010 && code <= 1013)
            || (code >= 1040 && code <= 1042)
            || code == 1070
            || code == 1071;

        /// <summary>
        /// Checks that every group 1002 in an application entry is exactly <c>"{"</c> or <c>"}"</c> (otherwise returning
        /// AutoCAD's <c>Unrecognized control type</c>) and that braces balance within each 1001 segment (otherwise
        /// <c>Improper nesting in application data.</c>); null when valid.
        /// </summary>
        private static string ValidateBraces(List<KeyValuePair<int, object>> groups)
        {
            int depth = 0;

            foreach (KeyValuePair<int, object> group in groups)
            {
                if (group.Key == 1001)
                {
                    if (depth != 0)
                    {
                        return "Improper nesting in application data.";
                    }

                    continue;
                }

                if (group.Key != 1002)
                {
                    continue;
                }

                string brace = (string)group.Value;

                if (brace == "{")
                {
                    depth++;
                }
                else if (brace == "}")
                {
                    depth--;
                }
                else
                {
                    return "Unrecognized control type";
                }

                if (depth < 0)
                {
                    return "Improper nesting in application data.";
                }
            }

            return depth == 0 ? null : "Improper nesting in application data.";
        }

        /// <summary>
        /// Validates one application entry of a group -3: rejects duplicate application names (case-insensitive, including
        /// via nested 1001 groups), unregistered nested 1001 names, group 1000 strings longer than 255 characters, missing
        /// 1003 layers, group 1004 binary chunks longer than 255 bytes and missing non-zero 1005 handles.
        /// </summary>
        private static bool ValidateApplication(
            LispInterpreter lisp,
            CadDocument document,
            XdataChange change,
            KeyValuePair<string, List<KeyValuePair<int, object>>> application
        )
        {
            if (!change.Named.Add(application.Key.Trim()))
            {
                return false;
            }

            foreach (KeyValuePair<int, object> group in application.Value)
            {
                if (group.Key == 1001)
                {
                    string other = (string)group.Value;

                    if (!IsRegistered(document, other))
                    {
                        lisp.Write("Invalid application name in 1001 group");
                        return false;
                    }

                    if (!change.Named.Add(other.Trim()))
                    {
                        return false;
                    }

                    continue;
                }

                if (group.Key == 1000 && ((string)group.Value).Length > XdataMaxStringLength)
                {
                    return false;
                }

                if (group.Key == 1003 && !document.Database.LayerTable.Has((string)group.Value))
                {
                    lisp.Write("Invalid layer name in 1003 group");
                    return false;
                }

                if (group.Key == 1004 && ((string)group.Value).Trim().Length / 2 > XdataMaxBinaryBytes)
                {
                    return false;
                }

                if (group.Key == 1005 && !TryNormalizeXdataHandle(document, (string)group.Value, out _))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Appends the validated groups of one application entry into the change, splitting on any nested 1001 group and
        /// writing AutoCAD's warning when a 1004 binary chunk exceeds 127 bytes.
        /// </summary>
        private static void AddApplication(
            LispInterpreter lisp,
            CadDocument document,
            XdataChange change,
            KeyValuePair<string, List<KeyValuePair<int, object>>> application
        )
        {
            var groups = new List<DxfTypedValue>();
            string current = application.Key;

            foreach (KeyValuePair<int, object> group in application.Value)
            {
                if (group.Key == 1001)
                {
                    FlushApplication(change, current, groups);
                    current = (string)group.Value;
                    groups = new List<DxfTypedValue>();
                    continue;
                }

                if (group.Key == 1004)
                {
                    string hex = ((string)group.Value).Trim().ToUpperInvariant();

                    if ((hex.Length & 1) != 0)
                    {
                        hex = hex.Substring(0, hex.Length - 1);
                    }

                    if (hex.Length / 2 > XdataWarnBinaryBytes)
                    {
                        lisp.Write("Binary data chunk length > 127 was ignored.");
                    }

                    groups.Add(new DxfTypedValue(1004, hex));
                    continue;
                }

                if (group.Key == 1005)
                {
                    TryNormalizeXdataHandle(document, (string)group.Value, out string handle);
                    groups.Add(new DxfTypedValue(1005, handle));
                    continue;
                }

                foreach (KeyValuePair<int, string> text in LispEntityData.ToGroups(string.Empty, new[] { group }))
                {
                    groups.Add(new DxfTypedValue(text.Key, text.Value));
                }
            }

            FlushApplication(change, current, groups);
        }

        /// <summary>
        /// Normalises an XDATA group 1005 handle string as AutoCAD 2021 does: empty, zero or non-hex strings become the null
        /// handle <c>"0"</c>, while non-zero hex handles must match an existing object in the drawing.
        /// </summary>
        private static bool TryNormalizeXdataHandle(CadDocument document, string raw, out string normalized)
        {
            string trimmed = (raw ?? string.Empty).Trim();

            if (
                trimmed.Length == 0
                || !ulong.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong value)
                || value == 0
            )
            {
                normalized = "0";
                return true;
            }

            string canonical = value.ToString("X", CultureInfo.InvariantCulture);

            if (FindItem(document, canonical) == null)
            {
                normalized = null;
                return false;
            }

            normalized = canonical;
            return true;
        }

        /// <summary>Adds an application's groups to the ones to write, opened by its name, where it has any.</summary>
        private static void FlushApplication(XdataChange change, string name, List<DxfTypedValue> groups)
        {
            if (groups.Count == 0)
            {
                return;
            }

            change.Written.Add(new DxfTypedValue(1001, name));
            change.Written.AddRange(groups);
        }

        /// <summary>Whether a serialized list of extended-data groups exceeds AutoCAD's 16 383-byte limit, writing AutoCAD's message when it does.</summary>
        private static bool XdataExceedsLimit(LispInterpreter lisp, IReadOnlyList<DxfTypedValue> groups)
        {
            if (XdataSize(groups) <= XdataLimit)
            {
                return false;
            }

            lisp.Write("Too much extended object data - ignored");
            return true;
        }

        /// <summary>The extended-data groups that result from merging <paramref name="change"/> onto <paramref name="item"/>'s existing extended data.</summary>
        private static List<DxfTypedValue> MergedXdata(DxfFile file, DxfItem item, XdataChange change)
        {
            var groups = new List<DxfTypedValue>(change.Written);
            bool keeping = false;

            foreach (DxfTypedValue group in file.XDataOf(item))
            {
                if (group.TypeCode == 1001)
                {
                    keeping = !change.Named.Contains(group.Value.Trim());
                }

                if (keeping)
                {
                    groups.Add(group);
                }
            }

            return groups;
        }

        /// <summary>
        /// Writes the extended data of a change into a record: the applications the change names lose their old data, then the
        /// groups of the change come first and the data of the other applications after them, in the order they had (probe x2:
        /// the application written last is the first <c>entget</c> gives).
        /// </summary>
        private static void WriteXdata(DxfFile file, DxfItem item, XdataChange change) =>
            file.SetXData(item, MergedXdata(file, item, change));

        #endregion
    }
}
