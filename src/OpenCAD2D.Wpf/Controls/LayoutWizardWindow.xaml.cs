using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Create Layout wizard, which LAYOUTWIZARD shows. Its steps and what they hold are
    /// <see cref="LayoutWizardViewModel"/>'s; the window asks the folder of title blocks and draws the preview of the one chosen.
    /// </summary>
    public partial class LayoutWizardWindow : Window
    {
        private string _previewed;

        /// <summary>Makes the window over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public LayoutWizardWindow(LayoutWizardViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            model.PropertyChanged += OnModelChanged;
            model.CloseRequested += OnCloseRequested;
            Closed += (sender, e) =>
            {
                model.PropertyChanged -= OnModelChanged;
                model.CloseRequested -= OnCloseRequested;
            };
            Loaded += (sender, e) => LayoutName.Focus();

            if (model.AskFolder == null)
            {
                model.AskFolder = folder =>
                    CadFolderDialog.Pick(
                        this,
                        CadTexts.Get("ui.layout-wizard.title.select-the-folder-of-title-blocks"),
                        folder
                    );
            }

            ShowPreview();
        }

        /// <summary>Gets the view model.</summary>
        public LayoutWizardViewModel Model { get; }

        /// <summary>Gets the window's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the wizard over a window until it closes.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void ShowWizard(Window owner, LayoutWizardViewModel model) =>
            new LayoutWizardWindow(model) { Owner = owner }.ShowDialog();

        private void OnModelChanged(object sender, PropertyChangedEventArgs e) => ShowPreview();

        // The drawing of the title block chosen, drawn once, off the window's thread where there is a window to come back to.
        private void ShowPreview()
        {
            string file = Model.IsTitleBlockStep ? Model.TitleBlock?.Path : null;

            if (file == _previewed)
            {
                return;
            }

            _previewed = file;
            TitlePreview.Source =
                file == null
                    ? null
                    : XrefPreviewCache.Drawing(file, Model.Request.Document.Fonts, 340, 240, Dispatcher, picture =>
                    {
                        if (file == _previewed)
                        {
                            TitlePreview.Source = picture;
                        }
                    });
        }

        private void OnCloseRequested(object sender, EventArgs e) => Close();

        private void OnBrowse(object sender, RoutedEventArgs e) => Model.BrowseFolder();

        private void OnSelectLocation(object sender, RoutedEventArgs e) => Model.SelectLocation();

        private void OnCancel(object sender, RoutedEventArgs e) => Model.Cancel();

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }
    }
}
