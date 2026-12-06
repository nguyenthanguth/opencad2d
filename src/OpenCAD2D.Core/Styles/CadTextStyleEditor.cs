using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What AutoCAD's Text Style dialog sets of a style: its font (an SHX file with its big font, or a TrueType typeface with
    /// its file), its fixed height, its width and slant, and backwards, upside down and vertical.
    /// </summary>
    /// <remarks>
    /// The style romans.shx 2.5 high, three quarters wide is <c>FileName</c> romans.shx, <see cref="Height"/> 2.5 and
    /// <see cref="WidthFactor"/> 0.75; the style of Arial bold is <c>FileName</c> arial.ttf and a <see cref="Font"/> of the
    /// typeface Arial, bold.
    /// </remarks>
    public sealed class CadTextStyleSettings
    {
        /// <summary>Gets or sets the file of the font (group 3): romans.shx, arial.ttf.</summary>
        public string FileName { get; set; } = "txt";

        /// <summary>Gets or sets the big font (group 4); empty for none.</summary>
        public string BigFontFileName { get; set; } = string.Empty;

        /// <summary>Gets or sets the TrueType font, written as the style's extended data of ACAD; of no typeface for an SHX font.</summary>
        public DxfFontDescriptor Font { get; set; }

        /// <summary>Gets or sets the fixed height of the texts (group 40): nought where each text gives its own, as TEXT then asks.</summary>
        public double Height { get; set; }

        /// <summary>Gets or sets how wide the letters are for their height (group 41): 1 as drawn.</summary>
        public double WidthFactor { get; set; } = 1.0;

        /// <summary>Gets or sets the slant of the letters in radians (group 50, written in degrees), from -85 to 85 degrees.</summary>
        public double ObliqueAngle { get; set; }

        /// <summary>Gets or sets whether the texts run backwards (flag 2 of group 71).</summary>
        public bool Backwards { get; set; }

        /// <summary>Gets or sets whether the texts stand upside down (flag 4 of group 71).</summary>
        public bool UpsideDown { get; set; }

        /// <summary>Gets or sets whether the texts run down (flag 4 of group 70), which only an SHX font of two orientations draws.</summary>
        public bool Vertical { get; set; }

        /// <summary>
        /// Gets or sets whether the style is annotative (the style's extended data AcadAnnotative): TEXT and MTEXT made in it are
        /// annotative at the annotation scale and drawn at the height their paper gives them. Only a drawing of AutoCAD 2007 or later
        /// can hold it; in an older one the style stays as it is.
        /// </summary>
        public bool Annotative { get; set; }

        /// <summary>Reads the settings of a style.</summary>
        /// <param name="style">The style.</param>
        /// <returns>Its settings.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the style is null.</exception>
        public static CadTextStyleSettings Of(DxfTextStyleTableRecord style)
        {
            if (style == null)
            {
                throw new ArgumentNullException(nameof(style));
            }

            return new CadTextStyleSettings
            {
                FileName = style.FileName,
                BigFontFileName = style.BigFontFileName,
                Font = style.Font,
                Height = style.TextSize,
                WidthFactor = style.XScale,
                ObliqueAngle = style.ObliquingAngle,
                Backwards = (style.FlagBits & 2) != 0,
                UpsideDown = (style.FlagBits & 4) != 0,
                Vertical = style.IsVertical,
                Annotative = style.Annotative == DxfAnnotativeStates.True,
            };
        }

        /// <summary>Gets whether two settings write the same style.</summary>
        /// <param name="other">The other.</param>
        /// <returns>True where every value is the same, the font file and big font letters of either case the same.</returns>
        public bool SameAs(CadTextStyleSettings other) =>
            other != null
            && string.Equals(
                FileName ?? string.Empty,
                other.FileName ?? string.Empty,
                StringComparison.OrdinalIgnoreCase
            )
            && string.Equals(
                BigFontFileName ?? string.Empty,
                other.BigFontFileName ?? string.Empty,
                StringComparison.OrdinalIgnoreCase
            )
            && Font == other.Font
            && Height.Equals(other.Height)
            && WidthFactor.Equals(other.WidthFactor)
            && ObliqueAngle.Equals(other.ObliqueAngle)
            && Backwards == other.Backwards
            && UpsideDown == other.UpsideDown
            && Vertical == other.Vertical
            && Annotative == other.Annotative;
    }

    /// <summary>
    /// The edits of the text style table, as AutoCAD's Text Style dialog (STYLE) and -STYLE make them: each one undo step
    /// through <see cref="CadDocument.ApplyEdit"/>, refused where AutoCAD refuses it.
    /// </summary>
    public static class CadTextStyleEditor
    {
        /// <summary>
        /// Gets how many uses keep a text style from being deleted: TEXT, MTEXT, ATTDEF and ATTRIB entities in every space and
        /// block, plus references from dimension, table and multileader styles, complex linetypes, table cell overrides,
        /// per-entity text style overrides on dimensions, tolerances and multileaders, and the <c>$DIMTXSTY</c> header variable.
        /// Dimensions and multileaders that only inherit the style through their dimension or multileader style are not counted
        /// again.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">The style's name.</param>
        /// <returns>The number of uses.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static int CountUses(DxfDatabase database, string name)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (string.IsNullOrEmpty(name))
            {
                return 0;
            }

            GetUseCounts(database, name, out int textUses, out int otherUses, out _);
            return textUses + otherUses;
        }

        /// <summary>
        /// Gets whether a text style has at least one use counted by <see cref="CountUses"/>, stopping at the first reference found.
        /// </summary>
        internal static bool IsUsed(DxfDatabase database, string name)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            if (HasHeaderDimtxsty(database, name))
            {
                return true;
            }

            UseIndex cached = TryGetCachedUseIndex(database);

            if (cached != null)
            {
                return cached.Entries.TryGetValue(name, out UseEntry entry)
                    && (entry.TextUses > 0 || entry.OtherUses > 0);
            }

            return IsUsedUncached(database, name);
        }

        /// <summary>
        /// Copies the display properties of a text style (font file, big font, sanitized width factor, oblique angle and
        /// TrueType font descriptor) into a preview drawing, creating the target style when absent.
        /// </summary>
        internal static void CopyPreviewTextStyle(
            DxfDatabase target,
            DxfDatabase source,
            string sourceName,
            string targetName
        )
        {
            if (
                source == null
                || string.IsNullOrEmpty(sourceName)
                || string.IsNullOrEmpty(targetName)
                || !source.TextStyleTable.Has(sourceName)
            )
            {
                return;
            }

            DxfTextStyleTableRecord from = source.TextStyleTable[sourceName];
            double xscale = from.XScale > 0.0 && !double.IsInfinity(from.XScale) ? from.XScale : 1.0;
            double oblique =
                !double.IsNaN(from.ObliquingAngle) && !double.IsInfinity(from.ObliquingAngle)
                    ? from.ObliquingAngle
                    : 0.0;
            DxfTextStyleTableRecord destination;

            if (target.TextStyleTable.Has(targetName))
            {
                destination = target.TextStyleTable[targetName];
                destination.FileName = from.FileName ?? string.Empty;
                destination.BigFontFileName = from.BigFontFileName ?? string.Empty;
                destination.XScale = xscale;
                destination.ObliquingAngle = oblique;
            }
            else
            {
                target.TextStyleTable.Add(
                    new DxfTextStyleTableRecord
                    {
                        Name = from.Name,
                        FileName = from.FileName,
                        BigFontFileName = from.BigFontFileName,
                        XScale = xscale,
                        ObliquingAngle = oblique,
                    }
                );
                destination = target.TextStyleTable[from.Name];
            }

            destination.Font = from.Font;
        }

        /// <summary>
        /// Gets the Standard text style where the drawing has it, else the current or first non-shape text style, so default
        /// table and multileader styles work even after Standard has been renamed.
        /// </summary>
        internal static string DefaultOrCurrent(DxfDatabase database) =>
            database.TextStyleTable.Has("Standard") ? database.TextStyleTable["Standard"].Name : Current(database);

        /// <summary>Gets the name of the current text style (<c>$TEXTSTYLE</c>), as the drawing's table spells it; Standard where the header names none it has.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The name.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static string Current(DxfDatabase database)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            string name;

            try
            {
                name = database.Textstyle;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                name = null;
            }

            if (!string.IsNullOrEmpty(name) && database.TextStyleTable.Has(name))
            {
                return database.TextStyleTable[name].Name;
            }

            if (database.TextStyleTable.Has("Standard"))
            {
                return database.TextStyleTable["Standard"].Name;
            }

            foreach (DxfTextStyleTableRecord record in database.TextStyleTable)
            {
                if (!record.IsShapeFile && !string.IsNullOrEmpty(record.Name))
                {
                    return record.Name;
                }
            }

            return "Standard";
        }

        /// <summary>Makes a style current (<c>$TEXTSTYLE</c>), as Set Current and the style box do.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult SetCurrent(CadDocument document, string name)
        {
            DxfTextStyleTableRecord style = Find(document, name, out CadEditResult refused);

            if (style == null)
            {
                return refused;
            }

            if (style.IsShapeFile)
            {
                return CadEditResult.Refuse("The style " + style.Name + " is of shapes, and cannot be current.");
            }

            string set = style.Name;
            string old = Current(document.Database);

            if (string.Equals(set, old, StringComparison.OrdinalIgnoreCase))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            return document.ApplyEdit(
                "STYLE",
                new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "$TEXTSTYLE", old, set) },
                s => s.Database.Textstyle = set
            );
        }

        /// <summary>
        /// Adds a style, as New of the Text Style dialog: a copy of the settings of another (the style selected), under a name
        /// no style of the drawing has, letters of either case the same.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The new name, as style1.</param>
        /// <param name="from">The style whose settings it takes; Standard where null.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult Add(CadDocument document, string name, string from)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            string trimmed = (name ?? string.Empty).Trim();

            if (trimmed.Length == 0)
            {
                return CadEditResult.Refuse("A text style needs a name.");
            }

            if (!CadLayerEditor.IsLayerName(trimmed))
            {
                return CadEditResult.Refuse("Invalid text style name.");
            }

            if (document.Database.TextStyleTable.Has(trimmed))
            {
                return CadEditResult.Refuse("Text style \"" + trimmed + "\" already exists.");
            }

            DxfTextStyleTableRecord source = Find(document, from ?? "Standard", out _);
            CadTextStyleSettings settings =
                source == null ? new CadTextStyleSettings() : CadTextStyleSettings.Of(source);
            return document.ApplyEdit(
                "STYLE",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "New text style", null, trimmed) },
                s =>
                {
                    s.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = trimmed });
                    Write(s.Database.TextStyleTable[trimmed], settings);
                }
            );
        }

        /// <summary>
        /// Writes the settings into a style, as Apply of the Text Style dialog: every text written in it drawn again in them.
        /// Nothing is written, and nothing refused, where they are the style's already.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <param name="settings">The settings.</param>
        /// <returns>What came of it; refused for a width outside 0.01 to 100, a height below nought or a slant past 85 degrees.</returns>
        public static CadEditResult Apply(CadDocument document, string name, CadTextStyleSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            DxfTextStyleTableRecord style = Find(document, name, out CadEditResult refused);

            if (style == null)
            {
                return refused;
            }

            if (CadTextStyleSettings.Of(style).SameAs(settings))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            string wrong = Check(settings, style);

            if (wrong != null)
            {
                return CadEditResult.Refuse(wrong);
            }

            string set = style.Name;
            return document.ApplyEdit(
                "STYLE",
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Text style " + set,
                        null,
                        settings.FileName
                    ),
                },
                s => Write(s.Database.TextStyleTable[set], settings)
            );
        }

        /// <summary>
        /// Deletes a style, as Delete of the Text Style dialog: refused for Standard, the current style, a style texts or
        /// attributes are written in (saying how many), and one referenced by another style, a complex linetype, a table cell,
        /// a per-entity override on a dimension, tolerance or multileader, or the <c>$DIMTXSTY</c> header variable.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult Delete(CadDocument document, string name)
        {
            DxfTextStyleTableRecord style = Find(document, name, out CadEditResult refused);

            if (style == null)
            {
                return refused;
            }

            string set = style.Name;

            if (string.Equals(set, "Standard", StringComparison.OrdinalIgnoreCase))
            {
                return CadEditResult.Refuse("The Standard style cannot be deleted.");
            }

            if (string.Equals(set, Current(document.Database), StringComparison.OrdinalIgnoreCase))
            {
                return CadEditResult.Refuse("The current style cannot be deleted: make another current first.");
            }

            GetUseCounts(document.Database, set, out int uses, out _, out string holder);

            if (uses > 0)
            {
                return CadEditResult.Refuse(
                    "Style \""
                        + set
                        + "\" is in use by "
                        + uses
                        + (uses == 1 ? " text" : " texts")
                        + ", and cannot be deleted."
                );
            }

            if (holder != null)
            {
                return CadEditResult.Refuse(
                    "Style \"" + set + "\" is in use by " + holder + ", and cannot be deleted."
                );
            }

            return document.ApplyEdit(
                "STYLE",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Delete text style", set, null) },
                s => s.Database.TextStyleTable[set].Erase()
            );
        }

        /// <summary>Renames a style with every text written in it, as the Text Style dialog's Rename; Standard keeps its name, as in AutoCAD.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>What came of it.</returns>
        public static CadEditResult Rename(CadDocument document, string name, string newName) =>
            Rename(document, name, newName, false);

        /// <summary>Renames a style as <see cref="Rename(CadDocument, string, string)"/>, Standard too where <paramref name="standardToo"/> is set, as -RENAME renames it.</summary>
        internal static CadEditResult Rename(CadDocument document, string name, string newName, bool standardToo)
        {
            DxfTextStyleTableRecord style = Find(document, name, out CadEditResult refused);

            if (style == null)
            {
                return refused;
            }

            string set = style.Name;
            string trimmed = (newName ?? string.Empty).Trim();

            if (!standardToo && string.Equals(set, "Standard", StringComparison.OrdinalIgnoreCase))
            {
                return CadEditResult.Refuse("The Standard style cannot be renamed.");
            }

            if (trimmed.Length == 0)
            {
                return CadEditResult.Refuse("A text style needs a name.");
            }

            if (!CadLayerEditor.IsLayerName(trimmed))
            {
                return CadEditResult.Refuse("Invalid text style name.");
            }

            if (string.Equals(trimmed, set, StringComparison.Ordinal))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            if (
                !string.Equals(trimmed, set, StringComparison.OrdinalIgnoreCase)
                && document.Database.TextStyleTable.Has(trimmed)
            )
            {
                return CadEditResult.Refuse("Text style \"" + trimmed + "\" already exists.");
            }

            return document.ApplyEdit(
                "STYLE",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rename text style", set, trimmed) },
                s => s.Database.TextStyleTable[set].Name = trimmed
            );
        }

        /// <summary>Gets the styles of a drawing that are of letters, not shapes, in the order of the table.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The styles.</returns>
        public static IReadOnlyList<DxfTextStyleTableRecord> Styles(DxfDatabase database)
        {
            var styles = new List<DxfTextStyleTableRecord>();

            foreach (DxfTextStyleTableRecord style in database.TextStyleTable)
            {
                if (!style.IsShapeFile && !string.IsNullOrEmpty(style.Name))
                {
                    styles.Add(style);
                }
            }

            return styles;
        }

        /// <summary>Whether the drawing of a style can hold an annotative style: AutoCAD 2007 (AC1021) brought it.</summary>
        internal static bool CanBeAnnotative(DxfDatabase database) => database.File.Supports(1021);

        /// <summary>Writes settings into a style of a drawing, the font's extended data last, as AutoCAD writes it after the record.</summary>
        private static void Write(DxfTextStyleTableRecord style, CadTextStyleSettings settings)
        {
            style.FileName = settings.FileName ?? string.Empty;
            style.BigFontFileName = settings.BigFontFileName ?? string.Empty;
            style.TextSize = settings.Height;
            style.XScale = settings.WidthFactor;
            style.ObliquingAngle = settings.ObliqueAngle;
            style.FlagBits = (byte)((settings.Backwards ? 2 : 0) | (settings.UpsideDown ? 4 : 0));
            style.IsVertical = settings.Vertical;
            style.Font = settings.Font;

            if (
                style.Item != null
                && style.Item.File.Supports(1021)
                && settings.Annotative != (style.Annotative == DxfAnnotativeStates.True)
            )
            {
                style.Annotative = settings.Annotative ? DxfAnnotativeStates.True : DxfAnnotativeStates.False;
            }
        }

        /// <summary>Why settings cannot be written into a style; null where they can.</summary>
        internal static string Check(CadTextStyleSettings settings, DxfTextStyleTableRecord existing)
        {
            // From 0.01 to 100, as AutoCAD takes it; the width a style has already is not refused for being outside it.
            if (
                !(settings.WidthFactor > 0.0)
                || double.IsInfinity(settings.WidthFactor)
                || (
                    (settings.WidthFactor < 0.01 || settings.WidthFactor > 100.0)
                    && (existing == null || !settings.WidthFactor.Equals(existing.XScale))
                )
            )
            {
                return "Invalid Width Factor, please enter a new value.";
            }

            if (!(settings.Height >= 0.0) || double.IsInfinity(settings.Height))
            {
                return "Height must be a number of nought or more.";
            }

            if (!(Math.Abs(settings.ObliqueAngle) <= 85.0 * Math.PI / 180.0 + 1E-12))
            {
                return "Oblique angle must be from -85 to 85 degrees.";
            }

            return null;
        }

        private static readonly ConditionalWeakTable<DxfFile, UseIndexBox> UseIndexes =
            new ConditionalWeakTable<DxfFile, UseIndexBox>();

        private sealed class UseIndexBox
        {
            private UseIndex _index;

            internal UseIndex Read() => Volatile.Read(ref _index);

            internal void Write(UseIndex index) => Volatile.Write(ref _index, index);
        }

        private sealed class UseIndex
        {
            internal UseIndex(int edits, Dictionary<string, UseEntry> entries)
            {
                Edits = edits;
                Entries = entries;
            }

            internal int Edits { get; }

            internal Dictionary<string, UseEntry> Entries { get; }
        }

        private sealed class UseEntry
        {
            internal int TextUses;
            internal int OtherUses;
            internal string FirstHolder;
        }

        private static UseIndex TryGetCachedUseIndex(DxfDatabase database)
        {
            DxfFile file = database.File;

            if (file == null || !UseIndexes.TryGetValue(file, out UseIndexBox box))
            {
                return null;
            }

            UseIndex index = box.Read();
            return index != null && index.Edits == file.EditCount ? index : null;
        }

        private static UseIndex GetOrBuildUseIndex(DxfDatabase database)
        {
            DxfFile file = database.File;

            if (file == null)
            {
                return BuildUseIndex(database, 0);
            }

            int edits = file.EditCount;
            UseIndexBox box = UseIndexes.GetOrCreateValue(file);
            UseIndex cached = box.Read();

            if (cached != null && cached.Edits == edits)
            {
                return cached;
            }

            UseIndex built = BuildUseIndex(database, edits);
            box.Write(built);
            return built;
        }

        private static void GetUseCounts(
            DxfDatabase database,
            string name,
            out int textUses,
            out int otherUses,
            out string firstHolder
        )
        {
            UseIndex index = GetOrBuildUseIndex(database);

            if (index.Entries.TryGetValue(name, out UseEntry entry))
            {
                textUses = entry.TextUses;
                otherUses = entry.OtherUses;
                firstHolder = entry.FirstHolder;
            }
            else
            {
                textUses = 0;
                otherUses = 0;
                firstHolder = null;
            }

            if (HasHeaderDimtxsty(database, name))
            {
                otherUses++;

                if (firstHolder == null)
                {
                    firstHolder = "the DIMTXSTY header variable";
                }
            }
        }

        private static bool HasHeaderDimtxsty(DxfDatabase database, string name)
        {
            try
            {
                DxfTextStyleTableRecord header = database.Dimtxsty;
                return header != null && string.Equals(header.Name, name, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                // Older file without $DIMTXSTY.
                return false;
            }
        }

        private static UseIndex BuildUseIndex(DxfDatabase database, int edits)
        {
            var entries = new Dictionary<string, UseEntry>(StringComparer.OrdinalIgnoreCase);
            var handleToName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfTextStyleTableRecord style in database.TextStyleTable)
            {
                if (!string.IsNullOrEmpty(style.Handle) && !string.IsNullOrEmpty(style.Name))
                {
                    handleToName[style.Handle] = style.Name;
                }
            }

            UseEntry EntryFor(string styleName)
            {
                if (!entries.TryGetValue(styleName, out UseEntry entry))
                {
                    entry = new UseEntry();
                    entries.Add(styleName, entry);
                }

                return entry;
            }

            void AddText(string styleName)
            {
                if (!string.IsNullOrEmpty(styleName))
                {
                    EntryFor(styleName).TextUses++;
                }
            }

            void AddOther(string styleName, string kind)
            {
                if (!string.IsNullOrEmpty(styleName))
                {
                    UseEntry entry = EntryFor(styleName);
                    entry.OtherUses++;

                    if (entry.FirstHolder == null)
                    {
                        entry.FirstHolder = kind;
                    }
                }
            }

            foreach (DxfDimStyleTableRecord dimStyle in database.DimStyleTable)
            {
                try
                {
                    DxfTextStyleTableRecord tx = dimStyle.Dimtxsty;

                    if (tx != null)
                    {
                        AddOther(tx.Name, "another style");
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException || exception is ArgumentException)
                {
                    // Skip unreadable reference.
                }
            }

            DxfDBDictionary tableStyles = database.TableStyleDictionary;

            if (tableStyles != null)
            {
                foreach (DxfDBDictionaryEntry entry in tableStyles)
                {
                    if (entry.Value is DxfTableStyle tableStyle)
                    {
                        string seen0 = null;
                        string seen1 = null;

                        foreach (DxfRowType kind in CadTableStyleSettings.Kinds)
                        {
                            string styleName = tableStyle.TextStyleName(kind);

                            if (
                                string.IsNullOrEmpty(styleName)
                                || string.Equals(styleName, seen0, StringComparison.OrdinalIgnoreCase)
                                || string.Equals(styleName, seen1, StringComparison.OrdinalIgnoreCase)
                            )
                            {
                                continue;
                            }

                            if (seen0 == null)
                            {
                                seen0 = styleName;
                            }
                            else if (seen1 == null)
                            {
                                seen1 = styleName;
                            }

                            AddOther(styleName, "another style");
                        }
                    }
                }
            }

            DxfDBDictionary mleaderStyles = database.MLeaderStyleDictionary;

            if (mleaderStyles != null)
            {
                foreach (DxfDBDictionaryEntry entry in mleaderStyles)
                {
                    if (entry.Value is DxfMLeaderStyle mleaderStyle && mleaderStyle.TextStyle != null)
                    {
                        AddOther(mleaderStyle.TextStyle.Name, "another style");
                    }
                }
            }

            foreach (DxfLinetypeTableRecord linetype in database.LinetypeTable)
            {
                string first = null;
                HashSet<string> more = null;

                for (int i = 0; i < linetype.NumDashes; i++)
                {
                    DxfTextStyleTableRecord shapeStyle = linetype.ShapeStyleAt(i);
                    string styleName = shapeStyle?.Name;

                    if (string.IsNullOrEmpty(styleName))
                    {
                        continue;
                    }

                    if (first == null)
                    {
                        first = styleName;
                        AddOther(styleName, "a linetype");
                    }
                    else if (!string.Equals(styleName, first, StringComparison.OrdinalIgnoreCase))
                    {
                        if (more == null)
                        {
                            more = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        }

                        if (more.Add(styleName))
                        {
                            AddOther(styleName, "a linetype");
                        }
                    }
                }
            }

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                foreach (DxfEntity entity in block)
                {
                    if (entity is DxfDBText text)
                    {
                        // Covers both TEXT and ATTDEF (DxfAttributeDefinition derives from DxfDBText).
                        AddText(text.TextStyleName);
                    }
                    else if (entity is DxfMText mtext)
                    {
                        AddText(mtext.TextStyleName);
                    }
                    else if (entity is DxfDimension dimension)
                    {
                        string overrideName = ReadDimensionTextStyleOverrideName(dimension);

                        if (overrideName != null)
                        {
                            AddOther(overrideName, "a dimension");
                        }
                    }
                    else if (entity is DxfBlockReference insert)
                    {
                        foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                        {
                            AddText(attribute.TextStyleName);
                        }
                    }
                    else if (entity is DxfMLeader mleader)
                    {
                        string handle = mleader.Item != null ? ReadMLeaderTextStyleOverrideHandle(mleader.Item) : null;

                        if (handle != null && handleToName.TryGetValue(handle, out string styleName))
                        {
                            AddOther(styleName, "a multileader");
                        }
                    }
                    else if (entity is DxfTable table)
                    {
                        string first = null;
                        HashSet<string> more = null;

                        for (int r = 0; r < table.NumRows; r++)
                        {
                            for (int col = 0; col < table.NumColumns; col++)
                            {
                                DxfTextStyleTableRecord cellStyle = table.TextStyle(r, col);
                                string styleName = cellStyle?.Name;

                                if (string.IsNullOrEmpty(styleName))
                                {
                                    continue;
                                }

                                if (first == null)
                                {
                                    first = styleName;
                                    AddOther(styleName, "a table cell");
                                }
                                else if (!string.Equals(styleName, first, StringComparison.OrdinalIgnoreCase))
                                {
                                    if (more == null)
                                    {
                                        more = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                    }

                                    if (more.Add(styleName))
                                    {
                                        AddOther(styleName, "a table cell");
                                    }
                                }
                            }
                        }
                    }
                    else if (entity is DxfTolerance tolerance)
                    {
                        string handle =
                            tolerance.Item != null ? ReadToleranceTextStyleOverrideHandle(tolerance.Item) : null;

                        if (handle != null && handleToName.TryGetValue(handle, out string styleName))
                        {
                            AddOther(styleName, "a tolerance");
                        }
                    }
                }
            }

            return new UseIndex(edits, entries);
        }

        private static bool IsUsedUncached(DxfDatabase database, string name)
        {
            // Check small table/dictionary references first so IsUsed avoids walking blocks whenever possible.
            foreach (DxfDimStyleTableRecord dimStyle in database.DimStyleTable)
            {
                try
                {
                    DxfTextStyleTableRecord tx = dimStyle.Dimtxsty;

                    if (tx != null && string.Equals(tx.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException || exception is ArgumentException)
                {
                    // Skip unreadable reference.
                }
            }

            DxfDBDictionary tableStyles = database.TableStyleDictionary;

            if (tableStyles != null)
            {
                foreach (DxfDBDictionaryEntry entry in tableStyles)
                {
                    if (entry.Value is DxfTableStyle tableStyle)
                    {
                        foreach (DxfRowType kind in CadTableStyleSettings.Kinds)
                        {
                            if (string.Equals(tableStyle.TextStyleName(kind), name, StringComparison.OrdinalIgnoreCase))
                            {
                                return true;
                            }
                        }
                    }
                }
            }

            DxfDBDictionary mleaderStyles = database.MLeaderStyleDictionary;

            if (mleaderStyles != null)
            {
                foreach (DxfDBDictionaryEntry entry in mleaderStyles)
                {
                    if (
                        entry.Value is DxfMLeaderStyle mleaderStyle
                        && mleaderStyle.TextStyle != null
                        && string.Equals(mleaderStyle.TextStyle.Name, name, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return true;
                    }
                }
            }

            foreach (DxfLinetypeTableRecord linetype in database.LinetypeTable)
            {
                for (int i = 0; i < linetype.NumDashes; i++)
                {
                    DxfTextStyleTableRecord shapeStyle = linetype.ShapeStyleAt(i);

                    if (shapeStyle != null && string.Equals(shapeStyle.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            string targetHandle = database.TextStyleTable.Has(name) ? database.TextStyleTable[name].Handle : null;

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                foreach (DxfEntity entity in block)
                {
                    if (entity is DxfDBText text)
                    {
                        if (
                            text.TextStyleName != null
                            && string.Equals(text.TextStyleName, name, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            return true;
                        }
                    }
                    else if (entity is DxfMText mtext)
                    {
                        if (
                            mtext.TextStyleName != null
                            && string.Equals(mtext.TextStyleName, name, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            return true;
                        }
                    }
                    else if (entity is DxfDimension dimension)
                    {
                        string overrideName = ReadDimensionTextStyleOverrideName(dimension);

                        if (
                            overrideName != null
                            && string.Equals(overrideName, name, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            return true;
                        }
                    }
                    else if (entity is DxfBlockReference insert)
                    {
                        foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                        {
                            if (
                                attribute.TextStyleName != null
                                && string.Equals(attribute.TextStyleName, name, StringComparison.OrdinalIgnoreCase)
                            )
                            {
                                return true;
                            }
                        }
                    }
                    else if (entity is DxfMLeader mleader)
                    {
                        if (
                            !string.IsNullOrEmpty(targetHandle)
                            && mleader.Item != null
                            && string.Equals(
                                ReadMLeaderTextStyleOverrideHandle(mleader.Item),
                                targetHandle,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            return true;
                        }
                    }
                    else if (entity is DxfTable table)
                    {
                        for (int r = 0; r < table.NumRows; r++)
                        {
                            for (int col = 0; col < table.NumColumns; col++)
                            {
                                DxfTextStyleTableRecord cellStyle = table.TextStyle(r, col);

                                if (
                                    cellStyle != null
                                    && string.Equals(cellStyle.Name, name, StringComparison.OrdinalIgnoreCase)
                                )
                                {
                                    return true;
                                }
                            }
                        }
                    }
                    else if (entity is DxfTolerance tolerance)
                    {
                        if (
                            !string.IsNullOrEmpty(targetHandle)
                            && tolerance.Item != null
                            && string.Equals(
                                ReadToleranceTextStyleOverrideHandle(tolerance.Item),
                                targetHandle,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static string ReadDimensionTextStyleOverrideName(DxfDimension dimension)
        {
            try
            {
                List<KeyValuePair<DxfDimVariable, object>> overridden = dimension.OverriddenVariables();

                for (int i = 0; i < overridden.Count; i++)
                {
                    if (
                        overridden[i].Key.Kind == DxfDimKind.TextStyle
                        && overridden[i].Value is DxfTextStyleTableRecord tx
                    )
                    {
                        return tx.Name;
                    }
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                // Older or detached record without readable overrides.
            }

            return null;
        }

        private static string ReadMLeaderTextStyleOverrideHandle(DxfItem item)
        {
            IReadOnlyList<DxfTypedValue> own = item.File.OwnGroupsOf(item, 0);
            string flagsText = null;
            string handle343 = null;

            // Groups after the closing 301 of CONTEXT_DATA are the top-level AcDbMLeader fields:
            // bit 11 of group 90 marks a per-entity text style override, and group 343 holds its handle.
            for (int i = own.Count - 1; i >= 0; i--)
            {
                int code = own[i].TypeCode;

                if (code == 301)
                {
                    break;
                }

                if (code == 343)
                {
                    handle343 = own[i].Value;
                }
                else if (code == 90)
                {
                    flagsText = own[i].Value;
                }
            }

            if (
                flagsText == null
                || handle343 == null
                || !int.TryParse(flagsText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int flags)
                || (flags & (1 << 11)) == 0
            )
            {
                return null;
            }

            string trimmed = handle343.Trim();
            return trimmed.Length > 0 ? trimmed : null;
        }

        private static string ReadToleranceTextStyleOverrideHandle(DxfItem item)
        {
            IReadOnlyList<DxfTypedValue> xdata = item.File.XDataOf(item);

            if (xdata.Count == 0)
            {
                return null;
            }

            bool inAcad = false;
            bool inDstyle = false;
            bool expectingValue = false;

            for (int i = 0; i < xdata.Count; i++)
            {
                DxfTypedValue group = xdata[i];

                if (group.TypeCode == 1001)
                {
                    inAcad = string.Equals(group.Value?.Trim(), "ACAD", StringComparison.OrdinalIgnoreCase);
                    inDstyle = false;
                    expectingValue = false;
                    continue;
                }

                if (!inAcad)
                {
                    continue;
                }

                if (!inDstyle)
                {
                    if (
                        group.TypeCode == 1000
                        && string.Equals(group.Value?.Trim(), "DSTYLE", StringComparison.OrdinalIgnoreCase)
                        && i + 1 < xdata.Count
                        && xdata[i + 1].TypeCode == 1002
                        && xdata[i + 1].Value?.Trim() == "{"
                    )
                    {
                        inDstyle = true;
                        i++;
                    }

                    continue;
                }

                if (group.TypeCode == 1002 && group.Value?.Trim() == "}")
                {
                    break;
                }

                if (expectingValue)
                {
                    expectingValue = false;
                    string trimmed = group.Value?.Trim();

                    if (!string.IsNullOrEmpty(trimmed))
                    {
                        return trimmed;
                    }

                    continue;
                }

                if (group.TypeCode == 1070)
                {
                    if (
                        group.Value != null
                        && int.TryParse(
                            group.Value.Trim(),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out int code
                        )
                        && code == 340
                    )
                    {
                        expectingValue = true;
                    }
                    else if (i + 1 < xdata.Count && xdata[i + 1].TypeCode != 1002)
                    {
                        i++;
                    }
                }
            }

            return null;
        }

        private static DxfTextStyleTableRecord Find(CadDocument document, string name, out CadEditResult refused)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            refused = null;

            if (string.IsNullOrEmpty(name) || !document.Database.TextStyleTable.Has(name))
            {
                refused = CadEditResult.Refuse("Text style \"" + name + "\" not found.");
                return null;
            }

            return document.Database.TextStyleTable[name];
        }
    }
}
