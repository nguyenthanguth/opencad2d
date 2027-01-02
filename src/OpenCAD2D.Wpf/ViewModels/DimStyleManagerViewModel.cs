using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The name asked by New and Rename of the style dialogs, as AutoCAD's Create New Dimension Style asks it: the name, and
    /// for a dimension style the style it starts with and what it is used for (All dimensions, as only that is built).
    /// </summary>
    public sealed class StyleNameViewModel : ObservableObject
    {
        private readonly Func<string, bool> _taken;
        private string _name;
        private string _startWith;
        private string _notice = string.Empty;

        /// <summary>Makes the view model.</summary>
        /// <param name="title">The title, as "Create New Dimension Style".</param>
        /// <param name="name">The name offered.</param>
        /// <param name="taken">Whether a name is taken already; null for none.</param>
        /// <param name="startWith">The styles New may start with; null where the dialog asks only the name.</param>
        /// <param name="start">The style offered to start with.</param>
        public StyleNameViewModel(
            string title,
            string name,
            Func<string, bool> taken,
            IReadOnlyList<string> startWith = null,
            string start = null
        )
        {
            Title = title ?? string.Empty;
            _name = name ?? string.Empty;
            _taken = taken ?? (n => false);
            StartWithOptions = startWith;
            _startWith = start ?? startWith?.FirstOrDefault();
            OkCommand = new DelegateCommand(_ => Ok());
            CancelCommand = new DelegateCommand(_ => CloseRequested?.Invoke(this, false));
        }

        /// <summary>Raised when the dialog is to close: true after OK (Continue), false after Cancel.</summary>
        public event EventHandler<bool> CloseRequested;

        /// <summary>Gets the title.</summary>
        public string Title { get; }

        /// <summary>Gets or sets the name typed.</summary>
        public string Name
        {
            get => _name;
            set => Set(ref _name, value ?? string.Empty);
        }

        /// <summary>Gets the styles a new one may start with; null where none is asked.</summary>
        public IReadOnlyList<string> StartWithOptions { get; }

        /// <summary>Gets whether Start With and Use for are shown.</summary>
        public bool AsksStartWith => StartWithOptions != null;

        /// <summary>Gets or sets the style a new one starts with.</summary>
        public string StartWith
        {
            get => _startWith;
            set => Set(ref _startWith, value);
        }

        /// <summary>
        /// Gets or sets what a new style is used for, shown greyed under Start With: All dimensions, the one choice built for a
        /// dimension style; null hides it, as the Create New Multileader Style dialog has none.
        /// </summary>
        public string UseFor { get; set; } = CadTexts.Get("ui.dim-style-manager.all-dimensions");

        /// <summary>Gets whether Use for is shown: a style is asked to start with, and <see cref="UseFor"/> names what it is used for.</summary>
        public bool AsksUseFor => AsksStartWith && !string.IsNullOrEmpty(UseFor);

        /// <summary>Gets why OK was refused; empty where it was not.</summary>
        public string Notice
        {
            get => _notice;
            private set => Set(ref _notice, value ?? string.Empty);
        }

        /// <summary>Gets the command of OK (Continue).</summary>
        public ICommand OkCommand { get; }

        /// <summary>Gets the command of Cancel.</summary>
        public ICommand CancelCommand { get; }

        /// <summary>Takes the name: refused where empty or taken, the reason in <see cref="Notice"/>.</summary>
        /// <returns>Whether it was taken.</returns>
        public bool Ok()
        {
            string name = _name.Trim();

            if (name.Length == 0)
            {
                Notice = CadTexts.Get("ui.dim-style-manager.enter-a-name");
                return false;
            }

            if (_taken(name))
            {
                Notice = CadTexts.Format("ui.dim-style-manager.a-style-named-already-exists", name);
                return false;
            }

            Name = name;
            CloseRequested?.Invoke(this, true);
            return true;
        }
    }

    /// <summary>
    /// AutoCAD's Compare Dimension Styles: two styles side by side, each variable in which they differ with both values; the
    /// same style twice lists all its variables.
    /// </summary>
    public sealed class DimStyleCompareViewModel : ObservableObject
    {
        private readonly CadDocument _document;
        private string _first;
        private string _second;

        internal DimStyleCompareViewModel(CadDocument document, string first, string second)
        {
            _document = document;
            Styles = CadDimStyleEditor.Styles(document.Database).Select(s => s.Name).ToList();
            _first = first ?? Styles.FirstOrDefault();
            _second = second ?? _first;
            CloseCommand = new DelegateCommand(_ => CloseRequested?.Invoke(this, true));
        }

        /// <summary>Raised when the dialog is to close.</summary>
        public event EventHandler<bool> CloseRequested;

        /// <summary>Gets the styles of the drawing.</summary>
        public IReadOnlyList<string> Styles { get; }

        /// <summary>Gets or sets the style compared (Compare).</summary>
        public string First
        {
            get => _first;
            set
            {
                if (Set(ref _first, value))
                {
                    Raise(nameof(Rows));
                    Raise(nameof(Summary));
                }
            }
        }

        /// <summary>Gets or sets the style it is compared with (With).</summary>
        public string Second
        {
            get => _second;
            set
            {
                if (Set(ref _second, value))
                {
                    Raise(nameof(Rows));
                    Raise(nameof(Summary));
                }
            }
        }

        /// <summary>Gets the variables listed: each as Variable, then the values of the two styles; all of one style compared with itself.</summary>
        public IReadOnlyList<string[]> Rows
        {
            get
            {
                if (
                    _first == null
                    || _second == null
                    || !_document.Database.DimStyleTable.Has(_first)
                    || !_document.Database.DimStyleTable.Has(_second)
                )
                {
                    return Array.Empty<string[]>();
                }

                SortedDictionary<string, object> a = CadDimStyleEditor.Read(_document.Database.DimStyleTable[_first]);

                if (string.Equals(_first, _second, StringComparison.OrdinalIgnoreCase))
                {
                    return a.Select(v =>
                            new[] { v.Key.ToUpperInvariant(), CadDimStyleEditor.Text(v.Value), string.Empty }
                        )
                        .ToList();
                }

                SortedDictionary<string, object> b = CadDimStyleEditor.Read(_document.Database.DimStyleTable[_second]);
                return CadDimStyleEditor
                    .Compare(a, b)
                    .Select(d => new[] { d.Key.ToUpperInvariant(), d.Value[0], d.Value[1] })
                    .ToList();
            }
        }

        /// <summary>Gets the line over the list, as AutoCAD's: "AutoCAD found 3 differences:", or "All properties of ISO-25:".</summary>
        public string Summary =>
            string.Equals(_first, _second, StringComparison.OrdinalIgnoreCase)
                ? CadTexts.Format("ui.dim-style-manager.all-properties-of", _first)
            : Rows.Count == 0 ? CadTexts.Get("ui.dim-style-manager.no-differences-found")
            : CadTexts.Format(
                "ui.dim-style-manager.found-differences",
                Rows.Count.ToString(CultureInfo.InvariantCulture)
            );

        /// <summary>Gets the command of Close.</summary>
        public ICommand CloseCommand { get; }
    }

    /// <summary>
    /// AutoCAD's Dimension Style Manager (DIMSTYLE, D): the dimension styles of the drawing (all, or those in use), a preview
    /// of the one selected drawn by the DIM commands' builders with its description, Set current, New, Modify, Override, Compare,
    /// and Rename and Delete of its list's menu.
    /// </summary>
    public sealed class DimStyleManagerViewModel : ObservableObject
    {
        private readonly CadDocument _document;
        private string _filter = TextStyleViewModel.AllStyles;
        private StyleRowViewModel _selected;
        private string _notice = string.Empty;
        private ImageSource _preview;
        private StylePreviewViewModel _previewModel;

        /// <summary>Makes the Manager's view model over a document, the current style selected.</summary>
        /// <param name="document">The document.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public DimStyleManagerViewModel(CadDocument document)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            SetCurrentCommand = new DelegateCommand(_ => SetCurrent());
            NewCommand = new DelegateCommand(_ => Open(CreateNew()));
            ModifyCommand = new DelegateCommand(_ => Open(CreateModify()));
            OverrideCommand = new DelegateCommand(_ => Open(CreateOverride()));
            CompareCommand = new DelegateCommand(_ => ShowCompare?.Invoke(CreateCompare()));
            DeleteCommand = new DelegateCommand(_ => Delete());
            RenameCommand = new DelegateCommand(_ =>
                Rename(
                    AskName?.Invoke(
                        new StyleNameViewModel(
                            CadTexts.Get("ui.dim-style-manager.title.rename-dimension-style"),
                            _selected?.IsOverrides == true
                                ? "Copy of " + CadDimStyleEditor.Current(_document.Database) // not translated: a name written into the drawing
                                : _selected?.Name,
                            n =>
                                _document.Database.DimStyleTable.Has(n)
                                && !string.Equals(n, _selected?.Name, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                )
            );
            SaveToCurrentStyleCommand = new DelegateCommand(_ => SaveToCurrentStyle());
            CloseCommand = new DelegateCommand(_ => CloseRequested?.Invoke(this, true));
            Reload(CadDimStyleEditor.Current(document.Database));
        }

        /// <summary>Raised when the Manager is to close.</summary>
        public event EventHandler<bool> CloseRequested;

        /// <summary>Gets or sets what asks a name (New's Create New Dimension Style, Rename): the name, or null for Cancel. Set by the window.</summary>
        public Func<StyleNameViewModel, string> AskName { get; set; }

        /// <summary>Gets or sets what shows the New, Modify or Override dialog: true where OK wrote it. Set by the window.</summary>
        public Func<DimStyleEditViewModel, bool> ShowEditor { get; set; }

        /// <summary>Gets or sets what shows Compare. Set by the window.</summary>
        public Action<DimStyleCompareViewModel> ShowCompare { get; set; }

        /// <summary>Gets the filters of the list: All styles, Styles in use.</summary>
        public IReadOnlyList<string> Filters { get; } =
            new[] { TextStyleViewModel.AllStyles, TextStyleViewModel.StylesInUse };

        /// <summary>Gets or sets the filter of the list.</summary>
        public string Filter
        {
            get => _filter;
            set
            {
                if (Filters.Contains(value) && Set(ref _filter, value))
                {
                    Reload(_selected?.Name);
                }
            }
        }

        /// <summary>
        /// Gets the styles listed: those of the table, the ones AutoCAD keeps for one kind of dimension (ISO-25$0) beneath
        /// their parent, shown by their kind (Linear).
        /// </summary>
        public ObservableCollection<StyleRowViewModel> Styles { get; } = new ObservableCollection<StyleRowViewModel>();

        /// <summary>Gets the line over the list: the current dimension style.</summary>
        public string CurrentStyleText =>
            CadTexts.Format("ui.dim-style-manager.current", CadDimStyleEditor.Current(_document.Database));

        /// <summary>Gets the title: "Dimension style manager · plan-level2.dxf".</summary>
        public string Title => CadTexts.Format("ui.dim-style-manager.title.dimension-style-manager", _document.Title);

        /// <summary>Gets the title over the preview: "Preview of ISO-25".</summary>
        public string PreviewTitle => CadTexts.Format("ui.dim-style-manager.title.preview-of", _selected?.Name);

        /// <summary>
        /// Gets the line at the foot: "5 styles · double-click a style to make it current"; the child of a style for one kind
        /// of dimension and the current style's overrides are no styles of their own and are not counted.
        /// </summary>
        public string Footer
        {
            get
            {
                int count = Styles.Count(row => !row.IsChild && !row.IsOverrides);
                return CadTexts.Plural("ui.dim-style-manager.styles-double-click-a-style-to", count);
            }
        }

        /// <summary>Gets whether the notice says why an edit was refused, drawn as a warning.</summary>
        public bool IsNoticeWarning => _notice.Length > 0;

        /// <summary>Gets whether there is a notice to show.</summary>
        public bool HasNotice => Notice.Length > 0;

        /// <summary>Gets or sets the style selected, whose preview is shown.</summary>
        public StyleRowViewModel SelectedStyle
        {
            get => _selected;
            set
            {
                if (value != null && Set(ref _selected, value))
                {
                    _preview = null;
                    _previewModel?.Invalidate();
                    Raise(nameof(Preview));
                    Raise(nameof(Description));
                    Raise(nameof(Notice));
                    Raise(nameof(HasNotice));
                    Raise(nameof(PreviewTitle));
                }
            }
        }

        /// <summary>Gets the description under the preview: the style's arrows, text and scale, and how many dimensions are drawn in it.</summary>
        /// <remarks>"ISO-25 · arrows closed filled 2.5 · text 2.5 above the line · overall scale 1 · Used by 38 dimensions."</remarks>
        public string Description
        {
            get
            {
                if (_selected != null && _selected.IsOverrides)
                {
                    return OverridesText();
                }

                if (_selected == null || !_document.Database.DimStyleTable.Has(_selected.Name))
                {
                    return string.Empty;
                }

                SortedDictionary<string, object> v = CadDimStyleEditor.Read(
                    _document.Database.DimStyleTable[_selected.Name]
                );
                string[] vertical =
                {
                    CadTexts.Get("ui.dim-style-manager.centred-on-the-line"),
                    CadTexts.Get("ui.dim-style-manager.above-the-line"),
                    CadTexts.Get("ui.dim-style-manager.outside-the-line"),
                    CadTexts.Get("ui.dim-style-manager.placed-as-jis"),
                    CadTexts.Get("ui.dim-style-manager.below-the-line"),
                };
                int tad = v.TryGetValue("Dimtad", out object t) && t is int i && i >= 0 && i < vertical.Length ? i : 0;
                object arrow =
                    v.TryGetValue("Dimsah", out object sah) && sah is bool split && split
                        ? Value(v, "Dimblk1")
                        : Value(v, "Dimblk");
                return CadTexts.Plural(
                    "ui.dim-style-manager.describe-used-by",
                    _selected.Uses,
                    _selected.Name,
                    ArrowWords(CadDimStyleEditor.Text(arrow)),
                    Number(v, "Dimasz"),
                    Number(v, "Dimtxt"),
                    vertical[tad],
                    Number(v, "Dimscale")
                );
            }
        }

        /// <summary>An arrowhead as a description names it: AutoCAD's own is words of the language, the others are names.</summary>
        internal static string ArrowWords(string name) =>
            string.Equals(name, CadArrowheads.ClosedFilled, StringComparison.OrdinalIgnoreCase)
                ? CadTexts.Get("ui.dim-style-manager.closed-filled")
                : name.ToLowerInvariant();

        /// <summary>Gets the preview of the style selected: a linear, a radius and an angular dimension, as the DIM commands draw them.</summary>
        public ImageSource Preview =>
            _preview
            ?? (
                _selected == null
                    ? null
                    : _preview = CadStylePreview.Dimensions(
                        _document.Database,
                        ValuesOfSelected(),
                        _document.Fonts,
                        360,
                        230
                    )
            );

        /// <summary>
        /// Gets what the preview view shows of the style selected: the overview sample (a linear, a radius and an angle), drawn at the
        /// frame's real size, a part named by a tooltip as the pointer passes over it; it has no fields to light.
        /// </summary>
        public StylePreviewViewModel PreviewModel =>
            _previewModel
            ?? (
                _previewModel = new StylePreviewViewModel(
                    new DimPreviewSource(
                        _document.Database,
                        ValuesOfSelected,
                        () => CadDimSampleKind.Overview,
                        _ => string.Empty,
                        _ => null
                    ),
                    _document.Fonts
                )
                {
                    CanEdit = false,
                }
            );

        /// <summary>The variables of the row selected: the style's, or the header's for <c>&lt;style overrides&gt;</c>; none where no row is.</summary>
        private SortedDictionary<string, object> ValuesOfSelected()
        {
            if (_selected != null && _selected.IsOverrides)
            {
                return CadDimStyleEditor.Read(_document.Database.GetDimstyleData());
            }

            return _selected != null && _document.Database.DimStyleTable.Has(_selected.Name)
                ? CadDimStyleEditor.Read(_document.Database.DimStyleTable[_selected.Name])
                : new SortedDictionary<string, object>();
        }

        /// <summary>What the description says of <c>&lt;style overrides&gt;</c>: the variables the header changes over the current style, each with the style's value.</summary>
        private string OverridesText()
        {
            List<string> changes = CadDimStyleEditor
                .Overrides(_document.Database)
                .Select(d =>
                    CadTexts.Format("ui.dim-style-manager.style", d.Key.ToUpperInvariant(), d.Value[1], d.Value[0])
                )
                .ToList();
            return CadTexts.Format(
                "ui.dim-style-manager.describe-overrides",
                "<style overrides>", // not translated: the row's name, as AutoCAD's
                CadDimStyleEditor.Current(_document.Database),
                changes.Count == 0 ? string.Empty : changes.Aggregate((a, b) => CadTexts.Join(a, ", ", b))
            );
        }

        /// <summary>Gets the notice under the description: why an edit was refused; else empty, the notice hidden.</summary>
        public string Notice => _notice;

        /// <summary>Gets the command of Set Current.</summary>
        public ICommand SetCurrentCommand { get; }

        /// <summary>Gets the command of New...: a name and the style it starts with asked, then the New dialog.</summary>
        public ICommand NewCommand { get; }

        /// <summary>Gets the command of Modify...</summary>
        public ICommand ModifyCommand { get; }

        /// <summary>Gets the command of Override...: the current style's dialog; OK writes overrides into the dimensions selected, or with none selected sets them on the current style for the dimensions drawn next.</summary>
        public ICommand OverrideCommand { get; }

        /// <summary>Gets the command of Compare...</summary>
        public ICommand CompareCommand { get; }

        /// <summary>Gets the command of Delete.</summary>
        public ICommand DeleteCommand { get; }

        /// <summary>Gets the command of Rename.</summary>
        public ICommand RenameCommand { get; }

        /// <summary>Gets the command of Save to current style, the menu row of <c>&lt;style overrides&gt;</c>.</summary>
        public ICommand SaveToCurrentStyleCommand { get; }

        /// <summary>Gets the command of Close.</summary>
        public ICommand CloseCommand { get; }

        /// <summary>
        /// Gets or sets what warns that making a style current discards the overrides in force, "Setting another style current
        /// will discard your style overrides.": true to go on. Set by the window; with none the style is made current.
        /// </summary>
        public Func<bool> ConfirmDiscardOverrides { get; set; }

        /// <summary>
        /// Makes the style selected current, its variables given to the header. Where overrides are in force (the list shows
        /// <c>&lt;style overrides&gt;</c>) the warning is shown first, and they are discarded with the change.
        /// </summary>
        /// <returns>Whether it was made current.</returns>
        public bool SetCurrent()
        {
            if (_selected == null || _selected.IsOverrides)
            {
                return false;
            }

            if (CadDimStyleEditor.Overrides(_document.Database).Count > 0 && ConfirmDiscardOverrides?.Invoke() == false)
            {
                return false;
            }

            return Report(
                _document.TellingVariables(() => CadDimStyleEditor.SetCurrent(_document, _selected.Name)),
                _selected.Name
            );
        }

        /// <summary>
        /// Makes the New dialog as Continue of Create New Dimension Style opens it: the name asked (Copy of the style selected
        /// offered) and the style it starts with; null where the name is not given.
        /// </summary>
        /// <returns>The dialog's view model, or null.</returns>
        public DimStyleEditViewModel CreateNew()
        {
            List<string> choices = Styles.Where(s => !s.IsOverrides && !s.IsChild).Select(s => s.Name).ToList();
            string start = SelectedStyleName
                ?? CadDimStyleEditor.Current(_document.Database)
                ?? choices.FirstOrDefault();
            var ask = new StyleNameViewModel(
                CadTexts.Get("ui.dim-style-manager.title.create-new-dimension-style"),
                "Copy of " + start, // not translated: a name written into the drawing
                n => _document.Database.DimStyleTable.Has(n),
                choices,
                start
            );
            string name = AskName?.Invoke(ask);
            return
                name == null
                || string.IsNullOrEmpty(ask.StartWith)
                || !_document.Database.DimStyleTable.Has(ask.StartWith)
                ? null
                : new DimStyleEditViewModel(_document, DimStyleEditMode.New, name, ask.StartWith);
        }

        /// <summary>
        /// Makes the Modify dialog of the style selected; of <c>&lt;style overrides&gt;</c>, the Override dialog of the current style,
        /// whose OK changes the overrides in force and no dimension of the drawing.
        /// </summary>
        /// <returns>The dialog's view model; null where none is selected.</returns>
        public DimStyleEditViewModel CreateModify() =>
            _selected == null ? null
            : _selected.IsOverrides
                ? new DimStyleEditViewModel(
                    _document,
                    DimStyleEditMode.Override,
                    CadDimStyleEditor.Current(_document.Database)
                )
            : new DimStyleEditViewModel(_document, DimStyleEditMode.Modify, _selected.Name);

        /// <summary>Makes the Override dialog of the current style, OK writing into the dimensions selected in the drawing, or with none selected setting the overrides of the current style.</summary>
        /// <returns>The dialog's view model; null where the drawing has no dimension style.</returns>
        public DimStyleEditViewModel CreateOverride()
        {
            string current = CadDimStyleEditor.Current(_document.Database);
            return current == null
                ? null
                : new DimStyleEditViewModel(
                    _document,
                    DimStyleEditMode.Override,
                    current,
                    null,
                    _document.Selection.Handles.ToList()
                );
        }

        /// <summary>Makes Compare, the style selected compared with itself until another is chosen, as AutoCAD opens it.</summary>
        /// <returns>The view model.</returns>
        public DimStyleCompareViewModel CreateCompare() =>
            new DimStyleCompareViewModel(_document, SelectedStyleName, SelectedStyleName);

        /// <summary>
        /// The name of the style selected; the current style where <c>&lt;style overrides&gt;</c> is, the parent where a child
        /// style is: New starts with and Compare compares the styles that are no child.
        /// </summary>
        private string SelectedStyleName =>
            _selected == null ? null
            : _selected.IsOverrides ? CadDimStyleEditor.Current(_document.Database)
            : _selected.IsChild ? CadDimStyleEditor.KindParent(_document.Database, _selected.Name)
            : _selected.Name;

        /// <summary>
        /// Deletes the style selected; refused for Standard, the current style and a style in use, the reason in <see cref="Notice"/>.
        /// Of <c>&lt;style overrides&gt;</c> it takes the overrides away, the header given the current style's values again.
        /// </summary>
        /// <returns>Whether it was deleted.</returns>
        public bool Delete()
        {
            if (_selected == null)
            {
                return false;
            }

            string current = CadDimStyleEditor.Current(_document.Database);
            return Report(
                _document.TellingVariables(() =>
                    _selected.IsOverrides
                        ? CadDimStyleEditor.SetCurrent(_document, current)
                        : CadDimStyleEditor.Delete(_document, _selected.Name)
                ),
                current
            );
        }

        /// <summary>
        /// Writes the overrides of <c>&lt;style overrides&gt;</c> into the current style, as AutoCAD's Save to current style: the
        /// dimensions drawn in it are drawn again and no override is left, in one undo step.
        /// </summary>
        /// <returns>Whether they were saved; false with another row selected.</returns>
        public bool SaveToCurrentStyle()
        {
            if (_selected == null || !_selected.IsOverrides)
            {
                return false;
            }

            string current = CadDimStyleEditor.Current(_document.Database);
            SortedDictionary<string, object> header = ValuesOfSelected();
            Dictionary<string, object> values = CadDimStyleEditor
                .Overrides(_document.Database)
                .ToDictionary(d => d.Key, d => header[d.Key]);
            return Report(
                _document.TellingVariables(() => CadDimStyleEditor.Apply(_document, current, values)),
                current
            );
        }

        /// <summary>
        /// Renames the style selected. Of <c>&lt;style overrides&gt;</c> it saves them to a new style of the name, the current style's
        /// values with the overrides over them, and makes it current, as one undo step.
        /// </summary>
        /// <param name="name">The new name; null does nothing.</param>
        /// <returns>Whether it was renamed.</returns>
        public bool Rename(string name) =>
            _selected != null
            && name != null
            && Report(
                _document.TellingVariables(() =>
                    _selected.IsOverrides
                        ? SaveOverrides(name)
                        : CadDimStyleEditor.Rename(_document, _selected.Name, name)
                ),
                name.Trim()
            );

        private CadEditResult SaveOverrides(string name)
        {
            _document.BeginGroup("DIMSTYLE");

            try
            {
                CadEditResult added = CadDimStyleEditor.Add(
                    _document,
                    name,
                    CadDimStyleEditor.Current(_document.Database),
                    ValuesOfSelected()
                );
                return added.Succeeded ? CadDimStyleEditor.SetCurrent(_document, name.Trim()) : added;
            }
            finally
            {
                _document.EndGroup();
            }
        }

        /// <summary>Shows a dialog of a style and reads the list again where it wrote, on the style it wrote.</summary>
        private void Open(DimStyleEditViewModel editor)
        {
            if (editor != null && ShowEditor != null && ShowEditor(editor))
            {
                Reload(editor.Mode == DimStyleEditMode.Override ? SelectedStyleName : editor.StyleName);
            }
        }

        private bool Report(CadEditResult result, string show)
        {
            _notice = result.Succeeded ? string.Empty : result.Message;
            Raise(nameof(Notice));
            Raise(nameof(HasNotice));
            Raise(nameof(IsNoticeWarning));

            if (result.Succeeded)
            {
                Reload(show);
            }

            return result.Succeeded;
        }

        /// <summary>Reads the list again, as the filter has it, the style named selected where listed, else the first.</summary>
        internal void Reload(string show)
        {
            Styles.Clear();
            string current = CadDimStyleEditor.Current(_document.Database);

            IReadOnlyList<DxfDimStyleTableRecord> parents = CadDimStyleEditor.Styles(
                _document.Database,
                out Dictionary<string, string> names
            );
            ILookup<string, string> children = _document
                .Database.DimStyleTable.Select(s => s.Name)
                .Where(n => !string.IsNullOrEmpty(n) && CadDimStyleEditor.KindParent(names, n) != null)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToLookup(n => CadDimStyleEditor.KindParent(names, n), StringComparer.OrdinalIgnoreCase);

            foreach (DxfDimStyleTableRecord style in parents)
            {
                int uses = CadDimStyleEditor.CountUses(_document, style.Name);

                if (
                    _filter == TextStyleViewModel.AllStyles
                    || uses > 0
                    || string.Equals(style.Name, current, StringComparison.OrdinalIgnoreCase)
                )
                {
                    bool isCurrent = string.Equals(style.Name, current, StringComparison.OrdinalIgnoreCase);
                    Styles.Add(new StyleRowViewModel(style.Name, isCurrent, uses));

                    // The overrides in force are listed under the current style, as AutoCAD lists <style overrides>.
                    if (isCurrent && CadDimStyleEditor.Overrides(_document.Database).Count > 0)
                    {
                        Styles.Add(new StyleRowViewModel("<style overrides>", false, 0, null, true));
                    }

                    // A child is never current: making it current makes its parent so, with the child's values over it.
                    foreach (string child in children[style.Name])
                    {
                        int drawn = CadDimStyleEditor.CountUses(_document, child);

                        if (_filter == TextStyleViewModel.AllStyles || drawn > 0)
                        {
                            var kind = (CadDimStyleKind)(child[child.Length - 1] - '0');
                            Styles.Add(
                                new StyleRowViewModel(child, false, drawn)
                                {
                                    KindName =
                                        kind == CadDimStyleKind.Radius
                                            ? CadTexts.Get("ui.dim-style-manager.radial")
                                            : kind.ToString(),
                                }
                            );
                        }
                    }
                }
            }

            _selected = null;
            SelectedStyle = Styles.FirstOrDefault(s => string.Equals(s.Name, show, StringComparison.OrdinalIgnoreCase))
                ?? Styles.FirstOrDefault();
            Raise(nameof(SelectedStyle));
            Raise(nameof(CurrentStyleText));
            Raise(nameof(Footer));
            Raise(nameof(Notice));
            Raise(nameof(HasNotice));
        }

        private static object Value(IDictionary<string, object> values, string name) =>
            values.TryGetValue(name, out object value) ? value : null;

        private static string Number(IDictionary<string, object> values, string name) =>
            Value(values, name) is double number
                ? number.ToString("0.####", CultureInfo.InvariantCulture)
                : string.Empty;
    }
}
