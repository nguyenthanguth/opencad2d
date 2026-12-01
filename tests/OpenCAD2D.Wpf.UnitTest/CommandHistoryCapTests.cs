using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The command history kept in memory is capped, as AutoCAD 2021's is (it keeps the last 400 lines; COPYHIST after 6 000
    /// lines written gave "LINE 5602" first): past <see cref="GlobalSettings.CommandHistoryLinesKept"/> the oldest lines go,
    /// from the one history the command line, the text window and Copy History share, and the windows that show it take the
    /// lines off the top in place, keeping the reader's selection and place.
    /// </summary>
    public sealed class CommandHistoryCapTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Model(int kept)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Keep(model, kept);
            return model;
        }

        private static void Keep(MainViewModel model, int kept)
        {
            GlobalSettings settings = model.Settings.Clone();
            settings.CommandHistoryLinesKept = kept;
            model.ApplySettings(settings);
        }

        private static void Say(MainViewModel model, int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                model.Say("Line " + i + ": the history of the command line");
            }
        }

        // ---- The setting

        [Fact]
        public void TheSetting_IsFourHundredByDefault_HeldBetweenFiftyAndAHundredThousand()
        {
            var settings = new GlobalSettings();
            Assert.Equal(400, settings.CommandHistoryLinesKept);

            settings.CommandHistoryLinesKept = 10;
            Assert.Equal(50, settings.CommandHistoryLinesKept);

            settings.CommandHistoryLinesKept = 5000000;
            Assert.Equal(100000, settings.CommandHistoryLinesKept);
        }

        [Fact]
        public void TheSetting_IsKeptInTheFile_AndAFileWithoutItGivesTheDefault()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            var settings = new GlobalSettings { CommandHistoryLinesKept = 1234 };
            settings.Save(path);

            Assert.Contains("\"historyKept\": 1234", File.ReadAllText(path));
            Assert.Equal(1234, GlobalSettings.Load(path).CommandHistoryLinesKept);

            File.WriteAllText(path, "{ \"input\": { \"historyLines\": 5 } }");
            GlobalSettings old = GlobalSettings.Load(path);
            Assert.Equal(5, old.CommandLineHistoryLines);
            Assert.Equal(400, old.CommandHistoryLinesKept);
        }

        [Fact]
        public void TheGlobalSettingsPage_HasARowForIt_WhichApplies()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Canvas and cursor");

            GlobalSettingRow row = dialog.Row("Canvas and cursor", "Command history kept");

            Assert.Equal("lines", row.Unit);
            Assert.Equal("400", row.Value);

            row.Value = "800";
            Assert.True(dialog.Apply());
            Assert.Equal(800, model.Settings.CommandHistoryLinesKept);
        }

        [Fact]
        public void TheRow_RefusesWhatIsOutsideFiftyToOneHundredThousand_AsTheOtherNumberRowsDo()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Canvas and cursor");
            GlobalSettingRow row = dialog.Row("Canvas and cursor", "Command history kept");

            foreach (string typed in new[] { "0", "-1", "49", "100001", "10" })
            {
                row.Value = typed;

                Assert.True(row.HasError, typed);
                Assert.Equal("The value has to be from 50 to 100000.", row.Error);
                Assert.True(dialog.HasErrors);
                Assert.False(dialog.Apply());
            }

            row.Value = "50";
            Assert.False(row.HasError);
            row.Value = "100000";
            Assert.False(row.HasError);
            Assert.True(dialog.Apply());
            Assert.Equal(100000, model.Settings.CommandHistoryLinesKept);
        }

        // ---- The history of the view model

        [Fact]
        public void PastTheCap_TheOldestLinesGo_AndTheNewestAreKept()
        {
            MainViewModel model = Model(50);

            Say(model, 0, 120);

            Assert.Equal(50, model.History.Count);
            Assert.Equal("Line 70: the history of the command line", model.History[0]);
            Assert.Equal("Line 119: the history of the command line", model.History[49]);
        }

        [Fact]
        public void LinesWrittenAtOnce_AreTrimmedByOneEventAtTheTop()
        {
            MainViewModel model = Model(100);
            Say(model, 0, 100);
            var events = new List<NotifyCollectionChangedEventArgs>();
            model.History.CollectionChanged += (s, e) => events.Add(e);

            // The cap lowered takes a whole run off the top in one event.
            Keep(model, 60);

            NotifyCollectionChangedEventArgs trim = Assert.Single(events);
            Assert.Equal(NotifyCollectionChangedAction.Remove, trim.Action);
            Assert.Equal(0, trim.OldStartingIndex);
            Assert.Equal(40, trim.OldItems.Count);
            Assert.Equal("Line 40: the history of the command line", model.History[0]);
            Assert.Equal(60, model.History.Count);
        }

        [Fact]
        public void CopyHistory_GivesTheKeptLines()
        {
            MainViewModel model = Model(50);
            var written = new List<string>();
            model.WriteClipboardText = written.Add;
            Say(model, 0, 80);

            model.CommandLineMenu(string.Empty).Single(i => i.Header == "Copy History").Command.Execute(null);

            string text = Assert.Single(written);
            Assert.Equal(string.Join(Environment.NewLine, model.History), text);
            Assert.StartsWith("Line 30:", text, StringComparison.Ordinal);
            Assert.Equal(50, text.Split(new[] { Environment.NewLine }, StringSplitOptions.None).Length);
        }

        [Fact]
        public void ALineMadeLongerAfterTheTopWasTrimmed_IsStillSwappedWhereItStands()
        {
            MainViewModel model = Model(50);
            Say(model, 0, 60);

            // The cap is lowered past a line a routine left open; the answer then lengthens it in the history that was trimmed.
            model.History[model.History.Count - 1] += " 10,10";

            Assert.EndsWith(" 10,10", model.History.Last(), StringComparison.Ordinal);
            Assert.Equal(50, model.History.Count);
        }

        [Fact]
        public void WhatTheCommandLineSaidSinceACall_IsFoundAtTheCap_AsBelowIt()
        {
            string missing = Path.Combine(_folder.FullPath, "missing.dxf");
            MainViewModel roomy = Model(1000);
            MainViewModel full = Model(50);
            Say(full, 0, 80);

            // New from a template that is not there: the message is the last line the command line wrote, which at the cap
            // takes the place of the oldest, so a count of the lines before the call cannot find it.
            var below = Assert.Throws<InvalidOperationException>(() => roomy.NewForRemote(missing));
            var at = Assert.Throws<InvalidOperationException>(() => full.NewForRemote(missing));

            Assert.Equal(below.Message, at.Message);
            Assert.NotEqual("Cannot start a drawing from " + missing + ".", at.Message);
            Assert.Equal(50, full.History.Count);
        }

        [Fact]
        public void LinesAdoptedFromTheSessionTogether_AreOneEventAtTheEnd_AndTheCapTakesTheTopOffInTheSameStep()
        {
            MainViewModel model = Model(50);
            model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "history.dxf"));
            Say(model, 0, 10);
            int before = model.History.Count;
            var events = new List<NotifyCollectionChangedEventArgs>();
            model.History.CollectionChanged += (s, e) => events.Add(e);

            // A command that writes a long answer, as LIST of many objects does: the lines come into the history together.
            for (int i = 0; i < 70; i++)
            {
                model.Session.Write("Answer " + i);
            }

            model.RefreshHistory();

            Assert.Equal(2, events.Count);
            Assert.Equal(NotifyCollectionChangedAction.Add, events[0].Action);
            Assert.Equal(70, events[0].NewItems.Count);
            Assert.Equal(NotifyCollectionChangedAction.Remove, events[1].Action);
            Assert.Equal(before + 70 - 50, events[1].OldItems.Count);
            Assert.Equal(50, model.History.Count);
            Assert.Equal("Answer 69", model.History.Last());
            Assert.Equal(before + 70, model.HistoryAdded);
        }

        // ---- The windows

        private static void OnSta(Action test) => TextWindowTextBoxTests.OnSta(test);

        /// <summary>The characters of the first <paramref name="count"/> lines of the history, each with its line break.</summary>
        private static int Characters(MainViewModel model, int count) =>
            model.History.Take(count).Sum(l => l.Length + Environment.NewLine.Length);

        private sealed class Tops
        {
            public int Removed;
        }

        private static Tops Watch(MainViewModel model)
        {
            var tops = new Tops();
            model.History.CollectionChanged += (s, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Remove)
                {
                    tops.Removed += e.OldItems.Count;
                }
            };
            return tops;
        }

        [Fact]
        public void TheTextWindow_TakesTheTopLinesOffInPlace_KeepingTheSelectionAndThePlaceOfTheReader()
        {
            MainViewModel model = Model(1000);
            Say(model, 0, 300);

            OnSta(() =>
            {
                using (var host = new TextWindowTextBoxTests.Hosted(model.History))
                {
                    host.Settle();
                    TextBox box = host.Box;
                    int at = box.Text.IndexOf("Line 150:", StringComparison.Ordinal);
                    box.Select(at, 9);
                    host.Settle();
                    string selected = box.SelectedText;
                    double offset = box.VerticalOffset;
                    double line = box.ExtentHeight / box.LineCount;
                    int removedChars = Characters(model, 50);
                    Assert.False(host.IsAtEnd);
                    Tops tops = Watch(model);

                    Keep(model, 250);
                    host.Settle();

                    Assert.Equal(50, tops.Removed);
                    Assert.Equal(string.Join(Environment.NewLine, model.History), box.Text);
                    Assert.Equal(selected, box.SelectedText);
                    Assert.Equal(at - removedChars, box.SelectionStart);
                    Assert.Equal(offset - 50 * line, box.VerticalOffset, 0);
                    Assert.False(host.IsAtEnd);
                }
            });
        }

        [Fact]
        public void TheTextWindow_ASelectionInsideTheRemovedTop_IsClipped_OneThatReachesIntoItKeepsWhatIsLeft()
        {
            MainViewModel model = Model(1000);
            Say(model, 0, 300);

            OnSta(() =>
            {
                using (var host = new TextWindowTextBoxTests.Hosted(model.History))
                {
                    host.Settle();
                    TextBox box = host.Box;
                    int removedChars = Characters(model, 50);
                    string text = box.Text;

                    // Wholly inside the lines that go: nothing of it is left, and the caret is at the new top.
                    box.Select(10, 20);
                    Keep(model, 250);
                    host.Settle();
                    Assert.Equal(0, box.SelectionStart);
                    Assert.Equal(0, box.SelectionLength);

                    // Starting in the lines that go and ending in the lines that stay: the part that stays.
                    Keep(model, 1000);
                    Say(model, 300, 340);
                    host.Settle();
                    int end = box.Text.IndexOf("Line 70:", StringComparison.Ordinal) + 4;
                    box.Select(0, end);
                    string kept = box.Text.Substring(Characters(model, 20), end - Characters(model, 20));
                    Keep(model, 270);
                    host.Settle();

                    Assert.Equal(0, box.SelectionStart);
                    Assert.Equal(kept, box.SelectedText);
                    Assert.Equal(string.Join(Environment.NewLine, model.History), box.Text);
                    Assert.NotNull(text);
                    Assert.True(removedChars > 0);
                }
            });
        }

        [Fact]
        public void TheTextWindow_AtItsEnd_StaysAtItsEnd_WhenTheTopIsTrimmed()
        {
            MainViewModel model = Model(1000);
            Say(model, 0, 300);

            OnSta(() =>
            {
                using (var host = new TextWindowTextBoxTests.Hosted(model.History))
                {
                    host.Settle();
                    Assert.True(host.IsAtEnd);

                    Say(model, 300, 301);
                    Keep(model, 100);
                    host.Settle();

                    Assert.Equal(string.Join(Environment.NewLine, model.History), host.Box.Text);
                    Assert.True(host.IsAtEnd, "At " + host.Box.VerticalOffset + " of " + host.Box.ExtentHeight);
                }
            });
        }

        [Fact]
        public void TheTextWindow_FollowsEachLineWrittenPastTheCap_WithoutRefilling()
        {
            MainViewModel model = Model(50);
            Say(model, 0, 50);

            OnSta(() =>
            {
                using (var host = new TextWindowTextBoxTests.Hosted(model.History))
                {
                    host.Settle();
                    host.Box.Select(host.Box.Text.Length - 20, 10);
                    string selected = host.Box.SelectedText;

                    // Each line written takes the oldest off the top, in place, and the window stays at its end.
                    Say(model, 50, 53);
                    host.Settle();

                    Assert.Equal(string.Join(Environment.NewLine, model.History), host.Box.Text);
                    Assert.Equal(50, model.History.Count);
                    Assert.True(host.IsAtEnd);
                    Assert.Equal(selected.Length, host.Box.SelectionLength);
                }
            });
        }

        [Fact]
        public void NeitherBox_KeepsAnUndoStack_ForItWouldHoldEveryLineThatWasEverInTheText()
        {
            MainViewModel model = Model(1000);
            Say(model, 0, 300);

            OnSta(() =>
            {
                using (var host = new TextWindowTextBoxTests.Hosted(model.History))
                {
                    host.Settle();
                    Say(model, 300, 320);
                    Keep(model, 100);
                    host.Settle();

                    Assert.False(host.Box.IsUndoEnabled);
                    Assert.False(host.Box.CanUndo);
                }

                var workspace = new CadWorkspace { DataContext = model };
                TextBox history = workspace.HistoryText;
                Say(model, 320, 330);
                Keep(model, 60);
                Assert.False(history.IsUndoEnabled);
                Assert.False(history.CanUndo);
            });
        }

        [Fact]
        public void TheHistoryAboveTheCommandLine_TakesTheTopLinesOffInPlace_KeepingTheSelection()
        {
            MainViewModel model = Model(1000);
            Say(model, 0, 100);

            OnSta(() =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                using (
                    new HwndSource(
                        new HwndSourceParameters("HistoryCap")
                        {
                            ParentWindow = new IntPtr(-3),
                            Width = 1600,
                            Height = 960,
                            WindowStyle = 0,
                        }
                    )
                    {
                        RootVisual = workspace,
                    }
                )
                {
                    Action settle = () =>
                    {
                        workspace.UpdateLayout();
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                        workspace.UpdateLayout();
                    };
                    settle();
                    TextBox box = workspace.HistoryText;
                    int at = box.Text.IndexOf("Line 60:", StringComparison.Ordinal);
                    box.Select(at, 8);
                    settle();
                    int removedChars = Characters(model, 30);
                    string selected = box.SelectedText;
                    box.ScrollToVerticalOffset(900.0);
                    settle();
                    double offset = box.VerticalOffset;
                    double line = box.ExtentHeight / box.LineCount;
                    Assert.False(box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - 1.0);

                    Keep(model, 70);
                    settle();

                    Assert.Equal(string.Join(Environment.NewLine, model.History), box.Text);
                    Assert.Equal(selected, box.SelectedText);
                    Assert.Equal(at - removedChars, box.SelectionStart);
                    Assert.Equal(offset - 30 * line, box.VerticalOffset, 0);
                }
            });
        }
    }

    /// <summary>The speed of trimming the top of a text window that is open on a long history, run alone after the rest.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class CommandHistoryCapSpeedTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        [Trait("Category", "Timing")]
        public void TakingTheOldestOffAHistoryOfAHundredThousandLines_IsOneMove_NotOnePerLine()
        {
            var lines = new CommandHistoryLines();
            lines.AddRange(Enumerable.Range(0, 100000).Select(i => "Line " + i).ToList());
            NotifyCollectionChangedEventArgs seen = null;
            lines.CollectionChanged += (s, e) => seen = e;

            var watch = System.Diagnostics.Stopwatch.StartNew();
            lines.RemoveFirst(99950);
            long ms = watch.ElapsedMilliseconds;

            Console.WriteLine("cap: 99 950 of 100 000 lines off the top " + ms + " ms");
            Assert.Equal(50, lines.Count);
            Assert.Equal("Line 99950", lines[0]);
            Assert.Equal(99950, seen.OldItems.Count);
            Assert.True(ms < 100, "Taking 99 950 lines off took " + ms + " ms.");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TrimmingTheTop_OfAWindowOpenOnTenThousandLines_IsFast()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            GlobalSettings settings = model.Settings.Clone();
            settings.CommandHistoryLinesKept = 100000;
            model.ApplySettings(settings);

            for (int i = 0; i < 10000; i++)
            {
                model.Say("Line " + i + ": the history of the command line");
            }

            long oneRunMs = 0;
            long perLineMs = 0;
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (
                    var warm = new TextWindowTextBoxTests.Hosted(
                        new System.Collections.ObjectModel.ObservableCollection<string>()
                    )
                )
                {
                    warm.Settle();
                }

                using (var host = new TextWindowTextBoxTests.Hosted(model.History))
                {
                    host.Settle();
                    host.Box.ScrollToVerticalOffset(100.0);
                    host.Box.Select(5000, 10);
                    host.Settle();

                    // A thousand lines go in one event, the cap lowered.
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    settings = model.Settings.Clone();
                    settings.CommandHistoryLinesKept = 9000;
                    model.ApplySettings(settings);
                    host.Settle();
                    oneRunMs = watch.ElapsedMilliseconds;
                    Assert.Equal(9000, model.History.Count);

                    // At the cap, each line written takes one off the top: thirty of them.
                    watch.Restart();

                    for (int i = 0; i < 30; i++)
                    {
                        model.Say("More " + i);
                        host.Settle();
                    }

                    perLineMs = watch.ElapsedMilliseconds;
                    Assert.Equal(string.Join(Environment.NewLine, model.History), host.Box.Text);
                }
            });

            Console.WriteLine(
                "cap: a thousand lines off the top "
                    + oneRunMs
                    + " ms, thirty lines written at the cap "
                    + perLineMs
                    + " ms"
            );
            Assert.True(oneRunMs < 2000, "Trimming a thousand lines took " + oneRunMs + " ms.");
            Assert.True(perLineMs < 5000, "Thirty lines at the cap took " + perLineMs + " ms.");
        }
    }
}
