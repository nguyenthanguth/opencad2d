using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What a test or a closed window made can be collected: the whole suite grew to 20 GB while WPF kept the dispatcher of every
    /// test thread, and the Help site kept the last window's model. Run alone, since each model made replaces what the Help site
    /// holds.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class TestThreadsLetGoTests
    {
        [Fact]
        public void AnElementLaidOutOnATestThread_IsCollectedOnceTheThreadEnds()
        {
            WeakReference element = OnThread(() =>
            {
                var border = new Border();
                border.Measure(new Size(200, 100));
                border.Arrange(new Rect(0, 0, 200, 100));
                return border;
            });

            Assert.False(Survives(element));
        }

        [Fact]
        public void TheHelpSite_DoesNotKeepAWindowsModelAlive()
        {
            WeakReference model = OnThread(() => new MainViewModel());

            Assert.False(Survives(model));
        }

        [Fact]
        public void EveryThreadOfATestThatIsAWindowThreadIsMadeByTheOneHelper()
        {
            string[] offending = Directory
                .GetFiles(Path.GetDirectoryName(Here()), "*.cs")
                .Where(file => Path.GetFileName(file) != "WpfTestSync.cs")
                .Where(file => Path.GetFileName(file) != Path.GetFileName(Here()))
                .Where(file =>
                {
                    string text = File.ReadAllText(file);
                    return text.Contains("SetApartmentState")
                        && Regex.IsMatch(text, @"\bnew\s+(System\.Threading\.)?Thread\s*\(");
                })
                .Select(Path.GetFileName)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            Assert.True(
                offending.Length == 0,
                "Make the window threads of these files with WpfTestSync.NewThread(, which ends their dispatcher: "
                    + string.Join(", ", offending)
            );
        }

        private static string Here([CallerFilePath] string file = null) => file;

        /// <summary>Makes an object on a window thread of its own, as a test does, and keeps only a weak reference to it.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference OnThread(Func<object> make)
        {
            WeakReference made = null;
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    made = new WeakReference(make());
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
            return made;
        }

        private static bool Survives(WeakReference reference)
        {
            for (int i = 0; i < 3 && reference.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            return reference.IsAlive;
        }
    }
}
