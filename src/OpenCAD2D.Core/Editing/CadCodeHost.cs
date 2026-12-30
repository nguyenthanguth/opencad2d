using System;
using System.Collections.Generic;
using System.Reflection;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What the app gives the commands written as plain code (<see cref="CadCodeRun"/>), one of each per thread: the window's
    /// message loop, which such a command waits in, and the session of the drawing shown, which code run by a window of its own
    /// (a button's click) asks. A test, the MCP server and Remote's test server give neither.
    /// </summary>
    internal static class CadCodeHost
    {
        /// <summary>Gets or sets the message loop of this thread; null where there is no window.</summary>
        [field: ThreadStatic]
        internal static ICadCodeLoop Loop { get; set; }

        /// <summary>Gets or sets what gives the session of the drawing shown; null where there is no window.</summary>
        [field: ThreadStatic]
        internal static Func<CadCommandSession> ActiveSession { get; set; }

        /// <summary>Gets or sets the session a command of this thread loads a plugin in; null where none does.</summary>
        [field: ThreadStatic]
        internal static CadCommandSession Loading { get; set; }

        /// <summary>
        /// Gets or sets what is told of a drawing the app has let go, so that a tool that still holds it writes nothing more.
        /// One for the process, set by the library of the tools.
        /// </summary>
        internal static Action<CadDocument> DocumentClosed { get; set; }

        /// <summary>
        /// Gets or sets what gives the drawings of the window, where the tools' library hears of their coming and going; null
        /// where there is no window.
        /// </summary>
        [field: ThreadStatic]
        internal static Func<CadDocuments> Documents { get; set; }

        /// <summary>Gets or sets the handle of the app's main window, which a tool's dialogs belong to; 0 where there is none.</summary>
        internal static IntPtr MainWindow { get; set; }

        /// <summary>Gets or sets what closes the app, as QUIT does, once what runs now has returned; null where there is no window.</summary>
        internal static Action Quit { get; set; }

        /// <summary>Gets or sets what gives the files opened last, the latest first; null where there is no window.</summary>
        internal static Func<IReadOnlyList<string>> RecentFiles { get; set; }

        /// <summary>
        /// Gets or sets what is asked before the user closes a drawing: false keeps it open. One for the process, set by the
        /// library of the tools.
        /// </summary>
        internal static Func<CadDocument, bool> DocumentClosing { get; set; }

        /// <summary>Gets or sets what is told as the app is about to end (true) or stays open after all (false).</summary>
        internal static Action<bool> Quitting { get; set; }

        /// <summary>
        /// Gets or sets what is told before (true) and after (false) a system variable of any drawing changes, with its name. A
        /// session watches its variables while this is set. Before a change it is also given the value the variable had, as
        /// AutoLISP's getvar gives it, where the variable is written already when it is told (SETVAR, a name typed, a command,
        /// a text); null where the variable still has its value.
        /// </summary>
        internal static Action<CadCommandSession, string, bool, object> VariableTold { get; set; }

        /// <summary>
        /// Gets or sets what gives the items the tools add to the right-click menu, for a drawing and the handles of what is
        /// selected in it, none for the menu of nothing selected. One for the process, set by the library of the tools.
        /// </summary>
        internal static Func<
            CadDocument,
            IReadOnlyList<string>,
            IReadOnlyList<CadToolMenuItem>
        > CanvasMenu { get; set; }

        /// <summary>Gets or sets what gives the panes and tray items of the tools, in their order. Set by the library of the tools.</summary>
        internal static Func<IReadOnlyList<CadStatusItem>> StatusItems { get; set; }

        /// <summary>Gets or sets what the window does once the tools' panes or tray items change; null where there is no window.</summary>
        internal static Action StatusChanged { get; set; }

        /// <summary>Gets or sets what shows a bubble above a tray item; false where it could not be shown. Null where there is no window.</summary>
        internal static Func<CadStatusBubble, bool> ShowBubble { get; set; }

        /// <summary>Gets or sets what closes the bubbles of a tray item's own object, or every bubble for null.</summary>
        internal static Action<object> CloseBubbles { get; set; }

        /// <summary>Gets or sets what gives the screen point of the status bar's top left corner.</summary>
        internal static Func<(int X, int Y)> StatusOrigin { get; set; }

        /// <summary>Gets or sets what is told of a double click in a drawing, with the point of model or paper space.</summary>
        internal static Action<CadDocument, GeoPoint2> DoubleClicked { get; set; }

        /// <summary>
        /// Gets or sets the ribbon the tools of the tools' library make, which the window draws; one for the process, set by
        /// that library; null without it.
        /// </summary>
        internal static Plugins.ICadToolRibbon ToolRibbon { get; set; }

        /// <summary>Gets or sets what loads and unloads the CUIX files of the window of this thread; null where there is none.</summary>
        [field: ThreadStatic]
        internal static ICadPartialMenus PartialMenus { get; set; }

        /// <summary>
        /// Gets or sets the window that shows the tools' sets of palettes; null where there is none.
        /// </summary>
        internal static ICadToolPaletteWindow Palettes { get; set; }

        /// <summary>
        /// Gets or sets what gives the tools' sets of palettes that were opened and not disposed of, open or closed: a window
        /// attached later shows the open ones. Set by the library of the tools.
        /// </summary>
        internal static Func<IReadOnlyList<CadToolPaletteSet>> PaletteSets { get; set; }

        /// <summary>The format that marks the data of a drag a tool started for the drawing.</summary>
        internal const string ToolDragFormat = "OpenCAD2D.ToolDrag";

        /// <summary>Gets or sets the drag a tool has started for the drawing; null while there is none.</summary>
        internal static ICadToolDrag Drag { get; set; }

        /// <summary>Gets or sets what is told of a plugin that ends, with its assemblies, so that nothing holds their handlers.</summary>
        internal static Action<IReadOnlyList<Assembly>> PluginEnded { get; set; }

        /// <summary>Gets or sets what is told on a command's own thread as it ends, so that what the tool made there goes in order.</summary>
        internal static Action ToolThreadEnding { get; set; }
    }

    /// <summary>The customization files of a window, as a tool's Application.LoadPartialMenu reaches them.</summary>
    internal interface ICadPartialMenus
    {
        /// <summary>Loads a CUIX as CUILOAD does, and says whether it is loaded now.</summary>
        /// <param name="file">The file's path or name.</param>
        bool Load(string file);

        /// <summary>Unloads a group as CUIUNLOAD does, by its file or its name, and says whether it was.</summary>
        /// <param name="nameOrFile">The group's name or its file.</param>
        bool Unload(string nameOrFile);
    }

    /// <summary>A message loop that can be run inside a call, as WPF's dispatcher runs a frame.</summary>
    internal interface ICadCodeLoop
    {
        /// <summary>Gets whether this thread may wait in the loop now: the loop's own thread, not shutting down.</summary>
        bool CanRun { get; }

        /// <summary>Runs an action on this thread once what the thread is doing now has returned.</summary>
        /// <param name="action">The action.</param>
        void Post(Action action);

        /// <summary>Makes a wait that is not yet running, so that an answer given before <see cref="ICadCodeWait.Wait"/> is kept.</summary>
        /// <returns>The wait.</returns>
        ICadCodeWait BeginWait();
    }

    /// <summary>One wait in the loop.</summary>
    internal interface ICadCodeWait
    {
        /// <summary>Runs the loop until <see cref="End"/> is called or the app shuts down; returns at once where it was called already.</summary>
        void Wait();

        /// <summary>Ends the wait.</summary>
        void End();
    }
}
