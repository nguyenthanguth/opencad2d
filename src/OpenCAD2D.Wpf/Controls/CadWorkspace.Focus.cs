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
    /// command line as in AutoCAD, with no click on the canvas first. The element the focus scope remembers is read as well as the
    /// one that holds the keyboard, as the keyboard can leave the window for a moment (under load, on the way to another window) with
    /// the command line still the user's. A workspace with no window of its own around it, hosted in another program, is careful
    /// (<see cref="MayTakeWithoutWindow"/>).
    /// </summary>
    public partial class CadWorkspace
    {
        private bool _canvasFocusQueued;
        private bool _canvasFocusForDrawing;
        private bool _ribbonFocusQueued;

        /// <summary>
        /// A combo box of the ribbon, the first time it holds the keyboard, is set to give the keyboard back to the canvas when its
        /// list closes.
        /// </summary>
        private void OnRibbonGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            DependencyObject element = e.OriginalSource as DependencyObject;

            while (element != null && !(element is ComboBox))
            {
                element = VisualTreeHelper.GetParent(element);
            }

            if (element is ComboBox box)
            {
                box.DropDownClosed -= OnRibbonComboClosed;
                box.DropDownClosed += OnRibbonComboClosed;
            }
        }

        /// <summary>
        /// A button of the ribbon takes no keyboard, so a box of the ribbon the keyboard is in never loses it to the click, and its
        /// text (bound to be set on losing the keyboard) would be left unset as the button acts: the text is set first, but only
        /// where it was changed, and not by a click inside the box itself (a click for the caret leaves a half-typed number alone).
        /// </summary>
        private void OnRibbonMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (
                Keyboard.FocusedElement is TextBox box
                && RibbonArea.IsAncestorOf(box)
                && !(e.OriginalSource is Visual clicked && (ReferenceEquals(clicked, box) || box.IsAncestorOf(clicked)))
                && box.GetBindingExpression(TextBox.TextProperty)?.IsDirty == true
            )
            {
                CommitOnEnter.FlushFocusedText();
            }
        }

        // A box of a tool's ribbon tab is done with: Enter took its words or Esc put the old ones back.
        private void OnToolBoxFinished(object sender, RoutedEventArgs e) => QueueRibbonFocusReturn();

        private void OnRibbonComboClosed(object sender, EventArgs e)
        {
            // Only where the keyboard was in the ribbon as the list closed: a click on the command line closes the list too.
            if (KeyboardIsInRibbon)
            {
                QueueRibbonFocusReturn();
            }
        }

        /// <summary>Whether the keyboard is in the ribbon (its list of a combo box included) or has fallen to the workspace itself.</summary>
        private bool KeyboardIsInRibbon =>
            RibbonBody.IsKeyboardFocusWithin || ReferenceEquals(Keyboard.FocusedElement, this);

        /// <summary>
        /// Esc in a combo box of the ribbon (its box or an item of its list) shuts the list and gives the keyboard back to the canvas,
        /// as the closing of the list does.
        /// </summary>
        private void ReturnKeyboardFromRibbonCombo()
        {
            ComboBox box =
                Keyboard.FocusedElement as ComboBox
                ?? (
                    Keyboard.FocusedElement is ComboBoxItem item
                        ? ItemsControl.ItemsControlFromItemContainer(item) as ComboBox
                        : null
                );

            if (box != null && RibbonBody.IsAncestorOf(box))
            {
                box.IsDropDownOpen = false;
                QueueRibbonFocusReturn();
            }
        }

        /// <summary>
        /// Gives the keyboard to the canvas once the list of a ribbon combo box has gone, so that the letters typed next reach the
        /// command line and are not taken by the combo box as a search; not where the keyboard has moved on to another box (the
        /// command line, a value of Properties) by then, and not while the Text Editor tab is up, where the keyboard is the editor's.
        /// </summary>
        private void QueueRibbonFocusReturn()
        {
            if (_ribbonFocusQueued)
            {
                return;
            }

            _ribbonFocusQueued = true;
            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    _ribbonFocusQueued = false;

                    if (
                        _model != null
                        && _model.HasDocument
                        && _model.TextEditor == null
                        && CanvasView.IsVisible
                        && KeyboardIsInRibbon
                    )
                    {
                        Keyboard.Focus(CanvasView);
                    }
                }),
                DispatcherPriority.Background
            );
        }

        /// <summary>
        /// Says whether the canvas takes the keyboard. Where nothing holds it (no element, or the window itself) the canvas takes
        /// it, unless the focus scope still remembers a box the user types in that can take it back, shown and enabled (the keyboard
        /// left the window for a moment, as under load or on the way to another window, and the command line is still the user's;
        /// a command line hidden by COMMANDLINEHIDE is remembered too, but cannot take it back, so it keeps nothing). Where a drawing was just shown
        /// it also takes it from a button, a list or the ribbon, which the user was last at, and not from a box the user types in
        /// (the command line, a value of Properties, a combo box, the in-place text editor).
        /// </summary>
        /// <param name="focused">The element that holds the keyboard now; null when none does.</param>
        /// <param name="logical">The element the focus scope remembers as focused; null when none.</param>
        /// <param name="drawingShown">Whether a drawing was just made, opened or switched to.</param>
        /// <returns>Whether the canvas takes the keyboard.</returns>
        internal static bool CanvasTakesKeyboard(IInputElement focused, IInputElement logical, bool drawingShown)
        {
            if (focused == null || focused is Window)
            {
                return !(IsTypedIn(logical) && logical is UIElement box && box.IsVisible && box.IsEnabled);
            }

            return drawingShown && !IsTypedIn(focused);
        }

        /// <summary>
        /// Says whether a workspace with no window of its own around it (hosted in another program's window, as in Tekla
        /// Structures) may take the keyboard. It does only when a drawing was just shown, and only where the keyboard is already
        /// in the workspace, or is nowhere and the focus scope remembers an element of the workspace: never where the keyboard is
        /// in the other program's own controls, which hold it with no element of WPF.
        /// </summary>
        /// <param name="drawingShown">Whether a drawing was just made, opened or switched to.</param>
        /// <param name="keyboardWithin">Whether the keyboard is in the workspace.</param>
        /// <param name="focused">The element that holds the keyboard now; null when none does.</param>
        /// <param name="logical">The element the focus scope remembers as focused; null when none.</param>
        /// <param name="workspace">The workspace.</param>
        /// <returns>Whether the canvas may take the keyboard.</returns>
        internal static bool MayTakeWithoutWindow(
            bool drawingShown,
            bool keyboardWithin,
            IInputElement focused,
            IInputElement logical,
            Visual workspace
        ) =>
            drawingShown
            && (keyboardWithin || (focused == null && logical is Visual shown && workspace.IsAncestorOf(shown)));

        /// <summary>
        /// The whole decision of <see cref="FocusCanvas"/>: whether the canvas takes the keyboard now. Never while the window it is in
        /// is not the active one (a dialog or a palette holds the keyboard; the window asks again when it is activated). A workspace
        /// with no window is careful (<see cref="MayTakeWithoutWindow"/>). Otherwise <see cref="CanvasTakesKeyboard"/> says.
        /// </summary>
        /// <param name="hasWindow">Whether the workspace is in a window.</param>
        /// <param name="windowActive">Whether that window is the active one; not asked where there is no window.</param>
        /// <param name="drawingShown">Whether a drawing was just made, opened or switched to.</param>
        /// <param name="keyboardWithin">Whether the keyboard is in the workspace.</param>
        /// <param name="focused">The element that holds the keyboard now, the application menu left out; null when none does.</param>
        /// <param name="logical">The element the focus scope remembers as focused, the menu left out; null when none.</param>
        /// <param name="workspace">The workspace.</param>
        /// <returns>Whether the canvas takes the keyboard.</returns>
        internal static bool ShouldTakeCanvas(
            bool hasWindow,
            bool windowActive,
            bool drawingShown,
            bool keyboardWithin,
            IInputElement focused,
            IInputElement logical,
            Visual workspace
        )
        {
            if (
                hasWindow
                    ? !windowActive
                    : !MayTakeWithoutWindow(drawingShown, keyboardWithin, focused, logical, workspace)
            )
            {
                return false;
            }

            return CanvasTakesKeyboard(focused, logical, drawingShown);
        }

        private static bool IsTypedIn(IInputElement element) =>
            element is TextBoxBase
            || element is ComboBox
            || element is PasswordBox
            || element is CadMTextEditBox
            // A control of a tool's palette that is a window of its own (Windows Forms): it keeps its keys.
            || element is System.Windows.Interop.HwndHost;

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
            // With a control of a tool's palette typed in, WPF has no focused element: the keyboard stays there.
            if (_model == null || !_model.HasDocument || !CanvasView.IsVisible || IsKeyboardInToolControl)
            {
                return;
            }

            Window window = Window.GetWindow(this);
            bool menuOpen = AppMenuPopup.IsOpen;
            IInputElement focused = HeldOutsideClosedMenu(Keyboard.FocusedElement, AppMenu, menuOpen);
            DependencyObject scope = FocusManager.GetFocusScope(CanvasView);
            IInputElement logical = HeldOutsideClosedMenu(
                scope == null ? null : FocusManager.GetFocusedElement(scope),
                AppMenu,
                menuOpen
            );

            if (
                ShouldTakeCanvas(
                    window != null,
                    window != null && window.IsActive,
                    drawingShown,
                    IsKeyboardFocusWithin,
                    focused,
                    logical,
                    this
                )
            )
            {
                Keyboard.Focus(CanvasView);
            }
        }

        /// <summary>The window was activated again, after a dialog closed or the user came back from another program.</summary>
        private void OnWindowActivated(object sender, EventArgs e)
        {
            QueueCanvasFocus(false);
            RefreshDockedPalettes();
        }
    }
}
