using System;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// How the app's text boxes draw the text they have selected. WPF's classic way paints the selection brush in a layer
    /// above the text, so that a brush with no transparency (the history above the command line uses a solid blue) hides the
    /// words it covers; the way Windows draws it paints the brush behind the text and the text over it in the box's
    /// <see cref="System.Windows.Controls.Primitives.TextBoxBase.SelectionTextBrush"/>. One switch of the runtime chooses,
    /// for the whole process, and WPF reads it the first time a text box is made, so it is set before any is.
    /// </summary>
    internal static class CadTextSelection
    {
        /// <summary>The name of the WPF switch that chooses the classic way, which is on by default; on .NET Framework 4.7.2 and later, and on .NET 5 and later.</summary>
        internal const string AdornerSwitch =
            "Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering";

        /// <summary>Makes every text box of the process draw its selection the way Windows does; it has no effect once a text box has been made.</summary>
        internal static void UseWindowsRendering() => AppContext.SetSwitch(AdornerSwitch, false);
    }
}
