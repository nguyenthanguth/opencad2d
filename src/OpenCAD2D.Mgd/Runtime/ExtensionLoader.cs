using System;
using System.IO;
using System.Reflection;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using Path = System.IO.Path;

namespace OpenCAD2D.Runtime
{
    /// <summary>What a tool loads another tool's .dll with, as NETLOAD loads it: AutoCAD's <c>ExtensionLoader</c>.</summary>
    public sealed class ExtensionLoader
    {
        private ExtensionLoader() { }

        /// <summary>
        /// Gets whether the .dll at a full path is loaded: <c>C:\Tools\Stairs.dll</c> loaded by NETLOAD is, and the bare name
        /// <c>Stairs.dll</c> is not, as in AutoCAD 2021.
        /// </summary>
        /// <param name="fileName">The full path.</param>
        /// <returns>Whether a plugin of that file is loaded.</returns>
        public static bool IsLoaded(string fileName) =>
            !string.IsNullOrEmpty(fileName)
            && Path.IsPathFullyQualified(fileName)
            && MgdHost.Manager?.AssemblyAt(fileName) != null;

        /// <summary>
        /// Loads the .dll at a path as NETLOAD does, behind the same trusted folders and SECURELOAD: its commands, functions
        /// and entry point are there when the call returns. A file loaded already is given back as it is.
        /// </summary>
        /// <param name="fileName">The path.</param>
        /// <returns>Its assembly; null for an empty path.</returns>
        /// <exception cref="FileNotFoundException">Thrown where there is no such file.</exception>
        /// <exception cref="FileLoadException">Thrown where it is not loaded, with the reason.</exception>
        /// <exception cref="InvalidOperationException">Thrown outside a command of the app and a tool's loading.</exception>
        public static Assembly Load(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                return null;
            }

            CadPluginManager manager = MgdHost.Manager
                ?? throw new InvalidOperationException(
                    "A tool is loaded from a command of the app, or while the app loads a tool."
                );
            CadCodeRun run = CadCodeRun.Current;
            return run == null ? manager.LoadAssembly(fileName) : run.OnOwner(() => manager.LoadAssembly(fileName));
        }
    }
}
