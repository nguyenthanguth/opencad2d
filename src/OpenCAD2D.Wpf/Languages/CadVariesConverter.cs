using System;
using System.Globalization;
using System.Windows.Data;

namespace OpenCAD2D.Wpf
{
    // The box a row of Properties is typed into: *VARIES* in the language shown, and what is shown so goes back to the
    // row as the engine's *VARIES*, so that leaving the box as it was writes nothing.
    internal sealed class CadVariesConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value as string == CadPropertyRow.VariesText ? Said() : value;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            value as string == Said() ? CadPropertyRow.VariesText : value;

        private static string Said() => CadUiLanguage.Show(CadTexts.Get("prop.properties.varies"));
    }
}
