using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>ssget</c> with its modes and filters, and <c>sslength</c>, <c>ssname</c>, <c>ssadd</c>, <c>ssdel</c> and
    /// <c>ssmemb</c>. A selection set holds the handles of its entities, in the order they were taken. Every set <c>ssget</c>
    /// gives becomes the Previous selection, which <c>(ssget "P")</c> and the <c>P</c> typed at "Select objects:" give again.
    /// </summary>
    internal static partial class LispDrawing
    {
        static partial void RegisterSelection(LispInterpreter lisp, CadCommandSession session)
        {
            DrawingState state = StateOf(lisp);

            lisp.Define("SSGET", 0, -1, a => SsGet(lisp, session, state, a));
            lisp.Define("SSX", 0, 0, a => Ssx(lisp, session));
            lisp.Define("SSLENGTH", 1, 1, a => SetOf(a[0]).Handles.Count);
            lisp.Define("SSNAME", 2, 2, a =>
            {
                LispSelectionSet set = SetOf(a[0]);
                int at = SelectionIndex(a[1]);
                return at < 0 || at >= set.Handles.Count ? null : new LispEntityName(set.Handles[at]);
            });
            lisp.Define("SSADD", 0, 2, a => SsAdd(lisp, session, state, a));
            lisp.Define("SSNAMEX", 1, 2, a => SsNameX(lisp, session, a));
            lisp.Define("SSDEL", 2, 2, a =>
            {
                LispEntityName name = NameOf(a[0]);
                LispSelectionSet set = SetOf(a[1]);

                if (!state.HasRenames)
                {
                    return set.Remove(name.Handle) ? set : null;
                }

                return lisp.OnOwner(() =>
                {
                    string held = FindInSet(set, name.Handle, state, session.Document);
                    return held != null && set.Remove(held) ? set : null;
                });
            });
            lisp.Define("SSMEMB", 2, 2, a =>
            {
                LispEntityName name = NameOf(a[0]);
                LispSelectionSet set = SetOf(a[1]);

                if (!state.HasRenames)
                {
                    return set.Contains(name.Handle) ? name : null;
                }

                return lisp.OnOwner(() => FindInSet(set, name.Handle, state, session.Document) != null ? name : null);
            });
        }

        /// <summary>The handle as held in <paramref name="set"/> that names the same entity as <paramref name="handle"/> (resolving <c>entdel</c> renames); null when absent.</summary>
        private static string FindInSet(LispSelectionSet set, string handle, DrawingState state, CadDocument document)
        {
            if (set.Contains(handle))
            {
                return handle;
            }

            string resolved = state.Resolve(handle, document);

            if (set.Contains(resolved))
            {
                return resolved;
            }

            return state.FindAliasIn(set, resolved, document);
        }

        /// <summary>The set an argument has to be: <c>bad argument type: lselsetp nil</c> for anything else (q4).</summary>
        private static LispSelectionSet SetOf(object value) =>
            value as LispSelectionSet ?? throw LispInterpreter.TypeError("lselsetp", value);

        /// <summary><c>(ssadd)</c> a new empty set, <c>(ssadd e)</c> a new set of it, <c>(ssadd e ss)</c> adds it to the set in place and gives the set; nil for non-graphic records.</summary>
        private static object SsAdd(LispInterpreter lisp, CadCommandSession session, DrawingState state, object[] a)
        {
            if (a.Length == 0)
            {
                return new LispSelectionSet(new string[0]);
            }

            LispEntityName name = NameOf(a[0]);
            LispSelectionSet set = a.Length == 2 ? SetOf(a[1]) : null;

            // Fast path: while the handle index of model/paper-space entities is warm and no entdel rename is active,
            // verify membership without an OnOwner thread hand-off or closure allocation.
            if (
                !state.HasRenames
                && session.Document.TryPeekKept(name.Handle, out DxfItem kept)
                && kept != null
                && kept.Type != "SEQEND"
            )
            {
                if (set == null)
                {
                    return new LispSelectionSet(new[] { name.Handle });
                }

                set.Add(name.Handle);
                return set;
            }

            return lisp.OnOwner(() =>
            {
                string resolved = state.Resolve(name.Handle, session.Document);

                if (!IsSelectableEntity(session.Document, state, resolved))
                {
                    return null;
                }

                if (set == null)
                {
                    return new LispSelectionSet(new[] { name.Handle });
                }

                if (!state.HasRenames)
                {
                    set.Add(name.Handle);
                    return set;
                }

                if (FindInSet(set, name.Handle, state, session.Document) == null)
                {
                    set.Add(name.Handle);
                }

                return set;
            });
        }

        /// <summary>
        /// Whether a handle names an entity <c>ssadd</c> accepts (AutoCAD 2021): a model-space or paper-space entity, a
        /// <c>VERTEX</c> or <c>ATTRIB</c> of one, or an erased space entity; not a table record, dictionary, <c>XRECORD</c>,
        /// <c>BLOCK</c>/<c>ENDBLK</c>, block-definition entity, or <c>SEQEND</c>.
        /// </summary>
        private static bool IsSelectableEntity(CadDocument document, DrawingState state, string handle)
        {
            DxfItem item = FindItem(document, handle);

            if (item != null)
            {
                if (item.Type == "SEQEND")
                {
                    return false;
                }

                if (item.Space != null)
                {
                    return item.Space.Kind != DxfSpaceKind.Block;
                }

                return item.Parent != null && item.Parent.Space != null && item.Parent.Space.Kind != DxfSpaceKind.Block;
            }

            return state.Erased.ContainsKey(handle) || document.FindKept(handle) != null;
        }

        #region ssget

        /// <summary>What <c>ssget</c> was asked: how to find the objects and which of them to keep.</summary>
        internal sealed class Request
        {
            internal string Mode { get; set; }

            internal bool Interactive { get; set; }

            internal bool Single { get; set; }

            internal bool PointOnly { get; set; }

            internal bool MissEnds { get; set; }

            internal bool Edge { get; set; }

            internal bool Locked { get; set; }

            internal GeoPoint2? Point { get; set; }

            internal GeoPoint2? Corner { get; set; }

            internal List<GeoPoint2> Points { get; set; }

            internal LispSelectionFilter Filter { get; set; }

            /// <summary>Whether the members of a group and the boundaries of a hatch come with what is found, as PICKSTYLE says.</summary>
            internal bool Groups { get; set; }

            /// <summary>The handles that came with what was found, which <c>ssnamex</c> numbers 9.</summary>
            internal HashSet<string> Added { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private static object SsGet(LispInterpreter lisp, CadCommandSession session, DrawingState state, object[] a)
        {
            Tolerance tolerance = session.Tolerance;

            if (!TryRequest(a, tolerance, out Request request))
            {
                return null;
            }

            if (request.Interactive)
            {
                // The objects selected before the routine ran are the answer, as AutoCAD 2021 takes them: nothing is asked.
                if (TakeImplied(lisp, session, request) is LispSelectionSet implied)
                {
                    return implied;
                }

                LispAsk ask = lisp.NewAsk(LispAskKind.Selection, null);
                ask.Single = request.Single;
                ask.PointOnly = request.PointOnly;
                ask.MissEnds = request.MissEnds;
                ask.Edge = request.Edge;

                if (request.Locked)
                {
                    ask.Locked = handle => OnLockedLayer(session, handle);
                }

                if (request.Filter != null)
                {
                    ask.Accepts = handle => Accepted(session, request.Filter, handle);
                }

                object answer = Ask(lisp, state, ask);

                if (answer is string keyword)
                {
                    return keyword;
                }

                return lisp.OnOwner(() =>
                    Taken(session, answer as List<string> ?? new List<string>(), session.PreviousHow)
                );
            }

            return lisp.OnOwner(() =>
            {
                request.Groups = (session.Document.PickStyle & 3) != 0;
                List<string> found = Find(session, request);
                return Taken(session, found, HowTaken(session, request, found));
            });
        }

        /// <summary>
        /// The pick-first selection as an <c>ssget</c> that asks takes it (AutoCAD 2021, console, probes of the pickfirstc1 task), while
        /// PICKFIRST is not 0: the objects that pass the filter are the set, "N found" is written (not for <c>":S"</c>) with "N was on
        /// a locked layer." for those <c>":L"</c> leaves out, the set becomes the Previous selection, and the selection of the document
        /// is cleared, filter or no. Where no object is left the user is asked, after the "0 found".
        /// </summary>
        /// <returns>The set; null where nothing is selected, PICKFIRST is 0, or no object is left, and the user is to be asked.</returns>
        private static object TakeImplied(LispInterpreter lisp, CadCommandSession session, Request request)
        {
            var taken = new List<string>();

            bool any = (bool)
                lisp.OnOwner(() =>
                {
                    Func<string, bool> accepts =
                        request.Filter == null ? (Func<string, bool>)null : h => Accepted(session, request.Filter, h);
                    Func<string, bool> locked = request.Locked
                        ? h => OnLockedLayer(session, h)
                        : (Func<string, bool>)null;
                    List<string> found = TakeImplied(session, accepts, locked, request.Single);
                    taken.AddRange(found ?? new List<string>());
                    return found != null;
                });

            if (!any)
            {
                return null;
            }

            if (taken.Count == 0)
            {
                return null;
            }

            // ssnamex numbers what was selected before 6, and so does Previous after it (AutoCAD 2021, c52).
            Dictionary<string, CadSelectionHow> given = GivenHow(taken);
            lisp.OnOwner(() =>
            {
                session.RememberSelection(taken, given);
                return true;
            });
            return new LispSelectionSet(taken) { How = given };
        }

        /// <summary>
        /// Takes the pick-first selection as a question for objects does while PICKFIRST is not 0: those <paramref name="accepts"/>
        /// takes and <paramref name="locked"/> does not leave out, "N found" written (not for one object or window,
        /// <paramref name="single"/>), the selection cleared and the set remembered as Previous. Owner thread only.
        /// </summary>
        /// <returns>The objects, none where the filter or the locked layers left none; null where nothing was selected.</returns>
        internal static List<string> TakeImplied(
            CadCommandSession session,
            Func<string, bool> accepts,
            Func<string, bool> locked,
            bool single
        )
        {
            if (session.Document.PickFirst == 0)
            {
                return null;
            }

            List<string> selected = PickFirstHandles(session);

            if (selected.Count == 0)
            {
                return null;
            }

            var taken = new List<string>();
            int left = 0;

            foreach (string handle in selected)
            {
                if (accepts != null && !accepts(handle))
                {
                    continue;
                }

                if (locked != null && locked(handle))
                {
                    left++;
                }
                else
                {
                    taken.Add(handle);
                }
            }

            session.Document.Selection.Clear();
            session.RememberSelection(taken);

            var said = new List<string>();

            if (!single)
            {
                said.Add((taken.Count + left).ToString(CultureInfo.InvariantCulture) + " found");
            }

            if (left > 0)
            {
                said.Add(
                    left.ToString(CultureInfo.InvariantCulture) + (left == 1 ? " was" : " were") + " on a locked layer."
                );
            }

            session.WriteLispLines(said);
            return taken;
        }

        private static Dictionary<string, CadSelectionHow> GivenHow(IEnumerable<string> handles) =>
            handles.ToDictionary(h => h, _ => CadSelectionHow.Given, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// How the objects a program's <c>ssget</c> found were taken, for <c>ssnamex</c>: the corners of a window or crossing
        /// (<see cref="CadSelectionHow.Box"/>), of a polygon (the other way round from the last), the places a fence crosses
        /// each object, or the point of a pick, all in the world as AutoCAD 2021 lists them: under a UCS turned 90 degrees the
        /// pick (0,-5) is (5,0). The Previous set is as it was taken.
        /// </summary>
        internal static Dictionary<string, CadSelectionHow> HowTaken(
            CadCommandSession session,
            Request request,
            List<string> handles
        )
        {
            CadSelectionHow how = null;
            Func<string, CadSelectionHow> each = null;

            switch (request.Mode)
            {
                case "PICK":
                    how = CadSelectionHow.Pick(session.Ucs.ToWorld(request.Point.Value));
                    break;
                case "W":
                case "C":
                    GeoPoint2 a = session.Ucs.ToWorld(request.Point.Value);
                    GeoPoint2 b = session.Ucs.ToWorld(request.Corner.Value);
                    how = CadSelectionHow.Box(
                        Math.Min(a.X, b.X),
                        Math.Min(a.Y, b.Y),
                        Math.Max(a.X, b.X),
                        Math.Max(a.Y, b.Y),
                        request.Mode == "C",
                        session.CornerView
                    );
                    break;
                case "WP":
                case "CP":
                    how = CadSelectionHow.Polygon(InWorld(session, request.Points), request.Mode == "CP");
                    break;
                case "F":
                    List<GeoPoint2> fence = InWorld(session, request.Points);
                    PickIndex index = session.Document.GetPickIndex(session.Document.WorkingSpace);
                    each = handle => new CadSelectionHow(4, index.FenceCrossings(handle, fence));
                    break;
                case "P":
                    return session.PreviousHow;
                case "I":
                    return GivenHow(handles);
                default:
                    break;
            }

            if (how == null && each == null && request.Added.Count == 0)
            {
                return null;
            }

            var record = new Dictionary<string, CadSelectionHow>(handles.Count, StringComparer.OrdinalIgnoreCase);
            var with = new CadSelectionHow(9, Array.Empty<GeoPoint2>());

            foreach (string handle in handles)
            {
                CadSelectionHow taken = request.Added.Contains(handle) ? with : each?.Invoke(handle) ?? how;

                if (taken != null)
                {
                    record[handle] = taken;
                }
            }

            return record;
        }

        // Points given in the UCS, in the world.
        private static List<GeoPoint2> InWorld(CadCommandSession session, IEnumerable<GeoPoint2> points) =>
            points.Select(p => session.Ucs.ToWorld(p)).ToList();

        /// <summary>Converts an <c>ssname</c>/<c>ssnamex</c> index argument (integer or real, truncated toward zero) and rejects non-numbers, NaN, infinity or out-of-range values.</summary>
        private static int SelectionIndex(object value)
        {
            double number =
                value is int whole ? whole
                : value is double real ? real
                : throw LispInterpreter.TypeError("numberp", value, colon: true);

            if (!Guard.IsFinite(number) || number < int.MinValue || number > int.MaxValue)
            {
                throw new LispException("Invalid integer value: " + LispInterpreter.Print(value, true));
            }

            return (int)number;
        }

        /// <summary>
        /// <c>(ssnamex set [index])</c>: how each entity of the set was selected, a list with one item for each, or for the one
        /// of the index (a real is cut to a whole number, nil or a negative one gives all of them, one past the last gives nil;
        /// AutoCAD 2021, probes e1 and e2 of C4b). An item is <c>(method name 0)</c>, the method as <see cref="CadSelectionHow"/>
        /// numbers it, with <c>(0 (x y z))</c> after it for the point of a pick or each place a fence crosses the entity, or the
        /// number <c>-1</c>, <c>-2</c>... of its window or polygon; those follow as <c>(-1 (0 (x y z)) ...)</c>, numbered in
        /// the order of the items given and listed the last number first. nil for a set with no entity.
        /// </summary>
        private static object SsNameX(LispInterpreter lisp, CadCommandSession session, object[] a)
        {
            LispSelectionSet set = SetOf(a[0]);
            int index = a.Length > 1 && a[1] != null ? SelectionIndex(a[1]) : -1;

            if (set.Handles.Count == 0 || index >= set.Handles.Count)
            {
                return null;
            }

            var items = new List<object>();
            var numbers = new Dictionary<CadSelectionHow, int>();
            var areas = new List<CadSelectionHow>();
            int first = Math.Max(index, 0);
            int end = index >= 0 ? index + 1 : set.Handles.Count;

            for (int i = first; i < end; i++)
            {
                string handle = set.Handles[i];
                CadSelectionHow how = null;
                set.How?.TryGetValue(handle, out how);
                // The segment of a polyline taken by a point, a crossing or a fence, read from the drawing as it is now.
                object segment =
                    how == null || (how.Method != 1 && how.Method != 3 && how.Method != 4)
                        ? 0
                        : lisp.OnOwner(() =>
                            (object)(
                                session.Document.FindEntity(handle) is DxfPolyline polyline
                                    ? how.Segment(polyline, session.Tolerance)
                                    : 0
                            )
                        );
                var item = new List<object> { how?.Method ?? 0, new LispEntityName(handle), segment };

                if (how != null && (how.Method == 2 || how.Method == 3))
                {
                    if (!numbers.TryGetValue(how, out int number))
                    {
                        areas.Add(how);
                        number = -areas.Count;
                        numbers.Add(how, number);
                    }

                    item.Add(number);
                }
                else if (how != null)
                {
                    foreach (GeoPoint2 point in how.Points)
                    {
                        item.Add(PlacePair(point));
                    }
                }

                items.Add(LispInterpreter.ListOf(item));
            }

            for (int i = areas.Count - 1; i >= 0; i--)
            {
                var area = new List<object> { -(i + 1) };

                foreach (GeoPoint2 corner in areas[i].Points)
                {
                    area.Add(PlacePair(corner));
                }

                items.Add(LispInterpreter.ListOf(area));
            }

            return LispInterpreter.ListOf(items);
        }

        private static object PlacePair(GeoPoint2 point) =>
            LispInterpreter.ListOf(new object[] { 0, LispInterpreter.ListOf(new object[] { point.X, point.Y, 0.0 }) });

        /// <summary>Reads the arguments of <c>ssget</c>: <c>[mode] [points] [filter]</c>; false for arguments that ask for nothing.</summary>
        private static bool TryRequest(object[] a, Tolerance tolerance, out Request request)
        {
            request = new Request();
            int next = 0;
            object filter = null;

            if (a.Length > 0 && a[0] is string text)
            {
                string mode = text.Trim().ToUpperInvariant().TrimStart('_');
                request.Mode = mode;
                next = 1;

                // AutoCAD 2021 (audit34 / a34lisp): empty, whitespace-only or underscore-only mode strings raise "too few arguments".
                if (mode.Length == 0)
                {
                    throw new LispException("too few arguments");
                }

                if (mode.StartsWith("+.", StringComparison.Ordinal))
                {
                    // AutoCAD 2021 (fp3 a1, a2): "+." asks and takes a typed pick exactly as the same modes after a colon do
                    // ("+.:E:S" is ":E:S"); "+." with nothing after it is "too few arguments", as ":" is.
                    string suffix = mode.Substring(2);

                    if (ValidateColonPointMode(mode, suffix, a) || suffix == ":?")
                    {
                        return false;
                    }

                    if (suffix.Length == 0)
                    {
                        throw new LispException("too few arguments");
                    }

                    if (!IsValidColonMode(suffix))
                    {
                        throw new LispException("bad ssget mode string");
                    }

                    mode = suffix;
                    request.Mode = mode;
                    request.PointOnly = true;
                }

                // AutoCAD 2021 (console, l2p pb): (ssget "_X:L") is "bad ssget mode string"; :L is for the prompt alone.
                if (!mode.StartsWith(":", StringComparison.Ordinal) && mode.IndexOf(":L", StringComparison.Ordinal) > 0)
                {
                    throw new LispException("bad ssget mode string");
                }

                if (mode.StartsWith(":", StringComparison.Ordinal))
                {
                    // AutoCAD ":?" is a real mode this presenter does not implement yet (gives nil as before).
                    if (mode == ":?")
                    {
                        return false;
                    }

                    // AutoCAD 2021 (probe-high2 / probe-high3 / rva34lisp-acad p3 / rva34lispr2-acad p4, p5): colon modes.
                    if (mode == ":")
                    {
                        throw new LispException("too few arguments");
                    }

                    if (mode.Length == 2 && "HJOQTYZ".IndexOf(mode[1]) >= 0)
                    {
                        throw new LispException("too few arguments");
                    }

                    ValidateColonPointMode(mode, mode.Substring(1), a);

                    if (!IsValidColonMode(mode))
                    {
                        throw new LispException("bad ssget mode string");
                    }

                    // AutoCAD 2021 (fp3 a8): a colon or "+." mode takes at most the filter after it. With ":$" only a nil
                    // second argument is measured to say so (fp3 a7); its prompt pair keeps its own answers.
                    if (a.Length > 2 && (mode.IndexOf('$') < 0 || a[1] == null))
                    {
                        throw new LispException("too many arguments");
                    }

                    request.Interactive = true;
                    request.Single = mode.IndexOf('S') > 0;

                    // AutoCAD 2021 (fp3 a11, G6): ":E:S" gives nil at a pick on nothing; ":S" alone asks for a window (G5), and
                    // ":E" (also ":E:L") says "0 found" and asks again, with no window (ms1 m2, m2c, m2d).
                    request.Edge = mode.IndexOf('E') > 0;
                    request.MissEnds = request.Single && request.Edge;
                    request.Locked = mode.IndexOf('L') > 0;
                    filter = a.Length > 1 ? a[1] : null;

                    // AutoCAD 2021 (console, l2p pb): (ssget "_:L" "x") is "bad point argument".
                    if (request.Locked && filter is string)
                    {
                        throw new LispException("bad point argument");
                    }

                    return LispSelectionFilter.TryParseForSsget(filter, tolerance, out LispSelectionFilter parsed)
                        && Assign(request, parsed);
                }

                switch (mode)
                {
                    case "X":
                    case "A":
                    case "L":
                    case "P":
                    case "I":
                        if (a.Length > 2)
                        {
                            throw new LispException("too many arguments");
                        }

                        filter = a.Length > 1 ? a[1] : null;
                        break;
                    case "W":
                    case "C":
                        if (
                            a.Length < 3
                            || (request.Point = Point2(a[1])) == null
                            || (request.Corner = Point2(a[2])) == null
                        )
                        {
                            throw new LispException("bad point argument");
                        }

                        if (a.Length > 3 && a[3] != null && !(a[3] is LispCons))
                        {
                            throw new LispException("bad argument type");
                        }

                        if (a.Length > 4 && a[3] == null)
                        {
                            throw new LispException("too many arguments");
                        }

                        filter = a.Length > 3 ? a[3] : null;
                        break;
                    case "WP":
                    case "CP":
                    case "F":
                        if (a.Length < 2 || a[1] == null)
                        {
                            throw new LispException("bad list of points");
                        }

                        if (a.Length > 3)
                        {
                            throw new LispException("too many arguments");
                        }

                        request.Points = ReadPoints(a[1]);
                        filter = a.Length > 2 ? a[2] : null;
                        break;
                    case "M":
                    case "B":
                    case "G":
                        // Real AutoCAD modes this presenter does not implement yet: give nil as before.
                        return false;
                    case "Q":
                    case "Z":
                        // AutoCAD 2021 (probe-high / probe-high2 / probe-high3): "Q" and "Z" raise "too few arguments".
                        throw new LispException("too few arguments");
                    default:
                        // AutoCAD 2021 (audit34 / a34lisp): unknown single-letter strings ("Y", "K") raise "too few arguments"; multi-char invalid strings ("BOGUS", "XY") raise "bad ssget mode string".
                        if (mode.Length == 1)
                        {
                            throw new LispException("too few arguments");
                        }

                        throw new LispException("bad ssget mode string");
                }
            }
            else if (a.Length > 0 && IsPointList(a[0]))
            {
                request.Mode = "PICK";
                GeoPoint2? picked = Point2(a[0]);

                if (!picked.HasValue)
                {
                    if (IsUnboundedPoint(a[0]))
                    {
                        return false;
                    }

                    throw new LispException("bad point argument");
                }

                if (a.Length > 2)
                {
                    throw new LispException("too many arguments");
                }

                request.Point = picked;
                filter = a.Length > 1 ? a[1] : null;
            }
            else
            {
                // A filter alone, or nothing: the user is asked.
                request.Interactive = true;
                filter = a.Length > 0 ? a[0] : null;
            }

            if (next < 0 || !LispSelectionFilter.TryParseForSsget(filter, tolerance, out LispSelectionFilter read))
            {
                return false;
            }

            return Assign(request, read);
        }

        private static bool Assign(Request request, LispSelectionFilter filter)
        {
            request.Filter = filter;
            return true;
        }

        private static bool IsPointList(object value) =>
            value is LispCons cons && (cons.Car is int || cons.Car is double);

        /// <summary>Whether <paramref name="value"/> is a proper list of two or three numbers (possibly non-finite).</summary>
        private static bool IsUnboundedPoint(object value)
        {
            int count = 0;
            object cell = value;

            while (cell is LispCons item)
            {
                if (count == 3 || !(item.Car is int || item.Car is double))
                {
                    return false;
                }

                count++;
                cell = item.Cdr;
            }

            return cell == null && count >= 2;
        }

        private static GeoPoint2? Point2(object value)
        {
            GeoPoint3? point = PointOf(value);
            return point.HasValue ? new GeoPoint2(point.Value.X, point.Value.Y) : (GeoPoint2?)null;
        }

        private static readonly char[] ColonModesOverridingFence = { 'X', 'L', 'P', 'I' };

        /// <summary>
        /// Checks AutoCAD 2021's C/W/F argument rules on any <c>:</c> or <c>+.</c> mode string whose tail contains
        /// those letters: <c>C</c>/<c>W</c> require two points (<c>bad point argument</c>, then <c>bad ssget mode string</c>,
        /// returning <c>true</c> for <c>+.:C</c>/<c>+.:C:S</c>/<c>+.:S:C</c> with two points so the <c>+.</c> branch keeps
        /// returning <c>nil</c>, and leaving <c>:C</c>/<c>:C:S</c>/<c>:S:C</c> with two points as <c>bad point argument</c>);
        /// otherwise <c>F</c> (when not overridden by <c>X</c>/<c>L</c>/<c>P</c>/<c>I</c>) validates its point list via
        /// <see cref="ReadPoints"/> before raising <c>bad ssget mode string</c>.
        /// </summary>
        private static bool ValidateColonPointMode(string mode, string tail, object[] a)
        {
            bool hasC = tail.IndexOf('C') >= 0;
            bool hasW = tail.IndexOf('W') >= 0;

            if (hasC || hasW)
            {
                bool hasTwoPoints = a.Length >= 3 && Point2(a[1]) != null && Point2(a[2]) != null;

                if (!hasTwoPoints)
                {
                    throw new LispException("bad point argument");
                }

                bool isPlusDot = mode.StartsWith("+.", StringComparison.Ordinal);
                string colonPart = isPlusDot ? tail : mode;

                if (!hasW && (colonPart == ":C" || colonPart == ":C:S" || colonPart == ":S:C"))
                {
                    // AutoCAD 2021 returns nil for "+.:C", "+.:C:S" and "+.:S:C" with two points (matching base);
                    // ":C", ":C:S" and ":S:C" with two points remain LEFT as bad point argument.
                    if (isPlusDot)
                    {
                        return true;
                    }

                    throw new LispException("bad point argument");
                }

                throw new LispException("bad ssget mode string");
            }

            if (tail.IndexOf('F') >= 0 && tail.IndexOfAny(ColonModesOverridingFence) < 0)
            {
                ReadPoints(a.Length >= 2 ? a[1] : null);
                throw new LispException("bad ssget mode string");
            }

            return false;
        }

        private static List<GeoPoint2> ReadPoints(object list)
        {
            if (list == null)
            {
                throw new LispException("bad list of points");
            }

            if (!(list is LispCons))
            {
                throw new LispException("bad point argument");
            }

            if (Point2(list).HasValue)
            {
                throw new LispException("bad list of points");
            }

            var points = new List<GeoPoint2>();
            object cell = list;

            while (cell is LispCons cons)
            {
                if (cons.Car == null)
                {
                    throw new LispException("bad list of points");
                }

                if (!(cons.Car is LispCons))
                {
                    throw new LispException("bad point argument");
                }

                GeoPoint2? point = Point2(cons.Car);

                if (!point.HasValue)
                {
                    throw new LispException("bad list of points");
                }

                points.Add(point.Value);
                cell = cons.Cdr;
            }

            if (cell != null)
            {
                throw LispInterpreter.TypeError("consp", cell);
            }

            return points;
        }

        /// <summary>The set an <c>ssget</c> gives for the handles it found: nil for none, else the set, which is the Previous selection from now on.</summary>
        private static object Taken(
            CadCommandSession session,
            List<string> handles,
            Dictionary<string, CadSelectionHow> how = null
        )
        {
            if (handles.Count == 0)
            {
                return null;
            }

            session.RememberSelection(handles, how);
            return new LispSelectionSet(handles) { How = how };
        }

        /// <summary>Whether the object of a handle is on a locked layer, for <c>ssget</c> with <c>:L</c>; owner thread only.</summary>
        private static bool OnLockedLayer(CadCommandSession session, string handle)
        {
            DxfEntity entity = session.Document.FindEntity(handle);
            return entity != null && CadLayerEditor.IsLocked(session.Document.Database, entity.Layer);
        }

        /// <summary>Whether the filter keeps the object of a handle; owner thread only.</summary>
        internal static bool Accepted(CadCommandSession session, LispSelectionFilter filter, string handle)
        {
            DxfItem item = FindItem(session.Document, handle);

            if (item == null)
            {
                return false;
            }

            string fastLayer = item.Parent == null && item.Space != null ? item.Layer ?? "0" : null;
            bool? quick = filter.PreAccepts(item.Type, fastLayer);

            if (quick.HasValue)
            {
                return quick.Value;
            }

            List<KeyValuePair<int, object>> groups;

            if (filter.CanReadNamedOnly(fastLayer != null))
            {
                // The filter names the type, the layer and groups of how the object is drawn: those groups are read from the record
                // alone, without the list entget gives (the owner, the subclass markers, the defaults of the type), which holds the
                // same values of them.
                groups = LispEntityData.ReadCodes(item.Groups, item.Type, filter.NamedCodes);
                groups.Insert(0, LispEntityData.Pair(0, item.Type));

                if (fastLayer != null)
                {
                    groups.Add(LispEntityData.Pair(8, fastLayer));
                }
            }
            else
            {
                groups = GroupsOf(session.Document, item, filter.NeedsMTextMetrics);
            }

            IReadOnlyCollection<string> applications = Array.Empty<string>();

            if (filter.NeedsExtendedData)
            {
                applications = LispEntityData.ExtendedApplications(item.Groups);
            }

            return filter.Accepts(groups, applications);
        }

        /// <summary>The groups of an object as <c>entget</c> gives them without its name: <c>(0 . type)</c> first.</summary>
        internal static List<KeyValuePair<int, object>> GroupsOf(
            CadDocument document,
            DxfItem item,
            bool measureMText = true
        )
        {
            List<KeyValuePair<int, object>> pairs = LispEntityData.Read(item.Groups, item.Type);

            if (item.Parent == null && item.Space != null)
            {
                pairs = Listed(document, item, pairs, measureMText);
            }
            else
            {
                LispEntityData.ListAsAutoCad(item.Type, pairs);
            }

            pairs.Insert(0, LispEntityData.Pair(0, item.Type));
            return pairs;
        }

        /// <summary>
        /// The width and height the words of an MTEXT take, measured in the fonts of the document as the drawing is drawn in them
        /// (the folders of <see cref="CadDocument.Fonts"/> and the Fonts folder of Windows) where the drawing has no search path of its
        /// own, as the table editor and the multileader commands measure; as the record has them where no font measures the words.
        /// </summary>
        private static void MeasureWords(CadDocument document, DxfMText text, out double width, out double height)
        {
            using (new LispActiveX.MeasuringScope(document))
            {
                width = text.ActualWidth;
                height = text.ActualHeight;
            }
        }

        /// <summary>Gives a group the value, in its place where the list has one of its code, else last.</summary>
        private static void SetOrAdd(List<KeyValuePair<int, object>> pairs, int code, object value)
        {
            int at = pairs.FindIndex(p => p.Key == code);

            if (at >= 0)
            {
                pairs[at] = LispEntityData.Pair(code, value);
            }
            else
            {
                pairs.Add(LispEntityData.Pair(code, value));
            }
        }

        /// <summary>
        /// The groups of an entity of a space or of a block definition, or of a record that follows one (a vertex, an attribute,
        /// the end of a sequence), as <c>entget</c> gives them: <see cref="LispEntityData.Complete"/> with the owner, the space the
        /// entity is in (no <c>410</c> in a block definition) and, where the record has none, the groups the presenter holds
        /// elsewhere: an MTEXT's extents (42 and 43, always measured by its own font where the drawing's fonts measure the words,
        /// as AutoCAD 2021 measures them: 24.1667 and 3.33333 for "mtext body" at 2.5 in txt) and its direction and angle, a vertex of a 3D polyline's flag 32. A SEQEND ends with
        /// <c>(-2 . the entity it ends)</c>, as AutoCAD 2021 lists it (console, l2p pa). <paramref name="pairs"/> is the caller's own list
        /// from <see cref="LispEntityData.Read"/>, which this adds to.
        /// </summary>
        internal static List<KeyValuePair<int, object>> Listed(
            CadDocument document,
            DxfItem item,
            List<KeyValuePair<int, object>> pairs,
            bool measureMText = true
        )
        {
            DxfItem top = item.Parent ?? item;
            CadSpace space = document.FindSpace(top.Handle);
            bool inBlock = space == null;
            string layer = pairs.Find(p => p.Key == 8).Value as string;

            if (item.Type == "MTEXT" && DxfEntity.Of(item) is DxfMText text)
            {
                if (measureMText)
                {
                    // AutoCAD works the extents out of the words each time and ignores a 42 and a 43 a list gives (console, l2p2 pf: 99 and
                    // 88 given, 24.1667 and 3.33333 listed); where no font measures the words they are the record's own.
                    MeasureWords(document, text, out double wide, out double high);

                    // An MTEXT of no words is as high as its one empty line.
                    high = string.IsNullOrEmpty(text.Contents) ? text.TextHeight : high;
                    SetOrAdd(pairs, 42, wide);
                    SetOrAdd(pairs, 43, high);
                }

                if (!pairs.Exists(p => p.Key == 11))
                {
                    GeoVector3 direction = text.ReadingDirection;
                    pairs.Add(LispEntityData.Pair(11, new[] { direction.X, direction.Y, direction.Z }));
                }

                if (!pairs.Exists(p => p.Key == 50))
                {
                    pairs.Add(LispEntityData.Pair(50, text.Rotation));
                }
            }
            else if (
                item.Type == "VERTEX"
                && item.Parent != null
                && !pairs.Exists(p => p.Key == 70)
                // The POLYLINE's own group 70 alone: its groups are those of all its vertices too, and reading them for each
                // vertex takes the time of their number squared.
                && int.TryParse(
                    item.File.ValueOf(item.Parent, 70),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int flags
                )
                && (flags & 8) != 0
            )
            {
                pairs.Add(LispEntityData.Pair(70, 32));
            }

            // The lines of an attribute of several lines repeat codes of its own, and are listed apart from them.
            List<KeyValuePair<int, object>> lines = TakeLines(item.Type, pairs);

            pairs = LispEntityData.Complete(
                item.Type,
                pairs,
                item.File.OwnerOf(item),
                inBlock ? null : space?.Name ?? "Model",
                space != null && !space.IsModel,
                layer
            );

            LispEntityData.ListAsAutoCad(item.Type, pairs);
            ListSolid(item, pairs);

            if (lines != null)
            {
                pairs.AddRange(ListedLines(document, item, lines));
            }

            if (item.Type == "SEQEND" && item.Parent != null)
            {
                pairs.Add(LispEntityData.Pair(-2, new LispEntityName(item.Parent.Handle)));
            }

            return pairs;
        }

        // A REGION, BODY or 3DSOLID of AC1027 or later has its solid in the data store of its file; AutoCAD 2021's entget lists it as the lines
        // of a drawing before that (70, then 1 with 3 for a long line), ahead of the 290.
        private static void ListSolid(DxfItem item, List<KeyValuePair<int, object>> pairs)
        {
            if (!IsSolidType(item.Type) || pairs.Exists(p => p.Key == 1))
            {
                return;
            }

            byte[] sab = item.File.AcisData(item.Handle);
            string sat = sab == null ? null : GeometryHelper.Dwg.DwgSat.ToSat(sab);

            if (sat == null)
            {
                return;
            }

            var solid = new List<KeyValuePair<int, object>> { LispEntityData.Pair(70, 1) };

            foreach (
                KeyValuePair<int, string> line in DxfUnknownEntity.SatGroups(
                    sat.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                )
            )
            {
                solid.Add(LispEntityData.Pair(line.Key, line.Value.Replace("^ ", "^")));
            }

            int at = pairs.FindIndex(p => p.Key == 290);
            pairs.InsertRange(at < 0 ? pairs.Count : at, solid);
        }

        /// <summary>
        /// The groups of the BLOCK that opens a block definition (<c>(entget (tblobjname "BLOCK" name))</c>) as AutoCAD 2021 lists
        /// them (console, l2p pa): the owner and handle, <c>AcDbEntity</c> with 67 and the layer, <c>AcDbBlockBegin</c> with the
        /// flags and the base point, the first entity of the block (-2), then the name (2) and the path (1, empty for a block that
        /// is no reference to a file; the name the block was given for a block made by <c>entmake</c>, <c>*U</c> for an anonymous one).
        /// A block with no entity has its ENDBLK as its -2 (AutoCAD 2021, console, l2p2 pf).
        /// </summary>
        internal static List<KeyValuePair<int, object>> BlockEntityList(
            CadDocument document,
            DxfItem head,
            List<KeyValuePair<int, object>> pairs
        )
        {
            object owner = null;
            object name = string.Empty;
            object path = string.Empty;
            object comments = null;
            object layer = "0";
            object flags = 0;
            object origin = new[] { 0.0, 0.0, 0.0 };

            List<KeyValuePair<int, object>> braced = BracedGroups(pairs, out List<KeyValuePair<int, object>> outside);

            foreach (KeyValuePair<int, object> pair in outside)
            {
                switch (pair.Key)
                {
                    case 330 when owner == null:
                        owner = pair.Value;
                        break;
                    case 8:
                        layer = pair.Value;
                        break;
                    case 2:
                        name = pair.Value;
                        break;
                    case 4:
                        comments = pair.Value;
                        break;
                    case 70:
                        flags = pair.Value;
                        break;
                    case 1:
                        path = pair.Value;
                        break;
                    case 10 when pair.Value is double[] point:
                        origin = new[] { point[0], point[1], point.Length > 2 ? point[2] : 0.0 };
                        break;
                }
            }

            List<KeyValuePair<int, object>> result = OwnerAndHandle(head, owner, braced);
            result.Add(LispEntityData.Pair(100, "AcDbEntity"));
            result.Add(LispEntityData.Pair(67, 0));
            result.Add(LispEntityData.Pair(8, layer));
            result.Add(LispEntityData.Pair(100, "AcDbBlockBegin"));
            result.Add(LispEntityData.Pair(70, flags));
            result.Add(LispEntityData.Pair(10, origin));

            DxfBlockTable table = document.Database.BlockTable;
            string text = (string)name;
            bool first = false;

            if (table.Has(text) && table[text] is DxfBlockTableRecord block)
            {
                if (comments == null && !string.IsNullOrEmpty(block.Comments))
                {
                    comments = block.Comments;
                }

                foreach (DxfItem entity in Items(block))
                {
                    result.Add(LispEntityData.Pair(-2, new LispEntityName(entity.Handle)));
                    first = true;
                    break;
                }
            }

            // A block with no entity names its ENDBLK as its first (AutoCAD 2021, console, l2p2 pf).
            if (!first && EndOf(document, text) is LispEntityName end)
            {
                result.Add(LispEntityData.Pair(-2, end));
            }

            result.Add(LispEntityData.Pair(2, name));
            result.Add(LispEntityData.Pair(1, path));

            if (comments is string desc && desc.Length > 0)
            {
                result.Add(LispEntityData.Pair(4, desc));
            }

            return result;
        }

        /// <summary>The name of the ENDBLK of a block, the first entity (-2) of a block that holds none; null where it has no ENDBLK with a handle.</summary>
        internal static LispEntityName EndOf(CadDocument document, string block) =>
            document.Database.File.Blocks.TryGetValue(block, out DxfFileBlock found)
            && found.Tail != null
            && !found.Tail.IsRemoved
            && !string.IsNullOrEmpty(found.Tail.Handle)
                ? new LispEntityName(found.Tail.Handle)
                : null;

        /// <summary>
        /// The groups of the ENDBLK that closes a block definition as AutoCAD 2021 lists them (console, l2p2 pf): the owner and
        /// handle, <c>AcDbEntity</c> with 67 and the layer, then <c>AcDbBlockEnd</c>.
        /// </summary>
        internal static List<KeyValuePair<int, object>> EndBlockEntityList(
            DxfItem tail,
            List<KeyValuePair<int, object>> pairs
        )
        {
            List<KeyValuePair<int, object>> braced = BracedGroups(pairs, out List<KeyValuePair<int, object>> outside);
            object layer = outside.Find(p => p.Key == 8).Value ?? "0";
            List<KeyValuePair<int, object>> result = OwnerAndHandle(
                tail,
                outside.Find(p => p.Key == 330).Value,
                braced
            );
            result.Add(LispEntityData.Pair(100, "AcDbEntity"));
            result.Add(LispEntityData.Pair(67, 0));
            result.Add(LispEntityData.Pair(8, layer));
            result.Add(LispEntityData.Pair(100, "AcDbBlockEnd"));
            return result;
        }

        /// <summary>The lists in braces (102) of a record, its extension dictionary and its reactors; the other groups in <paramref name="outside"/>.</summary>
        private static List<KeyValuePair<int, object>> BracedGroups(
            List<KeyValuePair<int, object>> pairs,
            out List<KeyValuePair<int, object>> outside
        )
        {
            var braced = new List<KeyValuePair<int, object>>();
            outside = new List<KeyValuePair<int, object>>(pairs.Count);
            int depth = 0;

            foreach (KeyValuePair<int, object> pair in pairs)
            {
                if (pair.Key == 102)
                {
                    depth += LispEntityData.IsOpening(pair) ? 1 : -1;
                    braced.Add(pair);
                }
                else
                {
                    (depth > 0 ? braced : outside).Add(pair);
                }
            }

            return braced;
        }

        /// <summary>
        /// The owner and handle that open the list of a BLOCK or an ENDBLK: the owner first, or the handle, the lists in braces
        /// and then the owner where the record has any, as AutoCAD 2021 lists an entity.
        /// </summary>
        private static List<KeyValuePair<int, object>> OwnerAndHandle(
            DxfItem item,
            object owner,
            List<KeyValuePair<int, object>> braced
        )
        {
            KeyValuePair<int, object> owned = LispEntityData.Pair(
                330,
                owner ?? new LispEntityName(item.File.OwnerOf(item) ?? "0")
            );
            KeyValuePair<int, object> handle = LispEntityData.Pair(5, item.Handle);

            if (braced.Count == 0)
            {
                return new List<KeyValuePair<int, object>> { owned, handle };
            }

            var result = new List<KeyValuePair<int, object>> { handle };
            result.AddRange(braced);
            result.Add(owned);
            return result;
        }

        /// <summary>
        /// What <c>entmod</c> of a BLOCK takes (AutoCAD 2021): false, which is nil, for a list with a group it does not take, the
        /// flags 70 that <c>entget</c> always lists among them, or with an owner or first entity (-2) that is not the block's.
        /// Of a list that is taken, the layer (8) and the base point (10) are left in <paramref name="changes"/> and no other
        /// group.
        /// </summary>
        private static bool TryBlockChanges(
            CadDocument document,
            DxfItem head,
            List<KeyValuePair<int, object>> given,
            List<KeyValuePair<int, object>> changes
        )
        {
            List<KeyValuePair<int, object>> listed = BlockEntityList(
                document,
                head,
                LispEntityData.Read(head.Groups, head.Type)
            );

            foreach (KeyValuePair<int, object> pair in given)
            {
                if (Array.IndexOf(BlockCodes, pair.Key) < 0)
                {
                    return false;
                }

                if (
                    (pair.Key == 330 || pair.Key == -2)
                    && !listed.Exists(p =>
                        p.Key == pair.Key
                        && string.Equals(
                            (p.Value as LispEntityName)?.Handle,
                            (pair.Value as LispEntityName)?.Handle,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                )
                {
                    return false;
                }
            }

            changes.RemoveAll(p => p.Key != 8 && p.Key != 10);
            return true;
        }

        // The groups a list given to entmod of a BLOCK may have (AutoCAD 2021); any other makes it nil.
        private static readonly int[] BlockCodes = { -2, -1, 0, 1, 2, 5, 6, 8, 10, 62, 67, 100, 102, 330, 360 };

        /// <summary>The handles a request finds in the drawing, in the order the set has them.</summary>
        internal static List<string> Find(CadCommandSession session, Request request)
        {
            CadDocument document = session.Document;
            var found = new List<string>();

            switch (request.Mode)
            {
                case "X":
                    foreach (string handle in Everything(document))
                    {
                        found.Add(handle);
                    }

                    break;
                case "A":
                    foreach (string handle in AllUnfrozen(document))
                    {
                        found.Add(handle);
                    }

                    break;
                case "PICK":
                    GeoPoint2 at = session.Ucs.ToWorld(request.Point.Value);

                    foreach (
                        string handle in document
                            .GetPickIndex(document.WorkingSpace)
                            .Pick(at.X, at.Y, session.PickAperture)
                    )
                    {
                        // The members of its group come first and the filter then: a pick of a line not red takes the red
                        // line of its group.
                        IReadOnlyList<string> with = WithItsOwn(document, request, new[] { handle });

                        if (request.Filter == null || with.Any(h => Accepted(session, request.Filter, h)))
                        {
                            found.AddRange(with);
                            break;
                        }
                    }

                    break;
                case "W":
                case "C":
                    GeoPoint2 first = session.Ucs.ToWorld(request.Point.Value);
                    GeoPoint2 second = session.Ucs.ToWorld(request.Corner.Value);
                    var box = new DisplayBox(
                        Math.Min(first.X, second.X),
                        Math.Min(first.Y, second.Y),
                        Math.Max(first.X, second.X),
                        Math.Max(first.Y, second.Y)
                    );
                    PickIndex window = document.GetPickIndex(document.WorkingSpace);
                    found.AddRange(
                        session.TakenByWindow(request.Mode == "W" ? window.Window(box) : window.Crossing(box), true)
                    );
                    break;
                case "WP":
                case "CP":
                case "F":
                    List<GeoPoint2> ring = InWorld(session, request.Points);

                    PickIndex index = document.GetPickIndex(document.WorkingSpace);
                    found.AddRange(
                        request.Mode == "F" ? index.FenceAlong(ring)
                        : request.Mode == "WP" ? session.TakenByWindow(index.WindowPolygon(ring), true)
                        : session.TakenByWindow(index.CrossingPolygon(ring), false)
                    );
                    break;
                case "L":
                    string last = LastVisible(document);

                    if (last != null)
                    {
                        found.Add(last);
                    }

                    break;
                case "P":
                    foreach (string handle in session.PreviousSelection)
                    {
                        if (
                            document.FindEntity(handle) != null
                            && ReferenceEquals(document.FindSpace(handle), document.WorkingSpace)
                        )
                        {
                            found.Add(handle);
                        }
                    }

                    break;
                case "I":
                    found.AddRange(PickFirstHandles(session));
                    break;
            }

            if (
                request.Mode == "W"
                || request.Mode == "C"
                || request.Mode == "WP"
                || request.Mode == "CP"
                || request.Mode == "F"
                || request.Mode == "L"
            )
            {
                found = new List<string>(WithItsOwn(document, request, found));
            }

            if (request.Filter == null)
            {
                return found;
            }

            var kept = new List<string>();

            foreach (string handle in found)
            {
                if (Accepted(session, request.Filter, handle))
                {
                    kept.Add(handle);
                }
            }

            return kept;
        }

        // What is found with the members of its groups and the boundaries of its hatches, where asked for, those noted.
        private static IReadOnlyList<string> WithItsOwn(
            CadDocument document,
            Request request,
            IReadOnlyList<string> found
        )
        {
            if (!request.Groups || found.Count == 0)
            {
                return found;
            }

            IReadOnlyList<string> with = document.WithGroups(found);
            var given = new HashSet<string>(found, StringComparer.OrdinalIgnoreCase);
            request.Added.UnionWith(with.Where(h => !given.Contains(h)));
            return with;
        }

        private static bool IsColonPairSequence(string mode, string allowedLetters)
        {
            if (mode.Length < 2 || (mode.Length & 1) != 0)
            {
                return false;
            }

            for (int i = 0; i < mode.Length; i += 2)
            {
                if (mode[i] != ':' || allowedLetters.IndexOf(mode[i + 1]) < 0)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Whether a colon-prefixed <c>ssget</c> mode string contains only valid AutoCAD prompting modifier pairs (<c>A, D, E, L, N, P, S</c>, plus <c>$</c> and base <c>K</c>).</summary>
        private static bool IsValidColonMode(string mode) => IsColonPairSequence(mode, "ADELNPS$K");

        /// <summary>
        /// The handles <c>ssget "A"</c> finds: every entity of every space, the viewport of each sheet among them, as AutoCAD
        /// 2021's, but those of frozen layers and, in model space through a viewport, those of the layers frozen in that
        /// viewport: those of the paper spaces first, then the rest, each the newest first. In the Block Editor, the objects of
        /// its space with the parameters and actions.
        /// </summary>
        internal static List<string> AllUnfrozen(CadDocument document)
        {
            var all = new List<string>();
            var paper = new List<string>();
            ISet<string> viewportFrozen = CadViewportSnap.FrozenIn(document.ActiveViewport);
            HashSet<string> borders = CadTextBorders.HandlesOf(document.Database);
            bool editingBlock = ReferenceEquals(document.BlockEditor?.Space, document.WorkingSpace);

            foreach (CadSpace space in editingBlock ? new[] { document.WorkingSpace } : document.Spaces.ToArray())
            {
                foreach (DxfItem item in Items(space.Block))
                {
                    if (
                        !borders.Contains(item.Handle)
                        && !(
                            DxfEntity.Of(item) is DxfEntity entity
                            && document.IsLayerFrozenInWorkingSpace(entity.Layer, viewportFrozen)
                        )
                    )
                    {
                        (space.IsModel || editingBlock ? all : paper).Add(item.Handle);
                    }
                }
            }

            // The Block Editor's parameters and actions are objects of its space to (ssget "A"), as to AutoCAD 2021's.
            if (editingBlock)
            {
                all.AddRange(document.BlockEditor.Elements.Select(e => e.Handle));
            }

            return PaperSpaceFirst(paper, all);
        }

        /// <summary>
        /// The order of the set of <c>ssget</c> "X" and "A" (AutoCAD 2021, console): the objects of the paper spaces, the
        /// newest first whichever layout they are on, then those of model space, the newest first.
        /// </summary>
        private static List<string> PaperSpaceFirst(List<string> paper, List<string> others)
        {
            List<string> ordered = CadCommandSession.SortHandlesByNumber(paper, newestFirst: true);
            ordered.AddRange(CadCommandSession.SortHandlesByNumber(others, newestFirst: true));
            return ordered;
        }

        /// <summary>The handles of every entity of every space, those of paper space first, each the newest first.</summary>
        private static List<string> Everything(CadDocument document)
        {
            var all = new List<string>();
            var paper = new List<string>();
            HashSet<string> borders = CadTextBorders.HandlesOf(document.Database);

            foreach (CadSpace space in document.Spaces)
            {
                foreach (DxfItem item in Items(space.Block))
                {
                    if (!borders.Contains(item.Handle))
                    {
                        (space.IsModel ? all : paper).Add(item.Handle);
                    }
                }
            }

            return PaperSpaceFirst(paper, all);
        }

        /// <summary>The object made last of those the current space can select (skipping off/frozen/VP-frozen layers and paper viewport 1, keeping hidden objects); null for none.</summary>
        private static string LastVisible(CadDocument document) => document.LastSelectableHandle();

        #endregion
    }
}
