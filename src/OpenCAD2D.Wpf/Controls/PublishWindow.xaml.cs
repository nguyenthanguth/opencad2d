using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Publish dialog, which PUBLISH shows: the sheet list and where it is published to. Its logic is
    /// <see cref="PublishViewModel"/>; the window gives it the file and folder dialogs of Windows unless a host gave its own.
    /// </summary>
    public partial class PublishWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public PublishWindow(PublishViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            model.PropertyChanged += OnModelChanged;
            Closed += (sender, e) => model.PropertyChanged -= OnModelChanged;
            ShowSelection();

            if (model.EditName == null)
            {
                model.EditName = EditName;
            }

            if (model.AskSheetFiles == null)
            {
                model.AskSheetFiles = () =>
                    AskFiles(
                        this,
                        CadTexts.Get("ui.publish.title.select-drawings"),
                        CadTexts.Get("ui.publish.drawings-dwg-dxf-dwg-dxf-all"),
                        true
                    );
            }

            if (model.AskLoadList == null)
            {
                model.AskLoadList = () =>
                {
                    var files = AskFiles(
                        this,
                        CadTexts.Get("ui.publish.title.load-list-of-sheets"),
                        CadTexts.Get("ui.publish.drawing-set-descriptions-dsd-dsd-all"),
                        false
                    );
                    return files == null || files.Count == 0 ? null : files[0];
                };
            }

            if (model.AskSaveList == null)
            {
                model.AskSaveList = offered => AskSave(this, offered);
            }

            if (model.AskAppend == null)
            {
                model.AskAppend = () => AskAppend(this);
            }

            if (model.AskOutputFolder == null)
            {
                model.AskOutputFolder = folder => AskFolder(this, folder);
            }

            if (model.AskPageSetupFile == null)
            {
                model.AskPageSetupFile = () => PageSetupManagerWindow.AskDrawing(this);
            }

            if (model.ShowImportChoice == null)
            {
                model.ShowImportChoice = choice => PublishImportWindow.Show(this, choice);
            }
        }

        /// <summary>Gets the view model.</summary>
        public PublishViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window and says whether Publish was pressed with a sheet to publish.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        /// <returns>True when Publish was pressed.</returns>
        public static bool Show(Window owner, PublishViewModel model) =>
            new PublishWindow(model) { Owner = owner }.ShowDialog() == true;

        private static System.Collections.Generic.IReadOnlyList<string> AskFiles(
            Window owner,
            string title,
            string filter,
            bool many
        )
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = CadUiLanguage.Show(title),
                Filter = CadUiLanguage.Show(filter),
                Multiselect = many,
                CheckFileExists = true,
            };
            return dialog.ShowDialog(owner) == true ? dialog.FileNames : null;
        }

        internal static Microsoft.Win32.SaveFileDialog BuildSaveListDialog(string offered)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = CadUiLanguage.Show(CadTexts.Get("ui.publish.title.save-list-as")),
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.publish.drawing-set-descriptions-dsd-dsd")),
            };
            CadGetFileDialog.ApplyInitialPath(dialog, offered, setDirectory: true);
            return dialog;
        }

        private static string AskSave(Window owner, string offered)
        {
            Microsoft.Win32.SaveFileDialog dialog = BuildSaveListDialog(offered);
            return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
        }

        private static bool? AskAppend(Window owner)
        {
            MessageBoxResult answer = MessageBox.Show(
                owner,
                CadUiLanguage.Show(CadTexts.Get("ui.publish.replace-the-sheets-in-the-list")),
                CadUiLanguage.Show(CadTexts.Get("ui.publish.load-sheet-list")),
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question
            );
            return answer == MessageBoxResult.Cancel ? (bool?)null : answer == MessageBoxResult.No;
        }

        private static string AskFolder(Window owner, string folder) =>
            CadFolderDialog.Pick(owner, CadTexts.Get("ui.publish.title.select-a-folder-for-generated-files"), folder);

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        /// <summary>A box of a row taking the focus selects the row, as clicking beside it does; one already selected keeps the others.</summary>
        private void OnRowFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is PublishSheetRow row && !Model.SelectedRows.Contains(row))
            {
                Model.Selected = row;
            }
        }

        // The list and the model hold one selection: what is chosen in either is chosen in the other.
        private bool _showing;

        private void OnSheetsSelected(object sender, SelectionChangedEventArgs e)
        {
            // A combo box of a row raises the same event on its way up.
            if (!_showing && ReferenceEquals(e.OriginalSource, Sheets))
            {
                Model.Select(Sheets.SelectedItems.OfType<PublishSheetRow>().ToList());
            }
        }

        private void OnModelChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(PublishViewModel.SelectedRows))
            {
                ShowSelection();
            }
        }

        private void ShowSelection()
        {
            IReadOnlyList<PublishSheetRow> chosen = Model.SelectedRows;

            if (_showing || chosen.SequenceEqual(Sheets.SelectedItems.OfType<PublishSheetRow>()))
            {
                return;
            }

            _showing = true;

            try
            {
                Sheets.SelectedItems.Clear();

                foreach (PublishSheetRow row in chosen)
                {
                    Sheets.SelectedItems.Add(row);
                }
            }
            finally
            {
                _showing = false;
            }
        }

        // The name's box of the row, made first where the list has not shown it yet, takes the focus with its words chosen.
        private void EditName(PublishSheetRow row)
        {
            if (row == null)
            {
                return;
            }

            Sheets.ScrollIntoView(row);
            Sheets.UpdateLayout();

            if (
                Sheets.ItemContainerGenerator.ContainerFromItem(row) is DependencyObject item
                && FirstTextBox(item) is TextBox box
            )
            {
                box.Focus();
                box.SelectAll();
            }
        }

        private static TextBox FirstTextBox(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);

                if ((child as TextBox ?? FirstTextBox(child)) is TextBox found)
                {
                    return found;
                }
            }

            return null;
        }

        private void OnCopySheets(object sender, RoutedEventArgs e)
        {
            CommitOnEnter.FlushFocusedText(this);
            Model.CopySelected();
        }

        private void OnAddSheets(object sender, RoutedEventArgs e) => Model.AddSheets();

        private void OnRemove(object sender, RoutedEventArgs e) => Model.Remove();

        private void OnRemoveAll(object sender, RoutedEventArgs e) => Model.RemoveAll();

        private void OnMoveUp(object sender, RoutedEventArgs e) => Model.MoveUp();

        private void OnMoveDown(object sender, RoutedEventArgs e) => Model.MoveDown();

        private void OnLoadList(object sender, RoutedEventArgs e) => Model.LoadList();

        private void OnSaveList(object sender, RoutedEventArgs e) => Model.SaveList();

        private void OnBrowseFolder(object sender, RoutedEventArgs e) => Model.BrowseOutputFolder();

        private void OnPublish(object sender, RoutedEventArgs e)
        {
            CommitOnEnter.FlushFocusedText(this);

            if (Model.Accept())
            {
                DialogResult = true;
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

        private void OnHelp(object sender, RoutedEventArgs e) => PlotHelp.Open(Model.HelpUrl);
    }
}
