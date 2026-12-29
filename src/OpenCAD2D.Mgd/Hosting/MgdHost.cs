using OpenCAD2D.Plugins;

namespace OpenCAD2D.Hosting
{
    /// <summary>
    /// What the app calls once, before it loads its plugins, so that a plugin's <c>[CommandMethod]</c> methods are commands
    /// too. A tool never calls it.
    /// </summary>
    internal static class MgdHost
    {
        /// <summary>Teaches the plugin loader to read a tool's commands and its <see cref="Runtime.IExtensionApplication"/>.</summary>
        internal static void Register()
        {
            CadCommandReader.Add(new MgdCommandReader());
            CadCodeHost.DocumentClosed = DatabaseServices.Database.LetGo;
            CadCodeHost.DocumentClosing = ApplicationServices.Core.Application.DocumentManager.MayClose;
            CadCodeHost.Quitting = ApplicationServices.Core.Application.Quitting;
            CadCodeHost.PluginEnded = ApplicationServices.EventList.Forget;
        }
    }
}
