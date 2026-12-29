using System;
using System.Collections.Generic;
using OpenCAD2D.ApplicationServices;

namespace OpenCAD2D.Windows
{
    /// <summary>What happened to a palette set, told by <see cref="PaletteSet.StateChanged"/>.</summary>
    public sealed class PaletteSetStateEventArgs : EventArgs
    {
        /// <summary>Makes the event of a new state.</summary>
        /// <param name="state">The state.</param>
        public PaletteSetStateEventArgs(StateEventIndex state) => NewState = state;

        /// <summary>Gets the state: Show or Hide.</summary>
        public StateEventIndex NewState { get; }
    }

    /// <summary>Told of a palette set shown or hidden.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">The new state.</param>
    public delegate void PaletteSetStateEventHandler(object sender, PaletteSetStateEventArgs e);

    /// <summary>Another palette of a set came to the front.</summary>
    public sealed class PaletteActivatedEventArgs : EventArgs
    {
        /// <summary>Makes the event.</summary>
        /// <param name="activated">The palette now shown.</param>
        /// <param name="deactivated">The palette shown before; null where there was none.</param>
        public PaletteActivatedEventArgs(Palette activated, Palette deactivated)
        {
            Activated = activated;
            Deactivated = deactivated;
        }

        /// <summary>Gets the palette now shown.</summary>
        public Palette Activated { get; }

        /// <summary>Gets the palette shown before.</summary>
        public Palette Deactivated { get; }
    }

    /// <summary>Told of another palette shown.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">The palettes.</param>
    public delegate void PaletteActivatedEventHandler(object sender, PaletteActivatedEventArgs e);

    /// <summary>The new size of a palette set: a floating one with its title, a docked one its place in the column.</summary>
    public sealed class PaletteSetSizeEventArgs : EventArgs
    {
        /// <summary>Makes the event.</summary>
        /// <param name="cx">The width in pixels.</param>
        /// <param name="cy">The height in pixels.</param>
        /// <param name="dx">The width in device-independent units.</param>
        /// <param name="dy">The height in device-independent units.</param>
        public PaletteSetSizeEventArgs(int cx, int cy, double dx, double dy)
        {
            Width = cx;
            Height = cy;
            DeviceIndependentWidth = dx;
            DeviceIndependentHeight = dy;
        }

        /// <summary>Gets the width in pixels.</summary>
        public int Width { get; }

        /// <summary>Gets the height in pixels.</summary>
        public int Height { get; }

        /// <summary>Gets the width in device-independent units: 500 pixels at 150 % are 333.3.</summary>
        public double DeviceIndependentWidth { get; }

        /// <summary>Gets the height in device-independent units.</summary>
        public double DeviceIndependentHeight { get; }
    }

    /// <summary>Told of a new size.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">The size.</param>
    public delegate void PaletteSetSizeEventHandler(object sender, PaletteSetSizeEventArgs e);

    /// <summary>Where a palette set was moved to, in pixels of the screen.</summary>
    public sealed class PaletteSetMoveEventArgs : EventArgs
    {
        /// <summary>Makes the event.</summary>
        /// <param name="x">The left edge.</param>
        /// <param name="y">The top edge.</param>
        public PaletteSetMoveEventArgs(int x, int y)
        {
            X = x;
            this.y = y;
        }

        /// <summary>Gets the left edge.</summary>
        public int X { get; }

        /// <summary>Gets the top edge (a small letter, as AutoCAD names it).</summary>
        public int y { get; }
    }

    /// <summary>Told of a move.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">The place.</param>
    public delegate void PaletteSetMoveEventHandler(object sender, PaletteSetMoveEventArgs e);

    /// <summary>The settings of a palette set as they are read or written.</summary>
    public sealed class PalettePersistEventArgs : EventArgs
    {
        /// <summary>Makes the event over a section of the settings.</summary>
        /// <param name="configurationSection">The section.</param>
        public PalettePersistEventArgs(IConfigurationSection configurationSection) =>
            ConfigurationSection = configurationSection;

