using System;
using System.Collections;
using System.Collections.Generic;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// The drawings open in the app, as AutoCAD's <c>DocumentManager</c> holds the documents of a session: listed, one made
    /// active, one opened, a new one made from the template, one closed with or without its changes saved. A plugin reaches
    /// it as <see cref="Plugins.CadPluginContext.Documents"/> or <see cref="CadCommandContext.Documents"/>. Every call does
    /// what the user's action or a Remote call does, through the window's own code: <see cref="Open(string)"/> is File &gt; Open, a
    /// drawing opened already is shown, not read twice; <see cref="Add"/> is QNEW; <see cref="Active"/> set is a click on
    /// the drawing's row of the DRAWINGS list; the close calls are the x of a row once the question is answered.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The drawings are listed by file name, as Remote lists them, a drawing with no file by its name (Drawing1.dwg). Call it
    /// on the window's thread, as every callback of a plugin is run. A callback's <see cref="Plugins.CadPluginContext.Document"/>
    /// is the drawing shown when it was made, so it is read again after a call that shows another drawing.
    /// </para>
    /// <para>
    /// Where no window runs the plugin (a test, a plugin's own test, the Remote test server) <see cref="HasWindow"/> is false:
    /// the list is the one drawing of the session and it is the active one, and the calls that open, make, show or close a
    /// drawing throw <see cref="InvalidOperationException"/> and say so, as the window holds the drawings and a session alone
    /// does not.
    /// </para>
    /// <para>
    /// Showing another drawing leaves the command running in the drawing shown where it is, as when the user clicks another
    /// row: it goes on when that drawing is shown again. A plugin's call is refused all the same while a command runs there,
    /// so that the drawing shown is not changed under a command's own body: <see cref="Open(string)"/>, <see cref="Add"/> and setting <see cref="Active"/> belong to a button's, a menu's or
    /// a DRAWINGS row's callback, where no command runs. A command may read the list and close another drawing.
    /// </para>
    /// <para>
    /// It tells of the drawings coming and going, as AutoCAD's <c>DocumentCollection</c> does: <see cref="DocumentCreated"/>, the
    /// activation events (<see cref="DocumentToBeDeactivated"/>, <see cref="DocumentToBeActivated"/>, <see cref="DocumentActivated"/>),
    /// <see cref="DocumentToBeDestroyed"/> and <see cref="DocumentDestroyed"/>; and, as AutoCAD's <c>Application</c> does,
    /// <see cref="BeginQuit"/>, which a handler can veto, and <see cref="Idle"/>. The window raises them on its own thread, in the
    /// order the handlers were added, before the callbacks of the reactors of AutoLISP (<c>vlr-docmanager-reactor</c>); a handler that
    /// throws is written to the log and the next one is called. A plugin gets the object as <see cref="Plugins.CadPluginHost.Documents"/>
    /// in <c>Initialize</c>, where it adds its handlers. Where no window runs the plugin, nothing is raised.
    /// </para>
    /// <para>
    /// A drawing opened from a file, or made with <see cref="Add"/>, raises <see cref="DocumentToBeActivated"/> and then
    /// <see cref="DocumentCreated"/> (the order AutoCAD 2021 gives, measured in accoreconsole), then <see cref="DocumentActivated"/> once it
    /// is shown; the drawing shown before raises <see cref="DocumentToBeDeactivated"/> first. A drawing closed raises
    /// <see cref="DocumentToBeDestroyed"/> while it is still listed and whole, then the drawing shown next is activated, and last
    /// <see cref="DocumentDestroyed"/>, when it is no longer listed; CLOSE does this once the command has ended, as AutoCAD does. A drawing read again from its file
    /// is destroyed and created again. Showing a drawing that is shown already raises none. A handler of these events may read the list
    /// and the drawings, but a call of <see cref="Open(string)"/>, <see cref="Add"/>, <see cref="Close(CadDocument)"/>, <see cref="CloseAndDiscard"/>,
    /// <see cref="CloseAndSave"/> or the setting of <see cref="Active"/> from one throws <see cref="InvalidOperationException"/>: the window is in the middle of its own change (this does not apply to <see cref="Idle"/>).
    /// </para>
    /// </remarks>
    public sealed class CadDocuments : IReadOnlyList<CadDocument>
    {
        // How deep a handler may start events inside events (a handler that shows another drawing from DocumentActivated).
        private const int MaxDepth = 50;

        private readonly ICadDocumentHost _host;
        private readonly CadDocument _own;
        private EventHandler _idle;

        // The handlers of Idle that threw and were written to the log: each is written once, not at every tick.
        private readonly HashSet<Delegate> _idleFailed = new HashSet<Delegate>();
        private int _depth;

        // How many handlers of the events that change what is open are running: they may read the list, not change it.
        private int _changing;

        // The drawing whose DocumentDestroyed is being raised: no longer listed, and no longer the active one.
        private CadDocument _destroying;

        internal CadDocuments(ICadDocumentHost host, CadDocument own)
        {
            _host = host;
            _own = own;
        }

        /// <summary>
        /// Raised when a drawing is created, opened from a file or made new, once it is in the list, with the drawing; as AutoCAD 2021's
        /// <c>DocumentCollection.DocumentCreated</c>. For a drawing that is shown at once <see cref="DocumentToBeActivated"/> comes
        /// before this one, as AutoCAD 2021 gives them.
        /// </summary>
        public event EventHandler<CadDocumentEventArgs> DocumentCreated;

        /// <summary>
        /// Raised just before a drawing is shown, with the drawing about to be shown, not yet the <see cref="Active"/> one; as AutoCAD
        /// 2021's <c>DocumentToBeActivated</c>. Not raised for a drawing that is shown already.
        /// </summary>
        public event EventHandler<CadDocumentEventArgs> DocumentToBeActivated;

        /// <summary>Raised once a drawing is shown, with that drawing, now <see cref="Active"/>; as AutoCAD 2021's <c>DocumentActivated</c> (the <c>vlr-documentBecameCurrent</c> of AutoLISP is called with it).</summary>
        public event EventHandler<CadDocumentEventArgs> DocumentActivated;

        /// <summary>Raised just before the drawing that is shown stops being shown, because another is shown, with that drawing (the drawing closed raises none: its <see cref="DocumentToBeDestroyed"/> tells it); as AutoCAD 2021's <c>DocumentToBeDeactivated</c>.</summary>
        public event EventHandler<CadDocumentEventArgs> DocumentToBeDeactivated;

        /// <summary>
        /// Raised when a drawing is about to be closed, with the drawing, still listed and whole; as AutoCAD 2021's
        /// <c>DocumentToBeDestroyed</c>. The reactors of AutoLISP of that drawing have heard <c>vlr-beginClose</c> and are gone: they do not hear this one.
        /// </summary>
        public event EventHandler<CadDocumentEventArgs> DocumentToBeDestroyed;

        /// <summary>Raised once a drawing is closed, with its file name; the drawing is no longer listed or <see cref="Active"/>; as AutoCAD 2021's <c>DocumentDestroyed</c>.</summary>
        public event EventHandler<CadDocumentDestroyedEventArgs> DocumentDestroyed;

        /// <summary>
        /// Raised when the app is about to close, before the drawings with changes not saved are asked about; a handler that calls
        /// <see cref="CadQuitEventArgs.Veto"/> keeps the app open, and nothing is asked or closed, as AutoCAD 2021's
        /// <c>Application.BeginQuit</c>. It is raised for the window's close button, QUIT and EXIT, for Windows ending its session
        /// (which can be refused) and for the app closing to install an update (a veto stops the update); not again once the question is answered
        /// (the window that then closes). Nothing is raised after a veto: AutoCAD's <c>QuitAborted</c> is not raised.
        /// </summary>
        public event EventHandler<CadQuitEventArgs> BeginQuit;

        /// <summary>
        /// Raised when the window has nothing to do, each time its thread goes idle between messages, as AutoCAD 2021's
        /// <c>Application.Idle</c>: the place for work that waits for the user to stop typing or moving the mouse. It is raised often
        /// (each time the message queue empties), so a handler is kept short. The window watches for it only while a handler is added, and holds it back while a question about closing a drawing or quitting is open. A handler that keeps throwing is written to the log once.
        /// </summary>
        public event EventHandler Idle
        {
            add
            {
                bool first = _idle == null;
                _idle += value;

                if (first && _idle != null)
                {
                    IdleWatcher?.Invoke(true);
                }
            }
            remove
            {
                bool had = _idle != null;
                _idle -= value;
                _idleFailed.Remove(value);

                if (had && _idle == null)
                {
                    IdleWatcher?.Invoke(false);
                }
            }
        }

        /// <summary>Gets or sets what the window does to start (true) and stop (false) calling <see cref="RaiseIdle"/>, as the first handler of <see cref="Idle"/> is added and the last one taken off.</summary>
        internal Action<bool> IdleWatcher { get; set; }

        /// <summary>Raised after the handlers of C# of a document event, for the reactors of AutoLISP of the sessions: the name of the reaction (<c>vlr-documentCreated</c>) and the drawing.</summary>
        internal event Action<string, CadDocument> Reaction;

        /// <summary>Raises <see cref="DocumentCreated"/> and <c>vlr-documentCreated</c>.</summary>
        /// <param name="document">The drawing, already listed.</param>
        internal void RaiseCreated(CadDocument document) =>
            RaiseDocument(DocumentCreated, "DocumentCreated", "vlr-documentCreated", document);

        /// <summary>Raises <see cref="DocumentToBeActivated"/> and <c>vlr-documentToBeActivated</c>.</summary>
        /// <param name="document">The drawing about to be shown.</param>
        internal void RaiseToBeActivated(CadDocument document) =>
            RaiseDocument(DocumentToBeActivated, "DocumentToBeActivated", "vlr-documentToBeActivated", document);

        /// <summary>Raises <see cref="DocumentActivated"/> and <c>vlr-documentBecameCurrent</c>.</summary>
        /// <param name="document">The drawing now shown.</param>
        internal void RaiseActivated(CadDocument document) =>
            RaiseDocument(DocumentActivated, "DocumentActivated", "vlr-documentBecameCurrent", document);

        /// <summary>Raises <see cref="DocumentToBeDeactivated"/> and <c>vlr-documentToBeDeactivated</c>.</summary>
        /// <param name="document">The drawing that stops being shown.</param>
        internal void RaiseToBeDeactivated(CadDocument document) =>
            RaiseDocument(DocumentToBeDeactivated, "DocumentToBeDeactivated", "vlr-documentToBeDeactivated", document);

        /// <summary>Raises <see cref="DocumentToBeDestroyed"/> and <c>vlr-documentToBeDestroyed</c>.</summary>
        /// <param name="document">The drawing about to be closed, still listed.</param>
        internal void RaiseToBeDestroyed(CadDocument document) =>
            RaiseDocument(DocumentToBeDestroyed, "DocumentToBeDestroyed", "vlr-documentToBeDestroyed", document);

        /// <summary>Raises <see cref="DocumentDestroyed"/>, with the drawing out of the list and of <see cref="Active"/> while it runs.</summary>
        /// <param name="document">The drawing that was closed.</param>
        internal void RaiseDestroyed(CadDocument document)
        {
            CadDocument outer = _destroying;
            _destroying = document;

            try
            {
                var args = new CadDocumentDestroyedEventArgs(document.FileName ?? document.Title);
                Run(DocumentDestroyed, "DocumentDestroyed", h =>
                    ((EventHandler<CadDocumentDestroyedEventArgs>)h)(this, args)
                );
            }
            finally
            {
                _destroying = outer;
            }
        }

        /// <summary>Raises <see cref="BeginQuit"/>.</summary>
        /// <returns>True where a handler vetoed the quit.</returns>
        internal bool RaiseBeginQuit()
        {
            var args = new CadQuitEventArgs();
            Run(BeginQuit, "BeginQuit", h => ((EventHandler<CadQuitEventArgs>)h)(this, args));
            return args.IsVetoed;
        }

        /// <summary>Raises <see cref="Idle"/>.</summary>
        internal void RaiseIdle() => Run(_idle, "Idle", h => ((EventHandler)h)(this, EventArgs.Empty), _idleFailed);

        /// <summary>Gets how many handlers of <see cref="Idle"/> that threw have been written to the log, each once.</summary>
        internal int IdleHandlersFailed => _idleFailed.Count;

        private void RaiseDocument(
            EventHandler<CadDocumentEventArgs> handlers,
            string name,
            string reaction,
            CadDocument document
        )
        {
            var args = new CadDocumentEventArgs(document);
            Run(handlers, name, h => ((EventHandler<CadDocumentEventArgs>)h)(this, args));
            Reaction?.Invoke(reaction, document);
        }

        /// <summary>
        /// Calls each handler in the order it was added, over a copy of the list; one that throws is written to the log and the next
        /// is called; a handler of Idle that keeps throwing is written once. Handlers that raise events inside handlers stop at <see cref="MaxDepth"/> deep.
        /// </summary>
        private void Run(Delegate handlers, string name, Action<Delegate> call, HashSet<Delegate> failed = null)
        {
            if (handlers == null)
            {
                return;
            }

            if (_depth >= MaxDepth)
            {
                GeometryHelperLog.Warn("CadDocuments: " + name + " stopped at a depth of " + _depth + " handlers.");
                return;
            }

            _depth++;
            _changing += name == "Idle" ? 0 : 1;

            try
            {
                foreach (Delegate handler in handlers.GetInvocationList())
                {
                    try
                    {
                        call(handler);
                    }
                    catch (Exception exception)
                    {
                        if (failed != null && !failed.Add(handler))
                        {
                            continue;
                        }

                        GeometryHelperLog.Warn("CadDocuments: a handler of " + name + " threw.", exception);
                    }
                }
            }
            finally
            {
                _changing -= name == "Idle" ? 0 : 1;
                _depth--;
            }
        }

        /// <summary>Gets or sets whether a tool holds the drawing shown: a click does not show another.</summary>
        internal bool IsActivationLocked { get; set; }

        /// <summary>
        /// Gets whether the app's window holds the drawings: false in a test and in the Remote test server, where the list is
        /// the session's own drawing and the calls that change what is open say there is no window.
        /// </summary>
        public bool HasWindow => _host != null;

        /// <summary>Gets the number of drawings open: 2 for a window with <c>A-101.dwg</c> and <c>B-202.dwg</c> open.</summary>
        public int Count => Snapshot().Count;

        /// <summary>Gets a drawing open by its place in the list, which is ordered by file name.</summary>
        /// <param name="index">The place, from 0.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when there is no drawing at that place.</exception>
        public CadDocument this[int index] => Snapshot()[index];

        // The command line of a drawing the window shows; null with no window.
        internal CadCommandSession SessionFor(CadDocument document) => _host?.SessionOf(document);

        /// <summary>
        /// Gets or sets the drawing the user works in, null where none is open: AutoCAD's <c>MdiActiveDocument</c>. Setting it
        /// shows another drawing open, as clicking its row of the DRAWINGS list does; the drawing already shown is left as it
        /// is.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when set to null.</exception>
        /// <exception cref="ArgumentException">Thrown when set to a drawing that is not open.</exception>
        /// <exception cref="InvalidOperationException">Thrown when set with no window, or while a command runs in the drawing shown.</exception>
        public CadDocument Active
        {
            get =>
                _host == null ? _own
                : ReferenceEquals(_host.ActiveDocument, _destroying) ? null
                : _host.ActiveDocument;
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                RequireNotInHandler("show a drawing"); // not translated: what plugins and Remote read, or the name of an edit
                RequireWindow("show a drawing"); // not translated: what plugins and Remote read, or the name of an edit
                RequireOpen(value);

                if (ReferenceEquals(value, _host.ActiveDocument))
                {
                    return;
                }

                if (IsActivationLocked)
                {
                    throw new InvalidOperationException(
                        CadTexts.Get("cmd.documents.cannot-show-another-drawing-a-tool")
                    );
                }

                RequireNotBusy("show another drawing", "show the drawing again"); // not translated: read by plugins
                _host.Activate(value);
            }
        }

        /// <summary>
        /// Opens a DWG or DXF file and shows it, or shows it where it is open already, as File &gt; Open does with the file
        /// read at once. Each extension is told of the drawing and the line "Opened plan.dxf: 12 entities, 3 layers." goes to
        /// the command line.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <returns>The drawing.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the path is empty.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the file cannot be opened (the message is what the command line said), with no window, or while a command runs in the drawing shown.</exception>
        public CadDocument Open(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            Guard.Argument(path.Trim().Length > 0, nameof(path), "Open needs the path of a file.");
            RequireNotInHandler("open a drawing"); // not translated: what plugins and Remote read, or the name of an edit
            RequireWindow("open a drawing"); // not translated: what plugins and Remote read, or the name of an edit
            RequireNotBusy("open a drawing", "open the drawing again"); // not translated: read by plugins
            return _host.Open(path)
                ?? throw new InvalidOperationException(CadTexts.Format("cmd.documents.opencad2d-could-not-open", path));
        }

        /// <summary>
        /// Opens a DWG or DXF file as <see cref="Open(string)"/> does, read-only where <paramref name="readOnly"/> is set, as
        /// AutoCAD's <c>Documents.Open</c> with ReadOnly true: the drawing's <see cref="CadDocument.IsReadOnly"/> is true,
        /// its file is not held, and it cannot be saved over. A file open already is shown as it is.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="readOnly">Whether to open it read-only.</param>
        /// <returns>The drawing.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the path is empty.</exception>
        /// <exception cref="InvalidOperationException">Thrown as <see cref="Open(string)"/> does.</exception>
        public CadDocument Open(string path, bool readOnly)
        {
            if (!readOnly)
            {
                return Open(path);
            }

            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            Guard.Argument(path.Trim().Length > 0, nameof(path), "Open needs the path of a file.");
            RequireNotInHandler("open a drawing"); // not translated: what plugins and Remote read, or the name of an edit
            RequireWindow("open a drawing"); // not translated: what plugins and Remote read, or the name of an edit
            RequireNotBusy("open a drawing", "open the drawing again"); // not translated: read by plugins
            return ReadOnlyOpener?.Invoke(path)
                ?? throw new InvalidOperationException(CadTexts.Format("cmd.documents.opencad2d-could-not-open", path));
        }

        /// <summary>Gets or sets what the window does to open a file read-only and show it; null where it could not.</summary>
        internal Func<string, CadDocument> ReadOnlyOpener { get; set; }

        /// <summary>
        /// Starts a new drawing and shows it, as QNEW does: from the template, named Drawing1.dwg and then on, with no file of
        /// its own until it is saved.
        /// </summary>
        /// <param name="template">The full path of a template (.dwt, .dwg or .dxf), or null for the app's own: the one Global settings name for QNEW, else the metric template.</param>
        /// <returns>The drawing.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the template cannot be read (the message says why), with no window, or while a command runs in the drawing shown.</exception>
        public CadDocument Add(string template = null)
        {
            RequireNotInHandler("add a drawing"); // not translated: what plugins and Remote read, or the name of an edit
            RequireWindow("add a drawing"); // not translated: what plugins and Remote read, or the name of an edit
            RequireNotBusy("add a drawing", "add the drawing again"); // not translated: read by plugins
            return _host.New(template)
                ?? throw new InvalidOperationException(CadTexts.Get("cmd.documents.opencad2d-could-not-start-a-new"));
        }

        /// <summary>
        /// Closes a drawing that has no changes unsaved, as the x of its row does: it leaves the list, and the next drawing is
        /// shown, or the start screen where it was the last. Nothing is asked and nothing is saved.
        /// </summary>
        /// <param name="document">The drawing, open.</param>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the drawing is not open.</exception>
        /// <exception cref="InvalidOperationException">Thrown, and nothing changes, where the drawing has changes not saved (save it, or use <see cref="CloseAndSave"/> or <see cref="CloseAndDiscard"/>), where a command runs in it, or with no window.</exception>
        public void Close(CadDocument document) => Close(document, false);

        /// <summary>
        /// Closes a drawing and throws away its changes not saved, as the x of its row does once the question is answered
        /// Don't save.
        /// </summary>
        /// <param name="document">The drawing, open.</param>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the drawing is not open.</exception>
        /// <exception cref="InvalidOperationException">Thrown, and nothing changes, where a command runs in it, or with no window.</exception>
        public void CloseAndDiscard(CadDocument document) => Close(document, true);

        /// <summary>
        /// Saves a drawing to its file, as Ctrl+S does, then closes it. A drawing that cannot be closed is not saved.
        /// </summary>
        /// <param name="document">The drawing, open, with a file.</param>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the drawing is not open.</exception>
        /// <exception cref="InvalidOperationException">Thrown, and nothing changes, where the drawing has no file yet or was opened from a DXF of R12 and not saved since, where a command runs in it, or with no window; also when it cannot be written (the message says why), and it stays open.</exception>
        public void CloseAndSave(CadDocument document)
        {
            document?.ThrowIfInObjectHandler(nameof(CloseAndSave));
            RequireOpenForClose(document);
            string refusal = CloseRefusal(document, _host.SessionOf(document), true);

            if (refusal != null)
            {
                throw new InvalidOperationException(refusal);
            }

            if (document.NeedsSaveAs)
            {
                throw new InvalidOperationException(
                    "The drawing " // not translated: read by plugins, which alone call this
                        + document.Title
                        + (
                            document.HasFile
                                ? " was opened from a DXF of R12: save it under a name first." // not translated: as above
                                : " has no file yet: save it to a file first." // not translated: as above
                        )
                );
            }

            _host.Save(document);
            _host.Close(document);
        }

        /// <summary>Gets an enumerator over the drawings open, in the order of the list; the list does not change under it.</summary>
        /// <returns>The enumerator.</returns>
        public IEnumerator<CadDocument> GetEnumerator() => Snapshot().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>
        /// Says why a drawing may not be closed, in the words Remote's close uses, or null where it may: it has changes not
        /// saved and they are not to be thrown away, a command runs in it, or a routine waits for the user, whose Esc the
        /// close would have to press for them.
        /// </summary>
        internal static string CloseRefusal(CadDocument document, CadCommandSession session, bool discard)
        {
            if (document.IsModified && !discard)
            {
                return CadTexts.Format("error.documents.has-changes-not-saved-save-it", document.Title);
            }

            return BusyRefusal(document, session, "close the drawing again"); // not translated: put into the line above
        }

        /// <summary>Says that a command runs in the drawing, or null where none does.</summary>
        private static string BusyRefusal(CadDocument document, CadCommandSession session, string again)
        {
            if (document.IsInGroup || (session != null && (session.IsRunning || session.IsLispWaiting)))
            {
                return "The drawing " // not translated: the words Remote's close uses, read by programs
                    + document.Title
                    + " is busy with the command " // not translated: as above
                    + (session?.Current?.Name ?? "running in it") // not translated: as above
                    + ": end it, then " // not translated: as above
                    + again
                    + ".";
            }

            return null;
        }

        private IReadOnlyList<CadDocument> Snapshot()
        {
            if (_host != null)
            {
                return _destroying == null
                    ? _host.Documents
                    : new List<CadDocument>(
                        System.Linq.Enumerable.Where(_host.Documents, d => !ReferenceEquals(d, _destroying))
                    );
            }

            return _own == null ? Array.Empty<CadDocument>() : new[] { _own };
        }

        private void Close(CadDocument document, bool discard)
        {
            document?.ThrowIfInObjectHandler(nameof(Close));
            RequireOpenForClose(document);
            string refusal = CloseRefusal(document, _host.SessionOf(document), discard);

            if (refusal != null)
            {
                throw new InvalidOperationException(refusal);
            }

            _host.Close(document);
        }

        private void RequireOpenForClose(CadDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            RequireNotInHandler("close a drawing"); // not translated: what plugins and Remote read, or the name of an edit
            RequireWindow("close a drawing"); // not translated: what plugins and Remote read, or the name of an edit
            RequireOpen(document);
        }

        /// <summary>Refuses a call that changes what is open from a handler of an event of the drawings, which would change it under the window while it is in the middle of that change.</summary>
        private void RequireNotInHandler(string what)
        {
            if (_changing > 0)
            {
                throw new InvalidOperationException(
                    "Cannot " + what + " from an event handler of the drawings: keep the work for after the event." // not translated: what plugins and Remote read, or the name of an edit
                );
            }
        }

        private void RequireWindow(string what)
        {
            if (_host == null)
            {
                throw new InvalidOperationException(
                    "Cannot " + what + ": this session has no OpenCAD2D window, which holds the open drawings." // not translated: what plugins and Remote read, or the name of an edit
                );
            }
        }

        private void RequireOpen(CadDocument document)
        {
            Guard.Argument(
                System.Linq.Enumerable.Contains(_host.Documents, document),
                nameof(document),
                "The drawing " + document.Title + " is not open."
            );
        }

        /// <summary>Refuses what would show another drawing while a command runs in the drawing shown, which showing it would end.</summary>
        private void RequireNotBusy(string what, string again)
        {
            CadDocument shown = _host.ActiveDocument;

            if (shown == null)
            {
                return;
            }

            string refusal = BusyRefusal(shown, _host.SessionOf(shown), again);

            if (refusal != null)
            {
                throw new InvalidOperationException("Cannot " + what + ". " + refusal); // not translated: what plugins and Remote read, or the name of an edit
            }
        }
    }
}
