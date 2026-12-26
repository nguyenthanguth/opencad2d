using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>One segment from its start to its end; false ends the walk.</summary>
    internal delegate bool SegmentVisitor(double x0, double y0, double x1, double y1);

    /// <summary>
    /// The lines of a hatch's pattern as a display list places them, worked out each time they are walked from the stretches the
    /// loops cut (<see cref="DxfHatch.LineRuns"/>): a wall 30000 by 150 of AR-CONC has 75 540 lines, 2.4 MB as numbers, and
    /// about a seventh of that kept so. Taken when the list is built and not changed after: what becomes of the hatch or its
    /// drawing does not reach it, and any number of threads may walk it.
    /// </summary>
    internal sealed class DisplayHatchLines
    {
        private readonly DxfHatch.LineRuns _runs;
        private readonly GeoTransform3 _ecs;
        private readonly double _elevation;
        private readonly Affine2 _placed;

        // The numbers of the system read once, as DisplayBuilder.Place reads them for every point: each read of the transform
        // checks its two indices, a quarter of the time of a walk.
        private readonly double _xx;
        private readonly double _xy;
        private readonly double _xz;
        private readonly double _x0;
        private readonly double _yx;
        private readonly double _yy;
        private readonly double _yz;
        private readonly double _y0;

        // The moves of the list after it was placed, X and Y in turn, made one after another as the numbers were once moved.
        private readonly double[] _moves;

        internal DisplayHatchLines(DxfHatch.LineRuns runs, GeoTransform3 ecs, double elevation, Affine2 placed)
            : this(runs, ecs, elevation, placed, Array.Empty<double>()) { }

        private DisplayHatchLines(
            DxfHatch.LineRuns runs,
            GeoTransform3 ecs,
            double elevation,
            Affine2 placed,
            double[] moves
        )
        {
            _runs = runs;
            _ecs = ecs;
            _elevation = elevation;
            _placed = placed;
            _moves = moves;
            _xx = ecs[0, 0];
            _xy = ecs[0, 1];
            _xz = ecs[0, 2] * elevation;
            _x0 = ecs[0, 3];
            _yx = ecs[1, 0];
            _yy = ecs[1, 1];
            _yz = ecs[1, 2] * elevation;
            _y0 = ecs[1, 3];
        }

        /// <summary>How many segments there are.</summary>
        internal int Count => _runs.Count;

        /// <summary>The same lines moved along X and Y.</summary>
        internal DisplayHatchLines Moved(double dx, double dy)
        {
            var moves = new double[_moves.Length + 2];
            _moves.CopyTo(moves, 0);
            moves[_moves.Length] = dx;
            moves[_moves.Length + 1] = dy;
            return new DisplayHatchLines(_runs, _ecs, _elevation, _placed, moves);
        }

        /// <summary>Gives every segment in order until the visitor says to stop.</summary>
        internal void Walk(SegmentVisitor visit)
        {
            bool on = true;
            _runs.Lay(
                (a, b) =>
                {
                    if (on)
                    {
                        Point(a, out double x0, out double y0);
                        Point(b, out double x1, out double y1);
                        on = visit(x0, y0, x1, y1);
                    }
                }
            );
        }

        /// <summary>
        /// Gives, in order, every segment whose box meets <paramref name="box"/>, and others near them, without working out
        /// those of the stretches that pass the box by: a cursor over a wall asks for the few lines under it.
        /// </summary>
        internal void WalkNear(DisplayBox box, SegmentVisitor visit)
        {
            // Room for the rounding of the placing: a stretch is taken where its ends, placed, come this near the box.
            double room =
                1E-5 + 1E-11 * (Math.Abs(box.MinX) + Math.Abs(box.MaxX) + Math.Abs(box.MinY) + Math.Abs(box.MaxY));
            bool on = true;
            _runs.LayNear(
                (a, b) =>
                {
                    Point(a, out double x0, out double y0);
                    Point(b, out double x1, out double y1);
                    return on
                        && !(
                            Math.Max(x0, x1) < box.MinX - room
                            || Math.Min(x0, x1) > box.MaxX + room
                            || Math.Max(y0, y1) < box.MinY - room
                            || Math.Min(y0, y1) > box.MaxY + room
                        );
                },
                (a, b) =>
                {
                    if (on)
                    {
                        Point(a, out double x0, out double y0);
                        Point(b, out double x1, out double y1);
                        on = visit(x0, y0, x1, y1);
                    }
                }
            );
        }

        private void Point(GeoPoint2 p, out double x, out double y)
        {
            // The sums of DisplayBuilder.Place, in its order, so that the numbers are the same to the bit.
            double wx = _xx * p.X + _xy * p.Y + _xz + _x0;
            double wy = _yx * p.X + _yy * p.Y + _yz + _y0;
            x = _placed.X(wx, wy);
            y = _placed.Y(wx, wy);

            for (int i = 0; i < _moves.Length; i += 2)
            {
                x += _moves[i];
                y += _moves[i + 1];
            }
        }
    }
}
