using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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
                case "MATerial":
                    asked = LayerMaterial(c);
                    break;
                case "rEconcile":
                    asked = LayerReconcile(c);
                    break;
                default:
                    c.Write(CadTexts.Format("cmd.layer-options.layer-is-not-available-here-the", option));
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
        /// <c>-PURGE Regapps</c> listing (Windows en-US <c>SORT_STRINGSORT</c> primary and diacritic weights): inputs
        /// are canonically composed (<see cref="NormalizationForm.FormC"/>) so decomposed Latin and Greek accents (such as
        /// <c>E</c> + U+0301 or <c>Α</c> + U+0301) match their precomposed forms, pass 1 compares primary weights (<c>' &lt; - &lt;
        /// space/ASCII punctuation &lt; +&lt;=&gt; &lt; non-ASCII symbols &lt; digits and fullwidth digits &lt; Latin
        /// letters A..Z with diacritics, Romanian Ș/Ț and fullwidth Latin folded and Æ/Œ/ß/Þ/Ĳ expanded &lt; non-Latin
        /// letters such as Greek Α..Ω with tonos/dialytika folded, Cyrillic and CJK</c>, skipping uncomposed combining
        /// marks), pass 2 breaks primary ties by fixed Latin diacritic and combining-mark order left to right (e.g.
        /// <c>ETUDE &lt; ÉTUDE &lt; ETUDF</c>, <c>EA &lt; EÁ &lt; ÉA &lt; ÉÁ</c>, <c>D &lt; Ď &lt; Đ &lt; Ð</c>,
        /// <c>S &lt; Ş &lt; Ș</c>, <c>ΑA &lt; ΆA &lt; ΑB &lt; ΈA</c>, <c>Ι &lt; Ί &lt; Ϊ &lt; ΐ</c>), and
        /// the final tie-break compares original length then <see cref="string.CompareOrdinal(string, string)"/>.
        /// </summary>
        internal static int CompareRegAppNames(string a, string b)
        {
            string na = NormalizeRegApp(a);
            string nb = NormalizeRegApp(b);

            // Pass 1: primary weights (rank, primary code), expanding Latin ligatures (Æ, Œ, ß, Þ, Ĳ) to two primary slots.
            int ia = 0;
            int ib = 0;
            ushort pendingA = 0;
            ushort pendingB = 0;

            while (true)
            {
                bool hasA = NextRegAppPrimary(na, ref ia, ref pendingA, out byte rankA, out ushort primA);
                bool hasB = NextRegAppPrimary(nb, ref ib, ref pendingB, out byte rankB, out ushort primB);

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

            // Pass 2: diacritic and combining-mark weights left to right across the matched primary slots.
            ia = 0;
            ib = 0;
            int skipA = 0;
            int skipB = 0;

            while (true)
            {
                bool hasA = NextRegAppDiacritic(na, ref ia, ref skipA, out byte diaA, out int mStartA, out int mEndA);
                bool hasB = NextRegAppDiacritic(nb, ref ib, ref skipB, out byte diaB, out int mStartB, out int mEndB);

                if (!hasA || !hasB)
                {
                    break;
                }

                int byDia = CompareRegAppSlotDiacritics(na, diaA, mStartA, mEndA, nb, diaB, mStartB, mEndB);

                if (byDia != 0)
                {
                    return byDia;
                }
            }

            return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b);
        }

        private static string NormalizeRegApp(string text)
        {
            string composed = text;

            try
            {
                if (!text.IsNormalized(NormalizationForm.FormC))
                {
                    composed = text.Normalize(NormalizationForm.FormC);
                }
            }
            catch (ArgumentException)
            {
                return text;
            }

            // Characters composed into Latin Extended Additional (such as X + U+0307 -> Ẋ or X + U+0308 -> Ẍ) or Greek
            // tonos/dialytika/polytonic forms (such as Ά -> Α + U+0301, ΐ -> ι + U+0308 + U+0301) are not in
            // RegAppLatinTable; decompose those back to their base letter + combining marks so they fold to their base
            // letter with the measured combining-mark weights while other non-Latin scripts stay untouched.
            StringBuilder expanded = null;

            for (int i = 0; i < composed.Length; i++)
            {
                char raw = composed[i];

                if (raw > '~' && !IsRegAppCombiningMark(raw) && !char.IsSurrogate(raw))
                {
                    char upper = raw == 'ſ' ? raw : char.ToUpperInvariant(raw);

                    if (
                        !(upper >= '\uFF10' && upper <= '\uFF19')
                        && !(upper >= '\uFF21' && upper <= '\uFF3A')
                        && !TryLatinRegAppWeight(upper, out _, out _, out _)
                    )
                    {
                        string decomposed = raw.ToString().Normalize(NormalizationForm.FormD);

                        if (decomposed.Length > 1)
                        {
                            char baseUpper = char.ToUpperInvariant(decomposed[0]);

                            if (
                                (baseUpper >= 'A' && baseUpper <= 'Z')
                                || TryLatinRegAppWeight(baseUpper, out _, out _, out _)
                                || (baseUpper >= '\u0391' && baseUpper <= '\u03A9')
                            )
                            {
                                if (expanded == null)
                                {
                                    expanded = new StringBuilder(composed.Length + 4);
                                    expanded.Append(composed, 0, i);
                                }

                                expanded.Append(decomposed);
                                continue;
                            }
                        }
                    }
                }

                expanded?.Append(raw);
            }

            return expanded != null ? expanded.ToString() : composed;
        }

        private static bool IsRegAppCombiningMark(char c) => c >= '\u0300' && c <= '\u036F';

        // Measured in AutoCAD 2021 (-PURGE R * N on X + combining mark, Windows en-US SORT_STRINGSORT).
        private const string RegAppCombiningMarks =
            "\u0301\u0300\u0307\u0302\u0308\u030C\u0306\u0304\u0303\u030A\u0328\u0327\u030B\u0309\u031B\u0323\u0326";

        private static ushort RegAppCombiningWeight(char c)
        {
            int known = RegAppCombiningMarks.IndexOf(c);
            return known >= 0 ? (ushort)(known + 1) : (ushort)(RegAppCombiningMarks.Length + 1 + c);
        }

        private static int CompareRegAppSlotDiacritics(
            string a,
            byte diaA,
            int startA,
            int endA,
            string b,
            byte diaB,
            int startB,
            int endB
        )
        {
            ushort firstA = diaA != 0 ? diaA : (startA < endA ? RegAppCombiningWeight(a[startA++]) : (ushort)0);
            ushort firstB = diaB != 0 ? diaB : (startB < endB ? RegAppCombiningWeight(b[startB++]) : (ushort)0);

            if (firstA != firstB)
            {
                return firstA.CompareTo(firstB);
            }

            while (startA < endA || startB < endB)
            {
                if (startA >= endA || startB >= endB)
                {
                    return startA < endA ? 1 : -1;
                }

                ushort wa = RegAppCombiningWeight(a[startA++]);
                ushort wb = RegAppCombiningWeight(b[startB++]);

                if (wa != wb)
                {
                    return wa.CompareTo(wb);
                }
            }

            return 0;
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

            while (index < text.Length && IsRegAppCombiningMark(text[index]))
            {
                index++;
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

        private static bool NextRegAppDiacritic(
            string text,
            ref int index,
            ref int pendingZero,
            out byte diacritic,
            out int markStart,
            out int markEnd
        )
        {
            if (pendingZero > 0)
            {
                pendingZero--;
                diacritic = 0;
                markStart = 0;
                markEnd = 0;
                return true;
            }

            while (index < text.Length && IsRegAppCombiningMark(text[index]))
            {
                index++;
            }

            if (index >= text.Length)
            {
                diacritic = 0;
                markStart = 0;
                markEnd = 0;
                return false;
            }

            RegAppCharWeight(text[index++], out _, out _, out ushort second, out diacritic);
            markStart = index;

            while (index < text.Length && IsRegAppCombiningMark(text[index]))
            {
                index++;
            }

            markEnd = index;

            if (second != 0)
            {
                pendingZero = 1;
            }

            return true;
        }

        /// <summary>
        /// Maps a character to its fixed primary rank (0..8), primary code (Latin letters scaled by 2 so Ŋ, ſ and Ŧ sit
        /// between N/O, S/T and T/U as measured in AutoCAD 2021), optional second primary code for Latin ligatures
        /// (Æ/Œ/ß/Þ/Ĳ), and fixed Latin diacritic weight. Fullwidth ASCII digits (U+FF10..U+FF19) and Latin letters
        /// (U+FF21..U+FF3A, U+FF41..U+FF5A) fold to their ASCII forms. No culture or NLS lookups are used.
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
            char c =
                raw == 'ſ' ? raw
                : raw == '\u03C2' ? '\u03A3'
                : char.ToUpperInvariant(raw);

            if (c >= '\uFF21' && c <= '\uFF3A')
            {
                c = (char)(c - 0xFEE0);
            }
            else if (c >= '\uFF10' && c <= '\uFF19')
            {
                c = (char)(c - 0xFEE0);
            }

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
        /// non-ASCII variants in ascending diacritic order (1, 2, ...). Covers Latin-1 Supplement, Latin Extended-A,
        /// Romanian Ș/Ț, and Vietnamese Ơ/Ư and U+1EA0..U+1EF9 without any culture lookup (Æ, Œ, ß, Þ and Ĳ expand
        /// elsewhere; decomposed accents are canonically composed and remaining combining marks carry their own weights).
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
                "SŚŜŠŞȘ",
                "TŤŢȚ",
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
            yield return CadPrompt.ForString(CadTexts.Get("cmd.layer-options.enter-layer-name-s-to-list"), "*");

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
                c.Write(CadTexts.Get("cmd.layer-options.no-matching-layer-names-found"));
                yield break;
            }

            c.Write(
                CadTexts.Format("cmd.layer-options.layer-name-state-color-linetype-lineweight", new string(' ', 4))
            );
            c.Write("------------------ ----------- ------------------ ------------ ------------");

            bool inches = LineweightsInInches(c.Session);

            foreach (string name in matched.Value)
            {
                c.Write(FormatLayerRow(c.Database.LayerTable[name], inches));
            }

            c.Write(string.Empty);
            c.Write(CadTexts.Format("cmd.layer-options.current-layer", c.Database.Clayer));
        }

        private static string FormatLayerRow(DxfLayerTableRecord layer, bool inches)
        {
            string nameCol = ("\"" + layer.Name + "\"").PadRight(18);
            string baseState = CadTexts.Pad(
                layer.IsFrozen ? CadTexts.Get("cmd.layer-options.state-frozen")
                    : layer.IsOff ? CadTexts.Get("cmd.layer-options.state-off")
                    : CadTexts.Get("cmd.layer-options.state-on"),
                7
            );
            string lockFlag = layer.IsLocked ? "-L" : "  ";
            string plotFlag =
                layer.IsPlottable && !string.Equals(layer.Name, "Defpoints", StringComparison.OrdinalIgnoreCase)
                    ? "-P"
                    : "  ";
            int pad =
                layer.Color.IsByColor ? 0
                : layer.Color.ColorIndex < 10 ? 2
                : layer.Color.ColorIndex < 100 ? 1
                : 0;
            string colorCol = CadTexts.Pad(CadTexts.Join(new string(' ', pad), IndexWords(layer.Color)), 18);
            string linetypeCol = ("\"" + (layer.LinetypeName ?? "Continuous") + "\"").PadRight(12);
            string weightCol = LineweightLayerRow(layer.LineWeight, inches);
            string stateCol = CadTexts.Join(nameCol + " ", baseState, lockFlag + plotFlag + " ");
            return CadTexts.Join(stateCol, colorCol, " " + linetypeCol + " " + weightCol);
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
                yield return CadPrompt.ForString(CadTexts.Get("cmd.layer-options.enter-old-layer-name"));

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                old = c.Input.Text.Trim();

                if (c.Database.LayerTable.Has(old))
                {
                    break;
                }

                c.Write(
                    CadLayerEditor.IsLayerName(old)
                        ? CadTexts.Format("cmd.common.layer-not-found", old)
                        : CadTexts.Get("cmd.common.invalid-layer-name")
                );
            }

            while (true)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.layer-options.enter-new-layer-name"));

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
        /// &lt;current&gt;:", with the "(s)" as AutoCAD 2021 spells it; reuses <see cref="AskViewportLayerLineWeight"/>
        /// (which delegates to <see cref="ChangeWeight"/> for validation and nearest-valid rounding).
        /// </summary>
        private static IEnumerable<CadPrompt> LayerLineWeight(CadCommandContext c)
        {
            var chosen = new Ref<DxfLineWeight?>();

            foreach (CadPrompt prompt in AskViewportLayerLineWeight(c, chosen))
            {
                yield return prompt;
            }

            if (!chosen.Value.HasValue)
            {
                yield break;
            }

            DxfLineWeight weight = chosen.Value.Value;

            string words = LineweightLayerPromptLabel(weight, LineweightsInInches(c.Session));
            yield return CadPrompt.ForString(
                CadTexts.Format("cmd.layer-options.enter-name-list-of-layers-s", words),
                c.Database.Clayer
            );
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
                yield return CadPrompt.ForString(
                    CadTexts.Get("cmd.layer-options.enter-name-for-new-layer-becomes"),
                    current
                );

                if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Trim().Length == 0)
                {
                    yield break;
                }

                name = c.Input.Text.Trim();

                // A name with a | is typed at no prompt, the drawing's own neither (AutoCAD 2021), but for the current one.
                if (
                    (!IsOfReference(name) && (c.Database.LayerTable.Has(name) || CadLayerEditor.IsLayerName(name)))
                    || string.Equals(name, current, StringComparison.OrdinalIgnoreCase)
                )
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.common.invalid-layer-name"));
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
            bool typed = false;

            while (layer == null)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Prompt("cmd.layer-options.enter-layer-name-to-make-current", null, "<select object>")
                );

                if (c.Input.Kind == CadInputKind.Text)
                {
                    string name = c.Input.Text.Trim();

                    if (!c.Database.LayerTable.Has(name))
                    {
                        // Set takes one name, not a list: a name that holds a character no layer name may hold is not valid.
                        c.Write(
                            CadLayerEditor.IsLayerName(name)
                                ? CadTexts.Format("cmd.common.layer-not-found", name)
                                : CadTexts.Get("cmd.common.invalid-layer-name")
                        );
                        continue;
                    }

                    layer = name;
                    typed = true;
                }
                else if (c.Input.IsNone)
                {
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-object"));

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
            // A name with a | is not typed, the drawing's own neither; the layer of an object picked is taken (AutoCAD 2021).
            CadEditResult result =
                !c.Database.LayerTable.Has(layer)
                || c.Database.LayerTable[layer].IsDependent
                || (typed && IsOfReference(layer))
                    ? CadEditResult.Refuse(CadTexts.Get("cmd.common.invalid-layer-name"))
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
                    .ForKeywordOrText(
                        CadTexts.Get("cmd.layer-options.new-color"),
                        new[] { "Truecolor", "COlorbook" },
                        null
                    )
                    .WithSpaceBeforeColon();

                if (c.Input.IsNone)
                {
                    yield break;
                }

                string typed;

                if (c.Input.Is("COlorbook"))
                {
                    c.Write(CadTexts.Get("cmd.layer-options.color-books-are-not-available-here"));
                    yield break;
                }

                if (c.Input.Is("Truecolor"))
                {
                    var rgb = new Ref<DxfColor>();

                    foreach (CadPrompt prompt in AskTrueColor(c, rgb))
                    {
                        yield return prompt;
                    }

                    if (rgb.Value == null)
                    {
                        yield break;
                    }

                    colour = rgb.Value;
                    words = CadPropertyEditor.ColorName(rgb.Value);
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
                        c.Write(CadTexts.Get("cmd.layer-options.invalid-color-number"));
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
                    c.Write(CadTexts.Get("cmd.common.color-number-required"));
                    continue;
                }

                colour = named;
                words = named.ColorIndex.ToString(CultureInfo.InvariantCulture);
            }

            if (colour.IsByAci && colour.ColorIndex >= 1 && colour.ColorIndex <= 7)
            {
                words += " (" + CadPropertyEditor.ColorName(colour).ToLowerInvariant() + ")";
            }

            string asked = CadTexts.Format("cmd.layer-options.enter-name-list-of-layer-s", words);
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
        /// Prompts "Red,Green,Blue:" until three comma-separated 0..255 values are given, printing AutoCAD 2021's exact
        /// error message on invalid or empty input. Shared by -LAYER Color and CHPROP/CHANGE Color.
        /// </summary>
        private static IEnumerable<CadPrompt> AskTrueColor(CadCommandContext c, Ref<DxfColor> colour)
        {
            while (true)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.layer-options.red-green-blue"));

                if (c.Input.Kind == CadInputKind.Text)
                {
                    string typed = c.Input.Text.Trim();

                    if (CadPropertyEditor.ParseColor(typed, out DxfColor rgb) == null && rgb.IsByColor)
                    {
                        colour.Value = rgb;
                        yield break;
                    }
                }
                else if (!c.Input.IsNone)
                {
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.layer-options.invalid-color-type-three-comma-separated"));
            }
        }

        /// <summary>Lists the loaded linetypes matching a wildcard pattern, as AutoCAD 2021's -LAYER / VPLAYER Ltype ? does.</summary>
        private static IEnumerable<CadPrompt> ListLoadedLinetypes(CadCommandContext c)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.layer-options.enter-linetype-name-s-to-list"), "*");

            if (!c.Input.IsNone && c.Input.Kind != CadInputKind.Text)
            {
                yield break;
            }

            string pattern =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*";
            var listed = new List<DxfLinetypeTableRecord>();

            foreach (DxfLinetypeTableRecord record in c.Database.LinetypeTable)
            {
                if (
                    !string.Equals(record.Name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(record.Name, "ByBlock", StringComparison.OrdinalIgnoreCase)
                    && CadWildcard.IsMatch(record.Name, pattern, true)
                )
                {
                    listed.Add(record);
                }
            }

            listed.Sort((a, b) => CompareListedNames(a.Name, b.Name));
            c.Write(CadTexts.Get("cmd.layer-options.loaded-linetypes"));
            c.Write(string.Empty);
            c.Write(CadTexts.Format("cmd.layer-options.name-description", new string(' ', 6)));

            if (listed.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.layer-options.no-matching-linetype-names-found"));
                yield break;
            }

            c.Write("---------------- ------------------");

            foreach (DxfLinetypeTableRecord record in listed)
            {
                c.Write(("\"" + record.Name + "\"").PadRight(16) + " " + (record.AsciiDescription ?? string.Empty));
            }
        }

        /// <summary>
        /// -LAYER Ltype: "Enter loaded linetype name or [?] &lt;Continuous&gt;:", a linetype the drawing lacks loaded from the
        /// presenter's own set, then "Enter name list of layer(s) for linetype "HIDDEN" &lt;current&gt;:". One no set has is
        /// "Linetype "x" not found.  Use LINETYPE command to load it." and the question is over.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerLinetype(CadCommandContext c)
        {
            yield return CadPrompt.ForString(
                CadTexts.Prompt("cmd.layer-options.enter-loaded-linetype-name-or", "[?]", null),
                "Continuous"
            );
            string typed =
                c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"')
                : c.Input.IsNone ? "Continuous"
                : null;

            if (typed == null || typed.Length == 0)
            {
                yield break;
            }

            if (typed == "?")
            {
                foreach (CadPrompt prompt in ListLoadedLinetypes(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            c.OpenUndoStep();
            string linetype = FindOrLoadLinetype(c, typed, true);

            if (linetype == null)
            {
                yield break;
            }

            yield return CadPrompt.ForString(
                CadTexts.Format("cmd.layer-options.enter-name-list-of-layer-s-2", linetype.ToUpperInvariant()),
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

            if (IsOfReference(typed))
            {
                c.Write(CadTexts.Get("cmd.common.invalid-linetype-name"));
                return null;
            }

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
                    c.Write(CadTexts.Format("cmd.layer-options.linetype-not-found-use-linetype-command", typed));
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
                c.Write(CadTexts.Get("cmd.layer-options.no-matching-layer-names-found"));
            }
        }

        /// <summary>
        /// -LAYER MATerial: "Enter material name or [?] &lt;Global&gt;:", listing available materials on ?, reprompting on
        /// an unknown material ("Cannot find material \"X\"."), and assigning the material to the named layers.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerMaterial(CadCommandContext c)
        {
            List<MaterialEntry> entries = MaterialEntries(c.Database);

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Prompt("cmd.layer-options.enter-material-name-or", "[?]", null),
                    "Global"
                );
                string typed =
                    c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"')
                    : c.Input.IsNone ? "Global"
                    : null;

                if (typed == null || typed.Length == 0)
                {
                    yield break;
                }

                if (typed == "?")
                {
                    yield return CadPrompt.ForString(
                        CadTexts.Get("cmd.layer-options.enter-material-name-s-to-list"),
                        "*"
                    );

                    if (!c.Input.IsNone && c.Input.Kind != CadInputKind.Text)
                    {
                        yield break;
                    }

                    string pattern =
                        c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*";
                    List<MaterialEntry> matched = entries
                        .Where(m => CadWildcard.IsMatch(m.Name, pattern, true))
                        .ToList();
                    c.Write(CadTexts.Get("cmd.layer-options.material-names"));
                    c.Write(string.Empty);
                    c.Write(CadTexts.Format("cmd.layer-options.name-description", new string(' ', 6)));

                    if (matched.Count == 0)
                    {
                        c.Write(CadTexts.Get("cmd.layer-options.no-matching-material-names-found"));
                        yield break;
                    }

                    c.Write("---------------- ------------------");

                    foreach (MaterialEntry entry in matched)
                    {
                        c.Write(
                            string.IsNullOrEmpty(entry.Description)
                                ? "\"" + entry.Name + "\""
                                : ("\"" + entry.Name + "\"").PadRight(16) + " " + entry.Description
                        );
                    }

                    yield break;
                }

                MaterialEntry found = entries.FirstOrDefault(m =>
                    string.Equals(m.Name, typed, StringComparison.OrdinalIgnoreCase)
                );

                if (found == null)
                {
                    c.Write(CadTexts.Format("cmd.layer-options.cannot-find-material", typed));
                    continue;
                }

                yield return CadPrompt.ForString(
                    CadTexts.Format("cmd.layer-options.enter-name-list-of-layer-s-3", found.Name),
                    c.Database.Clayer
                );
                string names =
                    c.Input.Kind == CadInputKind.Text ? c.Input.Text
                    : c.Input.IsNone ? EscapedLayerName(c.Database.Clayer)
                    : null;

                if (names != null)
                {
                    c.OpenUndoStep();
                    LayersEach(c, names, name =>
                        CadLayerEditor.SetMaterial(c.Document, name, found.Name, found.Handle)
                    );
                }

                yield break;
            }
        }

        private sealed class MaterialEntry
        {
            public MaterialEntry(string name, string description, string handle)
            {
                Name = name;
                Description = description ?? string.Empty;
                Handle = handle;
            }

            public string Name { get; }

            public string Description { get; }

            public string Handle { get; }
        }

        private static List<MaterialEntry> MaterialEntries(DxfDatabase database)
        {
            var list = new List<MaterialEntry>();
            bool hasGlobal = false;
            DxfDBDictionary dict = database.MaterialDictionary;

            if (dict != null)
            {
                foreach (DxfDBDictionaryEntry entry in dict)
                {
                    if (
                        string.Equals(entry.Key, "ByLayer", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(entry.Key, "ByBlock", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        continue;
                    }

                    string description =
                        entry.Value?.Item != null ? entry.Value.Item.File.ValueOf(entry.Value.Item, 2) : string.Empty;
                    list.Add(new MaterialEntry(entry.Key, description, entry.Value?.Handle));

                    if (string.Equals(entry.Key, "Global", StringComparison.OrdinalIgnoreCase))
                    {
                        hasGlobal = true;
                    }
                }
            }

            if (!hasGlobal)
            {
                list.Add(new MaterialEntry("Global", string.Empty, null));
            }

            list.Sort((a, b) => CompareListedNames(a.Name, b.Name));
            return list;
        }

        /// <summary>
        /// -LAYER rEconcile: reconciles unreconciled layers by name list, object selection or ? listing, matching
        /// AutoCAD 2021 ("No unreconciled layers in drawing." when none remain).
        /// </summary>
        private static IEnumerable<CadPrompt> LayerReconcile(CadCommandContext c)
        {
            var unreconciled = new List<DxfLayerTableRecord>();

            foreach (DxfLayerTableRecord layer in c.Database.LayerTable)
            {
                if (!CadLayerEditor.IsReconciled(layer))
                {
                    unreconciled.Add(layer);
                }
            }

            if (unreconciled.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.layer-options.no-unreconciled-layers-in-drawing"));
                yield break;
            }

            yield return CadPrompt.ForString(
                CadTexts.Prompt("cmd.layer-options.enter-name-list-of-layer-s-4", "[?]", "<select objects>")
            );
            string names = null;

            if (c.Input.IsNone)
            {
                yield return CadPrompt.ForSelection();

                if (c.Input.Kind == CadInputKind.Selection && c.Input.Handles.Count > 0)
                {
                    names = string.Join(
                        ",",
                        c.Input.Handles.Select(h => c.Document.FindEntity(h)?.Layer)
                            .Where(l => l != null)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .Select(EscapedLayerName)
                    );
                }
            }
            else if (c.Input.Kind == CadInputKind.Text)
            {
                string typed = c.Input.Text.Trim();

                if (typed == "?")
                {
                    c.Write(CadTexts.Get("cmd.layer-options.unreconciled-layers"));
                    c.Write("--------------------------");

                    foreach (DxfLayerTableRecord layer in unreconciled)
                    {
                        c.Write("\"" + layer.Name + "\"");
                    }

                    yield break;
                }

                names = typed;
            }

            if (!string.IsNullOrEmpty(names))
            {
                c.OpenUndoStep();
                LayersEach(c, names, name => CadLayerEditor.Reconcile(c.Document, name));
            }
        }
    }
}
