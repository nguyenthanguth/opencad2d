using System;
using System.Collections;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Exception = System.Exception;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>The drawings open in the app.</summary>
    public sealed partial class DocumentCollection : MarshalByRefObject, ICollection
    {
        // One object for each drawing, so that a tool can compare them.
        private readonly ConditionalWeakTable<CadCommandSession, Document> _documents =
            new ConditionalWeakTable<CadCommandSession, Document>();

        // How many calls of ExecuteInApplicationContext run one inside another.
        private int _inApplication;

        internal DocumentCollection() { }

        internal Document Of(CadCommandSession session) => _documents.GetValue(session, s => new Document(s));

        // The drawings of the window; without a window, the drawing of the session that asks alone.
        private static CadDocuments Source =>
            CadCodeHost.Documents?.Invoke() ?? HostApplicationServices.Here()?.Documents;

        private Document Of(CadDocuments documents, CadDocument document)
        {
            if (document == null)
            {
                return null;
            }

            CadCommandSession session = documents.SessionFor(document) ?? HostApplicationServices.SessionFor(document);
            return session == null ? null : Of(session);
        }

        // Asked by the window before the user closes a drawing; a drawing no tool has looked at has no handlers.
        internal bool MayClose(CadDocument document)
        {
            CadCommandSession session = Source?.SessionFor(document);
            return session == null || !_documents.TryGetValue(session, out Document known) || known.MayClose();
        }

        /// <summary>
        /// Gets the drawing the running command works in; outside a command the drawing shown. Null where neither is. Set, it
        /// shows another drawing, as a click on its tab does.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when set to null.</exception>
        /// <exception cref="Runtime.Exception">Thrown when set with no window or while a command runs in the drawing shown.</exception>
        public Document MdiActiveDocument
        {
            get
            {
                // A thread the tool started is given the drawing too, so that using it says what is wrong.
                CadCommandSession session = HostApplicationServices.Here();
                return session == null ? null : Of(session);
            }
            set => Show(value);
        }

        /// <summary>Gets or sets the drawing, as <see cref="MdiActiveDocument"/>.</summary>
        public Document CurrentDocument
        {
            get => MdiActiveDocument;
            set => Show(value);
        }

        private void Show(Document document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            CadDocuments documents = Source;

            if (documents == null)
            {
                throw new Runtime.Exception(ErrorStatus.NoDocument);
            }

            if (ReferenceEquals(documents.Active, document.Session.Document))
            {
                return;
            }

            Refusable(() =>
            {
                documents.Active = document.Session.Document;
                return true;
            });
        }

        // What the window refuses (no window, a command running, a drawing not open) is eInvalidInput with its words.
        private static T Refusable<T>(Func<T> call)
        {
            try
            {
                return call();
            }
            catch (InvalidOperationException refused)
            {
                throw new Runtime.Exception(ErrorStatus.InvalidInput, refused.Message);
            }
            catch (ArgumentException refused)
            {
                throw new Runtime.Exception(ErrorStatus.InvalidInput, refused.Message);
            }
        }

        /// <summary>Gets how many drawings are open.</summary>
        public int Count => Source?.Count ?? 0;

        // As AutoCAD's: nothing locks the walk.
        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Starts a new drawing, from outside a command.</summary>
        /// <param name="templateFileName">The template; empty for the app's own.</param>
        public void AppContextNewDocument(string templateFileName) => this.Add(templateFileName);

        /// <summary>Opens a drawing, from outside a command.</summary>
        /// <param name="fileName">The file.</param>
        public void AppContextOpenDocument(string fileName) => this.Open(fileName);

        /// <summary>Walks the drawings open, in the order of their names.</summary>
        /// <returns>The walker of <see cref="Document"/>.</returns>
        public IEnumerator GetEnumerator()
        {
            CadDocuments documents = Source;
            return (
                documents == null ? Array.Empty<Document>() : documents.Select(d => Of(documents, d)).ToArray()
            ).GetEnumerator();
        }

        /// <summary>Puts the drawings open into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where the first goes.</param>
        public void CopyTo(Document[] array, int index) => ((ICollection)this).CopyTo(array, index);

        void ICollection.CopyTo(Array array, int index)
        {
            if (array == null)
            {
                throw new ArgumentNullException(nameof(array));
            }

            Document[] all = this.Cast<Document>().ToArray();

            if (index < 0 || index > array.Length - all.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            Array.Copy(all, 0, array, index, all.Length);
        }

        /// <summary>Gets the drawing a database belongs to; null for a database read in the background.</summary>
        /// <param name="db">The database.</param>
        /// <returns>The drawing, or null.</returns>
        public Document GetDocument(DatabaseServices.Database db)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            CadDocuments documents = Source;
            CadDocument document = documents?.FirstOrDefault(d => ReferenceEquals(DatabaseServices.Database.Of(d), db));
            return document == null ? null : Of(documents, document);
        }

        /// <summary>Gets whether the code runs outside a command: at a click in a window of the tool, or in <see cref="ExecuteInApplicationContext"/>.</summary>
        public bool IsApplicationContext =>
            CadCodeRun.Current == null || _inApplication > 0 || DatabaseServices.ToolRun.Current?.IsSession == true;

        /// <summary>Runs code outside a command, at once, as AutoCAD 2021 does.</summary>
        /// <param name="callback">The code.</param>
        /// <param name="data">What it is given.</param>
        public void ExecuteInApplicationContext(ExecuteInApplicationContextCallback callback, object data)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            _inApplication++;

            try
            {
                callback(data);
            }
            finally
            {
                _inApplication--;
            }
        }

        /// <summary>
        /// Runs code as a command of the drawing shown, from outside one: from a button of the tool's own window. What it
        /// changes is one step of undo, and it may ask questions.
        /// </summary>
        /// <param name="callback">The code.</param>
        /// <param name="data">What it is given.</param>
        /// <returns>What is awaited.</returns>
        /// <exception cref="Runtime.Exception">
        /// Thrown eInvalidContext inside a command or a handler of its events or of AutoLISP's, eNoDocument with no drawing open.
        /// </exception>
        public ExecutionResult ExecuteInCommandContextAsync(Func<object, Task> callback, object data)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            CadCommandSession session = HostApplicationServices.Here()
                ?? throw new Runtime.Exception(ErrorStatus.NoDocument);

            if (CadCodeRun.Current != null || session.IsRunning || session.IsLispWaiting || Of(session).IsTelling)
            {
                throw new Runtime.Exception(
                    ErrorStatus.InvalidContext,
                    "A command is running: run this from outside one."
                );
            }

            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var command = new CadCommand("EXECUTEINCOMMANDCONTEXT", context =>
                CadCodeRun.Body(context, () => ToolRun.Run(() => Start(session, callback, data, done)))
            )
            {
                AsksForCode = true,
            };
            session.Start(command);
            return new ExecutionResult(done.Task);
        }

        // What the code throws is kept for who awaits, and said: most who call do not.
        private static void Say(CadCommandSession session, Exception exception) =>
            session.WriteCode("\n; error: " + exception.Message + "\n");

        private static void Start(
            CadCommandSession session,
            Func<object, Task> callback,
            object data,
            TaskCompletionSource<bool> done
        )
        {
            Task task;

            try
            {
                task = callback(data) ?? Task.CompletedTask;
            }
            catch (Exception exception)
            {
                Say(session, exception);
                done.SetException(exception);
                return;
            }

            // A method that awaits goes on after this returns; where the window's loop is there, the command waits for it.
            ICadCodeLoop loop = CadCodeHost.Loop;

            if (!task.IsCompleted && loop != null && loop.CanRun)
            {
                ICadCodeWait wait = loop.BeginWait();
                task.ContinueWith(_ => loop.Post(wait.End), TaskScheduler.Default);
                wait.Wait();
            }

            if (task.IsFaulted)
            {
                Say(session, task.Exception.InnerException);
            }

            task.ContinueWith(
                t =>
                {
                    if (t.IsFaulted)
                    {
                        done.TrySetException(t.Exception.InnerException);
                    }
                    else
                    {
                        done.TrySetResult(true);
                    }
                },
                TaskContinuationOptions.ExecuteSynchronously
            );
        }

        /// <summary>What <see cref="ExecuteInCommandContextAsync"/> gives to await.</summary>
        public sealed class ExecutionResult : INotifyCompletion
        {
            private readonly Task _task;

            internal ExecutionResult(Task task) => _task = task;

            /// <summary>Gets whether the code is done.</summary>
            public bool IsCompleted => _task.IsCompleted;

            /// <summary>Gives itself, so that it can be awaited.</summary>
            /// <returns>This.</returns>
            public ExecutionResult GetAwaiter() => this;

            /// <summary>Throws what the code threw.</summary>
            public void GetResult() => _task.GetAwaiter().GetResult();

            /// <summary>Runs what follows the await once the code is done.</summary>
            /// <param name="continuation">What follows.</param>
            public void OnCompleted(Action continuation) => _task.GetAwaiter().OnCompleted(continuation);
        }
    }
}
