using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using OpenCAD2D.UI;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The task dialog of a tool: what Windows would be given, and what the callback is told. No dialog is shown: what
    /// would show one is replaced.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ToolTaskDialogTests : Drawings
    {
        private readonly Func<TaskDialogConfig, (int, int, bool)> _native = TaskDialogRun.Native;
        private readonly Func<IntPtr, int, IntPtr, IntPtr, IntPtr> _send = ActiveTaskDialog.Send;
        private readonly List<string> _sent = new();

        public ToolTaskDialogTests()
        {
            CadCodeHost.ActiveSession = () => Session;
            CadCodeHost.MainWindow = new IntPtr(1234);
            ActiveTaskDialog.Send = (window, message, w, l) =>
            {
                string words = message is 0x46C or 0x472 ? Marshal.PtrToStringUni(l) : l.ToString();
                _sent.Add($"{message:X} {w} {words}");
                return (IntPtr)7;
            };
        }

        public override void Dispose()
        {
            TaskDialogRun.Native = _native;
            ActiveTaskDialog.Send = _send;
            CadCodeHost.ActiveSession = null;
            CadCodeHost.MainWindow = IntPtr.Zero;
            base.Dispose();
        }

        private static string Text(IntPtr words) => Marshal.PtrToStringUni(words);

        private static string Rows(IntPtr rows, uint count)
        {
            var read = new List<string>();

            for (int i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<TaskDialogButtonRow>(
                    IntPtr.Add(rows, i * Marshal.SizeOf<TaskDialogButtonRow>())
                );
                read.Add($"{row.Id}:{Text(row.Text)}");
            }

            return string.Join(",", read);
        }

        [Fact]
        public void The_structure_is_packed_as_Windows_reads_it()
        {
            // commctrl.h packs both to the byte: 160 and 12 bytes on x64.
            Assert.Equal(160, Marshal.SizeOf<TaskDialogConfig>());
            Assert.Equal(12, Marshal.SizeOf<TaskDialogButtonRow>());
        }

        [Fact]
        public void A_new_dialog_has_AutoCADs_defaults()
        {
            var d = new TaskDialog();

            Assert.False(d.AllowDialogCancellation || d.CallbackTimer || d.CanBeMinimized || d.EnableHyperlinks);
            Assert.False(d.ExpandedByDefault || d.UseCommandLinks || d.VerificationFlagChecked || d.UseWPF);
            Assert.Null(d.WindowTitle);
            Assert.Null(d.ContentText);
            Assert.Equal(TaskDialogCommonButtons.None, d.CommonButtons);
            Assert.Equal(TaskDialogIcon.None, d.MainIcon);
            Assert.Equal((0, 0, 0, 0u), (d.DefaultButton, d.DefaultRadioButton, d.Flags, d.Width));
            Assert.Empty(d.Buttons);

            d.Width = 10;
            d.MainInstruction = "x";
            d.Buttons.AddRange(new[] { new TaskDialogButton(5, "Five") });
            d.Reset();
            Assert.Equal(0u, d.Width);
            Assert.Null(d.MainInstruction);
            Assert.Empty(d.Buttons);

            var five = new TaskDialogButton(5, "Five");
            Assert.True(five == new TaskDialogButton(5, "Five"));
            Assert.True(five != new TaskDialogButton(5, "Six"));
            Assert.Null(default(TaskDialogButton).ButtonText);
        }

        [Fact]
        public void The_dialog_goes_to_Windows_as_it_was_set_and_gives_what_was_pressed()
        {
            var d = new TaskDialog
            {
                MainInstruction = "Heading",
                ContentText = "Words",
                FooterText = "Foot",
                VerificationText = "Again",
                ExpandedText = "Hidden",
                CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.Cancel,
                MainIcon = TaskDialogIcon.Warning,
                DefaultButton = 101,
                UseCommandLinks = true,
                AllowDialogCancellation = true,
                EnableHyperlinks = true,
                CustomFooterIcon = SystemIcons.Shield,
                Width = 250,
            };
            d.Buttons.Add(new TaskDialogButton(101, "Do it\nat once"));
            d.RadioButtons.Add(new TaskDialogButton(1, "One"));
            d.RadioButtons.Add(new TaskDialogButton(2, "Two"));
            TaskDialogRun.Native = c =>
            {
                Assert.Equal((uint)Marshal.SizeOf<TaskDialogConfig>(), c.Size);
                Assert.Equal(new IntPtr(77), c.Parent);
                // Hyperlinks, a footer picture, cancellation and command links.
                Assert.Equal(0x1 | 0x4 | 0x8 | 0x10, c.Flags);
                Assert.Equal(2 | 8, c.CommonButtons);
                Assert.Equal("OpenCAD2D", Text(c.WindowTitle));
                Assert.Equal((IntPtr)65535, c.MainIcon);
                Assert.Equal(SystemIcons.Shield.Handle, c.FooterIcon);
                Assert.Equal(
                    "Heading|Words|Foot|Again|Hidden",
                    string.Join(
                        "|",
                        Text(c.MainInstruction),
                        Text(c.Content),
                        Text(c.Footer),
                        Text(c.VerificationText),
                        Text(c.ExpandedInformation)
                    )
                );
                Assert.Equal(IntPtr.Zero, c.ExpandedControlText);
                Assert.Equal("101:Do it\nat once", Rows(c.Buttons, c.ButtonCount));
                Assert.Equal("1:One,2:Two", Rows(c.RadioButtons, c.RadioButtonCount));
                Assert.Equal((101, 250u), (c.DefaultButton, c.Width));
                return (101, 2, true);
            };

            int pressed = d.Show(new IntPtr(77), out bool ticked, out int radio);

            Assert.Equal((101, true, 2), (pressed, ticked, radio));
            Assert.True(d.VerificationFlagChecked);
        }

        [Fact]
        public void Show_with_no_window_given_stands_over_the_apps_and_the_title_is_the_default_one()
        {
            var d = new TaskDialog { WindowTitle = "Mine" };
            var seen = new List<string>();
            TaskDialogRun.Native = c =>
            {
                seen.Add(
                    $"{c.Parent} {Text(c.WindowTitle)} {System.Windows.Interop.ComponentDispatcher.IsThreadModal}"
                );
                return (2, 0, false);
            };

            // The app's window is not one of this thread, so the dialog has no owner, as a tool's forms have none then.
            Assert.Equal(2, d.Show());
            TaskDialog.DefaultWindowTitle = "Ours";

            try
            {
                new TaskDialog().Show();
            }
            finally
            {
                TaskDialog.DefaultWindowTitle = null;
            }

            Assert.Equal(new[] { "1234 Mine True", "1234 Ours True" }, seen);
            Assert.False(System.Windows.Interop.ComponentDispatcher.IsThreadModal);
        }

        [Fact]
        public void The_callback_is_told_and_may_change_the_dialog_and_keep_it_open()
        {
            var told = new List<string>();
            var data = new object();
            ActiveTaskDialog held = null;
            var d = new TaskDialog
            {
                CallbackData = data,
                CallbackTimer = true,
                VerificationText = "v",
            };
            d.Callback = (open, args, carried) =>
            {
                Assert.Same(data, carried);
                held = open;
                told.Add($"{args.Notification} {args.ButtonId} {args.VerificationFlagChecked} {args.TimerTickCount}");

                if (args.Notification == TaskDialogNotification.ButtonClicked)
                {
                    Assert.True(open.SetContentText("new"));
                    open.EnableButton(1, false);
                    Assert.Equal(7, open.SetProgressBarPosition(30));
                    open.SetProgressBarRange(0, 100);
                    Assert.True(open.ClickButton(2));
                    return true;
                }

                if (args.Notification == TaskDialogNotification.Created)
                {
                    throw new InvalidOperationException("callback broke");
                }

                return false;
            };
            TaskDialogRun.Native = c =>
            {
                var call = Marshal.GetDelegateForFunctionPointer<TaskDialogNativeCallback>(c.Callback);
                var window = new IntPtr(5);
                Assert.Equal(0, call(window, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
                Assert.Equal(0, call(window, 8, (IntPtr)1, IntPtr.Zero, IntPtr.Zero));
                Assert.Equal(1, call(window, 2, (IntPtr)1, IntPtr.Zero, IntPtr.Zero));
                Assert.Equal(0, call(window, 4, (IntPtr)200, IntPtr.Zero, IntPtr.Zero));
                Assert.Equal(new IntPtr(5), held.Handle);
                call(window, 5, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                return (1, 0, false);
            };

            d.Show();

            Assert.Equal(
                new[]
                {
                    "Created 0 False 0",
                    "VerificationClicked 0 True 0",
                    "ButtonClicked 1 True 0",
                    "Timer 0 True 200",
                    "Destroyed 0 True 0",
                },
                told
            );
            Assert.Equal(new[] { "46C 0 new", "46F 1 0", "46A 30 0", "469 0 6553600", "466 2 0" }, _sent);
            Assert.Contains(Session.History, l => l.Contains("callback broke"));

            // Once closed it does nothing.
            Assert.Equal(IntPtr.Zero, held.Handle);
            Assert.False(held.ClickButton(1));
            Assert.Equal(5, _sent.Count);
        }

        [Fact]
        public void A_task_dialog_with_no_window_or_from_a_program_is_refused_in_words()
        {
            TaskDialogRun.Native = _ => throw new InvalidOperationException("shown");
            CadCodeHost.MainWindow = IntPtr.Zero;
            var refused = Assert.Throws<InvalidOperationException>(() => new TaskDialog().Show());
            Assert.Contains("needs the window of OpenCAD2D", refused.Message);

            CadCodeHost.MainWindow = new IntPtr(1234);
            Session.FeedForProgram(() =>
            {
                Assert.Contains(
                    "needs the window",
                    Assert.Throws<InvalidOperationException>(() => new TaskDialog().Show()).Message
                );
                return true;
            });
        }
    }
}
