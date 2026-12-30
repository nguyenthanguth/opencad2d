using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using GeometryHelper;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Hosting
{
    /// <summary>
    /// What the app calls once, before it loads its plugins, so that a plugin's <c>[CommandMethod]</c> methods are commands
    /// too. A tool never calls it.
    /// </summary>
    internal static class MgdHost
    {
        private static bool _hearing;

        /// <summary>Teaches the plugin loader to read a tool's commands and its <see cref="Runtime.IExtensionApplication"/>.</summary>
        internal static void Register()
        {
            CadCommandReader.Add(new MgdCommandReader());
            CadCodeHost.DocumentClosed = DatabaseServices.Database.LetGo;
            CadCodeHost.DocumentClosing = ApplicationServices.Core.Application.DocumentManager.MayClose;
            CadCodeHost.Quitting = ApplicationServices.Core.Application.Quitting;
            // A WPF window left on a thread that ends takes the process down when it is collected or told anything.
            CadCodeHost.ToolThreadEnding = () =>
                System.Windows.Threading.Dispatcher.FromThread(System.Threading.Thread.CurrentThread)?.InvokeShutdown();
            CadCodeHost.ToolRibbon = ToolRibbon.Instance;
            CadCodeHost.PaletteSets = Windows.PaletteSets.Models;
            CadCodeHost.PluginEnded = assemblies =>
            {
                // Before the handlers are let go: a palette set is saved and destroyed as its tool ends.
                Windows.PaletteSets.Forget(assemblies);
                ApplicationServices.EventList.Forget(assemblies);
                ToolRibbon.Instance.Forget(assemblies);
                Runtime.Overrule.Forget(assemblies);
                GraphicsInterface.TransientManager.Forget(assemblies);
                Windows.ToolMenus.Forget(assemblies);
                Windows.ToolStatus.Bar.Forget(assemblies);
            };
            CadCodeHost.CanvasMenu = Windows.ToolMenus.Items;
            CadCodeHost.StatusItems = Windows.ToolStatus.Bar.Shown;
            CadCodeHost.DoubleClicked = ApplicationServices.Core.Application.DoubleClicked;
            CadPlotListening.Listener = PlottingServices.AppPlots.Instance;

            if (!_hearing)
            {
                _hearing = true;
                AppDomain.CurrentDomain.AssemblyLoad += (s, e) => Loaded(e.LoadedAssembly);
            }
        }

        /// <summary>The manager of the window a tool's code runs in, or whose load runs on this thread; null where neither does.</summary>
        internal static CadPluginManager Manager =>
            CadPluginManager.Loading ?? CadCodeRun.Current?.Session.Registry.Manager;

        // A tool's own Assembly.LoadFrom: the commands and functions of what it loaded are there when the call returns, as in
        // AutoCAD 2021. A plugin's own files are loaded into its context, so only what code loads itself comes to the default.
        private static void Loaded(Assembly assembly)
        {
            try
            {
                CadPluginManager manager = Manager;

                if (
                    manager == null
                    || assembly.IsDynamic
                    || AssemblyLoadContext.GetLoadContext(assembly) != AssemblyLoadContext.Default
                    || !assembly.GetReferencedAssemblies().Any(r => r.Name == "OpenCAD2D.Mgd")
                )
                {
                    return;
                }

                CadCodeRun run = CadCodeRun.Current;

                if (run == null)
                {
                    manager.Adopt(assembly);
                    return;
                }

                run.OnOwner(() =>
                {
                    manager.Adopt(assembly);
                    return true;
                });
            }
            catch (System.Exception exception)
            {
                GeometryHelperLog.Warn("MgdHost: " + assembly.FullName + " was not read as a tool.", exception);
            }
        }
    }
}
