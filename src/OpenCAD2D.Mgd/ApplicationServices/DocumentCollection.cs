using System.Runtime.CompilerServices;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>The drawings open in the app.</summary>
    public sealed class DocumentCollection : System.MarshalByRefObject
    {
        // One object for each drawing, so that a tool can compare them.
        private readonly ConditionalWeakTable<CadCommandSession, Document> _documents =
            new ConditionalWeakTable<CadCommandSession, Document>();

        internal DocumentCollection() { }

        /// <summary>
        /// Gets the drawing the running command works in; outside a command the drawing shown. Null where neither is.
        /// </summary>
        public Document MdiActiveDocument
        {
            get
            {
                CadCommandSession session = CadCodeRun.Current?.Session
                    ?? CadCodeHost.Loading
                    ?? CadCodeHost.ActiveSession?.Invoke()
                    // A thread the tool started: given the drawing, so that using it says what is wrong.
                    ?? CadCodeRun.Running;
                return session == null ? null : _documents.GetValue(session, s => new Document(s));
            }
        }
    }
}
