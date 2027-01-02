using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>What a field of the Modify Multileader Style dialog is: a group's title, a number, a text, a list, or a box to tick alone.</summary>
    public enum MLeaderFieldKind
    {
        /// <summary>The title of a group of fields, as "Arrowhead".</summary>
        Header,

        /// <summary>A number, typed.</summary>
        Number,

        /// <summary>A text, typed.</summary>
        Text,

        /// <summary>One of a list.</summary>
        Choice,

        /// <summary>No value of its own: the box or the button before the label is the field.</summary>
        Flag,
    }

    /// <summary>One item of a list field of the Modify Multileader Style dialog: its words, the value it stands for, whether it can be chosen, and an arrowhead's picture.</summary>
    public sealed class MLeaderChoice
    {
        private readonly Func<string, BitmapSource> _draw;
        private BitmapSource _picture;
        private bool _drawn;

        internal MLeaderChoice(
            string label,
            object value,
            bool isEnabled = true,
            Func<string, BitmapSource> draw = null
        )
        {
            Label = label;
            Value = value;
            IsEnabled = isEnabled;
            _draw = draw;
        }

        /// <summary>
        /// Gets the picture of an arrowhead of the Symbol list, 22 by 12 pixels, drawn the first time it is asked, as AutoCAD's
        /// list shows it: a leader of it pointing left, "Closed filled" a filled triangle; null for an item of any other list,
        /// and where it cannot be drawn; null for "User Arrow...", which draws nothing.
        /// </summary>
        public BitmapSource Picture
        {
            get
            {
                if (!_drawn && _draw != null && !IsUserArrowEntry)
                {
                    _drawn = true;
                    _picture = _draw(Label);
                }

                return _picture;
            }
        }

        /// <summary>Gets the words, as "Closed filled".</summary>
        public string Label { get; }

        /// <summary>Gets the value it sets.</summary>
        public object Value { get; }

        /// <summary>Gets whether this is "User Arrow..." at the end of the Symbol list, which asks for a block rather than naming an arrowhead.</summary>
        public bool IsUserArrowEntry => _draw != null && Label == UserArrowChooser.UserArrowEntry;

        /// <summary>Gets whether it can be chosen; false for an item shown greyed.</summary>
        public bool IsEnabled { get; }

        /// <inheritdoc/>
        public override string ToString() => Label;
    }

    /// <summary>
    /// A field of the Modify Multileader Style dialog, as the design lays it: a box to tick or a button of a pair before the
    /// label where it has one ("Maximum leader points", "Specify scale"), and its value, a number or a text typed or one of a
    /// list with the colour's swatch, greyed where the box before it is clear or the values make it mean nothing.
    /// </summary>
    public sealed class MLeaderFieldViewModel : ObservableObject
    {
        private readonly Func<object> _get;
        private readonly Action<object> _set;
        private readonly Func<bool> _enabled;
        private readonly Func<bool> _leadGet;
        private readonly Action<bool> _leadSet;
        private readonly Func<bool> _leadEnabled;
        private readonly Func<bool> _shown;
        private readonly Action _changed;
        private string _text;
        private bool _isActive;
        private bool _isLit;
        private bool _editing;

        internal MLeaderFieldViewModel(
            MLeaderFieldKind kind,
            string label,
            Func<object> get,
            Action<object> set,
            IReadOnlyList<MLeaderChoice> choices,
            Action changed
        )
        {
            Kind = kind;
            Label = label;
            _get = get;
            _set = set;
            _changed = changed;
            Choices = choices ?? Array.Empty<MLeaderChoice>();
            _text = TextOf(get?.Invoke());
        }

        private MLeaderFieldViewModel(
            MLeaderFieldViewModel field,
            Func<bool> enabled,
            string lead,
            Func<bool> leadGet,
            Action<bool> leadSet,
            Func<bool> leadEnabled,
            Func<bool> shown,
            string more
        )
            : this(field.Kind, field.Label, field._get, field._set, field.Choices, field._changed)
        {
            _enabled = enabled;
            Lead = lead;
            _leadGet = leadGet;
            _leadSet = leadSet;
            _leadEnabled = leadEnabled;
            _shown = shown;
            More = more;
        }

        /// <summary>Gets what the field is.</summary>
        public MLeaderFieldKind Kind { get; }

        /// <summary>Gets the label, as "Arrow size".</summary>
        public string Label { get; }

        /// <summary>Gets what stands before the label: "check" for a box, a group's name for a button of a pair, empty for none.</summary>
        public string Lead { get; } = string.Empty;

        /// <summary>Gets whether a box to tick stands before the label.</summary>
        public bool HasLeadCheck => Lead == "check";

        /// <summary>Gets whether a button of a pair stands before the label.</summary>
        public bool HasLeadRadio => Lead.Length > 0 && Lead != "check";

        /// <summary>Gets or sets whether the box or the button before the label is ticked.</summary>
        public bool LeadChecked
        {
            get => _leadGet != null && _leadGet();
            set
            {
                if (_leadSet == null || value == LeadChecked || (HasLeadRadio && !value))
                {
                    Raise(nameof(LeadChecked));
                    return;
                }

                _leadSet(value);
                _changed();
            }
        }

        /// <summary>Gets whether the box or the button before the label can be ticked.</summary>
        public bool IsLeadEnabled => _leadEnabled == null || _leadEnabled();

        /// <summary>Gets whether the value can be changed: false where the box before it is clear or the values make it mean nothing.</summary>
        public bool IsEnabled => _enabled == null || _enabled();

        /// <summary>Gets whether the field is shown: the attachments of the left and right while the leaders meet the text on its sides, of the top and bottom otherwise.</summary>
        public bool IsShown => _shown == null || _shown();

        /// <summary>Gets what the "…" after the value opens: "textstyle" for the Text Style dialog, "text" for the default text (not built, greyed); empty for none.</summary>
        public string More { get; } = string.Empty;

        /// <summary>Gets whether a "…" stands after the value.</summary>
        public bool HasMore => More.Length > 0;

        /// <summary>
        /// Gets the key the preview knows the field by, as <see cref="CadMLeaderStyleEditor.PartsOf"/> takes it: the name of the setting it
        /// sets, as <c>LandingGap</c>; empty for a group's title.
        /// </summary>
        public string PreviewKey { get; internal set; } = string.Empty;

        /// <summary>Gets whether the field is the one the preview shows: the one under the pointer, else the one with the keyboard focus.</summary>
        public bool IsActive
        {
            get => _isActive;
            internal set => Set(ref _isActive, value);
        }

        /// <summary>Gets whether the field sets the part of the preview under the pointer, so that the form marks its row.</summary>
        public bool IsLit
        {
            get => _isLit;
            internal set => Set(ref _isLit, value);
        }

        /// <summary>Gets the value as the field shows it: the item of a list, <c>on</c> or <c>off</c> for a box, the text of the others.</summary>
        internal string ValueText =>
            Kind == MLeaderFieldKind.Choice ? SelectedChoice?.Label ?? string.Empty
            : Kind == MLeaderFieldKind.Flag ? (LeadChecked ? "on" : "off")
            : _text;

        /// <summary>Gets the swatch of a colour field as 0xRRGGBB: the colour chosen, white for ByBlock and ByLayer; null for a field of no colour.</summary>
        public int? SwatchRgb =>
            _get?.Invoke() is DxfColor colour
                ? (colour.IsByBlock || colour.IsByLayer ? 0xFFFFFF : colour.ColorValue & 0xFFFFFF)
                : (int?)null;

        /// <summary>Gets the items of a list field.</summary>
        public IReadOnlyList<MLeaderChoice> Choices { get; private set; }

        /// <summary>Gets or sets the text of a number or a text field, as typed; written when it reads.</summary>
        public string Text
        {
            get => _text;
            set
            {
                if (!Set(ref _text, value ?? string.Empty))
                {
                    return;
                }

                Raise(nameof(IsValid));

                if (Kind == MLeaderFieldKind.Text)
                {
                    _set(_text);
                }
                else if (BlockNumbers.TryRead(_text, out double number))
                {
                    _set(number);
                }
                else
                {
                    return;
                }

                _editing = true;

                try
                {
                    _changed();
                }
                finally
                {
                    _editing = false;
                }
            }
        }

        /// <summary>Gets whether the text typed reads as a number, for a number field; true for the others.</summary>
        public bool IsValid => Kind != MLeaderFieldKind.Number || BlockNumbers.TryRead(_text, out _);

        /// <summary>Gets or sets the item of a list field: that of the value the field reads.</summary>
        public MLeaderChoice SelectedChoice
        {
            get
            {
                object now = _get?.Invoke();
                return Choices.FirstOrDefault(c => Same(c.Value, now));
            }
            set
            {
                if (value == null || !value.IsEnabled)
                {
                    Raise(nameof(SelectedChoice));
                    return;
                }

                _set(value.Value);
                Raise(nameof(SelectedChoice));
                _changed();
            }
        }

        /// <summary>The field with a box to tick before its label.</summary>
        internal MLeaderFieldViewModel Checked(
            Func<bool> get,
            Action<bool> set,
            Func<bool> enabled = null,
            Func<bool> leadEnabled = null
        ) => new MLeaderFieldViewModel(this, enabled, "check", get, set, leadEnabled, _shown, More);

        /// <summary>The field with a button of a pair before its label, the button greyed while <paramref name="leadEnabled"/> does not hold.</summary>
        internal MLeaderFieldViewModel Paired(
            string group,
            Func<bool> get,
            Action set,
            Func<bool> enabled = null,
            Func<bool> leadEnabled = null
        ) => new MLeaderFieldViewModel(this, enabled, group, get, v => set(), leadEnabled, _shown, More);

        /// <summary>The field greyed while a condition does not hold.</summary>
        internal MLeaderFieldViewModel When(Func<bool> enabled) =>
            new MLeaderFieldViewModel(this, enabled, Lead, _leadGet, _leadSet, _leadEnabled, _shown, More);

        /// <summary>The field shown while a condition holds.</summary>
        internal MLeaderFieldViewModel ShownWhen(Func<bool> shown) =>
            new MLeaderFieldViewModel(this, _enabled, Lead, _leadGet, _leadSet, _leadEnabled, shown, More);

        /// <summary>The field with a "…" after its value.</summary>
        internal MLeaderFieldViewModel WithMore(string more) =>
            new MLeaderFieldViewModel(this, _enabled, Lead, _leadGet, _leadSet, _leadEnabled, _shown, more);

        /// <summary>Reads the value again, after another field set it.</summary>
        internal void Refresh()
        {
            if (!_editing)
            {
                string now = TextOf(_get?.Invoke());
                bool same =
                    Kind == MLeaderFieldKind.Text
                        ? _text == now
                        : double.TryParse(
                            (_text ?? string.Empty).Trim(),
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out double typed
                        )
                            && TextOf(typed) == now;

                if (!same && Kind != MLeaderFieldKind.Header)
                {
                    _text = now;
                    Raise(nameof(Text));
                    Raise(nameof(IsValid));
                }
            }

            Raise(nameof(LeadChecked));
            Raise(nameof(IsLeadEnabled));
            Raise(nameof(SelectedChoice));
            Raise(nameof(IsEnabled));
            Raise(nameof(IsShown));
            Raise(nameof(SwatchRgb));
        }

        /// <summary>Gives the list new items, the drawing's text styles after the Text Style dialog.</summary>
        internal void SetChoices(IReadOnlyList<MLeaderChoice> choices)
        {
            Choices = choices;
            Raise(nameof(Choices));
            Raise(nameof(SelectedChoice));
        }

        /// <summary>Whether two colours are the same: of one method and index, and of one value where true colours.</summary>
        internal static bool SameColour(DxfColor a, DxfColor b) =>
            a == null
                ? b == null
                : b != null
                    && a.ColorMethod == b.ColorMethod
                    && a.ColorIndex == b.ColorIndex
                    && (a.ColorMethod != DxfColorMethod.ByColor || a.ColorValue == b.ColorValue);

        private static bool Same(object a, object b)
        {
            if (a is DxfColor x && b is DxfColor y)
            {
                return SameColour(x, y);
            }

            if (a is string s && b is string t)
            {
                return string.Equals(s, t, StringComparison.OrdinalIgnoreCase);
            }

            return Equals(a, b);
        }

        private static string TextOf(object value)
        {
            switch (value)
            {
                case double number:
                    return number.ToString("0.####", CultureInfo.InvariantCulture);
                case int whole:
                    return whole.ToString(CultureInfo.InvariantCulture);
                default:
                    return value as string ?? string.Empty;
            }
        }

        /// <inheritdoc/>
        public override string ToString() =>
            Label
            + " "
            + (
                Kind == MLeaderFieldKind.Choice ? SelectedChoice?.Label
                : Kind == MLeaderFieldKind.Flag ? LeadChecked.ToString()
                : _text
            );
    }

    /// <summary>A row of the styles list of the Multileader Style Manager: the style's name, whether it is current and annotative, and how many multileaders use it.</summary>
    public sealed class MLeaderStyleRowViewModel
    {
        internal MLeaderStyleRowViewModel(string name, bool isCurrent, bool isAnnotative, int uses)
        {
            Name = name;
            IsCurrent = isCurrent;
            IsAnnotative = isAnnotative;
            Uses = uses;
        }

        /// <summary>Gets the style's name.</summary>
        public string Name { get; }

        /// <summary>Gets whether the style is current (CMLEADERSTYLE), ticked in the list.</summary>
        public bool IsCurrent { get; }

        /// <summary>Gets whether the style is annotative, marked by the annotative triangle.</summary>
        public bool IsAnnotative { get; }

        /// <summary>Gets how many multileaders are drawn in the style.</summary>
        public int Uses { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// AutoCAD's Multileader Style Manager (MLEADERSTYLE, MLS): the styles of the drawing (all, or those in use), the current
    /// one ticked and the annotative ones marked, a preview of the one selected drawn as MLEADER draws one with its description,
    /// and Set Current, New…, Modify… and Delete, greyed for Standard, the current style and a style a multileader uses. Each
    /// button is one undo step of <see cref="CadMLeaderStyleEditor"/>; a drawing of no style is given Standard first, as
    /// AutoCAD's always has one.
    /// </summary>
    public sealed class MLeaderStyleManagerViewModel : ObservableObject
    {
        private readonly CadDocument _document;
        private string _filter = TextStyleViewModel.AllStyles;
        private MLeaderStyleRowViewModel _selected;
        private string _notice = string.Empty;
        private ImageSource _preview;
        private StylePreviewViewModel _previewModel;

        /// <summary>Makes the Manager's view model over a document, the current style selected.</summary>
        /// <param name="document">The document.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public MLeaderStyleManagerViewModel(CadDocument document)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            SetCurrentCommand = new DelegateCommand(_ => SetCurrent(), _ => _selected != null);
            NewCommand = new DelegateCommand(_ => New());
            ModifyCommand = new DelegateCommand(_ => Modify(), _ => _selected != null);
            DeleteCommand = new DelegateCommand(_ => Delete(), _ => CanDelete);
            CloseCommand = new DelegateCommand(_ => CloseRequested?.Invoke(this, true));
            Report(CadMLeaderStyleEditor.AddStandard(document));
            Reload(CadMLeaderStyleEditor.Current(document.Database));
        }

        /// <summary>Raised when the Manager is to close.</summary>
        public event EventHandler<bool> CloseRequested;

        /// <summary>Gets or sets what asks the name of a new style and the style it starts with: the name, or null for Cancel. Set by the window.</summary>
        public Func<StyleNameViewModel, string> AskName { get; set; }

        /// <summary>Gets or sets what shows the Modify Multileader Style dialog: true where OK wrote it. Set by the window.</summary>
        public Func<MLeaderStyleEditViewModel, bool> ShowEditor { get; set; }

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

        /// <summary>Gets the styles listed.</summary>
        public ObservableCollection<MLeaderStyleRowViewModel> Styles { get; } =
            new ObservableCollection<MLeaderStyleRowViewModel>();

        /// <summary>Gets the line over the list: "Current: Standard".</summary>
        public string CurrentStyleText =>
            CadTexts.Format("ui.mleader-style.current", CadMLeaderStyleEditor.Current(_document.Database));

        /// <summary>Gets the title: "Multileader style manager · plan-level2.dxf".</summary>
        public string Title => CadTexts.Format("ui.mleader-style.title.multileader-style-manager", _document.Title);

        /// <summary>Gets the title over the preview: "Preview of Detail notes".</summary>
        public string PreviewTitle => CadTexts.Format("ui.mleader-style.title.preview-of", _selected?.Name);

        /// <summary>Gets the line at the foot: "4 styles · double-click a style to make it current".</summary>
        public string Footer => CadTexts.Plural("ui.mleader-style.styles-double-click-a-style-to", Styles.Count);

        /// <summary>Gets the note under the buttons, of the styles Delete leaves.</summary>
        public string DeleteNote => CadTexts.Get("ui.mleader-style.standard-the-current-style-and-a");

        /// <summary>Gets why the last button was refused; empty where it was not.</summary>
        public string Notice => _notice;

        /// <summary>Gets whether there is a refusal to show.</summary>
        public bool HasNotice => _notice.Length > 0;

        /// <summary>Gets whether the notice is a warning: always, as it says why a button was refused.</summary>
        public bool IsNoticeWarning => _notice.Length > 0;

        /// <summary>Gets or sets the style selected, whose preview is shown.</summary>
        public MLeaderStyleRowViewModel SelectedStyle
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
                    Raise(nameof(PreviewTitle));
                    Raise(nameof(CanDelete));
                    ((DelegateCommand)SetCurrentCommand).RaiseCanExecuteChanged();
                    ((DelegateCommand)ModifyCommand).RaiseCanExecuteChanged();
                    ((DelegateCommand)DeleteCommand).RaiseCanExecuteChanged();
                }
            }
        }

        /// <summary>
        /// Gets the description under the preview: "Detail notes · straight leader, closed filled arrow 2.5 · landing 8 · MTEXT
        /// 2.5 in ROMANS, attached at the middle of the top line · Used by 14 multileaders."
        /// </summary>
        public string Description
        {
            get
            {
                DxfMLeaderStyle style =
                    _selected == null ? null : CadMLeaderStyleEditor.Find(_document.Database, _selected.Name);
                return style == null
                    ? string.Empty
                    : MLeaderStyleEditViewModel.Summary(
                        _selected.Name,
                        CadMLeaderStyleSettings.Of(style),
                        _selected.Uses
                    );
            }
        }

        /// <summary>Gets the preview of the style selected: a multileader drawn as MLEADER draws one in it.</summary>
        public ImageSource Preview
        {
            get
            {
                DxfMLeaderStyle style =
                    _selected == null ? null : CadMLeaderStyleEditor.Find(_document.Database, _selected.Name);
                return _preview
                    ?? (
                        style == null
                            ? null
                            : _preview = CadStylePreview.MLeader(
                                _document.Database,
                                CadMLeaderStyleSettings.Of(style),
                                _document.Fonts,
                                360,
                                230
                            )
                    );
            }
        }

        /// <summary>
        /// Gets what the preview view shows of the style selected: the sample multileader at the frame's real size, a part named by a
        /// tooltip as the pointer passes over it; it has no fields to light.
        /// </summary>
        public StylePreviewViewModel PreviewModel =>
            _previewModel
            ?? (
                _previewModel = new StylePreviewViewModel(
                    new MLeaderPreviewSource(
                        _document.Database,
                        () =>
                        {
                            DxfMLeaderStyle style =
                                _selected == null
                                    ? null
                                    : CadMLeaderStyleEditor.Find(_document.Database, _selected.Name);
                            return style == null ? null : CadMLeaderStyleSettings.Of(style);
                        },
                        _ => string.Empty,
                        _ => null
                    ),
                    _document.Fonts
                )
                {
                    CanEdit = false,
                }
            );

        /// <summary>Gets whether the style selected may be deleted: not Standard, not current, not in use.</summary>
        public bool CanDelete =>
            _selected != null && CadMLeaderStyleEditor.WhyNotDeleted(_document.Database, _selected.Name) == null;

        /// <summary>Gets the command of Set Current.</summary>
        public ICommand SetCurrentCommand { get; }

        /// <summary>Gets the command of New…: a name and the style it starts with asked, then the Modify dialog; the style is added when that dialog is closed with OK.</summary>
        public ICommand NewCommand { get; }

        /// <summary>Gets the command of Modify….</summary>
        public ICommand ModifyCommand { get; }

        /// <summary>Gets the command of Delete.</summary>
        public ICommand DeleteCommand { get; }

        /// <summary>Gets the command of Close.</summary>
        public ICommand CloseCommand { get; }

        /// <summary>Makes the style selected current (CMLEADERSTYLE).</summary>
        /// <returns>Whether it was made current; the reason in <see cref="Notice"/> where not.</returns>
        public bool SetCurrent() =>
            _selected != null
            && Report(
                _document.TellingVariables(() => CadMLeaderStyleEditor.SetCurrent(_document, _selected.Name)),
                _selected.Name
            );

        /// <summary>
        /// New…: the name asked (Copy of the style selected offered) with the style it starts with, then the Modify dialog over a
        /// style not made yet; OK of it adds the style with what was set, one undo step, and Cancel adds none.
        /// </summary>
        /// <returns>Whether a style was added.</returns>
        public bool New()
        {
            string start = _selected?.Name ?? CadMLeaderStyleEditor.Current(_document.Database);
            var ask = new StyleNameViewModel(
                CadTexts.Get("ui.mleader-style.title.create-new-multileader-style"),
                "Copy of " + start, // not translated: a name written into the drawing
                n => CadMLeaderStyleEditor.Find(_document.Database, n) != null,
                Styles.Select(s => s.Name).ToList(),
                start
            )
            {
                UseFor = null,
            };
            string name = AskName?.Invoke(ask);

            if (name == null)
            {
                return false;
            }

            string why = CadMLeaderStyleEditor.WhyNotNew(_document.Database, name);

            if (why != null)
            {
                Report(CadEditResult.Refuse(why));
                return false;
            }

            string trimmed = name.Trim();
            var editor = new MLeaderStyleEditViewModel(_document, trimmed, ask.StartWith);

            if (
                ShowEditor == null
                || !ShowEditor(editor)
                || CadMLeaderStyleEditor.Find(_document.Database, trimmed) == null
            )
            {
                return false;
            }

            Reload(trimmed);
            return true;
        }

        /// <summary>Makes the Modify dialog of the style selected.</summary>
        /// <returns>The dialog's view model; null where none is selected.</returns>
        public MLeaderStyleEditViewModel CreateModify() =>
            _selected == null ? null : new MLeaderStyleEditViewModel(_document, _selected.Name);

        /// <summary>Modify…: the Modify dialog over the style selected.</summary>
        public void Modify() => Open(CreateModify());

        /// <summary>Deletes the style selected; refused for Standard, the current style and a style in use, the reason in <see cref="Notice"/>.</summary>
        /// <returns>Whether it was deleted.</returns>
        public bool Delete() =>
            _selected != null
            && Report(
                CadMLeaderStyleEditor.Delete(_document, _selected.Name),
                CadMLeaderStyleEditor.Current(_document.Database)
            );

        private void Open(MLeaderStyleEditViewModel editor)
        {
            if (editor != null && ShowEditor != null && ShowEditor(editor))
            {
                Reload(editor.StyleName);
            }
        }

        private bool Report(CadEditResult result, string show = null)
        {
            _notice = result.Succeeded ? string.Empty : result.Message;
            Raise(nameof(Notice));
            Raise(nameof(HasNotice));
            Raise(nameof(IsNoticeWarning));

            if (result.Succeeded && show != null)
            {
                Reload(show);
            }

            return result.Succeeded;
        }

        /// <summary>Reads the list again, as the filter has it, the style named selected where listed, else the first.</summary>
        internal void Reload(string show)
        {
            Styles.Clear();
            string current = CadMLeaderStyleEditor.Current(_document.Database);

            foreach (string name in CadMLeaderStyleEditor.Styles(_document.Database))
            {
                int uses = CadMLeaderStyleEditor.Uses(_document.Database, name).Count;
                bool isCurrent = string.Equals(name, current, StringComparison.OrdinalIgnoreCase);

                if (_filter == TextStyleViewModel.AllStyles || uses > 0 || isCurrent)
                {
                    bool annotative =
                        CadMLeaderStyleEditor.Find(_document.Database, name).Annotative == DxfAnnotativeStates.True;
                    Styles.Add(new MLeaderStyleRowViewModel(name, isCurrent, annotative, uses));
                }
            }

            _selected = null;
            SelectedStyle = Styles.FirstOrDefault(s => string.Equals(s.Name, show, StringComparison.OrdinalIgnoreCase))
                ?? Styles.FirstOrDefault();
            Raise(nameof(SelectedStyle));
            Raise(nameof(CurrentStyleText));
            Raise(nameof(Footer));
        }
    }

    /// <summary>
    /// The Modify Multileader Style dialog, as the design lays it: three tabs, Leader Format, Leader Structure and Content,
    /// each field a value of the style; the preview drawn as MLEADER draws one, a description of the tab shown and a notice of
    /// what OK does. Block of the Multileader type shows the block options (Source block, one of the drawing's blocks,
    /// Attachment, Color and Scale); the "…" of the default text is greyed, the default text typed in its box; Scale
    /// multileaders to layout and Specify scale are greyed while Annotative is ticked, as AutoCAD 2021 greys them.
    /// </summary>
    public sealed class MLeaderStyleEditViewModel : ObservableObject
    {
        private static readonly string[] TabNames =
        {
            CadTexts.Get("ui.mleader-style.leader-format"),
            CadTexts.Get("ui.mleader-style.leader-structure"),
            CadTexts.Get("ui.mleader-style.content"),
        };

        private readonly CadDocument _document;
        private readonly CadMLeaderStyleSettings _settings;
        private readonly int _uses;
        private readonly bool _adding;
        private readonly string _startWith;
        private readonly bool _extendable;
        private readonly Dictionary<string, IReadOnlyList<MLeaderFieldViewModel>> _tabs = new Dictionary<
            string,
            IReadOnlyList<MLeaderFieldViewModel>
        >(StringComparer.Ordinal);
        private IReadOnlyList<MLeaderTabViewModel> _chips;
        private string _tab = TabNames[0];
        private string _refused = string.Empty;
        private ImageSource _preview;
        private StylePreviewViewModel _previewModel;
        private MLeaderFieldViewModel _hovered;
        private MLeaderFieldViewModel _focused;

        /// <summary>Makes the dialog's view model over a style.</summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the drawing has no multileader style of the name.</exception>
        public MLeaderStyleEditViewModel(CadDocument document, string name)
            : this(document, name, null, false) { }

        /// <summary>
        /// Makes the dialog's view model over a style the drawing does not have yet, as New of the Multileader Style Manager shows
        /// it: the settings are those of the style it starts with, and OK adds the style with them as one undo step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The new style's name, which no style of the drawing has.</param>
        /// <param name="startWith">The style whose settings it starts with; the current style, else the Standard of the drawing's units, where null or none.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public MLeaderStyleEditViewModel(CadDocument document, string name, string startWith)
            : this(document, (name ?? string.Empty).Trim(), startWith ?? string.Empty, true) { }

        private MLeaderStyleEditViewModel(CadDocument document, string name, string startWith, bool adding)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, adding ? startWith : name);

            if (style == null && !adding)
            {
                throw new ArgumentException("The drawing has no multileader style \"" + name + "\".", nameof(name));
            }

            _adding = adding;
            _startWith = startWith;
            StyleName = adding ? name : style.Name;
            _settings =
                style == null
                    ? CadMLeaderStyleEditor.StartingSettings(document.Database, startWith)
                    : CadMLeaderStyleSettings.Of(style);
            Original = _settings.Clone();
            ArrowChooser = new UserArrowChooser(
                CadBlocks.Named(document.Database).Select(b => b.Name).ToList(),
                string.Empty
            );

            // Once Select Custom Arrow Block closes, the Symbol list shows the arrowhead in use again.
            ArrowChooser.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(UserArrowChooser.IsChoosingUserArrow))
                {
                    Changed();
                }
            };
            _uses = adding ? 0 : CadMLeaderStyleEditor.Uses(document.Database, StyleName).Count;
            _extendable = string.CompareOrdinal(document.Database.Version ?? string.Empty, "AC1027") >= 0;
            OkCommand = new DelegateCommand(_ => Ok());
            CancelCommand = new DelegateCommand(_ => CloseRequested?.Invoke(this, false));
            TextStylesCommand = new DelegateCommand(_ =>
            {
                ShowTextStyles?.Invoke();
                RefreshTextStyles();
            });
            BuildTabs();
            KeyFields();
        }

        /// <summary>Raised when the dialog is to close: true after OK, false after Cancel.</summary>
        public event EventHandler<bool> CloseRequested;

        /// <summary>Raised when a click on a part of the preview chooses a field: the view focuses its control and scrolls it into view (the tab is already shown).</summary>
        public event EventHandler<MLeaderFieldViewModel> FocusRequested;

        /// <summary>Gets or sets what shows the Text Style dialog, as the "…" beside Text style does. Set by the window.</summary>
        public Action ShowTextStyles { get; set; }

        /// <summary>Gets the Select Custom Arrow Block that "User Arrow..." of the Symbol list opens, which <see cref="SelectArrowBlockWindow"/> shows.</summary>
        public UserArrowChooser ArrowChooser { get; }

        /// <summary>Gets the style's name.</summary>
        public string StyleName { get; }

        /// <summary>Gets the title: "Modify multileader style: Detail notes".</summary>
        public string Title => CadTexts.Format("ui.mleader-style.title.modify-multileader-style", StyleName);

        /// <summary>Gets the title over the preview: "Preview of Detail notes".</summary>
        public string PreviewTitle => CadTexts.Format("ui.mleader-style.title.preview-of", StyleName);

        /// <summary>Gets the settings as they were read.</summary>
        public CadMLeaderStyleSettings Original { get; }

        /// <summary>Gets the settings as the fields have set them.</summary>
        public CadMLeaderStyleSettings Settings => _settings;

        /// <summary>Gets the tabs, in the design's order: Leader Format, Leader Structure, Content.</summary>
        public IReadOnlyList<string> Tabs => TabNames;

        /// <summary>Gets or sets the tab shown, by its name, letters of either case the same.</summary>
        public string Tab
        {
            get => _tab;
            set
            {
                string tab = TabNames.FirstOrDefault(t => string.Equals(t, value, StringComparison.OrdinalIgnoreCase));

                if (tab != null && Set(ref _tab, tab))
                {
                    Raise(nameof(Fields));
                    Raise(nameof(Description));
                    _previewModel?.Invalidate();
                    UpdateLinks();
                }
            }
        }

        /// <summary>
        /// Gets what the preview view shows: the sample multileader (made again as a value changes), the parts the field active lights,
        /// the callouts and chips, and the part under the pointer with the fields that set it.
        /// </summary>
        public StylePreviewViewModel PreviewModel
        {
            get
            {
                if (_previewModel == null)
                {
                    _previewModel = new StylePreviewViewModel(
                        new MLeaderPreviewSource(
                            _document.Database,
                            () => _settings,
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
        public MLeaderFieldViewModel ActiveField => _hovered ?? _focused;

        /// <summary>Tells the dialog the keyboard focus entered a field row or left it, as the window sees it.</summary>
        /// <param name="field">The field.</param>
        /// <param name="focused">True where the focus is in it now.</param>
        internal void SetFocused(MLeaderFieldViewModel field, bool focused)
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

        /// <summary>Tells the dialog the pointer entered a field row or left it, as the window sees it.</summary>
        /// <param name="field">The field.</param>
        /// <param name="hovered">True where the pointer is over it now.</param>
        internal void SetHovered(MLeaderFieldViewModel field, bool hovered)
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

        private IEnumerable<MLeaderFieldViewModel> AllFields() => TabNames.SelectMany(t => _tabs[t]);

        /// <summary>The preview told which field is active, the fields that set the part under the pointer lit, the tabs that hold some marked.</summary>
        private void UpdateLinks()
        {
            MLeaderFieldViewModel active = _hovered ?? _focused;
            string key = active == null || active.Kind == MLeaderFieldKind.Header ? null : active.PreviewKey;
            PreviewModel.SetActiveKey(key);
            IReadOnlyList<string> keys = PreviewModel.HoverKeys;

            foreach (MLeaderFieldViewModel field in AllFields())
            {
                field.IsActive = ReferenceEquals(field, active) && key != null;
                field.IsLit = field.Kind != MLeaderFieldKind.Header && keys.Contains(field.PreviewKey);
            }

            foreach (MLeaderTabViewModel chip in TabChips)
            {
                chip.Refresh(chip.Name != _tab && _tabs[chip.Name].Any(f => f.IsLit));
            }

            Raise(nameof(ActiveField));
        }

        /// <summary>A click on a part of the preview chose a field by its key: the first of the tab shown, else the first in tab order; its tab shown and the window asked to focus it.</summary>
        private void ChooseField(string key)
        {
            MLeaderFieldViewModel field = Fields.FirstOrDefault(f => f.PreviewKey == key)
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

        /// <summary>
        /// Gives each field the key the preview knows it by, the name of the setting it sets: the fields of a tab are told apart by
        /// their words, which no two fields of a tab share.
        /// </summary>
        private void KeyFields()
        {
            var keys = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "Leader Format|Type", "LeaderType" }, // not translated: a name a field is found by
                { "Leader Format|Color", "LeaderColor" }, // not translated: a name a field is found by
                { "Leader Format|Linetype", "LeaderLinetype" }, // not translated: a name a field is found by
                { "Leader Format|Lineweight", "LeaderLineweight" }, // not translated: a name a field is found by
                { "Leader Format|Symbol", CadTexts.Get("ui.mleader-style.arrowhead") }, // not translated: a name a field is found by
                { "Leader Format|Size", "ArrowSize" }, // not translated: a name a field is found by
                { "Leader Format|Break size", "BreakSize" }, // not translated: a name a field is found by
                { "Leader Structure|Maximum leader points", "MaxLeaderPoints" }, // not translated: a name a field is found by
                { "Leader Structure|First segment angle", "FirstSegmentAngle" }, // not translated: a name a field is found by
                { "Leader Structure|Second segment angle", "SecondSegmentAngle" }, // not translated: a name a field is found by
                { "Leader Structure|Automatically include landing", "IncludeLanding" }, // not translated: a name a field is found by
                { "Leader Structure|Set landing distance", "LandingDistance" }, // not translated: a name a field is found by
                { "Leader Structure|Annotative", CadTexts.Get("ui.mleader-style.annotative") }, // not translated: a name a field is found by
                { "Leader Structure|Scale multileaders to layout", CadTexts.Get("ui.mleader-style.scale") }, // not translated: a name a field is found by
                { "Leader Structure|Specify scale", CadTexts.Get("ui.mleader-style.scale") }, // not translated: a name a field is found by
                { "Content|Type", "ContentType" },
                { "Content|Source block", "BlockName" }, // not translated: a name a field is found by
                { "Content|Attachment", "BlockConnection" },
                { "Content|Color", "BlockColor" },
                { "Content|Scale", "BlockScale" },
                { "Content|Default text", "DefaultText" }, // not translated: a name a field is found by
                { "Content|Text style", "TextStyle" }, // not translated: a name a field is found by
                { "Content|Text angle", "TextAngle" }, // not translated: a name a field is found by
                { "Content|Text color", "TextColor" }, // not translated: a name a field is found by
                { "Content|Text height", "TextHeight" }, // not translated: a name a field is found by
                { "Content|Always left justify", "AlwaysLeftJustify" }, // not translated: a name a field is found by
                { "Content|Frame text", "FrameText" }, // not translated: a name a field is found by
                { "Content|Horizontal attachment", "AttachmentDirection" }, // not translated: a name a field is found by
                { "Content|Vertical attachment", "AttachmentDirection" }, // not translated: a name a field is found by
                { "Content|Left attachment", "LeftAttachment" }, // not translated: a name a field is found by
                { "Content|Right attachment", "RightAttachment" }, // not translated: a name a field is found by
                { "Content|Top attachment", "TopAttachment" }, // not translated: a name a field is found by
                { "Content|Bottom attachment", "BottomAttachment" }, // not translated: a name a field is found by
                { "Content|Landing gap", "LandingGap" }, // not translated: a name a field is found by
                { "Content|Extend leader to text", "ExtendLeaderToText" }, // not translated: a name a field is found by
            };

            foreach (string tab in TabNames)
            {
                foreach (MLeaderFieldViewModel field in _tabs[tab])
                {
                    if (
                        field.Kind != MLeaderFieldKind.Header
                        && keys.TryGetValue(tab + "|" + field.Label, out string key)
                    )
                    {
                        field.PreviewKey = key;
                    }
                }
            }
        }

        /// <summary>Gets the chips of the tabs, the one shown checked.</summary>
        public IReadOnlyList<MLeaderTabViewModel> TabChips =>
            _chips ?? (_chips = TabNames.Select(t => new MLeaderTabViewModel(this, t)).ToList());

        /// <summary>Gets the fields of the tab shown, a group's title before its fields.</summary>
        public IReadOnlyList<MLeaderFieldViewModel> Fields => _tabs[_tab];

        /// <summary>Gets the fields of a tab.</summary>
        /// <param name="tab">The tab, as "Content".</param>
        /// <returns>The fields.</returns>
        public IReadOnlyList<MLeaderFieldViewModel> FieldsOf(string tab) =>
            _tabs[TabNames.First(t => string.Equals(t, tab, StringComparison.OrdinalIgnoreCase))];

        /// <summary>Gets the description under the preview, of the tab shown, as "Detail notes · straight leader ByBlock · closed filled arrow 2.5 · break 3.75."</summary>
        public string Description => Describe(_tab);

        /// <summary>
        /// Gets the notice under the description: why OK was refused; else what OK does, "The preview redraws as a value
        /// changes. OK writes the style to the file and redraws the 14 multileaders that use it, as one undo step."
        /// </summary>
        public string Notice =>
            _refused.Length > 0 ? _refused : CadTexts.Plural("ui.mleader-style.the-preview-redraws-as-a-value", _uses);

        /// <summary>Gets whether the notice says why OK was refused, drawn as a warning.</summary>
        public bool IsNoticeWarning => _refused.Length > 0;

        /// <summary>Gets the preview: a multileader of the values set, drawn as MLEADER draws one.</summary>
        public ImageSource Preview =>
            _preview ?? (_preview = CadStylePreview.MLeader(_document.Database, _settings, _document.Fonts, 256, 164));

        /// <summary>Gets the command of OK.</summary>
        public ICommand OkCommand { get; }

        /// <summary>Gets the command of Cancel.</summary>
        public ICommand CancelCommand { get; }

        /// <summary>Gets the command of the "…" beside Text style: the Text Style dialog, then the list of text styles read again.</summary>
        public ICommand TextStylesCommand { get; }

        /// <summary>Writes what the fields set, as OK does, one undo step, the multileaders of the style given its values.</summary>
        /// <returns>Whether it was written; the reason in <see cref="Notice"/> where not.</returns>
        public bool Ok()
        {
            MLeaderFieldViewModel wrong = _tabs.Values.SelectMany(f => f).FirstOrDefault(f => !f.IsValid);

            if (wrong != null)
            {
                Refuse(CadTexts.Format("ui.mleader-style.must-be-a-number", wrong.Label));
                return false;
            }

            CadEditResult result = _adding ? Create() : CadMLeaderStyleEditor.Apply(_document, StyleName, _settings);

            if (!result.Succeeded)
            {
                Refuse(result.Message);
                return false;
            }

            CloseRequested?.Invoke(this, true);
            return true;
        }

        /// <summary>The style a New made, added and given its settings as one undo step; left out of the drawing where the settings are refused.</summary>
        private CadEditResult Create() => _document.InOneStep("MLEADERSTYLE", () =>
            {
                CadEditResult added = CadMLeaderStyleEditor.Add(_document, StyleName, _startWith);
                return added.Succeeded ? CadMLeaderStyleEditor.Apply(_document, StyleName, _settings) : added;
            });

        /// <summary>The description of a style's settings as the Manager writes it under its preview.</summary>
        internal static string Summary(string name, CadMLeaderStyleSettings s, int uses)
        {
            string content =
                s.ContentType == DxfContentType.NoneContent ? CadTexts.Get("ui.mleader-style.no-content")
                : s.ContentType == DxfContentType.BlockContent ? CadTexts.Get("ui.mleader-style.a-block")
                : CadTexts.Format(
                    "ui.mleader-style.mtext-in-attached-at-the",
                    N(s.TextHeight),
                    s.TextStyle,
                    InSentence(s.LeftAttachment)
                );
            return CadTexts.Plural(
                "ui.mleader-style.describe-used-by",
                uses,
                name,
                LeaderWord(s.LeaderType),
                DimStyleManagerViewModel.ArrowWords(s.Arrowhead),
                N(s.ArrowSize),
                s.SetLandingDistance ? N(s.LandingDistance) : CadTexts.Get("ui.mleader-style.free"),
                content
            );
        }

        private void Refuse(string why)
        {
            _refused = why ?? string.Empty;
            Raise(nameof(Notice));
            Raise(nameof(IsNoticeWarning));
        }

        /// <summary>A field set a value: the fields read again, the preview and the description drawn again.</summary>
        private void Changed()
        {
            foreach (MLeaderFieldViewModel field in _tabs.Values.SelectMany(f => f))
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
            foreach (MLeaderFieldViewModel field in _tabs.Values.SelectMany(f => f).Where(f => f.More == "textstyle"))
            {
                field.SetChoices(TextStyleChoices());
            }

            Changed();
        }

        private MLeaderFieldViewModel Field(
            MLeaderFieldKind kind,
            string label,
            Func<object> get,
            Action<object> set,
            IReadOnlyList<MLeaderChoice> choices = null
        ) => new MLeaderFieldViewModel(kind, label, get, set, choices, Changed);

        private MLeaderFieldViewModel Header(string label) => Field(MLeaderFieldKind.Header, label, null, null);

        private MLeaderFieldViewModel Flag(string label) => Field(MLeaderFieldKind.Flag, label, null, null);

        private static IReadOnlyList<MLeaderChoice> C(params object[] pairs)
        {
            var choices = new List<MLeaderChoice>();

            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                choices.Add(new MLeaderChoice((string)pairs[i], pairs[i + 1]));
            }

            return choices;
        }

        private static IReadOnlyList<MLeaderChoice> Colours(DxfColor own)
        {
            var choices = new List<MLeaderChoice>
            {
                new MLeaderChoice("ByBlock", DxfColor.ByBlock),
                new MLeaderChoice("ByLayer", DxfColor.ByLayer),
            };
            string[] names =
            {
                CadTexts.Get("ui.mleader-style.red"),
                CadTexts.Get("ui.mleader-style.yellow"),
                CadTexts.Get("ui.mleader-style.green"),
                CadTexts.Get("ui.mleader-style.cyan"),
                CadTexts.Get("ui.mleader-style.blue"),
                CadTexts.Get("ui.mleader-style.magenta"),
                CadTexts.Get("ui.mleader-style.white"),
            };

            for (int i = 0; i < names.Length; i++)
            {
                choices.Add(new MLeaderChoice(names[i], DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(i + 1))));
            }

            if (own != null && !choices.Any(c => MLeaderFieldViewModel.SameColour((DxfColor)c.Value, own)))
            {
                choices.Add(
                    new MLeaderChoice(
                        CadTexts.Format(
                            "ui.mleader-style.colour",
                            (
                                own.IsByColor
                                    ? "#" + (own.ColorValue & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture)
                                    : own.ColorIndex.ToString(CultureInfo.InvariantCulture)
                            )
                        ),
                        own
                    )
                );
            }

            return choices;
        }

        private static IReadOnlyList<MLeaderChoice> Weights() =>
            Enum.GetValues(typeof(DxfLineWeight))
                .Cast<DxfLineWeight>()
                .Where(w => w != DxfLineWeight.ByDIPs)
                .Select(w => new MLeaderChoice(
                    w == DxfLineWeight.ByBlock ? "ByBlock"
                        : w == DxfLineWeight.ByLayer ? "ByLayer"
                        : w == DxfLineWeight.ByLineWeightDefault ? CadTexts.Get("ui.mleader-style.default")
                        : ((int)w / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm",
                    w
                ))
                .ToList();

        private IReadOnlyList<MLeaderChoice> Linetypes()
        {
            var choices = new List<MLeaderChoice>
            {
                new MLeaderChoice("ByBlock", "ByBlock"),
                new MLeaderChoice("ByLayer", "ByLayer"),
            };

            foreach (DxfLinetypeTableRecord linetype in _document.Database.LinetypeTable)
            {
                if (
                    !string.Equals(linetype.Name, "ByBlock", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(linetype.Name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                )
                {
                    choices.Add(new MLeaderChoice(linetype.Name, linetype.Name));
                }
            }

            return choices;
        }

        private IReadOnlyList<MLeaderChoice> Arrows()
        {
            List<MLeaderChoice> choices = ArrowChooser
                .ArrowNames(new[] { _settings.Arrowhead })
                .Select(n => new MLeaderChoice(n, n, true, ArrowPicture))
                .ToList();
            choices.Add(
                new MLeaderChoice(UserArrowChooser.UserArrowText, UserArrowChooser.UserArrowEntry, true, ArrowPicture)
            );
            return choices;
        }

        /// <summary>
        /// What the Symbol list sets: "User Arrow..." asks for a block of the drawing (<see cref="KeepArrow"/> sets it once one is
        /// kept) and leaves the arrowhead as it is; any other item is the arrowhead.
        /// </summary>
        private void SetArrowhead(object value)
        {
            if (value is string entry && entry == UserArrowChooser.UserArrowEntry)
            {
                ArrowChooser.Ask(_settings.Arrowhead, KeepArrow);
            }
            else
            {
                _settings.Arrowhead = (string)value;
            }
        }

        /// <summary>OK of Select Custom Arrow Block: the block set as the arrowhead, and listed in the Symbol list before "User Arrow...".</summary>
        private void KeepArrow(string name)
        {
            _settings.Arrowhead = name;
            IReadOnlyList<MLeaderChoice> arrows = Arrows();

            foreach (
                MLeaderFieldViewModel field in _tabs
                    .Values.SelectMany(f => f)
                    .Where(f => f.Choices.Any(c => c.IsUserArrowEntry))
            )
            {
                field.SetChoices(arrows);
            }
        }

        /// <summary>The picture of an entry of the Symbol list, as AutoCAD's list shows it; a user arrow from its block copied alone.</summary>
        private BitmapSource ArrowPicture(string name) =>
            CadStylePreview.ArrowheadEntry(name, () => _document.Database, "MultileaderStyle");

        private IReadOnlyList<MLeaderChoice> TextStyleChoices() =>
            CadTextStyleEditor.Styles(_document.Database).Select(s => new MLeaderChoice(s.Name, s.Name)).ToList();

        private static IReadOnlyList<MLeaderChoice> Angles() =>
            C(
                "0",
                DxfAngleConstraint.DegreesAny,
                "15",
                DxfAngleConstraint.Degrees015,
                "30",
                DxfAngleConstraint.Degrees030,
                "45",
                DxfAngleConstraint.Degrees045,
                "60",
                DxfAngleConstraint.Degrees060,
                "90",
                DxfAngleConstraint.Degrees090
            );

        private static IReadOnlyList<MLeaderChoice> SideAttachments() =>
            Enumerable
                .Range(0, 9)
                .Select(i => new MLeaderChoice(Attachment((DxfTextAttachmentType)i), (DxfTextAttachmentType)i))
                .ToList();

        private static string Attachment(DxfTextAttachmentType type) => CadProperties.MLeaderAttachmentText(type);

        // Attachment's words in small letters, for a sentence: a text put in small letters loses its source.
        private static string InSentence(DxfTextAttachmentType type)
        {
            switch (Attachment(type))
            {
                case "Top of top line":
                    return CadTexts.Get("ui.mleader-style.top-of-top-line");
                case "Middle of top line":
                    return CadTexts.Get("ui.mleader-style.middle-of-top-line");
                case "Middle of multi-line text":
                    return CadTexts.Get("ui.mleader-style.middle-of-multi-line-text");
                case "Middle of bottom line":
                    return CadTexts.Get("ui.mleader-style.middle-of-bottom-line");
                case "Bottom of bottom line":
                    return CadTexts.Get("ui.mleader-style.bottom-of-bottom-line");
                case "Bottom of top line":
                    return CadTexts.Get("ui.mleader-style.bottom-of-top-line");
                case "Underline top line":
                    return CadTexts.Get("ui.mleader-style.underline-top-line");
                case "Underline bottom line":
                    return CadTexts.Get("ui.mleader-style.underline-bottom-line");
                case "Underline all text":
                    return CadTexts.Get("ui.mleader-style.underline-all-text");
                case "Center Extents":
                    return CadTexts.Get("ui.mleader-style.center-extents-2");
                case "Insertion point":
                    return CadTexts.Get("ui.mleader-style.insertion-point-2");
                case "Overline and center":
                    return CadTexts.Get("ui.mleader-style.overline-and-center-2");
                case "Underline and center":
                    return CadTexts.Get("ui.mleader-style.underline-and-center-2");
                default:
                    return Attachment(type).ToLowerInvariant();
            }
        }

        private static string LeaderWord(DxfLeaderType type) =>
            type == DxfLeaderType.SplineLeader ? CadTexts.Get("ui.mleader-style.spline-2")
            : type == DxfLeaderType.InVisibleLeader ? CadTexts.Get("ui.mleader-style.no")
            : CadTexts.Get("ui.mleader-style.straight-2");

        private static string N(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        private bool Horizontal => _settings.AttachmentDirection == DxfTextAttachmentDirection.AttachmentHorizontal;

        private bool Words => _settings.ContentType == DxfContentType.MTextContent;

        private bool Blocks => _settings.ContentType == DxfContentType.BlockContent;

        /// <summary>The blocks of the drawing a style of block content can point to: named, no layout's, no reference's, in ordinal order, letters of either case alike first.</summary>
        private List<string> BlockNames()
        {
            var names = new List<string>();

            foreach (DxfBlockTableRecord block in _document.Database.BlockTable)
            {
                if (
                    !block.IsLayout
                    && !block.IsAnonymous
                    && !block.Name.StartsWith("*", StringComparison.Ordinal)
                    && !block.IsFromExternalReference
                    && !block.IsDependent
                )
                {
                    names.Add(block.Name);
                }
            }

            names.Sort(
                (a, b) =>
                {
                    int byName = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    return byName != 0 ? byName : string.CompareOrdinal(a, b);
                }
            );
            return names;
        }

        /// <summary>The content type set, a style turned to block content given the first block of the drawing where it names none.</summary>
        private void SetContentType(DxfContentType type)
        {
            _settings.ContentType = type;

            if (type == DxfContentType.BlockContent && string.IsNullOrEmpty(_settings.BlockName))
            {
                _settings.BlockName = BlockNames().FirstOrDefault() ?? string.Empty;
            }
        }

        /// <summary>The fields of the three tabs, in the design's order and words.</summary>
        private void BuildTabs()
        {
            CadMLeaderStyleSettings s = _settings;
            _tabs["Leader Format"] = new[]
            {
                Header(CadTexts.Get("ui.mleader-style.general")),
                Field(
                    MLeaderFieldKind.Choice,
                    CadTexts.Get("ui.mleader-style.type"),
                    () => s.LeaderType,
                    v => s.LeaderType = (DxfLeaderType)v,
                    C(
                        CadTexts.Get("ui.mleader-style.straight"),
                        DxfLeaderType.StraightLeader,
                        CadTexts.Get("ui.mleader-style.spline"),
                        DxfLeaderType.SplineLeader,
                        CadTexts.Get("ui.mleader-style.none"),
                        DxfLeaderType.InVisibleLeader
                    )
                ),
                Field(
                    MLeaderFieldKind.Choice,
                    CadTexts.Get("ui.mleader-style.color"),
                    () => s.LeaderColor,
                    v => s.LeaderColor = (DxfColor)v,
                    Colours(s.LeaderColor)
                ),
                Field(
                    MLeaderFieldKind.Choice,
                    CadTexts.Get("ui.mleader-style.linetype"),
                    () => s.LeaderLinetype,
                    v => s.LeaderLinetype = (string)v,
                    Linetypes()
                ),
                Field(
                    MLeaderFieldKind.Choice,
                    CadTexts.Get("ui.mleader-style.lineweight"),
                    () => s.LeaderLineweight,
                    v => s.LeaderLineweight = (DxfLineWeight)v,
                    Weights()
                ),
                Header(CadTexts.Get("ui.mleader-style.arrowhead")),
                Field(
                    MLeaderFieldKind.Choice,
                    CadTexts.Get("ui.mleader-style.symbol"),
                    () => s.Arrowhead,
                    SetArrowhead,
                    Arrows()
                ),
                Field(
                    MLeaderFieldKind.Number,
                    CadTexts.Get("ui.mleader-style.size"),
                    () => s.ArrowSize,
                    v => s.ArrowSize = (double)v
                ),
                Header(CadTexts.Get("ui.mleader-style.leader-break")),
                Field(
                    MLeaderFieldKind.Number,
                    CadTexts.Get("ui.mleader-style.break-size"),
                    () => s.BreakSize,
                    v => s.BreakSize = (double)v
                ),
            };

            _tabs["Leader Structure"] = new[]
            {
                Header(CadTexts.Get("ui.mleader-style.constraints")),
                Field(
                        MLeaderFieldKind.Number,
                        CadTexts.Get("ui.mleader-style.maximum-leader-points"),
                        () => s.MaxLeaderPoints == 0 ? 2 : s.MaxLeaderPoints,
                        v =>
                        {
                            double rounded = Math.Round((double)v);
                            s.MaxLeaderPoints =
                                rounded >= int.MaxValue ? int.MaxValue
                                : rounded <= 2.0 ? 2
                                : (int)rounded;
                        }
                    )
                    .Checked(
                        () => s.MaxLeaderPoints != 0,
                        on => s.MaxLeaderPoints = on ? 2 : 0,
                        () => s.MaxLeaderPoints != 0
                    ),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.first-segment-angle"),
                        () => s.FirstSegmentAngle,
                        v => s.FirstSegmentAngle = (DxfAngleConstraint)v,
                        Angles()
                    )
                    .Checked(
                        () => s.FirstSegmentAngle != DxfAngleConstraint.DegreesAny,
                        on => s.FirstSegmentAngle = on ? DxfAngleConstraint.Degrees015 : DxfAngleConstraint.DegreesAny,
                        () => s.FirstSegmentAngle != DxfAngleConstraint.DegreesAny
                    ),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.second-segment-angle"),
                        () => s.SecondSegmentAngle,
                        v => s.SecondSegmentAngle = (DxfAngleConstraint)v,
                        Angles()
                    )
                    .Checked(
                        () => s.SecondSegmentAngle != DxfAngleConstraint.DegreesAny,
                        on => s.SecondSegmentAngle = on ? DxfAngleConstraint.Degrees015 : DxfAngleConstraint.DegreesAny,
                        () => s.SecondSegmentAngle != DxfAngleConstraint.DegreesAny
                    ),
                Header(CadTexts.Get("ui.mleader-style.landing-settings")),
                Flag(CadTexts.Get("ui.mleader-style.automatically-include-landing"))
                    .Checked(() => s.IncludeLanding, on => s.IncludeLanding = on),
                Field(
                        MLeaderFieldKind.Number,
                        CadTexts.Get("ui.mleader-style.set-landing-distance"),
                        () => s.LandingDistance,
                        v => s.LandingDistance = (double)v
                    )
                    .Checked(
                        () => s.SetLandingDistance,
                        on => s.SetLandingDistance = on,
                        () => s.SetLandingDistance && s.IncludeLanding,
                        () => s.IncludeLanding
                    ),
                Header(CadTexts.Get("ui.mleader-style.scale")),
                Flag(CadTexts.Get("ui.mleader-style.annotative")).Checked(() => s.Annotative, on => s.Annotative = on),
                // Both greyed while Annotative is ticked, as AutoCAD 2021's dialog greys them.
                Flag(CadTexts.Get("ui.mleader-style.scale-multileaders-to-layout"))
                    .Paired("mlscale", () => s.Scale == 0.0, () => s.Scale = 0.0, null, () => !s.Annotative),
                Field(
                        MLeaderFieldKind.Number,
                        CadTexts.Get("ui.mleader-style.specify-scale"),
                        () => s.Scale == 0.0 ? 1.0 : s.Scale,
                        v => s.Scale = (double)v > 0.0 ? (double)v : s.Scale
                    )
                    .Paired(
                        "mlscale",
                        () => s.Scale != 0.0,
                        () => s.Scale = Original.Scale > 0.0 ? Original.Scale : 1.0,
                        () => s.Scale != 0.0 && !s.Annotative,
                        () => !s.Annotative
                    ),
            };

            _tabs["Content"] = new[]
            {
                Header(CadTexts.Get("ui.mleader-style.multileader-type")),
                Field(
                    MLeaderFieldKind.Choice,
                    CadTexts.Get("ui.mleader-style.type"),
                    () => s.ContentType,
                    v => SetContentType((DxfContentType)v),
                    new[]
                    {
                        new MLeaderChoice(CadTexts.Get("ui.mleader-style.mtext"), DxfContentType.MTextContent),
                        new MLeaderChoice(CadTexts.Get("ui.mleader-style.block"), DxfContentType.BlockContent),
                        new MLeaderChoice(CadTexts.Get("ui.mleader-style.none"), DxfContentType.NoneContent),
                    }
                ),
                Header(CadTexts.Get("ui.mleader-style.block-options")).ShownWhen(() => Blocks),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.source-block"),
                        () => s.BlockName,
                        v => s.BlockName = (string)v,
                        BlockNames().Select(n => new MLeaderChoice(n, n)).ToList()
                    )
                    .ShownWhen(() => Blocks),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.attachment"),
                        () => s.BlockConnection,
                        v => s.BlockConnection = (DxfBlockConnectionType)v,
                        C(
                            CadTexts.Get("ui.mleader-style.center-extents"),
                            DxfBlockConnectionType.ConnectExtents,
                            CadTexts.Get("ui.mleader-style.insertion-point"),
                            DxfBlockConnectionType.ConnectBase
                        )
                    )
                    .ShownWhen(() => Blocks),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.color"),
                        () => s.BlockColor,
                        v => s.BlockColor = (DxfColor)v,
                        Colours(s.BlockColor)
                    )
                    .ShownWhen(() => Blocks),
                Field(
                        MLeaderFieldKind.Number,
                        CadTexts.Get("ui.mleader-style.scale"),
                        () => s.BlockScale,
                        v => s.BlockScale = (double)v
                    )
                    .ShownWhen(() => Blocks),
                Header(CadTexts.Get("ui.mleader-style.text-options")),
                Field(
                        MLeaderFieldKind.Text,
                        CadTexts.Get("ui.mleader-style.default-text"),
                        () => s.DefaultText,
                        v => s.DefaultText = (string)v
                    )
                    .When(() => Words)
                    .WithMore("text"),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.text-style"),
                        () => s.TextStyle,
                        v => s.TextStyle = (string)v,
                        TextStyleChoices()
                    )
                    .When(() => Words)
                    .WithMore("textstyle"),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.text-angle"),
                        () => s.TextAngle,
                        v => s.TextAngle = (DxfTextAngleType)v,
                        C(
                            CadTexts.Get("ui.mleader-style.insert-angle"),
                            DxfTextAngleType.InsertAngle,
                            CadTexts.Get("ui.mleader-style.keep-horizontal"),
                            DxfTextAngleType.HorizontalAngle,
                            CadTexts.Get("ui.mleader-style.always-right-reading"),
                            DxfTextAngleType.AlwaysRightReadingAngle
                        )
                    )
                    .When(() => Words),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.text-color"),
                        () => s.TextColor,
                        v => s.TextColor = (DxfColor)v,
                        Colours(s.TextColor)
                    )
                    .When(() => Words),
                Field(
                        MLeaderFieldKind.Number,
                        CadTexts.Get("ui.mleader-style.text-height"),
                        () => s.TextHeight,
                        v => s.TextHeight = (double)v
                    )
                    .When(() => Words),
                Flag(CadTexts.Get("ui.mleader-style.always-left-justify"))
                    .Checked(() => s.AlwaysLeftJustify, on => s.AlwaysLeftJustify = on, null, () => Words),
                Flag(CadTexts.Get("ui.mleader-style.frame-text"))
                    .Checked(() => s.FrameText, on => s.FrameText = on, null, () => Words),
                Header(CadTexts.Get("ui.mleader-style.leader-connection")),
                Flag(CadTexts.Get("ui.mleader-style.horizontal-attachment"))
                    .Paired(
                        "mlconn",
                        () => Horizontal,
                        () => s.AttachmentDirection = DxfTextAttachmentDirection.AttachmentHorizontal,
                        () => Words
                    ),
                Flag(CadTexts.Get("ui.mleader-style.vertical-attachment"))
                    .Paired(
                        "mlconn",
                        () => !Horizontal,
                        () => s.AttachmentDirection = DxfTextAttachmentDirection.AttachmentVertical,
                        () => Words
                    ),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.left-attachment"),
                        () => s.LeftAttachment,
                        v => s.LeftAttachment = (DxfTextAttachmentType)v,
                        SideAttachments()
                    )
                    .When(() => Words)
                    .ShownWhen(() => Horizontal),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.right-attachment"),
                        () => s.RightAttachment,
                        v => s.RightAttachment = (DxfTextAttachmentType)v,
                        SideAttachments()
                    )
                    .When(() => Words)
                    .ShownWhen(() => Horizontal),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.top-attachment"),
                        () => s.TopAttachment,
                        v => s.TopAttachment = (DxfTextAttachmentType)v,
                        C(
                            CadTexts.Get("ui.mleader-style.center"),
                            DxfTextAttachmentType.AttachmentCenter,
                            CadTexts.Get("ui.mleader-style.overline-and-center"),
                            DxfTextAttachmentType.AttachmentLinedCenter
                        )
                    )
                    .When(() => Words)
                    .ShownWhen(() => !Horizontal),
                Field(
                        MLeaderFieldKind.Choice,
                        CadTexts.Get("ui.mleader-style.bottom-attachment"),
                        () => s.BottomAttachment,
                        v => s.BottomAttachment = (DxfTextAttachmentType)v,
                        C(
                            CadTexts.Get("ui.mleader-style.center"),
                            DxfTextAttachmentType.AttachmentCenter,
                            CadTexts.Get("ui.mleader-style.underline-and-center"),
                            DxfTextAttachmentType.AttachmentLinedCenter
                        )
                    )
                    .When(() => Words)
                    .ShownWhen(() => !Horizontal),
                Field(
                        MLeaderFieldKind.Number,
                        CadTexts.Get("ui.mleader-style.landing-gap"),
                        () => s.LandingGap,
                        v => s.LandingGap = (double)v
                    )
                    .When(() => Words),
                Flag(CadTexts.Get("ui.mleader-style.extend-leader-to-text"))
                    .Checked(
                        () => s.ExtendLeaderToText,
                        on => s.ExtendLeaderToText = on,
                        null,
                        () => Words && _extendable
                    ),
            };
        }

        /// <summary>The description of a tab, in the design's words, from the values set.</summary>
        private string Describe(string tab)
        {
            CadMLeaderStyleSettings s = _settings;
            string name = StyleName;

            switch (tab)
            {
                case "Leader Format":
                    string colour = Colours(s.LeaderColor)
                        .FirstOrDefault(c => MLeaderFieldViewModel.SameColour((DxfColor)c.Value, s.LeaderColor))
                        ?.Label
                        ?? "ByBlock";
                    return CadTexts.Format(
                        "ui.mleader-style.leader-arrow-break",
                        name,
                        LeaderWord(s.LeaderType),
                        colour,
                        DimStyleManagerViewModel.ArrowWords(s.Arrowhead),
                        N(s.ArrowSize),
                        N(s.BreakSize)
                    );
                case "Leader Structure":
                    string points =
                        s.MaxLeaderPoints == 0
                            ? CadTexts.Get("ui.mleader-style.any-number-of-leader-points")
                            : CadTexts.Format(
                                "ui.mleader-style.at-most-leader-points",
                                s.MaxLeaderPoints.ToString(CultureInfo.InvariantCulture)
                            );
                    string angles =
                        s.FirstSegmentAngle == DxfAngleConstraint.DegreesAny
                        && s.SecondSegmentAngle == DxfAngleConstraint.DegreesAny
                            ? CadTexts.Get("ui.mleader-style.no-angle-constraints")
                            : CadTexts.Get("ui.mleader-style.angle-constraints");
                    string landing =
                        !s.IncludeLanding ? CadTexts.Get("ui.mleader-style.no-landing")
                        : s.SetLandingDistance
                            ? CadTexts.Format("ui.mleader-style.landing-included", N(s.LandingDistance))
                        : CadTexts.Get("ui.mleader-style.landing-included-2");
                    return s.Scale == 0.0
                        ? CadTexts.Format(
                            "ui.mleader-style.describe-structure-to-layout",
                            name,
                            points,
                            angles,
                            landing
                        )
                        : CadTexts.Format(
                            "ui.mleader-style.describe-structure-scale",
                            name,
                            points,
                            angles,
                            landing,
                            N(s.Scale)
                        );
                default:
                    if (!Words)
                    {
                        return s.ContentType == DxfContentType.NoneContent
                            ? CadTexts.Format("ui.mleader-style.describe-no-content", name)
                            : CadTexts.Format("ui.mleader-style.describe-a-block", name);
                    }

                    string kept =
                        s.TextAngle == DxfTextAngleType.HorizontalAngle
                            ? CadTexts.Get("ui.mleader-style.kept-horizontal")
                        : s.TextAngle == DxfTextAngleType.InsertAngle
                            ? CadTexts.Get("ui.mleader-style.at-the-insert-angle")
                        : CadTexts.Get("ui.mleader-style.always-right-reading-2");
                    string attached = Horizontal
                        ? (
                            s.LeftAttachment == s.RightAttachment
                                ? CadTexts.Format(
                                    "ui.mleader-style.attached-at-the-both-sides",
                                    InSentence(s.LeftAttachment)
                                )
                                : CadTexts.Format(
                                    "ui.mleader-style.attached-at-the-and-the",
                                    InSentence(s.LeftAttachment),
                                    InSentence(s.RightAttachment)
                                )
                        )
                        : CadTexts.Get("ui.mleader-style.attached-at-the-top-and-bottom");
                    return CadTexts.Format(
                        "ui.mleader-style.mtext-in-gap",
                        name,
                        N(s.TextHeight),
                        s.TextStyle,
                        kept,
                        attached,
                        N(s.LandingGap)
                    );
            }
        }
    }

    /// <summary>A tab's chip of the Modify Multileader Style dialog: its name, checked while it is shown.</summary>
    public sealed class MLeaderTabViewModel : ObservableObject
    {
        private readonly MLeaderStyleEditViewModel _dialog;

        internal MLeaderTabViewModel(MLeaderStyleEditViewModel dialog, string name)
        {
            _dialog = dialog;
            Name = name;
        }

        /// <summary>Gets the tab's name, as "Leader Structure".</summary>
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
}
