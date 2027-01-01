using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Xml.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for review-ui findings UI-10 (Plot Preview and Layer Manager sizing from the owner's monitor
    /// work area via the shared <see cref="CadWindowPlacer"/> helper), UI-12 (<c>ToolTipService.ShowOnDisabled</c> on
    /// disabled controls that carry explanatory tooltips in dialog XAMLs), and UI-14 (Windows standard
    /// <see cref="AutomationProperties.NameProperty"/> on <see cref="CadAppWindow"/>'s caption buttons). All tests run
    /// without showing any window.
    /// </summary>
    public sealed class DialogMonitorTooltipAndCaptionTests
    {
        // ---- UI-10: owner monitor work area shared via CadWindowPlacer ----

        [Fact]
        public void PlotPreviewAndLayerManager_UseTheSharedMonitorWorkAreaHelper_NotPrimarySystemParameters()
        {
            string controls = Path.Combine(DialogXaml.SourceFolder(), "Controls");
            string plotPreview = File.ReadAllText(Path.Combine(controls, "PlotPreviewWindow.xaml.cs"));
            string layerManager = File.ReadAllText(Path.Combine(controls, "LayerManagerWindow.xaml.cs"));
            string dclHost = File.ReadAllText(Path.Combine(controls, "Dcl", "DclWindowHost.cs"));

            Assert.DoesNotContain("SystemParameters.WorkArea", plotPreview);
            Assert.DoesNotContain("SystemParameters.WorkArea", layerManager);
            Assert.Contains("CadWindowPlacer.MonitorWorkArea", plotPreview);
            Assert.Contains("CadWindowPlacer.MonitorWorkArea", layerManager);
            Assert.Contains("CadWindowPlacer.MonitorWorkArea", dclHost);
            Assert.DoesNotContain("MonitorFromWindow", dclHost);
        }

        [Fact]
        public void CadWindowPlacerMonitorWorkArea_FallsBackToPrimaryWorkAreaForNullOrUnshownWindow()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                Assert.Equal(SystemParameters.WorkArea, CadWindowPlacer.MonitorWorkArea(null));
                Assert.Equal(SystemParameters.WorkArea, CadWindowPlacer.MonitorWorkArea(null, new DpiScale(1.5, 1.5)));

                var unshown = new Window();

                try
                {
                    Assert.Equal(SystemParameters.WorkArea, CadWindowPlacer.MonitorWorkArea(unshown));
                    Assert.Equal(
                        SystemParameters.WorkArea,
                        CadWindowPlacer.MonitorWorkArea(unshown, new DpiScale(1.5, 1.5))
                    );
                }
                finally
                {
                    unshown.Close();
                }
            });
        }

        [Fact]
        public void PlotPreviewPlaceOverOwner_CoversTheOwnersMonitorWhenMaximized_AndLeavesMinimizedOrNullAlone()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var secondary = new Rect(1920, 0, 2560, 1400);
                var created = new List<Window>();

                try
                {
                    var preview = new Window { WindowStartupLocation = WindowStartupLocation.CenterScreen };
                    created.Add(preview);
                    var owner = new Window
                    {
                        WindowState = WindowState.Maximized,
                        Left = 2100,
                        Top = 100,
                    };
                    created.Add(owner);
                    Window queried = null;

                    PlotPreviewWindow.PlaceOverOwner(preview, owner, w =>
                    {
                        queried = w;
                        return secondary;
                    });

                    Assert.Same(owner, queried);
                    Assert.Equal(WindowStartupLocation.Manual, preview.WindowStartupLocation);
                    Assert.Equal(secondary.Left, preview.Left);
                    Assert.Equal(secondary.Top, preview.Top);
                    Assert.Equal(secondary.Width, preview.Width);
                    Assert.Equal(secondary.Height, preview.Height);

                    // Normal owner uses its own rectangle without querying the monitor work area.
                    bool queriedForNormal = false;
                    var normalOwner = new Window
                    {
                        WindowState = WindowState.Normal,
                        Left = 2050,
                        Top = 120,
                    };
                    created.Add(normalOwner);
                    PlotPreviewWindow.PlaceOverOwner(preview, normalOwner, _ =>
                    {
                        queriedForNormal = true;
                        return secondary;
                    });
                    Assert.False(queriedForNormal);
                    Assert.Equal(2050, preview.Left);
                    Assert.Equal(120, preview.Top);

                    // Null or minimised owner leaves preview startup location and bounds untouched.
                    var untouched = new Window
                    {
                        WindowStartupLocation = WindowStartupLocation.CenterScreen,
                        Width = 900,
                        Height = 600,
                    };
                    created.Add(untouched);
                    var minimized = new Window { WindowState = WindowState.Minimized };
                    created.Add(minimized);
                    PlotPreviewWindow.PlaceOverOwner(untouched, null, _ => secondary);
                    PlotPreviewWindow.PlaceOverOwner(untouched, minimized, _ => secondary);
                    Assert.Equal(WindowStartupLocation.CenterScreen, untouched.WindowStartupLocation);
                    Assert.Equal(900, untouched.Width);
                    Assert.Equal(600, untouched.Height);
                }
                finally
                {
                    foreach (Window w in created)
                    {
                        w.Close();
                    }
                }
            });
        }

        [Fact]
        public void LayerManagerWindow_ClampsToTheOwnersMonitorWorkArea_AndRecentersInsideIt()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    var main = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "layers.dxf");
                    main.OpenDocument(document);
                    main.SelectSpace(document.Spaces[1]);

                    using (LayerManagerViewModel manager = main.CreateLayerManager())
                    {
                        var dialog = new LayerManagerWindow(manager);

                        try
                        {
                            // Layout mode still reports its wide table hint on the model while the floating palette defaults to 860 x 480.
                            Assert.Equal(1700, manager.WindowWidth);
                            Assert.Equal(660, manager.WindowHeight);

                            // Large secondary monitor lets the floating palette open at its default 860 x 480 size.
                            var largeSecondary = new Rect(1920, 0, 2560, 1400);
                            Window queried = null;
                            dialog.FitToOwnerMonitor(w =>
                            {
                                queried = w;
                                return largeSecondary;
                            });
                            Assert.Same(dialog, queried);
                            Assert.Equal(860, dialog.Width);
                            Assert.Equal(480, dialog.Height);
                            Assert.Equal(1960, dialog.Left, 6);
                            Assert.Equal(40, dialog.Top, 6);

                            // Smaller secondary monitor clamps size to workArea - 16 and keeps the palette inside it.
                            var smallSecondary = new Rect(-1280, 0, 720, 420);
                            dialog.Left = -200;
                            dialog.Top = 100;
                            dialog.FitToWorkArea(smallSecondary);
                            Assert.Equal(704, dialog.Width);
                            Assert.Equal(404, dialog.Height);
                            Assert.Equal(-1264, dialog.Left, 6);
                            Assert.Equal(16, dialog.Top, 6);

                            // Very small work area still honours the 520 x 300 floating palette floors.
                            dialog.FitToWorkArea(new Rect(0, 0, 400, 260));
                            Assert.Equal(520, dialog.Width);
                            Assert.Equal(300, dialog.Height);
                        }
                        finally
                        {
                            dialog.Close();
                        }
                    }
                });
            }
        }

        // ---- UI-12: ToolTipService.ShowOnDisabled on disabled controls with tooltips ----

        [Theory]
        [InlineData("ExportPdfOptionsWindow.xaml", 4)]
        [InlineData("SheetSetPublishOptionsWindow.xaml", 4)]
        [InlineData("PurgeWindow.xaml", 1)]
        [InlineData("EditAttributeWindow.xaml", 1)]
        [InlineData("TemplateOptionsWindow.xaml", 1)]
        public void DisabledControlsWithTooltips_InVerifiedDialogs_SetShowOnDisabledTrueInXaml(
            string fileName,
            int expectedCount
        )
        {
            string path = Path.Combine(DialogXaml.SourceFolder(), "Controls", fileName);
            XDocument doc = XDocument.Load(path);

            List<XElement> disabledWithTip = doc.Descendants()
                .Where(e =>
                    string.Equals((string)e.Attribute("IsEnabled"), "False", StringComparison.Ordinal)
                    && !string.IsNullOrWhiteSpace((string)e.Attribute("ToolTip"))
                )
                .ToList();

            Assert.Equal(expectedCount, disabledWithTip.Count);
            Assert.All(disabledWithTip, e =>
                Assert.Equal("True", (string)e.Attribute("ToolTipService.ShowOnDisabled"))
            );
        }

        [Fact]
        public void DisabledControlsWithTooltips_InInstantiatedDialogs_ReportShowOnDisabledTrue()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase database = CadTemplate.CreateMetric();
                var block = new DxfBlockTableRecord { Name = "TITLE" };
                database.BlockTable.Add(block);
                block.AppendEntity(
                    new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "A", "REV", "Revision", null) { Height = 2.5 }
                );
                CadDocument document = CadDocument.From(database, Path.Combine(folder.FullPath, "plan.dxf"));
                CadSheetSetFile sheetSet = CadSheetSetFile.Create(
                    Path.Combine(folder.FullPath, "set.dst"),
                    "Set",
                    null
                );

                TextWindowTextBoxTests.OnSta(() =>
                {
                    var pdfOptions = new ExportPdfOptionsWindow(
                        new ExportPdfOptionsViewModel(
                            new CadExportPdfOptions(true, new CadPlotSettings(), new CadPlotStamp())
                        )
                    );

                    try
                    {
                        AssertAllDisabledTooltipsEnabled(pdfOptions.Body, 440, 440, 4);
                    }
                    finally
                    {
                        pdfOptions.Close();
                    }

                    var sheetSetOptions = new SheetSetPublishOptionsWindow(
                        new SheetSetPublishOptionsViewModel(sheetSet, null)
                    );

                    try
                    {
                        AssertAllDisabledTooltipsEnabled(sheetSetOptions.Body, 480, 606, 4);
                    }
                    finally
                    {
                        sheetSetOptions.Close();
                    }

                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(document);

                    PurgeViewModel purgeVm = null;
                    model.ShowPurge = vm =>
                    {
                        purgeVm = vm;
                        return true;
                    };
                    model.Execute("PURGE");
                    Assert.NotNull(purgeVm);
                    var purge = new PurgeWindow(purgeVm);

                    try
                    {
                        AssertAllDisabledTooltipsEnabled(purge.Body, 640, 700, 1);
                    }
                    finally
                    {
                        purge.Close();
                    }

                    BlockAttributeManagerViewModel battmanVm = null;
                    model.ShowBlockAttributeManager = vm =>
                    {
                        battmanVm = vm;
                        return true;
                    };
                    model.Execute("BATTMAN");
                    Assert.NotNull(battmanVm);
                    var editAttribute = new EditAttributeWindow(
                        new EditAttributeViewModel(document, battmanVm.Block, battmanVm.Request.Rows[0])
                    );

                    try
                    {
                        // Auto preview changes (IsEnabled="False") plus the % Insert field button (CanInsertField == false when AskField is unset).
                        AssertAllDisabledTooltipsEnabled(editAttribute.Body, 600, 560, 2);
                    }
                    finally
                    {
                        editAttribute.Close();
                    }

                    string templatePath = Path.Combine(folder.FullPath, "sheet.dwt");
                    model.AskExportFile = job => job.FileName = templatePath;
                    TemplateOptionsViewModel templateVm = null;
                    model.ShowTemplateOptions = vm =>
                    {
                        templateVm = vm;
                        return false;
                    };
                    model.Execute("LAYOUT");
                    model.Execute("SA");
                    model.Execute(document.Spaces[1].Name);
                    Assert.NotNull(templateVm);
                    var template = new TemplateOptionsWindow(templateVm);

                    try
                    {
                        AssertAllDisabledTooltipsEnabled(template.Body, 400, 400, 1);
                    }
                    finally
                    {
                        template.Close();
                    }
                });
            }
        }

        private static void AssertAllDisabledTooltipsEnabled(
            FrameworkElement body,
            double width,
            double height,
            int expectedCount
        )
        {
            body.Measure(new Size(width, height));
            body.Arrange(new Rect(0, 0, width, height));
            body.UpdateLayout();

            List<FrameworkElement> disabledWithTip = RibbonWave4Harness
                .Descendants(body)
                .OfType<FrameworkElement>()
                .Where(e => !e.IsEnabled && e.ToolTip != null)
                .ToList();

            Assert.Equal(expectedCount, disabledWithTip.Count);
            Assert.All(disabledWithTip, e => Assert.True(ToolTipService.GetShowOnDisabled(e)));
        }

        // ---- UI-14: Windows standard AutomationProperties.Name on CadAppWindow caption buttons ----

        [Fact]
        public void CadAppWindowCaptionButtons_CarryWindowsAutomationNamesInXaml()
        {
            string path = Path.Combine(DialogXaml.SourceFolder(), "Controls", "CadAppWindow.xaml");
            XDocument doc = XDocument.Load(path);

            List<XElement> captionButtons = doc.Descendants().Where(e => e.Name.LocalName == "Button").ToList();

            Assert.Equal(3, captionButtons.Count);
            Assert.Equal(
                "Minimize",
                DialogXaml.English((string)captionButtons[0].Attribute("AutomationProperties.Name"))
            );
            Assert.Equal(
                "Maximize",
                DialogXaml.English((string)captionButtons[1].Attribute("AutomationProperties.Name"))
            );
            Assert.Equal("Close", DialogXaml.English((string)captionButtons[2].Attribute("AutomationProperties.Name")));
        }

        [Fact]
        public void CadAppWindowCaptionButtons_ExposeWindowsAutomationNames_AndToggleMaximizeToRestore()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var window = new CadAppWindow(new MainViewModel(), "OpenCAD2D");

                try
                {
                    var titleBar = (DependencyObject)window.WorkspaceView.TitleBarContent;
                    List<Button> buttons = RibbonWave4Harness.Descendants(titleBar).OfType<Button>().ToList();

                    Assert.Equal(3, buttons.Count);
                    Assert.Equal("Minimize", AutomationProperties.GetName(buttons[0]));
                    Assert.Equal("Maximize", AutomationProperties.GetName(buttons[1]));
                    Assert.Equal("Close", AutomationProperties.GetName(buttons[2]));

                    window.WindowState = WindowState.Maximized;
                    window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    Assert.Equal("Restore", AutomationProperties.GetName(window.MaximiseButton));
                    Assert.Equal("Restore Down", window.MaximiseButton.ToolTip);

                    window.WindowState = WindowState.Normal;
                    window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    Assert.Equal("Maximize", AutomationProperties.GetName(window.MaximiseButton));
                    Assert.Equal("Maximise", window.MaximiseButton.ToolTip);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
