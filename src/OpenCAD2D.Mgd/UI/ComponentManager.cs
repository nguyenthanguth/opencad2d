using System;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>What <c>ComponentManager.ItemInitialized</c> gives: AutoCAD's <c>RibbonItemEventArgs</c>.</summary>
    public class RibbonItemEventArgs : EventArgs
    {
        internal RibbonItemEventArgs() { }

        /// <summary>Gets or sets the item.</summary>
        public RibbonItem Item { get; set; }
    }

    /// <summary>Where a tool finds the ribbon, AutoCAD's <c>ComponentManager</c>.</summary>
    public static class ComponentManager
    {
        /// <summary>The name of <see cref="Ribbon"/>.</summary>
        public static readonly string RibbonPropertyName = "Ribbon";

        private static readonly EventList Initialized = new EventList();

        /// <summary>
        /// Raised once the window's ribbon is there, for a tool whose <c>Initialize</c> ran before it: the tool's handler
        /// sees <see cref="Ribbon"/> and makes its tab. The item of the arguments is an empty one.
        /// </summary>
        public static event EventHandler<RibbonItemEventArgs> ItemInitialized
        {
            add => Initialized.Add(value);
            remove => Initialized.Remove(value);
        }

        /// <summary>Gets the ribbon; null before the window has one, and where there is no window.</summary>
        public static RibbonControl Ribbon => ToolRibbon.Instance.Shown;

        /// <summary>
        /// Gets the quick access toolbar, also before the window is there: what is added shows once it does.
        /// </summary>
        public static ToolBars.QuickAccessToolBarSource QuickAccessToolBar => ToolRibbon.Instance.QuickAccess;

        /// <summary>Gets the handle of the app's main window; zero where there is none.</summary>
        public static IntPtr ApplicationWindow => CadCodeHost.MainWindow;

        internal static void RaiseItemInitialized() =>
            Initialized.Invoke(h =>
                ((EventHandler<RibbonItemEventArgs>)h)(null, new RibbonItemEventArgs { Item = new RibbonItem() })
            );
    }
}
