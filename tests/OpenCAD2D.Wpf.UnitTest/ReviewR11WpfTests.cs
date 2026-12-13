using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Review R11, the controls: the session that ends, a drawing handed over early, a pan that loses the mouse, the crash
    /// box shown once, the getfiled filter, Esc in the dialogs, the workspace's subscriptions and the Drawing Recovery palette.
    /// </summary>
    public sealed class ReviewR11WpfTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        private static Exception Thrown(Exception exception)
        {
            try
            {
                throw exception;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        private static string NewLog() =>
            Path.Combine(Path.GetTempPath(), "gh-r11-" + Guid.NewGuid().ToString("N"), "crash.log");

        private static int Entries(string path) =>
            File.Exists(path) ? File.ReadAllLines(path).Count(l => l.StartsWith("==== ", StringComparison.Ordinal)) : 0;

        private static void Clean(string path)
        {
            string folder = Path.GetDirectoryName(path);

            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        // ---- M1: the session ends ----

        private static SessionEndingCancelEventArgs SessionEnding() =>
            (SessionEndingCancelEventArgs)
                Activator.CreateInstance(
                    typeof(SessionEndingCancelEventArgs),
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    new object[] { ReasonSessionEnding.Logoff },
                    null
                );

        private MainViewModel ModelWithChanges()
        {
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            CadDocument document = model.Document;
            Assert.True(
                document
                    .ApplyEdit("LINE", null, scope =>
                        scope.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)))
                    )
                    .Succeeded
            );
            return model;
        }

        [Fact]
        public void ALogoffWithChangesNotSaved_AsksAndCancelKeepsTheSessionRunning()
        {
            MainViewModel model = ModelWithChanges();
            int asked = 0;
            model.AskSaveAll = documents =>
            {
                asked++;
                return CadSaveChoice.Cancel;
            };
            SessionEndingCancelEventArgs args = SessionEnding();

            CadAppHost.SessionEndingHandler(model)(null, args);

            Assert.Equal(1, asked);
            Assert.True(args.Cancel);
        }

        [Fact]
        public void ALogoffWithChangesNotSaved_LetsTheSessionEndOnDontSave_AndOnSaveWritesTheFile()
        {
            MainViewModel model = ModelWithChanges();
            model.AskSaveAll = documents => CadSaveChoice.Save;
            SessionEndingCancelEventArgs args = SessionEnding();

            CadAppHost.SessionEndingHandler(model)(null, args);

            Assert.False(args.Cancel);
            Assert.Equal(4, CadDocument.Open(model.Document.FileName).EntityCount);

            // Another program may still stop the session: the drawing is not let go.
            Assert.True(model.HasDocument);

            // With nothing to save nothing is asked.
            model.AskSaveAll = documents => throw new InvalidOperationException("asked");
            args = SessionEnding();
            CadAppHost.SessionEndingHandler(model)(null, args);
            Assert.False(args.Cancel);
        }

        [Fact]
        public void AfterTheSessionEndWasAnswered_TheWindowsClosingDoesNotAskAgain_AndLetsTheDrawingsGo()
        {
            MainViewModel model = ModelWithChanges();
            int asked = 0;
            model.AskSaveAll = documents =>
            {
                asked++;
                return CadSaveChoice.DontSave;
            };
            SessionEndingCancelEventArgs args = SessionEnding();

            CadAppHost.SessionEndingHandler(model)(null, args);
            Assert.False(args.Cancel);
            Assert.True(model.SessionEndAnswered);

            // The shutdown closes the window, whose Closing asks ConfirmExit.
            Assert.True(model.ConfirmExit());

            Assert.Equal(1, asked);
            Assert.False(model.HasDocument);
        }

        [Fact]
        public void ASessionEndThatIsCancelled_LeavesNoAnswerBehind_SoTheNextCloseAsks()
        {
            MainViewModel model = ModelWithChanges();
            int asked = 0;
            model.AskSaveAll = documents =>
            {
                asked++;
                return CadSaveChoice.Cancel;
            };
            SessionEndingCancelEventArgs args = SessionEnding();

            CadAppHost.SessionEndingHandler(model)(null, args);

            Assert.True(args.Cancel);
            Assert.False(model.SessionEndAnswered);
            Assert.False(model.ConfirmExit());
            Assert.Equal(2, asked);
            Assert.True(model.HasDocument);
        }

        // ---- M2: a drawing handed over before the app is ready ----

        [Fact]
        public void ADrawingHandedOverBeforeTheWindowAndTheOpenerExist_WaitsAndOpensWhenTheAppIsReady()
        {
            OnSta(() =>
            {
                Dispatcher ui = Dispatcher.CurrentDispatcher;
                var failures = new List<Exception>();
                ui.UnhandledException += (s, e) =>
                {
                    failures.Add(e.Exception);
                    e.Handled = true;
                };
                bool ready = false;
                var opened = new List<string>();
                var forwarded = new CadForwardedFiles(() => ready, opened.Add);
                Action<string> handOver = CadAppHost.HandOver(ui, () => null, forwarded);

                // The pipe answers from its own thread; the window and the opener are not made yet.
                handOver(@"D:\b.dxf");

                var frame = new DispatcherFrame();
                ui.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);

                Assert.Empty(failures);
                Assert.Empty(opened);
                Assert.Equal(1, forwarded.Waiting);

                ready = true;
                forwarded.Retry();
                Assert.Equal(new[] { @"D:\b.dxf" }, opened);
            });
        }

        // ---- M3: a pan that loses the mouse ----

        private static void OnCanvas(Action<CadCanvas> test)
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel();
                    model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _)));
                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                    };
                    canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                    canvas.Measure(new Size(800, 600));
                    canvas.Arrange(new Rect(0, 0, 800, 600));
                    canvas.RenderNow();
                    test(canvas);
                    canvas.Dispose();
                }
            });
        }

        private static void LoseCapture(CadCanvas canvas) =>
            canvas.RaiseEvent(
                new MouseEventArgs(Mouse.PrimaryDevice, 0)
                {
                    RoutedEvent = Mouse.LostMouseCaptureEvent,
                    Source = canvas,
                }
            );

        [Fact]
        public void APanThatLosesTheMouseCapture_EndsAndTheNextMoveDoesNotPan()
        {
            OnCanvas(canvas =>
            {
                Point start = new Point(100, 100);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, start);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, start, MouseButton.Middle);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(150, 130));
                Point panned = CanvasMouseTests.At(canvas, 1000, 1000);

                LoseCapture(canvas);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 250));

                Point after = CanvasMouseTests.At(canvas, 1000, 1000);
                Assert.Equal(panned.X, after.X, 6);
                Assert.Equal(panned.Y, after.Y, 6);
            });
        }

        [Fact]
        public void EscDuringAPan_EndsItAndTheNextMoveDoesNotPan()
        {
            OnCanvas(canvas =>
            {
                Point start = new Point(100, 100);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, start);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, start, MouseButton.Middle);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(150, 130));
                Point panned = CanvasMouseTests.At(canvas, 1000, 1000);

                Assert.True(canvas.CancelGesture());
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 250));

                Point after = CanvasMouseTests.At(canvas, 1000, 1000);
                Assert.Equal(panned.X, after.X, 6);
                Assert.Equal(panned.Y, after.Y, 6);
            });
        }

        [Fact]
        public void ABoxPressThatLosesTheMouseCapture_IsDroppedOnceTheLossIsHandled()
        {
            OnCanvas(canvas =>
            {
                FieldInfo box = typeof(CadCanvas).GetField("_boxFrom", BindingFlags.Instance | BindingFlags.NonPublic);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(20, 20));
                CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(20, 20));
                Assert.True(((Point?)box.GetValue(canvas)).HasValue);

                LoseCapture(canvas);
                var frame = new DispatcherFrame();
                canvas.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);

                Assert.False(((Point?)box.GetValue(canvas)).HasValue);
            });
        }

        [Fact]
        public void ABoxPressWhileTheLeftButtonIsStillHeld_SurvivesAMiddleButtonPanThatEnds()
        {
            OnCanvas(canvas =>
            {
                FieldInfo box = typeof(CadCanvas).GetField("_boxFrom", BindingFlags.Instance | BindingFlags.NonPublic);
                canvas.LeftButtonHeld = () => true;
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(20, 20));
                CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(20, 20));
                CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(20, 20), MouseButton.Middle);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, new Point(20, 20), MouseButton.Middle);

                // The middle button's release of the capture reaches the canvas.
                LoseCapture(canvas);
                var frame = new DispatcherFrame();
                canvas.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);

                Assert.True(((Point?)box.GetValue(canvas)).HasValue);
            });
        }

        // ---- M4 and L3: the crash box and the fatal entry ----

        [Fact]
        public void AFaultThatComesBackWhileTheBoxIsUp_IsWrittenButNotShownAgain()
        {
            string path = NewLog();

            try
            {
                int shown = 0;
                Action<string, string> show = null;
                bool inner = true;
                show = (text, title) =>
                {
                    shown++;

                    if (inner)
                    {
                        inner = false;

                        // The timer ticks again inside the nested message loop of the box.
                        Assert.True(
                            CadCrashLog.OnDispatcherException(
                                path,
                                "T",
                                Thrown(new ArgumentException("again")),
                                null,
                                null,
                                show
                            )
                        );
                    }
                };

                bool handled = CadCrashLog.OnDispatcherException(
                    path,
                    "T",
                    Thrown(new ArgumentException("first")),
                    null,
                    null,
                    show
                );

                Assert.True(handled);
                Assert.Equal(1, shown);
                Assert.Equal(2, Entries(path));

                // The box is closed: the next fault shows one again.
                CadCrashLog.OnDispatcherException(path, "T", Thrown(new ArgumentException("later")), null, null, show);
                Assert.Equal(2, shown);
            }
            finally
            {
                Clean(path);
            }
        }

        [Fact]
        public void AFatalFault_IsWrittenOnce_ByTheDispatcherHandlerAndTheDomainHandlerTogether()
        {
            string path = NewLog();

            try
            {
                Exception fatal = Thrown(new OutOfMemoryException("no memory"));

                bool handled = CadCrashLog.OnDispatcherException(path, "T", fatal, null, null, (text, title) => { });
                CadCrashLog.OnDomainException(path, fatal, true, null);

                Assert.False(handled);
                Assert.Equal(1, Entries(path));

                // Another fault the domain handler is told of is still written.
                CadCrashLog.OnDomainException(path, Thrown(new InvalidOperationException("other")), true, null);
                Assert.Equal(2, Entries(path));
            }
            finally
            {
                Clean(path);
            }
        }

        [Fact]
        public void OutOfMemory_TriesAnAutosaveBeforeTheEnd_ButANativeFaultDoesNot()
        {
            string path = NewLog();

            try
            {
                int saves = 0;
                string text = null;
                Func<IReadOnlyList<string>> autosave = () =>
                {
                    saves++;
                    return new[] { @"D:\plan.autosave.dxf" };
                };

                CadCrashLog.OnDispatcherException(
                    path,
                    "T",
                    Thrown(new OutOfMemoryException()),
                    null,
                    autosave,
                    (message, title) => text = message
                );
                Assert.Equal(1, saves);
                Assert.Contains("autosave", text);
                Assert.DoesNotContain("are not saved", text);

                CadCrashLog.OnDispatcherException(
                    path,
                    "T",
                    Thrown(new System.Runtime.InteropServices.SEHException()),
                    null,
                    autosave,
                    (message, title) => text = message
                );
                CadCrashLog.OnDispatcherException(
                    path,
                    "T",
                    Thrown(new InvalidOperationException()),
                    null,
                    autosave,
                    (message, title) => text = message
                );
                Assert.Equal(1, saves);

                // An autosave that fails does not stop the box or the entry.
                CadCrashLog.OnDispatcherException(
                    path,
                    "T",
                    Thrown(new OutOfMemoryException()),
                    null,
                    () => throw new IOException("disk"),
                    (message, title) => text = message
                );
                Assert.Contains("are not saved", text);
            }
            finally
            {
                Clean(path);
            }
        }

        [Fact]
        public void APathNetFrameworkRefusesWithNotSupported_ReturnsNullAndDoesNotThrow()
        {
            Assert.Null(
                CadCrashLog.Write(@"C:\a:b\crash.log", Thrown(new InvalidOperationException("x")), "test", null)
            );
        }

        // ---- L1: getfiled ----

        [Theory]
        [InlineData("dwg|dxf")]
        [InlineData("dwg;dxf")]
        [InlineData("|")]
        [InlineData("dw|g")]
        public void TheGetfiledFilter_IsOneAWindowsDialogAccepts(string extension)
        {
            OnSta(() =>
            {
                string filter = CadGetFileDialog.FilterOf(new CadGetFileRequest("t", string.Empty, extension, 0));

                new Microsoft.Win32.OpenFileDialog { Filter = filter };
            });
        }

        [Fact]
        public void ABarInTheGetfiledExtension_SeparatesExtensionsAsASemicolonDoes()
        {
            Assert.Equal(
                CadGetFileDialog.FilterOf(new CadGetFileRequest("t", string.Empty, "dwg;dxf", 0)),
                CadGetFileDialog.FilterOf(new CadGetFileRequest("t", string.Empty, "dwg|dxf", 0))
            );
        }

        // ---- L2: Esc and Enter ----

        private static IEnumerable<Button> ButtonsOf(DependencyObject root)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is Button button)
                {
                    yield return button;
                }

                if (child is DependencyObject next)
                {
                    foreach (Button inner in ButtonsOf(next))
                    {
                        yield return inner;
                    }
                }
            }
        }

        [Fact]
        public void BlocksAppLoadAndTheGdtPickers_HaveACancelButtonSoEscClosesThem()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var windows = new List<Window>();

                try
                {
                    windows.Add(
                        new BlocksPaletteWindow(
                            new BlocksPaletteViewModel(
                                new CadInsertRequest(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf")),
                                null
                            )
                        )
                    );
                    windows.Add(new AppLoadWindow(new AppLoadViewModel(model)));
                    windows.Add(new GdtSymbolWindow('j'));
                    windows.Add(new GdtMaterialWindow(CadMaterialCondition.Least));

                    foreach (Window window in windows)
                    {
                        Assert.True(
                            ButtonsOf(window).Count(b => b.IsCancel) == 1,
                            window.GetType().Name + " has no one cancel button"
                        );
                    }
                }
                finally
                {
                    foreach (Window window in windows)
                    {
                        window.Close();
                    }
                }
            });
        }

        [Fact]
        public void TheSaveQuestion_AnswersYesToEnter()
        {
            OnSta(() =>
            {
                CadQuestionWindow question = CadQuestionWindow.ForSave(
                    new[] { CadDocument.From(new DxfDatabase("AC1027"), "notes.dxf") }
                );

                try
                {
                    Button yes = ButtonsOf(question).Single(b => b.Name == "YesButton");
                    Assert.True(yes.IsDefault);
                    Assert.True(ButtonsOf(question).Single(b => b.Name == "ThirdButton").IsCancel);
                }
                finally
                {
                    question.Close();
                }
            });
        }

        // ---- L5: the workspace and the models it has had ----

        private static int HandlersOf(object owner, Type declaring, string eventName, object target)
        {
            var field = declaring.GetField(
                eventName,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
            );
            var handler = (Delegate)field.GetValue(owner);
            return handler == null ? 0 : handler.GetInvocationList().Count(d => ReferenceEquals(d.Target, target));
        }

        /// <summary>How many handlers of the window's Deactivated event belong to <paramref name="target"/>.</summary>
        private static int DeactivatedHandlersOf(Window window, object target)
        {
            var events = (System.ComponentModel.EventHandlerList)
                typeof(Window).GetField("_events", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);
            object key = typeof(Window)
                .GetField("EVENT_DEACTIVATED", BindingFlags.Static | BindingFlags.NonPublic)
                .GetValue(null);
            var handler = events[key];
            return handler == null ? 0 : handler.GetInvocationList().Count(d => ReferenceEquals(d.Target, target));
        }

        [Fact]
        public void AWorkspaceGivenANewModel_LetsGoOfTheOldOnesViewSubscriptions()
        {
            OnSta(() =>
            {
                var first = new MainViewModel();
                var second = new MainViewModel();
                var workspace = new CadWorkspace { DataContext = first };

                Assert.True(HandlersOf(first, typeof(ObservableObject), "PropertyChanged", workspace) > 0);
                Assert.True(HandlersOf(first, typeof(MainViewModel), "TilesChanged", workspace) > 0);
                workspace.DataContext = second;

                Assert.Equal(0, HandlersOf(first, typeof(ObservableObject), "PropertyChanged", workspace));
                Assert.Equal(0, HandlersOf(first, typeof(MainViewModel), "TilesChanged", workspace));
                Assert.True(HandlersOf(second, typeof(ObservableObject), "PropertyChanged", workspace) > 0);
            });
        }

        [Fact]
        public void TheWorkspaceLoadedTwice_SubscribesTheWindowsDeactivatedOnce()
        {
            OnSta(() =>
            {
                var workspace = new CadWorkspace { DataContext = new MainViewModel() };
                var window = new Window { Content = workspace };

                try
                {
                    workspace.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    workspace.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

                    Assert.Equal(1, DeactivatedHandlersOf(window, workspace));
                    workspace.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // ---- L6: Drawing Recovery ----

        [Fact]
        public void DrawingRecoveryShownTwice_KeepsOnePalette_GivenTheNewRows()
        {
            OnSta(() =>
            {
                var shown = new List<DrawingRecoveryWindow>();
                var first = new DrawingRecoveryViewModel(new BackupFileRow[0], _ => { });
                var second = new DrawingRecoveryViewModel(new BackupFileRow[0], _ => { });

                var opened = new List<Window>();

                try
                {
                    DrawingRecoveryWindow one = DrawingRecoveryWindow.Open(null, first, shown.Add);
                    opened.Add(one);
                    DrawingRecoveryWindow two = DrawingRecoveryWindow.Open(null, second, shown.Add);

                    Assert.Same(one, two);
                    Assert.Single(shown);
                    Assert.Same(second, one.Model);
                    Assert.Same(second, one.DataContext);
                    one.Close();

                    // Closed, the next one is a new palette.
                    DrawingRecoveryWindow three = DrawingRecoveryWindow.Open(null, first, shown.Add);
                    opened.Add(three);
                    Assert.NotSame(one, three);
                    Assert.Equal(2, shown.Count);
                }
                finally
                {
                    foreach (Window window in opened)
                    {
                        window.Close();
                    }
                }
            });
        }
    }
}
