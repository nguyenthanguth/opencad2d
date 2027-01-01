using System;
using System.Collections.Generic;

namespace OpenCAD2D.Plugins
{
    // What the window draws of the ribbon tools make with OpenCAD2D.Mgd (OpenCAD2D.UI): the library of the tools keeps the
    // objects a tool holds, and hands the window a reading of those that are shown. The window draws the reading, and reads
    // again when told. Neither side names a type of the other: a picture is an object, a WPF ImageSource.

    /// <summary>The window that draws the tools' ribbon.</summary>
    internal interface ICadRibbonWindow
    {
        /// <summary>Something of the tools' ribbon changed; called from the thread that changed it.</summary>
        void RibbonChanged();

        /// <summary>A tool asks for one of its tabs to be shown.</summary>
        /// <param name="source">The tab's <see cref="CadToolTab.Source"/>; for a tab of the window's own, its id.</param>
        void ShowRibbonTab(object source);

        /// <summary>Whether a tab of the window's own is on the row of tabs now.</summary>
        /// <param name="id">Its <see cref="CadAppTab.Id"/>.</param>
        bool IsRibbonTabShown(string id);
    }

    /// <summary>The ribbon of the tools, one for the process.</summary>
    internal interface ICadToolRibbon
    {
        /// <summary>A window is there to draw the ribbon; the tools are told that the ribbon is there.</summary>
        /// <param name="window">The window, in place of the one before.</param>
        void Attach(ICadRibbonWindow window);

        /// <summary>
        /// Reads the tabs that are shown, left to right, and the window's own tabs that hold a tool's panel, with those
        /// panels alone.
        /// </summary>
        IReadOnlyList<CadToolTab> Read();

        /// <summary>Reads the items tools added to the quick access toolbar, left to right.</summary>
        IReadOnlyList<CadToolItem> ReadQuickAccess();

        /// <summary>The window shows another tab.</summary>
        /// <param name="source">
        /// The tools' tab shown; the id of a tab of the window's own; null for one that is none of
        /// <see cref="CadAppTab.All"/>, as a contextual one.
        /// </param>
        void TabShown(object source);
    }

    /// <summary>
    /// A tab of the window's own as a tool sees it: its id, its name and the names of its panels, as the window draws them
    /// (CadWorkspace.xaml). The ids are those of the same tabs in AutoCAD 2021's default workspace (the UIDs of
    /// acad.CUIX); Express Tools, Settings and Layout have ids of ours.
    /// </summary>
    internal sealed class CadAppTab
    {
        internal const string Home = "ID_TabHome";
        internal const string Insert = "ID_TabInsert";
        internal const string Annotate = "ID_TabAnnotate";
        internal const string Parametric = "ID_TabParametric";
        internal const string View = "ID_TabView";
        internal const string Manage = "ID_TabManage";
        internal const string Output = "ID_TabOutput";
        internal const string ExpressTools = "ID_TabExpressTools";
        internal const string Settings = "ID_TabSettings";
        internal const string Layout = "ID_TabLayout";

        private CadAppTab(string id, string title, params string[] panels)
        {
            Id = id;
            Title = title;
            Panels = panels;
        }

