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
            "Zeroes not suppressed.",
            "Suppress leading zeroes.",
            "Suppress trailing zeroes.",
            "Suppress leading zeroes. Suppress trailing zeroes.",
        };

        private static readonly Dictionary<string, string[]> Enumerations = new Dictionary<string, string[]>
        {
            { "Dimatfit", new[] { "Both text and arrows", "Arrows", "Text", "Either text or arrows" } },
            { "Dimaunit", new[] { "Decimal degrees", "Degrees/Minutes/Seconds", "Gradians", "Radians" } },
            { "Dimazin", AngleZeroes },
            { "Dimfrac", new[] { "Horizontal", "Diagonal", "Not stacked" } },
            { "Dimjust", new[] { "Centered", "At Ext Line 1", "At Ext Line 2", "Over Ext Line 1", "Over Ext Line 2" } },
            { "Dimtad", new[] { "Centered", "Above", "Outside", "JIS", string.Empty } },
            {
                "Dimtmove",
                new[] { "Beside dimension", "Over dimension, with a leader", "Over dimension, without a leader" }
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
                    "Architectural (stacked)",
                    "Fractional (stacked)",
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
                    return "Type: ["
                        + (
                            size > Values.EqualPoint ? "Mark"
                            : size < -Values.EqualPoint ? "Line"
                            : "None"
                        )
                        + "] Size:["
                        + size.ToString("0.0000", CultureInfo.InvariantCulture)
                        + "]";
                case "Dimpost":
                    string post = value as string ?? string.Empty;
                    return Affixes(post, "<>")
                        + " Alternate unit placement:["
                        + (post.Contains("\\X") ? "below" : "after")
                        + "]";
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

        // DIMZIN and its like: AutoCAD words only these values; 1, 5 and the rest read as nothing suppressed.
        private static string Zeroes(int value)
        {
            switch (value)
            {
                case 0:
                    return "Suppress zero feet. Suppress zero inches.";
                case 2:
                    return "Suppress zero inches.";
                case 3:
                    return "Suppress zero feet.";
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
            return "Prefix: [" + prefix + "] Suffix: [" + suffix + "] ";
        }
    }
}
