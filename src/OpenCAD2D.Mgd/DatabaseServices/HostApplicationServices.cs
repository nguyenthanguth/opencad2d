using System;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>What the program that runs a tool gives it, as AutoCAD's <c>HostApplicationServices</c>.</summary>
    public abstract class HostApplicationServices
    {
        /// <summary>Makes the services of a program, as AutoCAD's constructor; none is asked anything yet.</summary>
        protected HostApplicationServices() { }

        private static Database _working;

        /// <summary>
        /// Gets or sets the drawing new objects look names up in before they are appended: the active document's until another
        /// is set.
        /// </summary>
        public static Database WorkingDatabase
        {
            get
            {
                if (_working != null && !_working.IsDisposed)
                {
                    return _working;
                }

                CadDocument active = ActiveDocument?.Invoke();
                return active == null ? null : Database.Of(active);
            }
            set => _working = value;
        }

        // Set by the program that shows the drawings, and by a test.
        internal static Func<CadDocument> ActiveDocument { get; set; }

        // The command line of a document, whose running command's undo step a transaction's changes join.
        internal static Func<CadDocument, CadCommandSession> SessionOf { get; set; }
    }
}
