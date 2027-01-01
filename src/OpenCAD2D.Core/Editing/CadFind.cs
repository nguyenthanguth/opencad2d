using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>Where FIND looks, as Find where of AutoCAD's dialog says.</summary>
    public enum CadFindScope
    {
        /// <summary>Every space of the drawing: model space and the layouts.</summary>
        EntireDrawing,

        /// <summary>The space worked in: the one shown, or model space through a viewport of a layout.</summary>
        CurrentSpace,

        /// <summary>The objects selected.</summary>
        SelectedObjects,
    }

    /// <summary>The options of FIND, as the Search Options and Text Types of AutoCAD's dialog; the defaults are AutoCAD's.</summary>
    public sealed class CadFindOptions
    {
        /// <summary>Gets or sets whether letters match only in the same case.</summary>
        public bool MatchCase { get; set; }

        /// <summary>Gets or sets whether the text found is a whole word, not part of one: M20 finds "M20 x 60" but not "M200".</summary>
        public bool WholeWords { get; set; }

        /// <summary>Gets or sets whether the text is a wild-card pattern: * any run, ? one character, # a digit, @ a letter.</summary>
        public bool UseWildcards { get; set; }

        /// <summary>Gets or sets whether the texts inside the blocks an INSERT places are searched too; true by default.</summary>
        public bool SearchBlocks { get; set; } = true;

        /// <summary>Gets or sets whether texts on layers off or frozen, and attributes hidden, are passed over; true by default.</summary>
        public bool IgnoreHidden { get; set; } = true;

        /// <summary>Gets or sets whether the values of block attributes are searched; true by default.</summary>
        public bool BlockAttributes { get; set; } = true;

        /// <summary>Gets or sets whether the text of dimensions and multileaders is searched; true by default.</summary>
        public bool DimensionText { get; set; } = true;

        /// <summary>Gets or sets whether TEXT and MTEXT are searched; true by default.</summary>
        public bool Text { get; set; } = true;

        /// <summary>Gets or sets whether the cells of tables are searched; true by default.</summary>
        public bool TableText { get; set; } = true;
    }

    /// <summary>One text FIND found: the object it is in, where that is, and the text as the result list shows it.</summary>
    public sealed class CadFindResult
    {
        internal CadFindResult(
            string handle,
            string location,
            string objectType,
            string text,
            string target,
            int row,
            int column,
            int count,
            string part = "",
            bool canReplace = true
        )
        {
            Handle = handle;
            Location = location;
            ObjectType = objectType;
            Text = text;
            Target = target;
            Row = row;
            Column = column;
            Count = count;
            Part = part ?? string.Empty;
            CanReplace = canReplace;
        }

        /// <summary>Gets the handle of the object of a space it is in, which Zoom shows and Select selects: the INSERT of an attribute or of a block's text.</summary>
        public string Handle { get; }

        /// <summary>Gets where the object is: Model, the name of a layout, or the block a text of a block is in.</summary>
        public string Location { get; }

        /// <summary>Gets the type of object, as AutoCAD's list writes it: Text, MText, Attribute, Attribute Definition, Dimension, Multileader, Table cell.</summary>
        public string ObjectType { get; }

        /// <summary>Gets the text, its formatting taken out.</summary>
        public string Text { get; }

        /// <summary>Gets how many times the text searched for is in it.</summary>
        public int Count { get; }

        /// <summary>The handle of the object whose text it is: the attribute, the text of the block, the entity itself.</summary>
        internal string Target { get; }

        /// <summary>The row of a table cell; -1 for any other.</summary>
        internal int Row { get; }

        /// <summary>The column of a table cell; -1 for any other.</summary>
        internal int Column { get; }

        /// <summary>Sub-part key when one entity holds several searchable strings: Tag/Prompt/Default for ATTDEF, or the ATTDEF handle for a MULTILEADER block attribute; empty otherwise.</summary>
        internal string Part { get; }

        /// <summary>Whether Replace may edit this match; false for find-only results such as measured dimension values and constant MLEADER block attributes.</summary>
        internal bool CanReplace { get; }

        /// <summary>The same result found through another INSERT: only the object of a space it is in differs.</summary>
        internal CadFindResult Through(string handle) =>
            new CadFindResult(handle, Location, ObjectType, Text, Target, Row, Column, Count, Part, CanReplace);

        /// <inheritdoc/>
        public override string ToString() => Location + " " + ObjectType + " " + Text;
    }

    /// <summary>
    /// FIND, as AutoCAD's Find and Replace: the TEXT, MTEXT, attribute values, dimension text, multileader text and table
    /// cells of a drawing that hold a text, and the text replaced in one of them or in all, each replacement one undo step.
    /// MTEXT is searched by its words, its formatting taken out, and replaced in its words alone, every code kept in its
    /// place: <c>{\fArial|b1;Bolts M20}</c> searched for M20 and replaced by M24 is <c>{\fArial|b1;Bolts M24}</c>.
    /// </summary>
    public static class CadFind
    {
        /// <summary>Finds a text in the drawing, in the order of the spaces' tabs and then of each space.</summary>
        /// <param name="document">The document.</param>
        /// <param name="what">The text searched for.</param>
        /// <param name="options">The options; null for the defaults.</param>
        /// <param name="scope">Where to look.</param>
        /// <param name="selected">The objects of <see cref="CadFindScope.SelectedObjects"/>; null for none.</param>
        /// <returns>The texts found, each object once; a wild-card pattern that cannot be matched against some text within a second ends the search with the texts found before it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static IReadOnlyList<CadFindResult> Find(
            CadDocument document,
            string what,
            CadFindOptions options,
            CadFindScope scope,
            IEnumerable<string> selected = null
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            var results = new List<CadFindResult>();

            if (string.IsNullOrEmpty(what))
            {
                return results;
            }

            options = options ?? new CadFindOptions();
            Regex pattern = Pattern(what, options);
            var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (options.IgnoreHidden)
            {
                foreach (DxfLayerTableRecord layer in document.Database.LayerTable)
                {
                    if (layer.IsOff || layer.IsFrozen)
                    {
                        hidden.Add(layer.Name);
                    }
                }
            }

            HashSet<string> wanted = null;

            if (scope == CadFindScope.SelectedObjects)
            {
                wanted = new HashSet<string>(selected ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            }

            var search = new Search(document, pattern, options, hidden, results);

            try
            {
                foreach (CadSpace space in document.Spaces)
                {
                    if (scope == CadFindScope.CurrentSpace && space != document.WorkingSpace)
                    {
                        continue;
                    }

                    string location = space.IsModel ? "Model" : space.Name;

                    foreach (DxfEntity entity in space.Block)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();

                        if (entity.Handle != null && (wanted == null || wanted.Contains(entity.Handle)))
                        {
                            search.Entity(entity, entity.Handle, location, 0);
                        }
                    }
                }
            }
            catch (RegexMatchTimeoutException)
            {
                // A wild-card pattern that backtracks past a second on some text ends the search with what it found so far.
            }

            return results;
        }

        /// <summary>
        /// Replaces the text searched for in one result, every time it is in it, as Replace does: one undo step "FIND". An
        /// object whose owner keeps it (<see cref="CadEditRule"/>) is refused as any edit of it is.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="result">The result.</param>
        /// <param name="what">The text searched for, as found.</param>
        /// <param name="with">The text put in its place.</param>
        /// <param name="options">The options it was found with; null for the defaults.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the result is null.</exception>
        public static CadEditResult Replace(
            CadDocument document,
            CadFindResult result,
            string what,
            string with,
            CadFindOptions options
        ) =>
            ReplaceAll(
                document,
                new[] { result ?? throw new ArgumentNullException(nameof(result)) },
                what,
                with,
                options
            );

        /// <summary>Replaces the text searched for in every result, as Replace All does: one undo step "FIND".</summary>
        /// <param name="document">The document.</param>
        /// <param name="results">The results.</param>
        /// <param name="what">The text searched for, as found.</param>
        /// <param name="with">The text put in its place.</param>
        /// <param name="options">The options it was found with; null for the defaults.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the results are null.</exception>
        public static CadEditResult ReplaceAll(
            CadDocument document,
            IReadOnlyList<CadFindResult> results,
            string what,
            string with,
            CadFindOptions options
        ) => ReplaceResults(document, results, what, with, options, null, out _);

        /// <summary>As <see cref="ReplaceAll(CadDocument, IReadOnlyList{CadFindResult}, string, string, CadFindOptions)"/>, also reporting the exact number of matches replaced.</summary>
        internal static CadEditResult ReplaceAll(
            CadDocument document,
            IReadOnlyList<CadFindResult> results,
            string what,
            string with,
            CadFindOptions options,
            out int replacedCount
        ) => ReplaceResults(document, results, what, with, options, null, out replacedCount);

        /// <summary>
        /// Replaces one match of the text searched for in a result, as Replace of AutoCAD's dialog does: the first match from
        /// <paramref name="from"/> on, leaving earlier and later matches in the same object untouched, in one undo step "FIND".
        /// Where the new text holds the old (as <c>XX</c> replaced by <c>XXY</c>), <paramref name="next"/> points past the new
        /// text so a following call does not replace what this call put in.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="result">The result.</param>
        /// <param name="what">The text searched for, as found.</param>
        /// <param name="with">The text put in its place.</param>
        /// <param name="options">The options it was found with; null for the defaults.</param>
        /// <param name="from">The place in the text, its words as <see cref="CadFindResult.Text"/> gives them, the search starts at.</param>
        /// <param name="next">Where the next call starts: after the text put in; <paramref name="from"/> where nothing was replaced.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the result is null.</exception>
        public static CadEditResult Replace(
            CadDocument document,
            CadFindResult result,
            string what,
            string with,
            CadFindOptions options,
            int from,
            out int next
        ) => Replace(document, result, what, with, options, from, out next, out _);

        /// <summary>As <see cref="Replace(CadDocument, CadFindResult, string, string, CadFindOptions, int, out int)"/>, also reporting how many matches were actually replaced.</summary>
        internal static CadEditResult Replace(
            CadDocument document,
            CadFindResult result,
            string what,
            string with,
            CadFindOptions options,
            int from,
            out int next,
            out int replacedCount
        )
        {
            var spot = new ReplaceSpot { From = Math.Max(0, from), Next = Math.Max(0, from) };
            CadEditResult done = ReplaceResults(
                document,
                new[] { result ?? throw new ArgumentNullException(nameof(result)) },
                what,
                with,
                options,
                spot,
                out replacedCount
            );
            next = spot.Next;
            return done;
        }

        /// <summary>Where a replace of one match starts, and where it ended.</summary>
        private sealed class ReplaceSpot
        {
            internal int From;
            internal int Next;
        }

        private static CadEditResult ReplaceResults(
            CadDocument document,
            IReadOnlyList<CadFindResult> results,
            string what,
            string with,
            CadFindOptions options,
            ReplaceSpot spot,
            out int replacedCount
        )
        {
            replacedCount = 0;

            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (results == null)
            {
                throw new ArgumentNullException(nameof(results));
            }

            options = options ?? new CadFindOptions();
            Regex pattern = Pattern(what ?? string.Empty, options);
            string replacement = with ?? string.Empty;
            var records = new List<CadEditRecord>();
            var unique = new List<CadFindResult>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // A text of a block found through each of its INSERTs is replaced once; entities on locked layers,
            // find-only matches and content-locked table cells are skipped.
            bool hadLocked = false;

            foreach (CadFindResult result in results)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();

                if (
                    result != null
                    && result.CanReplace
                    && seen.Add(
                        result.Target
                            + "|"
                            + result.Row.ToString(CultureInfo.InvariantCulture)
                            + "|"
                            + result.Column.ToString(CultureInfo.InvariantCulture)
                            + "|"
                            + result.Part
                    )
                )
                {
                    DxfEntity ownerEntity = document.FindEntity(result.Handle) ?? document.FindEntity(result.Target);
                    DxfEntity targetEntity = document.Database.TryGetObject(result.Target, out DxfDBObject foundTarget)
                        ? foundTarget as DxfEntity
                        : null;

                    if (IsInXrefBlock(document.Database, targetEntity))
                    {
                        continue;
                    }

                    if (
                        (ownerEntity != null && CadLayerEditor.IsLocked(document.Database, ownerEntity.Layer))
                        || (targetEntity != null && CadLayerEditor.IsLocked(document.Database, targetEntity.Layer))
                    )
                    {
                        hadLocked = true;
                        continue;
                    }

                    // Measured-only dimensions (empty DimensionText or matches only inside <>) are find-only and never overwritten by Replace.
                    if (
                        targetEntity is DxfDimension dim
                        && (
                            string.IsNullOrEmpty(dim.DimensionText)
                            || !CadWildcard.IsMatch(pattern, Plain(dim.DimensionText, out _, out _))
                        )
                    )
                    {
                        continue;
                    }

                    // ATTDEF Tag replacements must stay valid AutoCAD tags (uppercase, no whitespace).
                    if (targetEntity is DxfAttributeDefinition attDefTarget && result.Part == "Tag")
                    {
                        string oldTag = attDefTarget.Tag ?? string.Empty;
                        ReplaceSpot probe =
                            spot == null ? null : new ReplaceSpot { From = spot.From, Next = spot.Next };
                        string candidate = ReplacePlain(oldTag, pattern, replacement, probe, out int tagHits)
                            .ToUpperInvariant();

                        if (tagHits == 0 || !CadCommands.IsTag(candidate))
                        {
                            continue;
                        }
                    }

                    if (
                        targetEntity is DxfMLeader ml
                        && ml.ContentType == DxfContentType.BlockContent
                        && !string.IsNullOrEmpty(result.Part)
                    )
                    {
                        DxfBlockTableRecord mlBlock = ml.BlockContent;

                        if (
                            mlBlock == null
                            || mlBlock.IsFromExternalReference
                            || mlBlock.IsFromOverlayReference
                            || !document.Database.TryGetObject(result.Part, out DxfDBObject defObj)
                            || !(defObj is DxfAttributeDefinition attDef)
                            || attDef.Constant
                        )
                        {
                            continue;
                        }
                    }

                    if (result.Row >= 0 && ownerEntity is DxfTable tbl)
                    {
                        if (
                            CadTableEditor.LockedIn(
                                tbl,
                                new DxfCellRange(result.Row, result.Column, result.Row, result.Column),
                                true,
                                false
                            ) != null
                        )
                        {
                            hadLocked = true;
                            continue;
                        }

                        if (tbl.GetFormula(result.Row, result.Column, 0) != null)
                        {
                            continue;
                        }
                    }

                    unique.Add(result);
                }
            }

            if (unique.Count == 0)
            {
                return hadLocked
                    ? CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"))
                    : CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            results = unique;

            foreach (CadFindResult result in results)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                bool own = document.FindEntity(result.Target) != null;

                // A text of a block is the block's, not an entity of a space: it goes as a change of the tables, as BEDIT's would.
                records.Add(
                    own
                        ? new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            result.Target,
                            "Contents",
                            result.Text,
                            null
                        )
                        : new CadEditRecord(
                            CadEditRecordKind.TableChanged,
                            null,
                            "Block text", // not translated: the name of an edit, read by programs
                            result.Text,
                            result.Target
                        )
                        {
                            RedefinesBlock = true,
                        }
                );
            }

            int totalReplaced = 0;
            CadEditResult applied = document.ApplyEdit("FIND", records, s =>
            {
                // The drawing's fonts are lent once for every text a justified one is worked out again for.
                using (new Lisp.LispActiveX.MeasuringScope(s.Document))
                {
                    // A table whose cells were replaced is worked out and drawn once, after its last cell, not after each.
                    var tables = new List<DxfTable>();

                    foreach (CadFindResult result in results)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();

                        if (
                            s.IsHandled(result.Target) || !s.Database.TryGetObject(result.Target, out DxfDBObject value)
                        )
                        {
                            continue;
                        }

                        totalReplaced += ReplaceIn(s.Document, value, result, pattern, replacement, spot, tables);
                    }

                    foreach (DxfTable table in tables)
                    {
                        // Formulas and the table's picture updated with the new words, as AutoCAD draws it after a replace.
                        CadTableEditor.UpdateFields(s.Document, table);
                        CadTableEditor.Redraw(table, s.Document);
                    }
                }
            });
            replacedCount = applied.Succeeded ? totalReplaced : 0;
            return applied;
        }

        /// <summary>The regular expression of the text searched for.</summary>
        internal static Regex Pattern(string what, CadFindOptions options)
        {
            string body = options.UseWildcards
                ? CadWildcard.ToRegex(what, !options.MatchCase, false).ToString()
                : Regex.Escape(what);

            if (options.WholeWords)
            {
                body = "(?<![\\p{L}\\p{Nd}_])(?:" + body + ")(?![\\p{L}\\p{Nd}_])";
            }

            RegexOptions flags =
                RegexOptions.CultureInvariant
                | RegexOptions.Singleline
                | (options.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
            return new Regex(body, flags, options.UseWildcards ? CadWildcard.MatchTimeout : Regex.InfiniteMatchTimeout);
        }

        /// <summary>
        /// Replaces in the words of a multileader at every scale it is shown at, as the MTEXT editor writes them
        /// (MLEADERCONTENTEDIT); returns the count of its record's words.
        /// </summary>
        private static int ReplaceInWords(DxfMLeader leader, Regex pattern, string with, ReplaceSpot spot)
        {
            int count = 0;
            int? next = null;
            leader.EditMLeaderAtEachScale(() =>
            {
                // Each scale starts from the same match; the record's words, replaced last, say where the next one is.
                ReplaceSpot own = spot == null ? null : new ReplaceSpot { From = spot.From, Next = spot.Next };
                string was = leader.MText.Contents;
                string contents = ReplaceFormatted(was, pattern, with, own, out count);
                next = own?.Next;

                if (contents != was)
                {
                    CadPropertyEditor.EditWords(leader, words => words.Contents = contents);
                }
            });

            if (next.HasValue)
            {
                spot.Next = next.Value;
            }

            return count;
        }

        private static int ReplaceIn(
            CadDocument document,
            DxfDBObject value,
            CadFindResult result,
            Regex pattern,
            string with,
            ReplaceSpot spot,
            List<DxfTable> tables
        )
        {
            int count = 0;

            switch (value)
            {
                case DxfTable table when result.Row >= 0:
                    if (
                        table.GetFormula(result.Row, result.Column, 0) != null
                        || CadTableEditor.LockedIn(
                            table,
                            new DxfCellRange(result.Row, result.Column, result.Row, result.Column),
                            true,
                            false
                        ) != null
                    )
                    {
                        break;
                    }

                    string cell = table.TextString(result.Row, result.Column);
                    string replaced = ReplaceFormatted(cell, pattern, with, spot, out count);

                    if (replaced != cell)
                    {
                        table.SetTextString(result.Row, result.Column, replaced);

                        if (!tables.Contains(table))
                        {
                            tables.Add(table);
                        }
                    }

                    break;
                case DxfMLeader leader:
                    if (leader.ContentType == DxfContentType.BlockContent && !string.IsNullOrEmpty(result.Part))
                    {
                        DxfBlockTableRecord mlBlock = leader.BlockContent;

                        if (
                            mlBlock != null
                            && !mlBlock.IsFromExternalReference
                            && !mlBlock.IsFromOverlayReference
                            && document.Database.TryGetObject(result.Part, out DxfDBObject defObj)
                            && defObj is DxfAttributeDefinition attDef
                            && !attDef.Constant
                        )
                        {
                            DxfAttributeReference currentAttr = leader.GetBlockAttribute(attDef);
                            string oldVal = currentAttr.TextString ?? string.Empty;
                            string newVal = ReplacePlain(oldVal, pattern, with, spot, out count);

                            if (newVal != oldVal)
                            {
                                currentAttr.TextString = newVal;
                                leader.SetBlockAttribute(attDef, currentAttr);
                            }
                        }
                    }
                    else
                    {
                        if (leader.ContentType == DxfContentType.MTextContent && leader.MText != null)
                        {
                            count = ReplaceInWords(leader, pattern, with, spot);
                        }
                    }

                    break;
                case DxfMText mtext:
                    string now = ReplaceFormatted(mtext.Contents, pattern, with, spot, out count);

                    if (now != mtext.Contents)
                    {
                        mtext.Contents = now;
                    }

                    break;
                case DxfDimension dimension:
                    string text = dimension.DimensionText;

                    if (string.IsNullOrEmpty(text))
                    {
                        break;
                    }

                    ReplaceSpot dimSpot = spot;
                    int placeholderDelta = 0;

                    if (spot != null)
                    {
                        string rawPlain = Plain(text, out _, out _);
                        int placeholderAt = rawPlain.IndexOf("<>", StringComparison.Ordinal);

                        if (placeholderAt >= 0)
                        {
                            string expanded = DimensionSearchText(dimension);
                            placeholderDelta = expanded.Length - rawPlain.Length;
                            int adjustedFrom =
                                spot.From <= placeholderAt
                                    ? spot.From
                                    : Math.Max(placeholderAt + 2, spot.From - placeholderDelta);
                            dimSpot = new ReplaceSpot { From = adjustedFrom, Next = adjustedFrom };
                        }
                    }

                    string changed = ReplaceFormatted(text, pattern, with, dimSpot, out count);

                    if (spot != null && !ReferenceEquals(dimSpot, spot))
                    {
                        spot.Next = dimSpot.Next + placeholderDelta;
                    }

                    if (changed != text)
                    {
                        dimension.DimensionText = changed;
                        CadCommands.Redraw(dimension);
                    }

                    break;
                case DxfAttributeDefinition attDef:
                    if (result.Part == "Tag")
                    {
                        string oldTag = attDef.Tag ?? string.Empty;
                        string newTag = ReplacePlain(oldTag, pattern, with, spot, out int tagHits).ToUpperInvariant();

                        if (tagHits > 0 && CadCommands.IsTag(newTag))
                        {
                            count = tagHits;

                            if (newTag != oldTag)
                            {
                                attDef.Tag = newTag;
                            }
                        }
                    }
                    else if (result.Part == "Prompt")
                    {
                        string oldPrompt = attDef.Prompt ?? string.Empty;
                        string newPrompt = ReplacePlain(oldPrompt, pattern, with, spot, out count);

                        if (newPrompt != oldPrompt)
                        {
                            attDef.Prompt = newPrompt;
                        }
                    }
                    else
                    {
                        string oldDefault = attDef.TextString ?? string.Empty;
                        string newDefault = ReplacePlain(oldDefault, pattern, with, spot, out count);

                        if (newDefault != oldDefault)
                        {
                            attDef.TextString = newDefault;
                            CadCommands.RealignMade(document, attDef);
                        }
                    }

                    break;
                case DxfDBText dbtext:
                    string plain = dbtext.TextString;
                    string after = ReplacePlain(plain, pattern, with, spot, out count);

                    if (after != plain)
                    {
                        dbtext.TextString = after;
                        CadCommands.RealignMade(document, dbtext);
                    }

                    break;
            }

            return count;
        }

        /// <summary>Every match of a text replaced; with a spot, the first from its place on only, the spot told where the new text ends.</summary>
        private static string ReplacePlain(string text, Regex pattern, string with, ReplaceSpot spot, out int count)
        {
            text = text ?? string.Empty;

            try
            {
                return ReplacePlainIn(text, pattern, with, spot, out count);
            }
            catch (RegexMatchTimeoutException)
            {
                // A wild-card pattern that backtracks past a second on a text matches nothing in it: the text is left as it is.
                count = 0;
                return text;
            }
        }

        private static string ReplacePlainIn(string text, Regex pattern, string with, ReplaceSpot spot, out int count)
        {
            if (spot == null)
            {
                int replaced = 0;
                string result = pattern.Replace(text, m =>
                {
                    if (m.Length == 0)
                    {
                        return m.Value;
                    }

                    replaced++;
                    return with;
                });
                count = replaced;
                return result;
            }

            Match match = pattern.Match(text, Math.Min(spot.From, text.Length));

            if (!match.Success || match.Length == 0)
            {
                count = 0;
                return text;
            }

            count = 1;
            spot.Next = match.Index + with.Length;
            return text.Substring(0, match.Index) + with + text.Substring(match.Index + match.Length);
        }

        /// <summary>
        /// Replaces each match in the words of an MTEXT's contents, its codes kept: the words of a match taken out one by one,
        /// the text given put where the first of them was, the codes between them left in their places.
        /// </summary>
        internal static string ReplaceFormatted(string contents, Regex pattern, string with) =>
            ReplaceFormatted(contents, pattern, with, null, out _);

        /// <summary>As the method above; with a spot, only the first match from its place on is replaced, and the spot told where the new words end.</summary>
        private static string ReplaceFormatted(
            string contents,
            Regex pattern,
            string with,
            ReplaceSpot spot,
            out int count
        )
        {
            string plain = Plain(contents ?? string.Empty, out List<int> starts, out List<int> ends);
            var matches = new List<Match>();

            try
            {
                matches.AddRange(pattern.Matches(plain).Cast<Match>().Where(m => m.Length > 0));
            }
            catch (RegexMatchTimeoutException)
            {
                // A wild-card pattern that backtracks past a second on the words matches nothing in them.
            }

            if (spot != null)
            {
                Match first = matches.FirstOrDefault(m => m.Index >= spot.From);
                matches.Clear();

                if (first != null)
                {
                    matches.Add(first);
                    spot.Next = first.Index + Plain(Escape(with), out _, out _).Length;
                }
            }

            count = matches.Count;

            if (count == 0)
            {
                return contents;
            }

            string escaped = Escape(with);
            var builder = new StringBuilder(contents);

            // From the last match back, so that the places before are not moved.
            for (int m = matches.Count - 1; m >= 0; m--)
            {
                Match match = matches[m];

                for (int i = match.Index + match.Length - 1; i > match.Index; i--)
                {
                    builder.Remove(starts[i], ends[i] - starts[i]);
                }

                builder.Remove(starts[match.Index], ends[match.Index] - starts[match.Index]);
                builder.Insert(starts[match.Index], escaped);
            }

            return builder.ToString();
        }

        /// <summary>
        /// The words of MTEXT contents, and for each letter of them where it starts and ends in the contents: a code (\f...;,
        /// \H...;, \L, a brace) gives no letter, \P a line feed, \~ a space, \\ \{ \} the letter after the back slash, and a
        /// stack \S...; no letter.
        /// </summary>
        internal static string Plain(string contents, out List<int> starts, out List<int> ends)
        {
            var plain = new StringBuilder(contents.Length);
            starts = new List<int>(contents.Length);
            ends = new List<int>(contents.Length);

            for (int i = 0; i < contents.Length; i++)
            {
                char ch = contents[i];

                if (ch == '{' || ch == '}')
                {
                    continue;
                }

                if (ch != '\\' || i + 1 >= contents.Length)
                {
                    plain.Append(ch);
                    starts.Add(i);
                    ends.Add(i + 1);
                    continue;
                }

                char code = contents[i + 1];

                switch (code)
                {
                    case 'P':
                        plain.Append('\n');
                        starts.Add(i);
                        ends.Add(i + 2);
                        i++;
                        break;
                    case '~':
                        plain.Append(' ');
                        starts.Add(i);
                        ends.Add(i + 2);
                        i++;
                        break;
                    case '\\':
                    case '{':
                    case '}':
                        plain.Append(code);
                        starts.Add(i);
                        ends.Add(i + 2);
                        i++;
                        break;
                    case 'L':
                    case 'l':
                    case 'O':
                    case 'o':
                    case 'K':
                    case 'k':
                    case 'N':
                        i++;
                        break;
                    case 'U':
                        if (
                            i + 6 < contents.Length
                            && contents[i + 2] == '+'
                            && int.TryParse(
                                contents.Substring(i + 3, 4),
                                NumberStyles.HexNumber,
                                CultureInfo.InvariantCulture,
                                out int letter
                            )
                        )
                        {
                            plain.Append((char)letter);
                            starts.Add(i);
                            ends.Add(i + 7);
                            i += 6;
                        }
                        else
                        {
                            plain.Append(ch);
                            starts.Add(i);
                            ends.Add(i + 1);
                        }

                        break;
                    default:
                        if (CadMTextCodes.TryRead(contents, i, out CadMTextCode read))
                        {
                            i = read.End - 1;
                            break;
                        }

                        int end = contents.IndexOf(';', i + 2);

                        if (char.IsLetter(code) && end > 0)
                        {
                            i = end;
                        }
                        else
                        {
                            plain.Append(ch);
                            starts.Add(i);
                            ends.Add(i + 1);
                        }

                        break;
                }
            }

            return plain.ToString();
        }

        /// <summary>A text written into MTEXT contents: its back slashes and braces escaped, a line feed a new paragraph.</summary>
        private static string Escape(string text) =>
            text.Replace("\\", "\\\\")
                .Replace("{", "\\{")
                .Replace("}", "\\}")
                .Replace("\r\n", "\\P")
                .Replace("\n", "\\P");

        /// <summary>Whether an entity belongs directly to an external reference block definition.</summary>
        private static bool IsInXrefBlock(DxfDatabase database, DxfEntity entity)
        {
            string owner = entity?.OwnerHandle;
            return !string.IsNullOrEmpty(owner)
                && database.TryGetObject(owner, out DxfDBObject blockObj)
                && blockObj is DxfBlockTableRecord block
                && (block.IsFromExternalReference || block.IsFromOverlayReference);
        }

        /// <summary>Reads a dimension's displayed text as plain MTEXT words, expanding empty overrides and <c>&lt;&gt;</c> placeholders to the formatted measured value.</summary>
        private static string DimensionSearchText(DxfDimension dimension)
        {
            string own = dimension.DimensionText;
            double measurement = dimension.Measurement;

            if (double.IsNaN(measurement) || double.IsInfinity(measurement))
            {
                return string.IsNullOrEmpty(own) ? string.Empty : Plain(own, out _, out _);
            }

            return Plain(dimension.FormatMeasurement(measurement, own) ?? string.Empty, out _, out _);
        }

        /// <summary>
        /// One run of a search: the pattern, the options, the layers hidden, and the results it adds to. The texts of a block are
        /// read once, not once for each INSERT of it: a block 10 000 INSERTs place is searched one time and its matches are
        /// handed to each INSERT in the order the walk of the block gives them.
        /// </summary>
        private sealed class Search
        {
            private const int MaxDepth = 12;
            private readonly CadDocument _document;
            private readonly Regex _pattern;
            private readonly CadFindOptions _options;
            private readonly HashSet<string> _hidden;
            private readonly Dictionary<DxfBlockTableRecord, BlockWalk> _blocks =
                new Dictionary<DxfBlockTableRecord, BlockWalk>();

            // Where the matches go: the results, or the matches of the block being read.
            private List<CadFindResult> _sink;

            // How many times the walk stopped at a loop of blocks or at the depth limit, which a block read in one place may meet
            // where it is read in another.
            private int _stops;

            internal Search(
                CadDocument document,
                Regex pattern,
                CadFindOptions options,
                HashSet<string> hidden,
                List<CadFindResult> results
            )
            {
                _document = document;
                _pattern = pattern;
                _options = options;
                _hidden = hidden;
                _sink = results;
            }

            /// <summary>What a search knows of a block: whether it may be gone into, and the matches of its texts.</summary>
            private sealed class BlockWalk
            {
                /// <summary>Whether the walk may go into the block: not a layout, not an external reference.</summary>
                internal bool Open;

                /// <summary>
                /// The matches of the block read at a depth, none of them of an INSERT of a space (no handle); null where it was
                /// not read at that depth yet, or where its walk stopped at a loop or the depth limit, which another way in may
                /// not meet.
                /// </summary>
                internal readonly List<CadFindResult>[] Found = new List<CadFindResult>[MaxDepth + 1];
            }

            private BlockWalk Walk(DxfBlockTableRecord block)
            {
                if (!_blocks.TryGetValue(block, out BlockWalk walk))
                {
                    walk = new BlockWalk
                    {
                        Open = !block.IsLayout && !block.IsFromExternalReference && !block.IsFromOverlayReference,
                    };
                    _blocks.Add(block, walk);
                }

                return walk;
            }

            /// <summary>
            /// Adds the matches of the texts of a block to the INSERT it is placed by, reading the block if no INSERT of it has
            /// had it read at this depth. A loop of blocks cannot be reused: the INSERT that closes it is refused at a place
            /// that depends on the way in, so a block that meets one is read again for each INSERT.
            /// </summary>
            private void AddBlock(DxfBlockTableRecord block, BlockWalk walk, string top, int depth, CadBlockPath inside)
            {
                List<CadFindResult> found = walk.Found[depth];

                if (found == null)
                {
                    int stops = _stops;
                    found = new List<CadFindResult>();
                    List<CadFindResult> outer = _sink;
                    _sink = found;

                    try
                    {
                        string name = block.Name;

                        foreach (DxfEntity inner in block)
                        {
                            Entity(inner, null, name, depth, inside);
                        }
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        // What was found before the pattern gave up stays, as it does where the block is walked in place.
                        _sink = outer;
                        Append(found, top);
                        throw;
                    }

                    _sink = outer;

                    if (_stops == stops)
                    {
                        walk.Found[depth] = found;
                    }
                }

                Append(found, top);
            }

            private void Append(List<CadFindResult> found, string top)
            {
                foreach (CadFindResult result in found)
                {
                    _sink.Add(top == null ? result : result.Through(top));
                }
            }

            // An INSERT on a layer that is off, not frozen, still shows its values on other layers, as it is drawn; those on
            // layer 0 take its layer.
            private void ShownValues(DxfEntity entity, string top, string location, int depth, CadBlockPath path)
            {
                if (!(entity is DxfBlockReference reference) || !_options.BlockAttributes || !entity.Visible)
                {
                    return;
                }

                DxfLayerTable layers = _document.Database.LayerTable;

                if (layers.Has(entity.Layer) && layers[entity.Layer].IsFrozen)
                {
                    return;
                }

                foreach (DxfAttributeReference attribute in reference.AttributeCollection)
                {
                    if (!attribute.IsErased && (attribute.Layer ?? "0") != "0")
                    {
                        Entity(attribute, top, location, depth, path);
                    }
                }
            }

            internal void Entity(DxfEntity entity, string top, string location, int depth, CadBlockPath path = null)
            {
                if (_hidden.Contains(entity.Layer ?? "0") || (_options.IgnoreHidden && !entity.Visible))
                {
                    ShownValues(entity, top, location, depth, path);
                    return;
                }

                switch (entity)
                {
                    case DxfAttributeDefinition attDef:
                        if (_options.BlockAttributes && depth == 0)
                        {
                            Add(
                                top,
                                entity.Handle,
                                location,
                                CadTexts.Get("cmd.find.attribute-definition"),
                                attDef.Tag,
                                -1,
                                -1,
                                "Tag"
                            );
                            Add(
                                top,
                                entity.Handle,
                                location,
                                CadTexts.Get("cmd.find.attribute-definition"),
                                attDef.Prompt,
                                -1,
                                -1,
                                "Prompt"
                            );
                            Add(
                                top,
                                entity.Handle,
                                location,
                                CadTexts.Get("cmd.find.attribute-definition"),
                                attDef.TextString,
                                -1,
                                -1,
                                "Default"
                            );
                        }

                        break;
                    case DxfAttributeReference attribute:
                        if (_options.BlockAttributes && !(_options.IgnoreHidden && attribute.Invisible))
                        {
                            Add(top, entity.Handle, location, "Attribute", attribute.TextString, -1, -1);
                        }

                        break;
                    case DxfDBText text:
                        if (_options.Text)
                        {
                            Add(top, entity.Handle, location, "Text", text.TextString, -1, -1);
                        }

                        break;
                    case DxfMText mtext:
                        if (_options.Text)
                        {
                            Add(
                                top,
                                entity.Handle,
                                location,
                                "MText",
                                Plain(mtext.Contents ?? string.Empty, out _, out _),
                                -1,
                                -1
                            );
                        }

                        break;
                    case DxfDimension dimension:
                        if (_options.DimensionText)
                        {
                            bool canReplace =
                                !string.IsNullOrEmpty(dimension.DimensionText)
                                && _pattern.IsMatch(Plain(dimension.DimensionText, out _, out _));
                            Add(
                                top,
                                entity.Handle,
                                location,
                                "Dimension",
                                DimensionSearchText(dimension),
                                -1,
                                -1,
                                "",
                                canReplace
                            );
                        }

                        break;
                    case DxfMLeader leader:
                        if (_options.DimensionText && leader.ContentType == DxfContentType.MTextContent)
                        {
                            DxfMText words = leader.MText;

                            if (words != null)
                            {
                                Add(
                                    top,
                                    entity.Handle,
                                    location,
                                    "Multileader",
                                    Plain(words.Contents ?? string.Empty, out _, out _),
                                    -1,
                                    -1
                                );
                            }
                        }
                        else if (_options.BlockAttributes && leader.ContentType == DxfContentType.BlockContent)
                        {
                            DxfBlockTableRecord mlBlock = leader.BlockContent;

                            if (mlBlock != null && Walk(mlBlock).Open)
                            {
                                foreach (DxfEntity inner in mlBlock)
                                {
                                    if (
                                        inner is DxfAttributeDefinition attDef
                                        && !attDef.IsErased
                                        && !string.IsNullOrEmpty(attDef.Handle)
                                    )
                                    {
                                        if (
                                            _options.IgnoreHidden
                                            && (
                                                !attDef.Visible
                                                || attDef.Invisible
                                                || _hidden.Contains(attDef.Layer ?? "0")
                                            )
                                        )
                                        {
                                            continue;
                                        }

                                        DxfAttributeReference attr = leader.GetBlockAttribute(attDef);
                                        Add(
                                            top,
                                            entity.Handle,
                                            location,
                                            "Multileader",
                                            attr?.TextString,
                                            -1,
                                            -1,
                                            attDef.Handle,
                                            !attDef.Constant
                                        );
                                    }
                                }
                            }
                        }

                        break;
                    case DxfTable table:
                        if (_options.TableText)
                        {
                            for (int row = 0; row < table.NumRows; row++)
                            {
                                for (int column = 0; column < table.NumColumns; column++)
                                {
                                    if (
                                        table.IsMergedCell(row, column, out DxfCellRange merged)
                                        && (merged.TopRow != row || merged.LeftColumn != column)
                                    )
                                    {
                                        continue;
                                    }

                                    Add(
                                        top,
                                        entity.Handle,
                                        location,
                                        CadTexts.Get("cmd.find.table-cell"),
                                        Plain(table.TextString(row, column) ?? string.Empty, out _, out _),
                                        row,
                                        column
                                    );
                                }
                            }
                        }

                        break;
                    case DxfBlockReference reference:
                        if (_options.BlockAttributes)
                        {
                            foreach (DxfAttributeReference attribute in reference.AttributeCollection)
                            {
                                if (!attribute.IsErased)
                                {
                                    Entity(attribute, top, location, depth, path);
                                }
                            }
                        }

                        if (_options.SearchBlocks && depth < MaxDepth)
                        {
                            DxfBlockTableRecord block = reference.BlockTableRecord;
                            BlockWalk walk = block == null ? null : Walk(block);

                            if (walk != null && walk.Open)
                            {
                                // A block that holds an INSERT of itself, as a damaged file can, is searched once.
                                if (CadBlockPath.TryEnter(path, block, out CadBlockPath inside))
                                {
                                    AddBlock(block, walk, top, depth + 1, inside);
                                }
                                else
                                {
                                    _stops++;
                                }
                            }
                        }
                        else if (_options.SearchBlocks)
                        {
                            _stops++;
                        }

                        break;
                }
            }

            private void Add(
                string top,
                string target,
                string location,
                string type,
                string text,
                int row,
                int column,
                string part = "",
                bool canReplace = true
            )
            {
                if (string.IsNullOrEmpty(text))
                {
                    return;
                }

                int count = _pattern.Matches(text).Count;

                if (count > 0)
                {
                    _sink.Add(
                        new CadFindResult(top, location, type, text, target, row, column, count, part, canReplace)
                    );
                }
            }
        }
    }
}
