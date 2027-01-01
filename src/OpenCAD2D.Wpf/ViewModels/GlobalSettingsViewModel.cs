using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>What a row of Global settings is.</summary>
    public enum GlobalSettingKind
    {
        /// <summary>A text typed.</summary>
        Text,

        /// <summary>A number typed, with its unit.</summary>
        Number,

        /// <summary>A switch.</summary>
        Toggle,

        /// <summary>A choice from a list.</summary>
        Choice,

        /// <summary>A colour: a swatch, its #RRGGBB typed, and named colours to choose from.</summary>
        Colour,

        /// <summary>Check boxes, each on or off.</summary>
        Checks,

        /// <summary>A value shown, not edited.</summary>
        Info,

        /// <summary>A font family: typed, or chosen from the families installed on Windows, each shown in its own face.</summary>
        Font,

        /// <summary>Radio buttons, one of them chosen: the value is the chosen one's name.</summary>
        Radios,

        /// <summary>A button that opens a dialog or runs a command.</summary>
        Button,
    }

    /// <summary>A check box of a row of Global settings, as a snap of Snap to.</summary>
    public sealed class GlobalSettingCheck : ObservableObject
    {
        private readonly Func<bool> _get;
        private readonly Action<bool> _set;

        internal GlobalSettingCheck(string name, Func<bool> get, Action<bool> set, string group = null)
        {
            Name = name;
            _get = get;
            _set = set;
            Group = group ?? string.Empty;
        }

        /// <summary>Gets its name.</summary>
        public string Name { get; }

        /// <summary>Gets the name of the set of radio buttons it is one of; empty for a check box.</summary>
        public string Group { get; }

        /// <summary>Gets or sets whether it is on.</summary>
        public bool IsOn
        {
            get => _get();
            set
            {
                _set(value);
                Raise(nameof(IsOn));
            }
        }
    }

    /// <summary>
    /// A row of Global settings, read from and written to the settings being edited: a value the settings refuse shows why
    /// and is not taken.
    /// </summary>
    public sealed class GlobalSettingRow : ObservableObject
    {
        private readonly Func<string> _get;
        private readonly Action<string> _set;
        private readonly Action _changed;
        private string _value;
        private string _error = string.Empty;

        internal GlobalSettingRow(
            GlobalSettingKind kind,
            string label,
            string unit,
            Func<string> get,
            Action<string> set,
            Action changed,
            IReadOnlyList<string> options = null,
            IReadOnlyList<GlobalSettingCheck> checks = null
        )
        {
            Kind = kind;
            Label = label;
            Unit = unit ?? string.Empty;
            _get = get;
            _set = set;
            _changed = changed;
            Options = options;
            Checks = checks ?? Array.Empty<GlobalSettingCheck>();
            _value = get?.Invoke() ?? string.Empty;
        }

        /// <summary>Gets what the row is.</summary>
        public GlobalSettingKind Kind { get; }

        /// <summary>Gets the label.</summary>
        public string Label { get; }

        /// <summary>Gets the words the Options window shows beside the value: the <see cref="Label"/>, or the shorter wording of a tab that has the row among others ("Angle decimals" for "Decimals").</summary>
        public string Caption => _caption ?? Label;

        private string _caption;

        internal GlobalSettingRow WithCaption(string caption)
        {
            _caption = caption;
            return this;
        }

        private Func<bool> _enabledWhen;
        private Func<string> _note;
        private bool _unavailable;
        private int _indent;
        private double _minimum;
        private double _maximum;

        /// <summary>Gets whether the control can be used: false for one drawn grey because OpenCAD2D does not do what it asks yet, or because another control it depends on is off.</summary>
        public bool IsEnabled => !_unavailable && (_enabledWhen?.Invoke() ?? true);

        /// <summary>Gets the words under the pointer on a control drawn grey: that OpenCAD2D does not do it yet; empty for any other.</summary>
        public string ToolTip => _unavailable ? GlobalSettingsViewModel.NotAvailable : string.Empty;

        /// <summary>Gets whether the value is the current drawing's, shown with the page mark of AutoCAD's Options and kept in the drawing, not on this machine.</summary>
        public bool InDrawing { get; private set; }

        /// <summary>Gets how far the control is drawn in from the left of its group, in pixels: 20 for one that belongs to the check box above it.</summary>
        public int Indent => _indent;

        /// <summary>Gets the least of a number drawn with a slider.</summary>
        public double Minimum => _minimum;

        /// <summary>Gets the greatest of a number drawn with a slider; 0 for a number with none.</summary>
        public double Maximum => _maximum;

        /// <summary>Gets whether the number is drawn with a slider beside its box.</summary>
        public bool IsSlider => _maximum > _minimum;

        /// <summary>Gets the name a screen reader gives the control: the words beside it, or the label where it has none.</summary>
        public string AutomationName => Caption.Length > 0 ? Caption : Label;

        /// <summary>Gets whether the words of a number with a slider are drawn above it: they are for a fade, and left out for the crosshair size, whose group is titled with them.</summary>
        public bool HasSliderCaption => IsSlider && Caption.Length > 0;

        /// <summary>Gets or sets the value of a number drawn with a slider, which moves in whole steps.</summary>
        public double SliderValue
        {
            get =>
                double.TryParse(_value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                    ? Math.Max(_minimum, Math.Min(_maximum, number))
                    : _minimum;
            set => Value = Math.Round(value).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Gets the space left of the control: 20 pixels for each level a control is indented.</summary>
        public System.Windows.Thickness IndentMargin => new System.Windows.Thickness(_indent, 0, 0, 0);

        /// <summary>Gets the width of the list of a choice: 130 pixels, 200 where one of its choices is over 17 characters long and 250 where one is over 30.</summary>
        public double ChoiceWidth =>
            Options == null ? 130.0
            : Options.Any(o => o.Length > 30) ? 250.0
            : Options.Any(o => o.Length > 17) ? 200.0
            : 130.0;

        /// <summary>Gets the buttons of a row of buttons.</summary>
        public IReadOnlyList<GlobalSettingButton> Buttons { get; private set; } = Array.Empty<GlobalSettingButton>();

        /// <summary>Gets the muted words drawn after the buttons of a row of buttons, as <c>Last checked: never</c> after Check Now; empty for none.</summary>
        public string Note => _note?.Invoke() ?? string.Empty;

        /// <summary>Gets whether words are drawn after the buttons.</summary>
        public bool HasNote => Note.Length != 0;

        /// <summary>Gets the button drawn inside the box of a text, as the ... that asks for a folder; null for none.</summary>
        public GlobalSettingButton InlineButton { get; private set; }

        /// <summary>Gets whether a button is drawn inside the box.</summary>
        public bool HasInlineButton => InlineButton != null;

        /// <summary>Gets whether the setting is OpenCAD2D's own, which AutoCAD's Options has no control for: marked with a small OpenCAD2D chip.</summary>
        public bool IsOwn { get; private set; }

        /// <summary>Gets the colon between the words and the value of a row that only shows a value; nothing where it shows no value.</summary>
        public string InfoSeparator => _value.Length == 0 ? string.Empty : ": ";

        /// <summary>Gets whether the row is a set of radio buttons.</summary>
        public bool IsRadios => Kind == GlobalSettingKind.Radios;

        /// <summary>Gets whether the row is a button.</summary>
        public bool IsButton => Kind == GlobalSettingKind.Button;

        internal GlobalSettingRow Unavailable()
        {
            _unavailable = true;
            return this;
        }

        internal GlobalSettingRow EnabledWhen(Func<bool> enabled)
        {
            _enabledWhen = enabled;
            return this;
        }

        internal GlobalSettingRow InTheDrawing()
        {
            InDrawing = true;
            return this;
        }

        internal GlobalSettingRow Indented(int pixels)
        {
            _indent = pixels;
            return this;
        }

        internal GlobalSettingRow WithSlider(double minimum, double maximum)
        {
            _minimum = minimum;
            _maximum = maximum;
            return this;
        }

        internal GlobalSettingRow WithButtons(params GlobalSettingButton[] buttons)
        {
            Buttons = buttons;
            return this;
        }

        internal GlobalSettingRow WithNote(Func<string> note)
        {
            _note = note;
            return this;
        }

        internal GlobalSettingRow WithInlineButton(GlobalSettingButton button)
        {
            InlineButton = button;
            return this;
        }

        internal GlobalSettingRow Own()
        {
            IsOwn = true;
            return this;
        }

        /// <summary>Says again that the control may have been enabled or disabled by a value changed elsewhere.</summary>
        internal void RefreshEnabled()
        {
            Raise(nameof(IsEnabled));
        }

        /// <summary>Gets the unit after a number; empty for none.</summary>
        public string Unit { get; }

        /// <summary>Gets the values a choice offers, the named colours of a colour, or the font families of a font.</summary>
        public IReadOnlyList<string> Options { get; }

        /// <summary>Gets the check boxes of a row of checks.</summary>
        public IReadOnlyList<GlobalSettingCheck> Checks { get; }

        /// <summary>Gets or sets the value as text: "1" or "0" for a switch, #RRGGBB for a colour.</summary>
        public string Value
        {
            // A choice gives the item of its list, which knows the words it is shown with.
            get => Kind == GlobalSettingKind.Choice ? Options?.FirstOrDefault(o => o == _value) ?? _value : _value;
            set
            {
                string typed = value ?? string.Empty;

                if (_set == null || string.Equals(typed, _value, StringComparison.Ordinal))
                {
                    return;
                }

                _value = typed;

                try
                {
                    _set(typed);
                    Error = string.Empty;
                }
                catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
                {
                    Error =
                        ex is FormatException || ex is OverflowException
                            ? (
                                Kind == GlobalSettingKind.Colour
                                    ? CadTexts.Get("ui.global-settings.a-colour-is-written-rrggbb")
                                    : CadTexts.Get("ui.global-settings.not-a-number")
                            )
                            : FirstLine(ex.Message);
                }

                Raise(nameof(Value));
                Raise(nameof(SliderValue));
                Raise(nameof(IsOn));
                Raise(nameof(Rgb));

                if (IsColour)
                {
                    RaiseColour();
                }

                _changed?.Invoke();
            }
        }

        /// <summary>Gets or sets whether a switch is on.</summary>
        public bool IsOn
        {
            get => _value == "1";
            set => Value = value ? "1" : "0";
        }

        /// <summary>Gets the colour of a colour row as 0xRRGGBB, for its swatch; 0 where it does not read.</summary>
        public int Rgb => GlobalSettings.TryParseHex(_value, out int rgb) ? rgb : 0;

        /// <summary>The words of the last choice of the list of a colour row: it opens Select Color, as the last choice of AutoCAD's colour lists does.</summary>
        public static string SelectColour => CadTexts.Get("ui.global-settings.select-color");

        private static string CustomColour => CadTexts.Get("ui.global-settings.custom");

        private List<string> _colourChoices;

        /// <summary>
        /// Gets or sets the choice of a colour row that shows its colour: "Black #000000" sets #000000, and the colour of a row
        /// that is none of the list's reads "Custom #123456". Select Color... asks <see cref="PickColour"/> for a colour and
        /// leaves the colour as it was where none is given.
        /// </summary>
        public string NamedColour
        {
            get
            {
                if (!GlobalSettings.TryParseHex(_value, out int rgb))
                {
                    return null;
                }

                string hex = GlobalSettings.Hex(rgb);
                return Options?.FirstOrDefault(o => o.EndsWith(hex, StringComparison.OrdinalIgnoreCase))
                    ?? CustomColour + " " + hex;
            }
            set
            {
                // A list that is replaced clears the selection of the box showing it: that is no choice.
                if (value == null)
                {
                    return;
                }

                if (string.Equals(value, SelectColour, StringComparison.Ordinal))
                {
                    int? picked = PickColour?.Invoke(Rgb);

                    if (picked.HasValue)
                    {
                        Value = GlobalSettings.Hex(picked.Value);
                    }
                }
                else if (value.Length >= 7)
                {
                    Value = value.Substring(value.Length - 7);
                }

                RaiseColour();
            }
        }

        /// <summary>Gets the choices of the list of a colour row: the colour it has where that is none of the list's, then the list, then Select Color....</summary>
        public IReadOnlyList<string> ColourChoices => _colourChoices ?? (_colourChoices = MakeColourChoices());

        private List<string> MakeColourChoices()
        {
            string now = NamedColour;
            var choices = new List<string>();

            if (now != null && Options?.Contains(now) != true)
            {
                choices.Add(now);
            }

            if (Options != null)
            {
                choices.AddRange(Options);
            }

            choices.Add(SelectColour);
            return choices;
        }

        /// <summary>Gets or sets how Select Color... asks for a colour: given the colour as 0xRRGGBB, the colour chosen, or null where it was cancelled.</summary>
        internal Func<int, int?> PickColour { get; set; }

        // The list is raised only where it changed: a box given a new list clears its selection and asks for it again.
        private void RaiseColour()
        {
            List<string> fresh = MakeColourChoices();

            if (_colourChoices == null || !_colourChoices.SequenceEqual(fresh))
            {
                _colourChoices = fresh;
                Raise(nameof(ColourChoices));
            }

            Raise(nameof(NamedColour));
        }

        /// <summary>Gets why the value typed is not taken; empty where it is.</summary>
        public string Error
        {
            get => _error;
            private set
            {
                if (Set(ref _error, value))
                {
                    Raise(nameof(HasError));
                }
            }
        }

        /// <summary>Gets whether the value typed is not taken.</summary>
        public bool HasError => _error.Length > 0;

        /// <summary>Gets whether the row is a text or a number typed.</summary>
        public bool IsTyped => Kind == GlobalSettingKind.Text || Kind == GlobalSettingKind.Number;

        /// <summary>Gets whether the row is a switch.</summary>
        public bool IsToggle => Kind == GlobalSettingKind.Toggle;

        /// <summary>Gets whether the row is a choice.</summary>
        public bool IsChoice => Kind == GlobalSettingKind.Choice;

        /// <summary>Gets whether the row is a colour.</summary>
        public bool IsColour => Kind == GlobalSettingKind.Colour;

        /// <summary>Gets whether the row is check boxes.</summary>
        public bool IsChecks => Kind == GlobalSettingKind.Checks;

        /// <summary>Gets whether the row only shows a value.</summary>
        public bool IsInfo => Kind == GlobalSettingKind.Info;

        /// <summary>Gets whether the row is a font family, its <see cref="Options"/> the families installed.</summary>
        public bool IsFont => Kind == GlobalSettingKind.Font;

        /// <summary>Reads the value again from the settings, as after the units changed an example.</summary>
        internal void Refresh()
        {
            if (_get != null && !HasError)
            {
                _value = _get();
                Raise(nameof(Value));
                Raise(nameof(InfoSeparator));
                Raise(nameof(IsOn));
                Raise(nameof(Rgb));

                if (IsColour)
                {
                    RaiseColour();
                }
            }
        }

        private static string FirstLine(string message)
        {
            int end = message.IndexOfAny(new[] { '\r', '\n' });
            return end < 0 ? message : message.Substring(0, end);
        }

        /// <inheritdoc/>
        public override string ToString() => Label + " = " + _value;
    }

    /// <summary>A button of a row of buttons of Options, as Colors... or Plot Stamp Settings...: the dialog it opens, or greyed where OpenCAD2D has none.</summary>
    public sealed class GlobalSettingButton
    {
        internal GlobalSettingButton(string caption, ICommand command)
        {
            Caption = caption;
            Command = command;
        }

        /// <summary>Gets the words on the button.</summary>
        public string Caption { get; }

        /// <summary>Gets what the button does; null for a button drawn grey.</summary>
        public ICommand Command { get; }

        /// <summary>Gets whether the button can be pressed.</summary>
        public bool IsEnabled => Command != null;

        /// <summary>Gets the words under the pointer on a button drawn grey.</summary>
        public string ToolTip => Command == null ? GlobalSettingsViewModel.NotAvailable : string.Empty;
    }

    /// <summary>A titled group of rows of a category.</summary>
    public sealed class GlobalSettingSection
    {
        internal GlobalSettingSection(string title, IReadOnlyList<GlobalSettingRow> rows)
        {
            Title = title;
            Rows = rows;
        }

        /// <summary>Gets the title.</summary>
        public string Title { get; }

        /// <summary>Gets whether the group is boxed with its title; a group with none (the buttons that end a tab) is drawn bare.</summary>
        public bool HasTitle => !string.IsNullOrEmpty(Title);

        /// <summary>Gets the rows.</summary>
        public IReadOnlyList<GlobalSettingRow> Rows { get; }
    }

    /// <summary>A category of the list at the left: its name and the line on top of its page.</summary>
    public sealed class GlobalSettingCategory
    {
        internal GlobalSettingCategory(string name, string intro, bool isNew = false)
        {
            Name = name;
            Intro = intro;
            IsNew = isNew;
        }

        /// <summary>Gets whether the list marks the category with a NEW chip: one of a release not long past.</summary>
        public bool IsNew { get; }

        /// <summary>Gets the name.</summary>
        public string Name { get; }

        /// <summary>Gets the line on top of its page.</summary>
        public string Intro { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// A command of the Shortcuts page: its aliases, typed parted by commas, its keys, taken by pressing them in the Keys cell,
    /// and what clashes with them.
    /// </summary>
    public sealed class ShortcutRowViewModel : ObservableObject
    {
        private readonly Action _changed;
        private string _aliases;
        private string _keys;
        private string _conflict = string.Empty;
        private string _keysBefore;

        internal ShortcutRowViewModel(string command, string aliases, string keys, string description, Action changed)
        {
            Command = command;
            _aliases = aliases;
            _keys = keys;
            Description = description ?? string.Empty;
            _changed = changed;
        }

        /// <summary>Gets the command's name, or a toggle's, as OSNAP.</summary>
        public string Command { get; }

        /// <summary>Gets or sets its aliases, parted by commas: "CO, CP".</summary>
        public string Aliases
        {
            get => _aliases;
            set
            {
                if (Set(ref _aliases, value ?? string.Empty))
                {
                    _changed();
                }
            }
        }

        /// <summary>Gets or sets its keys, parted by commas: "Ctrl+C".</summary>
        public string Keys
        {
            get => _keys;
            set
            {
                if (Set(ref _keys, value ?? string.Empty))
                {
                    _changed();
                }
            }
        }

        /// <summary>Gets what it does.</summary>
        public string Description { get; }

        /// <summary>Gets what clashes: "Ctrl+1 is already used by PROPERTIES"; empty for nothing.</summary>
        public string Conflict
        {
            get => _conflict;
            internal set
            {
                if (Set(ref _conflict, value ?? string.Empty))
                {
                    Raise(nameof(HasConflict));
                }
            }
        }

        /// <summary>Gets whether something clashes, drawn red.</summary>
        public bool HasConflict => _conflict.Length > 0;

        /// <summary>Gets whether the Keys cell is taking the keys pressed, from <see cref="BeginKeyCapture"/> until Esc or <see cref="EndKeyCapture"/>.</summary>
        public bool IsCapturingKeys => _keysBefore != null;

        /// <summary>Starts taking the keys pressed, as the Keys cell does when it is entered; Esc gives back the keys it has now.</summary>
        public void BeginKeyCapture()
        {
            _keysBefore = _keys;
            Raise(nameof(IsCapturingKeys));
        }

        /// <summary>Stops taking the keys pressed, keeping what was taken, as the Keys cell does when it is left.</summary>
        public void EndKeyCapture()
        {
            if (_keysBefore != null)
            {
                _keysBefore = null;
                Raise(nameof(IsCapturingKeys));
            }
        }

        /// <summary>
        /// Takes a key pressed in the Keys cell, as AutoCAD's Customize User Interface and the hot key boxes of Windows do:
        /// Ctrl+Shift+D pressed shows Ctrl+Shift+D in place of the keys the command had; Backspace or Delete clears them; Esc
        /// gives back those it had when the cell was entered and stops. A key with Ctrl or Alt, or F1 to F24 with any, is a
        /// shortcut; a modifier alone waits for the rest, and a key alone or with Shift alone, which is typing, is not taken.
        /// </summary>
        /// <param name="key">The key, the system key where Alt is held.</param>
        /// <param name="modifiers">The modifiers held.</param>
        /// <returns>Whether the cell took the key, so that it goes no further; false for Tab, which leaves the cell, and while not taking keys.</returns>
        public bool PressKey(Key key, ModifierKeys modifiers)
        {
            if (!IsCapturingKeys || (key == Key.Tab && (modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0))
            {
                return false;
            }

            if (modifiers == ModifierKeys.None && key == Key.Escape)
            {
                Keys = _keysBefore;
                EndKeyCapture();
            }
            else if (modifiers == ModifierKeys.None && (key == Key.Back || key == Key.Delete))
            {
                Keys = string.Empty;
            }
            else if (
                !IsModifier(key)
                && ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0 || (key >= Key.F1 && key <= Key.F24))
            )
            {
                Keys = CadWorkspace.Gesture(key, modifiers);
            }

            return true;
        }

        private static bool IsModifier(Key key) =>
            key == Key.LeftCtrl
            || key == Key.RightCtrl
            || key == Key.LeftAlt
            || key == Key.RightAlt
            || key == Key.LeftShift
            || key == Key.RightShift
            || key == Key.LWin
            || key == Key.RWin
            || key == Key.System;

        internal IEnumerable<string> AliasList => Split(_aliases);

        internal IEnumerable<string> KeyList => Split(_keys);

        private static IEnumerable<string> Split(string text) =>
            (text ?? string.Empty).Split(',').Select(s => s.Trim()).Where(s => s.Length > 0);

        /// <inheritdoc/>
        public override string ToString() => Command;
    }

    /// <summary>A folder fonts or support files are looked for in, as the Folder preference page lists it: D:\Fonts\Shx.</summary>
    public sealed class FontFolderRow : ObservableObject
    {
        private string _folder;

        internal FontFolderRow(string folder)
        {
            _folder = folder ?? string.Empty;
        }

        /// <summary>Gets or sets the folder.</summary>
        public string Folder
        {
            get => _folder;
            set => Set(ref _folder, value ?? string.Empty);
        }

        /// <inheritdoc/>
        public override string ToString() => _folder;
    }

    /// <summary>
    /// A default support folder beside OpenCAD2D.Core.dll, as the Folder preference page shows it, read-only: its kind
    /// (Fonts, Hatch patterns, Linetypes, Lisps, Pythons, Drawing templates), its full path, whether it is there, and Open folder.
    /// </summary>
    public sealed class DefaultFolderRow : ObservableObject
    {
        internal DefaultFolderRow(string kind, string folder, ICommand open)
        {
            Kind = kind;
            Folder = folder ?? string.Empty;
            Exists = folder != null && Directory.Exists(folder);
            OpenCommand = open;
        }

        /// <summary>Gets the kind of file the folder holds: Fonts, Hatch patterns, Linetypes, Lisps, Pythons or Drawing templates.</summary>
        public string Kind { get; }

        /// <summary>Gets the full path of the folder.</summary>
        public string Folder { get; }

        /// <summary>Gets whether the folder exists.</summary>
        public bool Exists { get; }

        /// <summary>Gets the mark after the path: "(default)", and "not found" after it where the folder is missing.</summary>
        public string Mark =>
            Exists
                ? CadTexts.Get("ui.global-settings.default-2")
                : CadTexts.Get("ui.global-settings.default-not-found");

        /// <summary>Gets the command of Open folder, given this row; off where the folder is missing.</summary>
        public ICommand OpenCommand { get; }

        /// <inheritdoc/>
        public override string ToString() => Folder + " " + Mark;
    }

    /// <summary>A font drawn in another, as the table of the Text and fonts page lists it: romans.shx drawn in isocp.shx.</summary>
    public sealed class FontSubstitutionRow : ObservableObject
    {
        private string _font;
        private string _drawnIn;

        internal FontSubstitutionRow(string font, string drawnIn)
        {
            _font = font ?? string.Empty;
            _drawnIn = drawnIn ?? string.Empty;
        }

        /// <summary>Gets or sets the font a style names: romans.shx, Arial.</summary>
        public string Font
        {
            get => _font;
            set => Set(ref _font, value ?? string.Empty);
        }

        /// <summary>Gets or sets the font it is drawn in.</summary>
        public string DrawnIn
        {
            get => _drawnIn;
            set => Set(ref _drawnIn, value ?? string.Empty);
        }

        /// <inheritdoc/>
        public override string ToString() => _font + " -> " + _drawnIn;
    }

    /// <summary>
    /// Options, as AutoCAD 2021's tabbed dialog: ten tabs (<see cref="Tabs"/>), the Files tab's tree of search paths and file
    /// locations, the Profiles tab's Export, Import and Reset, the Security Options and Command Aliases and Keys dialogs, and
    /// OK, Cancel and Apply. It edits a copy of the window's settings: Apply gives them to the window at once, OK applies and
    /// saves them to its file, Cancel drops them.
    /// </summary>
    /// <remarks>
    /// The eight categories of the window before it had tabs (<see cref="Categories"/>) are kept: their rows are the rows the tabs
    /// show, and their names stand for the tab that holds what they held (<see cref="SelectTab"/>). A value the settings refuse is
    /// said under its row and not taken; a key or an alias given to two commands is drawn red
    /// with whom it clashes; Apply and OK wait until every one is put right.
    /// </remarks>
    public sealed partial class GlobalSettingsViewModel : ObservableObject
    {
        private static readonly string[] Toggles = { "OSNAP", "GRID", "ORTHO", "SNAP", "POLAR", "OTRACK", "DYN" };

        // What only a key runs, with no command of its own: its row stays on the Shortcuts page where no key is given it, so that one can be.
        private static readonly string[] KeyOnlyTargets = { "DRAWINGS" };

        private static readonly string[] NamedColours =
        {
            CadTexts.Get("ui.global-settings.black-000000"),
            CadTexts.Get("ui.global-settings.dark-grey-212830"),
            CadTexts.Get("ui.global-settings.mid-grey-3a414c"),
            CadTexts.Get("ui.global-settings.grey-5b6573"),
            CadTexts.Get("ui.global-settings.light-grey-9aa4b1"),
            CadTexts.Get("ui.global-settings.white-ffffff"),
            CadTexts.Get("ui.global-settings.blue-3d9bff"),
            CadTexts.Get("ui.global-settings.green-3fb950"),
            CadTexts.Get("ui.global-settings.amber-d29922"),
            CadTexts.Get("ui.global-settings.red-f85149"),
            CadTexts.Get("ui.global-settings.cyan-39c5cf"),
        };

        private static readonly Dictionary<string, string> Descriptions = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        )
        {
            ["ZOOM"] = CadTexts.Get("ui.global-settings.zoom-e-extents-w-window-p"),
            ["PAN"] = CadTexts.Get("ui.global-settings.pan-the-canvas"),
            ["REGEN"] = CadTexts.Get("ui.global-settings.draw-the-canvas-again"),
            ["VIEWRES"] = CadTexts.Get("ui.global-settings.set-how-smooth-circles-and-arcs"),
            ["LINE"] = CadTexts.Get("ui.global-settings.draw-lines"),
            ["PLINE"] = CadTexts.Get("ui.global-settings.draw-a-polyline"),
            ["3DPOLY"] = CadTexts.Get("ui.global-settings.draw-a-polyline-in-3d"),
            ["CIRCLE"] = CadTexts.Get("ui.global-settings.draw-a-circle"),
            ["ARC"] = CadTexts.Get("ui.global-settings.draw-an-arc"),
            ["RECTANG"] = CadTexts.Get("ui.global-settings.draw-a-rectangle"),
            ["TEXT"] = CadTexts.Get("ui.global-settings.write-a-line-of-text"),
            ["DTEXT"] = CadTexts.Get("ui.global-settings.write-lines-of-text-one-after"),
            ["MTEXT"] = CadTexts.Get("ui.global-settings.write-a-paragraph-of-text"),
            ["MOVE"] = CadTexts.Get("ui.global-settings.move-objects"),
            ["COPY"] = CadTexts.Get("ui.global-settings.copy-objects"),
            ["DATAEXTRACTION"] = CadTexts.Get("ui.global-settings.extract-data-of-the-drawing-to"),
            ["-DATAEXTRACTION"] = CadTexts.Get("ui.global-settings.extract-data-of-the-drawing-asked"),
            ["DATALINK"] = CadTexts.Get("ui.global-settings.data-link-manager-links-to-excel"),
            ["DATALINKUPDATE"] = CadTexts.Get("ui.global-settings.update-data-links-from-or-write"),
            ["ROTATE"] = CadTexts.Get("ui.global-settings.turn-objects-about-a-point"),
            ["SCALE"] = CadTexts.Get("ui.global-settings.scale-objects-about-a-point"),
            ["MIRROR"] = CadTexts.Get("ui.global-settings.mirror-objects-across-a-line"),
            ["MIRROR3D"] = CadTexts.Get("ui.global-settings.mirror-objects-across-a-plane"),
            ["ELEV"] = CadTexts.Get("ui.global-settings.set-the-elevation-and-thickness-of"),
            ["EDITTABLECELL"] = CadTexts.Get("ui.global-settings.insert-a-formula-in-a-table"),
            ["ERASE"] = CadTexts.Get("ui.global-settings.delete-objects"),
            ["EXPLODE"] = CadTexts.Get("ui.global-settings.break-objects-into-their-parts"),
            ["XPLODE"] = CadTexts.Get("ui.global-settings.break-objects-into-their-parts-setting"),
            ["U"] = CadTexts.Get("ui.global-settings.undo-the-last-step"),
            ["REDO"] = CadTexts.Get("ui.global-settings.redo-the-step-undone"),
            ["MREDO"] = CadTexts.Get("ui.global-settings.redo-several-steps-undone"),
            ["MREDO 1"] = CadTexts.Get("ui.global-settings.redo-the-step-undone"),
            ["PROPERTIES"] = CadTexts.Get("ui.global-settings.show-or-hide-properties"),
            ["RIBBON"] = CadTexts.Get("ui.global-settings.show-or-hide-the-ribbon"),
            ["DRAWINGS"] = CadTexts.Get("ui.global-settings.show-or-hide-the-drawings-list"),
            ["MATCHCELL"] = CadTexts.Get("ui.global-settings.copy-the-look-of-a-table"),
            ["MATCHMODE"] = CadTexts.Get("ui.global-settings.which-properties-matchprop-copies"),
            ["MATCHPROP"] = CadTexts.Get("ui.global-settings.copy-properties-from-one-object-to"),
            ["LAYER"] = CadTexts.Get("ui.global-settings.open-the-layer-manager"),
            ["LAYERCLOSE"] = CadTexts.Get("ui.global-settings.close-the-layer-properties-manager"),
            ["OPTIONS"] = CadTexts.Get("ui.global-settings.open-options"),
            ["IMAGEADJUST"] = CadTexts.Get("ui.global-settings.brightness-contrast-and-fade-of-images"),
            ["IMAGEQUALITY"] = CadTexts.Get("ui.global-settings.draw-images-in-high-or-draft"),
            ["-IMAGEADJUST"] = CadTexts.Get("ui.global-settings.adjust-images-on-the-command-line"),
            ["ATTEXT"] = CadTexts.Get("ui.global-settings.write-the-attributes-of-blocks-to"),
            ["-ATTEXT"] = CadTexts.Get("ui.global-settings.extract-attributes-on-the-command-line"),
            ["OPEN"] = CadTexts.Get("ui.global-settings.open-a-drawing"),
            ["DRAWINGRECOVERY"] = CadTexts.Get("ui.global-settings.list-and-open-the-copies-autosave"),
            ["QVDRAWING"] = CadTexts.Get("ui.global-settings.show-the-drawings-list"),
            ["QVDRAWINGCLOSE"] = CadTexts.Get("ui.global-settings.hide-the-drawings-list"),
            ["QVLAYOUT"] = CadTexts.Get("ui.global-settings.show-the-model-and-layout-tabs"),
            ["QVLAYOUTCLOSE"] = CadTexts.Get("ui.global-settings.hide-the-model-and-layout-tabs"),
            ["CTAB"] = CadTexts.Get("ui.global-settings.the-layout-shown-by-name"),
            ["CTABLESTYLE"] = CadTexts.Get("ui.global-settings.the-table-style-new-tables-take"),
            ["DIMLINEAR"] = CadTexts.Get("ui.global-settings.horizontal-or-vertical-dimension"),
            ["DIMALIGNED"] = CadTexts.Get("ui.global-settings.dimension-along-two-points"),
            ["DIMROTATED"] = CadTexts.Get("ui.global-settings.dimension-along-a-line-at-an"),
            ["DIMRADIUS"] = CadTexts.Get("ui.global-settings.radius-of-an-arc-or-circle"),
            ["DIMDIAMETER"] = CadTexts.Get("ui.global-settings.diameter-of-an-arc-or-circle"),
            ["DIMANGULAR"] = CadTexts.Get("ui.global-settings.angle-between-two-lines"),
            ["MLEADER"] = CadTexts.Get("ui.global-settings.a-mark-with-a-leader"),
            ["MVIEW"] = CadTexts.Get("ui.global-settings.a-new-view-viewport-on-a"),
            ["QSAVE"] = CadTexts.Get("ui.global-settings.save-the-drawing"),
            ["LAYMCUR"] = CadTexts.Get("ui.global-settings.the-layer-of-an-object-becomes"),
            ["LAYMCH"] = CadTexts.Get("ui.global-settings.objects-go-onto-the-layer-of"),
            ["-LAYMCH"] = CadTexts.Get("ui.global-settings.objects-go-onto-a-layer-asked"),
            ["LAYERP"] = CadTexts.Get("ui.global-settings.undo-the-last-change-to-layer"),
            ["PLUGINLOAD"] = CadTexts.Get("ui.global-settings.load-a-plugin-dll-from-any"),
            ["PLUGINUNLOAD"] = CadTexts.Get("ui.global-settings.unload-a-plugin"),
            ["PLUGINRELOAD"] = CadTexts.Get("ui.global-settings.reload-a-plugin-after-rebuilding-it"),
            ["OSNAP"] = CadTexts.Get("ui.global-settings.status-toggle-object-snaps"),
            ["DSETTINGS"] = CadTexts.Get("ui.global-settings.drafting-settings-object-snaps-snap-and"),
            ["GRID"] = CadTexts.Get("ui.global-settings.status-toggle-the-dot-grid"),
            ["ORTHO"] = CadTexts.Get("ui.global-settings.status-toggle-ortho"),
            ["SNAP"] = CadTexts.Get("ui.global-settings.status-toggle-grid-snap"),
            ["POLAR"] = CadTexts.Get("ui.global-settings.status-toggle-polar-tracking"),
            ["OTRACK"] = CadTexts.Get("ui.global-settings.status-toggle-object-snap-tracking"),
            ["DYN"] = CadTexts.Get("ui.global-settings.status-toggle-input-at-the-cursor"),
            ["-ARRAY"] = CadTexts.Get("ui.global-settings.array-objects-asked-on-the-command"),
            ["-ATTDEF"] = CadTexts.Get("ui.global-settings.define-an-attribute-on-the-command"),
            ["-ATTEDIT"] = CadTexts.Get("ui.global-settings.edit-attributes-one-by-one-or"),
            ["-DIMINSPECT"] = CadTexts.Get("ui.global-settings.add-or-remove-inspection-data-on"),
            ["-BEDIT"] = CadTexts.Get("ui.global-settings.open-a-block-in-the-block"),
            ["-BLOCK"] = CadTexts.Get("ui.global-settings.make-a-block-asked-on-the"),
            ["-BVSTATE"] = CadTexts.Get("ui.global-settings.manage-the-visibility-states-typed"),
            ["-BOUNDARY"] = CadTexts.Get("ui.global-settings.make-a-boundary-polyline-typed"),
            ["-COLOR"] = CadTexts.Get("ui.global-settings.set-the-colour-of-new-objects"),
            ["-COPYTOLAYER"] = CadTexts.Get("ui.global-settings.copy-objects-onto-a-layer-asked"),
            ["-DIMSTYLE"] = CadTexts.Get("ui.global-settings.save-restore-and-apply-dimension-styles"),
            ["-EXPORT"] = CadTexts.Get("ui.global-settings.export-to-pdf-asked-on-the"),
            ["-GROUP"] = CadTexts.Get("ui.global-settings.make-and-edit-groups-on-the"),
            ["-HATCH"] = CadTexts.Get("ui.global-settings.hatch-an-area-asked-on-the"),
            ["-HATCHEDIT"] = CadTexts.Get("ui.global-settings.edit-a-hatch-or-its-boundary"),
            ["-IMAGE"] = CadTexts.Get("ui.global-settings.attach-and-manage-images-typed"),
            ["-PDFADJUST"] = CadTexts.Get("ui.global-settings.fade-contrast-and-monochrome-of-a"),
            ["-PDFATTACH"] = CadTexts.Get("ui.global-settings.attach-a-page-of-a-pdf"),
            ["-PDFIMPORT"] = CadTexts.Get("ui.global-settings.a-page-of-a-pdf-as"),
            ["-PDFUNDERLAY"] = CadTexts.Get("ui.global-settings.list-detach-unload-or-reload-pdf"),
            ["-INPUTSEARCHOPTIONS"] = CadTexts.Get("ui.global-settings.command-line-search-options-typed"),
            ["-INSERT"] = CadTexts.Get("ui.global-settings.insert-a-block-asked-on-the"),
            ["-LAYER"] = CadTexts.Get("ui.global-settings.manage-layers-on-the-command-line"),
            ["-LAYDEL"] = CadTexts.Get("ui.global-settings.delete-layers-with-the-objects-on"),
            ["-LAYMRG"] = CadTexts.Get("ui.global-settings.merge-layers-into-another-typed"),
            ["-LAYOUT"] = CadTexts.Get("ui.global-settings.make-copy-rename-delete-layouts-templates"),
            ["-LINETYPE"] = CadTexts.Get("ui.global-settings.load-and-set-linetypes-typed"),
            ["-LWEIGHT"] = CadTexts.Get("ui.global-settings.set-the-lineweight-of-new-objects"),
            ["-MLEDIT"] = CadTexts.Get("ui.global-settings.edit-multiline-crosses-tees-corners-and"),
            ["-MTEXT"] = CadTexts.Get("ui.global-settings.write-paragraph-text-on-the-command"),
            ["-OSNAP"] = CadTexts.Get("ui.global-settings.set-the-running-object-snaps-typed"),
            ["-OVERKILL"] = CadTexts.Get("ui.global-settings.delete-duplicate-and-overlapping-objects-typed"),
            ["-PAGESETUP"] = CadTexts.Get("ui.global-settings.set-the-page-setup-of-the"),
            ["-PAN"] = CadTexts.Get("ui.global-settings.pan-by-two-points-or-a"),
            ["-PLOT"] = CadTexts.Get("ui.global-settings.plot-asked-on-the-command-line"),
            ["-PLOTSTAMP"] = CadTexts.Get("ui.global-settings.set-the-plot-stamp-typed"),
            ["-PLOTSTYLE"] = CadTexts.Get("ui.global-settings.list-the-plot-styles-and-set"),
            ["-PUBLISH"] = CadTexts.Get("ui.global-settings.publish-the-sheets-of-a-sheet"),
            ["-PSETUPIN"] = CadTexts.Get("ui.global-settings.import-named-page-setups-from-another"),
            ["-PURGE"] = CadTexts.Get("ui.global-settings.remove-unused-named-objects-typed"),
            ["-RENAME"] = CadTexts.Get("ui.global-settings.rename-named-objects-typed"),
            ["-OBJECTSCALE"] = CadTexts.Get("ui.global-settings.add-or-delete-the-scales-of"),
            ["OBJECTSCALE"] = CadTexts.Get("ui.global-settings.annotation-object-scale-the-scales-of"),
            ["-SCALELISTEDIT"] = CadTexts.Get("ui.global-settings.edit-the-list-of-scales-typed"),
            ["AIOBJECTSCALEADD"] = CadTexts.Get("ui.global-settings.add-the-current-scale-to-annotative"),
            ["AIOBJECTSCALEREMOVE"] = CadTexts.Get("ui.global-settings.remove-the-current-scale-from-annotative"),
            ["ANNORESET"] = CadTexts.Get("ui.global-settings.reset-alternate-scale-positions-to-the"),
            ["ANNOUPDATE"] = CadTexts.Get("ui.global-settings.update-annotative-objects-to-match-their"),
            ["-STYLE"] = CadTexts.Get("ui.global-settings.make-or-change-a-text-style"),
            ["-TABLE"] = CadTexts.Get("ui.global-settings.insert-a-table-asked-on-the"),
            ["-TEXT"] = CadTexts.Get("ui.global-settings.write-a-line-of-text-on"),
            ["-UNITS"] = CadTexts.Get("ui.global-settings.set-drawing-units-typed"),
            ["-VIEW"] = CadTexts.Get("ui.global-settings.save-and-restore-named-views-typed"),
            ["-VPORTS"] = CadTexts.Get("ui.global-settings.split-the-model-area-into-tiles"),
            ["-WBLOCK"] = CadTexts.Get("ui.global-settings.write-objects-or-a-block-to"),
            ["-XBIND"] = CadTexts.Get("ui.global-settings.bind-symbols-of-an-xref-typed"),
            ["-XREF"] = CadTexts.Get("ui.global-settings.attach-and-manage-xrefs-typed"),
            ["ALIGN"] = CadTexts.Get("ui.global-settings.move-turn-and-scale-objects-to"),
            ["AREA"] = CadTexts.Get("ui.global-settings.area-and-perimeter-of-points-or"),
            ["ARRAY"] = CadTexts.Get("ui.global-settings.copy-objects-in-a-grid-round"),
            ["-ARRAYCLOSE"] = CadTexts.Get("ui.global-settings.save-or-discard-in-place-edits"),
            ["ARRAYCLOSE"] = CadTexts.Get("ui.global-settings.save-or-discard-in-place-edits-2"),
            ["ARRAYEDIT"] = CadTexts.Get("ui.global-settings.edit-an-associative-array-and-its"),
            ["ARRAYPATH"] = CadTexts.Get("ui.global-settings.copy-objects-along-a-path"),
            ["ARRAYPOLAR"] = CadTexts.Get("ui.global-settings.copy-objects-round-a-centre"),
            ["ARRAYRECT"] = CadTexts.Get("ui.global-settings.copy-objects-in-rows-and-columns"),
            ["ATTDEF"] = CadTexts.Get("ui.global-settings.define-an-attribute"),
            ["ATTDISP"] = CadTexts.Get("ui.global-settings.show-hide-or-normalise-the-attributes"),
            ["ATTEDIT"] = CadTexts.Get("ui.global-settings.edit-the-attribute-values-of-a"),
            ["ATTIPEDIT"] = CadTexts.Get("ui.global-settings.edit-an-attribute-value-in-place"),
            ["ATTSYNC"] = CadTexts.Get("ui.global-settings.bring-blocks-in-line-with-their"),
            ["AUDIT"] = CadTexts.Get("ui.global-settings.check-the-drawing-and-fix-errors"),
            ["ALIASEDIT"] = CadTexts.Get("ui.global-settings.edit-the-command-aliases"),
            ["SYSVDLG"] = CadTexts.Get("ui.global-settings.show-the-system-variables-window"),
            ["ADCENTER"] = CadTexts.Get("ui.global-settings.show-designcenter"),
            ["ADCCLOSE"] = CadTexts.Get("ui.global-settings.close-designcenter"),
            ["SHEETSET"] = CadTexts.Get("ui.global-settings.show-the-sheet-set-manager"),
            ["SHEETSETHIDE"] = CadTexts.Get("ui.global-settings.close-the-sheet-set-manager"),
            ["NEWSHEETSET"] = CadTexts.Get("ui.global-settings.make-a-new-sheet-set"),
            ["OPENSHEETSET"] = CadTexts.Get("ui.global-settings.open-a-sheet-set"),
            ["-OPENSHEETSET"] = CadTexts.Get("ui.global-settings.open-a-sheet-set-typing-its"),
            ["TOOLPALETTES"] = CadTexts.Get("ui.global-settings.show-the-tool-palettes"),
            ["TOOLPALETTESCLOSE"] = CadTexts.Get("ui.global-settings.close-the-tool-palettes"),
            ["APPLOAD"] = CadTexts.Get("ui.global-settings.load-an-autolisp-file-or-a"),
            ["LISPLOAD"] = CadTexts.Get("ui.global-settings.choose-autolisp-files-to-load"),
            ["SHAREDOWNLOAD"] = CadTexts.Get("ui.global-settings.download-a-tool-from-share"),
            ["MCPCONFIG"] = CadTexts.Get("ui.global-settings.copy-the-settings-an-ai-client"),
            ["BACTION"] = CadTexts.Get("ui.global-settings.add-an-action-to-a-parameter"),
            ["CUI"] = CadTexts.Get("ui.global-settings.customize-the-keys-and-aliases"),
            ["CUILOAD"] = CadTexts.Get("ui.global-settings.load-a-tools-customization-file-cuix"),
            ["CUIUNLOAD"] = CadTexts.Get("ui.global-settings.unload-a-customization-group"),
            ["MENULOAD"] = CadTexts.Get("ui.global-settings.load-a-tools-menu-file-cuix"),
            ["MENUUNLOAD"] = CadTexts.Get("ui.global-settings.unload-a-menu-group"),
            ["INPUTSEARCHDELAY"] = CadTexts.Get("ui.global-settings.milliseconds-before-autocomplete-lists-names"),
            ["BASE"] = CadTexts.Get("ui.global-settings.set-the-insertion-base-point"),
            ["BATTMAN"] = CadTexts.Get("ui.global-settings.block-attribute-manager"),
            ["BAUTHORPALETTE"] = CadTexts.Get("ui.global-settings.block-authoring-palettes"),
            ["BAUTHORPALETTECLOSE"] = CadTexts.Get("ui.global-settings.close-the-block-authoring-palettes"),
            ["BATTORDER"] = CadTexts.Get("ui.global-settings.order-the-attributes-of-the-block"),
            ["BCYCLEORDER"] = CadTexts.Get("ui.global-settings.order-the-grips-ctrl-cycles-through"),
            ["BGRIPSET"] = CadTexts.Get("ui.global-settings.set-the-grips-of-a-block"),
            ["BLOOKUPTABLE"] = CadTexts.Get("ui.global-settings.edit-the-table-of-a-lookup"),
            ["BTABLE"] = CadTexts.Get("ui.global-settings.make-or-edit-the-block-properties"),
            ["BCLOSE"] = CadTexts.Get("ui.global-settings.close-the-block-editor"),
            ["BCONSTRUCTION"] = CadTexts.Get("ui.global-settings.make-construction-geometry-of-objects"),
            ["BEDIT"] = CadTexts.Get("ui.global-settings.open-a-block-in-the-block-2"),
            ["BLEND"] = CadTexts.Get("ui.global-settings.join-two-curves-with-a-spline"),
            ["BLOCK"] = CadTexts.Get("ui.global-settings.make-a-block-from-objects"),
            ["BLOCKSPALETTE"] = CadTexts.Get("ui.global-settings.show-the-blocks-palette"),
            ["BLOCKSPALETTECLOSE"] = CadTexts.Get("ui.global-settings.close-the-blocks-palette"),
            ["BMPOUT"] = CadTexts.Get("ui.global-settings.save-the-view-as-a-bmp"),
            ["BOUNDARY"] = CadTexts.Get("ui.global-settings.make-a-polyline-round-an-enclosed"),
            ["-BCPARAMETER"] = CadTexts.Get("ui.global-settings.add-a-constraint-parameter-at-the"),
            ["BCPARAMETER"] = CadTexts.Get("ui.global-settings.add-a-constraint-parameter-in-the"),
            ["BPARAMETER"] = CadTexts.Get("ui.global-settings.add-a-parameter-in-the-block"),
            ["BREAK"] = CadTexts.Get("ui.global-settings.break-an-object-between-two-points"),
            ["BREAKATPOINT"] = CadTexts.Get("ui.global-settings.break-an-object-at-a-point"),
            ["BSAVE"] = CadTexts.Get("ui.global-settings.save-the-block-in-the-block"),
            ["BSAVEAS"] = CadTexts.Get("ui.global-settings.save-the-block-under-another-name"),
            ["BTESTBLOCK"] = CadTexts.Get("ui.global-settings.try-the-block-in-a-drawing"),
            ["BVHIDE"] = CadTexts.Get("ui.global-settings.hide-objects-in-a-visibility-state"),
            ["BVSHOW"] = CadTexts.Get("ui.global-settings.show-objects-in-a-visibility-state"),
            ["BVSTATE"] = CadTexts.Get("ui.global-settings.manage-the-visibility-states-of-a"),
            ["CAL"] = CadTexts.Get("ui.global-settings.evaluate-an-expression"),
            ["CENTERLINE"] = CadTexts.Get("ui.global-settings.centre-line-between-two-lines"),
            ["CENTERMARK"] = CadTexts.Get("ui.global-settings.centre-mark-on-a-circle-or"),
            ["AUTOCONSTRAIN"] = CadTexts.Get("ui.global-settings.apply-the-constraints-objects-nearly-meet"),
            ["CONSTRAINTBAR"] = CadTexts.Get("ui.global-settings.show-or-hide-the-constraint-bars"),
            ["CONSTRAINTSETTINGS"] = CadTexts.Get("ui.global-settings.constraint-settings-dialog"),
            ["DCALIGNED"] = CadTexts.Get("ui.global-settings.constrain-the-distance-between-two-points"),
            ["DCANGULAR"] = CadTexts.Get("ui.global-settings.constrain-the-angle-between-two-lines"),
            ["DCCONVERT"] = CadTexts.Get("ui.global-settings.make-associative-dimensions-constraints"),
            ["DCDIAMETER"] = CadTexts.Get("ui.global-settings.constrain-the-diameter-of-a-circle"),
            ["DCDISPLAY"] = CadTexts.Get("ui.global-settings.show-or-hide-dynamic-dimensional-constraints"),
            ["DCFORM"] = CadTexts.Get("ui.global-settings.dynamic-or-annotational-constraint-form"),
            ["DCHORIZONTAL"] = CadTexts.Get("ui.global-settings.constrain-a-horizontal-distance"),
            ["DCLINEAR"] = CadTexts.Get("ui.global-settings.constrain-a-horizontal-or-vertical-distance"),
            ["DCRADIUS"] = CadTexts.Get("ui.global-settings.constrain-the-radius-of-a-circle"),
            ["DCVERTICAL"] = CadTexts.Get("ui.global-settings.constrain-a-vertical-distance"),
            ["DELCONSTRAINT"] = CadTexts.Get("ui.global-settings.remove-the-constraints-of-objects"),
            ["DELAY"] = CadTexts.Get("ui.global-settings.pause-a-script-for-a-time"),
            ["DIMCONSTRAINT"] = CadTexts.Get("ui.global-settings.make-a-dimensional-constraint"),
            ["GCCOINCIDENT"] = CadTexts.Get("ui.global-settings.constrain-two-points-to-one-place"),
            ["GCCOLLINEAR"] = CadTexts.Get("ui.global-settings.constrain-lines-to-one-line"),
            ["GCCONCENTRIC"] = CadTexts.Get("ui.global-settings.constrain-circles-or-arcs-to-one"),
            ["GCEQUAL"] = CadTexts.Get("ui.global-settings.constrain-lengths-or-radii-to-be"),
            ["GCFIX"] = CadTexts.Get("ui.global-settings.hold-points-where-they-are"),
            ["GCHORIZONTAL"] = CadTexts.Get("ui.global-settings.constrain-a-line-or-two-points"),
            ["GCPARALLEL"] = CadTexts.Get("ui.global-settings.constrain-lines-to-be-parallel"),
            ["GCPERPENDICULAR"] = CadTexts.Get("ui.global-settings.constrain-lines-to-a-right-angle"),
            ["GCSMOOTH"] = CadTexts.Get("ui.global-settings.join-a-spline-smoothly-to-a"),
            ["GCSYMMETRIC"] = CadTexts.Get("ui.global-settings.constrain-objects-to-mirror-about-a"),
            ["GCTANGENT"] = CadTexts.Get("ui.global-settings.constrain-objects-to-touch-without-crossing"),
            ["GCVERTICAL"] = CadTexts.Get("ui.global-settings.constrain-a-line-or-two-points-2"),
            ["GEOMCONSTRAINT"] = CadTexts.Get("ui.global-settings.make-a-geometric-constraint"),
            ["-PARAMETERS"] = CadTexts.Get("ui.global-settings.parameters-at-the-command-line"),
            ["PARAMETERS"] = CadTexts.Get("ui.global-settings.parameters-manager-palette"),
            ["PARAMETERSCLOSE"] = CadTexts.Get("ui.global-settings.close-the-parameters-manager-palette"),
            ["CHAMFER"] = CadTexts.Get("ui.global-settings.bevel-the-corner-of-two-lines"),
            ["LAYOUTWIZARD"] = CadTexts.Get("ui.global-settings.make-a-layout-step-by-step"),
            ["ABOUT"] = CadTexts.Get("ui.global-settings.versions-licence-and-third-party-notices"),
            ["CHECKUPDATES"] = CadTexts.Get("ui.global-settings.check-for-a-newer-opencad2d-download"),
            ["CHANGE"] = CadTexts.Get("ui.global-settings.change-points-or-properties-of-objects"),
            ["CLASSICGROUP"] = CadTexts.Get("ui.global-settings.object-grouping-dialog"),
            ["CLASSICINSERT"] = CadTexts.Get("ui.global-settings.insert-a-block-classic-dialog"),
            ["COLOR"] = CadTexts.Get("ui.global-settings.set-the-colour-of-new-objects-2"),
            ["COMMANDLINE"] = CadTexts.Get("ui.global-settings.show-the-command-line"),
            ["COMMANDLINEHIDE"] = CadTexts.Get("ui.global-settings.hide-the-command-line"),
            ["COPYBASE"] = CadTexts.Get("ui.global-settings.copy-objects-with-a-base-point"),
            ["COPYCLIP"] = CadTexts.Get("ui.global-settings.copy-objects-to-the-clipboard"),
            ["COPYHIST"] = CadTexts.Get("ui.global-settings.copy-the-command-history-to-the"),
            ["SPACETRANS"] = CadTexts.Get("ui.global-settings.convert-a-distance-between-model-space"),
            ["COPYTOLAYER"] = CadTexts.Get("ui.global-settings.copy-objects-onto-another-layer"),
            ["CUTCLIP"] = CadTexts.Get("ui.global-settings.cut-objects-to-the-clipboard"),
            ["DIM"] = CadTexts.Get("ui.global-settings.dimension-by-the-object-picked"),
            ["DIMARC"] = CadTexts.Get("ui.global-settings.length-of-an-arc"),
            ["DIMBASELINE"] = CadTexts.Get("ui.global-settings.dimensions-from-one-base-line"),
            ["DIMBREAK"] = CadTexts.Get("ui.global-settings.break-dimension-lines-where-objects-cross"),
            ["DIMCENTER"] = CadTexts.Get("ui.global-settings.centre-mark-of-a-circle-or"),
            ["DIMCONTINUE"] = CadTexts.Get("ui.global-settings.dimensions-end-to-end"),
            ["DIMDISASSOCIATE"] = CadTexts.Get("ui.global-settings.free-dimensions-from-their-objects"),
            ["DIMEDIT"] = CadTexts.Get("ui.global-settings.edit-dimension-text-and-extension-lines"),
            ["DIMREGEN"] = CadTexts.Get("ui.global-settings.update-dimensions-tied-through-viewports"),
            ["DIMINSPECT"] = CadTexts.Get("ui.global-settings.add-inspection-data-to-dimensions"),
            ["DIMJOGGED"] = CadTexts.Get("ui.global-settings.jogged-radius-dimension"),
            ["DIMJOGLINE"] = CadTexts.Get("ui.global-settings.jog-a-linear-dimension-line"),
            ["DIMORDINATE"] = CadTexts.Get("ui.global-settings.ordinate-x-or-y-dimension"),
            ["DIMOVERRIDE"] = CadTexts.Get("ui.global-settings.override-dimension-variables"),
            ["DIMREASSOCIATE"] = CadTexts.Get("ui.global-settings.tie-dimensions-to-objects-again"),
            ["DIMSPACE"] = CadTexts.Get("ui.global-settings.space-dimension-lines-evenly"),
            ["DIMSTYLE"] = CadTexts.Get("ui.global-settings.dimension-style-manager"),
            ["DIMTEDIT"] = CadTexts.Get("ui.global-settings.move-or-turn-dimension-text"),
            ["DIMUPDATE"] = CadTexts.Get("ui.global-settings.give-the-current-dimension-style-to"),
            ["DIST"] = CadTexts.Get("ui.global-settings.distance-and-angle-between-two-points"),
            ["DIVIDE"] = CadTexts.Get("ui.global-settings.points-or-blocks-at-equal-parts"),
            ["DONUT"] = CadTexts.Get("ui.global-settings.draw-a-filled-ring"),
            ["DRAWORDER"] = CadTexts.Get("ui.global-settings.bring-objects-above-or-below-others"),
            ["DXFOUT"] = CadTexts.Get("ui.global-settings.save-a-copy-as-dxf"),
            ["EATTEDIT"] = CadTexts.Get("ui.global-settings.enhanced-attribute-editor"),
            ["ELLIPSE"] = CadTexts.Get("ui.global-settings.draw-an-ellipse-or-elliptical-arc"),
            ["EXPORT"] = CadTexts.Get("ui.global-settings.export-the-drawing-to-another-format"),
            ["EXPORTDWF"] = CadTexts.Get("ui.global-settings.export-to-dwf"),
            ["EXPORTDWFX"] = CadTexts.Get("ui.global-settings.export-to-dwfx"),
            ["EXPORTPDF"] = CadTexts.Get("ui.global-settings.export-to-pdf"),
            ["EXTEND"] = CadTexts.Get("ui.global-settings.extend-objects-to-meet-others"),
            ["FIELD"] = CadTexts.Get("ui.global-settings.make-a-field-a-date-a"),
            ["EXTERNALREFERENCES"] = CadTexts.Get("ui.global-settings.external-references-palette"),
            ["FILL"] = CadTexts.Get("ui.global-settings.fill-solids-and-wide-polylines-or"),
            ["FILETAB"] = CadTexts.Get("ui.global-settings.show-the-file-tabs"),
            ["FILETABCLOSE"] = CadTexts.Get("ui.global-settings.hide-the-file-tabs"),
            ["FILLET"] = CadTexts.Get("ui.global-settings.round-the-corner-of-two-objects"),
            ["FILTER"] = CadTexts.Get("ui.global-settings.select-objects-by-a-list-of"),
            ["FIND"] = CadTexts.Get("ui.global-settings.find-and-replace-text"),
            ["GRADIENT"] = CadTexts.Get("ui.global-settings.fill-an-area-with-a-gradient"),
            ["GRIP_MIRROR"] = CadTexts.Get("ui.global-settings.mirror-the-selection-about-its-hot"),
            ["GRIP_MOVE"] = CadTexts.Get("ui.global-settings.move-the-selection-from-its-hot"),
            ["GRIP_ROTATE"] = CadTexts.Get("ui.global-settings.rotate-the-selection-about-its-hot"),
            ["GRIP_SCALE"] = CadTexts.Get("ui.global-settings.scale-the-selection-about-its-hot"),
            ["GRIP_STRETCH"] = CadTexts.Get("ui.global-settings.stretch-the-hot-grips-of-the"),
            ["GROUP"] = CadTexts.Get("ui.global-settings.make-a-group-of-objects"),
            ["HATCH"] = CadTexts.Get("ui.global-settings.fill-an-area-with-a-hatch"),
            ["HATCHEDIT"] = CadTexts.Get("ui.global-settings.edit-a-hatch"),
            ["HATCHGENERATEBOUNDARY"] = CadTexts.Get("ui.global-settings.make-a-polyline-round-each-loop"),
            ["HATCHSETBOUNDARY"] = CadTexts.Get("ui.global-settings.make-a-hatch-of-new-boundary"),
            ["HATCHSETORIGIN"] = CadTexts.Get("ui.global-settings.set-the-origin-a-hatch-pattern"),
            ["HATCHTOBACK"] = CadTexts.Get("ui.global-settings.send-all-hatches-to-the-back"),
            ["HELP"] = CadTexts.Get("ui.global-settings.open-the-guide-at-the-page"),
            ["HIDEOBJECTS"] = CadTexts.Get("ui.global-settings.hide-the-objects-selected"),
            ["HIDEPALETTES"] = CadTexts.Get("ui.global-settings.hide-the-palettes"),
            ["ID"] = CadTexts.Get("ui.global-settings.coordinates-of-a-point"),
            ["IMAGE"] = CadTexts.Get("ui.global-settings.images-in-the-external-references-palette"),
            ["IMAGEATTACH"] = CadTexts.Get("ui.global-settings.attach-an-image"),
            ["IMAGECLIP"] = CadTexts.Get("ui.global-settings.clip-an-image-to-a-boundary"),
            ["CLIP"] = CadTexts.Get("ui.global-settings.clip-a-reference-image-or-pdf"),
            ["ADJUST"] = CadTexts.Get("ui.global-settings.adjust-an-image-or-a-pdf"),
            ["IMPORT"] = CadTexts.Get("ui.global-settings.bring-a-dwg-or-dxf-in"),
            ["INPUTSEARCHOPTIONS"] = CadTexts.Get("ui.global-settings.command-line-search-options"),
            ["INSERT"] = CadTexts.Get("ui.global-settings.insert-a-block-or-a-drawing"),
            ["INSERTOBJ"] = CadTexts.Get("ui.global-settings.insert-a-bitmap-or-a-png"),
            ["INTERSECT"] = CadTexts.Get("ui.global-settings.keep-what-regions-have-in-common"),
            ["ISOLATEOBJECTS"] = CadTexts.Get("ui.global-settings.show-only-the-objects-selected"),
            ["ISOPLANE"] = CadTexts.Get("ui.global-settings.status-toggle-the-isometric-plane"),
            ["JOIN"] = CadTexts.Get("ui.global-settings.join-objects-end-to-end-into"),
            ["JPGOUT"] = CadTexts.Get("ui.global-settings.save-the-view-as-a-jpg"),
            ["JUSTIFYTEXT"] = CadTexts.Get("ui.global-settings.change-the-justification-of-texts-without"),
            ["LAYERPMODE"] = CadTexts.Get("ui.global-settings.turn-the-tracking-of-layerp-on"),
            ["LAYCUR"] = CadTexts.Get("ui.global-settings.change-objects-to-the-current-layer"),
            ["LAYDEL"] = CadTexts.Get("ui.global-settings.delete-layers-with-the-objects-on-2"),
            ["LAYERSTATE"] = CadTexts.Get("ui.global-settings.layer-states-manager"),
            ["LAYFRZ"] = CadTexts.Get("ui.global-settings.freeze-the-layers-of-objects-picked"),
            ["LAYISO"] = CadTexts.Get("ui.global-settings.show-only-the-layers-of-objects"),
            ["LAYMRG"] = CadTexts.Get("ui.global-settings.merge-layers-into-another"),
            ["LAYTRANS"] = CadTexts.Get("ui.global-settings.translate-layers-to-those-of-a"),
            ["LAYWALK"] = CadTexts.Get("ui.global-settings.show-only-the-layers-selected-in"),
            ["LAYLCK"] = CadTexts.Get("ui.global-settings.lock-the-layer-of-an-object"),
            ["LAYOFF"] = CadTexts.Get("ui.global-settings.turn-off-the-layers-of-objects"),
            ["LAYON"] = CadTexts.Get("ui.global-settings.turn-all-layers-on"),
            ["LAYOUT"] = CadTexts.Get("ui.global-settings.make-copy-rename-delete-layouts-templates"),
            ["LAYTHW"] = CadTexts.Get("ui.global-settings.thaw-all-layers"),
            ["LAYULK"] = CadTexts.Get("ui.global-settings.unlock-the-layer-of-an-object"),
            ["LAYUNISO"] = CadTexts.Get("ui.global-settings.restore-the-layers-before-layiso"),
            ["LAYVPI"] = CadTexts.Get("ui.global-settings.freeze-layers-in-all-viewports-but"),
            ["LEADER"] = CadTexts.Get("ui.global-settings.draw-a-leader-with-an-annotation"),
            ["LENGTHEN"] = CadTexts.Get("ui.global-settings.change-the-length-of-objects"),
            ["LINETYPE"] = CadTexts.Get("ui.global-settings.linetype-manager"),
            ["LIMITS"] = CadTexts.Get("ui.global-settings.set-the-drawing-limits-and-limit"),
            ["LIST"] = CadTexts.Get("ui.global-settings.list-the-data-of-objects"),
            ["DBLIST"] = CadTexts.Get("ui.global-settings.list-the-data-of-every-object"),
            ["LTSCALE"] = CadTexts.Get("ui.global-settings.set-the-global-linetype-scale"),
            ["LWEIGHT"] = CadTexts.Get("ui.global-settings.set-the-lineweight-of-new-objects-2"),
            ["MEASURE"] = CadTexts.Get("ui.global-settings.points-or-blocks-at-a-step"),
            ["MEASUREGEOM"] = CadTexts.Get("ui.global-settings.measure-distance-radius-angle-or-area"),
            ["MASSPROP"] = CadTexts.Get("ui.global-settings.area-moments-of-inertia-and-centroid"),
            ["MINSERT"] = CadTexts.Get("ui.global-settings.insert-a-block-as-rows-and"),
            ["MULTIPLE"] = CadTexts.Get("ui.global-settings.repeat-a-command-until-esc"),
            ["MLEADERALIGN"] = CadTexts.Get("ui.global-settings.line-up-multileaders"),
            ["MLEADERCOLLECT"] = CadTexts.Get("ui.global-settings.gather-block-multileaders-into-a-row"),
            ["MLEADEREDIT"] = CadTexts.Get("ui.global-settings.add-or-remove-leader-lines"),
            ["MLEADERCONTENTEDIT"] = CadTexts.Get("ui.global-settings.edit-the-text-of-a-multileader"),
            ["AIMLEADEREDITADD"] = CadTexts.Get("ui.global-settings.add-leader-lines-to-a-multileader"),
            ["AIMLEADEREDITREMOVE"] = CadTexts.Get("ui.global-settings.remove-leader-lines-from-a-multileader"),
            ["MLEADERSTYLE"] = CadTexts.Get("ui.global-settings.multileader-style-manager"),
            ["MLEDIT"] = CadTexts.Get("ui.global-settings.edit-multiline-crosses-tees-corners-and-2"),
            ["MLINE"] = CadTexts.Get("ui.global-settings.draw-parallel-lines-a-multiline"),
            ["MLSTYLE"] = CadTexts.Get("ui.global-settings.make-and-set-multiline-styles"),
            ["MSPACE"] = CadTexts.Get("ui.global-settings.work-in-model-space-through-a"),
            ["MTEDIT"] = CadTexts.Get("ui.global-settings.edit-paragraph-text"),
            ["NEW"] = CadTexts.Get("ui.global-settings.start-a-new-drawing-from-a"),
            ["QNEW"] = CadTexts.Get("ui.global-settings.start-a-new-drawing-from-the"),
            ["OFFSET"] = CadTexts.Get("ui.global-settings.copy-an-object-at-a-distance"),
            ["OLEOPEN"] = CadTexts.Get("ui.global-settings.open-an-ole-object-in-its"),
            ["OLERESET"] = CadTexts.Get("ui.global-settings.put-an-ole-object-back-to"),
            ["OOPS"] = CadTexts.Get("ui.global-settings.bring-back-the-last-erased-objects"),
            ["OVERKILL"] = CadTexts.Get("ui.global-settings.delete-duplicate-and-overlapping-objects"),
            ["PAGESETUP"] = CadTexts.Get("ui.global-settings.page-setup-manager"),
            ["PASTEBLOCK"] = CadTexts.Get("ui.global-settings.paste-the-clipboard-as-a-block"),
            ["PASTECLIP"] = CadTexts.Get("ui.global-settings.paste-from-the-clipboard"),
            ["PDFADJUST"] = CadTexts.Get("ui.global-settings.fade-contrast-and-monochrome-of-a-2"),
            ["PDFATTACH"] = CadTexts.Get("ui.global-settings.attach-a-pdf-as-an-underlay"),
            ["PDFCLIP"] = CadTexts.Get("ui.global-settings.clip-a-pdf-underlay-to-a"),
            ["PDFFRAME"] = CadTexts.Get("ui.global-settings.show-and-plot-the-frames-of"),
            ["PDFIMPORT"] = CadTexts.Get("ui.global-settings.a-page-of-a-pdf-as-2"),
            ["PDFLAYERS"] = CadTexts.Get("ui.global-settings.switch-the-layers-of-a-pdf"),
            ["PDFOSNAP"] = CadTexts.Get("ui.global-settings.object-snaps-on-the-geometry-of"),
            ["FRAME"] = CadTexts.Get("ui.global-settings.show-and-plot-the-frames-of-2"),
            ["PASTEORIG"] = CadTexts.Get("ui.global-settings.paste-at-the-original-coordinates"),
            ["PASTESPEC"] = CadTexts.Get("ui.global-settings.paste-in-a-chosen-format"),
            ["PDFSHX"] = CadTexts.Get("ui.global-settings.write-shx-text-as-searchable-words"),
            ["PEDIT"] = CadTexts.Get("ui.global-settings.edit-a-polyline"),
            ["PICKSTYLE"] = CadTexts.Get("ui.global-settings.status-toggle-group-selection"),
            ["PLAN"] = CadTexts.Get("ui.global-settings.view-the-plan-of-a-ucs"),
            ["PLOT"] = CadTexts.Get("ui.global-settings.plot-to-a-printer-or-a"),
            ["PLOTSTAMP"] = CadTexts.Get("ui.global-settings.set-the-plot-stamp"),
            ["PLOTSTYLE"] = CadTexts.Get("ui.global-settings.set-the-plot-style-of-new"),
            ["PLOTTRANSPARENCYOVERRIDE"] = CadTexts.Get("ui.global-settings.override-the-plot-transparency-setting-0"),
            ["PNGOUT"] = CadTexts.Get("ui.global-settings.save-the-view-as-a-png"),
            ["PSOUT"] = CadTexts.Get("ui.global-settings.write-an-area-of-the-drawing"),
            ["POINT"] = CadTexts.Get("ui.global-settings.draw-a-point"),
            ["POLYGON"] = CadTexts.Get("ui.global-settings.draw-a-regular-polygon"),
            ["PREVIEW"] = CadTexts.Get("ui.global-settings.plot-preview"),
            ["PROPERTIESCLOSE"] = CadTexts.Get("ui.global-settings.hide-properties"),
            ["PSPACE"] = CadTexts.Get("ui.global-settings.work-on-the-paper-of-a"),
            ["PTYPE"] = CadTexts.Get("ui.global-settings.point-style"),
            ["PUBLISH"] = CadTexts.Get("ui.global-settings.publish-several-sheets-to-pdf-or"),
            ["ETRANSMIT"] = CadTexts.Get("ui.global-settings.package-a-drawing-and-the-files"),
            ["-ETRANSMIT"] = CadTexts.Get("ui.global-settings.package-a-drawing-at-the-command"),
            ["PSETUPIN"] = CadTexts.Get("ui.global-settings.import-named-page-setups-from-another-2"),
            ["PURGE"] = CadTexts.Get("ui.global-settings.remove-unused-named-objects"),
            ["QDIM"] = CadTexts.Get("ui.global-settings.quick-dimensions-of-objects"),
            ["QLEADER"] = CadTexts.Get("ui.global-settings.quick-leader"),
            ["QPMODE"] = CadTexts.Get("ui.global-settings.turn-quick-properties-on-or-off"),
            ["QSELECT"] = CadTexts.Get("ui.global-settings.quick-select-by-properties"),
            ["QTEXT"] = CadTexts.Get("ui.global-settings.show-texts-as-boxes"),
            ["QUICKCALC"] = CadTexts.Get("ui.global-settings.quickcalc-calculator"),
            ["QUICKPROPERTIES"] = CadTexts.Get("ui.global-settings.quick-properties-of-the-selection"),
            ["QUIT"] = CadTexts.Get("ui.global-settings.close-the-program"),
            ["RAY"] = CadTexts.Get("ui.global-settings.draw-a-line-infinite-one-way"),
            ["RECOVER"] = CadTexts.Get("ui.global-settings.open-a-damaged-drawing-and-repair"),
            ["REDEFINE"] = CadTexts.Get("ui.global-settings.restore-a-command-disabled-by-undefine"),
            ["REDRAW"] = CadTexts.Get("ui.global-settings.refresh-the-view"),
            ["REDRAWALL"] = CadTexts.Get("ui.global-settings.refresh-every-view"),
            ["-REFEDIT"] = CadTexts.Get("ui.global-settings.edit-a-block-reference-in-place"),
            ["REFCLOSE"] = CadTexts.Get("ui.global-settings.save-or-discard-the-in-place"),
            ["REFEDIT"] = CadTexts.Get("ui.global-settings.edit-a-block-reference-in-place-2"),
            ["REFSET"] = CadTexts.Get("ui.global-settings.add-objects-to-the-working-set"),
            ["REGENALL"] = CadTexts.Get("ui.global-settings.regenerate-every-view"),
            ["REGION"] = CadTexts.Get("ui.global-settings.make-regions-from-closed-loops"),
            ["REINIT"] = CadTexts.Get("ui.global-settings.re-initialize-command-aliases-from-acad"),
            ["RENAME"] = CadTexts.Get("ui.global-settings.rename-named-objects"),
            ["RESETBLOCK"] = CadTexts.Get("ui.global-settings.reset-dynamic-blocks-to-their-defaults"),
            ["RESUME"] = CadTexts.Get("ui.global-settings.continue-a-script-paused-after-an"),
            ["REVCLOUD"] = CadTexts.Get("ui.global-settings.draw-a-revision-cloud"),
            ["REVCLOUDPROPERTIES"] = CadTexts.Get("ui.global-settings.change-the-arc-length-of-revision"),
            ["RIBBONCLOSE"] = CadTexts.Get("ui.global-settings.hide-the-ribbon"),
            ["RSCRIPT"] = CadTexts.Get("ui.global-settings.run-the-current-or-last-script"),
            ["SAVE"] = CadTexts.Get("ui.global-settings.save-the-drawing-under-a-file"),
            ["SAVEAS"] = CadTexts.Get("ui.global-settings.save-the-drawing-under-a-new"),
            ["SAVEALL"] = CadTexts.Get("ui.global-settings.save-every-drawing-with-changes"),
            ["STLOUT"] = CadTexts.Get("ui.global-settings.write-solids-to-an-stl-file"),
            ["SVGOUT"] = CadTexts.Get("ui.global-settings.write-objects-to-an-svg-file"),
            ["SCALELISTEDIT"] = CadTexts.Get("ui.global-settings.edit-the-list-of-scales"),
            ["SCALETEXT"] = CadTexts.Get("ui.global-settings.scale-texts-about-a-base-point"),
            ["SCRIPT"] = CadTexts.Get("ui.global-settings.run-a-script-of-commands"),
            ["ADDSELECTED"] = CadTexts.Get("ui.global-settings.draw-a-new-object-like-the"),
            ["SELECT"] = CadTexts.Get("ui.global-settings.select-objects-and-keep-them-selected"),
            ["SELECTALL"] = CadTexts.Get("ui.global-settings.select-all-objects"),
            ["SELECTSIMILAR"] = CadTexts.Get("ui.global-settings.select-objects-like-the-ones-picked"),
            ["SELECTSIMILARMODE"] = CadTexts.Get("ui.global-settings.which-properties-selectsimilar-matches"),
            ["SETBYLAYER"] = CadTexts.Get("ui.global-settings.set-object-properties-to-bylayer"),
            ["-SETBYLAYER"] = CadTexts.Get("ui.global-settings.set-object-properties-to-bylayer-asked"),
            ["SETBYLAYERMODE"] = CadTexts.Get("ui.global-settings.which-properties-setbylayer-sets"),
            ["REVERSE"] = CadTexts.Get("ui.global-settings.reverse-the-direction-of-lines-polylines"),
            ["CHPROP"] = CadTexts.Get("ui.global-settings.change-the-properties-of-objects"),
            ["CHSPACE"] = CadTexts.Get("ui.global-settings.move-objects-between-model-space-and"),
            ["BURST"] = CadTexts.Get("ui.global-settings.explode-blocks-keeping-the-attribute-values"),
            ["NCOPY"] = CadTexts.Get("ui.global-settings.copy-objects-held-in-a-block"),
            ["FLATTEN"] = CadTexts.Get("ui.global-settings.put-objects-flat-on-the-xy"),
            ["TCOUNT"] = CadTexts.Get("ui.global-settings.number-texts-in-the-order-asked"),
            ["TORIENT"] = CadTexts.Get("ui.global-settings.turn-texts-and-attributes-to-read"),
            ["BLOCKREPLACE"] = CadTexts.Get("ui.global-settings.replace-every-reference-of-a-block"),
            ["-BLOCKREPLACE"] = CadTexts.Get("ui.global-settings.replace-a-block-asked-on-the"),
            ["COPYM"] = CadTexts.Get("ui.global-settings.copy-with-repeat-divide-and-measure"),
            ["BCOUNT"] = CadTexts.Get("ui.global-settings.count-the-references-of-each-block"),
            ["TCASE"] = CadTexts.Get("ui.global-settings.change-the-case-of-texts-attributes"),
            ["-TCASE"] = CadTexts.Get("ui.global-settings.change-the-case-of-texts-asked"),
            ["TCIRCLE"] = CadTexts.Get("ui.global-settings.put-a-circle-slot-or-rectangle"),
            ["TEXTFIT"] = CadTexts.Get("ui.global-settings.stretch-a-text-to-fit-between"),
            ["TEXTMASK"] = CadTexts.Get("ui.global-settings.hide-what-lies-behind-texts"),
            ["TEXTUNMASK"] = CadTexts.Get("ui.global-settings.take-the-masks-off-texts"),
            ["PSTSCALE"] = CadTexts.Get("ui.global-settings.set-texts-to-a-height-on"),
            ["EXTRIM"] = CadTexts.Get("ui.global-settings.trim-everything-on-one-side-of"),
            ["MOCORO"] = CadTexts.Get("ui.global-settings.move-copy-rotate-and-scale-in"),
            ["BSCALE"] = CadTexts.Get("ui.global-settings.scale-blocks-about-their-own-insertion"),
            ["PSBSCALE"] = CadTexts.Get("ui.global-settings.scale-blocks-relative-to-paper-space"),
            ["ALIGNSPACE"] = CadTexts.Get("ui.global-settings.set-a-viewports-view-from-points"),
            ["CLIPIT"] = CadTexts.Get("ui.global-settings.clip-a-block-xref-or-image"),
            ["GETSEL"] = CadTexts.Get("ui.global-settings.select-by-the-layer-and-type"),
            ["SSX"] = CadTexts.Get("ui.global-settings.select-by-a-filter-taken-from"),
            ["FASTSEL"] = CadTexts.Get("ui.global-settings.select-the-objects-touching-the-one"),
            ["FSMODE"] = CadTexts.Get("ui.global-settings.whether-fastsel-chains-from-object-to"),
            ["QLATTACH"] = CadTexts.Get("ui.global-settings.attach-an-annotation-to-a-leader"),
            ["QLATTACHSET"] = CadTexts.Get("ui.global-settings.attach-the-nearest-annotations-to-leaders"),
            ["QLDETACHSET"] = CadTexts.Get("ui.global-settings.detach-the-annotations-of-leaders"),
            ["BREAKLINE"] = CadTexts.Get("ui.global-settings.draw-a-line-with-a-break"),
            ["EXOFFSET"] = CadTexts.Get("ui.global-settings.offset-several-objects-with-undo"),
            ["XLIST"] = CadTexts.Get("ui.global-settings.list-an-object-inside-a-block"),
            ["-XLIST"] = CadTexts.Get("ui.global-settings.list-a-nested-object-on-the"),
            ["DIMEX"] = CadTexts.Get("ui.global-settings.export-dimension-styles-to-a-file"),
            ["DIMIM"] = CadTexts.Get("ui.global-settings.import-dimension-styles-from-a-file"),
            ["BLOCKTOXREF"] = CadTexts.Get("ui.global-settings.replace-a-block-by-an-external"),
            ["-BLOCKTOXREF"] = CadTexts.Get("ui.global-settings.replace-a-block-by-an-xref"),
            ["LAYOUTMERGE"] = CadTexts.Get("ui.global-settings.move-the-objects-of-layouts-onto"),
            ["-LAYOUTMERGE"] = CadTexts.Get("ui.global-settings.merge-layouts-asked-on-the-command"),
            ["REVERT"] = CadTexts.Get("ui.global-settings.open-the-drawings-file-again-dropping"),
            ["TXTEXP"] = CadTexts.Get("ui.global-settings.explode-text-into-polylines"),
            ["DWGPROPS"] = CadTexts.Get("ui.global-settings.drawing-properties-summary-statistics-custom"),
            ["HYPERLINK"] = CadTexts.Get("ui.global-settings.attach-a-hyperlink-to-objects"),
            ["-HYPERLINK"] = CadTexts.Get("ui.global-settings.attach-or-remove-hyperlinks-asked-on"),
            ["GROUPEDIT"] = CadTexts.Get("ui.global-settings.add-objects-to-a-group-remove"),
            ["ATTREDEF"] = CadTexts.Get("ui.global-settings.redefine-a-block-keeping-its-references"),
            ["CLEANSCREENON"] = CadTexts.Get("ui.global-settings.hide-the-ribbon-and-the-palettes"),
            ["CLEANSCREENOFF"] = CadTexts.Get("ui.global-settings.show-the-ribbon-and-the-palettes"),
            ["SELECTIONCYCLING"] = CadTexts.Get("ui.global-settings.status-toggle-selection-cycling"),
            ["SETVAR"] = CadTexts.Get("ui.global-settings.list-or-set-system-variables"),
            ["SHOWPALETTES"] = CadTexts.Get("ui.global-settings.show-the-palettes-hidden"),
            ["SOLID"] = CadTexts.Get("ui.global-settings.draw-filled-triangles-and-quadrilaterals"),
            ["SPELL"] = CadTexts.Get("ui.global-settings.check-spelling"),
            ["SPLINE"] = CadTexts.Get("ui.global-settings.draw-a-spline"),
            ["SKETCH"] = CadTexts.Get("ui.global-settings.draw-freehand-lines-polylines-or-splines"),
            ["SPLINEDIT"] = CadTexts.Get("ui.global-settings.edit-a-spline"),
            ["STRETCH"] = CadTexts.Get("ui.global-settings.stretch-objects-crossed-by-a-window"),
            ["STYLE"] = CadTexts.Get("ui.global-settings.text-style"),
            ["STANDARDS"] = CadTexts.Get("ui.global-settings.associate-standards-files-with-the-drawing"),
            ["-STANDARDS"] = CadTexts.Get("ui.global-settings.associate-standards-files-typed"),
            ["CHECKSTANDARDS"] = CadTexts.Get("ui.global-settings.check-the-drawing-against-its-standards"),
            ["-CHECKSTANDARDS"] = CadTexts.Get("ui.global-settings.check-against-standards-typed-report-fix"),
            ["STATUS"] = CadTexts.Get("ui.global-settings.report-the-state-of-the-drawing"),
            ["TIME"] = CadTexts.Get("ui.global-settings.show-the-times-of-the-drawing"),
            ["STYLESMANAGER"] = CadTexts.Get("ui.global-settings.plot-style-tables-edit-make-and"),
            ["CONVERTCTB"] = CadTexts.Get("ui.global-settings.convert-a-colour-dependent-plot-style"),
            ["CONVERTPSTYLES"] = CadTexts.Get("ui.global-settings.switch-between-colour-dependent-and-named"),
            ["SUBTRACT"] = CadTexts.Get("ui.global-settings.take-regions-away-from-regions"),
            ["SUPERHATCH"] = CadTexts.Get("ui.global-settings.hatch-with-a-block-xref-image"),
            ["TABLE"] = CadTexts.Get("ui.global-settings.insert-a-table"),
            ["TABLEDIT"] = CadTexts.Get("ui.global-settings.edit-a-table-cell"),
            ["TABLEEXPORT"] = CadTexts.Get("ui.global-settings.export-a-table-to-a-csv"),
            ["TABLESTYLE"] = CadTexts.Get("ui.global-settings.table-style"),
            ["TEXTALIGN"] = CadTexts.Get("ui.global-settings.line-up-texts"),
            ["TEXTEDIT"] = CadTexts.Get("ui.global-settings.edit-text"),
            ["TEXTSCR"] = CadTexts.Get("ui.global-settings.show-the-text-window-with-the"),
            ["TEXTTOFRONT"] = CadTexts.Get("ui.global-settings.bring-text-and-dimensions-to-the"),
            ["TILEMODE"] = CadTexts.Get("ui.global-settings.switch-between-model-and-the-layout"),
            ["TOLERANCE"] = CadTexts.Get("ui.global-settings.geometric-tolerance-frame"),
            ["TRANSPARENCY"] = CadTexts.Get("ui.global-settings.status-toggle-show-transparency"),
            ["TRIM"] = CadTexts.Get("ui.global-settings.trim-objects-at-others"),
            ["TRACE"] = CadTexts.Get("ui.global-settings.draw-a-wide-path-as-filled"),
            ["TXT2MTXT"] = CadTexts.Get("ui.global-settings.combine-texts-into-one-mtext"),
            ["UPDATEFIELD"] = CadTexts.Get("ui.global-settings.evaluate-again-the-fields-of-the"),
            ["UCS"] = CadTexts.Get("ui.global-settings.set-the-user-coordinate-system"),
            ["UCSICON"] = CadTexts.Get("ui.global-settings.show-and-place-the-ucs-icon"),
            ["UCSMAN"] = CadTexts.Get("ui.global-settings.ucs-manager"),
            ["UNDEFINE"] = CadTexts.Get("ui.global-settings.disable-a-built-in-command-or"),
            ["UNDO"] = CadTexts.Get("ui.global-settings.undo-steps-marks-and-groups"),
            ["UNGROUP"] = CadTexts.Get("ui.global-settings.break-a-group-up"),
            ["UNION"] = CadTexts.Get("ui.global-settings.join-regions-into-one"),
            ["UNISOLATEOBJECTS"] = CadTexts.Get("ui.global-settings.show-the-objects-hidden-or-isolated"),
            ["UNITS"] = CadTexts.Get("ui.global-settings.drawing-units"),
            ["VIEW"] = CadTexts.Get("ui.global-settings.view-manager-named-views"),
            ["VPCLIP"] = CadTexts.Get("ui.global-settings.clip-a-viewport-to-a-boundary"),
            ["VPLAYER"] = CadTexts.Get("ui.global-settings.layers-frozen-in-viewports"),
            ["VPMAX"] = CadTexts.Get("ui.global-settings.maximize-a-layout-viewport"),
            ["VPMIN"] = CadTexts.Get("ui.global-settings.restore-the-maximized-viewport"),
            ["VPORTS"] = CadTexts.Get("ui.global-settings.split-the-model-area-into-tiles-2"),
            ["VPSCALE"] = CadTexts.Get("ui.global-settings.scale-of-a-viewport"),
            ["WBLOCK"] = CadTexts.Get("ui.global-settings.write-objects-or-a-block-to-2"),
            ["WIPEOUT"] = CadTexts.Get("ui.global-settings.hide-what-lies-under-an-outline"),
            ["WMFIN"] = CadTexts.Get("ui.global-settings.bring-a-windows-metafile-in-as"),
            ["WMFOUT"] = CadTexts.Get("ui.global-settings.write-objects-to-a-windows-metafile"),
            ["WORKSPACE"] = CadTexts.Get("ui.global-settings.switch-save-and-set-up-workspaces"),
            ["WSSAVE"] = CadTexts.Get("ui.global-settings.save-the-window-as-a-workspace"),
            ["-WSSAVE"] = CadTexts.Get("ui.global-settings.save-the-window-as-a-workspace-2"),
            ["WSSETTINGS"] = CadTexts.Get("ui.global-settings.set-up-the-workspaces"),
            ["XATTACH"] = CadTexts.Get("ui.global-settings.attach-a-drawing-as-an-xref"),
            ["XBIND"] = CadTexts.Get("ui.global-settings.bind-symbols-of-an-xref"),
            ["XCLIP"] = CadTexts.Get("ui.global-settings.clip-an-xref-or-block-to"),
            ["XLINE"] = CadTexts.Get("ui.global-settings.draw-an-infinite-line"),
            ["XOPEN"] = CadTexts.Get("ui.global-settings.open-an-xref-in-its-own"),
            ["XREF"] = CadTexts.Get("ui.global-settings.external-references-palette"),
        };

        private readonly MainViewModel _model;
        private readonly Dictionary<string, IReadOnlyList<GlobalSettingSection>> _pages = new Dictionary<
            string,
            IReadOnlyList<GlobalSettingSection>
        >(StringComparer.Ordinal);
        private GlobalSettings _working;
        private string _openedJson;
        private GlobalSettingCategory _category;
        private CadSupportFolders _roots = CadSupportFolders.Default;
        private string _search = string.Empty;
        private string _notice = string.Empty;
        private List<ShortcutRowViewModel> _allShortcuts = new List<ShortcutRowViewModel>();

        /// <summary>Makes the view model over a copy of the window's settings.</summary>
        /// <param name="model">The window's view model.</param>
        /// <param name="category">The tab shown first, or the category of the window before it had tabs, which stands for one (see <see cref="SelectTab"/>); null for the tab shown last, Files the first time.</param>
        /// <exception cref="ArgumentNullException">Thrown when the window's view model is null.</exception>
        public GlobalSettingsViewModel(MainViewModel model, string category = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            Categories = new[]
            {
                new GlobalSettingCategory(
                    CadTexts.Get("ui.global-settings.appearance"),
                    CadTexts.Get("ui.global-settings.applies-to-every-drawing-on-this")
                ),
                new GlobalSettingCategory(
                    CadTexts.Get("ui.global-settings.canvas-and-cursor"),
                    CadTexts.Get("ui.global-settings.how-the-canvas-zooms-picks-and")
                ),
                new GlobalSettingCategory(
                    CadTexts.Get("ui.global-settings.units-and-rounding"),
                    CadTexts.Get("ui.global-settings.units-are-millimetres-throughout-these-settings")
                ),
                new GlobalSettingCategory(
                    CadTexts.Get("ui.global-settings.text-and-fonts"),
                    CadTexts.Get("ui.global-settings.the-font-of-the-app-what")
                ),
                new GlobalSettingCategory(
                    CadTexts.Get("ui.global-settings.folder-preference"),
                    CadTexts.Get("ui.global-settings.where-the-files-a-drawing-names")
                ),
                new GlobalSettingCategory(
                    CadTexts.Get("ui.global-settings.security"),
                    CadTexts.Get("ui.global-settings.where-autolisp-and-python-code-may"),
                    true
                ),
                new GlobalSettingCategory(
                    CadTexts.Get("ui.global-settings.shortcuts"),
                    CadTexts.Get("ui.global-settings.commands-aliases-and-keys-default-to")
                ),
                new GlobalSettingCategory(
                    CadTexts.Get("ui.global-settings.save-and-export"),
                    CadTexts.Get("ui.global-settings.where-drawings-are-saved-how-often")
                ),
            };
            CategoryCommand = new DelegateCommand(p =>
                SelectedCategory = Categories.FirstOrDefault(c =>
                    c.Name == (p as string ?? (p as GlobalSettingCategory)?.Name)
                )
            );
            ResetCommand = new DelegateCommand(_ => Reset());
            BrowsePythonCommand = new DelegateCommand(_ =>
            {
                string path = BrowsePythonFile?.Invoke();

                if (!string.IsNullOrWhiteSpace(path))
                {
                    PythonPath = path;
                }
            });
            MakeSecurityCommands();
            ResetShortcutsCommand = new DelegateCommand(_ => FillShortcuts(true));
            ImportPgpCommand = new DelegateCommand(_ =>
            {
                string path = BrowsePgpFile?.Invoke();

                if (!string.IsNullOrWhiteSpace(path))
                {
                    ImportPgp(path);
                }
            });
            AddFontFolderCommand = new DelegateCommand(p => FontFolders.Add(new FontFolderRow(p as string)));
            RemoveFontFolderCommand = new DelegateCommand(p => FontFolders.Remove(p as FontFolderRow));
            AddFontSubstitutionCommand = new DelegateCommand(_ =>
                FontSubstitutions.Add(new FontSubstitutionRow(string.Empty, string.Empty))
            );
            RemoveFontSubstitutionCommand = new DelegateCommand(p =>
                FontSubstitutions.Remove(p as FontSubstitutionRow)
            );
            AddSupportFolderCommand = new DelegateCommand(p => SupportFolders.Add(new FontFolderRow(p as string)));
            RemoveSupportFolderCommand = new DelegateCommand(p => SupportFolders.Remove(p as FontFolderRow));
            OpenDefaultFolderCommand = new DelegateCommand(
                p =>
                {
                    if (p is DefaultFolderRow row)
                    {
                        OpenFolder?.Invoke(row.Folder);
                    }
                },
                p => p is DefaultFolderRow row && row.Exists
            );
            LoadDefaultFolders();
            ApplyCommand = new DelegateCommand(_ => Apply(), _ => !HasErrors);
            OkCommand = new DelegateCommand(_ => Ok(), _ => !HasErrors);
            CancelCommand = new DelegateCommand(_ => CloseRequested?.Invoke(this, false));
            MakeOptionsCommands();
            FontFolders.CollectionChanged += (s, e) => OnFolderListChanged(OptionsFileList.Font);
            SupportFolders.CollectionChanged += (s, e) => OnFolderListChanged(OptionsFileList.Support);
            TrustedFolders.CollectionChanged += (s, e) => OnFolderListChanged(OptionsFileList.Trusted);
            Load(_model.Settings.Clone());
            _openedJson = _working.ToJson();
            _category = Categories.FirstOrDefault(c =>
                string.Equals(c.Name, category, StringComparison.OrdinalIgnoreCase)
            ) ?? Categories[0];

            // With no name, the tab shown last, in this run or one before; Files the first time.
            if (!SelectTab(category) && !SelectTab(_model.LastOptionsTab))
            {
                SelectedTab = Tabs[0];
            }
        }

        /// <summary>Raised when the dialog is to close: true after OK, false after Cancel.</summary>
        public event EventHandler<bool> CloseRequested;

        /// <summary>Gets the settings being edited.</summary>
        public GlobalSettings Working => _working;

        /// <summary>Gets the categories of the window before it had tabs, in their old order: the groups the settings' rows are kept in, and names that stand for tabs (see <see cref="SelectTab"/>).</summary>
        public IReadOnlyList<GlobalSettingCategory> Categories { get; }

        /// <summary>Gets or sets the category whose rows <see cref="Sections"/> gives; the one an old name stood for after <see cref="SelectTab"/>.</summary>
        public GlobalSettingCategory SelectedCategory
        {
            get => _category;
            set
            {
                if (value != null && Set(ref _category, value))
                {
                    RaisePage();
                }
            }
        }

        /// <summary>Gets the line on top of the page.</summary>
        public string Intro => _category.Intro;

        /// <summary>Gets the sections of the page shown.</summary>
        public IReadOnlyList<GlobalSettingSection> Sections =>
            _pages.TryGetValue(_category.Name, out IReadOnlyList<GlobalSettingSection> page)
                ? page
                : Array.Empty<GlobalSettingSection>();

        /// <summary>Gets whether the shortcuts are shown.</summary>
        public bool IsShortcutsPage => _category.Name == "Shortcuts";

        /// <summary>Gets whether Text and fonts is shown, with the table of the fonts drawn in others under its rows.</summary>
        public bool IsTextAndFontsPage => _category.Name == "Text and fonts";

        /// <summary>Gets whether Folder preference is shown: the font search folders and the support file search folders.</summary>
        public bool IsFolderPreferencePage => _category.Name == "Folder preference";

        /// <summary>Gets the folders fonts are looked for in, in order, edited in place; a blank one is left out.</summary>
        public ObservableCollection<FontFolderRow> FontFolders { get; } = new ObservableCollection<FontFolderRow>();

        /// <summary>Gets the fonts drawn in others, edited in place; a row of a blank name is left out.</summary>
        public ObservableCollection<FontSubstitutionRow> FontSubstitutions { get; } =
            new ObservableCollection<FontSubstitutionRow>();

        /// <summary>Gets the command of Add folder: the folder given, else a blank row to type it in.</summary>
        public ICommand AddFontFolderCommand { get; }

        /// <summary>Gets the command that takes a folder out of the list, given its row.</summary>
        public ICommand RemoveFontFolderCommand { get; }

        /// <summary>Gets the command of Add substitution: a blank row to type it in.</summary>
        public ICommand AddFontSubstitutionCommand { get; }

        /// <summary>Gets the command that takes a substitution out of the table, given its row.</summary>
        public ICommand RemoveFontSubstitutionCommand { get; }

        /// <summary>Gets the support file search folders, where linetype (.lin) and hatch pattern (.pat) files are looked for, in order, edited in place; a blank one is left out.</summary>
        public ObservableCollection<FontFolderRow> SupportFolders { get; } = new ObservableCollection<FontFolderRow>();

        /// <summary>Gets the command of Add folder under the support file search folders: the folder given, else a blank row to type it in.</summary>
        public ICommand AddSupportFolderCommand { get; }

        /// <summary>Gets the command that takes a support folder out of the list, given its row.</summary>
        public ICommand RemoveSupportFolderCommand { get; }

        /// <summary>Gets the Fonts folder beside the dll, a read-only row that is not saved into the settings.</summary>
        public ObservableCollection<DefaultFolderRow> DefaultFontFolders { get; } =
            new ObservableCollection<DefaultFolderRow>();

        /// <summary>Gets the Hatches, Linetypes, Lisps and DrawingTemplates folders beside the dll, read-only rows that are not saved into the settings (the Pythons folder is a row of the Python section, <see cref="DefaultPythonFolders"/>).</summary>
        public ObservableCollection<DefaultFolderRow> DefaultSupportFolders { get; } =
            new ObservableCollection<DefaultFolderRow>();

        /// <summary>Gets the Pythons folder beside the dll, a read-only row of the Python section that is not saved into the settings.</summary>
        public ObservableCollection<DefaultFolderRow> DefaultPythonFolders { get; } =
            new ObservableCollection<DefaultFolderRow>();

        /// <summary>
        /// Gets the Python Startup Suite as the settings hold it, one tool of it to a line, in the order they load, or a line
        /// that says it is empty and where it is filled. Read-only: Load/Unload Applications changes the suite, by At start.
        /// </summary>
        public string PythonStartupSuiteText =>
            _working.PythonStartupSuite.Count == 0
                ? CadTexts.Get("ui.global-settings.none-tick-at-start-of-a")
                : string.Join("\n", _working.PythonStartupSuite);

        /// <summary>Gets the command of Open folder on a default folder, given its row; off where the folder is missing.</summary>
        public ICommand OpenDefaultFolderCommand { get; }

        /// <summary>Gets or sets how the window opens a folder in Explorer; null does nothing, as in a test.</summary>
        public Action<string> OpenFolder { get; set; }

        /// <summary>Gets the line that says where fonts are looked for, in order.</summary>
        public string FontOrderText => CadTexts.Get("ui.global-settings.searched-in-order-truetype-fonts-installed");

        /// <summary>Gets the line that says where hatch pattern files are looked for, in order.</summary>
        public string HatchOrderText => CadTexts.Get("ui.global-settings.hatch-patterns-searched-in-order-the");

        /// <summary>Gets the line that says where linetype files are looked for, in order.</summary>
        public string LinetypeOrderText => CadTexts.Get("ui.global-settings.linetypes-searched-in-order-the-folders");

        /// <summary>Gets or sets the default folders shown, which a test points at a folder of its own; the rows are made again.</summary>
        internal CadSupportFolders SupportRoots
        {
            get => _roots;
            set
            {
                _roots = value ?? CadSupportFolders.Default;
                LoadDefaultFolders();

                if (FileNodes.Count > 0)
                {
                    BuildFilesTree();
                }
            }
        }

        private void LoadDefaultFolders()
        {
            DefaultFontFolders.Clear();
            DefaultSupportFolders.Clear();
            DefaultPythonFolders.Clear();
            DefaultFontFolders.Add(
                new DefaultFolderRow(
                    CadTexts.Get("ui.global-settings.fonts-2"),
                    _roots.FolderOf(CadSupportKind.Fonts),
                    OpenDefaultFolderCommand
                )
            );
            DefaultSupportFolders.Add(
                new DefaultFolderRow(
                    CadTexts.Get("ui.global-settings.hatch-patterns"),
                    _roots.FolderOf(CadSupportKind.Hatches),
                    OpenDefaultFolderCommand
                )
            );
            DefaultSupportFolders.Add(
                new DefaultFolderRow(
                    CadTexts.Get("ui.global-settings.linetypes"),
                    _roots.FolderOf(CadSupportKind.Linetypes),
                    OpenDefaultFolderCommand
                )
            );
            DefaultSupportFolders.Add(
                new DefaultFolderRow(
                    CadTexts.Get("ui.global-settings.lisps"),
                    _roots.FolderOf(CadSupportKind.Lisps),
                    OpenDefaultFolderCommand
                )
            );
            DefaultSupportFolders.Add(
                new DefaultFolderRow(
                    CadTexts.Get("ui.global-settings.drawing-templates"),
                    _roots.FolderOf(CadSupportKind.DrawingTemplates),
                    OpenDefaultFolderCommand
                )
            );
            DefaultPythonFolders.Add(
                new DefaultFolderRow(
                    CadTexts.Get("ui.global-settings.pythons"),
                    _roots.FolderOf(CadSupportKind.Pythons),
                    OpenDefaultFolderCommand
                )
            );
        }

        /// <summary>Gets the commands of the Shortcuts page, as the search finds them.</summary>
        public ObservableCollection<ShortcutRowViewModel> Shortcuts { get; } =
            new ObservableCollection<ShortcutRowViewModel>();

        /// <summary>Gets or sets the search of the Shortcuts page: a command, an alias or a key, in part.</summary>
        public string ShortcutSearch
        {
            get => _search;
            set
            {
                if (Set(ref _search, value ?? string.Empty))
                {
                    FilterShortcuts();
                }
            }
        }

        /// <summary>Gets whether a value is refused or a shortcut clashes, so that Apply and OK wait.</summary>
        public bool HasErrors =>
            _pages.Values.SelectMany(p => p).SelectMany(s => s.Rows).Any(r => r.HasError)
            || Tabs.SelectMany(t => t.Rows).Any(r => r.HasError)
            || _allShortcuts.Any(r => r.HasConflict);

        /// <summary>Gets a line at the foot: what Apply or OK did, or why not.</summary>
        public string Notice
        {
            get => _notice;
            private set => Set(ref _notice, value ?? string.Empty);
        }

        /// <summary>Gets the command that shows a category, given it or its name.</summary>
        public ICommand CategoryCommand { get; }

        /// <summary>Gets the command of Reset to defaults: every category back to its defaults, not applied until Apply or OK.</summary>
        public ICommand ResetCommand { get; }

        /// <summary>Gets the command of Reset to AutoCAD defaults on the Shortcuts page.</summary>
        public ICommand ResetShortcutsCommand { get; }

        /// <summary>Gets the command of Import acad.pgp… on the Shortcuts page: a file asked for through <see cref="BrowsePgpFile"/>, then <see cref="ImportPgp"/>.</summary>
        public ICommand ImportPgpCommand { get; }

        /// <summary>Gets or sets how the window asks for a .pgp file: its path, or null where none was chosen.</summary>
        public Func<string> BrowsePgpFile { get; set; }

        /// <summary>Gets the command of Browse… in the Python section of Folder preference: a python.exe asked for through <see cref="BrowsePythonFile"/>, then set as <see cref="PythonPath"/>.</summary>
        public ICommand BrowsePythonCommand { get; }

        /// <summary>Gets or sets how the window asks for a python.exe: its path, or null where none was chosen.</summary>
        public Func<string> BrowsePythonFile { get; set; }

        /// <summary>Gets or sets how the window asks for a colour of Select Color... in a colour row: given the colour as 0xRRGGBB, the colour chosen, or null where it was cancelled.</summary>
        public Func<int, int?> PickColour { get; set; }

        /// <summary>Gets whether the Python section of Folder preference is shown: where the app uses Python (PYRUN and PYLOAD are there).</summary>
        public bool IsPythonUsed => _model.UsesPython;

        /// <summary>
        /// Gets or sets the python.exe, or the folder holding it, that the Python tools and PYRUN use: empty for the
        /// Python found on the machine. Setting it finds the Python again, so that <see cref="PythonFound"/>,
        /// <see cref="PythonSource"/> and <see cref="PythonPassedOver"/> follow; it is applied with the other settings.
        /// </summary>
        public string PythonPath
        {
            get => _working.PythonPath;
            set
            {
                _working.PythonPath = value;
                _python = null;
                Raise(nameof(PythonPath));
                RaisePython();
            }
        }

        /// <summary>Gets the Python the path above gives, as the environment says it: its version and program, or why none is usable, exactly as the command line words it.</summary>
        public string PythonFound =>
            PythonEnvironment.IsUsable ? PythonEnvironment.ToString() : PythonEnvironment.Problem;

        /// <summary>Gets whether the Python found can be used.</summary>
        public bool IsPythonUsable => PythonEnvironment.IsUsable;

        /// <summary>Gets where the Python was looked for: Global settings, Registry (PEP 514), Bundled with OpenCAD2D, or Automatic: nothing usable.</summary>
        public string PythonSource =>
            PythonEnvironment.Source ?? CadTexts.Get("ui.global-settings.automatic-nothing-usable");

        /// <summary>Gets the candidates the finder left out, each with its reason, in the order it looked at them.</summary>
        public IReadOnlyList<string> PythonPassedOver => PythonEnvironment.PassedOver;

        /// <summary>Gets whether any candidate was passed over.</summary>
        public bool HasPythonPassedOver => PythonEnvironment.PassedOver.Count > 0;

        /// <summary>Gets whether a Python tool has a process running in this session: a path set now takes effect when a tool's process starts again.</summary>
        public bool HasPythonStarted => _model.HasPythonStarted;

        private PythonInstallation _python;

        // The environment the path in the box gives, found again whenever the text changes.
        private PythonInstallation PythonEnvironment =>
            _python ?? (_python = PythonInstallation.Find(_working.PythonPath));

        private void RaisePython()
        {
            Raise(nameof(PythonFound));
            Raise(nameof(IsPythonUsable));
            Raise(nameof(PythonSource));
            Raise(nameof(PythonPassedOver));
            Raise(nameof(HasPythonPassedOver));
            Raise(nameof(HasPythonStarted));
        }

        /// <summary>Gets the command of Apply.</summary>
        public ICommand ApplyCommand { get; }

        /// <summary>Gets the command of OK.</summary>
        public ICommand OkCommand { get; }

        /// <summary>Gets the command of Cancel.</summary>
        public ICommand CancelCommand { get; }

        /// <summary>Finds a row of a category by its label.</summary>
        /// <param name="category">The category's name.</param>
        /// <param name="label">The row's label.</param>
        /// <returns>The row, or null.</returns>
        public GlobalSettingRow Row(string category, string label) =>
            _pages.TryGetValue(category, out IReadOnlyList<GlobalSettingSection> page)
                ? page.SelectMany(s => s.Rows).FirstOrDefault(r => r.Label == label)
                : null;

        /// <summary>Gives the window the settings edited, at once; nothing is saved.</summary>
        /// <returns>Whether they were applied: false while a value is refused, a layer does not read or a shortcut clashes.</returns>
        public bool Apply() => _model.Document?.TellingVariables(ApplyAll) ?? ApplyAll();

        private bool ApplyAll()
        {
            if (!Commit())
            {
                return false;
            }

            // Apply only the keys this dialog changed since it opened (or last applied), keeping every key changed
            // elsewhere while the dialog was open (palette bounds, status bar items, toggles, records, plugin state).
            // The aliases changed go to acad.pgp first; those it then holds are the file's, and the settings do not keep them.
            IReadOnlyDictionary<string, string> rows = AliasesOfRows();
            _model.SaveAliasesToPgp(_aliasesShown, rows);
            _pgpShown = PgpAliasesNow();
            SetWorkingShortcuts();
            _aliasesShown = rows;
            _settingsBase = _working.Aliases;
            GlobalSettings merged = _working.WithChangesAppliedTo(_openedJson, _model.Settings);
            _model.ApplySettings(merged);
            _openedJson = _working.ToJson();
            Notice = CadTexts.Get("ui.global-settings.applied");
            return true;
        }

        /// <summary>Applies the settings edited and saves them to the window's settings file, then closes.</summary>
        /// <returns>Whether they were applied and saved.</returns>
        public bool Ok()
        {
            if (!Apply())
            {
                return false;
            }

            try
            {
                _model.Settings.SaveChanged(_model.SettingsPath);

                if (_model.Settings.LastSaveSkipped)
                {
                    _model.NoteSettingsSaveSkipped(_model.SettingsPath);
                }
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                )
            {
                Notice = CadTexts.Format("ui.global-settings.applied-but-not-saved", ex.Message);
                return false;
            }

            CloseRequested?.Invoke(this, true);
            return true;
        }

        /// <summary>
        /// Puts every category back to its defaults, and the widths of DRAWINGS, PROPERTIES and an extension's panel back to
        /// their first ones, not applied until Apply or OK; what the settings remember (the commands used, the misspellings
        /// corrected, the recent files) is kept.
        /// </summary>
        public void Reset()
        {
            var defaults = new GlobalSettings();
            defaults.CopyRecordsFrom(_working);
            defaults.KeepUnreadFrom(_working);
            // The files answered Always Load are the user's answers, as the records are: Forget is the way to take them back.
            defaults.AlwaysLoadedFiles = _working.AlwaysLoadedFiles;
            Load(defaults);
            Notice = CadTexts.Get("ui.global-settings.every-category-is-back-to-its");
        }

        private void Load(GlobalSettings settings)
        {
            _working = settings;
            _loading = true;
            _drawingValues.Clear();
            Build();
            FontFolders.Clear();
            FontSubstitutions.Clear();

            foreach (string folder in settings.FontSearchFolders)
            {
                FontFolders.Add(new FontFolderRow(folder));
            }

            foreach (KeyValuePair<string, string> pair in settings.FontSubstitutions)
            {
                FontSubstitutions.Add(new FontSubstitutionRow(pair.Key, pair.Value));
            }

            SupportFolders.Clear();

            foreach (string folder in settings.SupportSearchFolders)
            {
                SupportFolders.Add(new FontFolderRow(folder));
            }

            LoadTrustedFolders();
            FillShortcuts(false);
            _aliasesShown = _aliasesShown ?? AliasesOfRows();
            _loading = false;
            BuildTabs();
            BuildFilesTree();
            RaisePage();
        }

        /// <summary>Takes the pages that are edited in place, the folders, the font substitutions and the shortcuts, into the settings edited; false, said in the notice, where one does not read.</summary>
        private bool Commit()
        {
            if (HasErrors)
            {
                Notice = CadTexts.Get("ui.global-settings.put-the-values-in-red-right");
                return false;
            }

            if (!ApplyDrawingValues())
            {
                return false;
            }

            try
            {
                _working.FontSearchFolders = FontFolders.Select(r => r.Folder).ToList();
                _working.SupportSearchFolders = SupportFolders.Select(r => r.Folder).ToList();
                _working.SetFontSubstitutions(
                    FontSubstitutions.Select(r => new KeyValuePair<string, string>(r.Font, r.DrawnIn))
                );
                SetWorkingShortcuts();
            }
            catch (ArgumentException ex)
            {
                Notice = ex.Message.Split('\n')[0].Trim();
                return false;
            }

            return true;
        }

        private void Build()
        {
            GlobalSettings s = _working;
            _pages["Appearance"] = new[]
            {
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.colours"),
                    new[]
                    {
                        Choice(
                            CadTexts.Get("ui.global-settings.mode"),
                            new[] { CadTexts.Get("ui.global-settings.dark") },
                            () => CadTexts.Get("ui.global-settings.dark"),
                            v => { }
                        ),
                        Colour(
                            CadTexts.Get("ui.global-settings.canvas-background"),
                            () => s.CanvasBackground,
                            v => s.CanvasBackground = v
                        ),
                        Colour(CadTexts.Get("ui.global-settings.paper"), () => s.Paper, v => s.Paper = v),
                        Colour(
                            CadTexts.Get("ui.global-settings.block-editor-background"),
                            () => s.BlockEditorBackground,
                            v => s.BlockEditorBackground = v
                        ),
                        Colour(
                            CadTexts.Get("ui.global-settings.visible-lines-on-dark"),
                            () => s.VisibleLines,
                            v => s.VisibleLines = v
                        ),
                        Colour(
                            CadTexts.Get("ui.global-settings.selected-objects"),
                            () => s.Selection,
                            v => s.Selection = v
                        ),
                        Colour(CadTexts.Get("ui.global-settings.grip"), () => s.Grip, v => s.Grip = v),
                        Colour(
                            CadTexts.Get("ui.global-settings.table-indicator"),
                            () => s.TableIndicatorColor,
                            v => s.TableIndicatorColor = v
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.cursor"),
                    new[]
                    {
                        Number(
                            CadTexts.Get("ui.global-settings.crosshair-size"),
                            CadTexts.Get("ui.global-settings.of-screen"),
                            () => s.CrosshairPercent,
                            v => s.CrosshairPercent = v
                        ),
                        Number(
                            CadTexts.Get("ui.global-settings.pickbox"),
                            "px",
                            () => s.PickboxPixels,
                            v => s.PickboxPixels = Whole(v)
                        ),
                        Number(
                            CadTexts.Get("ui.global-settings.grip-size"),
                            "px",
                            () => s.GripSize,
                            v => s.GripSize = Whole(v)
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.display"),
                    new[]
                    {
                        Toggle(CadTexts.Get("ui.global-settings.grid"), () => s.Grid, v => s.Grid = v),
                        Toggle(
                            CadTexts.Get("ui.global-settings.show-lineweights"),
                            () => s.ShowLineWeights,
                            v => s.ShowLineWeights = v
                        ),
                        Toggle(
                            CadTexts.Get("ui.global-settings.draw-text-too-small-to-read"),
                            () => s.SmallTextAsBars,
                            v => s.SmallTextAsBars = v
                        ),
                    }
                ),
            };

            CadSnapModes[] snaps =
            {
                CadSnapModes.Endpoint,
                CadSnapModes.Midpoint,
                CadSnapModes.Center,
                CadSnapModes.Quadrant,
                CadSnapModes.Intersection,
                CadSnapModes.Perpendicular,
                CadSnapModes.Tangent,
                CadSnapModes.Nearest,
                CadSnapModes.Node,
                CadSnapModes.GeometricCenter,
                CadSnapModes.Extension,
                CadSnapModes.Insertion,
                CadSnapModes.ApparentIntersection,
                CadSnapModes.Parallel,
            };
            _pages["Canvas and cursor"] = new[]
            {
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.zoom-and-pan"),
                    new[]
                    {
                        Number(
                            CadTexts.Get("ui.global-settings.wheel-zoom-factor"),
                            "×",
                            () => s.WheelZoomFactor,
                            v => s.WheelZoomFactor = v
                        ),
                        Toggle(
                            CadTexts.Get("ui.global-settings.reverse-the-wheel"),
                            () => s.WheelZoomReversed,
                            v => s.WheelZoomReversed = v
                        ),
                        Info(
                            CadTexts.Get("ui.global-settings.zoom-about-the-cursor"),
                            CadTexts.Get("ui.global-settings.always")
                        ),
                        Info(
                            CadTexts.Get("ui.global-settings.middle-double-click"),
                            CadTexts.Get("ui.global-settings.zoom-extents")
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.selection"),
                    new[]
                    {
                        // PICKAUTO's 1, implied windowing, and PICKFIRST, which the Selection tab of Options shows as check boxes.
                        AppBit(CadTexts.Get("ui.global-settings.window-left-to-right"), "PICKAUTO", 5, 1),
                        Info(
                            CadTexts.Get("ui.global-settings.crossing-right-to-left"),
                            CadTexts.Get("ui.global-settings.on")
                        ),
                        AppToggle(CadTexts.Get("ui.global-settings.select-first-then-command"), "PICKFIRST", true),
                        Toggle(
                            CadTexts.Get("ui.global-settings.select-by-dragging"),
                            () => s.SelectByDragging,
                            v => s.SelectByDragging = v
                        ),
                        Toggle(
                            CadTexts.Get("ui.global-settings.selection-preview-when-a-command-is"),
                            () => (s.SelectionPreview & 2) != 0,
                            v => s.SelectionPreview = v ? s.SelectionPreview | 2 : s.SelectionPreview & ~2
                        ),
                        Toggle(
                            CadTexts.Get("ui.global-settings.selection-preview-when-no-command-is"),
                            () => (s.SelectionPreview & 1) != 0,
                            v => s.SelectionPreview = v ? s.SelectionPreview | 1 : s.SelectionPreview & ~1
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.object-snaps"),
                    new[]
                    {
                        new GlobalSettingRow(
                            GlobalSettingKind.Checks,
                            CadTexts.Get("ui.global-settings.snap-to"),
                            null,
                            () => string.Empty,
                            null,
                            Changed,
                            checks: snaps
                                .Select(m => new GlobalSettingCheck(
                                    m == CadSnapModes.Center ? CadTexts.Get("ui.global-settings.centre")
                                        : m == CadSnapModes.GeometricCenter
                                            ? CadTexts.Get("ui.global-settings.geometric-centre")
                                        : m == CadSnapModes.ApparentIntersection
                                            ? CadTexts.Get("ui.global-settings.apparent-intersection")
                                        : m == CadSnapModes.Endpoint ? CadTexts.Get("ui.global-settings.snap.endpoint")
                                        : m == CadSnapModes.Midpoint ? CadTexts.Get("ui.global-settings.snap.midpoint")
                                        : m == CadSnapModes.Node ? CadTexts.Get("ui.global-settings.snap.node")
                                        : m == CadSnapModes.Quadrant ? CadTexts.Get("ui.global-settings.snap.quadrant")
                                        : m == CadSnapModes.Intersection
                                            ? CadTexts.Get("ui.global-settings.snap.intersection")
                                        : m == CadSnapModes.Insertion
                                            ? CadTexts.Get("ui.global-settings.snap.insertion")
                                        : m == CadSnapModes.Perpendicular
                                            ? CadTexts.Get("ui.global-settings.snap.perpendicular")
                                        : m == CadSnapModes.Tangent ? CadTexts.Get("ui.global-settings.snap.tangent")
                                        : m == CadSnapModes.Nearest ? CadTexts.Get("ui.global-settings.snap.nearest")
                                        : m == CadSnapModes.Extension
                                            ? CadTexts.Get("ui.global-settings.snap.extension")
                                        : m == CadSnapModes.Parallel ? CadTexts.Get("ui.global-settings.snap.parallel")
                                        : m.ToString(),
                                    () => (s.Snaps & m) != 0,
                                    on =>
                                    {
                                        s.Snaps = on ? s.Snaps | m : s.Snaps & ~m;
                                        Changed();
                                    }
                                ))
                                .ToList()
                        ),
                        Number(
                            CadTexts.Get("ui.global-settings.aperture"),
                            "px",
                            () => s.AperturePixels,
                            v => s.AperturePixels = Whole(v)
                        ),
                        Number(
                            CadTexts.Get("ui.global-settings.polar-angle"),
                            "°",
                            () => s.PolarAngle,
                            v => s.PolarAngle = v
                        ),
                        Toggle(
                            CadTexts.Get("ui.global-settings.f3-toggles-snaps"),
                            () => s.F3TogglesSnaps,
                            v => s.F3TogglesSnaps = v
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.input"),
                    new[]
                    {
                        Toggle(
                            CadTexts.Get("ui.global-settings.dynamic-input-at-the-cursor-dyn"),
                            () => s.DynamicInput,
                            v => s.DynamicInput = v
                        ),
                        Info(
                            CadTexts.Get("ui.global-settings.command-line"),
                            CadTexts.Get("ui.global-settings.ctrl-9-shows-or-hides-it")
                        ),
                        Number(
                            CadTexts.Get("ui.global-settings.command-history-kept"),
                            CadTexts.Get("ui.global-settings.lines"),
                            () => s.CommandHistoryLinesKept,
                            v =>
                                s.CommandHistoryLinesKept = Within(
                                    Whole(v),
                                    GlobalSettings.CommandHistoryLinesKeptLeast,
                                    GlobalSettings.CommandHistoryLinesKeptMost
                                )
                        ),
                    }
                ),
            };

            GlobalSettingRow lengthExample = Info(CadTexts.Get("ui.global-settings.example"), null, () =>
                CadTexts.Format("ui.global-settings.mm", s.FormatNumber(12345.678, s.CoordinateDecimals))
            );
            GlobalSettingRow angleExample = Info(CadTexts.Get("ui.global-settings.example"), null, () =>
                s.FormatNumber(30.0, s.AngleDecimals) + "°"
            );
            // The OpenCAD2D tab shows both examples on one line, as the design does.
            _numbersExample = Info(CadTexts.Get("ui.global-settings.example"), null, () =>
                CadTexts.Format(
                    "ui.global-settings.mm-2",
                    s.FormatNumber(12345.678, s.CoordinateDecimals),
                    s.FormatNumber(30.0, s.AngleDecimals)
                )
            );
            Action examples = () =>
            {
                lengthExample.Refresh();
                angleExample.Refresh();
                _numbersExample.Refresh();
            };
            _pages["Units and rounding"] = new[]
            {
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.lengths"),
                    new[]
                    {
                        Info(CadTexts.Get("ui.global-settings.unit"), "mm"),
                        Number(
                            CadTexts.Get("ui.global-settings.coordinate-decimals"),
                            null,
                            () => s.CoordinateDecimals,
                            v => s.CoordinateDecimals = Whole(v),
                            examples
                        ),
                        Choice(
                            CadTexts.Get("ui.global-settings.thousands-separator"),
                            GlobalSettings
                                .ThousandsSeparators.Select(o =>
                                    o == "Space" ? CadTexts.Get("ui.global-settings.separator-space")
                                    : o == "None" ? CadTexts.Get("ui.global-settings.none")
                                    : o == "Comma" ? CadTexts.Get("ui.global-settings.comma")
                                    : CadTexts.Get("ui.global-settings.point")
                                )
                                .ToList(),
                            () => s.ThousandsSeparator,
                            v => s.ThousandsSeparator = v,
                            examples
                        ),
                        Choice(
                            CadTexts.Get("ui.global-settings.decimal-separator"),
                            new[]
                            {
                                CadTexts.Get("ui.global-settings.point"),
                                CadTexts.Get("ui.global-settings.comma"),
                            },
                            () => s.DecimalSeparator,
                            v => s.DecimalSeparator = v,
                            examples
                        ),
                        lengthExample,
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.angles"),
                    new[]
                    {
                        Info(CadTexts.Get("ui.global-settings.format"), CadTexts.Get("ui.global-settings.degrees")),
                        Number(
                            CadTexts.Get("ui.global-settings.decimals"),
                            null,
                            () => s.AngleDecimals,
                            v => s.AngleDecimals = Whole(v),
                            examples
                        ),
                        angleExample,
                    }
                ),
            };

            // The font of drawing text, its height and width factor are the defaults of drawings made from a model, kept in the
            // file for a host that makes them and not shown here, as the other settings of drawings made from a model are not.
            _pages["Text and fonts"] = new[]
            {
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.interface"),
                    new[]
                    {
                        new GlobalSettingRow(
                            GlobalSettingKind.Font,
                            CadTexts.Get("ui.global-settings.ui-font"),
                            null,
                            () => s.UiFont,
                            v => s.UiFont = v,
                            Changed,
                            InstalledFontFamilies.Value
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.hidden-messages"),
                    new[]
                    {
                        // AutoCAD's Hidden Message Settings: the answer Always perform my current choice keeps, Ask to be asked again.
                        Choice(
                            CadTexts.Get("ui.global-settings.esc-in-the-mtext-editor-with"),
                            new[]
                            {
                                CadTexts.Get("ui.global-settings.ask"),
                                CadTexts.Get("ui.global-settings.yes-save-the-changes"),
                                CadTexts.Get("ui.global-settings.no-discard-the-changes"),
                            },
                            () =>
                                s.MTextUnsavedChanges == "Yes" ? CadTexts.Get("ui.global-settings.yes-save-the-changes")
                                : s.MTextUnsavedChanges == "No"
                                    ? CadTexts.Get("ui.global-settings.no-discard-the-changes")
                                : CadTexts.Get("ui.global-settings.ask"),
                            v =>
                                s.MTextUnsavedChanges =
                                    v.StartsWith("Yes", StringComparison.Ordinal)
                                        ? CadTexts.Get("ui.global-settings.yes")
                                    : v.StartsWith("No", StringComparison.Ordinal)
                                        ? CadTexts.Get("ui.global-settings.no")
                                    : CadTexts.Get("ui.global-settings.ask")
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.font-not-found"),
                    new[]
                    {
                        Text(
                            CadTexts.Get("ui.global-settings.replacement-font-fontalt"),
                            () => s.ReplacementFont,
                            v => s.ReplacementFont = v
                        ),
                        Info(CadTexts.Get("ui.global-settings.where-it-is-not-found-either"), null, () =>
                            s.DrawingFont
                        ),
                        Toggle(
                            CadTexts.Get("ui.global-settings.show-the-missing-fonts-dialog-on"),
                            () => s.ShowMissingShxDialog,
                            v => s.ShowMissingShxDialog = v
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.font-mapping"),
                    new[]
                    {
                        Text(
                            CadTexts.Get("ui.global-settings.font-mapping-file-fontmap"),
                            () => s.FontMapFile,
                            v => s.FontMapFile = v
                        ),
                    }
                ),
            };

            _pages["Save and export"] = new[]
            {
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.saving"),
                    new[]
                    {
                        Text(CadTexts.Get("ui.global-settings.save-folder"), () => s.SaveFolder, v => s.SaveFolder = v),
                        Number(
                            CadTexts.Get("ui.global-settings.autosave-every"),
                            CadTexts.Get("ui.global-settings.min"),
                            () => s.AutosaveMinutes,
                            v => s.AutosaveMinutes = Whole(v)
                        ),
                        Choice(
                            CadTexts.Get("ui.global-settings.autosave-format"),
                            GlobalSettings.AutosaveFormats,
                            () => s.AutosaveFormat,
                            v => s.AutosaveFormat = v
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.template-settings"),
                    new[]
                    {
                        Text(
                            CadTexts.Get("ui.global-settings.template-folder-templatepath"),
                            () => s.TemplateFolder,
                            v => s.TemplateFolder = v
                        ),
                        Info(CadTexts.Get("ui.global-settings.where-it-is-left-empty"), null, () =>
                            GlobalSettings.DefaultTemplateFolder
                        ),
                        Text(
                            CadTexts.Get("ui.global-settings.default-template-for-qnew"),
                            () => s.QnewTemplate,
                            v => s.QnewTemplate = v
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.plot-style-tables"),
                    new[]
                    {
                        Text(
                            CadTexts.Get("ui.global-settings.plot-style-tables-folder"),
                            () => s.PlotStyleFolder,
                            v => s.PlotStyleFolder = v
                        ),
                        Info(CadTexts.Get("ui.global-settings.where-it-is-empty"), null, () =>
                            CadPlotStyleFolder.Resolve(string.Empty, _model.SettingsPath)
                        ),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.other-programs"),
                    new[]
                    {
                        Toggle(
                            CadTexts.Get("ui.global-settings.allow-other-programs-to-connect"),
                            () => s.AllowRemoteConnections,
                            v => s.AllowRemoteConnections = v
                        ),
                        Info(CadTexts.Get("ui.global-settings.now"), null, () => _model.RemoteStatus),
                    }
                ),
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.updates"),
                    new[]
                    {
                        Toggle(
                            CadTexts.Get("ui.global-settings.check-for-updates-when-opencad2d-starts"),
                            () => s.CheckForUpdates,
                            v => s.CheckForUpdates = v
                        ),
                        Buttons(
                                CadTexts.Get("ui.global-settings.check-now"),
                                Button(CadTexts.Get("ui.global-settings.check-now"), CheckNowCommand)
                            )
                            .WithNote(() => _model.LastUpdateCheckText),
                    }
                ),
            };

            // The folder of the Files tab's Automatic Save File Location (SAVEFILEPATH), which no category of its own ever showed.
            _pages["Files"] = new[]
            {
                new GlobalSettingSection(
                    CadTexts.Get("ui.global-settings.title.automatic-save-file-location"),
                    new[]
                    {
                        Text(
                            CadTexts.Get("ui.global-settings.automatic-save-file-location-2"),
                            () => s.AutosaveFolder,
                            v => s.AutosaveFolder = v
                        ),
                    }
                ),
            };
        }

        /// <summary>What a command does in a few words, as the Shortcuts page lists it and the application menu's search matches it; empty for a command with none.</summary>
        internal static string DescriptionOf(string command) =>
            command != null && Descriptions.TryGetValue(command, out string description) ? description : string.Empty;

        // The aliases the Shortcuts page showed when it opened or was last applied (those of the settings and acad.pgp over them): what the
        // changes to acad.pgp are made against.
        private IReadOnlyDictionary<string, string> _aliasesShown;

        // The aliases acad.pgp gave the page, and those the settings held under them: acad.pgp's own are not kept in the settings.
        private IReadOnlyDictionary<string, string> _pgpShown = new Dictionary<string, string>();
        private IReadOnlyDictionary<string, string> _settingsBase = new Dictionary<string, string>();

        private IReadOnlyDictionary<string, string> PgpAliasesNow() =>
            _model.PgpAliases().ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Takes the rows of the page into the settings edited. An alias acad.pgp holds that the page still shows on its command is the file's
        /// and stays out (the settings keep what they held for it, so that taking it from the file gives that back); one the user gave another
        /// command is kept; one the user took out is gone, the settings' own coming back under it.
        /// </summary>
        private void SetWorkingShortcuts()
        {
            var aliases = AliasesOfRows().ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, string> fromFile in _pgpShown)
            {
                if (
                    aliases.TryGetValue(fromFile.Key, out string command)
                    && !string.Equals(command, fromFile.Value, StringComparison.OrdinalIgnoreCase)
                )
                {
                    continue;
                }

                if (_settingsBase.TryGetValue(fromFile.Key, out string held))
                {
                    aliases[fromFile.Key] = held;
                }
                else
                {
                    aliases.Remove(fromFile.Key);
                }
            }

            _working.SetShortcuts(
                aliases,
                _allShortcuts.SelectMany(r => r.KeyList.Select(k => new KeyValuePair<string, string>(k, r.Command)))
            );
        }

        private IReadOnlyDictionary<string, string> AliasesOfRows() =>
            _allShortcuts
                .SelectMany(r => r.AliasList.Select(a => new KeyValuePair<string, string>(a, r.Command)))
                .GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);

        /// <summary>The commands with their aliases and keys: those of the settings, or AutoCAD's with <paramref name="autoCad"/>, and those plugins and extensions added.</summary>
        private void FillShortcuts(bool autoCad)
        {
            CadShortcuts extras = _model.ExtraShortcuts();
            _settingsBase = autoCad ? CadShortcuts.Default.Aliases : _working.Aliases;
            _pgpShown = PgpAliasesNow();
            var shown = new SortedDictionary<string, string>(
                MainViewModel.MergeShortcuts(extras.Aliases, _settingsBase).ToDictionary(p => p.Key, p => p.Value),
                StringComparer.OrdinalIgnoreCase
            );

            // What acad.pgp holds is on the command lines over the settings, and so on the page.
            foreach (KeyValuePair<string, string> fromFile in _pgpShown)
            {
                shown[fromFile.Key] = fromFile.Value;
            }

            IReadOnlyDictionary<string, string> aliases = shown;
            IReadOnlyDictionary<string, string> keys = MainViewModel.MergeShortcuts(
                extras.Keys,
                autoCad ? CadShortcuts.Default.Keys : _working.Keys
            );
            var commands = new SortedSet<string>(_model.CommandNames(), StringComparer.OrdinalIgnoreCase);
            commands.UnionWith(Toggles);
            commands.UnionWith(KeyOnlyTargets);
            commands.UnionWith(aliases.Values);
            commands.UnionWith(keys.Values);
            _allShortcuts = commands
                .Select(c => new ShortcutRowViewModel(
                    c,
                    string.Join(
                        ", ",
                        // A name wins over an alias where a word is typed, so an alias that is another command's name, which a
                        // file saved before ImportPgp left such out may hold (DTEXT for TEXT), could never be used and would keep
                        // Apply and OK off on every page, the cause shown only on this one; it is left out here and so from the
                        // settings once they are applied.
                        aliases
                            .Where(a =>
                                string.Equals(a.Value, c, StringComparison.OrdinalIgnoreCase)
                                && (
                                    string.Equals(a.Key, c, StringComparison.OrdinalIgnoreCase)
                                    || !commands.Contains(a.Key)
                                )
                            )
                            .Select(a => a.Key)
                    ),
                    string.Join(
                        ", ",
                        keys.Where(k => string.Equals(k.Value, c, StringComparison.OrdinalIgnoreCase))
                            .Select(k => k.Key)
                    ),
                    Descriptions.TryGetValue(c, out string d) ? d : string.Empty,
                    OnShortcutChanged
                ))
                .ToList();
            FindConflicts();
            FilterShortcuts();

            if (autoCad)
            {
                Notice = CadTexts.Get("ui.global-settings.the-shortcuts-are-back-to-autocads");
            }
        }

        /// <summary>
        /// Imports the aliases of an acad.pgp file into the Shortcuts page, as AutoCAD reads them, its entries winning: an alias
        /// new is added to its command, one of another command is moved, and one whose command this app does not have is
        /// skipped, and so is one that is the name of another command of this app (acad.pgp's <c>DXFOUT, *SAVEAS</c>: a name
        /// wins over an alias, and the page marks such an alias as a conflict, which would keep Apply and OK off); the notice
        /// says how many. Nothing is applied until Apply or OK.
        /// </summary>
        /// <param name="path">The .pgp file.</param>
        /// <returns>Whether the file was read; false, said in the notice, where it was not.</returns>
        public bool ImportPgp(string path)
        {
            string name = CadTrueTypeFonts.SafeFileName(path) ?? (path ?? string.Empty);
            string[] lines;

            try
            {
                lines = File.ReadAllLines(path);
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                    || ex is System.Security.SecurityException
                )
            {
                Notice = CadTexts.Format("ui.global-settings.was-not-read", name, ex.Message);
                return false;
            }

            List<KeyValuePair<string, string>> aliases = ReadPgp(lines, out int unread);
            var rows = new Dictionary<string, ShortcutRowViewModel>(StringComparer.OrdinalIgnoreCase);

            foreach (ShortcutRowViewModel row in _allShortcuts)
            {
                rows[row.Command] = row;
            }

            int added = 0,
                changed = 0,
                same = 0,
                skipped = 0,
                named = 0;

            foreach (KeyValuePair<string, string> pair in aliases)
            {
                if (!rows.TryGetValue(pair.Value, out ShortcutRowViewModel target))
                {
                    skipped++;
                    continue;
                }

                // A name wins over an alias where a word is typed, so an alias that is the name of another command could never
                // be used and the page would show it in red, which keeps Apply and OK off: DXFOUT, SAVEAS's alias in AutoCAD.
                if (
                    rows.ContainsKey(pair.Key)
                    && !string.Equals(pair.Key, target.Command, StringComparison.OrdinalIgnoreCase)
                )
                {
                    named++;
                    continue;
                }

                ShortcutRowViewModel owner = _allShortcuts.FirstOrDefault(r =>
                    r.AliasList.Contains(pair.Key, StringComparer.OrdinalIgnoreCase)
                );

                if (owner == target)
                {
                    same++;
                    continue;
                }

                if (owner == null)
                {
                    added++;
                }
                else
                {
                    changed++;
                    owner.Aliases = string.Join(
                        ", ",
                        owner.AliasList.Where(a => !string.Equals(a, pair.Key, StringComparison.OrdinalIgnoreCase))
                    );
                }

                target.Aliases = string.Join(", ", target.AliasList.Concat(new[] { pair.Key }));
            }

            string result = CadTexts.Format(
                "ui.global-settings.pgp-added-changed-unchanged",
                name,
                CadTexts.Plural("ui.global-settings.count-aliases", added),
                changed,
                same
            );
            string left = skipped > 0 ? CadTexts.Plural("ui.global-settings.pgp-skipped", skipped) : string.Empty;
            string named2 =
                named > 0
                    ? CadTexts.Format(
                        "ui.global-settings.pgp-left-out",
                        CadTexts.Plural("ui.global-settings.count-aliases", named)
                    )
                    : string.Empty;
            string notRead =
                unread > 0
                    ? CadTexts.Format(
                        "ui.global-settings.pgp-not-read",
                        CadTexts.Plural("ui.global-settings.count-lines", unread)
                    )
                    : string.Empty;
            Notice = CadTexts.Join(
                CadTexts.Join(result, left, named2),
                notRead,
                CadTexts.Get("ui.global-settings.pgp-apply-or-ok")
            );
            return true;
        }

        /// <summary>
        /// The aliases of the lines of a .pgp file, in their order, as AutoCAD reads them: <c>ALIAS, *COMMAND</c>, written in
        /// capitals, a hyphen kept (<c>-LA, *-LAYER</c>); a semicolon starts a comment, and a blank line or an external command
        /// (<c>NOTEPAD, START NOTEPAD, 1,*File to edit: ,</c>) is passed over. A line that is none of these, as an alias with a
        /// space or a command with no star, is counted in <paramref name="unread"/>.
        /// </summary>
        internal static List<KeyValuePair<string, string>> ReadPgp(IEnumerable<string> lines, out int unread) =>
            CadShortcuts.ReadPgp(lines, out unread);

        /// <summary>The font families installed on Windows, by name, ordered without case; read once.</summary>
        private static readonly Lazy<IReadOnlyList<string>> InstalledFontFamilies = new Lazy<IReadOnlyList<string>>(
            () =>
                System
                    .Windows.Media.Fonts.SystemFontFamilies.Select(f =>
                        f.Source.Substring(f.Source.LastIndexOf('#') + 1).Trim()
                    )
                    .Where(n => n.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(n => n, StringComparer.Ordinal)
                    .ToList()
        );

        private void OnShortcutChanged()
        {
            FindConflicts();
            RaiseErrors();
        }

        /// <summary>Marks the rows whose key or alias another row has, or whose alias is another command's name.</summary>
        private void FindConflicts()
        {
            var keyOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var aliasOwners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(_allShortcuts.Select(r => r.Command), StringComparer.OrdinalIgnoreCase);

            foreach (ShortcutRowViewModel row in _allShortcuts)
            {
                foreach (string key in row.KeyList)
                {
                    if (!keyOwners.ContainsKey(key))
                    {
                        keyOwners[key] = row.Command;
                    }
                }

                foreach (string alias in row.AliasList)
                {
                    if (!aliasOwners.ContainsKey(alias))
                    {
                        aliasOwners[alias] = row.Command;
                    }
                }
            }

            foreach (ShortcutRowViewModel row in _allShortcuts)
            {
                string key = row.KeyList.FirstOrDefault(k =>
                    !string.Equals(keyOwners[k], row.Command, StringComparison.OrdinalIgnoreCase)
                );
                string alias = row.AliasList.FirstOrDefault(a =>
                    !string.Equals(aliasOwners[a], row.Command, StringComparison.OrdinalIgnoreCase)
                    || (names.Contains(a) && !string.Equals(a, row.Command, StringComparison.OrdinalIgnoreCase))
                );
                row.Conflict =
                    key != null ? CadTexts.Format("ui.global-settings.is-already-used-by", key, keyOwners[key])
                    : alias != null
                        ? (
                            names.Contains(alias)
                                ? CadTexts.Format("ui.global-settings.is-the-name-of-a-command", alias)
                                : CadTexts.Format("ui.global-settings.is-already-used-by", alias, aliasOwners[alias])
                        )
                    : string.Empty;
            }
        }

        private void FilterShortcuts()
        {
            Shortcuts.Clear();

            foreach (
                ShortcutRowViewModel row in _allShortcuts.Where(r =>
                    _search.Length == 0
                    || r.Command.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0
                    || r.Aliases.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0
                    || r.Keys.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0
                )
            )
            {
                Shortcuts.Add(row);
            }
        }

        private void Changed()
        {
            RaiseErrors();
            RefreshEnabled();
        }

        private void RaiseErrors()
        {
            Raise(nameof(HasErrors));
            ((DelegateCommand)ApplyCommand).RaiseCanExecuteChanged();
            ((DelegateCommand)OkCommand).RaiseCanExecuteChanged();
        }

        private void RaisePage()
        {
            Raise(nameof(SelectedCategory));
            Raise(nameof(Intro));
            Raise(nameof(Sections));
            Raise(nameof(IsShortcutsPage));
            Raise(nameof(IsTextAndFontsPage));
            Raise(nameof(IsFolderPreferencePage));
            RaiseSecurity();
            Raise(nameof(IsPythonUsed));
            Raise(nameof(PythonPath));
            Raise(nameof(PythonStartupSuiteText));
            _python = null;
            RaisePython();
            RaiseErrors();
        }

        // A value of a row whose setting brings an out-of-range value to the nearest end (a file may hold one), refused as the
        // other rows' settings refuse it, so that what is typed is what is kept.
        private static int Within(int value, int least, int most) =>
            value >= least && value <= most
                ? value
                // No parameter name: it would be put after the sentence, which then is another string and stays English.
                : throw new ArgumentOutOfRangeException(
                    null,
                    CadTexts.Format("ui.global-settings.the-value-has-to-be-from", least, most)
                );

        private static int Whole(double value) =>
            value == Math.Floor(value) && Math.Abs(value) < int.MaxValue
                ? (int)value
                : throw new ArgumentException(CadTexts.Get("ui.global-settings.a-whole-number-is-needed"));

        private static string Plain(double value) =>
            Math.Round(value, 6).ToString("0.######", CultureInfo.InvariantCulture);

        private GlobalSettingRow Toggle(string label, Func<bool> get, Action<bool> set) =>
            new GlobalSettingRow(
                GlobalSettingKind.Toggle,
                label,
                null,
                () => get() ? "1" : "0",
                v => set(v == "1"),
                Changed
            );

        private GlobalSettingRow Number(
            string label,
            string unit,
            Func<double> get,
            Action<double> set,
            Action also = null
        ) =>
            new GlobalSettingRow(
                GlobalSettingKind.Number,
                label,
                unit,
                () => Plain(get()),
                v => set(double.Parse(v.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture)),
                () =>
                {
                    Changed();
                    also?.Invoke();
                }
            );

        private GlobalSettingRow Text(string label, Func<string> get, Action<string> set) =>
            new GlobalSettingRow(GlobalSettingKind.Text, label, null, get, set, Changed);

        private GlobalSettingRow Choice(
            string label,
            IReadOnlyList<string> options,
            Func<string> get,
            Action<string> set,
            Action also = null
        ) =>
            new GlobalSettingRow(
                GlobalSettingKind.Choice,
                label,
                null,
                get,
                set,
                () =>
                {
                    Changed();
                    also?.Invoke();
                },
                options
            );

        private GlobalSettingRow Colour(string label, Func<int> get, Action<int> set) =>
            new GlobalSettingRow(
                GlobalSettingKind.Colour,
                label,
                null,
                () => GlobalSettings.Hex(get()),
                v =>
                    set(
                        GlobalSettings.TryParseHex(v, out int rgb)
                            ? rgb
                            : throw new FormatException(CadTexts.Get("ui.global-settings.a-colour-is-written-rrggbb"))
                    ),
                Changed,
                NamedColours
            )
            {
                PickColour = rgb => PickColour?.Invoke(rgb),
            };

        private static GlobalSettingRow Info(string label, string value, Func<string> get = null) =>
            new GlobalSettingRow(GlobalSettingKind.Info, label, null, get ?? (() => value), null, null);
    }
}
