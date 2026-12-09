using System;
using System.Collections.Generic;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The table <c>cvunit</c> converts by, of our own: lengths (mm, cm, m, km, inch, foot, yard, mile), angles (degree,
    /// radian, grad), areas and volumes (a length with "square" or "cubic" before it), masses (g, kg, lb), times (second,
    /// minute, hour, day) and temperatures (kelvin, celsius, rankine, fahrenheit), each by its name or its short form in letters
    /// of either case. A unit is a factor to the base of its kind (millimetre, radian, square millimetre, cubic millimetre,
    /// gram, second), so 1 inch is 25.4 and 90 degrees are 1.5708 radians. A temperature is also an offset, as in AutoCAD's
    /// acad.unt, whose own factors and offsets are used: the value times the factor plus the offset is the value in the base,
    /// so 100 celsius is 212.0 fahrenheit (to the 9 places AutoCAD gives, 211.9999999920584 where it writes 15) and 0 kelvin
    /// is -459.67 fahrenheit. A name that is not in the table, or two units of different kinds, give no conversion.
    /// </summary>
    internal static class LispUnitTable
    {
        private enum UnitKind
        {
            Length,
            Angle,
            Area,
            Volume,
            Mass,
            Time,
            Temperature,
        }

        private readonly struct Unit
        {
            internal Unit(UnitKind kind, double factor, double offset = 0.0)
            {
                Kind = kind;
                Factor = factor;
                Offset = offset;
            }

            internal UnitKind Kind { get; }

            internal double Factor { get; }

            /// <summary>What is added to the value times the factor to get the value in the base: nought for all but the temperatures that do not start at the base's zero.</summary>
            internal double Offset { get; }
        }

        private static readonly Dictionary<string, Unit> Units = Build();

        /// <summary>
        /// Converts a value from one unit to another.
        /// </summary>
        /// <param name="value">The value, in <paramref name="from"/>.</param>
        /// <param name="from">The unit it is in: "inch", "in", "square foot", "degree".</param>
        /// <param name="to">The unit wanted.</param>
        /// <param name="result">The value in <paramref name="to"/>; nought where there is none.</param>
        /// <returns>False where a unit is not in the table or the two units are of different kinds.</returns>
        internal static bool TryConvert(double value, string from, string to, out double result)
        {
            result = 0.0;

            if (!Units.TryGetValue(Normal(from), out Unit source) || !Units.TryGetValue(Normal(to), out Unit target))
            {
                return false;
            }

            if (source.Kind != target.Kind)
            {
                return false;
            }

            // The units with no offset are converted as they always were, down to the sign of a nought;
            // fall back to dividing the factors first when multiplying first overflows to infinity.
            if (source.Offset == 0.0 && target.Offset == 0.0)
            {
                double scaled = value * source.Factor / target.Factor;
                result =
                    double.IsInfinity(scaled) && !double.IsInfinity(value)
                        ? (source.Factor == target.Factor ? value : value * (source.Factor / target.Factor))
                        : scaled;
            }
            else
            {
                result = (value * source.Factor + source.Offset - target.Offset) / target.Factor;
            }
            return true;
        }

        private static string Normal(string name) => (name ?? string.Empty).Trim().ToLowerInvariant();

        private static Dictionary<string, Unit> Build()
        {
            var units = new Dictionary<string, Unit>(StringComparer.Ordinal);

            // Lengths, in millimetres; each with its square and its cube (following AutoCAD's acad.unt, where
            // underscore names use sq_/cu_ for singular forms and square_/cubic_ for plural/invariant forms).
            var lengths = new (string[] Names, string[] SqCu, string[] SquareCubic, double Millimetres)[]
            {
                (
                    new[] { "mm", "mms", "millimeter", "millimeters", "millimetre", "millimetres" },
                    new[] { "mm", "millimeter", "millimetre" },
                    new[] { "mms", "millimeters", "millimetres" },
                    1.0
                ),
                (
                    new[] { "cm", "cms", "centimeter", "centimeters", "centimetre", "centimetres" },
                    new[] { "cm", "centimeter", "centimetre" },
                    new[] { "cms", "centimeters", "centimetres" },
                    10.0
                ),
                (new[] { "dm", "decimeter", "decimeters", "decimetre", "decimetres" }, null, null, 100.0),
                (
                    new[] { "m", "meter", "meters", "metre", "metres" },
                    new[] { "m", "meter", "metre" },
                    new[] { "m", "meters", "metres" },
                    1000.0
                ),
                (
                    new[] { "km", "kilometer", "kilometers", "kilometre", "kilometres" },
                    new[] { "km", "kilometer", "kilometre" },
                    new[] { "km", "kilometers", "kilometres" },
                    1000000.0
                ),
                (new[] { "micron", "microns" }, null, null, 0.001),
                (
                    new[]
                    {
                        "nm",
                        "nms",
                        "nanometer",
                        "nanometers",
                        "nanometre",
                        "nanometres",
                        "millimicron",
                        "millimicrons",
                    },
                    null,
                    null,
                    1E-6
                ),
                (new[] { "angstrom", "angstroms" }, null, null, 1E-7),
                (new[] { "microinch", "microinches" }, null, null, 2.54E-5),
                (new[] { "mil", "mils" }, null, null, 0.0254),
                (new[] { "in", "ins", "inch", "inches" }, new[] { "in", "inch" }, new[] { "ins", "inches" }, 25.4),
                (new[] { "ft", "foot", "feet" }, new[] { "ft", "foot" }, new[] { "ft", "feet" }, 304.8),
                (new[] { "survey_foot", "survey_feet" }, null, null, 304.8006096),
                (new[] { "yd", "yard", "yards" }, new[] { "yd", "yard" }, new[] { "yds", "yards" }, 914.4),
                (new[] { "mi", "mile", "miles", "mile_statute" }, null, null, 1609344.0),
            };

            foreach ((string[] names, string[] sqCu, string[] squareCubic, double millimetres) in lengths)
            {
                double area = millimetres * millimetres;
                double volume = area * millimetres;

                foreach (string name in names)
                {
                    units[name] = new Unit(UnitKind.Length, millimetres);
                    units["square " + name] = new Unit(UnitKind.Area, area);
                    units["sq " + name] = new Unit(UnitKind.Area, area);
                    units["cubic " + name] = new Unit(UnitKind.Volume, volume);
                    units["cu " + name] = new Unit(UnitKind.Volume, volume);
                }

                if (sqCu != null)
                {
                    foreach (string name in sqCu)
                    {
                        units["sq_" + name] = new Unit(UnitKind.Area, area);
                        units["cu_" + name] = new Unit(UnitKind.Volume, volume);
                    }
                }

                if (squareCubic != null)
                {
                    foreach (string name in squareCubic)
                    {
                        units["square_" + name] = new Unit(UnitKind.Area, area);
                        units["cubic_" + name] = new Unit(UnitKind.Volume, volume);
                    }
                }
            }

            // Quote aliases for inch and foot from acad.unt (not squared/cubed with spaces).
            Add(units, UnitKind.Length, 25.4, "\"");
            Add(units, UnitKind.Length, 304.8, "'");

            // Additional area units from acad.unt (in square millimetres).
            Add(units, UnitKind.Area, 43560.0 * 304.8 * 304.8, "acre", "acres");
            Add(units, UnitKind.Area, 100.0 * 1E6, "are", "ares");
            Add(units, UnitKind.Area, 1E6, "centare", "centares");
            Add(units, UnitKind.Area, 10000.0 * 1E6, "hectare", "hectares");
            Add(units, UnitKind.Area, 2589988.096 * 1E6, "section", "sections");
            Add(units, UnitKind.Area, 93239571.456 * 1E6, "township", "townships");

            // Additional volume units from acad.unt (in cubic millimetres).
            Add(units, UnitKind.Volume, 1000.0, "cc", "ml", "milliliter", "milliliters");
            Add(units, UnitKind.Volume, 10000.0, "cl", "centiliter", "centiliters");
            Add(units, UnitKind.Volume, 1E6, "liter", "liters");
            Add(units, UnitKind.Volume, 1E7, "dal", "dekaliter", "dekaliters");
            Add(units, UnitKind.Volume, 1E8, "hectoliter", "hectoliters");
            Add(units, UnitKind.Volume, 1.000028E9, "kiloliter", "kiloliters");
            Add(units, UnitKind.Volume, 0.0037854118 * 1E9, "gal", "gallon", "gallons");
            Add(units, UnitKind.Volume, 0.9463264 * 1E6, "qt", "quart", "quarts", "fluid_quart", "fluid_quarts");
            Add(units, UnitKind.Volume, 0.4731632 * 1E6, "pint", "pints", "fluid_pint", "fluid_pints");
            Add(units, UnitKind.Volume, 2.9573730E-5 * 1E9, "fluid_ounce", "fluid_ounces");
            Add(units, UnitKind.Volume, 0.1589873 * 1E9, "bbl", "barrel", "barrels");
            Add(units, UnitKind.Volume, 0.03523907 * 1E9, "bu", "bushel", "bushels");
            Add(units, UnitKind.Volume, 1E9, "stere", "steres");

            // Angular units from acad.unt (in radians; no "deg", "rad" or "gradian").
            Add(units, UnitKind.Angle, 2.0 * Math.PI, "circle", "circles");
            Add(units, UnitKind.Angle, Math.PI / 180.0, "degree", "degrees");
            Add(units, UnitKind.Angle, 1.0, "radian", "radians");
            Add(units, UnitKind.Angle, Math.PI / 200.0, "grad", "grads");
            Add(units, UnitKind.Angle, Math.PI / 2.0, "quadrant", "quadrants");

            // Mass units from acad.unt (in grams).
            Add(units, UnitKind.Mass, 1.0, "g", "gm", "gram", "grams");
            Add(units, UnitKind.Mass, 1000.0, "kg", "kilogram", "kilograms");
            Add(units, UnitKind.Mass, 453.59237, "lb", "pound", "pounds");
            Add(units, UnitKind.Mass, 1000.0 / 35.273962, "oz", "ounce", "ounces", "ounce_weight");
            Add(units, UnitKind.Mass, 907184.74, "ton", "tons");
            Add(units, UnitKind.Mass, 1000000.0, "tonne", "tonnes");
            Add(units, UnitKind.Mass, 1016046.9088, "long_ton", "long_tons");
            Add(units, UnitKind.Mass, 14.0 * 453.59237, "stone");
            Add(units, UnitKind.Mass, 1000.0 / 15432.358, "grain", "grains");
            Add(units, UnitKind.Mass, 14593.9, "slug", "slugs");

            // Time units from acad.unt (in seconds; no single-letter "s", "h", "d").
            Add(units, UnitKind.Time, 1.0, "sec", "second", "seconds");
            Add(units, UnitKind.Time, 60.0, "min", "minute", "minutes");
            Add(units, UnitKind.Time, 3600.0, "hr", "hour", "hours");
            Add(units, UnitKind.Time, 86400.0, "day", "days");
            Add(units, UnitKind.Time, 604800.0, "wk", "week", "weeks");
            Add(units, UnitKind.Time, 14.0 * 86400.0, "fortnight", "fortnights");
            Add(units, UnitKind.Time, 365.0 * 86400.0, "yr", "year", "years");
            Add(units, UnitKind.Time, 10.0 * 365.0 * 86400.0, "decade", "decades");
            Add(units, UnitKind.Time, 100.0 * 365.0 * 86400.0, "century", "centuries");
            Add(units, UnitKind.Time, 1000.0 * 365.0 * 86400.0, "millenium", "millenia");

            // Temperatures as AutoCAD's acad.unt defines them: a factor and an offset to its base unit.
            Add(units, UnitKind.Temperature, 1.6863043358E-10, 0.0, "kelvin", "k");
            Add(units, UnitKind.Temperature, 1.6863043358E-10, 4.6061402932E-8, "celsius", "centigrade", "c");
            Add(units, UnitKind.Temperature, 9.3683574212E-11, 0.0, "rankine");
            Add(units, UnitKind.Temperature, 9.3683574212E-11, 4.30635285578E-8, "fahrenheit");
            return units;
        }

        private static void Add(Dictionary<string, Unit> units, UnitKind kind, double factor, params string[] names) =>
            Add(units, kind, factor, 0.0, names);

        private static void Add(
            Dictionary<string, Unit> units,
            UnitKind kind,
            double factor,
            double offset,
            params string[] names
        )
        {
            foreach (string name in names)
            {
                units[name] = new Unit(kind, factor, offset);
            }
        }
    }
}
