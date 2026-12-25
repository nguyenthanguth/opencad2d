using System;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Shift+Space selection cycling, as AutoCAD 2021: it is taken with the keyboard on the command line, at the Command
    /// prompt and at "Select objects:", each click at one place taking the next object there, and PICKADD 0 replaces.
    /// </summary>
    public class ShiftSpaceCyclingTests
    {
        // Two lines crossing at (50, 50) and a third apart.
        private static void OnDrawing(Action<MainViewModel> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;

                    using (var folder = new TestFolder())
                    {
                        var database = new DxfDatabase("AC1027");
                        database.ModelSpace.AppendEntity(
                            new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0))
                        );
                        database.ModelSpace.AppendEntity(
                            new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(100, 0, 0))
                        );
                        database.ModelSpace.AppendEntity(
                            new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(200, 100, 0))
                        );
                        var model = new MainViewModel();
                        Assert.True(model.Open(folder.Write("cross.dxf", database)));
                        model.Document.SelectionCycling = 1;
                        test(model);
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

        private static void OnCanvas(Action<MainViewModel, CadCanvas> test) =>
            OnDrawing(model =>
            {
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
                test(model, canvas);
                canvas.Dispose();
            });

        private static void Click(CadCanvas canvas, double x, double y)
        {
            Point at = CanvasMouseTests.At(canvas, x, y);
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, at);
            CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, at);
            CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, at);
        }

        private static string[] Selected(MainViewModel model) => model.Document.Selection.Handles.ToArray();

        [Fact]
        public void AtSelectObjects_EachClickTakesTheNextObjectInPlaceOfTheLast()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    string[] under = model.Document.GetPickIndex(model.Space).Pick(50, 50, 1).ToArray();

                    // The line of the two that the crossing erases after a number of clicks with cycling armed.
                    string Erased(int clicks)
                    {
                        model.Session.Start("ERASE");
                        canvas.ArmCycling();

                        for (int i = 0; i < clicks; i++)
                        {
                            Click(canvas, 50, 50);
                        }

                        model.Session.Feed(string.Empty);
                        Assert.False(model.Session.IsRunning);
                        string erased = Assert.Single(under, handle => model.Document.FindEntity(handle) == null);
                        model.Session.Start("U");
                        canvas.Cancel();
                        return erased;
                    }

                    // The second click takes the other line in place of the first.
                    Assert.NotEqual(Erased(1), Erased(2));
                }
            );
        }

        [Fact]
        public void AtTheCommandPrompt_WithPickAddZero_TheClickReplacesTheSelection()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.Document.PickAdd = 0;
                    Click(canvas, 200, 50);
                    string third = Assert.Single(Selected(model));

                    canvas.ArmCycling();
                    Click(canvas, 50, 50);
                    string first = Assert.Single(Selected(model));
                    Click(canvas, 50, 50);
                    string second = Assert.Single(Selected(model));

                    Assert.NotEqual(first, second);
                    Assert.NotEqual(third, first);
                    Assert.NotEqual(third, second);
                    Assert.True(canvas.IsCyclingArmed);
                }
            );
        }

        [Fact]
        public void WhatWasSelectedBefore_Stays_ThroughCyclingAndAClickElsewhere()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    // One of the two that cross, selected by itself before cycling.
                    Click(canvas, 20, 20);
                    string before = Assert.Single(Selected(model));
                    canvas.ArmCycling();

                    for (int i = 0; i < 4; i++)
                    {
                        Click(canvas, 50, 50);
                        Assert.Contains(before, Selected(model));
                    }

                    // A click elsewhere starts over: what the cycling took stays taken.
                    Click(canvas, 50, 50);
                    string[] held = Selected(model);
                    Assert.Equal(2, held.Length);
                    Click(canvas, 200, 50);
                    Assert.Equal(3, Selected(model).Length);
                }
            );
        }

        [Fact]
        public void AtSelectObjects_AClickElsewhere_KeepsWhatTheCyclingTook()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.Session.Start("ERASE");
                    canvas.ArmCycling();
                    Click(canvas, 50, 50);
                    Click(canvas, 200, 50);

                    Assert.Equal(2, model.Session.Gathering.Count);
                }
            );
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ShiftSpaceOnTheEmptyCommandLine_ArmsCycling_AndEndsNoPrompt(bool selecting)
        {
            OnDrawing(model =>
            {
                var workspace = new CadWorkspace { DataContext = model, KeysHeld = () => ModifierKeys.Shift };

                using (
                    var source = new HwndSource(
                        new HwndSourceParameters("ShiftSpaceCyclingTests")
                        {
                            ParentWindow = new IntPtr(-3),
                            WindowStyle = 0,
                            Width = 1600,
                            Height = 960,
                        }
                    )
                    {
                        RootVisual = workspace,
                    }
                )
                {
                    Layout(workspace, 1600);
                    LetGoOfTheRequests(model);

                    if (selecting)
                    {
                        model.Session.Start("ERASE");
                    }

                    workspace.CommandBox.Focus();
                    Assert.Same(workspace.CommandBox, Keyboard.FocusedElement);
                    string last = model.Session.LastCommandName;

                    var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Space)
                    {
                        RoutedEvent = Keyboard.PreviewKeyDownEvent,
                    };
                    workspace.CommandBox.RaiseEvent(args);

                    Assert.True(args.Handled);
                    Assert.Equal(selecting, model.Session.IsRunning);
                    Assert.Equal(last, model.Session.LastCommandName);
                    Assert.True(workspace.CanvasView.IsCyclingArmed);
                }
            });
        }
    }
}
