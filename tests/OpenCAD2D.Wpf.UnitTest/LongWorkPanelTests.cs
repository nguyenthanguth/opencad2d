using System;
using System.IO.Packaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The panel of a long work over the canvas (design LongWork): shown after a second in the place of the status bar's meter,
    /// with its count and "Press Esc to cancel", then "Cancelling…", and held half a second at least.
    /// </summary>
    public class LongWorkPanelTests
    {
        [Fact]
        public void AWorkThatCanBeStopped_IsShownOverTheCanvasAfterOneSecond()
        {
            OnWindowThread(
                (model, workspace) =>
                {
                    int now = 0;
                    model.Progress.Clock = () => now;
                    var panel = (FrameworkElement)workspace.FindName("LongWorkPanel");

                    CadProgressMeter work = model.Progress.Start("Deleting duplicate objects", "objects", true);
                    work.SetLimit(31000);
                    work.Advance(12400);
                    model.UpdateLongWork();
                    Assert.False(model.IsLongWorkShown);
                    Assert.True(model.IsProgressShown);

                    now = 999;
                    model.UpdateLongWork();
                    Assert.False(model.IsLongWorkShown);

                    now = 1000;
                    model.UpdateLongWork();
                    Layout(workspace);
                    Assert.True(model.IsLongWorkShown);
                    Assert.False(model.IsProgressShown);
                    Assert.Equal(Visibility.Visible, panel.Visibility);
                    Assert.Equal("Deleting duplicate objects", model.LongWorkLabel);
                    Assert.Equal("40 %", model.LongWorkPercentText);
                    Assert.Equal("12 400 of 31 000 objects", model.LongWorkCountText);
                    Assert.Equal("Press Esc to cancel", model.LongWorkHint);
                    Assert.Equal(420.0, panel.ActualWidth, 3);

                    work.Advance(1860);
                    work.Cancel();
                    Layout(workspace);
                    Assert.True(model.IsLongWorkCancelling);
                    Assert.Equal("Cancelling…", model.LongWorkHint);

                    work.Stop();
                    Layout(workspace);
                    Assert.True(model.IsLongWorkShown);
                    now = 1499;
                    model.UpdateLongWork();
                    Assert.True(model.IsLongWorkShown);
                    now = 1500;
                    model.UpdateLongWork();
                    Layout(workspace);
                    Assert.False(model.IsLongWorkShown);
                    Assert.Equal(Visibility.Collapsed, panel.Visibility);
                }
            );
        }

        [Fact]
        public void AWorkOfUnknownAmountCounts_AndOneThatCannotBeStoppedKeepsToTheStatusBar()
        {
            OnWindowThread(
                (model, workspace) =>
                {
                    int now = 0;
                    model.Progress.Clock = () => now;

                    using (model.Progress.Start("Saving plan.dwg"))
                    {
                        now = 5000;
                        model.UpdateLongWork();
                        Assert.False(model.IsLongWorkShown);
                        Assert.True(model.IsProgressShown);
                    }

                    using CadProgressMeter work = model.Progress.Start("Auditing Plan.dwg", "objects", true);

                    for (int i = 0; i < 8214; i++)
                    {
                        work.MeterProgress();
                    }

                    now = 6000;
                    model.UpdateLongWork();
                    Layout(workspace);
                    Assert.True(model.IsLongWorkShown);
                    Assert.True(model.IsLongWorkIndeterminate);
                    Assert.Equal(string.Empty, model.LongWorkPercentText);
                    Assert.Equal("8 214 objects", model.LongWorkCountText);
                }
            );
        }

        [Fact]
        public void AuditReadOffTheWindowsThread_IsStoppedByEsc()
        {
            OnWindowThread(
                (model, workspace) =>
                {
                    int ran = 0;
                    model.RunStoppable = (work, progress) =>
                    {
                        ran++;
                        using var stop = new System.Threading.CancellationTokenSource();
                        stop.Cancel();
                        work(progress, stop.Token);
                    };

                    model.Session.Feed("AUDIT");
                    model.Session.Feed("Y");

                    Assert.Equal(1, ran);
                    Assert.False(model.Session.IsRunning);
                    Assert.Contains("*Cancel*", model.Session.History);
                    Assert.DoesNotContain(model.Session.History, l =>
                        l.StartsWith("Total errors", StringComparison.Ordinal)
                    );
                    Assert.False(model.IsPublishing);
                    Assert.False(model.Progress.IsBusy);
                }
            );
        }

        [Fact]
        public void WhileAWorkOfTheWindowsThreadIsDrawn_WhatIsPostedToItWaits_AsDuringASave()
        {
            OnWindowThread(
                (model, workspace) =>
                {
                    int now = 0;
                    model.Progress.Clock = () => now;
                    model.RepaintsProgress = true;
                    using CadProgressMeter work = model.Progress.Start("Purging unused objects", "objects", true);
                    now = 1500;

                    // What the Remote channel, a second start of the app or the taskbar's Close sends meanwhile.
                    bool? held = null;
                    bool? closed = null;
                    Dispatcher.CurrentDispatcher.BeginInvoke(
                        new Action(() =>
                        {
                            held = model.IsSaving;
                            closed = model.ConfirmExit();
                        })
                    );

                    // Moved, not polled: the meter draws the window here.
                    work.SetLimit(100);

                    Assert.True(held);
                    Assert.False(closed);
                    Assert.False(model.IsSaving);
                    Assert.NotNull(model.Session);
                }
            );
        }

        [Theory]
        [InlineData("STLOUTRUN")]
        [InlineData("PDFIMPORTRUN")]
        [InlineData("ETRANSMITRUN")]
        public void AWorkOffTheWindowsThread_CanBeStopped_AndHoldsTheDrawingOpen(string what)
        {
            OnWindowThread(
                (model, workspace) =>
                {
                    bool canCancel = false;
                    bool? closed = null;
                    bool stopHeard = false;
                    model.RunStoppable = (work, progress) =>
                    {
                        var meter = (CadProgressMeter)progress;
                        canCancel = meter.CanCancel;
                        closed = model.ConfirmExit();
                        using var stop = new System.Threading.CancellationTokenSource();
                        stop.Cancel();
                        work(progress, stop.Token);
                        stopHeard = meter.IsCancelRequested;
                    };
                    Action<IProgress<double>, System.Threading.CancellationToken> part = (share, stop) => { };

                    Assert.True(model.Session.Request(what, model.Session.Document, part));

                    Assert.True(canCancel);
                    Assert.True(stopHeard);
                    Assert.False(closed);
                    Assert.False(model.IsSaving);
                }
            );
        }

        private static void Layout(FrameworkElement element)
        {
            element.Measure(new Size(1600, 900));
            element.Arrange(new Rect(0, 0, 1600, 900));
            element.UpdateLayout();
        }

        private static void OnWindowThread(Action<MainViewModel, CadWorkspace> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using var folder = new TestFolder();
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel();
                    Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
                    var workspace = new CadWorkspace { DataContext = model };

                    try
                    {
                        Layout(workspace);
                        test(model, workspace);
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
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.True(failure == null, failure?.ToString());
        }
    }
}
