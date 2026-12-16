using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    public sealed partial class PickIndex
    {
        /// <summary>Where a box lies against a polygon ring.</summary>
        private enum RingZone
        {
            /// <summary>An edge of the ring runs through or close to the box: only a test of what is in it can tell.</summary>
            Mixed,

            /// <summary>No edge comes near the box and it lies inside the ring.</summary>
            Inside,

            /// <summary>No edge comes near the box and it lies outside the ring.</summary>
            Outside,
        }

        /// <summary>
        /// A polygon ring for the polygon selections, its edges filed in horizontal bands so that testing a point against it, or a
        /// segment against its edges, looks at the few edges of one band instead of all of them. A ring of 120 corners has
        /// about as many bands; a point meets the edges of its own band, a segment those of the bands it spans. Each answer is the
        /// one the plain loop over every edge gives, the same test on each edge, since an edge a band lacks cannot cross the
        /// point's line or reach the segment.
        /// </summary>
        private sealed class PolygonRing
        {
            private const int MostBands = 512;

            // A segment spanning more bands than this looks at every edge: the edges of so many bands overlap and repeat.
            private const int WidestSpan = 3;

            private readonly IReadOnlyList<GeoPoint2> _ring;
            private readonly int _count;
            private readonly double[] _x;
            private readonly double[] _y;
            private readonly int _bands;
            private readonly double _perUnit;
            private readonly int[] _start;
            private readonly int[] _edges;
            private readonly double _margin;

            /// <summary>Files the edges of a ring; a ring with a corner that is not a finite number is kept without bands.</summary>
            /// <param name="ring">The corners of the polygon, closed back to the first.</param>
            public PolygonRing(IReadOnlyList<GeoPoint2> ring)
            {
                _ring = ring;
                _count = ring.Count;
                Box = PickIndex.Bounds(ring);
                _x = new double[_count];
                _y = new double[_count];
                bool finite = true;

                for (int i = 0; i < _count; i++)
                {
                    _x[i] = ring[i].X;
                    _y[i] = ring[i].Y;
                    finite &= Guard.IsFinite(_x[i]) && Guard.IsFinite(_y[i]);
                }

                double height = Box.MaxY - Box.MinY;
                IsBanded = finite && Guard.IsFinite(Box.Width) && Guard.IsFinite(height);

                if (!IsBanded)
                {
                    return;
                }

                double reach = Math.Max(
                    Math.Max(Math.Abs(Box.MinX), Math.Abs(Box.MaxX)),
                    Math.Max(Math.Abs(Box.MinY), Math.Abs(Box.MaxY))
                );
                _margin = 1E-9 * Math.Max(1.0, reach);
                _bands = Math.Min(_count, MostBands);
                _perUnit = height > 0.0 ? _bands / height : 0.0;
                _start = new int[_bands + 1];

                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < _count; i++)
                    {
                        int j = i == 0 ? _count - 1 : i - 1;
                        int first = BandOf(Math.Min(_y[i], _y[j]));
                        int last = BandOf(Math.Max(_y[i], _y[j]));

                        for (int band = first; band <= last; band++)
                        {
                            if (pass == 0)
                            {
                                _start[band + 1]++;
                            }
                            else
                            {
                                _edges[_start[band]++] = i;
                            }
                        }
                    }

                    if (pass == 0)
                    {
                        for (int band = 0; band < _bands; band++)
                        {
                            _start[band + 1] += _start[band];
                        }

                        _edges = new int[_start[_bands]];
                    }
                    else
                    {
                        for (int band = _bands; band > 0; band--)
                        {
                            _start[band] = _start[band - 1];
                        }

                        _start[0] = 0;
                    }
                }
            }

            /// <summary>Gets the corners of the ring.</summary>
            public IReadOnlyList<GeoPoint2> Points => _ring;

            /// <summary>Gets the box that holds the ring.</summary>
            public DisplayBox Box { get; }

            /// <summary>Gets whether the edges are filed in bands: false for a ring with a corner that is not a finite number.</summary>
            private bool IsBanded { get; }

            /// <summary>Whether a point lies inside the ring by the even-odd rule, as <c>DisplayItem2.PointInRing</c> gives it.</summary>
            public bool Contains(double x, double y)
            {
                if (!IsBanded)
                {
                    return DisplayItem2.PointInRing(_ring, x, y);
                }

                bool inside = false;
                int band = BandOf(y);

                for (int k = _start[band]; k < _start[band + 1]; k++)
                {
                    int i = _edges[k];
                    int j = i == 0 ? _count - 1 : i - 1;

                    if (DisplayItem2.RayCrossesEdge(_x[i], _y[i], _x[j], _y[j], x, y))
                    {
                        inside = !inside;
                    }
                }

                return inside;
            }

            /// <summary>Whether a segment meets any edge of the ring, touching a corner or overlapping an edge counted.</summary>
            public bool MeetsEdge(double ax, double ay, double bx, double by)
            {
                if (IsBanded)
                {
                    int first = BandOf(Math.Min(ay, by));
                    int last = BandOf(Math.Max(ay, by));

                    if (last - first <= WidestSpan)
                    {
                        for (int k = _start[first]; k < _start[last + 1]; k++)
                        {
                            int i = _edges[k];
                            int j = i == 0 ? _count - 1 : i - 1;

                            if (MeetsSegment(_ring[j], _ring[i], ax, ay, bx, by))
                            {
                                return true;
                            }
                        }

                        return false;
                    }
                }

                for (int i = 0, j = _count - 1; i < _count; j = i++)
                {
                    if (MeetsSegment(_ring[j], _ring[i], ax, ay, bx, by))
                    {
                        return true;
                    }
                }

                return false;
            }

            /// <summary>
            /// Tells where a box lies against the ring: inside, outside, or with an edge through it or within a hair of it, the hair
            /// being a billionth of the largest coordinate of the ring or the box, at least one billionth of a millimetre. Every point
            /// of a box that is not mixed is inside the ring, or outside it, together.
            /// </summary>
            /// <param name="box">The box.</param>
            public RingZone Zone(DisplayBox box)
            {
                if (!IsBanded || !box.IsFinite || box.IsEmpty)
                {
                    return RingZone.Mixed;
                }

                double reach = Math.Max(
                    Math.Max(Math.Abs(box.MinX), Math.Abs(box.MaxX)),
                    Math.Max(Math.Abs(box.MinY), Math.Abs(box.MaxY))
                );
                double margin = Math.Max(_margin, 1E-9 * reach);
                double minX = box.MinX - margin;
                double minY = box.MinY - margin;
                double maxX = box.MaxX + margin;
                double maxY = box.MaxY + margin;

                if (maxX < Box.MinX || minX > Box.MaxX || maxY < Box.MinY || minY > Box.MaxY)
                {
                    return RingZone.Outside;
                }

                int first = BandOf(minY);
                int last = BandOf(maxY);

                if (last - first <= WidestSpan)
                {
                    for (int k = _start[first]; k < _start[last + 1]; k++)
                    {
                        int i = _edges[k];
                        int j = i == 0 ? _count - 1 : i - 1;

                        if (EdgeReaches(i, j, minX, minY, maxX, maxY))
                        {
                            return RingZone.Mixed;
                        }
                    }
                }
                else
                {
                    for (int i = 0, j = _count - 1; i < _count; j = i++)
                    {
                        if (EdgeReaches(i, j, minX, minY, maxX, maxY))
                        {
                            return RingZone.Mixed;
                        }
                    }
                }

                return Contains(box.MidX, box.MidY) ? RingZone.Inside : RingZone.Outside;
            }

            private bool EdgeReaches(int i, int j, double minX, double minY, double maxX, double maxY) =>
                Math.Max(_x[i], _x[j]) >= minX
                && Math.Min(_x[i], _x[j]) <= maxX
                && Math.Max(_y[i], _y[j]) >= minY
                && Math.Min(_y[i], _y[j]) <= maxY;

            /// <summary>The band a height falls in; the lowest for one below the ring or not a number, the highest for one above.</summary>
            private int BandOf(double y)
            {
                double t = (y - Box.MinY) * _perUnit;
                return t > 0.0 ? (t < _bands ? (int)t : _bands - 1) : 0;
            }
        }
    }
}
