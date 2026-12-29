using System.Windows.Forms;

namespace OpenCAD2D.Windows
{
    /// <summary>
    /// What takes something a tool drags onto the drawing (<see cref="ApplicationServices.Application.DoDragDrop(Control,
    /// object, DragDropEffects, DropTarget)"/>): a block picked in a palette and let go where it is to stand.
    /// </summary>
    public abstract class DropTarget
    {
        /// <summary>Makes a target.</summary>
        protected DropTarget() { }

        /// <summary>Called as the drag comes over the drawing.</summary>
        /// <param name="e">The drag: its data, the keys held, the point in pixels of the screen and the effect.</param>
        public virtual void OnDragEnter(DragEventArgs e) { }

        /// <summary>Called as the drag leaves the drawing, or ends with nothing dropped.</summary>
        public virtual void OnDragLeave() { }

        /// <summary>Called as the drag moves over the drawing.</summary>
        /// <param name="e">The drag; an effect of None refuses the drop there.</param>
        public virtual void OnDragOver(DragEventArgs e) { }

        /// <summary>Called as the drag is let go over the drawing.</summary>
        /// <param name="e">The drag: its data and the point in pixels of the screen.</param>
        public abstract void OnDrop(DragEventArgs e);
    }
}
