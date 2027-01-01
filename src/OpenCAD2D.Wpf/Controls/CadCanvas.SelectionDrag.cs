using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    // The drag of the objects selected on the drawing: the left button moves them (Ctrl held at the release copies), the right
    // button opens Move Here, Copy Here, Paste as Block, Cancel. With a place open that takes objects (the tool palettes) the
    // drag is a drag of Windows from the start, and what is let go on the drawing is taken by the drop events here.
    public partial class CadCanvas
    {
        private sealed class SelectionDrag
        {
            internal List<string> Handles;
            internal Point Pressed;
            internal GeoPoint2 From;
            internal GeoPoint2 To;
            internal bool Right;

            // Past the system's drag distance: the objects follow the cursor.
            internal bool Active;

            // The menu of the right button is open; the drag is a drag of Windows, which holds the mouse itself.
            internal bool MenuOpen;
            internal bool External;

            // A drag of Windows gone off the drawing draws nothing.
            internal bool Away;
        }

        private SelectionDrag _drag;
        private ContextMenu _dragMenu;

        /// <summary>Opens the menu of a right-button drag; a test takes it instead.</summary>
        internal Action<ContextMenu> OpenDragMenu { get; set; } = menu => menu.IsOpen = true;

        private Action _letGoOfMouse;
        private Func<Point, bool> _coveredAt;

        /// <summary>Lets go of the mouse as a pan ends; a test counts it instead.</summary>
        internal Action LetGoOfMouse
        {
            get => _letGoOfMouse ?? ReleaseMouseCapture;
            set => _letGoOfMouse = value;
        }

        /// <summary>Says whether something over the drawing covers a point of the canvas; replaceable in a test.</summary>
        internal Func<Point, bool> CoveredAt
        {
            get => _coveredAt ?? UnderAnother;
            set => _coveredAt = value;
        }

        /// <summary>Gets whether objects selected are being dragged, or the menu where they were let go is open.</summary>
        internal bool IsDraggingSelection => _drag != null && _drag.Active;

        // A press of either button that holds the mouse for this drag, so that the loss of the mouse drops it.
        private bool DragHoldsMouse => _drag != null && !_drag.MenuOpen && !_drag.External;

        /// <summary>The objects a drag is drawn moving: those it takes, faded where they stand, as MOVE's.</summary>
        private IReadOnlyList<string> DraggedHandles =>
            IsDraggingSelection && !_drag.Away ? _drag.Handles : (IReadOnlyList<string>)Array.Empty<string>();

        private bool PastDragDistance(Point from, Point to) =>
            Math.Abs(to.X - from.X) > SystemParameters.MinimumHorizontalDragDistance
            || Math.Abs(to.Y - from.Y) > SystemParameters.MinimumVerticalDragDistance;

        private bool WithinCanvas(Point p) => new Rect(RenderSize).Contains(p);

        // A second button: it does nothing while objects are dragged, and pressed before the drag distance is passed it gives
        // up the first one's press, so that nothing is dragged by two.
        private bool SecondButton(MouseButton button)
        {
            if (IsDraggingSelection)
            {
                return true;
            }

            bool right = _drag != null && button != MouseButton.Right;
            bool left = button == MouseButton.Right && _pressOnSelected && _boxFrom.HasValue && !_boxOpen;

            if (!right && !left)
            {
                return false;
            }

            DropSelectionDrag();
            CancelGesture(false);
            _swallowUp = button == MouseButton.Left;
            return true;
        }

        // Whether a point of the canvas lies under a floating window, a popup or a part of the window laid over the drawing.
        private bool UnderAnother(Point p)
        {
            if (!(PresentationSource.FromVisual(this) is HwndSource source) || !(source.RootVisual is UIElement root))
            {
                return false;
            }

            Point screen = PointToScreen(p);

            if (WindowFromPoint(new ScreenPoint { X = (int)screen.X, Y = (int)screen.Y }) != source.Handle)
            {
                return true;
            }

            return !(root.InputHitTest(TranslatePoint(p, root)) is DependencyObject hit)
                || (hit != this && !(hit is Visual visual && IsAncestorOf(visual)));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenPoint
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(ScreenPoint point);

        /// <summary>
        /// A press of the right button on an object selected with no command running: held for a drag, the press doing nothing
        /// else, so that let go where it was pressed it is the right click it was.
        /// </summary>
        private void PressRightDrag(Point p)
        {
            if (
                _drag != null
                || _gripPress.HasValue
                || RealtimeMode != CadRealtimeMode.None
                || (Through is DxfViewport through && !InsideFrame(through, p))
                || !SelectedAt(p)
                || InsideCell(p)
            )
            {
                return;
            }

            List<string> handles = Session?.DraggedObjects();

            if (handles == null || handles.Count == 0)
            {
                return;
            }

            _drag = new SelectionDrag
            {
                Handles = handles,
                Pressed = p,
                From = DrawingAt(p),
                Right = true,
            };
            CaptureMouse();
        }

        /// <summary>
        /// The left button dragged past the system's drag distance from a press on an object selected: false, nothing done,
        /// where nothing is to be moved (PICKFIRST 0, or every object on a locked layer) or the press is a table cell's.
        /// </summary>
        private bool BeginSelectionDrag(Point p)
        {
            if (_cellPress.HasValue || !PastDragDistance(_boxFrom.Value, p))
            {
                return false;
            }

            List<string> handles = Session?.DraggedObjects();

            if (handles == null || handles.Count == 0)
            {
                return false;
            }

            var drag = new SelectionDrag
            {
                Handles = handles,
                Pressed = _boxFrom.Value,
                From = _boxCorner,
                To = DrawingAt(p),
            };
            _boxFrom = null;
            _boxing = false;
            Activate(drag);
            return true;
        }

        // The drag takes hold: the objects follow the cursor, as a drag of Windows where something open takes objects.
        private void Activate(SelectionDrag drag)
        {
            _drag = drag;
            drag.Active = true;
            _hotGrip = -1;
            CloseGripMenu();
            SetHover(null);

            if (ObjectsDragged != null && ObjectDragWanted?.Invoke() == true)
            {
                drag.External = true;
                ReleaseMouseCapture();
                var all = new List<string>(Document.Selection.Handles);
                all.Sort(StringComparer.OrdinalIgnoreCase);

                // The window's drag of Windows returns once the objects are let go or Esc ends it.
                ObjectsDragged(this, new CadObjectsEventArgs(all));

                if (_drag == drag && !drag.MenuOpen)
                {
                    DropSelectionDrag();
                }

                return;
            }

            RequestRender();
            InvalidateVisual();
        }

        // The cursor moved with a button held for a drag: true where the drag takes the move.
        private bool TrackSelectionDrag(Point p)
        {
            if (_drag == null || _drag.External || _drag.MenuOpen)
            {
                return _drag != null && _drag.MenuOpen;
            }

            _drag.To = DrawingAt(p);

            if (!_drag.Active)
            {
                if (PastDragDistance(_drag.Pressed, p))
                {
                    Activate(_drag);
                }

                return true;
            }

            InvalidateVisual();
            return true;
        }

        // The release of the button that holds a drag: true where it was the drag's to take.
        private bool ReleaseSelectionDrag(MouseButton button, Point p)
        {
            if (
                _drag == null
                || _drag.External
                || _drag.MenuOpen
                || button != (_drag.Right ? MouseButton.Right : MouseButton.Left)
            )
            {
                return false;
            }

            if (!_drag.Active)
            {
                // A right click that went nowhere: it goes on to be the right click it was.
                _drag = null;
                ReleaseMouseCapture();
                return false;
            }

            if (!WithinCanvas(p) || CoveredAt(p))
            {
                DropSelectionDrag();
                return true;
            }

            DropSelection(p, (Modifiers & ModifierKeys.Control) != 0);
            return true;
        }

        /// <summary>A drag of Windows of these objects moved over the drawing: they follow the cursor again.</summary>
        internal bool DragSelectionOver(Point p)
        {
            if (_drag == null || !_drag.Active || _drag.MenuOpen)
            {
                return false;
            }

            if (_drag.Away)
            {
                _drag.Away = false;
                RequestRender();
            }

            _drag.To = DrawingAt(p);
            InvalidateVisual();
            return true;
        }

        /// <summary>The objects dragged let go at a point of the canvas: moved or copied there, or the right button's menu opened.</summary>
        internal void DropSelection(Point p, bool control)
        {
            SelectionDrag drag = _drag;

            if (drag == null || !drag.Active || drag.MenuOpen)
            {
                return;
            }

            drag.To = DrawingAt(p);
            drag.Away = false;

            if (drag.Right)
            {
                drag.MenuOpen = true;
                ReleaseMouseCapture();
                _dragMenu = BuildDragMenu();
                _dragMenu.PlacementTarget = this;
                _dragMenu.Closed += (s, e) =>
                {
                    if (_drag == drag)
                    {
                        DropSelectionDrag();
                    }
                };
                InvalidateVisual();
                OpenDragMenu(_dragMenu);
                return;
            }

            // Let go on the very point pressed, a move changes nothing and leaves no undo step.
            bool still = !control && (p - drag.Pressed).Length < 0.5;
            DropSelectionDrag();

            if (!still)
            {
                CarryOutDrag(drag, control ? CadDragAction.Copy : CadDragAction.Move);
            }
        }

        private void CarryOutDrag(SelectionDrag drag, CadDragAction action)
        {
            if (Session != null && Session.DragSelection(drag.From, drag.To, action))
            {
                SelectionChanged?.Invoke(this, EventArgs.Empty);
                HistoryWritten?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>The menu a right-button drag opens where it is let go, as AutoCAD 2021's.</summary>
        internal ContextMenu BuildDragMenu()
        {
            SelectionDrag drag = _drag;
            Action Carry(CadDragAction action) =>
                () =>
                {
                    DropSelectionDrag();
                    CarryOutDrag(drag, action);
                };

            return CadMenus.Make(
                new[]
                {
                    new CadMenuItemViewModel(CadTexts.Get("ui.canvas.move-here"), Carry(CadDragAction.Move)),
                    new CadMenuItemViewModel(CadTexts.Get("ui.canvas.copy-here"), Carry(CadDragAction.Copy)),
                    new CadMenuItemViewModel(
                        CadTexts.Get("ui.canvas.paste-as-block"),
                        Carry(CadDragAction.PasteAsBlock)
                    ),
                    CadMenuItemViewModel.Separator(),
                    new CadMenuItemViewModel(CadTexts.Get("ui.canvas.cancel"), DropSelectionDrag),
                }
            );
        }

        /// <summary>Ends a drag with nothing done: Esc, a release off the drawing, another drawing or space shown.</summary>
        private void DropSelectionDrag()
        {
            SelectionDrag drag = _drag;

            if (drag == null)
            {
                return;
            }

            _drag = null;

            if (_dragMenu != null)
            {
                ContextMenu menu = _dragMenu;
                _dragMenu = null;
                menu.IsOpen = false;
            }

            if (!drag.MenuOpen && !drag.External)
            {
                ReleaseMouseCapture();
            }

            _ghost.Follow(null);
            RequestRender();
            InvalidateVisual();
        }

        /// <summary>The ghost of the objects dragged, at the cursor, as MOVE draws its own.</summary>
        private void DrawDragged(DrawingContext dc, CadView view, double scale)
        {
            if (!IsDraggingSelection || _drag.Away || Document == null || WorkSpace == null)
            {
                return;
            }

            GeoVector2 way = _drag.To - _drag.From;
            Affine2 moved = Affine2.Translation(way.X, way.Y);
            double tolerance = 0.5 * scale / view.PixelsPerUnit;
            DisplayBox grown = view.VisibleBox.Inflate(4.0 * scale / view.PixelsPerUnit);
            IReadOnlyList<double[]> paths = _ghost.Paths(Document, WorkSpace, _drag.Handles, tolerance);
            DrawCopies(dc, view, scale, paths, new[] { moved }, (n, colours) => _ghost.MovedRays(n, grown, colours));

            foreach (DisplayViewport2 viewport in _ghost.MovedViewports(moved))
            {
                DrawViewportContent(dc, view, scale, viewport, tolerance);
            }
        }

        /// <inheritdoc/>
        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);

            if (e.Data.GetDataPresent(ObjectDrag.Format) && DragSelectionOver(e.GetPosition(this)))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        }

        /// <inheritdoc/>
        protected override void OnDragLeave(DragEventArgs e)
        {
            base.OnDragLeave(e);

            if (_drag != null && _drag.External && !_drag.MenuOpen && !WithinCanvas(e.GetPosition(this)))
            {
                _drag.Away = true;
                RequestRender();
                InvalidateVisual();
            }
        }

        /// <inheritdoc/>
        protected override void OnDrop(DragEventArgs e)
        {
            base.OnDrop(e);

            if (e.Data.GetDataPresent(ObjectDrag.Format) && IsDraggingSelection)
            {
                DropSelection(e.GetPosition(this), (e.KeyStates & DragDropKeyStates.ControlKey) != 0);
                e.Handled = true;
            }
        }
    }
}
