using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>Shows the text of a transmittal report, read only, from View Report… of Create Transmittal.</summary>
    public partial class TransmittalReportWindow : Window
    {
        /// <summary>Makes the window over a report.</summary>
        /// <param name="title">The title of the dialog it was asked from, which it carries.</param>
        /// <param name="report">The text of the report.</param>
        /// <exception cref="ArgumentNullException">Thrown when the report is null.</exception>
        public TransmittalReportWindow(string title, string report)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            InitializeComponent();
            Heading.Text = string.IsNullOrEmpty(title)
                ? CadUiLanguage.Show(CadTexts.Get("ui.transmittal-report.transmittal-report"))
                : CadUiLanguage.Show(CadTexts.Format("ui.transmittal-report.transmittal-report-2", title));
            Text.Text = report;
        }

        private string _saveName;
        private Action<string> _refuse;

        /// <summary>
        /// Makes ETRANSMIT's View Transmittal Report: the report with Save As..., which offers the name given.
        /// </summary>
        /// <param name="report">The text of the report.</param>
        /// <param name="saveName">The path Save As... offers.</param>
        /// <param name="refuse">Throws an <see cref="IOException"/> for a path that must not be written; null for none.</param>
        /// <returns>The window, not shown.</returns>
        public static TransmittalReportWindow ForTransmittal(
            string report,
            string saveName,
            Action<string> refuse = null
        )
        {
            var window = new TransmittalReportWindow(null, report) { _saveName = saveName, _refuse = refuse };
            window.Heading.Text = CadUiLanguage.Show(CadTexts.Get("ui.transmittal-report.view-transmittal-report"));
            window.SaveAsButton.Visibility = Visibility.Visible;
            window.Text.VerticalAlignment = VerticalAlignment.Stretch;
            return window;
        }

        private void OnSaveAs(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = CadUiLanguage.Show(CadTexts.Get("ui.transmittal-report.title.save-report-file-as")),
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.transmittal-report.text-file-txt-txt")),
                DefaultExt = ".txt",
            };
            CadGetFileDialog.ApplyInitialPath(dialog, _saveName, setDirectory: true);

            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            try
            {
                _refuse?.Invoke(dialog.FileName);
                File.WriteAllText(dialog.FileName, Text.Text);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn("ETRANSMIT: the report was not saved.", error);
                Heading.Text = CadUiLanguage.Show(
                    CadTexts.Format("ui.transmittal-report.view-transmittal-report-not-saved", error.Message)
                );
            }
        }

        /// <summary>Gets the window's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the report over a window.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="title">The title of the dialog it was asked from.</param>
        /// <param name="report">The text of the report.</param>
        public static void Show(Window owner, string title, string report) =>
            new TransmittalReportWindow(title, report) { Owner = owner }.ShowDialog();

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnClose(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
