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

                CadDocument active = ActiveDocument != null ? ActiveDocument() : Here()?.Document;
                return active == null ? null : Database.Of(active);
            }
            set => _working = value;
        }

        // Set by a test, or by a program that runs tools without the app; null where the running command says.
        internal static Func<CadDocument> ActiveDocument { get; set; }

        internal static Func<CadDocument, CadCommandSession> SessionOf { get; set; }

        // The command line a tool's code works in: the running command's, else that of a plugin being loaded or of the
        // drawing shown; on a thread the tool started, that of the code that runs.
        internal static CadCommandSession Here() =>
            CadCodeRun.Current?.Session
            ?? CadCodeHost.Loading
            ?? CadCodeHost.ActiveSession?.Invoke()
            ?? CadCodeRun.Running;

        // The command line of a document, whose running command's undo step a transaction's changes join.
        internal static CadCommandSession SessionFor(CadDocument document)
        {
            if (SessionOf != null)
            {
                return SessionOf(document);
            }

            CadCommandSession here = Here();
            return ReferenceEquals(here?.Document, document)
                ? here
                : CadCodeRun.RunningIn(document) ?? here?.Documents?.SessionFor(document);
        }
    }
}
