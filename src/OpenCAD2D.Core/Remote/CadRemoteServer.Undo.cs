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
        /// runs: the command is named (the user's, or a program's own run), and the last words say what was not done. Where no command
        /// is named, an edit group is open: the drawing is in the middle of one.
        /// </summary>
        /// <param name="command">The name of the command running; empty where none is, and a group of edits is open.</param>
        /// <param name="nothing">What did not happen, as <c>Nothing was typed.</c>.</param>
        /// <param name="programRun">Whether the command is a program's own run, not the user's.</param>
        /// <returns>The sentence.</returns>
        internal static string BusyWords(string command, string nothing, bool programRun = false) =>
            (
                string.IsNullOrEmpty(command)
                    ? "The app is busy: the drawing is in the middle of an edit group."
                    : "The app is busy with a command" + (programRun ? ": " : " of the user: ") + command + "."
            )
            + " A command is running in the app: end it (answer it or press Esc) and try again. "
            + nothing;

        /// <summary>The words for the command running in a session, or for the group of edits it has open.</summary>
        private string BusyWordsOf(CadCommandSession session, string nothing)
        {
            CadCommand current = session?.Current;
            return BusyWords(current?.Name, nothing, current != null && current.IsProgramRun);
        }

        /// <summary>The words for a drawing that has a command running or a command's group of edits open, or null where it has neither.</summary>
        private string BusyWith(CadDocument document, CadCommandSession session, string nothing) =>
            (session != null && session.IsRunning) || document.IsInGroup ? BusyWordsOf(session, nothing) : null;

        /// <summary>Refuses while a command runs in the drawing or a group of edits is open.</summary>
        private void RefuseIfBusy(CadDocument document, CadCommandSession session, string nothing)
        {
            string busy = BusyWith(document, session, nothing);

            if (busy != null)
            {
                throw new Refusal(busy);
            }
        }

        /// <summary>
        /// Refuses a request that saves the drawing or sets something in it (a layer, a variable, a named view) while a command of the
        /// user runs in it or a group of edits is open: the save of the window ends the running command as Esc does, and a
        /// setting joins its undo step. A request of a run in the run's own drawing is let through, since the command running
        /// there is the run's.
        /// </summary>
        private void RefuseIfBusyUnlessRunOwns(CadDocument document, string nothing)
        {
            if (_runOfRequest == null || !ReferenceEquals(document, _runOfRequest.Document))
            {
                RefuseIfBusy(document, _host.SessionOf(document), nothing);
            }
        }

        /// <summary>
        /// Takes back steps of the drawing, or puts the step taken back forward again, as U and REDO do, with nothing written on the
        /// command line. A group of steps closed by UNDO End counts as one step; a group still open is not left, as U does not leave it.
        /// </summary>
        private JsonObject UndoOrRedo(CadDocument document, JsonObject request, bool redo)
        {
            CadCommandSession session = _host.SessionOf(document);
            // A redo puts back all that the undo before it took, as REDO after U 3 puts back three steps.
            long count = redo ? Math.Max(1, document.LastUndoBatch) : request.GetLong("count", 1);

            if (!redo && (count < 1 || count > MostUndoSteps))
            {
                throw new Refusal("The steps to undo are from 1 to " + MostUndoSteps + ".");
            }

            RefuseIfBusy(document, session, redo ? "Nothing was redone." : "Nothing was undone.");

            var names = new List<string>();
            bool atGroupStart = false;

            // The drawing is read once, after the last step, as UNDO 10 reads it.
            document.TakeTogether(!redo, () =>
            {
                for (long i = 0; i < count; i++)
                {
                    // As U: nothing from before a group still open is taken back.
                    if (!redo && document.IsAtUndoGroupStart)
                    {
                        atGroupStart = true;
                        break;
                    }

                    string name = redo ? document.NextRedoLabel : document.NextUndoLabel;

                    if (name == null || !(redo ? document.Redo() : document.Undo()))
                    {
                        break;
                    }

                    names.Add(name);
                }
            });

            // What a redo, the program's or a typed REDO, puts back.
            if (!redo && names.Count > 0)
            {
                document.LastUndoBatch = names.Count;
                document.UndoTookNothingAt = -1;
            }

            // U's own telling that the list is at its beginning, as UndoSteps in the command makes it: after a step asked for that was
            // not there, a typed U finds nothing to undo until a redo puts a step again.
            if (
                !redo
                && !atGroupStart
                && (names.Count < count || (names.Count > 0 && document.UndoControl == CadUndoControl.One))
            )
            {
                document.UndoListEnded = true;
            }

            return new JsonObject().Set("done", names.Count > 0).Set("name", string.Join(" ", names));
        }

        /// <summary>
        /// Begins or ends a group of undo steps, as UNDO BEgin and UNDO End do. A begin is refused while a command of the user runs,
        /// whose step it would join; an end is not, so that a group a program opened is always closed. The group a connection begins
        /// is noted on it, to be closed when the connection goes away (<see cref="ReleaseConnectionHolds"/>). A cancel ends the group the
        /// connection began and takes back the steps it made (<see cref="CadDocument.CancelUndoGroup"/>), and is never refused either.
        /// </summary>
        private JsonObject UndoGroupOf(Connection connection, CadDocument document, JsonObject request)
        {
            string action = request.GetString("action");

            if (action == "begin")
            {
                RefuseIfBusy(document, _host.SessionOf(document), "Nothing was grouped.");

                document.BeginUndoGroup();

                if (connection != null)
                {
                    if (connection.UndoGroups == null)
                    {
                        connection.UndoGroups = new List<KeyValuePair<WeakReference<CadDocument>, int>>();
                    }

                    // A begin closes the group open before it, so a connection holds at most one group of a drawing.
                    ForgetUndoGroup(connection, document);
                    connection.UndoGroups.Add(
                        new KeyValuePair<WeakReference<CadDocument>, int>(
                            new WeakReference<CadDocument>(document),
                            document.UndoGroupId
                        )
                    );
                }
            }
            else if (action == "end")
            {
                document.EndUndoGroup();
                ForgetUndoGroup(connection, document);
            }
            else if (action == "cancel")
            {
                // Only the group this connection began is cancelled; while a command runs nothing is taken back (as the group of an
                // end, it is closed), since the step of the command would be the one undone.
                int id = HeldUndoGroup(connection, document);
                bool taken = false;

                if (id != 0)
                {
                    if (BusyWith(document, _host.SessionOf(document), string.Empty) == null)
                    {
                        taken = document.CancelUndoGroup(id);
                    }
                    else if (document.UndoGroupId == id)
                    {
                        document.EndUndoGroup();
                    }
                }

                ForgetUndoGroup(connection, document);
                return new JsonObject().Set("done", true).Set("taken", taken);
            }
            else
            {
                throw new Refusal("The action of an undo group is begin, end or cancel.");
            }

            return new JsonObject().Set("done", true);
        }

        /// <summary>The number of the group of undo steps <paramref name="connection"/> holds on <paramref name="document"/>, 0 where it holds none.</summary>
        private static int HeldUndoGroup(Connection connection, CadDocument document)
        {
            List<KeyValuePair<WeakReference<CadDocument>, int>> groups = connection?.UndoGroups;

            for (int i = (groups?.Count ?? 0) - 1; i >= 0; i--)
            {
                if (groups[i].Key.TryGetTarget(out CadDocument held) && ReferenceEquals(held, document))
                {
                    return groups[i].Value;
                }
            }

            return 0;
        }

        /// <summary>
        /// Begins or ends a dry-run scope on <paramref name="document"/>, tracking the open scope on <paramref name="run"/> where
        /// the tool of a run asks (it ends with the run), else on <paramref name="connection"/>, so that neither a tool that dies
        /// nor a client that disconnects can leave the drawing stuck in dry-run mode.
        /// </summary>
        private JsonObject DryRunOf(
            Connection connection,
            CadRemoteToolRun run,
            CadDocument document,
            JsonObject request
        )
        {
            string action = request.GetString("action");

            if (action == "begin")
            {
                document.BeginDryRun();

                if (run != null)
                {
                    run.DryRuns.Add(document);
                }
                else if (connection != null)
                {
                    if (connection.DryRuns == null)
                    {
                        connection.DryRuns = new List<WeakReference<CadDocument>>();
                    }

                    connection.DryRuns.Add(new WeakReference<CadDocument>(document));
                }
            }
            else if (action == "end")
            {
                // Only a level this owner began is ended: one begun by another holder of the drawing is theirs to end, and ending it
                // here would end it a second time when its owner's run or connection lets go.
                bool held = true;

                if (run != null)
                {
                    held = run.DryRuns.Remove(document);
                }
                else if (connection != null)
                {
                    held = false;

                    for (int i = (connection.DryRuns?.Count ?? 0) - 1; i >= 0; i--)
                    {
                        if (
                            connection.DryRuns[i].TryGetTarget(out CadDocument entry)
                            && ReferenceEquals(entry, document)
                        )
                        {
                            connection.DryRuns.RemoveAt(i);
                            held = true;
                            break;
                        }
                    }
                }

                if (held)
                {
                    document.EndDryRun();
                }
            }
            else
            {
                throw new Refusal("The action of dryRun is begin or end.");
            }

            return new JsonObject().Set("done", true);
        }

        /// <summary>Takes the group of undo steps <paramref name="connection"/> holds on <paramref name="document"/> off its list, if it holds one.</summary>
        private static void ForgetUndoGroup(Connection connection, CadDocument document)
        {
            List<KeyValuePair<WeakReference<CadDocument>, int>> groups = connection?.UndoGroups;

            for (int i = (groups?.Count ?? 0) - 1; i >= 0; i--)
            {
                if (groups[i].Key.TryGetTarget(out CadDocument entry) && ReferenceEquals(entry, document))
                {
                    groups.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Ends what a disconnecting client left open: its dry-run scopes, and the groups of undo steps it began, each only where it
        /// is still the group open (one begun after it by another holder is theirs, and a group the client ended is not ended twice),
        /// so that the next edit of the drawing is a step of its own.
        /// </summary>
        private void ReleaseConnectionHolds(Connection connection)
        {
            List<WeakReference<CadDocument>> held = connection?.DryRuns;
            List<KeyValuePair<WeakReference<CadDocument>, int>> groups = connection?.UndoGroups;

            if ((held == null || held.Count == 0) && (groups == null || groups.Count == 0))
            {
                return;
            }

            try
            {
                Dispatch(() =>
                {
                    // The groups first: a dry run that fails to end must not leave a group open.
                    if (groups != null)
                    {
                        foreach (KeyValuePair<WeakReference<CadDocument>, int> entry in groups)
                        {
                            if (entry.Key.TryGetTarget(out CadDocument doc) && doc.UndoGroupId == entry.Value)
                            {
                                doc.EndUndoGroup();
                            }
                        }

                        groups.Clear();
                    }

                    if (held != null)
                    {
                        foreach (WeakReference<CadDocument> entry in held)
                        {
                            if (entry.TryGetTarget(out CadDocument doc))
                            {
                                doc.EndDryRun();
                            }
                        }

                        held.Clear();
                    }

                    return 0;
                });
            }
            catch (Refusal) { }
            catch (InvalidOperationException) { }
            // The window's dispatcher refuses work once it has shut down, as the app ends, with a TaskCanceledException.
            catch (OperationCanceledException) { }
        }
    }
}
