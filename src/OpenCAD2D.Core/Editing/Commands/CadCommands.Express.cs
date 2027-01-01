using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The registry entries of NCOPY and of the Express Tools commands FLATTEN, TCOUNT, TORIENT, BLOCKREPLACE, COPYM
    /// and BCOUNT, and the last five of them.
    /// </summary>
    internal static partial class CadCommands
    {
        private const string TCountSortKey = "tcount.sort";
        private const string TCountStartKey = "tcount.start";
        private const string TCountStepKey = "tcount.step";
        private const string TCountPlaceKey = "tcount.place";

        private static readonly string[] TCountSorts = { "X", "Y", "Select-order" };
        private static readonly string[] TCountPlaces = { "Overwrite", "Prefix", "Suffix", "Find&replace" };

        private static void AddExpressTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("NCOPY", NCopy));
            registry.Add(new CadCommand("FLATTEN", Flatten, true));
            registry.Add(new CadCommand("TCOUNT", TCount, true));
            registry.Add(new CadCommand("TORIENT", TOrient, true));
            registry.Add(new CadCommand("BLOCKREPLACE", BlockReplace));
            registry.Add(new CadCommand("-BLOCKREPLACE", BlockReplace));
            registry.Add(new CadCommand("COPYM", CopyMultiple, true));
            registry.Add(new CadCommand("BCOUNT", BCount, true));
            AddMoreExpressTo(registry);
        }

        /// <summary>
        /// TCOUNT: numbers put into TEXT and MTEXT objects in the order asked, each paragraph of an MTEXT taking a number of
        /// its own. Three texts numbered from 05 by 5 get 5, 10 and 15.
        /// </summary>
        private static IEnumerable<CadPrompt> TCount(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsOf(CadTexts.Get("cmd.common.select-objects"), IsCountable))
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            int sort = (int)c.Remembered(TCountSortKey, 2.0);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.express.sort-selected-objects-by"),
                TCountSorts,
                TCountSorts[sort]
            );
            sort = Chosen(c, TCountSorts, sort);

            if (sort < 0)
            {
                yield break;
            }

            c.Remember(TCountSortKey, sort);
            long start = (long)c.Remembered(TCountStartKey, 1.0);
            long step = (long)c.Remembered(TCountStepKey, 1.0);

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Get("cmd.express.specify-starting-number-and-increment-start"),
                    start.ToString(CultureInfo.InvariantCulture) + "," + step.ToString(CultureInfo.InvariantCulture)
                );

                if (c.Input.IsNone || TryReadCount(c.Input.Text, ref start, ref step))
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.express.requires-a-whole-number-or-two"));
            }

            c.Remember(TCountStartKey, start);
            c.Remember(TCountStepKey, step);
            int place = (int)c.Remembered(TCountPlaceKey, 1.0);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.express.placement-of-numbers-in-text"),
                TCountPlaces,
                TCountPlaces[place]
            );
            place = Chosen(c, TCountPlaces, place);

            if (place < 0)
            {
                yield break;
            }

            c.Remember(TCountPlaceKey, place);
            string search = string.Empty;

            if (place == 3)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.express.enter-search-string"));
                search = c.Input.IsNone ? string.Empty : c.Input.Text;

                if (string.IsNullOrEmpty(search))
                {
                    yield break;
                }
            }

            // Counted first, written after: the order is that of the places before any text changes.
            var texts = c.SelectedInOrder()
                .Select(h => c.Document.FindEntity(h))
                .Where(e => e != null)
                .Select(
                    (e, i) =>
                        new
                        {
                            Entity = e,
                            Order = i,
                            At = PlaceOf(e),
                        }
                )
                .ToList();

            if (sort == 0)
            {
                texts = texts.OrderBy(t => t.At.X).ThenByDescending(t => t.At.Y).ThenBy(t => t.Order).ToList();
            }
            else if (sort == 1)
            {
                texts = texts.OrderByDescending(t => t.At.Y).ThenBy(t => t.At.X).ThenBy(t => t.Order).ToList();
            }

            var changes = new List<KeyValuePair<string, string>>();
            long number = start;

            foreach (var text in texts)
            {
                string old = WordsOf(text.Entity);
                List<string> lines = text.Entity is DxfMText ? Paragraphs(old) : new List<string> { old };
                var made = new List<string>(lines.Count);

                foreach (string line in lines)
                {
                    made.Add(Numbered(line, number.ToString(CultureInfo.InvariantCulture), place, search, text.Entity));
                    number += step;
                }

                string now = string.Join("\\P", made);

                if (now != old)
                {
                    changes.Add(new KeyValuePair<string, string>(text.Entity.Handle, now));
                }
            }

            WriteWords(c, changes);
            c.Write(CadTexts.Plural("cmd.express.objects-modified", changes.Count));
        }

        private static bool IsCountable(DxfEntity entity) =>
            entity is DxfMText || entity is DxfDBText && !(entity is DxfAttributeDefinition);

        // The index of the keyword answered, the default for Enter; -1 for anything else.
        private static int Chosen(CadCommandContext c, string[] keywords, int fallback) =>
            c.Input.IsNone ? fallback : Array.FindIndex(keywords, k => c.Input.Is(k));

        private static bool TryReadCount(string typed, ref long start, ref long step)
        {
            string[] parts = (typed ?? string.Empty).Split(',');

            if (
                parts.Length > 2
                || !long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long first)
            )
            {
                return false;
            }

            long by = step;

            if (
                parts.Length == 2
                && !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out by)
            )
            {
                return false;
            }

            start = first;
            step = by;
            return true;
        }

        private static GeoPoint3 PlaceOf(DxfEntity text) =>
            text is DxfMText words ? words.Location
            : text is DxfDBText line
                ? line.IsDefaultAlignment ? line.Position
                    : line.AlignmentPoint
            : GeoPoint3.Origin;

        private static string WordsOf(DxfEntity text) =>
            text is DxfMText words ? words.Contents : ((DxfDBText)text).TextString;

        // The paragraphs of an MTEXT's contents, split at each \P that is not itself after an escaping backslash.
        private static List<string> Paragraphs(string contents)
        {
            var lines = new List<string>();
            var line = new StringBuilder();

            for (int i = 0; i < contents.Length; i++)
            {
                if (contents[i] == '\\' && i + 1 < contents.Length)
                {
                    if (contents[i + 1] == 'P')
                    {
                        lines.Add(line.ToString());
                        line.Clear();
                        i++;
                        continue;
                    }

                    line.Append(contents[i]).Append(contents[++i]);
                    continue;
                }

                line.Append(contents[i]);
            }

            lines.Add(line.ToString());
            return lines;
        }

        private static string Numbered(string line, string number, int place, string search, DxfEntity text)
        {
            switch (place)
            {
                case 0:
                    return number;
                case 1:
                    return number + " " + line;
                case 2:
                    return line + " " + number;
                default:
                    var pattern = new System.Text.RegularExpressions.Regex(
                        System.Text.RegularExpressions.Regex.Escape(search)
                    );

                    // FIND's own writing for an MTEXT, which leaves its formatting codes alone.
                    return text is DxfMText
                        ? CadFind.ReplaceFormatted(line, pattern, number)
                        : pattern.Replace(line, _ => number);
            }
        }

        /// <summary>Writes new words into texts, in one edit, a text justified from a point of its own placed again.</summary>
        private static void WriteWords(CadCommandContext c, IReadOnlyList<KeyValuePair<string, string>> changes)
        {
            if (changes.Count == 0)
            {
                return;
            }

            var planned = changes
                .Select(t => new CadEditRecord(CadEditRecordKind.PropertyChanged, t.Key, "Contents"))
                .ToList();
            c.Apply(planned, s =>
            {
                using (new Lisp.LispActiveX.MeasuringScope(s.Document))
                {
                    foreach (KeyValuePair<string, string> change in changes)
                    {
                        DxfEntity entity = s.Document.FindEntity(change.Key);

                        if (entity is DxfMText words)
                        {
                            words.Contents = change.Value;
                        }
                        else
                        {
                            ((DxfDBText)entity).TextString = change.Value;
                            RealignMade(s.Document, entity);
                        }
                    }
                }
            });
        }

        /// <summary>
        /// TORIENT: texts and the attributes of block references turned about the middle of what they cover, to one angle, or
        /// (Most Readable) by half a turn where they read upside down, from above 90 degrees round to 270.
        /// </summary>
        private static IEnumerable<CadPrompt> TOrient(CadCommandContext c)
        {
            c.Write(CadTexts.Get("cmd.express.select-text-mtext-attdef-or-block"));

            foreach (CadPrompt prompt in c.SelectObjectsOf(CadTexts.Get("cmd.common.select-objects"), IsOrientable))
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            // AutoCAD 2021 leaves what is not parallel to the UCS, a text seen from behind (normal 0,0,-1) too.
            List<string> handles = c.Selected.Where(h => LiesUp(c.Document.FindEntity(h))).ToList();
            int leftOut = c.Selected.Count - handles.Count;

            if (leftOut > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.express.objects-were-not-parallel-to-the",
                        leftOut,
                        leftOut.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            if (handles.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.express.no-valid-objects-selected"));
                yield break;
            }

            yield return CadPrompt.ForAngle(
                CadTexts.Get("cmd.express.new-absolute-rotation"),
                GeoPoint2.Origin,
                null,
                "Most Readable"
            );
            double? wanted = c.Input.Kind == CadInputKind.Number ? c.Input.Number : (double?)null;

            if (wanted == null && !c.Input.IsNone)
            {
                yield break;
            }

            var planned = handles.Select(h => new CadEditRecord(CadEditRecordKind.Transformed, h, "Rotate")).ToList();
            int changed = 0;
            c.Apply(planned, s =>
            {
                using (var measures = new CadDocument.TextMeasures(s.Document))
                {
                    foreach (string handle in handles)
                    {
                        DxfEntity entity = s.Document.FindEntity(handle);
                        IEnumerable<DxfEntity> turned = entity is DxfBlockReference insert
                            ? insert.AttributeCollection.Cast<DxfEntity>().ToList()
                            : new List<DxfEntity> { entity };
                        bool any = false;

                        foreach (DxfEntity text in turned)
                        {
                            any |= Turned(measures, s.Database, text, wanted);
                        }

                        changed += any ? 1 : 0;
                    }
                }
            });
            c.Write(CadTexts.Plural("cmd.express.objects-modified", changed));
        }

        private static bool LiesUp(DxfEntity entity)
        {
            GeoVector3 normal =
                entity is DxfMText words ? words.Normal
                : entity is DxfDBText text ? text.Normal
                : ((DxfBlockReference)entity).Normal;
            return Math.Abs(normal.X) <= 1E-9 && Math.Abs(normal.Y) <= 1E-9 && normal.Z > 0.0;
        }

        // The angle a text reads at, seen from above.
        private static double ReadingAngle(DxfEntity text)
        {
            if (text is DxfMText words)
            {
                return Math.Atan2(words.ReadingDirection.Y, words.ReadingDirection.X);
            }

            var line = (DxfDBText)text;
            return line.Normal.Z < 0.0 ? Math.PI - line.Rotation : line.Rotation;
        }

        private static bool IsOrientable(DxfEntity entity) =>
            entity is DxfMText
            || entity is DxfDBText
            || entity is DxfBlockReference insert && insert.AttributeCollection.Count > 0;

        private static bool Turned(
            CadDocument.TextMeasures measures,
            DxfDatabase database,
            DxfEntity text,
            double? wanted
        )
        {
            double now = ReadingAngle(text);
            double by;

            if (wanted.HasValue)
            {
                by = wanted.Value - now;
            }
            else
            {
                double angle = Math.IEEERemainder(now, 2.0 * Math.PI);
                bool upsideDown = angle > Math.PI / 2.0 + 1E-9 || angle <= -Math.PI / 2.0 + 1E-9;
                by = upsideDown ? Math.PI : 0.0;
            }

            if (Math.Abs(Math.IEEERemainder(by, 2.0 * Math.PI)) <= 1E-9)
            {
                return false;
            }

            text.TransformBy(
                GeoTransform3.RotationAxis(MiddleOfWords(measures, database, text), new GeoVector3(0, 0, 1), by)
            );
            return true;
        }

        // The middle of what a text's words cover (an attribute's measured as the TEXT or MTEXT it shows), and of one that
        // covers nothing, its insertion point.
        private static GeoPoint3 MiddleOfWords(CadDocument.TextMeasures measures, DxfDatabase database, DxfEntity text)
        {
            DxfEntity shown =
                text is DxfAttributeReference || text is DxfAttributeDefinition
                    ? TextOfAttribute((DxfDBText)text)
                    : text;

            try
            {
                GeoAabb3 box = measures.ExtentsOf(shown, GeoTransform3.Identity, database);

                if (!box.IsEmpty)
                {
                    return new GeoPoint3((box.Min.X + box.Max.X) / 2.0, (box.Min.Y + box.Max.Y) / 2.0, box.Min.Z);
                }
            }
            catch (InvalidOperationException)
            {
                // A text of no words has no box: it is turned where it stands.
            }

            return text is DxfMText words ? words.Location : ((DxfDBText)text).Position;
        }

        /// <summary>
        /// BLOCKREPLACE, asked on the command line: every reference of one block in the drawing, those inside other blocks too,
        /// made a reference of another, where it stood and as it was scaled, turned and layered; its attributes stay.
        /// </summary>
        private static IEnumerable<CadPrompt> BlockReplace(CadCommandContext c)
        {
            var old = new Ref<DxfBlockTableRecord>();

            foreach (CadPrompt prompt in AskBlock(c, CadTexts.Get("cmd.express.select-the-block-to-be-replaced"), old))
            {
                yield return prompt;
            }

            if (old.Value == null)
            {
                yield break;
            }

            var replacement = new Ref<DxfBlockTableRecord>();

            foreach (
                CadPrompt prompt in AskBlock(
                    c,
                    CadTexts.Format("cmd.express.select-a-block-to-replace", old.Value.Name),
                    replacement
                )
            )
            {
                yield return prompt;
            }

            if (replacement.Value == null)
            {
                yield break;
            }

            if (replacement.Value.Name == old.Value.Name || Holds(replacement.Value, old.Value.Name))
            {
                c.Write(CadTexts.Format("cmd.express.block-references-itself", replacement.Value.Name));
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.express.purge-unused-blocks"),
                new[] { "Yes", "No" },
                "No"
            );
            bool purge = c.Input.Is("Yes");
            string from = old.Value.Name;
            string to = replacement.Value.Name;
            var references = c
                .Database.BlockTable.Where(b => !b.IsFromExternalReference && !b.IsDependent)
                .SelectMany(b => b.OfType<DxfBlockReference>())
                .Where(r => string.Equals(NamedBlock(r)?.Name, from, StringComparison.OrdinalIgnoreCase))
                .Where(r => !CadLayerEditor.IsLocked(c.Database, r.Layer))
                .Select(r => r.Handle)
                .ToList();
            int replaced = 0;
            bool kept = false;

            if (references.Count > 0 || purge)
            {
                c.Apply(
                    new[]
                    {
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Block replace", from, to) // not translated: the name of an edit, read by programs
                        {
                            RedefinesBlock = true,
                        },
                    },
                    s =>
                    {
                        foreach (string handle in references)
                        {
                            if (s.Database.TryGetObject(handle, out DxfDBObject value))
                            {
                                ((DxfBlockReference)value).BlockTableRecord = s.Database.BlockTable[to];
                                replaced++;
                            }
                        }

                        if (purge)
                        {
                            try
                            {
                                s.Database.BlockTable[from].Erase();
                            }
                            catch (InvalidOperationException)
                            {
                                // Still placed, on a locked layer: it stays.
                                kept = true;
                            }
                        }
                    }
                );
            }

            c.Write(CadTexts.Plural("cmd.express.block-reference-s-replaced", replaced));

            if (kept)
            {
                c.Write(CadTexts.Format("cmd.express.block-is-still-referenced-and-was", from));
            }
        }

        // A block named, listed with ? or taken from a reference picked with =; null where the answer is Enter.
        private static IEnumerable<CadPrompt> AskBlock(
            CadCommandContext c,
            string message,
            Ref<DxfBlockTableRecord> result
        )
        {
            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Prompt("cmd.express.or", "[?/= (select object)]", null, message)
                );
                string typed = c.Input.IsNone ? string.Empty : (c.Input.Text ?? string.Empty).Trim();

                if (typed.Length == 0)
                {
                    yield break;
                }

                if (typed == "?")
                {
                    foreach (string name in UserBlocks(c.Database))
                    {
                        c.Write(name);
                    }

                    continue;
                }

                if (typed == "=")
                {
                    c.Write(CadTexts.Get("cmd.express.select-an-object-with-the-desired"));
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-objects"));

                    if (
                        c.Input.Kind == CadInputKind.Selection
                        && c.Document.FindEntity(c.Input.Handles[0]) is DxfBlockReference picked
                        && !NamedBlock(picked).IsFromExternalReference
                    )
                    {
                        result.Value = NamedBlock(picked);
                        yield break;
                    }

                    continue;
                }

                if (UserBlocks(c.Database).Contains(typed, StringComparer.OrdinalIgnoreCase))
                {
                    result.Value = c.Database.BlockTable[typed];
                    yield break;
                }

                c.Write(CadTexts.Format("cmd.express.block-was-not-found", typed));
            }
        }

        // The blocks a user names, in the order of their names: no layout, no unnamed block, none of an external reference.
        private static IEnumerable<string> UserBlocks(DxfDatabase database) =>
            database
                .BlockTable.Where(b =>
                    !b.IsLayout
                    && !b.IsFromExternalReference
                    && !b.IsDependent
                    && !b.Name.StartsWith("*", StringComparison.Ordinal)
                )
                .Select(b => b.Name)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal);

        // The block a user names a reference by: a changed dynamic block's own, not the unnamed one drawn for it.
        private static DxfBlockTableRecord NamedBlock(DxfBlockReference reference) =>
            reference.DynamicBlockTableRecord ?? reference.BlockTableRecord;

        // Whether a block places the named one, itself or through others; each block is looked into once.
        private static bool Holds(DxfBlockTableRecord block, string name)
        {
            var seen = new HashSet<DxfBlockTableRecord>();
            var waiting = new Stack<DxfBlockTableRecord>();
            waiting.Push(block);

            while (waiting.Count > 0)
            {
                foreach (DxfBlockReference reference in waiting.Pop().OfType<DxfBlockReference>())
                {
                    if (string.Equals(NamedBlock(reference)?.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    if (reference.BlockTableRecord != null && seen.Add(reference.BlockTableRecord))
                    {
                        waiting.Push(reference.BlockTableRecord);
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// COPYM, the Express Tools command: copies of the objects placed one after another from one base point, each at a
        /// point, a step repeated, N equal parts of a distance (Divide) or every so far along it (Measure).
        /// </summary>
        private static IEnumerable<CadPrompt> CopyMultiple(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.express.base-point")).RefusingEmpty();

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint3 from = InputPoint3(c);
            var from2 = new GeoPoint2(from.X, from.Y);
            var placed = new List<List<string>>();
            var last = new GeoVector3(0, 0, 0);
            var reached = new GeoVector3(0, 0, 0);
            var reachedBefore = new List<GeoVector3>();

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(
                        CadTexts.Get("cmd.express.second-point"),
                        from2,
                        new[] { "Repeat", "Divide", "Measure", "Undo" },
                        "exit"
                    )
                    .FromZ(from.Z);
                var moves = new List<GeoTransform3>();
                GeoVector3 end = reached;

                if (c.Input.IsPoint)
                {
                    end = InputPoint3(c) - from;
                    last = end - reached;
                    moves.Add(GeoTransform3.Translation(end));
                }
                else if (c.Input.Is("Repeat"))
                {
                    if (placed.Count == 0)
                    {
                        continue;
                    }

                    end = reached + last;
                    moves.Add(GeoTransform3.Translation(end));
                }
                else if (c.Input.Is("Divide") || c.Input.Is("Measure"))
                {
                    bool divide = c.Input.Is("Divide");
                    yield return CadPrompt
                        .ForPoint(
                            divide
                                ? CadTexts.Get("cmd.express.select-division-ending-point")
                                : CadTexts.Get("cmd.express.select-measure-ending-point"),
                            from2
                        )
                        .FromZ(from.Z);

                    if (!c.Input.IsPoint)
                    {
                        continue;
                    }

                    GeoVector3 whole = InputPoint3(c) - from;
                    double length = whole.Length;

                    if (length <= c.Session.Tolerance.EqualPoint)
                    {
                        continue;
                    }

                    if (divide)
                    {
                        yield return CadPrompt.ForInteger(CadTexts.Get("cmd.express.number-of-copies"));
                    }
                    else
                    {
                        yield return CadPrompt.ForDistance(CadTexts.Get("cmd.express.distance-between-copies"), from2);
                    }

                    if (c.Input.Kind != CadInputKind.Number || c.Input.Number <= 0.0)
                    {
                        continue;
                    }

                    double apart = divide ? length / c.Input.Number : c.Input.Number;
                    // Divide makes the number typed; Measure as many as fit.
                    double count = divide
                        ? c.Input.Number
                        : Math.Floor((length + c.Session.Tolerance.EqualPoint) / apart);

                    if (count > MostItems)
                    {
                        c.Write(CadTexts.Get("cmd.express.too-many-copies"));
                        continue;
                    }

                    last = whole * (apart / length);

                    for (int i = 1; i <= (int)count; i++)
                    {
                        end = last * i;
                        moves.Add(GeoTransform3.Translation(end));
                    }
                }
                else if (c.Input.Is("Undo"))
                {
                    if (placed.Count > 0)
                    {
                        EraseAll(c, placed[placed.Count - 1]);
                        placed.RemoveAt(placed.Count - 1);
                        reached = reachedBefore[reachedBefore.Count - 1];
                        reachedBefore.RemoveAt(reachedBefore.Count - 1);
                    }

                    continue;
                }
                else
                {
                    yield break;
                }

                if (moves.Count > 0)
                {
                    placed.Add(CopyItems(c, moves));
                    reachedBefore.Add(reached);
                    reached = end;
                }
            }
        }

        /// <summary>
        /// BCOUNT, the Express Tools command: how many references of each block are among the objects selected, or in the space
        /// worked in where Enter is given. Two DOORs and one WINDOW are listed as DOOR 2 and WINDOW 1.
        /// </summary>
        private static IEnumerable<CadPrompt> BCount(CadCommandContext c)
        {
            IReadOnlyList<string> handles = c.TakePreSelection();

            if (handles.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.express.press-enter-to-select-all-or"));
                yield return CadPrompt.ForSelection();
                handles = c.Input.Handles;
            }

            IEnumerable<DxfEntity> counted =
                handles.Count > 0 ? handles.Select(h => c.Document.FindEntity(h)) : c.Space.Block.AsEnumerable();
            var counts = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockReference reference in counted.OfType<DxfBlockReference>())
            {
                DxfBlockTableRecord block = NamedBlock(reference);

                if (block == null || block.IsFromExternalReference)
                {
                    continue;
                }

                counts.TryGetValue(block.Name, out int before);
                counts[block.Name] = before + 1;
            }

            if (counts.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.express.no-blocks-found"));
                yield break;
            }

            int width = counts.Keys.Max(n => n.Length) + 5;

            foreach (KeyValuePair<string, int> count in counts)
            {
                c.Write(count.Key.PadRight(width, '.') + count.Value.ToString(CultureInfo.InvariantCulture));
            }
        }
    }
}
