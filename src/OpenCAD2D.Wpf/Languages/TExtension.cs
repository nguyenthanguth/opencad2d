using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
    /// <remarks>
    /// An element of its own gets the string itself and is told of a change by <see cref="CadTextPlaces"/>: the window has
    /// some 1 400 of them, and a binding for each made it open 10 ms slower. A setter and a template get the key's binding.
    /// </remarks>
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

            if (
                target?.TargetProperty is DependencyProperty property
                && target.TargetObject is DependencyObject element
                // A frozen object takes no value later.
                && !(element is Freezable)
                && property.PropertyType.IsAssignableFrom(typeof(string))
            )
            {
                return CadTextPlaces.Put(element, property, entry);
            }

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

    /// <summary>
    /// The places of XAML that show a text of the language files and cost the window nothing more for it in English: an
    /// element that holds the string itself, and the binding of a <see cref="ShownExtension"/> to one source. Each is told
    /// at a change of language. Held weakly, so that a window closed is let go.
    /// </summary>
    internal static class CadTextPlaces
    {
        private static readonly List<Place> Places = new List<Place>();
        private static int _limit = 4096;

        /// <summary>Remembers an element's text and gets the string to put there.</summary>
        public static string Put(DependencyObject element, DependencyProperty property, CadTextEntry entry)
        {
            string value = entry.Value;
            Add(new Place(element, property, entry, value));
            return value;
        }

        /// <summary>Remembers a binding that no change of its source tells of a change of language.</summary>
        public static void Add(BindingExpression expression) => Add(new Place(expression, null, null, null));

        /// <summary>Shows every place in the language shown now.</summary>
        public static void Refresh()
        {
            Place[] places;

            lock (Places)
            {
                Prune();
                places = Places.ToArray();
            }

            foreach (Place place in places)
            {
                if (!place.Target.TryGetTarget(out object target))
                {
                    continue;
                }

                DependencyObject element = target is BindingExpression expression
                    ? expression.Target
                    : (DependencyObject)target;

                if (element == null)
                {
                    continue;
                }

                // A window of another UI thread is told on that thread.
                if (element.CheckAccess())
                {
                    place.Show(target);
                }
                else
                {
                    element.Dispatcher.BeginInvoke(new Action(() => place.Show(target)));
                }
            }
        }

        private static void Add(Place place)
        {
            lock (Places)
            {
                if (Places.Count >= _limit)
                {
                    Prune();
                    _limit = Math.Max(4096, Places.Count * 2);
                }

                Places.Add(place);
            }
        }

        private static void Prune() => Places.RemoveAll(place => !place.Target.TryGetTarget(out _));

        private sealed class Place
        {
            private readonly DependencyProperty _property;
            private readonly CadTextEntry _entry;

            // The string put on the element: another one there now is the code's, and stays.
            private string _put;

            public Place(object target, DependencyProperty property, CadTextEntry entry, string put)
            {
                Target = new WeakReference<object>(target);
                _property = property;
                _entry = entry;
                _put = put;
            }

            public WeakReference<object> Target { get; }

            public void Show(object target)
            {
                if (target is BindingExpression expression)
                {
                    if (expression.Status != BindingStatus.Detached)
                    {
                        expression.UpdateTarget();
                    }

                    return;
                }

                var element = (DependencyObject)target;
                string value = _entry.Value;

                // Compared by its characters: a Run gives back a string of its own, made from its document.
                if (value == _put || !(element.GetValue(_property) is string there) || there != _put)
                {
                    return;
                }

                // A value a template has put there stays under the template's triggers.
                if (element.ReadLocalValue(_property) is string)
                {
                    element.SetValue(_property, value);
                }
                else
                {
                    element.SetCurrentValue(_property, value);
                }

                _put = value;
            }
        }
    }
}
