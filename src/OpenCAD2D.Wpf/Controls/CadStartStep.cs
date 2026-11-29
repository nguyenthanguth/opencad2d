using System;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// One step of the start of the app, as <see cref="CadAppHost.StartProgress"/> reports it: the line the start-up window
    /// shows ("Loading plugins…") and how far along the bar is, 0 to 100. The last report of a start has 100, which closes the
    /// start-up window.
    /// </summary>
    public sealed class CadStartStep
    {
        /// <summary>Makes a step.</summary>
        /// <param name="text">The line naming the step, as "Reading settings…"; empty for the end of the start.</param>
        /// <param name="percent">How far along the bar is, from 0 to 100.</param>
        /// <exception cref="ArgumentNullException">Thrown when the text is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the percent is below 0 or above 100.</exception>
        public CadStartStep(string text, int percent)
        {
            Text = text ?? throw new ArgumentNullException(nameof(text));

            if (percent < 0 || percent > 100)
            {
                throw new ArgumentOutOfRangeException(nameof(percent), "The bar runs from 0 to 100 per cent.");
            }

            Percent = percent;
        }

        /// <summary>Gets the line naming the step, as "Reading settings…"; empty for <see cref="IsDone"/>.</summary>
        public string Text { get; }

        /// <summary>Gets how far along the bar is, from 0 to 100.</summary>
        public int Percent { get; }

        /// <summary>Gets whether this is the end of the start: the window is shown, and the start-up window goes.</summary>
        public bool IsDone => Percent >= 100;
    }

    /// <summary>
    /// The steps of the start of the app, in the order <see cref="CadAppHost.Run"/> does them, each with its fixed place on the
    /// bar: starting 0, the ribbon and palettes 5, the settings 40, the plugins 50, Python 75, a drawing 80, Remote 85, the window
    /// 95 and the end 100. A step the start skips (no Python, no drawing on the command line, Remote off) is not reported and the
    /// bar goes on to the next one. A report that would take the bar back is dropped. Nothing here uses a timer.
    /// </summary>
    internal sealed class CadStartSteps
    {
        private readonly Action<CadStartStep> _report;
        private int _percent = -1;

        /// <summary>Makes the reporter of one start.</summary>
        /// <param name="report">Where the steps go; null for a start that shows nothing.</param>
        internal CadStartSteps(Action<CadStartStep> report)
        {
            _report = report;
        }

        /// <summary>The program started and claims the app's launch channel: 0 %.</summary>
        internal void Starting() => Report("Starting OpenCAD2D…", 0);

        /// <summary>The view model, the window with its ribbon, palettes and themes: 5 %.</summary>
        internal void Ribbon() => Report("Building the ribbon and palettes…", 5);

        /// <summary>The Global settings are read and applied: 40 %.</summary>
        internal void Settings() => Report("Reading settings…", 40);

        /// <summary>The plugins of the Plugins folder and the startup list load: 50 %.</summary>
        internal void Plugins() => Report("Loading plugins…", 50);

        /// <summary>Python's commands are registered: 75 %.</summary>
        internal void Python() => Report("Preparing Python…", 75);

        /// <summary>A drawing of the command line is opened: 80 %; the file's name only, not its path.</summary>
        /// <param name="file">The path of the drawing.</param>
        internal void Opening(string file) => Report("Opening " + System.IO.Path.GetFileName(file) + "…", 80);

        /// <summary>The remote server starts: 85 %.</summary>
        internal void Remote() => Report("Starting Remote…", 85);

        /// <summary>The window is about to run: 95 %.</summary>
        internal void Window() => Report("Opening the window…", 95);

        /// <summary>The window has drawn its content (or the start was handed to a running app): 100 %, which closes the start-up window.</summary>
        internal void Done() => Report(string.Empty, 100);

        private void Report(string text, int percent)
        {
            if (_report == null || percent < _percent)
            {
                return;
            }

            _percent = percent;
            _report(new CadStartStep(text, percent));
        }
    }
}
