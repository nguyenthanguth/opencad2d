using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The snap functions of CAL (<c>end</c>, <c>mid</c>, <c>cen</c>, <c>qua</c>, <c>nea</c>, <c>ins</c>, <c>nod</c>, <c>int</c>,
    /// <c>per</c>, <c>tan</c>) and <c>rad</c>: what the object picked gives, as AutoCAD's "Select entity for END snap:" takes
    /// it. The snap is made on the object picked alone, wherever the pick lay on it: the end nearest the pick, the quadrant
    /// nearest the pick; <c>per</c> and <c>tan</c> from the last point.
    /// </summary>
    internal static class CadCalcSnap
    {
        /// <summary>What AutoCAD says of an object that has no point or radius of the kind asked.</summary>
        internal const string ImproperType = "Improper type of object picked.";

        /// <summary>What AutoCAD says of a straight segment of a polyline where the radius of an arc segment is asked.</summary>
        internal const string StraightSegment = "Polyline arc segment must be picked.";

        /// <summary>The snap an object snap function of CAL makes, as the snaps of the cursor name it.</summary>
        private static CadSnapKind KindOf(string mode)
        {
            switch (mode)
            {
                case "END":
                    return CadSnapKind.Endpoint;
                case "INS":
                    return CadSnapKind.Insertion;
                case "INT":
                    return CadSnapKind.Intersection;
                case "MID":
                    return CadSnapKind.Midpoint;
                case "CEN":
                    return CadSnapKind.Center;
                case "NEA":
                    return CadSnapKind.Nearest;
                case "NOD":
                    return CadSnapKind.Node;
                case "QUA":
                    return CadSnapKind.Quadrant;
                case "PER":
                    return CadSnapKind.Perpendicular;
                default:
                    return CadSnapKind.Tangent;
            }
        }

        internal static CadSnapModes ModeOf(CadSnapKind kind)
        {
            switch (kind)
            {
                case CadSnapKind.Endpoint:
                    return CadSnapModes.Endpoint;
                case CadSnapKind.Insertion:
                    return CadSnapModes.Insertion;
                case CadSnapKind.Intersection:
                    return CadSnapModes.Intersection;
                case CadSnapKind.ApparentIntersection:
                    return CadSnapModes.ApparentIntersection;
                case CadSnapKind.GeometricCenter:
                    return CadSnapModes.GeometricCenter;
                case CadSnapKind.Midpoint:
                    return CadSnapModes.Midpoint;
                case CadSnapKind.Center:
                    return CadSnapModes.Center;
                case CadSnapKind.Nearest:
                    return CadSnapModes.Nearest;
                case CadSnapKind.Node:
                    return CadSnapModes.Node;
                case CadSnapKind.Quadrant:
                    return CadSnapModes.Quadrant;
                case CadSnapKind.Perpendicular:
                    return CadSnapModes.Perpendicular;
                default:
                    return CadSnapModes.Tangent;
            }
        }

        /// <summary>
        /// The point an object snap of an object gives, near a pick: null where the object has no such point (a circle has no
        /// end, a line no centre), which AutoCAD answers "Improper type of object picked.".
        /// </summary>
        /// <param name="session">The session, whose drawing and last point (for per and tan) are used.</param>
        /// <param name="mode">END, INS, INT, MID, CEN, NEA, NOD, QUA, PER or TAN.</param>
        /// <param name="handle">The object picked.</param>
        /// <param name="pick">Where it was picked.</param>
        /// <returns>The point, or null.</returns>
        internal static GeoPoint2? Snap(CadCommandSession session, string mode, string handle, GeoPoint2 pick)
        {
            CadSnapKind kind = KindOf(mode);
            bool fromLast = kind == CadSnapKind.Perpendicular || kind == CadSnapKind.Tangent;
            return Snap(session, kind, handle, pick, fromLast ? session.LastPoint : (GeoPoint2?)null);
        }

        /// <summary>As <see cref="Snap(CadCommandSession, string, string, GeoPoint2)"/>, preserving the 3D world Z of the snapped entity (or ELEVATION when OSNAPZ=1).</summary>
        internal static GeoPoint3? Snap3(CadCommandSession session, string mode, string handle, GeoPoint2 pick)
        {
            CadSnapKind kind = KindOf(mode);
            bool fromLast = kind == CadSnapKind.Perpendicular || kind == CadSnapKind.Tangent;
            GeoPoint2? from = fromLast ? session.LastPoint : (GeoPoint2?)null;
            CadSnapResult found = SnapOnObject(session, kind, handle, pick, from, null, out PickIndex whole);
            return found != null
                ? ResolveSnap3(session, found, kind == CadSnapKind.Intersection ? null : handle, whole)
                : (GeoPoint3?)null;
        }

        /// <summary>
        /// The object-snap search half-width in drawing units, as AutoCAD 2021 sizes it for <c>(osnap)</c> and CAL's snap
        /// functions: <c>APERTURE</c> pixels (default 10) divided by the current view's pixels per unit.
        /// </summary>
        internal static double Aperture(CadCommandSession session)
        {
            double pixels = 10.0;
            CadSystemVariable variable = session.Registry.FindVariable("APERTURE");

            if (variable != null)
            {
                double[] numbers = variable.GetNumbers(session);

                if (numbers != null && numbers.Length > 0 && numbers[0] > 0.0)
                {
                    pixels = numbers[0];
                }
            }

            CadView view = session.WorkView ?? session.CommandView;

            if (view != null && view.PixelsPerUnit > 0.0)
            {
                return Math.Max(pixels / view.PixelsPerUnit, 1E-9);
            }

            return Math.Max(session.SnapAperture, 1E-9);
        }

        /// <summary>Whether hatch pattern lines are ignored by object snaps (OSOPTIONS bit 1, default on).</summary>
        internal static bool IgnoreHatchObjects(CadCommandSession session) => (OsnapOptions(session) & 1) != 0;

        private static int OsnapOptions(CadCommandSession session)
        {
            CadSystemVariable variable = session?.Registry.FindVariable("OSOPTIONS");
            double[] numbers = variable?.GetNumbers(session);
            return numbers != null && numbers.Length > 0 ? (int)numbers[0] : 3;
        }

        /// <summary>
        /// The nearest snap result of <paramref name="modes"/> from any object whose visible geometry enters the APERTURE box
        /// around <paramref name="at"/> at the current view's scale.
        /// </summary>
        internal static CadSnapResult SnapAtResult(
            CadCommandSession session,
            CadSnapModes modes,
            GeoPoint2 at,
            GeoPoint2? from,
            PickIndex space = null
        )
        {
            if (modes == CadSnapModes.None)
            {
                return null;
            }

            PickIndex whole = space ?? session.Document.GetPickIndex(session.Document.WorkingSpace);
            double aperture = Aperture(session);
            var snap = new ObjectSnap(session.Tolerance)
            {
                IsOn = true,
                Override = modes,
                SnapOnHit = true,
                Ucs = session.Ucs,
                HiddenLayers = space == null ? CadViewportSnap.FrozenIn(session.Document.ActiveViewport) : null,
                EntityOf = session.Document.FindEntity,
                IgnoreHatchObjects = IgnoreHatchObjects(session),
                IgnoreExtensionLines = (OsnapOptions(session) & 4) != 0,
            };
            CadSnapResult found = snap.SnapToObjects(whole, at, aperture, from, null);
            return found != null && found.Kind != CadSnapKind.None ? found : null;
        }

        /// <summary>
        /// The nearest snap point of <paramref name="modes"/> from any object whose visible geometry enters the APERTURE box
        /// around <paramref name="at"/> at the current view's scale, however far from <paramref name="at"/> the snap point
        /// lies (AutoCAD 2021's <c>(osnap)</c> and CAL's <c>int</c>).
        /// </summary>
        internal static GeoPoint2? SnapAt(
            CadCommandSession session,
            CadSnapModes modes,
            GeoPoint2 at,
            GeoPoint2? from,
            PickIndex space = null
        )
        {
            CadSnapResult found = SnapAtResult(session, modes, at, from, space);
            return found != null ? found.Point : (GeoPoint2?)null;
        }

        /// <summary>As <see cref="SnapAt"/>, preserving the 3D world Z of the snapped entity (or ELEVATION when OSNAPZ=1).</summary>
        internal static GeoPoint3? SnapAt3(
            CadCommandSession session,
            CadSnapModes modes,
            GeoPoint2 at,
            GeoPoint2? from,
            PickIndex space = null
        )
        {
            CadSnapResult found = SnapAtResult(session, modes, at, from, space);

            if (found == null)
            {
                return null;
            }

            return ResolveSnap3(session, found, null, space);
        }

        private static GeoPoint3 ResolveSnap3(
            CadCommandSession session,
            CadSnapResult found,
            string fallbackHandle,
            PickIndex space
        )
        {
            double z = 0.0;
            CadSystemVariable osnapzVar = session.Registry.FindVariable("OSNAPZ");
            double[] osnapzVals = osnapzVar?.GetNumbers(session);
            bool replaceZ = osnapzVals != null && osnapzVals.Length > 0 && osnapzVals[0] != 0.0;

            if (replaceZ)
            {
                z = session.Document.Database.Elevation;
            }
            else if (found.ExplicitZ.HasValue)
            {
                z = found.ExplicitZ.Value;
            }
            else
            {
                string entityHandle = !string.IsNullOrEmpty(found.Handle) ? found.Handle : fallbackHandle;

                if (!string.IsNullOrEmpty(entityHandle))
                {
                    DxfEntity entity = session.Document.FindEntity(entityHandle);
                    DisplayList2 list = (space ?? session.Document.GetPickIndex(session.Document.WorkingSpace)).List;
                    bool preferOrigin = found.Kind == CadSnapKind.Insertion;

                    if (
                        entity != null
                        && CadCommands.TryEntityZAt(entity, found.Point, out double entityZ, list, preferOrigin)
                    )
                    {
                        z = entityZ;
                    }
                }
            }

            return new GeoPoint3(found.Point.X, found.Point.Y, z);
        }

        /// <summary>
        /// The point a kind of snap gives on an object near a pick, as <see cref="Snap(CadCommandSession, string, string, GeoPoint2)"/>
        /// does, with the point <c>per</c> and <c>tan</c> run from given: a typed point after an object snap override takes the
        /// object under it so.
        /// </summary>
        /// <param name="session">The session, whose drawing is used.</param>
        /// <param name="kind">The snap.</param>
        /// <param name="handle">The object.</param>
        /// <param name="pick">Where it was picked.</param>
        /// <param name="from">The point perpendicular and tangent are from; null for the others.</param>
        /// <param name="space">The index of the space the object is in; null for the working space's.</param>
        /// <returns>The point, or null.</returns>
        internal static GeoPoint2? Snap(
            CadCommandSession session,
            CadSnapKind kind,
            string handle,
            GeoPoint2 pick,
            GeoPoint2? from,
            PickIndex space = null
        )
        {
            CadSnapResult found = SnapOnObject(session, kind, handle, pick, from, space, out _);
            return found != null ? found.Point : (GeoPoint2?)null;
        }

        private static CadSnapResult SnapOnObject(
            CadCommandSession session,
            CadSnapKind kind,
            string handle,
            GeoPoint2 pick,
            GeoPoint2? from,
            PickIndex space,
            out PickIndex whole
        )
        {
            whole = space ?? session.Document.GetPickIndex(session.Document.WorkingSpace);

            if (kind == CadSnapKind.Intersection)
            {
                // Two objects meet at an intersection: any crossing of objects entering the APERTURE box around the pick,
                // however far from the pick the crossing lies (measured in AutoCAD 2021 CAL int).
                return SnapAtResult(session, CadSnapModes.Intersection, pick, from, space);
            }

            // The object alone, however far from the pick its points lie.
            PickIndex index = Only(whole, new[] { handle }, pick, out double aperture);

            if (index == null)
            {
                return null;
            }

            var snap = new ObjectSnap(session.Tolerance)
            {
                IsOn = true,
                Override = ModeOf(kind),
                Ucs = session.Ucs,
                HiddenLayers = space == null ? CadViewportSnap.FrozenIn(session.Document.ActiveViewport) : null,
                EntityOf = session.Document.FindEntity,
                IgnoreHatchObjects = IgnoreHatchObjects(session),
                IgnoreExtensionLines = (OsnapOptions(session) & 4) != 0,
            };
            CadSnapResult found = snap.Snap(index, pick, aperture, from);
            return found != null && found.Kind == kind ? found : null;
        }

        /// <summary>
        /// The point where two objects meet, or would meet run on, as a typed INT or APP takes it with the second object given
        /// after " and": the crossing of the two nearest the pick where they cross at more than one (a line over a circle
        /// 180 to 220 gives the point nearest the pick). Null where they do not meet.
        /// </summary>
        /// <param name="session">The session, whose drawing is used.</param>
        /// <param name="kind">Intersection, or ApparentIntersection for the run-on crossing.</param>
        /// <param name="first">The first object.</param>
        /// <param name="second">The second object.</param>
        /// <param name="pick">The point the crossing nearest to is taken.</param>
        /// <param name="space">The index of the space the objects are in; null for the working space's.</param>
        /// <returns>The point, or null.</returns>
        internal static GeoPoint2? Between(
            CadCommandSession session,
            CadSnapKind kind,
            string first,
            string second,
            GeoPoint2 pick,
            PickIndex space = null
        )
        {
            CadDocument document = session.Document;
            PickIndex index = Only(
                space ?? document.GetPickIndex(document.WorkingSpace),
                new[] { first, second },
                pick,
                out double aperture
            );

            if (index == null)
            {
                return null;
            }

            var snap = new ObjectSnap(session.Tolerance)
            {
                IsOn = true,
                Override = ModeOf(kind),
                Ucs = session.Ucs,
                HiddenLayers = space == null ? CadViewportSnap.FrozenIn(session.Document.ActiveViewport) : null,
                EntityOf = session.Document.FindEntity,
                IgnoreHatchObjects = IgnoreHatchObjects(session),
                IgnoreExtensionLines = (OsnapOptions(session) & 4) != 0,
                ExtendedIntersections = kind == CadSnapKind.Intersection,
            };
            // Extended/apparent intersections between two picked objects can lie far outside their bounding boxes.
            double searchAperture = Math.Max(aperture, 1E9);
            CadSnapResult found = snap.Snap(index, pick, searchAperture, null);

            // A crossing of two objects that do meet is an intersection whichever of the two snaps was asked for.
            bool meets =
                found != null
                && (
                    found.Kind == kind
                    || (kind == CadSnapKind.ApparentIntersection && found.Kind == CadSnapKind.Intersection)
                );
            return meets ? found.Point : (GeoPoint2?)null;
        }

        /// <summary>
        /// An index of the items of the objects alone, and an aperture wide enough to reach every point of them from the pick;
        /// null where the objects have no items.
        /// </summary>
        private static PickIndex Only(PickIndex whole, string[] handles, GeoPoint2 pick, out double aperture)
        {
            var list = new DisplayList2();
            bool any = false;

            foreach (DisplayItem2 item in whole.List.Items)
            {
                if (Array.IndexOf(handles, item.Handle) >= 0)
                {
                    list.Add(item);
                }
            }

            double extraReach = 0.0;

            foreach (string handle in handles)
            {
                foreach (GeoPoint2 point in whole.List.InsertionPointsOf(handle))
                {
                    list.AddInsertionPoint(handle, point.X, point.Y);
                    extraReach = Math.Max(extraReach, (point - pick).Length);
                    any = true;
                }
            }

            aperture = 0.0;

            if (list.Count == 0 && !any)
            {
                return null;
            }

            DisplayBox bounds = list.Bounds;
            double reach = bounds.IsEmpty
                ? Math.Max(1.0, extraReach)
                : Math.Max(
                    extraReach,
                    Math.Max(bounds.Width, bounds.Height)
                        + Math.Max(Math.Abs(pick.X - bounds.MinX), Math.Abs(pick.Y - bounds.MinY))
                        + Math.Max(Math.Abs(pick.X - bounds.MaxX), Math.Abs(pick.Y - bounds.MaxY))
                );
            aperture = reach + 1.0;
            return new PickIndex(list);
        }

        /// <summary>
        /// The radius of a circle or an arc, for CAL's <c>rad</c>, or of the segment of a polyline nearest the pick where that is
        /// an arc (a half circle from (100, 0) to (100, 100) gives 50); null for any other object, which AutoCAD answers "Improper type
        /// of object picked.", and for a straight segment, "Polyline arc segment must be picked."; the words are given in
        /// <paramref name="refusal"/>.
        /// </summary>
        internal static double? Radius(CadCommandSession session, string handle, GeoPoint2 pick, out string refusal)
        {
            refusal = ImproperType;
            DxfEntity entity = session.Document.FindEntity(handle);

            if (entity is DxfCircle circle)
            {
                return circle.Radius;
            }

            if (entity is DxfArc arc)
            {
                return arc.Radius;
            }

            GeoPolylineArc2 chain;

            try
            {
                chain =
                    entity is DxfPolyline light ? light.ToGeoPolylineArc2(session.Tolerance)
                    : entity is DxfPolyline2d heavy ? heavy.ToGeoPolylineArc2(session.Tolerance)
                    : null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            if (chain == null)
            {
                return null;
            }

            // The segment nearest the pick, the first where two lie as near.
            GeoEdge2? nearest = null;
            double least = double.MaxValue;

            foreach (GeoEdge2 edge in chain.GetEdges())
            {
                double gap = edge.DistanceTo(pick, session.Tolerance);

                if (gap < least)
                {
                    least = gap;
                    nearest = edge;
                }
            }

            if (nearest.HasValue && nearest.Value.IsArc)
            {
                return nearest.Value.ToArc().Radius;
            }

            refusal = StraightSegment;
            return null;
        }

        /// <summary>
        /// The unit normal vector of a circle, arc, or 2D polyline in the session's current UCS, for CAL's 0-argument
        /// <c>nor</c> / <c>nor()</c>; null for any other entity, which AutoCAD refuses with "Improper type of object picked.".
        /// </summary>
        internal static GeoVector3? Normal(CadCommandSession session, string handle)
        {
            DxfEntity entity = session.Document.FindEntity(handle);
            GeoVector3 world;

            if (entity is DxfCircle circle)
            {
                world = circle.Normal;
            }
            else if (entity is DxfArc arc)
            {
                world = arc.Normal;
            }
            else if (entity is DxfPolyline light)
            {
                world = light.Normal;
            }
            else if (entity is DxfPolyline2d heavy)
            {
                world = heavy.Normal;
            }
            else
            {
                return null;
            }

            double len = world.Length;
            GeoVector3 unit =
                len > 1E-12
                    ? new GeoVector3(world.X / len, world.Y / len, world.Z / len)
                    : new GeoVector3(0.0, 0.0, 1.0);

            if (session.Ucs.IsWorld)
            {
                return unit;
            }

            CadUcs ucs = session.Ucs;
            double ux = unit.DotProduct(ucs.XAxis);
            double uy = unit.DotProduct(ucs.YAxis);
            double uz = unit.DotProduct(ucs.ZAxis);
            return new GeoVector3(
                Math.Abs(ux) < 1E-14 ? 0.0 : ux,
                Math.Abs(uy) < 1E-14 ? 0.0 : uy,
                Math.Abs(uz) < 1E-14 ? 0.0 : uz
            );
        }

        /// <summary>
        /// Finds the nearest object under <paramref name="pick"/> that supports deferred <paramref name="kind"/>
        /// (Perpendicular or Tangent), returning its handle and closest point on the object.
        /// </summary>
        internal static bool FindDeferredTarget(
            CadCommandSession session,
            CadSnapKind kind,
            IReadOnlyList<string> handles,
            GeoPoint2 pick,
            out string bestHandle,
            out GeoPoint2 bestPoint
        )
        {
            bestHandle = null;
            bestPoint = default;
            double nearest = double.MaxValue;
            PickIndex whole = session.Document.GetPickIndex(session.Document.WorkingSpace);
            bool ignoreHatch = IgnoreHatchObjects(session);

            foreach (string handle in handles)
            {
                foreach (DisplayItem2 item in whole.List.Items)
                {
                    if (
                        !string.Equals(item.Handle, handle, StringComparison.Ordinal)
                        || item.IsClipFrame
                        || item.IsIsoline
                    )
                    {
                        continue;
                    }

                    bool tangentLine =
                        kind == CadSnapKind.Tangent
                        && session.Prompt?.DeferredTangentTakesLines == true
                        && (item is DisplayRay2 || (item is DisplayPolyline2 straight && !straight.IsSampled));

                    if (!tangentLine && !ItemSupportsDeferred(item, kind, ignoreHatch))
                    {
                        continue;
                    }

                    double d = item.DistanceTo(pick.X, pick.Y);

                    if (d < nearest)
                    {
                        nearest = d;
                        bestHandle = handle;
                        GeoPoint2? on = Snap(session, CadSnapKind.Nearest, handle, pick, null);
                        bestPoint = on ?? pick;
                    }
                }
            }

            return bestHandle != null;
        }

        private static bool ItemSupportsDeferred(DisplayItem2 item, CadSnapKind kind, bool ignoreHatch)
        {
            if (kind == CadSnapKind.Tangent)
            {
                return item is DisplayArc2
                    || (
                        item is DisplayPolyline2 poly
                        && (poly.SnapMeta?.Ellipse != null || poly.SnapMeta?.Spline != null)
                    );
            }

            if (kind == CadSnapKind.Perpendicular)
            {
                if (item is DisplayFill2 fill)
                {
                    return !fill.IsHatchFill;
                }

                if (item is DisplaySegments2)
                {
                    return !ignoreHatch;
                }

                return item is DisplayPolyline2 || item is DisplayArc2 || item is DisplayRay2;
            }

            return false;
        }

        /// <summary>
        /// Solves a two-object deferred Perpendicular/Tangent pair (e.g. LINE _TAN -> _TAN, _TAN -> _PER, _PER -> _TAN,
        /// _PER -> _PER on a circle/arc) and picks the solution closest to the two pick points.
        /// </summary>
        internal static bool ResolveDeferredPair(
            CadCommandSession session,
            CadDeferredSnap first,
            CadSnapKind secondKind,
            IReadOnlyList<string> secondHandles,
            GeoPoint2 secondPick,
            out GeoPoint2 resolvedStart,
            out GeoPoint2 resolvedEnd,
            out string bestHandle
        )
        {
            GeoPoint2 foundStart = default;
            GeoPoint2 foundEnd = default;
            string foundHandle = null;
            double bestScore = double.MaxValue;
            PickIndex whole = session.Document.GetPickIndex(session.Document.WorkingSpace);
            var firstItems = new List<DisplayItem2>();

            foreach (DisplayItem2 item in whole.List.Items)
            {
                if (
                    string.Equals(item.Handle, first.Handle, StringComparison.Ordinal)
                    && !item.IsClipFrame
                    && !item.IsIsoline
                )
                {
                    firstItems.Add(item);
                }
            }

            void ConsiderPair(GeoPoint2 p1, GeoPoint2 p2, string handle)
            {
                double score = (p1 - first.Pick).Length + (p2 - secondPick).Length;

                if (score < bestScore)
                {
                    bestScore = score;
                    foundStart = p1;
                    foundEnd = p2;
                    foundHandle = handle;
                }
            }

            foreach (string handle2 in secondHandles)
            {
                foreach (DisplayItem2 item2 in whole.List.Items)
                {
                    if (
                        !string.Equals(item2.Handle, handle2, StringComparison.Ordinal)
                        || item2.IsClipFrame
                        || item2.IsIsoline
                    )
                    {
                        continue;
                    }

                    foreach (DisplayItem2 item1 in firstItems)
                    {
                        SolveItemPair(item1, first.Kind, item2, secondKind, session.Tolerance, (p1, p2) =>
                            ConsiderPair(p1, p2, handle2)
                        );
                    }
                }
            }

            resolvedStart = foundStart;
            resolvedEnd = foundEnd;
            bestHandle = foundHandle;
            return foundHandle != null;
        }

        private static void SolveItemPair(
            DisplayItem2 item1,
            CadSnapKind kind1,
            DisplayItem2 item2,
            CadSnapKind kind2,
            GeometryHelper.Tolerance tolerance,
            Action<GeoPoint2, GeoPoint2> emit
        )
        {
            // TAN + TAN between two arcs/circles.
            if (
                kind1 == CadSnapKind.Tangent
                && kind2 == CadSnapKind.Tangent
                && item1 is DisplayArc2 a1
                && item2 is DisplayArc2 a2
            )
            {
                var c1 = new GeoPoint2(a1.Cx, a1.Cy);
                var c2 = new GeoPoint2(a2.Cx, a2.Cy);
                double dx = c2.X - c1.X;
                double dy = c2.Y - c1.Y;
                double d = Math.Sqrt(dx * dx + dy * dy);

                if (d <= tolerance.EqualPoint)
                {
                    return;
                }

                double baseAngle = Math.Atan2(dy, dx);

                // External common tangents: cos(alpha) = (r1 - r2) / d.
                double extCos = (a1.Radius - a2.Radius) / d;

                if (Math.Abs(extCos) <= 1.0 - 1E-12)
                {
                    double alpha = Math.Acos(extCos);

                    foreach (double theta in new[] { baseAngle + alpha, baseAngle - alpha })
                    {
                        a1.PointAt(theta, out double x1, out double y1);
                        a2.PointAt(theta, out double x2, out double y2);

                        if (ArcCovers(a1, theta) && ArcCovers(a2, theta))
                        {
                            emit(new GeoPoint2(x1, y1), new GeoPoint2(x2, y2));
                        }
                    }
                }

                // Internal common tangents: cos(alpha) = (r1 + r2) / d.
                double intCos = (a1.Radius + a2.Radius) / d;

                if (Math.Abs(intCos) <= 1.0 - 1E-12)
                {
                    double alpha = Math.Acos(intCos);

                    foreach (double theta in new[] { baseAngle + alpha, baseAngle - alpha })
                    {
                        double opp = theta + Math.PI;
                        a1.PointAt(theta, out double x1, out double y1);
                        a2.PointAt(opp, out double x2, out double y2);

                        if (ArcCovers(a1, theta) && ArcCovers(a2, opp))
                        {
                            emit(new GeoPoint2(x1, y1), new GeoPoint2(x2, y2));
                        }
                    }
                }

                return;
            }

            // TAN (arc/circle) + PER (line/ray/polyline segment), or symmetric PER + TAN.
            if (kind1 == CadSnapKind.Tangent && kind2 == CadSnapKind.Perpendicular && item1 is DisplayArc2 tanArc)
            {
                EachLineOf(item2, (origin, unitDir) =>
                {
                    double dirAngle = Math.Atan2(unitDir.Y, unitDir.X);

                    foreach (double theta in new[] { dirAngle, dirAngle + Math.PI })
                    {
                        if (!ArcCovers(tanArc, theta))
                        {
                            continue;
                        }

                        tanArc.PointAt(theta, out double tx, out double ty);
                        var p1 = new GeoPoint2(tx, ty);
                        double proj = (p1.X - origin.X) * unitDir.X + (p1.Y - origin.Y) * unitDir.Y;
                        var p2 = new GeoPoint2(origin.X + proj * unitDir.X, origin.Y + proj * unitDir.Y);
                        emit(p1, p2);
                    }
                });
                return;
            }

            if (kind1 == CadSnapKind.Perpendicular && kind2 == CadSnapKind.Tangent && item2 is DisplayArc2 tanArc2)
            {
                EachLineOf(item1, (origin, unitDir) =>
                {
                    double dirAngle = Math.Atan2(unitDir.Y, unitDir.X);

                    foreach (double theta in new[] { dirAngle, dirAngle + Math.PI })
                    {
                        if (!ArcCovers(tanArc2, theta))
                        {
                            continue;
                        }

                        tanArc2.PointAt(theta, out double tx, out double ty);
                        var p2 = new GeoPoint2(tx, ty);
                        double proj = (p2.X - origin.X) * unitDir.X + (p2.Y - origin.Y) * unitDir.Y;
                        var p1 = new GeoPoint2(origin.X + proj * unitDir.X, origin.Y + proj * unitDir.Y);
                        emit(p1, p2);
                    }
                });
                return;
            }

            // PER (arc/circle) + PER (line): through the centre, square to the line, as AutoCAD 2021 draws LINE from _per on a
            // circle to _per on a line; either way round.
            if (kind1 == CadSnapKind.Perpendicular && kind2 == CadSnapKind.Perpendicular)
            {
                if (item1 is DisplayArc2 first && !(item2 is DisplayArc2))
                {
                    AcrossToLine(first, item2, emit);
                    return;
                }

                if (item2 is DisplayArc2 second && !(item1 is DisplayArc2))
                {
                    AcrossToLine(second, item1, (onArc, onLine) => emit(onLine, onArc));
                    return;
                }
            }

            // PER (arc/circle) + PER (arc/circle): line joining centers.
            if (
                kind1 == CadSnapKind.Perpendicular
                && kind2 == CadSnapKind.Perpendicular
                && item1 is DisplayArc2 pArc1
                && item2 is DisplayArc2 pArc2
            )
            {
                double dx = pArc2.Cx - pArc1.Cx;
                double dy = pArc2.Cy - pArc1.Cy;

                if (Math.Sqrt(dx * dx + dy * dy) <= tolerance.EqualPoint)
                {
                    return;
                }

                double angle = Math.Atan2(dy, dx);

                foreach (double a in new[] { angle, angle + Math.PI })
                {
                    if (!ArcCovers(pArc1, a))
                    {
                        continue;
                    }

                    pArc1.PointAt(a, out double x1, out double y1);

                    foreach (double b in new[] { angle, angle + Math.PI })
                    {
                        if (!ArcCovers(pArc2, b))
                        {
                            continue;
                        }

                        pArc2.PointAt(b, out double x2, out double y2);
                        emit(new GeoPoint2(x1, y1), new GeoPoint2(x2, y2));
                    }
                }
            }
        }

        // The segments from a point of an arc to the foot on a line, square to both: along the line's normal through the centre.
        private static void AcrossToLine(DisplayArc2 arc, DisplayItem2 line, Action<GeoPoint2, GeoPoint2> emit)
        {
            EachLineOf(line, (origin, unitDir) =>
            {
                double normal = Math.Atan2(unitDir.Y, unitDir.X) + Math.PI / 2.0;

                foreach (double theta in new[] { normal, normal + Math.PI })
                {
                    if (!ArcCovers(arc, theta))
                    {
                        continue;
                    }

                    arc.PointAt(theta, out double x, out double y);
                    double along = (x - origin.X) * unitDir.X + (y - origin.Y) * unitDir.Y;
                    emit(
                        new GeoPoint2(x, y),
                        new GeoPoint2(origin.X + along * unitDir.X, origin.Y + along * unitDir.Y)
                    );
                }
            });
        }

        private static bool ArcCovers(DisplayArc2 arc, double angle)
        {
            if (arc.IsCircle)
            {
                return true;
            }

            double from = arc.Sweep >= 0.0 ? arc.Start : arc.Start + arc.Sweep;
            double len = Math.Abs(arc.Sweep);
            double twoPi = 2.0 * Math.PI;
            double delta = angle - from;
            delta -= Math.Floor(delta / twoPi) * twoPi;
            return delta <= len + 1E-7 || delta >= twoPi - 1E-7;
        }

        private static void EachLineOf(DisplayItem2 item, Action<GeoPoint2, GeoVector2> visit)
        {
            if (item is DisplayRay2 ray)
            {
                visit(new GeoPoint2(ray.X, ray.Y), new GeoVector2(ray.Dx, ray.Dy));
                return;
            }

            if (item is DisplayPolyline2 poly && !poly.IsSampled && poly.Count >= 2)
            {
                IReadOnlyList<double> xy = poly.Xy;
                int count = poly.Count;
                int segs = poly.Closed && count > 2 ? count : count - 1;

                for (int i = 0; i < segs; i++)
                {
                    int j = (i + 1) % count;
                    double dx = xy[2 * j] - xy[2 * i];
                    double dy = xy[2 * j + 1] - xy[2 * i + 1];
                    double len = Math.Sqrt(dx * dx + dy * dy);

                    if (len > 1E-12)
                    {
                        visit(new GeoPoint2(xy[2 * i], xy[2 * i + 1]), new GeoVector2(dx / len, dy / len));
                    }
                }
            }
        }
    }

    /// <summary>Deferred Perpendicular or Tangent constraint captured at the first point of a command like LINE.</summary>
    internal sealed class CadDeferredSnap
    {
        public CadDeferredSnap(CadSnapKind kind, string handle, GeoPoint2 pick)
        {
            Kind = kind;
            Handle = handle;
            Pick = pick;
        }

        public CadSnapKind Kind { get; }

        public string Handle { get; }

        public GeoPoint2 Pick { get; }
    }
}
