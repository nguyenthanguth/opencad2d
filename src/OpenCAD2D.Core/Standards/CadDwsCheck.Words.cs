using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    // The words AutoCAD 2021's dimension style plug-in gives the value of a variable.
    public static partial class CadDwsCheck
    {
        private static readonly string[] AngleZeroes =
        {
            CadTexts.Get("cmd.dws-check.zeroes-not-suppressed"),
            CadTexts.Get("cmd.dws-check.suppress-leading-zeroes"),
            CadTexts.Get("cmd.dws-check.suppress-trailing-zeroes"),
            CadTexts.Get("cmd.dws-check.suppress-leading-zeroes-suppress-trailing-zeroes"),
        };

        private static readonly Dictionary<string, string[]> Enumerations = new Dictionary<string, string[]>
        {
            {
                "Dimatfit",
                new[]
                {
                    CadTexts.Get("cmd.dws-check.both-text-and-arrows"),
                    "Arrows",
                    "Text",
                    CadTexts.Get("cmd.dws-check.either-text-or-arrows"),
                }
            },
            {
                "Dimaunit",
                new[]
                {
                    CadTexts.Get("cmd.dws-check.decimal-degrees"),
                    "Degrees/Minutes/Seconds",
                    "Gradians",
                    "Radians",
                }
            },
            { "Dimazin", AngleZeroes },
            { "Dimfrac", new[] { "Horizontal", "Diagonal", CadTexts.Get("cmd.dws-check.not-stacked") } },
            {
                "Dimjust",
                new[]
                {
                    "Centered",
                    CadTexts.Get("cmd.dws-check.at-ext-line-1"),
                    CadTexts.Get("cmd.dws-check.at-ext-line-2"),
                    CadTexts.Get("cmd.dws-check.over-ext-line-1"),
                    CadTexts.Get("cmd.dws-check.over-ext-line-2"),
                }
            },
            { "Dimtad", new[] { "Centered", "Above", "Outside", "JIS", string.Empty } },
            {
                "Dimtmove",
                new[]
                {
                    CadTexts.Get("cmd.dws-check.beside-dimension"),
                    CadTexts.Get("cmd.dws-check.over-dimension-with-a-leader"),
                    CadTexts.Get("cmd.dws-check.over-dimension-without-a-leader"),
                }
            },
            { "Dimtolj", new[] { "Bottom", "Middle", "Top" } },
            // DIMLUNIT from 1.
            {
                "Dimlunit",
                new[] { null, "Scientific", "Decimal", "Engineering", "Architectural", "Fractional", "Desktop" }
            },
            {
                "Dimaltu",
                new[]
                {
                    null,
                    "Scientific",
                    "Decimal",
                    "Engineering",
                    CadTexts.Get("cmd.dws-check.architectural-stacked"),
                    CadTexts.Get("cmd.dws-check.fractional-stacked"),
                    "Architectural",
                    "Fractional",
                    "Desktop",
                }
            },
        };

        /// <summary>
        /// The value of a variable of a style as AutoCAD writes it: a precision as a sample in the style's units (4 places of
        /// decimal units are 0.0000, of architectural ones 1/16"), an enumeration by its words.
        /// </summary>
        private static string DimensionText(string name, object value, IDictionary<string, object> style)
        {
            switch (value)
            {
                case bool flag:
                    return flag ? "On" : "Off";
                case DxfColor color:
                    return ColorText(color);
                case DxfLineWeight weight:
                    return WeightText(weight);
            }

            if (Enumerations.TryGetValue(name, out string[] words))
            {
                int at = Whole(value);
                return at >= 0 && at < words.Length && words[at] != null ? words[at] : CadDimStyleEditor.Text(value);
            }

            switch (name)
            {
                case "Dimzin":
                case "Dimtzin":
                case "Dimaltz":
                case "Dimalttz":
                    return Zeroes(Whole(value));
                case "Dimdec":
                case "Dimtdec":
                    return Sample(Whole(Held(style, "Dimlunit", 2)), Whole(value));
                case "Dimaltd":
                case "Dimalttd":
                    return Sample(Alternate(Whole(Held(style, "Dimaltu", 2))), Whole(value));
                case "Dimadec":
                    int places = Whole(value);
                    return AngleSample(
                        Whole(Held(style, "Dimaunit", 0)),
                        places < 0 ? Whole(Held(style, "Dimdec", 4)) : places
                    );
                case "Dimcen":
                    double size = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                    return CadTexts.Format(
                        "cmd.dws-check.type-size",
                        Bracketed(
                            size > Values.EqualPoint ? CadTexts.Get("cmd.dws-check.mark")
                            : size < -Values.EqualPoint ? CadTexts.Get("cmd.dws-check.line")
                            : CadTexts.Get("cmd.dws-check.none")
                        ),
                        Bracketed(size.ToString("0.0000", CultureInfo.InvariantCulture))
                    );
                case "Dimpost":
                    string post = value as string ?? string.Empty;
                    return CadTexts.Format(
                        "cmd.dws-check.alternate-unit-placement",
                        Affixes(post, "<>"),
                        Bracketed(
                            post.Contains("\\X")
                                ? CadTexts.Get("cmd.dws-check.below")
                                : CadTexts.Get("cmd.dws-check.after")
                        )
                    );
                case "Dimapost":
                    return Affixes(value as string ?? string.Empty, "[]");
            }

            return value is double number
                ? number.ToString("G6", CultureInfo.InvariantCulture).Replace('E', 'e')
                : CadDimStyleEditor.Text(value);
        }

        private static object Held(IDictionary<string, object> style, string name, int fallback) =>
            style.TryGetValue(name, out object value) && value != null ? value : fallback;

        private static int Whole(object value) =>
            value is IConvertible ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : -1;

        // A value in AutoCAD's square brackets, which are no keywords and so stand outside the language files.
        private static string Bracketed(string value) => CadTexts.Join("[", value, "]");

        // DIMZIN and its like: AutoCAD words only these values; 1, 5 and the rest read as nothing suppressed.
        private static string Zeroes(int value)
        {
            switch (value)
            {
                case 0:
                    return CadTexts.Get("cmd.dws-check.suppress-zero-feet-suppress-zero-inches");
                case 2:
                    return CadTexts.Get("cmd.dws-check.suppress-zero-inches");
                case 3:
                    return CadTexts.Get("cmd.dws-check.suppress-zero-feet");
                case 4:
                    return AngleZeroes[1];
                case 8:
                    return AngleZeroes[2];
                case 12:
                    return AngleZeroes[3];
                default:
                    return AngleZeroes[0];
            }
        }

        private static string Places(int count) => count > 0 ? "0." + new string('0', count) : "0";

        // A precision in linear units, numbered as DIMLUNIT.
        private static string Sample(int units, int places)
        {
            int count = Math.Max(0, Math.Min(places, 8));
            string fraction = "1/" + (1 << count).ToString(CultureInfo.InvariantCulture);

            switch (units)
            {
                case 1:
                    return Places(count) + "E+01";
                case 3:
                    return "0'-" + Places(count) + "\"";
                case 4:
                    return count == 0 ? "0'-0\"" : fraction + "\"";
                case 5:
                    return count == 0 ? "0" : fraction;
                case 6:
                    return "0\"";
                default:
                    return Places(count);
            }
        }

        // DIMALTU counts the stacked and plain forms apart: 6 is architectural as 4, 7 fractional as 5, 8 desktop.
        private static int Alternate(int units) =>
            units == 6 ? 4
            : units == 7 ? 5
            : units == 8 ? 6
            : units;

        private static string AngleSample(int units, int places)
        {
            int count = Math.Max(0, Math.Min(places, 8));

            switch (units)
            {
                case 1:
                    return count == 0 ? "0d"
                        : count <= 2 ? "0d0'"
                        : count <= 4 ? "0d0'0\""
                        : "0d0'" + Places(count - 4) + "\"";
                case 2:
                    return Places(count) + "g";
                case 3:
                    return Places(count) + "r";
                default:
                    return Places(count);
            }
        }

        // "Prefix: [a] Suffix: [b] " of DIMPOST a<>b; a text of no placeholder is a suffix.
        private static string Affixes(string text, string placeholder)
        {
            int at = text.IndexOf(placeholder, StringComparison.Ordinal);
            // A placeholder that begins the text is not taken for one, as AutoCAD has it: <> mm is a suffix whole.
            string prefix = at <= 0 ? string.Empty : text.Substring(0, at);
            string suffix = at <= 0 ? text : text.Substring(at + placeholder.Length);
            return CadTexts.Join(
                CadTexts.Format("cmd.dws-check.prefix-suffix", Bracketed(prefix), Bracketed(suffix)),
                " "
            );
        }
    }
}
