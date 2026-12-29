using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Interop;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;
using OpenCAD2D.UI;
using OpenCAD2D.Windows;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Application;
using Forms = System.Windows.Forms;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What a tool's dialogs, menus and status bar items do across threads and as the tool ends. No window is shown.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ToolUiReviewTests : Drawings
    {
        private readonly Func<TaskDialogConfig, (int, int, bool)> _native = TaskDialogRun.Native;
        private readonly Func<Forms.Form, Forms.IWin32Window, Forms.DialogResult> _showForm = Dialogs.ShowForm;

        public ToolUiReviewTests()
        {
            MgdHost.Register();
            CadCodeHost.ActiveSession = () => Session;
            CadCodeHost.MainWindow = new IntPtr(1234);
        }

        public override void Dispose()
        {
            Application.StatusBar.Panes.Clear();
            Application.StatusBar.TrayItems.Clear();
            TaskDialogRun.Native = _native;
            Dialogs.ShowForm = _showForm;
            CadCodeHost.ShowBubble = null;
            CadCodeHost.StatusOrigin = null;
            CadCodeHost.StatusChanged = null;
            CadCodeHost.ActiveSession = null;
            CadCodeHost.MainWindow = IntPtr.Zero;
            base.Dispose();
        }

        [Fact]
        public void A_task_dialogs_callback_runs_as_its_tools_code()
        {
            bool owned = false;
            var dialog = new TaskDialog
            {
                Callback = (open, args, data) =>
                {
                    owned = new StackTrace()
                        .GetFrames()
                        .Any(f => f.GetMethod().Name == "Run" && f.GetMethod().DeclaringType?.Name == "ToolOwner");
                    return false;
                },
            };
            TaskDialogRun.Native = config =>
            {
                var callback = Marshal.GetDelegateForFunctionPointer<TaskDialogNativeCallback>(config.Callback);
                callback(IntPtr.Zero, (int)TaskDialogNotification.ButtonClicked, (IntPtr)1, IntPtr.Zero, IntPtr.Zero);
                return (1, 0, false);
            };

            dialog.Show();

            Assert.True(owned);
        }

        [Fact]
        public void The_status_bar_is_changed_by_a_thread_of_the_tool_while_the_window_reads_it()
        {
            var kept = Enumerable.Range(0, 40).Select(i => new Pane { Text = "k" + i }).ToList();
            kept.ForEach(p => Application.StatusBar.Panes.Add(p));
            var stop = new ManualResetEventSlim();
            Exception thrown = null;
            var thread = new Thread(() =>
            {
                var pane = new Pane { Text = "x" };

                while (!stop.IsSet && thrown == null)
                {
                    thrown = Record.Exception(() =>
                    {
                        Application.StatusBar.Panes.Insert(0, pane);
                        Application.StatusBar.Panes.Remove(pane);
                    });
                }
            });
            thread.Start();
            var changing = new SpinWait();

            // The other thread is at work before the first read.
            while (thread.ThreadState == System.Threading.ThreadState.Unstarted)
            {
                changing.SpinOnce();
            }

            Exception read = null;

            for (int i = 0; i < 100000 && read == null; i++)
            {
                read = Record.Exception(() =>
                {
                    int count = CadCodeHost.StatusItems().Count;
                    Assert.True(count == 40 || count == 41, "read " + count);
                });
            }

            stop.Set();
            thread.Join();
            Assert.Null(read);
            Assert.Null(thrown);
        }

        [Fact]
        public void A_tools_modal_dialog_marks_the_app_busy_as_a_modal_window_does()
        {
            var busy = new List<bool>();
            Dialogs.ShowForm = (form, owner) =>
            {
                busy.Add(ComponentDispatcher.IsThreadModal);
                return Forms.DialogResult.OK;
            };
            void Answer(object sender, CadUiRequestEventArgs e)
            {
                if (e.Name == "TOOLPICK" || e.Name == "GETFILED")
                {
                    busy.Add(ComponentDispatcher.IsThreadModal);
                    e.Handled = true;
                }
            }

            Session.UiRequested += Answer;

            try
            {
                using var form = new Forms.Form();
                Application.ShowModalDialog(IntPtr.Zero, form, false);
                new ColorDialog().ShowDialog();
                new OpenFileDialog("t", "", "", "n", 0).ShowDialog();
            }
            finally
            {
                Session.UiRequested -= Answer;
            }

            Assert.Equal(new[] { true, true, true }, busy);
            Assert.False(ComponentDispatcher.IsThreadModal);
        }

        [Fact]
        public void A_commands_bubble_and_place_are_asked_of_the_window_on_the_drawings_thread()
        {
            var threads = new List<int>();
            CadCodeHost.ShowBubble = _ =>
            {
                threads.Add(Environment.CurrentManagedThreadId);
                return true;
            };
            CadCodeHost.StatusOrigin = () =>
            {
                threads.Add(Environment.CurrentManagedThreadId);
                return (10, 20);
            };
            var tray = new TrayItem();
            Application.StatusBar.TrayItems.Add(tray);
            System.Drawing.Point at = default;
            int command = 0;
            CadCommandSession session = CommandRun.Session(_ =>
            {
                command = Environment.CurrentManagedThreadId;
                tray.ShowBubbleWindow(new TrayItemBubbleWindow { Title = "T" });
                at = tray.PointToScreen(new System.Drawing.Point(1, 2));
            });
            CadCodeHost.ActiveSession = () => session;

            session.Feed("Q");

            Assert.NotEqual(Environment.CurrentManagedThreadId, command);
            Assert.Equal(new[] { Environment.CurrentManagedThreadId, Environment.CurrentManagedThreadId }, threads);
            Assert.Equal(new System.Drawing.Point(11, 22), at);
            Tool.AssertEnded(session);
        }
    }
}
