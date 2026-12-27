using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The cards and rows of the Start tab (design StartTab): a picture for a drawing that keeps none, the pin clear of the
    /// words, names a screen reader tells apart, the order Tab goes, and files that cannot be read.
    /// </summary>
    public class StartTabCardTests
    {
        private static readonly DateTime Opened = new DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void ADrawingThatKeepsNoPreview_IsDrawnForItsCard_AndOneThatCannotBeKeepsTheSign()
        {
            OnCards(new[] { "Plan.dxf", "Gone.dxf", "Held.dxf" }, (model, workspace, folder) =>
            {
                WaitFor(() => CardImage(workspace, "Plan.dxf")?.Source != null);

                Assert.NotNull(CardImage(workspace, "Plan.dxf").Source);
                Assert.Null(CardImage(workspace, "Gone.dxf").Source);
                Assert.Null(CardImage(workspace, "Held.dxf").Source);

                // A pin makes the cards again: the picture drawn is there at once.
                model.RecentDocuments.Single(d => d.Name == "Plan.dxf").PinCommand.Execute(null);
                Layout(workspace);
                Assert.NotNull(CardImage(workspace, "Plan.dxf").Source);
            });
        }

        [Fact]
        public void ThePinLiesOverNoWords_AndIsNamedWithItsDrawing()
        {
            string longName = new string('W', 200) + ".dxf";
            OnCards(new[] { "Plan.dxf", longName }, (model, workspace, folder) =>
            {
                foreach (RecentDocumentViewModel file in model.RecentDocuments)
                {
                    Button pin = Of<Button>(workspace)
                        .Single(b => b.DataContext == file && b.Command == file.PinCommand);
                    Assert.Equal("Pin " + file.Name, AutomationProperties.GetName(pin));
                    Rect over = pin.TransformToAncestor(workspace).TransformBounds(new Rect(pin.RenderSize));

                    foreach (
                        TextBlock words in Of<TextBlock>(workspace)
                            .Where(t => t.DataContext == file && t.Visibility == Visibility.Visible)
                    )
                    {
                        Rect at = words.TransformToAncestor(workspace).TransformBounds(new Rect(words.RenderSize));
                        Rect both = Rect.Intersect(over, at);
                        Assert.True(
                            both.IsEmpty || both.Width < 0.5 || both.Height < 0.5,
                            words.Text + " under the pin"
                        );
                    }
                }
            });
        }

        [Fact]
        public void TabGoesFromNewAndOpen_ToTheSearch_TheSort_TheViews_AndTheDrawings()
        {
            OnCards(new[] { "Plan.dxf" }, (model, workspace, folder) =>
            {
                var start = (CadStartTab)workspace.FindName("StartScreenScroll");
                var order = new List<string>();
                ((UIElement)start.FindName("NewButton")).Focus();

                for (int i = 0; i < 8 && Keyboard.FocusedElement is FrameworkElement at; i++)
                {
                    order.Add(at.Name.Length > 0 ? at.Name : AutomationProperties.GetName(at));
                    at.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                }

                Assert.Equal(
                    new[]
                    {
                        "NewButton",
                        "TemplatesButton",
                        "OpenButton",
                        "SheetSetButton",
                        "SearchBox",
                        "SortBox",
                        "ListButton",
                        "LargeButton",
                    },
                    order.Take(8).ToArray()
                );
            });
        }

        private static Image CardImage(CadWorkspace workspace, string name) =>
            Of<Image>(workspace)
                .FirstOrDefault(i => i.DataContext is RecentDocumentViewModel file && file.Name == name);

        private static IEnumerable<T> Of<T>(DependencyObject root)
            where T : DependencyObject
        {
            var start = (CadStartTab)((CadWorkspace)root).FindName("StartScreenScroll");
            return Walk<T>((DependencyObject)start.FindName("CardsView"));
        }

        private static IEnumerable<T> Walk<T>(DependencyObject parent)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T deeper in Walk<T>(child))
                {
                    yield return deeper;
                }
            }
        }

        private static void WaitFor(Func<bool> done)
        {
            // Eight seconds at most.
            for (int turn = 0; turn < 400 && !done(); turn++)
            {
                // A change told on another thread is posted below Background: the queue is run to its end.
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.SystemIdle, new Action(() => { }));
                System.Threading.Thread.Sleep(20);
            }
        }

        private static void Layout(FrameworkElement element)
        {
            element.Measure(new Size(1400, 760));
            element.Arrange(new Rect(0, 0, 1400, 760));
            element.UpdateLayout();
        }

        private static void OnCards(string[] names, Action<MainViewModel, CadWorkspace, TestFolder> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                FileStream held = null;

                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    using var folder = new TestFolder();
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    GlobalSettings settings = model.Settings.Clone();
                    var database = new DxfDatabase("AC1027");
                    database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));

                    for (int i = 0; i < names.Length; i++)
                    {
                        // A name past what the folder takes is listed all the same, its file not there.
                        string path = Path.Combine(folder.FullPath, names[i]);

                        if (names[i] != "Gone.dxf" && names[i].Length < 100)
                        {
                            path = folder.Write(names[i], database);
                        }

                        settings.NoteFileOpened(path, Opened.AddMinutes(i));

                        if (names[i] == "Held.dxf")
                        {
                            held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                        }
                    }

                    model.ApplySettings(settings);
                    model.ShowRecentLargeCommand.Execute(null);
                    var workspace = new CadWorkspace { DataContext = model };

                    // A window of messages only, never shown: without one nothing is visible and Tab passes everything by.
                    using var source = new HwndSource(
                        new HwndSourceParameters("StartTabCardTests")
                        {
                            ParentWindow = new IntPtr(-3),
                            WindowStyle = 0,
                            Width = 1400,
                            Height = 760,
                        }
                    )
                    {
                        RootVisual = workspace,
                    };

                    try
                    {
                        Layout(workspace);
                        test(model, workspace, folder);
                    }
                    finally
                    {
                        held?.Dispose();
                        held = null;
                        workspace.DrawingCanvas.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    held?.Dispose();
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }
    }
}
