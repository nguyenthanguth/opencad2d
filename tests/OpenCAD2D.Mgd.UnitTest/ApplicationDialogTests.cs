using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Interop;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Application;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;
using Forms = System.Windows.Forms;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The dialogs of a tool, their places and its settings. No window is ever shown: what would show one is replaced, and
    /// what would be written for the user goes to a folder of the test's own.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ApplicationDialogTests : Drawings
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m18-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> _shown = new();
        private readonly Func<Forms.Form, Forms.IWin32Window, Forms.DialogResult> _form = Dialogs.ShowForm;
        private readonly Action<Forms.Form, Forms.IWin32Window> _modeless = Dialogs.ShowModelessForm;

        public ApplicationDialogTests()
        {
            CadCodeHost.ActiveSession = () => Session;
            ToolSettings.Folder = _folder;
            Dialogs.ShowForm = (form, owner) =>
            {
                _shown.Add($"modal {form.Text} owner {owner?.Handle} at {form.Location} {form.Size}");
                return Forms.DialogResult.OK;
            };
            Dialogs.ShowModelessForm = (form, owner) => _shown.Add($"modeless {form.Text} owner {owner?.Handle}");
        }

        public override void Dispose()
        {
            Dialogs.ShowForm = _form;
            Dialogs.ShowModelessForm = _modeless;
            ToolSettings.Folder = null;
            CadCodeHost.ActiveSession = null;
            CadCodeHost.MainWindow = IntPtr.Zero;

            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }

            base.Dispose();
        }

        private string SettingsFile => Path.Combine(_folder, "ToolSettings.json");

        private static Forms.Form NewForm(string title) =>
            new()
            {
                Text = title,
                Width = 300,
                Height = 200,
            };

        [Fact]
        public void With_no_window_a_dialog_is_refused_in_words()
        {
            using Forms.Form form = NewForm("a");

            var refused = Assert.Throws<InvalidOperationException>(() => Application.ShowModalDialog(form));
            Assert.Contains("needs the window of OpenCAD2D", refused.Message);
            Assert.Throws<InvalidOperationException>(() => Application.ShowModelessDialog(form));
            Assert.Empty(_shown);
        }

        [Fact]
        public void A_program_that_drives_the_app_is_refused_and_the_user_is_not()
        {
            CadCodeHost.MainWindow = new IntPtr(1234);
            using Forms.Form form = NewForm("b");

            Session.FeedForProgram(() =>
            {
                Assert.Throws<InvalidOperationException>(() => Application.ShowModalDialog(form));
                return true;
            });
            Assert.Equal(Forms.DialogResult.OK, Application.ShowModalDialog(form));

            // A tool's command a program runs, on a thread of its own: the program is told in words.
            Session.Registry.Add(
                new CadCommand("ASKS", context => CadCodeRun.Body(context, () => Application.ShowModalDialog(form)))
            );
            Session.FeedForProgram(() =>
            {
                Session.Start("ASKS");
                return true;
            });
            Assert.Contains(Session.History, line => line.Contains("needs the window of OpenCAD2D"));

            Assert.StartsWith("modal b owner 1234", Assert.Single(_shown));
        }

        // A command run on a thread of its own (a macro with words left, a program's text) shows a modeless WPF window there.
        // Left to the thread's end, the window's dispatcher took the process down now and then ("infinite recursion" in
        // HwndSubclass), and the app could not close: the window's place was read from the window's thread.
        [Fact]
        public void AModelessWindowOfACommandsOwnThread_EndsWithTheThread_AndTheAppStillCloses()
        {
            MgdHost.Register();
            CadCodeHost.MainWindow = new IntPtr(1234);
            Action<System.Windows.Window> show = Dialogs.ShowModelessWindow;
            System.Windows.Window made = null;
            // A window with a handle, which is not shown.
            Dialogs.ShowModelessWindow = window => new WindowInteropHelper(window).EnsureHandle();

            try
            {
                Session.Start(new CadCommand("TOOL", context => CadCodeRun.Body(context, () =>
                        {
                            made = new System.Windows.Window { Title = "modeless" };
                            Application.ShowModelessWindow(made);
                        })));

                Assert.NotNull(made);
                Assert.False(made.Dispatcher.Thread.IsAlive);
                Assert.True(
                    made.Dispatcher.HasShutdownFinished,
                    "the thread ended with its window's dispatcher running"
                );
                Dialogs.KeepLeft();
            }
            finally
            {
                Dialogs.ShowModelessWindow = show;
            }
        }

        [Fact]
        public void The_dialog_belongs_to_the_window_given_and_modal_is_told()
        {
            CadCodeHost.MainWindow = new IntPtr(1234);
            var told = new List<string>();
            EventHandler enter = (s, e) => told.Add("enter");
            EventHandler leave = (s, e) => told.Add("leave");
            ApplicationServices.Core.Application.EnterModal += enter;
            ApplicationServices.Core.Application.LeaveModal += leave;

            try
            {
                using Forms.Form form = NewForm("c");
                Application.ShowModalDialog(new IntPtr(77), form);
                Application.ShowModelessDialog(form);
            }
            finally
            {
                ApplicationServices.Core.Application.EnterModal -= enter;
                ApplicationServices.Core.Application.LeaveModal -= leave;
            }

            Assert.Equal(new[] { "enter", "leave" }, told);
            Assert.StartsWith("modal c owner 77", _shown[0]);
            Assert.Equal("modeless c owner 1234", _shown[1]);
        }

        [Fact]
        public void A_dialog_opens_where_it_was_closed_unless_told_not_to()
        {
            CadCodeHost.MainWindow = new IntPtr(1234);

            using (Forms.Form first = NewForm("d"))
            {
                first.StartPosition = Forms.FormStartPosition.Manual;
                first.Location = new System.Drawing.Point(40, 50);
                first.Size = new System.Drawing.Size(320, 240);
                Application.ShowModalDialog(first);
            }

            using (Forms.Form again = NewForm("d"))
            {
                Application.ShowModalDialog(again);
                Assert.Equal(new System.Drawing.Point(40, 50), again.Location);
                Assert.Equal(new System.Drawing.Size(320, 240), again.Size);
            }

            using (Forms.Form fresh = NewForm("d"))
            {
                Application.ShowModalDialog(IntPtr.Zero, fresh, false);
                Assert.NotEqual(new System.Drawing.Point(40, 50), fresh.Location);
            }
        }

        [Fact]
        public void A_tool_keeps_its_settings_as_AutoCAD_reads_them_back()
        {
            UserConfigurationManager manager = ApplicationServices.Core.Application.UserConfigurationManager;

            using (IConfigurationSection profile = manager.OpenCurrentProfile())
            using (IConfigurationSection mine = profile.CreateSubsection("MyTool"))
            {
                Assert.True(profile.ContainsSubsection("mytool"));
                Assert.Equal("dflt", mine.ReadProperty("nosuch", "dflt"));
                mine.WriteProperty("s", "text");
                mine.WriteProperty("i", 42);
                mine.WriteProperty("d", 2.5);
                mine.WriteProperty("b", true);
                mine.WriteProperty("arr", new[] { "a", "b" });
            }

            using IConfigurationSection again = manager.OpenCurrentProfile().OpenSubsection("MYTOOL");
            Assert.Equal("42", again.ReadProperty("i", "x"));
            Assert.Equal(42, again.ReadProperty("I", 5));
            Assert.Equal(2.5, again.ReadProperty("d", 0.0));
            Assert.True((bool)again.ReadProperty("b", false));
            Assert.Equal("2.5", again.ReadProperty("d", null));
            Assert.Equal("String[] Array", again.ReadProperty("arr", "x"));
            Assert.Equal(new[] { "a", "b" }, again.ReadProperty("arr", new string[0]));
            Assert.ThrowsAny<Exception>(() => again.ReadProperty("s", 5));
            Assert.True(again.Contains("S"));
            again.Delete("s");
            again.Delete("nosuch");
            again.DeleteSubsection("nosuch");
            Assert.False(again.Contains("s"));
            again.Close();
            Assert.Throws<ObjectDisposedException>(() => again.ReadProperty("i", 0));
            var missing = Assert.Throws<Runtime.Exception>(() => manager.OpenCurrentProfile().OpenSubsection("nosuch"));
            Assert.Equal(ErrorStatus.InvalidInput, missing.ErrorStatus);
            Assert.True(File.Exists(Path.Combine(_folder, "ToolSettings.json")));
        }

        [Fact]
        public void A_damaged_settings_file_is_kept_aside()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "ToolSettings.json"), "{ not json");

            using IConfigurationSection global =
                ApplicationServices.Core.Application.UserConfigurationManager.OpenGlobalSection();

            Assert.False(global.Contains("x"));
            Assert.Equal("{ not json", File.ReadAllText(Path.Combine(_folder, "ToolSettings.json.bad")));
        }

        [Fact]
        public void A_dialog_that_fails_as_it_opens_keeps_no_place_and_still_leaves_modal()
        {
            CadCodeHost.MainWindow = new IntPtr(1234);
            var told = new List<string>();
            EventHandler leave = (s, e) => told.Add("leave");
            ApplicationServices.Core.Application.LeaveModal += leave;
            Dialogs.ShowForm = (form, owner) => throw new InvalidOperationException("boom");

            try
            {
                using Forms.Form form = NewForm("e");
                var thrown = Assert.Throws<InvalidOperationException>(() => Application.ShowModalDialog(form));
                Assert.Equal("boom", thrown.Message);
            }
            finally
            {
                ApplicationServices.Core.Application.LeaveModal -= leave;
            }

            Assert.Equal(new[] { "leave" }, told);
            Assert.False(File.Exists(SettingsFile));
        }

        [Fact]
        public void A_window_of_another_thread_owns_no_dialog()
        {
            using var made = new ManualResetEventSlim();
            using var done = new ManualResetEventSlim();
            IntPtr handle = IntPtr.Zero;
            var other = new Thread(() =>
            {
                // A handle alone: nothing is shown.
                using var window = new Forms.Form();
                handle = window.Handle;
                made.Set();
                done.Wait();
            });
            other.SetApartmentState(ApartmentState.STA);
            other.Start();
            made.Wait();

            try
            {
                CadCodeHost.MainWindow = handle;
                using Forms.Form form = NewForm("f");
                Application.ShowModalDialog(form);
                Application.ShowModelessDialog(form);
            }
            finally
            {
                done.Set();
                other.Join();
            }

            Assert.StartsWith("modal f owner  at", _shown[0]);
            Assert.Equal("modeless f owner ", _shown[1]);
        }

        [Fact]
        public void A_dialog_of_a_command_on_its_own_thread_keeps_the_owner_the_tool_gives()
        {
            CadCodeHost.MainWindow = new IntPtr(1234);
            using Forms.Form form = NewForm("g");

            Session.Start(new CadCommand("TOOL", context => CadCodeRun.Body(context, () =>
                    {
                        Application.ShowModalDialog(new IntPtr(77), form);
                        Application.ShowModalDialog(form);
                    })));

            Assert.StartsWith("modal g owner 77 at", _shown[0]);
            Assert.StartsWith("modal g owner  at", _shown[1]);
        }

        [Fact]
        public void The_place_of_a_modeless_dialog_still_open_is_kept_as_the_app_ends()
        {
            MgdHost.Register();
            CadCodeHost.MainWindow = new IntPtr(1234);
            using Forms.Form form = NewForm("h");
            form.Location = new System.Drawing.Point(61, 72);
            Application.ShowModelessDialog(form);

            CadCodeHost.Quitting(true);

            Assert.Contains("61,72,300,200", File.ReadAllText(SettingsFile));
        }

        [Theory]
        [InlineData("{\"Sections\":null}")]
        [InlineData("{\"Sections\":{\"Global\":null}}")]
        [InlineData("{\"Sections\":{\"Global\":{\"Values\":{\"x\":5}}}}")]
        [InlineData("{\"Sections\":{\"Global\":{\"Values\":null,\"Sections\":null}}}")]
        public void Settings_of_another_shape_are_read_as_none(string json)
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(SettingsFile, json);

            using IConfigurationSection global =
                ApplicationServices.Core.Application.UserConfigurationManager.OpenGlobalSection();

            Assert.Equal("none", global.ReadProperty("x", "none"));
            global.WriteProperty("y", 1);
            Assert.Equal(1, global.ReadProperty("y", 0));
            Assert.Equal(json, File.ReadAllText(SettingsFile + ".bad"));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Settings_that_cannot_be_written_lose_nothing_and_stop_no_dialog(bool readOnly)
        {
            CadCodeHost.MainWindow = new IntPtr(1234);
            UserConfigurationManager manager = ApplicationServices.Core.Application.UserConfigurationManager;
            manager.OpenGlobalSection().WriteProperty("kept", "yes");
            byte[] before = File.ReadAllBytes(SettingsFile);
            var told = new List<string>();
            EventHandler leave = (s, e) => told.Add("leave");
            ApplicationServices.Core.Application.LeaveModal += leave;
            FileStream held = null;

            if (readOnly)
            {
                File.SetAttributes(SettingsFile, FileAttributes.ReadOnly);
            }
            else
            {
                held = new FileStream(SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }

            try
            {
                using Forms.Form form = NewForm("i");
                Assert.Equal(Forms.DialogResult.OK, Application.ShowModalDialog(form));
                Assert.Equal(new[] { "leave" }, told);
                IConfigurationSection global = manager.OpenGlobalSection();
                Assert.Equal(readOnly ? "yes" : "none", global.ReadProperty("kept", "none"));
                var refused = Assert.Throws<Runtime.Exception>(() => global.WriteProperty("more", 1));
                Assert.Equal(ErrorStatus.FileAccessErr, refused.ErrorStatus);
            }
            finally
            {
                ApplicationServices.Core.Application.LeaveModal -= leave;
                held?.Dispose();
                File.SetAttributes(SettingsFile, FileAttributes.Normal);
            }

            Assert.Equal(before, File.ReadAllBytes(SettingsFile));
            Assert.Equal(new[] { "ToolSettings.json" }, Directory.GetFiles(_folder).Select(Path.GetFileName));
        }

        [Fact]
        public void A_file_is_found_in_the_drawings_folder_and_the_support_folders_or_refused()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "Fonts"));
            File.WriteAllText(Path.Combine(_folder, "Fonts", "mine.shx"), "x");
            Document.SupportRoots = new CadSupportFolders(_folder);
            HostApplicationServices host = HostApplicationServices.Current;

            Assert.Equal(Path.Combine(_folder, "Fonts", "mine.shx"), host.FindFile("mine", Db, FindFileHint.FontFile));
            Assert.Equal(
                Path.Combine(_folder, "Fonts", "mine.shx"),
                host.FindFile("mine.shx", Db, FindFileHint.Default)
            );

            foreach (string name in new[] { "mine", "nosuch.shx", string.Empty, null })
            {
                var refused = Assert.Throws<Runtime.Exception>(() => host.FindFile(name, Db, FindFileHint.Default));
                Assert.Equal(ErrorStatus.FilerError, refused.ErrorStatus);
            }
        }

        [Fact]
        public void A_meter_of_the_status_bar_runs_and_stops()
        {
            using var meter = new Runtime.ProgressMeter();
            meter.MeterProgress();
            meter.Start("Checking");
            meter.SetLimit(2);
            meter.MeterProgress();

            Assert.Equal(50, Session.Progress.Shown.Percent);
            meter.Stop();
            Assert.False(Session.Progress.IsBusy);
        }
    }
}
