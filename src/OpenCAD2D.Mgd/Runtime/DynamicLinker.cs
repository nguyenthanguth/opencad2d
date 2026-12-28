using System;
using System.Collections.Specialized;

namespace OpenCAD2D.Runtime
{
    /// <summary>
    /// What answers about AutoCAD's native modules, as its <c>DynamicLinker</c>. OpenCAD2D loads none of them: no module is
    /// loaded, and loading or unloading one is refused as AutoCAD 2021 refuses one it does not find.
    /// </summary>
    public sealed class DynamicLinker : RXObject
    {
        internal DynamicLinker() { }

        /// <summary>Gets the language of the program: 1033, English.</summary>
        public int ProductLcid => 1033;

        /// <summary>Gives the loaded modules: none.</summary>
        /// <returns>An empty list.</returns>
        public StringCollection GetLoadedModules() => new StringCollection();

        /// <summary>Gets whether a module is loaded: none is.</summary>
        /// <param name="fileName">The module.</param>
        /// <returns>False.</returns>
        public bool IsModuleLoaded(string fileName) => false;

        /// <summary>Refuses: OpenCAD2D loads no native module. A .NET tool is loaded with NETLOAD.</summary>
        /// <param name="fileName">The module.</param>
        /// <param name="printIt">Not used.</param>
        /// <param name="asCmd">Not used.</param>
        public void LoadModule(string fileName, bool printIt, bool asCmd) => throw Refused(fileName);

        /// <summary>Refuses: OpenCAD2D loads no native application.</summary>
        /// <param name="appName">The application.</param>
        /// <param name="printIt">Not used.</param>
        /// <param name="asCmd">Not used.</param>
        public void LoadApp(string appName, bool printIt, bool asCmd) => throw Refused(appName);

        /// <summary>Refuses: no module is loaded.</summary>
        /// <param name="fileName">The module.</param>
        /// <param name="asCmd">Not used.</param>
        public void UnloadModule(string fileName, bool asCmd) => throw Refused(fileName);

        /// <summary>Refuses: no application is loaded.</summary>
        /// <param name="appName">The application.</param>
        /// <param name="asCmd">Not used.</param>
        public void UnloadApp(string appName, bool asCmd) => throw Refused(appName);

        private static InvalidOperationException Refused(string name) =>
            new InvalidOperationException("OpenCAD2D loads no ARX or DBX module: " + name);
    }
}
