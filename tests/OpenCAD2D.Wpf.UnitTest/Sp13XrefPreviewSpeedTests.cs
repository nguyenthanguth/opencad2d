using System;
using System.IO.Packaging;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.Wpf.UnitTest.Sp13XrefPreviewTests;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Selecting the row of a drawing of 100 000 lines in the External References palette with Preview on: the file was read and
    /// drawn on the thread of the window at each selection (0.25 s here, 0.5 s the first time). Now a window gets the row selected at once and the
    /// picture when it is made on another thread, and a file read before gives its picture at once. The file is written and the
    /// palette made before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Sp13XrefPreviewSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public Sp13XrefPreviewSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        [Trait("Category", "Timing")]
        public void SelectingTheRowOfADrawingOf100000Lines_InAWindow_ReturnsBeforeTheFileIsRead() =>
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    string path = Big(folder, 100000, 30.0);
                    TimeSpan best = SpeedGuard.AssertWithin(
                        0.1,
                        () =>
                        {
                            ExternalReferencesViewModel palette = PaletteOver(folder, path);
                            palette.PreviewDispatcher = Dispatcher.CurrentDispatcher;
                            return palette;
                        },
                        palette =>
                        {
                            palette.Selected = palette.Rows[1];
                            _ = palette.Preview;
                        }
                    );
                    _output.WriteLine("best of the runs: " + best.TotalMilliseconds.ToString("0.0") + " ms");
                }
            });

        [Fact]
        [Trait("Category", "Timing")]
        public void SelectingAgainTheRowOfADrawingOf100000Lines_NotWrittenSince_GivesThePictureKept() =>
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    string path = Big(folder, 100000, 30.0);
                    TimeSpan best = SpeedGuard.AssertWithin(
                        0.1,
                        () =>
                        {
                            ExternalReferencesViewModel palette = PaletteOver(folder, path);
                            ReferenceRowViewModel big = palette.Rows[1];
                            palette.Selected = big;
                            Assert.NotNull(palette.Preview);
                            palette.Selected = palette.Rows[2];
                            Assert.NotNull(palette.Preview);
                            return palette;
                        },
                        palette =>
                        {
                            palette.Selected = palette.Rows[1];
                            Assert.NotNull(palette.Preview);
                        }
                    );
                    _output.WriteLine("best of the runs: " + best.TotalMilliseconds.ToString("0.0") + " ms");
                }
            });
    }
}
