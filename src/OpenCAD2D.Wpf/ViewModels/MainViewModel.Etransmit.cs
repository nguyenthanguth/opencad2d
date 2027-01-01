using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// ETRANSMIT in the window: the drawing saved first where it must be, Create Transmittal, then the package written with
    /// the status bar's meter, stopped by Esc. The window's parts are functions the workspace sets, so that a test drives
    /// them with none.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>Gets or sets how the workspace shows ETRANSMIT's Create Transmittal: true when OK was pressed.</summary>
        public Func<EtransmitViewModel, bool> ShowEtransmit { get; set; }

        /// <summary>Gets or sets how ETRANSMIT asks to save the drawing first: true to save it.</summary>
        public Func<CadDocument, bool> ConfirmEtransmitSave { get; set; }

        /// <summary>Gets or sets how ETRANSMIT asks, once, whether to overwrite the files of the names given: true to.</summary>
        public Func<IReadOnlyList<string>, bool> ConfirmEtransmitOverwrite { get; set; }

        /// <summary>Gets or sets how long work is run so that Esc stops it; with none it is run at once.</summary>
        public Action<Action<IProgress<double>, CancellationToken>, IProgress<double>> RunStoppable { get; set; }

        private void OnEtransmitRequested(CadUiRequestEventArgs e)
        {
            if (ShowEtransmit == null || Document == null)
            {
                return;
            }

            e.Handled = true;
            CadDocument document = Document;

            string silent = document.HasFile ? CadShareProbe.Shared.Silence(document.FileName) : null;

            if (silent != null)
            {
                Say(silent);
                return;
            }

            if (document.HasFile && !File.Exists(CadSettingsFile.LongIfNeeded(document.FileName)))
            {
                Say(CadTexts.Format("ui.main.not-found", document.FileName));
                return;
            }

            if (
                (!document.HasFile || document.IsModified)
                && (ConfirmEtransmitSave?.Invoke(document) != true || !Save() || document.IsModified)
            )
            {
                CancelTransmittal();
                return;
            }

            var dialog = new EtransmitViewModel(document, _settings.TransmittalSetups, TransmittalPlotStyleFolder());
            bool accepted = ShowEtransmit(dialog);

            // The setups are kept however the dialog is left.
            ChangeSettings(_ => { }, CadTexts.Get("ui.main.the-transmittal-setups"));

            if (!accepted || dialog.PackagePath == null)
            {
                CancelTransmittal();
                return;
            }

            if (MayWrite(dialog.Transmittal, dialog.Files, dialog.PackagePath))
            {
                RunTransmittal(dialog.Transmittal, dialog.Files, dialog.PackagePath);
            }
        }

        // Cancelled in a window, the transmittal writes no drawing and its command makes no undo step.
        private void CancelTransmittal()
        {
            Say(CadTexts.Get("ui.main.the-transmittal-was-canceled"));
            Session.LeaveNoStep();
        }

        /// <summary>
        /// Whether the package may be written: it has the drawing, it is over none of its own files, and what else is there
        /// the user lets it replace, asked once with the names. A read-only file is always asked about.
        /// </summary>
        private bool MayWrite(CadTransmittal transmittal, IReadOnlyList<CadTransmittalFile> files, string path)
        {
            IReadOnlyList<CadTransmittal.Target> existing;

            try
            {
                if (transmittal.WithoutDrawing(files) is string without)
                {
                    Say(without);
                    return false;
                }

                existing = transmittal.ExistingTargets(files, path);
            }
            catch (Exception exception) when (IsSheetSetPublishFailure(exception))
            {
                Say(CadTexts.Format("ui.main.transmittal-creation-failed", exception.Message));
                return false;
            }

            // A zip's own name was asked over by the file dialog, and "Overwrite if necessary" asks nothing.
            bool silent =
                transmittal.Setup.NameRule == CadTransmittalNameRule.Overwrite
                || (
                    transmittal.Setup.PackageType == CadTransmittalPackageType.Zip
                    && transmittal.Setup.NameRule == CadTransmittalNameRule.Prompt
                );

            if (existing.Count == 0 || silent && !existing.Any(t => t.IsReadOnly))
            {
                return true;
            }

            List<string> names = existing.Where(t => !silent || t.IsReadOnly).Select(t => t.Path).ToList();

            if (ConfirmEtransmitOverwrite?.Invoke(names) != true)
            {
                CancelTransmittal();
                return false;
            }

            foreach (CadTransmittal.Target target in existing.Where(t => t.IsReadOnly))
            {
                transmittal.ReadOnlyReplaced.Add(target.Path);
            }

            return true;
        }

        /// <summary>A setup chosen with CHoose at the command line is kept in the settings at once.</summary>
        private void OnEtransmitSetupsRequested(CadUiRequestEventArgs e)
        {
            e.Handled = true;
            ChangeSettings(_ => { }, CadTexts.Get("ui.main.the-transmittal-setups"));
        }

        /// <summary>The long part of a typed -ETRANSMIT or of STLOUT, run under a meter so that Esc stops it.</summary>
        private void OnStoppableRunRequested(CadUiRequestEventArgs e, string title)
        {
            if (RunStoppable == null || !(e.Payload is Action<IProgress<double>, CancellationToken> work))
            {
                return;
            }

            e.Handled = true;

            using (CadProgressMeter meter = Progress.Start(title, null, true))
            {
                RunHeld(work, meter);
            }
        }

        private void RunTransmittal(CadTransmittal transmittal, IReadOnlyList<CadTransmittalFile> files, string path)
        {
            CadTransmittalResult result = null;

            try
            {
                using (
                    CadProgressMeter meter = Progress.Start(
                        CadTexts.Format("ui.main.creating", Path.GetFileName(path)),
                        null,
                        true
                    )
                )
                {
                    void Write(IProgress<double> share, CancellationToken stop) =>
                        result = transmittal.Write(files, path, share, stop);

                    if (RunStoppable == null)
                    {
                        Write(meter, CancellationToken.None);
                    }
                    else
                    {
                        RunHeld(Write, meter);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                CancelTransmittal();
                return;
            }
            catch (Exception exception) when (IsSheetSetPublishFailure(exception))
            {
                GeometryHelperLog.Warn("MainViewModel: the transmittal was not made.", exception);
                Say(CadTexts.Format("ui.main.transmittal-creation-failed", exception.Message));
                return;
            }

            foreach (CadTransmittalFile file in files.Where(f => !f.IsFound))
            {
                Say(CadTexts.Line("ui.main.not-found", file.Reference));
            }

            foreach (string change in result.Changes)
            {
                Say(change);
            }

            Say(CadTexts.Format("ui.main.transmittal-created", result.ZipPath));
        }
    }
}
