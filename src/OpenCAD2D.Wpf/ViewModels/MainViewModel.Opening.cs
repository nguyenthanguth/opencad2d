using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A drawing opened in the background: its file read and its display list and pick index made on a worker thread, so
    /// that the window answers while a drawing of a million entities is drawn, and shown once drawn. The worker has the
    /// document to itself until then: the window does not hold it, and the extensions are told of it and its fonts set on the
    /// window's thread between the reading and the drawing.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private Opening _opening;
        private readonly Queue<Opening> _waiting = new Queue<Opening>();
        private DelegateCommand _cancelOpeningCommand;

        internal Action<
            CadDocument,
            CadSpace,
            IProgress<double>,
            CancellationToken
        > PrepareOpeningDisplay { get; set; } =
            (document, space, progress, stop) => document.PrepareDisplay(space, progress, stop);

        /// <summary>What reads the file of an opening on its worker; a test keeps the document read.</summary>
        internal Func<string, IProgress<double>, CancellationToken, CadDocument> ReadOpening { get; set; } =
            (path, progress, stop) => CadDocument.Open(path, progress, stop);

        /// <summary>
        /// Gets or sets whether <see cref="Open(string)"/> opens a file in the background, as <see cref="OpenAsync(string)"/> does: false, the
        /// default, opens it before returning, as a test or a screenshot needs; the app's window sets it.
        /// </summary>
        public bool OpensInBackground { get; set; }

        /// <summary>Gets whether a drawing is opening in the background.</summary>
        public bool IsOpening => _opening != null;

        /// <summary>
        /// Gets how far the drawing opening in the background has got, as "Opening plan.dxf: drawing 45 %"; empty with none.
        /// The status bar shows it on its progress meter (<see cref="Progress"/>).
        /// </summary>
        public string OpeningText
        {
            get
            {
                Opening opening = _opening;

                if (opening == null)
                {
                    return string.Empty;
                }

                int percent = opening.Percent;
                string opened = System.IO.Path.GetFileName(opening.Path);
                return percent < 0
                    ? CadTexts.Format("ui.main.opening-reading", opened)
                    : CadTexts.Format("ui.main.opening-drawing", opened, percent);
            }
        }

        /// <summary>Gets the command that stops the drawing opening in the background, as Esc does.</summary>
        public ICommand CancelOpeningCommand =>
            _cancelOpeningCommand
            ?? (_cancelOpeningCommand = new DelegateCommand(_ => CancelOpening(), _ => IsOpening));

        /// <summary>
        /// Opens a DXF file in the background, or shows it again where it is open already, as <see cref="Open(string)"/> does, without
        /// holding the window's thread: the file is read and its display drawn on a worker thread, the status bar saying how
        /// far it has got (<see cref="OpeningText"/>), and the drawing is shown once drawn. The window answers meanwhile: the
        /// view shown pans and zooms, another drawing open is shown, and Esc stops the opening. A command typed or started
        /// meanwhile is not run, the command line saying why, so that none runs on a drawing half drawn. One drawing opens at
        /// a time: a file asked for meanwhile waits and opens, one after another, once the one opening is shown (the command line
        /// says so), and Esc stops those too. Call it on the window's thread, whose dispatcher shows the drawing.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <returns>True once the file is shown; false where it could not be read or was stopped.</returns>
        public Task<bool> OpenAsync(string path) => OpenAsync(path, false);

        /// <summary>As <see cref="OpenAsync(string)"/>, read-only where <paramref name="readOnly"/> is set.</summary>
        internal Task<bool> OpenAsync(string path, bool readOnly)
        {
            bool shown = Open(path, true, out Opening opening, readOnly);
            return opening != null ? opening.Done.Task : Task.FromResult(shown);
        }

        /// <summary>
        /// Stops the drawing opening in the background, as Esc does: the command line says so, and the drawing shown stays.
        /// </summary>
        /// <returns>Whether a drawing was opening.</returns>
        public bool CancelOpening()
        {
            Opening opening = _opening;

            if (opening == null)
            {
                return false;
            }

            opening.Cancel.Cancel();
            opening.Meter.Cancel();

            // Let go at once: the app may be ending, and the worker's read does not need the hold.
            opening.LetGo();

            // The files that wait behind it are stopped with it: Esc is meant for the whole drop.
            while (_waiting.Count > 0)
            {
                Opening next = _waiting.Dequeue();
                Say(CadTexts.Line("ui.main.opening-stopped", CadSettingsFile.FileNameOf(next.Path)));
                next.Done.SetResult(false);
                next.Dispose();
            }

            return true;
        }

        /// <summary>
        /// A command typed or started while a drawing opens in the background: not run, the command line saying why. Nothing
        /// is refused with none opening.
        /// </summary>
        private bool RefusedWhileOpening(string input)
        {
            Opening opening = _opening;

            if (opening == null)
            {
                return false;
            }

            string typed = (input ?? string.Empty).Trim();
            string file = System.IO.Path.GetFileName(opening.Path);
            Say(
                typed.Length > 0
                    ? CadTexts.Format("ui.main.not-run-still-opening", typed.ToUpperInvariant(), file)
                    : CadTexts.Format("ui.main.not-run-still-opening-2", file)
            );
            return true;
        }

        /// <summary>
        /// Starts opening a file in the background: read on a worker thread, its extensions told and its fonts set back on this
        /// thread, its display drawn on a worker thread again, then shown here.
        /// </summary>
        /// <returns>True where it has started, or the file was opening or waiting already, or now waits its turn behind the one opening.</returns>
        private bool StartOpening(string full, out Opening opening, bool readOnly)
        {
            Opening running = _opening;

            if (running != null)
            {
                opening = SamePath(running.Path, full) ? running : _waiting.FirstOrDefault(w => SamePath(w.Path, full));

                if (opening == null)
                {
                    // One drawing opens at a time: this one opens when the one opening is shown, so that a drop of several
                    // opens every one of them.
                    opening = new Opening(full, Dispatcher.CurrentDispatcher, RaiseOpening)
                    {
                        ReadOnly = readOnly,
                        Unasked = _openUnasked,
                    };
                    _waiting.Enqueue(opening);

                    if (FindOpen(full, out _) == null)
                    {
                        Say(
                            CadTexts.Format(
                                "ui.main.will-open-once-is-shown",
                                System.IO.Path.GetFileName(full),
                                System.IO.Path.GetFileName(running.Path)
                            )
                        );
                    }
                }

                return true;
            }

            opening = new Opening(full, Dispatcher.CurrentDispatcher, RaiseOpening)
            {
                ReadOnly = readOnly,
                Unasked = _openUnasked,
            };
            Begin(opening);
            return true;
        }

        /// <summary>Ends an opening with its result, and starts the one that waited behind it.</summary>
        private void Finish(Opening opening, bool shown)
        {
            // A hold no document took, as that of a file shown meanwhile, goes with the opening.
            opening.LetGo();
            opening.Done.SetResult(shown);
            opening.Dispose();
            OpenNext();
        }

        /// <summary>
        /// Starts the file that has waited longest, once none is opening; one already open by then is just shown, and the
        /// next is taken.
        /// </summary>
        private void OpenNext()
        {
            while (_opening == null && _waiting.Count > 0)
            {
                Opening next = _waiting.Dequeue();

                KnownFile open = FindOpen(next.Path, out _);

                if (open != null)
                {
                    Show(open);
                    NoteRecentFile(next.Path);
                    next.Done.SetResult(true);
                    next.Dispose();
                    continue;
                }

                Begin(next);
            }
        }

        /// <summary>Reads the file of an opening on a worker thread, as <see cref="StartOpening"/> says.</summary>
        private void Begin(Opening started)
        {
            string full = started.Path;
            started.Meter = Progress.Start(
                CadTexts.Format("ui.main.opening", System.IO.Path.GetFileName(full)),
                null,
                true
            );
            _opening = started;
            RaiseOpening();
            CancellationToken stop = started.Cancel.Token;

            bool readOnly = started.ReadOnly;

            // The file is held, then read: a file another holds is not read before the question about it. Both on the worker,
            // as a share that is slow to answer would hold the window's thread.
            bool locks = LocksFiles && !readOnly && !started.Recover;
            Task.Run(
                    () =>
                    {
                        if (started.Recover)
                        {
                            var recovered =
                                RecoverOpening != null
                                    ? RecoverOpening(full, stop)
                                    : Recover(full, started.Reading, stop);
                            started.Repairs = recovered.Report;
                            return recovered.Document;
                        }

                        if (locks)
                        {
                            started.Hold();
                        }

                        if (started.Taken != null)
                        {
                            return null;
                        }

                        CadDocument opened = null;

                        try
                        {
                            opened = ReadOpening(full, started.Reading, stop);
                            return opened;
                        }
                        finally
                        {
                            if (opened == null)
                            {
                                started.LetGo();
                            }
                        }
                    },
                    stop
                )
                .ContinueWith(
                    read =>
                    {
                        Observe(read);
                        started.Post(() => Read(started, read));
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                );
        }

        /// <summary>The file read: stopped, not read (recovered, as Open does), or told to the extensions and drawn.</summary>
        private void Read(Opening opening, Task<CadDocument> read)
        {
            Observe(read);

            if (opening.Cancel.IsCancellationRequested || read.IsCanceled)
            {
                Stopped(opening);
                return;
            }

            if (read.IsFaulted)
            {
                Exception why = read.Exception.GetBaseException();

                if (why is OutOfMemoryException || opening.Recover)
                {
                    End(opening);
                    Say(
                        CadTexts.Format(
                            "ui.main.cannot-open",
                            System.IO.Path.GetFileName(opening.Path),
                            FriendlyOpenReason(why)
                        )
                    );
                    Finish(opening, false);
                    return;
                }

                if (IsDamagedDwg(opening.Path, why))
                {
                    RecoverInTheBackground(opening, FriendlyOpenReason(why));
                    return;
                }

                End(opening);
                Finish(opening, OpenRecovered(opening.Path, why));
                return;
            }

            if (opening.Recover)
            {
                Recovered(opening, read.Result);
                return;
            }

            // Opened meanwhile at once, as a plugin may open it: shown, with nothing asked of this window's own hold.
            KnownFile already = FindOpen(opening.Path, out _);

            if (already != null)
            {
                // Dropped unshown, and told to no extension: only what it watches is let go.
                read.Result?.Xrefs.Dispose();
                read.Result?.DisposeOleWatch();
                End(opening);
                Show(already);
                Finish(opening, true);
                return;
            }

            if (opening.Taken != null)
            {
                AskThenRead(opening);
                return;
            }

            CadDocument document = read.Result;

            if (opening.ReadOnly)
            {
                document.OpenedReadOnly(opening.Why);
            }

            CadDrawingLock held = opening.Take();

            if (held != null)
            {
                document.LockFile(held);
            }

            bool told = false;

            try
            {
                foreach (CadWorkspaceExtension extension in _extensions)
                {
                    extension.DocumentOpened(document);
                }

                told = true;
            }
            finally
            {
                if (!told)
                {
                    End(opening);

                    try
                    {
                        TellClosed(document);
                    }
                    finally
                    {
                        Finish(opening, false);
                    }
                }
            }

            // The fonts and folders the display is drawn with, set as Attach sets them, and what the fonts say kept to be
            // written once the drawing is shown.
            document.Fonts = _settings.ToFonts(SkiaCanvasRenderer.HasFamily);
            document.SupportFolders = _settings.SupportSearchFolders;
            document.PlotStyleFolder = PlotStyleFolder;
            // Set before the display is made: set as the drawing is shown, it would draw the whole drawing a second time there.
            document.TransparencyDisplay = _settings.TransparencyDisplay;
            var said = new List<string>();
            EventHandler<CadFontMissingEventArgs> keep = (s, e) =>
            {
                lock (said)
                {
                    said.Add(e.Message);
                }
            };
            document.FontMissing += keep;
            CadSpace space = document.CurrentSpace;
            CancellationToken stop = opening.Cancel.Token;
            opening.Percent = 0;
            RaiseOpening();

            Task.Run(() => PrepareOpeningDisplay(document, space, opening, stop), stop)
                .ContinueWith(
                    drawn =>
                    {
                        Observe(drawn);
                        opening.Post(() =>
                        {
                            document.FontMissing -= keep;
                            Drawn(opening, document, drawn, said);
                        });
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                );
        }

        /// <summary>A file another holds: asked about, and read where it is to be opened read-only.</summary>
        private void AskThenRead(Opening opening)
        {
            bool wanted = ReadOnlyWanted(opening.Taken);
            opening.Meter.Stop();

            // Esc while the question was up stops it as Esc while it was read does.
            if (opening.Cancel.IsCancellationRequested)
            {
                Stopped(opening);
            }
            else if (wanted)
            {
                opening.ReadOnly = true;
                opening.Why = opening.Taken;
                opening.Taken = null;
                Begin(opening);
            }
            else
            {
                End(opening);
                Finish(opening, false);
            }
        }

        /// <summary>The display drawn: stopped, or the drawing shown.</summary>
        private void Drawn(Opening opening, CadDocument document, Task drawn, List<string> said)
        {
            Observe(drawn);

            if (opening.Cancel.IsCancellationRequested || drawn.IsCanceled)
            {
                TellClosed(document);
                Stopped(opening);
                return;
            }

            if (drawn.IsFaulted)
            {
                // What could not be drawn here is drawn as the canvas first asks for it, as before the drawing was opened so.
                GeometryHelperLog.Warn(
                    "MainViewModel: the display of " + opening.Path + " could not be drawn in the background.",
                    drawn.Exception.GetBaseException()
                );
            }

            opening.Meter.Report(1.0);
            End(opening);

            if (_files.TryGetValue(opening.Path, out KnownFile known) && known.Document != null)
            {
                // Opened meanwhile at once, as a test or an extension may open it.
                TellClosed(document);
                Show(known);
                Finish(opening, true);
                return;
            }

            Finish(opening, ShowOpened(opening.Path, known, document, said));
        }

        // Whether the failure to open a file is that of a damaged DWG, which is asked about before it is recovered.
        private static bool IsDamagedDwg(string path, Exception why) =>
            !(
                why is System.IO.IOException
                || why is UnauthorizedAccessException
                || why is ArgumentException
                || why is NotSupportedException
            ) && IsDwgFile(path);

        // Asks, the opening kept as the one running so that what is asked for meanwhile waits behind it, and reads the file
        // again as RECOVER does, on the worker, where Esc stops it as it stops an opening.
        private void RecoverInTheBackground(Opening opening, string reason)
        {
            if (!MayRecover(opening.Path, reason, opening.Unasked))
            {
                End(opening);
                Finish(opening, false);
                return;
            }

            if (opening.Cancel.IsCancellationRequested)
            {
                Stopped(opening);
                return;
            }

            opening.Recover = true;
            opening.Reason = reason;
            opening.Meter.Stop();
            Begin(opening);
        }

        // The drawing recovered, shown with its report.
        private void Recovered(Opening opening, CadDocument document)
        {
            End(opening);
            string name = CadSettingsFile.FileNameOf(opening.Path);

            if (CadRecovery.NothingRecovered(opening.Repairs))
            {
                Say(CadTexts.Format("ui.main.cannot-open", name, opening.Reason));
                Finish(opening, false);
                return;
            }

            ShowWhatWasRecovered(document, opening.Repairs, name, opening.Reason, opening.Path);
            SayReadLosses(document);
            Finish(opening, true);
        }

        private static void Observe(Task task)
        {
            if (task.IsFaulted)
            {
                _ = task.Exception;
            }
        }

        /// <summary>A document read in the background and dropped before it was shown: its xref watchers are disposed and extensions told it is closed.</summary>
        private void TellClosed(CadDocument document)
        {
            document.UnlockFile();
            document.Xrefs.Dispose();
            document.DisposeOleWatch();

            foreach (CadWorkspaceExtension extension in _extensions)
            {
                extension.DocumentClosed(document);
            }
        }

        private void Stopped(Opening opening)
        {
            End(opening);
            Say(CadTexts.Format("ui.main.opening-stopped", System.IO.Path.GetFileName(opening.Path)));
            Finish(opening, false);
        }

        private void End(Opening opening)
        {
            opening.Meter.Stop();

            if (_opening == opening)
            {
                _opening = null;
                RaiseOpening();
            }
        }

        private void RaiseOpening()
        {
            Raise(nameof(IsOpening));
            Raise(nameof(OpeningText));
            _cancelOpeningCommand?.RaiseCanExecuteChanged();
        }

        /// <summary>
        /// A drawing opening in the background: its file, what stops it, the share of its display drawn, told by the worker and
        /// shown on the window's thread once a whole percent more is drawn, and its end.
        /// </summary>
        private sealed class Opening : IProgress<double>
        {
            private readonly Dispatcher _dispatcher;
            private readonly Action _changed;
            private int _percent = -1;

            public Opening(string path, Dispatcher dispatcher, Action changed)
            {
                Path = path;
                _dispatcher = dispatcher;
                _changed = changed;

                // The share of the status bar's meter the reading takes, the drawing the rest, as a drawing of 100 000 lines
                // takes them: a DWG is read in about the time it is drawn, a DXF in a fifth of it.
                _reading = path.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase) ? 0.5 : 0.2;
                Reading = new Share(value => Meter.Report(value * _reading));
            }

            private readonly double _reading;

            public string Path { get; }

            /// <summary>Gets or sets whether the file is opened read-only.</summary>
            public bool ReadOnly { get; set; }

            /// <summary>Gets or sets why the file cannot be opened to be written, found on the worker; null where it can.</summary>
            public string Taken { get; set; }

            /// <summary>Gets or sets why it is opened read-only, once the question about it was answered; null where it was not asked.</summary>
            public string Why { get; set; }

            /// <summary>Gets or sets whether the file, damaged, is being recovered.</summary>
            public bool Recover { get; set; }

            /// <summary>Gets or sets whether no one is asked about a damaged file: a script or LISP opens it with no dialogs.</summary>
            public bool Unasked { get; set; }

            /// <summary>Gets or sets what the recovering found, written on the worker.</summary>
            public DxfRepairReport Repairs { get; set; }

            /// <summary>Gets or sets why the file could not be opened as it is, where it is being recovered.</summary>
            public string Reason { get; set; }

            private readonly object _taking = new object();
            private CadDrawingLock _held;
            private bool _superseded;

            /// <summary>
            /// Takes the hold before the file is read, on the worker, and keeps it until the document read has it; that of an
            /// opening stopped is let go.
            /// </summary>
            public void Hold()
            {
                lock (_taking)
                {
                    if (_superseded)
                    {
                        return;
                    }

                    CadDrawingLock held = CadDrawingLock.TryTake(Path, out string taken);
                    Taken = taken;

                    // Under the lock CancelOpening lets go under, which does not wait for a share that is slow to answer.
                    lock (Cancel)
                    {
                        if (Cancel.IsCancellationRequested)
                        {
                            held?.Dispose();
                        }
                        else
                        {
                            _held = held;
                        }
                    }
                }
            }

            /// <summary>The same file is being opened at once: the hold is let go for it, after one being taken has come.</summary>
            public void Supersede()
            {
                lock (_taking)
                {
                    _superseded = true;
                    LetGo();
                }
            }

            /// <summary>Gives the hold to who shows the drawing; null where there is none.</summary>
            public CadDrawingLock Take()
            {
                lock (Cancel)
                {
                    CadDrawingLock held = _held;
                    _held = null;
                    return held;
                }
            }

            /// <summary>Lets the hold go, where it was not taken.</summary>
            public void LetGo() => Take()?.Dispose();

            /// <summary>Gets or sets the meter of the status bar the opening moves.</summary>
            public CadProgressMeter Meter { get; set; }

            /// <summary>Gets what the reading of the file tells how far it has got, its share of the meter.</summary>
            public IProgress<double> Reading { get; }

            public CancellationTokenSource Cancel { get; } = new CancellationTokenSource();

            public TaskCompletionSource<bool> Done { get; } = new TaskCompletionSource<bool>();

            /// <summary>Gets or sets the whole percent of the display drawn; -1 while the file is read.</summary>
            public int Percent
            {
                get => Volatile.Read(ref _percent);
                set => Volatile.Write(ref _percent, value);
            }

            public void Report(double value)
            {
                Meter.Report(_reading + (1.0 - _reading) * value);
                int percent = (int)Math.Floor(Math.Max(0.0, Math.Min(1.0, value)) * 100.0);

                if (Interlocked.Exchange(ref _percent, percent) != percent)
                {
                    Post(_changed);
                }
            }

            /// <summary>Runs something on the window's thread.</summary>
            public void Post(Action action) => _dispatcher.BeginInvoke(action);

            /// <summary>Disposes the cancellation source once no background task uses it.</summary>
            public void Dispose() => Cancel.Dispose();
        }

        /// <summary>A progress that hands each share on.</summary>
        private sealed class Share : IProgress<double>
        {
            private readonly Action<double> _report;

            public Share(Action<double> report) => _report = report;

            public void Report(double value) => _report(value);
        }
    }
}
