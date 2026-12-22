using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.UnitTest;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The faults the review of Home against AutoCAD 2021 found (U1), each tried through the view model of the button, with no
    /// window: Zoom Extents, Pan, ID Point and Quick Calculator that ended or answered the command running, Multiple Points that
    /// placed one point, the Measure split that began with Distance, the style boxes of a drawing with no multileader or table
    /// style, and an MLEADER ended by Esc that left an undo step.
    /// </summary>
    public sealed class ReviewU1HomeTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened()
        {
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            model.SetCanvasSize(1000, 600);
            return model;
        }

        private const double ExpectedExtentsPpu = 600.0 * (1.0 - 2.0 * CadZoom.ExtentsMarginFraction) / 3000.0;

        /// <summary>Moves the view away from the extents, as the wheel and the middle button do, so that a zoom to them shows.</summary>
        private static void MoveView(MainViewModel model)
        {
            model.View.Pan(200, 100);
            model.View.ZoomAt(300, 300, 2.0);
            model.NotifyViewChangedByUser();
            Assert.NotEqual(ExpectedExtentsPpu, model.View.PixelsPerUnit, 6);
        }

        /// <summary>The room, 4 000 by 3 000, fills 89/90 of a canvas 600 high about (2 000, 1 500).</summary>
        internal static void AssertAtTheExtents(MainViewModel model)
        {
            Assert.Equal(ExpectedExtentsPpu, model.View.PixelsPerUnit, 6);
            Assert.Equal(2000.0, model.View.CenterX, 3);
            Assert.Equal(1500.0, model.View.CenterY, 3);
        }

        // ---- H1: Zoom Extents is transparent

        [Fact]
        public void ZoomExtentsPressedAtTextsEnterText_ZoomsTheViewAndLeavesThePromptUnanswered()
        {
            MainViewModel model = Opened();
            model.Execute("TEXT");
            model.Execute("0,500");
            model.Execute("100");
            model.Execute("0");
            Assert.StartsWith("Enter text", model.Prompt);
            MoveView(model);

            model.ZoomExtentsCommand.Execute(null);

            AssertAtTheExtents(model);
            Assert.True(model.IsCommandRunning);
            Assert.StartsWith("Enter text", model.Prompt);
            model.Execute("hello");
            model.Execute(string.Empty);
            Assert.Equal(
                new[] { "hello" },
                model.Document.ModelSpace.Block.OfType<DxfDBText>().Select(t => t.TextString)
            );
        }

        [Fact]
        public void ZoomExtentsPressedAtArcsSecondPoint_ZoomsAndTakesNoEndOption()
        {
            MainViewModel model = Opened();
            model.Execute("ARC");
            model.Execute("100,0");
            string prompt = model.Prompt;
            Assert.StartsWith("Specify second point of arc", prompt);
            MoveView(model);
            int before = model.History.Count;

            model.ZoomExtentsCommand.Execute(null);

            AssertAtTheExtents(model);
            Assert.Equal(prompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("Point or option keyword required"));
            Assert.Contains(model.History.Skip(before), l =>
                l.StartsWith("Resuming ARC command", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void ZoomExtentsPressedAtEraseSelection_ZoomsAndTheSelectionPromptStays()
        {
            MainViewModel model = Opened();
            model.Execute("ERASE");
            string prompt = model.Prompt;
            Assert.StartsWith("Select objects", prompt);
            MoveView(model);
            int before = model.History.Count;

            model.ZoomExtentsCommand.Execute(null);

            AssertAtTheExtents(model);
            Assert.Equal(prompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("Invalid selection"));
        }

        [Fact]
        public void ZoomExtentsPressedWithNoCommandRunning_IsZoomE()
        {
            MainViewModel model = Opened();
            MoveView(model);

            model.ZoomExtentsCommand.Execute(null);

            AssertAtTheExtents(model);
            Assert.False(model.IsCommandRunning);
        }

        // ---- M1: Pan, ID Point and Quick Calculator are transparent

        [Fact]
        public void PanPressedAtLinesNextPoint_RunsInsideTheLine_AndTheLinePromptComesBack()
        {
            MainViewModel model = Opened();
            model.Execute("LINE");
            model.Execute("0,500");
            string prompt = model.Prompt;
            Assert.StartsWith("Specify next point", prompt);
            int before = model.History.Count;

            model.PanCommand.Execute(null);

            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains("Press ESC or ENTER to exit", model.Prompt);
            model.Enter();

            Assert.Equal(prompt, model.Prompt);
            Assert.Contains(model.History.Skip(before), l =>
                l.StartsWith("Resuming LINE command", StringComparison.Ordinal)
            );
            model.Execute("100,500");
            model.Execute(string.Empty);
            DxfLine made = Assert.Single(model.Document.ModelSpace.Block.OfType<DxfLine>(), l =>
                Math.Abs(l.EndPoint.X - 100.0) < 1e-6 && Math.Abs(l.EndPoint.Y - 500.0) < 1e-6
            );
            Assert.Equal(0.0, made.StartPoint.X, 6);
        }

        [Fact]
        public void IdPointPressedAtLinesNextPoint_RunsInsideTheLine_AndTheLinePromptComesBack()
        {
            MainViewModel model = Opened();
            model.Execute("LINE");
            model.Execute("0,500");
            string prompt = model.Prompt;
            int before = model.History.Count;

            model.StartCommandCommand.Execute("ID");

            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains("Specify point", model.Prompt);
            model.Execute("5,5");

            Assert.Equal(prompt, model.Prompt);
            Assert.Contains(model.History.Skip(before), l =>
                l.StartsWith("Resuming LINE command", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void QuickCalculatorPressedAtLinesNextPoint_LeavesTheLineRunning()
        {
            MainViewModel model = Opened();
            model.Execute("LINE");
            model.Execute("0,500");
            string prompt = model.Prompt;
            int before = model.History.Count;

            model.StartCommandCommand.Execute("QUICKCALC");

            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void PanPressedAtTextsEnterText_StillEndsTheTextAndStartsPan_ForNoTransparentCommandTakesTextsPrompt()
        {
            MainViewModel model = Opened();
            model.Execute("TEXT");
            model.Execute("0,500");
            model.Execute("100");
            model.Execute("0");
            Assert.StartsWith("Enter text", model.Prompt);

            model.PanCommand.Execute(null);

            Assert.Contains("Press ESC or ENTER to exit", model.Prompt);
            Assert.Empty(model.Document.ModelSpace.Block.OfType<DxfDBText>());
        }

        [Fact]
        public void PanPressedWithNoCommandRunning_StartsPan()
        {
            MainViewModel model = Opened();

            model.PanCommand.Execute(null);

            Assert.Equal("PAN", model.Session.Current.Name);
            Assert.Contains("Press ESC or ENTER to exit", model.Prompt);
        }

        // ---- L2: the multileader and table style boxes show Standard where the drawing has no style

        [Fact]
        public void TheMultileaderAndTableStyleBoxes_ShowStandard_InADrawingWithNoSuchStyle()
        {
            MainViewModel model = Opened();

            Assert.Empty(model.MLeaderStyleNames);
            Assert.Equal("Standard", model.CurrentMLeaderStyle);
            Assert.Equal("Standard", Assert.Single(model.MLeaderStyleItems, i => i.IsCurrent).Name);
            Assert.Equal("Standard", model.CurrentTableStyle);
            Assert.Equal("Standard", Assert.Single(model.TableStyleItems, i => i.IsCurrent).Name);
        }

        [Fact]
        public void TheMultileaderAndTableStyleBoxes_ShowStandard_InADrawingWithNoNamedObjectsAtAll()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "plain.dxf"), "plain.dxf");

            Assert.Equal("Standard", model.CurrentMLeaderStyle);
            Assert.Equal("Standard", model.CurrentTableStyle);
            Assert.Equal("Standard", Assert.Single(model.MLeaderStyleItems, i => i.IsCurrent).Name);
            Assert.Equal("Standard", Assert.Single(model.TableStyleItems, i => i.IsCurrent).Name);
        }

        // ---- L5: an MLEADER ended by Esc leaves no undo step

        [Fact]
        public void AnMLeaderEndedByEscBeforeItsFirstPoint_LeavesAStepOfNoEditsAndNoStyle()
        {
            MainViewModel model = Opened();
            CadUndoStep before = model.Document.NextUndo;

            model.StartCommandCommand.Execute("MLEADER");
            Assert.StartsWith("Specify leader arrowhead location", model.Prompt);
            model.Escape();

            // The MLEADER that Esc ended is a step of no edits (AutoCAD 2021 makes one of every command).
            UndoSteps.AssertOnlyEmptyStepsSince(model.Document, before);
            Assert.Empty(model.MLeaderStyleNames);
        }

        [Fact]
        public void AnMLeaderMadeInADrawingWithNoStyle_StillGetsStandard_InTheStepOfTheLeader()
        {
            MainViewModel model = Opened();
            CadUndoStep before = model.Document.NextUndo;

            model.StartCommandCommand.Execute("MLEADER");
            model.Execute("0,500");
            model.Execute("300,800");

            // The text typed ends the command; an Enter after it would repeat MLEADER, whose step of no edits U then takes back first.
            model.Execute("note");
            Assert.False(model.IsCommandRunning);
            Assert.Equal(new[] { "Standard" }, model.MLeaderStyleNames);
            Assert.Single(model.Document.ModelSpace.Block.OfType<DxfMLeader>());
            Assert.True(model.Undo());
            Assert.Same(before, model.Document.NextUndo);
            Assert.Empty(model.Document.ModelSpace.Block.OfType<DxfMLeader>());
        }

        // ---- The controls of the window (drawn offscreen, no window shown)

        private void OnHome(Action<MainViewModel, RibbonStrip> check)
        {
            string file = _folder.Write("home-" + Guid.NewGuid().ToString("N") + ".dxf", TestFiles.Room(out _, out _));
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    // Registers the pack scheme, which the XAML of the controls is loaded through, with no Application running.
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel();
                    Assert.True(model.Open(file));
                    var workspace = new CadWorkspace { DataContext = model };
                    LetGoOfTheWindow(model);

                    try
                    {
                        Layout(workspace, 3200);
                        RibbonStrip strip = StripOf(workspace, model);
                        double around = 3200 - strip.ActualWidth;
                        Layout(workspace, Full + around);
                        Pump(workspace);
                        check(model, strip);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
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

        [Fact]
        public void TheMeasureButtonOfAFreshWindow_StartsMeasuregeomAtQuick_AsAutoCad2021sFirstItemDoes()
        {
            OnHome(
                (model, strip) =>
                {
                    ButtonBase measure = BodyControls(Panel(strip, "Utilities")).OfType<ButtonBase>().First();

                    Assert.Equal("MEASUREGEOM Quick", measure.CommandParameter);
                    Assert.Contains("Quick", (string)measure.ToolTip);
                    Press(measure);

                    Assert.Equal("MEASUREGEOM", model.Session.Current.Name);
                    Assert.StartsWith("Move cursor or [Distance/Radius/Angle/ARea/Volume/Quick", model.Prompt);
                    model.Escape();
                }
            );
        }

        [Fact]
        public void ThePlotStyleBoxTooltip_SaysWhatTheCodeDoes_ItIsGreyedAsByColorInADrawingPlottedByColour()
        {
            OnHome(
                (model, strip) =>
                {
                    RibbonPanel properties = Panel(strip, "Properties");
                    OpenSlideOut(properties);
                    ComboBox plotStyle = Assert.Single(SlideOutControls(properties).OfType<ComboBox>(), c =>
                        System.Windows.Automation.AutomationProperties.GetName(c) == "Plot Style"
                    );

                    Assert.False(plotStyle.IsEnabled);
                    string tip = (string)plotStyle.ToolTip;
                    Assert.DoesNotContain("colour-dependent", tip);
                    Assert.Contains("greyed as ByColor in a drawing plotted by colour", tip);
                }
            );
        }

        [Fact]
        public void TheMultileaderAndTableStyleBoxesOfTheWindow_ShowStandard_InADrawingWithNoSuchStyle()
        {
            OnHome(
                (model, strip) =>
                {
                    RibbonPanel annotation = Panel(strip, "Annotation");
                    OpenSlideOut(annotation);

                    foreach (string box in new[] { "Multileader Style", "Table Style" })
                    {
                        ComboBox combo = Assert.Single(SlideOutControls(annotation).OfType<ComboBox>(), c =>
                            System.Windows.Automation.AutomationProperties.GetName(c) == box
                        );

                        Assert.Equal("Standard", Assert.IsType<StyleBoxItemViewModel>(combo.SelectedItem).Name);
                    }
                }
            );
        }

        [Fact]
        public void TheMultiplePointsButton_PlacesEveryPointTyped_UntilEscEndsIt()
        {
            OnHome(
                (model, strip) =>
                {
                    RibbonPanel draw = Panel(strip, "Draw");
                    OpenSlideOut(draw);
                    ButtonBase multiple = Assert.Single(SlideOutControls(draw).OfType<ButtonBase>(), b =>
                        b.CommandParameter as string == "POINT"
                    );

                    Press(multiple);
                    model.Execute("10,500");
                    model.Execute("20,500");
                    model.Execute("30,500");

                    Assert.True(model.IsCommandRunning);
                    Assert.Equal(3, model.Document.ModelSpace.Block.OfType<DxfDBPoint>().Count());
                    Assert.StartsWith("Specify a point", model.Prompt);
                    model.Escape();
                    Assert.False(model.IsCommandRunning);
                    Assert.DoesNotContain(model.History, l =>
                        l.StartsWith("Unknown command", StringComparison.Ordinal)
                    );
                }
            );
        }

        // ---- Round two of the review

        [Fact]
        public void TheMultiplePointsCommand_IsEnabledOnceADrawingIsOpened_AndAgainAfterTheLastIsClosed()
        {
            var model = new MainViewModel();
            ICommand repeated = model.StartRepeatedCommand;
            bool lastEnabled = false;
            int raised = 0;
            repeated.CanExecuteChanged += (s, e) =>
            {
                raised++;
                lastEnabled = repeated.CanExecute("POINT");
            };
            Assert.False(repeated.CanExecute("POINT"));

            Assert.True(model.Open(_folder.Write("a.dxf", TestFiles.Room(out _, out _))));

            Assert.True(raised > 0);
            Assert.True(lastEnabled);

            Assert.True(model.CloseDocument());
            raised = 0;
            Assert.False(repeated.CanExecute("POINT"));
            Assert.True(model.Open(_folder.Write("b.dxf", TestFiles.Room(out _, out _))));

            Assert.True(raised > 0);
            Assert.True(lastEnabled);
        }

        [Fact]
        public void ZoomExtentsPressedAtZoomsOwnPrompt_AnswersItWithE()
        {
            MainViewModel model = Opened();
            model.Execute("ZOOM");
            Assert.StartsWith("Specify corner of window", model.Prompt);
            MoveView(model);

            model.ZoomExtentsCommand.Execute(null);

            AssertAtTheExtents(model);
            Assert.False(model.IsCommandRunning);
        }

        [Fact]
        public void ZoomExtentsPressedAtTextsEnterTextThenEsc_LeavesAStepOfNoEdits()
        {
            MainViewModel model = Opened();
            model.Execute("TEXT");
            model.Execute("0,500");

            // The drawing's own text height, 2.5: a height typed that differs sets TEXTSIZE, a step of the command's own.
            model.Execute("2.5");
            model.Execute("0");
            MoveView(model);
            CadUndoStep before = model.Document.NextUndo;

            model.ZoomExtentsCommand.Execute(null);
            AssertAtTheExtents(model);
            model.Escape();
            UndoSteps.AssertOnlyEmptyStepsSince(model.Document, before);
            AssertAtTheExtents(model);
        }

        [Fact]
        public void AButtonPressedWhileADrawingOpens_SaysItIsNotRunOnce()
        {
            OnWindowThread(() =>
            {
                string other = _folder.Write("other.dxf", TestFiles.Room(out _, out _));
                string room = _folder.Write("room2.dxf", TestFiles.Room(out _, out _));
                var model = new MainViewModel();
                Assert.True(model.Open(other));
                model.Execute("LINE");
                model.Execute("0,500");
                Task<bool> opened = model.OpenAsync(room);
                Assert.True(model.IsOpening);
                int before = model.History.Count;

                model.StartCommandCommand.Execute("PAN");
                model.ZoomExtentsCommand.Execute(null);

                string[] said = model.History.Skip(before).Where(l => l.Contains("not run:")).ToArray();
                Assert.Equal(2, said.Length);
                Assert.StartsWith("PAN not run:", said[0]);
                Assert.StartsWith("ZOOM E not run:", said[1]);
                Assert.True(model.Session.IsRunning);

                model.CancelOpeningCommand.Execute(null);
                var frame = new DispatcherFrame();
                opened.ContinueWith(_ => frame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
                Dispatcher.PushFrame(frame);
            });
        }

        private static void OnWindowThread(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }
    }
}
