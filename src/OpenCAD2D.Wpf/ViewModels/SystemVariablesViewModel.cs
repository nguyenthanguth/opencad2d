using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// One system variable of the active drawing as the System Variables window lists it: its name, its value as SETVAR shows
    /// it, what it holds, where it is kept, whether it can only be read, and what it does. The value follows the drawing;
    /// one changed from outside the window flashes for a second.
    /// </summary>
    internal sealed class SystemVariableRow : ObservableObject
    {
        private string _value;
        private bool _isFlashing;

        internal SystemVariableRow(CadSystemVariable variable, string value, string editText)
        {
            Variable = variable;
            _value = value;
            EditText = editText;
        }

        internal CadSystemVariable Variable { get; }

        internal DateTime FlashedAt { get; set; }

        /// <summary>Gets the name, in capitals.</summary>
        public string Name => Variable.Name;

        /// <summary>Gets the value as SETVAR shows it: 4133, 1.0000, "WALLS", 0.0000,0.0000,0.0000, ON.</summary>
        public string Value
        {
            get => _value;
            internal set => Set(ref _value, value);
        }

        /// <summary>Gets what it holds: Whole number, Real number, Text, Point or On/off.</summary>
        public string KindName => Variable.KindName;

        /// <summary>Gets where it is kept, as the Kept in column says it: Drawing, App or Not saved.</summary>
        public string Kept =>
            Variable.Storage == CadVariableStorage.Drawing ? CadTexts.Get("ui.system-variables.drawing")
            : Variable.Storage == CadVariableStorage.App ? CadTexts.Get("ui.system-variables.app")
            : CadTexts.Get("ui.system-variables.not-saved");

        /// <summary>Gets where it is kept in words, as the pane says it: Kept in the drawing, Kept by the app, Not saved.</summary>
        public string KeptText =>
            Variable.Storage == CadVariableStorage.Drawing ? CadTexts.Get("ui.system-variables.kept-in-the-drawing")
            : Variable.Storage == CadVariableStorage.App ? CadTexts.Get("ui.system-variables.kept-by-the-app")
            : CadTexts.Get("ui.system-variables.not-saved");

        /// <summary>Gets whether it can only be read, as EXTMIN and DWGNAME.</summary>
        public bool IsReadOnly => Variable.IsReadOnly;

        /// <summary>Gets one short line on what it is for.</summary>
        public string Description => CadUiLanguage.Show(Variable.Description);

        /// <summary>Gets what it takes: "A whole number from 0 to 32767.", "A real number above 0.", "0 or 1."; for one read only, why it cannot be set.</summary>
        public string Rule => CadUiLanguage.Show(Variable.Rule);

        /// <summary>Gets whether the value changed from outside the window a moment ago, and its row is lit for a second.</summary>
        public bool IsFlashing
        {
            get => _isFlashing;
            internal set => Set(ref _isFlashing, value);
        }

        /// <summary>
        /// Gets or sets the value as the value box holds it: a text without its quotes, and a real number, angle or point with
        /// full round-trip precision (DIMALTF is listed as 0.0394 and held as 0.03937007874015748), so that what is set from
        /// the box keeps every untouched part at full precision.
        /// </summary>
        internal string EditText { get; set; }

        /// <inheritdoc/>
        public override string ToString() => Name + " = " + Value;
    }

    /// <summary>One of the chips that filter the System Variables list: All, Drawing, App, Not saved and Read only, each with how many rows it holds.</summary>
    internal sealed class SystemVariableChip : ObservableObject
    {
        private int _count;
        private bool _isOn;
        private bool _showsCount;

        internal SystemVariableChip(string name, Func<SystemVariableRow, bool> holds)
        {
            Name = name;
            Holds = holds;
        }

        internal Func<SystemVariableRow, bool> Holds { get; }

        /// <summary>Gets the name: All, Drawing, App, Not saved or Read only.</summary>
        public string Name { get; }

        /// <summary>Gets how many variables it holds that the search matches.</summary>
        public int Count
        {
            get => _count;
            internal set
            {
                if (Set(ref _count, value))
                {
                    Raise(nameof(Text));
                }
            }
        }

        /// <summary>Gets the text on the chip: the name and the count, as "App 129"; the name alone where there is no drawing.</summary>
        public string Text =>
            ShowsCount ? CadTexts.Join(Name, " ", Count.ToString(CultureInfo.InvariantCulture)) : Name;

        internal bool ShowsCount
        {
            get => _showsCount;
            set
            {
                if (Set(ref _showsCount, value))
                {
                    Raise(nameof(Text));
                }
            }
        }

        /// <summary>Gets or sets whether it is the one filtering; one chip is on at a time.</summary>
        public bool IsOn
        {
            get => _isOn;
            internal set => Set(ref _isOn, value);
        }
    }

    /// <summary>
    /// The System Variables window (SYSVDLG): every system variable of the active drawing with its value, what it holds and where
    /// it is kept, a search over names and descriptions, chips by where a variable is kept, and a pane to read what the one
    /// picked does and to set it. A value typed goes through exactly what SETVAR does with it, in SETVAR's words, silently: a
    /// value refused leaves the row as it was and says why; one taken is an undo step for a variable of the drawing and none for
    /// the app's. The list follows the drawing: it reads the values again when the prompt changes or a setting of the drawing is
    /// changed with no prompt (over Remote, MCP or by a tool), when the app is idle and once for however many changes came before,
    /// and at once after an undo or a redo, when the drawing shown changes, when a status bar toggle or a setting changes and when
    /// the window is activated, and a row changed from outside the window flashes for a second. With no drawing open the list is empty.
    /// </summary>
    internal sealed class SystemVariablesViewModel : ObservableObject, IDisposable
    {
        /// <summary>How long a row changed from outside the window stays lit.</summary>
        internal static readonly TimeSpan FlashTime = TimeSpan.FromSeconds(1);

        // What the clock, the timer, the view or the command line's own state moves all the time (pan, zoom, a drawing coming into
        // view, each command that starts and ends), and what each edit of the drawing moves (the last point and angle, the extents,
        // the changed flag): a row of it is never taken for a change from outside.
        private static readonly HashSet<string> Moving = new HashSet<string>(StringComparer.Ordinal)
        {
            "DATE",
            "CDATE",
            "MILLISECS",
            "TDINDWG",
            "TDUSRTIMER",
            "VIEWCTR",
            "VIEWDIR",
            "VIEWSIZE",
            "VIEWTWIST",
            "SCREENSIZE",
            "VSMIN",
            "VSMAX",
            "CMDACTIVE",
            "CMDNAMES",
            "LASTPOINT",
            "LASTANGLE",
            "DBMOD",
            "SAVEFILE",
            "EXTMIN",
            "EXTMAX",
        };

        private readonly MainViewModel _model;
        private readonly List<StatusToggleViewModel> _toggles = new List<StatusToggleViewModel>();
        private CadCommandSession _session;
        private CadDocument _document;
        private List<SystemVariableRow> _all = new List<SystemVariableRow>();
        private IReadOnlyList<SystemVariableRow> _rows = Array.Empty<SystemVariableRow>();
        private SystemVariableChip _chip;
        private string _search = string.Empty;
        private SystemVariableRow _selected;
        private string _typed = string.Empty;
        private string _problem;
        private bool _applying;
        private bool _refreshPosted;
        private bool _disposed;
        private string _changedNote;
        private string _clipboardMessage;

        /// <summary>Makes the window's logic over a window's view model, showing the variables of the drawing it shows.</summary>
        /// <param name="model">The window's view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public SystemVariablesViewModel(MainViewModel model)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            Chips = new[]
            {
                new SystemVariableChip(CadTexts.Get("ui.system-variables.all"), r => true),
                new SystemVariableChip(CadTexts.Get("ui.system-variables.drawing"), r =>
                    r.Variable.Storage == CadVariableStorage.Drawing
                ),
                new SystemVariableChip(CadTexts.Get("ui.system-variables.app"), r =>
                    r.Variable.Storage == CadVariableStorage.App
                ),
                new SystemVariableChip(CadTexts.Get("ui.system-variables.not-saved"), r =>
                    r.Variable.Storage == CadVariableStorage.NotSaved
                ),
                new SystemVariableChip(CadTexts.Get("ui.system-variables.read-only"), r => r.IsReadOnly),
            };
            _chip = Chips[0];
            _chip.IsOn = true;
            _model.PropertyChanged += OnModelChanged;
            _model.SettingsChanged += OnSettingsChanged;
            Follow();
            Rebuild();
        }

        /// <summary>
        /// Gets or sets how a read of every value is put off until the app is idle, which the window sets to its dispatcher at
        /// background priority: a prompt that changes, or a setting of the drawing changed with no prompt (Remote, MCP, a tool),
        /// asks for one read however many ask before it runs, so that a loop of a thousand commands reads once and not
        /// eight thousand times. Null reads at once, as a window with no dispatcher does.
        /// </summary>
        internal Action<Action> PostRefresh { get; set; }

        /// <summary>Raised when the window should put the cursor in the value box with its text selected: a row was chosen with Enter or a double click, or a value was refused.</summary>
        public event EventHandler EditRequested;

        /// <summary>Raised when a row was lit because its value changed from outside the window, which the window puts out after a second with <see cref="ExpireFlashes"/>.</summary>
        internal event EventHandler Flashed;

        /// <summary>Gets where the window stood when it was closed last, kept in the settings file; null for none.</summary>
        internal CadWindowPlacement SavedPlacement => _model.Settings.SystemVariablesWindow;

        /// <summary>Keeps where the window stood as it was closed, in the settings in use and the settings file.</summary>
        /// <param name="placement">Where it stood.</param>
        internal void KeepPlacement(CadWindowPlacement placement) =>
            // not translated: written into a log
            _model.ChangeSettings(s => s.SystemVariablesWindow = placement, "the System Variables window was closed");

        /// <summary>Gets the text of the title bar: "System Variables · plan.dxf", or "System Variables" with no drawing open.</summary>
        public string Title =>
            HasDrawing
                ? CadTexts.Format("ui.system-variables.title.system-variables-2", _document.Title)
                : CadTexts.Get("ui.system-variables.title.system-variables");

        /// <summary>Gets whether a drawing is open, whose variables are listed.</summary>
        public bool HasDrawing => _session != null;

        /// <summary>Gets the line of the body with no drawing open.</summary>
        public string NoDrawingTitle => CadTexts.Get("ui.system-variables.title.no-drawing-is-open");

        /// <summary>Gets what the body says with no drawing open.</summary>
        public string NoDrawingText => CadTexts.Get("ui.system-variables.system-variables-are-read-through-a");

        /// <summary>Gets the chips, in order: All, Drawing, App, Not saved, Read only.</summary>
        public IReadOnlyList<SystemVariableChip> Chips { get; }

        /// <summary>Gets the variables shown, the chip and the search applied: sorted by name, or with a search the names that hold the text first and then those whose description does.</summary>
        public IReadOnlyList<SystemVariableRow> Rows => _rows;

        /// <summary>Gets whether the search and the chip leave no variable to show, with a drawing open.</summary>
        public bool NoMatch => HasDrawing && _rows.Count == 0;

        /// <summary>Gets what the list says when nothing matches: No variable matches "text".</summary>
        public string NoMatchText => CadTexts.Format("ui.system-variables.no-variable-matches", _search.Trim());

        /// <summary>Gets or sets the text of the search box, which filters as it is typed.</summary>
        public string SearchText
        {
            get => _search;
            set
            {
                if (Set(ref _search, value ?? string.Empty))
                {
                    Filter();
                }
            }
        }

        /// <summary>Gets the chip that filters, which <see cref="ChooseChip"/> changes.</summary>
        public SystemVariableChip Chip => _chip;

        /// <summary>Gets or sets the row picked, whose detail the pane shows; its value is put in the value box.</summary>
        public SystemVariableRow Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    _problem = null;
                    _clipboardMessage = null;
                    _typed = value?.EditText ?? string.Empty;
                    RaiseDetail();
                    Raise(nameof(TypedText));
                }
            }
        }

        /// <summary>Gets or sets the text of the value box.</summary>
        public string TypedText
        {
            get => _typed;
            set
            {
                if (Set(ref _typed, value ?? string.Empty))
                {
                    Raise(nameof(IsEditing));
                    Raise(nameof(CanSet));
                }
            }
        }

        /// <summary>Gets whether the value box holds something other than the value of the row: the drafter is typing, and a refresh leaves the box alone.</summary>
        public bool IsEditing =>
            _selected != null && !string.Equals(_typed, _selected.EditText, StringComparison.Ordinal);

        /// <summary>Gets whether the value box is greyed: the variable can only be read.</summary>
        public bool IsValueLocked => _selected == null || _selected.IsReadOnly;

        /// <summary>Gets whether Set can be pressed: a variable that can be set is picked and no command runs.</summary>
        public bool CanSet =>
            HasDrawing && _selected != null && !_selected.IsReadOnly && !IsCommandRunning && !IsLispPending;

        /// <summary>Gets whether a line of AutoLISP waits at the command line for its closing parenthesis, which a value set here would end; Set is off then.</summary>
        public bool IsLispPending => _session != null && _session.IsAwaitingLisp;

        /// <summary>Gets whether a command runs, which it would end if a value were set meanwhile; Set is off then.</summary>
        public bool IsCommandRunning => _session != null && _session.IsRunning;

        /// <summary>Gets the sentence SETVAR wrote for the value last refused, with where the variable stays; null when there is none.</summary>
        public string Problem => _problem;

        /// <summary>Gets whether a value was refused and the pane says why.</summary>
        public bool HasProblem => _problem != null;

        /// <summary>Gets the line under the value box: what the variable takes and how to set or put back its value.</summary>
        public string RuleText =>
            _selected == null ? string.Empty
            : _selected.IsReadOnly ? CadTexts.Format("ui.system-variables.ctrl-c-copies-it", _selected.Rule)
            : CadTexts.Format("ui.system-variables.enter-sets-it-esc-puts-back", _selected.Rule, _selected.Value);

        /// <summary>Gets the last line of the pane: the amber warning while a command runs, else how a value set is kept and undone.</summary>
        public string NoteText
        {
            get
            {
                if (_selected == null)
                {
                    return string.Empty;
                }

                if (IsLispPending && !_selected.IsReadOnly)
                {
                    return CadTexts.Get("ui.system-variables.a-line-of-autolisp-is-waiting");
                }

                if (IsCommandRunning && !_selected.IsReadOnly)
                {
                    return CadTexts.Format("ui.system-variables.is-running-finish-it-or-press", _session.Current.Name);
                }

                if (_selected.IsReadOnly)
                {
                    return CadTexts.Get("ui.system-variables.the-box-can-still-be-selected");
                }

                bool undone = _selected.Variable.IsUndone;
                return _selected.Variable.Storage == CadVariableStorage.Drawing
                        ? CadTexts.Get("ui.system-variables.in-the-drawing-setting-it-is")
                    : _selected.Variable.Storage == CadVariableStorage.App
                        ? (
                            undone
                                ? CadTexts.Get("ui.system-variables.kept-by-the-app-and-saved")
                                : CadTexts.Get("ui.system-variables.kept-by-the-app-and-saved-2")
                        )
                    : undone ? CadTexts.Get("ui.system-variables.kept-for-this-session-only-not")
                    : CadTexts.Get("ui.system-variables.kept-for-this-session-only-set");
            }
        }

        /// <summary>Gets whether <see cref="NoteText"/> is the warning that a command runs.</summary>
        public bool IsNoteWarning => (IsCommandRunning || IsLispPending) && _selected != null && !_selected.IsReadOnly;

        /// <summary>Gets the line of the footer: a busy-clipboard notice when a copy failed, else how many variables there are and where they are kept, or how many show, with the search and what changed from outside.</summary>
        public string StatusText
        {
            get
            {
                if (_clipboardMessage != null)
                {
                    return _clipboardMessage;
                }

                if (!HasDrawing)
                {
                    return CadTexts.Get("ui.system-variables.no-drawing");
                }

                string search = _search.Trim();
                string text;

                if (search.Length == 0 && _chip == Chips[0])
                {
                    text = CadTexts.Format(
                        "ui.system-variables.variables-in-the-drawing-in-the",
                        _all.Count.ToString(CultureInfo.InvariantCulture),
                        Chips[1].Count.ToString(CultureInfo.InvariantCulture),
                        Chips[2].Count.ToString(CultureInfo.InvariantCulture),
                        Chips[3].Count.ToString(CultureInfo.InvariantCulture),
                        Chips[4].Count.ToString(CultureInfo.InvariantCulture)
                    );
                }
                else
                {
                    text = CadTexts.Format(
                        "ui.system-variables.shown-of",
                        _rows.Count.ToString(CultureInfo.InvariantCulture),
                        _all.Count.ToString(CultureInfo.InvariantCulture)
                    );

                    if (search.Length > 0)
                    {
                        text = CadTexts.Join(text, " · ", CadTexts.Format("ui.system-variables.search", search));
                    }
                }

                return _changedNote == null ? text : CadTexts.Join(text, " · ", _changedNote);
            }
        }

        /// <summary>Makes a chip the one that filters.</summary>
        /// <param name="name">The name of the chip: All, Drawing, App, Not saved or Read only.</param>
        /// <exception cref="ArgumentException">Thrown when there is no such chip.</exception>
        public void ChooseChip(string name)
        {
            SystemVariableChip chip = Chips.FirstOrDefault(c => c.Name == name)
                ?? throw new ArgumentException("There is no chip named " + name + ".", nameof(name));

            if (chip == _chip)
            {
                return;
            }

            _chip.IsOn = false;
            _chip = chip;
            chip.IsOn = true;
            Raise(nameof(Chip));
            Filter();
        }

        /// <summary>
        /// Gives the value in the box to the variable picked, as SETVAR would take it typed: through the variable's own rules and
        /// in its own words, nothing written to the command line. A value taken is set (one undo step for a variable kept in the
        /// drawing, none for the app's), the box shows it as kept and the row follows. A box left as it was filled sets nothing. One
        /// refused leaves the row as it was, and <see cref="Problem"/> says why.
        /// </summary>
        /// <returns>True where the value was taken or was already the one held.</returns>
        public bool Set()
        {
            if (!CanSet)
            {
                return false;
            }

            _clipboardMessage = null;
            SystemVariableRow row = _selected;
            string refused;

            // The box left as it was filled sets nothing: the variable already holds that value, and a set of what SETVAR
            // shows rounded (DIMALTF 0.0394 for 0.03937007874015748) would change it, with a step of undo.
            if (string.Equals(_typed, row.EditText, StringComparison.Ordinal))
            {
                _problem = null;
                RaiseDetail();
                return true;
            }

            _applying = true;

            try
            {
                refused = row.Variable.SetFromText(_session, _typed);
                Refresh();
            }
            finally
            {
                _applying = false;
            }

            if (refused == null)
            {
                _problem = null;
                _typed = row.EditText;
                RaiseDetail();
                Raise(nameof(TypedText));
                return true;
            }

            _problem = CadTexts.Format("ui.system-variables.stays", refused, row.Name, row.Value);
            RaiseDetail();
            EditRequested?.Invoke(this, EventArgs.Empty);
            return false;
        }

        /// <summary>Esc in the value box: puts back the value of the row and takes away what was said about a refusal.</summary>
        public void RevertTyped()
        {
            _problem = null;
            _clipboardMessage = null;
            _typed = _selected?.EditText ?? string.Empty;
            RaiseDetail();
            Raise(nameof(TypedText));
        }

        /// <summary>
        /// Esc in the window, as the drafter presses it with the cursor in the value box or elsewhere: first puts back the value
        /// where the box holds another or a refusal is shown, then clears the search, and only then lets the window close.
        /// </summary>
        /// <returns>True where it did something; false where the window should close.</returns>
        public bool Escape()
        {
            if (IsEditing || HasProblem)
            {
                RevertTyped();
                return true;
            }

            if (_search.Length > 0)
            {
                SearchText = string.Empty;
                return true;
            }

            return false;
        }

        /// <summary>Enter on a row or a double click: asks the window to put the cursor in the value box, its text selected.</summary>
        public void BeginEdit()
        {
            if (_selected != null)
            {
                EditRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Moves the pick up or down the list, as the arrow and page keys do, also from the search box.</summary>
        /// <param name="delta">How many rows down; negative for up. Home and End pass the least and the greatest of a long list.</param>
        public void Move(int delta)
        {
            if (_rows.Count == 0)
            {
                return;
            }

            int at = _selected == null ? -1 : IndexOf(_selected);
            long to = at < 0 ? (delta < 0 ? _rows.Count - 1 : 0) : (long)at + delta;
            Selected = _rows[(int)Math.Max(0, Math.Min(_rows.Count - 1, to))];
        }

        /// <summary>Gets what Ctrl+C on a row copies: "NAME = value"; null where no row is picked.</summary>
        public string CopyText => _selected == null ? null : _selected.Name + " = " + _selected.Value;

        /// <summary>Shows or clears a clipboard notice in the window's status line (<see cref="StatusText"/>).</summary>
        /// <param name="message">The notice to show, or null to show the variable counts again.</param>
        internal void SetClipboardMessage(string message)
        {
            if (!string.Equals(_clipboardMessage, message, StringComparison.Ordinal))
            {
                _clipboardMessage = message;
                Raise(nameof(StatusText));
            }
        }

        /// <summary>
        /// Reads the values again, as the window does when the app is idle after the prompt or a setting of the drawing changed,
        /// and at once after an undo or a redo, when the drawing shown changes, when a status bar toggle or a setting changes and
        /// when it is activated. A row whose value is not what it was and
        /// that no Set of this window made flashes; the box of the row picked follows unless the drafter is typing in it.
        /// </summary>
        public void Refresh()
        {
            if (_session == null || _disposed)
            {
                return;
            }

            bool boxFollows = !IsEditing && !HasProblem;
            List<string> changed = null;
            DateTime now = DateTime.UtcNow;

            foreach (SystemVariableRow row in _all)
            {
                string value = ValueOf(row.Variable);
                string edit = EditOf(row.Variable, value);

                if (
                    string.Equals(value, row.Value, StringComparison.Ordinal)
                    && string.Equals(edit, row.EditText, StringComparison.Ordinal)
                )
                {
                    continue;
                }

                row.Value = value;
                row.EditText = edit;

                if (!_applying && !Moving.Contains(row.Name))
                {
                    row.FlashedAt = now;
                    row.IsFlashing = true;
                    (changed ?? (changed = new List<string>())).Add(row.Name);
                }
            }

            if (changed != null)
            {
                _changedNote = CadTexts.Format("ui.system-variables.changed-outside-this-window", Join(changed));
                Flashed?.Invoke(this, EventArgs.Empty);
            }

            if (boxFollows && _selected != null && !string.Equals(_typed, _selected.EditText, StringComparison.Ordinal))
            {
                _typed = _selected.EditText;
                Raise(nameof(TypedText));
            }

            Raise(nameof(Title));
            RaiseDetail();
        }

        /// <summary>Puts out the rows that have been lit for a second.</summary>
        /// <param name="now">The time now, in universal time.</param>
        public void ExpireFlashes(DateTime now)
        {
            bool any = false;

            foreach (SystemVariableRow row in _all)
            {
                if (row.IsFlashing && now - row.FlashedAt >= FlashTime)
                {
                    row.IsFlashing = false;
                }

                any |= row.IsFlashing;
            }

            if (!any && _changedNote != null)
            {
                _changedNote = null;
                Raise(nameof(StatusText));
            }
        }

        /// <summary>Gets whether a row is lit, which the window turns off with <see cref="ExpireFlashes"/> after a second.</summary>
        public bool HasFlashing => _all.Any(r => r.IsFlashing);

        /// <summary>Stops following the drawing, its command line and the window's settings.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _model.PropertyChanged -= OnModelChanged;
            _model.SettingsChanged -= OnSettingsChanged;
            Unfollow();
        }

        private static string Join(List<string> names) =>
            names.Count == 1 ? names[0]
            : names.Count == 2 ? CadTexts.Format("ui.system-variables.and", names[0], names[1])
            : CadTexts.Format(
                "ui.system-variables.and",
                string.Join(", ", names.Take(names.Count - 1)),
                names[names.Count - 1]
            );

        private string ValueOf(CadSystemVariable variable) => Read(() => variable.GetValue(_session));

        private string EditOf(CadSystemVariable variable, string value) =>
            Read(() => variable.GetEditText(_session, value));

        private static string Read(Func<string> read)
        {
            try
            {
                return read();
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    || exception is ArgumentException
                    || exception is NullReferenceException
                    || exception is FormatException
                )
            {
                return string.Empty;
            }
        }

        private int IndexOf(SystemVariableRow row)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (ReferenceEquals(_rows[i], row))
                {
                    return i;
                }
            }

            return -1;
        }

        private void OnModelChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.Session))
            {
                Unfollow();
                Follow();
                Rebuild();
            }
            else if (e.PropertyName == nameof(MainViewModel.Title))
            {
                Raise(nameof(Title));
            }
        }

        private void OnSettingsChanged(object sender, EventArgs e) => Refresh();

        private void OnSystemVariableChanged(object sender, string name) => RefreshSoon();

        private void OnPromptChanged(object sender, EventArgs e)
        {
            RefreshSoon();
            Raise(nameof(IsCommandRunning));
            Raise(nameof(CanSet));
        }

        private void OnDocumentChanged(object sender, CadDocumentChangedEventArgs e)
        {
            if (e.Kind == CadChangeKind.Undo || e.Kind == CadChangeKind.Redo || e.Kind == CadChangeKind.Rollback)
            {
                Refresh();
            }
            else if (e.Kind == CadChangeKind.Edit && e.Records != null && e.Records.Any(IsSetting))
            {
                RefreshSoon();
            }
        }

        // IMAGEFRAME, XCLIPFRAME, WIPEOUTFRAME, FRAME and PDFFRAME record a table change of no object, named after the
        // variable, so that every space is drawn again; other table changes (layers, styles, blocks) read nothing again.
        private bool IsSetting(CadEditRecord record) =>
            record.Kind == CadEditRecordKind.SettingChanged
            || (
                record.Kind == CadEditRecordKind.TableChanged
                && record.Handle == null
                && !string.IsNullOrEmpty(record.Property)
                && _session?.Registry.FindVariable(record.Property) != null
            );

        /// <summary>
        /// Reads the values again when the app is idle, once for any number of calls before it, or at once where nothing puts it
        /// off. The Set of this window reads for itself, so a change it makes asks for nothing.
        /// </summary>
        private void RefreshSoon()
        {
            Action<Action> post = PostRefresh;

            if (post == null)
            {
                Refresh();
            }
            else if (!_applying && !_refreshPosted && !_disposed)
            {
                _refreshPosted = true;
                post(() =>
                {
                    _refreshPosted = false;
                    Refresh();
                });
            }
        }

        /// <summary>Gets the status toggles currently followed by this dialog (for testing single subscription).</summary>
        internal IReadOnlyList<StatusToggleViewModel> FollowedToggles => _toggles;

        private void OnToggleChanged(object sender, PropertyChangedEventArgs e) => Refresh();

        private void Follow()
        {
            _session = _model.Session;
            _document = _model.Document;

            if (_session == null)
            {
                return;
            }

            _session.PromptChanged += OnPromptChanged;
            _session.SystemVariableChanged += OnSystemVariableChanged;
            _document.Changed += OnDocumentChanged;

            foreach (StatusToggleViewModel toggle in _model.Toggles)
            {
                toggle.PropertyChanged += OnToggleChanged;
                _toggles.Add(toggle);
            }
        }

        private void Unfollow()
        {
            if (_session != null)
            {
                _session.PromptChanged -= OnPromptChanged;
                _session.SystemVariableChanged -= OnSystemVariableChanged;
                _document.Changed -= OnDocumentChanged;
            }

            foreach (StatusToggleViewModel toggle in _toggles)
            {
                toggle.PropertyChanged -= OnToggleChanged;
            }

            _toggles.Clear();
            _session = null;
            _document = null;
        }

        private SystemVariableRow MakeRow(CadSystemVariable variable)
        {
            string value = ValueOf(variable);
            return new SystemVariableRow(variable, value, EditOf(variable, value));
        }

        /// <summary>Lists the variables of the drawing shown again: the registry of its command line, sorted by name.</summary>
        private void Rebuild()
        {
            string kept = _selected?.Name;
            _changedNote = null;
            _clipboardMessage = null;
            _all = new List<SystemVariableRow>();

            if (_session != null)
            {
                _all = _session
                    .Registry.Variables.OrderBy(v => v.Name, StringComparer.Ordinal)
                    .Select(v => MakeRow(v))
                    .ToList();
            }

            Raise(nameof(HasDrawing));
            Raise(nameof(Title));
            Filter(kept);
        }

        /// <summary>Applies the chip and the search to the list, and keeps the pick where it is still listed, else takes the first.</summary>
        private void Filter(string keep = null)
        {
            _clipboardMessage = null;
            string text = _search.Trim();
            keep = keep ?? _selected?.Name;
            List<SystemVariableRow> matching = text.Length == 0 ? _all : _all.Where(r => Matches(r, text) > 0).ToList();

            foreach (SystemVariableChip chip in Chips)
            {
                chip.ShowsCount = HasDrawing;
                chip.Count = matching.Count(chip.Holds);
            }

            IEnumerable<SystemVariableRow> shown = matching.Where(_chip.Holds);

            if (text.Length > 0)
            {
                // Names that hold the text first, then those whose description does; each part in order of name.
                shown = shown.OrderBy(r => Matches(r, text)).ThenBy(r => r.Name, StringComparer.Ordinal);
            }

            _rows = shown.ToList();
            SystemVariableRow pick = keep == null ? null : _rows.FirstOrDefault(r => r.Name == keep);

            Raise(nameof(Rows));
            Raise(nameof(NoMatch));
            Raise(nameof(NoMatchText));
            Raise(nameof(StatusText));
            SystemVariableRow target = pick ?? (_rows.Count > 0 ? _rows[0] : null);

            // The list drops its pick when its rows are replaced, so it is told the pick again even where it is the same row.
            if (ReferenceEquals(target, _selected))
            {
                Raise(nameof(Selected));
                RaiseDetail();
            }
            else
            {
                Selected = target;
            }
        }

        /// <summary>1 where the name holds the text, 2 where only the description does, 0 where neither; either case.</summary>
        private static int Matches(SystemVariableRow row, string text) =>
            row.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 ? 1
            : row.Description.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 ? 2
            : row.Variable.Description.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 ? 2
            : 0;

        private void RaiseDetail()
        {
            Raise(nameof(IsValueLocked));
            Raise(nameof(CanSet));
            Raise(nameof(IsEditing));
            Raise(nameof(IsCommandRunning));
            Raise(nameof(IsLispPending));
            Raise(nameof(Problem));
            Raise(nameof(HasProblem));
            Raise(nameof(RuleText));
            Raise(nameof(NoteText));
            Raise(nameof(IsNoteWarning));
            Raise(nameof(StatusText));
            Raise(nameof(CopyText));
        }
    }
}
