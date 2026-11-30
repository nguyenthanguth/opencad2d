using System;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Makes the tests draw a text box's selection the way the app does (see <see cref="CadTextSelection"/>): WPF reads the switch
    /// the first time a text box is made, so it is set as the test assembly loads, before any test makes one.
    /// </summary>
    internal static class TextSelectionRendering
    {
        /// <summary>The name of the data of an AppDomain that keeps this assembly from setting the switch in it, to see what the app itself does.</summary>
        internal const string LeaveIt = "OpenCAD2D.LeaveTheSelectionSwitch";

        [ModuleInitializer]
        internal static void Install()
        {
            if (AppDomain.CurrentDomain.GetData(LeaveIt) == null)
            {
                CadTextSelection.UseWindowsRendering();
            }
        }
    }
}
