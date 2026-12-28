using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using GeometryHelper.Dxf;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// The state of one server: the options it was started with, the drawing the tools work on, and the rules of safety
    /// every tool goes through. One tool runs at a time, so a drawing is never touched by two calls at once.
    /// </summary>
    internal sealed partial class McpSession : IDisposable
    {
        private readonly StrongBox<bool> _saveBackup = new StrongBox<bool>(true);
        private readonly object _gate = new object();
        private readonly McpFailures _failures = new McpFailures();
        private IDrawingBackend _file;
        private CadApplication _app;
        private CadRemoteDocument _chosen;
        private int _restartedFrom;
        private bool _disposed;

        /// <summary>Makes the session; call <see cref="Start"/> to open the file the options name.</summary>
        public McpSession(McpOptions options)
        {
            Options = options ?? throw new ArgumentNullException(nameof(options));
        }

        /// <summary>Gets the options the server was started with.</summary>
        public McpOptions Options { get; }

        /// <summary>Tools that write the drawing or an output file to disk and are refused during a dry run.</summary>
        internal static readonly HashSet<string> FileWriteTools = BuildFileWriteTools();

        private static HashSet<string> BuildFileWriteTools()
        {
            var set = new HashSet<string>(StringComparer.Ordinal) { "save" };

            foreach (MethodInfo method in typeof(DrawingTools).GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (method.GetCustomAttribute<WritesFileAttribute>() == null)
                {
                    continue;
                }

                McpServerToolAttribute tool = method.GetCustomAttribute<McpServerToolAttribute>();

                if (tool != null && !string.IsNullOrEmpty(tool.Name))
                {
                    set.Add(tool.Name);
                }
            }

            return set;
        }

        /// <summary>Gets or sets whether a plan holds its group of undo steps open on the app: the drawing the tools are given then adds no group of its own.</summary>
        public bool PlanOpen { get; set; }

        /// <summary>Gets or sets whether this session is currently inside a dry-run plan, during which every save, export, and plot to a file is refused.</summary>
        internal bool DryRun { get; set; }

        /// <summary>Gets or sets the drawing pinned for the steps of a running plan, so that switching tabs in the app mid-plan never redirects a step to another drawing.</summary>
        internal IDrawingBackend PlanDrawing { get; set; }

        /// <summary>Opens the file of <c>--file</c>, where there is one; a file that cannot be opened throws.</summary>
        public void Start()
        {
            if (Options.File != null)
            {
                _file = OpenFile(McpKit.FullPath(Options.File), false, out _);
            }
        }

        /// <summary>
        /// Runs one tool: refuses it first where it writes and the server is read-only, then gives it the drawing, and turns what
        /// goes wrong (a handle the drawing has not, a locked layer, an app that is gone) into the message the agent reads.
        /// </summary>
        /// <typeparam name="T">The type of the answer.</typeparam>
        /// <param name="tool">The name of the tool, for the refusal.</param>
        /// <param name="writes">Whether the tool changes the drawing or a file.</param>
        /// <param name="work">The work, given the drawing.</param>
        /// <returns>What the work gives.</returns>
        /// <exception cref="McpException">Thrown for a refusal or a failure, with the message for the agent.</exception>
        public T Run<T>(string tool, bool writes, Func<IDrawingBackend, T> work)
        {
            lock (_gate)
            {
                if (writes && Options.ReadOnly)
                {
                    throw new McpException(
                        tool
                            + " is refused: this server was started with --read-only, so no tool that writes is allowed."
                    );
                }

                if (DryRun && tool != null && FileWriteTools.Contains(tool))
                {
                    throw new McpException(CadDocument.DryRunRefusal);
                }

                return Guarded(tool, () => Stoppable(writes, () => DrawingTools.RunInEditor(Backend, writes, work)));
            }
        }

        // A tool that changes the drawing hears its request cancelled while it works, as a solve of many constraints does:
        // in the app the work stops as at Esc, and nothing is changed.
        private T Stoppable<T>(bool writes, Func<T> job)
        {
            CancellationToken stop = CheckedTool.Current?.Stop ?? default;

            // A tool that watches its own work (audit, plot) has set one of the two already.
            if (!writes || !stop.CanBeCanceled || CadProgress.StopAsked != null)
            {
                return job();
            }

            stop.ThrowIfCancellationRequested();
            bool done = false;

            try
            {
                if (Options.Attach)
                {
                    return Application.Watched(job, null, stop);
                }

                CadProgress.StopAsked = () => stop.IsCancellationRequested;

                T result = job();
                done = true;
                return result;
            }
            catch (Exception) when (!done && stop.IsCancellationRequested)
            {
                throw new OperationCanceledException(stop);
            }
            finally
            {
                if (!Options.Attach)
                {
                    CadProgress.StopAsked = null;
                }
            }
        }

        /// <summary>Runs work that needs no open drawing (opening one, making one), under the same rules as <see cref="Run"/>.</summary>
        /// <typeparam name="T">The type of the answer.</typeparam>
        /// <param name="work">The work.</param>
        /// <returns>What the work gives.</returns>
        /// <exception cref="McpException">Thrown for a failure, with the message for the agent.</exception>
        public T RunWithout<T>(Func<T> work) => RunWithout(null, work);

        /// <summary>Runs a named tool that needs no open drawing, under the same rules as <see cref="Run"/>.</summary>
        /// <typeparam name="T">The type of the answer.</typeparam>
        /// <param name="tool">The name of the tool, for failure reporting.</param>
        /// <param name="work">The work.</param>
        /// <returns>What the work gives.</returns>
        /// <exception cref="McpException">Thrown for a failure, with the message for the agent.</exception>
        public T RunWithout<T>(string tool, Func<T> work)
        {
            lock (_gate)
            {
                return Guarded(tool, work);
            }
        }

        /// <summary>
        /// Runs a tool that puts another drawing in the place of the one the tools work on (<c>open_drawing</c>, <c>new_drawing</c>).
        /// On a drawing file that is how a read-only server starts and changes nothing the user has open, so it is allowed; attached,
        /// it would replace the drawing the user has on screen, so a read-only server refuses it.
        /// </summary>
        /// <typeparam name="T">The type of the answer.</typeparam>
        /// <param name="tool">The name of the tool, for the refusal.</param>
        /// <param name="work">The work.</param>
        /// <returns>What the work gives.</returns>
        /// <exception cref="McpException">Thrown for a refusal or a failure, with the message for the agent.</exception>
        public T RunReplacing<T>(string tool, Func<T> work)
        {
            lock (_gate)
            {
                if (Options.ReadOnly && Options.Attach)
                {
                    throw new McpException(
                        tool
                            + " is refused: this server was started with --read-only and is attached to an app, where it would replace the drawing the user has open."
                    );
                }

                return Guarded(tool, work);
            }
        }

        private T Guarded<T>(string tool, Func<T> work)
        {
            try
            {
                return work();
            }
            catch (McpException)
            {
                throw;
            }
            // A request the client cancelled is answered as cancelled, not as a failure.
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                // A refusal the agent can act on is its answer; anything else is also written for whoever runs the server.
                bool refusal =
                    exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is CadRemoteException;

                if (!refusal)
                {
                    Console.Error.WriteLine(exception);
                }

                _failures.Add(tool ?? CheckedTool.CurrentToolName, exception, refusal);
                throw new McpException(exception.Message, exception);
            }
        }

        /// <summary>
        /// Gets the app of an attached server, found and connected to on first use (and again after it was closed and started anew), for a tool that asks the app about itself and not
        /// about a drawing; null for a server that works on a file.
        /// </summary>
        /// <exception cref="McpException">Thrown when the app is not there.</exception>
        public CadApplication Application
        {
            get
            {
                if (!Options.Attach)
                {
                    return null;
                }

                Live(out CadApplication app);
                return app;
            }
        }

        /// <summary>The sentence a tool adds when an older app (one that does not announce the feature it needs) cannot do what it was asked on a large drawing.</summary>
        public const string UpdateHint =
            "This app is older than the MCP server: update OpenCAD2D to use this tool on a large drawing.";

        /// <summary>
        /// Gets the abilities of the app an attached server works with, as it announced them in its hello; empty for an app of an
        /// older version, and for a server that works on a file, which has no app.
        /// </summary>
        /// <exception cref="McpException">Thrown when the app is not there, or was restarted.</exception>
        public IReadOnlyCollection<string> Features => Options.Attach ? OnApp(a => a.Features) : Array.Empty<string>();

        /// <summary>
        /// Whether the app an attached server works with announced a feature. A tool with a new operation and an old path asks this:
        /// where it is false the tool takes the path the earlier versions took, and where that path fails for the size of the
        /// drawing it adds <see cref="UpdateHint"/>.
        /// </summary>
        /// <param name="feature">The word, as <c>find</c> or <c>objectsShallow</c>.</param>
        /// <returns>True where the app has it; false for an older app and for a server that works on a file.</returns>
        /// <exception cref="McpException">Thrown when the app is not there, or was restarted.</exception>
        public bool HasFeature(string feature) => Features.Contains(feature, StringComparer.Ordinal);

        /// <summary>Gets the tool calls this server could not do, the newest first, as <c>last_errors</c> tells them.</summary>
        /// <param name="count">How many to give.</param>
        /// <returns>The failures.</returns>
        public IReadOnlyList<McpFailure> Failures(int count) => _failures.Newest(count);

        /// <summary>Refuses a tool that types free command, LISP or script text unless the server was started with <c>--allow-scripts</c>.</summary>
        /// <param name="tool">The name of the tool.</param>
        /// <exception cref="McpException">Thrown when scripts are not allowed.</exception>
        public void RequireScripts(string tool)
        {
            if (!Options.AllowScripts)
            {
                throw new McpException(
                    tool
                        + " is refused: it types free command, AutoLISP or script text, which this server only does when it was started with --allow-scripts."
                );
            }
        }

        /// <summary>Gets the drawing the tools work on: the open file, or the chosen or active drawing of the app.</summary>
        /// <exception cref="McpException">Thrown when none is open, or the app is not there.</exception>
        public IDrawingBackend Backend => Drawing(spendRefusal: true);

        /// <summary>
        /// The drawing of <see cref="Backend"/>. Where the chosen drawing was closed it is refused; without
        /// <paramref name="spendRefusal"/> the refusal is left for the next tool that asks, for one that only tells how things
        /// stand.
        /// </summary>
        internal IDrawingBackend Drawing(bool spendRefusal)
        {
            if (PlanDrawing != null)
            {
                return PlanDrawing;
            }

            if (!Options.Attach)
            {
                return _file
                    ?? throw new McpException(
                        "No drawing is open: call open_drawing with a path, or new_drawing, first. To work on the drawing open in the OpenCAD2D app instead, start the server with --attach."
                    );
            }

            // Walking the app's drawings asks it again: a drawing the user closed is dropped, and the facts of the rest
            // (modified, active) are as the app has them now.
            List<CadRemoteDocument> open = Live(out _);
            Snapshots.DropExcept(open.Select(RemoteBackend.KeyOf));
            CadRemoteDocument chosen = _chosen;

            if (chosen != null && !open.Any(d => d.Id == chosen.Id))
            {
                // Refused once, so that nothing is done to a drawing the agent did not choose; the next call works on it.
                if (spendRefusal)
                {
                    _chosen = null;
                }

                CadRemoteDocument shown = open.FirstOrDefault(d => d.IsActive);
                throw new McpException(
                    "The drawing "
                        + chosen.Name
                        + ", which open_drawing or new_drawing chose, was closed in OpenCAD2D, so nothing was done. "
                        + (
                            shown == null
                                ? NoDrawingShown(open)
                                : "Call again to work on the drawing shown there, "
                                    + shown.Name
                                    + ", or choose another with open_drawing."
                        )
                );
            }

            CadRemoteDocument document = chosen ?? open.FirstOrDefault(d => d.IsActive);
            return new RemoteBackend(document ?? throw new McpException(NoDrawingShown(open))) { InPlan = PlanOpen };
        }

        /// <summary>Opens a drawing file as the drawing the tools work on: in this process, or in the app for <c>--attach</c>.</summary>
        /// <param name="path">The DXF or DWG file.</param>
        /// <param name="discard">Whether the changes the open drawing has may be thrown away.</param>
        /// <exception cref="ArgumentException">Thrown when the open drawing has changes and they are not to be discarded, or the file is not there.</exception>
        /// <param name="recover">Whether a damaged file is opened as what can be read of it, as RECOVER does.</param>
        /// <returns>What was found of a damaged file that was recovered; null for a file opened as it is.</returns>
        /// <param name="progress">Told how far a recovery has got, from 0 to 1; null for none.</param>
        /// <param name="stop">Gives a recovery up, the drawing open before left as it was.</param>
        public RecoveryResult Open(
            string path,
            bool discard,
            bool recover = false,
            IProgress<double> progress = null,
            CancellationToken stop = default
        )
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("open_drawing needs the path of a DXF or DWG file.");
            }

            string full = McpKit.FullPath(path.Trim());

            if (!File.Exists(full))
            {
                throw new ArgumentException("There is no file " + full + ".");
            }

            if (Options.Attach)
            {
                stop.ThrowIfCancellationRequested();
                _chosen = OnApp(app => app.Watched(() => app.Open(full, recover), recover ? progress : null, stop));

                if (recover)
                {
                    progress?.Report(1.0);
                }

                CadRemoteRecovery told = recover ? _chosen.Recovery : null;
                return told == null ? null : new RecoveryResult(told.Found, told.Fixed, told.Messages);
            }

            EnsureCanReplace(discard);
            stop.ThrowIfCancellationRequested();

            // The same file opened again: let go first, or this server's own hold would read as another's.
            LocalBackend held =
                _file is LocalBackend mine
                && mine.Path != null
                && CadPaths.CompareFiles(mine.Path, full) == CadFileComparison.Same
                    ? mine
                    : null;
            held?.Unlock();

            DxfRepairReport report;

            try
            {
                LocalBackend opened = OpenFile(full, recover, out report, progress, stop);

                // A file read as it is cannot be stopped on the way: cancelled meanwhile, it is let go of again.
                if (stop.IsCancellationRequested)
                {
                    opened.Dispose();
                    stop.ThrowIfCancellationRequested();
                }

                Replace(opened, discard);
            }
            catch when (Locks && held != null && ReferenceEquals(_file, held))
            {
                held.Lock();
                throw;
            }

            return report == null
                ? null
                : new RecoveryResult(
                    report.Count,
                    report.FixedCount,
                    CadRecovery.Told(report).Select(r => r.Message).ToList()
                );
        }

        // A server that only reads holds nothing: its drawing stays the user's to edit and save.
        private bool Locks => Options.LocksFiles && !Options.ReadOnly;

        private LocalBackend OpenFile(
            string full,
            bool recover,
            out DxfRepairReport report,
            IProgress<double> progress = null,
            CancellationToken stop = default
        )
        {
            // Held before it is read, so that no other takes or writes it meanwhile; let go where it cannot be read.
            string taken = null;
            CadDrawingLock held = Locks ? CadDrawingLock.TryTake(full, out taken) : null;
            LocalBackend opened = null;

            try
            {
                opened = LocalBackend.Open(full, recover, out report, progress, stop);
                opened.SaveBackup = _saveBackup;
            }
            finally
            {
                if (opened == null)
                {
                    held?.Dispose();
                }
            }

            // A recovered drawing has no file: the damaged one is not held.
            if (Locks && report != null)
            {
                held?.Dispose();
                opened.Lock();
            }
            else if (Locks)
            {
                opened.Lock(held, taken);
            }

            return opened;
        }

        /// <summary>Makes a blank drawing as the drawing the tools work on: in this process, or in the app for <c>--attach</c>.</summary>
        /// <param name="discard">Whether the changes the open drawing has may be thrown away.</param>
        public void New(bool discard)
        {
            if (Options.Attach)
            {
                _chosen = OnApp(app => app.New());
                return;
            }

            EnsureCanReplace(discard);
            LocalBackend made = LocalBackend.New();
            made.SaveBackup = _saveBackup;

            if (Locks)
            {
                made.Lock();
            }

            Replace(made, discard);
        }

        /// <summary>Gives the open drawings, the one the tools work on marked current.</summary>
        public DrawingListResult Drawings()
        {
            var result = new DrawingListResult();

            if (!Options.Attach)
            {
                if (_file != null)
                {
                    result.Drawings.Add(new ListedDrawing(_file.Name, _file.Path, _file.IsModified, true));
                }

                return result;
            }

            List<CadRemoteDocument> open = Live(out _);
            CadRemoteDocument current = Current(open);

            foreach (CadRemoteDocument document in open)
            {
                var drawing = new RemoteBackend(document);
                result.Drawings.Add(
                    new ListedDrawing(drawing.Name, drawing.Path, drawing.IsModified, document.Id == current?.Id)
                );
            }

            return result;
        }

        /// <summary>Makes an open drawing, named by its name or its full path, the one the tools work on.</summary>
        /// <param name="drawing">The name or path.</param>
        /// <returns>The drawing.</returns>
        /// <exception cref="ArgumentException">Thrown when no open drawing, or more than one, has the name.</exception>
        public IDrawingBackend Switch(string drawing)
        {
            RefuseReadOnly("switch_drawing");

            if (string.IsNullOrWhiteSpace(drawing))
            {
                throw new ArgumentException("switch_drawing needs the name or the path of an open drawing.");
            }

            string wanted = drawing.Trim();

            if (!Options.Attach)
            {
                return _file != null && Names(wanted, _file.Name, _file.Path)
                    ? _file
                    : throw new ArgumentException(
                        "No open drawing is " + wanted + ": a server that works on a file holds one; call open_drawing."
                    );
            }

            List<CadRemoteDocument> found = Live(out _).Where(d => Names(wanted, d.Name, d.Path)).ToList();

            if (found.Count != 1)
            {
                throw new ArgumentException(
                    found.Count == 0
                        ? "No open drawing is " + wanted + ": list_drawings gives the names."
                        : "More than one open drawing is " + wanted + ": give its full path."
                );
            }

            found[0].Activate();
            _chosen = found[0];
            return new RemoteBackend(found[0]);
        }

        /// <summary>Closes the drawing the tools work on.</summary>
        /// <param name="save">Whether it is saved to its own file first.</param>
        /// <param name="discard">Whether its changes not saved may be thrown away.</param>
        /// <returns>What was closed.</returns>
        /// <exception cref="ArgumentException">Thrown when none is open, or it has changes and neither is asked.</exception>
        public ClosedDrawingResult Close(bool save, bool discard)
        {
            RefuseReadOnly("close_drawing");

            if (save && discard)
            {
                throw new ArgumentException("close_drawing saves or discards, not both.");
            }

            IDrawingBackend closing = Backend;
            string name = closing.Name;
            bool saved = save && closing.IsModified;

            if (closing.IsModified && !save && !discard)
            {
                throw new ArgumentException(
                    "The drawing "
                        + name
                        + " has changes that are not saved: pass save true to save them, or discard true to throw them away."
                );
            }

            if (saved)
            {
                DrawingTools.RequireEditorClosed(closing);
                closing.Save(null);
            }

            if (!Options.Attach)
            {
                Snapshots.ReleaseAll();
                _file.Dispose();
                _file = null;
            }
            else
            {
                // The drawing looked at and saved above, not the one shown by now: the user may have clicked another tab.
                ((RemoteBackend)closing).Document.Close(discard);
                _chosen = null;
                Snapshots.DropExcept(Live(out _).Select(RemoteBackend.KeyOf));
            }

            return new ClosedDrawingResult { Closed = name, Saved = saved };
        }

        private void RefuseReadOnly(string tool)
        {
            if (Options.ReadOnly)
            {
                throw new McpException(tool + " is refused: this server was started with --read-only.");
            }
        }

        // The app shows no drawing: none is open, or its Start tab is in front with drawings open behind it.
        private static string NoDrawingShown(IReadOnlyList<CadRemoteDocument> open) =>
            open.Count == 0
                ? "The app has no drawing open: call open_drawing or new_drawing."
                : "The app shows no drawing: its Start tab is in front, and "
                    + open[0].Name
                    + " is open behind it. Call open_drawing with the path of the drawing to work on, or ask the user to "
                    + "click its tab.";

        // The app's drawing the tools work on: the one chosen, else the one shown.
        private CadRemoteDocument Current(IReadOnlyList<CadRemoteDocument> open) =>
            _chosen != null ? open.FirstOrDefault(d => d.Id == _chosen.Id) : open.FirstOrDefault(d => d.IsActive);

        private static bool Names(string wanted, string name, string path) =>
            string.Equals(wanted, name, StringComparison.OrdinalIgnoreCase)
            || (
                !string.IsNullOrEmpty(path)
                && System.IO.Path.IsPathRooted(wanted)
                && CadPaths.CompareFiles(McpKit.FullPath(wanted), path) == CadFileComparison.Same
            );

        private void EnsureCanReplace(bool discard)
        {
            if (_file != null && _file.IsModified && !discard)
            {
                throw new ArgumentException(
                    "The open drawing "
                        + _file.Name
                        + " has changes that are not saved: call save first, or pass discard true to throw them away."
                );
            }
        }

        private void Replace(LocalBackend next, bool discard)
        {
            EnsureCanReplace(discard);
            Snapshots.ReleaseAll();
            _file?.Dispose();
            _file = next;
        }

        /// <summary>
        /// Gives the app's drawings, asking it, and the app they are of: see <see cref="OnApp{T}"/> for what happens when the app
        /// is gone.
        /// </summary>
        /// <param name="app">The app the drawings are of.</param>
        /// <returns>The drawings.</returns>
        /// <exception cref="McpException">Thrown when the app is not there, or was restarted.</exception>
        private List<CadRemoteDocument> Live(out CadApplication app)
        {
            CadApplication used = null;
            List<CadRemoteDocument> open = OnApp(a =>
            {
                used = a;
                return a.Documents.ToList();
            });
            app = used;
            return open;
        }

        /// <summary>
        /// Runs a request on the app. When it fails with the app's process gone (the user closed OpenCAD2D: a pipe that is not
        /// there, a connection lost) the app is dropped, with the drawing chosen, and the app is looked for again; whatever is found
        /// is not the app this server worked with, so the call is refused, saying so, and the next call works on the new one. A
        /// refusal of an app that is still running (it is busy) is the answer as it is, and the drawing chosen is kept. A server
        /// started with <c>--pid</c> is for that process alone and does not look again.
        /// </summary>
        /// <typeparam name="T">The type of the answer.</typeparam>
        /// <param name="work">The request.</param>
        /// <returns>What the request gives.</returns>
        /// <exception cref="McpException">Thrown when the app was restarted or is not there.</exception>
        private T OnApp<T>(Func<CadApplication, T> work)
        {
            CadApplication app = App();

            try
            {
                return work(app);
            }
            catch (CadRemoteException)
                when (Options.ProcessId == 0 && !IsRunning(app.Running.ProcessId, app.Running.Instance.ProcessStarted))
            {
                int gone = app.Running.ProcessId;
                Snapshots.ReleaseAll();
                app.Dispose();
                _app = null;
                _chosen = null;
                _restartedFrom = gone;
                App();
                throw;
            }
        }

        /// <summary>
        /// Whether the process is still the app that was found: there, not exited, and started when the app's file said it did
        /// (to the clock's second or two, as discovery takes it). Another process that took the id after the app closed, one
        /// that started at another time, or a process that cannot be looked at, is not the app.
        /// </summary>
        /// <param name="processId">The id of the app's process.</param>
        /// <param name="announced">When the app's file says its process started, in UTC; <see cref="DateTime.MinValue"/> for a file that does not say, which is judged by the id alone.</param>
        /// <returns>Whether the app is still running.</returns>
        internal static bool IsRunning(int processId, DateTime announced)
        {
            try
            {
                using (Process process = Process.GetProcessById(processId))
                {
                    return !process.HasExited
                        && (
                            announced == DateTime.MinValue
                            || RemoteInstance.StartedTogether(process.StartTime.ToUniversalTime(), announced)
                        );
                }
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            catch (Win32Exception)
            {
                return false;
            }
        }

        private CadApplication App()
        {
            if (_app != null)
            {
                return _app;
            }

            IReadOnlyList<CadRunningApp> running =
                Options.RemoteFolder == null
                    ? CadApplication.GetRunning()
                    : CadApplication.GetRunning(Options.RemoteFolder);
            CadRunningApp chosen =
                Options.ProcessId == 0
                    ? running.FirstOrDefault()
                    : running.FirstOrDefault(a => a.ProcessId == Options.ProcessId);

            if (chosen == null)
            {
                throw new McpException(
                    Options.ProcessId == 0
                        ? "No OpenCAD2D is running. Start the app, check that it allows other programs to connect, and call the tool again."
                        : "No OpenCAD2D with the process id " + Options.ProcessId + " is running."
                );
            }

            _app = new CadApplication(chosen);

            if (_restartedFrom != 0)
            {
                int was = _restartedFrom;
                _restartedFrom = 0;
                throw new McpException(
                    "OpenCAD2D was restarted: the process "
                        + was
                        + " this server worked with is gone, and the app is now process "
                        + chosen.ProcessId
                        + ". The drawing chosen before is not there: open it again with open_drawing, then call the tool again."
                );
            }
            return _app;
        }

        /// <summary>Closes the connection to the app and the open file; the app keeps its drawings.</summary>
        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                Snapshots.ReleaseAll();
                _file?.Dispose();
                _file = null;
                _app?.Dispose();
                _app = null;
            }
        }
    }
}
