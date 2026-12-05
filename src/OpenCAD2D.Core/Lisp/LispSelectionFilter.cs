using System;
using System.Collections.Generic;
using GeometryHelper;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The filter list of <c>ssget</c>: groups an object has to have, each <c>(code . value)</c> equal to a group of the object
    /// as AutoCAD's list gives it (<see cref="LispEntityData"/>), joined by AND, with the operators of group -4: <c>&lt;AND</c>
    /// to <c>AND&gt;</c>, <c>&lt;OR</c>, <c>&lt;XOR</c>, <c>&lt;NOT</c> around groups, and a relation for the group that
    /// follows it: <c>=</c>, <c>/=</c>, <c>!=</c>, <c>&lt;&gt;</c>, <c>&lt;</c>, <c>&lt;=</c>, <c>&gt;</c>, <c>&gt;=</c>,
    /// <c>*</c> (always), <c>&amp;</c> (some bit of the value set) and <c>&amp;=</c> (every bit of it set); for a point one of
    /// them for each coordinate, <c>"&gt;,&gt;,*"</c>. The relations are for numbers and points: before a group whose value is
    /// a string, <c>*</c> and <c>=</c> too, no object passes. A string is a pattern as <c>wcmatch</c> takes it, case ignored
    /// for the names (group 0, 2, 6, 7, 8 and 410, and 3 of a DIMENSION, LEADER or TOLERANCE, its style; the prompt 3 of an
    /// ATTDEF and the text 3 of an MTEXT keep their case); a number is equal within the point tolerance. A group an object lacks is its
    /// default (colour 256, linetype BYLAYER, lineweight -1, thickness 0): the groups AutoCAD's list always has are there.
    /// </summary>
    internal sealed class LispSelectionFilter
    {
        private readonly List<KeyValuePair<int, object>> _items;
        private readonly Tolerance _tolerance;

        private LispSelectionFilter(List<KeyValuePair<int, object>> items, Tolerance tolerance)
        {
            _items = items;
            _tolerance = tolerance;
            OnlyType = items.TrueForAll(i => i.Key == 0 || i.Key == -4);
        }

        /// <summary>Whether the filter looks at the type of an object alone, so that its groups need not be read.</summary>
        internal bool OnlyType { get; }

        /// <summary>
        /// Reads a filter list for <c>ssget</c>: throws AutoCAD's filter errors when the list is not a proper list of valid
        /// DXF group pairs (<c>bad point argument</c>, <c>bad SSGET list</c>, <c>bad SSGET list value</c> or
        /// <c>bad argument type: consp</c>); returns false (yielding nil) only when <c>-4</c> logical grouping is invalid.
        /// </summary>
        internal static bool TryParseForSsget(object list, Tolerance tolerance, out LispSelectionFilter filter)
        {
            filter = null;

            if (list == null)
            {
                filter = new LispSelectionFilter(new List<KeyValuePair<int, object>>(), tolerance);
                return true;
            }

            if (!LispEntityData.TryRead(list, out List<KeyValuePair<int, object>> items))
            {
                ThrowFilterError(list);
            }

            if (!IsValid(items))
            {
                return false;
            }

            filter = new LispSelectionFilter(items, tolerance);
            return true;
        }

        private static void ThrowFilterError(object list)
        {
            if (!(list is LispCons))
            {
                throw new LispException("bad point argument");
            }

            object cell = list;

            while (cell is LispCons item)
            {
                if (item.Car == null)
                {
                    throw new LispException("bad SSGET list");
                }

                if (!(item.Car is LispCons group))
                {
                    throw new LispException("bad point argument");
                }

                if (!(group.Car is int))
                {
                    throw new LispException("bad SSGET list");
                }

                cell = item.Cdr;
            }

            if (cell != null)
            {
                throw LispInterpreter.TypeError("consp", cell);
            }

            throw new LispException("bad SSGET list value");
        }

        /// <summary>Reads a filter list; false for a list that is no list of groups. Nil is a filter that takes every object.</summary>
        internal static bool TryParse(object list, Tolerance tolerance, out LispSelectionFilter filter)
        {
            filter = null;

            if (list == null)
            {
                filter = new LispSelectionFilter(new List<KeyValuePair<int, object>>(), tolerance);
                return true;
            }

            if (!LispEntityData.TryRead(list, out List<KeyValuePair<int, object>> items) || !IsValid(items))
            {
                return false;
            }

            filter = new LispSelectionFilter(items, tolerance);
            return true;
        }

        private static bool IsValid(IReadOnlyList<KeyValuePair<int, object>> items)
        {
            int at = 0;

            while (at < items.Count)
            {
                if (!ValidateOne(items, ref at))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ValidateOne(IReadOnlyList<KeyValuePair<int, object>> items, ref int at)
        {
            KeyValuePair<int, object> item = items[at++];

            if (item.Key != -4)
            {
                return true;
            }

            if (!(item.Value is string text))
            {
                return false;
            }

            string op = text.Trim().ToUpperInvariant();

            switch (op)
            {
                case "<AND":
                case "<OR":
                case "<XOR":
                case "<NOT":
                    string closer = op.Substring(1) + ">";
                    int count = 0;

                    while (at < items.Count && !IsCloser(items[at], closer))
                    {
                        if (!ValidateOne(items, ref at))
                        {
                            return false;
                        }

                        count++;
                    }

                    if (at >= items.Count)
                    {
                        return false;
                    }

                    at++;
                    return op == "<NOT" ? count == 1
                        : op == "<XOR" ? count == 2
                        : count >= 1;
                case "AND>":
                case "OR>":
                case "XOR>":
                case "NOT>":
                    return false;
                default:
                    if (!IsValidRelation(op) || at >= items.Count || items[at].Key == -4)
                    {
                        return false;
                    }

                    at++;
                    return true;
            }
        }

        private static bool IsValidRelation(string op)
        {
            if (op.Length == 0)
            {
                return false;
            }

            foreach (string part in op.Split(','))
            {
                switch (part.Trim())
                {
                    case "*":
                    case "=":
                    case "/=":
                    case "!=":
                    case "<>":
                    case "<":
                    case "<=":
                    case ">":
                    case ">=":
                    case "&":
                    case "&=":
                        break;
                    default:
                        return false;
                }
            }

            return true;
        }

        /// <summary>Whether an object passes the filter.</summary>
        /// <param name="groups">The groups of the object, <c>(0 . type)</c> first, then AutoCAD's list.</param>
        /// <param name="applications">The applications that have extended data on the object.</param>
        internal bool Accepts(IReadOnlyList<KeyValuePair<int, object>> groups, IReadOnlyCollection<string> applications)
        {
            int at = 0;
            bool all = true;

            while (at < _items.Count)
            {
                all &= One(ref at, groups, applications);
            }

            return all;
        }

        private bool One(
            ref int at,
            IReadOnlyList<KeyValuePair<int, object>> groups,
            IReadOnlyCollection<string> applications
        )
        {
            KeyValuePair<int, object> item = _items[at++];

            if (item.Key != -4 || !(item.Value is string text))
            {
                return Compare(item, "=", false, groups, applications);
            }

            string op = text.Trim().ToUpperInvariant();

            switch (op)
            {
                case "<AND":
                case "<OR":
                case "<XOR":
                case "<NOT":
                    string closer = op.Substring(1) + ">";
                    bool value = op == "<AND" || op == "<NOT";

                    while (at < _items.Count && !IsCloser(_items[at], closer))
                    {
                        bool next = One(ref at, groups, applications);
                        value =
                            op == "<OR" ? value || next
                            : op == "<XOR" ? value ^ next
                            : value && next;
                    }

                    if (at < _items.Count)
                    {
                        at++;
                    }

                    return op == "<NOT" ? !value : value;
                case "AND>":
                case "OR>":
                case "XOR>":
                case "NOT>":
                    return true;
                default:
                    return at < _items.Count && Compare(_items[at++], op, true, groups, applications);
            }
        }

        private static bool IsCloser(KeyValuePair<int, object> item, string closer) =>
            item.Key == -4
            && item.Value is string text
            && string.Equals(text.Trim(), closer, StringComparison.OrdinalIgnoreCase);

        private bool Compare(
            KeyValuePair<int, object> wanted,
            string op,
            bool relational,
            IReadOnlyList<KeyValuePair<int, object>> groups,
            IReadOnlyCollection<string> applications
        )
        {
            int code = wanted.Key;

            if (code == -3)
            {
                return HasApplications(wanted.Value, applications);
            }

            // A relation of group -4 is for numbers and points: before a string, even "=" or "*", no object passes (AutoCAD 2021,
            // accoreconsole, review V6 probes p2 and p6: ((0 . "TEXT") (-4 . "/=") (1 . "xyz")) selects nothing, and so does
            // ((-4 . "!=") (0 . "LINE"))).
            if (relational && wanted.Value is string)
            {
                return false;
            }

            string type = groups.Count > 0 && groups[0].Key == 0 ? groups[0].Value as string : null;

            bool any = false;
            bool seen = false;

            foreach (KeyValuePair<int, object> group in groups)
            {
                if (group.Key == code)
                {
                    seen = true;
                    any |= Holds(group.Value, wanted.Value, op, relational, code, type);
                }
            }

            if (!seen)
            {
                object fallback = Default(code);

                if (fallback == null)
                {
                    return false;
                }

                any = Holds(fallback, wanted.Value, op, relational, code, type);
            }

            return any;
        }

        private static object Default(int code)
        {
            switch (code)
            {
                case 62:
                    return 256;
                case 6:
                    return "BYLAYER";
                case 370:
                    return -1;
                case 39:
                    return 0.0;
                case 48:
                    return 1.0;
                case 60:
                    return 0;
                default:
                    return null;
            }
        }

        private static bool HasApplications(object wanted, IReadOnlyCollection<string> applications)
        {
            object cell = wanted;
            bool any = false;

            while (cell is LispCons item)
            {
                string name = item.Car is LispCons sub && sub.Car is string subName ? subName : item.Car as string;

                if (name != null)
                {
                    any = true;
                    bool found = false;

                    foreach (string application in applications)
                    {
                        found |= LispInterpreter.WildcardMatch(application.ToUpperInvariant(), name.ToUpperInvariant());
                    }

                    if (!found)
                    {
                        return false;
                    }
                }

                cell = item.Cdr;
            }

            return any;
        }

        // The groups whose text is a name, matched with the case ignored. Group 3 is one for the style of a DIMENSION, but for an
        // ATTDEF it is the prompt and for an MTEXT the text past 250 characters, which keep their case (AutoCAD 2021, review V6
        // probe p6: an ATTDEF prompted "Room Name" is taken by (3 . "Room*") and not by (3 . "room*")).
        private static bool IsName(int code, string type) =>
            code == 0
            || code == 2
            || (code == 3 && type != "ATTDEF" && type != "MTEXT")
            || code == 6
            || code == 7
            || code == 8
            || code == 410;

        /// <summary>Whether a group's value stands in a relation to the value of the filter.</summary>
        private bool Holds(object have, object want, string op, bool relational, int code, string type)
        {
            if (op == "*")
            {
                return true;
            }

            switch (want)
            {
                case string pattern:
                    if (!(have is string text))
                    {
                        return false;
                    }

                    if (op == "=")
                    {
                        // A text's words (group 1) match as written as well as a pattern, the case kept: AutoCAD 2021's
                        // (ssget "X" '((1 . "ROOM #1"))) takes the text ROOM #1 and the text ROOM 51.
                        if (code == 1 && string.Equals(text, pattern, StringComparison.Ordinal))
                        {
                            return true;
                        }

                        return IsName(code, type)
                            ? LispInterpreter.WildcardMatch(text.ToUpperInvariant(), pattern.ToUpperInvariant())
                            : LispInterpreter.WildcardMatch(text, pattern);
                    }

                    int order = string.Compare(text, pattern, StringComparison.OrdinalIgnoreCase);
                    return Order(order, op);
                case int whole when have is int found:
                    return op == "&" ? (found & whole) != 0
                        : op == "&=" ? (found & whole) == whole
                        : Order(found.CompareTo(whole), op);
                case int _:
                case double _:
                    if (!(have is int || have is double))
                    {
                        return false;
                    }

                    double haveNumber = Convert.ToDouble(have, System.Globalization.CultureInfo.InvariantCulture);
                    double wantNumber = Convert.ToDouble(want, System.Globalization.CultureInfo.InvariantCulture);
                    return Number(haveNumber, wantNumber, op);
                case double[] point:
                    if (!(have is double[] at))
                    {
                        return false;
                    }

                    string[] each = op.Split(',');
                    int dims = Math.Max(point.Length, at.Length);

                    for (int i = 0; i < dims; i++)
                    {
                        // A -4 relation on a point applies per comma-separated coordinate, defaulting omitted trailing
                        // coordinates to "*" so a single operator ("/=", "=", ">") compares X only (AutoCAD 2021).
                        // A plain point filter (relational == false) requires every coordinate to match.
                        string relation =
                            !relational ? "="
                            : i < each.Length ? each[i].Trim()
                            : "*";

                        if (!Number(i < at.Length ? at[i] : 0.0, i < point.Length ? point[i] : 0.0, relation))
                        {
                            return false;
                        }
                    }

                    return true;
                case LispEntityName name:
                    if (!(have is LispEntityName other))
                    {
                        return false;
                    }

                    bool same = string.Equals(other.Handle, name.Handle, StringComparison.OrdinalIgnoreCase);
                    return op == "=" ? same : (op == "/=" || op == "!=" || op == "<>") && !same;
                default:
                    return false;
            }
        }

        private static bool Order(int order, string op)
        {
            switch (op)
            {
                case "=":
                    return order == 0;
                case "/=":
                case "!=":
                case "<>":
                    return order != 0;
                case "<":
                    return order < 0;
                case "<=":
                    return order <= 0;
                case ">":
                    return order > 0;
                case ">=":
                    return order >= 0;
                default:
                    return false;
            }
        }

        /// <summary>A number in a relation to another, equal within the point tolerance.</summary>
        private bool Number(double have, double want, string op)
        {
            double least = _tolerance.EqualPoint;

            switch (op)
            {
                case "*":
                    return true;
                case "=":
                    return Math.Abs(have - want) <= least;
                case "/=":
                case "!=":
                case "<>":
                    return Math.Abs(have - want) > least;
                case "<":
                    return have < want - least;
                case "<=":
                    return have <= want + least;
                case ">":
                    return have > want + least;
                case ">=":
                    return have >= want - least;
                default:
                    return false;
            }
        }
    }
}
