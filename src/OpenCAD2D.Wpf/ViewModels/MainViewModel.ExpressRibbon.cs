namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Express Tools ribbon tab, as AutoCAD 2021's: Blocks (Explode Attributes, Replace Block, Copy Nested Objects, Count
    /// Blocks), Text (the Modify Text split of Explode, Rotate and Justify, Convert to Mtext, Auto Number), Modify (Copy
    /// Multiple, Flatten Objects), Layout (List Viewport Scale) and Tools (Command Aliases, System Variables). Every button runs
    /// its command, as typed. AutoCAD's buttons whose commands this app does not have are left out.
    /// </summary>
    public sealed class ExpressToolsRibbonViewModel
    {
        internal ExpressToolsRibbonViewModel(MainViewModel model)
        {
            Model = model;
        }

        /// <summary>Gets the window's view model, whose commands the buttons run.</summary>
        public MainViewModel Model { get; }

        /// <summary>
        /// The command of the item picked last from the Modify Text split, as "TORIENT", null before a pick: the tab's buttons are
        /// made anew each time the tab is shown, and the split takes its top half from this.
        /// </summary>
        internal string ModifyTextChoice { get; set; }
    }

    /// <summary>The Express Tools ribbon tab.</summary>
    public sealed partial class MainViewModel
    {
        private CadBuiltInTab _expressToolsTab;

        /// <summary>
        /// Gets the Express Tools ribbon tab, always shown, after Plugins and the tabs plugins add, before Settings.
        /// </summary>
        public CadWorkspaceExtension ExpressToolsTab
        {
            get
            {
                if (_expressToolsTab == null)
                {
                    _expressToolsTab = new CadBuiltInTab("Express Tools", new ExpressToolsRibbonViewModel(this));
                    _builtInTabs.Add(_expressToolsTab);
                }

                return _expressToolsTab;
            }
        }
    }
}
