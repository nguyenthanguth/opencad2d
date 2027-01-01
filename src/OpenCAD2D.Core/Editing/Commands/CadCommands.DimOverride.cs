using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// DIMOVERRIDE (DOV), as AutoCAD 2021's (its prompts and answers probed in its console): "Enter dimension variable name to
    /// override or [Clear overrides]:", then "Enter new value for dimension variable &lt;current&gt;:" for each name, until Enter,
    /// then "Select objects:". The variables are written as overrides of the dimension style on the dimensions, leaders and
    /// feature control frames selected, each drawn anew; Clear overrides takes every override of those selected away.
    /// </summary>
    internal static partial class CadCommands
    {
        // The variables AutoCAD 2021's DIMOVERRIDE answers 'Variable "..." not found.' to: those that came after R2004 (it knows
        // DIMTXTDIRECTION and DIMADEC, but not the ones below), probed one by one.
        private static readonly string[] NotOverridable =
        {
            "Dimfxlen",
            "DimfxlenOn",
            "Dimjogang",
            "Dimtfill",
            "Dimtfillclr",
            "Dimarcsym",
            "Dimltype",
            "Dimltex1",
            "Dimltex2",
        };

        // The whole numbers a variable takes, from AutoCAD's own limits: "Requires an integer between 0 and 4." for DIMTAD 7.
        private static readonly Dictionary<string, int[]> WholeLimits = new Dictionary<string, int[]>(
            StringComparer.Ordinal
        )
        {
            ["Dimdec"] = new[] { 0, 8 },
            ["Dimtdec"] = new[] { 0, 8 },
            ["Dimaltd"] = new[] { 0, 8 },
            ["Dimalttd"] = new[] { 0, 8 },
            ["Dimadec"] = new[] { -1, 8 },
            ["Dimtad"] = new[] { 0, 4 },
            ["Dimzin"] = new[] { 0, 15 },
            ["Dimazin"] = new[] { 0, 3 },
            ["Dimaltz"] = new[] { 0, 15 },
            ["Dimalttz"] = new[] { 0, 15 },
            ["Dimtzin"] = new[] { 0, 15 },
            ["Dimaltu"] = new[] { 1, 8 },
            ["Dimaunit"] = new[] { 0, 3 },
            ["Dimfrac"] = new[] { 0, 2 },
            ["Dimlunit"] = new[] { 1, 6 },
            ["Dimtmove"] = new[] { 0, 2 },
            ["Dimjust"] = new[] { 0, 4 },
            ["Dimtolj"] = new[] { 0, 2 },
            ["Dimatfit"] = new[] { 0, 3 },
        };

        // Real dimension variables grouped by AutoCAD 2021's exact bounds (probed via SETVAR and DIMOVERRIDE):
        // PositiveReals (> 0), NonZeroReals (!= 0), and SizesAboveNought (>= 0).
        private static readonly string[] PositiveReals = { "Dimtxt", "Dimtfac", "Dimaltf" };
        private static readonly string[] NonZeroReals = { "Dimlfac" };
        private static readonly string[] SizesAboveNought =
        {
            "Dimscale",
            "Dimasz",
            "Dimexo",
            "Dimexe",
            "Dimdle",
            "Dimdli",
            "Dimtsz",
            "Dimrnd",
            "Dimaltrnd",
        };

        /// <summary>AutoCAD 2021's DIMOVERRIDE refusal for a real dimension variable out of bounds, or null when allowed.</summary>
        internal static string DimRealRefusal(string variableName, double value)
        {
            if (Array.IndexOf(PositiveReals, variableName) >= 0 && !(value > 0.0))
            {
                return CadTexts.Get("cmd.common.value-positive-nonzero");
            }

            if (Array.IndexOf(NonZeroReals, variableName) >= 0 && value == 0.0)
            {
                return CadTexts.Get("cmd.common.value-nonzero");
            }

            if (Array.IndexOf(SizesAboveNought, variableName) >= 0 && value < 0.0)
            {
                return CadTexts.Get("cmd.common.value-positive");
            }

            return null;
        }

        /// <summary>The <see cref="CadSystemVariable.RealBound"/> for a real dimension variable's System Variables rule.</summary>
        private static CadSystemVariable.RealBound DimRealBound(string variableName) =>
            Array.IndexOf(PositiveReals, variableName) >= 0 ? CadSystemVariable.RealBound.Positive
            : Array.IndexOf(SizesAboveNought, variableName) >= 0 ? CadSystemVariable.RealBound.NonNegative
            : CadSystemVariable.RealBound.Finite;

        private static IEnumerable<CadPrompt> DimOverride(CadCommandContext c)
        {
            var wanted = new List<KeyValuePair<DxfDimVariable, Func<DxfDatabase, object>>>();
            DxfDimStyleTableRecord current = c.Database.GetDimstyleData();
            bool clear = false;

            while (true)
            {
                yield return wanted.Count == 0
                    ? CadPrompt.ForKeywordOrText(
                        CadTexts.Get("cmd.dim-override.enter-dimension-variable-name-to-override"),
                        new[] { "Clear overrides" },
                        null
                    )
                    : CadPrompt.ForString(CadTexts.Get("cmd.dim-override.enter-dimension-variable-name-to-override-2"));

                if (c.Input.Is("Clear overrides"))
                {
                    clear = true;
                    break;
                }

                if (c.Input.Kind != CadInputKind.Text || c.Input.Text.Trim().Length == 0)
                {
                    break;
                }

                string typed = c.Input.Text.Trim();
                DxfDimVariable variable = OverridableVariable(typed);

                if (variable == null)
                {
                    c.Write(CadTexts.Format("cmd.dim-override.variable-not-found", typed));
                    continue;
                }

                Func<DxfDatabase, object> make = null;

                foreach (CadPrompt prompt in DimValuePrompt(c, variable, current.Get(variable), m => make = m))
                {
                    yield return prompt;
                }

                if (make != null)
                {
                    wanted.RemoveAll(w => string.Equals(w.Key.Name, variable.Name, StringComparison.OrdinalIgnoreCase));
                    wanted.Add(new KeyValuePair<DxfDimVariable, Func<DxfDatabase, object>>(variable, make));
                }
            }

            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            if (clear)
            {
                ChangeStyled(
                    c,
                    "Clear",
                    (entity, document) =>
                    {
                        if (entity is DxfDimension dimension)
                        {
                            bool cleared = false;
                            CadDimAssociation.RefreshTransSpace(document, dimension, () =>
                                cleared = dimension.SetFromStyle()
                            );
                            return cleared;
                        }

                        return entity.SetFromStyle();
                    },
                    c.Selected
                );
                yield break;
            }

            if (wanted.Count == 0)
            {
                yield break;
            }

            // One variable at a time in the order of the groups, as AutoCAD 2021 writes the list of overrides.
            wanted.Sort(
                (a, b) =>
                {
                    int byCode = a.Key.Code.CompareTo(b.Key.Code);
                    return byCode != 0 ? byCode : string.CompareOrdinal(a.Key.Name, b.Key.Name);
                }
            );
            ChangeStyled(
                c,
                string.Join(",", wanted.Select(w => w.Key.Name.ToUpperInvariant())),
                (entity, document) =>
                {
                    foreach (KeyValuePair<DxfDimVariable, Func<DxfDatabase, object>> pair in wanted)
                    {
                        Overridden(entity, pair.Key, pair.Value(document.Database));
                    }

                    return true;
                },
                c.Selected,
                wanted.Exists(w => w.Key.Kind == DxfDimKind.Block)
            );
        }

        private static readonly string[] DimFactors = { "Dimaltf", "Dimlfac", "Dimscale", "Dimtfac", "Dimtvp" };

        /// <summary>The variable a typed name names, letters of either case the same; null for a name DIMOVERRIDE does not know.</summary>
        private static DxfDimVariable OverridableVariable(string typed)
        {
            foreach (DxfDimVariable variable in DxfDimVariable.All)
            {
                if (
                    string.Equals(variable.Name, typed, StringComparison.OrdinalIgnoreCase)
                    && Array.IndexOf(NotOverridable, variable.Name) < 0
                )
                {
                    return variable;
                }
            }

            return null;
        }

        /// <summary>
        /// Asks the new value of a variable, in the words AutoCAD 2021 uses for what it holds, again after an answer it
        /// refuses, and gives <paramref name="made"/> the way to make the value (a block is found, or made, in the drawing the
        /// edit is made in). Enter takes the value shown.
        /// </summary>
        private static IEnumerable<CadPrompt> DimValuePrompt(
            CadCommandContext c,
            DxfDimVariable variable,
            object shown,
            Action<Func<DxfDatabase, object>> made
        )
        {
            string ask = CadTexts.Get("cmd.dim-override.enter-new-value-for-dimension-variable");

            while (true)
            {
                string refusal = null;

                switch (variable.Kind)
                {
                    case DxfDimKind.Real:
                        // The factors stay decimals, to LUPREC places; the others are lengths, in LUNITS too.
                        string offered =
                            Array.IndexOf(DimFactors, variable.Name) >= 0
                                ? CadUnits.Length((double)shown, 2, c.Database.Luprec)
                                : Length(c, (double)shown);
                        yield return CadPrompt.ForDistance(ask, null, null, offered);

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            double value = c.Input.Number;
                            refusal = DimRealRefusal(variable.Name, value);

                            if (refusal == null)
                            {
                                made(d => value);
                            }
                        }
                        else
                        {
                            made(d => shown);
                        }

                        break;

                    case DxfDimKind.Angle:
                        yield return CadPrompt
                            .ForAngle(ask, null, null, Number((double)shown * 180.0 / Math.PI))
                            .Plain();

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            double angle = c.Input.Number;
                            made(d => angle);
                        }
                        else
                        {
                            made(d => shown);
                        }

                        break;

                    case DxfDimKind.Whole:
                        yield return CadPrompt
                            .ForInteger(ask, null, ((int)shown).ToString(CultureInfo.InvariantCulture))
                            .Refusing(CadTexts.Get("cmd.common.requires-integer"));

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            int value = (int)c.Input.Number;

                            if (
                                WholeLimits.TryGetValue(variable.Name, out int[] limits)
                                && (value < limits[0] || value > limits[1])
                            )
                            {
                                refusal = CadTexts.Format(
                                    "cmd.common.requires-integer-between",
                                    limits[0].ToString(CultureInfo.InvariantCulture),
                                    limits[1].ToString(CultureInfo.InvariantCulture)
                                );
                            }
                            else
                            {
                                made(d => ResolveDimWhole(d, variable, value));
                            }
                        }
                        else
                        {
                            made(d => shown);
                        }

                        break;

                    case DxfDimKind.Flag:
                        yield return CadPrompt.ForString(ask, (bool)shown ? "On" : "Off");

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            string text = c.Input.Text.Trim();
                            bool? on =
                                string.Equals(text, "On", StringComparison.OrdinalIgnoreCase) || text == "1" ? true
                                : string.Equals(text, "Off", StringComparison.OrdinalIgnoreCase) || text == "0" ? false
                                : (bool?)null;

                            if (on.HasValue)
                            {
                                made(d => on.Value);
                            }
                            else
                            {
                                refusal = CadTexts.Get("cmd.common.invalid-option");
                            }
                        }
                        else
                        {
                            made(d => shown);
                        }

                        break;

                    case DxfDimKind.Colour:
                        int index = ((DxfColor)shown).ColorIndex;
                        yield return CadPrompt.ForString(
                            ask,
                            index == 0 ? "BYBLOCK"
                                : index == 256 ? "BYLAYER"
                                : index.ToString(CultureInfo.InvariantCulture)
                        );

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            string error = CadPropertyEditor.ParseColor(c.Input.Text.Trim(), out DxfColor color);

                            if (error == null && color != null && !color.IsByColor)
                            {
                                made(d => color);
                            }
                            else
                            {
                                refusal = CadTexts.Get("error.dim-override.requires-an-integer-value-or-option");
                            }
                        }
                        else
                        {
                            made(d => shown);
                        }

                        break;

                    case DxfDimKind.Weight:
                        yield return CadPrompt
                            .ForInteger(ask, null, ((int)(DxfLineWeight)shown).ToString(CultureInfo.InvariantCulture))
                            .Refusing(CadTexts.Get("cmd.common.requires-integer"));

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            int value = (int)c.Input.Number;

                            if (Enum.IsDefined(typeof(DxfLineWeight), value))
                            {
                                DxfLineWeight weight = (DxfLineWeight)value;
                                made(d => weight);
                            }
                            else
                            {
                                refusal = CadTexts.Get("error.dim-override.invalid-lineweight-value");
                            }
                        }
                        else
                        {
                            made(d => shown);
                        }

                        break;

                    case DxfDimKind.Letter:
                        yield return CadPrompt.ForString(ask, ((char)shown).ToString());

                        if (c.Input.Kind == CadInputKind.Text && c.Input.Text.Length > 0)
                        {
                            char letter = c.Input.Text[0];
                            made(d => letter);
                        }
                        else
                        {
                            made(d => shown);
                        }

                        break;

                    case DxfDimKind.Text:
                        yield return CadPrompt.ForString(ask, (string)shown).AllowingSpaces();

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            // A full stop alone takes the text away, as AutoCAD's DIMPOST does.
                            string text = c.Input.Text == "." ? string.Empty : c.Input.Text;
                            made(d => text);
                        }
                        else
                        {
                            made(d => shown);
                        }

                        break;

                    case DxfDimKind.Block:
                        yield return CadPrompt.ForString(ask, CadArrowheads.ListedName(shown as DxfBlockTableRecord));

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            string name = ArrowheadName(c.Database, c.Input.Text.Trim());

                            if (name == null)
                            {
                                refusal = CadTexts.Format("cmd.common.block-not-found", c.Input.Text.Trim());
                            }
                            else
                            {
                                made(d => CadArrowheads.Ensure(d, name));
                            }
                        }
                        else
                        {
                            made(d => shown);
                        }

                        break;

                    default:
                        yield return CadPrompt.ForString(ask, (shown as DxfSymbolTableRecord)?.Name ?? string.Empty);

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            string name = c.Input.Text.Trim();

                            if (c.Database.TextStyleTable.Has(name))
                            {
                                made(d => d.TextStyleTable[name]);
                            }
                            else
                            {
                                refusal = CadTexts.Format("error.dim-override.text-style-not-found", name);
                            }
                        }
                        else
                        {
                            made(d => shown);
                        }

                        break;
                }

                if (refusal == null)
                {
                    yield break;
                }

                c.Write(refusal);
            }
        }

        /// <summary>
        /// The name of the arrowhead a typed answer names, as <see cref="CadArrowheads.Names"/> lists it: AutoCAD's name of the
        /// block (_DOT, ARCHTICK), the name of the list (Dot, Architectural tick), a full stop for none, or the name of a block
        /// the drawing has; null where it names none.
        /// </summary>
        private static string ArrowheadName(DxfDatabase database, string typed)
        {
            if (typed == "." || typed.Length == 0)
            {
                return CadArrowheads.ClosedFilled;
            }

            string bare = typed.TrimStart('_').Replace(" ", string.Empty);

            foreach (string name in CadArrowheads.Names)
            {
                string block = CadArrowheads.BlockOf(name);

                if (
                    string.Equals(name.Replace(" ", string.Empty), bare, StringComparison.OrdinalIgnoreCase)
                    || (
                        block.Length > 0
                        && string.Equals(block.TrimStart('_'), bare, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    return name;
                }
            }

            return database.BlockTable.Has(typed) ? typed : null;
        }

        /// <summary>Sets a variable as an override on a dimension, a leader or a feature control frame, as its own SetDimstyleData writes one.</summary>
        private static void Overridden(DxfEntity entity, DxfDimVariable variable, object value)
        {
            switch (entity)
            {
                case DxfDimension dimension:
                {
                    DxfDimStyleTableRecord data = dimension.GetDimstyleData();
                    data.Keep(variable, value);
                    dimension.SetDimstyleData(data);
                    break;
                }

                case DxfLeader leader:
                {
                    DxfDimStyleTableRecord data = leader.GetDimstyleData();
                    data.Keep(variable, value);
                    leader.SetDimstyleData(data);
                    break;
                }

                case DxfTolerance frame:
                {
                    DxfDimStyleTableRecord data = frame.GetDimstyleData();
                    data.Keep(variable, value);
                    frame.SetDimstyleData(data);
                    break;
                }
            }
        }

        /// <summary>
        /// Changes the dimension style overrides of the objects selected as one edit: the dimensions, leaders and feature control
        /// frames among them, those whose owner refuses left out with the owner's words, each dimension drawn anew.
        /// </summary>
        private static void ChangeStyled(
            CadCommandContext c,
            string value,
            Func<DxfEntity, CadDocument, bool> change,
            IReadOnlyList<string> handles = null,
            bool makesBlock = false
        )
        {
            const string property = "Dimension style overrides"; // not translated: the name of an edit, read by programs
            var targets = new List<DxfEntity>();

            foreach (string handle in handles ?? c.Input.Handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (!(entity is DxfDimension || entity is DxfLeader || entity is DxfTolerance))
                {
                    continue;
                }

                var record = new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, property);

                if (!c.Document.EditGate.Allows(c.Document, entity, record, out string reason))
                {
                    c.Write(
                        reason
                            ?? CadTexts.Format(
                                "cmd.dim-override.the-may-not-be-changed",
                                CadDocument.KindName(entity),
                                handle
                            )
                    );
                    continue;
                }

                targets.Add(entity);
            }

            if (targets.Count == 0)
            {
                return;
            }

            var planned = targets
                .Select(t => new CadEditRecord(CadEditRecordKind.PropertyChanged, t.Handle, property, null, value))
                .ToList();
            string refused = null;
            CadEditResult result = c.Apply(planned, s =>
            {
                var shares = new CadPictureShares(s.Database);
                List<DxfBlockTableRecord> blocks = makesBlock ? s.Database.BlockTable.ToList() : null;

                foreach (CadEditRecord record in planned)
                {
                    if (s.IsHandled(record.Handle))
                    {
                        continue;
                    }

                    DxfEntity entity = s.Document.FindEntity(record.Handle);

                    if (entity is DxfDimension dimension)
                    {
                        OwnPicture(s.Database, dimension, shares: shares);
                    }

                    try
                    {
                        change(entity, s.Document);
                    }
                    catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
                    {
                        refused = e.Message;
                        throw;
                    }

                    if (entity is DxfDimension changed)
                    {
                        Redraw(changed);
                    }
                }

                // An arrowhead block made by the override is drawn by an INSERT that named it before, as nothing.
                CadDimStyleEditor.RedrawsWhereMadeBlockIsNamed(s, planned[0], blocks);
            });

            if (!result.Succeeded)
            {
                c.Write(refused ?? result.Message);
            }
        }
    }
}
