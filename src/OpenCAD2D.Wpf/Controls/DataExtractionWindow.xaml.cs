using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;

namespace OpenCAD2D.Wpf
{
    /// <summary>Shows a page of the Data Extraction wizard while the wizard is at it: the parameter is the page's number from nought.</summary>
    public sealed class PageShownConverter : IValueConverter
    {
        /// <summary>Whether the page is the parameter.</summary>
        /// <param name="value">The wizard's page.</param>
        /// <param name="targetType">Not used.</param>
        /// <param name="parameter">The page's number.</param>
        /// <param name="culture">Not used.</param>
        /// <returns>Visible where the wizard is at that page, Collapsed where it is not.</returns>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is DataExtractionPage page
            && string.Equals(
                ((int)page).ToString(CultureInfo.InvariantCulture),
                parameter?.ToString(),
                StringComparison.Ordinal
            )
                ? Visibility.Visible
                : Visibility.Collapsed;

        /// <summary>Not supported.</summary>
        /// <param name="value">Not used.</param>
        /// <param name="targetType">Not used.</param>
        /// <param name="parameter">Not used.</param>
        /// <param name="culture">Not used.</param>
        /// <returns>Never.</returns>
        /// <exception cref="NotSupportedException">Always.</exception>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// The Data Extraction wizard of DATAEXTRACTION, dark as the window's other dialogs: eight pages in one window, Back, Next,
    /// Finish and Cancel. Its logic is <see cref="DataExtractionViewModel"/>; Select objects closes it for the picking and the
    /// command shows it again at the same page.
    /// </summary>
    public partial class DataExtractionWindow : Window
    {
        /// <summary>Makes the wizard over its view model, giving it the file dialogs of its buttons.</summary>
        /// <param name="model">The view model.</param>
        public DataExtractionWindow(DataExtractionViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            model.AskSaveAs = offered =>
            {
                var dialog = new SaveFileDialog
                {
                    Title = CadUiLanguage.Show(CadTexts.Get("ui.data-extraction.title.save-data-extraction-as")),
                    Filter = CadUiLanguage.Show(CadTexts.Get("ui.data-extraction.data-extraction-dxe-dxe")),
                    DefaultExt = ".dxe",
                };
                CadGetFileDialog.ApplyInitialPath(dialog, offered, setDirectory: true);
                return dialog.ShowDialog(this) == true ? dialog.FileName : null;
            };
            model.AskOpenDxe = present =>
            {
                var dialog = new OpenFileDialog
                {
                    Title = CadUiLanguage.Show(CadTexts.Get("ui.data-extraction.title.open-data-extraction")),
                    Filter = CadUiLanguage.Show(CadTexts.Get("ui.data-extraction.data-extraction-dxe-dxe-all-files")),
                };
                CadGetFileDialog.ApplyInitialPath(dialog, present);
                return dialog.ShowDialog(this) == true ? dialog.FileName : null;
            };
            model.AskDrawings = () =>
            {
                var dialog = new OpenFileDialog
                {
                    Title = CadUiLanguage.Show(CadTexts.Get("ui.data-extraction.title.add-drawings")),
                    Filter = CadUiLanguage.Show(CadTexts.Get("ui.data-extraction.drawings-dwg-dxf-dwg-dxf-all")),
                    Multiselect = true,
                };
                return dialog.ShowDialog(this) == true ? dialog.FileNames : Enumerable.Empty<string>();
            };
            model.AskFolder = () => CadFolderDialog.Pick(this, CadTexts.Get("ui.data-extraction.title.add-folder"));
            model.AskOutput = present =>
            {
                var dialog = new SaveFileDialog
                {
                    Title = CadUiLanguage.Show(CadTexts.Get("ui.data-extraction.title.output-file")),
                    Filter = CadUiLanguage.Show(
                        CadTexts.Get("ui.data-extraction.excel-workbook-xlsx-xlsx-comma-delimited")
                    ),
                };
                CadGetFileDialog.ApplyInitialPath(dialog, present);
                return dialog.ShowDialog(this) == true ? dialog.FileName : null;
            };
            model.CloseRequested += (s, ok) =>
            {
                if (IsLoaded)
                {
                    DialogResult = ok;
                }
            };
        }

        /// <summary>Gets the view model.</summary>
        public DataExtractionViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the wizard over a window until Finish, Cancel or Select objects.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void Show(Window owner, DataExtractionViewModel model) =>
            new DataExtractionWindow(model) { Owner = owner }.ShowDialog();

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        /// <inheritdoc/>
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitOnEnter.FlushFocusedText(this);
            }

            base.OnPreviewKeyDown(e);
        }

        private void OnBrowseExisting(object sender, RoutedEventArgs e) => Model.BrowseExisting();

        private void OnAddDrawings(object sender, RoutedEventArgs e) => Model.AddDrawings();

        private void OnAddFolder(object sender, RoutedEventArgs e) => Model.AddFolder();

        private void OnRemoveSource(object sender, RoutedEventArgs e) => Model.RemoveSource();

        private void OnSelectObjects(object sender, RoutedEventArgs e)
        {
            Model.SelectObjects();
            DialogResult = false;
        }

        private void OnCheckAllTypes(object sender, RoutedEventArgs e) => Model.CheckAllTypes(true);

        private void OnUncheckAllTypes(object sender, RoutedEventArgs e) => Model.CheckAllTypes(false);

        private void OnCheckAllProperties(object sender, RoutedEventArgs e) => Model.CheckAllProperties(true);

        private void OnUncheckAllProperties(object sender, RoutedEventArgs e) => Model.CheckAllProperties(false);

        /// <summary>A click in the category list: the boxes have taken it by the time the mouse is up, and the properties are listed anew.</summary>
        private void OnCategoryClicked(object sender, MouseButtonEventArgs e) =>
            Dispatcher.BeginInvoke(
                new Action(Model.CategoriesChanged),
                System.Windows.Threading.DispatcherPriority.Background
            );

        private void OnColumnUp(object sender, RoutedEventArgs e) => Model.MoveColumn(false);

        private void OnColumnDown(object sender, RoutedEventArgs e) => Model.MoveColumn(true);

        private void OnHeaderEdited(object sender, RoutedEventArgs e) => Model.CommitColumns();

        private void OnBrowseOutput(object sender, RoutedEventArgs e) => Model.BrowseOutput();
    }
}
