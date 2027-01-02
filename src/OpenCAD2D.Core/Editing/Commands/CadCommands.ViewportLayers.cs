using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The layers of the viewports of the layouts: VPLAYER, which lists the layers frozen in a viewport, overrides or removes
    /// per-viewport colour, linetype, lineweight, transparency and plot-style overrides, freezes, thaws and resets layers in
    /// viewports, adds layers frozen in all of them and sets what new viewports freeze; and LAYVPI, which freezes the layer of
    /// each object picked in every viewport but the one worked through. Each run is one undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>The key LAYVPI keeps its setting under: 1 for the viewports of the current layout only, else of all layouts.</summary>
        // not translated: a key of the session's values
        private const string LayvpiCurrentLayout = "layvpi:current layout";

        private static readonly string[] ModelViewportLayerOptions = { "Newfrz", "Vpvisdflt" };
        private static readonly string[] LayoutViewportLayerOptions =
        {
            "?",
            "Color",
            "Ltype",
            "LWeight",
            "TRansparency",
            "Freeze",
            "Thaw",
            "Reset",
            "reMoveoverrides",
            "Newfrz",
            "Vpvisdflt",
        };

        // As LayoutViewportLayerOptions, with PStyle after LWeight, for a drawing of named plot styles.
        private static readonly string[] NamedViewportLayerOptions = LayoutViewportLayerOptions
            .SelectMany(o => o == "LWeight" ? new[] { o, "PStyle" } : new[] { o })
            .ToArray();

        private static readonly string[] RemoveOverrideOptions =
        {
            "Color",
            "Ltype",
            "LWeight",
            "PStyle",
            "TRansparency",
            "All",
        };

        // not translated: a keyword
        private static readonly string[] ViewportTargetOptions = { "All", "Select", "Current", "eXcept current" };

        private static readonly string[] StandardColorNames =
        {
            "Red",
            "Yellow",
            "Green",
            "Cyan",
            "Blue",
            "Magenta",
            "White",
        };

        private static string OverrideLayerPrompt =>
            CadTexts.Prompt(
                "cmd.viewport-layers.enter-layer-name-s-to-receive",
                null,
                "<specify layers by object selection>"
            );

        /// <summary>
        /// VPLAYER: on a layout tab "Enter an option
        /// [?/Color/Ltype/LWeight/TRansparency/Freeze/Thaw/Reset/reMoveoverrides/Newfrz/Vpvisdflt]:", and on the Model tab only
        /// "Enter an option [Newfrz/Vpvisdflt]:", until Enter. A drawing with named plot styles (PSTYLEMODE 0) is offered PStyle
        /// after LWeight, which asks "Enter Plot Style Name or [?] &lt;Normal&gt;:" (Enter goes back to the options; a name the
        /// layout's table does not have is "Unknown plot style."); in a colour-dependent drawing PStyle typed asks the options
        /// again, as AutoCAD 2021 does. Color, Ltype, LWeight, PStyle, TRansparency, reMoveoverrides, Freeze,
        /// Thaw and Reset take layer names (commas and wild cards, as WALL*,DIM) or, on Enter, the layers of objects selected,
        /// then the viewports: All across all layouts, those Selected (temporarily switching to paper space when in MSPACE), the
        /// Current one or all eXcept current.
        /// </summary>
        private static IEnumerable<CadPrompt> ViewportLayer(CadCommandContext c)
        {
            c.OpenUndoStep();

            while (true)
            {
                bool named = !c.Database.PlotStyleMode;
                string[] options =
                    c.Document.CurrentSpace.IsModel ? ModelViewportLayerOptions
                    : named ? NamedViewportLayerOptions
                    : LayoutViewportLayerOptions;
                CadPrompt ask = CadPrompt.ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), options);

                if (!c.Document.CurrentSpace.IsModel)
                {
                    ask = named ? ask.Abbreviating(new[] { "PStyle" }, new[] { "P" }) : ask.Hiding("PStyle", "P");
                }

                yield return ask;

                if (c.Input.IsNone)
                {
                    yield break;
                }

                if (c.Input.Is("PStyle") || c.Input.Is("P"))
                {
                    if (!named)
                    {
                        continue;
                    }

                    var style = new Ref<string>();

                    foreach (CadPrompt prompt in AskViewportLayerPlotStyle(c, style))
                    {
                        yield return prompt;
                    }

                    if (style.Value == null)
                    {
                        continue;
                    }

                    string chosen = style.Value;

                    foreach (
                        CadPrompt prompt in ApplyViewportOverride(c, (vps, layers) =>
                            SetViewportPlotStyle(c, vps, layers, chosen)
                        )
                    )
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("?"))
                {
                    foreach (CadPrompt prompt in OnThePaper(c, ListViewportFrozenLayers(c)))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Newfrz"))
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.viewport-layers.enter-name-s-of-new-layers"));

                    var newNames = new List<string>();

                    foreach (string name in (c.Input.Text ?? string.Empty).Split(','))
                    {
                        if (name.Trim().Length > 0)
                        {
                            newNames.Add(name);
                        }
                    }

                    var refusals = new List<string>();
                    CadEditResult added = CadViewportLayerEditor.AddFrozenInAllViewports(
                        c.Document,
                        newNames,
                        c.Command.Name,
                        refusals
                    );

                    foreach (string refusal in refusals)
                    {
                        c.Write(refusal);
                    }

                    Said(c, added);
                    continue;
                }

                if (c.Input.Is("Color"))
                {
                    var color = new Ref<DxfColor>();

                    foreach (CadPrompt prompt in AskViewportLayerColor(c, color))
                    {
                        yield return prompt;
                    }

                    if (color.Value == null)
                    {
                        continue;
                    }

                    DxfColor chosen = color.Value;

                    foreach (
                        CadPrompt prompt in ApplyViewportOverride(c, (vps, layers) =>
                            CadViewportLayerEditor.SetColor(c.Document, vps, layers, chosen)
                        )
                    )
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Ltype"))
                {
                    var linetype = new Ref<string>();

                    foreach (CadPrompt prompt in AskViewportLayerLinetype(c, linetype))
                    {
                        yield return prompt;
                    }

                    if (linetype.Value == null)
                    {
                        continue;
                    }

                    string chosen = linetype.Value;

                    foreach (
                        CadPrompt prompt in ApplyViewportOverride(c, (vps, layers) =>
                            CadViewportLayerEditor.SetLinetype(c.Document, vps, layers, chosen)
                        )
                    )
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("LWeight"))
                {
                    var weight = new Ref<DxfLineWeight?>();

                    foreach (CadPrompt prompt in AskViewportLayerLineWeight(c, weight))
                    {
                        yield return prompt;
                    }

                    if (!weight.Value.HasValue)
                    {
                        continue;
                    }

                    DxfLineWeight chosen = weight.Value.Value;

                    foreach (
                        CadPrompt prompt in ApplyViewportOverride(c, (vps, layers) =>
                            CadViewportLayerEditor.SetLineWeight(c.Document, vps, layers, chosen)
                        )
                    )
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("TRansparency"))
                {
                    var transparency = new Ref<DxfTransparency?>();

                    foreach (CadPrompt prompt in AskViewportLayerTransparency(c, transparency))
                    {
                        yield return prompt;
                    }

                    if (!transparency.Value.HasValue)
                    {
                        continue;
                    }

                    DxfTransparency chosen = transparency.Value.Value;

                    foreach (
                        CadPrompt prompt in ApplyViewportOverride(c, (vps, layers) =>
                            CadViewportLayerEditor.SetTransparency(c.Document, vps, layers, chosen)
                        )
                    )
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("reMoveoverrides"))
                {
                    string property;

                    while (true)
                    {
                        yield return CadPrompt
                            .ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), RemoveOverrideOptions)
                            .Abbreviating(new[] { "PStyle", "TRansparency" }, new[] { "P", "T" });

                        if (c.Input.Kind == CadInputKind.Keyword)
                        {
                            property = c.Input.Text;
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.common.invalid-option"));
                    }

                    var layersToRemove = new Ref<List<string>>();

                    foreach (CadPrompt prompt in AskViewportLayers(c, OverrideLayerPrompt, layersToRemove))
                    {
                        yield return prompt;
                    }

                    if (layersToRemove.Value == null || layersToRemove.Value.Count == 0)
                    {
                        continue;
                    }

                    var targetsToRemove = new Ref<List<string>>();

                    foreach (CadPrompt prompt in AskViewportTargets(c, targetsToRemove))
                    {
                        yield return prompt;
                    }

                    if (targetsToRemove.Value == null)
                    {
                        continue;
                    }

                    Said(
                        c,
                        KeepingOverrides(c, () =>
                            CadViewportLayerEditor.RemovePropertyOverride(
                                c.Document,
                                layersToRemove.Value,
                                targetsToRemove.Value,
                                property,
                                c.Command.Name
                            )
                        )
                    );
                    continue;
                }

                bool freeze = c.Input.Is("Freeze");
                bool thaw = c.Input.Is("Thaw");
                bool reset = c.Input.Is("Reset");
                var layersRef = new Ref<List<string>>();

                if (thaw)
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.viewport-layers.enter-layer-name-s-to-thaw"));

                    if (!c.Input.IsNone && !string.IsNullOrWhiteSpace(c.Input.Text))
                    {
                        layersRef.Value = LayersNamed(c, c.Input.Text);
                    }
                }
                else
                {
                    foreach (
                        CadPrompt prompt in AskViewportLayers(
                            c,
                            freeze
                                    ? CadTexts.Prompt(
                                        "cmd.viewport-layers.enter-layer-name-s-to-freeze-or",
                                        null,
                                        "<specify layers by object selection>"
                                    )
                                : reset
                                    ? CadTexts.Prompt(
                                        "cmd.viewport-layers.enter-layer-name-s-to-reset-or",
                                        null,
                                        "<specify layers by object selection>"
                                    )
                                : CadTexts.Prompt(
                                    "cmd.viewport-layers.enter-layer-name-s-to-change-visibility-or",
                                    null,
                                    "<specify layers by object selection>"
                                ),
                            layersRef
                        )
                    )
                    {
                        yield return prompt;
                    }
                }

                List<string> layers = layersRef.Value;

                if (layers == null || layers.Count == 0)
                {
                    continue;
                }

                if (!freeze && !thaw && !reset)
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.viewport-layers.enter-a-viewport-visibility-option"),
                        new[] { "Frozen", "Thawed" },
                        "Thawed"
                    );
                    bool frozen = c.Input.Is("Frozen");

                    Said(c, CadViewportLayerEditor.SetFrozenInNewViewports(c.Document, layers, frozen, c.Command.Name));
                    continue;
                }

                var viewportsRef = new Ref<List<string>>();

                foreach (CadPrompt prompt in AskViewportTargets(c, viewportsRef))
                {
                    yield return prompt;
                }

                List<string> viewports = viewportsRef.Value;

                if (viewports == null)
                {
                    continue;
                }

                // AutoCAD 2021: LAYERP takes back the freezes of the viewport current when they were made and no other, the sheet's
                // own in paper space, so that a viewport selected from there leaves no previous layer status.
                c.Document.LayerFreezesKeptIn = (
                    c.Document.ActiveViewport ?? CadViewportLayerEditor.SheetViewport(c.Document.CurrentSpace)
                )?.Handle
                    ?? string.Empty;

                try
                {
                    if (reset)
                    {
                        var toFreeze = new List<string>();
                        var toThaw = new List<string>();

                        foreach (string layer in layers)
                        {
                            (c.Database.LayerTable[layer].ViewportVisibilityDefault ? toFreeze : toThaw).Add(layer);
                        }

                        Said(
                            c,
                            CadViewportLayerEditor.SetFrozen(
                                c.Document,
                                viewports,
                                toFreeze,
                                toThaw,
                                c.Command.Name,
                                allowPaperViewport: true
                            )
                        );
                    }
                    else
                    {
                        Said(
                            c,
                            CadViewportLayerEditor.SetFrozen(
                                c.Document,
                                viewports,
                                layers,
                                freeze,
                                c.Command.Name,
                                allowPaperViewport: true
                            )
                        );
                    }
                }
                finally
                {
                    c.Document.LayerFreezesKeptIn = null;
                }
            }
        }

        // AutoCAD 2021: from a floating viewport LAYERP takes back the overrides VPLAYER wrote in that one alone; from paper
        // space those of every viewport written in.
        private static CadEditResult KeepingOverrides(CadCommandContext c, Func<CadEditResult> edit)
        {
            c.Document.LayerOverridesKeptIn = c.Document.ActiveViewport?.Handle;

            try
            {
                return edit();
            }
            finally
            {
                c.Document.LayerOverridesKeptIn = null;
            }
        }

        /// <summary>Asks layers and viewports for a VPLAYER property override and applies <paramref name="apply"/> to all the pairs in one edit.</summary>
        private static IEnumerable<CadPrompt> ApplyViewportOverride(
            CadCommandContext c,
            Func<IReadOnlyList<string>, IReadOnlyList<string>, CadEditResult> apply
        )
        {
            var layersRef = new Ref<List<string>>();

            foreach (CadPrompt prompt in AskViewportLayers(c, OverrideLayerPrompt, layersRef))
            {
                yield return prompt;
            }

            if (layersRef.Value == null || layersRef.Value.Count == 0)
            {
                yield break;
            }

            var viewportsRef = new Ref<List<string>>();

            foreach (CadPrompt prompt in AskViewportTargets(c, viewportsRef))
            {
                yield return prompt;
            }

            if (viewportsRef.Value == null)
            {
                yield break;
            }

            Said(c, KeepingOverrides(c, () => apply(viewportsRef.Value, layersRef.Value)));
        }

        /// <summary>
        /// Asks layer names (comma-separated wildcards) or, on Enter, objects whose layers are taken; writes them into
        /// <paramref name="layers"/>.
        /// </summary>
        private static IEnumerable<CadPrompt> AskViewportLayers(
            CadCommandContext c,
            string prompt,
            Ref<List<string>> layers
        )
        {
            yield return CadPrompt.ForString(prompt);

            if (c.Input.IsNone || string.IsNullOrWhiteSpace(c.Input.Text))
            {
                yield return CadPrompt.ForSelection();
                layers.Value = LayersOfObjects(c, c.Input.Handles);
            }
            else
            {
                layers.Value = LayersNamed(c, c.Input.Text);
            }
        }

        /// <summary>
        /// Asks "Specify viewport(s) [All/Select/Current/eXcept current] &lt;Current&gt;:" and resolves the viewport handles:
        /// All and eXcept current span every layout in the drawing, the sheets' own viewports included, as AutoCAD 2021
        /// writes them (group 331 and the layers' overrides), and Current in paper space is the sheet's own; while Select
        /// temporarily switches to paper space when called from MSPACE so viewport borders can be picked.
        /// </summary>
        private static IEnumerable<CadPrompt> AskViewportTargets(CadCommandContext c, Ref<List<string>> viewports)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.viewport-layers.specify-viewport-s"),
                ViewportTargetOptions,
                "Current"
            );
            DxfViewport current = CadViewportLayerEditor.TargetViewport(c.Document);

            if (c.Input.Is("Select"))
            {
                var selected = new List<string>();

                foreach (CadPrompt prompt in OnThePaper(c, SelectViewportsOnPaper(c, selected)))
                {
                    yield return prompt;
                }

                viewports.Value = selected;
            }
            else if (c.Input.Is("All") || c.Input.Is("eXcept current"))
            {
                bool except = c.Input.Is("eXcept current");
                DxfViewport excluded = current;

                if (
                    except
                    && excluded == null
                    && !c.Document.CurrentSpace.IsModel
                    && c.Document.CurrentSpace.Block != null
                )
                {
                    // In PSPACE (CVPORT = 1), AutoCAD 2021's "eXcept current" skips the active layout's id-1 viewport.
                    excluded = CadViewportLayerEditor.SheetViewport(c.Document.CurrentSpace);
                }

                IReadOnlyList<DxfViewport> all = CadViewportLayerEditor.AllLayoutViewports(c.Document);
                var matched = new List<string>();

                foreach (DxfViewport viewport in all)
                {
                    if (
                        !except
                        || excluded == null
                        || !string.Equals(viewport.Handle, excluded.Handle, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        matched.Add(viewport.Handle);
                    }
                }

                viewports.Value = matched;
            }
            else if (current != null)
            {
                viewports.Value = new List<string> { current.Handle };
            }
            else if (CadViewportLayerEditor.SheetViewport(c.Document.CurrentSpace) is DxfViewport sheet)
            {
                // In paper space the current viewport is the sheet's own, as AutoCAD 2021's CVPORT 1.
                viewports.Value = new List<string> { sheet.Handle };
            }
            else
            {
                c.Write(CadTexts.Get("cmd.viewport-layers.there-is-no-current-viewport-enter"));
            }
        }

        private static IEnumerable<CadPrompt> ListViewportFrozenLayers(CadCommandContext c)
        {
            yield return CadPrompt.ForEntity(CadTexts.Get("cmd.viewport-layers.select-a-viewport"));
            DxfViewport listed =
                c.Input.Kind == CadInputKind.Selection
                    ? CadViewportClips.ViewportOf(c.Document, c.Input.Handles[0])
                    : null;

            if (listed == null || listed.Number == 1)
            {
                c.Write(CadTexts.Get("cmd.viewport-layers.the-object-selected-is-not-a"));
                yield break;
            }

            c.Write(
                CadTexts.Format(
                    "cmd.viewport-layers.layers-currently-frozen-in-viewport",
                    listed.Number.ToString(CultureInfo.InvariantCulture)
                )
            );
            c.Write(string.Empty);
            IReadOnlyList<DxfLayerTableRecord> frozen = listed.GetFrozenLayers();

            if (frozen.Count == 0)
            {
                c.Write("  *NONE*");
            }
            else
            {
                foreach (DxfLayerTableRecord layer in frozen)
                {
                    c.Write("\"" + layer.Name + "\"");
                }
            }
        }

        private static IEnumerable<CadPrompt> SelectViewportsOnPaper(CadCommandContext c, List<string> selected)
        {
            yield return CadPrompt.ForSelection();

            foreach (string handle in c.Input.Handles)
            {
                if (c.Document.FindEntity(handle) is DxfViewport viewport && viewport.Number != 1)
                {
                    selected.Add(viewport.Handle);
                }
            }
        }

        /// <summary>
        /// VPLAYER Color value prompt: "New color [Truecolor/COlorbook] :" for ACI 1-255, standard color name, or Truecolor
        /// "Red,Green,Blue:"; leaves <paramref name="color"/> null when Enter or COlorbook ends it.
        /// </summary>
        private static IEnumerable<CadPrompt> AskViewportLayerColor(CadCommandContext c, Ref<DxfColor> color) =>
            AskColor(
                c,
                CadTexts.Get("cmd.viewport-layers.new-color"),
                null,
                allowByLayerByBlock: false,
                spaceBeforeColon: true,
                color
            );

        /// <summary>
        /// Shared color prompt ("[Truecolor/COlorbook]") for ACI 1-255, standard color names (and unique prefixes), Truecolor
        /// "Red,Green,Blue:", and optionally BYLAYER/BYBLOCK; leaves <paramref name="color"/> null when Enter or COlorbook ends it.
        /// </summary>
        private static IEnumerable<CadPrompt> AskColor(
            CadCommandContext c,
            string message,
            string offered,
            bool allowByLayerByBlock,
            bool spaceBeforeColon,
            Ref<DxfColor> color
        )
        {
            while (true)
            {
                CadPrompt prompt = CadPrompt.ForKeywordOrText(message, new[] { "Truecolor", "COlorbook" }, offered);

                if (spaceBeforeColon)
                {
                    prompt = prompt.WithSpaceBeforeColon();
                }

                yield return prompt;

                if (c.Input.IsNone)
                {
                    yield break;
                }

                if (c.Input.Is("COlorbook"))
                {
                    c.Write(CadTexts.Get("cmd.viewport-layers.color-books-are-not-available-here"));
                    yield break;
                }

                if (c.Input.Is("Truecolor"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.viewport-layers.red-green-blue"));

                        if (!c.Input.IsNone && c.Input.Kind != CadInputKind.Text)
                        {
                            yield break;
                        }

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            string rgbText = c.Input.Text.Trim();

                            if (CadPropertyEditor.ParseColor(rgbText, out DxfColor rgb) == null && rgb.IsByColor)
                            {
                                color.Value = rgb;
                                yield break;
                            }
                        }

                        c.Write(CadTexts.Get("cmd.viewport-layers.invalid-color-type-three-comma-separated"));
                    }
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.Text.Trim();

                if (
                    string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(typed, "ByBlock", StringComparison.OrdinalIgnoreCase)
                )
                {
                    if (!allowByLayerByBlock)
                    {
                        c.Write(CadTexts.Get("cmd.viewport-layers.invalid-color"));
                        continue;
                    }

                    color.Value = string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase)
                        ? DxfColor.ByLayer
                        : DxfColor.ByBlock;
                    yield break;
                }

                if (int.TryParse(typed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index))
                {
                    if (index < 1 || index > 255)
                    {
                        c.Write(CadTexts.Get("cmd.viewport-layers.invalid-color-number"));
                        continue;
                    }

                    color.Value = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)index);
                    yield break;
                }

                if (CadPropertyEditor.ParseColor(typed, out DxfColor named) == null && named.IsByAci)
                {
                    color.Value = named;
                    yield break;
                }

                int prefixMatch = -1;

                for (int i = 0; i < StandardColorNames.Length; i++)
                {
                    if (StandardColorNames[i].StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                    {
                        prefixMatch = prefixMatch < 0 ? i + 1 : 0;
                    }
                }

                if (prefixMatch > 0)
                {
                    color.Value = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)prefixMatch);
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.common.color-number-required"));
            }
        }

        /// <summary>
        /// VPLAYER Ltype value prompt: "Enter loaded linetype name or [?] &lt;Continuous&gt;:", listing loaded linetypes on ?,
        /// refusing ByLayer/ByBlock, and loading a built-in linetype when absent from the drawing via
        /// <see cref="FindOrLoadLinetype"/>; leaves <paramref name="linetype"/> null when ? or an unknown name returns
        /// silently to the main prompt.
        /// </summary>
        private static IEnumerable<CadPrompt> AskViewportLayerLinetype(CadCommandContext c, Ref<string> linetype)
        {
            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Prompt("cmd.viewport-layers.enter-loaded-linetype-name-or", "[?]", null),
                    "Continuous"
                );

                if (!c.Input.IsNone && c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.IsNone ? "Continuous" : c.Input.Text.Trim().Trim('"');

                if (typed.Length == 0)
                {
                    typed = "Continuous";
                }

                if (typed == "?")
                {
                    foreach (CadPrompt prompt in ListLoadedLinetypes(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (
                    string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(typed, "ByBlock", StringComparison.OrdinalIgnoreCase)
                )
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-linetype-name"));
                    continue;
                }

                linetype.Value = FindOrLoadLinetype(c, typed, false);
                yield break;
            }
        }

        /// <summary>
        /// VPLAYER LWeight value prompt: "Enter lineweight (0.0mm - 2.11mm):", refusing ByLayer/ByBlock and reusing
        /// <see cref="ChangeWeight"/> for Default, standard widths and nearest-valid rounding;
        /// Enter returns null.
        /// </summary>
        private static IEnumerable<CadPrompt> AskViewportLayerLineWeight(
            CadCommandContext c,
            Ref<DxfLineWeight?> weight
        )
        {
            string prompt = LineweightPromptRange(LineweightsInInches(c.Session));

            while (true)
            {
                yield return CadPrompt.ForString(prompt);

                if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.Text.Trim();

                if (typed.Length == 0)
                {
                    yield break;
                }

                if (
                    string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(typed, "ByBlock", StringComparison.OrdinalIgnoreCase)
                )
                {
                    c.Write(CadTexts.Get("cmd.viewport-layers.invalid-weight"));
                    continue;
                }

                if (ChangeWeight(c, typed, out DxfLineWeight parsed))
                {
                    weight.Value = parsed;
                    yield break;
                }
            }
        }

        /// <summary>
        /// VPLAYER PStyle value prompt: "Enter Plot Style Name or [?] &lt;Normal&gt;:", the names those
        /// <see cref="FindNamedPlotStyle"/> takes; leaves <paramref name="style"/> null when Enter ends it.
        /// </summary>
        private static IEnumerable<CadPrompt> AskViewportLayerPlotStyle(CadCommandContext c, Ref<string> style)
        {
            while (true)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Prompt("cmd.viewport-layers.enter-plot-style-name-or", "[?]", null), "Normal")
                    .AllowingSpaces();

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.Text.Trim().Trim('"');

                if (typed.Length == 0)
                {
                    yield break;
                }

                if (typed == "?")
                {
                    WritePlotStyleNames(c);
                    continue;
                }

                style.Value = FindNamedPlotStyle(c, typed);

                if (style.Value != null)
                {
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.common.unknown-plot-style"));
            }
        }

        /// <summary>The plot styles of the current layout's table, Normal alone where it names none: what PStyle's <c>?</c> lists.</summary>
        private static IEnumerable<string> ListedPlotStyles(CadCommandContext c) =>
            CadCurrentPlotStyle
                .Names(c.Document)
                .Where(n => n != CadCurrentPlotStyle.ByLayer && n != CadCurrentPlotStyle.ByBlock);

        private static void WritePlotStyleNames(CadCommandContext c)
        {
            c.Write(CadTexts.Get("cmd.viewport-layers.plot-style-names"));
            c.Write("=================");

            foreach (string name in ListedPlotStyles(c))
            {
                c.Write(name);
            }
        }

        /// <summary>
        /// The name a typed plot style stands for, letters of either case the same: one <c>?</c> lists, or one the drawing's
        /// ACAD_PLOTSTYLENAME holds, which AutoCAD 2021 takes though it does not list it; null for any other.
        /// </summary>
        private static string FindNamedPlotStyle(CadCommandContext c, string typed) =>
            ListedPlotStyles(c).FirstOrDefault(n => string.Equals(n, typed, StringComparison.OrdinalIgnoreCase))
            ?? CadLayerEditor.FindPlotStyle(c.Database, typed);

        /// <summary>
        /// Gives a style of the layout's table that ACAD_PLOTSTYLENAME has no entry of yet its entry, as AutoCAD adds it when the
        /// style is first used; null where it has one.
        /// </summary>
        private static CadEditResult AddPlotStyle(CadCommandContext c, string style) =>
            CadLayerEditor.FindPlotStyle(c.Database, style) != null
                ? null
                : c.Document.ApplyEdit(
                    c.Command.Name,
                    new[]
                    {
                        // not translated: the name of an edit, read by programs
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Plot style " + style, null, style)
                        {
                            DrawsNothing = true,
                        },
                    },
                    s => CadCurrentPlotStyle.HandleOf(s.Database, style)
                );

        /// <summary>Overrides the plot style of layers in viewports (see <see cref="AddPlotStyle"/>).</summary>
        private static CadEditResult SetViewportPlotStyle(
            CadCommandContext c,
            IReadOnlyList<string> viewports,
            IReadOnlyList<string> layers,
            string style
        )
        {
            CadEditResult added = AddPlotStyle(c, style);

            if (added != null && !added.Succeeded)
            {
                return added;
            }

            return CadViewportLayerEditor.SetPlotStyle(c.Document, viewports, layers, style);
        }

        /// <summary>
        /// VPLAYER TRansparency value prompt: "Enter transparency value (0-90):", reusing
        /// <see cref="CadPropertyEditor.ParseTransparency"/>; Enter leaves <paramref name="transparency"/> null.
        /// </summary>
        private static IEnumerable<CadPrompt> AskViewportLayerTransparency(
            CadCommandContext c,
            Ref<DxfTransparency?> transparency
        )
        {
            while (true)
            {
                yield return CadPrompt
                    .ForInteger(CadTexts.Get("cmd.viewport-layers.enter-transparency-value-0-90"))
                    .Refusing(CadTexts.Get("error.viewport-layers.requires-an-integer-between-0-and"));

                if (c.Input.IsNone || c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                int percent = (int)c.Input.Number;

                if (
                    c.Input.Number >= 0
                    && c.Input.Number <= 90
                    && c.Input.Number == Math.Floor(c.Input.Number)
                    && CadPropertyEditor.ParseTransparency(
                        percent.ToString(CultureInfo.InvariantCulture),
                        out DxfTransparency parsed
                    ) == null
                )
                {
                    transparency.Value = parsed;
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.viewport-layers.requires-an-integer-between-0-and"));
            }
        }

        /// <summary>
        /// LAYVPI: the layer of each object picked frozen in every viewport but the one worked through, of all layouts or of the
        /// current one (Settings), until Enter; Undo thaws the last again. Refused on the Model tab and on the paper.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerViewportIsolate(CadCommandContext c)
        {
            if (c.Document.CurrentSpace.IsModel)
            {
                c.Write(CadTexts.Get("cmd.common.not-in-model-tab"));
                yield break;
            }

            DxfViewport current = c.Document.ActiveViewport;

            if (current == null)
            {
                c.Write(CadTexts.Get("cmd.viewport-layers.layvpi-works-in-a-viewport-enter"));
                yield break;
            }

            c.OpenUndoStep();
            var done = new List<KeyValuePair<string, List<string>>>();

            while (true)
            {
                bool layoutOnly = c.Remembered(LayvpiCurrentLayout, 0.0) > 0.0;
                c.Write(
                    layoutOnly
                        ? CadTexts.Get("cmd.viewport-layers.current-settings-viewports-current-layout")
                        : CadTexts.Get("cmd.viewport-layers.current-settings-viewports-all-layouts")
                );
                yield return CadPrompt.ForEntity(
                    CadTexts.Get("cmd.viewport-layers.select-objects-on-the-layer-to"),
                    new[] { "Settings", "Undo" }
                );

                if (c.Input.Is("Settings"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.viewport-layers.enter-an-option-for-viewports"),
                        new[] { "All layouts", "Current layout" },
                        layoutOnly ? "Current layout" : "All layouts"
                    );
                    c.Remember(LayvpiCurrentLayout, c.Input.Is("Current layout") ? 1.0 : 0.0);
                    continue;
                }

                if (c.Input.Is("Undo"))
                {
                    if (done.Count == 0)
                    {
                        c.Write(CadTexts.Get("cmd.common.nothing-to-undo"));
                        continue;
                    }

                    KeyValuePair<string, List<string>> last = done[done.Count - 1];
                    done.RemoveAt(done.Count - 1);
                    CadViewportLayerEditor.SetFrozen(c.Document, last.Value, new[] { last.Key }, false, c.Command.Name);
                    continue;
                }

                string name = LayerOf(c);

                if (name == null)
                {
                    yield break;
                }

                var others = new List<string>();
                IEnumerable<DxfViewport> scope = layoutOnly
                    ? ViewportsOfLayout(c.Document.CurrentSpace)
                    : CadViewportLayerEditor.LayoutViewports(c.Document);

                foreach (DxfViewport viewport in scope)
                {
                    if (
                        !string.Equals(viewport.Handle, current.Handle, StringComparison.OrdinalIgnoreCase)
                        && !viewport.IsLayerFrozenInViewport(c.Database.LayerTable[name])
                    )
                    {
                        others.Add(viewport.Handle);
                    }
                }

                CadEditResult result = CadViewportLayerEditor.SetFrozen(
                    c.Document,
                    others,
                    new[] { name },
                    true,
                    c.Command.Name
                );

                if (result.Succeeded)
                {
                    done.Add(new KeyValuePair<string, List<string>>(name, others));
                    c.Write(CadTexts.Format("cmd.viewport-layers.layer-has-been-frozen-in-all", name));
                }
                else
                {
                    c.Write(result.Message);
                }
            }
        }

        /// <summary>The viewports of one layout, its sheet's own left out, in the order of its block.</summary>
        private static List<DxfViewport> ViewportsOfLayout(CadSpace space)
        {
            var found = new List<DxfViewport>();

            foreach (DxfEntity entity in space.Block)
            {
                if (entity is DxfViewport viewport && !viewport.IsErased && viewport.Number != 1)
                {
                    found.Add(viewport);
                }
            }

            return found;
        }

        /// <summary>The layers of the drawing names typed match, each pattern of a list split by commas with AutoCAD's wild cards, in ordinal order; a pattern matching none is said.</summary>
        private static List<string> LayersNamed(CadCommandContext c, string typed)
        {
            var found = new SortedSet<string>(StringComparer.Ordinal);

            foreach (string pattern in typed.Split(','))
            {
                string trimmed = pattern.Trim();

                if (trimmed.Length == 0)
                {
                    continue;
                }

                bool any = false;

                foreach (string name in LayerNames(c))
                {
                    if (CadWildcard.IsMatch(name, trimmed, true))
                    {
                        found.Add(name);
                        any = true;
                    }
                }

                if (!any)
                {
                    c.Write(CadTexts.Format("cmd.viewport-layers.no-matching-layer-names-found-for", trimmed));
                }
            }

            return new List<string>(found);
        }

        /// <summary>The layers of the objects selected, in ordinal order.</summary>
        private static List<string> LayersOfObjects(CadCommandContext c, IReadOnlyList<string> handles)
        {
            var found = new SortedSet<string>(StringComparer.Ordinal);

            foreach (string handle in handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity != null && c.Database.LayerTable.Has(entity.Layer))
                {
                    found.Add(c.Database.LayerTable[entity.Layer].Name);
                }
            }

            return new List<string>(found);
        }

        /// <summary>Writes a refusal on the command line.</summary>
        private static void Said(CadCommandContext c, CadEditResult result)
        {
            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
        }
    }
}
