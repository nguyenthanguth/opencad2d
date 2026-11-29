using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;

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
        /// Reads only the main window's placement from a settings file, and writes nothing and keeps no copy of a file
        /// that does not read, which <see cref="Load"/> does: for the start-up window, which looks where the main window will open
        /// before the app's log is set up and before <see cref="Load"/> reads the file for real.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <returns>The placement; null where the file is missing, does not read, or keeps none that is valid.</returns>
        internal static CadWindowPlacement PeekMainWindow(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            XElement root;

            try
            {
                byte[] bytes = File.ReadAllBytes(path);

                if (!CadSettingsFile.IsWhole(bytes))
                {
                    return null;
                }

                using (
                    XmlDictionaryReader reader = JsonReaderWriterFactory.CreateJsonReader(
                        bytes,
                        XmlDictionaryReaderQuotas.Max
                    )
                )
                {
                    root = XElement.Load(reader);
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is XmlException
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

        /// <summary>Writes the group of the main window's placement; nothing where none is kept.</summary>
        private void WriteMainWindow(JsonText w)
        {
            if (MainWindow == null)
            {
                return;
            }

            w.Open("mainWindow");
            w.Value("left", MainWindow.Left);
            w.Value("top", MainWindow.Top);
            w.Value("width", MainWindow.Width);
            w.Value("height", MainWindow.Height);
            w.Value("maximized", MainWindow.IsMaximized);
            w.Value("dpiScale", MainWindow.DpiScale);
            w.Close();
        }
    }
}
