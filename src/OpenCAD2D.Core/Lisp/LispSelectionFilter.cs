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
        private readonly Node _root;

        private LispSelectionFilter(List<KeyValuePair<int, object>> items, Tolerance tolerance)
        {
            OnlyType = items.TrueForAll(i => i.Key == 0 || i.Key == -4);

            bool needsExtendedData = false;
            bool needsMTextMetrics = false;
            var named = new List<int>();

            for (int i = 0; i < items.Count; i++)
            {
                int code = items[i].Key;

                if (code == -3)
                {
                    needsExtendedData = true;
                }
                else if (code == 42 || code == 43)
                {
                    needsMTextMetrics = true;
                }

                if (code != -3 && code != -4 && !named.Contains(code))
                {
                    named.Add(code);
                }
            }

            named.Sort();
            NamedCodes = named.ToArray();

            NeedsExtendedData = needsExtendedData;
            NeedsMTextMetrics = needsMTextMetrics;
            _root = BuildRoot(items, tolerance);
        }

        /// <summary>Whether the filter looks at the type of an object alone, so that its groups need not be read.</summary>
        internal bool OnlyType { get; }

        /// <summary>The codes of the groups the filter names, each once, in order; not the <c>-3</c> of extended data or the <c>-4</c> of an operator.</summary>
        internal int[] NamedCodes { get; }

        /// <summary>
        /// The codes whose groups an <c>entget</c> list holds as the record does, with none made, moved or changed by the listing: the
        /// groups of how an object is drawn, 6, 39, 48, 60, 62, 284, 347, 370, 420, 430 and 440. A filter that names no others (and the
        /// type, and the layer where it is known) is judged on these groups read alone, with the same answer as on the whole list.
        /// </summary>
        private static readonly int[] RecordCodes = { 6, 39, 48, 60, 62, 284, 347, 370, 420, 430, 440 };

        /// <summary>
        /// Whether the filter can be judged on the groups it names read from the record (<see cref="NamedCodes"/>), without the whole
        /// list <c>entget</c> gives: it names the type, the codes of <see cref="RecordCodes"/> and, where the layer is known
        /// (<paramref name="layerKnown"/>), the layer.
        /// </summary>
        internal bool CanReadNamedOnly(bool layerKnown)
        {
            foreach (int code in NamedCodes)
            {
                if (code != 0 && !(code == 8 && layerKnown) && Array.IndexOf(RecordCodes, code) < 0)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Whether the filter contains any <c>-3</c> extended-data clause.</summary>
        internal bool NeedsExtendedData { get; }

        /// <summary>Whether the filter inspects MTEXT measured extent codes (42 or 43).</summary>
        internal bool NeedsMTextMetrics { get; }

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

        /// <summary>
        /// Evaluates the filter using only the entity's DXF type (code 0) and layer (code 8, when known) under 3-valued logic:
        /// returns <c>true</c> if guaranteed to match, <c>false</c> if guaranteed to fail, or <c>null</c> when full DXF groups
        /// must be read.
        /// </summary>
        internal bool? PreAccepts(string type, string layer) => _root == null ? true : _root.PreEval(type, layer);

        /// <summary>Whether an object passes the filter.</summary>
        /// <param name="groups">The groups of the object, <c>(0 . type)</c> first, then AutoCAD's list.</param>
        /// <param name="applications">The applications that have extended data on the object.</param>
        internal bool Accepts(
            IReadOnlyList<KeyValuePair<int, object>> groups,
            IReadOnlyCollection<string> applications
        ) => _root == null || _root.Eval(groups, applications);

        private static Node BuildRoot(IReadOnlyList<KeyValuePair<int, object>> items, Tolerance tolerance)
        {
            if (items.Count == 0)
            {
                return null;
            }

            int at = 0;
            var children = new List<Node>();

            while (at < items.Count)
            {
                Node node = BuildOne(items, ref at, tolerance);

                if (node != null)
                {
                    children.Add(node);
                }
            }

            return children.Count == 0 ? null
                : children.Count == 1 ? children[0]
                : new GroupNode(GroupKind.And, children.ToArray());
        }

        private static Node BuildOne(IReadOnlyList<KeyValuePair<int, object>> items, ref int at, Tolerance tolerance)
        {
            KeyValuePair<int, object> item = items[at++];

            if (item.Key != -4 || !(item.Value is string text))
            {
                return new LeafNode(item.Key, item.Value, "=", false, tolerance);
            }

            string op = text.Trim().ToUpperInvariant();

            switch (op)
            {
                case "<AND":
                case "<OR":
                case "<XOR":
                case "<NOT":
                    string closer = op.Substring(1) + ">";
                    var children = new List<Node>();

                    while (at < items.Count && !IsCloser(items[at], closer))
                    {
                        Node child = BuildOne(items, ref at, tolerance);

                        if (child != null)
                        {
                            children.Add(child);
                        }
                    }

                    if (at < items.Count)
                    {
                        at++;
                    }

                    GroupKind kind =
                        op == "<OR" ? GroupKind.Or
                        : op == "<XOR" ? GroupKind.Xor
                        : op == "<NOT" ? GroupKind.Not
                        : GroupKind.And;
                    return new GroupNode(kind, children.ToArray());
                case "AND>":
                case "OR>":
                case "XOR>":
                case "NOT>":
                    return null;
                default:
                    if (at >= items.Count)
                    {
                        return LeafNode.Never;
                    }

                    KeyValuePair<int, object> target = items[at++];
                    return new LeafNode(target.Key, target.Value, op, true, tolerance);
            }
        }

        private static bool IsCloser(KeyValuePair<int, object> item, string closer) =>
            item.Key == -4
            && item.Value is string text
            && string.Equals(text.Trim(), closer, StringComparison.OrdinalIgnoreCase);

        private enum GroupKind
        {
            And,
            Or,
            Xor,
            Not,
        }

        private abstract class Node
        {
            internal abstract bool? PreEval(string type, string layer);

            internal abstract bool Eval(
                IReadOnlyList<KeyValuePair<int, object>> groups,
                IReadOnlyCollection<string> applications
            );
        }

        private sealed class GroupNode : Node
        {
            private readonly GroupKind _kind;
            private readonly Node[] _children;

            internal GroupNode(GroupKind kind, Node[] children)
            {
                _kind = kind;
                _children = children;
            }

            internal override bool? PreEval(string type, string layer)
            {
                switch (_kind)
                {
                    case GroupKind.And:
                    {
                        bool anyUnknown = false;

                        for (int i = 0; i < _children.Length; i++)
                        {
                            bool? child = _children[i].PreEval(type, layer);

                            if (child == false)
                            {
                                return false;
                            }

                            if (!child.HasValue)
                            {
                                anyUnknown = true;
                            }
                        }

                        return anyUnknown ? (bool?)null : true;
                    }
                    case GroupKind.Or:
                    {
                        bool anyUnknown = false;

                        for (int i = 0; i < _children.Length; i++)
                        {
                            bool? child = _children[i].PreEval(type, layer);

                            if (child == true)
                            {
                                return true;
                            }

                            if (!child.HasValue)
                            {
                                anyUnknown = true;
                            }
                        }

                        return anyUnknown ? (bool?)null : false;
                    }
                    case GroupKind.Not:
                    {
                        bool anyUnknown = false;

                        for (int i = 0; i < _children.Length; i++)
                        {
                            bool? child = _children[i].PreEval(type, layer);

                            if (child == false)
                            {
                                return true;
                            }

                            if (!child.HasValue)
                            {
                                anyUnknown = true;
                            }
                        }

                        return anyUnknown ? (bool?)null : false;
                    }
                    default: // Xor
                    {
                        bool value = false;

                        for (int i = 0; i < _children.Length; i++)
                        {
                            bool? child = _children[i].PreEval(type, layer);

                            if (!child.HasValue)
                            {
                                return null;
                            }

                            value ^= child.Value;
                        }

                        return value;
                    }
                }
            }

            internal override bool Eval(
                IReadOnlyList<KeyValuePair<int, object>> groups,
                IReadOnlyCollection<string> applications
            )
            {
                switch (_kind)
                {
                    case GroupKind.And:
                        for (int i = 0; i < _children.Length; i++)
                        {
                            if (!_children[i].Eval(groups, applications))
                            {
                                return false;
                            }
                        }

                        return true;
                    case GroupKind.Or:
                        for (int i = 0; i < _children.Length; i++)
                        {
                            if (_children[i].Eval(groups, applications))
                            {
                                return true;
                            }
                        }

                        return false;
                    case GroupKind.Not:
                        for (int i = 0; i < _children.Length; i++)
                        {
                            if (!_children[i].Eval(groups, applications))
                            {
                                return true;
                            }
                        }

                        return false;
                    default: // Xor
                        bool value = false;

                        for (int i = 0; i < _children.Length; i++)
                        {
                            value ^= _children[i].Eval(groups, applications);
                        }

                        return value;
                }
            }
        }

        private sealed class LeafNode : Node
        {
            internal static readonly LeafNode Never = new LeafNode(0, string.Empty, "=", true, Tolerance.Default);

            private readonly int _code;
            private readonly object _want;
            private readonly string _op;
            private readonly string[] _opParts;
            private readonly bool _relational;
            private readonly bool _alwaysFalse;
            private readonly string _upperWant;
            private readonly string[] _appPatterns;

            internal LeafNode(int code, object want, string op, bool relational, Tolerance tolerance)
            {
                _code = code;
                _want = want;
                _op = op;
                _relational = relational;
                _alwaysFalse = code != -3 && relational && want is string;

                if (want is string text)
                {
                    _upperWant = text.ToUpperInvariant();
                }

                if (want is double[])
                {
                    string[] parts = op.Split(',');

                    for (int i = 0; i < parts.Length; i++)
                    {
                        parts[i] = parts[i].Trim();
                    }

                    _opParts = parts;
                }
                else if (relational && (want is int || want is double) && op.IndexOf(',') >= 0)
                {
                    // AutoCAD 2021: a comma-separated -4 relation on a scalar number applies the first operator when
                    // every trailing slot is "*" (e.g. ">,*", "*,*", ">,*,*"), and matches nothing otherwise.
                    string[] parts = op.Split(',');
                    bool trailingWildcards = true;

                    for (int i = 1; i < parts.Length; i++)
                    {
                        if (parts[i].Trim() != "*")
                        {
                            trailingWildcards = false;
                            break;
                        }
                    }

                    if (trailingWildcards)
                    {
                        _op = parts[0].Trim();
                    }
                    else
                    {
                        _alwaysFalse = true;
                    }
                }

                if (code == -3)
                {
                    _appPatterns = ExtractAppPatterns(want);
                }
            }

            internal override bool? PreEval(string type, string layer)
            {
                if (_alwaysFalse)
                {
                    return false;
                }

                if (_code == 0)
                {
                    return type != null && Holds(type, type);
                }

                if (_code == 8)
                {
                    return layer == null ? (bool?)null : Holds(layer, type);
                }

                return null;
            }

            internal override bool Eval(
                IReadOnlyList<KeyValuePair<int, object>> groups,
                IReadOnlyCollection<string> applications
            )
            {
                if (_code == -3)
                {
                    return HasApplications(_appPatterns, applications);
                }

                // A relation of group -4 is for numbers and points: before a string, even "=" or "*", no object passes (AutoCAD 2021,
                // accoreconsole, review V6 probes p2 and p6: ((0 . "TEXT") (-4 . "/=") (1 . "xyz")) selects nothing, and so does
                // ((-4 . "!=") (0 . "LINE"))).
                if (_alwaysFalse)
                {
                    return false;
                }

                string type = groups.Count > 0 && groups[0].Key == 0 ? groups[0].Value as string : null;
                bool seen = false;

                for (int i = 0; i < groups.Count; i++)
                {
                    KeyValuePair<int, object> group = groups[i];

                    if (group.Key == _code)
                    {
                        seen = true;

                        if (Holds(group.Value, type))
                        {
                            return true;
                        }
                    }
                }

                if (!seen)
                {
                    object fallback = Default(_code);
                    return fallback != null && Holds(fallback, type);
                }

                return false;
            }

            private bool Holds(object have, string type)
            {
                if (_op == "*")
                {
                    return true;
                }

                switch (_want)
                {
                    case string pattern:
                        if (!(have is string text))
                        {
                            return false;
                        }

                        if (_op == "=")
                        {
                            // A text's words (group 1) match as written as well as a pattern, the case kept: AutoCAD 2021's
                            // (ssget "X" '((1 . "ROOM #1"))) takes the text ROOM #1 and the text ROOM 51.
                            if (_code == 1 && string.Equals(text, pattern, StringComparison.Ordinal))
                            {
                                return true;
                            }

                            return IsName(_code, type)
                                ? LispInterpreter.WildcardMatch(text.ToUpperInvariant(), _upperWant)
                                : LispInterpreter.WildcardMatch(text, pattern);
                        }

                        int order = string.Compare(text, pattern, StringComparison.OrdinalIgnoreCase);
                        return Order(order, _op);
                    case int whole when have is int found:
                        return _op == "&" ? (found & whole) != 0
                            : _op == "&=" ? (found & whole) == whole
                            : Order(found.CompareTo(whole), _op);
                    case int _:
                    case double _:
                        if (!(have is int || have is double))
                        {
                            return false;
                        }

                        double haveNumber = Convert.ToDouble(have, System.Globalization.CultureInfo.InvariantCulture);
                        double wantNumber = Convert.ToDouble(_want, System.Globalization.CultureInfo.InvariantCulture);
                        return Number(haveNumber, wantNumber, _op);
                    case double[] point:
                        if (!(have is double[] at))
                        {
                            return false;
                        }

                        int dims = Math.Max(point.Length, at.Length);

                        for (int i = 0; i < dims; i++)
                        {
                            // A -4 relation on a point applies per comma-separated coordinate, defaulting omitted trailing
                            // coordinates to "*" so a single operator ("/=", "=", ">") compares X only (AutoCAD 2021).
                            // A plain point filter (relational == false) requires every coordinate to match.
                            string relation =
                                !_relational ? "="
                                : i < _opParts.Length ? _opParts[i]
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
                        return _op == "=" ? same : (_op == "/=" || _op == "!=" || _op == "<>") && !same;
                    default:
                        return false;
                }
            }
        }

        private static string[] ExtractAppPatterns(object wanted)
        {
            var patterns = new List<string>();
            object cell = wanted;

            while (cell is LispCons item)
            {
                string name = item.Car is LispCons sub && sub.Car is string subName ? subName : item.Car as string;

                if (name != null)
                {
                    patterns.Add(name.ToUpperInvariant());
                }

                cell = item.Cdr;
            }

            return patterns.ToArray();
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

        private static bool HasApplications(string[] patterns, IReadOnlyCollection<string> applications)
        {
            if (patterns == null || patterns.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < patterns.Length; i++)
            {
                string pattern = patterns[i];
                bool found = false;

                foreach (string application in applications)
                {
                    if (LispInterpreter.WildcardMatch(application.ToUpperInvariant(), pattern))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    return false;
                }
            }

            return true;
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

        // AutoCAD 2021 ssget numeric comparison (measured in accoreconsole): "=" / "/=" use a relative tolerance of 1e-10
        // with an absolute floor of 1e-12 near zero, while "<", "<=", ">" and ">=" compare strictly.
        private const double FilterAbsoluteTolerance = 1e-12;
        private const double FilterRelativeTolerance = 1e-10;

        private static bool NearlyEqual(double have, double want)
        {
            double scale = Math.Max(Math.Abs(have), Math.Abs(want));
            double limit = Math.Max(FilterAbsoluteTolerance, FilterRelativeTolerance * scale);
            return Math.Abs(have - want) < limit;
        }

        /// <summary>A number in a relation to another, matching AutoCAD 2021's <c>ssget</c> filter comparison.</summary>
        private static bool Number(double have, double want, string op)
        {
            switch (op)
            {
                case "*":
                    return true;
                case "=":
                    return NearlyEqual(have, want);
                case "/=":
                case "!=":
                case "<>":
                    return !NearlyEqual(have, want);
                case "<":
                    return have < want;
                case "<=":
                    return have <= want;
                case ">":
                    return have > want;
                case ">=":
                    return have >= want;
                default:
                    return false;
            }
        }
    }
}
