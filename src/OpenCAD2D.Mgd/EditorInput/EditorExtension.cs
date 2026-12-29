using System;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.EditorInput
{
    /// <summary>The calls of <see cref="Editor"/> that take the types of Windows Forms and System.Drawing.</summary>
    public static class EditorExtension
    {
        /// <summary>Gets the number of the viewport at a point of the screen.</summary>
        /// <param name="editor">The editor.</param>
        /// <param name="point">The point, in pixels of the drawing area.</param>
        /// <returns>The number.</returns>
        public static int GetViewportNumber(this Editor editor, System.Drawing.Point point) =>
            editor.GetViewportNumber(new System.Windows.Point(point.X, point.Y));

        /// <summary>Gets where a point of the drawing is on the screen.</summary>
        /// <param name="editor">The editor.</param>
        /// <param name="pt">The point, in the world.</param>
        /// <param name="viewportNumber">The viewport.</param>
        /// <returns>The point, in pixels of the drawing area.</returns>
        public static System.Drawing.Point PointToScreen(this Editor editor, Point3d pt, int viewportNumber)
        {
            System.Windows.Point at = editor.PointToScreen(pt, viewportNumber);
            return new System.Drawing.Point((int)at.X, (int)at.Y);
        }

        /// <summary>Gets the point of the drawing under a point of the screen.</summary>
        /// <param name="editor">The editor.</param>
        /// <param name="pt">The point, in pixels of the drawing area.</param>
        /// <returns>The point, in the world.</returns>
        public static Point3d PointToWorld(this Editor editor, System.Drawing.Point pt) =>
            editor.PointToWorld(new System.Windows.Point(pt.X, pt.Y));

        /// <summary>Gets the point of the drawing under a point of the screen.</summary>
        /// <param name="editor">The editor.</param>
        /// <param name="pt">The point, in pixels of the drawing area.</param>
        /// <param name="viewportNumber">The viewport.</param>
        /// <returns>The point, in the world.</returns>
        public static Point3d PointToWorld(this Editor editor, System.Drawing.Point pt, int viewportNumber) =>
            editor.PointToWorld(new System.Windows.Point(pt.X, pt.Y), viewportNumber);

        /// <summary>Lets the drawing area be used while a form of the tool is up, which is hidden meanwhile.</summary>
        /// <param name="editor">The editor.</param>
        /// <param name="modalForm">The form.</param>
        /// <returns>What shows the form again when it is ended or disposed of.</returns>
        /// <exception cref="ArgumentException">Thrown for no form.</exception>
        public static EditorUserInteraction StartUserInteraction(
            this Editor editor,
            System.Windows.Forms.Control modalForm
        ) =>
            editor.StartUserInteraction(
                modalForm?.Handle ?? throw new ArgumentException("Invalid window", nameof(modalForm))
            );
    }
}
