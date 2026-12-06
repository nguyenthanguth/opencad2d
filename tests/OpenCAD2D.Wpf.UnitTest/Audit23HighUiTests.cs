using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using OpenCAD2D.Remote;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for the HIGH audit23 findings in Controls and Tools (#1, #2, #7, #8, #9, #10, #11, #14, #23, #24).
    /// Every test runs without showing any OS window or dialog and without touching %AppData%\OpenCAD2D.
    /// </summary>
    public sealed class Audit23HighUiTests
    {
        private static void OnSta(Action action, int timeoutMs = 30000)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            })
            {
                IsBackground = true,
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(timeoutMs), "STA test thread timed out (possible UI hang or deadlock).");

            if (failure != null)
            {
                throw new Xunit.Sdk.XunitException(failure.ToString());
            }
        }

        private static void PumpDispatcher()
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new DispatcherOperationCallback(_ =>
                {
                    frame.Continue = false;
                    return null;
                }),
                null
            );
            Dispatcher.PushFrame(frame);
        }

        private static IEnumerable<T> Descendants<T>(DependencyObject parent)
            where T : DependencyObject
        {
            if (parent == null)
            {
                yield break;
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T deeper in Descendants<T>(child))
                {
                    yield return deeper;
                }
            }
        }

        // ---- #1: Double-click on INSERT with attributes starts EATTEDIT even when ObjectDoubleClicked is subscribed ----

        [Fact]
        public void Audit23_01_DoubleClickOnAttributedInsert_StartsEattedit_WhenObjectDoubleClickedIsSubscribed()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var db = new DxfDatabase("AC1027");
                    var block = new DxfBlockTableRecord { Name = "TAG" };
                    db.BlockTable.Add(block);
                    block.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10));

                    var insert = new DxfBlockReference(new GeoPoint3(50, 50, 0), block);
                    insert.AttributeCollection.AppendAttribute(
                        new DxfAttributeReference(new GeoPoint3(50, 50, 0), "A1", "ID", null) { Height = 2.5 }
                    );
                    db.ModelSpace.AppendEntity(insert);
                    db.Extmin = new GeoPoint3(0, 0, 0);
                    db.Extmax = new GeoPoint3(100, 100, 0);
                    string file = folder.Write("att.dxf", db);

                    var model = new MainViewModel();
                    model.Open(file);
                    bool eatteditRequested = false;
                    model.Session.UiRequested += (s, e) =>
                    {
                        if (string.Equals(e.Name, "EATTEDIT", StringComparison.OrdinalIgnoreCase))
                        {
                            eatteditRequested = true;
                        }
                    };

                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                    };
                    // Mirror CadWorkspace.xaml.cs:173.
                    canvas.ObjectDoubleClicked += (s, e) => model.EditTextAt(e.Handle);
                    canvas.Measure(new Size(800, 600));
                    canvas.Arrange(new Rect(0, 0, 800, 600));
                    canvas.RenderNow();

                    canvas.View.DrawingToPixel(50, 50, out double px, out double py);
                    var at = new Point(px / canvas.PixelScale, py / canvas.PixelScale);
                    CanvasViewportDoubleClickTests.DoubleClick(canvas, at);
                    PumpDispatcher();

                    canvas.Dispose();
                    Assert.True(eatteditRequested, "Double-clicking an INSERT with attributes must start EATTEDIT.");
                }
            });
        }

        // ---- #2: DrawGrid and AdaptiveStep never hang on huge coordinates or ultra-fine adaptive spacing ----

        [Fact]
        public void Audit23_02_GridStep_ReturnsZero_WhenAdaptiveSpacingRemainsTooDenseAfterSixtySteps()
        {
            double step = CadCanvas.GridStep(1.0, 1E-35, 6.0);

            Assert.Equal(0.0, step);
        }

        [Fact]
        public void Audit23_02_DrawGrid_DoesNotHang_WhenWorldCoordinatesExceedLongRange()
        {
            OnSta(
                () =>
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
                        canvas.Measure(new Size(400, 300));
                        canvas.Arrange(new Rect(0, 0, 400, 300));
                        canvas.ShowGrid = true;
                        canvas.GridSpacing = 10.0;
                        canvas.GridSpacingY = 10.0;
                        model.View.ZoomAt(200, 150, 1.0 / model.View.PixelsPerUnit);
                        model.View.Pan(-1E20, 0.0);
                        canvas.RenderNow();
                        canvas.Dispose();
                    }
                },
                timeoutMs: 30000
            );
        }

        // ---- #7: SheetSetImportLayoutsWindow disables CheckBox for refused layouts ----

        [Fact]
        public void Audit23_07_SheetSetImportLayoutsWindow_DisablesCheckBoxForRefusedLayout()
        {
            OnSta(() =>
            {
                using (var kit = new SheetSetDialogKit())
                {
                    CadSheetSetFile file = kit.Make();
                    string drawing = kit.Drawing(
                        Path.Combine(kit.Folder, "drawings"),
                        "S-201.dwg",
                        "Slab plan",
                        "Old#issue"
                    );
                    var vm = new SheetSetImportLayoutsViewModel(file, kit.Subset("Structural"))
                    {
                        BrowseFile = (t, f, n) => drawing,
                    };
                    vm.BrowseDrawing();

                    var window = new SheetSetImportLayoutsWindow(vm);
                    window.Body.Measure(new Size(640, 480));
                    window.Body.Arrange(new Rect(0, 0, 640, 480));
                    window.Body.UpdateLayout();

                    List<CheckBox> boxes = Descendants<CheckBox>(window.Body)
                        .Where(b => b.DataContext is SheetSetImportRow)
                        .ToList();
                    Assert.Equal(2, boxes.Count);

                    CheckBox validBox = boxes.Single(b => !((SheetSetImportRow)b.DataContext).IsRefused);
                    CheckBox refusedBox = boxes.Single(b => ((SheetSetImportRow)b.DataContext).IsRefused);

                    Assert.True(validBox.IsEnabled);
                    Assert.False(refusedBox.IsEnabled);
                }
            });
        }

        // ---- #8: Closing QuickPropertiesWindow (Alt+F4) clears cached reference so next selection opens a fresh panel ----

        [Fact]
        public void Audit23_08_CadWorkspace_ReopensQuickPropertiesAfterClose_WithoutThrowing()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var db = CadTemplate.CreateMetric();
                var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
                db.ModelSpace.AppendEntity(line);
                var doc = CadDocument.From(db, "qp.dxf");
                model.OpenDocument(doc, "qp.dxf");
                model.QuickPropertiesMode = 1;

                var workspace = new CadWorkspace { DataContext = model };
                var owner = new Window
                {
                    Content = workspace,
                    Width = 400,
                    Height = 300,
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Opacity = 0,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    Left = NoWindowsGuard.OffScreen,
                    Top = 0,
                };

                try
                {
                    owner.Show();

                    // First selection opens the Quick Properties panel.
                    model.Document.Selection.Set(new[] { line.Handle });
                    QuickPropertiesWindow first = owner.OwnedWindows.OfType<QuickPropertiesWindow>().Single();
                    Assert.True(first.IsVisible);

                    // Simulate user closing the panel via Alt+F4.
                    first.Close();
                    Assert.Empty(owner.OwnedWindows.OfType<QuickPropertiesWindow>());

                    // Selecting again must create and show a new QuickPropertiesWindow rather than calling Show() on the closed one.
                    model.Document.Selection.Clear();
                    model.Document.Selection.Set(new[] { line.Handle });
                    QuickPropertiesWindow second = owner.OwnedWindows.OfType<QuickPropertiesWindow>().Single();
                    Assert.NotSame(first, second);
                    Assert.True(second.IsVisible);
                }
                finally
                {
                    owner.Close();
                }
            });
        }

        // ---- #9: CadFolderTool HandleControl("ended") never deadlocks when UI thread waits on background thread ----

        [Fact]
        public void Audit23_09_CadFolderTool_HandleControlEnded_DoesNotDeadlockWhenUiThreadWaits()
        {
            using (var folder = new TestFolder())
            {
                var app = new ToolTestApp();
                using (
                    var host = new CadToolHost(app, app, folder.FullPath, Guid.NewGuid().ToString("N").Substring(0, 8))
                )
                {
                    CadFolderTool tool = host.Add(folder.FullPath, "python.exe", new[] { "DUMMY" }, null);
                    tool.Unload();

                    bool finished = false;
                    app.OnApp(() =>
                    {
                        using (var done = new ManualResetEventSlim(false))
                        {
                            var bg = new Thread(() =>
                            {
                                tool.HandleControl("{\"op\":\"ended\",\"run\":1}");
                                done.Set();
                            })
                            {
                                IsBackground = true,
                            };
                            bg.Start();
                            finished = done.Wait(TimeSpan.FromSeconds(15));
                        }
                    });

                    Assert.True(finished, "HandleControl('ended') deadlocked waiting for the UI dispatcher.");
                }
            }
        }

        // ---- #10: PYRUN script cleans up tool from host when preparation fails or is cancelled ----

        [Fact]
        public void Audit23_10_PyRunScript_UnloadsFromHost_WhenPreparationFails()
        {
            using (var folder = new TestFolder())
            {
                string script = Path.Combine(folder.FullPath, "run.py");
                File.WriteAllText(script, "print('hi')\n");
                var app = new ToolTestApp();
                CadDocument document = app.Add(CadDocument.From(CadTemplate.CreateMetric(), "test.dxf"));
                CadCommandSession session = app.SessionOf(document);

                using (
                    var host = new CadToolHost(app, app, folder.FullPath, Guid.NewGuid().ToString("N").Substring(0, 8))
                )
                {
                    CadFolderTool tool = host.AddScript(script, (run, stop) =>
                        PythonEnvironment.Failed(folder.FullPath, "broken python")
                    );
                    app.OnApp(() => host.AddCommandsTo(session.Registry));
                    Assert.Contains(tool, host.Tools);

                    Assert.True(app.OnApp(() => session.Start("PYRUN")));
                    var deadline = DateTime.UtcNow.AddSeconds(5);

                    while (app.OnApp(() => session.IsRunning) && DateTime.UtcNow < deadline)
                    {
                        Thread.Sleep(15);
                    }

                    Assert.False(app.OnApp(() => session.IsRunning));
                    Assert.DoesNotContain(tool, host.Tools);
                }
            }
        }

        [Fact]
        public void Audit23_10_PyRunScript_UnloadsFromHost_WhenCancelledDuringPreparation()
        {
            using (var folder = new TestFolder())
            {
                string script = Path.Combine(folder.FullPath, "run.py");
                File.WriteAllText(script, "print('hi')\n");
                var app = new ToolTestApp();
                CadDocument document = app.Add(CadDocument.From(CadTemplate.CreateMetric(), "test.dxf"));
                CadCommandSession session = app.SessionOf(document);

                using (var entered = new ManualResetEventSlim(false))
                using (var release = new ManualResetEventSlim(false))
                using (
                    var host = new CadToolHost(app, app, folder.FullPath, Guid.NewGuid().ToString("N").Substring(0, 8))
                )
                {
                    CadFolderTool tool = host.AddScript(script, (run, stop) =>
                    {
                        entered.Set();
                        release.Wait(TimeSpan.FromSeconds(5));
                        return PythonEnvironment.Failed(folder.FullPath, "after cancel");
                    });
                    app.OnApp(() => host.AddCommandsTo(session.Registry));

                    Assert.True(app.OnApp(() => session.Start("PYRUN")));
                    Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));

                    app.OnApp(() => session.Escape());
                    release.Set();

                    var deadline = DateTime.UtcNow.AddSeconds(5);
                    while (host.Tools.Contains(tool) && DateTime.UtcNow < deadline)
                    {
                        Thread.Sleep(15);
                    }

                    Assert.DoesNotContain(tool, host.Tools);
                }
            }
        }

        // ---- #11: Typed snap flushes an entry that hover already queued ----

        [Fact]
        public void Audit23_11_TypedSnap_FlushesQueuedHoverEntry_AndReturnsPointImmediately()
        {
            using (var kit = new PluginWindowKit())
            {
                var link = new FakeToolLink();
                MainViewModel model = kit.Opened(out _, out _, out _);
                CadPluginSnapEntry entry = FakeToolLink.Entry();
                CadCustomSnap customSnap = link.SnapOf(entry);
                kit.LoadHook(model, host => host.AddObjectSnap(customSnap));
                model.SnapModes = CadSnapModes.None;
                model.Session.SnapAperture = 20.0;

                // Hover over the circle: queues entry in State.Queued, does NOT run posted Flush yet.
                var nearTop = new GeoPoint2(2004, 1597);
                CadSnapResult hover = CadPicking.Snap(
                    model.Document,
                    model.Document.ModelSpace,
                    model.Snap,
                    nearTop,
                    20.0,
                    null
                );
                Assert.Equal(CadSnapKind.None, hover.Kind);
                Assert.Empty(link.Sent);

                // Reply asynchronously as soon as the snap question is sent.
                link.OnSend = line =>
                    Task.Run(() =>
                    {
                        link.Reply(
                            ((JsonObject)RemoteJson.Parse(line)).GetLong("id"),
                            new object[] { new[] { new[] { 2000.0, 1600.0 } } }
                        );
                    });

                model.Execute("LINE");
                model.Execute("CTOP");
                model.Execute("2004,1597");

                Assert.Single(link.Sent);
                Assert.Equal(2000.0, model.Session.LastPoint.X, 6);
                Assert.Equal(1600.0, model.Session.LastPoint.Y, 6);
            }
        }

        // ---- #14: TablePreviewLayout handles zero/negative TextHeight and negative row height without crashing ----

        [Fact]
        public void Audit23_14_TablePreviewLayout_DoesNotThrow_WhenTextHeightIsZeroOrRowHeightNegative()
        {
            OnSta(() =>
            {
                var style = new DxfTableStyle();
                CadTableStyleSettings settings = CadTableStyleSettings.Of(style);
                settings.Cell(DxfRowType.TitleRow).TextHeight = 0.0;
                settings.Cell(DxfRowType.HeaderRow).TextHeight = 0.0;
                settings.Cell(DxfRowType.DataRow).TextHeight = 0.0;
                settings.VerticalMargin = -5.0;
                TablePreviewLayout layout = TablePreviewLayout.Of(settings, null);

                Assert.NotEmpty(layout.Rows);
                double width = layout.WordWidth(DxfRowType.DataRow);
                Assert.True(width >= 0.0);
                Rect wordBox = layout.WordBox(layout.Rows[0], 0);
                Assert.True(wordBox.Width >= 0.0);
                Assert.True(wordBox.Height >= 0.0);
            });
        }

        // ---- #23: Dialogs flush focused LostFocus TextBox bindings before accepting ----

        [Fact]
        public void Audit23_23_ImageAdjustWindow_FlushesFocusedTextBoxOnOk()
        {
            OnSta(() =>
            {
                var request = new CadImageAdjustRequest(1, 50, 50, 0, null);
                var vm = new ImageAdjustViewModel(request);
                var window = new ImageAdjustWindow(vm);
                window.Body.Measure(new Size(420, 280));
                window.Body.Arrange(new Rect(0, 0, 420, 280));

                TextBox brightnessBox = Descendants<TextBox>(window.Body).First();
                window.Body.UpdateLayout();
                FocusManager.SetFocusedElement(window, brightnessBox);
                Assert.Same(brightnessBox, FocusManager.GetFocusedElement(window));
                var binding = brightnessBox.GetBindingExpression(TextBox.TextProperty);
                Assert.NotNull(binding);
                brightnessBox.Text = "80";

                MethodInfo onOk = typeof(ImageAdjustWindow).GetMethod(
                    "OnOk",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                try
                {
                    onOk.Invoke(window, new object[] { window, new RoutedEventArgs() });
                }
                catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException)
                {
                    // Setting DialogResult on an unshown Window throws InvalidOperationException; binding flush runs before it.
                }

                Assert.Equal(80, vm.Brightness);
            });
        }

        // ---- #24: SheetSetPublishProgressWindow WaitOnDispatcher pumps UI and swallows fault without crashing Closing ----

        [Fact]
        public void Audit23_24_SheetSetPublishProgressWindow_WaitOnDispatcher_PumpsMessagesAndDoesNotThrowOnFault()
        {
            OnSta(
                () =>
                {
                    Dispatcher ui = Dispatcher.CurrentDispatcher;
                    bool pumped = false;
                    Task worker = Task.Run(() =>
                    {
                        ui.Invoke(() => pumped = true);
                        throw new InvalidOperationException("simulated publish failure");
                    });

                    SheetSetPublishProgressWindow.WaitOnDispatcher(worker, ui);

                    Assert.True(pumped, "Dispatcher must keep pumping messages while waiting for publish task.");
                    Assert.True(worker.IsFaulted);
                },
                timeoutMs: 30000
            );
        }

        [Fact]
        public void Audit23_24_SheetSetPublishProgressWindow_WaitForPublish_ClosesWindowWhenPublishEndsDuringWait()
        {
            OnSta(
                () =>
                {
                    // Reproduce the real host-wait race across 40 rounds on an unshown SheetSetPublishProgressWindow:
                    // the Loaded continuation posts FinishPublish() while WaitForPublish() is pumping its nested frame.
                    for (int round = 0; round < 40; round++)
                    {
                        var model = new SheetSetPublishProgressViewModel("Sheets", "out.pdf");
                        var window = new SheetSetPublishProgressWindow(model);
                        bool closed = false;
                        window.Closed += (s, e) => closed = true;

                        Task run = Task.Run(() => Thread.Sleep(15));
                        run.ContinueWith(
                            _ => window.Dispatcher.BeginInvoke(new Action(window.FinishPublish)),
                            TaskScheduler.Default
                        );

                        window.WaitForPublish(run);

                        Assert.True(
                            closed,
                            "SheetSetPublishProgressWindow stayed open after host wait on round " + (round + 1) + "."
                        );
                    }
                },
                timeoutMs: 30000
            );
        }
    }
}
