using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Security Options, as AutoCAD 2021's dialog of the System tab: SECURELOAD, the trusted folders (TRUSTEDPATHS),
    /// LEGACYCODESEARCH and the files always loaded, over the settings the Options window edits. OK keeps what was changed
    /// until Apply or OK of Options takes it; Cancel gives it back (<see cref="GlobalSettingsViewModel.EndSubDialog"/>).
    /// </summary>
    public partial class SecurityOptionsWindow : Window
    {
        private readonly Func<string> _browseBefore;
        private readonly Func<string, bool> _confirmBefore;

        /// <summary>Makes the dialog over the view model of Options.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when it is null.</exception>
        public SecurityOptionsWindow(GlobalSettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;

            // Add folder… asks over this dialog while it is open, and over Options again once it is closed.
            _browseBefore = model.BrowseTrustedFolder;
            _confirmBefore = model.ConfirmWritableTrustedFolder;
            model.BrowseTrustedFolder = () =>
                CadFolderDialog.Pick(
                    this,
                    CadTexts.Get("ui.security-options.title.choose-a-folder-to-trust"),
                    null,
                    CadTexts.Get("ui.security-options.trust-this-folder")
                );
            model.ConfirmWritableTrustedFolder = folder => CadQuestionWindow.ConfirmWritableTrustedFolder(this, folder);
            Closed += (s, e) =>
            {
                model.BrowseTrustedFolder = _browseBefore;
                model.ConfirmWritableTrustedFolder = _confirmBefore;
            };
        }

        /// <summary>Gets the view model.</summary>
        public GlobalSettingsViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
