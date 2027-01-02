using System;
using System.Collections.Generic;
using System.Linq;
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
        internal static readonly string ImproperType = CadTexts.Get("cmd.calc-snap.improper-type-of-object-picked");

        /// <summary>What AutoCAD says of a straight segment of a polyline where the radius of an arc segment is asked.</summary>
        internal static readonly string StraightSegment = CadTexts.Get(
            "cmd.calc-snap.polyline-arc-segment-must-be-picked"
        );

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
                OverrulesOf = session.Document,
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
                OverrulesOf = session.Document,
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
        ) => Meeting(session, kind, first, second, pick, space, 1E9);

        /// <summary>
        /// Where one object meets itself within <paramref name="reach"/> of the pick, crossing itself or at a vertex between two
        /// of its sides; null where it does not. Only the sides at the pick are crossed: a polyline of 100000 sides is not
        /// crossed side with side.
        /// </summary>
        internal static GeoPoint2? Itself(
            CadCommandSession session,
            CadSnapKind kind,
            string handle,
            GeoPoint2 pick,
            double reach,
            PickIndex space = null
        )
        {
            GeoPoint2? own = Meeting(session, kind, handle, handle, pick, space, reach);
            return own.HasValue && (own.Value - pick).Length <= reach ? own : null;
        }

        private static GeoPoint2? Meeting(
            CadCommandSession session,
            CadSnapKind kind,
            string first,
            string second,
            GeoPoint2 pick,
            PickIndex space,
            double reach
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
                OverrulesOf = session.Document,
                IgnoreHatchObjects = IgnoreHatchObjects(session),
                IgnoreExtensionLines = (OsnapOptions(session) & 4) != 0,
                ExtendedIntersections = kind == CadSnapKind.Intersection,
            };
            // Extended/apparent intersections between two picked objects can lie far outside their bounding boxes.
            double searchAperture = first == second ? reach : Math.Max(aperture, reach);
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
        /// What TAN or PER takes where it defers (LINE's first point, CIRCLE 2P and 3P, and the point after a deferred one):
        /// the nearest object under the pick, on the sheet or in model space a viewport of the layout shows. A line, an arc or a
        /// circle is held (<see cref="CadSnapResult.DeferredSnap"/>), or, after <paramref name="first"/>, solved with it
        /// (<see cref="CadSnapResult.DeferredStart"/>). An ellipse or a spline is never deferred, as AutoCAD 2021 defers none:
        /// its point is measured from the last point at once (<see cref="CadSnapResult.FromLastPoint"/>), from (200, 200) the
        /// tangent of an ellipse 20 by 10 about (60, 0) picked at its top being (41.456, 3.745). Null where nothing is found.
        /// </summary>
        /// <param name="session">The session.</param>
        /// <param name="kind">Perpendicular or Tangent.</param>
        /// <param name="first">The deferred object of the preceding point; null for none.</param>
        /// <param name="handles">The objects of the space worked in under the pick.</param>
        /// <param name="pick">The point typed or clicked.</param>
        /// <param name="aperture">How near an object a viewport shows must lie, on the sheet.</param>
        internal static CadSnapResult DeferredAt(
            CadCommandSession session,
            CadSnapKind kind,
            CadDeferredSnap first,
            IReadOnlyList<string> handles,
            GeoPoint2 pick,
            double aperture
        )
        {
            List<DeferredObject> under = ObjectsUnder(session, handles, pick, aperture);
            bool ignoreHatch = IgnoreHatchObjects(session);

            // A stable sort: of two as near, the one picked first.
            foreach (DeferredObject found in under.OrderBy(o => o.Distance))
            {
                if (IsCurve(found.Item))
                {
                    GeoPoint2? on = SnapDeferred(session, kind, found.Handle, found.Viewport, pick, session.CurveFrom);

                    if (on.HasValue)
                    {
                        return new CadSnapResult(kind, on.Value, found.Handle)
                        {
                            ViewportHandle = found.Viewport?.Handle,
                            FromLastPoint = true,
                        };
                    }

                    continue;
                }

                if (first != null)
                {
                    break;
                }

                bool tangentLine =
                    kind == CadSnapKind.Tangent
                    && session.Prompt?.DeferredTangentTakesLines == true
                    && (found.Item is DisplayRay2 || (found.Item is DisplayPolyline2 straight && !straight.IsSampled));

                if (tangentLine || ItemSupportsDeferred(found.Item, kind, ignoreHatch))
                {
                    GeoPoint2 on = SnapDeferred(session, CadSnapKind.Nearest, found.Handle, found.Viewport, pick, null)
                        ?? pick;
                    return new CadSnapResult(kind, on, found.Handle)
                    {
                        ViewportHandle = found.Viewport?.Handle,
                        DeferredSnap = new CadDeferredSnap(kind, found.Handle, pick, found.Viewport?.Handle),
                    };
                }
            }

            if (
                first != null
                && ResolveDeferredPair(
                    session,
                    first,
                    kind,
                    under.Select(o => (o.Handle, o.Viewport?.Handle)).Distinct().ToList(),
                    pick,
                    out GeoPoint2 start,
                    out GeoPoint2 end,
                    out (string Handle, string Viewport) paired
                )
            )
            {
                return new CadSnapResult(kind, end, paired.Handle)
                {
                    DeferredStart = start,
                    ViewportHandle = paired.Viewport,
                };
            }

            return null;
        }

        /// <summary>
        /// <see cref="Snap(CadCommandSession, CadSnapKind, string, GeoPoint2, GeoPoint2?, PickIndex)"/> of an object of the space
        /// worked in, or, through a viewport, of model space: the points given and got are the sheet's.
        /// </summary>
        internal static GeoPoint2? SnapDeferred(
            CadCommandSession session,
            CadSnapKind kind,
            string handle,
            string viewportHandle,
            GeoPoint2 pick,
            GeoPoint2? from
        ) =>
            SnapDeferred(
                session,
                kind,
                handle,
                viewportHandle == null ? null : session.Document.FindEntity(viewportHandle) as DxfViewport,
                pick,
                from
            );

        private static GeoPoint2? SnapDeferred(
            CadCommandSession session,
            CadSnapKind kind,
            string handle,
            DxfViewport viewport,
            GeoPoint2 pick,
            GeoPoint2? from
        )
        {
            if (viewport == null)
            {
                return Snap(session, kind, handle, pick, from);
            }

            GeoPoint2? seen = Snap(
                session,
                kind,
                handle,
                CadViewports.ToModel(viewport, pick),
                from.HasValue ? CadViewports.ToModel(viewport, from.Value) : (GeoPoint2?)null,
                session.Document.GetPickIndex(session.Document.ModelSpace)
            );
            return seen.HasValue ? CadViewports.ToPaper(viewport, seen.Value) : (GeoPoint2?)null;
        }

        // An object TAN or PER may take: its drawing item, in the space it lies in, and how far from the pick on the sheet.
        private sealed class DeferredObject
        {
            public DisplayItem2 Item;
            public string Handle;
            public DxfViewport Viewport;
            public double Distance;
        }

        // The items of the objects under the pick: those of the space worked in, then, on a layout, those the viewports show.
        private static List<DeferredObject> ObjectsUnder(
            CadCommandSession session,
            IReadOnlyList<string> handles,
            GeoPoint2 pick,
            double aperture
        )
        {
            var found = new List<DeferredObject>();
            PickIndex whole = session.Document.GetPickIndex(session.Document.WorkingSpace);

            foreach (string handle in handles)
            {
                foreach (DisplayItem2 item in ItemsOf(whole, handle))
                {
                    found.Add(
                        new DeferredObject
                        {
                            Item = item,
                            Handle = handle,
                            Distance = item.DistanceTo(pick.X, pick.Y),
                        }
                    );
                }
            }

            foreach (
                CadViewportSnap.Shown shown in CadViewportSnap.ShownAt(session.Document, pick, Math.Max(aperture, 1E-9))
            )
            {
                foreach (string handle in shown.Handles)
                {
                    foreach (DisplayItem2 item in ItemsOf(shown.Model, handle))
                    {
                        found.Add(
                            new DeferredObject
                            {
                                Item = item,
                                Handle = handle,
                                Viewport = shown.Viewport,
                                Distance = item.DistanceTo(shown.At.X, shown.At.Y) * shown.Scale,
                            }
                        );
                    }
                }
            }

            return found;
        }

        private static IEnumerable<DisplayItem2> ItemsOf(PickIndex space, string handle) =>
            space.List.Items.Where(item =>
                string.Equals(item.Handle, handle, StringComparison.Ordinal) && !item.IsClipFrame && !item.IsIsoline
            );

        private static bool IsCurve(DisplayItem2 item) =>
            item is DisplayPolyline2 poly && (poly.SnapMeta?.Ellipse != null || poly.SnapMeta?.Spline != null);

        // The circle, line or straight chain a viewport shows an object of model space as; other items are left out, as they
        // make no pair.
        private static DisplayItem2 OnSheet(DisplayItem2 item, DxfViewport viewport)
        {
            double scale = viewport.Height / viewport.ViewHeight;

            GeoPoint2 To(double x, double y) => CadViewports.ToPaper(viewport, new GeoPoint2(x, y));

            if (item is DisplayArc2 arc)
            {
                GeoPoint2 center = To(arc.Cx, arc.Cy);
                arc.PointAt(arc.Start, out double x, out double y);
                GeoPoint2 from = To(x, y);
                return new DisplayArc2(
                    center.X,
                    center.Y,
                    arc.Radius * scale,
                    Math.Atan2(from.Y - center.Y, from.X - center.X),
                    arc.Sweep,
                    arc.Style,
                    arc.Handle,
                    arc.Layer
                );
            }

            if (item is DisplayRay2 ray)
            {
                GeoPoint2 origin = To(ray.X, ray.Y);
                GeoPoint2 along = To(ray.X + ray.Dx, ray.Y + ray.Dy);
                return new DisplayRay2(
                    origin.X,
                    origin.Y,
                    along.X - origin.X,
                    along.Y - origin.Y,
                    ray.IsBothWays,
                    ray.Style,
                    ray.Handle,
                    ray.Layer
                );
            }

            if (item is DisplayPolyline2 poly && !poly.IsSampled)
            {
                IReadOnlyList<double> xy = poly.Xy;
                var moved = new double[2 * poly.Count];

                for (int i = 0; i < poly.Count; i++)
                {
                    GeoPoint2 at = To(xy[2 * i], xy[2 * i + 1]);
                    moved[2 * i] = at.X;
                    moved[2 * i + 1] = at.Y;
                }

                return new DisplayPolyline2(moved, poly.Closed, poly.Style, poly.Handle, poly.Layer);
            }

            return null;
        }

        private static bool ItemSupportsDeferred(DisplayItem2 item, CadSnapKind kind, bool ignoreHatch)
        {
            if (kind == CadSnapKind.Tangent)
            {
                return item is DisplayArc2;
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
        /// _PER -> _PER on a circle/arc) and picks the solution closest to the two pick points; an object seen through a
        /// viewport is solved where the viewport shows it.
        /// </summary>
        internal static bool ResolveDeferredPair(
            CadCommandSession session,
            CadDeferredSnap first,
            CadSnapKind secondKind,
            IReadOnlyList<(string Handle, string Viewport)> seconds,
            GeoPoint2 secondPick,
            out GeoPoint2 resolvedStart,
            out GeoPoint2 resolvedEnd,
            out (string Handle, string Viewport) best
        )
        {
            GeoPoint2 foundStart = default;
            GeoPoint2 foundEnd = default;
            (string Handle, string Viewport) found = default;
            double bestScore = double.MaxValue;

            List<DisplayItem2> Items(string handle, string viewportHandle)
            {
                DxfViewport viewport =
                    viewportHandle == null ? null : session.Document.FindEntity(viewportHandle) as DxfViewport;
                PickIndex space = session.Document.GetPickIndex(
                    viewport == null ? session.Document.WorkingSpace : session.Document.ModelSpace
                );
                IEnumerable<DisplayItem2> items = ItemsOf(space, handle);
                return viewport == null
                    ? items.ToList()
                    : items.Select(item => OnSheet(item, viewport)).Where(item => item != null).ToList();
            }

            List<DisplayItem2> firstItems = Items(first.Handle, first.ViewportHandle);

            void ConsiderPair(
                GeoPoint2 p1,
                GeoPoint2 p2,
                (string Handle, string Viewport) second,
                bool firstFollows,
                bool secondFollows
            )
            {
                double score =
                    (firstFollows ? 0.0 : (p1 - first.Pick).Length) + (secondFollows ? 0.0 : (p2 - secondPick).Length);

                if (score < bestScore)
                {
                    bestScore = score;
                    foundStart = p1;
                    foundEnd = p2;
                    found = second;
                }
            }

            foreach ((string handle2, string viewport2) in seconds)
            {
                foreach (DisplayItem2 item2 in Items(handle2, viewport2))
                {
                    foreach (DisplayItem2 item1 in firstItems)
                    {
                        // PER on a line beside an arc or a circle is the foot of the other end: where the line was picked chooses
                        // nothing, as AutoCAD 2021 chooses by the pick on the circle alone.
                        bool firstFollows =
                            first.Kind == CadSnapKind.Perpendicular && !(item1 is DisplayArc2) && item2 is DisplayArc2;
                        bool secondFollows =
                            secondKind == CadSnapKind.Perpendicular && !(item2 is DisplayArc2) && item1 is DisplayArc2;
                        SolveItemPair(item1, first.Kind, item2, secondKind, session.Tolerance, (p1, p2) =>
                            ConsiderPair(p1, p2, (handle2, viewport2), firstFollows, secondFollows)
                        );
                    }
                }
            }

            resolvedStart = foundStart;
            resolvedEnd = foundEnd;
            best = found;
            return found.Handle != null;
        }

        /// <summary>
        /// The point of a circle or an arc taken by TAN or PER deferred where a line of the direction <paramref name="way"/>
        /// leaves it: along it for TAN, square to it (through the centre) for PER. That is the start of a line whose end was
        /// typed as @dx,dy, as AutoCAD 2021 draws it: TAN on a circle of 10 about 0,0 and then @20,0 gives the line from
        /// (0,10) to (20,10). Of two such points the one nearest the pick, and of two as near the one counter-clockwise of
        /// it; null where the object has no arc that reaches either.
        /// </summary>
        internal static GeoPoint2? DeferredAlong(CadCommandSession session, CadDeferredSnap taken, GeoVector2 way)
        {
            DxfViewport viewport =
                taken.ViewportHandle == null ? null : session.Document.FindEntity(taken.ViewportHandle) as DxfViewport;
            PickIndex space = session.Document.GetPickIndex(
                viewport == null ? session.Document.WorkingSpace : session.Document.ModelSpace
            );
            IEnumerable<DisplayItem2> items = ItemsOf(space, taken.Handle);

            if (viewport != null)
            {
                items = items.Select(item => OnSheet(item, viewport)).Where(item => item != null);
            }

            double along = Math.Atan2(way.Y, way.X);
            double first = taken.Kind == CadSnapKind.Tangent ? along + Math.PI / 2.0 : along;
            GeoPoint2? best = null;
            double nearest = double.MaxValue;
            bool counterClockwise = false;

            foreach (DisplayArc2 arc in items.OfType<DisplayArc2>())
            {
                double pickedAt = Math.Atan2(taken.Pick.Y - arc.Cy, taken.Pick.X - arc.Cx);

                foreach (double theta in new[] { first, first + Math.PI })
                {
                    if (!ArcCovers(arc, theta))
                    {
                        continue;
                    }

                    arc.PointAt(theta, out double x, out double y);
                    var point = new GeoPoint2(x, y);
                    double distance = (point - taken.Pick).Length;
                    bool turnedLeft = Math.Sin(theta - pickedAt) > 0.0;

                    if (
                        distance < nearest - session.Tolerance.EqualPoint
                        || (distance <= nearest + session.Tolerance.EqualPoint && turnedLeft && !counterClockwise)
                    )
                    {
                        best = point;
                        nearest = distance;
                        counterClockwise = turnedLeft;
                    }
                }
            }

            return best;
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
        public CadDeferredSnap(CadSnapKind kind, string handle, GeoPoint2 pick, string viewportHandle = null)
        {
            Kind = kind;
            Handle = handle;
            Pick = pick;
            ViewportHandle = viewportHandle;
        }

        public CadSnapKind Kind { get; }

        public string Handle { get; }

        public GeoPoint2 Pick { get; }

        /// <summary>The viewport the object of model space was taken through; null for one of the space worked in.</summary>
        public string ViewportHandle { get; }
    }
}
