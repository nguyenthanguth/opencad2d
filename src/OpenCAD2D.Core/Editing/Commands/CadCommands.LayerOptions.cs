using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The options of -LAYER AutoCAD 2021's console asks as a routine's <c>command "layer" "m" ...</c> types them: Make names
    /// a new layer and makes it current, Color and Ltype each ask their value and then the layers it goes to, and Set takes a
    /// name or an object picked.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>Whether -LAYER asks the option here, in this file, and not in the loop of <c>LayerTyped</c>.</summary>
        private static bool LayerOptionAsked(string option) =>
            option == "Make"
            || option == "Set"
            || option == "Rename"
            || option == "Color"
            || option == "Ltype"
            || option == "LWeight"
            || option == "?"
            || option == "MATerial"
            || option == "rEconcile"
            || option == "Xref";

        /// <summary>
        /// Asks one of the options <see cref="LayerOptionAsked"/> names; MATerial, rEconcile and Xref, which AutoCAD 2021 lists
        /// and the presenter does not do, write that they are not there (the Layer manager reconciles the layers).
        /// </summary>
        private static IEnumerable<CadPrompt> LayerOption(CadCommandContext c, string option)
        {
            IEnumerable<CadPrompt> asked;

            switch (option)
            {
                case "?":
                    asked = LayerList(c);
                    break;
                case "Make":
                    asked = LayerMake(c);
                    break;
                case "Set":
                    asked = LayerSet(c);
                    break;
                case "Rename":
                    asked = LayerRename(c);
                    break;
                case "Color":
                    asked = LayerColor(c);
                    break;
                case "Ltype":
                    asked = LayerLinetype(c);
                    break;
                case "LWeight":
                    asked = LayerLineWeight(c);
                    break;
                default:
                    c.Write("-LAYER " + option + " is not available here: the Layer manager does it.");
                    yield break;
            }

            foreach (CadPrompt prompt in asked)
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// Compares layer names in a culture-independent order matching AutoCAD 2021's <c>-LAYER ?</c> listing
        /// (<c>A B, a!, A#B, A-B, A.B, A_B, A0, AB</c>): non-alphanumeric characters by ASCII code, then digits, then
        /// letters (case-insensitive via <see cref="char.ToUpperInvariant"/>), shorter prefix first, and
        /// <see cref="string.CompareOrdinal(string, string)"/> as the final tie-break.
        /// </summary>
        private static int CompareListedNames(string a, string b) => CompareSymbolNames(a, b, ListedCharClass);

        /// <summary>
        /// Compares registered application names in a culture-independent order matching AutoCAD 2021's
        /// <c>-PURGE Regapps</c> listing (Windows en-US <c>SORT_STRINGSORT</c> character weights: apostrophe, hyphen,
        /// spaces and other ASCII punctuation in ASCII order, <c>+&lt;=&gt;</c>, digits, then letters, e.g.
        /// <c>A'B, A-B, A B, A.B, A_B, A+B, A0, AB</c>), shorter prefix first, and
        /// <see cref="string.CompareOrdinal(string, string)"/> as the final tie-break.
        /// </summary>
        private static int CompareRegAppNames(string a, string b) => CompareSymbolNames(a, b, RegAppCharRank);

        private static int CompareSymbolNames(string a, string b, Func<char, int> charRank)
        {
            int length = Math.Min(a.Length, b.Length);

            for (int i = 0; i < length; i++)
            {
                char ca = char.ToUpperInvariant(a[i]);
                char cb = char.ToUpperInvariant(b[i]);
                int byRank = charRank(ca).CompareTo(charRank(cb));

                if (byRank != 0)
                {
                    return byRank;
                }

                if (ca != cb)
                {
                    return ca.CompareTo(cb);
                }
            }

            return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b);
        }

        private static int ListedCharClass(char c) =>
            char.IsLetter(c) ? 2
            : char.IsDigit(c) ? 1
            : 0;

        private static int RegAppCharRank(char c)
        {
            if (char.IsLetter(c))
            {
                return 7;
            }

            if (char.IsDigit(c))
            {
                return 6;
            }

            if (c == '\'')
            {
                return 1;
            }

            if (c == '-')
            {
                return 2;
            }

            if (c == '+' || c == '<' || c == '=' || c == '>')
            {
                return 4;
            }

            if (c < ' ')
            {
                return 0;
            }

            return c <= '~' ? 3 : 5;
        }

        /// <summary>
        /// Asks "Enter layer name(s) to list &lt;*&gt;:" and returns the matching layer names in AutoCAD 2021's listed
        /// order (<see cref="CompareListedNames"/>); leaves <paramref name="matched"/> null when cancelled.
        /// </summary>
        private static IEnumerable<CadPrompt> AskLayerList(CadCommandContext c, Ref<List<string>> matched)
        {
            yield return CadPrompt.ForString("Enter layer name(s) to list", "*");

            if (c.Input.Kind != CadInputKind.Text && !c.Input.IsNone)
            {
                yield break;
            }

            string pattern =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*";
            List<string> names = LayerNameList(c.Database, pattern, true);
            names.Sort(CompareListedNames);
            matched.Value = names;
        }

        /// <summary>
        /// -LAYER ?: "Enter layer name(s) to list &lt;*&gt;:", then AutoCAD 2021's five-column layer table (Layer name, State,
        /// Color, Linetype, Lineweight) in alphabetical order and "Current layer: \"...\"", or "No matching layer names found.".
        /// </summary>
        private static IEnumerable<CadPrompt> LayerList(CadCommandContext c)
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
                c.Write("No matching layer names found.");
                yield break;
            }

            c.Write("    Layer name        State          Color         Linetype     Lineweight");
            c.Write("------------------ ----------- ------------------ ------------ ------------");

            foreach (string name in matched.Value)
            {
                c.Write(FormatLayerRow(c.Database.LayerTable[name]));
            }

            c.Write(string.Empty);
            c.Write("Current layer: \"" + c.Database.Clayer + "\"");
        }

        private static string FormatLayerRow(DxfLayerTableRecord layer)
        {
            string nameCol = ("\"" + layer.Name + "\"").PadRight(18);
            string baseState = (
                layer.IsFrozen ? "Frozen"
                : layer.IsOff ? "off"
                : "on"
            ).PadRight(7);
            string lockFlag = layer.IsLocked ? "-L" : "  ";
            string plotFlag =
                layer.IsPlottable && !string.Equals(layer.Name, "Defpoints", StringComparison.OrdinalIgnoreCase)
                    ? "-P"
                    : "  ";
            string stateCol = baseState + lockFlag + plotFlag;
            int pad =
                layer.Color.IsByColor ? 0
                : layer.Color.ColorIndex < 10 ? 2
                : layer.Color.ColorIndex < 100 ? 1
                : 0;
            string colorCol = (new string(' ', pad) + IndexWords(layer.Color)).PadRight(18);
            string linetypeCol = ("\"" + (layer.LinetypeName ?? "Continuous") + "\"").PadRight(12);
            string weightCol =
                layer.LineWeight == DxfLineWeight.ByLineWeightDefault || (int)layer.LineWeight < 0
                    ? "  Default"
                    : " " + ((int)layer.LineWeight / 100.0).ToString("0.000", CultureInfo.InvariantCulture) + " mm.";
            return nameCol + " " + stateCol + " " + colorCol + " " + linetypeCol + " " + weightCol;
        }

        /// <summary>
        /// -LAYER Rename: "Enter old layer name:", then "Enter new layer name:"; as AutoCAD 2021 does, a name that is not valid is
        /// "Invalid layer name." and a layer the drawing lacks <c>Cannot find layer "nosuch".</c>, each asking the same prompt again.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerRename(CadCommandContext c)
        {
            string old;

            while (true)
            {
                yield return CadPrompt.ForString("Enter old layer name");

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                old = c.Input.Text.Trim();

                if (c.Database.LayerTable.Has(old))
                {
                    break;
                }

                c.Write(CadLayerEditor.IsLayerName(old) ? "Cannot find layer \"" + old + "\"." : "Invalid layer name.");
            }

            while (true)
            {
                yield return CadPrompt.ForString("Enter new layer name");

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                c.OpenUndoStep();
                CadEditResult result = CadLayerEditor.Rename(c.Document, old, c.Input.Text);

                if (result.Succeeded)
                {
                    yield break;
                }

                c.Write(result.Message);

                if (result.Message != "Invalid layer name.")
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// -LAYER LWeight: "Enter lineweight (0.0mm - 2.11mm):", then "Enter name list of layers(s) for lineweight 0.30mm
        /// &lt;current&gt;:", with the "(s)" as AutoCAD 2021 spells it; a width AutoCAD has none of is refused and asked again.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerLineWeight(CadCommandContext c)
        {
            DxfLineWeight weight = DxfLineWeight.ByLineWeightDefault;

            while (true)
            {
                yield return CadPrompt.ForString("Enter lineweight (0.0mm - 2.11mm)");

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                if (
                    CadPropertyEditor.ParseLineWeight(c.Input.Text.Trim(), out weight) == null
                    && weight != DxfLineWeight.ByLayer
                    && weight != DxfLineWeight.ByBlock
                )
                {
                    break;
                }

                c.Write("Invalid lineweight.");
            }

            string words =
                weight == DxfLineWeight.ByLineWeightDefault
                    ? "Default"
                    : ((int)weight / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + "mm";
            yield return CadPrompt.ForString("Enter name list of layers(s) for lineweight " + words, c.Database.Clayer);
            string names =
                c.Input.Kind == CadInputKind.Text ? c.Input.Text
                : c.Input.IsNone ? EscapedLayerName(c.Database.Clayer)
                : null;

            if (names != null)
            {
                DxfLineWeight given = weight;
                LayersEach(c, names, name => CadLayerEditor.SetLineWeight(c.Document, name, given));
            }
        }

        /// <summary>
        /// -LAYER Make: "Enter name for new layer (becomes the current layer) &lt;0&gt;:", the layer made where the drawing has
        /// none and made current; Enter keeps the current layer. A name that is not valid is "Invalid layer name." and the prompt
        /// again, as AutoCAD 2021 asks it.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerMake(CadCommandContext c)
        {
            string current = c.Database.Clayer;
            string name;

            while (true)
            {
                yield return CadPrompt.ForString("Enter name for new layer (becomes the current layer)", current);

                if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Trim().Length == 0)
                {
                    yield break;
                }

                name = c.Input.Text.Trim();

                if (c.Database.LayerTable.Has(name) || CadLayerEditor.IsLayerName(name))
                {
                    break;
                }

                c.Write("Invalid layer name.");
            }

            c.OpenUndoStep();

            if (!c.Database.LayerTable.Has(name))
            {
                CadEditResult added = CadLayerEditor.Add(c.Document, name);

                if (!added.Succeeded)
                {
                    c.Write(added.Message);
                    yield break;
                }
            }

            if (!string.Equals(name, current, StringComparison.OrdinalIgnoreCase))
            {
                CadEditResult made = CadLayerEditor.SetCurrent(c.Document, name);

                if (!made.Succeeded)
                {
                    c.Write(made.Message);
                }
            }
        }

        /// <summary>
        /// -LAYER Set: "Enter layer name to make current or &lt;select object&gt;:", a layer the drawing lacks said and asked again,
        /// Enter asking for an object whose layer becomes current.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerSet(CadCommandContext c)
        {
            string layer = null;

            while (layer == null)
            {
                yield return CadPrompt.ForString("Enter layer name to make current or <select object>");

                if (c.Input.Kind == CadInputKind.Text)
                {
                    string name = c.Input.Text.Trim();

                    if (!c.Database.LayerTable.Has(name))
                    {
                        // Set takes one name, not a list: a name that holds a character no layer name may hold is not valid.
                        c.Write(
                            CadLayerEditor.IsLayerName(name)
                                ? "Cannot find layer \"" + name + "\"."
                                : "Invalid layer name."
                        );
                        continue;
                    }

                    layer = name;
                }
                else if (c.Input.IsNone)
                {
                    yield return CadPrompt.ForEntity("Select object");

                    if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                    {
                        yield break;
                    }

                    DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                    if (picked == null)
                    {
                        yield break;
                    }

                    layer = picked.Layer;
                }
                else
                {
                    yield break;
                }
            }

            c.OpenUndoStep();
            CadEditResult result = c.Database.LayerTable[layer].IsDependent
                ? CadEditResult.Refuse("Invalid layer name.")
                : CadLayerEditor.SetCurrent(c.Document, layer);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
        }

        /// <summary>
        /// -LAYER Color: "New color [Truecolor/COlorbook]:" for a colour number 1 to 255 or a standard name, then "Enter name list
        /// of layer(s) for color 3 (green) &lt;current&gt;:"; the colours 1 to 7 are named there, as AutoCAD 2021 names them.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerColor(CadCommandContext c)
        {
            DxfColor colour = null;
            string words = null;

            while (colour == null)
            {
                yield return CadPrompt
                    .ForKeywordOrText("New color", new[] { "Truecolor", "COlorbook" }, null)
                    .WithSpaceBeforeColon();

                if (c.Input.IsNone)
                {
                    yield break;
                }

                string typed;

                if (c.Input.Is("COlorbook"))
                {
                    c.Write("Color books are not available here.");
                    yield break;
                }

                if (c.Input.Is("Truecolor"))
                {
                    yield return CadPrompt.ForString("Red,Green,Blue");
                    typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : null;

                    if (typed == null)
                    {
                        yield break;
                    }

                    if (CadPropertyEditor.ParseColor(typed, out DxfColor rgb) != null || !rgb.IsByColor)
                    {
                        c.Write("Invalid color number.");
                        continue;
                    }

                    colour = rgb;
                    words = CadPropertyEditor.ColorName(rgb);
                    continue;
                }

                typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : null;

                if (typed == null)
                {
                    yield break;
                }

                if (int.TryParse(typed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index))
                {
                    if (index < 1 || index > 255)
                    {
                        c.Write("Invalid color number.");
                        continue;
                    }

                    colour = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)index);
                    words = typed;
                    continue;
                }

                if (
                    CadPropertyEditor.ParseColor(typed, out DxfColor named) != null
                    || !named.IsByAci
                    || named.ColorIndex > 7
                )
                {
                    c.Write("A color number or standard color name is required.");
                    continue;
                }

                colour = named;
                words = named.ColorIndex.ToString(CultureInfo.InvariantCulture);
            }

            if (colour.IsByAci && colour.ColorIndex >= 1 && colour.ColorIndex <= 7)
            {
                words += " (" + CadPropertyEditor.ColorName(colour).ToLowerInvariant() + ")";
            }

            string asked = "Enter name list of layer(s) for color " + words;
            yield return CadPrompt.ForString(asked, c.Database.Clayer);
            string names =
                c.Input.Kind == CadInputKind.Text ? c.Input.Text
                : c.Input.IsNone ? EscapedLayerName(c.Database.Clayer)
                : null;

            if (names != null)
            {
                DxfColor given = colour;
                LayersEach(c, names, name => CadLayerEditor.SetColor(c.Document, name, given));
            }
        }

        /// <summary>
        /// -LAYER Ltype: "Enter loaded linetype name or [?] &lt;Continuous&gt;:", a linetype the drawing lacks loaded from the
        /// presenter's own set, then "Enter name list of layer(s) for linetype "HIDDEN" &lt;current&gt;:". One no set has is
        /// "Linetype "x" not found.  Use LINETYPE command to load it." and the question is over.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerLinetype(CadCommandContext c)
        {
            yield return CadPrompt.ForString("Enter loaded linetype name or [?]", "Continuous");
            string typed =
                c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"')
                : c.Input.IsNone ? "Continuous"
                : null;

            if (typed == null || typed.Length == 0)
            {
                yield break;
            }

            c.OpenUndoStep();
            string linetype = FindOrLoadLinetype(c, typed, true);

            if (linetype == null)
            {
                yield break;
            }

            yield return CadPrompt.ForString(
                "Enter name list of layer(s) for linetype \"" + linetype.ToUpperInvariant() + "\"",
                c.Database.Clayer
            );
            string names =
                c.Input.Kind == CadInputKind.Text ? c.Input.Text
                : c.Input.IsNone ? EscapedLayerName(c.Database.Clayer)
                : null;

            if (names != null)
            {
                string given = linetype;
                LayersEach(c, names, name => CadLayerEditor.SetLinetype(c.Document, name, given));
            }
        }

        /// <summary>
        /// Resolves <paramref name="typed"/> in the drawing's linetype table or, when absent there, loads the matching
        /// definition from <see cref="CadLinetypeFile.BuiltIn"/>; returns <see langword="null"/> when neither has it or
        /// loading fails (writing AutoCAD's not-found line only when <paramref name="reportMissing"/> is true).
        /// </summary>
        private static string FindOrLoadLinetype(CadCommandContext c, string typed, bool reportMissing)
        {
            string linetype = c
                .Database.LinetypeTable.Select(l => l.Name)
                .FirstOrDefault(n => string.Equals(n, typed, StringComparison.OrdinalIgnoreCase));

            if (linetype != null)
            {
                return linetype;
            }

            CadLinetypeDefinition found = CadLinetypeFile.BuiltIn.FirstOrDefault(l =>
                string.Equals(l.Name, typed, StringComparison.OrdinalIgnoreCase)
            );

            if (found == null)
            {
                if (reportMissing)
                {
                    c.Write("Linetype \"" + typed + "\" not found.  Use LINETYPE command to load it.");
                }

                return null;
            }

            CadLinetypeLoad load = CadLinetypes.Load(
                c.Document,
                new[] { found },
                CadLinetypeFile.BuiltInName,
                c.Command.Name
            );

            if (load.Refused.Count > 0 || !load.Result.Succeeded)
            {
                Say(c, load);
                return null;
            }

            return found.Name;
        }

        /// <summary>
        /// Gives each layer a list of names stands for (<see cref="LayerNameList"/>: patterns parted by commas, a back quote
        /// making the character after it itself) what <paramref name="change"/> does, as one undo step; where none of the names
        /// matches a layer AutoCAD says "No matching layer names found.".
        /// </summary>
        private static void LayersEach(CadCommandContext c, string names, Func<string, CadEditResult> change)
        {
            c.OpenUndoStep();
            List<string> layers = LayerNameList(c.Database, names, true);

            foreach (string name in layers)
            {
                CadEditResult result = change(name);

                if (!result.Succeeded)
                {
                    c.Write(result.Message);
                }
            }

            if (layers.Count == 0)
            {
                c.Write("No matching layer names found.");
            }
        }
    }
}
