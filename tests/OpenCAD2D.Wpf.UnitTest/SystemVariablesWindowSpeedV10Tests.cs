using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// How much the System Variables window, open beside the drawing, slows a routine that runs many commands: a loop of 300
    /// LINE commands with the window's list attached takes about as long as with no window, since the list is read again once
    /// when the app is idle and not at every prompt (one read of some 310 variables takes about 1.5 ms).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class SystemVariablesWindowSpeedV10Tests : IDisposable
    {
        private const string Loop = "(repeat 300 (command \"LINE\" '(0 0) '(10 10) \"\"))";
        private readonly ITestOutputHelper _output;
        private readonly TestFolder _folder = new TestFolder();
        private readonly List<IDisposable> _disposables = new List<IDisposable>();

        public SystemVariablesWindowSpeedV10Tests(ITestOutputHelper output) => _output = output;

        public void Dispose()
        {
            foreach (IDisposable item in _disposables)
            {
                item.Dispose();
            }

            _folder.Dispose();
        }

        private MainViewModel Opened()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        /// <summary>Runs the loop on a drawing, with the list attached as the window attaches it where <paramref name="attached"/>, and gives how long the loop and the read that follows when the app is idle took.</summary>
        private TimeSpan Timed(bool attached)
        {
            MainViewModel model = Opened();
            var queue = new List<Action>();

            if (attached)
            {
                var dialog = new SystemVariablesViewModel(model) { PostRefresh = queue.Add };
                _disposables.Add(dialog);
            }

            var watch = Stopwatch.StartNew();
            model.Execute(Loop);

            foreach (Action read in queue)
            {
                read();
            }

            return watch.Elapsed;
        }

        [Fact]
        public void ALoopOf300Commands_WithTheListAttached_TakesAboutAsLongAsWithNoWindow()
        {
            Timed(false);
            Timed(true);

            TimeSpan bare = Timed(false);
            TimeSpan withList = Timed(true);

            _output.WriteLine(
                "loop of 300 LINE: no window "
                    + bare.TotalMilliseconds.ToString("0")
                    + " ms, list attached "
                    + withList.TotalMilliseconds.ToString("0")
                    + " ms"
            );
            Assert.True(
                withList < TimeSpan.FromTicks(bare.Ticks * 3 / 2) + TimeSpan.FromMilliseconds(150),
                "no window " + bare.TotalMilliseconds + " ms, list attached " + withList.TotalMilliseconds + " ms"
            );
        }
    }
}
