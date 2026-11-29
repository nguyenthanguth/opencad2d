using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Where the keyboard goes once a drawing is shown. A drawing made, opened or switched to, the window activated again and
    /// the application menu closed give the keyboard to the canvas where nothing else holds it, so that a letter typed reaches the
    /// command line as in AutoCAD, with no click on the canvas first.
    /// </summary>
    public partial class CadWorkspace
    {
        private bool _canvasFocusQueued;
        private bool _canvasFocusForDrawing;

        /// <summary>
        /// Says whether the canvas takes the keyboard from what holds it now. Where nothing holds it (no element, or the window
        /// itself) the canvas does. Where a drawing was just shown it also takes it from a button, a list or the ribbon, which
        /// the user was last at, and not from a box the user types in (the command line, a value of Properties, a combo box).
        /// </summary>
        /// <param name="focused">The element that holds the keyboard now; null when none does.</param>
        /// <param name="drawingShown">Whether a drawing was just made, opened or switched to.</param>
        /// <returns>Whether the canvas takes the keyboard.</returns>
        internal static bool CanvasTakesKeyboard(IInputElement focused, bool drawingShown)
        {
            if (focused == null || focused is Window)
            {
                return true;
            }

            return drawingShown && !(focused is TextBoxBase) && !(focused is ComboBox) && !(focused is PasswordBox);
        }

        /// <summary>
        /// Says what holds the keyboard once the application menu is left out: where the menu is closed and the element holding it
        /// is inside the menu (its search box, which the popup may not have let go of yet), nothing holds it.
        /// </summary>
        /// <param name="focused">The element that holds the keyboard now; null when none does.</param>
        /// <param name="menu">The application menu.</param>
        /// <param name="menuOpen">Whether the menu's popup is open.</param>
        /// <returns>The element, or null where it is inside a menu that is closed.</returns>
        internal static IInputElement HeldOutsideClosedMenu(IInputElement focused, Visual menu, bool menuOpen) =>
            !menuOpen && focused is Visual held && menu.IsAncestorOf(held) ? null : focused;

        /// <summary>
        /// Gives the keyboard to the canvas once the layout and the bindings have settled, where <see cref="CanvasTakesKeyboard"/>
        /// says so and a drawing is shown. A call while one waits is merged into it, the drawing-shown reason kept.
        /// </summary>
        /// <param name="drawingShown">Whether a drawing was just made, opened or switched to.</param>
        private void QueueCanvasFocus(bool drawingShown)
        {
            _canvasFocusForDrawing |= drawingShown;

            if (_canvasFocusQueued)
            {
                return;
            }

            _canvasFocusQueued = true;
            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    bool forDrawing = _canvasFocusForDrawing;
                    _canvasFocusQueued = false;
                    _canvasFocusForDrawing = false;
                    FocusCanvas(forDrawing);
                }),
                DispatcherPriority.Background
            );
        }

        private void FocusCanvas(bool drawingShown)
        {
            if (_model == null || !_model.HasDocument || !CanvasView.IsVisible)
            {
                return;
            }

            // A window of the app other than this one, a palette or a dialog, holds the keyboard: the main window takes it back
            // when it is activated, which queues this again.
            Window window = Window.GetWindow(this);

            if (window != null && !window.IsActive)
            {
                return;
            }

            if (
                CanvasTakesKeyboard(
                    HeldOutsideClosedMenu(Keyboard.FocusedElement, AppMenu, AppMenuPopup.IsOpen),
                    drawingShown
                )
            )
            {
                Keyboard.Focus(CanvasView);
            }
        }

        /// <summary>The window was activated again, after a dialog closed or the user came back from another program.</summary>
        private void OnWindowActivated(object sender, EventArgs e) => QueueCanvasFocus(false);
    }
}
