using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>Waiting for the user to pick a point or objects in a drawing, on the drawing's own command line.</summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>One pick in progress: the command that asks it and what the user answered.</summary>
        private sealed class PickRun
        {
            public CadCommand Command;

            // Set when the command's body is left, however it ends.
            public volatile bool Ended;

            // Set when the user gave an answer, as opposed to ending the command with Esc or Enter.
            public bool Answered;

            // Set when the user pressed Enter (empty answer) rather than Esc (cancel).
            public bool Entered;
            public GeoPoint2 Point;
            public IReadOnlyList<string> Handles = Array.Empty<string>();
        }

        /// <summary>
        /// Asks the user for a point, objects or an object, and waits. It starts a command of its own on the drawing's command
        /// line, which asks the prompt as any command does (so the user's snaps, window selection, pre-selected objects and Esc
        /// work as in AutoCAD), then looks every <see cref="CommandPoll"/> milliseconds whether it has ended, each look its own
        /// dispatch: the thread of the drawings is free for the user between them. The request holds the server-wide lock
        /// while it waits, and <see cref="_picking"/> tells the next client that the app is busy rather than letting it wait
        /// for as long as the user likes.
        /// </summary>
        private JsonObject RunPick(JsonObject request)
        {
            string kind = request.GetString("kind");
            long timeout = request.GetLong("timeout", -1);
            JsonObject at = request.GetObject("base");
            GeoPoint2? basePoint = at == null ? (GeoPoint2?)null : new GeoPoint2(at.GetDouble("x"), at.GetDouble("y"));
            var run = new PickRun();
            CadCommandSession session = null;
            CadDocument document = null;
            string title = string.Empty;
            string prompt = request.GetString("prompt");

            if (kind != "point" && kind != "objects" && kind != "object")
            {
                throw new Refusal("OpenCAD2D does not know the pick " + kind + ": it is of an older version.");
            }

            _picking = true;

            try
            {
                Dispatch(() =>
                {
                    document = Find(request);
                    title = document.Title;

                    if (!ReferenceEquals(document, _host.ActiveDocument))
                    {
                        _host.Activate(document);
                    }

                    session = _host.SessionOf(document);

                    RefuseIfBusy(document, session, "Nothing was picked.");

                    run.Command = PickCommand(run, kind, prompt, basePoint);
                    session.Begin(run.Command);
                    return 0;
                });

                DateTime end = timeout < 0 ? DateTime.MaxValue : Deadline(timeout);

                while (Dispatch(() => Waiting(session, run)) && DateTime.UtcNow < end && !_stopping)
                {
                    Thread.Sleep(CommandPoll);
                }

                bool abandoned = false;
                JsonObject answer = Dispatch(() =>
                {
                    // Still asking: the time is up, or the app is closing. Esc ends the command with what it made, nothing.
                    if (Waiting(session, run))
                    {
                        abandoned = true;
                        title = document.Title;
                        session.EndCommands(CadEndReason.Cancel);
                        return null;
                    }

                    return run.Answered ? PickAnswer(document, kind, run) : null;
                });

                if (answer != null)
                {
                    return answer;
                }

                throw abandoned
                    ? new Refusal(
                        _stopping
                            ? "OpenCAD2D is shutting down."
                            : "The user did not pick in time; the pick was ended in the drawing " + title + "."
                    )
                    : new Refusal(
                        run.Entered ? "The user pressed Enter with no pick." : "The user cancelled the pick.",
                        true
                    );
            }
            finally
            {
                _picking = false;
            }
        }

        private static bool Waiting(CadCommandSession session, PickRun run) =>
            !run.Ended && ReferenceEquals(session.Current, run.Command);

        private static CadCommand PickCommand(PickRun run, string kind, string prompt, GeoPoint2? basePoint) =>
            new CadCommand(
                "REMOTEPICK",
                c => Ending(run, Asking(c, run, kind, prompt, basePoint)),
                usesSelection: kind != "point"
            )
            {
                AsksForCode = true,
            };

        // The body of a pick, with the mark that it ended set whichever way the command line leaves it.
        private static IEnumerable<CadPrompt> Ending(PickRun run, IEnumerable<CadPrompt> body)
        {
            try
            {
                foreach (CadPrompt prompt in body)
                {
                    yield return prompt;
                }
            }
            finally
            {
                run.Ended = true;
            }
        }

        private static IEnumerable<CadPrompt> Asking(
            CadCommandContext c,
            PickRun run,
            string kind,
            string prompt,
            GeoPoint2? basePoint
        )
        {
            if (kind == "point")
            {
                yield return CadPrompt.ForPoint(prompt ?? string.Empty, basePoint);

                if (c.Input.IsPoint)
                {
                    run.Point = c.Input.Point;
                    run.Answered = true;
                }
                else
                {
                    run.Entered = true;
                }
            }
            else if (kind == "objects")
            {
                // Objects on a locked layer are the user's pick all the same: the client reads them, it does not edit them.
                foreach (CadPrompt asked in c.SelectFirst(CadPrompt.ForSelection(prompt)))
                {
                    yield return asked;
                }

                run.Handles = c.Input.Handles;
                run.Answered = true;
            }
            else
            {
                foreach (CadPrompt asked in c.SelectOneFirst(CadPrompt.ForEntity(prompt ?? string.Empty)))
                {
                    yield return asked;
                }

                if (c.Input.Kind == CadInputKind.Selection && c.Input.Handles.Count > 0)
                {
                    run.Handles = c.Input.Handles;
                    run.Answered = true;
                }
                else
                {
                    run.Entered = true;
                }
            }
        }

        private static JsonObject PickAnswer(CadDocument document, string kind, PickRun run)
        {
            if (kind == "point")
            {
                return new JsonObject().Set("x", run.Point.X).Set("y", run.Point.Y).Set("z", 0.0);
            }

            return PackByHandles(document, run.Handles);
        }
    }
}
