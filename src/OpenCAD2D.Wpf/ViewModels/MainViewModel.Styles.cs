using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The style forms (C10): STYLE and DIMSTYLE asking the window for the Text Style dialog and the Dimension Style Manager,
    /// and the style boxes of the Annotate tab: the current text style (<c>$TEXTSTYLE</c>),
    /// the text height TEXT and MTEXT offer, the current dimension style (<c>$DIMSTYLE</c>) and the current multileader style
    /// (CMLEADERSTYLE), the text and dimension lists ending in "Text style…" and "Dimension style…", which open the dialog.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>The last item of the text style box, which opens the Text Style dialog.</summary>
        public static string ManageTextStyles => CadTexts.Get("ui.main.text-style-2");

        /// <summary>The last item of the dimension style box, which opens the Dimension Style Manager.</summary>
        public static string ManageDimensionStyles => CadTexts.Get("ui.main.dimension-style-2");

        /// <summary>The last item of the multileader style box, which opens the Multileader Style Manager.</summary>
        public static string ManageMLeaderStyles => CadTexts.Get("ui.main.multileader-style-2");

        /// <summary>The last item of the table style box, which opens the Table Style dialog.</summary>
        public static string ManageTableStyles => CadTexts.Get("ui.main.table-style-3");

        /// <summary>
        /// Raised by STYLE (ST), DIMSTYLE (D, DST, DDIM), TABLESTYLE (TS) and MLEADERSTYLE (MLS), and by the boxes' last items:
        /// the window shows the dialog named, "STYLE", "DIMSTYLE", "TABLESTYLE" or "MLEADERSTYLE".
        /// </summary>
        public event EventHandler<string> StyleDialogRequested;

        /// <summary>Gets the text styles of the drawing for the text style box, then <see cref="ManageTextStyles"/>; empty with no drawing.</summary>
        public IReadOnlyList<string> TextStyleNames =>
            _current == null
                ? Array.Empty<string>()
                : CadTextStyleEditor
                    .Styles(_current.Document.Database)
                    .Select(s => s.Name)
                    .Concat(new[] { ManageTextStyles })
                    .ToList();

        /// <summary>
        /// Gets or sets the text style shown by the text style boxes of Home and Annotate: with TEXT, MTEXT or ATTDEF objects
        /// selected their shared text style (null when mixed or when more objects than PROPOBJLIMIT are selected), else the drawing's current text style (<c>$TEXTSTYLE</c>).
        /// Picking a style restyles the selected text objects in one undo step (leaving other selected kinds and
        /// <c>$TEXTSTYLE</c> unchanged), or sets <c>$TEXTSTYLE</c> when none are selected; picking
        /// <see cref="ManageTextStyles"/> asks for the Text Style dialog and keeps the style shown.
        /// </summary>
        public string CurrentTextStyle
        {
            get =>
                EntryShown(nameof(CurrentTextStyle))
                ?? StyleBoxValue(SelectedGeneral()?.TextStyle, CadTextStyleEditor.Current);
            set =>
                SetStyleBox(
                    nameof(CurrentTextStyle),
                    value,
                    CurrentTextStyle,
                    ManageTextStyles,
                    "STYLE",
                    CadTexts.Get("ui.main.style"),
                    g => g.TextStyleHandles,
                    CadTextStyleEditor.SetCurrent
                );
        }

        /// <summary>
        /// Gets or sets the text height the box shows, the drawing's <c>$TEXTSIZE</c>, as AutoCAD's box shows it: it reads the
        /// drawing's own height (on open too, and after TEXTSIZE typed, undone or redone), and a height typed is written as one
        /// undo step, saved with the drawing, only where it differs from it: the words the box shows given back change nothing,
        /// so the height is not rounded to the four places shown. While a command runs the box changes nothing, as the edit
        /// would join the command's undo step; one refused changes nothing either. A text that is not a number above nought is
        /// not taken.
        /// </summary>
        public string TextHeight
        {
            get =>
                _current == null
                    ? string.Empty
                    : SafeTextSize(_current.Document.Database).ToString("0.####", CultureInfo.InvariantCulture);
            set
            {
                string typed = (value ?? string.Empty).Trim();

                if (
                    _current != null
                    && !string.Equals(typed, TextHeight, StringComparison.Ordinal)
                    && double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out double height)
                    && height > 0.0
                    && !double.IsInfinity(height)
                )
                {
                    double old = SafeTextSize(_current.Document.Database);

                    if (_current.Session.IsRunning)
                    {
                        Say(CadTexts.Get("ui.main.the-text-height-is-not-changed"));
                    }
                    else if (Math.Abs(old - height) > TextSizeStep)
                    {
                        CadDocument document = _current.Document;
                        SayRefused(
                            document.TellingVariables(() =>
                                document.ApplyEdit(
                                    "TEXTSIZE",
                                    new[]
                                    {
                                        new CadEditRecord(
                                            CadEditRecordKind.SettingChanged,
                                            null,
                                            "$TEXTSIZE",
                                            old.ToString("R", CultureInfo.InvariantCulture),
                                            height.ToString("R", CultureInfo.InvariantCulture)
                                        ),
                                    },
                                    s => s.Database.Textsize = height
                                )
                            )
                        );
                    }
                }

                Raise(nameof(TextHeight));
            }
        }

        /// <summary>
        /// Gets the dimension styles of the drawing for the dimension style box, then <see cref="ManageDimensionStyles"/>; the
        /// child style shown (ABC$0, for a selected dimension drawn in it) is listed too.
        /// </summary>
        public IReadOnlyList<string> DimStyleNames =>
            _current == null
                ? Array.Empty<string>()
                : CadDimStyleEditor
                    .Choices(_current.Document.Database, CurrentDimStyle)
                    .Concat(new[] { ManageDimensionStyles })
                    .ToList();

        /// <summary>
        /// Gets or sets the dimension style shown by the dimension style boxes of Home and Annotate: with dimensions, leaders
        /// or tolerances selected their shared dimension style (null when mixed or when more objects than PROPOBJLIMIT are selected), else the drawing's current dimension style
        /// (<c>$DIMSTYLE</c>). Picking a style restyles those selected objects in one undo step (leaving other selected kinds
        /// and <c>$DIMSTYLE</c> unchanged), or sets <c>$DIMSTYLE</c> directly and discards active overrides when none are
        /// selected (matching AutoCAD 2021's <c>-DIMSTYLE Restore</c>); picking <see cref="ManageDimensionStyles"/> asks for
        /// the Dimension Style Manager.
        /// </summary>
        public string CurrentDimStyle
        {
            get =>
                EntryShown(nameof(CurrentDimStyle))
                ?? StyleBoxValue(SelectedGeneral()?.DimStyle, CadDimStyleEditor.Current);
            set =>
                SetStyleBox(
                    nameof(CurrentDimStyle),
                    value,
                    CurrentDimStyle,
                    ManageDimensionStyles,
                    "DIMSTYLE",
                    CadTexts.Get("ui.main.dim-style"),
                    g => g.DimStyleHandles,
                    CadDimStyleEditor.SetCurrent
                );
        }

        /// <summary>Gets the multileader styles of the drawing (ACAD_MLEADERSTYLE), in the order of their names; empty where it has none.</summary>
        public IReadOnlyList<string> MLeaderStyleNames
        {
            get
            {
                DxfDBDictionary styles = null;

                try
                {
                    styles = _current?.Document.Database.MLeaderStyleDictionary;
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException || exception is ArgumentException)
                {
                    styles = null;
                }

                return styles == null
                    ? Array.Empty<string>()
                    : styles
                        .Select(e => e.Key)
                        .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(k => k, StringComparer.Ordinal)
                        .ToList();
            }
        }

        /// <summary>Gets whether the drawing has multileader styles, so that their box can be opened.</summary>
        public bool HasMLeaderStyles => MLeaderStyleNames.Count > 0;

        /// <summary>Gets the items of the text style box: the styles, the current one ticked, then "Text style…" under a line.</summary>
        public IReadOnlyList<StyleBoxItemViewModel> TextStyleItems =>
            Items(TextStyleNames, CurrentTextStyle, ManageTextStyles);

        /// <summary>Gets the items of the dimension style box: the styles, the current one ticked, then "Dimension style…".</summary>
        public IReadOnlyList<StyleBoxItemViewModel> DimStyleItems =>
            Items(DimStyleNames, CurrentDimStyle, ManageDimensionStyles);

        /// <summary>
        /// Gets the items of the table style box: the styles, the current one ticked, then "Table style…" under a line. A drawing
        /// with no table style lists Standard, ticked, as AutoCAD's blank drawing does; the first table or the Table Style dialog
        /// makes it.
        /// </summary>
        public IReadOnlyList<StyleBoxItemViewModel> TableStyleItems
        {
            get
            {
                if (_current == null)
                {
                    return Array.Empty<StyleBoxItemViewModel>();
                }

                IReadOnlyList<string> styles = CadTableStyleEditor.Styles(_current.Document.Database);
                return Items(
                    (styles.Count > 0 ? styles : new[] { "Standard" }).Concat(new[] { ManageTableStyles }).ToList(),
                    CurrentTableStyle,
                    ManageTableStyles
                );
            }
        }

        /// <summary>
        /// Gets or sets the table style shown by the table style boxes of Home and Annotate: with tables selected their shared
        /// table style (null when mixed or when more objects than PROPOBJLIMIT are selected), else the drawing's current table style (CTABLESTYLE). Picking a style restyles the
        /// selected tables in one undo step (leaving other selected kinds and CTABLESTYLE unchanged), or sets CTABLESTYLE when
        /// none are selected; picking <see cref="ManageTableStyles"/> asks for the Table Style dialog and keeps the style shown.
        /// </summary>
        public string CurrentTableStyle
        {
            get =>
                EntryShown(nameof(CurrentTableStyle))
                ?? StyleBoxValue(SelectedGeneral()?.TableStyle, CadTableStyleEditor.Current);
            set =>
                SetStyleBox(
                    nameof(CurrentTableStyle),
                    value,
                    CurrentTableStyle,
                    ManageTableStyles,
                    "TABLESTYLE",
                    CadTexts.Get("ui.main.table-style-2"),
                    g => g.TableStyleHandles,
                    CadTableStyleEditor.SetCurrent
                );
        }

        /// <summary>
        /// Gets the items of the multileader style box: the styles, the current one ticked, then "Multileader style…" under a
        /// line. A drawing with no multileader style lists Standard, ticked, as AutoCAD's blank drawing does; the first
        /// multileader or the Multileader Style Manager makes it.
        /// </summary>
        public IReadOnlyList<StyleBoxItemViewModel> MLeaderStyleItems =>
            _current == null
                ? Array.Empty<StyleBoxItemViewModel>()
                : Items(
                    (MLeaderStyleNames.Count > 0 ? MLeaderStyleNames : new[] { "Standard" })
                        .Concat(new[] { ManageMLeaderStyles })
                        .ToList(),
                    CurrentMLeaderStyle,
                    ManageMLeaderStyles
                );

        /// <summary>
        /// Gets or sets the multileader style shown by the multileader style boxes of Home and Annotate: with multileaders
        /// selected their shared multileader style (null when mixed or when more objects than PROPOBJLIMIT are selected), else the drawing's current multileader style
        /// (CMLEADERSTYLE). Picking a style restyles the selected multileaders in one undo step (leaving other selected kinds
        /// and CMLEADERSTYLE unchanged), or sets CMLEADERSTYLE when none are selected; picking
        /// <see cref="ManageMLeaderStyles"/> asks for the Multileader Style Manager.
        /// </summary>
        public string CurrentMLeaderStyle
        {
            // Standard where the drawing has none, as the list ticks it: a box showing nothing for a style the list shows is blank.
            get =>
                EntryShown(nameof(CurrentMLeaderStyle))
                ?? StyleBoxValue(SelectedGeneral()?.MLeaderStyle, CadMLeaderStyleEditor.Current);
            set =>
                SetStyleBox(
                    nameof(CurrentMLeaderStyle),
                    value,
                    CurrentMLeaderStyle,
                    ManageMLeaderStyles,
                    "MLEADERSTYLE",
                    CadTexts.Get("ui.main.multileader-style"),
                    g => g.MLeaderStyleHandles,
                    (doc, style) =>
                        MLeaderStyleNames.Contains(style)
                            ? CadMLeaderStyleEditor.SetCurrent(doc, style)
                            : CadEditResult.Done(Array.Empty<CadEditRecord>())
                );
        }

        /// <summary>Makes the Text Style dialog's view model over the drawing shown.</summary>
        /// <returns>The view model; null with no drawing.</returns>
        public TextStyleViewModel CreateTextStyle() =>
            _current == null ? null : new TextStyleViewModel(_current.Document);

        /// <summary>Makes the Dimension Style Manager's view model over the drawing shown.</summary>
        /// <returns>The view model; null with no drawing or one of no dimension style.</returns>
        public DimStyleManagerViewModel CreateDimStyleManager() =>
            _current == null || CadDimStyleEditor.Current(_current.Document.Database) == null
                ? null
                : new DimStyleManagerViewModel(_current.Document);

        /// <summary>Makes the Multileader Style Manager's view model over the drawing shown, Standard added to a drawing of no multileader style.</summary>
        /// <returns>The view model; null with no drawing.</returns>
        public MLeaderStyleManagerViewModel CreateMLeaderStyleManager() =>
            _current == null ? null : new MLeaderStyleManagerViewModel(_current.Document);

        /// <summary>Asks the window for a style dialog; with no window, says so on the command line.</summary>
        /// <param name="name">STYLE, DIMSTYLE, TABLESTYLE or MLEADERSTYLE.</param>
        /// <returns>Whether the window was asked.</returns>
        internal bool RequestStyleDialog(string name)
        {
            if (StyleDialogRequested == null)
            {
                Say(
                    CadTexts.Format(
                        "ui.main.is-shown-by-the-window",
                        name == "STYLE" ? CadTexts.Get("ui.main.the-text-style-dialog")
                            : name == "TABLESTYLE" ? CadTexts.Get("ui.main.the-table-style-dialog")
                            : name == "MLEADERSTYLE" ? CadTexts.Get("ui.main.the-multileader-style-manager")
                            : CadTexts.Get("ui.main.the-dimension-style-manager")
                    )
                );
                return false;
            }

            StyleDialogRequested(this, name);
            return true;
        }

        /// <summary>Shows a dialog of the drawing so that what is done in it, button after button, is one undo step; with no drawing it is only shown.</summary>
        /// <param name="show">Shows the dialog and returns when it is closed.</param>
        internal void ShowAsOneStep(Action show)
        {
            if (_current == null)
            {
                show();
                return;
            }

            _current.Document.InDialog(show);
        }

        /// <summary>STYLE or DIMSTYLE asked for its dialog: the window shows it once the command has ended; with no window, STYLE runs -STYLE's prompts.</summary>
        private void OnStyleRequest(CadUiRequestEventArgs e)
        {
            if (StyleDialogRequested == null)
            {
                return;
            }

            string name = e.Name;
            _afterCommand = () => RequestStyleDialog(name);
            e.Handled = true;
        }

        /// <summary>The least difference of two text sizes the box takes for a change of TEXTSIZE.</summary>
        private const double TextSizeStep = 1E-9;

        /// <summary>
        /// The selected objects of one kind of style box (text, dimension, multileader or table), taken when a style is picked: those
        /// the selection was read for, or, over PROPOBJLIMIT where the selection is not read as it changes, read now.
        /// </summary>
        private IReadOnlyList<string> StyleHandles(Func<CadSharedGeneral, IReadOnlyList<string>> kind)
        {
            CadSharedGeneral shared = SelectedGeneral();

            if (ReferenceEquals(shared, OverTheObjectLimit))
            {
                List<string> handles = SelectedHandles();
                shared = handles == null ? null : CadProperties.SharedGeneral(_current.Document, handles);
            }

            return shared == null ? null : kind(shared);
        }

        /// <summary>The style a ribbon style box shows: the shared style of selected objects of that kind (null when mixed, or when more objects than PROPOBJLIMIT are selected), or the drawing's current style when none are selected.</summary>
        private string StyleBoxValue(string shared, Func<DxfDatabase, string> current) =>
            _current == null ? null
            : shared != null ? Shown(shared)
            : current(_current.Document.Database);

        /// <summary>
        /// Commits a pick in a ribbon style box: opens the manager for its manage item, restyles the selected objects of that
        /// kind in one undo step through <see cref="CadPropertyEditor.Set"/> when any are selected, or sets the drawing's
        /// current style otherwise.
        /// </summary>
        private void SetStyleBox(
            string property,
            string value,
            string currentShown,
            string manageItem,
            string dialogName,
            string propertyLabel,
            Func<CadSharedGeneral, IReadOnlyList<string>> kind,
            Func<CadDocument, string, CadEditResult> setCurrent
        )
        {
            // The box, its list replaced, clears its selection and pushes null in, and may push the style it already shows:
            // reading those as a change raised the list again, which reset the box again, without end (a stack overflow on
            // the first MLEADER of a drawing with no multileader style, which makes Standard and so replaces the list).
            if (
                _current == null
                || value == null
                || EntryShown(property) != null
                || (value != manageItem && string.Equals(value, currentShown, StringComparison.Ordinal))
            )
            {
                return;
            }

            if (value == manageItem)
            {
                RequestStyleDialog(dialogName);
                RaiseStyles();

                // The box stays on the item it was picked to, blank, while its value reads as before: it is moved off it.
                PickBoxEntry(property, manageItem, () => { });
                return;
            }
            else if (StyleHandles(kind) is IReadOnlyList<string> handles && handles.Count > 0)
            {
                SayRefused(SetOnOpenLayers(handles, propertyLabel, value));
            }
            else
            {
                CadDocument document = _current.Document;
                SayRefused(document.TellingVariables(() => setCurrent(document, value)));
            }

            RaiseStyles();
        }

        /// <summary>The four style boxes read again when the selection changes.</summary>
        private void RaiseSelectedStyles()
        {
            Raise(nameof(TextStyleItems));
            Raise(nameof(CurrentTextStyle));
            Raise(nameof(DimStyleItems));
            Raise(nameof(CurrentDimStyle));
            Raise(nameof(MLeaderStyleItems));
            Raise(nameof(CurrentMLeaderStyle));
            Raise(nameof(TableStyleItems));
            Raise(nameof(CurrentTableStyle));
        }

        /// <summary>The style boxes and the image frame box read again: the drawing shown changed, or another is shown.</summary>
        private void RaiseStyles()
        {
            Raise(nameof(ImageFrameItems));
            Raise(nameof(CurrentImageFrame));
            Raise(nameof(TextStyleNames));
            Raise(nameof(TextStyleItems));
            Raise(nameof(CurrentTextStyle));
            Raise(nameof(TextHeight));
            Raise(nameof(DimStyleNames));
            Raise(nameof(DimStyleItems));
            Raise(nameof(CurrentDimStyle));
            Raise(nameof(MLeaderStyleNames));
            Raise(nameof(MLeaderStyleItems));
            Raise(nameof(HasMLeaderStyles));
            Raise(nameof(CurrentMLeaderStyle));
            Raise(nameof(TableStyleItems));
            Raise(nameof(CurrentTableStyle));
            RaiseRibbonBoxes();
        }

        /// <summary>The items of a style box from its names, the dialog's item last where the names end in it.</summary>
        private static IReadOnlyList<StyleBoxItemViewModel> Items(
            IReadOnlyList<string> names,
            string current,
            string dialog
        ) =>
            names
                .Select(n =>
                    n == dialog
                        ? new StyleBoxItemViewModel(n, false, string.Empty, true)
                        : new StyleBoxItemViewModel(
                            n,
                            string.Equals(n, current, StringComparison.OrdinalIgnoreCase),
                            string.Empty,
                            false
                        )
                )
                .ToList();

        private void SayRefused(CadEditResult result)
        {
            if (!result.Succeeded)
            {
                Say(result.Message);
            }
        }

        /// <summary>
        /// A row of Properties, or a box of the ribbon, typed into the objects selected: those on a locked layer keep what they
        /// have and the others change, and the command line says how many were left ("1 was on a locked layer."), as the
        /// selection of a command says them. A selection locked whole is refused with the words of
        /// <see cref="CadPropertyEditor.Set"/>, nothing written. The API (MCP, Remote, plugins) keeps that refusal for any
        /// locked object. How AutoCAD 2021's palette treats a mixed selection is not measured.
        /// </summary>
        private CadEditResult SetOnOpenLayers(IReadOnlyCollection<string> handles, string label, string value) =>
            _current.Document.TellingVariables(() => SetOpen(handles, label, value));

        private CadEditResult SetOpen(IReadOnlyCollection<string> handles, string label, string value)
        {
            if (handles == null || handles.Count == 0)
            {
                return CadPropertyEditor.SetTyped(_current.Document, handles, label, value);
            }

            var distinct = handles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            List<string> kept = CadCommandContext.OnOpenLayers(_current.Document, distinct, out int locked);

            if (locked == 0 || kept.Count == 0)
            {
                return CadPropertyEditor.SetTyped(_current.Document, handles, label, value);
            }

            CadEditResult result = CadPropertyEditor.SetTyped(_current.Document, kept, label, value);

            if (result.Succeeded)
            {
                Say(CadCommandContext.LockedLine(locked));
            }

            return result;
        }

        private static double SafeTextSize(DxfDatabase database)
        {
            try
            {
                return database.Textsize;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is FormatException)
            {
                return 2.5;
            }
        }
    }

    /// <summary>
    /// An item of a style box of the Annotate tab: a style's name, ticked where it is current, with a hint after it ("IMAGEFRAME 1"
    /// for the image frame box); or the last item, which opens the style dialog, under a line.
    /// </summary>
    public sealed class StyleBoxItemViewModel
    {
        internal StyleBoxItemViewModel(string name, bool isCurrent, string hint, bool isDialog)
        {
            Name = name;
            IsCurrent = isCurrent;
            Hint = hint;
            IsDialog = isDialog;
        }

        /// <summary>Gets the name: the style's, or the dialog item's words, as "Dimension style…".</summary>
        public string Name { get; }

        /// <summary>Gets whether the style is the current one, ticked.</summary>
        public bool IsCurrent { get; }

        /// <summary>Gets the hint after the name, as "IMAGEFRAME 1" in the image frame box; empty for a style.</summary>
        public string Hint { get; }

        /// <summary>Gets whether the item opens the style dialog rather than naming a style.</summary>
        public bool IsDialog { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }
}
