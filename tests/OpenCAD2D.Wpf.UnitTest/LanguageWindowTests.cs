using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The language is one for the whole process: the tests that change it run with no other test beside them.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class LanguageCollection
    {
        public const string Name = "Language of the window";
    }

    /// <summary>
    /// The screen's side of the languages (app-languages.md, D3 and D6): a text of XAML changes where it stands when the
    /// language does, a closed window is let go, and what a program reads stays English.
    /// </summary>
    [Collection(LanguageCollection.Name)]
    public sealed class LanguageWindowTests
    {
        private static CadLanguage Vi => CadLanguage.Find("vi");

        private static void OnWindowThread(Action body)
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    Words();
                    body();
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
            Assert.True(failure == null, failure?.ToString());
        }

        private static void Words()
        {
            byte[] Bytes(string json) => new UTF8Encoding(false).GetBytes(json);
            CadTexts.Add("en", Bytes("{\"test.plain\":\"Layer\",\"test.same.a\":\"Open\",\"test.same.b\":\"Opened\"}"));
            CadTexts.Add("vi", Bytes("{\"test.plain\":\"Lớp\",\"test.same.a\":\"Mở\",\"test.same.b\":\"Đã mở\"}"));
        }

        private static void Lay(FrameworkElement element)
        {
            element.Measure(new Size(600, 900));
            element.Arrange(new Rect(0, 0, 600, 900));
            element.UpdateLayout();
            element.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        // Every text of the view, in the order of the XAML.
        private static string[] Shown(LanguageTextsView view)
        {
            var styled = (Button)view.FindName("StyledButton");
            var templated = (Button)view.FindName("TemplatedButton");
            var rows = (ItemsControl)view.FindName("Rows");
            var row = (DependencyObject)rows.ItemContainerGenerator.ContainerFromIndex(0);
            return new[]
            {
                view.Block.Text,
                (string)view.Block.ToolTip,
                view.Part.Text,
                (string)view.Plain.Content,
                System.Windows.Automation.AutomationProperties.GetName(view.Plain),
                (string)view.Headed.Header,
                (string)view.MenuEntry.Header,
                (string)styled.Content,
                (string)styled.ToolTip,
                ((TextBlock)templated.Template.FindName("Words", templated)).Text,
                ((TextBlock)templated.Template.FindName("Other", templated)).Text,
                ((TextBlock)VisualTreeHelper.GetChild(row, 0)).Text,
                (string)view.Tip.Content,
            };
        }

        private static readonly string[] English =
        {
            "Layer",
            "Open",
            "Layer",
            "Layer",
            "Opened",
            "Layer",
            "Open",
            "Layer",
            "Layer",
            "Layer",
            "Layer",
            "Layer",
            "Layer",
        };

        private static readonly string[] Vietnamese =
        {
            "Lớp",
            "Mở",
            "Lớp",
            "Lớp",
            "Đã mở",
            "Lớp",
            "Mở",
            "Lớp",
            "Lớp",
            "Lớp",
            "Lớp",
            "Lớp",
            "Lớp",
        };

        // BEDIT's <Current Drawing> is a word of the language on the screen, and the block editor's own name underneath.
        [Theory]
        [InlineData("en")]
        [InlineData("de")]
        [InlineData("zh-CN")]
        public void TheDialogOfBedit_SaysCurrentDrawingInTheLanguage_AndTakesItTypedAsShownOrInEnglish(string tag)
        {
            OnWindowThread(() =>
            {
                CadUiLanguage.Use(CadLanguage.Find(tag));
                var dialog = new BlockEditViewModel(
                    new CadBlockEditRequest(
                        CadDocument.From(CadTemplate.CreateMetric(), "plan.dxf"),
                        "Edit Block Definition",
                        CadBlockEditor.CurrentDrawing
                    )
                );
                var window = new BlockEditWindow(dialog);
                var body = (FrameworkElement)window.Content;
                window.Content = null;
                body.DataContext = dialog;
                body.Resources = window.Resources;
                Lay(body);
                string shown = CadUiLanguage.Show(CadTexts.Get("ui.block-edit.current-drawing-name"));
                TextBox box = LanguageFit.All(body).OfType<TextBox>().First();
                Assert.Equal(tag == "en", shown == CadBlockEditor.CurrentDrawing);
                Assert.Equal(shown, box.Text);
                Assert.Contains(LanguageFit.All(body).OfType<TextBlock>(), t => t.Text == shown);

                box.Text = "DOOR";
                Assert.Equal("DOOR", dialog.Name);

                // Typed as the list says it, in any case of its letters and with a space left beside it.
                box.Text = " " + shown.ToUpperInvariant();
                Assert.Equal(CadBlockEditor.CurrentDrawing, dialog.Name);
                Assert.True(dialog.CanOk);

                box.Text = "DOOR";
                box.Text = CadBlockEditor.CurrentDrawing;
                Assert.Equal(CadBlockEditor.CurrentDrawing, dialog.Name);
                Assert.Equal(shown, box.Text);
                Assert.True(dialog.CanOk);
            });
        }

        // A value chosen from a list, as the user does it: the list says it in the language, what is written is the same.
        [Theory]
        [InlineData("de")]
        [InlineData("zh-CN")]
        public void YesAndNoChosenInASheetSetGrid_AreWrittenAsTheSetKeepsThem(string tag)
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                Assert.False(kit.Reopen().SheetSet.PromptForTemplate);

                OnWindowThread(() =>
                {
                    CadUiLanguage.Use(CadLanguage.Find(tag));
                    var dialog = new SheetSetPropertiesViewModel(file);
                    var window = new SheetSetPropertiesWindow(dialog);
                    FrameworkElement body = Taken(window);
                    body.DataContext = window.DataContext;
                    Lay(body);
                    ComboBox combo = LanguageFit
                        .All(body)
                        .OfType<ComboBox>()
                        .Single(c => (c.DataContext as SheetSetGridRow)?.Label == "Prompt for template");
                    List<string> said = combo.Items.Cast<string>().Select(CadUiLanguage.Show).ToList();
                    Assert.Equal(new[] { CadUiLanguage.Show(CadTexts.Get("ui.common.yes")), said[1] }, said);
                    Assert.DoesNotContain("Yes", said);
                    Assert.DoesNotContain("No", said);

                    combo.SelectedIndex = 0;

                    Assert.True(dialog.Apply());
                });

                Assert.True(kit.Reopen().SheetSet.PromptForTemplate);
            }
        }

        [Theory]
        [InlineData("de")]
        [InlineData("zh-CN")]
        public void YesNoAndOnOffChosenInProperties_ChangeTheObjects(string tag)
        {
            OnWindowThread(() =>
            {
                var model = new MainViewModel { ShowMissingShx = null };
                model.NewDrawing();

                foreach (string line in new[] { "RECTANG", "0,0", "100,80", "DIMLINEAR", "0,0", "100,0", "50,-20" })
                {
                    model.Execute(line);
                }

                CadUiLanguage.Use(CadLanguage.Find(tag));
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    List<DxfEntity> drawn = model.Document.Database.ModelSpace.Cast<DxfEntity>().ToList();

                    ComboBox Choice(string handle, string label)
                    {
                        model.Document.Selection.Set(new[] { handle });
                        workspace.Measure(new Size(1600, 2400));
                        workspace.Arrange(new Rect(0, 0, 1600, 2400));
                        workspace.UpdateLayout();
                        workspace.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                        return LanguageFit
                            .All(workspace)
                            .OfType<ComboBox>()
                            .First(c => (c.DataContext as PropertyRowViewModel)?.Label == label);
                    }

                    ComboBox closed = Choice(drawn[0].Handle, "Closed");
                    Assert.DoesNotContain("No", closed.Items.Cast<string>().Select(CadUiLanguage.Show));
                    closed.SelectedIndex = closed.Items.IndexOf("No");
                    Assert.Equal("No", ((PropertyRowViewModel)Choice(drawn[0].Handle, "Closed").DataContext).Value);

                    ComboBox line1 = Choice(drawn[1].Handle, "Dim line 1");
                    Assert.DoesNotContain("Off", line1.Items.Cast<string>().Select(CadUiLanguage.Show));
                    line1.SelectedIndex = line1.Items.IndexOf("Off");
                    Assert.Equal(
                        "Off",
                        ((PropertyRowViewModel)Choice(drawn[1].Handle, "Dim line 1").DataContext).Value
                    );
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        [Theory]
        [InlineData("de")]
        [InlineData("zh-CN")]
        public void ThePropertiesOfSelectSimilar_AreSaidInTheLanguage(string tag)
        {
            IReadOnlyList<SelectSimilarOptionViewModel> options = new SelectSimilarSettingsViewModel(130).Options;
            Assert.Equal(
                "Color, Layer, Linetype, Linetype scale, Lineweight, Plot style, Object style, Name",
                string.Join(", ", options.Select(o => o.Name))
            );
            List<string> same = options
                .Select(o => o.Name)
                .Where(name => CadTexts.In(name, CadLanguage.Find(tag)) == name)
                .ToList();

            // A layer is a Layer, and a name a Name, in German.
            Assert.Equal(tag == "de" ? new List<string> { "Layer", "Name" } : new List<string>(), same);
        }

        // A drawing with no plot style table: the box says None as its list does.
        [Fact]
        public void TheTableOfAPlotStyle_IsTheNoneOfItsList()
        {
            var dialog = new PlotStyleSelectViewModel(
                new CadPlotStyleRequest(CadDocument.From(CadTemplate.CreateMetric(), "plan.dxf"), new string[0])
            );
            CadLanguage german = CadLanguage.Find("de");

            Assert.Equal("None", dialog.StyleSheet);
            Assert.Equal("Keine", CadTexts.In(dialog.StyleSheets[0], german));
            Assert.Equal("Keine", CadTexts.In(dialog.StyleSheet, german));
        }

        // The words the app had written into its code, each now a word of the language on the screen only.
        [Theory]
        [InlineData("zh-CN", "开始", "[-][俯视][二维线框]", "二维线框")]
        [InlineData("de", "Start", "[-][Oben][2D-Drahtkörper]", "2D-Drahtkörper")]
        public void TheStartTabTheViewportLabelAndTheVisualStyle_AreSaidInTheLanguage(
            string tag,
            string start,
            string label,
            string style
        )
        {
            OnWindowThread(() =>
            {
                var model = new MainViewModel { ShowMissingShx = null };
                Assert.Equal("Start", model.FileTabs[0].Name);
                model.NewDrawing();

                CadUiLanguage.Use(CadLanguage.Find(tag));

                Assert.Equal("Start", model.FileTabs[0].Name);
                Assert.Equal(start, CadUiLanguage.Show(model.FileTabs[0].Name));
                Assert.Equal(MainViewModel.ModelViewportLabel, model.ViewportLabel);
                Assert.Equal(label, CadUiLanguage.Show(model.ViewportLabel));

                model.Document.Selection.Set(new string[0]);
                string visual = model
                    .PropertyGroups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Visual style")
                    .Value;
                Assert.Equal("2D Wireframe", visual);
                Assert.Equal(style, CadUiLanguage.Show(visual));
            });
        }

        // The content of a window out of it, with the window's resources.
        private static FrameworkElement Taken(Window window)
        {
            var body = (FrameworkElement)window.Content;
            window.Content = null;
            var host = new Border { Child = body, Resources = window.Resources };
            return host;
        }

        private static LanguageTextsView View()
        {
            var view = new LanguageTextsView();
            view.Rows.ItemsSource = new[] { 1 };
            Lay(view);
            return view;
        }

        [Fact]
        public void EveryTextOfXamlChangesAtOnceWhereItStands() =>
            OnWindowThread(() =>
            {
                LanguageTextsView view = View();
                Assert.Equal(English, Shown(view));

                CadUiLanguage.Use(Vi);
                Lay(view);
                Assert.Equal(Vietnamese, Shown(view));

                CadUiLanguage.Use(CadLanguage.English);
                Lay(view);
                Assert.Equal(English, Shown(view));
            });

        [Fact]
        public void AViewMadeInAnotherLanguageStartsInIt() =>
            OnWindowThread(() =>
            {
                CadUiLanguage.Use(Vi);

                Assert.Equal(Vietnamese, Shown(View()));
            });

        [Fact]
        public void TriggersOfStylesAndTemplatesSayTheirTextsInTheLanguageChosen() =>
            OnWindowThread(() =>
            {
                LanguageTextsView view = View();
                var styled = (Button)view.FindName("StyledButton");
                var templated = (Button)view.FindName("TemplatedButton");

                var other = (TextBlock)templated.Template.FindName("Other", templated);

                void Say(CadLanguage language, bool on, string style, string template)
                {
                    CadUiLanguage.Use(language);
                    styled.Tag = templated.Tag = on ? "on" : null;
                    Lay(view);
                    Assert.Equal(
                        (language.Tag, on, style, template),
                        (language.Tag, on, (string)styled.Content, other.Text)
                    );
                }

                Say(Vi, false, "Lớp", "Lớp");
                Say(Vi, true, "Mở", "Đã mở");
                // The language changes while the triggers are on: theirs are the texts shown.
                Say(CadLanguage.English, true, "Open", "Opened");
                Say(CadLanguage.English, false, "Layer", "Layer");
                Say(Vi, false, "Lớp", "Lớp");
                // The triggers go on and off again after the language changed: the texts under them are in it too.
                Say(Vi, true, "Mở", "Đã mở");
                Say(Vi, false, "Lớp", "Lớp");
                Say(CadLanguage.English, true, "Open", "Opened");
                Say(Vi, true, "Mở", "Đã mở");
                Say(Vi, false, "Lớp", "Lớp");
            });

        private static TextBlock RowText(LanguageTextsView view) =>
            (TextBlock)VisualTreeHelper.GetChild(view.ShownRows.ItemContainerGenerator.ContainerFromIndex(0), 0);

        private static TextBlock ButtonText(LanguageTextsView view) =>
            (TextBlock)view.ShownButton.Template.FindName("Words", view.ShownButton);

        private static LanguageTextsView ShownView()
        {
            var view = new LanguageTextsView();
            view.Rows.ItemsSource = new[] { 1 };
            view.ShownRows.ItemsSource = new[] { CadTexts.Get("test.plain") };
            Lay(view);
            return view;
        }

        [Fact]
        public void ATextOfAnElementOfItsOwnCostsNoBinding() =>
            OnWindowThread(() =>
            {
                LanguageTextsView view = View();

                // A window of the app has some 1 400 of these: a binding for each made it 10 ms slower to open.
                Assert.Null(BindingOperations.GetBindingExpressionBase(view.Block, TextBlock.TextProperty));
                Assert.Null(BindingOperations.GetBindingExpressionBase(view.Part, Run.TextProperty));
                Assert.Null(BindingOperations.GetBindingExpressionBase(view.Plain, ContentControl.ContentProperty));

                CadUiLanguage.Use(Vi);
                Assert.Equal("Lớp", view.Block.Text);
                Assert.Equal("Lớp", view.Part.Text);
                Assert.Equal("Lớp", ((MenuItem)view.Closed.ContextMenu.Items[0]).Header);
            });

        [Fact]
        public void ShownIsOneBindingOnAnElementAndInATemplateAndFollowsTheLanguage() =>
            OnWindowThread(() =>
            {
                LanguageTextsView view = ShownView();
                TextBlock[] texts = { view.ShownBlock, RowText(view), ButtonText(view) };

                void Says(string block, string row, string button) =>
                    Assert.Equal(new[] { block, row, button }, texts.Select(t => t.Text));

                foreach (TextBlock text in texts)
                {
                    Assert.IsType<BindingExpression>(
                        BindingOperations.GetBindingExpressionBase(text, TextBlock.TextProperty)
                    );
                }

                Says("Open", "Layer", "Layer");
                CadUiLanguage.Use(Vi);
                Says("Mở", "Lớp", "Lớp");

                // A trigger of the template is over the binding while the language changes, and under it the binding follows.
                view.ShownButton.IsEnabled = false;
                Lay(view);
                Says("Mở", "Lớp", "Đã mở");
                CadUiLanguage.Use(CadLanguage.English);
                Says("Open", "Layer", "Opened");
                view.ShownButton.IsEnabled = true;
                Lay(view);
                Says("Open", "Layer", "Layer");
                CadUiLanguage.Use(Vi);
                Says("Mở", "Lớp", "Lớp");
            });

        [Fact]
        public void ATextTheCodeHasPutInItsPlaceIsLeft() =>
            OnWindowThread(() =>
            {
                LanguageTextsView view = View();
                view.Plain.Content = "drawing1.dxf";
                view.Headed.SetCurrentValue(HeaderedContentControl.HeaderProperty, "drawing2.dxf");

                CadUiLanguage.Use(Vi);

                Assert.Equal("drawing1.dxf", view.Plain.Content);
                Assert.Equal("drawing2.dxf", view.Headed.Header);
            });

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference[] MadeAndDropped()
        {
            LanguageTextsView view = View();
            var window = new Window { Content = view };
            EventHandler<EventArgs> follows = (s, e) => view.Tag = s;
            CadUiLanguage.LanguageChanged += follows;
            CadUiLanguage.Follow(window);
            CadUiLanguage.Use(Vi);
            Lay(view);
            CadUiLanguage.Use(CadLanguage.English);
            CadUiLanguage.LanguageChanged -= follows;
            window.Close();
            return new[] { new WeakReference(view), new WeakReference(window) };
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference SubscribedAndDropped()
        {
            var block = new TextBlock();
            CadUiLanguage.LanguageChanged += block.InvalidateVisualOnLanguage;
            return new WeakReference(block);
        }

        [Fact]
        public void AClosedWindowAndASubscriberLetGoAreNotHeld() =>
            OnWindowThread(() =>
            {
                WeakReference[] dropped = MadeAndDropped();
                WeakReference subscriber = SubscribedAndDropped();

                for (int i = 0; i < 5; i++)
                {
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }

                Assert.All(dropped, reference => Assert.False(reference.IsAlive));
                Assert.False(subscriber.IsAlive);
            });

        [Fact]
        public void ASubscriberIsToldOnceForEachChange() =>
            OnWindowThread(() =>
            {
                var told = new List<string>();
                EventHandler<EventArgs> follows = (s, e) => told.Add(CadUiLanguage.Current.Tag);
                CadUiLanguage.LanguageChanged += follows;

                CadUiLanguage.Use(Vi);
                CadUiLanguage.Use(Vi);
                CadUiLanguage.Use(CadLanguage.English);
                CadUiLanguage.LanguageChanged -= follows;
                CadUiLanguage.Use(Vi);

                Assert.Equal(new[] { "vi", "en" }, told);
            });

        [Fact]
        public void ChineseJapaneseAndKoreanAreNamedOnTheWindowAndNumbersKeepTheDot() =>
            OnWindowThread(() =>
            {
                LanguageTextsView view = View();
                var window = new Window { Content = view };
                view.Measured.Tag = 2.5;
                CadUiLanguage.Follow(window);

                foreach (CadLanguage language in CadLanguage.All)
                {
                    CadUiLanguage.Use(language);
                    Lay(view);

                    string expected =
                        language.Tag == "zh-CN" || language.Tag == "ja" || language.Tag == "ko"
                            ? language.Tag
                            : "en-US";
                    Assert.Equal(expected, view.Measured.Language.IetfLanguageTag, ignoreCase: true);
                    Assert.Equal("2.50", view.Measured.Text);
                }

                CadUiLanguage.Use(CadLanguage.Find("ja"));
                var later = new Window();
                CadUiLanguage.Follow(later);
                Assert.Equal("ja", later.Language.IetfLanguageTag);

                // A window of the app is followed as it loads, with no one asking for it.
                var loaded = new Window();
                loaded.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Equal("ja", loaded.Language.IetfLanguageTag);
            });

        [Fact]
        public void TheConverterShowsAStringOfTheEngineInTheLanguageChosen() =>
            OnWindowThread(() =>
            {
                var converter = new CadShownConverter();
                string text = CadTexts.Get("test.plain");
                CadUiLanguage.Use(Vi);

                Assert.Equal("Lớp", CadUiLanguage.Show(text));
                Assert.Equal("Lớp", converter.Convert(text, typeof(string), null, CultureInfo.InvariantCulture));
                Assert.Equal("Layer", converter.Convert("Layer", typeof(string), null, CultureInfo.InvariantCulture));
                Assert.Equal(12, converter.Convert(12, typeof(object), null, CultureInfo.InvariantCulture));
            });

        [Fact]
        public void TheLanguageOfTheSettingsIsShownAndSettingsWithNoneKeepIt() =>
            OnWindowThread(() =>
            {
                var model = new MainViewModel { ShowMissingShx = null };

                model.ApplySettings(new GlobalSettings { Language = "vi" });
                Assert.Same(Vi, CadUiLanguage.Current);

                // Reset to the defaults: they name no language, and the one in use stays, in the file too.
                model.ApplySettings(new GlobalSettings());
                Assert.Same(Vi, CadUiLanguage.Current);
                Assert.Equal("vi", model.Settings.Language);

                model.ApplySettings(new GlobalSettings { Language = "th" });
                Assert.Same(CadLanguage.English, CadUiLanguage.Current);
            });

        [Fact]
        public void AChangeOfLanguageWhileACommandWaitsForAPointChangesNothingAProgramReads() =>
            OnWindowThread(() =>
            {
                var model = new MainViewModel { ShowMissingShx = null };
                model.ApplySettings(new GlobalSettings { Language = "en" });
                model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), string.Empty));
                model.Execute("LINE");
                model.Session.Feed("0,0");
                model.Session.Feed("100,0");
                model.RefreshHistory();
                string[] history = model.History.ToArray();
                string[] session = model.Session.History.ToArray();
                string prompt = model.Session.PromptText;
                object command = model.Session.Prompt;
                int entities = model.Session.Document.Database.ModelSpace.Cast<DxfEntity>().Count();

                for (int i = 0; i < 20; i++)
                {
                    CadUiLanguage.Use(i % 2 == 0 ? Vi : CadLanguage.English);
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                }

                CadUiLanguage.Use(Vi);

                Assert.True(model.IsCommandRunning);
                Assert.Same(command, model.Session.Prompt);
                // A program reads the English; the window says the prompt in the language chosen.
                Assert.Equal(prompt, model.Session.PromptText);
                Assert.Equal(CadTexts.In(prompt, Vi), model.Prompt);
                Assert.Equal(history, model.History);
                Assert.Equal(session, model.Session.History);
                Assert.Equal(entities, model.Session.Document.Database.ModelSpace.Cast<DxfEntity>().Count());
                Assert.True(model.Session.Feed("100,100"));
                Assert.Equal(entities + 1, model.Session.Document.Database.ModelSpace.Cast<DxfEntity>().Count());
            });
    }

    internal static class LanguageTestExtensions
    {
        public static void InvalidateVisualOnLanguage(this TextBlock block, object sender, EventArgs e) =>
            block.InvalidateVisual();
    }
}
