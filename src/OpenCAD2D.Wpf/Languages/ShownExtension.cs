using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A string of a view model or of a control, bound in XAML and shown in the language chosen:
    /// <c>{local:Shown Title}</c> where <c>{Binding Title}</c> stood. The value bound stays the English the code decides
    /// by; what is shown follows a change of language at once. A value that is no string, or a string with no source, a
    /// name the user gave, is shown as it is.
    /// </summary>
    [MarkupExtensionReturnType(typeof(object))]
    internal sealed class ShownExtension : MarkupExtension
    {
        /// <summary>Makes the extension of the value itself, as <c>{Binding}</c>.</summary>
        public ShownExtension() { }

        /// <summary>Makes the extension of a property path.</summary>
        public ShownExtension(string path) => Path = path;

        /// <summary>The path of the binding, null for the value itself.</summary>
        [ConstructorArgument("path")]
        public string Path { get; set; }

        /// <summary>The binding's relative source.</summary>
        public RelativeSource RelativeSource { get; set; }

        /// <summary>A converter of the value, run before it is shown.</summary>
        public IValueConverter Converter { get; set; }

        /// <summary>The key of a text the value shown is put into, as "More of {0}".</summary>
        public string FormatKey { get; set; }

        /// <summary>A format of no words the value shown is put into, as "{0} ▴".</summary>
        public string Format { get; set; }

        // The binding of an element of its own, made at the first and shared by every copy of a template.
        private Binding _one;

        /// <inheritdoc />
        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var target = serviceProvider?.GetService(typeof(IProvideValueTarget)) as IProvideValueTarget;

            // One binding with a converter, and CadTextPlaces tells it of a change of language: in Options a MultiBinding
            // for each of some 900 rows cost 40 ms of 760.
            if (target?.TargetObject is DependencyObject && target.TargetProperty is DependencyProperty)
            {
                if (_one == null)
                {
                    _one = Value();
                    _one.Converter =
                        FormatKey == null && Format == null && Converter == null
                            ? Said.Plain
                            : new Said(Converter, Sentence(), Format);
                }

                object provided = _one.ProvideValue(serviceProvider);

                if (provided is BindingExpression expression)
                {
                    CadTextPlaces.Add(expression);
                }

                return provided;
            }

            // A template is asked again for each of its copies, with the element of the copy.
            if (target?.TargetObject?.GetType().FullName == "System.Windows.SharedDp")
            {
                return this;
            }

            // A setter gives one value to every element of its style: that one listens to the language itself.
            var binding = new MultiBinding
            {
                Mode = BindingMode.OneWay,
                Converter = new Said(null, Sentence(), Format),
            };
            Binding value = Value();

            if (Converter != null)
            {
                value.Converter = Converter;
            }

            binding.Bindings.Add(value);
            binding.Bindings.Add(CadLanguageStamp.Binding);
            return binding.ProvideValue(serviceProvider);
        }

        private string Sentence() => FormatKey == null ? null : CadTexts.Get(FormatKey);

        private Binding Value()
        {
            var value = new Binding { Mode = BindingMode.OneWay };

            if (!string.IsNullOrEmpty(Path))
            {
                value.Path = new PropertyPath(Path);
            }

            if (RelativeSource != null)
            {
                value.RelativeSource = RelativeSource;
            }

            return value;
        }

        private sealed class Said : IMultiValueConverter, IValueConverter
        {
            /// <summary>For a value with no converter of its own and no format.</summary>
            public static readonly Said Plain = new Said(null, null, null);

            // The converter run first, where there is one binding; the text of FormatKey, in English and with its source,
            // and the format of no words.
            private readonly IValueConverter _first;
            private readonly string _sentence;
            private readonly string _format;

            public Said(IValueConverter first, string sentence, string format)
            {
                _first = first;
                _sentence = sentence;
                _format = format;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (_first != null)
                {
                    value = _first.Convert(value, typeof(object), null, culture);
                }

                if (value == DependencyProperty.UnsetValue || value == Binding.DoNothing)
                {
                    return value;
                }

                if (value is string text)
                {
                    value = CadUiLanguage.Show(text);
                }

                string format = _sentence != null ? CadUiLanguage.Show(_sentence) : _format;

                if (format != null)
                {
                    return string.Format(culture, format, value);
                }

                // A Text takes a string alone: a number is written as a Binding would write it.
                return targetType == typeof(string) && value != null ? System.Convert.ToString(value, culture) : value;
            }

            public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
                Convert(values[0], targetType, parameter, culture);

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
                Binding.DoNothing;

            public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
                null;
        }
    }

    /// <summary>
    /// The language shown, as something to bind to: a binding that also listens to it is converted again when it changes.
    /// WPF listens weakly, so that a window closed is let go.
    /// </summary>
    internal sealed class CadLanguageStamp : INotifyPropertyChanged
    {
        private static readonly CadLanguageStamp Instance = new CadLanguageStamp();
        private static readonly PropertyChangedEventArgs Changed = new PropertyChangedEventArgs(nameof(Tag));

        /// <summary>The one binding to the language shown.</summary>
        public static readonly Binding Binding = new Binding(nameof(Tag))
        {
            Source = Instance,
            Mode = BindingMode.OneWay,
        };

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>The tag of the language shown.</summary>
        public string Tag => CadUiLanguage.Current.Tag;

        /// <summary>Tells the bindings that the language has changed.</summary>
        public static void Raise() => Instance.PropertyChanged?.Invoke(Instance, Changed);
    }

    /// <summary>
    /// The English text of a key in XAML, for a value the code reads by, as the title of a panel of the ribbon:
    /// <c>{local:En ui.workspace.title.draw}</c>. What shows it does so through <see cref="ShownExtension"/>.
    /// </summary>
    [MarkupExtensionReturnType(typeof(string))]
    internal sealed class EnExtension : MarkupExtension
    {
        /// <summary>Makes the extension of a key.</summary>
        public EnExtension(string key) => Key = key;

        /// <summary>The key.</summary>
        [ConstructorArgument("key")]
        public string Key { get; }

        /// <inheritdoc />
        public override object ProvideValue(IServiceProvider serviceProvider) => CadTexts.Get(Key);
    }
}
