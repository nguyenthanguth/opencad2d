using System;
using System.Collections.Generic;
using System.Globalization;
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
            lisp.Define("SSLENGTH", 1, 1, a => SetOf(a[0]).Handles.Count);
            lisp.Define("SSNAME", 2, 2, a =>
            {
                LispSelectionSet set = SetOf(a[0]);
                int at = SelectionIndex(a[1]);
                return at < 0 || at >= set.Handles.Count ? null : new LispEntityName(set.Handles[at]);
            });
            lisp.Define("SSADD", 0, 2, a => SsAdd(lisp, session, state, a));
            lisp.Define("SSNAMEX", 1, 2, a => SsNameX(a));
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
                    state.LastSet = implied;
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
                {
                    object taken = Taken(session, answer as List<string> ?? new List<string>());

                    if (taken is LispSelectionSet set)
                    {
                        state.LastSet = set;
                    }

                    return taken;
                });
            }

            return lisp.OnOwner(() => HowSelected(state, request, Taken(session, Find(session, request))));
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
            int locked = 0;

            bool any = (bool)
                lisp.OnOwner(() =>
                {
                    if (session.Document.PickFirst == 0)
                    {
                        return false;
                    }

                    List<string> selected = PickFirstHandles(session);

                    if (selected.Count == 0)
                    {
                        return false;
                    }

                    foreach (string handle in selected)
                    {
                        if (request.Filter != null && !Accepted(session, request.Filter, handle))
                        {
                            continue;
                        }

                        if (request.Locked && OnLockedLayer(session, handle))
                        {
                            locked++;
                        }
                        else
                        {
                            taken.Add(handle);
                        }
                    }

                    session.Document.Selection.Clear();
                    session.RememberSelection(taken);

                    var said = new List<string>();

                    if (!request.Single)
                    {
                        said.Add((taken.Count + locked).ToString(CultureInfo.InvariantCulture) + " found");
                    }

                    if (locked > 0)
                    {
                        said.Add(
                            locked.ToString(CultureInfo.InvariantCulture)
                                + (locked == 1 ? " was" : " were")
                                + " on a locked layer."
                        );
                    }

                    session.WriteLispLines(said);
                    return true;
                });

            if (!any)
            {
                return null;
            }

            return taken.Count == 0 ? null : new LispSelectionSet(taken);
        }

        /// <summary>
        /// Notes on a set <c>ssget</c> gave how it was selected, for <c>ssnamex</c>: the method, the corners of a window, crossing
        /// or polygon (a window's four corners from the top left round, a polygon's points the other way round from the last)
        /// and the point of a pick. The Previous set has the method and corners of the set it is.
        /// </summary>
        private static object HowSelected(DrawingState state, Request request, object taken)
        {
            if (!(taken is LispSelectionSet set))
            {
                return taken;
            }

            switch (request.Mode)
            {
                case "PICK":
                    set.Method = 1;
                    set.PickPoint = new[] { request.Point.Value.X, request.Point.Value.Y, 0.0 };
                    break;
                case "W":
                case "C":
                    GeoPoint2 a = request.Point.Value;
                    GeoPoint2 b = request.Corner.Value;
                    double left = Math.Min(a.X, b.X);
                    double right = Math.Max(a.X, b.X);
                    double bottom = Math.Min(a.Y, b.Y);
                    double top = Math.Max(a.Y, b.Y);
                    set.Method = request.Mode == "W" ? 2 : 3;
                    set.Region = new[]
                    {
                        new[] { left, top, 0.0 },
                        new[] { right, top, 0.0 },
                        new[] { right, bottom, 0.0 },
                        new[] { left, bottom, 0.0 },
                    };
                    break;
                case "WP":
                case "CP":
                    var corners = new List<double[]>();

                    for (int i = request.Points.Count - 1; i >= 0; i--)
                    {
                        corners.Add(new[] { request.Points[i].X, request.Points[i].Y, 0.0 });
                    }

                    set.Method = request.Mode == "WP" ? 2 : 3;
                    set.Region = corners;
                    break;
                case "F":
                    set.Method = 4;
                    break;
                case "P" when state.LastSet != null:
                    set.Method = state.LastSet.Method;
                    set.Region = state.LastSet.Region;
                    set.PickPoint = state.LastSet.PickPoint;
                    break;
            }

            state.LastSet = set;
            return set;
        }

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
        /// AutoCAD 2021, probes e1 and e2 of C4b). An item is <c>(method name 0)</c>, the method as <see cref="LispSelectionSet.Method"/>
        /// numbers it, with <c>-1</c> after it for a window or crossing and the point <c>(0 (x y z))</c> that picked it for a pick;
        /// a window or crossing set gives the corners <c>(-1 (0 (x y z)) ...)</c> as a last item of the list, whichever item was
        /// asked for. nil for a set with no entity. AutoCAD gives the points a fence crossed an entity at after each
        /// entity of a fence set; here the item of a fence has none.
        /// </summary>
        private static object SsNameX(object[] a)
        {
            LispSelectionSet set = SetOf(a[0]);
            int index = a.Length > 1 && a[1] != null ? SelectionIndex(a[1]) : -1;

            if (set.Handles.Count == 0 || index >= set.Handles.Count)
            {
                return null;
            }

            var items = new List<object>();

            for (int i = 0; i < set.Handles.Count; i++)
            {
                if (index >= 0 && i != index)
                {
                    continue;
                }

                var item = new List<object> { set.Method, new LispEntityName(set.Handles[i]), 0 };

                if (set.Method == 2 || set.Method == 3)
                {
                    item.Add(-1);
                }
                else if (set.Method == 1 && set.PickPoint != null)
                {
                    item.Add(LispInterpreter.ListOf(new object[] { 0, PointList(set.PickPoint) }));
                }

                items.Add(LispInterpreter.ListOf(item));
            }

            if (set.Region != null && (set.Method == 2 || set.Method == 3))
            {
                var corners = new List<object> { -1 };

                foreach (double[] corner in set.Region)
                {
                    corners.Add(LispInterpreter.ListOf(new object[] { 0, PointList(corner) }));
                }

                items.Add(LispInterpreter.ListOf(corners));
            }

            return LispInterpreter.ListOf(items);
        }

        private static object PointList(double[] point) =>
            LispInterpreter.ListOf(new object[] { point[0], point[1], point[2] });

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
        private static object Taken(CadCommandSession session, List<string> handles)
        {
            if (handles.Count == 0)
            {
                return null;
            }

            session.RememberSelection(handles);
            return new LispSelectionSet(handles);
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
                    SetOrAdd(pairs, 42, wide);
                    SetOrAdd(pairs, 43, high);
                }

                if (!pairs.Exists(p => p.Key == 11))
                {
                    GeoVector3 direction = text.Direction;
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
                && LispEntityData
                    .Read(item.Parent.Groups, item.Parent.Type)
                    .Exists(p => p.Key == 70 && p.Value is int flags && (flags & 8) != 0)
            )
            {
                pairs.Add(LispEntityData.Pair(70, 32));
            }

            pairs = LispEntityData.Complete(
                item.Type,
                pairs,
                item.File.OwnerOf(item),
                inBlock ? null : space?.Name ?? "Model",
                space != null && !space.IsModel,
                layer
            );

            if (item.Type == "SEQEND" && item.Parent != null)
            {
                pairs.Add(LispEntityData.Pair(-2, new LispEntityName(item.Parent.Handle)));
            }

            return pairs;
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
                    foreach (string handle in AllUnfrozenInCurrentSpace(document))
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
                        if (request.Filter == null || Accepted(session, request.Filter, handle))
                        {
                            found.Add(handle);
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
                    var ring = new List<GeoPoint2>();

                    foreach (GeoPoint2 point in request.Points)
                    {
                        ring.Add(session.Ucs.ToWorld(point));
                    }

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

        /// <summary>The handles of every entity in the current space whose layer is not frozen (or VP-frozen), excluding paper viewport 1, the newest first.</summary>
        private static List<string> AllUnfrozenInCurrentSpace(CadDocument document)
        {
            var all = new List<string>();
            ISet<string> viewportFrozen = CadViewportSnap.FrozenIn(document.ActiveViewport);

            foreach (DxfItem item in Items(document.WorkingSpace.Block))
            {
                DxfEntity entity = DxfEntity.Of(item) as DxfEntity;

                if (
                    entity != null
                    && (
                        (entity is DxfViewport viewport && viewport.Number == 1)
                        || document.IsLayerFrozenInWorkingSpace(entity.Layer, viewportFrozen)
                    )
                )
                {
                    continue;
                }

                all.Add(item.Handle);
            }

            return CadCommandSession.SortHandlesByNumber(all, newestFirst: true);
        }

        /// <summary>The handles of every entity of every space, the newest first.</summary>
        private static List<string> Everything(CadDocument document)
        {
            var all = new List<string>();

            foreach (CadSpace space in document.Spaces)
            {
                foreach (DxfItem item in Items(space.Block))
                {
                    all.Add(item.Handle);
                }
            }

            return CadCommandSession.SortHandlesByNumber(all, newestFirst: true);
        }

        /// <summary>The object made last of those the current space can select (skipping off/frozen/VP-frozen layers and paper viewport 1, keeping hidden objects); null for none.</summary>
        private static string LastVisible(CadDocument document) => document.LastSelectableHandle();

        #endregion
    }
}
