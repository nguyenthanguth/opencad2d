using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Input;
using System.Windows.Media;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A style of the list of the Text Style dialog or the Dimension Style Manager: its name, whether it is current, how many
    /// texts or dimensions are drawn in it, and the font of a text style.
    /// </summary>
    public sealed class StyleRowViewModel : ObservableObject
    {
        private readonly Func<int> _countUses;
        private int? _uses;

        internal StyleRowViewModel(
            string name,
            bool isCurrent,
            int uses,
            string detail = null,
            bool isOverrides = false
        )
        {
            Name = name;
            IsCurrent = isCurrent;
            _uses = uses;
            Detail = detail ?? string.Empty;
            IsOverrides = isOverrides;
        }

        internal StyleRowViewModel(
            string name,
            bool isCurrent,
            Func<int> countUses,
            string detail = null,
            bool isOverrides = false
        )
        {
            Name = name;
            IsCurrent = isCurrent;
            _countUses = countUses;
            Detail = detail ?? string.Empty;
            IsOverrides = isOverrides;
        }

        /// <summary>Gets whether the row is the <c>&lt;style overrides&gt;</c> of the Dimension Style Manager, not a style of the drawing.</summary>
        public bool IsOverrides { get; }

        /// <summary>Gets the name.</summary>
        public string Name { get; }

        /// <summary>
        /// Gets whether the row is a child style of the Dimension Style Manager (<c>ISO-25$2</c> of <c>ISO-25</c>), listed
        /// indented beneath its parent.
        /// </summary>
        public bool IsChild => KindName != null;

        /// <summary>Gets what the list shows as the name: <see cref="Name"/>, and for a child style its kind, as Angular.</summary>
        public string Label => KindName ?? Name;

        internal string KindName { get; set; }

        /// <summary>Gets whether the style is current.</summary>
        public bool IsCurrent { get; }

        /// <summary>Gets how many texts (or dimensions) are drawn in the style.</summary>
        public int Uses => _uses ?? (_uses = _countUses != null ? _countUses() : 0).Value;

        /// <summary>Gets what the list shows after the name: the font of a text style, as romans.shx or Arial; empty for a dimension style.</summary>
        public string Detail { get; }

        /// <summary>
        /// Gets the other names of the font where it is a TrueType family this machine has under another name too, after
        /// <see cref="Detail"/> in muted words: "맑은 고딕" for Malgun Gothic; empty for an SHX file and for a family with one name.
        /// </summary>
        public string DetailLocal => FontNameLabels.LocalText(Detail);

        /// <summary>
        /// Gets the font in full for the row's tooltip, where the row trims it: "Malgun Gothic  맑은 고딕", or the font alone;
        /// null for a row with none (a dimension style).
        /// </summary>
        public string DetailAll =>
            Detail.Length == 0 ? null
            : DetailLocal.Length == 0 ? Detail
            : Detail + FontNameLabels.Gap + DetailLocal;

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// A font of the Font Name list: its name as AutoCAD lists it (romans.shx, Arial), whether it is TrueType, which its icon
    /// shows, and whether this machine has it: a style may name a font nobody installed here, which the list shows as the
    /// style stored it, marked "(not installed)" for a TrueType family and "(not found)" for an SHX file. A TrueType family
    /// that has names in other languages shows them after its English name (<see cref="LocalNames"/>), and a name typed in
    /// the box finds it by any of them; the name the entry stands for, which a style stores, is the English one.
    /// </summary>
    public sealed class FontItemViewModel
    {
        private IReadOnlyList<string> _localNames;

        internal FontItemViewModel(
            string name,
            bool isTrueType,
            bool isInstalled = true,
            IReadOnlyList<string> localNames = null
        )
        {
            Name = name;
            IsTrueType = isTrueType;
            IsInstalled = isInstalled;
            _localNames = localNames == null ? null : FontNameLabels.Others(name, localNames);
        }

        /// <summary>Gets the name: an SHX file with its extension, a TrueType family by its English name.</summary>
        public string Name { get; }

        /// <summary>Gets whether the font is TrueType (the TT icon), not an SHX file (the compass icon).</summary>
        public bool IsTrueType { get; }

        /// <summary>Gets whether this machine has the font: a family the system lists, an SHX file of a font folder.</summary>
        public bool IsInstalled { get; }

        /// <summary>
        /// Gets the other names of a TrueType family, in the order of their languages: DotumChe has 돋움체, Malgun Gothic
        /// 맑은 고딕, Arial none; none for an SHX file and for a family this machine lacks. Read from the name table of the
        /// font the first time it is asked, so the list costs nothing for an entry nobody draws.
        /// </summary>
        public IReadOnlyList<string> LocalNames =>
            _localNames ?? (_localNames = IsTrueType ? FontNameLabels.OthersOf(Name) : Array.Empty<string>());

        /// <summary>Gets <see cref="LocalNames"/> in one line, the box's muted words after the name: "돋움체"; empty for none.</summary>
        public string LocalText => string.Join(FontNameLabels.Gap, LocalNames);

        /// <summary>
        /// Gets every name for the tooltip, "DotumChe  돋움체"; null for a font with one name, which has no tooltip but its
        /// own name.
        /// </summary>
        public string AllNames => LocalNames.Count == 0 ? null : FontNameLabels.Label(Name, LocalNames);

        /// <summary>
        /// Gets whether what was typed starts the name or one of the other names, letters of either case the same: "dot" and
        /// "돋" both find DotumChe.
        /// </summary>
        /// <param name="typed">What was typed.</param>
        /// <returns>Whether it starts a name; false for nothing typed.</returns>
        public bool Matches(string typed) => FontNameLabels.Matches(Name, LocalNames, typed);

        /// <summary>Gets the words after the name where the font is not here: "(not installed)", "(not found)"; empty where it is.</summary>
        public string Hint =>
            IsInstalled ? string.Empty
            : IsTrueType ? CadTexts.Get("ui.text-style.not-installed")
            : CadTexts.Get("ui.text-style.not-found");

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// AutoCAD's Text Style dialog (STYLE, ST): the styles of the drawing (all, or those in use), a preview of the one
    /// selected, Set Current, New, Delete and Rename, its font (the presenter's own OpenCAD2D ISO, the SHX files of the
    /// font folders and the TrueType families of the machine, a font style for TrueType, a big font for SHX), its height, and
    /// the effects upside down, backwards, vertical, width factor and oblique angle. Apply writes the style, one undo step, every text written in it drawn again;
    /// a change not applied is asked about before another style is shown or the dialog closes, as AutoCAD asks.
    /// </summary>
    public sealed class TextStyleViewModel : ObservableObject
    {
        /// <summary>The filter of every style.</summary>
        public static readonly string AllStyles = CadTexts.Get("ui.text-style.all-styles");

        /// <summary>The filter of the styles texts are written in.</summary>
        public static readonly string StylesInUse = CadTexts.Get("ui.text-style.styles-in-use");

        /// <summary>
        /// The name the Font Name list gives the presenter's own font, first in the list: OpenCAD2D ISO (built-in). A
        /// style given it names the file opencad2d.shx (<see cref="CadFonts.BuiltInName"/>).
        /// </summary>
        public static readonly string BuiltInFont = CadTexts.Format("ui.text-style.built-in", CadFonts.BuiltInTitle);

        private static readonly string[] Styles4 =
        {
            CadTexts.Get("ui.text-style.regular"),
            CadTexts.Get("ui.text-style.bold"),
            CadTexts.Get("ui.text-style.italic"),
            CadTexts.Get("ui.text-style.bold-italic"),
        };

        private readonly CadDocument _document;
        private readonly List<KeyValuePair<string, bool>> _shxFiles;
        private string _filter = AllStyles;
        private StyleRowViewModel _selected;
        private readonly List<FontItemViewModel> _installed;
        private readonly List<FontItemViewModel> _installedBig;
        private readonly ObservableCollection<FontItemViewModel> _fontList;
        private readonly ObservableCollection<FontItemViewModel> _bigList;
        private FontItemViewModel _extraFont;
        private FontItemViewModel _extraBig;
        private string _fontName;
        private bool _trueType;
        private FontItemViewModel _selectedFont;
        private string _fontStyle = CadTexts.Get("ui.text-style.regular");
        private bool _useBigFont;
        private string _bigFont;
        private FontItemViewModel _selectedBigFont;
        private string _height;
        private string _widthFactor;
        private string _obliqueAngle;
        private bool _upsideDown;
        private bool _backwards;
        private bool _annotative;
        private bool _vertical;
        private bool _isDirty;
        private bool _loading;
        private string _notice = string.Empty;
        private ImageSource _preview;
        private CadTextStyleSettings _saved;

        /// <summary>Makes the dialog's view model over a document, the selected style the current one.</summary>
        /// <param name="document">The document.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public TextStyleViewModel(CadDocument document)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            // The folders a font is looked for in: Folder preference, then the Fonts folder beside the dll; not the drawing's own.
            _shxFiles = ShxFiles(document.Fonts.FontFolders);
            var fonts = new List<FontItemViewModel>();
            fonts.AddRange(
                _shxFiles
                    .Where(f => !f.Value && !CadFonts.IsBuiltIn(f.Key))
                    .Select(f => new FontItemViewModel(f.Key, false))
            );
            fonts.AddRange(CadTrueTypeFonts.Families.Select(f => new FontItemViewModel(f, true)));
            fonts.Add(new FontItemViewModel(BuiltInFont, false));
            _installed = Ordered(fonts);
            _fontList = new ObservableCollection<FontItemViewModel>(_installed);
            BigFonts = _shxFiles.Where(f => f.Value).Select(f => f.Key).ToList();
            _installedBig = BigFonts.Select(f => new FontItemViewModel(f, false)).ToList();
            _bigList = new ObservableCollection<FontItemViewModel>(_installedBig);
            SetCurrentCommand = new DelegateCommand(_ => SetCurrent());
            NewCommand = new DelegateCommand(_ =>
                New(AskName?.Invoke(CadTexts.Get("ui.text-style.new-text-style"), NextName()))
            );
            DeleteCommand = new DelegateCommand(_ => Delete());
            RenameCommand = new DelegateCommand(_ =>
                Rename(AskName?.Invoke(CadTexts.Get("ui.text-style.rename-text-style"), _selected?.Name))
            );
            ApplyCommand = new DelegateCommand(_ => Apply(), _ => IsDirty);
            CancelCommand = new DelegateCommand(_ => CloseRequested?.Invoke(this, false));
            CloseCommand = new DelegateCommand(_ => Close());
            Reload(CadTextStyleEditor.Current(document.Database));
        }

        /// <summary>Raised when the dialog is to close.</summary>
        public event EventHandler<bool> CloseRequested;

        /// <summary>Gets or sets what asks for a name (the title, the name offered), as New and Rename do; the name, or null for Cancel. Set by the window.</summary>
        public Func<string, string, string> AskName { get; set; }

        /// <summary>Gets or sets what asks whether to save a change not applied: true Yes, false No, null Cancel. Set by the window; with none, the change is dropped.</summary>
        public Func<string, bool?> AskSave { get; set; }

        /// <summary>Gets the filters of the list, as AutoCAD's: All styles, Styles in use.</summary>
        public IReadOnlyList<string> Filters { get; } = new[] { AllStyles, StylesInUse };

        /// <summary>Gets or sets the filter of the list.</summary>
        public string Filter
        {
            get => _filter;
            set
            {
                if (!Filters.Contains(value) || value == _filter)
                {
                    return;
                }

                if (!Settle())
                {
                    Raise(nameof(Filter));
                    return;
                }

                if (Set(ref _filter, value))
                {
                    Reload(_selected?.Name);
                }
            }
        }

        /// <summary>Gets the styles listed.</summary>
        public ObservableCollection<StyleRowViewModel> Styles { get; } = new ObservableCollection<StyleRowViewModel>();

        /// <summary>Gets the line over the list: the current text style.</summary>
        public string CurrentStyleText =>
            CadTexts.Format("ui.text-style.current-text-style", CadTextStyleEditor.Current(_document.Database));

        /// <summary>
        /// Gets or sets the style shown. Set with a change not applied, <see cref="AskSave"/> is asked first: Yes applies it, No
        /// drops it, Cancel keeps the style shown.
        /// </summary>
        public StyleRowViewModel SelectedStyle
        {
            get => _selected;
            set
            {
                if (value == null || value == _selected || !Settle())
                {
                    Raise(nameof(SelectedStyle));
                    return;
                }

                _selected = value;
                Raise(nameof(SelectedStyle));
                Raise(nameof(PreviewTitle));
                Load();
            }
        }

        /// <summary>
        /// Gets the fonts: the presenter's own first (<see cref="BuiltInFont"/>), then the SHX files of the font folders and the
        /// TrueType families, in the order of their names; a file opencad2d.shx of a folder is passed over for the presenter's own.
        /// Where the style shown names a font this machine lacks, the font is listed too, as the style stores it and marked
        /// (<see cref="FontItemViewModel.IsInstalled"/>), so that the box always shows the style's own font.
        /// </summary>
        public IReadOnlyList<FontItemViewModel> FontNames => _fontList;

        /// <summary>
        /// Gets or sets the font by its name, as the style stores it or the list names it; a name the list lacks is added to it,
        /// marked as not installed. A null is passed over.
        /// </summary>
        public string FontName
        {
            get => _fontName;
            set
            {
                if (value != null && Set(ref _fontName, value))
                {
                    FontItemViewModel item = Find(FontNames, value, null);
                    bool trueType = item?.IsTrueType ?? IsFontFile(value);

                    if (item == null)
                    {
                        item = new FontItemViewModel(value, trueType, IsHere(value, trueType));
                        ListExtra(_fontList, _installed, ref _extraFont, item);
                    }

                    Chosen(item);
                }
            }
        }

        /// <summary>
        /// Gets or sets the font the box has selected. It is the style's own entry as stored, or, where the style names a family
        /// by a name this machine knows another way (a localized name as 돋움체 for DotumChe), the installed entry; showing it
        /// changes nothing. Picking another entry is an edit. A null, which a list drawn again hands back, is passed over.
        /// </summary>
        public FontItemViewModel SelectedFont
        {
            get => _selectedFont;
            set
            {
                if (value == null || ReferenceEquals(value, _selectedFont))
                {
                    Raise(nameof(SelectedFont));
                    return;
                }

                _fontName = value.Name;
                Raise(nameof(FontName));
                Chosen(value);
            }
        }

        /// <summary>Gets whether the font is TrueType: Font Style is offered, Use Big Font and Vertical are not.</summary>
        public bool IsTrueType => _trueType;

        /// <summary>The font of the entry is the one shown: what follows from its kind, and a change noted.</summary>
        private void Chosen(FontItemViewModel item)
        {
            _selectedFont = item;
            _trueType = item.IsTrueType;
            Raise(nameof(SelectedFont));
            Raise(nameof(IsTrueType));
            Raise(nameof(IsVerticalEnabled));
            Raise(nameof(VerticalText));

            if (_trueType)
            {
                _useBigFont = false;
                _vertical = false;
                Raise(nameof(UseBigFont));
                Raise(nameof(Vertical));
            }

            Changed();
        }

        /// <summary>Gets the font styles of a TrueType font: Regular, Bold, Italic, Bold Italic.</summary>
        public IReadOnlyList<string> FontStyles => Styles4;

        /// <summary>Gets or sets the font style of a TrueType font.</summary>
        public string FontStyle
        {
            get => _fontStyle;
            set
            {
                if (Styles4.Contains(value) && Set(ref _fontStyle, value))
                {
                    Changed();
                }
            }
        }

        /// <summary>Gets or sets whether an SHX font uses a big font.</summary>
        public bool UseBigFont
        {
            get => _useBigFont;
            set
            {
                if (Set(ref _useBigFont, value && !IsTrueType))
                {
                    // Ticked with none chosen, the first big font of the folders is offered, as AutoCAD's list opens on one.
                    if (_useBigFont && string.IsNullOrEmpty(_bigFont) && !_loading)
                    {
                        _bigFont = BigFonts.FirstOrDefault();
                        _selectedBigFont = _bigFont == null ? null : Find(BigFontItems, _bigFont, false);
                        Raise(nameof(BigFont));
                        Raise(nameof(SelectedBigFont));
                    }

                    Changed();
                }
            }
        }

        /// <summary>Gets the big fonts of the font folders.</summary>
        public IReadOnlyList<string> BigFonts { get; }

        /// <summary>
        /// Gets the big fonts the box lists: those of <see cref="BigFonts"/>, and the style's own big font where no folder has it,
        /// as the style stores it and marked "(not found)".
        /// </summary>
        public IReadOnlyList<FontItemViewModel> BigFontItems => _bigList;

        /// <summary>Gets or sets the big font by its file name, as the style stores it; a name the folders lack is listed, marked as not found.</summary>
        public string BigFont
        {
            get => _bigFont;
            set
            {
                if (Set(ref _bigFont, value))
                {
                    ShowBigFont(value);
                    Changed();
                }
            }
        }

        /// <summary>
        /// Gets or sets the big font the box has selected. Picking another entry is an edit; a null, which a list drawn again hands
        /// back, is passed over.
        /// </summary>
        public FontItemViewModel SelectedBigFont
        {
            get => _selectedBigFont;
            set
            {
                if (value == null || ReferenceEquals(value, _selectedBigFont))
                {
                    Raise(nameof(SelectedBigFont));
                    return;
                }

                _selectedBigFont = value;
                _bigFont = value.Name;
                Raise(nameof(SelectedBigFont));
                Raise(nameof(BigFont));
                Changed();
            }
        }

        /// <summary>Gets or sets the height, as typed: 0 lets each text be given its own, as TEXT then asks.</summary>
        public string Height
        {
            get => _height;
            set
            {
                if (Set(ref _height, value ?? string.Empty))
                {
                    Changed();
                }
            }
        }

        /// <summary>Gets or sets the width factor, as typed.</summary>
        public string WidthFactor
        {
            get => _widthFactor;
            set
            {
                if (Set(ref _widthFactor, value ?? string.Empty))
                {
                    Changed();
                }
            }
        }

        /// <summary>Gets or sets the oblique angle in degrees, as typed.</summary>
        public string ObliqueAngle
        {
            get => _obliqueAngle;
            set
            {
                if (Set(ref _obliqueAngle, value ?? string.Empty))
                {
                    Changed();
                }
            }
        }

        /// <summary>Gets or sets Upside down.</summary>
        public bool UpsideDown
        {
            get => _upsideDown;
            set
            {
                if (Set(ref _upsideDown, value))
                {
                    Changed();
                }
            }
        }

        /// <summary>Gets or sets Annotative: texts made in the style are annotative, drawn at the height their paper gives them.</summary>
        public bool Annotative
        {
            get => _annotative;
            set
            {
                if (Set(ref _annotative, value))
                {
                    Changed();
                }
            }
        }

        /// <summary>Gets whether Annotative can be changed: the drawing is of AutoCAD 2007 or later.</summary>
        public bool IsAnnotativeEnabled => CadTextStyleEditor.CanBeAnnotative(_document.Database);

        /// <summary>Gets or sets Backwards.</summary>
        public bool Backwards
        {
            get => _backwards;
            set
            {
                if (Set(ref _backwards, value))
                {
                    Changed();
                }
            }
        }

        /// <summary>Gets or sets Vertical, which only an SHX font takes.</summary>
        public bool Vertical
        {
            get => _vertical;
            set
            {
                if (Set(ref _vertical, value && IsVerticalEnabled))
                {
                    Changed();
                }
            }
        }

        /// <summary>Gets whether Vertical is offered: for an SHX font, not for TrueType, as AutoCAD greys it.</summary>
        public bool IsVerticalEnabled => !IsTrueType;

        /// <summary>Gets whether a change is not applied yet: Apply is enabled.</summary>
        public bool IsDirty
        {
            get => _isDirty;
            private set
            {
                if (Set(ref _isDirty, value))
                {
                    ((DelegateCommand)ApplyCommand).RaiseCanExecuteChanged();
                    RaiseNotice();
                }
            }
        }

        /// <summary>
        /// Gets the notice under the settings: why an edit was refused; else, with a change not applied, "Unsaved changes to
        /// ROMANS. Apply redraws the 124 texts that use it, as one undo step."; else empty, the notice hidden.
        /// </summary>
        public string Notice
        {
            get
            {
                if (_notice.Length > 0 || !_isDirty || _selected == null)
                {
                    return _notice;
                }

                return CadTexts.Plural(
                    "ui.text-style.unsaved-changes-to-apply-redraws-the",
                    _selected.Uses,
                    _selected.Name
                );
            }
            private set
            {
                _notice = value ?? string.Empty;
                RaiseNotice();
            }
        }

        /// <summary>Gets whether there is a notice to show.</summary>
        public bool HasNotice => Notice.Length > 0;

        /// <summary>Gets whether the notice is a warning, its dot the warning's: a change not applied, or an edit refused.</summary>
        public bool IsNoticeWarning => HasNotice;

        /// <summary>Gets the title: "Text style · plan-level2.dxf".</summary>
        public string Title => CadTexts.Format("ui.text-style.title.text-style", _document.Title);

        /// <summary>Gets the title over the preview: "Preview · ROMANS".</summary>
        public string PreviewTitle => CadTexts.Format("ui.text-style.title.preview", _selected?.Name);

        /// <summary>Gets the line at the foot: "Current style: Standard · 6 styles".</summary>
        public string Footer =>
            CadTexts.Plural(
                "ui.text-style.current-style-styles",
                Styles.Count,
                CadTextStyleEditor.Current(_document.Database)
            );

        /// <summary>Gets what the Font style box shows for an SHX font, which takes none: "Regular · not for SHX fonts".</summary>
        public string FontStyleUnused => CadTexts.Get("ui.text-style.regular-not-for-shx-fonts");

        /// <summary>Gets the words of the Vertical box: "Vertical", or "Vertical (not for this font)" where the font takes none.</summary>
        public string VerticalText =>
            IsVerticalEnabled
                ? CadTexts.Get("ui.text-style.vertical")
                : CadTexts.Get("ui.text-style.vertical-not-for-this-font");

        private void RaiseNotice()
        {
            Raise(nameof(Notice));
            Raise(nameof(HasNotice));
            Raise(nameof(IsNoticeWarning));
        }

        /// <summary>Gets the preview: "AaBbCcD 123" in the settings shown, drawn as the canvas draws it.</summary>
        public ImageSource Preview =>
            _preview
            ?? (
                _preview = Read(out CadTextStyleSettings settings, out _)
                    ? CadStylePreview.Text(settings, _document.Fonts, 516, 92, _document.FontFolder)
                    : null
            );

        /// <summary>Gets the command of Set Current.</summary>
        public ICommand SetCurrentCommand { get; }

        /// <summary>Gets the command of New...: a name asked, style1 offered.</summary>
        public ICommand NewCommand { get; }

        /// <summary>Gets the command of Delete.</summary>
        public ICommand DeleteCommand { get; }

        /// <summary>Gets the command of Rename.</summary>
        public ICommand RenameCommand { get; }

        /// <summary>Gets the command of Apply, enabled by a change.</summary>
        public ICommand ApplyCommand { get; }

        /// <summary>Gets the command of Cancel: the change not applied dropped, the dialog closed.</summary>
        public ICommand CancelCommand { get; }

        /// <summary>Gets the command of Close: a change not applied asked about first.</summary>
        public ICommand CloseCommand { get; }

        /// <summary>Makes the style shown current; a change not applied is asked about first.</summary>
        /// <returns>Whether it was made current.</returns>
        public bool SetCurrent()
        {
            if (_selected == null || !Settle())
            {
                return false;
            }

            return Report(
                _document.TellingVariables(() => CadTextStyleEditor.SetCurrent(_document, _selected.Name)),
                _selected.Name
            );
        }

        /// <summary>Adds a style of a name, a copy of the one shown, and shows it, as New... does.</summary>
        /// <param name="name">The name; null does nothing, as Cancel of the name asked.</param>
        /// <returns>Whether it was added.</returns>
        public bool New(string name)
        {
            if (name == null || !Settle())
            {
                return false;
            }

            return Report(CadTextStyleEditor.Add(_document, name, _selected?.Name), name.Trim());
        }

        /// <summary>Deletes the style shown; refused for Standard, the current style and a style in use, the reason in <see cref="Notice"/>.</summary>
        /// <returns>Whether it was deleted.</returns>
        public bool Delete()
        {
            if (_selected == null)
            {
                return false;
            }

            return Report(
                CadTextStyleEditor.Delete(_document, _selected.Name),
                CadTextStyleEditor.Current(_document.Database)
            );
        }

        /// <summary>Renames the style shown.</summary>
        /// <param name="name">The new name; null does nothing.</param>
        /// <returns>Whether it was renamed.</returns>
        public bool Rename(string name)
        {
            if (_selected == null || name == null || !Settle())
            {
                return false;
            }

            return Report(
                _document.TellingVariables(() => CadTextStyleEditor.Rename(_document, _selected.Name, name)),
                name.Trim()
            );
        }

        /// <summary>Writes the settings shown into the style, one undo step; a value that does not read, or one AutoCAD does not take, is said in <see cref="Notice"/>.</summary>
        /// <returns>Whether they were written.</returns>
        public bool Apply()
        {
            if (_selected == null)
            {
                return false;
            }

            if (!Read(out CadTextStyleSettings settings, out string why))
            {
                Notice = why;
                return false;
            }

            return Report(CadTextStyleEditor.Apply(_document, _selected.Name, settings), _selected.Name);
        }

        /// <summary>Closes the dialog: a change not applied is asked about first, as AutoCAD asks.</summary>
        /// <returns>Whether it closed.</returns>
        public bool Close()
        {
            if (!Settle())
            {
                return false;
            }

            CloseRequested?.Invoke(this, true);
            return true;
        }

        /// <summary>
        /// Settles a change not applied before the dialog moves on: asked, Yes applies it, No drops it, Cancel stops; nothing
        /// asked where there is none, and with no one to ask the change is dropped.
        /// </summary>
        private bool Settle()
        {
            if (!_isDirty)
            {
                return true;
            }

            bool? answer = AskSave == null ? false : AskSave(CadQuestionTexts.TextStyleModified);

            if (answer == null)
            {
                return false;
            }

            if (answer == true)
            {
                return Apply();
            }

            IsDirty = false;
            return true;
        }

        /// <summary>Shows what an edit came to: the list read again on the style named, or the reason in <see cref="Notice"/>.</summary>
        private bool Report(CadEditResult result, string show)
        {
            if (!result.Succeeded)
            {
                Notice = result.Message;
                return false;
            }

            Notice = string.Empty;
            Reload(show);
            return true;
        }

        /// <summary>Reads the list again, as the filter has it, and shows a style of it: the one named where listed, else the first.</summary>
        private void Reload(string show)
        {
            Styles.Clear();
            string current = CadTextStyleEditor.Current(_document.Database);

            foreach (DxfTextStyleTableRecord style in CadTextStyleEditor.Styles(_document.Database))
            {
                string styleName = style.Name;
                bool isCurrent = string.Equals(styleName, current, StringComparison.OrdinalIgnoreCase);

                if (_filter == AllStyles || isCurrent || CadTextStyleEditor.IsUsed(_document.Database, styleName))
                {
                    Styles.Add(
                        new StyleRowViewModel(
                            styleName,
                            isCurrent,
                            () => CadTextStyleEditor.CountUses(_document.Database, styleName),
                            FontOf(CadTextStyleSettings.Of(style))
                        )
                    );
                }
            }

            _selected = Styles.FirstOrDefault(s => string.Equals(s.Name, show, StringComparison.OrdinalIgnoreCase))
                ?? Styles.FirstOrDefault();
            Raise(nameof(SelectedStyle));
            Raise(nameof(CurrentStyleText));
            Raise(nameof(PreviewTitle));
            Raise(nameof(Footer));
            Load();
        }

        /// <summary>Shows the settings of the selected style as it is in the drawing, nothing changed.</summary>
        private void Load()
        {
            DxfTextStyleTableRecord style =
                _selected == null ? null : _document.Database.TextStyleTable[_selected.Name];
            CadTextStyleSettings settings = style == null ? new CadTextStyleSettings() : CadTextStyleSettings.Of(style);
            _saved = settings;
            _loading = true;
            ShowFont(settings);
            FontStyle = settings.Font.Bold
                ? (
                    settings.Font.Italic
                        ? CadTexts.Get("ui.text-style.bold-italic")
                        : CadTexts.Get("ui.text-style.bold")
                )
                : (settings.Font.Italic ? CadTexts.Get("ui.text-style.italic") : CadTexts.Get("ui.text-style.regular"));
            BigFont = settings.BigFontFileName.Length > 0 ? settings.BigFontFileName : null;
            UseBigFont = settings.BigFontFileName.Length > 0;
            Height = Number(settings.Height);
            WidthFactor = Number(settings.WidthFactor);
            ObliqueAngle = Number(settings.ObliqueAngle * 180.0 / Math.PI);
            UpsideDown = settings.UpsideDown;
            Backwards = settings.Backwards;
            Annotative = settings.Annotative;
            Raise(nameof(IsAnnotativeEnabled));
            Vertical = settings.Vertical;
            _loading = false;
            IsDirty = false;
            Changed();
        }

        /// <summary>
        /// Shows the font of a style as it stores it: its entry of the list; else the installed family the system matches the
        /// stored name to (a localized name, 돋움체 for DotumChe), the stored name kept; else an entry of the name as stored, marked
        /// as not installed, beside the installed ones. Nothing is written and no change noted.
        /// </summary>
        private void ShowFont(CadTextStyleSettings settings)
        {
            string name = FontOf(settings);
            bool trueType =
                settings.Font.TypeFace.Length > 0
                || IsFontFile(settings.FileName)
                || IsFontFile(name)
                || IsBareFamily(name);
            FontItemViewModel item = Find(_installed, name, trueType) ?? (trueType ? Alias(name) : null);
            FontItemViewModel extra = null;

            if (item == null)
            {
                item = extra = new FontItemViewModel(name, trueType, IsHere(name, trueType));
            }

            ListExtra(_fontList, _installed, ref _extraFont, extra);
            _fontName = name;
            _trueType = trueType;
            _selectedFont = item;
            Raise(nameof(FontName));
            Raise(nameof(SelectedFont));
            Raise(nameof(IsTrueType));
            Raise(nameof(IsVerticalEnabled));
            Raise(nameof(VerticalText));
        }

        /// <summary>Shows a big font as its entry of the list, or as an entry marked not found beside those of the folders, nothing changed.</summary>
        private void ShowBigFont(string name)
        {
            FontItemViewModel item = name == null ? null : Find(_installedBig, name, false);
            FontItemViewModel extra = null;

            if (name != null && item == null)
            {
                item = extra = new FontItemViewModel(name, false, IsHere(name, false));
            }

            ListExtra(_bigList, _installedBig, ref _extraBig, extra);
            _selectedBigFont = item;
            Raise(nameof(SelectedBigFont));
        }

        /// <summary>
        /// Lists the font of the style shown beside the installed ones where this machine has none of its name, in its place by
        /// name, the one listed for the style before dropped. The list is changed in place, not replaced: a box whose list is
        /// replaced loses the entry it had selected and, handed it again, keeps no index for it.
        /// </summary>
        private static void ListExtra(
            ObservableCollection<FontItemViewModel> list,
            List<FontItemViewModel> installed,
            ref FontItemViewModel kept,
            FontItemViewModel extra
        )
        {
            if (ReferenceEquals(kept, extra))
            {
                return;
            }

            if (kept != null)
            {
                list.Remove(kept);
            }

            kept = extra;

            if (extra != null)
            {
                list.Insert(Ordered(installed.Concat(new[] { extra })).IndexOf(extra), extra);
            }
        }

        /// <summary>The entry of a name, of a kind where asked (the SHX file before the TrueType family of one name); null for none.</summary>
        private static FontItemViewModel Find(IEnumerable<FontItemViewModel> list, string name, bool? trueType) =>
            list.FirstOrDefault(f =>
                string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)
                && (trueType == null || f.IsTrueType == trueType)
            );

        /// <summary>The installed family the system matches a name to where the name is not its own (a localized name); null for none.</summary>
        private FontItemViewModel Alias(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || CadTrueTypeFonts.IsFontFileName(name))
            {
                return null;
            }

            string family = SkiaCanvasRenderer.MatchedFamily(name);
            return family == null ? null : Find(_installed, family, true);
        }

        /// <summary>
        /// Gets whether this machine has a font a style names though the list does not carry it: an SHX or TrueType file the font
        /// folders or Windows find, a family any of whose names the system matches, a family a font file of the folders holds.
        /// </summary>
        private bool IsHere(string name, bool trueType)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            string path = _document.Fonts.Locate(name, _document.FontFolder);

            // With a replacement font, a TrueType file named by its file is drawn only where Windows has installed it, not from
            // beside the drawing; with none (FONTALT ".") it is drawn from the file.
            if (
                path != null
                && (!IsFontFile(name) || _document.Fonts.Replacement.Length == 0 || CadFonts.IsInstalled(path))
            )
            {
                return true;
            }

            string bare = CadTrueTypeFonts.IsFontFileName(name)
                ? CadTrueTypeFonts.SafeFileNameWithoutExtension(name)
                : name;
            return trueType
                && (
                    SkiaCanvasRenderer.MatchedFamily(bare) != null
                    || CadFontFiles.Find(_document.Fonts.FoldersFor(_document.FontFolder), bare) != null
                );
        }

        /// <summary>Gets whether a name is a TrueType font's file: one that ends in .ttf, .ttc or .otf.</summary>
        private static bool IsFontFile(string name) => CadTrueTypeFonts.IsTrueTypePath(name);

        /// <summary>A setting changed: Apply enabled where it differs from the style's, the preview drawn again.</summary>
        private void Changed()
        {
            if (_loading)
            {
                return;
            }

            IsDirty = !Read(out CadTextStyleSettings settings, out _) || !settings.SameAs(_saved);
            _preview = null;
            Raise(nameof(Preview));
        }

        /// <summary>The settings shown, as a style is written: false, with the reason, where a number does not read.</summary>
        private bool Read(out CadTextStyleSettings settings, out string why)
        {
            settings = new CadTextStyleSettings();
            why = null;

            if (!TryNumber(_height, out double height) || height < 0.0)
            {
                why = CadTexts.Get("ui.text-style.height-must-be-a-number-of");
                return false;
            }

            // From 0.01 to 100, as AutoCAD takes it; the width the style has already is not refused for being outside it.
            bool ownWidth = _saved != null && _widthFactor.Trim() == Number(_saved.WidthFactor);

            if (
                !TryNumber(_widthFactor, out double width)
                || !(width > 0.0)
                || (!ownWidth && (width < 0.01 || width > 100.0))
            )
            {
                why = CadTexts.Get("ui.text-style.invalid-width-factor-please-enter-a");
                return false;
            }

            if (!TryNumber(_obliqueAngle, out double oblique) || Math.Abs(oblique) > 85.0)
            {
                why = CadTexts.Get("ui.text-style.oblique-angle-must-be-from-85");
                return false;
            }

            // A number shown as the box rounds it (four places) is the style's own number where the style has it so, not the rounded one.
            settings.Height = _saved != null && _height.Trim() == Number(_saved.Height) ? _saved.Height : height;
            settings.WidthFactor =
                _saved != null && _widthFactor.Trim() == Number(_saved.WidthFactor) ? _saved.WidthFactor : width;
            settings.ObliqueAngle =
                _saved != null && _obliqueAngle.Trim() == Number(_saved.ObliqueAngle * 180.0 / Math.PI)
                    ? _saved.ObliqueAngle
                    : oblique * Math.PI / 180.0;
            settings.UpsideDown = _upsideDown;
            settings.Backwards = _backwards;
            settings.Annotative = _annotative;

            // The dialog has no box for Match orientation to layout: the style's own is written back.
            settings.MatchOrientation = _saved != null && _saved.MatchOrientation;

            string was = _saved == null ? null : FontOf(_saved);
            bool unchanged = _saved != null && string.Equals(was, _fontName, StringComparison.OrdinalIgnoreCase);

            if (IsTrueType)
            {
                string family = CadTrueTypeFonts.IsFontFileName(_fontName)
                    ? CadTrueTypeFonts.FamilyOf(_fontName) ?? CadTrueTypeFonts.SafeFileNameWithoutExtension(_fontName)
                    : _fontName;
                bool bold = _fontStyle.StartsWith("Bold", StringComparison.Ordinal);
                bool italic = _fontStyle.EndsWith("Italic", StringComparison.Ordinal);

                if (unchanged && bold == _saved.Font.Bold && italic == _saved.Font.Italic)
                {
                    // The font as the style stores it, whether or not this machine has it, or the file spells it.
                    settings.FileName = _saved.FileName;
                    settings.BigFontFileName = _saved.BigFontFileName;
                    settings.Font = _saved.Font;
                    settings.Vertical = _saved.Vertical;
                    return true;
                }

                DxfFontDescriptor font = _saved?.Font ?? default;
                bool same = string.Equals(font.TypeFace, family, StringComparison.OrdinalIgnoreCase);
                settings.FileName =
                    same && _saved.FileName.Length > 0 ? _saved.FileName : CadTrueTypeFonts.FileOf(family);
                settings.Font = new DxfFontDescriptor(
                    family ?? string.Empty,
                    bold,
                    italic,
                    same ? font.CharacterSet : 0,
                    same ? font.PitchAndFamily : 34
                );
            }
            else
            {
                settings.FileName = _fontName == BuiltInFont ? CadFonts.BuiltInName + ".shx" : _fontName ?? "txt";

                // The file the style had, as it spelled it (txt, not txt.shx), where the font is the same.
                if (unchanged)
                {
                    settings.FileName = _saved.FileName;
                    settings.Font = _saved.Font;
                }

                settings.BigFontFileName = _useBigFont ? _bigFont ?? string.Empty : string.Empty;
                settings.Vertical = _vertical;
            }

            return true;
        }

        /// <summary>The fonts in the list's order: the presenter's own first, then by name, an SHX file before a TrueType family of the same name.</summary>
        private static List<FontItemViewModel> Ordered(IEnumerable<FontItemViewModel> fonts) =>
            fonts
                .OrderBy(f => f.Name == BuiltInFont ? 0 : 1)
                .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.IsTrueType)
                .ToList();

        /// <summary>The font of a style as the list names it: its TrueType family, the presenter's own font by its name in the list, else its SHX file with .shx.</summary>
        private string FontOf(CadTextStyleSettings settings)
        {
            if (settings.Font.TypeFace.Length > 0)
            {
                return settings.Font.TypeFace;
            }

            string file = settings.FileName ?? string.Empty;

            if (CadFonts.IsBuiltIn(file))
            {
                return BuiltInFont;
            }
            string extension = CadTrueTypeFonts.SafeExtension(file);

            if (CadTrueTypeFonts.IsTrueTypeExtension(extension))
            {
                return CadTrueTypeFonts.FamilyOf(file) ?? file;
            }

            return extension.Length == 0 && !IsBareFamily(file) ? file + ".shx" : file;
        }

        /// <summary>
        /// A font written with no extension that is a TrueType family, installed or of a font file in the folders, as the drawing
        /// is drawn: Tahoma, not txt.
        /// </summary>
        private bool IsBareFamily(string file) =>
            _document.Fonts.Locate(file + ".shx", _document.FontFolder) == null
            && (
                _document.Fonts.IsFamilyName(file)
                || !CadCommands.IsKnownAutoCadShx(file)
                    && CadFontFiles.Find(_document.Fonts.FoldersFor(_document.FontFolder), file) != null
            );

        /// <summary>The name New offers: style1, else the first styleN the drawing has not.</summary>
        private string NextName()
        {
            for (int i = 1; ; i++)
            {
                string name = "style" + i.ToString(CultureInfo.InvariantCulture);

                if (!_document.Database.TextStyleTable.Has(name))
                {
                    return name;
                }
            }
        }

        /// <summary>
        /// The SHX files of the font folders, each its name and whether it is a big font (its first line "AutoCAD-86 bigfont"),
        /// the first folder's where two have one name, in the order of their names. A file's head is read once for the process,
        /// again where its size or time written has changed, so that the list costs a listing of each folder from the second
        /// time on, and none of the reading where <see cref="FontListWarmUp"/> has been before.
        /// </summary>
        internal static List<KeyValuePair<string, bool>> ShxFiles(IEnumerable<string> folders)
        {
            var found = new SortedDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            foreach (
                string folder in folders.Where(f =>
                    !string.IsNullOrEmpty(f) && CadShareProbe.Shared.Answers(f) && Directory.Exists(f)
                )
            )
            {
                try
                {
                    foreach (
                        FileInfo file in new DirectoryInfo(folder)
                            .GetFiles("*.shx")
                            .OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase)
                    )
                    {
                        if (!found.ContainsKey(file.Name))
                        {
                            found[file.Name] = IsBigFont(file);
                        }
                    }
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    GeometryHelperLog.Warn(
                        "TextStyleViewModel: the font folder " + folder + " could not be listed.",
                        exception
                    );
                }
            }

            return found.ToList();
        }

        /// <summary>What was read of an SHX file, and of which file: its size and time written, to know it again.</summary>
        private sealed class BigFontKnown
        {
            internal long Length;
            internal DateTime Written;
            internal bool IsBig;
        }

        private static readonly Dictionary<string, BigFontKnown> BigFontHeads = new Dictionary<string, BigFontKnown>(
            StringComparer.OrdinalIgnoreCase
        );

        /// <summary>Whether an SHX file is a big font: from what was read of it before where it is the same file, else read now.</summary>
        private static bool IsBigFont(FileInfo file)
        {
            lock (BigFontHeads)
            {
                if (
                    BigFontHeads.TryGetValue(file.FullName, out BigFontKnown known)
                    && known.Length == file.Length
                    && known.Written == file.LastWriteTimeUtc
                )
                {
                    return known.IsBig;
                }
            }

            bool big = TryReadBigFont(file.FullName, out bool read);

            // A file that could not be read (open in another program) is not remembered as not a big font.
            if (read)
            {
                lock (BigFontHeads)
                {
                    BigFontHeads[file.FullName] = new BigFontKnown
                    {
                        Length = file.Length,
                        Written = file.LastWriteTimeUtc,
                        IsBig = big,
                    };
                }
            }

            return big;
        }

        private static bool TryReadBigFont(string path, out bool read)
        {
            read = false;

            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var head = new byte[22];
                    int count = stream.Read(head, 0, head.Length);
                    read = true;
                    return Encoding
                        .ASCII.GetString(head, 0, count)
                        .StartsWith("AutoCAD-86 bigfont", StringComparison.Ordinal);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static bool TryNumber(string text, out double value) =>
            double.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value)
            && !double.IsInfinity(value);

        private static string Number(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
