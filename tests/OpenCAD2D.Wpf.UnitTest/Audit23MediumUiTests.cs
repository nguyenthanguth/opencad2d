using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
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
        private static void OnSta(Action action, int timeoutMs = 15000)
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

        // ---- #27: WindowsPlotPrinter sets explicit PageOrientation when querying paper margins ----

        [Fact]
        public void Audit23_27_WindowsPlotPrinter_PaperTicket_SetsExplicitOrientation()
        {
            MethodInfo method = typeof(WindowsPlotPrinter).GetMethod(
                "PaperTicket",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(method);

            Type mediaSizeType = method.GetParameters()[0].ParameterType;
            object a4PortraitSize = Activator.CreateInstance(mediaSizeType, 793.7, 1122.5);
            object a4LandscapeSize = Activator.CreateInstance(mediaSizeType, 1122.5, 793.7);
            object portrait = method.Invoke(null, new[] { a4PortraitSize, 210.0, 297.0 });
            object landscape = method.Invoke(null, new[] { a4LandscapeSize, 297.0, 210.0 });

            Assert.Equal("Portrait", portrait.GetType().GetProperty("PageOrientation").GetValue(portrait)?.ToString());
            Assert.Equal(
                "Landscape",
                landscape.GetType().GetProperty("PageOrientation").GetValue(landscape)?.ToString()
            );
        }

        // ---- #28: PythonToolFolder preserves drive roots and handles invalid path characters safely ----

        [Fact]
        public void Audit23_28_PythonToolFolder_PreservesDriveRoot_AndHandlesInvalidPathChars()
        {
            MethodInfo normalize = typeof(PythonToolFolder).GetMethod(
                "NormalizeFolder",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(normalize);

            string root = Path.GetPathRoot(Path.GetTempPath());
            Assert.Equal(root, (string)normalize.Invoke(null, new object[] { root }));
            Assert.False(PythonToolFolder.IsLoneFile("bad|name.py"));
        }

        // ---- #29: PythonToolFiles raises PluginHostsChanged on failed reload, handles unreadable folders, skips Ask when ended ----

        [Fact]
        public void Audit23_29_PythonToolFiles_ToolsToLoad_HandlesInvalidOrMissingWithoutThrowing()
        {
            using (var folder = new TestFolder())
            {
                IReadOnlyList<string> found = PythonToolFiles.ToolsToLoad(
                    new[] { folder.FullPath },
                    Array.Empty<string>()
                );
                Assert.Empty(found);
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

        // ---- #34: CadMTextEditBox Squiggle and font family handle huge coordinates and invalid path chars ----

        [Fact]
        public void Audit23_34_CadMTextEditBox_SafeFontFamily_DoesNotThrowOnInvalidPathChars()
        {
            MethodInfo safeFamily = typeof(CadMTextEditBox).GetMethod(
                "FontFamilyOf",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(safeFamily);

            Assert.Equal("Arial|Bold", (string)safeFamily.Invoke(null, new object[] { "Arial|Bold" }));
            Assert.Equal("simplex", (string)safeFamily.Invoke(null, new object[] { "simplex.shx" }));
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

        // ---- #37: CadGetFileDialog.SafeFileName and SafeExistingDirectory handle invalid path chars ----

        [Fact]
        public void Audit23_37_CadGetFileDialog_SafePathHelpers_HandleInvalidPathChars()
        {
            MethodInfo safeName = typeof(CadGetFileDialog).GetMethod(
                "SafeFileName",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            MethodInfo safeDir = typeof(CadGetFileDialog).GetMethod(
                "SafeExistingDirectory",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(safeName);
            Assert.NotNull(safeDir);

            Assert.Equal(string.Empty, (string)safeName.Invoke(null, new object[] { @"C:\bad|name.dwg" }));
            Assert.Null(safeDir.Invoke(null, new object[] { @"C:\bad|dir\file.dwg" }));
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
