using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using OpenCAD2D.TestSupport;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The window's recovery of a damaged file, on a worker and at once, tells its share on the meter, and a stop opens
    /// nothing.
    /// </summary>
    public sealed class RecoverLongWorkWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string Damaged()
        {
            string path = Path.Combine(_folder.FullPath, "plan.dwg");
            LostDwgMap.Write(path);
            return path;
        }

        // Every percent the meter of the recovery showed, the meter stopped at the first where asked.
        private static List<int> Watch(MainViewModel model, bool stop)
        {
            var percents = new List<int>();
            model.Progress.Changed += (sender, e) =>
            {
                CadProgressMeter shown = model.Progress.Shown;

                if (shown != null && shown.Percent > 0)
                {
                    lock (percents)
                    {
                        percents.Add(shown.Percent);
                    }

                    if (stop && shown.Percent < 100)
                    {
                        shown.Cancel();
                    }
                }
            };
            return percents;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OpenOfADamagedDwgShowsItsPercentAndStoppedOpensNothing(bool stop)
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var model = new MainViewModel { AskRecover = line => true };
                List<int> percents = Watch(model, stop);

                bool opened = model.Open(Damaged());

                Assert.NotEmpty(percents);
                Assert.Equal(!stop, opened);
                Assert.Equal(stop, model.Document == null);

                if (stop)
                {
                    Assert.Contains("Opening plan.dwg stopped.", model.History);
                }
            });
        }

        [Fact]
        public void OpenInTheBackgroundRecoversWithItsPercentOnTheMeter()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var model = new MainViewModel { AskRecover = line => true };
                List<int> percents = Watch(model, stop: false);
                var labels = new List<string>();
                model.Progress.Changed += (sender, e) => labels.Add(model.Progress.Shown?.Label);

                Task<bool> opened = model.OpenAsync(Damaged());
                DateTime end = DateTime.UtcNow + WpfTestSync.GenerousTimeout;

                while (!opened.IsCompleted)
                {
                    Assert.True(DateTime.UtcNow < end, "Not done in time.");
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Thread.Sleep(5);
                }

                Assert.True(opened.Result);
                Assert.Equal("plan.dwg (recovered)", model.Document.Title);
                Assert.NotEmpty(percents);
                Assert.Contains("Opening plan.dwg", labels);
            });
        }
    }
}
