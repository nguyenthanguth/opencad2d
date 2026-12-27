using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// One row of the DRAWINGS list: the header of a folder ("D:\Plans\Workshop A · DXF"), or a file in it with a line of
    /// detail ("DXF · 2 418 entities · 2 layouts") and a dot when it has unsaved changes.
    /// </summary>
    public sealed class FileRowViewModel : ObservableObject
    {
        private bool _isCurrent;
        private string _detail;
        private Func<string> _detailSource;
        private bool _hasUnsavedChanges;

        /// <summary>Makes a row.</summary>
        /// <param name="isHeader">Whether the row is the header of a folder.</param>
        /// <param name="label">The folder or the name of the file.</param>
        /// <param name="path">The full path of the file; null for a header.</param>
        /// <param name="detail">The line under the name; null for none.</param>
        public FileRowViewModel(bool isHeader, string label, string path, string detail)
        {
            IsHeader = isHeader;
            Label = label ?? string.Empty;
            Path = path;
            _detail = detail;
        }

        /// <summary>Gets whether the row is the header of a folder.</summary>
        public bool IsHeader { get; }

        /// <summary>Gets the folder, or the name of the file.</summary>
        public string Label { get; }

        /// <summary>Gets the full path of the file; null for a header.</summary>
        public string Path { get; }

        /// <summary>Gets whether the drawing is open read-only, which the row marks with a lock.</summary>
        public bool IsReadOnly { get; internal set; }

        /// <summary>Gets what the row says when pointed at: the path, "(read-only)" after that of a drawing open read-only.</summary>
        public string Tip => IsReadOnly ? Path + " (read-only)" : Path;

        /// <summary>Gets the line under the name, such as "DXF · 412 entities"; null for none. A line left to be worked out (<see cref="DetailFrom"/>) is worked out when it is first read.</summary>
        public string Detail
        {
            get
            {
                Func<string> source = _detailSource;

                if (source != null)
                {
                    _detailSource = null;
                    _detail = source();
                }

                return _detail;
            }
            internal set
            {
                _detailSource = null;

                if (Set(ref _detail, value))
                {
                    Raise(nameof(HasDetail));
                }
            }
        }

        /// <summary>Gets whether there is a line under the name.</summary>
        public bool HasDetail => !string.IsNullOrEmpty(Detail);

        /// <summary>
        /// Leaves the line under the name to be worked out when it is next read, so that a drawing edited a hundred times in a row is
        /// counted once for its row and not a hundred times (counting the 309 000 entities of a big drawing took 7 ms an edit).
        /// What reads it later reads the line as the drawing then stands, which is the line one set at each edit would have given by then.
        /// </summary>
        /// <param name="source">Gives the line.</param>
        internal void DetailFrom(Func<string> source) => _detailSource = source;

        /// <summary>Tells what is bound to the line that it may have changed, once the edits that follow one another have run.</summary>
        internal void RaiseDetail()
        {
            Raise(nameof(Detail));
            Raise(nameof(HasDetail));
        }

        /// <summary>Gets whether the file is the one the canvas shows.</summary>
        public bool IsCurrent
        {
            get => _isCurrent;
            internal set => Set(ref _isCurrent, value);
        }

        /// <summary>Gets whether the file has changes not saved, shown as a blue dot.</summary>
        public bool HasUnsavedChanges
        {
            get => _hasUnsavedChanges;
            internal set => Set(ref _hasUnsavedChanges, value);
        }

        /// <summary>Gets the short text at the right of the row, as a sheet size "A2"; null for none.</summary>
        public string Right { get; internal set; }

        /// <summary>Gets the dot: blue edited, amber out of date, green up to date, none.</summary>
        public CadFileState State
        {
            get => _state;
            internal set => Set(ref _state, value);
        }

        private CadFileState _state;

        /// <summary>Gets whether the file is open, so that its row shows the small x that closes it (CLOSE).</summary>
        public bool IsOpen { get; internal set; }

        /// <summary>Gets whether the row is selected in the list: a click selects it, Ctrl and Shift add to the selection; a double click opens it.</summary>
        public bool IsSelected
        {
            get => _isSelected;
            internal set => Set(ref _isSelected, value);
        }

        private bool _isSelected;

        /// <inheritdoc/>
        public override string ToString() => Label;
    }

    /// <summary>A tab under the canvas: Model, or a layout.</summary>
    public sealed class SpaceTabViewModel : ObservableObject
    {
        private bool _isActive;
        private bool _isChosen;
        private bool _isRenaming;
        private string _editName = string.Empty;

        /// <summary>Makes a tab.</summary>
        /// <param name="space">The space it shows.</param>
        public SpaceTabViewModel(CadSpace space)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
        }

        internal SpaceTabViewModel(CadSpace space, MainViewModel owner)
            : this(space)
        {
            Owner = owner;
        }

        internal MainViewModel Owner { get; set; }

        /// <summary>Gets the space.</summary>
        public CadSpace Space { get; }

        /// <summary>Gets the name on the tab: Model for the Block Editor's space, as AutoCAD shows the one tab there.</summary>
        public string Name => Space.IsBlockEditor ? "Model" : Space.Name;

        /// <summary>Gets whether this tab is the Model tab (or Block Editor's single Model tab).</summary>
        public bool IsModel => Space.IsModel || Space.IsBlockEditor;

        /// <summary>Gets whether the canvas shows this space.</summary>
        public bool IsActive
        {
            get => _isActive;
            internal set => Set(ref _isActive, value);
        }

        /// <summary>Gets whether the tab is part of the chosen layout set (Select All Layouts, Ctrl+click, Shift+click).</summary>
        public bool IsChosen
        {
            get => _isChosen;
            internal set => Set(ref _isChosen, value);
        }

        /// <summary>Gets whether the tab's name is currently being edited in place.</summary>
        public bool IsRenaming
        {
            get => _isRenaming;
            internal set => Set(ref _isRenaming, value);
        }

        /// <summary>Gets or sets the draft name typed while renaming the tab in place.</summary>
        public string EditName
        {
            get => _editName;
            set => Set(ref _editName, value ?? string.Empty);
        }

        /// <summary>Builds the right-click menu for this tab (AutoCAD 2021 layout or Model tab menu).</summary>
        /// <returns>The menu items, or an empty list when the tab has no owning workspace model.</returns>
        public IReadOnlyList<CadMenuItemViewModel> Menu() =>
            Owner == null ? Array.Empty<CadMenuItemViewModel>() : Owner.SpaceTabMenu(this);

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>A toggle of the status bar, as GRID or OSNAP: a flag the snap, the grid and the system variables read and write.</summary>
    public sealed class StatusToggleViewModel : ObservableObject
    {
        private bool _isOn;
        private bool _isShown = true;
        private bool _showKeys = true;

        /// <summary>Makes a toggle.</summary>
        /// <param name="name">The name shown, as GRID.</param>
        /// <param name="isOn">Whether it starts on.</param>
        public StatusToggleViewModel(string name, bool isOn)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            _isOn = isOn;
            ToggleCommand = new DelegateCommand(_ => IsOn = !IsOn);
        }

        /// <summary>Gets the name shown.</summary>
        public string Name { get; }

        /// <summary>Gets or sets whether it is on.</summary>
        public bool IsOn
        {
            get => _isOn;
            set => Set(ref _isOn, value);
        }

        /// <summary>Gets or sets whether the toggle is currently shown on the status bar (Customization and narrow-bar hiding).</summary>
        public bool IsShown
        {
            get => _isShown;
            set => Set(ref _isShown, value);
        }

        /// <summary>Gets whether the toggle has a split ▾ menu arrow on the status bar (SNAP, POLAR, ISODRAFT, OSNAP).</summary>
        public bool HasArrow => Name == "SNAP" || Name == "POLAR" || Name == "ISODRAFT" || Name == "OSNAP";

        /// <summary>
        /// Gets the tooltip of the toggle, as AutoCAD 2021's button names the setting, with the variable behind it and its key:
        /// "Display grid (GRIDMODE, F7)" for GRID.
        /// </summary>
        public string ToolTip
        {
            get
            {
                string full = FullToolTip;
                return _showKeys || full == null ? full : WithoutKey(full);
            }
        }

        /// <summary>Gets or sets whether the tooltip names the key that runs the toggle ("Display grid (GRIDMODE, F7)", not "Display grid (GRIDMODE)"): true by default, as Options' Show shortcut keys in ToolTips.</summary>
        public bool ShowShortcutKeys
        {
            get => _showKeys;
            set
            {
                if (Set(ref _showKeys, value))
                {
                    Raise(nameof(ToolTip));
                }
            }
        }

        // The tooltip without the key after the variable: "Display grid (GRIDMODE, F7)" is "Display grid (GRIDMODE)".
        private static string WithoutKey(string tip)
        {
            int open = tip.LastIndexOf(" (", StringComparison.Ordinal);

            if (open < 0 || !tip.EndsWith(")", StringComparison.Ordinal))
            {
                return tip;
            }

            string inside = tip.Substring(open + 2, tip.Length - open - 3);
            int comma = inside.IndexOf(", ", StringComparison.Ordinal);
            return comma < 0 ? tip : tip.Substring(0, open + 2) + inside.Substring(0, comma) + ")";
        }

        private string FullToolTip
        {
            get
            {
                switch (Name)
                {
                    case "GRID":
                        return "Display grid (GRIDMODE, F7)";
                    case "SNAP":
                        return "Snap mode (SNAPMODE, F9)";
                    case "ORTHO":
                        return "Ortho mode (ORTHOMODE, F8)";
                    case "POLAR":
                        return "Polar tracking (AUTOSNAP, F10)";
                    case "ISODRAFT":
                        return "Isometric drafting (SNAPSTYL)";
                    case "OTRACK":
                        return "Object snap tracking (AUTOSNAP, F11)";
                    case "OSNAP":
                        return "Object snap (OSMODE, F3)";
                    case "DYN":
                        return "Dynamic input (DYNMODE, F12)";
                    case "LWT":
                        return "Show/hide lineweight (LWDISPLAY)";
                    case "TPY":
                        return "Show/hide transparency (TRANSPARENCYDISPLAY)";
                    case "QP":
                        return "Quick properties (QPMODE, Ctrl+Shift+P)";
                    case "SC":
                        return "Selection cycling (SELECTIONCYCLING, Ctrl+W)";
                    default:
                        return null;
                }
            }
        }

        /// <summary>Gets the command that switches it, as its function key does.</summary>
        public ICommand ToggleCommand { get; }

        /// <inheritdoc/>
        public override string ToString() => Name + (IsOn ? " on" : " off");
    }

    /// <summary>
    /// One piece of the command line's live prompt: plain text, or a clickable option keyword inside the prompt's brackets
    /// whose key letters (<see cref="Before"/>, <see cref="Key"/>, <see cref="After"/>) are highlighted.
    /// </summary>
    public sealed class PromptRunViewModel
    {
        private PromptRunViewModel(
            string text,
            bool isKeyword,
            string keyword,
            string before,
            string key,
            string after,
            ICommand command
        )
        {
            Text = text ?? string.Empty;
            IsKeyword = isKeyword;
            Keyword = keyword;
            Before = before ?? string.Empty;
            Key = key ?? string.Empty;
            After = after ?? string.Empty;
            Command = command;
        }

        /// <summary>Gets the text shown for this run.</summary>
        public string Text { get; }

        /// <summary>Gets whether this run is a clickable prompt keyword.</summary>
        public bool IsKeyword { get; }

        /// <summary>Gets the option keyword answered when clicked; null for plain text.</summary>
        public string Keyword { get; }

        /// <summary>Gets the letters of the keyword before its highlighted key part; empty for plain text.</summary>
        public string Before { get; }

        /// <summary>Gets the highlighted key letters (first run of A-Z/0-9, or first letter when none); empty for plain text.</summary>
        public string Key { get; }

        /// <summary>Gets the letters of the keyword after its highlighted key part; empty for plain text.</summary>
        public string After { get; }

        /// <summary>Gets the accessible name of a keyword button ("Answer Close"); the text for plain runs.</summary>
        public string AutomationName => IsKeyword ? "Answer " + Keyword : Text;

        /// <summary>Gets the command executed when a keyword run is clicked; null for plain text.</summary>
        public ICommand Command { get; }

        /// <summary>Makes a plain-text run.</summary>
        /// <param name="text">The text.</param>
        /// <returns>The run.</returns>
        public static PromptRunViewModel Plain(string text) =>
            new PromptRunViewModel(text, false, null, string.Empty, string.Empty, string.Empty, null);

        /// <summary>Makes a clickable keyword run, splitting its display text into <see cref="Before"/>, <see cref="Key"/> and <see cref="After"/>.</summary>
        /// <param name="text">The text shown inside the prompt's brackets.</param>
        /// <param name="keyword">The keyword passed to the command session when clicked.</param>
        /// <param name="command">The command run on click.</param>
        /// <returns>The run.</returns>
        public static PromptRunViewModel FromKeyword(string text, string keyword, ICommand command)
        {
            SplitKeyPart(text ?? string.Empty, out string before, out string key, out string after);
            return new PromptRunViewModel(text, true, keyword ?? text, before, key, after, command);
        }

        /// <summary>Splits a keyword into the prefix before its first run of ASCII capitals/digits, that key run (or first letter when none), and the suffix.</summary>
        /// <param name="text">The keyword text.</param>
        /// <param name="before">Characters before the key part.</param>
        /// <param name="key">The key part.</param>
        /// <param name="after">Characters after the key part.</param>
        public static void SplitKeyPart(string text, out string before, out string key, out string after)
        {
            if (string.IsNullOrEmpty(text))
            {
                before = string.Empty;
                key = string.Empty;
                after = string.Empty;
                return;
            }

            int start = -1;
            int end = -1;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                bool isKey = (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');

                if (isKey)
                {
                    if (start < 0)
                    {
                        start = i;
                    }

                    end = i + 1;
                }
                else if (start >= 0)
                {
                    break;
                }
            }

            if (start < 0)
            {
                start = 0;
                end = 1;
            }

            before = text.Substring(0, start);
            key = text.Substring(start, end - start);
            after = text.Substring(end);
        }

        /// <inheritdoc/>
        public override string ToString() => Text;
    }
}
