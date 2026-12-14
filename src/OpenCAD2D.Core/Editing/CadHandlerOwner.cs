using System;
using System.Reflection;
using System.Threading;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// Tells the handlers of the app from those of other code, which an event is raised to isolate: a plugin's, a reactor's, a
    /// script's. The app's own are the ones declared in the assemblies the app has registered, by identity and not by name, so that a
    /// plugin called OpenCAD2D.Stairs or GeometryHelperTools is isolated like any other.
    /// </summary>
    internal static class CadHandlerOwner
    {
        private static readonly object Gate = new object();

        // The assemblies of the app: this one and GeometryHelper's, then those its hosts register. Replaced whole, never changed, so
        // that a handler on any thread reads it with no lock.
        private static Assembly[] _own = { typeof(CadDocument).Assembly, typeof(DxfDatabase).Assembly };

        /// <summary>Registers an assembly of the app itself (the window's, the MCP server's) whose handlers are not isolated; once the host starts, before any drawing is made.</summary>
        /// <param name="assembly">The assembly.</param>
        internal static void Register(Assembly assembly)
        {
            lock (Gate)
            {
                Assembly[] own = _own;

                if (Array.IndexOf(own, assembly) >= 0)
                {
                    return;
                }

                var next = new Assembly[own.Length + 1];
                Array.Copy(own, next, own.Length);
                next[own.Length] = assembly;
                Volatile.Write(ref _own, next);
            }
        }

        /// <summary>
        /// Gets whether a handler is the app's own: its method is declared in an assembly registered with
        /// <see cref="Register"/> (this one and GeometryHelper's are always). A handler with no declaring type, such as one made
        /// from a dynamic method, is not.
        /// </summary>
        /// <param name="handler">The handler.</param>
        internal static bool IsOwn(Delegate handler)
        {
            Assembly assembly = handler.Method.DeclaringType?.Assembly;

            if (assembly == null)
            {
                return false;
            }

            foreach (Assembly own in Volatile.Read(ref _own))
            {
                if (ReferenceEquals(own, assembly))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
