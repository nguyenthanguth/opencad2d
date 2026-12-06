using System;
using ModelContextProtocol;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// The writers of a plan as one undo step that can be taken back whole. On a drawing file it is a group of edits of the
    /// engine (the tools' own groups nest inside it); on an app it is an undo group the app makes by its own operation (an app of
    /// an older version is typed the two lines of UNDO BEgin and End), with a snapshot of the drawing taken first for the way back.
    /// </summary>
    internal abstract class PlanTransaction
    {
        /// <summary>Opens the transaction on a drawing.</summary>
        /// <param name="drawing">The drawing the plan works on.</param>
        /// <returns>The transaction.</returns>
        /// <exception cref="McpException">Thrown when the app is busy with a command or will not take the group.</exception>
        public static PlanTransaction Open(IDrawingBackend drawing)
        {
            if (drawing is LocalBackend local)
            {
                return new FileTransaction(local.Document);
            }

            if (drawing is RemoteBackend remote)
            {
                return new AppTransaction(remote);
            }

            throw new McpException("A plan cannot work on this kind of drawing.");
        }

        /// <summary>Gets whether the group is still open: a step that failed in the engine's own way takes the group back and closes it.</summary>
        public abstract bool IsOpen { get; }

        /// <summary>Closes the group: what the writers made is one undo step.</summary>
        public abstract void Commit();

        /// <summary>Takes back everything the writers made, so that the drawing is as it was when the transaction opened.</summary>
        public abstract void Rollback();

        private sealed class FileTransaction : PlanTransaction
        {
            private readonly CadDocument _document;
            private readonly System.Collections.Generic.Dictionary<string, double[]> _views;
            private readonly CadUndoStep _beforeStep;

            public FileTransaction(CadDocument document)
            {
                _document = document;
                _views = McpViews.Capture(document);
                _beforeStep = document.NextUndo;
                _document.BeginGroup("MCP plan");
            }

            public override bool IsOpen => _document.IsInGroup && !_document.IsGroupTakenBack;

            public override void Commit()
            {
                _document.EndGroup();
                CadUndoStep made = _document.NextUndo;

                if (made != null && !ReferenceEquals(made, _beforeStep))
                {
                    McpViews.RecordStep(made, _views, McpViews.Capture(_document), _beforeStep);
                }
            }

            public override void Rollback()
            {
                // A step of a tool that cancelled its own group has taken the whole plan back already, and closed it.
                if (_document.IsInGroup)
                {
                    _document.CancelGroup();
                }

                McpViews.Restore(_document, _views);
            }
        }

        private sealed class AppTransaction : PlanTransaction
        {
            private readonly CadRemoteDocument _document;
            private readonly bool _grouped;
            private readonly CadRemoteSnapshot _snapshot;
            private bool _released;

            public AppTransaction(RemoteBackend remote)
            {
                _document = remote.Document;
                _grouped = remote.GroupsInApp;
                EnsureIdle("Nothing was typed or changed: the plan was not run.");
                _snapshot = _document.TakeSnapshot();

                try
                {
                    if (_grouped)
                    {
                        _document.BeginUndoGroup();
                    }
                    else
                    {
                        Type("UNDO BE");
                    }
                }
                catch
                {
                    Release();
                    throw;
                }
            }

            public override bool IsOpen => true;

            public override void Commit()
            {
                try
                {
                    End("The plan's group of steps was not closed.");
                }
                finally
                {
                    Release();
                }
            }

            public override void Rollback()
            {
                try
                {
                    End("The plan was not taken back.");
                    _document.Reset(_snapshot);
                }
                finally
                {
                    Release();
                }
            }

            private void Release()
            {
                if (_released)
                {
                    return;
                }

                _released = true;
                _document.Release(_snapshot);
            }

            /// <summary>
            /// Closes the group of the plan. The app's own operation is never refused for a command of the user, so that the group is
            /// always closed; an app of an older version is typed to, which waits until no command runs.
            /// </summary>
            private void End(string nothing)
            {
                if (_grouped)
                {
                    _document.EndUndoGroup();
                    return;
                }

                EnsureIdle(nothing);
                Type("UNDO End");
            }

            /// <summary>
            /// Refuses to go on while a command runs in the app: what is typed then would be an answer to that command, not a
            /// line of the UNDO group, and a group begun then would take the command's step into it. CMDACTIVE is 0 when no command
            /// runs.
            /// </summary>
            private void EnsureIdle(string nothing)
            {
                if (
                    Convert.ToInt32(
                        _document.GetVariable("CMDACTIVE"),
                        System.Globalization.CultureInfo.InvariantCulture
                    ) != 0
                )
                {
                    throw new McpException(RemoteBackend.BusyWords(_document, nothing));
                }
            }

            /// <summary>Types one of the two fixed lines of the UNDO group on the app's command line, for an app that has no operation of its own.</summary>
            private void Type(string line)
            {
                // Typed strictly: the app looks again for a running command where it types, which the check before this cannot.
                CadRemoteTyped result = _document.TypeScript(line + "\n", false);

                if (!result.Completed)
                {
                    throw new McpException(RemoteBackend.BusyWords(_document, "The plan's steps were not grouped."));
                }
            }
        }
    }
}
