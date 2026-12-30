using System;
using OpenCAD2D.Runtime;
using OpenCAD2D.Windows;

namespace OpenCAD2D.ApplicationServices
{
    public abstract partial class Application
    {
        /// <summary>
        /// Loads a partial CUIX as CUILOAD does: its ribbon tabs and pull-down menus come into the ribbon, and it is loaded
        /// again at the next start. A file that cannot be loaded says why on the command line.
        /// </summary>
        /// <param name="filename">The file's path, or its name on the support path.</param>
        /// <returns>True when the group of the file is loaded by this call; false too where there is no window.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public static bool LoadPartialMenu(string filename) =>
            CadCodeHost.PartialMenus?.Load(filename ?? throw new ArgumentNullException(nameof(filename))) == true;

        /// <summary>Unloads a customization group as CUIUNLOAD does.</summary>
        /// <param name="filename">The file it was loaded from, or the group's name.</param>
        /// <returns>True when a group was unloaded.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public static bool UnloadPartialMenu(string filename) =>
            CadCodeHost.PartialMenus?.Unload(filename ?? throw new ArgumentNullException(nameof(filename))) == true;

        /// <summary>Adds items to the right-click menu of a drawing with nothing selected.</summary>
        /// <param name="menuExtension">The items; adding them twice adds them once.</param>
        /// <exception cref="ArgumentNullException">Thrown when the items are null.</exception>
        public static void AddDefaultContextMenuExtension(ContextMenuExtension menuExtension) =>
            ToolMenus.Add(null, menuExtension);

        /// <summary>Takes away items added by <see cref="AddDefaultContextMenuExtension"/>.</summary>
        /// <param name="menuExtension">The items.</param>
        public static void RemoveDefaultContextMenuExtension(ContextMenuExtension menuExtension) =>
            ToolMenus.Remove(null, menuExtension);

        /// <summary>
        /// Adds items to the right-click menu shown while every object selected is of a class, or derives from it: a set given
        /// for <c>Curve</c> shows for lines and circles together.
        /// </summary>
        /// <param name="runtimeClass">The class.</param>
        /// <param name="menuExtension">The items.</param>
        /// <exception cref="ArgumentNullException">Thrown when the class or the items are null.</exception>
        public static void AddObjectContextMenuExtension(RXClass runtimeClass, ContextMenuExtension menuExtension) =>
            ToolMenus.Add(runtimeClass ?? throw new ArgumentNullException(nameof(runtimeClass)), menuExtension);

        /// <summary>Takes away items added by <see cref="AddObjectContextMenuExtension"/> for that class.</summary>
        /// <param name="runtimeClass">The class.</param>
        /// <param name="menuExtension">The items.</param>
        public static void RemoveObjectContextMenuExtension(RXClass runtimeClass, ContextMenuExtension menuExtension) =>
            ToolMenus.Remove(runtimeClass ?? throw new ArgumentNullException(nameof(runtimeClass)), menuExtension);
    }
}
