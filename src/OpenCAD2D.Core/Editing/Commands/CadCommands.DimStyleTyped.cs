using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// -DIMSTYLE and DIMUPDATE, as AutoCAD 2021 asks them on the command line (probed in its console). -DIMSTYLE writes the
    /// current style and its overrides (the dimension variables that differ from the style's record), then asks "Enter a
    /// dimension style option [ANnotative/Save/Restore/STatus/Variables/Apply/?] &lt;Restore&gt;:": Save keeps the current
    /// variables, overrides and all, as a style that becomes current; ANnotative does so as an annotative style, or not; Restore
    /// makes a style, or the style and overrides of a dimension picked, current; STatus lists every variable; Variables those of
    /// a style, or the overrides of a dimension picked; Apply gives the current style and overrides to the dimensions, leaders
    /// and feature control frames selected, and DIMUPDATE (the Annotate tab's Update) does the same; ? lists the styles.
    /// </summary>
    internal static partial class CadCommands
    {
        // What AutoCAD 2021 says each variable is in a listing, by the library's name.
        private static readonly Dictionary<string, string> DimDescriptions = new Dictionary<string, string>(
            StringComparer.Ordinal
        )
        {
            ["Dimadec"] = CadTexts.Get("cmd.dim-style-typed.angular-decimal-places"),
            ["Dimalt"] = CadTexts.Get("cmd.dim-style-typed.alternate-units-selected"),
            ["Dimaltmzf"] = CadTexts.Get("cmd.dim-style-typed.alternate-sub-zero-factor-for-metric"),
            ["Dimaltmzs"] = CadTexts.Get("cmd.dim-style-typed.alternate-sub-zero-suffix-for-metric"),
            ["Dimaltd"] = CadTexts.Get("cmd.dim-style-typed.alternate-unit-decimal-places"),
            ["Dimaltf"] = CadTexts.Get("cmd.dim-style-typed.alternate-unit-scale-factor"),
            ["Dimaltrnd"] = CadTexts.Get("cmd.dim-style-typed.alternate-units-rounding-value"),
            ["Dimalttd"] = CadTexts.Get("cmd.dim-style-typed.alternate-tolerance-decimal-places"),
            ["Dimalttz"] = CadTexts.Get("cmd.dim-style-typed.alternate-tolerance-zero-suppression"),
            ["Dimaltu"] = CadTexts.Get("cmd.dim-style-typed.alternate-units"),
            ["Dimaltz"] = CadTexts.Get("cmd.dim-style-typed.alternate-unit-zero-suppression"),
            ["Dimapost"] = CadTexts.Get("cmd.dim-style-typed.prefix-and-suffix-for-alternate-text"),
            ["Dimarcsym"] = CadTexts.Get("cmd.dim-style-typed.arc-length-symbol"),
            ["Dimasz"] = CadTexts.Get("cmd.dim-style-typed.arrow-size"),
            ["Dimatfit"] = CadTexts.Get("cmd.dim-style-typed.arrow-and-text-fit"),
            ["Dimaunit"] = CadTexts.Get("cmd.dim-style-typed.angular-unit-format"),
            ["Dimazin"] = CadTexts.Get("cmd.dim-style-typed.angular-zero-supression"),
            ["Dimblk"] = CadTexts.Get("cmd.dim-style-typed.arrow-block-name"),
            ["Dimblk1"] = CadTexts.Get("cmd.dim-style-typed.first-arrow-block-name"),
            ["Dimblk2"] = CadTexts.Get("cmd.dim-style-typed.second-arrow-block-name"),
            ["Dimcen"] = CadTexts.Get("cmd.dim-style-typed.center-mark-size"),
            ["Dimclrd"] = CadTexts.Get("cmd.dim-style-typed.dimension-line-and-leader-color"),
            ["Dimclre"] = CadTexts.Get("cmd.dim-style-typed.extension-line-color"),
            ["Dimclrt"] = CadTexts.Get("cmd.dim-style-typed.dimension-text-color"),
            ["Dimdec"] = CadTexts.Get("cmd.dim-style-typed.decimal-places"),
            ["Dimdle"] = CadTexts.Get("cmd.dim-style-typed.dimension-line-extension"),
            ["Dimdli"] = CadTexts.Get("cmd.dim-style-typed.dimension-line-spacing"),
            ["Dimdsep"] = CadTexts.Get("cmd.dim-style-typed.decimal-separator"),
            ["Dimexe"] = CadTexts.Get("cmd.dim-style-typed.extension-above-dimension-line"),
            ["Dimexo"] = CadTexts.Get("cmd.dim-style-typed.extension-line-origin-offset"),
            ["Dimfrac"] = CadTexts.Get("cmd.dim-style-typed.fraction-format"),
            ["Dimfxlen"] = CadTexts.Get("cmd.dim-style-typed.fixed-extension-line"),
            ["DimfxlenOn"] = CadTexts.Get("cmd.dim-style-typed.enable-fixed-extension-line"),
            ["Dimgap"] = CadTexts.Get("cmd.dim-style-typed.gap-from-dimension-line-to-text"),
            ["Dimjogang"] = CadTexts.Get("cmd.dim-style-typed.radius-dimension-jog-angle"),
            ["Dimjust"] = CadTexts.Get("cmd.dim-style-typed.justification-of-text-on-dimension-line"),
            ["Dimldrblk"] = CadTexts.Get("cmd.dim-style-typed.leader-block-name"),
            ["Dimlfac"] = CadTexts.Get("cmd.dim-style-typed.linear-unit-scale-factor"),
            ["Dimlim"] = CadTexts.Get("cmd.dim-style-typed.generate-dimension-limits"),
            ["Dimltex1"] = CadTexts.Get("cmd.dim-style-typed.linetype-extension-line-1"),
            ["Dimltex2"] = CadTexts.Get("cmd.dim-style-typed.linetype-extension-line-2"),
            ["Dimltype"] = CadTexts.Get("cmd.dim-style-typed.dimension-linetype"),
            ["Dimlunit"] = CadTexts.Get("cmd.dim-style-typed.linear-unit-format"),
            ["Dimmzf"] = CadTexts.Get("cmd.dim-style-typed.sub-zero-factor-for-metric-dimensions"),
            ["Dimmzs"] = CadTexts.Get("cmd.dim-style-typed.sub-zero-suffix-for-metric-dimensions"),
            ["Dimlwd"] = CadTexts.Get("cmd.dim-style-typed.dimension-line-and-leader-lineweight"),
            ["Dimlwe"] = CadTexts.Get("cmd.dim-style-typed.extension-line-lineweight"),
            ["Dimpost"] = CadTexts.Get("cmd.dim-style-typed.prefix-and-suffix-for-dimension-text"),
            ["Dimrnd"] = CadTexts.Get("cmd.dim-style-typed.rounding-value"),
            ["Dimsah"] = CadTexts.Get("cmd.dim-style-typed.separate-arrow-blocks"),
            ["Dimscale"] = CadTexts.Get("cmd.dim-style-typed.overall-scale-factor"),
            ["Dimsd1"] = CadTexts.Get("cmd.dim-style-typed.suppress-the-first-dimension-line"),
            ["Dimsd2"] = CadTexts.Get("cmd.dim-style-typed.suppress-the-second-dimension-line"),
            ["Dimse1"] = CadTexts.Get("cmd.dim-style-typed.suppress-the-first-extension-line"),
            ["Dimse2"] = CadTexts.Get("cmd.dim-style-typed.suppress-the-second-extension-line"),
            ["Dimsoxd"] = CadTexts.Get("cmd.dim-style-typed.suppress-outside-dimension-lines"),
            ["Dimtad"] = CadTexts.Get("cmd.dim-style-typed.place-text-above-the-dimension-line"),
            ["Dimtdec"] = CadTexts.Get("cmd.dim-style-typed.tolerance-decimal-places"),
            ["Dimtfac"] = CadTexts.Get("cmd.dim-style-typed.tolerance-text-height-scaling-factor"),
            ["Dimtfill"] = CadTexts.Get("cmd.dim-style-typed.text-background-enabled"),
            ["Dimtfillclr"] = CadTexts.Get("cmd.dim-style-typed.text-background-color"),
            ["Dimtih"] = CadTexts.Get("cmd.dim-style-typed.text-inside-extensions-is-horizontal"),
            ["Dimtix"] = CadTexts.Get("cmd.dim-style-typed.place-text-inside-extensions"),
            ["Dimtm"] = CadTexts.Get("cmd.dim-style-typed.minus-tolerance"),
            ["Dimtmove"] = CadTexts.Get("cmd.dim-style-typed.text-movement"),
            ["Dimtofl"] = CadTexts.Get("cmd.dim-style-typed.force-line-inside-extension-lines"),
            ["Dimtoh"] = CadTexts.Get("cmd.dim-style-typed.text-outside-horizontal"),
            ["Dimtol"] = CadTexts.Get("cmd.dim-style-typed.tolerance-dimensioning"),
            ["Dimtolj"] = CadTexts.Get("cmd.dim-style-typed.tolerance-vertical-justification"),
            ["Dimtp"] = CadTexts.Get("cmd.dim-style-typed.plus-tolerance"),
            ["Dimtsz"] = CadTexts.Get("cmd.dim-style-typed.tick-size"),
            ["Dimtvp"] = CadTexts.Get("cmd.dim-style-typed.text-vertical-position"),
            ["Dimtxsty"] = CadTexts.Get("cmd.dim-style-typed.text-style"),
            ["Dimtxt"] = CadTexts.Get("cmd.dim-style-typed.text-height"),
            ["Dimtxtdirection"] = CadTexts.Get("cmd.dim-style-typed.dimension-text-direction"),
            ["Dimtzin"] = CadTexts.Get("cmd.dim-style-typed.tolerance-zero-suppression"),
            ["Dimupt"] = CadTexts.Get("cmd.dim-style-typed.user-positioned-text"),
            ["Dimzin"] = CadTexts.Get("cmd.dim-style-typed.zero-suppression"),
        };

        private static void AddDimStyleTypedTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("-DIMSTYLE", DimStyleTyped));
            registry.Add(new CadCommand("DIMUPDATE", DimStyleUpdate, true));
        }

        private static IEnumerable<CadPrompt> DimStyleTyped(CadCommandContext c)
        {
            WriteCurrentDimStyle(c);

            while (true)
            {
                yield return CadPrompt
                    .ForKeyword(
                        CadTexts.Get("cmd.dim-style-typed.enter-a-dimension-style-option"),
                        new[] { "ANnotative", "Save", "Restore", "STatus", "Variables", "Apply", "?" },
                        "Restore"
                    )
                    .BreakingBeforeKeywords();

                if (c.Input.Is("ANnotative"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.dim-style-typed.create-annotative-dimension-style"),
                        new[] { "Yes", "No" },
                        "Yes"
                    );

                    foreach (CadPrompt prompt in SaveDimStyle(c, !c.Input.Is("No")))
                    {
                        yield return prompt;
                    }

                    // AutoCAD asks for the option again after it, as it does not after Save.
                    continue;
                }

                if (c.Input.Is("Save"))
                {
                    foreach (CadPrompt prompt in SaveDimStyle(c, null))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Restore"))
                {
                    foreach (CadPrompt prompt in RestoreDimStyle(c))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("STatus"))
                {
                    WriteDimStatus(c);
                }
                else if (c.Input.Is("Variables"))
                {
                    foreach (CadPrompt prompt in DimStyleVariables(c))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Apply"))
                {
                    foreach (CadPrompt prompt in DimStyleUpdate(c))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("?"))
                {
                    foreach (CadPrompt prompt in ListDimStyles(c))
                    {
                        yield return prompt;
                    }
                }

                yield break;
            }
        }

        /// <summary>DIMUPDATE and Apply: the current style and overrides given to the dimensions, leaders and frames selected.</summary>
        private static IEnumerable<CadPrompt> DimStyleUpdate(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            // The variables of each kind are worked out once a command, not once an object; -1 is an object of no kind.
            var kinds = new Dictionary<int, DxfDimStyleTableRecord>();
            string current = CadDimStyleEditor.Current(c.Database);

            ChangeStyled(
                c,
                "Apply",
                (entity, document) =>
                {
                    DxfDatabase database = document.Database;
                    CadDimStyleKind? kind = CadDimStyleEditor.KindOf(entity);
                    int key = kind.HasValue ? (int)kind.Value : -1;

                    // Each takes the child style of its kind, the overrides of the current style over it.
                    if (!kinds.TryGetValue(key, out DxfDimStyleTableRecord data))
                    {
                        data =
                            current == null
                                ? database.GetDimstyleData()
                                : CadDimStyleEditor.KindData(database, database.DimStyleTable[current], kind);
                        kinds.Add(key, data);
                    }

                    string style = current == null ? null : data.Name;

                    switch (entity)
                    {
                        case DxfDimension dimension:
                            CadDimAssociation.RefreshTransSpace(document, dimension, () =>
                            {
                                dimension.DimensionStyleName = style ?? dimension.DimensionStyleName;
                                dimension.SetFromStyle();
                                dimension.SetDimstyleData(data);
                            });
                            break;
                        case DxfLeader leader:
                            GiveLeader(
                                database,
                                leader,
                                style == null
                                    ? leader.Annotative == DxfAnnotativeStates.True
                                    : database.DimStyleTable[style].Annotative == DxfAnnotativeStates.True,
                                () =>
                                {
                                    leader.DimensionStyleName = style ?? leader.DimensionStyleName;
                                    leader.SetFromStyle();
                                    leader.SetDimstyleData(data);
                                }
                            );
                            break;
                        case DxfTolerance frame:
                            frame.DimensionStyleName = style ?? frame.DimensionStyleName;
                            frame.SetFromStyle();
                            frame.SetDimstyleData(data);
                            break;
                    }

                    return true;
                },
                c.Selected
            );
        }

        /// <summary>
        /// Save and ANnotative: "Enter name for new dimension style or [?]:", a name the drawing has asking "That name is already
        /// in use, redefine it? &lt;N&gt;:"; the current variables, overrides and all, kept as the style, which becomes the
        /// current style with no overrides left. <paramref name="annotative"/> null keeps the current style's own.
        /// </summary>
        private static IEnumerable<CadPrompt> SaveDimStyle(CadCommandContext c, bool? annotative)
        {
            while (true)
            {
                yield return CadPrompt
                    .ForKeywordOrText(
                        CadTexts.Get("cmd.dim-style-typed.enter-name-for-new-dimension-style"),
                        new[] { "?" },
                        null
                    )
                    .KeepingSpacesWhenTyped();

                if (c.Input.Is("?"))
                {
                    foreach (CadPrompt prompt in ListDimStyles(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string name = c.Input.Text.Trim();

                if (!CadLayerEditor.IsLayerName(name))
                {
                    c.Write(CadTexts.Get("cmd.dim-style-typed.invalid-style-name"));
                    continue;
                }

                bool exists = c.Database.DimStyleTable.Has(name);

                if (exists && !ExpertAtLeast(c, 5))
                {
                    bool redefine = false;
                    bool asked = false;

                    while (!asked)
                    {
                        yield return CadPrompt.ForString(
                            CadTexts.Get("cmd.dim-style-typed.that-name-is-already-in-use"),
                            "N"
                        );
                        string answer = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : "N";
                        redefine = Named(answer, "Yes");
                        asked = redefine || Named(answer, "No");

                        if (!asked)
                        {
                            c.Write(CadTexts.Get("cmd.common.invalid-option"));
                        }
                    }

                    if (!redefine)
                    {
                        continue;
                    }
                }

                KeepDimStyle(c, name, exists, annotative);
                yield break;
            }
        }

        /// <summary>Keeps the current variables as a style, a new one or one redefined, and makes it current.</summary>
        private static void KeepDimStyle(CadCommandContext c, string name, bool exists, bool? annotative)
        {
            string current = CadDimStyleEditor.Current(c.Database);
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(c.Database.GetDimstyleData());
            values[CadDimStyleEditor.AnnotativeKey] = annotative
                ?? (current != null && c.Database.DimStyleTable[current].Annotative == DxfAnnotativeStates.True);
            c.OpenUndoStep();
            CadEditResult result = exists
                ? CadDimStyleEditor.Apply(c.Document, name, values)
                : CadDimStyleEditor.AddNamed(c.Document, name, current, values, true);

            if (result.Succeeded)
            {
                result = CadDimStyleEditor.SetCurrent(c.Document, c.Database.DimStyleTable[name].Name);
            }

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
        }

        /// <summary>
        /// Asks <c>Enter a dimension style name, [?] or &lt;select dimension&gt;:</c> for Restore and Variables, handling
        /// <c>?</c>, <c>~&lt;style&gt;</c> (comparison against current settings) and invalid names by looping as AutoCAD 2021
        /// does; sets <paramref name="styleName"/> to the chosen style name, or <c>null</c> when Enter is pressed to pick a
        /// dimension.
        /// </summary>
        private static IEnumerable<CadPrompt> AskDimStyleName(CadCommandContext c, Ref<string> styleName)
        {
            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Prompt("cmd.dim-style-typed.enter-a-dimension-style-name-or", "[?]", "<select dimension>")
                );

                if (c.Input.Kind != CadInputKind.Text)
                {
                    styleName.Value = null;
                    yield break;
                }

                string typed = c.Input.Text.Trim();

                if (typed.Length == 0)
                {
                    styleName.Value = null;
                    yield break;
                }

                if (typed == "?")
                {
                    foreach (CadPrompt prompt in ListDimStyles(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (typed[0] == '~')
                {
                    string compared = typed.Substring(1);

                    if (compared.Length == 0 || !CadLayerEditor.IsLayerName(compared))
                    {
                        c.Write(CadTexts.Get("cmd.dim-style-typed.invalid-style-name"));
                    }
                    else if (!c.Database.DimStyleTable.Has(compared))
                    {
                        c.Write(CadTexts.Get("cmd.dim-style-typed.unknown-dimension-style"));
                    }
                    else
                    {
                        WriteDimStyleDifferences(c, c.Database.DimStyleTable[compared]);
                    }

                    continue;
                }

                if (!CadLayerEditor.IsLayerName(typed))
                {
                    c.Write(CadTexts.Get("cmd.dim-style-typed.invalid-style-name"));
                    continue;
                }

                styleName.Value = typed;
                yield break;
            }
        }

        private const int DimNameColumn = 12;
        private const int DimValueColumn = 21;

        /// <summary>
        /// Writes the two-column table comparing <paramref name="style"/> against the current dimension settings in
        /// DIMSTYLE DXF group-code order (<see cref="DxfDimVariable.All"/>), or <c>" No Differences."</c> when none
        /// differ, matching AutoCAD 2021's <c>-DIMSTYLE</c> <c>~&lt;style&gt;</c>.
        /// </summary>
        private static void WriteDimStyleDifferences(CadCommandContext c, DxfDimStyleTableRecord style)
        {
            DxfDimStyleTableRecord current = c.Database.GetDimstyleData();
            List<KeyValuePair<string, string>> styleRows = DimRows(c, style, current, false);

            if (styleRows.Count == 0)
            {
                c.Write(CadTexts.Join(" ", CadTexts.Get("cmd.dim-style-typed.no-differences")));
                return;
            }

            List<KeyValuePair<string, string>> currentRows = DimRows(c, current, style, false);
            string heading = style.Name.ToUpperInvariant();
            c.Write(CadTexts.Format("cmd.dim-style-typed.differences-between-and-current-settings", heading));
            c.Write(DimColumns(string.Empty, heading, CadTexts.Get("cmd.dim-style-typed.current-setting"), true));

            for (int i = 0; i < styleRows.Count; i++)
            {
                c.Write(DimColumns(styleRows[i].Key, styleRows[i].Value, currentRows[i].Value, true));
            }
        }

        /// <summary>
        /// Restore: "Enter a dimension style name, [?] or &lt;select dimension&gt;:", a style made current, <c>~&lt;style&gt;</c>
        /// to compare a style against current settings, or Enter to pick a dimension, whose style and overrides become the
        /// current ones; then the current style is written.
        /// </summary>
        private static IEnumerable<CadPrompt> RestoreDimStyle(CadCommandContext c)
        {
            var pickedName = new Ref<string>();

            foreach (CadPrompt prompt in AskDimStyleName(c, pickedName))
            {
                yield return prompt;
            }

            if (pickedName.Value != null)
            {
                string name = pickedName.Value;

                if (!c.Database.DimStyleTable.Has(name))
                {
                    c.Write(CadTexts.Get("cmd.dim-style-typed.unknown-dimension-style"));
                }
                else
                {
                    c.OpenUndoStep();
                    CadEditResult result = CadDimStyleEditor.SetCurrent(c.Document, name);

                    if (!result.Succeeded)
                    {
                        c.Write(result.Message);
                    }
                }

                WriteCurrentDimStyle(c);
                yield break;
            }

            yield return CadPrompt.ForEntity(CadTexts.Get("cmd.dim-style-typed.select-dimension"));
            DxfDimension dimension =
                c.Input.Kind == CadInputKind.Selection
                    ? c.Document.FindEntity(c.Input.Handles[0]) as DxfDimension
                    : null;

            if (dimension == null)
            {
                yield break;
            }

            string handle = dimension.Handle;
            string style = BaseDimStyle(c.Database, dimension.DimensionStyleName);
            string old = CadDimStyleEditor.Current(c.Database);
            c.OpenUndoStep();
            CadEditResult restored = c.Document.ApplyEdit(
                "DIMSTYLE",
                new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "$DIMSTYLE", old, style) },
                s =>
                {
                    s.Database.Dimstyle = style;
                    s.Database.SetDimstyleData(((DxfDimension)s.Document.FindEntity(handle)).GetDimstyleData());
                }
            );

            if (!restored.Succeeded)
            {
                c.Write(restored.Message);
                yield break;
            }

            WriteCurrentDimStyle(c);
        }

        /// <summary>Variables: "Enter a dimension style name, [?] or &lt;select dimension&gt;:", the variables of a style, <c>~&lt;style&gt;</c> to compare against current settings, or Enter to pick a dimension and see its style and its overrides.</summary>
        private static IEnumerable<CadPrompt> DimStyleVariables(CadCommandContext c)
        {
            var pickedName = new Ref<string>();

            foreach (CadPrompt prompt in AskDimStyleName(c, pickedName))
            {
                yield return prompt;
            }

            if (pickedName.Value != null)
            {
                string name = pickedName.Value;

                if (!c.Database.DimStyleTable.Has(name))
                {
                    c.Write(CadTexts.Get("cmd.dim-style-typed.unknown-dimension-style"));
                }
                else
                {
                    foreach (KeyValuePair<string, string> row in DimRows(c, c.Database.DimStyleTable[name], null))
                    {
                        c.Write(DimLine(row));
                    }
                }

                yield break;
            }

            yield return CadPrompt.ForEntity(CadTexts.Get("cmd.dim-style-typed.select-dimension"));

            if (
                !(
                    c.Input.Kind == CadInputKind.Selection
                    && c.Document.FindEntity(c.Input.Handles[0]) is DxfDimension dimension
                )
            )
            {
                yield break;
            }

            c.Write(string.Empty);
            c.Write(CadTexts.Format("cmd.dim-style-typed.dimension-style", dimension.DimensionStyleName));

            // The lines LIST writes, but the heading of them.
            foreach (string line in ListedOverrides(c, dimension).Skip(1))
            {
                c.Write(line);
            }
        }

        /// <summary>The ? of the options: "Enter dimension style(s) to list &lt;*&gt;:", then the styles that match, annotative ones marked.</summary>
        private static IEnumerable<CadPrompt> ListDimStyles(CadCommandContext c)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.dim-style-typed.enter-dimension-style-s-to-list"), "*");
            string pattern =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*";
            c.Write(string.Empty);
            c.Write(CadTexts.Get("cmd.dim-style-typed.named-dimension-styles"));
            c.Write(string.Empty);
            bool any = false;

            // Every style, the children too, as AutoCAD 2021's ? lists ABC$0 beside ABC.
            foreach (DxfDimStyleTableRecord style in c.Database.DimStyleTable.Where(s => !string.IsNullOrEmpty(s.Name)))
            {
                if (!CadWildcard.IsMatch(style.Name, pattern, true))
                {
                    continue;
                }

                any = true;
                string line = "  " + style.Name;

                if (style.IsDependent && IsOfReference(style.Name))
                {
                    c.Write(
                        CadTexts.Line(
                            "cmd.dim-style-typed.xdep",
                            line.PadRight(36),
                            style.Name.Substring(0, style.Name.IndexOf('|'))
                        )
                    );
                    continue;
                }

                c.Write(
                    style.Annotative == DxfAnnotativeStates.True
                        ? CadTexts.Line("cmd.dim-style-typed.annotative", line.PadRight(34))
                        : line
                );
            }

            if (!any)
            {
                c.Write(CadTexts.Join("  ", CadTexts.Get("cmd.dim-style-typed.no-matching-dimension-styles-found")));
            }
        }

        /// <summary>"Current dimension style: Standard   Annotative: No", then, where the variables differ from the style's, the overrides.</summary>
        private static void WriteCurrentDimStyle(CadCommandContext c)
        {
            string name = CadDimStyleEditor.Current(c.Database);

            if (name == null)
            {
                return;
            }

            DxfDimStyleTableRecord style = c.Database.DimStyleTable[name];
            c.Write(
                CadTexts.Format(
                    "cmd.dim-style-typed.current-style-annotative",
                    name,
                    style.Annotative == DxfAnnotativeStates.True ? "Yes" : "No"
                )
            );
            List<KeyValuePair<string, string>> overrides = DimRows(c, c.Database.GetDimstyleData(), style);

            if (overrides.Count == 0)
            {
                return;
            }

            c.Write(CadTexts.Get("cmd.dim-style-typed.current-dimension-overrides"));

            foreach (KeyValuePair<string, string> row in overrides)
            {
                c.Write(OverrideLine(row));
            }
        }

        /// <summary>STatus: DIMASO and DIMSTYLE, then every variable the current style has, in the words of AutoCAD's listing.</summary>
        private static void WriteDimStatus(CadCommandContext c)
        {
            c.Write(
                CadTexts.Join(
                    "DIMASO".PadRight(12) + (c.Database.Dimaso ? "On" : "Off").PadRight(21),
                    CadTexts.Get("cmd.dim-style-typed.create-dimension-objects")
                )
            );
            c.Write(
                CadTexts.Format(
                    "cmd.dim-style-typed.current-dimension-style-read-only",
                    "DIMSTYLE".PadRight(12),
                    (CadDimStyleEditor.Current(c.Database) ?? string.Empty).PadRight(21)
                )
            );
            c.Write(string.Empty);

            foreach (KeyValuePair<string, string> row in DimRows(c, c.Database.GetDimstyleData(), null))
            {
                c.Write(DimLine(row));
            }
        }

        /// <summary>
        /// The variables of a record as AutoCAD lists them, each with its name as AutoCAD spells it (DIMFXL for the fixed
        /// extension line's length) and its value as LIST writes one; sorted alphabetically when <paramref name="sort"/> is
        /// true (STatus/Variables/overrides) or kept in <see cref="DxfDimVariable.All"/> group-code order when false
        /// (<c>~&lt;style&gt;</c>); only those that differ from <paramref name="against"/> where it is given.
        /// </summary>
        private static List<KeyValuePair<string, string>> DimRows(
            CadCommandContext c,
            DxfDimStyleTableRecord data,
            DxfDimStyleTableRecord against,
            bool sort = true
        )
        {
            var rows = new List<KeyValuePair<string, string>>();

            foreach (DxfDimVariable variable in DxfDimVariable.All)
            {
                object value = data.Get(variable);

                if (against != null && variable.SameValue(against.Get(variable), value))
                {
                    continue;
                }

                rows.Add(new KeyValuePair<string, string>(DimVariableName(variable), Overridden(c, variable, value)));
            }

            if (sort)
            {
                rows.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            }

            return rows;
        }

        /// <summary>A row of an override list: a space, the name set in twelve places, then the value.</summary>
        private static string OverrideLine(KeyValuePair<string, string> row) =>
            row.Value.Length == 0 ? " " + row.Key : " " + row.Key.PadRight(DimNameColumn) + row.Value;

        /// <summary>A row of the STatus and Variables listings: the name set in twelve places, the value in twenty-one, then what the variable is.</summary>
        private static string DimLine(KeyValuePair<string, string> row)
        {
            string description = DimDescriptions.TryGetValue(DimVariableNamed(row.Key), out string said)
                ? said
                : string.Empty;
            return DimColumns(row.Key, row.Value, description);
        }

        /// <summary>Formats a three-column listing row: name in 12 places, value in 21 (with an extra space when <paramref name="spaceLongSecond"/> is true and the value reaches 21), then the third column.</summary>
        private static string DimColumns(string first, string second, string third, bool spaceLongSecond = false)
        {
            string col2 =
                second.Length < DimValueColumn ? second.PadRight(DimValueColumn)
                : spaceLongSecond ? second + " "
                : second;
            // The third column is joined to the others, so that a sentence of the language files there keeps its source.
            string lead = first.PadRight(DimNameColumn) + col2;
            string last = third.TrimEnd();
            return last.Length == 0 ? lead.TrimEnd() : CadTexts.Join(lead, last);
        }

        /// <summary>The library's name of a variable by AutoCAD's: DIMFXL is Dimfxlen.</summary>
        private static string DimVariableNamed(string listed) =>
            listed == "DIMFXL" ? "Dimfxlen"
            : listed == "DIMFXLON" ? "DimfxlenOn"
            : DxfDimVariable
                .All.Select(v => v.Name)
                .FirstOrDefault(n => string.Equals(n, listed, StringComparison.OrdinalIgnoreCase))
                ?? listed;

        /// <summary>
        /// The style a dimension's own name stands for: a child style AutoCAD keeps for one kind of dimension (ISO-25$0 of
        /// ISO-25) is of its parent, as is a name of that form no style has; ABC$1 and NOPARENT$0 are styles of their own.
        /// </summary>
        private static string BaseDimStyle(DxfDatabase database, string name)
        {
            string parent = CadDimStyleEditor.ParentStyleName(name);
            return
                parent != null
                && (!database.DimStyleTable.Has(name) || CadDimStyleEditor.KindParent(database, name) != null)
                ? parent
                : name;
        }
    }
}
