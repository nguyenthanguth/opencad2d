using System.Collections.Generic;

namespace OpenCAD2D.Plugins
{
    // What a partial CUIX of AutoCAD's holds, as far as the window shows it: the macros, the ribbon tabs and the pull-down
    // menus. A plain reading (CadCuix.Reader.cs): nothing of it runs and nothing of the window is here. The objects are kept
    // as they are read, so that the window can tell one button from another from one drawing of the ribbon to the next.

    /// <summary>A customization file as read.</summary>
    internal sealed partial class CadCuix
    {
        /// <summary>Gets the full path of the file.</summary>
        internal string Path { get; private set; }

        /// <summary>Gets the menu group's name, as "STEELWORK".</summary>
        internal string Name { get; private set; }

        /// <summary>Gets the name the group's tab is given where the file holds menus alone.</summary>
        internal string DisplayName { get; private set; }

        /// <summary>Gets the macros by their UID.</summary>
        internal Dictionary<string, CadCuixMacro> Macros { get; } =
            new Dictionary<string, CadCuixMacro>(System.StringComparer.OrdinalIgnoreCase);

        /// <summary>Gets the ribbon tabs, left to right.</summary>
        internal List<CadCuixTab> Tabs { get; } = new List<CadCuixTab>();

        /// <summary>Gets the pull-down menus, left to right; the submenus are inside them.</summary>
        internal List<CadCuixMenu> Menus { get; } = new List<CadCuixMenu>();

        /// <summary>Gets the pictures of the file that a button or an item names, by name.</summary>
        internal Dictionary<string, byte[]> Images { get; } =
            new Dictionary<string, byte[]>(System.StringComparer.OrdinalIgnoreCase);

        /// <summary>Gets what the app does not show, counted by kind, in the order first met.</summary>
        internal List<KeyValuePair<string, int>> Ignored { get; } = new List<KeyValuePair<string, int>>();

        /// <summary>Gets what could not be read or found, each with why.</summary>
        internal List<string> Faults { get; } = new List<string>();
    }

    /// <summary>A macro: what a button or a menu item runs.</summary>
    internal sealed class CadCuixMacro
    {
        internal string Uid { get; set; }

        internal string Name { get; set; }

        internal string Command { get; set; }

        internal string Help { get; set; }

        /// <summary>Gets the name of the 16 pixel picture, as the file writes it; empty for none.</summary>
        internal string SmallImage { get; set; }

        /// <summary>Gets the name of the 32 pixel picture; empty for none.</summary>
        internal string LargeImage { get; set; }
    }

    internal sealed class CadCuixTab
    {
        internal string Id { get; set; }

        internal string Title { get; set; }

        internal List<CadCuixPanel> Panels { get; } = new List<CadCuixPanel>();
    }

    internal sealed class CadCuixPanel
    {
        internal string Title { get; set; }

        /// <summary>Gets the rows, one under the other.</summary>
        internal List<List<CadCuixItem>> Rows { get; } = new List<List<CadCuixItem>>();

        /// <summary>Gets the rows below the panel break, which the panel's title drops.</summary>
        internal List<List<CadCuixItem>> SlideOutRows { get; } = new List<List<CadCuixItem>>();

        /// <summary>Gets the launcher's macro; null for none.</summary>
        internal CadCuixMacro Launcher { get; set; }
    }

    internal enum CadCuixItemKind
    {
        Button,
        Toggle,
        Separator,

        /// <summary>Rows of buttons inside a row of a panel.</summary>
        SubPanel,

        /// <summary>A button with a list: a split button where it has two parts.</summary>
        List,
    }

    internal sealed class CadCuixItem
    {
        internal CadCuixItemKind Kind { get; set; }

        /// <summary>Gets the words of the button, a line break as "\n".</summary>
        internal string Text { get; set; }

        internal bool ShowText { get; set; }

        internal bool IsLarge { get; set; }

        /// <summary>Gets the macro; null for a list, a separator and a sub panel.</summary>
        internal CadCuixMacro Macro { get; set; }

        /// <summary>Gets the tooltip's title where the button has its own.</summary>
        internal string TooltipTitle { get; set; }

        /// <summary>Gets the pictures the button names over those of its macro; null for none.</summary>
        internal string SmallImage { get; set; }

        internal string LargeImage { get; set; }

        internal List<List<CadCuixItem>> Rows { get; set; }

        /// <summary>Gets the items of a list, separators among them.</summary>
        internal List<CadCuixItem> Items { get; set; }

        /// <summary>Gets whether a list is two buttons, the upper one running.</summary>
        internal bool IsSplit { get; set; }

        /// <summary>Gets whether the upper part shows the item last picked.</summary>
        internal bool FollowsPick { get; set; }

        /// <summary>Gets whether the upper part keeps the list's own words while it follows the pick.</summary>
        internal bool KeepsText { get; set; }

        /// <summary>A button like this one; its rows and items are still this one's.</summary>
        internal CadCuixItem Copy() => (CadCuixItem)MemberwiseClone();
    }

    /// <summary>A pull-down menu, or a submenu.</summary>
    internal sealed class CadCuixMenu
    {
        internal string Title { get; set; }

        internal List<CadCuixMenuItem> Items { get; } = new List<CadCuixMenuItem>();
    }

    internal sealed class CadCuixMenuItem
    {
        internal bool IsSeparator { get; set; }

        /// <summary>Gets the label as written, which may start with DIESEL, "~" or "!.".</summary>
        internal string Text { get; set; }

        internal CadCuixMacro Macro { get; set; }

        internal CadCuixMenu Submenu { get; set; }
    }
}
