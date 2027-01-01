using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Export;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D
{
    /// <summary>What a field is evaluated for, as AutoCAD's <c>FieldEvaluationContext</c>: the bits of FIELDEVAL, and on demand.</summary>
    internal static class CadFieldContexts
    {
        internal const int Open = 1;
        internal const int Save = 2;
        internal const int Plot = 4;
        internal const int Etransmit = 8;
        internal const int Regen = 16;
        internal const int Demand = 32;
    }

    /// <summary>What a field is evaluated against: the drawing, the time and the culture of its names, and what a system variable holds.</summary>
    internal sealed class CadFieldContext
    {
        /// <summary>Makes a context.</summary>
        /// <param name="document">The drawing.</param>
        /// <param name="reason">What the fields are evaluated for, one of <see cref="CadFieldContexts"/>.</param>
        internal CadFieldContext(CadDocument document, int reason = CadFieldContexts.Demand)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Reason = reason;
        }

        internal CadDocument Document { get; }

        internal int Reason { get; }

        /// <summary>Gets or sets the TEXT, MTEXT, attribute or table the fields are evaluated for, which an AcSm field reads the layout it is on from; null for none, as in the Field dialog, which then takes the layout shown.</summary>
        internal DxfEntity Entity { get; set; }

        /// <summary>Gets or sets the time <c>Date</c> shows; now until set.</summary>
        internal DateTime Now { get; set; } = DateTime.Now;

        /// <summary>Gets or sets the culture of the names of days and months and of the short date; the current culture until set.</summary>
        internal CultureInfo Culture { get; set; } = CultureInfo.CurrentCulture;

        /// <summary>Gets or sets the name of the user the field Login shows.</summary>
        internal string Login { get; set; } = Environment.UserName;

        /// <summary>Gets or sets what a system variable holds as text, for the command line's session; null to read the header only.</summary>
        internal Func<string, string> Variable { get; set; }

        /// <summary>Gets or sets whether read-only drawing metadata (such as <see cref="DxfDatabase.SummaryInfo"/>) may be cached across one evaluation pass.</summary>
        internal bool CachePass { get; set; }

        private DxfDatabaseSummaryInfo _summaryInfo;

        /// <summary>Reads <see cref="DxfDatabase.SummaryInfo"/>, cached across a single pass when <see cref="CachePass"/> is set.</summary>
        internal DxfDatabaseSummaryInfo GetSummaryInfo() =>
            CachePass
                ? (_summaryInfo ?? (_summaryInfo = Document.Database.SummaryInfo))
                : Document.Database.SummaryInfo;
    }

    /// <summary>
    /// The fields of a text, as AutoCAD 2021 keeps and evaluates them (its layout of FIELD checked on drawings it saved): a TEXT
    /// or MTEXT shows the words its text field came to, kept in the FIELD objects of its ACAD_FIELD dictionary with the code of
    /// each field and the value it last had. This evaluates AcVar (the date and time, the properties of the drawing, a system
    /// variable), AcObjProp (a property of an object), AcDiesel and AcExpr, writes the words and the FIELD objects, and
    /// evaluates them again, as UPDATEFIELD and FIELDEVAL do. A field is written as <c>%&lt;\AcVar Date \f "dd/MM/yyyy"&gt;%</c>
    /// among the words, and an object it reads as <c>%&lt;\_ObjId 122&gt;%</c>, the object's handle (7A) in decimal.
    /// </summary>
    internal static class CadFields
    {
        private const string NoValue = "----";
        internal const string Error = "####";

        [ThreadStatic]
        private static int _lastUpdateFullRebuilds;

        [ThreadStatic]
        private static int _lastUpdateRecordReads;

        /// <summary>How many texts fell back to tearing down and rebuilding their FIELD tree in the last <see cref="UpdateAll"/> call on this thread.</summary>
        internal static int LastUpdateFullRebuilds
        {
            get => _lastUpdateFullRebuilds;
            private set => _lastUpdateFullRebuilds = value;
        }

        /// <summary>How many FIELD DXF records were read in the last <see cref="UpdateAll"/> call on this thread.</summary>
        internal static int LastUpdateRecordReads
        {
            get => _lastUpdateRecordReads;
            private set => _lastUpdateRecordReads = value;
        }

        /// <summary>Whether a drawing can hold fields: AutoCAD 2004 (AC1018) and later.</summary>
        internal static bool CanHold(DxfDatabase database) => !CadDrawingFile.IsBefore(database, "AC1018");

        /// <summary>FIELDEVAL of a drawing: the bits of what updates its fields; 31 where it keeps none.</summary>
        internal static int Eval(DxfDatabase database)
        {
            try
            {
                return int.TryParse(
                    database.Variable("FIELDEVAL"),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int value
                )
                    ? value
                    : 31;
            }
            catch (InvalidOperationException)
            {
                return 31;
            }
        }

        /// <summary>Sets FIELDEVAL in a drawing, as AutoCAD keeps it: a variable of the dictionary of variables; 31, its start, kept as it is.</summary>
        internal static void SetEval(DxfDatabase database, int value) =>
            database.SetVariable("FIELDEVAL", value.ToString(CultureInfo.InvariantCulture));

        /// <summary>Whether an object is one whose words can hold a field: a TEXT, an attribute, an MTEXT or a dimension.</summary>
        internal static bool IsText(DxfEntity entity) =>
            entity is DxfDBText || entity is DxfMText || entity is DxfDimension;

        /// <summary>The words of a TEXT, MTEXT or dimension as they are kept: what the field last came to.</summary>
        internal static string Words(DxfEntity entity) =>
            entity is DxfMText mtext ? mtext.Contents ?? string.Empty
            : entity is DxfDBText text ? text.TextString ?? string.Empty
            : entity is DxfDimension dimension ? dimension.DimensionText ?? string.Empty
            : string.Empty;

        private static void SetWords(DxfEntity entity, string words)
        {
            if (entity is DxfMText mtext)
            {
                if (!string.Equals(mtext.Contents, words, StringComparison.Ordinal))
                {
                    mtext.Contents = words;
                }
            }
            else if (entity is DxfDBText text)
            {
                if (!string.Equals(text.TextString, words, StringComparison.Ordinal))
                {
                    text.TextString = words;
                }
            }
            else if (entity is DxfDimension dimension)
            {
                if (
                    !string.Equals(
                        dimension.DimensionText ?? string.Empty,
                        words ?? string.Empty,
                        StringComparison.Ordinal
                    )
                )
                {
                    dimension.DimensionText = words;
                    CadCommands.Redraw(dimension);
                }
            }
        }

        /// <summary>
        /// Gives a TEXT or an MTEXT other words as the Properties panel does: the words are plain words, so that a field the text
        /// had is taken out.
        /// </summary>
        internal static void ReplaceWords(DxfEntity entity, string words)
        {
            if (Has(entity))
            {
                entity.RemoveField();
            }

            SetWords(entity, words);
        }

        /// <summary>Whether a TEXT or an MTEXT holds a field.</summary>
        internal static bool Has(DxfEntity entity) => GetFieldSafe(entity) != null;

        /// <summary>
        /// Gives a copy of a TEXT, an MTEXT or an attribute the field of the one it copies, and each attribute of a copied INSERT
        /// that of its own, as AutoCAD's COPY keeps them: a copy the library moves brings none.
        /// </summary>
        internal static void Copy(DxfEntity from, DxfEntity to)
        {
            DxfField field = GetFieldSafe(from);

            if (field != null && to.IsResident && to.Item.File.Supports(1018))
            {
                DxfField.WriteCopy(to.FieldDictionary(true), "TEXT", field);
            }

            if (from is DxfBlockReference insert && to is DxfBlockReference made)
            {
                List<DxfAttributeReference> own = insert.AttributeCollection.ToList();
                List<DxfAttributeReference> copies = made.AttributeCollection.ToList();

                for (int i = 0; i < own.Count && i < copies.Count; i++)
                {
                    Copy(own[i], copies[i]);
                }
            }
        }

        /// <summary>
        /// Points a field of each copy that names an object copied with it at the copy of that object, as AutoCAD 2021's COPY,
        /// MIRROR and ARRAY do (the label of a room copied with the room reads the copy); a field that names an object left
        /// behind goes on naming it. The words stay as they are until the fields are evaluated again.
        /// </summary>
        /// <param name="copies">The copies by the handles of what they copy.</param>
        internal static void TieCopies(IReadOnlyDictionary<string, DxfEntity> copies)
        {
            foreach (string handle in copies.Keys.OrderBy(h => h, StringComparer.Ordinal))
            {
                Tie(copies[handle], copies);

                if (copies[handle] is DxfBlockReference insert)
                {
                    foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                    {
                        Tie(attribute, copies);
                    }
                }
            }
        }

        private static void Tie(DxfEntity copy, IReadOnlyDictionary<string, DxfEntity> copies)
        {
            DxfField field = GetFieldSafe(copy);

            if (field == null)
            {
                return;
            }

            DxfFieldDraft draft = field.ToDraft();

            if (Tie(draft, copies))
            {
                copy.SetField("TEXT", draft);
            }
        }

        private static bool Tie(DxfFieldDraft draft, IReadOnlyDictionary<string, DxfEntity> copies)
        {
            bool tied = false;

            for (int i = 0; i < draft.Objects.Count; i++)
            {
                if (copies.TryGetValue(draft.Objects[i], out DxfEntity made) && made.Handle != null)
                {
                    draft.Objects[i] = made.Handle;
                    tied = true;
                }
            }

            foreach (DxfFieldDraft child in draft.Children)
            {
                tied |= Tie(child, copies);
            }

            return tied;
        }

        // The mark AutoCAD keeps, with the value 1, in the text field of an attribute definition it draws by its tag.
        private const string TagMarkKey = "ACFD_FIELDTEXT_ATTDEF";

        /// <summary>
        /// Whether an attribute definition holds a field without the mark by which AutoCAD 2021 draws its tag
        /// (ACFD_FIELDTEXT_ATTDEF, which its -ATTDEF writes): such a one, as entmake makes it, is drawn by its value.
        /// </summary>
        internal static bool HasUnmarkedField(DxfAttributeDefinition definition)
        {
            DxfField field = GetFieldSafe(definition);
            return field != null && !HasTagMark(field.Item.File.GroupsOf(field.Item));
        }

        private static bool HasTagMark(IEnumerable<DxfTypedValue> groups) =>
            groups.Any(g => g.TypeCode == 6 && g.Value == TagMarkKey);

        // Flags 2, a long of 1, as AutoCAD writes it.
        private static void MarkTag(DxfFieldDraft draft) =>
            draft.Data.Add(
                new KeyValuePair<string, DxfFieldValue>(
                    TagMarkKey,
                    new DxfFieldValue
                    {
                        Flags = 2,
                        Type = 1,
                        Long = 1,
                    }
                )
            );

        private static DxfField GetFieldSafe(DxfEntity entity)
        {
            try
            {
                return IsText(entity) ? entity.GetField() : null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        // ---- Codes ----

        /// <summary>
        /// The words of a text with the code of each field in its place, as AutoCAD's <c>getTextWithFieldCodes</c>: an object a
        /// field reads as <c>%&lt;\_ObjId 122&gt;%</c>, the handle in decimal. The words as they are where there is no field.
        /// </summary>
        /// <param name="entity">The TEXT or MTEXT.</param>
        /// <returns>The words with the codes.</returns>
        internal static string CodesOf(DxfEntity entity)
        {
            DxfField field = Has(entity) ? entity.GetField() : null;
            return field == null ? Words(entity) : Codes(field.ToDraft(), true);
        }

        /// <summary>Maximum nesting depth for field parsing, code expansion, preservation, option checks, and evaluation.</summary>
        private const int MaxFieldDepth = 32;

        /// <summary>The most FIELD records read for one text, so that a crafted drawing cannot keep one update reading for good; a text of a few dozen fields reads a few dozen.</summary>
        private const int MaxTreeReads = 4096;

        /// <summary>The length the codes of a text grow to before the rest of its fields are kept as their placeholders: codes that each name their field twice would double at every level. As the library's <c>GetTextWithFieldCodes</c>.</summary>
        private const int MaxCodesLength = 1000000;

        /// <summary>The code of a field draft: a text field as its words with its fields in their markers, any other field as its code in its markers.</summary>
        private static string Codes(DxfFieldDraft draft, bool top, int depth = 0)
        {
            string expanded = ExpandCodes(draft.Code, draft, depth);
            return top && draft.Evaluator == "_text" ? expanded : "%<" + expanded + ">%";
        }

        /// <summary>Expands <c>%&lt;\_FldIdx n&gt;%</c> and <c>%&lt;\_ObjIdx n&gt;%</c> placeholders in a field code string against its draft's children and objects.</summary>
        internal static string ExpandCodes(string code, DxfFieldDraft draft, int depth = 0)
        {
            if (depth > MaxFieldDepth || string.IsNullOrEmpty(code))
            {
                return code ?? string.Empty;
            }

            var text = new StringBuilder();
            int at = 0;

            while (at < code.Length)
            {
                int open = code.IndexOf("%<\\_", at, StringComparison.Ordinal);
                int close = open < 0 ? -1 : code.IndexOf(">%", open, StringComparison.Ordinal);

                if (close < 0)
                {
                    text.Append(code, at, code.Length - at);
                    break;
                }

                text.Append(code, at, open - at);
                string inner = code.Substring(open + 4, close - open - 4);
                int number = inner.IndexOf(' ');
                string kind = number < 0 ? inner : inner.Substring(0, number);
                int index =
                    number >= 0
                    && int.TryParse(
                        inner.Substring(number + 1),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out int parsedIndex
                    )
                        ? parsedIndex
                        : -1;

                if (kind == "FldIdx" && index >= 0 && index < draft.Children.Count && text.Length < MaxCodesLength)
                {
                    text.Append(Codes(draft.Children[index], false, depth + 1));
                }
                else if (kind == "ObjIdx" && index >= 0 && index < draft.Objects.Count)
                {
                    text.Append("%<\\_ObjId ").Append(Decimal(draft.Objects[index])).Append(">%");
                }
                else
                {
                    text.Append(code, open, close + 2 - open);
                }

                at = close + 2;
            }

            return text.ToString();
        }

        /// <summary>
        /// The code of a field of the drawing with the codes of its fields in their places, unmarked, and the objects it reads
        /// by their numbers: what OpenCAD2D.Mgd answers for a field's code.
        /// </summary>
        internal static string CodeOf(DxfField field) => Unmarked(field.ToDraft(), 0);

        private static string Unmarked(DxfFieldDraft draft, int depth)
        {
            string code = draft.Code;

            for (int i = 0; depth < MaxFieldDepth && i < draft.Children.Count; i++)
            {
                code = code.Replace(
                    "%<\\_FldIdx " + i.ToString(CultureInfo.InvariantCulture) + ">%",
                    Unmarked(draft.Children[i], depth + 1)
                );
            }

            return ExpandCodes(code, draft);
        }

        /// <summary>What a field of the drawing came to, empty where it was not worked out.</summary>
        internal static string ValueOf(DxfField field) => field.ShownValue();

        /// <summary>What codes no text holds come to; the codes themselves where they name no field.</summary>
        internal static string Evaluated(string codes, CadFieldContext context)
        {
            DxfFieldDraft draft = Parse(codes);
            context.Entity = context.Entity ?? new DxfDBText();
            return draft == null ? codes : Evaluate(draft, context, false);
        }

        internal static string Decimal(string handle) =>
            ulong.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong value)
                ? value.ToString(CultureInfo.InvariantCulture)
                : handle;

        internal static string StripFormat(string code, string head)
        {
            string text = code.Length >= head.Length ? code.Substring(head.Length) : string.Empty;
            int at = text.IndexOf(" \\f \"", StringComparison.Ordinal);

            if (at < 0)
            {
                return text;
            }

            int end = text.IndexOf('"', at + 5);

            if (end < 0 || end + 1 >= text.Length)
            {
                return text.Substring(0, at);
            }

            // AutoCAD strips only the \f "..." token in place, leaving any trailing text after the space before \f.
            return text.Substring(0, at + 1) + text.Substring(end + 1);
        }

        private static string Hex(string number) =>
            ulong.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out ulong value)
                ? value.ToString("X", CultureInfo.InvariantCulture)
                : "0";

        /// <summary>
        /// The words each field of a text shows, in the order of the fields in its codes: for the editor to draw each field as
        /// the words it came to, without evaluating it.
        /// </summary>
        /// <param name="entity">The TEXT or MTEXT.</param>
        /// <returns>The words of each field; empty where it has none.</returns>
        internal static IReadOnlyList<string> ShownOf(DxfEntity entity)
        {
            var shown = new List<string>();
            DxfField field = Has(entity) ? entity.GetField() : null;

            if (field == null)
            {
                return shown;
            }

            string code = field.GetFieldCode();
            DxfField[] children = field.GetChildren();

            if (!field.IsTextField)
            {
                shown.Add(field.ShownText());
                return shown;
            }

            int at = 0;

            while (at < code.Length)
            {
                int open = code.IndexOf("%<\\_FldIdx ", at, StringComparison.Ordinal);
                int close = open < 0 ? -1 : code.IndexOf(">%", open, StringComparison.Ordinal);

                if (close < 0)
                {
                    break;
                }

                int index = int.TryParse(
                    code.Substring(open + 11, close - open - 11),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int parsedIndex
                )
                    ? parsedIndex
                    : -1;
                shown.Add(
                    index >= 0 && index < children.Length && children[index] != null
                        ? children[index].ShownText()
                        : string.Empty
                );
                at = close + 2;
            }

            return shown;
        }

        // ---- Making ----

        /// <summary>
        /// Reads words with fields in them into a text field to be evaluated: each <c>%&lt;\Evaluator ...&gt;%</c> a child, the
        /// code of the words with each as <c>%&lt;\_FldIdx n&gt;%</c>, an object a field names as <c>%&lt;\_ObjId 122&gt;%</c>
        /// an object of the field, <c>%&lt;\_ObjIdx n&gt;%</c> in its code. Null where the words hold no field.
        /// </summary>
        /// <param name="text">The words with their field codes.</param>
        /// <returns>The text field, not yet evaluated; null for none.</returns>
        internal static DxfFieldDraft Parse(string text)
        {
            var draft = new DxfFieldDraft { Evaluator = "_text" };
            var code = new StringBuilder();
            int at = 0;

            while (at < text.Length)
            {
                int open = text.IndexOf("%<", at, StringComparison.Ordinal);
                int close = open < 0 ? -1 : Closing(text, open);

                if (close < 0)
                {
                    code.Append(text, at, text.Length - at);
                    break;
                }

                code.Append(text, at, open - at);
                string inner = text.Substring(open + 2, close - open - 2);

                if (inner.Length < 2 || inner[0] != '\\' || !char.IsLetter(inner[1]))
                {
                    // Not a field: a marker of no evaluator stays among the words.
                    code.Append(text, open, close + 2 - open);
                }
                else
                {
                    DxfFieldDraft child = Child(inner);
                    code.Append("%<\\_FldIdx ")
                        .Append(draft.Children.Count.ToString(CultureInfo.InvariantCulture))
                        .Append(">%");
                    draft.Children.Add(child);
                }

                at = close + 2;
            }

            if (draft.Children.Count == 0)
            {
                return null;
            }

            draft.Code = code.ToString();
            return draft;
        }

        /// <summary>One field of the code of a text: its evaluator, its code with objects as <c>%&lt;\_ObjIdx n&gt;%</c> and nested fields as <c>%&lt;\_FldIdx n&gt;%</c>, and their handles and children.</summary>
        private static DxfFieldDraft Child(string inner, int depth = 0)
        {
            var child = new DxfFieldDraft();
            int end = 1;

            while (end < inner.Length && (char.IsLetterOrDigit(inner[end]) || inner[end] == '_' || inner[end] == '.'))
            {
                end++;
            }

            child.Evaluator = inner.Substring(1, end - 1);

            if (depth >= MaxFieldDepth)
            {
                child.Code = inner;
                child.Format = DxfField.FormatOf(child.Code);
                ApplyDefaultOption(child);
                return child;
            }

            var code = new StringBuilder();
            int at = 0;

            while (at < inner.Length)
            {
                int open = inner.IndexOf("%<", at, StringComparison.Ordinal);
                int close = open < 0 ? -1 : Closing(inner, open);

                if (close < 0)
                {
                    code.Append(inner, at, inner.Length - at);
                    break;
                }

                code.Append(inner, at, open - at);
                string nested = inner.Substring(open + 2, close - open - 2);

                if (nested.StartsWith("\\_ObjId ", StringComparison.Ordinal))
                {
                    string number = nested.Substring(8).Trim();
                    code.Append("%<\\_ObjIdx ")
                        .Append(child.Objects.Count.ToString(CultureInfo.InvariantCulture))
                        .Append(">%");
                    child.Objects.Add(Hex(number));
                }
                else if (nested.Length >= 2 && nested[0] == '\\' && char.IsLetter(nested[1]))
                {
                    DxfFieldDraft sub = Child(nested, depth + 1);
                    code.Append("%<\\_FldIdx ")
                        .Append(child.Children.Count.ToString(CultureInfo.InvariantCulture))
                        .Append(">%");
                    child.Children.Add(sub);
                }
                else
                {
                    code.Append(inner, open, close + 2 - open);
                }

                at = close + 2;
            }

            child.Code = code.ToString();
            child.Format = DxfField.FormatOf(child.Code);
            ApplyDefaultOption(child);
            return child;
        }

        private static void ApplyDefaultOption(DxfFieldDraft child)
        {
            if (IsDateCode(child.Code))
            {
                child.Option = DxfFieldDraft.OnDemand;
            }
        }

        /// <summary>Whether the code is of the variable Date (case-insensitive), which AutoCAD 2021 evaluates on demand only (91 = 32).</summary>
        private static bool IsDateCode(string code) =>
            code.StartsWith(@"\AcVar Date", StringComparison.OrdinalIgnoreCase)
            && (code.Length == 11 || code[11] == ' ' || code[11] == '\\');

        /// <summary>Where the marker that closes the one opened at an index stands, markers inside it counted; -1 where none does.</summary>
        internal static int Closing(string text, int open)
        {
            int depth = 0;
            int i = open;

            while (i + 1 < text.Length)
            {
                if (text[i] == '%' && text[i + 1] == '<')
                {
                    depth++;
                    i += 2;
                }
                else if (text[i] == '>' && text[i + 1] == '%')
                {
                    if (--depth == 0)
                    {
                        return i;
                    }

                    i += 2;
                }
                else
                {
                    i++;
                }
            }

            return -1;
        }

        /// <summary>
        /// Gives a TEXT or MTEXT words with fields in them, as the Field dialog and the text editor give them: the fields
        /// evaluated, written with their FIELD objects, the words the fields came to written as its words; words with no field
        /// in them are written as they are, and a field the text had is taken out.
        /// </summary>
        /// <param name="entity">The TEXT or MTEXT.</param>
        /// <param name="codes">The words with the codes of their fields.</param>
        /// <param name="context">What the fields are evaluated against.</param>
        /// <returns>Whether the text holds a field now; false where its drawing cannot hold one, the words then written as plain words with the fields evaluated.</returns>
        internal static bool Set(DxfEntity entity, string codes, CadFieldContext context)
        {
            DxfFieldDraft draft = Parse(codes ?? string.Empty);

            if (draft == null)
            {
                if (Has(entity))
                {
                    entity.RemoveField();
                }

                SetWords(entity, codes ?? string.Empty);
                return false;
            }

            context.Entity = entity;

            if (entity is DxfAttributeDefinition)
            {
                MarkTag(draft);
            }

            string words = Evaluate(draft, context, entity is DxfMText);

            if (!CanHold(context.Document.Database))
            {
                SetWords(entity, words);
                return false;
            }

            entity.SetField("TEXT", draft);
            SetWords(entity, words);
            return true;
        }

        /// <summary>
        /// Evaluates the fields of a TEXT or MTEXT again and writes what they come to, as UPDATEFIELD does: a field that cannot
        /// be evaluated shows ####. The FIELD objects are written anew.
        /// </summary>
        /// <param name="entity">The TEXT or MTEXT.</param>
        /// <param name="context">What the fields are evaluated against.</param>
        /// <returns>Whether the words changed.</returns>
        internal static bool Update(DxfEntity entity, CadFieldContext context) => Update(entity, context, out _, out _);

        /// <summary>
        /// Evaluates the fields of a TEXT or MTEXT again as <see cref="Update(DxfEntity, CadFieldContext)"/> does, counting them.
        /// </summary>
        /// <param name="entity">The TEXT or MTEXT.</param>
        /// <param name="context">What the fields are evaluated against.</param>
        /// <param name="found">How many fields the words hold.</param>
        /// <param name="updated">How many of them were evaluated.</param>
        /// <returns>Whether the words changed.</returns>
        internal static bool Update(DxfEntity entity, CadFieldContext context, out int found, out int updated)
        {
            DxfField field = GetFieldSafe(entity);
            found = 0;
            updated = 0;

            if (field == null)
            {
                return false;
            }

            int recordReads = 0;
            int fullRebuilds = 0;
            DxfFile file = context.Document.Database.File;
            FieldNode node = ReadFieldNode(field, ref recordReads);

            if (node == null)
            {
                return false;
            }

            return UpdateLoaded(
                entity,
                node,
                context,
                file,
                file.Supports(1021),
                out found,
                out updated,
                ref fullRebuilds
            );
        }

        private static bool UpdateLoaded(
            DxfEntity entity,
            FieldNode node,
            CadFieldContext context,
            DxfFile file,
            bool r2007,
            out int found,
            out int updated,
            ref int fullRebuilds
        )
        {
            DxfFieldDraft draft = node.Draft;
            context.Entity = entity;
            string was = Words(entity);
            string words = Evaluate(draft, context, entity is DxfMText);

            if (!TryWriteInPlace(file, node, r2007))
            {
                entity.SetField("TEXT", draft);
                fullRebuilds++;
            }

            SetWords(entity, words);
            List<DxfFieldDraft> fields =
                draft.Evaluator == "_text" ? draft.Children : new List<DxfFieldDraft> { draft };
            found = fields.Count;
            updated = 0;

            foreach (DxfFieldDraft one in fields)
            {
                if (one.Status == 2)
                {
                    updated++;
                }
            }

            return !string.Equals(words, was, StringComparison.Ordinal);
        }

        /// <summary>
        /// Changes the fields of a TEXT or MTEXT and evaluates them again, as binding a sheet's fields does: the edit is given
        /// the field's draft, changes the fields it means to and says how many it changed; where it changed none the text is
        /// left as it was.
        /// </summary>
        /// <param name="entity">The TEXT or MTEXT.</param>
        /// <param name="edit">The edit of the draft; it gives how many fields it changed.</param>
        /// <param name="context">What the fields are evaluated against.</param>
        /// <returns>How many fields the edit changed.</returns>
        internal static int Rewrite(DxfEntity entity, Func<DxfFieldDraft, int> edit, CadFieldContext context)
        {
            DxfField field = GetFieldSafe(entity);

            if (field == null)
            {
                return 0;
            }

            int recordReads = 0;
            FieldNode node = ReadFieldNode(field, ref recordReads);

            if (node == null)
            {
                return 0;
            }

            DxfFieldDraft draft = node.Draft;
            int changed = edit(draft);

            if (changed == 0)
            {
                return 0;
            }

            context.Entity = entity;
            string words = Evaluate(draft, context, entity is DxfMText);
            DxfFile file = context.Document.Database.File;

            if (!TryWriteInPlace(file, node, file.Supports(1021)))
            {
                entity.SetField("TEXT", draft);
            }

            SetWords(entity, words);
            return changed;
        }

        /// <summary>
        /// Updates the fields of every text of a drawing for a reason (FIELDEVAL's open, save, plot or regen): those whose
        /// evaluation option holds it, which the drawing's FIELDEVAL allows, found by the drawing's list of fields. One
        /// <see cref="CadFieldContext"/> (and therefore one <c>Now</c>, <c>Login</c> and cached summary info) is shared
        /// across the pass. Nothing is done where the drawing has no list or cannot hold fields; a field that cannot be
        /// evaluated keeps what it showed.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="reason">One of <see cref="CadFieldContexts"/>.</param>
        /// <param name="variable">What a system variable holds as text, for the command line's session; null for none.</param>
        /// <param name="undo">Optional list that receives callbacks to revert only the texts/fields actually changed by this call.</param>
        /// <returns>How many texts changed.</returns>
        internal static int UpdateAll(
            CadDocument document,
            int reason,
            Func<string, string> variable = null,
            IList<Action> undo = null
        )
        {
            LastUpdateFullRebuilds = 0;
            LastUpdateRecordReads = 0;
            DxfDatabase database = document.Database;

            if (!CanHold(database) || (Eval(database) & reason) == 0)
            {
                return 0;
            }

            var changed = 0;
            bool inDefinitions = false;
            int undone = undo?.Count ?? 0;
            int recordReads = 0;
            int fullRebuilds = 0;
            DxfFile file = database.File;
            bool r2007 = file.Supports(1021);
            var context = new CadFieldContext(document, reason) { Variable = variable, CachePass = true };
            List<string> textHandles = TextsWithFields(document);
            Dictionary<string, DxfEntity> others = null;

            foreach (string handle in textHandles)
            {
                DxfEntity entity = TextOf(document, handle, ref others);
                DxfField currentField = entity == null ? null : GetFieldSafe(entity);

                if (currentField == null)
                {
                    continue;
                }

                FieldNode node = ReadFieldNode(currentField, ref recordReads);

                if (node == null || !Holds(node.Draft, reason))
                {
                    continue;
                }

                try
                {
                    string priorWords = undo != null ? Words(entity) : null;
                    List<FieldRecordSnapshot> priorRecords = null;
                    DxfFieldDraft priorDraft = null;

                    if (undo != null)
                    {
                        if (CanWriteInPlace(node))
                        {
                            priorRecords = new List<FieldRecordSnapshot>();
                            SnapshotNode(node, priorRecords);
                        }
                        else
                        {
                            priorDraft = currentField.ToDraft();
                            PreserveStored(currentField, priorDraft);
                        }
                    }

                    bool textChanged = UpdateLoaded(entity, node, context, file, r2007, out _, out _, ref fullRebuilds);

                    if (textChanged)
                    {
                        changed++;

                        // A text of a block definition is drawn through the references of the block, not by its own handle.
                        inDefinitions |= !(entity is DxfAttributeReference) && document.FindEntity(handle) == null;
                    }

                    // Update always writes the entity's FIELD record when its evaluated state/value changes,
                    // so record an undo entry whenever Update ran even when the shown words stayed the same.
                    if (undo != null)
                    {
                        DxfEntity capturedEntity = entity;
                        List<FieldRecordSnapshot> capturedRecords = priorRecords;
                        DxfFieldDraft capturedDraft = priorDraft;
                        string capturedWords = priorWords;
                        undo.Add(() =>
                        {
                            if (capturedRecords != null)
                            {
                                foreach (FieldRecordSnapshot snap in capturedRecords)
                                {
                                    if (!snap.Item.IsRemoved)
                                    {
                                        file.ReplaceTail(snap.Item, snap.TailFrom, snap.Groups);
                                    }
                                }
                            }
                            else if (capturedDraft != null)
                            {
                                capturedEntity.SetField("TEXT", capturedDraft);
                            }

                            SetWords(capturedEntity, capturedWords);
                        });
                    }
                }
                // One text that cannot be worked out (a bad format, a DIESEL call out of range) is skipped; the rest go on.
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    GeometryHelperLog.Err("CadFields: the fields of " + handle + " were not updated.", exception);
                }
            }

            LastUpdateFullRebuilds = fullRebuilds;
            LastUpdateRecordReads = recordReads;

            // The formulas and fields of the cells of tables, worked out from the cells and the drawing.
            foreach (string handle in TablesWithFields(document))
            {
                if (document.FindEntity(handle) is DxfTable table)
                {
                    try
                    {
                        var tableUndo = undo != null ? new List<Action>() : null;

                        if (CadTableEditor.UpdateFields(document, table, reason, variable, tableUndo) > 0)
                        {
                            CadTableEditor.Redraw(table, document);
                            changed++;

                            if (undo != null && tableUndo.Count > 0)
                            {
                                DxfTable capturedTable = table;
                                List<Action> capturedRestores = tableUndo;
                                undo.Add(() =>
                                {
                                    for (int i = capturedRestores.Count - 1; i >= 0; i--)
                                    {
                                        capturedRestores[i]();
                                    }

                                    CadTableEditor.Redraw(capturedTable, document);
                                });
                            }
                        }
                    }
                    catch (Exception exception) when (!(exception is OutOfMemoryException))
                    {
                        GeometryHelperLog.Err(
                            "CadFields: the fields of the table " + handle + " were not updated.",
                            exception
                        );
                    }
                }
            }

            // The words of a definition are kept drawn with the block's references until a regen: without one a plot, or the
            // screen, would show the old words. Taken back, they are drawn again too.
            if (inDefinitions)
            {
                document.Regen();
                undo?.Insert(undone, document.Regen);
            }

            return changed;
        }

        private sealed class FieldNode
        {
            internal FieldNode(
                DxfItem item,
                int tailFrom,
                List<DxfTypedValue> tail,
                DxfFieldDraft draft,
                List<FieldNode> children,
                bool canUpdateInPlace
            )
            {
                Item = item;
                TailFrom = tailFrom;
                Tail = tail;
                Draft = draft;
                Children = children;
                CanUpdateInPlace = canUpdateInPlace;
            }

            internal DxfItem Item { get; }

            internal int TailFrom { get; }

            internal List<DxfTypedValue> Tail { get; }

            internal DxfFieldDraft Draft { get; }

            internal List<FieldNode> Children { get; }

            internal bool CanUpdateInPlace { get; }
        }

        private readonly struct FieldRecordSnapshot
        {
            internal FieldRecordSnapshot(DxfItem item, int tailFrom, List<KeyValuePair<int, string>> groups)
            {
                Item = item;
                TailFrom = tailFrom;
                Groups = groups;
            }

            internal DxfItem Item { get; }

            internal int TailFrom { get; }

            internal List<KeyValuePair<int, string>> Groups { get; }
        }

        /// <summary>Reads an existing <see cref="DxfField"/> tree into a draft with its stored records and DXF handles in one pass per FIELD record.</summary>
        private static FieldNode ReadFieldNode(DxfField field, ref int recordReads)
        {
            if (field?.Item == null)
            {
                return null;
            }

            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var path = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (field.Item.Handle != null)
            {
                visited.Add(field.Item.Handle);
                path.Add(field.Item.Handle);
            }

            return ReadFieldItem(
                field.Item.File,
                field.Item,
                null,
                visited,
                path,
                0,
                ref recordReads,
                recordReads + MaxTreeReads
            );
        }

        private static FieldNode ReadFieldItem(
            DxfFile file,
            DxfItem item,
            string expectedOwner,
            HashSet<string> visited,
            HashSet<string> path,
            int depth,
            ref int recordReads,
            int readLimit
        )
        {
            if (item == null || item.IsRemoved || depth > MaxFieldDepth || recordReads >= readLimit)
            {
                return null;
            }

            List<DxfTypedValue> tail = file.TailOf(item, 0);
            recordReads++;
            bool braced = false;
            string owner = null;
            int tailFrom = -1;

            for (int g = 0; g < tail.Count; g++)
            {
                DxfTypedValue group = tail[g];

                if (group.TypeCode == 102)
                {
                    braced = group.Value.Trim().StartsWith("{", StringComparison.Ordinal);
                }
                else if (!braced && group.TypeCode == 330 && owner == null)
                {
                    owner = group.Value.Trim();
                }
                else if (!braced && group.TypeCode == 100 && group.Value.Trim() == "AcDbField")
                {
                    tailFrom = g + 1;
                    break;
                }
            }

            bool canUpdateInPlace =
                tailFrom >= 0
                && (expectedOwner == null || string.Equals(owner, expectedOwner, StringComparison.OrdinalIgnoreCase));
            var draft = new DxfFieldDraft();
            string evaluator = null;
            var codeText = new StringBuilder();
            bool seen90 = false;
            bool formatted = false;
            int optionIndex = -1;
            string last301 = string.Empty;
            List<string> childHandles = null;

            for (int g = tailFrom; tailFrom >= 0 && g < tail.Count; g++)
            {
                DxfTypedValue group = tail[g];
                int code = group.TypeCode;

                if (evaluator == null && code == 1)
                {
                    evaluator = group.Value;
                }

                if (!seen90)
                {
                    if (code == 90)
                    {
                        seen90 = true;
                    }
                    else if (code == 2 || code == 3)
                    {
                        codeText.Append(group.Value);
                    }
                }

                if (code == 360)
                {
                    (childHandles ?? (childHandles = new List<string>())).Add(group.Value);
                }
                else if (code == 331)
                {
                    draft.Objects.Add(group.Value.Trim());
                }
                else if (code == 4 && !formatted && optionIndex < 0)
                {
                    formatted = true;
                    draft.Format = group.Value;
                }
                else if (code == 91 && optionIndex < 0)
                {
                    optionIndex = g;
                    draft.Option = ParseInt(group.Value, DxfFieldDraft.Automatic);
                }

                if (code == 301)
                {
                    last301 = group.Value;
                }
            }

            draft.Evaluator = evaluator ?? string.Empty;
            draft.Code = codeText.ToString();

            if (draft.Evaluator != "_text")
            {
                draft.Shown = last301;

                if (optionIndex >= 0)
                {
                    CopyStoredRecordGroups(tail, optionIndex, draft);
                }
            }
            else if (HasTagMark(tail))
            {
                // Of what a text field keeps by name, evaluating it writes the checksum anew and leaves the mark.
                MarkTag(draft);
            }

            var children = new List<FieldNode>(childHandles == null ? 0 : childHandles.Count);

            if (childHandles != null)
            {
                foreach (string childHandle in childHandles)
                {
                    DxfItem childItem = file.ObjectItem(childHandle);

                    if (childItem == null || childItem.Type != "FIELD")
                    {
                        canUpdateInPlace = false;
                        continue;
                    }

                    string key = childItem.Handle ?? childHandle.Trim();

                    if (!visited.Add(key))
                    {
                        canUpdateInPlace = false;
                    }

                    // A FIELD that is one of its own ancestors is not read again, as a crafted drawing whose FIELDs point at
                    // one another would be read down to the depth limit along every link; a child two references share is
                    // read for each, and the read limit bounds a chain of them.
                    if (!path.Add(key))
                    {
                        canUpdateInPlace = false;
                        continue;
                    }

                    FieldNode childNode = ReadFieldItem(
                        file,
                        childItem,
                        item.Handle,
                        visited,
                        path,
                        depth + 1,
                        ref recordReads,
                        readLimit
                    );
                    path.Remove(key);

                    if (childNode != null)
                    {
                        children.Add(childNode);
                        draft.Children.Add(childNode.Draft);

                        if (!childNode.CanUpdateInPlace)
                        {
                            canUpdateInPlace = false;
                        }
                    }
                    else
                    {
                        canUpdateInPlace = false;
                    }
                }
            }

            return new FieldNode(item, tailFrom, tail, draft, children, canUpdateInPlace);
        }

        private static bool CanWriteInPlace(FieldNode node)
        {
            if (
                node == null
                || !node.CanUpdateInPlace
                || node.Item == null
                || node.Item.IsRemoved
                || node.TailFrom < 0
                || node.Children.Count != node.Draft.Children.Count
            )
            {
                return false;
            }

            for (int i = 0; i < node.Children.Count; i++)
            {
                if (
                    !ReferenceEquals(node.Children[i].Draft, node.Draft.Children[i])
                    || !CanWriteInPlace(node.Children[i])
                )
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryWriteInPlace(DxfFile file, FieldNode node, bool r2007)
        {
            if (!CanWriteInPlace(node))
            {
                return false;
            }

            WriteNodeInPlace(file, node, r2007);
            return true;
        }

        private static void WriteNodeInPlace(DxfFile file, FieldNode node, bool r2007)
        {
            string[] childHandles;

            if (node.Children.Count == 0)
            {
                childHandles = Array.Empty<string>();
            }
            else
            {
                childHandles = new string[node.Children.Count];

                for (int i = 0; i < childHandles.Length; i++)
                {
                    childHandles[i] = node.Children[i].Item.Handle;
                }
            }

            List<KeyValuePair<int, string>> groups = DxfField.LayoutGroups(node.Draft, r2007, childHandles);

            if (!SameTailGroups(node.Tail, node.TailFrom, groups))
            {
                file.ReplaceTail(node.Item, node.TailFrom, groups);
            }

            for (int i = 0; i < node.Children.Count; i++)
            {
                WriteNodeInPlace(file, node.Children[i], r2007);
            }
        }

        private static void SnapshotNode(FieldNode node, List<FieldRecordSnapshot> snapshots)
        {
            var groups = new List<KeyValuePair<int, string>>(Math.Max(0, node.Tail.Count - node.TailFrom));

            for (int i = node.TailFrom; i < node.Tail.Count; i++)
            {
                groups.Add(new KeyValuePair<int, string>(node.Tail[i].TypeCode, node.Tail[i].Value));
            }

            snapshots.Add(new FieldRecordSnapshot(node.Item, node.TailFrom, groups));

            for (int i = 0; i < node.Children.Count; i++)
            {
                SnapshotNode(node.Children[i], snapshots);
            }
        }

        private static bool SameTailGroups(
            List<DxfTypedValue> tail,
            int tailFrom,
            List<KeyValuePair<int, string>> groups
        )
        {
            if (tail.Count - tailFrom != groups.Count)
            {
                return false;
            }

            for (int i = 0; i < groups.Count; i++)
            {
                DxfTypedValue existing = tail[tailFrom + i];

                if (
                    existing.TypeCode != groups[i].Key
                    || !string.Equals(existing.Value, groups[i].Value, StringComparison.Ordinal)
                )
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Copies each field's stored evaluation state, status, data, value and shown text from its <see cref="DxfField"/> tree into its draft so fields skipped by evaluation reason keep their cached record intact.</summary>
        private static void PreserveStored(DxfField field, DxfFieldDraft draft, int depth = 0)
        {
            if (field == null || draft == null || depth > MaxFieldDepth)
            {
                return;
            }

            if (draft.Evaluator != "_text")
            {
                draft.Shown = field.ShownText();
                CopyStoredRecord(field, draft);
            }
            else if (HasTagMark(field.Item.File.GroupsOf(field.Item)))
            {
                MarkTag(draft);
            }

            DxfField[] children = field.GetChildren();
            int childIndex = 0;

            foreach (DxfField child in children)
            {
                if (child != null && childIndex < draft.Children.Count)
                {
                    PreserveStored(child, draft.Children[childIndex++], depth + 1);
                }
            }
        }

        private static void CopyStoredRecord(DxfField field, DxfFieldDraft draft)
        {
            DxfItem item = field.Item;

            if (item == null)
            {
                return;
            }

            IReadOnlyList<DxfTypedValue> groups = item.File.GroupsOf(item);
            bool braced = false;
            int from = groups.Count;

            for (int g = 0; g < groups.Count; g++)
            {
                DxfTypedValue group = groups[g];

                if (group.TypeCode == 102)
                {
                    braced = group.Value.Trim().StartsWith("{", StringComparison.Ordinal);
                }
                else if (!braced && group.TypeCode == 100 && group.Value.Trim() == "AcDbField")
                {
                    from = g + 1;
                    break;
                }
            }

            List<DxfTypedValue> own = item.File.TailOf(item, from);
            int i = 0;

            while (i < own.Count && own[i].TypeCode != 91)
            {
                i++;
            }

            if (i >= own.Count)
            {
                return;
            }

            CopyStoredRecordGroups(own, i, draft);
        }

        private static void CopyStoredRecordGroups(
            IReadOnlyList<DxfTypedValue> own,
            int optionIndex,
            DxfFieldDraft draft
        )
        {
            int i = optionIndex;

            // Skip group 91 (Option, already read by ToDraft).
            i++;

            if (i < own.Count && own[i].TypeCode == 92)
            {
                draft.Filing = ParseInt(own[i++].Value, draft.Filing);
            }

            if (i < own.Count && own[i].TypeCode == 94)
            {
                draft.State = ParseInt(own[i++].Value, draft.State);
            }

            if (i < own.Count && own[i].TypeCode == 95)
            {
                draft.Status = ParseInt(own[i++].Value, draft.Status);
            }

            if (i < own.Count && own[i].TypeCode == 96)
            {
                draft.Error = ParseInt(own[i++].Value, draft.Error);
            }

            if (i < own.Count && own[i].TypeCode == 300)
            {
                draft.Message = own[i++].Value;
            }

            if (i < own.Count && own[i].TypeCode == 93)
            {
                int count = ParseInt(own[i++].Value, 0);
                draft.Data.Clear();

                for (int d = 0; d < count && i < own.Count; d++)
                {
                    if (own[i].TypeCode != 6)
                    {
                        break;
                    }

                    string key = own[i++].Value;
                    DxfFieldValue dataValue = ReadFieldValue(own, ref i, 2);
                    draft.Data.Add(new KeyValuePair<string, DxfFieldValue>(key, dataValue));
                }
            }

            while (i < own.Count && own[i].TypeCode != 7 && own[i].TypeCode != 301)
            {
                i++;
            }

            if (i < own.Count && own[i].TypeCode == 7)
            {
                i++;
                draft.Value = ReadFieldValue(own, ref i, 4);
            }

            if (string.IsNullOrEmpty(draft.Format))
            {
                draft.Format = !string.IsNullOrEmpty(draft.Value.Format)
                    ? draft.Value.Format
                    : DxfField.FormatOf(draft.Code);
            }

            for (int s = i; s < own.Count; s++)
            {
                if (own[s].TypeCode == 301)
                {
                    draft.Shown = own[s].Value;
                }
            }
        }

        private static DxfFieldValue ReadFieldValue(
            IReadOnlyList<DxfTypedValue> groups,
            ref int index,
            int defaultFlags
        )
        {
            var value = new DxfFieldValue();
            bool r2007 = false;

            if (index < groups.Count && groups[index].TypeCode == 93)
            {
                r2007 = true;
                value.Flags = ParseInt(groups[index++].Value, value.Flags);
            }

            if (index < groups.Count && groups[index].TypeCode == 90)
            {
                value.Type = ParseInt(groups[index++].Value, 0);
            }

            if (!r2007)
            {
                value.Flags = value.Type == 0 ? 1 : defaultFlags;
            }

            if (index < groups.Count && (!r2007 || (value.Flags & 1) == 0))
            {
                switch (value.Type)
                {
                    case 0:
                    case 1:
                        if (groups[index].TypeCode == 91)
                        {
                            value.Long = ParseInt(groups[index++].Value, 0);
                        }

                        break;
                    case 2:
                        if (groups[index].TypeCode == 140)
                        {
                            value.Double = ParseDouble(groups[index++].Value, 0.0);
                        }

                        break;
                    case 8:
                        if (groups[index].TypeCode == 92)
                        {
                            index++;
                        }

                        var hex = new StringBuilder();

                        while (index < groups.Count && groups[index].TypeCode == 310)
                        {
                            hex.Append(groups[index++].Value.Trim());
                        }

                        value.Date = DecodeFieldDate(hex.ToString());
                        break;
                    case 16:
                    case 32:
                        if (groups[index].TypeCode == 11)
                        {
                            value.X = ParseDouble(groups[index++].Value, 0.0);
                        }

                        if (index < groups.Count && groups[index].TypeCode == 21)
                        {
                            value.Y = ParseDouble(groups[index++].Value, 0.0);
                        }

                        if (value.Type == 32 && index < groups.Count && groups[index].TypeCode == 31)
                        {
                            value.Z = ParseDouble(groups[index++].Value, 0.0);
                        }

                        break;
                    case 64:
                        if (groups[index].TypeCode == 330)
                        {
                            value.Handle = groups[index++].Value.Trim();
                        }

                        break;
                    default:
                        if (groups[index].TypeCode == 1)
                        {
                            value.Text = groups[index++].Value;
                        }

                        break;
                }
            }

            if (r2007)
            {
                while (index < groups.Count)
                {
                    int code = groups[index].TypeCode;

                    if (code == 94)
                    {
                        value.Unit = ParseInt(groups[index++].Value, 0);
                    }
                    else if (code == 300)
                    {
                        value.Format = groups[index++].Value;
                    }
                    else if (code == 302)
                    {
                        value.Shown = groups[index++].Value;
                    }
                    else if (code == 304)
                    {
                        index++;
                        break;
                    }
                    else if (code == 6 || code == 7 || code == 301 || code == 98)
                    {
                        break;
                    }
                    else
                    {
                        index++;
                    }
                }
            }

            return value;
        }

        private static DateTime DecodeFieldDate(string hex)
        {
            if (string.IsNullOrEmpty(hex) || (hex.Length & 1) != 0)
            {
                return default(DateTime);
            }

            var bytes = new byte[hex.Length / 2];

            for (int i = 0; i < bytes.Length; i++)
            {
                if (
                    !byte.TryParse(
                        hex.Substring(i * 2, 2),
                        NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture,
                        out bytes[i]
                    )
                )
                {
                    return default(DateTime);
                }
            }

            if (bytes.Length >= 16)
            {
                int year = bytes[0] | (bytes[1] << 8);
                int month = bytes[2] | (bytes[3] << 8);
                int day = bytes[6] | (bytes[7] << 8);
                int hour = bytes[8] | (bytes[9] << 8);
                int minute = bytes[10] | (bytes[11] << 8);
                int second = bytes[12] | (bytes[13] << 8);
                int millisecond = bytes[14] | (bytes[15] << 8);

                if (
                    year >= 1
                    && year <= 9999
                    && month >= 1
                    && month <= 12
                    && day >= 1
                    && day <= DateTime.DaysInMonth(year, month)
                    && hour <= 23
                    && minute <= 59
                    && second <= 59
                    && millisecond <= 999
                )
                {
                    return new DateTime(year, month, day, hour, minute, second, millisecond);
                }

                return default(DateTime);
            }

            if (bytes.Length >= 4)
            {
                uint seconds = BitConverter.ToUInt32(bytes, 0);
                DateTime utc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds);
                return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local);
            }

            return default(DateTime);
        }

        private static int ParseInt(string text, int fallback) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;

        private static double ParseDouble(string text, double fallback) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                ? value
                : fallback;

        /// <summary>Whether any field of a draft is evaluated for a reason.</summary>
        private static bool Holds(DxfFieldDraft draft, int reason, int depth = 0)
        {
            if (draft == null || depth > MaxFieldDepth)
            {
                return false;
            }

            if (draft.Evaluator != "_text" && (draft.Option & reason) != 0)
            {
                return true;
            }

            foreach (DxfFieldDraft child in draft.Children)
            {
                if (Holds(child, reason, depth + 1))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The text of a handle: an entity of a space, an attribute of an insert of a space, or an entity of a block definition, the
        /// last two read into <paramref name="others"/> the first time one is asked for.
        /// </summary>
        internal static DxfEntity TextOf(CadDocument document, string handle, ref Dictionary<string, DxfEntity> others)
        {
            DxfEntity entity = document.FindEntity(handle);

            if (entity != null)
            {
                return entity;
            }

            if (others == null)
            {
                others = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

                foreach (CadSpace space in document.Spaces)
                {
                    foreach (DxfBlockReference insert in space.Block.OfType<DxfBlockReference>())
                    {
                        foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                        {
                            if (attribute.Handle != null && !others.ContainsKey(attribute.Handle))
                            {
                                others.Add(attribute.Handle, attribute);
                            }
                        }
                    }
                }

                foreach (DxfBlockTableRecord block in document.Database.BlockTable)
                {
                    foreach (DxfEntity inside in block)
                    {
                        if (inside.Handle != null && !others.ContainsKey(inside.Handle))
                        {
                            others.Add(inside.Handle, inside);
                        }
                    }
                }
            }

            return others.TryGetValue(handle, out DxfEntity found) && !found.IsErased ? found : null;
        }

        /// <summary>Whether a drawing keeps a list of fields (ACAD_FIELDLIST), without which no text or cell of it holds one.</summary>
        internal static bool HasFieldList(DxfDatabase database) => FieldListOf(database.File) != null;

        private static DxfDBObject FieldListOf(DxfFile file)
        {
            string root = file.KeptRootDictionaryHandle();
            DxfItem rootItem = root == null ? null : file.ObjectItem(root);

            if (
                rootItem == null
                || !(DxfDBObject.OfObject(rootItem) is DxfDBDictionary dictionary)
                || !dictionary.Contains("ACAD_FIELDLIST")
            )
            {
                return null;
            }

            DxfDBObject list = dictionary.GetAt("ACAD_FIELDLIST");
            return list?.Item == null || list.Item.Type != "FIELDLIST" ? null : list;
        }

        /// <summary>The handles of the TEXTs and MTEXTs that hold a field, in the order of the drawing's list of fields.</summary>
        internal static List<string> TextsWithFields(CadDocument document)
        {
            var handles = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            DxfFile file = document.Database.File;
            DxfDBObject list = FieldListOf(file);

            if (list == null)
            {
                return handles;
            }

            foreach (DxfTypedValue group in file.ObjectGroupsOf(list.Item))
            {
                if (group.TypeCode != 330)
                {
                    continue;
                }

                DxfItem field = file.ObjectItem(group.Value);

                if (field == null || field.IsRemoved || field.Type != "FIELD")
                {
                    continue;
                }

                // A field of a text: owned by the dictionary ACAD_FIELD of its extension dictionary, owned by the text.
                DxfItem fields = OwnerItem(file, field);
                DxfItem extension = fields == null || fields.Type != "DICTIONARY" ? null : OwnerItem(file, fields);
                string owner = extension == null || extension.Type != "DICTIONARY" ? null : file.OwnerOf(extension);

                if (owner != null && seen.Add(owner))
                {
                    handles.Add(owner);
                }
            }

            return handles;
        }

        /// <summary>
        /// The handles of the tables that hold a field in a cell (a field or a formula): those whose field the drawing's list of
        /// fields names as owned by the table, in its order, then the tables of the spaces whose cells point at a field, in the
        /// order of the spaces. The list is not all of them: the fields a table's cells hold are not always in it (a drawing
        /// written before they were listed, a field AutoCAD owns by the text of the table's block).
        /// </summary>
        internal static List<string> TablesWithFields(CadDocument document)
        {
            var handles = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            DxfFile file = document.Database.File;
            string root = file.KeptRootDictionaryHandle();
            DxfItem rootItem = root == null ? null : file.ObjectItem(root);

            if (
                rootItem != null
                && DxfDBObject.OfObject(rootItem) is DxfDBDictionary dictionary
                && dictionary.Contains("ACAD_FIELDLIST")
            )
            {
                DxfDBObject list = dictionary.GetAt("ACAD_FIELDLIST");

                if (list?.Item != null && list.Item.Type == "FIELDLIST")
                {
                    foreach (DxfTypedValue group in file.ObjectGroupsOf(list.Item))
                    {
                        DxfItem field = group.TypeCode == 330 ? file.ObjectItem(group.Value) : null;
                        DxfItem owner =
                            field == null || field.IsRemoved || field.Type != "FIELD" ? null : OwnerItem(file, field);

                        if (
                            owner != null
                            && owner.Type == "ACAD_TABLE"
                            && owner.Handle != null
                            && seen.Add(owner.Handle)
                        )
                        {
                            handles.Add(owner.Handle);
                        }
                    }
                }
            }

            foreach (CadSpace space in document.Spaces)
            {
                // By the type of the item, so that the other entities of a drawing of 100 000 are not wrapped to be asked.
                foreach (
                    DxfTable table in space
                        .Block.AllItems()
                        .Where(i => i.Type == "ACAD_TABLE")
                        .Select(DxfEntity.Of)
                        .OfType<DxfTable>()
                )
                {
                    if (!table.IsErased && table.Handle != null && !seen.Contains(table.Handle) && HoldsField(table))
                    {
                        seen.Add(table.Handle);
                        handles.Add(table.Handle);
                    }
                }
            }

            return handles;
        }

        /// <summary>How many cells of a table hold a field or formula; 0 if unreadable.</summary>
        internal static int FieldCellCount(DxfTable table)
        {
            try
            {
                return table.GetFieldCells().Count;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                GeometryHelperLog.Warn(
                    "CadFields: the cells of the table " + table.Handle + " were not read.",
                    exception
                );
                return 0;
            }
        }

        internal static bool HoldsField(DxfTable table) => FieldCellCount(table) > 0;

        private static DxfItem OwnerItem(DxfFile file, DxfItem item)
        {
            string owner = file.OwnerOf(item);
            return owner == null ? null : file.ObjectItem(owner);
        }

        // ---- Evaluation ----

        private static bool IsFresh(DxfFieldDraft field) => field.Status == 1 && field.State == DxfFieldDraft.Fresh;

        /// <summary>
        /// Evaluates a text field and the fields it holds: each child's value, state and status, the words the code comes to
        /// (each field's words in its place, escaped as an MTEXT's words are for an MTEXT) and the checksum of them kept by the text
        /// field. Written into the draft.
        /// </summary>
        /// <param name="draft">The text field, or one field.</param>
        /// <param name="context">What it is evaluated against.</param>
        /// <param name="mtext">Whether the words are an MTEXT's, whose backslashes and braces are escaped.</param>
        /// <returns>The words.</returns>
        internal static string Evaluate(DxfFieldDraft draft, CadFieldContext context, bool mtext)
        {
            if (draft.Evaluator != "_text")
            {
                if (context.Reason == CadFieldContexts.Demand || IsFresh(draft) || Holds(draft, context.Reason))
                {
                    EvaluateOne(draft, context);
                }

                return mtext ? CadMTextContent.Escape(draft.Shown) : draft.Shown;
            }

            foreach (DxfFieldDraft child in draft.Children)
            {
                if (context.Reason == CadFieldContexts.Demand || IsFresh(child) || Holds(child, context.Reason))
                {
                    EvaluateOne(child, context);
                }
            }

            string code = draft.Code;
            var text = new StringBuilder();
            int at = 0;

            while (at < code.Length)
            {
                int open = code.IndexOf("%<\\_FldIdx ", at, StringComparison.Ordinal);
                int close = open < 0 ? -1 : code.IndexOf(">%", open, StringComparison.Ordinal);

                if (close < 0)
                {
                    text.Append(code, at, code.Length - at);
                    break;
                }

                text.Append(code, at, open - at);

                if (
                    int.TryParse(
                        code.Substring(open + 11, close - open - 11),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out int index
                    )
                    && index < draft.Children.Count
                )
                {
                    string shown = draft.Children[index].Shown;
                    text.Append(mtext ? CadMTextContent.Escape(shown) : shown);
                }
                else
                {
                    text.Append(code, open, close + 2 - open);
                }

                at = close + 2;
            }

            string words = text.ToString();
            // AutoCAD writes the state of the text field of an MTEXT with its modified bit set (13), that of a TEXT without (9).
            draft.State = mtext ? 13 : 9;
            draft.Status = 2;
            draft.Error = 0;
            draft.Data.RemoveAll(d => d.Key != TagMarkKey);
            draft.Data.Add(
                new KeyValuePair<string, DxfFieldValue>(
                    DxfField.ChecksumKey,
                    DxfFieldValue.Checksum(DxfField.Checksum(words))
                )
            );
            draft.Value = new DxfFieldValue { Flags = 3 };
            draft.Shown = string.Empty;
            return words;
        }

        /// <summary>Evaluates one field: its nested children first, then its words, value, state, status and error.</summary>
        private static void EvaluateOne(DxfFieldDraft field, CadFieldContext context, int depth = 0)
        {
            if (depth > MaxFieldDepth)
            {
                Fail(field, DxfField.FormatOf(field.Code), 8, 0, 43);
                return;
            }

            foreach (DxfFieldDraft nested in field.Children)
            {
                if (context.Reason == CadFieldContexts.Demand || IsFresh(nested) || Holds(nested, context.Reason))
                {
                    EvaluateOne(nested, context, depth + 1);
                }
            }

            if (context.Reason != CadFieldContexts.Demand && !IsFresh(field) && (field.Option & context.Reason) == 0)
            {
                return;
            }

            if (field.Evaluator == "AcSm")
            {
                CadSheetSetFields.Evaluate(field, context);
                return;
            }

            field.Status = 2;
            field.Error = 0;
            field.Message = string.Empty;
            field.Data.Clear();
            string format = DxfField.FormatOf(field.Code);
            field.Format = format;

            switch (field.Evaluator)
            {
                case "AcVar":
                    Variable(field, format, context);
                    break;
                case "AcObjProp":
                case "AcObjProp.16.2":
                    ObjectProperty(field, format, context);
                    break;
                case "AcDiesel":
                    Diesel(field, format, context);
                    break;
                case "AcExpr":
                    Formula(field, format, context);
                    break;
                default:
                    Fail(field, format, 4, 0, 41);
                    break;
            }
        }

        /// <summary>A field that came to nothing: its status and error, the words ####.</summary>
        private static void Fail(DxfFieldDraft field, string format, int status, int error, int state)
        {
            field.Status = status;
            field.Error = error;
            field.State = state;
            field.Value = DxfFieldValue.None(format);
            field.Shown = Error;
        }

        /// <summary>A field with nothing to show, as the date of a drawing never saved: ----.</summary>
        private static void Nothing(DxfFieldDraft field, string format)
        {
            field.State = 43;
            field.Value = DxfFieldValue.None(format);
            field.Shown = NoValue;
        }

        /// <summary>A field that came to a value and the words it shows.</summary>
        private static void Done(DxfFieldDraft field, string format, DxfFieldValue value, string shown)
        {
            value.Flags = 4;
            value.Format = format;
            value.Shown = shown;
            field.State = 59;
            field.Value = value;
            field.Shown = shown;
        }

        private static void Text(DxfFieldDraft field, string format, string text)
        {
            CadFieldFormat parsed = CadFieldFormat.Parse(format);
            Done(field, format, new DxfFieldValue { Type = 4, Text = text }, parsed.Words(text));
        }

        // The name of an AcVar field: what follows the evaluator up to a blank or a switch (CustomDP.<name> may contain spaces up to a switch).
        private static string NameOf(string code, string evaluator)
        {
            string rest = code.Substring(Math.Min(code.Length, evaluator.Length + 1)).TrimStart();

            if (rest.StartsWith("CustomDP.", StringComparison.OrdinalIgnoreCase))
            {
                int slash = rest.IndexOf('\\');
                return (slash < 0 ? rest : rest.Substring(0, slash)).TrimEnd();
            }

            int end = 0;

            while (end < rest.Length && !char.IsWhiteSpace(rest[end]) && rest[end] != '\\')
            {
                end++;
            }

            return rest.Substring(0, end);
        }

        private static void Variable(DxfFieldDraft field, string format, CadFieldContext context)
        {
            string name = NameOf(field.Code, "\\AcVar");
            field.Data.Add(new KeyValuePair<string, DxfFieldValue>("Variable", DxfFieldValue.Named(name)));
            CadDocument document = context.Document;
            DxfDatabase database = document.Database;
            CadFieldFormat parsed = CadFieldFormat.Parse(format);

            switch (name.ToUpperInvariant())
            {
                case "DATE":
                    Done(
                        field,
                        format,
                        new DxfFieldValue { Type = 8, Date = context.Now },
                        CadFieldFormat.Date(context.Now, format, context.Culture)
                    );
                    return;
                case "CREATEDATE":
                    DateTime created = database.Tdcreate;

                    if (created == default(DateTime))
                    {
                        Nothing(field, format);
                    }
                    else
                    {
                        Done(
                            field,
                            format,
                            new DxfFieldValue { Type = 8, Date = created },
                            CadFieldFormat.Date(created, format, context.Culture)
                        );
                    }

                    return;
                case "SAVEDATE":
                    DateTime saved = document.FieldsOfCopy.Time ?? database.Tdupdate;

                    if (saved == default(DateTime))
                    {
                        Nothing(field, format);
                    }
                    else
                    {
                        Done(
                            field,
                            format,
                            new DxfFieldValue { Type = 8, Date = saved },
                            CadFieldFormat.Date(saved, format, context.Culture)
                        );
                    }

                    return;
                case "PLOTDATE":
                case "PAPERSIZE":
                case "PLOTSTYLETABLE":
                case "DEVICENAME":
                case "PAGESETUPNAME":
                case "PLOTORIENTATION":
                case "PLOTSCALE":
                    Plot(field, name.ToUpperInvariant(), format, context);
                    return;
                case "FILENAME":
                    FileName(field, format, context, parsed);
                    return;
                case "FILESIZE":
                    string path = document.FileSizedBy ?? document.FileName;

                    if (string.IsNullOrEmpty(path) || !CadShareProbe.Shared.FileExists(path))
                    {
                        Nothing(field, format);
                        return;
                    }

                    long size = new FileInfo(path).Length;
                    Done(
                        field,
                        format,
                        new DxfFieldValue { Type = 1, Long = (int)Math.Min(size, int.MaxValue) },
                        parsed.IsNumeric
                            ? parsed.WholeNumber(size, database)
                            : size.ToString(CultureInfo.InvariantCulture)
                    );
                    return;
                case "AUTHOR":
                    Summary(field, format, context.GetSummaryInfo().Author);
                    return;
                case "TITLE":
                    Summary(field, format, context.GetSummaryInfo().Title);
                    return;
                case "SUBJECT":
                    Summary(field, format, context.GetSummaryInfo().Subject);
                    return;
                case "KEYWORDS":
                    Summary(field, format, context.GetSummaryInfo().Keywords);
                    return;
                case "COMMENTS":
                    Summary(field, format, context.GetSummaryInfo().Comments);
                    return;
                case "HYPERLINKBASE":
                    Summary(field, format, context.GetSummaryInfo().HyperlinkBase);
                    return;
                case "LASTSAVEDBY":
                    Summary(field, format, context.GetSummaryInfo().LastSavedBy);
                    return;
                case "REVISIONNUMBER":
                    Summary(field, format, context.GetSummaryInfo().RevisionNumber);
                    return;
                case "LOGIN":
                    Text(field, format, context.Login ?? string.Empty);
                    return;
            }

            if (name.StartsWith("CustomDP.", StringComparison.OrdinalIgnoreCase))
            {
                CustomProperty(field, name.Substring(9), format, context);
                return;
            }

            string value = SystemVariable(name, context);

            if (value == null)
            {
                Fail(field, format, 64, 3, 43);
                return;
            }

            if (
                parsed.BooleanFormat >= 0
                && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int whole)
            )
            {
                Done(field, format, new DxfFieldValue { Type = 1, Long = whole }, parsed.Boolean(whole != 0));
                return;
            }

            if ((parsed.HasPointMask || parsed.IsNumeric) && TryParsePoint(value, out double[] coords))
            {
                FormatPoint(field, format, parsed, coords, database);
                return;
            }

            if (
                parsed.IsNumeric
                && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                && !double.IsNaN(number)
                && !double.IsInfinity(number)
            )
            {
                Done(
                    field,
                    format,
                    new DxfFieldValue { Type = 2, Double = number },
                    parsed.Number(number, false, database)
                );
                return;
            }

            Text(field, format, value);
        }

        private static void CustomProperty(DxfFieldDraft field, string key, string format, CadFieldContext context)
        {
            foreach (KeyValuePair<string, string> entry in context.GetSummaryInfo().CustomProperties)
            {
                if (string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    Summary(field, format, entry.Value);
                    return;
                }
            }

            Fail(field, format, 64, 3, 43);
        }

        private static bool TryParsePoint(string text, out double[] coords)
        {
            coords = null;

            if (string.IsNullOrEmpty(text) || text.IndexOf(',') < 0)
            {
                return false;
            }

            string[] parts = text.Split(',');

            if (parts.Length != 2 && parts.Length != 3)
            {
                return false;
            }

            var values = new double[parts.Length];

            for (int i = 0; i < parts.Length; i++)
            {
                if (
                    !double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double coord)
                    || double.IsNaN(coord)
                    || double.IsInfinity(coord)
                )
                {
                    return false;
                }

                values[i] = coord;
            }

            coords = values;
            return true;
        }

        private static void FormatPoint(
            DxfFieldDraft field,
            string format,
            CadFieldFormat parsed,
            double[] coords,
            DxfDatabase database
        )
        {
            var shown = new List<string>(coords.Length);
            int mask = parsed.PointMask;

            if ((mask & 1) != 0 && coords.Length >= 1)
            {
                shown.Add(parsed.IsNumeric ? parsed.Number(coords[0], false, database) : Six(coords[0]));
            }

            if ((mask & 2) != 0 && coords.Length >= 2)
            {
                shown.Add(parsed.IsNumeric ? parsed.Number(coords[1], false, database) : Six(coords[1]));
            }

            if ((mask & 4) != 0 && coords.Length >= 3)
            {
                shown.Add(parsed.IsNumeric ? parsed.Number(coords[2], false, database) : Six(coords[2]));
            }

            Done(
                field,
                format,
                new DxfFieldValue
                {
                    Type = 32,
                    X = coords.Length >= 1 ? coords[0] : 0.0,
                    Y = coords.Length >= 2 ? coords[1] : 0.0,
                    Z = coords.Length >= 3 ? coords[2] : 0.0,
                },
                string.Join(", ", shown)
            );
        }

        private static void Summary(DxfFieldDraft field, string format, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                Nothing(field, format);
                return;
            }

            Text(field, format, value);
        }

        /// <summary>
        /// The value of a system variable as a field shows it: the session's where there is one (a real to six places), else the
        /// header's, the current tab, the drawing's name and the login; null where there is none.
        /// </summary>
        internal static string SystemVariable(string name, CadFieldContext context)
        {
            string text = context.Variable?.Invoke(name);

            if (text != null)
            {
                return text;
            }

            switch (name.ToUpperInvariant())
            {
                case "CTAB":
                    return context.Document.CurrentSpace?.Name ?? "Model";
                case "DWGNAME":
                    return string.IsNullOrEmpty(context.Document.FileName)
                        ? "Drawing1.dwg"
                        : Path.GetFileName(context.Document.FileName);
                case "DWGPREFIX":
                    if (string.IsNullOrEmpty(context.Document.FileName))
                    {
                        return string.Empty;
                    }

                    string dir = Path.GetDirectoryName(context.Document.FileName);
                    return string.IsNullOrEmpty(dir)
                        ? string.Empty
                        : (
                            dir.EndsWith("\\", StringComparison.Ordinal) || dir.EndsWith("/", StringComparison.Ordinal)
                                ? dir
                                : dir + Path.DirectorySeparatorChar
                        );
                case "LOGINNAME":
                    return context.Login;
            }

            IReadOnlyList<DxfTypedValue> header = context.Document.Database.File.HeaderOf(
                "$" + name.ToUpperInvariant()
            );

            if (header == null || header.Count == 0)
            {
                return null;
            }

            if (header.Count >= 2 && header[0].TypeCode == 10)
            {
                var parts = new List<string>();

                foreach (DxfTypedValue group in header)
                {
                    parts.Add(Real(group.Value));
                }

                return string.Join(", ", parts);
            }

            DxfTypedValue first = header[0];
            return first.TypeCode >= 38 && first.TypeCode <= 59 ? Real(first.Value) : first.Value.Trim();
        }

        private static string Real(string value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                ? number.ToString("F6", CultureInfo.InvariantCulture)
                : value;

        /// <summary>The name of the file: its path, name and extension as the format's %fn says, empty parts left out; ---- where none is left.</summary>
        private static void FileName(DxfFieldDraft field, string format, CadFieldContext context, CadFieldFormat parsed)
        {
            string path = context.Document.FieldsOfCopy.Name ?? context.Document.FileName;
            string directory = string.Empty;
            string name = "Drawing1";
            string extension = "dwg";

            if (!string.IsNullOrEmpty(path))
            {
                directory = Path.GetDirectoryName(path) ?? string.Empty;
                name = Path.GetFileNameWithoutExtension(path);
                extension = Path.GetExtension(path).TrimStart('.');
            }

            int parts = parsed.FileParts;
            var text = new StringBuilder();

            if ((parts & 1) != 0 && directory.Length > 0)
            {
                text.Append(directory);
            }

            if ((parts & 2) != 0 && name.Length > 0)
            {
                if (text.Length > 0 && text[text.Length - 1] != '\\')
                {
                    text.Append('\\');
                }

                text.Append(name);
            }

            if ((parts & 4) != 0 && extension.Length > 0)
            {
                if (text.Length > 0)
                {
                    text.Append('.');
                }

                text.Append(extension);
            }

            if (text.Length == 0)
            {
                Nothing(field, format);
                return;
            }

            Done(field, format, new DxfFieldValue { Type = 4, Text = text.ToString() }, parsed.Words(text.ToString()));
        }

        /// <summary>The variables of the page setup of the layout owning the field (or current space); ---- where none.</summary>
        private static void Plot(DxfFieldDraft field, string name, string format, CadFieldContext context)
        {
            if (name == "PLOTDATE")
            {
                if (context.Reason == CadFieldContexts.Plot)
                {
                    Done(
                        field,
                        format,
                        new DxfFieldValue { Type = 8, Date = context.Now },
                        CadFieldFormat.Date(context.Now, format, context.Culture)
                    );
                    return;
                }

                // AutoCAD 2021 keeps a previously plotted date across non-plot updates (status 32 = kContextError) and shows ---- until plotted.
                if (field.Value != null && field.Value.Type == 8 && field.Value.Date != default(DateTime))
                {
                    DateTime plotted = field.Value.Date;
                    Done(
                        field,
                        format,
                        new DxfFieldValue { Type = 8, Date = plotted },
                        CadFieldFormat.Date(plotted, format, context.Culture)
                    );
                    field.Status = 32;
                    return;
                }

                if (!string.IsNullOrEmpty(field.Shown) && field.Shown != NoValue && field.Shown != Error)
                {
                    Done(field, format, new DxfFieldValue { Type = 4, Text = field.Shown }, field.Shown);
                    field.Status = 32;
                    return;
                }

                Nothing(field, format);
                field.Status = 32;
                return;
            }

            DxfLayout layout = OwningLayout(context);

            if (name == "PLOTSCALE")
            {
                if (layout == null)
                {
                    Nothing(field, format);
                    return;
                }

                DxfCustomScale custom = layout.CustomPrintScale;
                double scale =
                    custom.Numerator > 0.0
                    && custom.Denominator > 0.0
                    && !double.IsInfinity(custom.Numerator / custom.Denominator)
                        ? custom.Numerator / custom.Denominator
                        : 1.0;
                CadFieldFormat parsed = CadFieldFormat.Parse(format);
                Done(
                    field,
                    format,
                    new DxfFieldValue { Type = 2, Double = scale },
                    parsed.IsNumeric ? parsed.Number(scale, false, context.Document.Database) : Six(scale)
                );
                return;
            }

            string value = null;

            if (layout != null)
            {
                switch (name)
                {
                    case "PAGESETUPNAME":
                        value = layout.PlotSettingsName;
                        break;
                    case "DEVICENAME":
                        value =
                            string.IsNullOrEmpty(layout.PlotConfigurationName)
                            || string.Equals(
                                layout.PlotConfigurationName,
                                CadPlotSettings.NoneDevice,
                                StringComparison.OrdinalIgnoreCase
                            )
                                ? "None"
                                : layout.PlotConfigurationName;
                        break;
                    case "PLOTSTYLETABLE":
                        value = layout.CurrentStyleSheet;
                        break;
                    case "PAPERSIZE":
                        value = layout.CanonicalMediaName;
                        break;
                    case "PLOTORIENTATION":
                        GeoPoint2 paper = layout.PlotPaperSize;
                        bool turned =
                            layout.PlotRotation == DxfPlotRotation.Degrees090
                            || layout.PlotRotation == DxfPlotRotation.Degrees270;
                        value = (paper.X > paper.Y) ^ turned ? "Landscape" : "Portrait";
                        break;
                }
            }

            if (string.IsNullOrEmpty(value))
            {
                Nothing(field, format);
                return;
            }

            Text(field, format, value);
        }

        /// <summary>The layout owning <see cref="CadFieldContext.Entity"/>, falling back to the document's current space.</summary>
        private static DxfLayout OwningLayout(CadFieldContext context)
        {
            string block = context.Entity?.BlockName;

            if (!string.IsNullOrEmpty(block))
            {
                foreach (DxfLayout candidate in context.Document.Database.Layouts)
                {
                    if (
                        candidate.BlockTableRecord != null
                        && string.Equals(candidate.BlockTableRecord.Name, block, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return candidate;
                    }
                }
            }

            return context.Document.CurrentSpace?.Layout;
        }

        private static void ObjectProperty(DxfFieldDraft field, string format, CadFieldContext context)
        {
            // Object(%<\_ObjIdx 0>%).Name
            string code = field.Code;
            int close = code.IndexOf(").", StringComparison.Ordinal);
            int open = code.IndexOf("%<\\_ObjIdx ", StringComparison.Ordinal);
            int mark = open < 0 ? -1 : code.IndexOf(">%", open, StringComparison.Ordinal);
            int index =
                open >= 0
                && mark > open
                && int.TryParse(
                    code.Substring(open + 11, mark - open - 11),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int parsedIndex
                )
                    ? parsedIndex
                    : -1;

            if (close < 0 || index < 0 || index >= field.Objects.Count)
            {
                Fail(field, format, 8, 0, 43);
                return;
            }

            string rest = code.Substring(close + 2);
            int end = 0;

            while (end < rest.Length && !char.IsWhiteSpace(rest[end]) && rest[end] != '\\')
            {
                end++;
            }

            string property = rest.Substring(0, end);
            string handle = field.Objects[index];
            field.Data.Add(new KeyValuePair<string, DxfFieldValue>("ObjectPropertyId", DxfFieldValue.Object(handle)));
            field.Data.Add(
                new KeyValuePair<string, DxfFieldValue>("ObjectPropertyName", DxfFieldValue.Named(property))
            );
            DxfEntity entity = context.Document.FindEntity(handle);
            CadFieldProperty found = entity == null ? null : CadFieldProperties.Find(entity, property);

            if (found == null)
            {
                Fail(field, format, 64, 3, 43);
                return;
            }

            DxfDatabase database = context.Document.Database;
            object value;

            try
            {
                value = found.ReadValue(entity, context.Document);
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    || exception is ArgumentException
                    || exception is NullReferenceException
                )
            {
                Fail(field, format, 64, 3, 43);
                return;
            }

            CadFieldFormat parsed = CadFieldFormat.Parse(format);

            switch (found.Kind)
            {
                case CadFieldKind.Text:
                    string textValue = (string)value;

                    if (string.IsNullOrEmpty(textValue))
                    {
                        Nothing(field, format);
                    }
                    else
                    {
                        Done(field, format, new DxfFieldValue { Type = 4, Text = textValue }, parsed.Words(textValue));
                    }

                    break;
                case CadFieldKind.Whole:
                    int whole = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                    Done(
                        field,
                        format,
                        new DxfFieldValue { Type = 1, Long = whole },
                        parsed.BooleanFormat >= 0 ? parsed.Boolean(whole != 0)
                            : parsed.IsNumeric ? parsed.WholeNumber(whole, database)
                            : whole.ToString(CultureInfo.InvariantCulture)
                    );
                    break;
                case CadFieldKind.Point:
                    // A region's centroid is two numbers.
                    double[] at =
                        value is GeoPoint2 flat ? new[] { flat.X, flat.Y }
                        : value is GeoPoint3 point ? new[] { point.X, point.Y, point.Z }
                        : throw new InvalidOperationException(CadTexts.Get("cmd.fields.not-a-point"));
                    FormatPoint(field, format, parsed, at, database);
                    break;
                default:
                    double real = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                    Done(
                        field,
                        format,
                        new DxfFieldValue { Type = 2, Double = real },
                        parsed.IsNumeric ? parsed.Number(real, found.Kind == CadFieldKind.Angle, database) : Six(real)
                    );
                    break;
            }
        }

        private static string Six(double value) => value.ToString("F6", CultureInfo.InvariantCulture);

        private static void Diesel(DxfFieldDraft field, string format, CadFieldContext context)
        {
            string expression = StripFormat(field.Code, "\\AcDiesel ");
            field.Data.Add(
                new KeyValuePair<string, DxfFieldValue>("DieselExpression", DxfFieldValue.Named(expression))
            );

            if (string.IsNullOrWhiteSpace(expression))
            {
                Fail(field, format, 8, 0, 43);
                return;
            }

            var diesel = new CadDiesel(name => SystemVariable(name, context), context.Now, context.Culture);
            string words = diesel.Evaluate(expression);

            // A variable neither the session nor the header holds (USERS1 to USERS5, one this app does not register) cannot be worked
            // out: a field that showed words keeps them, and one that showed none shows the error text.
            if (diesel.VariableMissed && !string.IsNullOrEmpty(field.Shown))
            {
                Done(field, format, new DxfFieldValue { Type = 4, Text = field.Shown }, field.Shown);
                return;
            }

            if (words.Length == 0)
            {
                Nothing(field, format);
                return;
            }

            Text(field, format, words);
        }

        private static void Formula(DxfFieldDraft field, string format, CadFieldContext context)
        {
            string expression = StripFormat(field.Code, "\\AcExpr ");

            if (field.Children.Count > 0 && !ExpandChildren(expression, field.Children, out expression))
            {
                Fail(field, format, 8, 0, 43);
                return;
            }

            // AutoCAD works whole numbers in 32 bits: 3000000000 and 2147483647+1 show #### there, 3000000000.0 and 3e9 do not.
            if (
                !CadFieldFormula.TryEvaluate(expression, out double value, out bool whole)
                || (whole && (value > int.MaxValue || value < int.MinValue))
            )
            {
                Fail(field, format, 8, 0, 43);
                return;
            }

            DxfDatabase database = context.Document.Database;
            CadFieldFormat parsed = CadFieldFormat.Parse(format);

            if (whole)
            {
                int rounded = (int)Math.Round(value);
                Done(
                    field,
                    format,
                    new DxfFieldValue { Type = 1, Long = rounded },
                    parsed.BooleanFormat >= 0 ? parsed.Boolean(rounded != 0)
                        : parsed.IsNumeric ? parsed.WholeNumber(value, database)
                        : rounded.ToString(CultureInfo.InvariantCulture)
                );
                return;
            }

            Done(
                field,
                format,
                new DxfFieldValue { Type = 2, Double = value },
                parsed.IsNumeric ? parsed.Number(value, false, database) : Six(value)
            );
        }

        /// <summary>Replaces each <c>%&lt;\_FldIdx n&gt;%</c> in a formula with its child field's evaluated value; false if any referenced child failed or is out of range.</summary>
        private static bool ExpandChildren(string expression, IList<DxfFieldDraft> children, out string expanded)
        {
            var text = new StringBuilder();
            int at = 0;

            while (at < expression.Length)
            {
                int open = expression.IndexOf("%<\\_FldIdx ", at, StringComparison.Ordinal);
                int close = open < 0 ? -1 : expression.IndexOf(">%", open, StringComparison.Ordinal);

                if (close < 0)
                {
                    text.Append(expression, at, expression.Length - at);
                    break;
                }

                text.Append(expression, at, open - at);

                if (
                    !int.TryParse(
                        expression.Substring(open + 11, close - open - 11),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out int index
                    )
                    || index < 0
                    || index >= children.Count
                )
                {
                    expanded = string.Empty;
                    return false;
                }

                DxfFieldDraft child = children[index];

                if (child.Shown == Error || child.Shown == NoValue)
                {
                    expanded = string.Empty;
                    return false;
                }

                if (child.Value != null && child.Value.Type == 2)
                {
                    text.Append(child.Value.Double.ToString("R", CultureInfo.InvariantCulture));
                }
                else if (child.Value != null && child.Value.Type == 1)
                {
                    text.Append(child.Value.Long.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    text.Append(child.Shown);
                }

                at = close + 2;
            }

            expanded = text.ToString();
            return true;
        }
    }
}
