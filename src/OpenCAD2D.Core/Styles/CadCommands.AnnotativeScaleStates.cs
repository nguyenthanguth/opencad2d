using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>
    /// The annotation scales of a TEXT, ATTRIB, ATTDEF, MTEXT, INSERT, multileader and hatch as <c>entget</c> and
    /// <c>entmod</c> have them in AutoCAD 2021 (accoreconsole): the groups each scale keeps are those of the current scale's
    /// context, a height and an MTEXT's width those of the record at that scale, and <c>entmod</c> writes what it changes into
    /// that context alone. A text 25 high at 1:10 lists 40 as 5 at 1:2, and given 7 there it is 35 at 1:10. A list given back
    /// unchanged writes nothing.
    /// </summary>
    internal static partial class CadCommands
    {
        private const string ScaleMarker = "AcDbAnnotScaleObjectContextData";
        private const string HatchMarker = "AcDbHatchObjectContextData";
        private const string HatchViews = "ACDB_ANNOTATIONSCALE_VIEW_COLLECTION";

        // The record's group and the context's group that holds it, of each kind.
        private static readonly int[][] TextContext =
        {
            new[] { 72, 70 },
            new[] { 50, 50 },
            new[] { 10, 10 },
            new[] { 20, 20 },
            new[] { 11, 11 },
            new[] { 21, 21 },
        };

        private static readonly int[][] MTextContext =
        {
            new[] { 10, 11 },
            new[] { 20, 21 },
            new[] { 30, 31 },
            new[] { 11, 10 },
            new[] { 21, 20 },
            new[] { 31, 30 },
            new[] { 71, 70 },
            new[] { 42, 42 },
            new[] { 43, 43 },
        };

        private static readonly int[][] InsertContext =
        {
            new[] { 10, 10 },
            new[] { 20, 20 },
            new[] { 30, 30 },
            new[] { 50, 50 },
            new[] { 41, 41 },
            new[] { 42, 42 },
            new[] { 43, 43 },
        };

        // The groups of a text that move its words at every scale.
        private static readonly int[] SharedPlacing = { 1, 2, 7, 40, 41, 51, 71, 73, 74, 210 };

        /// <summary>
        /// The groups of an object's record as <c>entget</c> lists them: those of the annotation scale of its space. The groups
        /// given, themselves, for an object that is not annotative, or shown at its default scale. A dimension's are those of
        /// its words and points; the only way in, so that no caller's static type picks another kind's rule.
        /// </summary>
        internal static IReadOnlyList<DxfTypedValue> ShownGroups(
            CadDocument document,
            DxfEntity entity,
            IReadOnlyList<DxfTypedValue> groups
        )
        {
            if (entity is DxfDimension dimension)
            {
                return ShownDimensionGroups(document, dimension, groups);
            }

            AnnotativeView view = AnnotativeView.Of(document, entity, groups);
            return view == null || view.RecordShows
                ? groups
                : view.Shown.Select(g => DxfTypedValue.Read(g.Key, g.Value)).ToList();
        }

        /// <summary>
        /// Writes into an object's record what the current annotation scale shows of it, for a change of one property of it made
        /// within <see cref="AtShownScale"/>: the rest then reads as <c>entmod</c> of the unchanged list would give it.
        /// </summary>
        internal static void GiveShown(CadDocument document, DxfEntity entity)
        {
            AnnotativeView view = AnnotativeView.Of(document, entity, entity.Item.Groups);

            if (view != null && !view.RecordShows)
            {
                entity.Item.File.ReplaceTail(entity.Item, 0, view.Shown);
            }
        }

        /// <summary>
        /// Makes a change of an object's record at the annotation scale of its space: what the context of that scale holds is
        /// written into it, and at a scale other than the default the record keeps its own there. True where the scale is not
        /// the default, so the words are placed already. A dimension is changed with what the context of the scale holds loaded
        /// into it, and what a scale holds for itself is written into that context alone, the record's part of the other scales
        /// put back; the change may draw the dimension, and the caller draws it again after. False for a dimension.
        /// </summary>
        internal static bool AtShownScale(CadDocument document, DxfEntity entity, Action change)
        {
            if (entity is DxfDimension dimension)
            {
                AtShownDimensionScale(document, dimension, change);
                return false;
            }

            AnnotativeView view = AnnotativeView.Of(document, entity, entity.Item.Groups);

            if (view == null)
            {
                change();
                return false;
            }

            change();
            DxfItem item = entity.Item;
            List<KeyValuePair<int, string>> written = AnnotativeView.Pairs(item.File.TailOf(item, 0));
            List<KeyValuePair<int, string>> record = view.Split(written);

            if (!view.RecordShows)
            {
                item.File.ReplaceTail(item, 0, record);
            }

            view.Write(document, entity);
            return !view.IsDefault;
        }

        /// <summary>
        /// Places an annotative text's words at every scale it has, for a text whose font is not found: the library's setters
        /// place a measured one at each, and the picture it is placed by is that of one scale.
        /// </summary>
        private static void PlaceAtEveryScale(CadDocument document, DxfDBText text)
        {
            if (text.ExtensionDictionary != null && text.Annotative == DxfAnnotativeStates.True)
            {
                AnnotativeView.PlaceAt(document, text, ReadAnnotationScaleContexts(text));
            }
        }

        /// <summary>An annotative object with a context for the current scale: what it shows there, and where a change goes.</summary>
        private sealed class AnnotativeView
        {
            private string _type;
            private DxfEntity _entity;
            private List<AnnotationScaleContextInfo> _contexts;
            private AnnotationScaleContextInfo _current;
            private double _factor = 1.0;
            private List<KeyValuePair<int, string>> _raw;

            // What Split leaves for Write: the values for the current context.
            private readonly Dictionary<int, string> _values = new Dictionary<int, string>();
            private List<KeyValuePair<int, string>> _region;
            private bool _placed;

            /// <summary>Whether the current scale is the default one, whose values the record holds too.</summary>
            internal bool IsDefault => _current.IsDefault;

            /// <summary>
            /// Whether the record says what <c>entget</c> lists: at the default scale, but for a hatch, whose record AutoCAD
            /// 2021 saves with the lines of the scale current then (a file of 1:10 and 1:2 saved at 1:2 has the lines of 1:2).
            /// </summary>
            internal bool RecordShows => IsDefault && _type != "HATCH";

            /// <summary>Whether the change moves the words at every scale.</summary>
            internal bool SharedPlaced { get; private set; }

            /// <summary>The record's groups as the current scale shows them.</summary>
            internal List<KeyValuePair<int, string>> Shown { get; private set; }

            internal static AnnotativeView Of(
                CadDocument document,
                DxfEntity entity,
                IReadOnlyList<DxfTypedValue> groups
            )
            {
                string type = entity.Item.Type;

                if (
                    type != "TEXT"
                    && type != "ATTRIB"
                    && type != "ATTDEF"
                    && type != "MTEXT"
                    && type != "INSERT"
                    && type != "MULTILEADER"
                    && type != "HATCH"
                )
                {
                    return null;
                }

                // Contexts hang from an extension dictionary: asked first, as reading whether an object is annotative costs more.
                if (entity.ExtensionDictionary == null || entity.Annotative != DxfAnnotativeStates.True)
                {
                    return null;
                }

                List<AnnotationScaleContextInfo> contexts = ReadAnnotationScaleContexts(entity);
                int at = contexts.Count == 0 ? -1 : CurrentIndex(document, contexts);

                if (at < 0)
                {
                    return null;
                }

                var view = new AnnotativeView
                {
                    _type = type,
                    _entity = entity,
                    _contexts = contexts,
                    _current = contexts[at],
                    _raw = Pairs(groups),
                };
                view.Show(document);
                return view;
            }

            internal static List<KeyValuePair<int, string>> Pairs(IEnumerable<DxfTypedValue> groups) =>
                groups.Select(g => new KeyValuePair<int, string>(g.TypeCode, g.Value)).ToList();

            private int[][] Map =>
                _type == "MTEXT" ? MTextContext
                : _type == "INSERT" ? InsertContext
                : _type == "MULTILEADER" || _type == "HATCH" ? null
                : TextContext;

            private void Show(CadDocument document)
            {
                Shown = new List<KeyValuePair<int, string>>(_raw);

                // The record is the default context's.
                if (RecordShows)
                {
                    return;
                }

                DxfAnnotationScale scale = DxfObjectContextCollection
                    .Scales(document.Database)
                    .FirstOrDefault(s =>
                        string.Equals(s.Handle, _current.ScaleHandle, StringComparison.OrdinalIgnoreCase)
                    );

                if (scale != null && _entity.TryFactorAt(scale, true, out double factor))
                {
                    _factor = factor;
                }

                if (_type == "MULTILEADER")
                {
                    ReplaceRegion(Shown, ReadMLeaderContextData(_current.Item), MLeaderRegion(Shown));
                    return;
                }

                if (_type == "HATCH")
                {
                    List<KeyValuePair<int, string>> lines = Pairs(_current.Item.File.ObjectGroupsOf(_current.Item));
                    (int from, int to) = LinesRegion(lines, HatchMarker);

                    if (from >= 0)
                    {
                        ReplaceRegion(Shown, lines.GetRange(from, to - from), LinesRegion(Shown, null));
                    }

                    return;
                }

                Dictionary<int, string> held = ReadContextValues(
                    _current.Item,
                    ScaleMarker,
                    Map.Select(m => m[1]).ToArray()
                );

                // An MTEXT whose record leaves its direction out, or has a rotation (50) for it, takes all three of the context.
                if (_type == "MTEXT" && At(Shown, 11) < 0 && held.ContainsKey(10))
                {
                    int place = At(Shown, 50);

                    if (place >= 0)
                    {
                        Shown.RemoveAt(place);
                    }
                    else
                    {
                        place = At(Shown, 7) is int style && style >= 0 ? style + 1 : At(Shown, 40) + 1;
                    }

                    Shown.InsertRange(
                        place,
                        new[] { 10, 20, 30 }.Select(code => new KeyValuePair<int, string>(
                            code + 1,
                            held.TryGetValue(code, out string part) ? part : "0.0"
                        ))
                    );
                }

                foreach (int[] pair in Map)
                {
                    if (held.TryGetValue(pair[1], out string value))
                    {
                        Set(Shown, pair[0], value);
                    }
                }

                if (_type != "INSERT")
                {
                    Scale(Shown, 40, _factor);
                }

                if (_type == "MTEXT")
                {
                    Scale(Shown, 41, _factor);
                }
            }

            /// <summary>
            /// The groups to write to the record, of those the object is to show: what the context of a scale other than the
            /// default keeps is left to <see cref="Write"/>, and the record stays as it was there.
            /// </summary>
            internal List<KeyValuePair<int, string>> Split(List<KeyValuePair<int, string>> written)
            {
                var record = new List<KeyValuePair<int, string>>(written);
                SharedPlaced = SharedPlacing.Any(code => Differs(written, code));

                if (_type == "MULTILEADER" || _type == "HATCH")
                {
                    Func<List<KeyValuePair<int, string>>, (int, int)> region =
                        _type == "HATCH"
                            ? g => LinesRegion(g, null)
                            : (Func<List<KeyValuePair<int, string>>, (int, int)>)MLeaderRegion;
                    (int from, int to) = region(written);
                    (int was, int until) = region(Shown);

                    if (from < 0 || was < 0)
                    {
                        return record;
                    }

                    List<KeyValuePair<int, string>> now = written.GetRange(from, to - from);

                    if (!Same(now, Shown.GetRange(was, until - was)))
                    {
                        _region = now;
                    }

                    // Nothing changed leaves the record's as they were, whatever scale they are of.
                    if (!IsDefault || _region == null)
                    {
                        (int own, int end) = region(_raw);

                        if (own >= 0)
                        {
                            ReplaceRegion(record, _raw.GetRange(own, end - own), (from, to));
                        }
                    }

                    return record;
                }

                // A rotation given to an MTEXT is its direction.
                var given = new List<KeyValuePair<int, string>>(written);
                int rotation = At(given, 50);

                if (_type == "MTEXT" && rotation >= 0 && At(given, 11) < 0)
                {
                    double angle = Number(given[rotation].Value) * Math.PI / 180.0;
                    given.Add(new KeyValuePair<int, string>(11, Text(Math.Cos(angle))));
                    given.Add(new KeyValuePair<int, string>(21, Text(Math.Sin(angle))));
                }

                foreach (int[] pair in Map)
                {
                    int at = At(given, pair[0]);

                    if (at >= 0 && Differs(given, pair[0]))
                    {
                        _values[pair[1]] = given[at].Value;
                    }
                }

                _placed = _values.Count > 0;

                // AutoCAD 2021 writes a width given to an annotative MTEXT to the context, and lists the record's.
                if (_type == "MTEXT" && Differs(written, 41))
                {
                    _values[40] = written[At(written, 41)].Value;
                    Restore(record, 41);
                }

                if (IsDefault)
                {
                    return record;
                }

                foreach (int[] pair in Map)
                {
                    Restore(record, pair[0]);
                }

                // A text's contexts hold its points flat; their third numbers go and come with them in the record.
                if (Map == TextContext)
                {
                    Restore(record, 30);
                    Restore(record, 31);
                }

                if (_type == "MTEXT" && At(_raw, 50) >= 0 && At(_raw, 11) < 0)
                {
                    Restore(record, 50);
                }

                if (_type != "INSERT")
                {
                    Height(record, written, 40);
                }

                if (_type == "MTEXT")
                {
                    Restore(record, 41);
                }

                return record;
            }

            /// <summary>
            /// Writes what <see cref="Split"/> kept into the context of the current scale, the record having been written. The
            /// words of a justified text are placed again at each scale the change moves them at.
            /// </summary>
            internal void Write(CadDocument document, DxfEntity target)
            {
                if (_type == "MULTILEADER" && _region != null)
                {
                    ReplaceMLeaderContextData(_current.Item, _region);
                    return;
                }

                if (_type == "HATCH" && _region != null)
                {
                    WriteLines(_current, _region);

                    List<AnnotationScaleContextInfo> views = ReadAnnotationScaleContexts(_entity, HatchViews);
                    int view = views.Count == 0 ? -1 : CurrentIndex(document, views);

                    // The view of another scale keeps its own lines.
                    if (
                        view >= 0
                        && string.Equals(
                            views[view].ScaleHandle,
                            _current.ScaleHandle,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    {
                        WriteLines(views[view], _region);
                    }

                    return;
                }

                if (!(target is DxfDBText text))
                {
                    if (_values.Count > 0)
                    {
                        WriteContextValues(_current.Item, ScaleMarker, _values);
                    }

                    return;
                }

                if (_values.Count > 0)
                {
                    WriteContextValues(_current.Item, ScaleMarker, _values);
                }

                if (!(_placed || SharedPlaced))
                {
                    return;
                }

                // A change of the words or their height moves the record's justified words too.
                if (!IsDefault && SharedPlaced)
                {
                    LispDrawing.AlignText(document, text);
                }

                PlaceAgain(document, text);
            }

            private void PlaceAgain(CadDocument document, DxfDBText text)
            {
                PlaceAt(document, text, SharedPlaced ? _contexts : new List<AnnotationScaleContextInfo> { _current });
            }

            /// <summary>Places a justified text's words at each of its contexts given, the record left as it is.</summary>
            internal static void PlaceAt(CadDocument document, DxfDBText text, List<AnnotationScaleContextInfo> moved)
            {
                var stands = moved.Select(c => (Context: c, Stand: TextStand.Read(document, text, c))).ToList();

                // The record may be left on its baseline where the scale's own context is not.
                if (text.VerticalMode == 0 && stands.All(s => s.Stand.IsLeft))
                {
                    return;
                }

                List<KeyValuePair<int, string>> record = Pairs(text.Item.File.TailOf(text.Item, 0));
                var placed = new List<(DxfItem Context, DxfDBText Words)>();

                foreach (var (context, stand) in stands)
                {
                    stand.Give(text, stand.Height, stand.WidthFactor);
                    LispDrawing.AlignText(document, text);
                    placed.Add((context.Item, (DxfDBText)text.Clone()));
                    text.Item.File.ReplaceTail(text.Item, 0, record);
                }

                // Last, for a setter of the library writes into the context of the current scale.
                placed.ForEach(p => WriteTextContext(p.Context, p.Words));
            }

            private static void WriteLines(AnnotationScaleContextInfo context, List<KeyValuePair<int, string>> lines)
            {
                DxfItem item = context.Item;
                List<KeyValuePair<int, string>> tail = Pairs(item.File.TailOf(item, 0));
                (int from, int to) = LinesRegion(tail, HatchMarker);

                if (from >= 0)
                {
                    ReplaceRegion(tail, lines, (from, to));
                    item.File.ReplaceTail(item, 0, tail);
                }
            }

            // A height given at a scale other than the default is the record's at that scale.
            private void Height(
                List<KeyValuePair<int, string>> record,
                List<KeyValuePair<int, string>> written,
                int code
            )
            {
                int at = At(record, code);

                if (at < 0)
                {
                    return;
                }

                if (Differs(written, code))
                {
                    // Found in each by its code: the two lists need not hold their groups in the same places.
                    double given = Number(written[At(written, code)].Value);
                    record[at] = new KeyValuePair<int, string>(code, Text(given / _factor));
                }
                else
                {
                    Restore(record, code);
                }
            }

            // Whether the groups given hold another number at a code than the object showed.
            private bool Differs(List<KeyValuePair<int, string>> given, int code)
            {
                int at = At(given, code);
                int was = At(Shown, code);

                if (at < 0 || was < 0)
                {
                    // A group left out is what it is by default: nought, and 1 for a factor.
                    double otherwise = _type == "INSERT" && code >= 41 && code <= 43 ? 1.0 : 0.0;
                    return (at >= 0 && Number(given[at].Value) != otherwise)
                        || (was >= 0 && Number(Shown[was].Value) != otherwise);
                }

                return !Equal(code, given[at].Value, Shown[was].Value);
            }

            // Whether two values of a group are the same one. A number through a list and back is off in its last digits, a
            // turn (50, 51, 53: degrees in a record) by a whole one too: -1 comes back as 359.
            private static bool Equal(int code, string a, string b)
            {
                if (
                    !double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                    || !double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
                )
                {
                    return string.Equals(a.Trim(), b.Trim(), StringComparison.Ordinal);
                }

                double apart = code >= 50 && code <= 53 ? Math.IEEERemainder(x - y, 360.0) : x - y;
                return Math.Abs(apart) <= Tolerance.Default.EqualVector * Math.Max(1.0, Math.Abs(x));
            }

            private void Restore(List<KeyValuePair<int, string>> record, int code)
            {
                int at = At(record, code);
                int own = At(_raw, code);

                if (own < 0)
                {
                    if (at >= 0)
                    {
                        record.RemoveAt(at);
                    }
                }
                else if (at >= 0)
                {
                    record[at] = _raw[own];
                }
                else
                {
                    Set(record, code, _raw[own].Value);
                }
            }

            // The first group of a code among the entity's own, before an embedded object or xdata; -1 where it has none.
            private static int At(List<KeyValuePair<int, string>> groups, int code)
            {
                for (int i = 0; i < groups.Count && groups[i].Key != 101 && groups[i].Key < 1000; i++)
                {
                    if (groups[i].Key == code)
                    {
                        return i;
                    }
                }

                return -1;
            }

            // Sets a group, putting one the record leaves out after the group it follows.
            private static void Set(List<KeyValuePair<int, string>> groups, int code, string value)
            {
                int at = At(groups, code);
                var group = new KeyValuePair<int, string>(code, value);

                if (at >= 0)
                {
                    groups[at] = group;
                    return;
                }

                if (value.Trim().Trim('0', '.', '-').Length == 0)
                {
                    return;
                }

                int[] follows =
                    code % 10 == 0 && code < 40 ? new[] { code - 10 }
                    : code >= 20 && code < 40 ? new[] { code - 10 }
                    : code == 11 ? new[] { 7, 1, 40 }
                    : new[] { code - 1, 30, 20, 40 };
                int after = follows.Select(f => At(groups, f)).FirstOrDefault(i => i >= 0);

                if (after > 0)
                {
                    groups.Insert(after + 1, group);
                }
            }

            private static void Scale(List<KeyValuePair<int, string>> groups, int code, double factor)
            {
                int at = At(groups, code);

                if (at >= 0)
                {
                    groups[at] = new KeyValuePair<int, string>(code, Text(Number(groups[at].Value) * factor));
                }
            }

            private static double Number(string text) =>
                double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : 0.0;

            private static string Text(double value) => value.ToString("R", CultureInfo.InvariantCulture);

            // The groups of a multileader's context data, between its braces.
            private static (int, int) MLeaderRegion(List<KeyValuePair<int, string>> groups)
            {
                int from = groups.FindIndex(g => g.Key == 300 && g.Value.Trim() == "CONTEXT_DATA{");

                if (from < 0)
                {
                    return (-1, -1);
                }

                int to = groups.FindIndex(from + 1, g => g.Key == 301);
                return to < 0 ? (-1, -1) : (from + 1, to);
            }

            // The pattern lines of a hatch: 78 and the groups of its lines, after the marker given.
            private static (int, int) LinesRegion(List<KeyValuePair<int, string>> groups, string marker)
            {
                int start = marker == null ? 0 : groups.FindIndex(g => g.Key == 100 && g.Value.Trim() == marker);
                int from = start < 0 ? -1 : groups.FindIndex(start, g => g.Key == 78);

                if (from < 0)
                {
                    return (-1, -1);
                }

                int to = from + 1;

                while (to < groups.Count && groups[to].Key is 53 or 43 or 44 or 45 or 46 or 79 or 49)
                {
                    to++;
                }

                return (from, to);
            }

            private static void ReplaceRegion(
                List<KeyValuePair<int, string>> groups,
                List<KeyValuePair<int, string>> with,
                (int From, int To) region
            )
            {
                if (region.From >= 0 && with.Count > 0)
                {
                    groups.RemoveRange(region.From, region.To - region.From);
                    groups.InsertRange(region.From, with);
                }
            }

            private static bool Same(List<KeyValuePair<int, string>> a, List<KeyValuePair<int, string>> b) =>
                a.Count == b.Count
                && a.Zip(b, (x, y) => x.Key == y.Key && Equal(x.Key, x.Value, y.Value)).All(equal => equal);
        }
    }
}
