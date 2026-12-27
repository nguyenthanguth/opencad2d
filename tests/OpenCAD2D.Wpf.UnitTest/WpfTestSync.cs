using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Shared synchronization helpers for WPF tests: polling with a generous deadline, waiting for a background thread to queue
    /// work onto the current STA dispatcher, and running a background client while the STA dispatcher pumps.
    /// </summary>
    internal static class WpfTestSync
    {
        /// <summary>The longest a test waits for its thread to end (<see cref="JoinOrFail"/>), in seconds: 300, far above the slowest test.</summary>
        internal const int JoinSeconds = 300;

        /// <summary>The generous timeout for non-timing waits in these tests (30 seconds).</summary>
        internal static readonly TimeSpan GenerousTimeout = TimeSpan.FromSeconds(PythonWindowKit.GiveUpSeconds);

        /// <summary>
        /// Makes the thread of a test. Every window (STA) thread of this project is made here: WPF keeps the dispatcher of a thread for the
        /// life of the process, and with it what was never pumped on it (queued operations, and every element whose size changed,
        /// each canvas with its drawing), so the dispatcher is shut down when the body ends.
        /// </summary>
        internal static Thread NewThread(ThreadStart body) =>
            new Thread(() =>
            {
                try
                {
                    body();
                }
                finally
                {
                    // Null where the body made no dispatcher; one already shut down is left as it is.
                    Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();
                }
            });

        /// <summary>
        /// Waits for a thread of a test to end, and fails the test after <see cref="JoinSeconds"/> seconds instead of waiting for
        /// ever: a window thread stuck in a dialog or a wait would otherwise hang the whole run. The thread is made a background
        /// thread first, so that one left running does not keep the test process from ending.
        /// </summary>
        internal static void JoinOrFail(Thread thread)
        {
            if (!thread.Join(TimeSpan.FromSeconds(JoinSeconds)))
            {
                try
                {
                    thread.IsBackground = true;
                }
                catch (ThreadStateException)
                {
                    // The thread ended just after the wait gave up: nothing is left to keep the process alive.
                }

                Assert.Fail("The test's thread did not end within " + JoinSeconds + " seconds (a hang or a deadlock).");
            }
        }

        /// <summary>Polls <paramref name="condition"/> every few milliseconds until it becomes true or <paramref name="timeout"/> elapses.</summary>
        internal static bool WaitUntil(Func<bool> condition, TimeSpan timeout)
        {
            var watch = Stopwatch.StartNew();

            while (!condition())
            {
                if (watch.Elapsed >= timeout)
                {
                    return condition();
                }

                Thread.Sleep(5);
            }

            return true;
        }

        /// <summary>
        /// Starts <paramref name="trigger"/> on the current STA thread and waits until a background thread queues a
        /// <see cref="DispatcherPriority.Normal"/> operation on <see cref="Dispatcher.CurrentDispatcher"/> (without pumping it).
        /// </summary>
        internal static void WaitForBackgroundPost(Action trigger, string what)
        {
            Thread sta = Thread.CurrentThread;
            Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

            using (var posted = new ManualResetEventSlim(false))
            {
                DispatcherHookEventHandler onPosted = (s, e) =>
                {
                    if (Thread.CurrentThread != sta && e.Operation.Priority == DispatcherPriority.Normal)
                    {
                        posted.Set();
                    }
                };
                dispatcher.Hooks.OperationPosted += onPosted;

                try
                {
                    trigger();
                    Assert.True(
                        posted.Wait(GenerousTimeout),
                        what + " was not posted to the dispatcher within " + PythonWindowKit.GiveUpSeconds + " seconds."
                    );
                }
                finally
                {
                    dispatcher.Hooks.OperationPosted -= onPosted;
                }
            }
        }

        /// <summary>
        /// Runs <paramref name="work"/> on a background thread while the current STA dispatcher pumps. When
        /// <paramref name="onWindowThread"/> is supplied, it runs once on the STA thread as soon as <paramref name="when"/>
        /// returns true (or immediately if <paramref name="when"/> is null).
        /// </summary>
        internal static T RunClient<T>(
            Func<T> work,
            Func<bool> when = null,
            Action onWindowThread = null,
            int seconds = PythonWindowKit.GiveUpSeconds
        )
        {
            Task<T> sent = OwnThread.Run(work);
            var frame = new DispatcherFrame();
            sent.ContinueWith(_ => frame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
            DispatcherTimer timeout = new DispatcherTimer(
                TimeSpan.FromSeconds(seconds),
                DispatcherPriority.Normal,
                (s, e) => frame.Continue = false,
                Dispatcher.CurrentDispatcher
            );
            DispatcherTimer trigger = null;

            if (onWindowThread != null)
            {
                bool fired = false;
                trigger = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher.CurrentDispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(5),
                };
                trigger.Tick += (s, e) =>
                {
                    if (fired || (when != null && !when()))
                    {
                        return;
                    }

                    fired = true;
                    trigger.Stop();
                    onWindowThread();
                };
                trigger.Start();
            }

            try
            {
                Dispatcher.PushFrame(frame);
            }
            finally
            {
                timeout.Stop();
                trigger?.Stop();
            }

            Assert.True(sent.IsCompleted, "the client's request did not come back");
            return sent.Result;
        }
    }
}
