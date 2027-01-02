using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Tests;
using OpenCAD2D.Updates;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Check for Updates and the start-up notice (UPD), over a fake server: the dialog's states in turn (checking, up to date,
    /// available, downloading, ready, no connection, digest mismatch, setup failed), what each button does, the install that asks
    /// about the drawings as closing the app does and then starts the setup (a fake starter: no setup is ever run), the check at
    /// start and its notice, CHECKUPDATES, the Updates group of Options, and the Help button and its menu on the title bar. No
    /// test touches the network or shows a window, and the settings file and the download folder are temporary ones.
    /// </summary>
    public sealed class UpdateDialogTests : IDisposable
    {
        private static readonly DateTime Start = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        private static readonly byte[] Setup = FakeUpdateServer.Setup(250000);

        private readonly TestFolder _folder = new TestFolder();
        private readonly FakeUpdateServer _server = new FakeUpdateServer();
        private readonly List<IDisposable> _disposables = new List<IDisposable>();
        private readonly List<CheckForUpdatesViewModel> _shown = new List<CheckForUpdatesViewModel>();
        private readonly List<string> _guides = new List<string>();
        private readonly List<string> _links = new List<string>();
        private DateTime _now = Start;

        public void Dispose()
        {
            foreach (IDisposable item in _disposables)
            {
                item.Dispose();
            }

            _folder.Dispose();
        }

        private string SettingsFile => Path.Combine(_folder.FullPath, "settings.json");

        private string UpdateFolder => Path.Combine(_folder.FullPath, "update");

        private static UpdateVersion V(string text)
        {
            Assert.True(UpdateVersion.TryParse(text, out UpdateVersion version), text);
            return version;
        }

        /// <summary>A view model on a settings file and a download folder of its own, over the fake server, with no browser to open and no setup to start.</summary>
        private MainViewModel Model(string current = "3.1.0")
        {
            var model = new MainViewModel { SettingsPath = SettingsFile };
            model.UpdateCurrentVersion = V(current);
            HttpClient http = _server.Client();
            _disposables.Add(http);
            model.UpdateClient = new UpdateClient(http, model.UpdateCurrentVersion);
            model.UpdateFolder = UpdateFolder;
            model.ProgramsInUse = () => Array.Empty<string>();
            model.UpdateClock = () => _now;
            model.OpenGuide = _guides.Add;
            model.OpenLink = address =>
            {
                _links.Add(address);
                return true;
            };
            model.ShowCheckForUpdates = _shown.Add;
            return model;
        }

        private void Serve(
            string version = "3.2.0",
            byte[] setup = null,
            string notes = "## New\n\n- First\n- Second",
            string digest = null
        )
        {
            byte[] bytes = setup ?? Setup;
            _server.Respond = (request, cancel) =>
                Task.FromResult(
                    request.RequestUri.Host == "api.github.com"
                        ? FakeUpdateServer.Json(FakeUpdateServer.Release(version, bytes, notes, digest))
                        : FakeUpdateServer.File(bytes)
                );
        }

        private static async Task<CheckForUpdatesViewModel> Looked(MainViewModel model)
        {
            CheckForUpdatesViewModel dialog = model.OpenCheckForUpdates();
            Assert.NotNull(dialog);
            await dialog.Completion;
            return dialog;
        }

        private static async Task<CheckForUpdatesViewModel> Downloaded(MainViewModel model)
        {
            CheckForUpdatesViewModel dialog = await Looked(model);
            Assert.Equal(CheckForUpdatesState.Available, dialog.State);
            dialog.DownloadCommand.Execute(null);
            await dialog.Completion;
            Assert.Equal(CheckForUpdatesState.Ready, dialog.State);
            return dialog;
        }

        private static string Local(DateTime utc, string format) =>
            DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString(format, CultureInfo.InvariantCulture);

        private static void AddLine(MainViewModel model)
        {
            CadDocument document = model.Document;
            Assert.True(
                document
                    .ApplyEdit("LINE", null, scope =>
                        scope.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)))
                    )
                    .Succeeded
            );
        }

        // ---- Checking

        [Fact]
        public async Task TheDialog_StartsChecking_WithACancelAndNothingElse_ThenShowsWhatWasFound()
        {
            MainViewModel model = Model();
            Serve();
            var gate = new TaskCompletionSource<bool>();
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> serve = _server.Respond;
            _server.Respond = async (request, cancel) =>
            {
                await gate.Task;
                return await serve(request, cancel);
            };

            CheckForUpdatesViewModel dialog = model.OpenCheckForUpdates();

            Assert.Same(dialog, Assert.Single(_shown));
            Assert.Equal(CheckForUpdatesState.Checking, dialog.State);
            Assert.True(dialog.IsBusy);
            Assert.Equal("Checking for updates...", dialog.Headline);
            Assert.Equal("Looking up the latest release of OpenCAD2D on GitHub.", dialog.Line);
            Assert.False(dialog.HasSecondLine);
            Assert.True(dialog.ShowsCancel);
            Assert.False(dialog.ShowsClose);
            Assert.False(dialog.ShowsHelp);
            Assert.False(dialog.ShowsRetry);

            gate.SetResult(true);
            await dialog.Completion;

            Assert.Equal(CheckForUpdatesState.Available, dialog.State);
        }

        [Fact]
        public async Task CancelWhileChecking_CancelsTheRequest_AndClosesTheDialog()
        {
            MainViewModel model = Model();
            _server.Respond = async (request, cancel) =>
            {
                await Task.Delay(Timeout.Infinite, cancel);
                return FakeUpdateServer.Status(HttpStatusCode.OK);
            };
            CheckForUpdatesViewModel dialog = model.OpenCheckForUpdates();
            int closes = 0;
            dialog.CloseRequested += (s, e) => closes++;

            dialog.CancelCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(1, closes);
            Assert.True(dialog.IsClosed);
            Assert.Equal(CheckForUpdatesState.Checking, dialog.State);

            // The lookup runs on a thread of the pool: cancelled at once, it may never have sent its request.
            Assert.InRange(_server.Requests.Count, 0, 1);
        }

        // ---- Up to date

        [Fact]
        public async Task WhenTheLatestIsTheRunningVersion_TheDialogSaysSo_WithWhenItWasChecked()
        {
            MainViewModel model = Model("3.2.0");
            Serve("3.2.0");

            CheckForUpdatesViewModel dialog = await Looked(model);

            Assert.Equal(CheckForUpdatesState.UpToDate, dialog.State);
            Assert.Equal("OpenCAD2D 3.2.0 is the latest version.", dialog.Headline);
            Assert.Equal("You have the newest release.", dialog.Line);
            Assert.Equal("Last checked: " + Local(_now, "yyyy-MM-dd HH:mm"), dialog.SecondLine);
            Assert.True(dialog.ShowsClose);
            Assert.True(dialog.ShowsHelp);
            Assert.False(dialog.ShowsCancel);
            Assert.False(dialog.ShowsRetry);
        }

        [Fact]
        public async Task ARunningVersionNewerThanTheLatest_IsUpToDateToo()
        {
            MainViewModel model = Model("3.3.0");
            Serve("3.2.0");

            Assert.Equal(CheckForUpdatesState.UpToDate, (await Looked(model)).State);
        }

        // ---- Available

        [Fact]
        public async Task AnUpdate_ShowsTheFacts_TheNotesAsPlainLines_AndTheFourButtons()
        {
            MainViewModel model = Model();
            Serve(notes: "## New\n\n- First **item**\n- Second\n\nSee [the site](https://opencad2d.com).");

            CheckForUpdatesViewModel dialog = await Looked(model);

            Assert.Equal(CheckForUpdatesState.Available, dialog.State);
            Assert.Equal("A newer version of OpenCAD2D is available.", dialog.Headline);
            Assert.Equal("Installing it closes OpenCAD2D and opens it again; your settings are kept.", dialog.Line);
            Assert.Equal("3.1.0", dialog.InstalledVersion);
            Assert.Equal("3.2.0", dialog.NewVersion);
            Assert.Equal(Local(new DateTime(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc), "yyyy-MM-dd"), dialog.Released);
            Assert.Equal("OpenCAD2D-Setup-3.2.0.exe, 0.2 MB", dialog.DownloadText);
            Assert.Equal("Download and Install", dialog.DownloadCaption);
            Assert.Equal(
                new[]
                {
                    ("New", true, false),
                    ("First item", false, true),
                    ("Second", false, true),
                    ("See the site.", false, false),
                },
                dialog.Notes.Select(n => (n.Text, n.IsHeading, n.IsBullet))
            );
            Assert.True(dialog.IsAvailable);
            Assert.True(dialog.ShowsHelp);
            Assert.False(dialog.ShowsCancel);
            Assert.False(dialog.ShowsClose);
            Assert.False(dialog.ShowsRetry);
            Assert.Single(_server.Requests);
        }

        [Fact]
        public async Task EveryAnswerAboutTheLatestRelease_IsKeptInTheSettings_AsTheTimeOfTheLastCheck()
        {
            MainViewModel model = Model();
            Serve();

            await Looked(model);

            Assert.Equal(_now, model.Settings.LastUpdateCheck);
            Assert.Equal(_now, GlobalSettings.Load(SettingsFile).LastUpdateCheck);
            Assert.Equal("Last checked: " + Local(_now, "yyyy-MM-dd HH:mm"), model.LastUpdateCheckText);
        }

        [Fact]
        public void BeforeAnyCheck_TheLastCheckedLineSaysNever()
        {
            Assert.Equal("Last checked: never", Model().LastUpdateCheckText);
        }

        [Fact]
        public async Task SkipThisVersion_KeepsTheVersionInTheSettings_AndClosesTheDialog()
        {
            MainViewModel model = Model();
            Serve();
            CheckForUpdatesViewModel dialog = await Looked(model);
            int closes = 0;
            dialog.CloseRequested += (s, e) => closes++;

            dialog.SkipCommand.Execute(null);

            Assert.Equal("3.2.0", model.Settings.SkippedUpdateVersion);
            Assert.Equal("3.2.0", GlobalSettings.Load(SettingsFile).SkippedUpdateVersion);
            Assert.Equal(1, closes);
            Assert.True(dialog.IsClosed);
        }

        [Fact]
        public async Task RemindMeLater_ClosesTheDialog_AndSkipsNothing()
        {
            MainViewModel model = Model();
            Serve();
            CheckForUpdatesViewModel dialog = await Looked(model);
            int closes = 0;
            dialog.CloseRequested += (s, e) => closes++;

            dialog.LaterCommand.Execute(null);

            Assert.Equal(string.Empty, model.Settings.SkippedUpdateVersion);
            Assert.Equal(1, closes);
        }

        [Fact]
        public async Task Help_OpensTheGuideAtItsPageOnUpdates()
        {
            MainViewModel model = Model();
            Serve();
            CheckForUpdatesViewModel dialog = await Looked(model);

            dialog.HelpCommand.Execute(null);

            Assert.Equal(CadHelp.Guide + "app.html#updates", Assert.Single(_guides));
        }

        // ---- The website's link instead of GitHub's API

        [Fact]
        public async Task WhereOnlyTheWebsiteAnswers_TheUpdateIsShownWithAPageToOpen_NotASetupToInstall()
        {
            MainViewModel model = Model();
            _server.Route(
                new Dictionary<string, Func<HttpResponseMessage>>
                {
                    ["https://api.github.com/repos/nguyenthanguth/opencad2d/releases/latest"] = () =>
                        FakeUpdateServer.Status(HttpStatusCode.Forbidden),
                    ["https://opencad2d.com/download/windows"] = () =>
                        FakeUpdateServer.Redirect(
                            "https://github.com/nguyenthanguth/opencad2d/releases/download/v3.2.0/OpenCAD2D-Setup-3.2.0.exe"
                        ),
                }
            );

            CheckForUpdatesViewModel dialog = await Looked(model);

            Assert.Equal(CheckForUpdatesState.Available, dialog.State);
            Assert.Equal("3.2.0", dialog.NewVersion);
            Assert.Equal("Open Download Page", dialog.DownloadCaption);
            Assert.False(dialog.HasReleased);
            Assert.False(dialog.HasDownloadText);
            Assert.Equal(
                "The notes of this release are on the website, opencad2d.com/download.",
                Assert.Single(dialog.Notes).Text
            );

            dialog.DownloadCommand.Execute(null);

            Assert.Equal("https://opencad2d.com/download", Assert.Single(_links));
            Assert.Equal(CheckForUpdatesState.Available, dialog.State);
            Assert.Equal(2, _server.Requests.Count);
        }

        // ---- No connection

        [Fact]
        public async Task WhereNothingAnswers_TheDialogSaysSo_WithTheCauseAndTheHost_AndRetryAsksAgain()
        {
            MainViewModel model = Model();
            _server.Respond = (request, cancel) => throw new HttpRequestException("No such host is known.");

            CheckForUpdatesViewModel dialog = await Looked(model);

            Assert.Equal(CheckForUpdatesState.NoConnection, dialog.State);
            Assert.Equal("Could not reach the update server.", dialog.Headline);
            Assert.Equal("Check the internet connection or the proxy, then try again.", dialog.Line);
            Assert.Equal("Details: No such host is known. (api.github.com)", dialog.SecondLine);
            Assert.True(dialog.ShowsRetry);
            Assert.True(dialog.ShowsClose);
            Assert.False(dialog.ShowsHelp);
            Assert.Null(model.Settings.LastUpdateCheck);

            Serve();
            dialog.RetryCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(CheckForUpdatesState.Available, dialog.State);
        }

        // ---- Downloading and ready

        [Fact]
        public async Task Download_ShowsTheFileAndAProgressBar_ThenReady_WithTheFileCheckedAndKept()
        {
            MainViewModel model = Model();
            Serve();
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> serve = _server.Respond;
            var gate = new TaskCompletionSource<bool>();
            CheckForUpdatesViewModel dialog = await Looked(model);
            _server.Respond = async (request, cancel) =>
            {
                await gate.Task;
                return await serve(request, cancel);
            };

            dialog.DownloadCommand.Execute(null);

            Assert.Equal(CheckForUpdatesState.Downloading, dialog.State);
            Assert.Equal("Downloading OpenCAD2D 3.2.0...", dialog.Headline);
            Assert.Equal("OpenCAD2D-Setup-3.2.0.exe", dialog.Line);
            Assert.True(dialog.IsBusy);
            Assert.True(dialog.ShowsCancel);
            Assert.False(dialog.ShowsHelp);
            Assert.Equal(0, dialog.Percent);

            gate.SetResult(true);
            await dialog.Completion;

            Assert.Equal(CheckForUpdatesState.Ready, dialog.State);
            Assert.Equal("OpenCAD2D 3.2.0 is downloaded and verified.", dialog.Headline);
            Assert.Equal("The file matches the SHA-256 published with the release.", dialog.Line);
            Assert.Equal("No drawing has unsaved changes.", dialog.UnsavedText);
            Assert.Equal(Path.Combine(UpdateFolder, "OpenCAD2D-Setup-3.2.0.exe"), dialog.SetupPath);
            Assert.Equal(Setup, File.ReadAllBytes(dialog.SetupPath));
            Assert.True(dialog.ShowsCancel);
            Assert.False(dialog.ShowsClose);
            Assert.False(dialog.ShowsRetry);
        }

        [Fact]
        public async Task TheReadyState_NamesTheDrawingsWithChanges()
        {
            MainViewModel model = Model();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model);
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "b.dxf"));
            AddLine(model);
            Serve();

            CheckForUpdatesViewModel dialog = await Downloaded(model);

            Assert.Equal(
                "2 drawings have unsaved changes: a.dxf, b.dxf. You are asked to save each one before the setup runs.",
                dialog.UnsavedText
            );
        }

        [Fact]
        public async Task TheReadyState_SaysOneDrawingInTheSingular()
        {
            MainViewModel model = Model();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model);
            Serve();

            CheckForUpdatesViewModel dialog = await Downloaded(model);

            Assert.Equal(
                "1 drawing has unsaved changes: a.dxf. You are asked to save it before the setup runs.",
                dialog.UnsavedText
            );
        }

        [Fact]
        public async Task CancelWhileDownloading_StopsIt_DeletesTheFile_AndClosesTheDialog()
        {
            MainViewModel model = Model();
            Serve();
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> serve = _server.Respond;
            _server.Respond = (request, cancel) =>
            {
                if (request.RequestUri.Host == "api.github.com")
                {
                    return serve(request, cancel);
                }

                var answer = FakeUpdateServer.Status(HttpStatusCode.OK);
                answer.Content = new StreamContent(new Stalls(Setup));
                answer.Content.Headers.ContentLength = Setup.Length;
                return Task.FromResult(answer);
            };
            CheckForUpdatesViewModel dialog = await Looked(model);
            dialog.DownloadCommand.Execute(null);
            Assert.True(SpinWait.SpinUntil(() => _server.Requests.Count == 2, TimeSpan.FromSeconds(10)));
            Assert.Equal(CheckForUpdatesState.Downloading, dialog.State);
            Assert.True(dialog.IsBusy);
            Assert.True(dialog.ShowsCancel);

            dialog.CancelCommand.Execute(null);
            await dialog.Completion;

            Assert.True(dialog.IsClosed);
            Assert.Empty(Directory.GetFileSystemEntries(UpdateFolder));
        }

        // ---- A download that is not the file published

        [Fact]
        public async Task ADownloadThatDoesNotMatch_IsDeleted_AndTheDialogShowsBothDigests_ThenRetryDownloadsAgain()
        {
            MainViewModel model = Model();
            byte[] published = FakeUpdateServer.Setup(250000, 7);
            _server.Respond = (request, cancel) =>
                Task.FromResult(
                    request.RequestUri.Host == "api.github.com"
                        ? FakeUpdateServer.Json(FakeUpdateServer.Release("3.2.0", published))
                        : FakeUpdateServer.File(Setup)
                );
            CheckForUpdatesViewModel dialog = await Looked(model);

            dialog.DownloadCommand.Execute(null);
            await dialog.Completion;

            string expected = FakeUpdateServer.Sha(published);
            string actual = FakeUpdateServer.Sha(Setup);
            Assert.Equal(CheckForUpdatesState.DigestMismatch, dialog.State);
            Assert.Equal("The download did not match the published file and was deleted.", dialog.Headline);
            Assert.Equal(
                "Nothing was installed. Try again; if it happens again, download the setup from opencad2d.com.",
                dialog.Line
            );
            Assert.True(dialog.HasHashes);
            Assert.Equal(expected.Substring(0, 8) + "…" + expected.Substring(56), dialog.ExpectedHash);
            Assert.Equal(actual.Substring(0, 8) + "…" + actual.Substring(56), dialog.ActualHash);
            Assert.Empty(Directory.GetFileSystemEntries(UpdateFolder));
            Assert.True(dialog.ShowsRetry);
            Assert.True(dialog.ShowsClose);

            Serve(setup: published);
            dialog.RetryCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(CheckForUpdatesState.Ready, dialog.State);
        }

        [Fact]
        public async Task AReleaseWithNoDigest_IsNotDownloaded_AndTheDialogSaysWhy()
        {
            MainViewModel model = Model();
            Serve(digest: string.Empty);
            CheckForUpdatesViewModel dialog = await Looked(model);

            dialog.DownloadCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(CheckForUpdatesState.DigestMismatch, dialog.State);
            Assert.Equal("The release has no published SHA-256, so the download was not installed.", dialog.Headline);
            Assert.False(dialog.HasHashes);
            Assert.Single(_server.Requests);
            Assert.False(Directory.Exists(UpdateFolder));
        }

        // ---- Installing

        [Fact]
        public async Task InstallAndRestart_AsksAboutTheDrawingsOnce_StartsTheSetupSilently_AndEndsTheAppWithoutAskingAgain()
        {
            MainViewModel model = Model();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model);
            int asked = 0;
            model.AskSaveAll = list =>
            {
                asked++;
                return CadSaveChoice.DontSave;
            };
            System.Diagnostics.ProcessStartInfo started = null;
            model.StartSetup = info => started = info;
            int quits = 0;
            model.QuitRequested += (s, e) => quits++;
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(1, asked);
            Assert.Equal(dialog.SetupPath, started.FileName);
            Assert.Equal(
                "/SILENT /NORESTART /NORESTARTAPPLICATIONS /CLOSEAPPLICATIONS /RELAUNCH=1 /LANG=english",
                started.Arguments
            );
            Assert.Equal(1, quits);
            Assert.True(dialog.IsClosed);

            // The window's own question, as it closes, is not asked a second time.
            Assert.True(model.ConfirmExit());
            Assert.Equal(1, asked);
        }

        [Theory]
        [InlineData(CadSaveChoice.DontSave, false)]
        [InlineData(CadSaveChoice.Cancel, false)]
        [InlineData(CadSaveChoice.DontSave, true)]
        public async Task ADrawingChangedWhileTheSetupIsHashed_IsAskedAboutAgain(
            CadSaveChoice second,
            bool openedMeanwhile
        )
        {
            MainViewModel model = Model();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model);
            int asked = 0;
            model.AskSaveAll = list => ++asked == 1 ? CadSaveChoice.DontSave : second;
            bool started = false;
            model.StartSetup = info => started = true;
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            dialog.SetupHeld = () =>
            {
                if (openedMeanwhile)
                {
                    model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "b.dxf"));
                }

                AddLine(model);
            };

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(2, asked);
            Assert.Equal(second != CadSaveChoice.Cancel, started);
            Assert.Equal(second != CadSaveChoice.Cancel, dialog.IsClosed);
        }

        [Fact]
        public async Task AnInstallThatEndsUnstarted_LeavesATextBeingTypedOpen()
        {
            MainViewModel model = Model();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            model.StartSetup = info => { };
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            dialog.SetupHeld = () =>
            {
                model.Execute("MTEXT");
                model.Execute("0,0");
                model.Execute("100,100");
                Assert.True(model.IsMTextEditorShown);
                dialog.CancelCommand.Execute(null);
            };

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.True(model.IsMTextEditorShown);
        }

        [Fact]
        public async Task Cancel_OnTheQuestionAboutTheDrawings_KeepsTheAppTheDialogAndTheFile_AndStartsNothing()
        {
            MainViewModel model = Model();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model);
            model.AskSaveAll = list => CadSaveChoice.Cancel;
            bool started = false;
            model.StartSetup = info => started = true;
            int quits = 0;
            model.QuitRequested += (s, e) => quits++;
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.False(started);
            Assert.Equal(0, quits);
            Assert.False(dialog.IsClosed);
            Assert.Equal(CheckForUpdatesState.Ready, dialog.State);
            Assert.True(File.Exists(dialog.SetupPath));
        }

        [Fact]
        public async Task ASetupThatWillNotStart_ShowsWhy_KeepsTheAppOpen_AndRetryGoesBackToReady()
        {
            MainViewModel model = Model();
            model.StartSetup = info => throw new Win32Exception(1223);
            int quits = 0;
            model.QuitRequested += (s, e) => quits++;
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(CheckForUpdatesState.SetupFailed, dialog.State);
            Assert.Equal("The setup could not be started.", dialog.Headline);
            Assert.Equal("OpenCAD2D was not changed and is still open.", dialog.Line);
            Assert.Equal("Details: " + new Win32Exception(1223).Message + " (error 1223)", dialog.SecondLine);
            Assert.Equal(0, quits);
            Assert.False(dialog.IsClosed);
            Assert.True(dialog.ShowsRetry);
            Assert.True(dialog.ShowsClose);

            dialog.RetryCommand.Execute(null);

            Assert.Equal(CheckForUpdatesState.Ready, dialog.State);
        }

        [Fact]
        public async Task AFileChangedAfterItWasChecked_IsCheckedAgainBeforeUse_DeletedAndNeverStarted()
        {
            MainViewModel model = Model();
            int asked = 0;
            model.AskSaveAll = list =>
            {
                asked++;
                return CadSaveChoice.DontSave;
            };
            bool started = false;
            model.StartSetup = info => started = true;
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            File.WriteAllBytes(dialog.SetupPath, FakeUpdateServer.Setup(250000, 99));

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.False(started);
            Assert.Equal(0, asked);
            Assert.Equal(CheckForUpdatesState.DigestMismatch, dialog.State);
            Assert.True(dialog.HasHashes);
            Assert.False(File.Exists(Path.Combine(UpdateFolder, "OpenCAD2D-Setup-3.2.0.exe")));
        }

        [Fact]
        public async Task ACloseOfTheAppNotOfTheUpdate_StillAsksAboutTheDrawings()
        {
            MainViewModel model = Model();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model);
            int asked = 0;
            model.AskSaveAll = list =>
            {
                asked++;
                return CadSaveChoice.DontSave;
            };
            Serve();
            await Downloaded(model);

            Assert.True(model.ConfirmExit());

            Assert.Equal(1, asked);
        }

        // ---- The checks before the setup starts

        private static void SetSaving(MainViewModel model, int count) =>
            typeof(MainViewModel)
                .GetField("_saving", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(model, count);

        // A sheet set publish running, as PublishSheetSet leaves it while its job goes on.
        private static void StartPublishing(MainViewModel model)
        {
            System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            Type active = typeof(MainViewModel).GetNestedType(
                "ActivePublish",
                System.Reflection.BindingFlags.NonPublic
            );
            typeof(MainViewModel)
                .GetField("_activePublish", flags)
                .SetValue(model, Activator.CreateInstance(active, flags, null, new object[] { null }, null));
            typeof(MainViewModel).GetField("_publishing", flags).SetValue(model, 1);
        }

        [Fact]
        public async Task WhileADrawingIsBeingSaved_TheSetupIsNotStarted_AndTheAppSaysWhy()
        {
            MainViewModel model = Model();
            bool started = false;
            model.StartSetup = info => started = true;
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            SetSaving(model, 1);

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.False(started);
            Assert.False(dialog.IsClosed);
            Assert.Equal(CheckForUpdatesState.Ready, dialog.State);
            Assert.Contains(model.History, l => l.StartsWith("A drawing is being saved", StringComparison.Ordinal));
            Assert.False(model.CanExitForUpdate());

            SetSaving(model, 0);
            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.True(started);
        }

        [Theory]
        [InlineData(CadPublishExitChoice.KeepOpen, false)]
        [InlineData(CadPublishExitChoice.CancelPublish, true)]
        public async Task WhileASheetSetPublishRuns_ItIsAskedAboutAsClosingTheAppAsks_AnyAnswerButGoOnKeepsTheApp(
            CadPublishExitChoice choice,
            bool starts
        )
        {
            MainViewModel model = Model();
            bool started = false;
            model.StartSetup = info => started = true;
            int asked = 0;
            bool canceled = false;
            model.AskPublishInProgress = info =>
            {
                asked++;
                Assert.True(info.ClosingApp);
                return choice;
            };
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            StartPublishing(model);
            model.TrackPublishJob(() => canceled = true, () => { });

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(starts, started);
            Assert.Equal(starts, dialog.IsClosed);
            Assert.Equal(CheckForUpdatesState.Ready, dialog.State);
            Assert.Equal(choice == CadPublishExitChoice.CancelPublish, canceled);
            Assert.Equal(1, asked);
        }

        [Fact]
        public async Task TheDrawingsAreAskedAboutFirst_ThenTheFileIsHeldAgainstWritingAndDeleting_UntilTheSetupHasStarted()
        {
            MainViewModel model = Model();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model);
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            string path = dialog.SetupPath;
            bool writableDuringQuestion = false;
            bool writableWhileStarting = true;
            bool deletableWhileStarting = true;
            bool startedFromTheFile = false;
            model.AskSaveAll = list =>
            {
                try
                {
                    using (File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None)) { }
                    writableDuringQuestion = true;
                }
                catch (IOException) { }

                return CadSaveChoice.DontSave;
            };
            model.StartSetup = info =>
            {
                startedFromTheFile = info.FileName == path;

                try
                {
                    File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite).Dispose();
                }
                catch (IOException)
                {
                    writableWhileStarting = false;
                }

                try
                {
                    File.Delete(path);
                }
                catch (IOException)
                {
                    deletableWhileStarting = false;
                }
            };

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.True(writableDuringQuestion);
            Assert.True(startedFromTheFile);
            Assert.False(writableWhileStarting);
            Assert.False(deletableWhileStarting);
            Assert.True(File.Exists(path));

            // Started, so the hold is let go.
            File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None).Dispose();
        }

        [Fact]
        public async Task CancelDuringTheLookForOpenPrograms_StopsTheInstall()
        {
            MainViewModel model = Model();
            bool started = false;
            int asked = 0;
            model.StartSetup = info => started = true;
            model.AskSaveAll = list =>
            {
                asked++;
                return CadSaveChoice.DontSave;
            };
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model);
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            model.ProgramsInUse = () =>
            {
                dialog.CancelCommand.Execute(null);
                return Array.Empty<string>();
            };

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.False(started);
            Assert.Equal(0, asked);
            Assert.True(dialog.IsClosed);
        }

        [Fact]
        public async Task CancelOnceTheFileIsHeld_StopsTheInstall_WithNoMismatchNoDeleteAndNoSetup()
        {
            MainViewModel model = Model();
            bool started = false;
            model.StartSetup = info => started = true;
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            var states = new List<CheckForUpdatesState>();
            dialog.PropertyChanged += (s, e) => states.Add(dialog.State);

            // Cancel from inside the hold, as Esc would come while the hash runs.
            dialog.SetupHeld = () => dialog.CancelCommand.Execute(null);
            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.False(started);
            Assert.True(dialog.IsClosed);
            Assert.DoesNotContain(CheckForUpdatesState.DigestMismatch, states);
            Assert.DoesNotContain(CheckForUpdatesState.SetupFailed, states);
            Assert.True(File.Exists(dialog.SetupPath));
        }

        [Fact]
        public async Task AFileThatCannotBeOpenedForTheHold_IsNotAMismatch_IsKept_AndRetryGoesBackToReady()
        {
            MainViewModel model = Model();
            var starts = new List<string>();
            model.StartSetup = info => starts.Add(info.FileName);
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            string path = dialog.SetupPath;
            var states = new List<CheckForUpdatesState>();
            dialog.PropertyChanged += (s, e) => states.Add(dialog.State);

            using (new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                dialog.InstallCommand.Execute(null);
                await dialog.Completion;

                Assert.Equal(CheckForUpdatesState.SetupFailed, dialog.State);
                Assert.StartsWith("The update could not be read: ", dialog.Headline, StringComparison.Ordinal);
                Assert.False(dialog.HasHashes);
                Assert.DoesNotContain(CheckForUpdatesState.DigestMismatch, states);
                Assert.True(File.Exists(path));
                Assert.Empty(starts);
                Assert.False(dialog.IsClosed);
                Assert.True(dialog.ShowsRetry);
            }

            Assert.Equal(Setup, File.ReadAllBytes(path));
            dialog.RetryCommand.Execute(null);
            Assert.Equal(CheckForUpdatesState.Ready, dialog.State);

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(path, Assert.Single(starts));
        }

        // ---- Programs of the app's folder that are open

        [Fact]
        public async Task WhereProgramsOfTheAppsFolderAreOpen_TheDialogNamesThem_AndNothingIsAskedOrStarted()
        {
            MainViewModel model = Model();
            model.ProgramsInUse = () => new[] { "OpenCAD2D.Mcp.exe", "python.exe (2)" };
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            AddLine(model);
            int asked = 0;
            model.AskSaveAll = list =>
            {
                asked++;
                return CadSaveChoice.DontSave;
            };
            bool started = false;
            model.StartSetup = info => started = true;
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);

            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(CheckForUpdatesState.ProgramsOpen, dialog.State);
            Assert.Equal("Close these programs first: OpenCAD2D.Mcp.exe, python.exe (2)", dialog.Headline);
            Assert.True(dialog.ShowsRetry);
            Assert.True(dialog.ShowsInstallAnyway);
            Assert.True(dialog.ShowsCancel);
            Assert.False(dialog.ShowsClose);
            Assert.False(dialog.IsBusy);
            Assert.False(started);
            Assert.Equal(0, asked);
            Assert.False(dialog.IsClosed);
        }

        [Fact]
        public async Task RetryAfterTheProgramsWereClosed_Installs_AndInstallAnywayInstallsWithThemOpen()
        {
            MainViewModel model = Model();
            var open = new[] { "OpenCAD2D.Mcp.exe" };
            int looks = 0;
            model.ProgramsInUse = () =>
            {
                looks++;
                return open;
            };
            var starts = new List<string>();
            model.StartSetup = info => starts.Add(info.FileName);
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            dialog.InstallCommand.Execute(null);
            await dialog.Completion;
            Assert.Equal(CheckForUpdatesState.ProgramsOpen, dialog.State);

            // Retry looks again, and they are still there.
            dialog.RetryCommand.Execute(null);
            await dialog.Completion;
            Assert.Equal(2, looks);
            Assert.Empty(starts);
            Assert.Equal(CheckForUpdatesState.ProgramsOpen, dialog.State);

            // Install Anyway does not look at all.
            dialog.InstallAnywayCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(2, looks);
            Assert.Single(starts);
            Assert.True(dialog.IsClosed);
        }

        [Fact]
        public async Task RetryWithTheProgramsClosed_StartsTheSetup()
        {
            MainViewModel model = Model();
            string[] open = { "python.exe" };
            model.ProgramsInUse = () => open;
            int starts = 0;
            model.StartSetup = info => starts++;
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            open = Array.Empty<string>();
            dialog.RetryCommand.Execute(null);
            await dialog.Completion;

            Assert.Equal(1, starts);
            Assert.True(dialog.IsClosed);
        }

        [Fact]
        public async Task CancelInTheProgramsState_ClosesTheDialog_AndKeepsTheFile()
        {
            MainViewModel model = Model();
            model.ProgramsInUse = () => new[] { "python.exe" };
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            dialog.InstallCommand.Execute(null);
            await dialog.Completion;

            dialog.CancelCommand.Execute(null);

            Assert.True(dialog.IsClosed);
            Assert.True(File.Exists(dialog.SetupPath));
        }

        // A small program copied to a folder of the test's own and started hidden, so that it is a process that runs from that folder.
        private static System.Diagnostics.Process StartChild(string folder, string name)
        {
            Directory.CreateDirectory(folder);
            string copy = Path.Combine(folder, name);
            File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), copy, true);
            var info = new System.Diagnostics.ProcessStartInfo(copy, "-n 60 127.0.0.1")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
            };
            return System.Diagnostics.Process.Start(info);
        }

        private static void Stop(params System.Diagnostics.Process[] processes)
        {
            foreach (System.Diagnostics.Process process in processes)
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(10000);
                }
                catch (InvalidOperationException) { }
                finally
                {
                    process.Dispose();
                }
            }
        }

        [Fact]
        public void TheLookForOpenPrograms_NamesTheProcessesThatRunFromTheFolder_AndLeavesOutTheOneGivenAsOwn()
        {
            string folder = Path.Combine(_folder.FullPath, "app");
            System.Diagnostics.Process one = StartChild(folder, "OpenCAD2D.Mcp.exe");
            System.Diagnostics.Process two = StartChild(Path.Combine(folder, "python", "runtime"), "python.exe");
            System.Diagnostics.Process three = StartChild(Path.Combine(folder, "python", "tools"), "python.exe");

            try
            {
                Assert.True(
                    SpinWait.SpinUntil(
                        () => MainViewModel.ProgramsUnder(folder, -1).Count == 2,
                        TimeSpan.FromSeconds(10)
                    )
                );

                Assert.Equal(new[] { "OpenCAD2D.Mcp.exe", "python.exe (2)" }, MainViewModel.ProgramsUnder(folder, -1));
                // A folder of the same start but another name is not under it, and the process given as own is left out.
                Assert.Empty(MainViewModel.ProgramsUnder(folder + "-other", -1));
                Assert.Equal(new[] { "python.exe (2)" }, MainViewModel.ProgramsUnder(folder, one.Id));
                Assert.Equal(new[] { "OpenCAD2D.Mcp.exe", "python.exe" }, MainViewModel.ProgramsUnder(folder, two.Id));
            }
            finally
            {
                Stop(one, two, three);
            }

            Assert.True(
                SpinWait.SpinUntil(() => MainViewModel.ProgramsUnder(folder, -1).Count == 0, TimeSpan.FromSeconds(10))
            );
        }

        [Fact]
        public void TheDefaultLookForOpenPrograms_NeverNamesThisProcess_WhereverItRunsFrom()
        {
            var model = new MainViewModel();
            string own = Path.GetFileName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);

            IReadOnlyList<string> found = model.ProgramsInUse();

            // Another process of the same file may run from the app's folder, and would be named; this one is not, and a
            // test host of another kind that lives elsewhere is not under the folder at all.
            Assert.NotNull(found);
            Assert.DoesNotContain(found, n =>
                n.Equals(own, StringComparison.OrdinalIgnoreCase) && !n.EndsWith(")", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void TheHandlerOfTheUpdateRequests_FollowsNoRedirect_AndSendsTheWindowsUsersCredentialsToAProxy()
        {
            System.Net.Http.HttpClientHandler handler = MainViewModel.UpdateHandler();

            Assert.False(handler.AllowAutoRedirect);
#if NET8_0_OR_GREATER
            Assert.Same(System.Net.CredentialCache.DefaultCredentials, handler.DefaultProxyCredentials);
#else
            Assert.Same(System.Net.CredentialCache.DefaultCredentials, handler.Proxy.Credentials);
#endif
        }

        // ---- The check at start

        [Fact]
        public async Task TheCheckAtStart_AsksOnce_AndPutsUpANoticeForANewerRelease()
        {
            MainViewModel model = Model();
            Serve();

            await model.CheckForUpdatesAtStartAsync();

            Assert.Equal(
                "GET https://api.github.com/repos/nguyenthanguth/opencad2d/releases/latest",
                Assert.Single(_server.Requests)
            );
            Assert.True(model.HasUpdateNotice);
            Assert.Equal("OpenCAD2D 3.2.0 is available", model.UpdateNotice.Headline);
            Assert.Equal("You have 3.1.0.", model.UpdateNotice.Detail);
            Assert.Equal(_now, model.Settings.LastUpdateCheck);
            Assert.Empty(_shown);
        }

        [Fact]
        public async Task TheCheckAtStart_ComesBackOnlyAfterTwentyFourHours()
        {
            MainViewModel model = Model();
            Serve();
            await model.CheckForUpdatesAtStartAsync();

            _now = Start.AddHours(23).AddMinutes(59);
            await model.CheckForUpdatesAtStartAsync();
            Assert.Single(_server.Requests);

            _now = Start.AddHours(24);
            await model.CheckForUpdatesAtStartAsync();
            Assert.Equal(2, _server.Requests.Count);
            Assert.Equal(_now, model.Settings.LastUpdateCheck);
        }

        [Fact]
        public async Task TheCheckAtStart_IsDueAfterARestart_FromTheTimeTheSettingsFileKept()
        {
            Serve();
            await Model().CheckForUpdatesAtStartAsync();
            MainViewModel again = Model();
            again.ApplySettings(GlobalSettings.Load(SettingsFile));

            _now = Start.AddHours(1);
            await again.CheckForUpdatesAtStartAsync();

            Assert.Single(_server.Requests);
        }

        [Fact]
        public async Task TheCheckAtStart_DoesNothing_WhereOptionsSwitchedItOff()
        {
            MainViewModel model = Model();
            model.ApplySettings(new GlobalSettings { CheckForUpdates = false });
            Serve();

            await model.CheckForUpdatesAtStartAsync();

            Assert.Empty(_server.Requests);
            Assert.False(model.HasUpdateNotice);
            Assert.Null(model.Settings.LastUpdateCheck);
        }

        [Fact]
        public async Task ASkippedVersion_GetsNoNotice_ButALaterOneDoes()
        {
            MainViewModel model = Model();
            model.ApplySettings(new GlobalSettings { SkippedUpdateVersion = "3.2.0" });
            Serve("3.2.0");

            await model.CheckForUpdatesAtStartAsync();

            Assert.False(model.HasUpdateNotice);
            Assert.Equal(_now, model.Settings.LastUpdateCheck);

            _now = Start.AddDays(2);
            Serve("3.3.0");
            await model.CheckForUpdatesAtStartAsync();

            Assert.Equal("OpenCAD2D 3.3.0 is available", model.UpdateNotice.Headline);
        }

        [Fact]
        public async Task ASkippedVersion_IsStillShownByCheckForUpdates()
        {
            MainViewModel model = Model();
            model.ApplySettings(new GlobalSettings { SkippedUpdateVersion = "3.2.0" });
            Serve("3.2.0");

            Assert.Equal(CheckForUpdatesState.Available, (await Looked(model)).State);
        }

        [Fact]
        public async Task WhenTheRunningVersionIsTheLatest_TheCheckAtStartSaysNothing_ButNotesTheTime()
        {
            MainViewModel model = Model("3.2.0");
            Serve("3.2.0");

            await model.CheckForUpdatesAtStartAsync();

            Assert.False(model.HasUpdateNotice);
            Assert.Equal(_now, model.Settings.LastUpdateCheck);
        }

        [Fact]
        public async Task WhenTheCheckAtStartFails_ThereIsNoNoticeAndNoError_AndNothingIsNoted_SoTheNextStartTriesAgain()
        {
            MainViewModel model = Model();
            _server.Respond = (request, cancel) => throw new HttpRequestException("No such host is known.");

            await model.CheckForUpdatesAtStartAsync();

            Assert.False(model.HasUpdateNotice);
            Assert.Null(model.Settings.LastUpdateCheck);
            Assert.Empty(_shown);
            Assert.DoesNotContain(model.History, l => l.Contains("update", StringComparison.OrdinalIgnoreCase));

            Serve();
            await model.CheckForUpdatesAtStartAsync();

            Assert.True(model.HasUpdateNotice);
        }

        [Fact]
        public async Task TheNoticesDetails_OpenTheDialogAtTheRelease_WithNoNewRequest_AndHideTheNotice()
        {
            MainViewModel model = Model();
            Serve();
            await model.CheckForUpdatesAtStartAsync();

            model.UpdateNotice.DetailsCommand.Execute(null);

            Assert.False(model.HasUpdateNotice);
            CheckForUpdatesViewModel dialog = Assert.Single(_shown);
            Assert.Equal(CheckForUpdatesState.Available, dialog.State);
            Assert.Equal("3.2.0", dialog.NewVersion);
            Assert.Single(_server.Requests);
        }

        [Fact]
        public async Task TheNoticesX_HidesItUntilTheNextStart_AndAsksNothing()
        {
            MainViewModel model = Model();
            Serve();
            await model.CheckForUpdatesAtStartAsync();
            var changed = new List<string>();
            model.PropertyChanged += (s, e) => changed.Add(e.PropertyName);

            model.UpdateNotice.CloseCommand.Execute(null);

            Assert.False(model.HasUpdateNotice);
            Assert.Null(model.UpdateNotice);
            Assert.Contains(nameof(MainViewModel.HasUpdateNotice), changed);
            Assert.Empty(_shown);
            Assert.Single(_server.Requests);
        }

        [Fact]
        public async Task NothingAsksTheNetworkByItself_ABuiltViewModel_ItsOptionsAndADrawingOpenedDoNotAsk()
        {
            MainViewModel model = Model();
            Serve();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            model.CreateGlobalSettings("OpenCAD2D");
            model.Execute("LINE;0,0;1,1;");
            await Task.Delay(50);

            Assert.Empty(_server.Requests);
            Assert.False(model.HasUpdateNotice);
        }

        // ---- Opening the dialog

        [Fact]
        public void WithNoWindowToShowIt_TheDialogCannotBeOpened_AndTheCommandSaysSo()
        {
            MainViewModel model = Model();
            model.ShowCheckForUpdates = null;
            Serve();

            Assert.Null(model.OpenCheckForUpdates());
            model.Execute("CHECKUPDATES");

            Assert.Contains(model.History, l => l == "Check for Updates is shown by the window.");
            Assert.Empty(_server.Requests);
        }

        [Fact]
        public async Task WhileALookupOrADownloadGoesOn_TheOpenDialogIsBroughtForward_NotASecondStarted()
        {
            MainViewModel model = Model();
            _server.Respond = async (request, cancel) =>
            {
                await Task.Delay(Timeout.Infinite, cancel);
                return FakeUpdateServer.Status(HttpStatusCode.OK);
            };
            CheckForUpdatesViewModel first = model.OpenCheckForUpdates();

            CheckForUpdatesViewModel second = model.OpenCheckForUpdates();

            Assert.Same(first, second);
            Assert.Equal(new[] { first, first }, _shown);

            // The lookup runs on a thread of the pool: it is let send its one request, and no second follows.
            Assert.True(SpinWait.SpinUntil(() => _server.Requests.Count >= 1, TimeSpan.FromSeconds(10)));
            await Task.Delay(100);
            Assert.Single(_server.Requests);

            first.CancelCommand.Execute(null);
            await first.Completion;
        }

        [Fact]
        public async Task ADownloadedSetupWaiting_IsKept_WhenCheckForUpdatesIsChosenAgain()
        {
            MainViewModel model = Model();
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            int requests = _server.Requests.Count;

            Assert.Same(dialog, model.OpenCheckForUpdates());

            Assert.Equal(CheckForUpdatesState.Ready, dialog.State);
            Assert.Equal(requests, _server.Requests.Count);
        }

        [Fact]
        public async Task AFinishedDialogStillOpen_LooksAgain_AndAClosedOneIsReplaced()
        {
            MainViewModel model = Model("3.2.0");
            Serve("3.2.0");
            CheckForUpdatesViewModel dialog = await Looked(model);
            Assert.Equal(CheckForUpdatesState.UpToDate, dialog.State);

            Serve("3.3.0");
            Assert.Same(dialog, model.OpenCheckForUpdates());
            await dialog.Completion;

            Assert.Equal(CheckForUpdatesState.Available, dialog.State);
            Assert.Equal("3.3.0", dialog.NewVersion);

            dialog.CloseCommand.Execute(null);
            CheckForUpdatesViewModel next = model.OpenCheckForUpdates();
            await next.Completion;

            Assert.NotSame(dialog, next);
        }

        [Fact]
        public async Task ProgramsToCloseAndASetupThatDidNotStart_KeepTheirDialog_WhenCheckForUpdatesIsChosenAgain()
        {
            MainViewModel model = Model();
            string[] open = { "python.exe" };
            model.ProgramsInUse = () => open;
            model.StartSetup = info => throw new Win32Exception(1223);
            Serve();
            CheckForUpdatesViewModel dialog = await Downloaded(model);
            dialog.InstallCommand.Execute(null);
            await dialog.Completion;
            Assert.Equal(CheckForUpdatesState.ProgramsOpen, dialog.State);
            int requests = _server.Requests.Count;

            Assert.Same(dialog, model.OpenCheckForUpdates());

            Assert.Equal(CheckForUpdatesState.ProgramsOpen, dialog.State);
            Assert.Equal(requests, _server.Requests.Count);

            dialog.InstallAnywayCommand.Execute(null);
            await dialog.Completion;
            Assert.Equal(CheckForUpdatesState.SetupFailed, dialog.State);

            Assert.Same(dialog, model.OpenCheckForUpdates());

            Assert.Equal(CheckForUpdatesState.SetupFailed, dialog.State);
            Assert.Equal(requests, _server.Requests.Count);
            Assert.Equal(new[] { dialog, dialog, dialog }, _shown);
        }

        // ---- CHECKUPDATES

        [Fact]
        public void CHECKUPDATES_IsACommand_WithADescription_AndOpensTheDialog_WithOrWithoutADrawing()
        {
            Assert.Contains(CadCommandRegistry.CreateDefault().Commands, c => c.Name == "CHECKUPDATES");
            Assert.NotEmpty(GlobalSettingsViewModel.DescriptionOf("CHECKUPDATES"));
            MainViewModel model = Model();
            Serve();

            model.Execute("CHECKUPDATES");
            Assert.Single(_shown);
            _shown[0].CancelCommand.Execute(null);

            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            model.Execute("CHECKUPDATES");
            Assert.Equal(2, _shown.Count);
            Assert.NotSame(_shown[0], _shown[1]);
            Assert.DoesNotContain(model.History, l => l.Contains("shown by the window", StringComparison.Ordinal));
        }

        [Fact]
        public void TheHelpMenusItem_RunsTheSameThing_AndNeedsNoDrawing()
        {
            MainViewModel model = Model();
            Serve();

            Assert.True(model.CheckForUpdatesCommand.CanExecute(null));
            model.CheckForUpdatesCommand.Execute(null);

            Assert.Single(_shown);
            Assert.True(model.StartCommandCommand.CanExecute("CHECKUPDATES"));
        }

        [Fact]
        public void HelpWithNoDrawing_OpensTheIndexOfTheGuide_AsTheHelpButtonRunsIt()
        {
            MainViewModel model = Model();

            Assert.False(model.HasDocument);
            Assert.True(model.StartCommandCommand.CanExecute("HELP"));
            model.StartCommandCommand.Execute("HELP");

            Assert.Equal(CadHelp.Index, Assert.Single(_guides));
            Assert.DoesNotContain(model.History, l => l.Contains("No drawing is open", StringComparison.Ordinal));

            model.OpenGuide = null;
            model.Execute("HELP");

            Assert.Equal("The guide is at " + CadHelp.Index + ".", model.History.Last());
        }

        // ---- The Updates group of Options

        [Fact]
        public async Task OptionsHolds_ACheckBoxDefaultOn_ACheckNowButton_AndWhenItWasLastChecked()
        {
            MainViewModel model = Model();
            Serve();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("OpenCAD2D");
            OptionsTab tab = dialog.SelectedTab;
            GlobalSettingSection updates = tab.Right.Single(g => g.Title == "Updates");

            Assert.Equal("Command line and keys", tab.Right[tab.Right.ToList().IndexOf(updates) - 1].Title);
            Assert.Equal(
                new[] { "Check for updates when OpenCAD2D starts", "Check Now" },
                updates.Rows.Select(r => r.Label)
            );
            GlobalSettingRow box = updates.Rows[0];
            GlobalSettingRow button = updates.Rows[1];
            Assert.Equal(GlobalSettingKind.Toggle, box.Kind);
            Assert.True(box.IsOn);
            Assert.Equal(GlobalSettingKind.Button, button.Kind);
            Assert.Equal("Check Now", Assert.Single(button.Buttons).Caption);
            Assert.Equal("Last checked: never", button.Note);
            Assert.True(button.HasNote);

            button.Buttons[0].Command.Execute(null);
            CheckForUpdatesViewModel opened = Assert.Single(_shown);
            await opened.Completion;

            Assert.Equal(CheckForUpdatesState.Available, opened.State);
            Assert.Equal("Last checked: " + Local(_now, "yyyy-MM-dd HH:mm"), button.Note);
        }

        [Fact]
        public void TheCheckBox_IsSavedWithApply_AndAResetOrAnImportKeepsWhenTheAppLastChecked()
        {
            MainViewModel model = Model();
            model.ApplySettings(new GlobalSettings { LastUpdateCheck = Start, SkippedUpdateVersion = "3.2.0" });
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("OpenCAD2D");
            GlobalSettingRow box = dialog.Row("Save and export", "Check for updates when OpenCAD2D starts");

            box.IsOn = false;
            Assert.True(dialog.Apply());

            Assert.False(model.Settings.CheckForUpdates);
            Assert.Equal(Start, model.Settings.LastUpdateCheck);
            Assert.Equal("3.2.0", model.Settings.SkippedUpdateVersion);

            dialog.Reset();

            Assert.True(dialog.Working.CheckForUpdates);
            Assert.Equal(Start, dialog.Working.LastUpdateCheck);
            Assert.Equal("3.2.0", dialog.Working.SkippedUpdateVersion);
        }

        [Fact]
        public async Task AnApplyOfOtherSettings_DoesNotUndoACheckMadeWhileOptionsWasOpen()
        {
            MainViewModel model = Model();
            Serve();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("OpenCAD2D");
            dialog.Row("Appearance", "Grid").Value = dialog.Row("Appearance", "Grid").IsOn ? "0" : "1";

            await Looked(model);
            Assert.True(dialog.Apply());

            Assert.Equal(_now, model.Settings.LastUpdateCheck);
        }

        // ---- The windows, laid out offscreen

        private static List<string> VisibleFooterButtons(CheckForUpdatesWindow window) =>
            RibbonWave4Harness
                .Descendants(window.Body)
                .OfType<Button>()
                .Where(b => b.Visibility == Visibility.Visible && b.Content is string)
                .Select(b => (string)b.Content)
                .ToList();

        private static CheckForUpdatesWindow LaidOut(CheckForUpdatesViewModel dialog)
        {
            var window = new CheckForUpdatesWindow(dialog);
            FrameworkElement body = window.Body;
            window.Content = null;
            body.DataContext = dialog;
            body.Measure(new Size(520, double.PositiveInfinity));
            body.Arrange(new Rect(0, 0, 520, body.DesiredSize.Height));
            body.UpdateLayout();
            return window;
        }

        [Fact]
        public async Task EachStateOfTheWindow_ShowsTheButtonsOfItsBoard_InTheOrderOfAFooter()
        {
            var seen = new Dictionary<string, List<string>>();
            MainViewModel model = Model();
            Serve();
            CheckForUpdatesViewModel dialog = model.OpenCheckForUpdates();
            await dialog.Completion;
            seen["available"] = ButtonsOf(dialog);
            dialog.DownloadCommand.Execute(null);
            await dialog.Completion;
            seen["ready"] = ButtonsOf(dialog);

            MainViewModel offline = Model();
            _server.Respond = (request, cancel) => throw new HttpRequestException("No such host is known.");
            CheckForUpdatesViewModel failed = offline.OpenCheckForUpdates();
            await failed.Completion;
            seen["no-connection"] = ButtonsOf(failed);

            MainViewModel current = Model("3.2.0");
            Serve();
            CheckForUpdatesViewModel latest = current.OpenCheckForUpdates();
            await latest.Completion;
            seen["up-to-date"] = ButtonsOf(latest);

            Assert.Equal(
                new[] { "Download and Install", "Skip This Version", "Remind Me Later", "Help" },
                seen["available"]
            );
            Assert.Equal(new[] { "Install and Restart", "Cancel" }, seen["ready"]);
            Assert.Equal(new[] { "Retry", "Close" }, seen["no-connection"]);
            Assert.Equal(new[] { "Close", "Help" }, seen["up-to-date"]);

            static List<string> ButtonsOf(CheckForUpdatesViewModel vm)
            {
                List<string> buttons = null;
                TextWindowTextBoxTests.OnSta(() =>
                {
                    CheckForUpdatesWindow window = LaidOut(vm);
                    buttons = VisibleFooterButtons(window);
                });
                return buttons;
            }
        }

        [Fact]
        public async Task TheAvailableWindow_IsFiveHundredTwentyWide_AndAsTallAsItsBoard()
        {
            MainViewModel model = Model();
            Serve();
            CheckForUpdatesViewModel dialog = await Looked(model);
            double height = 0;
            double width = 0;

            TextWindowTextBoxTests.OnSta(() =>
            {
                CheckForUpdatesWindow window = LaidOut(dialog);
                width = window.Width;
                height = window.Body.DesiredSize.Height;
                window.Close();
            });

            Assert.Equal(520, width);
            Assert.InRange(height, 580, 620);
        }

        [Fact]
        public void TheFooterButtonsOfTheWindow_AreTheDialogSizeAndInOneOrder_ByTheScanOfTheDialogs()
        {
            string xaml = File.ReadAllText(
                Path.Combine(DialogXaml.SourceFolder(), "Controls", "CheckForUpdatesWindow.xaml")
            );

            Assert.Contains("WindowStyle=\"None\"", xaml, StringComparison.Ordinal);
            List<System.Xml.Linq.XElement> buttons = DialogXaml.FooterButtons(
                Path.Combine(DialogXaml.SourceFolder(), "Controls", "CheckForUpdatesWindow.xaml")
            );
            Assert.Equal(9, buttons.Count);
            Assert.All(buttons, b => Assert.Equal("14,5", (string)b.Attribute("Padding")));
            Assert.All(buttons, b => Assert.Equal("75", (string)b.Attribute("MinWidth")));
        }

        // ---- The Help button and the notice, on the main window

        [Fact]
        public void TheTitleBar_HasHelpAndItsArrow_AndTheMenuRunsHelpAndCheckForUpdates()
        {
            MainViewModel model = Model();
            Serve();

            TextWindowTextBoxTests.OnSta(() =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    Layout(workspace);
                    List<Button> buttons = RibbonWave4Harness.Descendants(workspace).OfType<Button>().ToList();
                    Button help = buttons.Single(b => AutomationProperties.GetName(b) == "Help");
                    Button arrow = buttons.Single(b => AutomationProperties.GetName(b) == "Help menu");

                    Assert.Same(model.StartCommandCommand, help.Command);
                    Assert.Equal("HELP", help.CommandParameter);
                    Assert.Equal("Help (F1)", help.ToolTip);
                    Assert.Null(arrow.Command);

                    Popup menu = (Popup)workspace.FindName("HelpMenuPopup");
                    Assert.NotNull(menu);
                    Assert.False(menu.IsOpen);

                    List<Button> items = Logical(menu.Child).OfType<Button>().ToList();
                    Assert.Equal(3, items.Count);
                    Assert.Same(model.StartCommandCommand, items[0].Command);
                    Assert.Equal("HELP", items[0].CommandParameter);
                    Assert.Same(model.CheckForUpdatesCommand, items[1].Command);
                    Assert.Same(model.AboutCommand, items[2].Command);
                    Assert.Contains(Logical(items[2]).OfType<TextBlock>(), t => t.Text == "About OpenCAD2D");
                    Assert.Contains(Logical(items[0]).OfType<TextBlock>(), t => t.Text == "F1");
                    Assert.Contains(Logical(items[1]).OfType<TextBlock>(), t => t.Text == "Check for Updates...");

                    // Help sits before the window's own buttons, in a column of its own.
                    var titleBar = (Grid)workspace.FindName("TitleBar");
                    Assert.Equal(5, titleBar.ColumnDefinitions.Count);
                    Assert.Equal(3, Grid.GetColumn((UIElement)help.Parent));
                    Assert.Equal(4, Grid.GetColumn(titleBar.Children.OfType<ContentPresenter>().Single()));
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        private static Border NoticeOf(CadWorkspace workspace) =>
            RibbonWave4Harness
                .Descendants(workspace)
                .OfType<Border>()
                .Single(b =>
                    b.Width == 300 && b.Focusable == false && b.HorizontalAlignment == HorizontalAlignment.Right
                );

        [Fact]
        public void TheNotice_IsHidden_WhereNoneWasFound()
        {
            MainViewModel model = Model();
            Visibility shown = Visibility.Visible;

            TextWindowTextBoxTests.OnSta(() =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    Layout(workspace);
                    shown = NoticeOf(workspace).Visibility;
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });

            Assert.Equal(Visibility.Collapsed, shown);
        }

        [Fact]
        public async Task TheNotice_IsShownBottomRight_AboveTheCommandLine_WithItsTexts_NeverTakesTheKeyboard_AndItsXHidesIt()
        {
            MainViewModel model = Model();
            Serve();
            await model.CheckForUpdatesAtStartAsync();
            var texts = new List<string>();
            var buttons = new List<string>();
            Visibility shown = Visibility.Collapsed;
            Visibility after = Visibility.Visible;
            bool anyFocusable = true;
            double fromRight = 0;
            double fromBottom = 0;

            TextWindowTextBoxTests.OnSta(() =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    Layout(workspace);
                    Border notice = NoticeOf(workspace);
                    shown = notice.Visibility;
                    texts.AddRange(RibbonWave4Harness.Descendants(notice).OfType<TextBlock>().Select(t => t.Text));
                    List<Button> inside = RibbonWave4Harness.Descendants(notice).OfType<Button>().ToList();
                    buttons.AddRange(inside.Select(b => AutomationProperties.GetName(b) + "/" + b.Content));
                    anyFocusable = inside.Any(b => b.Focusable);
                    // 12 from the right edge of the drawing area, and 10 above the command line, whose first row (6 down and a 1 px
                    // border below its top) is seen from here: the notice never covers the command line.
                    var area = (FrameworkElement)notice.Parent;
                    fromRight = area.ActualWidth - notice.TranslatePoint(new Point(notice.ActualWidth, 0), area).X;
                    var history = (FrameworkElement)workspace.FindName("HistoryRow");
                    fromBottom =
                        history.TranslatePoint(new Point(0, 0), workspace).Y
                        - notice.TranslatePoint(new Point(0, notice.ActualHeight), workspace).Y;

                    model.UpdateNotice.CloseCommand.Execute(null);
                    Layout(workspace);
                    after = notice.Visibility;
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });

            Assert.Equal(Visibility.Visible, shown);
            Assert.Equal(Visibility.Collapsed, after);
            Assert.Contains("OpenCAD2D 3.2.0 is available", texts);
            Assert.Contains("You have 3.1.0.", texts);
            Assert.Contains("/Details", buttons);
            Assert.Contains(buttons, b => b.StartsWith("Close/", StringComparison.Ordinal));
            Assert.False(anyFocusable);
            Assert.Equal(12, fromRight, 0);
            Assert.Equal(17, fromBottom, 0);
        }

        // ---- Where the dialogs stand as they grow from "Checking" to the release notes

        [Fact]
        public void TheCentreKeeper_PutsAGrowingWindowBackInTheMiddle_UntilTheUserDragsIt()
        {
            // A 1600 x 960 screen less a 40 px taskbar, the main window maximised over it; the window opens centred at 520 x 159.
            var work = new Rect(0, 0, 1600, 920);
            var keeper = new CadDialogFit.CentreKeeper();
            double openLeft = 540;
            double openTop = (920 - 159) / 2.0;

            keeper.OnLoaded(openLeft, openTop);

            // The notes arrive: 600 tall. Without the fix the window kept its top at 380.5 and ended at 980.5, below the work area.
            Rect grown = keeper.OnSizeChanged(new Size(520, 600), work, WindowState.Maximized, work).Value;
            Assert.Equal(540, grown.Left, 1);
            Assert.Equal(160, grown.Top, 1);
            Assert.Equal(760, grown.Bottom, 1);

            // Setting Left and then Top raises LocationChanged while placing, with Top not yet set, and again with both, which may come later: no drag.
            keeper.Placing = true;
            keeper.OnLocationChanged(grown.Left, openTop);
            keeper.Placing = false;
            keeper.OnLocationChanged(grown.Left, grown.Top);
            Assert.False(keeper.Dragged);

            // Retry looks again: 400 tall, centred again, because the window's own moves were not taken for the user's.
            Rect shrunk = keeper.OnSizeChanged(new Size(520, 400), work, WindowState.Maximized, work).Value;
            Assert.Equal(260, shrunk.Top, 1);
            keeper.OnLocationChanged(shrunk.Left, shrunk.Top);
            Assert.False(keeper.Dragged);

            // The user drags it by its title: it is not moved again.
            keeper.OnLocationChanged(shrunk.Left + 300, shrunk.Top + 120);
            Assert.True(keeper.Dragged);
            Assert.Null(keeper.OnSizeChanged(new Size(520, 600), work, WindowState.Maximized, work));
        }

        [Fact]
        public void TheCentreKeeper_CentresAWindowThatGrewWhileItsOwnerWasMinimised_WhenTheOwnerComesBack()
        {
            var work = new Rect(0, 0, 1600, 920);
            var keeper = new CadDialogFit.CentreKeeper();
            keeper.OnLoaded(540, 380.5);
            Assert.Null(keeper.OnOwnerRestored(work, WindowState.Maximized, work));

            Assert.Null(keeper.OnSizeChanged(new Size(520, 600), work, WindowState.Minimized, work));
            Assert.Null(keeper.OnOwnerRestored(work, WindowState.Minimized, work));

            Rect placed = keeper.OnOwnerRestored(work, WindowState.Maximized, work).Value;
            Assert.Equal(160, placed.Top, 1);

            // Once only: the next restore with no change of size leaves it.
            Assert.Null(keeper.OnOwnerRestored(work, WindowState.Maximized, work));
        }

        [Fact]
        public void TheCentreKeeper_IgnoresTheMovesItMakesWhilePlacing_AndAMinimisedOwnerLeavesTheWindowWhereItIs()
        {
            var work = new Rect(0, 0, 1600, 920);
            var keeper = new CadDialogFit.CentreKeeper();
            keeper.OnLoaded(540, 380.5);

            keeper.Placing = true;
            keeper.OnLocationChanged(540, 380.5 + 500);
            keeper.Placing = false;

            Assert.False(keeper.Dragged);

            // A minimised owner reports a position near (-32000, -32000), which is not a place to centre over.
            var minimised = new Rect(-32000, -32000, 1200, 800);
            Assert.Null(keeper.OnSizeChanged(new Size(520, 600), minimised, WindowState.Minimized, work));
            Assert.False(keeper.Dragged);
        }

        [Fact]
        public void ThePlaceOver_IsCentredOverARestoredMainWindow_OnASecondMonitorWithANegativeLeft()
        {
            // The monitor to the left of the primary: x from -1920 to 0. The main window restored on it at (-1700, 100), 1200 x 800.
            var work = new Rect(-1920, 0, 1920, 1040);
            var owner = new Rect(-1700, 100, 1200, 800);

            Rect place = CadDialogFit.PlaceOver(new Size(520, 600), owner, WindowState.Normal, work);

            Assert.Equal(-1360, place.Left, 1);
            Assert.Equal(200, place.Top, 1);
            Assert.Equal(520, place.Width, 1);
            Assert.Equal(600, place.Height, 1);
        }

        [Fact]
        public void ThePlaceOver_StaysInsideTheWorkArea_WhereTheMainWindowIsPartlyOffTheMonitor()
        {
            // The main window dragged so that most of it is below and right of a 1600 x 920 work area.
            var work = new Rect(0, 0, 1600, 920);
            var owner = new Rect(1200, 700, 1200, 800);

            Rect place = CadDialogFit.PlaceOver(new Size(520, 600), owner, WindowState.Normal, work);

            Assert.Equal(1080, place.Left, 1);
            Assert.Equal(320, place.Top, 1);
            Assert.True(place.Right <= work.Right && place.Bottom <= work.Bottom);
        }

        [Fact]
        public void ThePlaceOver_WithNoOwner_IsTheMiddleOfTheWorkArea()
        {
            Rect place = CadDialogFit.PlaceOver(
                new Size(520, 600),
                null,
                WindowState.Normal,
                new Rect(0, 0, 1600, 920)
            );

            Assert.Equal(540, place.Left, 1);
            Assert.Equal(160, place.Top, 1);
        }

        // The window laid out at the size it opens at, its bindings let run, as they run before a window shown is drawn.
        private static void Layout(FrameworkElement element)
        {
            element.Measure(new Size(1600, 960));
            element.Arrange(new Rect(0, 0, 1600, 960));
            element.UpdateLayout();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                () => { },
                System.Windows.Threading.DispatcherPriority.Background
            );
            element.UpdateLayout();
        }

        // The elements below one in the logical tree, which a popup's content that was never opened has and the visual tree has not.
        private static IEnumerable<DependencyObject> Logical(DependencyObject root)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is DependencyObject element)
                {
                    yield return element;

                    foreach (DependencyObject below in Logical(element))
                    {
                        yield return below;
                    }
                }
            }
        }

        // ---- A body that stops

        private sealed class Stalls : Stream
        {
            private readonly byte[] _bytes;
            private int _read;

            public Stalls(byte[] bytes) => _bytes = bytes;

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => _bytes.Length;

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
            {
                if (_read >= _bytes.Length / 2)
                {
                    await Task.Delay(Timeout.Infinite, token);
                }

                int n = Math.Min(Math.Min(count, 4096), _bytes.Length / 2 - _read);
                Array.Copy(_bytes, _read, buffer, offset, n);
                _read += n;
                return n;
            }

            public override int Read(byte[] buffer, int offset, int count) =>
                ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

            public override void Flush() { }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
