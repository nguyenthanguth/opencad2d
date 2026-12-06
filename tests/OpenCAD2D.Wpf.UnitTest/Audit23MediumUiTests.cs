using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Printing;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Microsoft.Win32;
using OpenCAD2D.Plugins;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for MEDIUM audit23 findings in Controls, Rendering, and Tools (#27–#39).
    /// Every test runs without showing any OS window or dialog and without touching %AppData%\OpenCAD2D.
    /// </summary>
    public sealed class Audit23MediumUiTests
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
            Assert.True(thread.Join(timeoutMs), "STA test thread timed out.");

            if (failure != null)
            {
                throw new Xunit.Sdk.XunitException(failure.ToString());
            }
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

        // ---- #27: WindowsPlotPrinter computes asymmetric margins in the ticket's orientation frame for portrait and landscape sheets ----

        [Fact]
        public void Audit23_27_WindowsPlotPrinter_ComputesAsymmetricPortraitAndLandscapeMarginsInTicketFrame()
        {
            const double unitsPerMm = 96.0 / 25.4;

            // Asymmetric margins (left 5.0, top 4.26, right 5.1, bottom 4.2 mm) distinguish every axis on a portrait sheet.
            CadPaper portrait = WindowsPlotPrinter.BuildPaper(
                "ISO A4",
                210.0,
                297.0,
                originWidthUnits: 5.0 * unitsPerMm,
                originHeightUnits: 4.26 * unitsPerMm,
                extentWidthUnits: (210.0 - 5.0 - 5.1) * unitsPerMm,
                extentHeightUnits: (297.0 - 4.26 - 4.2) * unitsPerMm
            );

            Assert.NotNull(portrait);
            Assert.Equal(5.0, portrait.MarginLeft, 3);
            Assert.Equal(5.1, portrait.MarginRight, 3);
            Assert.Equal(4.26, portrait.MarginTop, 3);
            Assert.Equal(4.2, portrait.MarginBottom, 3);

            // Asymmetric driver-like Landscape measurements (297 x 210 mm wide frame, e.g. OneNote Desktop):
            // drivers report PageImageableArea in the ticket's orientation (width x height), not rotated.
            CadPaper landscape = WindowsPlotPrinter.BuildPaper(
                "ISO A4 Wide",
                297.0,
                210.0,
                originWidthUnits: 5.0 * unitsPerMm,
                originHeightUnits: 4.26 * unitsPerMm,
                extentWidthUnits: (297.0 - 5.0 - 5.1) * unitsPerMm,
                extentHeightUnits: (210.0 - 4.26 - 4.2) * unitsPerMm
            );

            Assert.NotNull(landscape);
            Assert.Equal(5.0, landscape.MarginLeft, 3);
            Assert.Equal(5.1, landscape.MarginRight, 3);
            Assert.Equal(4.26, landscape.MarginTop, 3);
            Assert.Equal(4.2, landscape.MarginBottom, 3);
        }

        [Fact]
        public void Audit23_27_WindowsPlotPrinter_PaperTicket_FollowsSheetOrientation()
        {
            var size = new PageMediaSize(1122.5, 793.7);

            PrintTicket landscape = WindowsPlotPrinter.PaperTicket(size, 297.0, 210.0);
            Assert.Equal(PageOrientation.Landscape, landscape.PageOrientation);
            Assert.Equal(size.Width, landscape.PageMediaSize.Width);
            Assert.Equal(size.Height, landscape.PageMediaSize.Height);

            PrintTicket portrait = WindowsPlotPrinter.PaperTicket(size, 210.0, 297.0);
            Assert.Equal(PageOrientation.Portrait, portrait.PageOrientation);
            Assert.Equal(size.Width, portrait.PageMediaSize.Width);
            Assert.Equal(size.Height, portrait.PageMediaSize.Height);

            PrintTicket square = WindowsPlotPrinter.PaperTicket(size, 210.0, 210.0);
            Assert.Equal(PageOrientation.Portrait, square.PageOrientation);
        }

        // ---- #28: PythonToolFolder preserves drive roots and handles invalid path characters safely ----

        [Fact]
        public void Audit23_28_PythonToolFolder_PreservesDriveRoot_AndHandlesInvalidPathChars()
        {
            string root = Path.GetPathRoot(Path.GetTempPath());
            Assert.Equal(root, PythonToolFolder.NormalizeFolder(root));
            Assert.False(PythonToolFolder.IsLoneFile("bad|name.py"));
            Assert.Contains("bad|name.py", PythonToolFolder.LoneFileLine("bad|name.py"));
        }

        // ---- #29: PythonToolFiles raises PluginHostsChanged on failed reload, handles unreadable folders, skips Ask when ended ----

        [Fact]
        public void Audit23_29a_PythonToolFiles_FailedReloadAfterDrop_StillRaisesPluginHostsChanged()
        {
            using (var folder = new TestFolder())
            {
                string toolDir = Path.Combine(folder.FullPath, "MyTool");
                Directory.CreateDirectory(toolDir);
                File.WriteAllText(Path.Combine(toolDir, "requirements.txt"), string.Empty);
                File.WriteAllText(Path.Combine(toolDir, "__init__.py"), string.Empty);
                File.WriteAllText(
                    Path.Combine(toolDir, CadPluginManifest.FileName),
                    "{\"name\":\"MyTool\",\"commands\":[{\"name\":\"MYPYCMD\"}],\"ribbon\":[{\"id\":\"demo\",\"title\":\"Demo\",\"panels\":[{\"title\":\"P\",\"buttons\":[{\"text\":\"Run\",\"command\":\"MYPYCMD\"}]}]}]}"
                );

                var app = new ToolTestApp();
                CadDocument doc = app.Add(CadDocument.From(CadTemplate.CreateMetric(), "t.dxf"));
                CadCommandSession session = app.SessionOf(doc);
                int loadCheckCalls = 0;
                string envsPath = Path.Combine(folder.FullPath, "envs");
                var envs = new PythonEnvironments(envsPath, envsPath, envsPath, envsPath);

                using (
                    var files = new PythonToolFiles(
                        () => new CadToolHost(app, app, folder.FullPath, Guid.NewGuid().ToString("N").Substring(0, 8)),
                        envs,
                        () => string.Empty,
                        initPath =>
                        {
                            loadCheckCalls++;

                            // On reload, remove the folder after loadCheck so Host.Add fails after Drop removed the old host.
                            if (loadCheckCalls == 2)
                            {
                                Directory.Delete(toolDir, true);
                            }

                            return null;
                        },
                        a => a(),
                        new CadPluginSettingStore(() => new GlobalSettings()),
                        () => Array.Empty<string>()
                    )
                )
                {
                    files.AddCommandsTo(session.Registry);
                    Assert.True(app.OnApp(() => files.Load(session, toolDir)));
                    Assert.Single(files.PluginHosts);
                    Assert.False(files.PluginHosts[0].IsEmpty);

                    int changed = 0;
                    files.PluginHostsChanged += (s, e) => changed++;

                    bool reloaded = app.OnApp(() => files.Load(session, toolDir));

                    Assert.False(reloaded);
                    Assert.Equal(1, changed);
                }
            }
        }

        [Fact]
        public void Audit23_29b_PythonToolFiles_Ask_DoesNotShowDialog_WhenRunAlreadyEnded()
        {
            using (var folder = new TestFolder())
            {
                var app = new ToolTestApp();
                CadDocument doc = app.Add(CadDocument.From(CadTemplate.CreateMetric(), "t.dxf"));
                CadCommandSession session = app.SessionOf(doc);
                string envsPath = Path.Combine(folder.FullPath, "envs");
                var envs = new PythonEnvironments(envsPath, envsPath, envsPath, envsPath);

                using (
                    var files = new PythonToolFiles(
                        () => new CadToolHost(app, app, folder.FullPath, Guid.NewGuid().ToString("N").Substring(0, 8)),
                        envs,
                        () => string.Empty,
                        _ => null,
                        a => a(),
                        new CadPluginSettingStore(() => new GlobalSettings()),
                        () => Array.Empty<string>()
                    )
                )
                {
                    bool dialogShown = false;
                    files.AskQuestion = q =>
                    {
                        dialogShown = true;
                        return true;
                    };

                    // Create a real cancelled run via CadToolHost and hand it to _asking/_askingFolder.
                    string script = Path.Combine(folder.FullPath, "ask.py");
                    File.WriteAllText(script, "print('x')\n");
                    CadRemoteToolRun captured = null;
                    using (var gotRun = new ManualResetEventSlim(false))
                    using (var release = new ManualResetEventSlim(false))
                    {
                        var host = new CadToolHost(
                            app,
                            app,
                            folder.FullPath,
                            Guid.NewGuid().ToString("N").Substring(0, 8)
                        );
                        typeof(PythonToolFiles)
                            .GetField("_host", BindingFlags.Instance | BindingFlags.NonPublic)
                            .SetValue(files, host);
                        CadFolderTool tool = host.AddScript(script, (run, swap) =>
                        {
                            captured = run;
                            gotRun.Set();
                            release.Wait(TimeSpan.FromSeconds(10));
                            return PythonEnvironment.Failed(folder.FullPath, "cancelled");
                        });
                        app.OnApp(() => host.AddCommandsTo(session.Registry));
                        Assert.True(app.OnApp(() => session.Start("PYRUN")));
                        Assert.True(gotRun.Wait(TimeSpan.FromSeconds(10)));
                        app.OnApp(() => session.Escape());
                        Assert.True(captured.IsEnded);

                        typeof(PythonToolFiles)
                            .GetField("_asking", BindingFlags.Instance | BindingFlags.NonPublic)
                            .SetValue(files, captured);
                        typeof(PythonToolFiles)
                            .GetField("_askingFolder", BindingFlags.Instance | BindingFlags.NonPublic)
                            .SetValue(files, folder.FullPath);

                        bool approved = envs.Confirm("Demo", Array.Empty<PythonPackage>());
                        release.Set();

                        // The worker unloads the tool and removes it from the host on the app's thread; the host is
                        // disposed with the files below, so wait for that first (in the app both run on one thread).
                        Assert.True(
                            SpinWait.SpinUntil(
                                () => app.OnApp(() => !host.Tools.Contains(tool)),
                                TimeSpan.FromSeconds(30)
                            )
                        );
                        Assert.False(approved);
                        Assert.False(dialogShown);
                    }
                }
            }
        }

        [Fact]
        public void Audit23_29c_PythonToolFiles_ToolsToLoad_SkipsUnreadableFolder()
        {
            using (var folder = new TestFolder())
            {
                string locked = Path.Combine(folder.FullPath, "locked");
                string goodParent = Path.Combine(folder.FullPath, "good");
                string goodTool = Path.Combine(goodParent, "DemoTool");
                Directory.CreateDirectory(locked);
                Directory.CreateDirectory(goodTool);
                File.WriteAllText(Path.Combine(goodTool, "requirements.txt"), string.Empty);

                SecurityIdentifier me = WindowsIdentity.GetCurrent().User;
                var deny = new FileSystemAccessRule(
                    me,
                    FileSystemRights.ListDirectory,
                    InheritanceFlags.None,
                    PropagationFlags.None,
                    AccessControlType.Deny
                );
                DirectorySecurity security = Directory.GetAccessControl(locked);
                security.AddAccessRule(deny);
                Directory.SetAccessControl(locked, security);

                try
                {
                    IReadOnlyList<string> found = PythonToolFiles.ToolsToLoad(
                        new[] { locked, goodParent },
                        Array.Empty<string>()
                    );
                    Assert.Equal(new[] { goodTool }, found);
                }
                finally
                {
                    security.RemoveAccessRule(deny);
                    Directory.SetAccessControl(locked, security);
                }
            }
        }

        // ---- #30: PluginPanelsControl clears IsDropDownOpen / IsPinned on container recycle ----

        [Fact]
        public void Audit23_30_PluginPanelsControl_ClearContainer_ClosesPinnedRibbonPanel()
        {
            OnSta(() =>
            {
                var control = new PluginPanelsControl();
                var panel = new RibbonPanel { IsPinned = true, IsDropDownOpen = true };
                MethodInfo clear = typeof(PluginPanelsControl).GetMethod(
                    "ClearContainerForItemOverride",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );

                clear.Invoke(control, new object[] { panel, new object() });

                Assert.False(panel.IsDropDownOpen);
                Assert.False(panel.IsPinned);
            });
        }

        // ---- #31: StylePreviewView double-click calls Fit() on MouseLeftButtonDown ----

        [Fact]
        public void Audit23_31_StylePreviewView_DoubleClickOnMouseDown_FitsPreview()
        {
            OnSta(() =>
            {
                var doc = CadDocument.From(CadTemplate.CreateMetric(), "dim.dxf");
                var editor = new DimStyleEditViewModel(doc, DimStyleEditMode.Modify, "Standard");
                editor.Tab = "Lines";
                var view = new StylePreviewView { Model = editor.PreviewModel, DpiOverride = 1.0 };
                view.Measure(new Size(320, 220));
                view.Arrange(new Rect(0, 0, 320, 220));
                view.Redraw();
                view.ZoomAtDip(new Point(160, 110), 4.0);

                FieldInfo zoomedField = typeof(StylePreviewView).GetField(
                    "_zoomed",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                Assert.True((bool)zoomedField.GetValue(view));

                var down = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                {
                    RoutedEvent = UIElement.MouseLeftButtonDownEvent,
                };
                typeof(MouseButtonEventArgs)
                    .GetProperty("ClickCount", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .SetValue(down, 2);
                typeof(StylePreviewView)
                    .GetMethod("OnMouseLeftButtonDown", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(view, new object[] { down });

                Assert.False((bool)zoomedField.GetValue(view));
            });
        }

        // ---- #32: MTextRuler dragging a tab stop past another tab stop preserves the passed tab stop ----

        [Fact]
        public void Audit23_32_MTextRuler_DraggingTabStopPastAnother_PreservesOtherTabStop()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var db = new DxfDatabase("AC1027");
                var mtext = new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 2.5,
                    Width = 100.0,
                    Contents = "Hello",
                };
                db.ModelSpace.AppendEntity(mtext);
                var doc = CadDocument.From(db, "mtext.dxf");
                model.OpenDocument(doc, "mtext.dxf");
                Assert.True(model.EditTextAt(mtext.Handle));

                TextEditorViewModel editorVm = model.TextEditor;
                CadMTextEditor editor = editorVm.Editor;
                editor.SetFormat(f =>
                    f.WithTabStops(new[] { new CadMTextTabStop(10.0, 'l'), new CadMTextTabStop(20.0, 'l') })
                );

                var ruler = new MTextRuler(editorVm)
                {
                    Zero = 0.0,
                    FrameLeft = 0.0,
                    RulerTop = 0.0,
                    BoxTop = 28.0,
                    Scale = 6.0,
                };

                // Press on tab at 10.0 (x = 60 DIP), drag across 20.0 (x = 120 DIP) to 30.0 (x = 180 DIP).
                Assert.True(ruler.Press(new Point(60.0, 12.0), 10.0));
                Assert.Equal(MTextRulerPart.Tab, ruler.Dragging);
                ruler.Move(new Point(120.0, 12.0));
                ruler.Move(new Point(180.0, 12.0));
                ruler.Release();

                double[] positions = editor.CurrentFormat.TabStops.Select(s => s.Position).OrderBy(p => p).ToArray();
                Assert.Equal(2, positions.Length);
                Assert.Equal(20.0, positions[0], 3);
                Assert.Equal(30.0, positions[1], 3);
            });
        }

        // ---- #33: CadCanvas Unloaded/Dispose detaches handlers and does not re-queue CompositionTarget.Rendering ----

        [Fact]
        public void Audit23_33_CadCanvas_AfterDispose_DoesNotQueueRenderOrCrashOnRenderNow()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel();
                    model.Open(folder.Write("room.dxf", TestFiles.Room(out string handle, out _)));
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
                    canvas.RenderNow();
                    // After Unloaded, selection changes must not re-queue CompositionTarget.Rendering.
                    canvas.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                    model.Document.Selection.Set(new[] { handle });
                    FieldInfo queued = typeof(CadCanvas).GetField(
                        "_renderQueued",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    Assert.False((bool)queued.GetValue(canvas));

                    // After Dispose, RenderNow and selection changes must safely no-op without touching disposed _renderer.
                    canvas.Dispose();
                    model.Document.Selection.Clear();
                    canvas.RenderNow();
                    Assert.False((bool)queued.GetValue(canvas));
                }
            });
        }

        // ---- #34: CadMTextEditBox.DrawText handles TrueType DisplayText2 with invalid path characters in FontName ----

        [Fact]
        public void Audit23_34_CadMTextEditBox_DrawText_HandlesInvalidFontNameCharactersWithoutThrowing()
        {
            OnSta(() =>
            {
                var box = new CadMTextEditBox { PixelsPerUnit = 4.0 };
                var text = new DisplayText2(
                    "Hello",
                    0.0,
                    0.0,
                    5.0,
                    0.0,
                    1.0,
                    0,
                    0,
                    new DisplayStyle(0xFFFFFF, 0.0, null),
                    "1",
                    "0",
                    "Arial|Bold.ttf",
                    0.0
                );
                Assert.Null(text.Strokes);
                Assert.Contains("|", text.FontName);

                MethodInfo drawText = typeof(CadMTextEditBox).GetMethod(
                    "DrawText",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                Assert.NotNull(drawText);

                var visual = new DrawingVisual();
                using (DrawingContext dc = visual.RenderOpen())
                {
                    drawText.Invoke(box, new object[] { dc, text });
                }
            });
        }

        // ---- #35: PlotPreviewCanvas and CadMTextEditBox cancel drag on OnLostMouseCapture ----

        [Fact]
        public void Audit23_35_PlotPreviewCanvas_ClearsDragStateOnLostMouseCapture()
        {
            OnSta(() =>
            {
                var canvas = new PlotPreviewCanvas();
                FieldInfo fromField = typeof(PlotPreviewCanvas).GetField(
                    "_from",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                fromField.SetValue(canvas, (Point?)new Point(10, 10));

                MethodInfo lost = typeof(PlotPreviewCanvas).GetMethod(
                    "OnLostMouseCapture",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                lost.Invoke(canvas, new object[] { new MouseEventArgs(Mouse.PrimaryDevice, 0) });

                Assert.Null(fromField.GetValue(canvas));
            });
        }

        // ---- #36: SheetSetPaletteDialogs.Show handles missing/corrupt .dst on ReloadIfChanged without crashing ----

        [Fact]
        public void Audit23_36_SheetSetPaletteDialogs_Show_HandlesCorruptDstFileWithoutThrowing()
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                var model = new MainViewModel();
                var palette = new SheetSetManagerViewModel(model);
                Assert.True(palette.OpenSet(file.Path));
                SheetSetNodeViewModel root = palette.Root;

                // Corrupt the .dst file on disk (and bump its write time) so ReloadIfChanged throws XmlException.
                File.WriteAllText(file.Path, "<<<corrupt xml>>>");
                File.SetLastWriteTimeUtc(file.Path, DateTime.UtcNow.AddSeconds(5));
                SheetSetDialogWindow.Presenter = _ => false;

                try
                {
                    bool shown = SheetSetPaletteDialogs.Show(
                        palette,
                        new SheetSetDialogEventArgs(SheetSetDialog.Properties, root),
                        null
                    );

                    Assert.False(shown);
                }
                finally
                {
                    SheetSetDialogWindow.Presenter = null;
                }
            }
        }

        // ---- #37: CadGetFileDialog.ApplyInitialPath configures FileDialog safely on invalid and overlong paths ----

        [Fact]
        public void Audit23_37_CadGetFileDialog_ApplyInitialPath_HandlesInvalidAndOverlongPaths()
        {
            var dialog = new SaveFileDialog();

            CadGetFileDialog.ApplyInitialPath(dialog, @"C:\bad|dir\bad|name.dwg", setDirectory: true);

            Assert.Equal(string.Empty, dialog.FileName);
            Assert.Equal(string.Empty, dialog.InitialDirectory);

            string overlong = @"C:\" + new string('a', 300) + @"\file.dwg";
            CadGetFileDialog.ApplyInitialPath(dialog, overlong, setDirectory: true);
            Assert.Equal(string.Empty, dialog.InitialDirectory);
        }

        // ---- #38: SelectLinetypeWindow double-click on right button or with null selection does not close dialog ----

        [Fact]
        public void Audit23_38_SelectLinetypeWindow_DoubleClickWithNoSelection_DoesNotCloseDialog()
        {
            OnSta(() =>
            {
                var doc = CadDocument.From(CadTemplate.CreateMetric(), "lt.dxf");
                var vm = new SelectLinetypeViewModel(doc, null);
                var window = new SelectLinetypeWindow(vm);

                MethodInfo onDouble = typeof(SelectLinetypeWindow).GetMethod(
                    "OnDoubleClick",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                var rightClick = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right)
                {
                    RoutedEvent = Control.MouseDoubleClickEvent,
                };

                // If OnDoubleClick sets DialogResult on an unshown Window, WPF throws InvalidOperationException.
                onDouble.Invoke(window, new object[] { window, rightClick });
            });
        }

        // ---- #39: SheetSetPropertyGrid disables read-only ComboBox cleanly & error TextBox sets Tag="True" ----

        [Fact]
        public void Audit23_39_SheetSetAddPropertyWindow_SetsStringTrueTagWhenHasError()
        {
            OnSta(() =>
            {
                using (var kit = new SheetSetDialogKit())
                {
                    var list = new SheetSetCustomPropertiesViewModel(kit.Make());
                    var vm = new SheetSetAddPropertyViewModel(list);
                    vm.Name = "client";
                    Assert.True(vm.HasError);

                    var window = new SheetSetAddPropertyWindow(vm);
                    window.Body.Measure(new Size(420, 300));
                    window.Body.Arrange(new Rect(0, 0, 420, 300));
                    window.Body.UpdateLayout();

                    TextBox nameBox = Descendants<TextBox>(window.Body).First();
                    Assert.Equal("True", nameBox.Tag);
                }
            });
        }
    }
}
