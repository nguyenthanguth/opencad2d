using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What the window does for the AutoLISP of office routines: <c>acad_colordlg</c> answered by the Select Color dialog,
    /// <c>startapp</c> starting a program, and ACADLSPASDOC deciding whether <c>acad.lsp</c> loads into every drawing that
    /// opens. Driven with no window; no dialog is shown and no program started.
    /// </summary>
    public sealed class LispOfficeRoutinesWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened(Action<GlobalSettings> settings = null)
        {
            var model = new MainViewModel();
            model.LoadSecurity.SecureLoad = 0;

            if (settings != null)
            {
                GlobalSettings changed = model.Settings.Clone();
                changed.SecureLoad = 0;
                settings(changed);
                model.ApplySettings(changed);
            }

            Assert.True(model.Open(NewDrawing()));
            return model;
        }

        private string NewDrawing() =>
            _folder.Write("room-" + Guid.NewGuid().ToString("N") + ".dxf", TestFiles.Room(out _, out _));

        [Fact]
        public void VlaSaveAs_OverTheFileOfAnotherOpenDrawing_IsRefusedAsSaveAsIs()
        {
            MainViewModel model = Opened();
            string other = NewDrawing();
            Assert.True(model.Open(other));
            byte[] before = File.ReadAllBytes(other);
            Assert.True(model.Open(NewDrawing()));
            CadDocument shown = model.Document;

            model.Execute("(progn (vl-load-com) (setq doc (vla-get-ActiveDocument (vlax-get-acad-object))) (princ))");
            model.Execute("(vla-SaveAs doc \"" + other.Replace('\\', '/') + "\" ac2018_dxf)");

            Assert.Equal(
                "; error: Automation Error. "
                    + Path.GetFileName(other)
                    + " is open as another drawing; close it first.",
                model.History.Last()
            );
            Assert.Equal(before, File.ReadAllBytes(other));
            Assert.Same(shown, model.Document);
        }

        [Fact]
        public void VlaSaveAs_ListsTheDrawingByItsNewFile_AndRemovesTheCopiesOfTheOld()
        {
            string autosave = Path.Combine(_folder.FullPath, "Autosave");
            MainViewModel model = Opened(s =>
            {
                s.AutosaveMinutes = 5;
                s.AutosaveFolder = autosave;
            });
            string old = NewDrawing();
            Assert.True(model.Open(old));
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("100,100");
            model.Enter();
            string copy = Assert.Single(model.Autosave());
            CadDocument drawing = model.Document;
            string next = Path.Combine(_folder.FullPath, "next.dxf");

            model.Execute("(progn (vl-load-com) (setq doc (vla-get-ActiveDocument (vlax-get-acad-object))) (princ))");
            model.Execute("(progn (vla-SaveAs doc \"" + next.Replace('\\', '/') + "\" ac2018_dxf) (princ))");

            Assert.True(File.Exists(next));
            Assert.False(File.Exists(copy));
            Assert.True(model.Open(old));
            Assert.NotSame(drawing, model.Document);
            Assert.True(model.Open(next));
            Assert.Same(drawing, model.Document);
        }

        [Fact]
        public void VlaSaveAs_OfADrawingNotShown_AsksOnlyThatDrawing_AndTellsItsHistory()
        {
            MainViewModel model = Opened();
            CadCommandSession sender = model.Session;
            sender.Feed("(progn (vl-load-com) (setq doc (vla-get-ActiveDocument (vlax-get-acad-object))) (princ))");
            Assert.True(model.Open(NewDrawing()));
            model.Execute("-BEDIT");
            model.Execute("B1");
            Assert.True(model.IsBlockEditing);
            int shown = model.History.Count;
            string next = Path.Combine(_folder.FullPath, "next.dxf");

            sender.Feed("(vla-SaveAs doc \"" + next.Replace('\\', '/') + "\" ac2018_dxf)");

            Assert.True(File.Exists(next), sender.History.Last());
            Assert.Contains(sender.History, l => l.StartsWith("Saved ", StringComparison.Ordinal));
            Assert.DoesNotContain(model.History.Skip(shown), l => l.StartsWith("Saved ", StringComparison.Ordinal));
        }

        [Fact]
        public void AcadColordlg_ShowsSelectColorOnTheColourGiven_AndGivesTheIndexChosen()
        {
            MainViewModel model = Opened();
            SelectColorViewModel seen = null;
            model.PickColor = dialog =>
            {
                seen = dialog;
                dialog.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 30);
                return true;
            };

            model.Execute("(acad_colordlg 1)");

            Assert.Equal("30", model.History.Last());
            Assert.Equal(1, seen.Original.ColorIndex);
            Assert.True(seen.OffersByLayerAndByBlock);
        }

        [Fact]
        public void AcadTruecolordlg_ShowsSelectColorOnTheTrueColourGiven_AndGivesTheOneChosen()
        {
            MainViewModel model = Opened();
            SelectColorViewModel seen = null;
            model.PickColor = dialog =>
            {
                seen = dialog;
                dialog.Color = DxfColor.FromRgb(255, 128, 0);
                return true;
            };

            model.Execute("(acad_truecolordlg '(420 . 255))");

            Assert.Equal("((62 . 30) (420 . 16744448))", model.History.Last());
            Assert.True(seen.Original.IsByColor);
            Assert.Equal(255, seen.Original.Blue);
        }

        [Fact]
        public void AcadColordlg_WithANilFlag_OffersNoByLayerAndByBlock_AndGivesByLayerAs256()
        {
            MainViewModel model = Opened();
            SelectColorViewModel seen = null;
            model.PickColor = dialog =>
            {
                seen = dialog;
                return true;
            };

            model.Execute("(acad_colordlg 7 nil)");

            Assert.False(seen.OffersByLayerAndByBlock);
            Assert.Equal("7", model.History.Last());

            model.PickColor = dialog =>
            {
                dialog.Color = DxfColor.ByLayer;
                return true;
            };

            model.Execute("(acad_colordlg 7)");

            Assert.Equal("256", model.History.Last());

            model.PickColor = dialog =>
            {
                dialog.Color = DxfColor.ByBlock;
                return true;
            };

            model.Execute("(acad_colordlg 7)");

            Assert.Equal("0", model.History.Last());
        }

        [Fact]
        public void AcadColordlg_IsNilForCancelAForTrueColourAndWhereTheWindowHasNoDialog()
        {
            MainViewModel model = Opened();

            model.Execute("(acad_colordlg 1)");
            Assert.Equal("nil", model.History.Last());

            model.PickColor = dialog => false;
            model.Execute("(acad_colordlg 1)");
            Assert.Equal("nil", model.History.Last());

            model.PickColor = dialog =>
            {
                dialog.Color = DxfColor.FromRgb(10, 20, 30);
                return true;
            };
            model.Execute("(acad_colordlg 1)");
            Assert.Equal("nil", model.History.Last());
        }

        [Fact]
        public void Startapp_OfAProgramThatIsNotThere_GivesNil_AndStartsNothing()
        {
            Assert.False(LispApps.Start("no-such-program-fp3.exe", null));
            Assert.False(LispApps.Start("", null));

            MainViewModel model = Opened();
            model.Execute("(startapp \"no-such-program-fp3.exe\" \"x.txt\")");

            Assert.Equal("nil", model.History.Last());
        }

        private MainViewModel TwoDrawings(bool every)
        {
            string support = Path.Combine(_folder.FullPath, "support-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(support);
            File.WriteAllText(Path.Combine(support, "acad.lsp"), "(princ \"[acad]\")", new UTF8Encoding(false));

            MainViewModel model = Opened(s =>
            {
                s.SupportSearchFolders = new[] { support };

                if (every)
                {
                    s.SavedVariables["ACADLSPASDOC"] = "1";
                }
            });
            Assert.Single(model.History, "[acad]");

            Assert.True(model.Open(NewDrawing()));
            return model;
        }

        [Fact]
        public void Acadlspasdoc0_LoadsAcadLspIntoTheFirstDrawingOnly()
        {
            MainViewModel model = TwoDrawings(every: false);

            // each drawing keeps its own history: of all that was written, the file wrote its line for the first drawing only
            Assert.Single(model.HistorySince(0), "[acad]");
        }

        [Fact]
        public void Acadlspasdoc1_LoadsAcadLspIntoEveryDrawingThatOpens()
        {
            MainViewModel model = TwoDrawings(every: true);

            Assert.Equal(2, model.HistorySince(0).Count(l => l == "[acad]"));
        }
    }
}
