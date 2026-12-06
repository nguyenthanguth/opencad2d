using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>
    /// The part of a clipped block reference that is shown (XCLIP): a ring in drawing units, and within another ring where the
    /// reference stands in a clipped block. Every item the reference draws carries it as <see cref="DisplayItem2.BlockClip"/>; the
    /// canvas draws the item inside the region alone, a pick finds it there, and a window or a crossing meets only the part of
    /// it there. A clip turned inside out is a ring that goes round the block's extents and in to the boundary by a slit, as
    /// AutoCAD keeps one, so that it is no different here.
    /// </summary>
    public sealed class DisplayClipRegion
    {
        private readonly double[] _ring;
        private readonly double[][] _rings;
        private readonly bool _isRect;

        // Shared clipped looks keyed by the unclipped shared look they derive from, so every item of one style, layer and
        // chain flags inside this clip shares one DisplayLook rather than owning one each. Lifetime matches this region.
        private DisplayLook _lastBase;
        private DisplayLook _lastClipped;
        private Dictionary<DisplayLook, DisplayLook> _looks;

        /// <summary>Makes a region.</summary>
        /// <param name="outline">The ring, in drawing units, its edges straight.</param>
        /// <param name="parent">The region the reference's own is within, or null.</param>
        /// <exception cref="ArgumentNullException">Thrown when the outline is null.</exception>
        public DisplayClipRegion(DisplayClip2 outline, DisplayClipRegion parent)
        {
            Outline = outline ?? throw new ArgumentNullException(nameof(outline));
            Parent = parent;
            IReadOnlyList<DisplayClip2> others = outline.Others;
            _rings = new double[1 + others.Count][];
            _rings[0] = outline.RegionRing();

            for (int k = 0; k < others.Count; k++)
            {
                _rings[k + 1] = others[k].RegionRing();
            }

            _ring = _rings[0];
            double minX = double.MaxValue,
                minY = double.MaxValue,
                maxX = double.MinValue,
                maxY = double.MinValue;

            foreach (double[] ring in _rings)
            {
                for (int i = 0; i + 1 < ring.Length; i += 2)
                {
                    minX = Math.Min(minX, ring[i]);
                    maxX = Math.Max(maxX, ring[i]);
                    minY = Math.Min(minY, ring[i + 1]);
                    maxY = Math.Max(maxY, ring[i + 1]);
                }
            }

            var own = new DisplayBox(minX, minY, maxX, maxY);
            _isRect = _rings.Length == 1 && IsAxisAlignedRectangle(_ring, own);

            if (parent != null)
            {
                DisplayBox outer = parent.Bounds;
                own = new DisplayBox(
                    Math.Max(own.MinX, outer.MinX),
                    Math.Max(own.MinY, outer.MinY),
                    Math.Min(own.MaxX, outer.MaxX),
                    Math.Min(own.MaxY, outer.MaxY)
                );
            }

            Bounds = own;
        }

        /// <summary>Gets the ring of this reference's clip.</summary>
        public DisplayClip2 Outline { get; }

        /// <summary>Gets the region of the clipped block this reference stands in; null for a reference of the space itself.</summary>
        public DisplayClipRegion Parent { get; }

        /// <summary>Gets the box that holds what is shown: the ring's box within its parent's; empty where the two do not meet.</summary>
        public DisplayBox Bounds { get; }

        /// <summary>Gets the points of the ring as x, y pairs, the last not repeating the first.</summary>
        public double[] Ring => _ring;

        /// <summary>Gets every ring of <see cref="Outline"/> (the first ring followed by its holes/islands), already flattened.</summary>
        internal double[][] Rings => _rings;

        /// <summary>Gets whether a point is in the region, inside its ring and its parent's; a point on an edge may fall either side.</summary>
        /// <param name="x">The x.</param>
        /// <param name="y">The y.</param>
        /// <returns>Whether it is.</returns>
        public bool Contains(double x, double y) => Outline.Contains(x, y) && (Parent == null || Parent.Contains(x, y));

        /// <summary>
        /// Gets whether a point is in the region or within a distance of it, as a pick asks for what lies under the pickbox: the
        /// point is inside every ring, or no farther than the distance from the edge of each it is outside.
        /// </summary>
        /// <param name="x">The x.</param>
        /// <param name="y">The y.</param>
        /// <param name="distance">The distance, in drawing units.</param>
        /// <returns>Whether it is.</returns>
        public bool Reaches(double x, double y, double distance) =>
            (Outline.Contains(x, y) || Outline.DistanceToEdge(x, y) <= distance)
            && (Parent == null || Parent.Reaches(x, y, distance));

        /// <summary>
        /// Gets whether the region meets a box: a vertex of the ring is in the box, a corner of the box is in the region, or an
        /// edge of the ring crosses the box; as a crossing selection, and the aperture of a snap, ask. Of nested rings the box
        /// is held to each in turn, which is a little more than is shown where the two cut one another.
        /// </summary>
        /// <param name="box">The box.</param>
        /// <returns>Whether it does.</returns>
        public bool Meets(DisplayBox box)
        {
            if (!Bounds.Intersects(box) || (Parent != null && !Parent.Meets(box)))
            {
                return false;
            }

            return RingMeets(box);
        }

        private bool RingMeets(DisplayBox box)
        {
            if (_isRect)
            {
                // Bounds already intersects box (checked by Meets) and Bounds is inside this axis-aligned rectangle.
                return true;
            }

            if (
                Outline.Contains(box.MinX, box.MinY)
                || Outline.Contains(box.MaxX, box.MinY)
                || Outline.Contains(box.MaxX, box.MaxY)
                || Outline.Contains(box.MinX, box.MaxY)
            )
            {
                return true;
            }

            foreach (double[] ring in _rings)
            {
                int n = ring.Length / 2;

                for (int i = 0; i < n; i++)
                {
                    if (box.Contains(ring[2 * i], ring[2 * i + 1]))
                    {
                        return true;
                    }
                }

                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    if (DisplayItem2.SegmentTouchesBox(ring[2 * j], ring[2 * j + 1], ring[2 * i], ring[2 * i + 1], box))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Whether the segment from one point to another passes through a box (Liang and Barsky).</summary>
        internal static bool SegmentMeets(DisplayBox box, double x0, double y0, double x1, double y1)
        {
            double t0 = 0.0;
            double t1 = 1.0;
            return ClipLine(box, x0, y0, x1 - x0, y1 - y0, ref t0, ref t1);
        }

        /// <summary>
        /// Clips the parametric line <c>(ox, oy) + t * (dx, dy)</c>, <c>t in [t0, t1]</c>, to <paramref name="box"/>
        /// (Liang and Barsky), returning whether any part of the interval lies inside or on the box.
        /// </summary>
        internal static bool ClipLine(
            DisplayBox box,
            double ox,
            double oy,
            double dx,
            double dy,
            ref double t0,
            ref double t1
        )
        {
            if (box.IsEmpty)
            {
                return false;
            }

            return ClipAxis(-dx, ox - box.MinX, ref t0, ref t1)
                && ClipAxis(dx, box.MaxX - ox, ref t0, ref t1)
                && ClipAxis(-dy, oy - box.MinY, ref t0, ref t1)
                && ClipAxis(dy, box.MaxY - oy, ref t0, ref t1);
        }

        private static bool ClipAxis(double p, double q, ref double t0, ref double t1)
        {
            if (p == 0.0)
            {
                return q >= 0.0;
            }

            double t = q / p;

            if (p < 0.0)
            {
                if (!(t <= t1))
                {
                    return false;
                }

                if (t > t0)
                {
                    t0 = t;
                }
            }
            else
            {
                if (!(t >= t0))
                {
                    return false;
                }

                if (t < t1)
                {
                    t1 = t;
                }
            }

            return true;
        }

        /// <summary>Whether a flattened ring is the exact four-corner boundary of its axis-aligned box.</summary>
        private static bool IsAxisAlignedRectangle(double[] ring, DisplayBox own)
        {
            if (ring.Length != 8 || !(own.Width > 0.0) || !(own.Height > 0.0))
            {
                return false;
            }

            for (int i = 0; i < 4; i++)
            {
                double x = ring[2 * i];
                double y = ring[2 * i + 1];

                if ((x != own.MinX && x != own.MaxX) || (y != own.MinY && y != own.MaxY))
                {
                    return false;
                }

                int next = (i + 1) & 3;

                if (x != ring[2 * next] && y != ring[2 * next + 1])
                {
                    return false;
                }
            }

            return ring[0] != ring[4] && ring[1] != ring[5] && ring[2] != ring[6] && ring[3] != ring[7];
        }

        /// <summary>
        /// Gets the shared <see cref="DisplayLook"/> for an unclipped shared look clipped by this region, creating it once per
        /// distinct base look so clipped items share looks instead of owning one each.
        /// </summary>
        internal DisplayLook LookFor(DisplayLook baseLook)
        {
            lock (this)
            {
                if (ReferenceEquals(_lastBase, baseLook))
                {
                    return _lastClipped;
                }

                if (_looks == null)
                {
                    _looks = new Dictionary<DisplayLook, DisplayLook>();
                }
                else if (_looks.TryGetValue(baseLook, out DisplayLook found))
                {
                    _lastBase = baseLook;
                    _lastClipped = found;
                    return found;
                }

                DisplayLook created = baseLook.WithClip(this);
                _looks[baseLook] = created;
                _lastBase = baseLook;
                _lastClipped = created;
                return created;
            }
        }

        /// <summary>Gets a region moved along X and Y, as the reference's items are moved by a paste's preview.</summary>
        /// <param name="dx">How far along X.</param>
        /// <param name="dy">How far along Y.</param>
        /// <returns>The moved region.</returns>
        public DisplayClipRegion Moved(double dx, double dy) =>
            new DisplayClipRegion(Outline.Transformed(new Affine2(1.0, 0.0, 0.0, 1.0, dx, dy)), Parent?.Moved(dx, dy));
    }
}
