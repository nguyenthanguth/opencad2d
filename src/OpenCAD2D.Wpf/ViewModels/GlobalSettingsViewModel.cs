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
            get => _value;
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
                            ? (Kind == GlobalSettingKind.Colour ? "A colour is written #RRGGBB." : "Not a number.")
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
        public const string SelectColour = "Select Color...";

        private const string CustomColour = "Custom";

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
        public string Mark => Exists ? "(default)" : "(default) not found";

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
            "Black #000000",
            "Dark grey #212830",
            "Mid grey #3A414C",
            "Grey #5B6573",
            "Light grey #9AA4B1",
            "White #FFFFFF",
            "Blue #3D9BFF",
            "Green #3FB950",
            "Amber #D29922",
            "Red #F85149",
            "Cyan #39C5CF",
        };

        private static readonly Dictionary<string, string> Descriptions = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        )
        {
            ["ZOOM"] = "Zoom; E extents, W window, P previous",
            ["PAN"] = "Pan the canvas",
            ["REGEN"] = "Draw the canvas again",
            ["VIEWRES"] = "Set how smooth circles and arcs are drawn",
            ["LINE"] = "Draw lines",
            ["PLINE"] = "Draw a polyline",
            ["3DPOLY"] = "Draw a polyline in 3D",
            ["CIRCLE"] = "Draw a circle",
            ["ARC"] = "Draw an arc",
            ["RECTANG"] = "Draw a rectangle",
            ["TEXT"] = "Write a line of text",
            ["DTEXT"] = "Write lines of text, one after another",
            ["MTEXT"] = "Write a paragraph of text",
            ["MOVE"] = "Move objects",
            ["COPY"] = "Copy objects",
            ["DATAEXTRACTION"] = "Extract data of the drawing to a table or a file",
            ["-DATAEXTRACTION"] = "Extract data of the drawing, asked on the command line",
            ["DATALINK"] = "Data Link Manager: links to Excel and CSV files",
            ["DATALINKUPDATE"] = "Update data links from, or write them to, their sources",
            ["ROTATE"] = "Turn objects about a point",
            ["SCALE"] = "Scale objects about a point",
            ["MIRROR"] = "Mirror objects across a line",
            ["MIRROR3D"] = "Mirror objects across a plane",
            ["ELEV"] = "Set the elevation and thickness of new objects",
            ["EDITTABLECELL"] = "Insert a formula in a table cell",
            ["ERASE"] = "Delete objects",
            ["EXPLODE"] = "Break objects into their parts",
            ["XPLODE"] = "Break objects into their parts, setting their properties",
            ["U"] = "Undo the last step",
            ["REDO"] = "Redo the step undone",
            ["MREDO"] = "Redo several steps undone",
            ["MREDO 1"] = "Redo the step undone",
            ["PROPERTIES"] = "Show or hide Properties",
            ["RIBBON"] = "Show or hide the ribbon",
            ["DRAWINGS"] = "Show or hide the Drawings list",
            ["MATCHCELL"] = "Copy the look of a table cell to others",
            ["MATCHMODE"] = "Which properties MATCHPROP copies",
            ["MATCHPROP"] = "Copy properties from one object to others",
            ["LAYER"] = "Open the Layer manager",
            ["LAYERCLOSE"] = "Close the Layer Properties Manager",
            ["OPTIONS"] = "Open Options",
            ["IMAGEADJUST"] = "Brightness, contrast and fade of images",
            ["IMAGEQUALITY"] = "Draw images in high or draft quality",
            ["-IMAGEADJUST"] = "Adjust images on the command line",
            ["ATTEXT"] = "Write the attributes of blocks to a file",
            ["-ATTEXT"] = "Extract attributes on the command line",
            ["OPEN"] = "Open a drawing",
            ["DRAWINGRECOVERY"] = "List and open the copies autosave keeps",
            ["QVDRAWING"] = "Show the Drawings list",
            ["QVDRAWINGCLOSE"] = "Hide the Drawings list",
            ["QVLAYOUT"] = "Show the Model and layout tabs",
            ["QVLAYOUTCLOSE"] = "Hide the Model and layout tabs",
            ["CTAB"] = "The layout shown, by name",
            ["CTABLESTYLE"] = "The table style new tables take",
            ["DIMLINEAR"] = "Horizontal or vertical dimension",
            ["DIMALIGNED"] = "Dimension along two points",
            ["DIMROTATED"] = "Dimension along a line at an angle",
            ["DIMRADIUS"] = "Radius of an arc or circle",
            ["DIMDIAMETER"] = "Diameter of an arc or circle",
            ["DIMANGULAR"] = "Angle between two lines",
            ["MLEADER"] = "A mark with a leader",
            ["MVIEW"] = "A new view (viewport) on a layout",
            ["QSAVE"] = "Save the drawing",
            ["LAYMCUR"] = "The layer of an object becomes current",
            ["LAYMCH"] = "Objects go onto the layer of another",
            ["-LAYMCH"] = "Objects go onto a layer, asked on the command line",
            ["LAYERP"] = "Undo the last change to layer settings",
            ["PLUGINLOAD"] = "Load a plugin .dll from any folder",
            ["PLUGINUNLOAD"] = "Unload a plugin",
            ["PLUGINRELOAD"] = "Reload a plugin after rebuilding it",
            ["OSNAP"] = "Status toggle: object snaps",
            ["DSETTINGS"] = "Drafting Settings: object snaps, snap and polar",
            ["GRID"] = "Status toggle: the dot grid",
            ["ORTHO"] = "Status toggle: ortho",
            ["SNAP"] = "Status toggle: grid snap",
            ["POLAR"] = "Status toggle: polar tracking",
            ["OTRACK"] = "Status toggle: object snap tracking",
            ["DYN"] = "Status toggle: input at the cursor",
            ["-ARRAY"] = "Array objects, asked on the command line",
            ["-ATTDEF"] = "Define an attribute on the command line",
            ["-ATTEDIT"] = "Edit attributes one by one or globally",
            ["-DIMINSPECT"] = "Add or remove inspection data on the command line",
            ["-BEDIT"] = "Open a block in the Block Editor, typed",
            ["-BLOCK"] = "Make a block, asked on the command line",
            ["-BVSTATE"] = "Manage the visibility states, typed",
            ["-BOUNDARY"] = "Make a boundary polyline, typed",
            ["-COLOR"] = "Set the colour of new objects, typed",
            ["-COPYTOLAYER"] = "Copy objects onto a layer, asked on the command line",
            ["-DIMSTYLE"] = "Save, restore and apply dimension styles, typed",
            ["-EXPORT"] = "Export to PDF, asked on the command line",
            ["-GROUP"] = "Make and edit groups on the command line",
            ["-HATCH"] = "Hatch an area, asked on the command line",
            ["-HATCHEDIT"] = "Edit a hatch or its boundary, asked on the command line",
            ["-IMAGE"] = "Attach and manage images, typed",
            ["-PDFADJUST"] = "Fade, contrast and monochrome of a PDF underlay, typed",
            ["-PDFATTACH"] = "Attach a page of a PDF, typed",
            ["-PDFIMPORT"] = "A page of a PDF as objects, typed",
            ["-PDFUNDERLAY"] = "List, detach, unload or reload PDF underlays, typed",
            ["-INPUTSEARCHOPTIONS"] = "Command line search options, typed",
            ["-INSERT"] = "Insert a block, asked on the command line",
            ["-LAYER"] = "Manage layers on the command line",
            ["-LAYDEL"] = "Delete layers with the objects on them, typed",
            ["-LAYMRG"] = "Merge layers into another, typed",
            ["-LAYOUT"] = "Make, copy, rename, delete layouts; templates in and out",
            ["-LINETYPE"] = "Load and set linetypes, typed",
            ["-LWEIGHT"] = "Set the lineweight of new objects, typed",
            ["-MLEDIT"] = "Edit multiline crosses, tees, corners and cuts, typed",
            ["-MTEXT"] = "Write paragraph text on the command line",
            ["-OSNAP"] = "Set the running object snaps, typed",
            ["-OVERKILL"] = "Delete duplicate and overlapping objects, typed",
            ["-PAGESETUP"] = "Set the page setup of the current layout, typed",
            ["-PAN"] = "Pan by two points or a displacement",
            ["-PLOT"] = "Plot, asked on the command line",
            ["-PLOTSTAMP"] = "Set the plot stamp, typed",
            ["-PLOTSTYLE"] = "List the plot styles and set the one new objects take, typed",
            ["-PUBLISH"] = "Publish the sheets of a sheet list file, typed",
            ["-PSETUPIN"] = "Import named page setups from another drawing, typed",
            ["-PURGE"] = "Remove unused named objects, typed",
            ["-RENAME"] = "Rename named objects, typed",
            ["-OBJECTSCALE"] = "Add or delete the scales of annotative objects",
            ["OBJECTSCALE"] = "Annotation Object Scale: the scales of annotative objects",
            ["-SCALELISTEDIT"] = "Edit the list of scales, typed",
            ["AIOBJECTSCALEADD"] = "Add the current scale to annotative objects",
            ["AIOBJECTSCALEREMOVE"] = "Remove the current scale from annotative objects",
            ["ANNORESET"] = "Reset alternate scale positions to the current scale",
            ["ANNOUPDATE"] = "Update annotative objects to match their current styles",
            ["-STYLE"] = "Make or change a text style, typed",
            ["-TABLE"] = "Insert a table, asked on the command line",
            ["-TEXT"] = "Write a line of text on the command line",
            ["-UNITS"] = "Set drawing units, typed",
            ["-VIEW"] = "Save and restore named views, typed",
            ["-VPORTS"] = "Split the model area into tiles, typed",
            ["-WBLOCK"] = "Write objects or a block to a file, typed",
            ["-XBIND"] = "Bind symbols of an xref, typed",
            ["-XREF"] = "Attach and manage xrefs, typed",
            ["ALIGN"] = "Move, turn and scale objects to others",
            ["AREA"] = "Area and perimeter of points or objects",
            ["ARRAY"] = "Copy objects in a grid, round or along a path",
            ["-ARRAYCLOSE"] = "Save or discard in-place edits to an array source, typed",
            ["ARRAYCLOSE"] = "Save or discard in-place edits to an array source",
            ["ARRAYEDIT"] = "Edit an associative array and its items",
            ["ARRAYPATH"] = "Copy objects along a path",
            ["ARRAYPOLAR"] = "Copy objects round a centre",
            ["ARRAYRECT"] = "Copy objects in rows and columns",
            ["ATTDEF"] = "Define an attribute",
            ["ATTDISP"] = "Show, hide or normalise the attributes",
            ["ATTEDIT"] = "Edit the attribute values of a block",
            ["ATTIPEDIT"] = "Edit an attribute value in place",
            ["ATTSYNC"] = "Bring blocks in line with their attributes",
            ["AUDIT"] = "Check the drawing and fix errors",
            ["ALIASEDIT"] = "Edit the command aliases",
            ["SYSVDLG"] = "Show the System Variables window",
            ["ADCENTER"] = "Show DesignCenter",
            ["ADCCLOSE"] = "Close DesignCenter",
            ["SHEETSET"] = "Show the Sheet Set Manager",
            ["SHEETSETHIDE"] = "Close the Sheet Set Manager",
            ["NEWSHEETSET"] = "Make a new sheet set",
            ["OPENSHEETSET"] = "Open a sheet set",
            ["-OPENSHEETSET"] = "Open a sheet set, typing its name",
            ["TOOLPALETTES"] = "Show the tool palettes",
            ["TOOLPALETTESCLOSE"] = "Close the tool palettes",
            ["APPLOAD"] = "Load an AutoLISP file or a plugin",
            ["LISPLOAD"] = "Choose AutoLISP files to load",
            ["SHAREDOWNLOAD"] = "Download a tool from Share",
            ["MCPCONFIG"] = "Copy the settings an AI client needs to drive this OpenCAD2D",
            ["BACTION"] = "Add an action to a parameter in the Block Editor",
            ["CUI"] = "Customize the keys and aliases",
            ["CUILOAD"] = "Load a tool's customization file (CUIX)",
            ["CUIUNLOAD"] = "Unload a customization group",
            ["MENULOAD"] = "Load a tool's menu file (CUIX)",
            ["MENUUNLOAD"] = "Unload a menu group",
            ["INPUTSEARCHDELAY"] = "Milliseconds before AutoComplete lists names",
            ["BASE"] = "Set the insertion base point",
            ["BATTMAN"] = "Block Attribute Manager",
            ["BAUTHORPALETTE"] = "Block Authoring palettes",
            ["BAUTHORPALETTECLOSE"] = "Close the Block Authoring palettes",
            ["BATTORDER"] = "Order the attributes of the block",
            ["BCYCLEORDER"] = "Order the grips Ctrl cycles through at INSERT",
            ["BGRIPSET"] = "Set the grips of a block parameter",
            ["BLOOKUPTABLE"] = "Edit the table of a lookup action",
            ["BTABLE"] = "Make or edit the block properties table",
            ["BCLOSE"] = "Close the Block Editor",
            ["BCONSTRUCTION"] = "Make construction geometry of objects",
            ["BEDIT"] = "Open a block in the Block Editor",
            ["BLEND"] = "Join two curves with a spline",
            ["BLOCK"] = "Make a block from objects",
            ["BLOCKSPALETTE"] = "Show the Blocks palette",
            ["BLOCKSPALETTECLOSE"] = "Close the Blocks palette",
            ["BMPOUT"] = "Save the view as a BMP image",
            ["BOUNDARY"] = "Make a polyline round an enclosed area",
            ["-BCPARAMETER"] = "Add a constraint parameter at the command line",
            ["BCPARAMETER"] = "Add a constraint parameter in the Block Editor",
            ["BPARAMETER"] = "Add a parameter in the Block Editor",
            ["BREAK"] = "Break an object between two points",
            ["BREAKATPOINT"] = "Break an object at a point",
            ["BSAVE"] = "Save the block in the Block Editor",
            ["BSAVEAS"] = "Save the block under another name",
            ["BTESTBLOCK"] = "Try the block in a drawing of its own",
            ["BVHIDE"] = "Hide objects in a visibility state",
            ["BVSHOW"] = "Show objects in a visibility state",
            ["BVSTATE"] = "Manage the visibility states of a block",
            ["CAL"] = "Evaluate an expression",
            ["CENTERLINE"] = "Centre line between two lines",
            ["CENTERMARK"] = "Centre mark on a circle or arc",
            ["AUTOCONSTRAIN"] = "Apply the constraints objects nearly meet",
            ["CONSTRAINTBAR"] = "Show or hide the constraint bars of objects",
            ["CONSTRAINTSETTINGS"] = "Constraint Settings dialog",
            ["DCALIGNED"] = "Constrain the distance between two points",
            ["DCANGULAR"] = "Constrain the angle between two lines",
            ["DCCONVERT"] = "Make associative dimensions constraints",
            ["DCDIAMETER"] = "Constrain the diameter of a circle or arc",
            ["DCDISPLAY"] = "Show or hide dynamic dimensional constraints",
            ["DCFORM"] = "Dynamic or annotational constraint form",
            ["DCHORIZONTAL"] = "Constrain a horizontal distance",
            ["DCLINEAR"] = "Constrain a horizontal or vertical distance",
            ["DCRADIUS"] = "Constrain the radius of a circle or arc",
            ["DCVERTICAL"] = "Constrain a vertical distance",
            ["DELCONSTRAINT"] = "Remove the constraints of objects",
            ["DELAY"] = "Pause a script for a time in milliseconds",
            ["DIMCONSTRAINT"] = "Make a dimensional constraint",
            ["GCCOINCIDENT"] = "Constrain two points to one place",
            ["GCCOLLINEAR"] = "Constrain lines to one line",
            ["GCCONCENTRIC"] = "Constrain circles or arcs to one centre",
            ["GCEQUAL"] = "Constrain lengths or radii to be equal",
            ["GCFIX"] = "Hold points where they are",
            ["GCHORIZONTAL"] = "Constrain a line or two points to be level",
            ["GCPARALLEL"] = "Constrain lines to be parallel",
            ["GCPERPENDICULAR"] = "Constrain lines to a right angle",
            ["GCSMOOTH"] = "Join a spline smoothly to a line",
            ["GCSYMMETRIC"] = "Constrain objects to mirror about a line",
            ["GCTANGENT"] = "Constrain objects to touch without crossing",
            ["GCVERTICAL"] = "Constrain a line or two points to be upright",
            ["GEOMCONSTRAINT"] = "Make a geometric constraint",
            ["-PARAMETERS"] = "Parameters at the command line",
            ["PARAMETERS"] = "Parameters Manager palette",
            ["PARAMETERSCLOSE"] = "Close the Parameters Manager palette",
            ["CHAMFER"] = "Bevel the corner of two lines",
            ["LAYOUTWIZARD"] = "Make a layout step by step: sheet, title block, viewports",
            ["ABOUT"] = "Versions, licence and third-party notices",
            ["CHECKUPDATES"] = "Check for a newer OpenCAD2D, download and install it",
            ["CHANGE"] = "Change points or properties of objects",
            ["CLASSICGROUP"] = "Object Grouping dialog",
            ["CLASSICINSERT"] = "Insert a block (classic dialog)",
            ["COLOR"] = "Set the colour of new objects",
            ["COMMANDLINE"] = "Show the command line",
            ["COMMANDLINEHIDE"] = "Hide the command line",
            ["COPYBASE"] = "Copy objects with a base point",
            ["COPYCLIP"] = "Copy objects to the clipboard",
            ["COPYHIST"] = "Copy the command history to the clipboard",
            ["SPACETRANS"] = "Convert a distance between model space and paper space",
            ["COPYTOLAYER"] = "Copy objects onto another layer",
            ["CUTCLIP"] = "Cut objects to the clipboard",
            ["DIM"] = "Dimension by the object picked",
            ["DIMARC"] = "Length of an arc",
            ["DIMBASELINE"] = "Dimensions from one base line",
            ["DIMBREAK"] = "Break dimension lines where objects cross",
            ["DIMCENTER"] = "Centre mark of a circle or arc",
            ["DIMCONTINUE"] = "Dimensions end to end",
            ["DIMDISASSOCIATE"] = "Free dimensions from their objects",
            ["DIMEDIT"] = "Edit dimension text and extension lines",
            ["DIMREGEN"] = "Update dimensions tied through viewports",
            ["DIMINSPECT"] = "Add inspection data to dimensions",
            ["DIMJOGGED"] = "Jogged radius dimension",
            ["DIMJOGLINE"] = "Jog a linear dimension line",
            ["DIMORDINATE"] = "Ordinate (X or Y) dimension",
            ["DIMOVERRIDE"] = "Override dimension variables",
            ["DIMREASSOCIATE"] = "Tie dimensions to objects again",
            ["DIMSPACE"] = "Space dimension lines evenly",
            ["DIMSTYLE"] = "Dimension Style Manager",
            ["DIMTEDIT"] = "Move or turn dimension text",
            ["DIMUPDATE"] = "Give the current dimension style to dimensions",
            ["DIST"] = "Distance and angle between two points",
            ["DIVIDE"] = "Points or blocks at equal parts of an object",
            ["DONUT"] = "Draw a filled ring",
            ["DRAWORDER"] = "Bring objects above or below others",
            ["DXFOUT"] = "Save a copy as DXF",
            ["EATTEDIT"] = "Enhanced Attribute Editor",
            ["ELLIPSE"] = "Draw an ellipse or elliptical arc",
            ["EXPORT"] = "Export the drawing to another format",
            ["EXPORTDWF"] = "Export to DWF",
            ["EXPORTDWFX"] = "Export to DWFx",
            ["EXPORTPDF"] = "Export to PDF",
            ["EXTEND"] = "Extend objects to meet others",
            ["FIELD"] = "Make a field: a date, a property of an object",
            ["EXTERNALREFERENCES"] = "External References palette",
            ["FILL"] = "Fill solids and wide polylines, or outline them",
            ["FILETAB"] = "Show the file tabs",
            ["FILETABCLOSE"] = "Hide the file tabs",
            ["FILLET"] = "Round the corner of two objects",
            ["FILTER"] = "Select objects by a list of properties",
            ["FIND"] = "Find and replace text",
            ["GRADIENT"] = "Fill an area with a gradient",
            ["GRIP_MIRROR"] = "Mirror the selection about its hot grip",
            ["GRIP_MOVE"] = "Move the selection from its hot grip",
            ["GRIP_ROTATE"] = "Rotate the selection about its hot grip",
            ["GRIP_SCALE"] = "Scale the selection about its hot grip",
            ["GRIP_STRETCH"] = "Stretch the hot grips of the selection",
            ["GROUP"] = "Make a group of objects",
            ["HATCH"] = "Fill an area with a hatch pattern",
            ["HATCHEDIT"] = "Edit a hatch",
            ["HATCHGENERATEBOUNDARY"] = "Make a polyline round each loop of a hatch",
            ["HATCHSETBOUNDARY"] = "Make a hatch of new boundary objects",
            ["HATCHSETORIGIN"] = "Set the origin a hatch pattern starts from",
            ["HATCHTOBACK"] = "Send all hatches to the back",
            ["HELP"] = "Open the guide at the page of the command running",
            ["HIDEOBJECTS"] = "Hide the objects selected",
            ["HIDEPALETTES"] = "Hide the palettes",
            ["ID"] = "Coordinates of a point",
            ["IMAGE"] = "Images in the External References palette",
            ["IMAGEATTACH"] = "Attach an image",
            ["IMAGECLIP"] = "Clip an image to a boundary",
            ["CLIP"] = "Clip a reference, image or PDF underlay to a boundary",
            ["ADJUST"] = "Adjust an image or a PDF underlay",
            ["IMPORT"] = "Bring a DWG or DXF in as a block",
            ["INPUTSEARCHOPTIONS"] = "Command line search options",
            ["INSERT"] = "Insert a block or a drawing",
            ["INSERTOBJ"] = "Insert a bitmap or a PNG as an OLE object",
            ["INTERSECT"] = "Keep what regions have in common",
            ["ISOLATEOBJECTS"] = "Show only the objects selected",
            ["ISOPLANE"] = "Status toggle: the isometric plane",
            ["JOIN"] = "Join objects end to end into one",
            ["JPGOUT"] = "Save the view as a JPG image",
            ["JUSTIFYTEXT"] = "Change the justification of texts without moving them",
            ["LAYERPMODE"] = "Turn the tracking of LAYERP on or off",
            ["LAYCUR"] = "Change objects to the current layer",
            ["LAYDEL"] = "Delete layers with the objects on them",
            ["LAYERSTATE"] = "Layer States Manager",
            ["LAYFRZ"] = "Freeze the layers of objects picked",
            ["LAYISO"] = "Show only the layers of objects picked",
            ["LAYMRG"] = "Merge layers into another",
            ["LAYTRANS"] = "Translate layers to those of a standards file",
            ["LAYWALK"] = "Show only the layers selected in a list",
            ["LAYLCK"] = "Lock the layer of an object picked",
            ["LAYOFF"] = "Turn off the layers of objects picked",
            ["LAYON"] = "Turn all layers on",
            ["LAYOUT"] = "Make, copy, rename, delete layouts; templates in and out",
            ["LAYTHW"] = "Thaw all layers",
            ["LAYULK"] = "Unlock the layer of an object picked",
            ["LAYUNISO"] = "Restore the layers before LAYISO",
            ["LAYVPI"] = "Freeze layers in all viewports but one",
            ["LEADER"] = "Draw a leader with an annotation",
            ["LENGTHEN"] = "Change the length of objects",
            ["LINETYPE"] = "Linetype Manager",
            ["LIMITS"] = "Set the drawing limits and limit checking",
            ["LIST"] = "List the data of objects",
            ["DBLIST"] = "List the data of every object in the drawing",
            ["LTSCALE"] = "Set the global linetype scale",
            ["LWEIGHT"] = "Set the lineweight of new objects",
            ["MEASURE"] = "Points or blocks at a step along an object",
            ["MEASUREGEOM"] = "Measure distance, radius, angle or area",
            ["MASSPROP"] = "Area, moments of inertia and centroid of regions",
            ["MINSERT"] = "Insert a block as rows and columns",
            ["MULTIPLE"] = "Repeat a command until Esc",
            ["MLEADERALIGN"] = "Line up multileaders",
            ["MLEADERCOLLECT"] = "Gather block multileaders into a row, a column or rows",
            ["MLEADEREDIT"] = "Add or remove leader lines",
            ["MLEADERCONTENTEDIT"] = "Edit the text of a multileader",
            ["AIMLEADEREDITADD"] = "Add leader lines to a multileader",
            ["AIMLEADEREDITREMOVE"] = "Remove leader lines from a multileader",
            ["MLEADERSTYLE"] = "Multileader Style Manager",
            ["MLEDIT"] = "Edit multiline crosses, tees, corners and cuts",
            ["MLINE"] = "Draw parallel lines (a multiline)",
            ["MLSTYLE"] = "Make and set multiline styles",
            ["MSPACE"] = "Work in model space through a viewport",
            ["MTEDIT"] = "Edit paragraph text",
            ["NEW"] = "Start a new drawing from a template",
            ["QNEW"] = "Start a new drawing from the default template",
            ["OFFSET"] = "Copy an object at a distance",
            ["OLEOPEN"] = "Open an OLE object in its application",
            ["OLERESET"] = "Put an OLE object back to its original size",
            ["OOPS"] = "Bring back the last erased objects",
            ["OVERKILL"] = "Delete duplicate and overlapping objects",
            ["PAGESETUP"] = "Page Setup Manager",
            ["PASTEBLOCK"] = "Paste the clipboard as a block",
            ["PASTECLIP"] = "Paste from the clipboard",
            ["PDFADJUST"] = "Fade, contrast and monochrome of a PDF underlay",
            ["PDFATTACH"] = "Attach a PDF as an underlay",
            ["PDFCLIP"] = "Clip a PDF underlay to a boundary",
            ["PDFFRAME"] = "Show and plot the frames of PDF underlays",
            ["PDFIMPORT"] = "A page of a PDF as objects of the drawing",
            ["PDFLAYERS"] = "Switch the layers of a PDF underlay",
            ["PDFOSNAP"] = "Object snaps on the geometry of PDF underlays",
            ["FRAME"] = "Show and plot the frames of images and PDF underlays",
            ["PASTEORIG"] = "Paste at the original coordinates",
            ["PASTESPEC"] = "Paste in a chosen format",
            ["PDFSHX"] = "Write SHX text as searchable words in PDF",
            ["PEDIT"] = "Edit a polyline",
            ["PICKSTYLE"] = "Status toggle: group selection",
            ["PLAN"] = "View the plan of a UCS",
            ["PLOT"] = "Plot to a printer or a file",
            ["PLOTSTAMP"] = "Set the plot stamp",
            ["PLOTSTYLE"] = "Set the plot style of new objects or of those selected",
            ["PLOTTRANSPARENCYOVERRIDE"] = "Override the Plot transparency setting (0 never, 1 use setting, 2 always)",
            ["PNGOUT"] = "Save the view as a PNG image",
            ["PSOUT"] = "Write an area of the drawing as Encapsulated PostScript",
            ["POINT"] = "Draw a point",
            ["POLYGON"] = "Draw a regular polygon",
            ["PREVIEW"] = "Plot preview",
            ["PROPERTIESCLOSE"] = "Hide Properties",
            ["PSPACE"] = "Work on the paper of a layout",
            ["PTYPE"] = "Point Style",
            ["PUBLISH"] = "Publish several sheets to PDF or printers",
            ["ETRANSMIT"] = "Package a drawing and the files it needs",
            ["-ETRANSMIT"] = "Package a drawing, at the command line",
            ["PSETUPIN"] = "Import named page setups from another drawing",
            ["PURGE"] = "Remove unused named objects",
            ["QDIM"] = "Quick dimensions of objects",
            ["QLEADER"] = "Quick leader",
            ["QPMODE"] = "Turn Quick Properties on or off",
            ["QSELECT"] = "Quick Select by properties",
            ["QTEXT"] = "Show texts as boxes",
            ["QUICKCALC"] = "QuickCalc calculator",
            ["QUICKPROPERTIES"] = "Quick Properties of the selection",
            ["QUIT"] = "Close the program",
            ["RAY"] = "Draw a line infinite one way",
            ["RECOVER"] = "Open a damaged drawing and repair it",
            ["REDEFINE"] = "Restore a command disabled by UNDEFINE",
            ["REDRAW"] = "Refresh the view",
            ["REDRAWALL"] = "Refresh every view",
            ["-REFEDIT"] = "Edit a block reference in place, typed",
            ["REFCLOSE"] = "Save or discard the in-place edit of a reference",
            ["REFEDIT"] = "Edit a block reference in place",
            ["REFSET"] = "Add objects to the working set or take them out",
            ["REGENALL"] = "Regenerate every view",
            ["REGION"] = "Make regions from closed loops",
            ["REINIT"] = "Re-initialize command aliases from acad.pgp",
            ["RENAME"] = "Rename named objects",
            ["RESETBLOCK"] = "Reset dynamic blocks to their defaults",
            ["RESUME"] = "Continue a script paused after an error",
            ["REVCLOUD"] = "Draw a revision cloud",
            ["REVCLOUDPROPERTIES"] = "Change the arc length of revision clouds",
            ["RIBBONCLOSE"] = "Hide the ribbon",
            ["RSCRIPT"] = "Run the current or last script again",
            ["SAVE"] = "Save the drawing under a file name",
            ["SAVEAS"] = "Save the drawing under a new name or version",
            ["SAVEALL"] = "Save every drawing with changes",
            ["STLOUT"] = "Write solids to an STL file (the presenter has none)",
            ["SVGOUT"] = "Write objects to an SVG file",
            ["SCALELISTEDIT"] = "Edit the list of scales",
            ["SCALETEXT"] = "Scale texts about a base point of their own",
            ["SCRIPT"] = "Run a script of commands",
            ["ADDSELECTED"] = "Draw a new object like the one picked",
            ["SELECT"] = "Select objects and keep them selected",
            ["SELECTALL"] = "Select all objects",
            ["SELECTSIMILAR"] = "Select objects like the ones picked",
            ["SELECTSIMILARMODE"] = "Which properties SELECTSIMILAR matches",
            ["SETBYLAYER"] = "Set object properties to ByLayer",
            ["-SETBYLAYER"] = "Set object properties to ByLayer, asked on the command line",
            ["SETBYLAYERMODE"] = "Which properties SETBYLAYER sets",
            ["REVERSE"] = "Reverse the direction of lines, polylines and splines",
            ["CHPROP"] = "Change the properties of objects",
            ["CHSPACE"] = "Move objects between model space and paper space",
            ["BURST"] = "Explode blocks, keeping the attribute values as text",
            ["NCOPY"] = "Copy objects held in a block or xref",
            ["FLATTEN"] = "Put objects flat on the XY plane",
            ["TCOUNT"] = "Number texts in the order asked",
            ["TORIENT"] = "Turn texts and attributes to read the right way",
            ["BLOCKREPLACE"] = "Replace every reference of a block by another",
            ["-BLOCKREPLACE"] = "Replace a block, asked on the command line",
            ["COPYM"] = "Copy with repeat, divide and measure",
            ["BCOUNT"] = "Count the references of each block",
            ["TCASE"] = "Change the case of texts, attributes and dimensions",
            ["-TCASE"] = "Change the case of texts, asked on the command line",
            ["TCIRCLE"] = "Put a circle, slot or rectangle round texts",
            ["TEXTFIT"] = "Stretch a text to fit between two points",
            ["TEXTMASK"] = "Hide what lies behind texts",
            ["TEXTUNMASK"] = "Take the masks off texts",
            ["PSTSCALE"] = "Set texts to a height on the sheet",
            ["EXTRIM"] = "Trim everything on one side of an edge",
            ["MOCORO"] = "Move, copy, rotate and scale in one command",
            ["BSCALE"] = "Scale blocks about their own insertion points",
            ["PSBSCALE"] = "Scale blocks relative to paper space",
            ["ALIGNSPACE"] = "Set a viewport's view from points",
            ["CLIPIT"] = "Clip a block, xref or image by a curve",
            ["GETSEL"] = "Select by the layer and type of objects picked",
            ["SSX"] = "Select by a filter taken from an object",
            ["FASTSEL"] = "Select the objects touching the one picked",
            ["FSMODE"] = "Whether FASTSEL chains from object to object",
            ["QLATTACH"] = "Attach an annotation to a leader",
            ["QLATTACHSET"] = "Attach the nearest annotations to leaders",
            ["QLDETACHSET"] = "Detach the annotations of leaders",
            ["BREAKLINE"] = "Draw a line with a break symbol",
            ["EXOFFSET"] = "Offset several objects, with undo",
            ["XLIST"] = "List an object inside a block or xref",
            ["-XLIST"] = "List a nested object, on the command line",
            ["DIMEX"] = "Export dimension styles to a file",
            ["DIMIM"] = "Import dimension styles from a file",
            ["BLOCKTOXREF"] = "Replace a block by an external reference",
            ["-BLOCKTOXREF"] = "Replace a block by an xref, on the command line",
            ["LAYOUTMERGE"] = "Move the objects of layouts onto one",
            ["-LAYOUTMERGE"] = "Merge layouts, asked on the command line",
            ["REVERT"] = "Open the drawing's file again, dropping changes",
            ["TXTEXP"] = "Explode text into polylines",
            ["DWGPROPS"] = "Drawing properties: summary, statistics, custom",
            ["HYPERLINK"] = "Attach a hyperlink to objects",
            ["-HYPERLINK"] = "Attach or remove hyperlinks, asked on the command line",
            ["GROUPEDIT"] = "Add objects to a group, remove them or rename the group",
            ["ATTREDEF"] = "Redefine a block, keeping its references' attribute values",
            ["CLEANSCREENON"] = "Hide the ribbon and the palettes",
            ["CLEANSCREENOFF"] = "Show the ribbon and the palettes again",
            ["SELECTIONCYCLING"] = "Status toggle: selection cycling",
            ["SETVAR"] = "List or set system variables",
            ["SHOWPALETTES"] = "Show the palettes hidden",
            ["SOLID"] = "Draw filled triangles and quadrilaterals",
            ["SPELL"] = "Check spelling",
            ["SPLINE"] = "Draw a spline",
            ["SKETCH"] = "Draw freehand lines, polylines or splines",
            ["SPLINEDIT"] = "Edit a spline",
            ["STRETCH"] = "Stretch objects crossed by a window",
            ["STYLE"] = "Text Style",
            ["STANDARDS"] = "Associate standards files with the drawing",
            ["-STANDARDS"] = "Associate standards files, typed",
            ["CHECKSTANDARDS"] = "Check the drawing against its standards files",
            ["-CHECKSTANDARDS"] = "Check against standards, typed: report, fix, ignore",
            ["STATUS"] = "Report the state of the drawing and its settings",
            ["TIME"] = "Show the times of the drawing and its timer",
            ["STYLESMANAGER"] = "Plot style tables: edit, make and delete",
            ["CONVERTCTB"] = "Convert a colour-dependent plot style table to a named one",
            ["CONVERTPSTYLES"] = "Switch between colour-dependent and named plot styles",
            ["SUBTRACT"] = "Take regions away from regions",
            ["SUPERHATCH"] = "Hatch with a block, xref, image or wipeout",
            ["TABLE"] = "Insert a table",
            ["TABLEDIT"] = "Edit a table cell",
            ["TABLEEXPORT"] = "Export a table to a CSV file",
            ["TABLESTYLE"] = "Table Style",
            ["TEXTALIGN"] = "Line up texts",
            ["TEXTEDIT"] = "Edit text",
            ["TEXTSCR"] = "Show the text window with the command history",
            ["TEXTTOFRONT"] = "Bring text and dimensions to the front",
            ["TILEMODE"] = "Switch between Model and the layout",
            ["TOLERANCE"] = "Geometric tolerance frame",
            ["TRANSPARENCY"] = "Status toggle: show transparency",
            ["TRIM"] = "Trim objects at others",
            ["TRACE"] = "Draw a wide path as filled segments",
            ["TXT2MTXT"] = "Combine texts into one MTEXT",
            ["UPDATEFIELD"] = "Evaluate again the fields of the objects selected",
            ["UCS"] = "Set the user coordinate system",
            ["UCSICON"] = "Show and place the UCS icon",
            ["UCSMAN"] = "UCS manager",
            ["UNDEFINE"] = "Disable a built-in command or variable",
            ["UNDO"] = "Undo steps, marks and groups",
            ["UNGROUP"] = "Break a group up",
            ["UNION"] = "Join regions into one",
            ["UNISOLATEOBJECTS"] = "Show the objects hidden or isolated",
            ["UNITS"] = "Drawing Units",
            ["VIEW"] = "View Manager: named views",
            ["VPCLIP"] = "Clip a viewport to a boundary",
            ["VPLAYER"] = "Layers frozen in viewports",
            ["VPMAX"] = "Maximize a layout viewport",
            ["VPMIN"] = "Restore the maximized viewport",
            ["VPORTS"] = "Split the model area into tiles",
            ["VPSCALE"] = "Scale of a viewport",
            ["WBLOCK"] = "Write objects or a block to a file",
            ["WIPEOUT"] = "Hide what lies under an outline",
            ["WMFIN"] = "Bring a Windows Metafile in as a block",
            ["WMFOUT"] = "Write objects to a Windows Metafile",
            ["WORKSPACE"] = "Switch, save and set up workspaces",
            ["WSSAVE"] = "Save the window as a workspace",
            ["-WSSAVE"] = "Save the window as a workspace, typed",
            ["WSSETTINGS"] = "Set up the workspaces",
            ["XATTACH"] = "Attach a drawing as an xref",
            ["XBIND"] = "Bind symbols of an xref",
            ["XCLIP"] = "Clip an xref or block to a boundary",
            ["XLINE"] = "Draw an infinite line",
            ["XOPEN"] = "Open an xref in its own tab",
            ["XREF"] = "External References palette",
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
                    "Appearance",
                    "Applies to every drawing on this machine. Press Apply to see it on the canvas at once; the values are kept for the next start."
                ),
                new GlobalSettingCategory(
                    "Canvas and cursor",
                    "How the canvas zooms, picks and snaps, as AutoCAD does by default."
                ),
                new GlobalSettingCategory(
                    "Units and rounding",
                    "Units are millimetres throughout; these settings change how values are shown."
                ),
                new GlobalSettingCategory(
                    "Text and fonts",
                    "The font of the app, what draws a font of a drawing not found (FONTALT, the font mapping file and the substitutions), and the answers of hidden messages (AutoCAD’s Hidden Message Settings): set one back to Ask, or Reset to defaults, to be asked again. A font not found is drawn in OpenCAD2D ISO (opencad2d), the presenter's own single-stroke font, by default."
                ),
                new GlobalSettingCategory(
                    "Folder preference",
                    "Where the files a drawing names are looked for, as AutoCAD's support file search path. The folders listed here are looked in first, in order, then the default folders beside OpenCAD2D.Core.dll, then the built-in fonts, patterns and linetypes; the folder of the drawing is looked in first for fonts alone, and AutoCAD's own folders are not looked in unless listed."
                ),
                new GlobalSettingCategory(
                    "Security",
                    "Where AutoLISP and Python code may be loaded from, as AutoCAD’s Security Options.",
                    true
                ),
                new GlobalSettingCategory(
                    "Shortcuts",
                    "Commands, aliases and keys default to AutoCAD's. Click a Keys cell and press the keys (Backspace or Delete clears it, Esc gives the old ones back); type aliases parted by commas. Import acad.pgp… takes the aliases of an acad.pgp you pick. A key or an alias used twice is shown in red."
                ),
                new GlobalSettingCategory(
                    "Save and export",
                    "Where drawings are saved, how often a drawing with changes is saved aside, as one copy written over each time, and in which format (DXF or DWG); and the templates: the folder NEW's Select Template starts in, and the template QNEW starts a new drawing from (empty, the built-in metric template), as AutoCAD's Template Settings of its Files tab."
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
                ? "None. Tick At start of a Python tool in Load/Unload Applications (APPLOAD) to load it at every start."
                : string.Join("\n", _working.PythonStartupSuite);

        /// <summary>Gets the command of Open folder on a default folder, given its row; off where the folder is missing.</summary>
        public ICommand OpenDefaultFolderCommand { get; }

        /// <summary>Gets or sets how the window opens a folder in Explorer; null does nothing, as in a test.</summary>
        public Action<string> OpenFolder { get; set; }

        /// <summary>Gets the line that says where fonts are looked for, in order.</summary>
        public string FontOrderText =>
            "Searched in order: TrueType fonts installed in Windows, the folders above, the default folder, then the built-in font.";

        /// <summary>Gets the line that says where hatch pattern files are looked for, in order.</summary>
        public string HatchOrderText =>
            "Hatch patterns searched in order: the folders above, the default Hatches folder, then the built-in patterns.";

        /// <summary>Gets the line that says where linetype files are looked for, in order.</summary>
        public string LinetypeOrderText =>
            "Linetypes searched in order: the folders above, the default Linetypes folder, then the built-in linetypes.";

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
                new DefaultFolderRow("Fonts", _roots.FolderOf(CadSupportKind.Fonts), OpenDefaultFolderCommand)
            );
            DefaultSupportFolders.Add(
                new DefaultFolderRow(
                    "Hatch patterns",
                    _roots.FolderOf(CadSupportKind.Hatches),
                    OpenDefaultFolderCommand
                )
            );
            DefaultSupportFolders.Add(
                new DefaultFolderRow("Linetypes", _roots.FolderOf(CadSupportKind.Linetypes), OpenDefaultFolderCommand)
            );
            DefaultSupportFolders.Add(
                new DefaultFolderRow("Lisps", _roots.FolderOf(CadSupportKind.Lisps), OpenDefaultFolderCommand)
            );
            DefaultSupportFolders.Add(
                new DefaultFolderRow(
                    "Drawing templates",
                    _roots.FolderOf(CadSupportKind.DrawingTemplates),
                    OpenDefaultFolderCommand
                )
            );
            DefaultPythonFolders.Add(
                new DefaultFolderRow("Pythons", _roots.FolderOf(CadSupportKind.Pythons), OpenDefaultFolderCommand)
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
        public string PythonSource => PythonEnvironment.Source ?? "Automatic: nothing usable";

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
            Notice = "Applied.";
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
                Notice = "Applied, but not saved: " + ex.Message;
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
            Notice = "Every category is back to its defaults; Apply or OK takes them.";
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
                Notice = "Put the values in red right first.";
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
                    "Colours",
                    new[]
                    {
                        Choice("Mode", new[] { "Dark" }, () => "Dark", v => { }),
                        Colour("Canvas background", () => s.CanvasBackground, v => s.CanvasBackground = v),
                        Colour("Paper", () => s.Paper, v => s.Paper = v),
                        Colour(
                            "Block Editor background",
                            () => s.BlockEditorBackground,
                            v => s.BlockEditorBackground = v
                        ),
                        Colour("Visible lines on dark", () => s.VisibleLines, v => s.VisibleLines = v),
                        Colour("Selected objects", () => s.Selection, v => s.Selection = v),
                        Colour("Grip", () => s.Grip, v => s.Grip = v),
                        Colour("Table indicator", () => s.TableIndicatorColor, v => s.TableIndicatorColor = v),
                    }
                ),
                new GlobalSettingSection(
                    "Cursor",
                    new[]
                    {
                        Number("Crosshair size", "% of screen", () => s.CrosshairPercent, v => s.CrosshairPercent = v),
                        Number("Pickbox", "px", () => s.PickboxPixels, v => s.PickboxPixels = Whole(v)),
                        Number("Grip size", "px", () => s.GripSize, v => s.GripSize = Whole(v)),
                    }
                ),
                new GlobalSettingSection(
                    "Display",
                    new[]
                    {
                        Toggle("Grid", () => s.Grid, v => s.Grid = v),
                        Toggle("Show lineweights", () => s.ShowLineWeights, v => s.ShowLineWeights = v),
                        Toggle(
                            "Draw text too small to read (as AutoCAD; off hides it when zoomed out)",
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
                    "Zoom and pan",
                    new[]
                    {
                        Number("Wheel zoom factor", "×", () => s.WheelZoomFactor, v => s.WheelZoomFactor = v),
                        Toggle("Reverse the wheel", () => s.WheelZoomReversed, v => s.WheelZoomReversed = v),
                        Info("Zoom about the cursor", "Always"),
                        Info("Middle double-click", "Zoom extents"),
                    }
                ),
                new GlobalSettingSection(
                    "Selection",
                    new[]
                    {
                        // PICKAUTO's 1, implied windowing, and PICKFIRST, which the Selection tab of Options shows as check boxes.
                        AppBit("Window, left to right", "PICKAUTO", 5, 1),
                        Info("Crossing, right to left", "On"),
                        AppToggle("Select first, then command", "PICKFIRST", true),
                        Toggle("Select by dragging", () => s.SelectByDragging, v => s.SelectByDragging = v),
                        Toggle(
                            "Selection preview: when a command is active",
                            () => (s.SelectionPreview & 2) != 0,
                            v => s.SelectionPreview = v ? s.SelectionPreview | 2 : s.SelectionPreview & ~2
                        ),
                        Toggle(
                            "Selection preview: when no command is active",
                            () => (s.SelectionPreview & 1) != 0,
                            v => s.SelectionPreview = v ? s.SelectionPreview | 1 : s.SelectionPreview & ~1
                        ),
                    }
                ),
                new GlobalSettingSection(
                    "Object snaps",
                    new[]
                    {
                        new GlobalSettingRow(
                            GlobalSettingKind.Checks,
                            "Snap to",
                            null,
                            () => string.Empty,
                            null,
                            Changed,
                            checks: snaps
                                .Select(m => new GlobalSettingCheck(
                                    m == CadSnapModes.Center ? "Centre"
                                        : m == CadSnapModes.GeometricCenter ? "Geometric centre"
                                        : m == CadSnapModes.ApparentIntersection ? "Apparent intersection"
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
                        Number("Aperture", "px", () => s.AperturePixels, v => s.AperturePixels = Whole(v)),
                        Number("Polar angle", "°", () => s.PolarAngle, v => s.PolarAngle = v),
                        Toggle("F3 toggles snaps", () => s.F3TogglesSnaps, v => s.F3TogglesSnaps = v),
                    }
                ),
                new GlobalSettingSection(
                    "Input",
                    new[]
                    {
                        Toggle("Dynamic input at the cursor (DYN, F12)", () => s.DynamicInput, v => s.DynamicInput = v),
                        Info("Command line", "Ctrl+9 shows or hides it"),
                        Number(
                            "Command history kept",
                            "lines",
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

            GlobalSettingRow lengthExample = Info("Example", null, () =>
                s.FormatNumber(12345.678, s.CoordinateDecimals) + " mm"
            );
            GlobalSettingRow angleExample = Info("Example", null, () => s.FormatNumber(30.0, s.AngleDecimals) + "°");
            // The OpenCAD2D tab shows both examples on one line, as the design does.
            _numbersExample = Info("Example", null, () =>
                s.FormatNumber(12345.678, s.CoordinateDecimals) + " mm, " + s.FormatNumber(30.0, s.AngleDecimals) + "°"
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
                    "Lengths",
                    new[]
                    {
                        Info("Unit", "mm"),
                        Number(
                            "Coordinate decimals",
                            null,
                            () => s.CoordinateDecimals,
                            v => s.CoordinateDecimals = Whole(v),
                            examples
                        ),
                        Choice(
                            "Thousands separator",
                            GlobalSettings.ThousandsSeparators,
                            () => s.ThousandsSeparator,
                            v => s.ThousandsSeparator = v,
                            examples
                        ),
                        Choice(
                            "Decimal separator",
                            new[] { "Point", "Comma" },
                            () => s.DecimalSeparator,
                            v => s.DecimalSeparator = v,
                            examples
                        ),
                        lengthExample,
                    }
                ),
                new GlobalSettingSection(
                    "Angles",
                    new[]
                    {
                        Info("Format", "Degrees"),
                        Number("Decimals", null, () => s.AngleDecimals, v => s.AngleDecimals = Whole(v), examples),
                        angleExample,
                    }
                ),
            };

            // The font of drawing text, its height and width factor are the defaults of drawings made from a model, kept in the
            // file for a host that makes them and not shown here, as the other settings of drawings made from a model are not.
            _pages["Text and fonts"] = new[]
            {
                new GlobalSettingSection(
                    "Interface",
                    new[]
                    {
                        new GlobalSettingRow(
                            GlobalSettingKind.Font,
                            "UI font",
                            null,
                            () => s.UiFont,
                            v => s.UiFont = v,
                            Changed,
                            InstalledFontFamilies.Value
                        ),
                    }
                ),
                new GlobalSettingSection(
                    "Hidden messages",
                    new[]
                    {
                        // AutoCAD's Hidden Message Settings: the answer Always perform my current choice keeps, Ask to be asked again.
                        Choice(
                            "Esc in the MTEXT editor with changes",
                            new[] { "Ask", "Yes, save the changes", "No, discard the changes" },
                            () =>
                                s.MTextUnsavedChanges == "Yes" ? "Yes, save the changes"
                                : s.MTextUnsavedChanges == "No" ? "No, discard the changes"
                                : "Ask",
                            v =>
                                s.MTextUnsavedChanges =
                                    v.StartsWith("Yes", StringComparison.Ordinal) ? "Yes"
                                    : v.StartsWith("No", StringComparison.Ordinal) ? "No"
                                    : "Ask"
                        ),
                    }
                ),
                new GlobalSettingSection(
                    "Font not found",
                    new[]
                    {
                        Text("Replacement font (FONTALT)", () => s.ReplacementFont, v => s.ReplacementFont = v),
                        Info("Where it is not found either", null, () => s.DrawingFont),
                        Toggle(
                            "Show the missing fonts dialog on opening a drawing",
                            () => s.ShowMissingShxDialog,
                            v => s.ShowMissingShxDialog = v
                        ),
                    }
                ),
                new GlobalSettingSection(
                    "Font mapping",
                    new[] { Text("Font mapping file (FONTMAP)", () => s.FontMapFile, v => s.FontMapFile = v) }
                ),
            };

            _pages["Save and export"] = new[]
            {
                new GlobalSettingSection(
                    "Saving",
                    new[]
                    {
                        Text("Save folder", () => s.SaveFolder, v => s.SaveFolder = v),
                        Number("Autosave every", "min", () => s.AutosaveMinutes, v => s.AutosaveMinutes = Whole(v)),
                        Choice(
                            "Autosave format",
                            GlobalSettings.AutosaveFormats,
                            () => s.AutosaveFormat,
                            v => s.AutosaveFormat = v
                        ),
                    }
                ),
                new GlobalSettingSection(
                    "Template settings",
                    new[]
                    {
                        Text("Template folder (TEMPLATEPATH)", () => s.TemplateFolder, v => s.TemplateFolder = v),
                        Info("Where it is left empty", null, () => GlobalSettings.DefaultTemplateFolder),
                        Text("Default template for QNEW", () => s.QnewTemplate, v => s.QnewTemplate = v),
                    }
                ),
                new GlobalSettingSection(
                    "Plot style tables",
                    new[]
                    {
                        Text("Plot style tables folder", () => s.PlotStyleFolder, v => s.PlotStyleFolder = v),
                        Info("Where it is empty", null, () =>
                            CadPlotStyleFolder.Resolve(string.Empty, _model.SettingsPath)
                        ),
                    }
                ),
                new GlobalSettingSection(
                    "Other programs",
                    new[]
                    {
                        Toggle(
                            "Allow other programs to connect",
                            () => s.AllowRemoteConnections,
                            v => s.AllowRemoteConnections = v
                        ),
                        Info("Now", null, () => _model.RemoteStatus),
                    }
                ),
                new GlobalSettingSection(
                    "Updates",
                    new[]
                    {
                        Toggle(
                            "Check for updates when OpenCAD2D starts",
                            () => s.CheckForUpdates,
                            v => s.CheckForUpdates = v
                        ),
                        Buttons("Check Now", Button("Check Now", CheckNowCommand))
                            .WithNote(() => _model.LastUpdateCheckText),
                    }
                ),
            };

            // The folder of the Files tab's Automatic Save File Location (SAVEFILEPATH), which no category of its own ever showed.
            _pages["Files"] = new[]
            {
                new GlobalSettingSection(
                    "Automatic Save File Location",
                    new[] { Text("Automatic save file location", () => s.AutosaveFolder, v => s.AutosaveFolder = v) }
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
                Notice = "The shortcuts are back to AutoCAD's; Apply or OK takes them.";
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
                Notice = name + " was not read: " + ex.Message;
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

            Notice =
                name
                + ": "
                + Count(added, "alias", "aliases")
                + " added, "
                + changed.ToString(CultureInfo.InvariantCulture)
                + " changed, "
                + same.ToString(CultureInfo.InvariantCulture)
                + " unchanged"
                + (
                    skipped > 0
                        ? "; "
                            + skipped.ToString(CultureInfo.InvariantCulture)
                            + (skipped == 1 ? " skipped, its command" : " skipped, their commands")
                            + " not in this app"
                        : string.Empty
                )
                + (
                    named > 0
                        ? "; " + Count(named, "alias", "aliases") + " left out, the name of a command"
                        : string.Empty
                )
                + (unread > 0 ? "; " + Count(unread, "line", "lines") + " not read" : string.Empty)
                + ". Apply or OK takes them.";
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

        private static string Count(int count, string one, string many) =>
            count.ToString(CultureInfo.InvariantCulture) + " " + (count == 1 ? one : many);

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
                    key != null ? key + " is already used by " + keyOwners[key]
                    : alias != null
                        ? (
                            names.Contains(alias)
                                ? alias + " is the name of a command"
                                : alias + " is already used by " + aliasOwners[alias]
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
                : throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    "The value has to be from "
                        + least.ToString(CultureInfo.InvariantCulture)
                        + " to "
                        + most.ToString(CultureInfo.InvariantCulture)
                        + "."
                );

        private static int Whole(double value) =>
            value == Math.Floor(value) && Math.Abs(value) < int.MaxValue
                ? (int)value
                : throw new ArgumentException("A whole number is needed.");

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
                            : throw new FormatException("A colour is written #RRGGBB.")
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
