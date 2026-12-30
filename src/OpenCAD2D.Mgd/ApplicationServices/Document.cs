using System;
using System.Collections;
using System.Collections.Generic;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>One drawing open in the app.</summary>
    public sealed partial class Document : DisposableWrapper
    {
        // The locks a tool holds, the last one innermost.
        private readonly List<DocumentLock> _locks = new List<DocumentLock>();

        private Hashtable _userData;

        internal Document(CadCommandSession session)
            : base(false)
        {
            Session = session;
            Editor = new Editor(this);
        }

        internal CadCommandSession Session { get; }

        /// <summary>
        /// Gets the full path of the drawing's file, or the name of a drawing with none, as Drawing1.dwg.
        /// </summary>
        public string Name => Session.Document.FileName ?? "Drawing1.dwg";

        /// <summary>Gets the command line of the drawing: its questions and its messages.</summary>
        public Editor Editor { get; }

        /// <summary>Gets the drawing itself: its tables and entities.</summary>
        public DatabaseServices.Database Database => DatabaseServices.Database.Of(Session.Document);

        /// <summary>Gets the transactions of the drawing, the same stack as <see cref="Database"/>'s.</summary>
        public TransactionManager TransactionManager => (TransactionManager)Database.TransactionManager;

        /// <summary>Gets the drawing itself, as <see cref="Database"/>.</summary>
        /// <returns>The database.</returns>
        public DatabaseServices.Database TryGetDatabase() => Database;

        /// <summary>Gets what tools keep with the drawing while it is open, each under a key of its own.</summary>
        public Hashtable UserData => _userData ?? (_userData = new Hashtable());

        /// <summary>Gets whether the drawing has a file of its own.</summary>
        public bool IsNamedDrawing => Session.Document.HasFile;

        /// <summary>Gets whether the drawing is open read-only.</summary>
        public bool IsReadOnly => Session.Document.IsReadOnly;

        /// <summary>Gets whether the drawing is the one shown.</summary>
        public bool IsActive => ReferenceEquals(Session.Documents?.Active, Session.Document);

        /// <summary>Gets the name of the command running in the drawing; empty where none does.</summary>
        public string CommandInProgress => _starting > 0 ? string.Empty : Session.Current?.Name ?? string.Empty;

        /// <summary>Gets the drawing's window: its title is the drawing's name.</summary>
        public Windows.Window Window => new Windows.DrawingWindow(this);

        /// <summary>
        /// Locks the drawing for a change made outside a command, until the value returned is disposed of. OpenCAD2D runs a
        /// tool on one thread at a time, so there is nothing to wait for.
        /// </summary>
        /// <returns>The lock.</returns>
        public DocumentLock LockDocument() => Lock(DocumentLockMode.Write);

        /// <summary>Locks the drawing in a mode, as <see cref="LockDocument()"/> does.</summary>
        /// <param name="lockMode">The mode <see cref="LockMode()"/> then says.</param>
        /// <param name="globalCommandName">The command's name; not used.</param>
        /// <param name="localCommandName">The command's local name; not used.</param>
        /// <param name="promptIfFails">Not used: a lock never fails.</param>
        /// <returns>The lock.</returns>
        public DocumentLock LockDocument(
            DocumentLockMode lockMode,
            string globalCommandName,
            string localCommandName,
            bool promptIfFails
        ) => Lock(lockMode);

        /// <summary>Gets how the drawing is locked: by the innermost lock, else by the command running, else not.</summary>
        /// <returns>The mode.</returns>
        public DocumentLockMode LockMode() => LockMode(true);

        /// <summary>Gets how the drawing is locked, with or without what the tool and its command hold.</summary>
        /// <param name="bIncludeMyLocks">False leaves out the tool's: nothing else locks a drawing.</param>
        /// <returns>The mode.</returns>
        public DocumentLockMode LockMode(bool bIncludeMyLocks) =>
            !bIncludeMyLocks ? DocumentLockMode.NotLocked
            : _locks.Count > 0 ? _locks[_locks.Count - 1].Mode
            : Session.IsRunning
                ? CadCodeRun.Current?.Session == Session && ToolRun.Current?.Lock is DocumentLockMode mode ? mode
                    : DocumentLockMode.Write
            : DocumentLockMode.NotLocked;

        private DocumentLock Lock(DocumentLockMode mode)
        {
            var held = new DocumentLock(_locks, mode);
            _locks.Add(held);
            return held;
        }

        /// <summary>
        /// Sends a text to be typed at the command line: a space and the end of a line are each Enter, "\x03" cancels; a
        /// text that does not end with Enter is ended by its end. Sent by a command's code it answers the questions that
        /// code asks next, and what is left is typed once the command has ended; sent by a window of the tool while no
        /// command's code runs, it is typed as soon as the window's handler returns.
        /// </summary>
        /// <param name="command">The text.</param>
        /// <param name="activate">Whether the drawing is brought to the front; a tool's drawing is.</param>
        /// <param name="wrapUpInactiveDoc">Whether an inactive drawing's command is finished first; not used.</param>
        /// <param name="echoCommand">Whether the answers are written on the command line; the prompts are either way.</param>
        /// <exception cref="Runtime.Exception">Thrown with eInvalidInput for no text.</exception>
        public void SendStringToExecute(string command, bool activate, bool wrapUpInactiveDoc, bool echoCommand)
        {
            if (string.IsNullOrEmpty(command))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            // Asked before the call crosses to the drawing's thread, where no code of the command runs.
            bool outside = CadCodeRun.Current == null;

            // Sent by a button of a tool's palette, the command is answered in the drawing.
            CadCodeHost.Palettes?.GiveKeyboardBack(false);
            OnOwner(() =>
            {
                Session.QueueSentCommand(command, echoCommand);

                // From a handler of an object's event while a command makes the edit, the text waits for the command to
                // end: typed now it would be typed into the command that is finishing.
                if (outside && !(Session.Current != null && Database.IsTellingObjects))
                {
                    ICadCodeLoop loop = CadCodeHost.Loop;

                    if (loop != null && loop.CanRun)
                    {
                        loop.Post(Session.TypeSentNow);
                    }
                    else
                    {
                        Session.TypeSentNow();
                    }
                }
            });
        }

        // What changes the drawing or the command line is done on the thread of the drawing (CadCodeRun.OnOwner).
        internal T OnOwner<T>(Func<T> work)
        {
            CadCodeRun run = CadCodeRun.Current;

            if (run != null)
            {
                return run.OnOwner(work);
            }

            VerifyThread();
            return work();
        }

        // A thread the tool started would change the drawing and the window under their owner: it is told so. Allowed are
        // the window's thread, the thread that runs or last ran a command of the drawing, and a plugin being loaded.
        internal void VerifyThread()
        {
            if (
                CadCodeRun.Current == null
                && CadCodeHost.Loop == null
                && CadCodeHost.Loading == null
                && !Session.IsOwnerThread
            )
            {
                throw new InvalidOperationException(
                    "The editor is used on the thread the command runs on; this call comes from another thread of the tool."
                );
            }
        }

        internal void OnOwner(Action work) =>
            OnOwner(() =>
            {
                work();
                return true;
            });
    }
}
