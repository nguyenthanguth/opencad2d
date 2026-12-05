using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The selections by a polygon and by a fence: WPolygon, CPolygon, Fence and the lasso.</summary>
    public sealed partial class PickIndex
    {
        /// <summary>
        /// Gets the entities drawn wholly inside a polygon, as AutoCAD's WPolygon takes them, and a lasso drawn clockwise: every
        /// item of the entity inside it and none crossing its edges. A line from (10, 10) to (20, 10) lies in the square from
        /// (0, 0) to (30, 30); a line without end never does.
        /// </summary>
        /// <param name="ring">The corners of the polygon, closed back to the first.</param>
        /// <returns>The handles, in ordinal order.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the corners are null.</exception>
        public IReadOnlyList<string> WindowPolygon(IReadOnlyList<GeoPoint2> ring) => Polygon(ring, false);

        /// <summary>
        /// Gets the entities a polygon touches, as AutoCAD's CPolygon takes them, and a lasso drawn counter-clockwise: those an
        /// item of which lies inside it or crosses its edges, and a fill it lies inside.
        /// </summary>
        /// <param name="ring">The corners of the polygon, closed back to the first.</param>
        /// <returns>The handles, in ordinal order.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the corners are null.</exception>
        public IReadOnlyList<string> CrossingPolygon(IReadOnlyList<GeoPoint2> ring) => Polygon(ring, true);

        /// <summary>
        /// Gets the entities a fence crosses, as AutoCAD's Fence takes them: those an item of which meets one of the fence's
        /// segments, touching it counted. A fence from (0, 5) to (30, 5) takes a line from (10, 0) to (10, 10), not one from
        /// (10, 6) to (20, 6). A fence of fewer than two points takes nothing.
        /// </summary>
        /// <param name="fence">The points of the fence, not closed.</param>
        /// <returns>The handles, in ordinal order.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the points are null.</exception>
        public IReadOnlyList<string> Fence(IReadOnlyList<GeoPoint2> fence)
        {
            if (fence == null)
            {
                throw new ArgumentNullException(nameof(fence));
            }

            var found = new List<string>();

            if (fence.Count < 2)
            {
                return found;
            }

            DisplayBox bounds = Bounds(fence);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var handles = new List<string>();

            foreach (DisplayItem2 item in ItemsNear(bounds))
            {
                if (seen.Add(item.Handle))
                {
                    handles.Add(item.Handle);
                }
            }

            int hiddenFrames = _list.HiddenClipFrameCount;

            for (int f = 0; f < hiddenFrames; f++)
            {
                DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                if (
                    !string.IsNullOrEmpty(frame.Handle)
                    && frame.Bounds.Intersects(bounds)
                    && (frame.BlockClip == null || frame.BlockClip.Meets(bounds))
                    && seen.Add(frame.Handle)
                )
                {
                    handles.Add(frame.Handle);
                }
            }

            handles.Sort(StringComparer.Ordinal);

            foreach (string handle in handles)
            {
                bool hit = false;

                foreach (int i in IndicesOf(handle))
                {
                    if (Meets(_list.Items[i], fence, bounds))
                    {
                        hit = true;
                        break;
                    }
                }

                if (!hit && hiddenFrames > 0)
                {
                    for (int f = 0; f < hiddenFrames; f++)
                    {
                        DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                        if (
                            string.Equals(frame.Handle, handle, StringComparison.OrdinalIgnoreCase)
                            && Meets(frame, fence, bounds)
                        )
                        {
                            hit = true;
                            break;
                        }
                    }
                }

                if (hit)
                {
                    found.Add(handle);
                }
            }

            return found;
        }

        /// <summary>
        /// Gets the entities a fence crosses, as <see cref="Fence"/> takes them, in the order along the fence that AutoCAD's
        /// <c>(ssget "F" ...)</c> gives them: each by the first place it meets the fence, segment by segment from the fence's first
        /// point and, within a segment, from its start, so that a polyline crossed twice stands where it is first crossed. Two
        /// that meet at one place, or at places the fence reaches at one distance, keep ordinal order of their handles.
        /// </summary>
        /// <param name="fence">The points of the fence, not closed.</param>
        /// <returns>The handles, in the order along the fence.</returns>
        internal IReadOnlyList<string> FenceAlong(IReadOnlyList<GeoPoint2> fence)
        {
            IReadOnlyList<string> met = Fence(fence);

            if (met.Count < 2)
            {
                return met;
            }

            DisplayBox bounds = Bounds(fence);
            var ranked = new List<KeyValuePair<double, string>>(met.Count);

            foreach (string handle in met)
            {
                double first = double.PositiveInfinity;

                foreach (int i in IndicesOf(handle))
                {
                    first = Math.Min(first, FirstAlong(_list.Items[i], fence, bounds));
                }

                int hiddenFrames = _list.HiddenClipFrameCount;

                for (int f = 0; f < hiddenFrames; f++)
                {
                    DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                    if (string.Equals(frame.Handle, handle, StringComparison.OrdinalIgnoreCase))
                    {
                        first = Math.Min(first, FirstAlong(frame, fence, bounds));
                    }
                }

                ranked.Add(new KeyValuePair<double, string>(first, handle));
            }

            ranked.Sort(
                (x, y) =>
                {
                    int order = x.Key.CompareTo(y.Key);
                    return order != 0 ? order : string.CompareOrdinal(x.Value, y.Value);
                }
            );

            var handles = new List<string>(ranked.Count);

            foreach (KeyValuePair<double, string> pair in ranked)
            {
                handles.Add(pair.Value);
            }

            return handles;
        }

        /// <summary>The entities a polygon takes: those whose every item lies inside it, or for a crossing those an item of which it touches; ordinal order.</summary>
        private IReadOnlyList<string> Polygon(IReadOnlyList<GeoPoint2> ring, bool crossing)
        {
            if (ring == null)
            {
                throw new ArgumentNullException(nameof(ring));
            }

            var found = new List<string>();

            if (ring.Count < 3)
            {
                return found;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var handles = new List<string>();

            DisplayBox ringBounds = Bounds(ring);

            foreach (DisplayItem2 item in ItemsNear(ringBounds))
            {
                if (seen.Add(item.Handle))
                {
                    handles.Add(item.Handle);
                }
            }

            int hiddenFrames = _list.HiddenClipFrameCount;

            for (int f = 0; f < hiddenFrames; f++)
            {
                DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                if (
                    !string.IsNullOrEmpty(frame.Handle)
                    && frame.Bounds.Intersects(ringBounds)
                    && (frame.BlockClip == null || frame.BlockClip.Meets(ringBounds))
                    && seen.Add(frame.Handle)
                )
                {
                    handles.Add(frame.Handle);
                }
            }

            handles.Sort(StringComparer.Ordinal);

            foreach (string handle in handles)
            {
                bool any = false;
                bool all = true;

                foreach (int i in IndicesOf(handle))
                {
                    DisplayItem2 item = _list.Items[i];
                    bool inside = Inside(item, ring, out bool touches);
                    any |= touches;
                    all &= inside;
                }

                if (hiddenFrames > 0)
                {
                    for (int f = 0; f < hiddenFrames; f++)
                    {
                        DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                        if (!string.Equals(frame.Handle, handle, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        bool inside = Inside(frame, ring, out bool touches);
                        any |= touches;
                        all &= inside;
                    }
                }

                if (crossing ? any : all)
                {
                    found.Add(handle);
                }
            }

            return found;
        }

        /// <summary>Whether an item lies wholly inside a ring: every visible vertex strictly inside and no visible edge meeting the ring; and whether its visible part touches the ring at all.</summary>
        private static bool Inside(DisplayItem2 item, IReadOnlyList<GeoPoint2> ring, out bool touches)
        {
            DisplayClipRegion clip = item.BlockClip;

            if (clip != null && item.VisibleBounds.IsEmpty)
            {
                touches = false;
                return true;
            }

            if (item is DisplayRay2 ray)
            {
                if (clip != null)
                {
                    touches = false;

                    if (!ray.TryClip(clip.Bounds, out double rx0, out double ry0, out double rx1, out double ry1))
                    {
                        return true;
                    }

                    var pieces = new List<double>();
                    ClipSegmentToRegion(clip, rx0, ry0, rx1, ry1, pieces);

                    if (pieces.Count == 0)
                    {
                        return true;
                    }

                    bool rayInside = true;

                    for (int p = 0; p + 3 < pieces.Count; p += 4)
                    {
                        TestSegmentAgainstRing(
                            ring,
                            pieces[p],
                            pieces[p + 1],
                            pieces[p + 2],
                            pieces[p + 3],
                            ref rayInside,
                            ref touches
                        );
                    }

                    return rayInside;
                }

                // A line without end is never wholly inside; it touches the ring where its part across the ring's box,
                // grown so that its ends lie outside the ring, meets an edge.
                DisplayBox around = Bounds(ring);
                around = around.Inflate(Math.Max(1.0, Math.Max(around.Width, around.Height)));
                touches =
                    ray.TryClip(around, out double x0, out double y0, out double x1, out double y1)
                    && MeetsRingEdge(ring, x0, y0, x1, y1);
                return false;
            }

            bool inside = true;
            touches = false;

            var clipped = clip != null ? new List<double>() : null;

            if (item is DisplayFill2 fill)
            {
                for (int r = 0; r < ring.Count; r++)
                {
                    double rx = ring[r].X;
                    double ry = ring[r].Y;

                    if (fill.Contains(rx, ry) && (clip == null || PointInClip(clip, rx, ry)))
                    {
                        touches = true;
                        inside = false;
                        break;
                    }
                }

                if (clip != null)
                {
                    ClipClipEdgesToFill(fill, clip, clipped);

                    for (int p = 0; p + 3 < clipped.Count; p += 4)
                    {
                        TestSegmentAgainstRing(
                            ring,
                            clipped[p],
                            clipped[p + 1],
                            clipped[p + 2],
                            clipped[p + 3],
                            ref inside,
                            ref touches
                        );
                    }
                }
            }

            foreach (KeyValuePair<double[], bool> chain in Chains(item))
            {
                double[] xy = chain.Key;
                int n = xy.Length / 2;

                if (n == 1)
                {
                    double px = xy[0];
                    double py = xy[1];

                    if (clip == null || PointInClip(clip, px, py))
                    {
                        bool onEdge = MeetsRingEdge(ring, px, py, px, py);
                        bool inRing = Contains(ring, px, py);
                        touches |= inRing || onEdge;
                        inside &= inRing && !onEdge;
                    }

                    continue;
                }

                for (int k = 0; k + 1 < n || (chain.Value && n > 2 && k < n); k++)
                {
                    int next = k + 1 < n ? k + 1 : 0;
                    double ax = xy[2 * k];
                    double ay = xy[2 * k + 1];
                    double bx = xy[2 * next];
                    double by = xy[2 * next + 1];

                    if (clip != null)
                    {
                        clipped.Clear();
                        ClipSegmentToRegion(clip, ax, ay, bx, by, clipped);

                        for (int p = 0; p + 3 < clipped.Count; p += 4)
                        {
                            TestSegmentAgainstRing(
                                ring,
                                clipped[p],
                                clipped[p + 1],
                                clipped[p + 2],
                                clipped[p + 3],
                                ref inside,
                                ref touches
                            );
                        }
                    }
                    else
                    {
                        TestSegmentAgainstRing(ring, ax, ay, bx, by, ref inside, ref touches);
                    }
                }
            }

            return inside;
        }

        private static void TestSegmentAgainstRing(
            IReadOnlyList<GeoPoint2> ring,
            double ax,
            double ay,
            double bx,
            double by,
            ref bool inside,
            ref bool touches
        )
        {
            bool aIn = Contains(ring, ax, ay);
            bool bIn = Contains(ring, bx, by);
            bool edgeHit = MeetsRingEdge(ring, ax, ay, bx, by);
            touches |= aIn || bIn || edgeHit;
            inside &= aIn && bIn && !edgeHit;
        }

        /// <summary>Whether an item meets a fence: a visible segment of its outline meeting a segment of the fence, touching counted; a line without end clipped to the fence's box first.</summary>
        private static bool Meets(DisplayItem2 item, IReadOnlyList<GeoPoint2> fence, DisplayBox bounds)
        {
            DisplayClipRegion clip = item.BlockClip;

            if (clip != null && item.VisibleBounds.IsEmpty)
            {
                return false;
            }

            if (item is DisplayRay2 ray)
            {
                if (clip != null)
                {
                    if (!ray.TryClip(clip.Bounds, out double rx0, out double ry0, out double rx1, out double ry1))
                    {
                        return false;
                    }

                    var pieces = new List<double>();
                    ClipSegmentToRegion(clip, rx0, ry0, rx1, ry1, pieces);

                    for (int p = 0; p + 3 < pieces.Count; p += 4)
                    {
                        if (MeetsFence(fence, pieces[p], pieces[p + 1], pieces[p + 2], pieces[p + 3]))
                        {
                            return true;
                        }
                    }

                    return false;
                }

                DisplayBox around = bounds.Inflate(Math.Max(1.0, Math.Max(bounds.Width, bounds.Height)));
                return ray.TryClip(around, out double x0, out double y0, out double x1, out double y1)
                    && MeetsFence(fence, x0, y0, x1, y1);
            }

            var clipped = clip != null ? new List<double>() : null;

            if (clip != null && item is DisplayFill2 clippedFill)
            {
                ClipClipEdgesToFill(clippedFill, clip, clipped);

                for (int p = 0; p + 3 < clipped.Count; p += 4)
                {
                    if (MeetsFence(fence, clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3]))
                    {
                        return true;
                    }
                }
            }

            foreach (KeyValuePair<double[], bool> chain in Chains(item))
            {
                double[] xy = chain.Key;
                int n = xy.Length / 2;

                if (n == 1)
                {
                    if (
                        (clip == null || PointInClip(clip, xy[0], xy[1]))
                        && MeetsFence(fence, xy[0], xy[1], xy[0], xy[1])
                    )
                    {
                        return true;
                    }

                    continue;
                }

                for (int k = 0; k + 1 < n || (chain.Value && n > 2 && k < n); k++)
                {
                    int next = k + 1 < n ? k + 1 : 0;
                    double ax = xy[2 * k];
                    double ay = xy[2 * k + 1];
                    double bx = xy[2 * next];
                    double by = xy[2 * next + 1];

                    if (clip != null)
                    {
                        clipped.Clear();
                        ClipSegmentToRegion(clip, ax, ay, bx, by, clipped);

                        for (int p = 0; p + 3 < clipped.Count; p += 4)
                        {
                            if (MeetsFence(fence, clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3]))
                            {
                                return true;
                            }
                        }
                    }
                    else if (MeetsFence(fence, ax, ay, bx, by))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>How far along the fence an item first meets it, as a segment number plus the part of that segment; infinity where it does not.</summary>
        private static double FirstAlong(DisplayItem2 item, IReadOnlyList<GeoPoint2> fence, DisplayBox bounds)
        {
            double first = double.PositiveInfinity;
            DisplayClipRegion clip = item.BlockClip;

            if (clip != null && item.VisibleBounds.IsEmpty)
            {
                return first;
            }

            if (item is DisplayRay2 ray)
            {
                if (clip != null)
                {
                    if (!ray.TryClip(clip.Bounds, out double rx0, out double ry0, out double rx1, out double ry1))
                    {
                        return first;
                    }

                    var pieces = new List<double>();
                    ClipSegmentToRegion(clip, rx0, ry0, rx1, ry1, pieces);

                    for (int p = 0; p + 3 < pieces.Count; p += 4)
                    {
                        first = Math.Min(
                            first,
                            AlongFence(fence, pieces[p], pieces[p + 1], pieces[p + 2], pieces[p + 3])
                        );
                    }

                    return first;
                }

                DisplayBox around = bounds.Inflate(Math.Max(1.0, Math.Max(bounds.Width, bounds.Height)));
                return ray.TryClip(around, out double x0, out double y0, out double x1, out double y1)
                    ? AlongFence(fence, x0, y0, x1, y1)
                    : first;
            }

            var clipped = clip != null ? new List<double>() : null;

            if (clip != null && item is DisplayFill2 clippedFill)
            {
                ClipClipEdgesToFill(clippedFill, clip, clipped);

                for (int p = 0; p + 3 < clipped.Count; p += 4)
                {
                    first = Math.Min(
                        first,
                        AlongFence(fence, clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3])
                    );
                }
            }

            foreach (KeyValuePair<double[], bool> chain in Chains(item))
            {
                double[] xy = chain.Key;
                int n = xy.Length / 2;

                if (n == 1)
                {
                    if (clip == null || PointInClip(clip, xy[0], xy[1]))
                    {
                        first = Math.Min(first, AlongFence(fence, xy[0], xy[1], xy[0], xy[1]));
                    }

                    continue;
                }

                for (int k = 0; k + 1 < n || (chain.Value && n > 2 && k < n); k++)
                {
                    int next = k + 1 < n ? k + 1 : 0;
                    double ax = xy[2 * k];
                    double ay = xy[2 * k + 1];
                    double bx = xy[2 * next];
                    double by = xy[2 * next + 1];

                    if (clip != null)
                    {
                        clipped.Clear();
                        ClipSegmentToRegion(clip, ax, ay, bx, by, clipped);

                        for (int p = 0; p + 3 < clipped.Count; p += 4)
                        {
                            first = Math.Min(
                                first,
                                AlongFence(fence, clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3])
                            );
                        }
                    }
                    else
                    {
                        first = Math.Min(first, AlongFence(fence, ax, ay, bx, by));
                    }
                }
            }

            return first;
        }

        private static bool PointInClip(DisplayClipRegion clip, double x, double y) =>
            clip.Contains(x, y) || clip.Reaches(x, y, 1E-9);

        /// <summary>Distance from a point to the visible (clipped) part of an item carrying a <see cref="DisplayItem2.BlockClip"/>.</summary>
        internal static double ClippedDistanceTo(DisplayItem2 item, double x, double y)
        {
            DisplayClipRegion clip = item.BlockClip;

            if (clip == null)
            {
                return item.DistanceTo(x, y);
            }

            if (item.VisibleBounds.IsEmpty)
            {
                return double.PositiveInfinity;
            }

            double best = double.PositiveInfinity;

            if (item is DisplayRay2 ray)
            {
                if (!ray.TryClip(clip.Bounds, out double rx0, out double ry0, out double rx1, out double ry1))
                {
                    return best;
                }

                var pieces = new List<double>();
                ClipSegmentToRegion(clip, rx0, ry0, rx1, ry1, pieces);

                for (int p = 0; p + 3 < pieces.Count; p += 4)
                {
                    best = Math.Min(
                        best,
                        DistanceToSegment(x, y, pieces[p], pieces[p + 1], pieces[p + 2], pieces[p + 3])
                    );
                }

                return best;
            }

            if (
                !(item is DisplayPolyline2)
                && !(item is DisplaySegments2)
                && !(item is DisplayArc2)
                && !(item is DisplayFill2)
            )
            {
                return DistanceToBox(x, y, item.VisibleBounds);
            }

            var clipped = new List<double>();

            if (item is DisplayFill2 fill)
            {
                if (fill.Contains(x, y) && PointInClip(clip, x, y))
                {
                    return 0.0;
                }

                ClipClipEdgesToFill(fill, clip, clipped);

                for (int p = 0; p + 3 < clipped.Count; p += 4)
                {
                    best = Math.Min(
                        best,
                        DistanceToSegment(x, y, clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3])
                    );
                }
            }

            foreach (KeyValuePair<double[], bool> chain in Chains(item))
            {
                double[] xy = chain.Key;
                int n = xy.Length / 2;

                if (n == 1)
                {
                    if (PointInClip(clip, xy[0], xy[1]))
                    {
                        best = Math.Min(best, Math.Sqrt((x - xy[0]) * (x - xy[0]) + (y - xy[1]) * (y - xy[1])));
                    }

                    continue;
                }

                for (int k = 0; k + 1 < n || (chain.Value && n > 2 && k < n); k++)
                {
                    int next = k + 1 < n ? k + 1 : 0;
                    clipped.Clear();
                    ClipSegmentToRegion(clip, xy[2 * k], xy[2 * k + 1], xy[2 * next], xy[2 * next + 1], clipped);

                    for (int p = 0; p + 3 < clipped.Count; p += 4)
                    {
                        best = Math.Min(
                            best,
                            DistanceToSegment(x, y, clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3])
                        );
                    }
                }
            }

            return best;
        }

        /// <summary>Whether the visible (clipped) part of an item carrying a <see cref="DisplayItem2.BlockClip"/> touches a box.</summary>
        internal static bool ClippedTouches(DisplayItem2 item, DisplayBox box)
        {
            DisplayClipRegion clip = item.BlockClip;

            if (clip == null)
            {
                return item.Touches(box);
            }

            if (item.VisibleBounds.IsEmpty || !item.VisibleBounds.Intersects(box))
            {
                return false;
            }

            if (item is DisplayRay2 ray)
            {
                if (!ray.TryClip(clip.Bounds, out double rx0, out double ry0, out double rx1, out double ry1))
                {
                    return false;
                }

                var pieces = new List<double>();
                ClipSegmentToRegion(clip, rx0, ry0, rx1, ry1, pieces);

                for (int p = 0; p + 3 < pieces.Count; p += 4)
                {
                    if (DisplayItem2.SegmentTouchesBox(pieces[p], pieces[p + 1], pieces[p + 2], pieces[p + 3], box))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (
                !(item is DisplayPolyline2)
                && !(item is DisplaySegments2)
                && !(item is DisplayArc2)
                && !(item is DisplayFill2)
            )
            {
                return true;
            }

            var clipped = new List<double>();

            if (item is DisplayFill2 fill)
            {
                if (
                    (fill.Contains(box.MinX, box.MinY) && PointInClip(clip, box.MinX, box.MinY))
                    || (fill.Contains(box.MaxX, box.MinY) && PointInClip(clip, box.MaxX, box.MinY))
                    || (fill.Contains(box.MaxX, box.MaxY) && PointInClip(clip, box.MaxX, box.MaxY))
                    || (fill.Contains(box.MinX, box.MaxY) && PointInClip(clip, box.MinX, box.MaxY))
                )
                {
                    return true;
                }

                ClipClipEdgesToFill(fill, clip, clipped);

                for (int p = 0; p + 3 < clipped.Count; p += 4)
                {
                    if (DisplayItem2.SegmentTouchesBox(clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3], box))
                    {
                        return true;
                    }
                }
            }

            foreach (KeyValuePair<double[], bool> chain in Chains(item))
            {
                double[] xy = chain.Key;
                int n = xy.Length / 2;

                if (n == 1)
                {
                    if (PointInClip(clip, xy[0], xy[1]) && box.Contains(xy[0], xy[1]))
                    {
                        return true;
                    }

                    continue;
                }

                for (int k = 0; k + 1 < n || (chain.Value && n > 2 && k < n); k++)
                {
                    int next = k + 1 < n ? k + 1 : 0;
                    clipped.Clear();
                    ClipSegmentToRegion(clip, xy[2 * k], xy[2 * k + 1], xy[2 * next], xy[2 * next + 1], clipped);

                    for (int p = 0; p + 3 < clipped.Count; p += 4)
                    {
                        if (
                            DisplayItem2.SegmentTouchesBox(
                                clipped[p],
                                clipped[p + 1],
                                clipped[p + 2],
                                clipped[p + 3],
                                box
                            )
                        )
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Appends the pieces of <paramref name="clip"/>'s ring edges (and its parents') that lie inside
        /// <paramref name="fill"/> and the full clip region, completing the boundary of <c>fill ∩ clip</c> alongside
        /// the clipped edges of <paramref name="fill"/>.
        /// </summary>
        private static void ClipClipEdgesToFill(DisplayFill2 fill, DisplayClipRegion clip, List<double> pieces)
        {
            if (fill.Bounds.IsEmpty || clip.Bounds.IsEmpty || !fill.Bounds.Intersects(clip.Bounds))
            {
                return;
            }

            var cuts = new List<double>(8);

            for (DisplayClipRegion region = clip; region != null; region = region.Parent)
            {
                ClipClipRingEdgesToFill(region.Ring, fill, clip, cuts, pieces);

                foreach (DisplayClip2 other in region.Outline.Others)
                {
                    ClipClipRingEdgesToFill(other.RegionRing(), fill, clip, cuts, pieces);
                }
            }
        }

        private static void ClipClipRingEdgesToFill(
            double[] clipRing,
            DisplayFill2 fill,
            DisplayClipRegion clip,
            List<double> cuts,
            List<double> pieces
        )
        {
            int n = clipRing.Length / 2;

            if (n < 2)
            {
                return;
            }

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double ax = clipRing[2 * j];
                double ay = clipRing[2 * j + 1];
                double bx = clipRing[2 * i];
                double by = clipRing[2 * i + 1];

                if (
                    !Guard.IsFinite(ax)
                    || !Guard.IsFinite(ay)
                    || !Guard.IsFinite(bx)
                    || !Guard.IsFinite(by)
                    || !DisplayClipRegion.SegmentMeets(fill.Bounds, ax, ay, bx, by)
                    || !DisplayClipRegion.SegmentMeets(clip.Bounds, ax, ay, bx, by)
                )
                {
                    continue;
                }

                double sx = bx - ax;
                double sy = by - ay;
                double lenSq = sx * sx + sy * sy;

                if (lenSq <= 1E-24)
                {
                    continue;
                }

                cuts.Clear();
                cuts.Add(0.0);
                cuts.Add(1.0);

                foreach (double[] fillRing in fill.Rings)
                {
                    CollectRingCuts(fillRing, ax, ay, sx, sy, lenSq, cuts);
                }

                for (DisplayClipRegion region = clip; region != null; region = region.Parent)
                {
                    CollectRingCuts(region.Ring, ax, ay, sx, sy, lenSq, cuts);

                    foreach (DisplayClip2 other in region.Outline.Others)
                    {
                        CollectRingCuts(other.RegionRing(), ax, ay, sx, sy, lenSq, cuts);
                    }
                }

                cuts.Sort();

                for (int k = 0; k + 1 < cuts.Count; k++)
                {
                    double t0 = cuts[k];
                    double t1 = cuts[k + 1];

                    if (t1 - t0 <= 1E-12)
                    {
                        continue;
                    }

                    double tm = 0.5 * (t0 + t1);
                    double mx = ax + tm * sx;
                    double my = ay + tm * sy;

                    if (fill.Contains(mx, my) && PointInClip(clip, mx, my))
                    {
                        pieces.Add(ax + t0 * sx);
                        pieces.Add(ay + t0 * sy);
                        pieces.Add(ax + t1 * sx);
                        pieces.Add(ay + t1 * sy);
                    }
                }
            }
        }

        private static double DistanceToSegment(double px, double py, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax;
            double dy = by - ay;
            double lenSq = dx * dx + dy * dy;

            if (lenSq <= 0.0)
            {
                return Math.Sqrt((px - ax) * (px - ax) + (py - ay) * (py - ay));
            }

            double t = Math.Max(0.0, Math.Min(1.0, ((px - ax) * dx + (py - ay) * dy) / lenSq));
            double cx = ax + t * dx - px;
            double cy = ay + t * dy - py;
            return Math.Sqrt(cx * cx + cy * cy);
        }

        private static double DistanceToBox(double px, double py, DisplayBox box)
        {
            double dx =
                px < box.MinX ? box.MinX - px
                : px > box.MaxX ? px - box.MaxX
                : 0.0;
            double dy =
                py < box.MinY ? box.MinY - py
                : py > box.MaxY ? py - box.MaxY
                : 0.0;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Clips a segment to a block clip region, appending each visible sub-segment (x0, y0, x1, y1) to <paramref name="pieces"/>.</summary>
        internal static void ClipSegmentToRegion(
            DisplayClipRegion clip,
            double ax,
            double ay,
            double bx,
            double by,
            List<double> pieces
        )
        {
            if (
                !Guard.IsFinite(ax)
                || !Guard.IsFinite(ay)
                || !Guard.IsFinite(bx)
                || !Guard.IsFinite(by)
                || !DisplayClipRegion.SegmentMeets(clip.Bounds, ax, ay, bx, by)
            )
            {
                return;
            }

            double sx = bx - ax;
            double sy = by - ay;
            double lenSq = sx * sx + sy * sy;

            if (lenSq <= 1E-24)
            {
                if (PointInClip(clip, ax, ay))
                {
                    pieces.Add(ax);
                    pieces.Add(ay);
                    pieces.Add(bx);
                    pieces.Add(by);
                }

                return;
            }

            var cuts = new List<double>(8) { 0.0, 1.0 };

            for (DisplayClipRegion region = clip; region != null; region = region.Parent)
            {
                CollectRingCuts(region.Ring, ax, ay, sx, sy, lenSq, cuts);

                foreach (DisplayClip2 other in region.Outline.Others)
                {
                    CollectRingCuts(other.RegionRing(), ax, ay, sx, sy, lenSq, cuts);
                }
            }

            cuts.Sort();

            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                double t0 = cuts[i];
                double t1 = cuts[i + 1];

                if (t1 - t0 <= 1E-12)
                {
                    continue;
                }

                double tm = 0.5 * (t0 + t1);

                if (PointInClip(clip, ax + tm * sx, ay + tm * sy))
                {
                    pieces.Add(ax + t0 * sx);
                    pieces.Add(ay + t0 * sy);
                    pieces.Add(ax + t1 * sx);
                    pieces.Add(ay + t1 * sy);
                }
            }
        }

        private static void CollectRingCuts(
            double[] ring,
            double ax,
            double ay,
            double sx,
            double sy,
            double lenSq,
            List<double> cuts
        )
        {
            int n = ring.Length / 2;

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double cx = ring[2 * j];
                double cy = ring[2 * j + 1];
                double ex = ring[2 * i] - cx;
                double ey = ring[2 * i + 1] - cy;
                double eLenSq = ex * ex + ey * ey;

                if (eLenSq <= 1E-24)
                {
                    continue;
                }

                double denom = sx * ey - sy * ex;
                double scale = Math.Sqrt(lenSq * eLenSq);

                if (Math.Abs(denom) > 1E-12 * scale)
                {
                    double qx = cx - ax;
                    double qy = cy - ay;
                    double t = (qx * ey - qy * ex) / denom;
                    double u = (qx * sy - qy * sx) / denom;

                    if (t > 0.0 && t < 1.0 && u >= -1E-9 && u <= 1.0 + 1E-9)
                    {
                        cuts.Add(t);
                    }
                }
                else
                {
                    double cross = (cx - ax) * sy - (cy - ay) * sx;

                    if (Math.Abs(cross) <= 1E-9 * Math.Sqrt(lenSq))
                    {
                        double tc = ((cx - ax) * sx + (cy - ay) * sy) / lenSq;
                        double td = ((ring[2 * i] - ax) * sx + (ring[2 * i + 1] - ay) * sy) / lenSq;

                        if (tc > 0.0 && tc < 1.0)
                        {
                            cuts.Add(tc);
                        }

                        if (td > 0.0 && td < 1.0)
                        {
                            cuts.Add(td);
                        }
                    }
                }
            }
        }

        /// <summary>How far along the fence a segment first meets it: the number of the first fence segment it meets plus the part of that segment up to where it does; infinity where it meets none.</summary>
        private static double AlongFence(IReadOnlyList<GeoPoint2> fence, double ax, double ay, double bx, double by)
        {
            for (int i = 1; i < fence.Count; i++)
            {
                GeoPoint2 c = fence[i - 1];
                GeoPoint2 d = fence[i];

                if (!MeetsSegment(c, d, ax, ay, bx, by))
                {
                    continue;
                }

                double rx = d.X - c.X;
                double ry = d.Y - c.Y;
                double sx = bx - ax;
                double sy = by - ay;
                double rr = rx * rx + ry * ry;

                if (!(rr > 0.0))
                {
                    return i - 1;
                }

                // Across the fence's segment: where the two lines cross. Along it, or a point: the first end met.
                double cross = rx * sy - ry * sx;
                double part =
                    Math.Abs(cross) > 1E-12 * Math.Sqrt(rr * (sx * sx + sy * sy))
                        ? ((ax - c.X) * sy - (ay - c.Y) * sx) / cross
                        : Math.Min((ax - c.X) * rx + (ay - c.Y) * ry, (bx - c.X) * rx + (by - c.Y) * ry) / rr;
                return i - 1 + Math.Min(1.0, Math.Max(0.0, part));
            }

            return double.PositiveInfinity;
        }

        /// <summary>Whether a segment meets one of the segments of a fence, an end on a segment or two segments along one line counted.</summary>
        private static bool MeetsFence(IReadOnlyList<GeoPoint2> fence, double ax, double ay, double bx, double by)
        {
            for (int i = 1; i < fence.Count; i++)
            {
                if (MeetsSegment(fence[i - 1], fence[i], ax, ay, bx, by))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether a segment meets the segment from one point to another, an end on it or the two along one line counted.</summary>
        private static bool MeetsSegment(GeoPoint2 c, GeoPoint2 d, double ax, double ay, double bx, double by)
        {
            if (
                !Guard.IsFinite(c.X)
                || !Guard.IsFinite(c.Y)
                || !Guard.IsFinite(d.X)
                || !Guard.IsFinite(d.Y)
                || !Guard.IsFinite(ax)
                || !Guard.IsFinite(ay)
                || !Guard.IsFinite(bx)
                || !Guard.IsFinite(by)
            )
            {
                return false;
            }

            if (
                Math.Max(ax, bx) < Math.Min(c.X, d.X)
                || Math.Min(ax, bx) > Math.Max(c.X, d.X)
                || Math.Max(ay, by) < Math.Min(c.Y, d.Y)
                || Math.Min(ay, by) > Math.Max(c.Y, d.Y)
            )
            {
                return false;
            }

            double cdLen = Math.Sqrt((d.X - c.X) * (d.X - c.X) + (d.Y - c.Y) * (d.Y - c.Y));
            double abLen = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
            double epsCd = 1E-12 * Math.Max(1.0, cdLen);
            double epsAb = 1E-12 * Math.Max(1.0, abLen);
            double d1 = Side(c.X, c.Y, d.X, d.Y, ax, ay);
            double d2 = Side(c.X, c.Y, d.X, d.Y, bx, by);
            double d3 = Side(ax, ay, bx, by, c.X, c.Y);
            double d4 = Side(ax, ay, bx, by, d.X, d.Y);

            if (Math.Abs(d1) <= epsCd)
            {
                d1 = 0.0;
            }

            if (Math.Abs(d2) <= epsCd)
            {
                d2 = 0.0;
            }

            if (Math.Abs(d3) <= epsAb)
            {
                d3 = 0.0;
            }

            if (Math.Abs(d4) <= epsAb)
            {
                d4 = 0.0;
            }

            // Of opposite sides or on the line, each of the other; two segments along one line meet where their boxes do.
            return !(d1 > 0.0 && d2 > 0.0)
                && !(d1 < 0.0 && d2 < 0.0)
                && !(d3 > 0.0 && d4 > 0.0)
                && !(d3 < 0.0 && d4 < 0.0);
        }

        /// <summary>The outline of an item as chains of points, each with whether it closes: an arc flattened, a fill's rings, the box of a text or a viewport.</summary>
        private static IEnumerable<KeyValuePair<double[], bool>> Chains(DisplayItem2 item)
        {
            switch (item)
            {
                case DisplayPolyline2 chain:
                    yield return new KeyValuePair<double[], bool>(chain.Xy.ToArray(), chain.Closed);
                    break;
                case DisplaySegments2 segments:
                    for (int i = 0; i + 3 < segments.Xy.Count; i += 4)
                    {
                        yield return new KeyValuePair<double[], bool>(
                            new[] { segments.Xy[i], segments.Xy[i + 1], segments.Xy[i + 2], segments.Xy[i + 3] },
                            false
                        );
                    }

                    break;
                case DisplayArc2 arc:
                    yield return new KeyValuePair<double[], bool>(
                        arc.Flatten(Math.Max(arc.Radius * 1E-3, 1E-9)),
                        false
                    );
                    break;
                case DisplayFill2 fill:
                    foreach (double[] ring in fill.Rings)
                    {
                        yield return new KeyValuePair<double[], bool>(ring, true);
                    }

                    break;
                default:
                    DisplayBox box = item.BlockClip != null ? item.VisibleBounds : item.Bounds;

                    if (!box.IsEmpty)
                    {
                        yield return new KeyValuePair<double[], bool>(
                            new[] { box.MinX, box.MinY, box.MaxX, box.MinY, box.MaxX, box.MaxY, box.MinX, box.MaxY },
                            true
                        );
                    }

                    break;
            }
        }

        /// <summary>Whether a point lies inside a ring, by the even-odd rule.</summary>
        private static bool Contains(IReadOnlyList<GeoPoint2> ring, double x, double y)
        {
            bool inside = false;

            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                GeoPoint2 a = ring[i];
                GeoPoint2 b = ring[j];

                if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>Whether a segment meets any edge of a ring, touching a vertex or overlapping an edge counted.</summary>
        private static bool MeetsRingEdge(IReadOnlyList<GeoPoint2> ring, double ax, double ay, double bx, double by)
        {
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                if (MeetsSegment(ring[j], ring[i], ax, ay, bx, by))
                {
                    return true;
                }
            }

            return false;
        }

        private static double Side(double ax, double ay, double bx, double by, double px, double py) =>
            (bx - ax) * (py - ay) - (by - ay) * (px - ax);

        private static DisplayBox Bounds(IReadOnlyList<GeoPoint2> points)
        {
            DisplayBox box = DisplayBox.Empty;

            foreach (GeoPoint2 point in points)
            {
                box = box.Add(point.X, point.Y);
            }

            return box;
        }
    }
}
