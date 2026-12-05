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

        /// <summary>Gets the line under the name, such as "DXF · 412 entities"; null for none.</summary>
        public string Detail
        {
            get => _detail;
            internal set
            {
                if (Set(ref _detail, value))
                {
                    Raise(nameof(HasDetail));
                }
            }
        }

        /// <summary>Gets whether there is a line under the name.</summary>
        public bool HasDetail => !string.IsNullOrEmpty(_detail);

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

        /// <summary>
        /// Gets the tooltip of the toggle, as AutoCAD 2021's button names the setting, with the variable behind it and its key:
        /// "Display grid (GRIDMODE, F7)" for GRID; null for a toggle that has none (DYN's is its own).
        /// </summary>
        public string ToolTip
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
                    case "OTRACK":
                        return "Object snap tracking (AUTOSNAP, F11)";
                    case "OSNAP":
                        return "Object snap (OSMODE, F3)";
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
}
