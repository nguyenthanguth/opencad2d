using System;
using System.Collections.Generic;
using System.Reflection;

namespace OpenCAD2D.Plugins
{
    /// <summary>
    /// Loads the assemblies of a plugin for <see cref="CadPluginManager"/>, and unloads them, as the runtime allows: on .NET 8
    /// each plugin into a collectible load context of its own, which unloading frees; on .NET Framework into the one
    /// AppDomain, from which nothing is ever unloaded. The presenter's controls give the loader of the runtime they run on
    /// (<c>OpenCAD2D.Wpf.Plugins.CadPluginAssemblyLoader</c>); this library, built for netstandard2.0, has
    /// no load contexts to give one of its own.
    /// </summary>
    public abstract class CadPluginLoader
    {
        /// <summary>Gets whether <see cref="Unload"/> frees a plugin's code, so that a new build of it can be loaded while the presenter runs.</summary>
        public abstract bool CanUnload { get; }

        /// <summary>
        /// Loads a plugin's assemblies from the copies of its files the manager made (its shadow copy). An assembly the
        /// presenter has itself, as OpenCAD2D, is not loaded a second time: the plugin is given the
        /// presenter's.
        /// </summary>
        /// <param name="name">The plugin's name, which names its load context.</param>
        /// <param name="files">The full paths of the .dll files to load, in ordinal order, all in one folder of copies.</param>
        /// <param name="probeFolder">The folder a dependency missing beside the copies is copied from when it is asked for:
        /// the folder of a bare .dll; null where the copies hold all of the plugin's files.</param>
        /// <returns>The assemblies loaded, in the order of the files; those the presenter has itself left out.</returns>
        public abstract IReadOnlyList<Assembly> Load(string name, IReadOnlyList<string> files, string probeFolder);

        /// <summary>Unloads the assemblies <see cref="Load"/> gave, where <see cref="CanUnload"/> says it can; does nothing where it cannot.</summary>
        /// <param name="assemblies">The assemblies.</param>
        public abstract void Unload(IReadOnlyList<Assembly> assemblies);

        /// <summary>Gets whether <see cref="Compile"/> builds plugins given as C# source: true in the app on .NET 8, false here and on .NET Framework.</summary>
        public virtual bool CanCompile => false;

        /// <summary>
        /// Compiles a plugin given as a folder with a .csproj into an assembly and its PDB, or takes them from the cache where
        /// the project and its sources are unchanged since they were last compiled. This loader cannot
        /// (<see cref="CanCompile"/> is false).
        /// </summary>
        /// <param name="name">The plugin's name, which names its folder in the cache.</param>
        /// <param name="projectPath">The full path of the plugin's .csproj; its folder holds the sources.</param>
        /// <returns>The assembly built, or the errors that kept it from being built.</returns>
        /// <exception cref="NotSupportedException">Always: this loader compiles nothing.</exception>
        public virtual CadPluginBuild Compile(string name, string projectPath)
        {
            throw new NotSupportedException(CadTexts.Get("cmd.plugin-loader.c-source-plugins-need-the-net"));
        }

        /// <summary>
        /// Gets or sets how <see cref="Compile"/> goes on where the plugin's packages are not on this computer: the manager sets
        /// it for the one load in hand and puts it back to <see cref="CadDownloadMode.Ask"/>. A loader that never downloads
        /// packages has nothing to do with it.
        /// </summary>
        internal CadDownloadMode Download { get; set; }

        // The file of a plugin's folder that runs in the place of one of its .dll files, which the trusted folders are asked
        // about too; null where the file itself runs.
        internal virtual string RunsInstead(string file) => null;
    }

    /// <summary>What a compile does where the packages of a plugin are not on this computer yet.</summary>
    internal enum CadDownloadMode
    {
        /// <summary>The loader's own question (a dialog), and no download where there is none.</summary>
        Ask,

        /// <summary>Stops with a <see cref="CadPluginDownloadPending"/> that lists the packages, so that the command line can ask; nothing is downloaded.</summary>
        Defer,

        /// <summary>Downloads them: the question was answered Yes.</summary>
        Yes,
    }

    /// <summary>
    /// Thrown by <see cref="CadPluginLoader.Compile"/> in <see cref="CadDownloadMode.Defer"/> where packages are to be
    /// downloaded: the lines the command line writes before it asks, <c>Stairs needs these packages from nuget.org:</c> and a
    /// line a package.
    /// </summary>
    internal sealed class CadPluginDownloadPending : Exception
    {
        /// <summary>Makes the exception.</summary>
        /// <param name="lines">The lines to write before the question.</param>
        internal CadPluginDownloadPending(IReadOnlyList<string> lines)
            : base(CadTexts.Get("cmd.plugin-loader.the-packages-are-to-be-downloaded"))
        {
            Lines = lines;
        }

        /// <summary>Gets the lines to write before the question.</summary>
        internal IReadOnlyList<string> Lines { get; }
    }
}
