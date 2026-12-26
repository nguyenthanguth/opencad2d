using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Crash and data-loss faults of the window's save, drawing switch, layout switch and close (crs1): Ctrl+S while a form of
    /// AutoLISP waits inside a command, a switch with such a form pending, a Remote close arriving while "Save changes?" is
    /// open, and the words typed in the MTEXT editor when the drawing or layout is left or the app is closed. Driven through
    /// the view model; no window, no dialog.
    /// </summary>
    public sealed class Crs1SaveSwitchCloseTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static DxfDatabase Plan(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return database;
        }

        private static DxfMText Plate() =>
            new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Contents = "PLATE",
            };

        /// <summary>Starts LINE, gives it a first segment, and leaves the form <paramref name="pending"/> at its prompt.</summary>
        private static void LineWith(MainViewModel model, string pending)
        {
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("10,0");
            model.Session.Feed(pending);
        }

        /// <summary>Opens a drawing in edit of its MTEXT in place, with " 10" typed after PLATE.</summary>
        private static DxfMText EditPlate(MainViewModel model, CadDocument document)
        {
            DxfMText mtext = Assert.Single(document.ModelSpace.Block.OfType<DxfMText>());
            Assert.True(model.EditTextAt(mtext.Handle));
            model.TextEditor.Editor.MoveTo(5);
            model.TextEditor.Editor.Type(" 10");
            Assert.True(model.TextEditor.IsModified);
            return mtext;
        }

        // ---- E4-02: Ctrl+S with a form of AutoLISP pending inside a command ------------------------------------------------

        [Theory]
        [InlineData("(+ 1")]
        [InlineData("(getpoint)")]
        public void CtrlS_WithALispFormPendingInsideALine_SavesAndEndsTheCommand_WithoutThrowing(string pending)
        {
            string path = _folder.Write("plan.dxf", Plan());
            var model = new MainViewModel();
            Assert.True(model.Open(path));
            LineWith(model, pending);

            bool saved = false;
            Exception thrown = Record.Exception(() => saved = model.Save());

            Assert.Null(thrown);
            Assert.True(saved);
            Assert.False(model.Session.IsRunning);
            Assert.False(model.Session.IsLispWaiting);
            Assert.False(model.Document.IsInGroup);
            Assert.False(model.Document.IsModified);
            Assert.Single(DxfDatabase.Open(path).ModelSpace.OfType<DxfLine>());
        }

        [Fact]
        public void CtrlS_OfADrawingStuckInADryRun_SaysWhyOnTheCommandLine_AndDoesNotThrow()
        {
            string path = _folder.Write("plan.dxf", Plan());
            var model = new MainViewModel();
            Assert.True(model.Open(path));
            model.Document.BeginDryRun();

            bool saved = true;
            Exception thrown = Record.Exception(() => saved = model.Save());

            Assert.Null(thrown);
            Assert.False(saved);
            Assert.Contains(model.History, line => line.Contains("dry run"));
        }

        // ---- E4-06: a drawing or layout switch with a form pending --------------------------------------------------------

        [Fact]
        public void SwitchingDrawing_WithALispFormPendingInsideALine_LeavesItWaitingInTheDrawingLeft()
        {
            string a = _folder.Write("a.dxf", Plan());
            string b = _folder.Write("b.dxf", Plan());
            var model = new MainViewModel();
            Assert.True(model.Open(a));
            CadDocument left = model.Document;
            CadCommandSession leftSession = model.Session;
            LineWith(model, "(+ 1");

            Assert.True(model.Open(b));

            // As AutoCAD keeps each drawing's command: shown again, the form is finished and LINE goes on.
            Assert.True(leftSession.IsRunning);
            Assert.True(model.ShowDocument(left));
            model.Execute("2)");
            model.Escape();
            Assert.False(leftSession.IsRunning);
            Assert.False(left.IsInGroup);
        }

        [Fact]
        public void SwitchingLayout_WithALispFormPendingInsideALine_EndsTheCommand()
        {
            string a = _folder.Write("a.dxf", Plan());
            var model = new MainViewModel();
            Assert.True(model.Open(a));
            LineWith(model, "(+ 1");

            model.SelectSpace(model.Document.Spaces.First(s => !s.IsModel));

            Assert.False(model.Session.IsRunning);
            Assert.False(model.Session.IsLispWaiting);
            Assert.False(model.Document.IsInGroup);
        }

        // ---- E4-10: a close arriving while "Save changes?" is open --------------------------------------------------------

        [Fact]
        public void WhileSaveChangesIsAsked_TheWindowCountsAsModalToTheRemoteChannel()
        {
            string path = _folder.Write("plan.dxf", Plan());
            var model = new MainViewModel();
            Assert.True(model.Open(path));
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("10,0");
            model.Enter();
            bool modalWhileAsked = false;
            model.AskSaveChanges = _ =>
            {
                modalWhileAsked = model.IsModalDialogUp;
                return CadSaveChoice.DontSave;
            };

            Assert.False(model.IsModalDialogUp);
            Assert.True(model.CloseDocument());

            Assert.True(modalWhileAsked);
            Assert.False(model.IsModalDialogUp);
        }

        [Fact]
        public void ARemoteCloseDuringSaveChanges_LeavesTheUsersSaveAWholeClose_NotANullReference()
        {
            string path = _folder.Write("plan.dxf", Plan());
            var model = new MainViewModel();
            Assert.True(model.Open(path));
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("10,0");
            model.Enter();
            model.AskSaveChanges = document =>
            {
                model.CloseForRemote(document);
                return CadSaveChoice.Save;
            };

            bool closed = false;
            Exception thrown = Record.Exception(() => closed = model.CloseDocument(model.Document));

            Assert.Null(thrown);
            Assert.True(closed);
            Assert.False(model.HasDocument);
        }

        // ---- E4-07: words typed in the MTEXT editor, kept when the drawing or layout is left or the app closed -----------

        [Fact]
        public void SwitchingDrawing_KeepsTheWordsTypedInTheMTextEditor()
        {
            string a = _folder.Write("a.dxf", Plan(Plate()));
            string b = _folder.Write("b.dxf", Plan());
            var model = new MainViewModel();
            Assert.True(model.Open(a));
            CadDocument edited = model.Document;
            DxfMText mtext = EditPlate(model, edited);

            Assert.True(model.Open(b));

            Assert.Equal("PLATE 10", mtext.Contents);
            Assert.True(edited.IsModified);
            Assert.False(model.IsMTextEditorShown);
        }

        [Fact]
        public void SwitchingLayout_KeepsTheWordsTypedInTheMTextEditor()
        {
            string a = _folder.Write("a.dxf", Plan(Plate()));
            var model = new MainViewModel();
            Assert.True(model.Open(a));
            DxfMText mtext = EditPlate(model, model.Document);

            model.SelectSpace(model.Document.Spaces.First(s => !s.IsModel));

            Assert.Equal("PLATE 10", mtext.Contents);
            Assert.True(model.Document.IsModified);
        }

        [Fact]
        public void ClosingTheDrawing_AsksToSaveTheWordsTypedInTheMTextEditor()
        {
            string a = _folder.Write("a.dxf", Plan(Plate()));
            var model = new MainViewModel();
            Assert.True(model.Open(a));
            EditPlate(model, model.Document);
            int asked = 0;
            model.AskSaveChanges = _ =>
            {
                asked++;
                return CadSaveChoice.Save;
            };

            Assert.True(model.CloseDocument());

            Assert.Equal(1, asked);
            Assert.Equal("PLATE 10", Assert.Single(DxfDatabase.Open(a).ModelSpace.OfType<DxfMText>()).Contents);
        }

        [Fact]
        public void ExitingTheApp_AsksToSaveTheWordsTypedInTheMTextEditor()
        {
            string a = _folder.Write("a.dxf", Plan(Plate()));
            var model = new MainViewModel();
            Assert.True(model.Open(a));
            CadDocument edited = model.Document;
            EditPlate(model, edited);
            CadDocument[] listed = null;
            model.AskSaveAll = documents =>
            {
                listed = documents.ToArray();
                return CadSaveChoice.Save;
            };

            Assert.True(model.ConfirmExit());

            Assert.Equal(new[] { edited }, listed);
            Assert.Equal("PLATE 10", Assert.Single(DxfDatabase.Open(a).ModelSpace.OfType<DxfMText>()).Contents);
        }

        [Fact]
        public void CtrlS_WithTheMTextEditorOpen_SavesTheWordsTyped()
        {
            string a = _folder.Write("a.dxf", Plan(Plate()));
            var model = new MainViewModel();
            Assert.True(model.Open(a));
            EditPlate(model, model.Document);

            Assert.True(model.Save());

            Assert.Equal("PLATE 10", Assert.Single(DxfDatabase.Open(a).ModelSpace.OfType<DxfMText>()).Contents);
            Assert.False(model.Document.IsModified);
        }
    }
}
