namespace OpenCAD2D
{
    /// <summary>
    /// What a host tells the server about the dialogs of the app: whether one that is modal to the whole app is up, as a DCL
    /// dialog is while a routine waits in <c>start_dialog</c>. A server whose host has it refuses a new request while one is
    /// up, "busy", rather than let the work open a window over the dialog. Read on the dispatcher's thread.
    /// </summary>
    internal interface ICadRemoteDialogs
    {
        /// <summary>Gets whether a dialog modal to the whole app is up.</summary>
        bool IsDialogUp { get; }
    }
}
