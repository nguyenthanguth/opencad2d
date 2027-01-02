using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>ETRANSMIT's Create Transmittal, as AutoCAD 2021's with what OpenCAD2D keeps of it; its logic is <see cref="EtransmitViewModel"/>.</summary>
    public partial class EtransmitWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public EtransmitWindow(EtransmitViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;

            if (model.AskPackagePath == null)
            {
                model.AskPackagePath = AskPackage;
            }

            if (model.ShowReport == null)
            {
                model.ShowReport = text =>
                {
                    TransmittalReportWindow report = TransmittalReportWindow.ForTransmittal(
                        text,
                        model.Transmittal.ReportPath(),
                        path => model.Transmittal.RefuseSource(model.Files, path)
                    );
                    report.Owner = this;
                    report.ShowDialog();
                };
            }
        }

        /// <summary>How the folder of a set of files is picked: the owner, the title and the folder to start in.</summary>
        internal Func<Window, string, string, string> PickFolder { get; set; } =
            (owner, title, start) => CadFolderDialog.Pick(owner, title, start);

        /// <summary>Gets the view model.</summary>
        public EtransmitViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        /// <returns>True when it was closed by OK.</returns>
        public static bool Show(Window owner, EtransmitViewModel model) =>
            new EtransmitWindow(model) { Owner = owner }.ShowDialog() == true;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

        private string AskPackage(string offered)
        {
            bool zip = Model.Transmittal.Setup.PackageType == SheetSets.CadTransmittalPackageType.Zip;

            if (!zip)
            {
                // The files go into the folder picked.
                return PickFolder(
                    this,
                    CadTexts.Get("ui.etransmit.specify-location-folder"),
                    Model.Transmittal.PackageFolder
                );
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = CadUiLanguage.Show(CadTexts.Get("ui.etransmit.title.specify-zip-file")),
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.etransmit.zip-file-zip-zip")),
                DefaultExt = ".zip",
            };
            CadGetFileDialog.ApplyInitialPath(dialog, offered, setDirectory: true);
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        private void OnChevronDown(object sender, MouseButtonEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is EtransmitNode node && node.IsExpandable)
            {
                node.IsExpanded = !node.IsExpanded;
                e.Handled = true;
            }
        }

        private void OnAddFile(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = CadUiLanguage.Show(CadTexts.Get("ui.etransmit.title.add-file-to-transmittal")),
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.etransmit.all-files")),
                Multiselect = true,
            };

            if (dialog.ShowDialog(this) == true)
            {
                Model.AddFiles(dialog.FileNames);
            }
        }

        private void OnSetups(object sender, RoutedEventArgs e)
        {
            EtransmitSetupsWindow.Show(
                this,
                new EtransmitSetupsViewModel(Model.Setups, Model.Transmittal?.DrawingPath)
            );

            // The names, the current setup and its values may have changed.
            Model.SetupsChanged();
        }

        private void OnViewReport(object sender, RoutedEventArgs e) => Model.ViewReport();

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (Model.Accept())
            {
                DialogResult = true;
            }
        }
    }
}
