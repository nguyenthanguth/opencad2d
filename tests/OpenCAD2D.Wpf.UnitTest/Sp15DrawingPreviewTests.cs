using System;
using System.IO.Packaging;
using System.Linq;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.Sp13XrefPreviewTests;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The pictures of a drawing file in DesignCenter (a drawing's row and the preview pane) and on the tool palettes (a block tool
    /// of a whole drawing file) were read from disk and drawn on the thread of the window each time a row was made or selected.
    /// They now take the cache of the External References palette, and in a window the file is read and drawn on another thread
    /// and the row is told when the picture is made. In every case the picture is the one
    /// <see cref="ExternalReferencesViewModel.PreviewOf"/> gives, pixel for pixel, and with no application the file is read at once.
    /// </summary>
    public sealed class Sp15DrawingPreviewTests
    {
        private static DesignCenterItemViewModel Row(DesignCenterViewModel center, string path) =>
            new DesignCenterItemViewModel(center, DesignCenterItemKind.Drawing, "big", string.Empty, path);

        private static ToolItemViewModel Tool(ToolPalettesViewModel palettes, string path) =>
            new ToolItemViewModel(palettes, CadTool.ForBlock("big", path, string.Empty));

        /// <summary>Runs the window's messages until <paramref name="until"/> is true, for up to a minute.</summary>
        private static void Pump(Func<bool> until)
        {
            var frame = new DispatcherFrame();
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
            var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            timeout.Tick += (_, __) => frame.Continue = false;
            poll.Tick += (_, __) =>
            {
                if (until())
                {
                    frame.Continue = false;
                }
            };
            timeout.Start();
            poll.Start();
            Dispatcher.PushFrame(frame);
            timeout.Stop();
            poll.Stop();
        }

        private static MainViewModel Shown()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            return main;
        }

        [Fact]
        public void ADrawingRowOfDesignCenter_WithNoWindow_GivesThePictureOfTheFile_AndKeepsIt()
        {
            using (var folder = new TestFolder())
            {
                string path = Big(folder, 50, 30.0);
                MainViewModel main = Shown();
                var center = new DesignCenterViewModel(main, new[] { folder.FullPath });
                ImageSource small = Row(center, path).Picture;
                ImageSource large = Row(center, path).Preview;

                Assert.NotNull(small);
                Assert.NotNull(large);
                Assert.Equal(
                    Pixels(ExternalReferencesViewModel.PreviewOf(path, false, main.Document.Fonts, 72, 54)),
                    Pixels(small)
                );
                Assert.Equal(
                    Pixels(ExternalReferencesViewModel.PreviewOf(path, false, main.Document.Fonts, 260, 190)),
                    Pixels(large)
                );
                Assert.Same(small, Row(center, path).Picture);
                Assert.Same(large, Row(center, path).Preview);
            }
        }

        [Fact]
        public void ADrawingRowOfDesignCenter_WrittenSinceItWasRead_IsReadAgain()
        {
            using (var folder = new TestFolder())
            {
                string path = Big(folder, 50, 30.0);
                MainViewModel main = Shown();
                var center = new DesignCenterViewModel(main, new[] { folder.FullPath });
                ImageSource first = Row(center, path).Preview;

                Big(folder, 50, 400.0);
                System.IO.File.SetLastWriteTimeUtc(path, System.IO.File.GetLastWriteTimeUtc(path).AddSeconds(5));
                ImageSource second = Row(center, path).Preview;

                Assert.NotSame(first, second);
                Assert.NotEqual(Pixels(first), Pixels(second));
            }
        }

        [Fact]
        public void InAWindow_ADrawingRowOfDesignCenter_IsReadOffTheThreadOfTheWindow_AndTheRowIsToldWhenThePictureIsMade()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    string path = Big(folder, 50, 30.0);
                    MainViewModel main = Shown();
                    var center = new DesignCenterViewModel(main, new[] { folder.FullPath })
                    {
                        PreviewDispatcher = Dispatcher.CurrentDispatcher,
                    };
                    DesignCenterItemViewModel tile = Row(center, path);
                    DesignCenterItemViewModel same = Row(center, path);
                    DesignCenterItemViewModel pane = Row(center, path);
                    var told = new System.Collections.Generic.List<string>();
                    tile.PropertyChanged += (_, e) => told.Add("tile " + e.PropertyName);
                    same.PropertyChanged += (_, e) => told.Add("same " + e.PropertyName);
                    pane.PropertyChanged += (_, e) => told.Add("pane " + e.PropertyName);

                    Assert.Null(tile.Picture);
                    Assert.Null(same.Picture);
                    Assert.Null(pane.Preview);
                    Pump(() => told.Count >= 3);

                    Assert.Contains("tile Picture", told);
                    Assert.Contains("same Picture", told);
                    Assert.Contains("pane Preview", told);
                    Assert.NotNull(tile.Picture);
                    Assert.Same(tile.Picture, same.Picture);
                    Assert.Equal(
                        Pixels(ExternalReferencesViewModel.PreviewOf(path, false, main.Document.Fonts, 72, 54)),
                        Pixels(tile.Picture)
                    );
                    Assert.Equal(
                        Pixels(ExternalReferencesViewModel.PreviewOf(path, false, main.Document.Fonts, 260, 190)),
                        Pixels(pane.Preview)
                    );
                }
            });
        }

        [Fact]
        public void ABlockToolOfADrawingFile_WithNoWindow_GivesThePictureOfTheFile_AndKeepsIt()
        {
            using (var folder = new TestFolder())
            {
                string path = Big(folder, 50, 30.0);
                MainViewModel main = Shown();
                var palettes = new ToolPalettesViewModel(main);
                ImageSource first = Tool(palettes, path).Picture;

                Assert.NotNull(first);
                Assert.Equal(
                    Pixels(
                        ExternalReferencesViewModel.PreviewOf(
                            path,
                            false,
                            main.Document.Fonts,
                            palettes.IconSize,
                            palettes.IconSize
                        )
                    ),
                    Pixels(first)
                );
                Assert.Same(first, Tool(palettes, path).Picture);
            }
        }

        [Fact]
        public void InAWindow_ABlockToolOfADrawingFile_IsReadOffTheThreadOfTheWindow_AndTheToolIsToldWhenThePictureIsMade()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    string path = Big(folder, 50, 30.0);
                    MainViewModel main = Shown();
                    var palettes = new ToolPalettesViewModel(main) { PreviewDispatcher = Dispatcher.CurrentDispatcher };
                    ToolItemViewModel tool = Tool(palettes, path);
                    bool told = false;
                    tool.PropertyChanged += (_, e) => told |= e.PropertyName == nameof(ToolItemViewModel.Picture);

                    Assert.Null(tool.Picture);
                    Pump(() => told);

                    Assert.True(told, "the tool was not told that the picture was made");
                    Assert.Equal(
                        Pixels(
                            ExternalReferencesViewModel.PreviewOf(
                                path,
                                false,
                                main.Document.Fonts,
                                palettes.IconSize,
                                palettes.IconSize
                            )
                        ),
                        Pixels(tool.Picture)
                    );
                }
            });
        }

        [Fact]
        public void APictureMadeAfterTheToolWasRefreshed_IsNotTheToolsPicture()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    string path = Big(folder, 50, 30.0);
                    MainViewModel main = Shown();
                    var palettes = new ToolPalettesViewModel(main) { PreviewDispatcher = Dispatcher.CurrentDispatcher };
                    ToolItemViewModel tool = Tool(palettes, path);
                    var told = new System.Collections.Generic.List<string>();
                    Assert.Null(tool.Picture);
                    tool.Refresh();
                    tool.PropertyChanged += (_, e) => told.Add(e.PropertyName);
                    XrefPreviewCache.Key key = XrefPreviewCache.KeyOf(
                        path,
                        0,
                        main.Document.Fonts,
                        palettes.IconSize,
                        palettes.IconSize
                    );
                    Pump(() => XrefPreviewCache.Find(key) != null);

                    Assert.NotNull(XrefPreviewCache.Find(key));
                    Assert.DoesNotContain(nameof(ToolItemViewModel.Picture), told);
                }
            });
        }
    }
}
