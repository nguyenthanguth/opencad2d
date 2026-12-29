using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The dialogs a tool of OpenCAD2D.Mgd asks for (<see cref="CadToolPick"/>): Select Color, Select Linetype and the
    /// Lineweight list, the window's own.
    /// </summary>
    internal static class CadToolPickDialog
    {
        /// <summary>Gets or sets what shows a dialog and waits, over a window of a handle; a test puts its own.</summary>
        internal static Func<Window, IntPtr, bool?> ShowDialog { get; set; } =
            (dialog, owner) =>
            {
                new WindowInteropHelper(dialog).Owner = owner;
                return dialog.ShowDialog();
            };

        /// <summary>Shows the dialog the tool asked for and writes the choice into it.</summary>
        /// <param name="owner">The app's window.</param>
        /// <param name="pick">What the tool asked.</param>
        /// <param name="document">The drawing.</param>
        /// <param name="lineweights">The drawing's lineweights as its dialogs list them, one of them picked.</param>
        internal static void Show(
            Window owner,
            CadToolPick pick,
            CadDocument document,
            Func<DxfLineWeight, LineweightSettingsViewModel> lineweights
        )
        {
            switch (pick.Kind)
            {
                case CadToolPickKind.Color:
                    var colour = new SelectColorViewModel(pick.Color, pick.OffersByLayerAndByBlock);
                    colour.OfferTabs(pick.IndexTab, pick.TrueColorTab);
                    pick.Accepted = Shown(new SelectColorWindow(colour), owner);
                    pick.Color = pick.Accepted ? colour.Color : pick.Color;
                    break;
                case CadToolPickKind.Linetype:
                    var linetype = new SelectLinetypeViewModel(
                        document,
                        pick.Linetype ?? document.Database.Celtype,
                        pick.OffersByLayerAndByBlock
                    );
                    pick.Accepted = Shown(new SelectLinetypeWindow(linetype), owner) && linetype.Linetype != null;
                    pick.Linetype = pick.Accepted ? linetype.Linetype : pick.Linetype;
                    break;
                default:
                    LineweightSettingsViewModel weight = lineweights(pick.Lineweight);
                    weight.PickOnly(pick.OffersByLayerAndByBlock);
                    var window = new LineweightSettingsWindow(weight) { Title = weight.Title, Width = 240 };
                    pick.Accepted = Shown(window, owner);
                    pick.Lineweight = pick.Accepted ? weight.Current : pick.Lineweight;
                    break;
            }
        }

        // Over the tool's own window where one is in front, else over the app's.
        private static bool Shown(Window dialog, Window owner)
        {
            IntPtr front = GetActiveWindow();
            return ShowDialog(
                    dialog,
                    front != IntPtr.Zero ? front
                        : owner == null ? IntPtr.Zero
                        : new WindowInteropHelper(owner).Handle
                ) == true;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();
    }
}
