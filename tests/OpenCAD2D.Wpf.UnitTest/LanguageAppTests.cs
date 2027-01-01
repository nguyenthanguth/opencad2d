using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The app itself in another language (app-languages.md): the choice in Options, the command line on the screen, a
    /// command that waits while the language changes, and what programs read, which stays English.
    /// </summary>
    [Collection(LanguageCollection.Name)]
    public sealed class LanguageAppTests
    {
        private static CadLanguage Vi => CadLanguage.Find("vi");

        private static CadLanguage En => CadLanguage.English;

        private static void WithDrawing(Action<MainViewModel> body)
        {
            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                Exception failure = null;
                Thread thread = WpfTestSync.NewThread(() =>
                {
                    try
                    {
                        _ = PackUriHelper.UriSchemePack;
                        var model = new MainViewModel();
                        Assert.True(model.Open(room));
                        body(model);
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                    finally
                    {
                        CadUiLanguage.Use(En);
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                WpfTestSync.JoinOrFail(thread);
                Assert.True(failure == null, failure?.ToString());
            }
        }

        private static void Lay(FrameworkElement element, double width = 1600)
        {
            element.Measure(new Size(width, 900));
            element.Arrange(new Rect(0, 0, width, 900));
            element.UpdateLayout();
            element.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                yield return child;

                foreach (DependencyObject below in Descendants(child))
                {
                    yield return below;
                }
            }
        }

        private static GlobalSettingRow LanguageRow(GlobalSettingsViewModel options) =>
            options.Tabs.Single(t => t.Name == "OpenCAD2D").Left[0].Rows.First();

        [Fact]
        public void TheLanguageIsChosenInOptionsAndTakenByApplyAndByOkAlone() =>
            WithDrawing(model =>
            {
                GlobalSettingsViewModel options = model.CreateGlobalSettings("OpenCAD2D");
                GlobalSettingRow row = LanguageRow(options);

                Assert.Equal(CadLanguage.All.Select(l => l.Name), row.Options);
                Assert.Equal("English", row.Value);

                // Chosen and left: Cancel takes nothing.
                row.Value = "Tiếng Việt";
                Assert.Same(En, CadUiLanguage.Current);

                options = model.CreateGlobalSettings("OpenCAD2D");
                LanguageRow(options).Value = "Tiếng Việt";
                Assert.True(options.Apply());
                Assert.Same(Vi, CadUiLanguage.Current);
                Assert.Equal("vi", model.Settings.Language);

                options = model.CreateGlobalSettings("OpenCAD2D");
                Assert.Equal("Tiếng Việt", LanguageRow(options).Value);
                LanguageRow(options).Value = "English";
                Assert.True(options.Ok());
                Assert.Same(En, CadUiLanguage.Current);
                Assert.Equal("en", model.Settings.Language);
            });

        [Fact]
        public void ACommandThatWaitsGoesOnThroughTwentyChangesOfTheLanguage() =>
            WithDrawing(model =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    Lay(workspace);
                    model.Execute("LINE");
                    model.Execute("0,0");
                    Lay(workspace);
                    var document = model.Document;
                    string[] history = model.History.ToArray();
                    string shown = workspace.HistoryText.Text;
                    string prompt = model.Prompt;
                    int objects = document.Database.ModelSpace.Count;
                    Assert.True(model.IsCommandRunning);

                    // A title bound with Shown, in a window made before the change.
                    RibbonPanel draw = Descendants(workspace).OfType<RibbonPanel>().First(p => p.Title == "Draw");
                    bool Says(string word) => Descendants(draw).OfType<TextBlock>().Any(t => t.Text == word);

                    // The words of the other language are read before the memory is looked at.
                    CadUiLanguage.Use(Vi);
                    Lay(workspace);
                    CadUiLanguage.Use(En);
                    Lay(workspace);
                    long before = GC.GetTotalMemory(true);

                    for (int i = 0; i < 20; i++)
                    {
                        CadUiLanguage.Use(Vi);
                        Lay(workspace);
                        Assert.NotEqual(shown, workspace.HistoryText.Text);
                        Assert.Equal(history, model.History);
                        Assert.True(Says("Vẽ"));

                        CadUiLanguage.Use(En);
                        Lay(workspace);
                        Assert.Equal(prompt, model.Prompt);
                        Assert.True(Says("Draw"));
                        Assert.Equal(shown, workspace.HistoryText.Text);
                    }

                    long grown = GC.GetTotalMemory(true) - before;
                    Assert.True(grown < 3_000_000, grown + " bytes held after twenty changes");
                    Assert.Same(document, model.Document);
                    Assert.Equal(objects, document.Database.ModelSpace.Count);
                    Assert.True(model.IsCommandRunning);
                    model.Execute("100,0");
                    model.Execute(string.Empty);
                    Assert.Equal(objects + 1, document.Database.ModelSpace.Count);
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });

        [Fact]
        public void APromptFollowsTheLanguageAndAClickOnItsOptionSendsTheEnglishKeyword() =>
            WithDrawing(model =>
            {
                model.Execute("SNAP");
                string prompt = model.Prompt;

                CadUiLanguage.Use(Vi);

                Assert.NotEqual(prompt, model.Prompt);
                Assert.EndsWith(prompt.Substring(prompt.IndexOf('[')), model.Prompt);
                PromptRunViewModel on = model.PromptRuns.Single(r => r.Command != null && r.Text == "ON");
                Assert.Equal(model.Prompt, string.Concat(model.PromptRuns.Select(r => r.Text)));
                on.Command.Execute(null);

                Assert.False(model.IsCommandRunning);
                Assert.True(model.Toggles.Single(t => t.Name == "SNAP").IsOn);
                Assert.EndsWith(" ON", model.History.Last());
            });

        [Fact]
        public void PanelsKeepTheirEnglishTitlesAndShowThemInTheLanguage() =>
            WithDrawing(model =>
            {
                CadUiLanguage.Use(Vi);
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    Lay(workspace, 1920);
                    RibbonPanel draw = Descendants(workspace).OfType<RibbonPanel>().First(p => p.Title == "Draw");
                    string[] words = Descendants(draw).OfType<TextBlock>().Select(t => t.Text).ToArray();

                    Assert.Contains("Vẽ", words);
                    model.SelectedTab = model.InsertTab;
                    Assert.Equal("Insert", model.SelectedTab.TabHeader);
                    Assert.DoesNotContain("Draw", words);
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });

        [Fact]
        public void TheRangeErrorOfOptionsIsSaidInTheLanguage() =>
            WithDrawing(model =>
            {
                CadUiLanguage.Use(Vi);
                GlobalSettingsViewModel options = model.CreateGlobalSettings("Display");
                GlobalSettingRow fade = options
                    .Tabs.SelectMany(t => t.Rows)
                    .First(r => r.Label == "Xref display" && r.Unit == "%");

                fade.Value = "95";

                Assert.Equal("Giá trị phải từ 0 đến 90.", CadUiLanguage.Show(fade.Error));
                Assert.Equal("The value has to be from 0 to 90.", fade.Error);
            });

        [Fact]
        public void TheSnapButtonOfUnderlaysIsSaidInTheLanguageWhole() =>
            WithDrawing(model =>
            {
                Assert.Equal("Snap to Underlays ON", model.SnapToUnderlaysLabel);

                CadUiLanguage.Use(Vi);

                Assert.Equal("Bắt vào nền: BẬT", CadUiLanguage.Show(model.SnapToUnderlaysLabel));
            });

        // Every string an element and what it holds shows, in the order of the trees: closed menus and tooltips too.
        private static List<string> Says(DependencyObject root)
        {
            var seen = new HashSet<DependencyObject>();
            var said = new List<string>();

            void Walk(DependencyObject at)
            {
                if (!seen.Add(at))
                {
                    return;
                }

                void Take(string what, object value)
                {
                    // The row that chooses the language shows what its settings say, not what was set from outside.
                    if (value is string text && text.Length > 0 && CadLanguage.All.All(l => l.Name != text))
                    {
                        said.Add(at.GetType().Name + "." + what + " = " + text);
                    }
                    else if (value is DependencyObject held)
                    {
                        Walk(held);
                    }
                }

                // The history keeps what is not a line of the engine as it was written.
                if (at is TextBox || at is System.Windows.Documents.Run { Text: null })
                {
                    return;
                }

                Take("Name", System.Windows.Automation.AutomationProperties.GetName(at));

                if (at is TextBlock block && block.Inlines.Count <= 1)
                {
                    Take("Text", block.Text);
                }

                if (at is System.Windows.Documents.Run run)
                {
                    Take("Run", run.Text);
                }

                if (at is ContentControl content)
                {
                    Take("Content", content.Content);
                }

                if (at is HeaderedContentControl headed)
                {
                    Take("Header", headed.Header);
                }

                if (at is HeaderedItemsControl items)
                {
                    Take("Header", items.Header);
                }

                if (at is FrameworkElement element)
                {
                    Take("ToolTip", element.ToolTip);
                    Take("Menu", element.ContextMenu);
                }

                foreach (object child in LogicalTreeHelper.GetChildren(at))
                {
                    if (child is DependencyObject below)
                    {
                        Walk(below);
                    }
                }

                if (at is System.Windows.Media.Visual)
                {
                    for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++)
                    {
                        Walk(System.Windows.Media.VisualTreeHelper.GetChild(at, i));
                    }
                }
            }

            Walk(root);
            return said;
        }

        private static string Differences(List<string> changed, List<string> made)
        {
            var left = new List<string>(changed);
            var right = new List<string>(made);

            foreach (string line in made)
            {
                left.Remove(line);
            }

            foreach (string line in changed)
            {
                right.Remove(line);
            }

            return left.Count + right.Count == 0
                ? string.Empty
                : "changed alone: "
                    + string.Join(" | ", left.Take(30))
                    + Environment.NewLine
                    + "made alone: "
                    + string.Join(" | ", right.Take(30));
        }

        [Fact]
        public void AWindowChangedSaysWhatOneMadeInTheLanguageSays() =>
            WithDrawing(model =>
            {
                var changed = new CadWorkspace { DataContext = model };
                CadWorkspace made = null;

                try
                {
                    Func<CadWorkspaceExtension>[] tabs =
                    {
                        () => null,
                        () => model.InsertTab,
                        () => model.AnnotateTab,
                        () => model.ParametricTab,
                        () => model.ViewTab,
                        () => model.ManageTab,
                        () => model.OutputTab,
                        () => model.ExpressToolsTab,
                        () => model.SettingsTab,
                    };

                    foreach (CadLanguage language in new[] { Vi, En })
                    {
                        // Every tab is built in the language before, then shown again after the change.
                        CadUiLanguage.Use(language == Vi ? En : Vi);

                        foreach (Func<CadWorkspaceExtension> tab in tabs)
                        {
                            model.SelectedTab = tab();
                            Lay(changed, 1920);
                        }

                        CadUiLanguage.Use(language);
                        made?.DrawingCanvas.Dispose();
                        made = new CadWorkspace { DataContext = model };

                        foreach (Func<CadWorkspaceExtension> tab in tabs)
                        {
                            model.SelectedTab = tab();
                            Lay(made, 1920);
                        }

                        foreach (Func<CadWorkspaceExtension> tab in tabs)
                        {
                            model.SelectedTab = tab();
                            Lay(changed, 1920);
                            Lay(made, 1920);
                            string differences = Differences(Says(changed), Says(made));
                            Assert.True(differences.Length == 0, language.Tag + ": " + differences);
                        }
                    }
                }
                finally
                {
                    changed.DrawingCanvas.Dispose();
                    made?.DrawingCanvas.Dispose();
                }
            });

        [Fact]
        public void AnOptionsWindowOpenDuringTheChangeSaysWhatOneOpenedAfterSays() =>
            WithDrawing(model =>
            {
                FrameworkElement Open(string tab)
                {
                    var window = new GlobalSettingsWindow(model.CreateGlobalSettings(tab));
                    var content = (FrameworkElement)window.Content;
                    Relay(content);
                    return content;
                }

                void Relay(FrameworkElement content)
                {
                    content.Measure(new Size(840, 680));
                    content.Arrange(new Rect(0, 0, 840, 680));
                    content.UpdateLayout();
                    content.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                }

                foreach (string tab in GlobalSettingsViewModel.TabNames)
                {
                    foreach (CadLanguage language in new[] { Vi, En })
                    {
                        CadUiLanguage.Use(language == Vi ? En : Vi);
                        FrameworkElement changed = Open(tab);
                        CadUiLanguage.Use(language);
                        Relay(changed);
                        string differences = Differences(Says(changed), Says(Open(tab)));

                        Assert.True(differences.Length == 0, tab + ", " + language.Tag + ": " + differences);
                    }
                }
            });

        // A session of commands drawn by a fixed seed: its history is the same bytes whatever the screen shows.
        private static string Session(MainViewModel model)
        {
            var random = new Random(880);
            string Point() => random.Next(0, 500) + "," + random.Next(0, 500);
            Func<string[]>[] commands =
            {
                () => new[] { "LINE", Point(), Point(), Point(), "C" },
                () => new[] { "CIRCLE", Point(), random.Next(1, 50).ToString() },
                () => new[] { "RECTANG", Point(), Point() },
                () => new[] { "ERASE", "L", "" },
                () => new[] { "U" },
                () => new[] { "MOVE", "ALL", "", Point(), Point() },
                () => new[] { "ZOOM", "E" },
                () => new[] { "LIST", "L", "" },
                () => new[] { "NOSUCHCOMMAND" },
                () => new[] { "LAYER" },
                () => new[] { "OFFSET", "5", "" },
            };

            for (int i = 0; i < 300; i++)
            {
                foreach (string line in commands[random.Next(commands.Length)]())
                {
                    model.Execute(line);
                }

                model.Execute(string.Empty);
                model.Session.Escape();
            }

            return string.Join("\n", model.History);
        }

        [Fact]
        public void ALongSessionWritesTheSameHistoryInBothLanguages()
        {
            string english = null;
            string vietnamese = null;
            WithDrawing(model => english = Session(model));
            WithDrawing(model =>
            {
                CadUiLanguage.Use(Vi);
                vietnamese = Session(model);
            });

            Assert.True(english.Length > 10000, english.Length + " characters");
            Assert.Equal(english, vietnamese);
        }
    }
}
