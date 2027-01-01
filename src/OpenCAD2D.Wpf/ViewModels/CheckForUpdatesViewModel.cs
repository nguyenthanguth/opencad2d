using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using OpenCAD2D.Updates;

namespace OpenCAD2D.Wpf
{
    /// <summary>The state of the Check for Updates dialog; one window shows each of them in turn.</summary>
    public enum CheckForUpdatesState
    {
        /// <summary>Looking up the latest release.</summary>
        Checking,

        /// <summary>The running version is the latest.</summary>
        UpToDate,

        /// <summary>A newer release is there: its facts and notes, and Download and Install.</summary>
        Available,

        /// <summary>The setup is being downloaded.</summary>
        Downloading,

        /// <summary>The setup is downloaded and its SHA-256 matches the release's; Install and Restart is next.</summary>
        Ready,

        /// <summary>The update server could not be reached, or the download could not be had or saved.</summary>
        NoConnection,

        /// <summary>The download is not the file the release published, or the release published no SHA-256.</summary>
        DigestMismatch,

        /// <summary>Windows did not start the setup.</summary>
        SetupFailed,

        /// <summary>Other programs run from the folder of the app, which the setup would find in use: Retry, Install Anyway or Cancel.</summary>
        ProgramsOpen,
    }

    /// <summary>One line of the release notes in the dialog: a heading in bold, a paragraph, or an item with a bullet.</summary>
    public sealed class UpdateNoteRow
    {
        internal UpdateNoteRow(UpdateNoteLine line)
        {
            Text = line.Text;
            IsHeading = line.Kind == UpdateNoteKind.Heading;
            IsBullet = line.Kind == UpdateNoteKind.Bullet;
        }

        /// <summary>Gets the words, as plain text.</summary>
        public string Text { get; }

        /// <summary>Gets whether the line is a heading.</summary>
        public bool IsHeading { get; }

        /// <summary>Gets whether the line is an item of a list.</summary>
        public bool IsBullet { get; }
    }

    /// <summary>
    /// The Check for Updates dialog, shown by CHECKUPDATES, Help, Check for Updates and the start-up notice's Details: one window
    /// whose content follows <see cref="State"/>. It looks up the latest release (<see cref="UpdateClient.LatestAsync"/>), shows
    /// what is new, downloads the setup (<see cref="UpdateClient.DownloadAsync"/>) while the user goes on working, and checks
    /// its SHA-256 against the one the release published; Install and Restart then asks to save the drawings with changes as
    /// closing the app does (Cancel there keeps the app and this dialog), starts the setup with
    /// <c>/SILENT /NORESTART /NORESTARTAPPLICATIONS /CLOSEAPPLICATIONS /RELAUNCH=1</c> and ends the app. It asks the network only as the user
    /// moves from one state to the next, never by itself, and Cancel or closing the window stops what is going on.
    /// </summary>
    public sealed class CheckForUpdatesViewModel : ObservableObject
    {
        private const double Megabyte = 1024.0 * 1024.0;

        private readonly MainViewModel _model;
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly Queue<KeyValuePair<DateTime, long>> _samples = new Queue<KeyValuePair<DateTime, long>>();
        private CheckForUpdatesState _state = CheckForUpdatesState.Checking;
        private UpdateRelease _release;
        private string _setupPath = string.Empty;
        private string _headline = string.Empty;
        private string _expected = string.Empty;
        private string _actual = string.Empty;
        private IReadOnlyList<UpdateNoteRow> _notes = Array.Empty<UpdateNoteRow>();
        private double _percent;
        private string _progressText = string.Empty;
        private string _speedText = string.Empty;
        private Action _retry;
        private bool _isClosed;
        private bool _installing;

