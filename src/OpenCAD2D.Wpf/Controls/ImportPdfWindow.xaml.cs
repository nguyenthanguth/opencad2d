using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Import PDF dialog, which PDFIMPORT's File shows: the file is chosen first, in the Windows file dialog, and the
    /// dialog then shows its pages and how the one chosen comes in. Its logic is <see cref="PdfImportViewModel"/>.
    /// </summary>
    internal partial class ImportPdfWindow : Window
    {
        public ImportPdfWindow(PdfImportViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            Closed += (sender, e) => model.Dispose();
        }

        public PdfImportViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the file dialog, then the dialog over a window with the file chosen; the answer is in the request.</summary>
        public static bool Show(Window owner, PdfImportViewModel model)
        {
            string chosen = Choose(owner, model);

            if (chosen == null)
            {
                return true;
            }

            var window = new ImportPdfWindow(model) { Owner = owner };
            model.Open(chosen);
            window.ShowDialog();
            return true;
        }

        private static string Choose(Window owner, PdfImportViewModel model)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = CadUiLanguage.Show(CadTexts.Get("ui.import-pdf.title.select-pdf-file")),
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.import-pdf.pdf-files-pdf-pdf-all-files")),
            };

            if (model.Request.Document.HasFile)
            {
                string folder = CadGetFileDialog.SafeExistingDirectory(model.Request.Document.FileName);

                if (!string.IsNullOrEmpty(folder))
                {
                    dialog.InitialDirectory = folder;
                }
            }

            return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnBrowse(object sender, RoutedEventArgs e)
        {
            string chosen = Choose(this, Model);

            if (chosen != null)
            {
                Model.Open(chosen);
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (Model.Accept())
            {
                DialogResult = true;
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
