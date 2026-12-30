using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>A loaded customization group as Load/Unload Customizations lists it.</summary>
    internal sealed class CustomizationRow
    {
        internal CustomizationRow(string name, string where, bool canUnload)
        {
            Name = name;
            Where = where;
            CanUnload = canUnload;
        }

        public string Name { get; }

        /// <summary>Gets the file, or the name of the .bundle that brought it.</summary>
        public string Where { get; }

        internal bool CanUnload { get; }

        public override string ToString() => Name;
    }

    /// <summary>Load/Unload Customizations, the dialog of CUILOAD and MENULOAD.</summary>
    internal sealed class CustomizationsViewModel : ObservableObject
    {
        private readonly MainViewModel _model;
        private readonly DelegateCommand _unload;
        private readonly DelegateCommand _load;
        private CustomizationRow _selected;
        private string _fileName = string.Empty;

        internal CustomizationsViewModel(MainViewModel model)
        {
            _model = model;
            _unload = new DelegateCommand(_ => Unload(), _ => Selected?.CanUnload == true);
            _load = new DelegateCommand(_ => Load(), _ => FileName.Trim().Length > 0);
            BrowseCommand = new DelegateCommand(_ => Browse());
            Refresh();
        }

        /// <summary>Gets or sets how the window asks for a file: given the one typed, the file chosen, or null.</summary>
        internal Func<string, string> AskFile { get; set; }

        public ObservableCollection<CustomizationRow> Groups { get; } = new ObservableCollection<CustomizationRow>();

        public CustomizationRow Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    _unload.RaiseCanExecuteChanged();
                }
            }
        }

        public string FileName
        {
            get => _fileName;
            set
            {
                if (Set(ref _fileName, value ?? string.Empty))
                {
                    _load.RaiseCanExecuteChanged();
                }
            }
        }

        public ICommand UnloadCommand => _unload;

        public ICommand LoadCommand => _load;

        public ICommand BrowseCommand { get; }

        private void Refresh()
        {
            Groups.Clear();

            foreach (OpenCAD2D.Plugins.CadCustomization group in _model.Customizations.Groups)
            {
                Groups.Add(
                    new CustomizationRow(
                        group.Name,
                        group.Bundle == null ? group.Path : Path.GetFileName(group.Bundle),
                        group.Bundle == null
                    )
                );
            }

            Selected = Groups.FirstOrDefault();
        }

        private void Load()
        {
            string typed = FileName.Trim().Trim('"');

            if (typed.Length == 0)
            {
                return;
            }

            OpenCAD2D.Plugins.CadCustomizationResult result = _model.LoadCustomization(
                _model.FindCustomizationFile(typed, _model.Document)
            );

            foreach (string line in result.Lines)
            {
                _model.Say(line);
            }

            Refresh();

            if (result.Succeeded)
            {
                Selected = Groups.FirstOrDefault(g => g.Name == result.Group.Name);
            }
        }

        private void Unload()
        {
            if (Selected?.CanUnload != true)
            {
                return;
            }

            foreach (string line in _model.UnloadCustomization(Selected.Name).Lines)
            {
                _model.Say(line);
            }

            Refresh();
        }

        private void Browse()
        {
            string chosen = AskFile?.Invoke(FileName);

            if (chosen != null)
            {
                FileName = chosen;
            }
        }
    }
}