        /// <summary>The tabs, left to right. The Plugins tab and the contextual tabs are not told to a tool.</summary>
        internal static IReadOnlyList<CadAppTab> All { get; } =
            new[]
            {
                new CadAppTab(
                    Home,
                    "Home",
                    "Draw",
                    "Modify",
                    "Annotation",
                    "Layers",
                    "Block",
                    "Properties",
                    "Groups",
                    "Utilities",
                    "Clipboard",
                    "View"
                ),
                new CadAppTab(
                    Insert,
                    "Insert",
                    "Block",
                    "Block Definition", // not translated: a name plugins and tools refer to, or a line of the log
                    "Reference",
                    "Import",
                    "Data",
                    "Linking & Extraction"
                ),
                new CadAppTab(
                    Annotate,
                    "Annotate",
                    "Text",
                    "Dimensions",
                    "Centerlines",
                    "Leaders",
                    "Tables",
                    "Markup",
                    "Annotation Scaling" // not translated: a name plugins and tools refer to, or a line of the log
                ),
                new CadAppTab(Parametric, "Parametric", "Geometric", "Dimensional", "Manage"),
                new CadAppTab(
                    View,
                    "View",
                    "Viewport Tools", // not translated: a name plugins and tools refer to, or a line of the log
                    "Named Views", // not translated: a name plugins and tools refer to, or a line of the log
                    "Model Viewports", // not translated: a name plugins and tools refer to, or a line of the log
                    "Palettes",
                    "Interface",
                    "Navigate",
                    "Views",
                    "Drafting"
                ),
                new CadAppTab(Manage, "Manage", "Customization", "Applications", "CAD Standards", "Cleanup"), // not translated: a name plugins and tools refer to, or a line of the log
                new CadAppTab(Output, "Output", "Plot", "Export to DWF/PDF"), // not translated: a name plugins and tools refer to, or a line of the log
                new CadAppTab(
                    ExpressTools,
                    "Express Tools", // not translated: a name plugins and tools refer to, or a line of the log
                    "Blocks",
                    "Text",
                    "Modify",
                    "Layout",
                    "Draw",
                    "Dimension",
                    "Tools"
                ),
                new CadAppTab(Settings, "Settings", "Options", "Tools"),
                new CadAppTab(Layout, "Layout", "Layout", "Layout Viewports"), // not translated: a name plugins and tools refer to, or a line of the log
            };

        internal string Id { get; }

        internal string Title { get; }

        internal IReadOnlyList<string> Panels { get; }
    }

    /// <summary>A tab as the window draws it.</summary>
    internal sealed class CadToolTab
    {
        public object Source { get; set; }

        /// <summary>The id of the window's own tab the panels stand on; null for a tool's tab.</summary>
        public string AppId { get; set; }

        public string Title { get; set; }

        public string Id { get; set; }

        public bool IsEnabled { get; set; }

        /// <summary>A contextual tab of a tool's: drawn in green after the others.</summary>
        public bool IsContextual { get; set; }

        public IReadOnlyList<CadToolPanel> Panels { get; set; }
    }

    /// <summary>A panel as the window draws it.</summary>
    internal sealed class CadToolPanel
    {
        public object Source { get; set; }

        public string Title { get; set; }

        public bool IsEnabled { get; set; }

        /// <summary>The rows of the panel, one under the other, each left to right.</summary>
        public IReadOnlyList<IReadOnlyList<CadToolItem>> Rows { get; set; }

        /// <summary>The rows the panel's slide-out drops; empty for none.</summary>
        public IReadOnlyList<IReadOnlyList<CadToolItem>> SlideOutRows { get; set; }

        /// <summary>The panel's launcher; null for none.</summary>
        public CadToolItem Launcher { get; set; }
    }

    /// <summary>What an item of a tool's panel is.</summary>
    internal enum CadToolItemKind
    {
        Button,
        Toggle,
        CheckBox,
        Label,
        TextBox,
        Line,
        Space,
        Rows,

        /// <summary>A button with a list under it: a split button or a menu button.</summary>
        DropDown,

        /// <summary>A box that picks one of its choices, or takes typed words.</summary>
        Combo,

        /// <summary>Choices shown as pictures in the panel itself.</summary>
        Gallery,
    }

    /// <summary>An item as the window draws it.</summary>
    internal sealed class CadToolItem
    {
        public object Source { get; set; }

        public CadToolItemKind Kind { get; set; }

        /// <summary>The name of the assembly of the tool that put the item there, which messages and tooltips name.</summary>
        public string Tool { get; set; }

        public string Text { get; set; }

        public bool ShowText { get; set; }

        /// <summary>The picture, a WPF ImageSource; null for none, or where the item hides it.</summary>
        public object Image { get; set; }

        public bool IsLarge { get; set; }

        /// <summary>The picture over the text, else beside it.</summary>
        public bool IsVertical { get; set; }

        public bool IsEnabled { get; set; }

