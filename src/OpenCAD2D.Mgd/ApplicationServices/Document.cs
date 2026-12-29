using System;
using OpenCAD2D.EditorInput;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>One drawing open in the app.</summary>
    public sealed partial class Document
    {
        internal Document(CadCommandSession session)
        {
            Session = session;
            Editor = new Editor(this);
        }

        internal CadCommandSession Session { get; }

        /// <summary>Gets the full path of the drawing's file, or the name of a drawing with none, as Drawing1.dwg.</summary>
        public string Name => Session.Document.FileName ?? "Drawing1.dwg";

        /// <summary>Gets the command line of the drawing: its questions and its messages.</summary>
        public Editor Editor { get; }

        /// <summary>Gets the drawing itself: its tables and entities.</summary>
        public DatabaseServices.Database Database => DatabaseServices.Database.Of(Session.Document);

        /// <summary>Gets the transactions of the drawing, the same stack as <see cref="Database"/>'s.</summary>
        public TransactionManager TransactionManager => (TransactionManager)Database.TransactionManager;

        /// <summary>
        /// Locks the drawing for a change made outside a command, until the value returned is disposed of. OpenCAD2D runs a
        /// tool on one thread at a time, so there is nothing to wait for.
        /// </summary>
        /// <returns>The lock.</returns>
        public DocumentLock LockDocument() => new DocumentLock();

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
            OnOwner(() =>
            {
                Session.QueueSentCommand(command, echoCommand);

                if (outside)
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
