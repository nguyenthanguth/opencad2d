using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// LAYMRG and LAYDEL (the command line forms of AutoCAD 2021's, -LAYMRG and -LAYDEL, probed in its console; the dialogs of
    /// the plain names are not built, so the plain names ask on the command line too): the layers are picked by an object on
    /// each or by Name until Enter, then the target layer (LAYMRG), then the warning and "Do you wish to continue?". LAYMRG
    /// puts every object of the layers picked on the target and deletes them; LAYDEL erases every object on them and the layers.
    /// </summary>
    internal static partial class CadCommands
    {
        private static void AddLayerMergeTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("LAYMRG", LayerMerge));
            registry.Add(new CadCommand("-LAYMRG", LayerMerge));
            registry.Add(new CadCommand("LAYDEL", LayerDelete));
            registry.Add(new CadCommand("-LAYDEL", LayerDelete));
        }

        private static IEnumerable<CadPrompt> LayerMerge(CadCommandContext c)
        {
            var chosen = new List<string>();

            foreach (CadPrompt prompt in SelectLayers(c, deleting: false, chosen))
            {
                yield return prompt;
            }

            if (chosen.Count == 0)
            {
                yield break;
            }

            string target = null;

            while (target == null)
            {
                yield return CadPrompt
                    .ForEntity(CadTexts.Get("cmd.layer-merge.select-object-on-target-layer"), new[] { "Name" })
                    .Expecting("Last/Name");

                if (c.Input.IsNone)
                {
                    yield break;
                }

                string picked = null;

                if (c.Input.Is("Name"))
                {
                    var typed = new Ref<string>();

                    foreach (CadPrompt prompt in AskLayerName(c, typed))
                    {
                        yield return prompt;
                    }

                    picked = typed.Value;
                }
                else if (c.Input.Kind == CadInputKind.Selection)
                {
                    picked = LayerOf(c);
                }

                if (picked == null)
                {
                    continue;
                }

                if (c.Database.LayerTable[picked].IsDependent)
                {
                    c.Write(CadTexts.Get("cmd.layer-merge.invalid-layer-name"));
                }
                else if (chosen.Contains(picked, StringComparer.OrdinalIgnoreCase))
                {
                    c.Write(CadTexts.Format("cmd.layer-merge.cannot-merge-a-layer-with-itself", picked));
                }
                else
                {
                    target = picked;
                }
            }

            c.Write(string.Empty);
            c.Write(CadTexts.Get("cmd.layer-merge.warning"));
            WriteBlockWarning(c, chosen, target);
            c.Write(string.Empty);
            c.Write(
                chosen.Count == 1
                    ? CadTexts.Format("cmd.layer-merge.you-are-about-to-merge-layer", chosen[0], target)
                    : CadTexts.Plural("cmd.layer-merge.you-are-about-to-merge-layers", chosen.Count, target)
            );
            c.Write(string.Empty);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.layer-merge.do-you-wish-to-continue"),
                new[] { "Yes", "No" },
                "No"
            );

            if (!c.Input.Is("Yes"))
            {
                c.Write(CadTexts.Get("cmd.layer-merge.operation-aborted"));
                yield break;
            }

            c.OpenUndoStep();
            CadGroupMark mark = c.Document.MarkGroup();
            ThawInViewports(c, chosen);
            CadEditResult result = CadLayerEditor.Merge(c.Document, chosen, target);

            if (!result.Succeeded)
            {
                c.Document.BackTo(mark);
            }

            WriteDeleted(c, result, chosen);
        }

        private static IEnumerable<CadPrompt> LayerDelete(CadCommandContext c)
        {
            var chosen = new List<string>();

            foreach (CadPrompt prompt in SelectLayers(c, deleting: true, chosen))
            {
                yield return prompt;
            }

            if (chosen.Count == 0)
            {
                yield break;
            }

            c.Write(string.Empty);
            c.Write(CadTexts.Get("cmd.layer-merge.warning"));
            WriteBlockWarning(c, chosen, null);

            if (chosen.Count == 1)
            {
                c.Write(string.Empty);
                c.Write(CadTexts.Format("cmd.layer-merge.you-are-about-to-delete-layer", chosen[0]));
            }
            else
            {
                c.Write(CadTexts.Get("cmd.layer-merge.you-are-about-to-delete-the"));

                foreach (string name in chosen)
                {
                    c.Write(name);
                }
            }

            c.Write(string.Empty);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.layer-merge.do-you-wish-to-continue"),
                new[] { "Yes", "No" },
                "No"
            );

            if (!c.Input.Is("Yes"))
            {
                c.Write(CadTexts.Get("cmd.layer-merge.operation-aborted"));
                yield break;
            }

            c.OpenUndoStep();
            CadGroupMark mark = c.Document.MarkGroup();
            ThawInViewports(c, chosen);
            CadEditResult result = CadLayerEditor.DeleteWithObjects(c.Document, chosen);

            if (!result.Succeeded)
            {
                c.Document.BackTo(mark);
            }

            WriteDeleted(c, result, chosen);
        }

        /// <summary>
        /// Asks for the layers, "Select object on layer to merge or [Name]:" and, once one is picked, "[Name/Undo]:", until Enter;
        /// a layer is picked by an object on it or typed by Name, and the layers so far are said ("Selected layers: A,B.", or
        /// "Everything has been undone." when Undo empties the list). Locked layers, the current layer, layer 0 and a layer of
        /// an external reference are refused where they are picked.
        /// </summary>
        private static IEnumerable<CadPrompt> SelectLayers(CadCommandContext c, bool deleting, List<string> chosen)
        {
            while (true)
            {
                yield return CadPrompt
                    .ForEntity(
                        deleting
                            ? CadTexts.Get("cmd.layer-merge.select-object-on-layer-to-delete")
                            : CadTexts.Get("cmd.layer-merge.select-object-on-layer-to-merge"),
                        chosen.Count == 0 ? new[] { "Name" } : new[] { "Name", "Undo" }
                    )
                    .Expecting("Last/Name");

                if (c.Input.IsNone)
                {
                    yield break;
                }

                if (c.Input.Is("Undo"))
                {
                    if (chosen.Count > 0)
                    {
                        chosen.RemoveAt(chosen.Count - 1);
                    }

                    c.Write(
                        chosen.Count == 0
                            ? CadTexts.Get("cmd.layer-merge.everything-has-been-undone")
                            : CadTexts.Format("cmd.layer-merge.selected-layers", string.Join(",", chosen))
                    );
                    continue;
                }

                string picked = null;

                if (c.Input.Is("Name"))
                {
                    var typed = new Ref<string>();

                    foreach (CadPrompt prompt in AskLayerName(c, typed))
                    {
                        yield return prompt;
                    }

                    picked = typed.Value;
                }
                else if (c.Input.Kind == CadInputKind.Selection)
                {
                    picked = LayerOf(c);
                }

                if (picked == null)
                {
                    continue;
                }

                string refusal = LayerRefusal(c.Database, picked, deleting);

                if (refusal != null)
                {
                    c.Write(refusal);
                    continue;
                }

                if (!chosen.Contains(picked, StringComparer.OrdinalIgnoreCase))
                {
                    chosen.Add(picked);
                }

                c.Write(CadTexts.Format("cmd.layer-merge.selected-layers", string.Join(",", chosen)));
            }
        }

        /// <summary>Why a layer cannot be merged or deleted, in AutoCAD 2021's words ("Layer \"A\" is locked and cannot be deleted.", "Cannot delete current layer."); null where it can.</summary>
        private static string LayerRefusal(DxfDatabase database, string name, bool deleting)
        {
            DxfLayerTableRecord layer = database.LayerTable[name];

            if (layer.IsDependent)
            {
                return CadTexts.Get("error.layer-merge.invalid-layer-name");
            }

            if (layer.IsLocked)
            {
                return deleting
                    ? CadTexts.Format("error.layer-merge.layer-is-locked-and-cannot-be-deleted", layer.Name)
                    : CadTexts.Format("error.layer-merge.layer-is-locked-and-cannot-be-merged", layer.Name);
            }

            if (string.Equals(layer.Name, database.Clayer, StringComparison.OrdinalIgnoreCase))
            {
                return deleting
                    ? CadTexts.Get("error.layer-merge.cannot-delete-current-layer")
                    : CadTexts.Get("error.layer-merge.cannot-merge-current-layer");
            }

            if (layer.Name != "0")
            {
                return null;
            }

            return deleting
                ? CadTexts.Format("error.layer-merge.cannot-delete-layer", layer.Name)
                : CadTexts.Format("error.layer-merge.cannot-merge-layer", layer.Name);
        }

        /// <summary>
        /// Writes AutoCAD 2021's block-redefinition warning when one or more block definitions contain entities on
        /// <paramref name="chosen"/>; <paramref name="target"/> is null for LAYDEL and the target layer name for LAYMRG.
        /// </summary>
        private static void WriteBlockWarning(CadCommandContext c, IReadOnlyCollection<string> chosen, string target)
        {
            int blocks = CadLayerEditor.CountReferencingBlocks(c.Database, chosen);

            if (blocks <= 0)
            {
                return;
            }

            c.Write(string.Empty);
            c.Write(
                target == null
                    ? CadTexts.Plural("cmd.layer-merge.blocks-reference-the-layers-deleting", blocks)
                    : CadTexts.Plural("cmd.layer-merge.blocks-reference-the-layers-merging", blocks)
            );
            c.Write(CadTexts.Get("cmd.layer-merge.the-block-s-will-be-redefined"));
            c.Write(
                target == null
                    ? CadTexts.Get("cmd.layer-merge.will-be-removed-from-the-block")
                    : CadTexts.Format("cmd.layer-merge.will-be-changed-to-reference-layer", target)
            );
        }

        /// <summary>
        /// "Enter layer name or [?]:", asked until a layer of the drawing is typed, "Invalid Layer name." said for another; ? asks
        /// "Enter layer name(s) to list &lt;*&gt;:" and lists them; Enter gives none. The layer's name as the table spells it.
        /// </summary>
        private static IEnumerable<CadPrompt> AskLayerName(CadCommandContext c, Ref<string> name)
        {
            while (true)
            {
                yield return CadPrompt
                    .ForKeywordOrText(CadTexts.Get("cmd.layer-merge.enter-layer-name-or"), new[] { "?" }, null)
                    .KeepingSpacesWhenTyped();

                if (c.Input.Is("?"))
                {
                    foreach (CadPrompt prompt in ListLayerNames(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.Text.Trim();

                if (typed.Length > 0 && c.Database.LayerTable.Has(typed))
                {
                    name.Value = c.Database.LayerTable[typed].Name;
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.layer-merge.invalid-layer-name"));
            }
        }

        /// <summary>The ? of a layer name: "Enter layer name(s) to list &lt;*&gt;:", then the names that match, one on a line, in alphabetical order.</summary>
        private static IEnumerable<CadPrompt> ListLayerNames(CadCommandContext c)
        {
            var matched = new Ref<List<string>>();

            foreach (CadPrompt prompt in AskLayerList(c, matched))
            {
                yield return prompt;
            }

            if (matched.Value == null)
            {
                yield break;
            }

            if (matched.Value.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.layer-merge.no-matching-names-found"));
                yield break;
            }

            foreach (string name in matched.Value)
            {
                c.Write(name);
            }
        }

        /// <summary>Thaws layers in the viewports of the layouts, so that no viewport points at a layer about to be deleted.</summary>
        private static void ThawInViewports(CadCommandContext c, IEnumerable<string> names) =>
            CadViewportLayerEditor.SetFrozenInAllViewports(c.Document, names, false);

        /// <summary>Says what a merge or a delete came to: 'Deleting layer "A".' for each layer, then "2 layers deleted."; the reason where it was not made.</summary>
        private static void WriteDeleted(CadCommandContext c, CadEditResult result, IReadOnlyCollection<string> names)
        {
            if (!result.Succeeded)
            {
                c.Write(result.Message);
                return;
            }

            foreach (string name in names)
            {
                c.Write(string.Empty);
                c.Write(CadTexts.Line("cmd.layer-merge.deleting-layer", name));
            }

            c.Write(CadTexts.Plural("cmd.layer-merge.deleted", names.Count));
        }
    }
}
