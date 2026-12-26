namespace OpenCAD2D.Remote
{
    /// <summary>
    /// The undo list of the drawing as calls: steps taken back, put forward again and grouped as U, REDO and UNDO BEgin and End do,
    /// with nothing written on the command line of the app and nothing added to its history. Each needs the feature of its name
    /// (<c>undo</c>, <c>redo</c>, <c>undoGroup</c>) in <see cref="CadApplication.Features"/>; an older app refuses the request.
    /// </summary>
    public sealed partial class CadRemoteDocument
    {
        /// <summary>
        /// Takes back steps of the drawing, as U does: after a commit that added a line, <c>Undo()</c> takes the line away and answers
        /// <c>Done</c> with the name <c>REMOTE</c>. A group closed by <see cref="EndUndoGroup"/> counts as one step. The command line
        /// of the app is not touched, and the objects its user has selected stay selected.
        /// </summary>
        /// <param name="count">The steps to take back, from 1 to 1 000.</param>
        /// <returns>Whether a step was taken back (false where the list had none, as U says "Everything has been undone"), and the names of the steps.</returns>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, the count is not from 1 to 1 000, a command of the user is running in the app ("The app is busy with a command of the user: LINE ..."), or the app does not do the request.</exception>
        public CadRemoteUndoResult Undo(int count = 1)
        {
            ClearAppHas();
            JsonObject answer = Ask(RemoteOps.Undo, r => r.Set("count", (long)count));
            return new CadRemoteUndoResult(answer.GetBool("done"), answer.GetString("name"));
        }

        /// <summary>
        /// Puts forward again what the last undo took back, as REDO does, with nothing written on the command line. After
        /// <see cref="Undo"/> took a line away, <c>Redo()</c> brings it back and answers <c>Done</c>; after <c>Undo(3)</c> it
        /// puts all three steps back, and <c>Name</c> names each. A second <c>Redo()</c> answers that nothing was done.
        /// </summary>
        /// <returns>Whether a step was put forward again, and its name.</returns>
        /// <exception cref="CadRemoteException">Thrown as <see cref="Undo"/> is.</exception>
        public CadRemoteUndoResult Redo()
        {
            ClearAppHas();
            JsonObject answer = Ask(RemoteOps.Redo);
            return new CadRemoteUndoResult(answer.GetBool("done"), answer.GetString("name"));
        }

        /// <summary>
        /// Begins a group of undo steps, as UNDO BEgin does: the commits made from here to <see cref="EndUndoGroup"/> are taken back
        /// by one <see cref="Undo"/> and put forward again by one <see cref="Redo"/>. Nothing is written on the command line. A group
        /// that is open is closed first, as AutoCAD does.
        /// </summary>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, a command of the user is running in the app (the group would take the command's step into it), or the app does not do the request.</exception>
        public void BeginUndoGroup() => Ask(RemoteOps.UndoGroup, r => r.Set("action", "begin"));

        /// <summary>
        /// Ends the group <see cref="BeginUndoGroup"/> began, as UNDO End does; nothing happens where none is open. It is never
        /// refused for a command of the user that runs, so that a group a program opened is always closed.
        /// </summary>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed or the app does not do the request.</exception>
        public void EndUndoGroup() => Ask(RemoteOps.UndoGroup, r => r.Set("action", "end"));

        /// <summary>
        /// Ends the group <see cref="BeginUndoGroup"/> began and takes back the steps it made, forgetting them (nothing is left to
        /// <see cref="Redo"/>): for a program whose work in the group failed part way. A group that made no step takes back nothing
        /// of what came before it. Needs the feature <c>undoGroupCancel</c>; an app of an older version has the group ended and the steps
        /// kept, as <see cref="EndUndoGroup"/> does. It is never refused for a command of the user that runs, which then has no step
        /// taken back.
        /// </summary>
        /// <returns>Whether steps were taken back.</returns>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed.</exception>
        internal bool CancelUndoGroup()
        {
            if (!AppAnnounces("undoGroupCancel"))
            {
                EndUndoGroup();
                return false;
            }

            ClearAppHas();
            return Ask(RemoteOps.UndoGroup, r => r.Set("action", "cancel")).GetBool("taken");
        }

        /// <summary>Begins a dry-run scope on the drawing in the app, refusing every save, export, and plot to a file until <see cref="EndDryRun"/> is called.</summary>
        internal void BeginDryRun() => Ask(RemoteOps.DryRun, r => r.Set("action", "begin"));

        /// <summary>Ends the dry-run scope begun by <see cref="BeginDryRun"/>.</summary>
        internal void EndDryRun() => Ask(RemoteOps.DryRun, r => r.Set("action", "end"));
    }
}
