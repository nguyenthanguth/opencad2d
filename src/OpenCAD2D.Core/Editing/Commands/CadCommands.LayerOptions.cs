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
        /// Compares layer and linetype names in a culture-independent order matching AutoCAD 2021's <c>-LAYER ?</c> and
        /// <c>VPLAYER Ltype ?</c> listings (<c>A B, a!, A#B, A-B, A.B, A_B, A0, AB</c>): character by character after
        /// <see cref="char.ToUpperInvariant"/>, non-alphanumeric characters before digits before letters, by ordinal code
        /// within each class, shorter prefix first, and <see cref="string.CompareOrdinal(string, string)"/> as the final
        /// tie-break.
        /// </summary>
        private static int CompareListedNames(string a, string b)
        {
            int length = Math.Min(a.Length, b.Length);

            for (int i = 0; i < length; i++)
            {
                char ca = char.ToUpperInvariant(a[i]);
                char cb = char.ToUpperInvariant(b[i]);
                int byClass = ListedCharClass(ca).CompareTo(ListedCharClass(cb));

                if (byClass != 0)
                {
                    return byClass;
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

        /// <summary>
        /// Compares registered application names in a deterministic, culture-independent order matching AutoCAD 2021's
        /// <c>-PURGE Regapps</c> listing (Windows en-US <c>SORT_STRINGSORT</c> primary and diacritic weights): pass 1
        /// compares primary weights (<c>' &lt; - &lt; space/ASCII punctuation &lt; +&lt;=&gt; &lt; non-ASCII symbols &lt;
        /// digits &lt; Latin letters A..Z with diacritics folded and Æ/Œ/ß/Þ/Ĳ expanded &lt; non-Latin letters such as
        /// Greek Ω, Cyrillic and CJK</c>), pass 2 breaks primary ties by fixed Latin diacritic order left to right (e.g.
        /// <c>ETUDE &lt; ÉTUDE &lt; ETUDF</c>, <c>EA &lt; EÁ &lt; ÉA &lt; ÉÁ</c>, <c>D &lt; Ď &lt; Đ &lt; Ð</c>), and the
        /// final tie-break compares length then <see cref="string.CompareOrdinal(string, string)"/>.
        /// </summary>
        private static int CompareRegAppNames(string a, string b)
        {
            // Pass 1: primary weights (rank, primary code), expanding Latin ligatures (Æ, Œ, ß, Þ, Ĳ) to two primary slots.
            int ia = 0;
            int ib = 0;
            ushort pendingA = 0;
            ushort pendingB = 0;

            while (true)
            {
                bool hasA = NextRegAppPrimary(a, ref ia, ref pendingA, out byte rankA, out ushort primA);
                bool hasB = NextRegAppPrimary(b, ref ib, ref pendingB, out byte rankB, out ushort primB);

                if (!hasA || !hasB)
                {
                    if (hasA != hasB)
                    {
                        return hasA ? 1 : -1;
                    }

                    break;
                }

                if (rankA != rankB)
                {
                    return rankA.CompareTo(rankB);
                }

                if (primA != primB)
                {
                    return primA.CompareTo(primB);
                }
            }

            // Pass 2: diacritic weights left to right across the matched primary slots.
            ia = 0;
            ib = 0;
            int skipA = 0;
            int skipB = 0;

            while (true)
            {
                bool hasA = NextRegAppDiacritic(a, ref ia, ref skipA, out byte diaA);
                bool hasB = NextRegAppDiacritic(b, ref ib, ref skipB, out byte diaB);

                if (!hasA || !hasB)
                {
                    break;
                }

                if (diaA != diaB)
                {
                    return diaA.CompareTo(diaB);
                }
            }

            return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b);
        }

        private static bool NextRegAppPrimary(
            string text,
            ref int index,
            ref ushort pending,
            out byte rank,
            out ushort primary
        )
        {
            if (pending != 0)
            {
                rank = 7;
                primary = pending;
                pending = 0;
                return true;
            }

            if (index >= text.Length)
            {
                rank = 0;
                primary = 0;
                return false;
            }

            RegAppCharWeight(text[index++], out rank, out primary, out pending, out _);
            return true;
        }

        private static bool NextRegAppDiacritic(string text, ref int index, ref int pendingZero, out byte diacritic)
        {
            if (pendingZero > 0)
            {
                pendingZero--;
                diacritic = 0;
                return true;
            }

            if (index >= text.Length)
            {
                diacritic = 0;
                return false;
            }

            RegAppCharWeight(text[index++], out _, out _, out ushort second, out diacritic);

            if (second != 0)
            {
                pendingZero = 1;
            }

            return true;
        }

        /// <summary>
        /// Maps a character to its fixed primary rank (0..8), primary code (Latin letters scaled by 2 so Ŋ, ſ and Ŧ sit
        /// between N/O, S/T and T/U as measured in AutoCAD 2021), optional second primary code for Latin ligatures
        /// (Æ/Œ/ß/Þ/Ĳ), and fixed Latin diacritic weight. No culture or NLS lookups are used.
        /// </summary>
        private static void RegAppCharWeight(
            char raw,
            out byte rank,
            out ushort primary1,
            out ushort primary2,
            out byte diacritic
        )
        {
            primary2 = 0;
            diacritic = 0;
            char c = raw == 'ſ' ? raw : char.ToUpperInvariant(raw);

            if (c >= 'A' && c <= 'Z')
            {
                rank = 7;
                primary1 = (ushort)(c * 2);
                return;
            }

            if (c >= '0' && c <= '9')
            {
                rank = 6;
                primary1 = c;
                return;
            }

            if (c <= '~')
            {
                primary1 = c;
                rank =
                    c == '\'' ? (byte)1
                    : c == '-' ? (byte)2
                    : c == '+' || c == '<' || c == '=' || c == '>' ? (byte)4
                    : c < ' ' ? (byte)0
                    : (byte)3;
                return;
            }

            if (TryLatinRegAppWeight(c, out primary1, out primary2, out diacritic))
            {
                rank = 7;
                return;
            }

            if (char.IsLetter(c))
            {
                rank = 8;
                primary1 = c;
                return;
            }

            rank = char.IsDigit(c) ? (byte)6 : (byte)5;
            primary1 = c;
        }

        /// <summary>
        /// Fixed Latin diacritic orders measured in AutoCAD 2021 (<c>-PURGE R * N</c>, Windows en-US
        /// <c>SORT_STRINGSORT</c>): entry 0 of each string is the ASCII base letter (diacritic weight 0), followed by its
        /// non-ASCII variants in ascending diacritic order (1, 2, ...). Covers only the letters listed below (the accented
        /// letters of Latin-1 Supplement and Latin Extended-A, Vietnamese Ơ/Ư and U+1EA0..U+1EF9) without any culture
        /// lookup; other letters such as Ș and Ț are not folded (Æ, Œ, ß and Þ expand elsewhere).
        /// </summary>
        private static readonly Dictionary<char, ushort> RegAppLatinTable = BuildRegAppLatinTable();

        private static Dictionary<char, ushort> BuildRegAppLatinTable()
        {
            string[] groups =
            {
                "AÁÀÂÄĂĀÃÅĄẤẦẮẰẪẴẢẨẲẠẬẶ",
                "CĆĊĈČÇ",
                "DĎĐÐ",
                "EÉÈĖÊËĚĔĒẼĘẾỀỄẺỂẸỆ",
                "GĠĜĞĢ",
                "HĤĦ",
                "IÍÌıİÎÏĬĪĨĮỈỊ",
                "JĴ",
                "KĸĶ",
                "LĹĽĻŁ",
                "NŃŇÑŅ",
                "OÓÒÔÖŎŌÕŐỐỒØỖỎƠỔỌỚỜỠỘỞỢ",
                "RŔŘŖ",
                "SŚŜŠŞ",
                "TŤŢ",
                "UÚÙÛÜŬŪŨŮŲŰỦƯỤỨỪỮỬỰ",
                "WŴ",
                "YÝỲŶŸỸỶỴ",
                "ZŹŻŽ",
            };
            var table = new Dictionary<char, ushort>(160);

            foreach (string group in groups)
            {
                int primary = group[0] * 2;

                for (int i = 1; i < group.Length; i++)
                {
                    table[group[i]] = (ushort)((primary << 8) | i);
                }
            }

            // Distinct primary Latin letters sitting between two ASCII letters in AutoCAD 2021.
            table['Ŋ'] = (ushort)(('N' * 2 + 1) << 8);
            table['ſ'] = (ushort)(('S' * 2 + 1) << 8);
            table['Ŧ'] = (ushort)(('T' * 2 + 1) << 8);
            return table;
        }

        private static bool TryLatinRegAppWeight(char c, out ushort primary1, out ushort primary2, out byte diacritic)
        {
            primary2 = 0;
            diacritic = 0;

            switch (c)
            {
                case 'Æ':
                    primary1 = 'A' * 2;
                    primary2 = 'E' * 2;
                    return true;
                case 'Œ':
                    primary1 = 'O' * 2;
                    primary2 = 'E' * 2;
                    return true;
                case 'ß':
                    primary1 = 'S' * 2;
                    primary2 = 'S' * 2;
                    return true;
                case 'Þ':
                    primary1 = 'T' * 2;
                    primary2 = 'H' * 2;
                    return true;
                case 'Ĳ':
                    primary1 = 'I' * 2;
                    primary2 = 'J' * 2;
                    return true;
            }

            if (RegAppLatinTable.TryGetValue(c, out ushort packed))
            {
                primary1 = (ushort)(packed >> 8);
                diacritic = (byte)(packed & 0xFF);
                return true;
            }

            primary1 = 0;
            return false;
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
