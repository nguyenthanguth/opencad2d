using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// External References palette's Attach DWG command (window-free CanExecute and XATTACH dispatch) and every window-kept
    /// system variable's UNDO behaviour measured against AutoCAD 2021's accoreconsole.
    /// </summary>
    public sealed class ExternalReferencesAttachDwgAndVariableUndoTests
    {
        private static MainViewModel OpenedModel()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room.dxf"));
            return model;
        }

        [Fact]
        public void ExternalReferencesAttachDwgCommand_CanExecuteOnlyWithDocument_AndStartsXattach()
        {
            var model = new MainViewModel();
            var palette = new ExternalReferencesViewModel(model);
            Assert.False(palette.AttachDxfCommand.CanExecute(null));

            model.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room.dxf"));
            palette.Refresh();
            Assert.True(palette.AttachDxfCommand.CanExecute(null));

            bool requested = false;
            model.ShowAttachReference = dialog =>
            {
                requested = dialog.IsXref;
                return false;
            };

            palette.AttachDxfCommand.Execute(null);
            Assert.True(requested);
        }

        public static IEnumerable<object[]> WindowVariables()
        {
            // Measured in AutoCAD 2021 accoreconsole: (name, newText, undoneByAutoCad).
            yield return new object[] { "OSMODE", "1", true };
            yield return new object[] { "POLARDIST", "10", true };
            yield return new object[] { "SNAPTYPE", "1", true };
            yield return new object[] { "GRIDSTYLE", "1", true };
            yield return new object[] { "SNAPGRIDLEGACY", "1", true };
            yield return new object[] { "POLARANG", "45", true };
            yield return new object[] { "POLARMODE", "1", true };
            yield return new object[] { "POLARADDANG", "15", false };
            yield return new object[] { "AUTOSNAP", "0", true };
            yield return new object[] { "DYNMODE", "0", true };
            yield return new object[] { "QPMODE", "1", true };
            yield return new object[] { "QPLOCATION", "1", true };
            yield return new object[] { "PICKBOX", "8", true };
            yield return new object[] { "GRIPSIZE", "8", true };
            yield return new object[] { "GRIPMULTIFUNCTIONAL", "0", true };
            yield return new object[] { "APERTURE", "15", true };
            yield return new object[] { "ZOOMWHEEL", "1", true };
            yield return new object[] { "INPUTSEARCHDELAY", "500", true };
            yield return new object[] { "INPUTSEARCHOPTIONFLAGS", "0", true };
            yield return new object[] { "GRIPDYNCOLOR", "1", true };
            yield return new object[] { "LWDISPLAY", "0", true };
            yield return new object[] { "TABLEINDICATOR", "0", true };
            yield return new object[] { "SHORTCUTMENU", "0", true };
            yield return new object[] { "INPUTHISTORYMODE", "0", true };
            yield return new object[] { "SAVETIME", "25", true };
            yield return new object[] { "ISAVEBAK", "0", true };
            yield return new object[] { "ZOOMFACTOR", "90", true };
            yield return new object[] { "SMALLTEXTBARS", "0", false };
        }

        [Theory]
        [MemberData(nameof(WindowVariables))]
        public void WindowVariable_SetvarThenUndo_MatchesAutoCad2021(string name, string newText, bool undone)
        {
            MainViewModel model = OpenedModel();
            CadCommandSession session = model.Session;
            CadSystemVariable variable = session.Registry.FindVariable(name);
            Assert.NotNull(variable);

            string before = variable.GetValue(session);
            model.Execute("SETVAR");
            model.Execute(name);
            model.Execute(newText);
            string after = variable.GetValue(session);
            Assert.NotEqual(before, after);

            if (undone)
            {
                Assert.True(model.Document.CanUndo, name + " should record an undo step.");
                Assert.False(model.Document.IsModified, name + " should not mark the drawing modified.");
                model.Execute("U");
                Assert.False(model.Document.CanUndo, name + " should record exactly one undo step.");
                Assert.False(model.Document.IsModified, name + " undo should not mark the drawing modified.");
                Assert.Equal(before, variable.GetValue(session));
                Assert.True(model.Document.Redo());
                Assert.False(model.Document.IsModified, name + " redo should not mark the drawing modified.");
                Assert.Equal(after, variable.GetValue(session));
            }
            else
            {
                Assert.False(model.Document.CanUndo, name + " should not record an undo step.");
                Assert.Equal(after, variable.GetValue(session));
            }
        }
    }
}
