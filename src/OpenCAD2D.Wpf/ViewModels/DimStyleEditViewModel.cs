using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>What the dialog of a dimension style does with OK: makes a new style, changes one, or overrides the current one on the dimensions selected.</summary>
    public enum DimStyleEditMode
    {
        /// <summary>New dimension style: a style added, starting with another's variables.</summary>
        New,

        /// <summary>Modify dimension style: a style's variables written.</summary>
        Modify,

        /// <summary>Override current style: the variables that differ from the current style written as overrides of the dimensions selected, or of the current style where none is selected.</summary>
        Override,
    }

    /// <summary>
    /// The New, Modify and Override dialogs of a dimension style, as the design lays them out: seven tabs (Lines, Symbols and
    /// arrows, Text, Fit, Primary units, Alternate units, Tolerances), each field one dimension variable of the style with the
    /// variable named beside it, the preview drawn by the builders the DIM commands draw with, a description of the tab shown
    /// and a notice of what OK does. The variables are kept by name as <see cref="CadDimStyleEditor"/> takes them.
    /// </summary>
    public sealed class DimStyleEditViewModel : ObservableObject
    {
        private static readonly string[] TabNames =
        {
            CadTexts.Get("ui.dim-style-edit.lines"),
            CadTexts.Get("ui.dim-style-edit.symbols-and-arrows"),
            CadTexts.Get("ui.dim-style-edit.text"),
            CadTexts.Get("ui.dim-style-edit.fit"),
            CadTexts.Get("ui.dim-style-edit.primary-units"),
            CadTexts.Get("ui.dim-style-edit.alternate-units"),
            CadTexts.Get("ui.dim-style-edit.tolerances"),
        };

        // The mark in DIMPOST that puts the alternate units below the primary value, as AutoCAD's Placement writes it.
        private const string Below = "\\X";

        private readonly CadDocument _document;
        private readonly SortedDictionary<string, object> _values;
        private readonly IReadOnlyCollection<string> _selection;
        private readonly string _startWith;
        private readonly int _uses;
        private IReadOnlyList<DimTabViewModel> _chips;
        private readonly Dictionary<string, IReadOnlyList<DimFieldViewModel>> _tabs = new Dictionary<
            string,
            IReadOnlyList<DimFieldViewModel>
        >(StringComparer.Ordinal);
        private readonly Dictionary<string, IReadOnlyList<DimGroupViewModel>> _groups = new Dictionary<
            string,
            IReadOnlyList<DimGroupViewModel>
        >(StringComparer.Ordinal);
        private string _tab = TabNames[0];
        private string _refused = string.Empty;
        private ImageSource _preview;
        private StylePreviewViewModel _previewModel;
        private DimFieldViewModel _hovered;
        private DimFieldViewModel _focused;
        private bool _deviation;

        /// <summary>Makes the dialog's view model.</summary>
        /// <param name="document">The document.</param>
        /// <param name="mode">New, Modify or Override.</param>
        /// <param name="name">The style: the new name for New, the style changed for Modify, the current style for Override.</param>
        /// <param name="startWith">The style New starts with; ignored by the others.</param>
        /// <param name="selection">The objects selected; the dimensions among them are those Override writes into, and with none it sets the overrides of the current style. Ignored by the others.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document or the name is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the style read is not in the drawing.</exception>
        public DimStyleEditViewModel(
            CadDocument document,
            DimStyleEditMode mode,
            string name,
            string startWith = null,
            IReadOnlyCollection<string> selection = null
        )
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            Mode = mode;
            StyleName = name ?? throw new ArgumentNullException(nameof(name));
            string read = mode == DimStyleEditMode.New ? startWith : name;

            if (read == null || !document.Database.DimStyleTable.Has(read))
            {
                throw new ArgumentException("The drawing has no dimension style " + read + ".", nameof(name));
            }

            // Only the dimensions of the selection count: with none, Override works on the current style's overrides.
            _selection = (selection ?? Array.Empty<string>())
                .Where(h => document.FindEntity(h) is DxfDimension)
                .ToList();

            // Override of the current style opens on the values in force, those the dimensions drawn next take, the overrides
            // already set included, so that a value typed back to the style's removes its override.
            _values = CadDimStyleEditor.Read(
                mode == DimStyleEditMode.Override && _selection.Count == 0
                    ? document.Database.GetDimstyleData()
                    : document.Database.DimStyleTable[read]
            );

            if (mode != DimStyleEditMode.Override)
            {
                _values[CadDimStyleEditor.AnnotativeKey] =
                    document.Database.DimStyleTable[read].Annotative == DxfAnnotativeStates.True;
            }

            Original = new SortedDictionary<string, object>(_values, StringComparer.Ordinal);
            ArrowChooser = new UserArrowChooser(
                CadBlocks.Named(document.Database).Select(b => b.Name).ToList(),
                string.Empty
            );

            // Once Select Custom Arrow Block closes, the lists show the arrowhead in use again.
            ArrowChooser.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(UserArrowChooser.IsChoosingUserArrow))
                {
                    Changed();
                }
            };
            _startWith = startWith;
            _uses = mode == DimStyleEditMode.Modify ? CadDimStyleEditor.CountUses(document, name) : 0;
            OkCommand = new DelegateCommand(_ => Ok());
            CancelCommand = new DelegateCommand(_ => CloseRequested?.Invoke(this, false));
            TextStylesCommand = new DelegateCommand(_ =>
            {
                ShowTextStyles?.Invoke();
                RefreshTextStyles();
            });
            BuildTabs();
        }

        /// <summary>Raised when the dialog is to close: true after OK, false after Cancel.</summary>
        public event EventHandler<bool> CloseRequested;

        /// <summary>Raised when a click on a part of the preview chooses a field: the view focuses its control and scrolls it into view (the tab is already shown).</summary>
        public event EventHandler<DimFieldViewModel> FocusRequested;

        /// <summary>Gets or sets what shows the Text Style dialog, as the "…" beside Text style does. Set by the window.</summary>
        public Action ShowTextStyles { get; set; }

        /// <summary>Gets the Select Custom Arrow Block that "User Arrow..." of the arrowhead lists opens, which <see cref="SelectArrowBlockWindow"/> shows.</summary>
        public UserArrowChooser ArrowChooser { get; }

        /// <summary>Gets what OK does.</summary>
        public DimStyleEditMode Mode { get; }

        /// <summary>Gets the style's name.</summary>
        public string StyleName { get; }

        /// <summary>Gets the title: "New dimension style: Copy of ISO-25", "Modify dimension style: ISO-25", "Override current style: ISO-25".</summary>
        public string Title =>
            Mode == DimStyleEditMode.New ? CadTexts.Format("ui.dim-style-edit.title.new-style", StyleName)
            : Mode == DimStyleEditMode.Modify ? CadTexts.Format("ui.dim-style-edit.title.modify-style", StyleName)
            : CadTexts.Format("ui.dim-style-edit.title.override-style", StyleName);

        /// <summary>Gets the title over the preview: "Preview of ISO-25".</summary>
        public string PreviewTitle => CadTexts.Format("ui.dim-style-edit.title.preview-of", StyleName);

        /// <summary>Gets the variables as they were read, before any field set them.</summary>
        public IReadOnlyDictionary<string, object> Original { get; }

        /// <summary>Gets the variables as the fields have set them, by name.</summary>
        public IReadOnlyDictionary<string, object> Values => _values;

        /// <summary>Gets the tabs, in the design's order.</summary>
        public IReadOnlyList<string> Tabs => TabNames;

        /// <summary>Gets or sets the tab shown, by its name as <see cref="Tabs"/> spells it, letters of either case the same.</summary>
        public string Tab
        {
            get => _tab;
            set
            {
                string tab = TabNames.FirstOrDefault(t => string.Equals(t, value, StringComparison.OrdinalIgnoreCase));

                if (tab != null && Set(ref _tab, tab))
                {
                    Raise(nameof(Fields));
                    Raise(nameof(Groups));
                    Raise(nameof(LeftGroups));
                    Raise(nameof(RightGroups));
                    Raise(nameof(WideGroups));
                    Raise(nameof(Description));
                    _previewModel?.Invalidate();
                    UpdateLinks();
                }
            }
        }

        /// <summary>
        /// Gets what the preview view shows: the sample of the tab shown (made again as a value changes or the tab does), the parts the
        /// field active lights, the callouts and chips, and the part under the pointer with the fields that set it.
        /// </summary>
        public StylePreviewViewModel PreviewModel
        {
            get
            {
                if (_previewModel == null)
                {
                    _previewModel = new StylePreviewViewModel(
                        new DimPreviewSource(
                            _document.Database,
                            () => _values,
                            () => SampleOf(_tab),
                            key => AllFields().FirstOrDefault(f => f.PreviewKey == key)?.ValueText,
                            key => AllFields().FirstOrDefault(f => f.PreviewKey == key)?.Label
                        ),
                        _document.Fonts
                    )
                    {
                        InCurrentTab = key => Fields.Any(f => f.PreviewKey == key),
                    };
                    _previewModel.PropertyChanged += (s, e) =>
                    {
                        if (e.PropertyName == nameof(StylePreviewViewModel.HoverPart))
                        {
                            UpdateLinks();
                        }
                    };
                    _previewModel.FieldRequested += (s, key) => ChooseField(key);
                }

                return _previewModel;
            }
        }

        /// <summary>Gets the field the preview shows: the one under the pointer, else the one with the keyboard focus; null for none.</summary>
        public DimFieldViewModel ActiveField => _hovered ?? _focused;

        /// <summary>Tells the dialog the keyboard focus entered a field's row or left it, as the window sees it.</summary>
        /// <param name="field">The field.</param>
        /// <param name="focused">True where the focus is in it now.</param>
        internal void SetFocused(DimFieldViewModel field, bool focused)
        {
            if (focused)
            {
                _focused = field;
            }
            else if (ReferenceEquals(_focused, field))
            {
                _focused = null;
            }

            UpdateLinks();
        }

        /// <summary>Tells the dialog the pointer entered a field's row or left it, as the window sees it.</summary>
        /// <param name="field">The field.</param>
        /// <param name="hovered">True where the pointer is over it now.</param>
        internal void SetHovered(DimFieldViewModel field, bool hovered)
        {
            if (hovered)
            {
                _hovered = field;
            }
            else if (ReferenceEquals(_hovered, field))
            {
                _hovered = null;
            }

            UpdateLinks();
        }

        private IEnumerable<DimFieldViewModel> AllFields() => TabNames.SelectMany(t => _tabs[t]);

        private static CadDimSampleKind SampleOf(string tab) =>
            tab == "Lines" ? CadDimSampleKind.Lines
            : tab == "Symbols and arrows" ? CadDimSampleKind.SymbolsAndArrows
            : tab == "Text" ? CadDimSampleKind.Text
            : tab == "Fit" ? CadDimSampleKind.Fit
            : tab == "Primary units" ? CadDimSampleKind.PrimaryUnits
            : tab == "Alternate units" ? CadDimSampleKind.AlternateUnits
            : CadDimSampleKind.Tolerances;

        /// <summary>The preview told which field is active, the fields that set the part under the pointer lit, the tabs that hold some marked.</summary>
        private void UpdateLinks()
        {
            DimFieldViewModel active = _hovered ?? _focused;
            string key = active == null || active.Kind == DimFieldKind.Header ? null : active.PreviewKey;
            PreviewModel.SetActiveKey(key);
            IReadOnlyList<string> keys = PreviewModel.HoverKeys;

            foreach (DimFieldViewModel field in AllFields())
            {
                field.IsActive = ReferenceEquals(field, active) && key != null;
                field.IsLit = field.Kind != DimFieldKind.Header && keys.Contains(field.PreviewKey);
            }

            foreach (DimTabViewModel chip in TabChips)
            {
                chip.Refresh(chip.Name != _tab && _tabs[chip.Name].Any(f => f.IsLit));
            }

            Raise(nameof(ActiveField));
        }

        /// <summary>A click on a part of the preview chose a field by its key: the first of the tab shown, else the first in tab order; its tab shown and the window asked to focus it.</summary>
        private void ChooseField(string key)
        {
            DimFieldViewModel field = Fields.FirstOrDefault(f => f.PreviewKey == key)
                ?? AllFields().FirstOrDefault(f => f.PreviewKey == key);

            if (field == null)
            {
                return;
            }

            string tab = TabNames.First(t => _tabs[t].Contains(field));
            Tab = tab;
            _focused = field;
            UpdateLinks();
            FocusRequested?.Invoke(this, field);
        }

        /// <summary>Gets the chips of the tabs, the one shown checked.</summary>
        public IReadOnlyList<DimTabViewModel> TabChips =>
            _chips ?? (_chips = TabNames.Select(t => new DimTabViewModel(this, t)).ToList());

        /// <summary>Gets the fields of the tab shown, a group's title before its fields.</summary>
        public IReadOnlyList<DimFieldViewModel> Fields => _tabs[_tab];

        /// <summary>Gets the group boxes of the tab shown, left column first, then the right, then the wide ones.</summary>
        public IReadOnlyList<DimGroupViewModel> Groups => _groups[_tab];

        /// <summary>Gets the group boxes of the tab shown that sit in the left column, beside the preview.</summary>
        public IReadOnlyList<DimGroupViewModel> LeftGroups => In(DimGroupColumn.Left);

        /// <summary>Gets the group boxes of the tab shown that sit in the right column, under the preview.</summary>
        public IReadOnlyList<DimGroupViewModel> RightGroups => In(DimGroupColumn.Right);

        /// <summary>Gets the group boxes of the tab shown that run across its width, under both columns.</summary>
        public IReadOnlyList<DimGroupViewModel> WideGroups => In(DimGroupColumn.Wide);

        /// <summary>Gets the group boxes of a tab, in the order of its fields.</summary>
        /// <param name="tab">The tab, as "Text".</param>
        /// <returns>The group boxes.</returns>
        public IReadOnlyList<DimGroupViewModel> GroupsOf(string tab) =>
            _groups[TabNames.First(t => string.Equals(t, tab, StringComparison.OrdinalIgnoreCase))];

        private IReadOnlyList<DimGroupViewModel> In(DimGroupColumn column) =>
            _groups[_tab].Where(g => g.Column == column).ToList();

        /// <summary>Gets the fields of a tab.</summary>
        /// <param name="tab">The tab, as "Text".</param>
        /// <returns>The fields.</returns>
        public IReadOnlyList<DimFieldViewModel> FieldsOf(string tab) =>
            _tabs[TabNames.First(t => string.Equals(t, tab, StringComparison.OrdinalIgnoreCase))];

        /// <summary>
        /// Gets the description under the preview, of the tab shown: "ISO-25 · text 2.5 in Standard, above the line, centred,
        /// offset 0.625, aligned as ISO." on the Text tab.
        /// </summary>
        public string Description => Describe(_tab);

        /// <summary>
        /// Gets the notice under the description: why OK was refused; else
        /// what OK does, as "The preview redraws as a value changes. OK writes the style to the file and redraws the 38
        /// dimensions that use it, as one undo step."
        /// </summary>
        public string Notice
        {
            get
            {
                if (_refused.Length > 0)
                {
                    return _refused;
                }

                switch (Mode)
                {
                    case DimStyleEditMode.Override:
                        return ManagerNotices.Override(_selection.Count);
                    case DimStyleEditMode.New:
                        return CadTexts.Get("ui.dim-style-edit.the-preview-redraws-as-a-value");
                    default:
                        return CadTexts.Plural("ui.dim-style-edit.the-preview-redraws-as-a-value-2", _uses);
                }
            }
        }

        /// <summary>Gets whether the notice says why OK was refused, drawn as a warning.</summary>
        public bool IsNoticeWarning => _refused.Length > 0;

        /// <summary>Gets the preview: a linear, a radius and an angular dimension in the variables set, drawn by the DIM commands' builders.</summary>
        public ImageSource Preview =>
            _preview ?? (_preview = CadStylePreview.Dimensions(_document.Database, _values, _document.Fonts, 256, 164));

        /// <summary>Gets the command of OK.</summary>
        public ICommand OkCommand { get; }

        /// <summary>Gets the command of Cancel.</summary>
        public ICommand CancelCommand { get; }

        /// <summary>Gets the command of the "…" beside Text style: the Text Style dialog, then the list of text styles read again.</summary>
        public ICommand TextStylesCommand { get; }

        /// <summary>Writes what the fields set, as OK does: the style added (New), written (Modify) or the overrides written into the dimensions selected, or set on the current style where none is (Override).</summary>
        /// <returns>Whether it was written; the reason in <see cref="Notice"/> where not.</returns>
        public bool Ok()
        {
            DimFieldViewModel wrong = _tabs.Values.SelectMany(f => f).FirstOrDefault(f => !f.IsValid);

            if (wrong != null)
            {
                Refuse(CadTexts.Format("ui.dim-style-edit.must-be-a-number", wrong.Label));
                return false;
            }

            CadEditResult result = _document.TellingVariables(Write);

            if (!result.Succeeded)
            {
                Refuse(result.Message);
                return false;
            }

            CloseRequested?.Invoke(this, true);
            return true;
        }

        private CadEditResult Write()
        {
            switch (Mode)
            {
                case DimStyleEditMode.New:
                    return CadDimStyleEditor.Add(_document, StyleName, _startWith, _values);
                case DimStyleEditMode.Modify:
                    return CadDimStyleEditor.Apply(_document, StyleName, _values);
                default:
                    IDictionary<string, object> changed = CadDimStyleEditor
                        .Compare(Original.ToDictionary(v => v.Key, v => v.Value), _values)
                        .ToDictionary(d => d.Key, d => _values[d.Key]);
                    return CadDimStyleEditor.Override(_document, _selection, changed);
            }
        }

        private void Refuse(string why)
        {
            _refused = why ?? string.Empty;
            Raise(nameof(Notice));
            Raise(nameof(IsNoticeWarning));
        }

        /// <summary>A field set a variable: the fields read again (one may set or grey another), the preview and the description drawn again.</summary>
        private void Changed()
        {
            foreach (DimFieldViewModel field in _tabs.Values.SelectMany(f => f))
            {
                field.Refresh();
            }

            _preview = null;
            _previewModel?.Invalidate();
            UpdateLinks();
            Raise(nameof(Preview));
            Raise(nameof(Description));
        }

        private void RefreshTextStyles()
        {
            foreach (DimFieldViewModel field in _tabs.Values.SelectMany(f => f).Where(f => f.Variable == "DIMTXSTY"))
            {
                field.SetChoices(TextStyleChoices());
            }

            Changed();
        }

        private object Get(string name) => _values.TryGetValue(name, out object value) ? value : null;

        private double Real(string name) => Get(name) is double value ? value : 0.0;

        private int Whole(string name) => Get(name) is int value ? value : 0;

        private bool Flag(string name) => Get(name) is bool value && value;

        private string Words(string name) => Get(name) as string ?? string.Empty;

        private void Put(string name, object value)
        {
            if (_values.ContainsKey(name))
            {
                _values[name] = value;
            }
        }

        private DimFieldViewModel Field(
            DimFieldKind kind,
            string label,
            string variable,
            Func<object> get,
            Action<object> set,
            IReadOnlyList<DimChoice> choices = null,
            Func<bool> enabled = null,
            string shown = null
        ) => new DimFieldViewModel(kind, label, variable, get, set, choices, Changed, enabled, shown);

        private DimFieldViewModel Header(string label) => Field(DimFieldKind.Header, label, string.Empty, null, null);

        private static DimGroupViewModel Group(string title, DimGroupColumn column, params DimRowViewModel[] rows) =>
            new DimGroupViewModel(title, column, new[] { rows });

        private static DimGroupViewModel Wide(string title, DimRowViewModel[] first, DimRowViewModel[] second) =>
            new DimGroupViewModel(title, DimGroupColumn.Wide, new[] { first, second });

        /// <summary>A group whose lists sit under their labels, the width of the box, as the right column's do: where the words of an item are long.</summary>
        private static DimGroupViewModel Stacked(DimGroupViewModel group)
        {
            foreach (DimFieldViewModel field in group.Fields.Where(f => f.Kind == DimFieldKind.Choice))
            {
                field.IsStacked = true;
            }

            return group;
        }

        private static DimRowViewModel[] Rows(params DimRowViewModel[] rows) => rows;

        private static DimRowViewModel Pair(string caption, DimFieldViewModel first, DimFieldViewModel second) =>
            DimRowViewModel.Pair(caption, first, second);

        /// <summary>A tab from its group boxes: the boxes as the window lays them out, and the flat list of fields, a group's title before its fields.</summary>
        private void AddTab(string name, params DimGroupViewModel[] groups)
        {
            _groups[name] = groups;
            _tabs[name] = groups.SelectMany(g => new[] { Header(g.Title) }.Concat(g.Fields)).ToList();
        }

        private DimFieldViewModel Plain(
            DimFieldKind kind,
            string label,
            string name,
            IReadOnlyList<DimChoice> choices = null,
            Func<bool> enabled = null
        ) => Field(kind, label, name.ToUpperInvariant(), () => Get(name), v => Put(name, v), choices, enabled);

        /// <summary>
        /// The zeros a variable leaves out, as one list: None, Leading, Trailing, Leading and trailing; the bits of feet and
        /// inches (1 and 2) of DIMZIN, DIMALTZ and DIMTZIN kept as they are.
        /// </summary>
        private DimFieldViewModel Zeros(string name, bool angular, Func<bool> enabled = null)
        {
            int leading = angular ? 1 : 4;
            int trailing = angular ? 2 : 8;
            return Field(
                DimFieldKind.Choice,
                angular
                    ? CadTexts.Get("ui.dim-style-edit.zero-suppression")
                    : CadTexts.Get("ui.dim-style-edit.leading-and-trailing"),
                name.ToUpperInvariant(),
                () => Whole(name) & (leading | trailing),
                v => Put(name, (Whole(name) & ~(leading | trailing)) | (int)v),
                C(
                    CadTexts.Get("ui.dim-style-edit.none"),
                    0,
                    CadTexts.Get("ui.dim-style-edit.leading"),
                    leading,
                    CadTexts.Get("ui.dim-style-edit.trailing"),
                    trailing,
                    CadTexts.Get("ui.dim-style-edit.leading-and-trailing"),
                    leading | trailing
                ),
                enabled
            );
        }

        /// <summary>DIMPOST or DIMAPOST as the one box of the design writes it, the measurement as &lt;&gt; or []: "&lt;&gt; mm"; the mark of the alternate units' placement kept out of it.</summary>
        private DimFieldViewModel Affix(string name, Func<bool> enabled = null) =>
            Field(
                DimFieldKind.Text,
                CadTexts.Get("ui.dim-style-edit.prefix-and-suffix"),
                name.ToUpperInvariant(),
                () => Unmarked(Words(name)),
                v =>
                {
                    string typed = (string)v ?? string.Empty;
                    Put(
                        name,
                        name == "Dimpost" && Words(name).EndsWith(Below, StringComparison.Ordinal)
                            ? Unmarked(typed) + Below
                            : typed
                    );
                },
                null,
                enabled
            );

        private static string Unmarked(string post) =>
            post.EndsWith(Below, StringComparison.Ordinal) ? post.Substring(0, post.Length - Below.Length) : post;

        private static IReadOnlyList<DimChoice> C(params object[] pairs)
        {
            var choices = new List<DimChoice>();

            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                choices.Add(new DimChoice((string)pairs[i], pairs[i + 1]));
            }

            return choices;
        }

        private static IReadOnlyList<DimChoice> Precision() =>
            Enumerable.Range(0, 9).Select(i => new DimChoice(i == 0 ? "0" : "0." + new string('0', i), i)).ToList();

        private static IReadOnlyList<DimChoice> Units() =>
            C(
                CadTexts.Get("ui.dim-style-edit.scientific"),
                1,
                CadTexts.Get("ui.dim-style-edit.decimal"),
                2,
                CadTexts.Get("ui.dim-style-edit.engineering"),
                3,
                CadTexts.Get("ui.dim-style-edit.architectural"),
                4,
                CadTexts.Get("ui.dim-style-edit.fractional"),
                5,
                CadTexts.Get("ui.dim-style-edit.windows-desktop"),
                6
            );

        private IReadOnlyList<DimChoice> Colours(string name)
        {
            var choices = new List<DimChoice>
            {
                new DimChoice("ByBlock", DxfColor.ByBlock),
                new DimChoice("ByLayer", DxfColor.ByLayer),
            };
            string[] names =
            {
                CadTexts.Get("ui.dim-style-edit.red"),
                CadTexts.Get("ui.dim-style-edit.yellow"),
                CadTexts.Get("ui.dim-style-edit.green"),
                CadTexts.Get("ui.dim-style-edit.cyan"),
                CadTexts.Get("ui.dim-style-edit.blue"),
                CadTexts.Get("ui.dim-style-edit.magenta"),
                CadTexts.Get("ui.dim-style-edit.white"),
            };

            for (int i = 0; i < names.Length; i++)
            {
                choices.Add(new DimChoice(names[i], DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(i + 1))));
            }

            if (
                Get(name) is DxfColor own
                && !choices.Any(c => CadDimStyleEditor.Text(c.Value) == CadDimStyleEditor.Text(own))
            )
            {
                choices.Add(
                    new DimChoice(CadTexts.Format("ui.dim-style-edit.colour", CadDimStyleEditor.Text(own)), own)
                );
            }

            return choices;
        }

        private static IReadOnlyList<DimChoice> Weights() =>
            Enum.GetValues(typeof(DxfLineWeight))
                .Cast<DxfLineWeight>()
                .Where(w => w != DxfLineWeight.ByDIPs)
                .Select(w => new DimChoice(
                    w == DxfLineWeight.ByBlock ? "ByBlock"
                        : w == DxfLineWeight.ByLayer ? "ByLayer"
                        : w == DxfLineWeight.ByLineWeightDefault ? CadTexts.Get("ui.dim-style-edit.default")
                        : ((int)w / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm",
                    w
                ))
                .ToList();

        private IReadOnlyList<DimChoice> Linetypes()
        {
            var choices = new List<DimChoice> { new DimChoice("ByBlock", null) };

            foreach (DxfLinetypeTableRecord linetype in _document.Database.LinetypeTable)
            {
                if (!string.Equals(linetype.Name, "ByBlock", StringComparison.OrdinalIgnoreCase))
                {
                    choices.Add(new DimChoice(linetype.Name, linetype.Name));
                }
            }

            return choices;
        }

        private IReadOnlyList<DimChoice> Arrows()
        {
            List<DimChoice> choices = ArrowChooser
                .ArrowNames(new[] { Words("Dimblk"), Words("Dimblk1"), Words("Dimblk2"), Words("Dimldrblk") })
                .Select(n => new DimChoice(n, n, ArrowPicture))
                .ToList();
            choices.Add(new DimChoice(UserArrowChooser.UserArrowEntry, UserArrowChooser.UserArrowEntry, ArrowPicture));
            return choices;
        }

        /// <summary>
        /// What an arrowhead list sets: "User Arrow..." asks for a block of the drawing (<see cref="KeepArrow"/> sets it once one is
        /// kept) and leaves the arrowhead as it is; any other item is set by <paramref name="set"/>.
        /// </summary>
        private Action<object> Arrowhead(Func<object> now, Action<object> set) =>
            v =>
            {
                if (v is string entry && entry == UserArrowChooser.UserArrowEntry)
                {
                    ArrowChooser.Ask(CadDimStyleEditor.Text(now()), name => KeepArrow(name, set));
                }
                else
                {
                    set(v);
                }
            };

        /// <summary>OK of Select Custom Arrow Block: the block set as the arrowhead of the list that asked, and listed in each arrowhead list before "User Arrow...".</summary>
        private void KeepArrow(string name, Action<object> set)
        {
            set(name);
            IReadOnlyList<DimChoice> arrows = Arrows();

            foreach (
                DimFieldViewModel field in _tabs
                    .Values.SelectMany(f => f)
                    .Where(f => f.Choices.Any(c => c.IsUserArrowEntry))
            )
            {
                field.SetChoices(arrows);
            }
        }

        /// <summary>The picture of an entry of the arrowhead lists, as AutoCAD's lists show it; a user arrow from its block copied alone.</summary>
        private BitmapSource ArrowPicture(string name) =>
            CadStylePreview.ArrowheadEntry(name, () => _document.Database, "DimensionStyle");

        private IReadOnlyList<DimChoice> TextStyleChoices() =>
            CadTextStyleEditor.Styles(_document.Database).Select(s => new DimChoice(s.Name, s.Name)).ToList();

        private bool Fractions => Whole("Dimlunit") == 4 || Whole("Dimlunit") == 5;

        private string Method =>
            Flag("Dimlim") ? CadTexts.Get("ui.dim-style-edit.limits")
            : !Flag("Dimtol") ? CadTexts.Get("ui.dim-style-edit.none")
            : _deviation || Math.Abs(Real("Dimtm") - Real("Dimtp")) > 1E-12
                ? CadTexts.Get("ui.dim-style-edit.deviation")
            : CadTexts.Get("ui.dim-style-edit.symmetrical");

        /// <summary>
        /// The fields of the seven tabs, each a variable of the style, in the design's order and words, set in the group boxes
        /// of AutoCAD's tabs: the left column, the right column under the preview, and on Lines the Extension lines across the width.
        /// </summary>
        private void BuildTabs()
        {
            AddTab(
                CadTexts.Get("ui.dim-style-edit.lines"),
                Group(
                    CadTexts.Get("ui.dim-style-edit.dimension-lines"),
                    DimGroupColumn.Left,
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.colour-2"),
                        "Dimclrd",
                        Colours("Dimclrd")
                    ),
                    Plain(DimFieldKind.Choice, CadTexts.Get("ui.dim-style-edit.linetype"), "Dimltype", Linetypes()),
                    Plain(DimFieldKind.Choice, CadTexts.Get("ui.dim-style-edit.lineweight"), "Dimlwd", Weights()),
                    Plain(DimFieldKind.Number, CadTexts.Get("ui.dim-style-edit.extend-beyond-ticks"), "Dimdle"),
                    Plain(DimFieldKind.Number, CadTexts.Get("ui.dim-style-edit.baseline-spacing"), "Dimdli"),
                    Pair(
                        CadTexts.Get("ui.dim-style-edit.suppress"),
                        Plain(DimFieldKind.Flag, CadTexts.Get("ui.dim-style-edit.suppress-dim-line-1"), "Dimsd1"),
                        Plain(DimFieldKind.Flag, CadTexts.Get("ui.dim-style-edit.suppress-dim-line-2"), "Dimsd2")
                    )
                ),
                Wide(
                    CadTexts.Get("ui.dim-style-edit.title.extension-lines"),
                    Rows(
                        Plain(
                            DimFieldKind.Choice,
                            CadTexts.Get("ui.dim-style-edit.colour-2"),
                            "Dimclre",
                            Colours("Dimclre")
                        ),
                        Plain(
                            DimFieldKind.Choice,
                            CadTexts.Get("ui.dim-style-edit.linetype-ext-line-1"),
                            "Dimltex1",
                            Linetypes()
                        ),
                        Plain(
                            DimFieldKind.Choice,
                            CadTexts.Get("ui.dim-style-edit.linetype-ext-line-2"),
                            "Dimltex2",
                            Linetypes()
                        ),
                        Plain(DimFieldKind.Choice, CadTexts.Get("ui.dim-style-edit.lineweight"), "Dimlwe", Weights()),
                        Pair(
                            CadTexts.Get("ui.dim-style-edit.suppress"),
                            Plain(DimFieldKind.Flag, CadTexts.Get("ui.dim-style-edit.suppress-ext-line-1"), "Dimse1"),
                            Plain(DimFieldKind.Flag, CadTexts.Get("ui.dim-style-edit.suppress-ext-line-2"), "Dimse2")
                        )
                    ),
                    Rows(
                        Plain(DimFieldKind.Number, CadTexts.Get("ui.dim-style-edit.extend-beyond-dim-lines"), "Dimexe"),
                        Plain(DimFieldKind.Number, CadTexts.Get("ui.dim-style-edit.offset-from-origin"), "Dimexo"),
                        Field(
                            DimFieldKind.Flag,
                            CadTexts.Get("ui.dim-style-edit.fixed-length-extension-lines"),
                            "DIMFXLON",
                            () => Get("DimfxlenOn"),
                            v => Put("DimfxlenOn", v)
                        ),
                        Field(
                            DimFieldKind.Number,
                            CadTexts.Get("ui.dim-style-edit.length"),
                            "DIMFXL",
                            () => Get("Dimfxlen"),
                            v => Put("Dimfxlen", v),
                            null,
                            () => Flag("DimfxlenOn")
                        )
                    )
                )
            );

            IReadOnlyList<DimChoice> arrows = Arrows();
            AddTab(
                CadTexts.Get("ui.dim-style-edit.symbols-and-arrows"),
                Group(
                    CadTexts.Get("ui.dim-style-edit.arrowheads"),
                    DimGroupColumn.Left,
                    Field(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.first"),
                        "DIMBLK1",
                        () => Flag("Dimsah") ? Get("Dimblk1") : Get("Dimblk"),
                        Arrowhead(
                            () => Flag("Dimsah") ? Get("Dimblk1") : Get("Dimblk"),
                            v =>
                            {
                                Put("Dimsah", false);
                                Put("Dimblk", v);
                                Put("Dimblk1", v);
                                Put("Dimblk2", v);
                            }
                        ),
                        arrows
                    ),
                    Field(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.second"),
                        "DIMBLK2",
                        () => Flag("Dimsah") ? Get("Dimblk2") : Get("Dimblk"),
                        Arrowhead(
                            () => Flag("Dimsah") ? Get("Dimblk2") : Get("Dimblk"),
                            v =>
                            {
                                object first = Flag("Dimsah") ? Get("Dimblk1") : Get("Dimblk");
                                bool same = string.Equals(
                                    CadDimStyleEditor.Text(first),
                                    CadDimStyleEditor.Text(v),
                                    StringComparison.Ordinal
                                );
                                Put("Dimsah", !same);
                                Put(same ? "Dimblk" : "Dimblk1", first);
                                Put("Dimblk2", v);
                            }
                        ),
                        arrows
                    ),
                    Field(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.leader"),
                        "DIMLDRBLK",
                        () => Get("Dimldrblk"),
                        Arrowhead(() => Get("Dimldrblk"), v => Put("Dimldrblk", v)),
                        arrows
                    ),
                    Plain(DimFieldKind.Number, CadTexts.Get("ui.dim-style-edit.arrow-size"), "Dimasz")
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.centre-marks"),
                    DimGroupColumn.Left,
                    Field(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.type"),
                        "DIMCEN",
                        () =>
                            Real("Dimcen") > 0.0 ? CadTexts.Get("ui.dim-style-edit.mark")
                            : Real("Dimcen") < 0.0 ? CadTexts.Get("ui.dim-style-edit.line")
                            : CadTexts.Get("ui.dim-style-edit.none"),
                        v =>
                        {
                            double size = Math.Abs(Real("Dimcen")) > 0.0 ? Math.Abs(Real("Dimcen")) : 2.5;
                            Put(
                                "Dimcen",
                                (string)v == "Mark" ? size
                                    : (string)v == "Line" ? -size
                                    : 0.0
                            );
                        },
                        C(
                            CadTexts.Get("ui.dim-style-edit.none"),
                            CadTexts.Get("ui.dim-style-edit.none"),
                            CadTexts.Get("ui.dim-style-edit.mark"),
                            CadTexts.Get("ui.dim-style-edit.mark"),
                            CadTexts.Get("ui.dim-style-edit.line"),
                            CadTexts.Get("ui.dim-style-edit.line")
                        )
                    ),
                    Field(
                            DimFieldKind.Number,
                            CadTexts.Get("ui.dim-style-edit.size"),
                            "DIMCEN",
                            () => Math.Abs(Real("Dimcen")),
                            v => Put("Dimcen", Real("Dimcen") < 0.0 ? -(double)v : (double)v),
                            null,
                            () => Real("Dimcen") != 0.0
                        )
                        .WithKey("DIMCEN#")
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.title.arc-length-symbol"),
                    DimGroupColumn.Right,
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.placement"),
                        "Dimarcsym",
                        C(
                            CadTexts.Get("ui.dim-style-edit.preceding-dimension-text"),
                            0,
                            CadTexts.Get("ui.dim-style-edit.above-dimension-text"),
                            1,
                            CadTexts.Get("ui.dim-style-edit.none"),
                            2
                        )
                    )
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.title.radius-jog-dimension"),
                    DimGroupColumn.Right,
                    Plain(DimFieldKind.Angle, CadTexts.Get("ui.dim-style-edit.jog-angle"), "Dimjogang")
                )
            );

            AddTab(
                CadTexts.Get("ui.dim-style-edit.text"),
                Group(
                    CadTexts.Get("ui.dim-style-edit.text-appearance"),
                    DimGroupColumn.Left,
                    // A style that names no text style writes in Standard, as AutoCAD reads it.
                    Field(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.text-style"),
                        "DIMTXSTY",
                        () => Words("Dimtxsty").Length > 0 ? Words("Dimtxsty") : "Standard",
                        v => Put("Dimtxsty", v),
                        TextStyleChoices()
                    ),
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.text-colour"),
                        "Dimclrt",
                        Colours("Dimclrt")
                    ),
                    Field(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.fill-colour"),
                        "DIMTFILL",
                        () =>
                            Whole("Dimtfill") == 0 ? CadTexts.Get("ui.dim-style-edit.none")
                            : Whole("Dimtfill") == 1 ? (object)CadTexts.Get("ui.dim-style-edit.background")
                            : Get("Dimtfillclr"),
                        v =>
                        {
                            Put("Dimtfill", v is string word ? (word == "Background" ? 1 : 0) : 2);

                            if (v is DxfColor colour)
                            {
                                Put("Dimtfillclr", colour);
                            }
                        },
                        C(
                                CadTexts.Get("ui.dim-style-edit.none"),
                                CadTexts.Get("ui.dim-style-edit.none"),
                                CadTexts.Get("ui.dim-style-edit.background"),
                                CadTexts.Get("ui.dim-style-edit.background")
                            )
                            .Concat(Colours("Dimtfillclr"))
                            .ToList()
                    ),
                    Plain(DimFieldKind.Number, CadTexts.Get("ui.dim-style-edit.text-height"), "Dimtxt"),
                    Plain(
                        DimFieldKind.Number,
                        CadTexts.Get("ui.dim-style-edit.fraction-height-scale"),
                        "Dimtfac",
                        null,
                        () => Fractions
                    ),
                    Field(
                            DimFieldKind.Flag,
                            CadTexts.Get("ui.dim-style-edit.draw-frame-around-text"),
                            "DIMGAP",
                            () => Real("Dimgap") < 0.0,
                            v => Put("Dimgap", (bool)v ? -Math.Abs(Real("Dimgap")) : Math.Abs(Real("Dimgap"))),
                            null,
                            null,
                            "DIMGAP<0"
                        )
                        .WithKey("DIMGAP#")
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.text-placement"),
                    DimGroupColumn.Left,
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.vertical"),
                        "Dimtad",
                        C(
                            CadTexts.Get("ui.dim-style-edit.centred"),
                            0,
                            CadTexts.Get("ui.dim-style-edit.above"),
                            1,
                            CadTexts.Get("ui.dim-style-edit.outside"),
                            2,
                            "JIS",
                            3,
                            CadTexts.Get("ui.dim-style-edit.below"),
                            4
                        )
                    ),
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.horizontal"),
                        "Dimjust",
                        C(
                            CadTexts.Get("ui.dim-style-edit.centred"),
                            0,
                            CadTexts.Get("ui.dim-style-edit.at-ext-line-1"),
                            1,
                            CadTexts.Get("ui.dim-style-edit.at-ext-line-2"),
                            2,
                            CadTexts.Get("ui.dim-style-edit.over-ext-line-1"),
                            3,
                            CadTexts.Get("ui.dim-style-edit.over-ext-line-2"),
                            4
                        )
                    ),
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.view-direction"),
                        "Dimtxtdirection",
                        C(
                            CadTexts.Get("ui.dim-style-edit.left-to-right"),
                            false,
                            CadTexts.Get("ui.dim-style-edit.right-to-left"),
                            true
                        )
                    ),
                    Field(
                        DimFieldKind.Number,
                        CadTexts.Get("ui.dim-style-edit.offset-from-dim-line"),
                        "DIMGAP",
                        () => Math.Abs(Real("Dimgap")),
                        v => Put("Dimgap", Real("Dimgap") < 0.0 ? -(double)v : (double)v)
                    )
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.title.text-alignment"),
                    DimGroupColumn.Right,
                    Field(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.alignment"),
                        "DIMTIH",
                        () =>
                            Flag("Dimtih") ? CadTexts.Get("ui.dim-style-edit.horizontal")
                            : Flag("Dimtoh") ? CadTexts.Get("ui.dim-style-edit.iso-standard")
                            : CadTexts.Get("ui.dim-style-edit.aligned-with-dimension-line"),
                        v =>
                        {
                            Put("Dimtih", (string)v == "Horizontal");
                            Put("Dimtoh", (string)v != "Aligned with dimension line");
                        },
                        C(
                            CadTexts.Get("ui.dim-style-edit.horizontal"),
                            CadTexts.Get("ui.dim-style-edit.horizontal"),
                            CadTexts.Get("ui.dim-style-edit.aligned-with-dimension-line"),
                            CadTexts.Get("ui.dim-style-edit.aligned-with-dimension-line"),
                            CadTexts.Get("ui.dim-style-edit.iso-standard"),
                            CadTexts.Get("ui.dim-style-edit.iso-standard")
                        ),
                        null,
                        "DIMTIH · DIMTOH"
                    )
                )
            );

            AddTab(
                CadTexts.Get("ui.dim-style-edit.fit"),
                Stacked(
                    Group(
                        CadTexts.Get("ui.dim-style-edit.title.fit-options"),
                        DimGroupColumn.Left,
                        Plain(
                            DimFieldKind.Choice,
                            CadTexts.Get("ui.dim-style-edit.when-space-is-short-move"),
                            "Dimatfit",
                            C(
                                CadTexts.Get("ui.dim-style-edit.either-the-text-or-the-arrows"),
                                3,
                                CadTexts.Get("ui.dim-style-edit.the-arrows"),
                                1,
                                CadTexts.Get("ui.dim-style-edit.the-text"),
                                2,
                                CadTexts.Get("ui.dim-style-edit.both-the-text-and-the-arrows"),
                                0
                            )
                        )
                    )
                ),
                Stacked(
                    Group(
                        CadTexts.Get("ui.dim-style-edit.title.text-placement"),
                        DimGroupColumn.Left,
                        Plain(
                            DimFieldKind.Choice,
                            CadTexts.Get("ui.dim-style-edit.when-text-is-not-at-the"),
                            "Dimtmove",
                            C(
                                CadTexts.Get("ui.dim-style-edit.beside-the-dimension-line"),
                                0,
                                CadTexts.Get("ui.dim-style-edit.over-the-dimension-line-with-a"),
                                1,
                                CadTexts.Get("ui.dim-style-edit.over-the-dimension-line-without-a"),
                                2
                            )
                        )
                    )
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.scale-for-dimension-features"),
                    DimGroupColumn.Right,
                    Plain(
                        DimFieldKind.Flag,
                        CadTexts.Get("ui.dim-style-edit.annotative"),
                        CadDimStyleEditor.AnnotativeKey
                    ),
                    Plain(DimFieldKind.Number, CadTexts.Get("ui.dim-style-edit.overall-scale"), "Dimscale", null, () =>
                        !Flag(CadDimStyleEditor.AnnotativeKey)
                    )
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.fine-tuning"),
                    DimGroupColumn.Right,
                    Plain(DimFieldKind.Flag, CadTexts.Get("ui.dim-style-edit.place-text-manually"), "Dimupt"),
                    Plain(
                        DimFieldKind.Flag,
                        CadTexts.Get("ui.dim-style-edit.draw-dim-line-between-ext-lines"),
                        "Dimtofl"
                    )
                )
            );

            AddTab(
                CadTexts.Get("ui.dim-style-edit.primary-units"),
                Group(
                    CadTexts.Get("ui.dim-style-edit.linear-dimensions"),
                    DimGroupColumn.Left,
                    Plain(DimFieldKind.Choice, CadTexts.Get("ui.dim-style-edit.unit-format"), "Dimlunit", Units()),
                    Plain(DimFieldKind.Choice, CadTexts.Get("ui.dim-style-edit.precision"), "Dimdec", Precision()),
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.fraction-format"),
                        "Dimfrac",
                        C(
                            CadTexts.Get("ui.dim-style-edit.horizontal"),
                            0,
                            CadTexts.Get("ui.dim-style-edit.diagonal"),
                            1,
                            CadTexts.Get("ui.dim-style-edit.not-stacked"),
                            2
                        ),
                        () => Fractions
                    ),
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.decimal-separator"),
                        "Dimdsep",
                        C(
                            CadTexts.Get("ui.dim-style-edit.period"),
                            '.',
                            CadTexts.Get("ui.dim-style-edit.comma"),
                            ',',
                            CadTexts.Get("ui.dim-style-edit.space"),
                            ' '
                        )
                    ),
                    Plain(DimFieldKind.Number, CadTexts.Get("ui.dim-style-edit.round-off"), "Dimrnd"),
                    Affix("Dimpost")
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.title.measurement-scale"),
                    DimGroupColumn.Left,
                    Plain(DimFieldKind.Number, CadTexts.Get("ui.dim-style-edit.scale-factor"), "Dimlfac")
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.title.zero-suppression"),
                    DimGroupColumn.Left,
                    Zeros("Dimzin", false)
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.angular-dimensions"),
                    DimGroupColumn.Right,
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.units-format"),
                        "Dimaunit",
                        C(
                            CadTexts.Get("ui.dim-style-edit.decimal-degrees"),
                            0,
                            CadTexts.Get("ui.dim-style-edit.degrees-minutes-seconds"),
                            1,
                            CadTexts.Get("ui.dim-style-edit.gradians"),
                            2,
                            CadTexts.Get("ui.dim-style-edit.radians"),
                            3
                        )
                    ),
                    Plain(DimFieldKind.Choice, CadTexts.Get("ui.dim-style-edit.precision"), "Dimadec", Precision()),
                    Zeros("Dimazin", true)
                )
            );

            Func<bool> alternate = () => Flag("Dimalt");
            AddTab(
                CadTexts.Get("ui.dim-style-edit.alternate-units"),
                Group(
                    CadTexts.Get("ui.dim-style-edit.title.display"),
                    DimGroupColumn.Left,
                    Plain(DimFieldKind.Flag, CadTexts.Get("ui.dim-style-edit.display-alternate-units"), "Dimalt")
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.alternate-units"),
                    DimGroupColumn.Left,
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.unit-format"),
                        "Dimaltu",
                        Units(),
                        alternate
                    ),
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.precision"),
                        "Dimaltd",
                        Precision(),
                        alternate
                    ),
                    Plain(
                        DimFieldKind.Number,
                        CadTexts.Get("ui.dim-style-edit.multiplier-for-alt-units"),
                        "Dimaltf",
                        null,
                        alternate
                    ),
                    Plain(
                        DimFieldKind.Number,
                        CadTexts.Get("ui.dim-style-edit.round-distances-to"),
                        "Dimaltrnd",
                        null,
                        alternate
                    ),
                    Affix("Dimapost", alternate)
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.title.zero-suppression"),
                    DimGroupColumn.Left,
                    Zeros("Dimaltz", false, alternate)
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.title.placement"),
                    DimGroupColumn.Right,
                    Field(
                            DimFieldKind.Choice,
                            CadTexts.Get("ui.dim-style-edit.alternate-units-shown"),
                            "DIMPOST",
                            () =>
                                Words("Dimpost").EndsWith(Below, StringComparison.Ordinal)
                                    ? CadTexts.Get("ui.dim-style-edit.below")
                                    : CadTexts.Get("ui.dim-style-edit.after"),
                            v =>
                            {
                                string post = Unmarked(Words("Dimpost"));
                                Put("Dimpost", (string)v == "Below" ? post + Below : post);
                            },
                            C(
                                CadTexts.Get("ui.dim-style-edit.after-primary-value"),
                                CadTexts.Get("ui.dim-style-edit.after"),
                                CadTexts.Get("ui.dim-style-edit.below-primary-value"),
                                CadTexts.Get("ui.dim-style-edit.below")
                            ),
                            alternate,
                            "DIMPOST \\X"
                        )
                        .WithKey("DIMPOST\\X")
                )
            );

            Func<bool> tolerance = () => Method != "None";
            AddTab(
                CadTexts.Get("ui.dim-style-edit.tolerances"),
                Group(
                    CadTexts.Get("ui.dim-style-edit.tolerance-format"),
                    DimGroupColumn.Left,
                    Field(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.method"),
                        "DIMTOL",
                        () => Method,
                        v =>
                        {
                            string method = (string)v;
                            _deviation = method == "Deviation";
                            Put("Dimlim", method == "Limits");
                            Put("Dimtol", method == "Symmetrical" || method == "Deviation");

                            if (method == "Symmetrical")
                            {
                                Put("Dimtm", Real("Dimtp"));
                            }
                        },
                        C(
                            CadTexts.Get("ui.dim-style-edit.none"),
                            CadTexts.Get("ui.dim-style-edit.none"),
                            CadTexts.Get("ui.dim-style-edit.symmetrical"),
                            CadTexts.Get("ui.dim-style-edit.symmetrical"),
                            CadTexts.Get("ui.dim-style-edit.deviation"),
                            CadTexts.Get("ui.dim-style-edit.deviation"),
                            CadTexts.Get("ui.dim-style-edit.limits"),
                            CadTexts.Get("ui.dim-style-edit.limits")
                        ),
                        null,
                        "DIMTOL · DIMLIM"
                    ),
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.precision"),
                        "Dimtdec",
                        Precision(),
                        tolerance
                    ),
                    Field(
                        DimFieldKind.Number,
                        CadTexts.Get("ui.dim-style-edit.upper-value"),
                        "DIMTP",
                        () => Get("Dimtp"),
                        v =>
                        {
                            bool symmetrical = Method == "Symmetrical";
                            Put("Dimtp", v);

                            if (symmetrical)
                            {
                                Put("Dimtm", v);
                            }
                        },
                        null,
                        tolerance
                    ),
                    Plain(DimFieldKind.Number, CadTexts.Get("ui.dim-style-edit.lower-value"), "Dimtm", null, () =>
                        Method == "Deviation" || Method == "Limits"
                    ),
                    Plain(
                        DimFieldKind.Number,
                        CadTexts.Get("ui.dim-style-edit.scaling-for-height"),
                        "Dimtfac",
                        null,
                        tolerance
                    ),
                    Plain(
                        DimFieldKind.Choice,
                        CadTexts.Get("ui.dim-style-edit.vertical-position"),
                        "Dimtolj",
                        C(
                            CadTexts.Get("ui.dim-style-edit.bottom"),
                            0,
                            CadTexts.Get("ui.dim-style-edit.middle"),
                            1,
                            CadTexts.Get("ui.dim-style-edit.top"),
                            2
                        ),
                        tolerance
                    )
                ),
                Group(
                    CadTexts.Get("ui.dim-style-edit.title.tolerance-zero-suppression"),
                    DimGroupColumn.Left,
                    Zeros("Dimtzin", false, tolerance)
                )
            );
        }

        /// <summary>The description of a tab, in the design's words, from the variables set.</summary>
        private string Describe(string tab)
        {
            string name = StyleName;

            switch (tab)
            {
                case "Lines":
                    return CadTexts.Format(
                        "ui.dim-style-edit.describe-lines",
                        name,
                        Colour("Dimclrd"),
                        N(Real("Dimdli")),
                        N(Real("Dimexe")),
                        N(Real("Dimexo"))
                    );
                case "Symbols and arrows":
                    double centre = Real("Dimcen");
                    string arrow = CadDimStyleEditor
                        .Text(Flag("Dimsah") ? Get("Dimblk1") : Get("Dimblk"))
                        .ToLowerInvariant();
                    string symbol =
                        Whole("Dimarcsym") == 0 ? CadTexts.Get("ui.dim-style-edit.before-the-text")
                        : Whole("Dimarcsym") == 1 ? CadTexts.Get("ui.dim-style-edit.above-the-text")
                        : CadTexts.Get("ui.dim-style-edit.none-2");
                    string mark =
                        centre > 0.0 ? CadTexts.Format("ui.dim-style-edit.centre-mark", N(centre))
                        : centre < 0.0 ? CadTexts.Format("ui.dim-style-edit.centre-line", N(-centre))
                        : CadTexts.Get("ui.dim-style-edit.no-centre-mark");
                    return CadTexts.Format(
                        "ui.dim-style-edit.describe-arrows",
                        name,
                        arrow,
                        N(Real("Dimasz")),
                        mark,
                        symbol
                    );
                case "Text":
                    string[] vertical =
                    {
                        CadTexts.Get("ui.dim-style-edit.centred-on-the-line"),
                        CadTexts.Get("ui.dim-style-edit.above-the-line"),
                        CadTexts.Get("ui.dim-style-edit.outside-the-line"),
                        CadTexts.Get("ui.dim-style-edit.placed-as-jis"),
                        CadTexts.Get("ui.dim-style-edit.below-the-line"),
                    };
                    string[] horizontal =
                    {
                        CadTexts.Get("ui.dim-style-edit.centred-2"),
                        CadTexts.Get("ui.dim-style-edit.at-extension-line-1"),
                        CadTexts.Get("ui.dim-style-edit.at-extension-line-2"),
                        CadTexts.Get("ui.dim-style-edit.over-extension-line-1"),
                        CadTexts.Get("ui.dim-style-edit.over-extension-line-2"),
                    };
                    string aligned =
                        Flag("Dimtih") ? CadTexts.Get("ui.dim-style-edit.horizontal-2")
                        : Flag("Dimtoh") ? CadTexts.Get("ui.dim-style-edit.aligned-as-iso")
                        : CadTexts.Get("ui.dim-style-edit.aligned-with-the-line");
                    return CadTexts.Format(
                        "ui.dim-style-edit.describe-text",
                        name,
                        N(Real("Dimtxt")),
                        Words("Dimtxsty").Length > 0 ? Words("Dimtxsty") : "Standard",
                        Pick(vertical, Whole("Dimtad")),
                        Pick(horizontal, Whole("Dimjust")),
                        N(Math.Abs(Real("Dimgap"))),
                        aligned
                    );
                case "Fit":
                    string[] moves =
                    {
                        CadTexts.Get("ui.dim-style-edit.text-and-arrows-moved-together"),
                        CadTexts.Get("ui.dim-style-edit.arrows-moved"),
                        CadTexts.Get("ui.dim-style-edit.text-moved"),
                        CadTexts.Get("ui.dim-style-edit.text-or-arrows-moved-whichever-fits"),
                    };
                    return Flag("Dimtofl")
                        ? CadTexts.Format(
                            "ui.dim-style-edit.describe-fit-drawn",
                            name,
                            Pick(moves, Whole("Dimatfit")),
                            N(Real("Dimscale"))
                        )
                        : CadTexts.Format(
                            "ui.dim-style-edit.describe-fit-not-drawn",
                            name,
                            Pick(moves, Whole("Dimatfit")),
                            N(Real("Dimscale"))
                        );
                case "Primary units":
                    string separator = Get("Dimdsep") is char c
                        ? (
                            c == ',' ? CadTexts.Get("ui.dim-style-edit.comma-2")
                            : c == ' ' ? CadTexts.Get("ui.dim-style-edit.space-2")
                            : CadTexts.Get("ui.dim-style-edit.point")
                        )
                        : CadTexts.Get("ui.dim-style-edit.point");
                    string post = Unmarked(Words("Dimpost"));
                    string[] angles =
                    {
                        CadTexts.Get("ui.dim-style-edit.decimal-degrees-2"),
                        CadTexts.Get("ui.dim-style-edit.degrees-minutes-and-seconds"),
                        CadTexts.Get("ui.dim-style-edit.gradians-2"),
                        CadTexts.Get("ui.dim-style-edit.radians-2"),
                    };
                    return CadTexts.Format(
                        "ui.dim-style-edit.describe-primary",
                        name,
                        UnitName(Whole("Dimlunit")),
                        Whole("Dimdec").ToString(CultureInfo.InvariantCulture),
                        separator,
                        Affixes(post),
                        Pick(angles, Whole("Dimaunit")),
                        Whole("Dimadec").ToString(CultureInfo.InvariantCulture)
                    );
                case "Alternate units":
                    if (!Flag("Dimalt"))
                    {
                        return CadTexts.Format("ui.dim-style-edit.alternate-units-off", name);
                    }

                    return Words("Dimpost").EndsWith(Below, StringComparison.Ordinal)
                        ? CadTexts.Format(
                            "ui.dim-style-edit.describe-alternate-below",
                            name,
                            UnitName(Whole("Dimaltu")),
                            Whole("Dimaltd").ToString(CultureInfo.InvariantCulture),
                            N(Real("Dimaltf"))
                        )
                        : CadTexts.Format(
                            "ui.dim-style-edit.describe-alternate-after",
                            name,
                            UnitName(Whole("Dimaltu")),
                            Whole("Dimaltd").ToString(CultureInfo.InvariantCulture),
                            N(Real("Dimaltf"))
                        );
                default:
                    switch (Method)
                    {
                        case "None":
                            return CadTexts.Format("ui.dim-style-edit.no-tolerance", name);
                        case "Symmetrical":
                            return CadTexts.Format(
                                "ui.dim-style-edit.describe-symmetrical",
                                name,
                                N(Real("Dimtp")),
                                Whole("Dimtdec").ToString(CultureInfo.InvariantCulture),
                                N(Real("Dimtfac"))
                            );
                        case "Limits":
                            return CadTexts.Format(
                                "ui.dim-style-edit.describe-limits",
                                name,
                                N(Real("Dimtp")),
                                N(Real("Dimtm")),
                                Whole("Dimtdec").ToString(CultureInfo.InvariantCulture),
                                N(Real("Dimtfac"))
                            );
                        default:
                            return CadTexts.Format(
                                "ui.dim-style-edit.describe-deviation",
                                name,
                                N(Real("Dimtp")),
                                N(Real("Dimtm")),
                                Whole("Dimtdec").ToString(CultureInfo.InvariantCulture),
                                N(Real("Dimtfac"))
                            );
                    }
            }
        }

        private string Colour(string name)
        {
            DimChoice choice = Colours(name)
                .FirstOrDefault(c => CadDimStyleEditor.Text(c.Value) == CadDimStyleEditor.Text(Get(name)));
            return choice?.Label ?? CadDimStyleEditor.Text(Get(name));
        }

        /// <summary>DIMPOST in words: "suffix mm" for "&lt;&gt; mm", "prefix ~ and suffix mm" for "~&lt;&gt; mm", "no prefix or suffix" for none.</summary>
        private static string Affixes(string post)
        {
            int at = post.IndexOf("<>", StringComparison.Ordinal);
            string prefix = (at < 0 ? string.Empty : post.Substring(0, at)).Trim();
            string suffix = (at < 0 ? post : post.Substring(at + 2)).Trim();

            if (prefix.Length == 0)
            {
                return suffix.Length == 0
                    ? CadTexts.Get("ui.dim-style-edit.no-prefix-or-suffix")
                    : CadTexts.Format("ui.dim-style-edit.suffix", suffix);
            }

            return suffix.Length == 0
                ? CadTexts.Format("ui.dim-style-edit.prefix", prefix)
                : CadTexts.Format("ui.dim-style-edit.prefix-and-suffix-2", prefix, suffix);
        }

        private static string UnitName(int unit)
        {
            switch (unit)
            {
                case 1:
                    return CadTexts.Get("ui.dim-style-edit.scientific-2");
                case 3:
                    return CadTexts.Get("ui.dim-style-edit.engineering-2");
                case 4:
                    return CadTexts.Get("ui.dim-style-edit.architectural-2");
                case 5:
                    return CadTexts.Get("ui.dim-style-edit.fractional-2");
                case 6:
                    return CadTexts.Get("ui.dim-style-edit.windows-desktop-2");
                default:
                    return CadTexts.Get("ui.dim-style-edit.decimal-2");
            }
        }

        private static string Pick(string[] words, int index) =>
            index >= 0 && index < words.Length ? words[index] : words[0];

        private static string N(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    }

    /// <summary>A tab's chip of the dialogs of a dimension style: its name, checked while it is shown.</summary>
    public sealed class DimTabViewModel : ObservableObject
    {
        private readonly DimStyleEditViewModel _dialog;

        internal DimTabViewModel(DimStyleEditViewModel dialog, string name)
        {
            _dialog = dialog;
            Name = name;
        }

        /// <summary>Gets the tab's name, as "Symbols and arrows".</summary>
        public string Name { get; }

        /// <summary>Gets or sets whether the tab is shown; set true, it is.</summary>
        public bool IsSelected
        {
            get => _dialog.Tab == Name;
            set
            {
                if (value)
                {
                    _dialog.Tab = Name;
                }
            }
        }

        /// <summary>Gets whether a field of the tab sets the part of the preview under the pointer, so that the chip shows an accent dot.</summary>
        public bool HasLitField { get; private set; }

        internal void Refresh(bool lit)
        {
            HasLitField = lit;
            Raise(nameof(HasLitField));
            Raise(nameof(IsSelected));
        }
    }

    /// <summary>The notices of the dimension style dialogs.</summary>
    internal static class ManagerNotices
    {
        /// <summary>The notice of Override: what OK writes, and into how many dimensions.</summary>
        internal static string Override(int count) =>
            count == 0
                ? CadTexts.Get("ui.dim-style-edit.ok-sets-the-changes-as-overrides")
                : CadTexts.Plural("ui.dim-style-edit.ok-writes-the-changes-as-overrides", count);
    }
}
