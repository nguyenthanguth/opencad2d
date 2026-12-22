using System;
using System.IO;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    public sealed partial class GlobalSettings
    {
        /// <summary>
        /// Gets or sets where the main window stood when the app was last closed, which the app puts it back to: null, the
        /// default, for an app never closed (or a file saved before this was kept), when the window opens at its own size in
        /// the middle of the screen. The window saves it as it closes.
        /// </summary>
        internal CadWindowPlacement MainWindow { get; set; }

        /// <summary>
        /// Gets or sets where the System Variables window stood when it was last closed, which it opens at again, kept as the main
        /// window's is: null, the default, for a window never closed, which opens in the middle of the main window.
        /// </summary>
        internal CadWindowPlacement SystemVariablesWindow { get; set; }

        /// <summary>
        /// Gets or sets where the DesignCenter palette stood when it was last closed, which it opens at again, kept as the main
        /// window's is: null, the default, for a palette never closed, which opens in the middle of the main window.
        /// </summary>
        internal CadWindowPlacement DesignCenterWindow { get; set; }

        /// <summary>Gets or sets where the External References palette stood when it was last closed, as <see cref="DesignCenterWindow"/>.</summary>
        internal CadWindowPlacement ExternalReferencesWindow { get; set; }

        /// <summary>Gets or sets where the QuickCalc palette stood when it was last closed, as <see cref="DesignCenterWindow"/>.</summary>
        internal CadWindowPlacement QuickCalcWindow { get; set; }

        /// <summary>Gets or sets where the Sheet Set Manager palette stood when it was last closed, as <see cref="DesignCenterWindow"/>.</summary>
        internal CadWindowPlacement SheetSetWindow { get; set; }

        /// <summary>Gets or sets where the Blocks palette stood when it was last closed, as <see cref="DesignCenterWindow"/>.</summary>
        internal CadWindowPlacement BlocksPaletteWindow { get; set; }

        /// <summary>
        /// Reads only the main window's placement from a settings file, and writes nothing and keeps no copy of a file
        /// that does not read, which <see cref="Load"/> does: for the start-up window, which looks where the main window will open
        /// before the app's log is set up and before <see cref="Load"/> reads the file for real.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <returns>The placement; null where the file is missing, does not read, or keeps none that is valid.</returns>
        internal static CadWindowPlacement PeekMainWindow(string path) => PeekMainWindow(path, null);

        internal static CadWindowPlacement PeekMainWindow(string path, Action onRetry)
        {
            string target = string.IsNullOrEmpty(path) ? null : CadSettingsFile.LongIfNeeded(path);

            if (target == null || !File.Exists(target))
            {
                return null;
            }

            JsonObject root;

            try
            {
                byte[] bytes = CadSettingsFile.ReadWithRetry(() => File.ReadAllBytes(target), onRetry);
                root = ParseJsonObject(bytes);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is FormatException
                    || exception is ArgumentException
                    || exception is InvalidOperationException
                )
            {
                return null;
            }

            var settings = new GlobalSettings();
            new Reader(root, path, settings).ReadMainWindow();
            return settings.MainWindow;
        }

        /// <summary>Writes the groups of the placement of the main window, the System Variables window, the Layer manager and the palettes; nothing where none is kept.</summary>
        private void WriteMainWindow(JsonText w)
        {
            WritePlacement(w, "mainWindow", MainWindow);
            WritePlacement(w, "systemVariablesWindow", SystemVariablesWindow);
            WritePlacement(w, "layerManagerBounds", LayerManagerBounds);
            WritePlacement(w, "designCenterWindow", DesignCenterWindow);
            WritePlacement(w, "externalReferencesWindow", ExternalReferencesWindow);
            WritePlacement(w, "quickCalcWindow", QuickCalcWindow);
            WritePlacement(w, "sheetSetWindow", SheetSetWindow);
            WritePlacement(w, "blocksPaletteWindow", BlocksPaletteWindow);
            WritePlacement(w, "propertiesPaletteWindow", PropertiesPaletteWindow);
            WritePlacement(w, "toolPalettesWindow", ToolPalettesWindow);
        }

        private static void WritePlacement(JsonText w, string group, CadWindowPlacement placement)
        {
            if (placement == null)
            {
                return;
            }

            w.Open(group);
            w.Value("left", placement.Left);
            w.Value("top", placement.Top);
            w.Value("width", placement.Width);
            w.Value("height", placement.Height);
            w.Value("maximized", placement.IsMaximized);
            w.Value("dpiScale", placement.DpiScale);
            w.Close();
        }
    }
}
