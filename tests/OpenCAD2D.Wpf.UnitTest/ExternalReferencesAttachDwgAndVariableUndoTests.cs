using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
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
            // Measured in AutoCAD 2021 accoreconsole: (name, newText, undoneByAutoCad, marksDrawingModified).
            yield return new object[] { "OSMODE", "1", true, false };
            yield return new object[] { "POLARDIST", "10", true, false };
            yield return new object[] { "SNAPTYPE", "1", true, false };
            yield return new object[] { "GRIDSTYLE", "1", true, false };
            yield return new object[] { "SNAPGRIDLEGACY", "1", true, false };
            yield return new object[] { "POLARANG", "45", true, false };
            yield return new object[] { "POLARMODE", "1", true, false };
            yield return new object[] { "POLARADDANG", "15", false, false };
            yield return new object[] { "AUTOSNAP", "0", true, false };
            yield return new object[] { "DYNMODE", "0", true, false };
            yield return new object[] { "QPMODE", "1", true, false };
            yield return new object[] { "QPLOCATION", "1", true, false };
            yield return new object[] { "PICKBOX", "8", true, false };
            yield return new object[] { "GRIPSIZE", "8", true, false };
            yield return new object[] { "GRIPMULTIFUNCTIONAL", "0", true, false };
            yield return new object[] { "APERTURE", "15", true, false };
            yield return new object[] { "ZOOMWHEEL", "1", true, false };
            yield return new object[] { "INPUTSEARCHDELAY", "500", true, false };
            yield return new object[] { "INPUTSEARCHOPTIONFLAGS", "0", true, false };
            yield return new object[] { "GRIPDYNCOLOR", "1", true, false };
            yield return new object[] { "LWDISPLAY", "0", true, true };
            yield return new object[] { "TABLEINDICATOR", "0", true, false };
            yield return new object[] { "SHORTCUTMENU", "0", true, false };
            yield return new object[] { "INPUTHISTORYMODE", "0", true, false };
            yield return new object[] { "SAVETIME", "25", true, false };
            yield return new object[] { "ISAVEBAK", "0", true, false };
            yield return new object[] { "ZOOMFACTOR", "90", true, false };
            yield return new object[] { "SMALLTEXTBARS", "0", false, false };
        }

        [Theory]
        [MemberData(nameof(WindowVariables))]
        public void WindowVariable_SetvarThenUndo_MatchesAutoCad2021(
            string name,
            string newText,
            bool undone,
            bool marksModified
        )
        {
            MainViewModel model = OpenedModel();
            CadCommandSession session = model.Session;
            CadSystemVariable variable = session.Registry.FindVariable(name);
            Assert.NotNull(variable);
            Assert.False(model.Document.IsModified);

            string before = variable.GetValue(session);
            model.Execute("SETVAR");
            model.Execute(name);
            model.Execute(newText);
            string after = variable.GetValue(session);
            Assert.NotEqual(before, after);

            if (undone)
            {
                Assert.True(model.Document.CanUndo, name + " should record an undo step.");

                if (marksModified)
                {
                    Assert.True(model.Document.IsModified, name + " should mark the drawing modified.");
                }
                else
                {
                    Assert.False(model.Document.IsModified, name + " should not mark the drawing modified.");
                }

                model.Execute("U");
                Assert.False(model.Document.CanUndo, name + " should record exactly one undo step.");

                if (marksModified)
                {
                    Assert.True(
                        model.Document.IsModified,
                        name + " undo back to saved state should keep IsModified true (AutoCAD DBMOD)."
                    );
                }
                else
                {
                    Assert.False(
                        model.Document.IsModified,
                        name + " undo back to saved state should keep IsModified false."
                    );
                }
                Assert.Equal(before, variable.GetValue(session));
                Assert.True(model.Document.Redo());

                if (marksModified)
                {
                    Assert.True(model.Document.IsModified, name + " redo should mark the drawing modified.");
                }
                else
                {
                    Assert.False(model.Document.IsModified, name + " redo should not mark the drawing modified.");
                }

                Assert.Equal(after, variable.GetValue(session));
            }
            else
            {
                // AutoCAD 2021 makes a step of every command, one of no edits where U does not take the value back.
                Assert.True(
                    model.Document.CanUndo && model.Document.NextUndo.IsEmpty,
                    name + " should record a step of no edits."
                );
                Assert.False(model.Document.IsModified, name + " should not mark the drawing modified.");
                Assert.Equal(after, variable.GetValue(session));
            }
        }

        [Fact]
        public void Lwdisplay_SetvarMarksDrawingModified_ReplaysThroughDrawingEdits_AndUndoAfterSaveMarksModified()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenedModel();
                Assert.False(model.Document.IsModified);
                Assert.True(model.ShowLineWeights);

                // SETVAR LWDISPLAY 0 writes $LWDISPLAY into the header and marks the drawing modified.
                model.Execute("SETVAR");
                model.Execute("LWDISPLAY");
                model.Execute("0");
                Assert.False(model.ShowLineWeights);
                Assert.Equal("0", model.Document.Database.GetHeader("$LWDISPLAY").Single().Value.Trim());
                Assert.True(model.Document.IsModified);

                // Save, then U: undoing past the saved LWDISPLAY step marks the drawing modified and restores $LWDISPLAY.
                model.Document.SaveAs(Path.Combine(folder.FullPath, "lw.dxf"));
                Assert.False(model.Document.IsModified);

                model.Execute("U");
                Assert.True(model.ShowLineWeights);
                Assert.Equal("1", model.Document.Database.GetHeader("$LWDISPLAY").Single().Value.Trim());
                Assert.True(model.Document.IsModified);

                // Redo returns to the saved value while IsModified stays true (matching AutoCAD DBMOD).
                Assert.True(model.Document.Redo());
                Assert.False(model.ShowLineWeights);
                Assert.True(model.Document.IsModified);

                // Changing LWDISPLAY then drawing a line and undoing the line replays LWDISPLAY and keeps IsModified true.
                model.Execute("SETVAR");
                model.Execute("LWDISPLAY");
                model.Execute("1");
                Assert.True(model.ShowLineWeights);
                Assert.True(model.Document.IsModified);

                model.Execute("LINE");
                model.Execute("0,0");
                model.Execute("10,0");
                model.Execute("");
                Assert.True(model.Document.IsModified);

                model.Execute("U");
                Assert.True(model.ShowLineWeights);
                Assert.Equal("1", model.Document.Database.GetHeader("$LWDISPLAY").Single().Value.Trim());
                Assert.True(model.Document.IsModified);

                model.Execute("U");
                Assert.False(model.ShowLineWeights);
                Assert.Equal("0", model.Document.Database.GetHeader("$LWDISPLAY").Single().Value.Trim());
                Assert.True(model.Document.IsModified);
            }
        }

        [Theory]
        [InlineData("OSMODE", "0")]
        [InlineData("PICKBOX", "12")]
        [InlineData("GRIPSIZE", "9")]
        [InlineData("ORTHOMODE", "1")]
        [InlineData("LWDISPLAY", "0")]
        public void TransparentWindowVariableBeforeLinesFirstSegment_MergesIntoLinesSingleUndoStep(
            string name,
            string newValue
        )
        {
            MainViewModel model = OpenedModel();
            CadCommandSession session = model.Session;
            CadSystemVariable variable = session.Registry.FindVariable(name);
            Assert.NotNull(variable);
            string before = variable.GetValue(session);
            int linesBefore = model.Document.ModelSpace.Block.OfType<DxfLine>().Count();

            model.Execute("LINE");
            model.Execute("'" + name);
            model.Execute(newValue);
            Assert.NotEqual(before, variable.GetValue(session));
            model.Execute("0,0");
            model.Execute("10,0");
            model.Execute("");

            Assert.Equal(linesBefore + 1, model.Document.ModelSpace.Block.OfType<DxfLine>().Count());
            Assert.Equal("LINE", model.Document.NextUndo.Name);

            model.Execute("U");

            Assert.Equal(linesBefore, model.Document.ModelSpace.Block.OfType<DxfLine>().Count());
            Assert.Equal(before, variable.GetValue(session));
            Assert.False(model.Document.CanUndo);
        }

        [Fact]
        public void UndoingVariableOrEntityBackToSavedPoint_KeepsTitleStarAndAsksToSaveOnClose()
        {
            // 1. Drawing variable step (LTSCALE 2 -> U): title star and ask-to-save stay active, matching AutoCAD DBMOD.
            MainViewModel varModel = OpenedModel();
            Assert.False(varModel.HasUnsavedChanges);
            Assert.DoesNotContain("*", varModel.Title);

            varModel.Execute("LTSCALE");
            varModel.Execute("2");
            Assert.True(varModel.HasUnsavedChanges);
            Assert.Contains("*", varModel.Title);

            varModel.Execute("U");
            Assert.Equal(1.0, varModel.Document.Database.Ltscale, 9);
            Assert.True(varModel.Document.IsModified);
            Assert.True(varModel.HasUnsavedChanges);
            Assert.Contains("*", varModel.Title);

            int varAsked = 0;
            varModel.AskSaveChanges = _ =>
            {
                varAsked++;
                return CadSaveChoice.Cancel;
            };
            Assert.False(varModel.CloseDocument());
            Assert.Equal(1, varAsked);

            // 2. Entity step (LINE -> U): title star and ask-to-save stay active, matching AutoCAD DBMOD.
            MainViewModel entModel = OpenedModel();
            entModel.Execute("LINE");
            entModel.Execute("0,0");
            entModel.Execute("10,0");
            entModel.Execute("");
            entModel.Execute("U");

            Assert.True(entModel.Document.IsModified);
            Assert.True(entModel.HasUnsavedChanges);
            Assert.Contains("*", entModel.Title);

            int entAsked = 0;
            entModel.AskSaveChanges = _ =>
            {
                entAsked++;
                return CadSaveChoice.Cancel;
            };
            Assert.False(entModel.CloseDocument());
            Assert.Equal(1, entAsked);
        }
    }
}
