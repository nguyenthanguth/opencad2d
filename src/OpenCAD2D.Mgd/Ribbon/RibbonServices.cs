using System;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;
using OpenCAD2D.UI;

namespace OpenCAD2D.Ribbon
{
    /// <summary>The palette the ribbon is in, AutoCAD's <c>RibbonPaletteSet</c>: here the top of the window itself.</summary>
    public class RibbonPaletteSet
    {
        internal RibbonPaletteSet() { }

        /// <summary>Gets the ribbon.</summary>
        public RibbonControl RibbonControl => ToolRibbon.Instance.Control;
    }

    /// <summary>Where a tool finds the ribbon's palette, AutoCAD's <c>RibbonServices</c>.</summary>
    public static class RibbonServices
    {
        private static readonly EventList Created = new EventList();
        private static readonly RibbonPaletteSet Set = new RibbonPaletteSet();

        /// <summary>Raised once the window has its ribbon.</summary>
        public static event EventHandler RibbonPaletteSetCreated
        {
            add => Created.Add(value);
            remove => Created.Remove(value);
        }

        /// <summary>Gets the ribbon's palette; null before the window has a ribbon, and where there is no window.</summary>
        public static RibbonPaletteSet RibbonPaletteSet => ToolRibbon.Instance.Shown == null ? null : Set;

        /// <summary>
        /// Gets the ribbon's palette, also before the window is there: a tab added to its ribbon shows once the window does.
        /// </summary>
        /// <returns>The palette.</returns>
        public static RibbonPaletteSet CreateRibbonPaletteSet() => Set;

        internal static void RaiseCreated() => Created.Invoke(h => ((EventHandler)h)(null, EventArgs.Empty));
    }
}
