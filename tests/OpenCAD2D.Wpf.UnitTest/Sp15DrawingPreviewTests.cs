using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        internal static void Pump(Func<bool> until)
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
                    center.PropertyChanged += (_, e) => told.Add("center " + e.PropertyName);

                    // The pane binds the palette's Preview, which SetSelectedItems raises: the picture made later must raise it again.
                    center.SetSelectedItems(new[] { pane });
                    told.Clear();
                    Assert.Null(center.Preview);
                    Assert.Null(tile.Picture);
                    Assert.Null(same.Picture);
                    Pump(() =>
                        told.Contains("center Preview")
                        && told.Contains("tile Picture")
                        && told.Contains("same Picture")
                    );

                    Assert.Contains("tile Picture", told);
                    Assert.Contains("same Picture", told);
                    Assert.Contains("center Preview", told);
                    Assert.NotNull(tile.Picture);
                    Assert.Same(tile.Picture, same.Picture);
                    Assert.Equal(
                        Pixels(ExternalReferencesViewModel.PreviewOf(path, false, main.Document.Fonts, 72, 54)),
                        Pixels(tile.Picture)
                    );
                    Assert.Equal(
                        Pixels(ExternalReferencesViewModel.PreviewOf(path, false, main.Document.Fonts, 260, 190)),
                        Pixels(center.Preview)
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

                    // The read the tool asked for waits for a row that still wants it, as the tool no longer does.
                    Assert.Null(Tool(palettes, path).Picture);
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

        [Fact]
        public void RowsSelectedInTurnWhileTwoFilesAreRead_HaveOnlyTheLastOnesPaneReadMade_AndADroppedRowReadsWhenSelectedAgain()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    MainViewModel main = Shown();
                    var center = new DesignCenterViewModel(main, new[] { folder.FullPath })
                    {
                        PreviewDispatcher = Dispatcher.CurrentDispatcher,
                    };
                    var rows = new DesignCenterItemViewModel[5];
                    var keys = new XrefPreviewCache.Key[5];

                    for (int i = 0; i < rows.Length; i++)
                    {
                        string file = folder.Write("row" + i + ".dxf", CadTemplate.CreateMetric());
                        rows[i] = Row(center, file);
                        keys[i] = XrefPreviewCache.KeyOf(file, 0, main.Document.Fonts, 260, 190);
                    }

                    // Two big files take both readers for a while, so that the five reads wait in the queue behind them: both are
                    // written first, then asked for one after the other.
                    string[] heavy =
                    {
                        Big(folder, 250000, 30.0, "heavy0.dxf"),
                        Big(folder, 250000, 30.0, "heavy1.dxf"),
                    };

                    foreach (string file in heavy)
                    {
                        Assert.Null(
                            XrefPreviewCache.Drawing(
                                file,
                                main.Document.Fonts,
                                72,
                                54,
                                Dispatcher.CurrentDispatcher,
                                null
                            )
                        );
                    }

                    // Clicking through the rows: the pane asks for the picture of each as it is selected.
                    foreach (DesignCenterItemViewModel row in rows)
                    {
                        center.SetSelectedItems(new[] { row });
                        Assert.Null(center.Preview);
                    }

                    Pump(() => XrefPreviewCache.Find(keys[4]) != null);

                    Assert.NotNull(XrefPreviewCache.Find(keys[4]));

                    for (int i = 0; i < 4; i++)
                    {
                        Assert.Null(XrefPreviewCache.Find(keys[i]));
                    }

                    // A row that was dropped is read when it is selected again.
                    center.SetSelectedItems(new[] { rows[1] });
                    Assert.Null(center.Preview);
                    Pump(() => XrefPreviewCache.Find(keys[1]) != null);
                    Assert.NotNull(XrefPreviewCache.Find(keys[1]));
                    Assert.NotNull(center.Preview);
                }
            });
        }

        [Fact]
        public void AReadNoRowWantsAnyMore_IsNotMade_AndALaterAskReadsTheFile()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                using (var log = new LogOf(folder.FullPath))
                {
                    string path = Big(folder, 50, 30.0);
                    MainViewModel main = Shown();
                    XrefPreviewCache.Key key = XrefPreviewCache.KeyOf(path, 0, main.Document.Fonts, 72, 54);
                    bool told = false;
                    ImageSource gave = null;

                    Assert.Null(
                        XrefPreviewCache.Drawing(
                            path,
                            main.Document.Fonts,
                            72,
                            54,
                            Dispatcher.CurrentDispatcher,
                            picture =>
                            {
                                gave = picture;
                                told = true;
                            },
                            () => false
                        )
                    );
                    Pump(() => told);

                    Assert.Null(gave);
                    Assert.Null(XrefPreviewCache.Find(key));

                    told = false;
                    Assert.Null(
                        XrefPreviewCache.Drawing(
                            path,
                            main.Document.Fonts,
                            72,
                            54,
                            Dispatcher.CurrentDispatcher,
                            picture =>
                            {
                                gave = picture;
                                told = true;
                            }
                        )
                    );
                    Pump(() => told);

                    // Empty once on the hosted machine (2026-12-27) and never here: say why where it is so again.
                    Assert.True(gave != null, "No picture; told: " + told + "; logged: " + log);
                    Assert.NotNull(XrefPreviewCache.Find(key));
                }
            });
        }

        [Fact]
        public void AReadThatFails_TellsTheRowNoPicture_AndSaysWhy()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                using (var log = new LogOf(folder.FullPath))
                {
                    string path = Big(folder, 50, 30.0);
                    MainViewModel main = Shown();
                    bool told = false;
                    ImageSource gave = null;

                    // What is thrown on the reading thread outside PreviewOf's own catch: the row was told null, and nothing said.
                    XrefPreviewCache.Drawing(
                        path,
                        main.Document.Fonts,
                        72,
                        54,
                        Dispatcher.CurrentDispatcher,
                        picture =>
                        {
                            gave = picture;
                            told = true;
                        },
                        () => throw new InvalidOperationException("the row is gone")
                    );
                    Pump(() => told);

                    Assert.True(told);
                    Assert.Null(gave);
                    Assert.Contains("InvalidOperationException: the row is gone", log.ToString());
                }
            });
        }

        [Fact]
        public void AFileThatIsNoDrawing_SaysWhatWasThrownAndWhere()
        {
            using (var folder = new TestFolder())
            using (var log = new LogOf(folder.FullPath))
            {
                string path = folder.WriteText("broken.dwg", "AC1032 and no more");

                Assert.Null(ExternalReferencesViewModel.PreviewOf(path, false, null, 72, 54));
                Assert.Contains("Exception: ", log.ToString());
                Assert.Contains("   at ", log.ToString());
            }
        }

        /// <summary>What the library's log says of the files of one folder while this lives, whatever thread says it.</summary>
        private sealed class LogOf : TraceListener
        {
            private readonly string _folder;
            private readonly List<string> _lines = new List<string>();

            public LogOf(string folder)
            {
                _folder = folder;
                Trace.Listeners.Add(this);
            }

            public override void Write(string message) { }

            public override void WriteLine(string message)
            {
                if (message != null && message.Contains(_folder))
                {
                    lock (_lines)
                    {
                        _lines.Add(message);
                    }
                }
            }

            public override void WriteLine(string message, string category) => WriteLine(message);

            public override string ToString()
            {
                lock (_lines)
                {
                    return string.Join(Environment.NewLine, _lines);
                }
            }

            protected override void Dispose(bool disposing)
            {
                Trace.Listeners.Remove(this);
                base.Dispose(disposing);
            }
        }
    }
}
