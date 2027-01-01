using System.Windows.Input;
using OpenCAD2D.Updates;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The notice the start-up check shows by the status bar when it finds a release newer than the running app and not the one the
    /// user skipped: "OpenCAD2D 3.2.0 is available", "You have 3.1.0.", a Details button that opens Check for Updates at the
    /// release (no new request) and an x that hides the notice until the next start. It never takes the keyboard.
    /// </summary>
    public sealed class UpdateNoticeViewModel
    {
        private readonly MainViewModel _model;

        internal UpdateNoticeViewModel(MainViewModel model, UpdateRelease release)
        {
            _model = model;
            Release = release;
            Headline = CadTexts.Format("ui.update-notice.opencad2d-is-available", release.Version);
            Detail = CadTexts.Format("ui.update-notice.you-have", model.UpdateCurrentVersion);
            DetailsCommand = new DelegateCommand(_ => _model.ShowUpdateNoticeDetails());
            CloseCommand = new DelegateCommand(_ => _model.DismissUpdateNotice());
        }

        /// <summary>Gets the release found.</summary>
        internal UpdateRelease Release { get; }

        /// <summary>Gets the bold line, as <c>OpenCAD2D 3.2.0 is available</c>.</summary>
        public string Headline { get; }

        /// <summary>Gets the muted line, as <c>You have 3.1.0.</c>.</summary>
        public string Detail { get; }

        /// <summary>Gets the command of Details: Check for Updates, at the release found, and the notice hidden.</summary>
        public ICommand DetailsCommand { get; }

        /// <summary>Gets the command of the x: the notice hidden until the next start.</summary>
        public ICommand CloseCommand { get; }
    }
}
