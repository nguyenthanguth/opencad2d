using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenCAD2D.Wpf
{
    /// <summary>The base of the view models: raises <see cref="PropertyChanged"/> when a property set takes a new value.</summary>
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        /// <summary>Raised when a property has changed.</summary>
        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Sets a field and raises <see cref="PropertyChanged"/> when its value changes.</summary>
        /// <typeparam name="T">The type of the field.</typeparam>
        /// <param name="field">The field.</param>
        /// <param name="value">The new value.</param>
        /// <param name="name">The name of the property; the caller's by default.</param>
        /// <returns>True when the value changed.</returns>
        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return false;
            }

            field = value;
            Raise(name);
            return true;
        }

        /// <summary>Raises <see cref="PropertyChanged"/> for a property.</summary>
        /// <param name="name">The name of the property.</param>
        protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        /// <summary>Reads a finite invariant floating-point number from text, rejecting NaN and infinities.</summary>
        internal static bool TryFiniteDouble(string text, out double value) =>
            double.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value)
            && !double.IsInfinity(value);

        /// <summary>
        /// Reads a raster image preview from a file path via a file stream (avoiding URI parsing pitfalls with
        /// <c>#</c>, <c>%</c>, or extended <c>\\?\</c> paths), falling back to the presenter's own decoders where needed.
        /// </summary>
        internal static BitmapSource LoadRasterPreview(string file, int decodePixelWidth, bool convertToBgra32)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file))
            {
                return null;
            }

            if (!CadRasterReader.IsDecodedByThePlatform(file))
            {
                BitmapSource own = CadRasterBitmap.Read(file, decodePixelWidth);

                if (own != null)
                {
                    return own;
                }
            }

            using (FileStream stream = File.OpenRead(file))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.DecodePixelWidth = decodePixelWidth;
                image.EndInit();

                if (convertToBgra32)
                {
                    var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
                    converted.Freeze();
                    return converted;
                }

                image.Freeze();
                return image;
            }
        }
    }

    /// <summary>A command that runs an action, as the buttons of the ribbon and the status bar bind to.</summary>
    public sealed class DelegateCommand : ICommand
    {
        private readonly Action<object> _execute;
        private readonly Func<object, bool> _canExecute;

        /// <summary>Makes a command.</summary>
        /// <param name="execute">What it does, given the button's parameter.</param>
        /// <param name="canExecute">Whether it can run, given the parameter; null for always.</param>
        public DelegateCommand(Action<object> execute, Func<object, bool> canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        /// <summary>Raised when whether the command can run may have changed.</summary>
        public event EventHandler CanExecuteChanged;

        /// <summary>Gets whether the command can run.</summary>
        /// <param name="parameter">The parameter.</param>
        /// <returns>True when it can.</returns>
        public bool CanExecute(object parameter) => _canExecute == null || _canExecute(parameter);

        /// <summary>Runs the command.</summary>
        /// <param name="parameter">The parameter.</param>
        public void Execute(object parameter) => _execute(parameter);

        /// <summary>Raises <see cref="CanExecuteChanged"/>.</summary>
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

        /// <summary>Raises <see cref="CanExecuteChanged"/> on every <see cref="DelegateCommand"/> given.</summary>
        /// <param name="commands">The commands.</param>
        internal static void RaiseCanExecuteChanged(params ICommand[] commands)
        {
            if (commands == null)
            {
                return;
            }

            foreach (ICommand command in commands)
            {
                (command as DelegateCommand)?.RaiseCanExecuteChanged();
            }
        }
    }
}
