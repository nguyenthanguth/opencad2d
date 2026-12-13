using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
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
            new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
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
            "Last checked: "
            + (
                _settings.LastUpdateCheck == null
                    ? "never"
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
                Say("Check for Updates is shown by the window.");
                return null;
            }

            CheckForUpdatesViewModel open = _updates;

            if (open != null && !open.IsClosed)
            {
                if (!open.IsBusy && open.State != CheckForUpdatesState.Ready)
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
        /// written to the log and is no one's business: the next start asks again.
        /// </summary>
        /// <returns>A task that ends when the check has.</returns>
        internal async Task CheckForUpdatesAtStartAsync()
        {
            if (!_settings.CheckForUpdates || !UpdatePolicy.IsDue(_settings.LastUpdateCheck, UpdateClock()))
            {
                return;
            }

            UpdateRelease release;

            try
            {
                release = await UpdateClient.LatestAsync(CancellationToken.None);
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
        internal void NoteUpdateChecked() => ChangeSettings(s => s.LastUpdateCheck = UpdateClock(), "an update check");

        /// <summary>Skip This Version: keeps the release's version in the settings, so that the notice at start is not shown for it.</summary>
        /// <param name="release">The release skipped.</param>
        internal void SkipUpdate(UpdateRelease release) =>
            ChangeSettings(s => s.SkippedUpdateVersion = release.Version.ToString(), "Skip This Version");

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
