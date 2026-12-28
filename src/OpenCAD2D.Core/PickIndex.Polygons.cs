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
                    DisplayItem2 item = _list.Items[i];

                    if (IsDisplayOnlyFill(item))
                    {
                        continue;
                    }

                    if (Meets(item, fence, bounds))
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

        /// <summary>
        /// The places a fence crosses an entity it takes, in order along the fence, as <c>ssnamex</c> lists them: a fence up
        /// x = 5 and down x = 8 gives (5, 0) and (8, 0) on a line from (0, 0) to (10, 0). Two places at one distance along the
        /// fence are one.
        /// </summary>
        internal IReadOnlyList<GeoPoint2> FenceCrossings(string handle, IReadOnlyList<GeoPoint2> fence)
        {
            DisplayBox bounds = Bounds(fence);
            var along = new List<double>();
            var one = new GeoPoint2[2];

            void Cross(double ax, double ay, double bx, double by)
            {
                for (int i = 1; i < fence.Count; i++)
                {
                    one[0] = fence[i - 1];
                    one[1] = fence[i];
                    double part = AlongFence(one, ax, ay, bx, by);

                    if (!double.IsPositiveInfinity(part))
                    {
                        along.Add(i - 1 + part);
                    }
                }
            }

            foreach (int i in IndicesOf(handle))
            {
                DisplayItem2 item = _list.Items[i];

                // An arc seen whole is crossed where it is, not where the chords it is picked by are.
                if (item is DisplayArc2 arc && item.BlockClip == null && CrossArc(arc, fence, along))
                {
                    continue;
                }

                if (!IsDisplayOnlyFill(item))
                {
                    VisitAlong(item, bounds, Cross);
                }
            }

            for (int f = 0; f < _list.HiddenClipFrameCount; f++)
            {
                DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                if (string.Equals(frame.Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    VisitAlong(frame, bounds, Cross);
                }
            }

            along.Sort();
            var places = new List<GeoPoint2>(along.Count);
            double last = double.NegativeInfinity;

            foreach (double at in along)
            {
                // A vertex two segments share is met twice at one place.
                if (at - last <= 1E-9)
                {
                    continue;
                }

                last = at;
                int segment = Math.Min((int)at, fence.Count - 2);
                double part = at - segment;
                GeoPoint2 from = fence[segment];
                GeoPoint2 to = fence[segment + 1];
                places.Add(new GeoPoint2(from.X + (to.X - from.X) * part, from.Y + (to.Y - from.Y) * part));
            }

            return places;
        }

        // Adds how far along a fence each place it crosses an arc is, the number of the fence's segment and the share of it;
        // false where it crosses it nowhere, as a fence that meets a chord of the arc alone.
        private static bool CrossArc(DisplayArc2 arc, IReadOnlyList<GeoPoint2> fence, List<double> along)
        {
            bool crossed = false;

            for (int i = 1; i < fence.Count; i++)
            {
                double dx = fence[i].X - fence[i - 1].X;
                double dy = fence[i].Y - fence[i - 1].Y;
                double length = Hypot(dx, dy);

                if (!(length > 0.0))
                {
                    continue;
                }

                double ux = dx / length;
                double uy = dy / length;
                double fx = fence[i - 1].X - arc.Cx;
                double fy = fence[i - 1].Y - arc.Cy;
                double nearest = -(fx * ux + fy * uy);
                double off = fx * uy - fy * ux;

                // A hair past the radius is a tangent.
                if (Math.Abs(off) > arc.Radius * (1.0 + 1E-12))
                {
                    continue;
                }

                double half = Math.Sqrt(Math.Max(0.0, (arc.Radius - off) * (arc.Radius + off)));

                for (int side = -1; side <= 1; side += 2)
                {
                    double at = nearest + side * half;

                    if (at < -1E-9 * length || at > length * (1.0 + 1E-9))
                    {
                        continue;
                    }

                    double angle = Math.Atan2(fy + at * uy, fx + at * ux);

                    if (AngleInSubArc(angle, arc.Start, arc.Sweep))
                    {
                        along.Add(i - 1 + Math.Max(0.0, Math.Min(1.0, at / length)));
                        crossed = true;
                    }
                }
            }

            return crossed;
        }

        private void VisitAlong(DisplayItem2 item, DisplayBox bounds, Action<double, double, double, double> segment)
        {
            DisplayBox rayHint = bounds.Inflate(Math.Max(1.0, Math.Max(bounds.Width, bounds.Height)));

            VisitVisible(
                item,
                item.BlockClip,
                rayHint,
                (ax, ay, bx, by) =>
                {
                    segment(ax, ay, bx, by);
                    return true;
                },
                (px, py) =>
                {
                    segment(px, py, px, py);
                    return true;
                }
            );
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

            var polygon = new PolygonRing(ring);
            DisplayBox ringBounds = polygon.Box;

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

                    if (IsDisplayOnlyFill(item))
                    {
                        continue;
                    }

                    bool inside = Inside(item, polygon, crossing, out bool touches);
                    any |= touches;
                    all &= inside;

                    if (crossing ? any : !all)
                    {
                        break;
                    }
                }

                if (hiddenFrames > 0 && !(crossing ? any : !all))
                {
                    for (int f = 0; f < hiddenFrames; f++)
                    {
                        DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                        if (!string.Equals(frame.Handle, handle, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        bool inside = Inside(frame, polygon, crossing, out bool touches);
                        any |= touches;
                        all &= inside;

                        if (crossing ? any : !all)
                        {
                            break;
                        }
                    }
                }

                if (crossing ? any : all && any)
                {
                    found.Add(handle);
                }
            }

            return found;
        }

        /// <summary>Whether an item lies wholly inside a ring: every visible vertex strictly inside and no visible edge meeting the ring; and whether its visible part touches the ring at all.</summary>
        private static bool Inside(DisplayItem2 item, PolygonRing ring, bool crossing, out bool touches) =>
            Inside(item, item.BlockClip, ring, crossing, out touches);

        private static bool Inside(
            DisplayItem2 item,
            DisplayClipRegion clip,
            PolygonRing ring,
            bool crossing,
            out bool touches
        )
        {
            if (clip != null && BoundsForClip(item, clip).IsEmpty)
            {
                touches = false;
                return true;
            }

            if (item is DisplayText2 composite && composite.Parts != null)
            {
                bool allParts = true;
                touches = false;

                foreach (DisplayItem2 part in composite.Parts)
                {
                    bool partInside = Inside(part, clip, ring, crossing, out bool partTouches);
                    touches |= partTouches;
                    allParts &= partInside;

                    if (crossing ? touches : !allParts)
                    {
                        break;
                    }
                }

                return allParts;
            }

            if (item is DisplayRay2 ray && clip == null)
            {
                // A line without end is never wholly inside; it touches the ring where its part across the ring's box,
                // grown so that its ends lie outside the ring, meets an edge.
                DisplayBox around = ring.Box;
                around = around.Inflate(Math.Max(1.0, Math.Max(around.Width, around.Height)));
                touches =
                    ray.TryClip(around, out double x0, out double y0, out double x1, out double y1)
                    && ring.MeetsEdge(x0, y0, x1, y1);
                return false;
            }

            // An item no edge of the ring comes near lies wholly inside it or wholly outside it, with no segment to test; whether
            // anything of it shows through its clip still decides whether it counts.
            if (
                item is DisplayPolyline2
                || item is DisplaySegments2
                || item is DisplayArc2
                || (IsSolidArea(item) && !(item is DisplayImage2))
            )
            {
                DisplayBox shown =
                    clip == null ? item.Bounds : BoundsForClip(item, clip).Inflate(ClipBoundaryTolerance(clip));
                RingZone zone = ring.Zone(shown);

                if (zone != RingZone.Mixed)
                {
                    if (zone == RingZone.Outside && crossing)
                    {
                        touches = false;
                        return true;
                    }

                    bool visible =
                        clip == null || (crossing ? HasVisiblePiece(item, clip) : HasVisibleGeometry(item, clip));
                    touches = visible && zone == RingZone.Inside;
                    return zone == RingZone.Inside || crossing || !visible;
                }
            }

            bool inside = true;
            touches = false;

            if (IsSolidArea(item))
            {
                for (int r = 0; r < ring.Points.Count; r++)
                {
                    double rx = ring.Points[r].X;
                    double ry = ring.Points[r].Y;

                    if (AreaContains(item, rx, ry) && (clip == null || PointInClip(clip, rx, ry)))
                    {
                        touches = true;
                        return false;
                    }
                }
            }

            bool segInside = inside;
            bool segTouches = touches;

            VisitVisible(
                item,
                clip,
                DisplayBox.Empty,
                (ax, ay, bx, by) =>
                {
                    TestSegmentAgainstRing(ring, ax, ay, bx, by, crossing, ref segInside, ref segTouches);
                    return crossing ? !segTouches : segInside;
                },
                (px, py) =>
                {
                    bool onEdge = ring.MeetsEdge(px, py, px, py);
                    bool inRing = ring.Contains(px, py);
                    segTouches |= inRing || onEdge;
                    segInside &= inRing && !onEdge;
                    return crossing ? !segTouches : segInside;
                }
            );

            touches = segTouches;
            return segInside;
        }

        private static void TestSegmentAgainstRing(
            PolygonRing ring,
            double ax,
            double ay,
            double bx,
            double by,
            bool crossing,
            ref bool inside,
            ref bool touches
        )
        {
            bool aIn = ring.Contains(ax, ay);

            if (crossing)
            {
                if (aIn || ring.Contains(bx, by) || ring.MeetsEdge(ax, ay, bx, by))
                {
                    touches = true;
                }

                return;
            }

            if (!aIn || !ring.Contains(bx, by))
            {
                inside = false;
                return;
            }

            if (ring.MeetsEdge(ax, ay, bx, by))
            {
                inside = false;
                touches = true;
            }
            else
            {
                touches = true;
            }
        }

        /// <summary>Whether an item meets a fence: a visible segment of its outline meeting a segment of the fence, touching counted; a line without end clipped to the fence's box first.</summary>
        private static bool Meets(DisplayItem2 item, IReadOnlyList<GeoPoint2> fence, DisplayBox bounds)
        {
            DisplayBox rayHint = bounds.Inflate(Math.Max(1.0, Math.Max(bounds.Width, bounds.Height)));
            bool hit = false;

            VisitVisible(
                item,
                item.BlockClip,
                rayHint,
                (ax, ay, bx, by) =>
                {
                    if (MeetsFence(fence, ax, ay, bx, by))
                    {
                        hit = true;
                        return false;
                    }

                    return true;
                },
                (px, py) =>
                {
                    if (MeetsFence(fence, px, py, px, py))
                    {
                        hit = true;
                        return false;
                    }

                    return true;
                }
            );

            return hit;
        }

        /// <summary>How far along the fence an item first meets it, as a segment number plus the part of that segment; infinity where it does not.</summary>
        private static double FirstAlong(DisplayItem2 item, IReadOnlyList<GeoPoint2> fence, DisplayBox bounds)
        {
            DisplayBox rayHint = bounds.Inflate(Math.Max(1.0, Math.Max(bounds.Width, bounds.Height)));
            double first = double.PositiveInfinity;

            VisitVisible(
                item,
                item.BlockClip,
                rayHint,
                (ax, ay, bx, by) =>
                {
                    first = Math.Min(first, AlongFence(fence, ax, ay, bx, by));
                    return true;
                },
                (px, py) =>
                {
                    first = Math.Min(first, AlongFence(fence, px, py, px, py));
                    return true;
                }
            );

            return first;
        }

        private static double ClipBoundaryTolerance(DisplayClipRegion clip)
        {
            DisplayBox b = clip.Bounds;

            if (b.IsEmpty)
            {
                return 0.0;
            }

            double coord = Math.Max(
                Math.Max(Math.Abs(b.MinX), Math.Abs(b.MaxX)),
                Math.Max(Math.Abs(b.MinY), Math.Abs(b.MaxY))
            );
            double span = Guard.IsFinite(b.Width) && Guard.IsFinite(b.Height) ? Math.Max(b.Width, b.Height) : coord;
            return Math.Max(span * 1E-10, coord * 1E-14);
        }

        private static bool PointInClip(DisplayClipRegion clip, double x, double y) =>
            clip.Contains(x, y) || clip.Reaches(x, y, ClipBoundaryTolerance(clip));

        /// <summary>Distance from a point to the visible (clipped) part of an item carrying a <see cref="DisplayItem2.BlockClip"/>.</summary>
        internal static double ClippedDistanceTo(DisplayItem2 item, double x, double y) =>
            ClippedDistanceTo(item, item.BlockClip, x, y);

        private static double ClippedDistanceTo(DisplayItem2 item, DisplayClipRegion clip, double x, double y)
        {
            if (clip == null)
            {
                return item.DistanceTo(x, y);
            }

            if (BoundsForClip(item, clip).IsEmpty)
            {
                return double.PositiveInfinity;
            }

            if (item is DisplayText2 composite && composite.Parts != null)
            {
                double nearest = double.PositiveInfinity;

                foreach (DisplayItem2 part in composite.Parts)
                {
                    nearest = Math.Min(nearest, ClippedDistanceTo(part, clip, x, y));
                }

                return nearest;
            }

            if (item is DisplayArc2 arc)
            {
                return ClippedArcDistanceTo(arc, clip, x, y);
            }

            if (item is DisplayImage2 image)
            {
                if (!image.IsPickedInside)
                {
                    return double.PositiveInfinity;
                }

                return image.Contains(x, y) && PointInClip(clip, x, y) ? 0.0 : double.PositiveInfinity;
            }

            if (IsSolidArea(item) && AreaContains(item, x, y) && PointInClip(clip, x, y))
            {
                return 0.0;
            }

            double best = double.PositiveInfinity;

            VisitVisible(
                item,
                clip,
                DisplayBox.Empty,
                (ax, ay, bx, by) =>
                {
                    best = Math.Min(best, DisplayItem2.SegmentDistance(x, y, ax, ay, bx, by));
                    return best > 0.0;
                },
                (px, py) =>
                {
                    best = Math.Min(best, Hypot(x - px, y - py));
                    return best > 0.0;
                }
            );

            return best;
        }

        /// <summary>Exact analytic distance from a point to the visible sub-arcs of a clipped <see cref="DisplayArc2"/>.</summary>
        private static double ClippedArcDistanceTo(DisplayArc2 arc, DisplayClipRegion clip, double x, double y)
        {
            if (!(arc.Radius > 0.0))
            {
                return PointInClip(clip, arc.Cx, arc.Cy) ? Hypot(x - arc.Cx, y - arc.Cy) : double.PositiveInfinity;
            }

            double sweep = arc.Sweep;

            if (Math.Abs(sweep) <= 1E-12)
            {
                arc.PointAt(arc.Start, out double px, out double py);
                return PointInClip(clip, px, py) ? Hypot(x - px, y - py) : double.PositiveInfinity;
            }

            // Fast path: if the closest point on the unclipped arc is itself inside the clip, exact distance equals item.DistanceTo.
            if (arc.IsCircle || arc.CoversDirection(x, y))
            {
                double dx = x - arc.Cx;
                double dy = y - arc.Cy;
                double distFromCenter = Hypot(dx, dy);

                if (distFromCenter > 0.0)
                {
                    double nearX = arc.Cx + arc.Radius * (dx / distFromCenter);
                    double nearY = arc.Cy + arc.Radius * (dy / distFromCenter);

                    if (PointInClip(clip, nearX, nearY))
                    {
                        return Math.Abs(distFromCenter - arc.Radius);
                    }
                }
            }

            var cuts = new List<double>(8) { 0.0, 1.0 };

            for (DisplayClipRegion region = clip; region != null; region = region.Parent)
            {
                foreach (double[] ring in region.Rings)
                {
                    CollectArcRingCuts(arc, ring, cuts);
                }
            }

            cuts.Sort();
            double best = double.PositiveInfinity;
            double pointAngle = Math.Atan2(y - arc.Cy, x - arc.Cx);
            double pointDist = Hypot(x - arc.Cx, y - arc.Cy);

            for (int k = 0; k + 1 < cuts.Count; k++)
            {
                double t0 = cuts[k];
                double t1 = cuts[k + 1];

                if (t1 - t0 <= 1E-12)
                {
                    continue;
                }

                double tm = 0.5 * (t0 + t1);
                arc.PointAt(arc.Start + tm * sweep, out double mx, out double my);

                if (!PointInClip(clip, mx, my))
                {
                    continue;
                }

                double subStart = arc.Start + t0 * sweep;
                double subSweep = (t1 - t0) * sweep;

                if (AngleInSubArc(pointAngle, subStart, subSweep))
                {
                    best = Math.Min(best, Math.Abs(pointDist - arc.Radius));
                }
                else
                {
                    arc.PointAt(subStart, out double p0x, out double p0y);
                    arc.PointAt(subStart + subSweep, out double p1x, out double p1y);
                    best = Math.Min(best, Math.Min(Hypot(x - p0x, y - p0y), Hypot(x - p1x, y - p1y)));
                }
            }

            return best;
        }

        private static bool AngleInSubArc(double angle, double start, double sweep)
        {
            if (Math.Abs(sweep) >= 2.0 * Math.PI - 1E-12)
            {
                return true;
            }

            double delta = angle - start;

            if (sweep > 0.0)
            {
                delta -= Math.Floor(delta / (2.0 * Math.PI)) * (2.0 * Math.PI);
                return delta <= sweep + 1E-12;
            }

            delta -= Math.Ceiling(delta / (2.0 * Math.PI)) * (2.0 * Math.PI);
            return delta >= sweep - 1E-12;
        }

        private static void CollectArcRingCuts(DisplayArc2 arc, double[] ring, List<double> cuts)
        {
            int n = ring.Length / 2;
            double cx = arc.Cx;
            double cy = arc.Cy;
            double r = arc.Radius;
            double start = arc.Start;
            double sweep = arc.Sweep;

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double ax = ring[2 * j];
                double ay = ring[2 * j + 1];
                double bx = ring[2 * i];
                double by = ring[2 * i + 1];
                double dx = bx - ax;
                double dy = by - ay;
                double segLen = Hypot(dx, dy);

                if (segLen <= 1E-12)
                {
                    continue;
                }

                double ux = dx / segLen;
                double uy = dy / segLen;
                double fx = ax - cx;
                double fy = ay - cy;
                double proj = -(fx * ux + fy * uy);
                double perp = fx * uy - fy * ux;
                double disc = r * r - perp * perp;

                if (disc < 0.0)
                {
                    continue;
                }

                double halfChord = Math.Sqrt(disc);

                for (int sign = -1; sign <= 1; sign += 2)
                {
                    double s = proj + sign * halfChord;

                    if (s < -1E-9 * segLen || s > segLen * (1.0 + 1E-9))
                    {
                        continue;
                    }

                    double px = ax + s * ux;
                    double py = ay + s * uy;
                    double ang = Math.Atan2(py - cy, px - cx);
                    double delta = ang - start;

                    if (sweep > 0.0)
                    {
                        delta -= Math.Floor(delta / (2.0 * Math.PI)) * (2.0 * Math.PI);
                    }
                    else
                    {
                        delta -= Math.Ceiling(delta / (2.0 * Math.PI)) * (2.0 * Math.PI);
                    }

                    double t = delta / sweep;

                    if (t > 1E-12 && t < 1.0 - 1E-12)
                    {
                        cuts.Add(t);
                    }
                }
            }
        }

        /// <summary>Whether the visible (clipped) part of an item carrying a <see cref="DisplayItem2.BlockClip"/> touches a box.</summary>
        internal static bool ClippedTouches(DisplayItem2 item, DisplayBox box) =>
            ClippedTouches(item, item.BlockClip, box);

        private static bool ClippedTouches(DisplayItem2 item, DisplayClipRegion clip, DisplayBox box)
        {
            if (clip == null)
            {
                return item.Touches(box);
            }

            DisplayBox vis = BoundsForClip(item, clip);

            if (vis.IsEmpty || !vis.Intersects(box))
            {
                return false;
            }

            if (item is DisplayText2 composite && composite.Parts != null)
            {
                foreach (DisplayItem2 part in composite.Parts)
                {
                    if (ClippedTouches(part, clip, box))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (
                IsSolidArea(item)
                && (
                    (AreaContains(item, box.MinX, box.MinY) && PointInClip(clip, box.MinX, box.MinY))
                    || (AreaContains(item, box.MaxX, box.MinY) && PointInClip(clip, box.MaxX, box.MinY))
                    || (AreaContains(item, box.MaxX, box.MaxY) && PointInClip(clip, box.MaxX, box.MaxY))
                    || (AreaContains(item, box.MinX, box.MaxY) && PointInClip(clip, box.MinX, box.MaxY))
                )
            )
            {
                return true;
            }

            bool hit = false;

            VisitVisible(
                item,
                clip,
                DisplayBox.Empty,
                (ax, ay, bx, by) =>
                {
                    if (DisplayItem2.SegmentTouchesBox(ax, ay, bx, by, box))
                    {
                        hit = true;
                        return false;
                    }

                    return true;
                },
                (px, py) =>
                {
                    if (box.Contains(px, py))
                    {
                        hit = true;
                        return false;
                    }

                    return true;
                }
            );

            return hit;
        }

        /// <summary>
        /// Whether an item carrying a <see cref="DisplayItem2.BlockClip"/> has any visible geometry inside
        /// <paramref name="clip"/>, with zero-allocation vertex checks before falling back to segment clipping.
        /// </summary>
        internal static bool HasVisibleGeometry(DisplayItem2 item, DisplayClipRegion clip)
        {
            if (clip == null)
            {
                return !item.Bounds.IsEmpty;
            }

            if (BoundsForClip(item, clip).IsEmpty)
            {
                return false;
            }

            if (item is DisplayPolyline2 poly)
            {
                int count = poly.Count;

                for (int k = 0; k < count; k++)
                {
                    if (clip.Contains(poly.VertexX(k), poly.VertexY(k)))
                    {
                        return true;
                    }
                }
            }
            else if (item is DisplaySegments2 segs)
            {
                bool within = false;
                segs.Walk(
                    (x0, y0, x1, y1) =>
                    {
                        within = clip.Contains(x0, y0) || clip.Contains(x1, y1);
                        return !within;
                    }
                );

                if (within)
                {
                    return true;
                }
            }

            bool found = false;
            VisitVisible(
                item,
                clip,
                DisplayBox.Empty,
                (ax, ay, bx, by) =>
                {
                    found = true;
                    return false;
                },
                (px, py) =>
                {
                    found = true;
                    return false;
                }
            );
            return found;
        }

        /// <summary>
        /// Whether the walk of the visible part of an item carrying a <see cref="DisplayItem2.BlockClip"/> yields any piece,
        /// stopping at the first. Unlike <see cref="HasVisibleGeometry"/>, which takes a vertex inside the clip as shown, it does
        /// not count a piece shorter than a trillionth of its segment, as the walk never gave it.
        /// </summary>
        private static bool HasVisiblePiece(DisplayItem2 item, DisplayClipRegion clip)
        {
            bool found = false;
            VisitVisible(
                item,
                clip,
                DisplayBox.Empty,
                (ax, ay, bx, by) =>
                {
                    found = true;
                    return false;
                },
                (px, py) =>
                {
                    found = true;
                    return false;
                }
            );
            return found;
        }

        /// <summary>
        /// Whether every visible (clipped) part of an item carrying a <see cref="DisplayItem2.BlockClip"/> lies inside
        /// <paramref name="box"/>, and whether the item has any visible geometry at all.
        /// </summary>
        internal static bool ClippedIsInside(DisplayItem2 item, DisplayBox box, out bool hasVisible) =>
            ClippedIsInside(item, item.BlockClip, box, out hasVisible);

        private static bool ClippedIsInside(
            DisplayItem2 item,
            DisplayClipRegion clip,
            DisplayBox box,
            out bool hasVisible
        )
        {
            if (clip == null)
            {
                hasVisible = !item.Bounds.IsEmpty;
                return item.IsInside(box);
            }

            DisplayBox shown = BoundsForClip(item, clip);

            if (shown.IsEmpty)
            {
                hasVisible = false;
                return true;
            }

            if (box.Contains(shown))
            {
                hasVisible = HasVisibleGeometry(item, clip);
                return true;
            }

            if (item is DisplayPolyline2 poly)
            {
                int count = poly.Count;

                for (int k = 0; k < count; k++)
                {
                    double vx = poly.VertexX(k);
                    double vy = poly.VertexY(k);

                    if (!box.Contains(vx, vy) && clip.Contains(vx, vy))
                    {
                        hasVisible = true;
                        return false;
                    }
                }
            }

            bool all = true;
            bool visible = false;

            VisitVisible(
                item,
                clip,
                DisplayBox.Empty,
                (ax, ay, bx, by) =>
                {
                    visible = true;

                    if (!box.Contains(ax, ay) || !box.Contains(bx, by))
                    {
                        all = false;
                        return false;
                    }

                    return true;
                },
                (px, py) =>
                {
                    visible = true;

                    if (!box.Contains(px, py))
                    {
                        all = false;
                        return false;
                    }

                    return true;
                }
            );

            hasVisible = visible;
            return all;
        }

        /// <summary>
        /// Walks every visible segment and isolated point of <paramref name="item"/> clipped to <paramref name="clip"/>
        /// (including composite <see cref="DisplayText2.Parts"/>, rays, and clip boundary pieces inside solid areas),
        /// stopping early when a callback returns <c>false</c>.
        /// </summary>
        private static bool VisitVisible(
            DisplayItem2 item,
            DisplayClipRegion clip,
            DisplayBox rayHint,
            Func<double, double, double, double, bool> onSegment,
            Func<double, double, bool> onPoint
        )
        {
            if (clip != null && BoundsForClip(item, clip).IsEmpty)
            {
                return true;
            }

            if (item is DisplayText2 composite && composite.Parts != null)
            {
                foreach (DisplayItem2 part in composite.Parts)
                {
                    if (!VisitVisible(part, clip, rayHint, onSegment, onPoint))
                    {
                        return false;
                    }
                }

                return true;
            }

            if (item is DisplayRay2 ray)
            {
                if (clip != null)
                {
                    if (!ray.TryClip(clip.Bounds, out double rx0, out double ry0, out double rx1, out double ry1))
                    {
                        return true;
                    }

                    var pieces = new List<double>();
                    ClipSegmentToRegion(clip, rx0, ry0, rx1, ry1, pieces);

                    for (int p = 0; p + 3 < pieces.Count; p += 4)
                    {
                        if (!onSegment(pieces[p], pieces[p + 1], pieces[p + 2], pieces[p + 3]))
                        {
                            return false;
                        }
                    }

                    return true;
                }

                if (
                    !rayHint.IsEmpty && ray.TryClip(rayHint, out double x0, out double y0, out double x1, out double y1)
                )
                {
                    return onSegment(x0, y0, x1, y1);
                }

                return true;
            }

            var clipped = clip != null ? new List<double>() : null;

            if (clip != null && TryGetSolidArea(item, out IReadOnlyList<double[]> areaRings))
            {
                ClipClipEdgesToArea(item, areaRings, clip, clipped);

                for (int p = 0; p + 3 < clipped.Count; p += 4)
                {
                    if (!onSegment(clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3]))
                    {
                        return false;
                    }
                }
            }

            if (item is DisplayPolyline2 poly)
            {
                int n = poly.Count;

                if (n == 1)
                {
                    double px = poly.VertexX(0);
                    double py = poly.VertexY(0);

                    if (clip == null || PointInClip(clip, px, py))
                    {
                        return onPoint(px, py);
                    }

                    return true;
                }

                for (int k = 0; k + 1 < n || (poly.Closed && n > 2 && k < n); k++)
                {
                    int next = k + 1 < n ? k + 1 : 0;
                    double ax = poly.VertexX(k);
                    double ay = poly.VertexY(k);
                    double bx = poly.VertexX(next);
                    double by = poly.VertexY(next);

                    if (clip != null)
                    {
                        clipped.Clear();
                        ClipSegmentToRegion(clip, ax, ay, bx, by, clipped);

                        for (int p = 0; p + 3 < clipped.Count; p += 4)
                        {
                            if (!onSegment(clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3]))
                            {
                                return false;
                            }
                        }
                    }
                    else if (!onSegment(ax, ay, bx, by))
                    {
                        return false;
                    }
                }

                return true;
            }

            if (item is DisplaySegments2 segments)
            {
                bool all = true;
                segments.Walk(
                    (ax, ay, bx, by) =>
                    {
                        if (clip != null)
                        {
                            clipped.Clear();
                            ClipSegmentToRegion(clip, ax, ay, bx, by, clipped);

                            for (int p = 0; p + 3 < clipped.Count && all; p += 4)
                            {
                                all = onSegment(clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3]);
                            }
                        }
                        else
                        {
                            all = onSegment(ax, ay, bx, by);
                        }

                        return all;
                    }
                );
                return all;
            }

            foreach (KeyValuePair<double[], bool> chain in Chains(item))
            {
                double[] xy = chain.Key;
                int n = xy.Length / 2;

                if (n == 1)
                {
                    if (clip == null || PointInClip(clip, xy[0], xy[1]))
                    {
                        if (!onPoint(xy[0], xy[1]))
                        {
                            return false;
                        }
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
                            if (!onSegment(clipped[p], clipped[p + 1], clipped[p + 2], clipped[p + 3]))
                            {
                                return false;
                            }
                        }
                    }
                    else if (!onSegment(ax, ay, bx, by))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static DisplayBox BoundsForClip(DisplayItem2 item, DisplayClipRegion clip)
        {
            if (ReferenceEquals(item.BlockClip, clip))
            {
                return item.VisibleBounds;
            }

            DisplayBox b = item.Bounds;
            DisplayBox c = clip.Bounds;

            if (b.IsEmpty || c.IsEmpty)
            {
                return DisplayBox.Empty;
            }

            return new DisplayBox(
                Math.Max(b.MinX, c.MinX),
                Math.Max(b.MinY, c.MinY),
                Math.Min(b.MaxX, c.MaxX),
                Math.Min(b.MaxY, c.MaxY)
            );
        }

        private static bool IsDisplayOnlyFill(DisplayItem2 item) => item is DisplayFill2 fill && fill.IsDisplayOnly;

        private static bool IsSolidArea(DisplayItem2 item) =>
            (item is DisplayFill2 fill && !fill.IsDisplayOnly && !fill.IsOutlineOnly)
            || (item is DisplayText2 text && text.Parts == null)
            || (item is DisplayImage2 image && image.IsPickedInside);

        private static bool AreaContains(DisplayItem2 item, double x, double y)
        {
            switch (item)
            {
                case DisplayFill2 fill when !fill.IsDisplayOnly && !fill.IsOutlineOnly:
                    return fill.Contains(x, y);
                case DisplayText2 text when text.Parts == null:
                    return text.Contains(x, y);
                case DisplayImage2 image when image.IsPickedInside:
                    return image.Contains(x, y);
                default:
                    return false;
            }
        }

        private static bool TryGetSolidArea(DisplayItem2 item, out IReadOnlyList<double[]> rings)
        {
            switch (item)
            {
                case DisplayFill2 fill when !fill.IsDisplayOnly && !fill.IsOutlineOnly:
                    rings = fill.Rings;
                    return true;
                case DisplayText2 text when text.Parts == null:
                    rings = new[] { text.Corners() };
                    return true;
                case DisplayImage2 image when image.IsPickedInside:
                    rings = image.OutlineRings();
                    return true;
                default:
                    rings = null;
                    return false;
            }
        }

        /// <summary>
        /// Appends the pieces of <paramref name="clip"/>'s ring edges (and its parents') that lie inside
        /// the solid area <paramref name="item"/> and the full clip region, completing the boundary of
        /// <c>area ∩ clip</c> alongside the clipped edges of <paramref name="item"/>.
        /// </summary>
        private static void ClipClipEdgesToArea(
            DisplayItem2 item,
            IReadOnlyList<double[]> areaRings,
            DisplayClipRegion clip,
            List<double> pieces
        )
        {
            DisplayBox areaBounds = item.Bounds;

            if (areaBounds.IsEmpty || clip.Bounds.IsEmpty || !areaBounds.Intersects(clip.Bounds))
            {
                return;
            }

            var cuts = new List<double>(8);

            for (DisplayClipRegion region = clip; region != null; region = region.Parent)
            {
                foreach (double[] ring in region.Rings)
                {
                    ClipClipRingEdgesToArea(ring, item, areaBounds, areaRings, clip, cuts, pieces);
                }
            }
        }

        private static void ClipClipRingEdgesToArea(
            double[] clipRing,
            DisplayItem2 item,
            DisplayBox areaBounds,
            IReadOnlyList<double[]> areaRings,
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
                    || !DisplayClipRegion.SegmentMeets(areaBounds, ax, ay, bx, by)
                    || !DisplayClipRegion.SegmentMeets(clip.Bounds, ax, ay, bx, by)
                )
                {
                    continue;
                }

                double sx = bx - ax;
                double sy = by - ay;
                double segLen = Hypot(sx, sy);

                if (segLen <= 1E-12)
                {
                    continue;
                }

                cuts.Clear();
                cuts.Add(0.0);
                cuts.Add(1.0);

                for (int r = 0; r < areaRings.Count; r++)
                {
                    CollectRingCuts(areaRings[r], ax, ay, sx, sy, segLen, cuts);
                }

                for (DisplayClipRegion region = clip; region != null; region = region.Parent)
                {
                    foreach (double[] ring in region.Rings)
                    {
                        CollectRingCuts(ring, ax, ay, sx, sy, segLen, cuts);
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

                    if (AreaContains(item, mx, my) && PointInClip(clip, mx, my))
                    {
                        pieces.Add(ax + t0 * sx);
                        pieces.Add(ay + t0 * sy);
                        pieces.Add(ax + t1 * sx);
                        pieces.Add(ay + t1 * sy);
                    }
                }
            }
        }

        private static double Hypot(double dx, double dy)
        {
            double ax = Math.Abs(dx);
            double ay = Math.Abs(dy);
            double max = Math.Max(ax, ay);

            if (max == 0.0)
            {
                return 0.0;
            }

            double rx = ax / max;
            double ry = ay / max;
            return max * Math.Sqrt(rx * rx + ry * ry);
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
            double segLen = Hypot(sx, sy);

            if (segLen <= 1E-12)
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
                foreach (double[] ring in region.Rings)
                {
                    CollectRingCuts(ring, ax, ay, sx, sy, segLen, cuts);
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
            double segLen,
            List<double> cuts
        )
        {
            int n = ring.Length / 2;
            double ux = sx / segLen;
            double uy = sy / segLen;

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double cx = ring[2 * j];
                double cy = ring[2 * j + 1];
                double ex = ring[2 * i] - cx;
                double ey = ring[2 * i + 1] - cy;
                double eLen = Hypot(ex, ey);

                if (eLen <= 1E-12)
                {
                    continue;
                }

                double vx = ex / eLen;
                double vy = ey / eLen;
                double denom = ux * vy - uy * vx;

                if (Math.Abs(denom) > 1E-12)
                {
                    double qx = cx - ax;
                    double qy = cy - ay;
                    double t = (qx * vy - qy * vx) / denom / segLen;
                    double u = (qx * uy - qy * ux) / denom / eLen;

                    if (t > 0.0 && t < 1.0 && u >= -1E-9 && u <= 1.0 + 1E-9)
                    {
                        cuts.Add(t);
                    }
                }
                else
                {
                    double perp = Math.Abs((cx - ax) * uy - (cy - ay) * ux);

                    if (perp <= 1E-9 * segLen)
                    {
                        double tc = ((cx - ax) * ux + (cy - ay) * uy) / segLen;
                        double td = ((ring[2 * i] - ax) * ux + (ring[2 * i + 1] - ay) * uy) / segLen;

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
                double rLen = Hypot(rx, ry);

                if (!(rLen > 0.0))
                {
                    return i - 1;
                }

                // Across the fence's segment: where the two lines cross. Along it, or a point: the first end met.
                double sLen = Hypot(sx, sy);
                double ux = rx / rLen;
                double uy = ry / rLen;
                double part;

                if (sLen > 0.0)
                {
                    double vx = sx / sLen;
                    double vy = sy / sLen;
                    double cross = ux * vy - uy * vx;
                    part =
                        Math.Abs(cross) > 1E-12
                            ? ((ax - c.X) * vy - (ay - c.Y) * vx) / cross / rLen
                            : Math.Min((ax - c.X) * ux + (ay - c.Y) * uy, (bx - c.X) * ux + (by - c.Y) * uy) / rLen;
                }
                else
                {
                    part = ((ax - c.X) * ux + (ay - c.Y) * uy) / rLen;
                }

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

            double cdLen = Hypot(d.X - c.X, d.Y - c.Y);
            double abLen = Hypot(bx - ax, by - ay);
            double scale = Math.Max(cdLen, abLen);
            double epsCd = 1E-12 * cdLen * scale;
            double epsAb = 1E-12 * abLen * scale;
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

        /// <summary>The outline of an item as chains of points, each with whether it closes: an arc flattened, a fill's rings, a text's rotated box, an image's clip/parallelogram, or a viewport's clip/frame.</summary>
        private static IEnumerable<KeyValuePair<double[], bool>> Chains(DisplayItem2 item)
        {
            switch (item)
            {
                case DisplayPolyline2 chain:
                    yield return new KeyValuePair<double[], bool>(chain.Xy.ToArray(), chain.Closed);
                    break;
                case DisplaySegments2 segments:
                    IReadOnlyList<double> xy = segments.Xy;

                    for (int i = 0; i + 3 < xy.Count; i += 4)
                    {
                        yield return new KeyValuePair<double[], bool>(
                            new[] { xy[i], xy[i + 1], xy[i + 2], xy[i + 3] },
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
                case DisplayFill2 fill when !fill.IsDisplayOnly:
                    foreach (double[] ring in fill.Rings)
                    {
                        yield return new KeyValuePair<double[], bool>(ring, true);
                    }

                    break;
                case DisplayText2 text when text.Parts == null:
                    yield return new KeyValuePair<double[], bool>(text.Corners(), true);
                    break;
                case DisplayImage2 image:
                    foreach (double[] ring in image.OutlineRings())
                    {
                        yield return new KeyValuePair<double[], bool>(ring, true);
                    }

                    break;
                // A frame that is not seen is crossed by no polygon or fence.
                case DisplayViewport2 viewport when viewport.IsFrameHidden:
                    break;
                case DisplayViewport2 viewport when viewport.Clip != null:
                    yield return new KeyValuePair<double[], bool>(viewport.Clip.RegionRing(), true);

                    foreach (DisplayClip2 other in viewport.Clip.Others)
                    {
                        yield return new KeyValuePair<double[], bool>(other.RegionRing(), true);
                    }

                    break;
                default:
                    DisplayBox box = item.Bounds;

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
