using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GeometryHelper;
using OpenCAD2D.Updates;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Updates: CHECKUPDATES (Help, Check for Updates) shows <see cref="CheckForUpdatesViewModel"/> through
    /// <see cref="ShowCheckForUpdates"/>, and the start-up check (<see cref="CheckForUpdatesAtStartAsync"/>, which only the app's
    /// own start calls) puts <see cref="UpdateNotice"/> up where a newer release is found. What is asked of the network it asks
    /// through <see cref="UpdateClient"/>, and only when one of these runs.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private static readonly Lazy<HttpClient> UpdateHttp = new Lazy<HttpClient>(() =>
            new HttpClient(UpdateHandler())
        );
        private UpdateClient _updateClient;
        private CheckForUpdatesViewModel _updates;
        private UpdateNoticeViewModel _updateNotice;
        private bool _exitForUpdate;
        private ICommand _checkForUpdatesCommand;

        /// <summary>
        /// Gets or sets how the window shows Check for Updates over the view model it is given, or brings the one open to the front;
        /// the window is not modal, so that the drawing can be worked in while the setup downloads. Null where no window does, when
        /// CHECKUPDATES says so.
        /// </summary>
        public Action<CheckForUpdatesViewModel> ShowCheckForUpdates { get; set; }

        /// <summary>Gets the notice of a newer release by the status bar; null where there is none: none found, skipped, or closed.</summary>
        public UpdateNoticeViewModel UpdateNotice
        {
            get => _updateNotice;
            private set
            {
                if (Set(ref _updateNotice, value))
                {
                    Raise(nameof(HasUpdateNotice));
                }
            }
        }

        /// <summary>Gets whether the notice of a newer release is shown.</summary>
        public bool HasUpdateNotice => _updateNotice != null;

        /// <summary>Gets the command of Check for Updates in the Help menu: CHECKUPDATES, which needs no drawing open.</summary>
        public ICommand CheckForUpdatesCommand =>
            _checkForUpdatesCommand ?? (_checkForUpdatesCommand = new DelegateCommand(_ => OpenCheckForUpdates()));

        /// <summary>Gets the words of Options' Updates group: <c>Last checked: 2026-12-13 15:52</c> in local time, or <c>Last checked: never</c>.</summary>
        public string LastUpdateCheckText =>
            CadTexts.Format(
                "ui.main.last-checked",
                _settings.LastUpdateCheck == null
                    ? CadTexts.Get("ui.main.never")
                    : DateTime
                        .SpecifyKind(_settings.LastUpdateCheck.Value, DateTimeKind.Utc)
                        .ToLocalTime()
                        .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            );

        /// <summary>Gets or sets the version of the running app that releases are compared with; <see cref="UpdateVersion.Current"/> unless a test sets one.</summary>
        internal UpdateVersion UpdateCurrentVersion { get; set; } = UpdateVersion.Current;

        /// <summary>Gets or sets the clock the update check times itself by, in UTC; a test sets its own.</summary>
        internal Func<DateTime> UpdateClock { get; set; } = () => DateTime.UtcNow;

        /// <summary>Gets or sets the folder the setup is downloaded to: <c>OpenCAD2D-update</c> in the temporary folder.</summary>
        internal string UpdateFolder { get; set; } = Path.Combine(Path.GetTempPath(), "OpenCAD2D-update");

        /// <summary>Gets or sets how the setup is started; null starts it for real. A test sets its own, so that no setup ever runs.</summary>
        internal Action<ProcessStartInfo> StartSetup { get; set; }

        /// <summary>
        /// Gets or sets which programs run from the folder of the app, other than this one (OpenCAD2D.Mcp.exe started by an AI
        /// client, the bundled python.exe, another OpenCAD2D window), as the names of their files; the update's setup would find
        /// their files in use. The default looks at the processes of the user, and skips one whose path it may not read. A test sets
        /// its own.
        /// </summary>
        internal Func<IReadOnlyList<string>> ProgramsInUse { get; set; } =
            () =>
            {
                using (Process self = Process.GetCurrentProcess())
                {
                    return ProgramsUnder(AppDomain.CurrentDomain.BaseDirectory, self.Id);
                }
            };

        /// <summary>
        /// Gets or sets what the releases are asked through: GitHub's API over one shared <see cref="HttpClient"/>, made on first use
        /// (making it asks nothing), which follows no redirect. A test sets a client over a fake handler.
        /// </summary>
        internal UpdateClient UpdateClient
        {
            get => _updateClient ?? (_updateClient = new UpdateClient(UpdateHttp.Value, UpdateCurrentVersion));
            set => _updateClient = value;
        }

        /// <summary>
        /// CHECKUPDATES: shows Check for Updates and starts looking up the latest release, or, with a release already known (the
        /// notice's Details), shows it with no new request. A lookup or download going on, and a setup downloaded and waiting,
        /// keep their dialog: it is brought to the front. With no window to show it, the command says so.
        /// </summary>
        /// <param name="known">A release found already; null to look it up.</param>
        /// <returns>The dialog's view model; null where there is no window to show it.</returns>
        internal CheckForUpdatesViewModel OpenCheckForUpdates(UpdateRelease known = null)
        {
            if (ShowCheckForUpdates == null)
            {
                Say(CadTexts.Get("ui.main.check-for-updates-is-shown-by"));
                return null;
            }

            CheckForUpdatesViewModel open = _updates;

            if (open != null && !open.IsClosed)
            {
                // What the user is in the middle of is kept: a lookup or download going on, a setup downloaded and waiting, programs to
                // close first, a setup that did not start.
                if (
                    !open.IsBusy
                    && open.State != CheckForUpdatesState.Ready
                    && open.State != CheckForUpdatesState.ProgramsOpen
                    && open.State != CheckForUpdatesState.SetupFailed
                )
                {
                    if (known != null)
                    {
                        open.Show(known);
                    }
                    else
                    {
                        open.Start();
                    }
                }

                ShowCheckForUpdates(open);
                return open;
            }

            var dialog = new CheckForUpdatesViewModel(this);
            _updates = dialog;
            ShowCheckForUpdates(dialog);

            if (known != null)
            {
                dialog.Show(known);
            }
            else
            {
                dialog.Start();
            }

            return dialog;
        }

        /// <summary>CHECKUPDATES asked by a command of a drawing: the dialog is shown where the window shows one.</summary>
        private void OnCheckForUpdatesRequested(CadUiRequestEventArgs e)
        {
            if (ShowCheckForUpdates != null)
            {
                OpenCheckForUpdates();
                e.Handled = true;
            }
        }

        /// <summary>
        /// The check the app makes as it starts, which only the app's own start calls (never a test, a screenshot or a program
        /// driving the app): where Global settings ask for it and the last answer is 24 hours old or more, the latest release is
        /// asked for; a release newer than the running app and not the one skipped puts <see cref="UpdateNotice"/> up. A failure is
        /// written to the log and is no one's business: the next start asks again. Before it asks, the setups of the running version or
        /// an older one are deleted from the download folder (<see cref="UpdateFolder"/>).
        /// </summary>
        /// <returns>A task that ends when the check has.</returns>
        internal async Task CheckForUpdatesAtStartAsync()
        {
            // The setup of an update installed leaves its file (about 100 MB) in the download folder: the first start of the new
            // version deletes it, whatever Global settings say of the check. A setup of a newer version waiting there is kept.
            string folder = UpdateFolder;
            UpdateVersion running = UpdateCurrentVersion;
            await Task.Run(() => UpdateClient.TidyInstalled(folder, running));

            if (!_settings.CheckForUpdates || !UpdatePolicy.IsDue(_settings.LastUpdateCheck, UpdateClock()))
            {
                return;
            }

            UpdateRelease release;
            UpdateClient client = UpdateClient;

            try
            {
                // On a thread of the pool: the lookup (and its DNS, proxy and TLS work) never holds the window's thread.
                release = await Task.Run(() => client.LatestAsync(CancellationToken.None));
            }
            catch (UpdateException e)
            {
                GeometryHelperLog.Warn("MainViewModel: the update check at start failed: " + e.Message, e);
                return;
            }

            NoteUpdateChecked();

            if (UpdatePolicy.ShouldNotify(UpdateCurrentVersion, release, _settings.SkippedUpdateVersion))
            {
                UpdateNotice = new UpdateNoticeViewModel(this, release);
            }
        }

        /// <summary>Keeps the time of an answer about the latest release in the settings: the start-up check waits 24 hours after it.</summary>
        // not translated: the reason a log of the settings gives
        internal void NoteUpdateChecked() => ChangeSettings(s => s.LastUpdateCheck = UpdateClock(), "an update check");

        /// <summary>Skip This Version: keeps the release's version in the settings, so that the notice at start is not shown for it.</summary>
        /// <param name="release">The release skipped.</param>
        internal void SkipUpdate(UpdateRelease release) =>
            ChangeSettings(
                s => s.SkippedUpdateVersion = release.Version.ToString(),
                CadTexts.Get("ui.main.skip-this-version")
            );

        /// <summary>The notice's Details: its release shown in Check for Updates with no new request, and the notice hidden.</summary>
        internal void ShowUpdateNoticeDetails()
        {
            UpdateRelease release = _updateNotice?.Release;
            UpdateNotice = null;

            if (release != null)
            {
                OpenCheckForUpdates(release);
            }
        }

        /// <summary>The notice's x: it is hidden until the next start.</summary>
        internal void DismissUpdateNotice() => UpdateNotice = null;

        /// <summary>
        /// Watches the drawings from the moment an update has asked about them, while its setup is hashed: what is given back says
        /// whether one open then has been edited since, or one opened since has changes.
        /// </summary>
        /// <param name="stop">Ends the watching and does no more: an install that ends unstarted leaves a text being typed open.</param>
        /// <returns>The question, true where the drawings must be asked about again; the words of an open text editor are kept first.</returns>
        internal Func<bool> WatchForEdits(out Action stop)
        {
            List<CadDocument> watched = _files.Values.Where(f => f.Document != null).Select(f => f.Document).ToList();
            bool edited = false;
            EventHandler<CadDocumentChangedEventArgs> changed = (sender, e) =>
                edited |= e.Kind != CadChangeKind.Saved && e.Kind != CadChangeKind.Regen;

            foreach (CadDocument document in watched)
            {
                document.Changed += changed;
            }

            stop = () =>
            {
                foreach (CadDocument document in watched)
                {
                    document.Changed -= changed;
                }
            };

            return () =>
            {
                // The words typed in the MTEXT editor meanwhile are a change too.
                KeepOpenTextEditor();
                return edited || UnsavedDocuments.Any(d => !watched.Contains(d));
            };
        }

        /// <summary>
        /// Gets whether the app may end now for an update, by the checks <see cref="ConfirmExit"/> makes: no drawing is being saved
        /// (said on the command line where one is), and a sheet set publish running is asked about as closing the app asks (keep the
        /// app open, wait for it, or cancel it). Any answer but go on says no, and the setup is not started.
        /// </summary>
        /// <returns>True where nothing holds the app back.</returns>
        internal bool CanExitForUpdate()
        {
            if (IsSaving)
            {
                Say(CadTexts.Get("ui.main.a-drawing-is-being-saved-choose"));
                return false;
            }

            return !HasActivePublish || ResolvePublishBeforeClose(true, null);
        }

        /// <summary>
        /// The programs of the user that run from a folder, or one below it, but are not one process, by file name, a name that is run
        /// more than once followed by how many (<c>OpenCAD2D.exe (2)</c>), in name order. A process whose path cannot be read is left out.
        /// </summary>
        /// <param name="folder">The folder, as the app's own.</param>
        /// <param name="own">The id of the process to leave out: this one.</param>
        /// <returns>The names.</returns>
        internal static IReadOnlyList<string> ProgramsUnder(string folder, int own)
        {
            folder = Path.GetFullPath(folder);

            if (!folder.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                folder += Path.DirectorySeparatorChar;
            }

            var names = new List<string>();

            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    try
                    {
                        string file = process.Id == own ? null : process.MainModule?.FileName;

                        if (file != null && file.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                        {
                            names.Add(Path.GetFileName(file));
                        }
                    }
                    catch (Exception e)
                        when (e is System.ComponentModel.Win32Exception
                            || e is InvalidOperationException
                            || e is NotSupportedException
                        )
                    {
                        // A process whose path cannot be read is not one of the app's: it is another user's or the system's.
                    }
                }
            }

            return names
                .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.Key, StringComparer.Ordinal)
                .Select(g =>
                    g.Count() == 1 ? g.Key : g.Key + " (" + g.Count().ToString(CultureInfo.InvariantCulture) + ")"
                )
                .ToList();
        }

        /// <summary>
        /// Makes the handler the update requests go through: it follows no redirect (the client follows its own, checking each address)
        /// and sends the credentials of the Windows user to a proxy that asks for them, as <c>DefaultProxyCredentials</c> where the
        /// target has it (net8.0-windows, the one the app runs on) and, on .NET Framework, as the credentials of the system proxy.
        /// </summary>
        /// <returns>The handler.</returns>
        internal static HttpClientHandler UpdateHandler()
        {
            var handler = new HttpClientHandler { AllowAutoRedirect = false };
#if NET8_0_OR_GREATER
            handler.DefaultProxyCredentials = System.Net.CredentialCache.DefaultCredentials;
#else
            System.Net.IWebProxy proxy = System.Net.WebRequest.GetSystemWebProxy();
            proxy.Credentials = System.Net.CredentialCache.DefaultCredentials;
            handler.Proxy = proxy;
#endif
            return handler;
        }

        /// <summary>
        /// Ends the app once its setup has started and the drawings were asked about: the window closes, and its own question about
        /// drawings with changes is not asked a second time.
        /// </summary>
        internal void ExitForUpdate()
        {
            _exitForUpdate = true;
            Quit();
        }
    }
}
