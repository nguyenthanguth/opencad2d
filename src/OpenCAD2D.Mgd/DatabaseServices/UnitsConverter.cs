using System;
using System.ComponentModel;
using System.Globalization;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The factors between the units of drawings, as AutoCAD's <c>UnitsConverter</c>.</summary>
    public class UnitsConverter : TypeConverter
    {
        // Metres of one unit, in the order of UnitsValue, as AutoCAD 2021 answers them; no unit counts as metres.
        private static readonly double[] Metres =
        {
            1.0,
            0.0254,
            0.3048,
            1609.3439999999998,
            0.001,
            0.01,
            1.0,
            1000.0,
            2.5399999999999997E-08,
            2.5400000000000001E-05,
            0.9144,
            1E-10,
            1E-09,
            1E-06,
            0.1,
            10.0,
            100.0,
            999999999.99999988,
            149600000000.0,
            9460500000000000.0,
            3.0841229999999996E+16,
            0.30480060960125016,
            0.025400050800104179,
            0.9144018288037505,
            1609.3472186946007,
        };

        /// <summary>Gets what a length in one unit is multiplied by to be one in another; a value that is no unit is eInvalidInput.</summary>
        /// <param name="from">The unit given in; <see cref="UnitsValue.Undefined"/> counts as metres.</param>
        /// <param name="to">The unit asked for.</param>
        /// <returns>The factor: 25.4 from inches to millimetres.</returns>
        public static double GetConversionFactor(UnitsValue from, UnitsValue to) => Of(from) / Of(to);

        private static double Of(UnitsValue unit) =>
            (int)unit >= 0 && (int)unit < Metres.Length
                ? Metres[(int)unit]
                : throw new Exception(ErrorStatus.InvalidInput);

        /// <inheritdoc/>
        public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType) =>
            sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        /// <inheritdoc/>
        public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value) =>
            value is string name ? Enum.Parse<UnitsValue>(name, true) : base.ConvertFrom(context, culture, value);

        /// <inheritdoc/>
        public override object ConvertTo(
            ITypeDescriptorContext context,
            CultureInfo culture,
            object value,
            Type destinationType
        ) =>
            destinationType == typeof(string) && value is UnitsValue unit
                ? unit.ToString()
                : base.ConvertTo(context, culture, value, destinationType);
    }
}
