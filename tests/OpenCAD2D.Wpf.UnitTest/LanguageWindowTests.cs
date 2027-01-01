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
