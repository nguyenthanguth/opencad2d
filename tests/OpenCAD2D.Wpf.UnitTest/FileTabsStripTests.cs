using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The strip of file tabs under the mouse and the keys, and the drawings behind it, with no window shown.</summary>
    public sealed class FileTabsStripTests
    {
        private static void OnSta(Action work)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    work();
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

            if (failure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        private static DxfDatabase Line()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));
            return db;
        }

        private static MainViewModel Open(params string[] names)
        {
            var model = new MainViewModel();

            foreach (string name in names)
            {
                model.OpenDocument(CadDocument.From(Line(), name));
            }

            return model;
        }

        private static string[] Many(int count) =>
            Enumerable.Range(1, count).Select(i => "Drawing number " + i.ToString("00") + ".dxf").ToArray();

        private static FileTabViewModel[] Drawings(MainViewModel model) =>
            model.FileTabs.Where(t => !t.IsStart).ToArray();

        private static CadFileTabStrip Strip(MainViewModel model, double width = 500)
        {
            var strip = new CadFileTabStrip { DataContext = model };
            Lay(strip, width);
            return strip;
        }

        private static void Lay(FrameworkElement element, double width = 500)
        {
            element.Measure(new Size(width, 28));
            element.Arrange(new Rect(0, 0, width, 28));
            element.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            element.UpdateLayout();
        }

        private static IEnumerable<T> Below<T>(DependencyObject root)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T deeper in Below<T>(child))
                {
                    yield return deeper;
                }
            }
        }

        private static FrameworkElement Container(CadFileTabStrip strip, FileTabViewModel tab) =>
            (FrameworkElement)((ItemsControl)strip.FindName("Tabs")).ItemContainerGenerator.ContainerFromItem(tab);

        private static double LeftOf(CadFileTabStrip strip, FileTabViewModel tab) =>
            Container(strip, tab).TranslatePoint(new Point(), (ItemsControl)strip.FindName("Tabs")).X;

        private static TextBlock Words(CadFileTabStrip strip, FileTabViewModel tab) =>
            Below<TextBlock>(Container(strip, tab)).Single(t => t.Text == tab.Label);

        private static Button Cross(CadFileTabStrip strip, FileTabViewModel tab) =>
            Below<Button>(Container(strip, tab)).Single(b => (b.Tag as string) == "FileTabCross");

        private static void Down(UIElement on, MouseButton button) =>
            on.RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button) { RoutedEvent = Mouse.PreviewMouseDownEvent }
            );

        private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        // ---- The mouse

        [Fact]
        public void APressShowsTheDrawing_AndTheMiddleButtonClosesItWhereverItIsOnTheTab() =>
            OnSta(() =>
            {
                MainViewModel model = Open("a.dxf", "b.dxf", "c.dxf");
                CadFileTabStrip strip = Strip(model);

                Down(Words(strip, Drawings(model)[0]), MouseButton.Left);
                Assert.Equal("a.dxf", model.Title);

                Lay(strip);
                Down(Words(strip, Drawings(model)[1]), MouseButton.Middle);
                Assert.Equal(new[] { "a.dxf", "c.dxf" }, Drawings(model).Select(t => t.Name));
                Assert.Equal("a.dxf", model.Title);

                Lay(strip);
                Down(Words(strip, model.FileTabs[0]), MouseButton.Middle);
                Assert.Equal(2, Drawings(model).Length);
            });

        [Fact]
        public void TheCrossOfAChangedDrawingAsks_AndCancelKeepsIt() =>
            OnSta(() =>
            {
                MainViewModel model = Open("a.dxf", "b.dxf");
                model.Execute("LINE 0,0 10,10 ");
                var asked = new List<CadDocument>();
                var answer = CadSaveChoice.Cancel;
                model.AskSaveChanges = d =>
                {
                    asked.Add(d);
                    return answer;
                };
                CadFileTabStrip strip = Strip(model);
                CadDocument b = model.Document;

                Click(Cross(strip, Drawings(model)[1]));

                Assert.Same(b, Assert.Single(asked));
                Assert.Equal(2, Drawings(model).Length);
                Assert.Same(b, model.Document);

                answer = CadSaveChoice.DontSave;
                Lay(strip);
                Click(Cross(strip, Drawings(model)[1]));
                Assert.Equal(new[] { "a.dxf" }, Drawings(model).Select(t => t.Name));
            });

        [Theory]
        [InlineData("Close All")]
        [InlineData("Close All Other Drawings")]
        public void CloseAllFromATab_KeepsTheDrawingThatRefuses_AndTheTabsAgree(string item) =>
            OnSta(() =>
            {
                MainViewModel model = Open("a.dxf", "b.dxf", "c.dxf");
                model.Execute("LINE 0,0 10,10 ");
                model.AskSaveChanges = d => CadSaveChoice.Cancel;
                model.AskSaveAll = d => CadSaveChoice.Cancel;
                model.ShowStart();

                model.TabMenu(Drawings(model)[0]).Single(i => i.Header == item).Command.Execute(null);

                Assert.Contains("c.dxf*", model.FileTabs.Select(t => t.Label));
                Assert.Equal(model.RemoteDocuments().Count, Drawings(model).Length);
                Assert.True(model.IsStartShown);
            });

        [Fact]
        public void ADropAmongTabsThatOverflowLandsBesideTheOnesShown() =>
            OnSta(() =>
            {
                MainViewModel model = Open(Many(10));
                model.ActivateTab(Drawings(model)[0]);
                CadFileTabStrip strip = Strip(model);
                FileTabViewModel[] tabs = Drawings(model);
                int shown = tabs.Count(t => LeftOf(strip, t) > -1000);
                Assert.InRange(shown, 2, 6);

                // Past the last tab shown: just after it, not at the end of those that do not show.
                Assert.Equal(shown - 1, strip.DropPlace(tabs[0], 5000));
                Assert.Equal(0, strip.DropPlace(tabs[1], 0));

                strip.DrawDrag(tabs[0], 5000);
                Rectangle mark = ((Canvas)strip.FindName("Overlay")).Children.OfType<Rectangle>().Single();
                Assert.InRange(Canvas.GetLeft(mark), 0, 500);

                // The other end of the list shown: those before stay before.
                model.ActivateTab(tabs[9]);
                Lay(strip);
                Assert.True(LeftOf(strip, tabs[9]) > -1000, "The drawing shown is not among the tabs shown.");
                Assert.True(LeftOf(strip, tabs[0]) < -1000);
                int first = 10 - tabs.Count(t => LeftOf(strip, t) > -1000);
                Assert.Equal(first, strip.DropPlace(tabs[9], 0));
                Assert.Equal(9, strip.DropPlace(tabs[first], 5000));
            });

        [Fact]
        public void RestingOnATabWaits400Milliseconds_AndAPressCallsItOff() =>
            OnSta(() =>
            {
                MainViewModel model = Open("a.dxf", "b.dxf");
                CadFileTabStrip strip = Strip(model);
                var timer = (DispatcherTimer)
                    typeof(CadFileTabStrip)
                        .GetField("_hover", BindingFlags.Instance | BindingFlags.NonPublic)
                        .GetValue(strip);
                MethodInfo rest = typeof(CadFileTabStrip).GetMethod(
                    "Rest",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                Assert.Equal(400, timer.Interval.TotalMilliseconds);

                rest.Invoke(strip, new object[] { Drawings(model)[0] });
                Assert.True(timer.IsEnabled);
                Down(Words(strip, Drawings(model)[0]), MouseButton.Left);
                Assert.False(timer.IsEnabled);

                rest.Invoke(strip, new object[] { model.FileTabs[0] });
                Assert.False(timer.IsEnabled);
            });

        [Fact]
        public void Filetabpreview0ListsTheSpacesByNameAndDrawsNothing() =>
            OnSta(() =>
            {
                MainViewModel model = Open("a.dxf");
                model.Session.Editor.SetVariable("FILETABPREVIEW", 0);

                FrameworkElement content = Strip(model).PreviewContent(Drawings(model)[0]);
                content.Measure(new Size(800, 600));
                content.Arrange(new Rect(content.DesiredSize));
                content.UpdateLayout();

                var preview = (FileTabPreviewViewModel)((ContentControl)content).Content;
                Assert.False(preview.HasPictures);
                Assert.All(preview.Spaces, s => Assert.Null(s.Picture));
                Assert.Contains("Model", Below<TextBlock>(content).Select(t => t.Text));
                // A screen reader hears the space, not an unnamed button.
                Assert.Equal(
                    preview.Spaces.Select(s => s.Name),
                    Below<Button>(content)
                        .Where(b => b.DataContext is FileTabSpaceViewModel)
                        .Select(AutomationProperties.GetName)
                );
                Assert.All(Below<Border>(content).Where(b => b.Name == "Sheet"), b =>
                    Assert.Equal(Visibility.Collapsed, b.Visibility)
                );
            });

        [Fact]
        public void ASecondRestBeforeThePicturesAreDrawnStartsNoSecondDrawing() =>
            OnSta(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                MainViewModel model = Open("a.dxf");
                FileTabViewModel a = Drawings(model)[0];

                FileTabPreviewViewModel first = model.TabPreview(a);
                var drawing = model.TabPicturesDrawn;
                FileTabPreviewViewModel second = model.TabPreview(a);

                Assert.Same(drawing, model.TabPicturesDrawn);
                DateTime end = DateTime.UtcNow.AddSeconds(30);

                while (!drawing.IsCompleted)
                {
                    Assert.True(DateTime.UtcNow < end);
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Thread.Sleep(5);
                }

                Assert.All(first.Spaces.Concat(second.Spaces), s => Assert.NotNull(s.Picture));
            });

        [Fact]
        public void TheCrossSaysCloseAndTheName() =>
            OnSta(() =>
            {
                MainViewModel model = Open("a.dxf");

                Assert.Equal("Close a.dxf", AutomationProperties.GetName(Cross(Strip(model), Drawings(model)[0])));
            });

        // ---- The keys

        [Theory]
        [InlineData(Key.Tab, false)]
        [InlineData(Key.Tab, true)]
        [InlineData(Key.F6, false)]
        public void CtrlTabAndCtrlF6StepThroughTheDrawings_WithACommandRunningAndTheCommandLineHeld(
            Key key,
            bool shift
        ) =>
            OnSta(() =>
            {
                MainViewModel model = Open("a.dxf", "b.dxf", "c.dxf");
                model.ActivateTab(Drawings(model)[1]);
                model.Execute("LINE");
                model.Execute("0,0");
                OnWorkspace(model, (workspace, source) =>
                {
                    ((TextBox)workspace.FindName("CommandBox")).Focus();
                    workspace.KeysHeld = () => ModifierKeys.Control | (shift ? ModifierKeys.Shift : ModifierKeys.None);

                    Assert.True(Press(workspace, source, key));
                    Assert.Equal(shift ? "a.dxf" : "c.dxf", model.Title);
                    Assert.False(model.IsCommandRunning);

                    model.ActivateTab(Drawings(model)[1]);
                    Assert.True(model.IsCommandRunning);
                });
            });

        [Fact]
        public void CtrlTabInTheMtextEditorKeepsTheWordsAndSwitches() =>
            OnSta(() =>
            {
                MainViewModel model = Open("a.dxf", "b.dxf");
                CadDocument b = model.Document;
                model.Execute("MTEXT");
                model.Execute("0,0");
                model.Execute("200,100");
                OnWorkspace(model, (workspace, source) =>
                {
                    Assert.NotNull(model.TextEditor);
                    model.TextEditor.Editor.Type("Kept words");
                    workspace.KeysHeld = () => ModifierKeys.Control;

                    Assert.True(Press(workspace, source, Key.Tab));

                    Assert.Equal("a.dxf", model.Title);
                    Assert.Contains("Kept words", b.ModelSpace.Block.OfType<DxfMText>().Single().Text);
                });
            });

        private static bool Press(CadWorkspace workspace, HwndSource source, Key key)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            };
            workspace.RaiseEvent(args);
            return args.Handled;
        }

        private static void OnWorkspace(MainViewModel model, Action<CadWorkspace, HwndSource> check)
        {
            var workspace = new CadWorkspace { DataContext = model };

            using (var source = new HwndSource(new HwndSourceParameters("strip") { WindowStyle = 0 }))
            {
                try
                {
                    workspace.Measure(new Size(1400, 700));
                    workspace.Arrange(new Rect(0, 0, 1400, 700));
                    workspace.UpdateLayout();
                    check(workspace, source);
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            }
        }

        // ---- With Start in front

        [Fact]
        public void TheStripTurnedOffInOptionsWhileStartIsShown_ShowsADrawing()
        {
            MainViewModel model = Open("a.dxf", "b.dxf");
            model.ShowStart();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            dialog.Tabs.Single(t => t.Name == "Display").Rows.Single(r => r.Label == "Display File Tabs").IsOn = false;

            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.False(model.IsStartShown);
            Assert.Equal("b.dxf", model.Title);
        }

        [Fact]
        public void Startmode0SetWhileStartIsShown_ShowsADrawing()
        {
            MainViewModel model = Open("a.dxf", "b.dxf");
            // As a plugin does it, through a drawing that is not shown: the Start tab takes no variable typed.
            var editor = model.Session.Editor;
            model.ShowStart();

            editor.SetVariable("STARTMODE", 0);

            Assert.False(model.IsStartShown);
            Assert.Equal(new[] { "a.dxf", "b.dxf" }, model.FileTabs.Select(t => t.Name));
        }

        [Fact]
        public void StartAndBackLeavesTheDrawingAsItWas()
        {
            MainViewModel model = Open("a.dxf", "b.dxf");
            model.SetCanvasSize(1000, 600);
            model.Execute("ZOOM 3X");
            double zoom = model.View.PixelsPerUnit;
            model.Execute("LAYOUT");
            model.Execute("S");
            model.Execute("Layout1");
            string line = model.Document.ModelSpace.Block.OfType<DxfLine>().Single().Handle;
            model.ActivateTab(model.FileTabs[0]);
            model.ActivateTab(Drawings(model)[1]);
            Assert.Equal("Layout1", model.Space.Name);

            model.Execute("LAYOUT");
            model.Execute("S");
            model.Execute("Model");
            Assert.True(model.IsModelSpace);
            Assert.Equal(zoom, model.View.PixelsPerUnit, 9);
            model.Document.Selection.Set(new[] { line });
            model.ShowStart();
            model.ActivateTab(Drawings(model)[1]);
            Assert.Equal(new[] { line }, model.Document.Selection.Handles);

            model.Document.Selection.Clear();
            model.Execute("(setq p (getpoint \"\\nWhere: \"))");
            string prompt = model.Prompt;
            model.ShowStart();
            Assert.Null(model.Document);
            model.ActivateTab(Drawings(model)[1]);
            Assert.Equal(prompt, model.Prompt);
            model.Execute("5,5");
            model.Execute("!p");
            Assert.Contains(model.History, h => h.Contains("5.0 5.0"));
        }

        [Fact]
        public void StartAndBackKeepsAViewportInUseAndTheBlockEditor()
        {
            MainViewModel model = Open("a.dxf", "b.dxf");
            CadDocument a = model.RemoteDocuments()[0];
            model.ActivateTab(Drawings(model)[0]);
            Assert.Same(a, model.Document);
            model.Execute("LAYOUT");
            model.Execute("S");
            model.Execute("Layout1");
            model.Execute("MVIEW");
            model.Execute("10,10");
            model.Execute("100,100");
            model.Execute("MSPACE");
            Assert.NotNull(a.ActiveViewport);
            var viewport = a.ActiveViewport;
            string prompt = model.Prompt;

            model.ShowStart();
            model.ActivateTab(Drawings(model)[0]);

            Assert.Equal("Layout1", model.Space.Name);
            Assert.Same(viewport, a.ActiveViewport);
            Assert.Equal(prompt, model.Prompt);

            model.Execute("PSPACE");
            model.Execute("-BEDIT");
            model.Execute("BLK");
            Assert.NotNull(a.BlockEditor);
            model.ShowStart();
            model.ActivateTab(Drawings(model)[0]);
            Assert.NotNull(a.BlockEditor);
            Assert.Same(a, model.Document);
        }

        // ---- At random

        [Fact]
        public void ThreeHundredRandomWalks_TheTabsAgreeWithTheDrawingsOpen()
        {
            using (var folder = new TestFolder())
            {
                for (int seed = 1; seed <= 300; seed++)
                {
                    Walk(folder.FullPath, seed);
                }
            }
        }

        private static void Walk(string folder, int seed)
        {
            var random = new Random(seed);
            var model = new MainViewModel();
            model.AskSaveChanges = d => random.Next(2) == 0 ? CadSaveChoice.DontSave : CadSaveChoice.Cancel;
            var order = new List<CadDocument>();
            var said = new List<string>();
            int made = 0;

            for (int step = 0; step < 30; step++)
            {
                int kind = random.Next(12);
                CadDocument some = order.Count > 0 ? order[random.Next(order.Count)] : null;
                FileTabViewModel[] tabs = Drawings(model);
                said.Add(kind.ToString());

                if (kind <= 1 || some == null)
                {
                    string name = System.IO.Path.Combine(folder, seed + "-" + made++ + ".dxf");
                    CadDocument opened = CadDocument.From(Line(), name);
                    model.OpenDocument(opened);
                    order.Add(opened);
                }
                else if (kind == 2)
                {
                    model.ActivateTab(tabs[random.Next(tabs.Length)]);
                }
                else if (kind == 3 && model.IsFileTabsShown && model.FileTabs[0].IsStart)
                {
                    model.ActivateTab(model.FileTabs[0]);
                }
                else if (kind == 4)
                {
                    int from = random.Next(tabs.Length);
                    int to = random.Next(tabs.Length);
                    model.MoveTab(tabs[from], to);
                    CadDocument moved = order[from];
                    order.RemoveAt(from);
                    order.Insert(to, moved);
                }
                else if (kind == 5)
                {
                    int at = random.Next(tabs.Length);

                    if (model.CloseTab(tabs[at]))
                    {
                        order.RemoveAt(at);
                    }
                }
                else if (kind == 6 && model.Document != null)
                {
                    Assert.True(model.SaveAs(System.IO.Path.Combine(folder, seed + "-as" + made++ + ".dxf"), null));
                }
                else if (kind == 7)
                {
                    model.NextDrawing(random.Next(2) == 0 ? 1 : -1);
                }
                else if (kind == 8 && model.Document != null)
                {
                    model.Execute("LINE 0,0 10,10 ");
                }
                else if (kind == 9)
                {
                    model.IsFileTabsShown = !model.IsFileTabsShown;
                }
                else if (kind == 10)
                {
                    model.Execute("STARTMODE");
                    model.Execute(random.Next(2).ToString());
                }
                else if (kind == 11 && model.Document != null)
                {
                    model.Execute("UNDO 1 ");
                }

                string at_ = "seed " + seed + " step " + step + ": " + string.Join(",", said);
                FileTabViewModel[] now = Drawings(model);
                Assert.True(
                    order
                        .Select(d => System.IO.Path.GetFileName(d.FileName) + (d.IsModified ? "*" : string.Empty))
                        .SequenceEqual(now.Select(t => t.Label)),
                    at_ + " tabs " + string.Join(" ", now.Select(t => t.Label))
                );
                Assert.True(model.RemoteDocuments().Count == order.Count, at_);
                Assert.True(now.Count(t => t.IsCurrent) == (model.Document == null ? 0 : 1), at_ + " current");
                Assert.True(
                    model.Document == null || order.IndexOf(model.Document) == Array.FindIndex(now, t => t.IsCurrent),
                    at_ + " current is another"
                );
                bool start = model.FileTabs.Count > now.Length;
                Assert.True(!start || model.FileTabs[0].IsCurrent == (model.Document == null), at_ + " start");
                Assert.True(
                    model.Document != null
                        || order.Count == 0
                        || (start && model.IsFileTabsShown)
                        || !model.IsFileTabsShown,
                    at_ + " nothing to click"
                );
            }
        }
    }
}
