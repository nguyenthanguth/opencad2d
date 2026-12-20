using System;

namespace OpenCAD2D
{
    /// <summary>Where a session finds the user's <c>acad.pgp</c> and how it tells the other drawings of a window that it was read again.</summary>
    public sealed partial class CadCommandSession
    {
        /// <summary>
        /// Gets or sets where the window keeps the user's acad.pgp, asked for each time the file is read: the file the window writes, read
        /// after the first acad.pgp of <see cref="CadDocument.SupportFolders"/>. A session of no window (a script, the MCP server) has none.
        /// </summary>
        internal Func<string> UserPgpPathSource { get; set; }

        /// <summary>Raised after REINIT, or RE-INIT with bit 16, read acad.pgp into this session, so that a window reads it into its other drawings too.</summary>
        internal event EventHandler PgpReloaded;

        /// <summary>Tells the window that acad.pgp was read again into this session.</summary>
        internal void RaisePgpReloaded() => PgpReloaded?.Invoke(this, EventArgs.Empty);
    }
}
