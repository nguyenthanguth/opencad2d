using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A program that watches the clipboard (clipboard history, a remote-desktop or phone sync, a screenshot tool) opens it
    /// at every change and asks for the text, and Windows puts that question to the program that set the clipboard: its
    /// thread has to answer before the watcher lets go. A copy that only slept between its tries never answered, so on
    /// such a machine it failed every time. The seam tests below exercise <see cref="CadWindowsClipboard.SetAndFlush"/>
    /// without touching the real Windows clipboard; the live Win32 API test is skipped so automated runs never touch it.
    /// </summary>
    public sealed class WindowsClipboardWatcherTests
    {
        private const int ClipboardCantOpen = unchecked((int)0x800401D0);
        private const uint UnicodeText = 13;

        [DllImport("user32.dll")]
        private static extern uint GetClipboardSequenceNumber();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool OpenClipboard(IntPtr window);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseClipboard();

        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardData(uint format);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalLock(IntPtr memory);

        [DllImport("kernel32.dll")]
        private static extern bool GlobalUnlock(IntPtr memory);

        [Fact]
        public void SetAndFlush_WhileAWatcherHoldsFlushUntilMessagesArePumped_WaitsRetriesAndGivesTheWatcherTheText()
        {
            DataObject held = null;
            string watched = null;
            int flushCalls = 0;
            int waitedMs = 0;

            CadWindowsClipboard.SetAndFlush(
                new DataObject(DataFormats.UnicodeText, "watched text"),
                data => held = data,
                () =>
                {
                    flushCalls++;
                    return watched == null ? ClipboardCantOpen : 0;
                },
                ms =>
                {
                    waitedMs += ms;
                    watched = held?.GetData(DataFormats.UnicodeText) as string;
                }
            );

            Assert.Equal(2, flushCalls);
            Assert.Equal(100, waitedMs);
            Assert.Equal("watched text", watched);
            Assert.Equal("watched text", held?.GetData(DataFormats.UnicodeText) as string);
        }

        [Fact]
        public void SetAndFlush_WhenFlushAlwaysFails_TriesTenTimesAndThrowsComException()
        {
            int setCalls = 0;
            int flushCalls = 0;
            int waitCalls = 0;

            COMException error = Assert.Throws<COMException>(() =>
                CadWindowsClipboard.SetAndFlush(
                    new DataObject(DataFormats.UnicodeText, "blocked"),
                    _ => setCalls++,
                    () =>
                    {
                        flushCalls++;
                        return ClipboardCantOpen;
                    },
                    ms =>
                    {
                        Assert.Equal(100, ms);
                        waitCalls++;
                    }
                )
            );

            Assert.Equal(ClipboardCantOpen, error.HResult);
            Assert.Equal(1, setCalls);
            Assert.Equal(10, flushCalls);
            Assert.Equal(9, waitCalls);
        }

        [Fact(
            Skip = "Tests the live Windows OLE clipboard API (OpenClipboard, GetClipboardData, OleFlushClipboard, PeekMessage) against the real Windows clipboard; never run in automated tests."
        )]
        public void ACopyWhileAWatcherAsksForTheText_GoesThroughAndTheWatcherGetsTheText()
        {
            string watched = null;
            bool set = false;
            string read = null;

            Sta(() =>
                RealClipboard.Preserving(() =>
                {
                    var watcher = WpfTestSync.NewThread(() => watched = WatchForText());
                    watcher.IsBackground = true;
                    watcher.Start();
                    Thread.Sleep(100);

                    set = CadWindowsClipboard.TrySetText("watched text");
                    read = CadWindowsClipboard.TryGetText();

                    Assert.True(watcher.Join(10000), "The watcher never got its answer.");
                })
            );

            Assert.True(set);
            Assert.Equal("watched text", read);
            Assert.Equal("watched text", watched);
        }

        /// <summary>
        /// What such a program does once the clipboard has changed: opens it with no window, asks for the Unicode text and
        /// closes it, again and again until it has the text. The text is the one that was set, which only the setting thread can give while it
        /// has not flushed.
        /// </summary>
        private static string WatchForText()
        {
            uint seen = GetClipboardSequenceNumber();
            var clock = Stopwatch.StartNew();

            while (clock.ElapsedMilliseconds < 8000)
            {
                if (GetClipboardSequenceNumber() == seen || !OpenClipboard(IntPtr.Zero))
                {
                    continue;
                }

                try
                {
                    IntPtr data = GetClipboardData(UnicodeText);
                    IntPtr memory = data == IntPtr.Zero ? IntPtr.Zero : GlobalLock(data);

                    if (memory != IntPtr.Zero)
                    {
                        string text = Marshal.PtrToStringUni(memory);
                        GlobalUnlock(data);
                        return text;
                    }
                }
                finally
                {
                    CloseClipboard();
                }
            }

            return null;
        }

        private static void Sta(Action action)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new Xunit.Sdk.XunitException(failure.ToString());
            }
        }

        /// <summary>
        /// Helper used only by the skipped live-API test above to put back any text found on the Windows clipboard.
        /// </summary>
        private static class RealClipboard
        {
            public static void Preserving(Action action)
            {
                string before = CadWindowsClipboard.TryGetText();

                try
                {
                    action();
                }
                finally
                {
                    if (before != null)
                    {
                        CadWindowsClipboard.TrySetText(before);
                    }
                    else
                    {
                        CadWindowsClipboard.Retry(Clipboard.Clear);
                    }
                }
            }
        }
    }
}
