using System;

namespace OpenCAD2D
{
    /// <summary>Tells the handlers of the app from those of other code, which an event is raised to isolate: a plugin's, a reactor's, a script's.</summary>
    internal static class CadHandlerOwner
    {
        /// <summary>
        /// Gets whether a handler is the app's own: its method is declared in an assembly named OpenCAD2D.* or GeometryHelper*
        /// (the window, the canvas, the palettes and the core's helpers). A handler with no declaring type, such as one made from a
        /// dynamic method, is not.
        /// </summary>
        /// <param name="handler">The handler.</param>
        internal static bool IsOwn(Delegate handler)
        {
            string name = handler.Method.DeclaringType?.Assembly.GetName().Name;
            return name != null
                && (
                    name.StartsWith("OpenCAD2D.", StringComparison.Ordinal)
                    || name.StartsWith("GeometryHelper", StringComparison.Ordinal)
                );
        }
    }
}
