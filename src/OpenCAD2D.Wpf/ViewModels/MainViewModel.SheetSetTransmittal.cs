using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// eTransmit of a sheet set from the Sheet List (A12 5b): the eTransmit item of its menus calls
    /// <see cref="TransmitSheetSet"/>, which shows Create Transmittal over the sheets chosen and, once OK has written the zip, says
    /// on the command line what was written and what was changed in the copies. The window is shown through a function the
    /// workspace sets, so that a test drives it with none.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>Gets or sets how the workspace shows Create Transmittal: true when OK was pressed and the zip was written (<see cref="TransmittalViewModel.Result"/>).</summary>
        public Func<TransmittalViewModel, bool> ShowTransmittal { get; set; }

        /// <summary>
        /// eTransmit… of the Sheet List: Create Transmittal over the sheets under the rows chosen (all of the set where none is), the
        /// zip written beside the .dst or where the dialog says. The plot style tables are looked for in the plot style folder of the
        /// document open, or of Global settings where none is; the font files, in its support folders. Says the zip written and the
        /// files, then each change made in the copies.
        /// </summary>
        /// <param name="file">The sheet set's file; it is reloaded first where it has changed on disk.</param>
        /// <param name="selection">The selected sheets, subsets and the set; null or empty for the whole set.</param>
        /// <exception cref="ArgumentNullException">Thrown when the file is null.</exception>
        public void TransmitSheetSet(CadSheetSetFile file, IReadOnlyList<CadSheetComponent> selection)
        {
            if (file == null)
            {
                throw new ArgumentNullException(nameof(file));
            }

            if (ShowTransmittal == null)
            {
                Say(CadTexts.Get("ui.main.create-transmittal-has-no-window-to"));
                return;
            }

            try
            {
                var transmittal = new CadTransmittal(file, TransmittalPlotStyleFolder(), Document?.SupportFolders);
                var dialog = new TransmittalViewModel(transmittal, selection);

                if (!ShowTransmittal(dialog) || dialog.Result == null)
                {
                    Say(CadTexts.Get("ui.main.the-transmittal-was-canceled"));
                    return;
                }

                SayTransmittalResult(dialog.Result);
            }
            catch (Exception exception) when (IsSheetSetPublishFailure(exception))
            {
                GeometryHelperLog.Warn("MainViewModel: the sheet set transmittal was not made.", exception);
                Say(CadTexts.Format("ui.main.the-transmittal-failed", exception.Message));
            }
        }

        /// <summary>Gets the plot style folder used by eTransmit: the open document's folder, else the resolved global settings folder.</summary>
        internal string TransmittalPlotStyleFolder()
        {
            string styles = Document?.PlotStyleFolder;
            if (string.IsNullOrWhiteSpace(styles))
            {
                styles = CadPlotStyleFolder.Resolve(_settings.PlotStyleFolder, SettingsPath);
            }

            return styles;
        }

        /// <summary>Says on the command line what an eTransmit wrote and each path or field change made in the copies.</summary>
        /// <param name="result">The written transmittal result.</param>
        internal void SayTransmittalResult(CadTransmittalResult result)
        {
            Say(
                CadTexts.Plural(
                    "ui.main.transmittal-written-files",
                    result.FileCount,
                    result.ZipPath,
                    result.FileCount.ToString(CultureInfo.InvariantCulture),
                    CadTransmittalFile.SizeOf(result.ZipSize)
                )
            );

            foreach (string change in result.Changes)
            {
                Say(change);
            }
        }

        /// <summary>
        /// Where <paramref name="path"/> is open in this session with unsaved changes, asks <see cref="AskSaveChanges"/> whether
        /// to save it first before eTransmit packages it: Save saves the file (restoring the previously shown drawing), DontSave
        /// packages the file on disk as it is, and Cancel stops the transmittal.
        /// </summary>
        /// <param name="path">The drawing file path.</param>
        /// <returns>Whether eTransmit should continue.</returns>
        internal bool ConfirmSaveBeforeTransmittal(string path)
        {
            CadDocument open = OpenDocumentOf(path);
            if (open == null || !open.IsModified)
            {
                return true;
            }

            CadSaveChoice choice = AskSaveChanges?.Invoke(open) ?? CadSaveChoice.Cancel;
            if (choice == CadSaveChoice.Cancel)
            {
                Say(CadTexts.Get("ui.main.the-transmittal-was-canceled"));
                return false;
            }

            if (choice == CadSaveChoice.DontSave)
            {
                return true;
            }

            KnownFile file = _files.Values.FirstOrDefault(f => f.Document == open);
            if (file == null)
            {
                return true;
            }

            KnownFile shown = _current;
            bool saved = SaveFile(file);
            ShowAgain(shown, file);

            if (!saved)
            {
                Say(CadTexts.Get("ui.main.the-transmittal-was-canceled"));
                return false;
            }

            return true;
        }
    }
}
