using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>The second phase's calls on a drawing of the app: the command line, the app's own edits, records, layers.</summary>
    internal sealed partial class RemoteBackend
    {
        /// <summary>The line that stands for the Esc key in a command sent to the app.</summary>
        private const string EscapeLine = "\u001b";

        /// <summary>
        /// Refuses before a tool types anything where a command already waits for the user's answer: what the tool typed would be
        /// answers to the user's command (a U at the next point of LINE takes the user's last segment back). The sentence names the
        /// command, as the app's own refusals do.
        /// </summary>
        /// <param name="nothing">What did not happen, as <c>Nothing was typed.</c>.</param>
        internal void RefuseWhileRunning(string nothing = "Nothing was typed.")
        {
            CadRemoteHistory history = Document.GetHistory(1);

            if (history.IsRunning)
            {
                throw new InvalidOperationException(BusyWords(Document, nothing, history.IsProgramRun));
            }
        }

        /// <summary>The sentence a tool is refused with while a command runs in the drawing: the one the app's own operations answer in.</summary>
        /// <param name="document">The drawing of the app.</param>
        /// <param name="nothing">What did not happen, as <c>Nothing was typed.</c>.</param>
        /// <param name="programRun">Whether the running command is a program's own run; null to ask the app.</param>
        internal static string BusyWords(CadRemoteDocument document, string nothing, bool? programRun = null)
        {
            string name;

            try
            {
                name = Convert.ToString(
                    document.GetVariable("CMDNAMES"),
                    System.Globalization.CultureInfo.InvariantCulture
                );
            }
            catch (CadRemoteException)
            {
                name = null;
            }

            bool isProgramRun = programRun ?? false;

            if (!programRun.HasValue)
            {
                try
                {
                    isProgramRun = document.GetHistory(1).IsProgramRun;
                }
                catch (CadRemoteException)
                {
                    isProgramRun = false;
                }
            }

            return CadRemoteServer.BusyWords(name, nothing, isProgramRun);
        }

        /// <summary>The commands of the app as the core registers them, to ask which of them take the selection made before them.</summary>
        internal static readonly Lazy<CadCommandRegistry> Commands = new Lazy<CadCommandRegistry>(
            CadCommandRegistry.CreateDefault
        );

        /// <summary>
        /// Whether a command the script starts takes the objects selected before it (PICKFIRST): STRETCH, MIRROR, ERASE, TRIM and
        /// EXTEND do, OFFSET, FILLET, CHAMFER, BREAK and LENGTHEN do not. A command starts with the first word of the script and with
        /// the first word after an edit of the core.
        /// </summary>
        /// <param name="script">What a tool types.</param>
        /// <returns>True where one of the commands takes the user's selection.</returns>
        internal static bool TakesUserSelection(CommandScript script)
        {
            bool starts = true;

            foreach (ScriptStep step in script.Steps)
            {
                if (step.Kind == "make")
                {
                    starts = true;
                    continue;
                }

                if (starts && step.Kind == "word" && Commands.Value.Find(step.Text)?.UsesSelection == true)
                {
                    return true;
                }

                starts = false;
            }

            return false;
        }

        public string Run(CommandScript script)
        {
            RefuseWhileRunning();

            // A command typed that works on a selection takes the objects the user has selected as its own before it asks for any:
            // every command a tool starts asks the app to start it with none implied, and an app that cannot is not typed to, for a
            // command that takes the selection, while the user has one. (The check reads the selection with its blocks, the only way
            // an app of an older version tells it: it is made only for those commands, and only for an older app.)
            bool ignoreSelection = IgnoresSelection;

            if (!ignoreSelection && TakesUserSelection(script) && Document.GetSelectedObjects().Count > 0)
            {
                throw new InvalidOperationException(
                    "Deselect the objects selected in the app (Esc), or update the app. Nothing was typed."
                );
            }

            var output = new List<string>();
            var lines = new List<string>();
            bool completed = true;

            // The next input starts a command: the first of the script, and the first after an edit of the core.
            bool fresh = true;
            bool startsCommand = false;

            // The lines typed one after another go in one request; a pick or an edit is a request of its own, after them. The app
            // types none once the command has ended, so that a word left over never starts another command.
            void Flush()
            {
                if (lines.Count == 0)
                {
                    return;
                }

                CadRemoteTyped sent = Document.TypeScript(
                    string.Join("\n", lines) + "\n",
                    !startsCommand,
                    ignoreSelection
                );
                lines.Clear();
                output.AddRange(sent.Output);
                completed = sent.Completed;

                if (sent.Skipped > 0)
                {
                    throw new InvalidOperationException(
                        "The command ended before it had all its inputs: it takes fewer than the tool sent. "
                            + Said(output)
                    );
                }
            }

            void Line(string text)
            {
                if (lines.Count == 0)
                {
                    startsCommand = fresh;
                }

                fresh = false;
                lines.Add(text);
            }

            try
            {
                foreach (ScriptStep step in script.Steps)
                {
                    switch (step.Kind)
                    {
                        case "word":
                        case "text":
                            Line(step.Text);
                            break;
                        case "enter":
                            Line(string.Empty);
                            break;
                        case "pick":
                            Flush();
                            CadRemoteFeed fed = Document.FeedSelection(step.Handles);
                            output.AddRange(fed.Output);
                            completed = fed.Completed;

                            if (!fed.Taken)
                            {
                                throw new InvalidOperationException(
                                    "The command did not take the objects. " + Said(output)
                                );
                            }

                            fresh = false;
                            break;
                        default:
                            Flush();
                            Document.Make(step.What, step.Args.Values);
                            fresh = true;
                            break;
                    }
                }

                Flush();

                if (!completed)
                {
                    string waiting = output.LastOrDefault() ?? string.Empty;
                    completed = true;
                    TryCancel();
                    throw new InvalidOperationException(
                        "The command was still asking \"" + waiting + "\" and was cancelled. " + Said(output)
                    );
                }
            }
            catch
            {
                if (!completed)
                {
                    completed = true;
                    TryCancel();
                }

                throw;
            }

            return string.Join("\n", output);
        }

        private void TryCancel()
        {
            try
            {
                Document.SendCommand(EscapeLine + "\n", TimeSpan.Zero);
            }
            catch (Exception ex) when (ex is CadRemoteException || ex is InvalidOperationException)
            {
                // Keep the caller's original failure intact when the app cannot take the cancel.
            }
        }

        private static string Said(List<string> output) =>
            "The command line said: " + string.Join(" | ", output.Skip(Math.Max(0, output.Count - 6)));

        /// <summary>Types the lines of an UNDO option, as typed words with no command running: the option is not typed unless UNDO waits for it.</summary>
        private void Undoing(string option)
        {
            CadRemoteTyped sent = Document.TypeScript("UNDO\n" + option + "\n", false);

            if (sent.Skipped > 0 || !sent.Completed)
            {
                if (!sent.Completed)
                {
                    Document.SendCommand(EscapeLine + "\n", TimeSpan.Zero);
                }

                throw new InvalidOperationException("UNDO " + option + " was not taken. " + Said(sent.Output.ToList()));
            }
        }

        /// <summary>Gets or sets whether a plan's UNDO group is open on the app: the app does not nest the groups, so <see cref="Group"/> adds none.</summary>
        internal bool InPlan { get; set; }

        public void Group(Action work)
        {
            if (InPlan)
            {
                work();
                return;
            }

            if (GroupsInApp)
            {
                Document.BeginUndoGroup();
            }
            else
            {
                RefuseWhileRunning();
                Undoing("BE");
            }

            bool failed = true;

            try
            {
                work();
                failed = false;
            }
            finally
            {
                try
                {
                    if (GroupsInApp)
                    {
                        if (failed)
                        {
                            Document.CancelUndoGroup();
                        }
                        else
                        {
                            Document.EndUndoGroup();
                        }
                    }
                    else
                    {
                        Undoing("E");
                    }
                }
                catch (Exception ex) when (failed && (ex is InvalidOperationException || ex is CadRemoteException))
                {
                    // The work's own failure is what the tool says.
                }
            }
        }

        public IReadOnlyList<EntityRef> Objects(IReadOnlyList<string> handles)
        {
            // An app that reads objects by handle with their blocks left out gives a viewport too, in the order asked.
            if (Shallow)
            {
                return Document
                    .GetObjectsByHandle(handles)
                    .Select(e => new EntityRef(Document.HandleOf(e), e))
                    .Where(e => e.Handle != null)
                    .ToList();
            }

            var byHandle = new Dictionary<string, EntityRef>(StringComparer.OrdinalIgnoreCase);

            foreach (
                EntityRef item in OldApp(() =>
                    Document
                        .GetObjectsWithBlocks(handles)
                        .Select(e => new EntityRef(Document.HandleOf(e), e))
                        .Where(e => e.Handle != null)
                        .ToList()
                )
            )
            {
                if (!byHandle.ContainsKey(item.Handle))
                {
                    byHandle[item.Handle] = item;
                }
            }

            // The app does not hand out a viewport: one that is asked for is read from a copy of its database.
            List<string> missing = handles
                .Select(Document.HandleOfTicket)
                .Where(h => !byHandle.ContainsKey(h))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (missing.Count > 0)
            {
                foreach (KeyValuePair<string, DxfEntity> viewport in ViewportsOf(missing))
                {
                    if (!byHandle.ContainsKey(viewport.Key))
                    {
                        byHandle[viewport.Key] = new EntityRef(viewport.Value.Handle ?? viewport.Key, viewport.Value);
                    }
                }
            }

            var ordered = new List<EntityRef>();

            foreach (string handle in handles)
            {
                if (byHandle.TryGetValue(Document.HandleOfTicket(handle), out EntityRef item))
                {
                    ordered.Add(item);
                }
            }

            return ordered;
        }

        public IReadOnlyList<string> Make(string what, CadMakeArgs args) => Document.Make(what, args.Values);

        public IReadOnlyList<string> MadeNotices => Document.MadeNotices;

        public bool MakesInApp(string what) => Document.AppAnnounces(what);

        public IReadOnlyList<string> Apply(
            DxfDatabase records,
            IReadOnlyList<DxfEntity> add,
            string layout,
            IReadOnlyList<string> erase
        ) =>
            CommitQueued(() =>
            {
                if (records != null)
                {
                    Document.AddRecords(records);
                }

                foreach (DxfEntity entity in add)
                {
                    Document.Insert(entity, string.IsNullOrEmpty(layout) ? null : layout);
                }

                foreach (string handle in erase)
                {
                    Document.Delete(handle);
                }
            });

        public void ModifyLayer(LayerRow look)
        {
            CadRemoteLayer layer = Document.Layers.FirstOrDefault(l =>
                string.Equals(l.Name, look.Name, StringComparison.OrdinalIgnoreCase)
            );

            if (layer == null)
            {
                throw new ArgumentException("The drawing has no layer " + look.Name + ".");
            }

            // A colour the tool did not change stays as it is: a true colour is not an index.
            // When an ACI colour is set explicitly, replace any true colour even if its fallback ACI matches.
            if (layer.Color.ColorIndex != look.Color || (look.ColorExplicit && layer.Color.IsByColor))
            {
                layer.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)look.Color);
            }

            layer.Linetype = look.Linetype;
            layer.LineWeight = (DxfLineWeight)look.LineWeight;
            layer.IsOn = look.IsOn;
            layer.IsFrozen = look.IsFrozen;
            layer.IsLocked = look.IsLocked;
            layer.IsPlottable = look.IsPlottable;
            CommitQueued(() => Document.ModifyLayer(layer));
        }

        public void SetVariable(string name, object value) => Document.SetVariable(name, value);

        public void SetCurrentLayer(string name) => Document.CurrentLayer = name;

        public void SetCurrentLayout(string name) => Document.CurrentLayout = name;

        public void AddLayout(string name, string paper, bool landscape) => Document.AddLayout(name, paper, landscape);

        public string AddViewport(
            string layout,
            IReadOnlyList<double> frame,
            string scale,
            IReadOnlyList<double> center,
            IReadOnlyList<string> frozenLayers
        ) => Document.AddViewport(layout, frame, scale, center, frozenLayers);

        public bool Redo()
        {
            if (RedoesInApp)
            {
                return Document.Redo().Done;
            }

            RefuseWhileRunning("Nothing was redone.");
            CadRemoteTyped sent = Document.TypeScript("REDO\n", false);
            ThrowIfFailed(sent.Output, "redo");
            return sent.Completed && TookBack(sent.Output, "Nothing to redo");
        }

        /// <summary>
        /// Offsets a curve by the app's own edit, with nothing typed on its command line: the earlier OFFSET's distance and Erase
        /// settings the user has stay as they are, and the objects selected stay selected. False, with nothing done, where the app is
        /// of a version that cannot (the tool then types OFFSET).
        /// </summary>
        public bool TryOffset(
            string handle,
            GeoPoint2 point,
            double? distance,
            bool eraseSource,
            out IReadOnlyList<string> made
        )
        {
            made = null;

            if (!OffsetsInApp)
            {
                return false;
            }

            // The commit refuses a busy drawing in words of its own: the tools are refused in one sentence.
            RefuseWhileRunning("Nothing was changed.");
            made = Document.OffsetHandle(handle, distance, point, eraseSource);
            return true;
        }
    }
}
