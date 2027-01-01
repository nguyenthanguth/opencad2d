using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The dimension variables as system variables, each typed alone at the command line or set by SETVAR as AutoCAD's: DIMASZ
    /// asks "Enter new value for DIMASZ &lt;2.5000&gt;:", DIMSAH takes ON or OFF, DIMBLK1 "Enter new value for DIMBLK1, or . for
    /// default &lt;""&gt;:" and takes the name of an arrowhead, DIMTXSTY a text style of the drawing. They are the variables of
    /// the header that new dimensions take (<see cref="DxfDatabase.GetDimstyleData"/>), a change one step of undo, and the ones
    /// that differ from the current style are its overrides, which -DIMSTYLE Save keeps as a style. DIMSCALE is among them but
    /// is registered with the dimensions and text.
    /// </summary>
    internal static partial class CadCommands
    {
        // The whole numbers of two variables WholeLimits (DIMOVERRIDE's own table) does not hold: the background of the text
        // (none, the drawing's colour, a colour) and the symbol of an arc length (before, above, none).
        private static readonly Dictionary<string, int[]> DimMoreWholeLimits = new Dictionary<string, int[]>(
            StringComparer.Ordinal
        )
        {
            ["Dimtfill"] = new[] { 0, 2 },
            ["Dimarcsym"] = new[] { 0, 2 },
        };

        // The sub-units, which AutoCAD 2021 has as no command and no variable ("Unknown command \"DIMMZF\"", and getvar gives
        // nil): they are the style's and the dimension's own, and are not typed. Nor is DIMTALN, which the list of all the
        // variables does not hold.
        private static readonly HashSet<string> NotTyped = new HashSet<string>(StringComparer.Ordinal)
        {
            "Dimaltmzf",
            "Dimaltmzs",
            "Dimmzf",
            "Dimmzs",
        };

        private static void AddDimVariablesTo(CadCommandRegistry registry)
        {
            foreach (DxfDimVariable variable in DxfDimVariable.All)
            {
                // DIMSCALE is kept with the dimensions and text, which register it after these.
                if (variable.Name != "Dimscale" && !NotTyped.Contains(variable.Name))
                {
                    registry.AddVariable(DimVariable(variable));
                }
            }
        }

        /// <summary>The name AutoCAD gives the variable: DIMASZ for Dimasz, but DIMFXL for the fixed length and DIMFXLON for whether it is on.</summary>
        private static string DimVariableName(DxfDimVariable variable) =>
            variable.Name == "Dimfxlen" ? "DIMFXL"
            : variable.Name == "DimfxlenOn" ? "DIMFXLON"
            : variable.Name.ToUpperInvariant();

        /// <summary>
        /// Resolves a whole dimension variable value before storing it: AutoCAD 2021 converts <c>DIMADEC = -1</c>
        /// immediately to the drawing's current <c>DIMDEC</c> (so later <c>DIMDEC</c> changes do not alter <c>DIMADEC</c>).
        /// </summary>
        private static int ResolveDimWhole(DxfDatabase database, DxfDimVariable variable, int value) =>
            value == -1 && string.Equals(variable.Name, "Dimadec", StringComparison.Ordinal) ? database.Dimdec : value;

        private static CadSystemVariable DimVariable(DxfDimVariable variable)
        {
            string name = DimVariableName(variable);

            switch (variable.Kind)
            {
                case DxfDimKind.Real:
                    return CadSystemVariable.Number(
                        name,
                        true,
                        DimRealBound(variable.Name),
                        false,
                        s => (double)DimValue(s, variable),
                        (c, v) => DimSet(c.Database, variable, v),
                        check: v =>
                            DimRealRefusal(variable.Name, v) == null
                                ? null
                                : CadTexts.Format("cmd.common.cannot-set", name)
                    );
                case DxfDimKind.Angle:
                    CadSystemVariable angle = CadSystemVariable.Angle(
                        name,
                        true,
                        s => (double)DimValue(s, variable),
                        (c, v) => DimSet(c.Database, variable, v),
                        null,
                        true,
                        v =>
                            string.Equals(variable.Name, "Dimjogang", StringComparison.Ordinal)
                            && (v < 5.0 * Math.PI / 180.0 - 1E-9 || v > Math.PI / 2.0 + 1E-9)
                                ? CadTexts.Format("cmd.common.cannot-set", name)
                                : null
                    );
                    // setvar refuses DIMJOGANG 100 as it is, and does not take it for 100 less whole turns.
                    return angle.TakingAnglesAsGiven();
                case DxfDimKind.Whole:
                    int[] limits =
                        WholeLimits.TryGetValue(variable.Name, out int[] known) ? known
                        : DimMoreWholeLimits.TryGetValue(variable.Name, out int[] more) ? more
                        : new[] { 0, short.MaxValue };
                    return CadSystemVariable.Whole(
                        name,
                        true,
                        limits[0],
                        limits[1],
                        s => (int)DimValue(s, variable),
                        (c, v) => DimSet(c.Database, variable, ResolveDimWhole(c.Database, variable, v)),
                        null,
                        (c, v) => DimRefused(name, variable, v)
                    );
                case DxfDimKind.Flag:
                    return CadSystemVariable.Switch(
                        name,
                        true,
                        s => (bool)DimValue(s, variable),
                        (c, v) => DimSet(c.Database, variable, v),
                        null
                    );
                case DxfDimKind.Colour:
                    return CadSystemVariable.Whole(
                        name,
                        true,
                        0,
                        256,
                        s => ((DxfColor)DimValue(s, variable)).ColorIndex,
                        (c, v) => DimSet(c.Database, variable, DxfColor.OfIndex(v))
                    );
                case DxfDimKind.Weight:
                    return CadSystemVariable.Whole(
                        name,
                        true,
                        -3,
                        211,
                        s => (int)(DxfLineWeight)DimValue(s, variable),
                        (c, v) => DimSet(c.Database, variable, (DxfLineWeight)v),
                        null,
                        LineweightRefused
                    );
                case DxfDimKind.Letter:
                    return CadSystemVariable.Text(
                        name,
                        true,
                        s => ((char)DimValue(s, variable)).ToString(),
                        (c, typed) =>
                            typed.Length == 1
                                ? DimChange(c, name, variable, typed, d => typed[0])
                                : CadTexts.Format("cmd.common.cannot-set", name)
                    );
                case DxfDimKind.Text:
                    return CadSystemVariable
                        .Optional(
                            name,
                            CadTexts.Get("cmd.dim-variables.none"),
                            s => (string)DimValue(s, variable),
                            (c, typed) => DimChange(c, name, variable, typed, d => typed),
                            true
                        )
                        .AllowingSpaces();
                case DxfDimKind.Block:
                    return CadSystemVariable.Optional(
                        name,
                        CadTexts.Get("cmd.dim-variables.default"),
                        s => DimArrowName(DimValue(s, variable) as DxfBlockTableRecord),
                        (c, typed) =>
                        {
                            string arrow = ArrowheadName(c.Database, typed);

                            if (arrow == null)
                            {
                                return CadTexts.Format("cmd.common.block-not-found", typed);
                            }

                            string builtIn = CadArrowheads.BlockOf(arrow);
                            string shown =
                                builtIn != null ? builtIn.TrimStart('_')
                                : c.Database.BlockTable.Has(arrow) ? c.Database.BlockTable[arrow].Name
                                : arrow;
                            return DimChange(c, name, variable, shown, d => CadArrowheads.Ensure(d, arrow));
                        },
                        true,
                        true
                    );
                case DxfDimKind.Linetype:
                    return CadSystemVariable.Optional(
                        name,
                        CadTexts.Get("cmd.dim-variables.default"),
                        s => (DimValue(s, variable) as DxfSymbolTableRecord)?.Name ?? string.Empty,
                        (c, typed) =>
                        {
                            string found =
                                typed.Length == 0
                                    ? string.Empty
                                    : c
                                        .Database.LinetypeTable.Select(r => r.Name)
                                        .FirstOrDefault(n =>
                                            string.Equals(n, typed, StringComparison.OrdinalIgnoreCase)
                                        );

                            return found == null
                                ? CadTexts.Format("cmd.dim-variables.linetype-not-found", typed)
                                : DimChange(c, name, variable, found, d =>
                                    found.Length == 0 ? null : d.LinetypeTable[found]
                                );
                        },
                        true
                    );
                default:
                    return CadSystemVariable.Text(
                        name,
                        true,
                        s => (DimValue(s, variable) as DxfSymbolTableRecord)?.Name ?? string.Empty,
                        (c, typed) =>
                        {
                            string found = c
                                .Database.TextStyleTable.Select(r => r.Name)
                                .FirstOrDefault(n => string.Equals(n, typed, StringComparison.OrdinalIgnoreCase));

                            return found == null ? CadTexts.Format("cmd.common.text-style-not-found", typed)
                                : c.Database.TextStyleTable[found].IsDependent ? RefuseInvalidValue(c, name)
                                : DimChange(c, name, variable, found, d => d.TextStyleTable[found]);
                        }
                    );
            }
        }

        /// <summary>The value of a dimension variable the drawing's header gives new dimensions.</summary>
        private static object DimValue(CadCommandSession session, DxfDimVariable variable) =>
            session.Document.Database.GetDimstyleData().Get(variable);

        /// <summary>Writes a value of a dimension variable into the header, as the dimension style data it makes up.</summary>
        private static void DimSet(DxfDatabase database, DxfDimVariable variable, object value)
        {
            DxfDimStyleTableRecord data = database.GetDimstyleData();
            data.Keep(variable, value);
            database.SetDimstyleData(data);
        }

        /// <summary>Why the header would not take a whole number the variable's own range let by (DIMAUNIT 4), or null.</summary>
        private static string DimRefused(string name, DxfDimVariable variable, int value)
        {
            try
            {
                DxfDatabase.CheckDimRange(variable, value, nameof(value));
                return null;
            }
            catch (ArgumentOutOfRangeException)
            {
                return CadTexts.Format("cmd.common.cannot-set", name);
            }
        }

        /// <summary>
        /// Makes a value of a variable of a text, a block, a linetype or a text style as one step of undo, the value made inside
        /// the edit, where the drawing may be given a block; gives null, or the reason the edit failed.
        /// </summary>
        private static string DimChange(
            CadCommandContext c,
            string name,
            DxfDimVariable variable,
            string shown,
            Func<DxfDatabase, object> make
        )
        {
            object old = DimValue(c.Session, variable);
            string before =
                old is DxfBlockTableRecord block ? DimArrowName(block)
                : old is DxfSymbolTableRecord record ? record.Name
                : old?.ToString() ?? string.Empty;

            // The value it has already changes nothing, and is no step of undo.
            if (string.Equals(before, shown, StringComparison.Ordinal))
            {
                return null;
            }

            var written = new CadEditRecord(CadEditRecordKind.SettingChanged, null, "$" + name, before, shown);
            CadEditResult result = c.Apply(new[] { written }, s =>
            {
                // An arrowhead block made by the value is drawn by an INSERT that named it before, as nothing: all is drawn again.
                List<DxfBlockTableRecord> blocks =
                    variable.Kind == DxfDimKind.Block ? s.Database.BlockTable.ToList() : null;
                object value = make(s.Database);

                if (!variable.SameValue(old, value))
                {
                    DimSet(s.Database, variable, value);
                }

                if (blocks != null)
                {
                    CadDimStyleEditor.RedrawsWhereMadeBlockIsNamed(s, written, blocks);
                }
            });

            return result.Succeeded ? null : result.Message;
        }

        /// <summary>The name a variable of an arrowhead shows: nothing for AutoCAD's own closed filled one, else its block's name without the underscore.</summary>
        private static string DimArrowName(DxfBlockTableRecord block) =>
            block == null ? string.Empty : CadArrowheads.ListedName(block);
    }
}
