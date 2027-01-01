using System;
using System.Reflection;

namespace OpenCAD2D.Wpf
{
    /// <summary>The words and measures of the start-up window that come from the app, not from a step.</summary>
    internal static class CadSplashText
    {
        /// <summary>The width of the bar's track in device-independent units: the window's 600 less its 1 pixel border on each side.</summary>
        internal const double TrackWidth = 598.0;

        /// <summary>
        /// The version line: "Version " and the three-part version of the assembly, as "Version 2.1.1".
        /// </summary>
        /// <param name="assembly">The app's assembly.</param>
        /// <returns>The line.</returns>
        internal static string VersionLine(Assembly assembly)
        {
            Version version = assembly.GetName().Version ?? new Version(0, 0, 0, 0);
            return CadTexts.Format("ui.splash-text.version", version.ToString(3));
        }

        /// <summary>
        /// The copyright line: the assembly's copyright and the licence, as "Copyright © 2026 Nguyen Thang · MIT License"; the
        /// licence alone where the assembly names no copyright.
        /// </summary>
        /// <param name="assembly">The app's assembly.</param>
        /// <returns>The line.</returns>
        internal static string CopyrightLine(Assembly assembly)
        {
            string copyright = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright?.Trim();
            return string.IsNullOrEmpty(copyright) ? "MIT License" : copyright + " · MIT License"; // not translated: a licence by its name
        }

        /// <summary>The width of the bar's fill for a step: its share of <see cref="TrackWidth"/>.</summary>
        /// <param name="step">The step.</param>
        /// <returns>The width, from 0 to <see cref="TrackWidth"/>.</returns>
        internal static double FillWidth(CadStartStep step) => TrackWidth * step.Percent / 100.0;
    }
}
