using System;
using System.Reflection;
using OpenCAD2D.Hosting;
using OpenCAD2D.Windows;
using Forms = System.Windows.Forms;
using Wpf = System.Windows;

namespace OpenCAD2D.ApplicationServices
{
    public abstract partial class Application
    {
        // What runs the drag until the button is let go; a test runs one of its own.
        internal static Action<Forms.Control, object, Forms.DragDropEffects> FormsDrag { get; set; } =
            (source, data, allowed) => source.DoDragDrop(data, allowed);

        internal static Action<Wpf.DependencyObject, object, Wpf.DragDropEffects> VisualDrag { get; set; } =
            (source, data, allowed) => Wpf.DragDrop.DoDragDrop(source, data, allowed);

        /// <summary>
        /// Drags data from a control of Windows Forms; over the drawing the target is told of it, and of the drop.
        /// </summary>
        /// <param name="control">The control the drag starts in.</param>
        /// <param name="data">What is dragged.</param>
        /// <param name="allowedEffects">The effects the drop may have.</param>
        /// <param name="target">What takes the drop on the drawing.</param>
        /// <exception cref="ArgumentNullException">Thrown when the control, the data or the target is null.</exception>
        public static void DoDragDrop(
            Forms.Control control,
            object data,
            Forms.DragDropEffects allowedEffects,
            DropTarget target
        )
        {
            Check(control, data, target);
            Forms.IDataObject carried = data as Forms.IDataObject ?? new Forms.DataObject(data);
            carried.SetData(CadCodeHost.ToolDragFormat, "tool");
            Drag(new ToolDrag(carried, (int)allowedEffects, target, ToolOwner.Caller()), () =>
                FormsDrag(control, carried, allowedEffects)
            );
        }

        /// <summary>Drags data from a WPF element; over the drawing the target is told of it, and of the drop.</summary>
        /// <param name="dragSource">The element the drag starts in.</param>
        /// <param name="data">What is dragged.</param>
        /// <param name="allowedEffects">The effects the drop may have.</param>
        /// <param name="target">What takes the drop on the drawing.</param>
        /// <exception cref="ArgumentNullException">Thrown when the element, the data or the target is null.</exception>
        public static void DoDragDrop(
            Wpf.DependencyObject dragSource,
            object data,
            Wpf.DragDropEffects allowedEffects,
            DropTarget target
        )
        {
            Check(dragSource, data, target);
            var carried = new Wpf.DataObject();
            carried.SetData(CadCodeHost.ToolDragFormat, "tool");
            carried.SetData(data);
            Drag(
                // The effects of WPF and of Windows Forms are the same numbers.
                new ToolDrag(
                    data as Forms.IDataObject ?? new Forms.DataObject(data),
                    (int)allowedEffects,
                    target,
                    ToolOwner.Caller()
                ),
                () => VisualDrag(dragSource, carried, allowedEffects)
            );
        }

        private static void Check(object source, object data, DropTarget target)
        {
            if (source == null || data == null || target == null)
            {
                throw new ArgumentNullException(
                    source == null ? nameof(source)
                    : data == null ? nameof(data)
                    : nameof(target)
                );
            }
        }

        private static void Drag(ToolDrag drag, Action run)
        {
            ICadToolDrag before = CadCodeHost.Drag;
            CadCodeHost.Drag = drag;

            try
            {
                run();
            }
            finally
            {
                CadCodeHost.Drag = before;
                drag.Leave();
            }
        }

        // One drag of a tool's, told to its target as Windows Forms tells a control. An exception of the target is written
        // on the command line.
        private sealed class ToolDrag : ICadToolDrag
        {
            private readonly Forms.IDataObject _data;
            private readonly Forms.DragDropEffects _allowed;
            private readonly DropTarget _target;
            private readonly Assembly _tool;
            private bool _over;
            private Forms.DragDropEffects _effect;

            internal ToolDrag(Forms.IDataObject data, int allowed, DropTarget target, Assembly tool)
            {
                _data = data;
                _allowed = (Forms.DragDropEffects)allowed;
                _target = target;
                _tool = tool;
            }

            public int Over(int keyState, int x, int y)
            {
                // A target that only takes the drop is let take it: the effect starts as one of those allowed.
                if (!_over)
                {
                    _over = true;
                    _effect =
                        (_allowed & Forms.DragDropEffects.Copy) != 0 ? Forms.DragDropEffects.Copy
                        : (_allowed & Forms.DragDropEffects.Move) != 0 ? Forms.DragDropEffects.Move
                        : _allowed & Forms.DragDropEffects.Link;
                    Tell(keyState, x, y, _target.OnDragEnter);
                }

                Tell(keyState, x, y, _target.OnDragOver);
                return (int)(_effect & _allowed);
            }

            public void Leave()
            {
                if (_over)
                {
                    _over = false;
                    Guard(_target.OnDragLeave);
                }
            }

            public int Drop(int keyState, int x, int y)
            {
                if (Over(keyState, x, y) == 0)
                {
                    Leave();
                    return 0;
                }

                _over = false;
                Tell(keyState, x, y, _target.OnDrop);
                return (int)(_effect & _allowed);
            }

            private void Tell(int keyState, int x, int y, Action<Forms.DragEventArgs> handler)
            {
                var e = new Forms.DragEventArgs(_data, keyState, x, y, _allowed, _effect);
                Guard(() => handler(e));
                _effect = e.Effect;
            }

            private void Guard(Action call)
            {
                try
                {
                    call();
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    EventList.Report(exception, _tool);
                }
            }
        }
    }
}
