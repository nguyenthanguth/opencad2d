using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The language the window is shown in (app-languages.md, D1): one for the app, English until its settings say another.
    /// A change is told at once to the texts of XAML (<see cref="TExtension"/>), to <see cref="LanguageChanged"/> and to the
    /// windows followed. Nothing here holds a window.
    /// </summary>
    internal static class CadUiLanguage
    {
        private static readonly Notice Changes = new Notice();
        private static readonly List<WeakReference<FrameworkElement>> Followed =
            new List<WeakReference<FrameworkElement>>();
        private static bool _followsWindows;

        // The engine pads the columns of its listings by the width of the words on the screen, which the font says.
        static CadUiLanguage() => CadTexts.Width = CadTextColumns.Of;

        /// <summary>The language shown.</summary>
        public static CadLanguage Current { get; private set; } = CadLanguage.English;

        /// <summary>
        /// Raised on the UI thread when the language has changed, for what puts its words on the screen from code: a view model
        /// raises its properties again, a control writes its text again. Subscribers are held weakly: one that is let go need
        /// not take itself out.
        /// </summary>
        public static event EventHandler<EventArgs> LanguageChanged
        {
            add => WeakEventManager<Notice, EventArgs>.AddHandler(Changes, nameof(Notice.Changed), value);
            remove => WeakEventManager<Notice, EventArgs>.RemoveHandler(Changes, nameof(Notice.Changed), value);
        }

        /// <summary>Shows the window in a language, from whatever thread.</summary>
        public static void Use(CadLanguage language)
        {
            if (language == null || language == Current)
            {
                return;
            }

            Application app = Application.Current;

            if (app != null && !app.Dispatcher.CheckAccess() && !app.Dispatcher.HasShutdownStarted)
            {
                app.Dispatcher.Invoke(() => Use(language));
                return;
            }

            Current = language;
            CadTexts.Screen = language;

            if (Tag(language) != null)
            {
                FollowWindows(app);
            }

            foreach (FrameworkElement root in Roots())
            {
                Name(root);
            }

            CadTextEntry.Refresh();
            CadTextPlaces.Refresh();
            CadLanguageStamp.Raise();
            Changes.Raise();
        }

        /// <summary>
        /// Gets a string of the engine in the language shown, the string itself where it has no source. It is asked before the
        /// string is cut or joined: what comes of that has no source.
        /// </summary>
        public static string Show(string text) => CadTexts.In(text, Current);

        /// <summary>
        /// Puts a string of the engine on a property of an element made in code, so that it follows a change of language
        /// as the texts of XAML do. A string with no source is shown as it is.
        /// </summary>
        public static void Say(DependencyObject element, DependencyProperty property, string text) =>
            BindingOperations.SetBinding(
                element,
                property,
                new Binding
                {
                    Path = CadLanguageStamp.Binding.Path,
                    Source = CadLanguageStamp.Binding.Source,
                    Mode = BindingMode.OneWay,
                    Converter = new Said(text),
                }
            );

        private sealed class Said : IValueConverter
        {
            private readonly string _text;

            public Said(string text) => _text = text;

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Show(_text);

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
                Binding.DoNothing;
        }

        /// <summary>
        /// Keeps the <see cref="FrameworkElement.Language"/> of a window, or of a control another program hosts, that of the
        /// language shown where the characters are drawn differently for it: Chinese, Japanese and Korean. For the others it is
        /// left alone, since WPF also formats numbers by it: German would write 2,50.
        /// </summary>
        public static void Follow(FrameworkElement root)
        {
            if (root == null)
            {
                return;
            }

            lock (Followed)
            {
                Followed.Add(new WeakReference<FrameworkElement>(root));
            }

            Name(root);
        }

        // The tag WPF is to draw with, or null to leave the element as it is: these three write numbers with a point.
        private static string Tag(CadLanguage language) =>
            language.Tag == "zh-CN" || language.Tag == "ja" || language.Tag == "ko" ? language.Tag : null;

        private static void Name(FrameworkElement root)
        {
            // A window of another UI thread (the start-up window) names itself on its own.
            if (!root.CheckAccess())
            {
                return;
            }

            string tag = Tag(Current);

            if (tag != null)
            {
                root.Language = XmlLanguage.GetLanguage(tag);
            }
            else
            {
                root.ClearValue(FrameworkElement.LanguageProperty);
            }
        }

        private static List<FrameworkElement> Roots()
        {
            var roots = new List<FrameworkElement>();

            lock (Followed)
            {
                for (int i = Followed.Count - 1; i >= 0; i--)
                {
                    if (Followed[i].TryGetTarget(out FrameworkElement root))
                    {
                        roots.Add(root);
                    }
                    else
                    {
                        Followed.RemoveAt(i);
                    }
                }
            }

            return roots;
        }

        // Every window of the app, those open now and each that opens: none is asked for before the first of the three languages.
        private static void FollowWindows(Application app)
        {
            if (_followsWindows)
            {
                return;
            }

            _followsWindows = true;
            EventManager.RegisterClassHandler(
                typeof(Window),
                FrameworkElement.LoadedEvent,
                new RoutedEventHandler((sender, e) => Follow((Window)sender))
            );

            if (app != null && app.Dispatcher.CheckAccess())
            {
                foreach (Window window in app.Windows)
                {
                    Follow(window);
                }
            }
        }

        private sealed class Notice
        {
            public event EventHandler<EventArgs> Changed;

            // The sender is the source, by which the manager finds who listens.
            public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
