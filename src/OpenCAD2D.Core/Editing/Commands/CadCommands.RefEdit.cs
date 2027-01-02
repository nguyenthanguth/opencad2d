using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The commands of editing a reference in place, as AutoCAD 2021 names them: REFEDIT (and -REFEDIT) selects the reference
    /// and the objects to edit, REFSET adds objects to the working set and takes them out, REFCLOSE saves them back or
    /// discards them. The Reference Edit dialog and the Refedit toolbar are not built: both commands ask on the command line,
    /// as -REFEDIT does. The work is the document's (<see cref="CadDocument.OpenRefEdit"/> and the rest); these ask the
    /// questions. AutoCAD 2021's accoreconsole has none of the three commands, fed by a script or by standard input (it says
    /// <c>Unknown command</c>, and ARXLOAD of AcRefEd.arx fails there), so the prompts and messages are those of the string table
    /// of AcRefEdRes.dll, the resource file of AutoCAD 2021's own REFEDIT, read as data; what order they come in is the presenter's guess.
    /// </summary>
    internal static partial class CadCommands
    {
        // The commands that cannot run while a reference is edited in place: those that open another edit or the Block Editor, that save the drawing with the edit open, and that move what is outside the
        // working set.
        private static readonly HashSet<string> LeaveRefEdit = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "BEDIT",
            "-BEDIT",
            "REFEDIT",
            "-REFEDIT",
            "QSAVE",
            "SAVEAS",
            "LAYOUTMERGE",
            "-LAYOUTMERGE",
            "BLOCKTOXREF",
            "-BLOCKTOXREF",
        };

        internal static void AddRefEditTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("REFEDIT", RefEditCommand, true));
            registry.Add(new CadCommand("-REFEDIT", RefEditCommand, true));
            registry.Add(new CadCommand("REFSET", RefSet, true));
            registry.Add(new CadCommand("REFCLOSE", RefClose));

            // The name of the block being edited, "" with none, and how far the rest of the drawing is faded (AutoCAD 2021: 70, 0 to 90).
            registry.AddVariable(
                CadSystemVariable.ReadOnly("REFEDITNAME", CadVariableKind.Text, s =>
                    "\"" + (s.Document.RefEdit?.Name ?? string.Empty) + "\""
                )
            );
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "XFADECTL",
                        false,
                        0,
                        90,
                        s => s.Document.XFadeControl,
                        (c, v) => c.Document.XFadeControl = v
                    )
                    .KeptIn(CadVariableStorage.App)
            );
        }

        /// <summary>Whether the edit of a reference in place refuses a command, "Not allowed while a reference is being edited.": BEDIT, REFEDIT again, QSAVE, SAVEAS, LAYOUTMERGE and BLOCKTOXREF.</summary>
        internal static bool LeavesRefEdit(string name) => name != null && LeaveRefEdit.Contains(name);

        /// <summary>
        /// REFEDIT and -REFEDIT: "Select reference:" (the reference selected before taken instead), then where the point picked
        /// reaches nested references "Reference: A" and "Enter nested reference choice [Ok/Next] &lt;Ok&gt;:", then "Enter object
        /// selection method [Automatic/Prompt/Settings] &lt;Automatic&gt;:": Automatic takes every object of the block, Prompt asks
        /// "Select nested objects or [All]:" for points (a point on an object takes it, one on none starts a window or a crossing),
        /// Settings asks whether to display the attribute definitions and whether to
        /// lock the objects outside the working set.
        /// </summary>
        private static IEnumerable<CadPrompt> RefEditCommand(CadCommandContext c)
        {
            CadDocument document = c.Document;
            string handle = null;
            GeoPoint2? at = null;

            foreach (string selected in c.PreSelected)
            {
                if (document.FindEntity(selected) is DxfBlockReference && document.FindSpace(selected) != null)
                {
                    handle = selected;
                    break;
                }
            }

            c.ClearsSelection = c.PreSelected.Count > 0;

            while (handle == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.ref-edit.select-reference"));

                if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                {
                    yield break;
                }

                string picked = c.Input.Handles[0];

                if (document.FindEntity(picked) is DxfBlockReference && document.FindSpace(picked) != null)
                {
                    handle = picked;
                    at = c.Input.IsPickedAt ? c.Input.Point : (GeoPoint2?)null;
                }
                else
                {
                    c.Write(CadRefEdit.NotAValidReference);
                }
            }

            IReadOnlyList<CadRefEditLevel> levels = document.FindRefEditLevels(handle, at, c.Session.PickAperture);

            if (levels.Count == 0)
            {
                c.Write(CadRefEdit.NotAValidReference);
                yield break;
            }

            int level = 0;

            // REFEDIT shows the Reference Edit dialog where the window has one: the reference, the objects and the three settings
            // are answered there. -REFEDIT, and REFEDIT with no window, ask on the command line.
            var request = new CadRefEditRequest(document, levels);
            bool dialog = c.Command.Name == "REFEDIT" && c.Session.Request("REFEDIT", document, request);

            if (dialog)
            {
                if (!request.IsAccepted)
                {
                    yield break;
                }

                request.Apply();
                level = Math.Max(0, Math.Min(levels.Count - 1, request.SelectedIndex));
            }

            while (levels.Count > 1 && !dialog)
            {
                c.Write(CadTexts.Format("cmd.ref-edit.reference", levels[level].Path));
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.ref-edit.select-nesting-level"),
                    new[] { "Ok", "Next" },
                    "Next"
                );

                if (c.Input.Is("Next") || c.Input.IsNone)
                {
                    level = (level + 1) % levels.Count;
                    continue;
                }

                if (c.Input.Is("Ok"))
                {
                    break;
                }

                yield break;
            }

            // An external reference whose file changed on disk since it was read is reloaded first, if the answer is Ok.
            string reload = document.RefEditXrefToReload(levels[level].Chain);

            if (reload != null)
            {
                c.Write(CadRefEdit.XrefChanged(reload));
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.ref-edit.reload-the-xref"),
                    new[] { "Ok", "Cancel" },
                    "Ok"
                );

                if (!(c.Input.Is("Ok") || c.Input.IsNone))
                {
                    yield break;
                }

                document.Xrefs.Forget(reload);
            }

            bool prompting = dialog && request.PromptForObjects;

            if (!dialog)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.ref-edit.enter-object-selection-method"),
                    new[] { "All", "Nested" },
                    "All"
                );

                if (!(c.Input.Is("All") || c.Input.Is("Nested") || c.Input.IsNone))
                {
                    yield break;
                }

                prompting = c.Input.Is("Nested");
            }

            // A block with attribute definitions asks whether they are edited too; Enter is No, as the prompt says. The dialog has it as a setting.
            if (!dialog && document.RefEditBlockHasAttributeDefinitions(levels[level].Chain))
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.ref-edit.display-attribute-definitions"),
                    new[] { "Yes", "No" },
                    "No"
                );
                document.RefEditAttributeDefinitions = c.Input.Is("Yes");
            }

            List<string> objects = null;

            if (prompting)
            {
                objects = new List<string>();

                while (true)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.ref-edit.select-nested-objects"),
                        null,
                        new[] { "All" }
                    );

                    if (c.Input.Is("All"))
                    {
                        objects = null;
                        break;
                    }

                    if (!c.Input.IsPoint)
                    {
                        break;
                    }

                    GeoPoint2 first = c.Input.Point;
                    string found = document.FindRefEditObject(levels[level].Chain, first, c.Session.PickAperture);

                    if (found != null)
                    {
                        if (!objects.Contains(found))
                        {
                            objects.Add(found);
                        }

                        c.Write(CadCommandContext.Found(1));
                        continue;
                    }

                    // A point that reaches no object is the first corner of a window, or of a crossing where the other corner is to its
                    // left, as the points of "Select objects:" are; Enter in place of the other corner ends the selection.
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first);

                    if (!c.Input.IsPoint)
                    {
                        c.Write(CadCommandContext.Found(0));
                        break;
                    }

                    IReadOnlyList<string> taken = document.FindRefEditObjects(
                        levels[level].Chain,
                        first,
                        c.Input.Point
                    );
                    objects.AddRange(taken.Where(h => !objects.Contains(h)));
                    c.Write(CadCommandContext.Found(taken.Count));
                }

                if (objects != null && objects.Count == 0)
                {
                    c.Write(CadRefEdit.NoObjects);
                    yield break;
                }
            }

            c.Session.CloseGroup();
            CadEditResult result;

            // A reference in another file is copied in: Esc stops that, and nothing is opened.
            using (CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.ref-edit.opening-reference")))
            {
                result = document.OpenRefEdit(levels[level].Chain, objects);

                if (!result.Succeeded)
                {
                    meter.Token.ThrowIfCancellationRequested();
                }
            }

            if (!result.Succeeded)
            {
                WriteLines(c, result.Message);
                yield break;
            }

            if (document.RefEdit.FormatNotice != null)
            {
                WriteLines(c, document.RefEdit.FormatNotice);
            }

            c.Write(CadTexts.Plural("cmd.ref-edit.added-to-working-set", document.RefEdit.WorkingSet.Count));

            SayLeftOut(c, document.RefEdit.LeftOut);

            if (document.RefEdit.Skipped > 0)
            {
                c.Write(CadTexts.Plural("cmd.ref-edit.cannot-be-edited-in-place-and", document.RefEdit.Skipped));
            }
        }

        /// <summary>Writes a text of AutoCAD's that has line breaks in it (its messages for an external reference) a line at a time.</summary>
        private static void WriteLines(CadCommandContext c, string text)
        {
            foreach (string line in text.Split('\n'))
            {
                c.Write(line);
            }
        }

        /// <summary>"1 object", "2 objects".</summary>
        /// <summary>
        /// REFSET: "Transfer objects between the RefEdit working set and host drawing..." and "Enter an option [Add/Remove]
        /// &lt;Add&gt;:", then "Select objects:", the objects selected before taken instead; Add puts objects of the drawing into
        /// the working set, Remove takes objects out of it and leaves them in the drawing. It says "** 2 selected objects are
        /// already in the working set **" (or "are not in") for those it has nothing to do with and "3 Added to working set" (or
        /// "Removed from") for the others.
        /// </summary>
        private static IEnumerable<CadPrompt> RefSet(CadCommandContext c)
        {
            CadDocument document = c.Document;
            CadRefEdit edit = document.RefEdit;

            if (edit == null)
            {
                c.Write(CadRefEdit.NotEditing);
                yield break;
            }

            c.Write(CadTexts.Get("cmd.ref-edit.transfer-objects-between-the-refedit-working"));
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.common.enter-an-option"),
                new[] { "Add", "Remove" },
                "Add"
            );
            bool remove = c.Input.Is("Remove");
            IReadOnlyList<string> handles;

            // The objects a REFSET adds are the ones the lock holds, so the selection does not leave those out.
            if (c.PreSelected.Count > 0)
            {
                handles = c.PreSelected;
                c.Session.RememberSelection(handles);
            }
            else
            {
                yield return CadPrompt.ForSelection();
                handles = c.Input.Handles;
            }

            c.ClearsSelection = true;
            var inSet = new HashSet<string>(edit.WorkingSet, StringComparer.OrdinalIgnoreCase);
            int before = inSet.Count;
            int unchanged = handles.Distinct(StringComparer.OrdinalIgnoreCase).Count(h => inSet.Contains(h) == !remove);
            CadEditResult result = remove ? document.RemoveFromRefEdit(handles) : document.AddToRefEdit(handles);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
                yield break;
            }

            // AutoCAD counts the objects it has nothing to do with first; the others are the change in the set.
            if (unchanged > 0)
            {
                c.Write(
                    remove
                        ? CadTexts.Plural("cmd.ref-edit.not-in-the-working-set", unchanged)
                        : CadTexts.Plural("cmd.ref-edit.already-in-the-working-set", unchanged)
                );
            }

            int changed = Math.Abs(edit.WorkingSet.Count - before);

            if (changed > 0)
            {
                c.Write(
                    remove
                        ? CadTexts.Plural("cmd.ref-edit.removed-from-working-set", changed)
                        : CadTexts.Plural("cmd.ref-edit.added-to-working-set", changed)
                );
            }
        }

        /// <summary>
        /// REFCLOSE: "Enter option [Save/Discard reference changes] &lt;Save&gt;:", the changes written back into the block or
        /// thrown away. Saved, it says "2 objects added to BOX" and "1 object removed from BOX" (each only where there is one) and
        /// "3 block instances updated" for the references of the block drawn anew; discarded, it says nothing.
        /// </summary>
        private static IEnumerable<CadPrompt> RefClose(CadCommandContext c)
        {
            CadRefEdit edit = c.Document.RefEdit;

            if (edit == null || edit.IsArraySource)
            {
                c.Write(CadRefEdit.NotEditing);
                yield break;
            }

            yield return CadPrompt
                .ForKeyword(CadTexts.Get("cmd.ref-edit.enter-option"), new[] { "Save", "Discard" }, "Save")
                .WithKeywordNote(" reference changes"); // not translated: inside the brackets of the keywords
            bool save = !c.Input.Is("Discard");
            string name = edit.Name;
            bool xref = edit.IsExternalReference;
            c.Document.RefEditSaveCounts(out int added, out int removed, out int updated);

            // A transparent ZOOM or PAN at the question opened the command's undo step: it ends here, so that the edit can close.
            c.Session.CloseGroup();
            CadEditResult result = c.Document.CloseRefEdit(save);

            if (!result.Succeeded)
            {
                WriteLines(c, result.Message);
                yield break;
            }

            if (!save)
            {
                yield break;
            }

            foreach (string note in c.Document.RefEditNotes)
            {
                c.Write(note);
            }

            if (added > 0)
            {
                c.Write(CadTexts.Plural("cmd.ref-edit.added-to", added, name));
            }

            if (removed > 0)
            {
                c.Write(CadTexts.Plural("cmd.ref-edit.removed-from", removed, name));
            }

            if (xref)
            {
                c.Write(CadRefEdit.XrefInstancesUpdated(updated));
                c.Write(CadRefEdit.XrefRedefined(name));
                yield break;
            }

            c.Write(CadTexts.Plural("cmd.ref-edit.block-instances-updated", updated));
        }
    }
}
