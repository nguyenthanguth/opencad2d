using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What a tool of a palette does when it runs: the command it starts, wrapped so that the layer, colour, linetype and
    /// lineweight it sets (and, for a hatch tool, the pattern, angle and scale) are the current ones while it runs and the
    /// drawing's own are put back when it ends, however it ends; and the answers a block tool gives INSERT, which asks nothing
    /// of a palette. The session starts it (<see cref="CadCommandSession.StartTool"/>).
    /// </summary>
    internal static class CadToolRun
    {
        /// <summary>
        /// The words of a command tool's line: a leading <c>^C^C</c>, apostrophe and <c>_</c>/<c>.</c> prefixes left off;
        /// blanks separate words and collapse, while a semicolon ends the word before it, a semicolon with no word before
        /// it (after a blank or another semicolon) yields an empty word (Enter), and a leading semicolon is dropped.
        /// </summary>
        internal static IReadOnlyList<string> Words(string command) => Words(command, out _);

        /// <summary>
        /// Splits a command tool's macro into words and reports whether it invokes its command transparently:
        /// one or more leading <c>^C</c> cancel the running command first (even before an apostrophe, as AutoCAD's
        /// <c>^C^C'_Layer</c>); a macro with no leading <c>^C</c> that starts with <c>'</c> (before or after optional
        /// <c>_</c>/<c>.</c> prefixes, such as <c>'_zoom _w</c> or <c>_'zoom _w</c>) runs transparently; a macro with
        /// neither ends the running command first.
        /// </summary>
        internal static IReadOnlyList<string> Words(string command, out bool transparent)
        {
            string text = (command ?? string.Empty).Trim();
            bool hadCancel = false;

            while (text.StartsWith("^C", StringComparison.OrdinalIgnoreCase))
            {
                hadCancel = true;
                text = text.Substring(2).TrimStart();
            }

            text = text.TrimStart('_', '.');
            bool hasApostrophe = text.Length > 0 && text[0] == '\'';

            if (hasApostrophe)
            {
                text = text.Substring(1).TrimStart().TrimStart('_', '.');
            }

            var words = new List<string>();
            var current = new StringBuilder();

            foreach (char c in text)
            {
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                {
                    if (current.Length > 0)
                    {
                        words.Add(current.ToString());
                        current.Clear();
                    }
                }
                else if (c == ';')
                {
                    if (current.Length > 0)
                    {
                        words.Add(current.ToString());
                        current.Clear();
                    }
                    else if (words.Count > 0)
                    {
                        words.Add(string.Empty);
                    }
                }
                else
                {
                    current.Append(c);
                }
            }

            if (current.Length > 0)
            {
                words.Add(current.ToString());
            }

            transparent = !hadCancel && hasApostrophe && words.Count > 0;
            return words;
        }

        /// <summary>
        /// Wraps a command so that the overrides of a tool hold while it runs. A command a tool with no overrides starts is not
        /// wrapped, which makes it the command typed.
        /// </summary>
        internal static CadCommand Wrap(CadCommand inner, CadTool tool) =>
            tool.HasOverrides || tool.Kind == CadToolKind.Hatch
                ? new CadCommand(inner.Name, c => Overridden(c, inner, tool), inner.UsesSelection)
                : inner;

        private static IEnumerable<CadPrompt> Overridden(CadCommandContext c, CadCommand inner, CadTool tool)
        {
            string layer = c.Database.Clayer;
            DxfColor color = c.Database.CurrentColor;
            string linetype = c.Database.Celtype;
            DxfLineWeight weight = c.Database.Celweight;
            CadHatchSettings hatch = c.Document.HatchSettings;
            bool heldGroup = false;

            try
            {
                if (tool.HasOverrides && !c.Document.IsInGroup)
                {
                    // Snapshot the untouched drawing before overrides change CLAYER/CECOLOR/CELTYPE/CELWEIGHT,
                    // so undoing the first edit on a fresh drawing restores the original settings, not the tool's.
                    c.Document.EnsureStart();
                }

                Apply(c, tool);

                if (c.Document.IsInGroup)
                {
                    c.Document.BeginGroup(inner.Name);
                    heldGroup = true;
                }

                using (IEnumerator<CadPrompt> prompts = inner.Body(c).GetEnumerator())
                {
                    while (prompts.MoveNext())
                    {
                        if (!c.Document.IsInGroup)
                        {
                            heldGroup = false;
                        }
                        else if (!heldGroup)
                        {
                            c.Document.BeginGroup(inner.Name);
                            heldGroup = true;
                        }

                        yield return prompts.Current;
                    }
                }
            }
            finally
            {
                // The drawing may be another object by now (an undo makes a new one): what is put back is read from this one.
                DxfDatabase database = c.Database;

                if (
                    tool.Layer != null
                    && database.LayerTable.Has(layer)
                    && !CadCommands.IsOfReference(layer)
                    && !string.Equals(database.Clayer, layer)
                )
                {
                    database.Clayer = layer;
                }

                if (tool.Color != null && !database.CurrentColor.Equals(color))
                {
                    database.CurrentColor = color;
                }

                if (
                    tool.Linetype != null
                    && (
                        string.Equals(linetype, "ByLayer", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(linetype, "ByBlock", StringComparison.OrdinalIgnoreCase)
                        || CadLinetypes.CanBeGiven(database, linetype)
                    )
                    && !string.Equals(database.Celtype, linetype, StringComparison.Ordinal)
                )
                {
                    database.Celtype = linetype;
                }

                if (tool.LineWeight != null && database.Celweight != weight)
                {
                    database.Celweight = weight;
                }

                if (tool.Kind == CadToolKind.Hatch)
                {
                    c.Document.HatchSettings = hatch;
                }

                if (heldGroup && c.Document.IsInGroup)
                {
                    c.Document.EndGroup();
                }
            }
        }

        /// <summary>Makes the overrides current; one that cannot be said on the command line and left as it is.</summary>
        private static void Apply(CadCommandContext c, CadTool tool)
        {
            DxfDatabase database = c.Database;

            if (tool.Layer != null)
            {
                SetLayer(c, tool.Layer);
            }

            if (tool.Color != null)
            {
                string refused = CadPropertyEditor.ParseColor(tool.Color, out DxfColor color);

                if (refused == null && color.IsByColor)
                {
                    refused = "The drawing keeps the colour of new objects as an index: ByLayer, ByBlock or 1 to 255.";
                }

                if (refused != null)
                {
                    c.Write("The colour " + tool.Color + " of the tool is not used: " + refused);
                }
                else
                {
                    database.CurrentColor = color;
                }
            }

            if (tool.Linetype != null)
            {
                string name =
                    string.Equals(tool.Linetype, "ByLayer", StringComparison.OrdinalIgnoreCase) ? "ByLayer"
                    : string.Equals(tool.Linetype, "ByBlock", StringComparison.OrdinalIgnoreCase) ? "ByBlock"
                    : database
                        .LinetypeTable.Select(l => l.Name)
                        .FirstOrDefault(n => string.Equals(n, tool.Linetype, StringComparison.OrdinalIgnoreCase));

                if (name == null)
                {
                    c.Write("Linetype " + tool.Linetype + " of the tool is not loaded: the current linetype is used.");
                }
                else
                {
                    database.Celtype = name;
                }
            }

            if (tool.LineWeight != null)
            {
                try
                {
                    database.Celweight = (DxfLineWeight)tool.LineWeight.Value;
                }
                catch (Exception exception)
                    when (exception is ArgumentException || exception is InvalidOperationException)
                {
                    c.Write(
                        "The lineweight "
                            + tool.LineWeight.Value.ToString(CultureInfo.InvariantCulture)
                            + " of the tool is not used: "
                            + exception.Message
                    );
                }
            }

            if (tool.Kind == CadToolKind.Hatch)
            {
                c.Document.HatchSettings = HatchSettingsOf(tool, c.Document.HatchSettings);
            }
        }

        /// <summary>Makes a layer current, the layer made first where the drawing has none; a frozen one, or a name no layer has, is said and left.</summary>
        private static void SetLayer(CadCommandContext c, string name)
        {
            string trimmed = name.Trim();

            if (!c.Database.LayerTable.Has(trimmed))
            {
                c.OpenUndoStep();
                CadEditResult made = CadLayerEditor.Add(c.Document, trimmed);

                if (!made.Succeeded)
                {
                    c.Write("The layer " + name + " of the tool is not used: " + made.Message);
                    return;
                }
            }

            DxfLayerTableRecord layer = c.Database.LayerTable[trimmed];

            if (layer.IsFrozen || layer.IsDependent || CadCommands.IsOfReference(layer.Name))
            {
                c.Write("The layer " + layer.Name + " of the tool cannot be current: the current layer is used.");
                return;
            }

            c.Database.Clayer = layer.Name;
        }

        /// <summary>The settings HATCH makes a tool's hatch with: the document's, the type, pattern, angle, scale and association of the tool put over them.</summary>
        internal static CadHatchSettings HatchSettingsOf(CadTool tool, CadHatchSettings basis)
        {
            CadHatchSettings settings = basis.Clone();
            settings.Type = tool.HatchType;
            settings.PatternName = tool.Pattern;
            settings.PatternFile = null;

            if (tool.HatchType == CadHatchType.Gradient)
            {
                settings.GradientAngle = tool.Angle;
            }
            else
            {
                settings.Angle = tool.Angle;
            }

            settings.Scale = tool.Scale;
            settings.Spacing = tool.Spacing;
            settings.GradientName = tool.Gradient;
            settings.Associative = tool.Associative;

            // The layer and colour are the tool's overrides, the current ones while it runs.
            settings.Layer = null;
            settings.Color = null;
            return settings;
        }

        /// <summary>
        /// What is wrong with a block tool before it starts, null where it can: the block is not in the drawing open and the
        /// tool's drawing is no file. <paramref name="file"/> is the drawing INSERT takes the block from, null for the drawing open.
        /// </summary>
        internal static string BlockProblem(CadDocument document, CadTool tool, out string file)
        {
            file = null;

            // A block the drawing has is placed as it is, whatever file the tool names: no question of redefining it.
            if (tool.BlockName.Length > 0 && document.Database.BlockTable.Has(tool.BlockName))
            {
                return null;
            }

            if (string.IsNullOrEmpty(tool.File))
            {
                return "The drawing has no block " + tool.BlockName + ".";
            }

            if (!System.IO.File.Exists(tool.File))
            {
                return tool.File + " cannot be found.";
            }

            file = Path.GetFullPath(tool.File);
            return null;
        }

        /// <summary>Gives INSERT's request the answers of a block tool: its block, scale, rotation, whether they are asked, and where it is put.</summary>
        internal static void Answer(CadInsertRequest request, CadTool tool, string file, GeoPoint2? at)
        {
            request.FileName = file;
            request.Name = tool.BlockName;
            request.Scale = new GeoVector3(tool.Scale, tool.Scale, tool.Scale);
            request.SpecifyScaleOnScreen = tool.PromptForScale;
            request.Rotation = tool.Angle * (Math.PI / 180.0);
            request.SpecifyRotationOnScreen = tool.PromptForRotation;
            request.Explode = tool.Explode;
            request.Repeat = false;
            request.SpecifyPointOnScreen = !at.HasValue;

            if (at.HasValue)
            {
                request.Point = new GeoPoint3(at.Value.X, at.Value.Y, 0.0);
            }

            request.Action = CadDialogAction.Ok;
        }
    }
}
