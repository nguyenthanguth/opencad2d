using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The snaps that work from more than the cursor: Extension, Parallel and object snap tracking from points acquired by
    /// resting the cursor on them, and Apparent Intersection from two objects under the cursor or one clicked first.
    /// </summary>
    public sealed partial class ObjectSnap
    {
        /// <summary>AutoCAD keeps seven acquired points at most.</summary>
        private const int MostAcquired = 7;

        /// <summary>The most tracking lines one acquired point gives: a polar increment of half a degree.</summary>
        private const int MostTrackingLines = 720;

        private readonly List<CadAcquiredPoint> _acquired = new List<CadAcquiredPoint>();

        // The object clicked first for an extended apparent intersection; null until one is.
        private Curve _firstObject;

        /// <summary>
        /// The cursor has rested, as AutoCAD acquires a point when the cursor pauses on it: a point acquired before and within
        /// the aperture is let go; else, with object snap tracking on, the snap point under the cursor is acquired, and with
        /// Extension the end of a line or an arc there; else, with Parallel and a base point, the line under the cursor. A
        /// point acquired past the seventh lets the oldest go. A line 0,0 to 100,0 rested on at its end (99.6, 0.3) with Extension
        /// gives the end (100, 0) running on along +X.
        /// </summary>
        /// <param name="index">The index of the space under the cursor.</param>
        /// <param name="cursor">The cursor, in drawing units.</param>
        /// <param name="aperture">How near a point or object must come, in drawing units.</param>
        /// <param name="basePoint">The point the rubber band is drawn from, which Parallel needs; null for none.</param>
        /// <returns>Whether a point was acquired or let go.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the index is null.</exception>
        public bool Acquire(PickIndex index, GeoPoint2 cursor, double aperture, GeoPoint2? basePoint = null)
        {
            if (index == null)
            {
                throw new ArgumentNullException(nameof(index));
            }

            _active = Override ?? (IsOn ? Modes : CadSnapModes.None);
            bool extension = Has(CadSnapModes.Extension);
            bool parallel = Has(CadSnapModes.Parallel) && basePoint.HasValue;

            if (_active == CadSnapModes.None || aperture <= 0.0 || !(Tracking || extension || parallel))
            {
                return false;
            }

            // A point acquired before, rested on again, is let go: the nearest, the oldest of equals.
            int release = -1;
            double nearestRelease = double.MaxValue;

            for (int i = 0; i < _acquired.Count; i++)
            {
                double reach = (_acquired[i].Point - cursor).Length;

                if (reach <= aperture && reach < nearestRelease)
                {
                    release = i;
                    nearestRelease = reach;
                }
            }

            if (release >= 0)
            {
                _acquired.RemoveAt(release);
                return true;
            }

            var found = new Found { Ends = extension ? new List<End>() : null };
            Gather(index, cursor, aperture, basePoint, found);
            Candidate point = Tracking ? Best(found.Near) : null;
            End end = BestEnd(found.Ends);

            if (point != null || end != null)
            {
                CadAcquiredPoint acquired =
                    point != null && (end == null || point.Reach <= end.Reach)
                        ? new CadAcquiredPoint(point.Kind, point.Point, point.Handle)
                        : new CadAcquiredPoint(CadSnapKind.Extension, end.Point, end.Handle);

                // The end at the point acquired gives its run to Extension.
                if (end != null && (end.Point - acquired.Point).Length <= Tolerance.EqualPoint)
                {
                    acquired.Along = end.Along;
                    acquired.Arc = end.Arc;
                    acquired.AtArcStart = end.AtArcStart;
                }

                Add(acquired);
                return true;
            }

            if (!parallel)
            {
                return false;
            }

            // The line under the cursor, for Parallel: the nearest straight piece not drawn for a curve.
            Curve line = null;

            foreach (Curve curve in found.Curves)
            {
                if (
                    curve.Radius < 0.0
                    && !curve.Sampled
                    && curve.Run.Length > Tolerance.EqualPoint
                    && (line == null || CompareLines(curve, line) < 0)
                )
                {
                    line = curve;
                }
            }

            if (line == null)
            {
                return false;
            }

            GeoVector2 along = line.Run;
            Add(
                new CadAcquiredPoint(CadSnapKind.Parallel, line.Foot, line.Handle) { Direction = along / along.Length }
            );
            return true;
        }

        /// <summary>
        /// The point of model space a viewport shows under the cursor that object snap tracking would acquire, as
        /// <see cref="Acquire"/> finds it in a space but for the points of Extension and Parallel: the snap point near the
        /// cursor of the objects of the model index (the layers of <c>HiddenLayers</c> left out), the cursor and the aperture
        /// those of model space, the point taken to the sheet by <paramref name="toSheet"/>. Nothing is acquired.
        /// </summary>
        /// <param name="model">The index of model space.</param>
        /// <param name="cursor">The cursor, in model units.</param>
        /// <param name="aperture">The aperture, in model units.</param>
        /// <param name="scale">The sheet units to a model unit, which turns the distance from the cursor into sheet units.</param>
        /// <param name="toSheet">The viewport's mapping of a point of model space to the sheet.</param>
        /// <param name="reach">How far the point lies from the cursor, in sheet units.</param>
        /// <returns>The point to acquire, on the sheet; null where object snap tracking is off or no snap point is near.</returns>
        internal CadAcquiredPoint TrackingPointThrough(
            PickIndex model,
            GeoPoint2 cursor,
            double aperture,
            double scale,
            Func<GeoPoint2, GeoPoint2> toSheet,
            out double reach
        )
        {
            reach = double.MaxValue;
            _active = Override ?? (IsOn ? Modes : CadSnapModes.None);

            if (_active == CadSnapModes.None || !(aperture > 0.0) || !Tracking)
            {
                return null;
            }

            var found = new Found();
            Gather(model, cursor, aperture, null, found);
            Candidate point = Best(found.Near);

            if (point == null)
            {
                return null;
            }

            reach = point.Reach * scale;
            return new CadAcquiredPoint(point.Kind, toSheet(point.Point), point.Handle);
        }

        /// <summary>Acquires a point found by <see cref="TrackingPointThrough"/>, the oldest of seven let go as for any other.</summary>
        /// <param name="acquired">The point.</param>
        internal void AcquireFound(CadAcquiredPoint acquired) => Add(acquired);

        /// <summary>
        /// Acquires a point given rather than rested on, as AutoCAD's temporary track point (TT): while OTRACK is on, tracking
        /// lines run from it as from any point acquired, so that TT at (2 000, 0) holds the cursor near (2 000.3, 700) at
        /// (2 000, 700). It is drawn as a small cross and counts among the seven, the oldest let go first.
        /// </summary>
        /// <param name="point">The point, in drawing units.</param>
        public void AcquireTrackPoint(GeoPoint2 point) => Add(new CadAcquiredPoint(CadSnapKind.Tracking, point, null));

        /// <summary>Lets every acquired point go, and the object clicked first for an apparent intersection: the window calls it once a point is taken or the prompt goes.</summary>
        public void ClearAcquired()
        {
            _acquired.Clear();
            _firstObject = null;
        }

        /// <summary>
        /// Picks the object an <see cref="CadSnapKind.ExtendedApparentIntersection"/> offers as the first of two, as a click on
        /// it does in AutoCAD: the point is not taken, and the object under the cursor after gives where the two would cross,
        /// run on. Two lines 0,0 to 10,0 and 20,5 to 20,10, the first picked, give (20, 0) from anywhere on the second.
        /// </summary>
        /// <param name="result">The snap the click was given.</param>
        /// <returns>Whether the object was picked: false for any other snap.</returns>
        public bool TakeFirstObject(CadSnapResult result)
        {
            if (
                result == null
                || result.Kind != CadSnapKind.ExtendedApparentIntersection
                || !(result.Source is Curve curve)
            )
            {
                return false;
            }

            _firstObject = curve;
            return true;
        }

        private void Add(CadAcquiredPoint acquired)
        {
            if (_acquired.Count == MostAcquired)
            {
                _acquired.RemoveAt(0);
            }

            _acquired.Add(acquired);
        }

        private static int CompareLines(Curve a, Curve b)
        {
            int c = a.Reach.CompareTo(b.Reach);

            if (c == 0)
            {
                c = string.CompareOrdinal(a.Handle, b.Handle);
            }

            if (c == 0)
            {
                c = a.A.X.CompareTo(b.A.X);
            }

            if (c == 0)
            {
                c = a.A.Y.CompareTo(b.A.Y);
            }

            if (c == 0)
            {
                c = a.B.X.CompareTo(b.B.X);
            }

            return c != 0 ? c : a.B.Y.CompareTo(b.B.Y);
        }

        /// <summary>The end of a segment at <paramref name="at"/>, its run going on away from <paramref name="from"/>, where it lies within the aperture.</summary>
        private void AddEnd(
            List<End> ends,
            GeoPoint2 at,
            GeoPoint2 from,
            string handle,
            GeoPoint2 cursor,
            double aperture,
            double onIt
        )
        {
            GeoVector2 along = at - from;
            double length = along.Length;
            double reach = (at - cursor).Length;

            if (reach <= aperture && length > Tolerance.EqualPoint)
            {
                ends.Add(
                    new End
                    {
                        Point = at,
                        Handle = handle,
                        Reach = reach,
                        OnIt = onIt,
                        Along = along / length,
                    }
                );
            }
        }

        /// <summary>An end of an arc, its run going on round the circle away from the sweep, where it lies within the aperture.</summary>
        private static void AddEnd(
            List<End> ends,
            DisplayArc2 arc,
            bool atStart,
            GeoPoint2 at,
            GeoPoint2 cursor,
            double aperture,
            double onIt
        )
        {
            double reach = (at - cursor).Length;

            if (reach <= aperture)
            {
                ends.Add(
                    new End
                    {
                        Point = at,
                        Handle = arc.Handle,
                        Reach = reach,
                        OnIt = onIt,
                        Arc = arc,
                        AtArcStart = atStart,
                    }
                );
            }
        }

        /// <summary>The end nearest the cursor, then of the piece nearest it, then by handle, X, Y and the run.</summary>
        private static End BestEnd(List<End> ends)
        {
            End best = null;

            if (ends == null)
            {
                return null;
            }

            foreach (End end in ends)
            {
                if (best == null || end.CompareTo(best) < 0)
                {
                    best = end;
                }
            }

            return best;
        }

        /// <summary>
        /// Apparent intersections: where two curves under the aperture would cross run on, near the cursor; where the object
        /// clicked first and one under the cursor would; and, for a click, the object under the cursor offered as the first.
        /// Curves drawn as chains (splines, ellipses) have no run and are left out.
        /// </summary>
        private void AddApparent(
            PickIndex index,
            List<Curve> curves,
            GeoPoint2 cursor,
            double aperture,
            List<Candidate> near,
            List<Candidate> onObject,
            List<Candidate> offered
        )
        {
            Curve offer = null;
            Candidate bestNear = null;
            Curve bestNearA = null;
            Curve bestNearB = null;
            Candidate bestOnObject = null;
            Curve bestOnObjectCurve = null;

            // Run on for INT (ExtendedIntersections), two objects at one height only, and never two pieces of one object.
            bool apart = !Has(CadSnapModes.ApparentIntersection);
            CadSnapKind crossing = apart ? CadSnapKind.Intersection : CadSnapKind.ApparentIntersection;

            // The pairs, nearest carrier first. Two curves cross on both of their carriers (the endless line or the whole
            // circle each is taken as), so a crossing is no nearer the cursor than the farther carrier is: once a crossing is
            // held, or the aperture is the limit, a pair whose farther carrier lies beyond it cannot give a nearer one, and
            // the walk stops there. Of crossings that tie in everything Compare reads, the one of the first pair in the order
            // the curves were found is kept, as a walk of the pairs in that order keeps it.
            int[] order = ApparentOrder(curves, cursor, out double[] away, out int ordered);
            double slack = 10.0 * Tolerance.EqualPoint;
            int bestI = -1,
                bestJ = -1,
                bestK = -1;

            for (int q = 1; q < ordered; q++)
            {
                double limit =
                    bestNear != null ? bestNear.Reach
                    : SnapOnHit ? double.PositiveInfinity
                    : aperture;

                if (away[order[q]] - slack > limit)
                {
                    break;
                }

                for (int p = 0; p < q; p++)
                {
                    int i = Math.Min(order[p], order[q]);
                    int j = Math.Max(order[p], order[q]);
                    Curve a = curves[i];
                    Curve b = curves[j];
                    GeoPoint2 first = default;
                    GeoPoint2 second = default;
                    int made =
                        apart && string.Equals(a.Handle, b.Handle, StringComparison.Ordinal)
                            ? 0
                            : Cross(a, b, true, out first, out second);

                    for (int k = 0; k < made; k++)
                    {
                        GeoPoint2 point = k == 0 ? first : second;
                        double reach = (point - cursor).Length;

                        if (apart && !SameZ(a, b, point))
                        {
                            continue;
                        }

                        if (!SnapOnHit && reach > aperture)
                        {
                            continue;
                        }

                        if (bestNear != null && reach > bestNear.Reach)
                        {
                            continue;
                        }

                        string handle = string.CompareOrdinal(a.Handle, b.Handle) <= 0 ? a.Handle : b.Handle;
                        var candidate = new Candidate(crossing, point, handle, reach);
                        int compared = bestNear == null ? -1 : Compare(candidate, bestNear);

                        if (
                            compared < 0
                            || (
                                compared == 0 && (i < bestI || (i == bestI && (j < bestJ || (j == bestJ && k < bestK))))
                            )
                        )
                        {
                            bestNear = candidate;
                            bestNearA = a;
                            bestNearB = b;
                            bestI = i;
                            bestJ = j;
                            bestK = k;
                        }
                    }
                }
            }

            for (int i = 0; i < curves.Count; i++)
            {
                Curve a = curves[i];

                if (a.Sampled)
                {
                    continue;
                }

                if (_firstObject != null)
                {
                    // The crossing nearer the cursor of the two a circle may give is taken first.
                    int made = Cross(_firstObject, a, true, out GeoPoint2 first, out GeoPoint2 second);

                    for (int k = 0; k < made; k++)
                    {
                        GeoPoint2 point = k == 0 ? first : second;
                        double reach = a.Reach + (point - cursor).Length * 1E-9;

                        if (bestOnObject != null && reach > bestOnObject.Reach)
                        {
                            continue;
                        }

                        var candidate = new Candidate(CadSnapKind.ApparentIntersection, point, a.Handle, reach);

                        if (bestOnObject == null || Compare(candidate, bestOnObject) < 0)
                        {
                            bestOnObject = candidate;
                            bestOnObjectCurve = a;
                        }
                    }
                }

                if (offer == null || CompareOffers(a, offer) < 0)
                {
                    offer = a;
                }
            }

            // Compute Z at most once for the winning candidate rather than for every crossing pair.
            if (bestNear != null)
            {
                string otherHandle = string.Equals(bestNear.Handle, bestNearA.Handle, StringComparison.Ordinal)
                    ? bestNearB.Handle
                    : bestNearA.Handle;
                near.Add(
                    new Candidate(
                        bestNear.Kind,
                        bestNear.Point,
                        bestNear.Handle,
                        bestNear.Reach,
                        explicitZ: ApparentZ(index, bestNearA, bestNearB, bestNear.Point),
                        secondHandle: otherHandle
                    )
                );
            }

            if (bestOnObject != null)
            {
                onObject.Add(
                    new Candidate(
                        bestOnObject.Kind,
                        bestOnObject.Point,
                        bestOnObject.Handle,
                        bestOnObject.Reach,
                        explicitZ: ApparentZ(index, _firstObject, bestOnObjectCurve, bestOnObject.Point),
                        secondHandle: _firstObject.Handle,
                        secondHandleFirst: true
                    )
                );
            }

            if (offer != null)
            {
                offered.Add(
                    new Candidate(
                        CadSnapKind.ExtendedApparentIntersection,
                        offer.NearestTo(cursor, Tolerance),
                        offer.Handle,
                        offer.Reach,
                        source: offer
                    )
                );
            }
        }

        /// <summary>
        /// The curves that take part in the pairs of <see cref="AddApparent"/> (those not drawn as chains), their numbers in the
        /// order of how far the cursor lies from the carrier of each, the endless line or the whole circle, nearest first and,
        /// of curves as far, the first found first; <paramref name="away"/> holds that distance by the curve's number in
        /// <paramref name="curves"/>, and a line of no length, which crosses nothing, is infinitely far.
        /// </summary>
        private static int[] ApparentOrder(List<Curve> curves, GeoPoint2 cursor, out double[] away, out int ordered)
        {
            var order = new int[curves.Count];
            away = new double[curves.Count];
            ordered = 0;

            for (int i = 0; i < curves.Count; i++)
            {
                Curve curve = curves[i];

                if (curve.Sampled)
                {
                    continue;
                }

                double distance;

                if (curve.Radius < 0.0)
                {
                    GeoVector2 run = curve.Run;
                    GeoVector2 toCursor = cursor - curve.A;
                    distance = Math.Abs(run.X * toCursor.Y - run.Y * toCursor.X) / run.Length;
                }
                else
                {
                    distance = Math.Abs((cursor - curve.Center).Length - curve.Radius);
                }

                away[i] = double.IsNaN(distance) ? double.PositiveInfinity : distance;
                order[ordered++] = i;
            }

            if (ordered > 1)
            {
                double[] by = away;
                Array.Sort(
                    order,
                    0,
                    ordered,
                    Comparer<int>.Create(
                        (x, y) =>
                        {
                            int c = by[x].CompareTo(by[y]);
                            return c != 0 ? c : x.CompareTo(y);
                        }
                    )
                );
            }

            return order;
        }

        /// <summary>
        /// World Z at an apparent intersection of two curves: AutoCAD 2021 takes the Z of the curve drawn later
        /// (higher in draw order) when the two curves have different elevations.
        /// </summary>
        private double? ApparentZ(PickIndex index, Curve a, Curve b, GeoPoint2 point)
        {
            if (EntityOf == null || string.IsNullOrEmpty(a.Handle) || string.IsNullOrEmpty(b.Handle))
            {
                return null;
            }

            DxfEntity entityA = EntityOf(a.Handle);
            DxfEntity entityB = EntityOf(b.Handle);
            DisplayList2 list = index.List;

            if (
                entityA == null
                || entityB == null
                || !CadCommands.TryEntityZAt(entityA, point, out double za, list)
                || !CadCommands.TryEntityZAt(entityB, point, out double zb, list)
            )
            {
                return null;
            }

            if (Math.Abs(za - zb) <= Tolerance.EqualPoint)
            {
                return za;
            }

            // Pick the entity appearing later (on top) in draw order, matching AutoCAD 2021; the place of its last item says.
            IReadOnlyList<int> ofA = index.IndicesOf(a.Handle);
            IReadOnlyList<int> ofB = index.IndicesOf(b.Handle);
            int lastA = ofA.Count > 0 ? ofA[ofA.Count - 1] : -1;
            int lastB = ofB.Count > 0 ? ofB[ofB.Count - 1] : -1;
            return lastA >= 0 && lastA >= lastB ? za : zb;
        }

        private static int CompareOffers(Curve a, Curve b)
        {
            int c = a.Reach.CompareTo(b.Reach);

            if (c == 0)
            {
                c = string.CompareOrdinal(a.Handle, b.Handle);
            }

            if (c == 0)
            {
                c = a.Radius.CompareTo(b.Radius);
            }

            if (c == 0)
            {
                c = (a.Radius < 0.0 ? a.A.X : a.Center.X).CompareTo(b.Radius < 0.0 ? b.A.X : b.Center.X);
            }

            return c != 0 ? c : (a.Radius < 0.0 ? a.A.Y : a.Center.Y).CompareTo(b.Radius < 0.0 ? b.A.Y : b.Center.Y);
        }

        /// <summary>
        /// The points the acquired points give: on an extension, a parallel or a tracking line within the aperture of the
        /// cursor (<paramref name="tracked"/>), and where two of these lines cross within it (<paramref name="near"/>), the
        /// polar lines from the base point among them while POLAR is on. Where ortho holds the cursor, AutoCAD 2021 gives the
        /// crossing of an extension with the axis ortho takes towards the point acquired, and nothing for a parallel.
        /// </summary>
        private void AddTracking(
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            List<Candidate> near,
            List<Candidate> tracked
        )
        {
            if (_acquired.Count == 0)
            {
                return;
            }

            var paths = new List<TrackPath>();
            // ORTHO taken on by a held key puts POLAR aside, as ORTHO switched on does.
            bool polar = Polar && !(FlipsOrtho && !Ortho) && PolarAngle > 0.0 && !double.IsInfinity(PolarAngle);
            // With POLAR on as well AutoCAD 2021 ignores ortho.
            bool ortho = HoldsOrtho && !polar && basePoint.HasValue;
            double increment = polar ? PolarAngle : Math.PI / 2.0;
            int lines = TrackingLineCount(increment);

            // The lines from the points acquired run on the polar angles too only where POLARMODE says so (2), else level and upright.
            double trackIncrement = polar && TracksPolarAngles ? increment : Math.PI / 2.0;
            int trackLines = TrackingLineCount(trackIncrement);

            // The additional angles (POLARMODE 4) run with the polar ones; the polar lines from the base point are counted from
            // the last segment (POLARMODE 1), those from the points acquired from the X axis; both turned by SNAPANG, as the
            // polar angles are. Level and upright lines follow the snap's axes: turned by SNAPANG, or those of the isometric
            // plane, as AutoCAD's ortho does.
            double snapTurn = IsTurned() ? SnapAngle : 0.0;
            List<double> trackRays =
                polar && TracksPolarAngles ? Rays(trackLines, trackIncrement, snapTurn, true) : OrthoRays();

            foreach (CadAcquiredPoint acquired in _acquired)
            {
                if (acquired.Direction.HasValue)
                {
                    // A line acquired for Parallel: the endless line through the base point along it, as two rays.
                    if (basePoint.HasValue && Has(CadSnapModes.Parallel) && !ortho)
                    {
                        paths.Add(
                            new TrackPath(
                                basePoint.Value,
                                acquired.Direction.Value,
                                CadSnapKind.Parallel,
                                acquired.Handle,
                                acquired
                            )
                        );
                        paths.Add(
                            new TrackPath(
                                basePoint.Value,
                                -acquired.Direction.Value,
                                CadSnapKind.Parallel,
                                acquired.Handle,
                                acquired
                            )
                        );
                    }

                    continue;
                }

                if (Has(CadSnapModes.Extension) && acquired.Along.HasValue)
                {
                    paths.Add(
                        new TrackPath(
                            acquired.Point,
                            acquired.Along.Value,
                            CadSnapKind.Extension,
                            acquired.Handle,
                            acquired
                        )
                    );
                }

                if (Has(CadSnapModes.Extension) && acquired.Arc != null)
                {
                    AddArcExtension(acquired, cursor, aperture, tracked);
                }

                if (Tracking)
                {
                    foreach (double angle in trackRays)
                    {
                        GeoVector2 direction = _ucs.ToWorld(new GeoVector2(Math.Cos(angle), Math.Sin(angle)));
                        paths.Add(
                            new TrackPath(acquired.Point, direction, CadSnapKind.Tracking, acquired.Handle, acquired)
                        );
                    }
                }
            }

            // The polar lines from the base point cross the others, as AutoCAD's polar and tracking lines do.
            if (polar && basePoint.HasValue && Tracking)
            {
                foreach (double angle in Rays(lines, increment, RelativeTurn() ?? snapTurn, true))
                {
                    GeoVector2 direction = _ucs.ToWorld(new GeoVector2(Math.Cos(angle), Math.Sin(angle)));
                    paths.Add(new TrackPath(basePoint.Value, direction, CadSnapKind.Polar, null, null));
                }
            }

            // Ortho holds the cursor on its axis through the base point, the one the cursor lies nearer (null where it has no way).
            // With POLAR on as well AutoCAD 2021 ignores ortho (probe S7), so the lines are those of polar tracking.
            TrackPath orthoAxis = null;

            if (ortho && Tracking)
            {
                GeoPoint2 from = _ucs.ToUcs(basePoint.Value);
                GeoVector2 way = OrthoHeld(from, _ucs.ToUcs(cursor)) - from;

                if (way.Length > Tolerance.EqualVector)
                {
                    GeoVector2 direction = _ucs.ToWorld(new GeoVector2(way.X / way.Length, way.Y / way.Length));
                    orthoAxis = new TrackPath(basePoint.Value, direction, CadSnapKind.Ortho, null, null);
                }
            }

            // Only lines passing within the aperture of the cursor can give a point near it.
            var close = new List<TrackPath>();
            var reaches = new List<double>();

            foreach (TrackPath path in paths)
            {
                double along =
                    (cursor.X - path.From.X) * path.Direction.X + (cursor.Y - path.From.Y) * path.Direction.Y;

                if (along < -aperture)
                {
                    continue;
                }

                GeoPoint2 foot = path.From + path.Direction * Math.Max(0.0, along);
                double reach = (foot - cursor).Length;

                if (reach > aperture)
                {
                    continue;
                }

                close.Add(path);
                reaches.Add(reach);

                if (ortho && path.Kind == CadSnapKind.Extension)
                {
                    if (along > Tolerance.EqualPoint && OrthoCrossing(basePoint.Value, path, out GeoPoint2 crossed))
                    {
                        tracked.Add(
                            new Candidate(
                                CadSnapKind.Extension,
                                crossed,
                                path.Handle,
                                reach,
                                new[] { new[] { path.From, crossed }, new[] { basePoint.Value, crossed } }
                            )
                        );
                    }

                    continue;
                }

                // Under ortho a tracking line gives only its crossing with the axis, below.
                if (
                    path.Kind != CadSnapKind.Polar
                    && !(path.Kind == CadSnapKind.Extension && along <= Tolerance.EqualPoint)
                    && !(orthoAxis != null && path.Kind == CadSnapKind.Tracking)
                )
                {
                    GeoPoint2 at = path.Kind == CadSnapKind.Tracking ? PolarSnapped(path, along, foot) : foot;
                    tracked.Add(new Candidate(path.Kind, at, path.Handle, reach, new[] { new[] { path.From, at } }));
                }
            }

            if (orthoAxis != null)
            {
                // Where ortho holds the cursor, a tracking line passing within the aperture of the cursor gives its crossing
                // with the axis, wherever that lies (CMD-20, AutoCAD 2021: a base 30,40 and the point 100,100 acquired give
                // 100,40 for the cursor at 100.04,80.3, and 30,100 for the cursor at 60,98, level line y = 100). A line along
                // the axis gives nothing, nor does the crossing of two tracking lines: the point stays on the axis, as the
                // cursor at 101,149 with 100,100 and 250,150 acquired gives 30,150, not 100,150. The extension and parallel
                // lines are not measured under ortho and give what they gave.
                for (int i = 0; i < close.Count; i++)
                {
                    TrackPath b = close[i];

                    if (b.Kind != CadSnapKind.Tracking)
                    {
                        continue;
                    }

                    // The level and upright lines of the world's axes come from cos and sin, a hair off them: made exact for the
                    // point. Where the snap, the UCS or the plane is turned the lines are the axis's own, and kept.
                    if (_ucs.IsWorld && !IsTurned() && !Isoplane.HasValue)
                    {
                        b = new TrackPath(b.From, Squared(b.Direction), b.Kind, b.Handle, b.Owner);
                    }

                    if (!Crossing(orthoAxis, b, out GeoPoint2 point))
                    {
                        continue;
                    }

                    tracked.Add(
                        new Candidate(
                            CadSnapKind.Tracking,
                            point,
                            b.Handle,
                            reaches[i],
                            new[] { new[] { b.From, point }, new[] { orthoAxis.From, point } }
                        )
                    );
                }
            }

            for (int i = 0; i < close.Count; i++)
            {
                for (int j = i + 1; j < close.Count; j++)
                {
                    TrackPath a = close[i];
                    TrackPath b = close[j];

                    // Two lines from one acquired point, or from the base point, meet only there; under ortho the crossing of
                    // a tracking line with another is off the axis.
                    if (
                        (a.Owner != null && a.Owner == b.Owner)
                        || (a.Kind == CadSnapKind.Polar && b.Kind == CadSnapKind.Polar)
                        || (orthoAxis != null && (a.Kind == CadSnapKind.Tracking || b.Kind == CadSnapKind.Tracking))
                        || !Crossing(a, b, out GeoPoint2 point)
                    )
                    {
                        continue;
                    }

                    double reach = (point - cursor).Length;

                    if (reach > aperture)
                    {
                        continue;
                    }

                    bool tracking =
                        a.Kind == CadSnapKind.Tracking
                        || b.Kind == CadSnapKind.Tracking
                        || a.Kind == CadSnapKind.Polar
                        || b.Kind == CadSnapKind.Polar;
                    string handle =
                        b.Handle == null || (a.Handle != null && string.CompareOrdinal(a.Handle, b.Handle) <= 0)
                            ? a.Handle
                            : b.Handle;
                    near.Add(
                        new Candidate(
                            tracking ? CadSnapKind.Tracking : CadSnapKind.Intersection,
                            point,
                            handle,
                            reach,
                            new[] { new[] { a.From, point }, new[] { b.From, point } }
                        )
                    );
                }
            }
        }

        /// <summary>
        /// Where the line of an extension crosses the axis through the base point that ortho takes towards the point the
        /// extension runs from, behind that point as well; false where the two run alongside.
        /// </summary>
        private bool OrthoCrossing(GeoPoint2 basePoint, TrackPath extension, out GeoPoint2 point)
        {
            point = extension.From;
            GeoPoint2 from = _ucs.ToUcs(basePoint);
            GeoVector2 way = OrthoHeld(from, _ucs.ToUcs(extension.From)) - from;

            if (way.Length <= Tolerance.EqualVector)
            {
                return false;
            }

            GeoVector2 axis = _ucs.ToWorld(new GeoVector2(way.X / way.Length, way.Y / way.Length));

            // The axes of the world come from a turn and back, a hair off them: made exact for the point.
            if (_ucs.IsWorld && !IsTurned() && !Isoplane.HasValue)
            {
                axis = Squared(axis);
            }

            GeoVector2 along = extension.Direction;
            double denominator = axis.X * along.Y - axis.Y * along.X;

            if (Math.Abs(denominator) <= Tolerance.EqualVector)
            {
                return false;
            }

            GeoVector2 q = extension.From - basePoint;
            point = basePoint + axis * ((q.X * along.Y - q.Y * along.X) / denominator);
            return true;
        }

        /// <summary>Where two lines run on from their points meet: false where they are alongside, start at one point, or meet behind either start.</summary>
        private bool Crossing(TrackPath a, TrackPath b, out GeoPoint2 point)
        {
            point = a.From;
            double denominator = a.Direction.X * b.Direction.Y - a.Direction.Y * b.Direction.X;

            if ((a.From - b.From).Length <= Tolerance.EqualPoint || Math.Abs(denominator) <= Tolerance.EqualVector)
            {
                return false;
            }

            GeoVector2 q = b.From - a.From;
            double t = (q.X * b.Direction.Y - q.Y * b.Direction.X) / denominator;
            double u = (q.X * a.Direction.Y - q.Y * a.Direction.X) / denominator;

            if (t < -Tolerance.EqualPoint || u < -Tolerance.EqualPoint)
            {
                return false;
            }

            point = a.From + a.Direction * t;
            return true;
        }

        /// <summary>A direction within the vector tolerance of an axis of the world, put exactly on it; for the lines of a snap that is not turned.</summary>
        private GeoVector2 Squared(GeoVector2 direction) =>
            Math.Abs(direction.X) <= Tolerance.EqualVector ? new GeoVector2(0.0, Math.Sign(direction.Y))
            : Math.Abs(direction.Y) <= Tolerance.EqualVector ? new GeoVector2(Math.Sign(direction.X), 0.0)
            : direction;

        /// <summary>
        /// The directions, in the UCS, of the level and upright tracking lines from a point acquired: both ways along the two
        /// axes of the snap, turned by <see cref="SnapAngle"/>, or along those of the isometric plane, as ortho holds the
        /// cursor. With a snap turned by 30 degrees they run at 30, 120, 210 and 300; on the top isoplane at 30, 150, 210 and 330.
        /// </summary>
        private List<double> OrthoRays()
        {
            double turn = IsTurned() ? SnapAngle : 0.0;

            if (!Isoplane.HasValue)
            {
                return Rays(4, Math.PI / 2.0, turn, false);
            }

            OrthoAxes(out double first, out double second);
            return new List<double> { turn + first, turn + second, turn + first + Math.PI, turn + second + Math.PI };
        }

        /// <summary>
        /// The point a tracking line from a point acquired gives at the cursor while SNAP steps along the polar angles
        /// (<see cref="PolarSnap"/>): taken to a whole number of <see cref="PolarDistance"/>, or of the snap X spacing where
        /// that is not above nought, from the point acquired, as AutoCAD's PolarSnap steps along tracking paths; with a
        /// distance of 25, a cursor 37 along the line is put 25 along it. The foot of the cursor on the line otherwise.
        /// </summary>
        private GeoPoint2 PolarSnapped(TrackPath path, double along, GeoPoint2 foot)
        {
            double step = PolarDistance > 0.0 ? PolarDistance : GridX;

            if (!GridSnap || !PolarSnap || !(step > 0.0))
            {
                return foot;
            }

            double steps = Math.Round(Math.Max(0.0, along) / step, MidpointRounding.AwayFromZero);
            return path.From + path.Direction * (steps * step);
        }

        /// <summary>The run of an acquired end of an arc: the point of its circle at the cursor's angle, where that lies off the arc and the cursor near the circle.</summary>
        private void AddArcExtension(
            CadAcquiredPoint acquired,
            GeoPoint2 cursor,
            double aperture,
            List<Candidate> tracked
        )
        {
            DisplayArc2 arc = acquired.Arc;
            double fromCenter = Math.Sqrt(
                (cursor.X - arc.Cx) * (cursor.X - arc.Cx) + (cursor.Y - arc.Cy) * (cursor.Y - arc.Cy)
            );
            double reach = Math.Abs(fromCenter - arc.Radius);

            if (reach > aperture || fromCenter <= Tolerance.EqualPoint)
            {
                return;
            }

            // The run leaves the end away from the sweep: forward from the end angle, back from the start angle.
            double sign = (arc.Sweep >= 0.0 ? 1.0 : -1.0) * (acquired.AtArcStart ? -1.0 : 1.0);
            double from = acquired.AtArcStart ? arc.Start : arc.Start + arc.Sweep;
            double angle = Math.Atan2(cursor.Y - arc.Cy, cursor.X - arc.Cx);
            double gone = sign * (angle - from);
            gone -= 2.0 * Math.PI * Math.Floor(gone / (2.0 * Math.PI));
            double room = 2.0 * Math.PI - Math.Abs(arc.Sweep);

            if (gone * arc.Radius <= Tolerance.EqualPoint || gone >= room)
            {
                return;
            }

            int steps = Math.Max(1, (int)Math.Ceiling(gone / (Math.PI / 36.0)));
            var track = new GeoPoint2[steps + 1];

            for (int i = 0; i <= steps; i++)
            {
                arc.PointAt(from + sign * gone * i / steps, out double x, out double y);
                track[i] = new GeoPoint2(x, y);
            }

            tracked.Add(new Candidate(CadSnapKind.Extension, track[steps], acquired.Handle, reach, new[] { track }));
        }

        /// <summary>The end of a line or an arc near the cursor, whose run Extension may follow.</summary>
        private sealed class End
        {
            public GeoPoint2 Point { get; set; }

            public string Handle { get; set; }

            /// <summary>How far the end lies from the cursor.</summary>
            public double Reach { get; set; }

            /// <summary>How far the piece it ends lies from the cursor: of two pieces meeting at a corner, the one under the cursor wins.</summary>
            public double OnIt { get; set; }

            public GeoVector2? Along { get; set; }

            public DisplayArc2 Arc { get; set; }

            public bool AtArcStart { get; set; }

            public int CompareTo(End other)
            {
                int c = Reach.CompareTo(other.Reach);

                if (c == 0)
                {
                    c = OnIt.CompareTo(other.OnIt);
                }

                if (c == 0)
                {
                    c = string.CompareOrdinal(Handle, other.Handle);
                }

                if (c == 0)
                {
                    c = Point.X.CompareTo(other.Point.X);
                }

                if (c == 0)
                {
                    c = Point.Y.CompareTo(other.Point.Y);
                }

                if (c == 0)
                {
                    c = (Along?.X ?? 2.0).CompareTo(other.Along?.X ?? 2.0);
                }

                if (c == 0)
                {
                    c = (Along?.Y ?? 2.0).CompareTo(other.Along?.Y ?? 2.0);
                }

                return c != 0 ? c : AtArcStart.CompareTo(other.AtArcStart);
            }
        }

        /// <summary>A ray a tracked point may lie on: from an acquired point, an end, or the base point, along a unit direction.</summary>
        private sealed class TrackPath
        {
            public TrackPath(
                GeoPoint2 from,
                GeoVector2 direction,
                CadSnapKind kind,
                string handle,
                CadAcquiredPoint owner
            )
            {
                From = from;
                Direction = direction;
                Kind = kind;
                Handle = handle;
                Owner = owner;
            }

            public GeoPoint2 From { get; }

            public GeoVector2 Direction { get; }

            public CadSnapKind Kind { get; }

            public string Handle { get; }

            /// <summary>The acquired point it runs from; null for a polar line from the base point.</summary>
            public CadAcquiredPoint Owner { get; }
        }

        private static int TrackingLineCount(double increment)
        {
            if (!(increment > 0.0) || double.IsInfinity(increment))
            {
                return 1;
            }

            double count = Math.Floor((2.0 * Math.PI - 1E-9) / increment) + 1.0;
            return count >= MostTrackingLines ? MostTrackingLines : Math.Max(1, (int)count);
        }
    }
}