        internal CheckForUpdatesViewModel(MainViewModel model)
        {
            _model = model;
            DownloadCommand = new DelegateCommand(_ => Download());
            SkipCommand = new DelegateCommand(_ => Skip());
            LaterCommand = new DelegateCommand(_ => Close());
            CancelCommand = new DelegateCommand(_ => Close());
            InstallCommand = new DelegateCommand(_ => Completion = InstallAsync(false));
            InstallAnywayCommand = new DelegateCommand(_ => Completion = InstallAsync(true));
            RetryCommand = new DelegateCommand(_ => _retry?.Invoke());
            CloseCommand = new DelegateCommand(_ => Close());
            HelpCommand = new DelegateCommand(_ => _model.OpenGuide?.Invoke(CadHelp.Guide + "app.html#updates"));
            Completion = Task.CompletedTask;
        }

        /// <summary>Raised when the dialog is to close: the window closes.</summary>
        public event EventHandler CloseRequested;

        /// <summary>Gets what the dialog is showing.</summary>
        public CheckForUpdatesState State => _state;

        /// <summary>Gets whether the window is closed: nothing is running then, and nothing more is asked of the network.</summary>
        public bool IsClosed => _isClosed;

        /// <summary>Gets whether a lookup or a download is going on, which Check for Updates brings the open dialog to the front for instead of starting a second.</summary>
        public bool IsBusy => _state == CheckForUpdatesState.Checking || _state == CheckForUpdatesState.Downloading;

        /// <summary>Gets the task of the step going on or last gone, which a test awaits; a completed one where none is.</summary>
        internal Task Completion { get; private set; }

        /// <summary>Gets the command of Download and Install (or Open Download Page).</summary>
        public ICommand DownloadCommand { get; }

        /// <summary>Gets the command of Skip This Version.</summary>
        public ICommand SkipCommand { get; }

        /// <summary>Gets the command of Remind Me Later.</summary>
        public ICommand LaterCommand { get; }

        /// <summary>Gets the command of Cancel.</summary>
        public ICommand CancelCommand { get; }

        /// <summary>Gets the command of Install and Restart.</summary>
        public ICommand InstallCommand { get; }

        /// <summary>Gets the command of Install Anyway: the install again, with the programs found open let be.</summary>
        public ICommand InstallAnywayCommand { get; }

        /// <summary>Gets the command of Retry.</summary>
        public ICommand RetryCommand { get; }

        /// <summary>Gets the command of Close.</summary>
        public ICommand CloseCommand { get; }

        /// <summary>Gets the command of Help: the guide at its page on updates.</summary>
        public ICommand HelpCommand { get; }

        /// <summary>Gets whether the state is <see cref="CheckForUpdatesState.Checking"/>.</summary>
        public bool IsChecking => _state == CheckForUpdatesState.Checking;

        /// <summary>Gets whether the state is <see cref="CheckForUpdatesState.UpToDate"/>.</summary>
        public bool IsUpToDate => _state == CheckForUpdatesState.UpToDate;

        /// <summary>Gets whether the state is <see cref="CheckForUpdatesState.Available"/>.</summary>
        public bool IsAvailable => _state == CheckForUpdatesState.Available;

        /// <summary>Gets whether the state is <see cref="CheckForUpdatesState.Downloading"/>.</summary>
        public bool IsDownloading => _state == CheckForUpdatesState.Downloading;

        /// <summary>Gets whether the state is <see cref="CheckForUpdatesState.Ready"/>.</summary>
        public bool IsReady => _state == CheckForUpdatesState.Ready;

        /// <summary>Gets whether the state is one of the three that failed: no connection, a digest that does not match, a setup that did not start.</summary>
        public bool IsFailed =>
            _state == CheckForUpdatesState.NoConnection
            || _state == CheckForUpdatesState.DigestMismatch
            || _state == CheckForUpdatesState.SetupFailed;

        /// <summary>Gets whether the state is <see cref="CheckForUpdatesState.DigestMismatch"/>.</summary>
        public bool IsDigestMismatch => _state == CheckForUpdatesState.DigestMismatch;

        /// <summary>Gets whether the state is <see cref="CheckForUpdatesState.ProgramsOpen"/>.</summary>
        public bool IsProgramsOpen => _state == CheckForUpdatesState.ProgramsOpen;

        /// <summary>Gets whether the footer shows Install Anyway: where programs of the app's folder are open.</summary>
        public bool ShowsInstallAnyway => IsProgramsOpen;

