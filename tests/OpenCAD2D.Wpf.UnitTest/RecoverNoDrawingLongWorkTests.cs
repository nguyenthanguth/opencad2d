using System;
using System.Collections.Generic;
using System.IO;
using OpenCAD2D.TestSupport;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>RECOVER with no drawing open: its share is on the meter, and a stop opens nothing.</summary>
    public sealed class RecoverNoDrawingLongWorkTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RecoverWithNoDrawingShowsItsPercentAndStoppedOpensNothing(bool stop)
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                string path = Path.Combine(_folder.FullPath, "plan.dwg");
                LostDwgMap.Write(path);
                var model = new MainViewModel { AskGetFile = request => path };
                var percents = new List<int>();
                model.Progress.Changed += (sender, e) =>
                {
                    CadProgressMeter shown = model.Progress.Shown;

                    if (shown != null && shown.Percent > 0)
                    {
                        percents.Add(shown.Percent);

                        if (stop && shown.Percent < 100)
                        {
                            shown.Cancel();
                        }
                    }
                };

                model.Execute("RECOVER");

                Assert.NotEmpty(percents);
                Assert.Equal(stop, model.Document == null);
                Assert.False(model.Progress.IsBusy);

                if (stop)
                {
                    Assert.Contains("*Cancel*", model.History);
                }
            });
        }
    }
}
