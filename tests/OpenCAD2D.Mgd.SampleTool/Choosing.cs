using OpenCAD2D.EditorInput;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Core.Application;

namespace SampleTool
{
    /// <summary>Commands that take, or let go, the objects selected before them.</summary>
    public class Choosing
    {
        private static Editor Editor => Application.DocumentManager.MdiActiveDocument.Editor;

        private static void Say()
        {
            PromptSelectionResult result = Editor.SelectImplied();
            Editor.WriteMessage("\nimplied " + result.Status + " " + (result.Value?.Count ?? 0));
        }

        private static void Set() => Editor.SetImpliedSelection(Editor.SelectAll().Value.GetObjectIds());

        /// <summary>Says what was selected before it.</summary>
        [CommandMethod("PSUSE", CommandFlags.UsePickSet)]
        public void Use() => Say();

        /// <summary>Says what was selected before it, which it does not take.</summary>
        [CommandMethod("PSPLAIN")]
        public void Plain() => Say();

        /// <summary>A transparent command that does not take the selection.</summary>
        [CommandMethod("PSTRANS", CommandFlags.Transparent)]
        public void Trans() => Say();

        /// <summary>Selects everything.</summary>
        [CommandMethod("PSSET")]
        public void SetPlain() => Set();

        /// <summary>Asks for a point from a handler of the selection, which is refused, then ends as answered.</summary>
        [CommandMethod("PSASK")]
        public void AskFromHandler()
        {
            Editor editor = Editor;

            void Added(object sender, SelectionAddedEventArgs e)
            {
                try
                {
                    editor.GetPoint("\nAsk: ");
                }
                catch (System.InvalidOperationException)
                {
                    editor.WriteMessage("\nrefused");
                }
            }

            editor.SelectionAdded += Added;

            try
            {
                PromptSelectionResult result = editor.GetSelection();
                editor.WriteMessage("\nanswered " + result.Status);
            }
            finally
            {
                editor.SelectionAdded -= Added;
            }
        }

        /// <summary>Selects everything, from a command that takes a selection.</summary>
        [CommandMethod("PSSETUSE", CommandFlags.UsePickSet)]
        public void SetUse() => Set();
    }
}
