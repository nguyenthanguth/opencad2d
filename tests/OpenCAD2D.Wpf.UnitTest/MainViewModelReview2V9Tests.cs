using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The faults of the second review of the main view model (V9): the history of the window after a routine hid its echoes
    /// with CMDECHO 0, REVCLOUD's arc lengths put back to old values by another open drawing, a drawing handed in whose file is
    /// open with changes, and an entry of Recent Input chosen from a menu made before the list changed.
    /// </summary>
    public sealed class MainViewModelReview2V9Tests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened(string settingsFile = null)
        {
            var model = new MainViewModel
            {
                SettingsPath = settingsFile ?? Path.Combine(_folder.FullPath, "settings.json"),
            };
            string room = _folder.Write("room-" + Guid.NewGuid().ToString("N") + ".dxf", TestFiles.Room(out _, out _));
            Assert.True(model.Open(room));
            return model;
        }

        [Fact]
        public void WithCmdEchoOff_TheHistoryOfTheWindowIsTheHistoryOfTheSession_NoEchoShownAndNoLineLost()
        {
            MainViewModel model = Opened();
            model.Execute("(setvar \"CMDECHO\" 0)");
            model.Execute(
                "(defun c:t2 () (command \"_.LINE\" \"0,0\" \"10,0\" \"\") (princ \"\nA\") (command \"_.CIRCLE\" \"0,0\" \"5\") (princ \"\nB\") (princ))"
            );

            model.Execute("T2");

            string[] session = model.Session.History.ToArray();
            Assert.Equal("B", session.Last(l => l.Length > 0));
            Assert.Equal(session.Skip(session.Length - 4), model.History.Skip(model.History.Count - 4));
            Assert.DoesNotContain("_.LINE", model.History);
            Assert.DoesNotContain("_.CIRCLE", model.History);
            Assert.Equal("B", model.History.Last(l => l.Length > 0));
        }

        [Fact]
        public void WithCmdEchoOff_ASingleCommandOfARoutine_LeavesNoEchoInTheWindow()
        {
            MainViewModel model = Opened();
            model.Execute("(setvar \"CMDECHO\" 0)");
            model.Execute("(command \"_.LINE\" \"0,0\" \"10,0\" \"\")");

            Assert.Equal(model.Session.History.Last(), model.History.Last());
            Assert.DoesNotContain("_.LINE", model.History);
        }

        [Fact]
        public void TheArcLengthsOfADrawingOpenedBefore_AreNotPutBackInTheSettingsOnceAnotherDrawingChangedThem()
        {
            string settingsFile = Path.Combine(_folder.FullPath, "settings.json");
            var model = new MainViewModel { SettingsPath = settingsFile };
            model.ApplySettings(
                new GlobalSettings { RevcloudMinimumArcLength = 10.0, RevcloudMaximumArcLength = 20.0 }
            );
            var c = CadDocument.From(new DxfDatabase("AC1027"), "c.dxf");
            var a = CadDocument.From(new DxfDatabase("AC1027"), "a.dxf");
            model.OpenDocument(c);
            model.OpenDocument(a);

            model.Execute("REVCLOUDMINARCLENGTH");
            model.Execute("30");
            model.Execute("REVCLOUDMAXARCLENGTH");
            model.Execute("40");
            Assert.True(model.ShowDocument(c));
            model.Execute("LINE");
            model.Escape();

            Assert.Equal(30.0, model.Settings.RevcloudMinimumArcLength);
            Assert.Equal(40.0, model.Settings.RevcloudMaximumArcLength);
            Assert.Equal(30.0, GlobalSettings.Load(settingsFile).RevcloudMinimumArcLength);
            Assert.Equal(30.0, model.Session.Remembered["revcloud.least"]);
            Assert.Equal(40.0, model.Session.Remembered["revcloud.most"]);
        }

        [Fact]
        public void ADocumentHandedInWhoseFileIsOpenWithChanges_IsRefused_TheOldOneShownAndTheNewOneListedNowhere()
        {
            var model = new MainViewModel();
            string path = Path.Combine(_folder.FullPath, "plan.dxf");
            var first = CadDocument.From(new DxfDatabase("AC1027"), path);
            model.OpenDocument(first);
            Assert.True(
                first
                    .ApplyEdit("LINE", null, scope =>
                        scope.Append(first.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)))
                    )
                    .Succeeded
            );
            var second = CadDocument.From(new DxfDatabase("AC1027"), path);

            model.OpenDocument(second);

            Assert.Same(first, model.Document);
            Assert.Equal(new[] { first }, model.RemoteDocuments());
            Assert.Contains("plan.dxf is open with changes not saved; close it first.", model.History);
        }

        [Fact]
        public void ARecentInputEntryChosenFromAMenuMadeBefore_FeedsTheTextItShows_NotWhatSitsAtItsPlaceNow()
        {
            MainViewModel model = Opened();
            model.StartCommand("CIRCLE");
            model.Execute("0,0");
            model.Execute("10");
            model.StartCommand("LINE");
            model.Execute("1,1");
            model.Execute("2,2");
            model.Escape();
            model.StartCommand("CIRCLE");
            model.Execute("3,3");
            CadMenuItemViewModel recent = model.CanvasMenu().First(i => i.Header == "Recent Input");
            Assert.Equal("10.0000", recent.Items[0].Header);

            // INPUTHISTORYMODE 4 set while the menu is open: one list, and what sits first is the distance of the last point.
            model.Settings.InputHistoryMode = 4;
            Assert.Equal("4.2426", model.Session.RecentInput[0]);
            recent.Items[0].Command.Execute(null);

            Assert.EndsWith(": 10.0000", model.History.Last(), StringComparison.Ordinal);
        }

        [Fact]
        public void ARecentInputEntryChosenFromAMenuMadeAtAnotherPrompt_FeedsNothing()
        {
            MainViewModel model = Opened();
            model.StartCommand("LINE");
            model.Execute("0,0");
            CadMenuItemViewModel recent = model.CanvasMenu().First(i => i.Header == "Recent Input");
            Assert.Equal("0.0000,0.0000", recent.Items[0].Header);

            // A request run while the menu is open answers the prompt: the prompt is another now.
            model.Execute("50,50");
            string last = model.History.Last();
            recent.Items[0].Command.Execute(null);

            Assert.Equal(last, model.History.Last());
        }
    }
}
