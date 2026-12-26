using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// LAYCUR and COPYTOLAYER, as AutoCAD 2021 asks them on the command line (COPYTOLAYER as -COPYTOLAYER does; its dialog is
    /// not built). LAYCUR puts the objects selected on the current layer. COPYTOLAYER copies them onto a layer, named, listed
    /// with ?, taken from an object with =, or made where the drawing has none, and then asks the base point to move the copies
    /// by (Displacement, or the second point) or eXit to leave them where the originals stand.
    /// </summary>
    internal static partial class CadCommands
    {
        private static void AddLayerCopyTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("LAYCUR", LayerToCurrent, true));
            registry.Add(new CadCommand("LAYMCUR", MakeLayerCurrent, true));
            registry.Add(new CadCommand("LAYMCH", MatchLayer, true));
            registry.Add(new CadCommand("-LAYMCH", MatchLayer, true));
            registry.Add(new CadCommand("COPYTOLAYER", CopyToLayer, true));
            registry.Add(new CadCommand("-COPYTOLAYER", CopyToLayer, true));
        }

        /// <summary>LAYMCUR: the layer of the object selected, or of one picked, becomes current.</summary>
        private static IEnumerable<CadPrompt> MakeLayerCurrent(CadCommandContext c)
        {
            string handle = c.PreSelected.OrderBy(h => h, StringComparer.OrdinalIgnoreCase).FirstOrDefault();

            if (handle == null)
            {
                yield return CadPrompt.ForEntity("Select object whose layer will become current");

                if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                {
                    yield break;
                }

                handle = c.Input.Handles[0];
            }

            DxfEntity entity = c.Document.FindEntity(handle);

            if (entity == null)
            {
                yield break;
            }

            c.OpenUndoStep();
            CadEditResult result = CadLayerEditor.SetCurrent(c.Document, entity.Layer);
            c.Write(result.Succeeded ? entity.Layer + " is now the current layer." : result.Message);
            c.ClearsSelection = true;
        }

        /// <summary>
        /// LAYMCH and -LAYMCH: changes the layer of selected objects to match a picked object's layer or a named layer
        /// (offering to create the layer if it does not exist), as AutoCAD 2021 asks on the command line.
        /// </summary>
        private static IEnumerable<CadPrompt> MatchLayer(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsOf("Select objects to be changed", e => true))
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            string dest = null;
            bool create = false;

            while (dest == null)
            {
                yield return CadPrompt
                    .ForEntity("Select object on destination layer", new[] { "Name" })
                    .Expecting("Last/Name");

                if (c.Input.IsNone)
                {
                    yield break;
                }

                if (c.Input.Is("Name"))
                {
                    yield return CadPrompt.ForString("Enter layer name");

                    if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                    {
                        yield break;
                    }

                    string typed = c.Input.Text.Trim();

                    if (typed.Length == 0)
                    {
                        yield break;
                    }

                    if (c.Database.LayerTable.Has(typed))
                    {
                        DxfLayerTableRecord existing = c.Database.LayerTable[typed];

                        if (existing.IsDependent)
                        {
                            c.Write("Invalid layer name.");
                            continue;
                        }

                        dest = existing.Name;
                    }
                    else
                    {
                        yield return CadPrompt.ForKeyword(
                            "Layer does not exist. Would you like to create it?",
                            new[] { "Yes", "No" },
                            "Yes"
                        );

                        if (!c.Input.Is("Yes"))
                        {
                            c.Write("Error in executing the command.");
                            yield break;
                        }

                        dest = typed;
                        create = true;
                    }
                }
                else if (c.Input.Kind == CadInputKind.Selection)
                {
                    string picked = LayerOf(c);

                    if (picked == null)
                    {
                        continue;
                    }

                    if (c.Database.LayerTable.Has(picked) && c.Database.LayerTable[picked].IsDependent)
                    {
                        c.Write("Invalid layer name.");
                        continue;
                    }

                    dest = c.Database.LayerTable.Has(picked) ? c.Database.LayerTable[picked].Name : picked;
                }
            }

            c.OpenUndoStep();

            if (create)
            {
                CadEditResult added = CadLayerEditor.Add(c.Document, dest);

                if (!added.Succeeded)
                {
                    c.Write(added.Message);
                    yield break;
                }
            }

            CadEditResult result = CadPropertyEditor.Set(c.Document, c.Selected, "Layer", dest);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
                yield break;
            }

            c.Write(
                c.Selected.Count == 1
                    ? "One object changed to layer \"" + dest + "\""
                    : c.Selected.Count.ToString(CultureInfo.InvariantCulture)
                        + " objects changed to layer \""
                        + dest
                        + "\""
            );
        }

        /// <summary>LAYCUR: "Select objects to be changed to the current layer:", then "2 objects changed to layer "B" (the current layer)."</summary>
        private static IEnumerable<CadPrompt> LayerToCurrent(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectObjectsOf("Select objects to be changed to the current layer", e => true)
            )
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            string layer = c.Database.Clayer;
            c.OpenUndoStep();
            CadEditResult result = CadPropertyEditor.Set(c.Document, c.Selected, "Layer", layer);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
                yield break;
            }

            // AutoCAD 2021 words one object differently: no quotes round the layer.
            c.Write(
                c.Selected.Count == 1
                    ? "One object changed to layer " + layer + " (the current layer)."
                    : c.Selected.Count.ToString(CultureInfo.InvariantCulture)
                        + " objects changed to layer \""
                        + layer
                        + "\" (the current layer)."
            );
        }

        private static IEnumerable<CadPrompt> CopyToLayer(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsOf("Select objects to copy", e => true))
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            string layer = null;
            bool make = false;

            while (layer == null)
            {
                yield return CadPrompt
                    .ForKeywordOrText("Specify the destination layer name or", new[] { "?", "=" }, c.Database.Clayer)
                    .WithKeywordNote(" (select object)");

                if (c.Input.IsNone)
                {
                    layer = c.Database.Clayer;
                }
                else if (c.Input.Is("?"))
                {
                    foreach (CadPrompt prompt in ListLayerNames(c))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("="))
                {
                    yield return CadPrompt.ForEntity("Select an object with the desired layer name").Expecting("Last");
                    string picked = LayerOf(c);

                    if (
                        picked != null
                        && c.Database.LayerTable.Has(picked)
                        && c.Database.LayerTable[picked].IsDependent
                    )
                    {
                        c.Write("Invalid Layer name.");
                    }
                    else
                    {
                        layer = picked;
                    }
                }
                else if (c.Input.Kind == CadInputKind.Text)
                {
                    string typed = c.Input.Text.Trim();

                    if (!CadLayerEditor.IsLayerName(typed))
                    {
                        c.Write("Invalid characters in layer name.");
                        c.Write(string.Empty);
                        c.Write("The following characters are not valid in layer names:");
                        c.Write("        <>/\\\"\":;?*|,=`");
                    }
                    else if (c.Database.LayerTable.Has(typed))
                    {
                        if (c.Database.LayerTable[typed].IsDependent)
                        {
                            c.Write("Invalid Layer name.");
                        }
                        else
                        {
                            layer = c.Database.LayerTable[typed].Name;
                        }
                    }
                    else
                    {
                        yield return CadPrompt.ForKeyword(
                            "The layer '" + typed + "' does not exist. Do you want to create it?",
                            new[] { "Yes", "No" }
                        );

                        if (c.Input.Is("Yes"))
                        {
                            layer = typed;
                            make = true;
                        }
                    }
                }
            }

            c.OpenUndoStep();
            CadGroupMark mark = c.Document.MarkGroup();

            if (make)
            {
                CadEditResult added = CadLayerEditor.Add(c.Document, layer);

                if (!added.Succeeded)
                {
                    c.Document.BackTo(mark);
                    c.Write(added.Message);
                    yield break;
                }
            }

            List<string> copies = Transform(c, c.Selected, GeoTransform3.Identity, true);

            if (copies.Count == 0)
            {
                c.Document.BackTo(mark);
                yield break;
            }

            CadEditResult placed = CadPropertyEditor.Set(c.Document, copies, "Layer", layer);

            if (!placed.Succeeded)
            {
                c.Document.BackTo(mark);
                c.Write(placed.Message);
                yield break;
            }

            c.Write(string.Empty);
            c.Write(
                copies.Count.ToString(CultureInfo.InvariantCulture)
                    + " object(s) copied and placed on layer \""
                    + layer
                    + "\"."
            );
            yield return CadPrompt.ForPoint("Specify base point", null, new[] { "Displacement", "eXit" }, "eXit");
            GeoVector3? move = null;

            if (c.Input.IsPoint)
            {
                GeoPoint3 from = InputPoint3(c);
                var from2 = new GeoPoint2(from.X, from.Y);
                yield return CadPrompt.ForPoint(
                    "Specify second point of displacement or",
                    from2,
                    null,
                    "use first point as displacement"
                );
                move = c.Input.IsPoint ? InputPoint3(c) - from : AsDisplacement3(c, from);
            }
            else if (c.Input.Is("Displacement"))
            {
                yield return CadPrompt.ForPoint(
                    "Specify displacement",
                    null,
                    null,
                    Length(c, 0.0) + ", " + Length(c, 0.0) + ", " + Length(c, 0.0)
                );
                move = c.Input.IsPoint ? AsDisplacement3(c, InputPoint3(c)) : (GeoVector3?)null;
            }

            if (move.HasValue)
            {
                // The copy of what cannot be moved would stay on its source: it is taken out again.
                GeoTransform3 by = GeoTransform3.Translation(move.Value);
                IReadOnlyList<string> going = CadBodies.Going(c, copies, by, "copied");

                if (going.Count < copies.Count)
                {
                    EraseAll(c, copies.Except(going).ToList());
                }

                Transform(c, going, by, false);
            }
        }
    }
}
