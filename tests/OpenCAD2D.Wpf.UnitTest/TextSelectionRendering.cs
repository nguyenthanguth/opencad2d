using System.Runtime.CompilerServices;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Makes the tests draw a text box's selection the way the app does (see <see cref="CadTextSelection"/>): WPF reads the switch
    /// the first time a text box is made, so it is set as the test assembly loads, before any test makes one.
    /// </summary>
    internal static class TextSelectionRendering
    {
        [ModuleInitializer]
        internal static void Install() => CadTextSelection.UseWindowsRendering();
    }
}
