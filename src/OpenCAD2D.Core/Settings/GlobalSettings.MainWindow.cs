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
