using OpenCAD2D;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the tests of a command that changed nothing ask of the undo list. AutoCAD 2021 makes an undo step of every command that
    /// ends, DIST, LIST and a cancelled LINE included, so the list is no longer empty after one: its last step holds no edits.
    /// </summary>
    internal static class UndoSteps
    {
        /// <summary>Asserts that the drawing has no step that changed anything at the end of its undo list: none, or one of no edits.</summary>
        /// <param name="document">The drawing.</param>
        public static void AssertNoEdit(CadDocument document)
        {
            Assert.True(
                !document.CanUndo || document.NextUndo.IsEmpty,
                "The last undo step holds edits: " + document.NextUndo
            );
        }

        /// <summary>
        /// Asserts that the steps made since <paramref name="before"/> was the last are all steps of no edits: those the commands that
        /// changed nothing make. Looked at by taking them back one by one and putting them all again.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="before">The step that was last before the commands.</param>
        public static void AssertOnlyEmptyStepsSince(CadDocument document, CadUndoStep before)
        {
            int taken = 0;

            while (!ReferenceEquals(document.NextUndo, before))
            {
                Assert.True(document.NextUndo.IsEmpty, "A step since holds edits: " + document.NextUndo);
                Assert.True(document.Undo());
                taken++;
            }

            for (int i = 0; i < taken; i++)
            {
                Assert.True(document.Redo());
            }
        }
    }
}
