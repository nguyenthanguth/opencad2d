using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The logic of the Visibility States dialog of BVSTATE, as AutoCAD 2021's: the states of the block open in the Block Editor in
    /// their order, the one chosen, and New (named, showing none, all, or what the current state shows), Rename, Delete, Move Up,
    /// Move Down and Set Current. Each change is made through the document (one undo step) and the list read again; a refusal is
    /// said in <see cref="Message"/>, in AutoCAD's words.
    /// </summary>
    public sealed class VisibilityStatesViewModel : ObservableObject
    {
        private readonly CadDocument _document;
        private IReadOnlyList<string> _states = Array.Empty<string>();
        private string _selected;
        private string _name = string.Empty;
        private string _how = HideAll;
        private string _message = string.Empty;

        /// <summary>The option of a new state that shows no object.</summary>
        public static string HideAll => CadTexts.Get("ui.main.hide-all-objects-in-new-state");

        /// <summary>The option of a new state that shows every object.</summary>
        public static string ShowAll => CadTexts.Get("ui.main.show-all-objects-in-new-state");

        /// <summary>The option of a new state that shows what the current state shows.</summary>
        public static string LeaveAsIs => CadTexts.Get("ui.main.leave-visibility-of-objects-unchanged-in");

        /// <summary>Makes the dialog's logic over a document whose Block Editor is open.</summary>
        /// <param name="document">The document.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public VisibilityStatesViewModel(CadDocument document)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            NewCommand = new DelegateCommand(_ => New(), _ => CanName);
            RenameCommand = new DelegateCommand(_ => Rename(), _ => CanName && _selected != null);
            DeleteCommand = new DelegateCommand(_ => Delete(), _ => _selected != null);
            MoveUpCommand = new DelegateCommand(_ => Move(-1), _ => _selected != null && Index > 0);
            MoveDownCommand = new DelegateCommand(_ => Move(1), _ => _selected != null && Index < _states.Count - 1);
            SetCurrentCommand = new DelegateCommand(_ => SetCurrent(), _ => _selected != null);
            Refresh();
            Selected = Current;
        }

        /// <summary>Gets the title of the dialog.</summary>
        public string Title => CadTexts.Get("ui.main.title.visibility-states");

        /// <summary>Gets the options a new state starts from, in AutoCAD's words.</summary>
        public IReadOnlyList<string> Options { get; } = new[] { HideAll, ShowAll, LeaveAsIs };

        /// <summary>Gets the states of the block, in their order.</summary>
        public IReadOnlyList<string> States => _states;

        /// <summary>Gets the state the editor shows.</summary>
        public string Current => _document.BlockEditor?.VisibilityState;

        /// <summary>Gets or sets the state chosen in the list.</summary>
        public string Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    if (value != null)
                    {
                        Name = value;
                    }

                    Raise(nameof(CanName));
                    RaiseCommands();
                }
            }
        }

        /// <summary>Gets or sets the name typed, for New and Rename; the chosen state's own where one is chosen.</summary>
        public string Name
        {
            get => _name;
            set
            {
                if (Set(ref _name, value ?? string.Empty))
                {
                    Raise(nameof(CanName));
                    DelegateCommand.RaiseCanExecuteChanged(NewCommand, RenameCommand);
                }
            }
        }

        /// <summary>Gets or sets what a new state shows.</summary>
        public string How
        {
            get => _how;
            set => Set(ref _how, value ?? HideAll);
        }

        /// <summary>Gets the last refusal, "Cannot delete the current visibility state."; empty where none.</summary>
        public string Message
        {
            get => _message;
            private set => Set(ref _message, value ?? string.Empty);
        }

        /// <summary>Gets whether a name is typed.</summary>
        public bool CanName => !string.IsNullOrWhiteSpace(_name);

        /// <summary>Gets the command of New.</summary>
        public ICommand NewCommand { get; }

        /// <summary>Gets the command of Rename.</summary>
        public ICommand RenameCommand { get; }

        /// <summary>Gets the command of Delete.</summary>
        public ICommand DeleteCommand { get; }

        /// <summary>Gets the command of Move Up.</summary>
        public ICommand MoveUpCommand { get; }

        /// <summary>Gets the command of Move Down.</summary>
        public ICommand MoveDownCommand { get; }

        /// <summary>Gets the command of Set Current.</summary>
        public ICommand SetCurrentCommand { get; }

        private int Index => _selected == null ? -1 : _states.ToList().FindIndex(s => s == _selected);

        /// <summary>Reads the list of states again, after a change.</summary>
        private void Refresh()
        {
            _states = _document.BlockEditor?.VisibilityStates ?? Array.Empty<string>();
            Raise(nameof(States));
            Raise(nameof(Current));
        }

        private void Done(CadEditResult result, string select)
        {
            Message = result.Succeeded ? string.Empty : result.Message;
            Refresh();
            string target = _states.Contains(select) ? select : _states.FirstOrDefault();

            if (!string.Equals(_selected, target, StringComparison.Ordinal))
            {
                Selected = target;
            }
            else
            {
                RaiseCommands();
            }
        }

        private void RaiseCommands() =>
            DelegateCommand.RaiseCanExecuteChanged(
                NewCommand,
                RenameCommand,
                DeleteCommand,
                MoveUpCommand,
                MoveDownCommand,
                SetCurrentCommand
            );

        private void New()
        {
            string how =
                _how == ShowAll ? CadTexts.Get("ui.main.show-all")
                : _how == LeaveAsIs ? CadTexts.Get("ui.main.current-visibility")
                : CadTexts.Get("ui.main.hide-all");
            string name = _name.Trim();
            Done(_document.AddVisibilityState(name, how), name);
        }

        private void Rename()
        {
            string to = _name.Trim();
            Done(_document.RenameVisibilityState(_selected, to), to);
        }

        private void Delete()
        {
            Done(_document.DeleteVisibilityStates(new[] { _selected }), null);
        }

        private void Move(int places)
        {
            string state = _selected;
            Done(_document.MoveVisibilityState(state, places), state);
        }

        private void SetCurrent()
        {
            string state = _selected;
            CadEditResult result = _document.SetBlockEditorVisibilityState(state);
            Done(result, state);
        }
    }

    /// <summary>One button of the Block Authoring Palettes: a parameter or an action, with the command it starts.</summary>
    public sealed class AuthoringPaletteItemViewModel
    {
        internal AuthoringPaletteItemViewModel(string name, string toolTip, bool isEnabled, Action run)
        {
            Name = name;
            ToolTip = toolTip;
            IsEnabled = isEnabled;
            Command = new DelegateCommand(_ => run(), _ => isEnabled);
        }

        /// <summary>Gets the name shown.</summary>
        public string Name { get; }

        /// <summary>Gets what the button does.</summary>
        public string ToolTip { get; }

        /// <summary>Gets whether the button is live.</summary>
        public bool IsEnabled { get; }

        /// <summary>Gets the command that starts BPARAMETER, BCPARAMETER or BACTION with the kind answered.</summary>
        public ICommand Command { get; }
    }

    /// <summary>
    /// The logic of the Block Authoring Palettes (BAUTHORPALETTE): a tab of the parameters and one of the actions, each a button
    /// that starts BPARAMETER or BACTION with its kind already answered, as a tool of AutoCAD's palette does.
    /// </summary>
    public sealed class AuthoringPaletteViewModel
    {
        internal AuthoringPaletteViewModel(MainViewModel model)
        {
            Parameters = BlockAuthoringKinds
                .Parameters.Select(kind => new AuthoringPaletteItemViewModel(
                    kind[0],
                    kind[0] != "Lookup" ? "BPARAMETER " + kind[1] : BlockAuthoringKinds.NeedsTable,
                    kind[0] != "Lookup",
                    () => model.StartCommandWithOption("BPARAMETER " + kind[1])
                ))
                .ToList();
            Constraints = BlockAuthoringKinds
                .Constraints.Select(kind => new AuthoringPaletteItemViewModel(
                    kind[0],
                    "BCPARAMETER " + kind[1],
                    true,
                    () => model.StartCommandWithOption("BCPARAMETER " + kind[1])
                ))
                .ToList();
            Actions = BlockAuthoringKinds
                .Actions.Select(kind => new AuthoringPaletteItemViewModel(
                    kind[0],
                    kind[0] != "Lookup" ? "BACTION " + kind[1] : BlockAuthoringKinds.NeedsTable,
                    kind[0] != "Lookup",
                    () => model.StartCommandWithOption("BACTION " + kind[1])
                ))
                .ToList();
        }

        /// <summary>Gets the title of the palettes.</summary>
        public string Title => CadTexts.Get("ui.main.title.block-authoring-palettes");

        /// <summary>Gets the parameters tab: one button for each kind.</summary>
        public IReadOnlyList<AuthoringPaletteItemViewModel> Parameters { get; }

        /// <summary>Gets the constraints tab: one button for each kind of constraint parameter, and Convert.</summary>
        public IReadOnlyList<AuthoringPaletteItemViewModel> Constraints { get; }

        /// <summary>Gets the actions tab: one button for each kind.</summary>
        public IReadOnlyList<AuthoringPaletteItemViewModel> Actions { get; }
    }

    /// <summary>The parameters and actions the Block Editor tab and the palettes list: the name shown and the keyword BPARAMETER or BACTION takes it by.</summary>
    internal static class BlockAuthoringKinds
    {
        /// <summary>The words of a grey Lookup: its table is not in this version.</summary>
        internal static string NeedsTable => CadTexts.Get("ui.main.needs-the-lookup-table-which-is");

        internal static readonly string[][] Parameters =
        {
            new[] { CadTexts.Get("ui.main.authoring.point"), "pOint" },
            new[] { CadTexts.Get("ui.main.authoring.linear"), "Linear" },
            new[] { CadTexts.Get("ui.main.authoring.polar"), "Polar" },
            new[] { CadTexts.Get("ui.main.authoring.xy"), "Xy" },
            new[] { CadTexts.Get("ui.main.authoring.rotation"), "Rotation" },
            new[] { CadTexts.Get("ui.main.authoring.alignment"), "Alignment" },
            new[] { CadTexts.Get("ui.main.authoring.flip"), "Flip" },
            new[] { CadTexts.Get("ui.main.authoring.visibility"), "Visibility" },
            new[] { CadTexts.Get("ui.main.authoring.lookup"), "looKup" },
            new[] { CadTexts.Get("ui.main.authoring.base-point"), "Base" },
        };

        internal static readonly string[][] Constraints =
        {
            new[] { CadTexts.Get("ui.main.authoring.linear"), "Linear" },
            new[] { CadTexts.Get("ui.main.authoring.horizontal"), "Horizontal" },
            new[] { CadTexts.Get("ui.main.authoring.vertical"), "Vertical" },
            new[] { CadTexts.Get("ui.main.authoring.aligned"), "Aligned" },
            new[] { CadTexts.Get("ui.main.authoring.angular"), "ANgular" },
            new[] { CadTexts.Get("ui.main.authoring.radial"), "Radius" },
            new[] { CadTexts.Get("ui.main.authoring.diameter"), "Diameter" },
            new[] { CadTexts.Get("ui.main.authoring.convert"), "Convert" },
        };

        internal static readonly string[][] Actions =
        {
            new[] { CadTexts.Get("ui.main.authoring.move"), "Move" },
            new[] { CadTexts.Get("ui.main.authoring.scale"), "Scale" },
            new[] { CadTexts.Get("ui.main.authoring.stretch"), "sTretch" },
            new[] { CadTexts.Get("ui.main.authoring.polar-stretch"), "Polar" },
            new[] { CadTexts.Get("ui.main.authoring.rotate"), "Rotate" },
            new[] { CadTexts.Get("ui.main.authoring.flip"), "Flip" },
            new[] { CadTexts.Get("ui.main.authoring.array"), "Array" },
            new[] { CadTexts.Get("ui.main.authoring.lookup"), "Lookup" },
        };
    }

    /// <summary>
    /// The logic of the Attribute Order dialog of BATTORDER, as AutoCAD 2021's: the attribute definitions of the block open by
    /// their tags, the one chosen, Move Up and Move Down, then OK. The block is changed by OK alone, one undo step.
    /// </summary>
    public sealed class AttributeOrderViewModel : ObservableObject
    {
        private readonly CadAttributeOrderRequest _request;
        private IReadOnlyList<CadAttributeOrderRow> _rows;
        private CadAttributeOrderRow _selected;

        /// <summary>Makes the dialog's logic over the request of BATTORDER.</summary>
        /// <param name="request">The request.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public AttributeOrderViewModel(CadAttributeOrderRequest request)
        {
            _request = request ?? throw new ArgumentNullException(nameof(request));
            _rows = request.Rows.ToList();
            _selected = _rows.FirstOrDefault();
            MoveUpCommand = new DelegateCommand(_ => Move(-1), _ => Index > 0);
            MoveDownCommand = new DelegateCommand(_ => Move(1), _ => Index >= 0 && Index < _rows.Count - 1);
        }

        /// <summary>Gets the title of the dialog.</summary>
        public string Title => CadTexts.Get("ui.main.title.attribute-order");

        /// <summary>Gets the rows, in the order INSERT asks the values in.</summary>
        public IReadOnlyList<CadAttributeOrderRow> Rows => _rows;

        /// <summary>Gets or sets the row chosen.</summary>
        public CadAttributeOrderRow Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    RaiseCommands();
                }
            }
        }

        /// <summary>Gets Move Up: the chosen row one place earlier.</summary>
        public ICommand MoveUpCommand { get; }

        /// <summary>Gets Move Down: the chosen row one place later.</summary>
        public ICommand MoveDownCommand { get; }

        private int Index => _selected == null ? -1 : _rows.ToList().IndexOf(_selected);

        /// <summary>OK: the block takes the order shown, when the command has its answer.</summary>
        public void Ok() => _request.Action = CadDialogAction.Ok;

        private void Move(int by)
        {
            int from = Index;
            int to = from + by;

            if (from < 0 || to < 0 || to >= _rows.Count)
            {
                return;
            }

            CadAttributeOrderRow moved = _selected;
            _request.Rows.RemoveAt(from);
            _request.Rows.Insert(to, moved);
            _rows = _request.Rows.ToList();
            Raise(nameof(Rows));

            // The list lets its choice go when its rows are replaced.
            _selected = moved;
            Raise(nameof(Selected));
            RaiseCommands();
        }

        private void RaiseCommands()
        {
            (MoveUpCommand as DelegateCommand)?.RaiseCanExecuteChanged();
            (MoveDownCommand as DelegateCommand)?.RaiseCanExecuteChanged();
        }
    }
}
