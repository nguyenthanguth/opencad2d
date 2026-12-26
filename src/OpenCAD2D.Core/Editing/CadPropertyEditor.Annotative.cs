using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The rows of an annotative object, written to the scales AutoCAD 2021's palette writes them to (probed in its console,
    /// package an2, on objects at 1:1, the default, and 1:2).
    /// </summary>
    public static partial class CadPropertyEditor
    {
        private const string HatchRecordMarker = "AcDbHatch";
        private const string HatchContextMarker = "AcDbHatchObjectContextData";

        /// <summary>The name <see cref="WriteHatchScales"/> is given for the pattern MATCHPROP lays on a hatch.</summary>
        internal const string MatchedPattern = "Match Properties";

        /// <summary>
        /// Writes a row of an annotative object that each scale keeps for itself, or that leaves the object not annotative; false
        /// for any other row or object, which the caller writes.
        /// </summary>
        private static bool WriteAnnotative(
            CadDocument document,
            string label,
            string value,
            DxfEntity entity,
            Action<DxfEntity> each
        )
        {
            if (entity.Annotative != DxfAnnotativeStates.True)
            {
                return false;
            }

            if (LeavesAnnotative(document.Database, label, value, entity))
            {
                EndAnnotative(document, label, entity, each);
                return true;
            }

            switch (entity)
            {
                case DxfDBText text when IsShownTextRow(document, text, label):
                    return WriteShownText(document, text, label, each);
                case DxfHatch hatch when IsHatchLinesRow(label):
                    WriteHatchScales(document, hatch, label, each);
                    return true;
                case DxfDBText text when label == "Position X" || label == "Position Y":
                    return Number(value, out double at) && WriteTextPosition(document, text, label, at);
                case DxfDimension dimension
                    when label == "Text position X" || label == "Text position Y" || label == "Text rotation":
                    return WriteDimensionWords(document, dimension, label, each);
                default:
                    return false;
            }
        }

        /// <summary>
        /// Whether a row makes an annotative object not annotative: another style, which is not annotative, for a text, a
        /// dimension or a multileader, or Annotative set to No on a text or a multileader.
        /// </summary>
        private static bool LeavesAnnotative(DxfDatabase db, string label, string value, DxfEntity entity)
        {
            string name = value?.Trim() ?? string.Empty;

            if (label == "Annotative")
            {
                return (entity is DxfDBText || entity is DxfMText || entity is DxfMLeader)
                    && string.Equals(name, "No", StringComparison.OrdinalIgnoreCase);
            }

            if (entity is DxfMLeader mleader && label == "Multileader style")
            {
                DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(db, name);
                return style != null
                    && !string.Equals(mleader.MLeaderStyle, name, StringComparison.OrdinalIgnoreCase)
                    && style.Annotative != DxfAnnotativeStates.True;
            }

            if ((entity is DxfDBText || entity is DxfMText) && label == "Style")
            {
                string now = entity is DxfMText mtext ? mtext.TextStyleName : ((DxfDBText)entity).TextStyleName;
                return db.TextStyleTable.Has(name)
                    && !string.Equals(now, name, StringComparison.OrdinalIgnoreCase)
                    && db.TextStyleTable[name].Annotative != DxfAnnotativeStates.True;
            }

            return entity is DxfDimension dimension
                && label == "Dim style"
                && db.DimStyleTable.Has(name)
                && !string.Equals(dimension.DimensionStyleName, name, StringComparison.OrdinalIgnoreCase)
                && db.DimStyleTable[name].Annotative != DxfAnnotativeStates.True;
        }

        /// <summary>
        /// The object left as the current scale shows it, its contexts taken off, then given its style; a dimension takes the
        /// overall scale of that style and no longer the one of its last scale, its overrides taken away with the old style. A multileader given another style is left as
        /// its default scale shows it, which its record holds, as AutoCAD 2021 leaves it.
        /// </summary>
        private static void EndAnnotative(CadDocument document, string label, DxfEntity entity, Action<DxfEntity> each)
        {
            // A dimension's words and line are read while its contexts are still its own, and given to it once they are not.
            Action shown = null;

            if (entity is DxfDimension before)
            {
                shown = CadCommands.TakeShownDimension(document, before, false);
            }
            else if (!(entity is DxfMLeader) || label == "Annotative")
            {
                CadCommands.TakeShownRepresentation(document, entity);
            }

            CadCommands.SetAnnotative(document.Database, entity, false);
            shown?.Invoke();
            each(entity);

            // Its new style has taken the overrides, the overall scale of its last scale among them.
            if (entity is DxfDimension dimension)
            {
                CadCommands.Redraw(dimension);
            }
        }

        /// <summary>
        /// A position of an annotative TEXT of several scales, moved at the current one alone: probed, X set to 30 at 1:2 writes
        /// the context of 1:2 and leaves the record and the context of 1:1.
        /// </summary>
        private static bool WriteTextPosition(CadDocument document, DxfDBText text, string label, double value)
        {
            List<CadCommands.AnnotationScaleContextInfo> contexts = CadCommands.ReadAnnotationScaleContexts(text);

            if (
                !(
                    CadCommands.CurrentContext(document, text, contexts)
                    is CadCommands.AnnotationScaleContextInfo current
                )
            )
            {
                return false;
            }

            DxfDBText shown = CadCommands.ShownText(document, text);
            GeoPoint3 at = shown.Position;
            GeoVector3 by =
                label == "Position X" ? new GeoVector3(value - at.X, 0.0, 0.0) : new GeoVector3(0.0, value - at.Y, 0.0);

            // The record holds the default's representation: it moves with the default's alone, the contexts left as they are.
            if (current.IsDefault)
            {
                List<Kept> kept = contexts.Select(c => new Kept(c.Item)).ToList();
                Shift(text, by.X, by.Y, by.Z);
                kept.ForEach(k => k.Restore());
            }

            CadCommands.MoveTextContext(
                current.Item,
                new DxfOcsTransform.Axes(text.Normal).FromWorld(by),
                !shown.IsDefaultAlignment
            );
            return true;
        }

        /// <summary>
        /// The words of an annotative dimension of several scales moved or turned at the current one alone: the record is given
        /// what that scale's context holds, its words and its line, the row written and every picture drawn, and then the other
        /// scales' contexts and pictures are put back, the record too where the current scale is not the default. The scale
        /// keeps the place given to the words, not their middle as drawn: a line above which the words stand, moved through
        /// their point by X, stays there however often X is written. A rotation goes to the record as well, as AutoCAD writes
        /// it (53), its place left.
        /// </summary>
        private static bool WriteDimensionWords(
            CadDocument document,
            DxfDimension dimension,
            string label,
            Action<DxfEntity> each
        )
        {
            List<CadCommands.AnnotationScaleContextInfo> contexts = CadCommands.ReadAnnotationScaleContexts(dimension);

            if (
                !(
                    CadCommands.CurrentContext(document, dimension, contexts)
                    is CadCommands.AnnotationScaleContextInfo current
                )
            )
            {
                return false;
            }

            List<Kept> others = Keep(contexts, current);
            var pictures = dimension
                .DimensionPictures()
                .Where(p => !string.Equals(p.Scale.Handle, current.ScaleHandle, StringComparison.OrdinalIgnoreCase))
                .Select(p => new
                {
                    p.Block,
                    Parts = p.Block.Where(e => !e.IsErased).Select(e => (DxfEntity)e.Clone()).ToList(),
                })
                .ToList();
            Kept? record = current.IsDefault ? (Kept?)null : new Kept(dimension.Item);

            if (record != null)
            {
                CadCommands.TakeShownDimension(document, dimension, label != "Text rotation")?.Invoke();
            }

            // An ordinate's leader ends as far from its words after they move as before, as AutoCAD 2021 keeps it.
            var ordinate = dimension as DxfOrdinateDimension;
            GeoPoint3 leader = ordinate?.LeaderEndPoint ?? default(GeoPoint3);
            GeoPoint3 stood = CadCommands.ShownWords(document, dimension)?.At ?? dimension.TextPosition;

            each(dimension);
            double rotation = dimension.TextRotation;

            if (ordinate != null && !dimension.UsingDefaultTextPosition)
            {
                ordinate.LeaderEndPoint = leader + (dimension.TextPosition - stood);
                CadCommands.Redraw(dimension);
            }

            if (!dimension.UsingDefaultTextPosition)
            {
                CadCommands.WriteContextWords(current.Item, dimension);
            }

            others.ForEach(o => o.Restore());

            foreach (var picture in pictures)
            {
                foreach (DxfEntity drawn in picture.Block.ToList())
                {
                    drawn.Erase();
                }

                picture.Parts.ForEach(part => picture.Block.AppendEntity(part));
            }

            if (record != null)
            {
                record.Value.Restore();

                if (label == "Text rotation")
                {
                    dimension.TextRotation = rotation;
                }
            }

            return true;
        }

        /// <summary>The groups of a record or a context as they stood, to be put back.</summary>
        private readonly struct Kept
        {
            private readonly DxfItem _item;
            private readonly List<KeyValuePair<int, string>> _groups;

            internal Kept(DxfItem item)
            {
                _item = item;
                _groups = Pairs(item.File.TailOf(item, 0));
            }

            internal void Restore() => _item.File.ReplaceTail(_item, 0, _groups);
        }

        private static List<Kept> Keep(
            List<CadCommands.AnnotationScaleContextInfo> contexts,
            CadCommands.AnnotationScaleContextInfo current
        ) => contexts.Where(c => c.Item != current.Item).Select(c => new Kept(c.Item)).ToList();

        private static List<KeyValuePair<int, string>> Pairs(IEnumerable<DxfTypedValue> groups) =>
            groups.Select(g => new KeyValuePair<int, string>(g.TypeCode, g.Value)).ToList();

        /// <summary>Whether a row of a hatch changes its pattern lines, which each scale keeps at its own size.</summary>
        private static bool IsHatchLinesRow(string label) =>
            label == "Type"
            || label == "Pattern name"
            || label == "Angle"
            || label == "Scale"
            || label == "Spacing"
            || label == "Double"
            || label == "Origin X"
            || label == "Origin Y";

        /// <summary>
        /// A row of an annotative hatch's pattern, written into the context of every scale at that scale's size, into the view
        /// context of the current one, and into the record as the current scale has it: probed, ANSI31 at 1:1 and 1:2 given a
        /// pattern scale of 2 has its lines 0.25 and 0.5 apart in the two contexts, and the record takes those of the current.
        /// The origin is a place of the drawing and is the same in all.
        /// </summary>
        internal static void WriteHatchScales(
            CadDocument document,
            DxfHatch hatch,
            string label,
            Action<DxfEntity> each
        )
        {
            List<CadCommands.AnnotationScaleContextInfo> contexts = CadCommands.ReadAnnotationScaleContexts(hatch);
            var lines = contexts.Select(c => LineGroups(c.Item, HatchContextMarker, out _)).ToList();
            var written = new List<List<KeyValuePair<int, string>>>();

            if (label == "Type" || label == "Pattern name" || label == MatchedPattern)
            {
                List<KeyValuePair<int, string>> original = LineGroups(hatch.Item, HatchRecordMarker, out _);
                int shown = CadCommands.CurrentIndex(document, contexts);

                // A new pattern, angle or scale is laid from the lines at their own size, not at that of the scale shown.
                if (shown >= 0)
                {
                    LayAtOwnSize(hatch, contexts[shown].Item);
                }

                List<KeyValuePair<int, string>> before = LineGroups(hatch.Item, HatchRecordMarker, out _);
                each(hatch);
                List<KeyValuePair<int, string>> laid = LineGroups(hatch.Item, HatchRecordMarker, out _);

                // A pattern of no lines, or one the hatch had already, leaves the contexts as they are.
                if (LineCount(laid) == 0)
                {
                    return;
                }

                if (laid.SequenceEqual(before))
                {
                    ReplaceLines(hatch.Item, HatchRecordMarker, original);
                    return;
                }

                for (int i = 0; i < contexts.Count; i++)
                {
                    written.Add(Scaled(laid, Factor(contexts[i].Item), Origin(laid), Origin(lines[i])));
                }
            }
            else
            {
                // The row is written on a copy that holds each scale's lines in turn, which turns, scales or moves them.
                var original = (DxfHatch)hatch.Clone();

                for (int i = 0; i < contexts.Count; i++)
                {
                    var copy = (DxfHatch)original.Clone();
                    ReplaceLines(copy.Item, HatchRecordMarker, lines[i]);
                    each(copy);
                    List<KeyValuePair<int, string>> row = LineGroups(copy.Item, HatchRecordMarker, out _);

                    // Spacing and Double lay the lines again from the one spacing of the record: each scale has them at its size.
                    if (label == "Spacing" || label == "Double")
                    {
                        row = Scaled(row, Factor(contexts[i].Item), Origin(row), Origin(row));
                    }

                    written.Add(row);
                }

                each(hatch);
            }

            if (contexts.Count == 0)
            {
                return;
            }

            int current = Math.Max(0, CadCommands.CurrentIndex(document, contexts));
            double angle = hatch.PatternAngle;

            for (int i = 0; i < contexts.Count; i++)
            {
                ReplaceLines(contexts[i].Item, HatchContextMarker, written[i]);

                if (label == "Angle" || label == MatchedPattern)
                {
                    WriteDirection(contexts[i].Item, angle);
                }
            }

            ReplaceLines(hatch.Item, HatchRecordMarker, written[current]);

            foreach (
                CadCommands.AnnotationScaleContextInfo view in CadCommands.ReadAnnotationScaleContexts(
                    hatch,
                    "ACDB_ANNOTATIONSCALE_VIEW_COLLECTION"
                )
            )
            {
                if (string.Equals(view.ScaleHandle, contexts[current].ScaleHandle, StringComparison.OrdinalIgnoreCase))
                {
                    ReplaceLines(view.Item, HatchContextMarker, written[current]);
                }
            }
        }

        /// <summary>Moves the lines every annotation scale of a hatch holds, and those of its views, by one displacement.</summary>
        internal static void ShiftHatchScales(DxfHatch hatch, double dx, double dy)
        {
            IEnumerable<CadCommands.AnnotationScaleContextInfo> contexts = CadCommands
                .ReadAnnotationScaleContexts(hatch)
                .Concat(CadCommands.ReadAnnotationScaleContexts(hatch, "ACDB_ANNOTATIONSCALE_VIEW_COLLECTION"));

            foreach (CadCommands.AnnotationScaleContextInfo context in contexts.ToList())
            {
                List<KeyValuePair<int, string>> lines = LineGroups(context.Item, HatchContextMarker, out _);

                if (lines.Count == 0)
                {
                    continue;
                }

                GeoPoint2 at = Origin(lines);
                ReplaceLines(
                    context.Item,
                    HatchContextMarker,
                    Scaled(lines, 1.0, at, new GeoPoint2(at.X + dx, at.Y + dy))
                );
            }
        }

        /// <summary>Turns the lines every annotation scale of a hatch holds, and those of its views, each about its own origin.</summary>
        internal static void TurnHatchScales(DxfHatch hatch, double angle)
        {
            IEnumerable<CadCommands.AnnotationScaleContextInfo> contexts = CadCommands
                .ReadAnnotationScaleContexts(hatch)
                .Concat(CadCommands.ReadAnnotationScaleContexts(hatch, "ACDB_ANNOTATIONSCALE_VIEW_COLLECTION"));
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);

            foreach (CadCommands.AnnotationScaleContextInfo context in contexts.ToList())
            {
                List<KeyValuePair<int, string>> lines = LineGroups(context.Item, HatchContextMarker, out _);

                if (lines.Count == 0)
                {
                    continue;
                }

                GeoPoint2 at = Origin(lines);

                for (int i = 0; i < lines.Count; i++)
                {
                    int code = lines[i].Key;

                    if (code == 53)
                    {
                        double turned = (Read(lines[i].Value) + angle * 180.0 / Math.PI) % 360.0;
                        lines[i] = Line(code, turned < 0.0 ? turned + 360.0 : turned);
                    }
                    else if (code == 43 || code == 45)
                    {
                        // The pair (43, 44) is a point, turned about the origin; (45, 46) a step, turned alone.
                        double cx = code == 43 ? at.X : 0.0;
                        double cy = code == 43 ? at.Y : 0.0;
                        double x = Read(lines[i].Value) - cx;
                        double y = Read(lines[i + 1].Value) - cy;
                        lines[i] = Line(code, cx + x * cos - y * sin);
                        lines[i + 1] = Line(lines[i + 1].Key, cy + x * sin + y * cos);
                        i++;
                    }
                }

                ReplaceLines(context.Item, HatchContextMarker, lines);
            }
        }

        private static KeyValuePair<int, string> Line(int code, double value) =>
            new KeyValuePair<int, string>(code, value.ToString("R", CultureInfo.InvariantCulture));

        /// <summary>
        /// A hatch as MATCHPROP reads it: itself, or a copy with its pattern lines at their own size where it is annotative, for
        /// its record holds them at the size of the scale shown.
        /// </summary>
        internal static DxfHatch AtOwnSize(CadDocument document, DxfHatch hatch)
        {
            List<CadCommands.AnnotationScaleContextInfo> contexts = CadCommands.ReadAnnotationScaleContexts(hatch);
            int shown = CadCommands.CurrentIndex(document, contexts);

            if (hatch.Annotative != DxfAnnotativeStates.True || shown < 0)
            {
                return hatch;
            }

            var copy = (DxfHatch)hatch.Clone();
            LayAtOwnSize(copy, contexts[shown].Item);
            return copy;
        }

        private static void LayAtOwnSize(DxfHatch hatch, DxfItem context)
        {
            List<KeyValuePair<int, string>> lines = LineGroups(context, HatchContextMarker, out _);
            GeoPoint2 origin = Origin(lines);
            ReplaceLines(hatch.Item, HatchRecordMarker, Scaled(lines, 1.0 / Factor(context), origin, origin));
        }

        /// <summary>
        /// The pattern lines of a record or a context, from the count (78) after the marker given to the last group of the lines,
        /// and where they start among its groups; none, at -1, where it holds no count.
        /// </summary>
        private static List<KeyValuePair<int, string>> LineGroups(DxfItem item, string marker, out int start)
        {
            List<DxfTypedValue> groups = item.File.TailOf(item, 0);
            bool inside = false;
            start = -1;

            for (int i = 0; i < groups.Count && start < 0; i++)
            {
                if (groups[i].TypeCode == 100)
                {
                    inside = groups[i].Value.Trim() == marker;
                }
                else if (inside && groups[i].TypeCode == 78)
                {
                    start = i;
                }
            }

            if (start < 0)
            {
                return new List<KeyValuePair<int, string>>();
            }

            int end = start + 1;

            while (end < groups.Count && IsLineCode(groups[end].TypeCode))
            {
                end++;
            }

            return Pairs(groups.GetRange(start, end - start));
        }

        private static bool IsLineCode(int code) =>
            code == 53 || code == 43 || code == 44 || code == 45 || code == 46 || code == 79 || code == 49;

        private static int LineCount(List<KeyValuePair<int, string>> lines) =>
            lines.Count == 0 ? 0 : int.Parse(lines[0].Value.Trim(), CultureInfo.InvariantCulture);

        private static void ReplaceLines(DxfItem item, string marker, List<KeyValuePair<int, string>> lines)
        {
            int was = LineGroups(item, marker, out int start).Count;

            if (start < 0 || lines.Count == 0)
            {
                return;
            }

            List<KeyValuePair<int, string>> tail = Pairs(item.File.TailOf(item, start + was));
            item.File.ReplaceTail(item, start, lines.Concat(tail).ToList());
        }

        private static double Read(string value) => double.Parse(value.Trim(), CultureInfo.InvariantCulture);

        /// <summary>The base point of the first line.</summary>
        private static GeoPoint2 Origin(List<KeyValuePair<int, string>> lines) =>
            new GeoPoint2(
                Read(lines.FirstOrDefault(g => g.Key == 43).Value ?? "0"),
                Read(lines.FirstOrDefault(g => g.Key == 44).Value ?? "0")
            );

        /// <summary>Lines enlarged about their own origin, which is put at another.</summary>
        private static List<KeyValuePair<int, string>> Scaled(
            List<KeyValuePair<int, string>> lines,
            double factor,
            GeoPoint2 from,
            GeoPoint2 to
        ) =>
            lines
                .Select(g =>
                {
                    double value;

                    switch (g.Key)
                    {
                        case 43:
                            value = to.X + (Read(g.Value) - from.X) * factor;
                            break;
                        case 44:
                            value = to.Y + (Read(g.Value) - from.Y) * factor;
                            break;
                        case 45:
                        case 46:
                        case 49:
                            value = Read(g.Value) * factor;
                            break;
                        default:
                            return g;
                    }

                    return new KeyValuePair<int, string>(g.Key, value.ToString("R", CultureInfo.InvariantCulture));
                })
                .ToList();

        /// <summary>The size of the lines of a hatch context: group 40 after them, one over its scale's ratio.</summary>
        private static double Factor(DxfItem context)
        {
            int count = LineGroups(context, HatchContextMarker, out int start).Count;
            DxfTypedValue group = context.File.TailOf(context, start + count).FirstOrDefault(g => g.TypeCode == 40);
            double factor = group.Value == null ? 1.0 : Read(group.Value);
            return factor > 0.0 ? factor : 1.0;
        }

        /// <summary>The direction of the pattern of a scale's context (10, 20 after its size).</summary>
        private static void WriteDirection(DxfItem context, double angle)
        {
            int count = LineGroups(context, HatchContextMarker, out int start).Count;
            List<KeyValuePair<int, string>> tail = Pairs(context.File.TailOf(context, start + count));
            int x = tail.FindIndex(g => g.Key == 10);
            int y = tail.FindIndex(g => g.Key == 20);

            if (start < 0 || x < 0 || y < 0)
            {
                return;
            }

            tail[x] = new KeyValuePair<int, string>(10, Math.Cos(angle).ToString("R", CultureInfo.InvariantCulture));
            tail[y] = new KeyValuePair<int, string>(20, Math.Sin(angle).ToString("R", CultureInfo.InvariantCulture));
            context.File.ReplaceTail(context, start + count, tail);
        }

        /// <summary>
        /// A change of a multileader made at the current scale alone, run on the context of every scale in turn: made on the one
        /// that holds the context data the current annotation scale shows.
        /// </summary>
        private static Action<DxfEntity> OnShownScale(CadDocument document, DxfMLeader mleader, Action<DxfEntity> each)
        {
            // A multileader of one representation has nothing to tell apart.
            if (mleader.Annotative != DxfAnnotativeStates.True)
            {
                return each;
            }

            List<KeyValuePair<int, string>> wanted = Trimmed(CadCommands.ShownContext(document, mleader));
            return e =>
            {
                if (Trimmed(CadCommands.ContextGroups((DxfMLeader)e)).SequenceEqual(wanted))
                {
                    each(e);
                }
            };
        }

        /// <summary>
        /// Justifies a multileader's words, their point (group 12) moved by half their width for each column, so that the words
        /// stand where they were: words 3.24 wide from Left to Center have their point 1.62 to the right.
        /// </summary>
        private static void Justify(CadDocument document, DxfMLeader mleader, DxfTextAlignmentType alignment)
        {
            DxfMText words = mleader.ContentType == DxfContentType.MTextContent ? mleader.MText : null;
            int was = int.TryParse(CadCommands.ContextValue(mleader, 176), out int held)
                ? held
                : (int)mleader.TextAlignmentType;
            double width = words == null ? 0.0 : document.LayoutOf(words).ActualWidth;
            mleader.TextAlignmentType = alignment;

            if (words == null || was == (int)alignment)
            {
                return;
            }

            List<KeyValuePair<int, string>> groups = CadCommands.ContextGroups(mleader);
            int first = groups.FindIndex(g => g.Key == 302);
            int until = first < 0 ? groups.Count : first;
            GeoPoint3 at = PointAt(groups, 0, until, 12, words.Location);
            Put(groups, 0, until, 12, at + words.ReadingDirection.Normalize() * (((int)alignment - was) * width / 2.0));
            mleader.SetContextData(groups);
        }

        private static List<KeyValuePair<int, string>> Trimmed(List<KeyValuePair<int, string>> groups) =>
            groups.Select(g => new KeyValuePair<int, string>(g.Key, g.Value.Trim())).ToList();

        /// <summary>
        /// Where the leaders of a side meet the words of the scale at hand. The library takes the record's group of the side for
        /// where they meet now, which another scale may have changed, so the record is first given what the context holds.
        /// </summary>
        private static void Attach(DxfMLeader mleader, DxfTextAttachmentType type, DxfLeaderDirectionType side)
        {
            DxfTextAttachmentType held = CadCommands.ContextAttachment(mleader, side);

            if (held != mleader.GetTextAttachmentType(side))
            {
                List<KeyValuePair<int, string>> context = CadCommands.ContextGroups(mleader);
                mleader.SetTextAttachmentType(held, side);
                mleader.SetContextData(context);
            }

            mleader.SetTextAttachmentType(type, side);
        }

        /// <summary>
        /// Attaches a multileader's words from above and below or from the sides, and puts its content base and the ends of its
        /// leaders where AutoCAD 2021 puts them: vertical, under the middle of the words by the landing gap, the leader of an
        /// arrow above the words above them; horizontal, beside the words by the gap at the height the side is attached at, the
        /// leader a dogleg away along its own direction.
        /// </summary>
        private static void TurnAttachment(CadDocument document, DxfMLeader mleader, bool vertical)
        {
            bool was = CadCommands.AttachedVertically(mleader);
            mleader.TextAttachmentDirection = vertical
                ? DxfTextAttachmentDirection.AttachmentVertical
                : DxfTextAttachmentDirection.AttachmentHorizontal;

            DxfMText words = mleader.MText;

            // Nothing moves where the words are attached so already.
            if (was == vertical || mleader.ContentType != DxfContentType.MTextContent || words == null)
            {
                return;
            }

            // The words are measured as they are drawn, in the fonts of the drawing.
            CadMTextLayout layout = document.LayoutOf(words);
            double width = layout.ActualWidth;
            double height = layout.ActualHeight;
            double line = Math.Min(words.TextHeight, height);
            GeoVector3 along = words.ReadingDirection.Normalize();
            GeoVector3 up = words.Normal.CrossProduct(along);
            double gap = mleader.LandingGap * mleader.Scale;
            int column = ((int)words.Attachment - 1) % 3;
            GeoPoint3 left = words.Location - along * (width * column / 2.0);
            GeoPoint3 under = left + along * (width / 2.0) - up * (height + gap);
            GeoPoint3 over = left + along * (width / 2.0) + up * gap;
            GeoPoint3 middle = left + along * (width / 2.0) - up * (height / 2.0);
            List<KeyValuePair<int, string>> groups = CadCommands.ContextGroups(mleader);
            int first = groups.FindIndex(g => g.Key == 302);
            GeoPoint3? based = null;

            for (int start = first; start >= 0; start = groups.FindIndex(start + 1, g => g.Key == 302))
            {
                int end = groups.FindIndex(start + 1, g => g.Key == 303);
                end = end < 0 ? groups.Count : end;
                int drawn = groups.FindIndex(start, end - start, g => g.Key == 304);

                for (int i = start; i < end; i++)
                {
                    if (groups[i].Key == 271)
                    {
                        groups[i] = new KeyValuePair<int, string>(271, vertical ? "1" : "0");
                    }
                }

                int vertex = drawn < 0 ? start : drawn;

                if (vertical)
                {
                    if (drawn >= 0)
                    {
                        // The arrow is the first point of the first line of the leader.
                        GeoPoint3 arrow = PointAt(groups, drawn, end, 10, middle);
                        Put(groups, start, vertex, 10, (arrow - middle).DotProduct(up) > 0.0 ? over : under);
                    }

                    based = based ?? under;
                }
                else
                {
                    // The arrow says on which side of the words the leader stands: the dogleg's direction (11) of a leader
                    // attached from above or below is turned over by AutoCAD, and is written again from the side.
                    bool fromLeft;

                    if (drawn >= 0)
                    {
                        fromLeft = (PointAt(groups, drawn, end, 10, middle) - middle).DotProduct(along) < 0.0;
                        GeoVector3 toward = fromLeft ? along : -along;
                        // Nought added so that no -0 is written.
                        var way = new GeoPoint3(toward.X + 0.0, toward.Y + 0.0, toward.Z + 0.0);
                        Put(groups, start, vertex, 11, way);
                    }
                    else
                    {
                        GeoPoint3 way = PointAt(groups, start, vertex, 11, new GeoPoint3(1.0, 0.0, 0.0));
                        fromLeft = along.X * way.X + along.Y * way.Y + along.Z * way.Z >= 0.0;
                    }

                    DxfTextAttachmentType type = CadCommands.ContextAttachment(
                        mleader,
                        fromLeft ? DxfLeaderDirectionType.LeftLeader : DxfLeaderDirectionType.RightLeader
                    );
                    GeoPoint3 beside =
                        left + along * (fromLeft ? -gap : width + gap) - up * AttachmentDepth(type, line, height);
                    int dogleg = groups.FindIndex(start, vertex - start, g => g.Key == 40);
                    double length = mleader.EnableDogleg && dogleg >= 0 ? Read(groups[dogleg].Value) : 0.0;
                    double sign = fromLeft ? -length : length;
                    Put(groups, start, vertex, 10, beside + along * sign);
                    based = based ?? beside;
                }
            }

            if (based != null)
            {
                Put(groups, 0, first, 10, based.Value);
            }

            mleader.SetContextData(groups);
        }

        /// <summary>How far below the top of the words a side's leader meets them.</summary>
        private static double AttachmentDepth(DxfTextAttachmentType type, double line, double height)
        {
            switch (type)
            {
                case DxfTextAttachmentType.AttachmentTopOfTop:
                    return 0.0;
                case DxfTextAttachmentType.AttachmentMiddleOfTop:
                    return line / 2.0;
                case DxfTextAttachmentType.AttachmentBottomOfTop:
                case DxfTextAttachmentType.AttachmentBottomOfTopLine:
                    return line;
                case DxfTextAttachmentType.AttachmentMiddleOfBottom:
                    return height - line / 2.0;
                case DxfTextAttachmentType.AttachmentBottomOfBottom:
                case DxfTextAttachmentType.AttachmentBottomLine:
                    return height;
                default:
                    return height / 2.0;
            }
        }

        /// <summary>The point of the groups of a code (and 10, 20 on) within a run of context groups.</summary>
        private static GeoPoint3 PointAt(
            List<KeyValuePair<int, string>> groups,
            int from,
            int until,
            int code,
            GeoPoint3 otherwise
        )
        {
            double[] values = { otherwise.X, otherwise.Y, otherwise.Z };

            for (int c = 0; c < 3; c++)
            {
                int i = groups.FindIndex(from, until - from, g => g.Key == code + 10 * c);

                if (i >= 0)
                {
                    values[c] = Read(groups[i].Value);
                }
            }

            return new GeoPoint3(values[0], values[1], values[2]);
        }

        private static void Put(List<KeyValuePair<int, string>> groups, int from, int until, int code, GeoPoint3 at)
        {
            double[] values = { at.X, at.Y, at.Z };

            for (int c = 0; c < 3; c++)
            {
                int i = groups.FindIndex(from, until - from, g => g.Key == code + 10 * c);

                if (i >= 0)
                {
                    groups[i] = new KeyValuePair<int, string>(
                        groups[i].Key,
                        values[c].ToString("R", CultureInfo.InvariantCulture)
                    );
                }
            }
        }
    }
}
