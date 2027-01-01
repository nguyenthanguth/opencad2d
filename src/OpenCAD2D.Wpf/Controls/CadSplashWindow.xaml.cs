using System.Reflection;
using System.Windows;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The start-up window: 600 by 340, with no frame, the mark and name of the app, its version, the step the start is at and a
    /// bar. <see cref="CadSplash"/> makes and shows it on a thread of its own; it is not on the taskbar and does not move, as AutoCAD's does not.
    /// </summary>
    internal partial class CadSplashWindow : Window
    {
        /// <summary>Makes the window at its first step: "Starting " and the app's name, the bar empty.</summary>
        /// <param name="assembly">The app's assembly, whose version and copyright the window shows.</param>
        /// <param name="appName">The name of the app, as "OpenCAD2D", for the first step.</param>
        internal CadSplashWindow(Assembly assembly, string appName)
        {
            InitializeComponent();
            VersionText.Text = CadUiLanguage.Show(CadSplashText.VersionLine(assembly));
            CopyrightText.Text = CadUiLanguage.Show(CadSplashText.CopyrightLine(assembly));
            Apply(new CadStartStep(CadTexts.Format("ui.splash.starting", appName), 0));
        }

        /// <summary>Gets the window's content, so that a test can draw it with no window shown.</summary>
        internal FrameworkElement Body => Root;

        /// <summary>Shows a step: its line at the bottom left and the bar at its place.</summary>
        /// <param name="step">The step.</param>
        internal void Apply(CadStartStep step)
        {
            StepText.Text = CadUiLanguage.Show(step.Text);
            Fill.Width = CadSplashText.FillWidth(step);
        }
    }
}
