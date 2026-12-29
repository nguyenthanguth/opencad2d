using System.Collections.Generic;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.EditorInput
{
    // Vectors on the screen alone, the same that AutoLISP's grdraw and grvecs draw.
    public sealed partial class Editor
    {
        /// <summary>
        /// Draws a vector on the screen until REDRAW or REGEN takes it off; it is no object of the drawing.
        /// </summary>
        /// <param name="from">Where it starts, in the current UCS.</param>
        /// <param name="to">Where it ends.</param>
        /// <param name="color">The colour index; 0 or less for the colour of the cursor.</param>
        /// <param name="drawHighlighted">Whether it is drawn dashed.</param>
        public void DrawVector(Point3d from, Point3d to, int color, bool drawHighlighted) =>
            Vectors(new[] { (from, to, color, drawHighlighted) });

        /// <summary>
        /// Draws vectors on the screen, as <see cref="DrawVector"/>, from a list as <c>grvecs</c> takes it: points by twos,
        /// each pair a vector, and a whole number before a vector its colour and that of those after it, negative for a
        /// dashed one. White where no number is given.
        /// </summary>
        /// <param name="rb">The list.</param>
        /// <param name="transform">What each point is moved by, before it is taken in the current UCS.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for a list that is none of this.</exception>
        public void DrawVectors(ResultBuffer rb, Matrix3d transform)
        {
            System.ArgumentNullException.ThrowIfNull(rb);
            var vectors = new List<(Point3d, Point3d, int, bool)>();
            Point3d? from = null;
            int colour = 7;

            foreach (TypedValue value in rb)
            {
                if (value.Value is short or int && from == null)
                {
                    colour = System.Convert.ToInt32(value.Value, System.Globalization.CultureInfo.InvariantCulture);
                    continue;
                }

                Point3d point = value.Value switch
                {
                    Point3d space => space,
                    Point2d plane => new Point3d(plane.X, plane.Y, 0.0),
                    _ => throw new Exception(ErrorStatus.InvalidInput),
                };
                point = point.TransformBy(transform);

                if (from is Point3d start)
                {
                    vectors.Add((start, point, System.Math.Abs(colour), colour < 0));
                    from = null;
                }
                else
                {
                    from = point;
                }
            }

            if (from != null)
            {
                throw new Exception(ErrorStatus.InvalidInput, "A vector has no end.");
            }

            Vectors(vectors);
        }

        private void Vectors(IReadOnlyList<(Point3d From, Point3d To, int Colour, bool Dashed)> vectors) =>
            Document.OnOwner(() =>
            {
                Matrix3d ucs = CurrentUserCoordinateSystem;
                var world = new List<CadTemporaryVector>(vectors.Count);

                foreach ((Point3d From, Point3d To, int Colour, bool Dashed) vector in vectors)
                {
                    Point3d a = vector.From.TransformBy(ucs);
                    Point3d b = vector.To.TransformBy(ucs);
                    world.Add(
                        new CadTemporaryVector(
                            new GeoPoint3(a.X, a.Y, a.Z),
                            new GeoPoint3(b.X, b.Y, b.Z),
                            vector.Colour,
                            vector.Dashed
                        )
                    );
                }

                Session.AddTemporaryVectors(world);
            });
    }
}
