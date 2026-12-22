using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Tests for Drafting Settings' Dynamic Input, Quick Properties and Selection Cycling tabs (U10 M4, item F):
    /// tab list, DYNMODE bits and sign preservation, DYNPROMPT, QPMODE sign and 1/2 filtering, QPLOCATION and quadrant
    /// placement, SELECTIONCYCLING sign and 2/1 list box + title bar + placement, out-of-range refusals, Cancel, Options…,
    /// and offscreen 680 x 540 layout with disabled "Not built yet" controls.
    /// </summary>
    public sealed class DraftingSettingsTabsTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel OpenDrawing(Action<DxfDatabase> build = null)
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            build?.Invoke(db);
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.Write("d-" + Guid.NewGuid().ToString("N") + ".dxf", db)));
            return model;
        }

        private static void OnSta(Action work)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    work();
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

        private static IEnumerable<T> Descendants<T>(DependencyObject root)
            where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(root);

            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);

                if (child is T match)
                {
                    yield return match;
                }

                foreach (T below in Descendants<T>(child))
                {
                    yield return below;
                }
            }
        }

        private static Rect Box(FrameworkElement element, FrameworkElement root) =>
            element
                .TransformToAncestor(root)
                .TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

        [Fact]
        public void Tabs_ListsAllSixTabsInAutoCadOrder_AndOpensOnRequestedTab()
        {
            var model = new MainViewModel();
            DraftingSettingsViewModel dialog = model.CreateDraftingSettings(DraftingSettingsViewModel.DynamicInputTab);

            Assert.Equal(
                new[]
                {
                    "Snap and Grid",
                    "Polar Tracking",
                    "Object Snap",
                    "Dynamic Input",
                    "Quick Properties",
                    "Selection Cycling",
                },
                dialog.Tabs
            );
            Assert.True(dialog.IsDynamicInputTab);
            Assert.Equal(DraftingSettingsViewModel.DynamicInputTab, model.LastDraftingTab);

            DraftingSettingsViewModel qp = model.CreateDraftingSettings(DraftingSettingsViewModel.QuickPropertiesTab);
            Assert.True(qp.IsQuickPropertiesTab);
            Assert.Equal(DraftingSettingsViewModel.QuickPropertiesTab, model.LastDraftingTab);

            DraftingSettingsViewModel sc = model.CreateDraftingSettings(DraftingSettingsViewModel.SelectionCyclingTab);
            Assert.True(sc.IsSelectionCyclingTab);
            Assert.Equal(DraftingSettingsViewModel.SelectionCyclingTab, model.LastDraftingTab);
        }

        [Fact]
        public void DynpromptVariable_StartsAtOne_TakesZeroOrOne_AndRefusesOutOfRange()
        {
            MainViewModel model = OpenDrawing();

            model.Execute("DYNPROMPT");
            Assert.Equal("Enter new value for DYNPROMPT <1>:", model.Prompt);
            model.Execute("2");
            Assert.Equal(
                "Requires 0 or 1 only.",
                model.History.Last(h => h.StartsWith("Requires", StringComparison.Ordinal))
            );
            model.Execute("0");
            Assert.False(model.IsCommandRunning);
            Assert.False(model.Settings.DynamicPrompt);

            model.Execute("DYNPROMPT");
            Assert.Equal("Enter new value for DYNPROMPT <0>:", model.Prompt);
            model.Execute("1");
            Assert.False(model.IsCommandRunning);
            Assert.True(model.Settings.DynamicPrompt);
        }

        [Fact]
        public void DynamicInputTab_EnablePointerInputOff_ClearsBitOneAndKeepsSign_AndDynpromptHidesPromptNearCrosshairs()
        {
            MainViewModel model = OpenDrawing();

            // Positive DYNMODE 3 -> unchecking Enable Pointer Input sets DYNMODE to 2 (keeps positive sign).
            DraftingSettingsViewModel dialog = model.CreateDraftingSettings(DraftingSettingsViewModel.DynamicInputTab);
            Assert.True(dialog.IsPointerInputEnabled);
            Assert.True(dialog.IsDimensionInputEnabled);
            Assert.True(dialog.IsDynamicPromptEnabled);

            dialog.IsPointerInputEnabled = false;
            dialog.IsDynamicPromptEnabled = false;
            Assert.True(dialog.Ok());

            Assert.Equal(2, model.DynamicModeValue);
            Assert.True(model.DynamicInput.IsOn);
            Assert.False(model.Settings.DynamicPrompt);

            // Runtime behaviour: with DYNMODE 2 and DYNPROMPT 0, LINE first point hides prompt and X/Y pointer fields,
            // while second point still shows dimensional fields.
            model.Execute("LINE");
            Assert.Equal(string.Empty, model.DynamicInputPrompt);
            Assert.False(model.IsDynamicInputFields);
            model.Execute("0,0");
            Assert.True(model.IsDynamicInputDimensional);
            Assert.Equal(string.Empty, model.DynamicInputPrompt);
            Assert.False(model.HasDynamicInputOptions);
            model.Escape();

            // Negative DYNMODE -3 -> unchecking Enable Pointer Input sets DYNMODE to -2 (keeps negative sign).
            model.Execute("DYNMODE");
            model.Execute("-3");
            Assert.Equal(-3, model.DynamicModeValue);
            Assert.False(model.DynamicInput.IsOn);

            DraftingSettingsViewModel negativeDialog = model.CreateDraftingSettings(
                DraftingSettingsViewModel.DynamicInputTab
            );
            Assert.True(negativeDialog.IsPointerInputEnabled);
            Assert.True(negativeDialog.IsDimensionInputEnabled);
            negativeDialog.IsPointerInputEnabled = false;
            Assert.True(negativeDialog.Ok());

            Assert.Equal(-2, model.DynamicModeValue);
            Assert.False(model.DynamicInput.IsOn);

            // DYNMODE 1 (Pointer only, Dimension off): LINE second point keeps pointer fields without dimensional input.
            model.Execute("DYNMODE");
            model.Execute("1");
            model.Execute("DYNPROMPT");
            model.Execute("1");
            model.Execute("LINE");
            model.Execute("0,0");
            Assert.True(model.IsDynamicInputFields);
            Assert.False(model.IsDynamicInputDimensional);
            Assert.False(string.IsNullOrEmpty(model.DynamicInputPrompt));
            model.Escape();
        }

        [Fact]
        public void QuickPropertiesTab_SignDisplayLocationAndSettings_ApplyOnOk()
        {
            MainViewModel model = OpenDrawing();

            // Start with QPMODE 1 (on, All objects). Unticking Display makes QPMODE negative (-1).
            model.QuickPropertiesMode = 1;
            DraftingSettingsViewModel dialog = model.CreateDraftingSettings(
                DraftingSettingsViewModel.QuickPropertiesTab
            );
            Assert.True(dialog.IsQuickPropertiesOn);
            Assert.True(dialog.IsQuickPropertiesAllObjects);
            Assert.True(dialog.IsQuickPropertiesCursorDependent);
            Assert.Equal("Top-Right", dialog.QuickPropertiesQuadrant);
            Assert.Equal("50", dialog.QuickPropertiesDistance);
            Assert.True(dialog.IsQuickPropertiesCollapse);
            Assert.Equal("3", dialog.QuickPropertiesMinRows);

            dialog.IsQuickPropertiesOn = false;
            Assert.True(dialog.Ok());
            Assert.Equal(-1, model.QuickPropertiesMode);

            // Turning Display on + Palette Display 2 + Static + Quadrant/Collapse settings applies QPMODE 2 and QPLOCATION 1.
            DraftingSettingsViewModel dialog2 = model.CreateDraftingSettings(
                DraftingSettingsViewModel.QuickPropertiesTab
            );
            dialog2.IsQuickPropertiesOn = true;
            dialog2.IsQuickPropertiesDefinedOnly = true;
            dialog2.QuickPropertiesQuadrant = "Bottom-Left";
            dialog2.QuickPropertiesDistance = "80";
            dialog2.IsQuickPropertiesStatic = true;
            dialog2.IsQuickPropertiesCollapse = false;
            Assert.True(dialog2.Ok());

            Assert.Equal(2, model.QuickPropertiesMode);
            Assert.Equal(1, model.QuickPropertiesLocation);
            Assert.Equal("Bottom-Left", model.Settings.QuickPropertiesQuadrant);
            Assert.False(model.Settings.QuickPropertiesCollapse);

            // Cursor-dependent updates distance and min rows when collapse is enabled.
            DraftingSettingsViewModel dialog3 = model.CreateDraftingSettings(
                DraftingSettingsViewModel.QuickPropertiesTab
            );
            dialog3.IsQuickPropertiesCursorDependent = true;
            dialog3.QuickPropertiesDistance = "120";
            dialog3.IsQuickPropertiesCollapse = true;
            dialog3.QuickPropertiesMinRows = "6";
            Assert.True(dialog3.Ok());

            Assert.Equal(0, model.QuickPropertiesLocation);
            Assert.Equal(120, model.Settings.QuickPropertiesDistance);
            Assert.Equal(6, model.Settings.QuickPropertiesMinRows);
        }

        [Fact]
        public void QpmodeTwo_ShowsQuickPropertiesOnlyForKindsWithTheirOwnList()
        {
            MainViewModel model = OpenDrawing(db =>
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                db.ModelSpace.AppendEntity(
                    new DxfXline { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) }
                );
                var threePoint = new DxfPoint3AngularDimension(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(100, 0, 0),
                    new GeoPoint3(0, 100, 0),
                    new GeoPoint3(40, 40, 0),
                    string.Empty,
                    null
                );
                var dimBlock = new DxfBlockTableRecord { Name = "*D" };
                db.BlockTable.Add(dimBlock);
                threePoint.DimBlock = dimBlock;
                db.ModelSpace.AppendEntity(threePoint);
            });
            string lineHandle = model.Document.ModelSpace.Block.OfType<DxfLine>().Single().Handle;
            string xlineHandle = model.Document.ModelSpace.Block.OfType<DxfXline>().Single().Handle;
            string threePointHandle = model
                .Document.ModelSpace.Block.OfType<DxfPoint3AngularDimension>()
                .Single()
                .Handle;

            model.QuickPropertiesMode = 2;

            model.Document.Selection.Set(new[] { lineHandle });
            Assert.True(model.IsQuickPropertiesShown);

            // 3-point angular dimension resolves through QuickPropertyKind() and keeps its own list (Color, Layer, ...).
            model.Document.Selection.Set(new[] { threePointHandle });
            Assert.True(model.IsQuickPropertiesShown);
            Assert.Contains(model.QuickPropertyRows, r => r.Label == "Color");

            model.Document.Selection.Set(new[] { xlineHandle });
            Assert.False(model.IsQuickPropertiesShown);

            // Mixed selection ("All (2)") uses General fallback -> hidden under QPMODE 2.
            model.Document.Selection.Set(new[] { lineHandle, xlineHandle });
            Assert.False(model.IsQuickPropertiesShown);
        }

        [Fact]
        public void OutOfRangeDistanceAndRows_AreRefusedWithNotice_AndNothingIsApplied()
        {
            MainViewModel model = OpenDrawing();
            model.QuickPropertiesMode = 1;

            // Quick Properties distance 500 refused: nothing applied (even changes on other tabs/controls).
            DraftingSettingsViewModel dialog = model.CreateDraftingSettings(
                DraftingSettingsViewModel.QuickPropertiesTab
            );
            dialog.IsQuickPropertiesDefinedOnly = true;
            dialog.QuickPropertiesDistance = "500";
            bool closed = false;
            dialog.CloseRequested += (s, ok) => closed = true;

            Assert.False(dialog.Ok());
            Assert.False(closed);
            Assert.Equal("The distance must be a whole number from 0 to 400.", dialog.Notice);
            Assert.Equal(DraftingSettingsViewModel.QuickPropertiesDistanceBox, dialog.FaultyBox);
            Assert.Equal(1, model.QuickPropertiesMode);
            Assert.Equal(50, model.Settings.QuickPropertiesDistance);

            // Quick Properties rows 0 and 31 refused.
            dialog.QuickPropertiesDistance = "50";
            Assert.Equal(string.Empty, dialog.FaultyBox);
            dialog.QuickPropertiesMinRows = "0";
            Assert.False(dialog.Ok());
            Assert.Equal("The rows must be a whole number from 1 to 30.", dialog.Notice);
            Assert.Equal(DraftingSettingsViewModel.QuickPropertiesMinRowsBox, dialog.FaultyBox);
            Assert.Equal(1, model.QuickPropertiesMode);

            dialog.QuickPropertiesMinRows = "31";
            Assert.False(dialog.Ok());
            Assert.Equal("The rows must be a whole number from 1 to 30.", dialog.Notice);

            // Selection Cycling distance 500 refused.
            dialog.QuickPropertiesMinRows = "3";
            dialog.SelectionCyclingDistance = "500";
            Assert.False(dialog.Ok());
            Assert.Equal("The distance must be a whole number from 0 to 400.", dialog.Notice);
            Assert.Equal(DraftingSettingsViewModel.SelectionCyclingDistanceBox, dialog.FaultyBox);
            Assert.Equal(25, model.Settings.SelectionCyclingDistance);
            Assert.Equal(1, model.QuickPropertiesMode);
        }

        [Fact]
        public void SelectionCyclingTab_ListBoxOffSetsOne_UntickingMakesNegative_AndSettingsApply()
        {
            MainViewModel model = OpenDrawing();
            Assert.Equal(2, model.Document.SelectionCycling);

            // Unticking "Display selection cycling list box" sets SELECTIONCYCLING to 1.
            DraftingSettingsViewModel dialog = model.CreateDraftingSettings(
                DraftingSettingsViewModel.SelectionCyclingTab
            );
            Assert.True(dialog.IsSelectionCyclingOn);
            Assert.True(dialog.IsSelectionCyclingListBox);
            Assert.True(dialog.IsSelectionCyclingCursorDependent);
            Assert.Equal("Top-Right", dialog.SelectionCyclingQuadrant);
            Assert.Equal("25", dialog.SelectionCyclingDistance);
            Assert.True(dialog.IsSelectionCyclingTitleBar);

            dialog.IsSelectionCyclingListBox = false;
            Assert.True(dialog.Ok());
            Assert.Equal(1, model.Document.SelectionCycling);

            // Re-enabling list box and updating quadrant, distance, static and title bar.
            DraftingSettingsViewModel dialog2 = model.CreateDraftingSettings(
                DraftingSettingsViewModel.SelectionCyclingTab
            );
            Assert.True(dialog2.IsSelectionCyclingOn);
            Assert.False(dialog2.IsSelectionCyclingListBox);
            dialog2.IsSelectionCyclingListBox = true;
            dialog2.SelectionCyclingQuadrant = "Bottom-Right";
            dialog2.SelectionCyclingDistance = "40";
            dialog2.IsSelectionCyclingTitleBar = false;
            Assert.True(dialog2.Ok());

            Assert.Equal(2, model.Document.SelectionCycling);
            Assert.Equal("Bottom-Right", model.Settings.SelectionCyclingQuadrant);
            Assert.Equal(40, model.Settings.SelectionCyclingDistance);
            Assert.False(model.Settings.SelectionCyclingTitleBar);

            // Unticking "Allow selection cycling" makes SELECTIONCYCLING negative (-2).
            DraftingSettingsViewModel dialog3 = model.CreateDraftingSettings(
                DraftingSettingsViewModel.SelectionCyclingTab
            );
            dialog3.IsSelectionCyclingOn = false;
            dialog3.IsSelectionCyclingStatic = true;
            Assert.True(dialog3.Ok());

            Assert.Equal(-2, model.Document.SelectionCycling);
            Assert.True(model.Settings.SelectionCyclingStatic);
        }

        [Fact]
        public void SelectionCycling_ChangedBeforeOpeningADrawing_IsHandedToTheDrawingOpenedLater()
        {
            var model = new MainViewModel();
            DraftingSettingsViewModel dialog = model.CreateDraftingSettings(
                DraftingSettingsViewModel.SelectionCyclingTab
            );
            dialog.IsSelectionCyclingListBox = false;
            Assert.True(dialog.Ok());

            string path = _folder.Write("later-" + Guid.NewGuid().ToString("N") + ".dxf", CadTemplate.CreateMetric());
            Assert.True(model.Open(path));
            Assert.Equal(1, model.Document.SelectionCycling);
        }

        [Fact]
        public void SelectionCycling_SwitchedOffInOneDrawing_IsHandedToTheNextDrawingOpened()
        {
            // AutoCAD keeps SELECTIONCYCLING in the registry: Ctrl+W in drawing A carries to drawing B.
            MainViewModel model = OpenDrawing();
            Assert.True(model.RunKey("Ctrl+W"));
            Assert.Equal(-2, model.Document.SelectionCycling);

            string path = _folder.Write("next-" + Guid.NewGuid().ToString("N") + ".dxf", CadTemplate.CreateMetric());
            Assert.True(model.Open(path));
            Assert.Equal(-2, model.Document.SelectionCycling);
        }

        [Fact]
        public void CancelAfterChanges_LeavesEveryVariableAndSettingUnchanged()
        {
            MainViewModel model = OpenDrawing();
            model.QuickPropertiesMode = 1;
            model.QuickPropertiesLocation = 0;

            DraftingSettingsViewModel dialog = model.CreateDraftingSettings(DraftingSettingsViewModel.DynamicInputTab);
            dialog.IsPointerInputEnabled = false;
            dialog.IsDynamicPromptEnabled = false;
            dialog.IsQuickPropertiesOn = false;
            dialog.IsQuickPropertiesDefinedOnly = true;
            dialog.IsQuickPropertiesStatic = true;
            dialog.QuickPropertiesQuadrant = "Top-Left";
            dialog.QuickPropertiesDistance = "99";
            dialog.IsQuickPropertiesCollapse = false;
            dialog.QuickPropertiesMinRows = "9";
            dialog.IsSelectionCyclingOn = false;
            dialog.IsSelectionCyclingListBox = false;
            dialog.SelectionCyclingQuadrant = "Bottom-Left";
            dialog.SelectionCyclingDistance = "88";
            dialog.IsSelectionCyclingStatic = true;
            dialog.IsSelectionCyclingTitleBar = false;

            bool? closedWith = null;
            dialog.CloseRequested += (s, ok) => closedWith = ok;
            dialog.CancelCommand.Execute(null);

            Assert.Equal(false, closedWith);
            Assert.Equal(3, model.DynamicModeValue);
            Assert.True(model.Settings.DynamicPrompt);
            Assert.Equal(1, model.QuickPropertiesMode);
            Assert.Equal(0, model.QuickPropertiesLocation);
            Assert.Equal("Top-Right", model.Settings.QuickPropertiesQuadrant);
            Assert.Equal(50, model.Settings.QuickPropertiesDistance);
            Assert.True(model.Settings.QuickPropertiesCollapse);
            Assert.Equal(3, model.Settings.QuickPropertiesMinRows);
            Assert.Equal(2, model.Document.SelectionCycling);
            Assert.Equal("Top-Right", model.Settings.SelectionCyclingQuadrant);
            Assert.Equal(25, model.Settings.SelectionCyclingDistance);
            Assert.False(model.Settings.SelectionCyclingStatic);
            Assert.True(model.Settings.SelectionCyclingTitleBar);
        }

        [Fact]
        public void OptionsCommand_OpensGlobalSettingsOnCanvasAndCursor_WithoutClosingDraftingSettings()
        {
            var model = new MainViewModel();
            string requestedCategory = null;
            model.SettingsRequested += (s, category) => requestedCategory = category;

            DraftingSettingsViewModel dialog = model.CreateDraftingSettings();
            bool closed = false;
            dialog.CloseRequested += (s, ok) => closed = true;

            dialog.OptionsCommand.Execute(null);

            Assert.Equal("Canvas and cursor", requestedCategory);
            Assert.False(closed);
        }

        [Fact]
        public void PlacePopup_RespectsAllFourQuadrantsDistanceStaticPositionAndMonitorClamp()
        {
            var workArea = new Rect(0, 0, 1920, 1040);
            var panel = new Size(240, 120);
            var cursor = new Point(500, 500);

            Assert.Equal(
                new Point(550, 330),
                CadWorkspace.PlacePopup(cursor, panel, workArea, "Top-Right", 50, false, null)
            );
            Assert.Equal(
                new Point(210, 330),
                CadWorkspace.PlacePopup(cursor, panel, workArea, "Top-Left", 50, false, null)
            );
            Assert.Equal(
                new Point(550, 550),
                CadWorkspace.PlacePopup(cursor, panel, workArea, "Bottom-Right", 50, false, null)
            );
            Assert.Equal(
                new Point(210, 550),
                CadWorkspace.PlacePopup(cursor, panel, workArea, "Bottom-Left", 50, false, null)
            );
            // Static keeps its saved location, clamped inside workArea.
            Assert.Equal(
                new Point(900, 400),
                CadWorkspace.PlacePopup(cursor, panel, workArea, "Top-Right", 50, true, new Point(900, 400))
            );
            Assert.Equal(
                new Point(1680, 920),
                CadWorkspace.PlacePopup(cursor, panel, workArea, "Top-Right", 50, true, new Point(2500, 2000))
            );
        }

        [Fact]
        public void SelectionCyclingMenu_HonoursTitleBarAndPlacementSettings()
        {
            OnSta(() =>
            {
                MainViewModel model = OpenDrawing(db =>
                {
                    db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                    db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                });
                List<string> handles = model.Document.ModelSpace.Block.OfType<DxfLine>().Select(l => l.Handle).ToList();

                var canvas = new CadCanvas
                {
                    SelectionCyclingQuadrant = "Bottom-Right",
                    SelectionCyclingDistance = 30,
                    SelectionCyclingStatic = false,
                    SelectionCyclingTitleBar = true,
                };
                var workArea = new Rect(0, 0, 1920, 1040);

                ContextMenu withTitle = canvas.BuildCycleMenu(
                    model.Document,
                    handles,
                    false,
                    new Point(400, 300),
                    workArea
                );
                Assert.Equal(PlacementMode.AbsolutePoint, withTitle.Placement);
                Assert.Equal(430.0, withTitle.HorizontalOffset);
                Assert.Equal(330.0, withTitle.VerticalOffset);
                Assert.Equal(3, withTitle.Items.Count);
                MenuItem titleHeader = Assert.IsType<MenuItem>(withTitle.Items[0]);
                Assert.Equal("CycleListTitleBar", titleHeader.Tag);
                Assert.False(titleHeader.Focusable);
                Assert.False(titleHeader.IsHitTestVisible);
                Assert.True(titleHeader.StaysOpenOnClick);

                // First Down arrow inside the menu skips the non-focusable title bar and lands on the first object row.
                using (
                    var source = new HwndSource(
                        new HwndSourceParameters("CycleMenuNavTest")
                        {
                            ParentWindow = new IntPtr(-3),
                            WindowStyle = 0,
                            Width = 240,
                            Height = 200,
                        }
                    )
                    {
                        RootVisual = withTitle,
                    }
                )
                {
                    withTitle.Measure(new Size(240, 200));
                    withTitle.Arrange(new Rect(0, 0, 240, 200));
                    withTitle.UpdateLayout();

                    // Title bar is its own container (not wrapped in a focusable generated MenuItem).
                    Assert.Same(titleHeader, withTitle.ItemContainerGenerator.ContainerFromIndex(0));

                    // ContextMenu.OnKeyDown(Key.Down) calls ItemsControl.NavigateToStartInternal to pick the first row.
                    System.Reflection.MethodInfo navStart = typeof(ItemsControl).GetMethod(
                        "NavigateToStartInternal",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                    );
                    Assert.NotNull(navStart);
                    object[] args = { null, false, null };
                    navStart.Invoke(withTitle, args);
                    Assert.Same(withTitle.Items[1], args[2]);
                }

                canvas.SelectionCyclingTitleBar = false;
                canvas.SelectionCyclingStatic = true;
                ContextMenu firstStatic = canvas.BuildCycleMenu(
                    model.Document,
                    handles,
                    false,
                    new Point(400, 300),
                    workArea
                );
                Assert.Equal(2, firstStatic.Items.Count);
                Assert.All(firstStatic.Items.Cast<object>(), i => Assert.IsType<MenuItem>(i));

                // Second call in static mode keeps the first static position even when the cursor moves.
                ContextMenu secondStatic = canvas.BuildCycleMenu(
                    model.Document,
                    handles,
                    false,
                    new Point(800, 600),
                    workArea
                );
                Assert.Equal(firstStatic.HorizontalOffset, secondStatic.HorizontalOffset);
                Assert.Equal(firstStatic.VerticalOffset, secondStatic.VerticalOffset);
            });
        }

        [Fact]
        public void DraftingSettingsWindow_HasSize680By540_SixTabsInOneRow_AndDisabledNotBuiltYetControls()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var window = new DraftingSettingsWindow(
                    model.CreateDraftingSettings(DraftingSettingsViewModel.DynamicInputTab)
                );
                Assert.Equal(680.0, window.Width);
                Assert.Equal(540.0, window.Height);

                var body = (FrameworkElement)window.Content;
                window.Content = null;
                body.DataContext = window.DataContext;
                body.Measure(new Size(window.Width, window.Height));
                body.Arrange(new Rect(0, 0, window.Width, window.Height));
                body.UpdateLayout();

                // All 6 tab chips fit on a single horizontal row inside the 680-wide dialog.
                List<RadioButton> tabChips = Descendants<RadioButton>(body)
                    .Where(r => window.Model.Tabs.Contains(r.Content as string))
                    .ToList();
                Assert.Equal(6, tabChips.Count);
                double rowTop = Box(tabChips[0], body).Top;
                Assert.All(tabChips, chip =>
                {
                    Rect r = Box(chip, body);
                    Assert.InRange(Math.Abs(r.Top - rowTop), 0, 1.0);
                    Assert.True(r.Right <= 680.0, chip.Content + " overflows right edge at " + r.Right);
                });

                // Options… button exists at the left of the footer.
                Button options = Descendants<Button>(body).Single(b => Equals(b.Content, "Options…"));
                Button ok = Descendants<Button>(body).Single(b => Equals(b.Content, "OK"));
                Assert.True(Box(options, body).Left < Box(ok, body).Left);

                // Pointer Input Settings…, Dimension Input Settings…, and Drafting Tooltip Appearance… are greyed with "Not built yet".
                Button pointerSettings = Descendants<Button>(body).Single(b => b.Name == "PointerInputSettingsButton");
                Button dimSettings = Descendants<Button>(body).Single(b => b.Name == "DimensionInputSettingsButton");
                Button tooltipBtn = Descendants<Button>(body).Single(b => b.Name == "TooltipAppearanceButton");

                Assert.False(pointerSettings.IsEnabled);
                Assert.Equal("Not built yet", pointerSettings.ToolTip);
                Assert.False(dimSettings.IsEnabled);
                Assert.Equal("Not built yet", dimSettings.ToolTip);
                Assert.False(tooltipBtn.IsEnabled);
                Assert.Equal("Not built yet", tooltipBtn.ToolTip);

                window.Close();
            });
        }
    }
}
