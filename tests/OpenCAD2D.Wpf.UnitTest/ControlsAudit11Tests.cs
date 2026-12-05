using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Dcl;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Window-free regression tests for audit11 findings in <c>src/OpenCAD2D.Wpf/Controls</c>.
    /// </summary>
    public sealed class ControlsAudit11Tests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        private static MainViewModel OpenPlan(TestFolder folder, out CadDocument document)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            document = CadDocument.From(TestFiles.Room(out _, out _), Path.Combine(folder.FullPath, "plan.dxf"));
            model.OpenDocument(document);
            return model;
        }

        [Fact]
        public void Row01_LayerManagerDockingFromFloating_RewiresDialogsToDockedPanelAndReleasesFloatingPanel()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel model = OpenPlan(folder, out _);
                    var workspace = new CadWorkspace { DataContext = model };

                    try
                    {
                        model.Execute("LAYER");
                        LayerManagerViewModel layerManager = model.LayerManager;
                        Assert.NotNull(layerManager);

                        LayerManagerWindow floating = workspace.CreateFloatingLayerManager(null, fromRibbon: false);
                        Assert.NotNull(layerManager.PickColor);

                        // Docking the palette closes the floating window while keeping the same LayerManagerViewModel.
                        model.SetLayerManagerDock("Right");

                        Assert.NotNull(layerManager.PickColor);
                        Assert.NotNull(layerManager.PickLinetype);
                        Assert.NotNull(layerManager.EditFilter);
                        Assert.NotNull(layerManager.ShowMessage);
                        Assert.Same(workspace.DockedLayerManagerPanel, layerManager.PickColor.Target);
                        Assert.Same(workspace.DockedLayerManagerPanel, layerManager.PickLinetype.Target);
                        Assert.Same(workspace.DockedLayerManagerPanel, layerManager.EditFilter.Target);
                        Assert.Same(workspace.DockedLayerManagerPanel, layerManager.ShowMessage.Target);
                        Assert.NotSame(floating.Panel, layerManager.PickColor.Target);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

        [Fact]
        public void Row01_ClosingStandaloneLayerManagerWindow_UnwiresDialogsFromModel()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel model = OpenPlan(folder, out CadDocument document);
                    var layerManager = new LayerManagerViewModel(document, null);
                    var floating = new LayerManagerWindow(layerManager);
                    floating.AttachWorkspace(allowDocking: true, rememberPosition: false);

                    Assert.NotNull(layerManager.PickColor);
                    Assert.NotNull(layerManager.PickLinetype);
                    Assert.NotNull(layerManager.EditFilter);
                    Assert.NotNull(layerManager.ShowMessage);

                    floating.CloseWithoutNotify();

                    Assert.Null(layerManager.PickColor);
                    Assert.Null(layerManager.PickLinetype);
                    Assert.Null(layerManager.EditFilter);
                    Assert.Null(layerManager.ShowMessage);
                    layerManager.Dispose();
                });
            }
        }

        [Fact]
        public void Row02_CadPickingClick_DimensionFirstPoint_UsesPromptSnapFromForPerpendicularSnap()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(10, -10, 0), new GeoPoint3(10, 20, 0)));
            CadDocument document = CadDocument.From(database, "dimper.dxf");
            var session = new CadCommandSession(document);

            // Draw a line ending at (0, 0) so LASTPOINT is (0, 0), matching the AutoCAD 2021 measurement.
            Assert.True(session.Start("LINE"));
            Assert.True(session.Feed(new GeoPoint2(-5, 0), false));
            Assert.True(session.Feed(new GeoPoint2(0, 0), false));
            Assert.True(session.Feed(string.Empty));

            Assert.True(session.Start("DIMLINEAR"));
            Assert.Null(session.Prompt.BasePoint);
            Assert.True(session.Prompt.SnapFrom.HasValue);
            Assert.True(session.Prompt.SnapFrom.Value.IsEqualTo(new GeoPoint2(0, 0), Tol));

            var snap = new ObjectSnap(Tol) { Modes = CadSnapModes.Perpendicular };
            Assert.True(
                CadPicking.Click(
                    document,
                    document.CurrentSpace,
                    session,
                    snap,
                    new GeoPoint2(10, 5),
                    aperture: 2.0,
                    shift: false
                )
            );
            Assert.True(session.Feed(new GeoPoint2(10, 10), false));
            Assert.True(session.Feed(new GeoPoint2(15, 5), false));

            DxfRotatedDimension dimension = Assert.Single(
                document.ModelSpace.Block.Cast<DxfEntity>().OfType<DxfRotatedDimension>()
            );
            Assert.True(
                new GeoPoint2(dimension.XLine1Point.X, dimension.XLine1Point.Y).IsEqualTo(new GeoPoint2(10, 0), Tol),
                "Expected XLine1Point at (10, 0) perpendicular from SnapFrom (0, 0), got ("
                    + dimension.XLine1Point.X
                    + ", "
                    + dimension.XLine1Point.Y
                    + ")."
            );
        }

        [Fact]
        public void Row05_CadTilesView_OnRenderWithEmptyCurrentTile_DoesNotThrow()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel model = OpenPlan(folder, out _);
                    model.SetCanvasSize(800, 600);
                    model.Execute("-VPORTS");
                    model.Execute("2");
                    model.Execute("V");
                    Assert.True(model.ModelTiles.IsTiled);

                    var tilesView = new CadTilesView();
                    tilesView.Attach(model, new CanvasOptions());

                    // Width = 2 DIP with two vertical tiles makes CurrentPlace return Rect.Empty.
                    tilesView.Measure(new Size(2.0, 100.0));
                    tilesView.Arrange(new Rect(0, 0, 2.0, 100.0));
                    tilesView.UpdateLayout();
                    Assert.True(tilesView.CurrentPlace.IsEmpty);

                    var target = new RenderTargetBitmap(4, 100, 96, 96, PixelFormats.Pbgra32);
                    target.Render(tilesView);
                });
            }
        }

        [Fact]
        public void Row11_SheetSetManagerWindow_ClosingClearsDelegatesOnSingletonModel()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel main = OpenPlan(folder, out _);
                    SheetSetManagerViewModel model = main.SheetSetManager;
                    var window = new SheetSetManagerWindow(model);

                    Assert.NotNull(model.AskOpenFile);
                    Assert.NotNull(model.ConfirmRemove);
                    Assert.NotNull(model.AskFolder);
                    Assert.NotNull(model.ShowViewCategoryDialog);
                    Assert.NotNull(model.ShowRenameRenumberViewDialog);

                    window.Close();

                    Assert.Null(model.AskOpenFile);
                    Assert.Null(model.ConfirmRemove);
                    Assert.Null(model.AskFolder);
                    Assert.Null(model.ShowViewCategoryDialog);
                    Assert.Null(model.ShowRenameRenumberViewDialog);
                });
            }
        }

        [Fact]
        public void Row12_ToolPalettesWindow_ShowPaletteWhenAlreadyOpen_DetachesSupersededViewModel()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel main = OpenPlan(folder, out _);
                    var first = new ToolPalettesViewModel(main);
                    var openWindow = new ToolPalettesWindow(first);
                    FieldInfo openField = typeof(ToolPalettesWindow).GetField(
                        "_open",
                        BindingFlags.Static | BindingFlags.NonPublic
                    );
                    Assert.NotNull(openField);

                    var second = new ToolPalettesViewModel(main);

                    try
                    {
                        openField.SetValue(null, openWindow);
                        ToolPalettesWindow.ShowPalette(null, main, second);

                        FieldInfo changedField = typeof(MainViewModel).GetField(
                            "ToolPalettesChanged",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        Assert.NotNull(changedField);
                        var handlers = (EventHandler)changedField.GetValue(main);
                        Delegate[] list = handlers?.GetInvocationList() ?? Array.Empty<Delegate>();

                        Assert.DoesNotContain(list, d => ReferenceEquals(d.Target, second));
                    }
                    finally
                    {
                        openField.SetValue(null, null);
                        openWindow.Close();
                        first.Detach();
                        second.Detach();
                    }
                });
            }
        }

        [Fact]
        public void Row21_CadWorkspaceUnloaded_DetachesHostWindowAndStopsSuggestTimer()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel model = OpenPlan(folder, out _);
                    var workspace = new CadWorkspace { DataContext = model };
                    var host = new Window { Content = workspace };

                    try
                    {
                        workspace.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

                        FieldInfo deactivatedField = typeof(CadWorkspace).GetField(
                            "_deactivatedOn",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        FieldInfo suggestField = typeof(CadWorkspace).GetField(
                            "_suggest",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        Assert.NotNull(deactivatedField);
                        Assert.NotNull(suggestField);
                        Assert.Same(host, deactivatedField.GetValue(workspace));

                        var suggest = (DispatcherTimer)suggestField.GetValue(workspace);
                        suggest.Start();
                        Assert.True(suggest.IsEnabled);

                        workspace.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));

                        Assert.Null(deactivatedField.GetValue(workspace));
                        Assert.False(suggest.IsEnabled);
                    }
                    finally
                    {
                        host.Content = null;
                        host.Close();
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

        [Fact]
        public void Row21_CadWorkspaceDetachViewUtility_DetachesTilesViewAndClosesQuickProperties()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel model = OpenPlan(folder, out _);
                    var workspace = new CadWorkspace { DataContext = model };
                    FieldInfo qpField = typeof(CadWorkspace).GetField(
                        "_quickProperties",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    FieldInfo tilesModelField = typeof(CadTilesView).GetField(
                        "_model",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    Assert.NotNull(qpField);
                    Assert.NotNull(tilesModelField);

                    var qp = new QuickPropertiesWindow(model);

                    try
                    {
                        qpField.SetValue(workspace, qp);
                        Assert.Same(model, tilesModelField.GetValue(workspace.TilesView));

                        workspace.DataContext = null;

                        Assert.Null(tilesModelField.GetValue(workspace.TilesView));
                        Assert.Null(qpField.GetValue(workspace));
                    }
                    finally
                    {
                        qp.Close();
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

        [Fact]
        public void Row22_CadCanvasDisposeAndGhostResetAndMTextBox_StopTimersAndReleaseDocumentReferences()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel model = OpenPlan(folder, out CadDocument document);
                    var workspace = new CadWorkspace { DataContext = model };

                    try
                    {
                        CadCanvas canvas = workspace.DrawingCanvas;
                        FieldInfo menuTimerField = typeof(CadCanvas).GetField(
                            "_menuTimer",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        FieldInfo restField = typeof(CadCanvas).GetField(
                            "_rest",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        FieldInfo renderQueuedField = typeof(CadCanvas).GetField(
                            "_renderQueued",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        MethodInfo onPictureDecoded = typeof(CadCanvas).GetMethod(
                            "OnPictureDecoded",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        Assert.NotNull(menuTimerField);
                        Assert.NotNull(restField);
                        Assert.NotNull(renderQueuedField);
                        Assert.NotNull(onPictureDecoded);

                        var menuTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
                        var restTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
                        menuTimer.Start();
                        restTimer.Start();
                        menuTimerField.SetValue(canvas, menuTimer);
                        restField.SetValue(canvas, restTimer);
                        renderQueuedField.SetValue(canvas, true);

                        canvas.Dispose();

                        Assert.False(menuTimer.IsEnabled);
                        Assert.False(restTimer.IsEnabled);
                        Assert.False((bool)renderQueuedField.GetValue(canvas));

                        onPictureDecoded.Invoke(canvas, new object[] { null, EventArgs.Empty });
                        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
                        Assert.False((bool)renderQueuedField.GetValue(canvas));

                        // CadGhost.Reset must release _list.
                        var ghost = new CadGhost();
                        FieldInfo listField = typeof(CadGhost).GetField(
                            "_list",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        MethodInfo resetMethod = typeof(CadGhost).GetMethod(
                            "Reset",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        Assert.NotNull(listField);
                        Assert.NotNull(resetMethod);
                        listField.SetValue(ghost, new DisplayList2());
                        resetMethod.Invoke(ghost, null);
                        Assert.Null(listField.GetValue(ghost));

                        // CadMTextEditBox stops _tipTimer on Model = null, and PlaceInPlace clears Document.
                        var mtextBox = workspace.MTextEditorBox;
                        FieldInfo tipTimerField = typeof(CadMTextEditBox).GetField(
                            "_tipTimer",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        Assert.NotNull(tipTimerField);
                        var tipTimer = (DispatcherTimer)tipTimerField.GetValue(mtextBox);
                        tipTimer.Start();
                        mtextBox.Model = null;
                        Assert.False(tipTimer.IsEnabled);

                        mtextBox.Document = document;
                        MethodInfo placeInPlace = typeof(CadWorkspace).GetMethod(
                            "PlaceInPlace",
                            BindingFlags.Instance | BindingFlags.NonPublic
                        );
                        Assert.NotNull(placeInPlace);
                        placeInPlace.Invoke(workspace, new object[] { false });
                        Assert.Null(mtextBox.Document);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

        [Fact]
        public void Row25_CadPickingAcquire_SkipsLayersFrozenInActiveViewport()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = TestFiles.RoomWithViewport(folder, out _, out string viewportHandle);
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(1000, 500, 0), new GeoPoint3(3000, 2500, 0)) { Layer = "WALLS" }
                );
                CadDocument document = CadDocument.From(db, "vpfreeze.dxf");
                document.ShowSpace(document.Spaces.Single(s => s.Name == "Layout1"));
                var viewport = (DxfViewport)document.FindEntity(viewportHandle);
                viewport.FreezeLayersInViewport(new[] { db.LayerTable["WALLS"] });
                document.Regen();
                Assert.True(document.EnterViewport(viewportHandle));

                var snap = new ObjectSnap(Tol) { Modes = CadSnapModes.Endpoint, Tracking = true };
                bool acquired = CadPicking.Acquire(
                    document,
                    document.ModelSpace,
                    snap,
                    new GeoPoint2(1000, 500),
                    aperture: 10.0,
                    basePoint: null
                );

                Assert.False(acquired);
                Assert.Empty(snap.Acquired);
            }
        }

        [Fact]
        public void Row26_CadMTextEditBox_DraggingOneTabOffRuler_KeepsOtherTabStopsDrawn()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var model = new MainViewModel();
                var db = new DxfDatabase("AC1027");
                var mtext = new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 2.5,
                    Width = 55.0,
                    Contents = "\\pxt4,8,12;Hello",
                };
                db.ModelSpace.AppendEntity(mtext);
                CadDocument document = CadDocument.From(db, "tabs.dxf");
                model.OpenDocument(document, "tabs.dxf");
                Assert.True(model.EditTextAt(mtext.Handle));

                var box = new CadMTextEditBox { Document = document, Model = model.TextEditor };
                box.Measure(new Size(600, 200));
                box.Arrange(new Rect(0, 0, 600, 200));
                box.UpdateLayout();

                MTextRuler ruler = box.Ruler;
                Assert.NotNull(ruler);
                ruler.Scale = 6.0;
                ruler.Zero = 100.0;
                ruler.FrameLeft = 94.0;
                ruler.RulerTop = 0.0;
                ruler.BoxTop = 28.0;
                Assert.Equal(3, model.TextEditor.Editor.CurrentFormat.TabStops.Count);

                // Press tab stop at 10 and drag it far below the ruler so IsOff becomes true.
                Assert.True(ruler.Press(new Point(ruler.X(10.0), 15.0), 0.0));
                ruler.Move(new Point(ruler.X(10.0), 60.0));
                Assert.True(ruler.IsOff);
                Assert.Equal(2, model.TextEditor.Editor.CurrentFormat.TabStops.Count);

                MethodInfo drawRuler = typeof(CadMTextEditBox).GetMethod(
                    "DrawRuler",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                Assert.NotNull(drawRuler);

                var group = new DrawingGroup();

                using (DrawingContext dc = group.Open())
                {
                    drawRuler.Invoke(box, new object[] { dc, 600.0 });
                }

                // Collect every Drawing's bounds inside group (including nested groups) to find the remaining stops at X(20) and X(30).
                var rects = new List<Rect>();
                CollectBounds(group, rects);
                double x20 = ruler.X(20.0);
                double x30 = ruler.X(30.0);

                Assert.Contains(rects, r => r.Top >= 8.0 && r.Bottom <= 20.0 && Math.Abs(r.Left - x20) <= 5.0);
                Assert.Contains(rects, r => r.Top >= 8.0 && r.Bottom <= 20.0 && Math.Abs(r.Left - x30) <= 5.0);
            });
        }

        private static void CollectBounds(Drawing drawing, List<Rect> rects)
        {
            if (drawing is DrawingGroup g)
            {
                foreach (Drawing child in g.Children)
                {
                    CollectBounds(child, rects);
                }
            }
            else if (drawing != null && !drawing.Bounds.IsEmpty)
            {
                rects.Add(drawing.Bounds);
            }
        }

        [Fact]
        public void Row32_DclEditBoxAndListStops_HonorPasswordCharClampEditLimitAndRejectInfinityTabs()
        {
            const string dcl = """
                audit32 : dialog {
                    label = "Audit 32";
                    : edit_box { key = "pw"; label = "Pass:"; edit_width = 10; password_char = "*"; }
                    : edit_box { key = "plain"; label = "Plain:"; edit_width = 10; password_char = ""; }
                    : edit_box { key = "neg"; label = "Neg:"; edit_width = 10; edit_limit = -1; }
                    : list_box { key = "lst"; list = "a\tb\tc"; tabs = "Infinity 20 -Infinity"; tab_truncate = true; width = 30; height = 4; }
                    ok_only;
                }
                """;

            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                DclFile file = DclParser.Parse(dcl, @"C:\dcl\audit32.dcl", null);
                var dialog = new DclDialog(file.NewDialog("audit32"), 1, "audit32", null);
                dialog.Initialise();
                var window = new DclDialogWindow(dialog);

                try
                {
                    var pw = Assert.IsType<PasswordBox>(window.ViewOf("pw").FocusTarget);
                    Assert.Equal('*', pw.PasswordChar);

                    var plain = Assert.IsType<TextBox>(window.ViewOf("plain").FocusTarget);
                    Assert.NotNull(plain);

                    var neg = Assert.IsType<TextBox>(window.ViewOf("neg").FocusTarget);
                    Assert.Equal(0, neg.MaxLength);

                    Type listViewType = typeof(DclTileView).GetNestedType("ListView", BindingFlags.NonPublic);
                    Assert.NotNull(listViewType);
                    MethodInfo stopsOf = listViewType.GetMethod(
                        "StopsOf",
                        BindingFlags.Static | BindingFlags.NonPublic
                    );
                    Assert.NotNull(stopsOf);
                    var stops = (double[])stopsOf.Invoke(null, new object[] { "Infinity 20 -Infinity 1e400", 7.0 });
                    Assert.Equal(new[] { 140.0 }, stops);
                }
                finally
                {
                    window.Release();
                }
            });
        }

        [Fact]
        public void Row35_CadSplashPlacerCentre_WithZeroOrInvalidScale_ProducesFiniteCoordinates()
        {
            var area = new CadScreenArea(0, 0, 1920, 1080, isPrimary: true);
            CadSplashPlacer.Centre(area, 0.0, 400.0, 200.0, out double left, out double top);

            Assert.False(double.IsNaN(left));
            Assert.False(double.IsInfinity(left));
            Assert.False(double.IsNaN(top));
            Assert.False(double.IsInfinity(top));
            Assert.Equal(760.0, left, 6);
            Assert.Equal(440.0, top, 6);
        }

        [Fact]
        public void Row38_CadGetFileDialogStartOf_WithPathTooLong_ReturnsEmptyWithoutThrowing()
        {
            string longPath = @"C:\" + new string('a', 300) + @"\plan.dwg";
            var request = new CadGetFileRequest("Open", longPath, "dwg", 0);

            CadGetFileDialog.StartOf(request, out string folder, out string name);

            Assert.Equal(string.Empty, folder);
            Assert.Equal(string.Empty, name);
        }

        [Fact]
        public void Row42_CadWorkspaceShowAlert_WithoutHostWindow_DoesNotThrowArgumentNullException()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel model = OpenPlan(folder, out _);
                    var workspace = new CadWorkspace { DataContext = model };
                    string unownedText = null;
                    Window ownedWindow = null;
                    workspace.ShowOwnedAlert = (owner, text) => ownedWindow = owner;
                    workspace.ShowUnownedAlert = text => unownedText = text;

                    try
                    {
                        Assert.Null(Window.GetWindow(workspace));
                        model.ShowAlert("hello");
                        Assert.Null(ownedWindow);
                        Assert.Equal("hello", unownedText);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

        [Fact]
        public void Row43_UcsManagerWindow_ClosingStopsRenameTimerAndUnsubscribesModelEvents()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel main = OpenPlan(folder, out _);
                    UcsManagerViewModel ucsModel = null;
                    main.ShowUcsManager = dialog =>
                    {
                        ucsModel = dialog;
                        return false;
                    };
                    main.Execute("UCSMAN");
                    Assert.NotNull(ucsModel);

                    var window = new UcsManagerWindow(ucsModel);
                    FieldInfo timerField = typeof(UcsManagerWindow).GetField(
                        "_renameTimer",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    Assert.NotNull(timerField);
                    var timer = (DispatcherTimer)timerField.GetValue(window);
                    timer.Start();
                    Assert.True(timer.IsEnabled);

                    window.Close();

                    Assert.False(timer.IsEnabled);

                    FieldInfo detailsField = typeof(UcsManagerViewModel).GetField(
                        "DetailsRequested",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    FieldInfo depthField = typeof(UcsManagerViewModel).GetField(
                        "DepthRequested",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    Assert.NotNull(detailsField);
                    Assert.NotNull(depthField);
                    var detailsHandlers = (Delegate)detailsField.GetValue(ucsModel);
                    var depthHandlers = (Delegate)depthField.GetValue(ucsModel);
                    Assert.DoesNotContain(detailsHandlers?.GetInvocationList() ?? Array.Empty<Delegate>(), d =>
                        ReferenceEquals(d.Target, window)
                    );
                    Assert.DoesNotContain(depthHandlers?.GetInvocationList() ?? Array.Empty<Delegate>(), d =>
                        ReferenceEquals(d.Target, window)
                    );
                });
            }
        }

        [Fact]
        public void Row50_FolderPickersInControls_ShareHelperAndAvoidOpenFileDialogHack()
        {
            string controls = Path.Combine(DialogXaml.SourceFolder(), "Controls");
            string[] legacyFive =
            {
                "DataExtractionWindow.xaml.cs",
                "NewSheetSetWindow.xaml.cs",
                "PublishWindow.xaml.cs",
                "SheetSetManagerWindow.xaml.cs",
                "SheetSetPublishOptionsWindow.xaml.cs",
            };

            foreach (string file in legacyFive)
            {
                string text = File.ReadAllText(Path.Combine(controls, file));
                Assert.DoesNotContain("Select this folder", text, StringComparison.Ordinal);
                Assert.Contains("CadFolderDialog.Pick(", text, StringComparison.Ordinal);
            }

            string[] modernFour =
            {
                "AppLoadWindow.xaml.cs",
                "GlobalSettingsWindow.xaml.cs",
                "ShareDownloadWindow.xaml.cs",
                "SheetSetDialogWindow.cs",
            };

            foreach (string file in modernFour)
            {
                string text = File.ReadAllText(Path.Combine(controls, file));
                Assert.DoesNotContain("new OpenFolderDialog", text, StringComparison.Ordinal);
                Assert.DoesNotContain("new Microsoft.Win32.OpenFolderDialog", text, StringComparison.Ordinal);
                Assert.Contains("CadFolderDialog.Pick(", text, StringComparison.Ordinal);
            }

            using (var folder = new TestFolder())
            {
                Assert.Equal(folder.FullPath, CadFolderDialog.ExistingFolder(folder.FullPath));
                Assert.Null(CadFolderDialog.ExistingFolder(Path.Combine(folder.FullPath, "missing")));
                Assert.Null(CadFolderDialog.ExistingFolder(@"C:\bad|name"));
                Assert.Null(CadFolderDialog.ExistingFolder(@"C:\" + new string('a', 300)));
            }
        }

        [Fact]
        public void Row58_CadAppHostRun_UnsubscribesLeaveThreadModalInFinally()
        {
            string source = File.ReadAllText(Path.Combine(DialogXaml.SourceFolder(), "Controls", "CadAppHost.cs"));
            Assert.Contains("ComponentDispatcher.LeaveThreadModal +=", source, StringComparison.Ordinal);
            Assert.Contains("ComponentDispatcher.LeaveThreadModal -=", source, StringComparison.Ordinal);
        }

        [Fact]
        public void Row59_CadAppHostBlockDialog_FieldDialogIsReachable()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel model = OpenPlan(folder, out _);
                    MethodInfo blockDialog = typeof(CadAppHost).GetMethod(
                        "BlockDialog",
                        BindingFlags.Static | BindingFlags.NonPublic
                    );
                    Assert.NotNull(blockDialog);

                    object[] args = { model, "field:Author", null, null, null };
                    bool handled = (bool)blockDialog.Invoke(null, args);
                    var window = args[3] as Window;

                    try
                    {
                        Assert.True(handled);
                        Assert.IsType<FieldWindow>(window);
                        Assert.NotNull(args[4]);
                    }
                    finally
                    {
                        window?.Close();
                    }
                });
            }
        }

        [Fact]
        public void Row68_ControlsDuplicatedHelpers_ReusePointToScreenDipAndOpenWithSystem()
        {
            string controls = Path.Combine(DialogXaml.SourceFolder(), "Controls");
            string viewUtility = File.ReadAllText(Path.Combine(controls, "CadWorkspace.ViewUtility.cs"));
            string canvas = File.ReadAllText(Path.Combine(controls, "CadCanvas.cs"));
            string dialogsFive = File.ReadAllText(Path.Combine(controls, "CadWorkspace.DialogsFive.cs"));

            Assert.DoesNotContain("TransformFromDevice", viewUtility, StringComparison.Ordinal);
            Assert.Contains("CadWindowPlacer.PointToScreenDip(", viewUtility, StringComparison.Ordinal);
            Assert.DoesNotContain("TransformFromDevice", canvas, StringComparison.Ordinal);
            Assert.Contains("CadWindowPlacer.PointToScreenDip(", canvas, StringComparison.Ordinal);
            Assert.DoesNotContain("Process.Start(", dialogsFive, StringComparison.Ordinal);
            Assert.Contains("OpenWithSystem(", dialogsFive, StringComparison.Ordinal);
        }
    }
}