        /// <summary>Gets whether the footer shows Cancel: while looking up, downloading, once downloaded and while programs of the app's folder are open.</summary>
        public bool ShowsCancel => IsChecking || IsDownloading || IsReady || IsProgramsOpen;

        /// <summary>Gets whether the footer shows Close: where the dialog has told its end, up to date or failed.</summary>
        public bool ShowsClose => IsUpToDate || IsFailed;

        /// <summary>Gets whether the footer shows Help: up to date and update available.</summary>
        public bool ShowsHelp => IsUpToDate || IsAvailable;

        /// <summary>Gets whether the footer shows Retry: after a failure, and while programs of the app's folder are open.</summary>
        public bool ShowsRetry => IsFailed || IsProgramsOpen;

        /// <summary>Gets the headline, in bold.</summary>
        public string Headline => _headline;

        /// <summary>Gets the first line under the headline.</summary>
        public string Line { get; private set; } = string.Empty;

        /// <summary>Gets the second line under the headline: when it was last checked, or the details of a failure; empty for none.</summary>
        public string SecondLine { get; private set; } = string.Empty;

        /// <summary>Gets whether there is a second line.</summary>
        public bool HasSecondLine => SecondLine.Length != 0;

        /// <summary>Gets the words of the main button of an available update: Download and Install, or Open Download Page where the release has no setup to download here.</summary>
        public string DownloadCaption =>
            _release != null && !_release.HasSetup
                ? CadTexts.Get("ui.check-for-updates.open-download-page")
                : CadTexts.Get("ui.check-for-updates.download-and-install");

        /// <summary>Gets the version of the running app, as <c>3.1.0</c>.</summary>
        public string InstalledVersion => _model.UpdateCurrentVersion.ToString();

        /// <summary>Gets the version of the release, as <c>3.2.0</c>; empty before one is found.</summary>
        public string NewVersion => _release == null ? string.Empty : _release.Version.ToString();

        /// <summary>Gets the day the release was published, local, as <c>2026-12-13</c>; empty where it is not known.</summary>
        public string Released =>
            _release?.Published == null
                ? string.Empty
                : DateTime
                    .SpecifyKind(_release.Published.Value, DateTimeKind.Utc)
                    .ToLocalTime()
                    .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>Gets whether the facts show the day of the release.</summary>
        public bool HasReleased => Released.Length != 0;

        /// <summary>Gets the setup, as <c>OpenCAD2D-Setup-3.2.0.exe, 86.4 MB</c>; empty where the release has none to download.</summary>
        public string DownloadText =>
            _release == null || !_release.HasSetup
                ? string.Empty
                // not translated: a version and a size
                : _release.SetupFile + ", " + Megabytes(_release.SetupSize) + " MB";

        /// <summary>Gets whether the facts show the setup.</summary>
        public bool HasDownloadText => DownloadText.Length != 0;

        /// <summary>Gets the release notes as plain lines; one line saying where the notes are for a release read from the website only.</summary>
        public IReadOnlyList<UpdateNoteRow> Notes => _notes;

        /// <summary>Gets how much of the setup is downloaded, 0 to 100.</summary>
        public double Percent => _percent;

        /// <summary>Gets how much is downloaded, as <c>36.3 MB of 86.4 MB</c>.</summary>
        public string ProgressText => _progressText;

        /// <summary>Gets the speed and what is left, as <c>4.8 MB/s, about 11 s left</c>; empty until the speed is known.</summary>
        public string SpeedText => _speedText;

        /// <summary>Gets the file name shown under the headline while downloading, as <c>OpenCAD2D-Setup-3.2.0.exe</c>.</summary>
        public string SetupName => _release?.SetupFile ?? string.Empty;

        /// <summary>Gets what the Ready state says of the drawings with changes: how many and which, or that there are none.</summary>
        public string UnsavedText { get; private set; } = string.Empty;

        /// <summary>Gets the first and last 8 hex digits of the SHA-256 the release published, joined by an ellipsis; empty for no mismatch of digests.</summary>
        public string ExpectedHash => Shorten(_expected);

