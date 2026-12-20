using System;
using System.IO.Packaging;
using System.Linq;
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

        /// <summary>Runs the window's messages until the pictures of the file are made and kept, so that no read of 300 000 lines runs on into the tests that follow.</summary>
        private static void WaitForReads(string path, MainViewModel main, params (int Width, int Height)[] sizes) =>
            Sp15DrawingPreviewTests.Pump(() =>
                sizes.All(s =>
                    XrefPreviewCache.Find(XrefPreviewCache.KeyOf(path, 0, main.Document.Fonts, s.Width, s.Height))
                    != null
                )
            );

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
                    MainViewModel main = Shown();
                    Within(
                        0.1,
                        () =>
                        {
                            var center = new DesignCenterViewModel(main, new[] { folder.FullPath })
                            {
                                PreviewDispatcher = Dispatcher.CurrentDispatcher,
                            };
                            var row = new DesignCenterItemViewModel(
                                center,
                                DesignCenterItemKind.Drawing,
                                "big",
                                string.Empty,
                                path
                            );

                            // The pane reads only the first row selected.
                            center.SetSelectedItems(new[] { row });
                            return row;
                        },
                        row =>
                        {
                            _ = row.Picture;
                            _ = row.Preview;
                        }
                    );
                    WaitForReads(path, main, (72, 54), (260, 190));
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
                    MainViewModel main = Shown();
                    var palettes = new ToolPalettesViewModel(main) { PreviewDispatcher = Dispatcher.CurrentDispatcher };
                    Within(
                        0.1,
                        () =>
                        {
                            return new ToolItemViewModel(palettes, CadTool.ForBlock("big", path, string.Empty));
                        },
                        tool => _ = tool.Picture
                    );
                    WaitForReads(path, main, (palettes.IconSize, palettes.IconSize));
                }
            });
    }
}
