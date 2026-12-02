using System;
using System.Collections.Generic;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// Taking steps back, putting them forward again and grouping them, for a program that does not want its steps on the command
    /// line: the drawing's own undo list is used, as U, REDO and UNDO BEgin and End use it, and nothing is typed, echoed or put in
    /// the history. A command of the user that runs is never answered for or cancelled: the request is refused.
    /// </summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>The most steps one <c>undo</c> takes back.</summary>
        private const int MostUndoSteps = 1000;

        /// <summary>
        /// The words every tool and request that would type into, or change the undo list of, a drawing refuses with while a command
        /// of the user runs: the command is named, and the last words say what was not done.
        /// </summary>
        /// <param name="command">The name of the command running; empty where it is not known.</param>
        /// <param name="nothing">What did not happen, as <c>Nothing was typed.</c>.</param>
        /// <returns>The sentence.</returns>
        internal static string BusyWords(string command, string nothing) =>
            "The app is busy with a command of the user: "
            + (string.IsNullOrEmpty(command) ? "a command" : command)
            + ". A command is running in the app: end it (answer it or press Esc) and try again. "
            + nothing;

        /// <summary>The words for a drawing that has a command running or a command's group of edits open, or null where it has neither.</summary>
        private static string BusyWith(CadDocument document, CadCommandSession session, string nothing) =>
            session.IsRunning || document.IsInGroup ? BusyWords(session.Current?.Name, nothing) : null;

        /// <summary>
        /// Takes back steps of the drawing, or puts the step taken back forward again, as U and REDO do, with nothing written on the
        /// command line. A group of steps closed by UNDO End counts as one step.
        /// </summary>
        private JsonObject UndoOrRedo(CadDocument document, JsonObject request, bool redo)
        {
            CadCommandSession session = _host.SessionOf(document);
            long count = redo ? 1 : request.GetLong("count", 1);

            if (count < 1 || count > MostUndoSteps)
            {
                throw new Refusal("The steps to undo are from 1 to " + MostUndoSteps + ".");
            }

            string busy = BusyWith(document, session, redo ? "Nothing was redone." : "Nothing was undone.");

            if (busy != null)
            {
                throw new Refusal(busy);
            }

            var names = new List<string>();

            for (long i = 0; i < count; i++)
            {
                string name = redo ? document.NextRedoLabel : document.NextUndoLabel;

                if (name == null || !(redo ? document.Redo() : document.Undo()))
                {
                    break;
                }

                names.Add(name);
            }

            return new JsonObject().Set("done", names.Count > 0).Set("name", string.Join(" ", names));
        }

        /// <summary>
        /// Begins or ends a group of undo steps, as UNDO BEgin and UNDO End do. A begin is refused while a command of the user runs,
        /// whose step it would join; an end is not, so that a group a program opened is always closed.
        /// </summary>
        private JsonObject UndoGroupOf(CadDocument document, JsonObject request)
        {
            string action = request.GetString("action");

            if (action == "begin")
            {
                string busy = BusyWith(document, _host.SessionOf(document), "Nothing was grouped.");

                if (busy != null)
                {
                    throw new Refusal(busy);
                }

                document.BeginUndoGroup();
            }
            else if (action == "end")
            {
                document.EndUndoGroup();
            }
            else
            {
                throw new Refusal("The action of an undo group is begin or end.");
            }

            return new JsonObject().Set("done", true);
        }
    }
}
