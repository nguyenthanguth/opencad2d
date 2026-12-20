using System;
using System.IO.Packaging;
using System.Windows.Threading;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.Wpf.UnitTest.Sp13XrefPreviewTests;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The picture of a drawing of 300 000 lines in DesignCenter (a row's tile and the preview pane) and on the tool palettes (a
    /// block tool of the whole file): the file was read and drawn on the thread of the window each time (about a second here). Now
    /// a window gets the row at once and the picture when it is made on another thread, and a file read before gives its picture
    /// at once. The file is written and the palette made before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Sp15DrawingPreviewSpeedTests
    {
        private const int Lines = 300000;

        private readonly ITestOutputHelper _output;

        public Sp15DrawingPreviewSpeedTests(ITestOutputHelper output) => _output = output;

        private static MainViewModel Shown()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            return main;
        }

        private void Within<T>(double seconds, Func<T> prepare, Action<T> work) =>
            _output.WriteLine(
                "best of the runs: "
                    + SpeedGuard.AssertWithin(seconds, prepare, work).TotalMilliseconds.ToString("0.0")
                    + " ms"
            );

        [Fact]
        [Trait("Category", "Timing")]
        public void ADrawingRowOf300000Lines_InAWindow_GivesItsRowBeforeTheFileIsRead() =>
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    string path = Big(folder, Lines, 30.0);
                    Within(
                        0.1,
                        () =>
                        {
                            var center = new DesignCenterViewModel(Shown(), new[] { folder.FullPath })
                            {
                                PreviewDispatcher = Dispatcher.CurrentDispatcher,
                            };
                            return new DesignCenterItemViewModel(
                                center,
                                DesignCenterItemKind.Drawing,
                                "big",
                                string.Empty,
                                path
                            );
                        },
                        row =>
                        {
                            _ = row.Picture;
                            _ = row.Preview;
                        }
                    );
                }
            });

        [Fact]
        [Trait("Category", "Timing")]
        public void ADrawingRowOf300000Lines_ReadBefore_GivesItsPictureKept() =>
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    string path = Big(folder, Lines, 30.0);
                    MainViewModel main = Shown();
                    var center = new DesignCenterViewModel(main, new[] { folder.FullPath });
                    Assert.NotNull(
                        new DesignCenterItemViewModel(
                            center,
                            DesignCenterItemKind.Drawing,
                            "big",
                            string.Empty,
                            path
                        ).Preview
                    );
                    Within(
                        0.1,
                        () =>
                            new DesignCenterItemViewModel(
                                center,
                                DesignCenterItemKind.Drawing,
                                "big",
                                string.Empty,
                                path
                            ),
                        row => Assert.NotNull(row.Preview)
                    );
                }
            });

        [Fact]
        [Trait("Category", "Timing")]
        public void ABlockToolOfADrawingFileOf300000Lines_InAWindow_GivesItsToolBeforeTheFileIsRead() =>
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    string path = Big(folder, Lines, 30.0);
                    Within(
                        0.1,
                        () =>
                        {
                            var palettes = new ToolPalettesViewModel(Shown())
                            {
                                PreviewDispatcher = Dispatcher.CurrentDispatcher,
                            };
                            return new ToolItemViewModel(palettes, CadTool.ForBlock("big", path, string.Empty));
                        },
                        tool => _ = tool.Picture
                    );
                }
            });
    }
}
