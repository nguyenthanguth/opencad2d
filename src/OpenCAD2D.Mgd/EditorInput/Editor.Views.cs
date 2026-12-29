using System;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.EditorInput
{
    public sealed partial class Editor
    {
        /// <summary>
        /// Gets the view the canvas shows, as a view record in no drawing, open for write: its centre, height and width, and
        /// the current coordinate system.
        /// </summary>
        /// <returns>The view.</returns>
        public ViewTableRecord GetCurrentView() =>
            Document.OnOwner(() =>
            {
                DisplayBox box = Session.Editor.GetCurrentView();
                CadUcs ucs = Session.Ucs;
                var view = new ViewTableRecord
                {
                    CenterPoint = new Point2d((box.MinX + box.MaxX) / 2.0, (box.MinY + box.MaxY) / 2.0),
                    Height = box.MaxY - box.MinY,
                    Width = box.MaxX - box.MinX,
                };
                view.SetUcs(
                    new Point3d(ucs.Origin.X, ucs.Origin.Y, ucs.Origin.Z),
                    new Vector3d(ucs.XAxis.X, ucs.XAxis.Y, ucs.XAxis.Z),
                    new Vector3d(ucs.YAxis.X, ucs.YAxis.Y, ucs.YAxis.Z)
                );
                return view;
            });

        /// <summary>
        /// Shows a view on the canvas: the whole of it, and more along one side where the canvas has another shape, as ZOOM
        /// Window fits a box. Only the centre, width and height are taken; a view of no size changes nothing.
        /// </summary>
        /// <param name="value">The view.</param>
        public void SetCurrentView(ViewTableRecord value)
        {
            // AutoCAD 2021 throws this for no view.
            Point2d center = (value ?? throw new NullReferenceException()).CenterPoint;
            double width = Math.Abs(value.Width);
            double height = Math.Abs(value.Height);

            if (width <= 0.0 && height <= 0.0)
            {
                return;
            }

            // A side of no length is one the fit takes from the other.
            double halfWidth = (width > 0.0 ? width : height * 1e-9) / 2.0;
            double halfHeight = (height > 0.0 ? height : width * 1e-9) / 2.0;
            Document.OnOwner(() =>
                Session.Editor.ZoomWindow(
                    new GeoPoint2(center.X - halfWidth, center.Y - halfHeight),
                    new GeoPoint2(center.X + halfWidth, center.Y + halfHeight)
                )
            );
        }
    }
}