        /// <summary>Whether a toggle or a check box is on; null for neither.</summary>
        public bool? IsChecked { get; set; }

        public double MinWidth { get; set; }

        /// <summary>The width asked for; NaN for the item's own.</summary>
        public double Width { get; set; }

        public CadToolToolTip ToolTip { get; set; }

        /// <summary>Whether the tooltip shows on an item that is off.</summary>
        public bool ShowToolTipOnDisabled { get; set; }

        /// <summary>What a text box holds.</summary>
        public string Value { get; set; }

        /// <summary>What an empty text box shows.</summary>
        public string Prompt { get; set; }

        public bool AcceptsOnLostFocus { get; set; }

        public bool SelectsOnFocus { get; set; }

        /// <summary>The rows of a row panel.</summary>
        public IReadOnlyList<IReadOnlyList<CadToolItem>> Rows { get; set; }

        /// <summary>The list of a drop-down, a combo box or a gallery; null for none.</summary>
        public IReadOnlyList<CadToolChoice> Choices { get; set; }

        /// <summary>Whether a drop-down is two buttons: the upper part runs <see cref="Click"/>, the arrow lists.</summary>
        public bool IsSplit { get; set; }

        /// <summary>The place in <see cref="Choices"/> of the one picked; -1 for none.</summary>
        public int Selected { get; set; }

        /// <summary>Whether a combo box takes typed words, which <see cref="Value"/> holds and <see cref="Enter"/> takes.</summary>
        public bool IsEditable { get; set; }

        /// <summary>How many rows of choices a gallery shows.</summary>
        public int GalleryRows { get; set; }

        /// <summary>The height of a choice of a gallery; NaN for its own.</summary>
        public double ChoiceHeight { get; set; }

        /// <summary>The width of a choice of a gallery; NaN for its own.</summary>
        public double ChoiceWidth { get; set; }

        /// <summary>How high the dropped list may be.</summary>
        public double DropHeight { get; set; }

        /// <summary>How wide the dropped list is; NaN for its own width.</summary>
        public double DropWidth { get; set; }

        /// <summary>What the list does as it drops (true) and shuts (false); null for nothing. It may throw.</summary>
        public Action<bool> DropDown { get; set; }

        /// <summary>What a click does; null for what is not clicked. It may throw: the tool's own code runs.</summary>
        public Action Click { get; set; }

        /// <summary>What Enter in a text box does with what was typed. It may throw.</summary>
        public Action<string> Enter { get; set; }
    }

    /// <summary>A choice of a list of the tools' ribbon, as the window draws it.</summary>
    internal sealed class CadToolChoice
    {
        public object Source { get; set; }

        public string Text { get; set; }

        /// <summary>What the list says under the words; null for none.</summary>
        public string Description { get; set; }

        /// <summary>The picture, a WPF ImageSource; null for none.</summary>
        public object Image { get; set; }

        /// <summary>The picture is drawn 32 wide, else 16.</summary>
        public bool IsLarge { get; set; }

        /// <summary>A line between choices; nothing else is set.</summary>
        public bool IsSeparator { get; set; }

        public bool IsEnabled { get; set; }

        /// <summary>The choice is ticked.</summary>
        public bool IsChecked { get; set; }

        /// <summary>The words are not drawn: a list of pictures alone.</summary>
        public bool HidesText { get; set; }

        /// <summary>The menu under the choice; null for none.</summary>
        public IReadOnlyList<CadToolChoice> Children { get; set; }

        /// <summary>What picking the choice does; null for nothing. It may throw.</summary>
        public Action Pick { get; set; }
    }

    /// <summary>A tooltip as the window draws it.</summary>
    internal sealed class CadToolToolTip
    {
        public string Title { get; set; }

        /// <summary>A string, or anything WPF can show; null for none.</summary>
        public object Content { get; set; }

        public object Image { get; set; }

        /// <summary>What AutoCAD shows after a moment more, under the content; null for none.</summary>
        public object Expanded { get; set; }

        public object ExpandedImage { get; set; }
    }
}
