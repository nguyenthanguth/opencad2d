using System;
using OpenCAD2D.Runtime;
using OpenCAD2D.Windows;

namespace OpenCAD2D.ApplicationServices
{
    public abstract partial class Application
    {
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
