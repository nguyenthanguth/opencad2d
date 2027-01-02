using System;
using System.Globalization;
using System.Windows.Data;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Shows a string of the engine, bound in XAML, in the language shown (<see cref="CadUiLanguage.Show"/>); anything else as
    /// it is. The view model raises the property again at <see cref="CadUiLanguage.LanguageChanged"/>.
    /// </summary>
    internal sealed class CadShownConverter : IValueConverter
    {
        /// <inheritdoc />
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is string text ? CadUiLanguage.Show(text) : value;

        /// <inheritdoc />
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            Binding.DoNothing;
    }
}
