using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The kinds of dimension AutoCAD 2021 keeps a child style for, each the digit of the child's name (ISO-25$4 is ISO-25's
    /// for radius): linear also aligned, rotated and arc length, radius also jogged, leader LEADER and QLEADER.
    /// </summary>
    internal enum CadDimStyleKind
    {
        Linear = 0,
        Angular = 2,
        Diameter = 3,
        Radius = 4,
        Ordinate = 6,
        Leader = 7,
    }

    /// <summary>
    /// The edits of the dimension style table, as AutoCAD's Dimension Style Manager (DIMSTYLE) makes them: each one undo step
    /// through <see cref="CadDocument.ApplyEdit"/>, refused where AutoCAD refuses it. A style's variables travel as values by
    /// their names (<c>Dimasz</c>, <c>Dimtxt</c>), the names of the library's <see cref="DxfDimStyleTableRecord"/>; an
    /// arrowhead as its name in <see cref="CadArrowheads.Names"/> (Closed filled for none), a text style or a linetype as its
    /// name, null for none.
    /// </summary>
    /// <remarks>
    /// A style changed draws again the dimensions drawn in it, each from its points as the DIM commands make it (linear,
    /// aligned, ordinate, radius, diameter, jogged radius, angular and arc length), but those an owner keeps, those whose
    /// picture is not a block of their own and those a picture cannot be made of (a two-line angular dimension whose lines do
    /// not meet), which keep their pictures until AutoCAD next draws them. The display then draws again only what reads the
    /// style: those dimensions, the leaders and tolerances that name it, and the INSERTs and dimensions that draw a block that
    /// holds such a dimension (through the picture of a dimension too, which can hold an INSERT of an arrowhead block), so that
    /// on a plan of 300 000 lines and 10 such dimensions the lines keep their items (<see cref="CadDocument.Changed"/> names
    /// those entities and their spaces, and no space where no entity reads the style).
    /// </remarks>
    public static partial class CadDimStyleEditor
    {
        private static readonly Lazy<IReadOnlyList<PropertyInfo>> StyleProperties = new Lazy<
            IReadOnlyList<PropertyInfo>
        >(() => PropertiesOf(typeof(DxfDimStyleTableRecord)));

        private static readonly Lazy<IReadOnlyList<PropertyInfo>> DimensionProperties = new Lazy<
            IReadOnlyList<PropertyInfo>
        >(() =>
            PropertiesOf(typeof(DxfDimension)).Where(p => StyleProperties.Value.Any(s => s.Name == p.Name)).ToList()
        );

        /// <summary>Gets the names of the variables a style has, as the library names them, in ordinal order: Dimadec to Dimzin.</summary>
        public static IReadOnlyList<string> VariableNames => StyleProperties.Value.Select(p => p.Name).ToList();

        /// <summary>Gets the name of the current dimension style (<c>$DIMSTYLE</c>), as the table spells it; the first style where the header names none the drawing has.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The name; null where the drawing has no dimension style.</returns>
        public static string Current(DxfDatabase database)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            string name;

            try
            {
                name = database.Dimstyle;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                name = null;
            }

            if (!string.IsNullOrEmpty(name) && database.DimStyleTable.Has(name))
            {
                return database.DimStyleTable[name].Name;
            }

            return database.DimStyleTable.Has("Standard")
                ? database.DimStyleTable["Standard"].Name
                : database.DimStyleTable.Select(s => s.Name).FirstOrDefault();
        }

        /// <summary>
        /// Gets the styles the boxes list to choose from: those of the table but the ones AutoCAD keeps for one kind of
        /// dimension of another (<c>ISO-25$0</c> beside <c>ISO-25</c>, which the Manager lists beneath its parent), in the order
        /// of the table; none of an external reference's. A name with $ that is
        /// no child (<c>A$B</c>, <c>ISO-25$1</c>, <c>ISO-25$0</c> where there is no <c>ISO-25</c>) is a style of its own.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The styles.</returns>
        public static IReadOnlyList<DxfDimStyleTableRecord> Styles(DxfDatabase database) => Styles(database, out _);

        /// <summary><see cref="Styles(DxfDatabase)"/>, and the names of every style, the table read once.</summary>
        internal static IReadOnlyList<DxfDimStyleTableRecord> Styles(
            DxfDatabase database,
            out Dictionary<string, string> names
        )
        {
            // Enumerated, not copied: the table's own ToList is several times slower.
            List<DxfDimStyleTableRecord> all = database
                .DimStyleTable.Where(s => !string.IsNullOrEmpty(s.Name))
                .ToList();
            Dictionary<string, string> read = StyleNames(all);
            names = read;
            return all.Where(s => !s.IsDependent && KindParent(read, s.Name) == null).ToList();
        }

        /// <summary>
        /// The names a box lists for what shows <paramref name="shown"/>: those of <see cref="Styles(DxfDatabase)"/>, then
        /// <paramref name="shown"/> where it is a child left out of them, so that the box shows the style an object names
        /// (a dimension in ABC$0 shows ABC$0, not a blank).
        /// </summary>
        internal static IReadOnlyList<string> Choices(DxfDatabase database, string shown)
        {
            IReadOnlyList<DxfDimStyleTableRecord> styles = Styles(database, out Dictionary<string, string> names);
            return Choices(styles.Select(s => s.Name).ToList(), names, shown);
        }

        /// <summary><see cref="Choices(DxfDatabase, string)"/> from the styles and names read once, for a caller that asks for many objects.</summary>
        internal static IReadOnlyList<string> Choices(
            IReadOnlyList<string> styles,
            Dictionary<string, string> names,
            string shown
        ) =>
            !string.IsNullOrEmpty(shown)
            && names.TryGetValue(shown, out string spelled)
            && (KindParent(names, shown) != null || (CadCommands.IsOfReference(shown) && !styles.Contains(spelled)))
                ? styles.Concat(new[] { spelled }).ToList()
                : styles;

        /// <summary>Reads the variables of a style, or of the dimension style data a dimension or the header gives, by their names.</summary>
        /// <param name="style">The style.</param>
        /// <returns>The values, in ordinal order of the names; a variable that cannot be read left out.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the style is null.</exception>
        public static SortedDictionary<string, object> Read(DxfDimStyleTableRecord style)
        {
            if (style == null)
            {
                throw new ArgumentNullException(nameof(style));
            }

            var values = new SortedDictionary<string, object>(StringComparer.Ordinal);

            foreach (PropertyInfo property in StyleProperties.Value)
            {
                try
                {
                    object value = Named(property.GetValue(style));
                    values[property.Name] =
                        value == null && property.PropertyType == typeof(DxfBlockTableRecord)
                            ? CadArrowheads.ClosedFilled
                            : value;
                }
                catch (TargetInvocationException)
                {
                    // A variable the file's version has not: left out.
                }
            }

            return values;
        }

        /// <summary>
        /// Gets the variables in which two sets of values differ, as the Manager's Compare lists them: each name with the two
        /// values as text, in ordinal order of the names.
        /// </summary>
        /// <param name="first">The values of one style.</param>
        /// <param name="second">The values of the other.</param>
        /// <returns>The differences: the name, the first's value, the second's.</returns>
        public static IReadOnlyList<KeyValuePair<string, string[]>> Compare(
            IDictionary<string, object> first,
            IDictionary<string, object> second
        )
        {
            var differences = new List<KeyValuePair<string, string[]>>();

            foreach (string name in first.Keys.Union(second.Keys).OrderBy(n => n, StringComparer.Ordinal))
            {
                first.TryGetValue(name, out object a);
                second.TryGetValue(name, out object b);
                string ta = Text(a);
                string tb = Text(b);

                if (!string.Equals(ta, tb, StringComparison.Ordinal))
                {
                    differences.Add(new KeyValuePair<string, string[]>(name, new[] { ta, tb }));
                }
            }

            return differences;
        }

        /// <summary>Gives a value of a variable as the Manager shows it: a number invariant to 15 figures, a colour as AutoCAD names it, none as an empty text.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The text.</returns>
        public static string Text(object value)
        {
            switch (value)
            {
                case null:
                    return string.Empty;
                case double number:
                    return number.ToString("G15", CultureInfo.InvariantCulture);
                case IFormattable formattable:
                    return formattable.ToString(null, CultureInfo.InvariantCulture);
                default:
                    return value.ToString();
            }
        }

        /// <summary>
        /// Makes a style current (<c>$DIMSTYLE</c>), as Set Current and the style box do, its variables given to the header as
        /// AutoCAD gives them, so that the header's dimension variables are the style's. A child style (ABC$0 of ABC, see
        /// <see cref="CadDimStyleKind"/>) makes its parent current with the child's variables, overrides of the parent, as
        /// AutoCAD 2021 restores it.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetCurrent(CadDocument document, string name)
        {
            DxfDimStyleTableRecord style = Find(document, name, out CadEditResult refused);

            if (style == null)
            {
                return refused;
            }

            if (style.IsDependent)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.dim-style-editor.invalid-dimension-style-name"));
            }

            string values = style.Name;
            string set = KindParent(document.Database, values) ?? values;
            string old = Current(document.Database);
            return document.ApplyEdit(
                "DIMSTYLE",
                new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "$DIMSTYLE", old, set) },
                s =>
                {
                    s.Database.Dimstyle = set;
                    s.Database.SetDimstyleData(s.Database.DimStyleTable[values]);
                }
            );
        }

        /// <summary>Adds a style, as the Manager's New: a copy of another's variables (Start With), under a name no style of the drawing has.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The new name, as "Copy of ISO-25".</param>
        /// <param name="from">The style it starts with.</param>
        /// <param name="values">The variables it is given over those it starts with, as the New dialog's Continue sets them; null for none.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult Add(
            CadDocument document,
            string name,
            string from,
            IDictionary<string, object> values
        ) => AddNamed(document, name, from, values, false);

        /// <summary>Adds a style as <c>Add</c> does, a name with $ too where <paramref name="typed"/> is set, as -DIMSTYLE Save takes it.</summary>
        internal static CadEditResult AddNamed(
            CadDocument document,
            string name,
            string from,
            IDictionary<string, object> values,
            bool typed
        )
        {
            DxfDimStyleTableRecord source = Find(document, from, out CadEditResult refused);

            if (source == null)
            {
                return refused;
            }

            string trimmed = (name ?? string.Empty).Trim();

            if (trimmed.Length == 0 || (!typed && trimmed.IndexOf('$') >= 0))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.dim-style-editor.a-dimension-style-needs-a-name"));
            }

            if (!CadLayerEditor.IsLayerName(trimmed))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.dim-style-editor.invalid-dimension-style-name"));
            }

            if (document.Database.DimStyleTable.Has(trimmed))
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.dim-style-editor.dimension-style-already-exists", trimmed)
                );
            }

            SortedDictionary<string, object> start = Read(source);

            foreach (KeyValuePair<string, object> value in values ?? new Dictionary<string, object>())
            {
                start[value.Key] = value.Value;
            }

            var added = new CadEditRecord(CadEditRecordKind.TableChanged, null, "New dimension style", null, trimmed); // not translated: the name of an edit, read by programs
            return document.ApplyEdit("DIMSTYLE", new[] { added }, s =>
            {
                var known = new HashSet<string>(
                    s.Database.BlockTable.Select(b => b.Name),
                    StringComparer.OrdinalIgnoreCase
                );
                s.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = trimmed });
                Write(s.Database, s.Database.DimStyleTable[trimmed], start);
                SetAnnotative(
                    s.Database.DimStyleTable[trimmed],
                    AnnotativeIn(values, source.Annotative == DxfAnnotativeStates.True)
                );

                // Only a leader or a tolerance that already named the style, before there was one, reads it now; and an
                // arrowhead block made by the write is drawn by an INSERT that named it before as nothing: all is drawn again.
                added.Redrawn = ReadersOf(s.Document, trimmed, added.Property, MadeBlockIsNamed(s.Database, known));
            });
        }

        /// <summary>
        /// Writes variables into a style, as OK of the Manager's Modify: each that differs, then the dimensions drawn in it drawn
        /// again (see the remarks), and the header given them where the style is current. Nothing is written where none differs.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <param name="values">The variables by name.</param>
        /// <returns>What came of it; failed, nothing written, where a value is one AutoCAD does not take.</returns>
        public static CadEditResult Apply(CadDocument document, string name, IDictionary<string, object> values) =>
            Apply(document, name, values, true);

        /// <summary>
        /// Writes variables as <see cref="Apply(CadDocument, string, IDictionary{string, object})"/> does, the header's
        /// variables given those of the current style only where <paramref name="header"/> says so: <c>setpropertyvalue</c>
        /// changes the record alone, as AutoCAD 2021 does.
        /// </summary>
        internal static CadEditResult Apply(
            CadDocument document,
            string name,
            IDictionary<string, object> values,
            bool header
        )
        {
            DxfDimStyleTableRecord style = Find(document, name, out CadEditResult refused);

            if (style == null)
            {
                return refused;
            }

            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            SortedDictionary<string, object> now = Read(style);
            bool annotative = AnnotativeIn(values, style.Annotative == DxfAnnotativeStates.True);

            if (
                annotative == (style.Annotative == DxfAnnotativeStates.True)
                && !values.Any(v =>
                    now.TryGetValue(v.Key, out object currentValue)
                    && !string.Equals(Text(currentValue), Text(v.Value), StringComparison.Ordinal)
                )
            )
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            string set = style.Name;
            bool current = string.Equals(set, Current(document.Database), StringComparison.OrdinalIgnoreCase);
            var written = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Dimension style " + set, null, null); // not translated: the name of an edit, read by programs
            return document.ApplyEdit("DIMSTYLE", new[] { written }, s =>
            {
                DxfDimStyleTableRecord target = s.Database.DimStyleTable[set];
                var known = new HashSet<string>(
                    s.Database.BlockTable.Select(b => b.Name),
                    StringComparer.OrdinalIgnoreCase
                );
                Write(s.Database, target, values);
                SetAnnotative(target, annotative);

                if (current && header)
                {
                    s.Database.SetDimstyleData(target);
                }

                // An arrowhead block made by the write is drawn by an INSERT that named it before, as nothing: all is drawn again.
                bool madeNamed = MadeBlockIsNamed(s.Database, known);
                var reading = new List<KeyValuePair<DxfBlockTableRecord, DxfEntity>>();
                CadCommands.RedrawDimensions(s.Database, Dimensions(s.Document, set, reading));

                // The display draws again what reads the style, not every entity of the drawing.
                written.Redrawn = Redrawn(s.Document, reading, written.Property, madeNamed);
            });
        }

        /// <summary>
        /// Writes variables as overrides of the dimensions given, as AutoCAD's DIMOVERRIDE writes them into a dimension's
        /// extended data (ACAD, DSTYLE), each dimension then drawn again; the style is left as it is. A dimension an owner keeps is
        /// refused through the document's edit gate. Duplicate handles are deduplicated; a non-empty list containing no dimension
        /// does nothing. Where <paramref name="handles"/> is null or empty, the variables are written as overrides of the current
        /// style into the header's dimension variables, which the dimensions drawn next take, the style left as it is.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The dimensions; null or empty for overrides of the current style.</param>
        /// <param name="values">The variables that differ from their style, by name.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult Override(
            CadDocument document,
            IReadOnlyCollection<string> handles,
            IDictionary<string, object> values
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            if (handles == null || handles.Count == 0)
            {
                return SetOverrides(document, values);
            }

            List<string> dimensions = handles
                .Where(h => !string.IsNullOrEmpty(h))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(h => document.FindEntity(h) is DxfDimension)
                .OrderBy(h => h, StringComparer.Ordinal)
                .ToList();

            if (dimensions.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            var planned = dimensions
                .Select(h => new CadEditRecord(
                    CadEditRecordKind.PropertyChanged,
                    h,
                    "Dimension style overrides", // not translated: the name of an edit, read by programs
                    null,
                    null
                ))
                .ToArray();
            return document.ApplyEdit("DIMOVERRIDE", planned, s =>
            {
                var redraw = new List<DxfDimension>();
                List<DxfBlockTableRecord> blocks = NamesArrowhead(values) ? s.Database.BlockTable.ToList() : null;

                foreach (string handle in dimensions)
                {
                    if (s.IsHandled(handle))
                    {
                        continue;
                    }

                    var dimension = (DxfDimension)s.Document.FindEntity(handle);
                    SetAll(s.Database, DimensionProperties.Value, dimension, values);
                    redraw.Add(dimension);
                }

                CadCommands.RedrawDimensions(s.Database, redraw);

                // An arrowhead block made by the override is drawn by an INSERT that named it before, as nothing.
                RedrawsWhereMadeBlockIsNamed(s, planned[0], blocks);
            });
        }

        /// <summary>Writes variables into the header's dimension variables, over the current style's, as the overrides of the style.</summary>
        private static CadEditResult SetOverrides(CadDocument document, IDictionary<string, object> values)
        {
            if (values.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            var written = new CadEditRecord(
                CadEditRecordKind.SettingChanged,
                null,
                "Dimension style overrides", // not translated: the name of an edit, read by programs
                null,
                Current(document.Database)
            );
            return document.ApplyEdit("DIMSTYLE", new[] { written }, s =>
            {
                List<DxfBlockTableRecord> blocks = NamesArrowhead(values) ? s.Database.BlockTable.ToList() : null;
                DxfDimStyleTableRecord header = s.Database.GetDimstyleData();
                Write(s.Database, header, values);
                s.Database.SetDimstyleData(header);

                // An arrowhead block made by the override is drawn by an INSERT that named it before, as nothing.
                RedrawsWhereMadeBlockIsNamed(s, written, blocks);
            });
        }

        /// <summary>
        /// Gets the overrides in force: the header's dimension variables that differ from the current style's, which the
        /// dimensions drawn next take, as the Manager lists them under the style as <c>&lt;style overrides&gt;</c>.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The variables that differ: the name, the style's value, the header's; none where the header is the style's.</returns>
        internal static IReadOnlyList<KeyValuePair<string, string[]>> Overrides(DxfDatabase database)
        {
            string current = Current(database);

            if (current == null || !database.DimStyleTable.Has(current))
            {
                return Array.Empty<KeyValuePair<string, string[]>>();
            }

            return Compare(Read(database.DimStyleTable[current]), Read(database.GetDimstyleData()));
        }

        /// <summary>
        /// Gives a dimension, leader or feature control frame the dimension style and DSTYLE overrides of another, as
        /// MATCHPROP's Dimension does: the style's name, old overrides cleared, then every variable differing from the style
        /// written as an override; a dimension target is redrawn unless another dimension shares its picture.
        /// </summary>
        internal static void Match(DxfDatabase database, DxfEntity from, DxfEntity to, CadPictureShares shares = null)
        {
            string styleName;
            DxfDimStyleTableRecord data;

            switch (from)
            {
                case DxfDimension dim:
                    styleName = dim.DimensionStyleName;
                    data = dim.GetDimstyleData();
                    break;
                case DxfLeader leader:
                    styleName = leader.DimensionStyleName;
                    data = leader.GetDimstyleData();
                    break;
                case DxfTolerance tolerance:
                    styleName = tolerance.DimensionStyleName;
                    data = tolerance.GetDimstyleData();
                    break;
                default:
                    return;
            }

            string canonical =
                !string.IsNullOrEmpty(styleName) && database.DimStyleTable.Has(styleName)
                    ? database.DimStyleTable[styleName].Name
                    : null;

            switch (to)
            {
                case DxfDimension targetDim:
                    if (canonical != null)
                    {
                        targetDim.DimensionStyleName = canonical;
                    }

                    targetDim.SetFromStyle();
                    targetDim.SetDimstyleData(data);

                    if (
                        targetDim.DimBlock != null
                        && !CadPropertyEditor.SharesPicture(database, targetDim, targetDim.DimBlock, shares)
                    )
                    {
                        CadCommands.Redraw(targetDim);
                    }

                    break;
                case DxfLeader targetLeader:
                    // Annotative is matched too, whatever the style says, as AutoCAD 2021 matches it.
                    CadCommands.GiveLeader(
                        database,
                        targetLeader,
                        from is DxfTolerance
                            ? targetLeader.Annotative == DxfAnnotativeStates.True
                            : from.Annotative == DxfAnnotativeStates.True,
                        () =>
                        {
                            if (canonical != null)
                            {
                                targetLeader.DimensionStyleName = canonical;
                            }

                            targetLeader.SetFromStyle();
                            targetLeader.SetDimstyleData(data);
                        }
                    );
                    break;
                case DxfTolerance targetTolerance:
                    if (canonical != null)
                    {
                        targetTolerance.DimensionStyleName = canonical;
                    }

                    ClearToleranceOverrides(targetTolerance);
                    targetTolerance.SetDimstyleData(data);
                    break;
            }
        }

        /// <summary>Removes the DSTYLE override list from a feature control frame's ACAD extended data, keeping any other entries.</summary>
        private static void ClearToleranceOverrides(DxfTolerance tolerance)
        {
            IReadOnlyList<DxfTypedValue> acad = tolerance.GetXDataForApplication("ACAD");

            if (acad == null || acad.Count <= 1)
            {
                return;
            }

            var data = new List<DxfTypedValue>(acad.Count - 1);

            for (int i = 1; i < acad.Count; i++)
            {
                data.Add(acad[i]);
            }

            for (int i = 0; i + 1 < data.Count; i++)
            {
                if (
                    data[i].TypeCode == 1000
                    && string.Equals(data[i].Value.Trim(), "DSTYLE", StringComparison.OrdinalIgnoreCase)
                    && data[i + 1].TypeCode == 1002
                    && data[i + 1].Value.Trim() == "{"
                )
                {
                    int open = i + 1;
                    int close = data.FindIndex(open + 1, g => g.TypeCode == 1002 && g.Value.Trim() == "}");
                    close = close < 0 ? data.Count : close;
                    data.RemoveRange(i, Math.Min(close + 1, data.Count) - i);
                    var groups = new List<DxfTypedValue>(data.Count + 1) { new DxfTypedValue(1001, "ACAD") };
                    groups.AddRange(data);
                    tolerance.WriteXData(groups, false);
                    return;
                }
            }
        }

        /// <summary>
        /// Deletes a style, as the Manager's Delete and AutoCAD's PURGE: refused for Standard, the current style, a style
        /// dimensions, leaders or tolerances are drawn in (including its per-kind child styles <c>Parent$0</c>..<c>$7</c>,
        /// saying how many), and a parent style that still has child styles in the table.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult Delete(CadDocument document, string name)
        {
            DxfDimStyleTableRecord style = Find(document, name, out CadEditResult refused);

            if (style == null)
            {
                return refused;
            }

            string set = style.Name;

            if (
                string.Equals(set, "Standard", StringComparison.OrdinalIgnoreCase)
                || IsStyleOrChild(Current(document.Database), set)
            )
            {
                return CadEditResult.Refuse(
                    CadTexts.Get("error.dim-style-editor.standard-and-the-current-style-cannot")
                );
            }

            int uses = CountUses(document, set);

            if (uses > 0)
            {
                return CadEditResult.Refuse(
                    CadTexts.Plural("error.dim-style-editor.style-is-in-use-by-dimensions", uses, set)
                );
            }

            if (ChildStyles(document.Database, set).Count > 0)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.dim-style-editor.style-has-child-styles-and-cannot", set)
                );
            }

            // CountUses found no dimension, leader or tolerance drawn in the style: nothing is drawn again.
            var deleted = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Delete dimension style", set, null) // not translated: the name of an edit, read by programs
            {
                Redrawn = Array.Empty<CadEditRecord>(),
            };
            return document.ApplyEdit("DIMSTYLE", new[] { deleted }, s => s.Database.DimStyleTable[set].Erase());
        }

        /// <summary>
        /// Renames a style with the dimensions drawn in it, as the Manager's Rename; Standard keeps its name, and renaming to
        /// the exact same name is a no-op.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult Rename(CadDocument document, string name, string newName) =>
            Rename(document, name, newName, false);

        /// <summary>Renames a style as <see cref="Rename(CadDocument, string, string)"/>, Standard too and to a name with $ where <paramref name="standardToo"/> is set, as -RENAME renames it.</summary>
        internal static CadEditResult Rename(CadDocument document, string name, string newName, bool standardToo)
        {
            DxfDimStyleTableRecord style = Find(document, name, out CadEditResult refused);

            if (style == null)
            {
                return refused;
            }

            string set = style.Name;
            string trimmed = (newName ?? string.Empty).Trim();

            if (!standardToo && string.Equals(set, "Standard", StringComparison.OrdinalIgnoreCase))
            {
                return CadEditResult.Refuse(
                    CadTexts.Get("error.dim-style-editor.the-standard-style-cannot-be-renamed")
                );
            }

            if (trimmed.Length == 0 || (!standardToo && trimmed.IndexOf('$') >= 0))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.dim-style-editor.a-dimension-style-needs-a-name"));
            }

            if (!CadLayerEditor.IsLayerName(trimmed))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.dim-style-editor.invalid-dimension-style-name"));
            }

            if (string.Equals(trimmed, set, StringComparison.Ordinal))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            if (
                !string.Equals(trimmed, set, StringComparison.OrdinalIgnoreCase)
                && document.Database.DimStyleTable.Has(trimmed)
            )
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.dim-style-editor.dimension-style-already-exists", trimmed)
                );
            }

            var renamed = new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                "Rename dimension style", // not translated: the name of an edit, read by programs
                set,
                trimmed
            );
            return document.ApplyEdit("DIMSTYLE", new[] { renamed }, s =>
            {
                s.Database.DimStyleTable[set].Name = trimmed;

                // The entities that name the style are drawn again, no other list is dropped.
                renamed.Redrawn = ReadersOf(s.Document, trimmed, renamed.Property);
            });
        }

        /// <summary>Gets how many dimensions, leaders or tolerances are drawn in a style, or in a style AutoCAD keeps for one kind of them (ISO-25$0), in every space and block.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <returns>The number.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static int CountUses(CadDocument document, string name)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (string.IsNullOrEmpty(name))
            {
                return 0;
            }

            int count = 0;

            foreach (DxfBlockTableRecord block in document.Database.BlockTable)
            {
                foreach (DxfEntity entity in block)
                {
                    if (IsStyleOrChild(StyleNameOf(entity), name))
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        /// <summary>
        /// Makes the sample dimensions of the Manager's preview: a drawing of its own holding the style's variables (the text
        /// style copied by its name and font, the arrowheads' blocks made), a part 32 by 20 with a linear dimension across its
        /// top, a circle of radius 12 with its radius and an angle of 60 degrees, drawn as the DIM commands draw them.
        /// </summary>
        /// <param name="source">The drawing the style's text styles are taken from.</param>
        /// <param name="values">The style's variables by name.</param>
        /// <returns>The drawing of the samples.</returns>
        public static DxfDatabase Samples(DxfDatabase source, IDictionary<string, object> values)
        {
            DxfDatabase database = PreviewDrawing(source, values, false);
            CadCommands.DrawSamples(database, database.DimStyleTable["Preview"]);
            return database;
        }

        /// <summary>
        /// A drawing of its own for the sample dimensions: the style's variables written into its style Preview, the text style
        /// copied by its name and font, the arrowheads' blocks made, and where <paramref name="linetypes"/> says so the linetypes
        /// of the dimension and extension lines copied from the drawing edited (<c>Dimltype</c>, <c>Dimltex1</c>, <c>Dimltex2</c>),
        /// which <see cref="Samples"/> leaves out.
        /// </summary>
        private static DxfDatabase PreviewDrawing(
            DxfDatabase source,
            IDictionary<string, object> values,
            bool linetypes
        )
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            var database = new DxfDatabase("AC1027");

            if (values.TryGetValue("Dimtxsty", out object textStyle) && textStyle is string styleName)
            {
                CadTextStyleEditor.CopyPreviewTextStyle(database, source, styleName, styleName);
            }

            var copy = new DxfDimStyleTableRecord { Name = "Preview" };
            database.DimStyleTable.Add(copy);

            // A user arrow, a block of the drawing edited, copied in to be drawn at the arrows.
            foreach (string key in new[] { "Dimblk", "Dimblk1", "Dimblk2", "Dimldrblk" })
            {
                if (
                    values.TryGetValue(key, out object arrow)
                    && arrow is string arrowName
                    && CadArrowheads.BlockOf(arrowName) == null
                )
                {
                    CadSymbolCopy.BlockDefinition(database, source, arrowName);
                }
            }

            if (linetypes)
            {
                foreach (string key in new[] { "Dimltype", "Dimltex1", "Dimltex2" })
                {
                    if (values.TryGetValue(key, out object linetype) && linetype is string linetypeName)
                    {
                        CadSymbolCopy.Linetype(database, source, linetypeName);
                    }
                }
            }

            Write(
                database,
                database.DimStyleTable["Preview"],
                values
                    .Where(v =>
                        linetypes
                        || (
                            !v.Key.StartsWith("Dimltype", StringComparison.Ordinal)
                            && !v.Key.StartsWith("Dimltex", StringComparison.Ordinal)
                        )
                    )
                    .ToDictionary(v => v.Key, v => v.Value)
            );
            return database;
        }

        /// <summary>The key of the style's Annotative flag among the values a dialog hands to <see cref="Apply(CadDocument, string, IDictionary{string, object})"/> and <see cref="Add"/>: a bool, not a variable.</summary>
        public const string AnnotativeKey = "Annotative";

        private static bool AnnotativeIn(IDictionary<string, object> values, bool fallback) =>
            values != null && values.TryGetValue(AnnotativeKey, out object flag) && flag is bool on ? on : fallback;

        /// <summary>Makes a style annotative or not, as the Fit tab's Annotative box does: the style's extended data AcadAnnotative, written where it is not there and taken out where it is.</summary>
        internal static void SetAnnotative(DxfDimStyleTableRecord style, bool annotative)
        {
            DxfAnnotativeStates now = style.Annotative;

            if (annotative && now != DxfAnnotativeStates.True)
            {
                style.Annotative = DxfAnnotativeStates.True;
            }
            else if (!annotative && now == DxfAnnotativeStates.True)
            {
                style.Annotative = DxfAnnotativeStates.False;
            }
        }

        /// <summary>
        /// Writes variables into a style of a drawing, each that differs, by their names (<see cref="VariableNames"/>): a name of an
        /// arrowhead, text style or linetype is taken to its record in the drawing, an arrowhead's block made where it is AutoCAD's,
        /// and a text style or linetype the drawing has not gives the variable no record. A value is the kind the variable is (a
        /// <see cref="double"/> for <c>Dimtxt</c>, a <see cref="bool"/> for <c>Dimtix</c>, a <see cref="string"/> for <c>Dimtxsty</c>).
        /// </summary>
        /// <param name="database">The drawing the style is in.</param>
        /// <param name="style">The style, a record of that drawing.</param>
        /// <param name="values">The variables by name; one the style has not is left out.</param>
        /// <exception cref="ArgumentException">Thrown when the library refuses a value, as a negative <c>Dimtxt</c>.</exception>
        public static void Write(
            DxfDatabase database,
            DxfDimStyleTableRecord style,
            IDictionary<string, object> values
        ) => SetAll(database, StyleProperties.Value, style, values);

        private static void SetAll(
            DxfDatabase database,
            IReadOnlyList<PropertyInfo> properties,
            object target,
            IDictionary<string, object> values
        )
        {
            foreach (PropertyInfo property in properties)
            {
                if (!values.TryGetValue(property.Name, out object value))
                {
                    continue;
                }

                object now;

                try
                {
                    now = Named(property.GetValue(target));
                    now =
                        now == null && property.PropertyType == typeof(DxfBlockTableRecord)
                            ? CadArrowheads.ClosedFilled
                            : now;
                }
                catch (TargetInvocationException)
                {
                    continue;
                }

                if (string.Equals(Text(now), Text(value), StringComparison.Ordinal))
                {
                    continue;
                }

                try
                {
                    property.SetValue(target, Record(database, property.PropertyType, value));
                }
                catch (TargetInvocationException exception)
                {
                    throw exception.InnerException ?? exception;
                }
            }
        }

        /// <summary>The record a name of a reference stands for in a drawing: an arrowhead's block made where it is AutoCAD's, a text style or a linetype found; the value itself for one not a reference.</summary>
        private static object Record(DxfDatabase database, Type type, object value)
        {
            if (type == typeof(DxfBlockTableRecord))
            {
                return value is string arrow ? CadArrowheads.Ensure(database, arrow) : null;
            }

            if (type == typeof(DxfTextStyleTableRecord))
            {
                return value is string style && database.TextStyleTable.Has(style)
                    ? database.TextStyleTable[style]
                    : null;
            }

            if (type == typeof(DxfLinetypeTableRecord))
            {
                return value is string linetype && database.LinetypeTable.Has(linetype)
                    ? database.LinetypeTable[linetype]
                    : null;
            }

            return value;
        }

        /// <summary>A value as the Manager keeps it: a record by its name, an arrowhead's block by the arrowhead's name.</summary>
        private static object Named(object value)
        {
            switch (value)
            {
                case DxfBlockTableRecord block:
                    return CadArrowheads.NameOf(block);
                case DxfSymbolTableRecord record:
                    return record.Name;
                default:
                    return value;
            }
        }

        /// <summary>Whether a dimension is drawn in a style, or in one AutoCAD keeps for a kind of dimension of it (ISO-25$0 of ISO-25).</summary>
        private static bool IsDrawnIn(DxfDimension dimension, string style) =>
            IsStyleOrChild(dimension.DimensionStyleName, style);

        /// <summary>
        /// The style a DIMENSION, LEADER or TOLERANCE is drawn in, the one it resolves to where it names none (Standard); null
        /// for any other object.
        /// </summary>
        private static string StyleNameOf(DxfEntity entity) =>
            entity is DxfDimension dimension ? dimension.DimensionStyleName
            : entity is DxfLeader leader ? leader.DimensionStyleName
            : entity is DxfTolerance tolerance ? tolerance.DimensionStyleName
            : null;

        private static bool DrawnByStyle(string type) =>
            type == "DIMENSION"
            || type == "ARC_DIMENSION"
            || type == "LARGE_RADIAL_DIMENSION"
            || type == "LEADER"
            || type == "TOLERANCE";

        /// <summary>The names of the styles the dimensions, leaders and tolerances of every space and block are drawn in.</summary>
        internal static HashSet<string> NamesDrawn(DxfDatabase database)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                DxfSpace space = block.EntitySpace;

                if (space == null)
                {
                    continue;
                }

                // By the records' types, so that only what a style draws is read: a drawing of 200 000 lines makes none.
                foreach (DxfItem item in space.Snapshot())
                {
                    if (!item.IsRemoved && DrawnByStyle(item.Type))
                    {
                        string name = StyleNameOf(DxfEntity.Of(item));

                        if (!string.IsNullOrEmpty(name))
                        {
                            names.Add(name);
                        }
                    }
                }
            }

            return names;
        }

        /// <summary>Whether a style name is a parent style or one of its per-kind child styles (ISO-25$0..$7 of ISO-25).</summary>
        internal static bool IsStyleOrChild(string candidate, string style)
        {
            if (string.IsNullOrEmpty(style) || string.IsNullOrEmpty(candidate))
            {
                return false;
            }

            return string.Equals(candidate, style, StringComparison.OrdinalIgnoreCase)
                || string.Equals(ParentStyleName(candidate), style, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The parent a per-kind child style is of: a name ending in $ and one digit 0 to 7 is a child of what stands before
        /// them; null of any other name. X$0$FOO, a style an external reference bound, is no child of X.
        /// </summary>
        internal static string ParentStyleName(string name) =>
            name != null
            && name.Length > 2
            && name[name.Length - 2] == '$'
            && name[name.Length - 1] >= '0'
            && name[name.Length - 1] <= '7'
                ? name.Substring(0, name.Length - 2)
                : null;

        /// <summary>
        /// The parent of a child style AutoCAD 2021 keeps for a kind of dimension (<see cref="CadDimStyleKind"/>): ABC of ABC$0
        /// where the drawing has ABC; null of any other name, ABC$1, A$B and NOPARENT$0 (with no NOPARENT) each a style of its own.
        /// </summary>
        internal static string KindParent(DxfDatabase database, string name)
        {
            string parent = KindParentName(name);
            return parent != null && database.DimStyleTable.Has(parent) ? database.DimStyleTable[parent].Name : null;
        }

        /// <summary>
        /// <see cref="KindParent(DxfDatabase, string)"/> from the names of <see cref="StyleNames"/>, for a caller that asks of
        /// many: a search of the table for each grows with the square of their number.
        /// </summary>
        internal static string KindParent(Dictionary<string, string> names, string name)
        {
            string parent = KindParentName(name);
            return parent != null && names.TryGetValue(parent, out string spelled) ? spelled : null;
        }

        /// <summary>The names of dimension styles, each found whatever its case and given as the table spells it.</summary>
        internal static Dictionary<string, string> StyleNames(IEnumerable<DxfDimStyleTableRecord> styles)
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfDimStyleTableRecord style in styles)
            {
                if (!string.IsNullOrEmpty(style.Name))
                {
                    names[style.Name] = style.Name;
                }
            }

            return names;
        }

        /// <summary>What stands before the $ and digit of a kind's child's name; null of any other name.</summary>
        private static string KindParentName(string name)
        {
            string parent = ParentStyleName(name);
            return parent != null && Enum.IsDefined(typeof(CadDimStyleKind), name[name.Length - 1] - '0')
                ? parent
                : null;
        }

        /// <summary>The kind of an entity's child style; null for one that has none, a tolerance with them (not measured).</summary>
        internal static CadDimStyleKind? KindOf(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfLeader _:
                    return CadDimStyleKind.Leader;
                case DxfLineAngularDimension2 _:
                case DxfPoint3AngularDimension _:
                    return CadDimStyleKind.Angular;
                case DxfDiametricDimension _:
                    return CadDimStyleKind.Diameter;
                case DxfRadialDimension _:
                case DxfRadialDimensionLarge _:
                    return CadDimStyleKind.Radius;
                case DxfOrdinateDimension _:
                    return CadDimStyleKind.Ordinate;
                case DxfDimension _:
                    return CadDimStyleKind.Linear;
                default:
                    return null;
            }
        }

        /// <summary>
        /// The style a new dimension or leader of a kind is drawn in while <paramref name="current"/> is current, as AutoCAD 2021
        /// takes it: the child of that kind where the drawing has one (ABC$4 for a radius of ABC), else the current style itself.
        /// </summary>
        internal static DxfDimStyleTableRecord KindStyle(
            DxfDatabase database,
            DxfDimStyleTableRecord current,
            CadDimStyleKind? kind
        )
        {
            string child = kind.HasValue ? current.Name + "$" + (int)kind.Value : null;
            return child != null && database.DimStyleTable.Has(child) ? database.DimStyleTable[child] : current;
        }

        /// <summary>
        /// The variables a new dimension or leader of a kind takes, named as its style (<see cref="KindStyle"/>): the header's,
        /// and in a child style's place each the header holds as the current style has it, the child's. With DIMTXT 2.5 in ABC
        /// and 7 in ABC$0 a linear dimension is drawn 7 high; DIMASZ 4 set over ABC is written over ABC$0, DIMTXT staying 7.
        /// </summary>
        internal static DxfDimStyleTableRecord KindData(
            DxfDatabase database,
            DxfDimStyleTableRecord current,
            CadDimStyleKind? kind
        )
        {
            DxfDimStyleTableRecord style = KindStyle(database, current, kind);
            DxfDimStyleTableRecord data = database.GetDimstyleData();
            data.Name = style.Name;

            if (style.Name != current.Name)
            {
                foreach (DxfDimVariable variable in DxfDimVariable.All)
                {
                    if (variable.SameValue(data.Get(variable), current.Get(variable)))
                    {
                        data.Keep(variable, style.Get(variable));
                    }
                }
            }

            return data;
        }

        /// <summary>The per-kind child dimension styles (<c>Parent$0</c>..<c>$7</c>) of a parent style, ordered by name.</summary>
        private static List<DxfDimStyleTableRecord> ChildStyles(DxfDatabase database, string parent) =>
            database
                .DimStyleTable.Where(record =>
                    string.Equals(ParentStyleName(record.Name), parent, StringComparison.OrdinalIgnoreCase)
                )
                .OrderBy(record => record.Name, StringComparer.Ordinal)
                .ToList();

        /// <summary>
        /// The dimensions of every space and block drawn in a style or a child style of it, those an owner keeps left out, in the
        /// order of the blocks. <paramref name="reading"/> gets, each with the block that holds it, those dimensions and the
        /// leaders and tolerances that name the style or a child of it: every entity that is drawn from the style.
        /// </summary>
        internal static List<DxfDimension> Dimensions(
            CadDocument document,
            string style,
            List<KeyValuePair<DxfBlockTableRecord, DxfEntity>> reading
        )
        {
            var found = new List<DxfDimension>();

            foreach (DxfBlockTableRecord block in document.Database.BlockTable)
            {
                foreach (DxfEntity entity in block)
                {
                    if (entity is DxfDimension dimension)
                    {
                        if (IsDrawnIn(dimension, style) && document.Owners.GetEditRule(dimension) == CadEditRule.Free)
                        {
                            found.Add(dimension);
                            reading.Add(new KeyValuePair<DxfBlockTableRecord, DxfEntity>(block, dimension));
                        }
                    }
                    else if (
                        (entity is DxfLeader leader && IsStyleOrChild(leader.DimensionStyleName, style))
                        || (entity is DxfTolerance tolerance && IsStyleOrChild(tolerance.DimensionStyleName, style))
                    )
                    {
                        reading.Add(new KeyValuePair<DxfBlockTableRecord, DxfEntity>(block, entity));
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// The entities of the spaces that are drawn again because of what <see cref="Dimensions"/> found, as the records of
        /// <see cref="CadEditRecord.Redrawn"/>: those found in a space as themselves, those found in a block definition as the
        /// INSERTs and DIMENSIONs of the spaces that draw the block, through the blocks that hold an INSERT or a DIMENSION
        /// picture of it, however deep. Where the drawing cannot say which entities draw such a block (a table or an item of no
        /// file does), or <paramref name="unknown"/> says so, one record names none, which makes every space drawn again.
        /// </summary>
        internal static List<CadEditRecord> Redrawn(
            CadDocument document,
            List<KeyValuePair<DxfBlockTableRecord, DxfEntity>> reading,
            string label,
            bool unknown
        )
        {
            var records = new List<CadEditRecord>();
            var holders = new List<DxfBlockTableRecord>();
            var seen = new HashSet<DxfBlockTableRecord>();

            foreach (KeyValuePair<DxfBlockTableRecord, DxfEntity> read in reading)
            {
                CadSpace space = SpaceOf(document, read.Key);

                if (space != null)
                {
                    records.Add(
                        new CadEditRecord(CadEditRecordKind.PropertyChanged, read.Value.Handle, label)
                        {
                            Space = space.Name,
                        }
                    );
                }

                // The block the Block Editor is open on is a space and a block both: what draws it is drawn again too.
                if ((space == null || IsEditors(document, space)) && seen.Add(read.Key))
                {
                    holders.Add(read.Key);
                }
            }

            if (holders.Count > 0)
            {
                records.AddRange(InsertsOf(document, holders, label));
            }

            if (unknown && !records.Exists(r => r.Handle == null))
            {
                records.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, null, label));
            }

            return records;
        }

        /// <summary>
        /// The entities drawn again when a style's record is written without its dimensions being drawn again (an <c>entmod</c>:
        /// AutoCAD leaves a dimension's picture as it was): the leaders and tolerances that name the style or a child of it, as
        /// <see cref="Redrawn"/> makes of them, with the INSERTs that draw a block holding one. A dimension's display is its
        /// picture, so none is among them. Where <paramref name="unknown"/> is set (an arrowhead block was made that an INSERT
        /// already names), every space is drawn again, as <see cref="Redrawn"/> does.
        /// </summary>
        internal static List<CadEditRecord> ReadersOf(
            CadDocument document,
            string style,
            string label,
            bool unknown = false
        )
        {
            var reading = new List<KeyValuePair<DxfBlockTableRecord, DxfEntity>>();
            Dimensions(document, style, reading);
            reading.RemoveAll(read => read.Value is DxfDimension);
            return Redrawn(document, reading, label, unknown);
        }

        /// <summary>The space of the tabs, or the Block Editor's, whose block this is; null for a block that is no space.</summary>
        private static CadSpace SpaceOf(CadDocument document, DxfBlockTableRecord block)
        {
            CadSpace editor = document.BlockEditor?.Space;

            if (editor != null && ReferenceEquals(editor.Block, block))
            {
                return editor;
            }

            foreach (CadSpace space in document.Spaces)
            {
                if (ReferenceEquals(space.Block, block))
                {
                    return space;
                }
            }

            return null;
        }

        /// <summary>Whether the space is the Block Editor's, which shows a block that INSERTs draw.</summary>
        internal static bool IsEditors(CadDocument document, CadSpace space) =>
            document.BlockEditor != null && ReferenceEquals(document.BlockEditor.Space, space);

        /// <summary>
        /// The INSERTs and DIMENSIONs of the spaces that draw one of the blocks, as the records <see cref="Redrawn"/> makes of
        /// them: one that names the block in a space, and one in a space that names a block that holds one that names the block,
        /// and so on up (a dimension names its picture, which can hold an INSERT of a block of an arrowhead).
        /// </summary>
        private static List<CadEditRecord> InsertsOf(
            CadDocument document,
            List<DxfBlockTableRecord> blocks,
            string label
        )
        {
            var naming = new Dictionary<string, List<CadBlockNaming>>(StringComparer.OrdinalIgnoreCase);
            var tables = new List<string>();
            bool unknown = false;

            foreach (CadBlockNaming named in CadBlockNaming.In(document.Database))
            {
                if (named.Name == null)
                {
                    unknown = true;
                }
                else if (named.IsTable)
                {
                    tables.Add(named.Name);
                }
                else
                {
                    if (!naming.TryGetValue(named.Name, out List<CadBlockNaming> list))
                    {
                        list = new List<CadBlockNaming>();
                        naming[named.Name] = list;
                    }

                    list.Add(named);
                }
            }

            var records = new List<CadEditRecord>();
            var changed = new HashSet<string>(blocks.Select(b => b.Name), StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<string>(blocks.Select(b => b.Name));

            while (queue.Count > 0)
            {
                string name = queue.Dequeue();

                if (tables.Exists(t => string.Equals(t, name, StringComparison.OrdinalIgnoreCase)))
                {
                    unknown = true;
                }

                if (!naming.TryGetValue(name, out List<CadBlockNaming> drawing))
                {
                    continue;
                }

                foreach (CadBlockNaming named in drawing)
                {
                    CadSpace space = SpaceOf(document, named.Holder);

                    if ((space == null || IsEditors(document, space)) && changed.Add(named.Holder.Name))
                    {
                        queue.Enqueue(named.Holder.Name);
                    }

                    if (space == null)
                    {
                        continue;
                    }

                    DxfEntity entity = DxfEntity.Of(named.Item);

                    if (entity != null && !entity.IsErased)
                    {
                        records.Add(
                            new CadEditRecord(CadEditRecordKind.PropertyChanged, entity.Handle, label)
                            {
                                Space = space.Name,
                            }
                        );
                    }
                }
            }

            if (unknown)
            {
                records.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, null, label));
            }

            return records;
        }

        /// <summary>
        /// Whether an INSERT, a DIMENSION or a table of the drawing names a block that is not in <paramref name="known"/>: one
        /// made since (an arrowhead's block made by writing the style) which that item drew as nothing until now.
        /// </summary>
        private static bool MadeBlockIsNamed(DxfDatabase database, HashSet<string> known)
        {
            List<string> made = database.BlockTable.Select(b => b.Name).Where(n => !known.Contains(n)).ToList();
            // A dimension's picture inserts its arrowheads: the edit draws it with the block, and it is no INSERT of before.
            return made.Count > 0
                && CadBlockNaming
                    .In(database)
                    .Any(n =>
                        !n.Holder.Name.StartsWith("*D", StringComparison.OrdinalIgnoreCase) && made.Exists(n.Names)
                    );
        }

        /// <summary>Whether variables written name an arrowhead (Dimblk, Dimblk1, Dimblk2, Dimldrblk), whose block the write may make.</summary>
        private static bool NamesArrowhead(IDictionary<string, object> values) =>
            values.Keys.Any(k =>
                string.Equals(k, "Dimblk", StringComparison.OrdinalIgnoreCase)
                || string.Equals(k, "Dimblk1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(k, "Dimblk2", StringComparison.OrdinalIgnoreCase)
                || string.Equals(k, "Dimldrblk", StringComparison.OrdinalIgnoreCase)
            );

        /// <summary>
        /// Sets <see cref="CadEditRecord.Redrawn"/> of a record of an edit that has just made a block (an arrowhead's) which an INSERT,
        /// a DIMENSION or a table of the drawing names and drew as nothing until now: all is drawn again, as a regeneration does.
        /// An anonymous block made (a dimension's own picture, given where a copy shared one) is no arrowhead and is not counted: the
        /// dimension that names it is drawn again by the edit itself.
        /// </summary>
        /// <param name="scope">The edit's scope.</param>
        /// <param name="record">The record to carry it.</param>
        /// <param name="before">The blocks of the drawing as they were before the edit wrote anything; null for an edit that makes none.</param>
        internal static void RedrawsWhereMadeBlockIsNamed(
            CadEditScope scope,
            CadEditRecord record,
            IReadOnlyCollection<DxfBlockTableRecord> before
        )
        {
            if (before == null || before.Count == scope.Database.BlockTable.Count())
            {
                return;
            }

            var known = new HashSet<string>(before.Select(b => b.Name), StringComparer.OrdinalIgnoreCase);
            known.UnionWith(
                scope.Database.BlockTable.Select(b => b.Name).Where(n => n.StartsWith("*", StringComparison.Ordinal))
            );

            if (MadeBlockIsNamed(scope.Database, known))
            {
                record.Redrawn = Redrawn(
                    scope.Document,
                    new List<KeyValuePair<DxfBlockTableRecord, DxfEntity>>(),
                    record.Property,
                    true
                );
            }
        }

        private static IReadOnlyList<PropertyInfo> PropertiesOf(Type type) =>
            type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p =>
                    p.Name.StartsWith("Dim", StringComparison.Ordinal)
                    && !p.Name.StartsWith("Dimension", StringComparison.Ordinal)
                    && p.Name != "DimBlock"
                    && p.Name != "DimBlockPosition"
                    && p.CanRead
                    && p.CanWrite
                    && p.GetIndexParameters().Length == 0
                )
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .ToList();

        private static DxfDimStyleTableRecord Find(CadDocument document, string name, out CadEditResult refused)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            refused = null;

            if (string.IsNullOrEmpty(name) || !document.Database.DimStyleTable.Has(name))
            {
                refused = CadEditResult.Refuse(CadTexts.Format("cmd.common.dimension-style-not-found", name));
                return null;
            }

            return document.Database.DimStyleTable[name];
        }
    }
}
