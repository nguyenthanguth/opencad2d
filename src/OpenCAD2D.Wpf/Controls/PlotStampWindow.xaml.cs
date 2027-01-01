using System;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace OpenCAD2D.Wpf
{
    /// <summary>AutoCAD's Plot Stamp dialog, which PLOTSTAMP and the PLOT dialog show; its logic is <see cref="PlotStampViewModel"/>.</summary>
    public partial class PlotStampWindow : Window
    {
        /// <summary>Makes the dialog over its view model, giving it Advanced Options and the log file's Browse.</summary>
        /// <param name="model">The view model.</param>
        public PlotStampWindow(PlotStampViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            model.ShowAdvanced = advanced => PlotStampAdvancedWindow.Show(this, advanced);
            model.BrowseLogFile = name =>
            {
                SaveFileDialog dialog = BuildLogFileDialog(name);
                return dialog.ShowDialog(this) == true ? dialog.FileName : null;
            };
        }

        /// <summary>Gets the view model.</summary>
        public PlotStampViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window and says whether OK was pressed with the values taken.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        /// <returns>True when OK was pressed.</returns>
        public static bool Show(Window owner, PlotStampViewModel model) =>
            new PlotStampWindow(model) { Owner = owner }.ShowDialog() == true;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnAdvanced(object sender, RoutedEventArgs e) => Model.Advanced();

        // Add / Edit…: User Defined Fields over the stamp's list, which its OK replaces.
        private void OnUserFields(object sender, RoutedEventArgs e)
        {
            var fields = new UserDefinedFieldsViewModel(Model.Stamp.UserFields);

            if (UserDefinedFieldsWindow.Show(this, fields))
            {
                Model.SetUserFields(fields.Fields);
            }
        }

        private static readonly string ParameterFilter = CadTexts.Get(
            "ui.plot-stamp.plot-stamp-parameter-files-pss-pss"
        );

        internal static SaveFileDialog BuildLogFileDialog(string name)
        {
            var dialog = new SaveFileDialog
            {
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.plot-stamp.log-files-log-log-all-files")),
                OverwritePrompt = false,
            };
            CadGetFileDialog.ApplyInitialPath(dialog, name, setDirectory: true);
            return dialog;
        }

        internal static OpenFileDialog BuildLoadParametersDialog(string parameterFile)
        {
            var dialog = new OpenFileDialog { Filter = CadUiLanguage.Show(ParameterFilter) };
            CadGetFileDialog.ApplyInitialPath(dialog, parameterFile, setDirectory: true);
            return dialog;
        }

        internal static SaveFileDialog BuildSaveParametersDialog(string parameterFile)
        {
            var dialog = new SaveFileDialog { Filter = CadUiLanguage.Show(ParameterFilter), DefaultExt = ".pss" };
            CadGetFileDialog.ApplyInitialPath(dialog, parameterFile, setDirectory: true);
            return dialog;
        }

        private void OnLoadParameters(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = BuildLoadParametersDialog(Model.ParameterFile);

            if (dialog.ShowDialog(this) == true)
            {
                Model.LoadParameterFile(dialog.FileName);
            }
        }

        private void OnSaveParameters(object sender, RoutedEventArgs e)
        {
            SaveFileDialog dialog = BuildSaveParametersDialog(Model.ParameterFile);

            if (dialog.ShowDialog(this) == true)
            {
                Model.SaveParameterFile(dialog.FileName);
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (Model.TryAccept())
            {
                DialogResult = true;
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
