using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A line of the tree of Hidden Message Settings: a group of messages (Command Line, Fonts, Layer, Multiline Text), or one message
    /// of the app that can be hidden. A message ticked is asked each time; unticked it is hidden, and the answer kept for it is
    /// shown beside it.
    /// </summary>
    public sealed class HiddenMessageNode : ObservableObject
    {
        private readonly HiddenMessagesViewModel _owner;
        private readonly Func<bool> _isAsked;
        private readonly Action<bool> _setAsked;
        private readonly Func<string> _answer;
        private readonly bool _canClear;
        private IReadOnlyList<HiddenMessageNode> _shown = Array.Empty<HiddenMessageNode>();
        private bool _selected;
        private bool _expanded = true;

        internal HiddenMessageNode(
            HiddenMessagesViewModel owner,
            string title,
            IReadOnlyList<HiddenMessageNode> children
        )
        {
            _owner = owner;
            Title = title;
            Children = children;
            _shown = children;
            PreviewButtons = Array.Empty<string>();
        }

        internal HiddenMessageNode(
            HiddenMessagesViewModel owner,
            string title,
            Func<bool> isAsked,
            Action<bool> setAsked,
            Func<string> answer,
            bool canClear,
            string previewTitle,
            string previewInstruction,
            string previewDetail,
            IReadOnlyList<string> previewButtons,
            string previewCheck
        )
        {
            _owner = owner;
            Title = title;
            Children = Array.Empty<HiddenMessageNode>();
            _isAsked = isAsked;
            _setAsked = setAsked;
            _answer = answer;
            _canClear = canClear;
            PreviewTitle = previewTitle;
            PreviewInstruction = previewInstruction;
            PreviewDetail = previewDetail;
            PreviewButtons = previewButtons;
            PreviewCheck = previewCheck;
        }

        /// <summary>Gets the words of the line: "Command Line" for a group, "Close Window" for its message.</summary>
        public string Title { get; }

        /// <summary>Gets the group this line is in; null for a group.</summary>
        public HiddenMessageNode Group { get; internal set; }

        /// <summary>Gets the messages of a group, in order; none for a message.</summary>
        public IReadOnlyList<HiddenMessageNode> Children { get; }

        /// <summary>Gets the messages of a group that the search leaves in, in order: all of them for a search that names the group or nothing.</summary>
        public IReadOnlyList<HiddenMessageNode> ShownChildren => _shown;

        /// <summary>Gets whether the line is a group of messages.</summary>
        public bool IsGroup => _isAsked == null;

        /// <summary>
        /// Gets or sets whether the message is asked: true for a message that is shown each time. Setting a message to false hides
        /// it; it cannot be done to the message of the MTEXT editor, whose answer there is nothing to choose (Yes or No), and
        /// is left asked. A group is true when every message of it is, false when none is, null between; setting it sets them.
        /// </summary>
        public bool? IsChecked
        {
            get
            {
                if (!IsGroup)
                {
                    return _isAsked();
                }

                int asked = Children.Count(c => c.IsChecked == true);
                return asked == Children.Count ? true
                    : asked == 0 ? false
                    : (bool?)null;
            }
            set
            {
                if (IsGroup)
                {
                    foreach (HiddenMessageNode child in Children)
                    {
                        child.IsChecked = value ?? true;
                    }
                }
                else if ((value ?? true) || _canClear)
                {
                    _setAsked(value ?? true);
                }

                _owner.RaiseChecks();
            }
        }

        /// <summary>Gets the answer kept for a message that is hidden, as "hidden: always Yes"; empty for a message that is asked and for a group.</summary>
        public string Detail =>
            IsGroup || _isAsked() ? string.Empty : CadTexts.Format("ui.hidden-messages.hidden", _answer());

        /// <summary>Gets or sets whether the line is the one chosen; choosing a message shows it in the preview.</summary>
        public bool IsSelected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value) && value && !IsGroup)
                {
                    _owner.Choose(this);
                }
            }
        }

        /// <summary>Gets or sets whether the children of a group are shown in the tree.</summary>
        public bool IsExpanded
        {
            get => _expanded;
            set => Set(ref _expanded, value);
        }

        /// <summary>Gets the title of the window the message is shown in, as "Multiline Text - Unsaved Changes".</summary>
        public string PreviewTitle { get; }

        /// <summary>Gets the question the message asks.</summary>
        public string PreviewInstruction { get; }

        /// <summary>Gets the line under the question; empty where the message has none.</summary>
        public string PreviewDetail { get; }

        /// <summary>Gets the buttons of the message, as "Yes", "No", "Cancel".</summary>
        public IReadOnlyList<string> PreviewButtons { get; }

        /// <summary>Gets the words of the check box that hides the message.</summary>
        public string PreviewCheck { get; }

        /// <summary>Gets whether the check box of the message previewed is ticked: it is while the message is hidden, as the box in the message itself is once it was ticked.</summary>
        public bool PreviewCheckIsOn => !IsGroup && !_isAsked();

        internal void SetShown(string search)
        {
            if (!IsGroup)
            {
                return;
            }

            // The words searched are those read on the screen.
            bool Has(string title) =>
                CadUiLanguage.Show(title).IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
            bool groupMatches = search.Length == 0 || Has(Title);
            _shown = Children.Where(c => groupMatches || Has(c.Title)).ToList();
            Raise(nameof(ShownChildren));
        }

        internal void RaiseChecked()
        {
            Raise(nameof(IsChecked));
            Raise(nameof(Detail));
            Raise(nameof(PreviewCheckIsOn));
        }

        /// <inheritdoc/>
        public override string ToString() => Title;
    }

    /// <summary>
    /// Hidden Message Settings, as AutoCAD 2021's dialog of Options' System tab: a search box, the messages of the app that can be
    /// hidden in a tree (Command Line &gt; Close Window, Fonts &gt; Missing SHX files, Layer &gt; Current Layer Off, Multiline Text &gt; Unsaved Changes), each
    /// with a check box that is ticked while the message is asked, and a preview of the message chosen. It edits the settings
    /// Options is editing, which keep what was chosen until Apply or OK and give it back on Cancel.
    /// </summary>
    public sealed class HiddenMessagesViewModel : ObservableObject
    {
        private readonly GlobalSettings _settings;
        private readonly List<HiddenMessageNode> _groups = new List<HiddenMessageNode>();
        private HiddenMessageNode _chosen;
        private string _search = string.Empty;

        /// <summary>Makes the dialog's logic over the settings Options is editing.</summary>
        /// <param name="settings">The settings; the answers kept are read from them and written into them.</param>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public HiddenMessagesViewModel(GlobalSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            HiddenMessageNode closeWindow = Message(
                CadTexts.Get("ui.hidden-messages.close-window"),
                () => _settings.AskBeforeHidingCommandLine,
                v => _settings.AskBeforeHidingCommandLine = v,
                () => CadTexts.Get("ui.hidden-messages.the-command-line-closes-without-asking"),
                true,
                CadTexts.Get("ui.hidden-messages.command-line-close-window"),
                CadTexts.Get("ui.hidden-messages.do-you-want-to-close-the"),
                CadTexts.Get("ui.hidden-messages.to-show-it-again-press-ctrl"),
                new[] { CadTexts.Get("ui.hidden-messages.yes"), CadTexts.Get("ui.hidden-messages.no") },
                CadTexts.Get("ui.hidden-messages.do-not-show-this-message-again")
            );
            HiddenMessageNode missingShx = Message(
                CadTexts.Get("ui.hidden-messages.missing-shx-files-missing-fonts"),
                () => _settings.ShowMissingShxDialog,
                v => _settings.ShowMissingShxDialog = v,
                () => CadTexts.Get("ui.hidden-messages.the-dialog-is-not-shown-on"),
                true,
                CadTexts.Get("ui.hidden-messages.missing-shx-files"),
                CadTexts.Get("ui.hidden-messages.specify-a-replacement-for-each-shx"),
                CadTexts.Get("ui.hidden-messages.pick-a-font-for-each-row"),
                new[] { CadTexts.Get("ui.hidden-messages.ok"), CadTexts.Get("ui.hidden-messages.cancel") },
                CadTexts.Get("ui.hidden-messages.do-not-show-again")
            );
            HiddenMessageNode unsaved = Message(
                CadTexts.Get("ui.hidden-messages.unsaved-changes"),
                () => _settings.MTextUnsavedChanges == "Ask",
                v => _settings.MTextUnsavedChanges = "Ask",
                () =>
                    CadTexts.Format(
                        "ui.hidden-messages.always",
                        _settings.MTextUnsavedChanges == "Yes" ? CadTexts.Get("ui.hidden-messages.yes")
                            : _settings.MTextUnsavedChanges == "No" ? CadTexts.Get("ui.hidden-messages.no")
                            : _settings.MTextUnsavedChanges
                    ),
                false,
                CadTexts.Get("ui.hidden-messages.multiline-text-unsaved-changes"),
                CadTexts.Get("ui.hidden-messages.do-you-want-to-save-your"),
                string.Empty,
                new[]
                {
                    CadTexts.Get("ui.hidden-messages.yes"),
                    CadTexts.Get("ui.hidden-messages.no"),
                    CadTexts.Get("ui.hidden-messages.cancel"),
                },
                CadTexts.Get("ui.hidden-messages.always-perform-my-current-choice")
            );
            HiddenMessageNode currentOff = Message(
                CadTexts.Get("ui.hidden-messages.current-layer-off"),
                () => _settings.CurrentLayerOff == "Ask",
                v => _settings.CurrentLayerOff = "Ask",
                () =>
                    _settings.CurrentLayerOff == "Yes"
                        ? CadTexts.Get("ui.hidden-messages.always-turn-the-current-layer-off")
                        : CadTexts.Get("ui.hidden-messages.always-keep-the-current-layer-on"),
                false,
                CadTexts.Get("ui.hidden-messages.layer-current-layer-off"),
                CadTexts.Get("ui.hidden-messages.the-current-layer-will-be-turned"),
                string.Empty,
                new[]
                {
                    CadTexts.Get("ui.hidden-messages.turn-the-current-layer-off"),
                    CadTexts.Get("ui.hidden-messages.keep-the-current-layer-on"),
                },
                CadTexts.Get("ui.hidden-messages.always-perform-my-current-choice")
            );
            Group(CadTexts.Get("ui.hidden-messages.command-line"), closeWindow);
            Group(CadTexts.Get("ui.hidden-messages.fonts"), missingShx);
            Group(CadTexts.Get("ui.hidden-messages.layer"), currentOff);
            Group(CadTexts.Get("ui.hidden-messages.multiline-text"), unsaved);
            _chosen = Messages.FirstOrDefault(m => m.IsChecked == false) ?? Messages.First();
            _chosen.IsSelected = true;
        }

        /// <summary>Gets the groups of messages the search leaves in, in their order.</summary>
        public IReadOnlyList<HiddenMessageNode> Groups =>
            string.IsNullOrEmpty(_search) ? _groups : _groups.Where(g => g.ShownChildren.Count > 0).ToList();

        /// <summary>Gets the messages, group by group, whatever the search.</summary>
        public IReadOnlyList<HiddenMessageNode> Messages => _groups.SelectMany(g => g.Children).ToList();

        /// <summary>Gets or sets the words the tree is narrowed to: a message or a group that has them in its title stays, the others go; empty for all.</summary>
        public string Search
        {
            get => _search;
            set
            {
                if (Set(ref _search, (value ?? string.Empty).Trim()))
                {
                    foreach (HiddenMessageNode group in _groups)
                    {
                        group.SetShown(_search);
                    }

                    Raise(nameof(Groups));
                    Raise(nameof(HasNoMatch));
                }
            }
        }

        /// <summary>Gets whether the search leaves no message in.</summary>
        public bool HasNoMatch => Groups.Count == 0;

        /// <summary>Gets the message chosen, shown in the preview; never null.</summary>
        public HiddenMessageNode Chosen => _chosen;

        /// <summary>Gets whether the check box of the message previewed is ticked: it is while the message is hidden, as the box in the message itself is once it was ticked.</summary>
        public bool PreviewCheckIsOn => _chosen.PreviewCheckIsOn;

        internal void Choose(HiddenMessageNode message)
        {
            if (message != null && ReferenceEquals(message, _chosen) == false)
            {
                _chosen = message;
                Raise(nameof(Chosen));
                Raise(nameof(PreviewCheckIsOn));
            }
        }

        internal void RaiseChecks()
        {
            foreach (HiddenMessageNode group in _groups)
            {
                group.RaiseChecked();

                foreach (HiddenMessageNode message in group.Children)
                {
                    message.RaiseChecked();
                }
            }

            Raise(nameof(PreviewCheckIsOn));
        }

        private HiddenMessageNode Message(
            string title,
            Func<bool> isAsked,
            Action<bool> setAsked,
            Func<string> answer,
            bool canClear,
            string previewTitle,
            string previewInstruction,
            string previewDetail,
            IReadOnlyList<string> buttons,
            string check
        ) =>
            new HiddenMessageNode(
                this,
                title,
                isAsked,
                setAsked,
                answer,
                canClear,
                previewTitle,
                previewInstruction,
                previewDetail,
                buttons,
                check
            );

        private void Group(string title, HiddenMessageNode message)
        {
            var group = new HiddenMessageNode(this, title, new[] { message });
            message.Group = group;
            _groups.Add(group);
        }
    }

    /// <summary>
    /// Right-Click Customization, as AutoCAD 2021's dialog of Options' User Preferences tab: whether a right-click held a short
    /// time is Enter and a longer one the shortcut menu (SHORTCUTMENU's 16, with SHORTCUTMENUDURATION in milliseconds), and what a
    /// right-click means with nothing selected (Default Mode, SHORTCUTMENU's 1), with objects selected (Edit Mode, 2) and while
    /// a command runs (Command Mode, 4 and 8). It edits the settings Options is editing.
    /// </summary>
    public sealed class RightClickViewModel : ObservableObject
    {
        private readonly GlobalSettings _settings;
        private string _durationText;
        private string _error = string.Empty;

        /// <summary>Makes the dialog's logic over the settings Options is editing.</summary>
        /// <param name="settings">The settings; SHORTCUTMENU and SHORTCUTMENUDURATION are read from them and written into them.</param>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public RightClickViewModel(GlobalSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _durationText = _settings.ShortcutMenuDuration.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Gets or sets whether a right-click shorter than <see cref="DurationText"/> is Enter and a longer one the shortcut menu (SHORTCUTMENU's 16).</summary>
        public bool TimeSensitive
        {
            get => Has(16);
            set
            {
                Put(16, value);
                Raise(nameof(IsDurationEnabled));
            }
        }

        /// <summary>Gets whether the duration can be typed: only with time-sensitive right-click on.</summary>
        public bool IsDurationEnabled => TimeSensitive;

        /// <summary>Gets or sets the milliseconds a right-click is held for the shortcut menu, 100 to 10000; a text that is not one is said in <see cref="Error"/> and not taken.</summary>
        public string DurationText
        {
            get => _durationText;
            set
            {
                _durationText = value ?? string.Empty;

                if (
                    int.TryParse(_durationText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ms)
                    && ms >= GlobalSettings.ShortcutMenuDurationLeast
                    && ms <= GlobalSettings.ShortcutMenuDurationMost
                )
                {
                    _settings.ShortcutMenuDuration = ms;
                    Error = string.Empty;
                }
                else
                {
                    Error = CadTexts.Format(
                        "ui.right-click.duration-from-to",
                        GlobalSettings.ShortcutMenuDurationLeast.ToString(CultureInfo.InvariantCulture),
                        GlobalSettings.ShortcutMenuDurationMost.ToString(CultureInfo.InvariantCulture)
                    );
                }

                Raise(nameof(DurationText));
            }
        }

        /// <summary>Gets why the duration typed is not taken; empty where it is.</summary>
        public string Error
        {
            get => _error;
            private set
            {
                if (Set(ref _error, value))
                {
                    Raise(nameof(HasError));
                    Raise(nameof(IsValid));
                }
            }
        }

        /// <summary>Gets whether the duration typed is not taken, so that Apply &amp; Close waits.</summary>
        public bool HasError => _error.Length > 0;

        /// <summary>Gets whether the duration typed is taken: the opposite of <see cref="HasError"/>.</summary>
        public bool IsValid => !HasError;

        /// <summary>Gets or sets whether a right-click with nothing selected shows the shortcut menu (SHORTCUTMENU's 1); false repeats the last command.</summary>
        public bool DefaultIsMenu
        {
            get => Has(1);
            set => Put(1, value);
        }

        /// <summary>Gets or sets whether a right-click with nothing selected repeats the last command; the opposite of <see cref="DefaultIsMenu"/>.</summary>
        public bool DefaultIsRepeat
        {
            get => !DefaultIsMenu;
            set => DefaultIsMenu = !value;
        }

        /// <summary>Gets or sets whether a right-click with objects selected shows the shortcut menu (SHORTCUTMENU's 2); false repeats the last command.</summary>
        public bool EditIsMenu
        {
            get => Has(2);
            set => Put(2, value);
        }

        /// <summary>Gets or sets whether a right-click with objects selected repeats the last command; the opposite of <see cref="EditIsMenu"/>.</summary>
        public bool EditIsRepeat
        {
            get => !EditIsMenu;
            set => EditIsMenu = !value;
        }

        /// <summary>Gets or sets whether a right-click while a command runs shows the shortcut menu always (SHORTCUTMENU's 4).</summary>
        public bool CommandIsMenuAlways
        {
            get => Has(4);
            set => PutCommand(value ? 4 : 0, value);
        }

        /// <summary>Gets or sets whether a right-click while a command runs shows the shortcut menu where the prompt has options (SHORTCUTMENU's 8, with the 4 clear).</summary>
        public bool CommandIsMenuWithOptions
        {
            get => !Has(4) && Has(8);
            set => PutCommand(value ? 8 : 0, value);
        }

        /// <summary>Gets or sets whether a right-click while a command runs is Enter (neither 4 nor 8).</summary>
        public bool CommandIsEnter
        {
            get => !Has(4) && !Has(8);
            set => PutCommand(0, value);
        }

        private bool Has(int bit) => (_settings.ShortcutMenu & bit) != 0;

        private void Put(int bit, bool on)
        {
            _settings.ShortcutMenu = on ? _settings.ShortcutMenu | bit : _settings.ShortcutMenu & ~bit;
            RaiseAll();
        }

        // Command Mode is one of three: Enter (neither bit), always (4) or with options (8).
        private void PutCommand(int bits, bool on)
        {
            if (on)
            {
                _settings.ShortcutMenu = (_settings.ShortcutMenu & ~12) | bits;
            }

            RaiseAll();
        }

        private void RaiseAll()
        {
            Raise(nameof(TimeSensitive));
            Raise(nameof(IsDurationEnabled));
            Raise(nameof(DefaultIsMenu));
            Raise(nameof(DefaultIsRepeat));
            Raise(nameof(EditIsMenu));
            Raise(nameof(EditIsRepeat));
            Raise(nameof(CommandIsMenuAlways));
            Raise(nameof(CommandIsMenuWithOptions));
            Raise(nameof(CommandIsEnter));
        }
    }

    /// <summary>
    /// Field Update Settings, as AutoCAD 2021's dialog of Options' User Preferences tab: the events at which the fields of the drawing
    /// are updated by themselves, as FIELDEVAL's bits: Open (1), Save (2), Plot (4), eTransmit (8) and Regen (16). FIELDEVAL is kept
    /// in the drawing, so the boxes are grey with no drawing open.
    /// </summary>
    public sealed class FieldUpdateViewModel : ObservableObject
    {
        private readonly Func<int> _get;
        private readonly Action<int> _set;

        internal FieldUpdateViewModel(Func<int> get, Action<int> set, bool isAvailable)
        {
            _get = get;
            _set = set;
            IsAvailable = isAvailable;
        }

        /// <summary>Gets whether the boxes can be changed: where a drawing is open.</summary>
        public bool IsAvailable { get; }

        /// <summary>Gets or sets whether fields are updated when the drawing is opened (FIELDEVAL's 1).</summary>
        public bool OnOpen
        {
            get => Has(1);
            set => Put(1, value);
        }

        /// <summary>Gets or sets whether fields are updated when the drawing is saved (FIELDEVAL's 2).</summary>
        public bool OnSave
        {
            get => Has(2);
            set => Put(2, value);
        }

        /// <summary>Gets or sets whether fields are updated when the drawing is plotted (FIELDEVAL's 4).</summary>
        public bool OnPlot
        {
            get => Has(4);
            set => Put(4, value);
        }

        /// <summary>Gets or sets whether fields are updated when the drawing is sent with eTransmit (FIELDEVAL's 8).</summary>
        public bool OnTransmit
        {
            get => Has(8);
            set => Put(8, value);
        }

        /// <summary>Gets or sets whether fields are updated when the drawing is regenerated (FIELDEVAL's 16).</summary>
        public bool OnRegen
        {
            get => Has(16);
            set => Put(16, value);
        }

        private bool Has(int bit) => (_get() & bit) != 0;

        private void Put(int bit, bool on)
        {
            _set(on ? _get() | bit : _get() & ~bit);
            Raise(nameof(OnOpen));
            Raise(nameof(OnSave));
            Raise(nameof(OnPlot));
            Raise(nameof(OnTransmit));
            Raise(nameof(OnRegen));
        }
    }

    /// <summary>One of the four colours of Grip Colors: a grip variable (GRIPCOLOR, GRIPHOVER, GRIPHOT or GRIPCONTOUR) kept as an index colour, 1 to 255.</summary>
    public sealed class GripColorItem : ObservableObject
    {
        // The names Drawing Window Colors lists them by, black aside.
        private static readonly string[] StandardNames = DrawingWindowColorsViewModel
            .NamedColors.Skip(1)
            .Select(c => c.Key)
            .ToArray();

        private readonly GlobalSettings _settings;
        private readonly string _variable;
        private readonly int _defaultIndex;
        private readonly int _defaultRgb;

        internal GripColorItem(string label, string variable, int defaultIndex, int defaultRgb, GlobalSettings settings)
        {
            Label = label;
            _variable = variable;
            _defaultIndex = defaultIndex;
            _defaultRgb = defaultRgb;
            _settings = settings;
        }

        /// <summary>The words of the last choice of the colour list: it opens Select Color.</summary>
        public static readonly string SelectColor = DrawingWindowColorsViewModel.SelectColor;

        /// <summary>Gets the words AutoCAD gives the colour: "Unselected grip color", "Hover grip color", "Selected grip color", "Grip contour color".</summary>
        public string Label { get; }

        /// <summary>Gets the name of the variable that keeps the colour.</summary>
        public string Variable => _variable;

        /// <summary>Gets or sets the index colour, 1 to 255.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the index is not from 1 to 255.</exception>
        public int Index
        {
            get => Math.Max(1, Math.Min(255, _settings.SavedWhole(_variable, _defaultIndex)));
            set
            {
                if (value < 1 || value > 255)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        value,
                        "A grip colour is an index from 1 to 255."
                    );
                }

                _settings.SavedVariables[_variable] = value.ToString(CultureInfo.InvariantCulture);
                Raise(nameof(Index));
                Raise(nameof(Rgb));
                Raise(nameof(ColorName));
                Raise(nameof(ColorOptions));
            }
        }

        /// <summary>Gets the colour as the canvas draws it, 0xRRGGBB: the default of the variable as the grips have always been drawn, else the index colour's.</summary>
        public int Rgb => GripShapes.ColorOf(Index, _defaultIndex, _defaultRgb);

        /// <summary>Gets the choices of the colour list: the colour now where it is none of the seven standard ones, the standard ones, then Select Color....</summary>
        public IReadOnlyList<string> ColorOptions =>
            (Index <= StandardNames.Length ? new string[0] : new[] { ColorName })
                .Concat(StandardNames)
                .Concat(new[] { SelectColor })
                .ToList();

        /// <summary>
        /// Gets or sets the colour by its words: the name of a standard colour (Red, Yellow, Green, Cyan, Blue, Magenta, White), "Color 150"
        /// for any other index, or Select Color..., which asks <see cref="PickIndex"/> and leaves the colour as it was where none is given.
        /// </summary>
        public string ColorName
        {
            get =>
                Index <= StandardNames.Length
                    ? StandardNames[Index - 1]
                    : CadTexts.Format("ui.grip-colors.color", Index.ToString(CultureInfo.InvariantCulture));
            set
            {
                if (value == null)
                {
                    return;
                }

                int standard = Array.IndexOf(StandardNames, value);

                if (string.Equals(value, SelectColor, StringComparison.Ordinal))
                {
                    int? picked = PickIndex?.Invoke(Index);

                    if (picked.HasValue)
                    {
                        Index = picked.Value;
                    }
                    else
                    {
                        Raise(nameof(ColorName));
                    }
                }
                else if (standard >= 0)
                {
                    Index = standard + 1;
                }
                else if (
                    value.StartsWith("Color ", StringComparison.Ordinal)
                    && int.TryParse(
                        value.Substring(6),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int typed
                    )
                    && typed >= 1
                    && typed <= 255
                )
                {
                    Index = typed;
                }
            }
        }

        /// <summary>Gets or sets how the window asks for an index colour of Select Color: given the index now, the index chosen, or null where it was cancelled.</summary>
        public Func<int, int?> PickIndex { get; set; }
    }

    /// <summary>
    /// Grip Colors, as AutoCAD 2021's dialog of Options' Selection tab: the colour of an unselected grip (GRIPCOLOR), of one the
    /// cursor rests on (GRIPHOVER), of a selected one (GRIPHOT) and of the grip's outline (GRIPCONTOUR). It writes only those four
    /// variables, which Options keeps until Apply or OK and gives back on Cancel; the colour of the settings' Grip stays what
    /// is drawn for an unselected grip of index 150.
    /// </summary>
    public sealed class GripColorsViewModel
    {
        /// <summary>Makes the dialog's logic over the settings Options is editing.</summary>
        /// <param name="settings">The settings; the four variables are read from them and written into them.</param>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public GripColorsViewModel(GlobalSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            Unselected = new GripColorItem(
                CadTexts.Get("ui.grip-colors.unselected-grip-color"),
                "GRIPCOLOR",
                150,
                settings.Grip,
                settings
            );
            Hover = new GripColorItem(
                CadTexts.Get("ui.grip-colors.hover-grip-color"),
                "GRIPHOVER",
                11,
                GripShapes.DefaultHoverRgb,
                settings
            );
            Selected = new GripColorItem(
                CadTexts.Get("ui.grip-colors.selected-grip-color"),
                "GRIPHOT",
                12,
                GripShapes.DefaultHotRgb,
                settings
            );
            Contour = new GripColorItem(
                CadTexts.Get("ui.grip-colors.grip-contour-color"),
                "GRIPCONTOUR",
                251,
                GripShapes.DefaultContourRgb,
                settings
            );
        }

        /// <summary>Gets the colour of a grip that is not selected (GRIPCOLOR, 150 by default).</summary>
        public GripColorItem Unselected { get; }

        /// <summary>Gets the colour of a grip the cursor rests on (GRIPHOVER, 11 by default).</summary>
        public GripColorItem Hover { get; }

        /// <summary>Gets the colour of a selected grip (GRIPHOT, 12 by default).</summary>
        public GripColorItem Selected { get; }

        /// <summary>Gets the colour of the outline of a grip (GRIPCONTOUR, 251 by default).</summary>
        public GripColorItem Contour { get; }

        /// <summary>Gets the four colours in the order of the dialog.</summary>
        public IReadOnlyList<GripColorItem> Items => new[] { Unselected, Hover, Selected, Contour };

        /// <summary>Sets how the window asks for an index colour of Select Color, for each of the four.</summary>
        /// <param name="pick">Given the index now, the index chosen, or null where it was cancelled.</param>
        public void UsePicker(Func<int, int?> pick)
        {
            foreach (GripColorItem item in Items)
            {
                item.PickIndex = pick;
            }
        }
    }
}
