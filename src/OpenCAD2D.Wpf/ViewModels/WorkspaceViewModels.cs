using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>Save Workspace: a name typed, or one of the list to replace that workspace.</summary>
    internal sealed class SaveWorkspaceViewModel : ObservableObject
    {
        private readonly MainViewModel _model;
        private string _name;
        private string _error = string.Empty;

        internal SaveWorkspaceViewModel(MainViewModel model)
        {
            _model = model;
            _name = model.CurrentWorkspace;
            Names = model.SavedWorkspaces.Select(w => w.Name).ToList();
        }

        public IReadOnlyList<string> Names { get; }

        public string Name
        {
            get => _name;
            set
            {
                if (Set(ref _name, value ?? string.Empty))
                {
                    Raise(nameof(CanSave));
                    Error = string.Empty;
                }
            }
        }

        public bool CanSave => !string.IsNullOrWhiteSpace(_name);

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

        public bool HasError => _error.Length > 0;

        /// <summary>Saves under the name; false, with the reason in <see cref="Error"/>, where it cannot be one.</summary>
        internal bool Save()
        {
            if (_model.SaveWorkspace(_name))
            {
                return true;
            }

            Error = MainViewModel.InvalidWorkspaceName(_name.Trim());
            return false;
        }
    }

    /// <summary>A workspace of Workspace Settings: its name and whether the menu lists it.</summary>
    internal sealed class WorkspaceRow : ObservableObject
    {
        private bool _inMenu;
        private string _name;

        internal WorkspaceRow(CadSavedWorkspace workspace)
        {
            Saved = workspace;
            _name = workspace.Name;
            _inMenu = workspace.InMenu;
        }

        internal CadSavedWorkspace Saved { get; set; }

        public string Name
        {
            get => _name;
            set => Set(ref _name, value);
        }

        public bool InMenu
        {
            get => _inMenu;
            set => Set(ref _inMenu, value);
        }

        internal CadSavedWorkspace ToWorkspace() => Saved.WithName(Name).WithInMenu(InMenu);
    }

    /// <summary>
    /// Workspace Settings: My Workspace, which the menu lists and in what order, Rename, Delete (Reset for Drafting &amp;
    /// Annotation) and what a switch saves. Nothing is kept until OK.
    /// </summary>
    internal sealed class WorkspaceSettingsViewModel : ObservableObject
    {
        private readonly MainViewModel _model;
        private WorkspaceRow _selected;
        private WorkspaceRow _mine;
        private WorkspaceRow _current;
        private bool _autoSave;
        private bool _reset;

        internal WorkspaceSettingsViewModel(MainViewModel model)
        {
            _model = model;
            Rows = new ObservableCollection<WorkspaceRow>(model.SavedWorkspaces.Select(w => new WorkspaceRow(w)));
            _mine = RowOf(model.MyWorkspace) ?? Rows.First(r => r.Saved.IsDrafting);
            _current = RowOf(model.CurrentWorkspace);
            _selected = _current ?? Rows[0];
            _autoSave = model.WorkspacesAutoSave;
        }

        public ObservableCollection<WorkspaceRow> Rows { get; }

        public WorkspaceRow Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    RaiseButtons();
                }
            }
        }

        public WorkspaceRow Mine
        {
            get => _mine;
            set => Set(ref _mine, value);
        }

        public bool AutoSave
        {
            get => _autoSave;
            set
            {
                if (Set(ref _autoSave, value))
                {
                    Raise(nameof(DoNotSave));
                }
            }
        }

        public bool DoNotSave
        {
            get => !_autoSave;
            set => AutoSave = !value;
        }

        public bool CanMoveUp => _selected != null && Rows.IndexOf(_selected) > 0;

        public bool CanMoveDown => _selected != null && Rows.IndexOf(_selected) < Rows.Count - 1;

        public bool CanRename => _selected != null && !_selected.Saved.IsDrafting;

        public bool CanDelete => _selected != null;

        public string DeleteText =>
            _selected != null && _selected.Saved.IsDrafting
                ? CadTexts.Get("ui.workspace.reset")
                : CadTexts.Get("ui.workspace.delete");

        internal void MoveUp() => Move(-1);

        internal void MoveDown() => Move(1);

        /// <summary>The question Rename asks, which stays open with the reason while the name is refused.</summary>
        internal ToolPaletteNameViewModel RenameDialog() =>
            new ToolPaletteNameViewModel(
                CadTexts.Get("ui.workspace.title.rename-workspace"),
                CadTexts.Get("ui.workspace.workspace-name"),
                _selected?.Name
            )
            {
                Refusal = RenameRefusal,
            };

        /// <summary>Renames the selected workspace; false where the name cannot be, or another has it.</summary>
        internal bool Rename(string name)
        {
            name = (name ?? string.Empty).Trim();

            if (!CanRename || RenameRefusal(name) != null)
            {
                return false;
            }

            _selected.Name = name;
            return true;
        }

        private string RenameRefusal(string name)
        {
            if (!CadSavedWorkspace.IsValidName(name))
            {
                return MainViewModel.InvalidWorkspaceName(name);
            }

            WorkspaceRow other = Rows.FirstOrDefault(r => r != _selected && CadSavedWorkspace.Same(r.Name, name));
            return other == null ? null : MainViewModel.WorkspaceNameInUse(other.Name);
        }

        /// <summary>Deletes the selected workspace, or puts Drafting &amp; Annotation back as first installed.</summary>
        internal void Delete()
        {
            if (_selected == null)
            {
                return;
            }

            if (_selected.Saved.IsDrafting)
            {
                _selected.Saved = _selected.Saved.WithArrangement(null);
                _reset = true;
                return;
            }

            WorkspaceRow gone = _selected;
            int at = Rows.IndexOf(gone);
            Rows.Remove(gone);

            if (_mine == gone)
            {
                Mine = Rows.First(r => r.Saved.IsDrafting);
            }

            _current = _current == gone ? null : _current;
            Selected = Rows[Math.Min(at, Rows.Count - 1)];
        }

        internal void Apply() =>
            _model.ApplyWorkspaceSettings(
                Rows.Select(r => r.ToWorkspace()).ToList(),
                _current?.Name ?? string.Empty,
                _mine?.Name ?? CadSavedWorkspace.Drafting,
                _autoSave,
                _reset
            );

        private WorkspaceRow RowOf(string name) => Rows.FirstOrDefault(r => CadSavedWorkspace.Same(r.Name, name));

        private void Move(int by)
        {
            int at = Rows.IndexOf(_selected);
            int to = at + by;

            if (at >= 0 && to >= 0 && to < Rows.Count)
            {
                Rows.Move(at, to);
                RaiseButtons();
            }
        }

        private void RaiseButtons()
        {
            Raise(nameof(CanMoveUp));
            Raise(nameof(CanMoveDown));
            Raise(nameof(CanRename));
            Raise(nameof(CanDelete));
            Raise(nameof(DeleteText));
        }
    }
}
