using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>
    /// What AutoCAD 2021's <c>setvar</c> makes of the whole numbers SETVAR refuses typed, by variable (measured in
    /// accoreconsole, 2026-12-27, with -32768 to 32767): <c>(setvar "GRIDMODE" 2)</c> turns the grid on where SETVAR says
    /// "Requires 0 or 1 only.", <c>(setvar "DRAGMODE" 5)</c> is taken and changes nothing. A variable not listed takes from
    /// <c>setvar</c> what SETVAR takes.
    /// </summary>
    internal static class CadLispValues
    {
        /// <summary>False where <paramref name="given"/> is refused; else what is kept, null to keep the value there is.</summary>
        internal delegate bool Rule(int given, out int? kept);

        // Any value but 0 is 1.
        private static readonly Rule Bit = (int given, out int? kept) =>
        {
            kept = given == 0 ? 0 : 1;
            return Short(given);
        };

        // Any value is kept as given.
        private static readonly Rule Any = (int given, out int? kept) =>
        {
            kept = given;
            return Short(given);
        };

        /// <summary>The rules, by the name of the variable.</summary>
        internal static readonly IReadOnlyDictionary<string, Rule> Rules = Build();

        private static bool Short(int value) => value >= short.MinValue && value <= short.MaxValue;

        // A value out of the range is taken and left aside.
        private static Rule Within(int least, int most) =>
            (int given, out int? kept) =>
            {
                kept = given >= least && given <= most ? given : (int?)null;
                return Short(given);
            };

        private static Dictionary<string, Rule> Build()
        {
            var rules = new Dictionary<string, Rule>(StringComparer.OrdinalIgnoreCase)
            {
                ["DELOBJ"] = Within(-3, 3),
                ["DRAGMODE"] = Within(0, 2),
                // HPOBJWARNING keeps a number's size, -5 as 5, and refuses 0.
                ["HPOBJWARNING"] = (int given, out int? kept) =>
                {
                    kept = Math.Abs(Math.Max(given, -32768));
                    return given != 0 && Short(given);
                },
                // OLEFRAME keeps the low byte: -1 is 255, 1000 is 232.
                ["OLEFRAME"] = (int given, out int? kept) =>
                {
                    kept = given & 0xFF;
                    return Short(given);
                },
                // MATCHMODE takes 32768 and above alone.
                ["MATCHMODE"] = (int given, out int? kept) =>
                {
                    kept = given;
                    return given >= 32768;
                },
            };

            foreach (
                string name in new[]
                {
                    "BLIPMODE",
                    "BVMODE",
                    "DIMLIM",
                    "DIMTOL",
                    "GRIDMODE",
                    "HPANNOTATIVE",
                    "HPASSOC",
                    "HPBOUNDRETAIN",
                    "SNAPSTYL",
                    "TILEMODE",
                    "UCSFOLLOW",
                }
            )
            {
                rules.Add(name, Bit);
            }

            foreach (
                string name in new[]
                {
                    "ANNOAUTOSCALE",
                    "CONSTRAINTNAMEFORMAT",
                    "CONSTRAINTSOLVEMODE",
                    "DYNCONSTRAINTMODE",
                    "DYNPICOORDS",
                    "DYNPIFORMAT",
                    "DYNPIVIS",
                    "DYNTOOLTIPS",
                    "GRIPS",
                    "LAYOUTREGENCTL",
                    "MTEXTCOLUMN",
                    "SNAPMODE",
                }
            )
            {
                rules.Add(name, Any);
            }

            return rules;
        }
    }
}
