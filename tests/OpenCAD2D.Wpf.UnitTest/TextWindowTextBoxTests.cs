using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The text window of TEXTSCR and F2 as a read-only text box, like AutoCAD 2021's: any run of characters is selected and
    /// copied, Copy takes everything where nothing is selected, and the box stands at its end when it opens, when F2 brings it
    /// forward and when a line is written while the reader is at the end, and stays where the reader scrolled to otherwise.
    /// Each window is laid out in a message-only HwndSource, so that none is shown.
    /// </summary>
    public sealed class TextWindowTextBoxTests
    {
        internal static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(120)), "The test did not finish in 120 s.");
            Assert.Null(failure);
        }

        internal static ObservableCollection<string> Lines(int count)
        {
            var lines = new ObservableCollection<string>();

            for (int i = 0; i < count; i++)
            {
                lines.Add("Line " + i + ": the history of the command line");
            }

            return lines;
        }

        /// <summary>The window's content in a message-only HwndSource of 720 by 420 (the window's own size), laid out but not shown.</summary>
        internal sealed class Hosted : IDisposable
        {
            private readonly HwndSource _source;

            public Hosted(ObservableCollection<string> lines)
            {
                Window = new TextWindow(new TextWindowViewModel(lines));
                FrameworkElement body = Window.Body;
                object context = Window.DataContext;
                Window.Content = null;
                body.DataContext = context;
                _source = new HwndSource(
                    new HwndSourceParameters("TextWindowTest")
                    {
                        ParentWindow = new IntPtr(-3),
                        Width = 720,
                        Height = 420,
                        WindowStyle = 0,
                    }
                )
                {
                    RootVisual = body,
                };
            }

            public TextWindow Window { get; }

            public TextBox Box => Descendants(Window.Body).OfType<TextBox>().Single();

            /// <summary>Lays out and lets the queued work that follows a layout (the Loaded event and the scrolls) run.</summary>
            public void Settle()
            {
                Window.Body.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Window.Body.UpdateLayout();
            }

            public bool IsAtEnd => Box.VerticalOffset + Box.ViewportHeight >= Box.ExtentHeight - 1.0;

            public void Dispose()
            {
                _source.Dispose();
                Window.Close();
            }
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                yield return child;

                foreach (DependencyObject below in Descendants(child))
                {
                    yield return below;
                }
            }
        }

        [Fact]
        public void TheHistoryIsOneReadOnlyTextBox_WithTheLinesJoinedByLineBreaks()
        {
            OnSta(() =>
            {
                ObservableCollection<string> lines = Lines(5);
                using (var host = new Hosted(lines))
                {
                    host.Settle();

                    Assert.True(host.Box.IsReadOnly);
                    Assert.Equal(string.Join(Environment.NewLine, lines), host.Box.Text);
                    Assert.Equal(TextWrapping.NoWrap, host.Box.TextWrapping);
                }
            });
        }

        [Fact]
        public void ARunOfCharactersAcrossLinesIsSelectedAndCopied_ExactlyAsSelected()
        {
            OnSta(() =>
            {
                var lines = new ObservableCollection<string> { "alpha one", "bravo two", "charlie three" };
                using (var host = new Hosted(lines))
                {
                    host.Settle();
                    host.Box.Select(3, 10);

                    string expected = host.Box.Text.Substring(3, 10);
                    Assert.Equal("ha one" + Environment.NewLine + "br", expected);
                    Assert.Equal(expected, host.Window.TextForCopy());
                }
            });
        }

        [Fact]
        public void ARunInsideOneWord_IsCopiedAlone()
        {
            OnSta(() =>
            {
                var lines = new ObservableCollection<string> { "Command: LINE", "Specify first point:" };
                using (var host = new Hosted(lines))
                {
                    host.Settle();
                    host.Box.Select(host.Box.Text.IndexOf("LINE", StringComparison.Ordinal), 4);

                    Assert.Equal("LINE", host.Window.TextForCopy());
                }
            });
        }

        [Fact]
        public void WithNothingSelected_CopyTakesEveryLine()
        {
            OnSta(() =>
            {
                var lines = new ObservableCollection<string> { "alpha", "bravo", "charlie" };
                using (var host = new Hosted(lines))
                {
                    host.Settle();
                    host.Box.Select(2, 0);

                    Assert.Equal("alpha\r\nbravo\r\ncharlie", host.Window.TextForCopy());
                }
            });
        }

        [Fact]
        public void Opening_StandsAtTheEnd_NotAtTheTop()
        {
            OnSta(() =>
            {
                using (var host = new Hosted(Lines(300)))
                {
                    host.Settle();

                    Assert.True(host.Box.ExtentHeight > host.Box.ViewportHeight);
                    Assert.True(host.Box.VerticalOffset > 0.0);
                    Assert.True(host.IsAtEnd, "At " + host.Box.VerticalOffset + " of " + host.Box.ExtentHeight);
                }
            });
        }

        [Fact]
        public void ScrollToEndAskedBeforeTheFirstLayout_StillEndsAtTheEnd()
        {
            OnSta(() =>
            {
                using (var host = new Hosted(Lines(300)))
                {
                    host.Window.ScrollToEnd();
                    host.Settle();

                    Assert.True(host.IsAtEnd, "At " + host.Box.VerticalOffset + " of " + host.Box.ExtentHeight);
                }
            });
        }

        [Fact]
        public void BroughtForwardAgainByF2_ItScrollsBackToTheEnd()
        {
            OnSta(() =>
            {
                using (var host = new Hosted(Lines(300)))
                {
                    host.Settle();
                    host.Box.ScrollToVerticalOffset(0.0);
                    host.Settle();
                    Assert.False(host.IsAtEnd);

                    host.Window.ScrollToEnd();
                    host.Settle();

                    Assert.True(host.IsAtEnd);
                }
            });
        }

        [Fact]
        public void ALineWrittenWhileAtTheEnd_IsAddedAtTheEnd_AndFollowed()
        {
            OnSta(() =>
            {
                ObservableCollection<string> lines = Lines(300);
                using (var host = new Hosted(lines))
                {
                    host.Settle();

                    lines.Add("Command: LINE");
                    lines.Add("Specify first point:");
                    host.Settle();

                    Assert.EndsWith(
                        "Command: LINE" + Environment.NewLine + "Specify first point:",
                        host.Box.Text,
                        StringComparison.Ordinal
                    );
                    Assert.Equal(302, host.Box.LineCount);
                    Assert.True(host.IsAtEnd, "At " + host.Box.VerticalOffset + " of " + host.Box.ExtentHeight);
                }
            });
        }

        [Fact]
        public void ALineWrittenWhileTheReaderHasScrolledUp_DoesNotPullThemDown_NorLoseTheirSelection()
        {
            OnSta(() =>
            {
                ObservableCollection<string> lines = Lines(300);
                using (var host = new Hosted(lines))
                {
                    host.Settle();
                    host.Box.ScrollToVerticalOffset(200.0);
                    host.Box.Select(10, 20);
                    host.Settle();
                    double offset = host.Box.VerticalOffset;
                    Assert.Equal(200.0, offset, 0);

                    lines.Add("Command: LINE");
                    host.Settle();

                    Assert.Equal(offset, host.Box.VerticalOffset, 3);
                    Assert.False(host.IsAtEnd);
                    Assert.Equal(10, host.Box.SelectionStart);
                    Assert.Equal(20, host.Box.SelectionLength);
                    Assert.EndsWith("Command: LINE", host.Box.Text, StringComparison.Ordinal);
                }
            });
        }

        [Fact]
        public void ARemovedLine_PutsTheTextRight_AtTheEnd()
        {
            OnSta(() =>
            {
                ObservableCollection<string> lines = Lines(300);
                using (var host = new Hosted(lines))
                {
                    host.Settle();

                    lines.RemoveAt(0);
                    host.Settle();

                    Assert.Equal(string.Join(Environment.NewLine, lines), host.Box.Text);
                    Assert.True(
                        host.IsAtEnd,
                        "At "
                            + host.Box.VerticalOffset
                            + " + "
                            + host.Box.ViewportHeight
                            + " of "
                            + host.Box.ExtentHeight
                    );
                }
            });
        }

        [Fact]
        public void ALineReplacedWhileScrolledUp_KeepsSelectionAndPlace()
        {
            OnSta(() =>
            {
                ObservableCollection<string> lines = Lines(300);
                using (var host = new Hosted(lines))
                {
                    host.Settle();
                    host.Box.ScrollToVerticalOffset(200.0);
                    host.Box.Select(10, 20);
                    host.Settle();
                    double offset = host.Box.VerticalOffset;
                    string text = host.Box.Text;

                    // What a LISP get-function answer does to the line it left open: the same line, longer.
                    lines[lines.Count - 1] += " 10,10";
                    host.Settle();

                    Assert.Equal(offset, host.Box.VerticalOffset, 3);
                    Assert.False(host.IsAtEnd);
                    Assert.Equal(10, host.Box.SelectionStart);
                    Assert.Equal(20, host.Box.SelectionLength);
                    Assert.Equal(text + " 10,10", host.Box.Text);
                }
            });
        }

        [Fact]
        public void ALineReplacedWhileAtTheEnd_StaysAtTheEnd()
        {
            OnSta(() =>
            {
                ObservableCollection<string> lines = Lines(300);
                using (var host = new Hosted(lines))
                {
                    host.Settle();
                    Assert.True(host.IsAtEnd);

                    lines[lines.Count - 1] += " 10,10";
                    host.Settle();

                    Assert.True(host.IsAtEnd, "At " + host.Box.VerticalOffset + " of " + host.Box.ExtentHeight);
                    Assert.EndsWith(" 10,10", host.Box.Text, StringComparison.Ordinal);
                    Assert.Equal(string.Join(Environment.NewLine, lines), host.Box.Text);
                }
            });
        }

        [Fact]
        public void ALineReplacedBeforeTheSelection_MovesTheSelectionWithItsText()
        {
            OnSta(() =>
            {
                ObservableCollection<string> lines = Lines(300);
                using (var host = new Hosted(lines))
                {
                    host.Settle();
                    host.Box.ScrollToVerticalOffset(200.0);
                    int start = host.Box.Text.IndexOf("Line 150:", StringComparison.Ordinal);
                    host.Box.Select(start, 9);
                    host.Settle();
                    string selected = host.Box.SelectedText;
                    double offset = host.Box.VerticalOffset;
                    Assert.False(host.IsAtEnd);

                    lines[3] = "Line 3: a much longer line than it was";
                    host.Settle();

                    Assert.Equal(selected, host.Box.SelectedText);
                    Assert.Equal(string.Join(Environment.NewLine, lines), host.Box.Text);
                    Assert.Equal(offset, host.Box.VerticalOffset, 3);
                }
            });
        }

        [Fact]
        public void ALineReplacedUnderTheSelection_KeepsWhatSurvivesOfIt()
        {
            OnSta(() =>
            {
                var lines = new ObservableCollection<string> { "alpha one", "bravo two", "charlie three" };
                using (var host = new Hosted(lines))
                {
                    host.Settle();
                    host.Box.Select(3, 10);

                    lines[1] = "B";
                    host.Settle();

                    Assert.Equal("alpha one\r\nB\r\ncharlie three", host.Box.Text);
                    Assert.Equal(3, host.Box.SelectionStart);
                    Assert.Equal(9, host.Box.SelectionLength);
                    Assert.Equal("ha one\r\nB", host.Box.SelectedText);
                }
            });
        }

        [Fact]
        public void ALineMadeLongerAtTheEndOfTheSelection_IsNotTakenIntoIt_ButACaretThereFollowsTheText()
        {
            OnSta(() =>
            {
                var lines = new ObservableCollection<string> { "alpha one", "bravo two", "charlie three" };
                using (var host = new Hosted(lines))
                {
                    host.Settle();

                    // "bravo two" selected whole, as a double-click and drag along a line does.
                    host.Box.Select(11, 9);
                    lines[1] += " 10,10";
                    host.Settle();
                    Assert.Equal("bravo two", host.Box.SelectedText);

                    // A caret alone at the end of that line moves to the end of the new one.
                    host.Box.Select(host.Box.Text.IndexOf("two 10,10", StringComparison.Ordinal) + 9, 0);
                    lines[1] += " 20,20";
                    host.Settle();
                    Assert.Equal(0, host.Box.SelectionLength);
                    Assert.Equal(
                        host.Box.Text.IndexOf("\r\ncharlie", StringComparison.Ordinal),
                        host.Box.SelectionStart
                    );
                }
            });
        }

        [Fact]
        public void AUserScrollAfterAReplace_BeforeTheDispatcherIsIdle_StaysWhereTheUserPutIt()
        {
            OnSta(() =>
            {
                ObservableCollection<string> lines = Lines(300);
                using (var host = new Hosted(lines))
                {
                    host.Settle();
                    host.Box.ScrollToVerticalOffset(200.0);
                    host.Box.Select(10, 20);
                    host.Settle();

                    lines[lines.Count - 1] += " 10,10";

                    // The dispatcher runs what the replace queued (the scroll to the caret) but is not yet idle; the reader scrolls.
                    host.Window.Body.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Assert.Equal(200.0, host.Box.VerticalOffset, 3);
                    host.Box.ScrollToVerticalOffset(900.0);
                    host.Window.Body.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    host.Settle();

                    Assert.Equal(900.0, host.Box.VerticalOffset, 3);
                }
            });
        }

        [Fact]
        public void ARefillTheSameTurnAsAReplace_StandsAtTheEnd()
        {
            OnSta(() =>
            {
                ObservableCollection<string> lines = Lines(300);
                using (var host = new Hosted(lines))
                {
                    host.Settle();
                    host.Box.ScrollToVerticalOffset(200.0);
                    host.Box.Select(10, 20);
                    host.Settle();

                    lines[lines.Count - 1] += " 10,10";
                    lines.RemoveAt(5);
                    host.Settle();

                    Assert.Equal(string.Join(Environment.NewLine, lines), host.Box.Text);
                    Assert.True(host.IsAtEnd, "At " + host.Box.VerticalOffset + " of " + host.Box.ExtentHeight);
                }
            });
        }

        [Fact]
        public void TheSelectionDoesNotCoverTheWords_WhateverWayTheRuntimeDrawsIt()
        {
            OnSta(() =>
            {
                using (var host = new Hosted(Lines(3)))
                {
                    Assert.InRange(host.Box.SelectionOpacity, 0.3, 0.7);
                    Assert.Equal(Color.FromRgb(0xE6, 0xE9, 0xED), ((SolidColorBrush)host.Box.SelectionTextBrush).Color);
                }
            });
        }

        [Fact]
        public void TheLinesAreCloseTogether_AsTheCommandHistoryHasThem()
        {
            OnSta(() =>
            {
                using (var host = new Hosted(Lines(20)))
                {
                    host.Settle();
                    TextBox box = host.Box;

                    double step =
                        box.GetRectFromCharacterIndex(box.Text.IndexOf("Line 6:", StringComparison.Ordinal)).Top
                        - box.GetRectFromCharacterIndex(box.Text.IndexOf("Line 5:", StringComparison.Ordinal)).Top;

                    // A line of 12 pixels of Consolas is 14 to 16 tall; the list rows it replaces were 24.
                    Assert.InRange(step, 10.0, 18.0);
                }
            });
        }

        [Fact]
        public void TheModelsApiIsKept_ForTheCommandsAndTheirTests()
        {
            var lines = new ObservableCollection<string> { "a", "b" };
            var model = new TextWindowViewModel(lines);

            Assert.Same(lines, model.Lines);
            Assert.Equal("Text Window", model.Title);
            Assert.Equal("a\r\nb", model.TextToCopy(null));
            Assert.Equal("b", model.TextToCopy(new[] { "b" }));
        }
    }

    /// <summary>
    /// The speed of the text window with a long history, run alone after the rest. A text box that has a UI Automation client
    /// listening (a screen reader, Narrator, a UI test driver, remote-support software: any program in the session that watches
    /// Value changes) reads its whole text twice for every change, to tell the client the old value and the new: 15 s for 1 000
    /// one-line appends at 10 000 lines, with 1 175 full collections, where it takes 18 ms with none listening (a probe of a bare
    /// read-only TextBox, in both cases). So the test keeps the work that a listener makes quadratic to a few hundred changes, puts the
    /// many lines in one change (as the view model does, a run of lines being one event), and says in its message whether a client
    /// was listening: the full Wpf suite once failed with 91 s in this test, the loop of 10 000 one-line appends it had.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class TextWindowSpeedTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        [Trait("Category", "Timing")]
        public void TenThousandLines_Open_ARunOfThemComesAtOnce_AndLinesComeOneByOne_WithoutStalling()
        {
            bool listening = System.Windows.Automation.Peers.AutomationPeer.ListenerExists(
                System.Windows.Automation.Peers.AutomationEvents.PropertyChanged
            );
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            GlobalSettings settings = model.Settings.Clone();
            settings.CommandHistoryLinesKept = 100000;
            model.ApplySettings(settings);
            model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "speed.dxf"));

            for (int i = 0; i < 10000; i++)
            {
                model.Session.Write("Line " + i + ": the history of the command line");
            }

            model.RefreshHistory();
            Assert.True(model.History.Count >= 10000);

            long openMs = 0;
            long burstMs = 0;
            long oneByOneMs = 0;
            long replacedMs = 0;
            TextWindowTextBoxTests.OnSta(() =>
            {
                // The first window of a process loads the XAML and the theme, about a second; it is not what is timed.
                using (var warm = new TextWindowTextBoxTests.Hosted(new ObservableCollection<string>()))
                {
                    warm.Settle();
                }

                var watch = Stopwatch.StartNew();

                using (var host = new TextWindowTextBoxTests.Hosted(model.History))
                {
                    host.Settle();
                    openMs = watch.ElapsedMilliseconds;

                    // A thousand lines written by one command (LIST of many objects): one event, one change of the text.
                    watch.Restart();

                    for (int i = 0; i < 1000; i++)
                    {
                        model.Session.Write("Answer " + i);
                    }

                    model.RefreshHistory();
                    host.Settle();
                    burstMs = watch.ElapsedMilliseconds;
                    Assert.True(host.IsAtEnd);

                    // A hundred lines written one at a time, each a change of the text.
                    watch.Restart();

                    for (int i = 0; i < 100; i++)
                    {
                        model.Say("More " + i);
                        host.Settle();
                    }

                    oneByOneMs = watch.ElapsedMilliseconds;
                    Assert.True(host.IsAtEnd);

                    // A hundred answers to a LISP get-function, each making the last line longer.
                    watch.Restart();

                    for (int i = 0; i < 100; i++)
                    {
                        model.History[model.History.Count - 1] += " " + i;
                        host.Settle();
                    }

                    replacedMs = watch.ElapsedMilliseconds;
                    Assert.True(host.IsAtEnd);
                    Assert.Equal(string.Join(Environment.NewLine, model.History), host.Box.Text);
                }
            });

            string said =
                "10 000 lines open "
                + openMs
                + " ms, 1 000 in one event "
                + burstMs
                + " ms, 100 one by one "
                + oneByOneMs
                + " ms, 100 replaced "
                + replacedMs
                + " ms"
                + (listening ? " (a UI Automation client was listening)" : string.Empty);
            Console.WriteLine("text window: " + said);
            Assert.True(openMs < 2000, "Opening took " + openMs + " ms: " + said);
            Assert.True(burstMs < 2000, "A run of lines took " + burstMs + " ms: " + said);
            Assert.True(oneByOneMs < 5000, "Lines one by one took " + oneByOneMs + " ms: " + said);
            Assert.True(replacedMs < 5000, "A hundred replaced lines took " + replacedMs + " ms: " + said);
        }
    }
}
