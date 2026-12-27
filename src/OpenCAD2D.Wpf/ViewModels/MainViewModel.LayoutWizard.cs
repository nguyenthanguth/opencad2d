using System;

namespace OpenCAD2D.Wpf
{
    public sealed partial class MainViewModel
    {
        // The wizard open, kept while its Select location is picked on the canvas, so that it comes back at its step.
        private LayoutWizardViewModel _layoutWizard;

        /// <summary>
        /// Gets or sets how the window shows the Create Layout wizard until it closes; null where no window does, when
        /// LAYOUTWIZARD says so.
        /// </summary>
        public Action<LayoutWizardViewModel> ShowLayoutWizard { get; set; }

        private void OnLayoutWizardRequested(CadUiRequestEventArgs e)
        {
            if (ShowLayoutWizard == null || !(e.Payload is CadLayoutWizardRequest request))
            {
                return;
            }

            if (!ReferenceEquals(_layoutWizard?.Request, request))
            {
                _layoutWizard = new LayoutWizardViewModel(
                    request,
                    DialogPrinters(null),
                    _settings.EffectiveTemplateFolder
                );
            }

            _layoutWizard.Shown();
            ShowLayoutWizard(_layoutWizard);

            if (request.Action != CadDialogAction.PickPoint)
            {
                _layoutWizard = null;
            }

            e.Handled = true;
        }
    }
}
