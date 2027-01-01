using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The System Variables window (SYSVDLG): every variable of the drawing shown with its value, kind and where it is kept,
    /// the search and the chips, a value set through SETVAR's own rules (one undo step for a drawing variable, none for the app's;
    /// a refusal in SETVAR's words with the row unchanged), the read-only and command-running states, the list following the
    /// command line, an undo and the status bar, and the window laid out with no window shown.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class SystemVariablesWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();
        private readonly List<IDisposable> _disposables = new List<IDisposable>();

        public void Dispose()
        {
            foreach (IDisposable item in _disposables)
            {
                item.Dispose();
            }

            _folder.Dispose();
        }

        private MainViewModel Opened()
        {
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        private SystemVariablesViewModel Shown(MainViewModel model)
        {
            var dialog = new SystemVariablesViewModel(model);
            _disposables.Add(dialog);
            return dialog;
        }

        private static SystemVariableRow Row(SystemVariablesViewModel dialog, string name)
        {
            SystemVariableRow row = dialog.Rows.Single(r => r.Name == name);
            dialog.Selected = row;
            return row;
        }

        /// <summary>The variable named, picked with <paramref name="text"/> in the box and set.</summary>
        private static bool SetTo(SystemVariablesViewModel dialog, string name, string text)
        {
            Row(dialog, name);
            dialog.TypedText = text;
            return dialog.Set();
        }

        // ---- The list

        [Fact]
        public void TheList_HoldsEveryVariableTheDrawingsCommandLineKnows_SortedByNameOrdinal()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            string[] known = model.Session.Registry.Variables.Select(v => v.Name).ToArray();
            string[] listed = dialog.Rows.Select(r => r.Name).ToArray();

            Assert.True(dialog.HasDrawing);
            Assert.Equal(known.OrderBy(n => n, StringComparer.Ordinal).ToArray(), listed);
            Assert.True(listed.Length > 300);
            Assert.Contains("OSMODE", listed);
            Assert.Contains("PICKBOX", listed);
            Assert.Contains("LTSCALE", listed);
            Assert.Equal("System Variables · " + model.Document.Title, dialog.Title);
        }

        [Fact]
        public void EveryVariable_OfTheEngineAndOfTheWindow_HasADescriptionAKindAndWhereItIsKept()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            Assert.All(dialog.Rows, r => Assert.True(r.Description.Length > 0, r.Name + " has no description."));
            Assert.All(dialog.Rows, r => Assert.True(r.Rule.Length > 0, r.Name + " has no rule."));
            Assert.All(dialog.Rows, r =>
                Assert.Contains(r.KindName, new[] { "Whole number", "Real number", "Text", "Point", "On/off" })
            );
            Assert.All(dialog.Rows, r => Assert.Contains(r.Kept, new[] { "Drawing", "App", "Not saved" }));
            Assert.Equal("On/off", Row(dialog, "LWDISPLAY").KindName);
            Assert.Equal("App", Row(dialog, "PICKBOX").Kept);
            Assert.Equal("App", Row(dialog, "OSMODE").Kept);
            Assert.Equal("Drawing", Row(dialog, "LTSCALE").Kept);
            Assert.Equal("Drawing", Row(dialog, "SNAPBASE").Kept);
            Assert.Equal("Not saved", Row(dialog, "CMDECHO").Kept);
            Assert.Equal("Drawing", Row(dialog, "EXTMIN").Kept);
            Assert.True(Row(dialog, "EXTMIN").IsReadOnly);
        }

        [Fact]
        public void TheChips_CountWhatTheyHold_AndFilterOneAtATime()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            int all = dialog.Rows.Count;

            Assert.Equal(new[] { "All", "Drawing", "App", "Not saved", "Read only" }, dialog.Chips.Select(c => c.Name));
            Assert.Equal("All " + all, dialog.Chips[0].Text);
            Assert.Equal(all, dialog.Chips[1].Count + dialog.Chips[2].Count + dialog.Chips[3].Count);
            Assert.Equal(dialog.Rows.Count(r => r.IsReadOnly), dialog.Chips[4].Count);

            dialog.ChooseChip("App");
            Assert.Equal(dialog.Chips[2].Count, dialog.Rows.Count);
            Assert.All(dialog.Rows, r => Assert.Equal("App", r.Kept));
            Assert.Equal(new[] { false, false, true, false, false }, dialog.Chips.Select(c => c.IsOn));
            Assert.Equal(dialog.Rows.Count + " of " + all + " shown", dialog.StatusText);

            dialog.ChooseChip("Read only");
            Assert.All(dialog.Rows, r => Assert.True(r.IsReadOnly));
            Assert.Contains(dialog.Rows, r => r.Name == "EXTMIN");

            dialog.ChooseChip("All");
            Assert.Equal(all, dialog.Rows.Count);
            Assert.StartsWith(all + " variables · ", dialog.StatusText);
        }

        [Fact]
        public void ASearch_ListsTheNamesThatHoldTheTextFirst_ThenTheDescriptionsThatDo_AndCountsTheChips()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            dialog.SearchText = "ltscale";

            string[] names = dialog.Rows.Select(r => r.Name).ToArray();
            int byName = names.TakeWhile(n => n.IndexOf("LTSCALE", StringComparison.Ordinal) >= 0).Count();
            Assert.True(byName >= 4);
            Assert.Equal(names.Take(byName).OrderBy(n => n, StringComparer.Ordinal), names.Take(byName));
            Assert.Equal(names.Skip(byName).OrderBy(n => n, StringComparer.Ordinal), names.Skip(byName));
            Assert.All(dialog.Rows.Skip(byName), r =>
                Assert.Contains("ltscale", r.Description, StringComparison.OrdinalIgnoreCase)
            );
            Assert.Equal(dialog.Rows.Count, dialog.Chips[0].Count);
            Assert.Equal(
                dialog.Rows.Count + " of " + model.Session.Registry.Variables.Count() + " shown · search ltscale",
                dialog.StatusText
            );

            dialog.SearchText = "EXTM";
            Assert.Equal(new[] { "EXTMAX", "EXTMIN" }, dialog.Rows.Select(r => r.Name).Take(2));
        }

        [Fact]
        public void ASearchThatMatchesNothing_Says_NoVariableMatchesTheText()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            dialog.SearchText = "zzzzqq";

            Assert.Empty(dialog.Rows);
            Assert.True(dialog.NoMatch);
            Assert.Equal("No variable matches \"zzzzqq\".", dialog.NoMatchText);
            Assert.Null(dialog.Selected);
            Assert.False(dialog.CanSet);
        }

        // ---- Setting a value

        [Fact]
        public void ADrawingVariableSet_IsTakenAsSetvarTakesIt_OneUndoStep_AndTheRowFollowsUndo()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            SystemVariableRow row = Row(dialog, "LTSCALE");
            int lines = model.Session.History.Count;

            Assert.Equal("1.0000", row.Value);
            Assert.True(SetTo(dialog, "LTSCALE", "50"));

            Assert.Equal(50.0, model.Document.Database.Ltscale);
            Assert.Equal("50.0000", row.Value);
            Assert.Equal("50", dialog.TypedText);
            Assert.False(dialog.HasProblem);
            Assert.False(row.IsFlashing);
            Assert.Equal("SETVAR", model.Document.NextUndo.Name);
            Assert.Equal(lines, model.Session.History.Count);

            Assert.True(model.Undo());

            Assert.Equal(1.0, model.Document.Database.Ltscale);
            Assert.Equal("1.0000", row.Value);
            Assert.True(row.IsFlashing);
            Assert.False(model.Document.CanUndo);
        }

        [Fact]
        public void AnAppVariableSet_FollowsAutoCadsUndoRule()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            Assert.True(SetTo(dialog, "PICKBOX", "7"));

            Assert.Equal(7, model.Settings.PickboxPixels);
            Assert.Equal("7", Row(dialog, "PICKBOX").Value);
            Assert.True(model.Document.CanUndo);
            Assert.True(model.Undo());
            Assert.Equal(5, model.Settings.PickboxPixels);
            Assert.False(model.Document.CanUndo);

            // POLARADDANG is not undone in AutoCAD 2021.
            Assert.True(SetTo(dialog, "POLARADDANG", "15"));
            Assert.Equal("15", model.Settings.PolarAddedAngles);
            Assert.False(model.Document.CanUndo);
        }

        [Fact]
        public void AValueRefused_SaysWhatSetvarSays_KeepsTheRow_AndAsksForTheBoxToBeSelected()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            string osmode = Row(dialog, "OSMODE").Value;
            int asked = 0;
            dialog.EditRequested += (s, e) => asked++;

            Assert.False(SetTo(dialog, "OSMODE", "40000"));

            Assert.True(dialog.HasProblem);
            Assert.Equal("Requires an integer between 0 and 32767. OSMODE stays " + osmode + ".", dialog.Problem);
            Assert.Equal(osmode, Row(dialog, "OSMODE").Value);
            Assert.Equal("40000", dialog.TypedText);
            Assert.Equal(1, asked);
            Assert.False(model.Document.CanUndo);

            Assert.False(SetTo(dialog, "LTSCALE", "-1"));
            Assert.Equal("Value must be positive and nonzero. LTSCALE stays 1.0000.", dialog.Problem);
            Assert.Equal(1.0, model.Document.Database.Ltscale);
            Assert.False(model.Session.IsRunning);
        }

        [Fact]
        public void TheSentenceOfARefusal_IsTheOneSetvarWritesAtTheCommandLine()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            foreach ((string name, string text) in new[] { ("OSMODE", "40000"), ("LTSCALE", "-1"), ("LUPREC", "99") })
            {
                SetTo(dialog, name, text);
                model.StartCommand("SETVAR");
                model.Session.Feed(name);
                model.Session.Feed(text);
                string typed = model.Session.History[model.Session.History.Count - 1];
                model.Session.Escape();

                Assert.StartsWith(typed, dialog.Problem);
            }
        }

        [Fact]
        public void AVariableReadOnly_GreysTheBox_SwitchesSetOff_AndSaysWhy()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            Row(dialog, "EXTMIN");

            Assert.True(dialog.IsValueLocked);
            Assert.False(dialog.CanSet);
            Assert.False(dialog.Set());
            Assert.Equal(
                "Read only: OpenCAD2D works this value out; it cannot be set. Ctrl+C copies it.",
                dialog.RuleText
            );
            Assert.Equal("The box can still be selected and copied.", dialog.NoteText);
            Assert.Equal("EXTMIN = " + dialog.Selected.Value, dialog.CopyText);
        }

        [Fact]
        public void WhileACommandRuns_SetIsOff_AndTheAmberNoteNamesTheCommand()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            Row(dialog, "LTSCALE");
            Assert.True(dialog.CanSet);
            Assert.False(dialog.IsNoteWarning);

            model.StartCommand("LINE");

            Assert.True(dialog.IsCommandRunning);
            Assert.False(dialog.CanSet);
            Assert.True(dialog.IsNoteWarning);
            Assert.Equal(
                "LINE is running. Finish it, or press Esc on the command line, to set a value here.",
                dialog.NoteText
            );
            dialog.TypedText = "9";
            Assert.False(dialog.Set());
            Assert.Equal(1.0, model.Document.Database.Ltscale);
            Assert.True(model.Session.IsRunning);

            model.Session.Escape();

            Assert.False(dialog.IsCommandRunning);
            Assert.True(dialog.CanSet);
            Assert.False(dialog.IsNoteWarning);
            Assert.StartsWith("In the drawing:", dialog.NoteText);
        }

        [Fact]
        public void WhileAHalfTypedLineOfAutoLispWaits_SetIsOff_AndTheFormIsKept()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            Row(dialog, "LTSCALE");
            model.Session.Feed("(setq half (+ 1");

            dialog.Refresh();

            Assert.True(dialog.IsLispPending);
            Assert.False(dialog.CanSet);
            Assert.True(dialog.IsNoteWarning);
            Assert.StartsWith("A line of AutoLISP is waiting", dialog.NoteText);
            dialog.TypedText = "9";
            Assert.False(dialog.Set());
            Assert.True(model.Session.IsAwaitingLisp);
            Assert.Equal(1.0, model.Document.Database.Ltscale);
        }

        [Fact]
        public void APrintingReactor_DoesNotMakeAnAcceptedSetLookRefused_AndItsLineIsInTheHistory()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            model.Session.Feed("(defun cbp (r a) (princ \"printed-by-reactor\"))");
            model.Session.Feed("(vlr-sysvar-reactor nil '((:vlr-sysVarChanged . cbp)))");
            int lines = model.Session.History.Count;

            Assert.True(SetTo(dialog, "LTSCALE", "7"));

            Assert.False(dialog.HasProblem);
            Assert.Equal(7.0, model.Document.Database.Ltscale);
            Assert.Contains(model.Session.History.Skip(lines), l => l.Contains("printed-by-reactor"));
        }

        [Fact]
        public void ThePaneSaysWhereTheVariableIsKept_AndWhetherASetIsAnUndoStep()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            Row(dialog, "LTSCALE");
            Assert.Equal("Kept in the drawing", dialog.Selected.KeptText);
            Assert.Equal("A real number above 0. Enter sets it; Esc puts back 1.0000.", dialog.RuleText);
            Assert.StartsWith("In the drawing: setting it is one undo step", dialog.NoteText);

            Row(dialog, "PICKBOX");
            Assert.Equal("Kept by the app", dialog.Selected.KeptText);
            Assert.Equal(
                "Kept by the app and saved in its settings: setting it is one undo step; U takes it back and the row follows.",
                dialog.NoteText
            );

            Row(dialog, "POLARADDANG");
            Assert.Equal("Kept by the app", dialog.Selected.KeptText);
            Assert.Equal("Kept by the app and saved in its settings: set at once, not an undo step.", dialog.NoteText);

            Row(dialog, "CMDECHO");
            Assert.Equal("Not saved", dialog.Selected.KeptText);
            Assert.StartsWith("Kept for this session only (not saved): setting it is one undo step", dialog.NoteText);

            Row(dialog, "ERRNO");
            Assert.Equal("Not saved", dialog.Selected.KeptText);
            Assert.Equal("Kept for this session only: set at once, not an undo step, and not saved.", dialog.NoteText);
        }

        // ---- Following the drawing

        [Fact]
        public void ASetvarTypedAtTheCommandLine_ChangesTheRow_WhichFlashesForASecond()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            SystemVariableRow row = Row(dialog, "LTSCALE");
            dialog.TypedText = "typing";
            int lit = 0;
            dialog.Flashed += (s, e) => lit++;

            model.StartCommand("SETVAR");
            model.Session.Feed("LTSCALE");
            model.Session.Feed("25");

            Assert.Equal("25.0000", row.Value);
            Assert.True(row.IsFlashing);
            Assert.True(dialog.HasFlashing);
            Assert.True(lit > 0);
            Assert.Contains("LTSCALE changed outside this window", dialog.StatusText);
            Assert.Equal("typing", dialog.TypedText);

            dialog.ExpireFlashes(DateTime.UtcNow.AddMilliseconds(400));
            Assert.True(row.IsFlashing);

            dialog.ExpireFlashes(DateTime.UtcNow.AddSeconds(2));
            Assert.False(row.IsFlashing);
            Assert.False(dialog.HasFlashing);
            Assert.DoesNotContain("changed outside", dialog.StatusText);
        }

        [Fact]
        public void TheBoxOfTheRowPicked_FollowsTheValue_WhereTheDrafterIsNotTyping()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            Row(dialog, "LTSCALE");
            Assert.Equal("1", dialog.TypedText);

            model.StartCommand("SETVAR");
            model.Session.Feed("LTSCALE");
            model.Session.Feed("25");

            Assert.Equal("25", dialog.TypedText);
            Assert.False(dialog.IsEditing);
        }

        [Fact]
        public void AStatusBarToggle_ChangesItsRow_AndFlashesIt()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            SystemVariableRow ortho = Row(dialog, "ORTHOMODE");
            Assert.Equal("0", ortho.Value);

            model.Toggles.First(t => t.Name == "ORTHO").IsOn = true;

            Assert.Equal("1", ortho.Value);
            Assert.True(ortho.IsFlashing);
        }

        [Fact]
        public void AClockOrTimerVariable_IsNeverTakenForAChangeFromOutside()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);

            dialog.Refresh();
            dialog.Refresh();

            Assert.All(
                dialog.Rows.Where(r =>
                    r.Name == "DATE"
                    || r.Name == "CDATE"
                    || r.Name == "TDINDWG"
                    || r.Name == "VIEWCTR"
                    || r.Name == "VIEWSIZE"
                ),
                r => Assert.False(r.IsFlashing)
            );
            Assert.False(dialog.HasFlashing);
        }

        [Fact]
        public void WithNoDrawing_TheListIsEmpty_AndFillsInWhenOneOpens()
        {
            var model = new MainViewModel();
            SystemVariablesViewModel dialog = Shown(model);

            Assert.False(dialog.HasDrawing);
            Assert.Empty(dialog.Rows);
            Assert.Equal("System Variables", dialog.Title);
            Assert.Equal("No drawing", dialog.StatusText);
            Assert.Equal("No drawing is open", dialog.NoDrawingTitle);
            Assert.Equal(
                "System variables are read through a drawing. Open or start one and the list fills in; the window can stay open meanwhile.",
                dialog.NoDrawingText
            );
            Assert.False(dialog.NoMatch);
            Assert.All(dialog.Chips, c => Assert.Equal(c.Name, c.Text));
            Assert.False(dialog.CanSet);

            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));

            Assert.True(dialog.HasDrawing);
            Assert.True(dialog.Rows.Count > 300);
            Assert.Equal("System Variables · " + model.Document.Title, dialog.Title);
            Assert.NotNull(dialog.Selected);
        }

        [Fact]
        public void TheDrawingShownChanging_ListsItsVariables_AndTheTitleFollows()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            Row(dialog, "LTSCALE");
            string first = model.Document.Title;
            DxfDatabaseWithScale(7.0, out string second);

            Assert.True(model.Open(second));

            Assert.Equal("7.0000", dialog.Rows.Single(r => r.Name == "LTSCALE").Value);
            Assert.Equal("System Variables · " + model.Document.Title, dialog.Title);
            Assert.NotEqual(first, model.Document.Title);
            Assert.Equal("LTSCALE", dialog.Selected.Name);
            Assert.DoesNotContain(dialog.Rows, r => r.IsFlashing);
        }

        private void DxfDatabaseWithScale(double scale, out string path)
        {
            GeometryHelper.Dxf.DxfDatabase database = TestFiles.Room(out _, out _);
            database.Ltscale = scale;
            path = _folder.Write("scaled.dxf", database);
        }

        [Fact]
        public void ADialogThatIsDisposed_StopsFollowingTheDrawing()
        {
            MainViewModel model = Opened();
            var dialog = new SystemVariablesViewModel(model);
            SystemVariableRow row = Row(dialog, "LTSCALE");

            dialog.Dispose();
            model.StartCommand("SETVAR");
            model.Session.Feed("LTSCALE");
            model.Session.Feed("25");

            Assert.Equal("1.0000", row.Value);
        }

        // ---- The keyboard

        [Fact]
        public void TheKeys_MoveInTheList_AndEscPutsBackTheValueThenClearsTheSearchThenLetsTheWindowClose()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            string first = dialog.Rows[0].Name;
            Assert.Equal(first, dialog.Selected.Name);

            dialog.Move(1);
            Assert.Equal(dialog.Rows[1], dialog.Selected);
            dialog.Move(10);
            Assert.Equal(dialog.Rows[11], dialog.Selected);
            dialog.Move(-1000);
            Assert.Equal(dialog.Rows[0], dialog.Selected);
            dialog.Move(int.MaxValue);
            Assert.Equal(dialog.Rows[dialog.Rows.Count - 1], dialog.Selected);
            dialog.Move(-int.MaxValue);
            Assert.Equal(dialog.Rows[0], dialog.Selected);

            Row(dialog, "LTSCALE");
            dialog.SearchText = "ltscale";
            Assert.Equal("LTSCALE", dialog.Selected.Name);
            dialog.TypedText = "123";
            Assert.True(dialog.IsEditing);

            Assert.True(dialog.Escape());
            Assert.Equal("1", dialog.TypedText);
            Assert.Equal("ltscale", dialog.SearchText);

            Assert.True(dialog.Escape());
            Assert.Equal(string.Empty, dialog.SearchText);

            Assert.False(dialog.Escape());
        }

        [Fact]
        public void EscAfterARefusal_PutsBackTheValueAndTakesTheSentenceAway()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            SetTo(dialog, "OSMODE", "40000");
            Assert.True(dialog.HasProblem);

            Assert.True(dialog.Escape());

            Assert.False(dialog.HasProblem);
            Assert.Equal(Row(dialog, "OSMODE").EditText(), dialog.TypedText);
        }

        [Fact]
        public void EnterOnARow_AsksForTheBox_AndCtrlCCopiesNameAndValue()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            int asked = 0;
            dialog.EditRequested += (s, e) => asked++;
            Row(dialog, "LTSCALE");

            dialog.BeginEdit();

            Assert.Equal(1, asked);
            Assert.Equal("LTSCALE = 1.0000", dialog.CopyText);
        }

        [DllImport("user32.dll")]
        private static extern bool GetKeyboardState(byte[] keys);

        [DllImport("user32.dll")]
        private static extern bool SetKeyboardState(byte[] keys);

        /// <summary>Stands in for the presentation source a real key press comes from.</summary>
        private sealed class StandInSource : PresentationSource
        {
            public override Visual RootVisual { get; set; }

            public override bool IsDisposed => false;

            protected override CompositionTarget GetCompositionTargetCore() => null;
        }

        /// <summary>Presses the key down on the list of the window with Ctrl held or not, as the thread's keyboard state says it.</summary>
        private static bool Press(ListBox list, Key key, bool control)
        {
            var state = new byte[256];
            Assert.True(GetKeyboardState(state));
            byte[] before = (byte[])state.Clone();

            try
            {
                state[0x11] = state[0xA2] = control ? (byte)0x80 : (byte)0;
                Assert.True(SetKeyboardState(state));
                var args = new KeyEventArgs(Keyboard.PrimaryDevice, new StandInSource(), 0, key)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent,
                };
                list.RaiseEvent(args);
                return args.Handled;
            }
            finally
            {
                SetKeyboardState(before);
            }
        }

        [Fact]
        public void CtrlCOnTheListOfTheWindow_PutsNameAndValueOnTheClipboardGiven_AndCWithNoCtrlPutsNothing()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            var copied = new List<string>();
            bool plainHandled = true;
            bool ctrlHandled = false;

            OnSta(() =>
            {
                var window = new SystemVariablesWindow(dialog) { WriteClipboardText = copied.Add };

                try
                {
                    FrameworkElement root = window.Body;
                    window.Content = null;
                    root.DataContext = dialog;
                    root.Measure(new Size(900, 560));
                    root.Arrange(new Rect(0, 0, 900, 560));
                    root.UpdateLayout();
                    ListBox list = Descendants(root).OfType<ListBox>().Single();
                    Row(dialog, "LTSCALE");

                    plainHandled = Press(list, Key.C, false);
                    ctrlHandled = Press(list, Key.C, true);
                }
                finally
                {
                    window.Close();
                }
            });

            Assert.False(plainHandled);
            Assert.True(ctrlHandled);
            Assert.Equal("LTSCALE = 1.0000", Assert.Single(copied));
        }

        [Fact]
        public void TheListOfTheWindow_KeepsThePick_WhenTheSearchAndTheChipsReplaceItsRows()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            string[] picks = null;

            OnSta(() =>
            {
                var window = new SystemVariablesWindow(dialog);

                try
                {
                    FrameworkElement root = window.Body;
                    window.Content = null;
                    root.DataContext = dialog;
                    root.Measure(new Size(900, 560));
                    root.Arrange(new Rect(0, 0, 900, 560));
                    root.UpdateLayout();
                    ListBox list = Descendants(root).OfType<ListBox>().Single();
                    Row(dialog, "LTSCALE");
                    dialog.TypedText = "typed";

                    dialog.SearchText = "ltscale";
                    root.UpdateLayout();
                    string byName = (list.SelectedItem as SystemVariableRow)?.Name;
                    dialog.ChooseChip("Drawing");
                    root.UpdateLayout();
                    string byChip = (list.SelectedItem as SystemVariableRow)?.Name;
                    dialog.SearchText = string.Empty;
                    dialog.ChooseChip("App");
                    root.UpdateLayout();
                    string gone = (list.SelectedItem as SystemVariableRow)?.Name;
                    dialog.ChooseChip("All");
                    root.UpdateLayout();
                    picks = new[]
                    {
                        byName,
                        byChip,
                        gone,
                        (list.SelectedItem as SystemVariableRow)?.Name,
                        dialog.Selected?.Name,
                    };
                }
                finally
                {
                    window.Close();
                }
            });

            Assert.Equal("LTSCALE", picks[0]);
            Assert.Equal("LTSCALE", picks[1]);
            Assert.NotNull(picks[2]);
            Assert.NotEqual("LTSCALE", picks[2]);
            Assert.Equal(picks[2], picks[3]);
            Assert.Equal(picks[3], picks[4]);
        }

        // ---- Where the window stands

        [Fact]
        public void ThePlacementOfTheWindow_IsKeptInTheSettingsFile_AndReadBackBesideTheMainWindows()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            var settings = new GlobalSettings
            {
                MainWindow = new CadWindowPlacement(10, 20, 1500, 900, true, 1.0),
                SystemVariablesWindow = new CadWindowPlacement(-300, 60, 700, 450, false, 1.25),
            };

            settings.Save(path);
            GlobalSettings read = GlobalSettings.Load(path);

            Assert.Equal(1500, read.MainWindow.Width);
            Assert.Equal(-300, read.SystemVariablesWindow.Left);
            Assert.Equal(60, read.SystemVariablesWindow.Top);
            Assert.Equal(700, read.SystemVariablesWindow.Width);
            Assert.Equal(450, read.SystemVariablesWindow.Height);
            Assert.False(read.SystemVariablesWindow.IsMaximized);
            Assert.Equal(1.25, read.SystemVariablesWindow.DpiScale);

            new GlobalSettings { MainWindow = settings.MainWindow }.Save(path);
            Assert.DoesNotContain("systemVariablesWindow", File.ReadAllText(path));
            Assert.Null(GlobalSettings.Load(path).SystemVariablesWindow);
        }

        [Fact]
        public void ThePlacementKept_IsWrittenToTheSettingsFileOfTheModel_AndFoundByTheNextDialog()
        {
            string path = Path.Combine(_folder.FullPath, "kept.json");
            var model = new MainViewModel { SettingsPath = path };
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            SystemVariablesViewModel first = Shown(model);
            Assert.Null(first.SavedPlacement);

            first.KeepPlacement(new CadWindowPlacement(100, 120, 760, 480, false, 1.0));

            Assert.Equal(760, GlobalSettings.Load(path).SystemVariablesWindow.Width);
            Assert.Equal(480, Shown(model).SavedPlacement.Height);
        }

        [Fact]
        public void TheWindowOpensWhereItWasLeft_AndOnlyOneOpens()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel first = Shown(model);
            SystemVariablesViewModel second = Shown(model);
            bool same = false;
            double scale = 0.0;
            double width = 0.0;
            double height = 0.0;
            double minWidth = 0.0;
            double minHeight = 0.0;
            WindowStartupLocation where = WindowStartupLocation.CenterOwner;
            bool stillFollowing = true;
            bool openAfterClose = true;

            OnSta(() =>
            {
                var dpiProbe = new Window();

                try
                {
                    scale = VisualTreeHelper.GetDpi(dpiProbe).DpiScaleX;
                }
                finally
                {
                    dpiProbe.Close();
                }
                first.KeepPlacement(new CadWindowPlacement(120, 140, 720, 460, false, scale));
                SystemVariablesWindow opened = SystemVariablesWindow.Open(null, first, w => { });

                try
                {
                    SystemVariablesWindow again = SystemVariablesWindow.Open(null, second, w => { });
                    same = ReferenceEquals(opened, again);
                    stillFollowing = second.HasDrawing;
                    width = opened.Width;
                    height = opened.Height;
                    minWidth = opened.MinWidth;
                    minHeight = opened.MinHeight;
                    where = opened.WindowStartupLocation;
                }
                finally
                {
                    opened.Close();
                }

                openAfterClose = SystemVariablesWindow.IsOpen;
            });

            Assert.True(same);
            Assert.False(stillFollowing);
            Assert.False(openAfterClose);
            Assert.Equal(WindowStartupLocation.Manual, where);
            Assert.Equal(720.0 / scale, width, 0);
            Assert.Equal(460.0 / scale, height, 0);
            Assert.Equal(640.0, minWidth);
            Assert.Equal(400.0, minHeight);
        }

        // ---- The command, the ribbon and the window

        [Fact]
        public void TheSysvdlgCommand_ShowsTheWindowOnce_AndWritesNothingToTheCommandLine()
        {
            MainViewModel model = Opened();
            var shown = new List<SystemVariablesViewModel>();
            model.ShowSystemVariables = dialog =>
            {
                shown.Add(dialog);
                _disposables.Add(dialog);
            };
            int lines = model.Session.History.Count;

            model.StartCommand("SYSVDLG");

            Assert.Single(shown);
            Assert.True(shown[0].HasDrawing);
            Assert.False(model.Session.IsRunning);
            Assert.DoesNotContain(model.Session.History.Skip(lines), l => l.Contains("needs the app"));
        }

        [Fact]
        public void TheSysvdlgCommand_WithNoWindowToShowIt_SaysItNeedsTheApp()
        {
            MainViewModel model = Opened();

            model.StartCommand("SYSVDLG");

            Assert.Equal(
                "The System Variables window needs the app; SETVAR works at the command line.",
                model.Session.History[model.Session.History.Count - 1]
            );
        }

        [Theory]
        [InlineData("System Variables")]
        [InlineData("variables")]
        [InlineData("SYSVDLG")]
        [InlineData("sysv")]
        public void TheAppMenusSearch_FindsTheWindow_ByItsNameAndByWordsOfItsDescription(string typed)
        {
            MainViewModel model = Opened();

            Assert.Contains(model.SearchCommands(typed), r => r.Command == "SYSVDLG");
        }

        [Fact]
        public void TheManageTab_HasASystemVariablesButtonThatStartsSysvdlg_UnderEditAliases()
        {
            string xaml = File.ReadAllText(Path.Combine(DialogXaml.SourceFolder(), "Controls", "CadWorkspace.xaml"));
            int aliases = xaml.IndexOf("CommandParameter=\"ALIASEDIT\"", StringComparison.Ordinal);
            int button = xaml.IndexOf("CommandParameter=\"SYSVDLG\"", StringComparison.Ordinal);

            Assert.True(aliases > 0);
            Assert.True(button > aliases);
            Assert.True(button - aliases < 1200);
            Assert.Contains("ToolTip=\"{local:T ui.workspace.tip.system-variables-sysvdlg-see-and-set}\"", xaml);
            Assert.Equal(
                "System Variables (SYSVDLG): see and set every system variable.",
                CadTexts.Get("ui.workspace.tip.system-variables-sysvdlg-see-and-set")
            );
        }

        [Fact]
        public void TheWindow_LaysOutTheListAndThePane_WithNoWindowShown()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            string[] texts = null;
            int rows = 0;
            string title = null;
            double width = 0;
            double height = 0;
            bool flashPath = false;

            OnSta(() =>
            {
                var window = new SystemVariablesWindow(dialog);

                try
                {
                    title = window.Title;
                    FrameworkElement root = window.Body;
                    window.Content = null;
                    root.DataContext = dialog;
                    root.Measure(new Size(900, 560));
                    root.Arrange(new Rect(0, 0, 900, 560));
                    root.UpdateLayout();
                    width = root.ActualWidth;
                    height = root.ActualHeight;
                    List<DependencyObject> all = Descendants(root).ToList();
                    texts = all.OfType<TextBlock>()
                        .Select(t => t.Text)
                        .Concat(all.OfType<Button>().Select(b => b.Content as string))
                        .Concat(all.OfType<RadioButton>().Select(b => b.Content as string))
                        .ToArray();
                    rows = all.OfType<ListBoxItem>().Count();
                    flashPath = all.OfType<ListBox>().Single().ItemContainerStyle != null;
                }
                finally
                {
                    window.Close();
                }
            });

            Assert.Equal("System Variables · " + model.Document.Title, title);
            Assert.Equal(900, width);
            Assert.Equal(560, height);
            Assert.True(flashPath);
            Assert.True(rows > 5);
            foreach (string head in new[] { "Name ▲", "Value", "Kind", "Kept in", "Close", "Set" })
            {
                Assert.Contains(head, texts);
            }

            Assert.Contains("All " + dialog.Rows.Count, texts);
            Assert.Contains("Read only", texts);
            Assert.Contains(dialog.Rows[0].Name, texts);
        }

        [Fact]
        public void TheWindow_RendersToPictures_OfAnAcceptedPick_ARefusal_AndNoDrawing()
        {
            string folder = Environment.GetEnvironmentVariable("OPENCAD2D_PICTURE_FOLDER");
            string where = string.IsNullOrEmpty(folder) ? _folder.FullPath : folder;
            Directory.CreateDirectory(where);
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model);
            Row(dialog, "LTSCALE");
            dialog.TypedText = "100";
            string accepted = Path.Combine(where, "sysvdlg.png");
            string refused = Path.Combine(where, "sysvdlg-refused.png");
            string none = Path.Combine(where, "sysvdlg-nodrawing.png");
            string flashing = Path.Combine(where, "sysvdlg-live.png");

            OnSta(() =>
            {
                var window = new SystemVariablesWindow(dialog);

                try
                {
                    Action<string> camera = Camera(window);
                    camera(accepted);

                    dialog.ChooseChip("App");
                    SetTo(dialog, "OSMODE", "40000");
                    camera(refused);

                    // The first look of a change from outside while a command runs: ORTHO switched, LINE started.
                    Row(dialog, "PICKBOX");
                    model.Toggles.First(t => t.Name == "ORTHO").IsOn = true;
                    model.StartCommand("LINE");
                    camera(flashing);
                    model.Session.Escape();
                }
                finally
                {
                    window.Close();
                }

                var empty = new SystemVariablesViewModel(new MainViewModel());
                _disposables.Add(empty);
                var emptyWindow = new SystemVariablesWindow(empty);

                try
                {
                    Camera(emptyWindow)(none);
                }
                finally
                {
                    emptyWindow.Close();
                }
            });

            foreach (string file in new[] { accepted, refused, none, flashing })
            {
                Assert.True(new FileInfo(file).Length > 5000, file);
            }
        }

        /// <summary>A camera over a window that is not shown: each call lays its content out at 900 by 560 and saves it as a picture.</summary>
        private static Action<string> Camera(SystemVariablesWindow window)
        {
            FrameworkElement root = window.Body;
            window.Content = null;
            root.DataContext = window.Model;
            return file =>
            {
                root.Measure(new Size(900, 560));
                root.Arrange(new Rect(0, 0, 900, 560));
                root.UpdateLayout();
                var bitmap = new RenderTargetBitmap(900, 560, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(root);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));

                using (FileStream stream = File.Create(file))
                {
                    encoder.Save(stream);
                }
            };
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

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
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
    }

    internal static class SystemVariableRowExtensions
    {
        public static string EditText(this SystemVariableRow row) =>
            row.Value.Length >= 2 && row.Value[0] == '"' ? row.Value.Trim('"') : row.Value;
    }
}
