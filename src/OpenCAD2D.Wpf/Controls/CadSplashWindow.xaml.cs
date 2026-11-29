using System.Reflection;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The start-up window: 600 by 340, with no frame, the mark and name of the app, its version, the step the start is at and a
    /// bar. <see cref="CadSplash"/> makes and shows it on a thread of its own; it is not on the taskbar and, as every window with no frame, is moved by dragging it.
    /// </summary>
    internal partial class CadSplashWindow : Window
    {
        /// <summary>Makes the window at its first step: "Starting OpenCAD2D…", the bar empty.</summary>
        /// <param name="assembly">The app's assembly, whose version and copyright the window shows.</param>
        internal CadSplashWindow(Assembly assembly)
        {
            InitializeComponent();
            VersionText.Text = CadSplashText.VersionLine(assembly);
            CopyrightText.Text = CadSplashText.CopyrightLine(assembly);
            Apply(new CadStartStep("Starting OpenCAD2D…", 0));
        }

        /// <summary>Gets the window's content, so that a test can draw it with no window shown.</summary>
        internal FrameworkElement Body => Root;

        /// <summary>Shows a step: its line at the bottom left and the bar at its place.</summary>
        /// <param name="step">The step.</param>
        internal void Apply(CadStartStep step)
        {
            StepText.Text = step.Text;
            Fill.Width = CadSplashText.FillWidth(step);
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }
    }
}
