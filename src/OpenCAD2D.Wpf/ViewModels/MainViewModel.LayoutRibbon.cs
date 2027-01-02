using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Layout ribbon tab, as AutoCAD 2021's while a layout is current: Layout (New Layout, From Template..., Page Setup)
    /// and Layout Viewports (Rectangular, Polygonal, Object, Named, Clip, Lock and Unlock, and the launcher of VPORTS's
    /// dialog). Every button runs its command, as typed. AutoCAD's panels that document 3D models are left out.
    /// </summary>
    public sealed class LayoutRibbonViewModel
    {
        internal LayoutRibbonViewModel(MainViewModel model)
        {
            Model = model;
            ViewportsLauncherCommand = AnnotateRibbonViewModel.Launcher(model, "VPORTS");
        }

        /// <summary>Gets the window's view model, whose commands the buttons run.</summary>
        public MainViewModel Model { get; }

        /// <summary>Gets the command of the launcher of Layout Viewports: VPORTS, the Viewports dialog.</summary>
        public ICommand ViewportsLauncherCommand { get; }
    }

    /// <summary>The Layout tab, there while a layout is current, and the drawings View › Interface › Switch Windows lists.</summary>
    public sealed partial class MainViewModel
    {
        private CadBuiltInTab _layoutTab;

        /// <summary>
        /// Gets the Layout ribbon tab, after Settings, shown while the drawing shown is in a layout, a floating viewport of it
        /// too, and not in model space nor in the Block Editor. It never becomes the tab shown by itself; where it is the one
        /// shown when it goes, Home is.
        /// </summary>
        public CadWorkspaceExtension LayoutTab
        {
            get
            {
                if (_layoutTab == null)
                {
                    _layoutTab = new CadBuiltInTab(
                        CadTexts.Get("ui.main.layout"),
                        new LayoutRibbonViewModel(this),
                        IsLayoutShown
                    );
                    _builtInTabs.Add(_layoutTab);
                }

                return _layoutTab;
            }
        }

        private bool IsLayoutShown => _current != null && !_current.Document.CurrentSpace.IsModel && !IsBlockEditing;

        /// <summary>Shows the Layout tab or hides it as the space shown is now, Home taking its place where it was the tab shown.</summary>
        private void SyncLayoutTab()
        {
            if (_layoutTab == null)
            {
                return;
            }

            _layoutTab.SetVisible(IsLayoutShown);

            if (!_layoutTab.IsTabVisible && SelectedTab == _layoutTab)
            {
                SelectedTab = null;
            }
        }

        /// <summary>
        /// Gets the items of View › Interface › Switch Windows: the drawings open in the order of the DRAWINGS list, those the
        /// list's search hides too, numbered from 1, the drawing shown ticked and one with changes not saved marked *, as
        /// "2 Details.dwg *", its full path as its tooltip. Choosing one shows it.
        /// </summary>
        /// <returns>The items; none with no drawing open.</returns>
        public IReadOnlyList<CadMenuItemViewModel> SwitchWindowsItems() =>
            Grouped(Listed().Where(f => f.Document != null).Select(f => (File: f, Info: f.Info(_extensions))))
                .SelectMany(g => g.Value)
                .Select(
                    (item, index) =>
                        new CadMenuItemViewModel(
                            (index + 1).ToString(CultureInfo.InvariantCulture)
                                + " "
                                + (item.Info?.Label ?? item.File.Name)
                                + (item.File.Document.IsModified ? " *" : string.Empty),
                            () => ShowDocument(item.File.Document),
                            toolTip: item.File.Path,
                            isChecked: item.File == _current
                        )
                )
                .ToList();
    }
}