        /// <summary>Gets the section of the set's Guid in the settings of tools.</summary>
        public IConfigurationSection ConfigurationSection { get; }
    }

    /// <summary>Told to read or to write the settings of a palette set.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">The section.</param>
    public delegate void PalettePersistEventHandler(object sender, PalettePersistEventArgs e);

    /// <summary>The keyboard came into a palette set.</summary>
    public sealed class PaletteSetFocusedEventArgs : EventArgs
    {
        /// <summary>Makes the event.</summary>
        public PaletteSetFocusedEventArgs() { }
    }

    /// <summary>Told of the keyboard coming into a palette set.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">Nothing.</param>
    public delegate void PaletteSetFocusedEventHandler(object sender, PaletteSetFocusedEventArgs e);

    /// <summary>F1 was pressed in a palette set.</summary>
    public sealed class PaletteSetHelpEventArgs : EventArgs
    {
        /// <summary>Makes the event.</summary>
        public PaletteSetHelpEventArgs() { }
    }

    /// <summary>Told to show the help of a palette set.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">Nothing.</param>
    public delegate void PaletteSetHelpEventHandler(object sender, PaletteSetHelpEventArgs e);

    /// <summary>The menu of a palette set as it is about to open: a tool adds items of its own.</summary>
    public sealed class PaletteAddContextMenuEventArgs : EventArgs
    {
        /// <summary>Makes the event.</summary>
        /// <param name="menuitems">The list a tool adds its items to.</param>
        /// <param name="removeMenuItems">The list a tool names items of the menu in; the app's own stay.</param>
        /// <param name="nHitFlag">Where the menu was asked for: 0.</param>
        /// <param name="nRightClkTab">The palette shown.</param>
        public PaletteAddContextMenuEventArgs(
            List<MenuItem> menuitems,
            List<int> removeMenuItems,
            int nHitFlag,
            int nRightClkTab
        )
        {
            MenuItems = menuitems;
            RemoveMenuItems = removeMenuItems;
            HitFlag = nHitFlag;
            RightClickTab = nRightClkTab;
        }

        /// <summary>Gets the list a tool adds its items to.</summary>
        public List<MenuItem> MenuItems { get; }

        /// <summary>Gets the list of items to take out, which changes nothing here.</summary>
        public List<int> RemoveMenuItems { get; }

        /// <summary>Gets where the menu was asked for: 0.</summary>
        public int HitFlag { get; }

        /// <summary>Gets the palette shown, from 0.</summary>
        public int RightClickTab { get; }
    }

    /// <summary>Told as a palette set's menu is about to open.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">The menu.</param>
    public delegate void PaletteAddContextMenuEventHandler(object sender, PaletteAddContextMenuEventArgs e);

    /// <summary>A drag of a palette set's title began or ended.</summary>
    public sealed class PaletteEnterSizeMoveEventArgs : EventArgs
    {
        /// <summary>Makes the event.</summary>
        /// <param name="bEnterSizeMove">True as the drag begins.</param>
        public PaletteEnterSizeMoveEventArgs(bool bEnterSizeMove) => EnterSizeMove = bEnterSizeMove;

        /// <summary>Gets whether the drag begins.</summary>
        public bool EnterSizeMove { get; }
    }

    /// <summary>Told of a drag of the title.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">Whether it begins.</param>
    public delegate void PaletteEnterSizeMoveEventHandler(object sender, PaletteEnterSizeMoveEventArgs e);

    /// <summary>Told as a palette set is destroyed.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">Nothing.</param>
    public delegate void PaletteSetDestroyEventHandler(object sender, EventArgs e);

    /// <summary>Told as the title strip of a floating palette set changes side.</summary>
    /// <param name="sender">The palette set.</param>
    /// <param name="e">Nothing.</param>
    public delegate void PaletteSetTitleBarLocationChangeEventHandler(object sender, EventArgs e);
}
