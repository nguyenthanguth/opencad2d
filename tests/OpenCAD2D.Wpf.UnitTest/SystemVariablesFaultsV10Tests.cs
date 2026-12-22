using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Faults of the System Variables window found in the second review: the list read again at every prompt of a long run
    /// (put off to when the app is idle, and once for any number of changes), a variable set from outside the window with no
    /// prompt (Remote, MCP, a tool) left showing the old value, the variables every command moves that lit the footer, and
    /// Set with the box left alone changing a value SETVAR shows in other words than it holds.
    /// </summary>
    public sealed class SystemVariablesFaultsV10Tests : IDisposable
    {
        private readonly ITestOutputHelper _output;
        private readonly TestFolder _folder = new TestFolder();
        private readonly List<IDisposable> _disposables = new List<IDisposable>();

        public SystemVariablesFaultsV10Tests(ITestOutputHelper output) => _output = output;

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
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        /// <summary>A dialog whose refreshes are put off as the window's are, into <paramref name="queue"/>, which the test runs as the app would when idle; null for a dialog that reads at once.</summary>
        private SystemVariablesViewModel Shown(MainViewModel model, List<Action> queue)
        {
            var dialog = new SystemVariablesViewModel(model);

            if (queue != null)
            {
                dialog.PostRefresh = queue.Add;
            }

            _disposables.Add(dialog);
            return dialog;
        }

        private static SystemVariableRow Row(SystemVariablesViewModel dialog, string name)
        {
            SystemVariableRow row = dialog.Rows.Single(r => r.Name == name);
            dialog.Selected = row;
            return row;
        }

        private static void RunQueue(List<Action> queue)
        {
            List<Action> run = queue.ToList();
            queue.Clear();

            foreach (Action action in run)
            {
                action();
            }
        }

        /// <summary>How many times the list read every value again, counted by the rule line being told of, which each full read does once and nothing else the loop does.</summary>
        private static Func<int> CountReads(SystemVariablesViewModel dialog)
        {
            int reads = 0;
            dialog.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(SystemVariablesViewModel.RuleText))
                {
                    reads++;
                }
            };
            return () => reads;
        }

        // ---- The list read again at every prompt

        [Fact]
        public void ALispLoopOfCommands_ReadsTheListOnceWhenTheAppIsIdle_NotAtEveryPrompt()
        {
            MainViewModel model = Opened();
            var queue = new List<Action>();
            SystemVariablesViewModel dialog = Shown(model, queue);
            Func<int> reads = CountReads(dialog);

            model.Execute("(repeat 200 (command \"LINE\" '(0 0) '(10 10) \"\"))");

            Assert.True(reads() == 0, reads() + " full reads while the loop ran");
            Assert.Single(queue);

            RunQueue(queue);

            Assert.Equal(1, reads());
            Assert.Empty(queue);
        }

        [Fact]
        public void APromptChange_ThatIsReadWhenIdle_ShowsTheValueAndFlashesTheRow()
        {
            MainViewModel model = Opened();
            var queue = new List<Action>();
            SystemVariablesViewModel dialog = Shown(model, queue);
            SystemVariableRow row = Row(dialog, "LTSCALE");

            model.StartCommand("SETVAR");
            model.Session.Feed("LTSCALE");
            model.Session.Feed("25");
            Assert.Equal("1.0000", row.Value);

            RunQueue(queue);

            Assert.Equal("25.0000", row.Value);
            Assert.True(row.IsFlashing);
            Assert.Equal("25", dialog.TypedText);
        }

        [Fact]
        public void ADialogDisposedBeforeTheAppIsIdle_ReadsNothingWhenItsPostedReadRuns()
        {
            MainViewModel model = Opened();
            var queue = new List<Action>();
            SystemVariablesViewModel dialog = Shown(model, queue);
            Func<int> reads = CountReads(dialog);

            model.Execute("LINE");
            Assert.Single(queue);
            dialog.Dispose();
            RunQueue(queue);

            Assert.Equal(0, reads());
        }

        [Fact]
        public void SetFromTheWindow_ReadsAtOnce_PutsNothingOff_AndFlashesNothing()
        {
            MainViewModel model = Opened();
            var queue = new List<Action>();
            SystemVariablesViewModel dialog = Shown(model, queue);
            SystemVariableRow row = Row(dialog, "LTSCALE");
            dialog.TypedText = "2.5";

            Assert.True(dialog.Set());

            Assert.Equal("2.5000", row.Value);
            Assert.Empty(queue);
            Assert.False(dialog.HasFlashing);
        }

        [Fact]
        public void AnUndo_ReadsAtOnce()
        {
            MainViewModel model = Opened();
            var queue = new List<Action>();
            SystemVariablesViewModel dialog = Shown(model, queue);
            SystemVariableRow row = Row(dialog, "LTSCALE");
            dialog.TypedText = "2.5";
            Assert.True(dialog.Set());

            model.Document.Undo();

            Assert.Equal("1.0000", row.Value);
        }

        [Fact]
        public void TheWindow_ReadsTheListThroughItsDispatcher_WhenTheAppIsIdle_AndNotBefore()
        {
            int before = -1;
            int after = -1;
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    MainViewModel model = Opened();
                    SystemVariablesViewModel dialog = Shown(model, null);
                    var window = new SystemVariablesWindow(dialog);

                    try
                    {
                        Func<int> reads = CountReads(dialog);

                        model.Execute("(repeat 20 (command \"LINE\" '(0 0) '(10 10) \"\"))");
                        before = reads();
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                        after = reads();
                    }
                    finally
                    {
                        window.Close();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            Assert.Null(failure);
            Assert.Equal(0, before);
            Assert.Equal(1, after);
        }

        // ---- A variable set from outside with no prompt

        [Fact]
        public void AVariableSetThroughTheEditor_AsRemoteAndMcpDo_ShowsAndFlashesWhenTheAppIsIdle()
        {
            MainViewModel model = Opened();
            var queue = new List<Action>();
            SystemVariablesViewModel dialog = Shown(model, queue);
            SystemVariableRow row = Row(dialog, "LTSCALE");
            Assert.Equal("1.0000", row.Value);

            model.Session.Editor.SetVariable("LTSCALE", 50.0);

            Assert.Single(queue);
            RunQueue(queue);

            Assert.Equal("50.0000", row.Value);
            Assert.True(row.IsFlashing);
            Assert.Equal("50", dialog.TypedText);
            Assert.Contains("LTSCALE changed outside this window", dialog.StatusText);
        }

        [Fact]
        public void AVariableSetThroughTheEditor_ShowsAtOnce_WhereTheDialogPutsNothingOff()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model, null);
            SystemVariableRow row = Row(dialog, "LTSCALE");

            model.Session.Editor.SetVariable("LTSCALE", 50.0);

            Assert.Equal("50.0000", row.Value);
        }

        // ---- Variables every command moves

        [Fact]
        public void TheVariablesEveryCommandMoves_AreNeverTakenForAChangeFromOutside()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model, null);

            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("30,20");
            model.Execute(string.Empty);

            string[] lit = dialog.Rows.Where(r => r.IsFlashing).Select(r => r.Name).ToArray();
            _output.WriteLine("lit: " + string.Join(", ", lit));
            Assert.True(lit.Length == 0, string.Join(", ", lit));
        }

        // ---- Set with the box left alone

        [Fact]
        public void SetWithTheBoxLeftAlone_KeepsAUseCurrentWord_OfHplayerAndDimlayer()
        {
            MainViewModel model = Opened();
            SystemVariablesViewModel dialog = Shown(model, null);
            Assert.Null(model.Document.HatchSettings.Layer);
            Assert.Null(model.Session.DimLayer);

            foreach (string name in new[] { "HPLAYER", "DIMLAYER" })
            {
                SystemVariableRow row = Row(dialog, name);
                Assert.Contains("use current", row.Value);
                Assert.False(dialog.IsEditing);

                Assert.True(dialog.Set());
                Assert.False(dialog.HasProblem);
            }

            Assert.Null(model.Document.HatchSettings.Layer);
            Assert.Null(model.Session.DimLayer);
            Assert.False(model.Document.CanUndo);
        }

        [Fact]
        public void SetWithTheBoxLeftAlone_KeepsAnAngleAndAPointSetvarShowsRounded()
        {
            MainViewModel model = Opened();
            model.Document.Database.Angbase = 0.123456789;
            model.Document.Database.Insbase = new GeoPoint3(1.23456789, 2.3456789, 0.0);
            SystemVariablesViewModel dialog = Shown(model, null);

            foreach (string name in new[] { "ANGBASE", "INSBASE" })
            {
                Row(dialog, name);
                Assert.False(dialog.IsEditing);
                Assert.True(dialog.Set());
                Assert.False(dialog.HasProblem);
            }

            Assert.Equal(0.123456789, model.Document.Database.Angbase);
            Assert.Equal(1.23456789, model.Document.Database.Insbase.X);
            Assert.Equal(2.3456789, model.Document.Database.Insbase.Y);
            Assert.False(model.Document.CanUndo);
        }

        // ---- The Attach dialog's refusal

        [Theory]
        [InlineData("point")]
        [InlineData("scale")]
        [InlineData("rotation")]
        public void TickingSpecifyOnScreen_TakesAwayTheWordsOfARefusal(string box)
        {
            var database = new GeometryHelper.Dxf.DxfDatabase("AC1032");
            var request = new CadAttachRequest(
                CadDocument.From(database, Path.Combine(_folder.FullPath, "target.dxf")),
                CadAttachKind.Xref
            )
            {
                Action = CadDialogAction.PickPoint,
            };
            var dialog = new AttachReferenceViewModel(request)
            {
                SpecifyPointOnScreen = false,
                SpecifyScaleOnScreen = false,
                SpecifyRotationOnScreen = false,
                X = "10x",
            };

            Assert.False(dialog.Close(CadDialogAction.Ok));
            Assert.Equal("Invalid insertion point.", dialog.Error);

            if (box == "point")
            {
                dialog.SpecifyPointOnScreen = true;
            }
            else if (box == "scale")
            {
                dialog.SpecifyScaleOnScreen = true;
            }
            else
            {
                dialog.SpecifyRotationOnScreen = true;
            }

            Assert.Equal(string.Empty, dialog.Error);
        }
    }
}
