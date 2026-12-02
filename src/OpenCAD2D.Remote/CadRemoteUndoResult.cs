namespace OpenCAD2D.Remote
{
    /// <summary>What an undo or a redo of the app did, as <see cref="CadRemoteDocument.Undo"/> and <see cref="CadRemoteDocument.Redo"/> answer.</summary>
    public sealed class CadRemoteUndoResult
    {
        internal CadRemoteUndoResult(bool done, string name)
        {
            Done = done;
            Name = name ?? string.Empty;
        }

        /// <summary>Gets whether at least one step was taken back or put forward again; false where the undo list had none to give.</summary>
        public bool Done { get; }

        /// <summary>
        /// Gets the names of the steps, as U and REDO write them: <c>REMOTE</c> for the one commit of a program, <c>LINE</c>,
        /// <c>GROUP LINE CIRCLE</c> for a group, several steps' names on one line, a space between them; empty where none was taken.
        /// </summary>
        public string Name { get; }
    }
}
