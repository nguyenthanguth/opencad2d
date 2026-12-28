using System;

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
