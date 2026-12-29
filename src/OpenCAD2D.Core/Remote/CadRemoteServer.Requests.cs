using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>The requests the server answers.</summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>How long the server waits between looks at a command it is waiting to end, in milliseconds.</summary>
        private const int CommandPoll = 20;

        /// <summary>How long a request waits for the one before it before it looks whether that one is a pick, in milliseconds.</summary>
        private const int PickLook = 50;

        // A request refused for a reason the client is told in words: not a fault of the app, so not logged as one.
        private sealed class Refusal : Exception
        {
            public Refusal(string message, bool cancelled = false)
                : base(message)
            {
                Cancelled = cancelled;
            }

            // The user ended a pick: the client is told so, apart from a failure.
            public bool Cancelled { get; }
        }

        // Set while a request waits for the user to pick: any other request is refused as busy until the pick ends.
        private volatile bool _picking;

        private sealed class Known
        {
            public int Id;
            public WeakReference<CadDocument> Document;
            public string Name;

            // The length of the command line's history as a program's command was left waiting; -1 where none was. While it
            // is the same, nothing has been typed or picked there since, and the command waiting is still the program's.
            public int LeftWaiting = -1;
        }

        // The drawings the server has given an id: touched only on the dispatcher's thread.
        // ConditionalWeakTable + WeakReference let closed drawings be collected while keeping their id and name.
        private readonly ConditionalWeakTable<CadDocument, Known> _ids = new ConditionalWeakTable<CadDocument, Known>();
        private readonly Dictionary<int, Known> _known = new Dictionary<int, Known>();
        private int _lastId;

        // A work a client watches, by the name it gave its request: how far its meters are, and whether it asked it to stop.
        private sealed class Watched
        {
            private volatile bool _stop;
            private volatile bool _heard;
            private volatile int _percent = -1;

            /// <summary>Gets whether the work was told to stop, so that it stopped or is stopping.</summary>
            public bool Stopped => _heard;

            public int Percent => _percent;

            public void Stop() => _stop = true;

            /// <summary>Whether to stop, asked by the work itself.</summary>
            public bool Asked()
            {
                bool stop = _stop;
                _heard |= stop;
                return stop;
            }

            public void Tell(int percent) => _percent = percent;
        }

        // The works watched now, which another connection of the same client asks of while they go on.
        private readonly ConcurrentDictionary<string, Watched> _watched = new ConcurrentDictionary<string, Watched>(
            StringComparer.Ordinal
        );

        // Answered with no lock and no dispatch, while the window's thread does the work asked about.
        private JsonObject Work(JsonObject request)
        {
            var answer = new JsonObject();

            if (request.GetString("work") is string name && _watched.TryGetValue(name, out Watched work))
            {
                if (request.GetBool("stop"))
                {
                    work.Stop();
                }

                answer.Set("percent", (long)work.Percent);
            }

            return answer;
        }

        // A request that names a work is watched while it is done, and its answer says where it was stopped.
        private JsonObject Answer(Connection connection, JsonObject request, string token)
        {
            string name = request.GetString("op") == RemoteOps.Work ? null : request.GetString("work");

            if (string.IsNullOrEmpty(name))
            {
                return AnswerRequest(connection, request, token);
            }

            var work = new Watched();
            _watched[name] = work;
            connection.Work = work;

            try
            {
                JsonObject answer = AnswerRequest(connection, request, token);
                return work.Stopped ? answer.Set("stopped", true) : answer;
            }
            finally
            {
                connection.Work = null;
                _watched.TryRemove(name, out _);
            }
        }

        // What the servers of shares did not answer while this thread's request was done, told with its answer.
        [ThreadStatic]
        private static List<string> _silent;

        private JsonObject AnswerRequest(Connection connection, JsonObject request, string token)
        {
            var silent = new List<string>();
            _silent = silent;
            JsonObject answer = AnswerHeard(connection, request, token);

            lock (silent)
            {
                return silent.Count == 0 ? answer : answer.Set("warning", string.Join(" ", silent));
            }
        }

        private JsonObject AnswerHeard(Connection connection, JsonObject request, string token)
        {
            long id = request.GetLong("id");
            string op = request.GetString("op");

            // Which drawings had changes not saved before a command's text was typed, so that its answer, a failure's too,
            // tells of another it changes.
            var changes = new Dictionary<CadDocument, bool>();

            try
            {
                JsonObject answer;

                // A request of a run holds up no other client and is held up by none: a question waits for the user, as long as
                // they like, with no lock taken, and the rest are one dispatch each.
                if (op == RemoteOps.ToolSetting || op == RemoteOps.SetToolSetting)
                {
                    // The settings of a tool are read and set without the dispatcher: a snap's finder or a command may ask while
                    // the window's thread waits for it, or is busy.
                    answer = ToolSettingRequest(op, request, token);
                }
                else if (op == RemoteOps.Work)
                {
                    answer = Work(request);
                }
                else if (op == RemoteOps.Events)
                {
                    // The log is read under its own lock: a poll is not held up by another request, a dialog or a pick.
                    answer = Events(request);
                }
                else if (op == RemoteOps.Hello && _forTools)
                {
                    // A tool's first request: it is answered with no dispatch, so that a tool started while the window's thread waits
                    // for its first answer (a point typed after the keyword of its snap) can start. Uses the cached title instead of
                    // reading _host.Title off the dispatcher thread.
                    answer = Hello(_title);
                }
                else if (op == RemoteOps.Ask)
                {
                    answer = RunAsk(request, token);
                }
                else if (op == RemoteOps.Feed)
                {
                    answer = RunFeed(request, token);
                }
                else if (IsRunOp(op) || request.Get("run") != null)
                {
                    answer = RunRequest(connection, op, request, token);
                }
                else
                {
                    // A dialog modal to the whole app is up (a routine waits in start_dialog): a new request is refused at once, as
                    // the work could open a window over it and the user may take as long as they like. A run going on is not
                    // asked: its polls and its deadline go on.
                    RefuseWhileDialogIsUp();

                    // One request at a time for the whole app: a second client waits here for the first, unless the first waits
                    // for the user to pick, which can take as long as the user likes: it is told the app is busy instead.
                    while (!Monitor.TryEnter(_requests, PickLook))
                    {
                        // A request that waited here while the dialog came up is refused too, not run after the first lets go.
                        RefuseWhileDialogIsUp();

                        if (_picking)
                        {
                            throw new Refusal(
                                "OpenCAD2D is busy: it is waiting for the user to pick in a drawing, for a program that asked it to. Try again when the pick is done."
                            );
                        }

                        if (_stopping)
                        {
                            throw new Refusal("OpenCAD2D is shutting down.");
                        }

                        RefuseWhereCancelled(connection);
                    }

                    try
                    {
                        RefuseWhileDialogIsUp();
                        // The turn may be had with no look in the wait above: the question about a dialog waits on the
                        // window's thread for the work before.
                        RefuseWhereCancelled(connection);
                        _working = connection;
                        answer =
                            op == RemoteOps.Command ? RunCommand(request, changes)
                            : op == RemoteOps.Pick ? RunPick(request)
                            : Dispatch(() => Execute(op, request, connection));
                    }
                    finally
                    {
                        _working = null;
                        Monitor.Exit(_requests);
                    }
                }

                return answer.Set("id", id).Set("ok", true);
            }
            catch (Refusal refusal)
            {
                return WithModified(Failure(id, refusal.Message, refusal.Cancelled), request, token, changes);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("CadRemoteServer: the request " + op + " failed.", ex);
                NoteFailure(op, ex);
                return WithModified(
                    Failure(id, "OpenCAD2D could not do the request " + op + ": " + ex.Message),
                    request,
                    token,
                    changes
                );
            }
        }

        /// <summary>
        /// Tells with the answer of a request that failed what the other answers tell: whether the drawing it names, or the
        /// drawing of its run, has changes not saved, which what was done before it failed may have changed, and which other
        /// drawings a command's text changed.
        /// </summary>
        private JsonObject WithModified(
            JsonObject failure,
            JsonObject request,
            string token,
            Dictionary<CadDocument, bool> changes
        )
        {
            if (request.Get("doc") == null && request.Get("run") == null && changes.Count == 0)
            {
                return failure;
            }

            try
            {
                Dispatch(() =>
                {
                    long run = request.GetLong("run", -1);

                    if (request.Get("doc") != null)
                    {
                        TellModified(failure, request.GetLong("doc", -1));
                    }
                    else if (
                        // A run that has ended too: Esc takes its changes back before the refusal is told.
                        run > 0
                        && run <= int.MaxValue
                        && _runs.TryGetValue((int)run, out RunEntry entry)
                        && SameToken(entry.Token, token)
                    )
                    {
                        TellModified(failure.Set("doc", (long)entry.DocumentId), entry.DocumentId);
                    }

                    // The drawing the request names is told above.
                    long named = request.GetLong("doc", -1);
                    JsonArray others = ChangedSince(changes, open => IdOf(open) != named);

                    if (others.Count > 0)
                    {
                        failure.Set("others", others);
                    }

                    return 0;
                });
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                // An app that is closing: the failure is told as it is.
            }

            return failure;
        }

        /// <summary>Adds to an answer whether the drawing of an id has changes not saved, where it is still open.</summary>
        private void TellModified(JsonObject answer, long id)
        {
            if (
                id > 0
                && id <= int.MaxValue
                && _known.TryGetValue((int)id, out Known known)
                && known.Document.TryGetTarget(out CadDocument document)
                && _host.Documents.Contains(document)
            )
            {
                answer.Set("modified", document.IsModified);
            }
        }

        /// <summary>Adds to an answer of a run the id of the run's drawing, which its request did not name, and whether it has changes not saved.</summary>
        private JsonObject TellRunDrawing(JsonObject answer, CadDocument document)
        {
            if (_host.Documents.Contains(document))
            {
                answer.Set("doc", (long)IdOf(document)).Set("modified", document.IsModified);
            }

            return answer;
        }

        private static JsonObject Failure(long id, string message, bool cancelled = false)
        {
            JsonObject failure = new JsonObject().Set("id", id).Set("ok", false).Set("error", message);
            return cancelled ? failure.Set("cancelled", true) : failure;
        }

        /// <summary>The refusal of a request made while a dialog modal to the whole app is up.</summary>
        // A request cancelled while it waited for another program's work is not done.
        private static void RefuseWhereCancelled(Connection connection)
        {
            if (connection.Work?.Asked() == true)
            {
                throw new Refusal("The request was cancelled.", true);
            }
        }

        private const string DialogBusy = "OpenCAD2D is busy: a dialog is open in the app. Close it and try again.";

        /// <summary>Refuses the request where a dialog modal to the whole app is up, when the host can say so (<see cref="ICadRemoteDialogs"/>).</summary>
        private void RefuseWhileDialogIsUp()
        {
            if (_host is ICadRemoteDialogs dialogs && Dispatch(() => dialogs.IsDialogUp))
            {
                throw new Refusal(DialogBusy);
            }
        }

        /// <summary>Whether this thread is doing a program's request now, which nothing modal is to stop.</summary>
        [ThreadStatic]
        internal static bool IsServing;

        // The client whose request this thread is doing, one of those done one at a time.
        [ThreadStatic]
        private static Connection _working;

        /// <summary>Runs a function on the dispatcher's thread, an exception it throws thrown again on this one.</summary>
        private T Dispatch<T>(Func<T> work)
        {
            T result = default(T);
            Exception failure = null;
            bool ran = false;
            Connection client = _working;
            List<string> silent = _silent;
            _dispatcher.Invoke(() =>
            {
                // A request done while a dialog of another's work is up is done inside that work, on its thread: what was
                // set for that one is put back after.
                bool serving = IsServing;
                Func<bool> stop = CadProgress.StopAsked;
                Action<int> told = CadProgress.Told;

                try
                {
                    ran = true;

                    // A drawing the host listed since the last request is listened to before the work runs, and one the work makes after it.
                    _events.Sync();
                    IsServing = true;

                    // A long work done for a client that goes away, or that asks it to, stops.
                    if (client != null)
                    {
                        Watched watched = client.Work;
                        CadProgress.StopAsked = () => CadRemotePipe.IsGone(client.Pipe) || watched?.Asked() == true;
                        CadProgress.Told = watched == null ? (Action<int>)null : watched.Tell;
                    }

                    using (CadShareProbe.Listen(silent))
                    {
                        result = work();
                    }

                    _events.Sync();
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    failure = ex;
                }
                finally
                {
                    IsServing = serving;
                    CadProgress.StopAsked = stop;
                    CadProgress.Told = told;
                }
            });

            if (!ran)
            {
                throw new Refusal("OpenCAD2D is shutting down.");
            }

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }

            return result;
        }

        /// <summary>The first line of an exception's message, without trailing carriage return or the framework's parameter-name line.</summary>
        private static string FirstLine(Exception exception)
        {
            string message = exception.Message ?? string.Empty;
            int end = message.IndexOfAny(new[] { '\r', '\n' });
            return end < 0 ? message : message.Substring(0, end);
        }

        private static JsonObject Hello(string title) =>
            new JsonObject()
                .Set("protocol", (long)RemoteOps.Version)
                .Set("processId", (long)System.Diagnostics.Process.GetCurrentProcess().Id)
                .Set("title", title ?? string.Empty)
                .Set("features", new JsonArray(RemoteFeatures.All));

        /// <summary>
        /// Does a request, and tells with its answer whether the drawing it names has changes not saved, where the answer gives
        /// no drawing: an undo, a variable or a current layer set changes that too.
        /// </summary>
        private JsonObject Execute(string op, JsonObject request, Connection connection = null)
        {
            JsonObject answer = Perform(op, request, connection);

            if (answer.Get("document") == null)
            {
                TellModified(answer, request.GetLong("doc", -1));
            }

            return answer;
        }

        private JsonObject Perform(string op, JsonObject request, Connection connection)
        {
            ForgetClosedSnapshots();

            switch (op)
            {
                case RemoteOps.Hello:
                    _title = _host.Title ?? string.Empty;
                    return Hello(_title);
                case RemoteOps.Documents:
                    return new JsonObject().Set("documents", Documents());
                case RemoteOps.Open:
                    return Opened(request.GetString("path"), request.GetBool("recover"));
                case RemoteOps.New:
                    return Shown(Made(request.GetString("template")));
                case RemoteOps.Activate:
                    CadDocument toShow = Find(request);
                    _host.Activate(toShow);
                    return Shown(toShow);
                case RemoteOps.Get:
                    return Get(Find(request), request.GetArray("handles"));
                case RemoteOps.Query:
                    return Query(Find(request), request);
                case RemoteOps.Selected:
                    return Selected(Find(request), request.GetBool("handlesOnly"));
                case RemoteOps.Select:
                    return Select(Find(request), request.GetArray("handles"));
                case RemoteOps.Commit:
                    return Commit(Find(request), request);
                case RemoteOps.Save:
                    return Save(Find(request));
                case RemoteOps.SaveAs:
                    return SaveAs(Find(request), request);
                case RemoteOps.TextStyles:
                    return TextStyles(Find(request));
                case RemoteOps.DimStyles:
                    return DimStyles(Find(request));
                case RemoteOps.Blocks:
                    return Blocks(Find(request));
                case RemoteOps.Close:
                    return Close(Find(request), request.GetBool("discard"));
                case RemoteOps.Layers:
                    return Layers(Find(request));
                case RemoteOps.CurrentLayer:
                    return CurrentLayer(Find(request), request.GetString("name"));
                case RemoteOps.AnnotationStyles:
                    return AnnotationStyles(Find(request), TextMember(request, "kind"));
                case RemoteOps.LayoutDetails:
                    return LayoutDetails(Find(request));
                case RemoteOps.LinetypeDetails:
                    return LinetypeDetails(Find(request));
                case RemoteOps.BlockSummaries:
                    return BlockSummaries(Find(request));
                case RemoteOps.Linetypes:
                    return Linetypes(Find(request));
                case RemoteOps.TableNames:
                    return TableNames(Find(request));
                case RemoteOps.CurrentDimStyle:
                    return CurrentDimStyle(Find(request), request.GetString("name"));
                case RemoteOps.Export:
                    return Export(Find(request), request);
                case RemoteOps.Layouts:
                    return Layouts(Find(request));
                case RemoteOps.CurrentLayout:
                    return CurrentLayout(Find(request), request.GetString("name"));
                case RemoteOps.Extents:
                    return Extents(Find(request));
                case RemoteOps.Zoom:
                    return Zoom(Find(request), request);
                case RemoteOps.Pan:
                    return Pan(Find(request), request);
                case RemoteOps.Regen:
                    return Regen(Find(request));
                case RemoteOps.View:
                    return View(Find(request), request);
                case RemoteOps.NamedViews:
                    return NamedViews(Find(request));
                case RemoteOps.SaveView:
                case RemoteOps.RestoreView:
                case RemoteOps.DeleteView:
                    return NamedView(Find(request), op, request.GetString("name"));
                case RemoteOps.Variable:
                    return Variable(Find(request), request);
                case RemoteOps.SelectArea:
                    return SelectArea(Find(request), request);
                case RemoteOps.Bounds:
                    return Bounds(Find(request), request);
                case RemoteOps.Overlaps:
                    return Overlaps(Find(request), request);
                case RemoteOps.Database:
                    return DatabaseText(Find(request));
                case RemoteOps.Measure:
                    return Measure(Find(request), request);
                case RemoteOps.MeasureLeader:
                    return MeasureLeader(Find(request), request);
                case RemoteOps.FreeSpace:
                    return FreeSpace(Find(request), request);
                case RemoteOps.Fits:
                    return Fits(Find(request), request);
                case RemoteOps.CheckStandard:
                    return CheckStandard(Find(request), request);
                case RemoteOps.CadStandards:
                    return CadStandardsOf(Find(request), request);
                case RemoteOps.Snapshot:
                    return TakeSnapshot(Find(request));
                case RemoteOps.Reset:
                    return ResetToSnapshot(Find(request), request);
                case RemoteOps.ReleaseSnapshot:
                    return ReleaseSnapshot(request);
                case RemoteOps.Make:
                    return Make(Find(request), request);
                case RemoteOps.FeedSelection:
                    return FeedSelection(Find(request), request);
                case RemoteOps.Properties:
                    return PropertiesOf(Find(request), request);
                case RemoteOps.SelectGeometry:
                    return SelectGeometry(Find(request), request);
                case RemoteOps.List:
                    return ListOf(Find(request), request);
                case RemoteOps.Sheets:
                    return Sheets(Find(request), request);
                case RemoteOps.ObjectsShallow:
                    return ObjectsShallow(Find(request), request.GetArray("handles"));
                case RemoteOps.Block:
                    return BlockPage(Find(request), request);
                case RemoteOps.Find:
                    return FindRows(Find(request), request);
                case RemoteOps.RenderPng:
                    return RenderPng(Find(request), request);
                case RemoteOps.PlotPdf:
                    return PlotPdf(Find(request), request);
                case RemoteOps.PublishPdf:
                    return PublishPdf(Find(request), request);
                case RemoteOps.ExportSvg:
                    return ExportSvg(Find(request), request);
                case RemoteOps.SaveCopy:
                    return SaveCopy(Find(request), request);
                case RemoteOps.Audit:
                    return Audit(Find(request));
                case RemoteOps.Timings:
                    return Timings(Find(request), request);
                case RemoteOps.Undo:
                    return UndoOrRedo(Find(request), request, false);
                case RemoteOps.Redo:
                    return UndoOrRedo(Find(request), request, true);
                case RemoteOps.UndoGroup:
                    return UndoGroupOf(connection, Find(request), request);
                case RemoteOps.DryRun:
                    return DryRunOf(connection, null, Find(request), request);
                default:
                    return OtherRequest(op, request);
            }
        }

        // ---- The drawings and their ids ------------------------------------------------------------------------------

        /// <summary>The id of a drawing: given the first time it is seen, in the order of the host's list for drawings seen together.</summary>
        private int IdOf(CadDocument document)
        {
            if (!_ids.TryGetValue(document, out Known known))
            {
                int id = ++_lastId;
                known = new Known
                {
                    Id = id,
                    Document = new WeakReference<CadDocument>(document),
                    Name = document.Title,
                };
                _ids.Add(document, known);
                _known[id] = known;
                return id;
            }

            known.Name = document.Title;
            return known.Id;
        }

        private JsonObject Info(CadDocument document)
        {
            CadDocument active = _host.ActiveDocument;
            JsonObject info = new JsonObject()
                .Set("id", (long)IdOf(document))
                .Set("name", document.Title)
                .Set(
                    "path",
                    document.HasFile && Path.IsPathRooted(document.FileName) ? document.FileName : string.Empty
                )
                .Set("active", ReferenceEquals(document, active))
                .Set("modified", document.IsModified)
                .Set(
                    "readOnlyReason",
                    document.IsReadOnly ? document.ReadOnlyReason ?? CadDrawingLock.WriteProtected : string.Empty
                );

            // Left out where the file was read whole, so that the answer is as it was.
            if (document.ReadLosses.Count > 0)
            {
                var losses = new JsonArray();

                foreach (string line in document.ReadLosses)
                {
                    losses.Add(line);
                }

                info.Set("readLosses", losses);
            }

            return info;
        }

        private JsonArray Documents()
        {
            // Drawings met for the first time are given their ids by name, so that two runs of a test give the same ids.
            foreach (
                CadDocument document in _host
                    .Documents.Where(d => !_ids.TryGetValue(d, out _))
                    .OrderBy(d => d.Title, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.Title, StringComparer.Ordinal)
                    .ThenBy(d => d.FileName ?? string.Empty, StringComparer.Ordinal)
                    .ToList()
            )
            {
                IdOf(document);
            }

            var list = new JsonArray();

            foreach (CadDocument document in _host.Documents.OrderBy(IdOf))
            {
                list.Add(Info(document));
            }

            return list;
        }

        private JsonObject Shown(CadDocument document)
        {
            IdOf(document);
            return new JsonObject().Set("document", Info(document));
        }

        // With recover a damaged file is opened as what can be read of it, and the answer says what was found of it.
        private JsonObject Opened(string path, bool recover)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new Refusal("Open needs the path of a file.");
            }

            CadDocument document;
            DxfRepairReport report = null;

            try
            {
                document = (
                    recover && _host is ICadRemoteRecoveringHost recovering
                        ? recovering.OpenRecovering(path, out report)
                        : _host.Open(path)
                ) ?? throw new Refusal("OpenCAD2D could not open " + path + ".");
            }
            catch (InvalidOperationException ex)
            {
                throw new Refusal(ex.Message);
            }

            JsonObject answer = Shown(document);

            if (report != null)
            {
                var messages = new JsonArray();

                foreach (DxfRepair repair in CadRecovery.Told(report))
                {
                    messages.Add(repair.Message);
                }

                answer
                    .Set("recovered", true)
                    .Set("found", (long)report.Count)
                    .Set("fixed", (long)report.FixedCount)
                    .Set("messages", messages);
            }

            return answer;
        }

        private CadDocument Made(string template)
        {
            try
            {
                return _host.New(template) ?? throw new Refusal("OpenCAD2D could not start a new drawing.");
            }
            catch (InvalidOperationException ex)
            {
                throw new Refusal(ex.Message);
            }
        }

        /// <summary>The drawing a request names by its id: refused when the app never had it, and when it was closed meanwhile.</summary>
        private CadDocument Find(JsonObject request)
        {
            long id = request.GetLong("doc", -1);

            if (id < 1 || id > int.MaxValue || !_known.TryGetValue((int)id, out Known known))
            {
                throw new Refusal("OpenCAD2D has no drawing with the id " + id + ".");
            }

            if (!known.Document.TryGetTarget(out CadDocument document) || !_host.Documents.Contains(document))
            {
                known.Document.SetTarget(null);
                ForgetClosedSnapshots();
                throw new Refusal("The drawing " + known.Name + " is no longer open.");
            }

            known.Name = document.Title;
            document.EnsureReferenceStyles();
            return document;
        }

        // ---- Save ----------------------------------------------------------------------------------------------------

        private JsonObject Save(CadDocument document)
        {
            if (document.RefuseIfDryRun(out string dryRun))
            {
                throw new Refusal(dryRun);
            }

            RefuseIfBusyUnlessRunOwns(document, "The drawing was not saved.");

            if (!document.HasFile)
            {
                throw new Refusal("The drawing " + document.Title + " has no file yet: use SaveAs.");
            }

            if (document.NeedsSaveAs)
            {
                throw new Refusal("The drawing " + document.Title + " was opened from a DXF of R12: use SaveAs.");
            }

            try
            {
                _host.Save(document);
            }
            catch (Exception ex)
                when (ex is InvalidOperationException || ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new Refusal("The drawing " + document.Title + " could not be saved: " + ex.Message);
            }

            return Shown(document);
        }

        private JsonObject SaveAs(CadDocument document, JsonObject request)
        {
            if (document.RefuseIfDryRun(out string dryRun))
            {
                throw new Refusal(dryRun);
            }

            RefuseIfBusyUnlessRunOwns(document, "The drawing was not saved.");
            string path = request.GetString("path");
            string full = ValidateFullPath(path, ".dxf", "SaveAs needs the path of a file.");
            RefuseOverRecovered(document, full);
            CheckNotOtherOpenDrawing(document, full);

            try
            {
                _host.SaveAs(document, full, request.GetString("version"));
            }
            catch (Exception ex)
                when (ex is InvalidOperationException
                    || ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                )
            {
                throw new Refusal("The drawing " + document.Title + " could not be saved: " + FirstLine(ex));
            }

            return Shown(document);
        }

        // ---- Close ---------------------------------------------------------------------------------------------------

        /// <summary>
        /// Closes a drawing without asking and without saving. Refused, before anything changes, where the drawing has changes
        /// not saved and <paramref name="discard"/> is not set, and where a command runs in it or a routine waits for the
        /// user, whose Esc the close would have to press for them.
        /// </summary>
        private JsonObject Close(CadDocument document, bool discard)
        {
            CadCommandSession session = _host.SessionOf(document);
            RefuseIfBusy(document, session, "Nothing was closed.");

            // Unsaved-changes check and IsLispWaiting check (BusyWith does not cover IsLispWaiting).
            string refusal = CadDocuments.CloseRefusal(document, session, discard);

            if (refusal != null)
            {
                throw new Refusal(refusal);
            }

            _host.Close(document);

            if (_ids.TryGetValue(document, out Known closed))
            {
                closed.Document.SetTarget(null);
            }

            ForgetClosedSnapshots();
            return new JsonObject();
        }

        // ---- Commands ------------------------------------------------------------------------------------------------

        /// <summary>
        /// Types the text and waits for the command to end. The typing is one dispatch; the waiting is a look now and then,
        /// each its own dispatch, so that the thread of the drawings is free for the user, who may be the one to answer the
        /// command's prompt.
        /// </summary>
        private JsonObject RunCommand(JsonObject request, Dictionary<CadDocument, bool> changes)
        {
            string text = request.GetString("text") ?? string.Empty;
            long timeout = Math.Max(0, request.GetLong("timeout", 30000));
            CadCommandSession session = null;
            CadDocument target = null;
            int before = 0;

            // The drawing a script of the text went on in (OPEN, NEW, CLOSE), and how long each command line was before the text.
            CadDocument followed = null;
            CadCommandSession follows = null;
            var lengths = new Dictionary<CadDocument, int>();

            // A client that has the command's whole script (the MCP server) asks for no line to be typed once the command has ended:
            // a word typed with no command running starts one.
            bool strict = request.GetBool("strict");
            bool continuing = request.GetBool("continuing");

            // A client that picks the command's objects itself (the MCP server) asks that the user's selection is not taken as them.
            bool ignoreSelection = request.GetBool("ignoreSelection");
            int skipped = 0;

            Dispatch(() =>
            {
                CadDocument document = Find(request);
                target = document;

                if (document.IsDryRun)
                {
                    document.LastDryRunRefusal = null;
                }

                session = _host.SessionOf(document);
                before = session.History.Count;

                // The client looked before it sent this, and a command may have started since: a script that starts a command is
                // refused here, in the dispatch that would type it, whose first line would be an answer to the user's command.
                // So is any text for a command of the user waiting in a drawing that is not shown, which the program cannot
                // see. Both before the drawing is shown.
                if (!continuing && Lines(text).FirstOrDefault() is string first && first != EscapeLine)
                {
                    bool hidden =
                        !ReferenceEquals(document, _host.ActiveDocument)
                        && (session.IsRunning || session.IsLispWaiting)
                        && !(_ids.TryGetValue(document, out Known left) && left.LeftWaiting == before);

                    if (hidden || (strict && session.IsRunning))
                    {
                        throw new Refusal(BusyWordsOf(session, "Nothing was typed."));
                    }
                }

                if (!ReferenceEquals(document, _host.ActiveDocument))
                {
                    _host.Activate(document);
                }

                foreach (CadDocument open in _host.Documents)
                {
                    lengths[open] = _host.SessionOf(open).History.Count;
                    changes[open] = open.IsModified;
                }

                int index = 0;
                int stops = session.Progress.Cancels;

                foreach (string line in Lines(text))
                {
                    // Esc stopped a work of a line before: the rest of the text is dropped with it, as of a cancelled line.
                    if (session.Progress.Cancels != stops)
                    {
                        break;
                    }

                    bool starts = index++ == 0 && !continuing;

                    if (strict && !starts && !session.IsRunning && line != EscapeLine)
                    {
                        skipped++;
                        continue;
                    }

                    // The Esc key, as a line of its own, ends the command running, and what it was nested in, as ^C^C does: one Esc
                    // alone only takes -LAYER back from a nested prompt to its option prompt, which a program that cancels does not mean.
                    if (line == EscapeLine)
                    {
                        session.EndCommands(CadEndReason.Cancel);
                    }
                    else
                    {
                        // What a program types answers the command as a script's lines do: Recent Input does not keep it.
                        session.FeedForProgram(() =>
                        {
                            if (ignoreSelection)
                            {
                                return session.WithoutPreSelection(() =>
                                {
                                    _host.Type(document, line);
                                    return true;
                                });
                            }

                            _host.Type(document, line);
                            return true;
                        });
                    }

                    if (document.IsDryRun && document.LastDryRunRefusal != null)
                    {
                        string refused = document.LastDryRunRefusal;

                        if (session.IsRunning)
                        {
                            session.EndCommands(CadEndReason.Cancel);
                        }

                        throw new Refusal(refused);
                    }
                }

                // A script the text started may have gone on in another drawing: the answer is waited for and read there too.
                if (_host.ActiveDocument is CadDocument shown && !ReferenceEquals(shown, document))
                {
                    followed = shown;
                    follows = _host.SessionOf(shown);
                }

                return 0;
            });

            DateTime end = Deadline(timeout);
            CadCommandSession waitedFor = follows ?? session;

            while (Dispatch(() => waitedFor.IsRunning) && DateTime.UtcNow < end && !_stopping)
            {
                Thread.Sleep(CommandPoll);
            }

            JsonArray output = null;
            bool running = false;
            JsonObject documentEntry = null;
            JsonArray others = null;
            Dispatch(() =>
            {
                if (target != null && target.IsDryRun && target.LastDryRunRefusal != null)
                {
                    string refused = target.LastDryRunRefusal;

                    if (session.IsRunning)
                    {
                        session.EndCommands(CadEndReason.Cancel);
                    }

                    throw new Refusal(refused);
                }

                running = waitedFor.IsRunning;
                output = OutputSince(session, before, running && follows == null);

                if (follows != null)
                {
                    // What a script wrote in the drawings it went through, the one it ended in last, with its prompt.
                    foreach (CadDocument open in _host.Documents)
                    {
                        if (ReferenceEquals(open, target) || ReferenceEquals(open, followed))
                        {
                            continue;
                        }

                        lengths.TryGetValue(open, out int length);

                        foreach (object line in OutputSince(_host.SessionOf(open), length, false))
                        {
                            output.Add(line);
                        }
                    }

                    lengths.TryGetValue(followed, out int from);

                    foreach (object line in OutputSince(follows, from, running))
                    {
                        output.Add(line);
                    }
                }

                // Kept for each drawing by its own command line: a script leaves its command waiting in the drawing it went on in.
                NoteLeftWaiting(target, session);
                NoteLeftWaiting(followed, follows);

                if (target != null && _host.Documents.Contains(target))
                {
                    documentEntry = Info(target);
                }

                others = ChangedSince(changes, open => !ReferenceEquals(open, target));

                return 0;
            });
            JsonObject answer = new JsonObject().Set("completed", !running).Set("output", output);

            if (documentEntry != null)
            {
                answer.Set("document", documentEntry);
            }

            if (others.Count > 0)
            {
                answer.Set("others", others);
            }

            return skipped == 0 ? answer : answer.Set("skipped", (long)skipped);
        }

        // The open drawings wanted whose changes not saved are not as noted before a command's text, in the app's order.
        private JsonArray ChangedSince(Dictionary<CadDocument, bool> before, Func<CadDocument, bool> wanted)
        {
            var others = new JsonArray();

            foreach (CadDocument open in _host.Documents)
            {
                if (before.TryGetValue(open, out bool was) && was != open.IsModified && wanted(open))
                {
                    others.Add(new JsonObject().Set("id", (long)IdOf(open)).Set("modified", open.IsModified));
                }
            }

            return others;
        }

        /// <summary>Notes on a drawing still open whether a program's text has left a command waiting in it.</summary>
        private void NoteLeftWaiting(CadDocument document, CadCommandSession session)
        {
            if (document != null && _host.Documents.Contains(document))
            {
                IdOf(document);
                _ids.TryGetValue(document, out Known known);
                known.LeftWaiting = session.IsRunning || session.IsLispWaiting ? session.History.Count : -1;
            }
        }

        /// <summary>The command-line history written since<paramref name="before"/>, plus the live prompt while a command is still waiting.</summary>
        private static JsonArray OutputSince(CadCommandSession session, int before, bool running)
        {
            var output = new JsonArray();

            for (int i = before; i < session.History.Count; i++)
            {
                output.Add(session.History[i]);
            }

            // A command left waiting shows its prompt on the command line, which the history does not hold yet.
            if (running && session.PromptText.Length > 0)
            {
                output.Add(session.PromptText);
            }

            return output;
        }

        /// <summary>The lines of the text to type: parted at line feeds, the last one dropped where the text ends with one.</summary>
        private static IEnumerable<string> Lines(string text)
        {
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int count = lines[lines.Length - 1].Length == 0 ? lines.Length - 1 : lines.Length;

            for (int i = 0; i < count; i++)
            {
                yield return lines[i];
            }
        }

        // ---- Selection -----------------------------------------------------------------------------------------------

        private JsonObject Selected(CadDocument document, bool handlesOnly)
        {
            if (handlesOnly)
            {
                var list = new JsonArray();

                foreach (
                    string handle in document
                        .Selection.Handles.OrderBy(HandleNumber)
                        .ThenBy(h => h, StringComparer.Ordinal)
                )
                {
                    DxfEntity entity = document.FindEntity(handle);

                    // Non-shallow Pack omits viewports (cannot clone into fragment.ModelSpace); match that set exactly.
                    if (entity != null && !entity.IsErased && !(entity is DxfViewport))
                    {
                        list.Add(entity.Handle);
                    }
                }

                return new JsonObject().Set("handles", list);
            }

            return PackByHandles(document, document.Selection.Handles);
        }

        /// <summary>Packs the live entities named by <paramref name="handles"/>, ordered by handle number then ordinally.</summary>
        private static JsonObject PackByHandles(CadDocument document, IEnumerable<string> handles)
        {
            var entities = new List<DxfEntity>();

            foreach (string handle in handles.OrderBy(HandleNumber).ThenBy(h => h, StringComparer.Ordinal))
            {
                DxfEntity entity = document.FindEntity(handle);

                if (entity != null && !entity.IsErased)
                {
                    entities.Add(entity);
                }
            }

            return Pack(document, entities);
        }

        private JsonObject Select(CadDocument document, JsonArray handles)
        {
            var wanted = new List<string>();

            foreach (object item in handles)
            {
                string handle = item as string;
                DxfEntity entity = handle == null ? null : document.FindEntity(handle);

                if (entity == null || entity.IsErased)
                {
                    throw new Refusal("The drawing " + document.Title + " has no object " + handle + ".");
                }

                wanted.Add(handle);
            }

            document.Selection.Set(wanted);
            return new JsonObject();
        }

        /// <summary>Computes a UTC deadline <paramref name="milliseconds"/> from now, clamped to <see cref="DateTime.MaxValue"/>.</summary>
        private static DateTime Deadline(long milliseconds)
        {
            DateTime now = DateTime.UtcNow;
            long maxMs = (DateTime.MaxValue.Ticks - now.Ticks) / TimeSpan.TicksPerMillisecond;
            return milliseconds >= maxMs ? DateTime.MaxValue : now.AddMilliseconds(milliseconds);
        }

        /// <summary>Clamps a 64-bit integer into the 32-bit signed range without wraparound.</summary>
        private static int ClampInt(long value) =>
            value > int.MaxValue ? int.MaxValue
            : value < int.MinValue ? int.MinValue
            : (int)value;

        /// <summary>A handle as an unsigned number, for ordering by the order the objects were made; the largest where it is not hexadecimal.</summary>
        private static ulong HandleNumber(string handle) =>
            ulong.TryParse(handle, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong number)
                ? number
                : ulong.MaxValue;
    }
}
