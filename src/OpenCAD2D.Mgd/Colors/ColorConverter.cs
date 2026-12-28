using System;
using System.ComponentModel;
using System.Globalization;

namespace OpenCAD2D.Colors
{
    /// <summary>
    /// Turns a colour into words and back, as AutoCAD's <c>ColorConverter</c>: "Red", "8", "10,20,30", "RGB:10,20,30",
    /// "ByLayer" and "ByBlock" are read; an index is written by its number for the invariant culture ("1") and by its name
    /// for every other ("red").
    /// </summary>
    public class ColorConverter : TypeConverter
    {
        /// <inheritdoc/>
        public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType) =>
            sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        /// <inheritdoc/>
        public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value) =>
            value is string text ? Read(text) : base.ConvertFrom(context, culture, value);

        /// <inheritdoc/>
        public override object ConvertTo(
            ITypeDescriptorContext context,
            CultureInfo culture,
            object value,
            Type destinationType
        )
        {
            if (destinationType != typeof(string))
            {
                return base.ConvertTo(context, culture, value, destinationType);
            }

            var color = (Color)value ?? throw new NullReferenceException();
            // AutoCAD 2021 takes the invariant culture itself, not one that equals it (new CultureInfo("")).
            return ReferenceEquals(culture, CultureInfo.InvariantCulture) && color.IsByAci
                ? Math.Abs(color.ColorIndex).ToString(CultureInfo.InvariantCulture)
                : color.ColorNameForDisplay;
        }

        private static Color Read(string text)
        {
            string words = text.Trim();

            if (words.Equals("ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                return new Color();
            }

            if (words.Equals("ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                return Color.FromColorIndex(ColorMethod.ByBlock, 0);
            }

            int named = Array.FindIndex(Color.Names, n => n.Equals(words, StringComparison.OrdinalIgnoreCase));

            if (named >= 0)
            {
                return Color.FromColorIndex(ColorMethod.ByAci, (short)(named + 1));
            }

            if (int.TryParse(words, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index <= 256)
            {
                return Color.FromColorIndex(ColorMethod.ByAci, (short)index);
            }

            string[] parts = (
                words.StartsWith("RGB:", StringComparison.OrdinalIgnoreCase) ? words.Substring(4) : words
            ).Split(',');
            var rgb = new byte[3];

            for (int i = 0; i < 3; i++)
            {
                if (
                    parts.Length != 3
                    || !byte.TryParse(parts[i].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out rgb[i])
                )
                {
                    throw new FormatException("Not a color: " + text);
                }
            }

            return Color.FromRgb(rgb[0], rgb[1], rgb[2]);
        }
    }
}