        /// <summary>Gets the first and last 8 hex digits of the SHA-256 of the file downloaded, joined by an ellipsis; empty for no mismatch of digests.</summary>
        public string ActualHash => Shorten(_actual);

        /// <summary>Gets whether the two hashes are shown: a download that did not match, not a release with no SHA-256.</summary>
        public bool HasHashes => _state == CheckForUpdatesState.DigestMismatch && _expected.Length != 0;

        /// <summary>Gets the full path of the setup downloaded and checked; empty before there is one.</summary>
        internal string SetupPath => _setupPath;

        /// <summary>Gets the release the dialog shows; null before one is found.</summary>
        internal UpdateRelease Release => _release;

        /// <summary>
        /// Starts looking up the latest release, as the dialog opens and as Retry does after a failure to reach the server. A
        /// lookup going on is not started again.
        /// </summary>
        internal void Start() => Completion = CheckAsync();

        /// <summary>Shows a release that is already known (the start-up notice's Details) without asking again: the update available, or up to date where the running app is as new.</summary>
        /// <param name="release">The release.</param>
        internal void Show(UpdateRelease release)
        {
            _release = release;
            Found();
        }

        /// <summary>Closes the dialog: whatever is running is stopped, and the window closes. The file of a download that was finished stays for the next try.</summary>
        internal void Close()
        {
            if (_isClosed)
            {
                return;
            }

            _isClosed = true;
            _cancel.Cancel();
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Called by the window when it has closed, however it was closed: stops what is running.</summary>
        internal void WindowClosed()
        {
            _isClosed = true;
            _cancel.Cancel();
        }

        private async Task CheckAsync()
        {
            _retry = Start;
            _release = null;
            _notes = Array.Empty<UpdateNoteRow>();
            Enter(CheckForUpdatesState.Checking);
            _headline = CadTexts.Get("ui.check-for-updates.checking-for-updates");
            Line = CadTexts.Get("ui.check-for-updates.looking-up-the-latest-release-of");
            SecondLine = string.Empty;
            RaiseAll();

            try
            {
                // On a thread of the pool: the lookup never holds the window's thread.
                UpdateClient client = _model.UpdateClient;
                CancellationToken token = _cancel.Token;
                UpdateRelease release = await Task.Run(() => client.LatestAsync(token), token);
                _release = release;
                _model.NoteUpdateChecked();
                Found();
            }
            catch (OperationCanceledException) { }
            catch (UpdateException e)
            {
                Fail(
                    CheckForUpdatesState.NoConnection,
                    CadTexts.Get("ui.check-for-updates.could-not-reach-the-update-server"),
                    e
                );
            }
        }

        // The state a release found puts the dialog in: an update, or the running version as the latest.
        private void Found()
        {
            if (UpdatePolicy.IsNewer(_model.UpdateCurrentVersion, _release))
            {
                // A release read from the website alone has no notes: its page does.
                _notes = _release.HasSetup
                    ? UpdateNotes.ToLines(_release.Notes).Select(l => new UpdateNoteRow(l)).ToList()
                    : new List<UpdateNoteRow>
                    {
                        new UpdateNoteRow(
                            new UpdateNoteLine(
                                UpdateNoteKind.Paragraph,
                                CadTexts.Get("ui.check-for-updates.the-notes-of-this-release-are")
                            )
                        ),
                    };
                Enter(CheckForUpdatesState.Available);
                _headline = CadTexts.Get("ui.check-for-updates.a-newer-version-of-opencad2d-is");
                Line = CadTexts.Get("ui.check-for-updates.installing-it-closes-opencad2d-and-opens");
                SecondLine = string.Empty;
            }
            else
            {
                Enter(CheckForUpdatesState.UpToDate);
                _headline = CadTexts.Format(
                    "ui.check-for-updates.opencad2d-is-the-latest-version",
                    _model.UpdateCurrentVersion
                );
                Line = CadTexts.Get("ui.check-for-updates.you-have-the-newest-release");
                SecondLine = _model.LastUpdateCheckText;
            }

            RaiseAll();
        }

        private void Download()
        {
            if (!_release.HasSetup)
            {
                // A release read from the website alone has no setup this app may download: the page of the website does.
                _model.OpenLink?.Invoke(UpdateRelease.DownloadPage.AbsoluteUri);
                return;
            }

            Completion = DownloadAsync();
        }

        private async Task DownloadAsync()
        {
            _retry = Download;
            _percent = 0;
            _samples.Clear();
            _progressText = string.Empty;
            _speedText = string.Empty;
            Enter(CheckForUpdatesState.Downloading);
            _headline = CadTexts.Format("ui.check-for-updates.downloading-opencad2d", _release.Version);
            Line = _release.SetupFile;
            SecondLine = string.Empty;
            RaiseAll();

            try
            {
                // Made here, on the window's thread, so that what the download reports is posted back to it; the download itself, its
                // tidying of the folder and its hash of a file it reuses run on a thread of the pool.
                var progress = new Progress<UpdateProgress>(Progressed);
                UpdateClient client = _model.UpdateClient;
                UpdateRelease release = _release;
                string folder = _model.UpdateFolder;
                CancellationToken token = _cancel.Token;
                _setupPath = await Task.Run(() => client.DownloadAsync(release, folder, progress, token), token);
                Ready();
            }
            catch (OperationCanceledException) { }
            catch (UpdateException e)
            {
                Failed(e);
            }
        }

        private void Progressed(UpdateProgress progress)
        {
            if (_state != CheckForUpdatesState.Downloading)
            {
                return;
            }

            lock (_samples)
            {
                DateTime now = _model.UpdateClock();
                _samples.Enqueue(new KeyValuePair<DateTime, long>(now, progress.Done));

                while (_samples.Count > 1 && now - _samples.Peek().Key > TimeSpan.FromSeconds(5))
                {
                    _samples.Dequeue();
                }

                long total = progress.Total > 0 ? progress.Total : _release.SetupSize;
                _percent = total > 0 ? Math.Min(100.0, 100.0 * progress.Done / total) : 0;
                _progressText = CadTexts.Format(
                    "ui.check-for-updates.mb-of-mb",
                    Megabytes(progress.Done),
                    Megabytes(total)
                );
                _speedText = Speed(total - progress.Done);
            }

            Raise(nameof(Percent));
            Raise(nameof(ProgressText));
            Raise(nameof(SpeedText));
        }

        // "4.8 MB/s, about 11 s left" over the last few seconds; empty until two samples at least half a second apart give a speed.
        private string Speed(long left)
        {
            KeyValuePair<DateTime, long> first = _samples.Peek();
            KeyValuePair<DateTime, long> last = _samples.Last();
            double seconds = (last.Key - first.Key).TotalSeconds;

            if (seconds < 0.5 || last.Value <= first.Value)
            {
                return string.Empty;
            }

            double perSecond = (last.Value - first.Value) / seconds;
            string speed = CadTexts.Format(
                "ui.check-for-updates.mb-s",
                (perSecond / Megabyte).ToString("0.0", CultureInfo.InvariantCulture)
            );

            if (left <= 0)
            {
                return speed;
            }

            int remaining = (int)Math.Ceiling(left / perSecond);
            return remaining > 90
                ? CadTexts.Format(
                    "ui.check-for-updates.about-minutes-left",
                    speed,
                    ((remaining + 59) / 60).ToString(CultureInfo.InvariantCulture)
                )
                : CadTexts.Format(
                    "ui.check-for-updates.about-seconds-left",
                    speed,
                    remaining.ToString(CultureInfo.InvariantCulture)
                );
        }

        private void Ready()
        {
            List<string> unsaved = _model.UnsavedDocuments.Select(d => d.Title).ToList();
            UnsavedText =
                unsaved.Count == 0 ? CadTexts.Get("ui.check-for-updates.no-drawing-has-unsaved-changes")
                : unsaved.Count == 1
                    ? CadTexts.Format("ui.check-for-updates.1-drawing-has-unsaved-changes-you", unsaved[0])
                : CadTexts.Format(
                    "ui.check-for-updates.drawings-have-unsaved-changes-you-are",
                    unsaved.Count.ToString(CultureInfo.InvariantCulture),
                    string.Join(", ", unsaved)
                );
            Enter(CheckForUpdatesState.Ready);
            _headline = CadTexts.Format("ui.check-for-updates.opencad2d-is-downloaded-and-verified", _release.Version);
            Line = CadTexts.Get("ui.check-for-updates.the-file-matches-the-sha-256");
            SecondLine = string.Empty;
            RaiseAll();
        }

        // Install and Restart: the programs of the app's folder that are open looked for, the drawings asked about as closing the app
        // asks, the setup file opened so that nothing may write to or delete it and hashed through that handle, the checks of closing
        // the app made once more (a drawing edited meanwhile asked about again), and only then the setup started, the handle held
        // until it has started. Cancel, Esc or the x at any
        // step, and any answer but go on, ends the install with the setup not started and the app running.
        private async Task InstallAsync(bool ignorePrograms)
        {
            if (_installing)
            {
                return;
            }

            _installing = true;

            try
            {
                if (await InstallCoreAsync(ignorePrograms))
                {
                    Close();
                    _model.ExitForUpdate();
                }
            }
            finally
            {
                _installing = false;
            }
        }

        /// <summary>Gets or sets what is called when the setup file has been opened and held, before its SHA-256 is worked out; a test cancels from it.</summary>
        internal Action SetupHeld { get; set; }

        private bool Stopped => _isClosed || _cancel.IsCancellationRequested;

        // True where the setup was started and the app is to end.
        private async Task<bool> InstallCoreAsync(bool ignorePrograms)
        {
            _retry = Ready;
            string path = _setupPath;

            if (!ignorePrograms)
            {
                IReadOnlyList<string> programs = await Task.Run(() => _model.ProgramsInUse());

                if (Stopped)
                {
                    return false;
                }

                if (programs.Count > 0)
                {
                    Enter(CheckForUpdatesState.ProgramsOpen);
                    _retry = () => Completion = InstallAsync(false);
                    _headline = CadTexts.Format(
                        "ui.check-for-updates.close-these-programs-first",
                        string.Join(", ", programs)
                    );
                    Line = CadTexts.Get("ui.check-for-updates.opencad2d-cannot-be-updated-while-they");
                    SecondLine = CadTexts.Get("ui.check-for-updates.install-anyway-starts-the-setup-now");
                    RaiseAll();
                    return false;
                }
            }

            if (_model.IsSaving)
            {
                _model.Say(CadTexts.Get("ui.check-for-updates.a-drawing-is-being-saved-choose"));
                return false;
            }

            if (!_model.AskSaveBeforeExit() || Stopped)
            {
                return false;
            }

            Func<bool> editedSince = _model.WatchForEdits(out Action stopWatching);
            FileStream held = null;

            try
            {
                string actual;

                try
                {
                    held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    SetupHeld?.Invoke();
                    FileStream open = held;
                    actual = await Task.Run(() => UpdateClient.Sha256Of(open));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // Not what the file says it is is one thing; a file that cannot be had is another, and it is kept.
                    if (Stopped)
                    {
                        return false;
                    }

                    Enter(CheckForUpdatesState.SetupFailed);
                    _headline = CadTexts.Format(
                        "ui.check-for-updates.the-update-could-not-be-read",
                        e.Message.TrimEnd()
                    );
                    Line = CadTexts.Get("ui.check-for-updates.the-setup-file-was-kept-and");
                    SecondLine = string.Empty;
                    RaiseAll();
                    return false;
                }

                if (Stopped)
                {
                    return false;
                }

                if (!string.Equals(actual, _release.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    held?.Dispose();
                    held = null;
                    TryDelete(path);
                    _setupPath = string.Empty;
                    _retry = Download;
                    Mismatch(_release.Sha256, actual);
                    return false;
                }

                if (!_model.CanExitForUpdate() || Stopped)
                {
                    return false;
                }

                // Drawn in while the setup was hashed, after the question: asked about again, or the edit would be lost.
                if (editedSince() && (!_model.AskSaveBeforeExit() || Stopped))
                {
                    return false;
                }

                try
                {
                    UpdateSetup.Start(path, _model.StartSetup);
                }
                catch (Exception e) when (e is Win32Exception || e is InvalidOperationException || e is IOException)
                {
                    Enter(CheckForUpdatesState.SetupFailed);
                    _headline = CadTexts.Get("ui.check-for-updates.the-setup-could-not-be-started");
                    Line = CadTexts.Get("ui.check-for-updates.opencad2d-was-not-changed-and-is");
                    SecondLine = CadTexts.Format(
                        "ui.check-for-updates.details-error",
                        e.Message,
                        ErrorCode(e).ToString(CultureInfo.InvariantCulture)
                    );
                    RaiseAll();
                    return false;
                }

                return true;
            }
            finally
            {
                stopWatching();
                held?.Dispose();
            }
        }

        private void Skip()
        {
            _model.SkipUpdate(_release);
            Close();
        }

        private void Failed(UpdateException e)
        {
            switch (e.Fault)
            {
                case UpdateFault.DigestMismatch:
                    Mismatch(e.Expected, e.Actual);
                    break;
                case UpdateFault.NoDigest:
                    Enter(CheckForUpdatesState.DigestMismatch);
                    _expected = string.Empty;
                    _actual = string.Empty;
                    _headline = CadTexts.Get("ui.check-for-updates.the-release-has-no-published-sha");
                    Line = CadTexts.Get("ui.check-for-updates.nothing-was-installed-download-the-setup");
                    SecondLine = string.Empty;
                    RaiseAll();
                    break;
                case UpdateFault.Disk:
                    Fail(
                        CheckForUpdatesState.NoConnection,
                        CadTexts.Get("ui.check-for-updates.the-download-could-not-be-saved"),
                        e
                    );
                    break;
                case UpdateFault.Refused:
                    Fail(
                        CheckForUpdatesState.NoConnection,
                        CadTexts.Get("ui.check-for-updates.the-download-was-refused"),
                        e
                    );
                    break;
                default:
                    Fail(
                        CheckForUpdatesState.NoConnection,
                        CadTexts.Get("ui.check-for-updates.could-not-reach-the-update-server"),
                        e
                    );
                    break;
            }
        }

        private void Mismatch(string expected, string actual)
        {
            Enter(CheckForUpdatesState.DigestMismatch);
            _expected = expected ?? string.Empty;
            _actual = actual ?? string.Empty;
            _headline = CadTexts.Get("ui.check-for-updates.the-download-did-not-match-the");
            Line = CadTexts.Get("ui.check-for-updates.nothing-was-installed-try-again-if");
            SecondLine = string.Empty;
            RaiseAll();
        }

        // The layout of "could not reach the update server" with the words of the fault: its cause, and the host it belongs to.
        private void Fail(CheckForUpdatesState state, string headline, UpdateException e)
        {
            Exception cause = e;

            while (cause.InnerException != null)
            {
                cause = cause.InnerException;
            }

            Enter(state);
            _headline = headline;
            Line =
                e.Fault == UpdateFault.Network
                    ? CadTexts.Get("ui.check-for-updates.check-the-internet-connection-or-the")
                    : CadTexts.Get("ui.check-for-updates.nothing-was-installed");
            SecondLine = CadTexts.Format(
                "ui.check-for-updates.details",
                cause.Message.TrimEnd(),
                (e.Host.Length == 0 ? string.Empty : " (" + e.Host + ")")
            );
            RaiseAll();
        }

        private void Enter(CheckForUpdatesState state)
        {
            _state = state;
            _expected = string.Empty;
            _actual = string.Empty;
        }

        private void RaiseAll() => Raise(string.Empty);

        private static string Megabytes(long bytes) => (bytes / Megabyte).ToString("0.0", CultureInfo.InvariantCulture);

        // The first and last 8 digits, as 9f2c41d0…7be3e41a.
        private static string Shorten(string hash) =>
            hash.Length < 16 ? hash : hash.Substring(0, 8) + "…" + hash.Substring(hash.Length - 8);

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        private static int ErrorCode(Exception e) => e is Win32Exception win32 ? win32.NativeErrorCode : e.HResult;
    }
}
