using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Options, as AutoCAD 2021's: 840 by 680, a header that names the profile and the drawing, the ten tabs (Files, Display,
    /// Open and Save, Plot and Publish, System, User Preferences, Drafting, Selection, Profiles and OpenCAD2D), the page of the
    /// one chosen, and OK, Cancel, Apply and Help at the foot. Security Options and Command Aliases and Keys open from buttons
    /// of their tabs as dialogs over the same settings. Its logic is <see cref="GlobalSettingsViewModel"/>.
    /// </summary>
    public partial class GlobalSettingsWindow : Window
    {
        private const string Guide =
            "https://nguyenthanguth.github.io/opencad2d/guides/presenter/app.html#global-settings";

        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when it is null.</exception>
        public GlobalSettingsWindow(GlobalSettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            model.BrowsePythonFile = PickPythonFile;
            model.PickColour = current => SelectColorWindow.PickTrueColor(this, current);
            model.BrowseTrustedFolder = PickTrustedFolder;
            model.ConfirmWritableTrustedFolder = folder => CadQuestionWindow.ConfirmWritableTrustedFolder(this, folder);
            model.BrowseFolder = PickFolder;
            model.BrowseFile = PickFile;
            model.ChooseProfileExportFile = ChooseProfileToWrite;
            model.ChooseProfileImportFile = ChooseProfileToRead;
            model.OpenFolder = OpenInExplorer;
            model.ShowPlotStamp = dialog => PlotStampWindow.Show(this, dialog);
            model.ShowPlotStyles = dialog =>
            {
                dialog.ShowEditor = editor => PlotStyleEditorWindow.Show(this, editor);
                dialog.ShowNew = made => PlotStyleNewWindow.Show(this, made);
                return PlotStylesWindow.Show(this, dialog);
            };
            model.ShowLineweightSettings = dialog => LineweightSettingsWindow.Show(this, dialog);
            model.ShowScaleList = dialog => ScaleListEditWindow.Show(this, dialog);
            model.SubDialogRequested += (s, dialog) => ShowSubDialog(dialog);
            model.CloseRequested += (s, done) =>
            {
                if (IsVisible)
                {
                    Close();
                }
            };
            Loaded += (s, e) =>
            {
                OptionsSubDialog pending = model.TakePendingSubDialog();

                if (pending != OptionsSubDialog.None)
                {
                    ShowSubDialog(pending);
                }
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

        /// <summary>Help: the guide's page on Options.</summary>
        private void OnHelp(object sender, RoutedEventArgs e) => PlotHelp.Open(Guide);

        /// <summary>Shows Security Options, Command Aliases and Keys, Drawing Window Colors, Plot Style Table Settings, Hidden Message Settings, Right-Click Customization, Field Update Settings or Grip Colors over this window; Cancel of it gives the settings back as it found them.</summary>
        private void ShowSubDialog(OptionsSubDialog which)
        {
            if (which == OptionsSubDialog.None)
            {
                return;
            }

            Model.BeginSubDialog(which);
            Window dialog;

            switch (which)
            {
                case OptionsSubDialog.SecurityOptions:
                    dialog = new SecurityOptionsWindow(Model);
                    break;
                case OptionsSubDialog.DrawingWindowColors:
                    dialog = new DrawingWindowColorsWindow(Model);
                    break;
                case OptionsSubDialog.PlotStyleTableSettings:
                    dialog = new PlotStyleTableSettingsWindow(Model);
                    break;
                case OptionsSubDialog.HiddenMessages:
                    dialog = new HiddenMessagesWindow(Model);
                    break;
                case OptionsSubDialog.RightClickCustomization:
                    dialog = new RightClickCustomizationWindow(Model);
                    break;
                case OptionsSubDialog.FieldUpdateSettings:
                    dialog = new FieldUpdateSettingsWindow(Model);
                    break;
                case OptionsSubDialog.GripColors:
                    dialog = new GripColorsWindow(Model);
                    break;
                default:
                    dialog = new CommandAliasesWindow(Model);
                    break;
            }

            dialog.Owner = this;
            Model.EndSubDialog(dialog.ShowDialog() == true);
        }

        /// <summary>Browse… of the Python Executable entry: a python.exe; null where none was chosen.</summary>
        private string PickPythonFile()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.global-settings.python-exe-python-exe-programs-exe")),
                Title = CadUiLanguage.Show(CadTexts.Get("ui.global-settings.title.select-python")),
            };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        /// <summary>
        /// Add… of Trusted Locations: a folder dialog chooses the folder, so that one the user cannot write in, such as a folder
        /// of Program Files, can be chosen (the app's .NET 8 build). For .NET Framework's WPF, which has no folder dialog, a Save
        /// dialog chooses it, as the Plugin manager's does; null where none was chosen.
        /// </summary>
        private string PickTrustedFolder() =>
            CadFolderDialog.Pick(
                this,
                CadTexts.Get("ui.global-settings.title.choose-a-folder-to-trust"),
                null,
                CadTexts.Get("ui.global-settings.trust-this-folder")
            );

        /// <summary>Browse… and Add… of a folder entry of the Files tab; null where none was chosen.</summary>
        private string PickFolder() =>
            CadFolderDialog.Pick(
                this,
                CadTexts.Get("ui.global-settings.title.choose-a-folder"),
                null,
                CadTexts.Get("ui.global-settings.use-this-folder")
            );

        /// <summary>Browse… of a file entry of the Files tab, given the filter of the dialog; null where none was chosen.</summary>
        private string PickFile(string filter)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = string.IsNullOrEmpty(filter)
                    ? CadUiLanguage.Show(CadTexts.Get("ui.global-settings.all-files"))
                    : CadUiLanguage.Show(filter),
                Title = CadUiLanguage.Show(CadTexts.Get("ui.global-settings.title.select-a-file")),
            };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        /// <summary>Export… of Profiles: the .json file the copy of the settings is written to; null where none was chosen.</summary>
        private string ChooseProfileToWrite()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.global-settings.opencad2d-settings-json-json")),
                FileName = "OpenCAD2D-settings.json",
                Title = CadUiLanguage.Show(CadTexts.Get("ui.global-settings.title.export-the-settings")),
                DefaultExt = ".json",
                OverwritePrompt = true,
            };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        /// <summary>Import… of Profiles: the .json file a copy of the settings is read from; null where none was chosen.</summary>
        private string ChooseProfileToRead()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.global-settings.opencad2d-settings-json-json-all-files")),
                Title = CadUiLanguage.Show(CadTexts.Get("ui.global-settings.title.import-the-settings")),
            };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        /// <summary>Open folder: the folder shown in Explorer; a folder that cannot be opened is passed over.</summary>
        private static void OpenInExplorer(string folder)
        {
            try
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true }
                );
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException)
            {
                GeometryHelperLog.Debug("GlobalSettingsWindow: " + folder + " was not opened (" + e.Message + ").");
            }
        }

        /// <summary>The box of an entry edited in place takes the keyboard where it appears, its text selected.</summary>
        private void OnNodeEditShown(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is TextBox box && box.IsVisible)
            {
                box.Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        box.Focus();
                        box.SelectAll();
                    }),
                    System.Windows.Threading.DispatcherPriority.Input
                );
            }
        }

        /// <summary>Enter takes what was typed into the entry; Esc keeps the value it had.</summary>
        private void OnNodeEditKey(object sender, KeyEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is OptionsFileNode node))
            {
                return;
            }

            if (e.Key == Key.Enter)
            {
                node.CommitEdit();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                node.CancelEdit();
                e.Handled = true;
            }
        }

        /// <summary>Leaving the box takes what was typed, as Enter does.</summary>
        private void OnNodeEditLeft(object sender, KeyboardFocusChangedEventArgs e) =>
            ((sender as FrameworkElement)?.DataContext as OptionsFileNode)?.CommitEdit();

        /// <summary>The list of fonts scrolls by families, so that only those shown are drawn, each in its own face.</summary>
        private void OnFontDropDownOpened(object sender, EventArgs e)
        {
            if (
                sender is ComboBox box
                && box.Template.FindName("PART_Popup", box) is Popup popup
                && FindScrollViewer(popup.Child) is ScrollViewer scroll
            )
            {
                scroll.CanContentScroll = true;
            }
        }

        private static ScrollViewer FindScrollViewer(DependencyObject root)
        {
            if (root is ScrollViewer found)
            {
                return found;
            }

            for (int i = 0; root != null && i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                ScrollViewer below = FindScrollViewer(VisualTreeHelper.GetChild(root, i));

                if (below != null)
                {
                    return below;
                }
            }

            return null;
        }
    }
}
