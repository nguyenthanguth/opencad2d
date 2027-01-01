using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Attach External Reference and Attach Image dialogs, which XATTACH (XA) and IMAGEATTACH (IAT) show: as
    /// AutoCAD's, the file is chosen first, in the Windows file dialog, and the dialog then shows its name, preview, path and
    /// placing; Cancel there cancels the command. Its logic is <see cref="AttachReferenceViewModel"/>.
    /// </summary>
    public partial class AttachReferenceWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public AttachReferenceWindow(AttachReferenceViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;

            // The pages of a PDF make the dialog taller than the dialogs of a drawing and a picture.
            if (model.IsPdf)
            {
                Height = 800;
            }

            // A PDF chosen has its first page chosen, as AutoCAD 2021 chooses it; the list shows it so.
            Loaded += (sender, e) => SelectFirstPage();
            model.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(AttachReferenceViewModel.Pages))
                {
                    Dispatcher.BeginInvoke(new Action(SelectFirstPage));
                }
            };
        }

        private void SelectFirstPage()
        {
            if (Model.IsPdf && PageList.Items.Count > 0 && PageList.SelectedItems.Count == 0)
            {
                PageList.SelectedIndex = 0;
            }
        }

        private void OnPagesChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (!Model.IsPdf || PageList.Items.Count == 0)
            {
                return;
            }

            Model.SelectPages(PageList.SelectedItems.OfType<PdfPageRowViewModel>().Select(row => row.Number));
        }

        /// <summary>Gets the view model.</summary>
        public AttachReferenceViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the file dialog, then the dialog over a window with the file chosen; the action it closed with is in the request.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        /// <returns>True: the request is answered, Cancel among the answers.</returns>
        public static bool Show(Window owner, AttachReferenceViewModel model)
        {
            if (model.FileName == null)
            {
                string chosen = Choose(owner, model, null);

                if (chosen == null)
                {
                    model.Close(CadDialogAction.Cancel);
                    return true;
                }

                model.FileName = chosen;
            }

            new AttachReferenceWindow(model) { Owner = owner }.ShowDialog();
            return true;
        }

        /// <summary>Configures the Select Reference/Image File dialog without displaying it.</summary>
        internal static Microsoft.Win32.OpenFileDialog BuildChooseDialog(AttachReferenceViewModel model, string from)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = CadUiLanguage.Show(
                    model.IsImage
                        ? CadTexts.Get("ui.attach-reference.title.select-image-file")
                        : CadTexts.Get("ui.attach-reference.title.select-reference-file")
                ),
                Filter = CadUiLanguage.Show(model.BrowseFilter),
            };

            if (!string.IsNullOrEmpty(from))
            {
                CadGetFileDialog.ApplyInitialPath(dialog, from, setDirectory: true);
            }
            else if (model.Request.Document.HasFile)
            {
                string docDir = CadGetFileDialog.SafeExistingDirectory(model.Request.Document.FileName);

                if (!string.IsNullOrEmpty(docDir))
                {
                    dialog.InitialDirectory = docDir;
                }
            }

            return dialog;
        }

        /// <summary>The Windows file dialog of the kind of file the dialog attaches; null where it was cancelled.</summary>
        private static string Choose(Window owner, AttachReferenceViewModel model, string from)
        {
            Microsoft.Win32.OpenFileDialog dialog = BuildChooseDialog(model, from);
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
            string chosen = Choose(this, Model, Model.FileName);

            if (chosen != null)
            {
                Model.FileName = chosen;
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (!Model.Close(CadDialogAction.Ok))
            {
                return;
            }

            DialogResult = true;
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            Model.Close(CadDialogAction.Cancel);
            DialogResult = false;
        }
    }
}
