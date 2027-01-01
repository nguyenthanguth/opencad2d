using System;
using System.Collections.Generic;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    // CAD standards in the window: the STANDARDS and CHECKSTANDARDS dialogs, the status bar icon of a drawing with standards
    // files, and the balloon or the alert of a violation made while drawing. A session with no window has none of these.
    public sealed partial class MainViewModel
    {
        private StandardsNoticeViewModel _standardsNotice;
        private DispatcherTimer _standardsNoticeTimer;
        private IReadOnlyList<CadDwsProblem> _standardsAlertDue;
        private CadDwsProblem _standardsFixAt;
        private ICommand _standardsIconCommand;
        private ICommand _configureStandardsCommand;
        private ICommand _standardsSettingsCommand;

        /// <summary>Gets or sets how the workspace shows Configure Standards; true once it is answered.</summary>
        public Func<ConfigureStandardsViewModel, bool> ShowConfigureStandards { get; set; }

        /// <summary>Gets or sets how the workspace shows Check Standards and its Check Complete; true once they are closed.</summary>
        public Func<CheckStandardsViewModel, bool> ShowCheckStandards { get; set; }

        /// <summary>Gets or sets how the workspace shows CAD Standards Settings; true for OK.</summary>
        public Func<StandardsSettingsViewModel, bool> ShowStandardsSettings { get; set; }

        /// <summary>Gets or sets how the workspace shows the alert of a violation; true for Fix.</summary>
        public Func<StandardsAlertViewModel, bool> ShowStandardsAlert { get; set; }

        /// <summary>Gets or sets how the workspace asks to associate standards files where CHECKSTANDARDS finds none; true for OK.</summary>
        public Func<bool> ConfirmAssociateStandards { get; set; }

        /// <summary>How an alert due is shown once the command that made the violation has ended; the dispatcher's, or a test's.</summary>
        internal Action<Action> StandardsPost { get; set; } =
            action => Dispatcher.CurrentDispatcher.BeginInvoke(action);

        /// <summary>Gets whether the status bar shows the standards icon: the drawing has standards files and STANDARDSVIOLATION is 2.</summary>
        public bool HasStandardsIcon =>
            _settings.StandardsNotification == 2 && _current?.Standards?.HasStandards == true;

        /// <summary>Gets whether a violation was made since the last check: the icon shows the amber mark, else the green tick.</summary>
        public bool IsStandardsViolated => _current?.Standards?.HasViolation == true;

        /// <summary>Gets the standards icon's tooltip.</summary>
        public string StandardsIconToolTip =>
            IsStandardsViolated
                ? CadTexts.Get("ui.main.tip.a-standards-violation-since-the-last")
                : CadTexts.Get("ui.main.tip.standards-files-are-associated-with-this");

        /// <summary>Gets or sets Enable standards notifications of the icon's menu: STANDARDSVIOLATION 2, else 0.</summary>
        public bool StandardsNotificationsEnabled
        {
            get => _settings.StandardsNotification != 0;
            set
            {
                ChangeSettings(s => s.StandardsNotification = value ? 2 : 0);
                RaiseStandards();
            }
        }

        /// <summary>Gets the balloon above the status bar; null where there is none.</summary>
        public StandardsNoticeViewModel StandardsNotice
        {
            get => _standardsNotice;
            private set
            {
                if (Set(ref _standardsNotice, value))
                {
                    Raise(nameof(HasStandardsNotice));
                }
            }
        }

        /// <summary>Gets whether the balloon is shown.</summary>
        public bool HasStandardsNotice => _standardsNotice != null;

        /// <summary>Gets the command of the status bar icon: CHECKSTANDARDS.</summary>
        public ICommand StandardsIconCommand =>
            _standardsIconCommand
            ?? (_standardsIconCommand = new DelegateCommand(_ => StartStandardsCommand("CHECKSTANDARDS")));

        /// <summary>Gets the command of Configure Standards of the icon's menu: STANDARDS.</summary>
        public ICommand ConfigureStandardsCommand =>
            _configureStandardsCommand
            ?? (_configureStandardsCommand = new DelegateCommand(_ => StartStandardsCommand("STANDARDS")));

        /// <summary>Gets the command of Settings of the icon's menu.</summary>
        public ICommand StandardsSettingsCommand =>
            _standardsSettingsCommand
            ?? (_standardsSettingsCommand = new DelegateCommand(_ => ShowStandardsSettingsDialog()));

        /// <summary>Takes the balloon away.</summary>
        public void DismissStandardsNotice()
        {
            _standardsNoticeTimer?.Stop();
            StandardsNotice = null;
        }

        private void StartStandardsCommand(string name)
        {
            DismissStandardsNotice();

            if (_current != null && !_current.Session.IsRunning)
            {
                StartCommand(name);
            }
        }

        /// <summary>Watches the drawing shown for violations, from the state it has now.</summary>
        private void WatchStandards(KnownFile file)
        {
            if (file?.Document == null || file.Session == null)
            {
                return;
            }

            if (file.Standards == null || !ReferenceEquals(file.Standards.Document, file.Document))
            {
                file.Standards?.Dispose();
                var watch = new CadStandardsWatch(file.Document) { Kinds = StandardsKinds() };
                watch.Changed += (s, e) => RaiseStandards();
                watch.Violated += (s, e) => TellViolation(file, e.Problems);
                file.Standards = watch;
                EventHandler<CadCommandEventArgs> ended = (s, e) => AlertViolation(file);
                file.Session.CommandEnded += ended;
                file.Session.CommandCancelled += ended;
                file.Session.CommandFailed += ended;

                if (watch.HasStandards && watch.Missing.Count > 0 && _settings.StandardsNotification == 2)
                {
                    Balloon(
                        CadTexts.Get("ui.main.title.missing-standards-file"),
                        CadTexts.Get("ui.main.one-or-more-standards-files-associated"),
                        CadTexts.Get("ui.main.run-configure-standards"),
                        "STANDARDS"
                    );
                }
            }

            RaiseStandards();
        }

        private List<CadDwsKind> StandardsKinds()
        {
            var kinds = new List<CadDwsKind>();

            if (_settings.StandardsCheckDimensionStyles)
            {
                kinds.Add(CadDwsKind.DimensionStyle);
            }

            if (_settings.StandardsCheckLayers)
            {
                kinds.Add(CadDwsKind.Layer);
            }

            if (_settings.StandardsCheckLinetypes)
            {
                kinds.Add(CadDwsKind.Linetype);
            }

            if (_settings.StandardsCheckMultileaderStyles)
            {
                kinds.Add(CadDwsKind.MultileaderStyle);
            }

            if (_settings.StandardsCheckTextStyles)
            {
                kinds.Add(CadDwsKind.TextStyle);
            }

            return kinds;
        }

        private void RaiseStandards()
        {
            Raise(nameof(HasStandardsIcon));
            Raise(nameof(IsStandardsViolated));
            Raise(nameof(StandardsIconToolTip));
            Raise(nameof(StandardsNotificationsEnabled));
        }

        private void TellViolation(KnownFile file, IReadOnlyList<CadDwsProblem> problems)
        {
            if (!ReferenceEquals(file, _current))
            {
                return;
            }

            if (_settings.StandardsNotification == 2)
            {
                Balloon(
                    CadTexts.Get("ui.main.title.standards-violation"),
                    StandardsAlertViewModel.Words(problems[0])
                        + (
                            problems[0].IsNameProblem
                                ? " is not in the standards files of this drawing."
                                : " is not as the standards files of this drawing have it."
                        ),
                    CadTexts.Get("ui.main.run-check-standards"),
                    "CHECKSTANDARDS"
                );
            }
            else if (_settings.StandardsNotification == 1 && !IsUnattended(file))
            {
                _standardsAlertDue = problems;

                if (!file.Session.IsRunning)
                {
                    AlertViolation(file);
                }
            }
        }

        // Whether a routine, a script or a program is at work, which no alert is to stop; the icon still tells of it.
        private static bool IsUnattended(KnownFile file) =>
            CadRemoteServer.IsServing
            || file.Session.RunsForLisp
            || file.Session.IsLispFeeding
            || file.Session.IsScriptRunning
            || file.Session.IsProgramFeeding;

        // Once, when the command that made the violation has ended.
        private void AlertViolation(KnownFile file)
        {
            IReadOnlyList<CadDwsProblem> due = _standardsAlertDue;

            if (due == null || !ReferenceEquals(file, _current) || ShowStandardsAlert == null)
            {
                return;
            }

            _standardsAlertDue = null;
            StandardsPost(() =>
            {
                var alert = new StandardsAlertViewModel(due);
                bool fix = ShowStandardsAlert(alert);

                if (alert.DontShowAgain)
                {
                    ChangeSettings(s => s.StandardsNotification = 0);
                    RaiseStandards();
                }

                if (fix)
                {
                    _standardsFixAt = alert.Problem;
                    StartStandardsCommand("CHECKSTANDARDS");
                    _standardsFixAt = null;
                }
            });
        }

        private void Balloon(string title, string detail, string action, string command)
        {
            _standardsNoticeTimer?.Stop();
            StandardsNotice = new StandardsNoticeViewModel(
                title,
                detail,
                action,
                new DelegateCommand(_ => StartStandardsCommand(command)),
                new DelegateCommand(_ => DismissStandardsNotice())
            );

            if (_standardsNoticeTimer == null)
            {
                _standardsNoticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                _standardsNoticeTimer.Tick += (s, e) => DismissStandardsNotice();
            }

            _standardsNoticeTimer.Start();
        }

        private void OnStandardsRequested(CadUiRequestEventArgs e)
        {
            switch (e.Payload)
            {
                case CadStandardsConfigureRequest configure when ShowConfigureStandards != null:
                    e.Handled = ConfigureStandards(configure);
                    return;
                case CadCheckStandardsRequest check when ShowCheckStandards != null:
                    e.Handled = CheckStandards(check);
                    return;
            }
        }

        private bool ConfigureStandards(CadStandardsConfigureRequest request)
        {
            var model = new ConfigureStandardsViewModel(request, _settings, UpdateCurrentVersion.ToString())
            {
                ShowSettings = ShowStandardsSettingsDialog,
            };
            bool answered = ShowConfigureStandards(model);

            if (request.Action == CadDialogAction.Ok)
            {
                ChangeSettings(model.SavePlugins);

                if (_current?.Standards != null)
                {
                    _current.Standards.Kinds = StandardsKinds();
                }
            }

            return answered;
        }

        private bool CheckStandards(CadCheckStandardsRequest request)
        {
            if (!request.HasFiles)
            {
                if (_current != null && IsUnattended(_current))
                {
                    _current.Session.Write(CadTexts.Get("ui.main.there-are-no-standards-files-associated"));
                    return true;
                }

                if (ConfirmAssociateStandards?.Invoke() == true && ShowConfigureStandards != null)
                {
                    var configure = new CadStandardsConfigureRequest(request.Document);
                    ConfigureStandards(configure);

                    if (configure.Action == CadDialogAction.Ok)
                    {
                        configure.Apply();
                    }
                }

                if (!request.HasFiles)
                {
                    return true;
                }
            }

            var model = new CheckStandardsViewModel(request, _settings) { ShowSettings = ShowStandardsSettingsDialog };

            if (_standardsFixAt != null)
            {
                model.GoTo(_standardsFixAt.Kind, _standardsFixAt.Name);
            }

            DismissStandardsNotice();
            bool answered = ShowCheckStandards(model);
            _current?.Standards?.Acknowledge();
            return answered;
        }

        private void ShowStandardsSettingsDialog()
        {
            if (ShowStandardsSettings == null || _current?.Document == null)
            {
                return;
            }

            var model = new StandardsSettingsViewModel(_settings, CadDwsCheck.Paths(_current.Document.Database));

            if (ShowStandardsSettings(model))
            {
                ChangeSettings(model.Save);
                RaiseStandards();
            }
        }
    }
}
