using System.Windows.Controls;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The panel over the canvas of a long work that can be stopped: its name, the share done, a bar (sweeping while the amount
    /// is not known, grey once cancelling), the count and "Press Esc to cancel". It reads the long work of its
    /// <see cref="MainViewModel"/>.
    /// </summary>
    public partial class CadLongWorkPanel : UserControl
    {
        /// <summary>Creates the panel.</summary>
        public CadLongWorkPanel()
        {
            InitializeComponent();
        }
    }
}
