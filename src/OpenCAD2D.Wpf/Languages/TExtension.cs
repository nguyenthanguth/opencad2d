using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A text of the language files in XAML, for Text, Content, Header, Title and ToolTip, in windows, templates, styles and
    /// triggers alike: <c>{local:T options.language}</c>. It changes where it stands when the language does. Never the value
    /// a trigger compares with, which stays English or an enum (D7).
    /// </summary>
    [MarkupExtensionReturnType(typeof(object))]
    internal sealed class TExtension : MarkupExtension
    {
        /// <summary>Makes the extension of a key.</summary>
        public TExtension(string key) => Key = key;

        /// <summary>The key.</summary>
        [ConstructorArgument("key")]
        public string Key { get; }

        /// <inheritdoc />
        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            CadTextEntry entry = CadTextEntry.For(Key);
            var target = serviceProvider?.GetService(typeof(IProvideValueTarget)) as IProvideValueTarget;

            // A plain property takes no binding and gets the text as it is now. A setter's value is a plain property too, but
            // takes one, and a template (a target that is no property yet) gives it to each of its copies.
            return target?.TargetProperty is PropertyInfo && !(target.TargetObject is SetterBase)
                ? entry.Value
                : entry.Binding.ProvideValue(serviceProvider);
        }
    }

    /// <summary>
    /// The text of one key in the language shown, which every place of XAML that names the key binds to. One for each key for
    /// the life of the app; WPF listens to it weakly, so that a window closed is let go.
    /// </summary>
    internal sealed class CadTextEntry : INotifyPropertyChanged
    {
        private static readonly ConcurrentDictionary<string, CadTextEntry> Entries = new ConcurrentDictionary<
            string,
            CadTextEntry
        >(StringComparer.Ordinal);

        private static readonly PropertyChangedEventArgs Changed = new PropertyChangedEventArgs(nameof(Value));

        private readonly string _english;

        private CadTextEntry(string key)
        {
            _english = CadTexts.Get(key);
            Value = CadUiLanguage.Show(_english);
            Binding = new Binding(nameof(Value)) { Source = this, Mode = BindingMode.OneWay };
        }

        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>The text shown.</summary>
        public string Value { get; private set; }

        /// <summary>The one binding of the key, shared by every place that shows it.</summary>
        public Binding Binding { get; }

        public static CadTextEntry For(string key) => Entries.GetOrAdd(key, k => new CadTextEntry(k));

        /// <summary>Takes every text in the language shown now, and tells the places whose words are others than before.</summary>
        public static void Refresh()
        {
            foreach (var pair in Entries)
            {
                CadTextEntry entry = pair.Value;
                string value = CadUiLanguage.Show(entry._english);

                if (!string.Equals(value, entry.Value, StringComparison.Ordinal))
                {
                    entry.Value = value;
                    entry.PropertyChanged?.Invoke(entry, Changed);
                }
            }
        }
    }
}
