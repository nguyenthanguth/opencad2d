using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Every window and palette, every tab of each, the ribbon at 1920 and 1280 wide and the status bar, in each language
    /// as its file ships, at the size the window opens with: no text is cut, over its neighbour or without a glyph. With
    /// OPENCAD2D_FIT_OUT naming a folder, what is found is written there, one file a language.
    /// </summary>
    [Collection(LanguageCollection.Name)]
    public sealed class LanguageFitTests
    {
        private readonly ITestOutputHelper _output;

        public LanguageFitTests(ITestOutputHelper output) => _output = output;

        // The styles of the buttons that choose a page.
        private static readonly string[] TabStyles =
        {
            "StyleTab",
            "ModeTab",
            "ListTableTab",
            "OptionsTabButton",
            "SsmTab",
            "TpTab",
            "TxTab",
        };

        [Theory]
        [InlineData("vi")]
        [InlineData("zh-CN")]
        [InlineData("es")]
        [InlineData("pt-BR")]
        [InlineData("fr")]
        [InlineData("de")]
        [InlineData("ja")]
        [InlineData("ko")]
        [InlineData("ru")]
        public void NoTextOfAnyWindowIsCutOverlappedOrWithoutAGlyph(string tag)
        {
            // A fault is a language's own unless English has the same one, on the very same control.
            var english = new HashSet<string>(English.Value(this).Select(f => f.Key), StringComparer.Ordinal);
            List<string> found = Walked(tag).Where(f => !english.Contains(f.Key)).Select(f => f.Line).ToList();
            Assert.True(found.Count == 0, found.Count + " faults\n" + string.Join("\n", found));
        }

        // What is cut in English too, and so passes in every language on the same control: a text cut anew is not among them.
        private static readonly string[] CutInEnglish =
        {
            "app-menu:utilities | cut: Drawing utilities: properties, units, audit, status, purge and recovery",
            "d-sheettemplate | cut: ...",
            "hiddenmessages | over-box: Search | TextBox ",
            "hook-LayerStatesWindow | cut: Same as DWG",
            "layerstate | cut: Same as DWG",
            "made-InsertTableBlockWindow | cut: Overall cell alignment:",
            "mlstyle-modify | cut: End",
            "mlstyle-new-page | cut: End",
            "workspace:View@1280 | cut: ▾",
            "workspace:View@1920 | cut: ▾",
        };

        [Fact]
        public void EnglishIsCutNowhereButWhereItIsKnown()
        {
            string[] kinds = { "cut", "lost", "torn", "over", "over-box" };
            List<string> cut = English
                .Value(this)
                .Where(f => kinds.Contains(f.Key.Split(new[] { " | " }, StringSplitOptions.None)[1]))
                .Select(f => f.Line.Substring("en | ".Length))
                // The prompt at the pointer lies over whatever is under it.
                .Where(line => !line.StartsWith("ribbon:hatch-creation", StringComparison.Ordinal))
                .Distinct()
                .OrderBy(line => line, StringComparer.Ordinal)
                .ToList();
            Assert.Equal(CutInEnglish, cut);
        }

        private static readonly LazyWalk English = new LazyWalk();

        // English is walked once, by the first language asked for.
        private sealed class LazyWalk
        {
            private List<(string Key, string Line)> _found;

            public List<(string Key, string Line)> Value(LanguageFitTests tests) =>
                _found ?? (_found = tests.Walked("en"));
        }

        // The finder on texts cut on purpose, each kind once; the same texts with room are no fault.
        [Fact]
        public void TheFinderSeesEachKindOfFault()
        {
            List<string> Kinds(FrameworkElement content, double width, double height)
            {
                var root = new Border { Child = content };
                Settle(root, width, height);
                return LanguageFit
                    .Faults(root)
                    .Select(f => f.Text.Substring(0, f.Text.IndexOf(':')))
                    .Distinct()
                    .ToList();
            }

            FrameworkElement Said(string words, double width, TextWrapping wrapping = TextWrapping.NoWrap) =>
                new TextBlock
                {
                    Text = words,
                    Width = width,
                    TextWrapping = wrapping,
                };

            FrameworkElement Both(FrameworkElement first, FrameworkElement second)
            {
                var grid = new Grid();
                grid.Children.Add(first);
                grid.Children.Add(second);
                return grid;
            }

            FrameworkElement Unit(string unit)
            {
                var panel = new DockPanel { Width = 60, Height = 20 };
                var says = new TextBlock { Text = unit };
                DockPanel.SetDock(says, Dock.Right);
                panel.Children.Add(says);
                panel.Children.Add(new TextBox { Text = "5" });
                return panel;
            }

            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    Assert.Empty(Kinds(Said("Abbrechen", 200), 300, 100));
                    Assert.Equal(new[] { "cut" }, Kinds(Said("Abbrechen", 20), 300, 100));

                    FrameworkElement lines = Said("one two three four", 40, TextWrapping.Wrap);
                    Assert.Empty(Kinds(lines, 300, 200));
                    lines = Said("one two three four", 40, TextWrapping.Wrap);
                    lines.Height = 20;
                    Assert.Equal(new[] { "cut" }, Kinds(lines, 300, 200));

                    Assert.Equal(new[] { "torn" }, Kinds(Said("Zwischenablage", 40, TextWrapping.Wrap), 300, 200));
                    Assert.Equal(new[] { "over" }, Kinds(Both(Said("one", 60), Said("two", 60)), 300, 100));

                    var ends = (TextBlock)Said("Abbrechen", 20);
                    ends.TextTrimming = TextTrimming.CharacterEllipsis;
                    Assert.Equal(new[] { "ellipsis" }, Kinds(ends, 300, 100));
                    ends = (TextBlock)Said("Abbrechen", 20);
                    ends.TextTrimming = TextTrimming.CharacterEllipsis;
                    ends.ToolTip = "Abbrechen";
                    Assert.Empty(Kinds(ends, 300, 100));

                    Assert.Empty(Kinds(Unit("%"), 300, 100));
                    Assert.Contains("cut-in-box", Kinds(Unit("% of screen"), 300, 100));

                    var row = new StackPanel { Orientation = Orientation.Horizontal, Width = 60 };
                    row.Children.Add(new Button { Width = 50 });
                    row.Children.Add(new Button { Width = 50 });
                    Assert.Equal(new[] { "lost" }, Kinds(row, 300, 100));
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }

        // The contextual tabs have no panels that shrink: one wider than the window scrolls across.
        [Theory]
        [InlineData("de")]
        [InlineData("ru")]
        public void EveryButtonOfAContextualTabCanBeReachedInANarrowWindow(string tag)
        {
            var lost = new List<string>();
            var heights = new List<string>();
            int tabs = 0;
            Exception failure = null;

            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                string blocks = folder.WriteText("blocks.dxf", LanguageMarksBlockTests.Drawing);

                Thread thread = WpfTestSync.NewThread(() =>
                {
                    try
                    {
                        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
                        CadUiLanguage.Use(CadLanguage.Find(tag));

                        MainViewModel Model(string drawing)
                        {
                            var made = new MainViewModel
                            {
                                ShowMissingShx = null,
                                SettingsPath = Path.Combine(folder.FullPath, "settings.json"),
                            };
                            Assert.True(made.Open(drawing));
                            return made;
                        }

                        ContextualTabs(Model, room, blocks, (name, workspace) =>
                        {
                            var body = (Border)workspace.FindName("RibbonBody");
                            heights.Add(name + " " + (body.ActualHeight - body.BorderThickness.Top));

                            if (!name.EndsWith("@1280", StringComparison.Ordinal))
                            {
                                return;
                            }

                            tabs++;
                            lost.AddRange(Unreached(workspace).Select(b => name + " | " + b));
                        });
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                    finally
                    {
                        CadUiLanguage.Use(CadLanguage.English);
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                WpfTestSync.JoinOrFail(thread);
            }

            Assert.True(failure == null, failure?.ToString());
            Assert.Equal(7, tabs);
            Assert.True(lost.Count == 0, string.Join("\n", lost));

            // The bar takes the room under the tab, not the canvas's: the drawing stays where it is as the tab comes up.
            Assert.True(heights.All(h => h.EndsWith(" 110", StringComparison.Ordinal)), string.Join("\n", heights));
        }

        // The buttons of the contextual tab that neither end of its scrolling brings inside the window.
        private static IEnumerable<string> Unreached(FrameworkElement workspace)
        {
            UserControl ribbon = LanguageFit
                .All(workspace)
                .OfType<UserControl>()
                .Single(c =>
                    c is ArrayRibbon
                    || c is BlockEditorRibbon
                    || c is HatchRibbon
                    || c is ImageRibbon
                    || c is PdfRibbon
                    || c is TableCellRibbon
                );
            List<ButtonBase> buttons = LanguageFit
                .All(ribbon)
                .OfType<ButtonBase>()
                .Where(b => b.ActualWidth > 0 && Laid(b, ribbon))
                .ToList();
            var across = ribbon.Parent as ScrollViewer;
            var window = (FrameworkElement)across ?? workspace;
            var reached = new HashSet<ButtonBase>();

            foreach (bool end in new[] { false, true })
            {
                if (end)
                {
                    across?.ScrollToRightEnd();
                }
                else
                {
                    across?.ScrollToLeftEnd();
                }

                workspace.UpdateLayout();

                foreach (ButtonBase button in buttons)
                {
                    Rect at = button.TransformToAncestor(workspace).TransformBounds(new Rect(button.RenderSize));
                    Rect shown = window.TransformToAncestor(workspace).TransformBounds(new Rect(window.RenderSize));

                    if (
                        at.Left >= shown.Left - 0.5
                        && at.Right <= Math.Min(shown.Right, workspace.ActualWidth) + 0.5
                        && (end == false || across?.ComputedHorizontalScrollBarVisibility == Visibility.Visible)
                    )
                    {
                        reached.Add(button);
                    }
                }
            }

            across?.ScrollToLeftEnd();
            return buttons
                .Where(b => !reached.Contains(b))
                .Select(b => b.Content as string ?? b.ToolTip as string ?? b.GetType().Name);
        }

        // No element of the button up to its tab is collapsed or hidden.
        private static bool Laid(DependencyObject element, DependencyObject root)
        {
            for (DependencyObject at = element; at != null && at != root; at = VisualTreeHelper.GetParent(at))
            {
                if (at is UIElement ui && ui.Visibility != Visibility.Visible)
                {
                    return false;
                }
            }

            return true;
        }

        // Every fault of a language, each with the window, the kind and the control it is on as its key.
        private List<(string Key, string Line)> Walked(string tag)
        {
            var found = new List<(string Key, string Line)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var types = new HashSet<string>(StringComparer.Ordinal);
            var failed = new List<string>();
            Exception failure = null;

            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                string blocks = folder.WriteText("blocks.dxf", LanguageMarksBlockTests.Drawing);

                Thread thread = WpfTestSync.NewThread(() =>
                {
                    try
                    {
                        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
                        CadUiLanguage.Use(CadLanguage.Find(tag));

                        void Check(string name, FrameworkElement host)
                        {
                            foreach (DependencyObject element in LanguageFit.All(host))
                            {
                                types.Add(element.GetType().Name);
                            }

                            foreach ((string at, string fault) in LanguageFit.Faults(host))
                            {
                                string key = name + " | " + fault.Substring(0, fault.IndexOf(':')) + " | " + at;

                                if (seen.Add(key))
                                {
                                    found.Add((key, tag + " | " + name + " | " + fault));
                                }
                            }
                        }

                        Everything(folder.FullPath, room, blocks, types, Check, failed);
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                    finally
                    {
                        CadUiLanguage.Use(CadLanguage.English);
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                WpfTestSync.JoinOrFail(thread);
            }

            Assert.True(failure == null, failure?.ToString());
            List<string> broken = failed.Where(f => f.Contains(": ")).ToList();
            List<string> unwalked = typeof(CadWorkspace)
                .Assembly.GetTypes()
                .Where(t =>
                    !t.IsAbstract
                    && (typeof(Window).IsAssignableFrom(t) || typeof(UserControl).IsAssignableFrom(t))
                    && !types.Contains(t.Name)
                    && !LanguageFitHooks.Apart.ContainsKey(t.Name)
                )
                .Select(t => t.Name)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();
            string output = Environment.GetEnvironmentVariable("OPENCAD2D_FIT_OUT");

            if (!string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);
                File.WriteAllText(
                    Path.Combine(output, "found-" + tag + ".txt"),
                    string.Join("\n", found.Select(f => f.Line)) + "\n",
                    new UTF8Encoding(false)
                );
                File.WriteAllText(
                    Path.Combine(output, "walked-" + tag + ".txt"),
                    "not made: " + string.Join("\n", failed) + "\nnever walked: " + string.Join(" ", unwalked)
                );
            }

            _output.WriteLine(found.Count + " faults");
            Assert.True(broken.Count == 0, "looked at in part only: " + string.Join("\n", broken));
            Assert.True(
                unwalked.Count == 0,
                "never walked: " + string.Join(" ", unwalked) + "\nnot made: " + string.Join("\n", failed)
            );
            return found;
        }

        private static void Settle(FrameworkElement element, double width, double height)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
            element.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            element.UpdateLayout();
        }

        private static double Within(double value, double least, double most) => Math.Max(least, Math.Min(most, value));

        // The content of a window out of it, laid out at the size the window opens with.
        private static FrameworkElement Opened(Window window, FrameworkElement root)
        {
            if (ReferenceEquals(window.Content, root))
            {
                window.Content = null;
            }

            var host = new Border
            {
                Child = root,
                Resources = window.Resources,
                DataContext = window.DataContext,
            };
            TextElement.SetForeground(host, window.Foreground);
            TextElement.SetFontFamily(host, window.FontFamily);
            TextElement.SetFontSize(host, window.FontSize);
            TextOptions.SetTextFormattingMode(host, TextOptions.GetTextFormattingMode(window));
            host.UseLayoutRounding = window.UseLayoutRounding;
            host.Language = window.Language;
            bool framed = window.WindowStyle != WindowStyle.None;
            bool sizable =
                window.ResizeMode == ResizeMode.CanResize || window.ResizeMode == ResizeMode.CanResizeWithGrip;
            double across = framed ? (sizable ? 16 : 6) : 0;
            double down = framed ? (sizable ? 39 : 29) : 0;
            bool grows = window.SizeToContent.HasFlag(SizeToContent.Width) || double.IsNaN(window.Width);
            bool tall = window.SizeToContent.HasFlag(SizeToContent.Height) || double.IsNaN(window.Height);

            double Width()
            {
                if (!grows)
                {
                    return window.Width - across;
                }

                host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return Within(
                    host.DesiredSize.Width,
                    Math.Max(0, window.MinWidth - across),
                    Math.Max(0, window.MaxWidth - across)
                );
            }

            double Height(double width)
            {
                if (!tall)
                {
                    return window.Height - down;
                }

                host.Measure(new Size(width, double.PositiveInfinity));
                return Within(
                    host.DesiredSize.Height,
                    Math.Max(0, window.MinHeight - down),
                    Math.Max(0, window.MaxHeight - down)
                );
            }

            // Twice: the items of a list are made by the first, and they are a part of the size.
            for (int pass = 0; pass < 2; pass++)
            {
                double width = Width();
                Settle(host, width, Height(width));
            }

            return host;
        }

        // Every page of a laid-out window: each tab of a TabControl and each button that chooses a page.
        private static void Pages(string name, FrameworkElement host, Action<string, FrameworkElement> check)
        {
            var size = new Size(host.ActualWidth, host.ActualHeight);
            check(name, host);

            foreach (TabControl tabs in LanguageFit.All(host).OfType<TabControl>().ToList())
            {
                int first = tabs.SelectedIndex;

                for (int i = 0; i < tabs.Items.Count; i++)
                {
                    if (i != first)
                    {
                        tabs.SelectedIndex = i;
                        Settle(host, size.Width, size.Height);
                        check(name + " [tab " + i + "]", host);
                    }
                }

                tabs.SelectedIndex = first;
            }

            List<RadioButton> buttons = LanguageFit
                .All(host)
                .OfType<RadioButton>()
                .Where(b => b.Style != null && TabStyles.Any(k => ReferenceEquals(b.TryFindResource(k), b.Style)))
                .ToList();

            for (int i = 0; i < buttons.Count; i++)
            {
                if (buttons[i].IsChecked != true && buttons[i].IsEnabled)
                {
                    buttons[i].IsChecked = true;
                    buttons[i].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    buttons[i].Command?.Execute(buttons[i].CommandParameter);
                    Settle(host, size.Width, size.Height);
                    check(name + " [page " + i + "]", host);
                }
            }
        }

        // A workspace over the model, laid at both widths wherever the steps say a state is to be looked at.
        private static void Contextual(
            string name,
            MainViewModel model,
            Action<MainViewModel, Action<string>> steps,
            Action<string, FrameworkElement> check
        )
        {
            var workspace = new CadWorkspace { DataContext = model };

            try
            {
                Settle(workspace, 1920, 1040);
                steps(model, state =>
                {
                    foreach ((int width, int height) in new[] { (1920, 1040), (1280, 760) })
                    {
                        // Off the screen a state that has just changed is not measured again by itself inside a scroller.
                        foreach (UIElement element in LanguageFit.All(workspace).OfType<UIElement>().ToList())
                        {
                            element.InvalidateMeasure();
                        }

                        Settle(workspace, width, height);
                        check("ribbon:" + name + "-" + state + "@" + width, workspace);
                    }
                });
            }
            finally
            {
                workspace.DrawingCanvas.Dispose();
            }
        }

        private static void ContextualTabs(
            Func<string, MainViewModel> Model,
            string room,
            string blocks,
            Action<string, FrameworkElement> check
        )
        {
            // The contextual tabs, each as its command or its selection brings it up.
            Contextual(
                "hatch",
                Model(room),
                (made, shown) =>
                {
                    foreach (string line in new[] { "RECTANG", "1000,1000", "1100,1080", "HATCH", "1050,1040" })
                    {
                        made.Execute(line);
                    }

                    shown("creation");
                    made.Execute(string.Empty);
                    made.Document.Selection.Set(
                        new[] { made.Document.Database.ModelSpace.OfType<GeometryHelper.Dxf.DxfHatch>().Last().Handle }
                    );
                    shown("editor");
                },
                check
            );
            Contextual(
                "block-editor",
                Model(blocks),
                (made, shown) =>
                {
                    made.Execute("-BEDIT");
                    made.Execute("DOOR");
                    shown("open");
                },
                check
            );
            Contextual(
                "table",
                Model(room),
                (made, shown) =>
                {
                    made.ShowInsertTable = dialog =>
                    {
                        dialog.Columns = "3";
                        dialog.ColumnWidth = "40";
                        dialog.DataRows = "2";
                        dialog.Ok();
                        return true;
                    };
                    made.Execute("TABLE");
                    made.Execute("0,0");
                    made.Escape();
                    string handle = made
                        .Document.ModelSpace.Block.OfType<GeometryHelper.Dxf.DxfTable>()
                        .Single()
                        .Handle;
                    made.ShowTableCell(new TableCellViewModel(made, handle, 0, 0));
                    shown("cell");
                },
                check
            );
            MainViewModel array = ArrayTabTests.WithArray(out string insert, out _);
            Contextual(
                "array",
                array,
                (made, shown) =>
                {
                    made.Document.Selection.Set(new[] { insert });
                    shown("selected");
                },
                check
            );

            using (var images = new ImageTabTests())
            {
                MainViewModel drawn = images.WithImages(out string colour, out _, out _);
                Contextual(
                    "image",
                    drawn,
                    (made, shown) =>
                    {
                        made.Document.Selection.Set(new[] { colour });
                        shown("selected");
                    },
                    check
                );
            }

            using (var underlays = new PdfUnderlayWindowTests())
            {
                MainViewModel drawn = underlays.WithPdf(out string handle);
                Contextual(
                    "pdf",
                    drawn,
                    (made, shown) =>
                    {
                        made.Document.Selection.Set(new[] { handle });
                        shown("selected");
                    },
                    check
                );
            }
        }

        private static void Everything(
            string folder,
            string room,
            string blocks,
            ISet<string> types,
            Action<string, FrameworkElement> check,
            ICollection<string> failed
        )
        {
            void Window(string name, Func<(Window Window, FrameworkElement Root)> make)
            {
                try
                {
                    (Window window, FrameworkElement root) = make();

                    if (window == null && root == null)
                    {
                        failed.Add(name);
                        return;
                    }

                    if (window != null)
                    {
                        types.Add(window.GetType().Name);
                    }

                    FrameworkElement host;

                    if (window == null)
                    {
                        host = root;
                        Settle(host, 1100, 800);
                    }
                    else
                    {
                        host = Opened(window, root ?? (FrameworkElement)window.Content);
                    }

                    Pages(name, host, check);
                }
                catch (Exception exception)
                {
                    failed.Add(name + ": " + (exception.InnerException ?? exception).Message);
                }
            }

            MainViewModel Model(string drawing)
            {
                var made = new MainViewModel
                {
                    ShowMissingShx = null,
                    SettingsPath = Path.Combine(folder, Guid.NewGuid().ToString("N"), "settings.json"),
                };
                Assert.True(made.Open(drawing));
                return made;
            }

            // The windows of blocks, references, data and the others.
            MainViewModel model = Model(blocks);

            foreach (string name in LanguageMarksBlockTests.Dialogs)
            {
                Window(name, () => LanguageMarksBlockTests.Make(model, name));
            }

            foreach (
                (string name, Func<Window> make) in LanguageMarksBlockTests
                    .Others(model)
                    .Concat(LanguageMarksBlockTests.Asked(model))
            )
            {
                Window(name, () =>
                {
                    Window window = make();
                    return (window, (FrameworkElement)window.Content);
                });
            }

            // Annotation, layers and selection, each over a drawing opened anew.
            foreach (string name in LanguageMarksAnnotationTests.Dialogs)
            {
                Window(name, () =>
                {
                    FrameworkElement root = LanguageMarksAnnotationTests.Dialog(Model(room), name);
                    return (root == null ? null : OwnerOf(root), root);
                });
            }

            // The other dialogs --dialog names.
            foreach (
                string name in CadAppDialogs
                    .Names.Concat(new[] { "classicgroup", "group-order", "scalelist", "layerfilter", "plugins" })
                    .Except(LanguageMarksBlockTests.Dialogs)
                    .Except(LanguageMarksAnnotationTests.Dialogs)
            )
            {
                Window(name, () =>
                {
                    FrameworkElement root = LanguageMarksAnnotationTests.Dialog(Model(room), name);
                    return (root == null ? null : OwnerOf(root), root);
                });
            }

            // The dialogs the commands open.
            foreach ((string name, Func<Window> make) in LanguageFitHooks.Windows(() => Model(room)))
            {
                Window(name, () =>
                {
                    Window window = make();
                    return (window, (FrameworkElement)window.Content);
                });
            }

            // The window the app shows while it starts.
            Window("splash", () =>
            {
                var window = new CadSplashWindow(typeof(CadWorkspace).Assembly, "OpenCAD2D");
                return (window, window.Body);
            });

            // Layouts, printing, views and sheet sets.
            foreach ((string name, Func<Window> make) in LanguageMarksLayoutTests.Windows(folder))
            {
                Window(name, () =>
                {
                    Window window = make();
                    return (window, (FrameworkElement)window.Content);
                });
            }

            Workspace(Model(room), check);
            types.Add(nameof(GlobalSettingsWindow)); // walked in each of its tabs, as "options:"

            ContextualTabs(Model, room, blocks, check);

            foreach (
                (string name, Func<Window> make) in LanguageFitHooks.Rest(() => Model(room), () => Model(blocks), types)
            )
            {
                Window(name, () =>
                {
                    Window window = make();
                    return (window, (FrameworkElement)window.Content);
                });
            }
        }

        // The window a dialog's content was made in; null where it has none any more.
        private static Window OwnerOf(FrameworkElement root) => LogicalTreeHelper.GetParent(root) as Window;

        private static void Workspace(MainViewModel model, Action<string, FrameworkElement> check)
        {
            var workspace = new CadWorkspace { DataContext = model };

            try
            {
                var tabs = new (string Name, CadWorkspaceExtension Tab)[]
                {
                    ("Home", null),
                    ("Insert", model.InsertTab),
                    ("Annotate", model.AnnotateTab),
                    ("Parametric", model.ParametricTab),
                    ("View", model.ViewTab),
                    ("Manage", model.ManageTab),
                    ("Output", model.OutputTab),
                    ("Plugins", model.PluginsTab),
                    ("ExpressTools", model.ExpressToolsTab),
                    ("Settings", model.SettingsTab),
                    ("Layout", model.LayoutTab),
                };

                foreach ((int width, int height) in new[] { (1920, 1040), (1280, 760) })
                {
                    foreach ((string name, CadWorkspaceExtension tab) in tabs)
                    {
                        model.SelectedTab = tab;
                        Settle(workspace, width, height);
                        check("workspace:" + name + "@" + width, workspace);
                    }
                }

                model.SelectedTab = null;
                List<string> handles = model
                    .Document.Database.ModelSpace.Cast<GeometryHelper.Dxf.DxfEntity>()
                    .Select(e => e.Handle)
                    .ToList();
                var selections = new List<IReadOnlyList<string>> { handles };
                selections.AddRange(handles.Select(h => (IReadOnlyList<string>)new[] { h }));

                foreach (IReadOnlyList<string> selection in selections)
                {
                    model.Document.Selection.Set(selection);
                    Settle(workspace, 1920, 1040);
                    check("workspace:selection", workspace);
                }
            }
            finally
            {
                workspace.DrawingCanvas.Dispose();
            }

            AppMenuViewModel app = model.CreateAppMenu("OpenCAD2D");

            foreach (AppMenuItemViewModel item in app.Items.Where(i => !i.IsSeparator))
            {
                app.ShownItem = item;
                var view = new AppMenuView { DataContext = app };
                Settle(view, 620, 700);
                check("app-menu:" + item.Key, view);
            }

            foreach (string tab in GlobalSettingsViewModel.TabNames)
            {
                var window = new GlobalSettingsWindow(model.CreateGlobalSettings(tab));
                check("options:" + tab, Opened(window, (FrameworkElement)window.Content));
            }
        }
    }
}
