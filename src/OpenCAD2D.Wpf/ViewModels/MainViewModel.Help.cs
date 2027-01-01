using System;

namespace OpenCAD2D.Wpf
{
    /// <summary>HELP and F1: the guide opened in the browser, as AutoCAD 2021's help is.</summary>
    public sealed partial class MainViewModel
    {
        /// <summary>
        /// Gets or sets how the window opens an address of the guide, for HELP and F1. The window leaves the one that starts the
        /// browser (the Help button of the plot dialogs opens its page the same way); a test sets its own, so that no browser
        /// opens. Null leaves HELP to write the address on the command line.
        /// </summary>
        public Action<string> OpenGuide { get; set; } = PlotHelp.Open;

        /// <summary>Gives <see cref="HelpSite"/> the setting Options' "Access online content when available" keeps, which every Help entry of the app reads through it.</summary>
        private void ConnectHelpSite() =>
            HelpSite.Current.OnlineAccess = OnlineAccessOf(new WeakReference<MainViewModel>(this));

        // The Help site lives as long as the process: it must not keep a closed window's model, so the model is held weakly. With
        // the model gone the site is on, as before any window was made.
        private static Func<bool> OnlineAccessOf(WeakReference<MainViewModel> window) =>
            () => !window.TryGetTarget(out MainViewModel model) || model._settings.AccessOnlineContent;

        /// <summary>HELP with no drawing open, as the Help button of the title bar runs it: the index of the guide, there being no command to name a page.</summary>
        private void HelpWithoutDocument()
        {
            string address = CadHelp.AddressFor(null);

            if (OpenGuide != null)
            {
                OpenGuide(address);
            }
            else
            {
                Say(CadTexts.Format("ui.main.the-guide-is-at", address));
            }
        }

        /// <summary>HELP asks for the guide at the page of the command running: the browser opens it.</summary>
        private void OnHelpRequested(CadUiRequestEventArgs e)
        {
            if (OpenGuide != null && e.Payload is string address)
            {
                OpenGuide(address);
                e.Handled = true;
            }
        }
    }
}
