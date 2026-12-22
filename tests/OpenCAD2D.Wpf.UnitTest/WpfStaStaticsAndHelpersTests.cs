using System;
using System.Globalization;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.PythonWindowKit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Product statics and test seams across STA threads (audit27, a27wpfa): <see cref="CadMenus"/> and
    /// <see cref="IconKeyConverter"/> keep no cross-thread WPF dictionary and register the pack URI scheme themselves;
    /// <see cref="CadCanvas.KeysHeld"/> isolates modifier-key checks from the live keyboard.
    /// </summary>
    public sealed class WpfStaStaticsAndHelpersTests
    {
        private static void RunInFreshDomain(CrossAppDomainDelegate callback)
        {
            AppDomain domain = AppDomain.CreateDomain(
                "WpfStaStatics-" + Guid.NewGuid().ToString("N"),
                null,
                new AppDomainSetup
                {
                    ApplicationBase = AppDomain.CurrentDomain.BaseDirectory,
                    ConfigurationFile = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile,
                }
            );

            try
            {
                domain.DoCallBack(callback);
            }
            finally
            {
                AppDomain.Unload(domain);
            }
        }

        private static void OnRawSta(Action body)
        {
            ExceptionDispatchInfo failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    body();
                }
                catch (Exception ex)
                {
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            failure?.Throw();
        }

        private static void MakeMenuInFreshDomain() =>
            OnRawSta(() =>
            {
                ContextMenu menu = CadMenus.Make(
                    new[]
                    {
                        new CadMenuItemViewModel("From", () => { }, accessKey: 'F'),
                        CadMenuItemViewModel.Separator(),
                    }
                );
                Assert.NotNull(menu.Style);
                Assert.Equal(2, menu.Items.Count);
            });

        private static void ConvertIconInFreshDomain() =>
            OnRawSta(() =>
            {
                var converter = new IconKeyConverter();
                object icon = converter.Convert("GhIconLine", typeof(Geometry), null, CultureInfo.InvariantCulture);
                Assert.IsAssignableFrom<Geometry>(icon);
            });

        [Fact]
        public void CadMenusMake_WorksOnTwoStaThreadsInTurn()
        {
            CadMenuItemViewModel[] plain = { new CadMenuItemViewModel("Clean Screen", () => { }, isChecked: true) };
            CadMenuItemViewModel[] withSubmenu =
            {
                new CadMenuItemViewModel("From", () => { }, accessKey: 'F'),
                CadMenuItemViewModel.Separator(),
                new CadMenuItemViewModel(
                    "Point Filters",
                    true,
                    new[] { new CadMenuItemViewModel(".X", () => { }) },
                    accessKey: 't'
                ),
            };

            OnWindowThread(() =>
            {
                _ = Application.Current;
                ContextMenu first = CadMenus.Make(plain);
                Assert.NotNull(first.Style);
                Assert.Single(first.Items);
            });

            OnWindowThread(() =>
            {
                ContextMenu second = CadMenus.Make(withSubmenu);
                Assert.NotNull(second.Style);
                Assert.Equal(3, second.Items.Count);
            });
        }

        [Fact]
        public void CadMenusMake_RegistersThePackScheme_BeforeBuildingAFirstMenu() =>
            RunInFreshDomain(MakeMenuInFreshDomain);

        [Fact]
        public void IconKeyConverter_RegistersThePackScheme_BeforeLookingUpAFirstIcon() =>
            RunInFreshDomain(ConvertIconInFreshDomain);

        [Fact]
        public void IconKeyConverter_WorksOnTwoStaThreadsInTurn_AndConcurrently()
        {
            var converter = new IconKeyConverter();

            OnWindowThread(() =>
            {
                object icon = converter.Convert("GhIconLine", typeof(Geometry), null, CultureInfo.InvariantCulture);
                Assert.IsAssignableFrom<Geometry>(icon);
            });

            OnWindowThread(() =>
            {
                object icon = converter.Convert("GhIconCircle", typeof(Geometry), null, CultureInfo.InvariantCulture);
                Assert.IsAssignableFrom<Geometry>(icon);
            });

            // Two STA threads looking up distinct icons at the same time must not race on one deferred BAML dictionary.
            string[] keys = { "GhIconLine", "GhIconCircle", "GhIconArc", "GhIconMove", "GhIconCopy", "GhIconRotate" };
            var ready = new CountdownEvent(2);
            var go = new ManualResetEventSlim(false);
            var failures = new Exception[2];
            var threads = new Thread[2];

            for (int t = 0; t < 2; t++)
            {
                int slot = t;
                threads[slot] = WpfTestSync.NewThread(() =>
                {
                    try
                    {
                        ready.Signal();
                        Assert.True(go.Wait(TimeSpan.FromSeconds(30)));

                        for (int i = 0; i < 40; i++)
                        {
                            string key = keys[(i + slot * 3) % keys.Length];
                            object icon = converter.Convert(key, typeof(Geometry), null, CultureInfo.InvariantCulture);
                            Assert.IsAssignableFrom<Geometry>(icon);
                        }
                    }
                    catch (Exception ex)
                    {
                        failures[slot] = ex;
                    }
                    finally
                    {
                        Dispatcher.CurrentDispatcher.InvokeShutdown();
                    }
                });
                threads[slot].SetApartmentState(ApartmentState.STA);
                threads[slot].Start();
            }

            Assert.True(ready.Wait(TimeSpan.FromSeconds(30)));
            go.Set();

            foreach (Thread thread in threads)
            {
                WpfTestSync.JoinOrFail(thread);
            }

            Assert.Null(failures[0]);
            Assert.Null(failures[1]);
        }

        [Fact]
        public void CadCanvas_KeysHeldSeam_ControlsShiftClickAndShiftRightClick()
        {
            OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out string bottom, out _))));
                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                        KeysHeld = () => ModifierKeys.None,
                    };

                    try
                    {
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(800, 600));
                        canvas.Arrange(new Rect(0, 0, 800, 600));
                        canvas.RenderNow();

                        CanvasMouseTests.Click(canvas, CanvasMouseTests.At(canvas, 1000, 0));
                        Assert.Equal(new[] { bottom }, model.Document.Selection.Handles);

                        // With Shift held through the seam, clicking the selected line removes it from the selection.
                        canvas.KeysHeld = () => ModifierKeys.Shift;
                        CanvasMouseTests.Click(canvas, CanvasMouseTests.At(canvas, 1000, 0));
                        Assert.Empty(model.Document.Selection.Handles);

                        // With Shift held during a point prompt, right-click asks for the object snap menu.
                        bool snapMenuRequested = false;
                        canvas.SnapMenuRequested += (s, e) => snapMenuRequested = true;
                        model.StartCommand("LINE");
                        CanvasMouseTests.Click(canvas, CanvasMouseTests.At(canvas, 1000, 500), MouseButton.Right);
                        Assert.True(snapMenuRequested);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void CadWorkspace_KeysHeldSeam_OverridesShortcutModifiers()
        {
            OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out string bottom, out _))));
                    model.Document.Selection.Set(new[] { bottom });
                    model.Execute("ERASE");
                    Assert.True(model.Document.CanUndo);

                    var workspace = new CadWorkspace { DataContext = model, KeysHeld = () => ModifierKeys.None };
                    workspace.CanvasView.KeysHeld = () => ModifierKeys.None;

                    try
                    {
                        using (HwndSource source = Host(workspace))
                        {
                            // With KeysHeld reporting None, Key.Z is not treated as Ctrl+Z.
                            workspace.RaiseEvent(
                                new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Z)
                                {
                                    RoutedEvent = Keyboard.PreviewKeyDownEvent,
                                }
                            );
                            Assert.Null(model.Document.FindEntity(bottom));

                            // With KeysHeld reporting Control, Key.Z runs Undo.
                            workspace.KeysHeld = () => ModifierKeys.Control;
                            workspace.RaiseEvent(
                                new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Z)
                                {
                                    RoutedEvent = Keyboard.PreviewKeyDownEvent,
                                }
                            );
                            Assert.NotNull(model.Document.FindEntity(bottom));
                        }
                    }
                    finally
                    {
                        workspace.CanvasView.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void CanvasMouseTestsAt_DividesDevicePixelsByCanvasPixelScale()
        {
            OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
                    var workspace = new CadWorkspace { DataContext = model, KeysHeld = () => ModifierKeys.None };

                    try
                    {
                        using (Host(workspace))
                        {
                            CadCanvas canvas = workspace.CanvasView;
                            canvas.RenderNow();
                            canvas.View.DrawingToPixel(1000, 500, out double px, out double py);
                            Point at = CanvasMouseTests.At(canvas, 1000, 500);
                            Assert.Equal(px / canvas.PixelScale, at.X, 9);
                            Assert.Equal(py / canvas.PixelScale, at.Y, 9);

                            // Confirm the shared projection helper divides by non-unit DPI scales (e.g. 150%).
                            Point scaled = GripShapes.ToScreen(canvas.View, new GeoPoint2(1000, 500), 1.5);
                            Assert.Equal(px / 1.5, scaled.X, 9);
                            Assert.Equal(py / 1.5, scaled.Y, 9);
                        }
                    }
                    finally
                    {
                        workspace.CanvasView.Dispose();
                    }
                }
            });
        }
    }
}
