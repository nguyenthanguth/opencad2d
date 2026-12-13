using System.Windows;
using System.Windows.Controls;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Whether the app shows tool tips, as AutoCAD's TOOLTIPS and Options' Show ToolTips. Off, no tool tip of any control opens: one
    /// handler on every element stops them as they are about to show, so that no control has to know.
    /// </summary>
    public static class CadToolTips
    {
        private static bool _registered;
        private static bool _shown = true;

        /// <summary>Gets or sets whether tool tips open: true by default. Set from the settings (<see cref="GlobalSettings.ShowToolTips"/>) when they are applied.</summary>
        public static bool IsShown
        {
            get => _shown;
            set
            {
                _shown = value;

                if (!_registered)
                {
                    _registered = true;
                    EventManager.RegisterClassHandler(
                        typeof(FrameworkElement),
                        ToolTipService.ToolTipOpeningEvent,
                        new ToolTipEventHandler(OnToolTipOpening)
                    );
                }
            }
        }

        private static void OnToolTipOpening(object sender, ToolTipEventArgs e)
        {
            if (!_shown)
            {
                e.Handled = true;
            }
        }
    }
}
