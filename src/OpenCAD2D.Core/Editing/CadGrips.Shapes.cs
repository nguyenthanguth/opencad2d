using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The grips of an ellipse, an xline, a ray, a 2D solid, a leader and a wipeout, and what dragging each does. A point has
    /// one grip, which moves it as a text's does; a multileader's are in <c>CadGrips.MLeader.cs</c>.
    /// </summary>
    public static partial class CadGrips
    {
        // How far from the base point of an xline or a ray the grip that turns it stands, along it: the line has no end to put it
        // at, so as AutoCAD's view-dependent grips it stands a fixed number of pixels off, where the view is known, and where it
        // is not (a caller with no view) 100 drawing units.
        internal const double DirectionGripPixels = 60.0;

        private const double DirectionGripDistance = 100.0;

        private static double DirectionReach(double unitsPerPixel) =>
            unitsPerPixel > 0.0 && !double.IsInfinity(unitsPerPixel)
                ? DirectionGripPixels * unitsPerPixel
                : DirectionGripDistance;

        private const double Turn = 2.0 * Math.PI;

        /// <summary>
        /// The grips of an ellipse, as AutoCAD 2021 gives them: its centre, then the ends of its two axes (the major's, the
        /// minor's, the major's opposite and the minor's opposite, as a circle's quadrants come), and for an elliptical arc its
        /// start and its end last. An ellipse (0, 0) to (200, 0), the other axis 50, has (100, 0), (200, 0), (100, 50), (0, 0)
        /// and (100, -50).
        /// </summary>
        private static void EllipseGrips(DxfEllipse ellipse, Action<CadGripKind, double, double> add)
        {
            if (ellipse.IsNull)
            {
                return;
            }

            GeoPoint3 c = ellipse.Center;
            GeoVector3 major = ellipse.MajorAxis;
            GeoVector3 minor = ellipse.MinorAxis;
            add(CadGripKind.Center, c.X, c.Y);
            add(CadGripKind.Quadrant, c.X + major.X, c.Y + major.Y);
            add(CadGripKind.Quadrant, c.X + minor.X, c.Y + minor.Y);
            add(CadGripKind.Quadrant, c.X - major.X, c.Y - major.Y);
            add(CadGripKind.Quadrant, c.X - minor.X, c.Y - minor.Y);

            if (!ellipse.Closed)
            {
                GeoPoint3 start = ellipse.GetPointAtParameter(ellipse.StartParam);
                GeoPoint3 end = ellipse.GetPointAtParameter(ellipse.EndParam);
                add(CadGripKind.End, start.X, start.Y);
                add(CadGripKind.End, end.X, end.Y);
            }
        }

        /// <summary>
        /// The grips of an xline: its base point, which moves it, then a grip along it each side of the base point, which turn it
        /// about the base point. A ray has its start and one grip along it. A line not in the plan has the base point alone.
        /// </summary>
        private static void InfiniteGrips(
            GeoPoint3 basePoint,
            GeoVector3 direction,
            bool bothWays,
            double reach,
            Action<CadGripKind, double, double> add
        )
        {
            add(CadGripKind.Center, basePoint.X, basePoint.Y);

            if (!InPlan(direction, out GeoVector2 along))
            {
                return;
            }

            add(CadGripKind.End, basePoint.X + along.X * reach, basePoint.Y + along.Y * reach);

            if (bothWays)
            {
                add(CadGripKind.End, basePoint.X - along.X * reach, basePoint.Y - along.Y * reach);
            }
        }

        /// <summary>The way of a direction in the plan, a unit vector; false where it has none or leaves the plan.</summary>
        private static bool InPlan(GeoVector3 direction, out GeoVector2 along)
        {
            double length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
            along = length > 0.0 ? new GeoVector2(direction.X / length, direction.Y / length) : default;
            return length > 0.0 && Math.Abs(direction.Z) <= 1E-9 * length;
        }

        /// <summary>
        /// The corners of a 2D solid its grips stand at: four, or three where it is a triangle (its fourth corner the third).
        /// </summary>
        private static int SolidCorners(DxfSolid solid) =>
            solid.GetPointAt(3).IsEqualTo(solid.GetPointAt(2), Tolerance.Default) ? 3 : 4;

        /// <summary>The corners of a leader, a vertex grip on each.</summary>
        private static void LeaderGrips(DxfLeader leader, Action<CadGripKind, double, double> add)
        {
            for (int i = 0; i < leader.NumVertices; i++)
            {
                GeoPoint3 vertex = leader.VertexAt(i);
                add(CadGripKind.Vertex, vertex.X, vertex.Y);
            }
        }

        /// <summary>
        /// The corners of the polygon a wipeout hides, in the world, the first not repeated at the end, and the same corners in
        /// the pixels of its frame (where its boundary is written).
        /// </summary>
        private static List<GeoPoint3> WipeoutCorners(DxfWipeout wipeout, out List<GeoPoint2> pixels)
        {
            pixels = new List<GeoPoint2>(wipeout.GetClipBoundary());
            GeoTransform3 toWorld = wipeout.PixelToModelTransform;
            var corners = new List<GeoPoint3>(pixels.Count);

            foreach (GeoPoint2 pixel in pixels)
            {
                corners.Add(toWorld.Transform(new GeoPoint3(pixel.X, pixel.Y, 0.0)));
            }

            // The boundary closes on its first corner, which is one grip, not two.
            if (corners.Count > 1 && corners[0].IsEqualTo(corners[corners.Count - 1], Tolerance.Default))
            {
                corners.RemoveAt(corners.Count - 1);
                pixels.RemoveAt(pixels.Count - 1);
            }

            return corners;
        }

        private static void WipeoutGrips(DxfWipeout wipeout, Action<CadGripKind, double, double> add)
        {
            foreach (GeoPoint3 corner in WipeoutCorners(wipeout, out _))
            {
                add(CadGripKind.Vertex, corner.X, corner.Y);
            }
        }

        /// <summary>
        /// Drags a grip of an ellipse, an xline, a ray, a solid, a leader, a multileader or a wipeout; null for any other
        /// entity, and for a grip that moves the whole entity (the centre of an ellipse, the base point of an xline or a ray, a
        /// point's own), which the caller moves.
        /// </summary>
        private static CadEditResult DragShape(
            CadDocument document,
            DxfEntity entity,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            switch (entity)
            {
                case DxfEllipse ellipse when gripIndex > 0:
                    return DragEllipse(document, ellipse, handle, gripIndex, to, property, was, went);
                case DxfXline _ when gripIndex > 0:
                case DxfRay _ when gripIndex > 0:
                    return DragDirection(document, entity, handle, gripIndex, to, property, was, went);
                case DxfSolid solid:
                    return DragSolid(document, solid, handle, gripIndex, to, property, was, went);
                case DxfLeader _:
                    return Reshape(document, handle, property, was, went, () =>
                    {
                        var l = (DxfLeader)document.FindEntity(handle);
                        return l.SetVertexAt(gripIndex, new GeoPoint3(to.X, to.Y, l.VertexAt(gripIndex).Z));
                    });
                case DxfWipeout wipeout:
                    return DragWipeout(document, wipeout, handle, gripIndex, to, property, was, went);
                case DxfMLeader mleader:
                    return DragMLeader(document, mleader, handle, gripIndex, to, property, was, went);
            }

            return null;
        }

        /// <summary>
        /// An axis grip of an ellipse dragged: that axis takes the distance of the point from the centre as its length and keeps
        /// its way, as a quadrant gives a circle its radius, the other axis as it was; one stretched past the other's length
        /// becomes the major axis. The grip at (200, 0) of the ellipse about (100, 0) with radii 100 and 50, dragged to (250, 0)
        /// or to (100, 150), makes the major radius 150 along x. An end of an elliptical arc goes to the angle of the point from
        /// the centre, the other end and the ellipse kept.
        /// </summary>
        private static CadEditResult DragEllipse(
            CadDocument document,
            DxfEllipse ellipse,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            if (
                !TryPlanEllipseDrag(
                    ellipse,
                    gripIndex,
                    to,
                    out GeoVector3 newMajor,
                    out double ratio,
                    out double startAngle,
                    out double endAngle,
                    out string refusal
                )
            )
            {
                return CadEditResult.Refuse(refusal);
            }

            GeoPoint3 c = ellipse.Center;
            GeoVector3 normal = ellipse.Normal;
            return Reshape(document, handle, property, was, went, () =>
            {
                ((DxfEllipse)document.FindEntity(handle)).Set(c, normal, newMajor, ratio, startAngle, endAngle);
                return true;
            });
        }

        private static bool TryPlanEllipseDrag(
            DxfEllipse ellipse,
            int gripIndex,
            GeoPoint2 to,
            out GeoVector3 newMajor,
            out double ratio,
            out double startAngle,
            out double endAngle,
            out string refusal
        )
        {
            newMajor = default;
            ratio = 0.0;
            startAngle = 0.0;
            endAngle = 0.0;
            refusal = null;

            GeoPoint3 c = ellipse.Center;
            GeoVector3 normal = ellipse.Normal;
            GeoVector3 major = ellipse.MajorAxis;
            double a = major.Length;
            double b = ellipse.MinorRadius;
            var d = new GeoVector3(to.X - c.X, to.Y - c.Y, 0.0);
            double r = d.Length;
            double least = Tolerance.Default.EqualPoint;

            if (!(r > least) || !Guard.IsFinite(r))
            {
                refusal = "An ellipse needs axes above nought.";
                return false;
            }

            if (gripIndex >= 5)
            {
                // The start (5) or the end (6) of an elliptical arc, at the angle of the point from the major axis.
                GeoVector3 majorDir = major.Divide(a);
                GeoVector3 minorDir = normal.CrossProduct(majorDir);
                double angle = Math.Atan2(d.DotProduct(minorDir), d.DotProduct(majorDir));
                double start = gripIndex == 5 ? Normalize(angle) : ellipse.StartAngle;
                double end = gripIndex == 6 ? Normalize(angle) : ellipse.EndAngle;

                if (Math.Abs(Normalize(end - start)) <= 1E-9 || Math.Abs(Normalize(end - start) - Turn) <= 1E-9)
                {
                    refusal = "The two ends of an elliptical arc cannot be at one angle.";
                    return false;
                }

                newMajor = major;
                ratio = ellipse.RadiusRatio;
                startAngle = start;
                endAngle = end;
                return true;
            }

            // The dragged axis keeps its way and takes the distance of the point from the centre as its length, as a quadrant
            // gives a circle its radius; the other axis is as it was.
            bool majorGrip = gripIndex == 1 || gripIndex == 3;
            GeoVector3 along = major.Divide(a);
            double alongRadius = majorGrip ? r : a;
            double acrossRadius = majorGrip ? b : r;

            if (acrossRadius <= least || alongRadius <= least)
            {
                refusal = "An ellipse needs axes above nought.";
                return false;
            }

            // The longer axis is the major one: where the minor one is stretched past it, the two change places, a quarter turn.
            bool swapped = acrossRadius > alongRadius;
            GeoVector3 majorWay = swapped ? normal.CrossProduct(along) : along;
            double longer = swapped ? acrossRadius : alongRadius;
            double shorter = swapped ? alongRadius : acrossRadius;
            ratio = shorter / longer;
            double startParam = ellipse.StartParam;
            double endParam = ellipse.EndParam;
            bool whole = ellipse.Closed;
            double shift = swapped ? -Math.PI / 2.0 : 0.0;
            newMajor = majorWay.Multiply(longer);

            if (
                !Guard.IsFinite(ratio)
                || !Guard.IsFinite(newMajor.X)
                || !Guard.IsFinite(newMajor.Y)
                || !Guard.IsFinite(newMajor.Z)
            )
            {
                refusal = "An ellipse needs finite axes.";
                return false;
            }

            // The ends of an arc keep their eccentric angles (turned with the axes where those change places).
            startAngle = whole ? 0.0 : AngleOfParameter(startParam + shift, ratio);
            endAngle = whole ? Turn : AngleOfParameter(endParam + shift, ratio);
            return true;
        }

        /// <summary>The angle from the major axis of the point of an ellipse at a parameter, from nought up to 2 pi.</summary>
        private static double AngleOfParameter(double parameter, double ratio) =>
            Normalize(Math.Atan2(ratio * Math.Sin(parameter), Math.Cos(parameter)));

        /// <summary>
        /// A grip along an xline or a ray dragged: the line turns about its base point to run through the point; the grip on the
        /// far side of the base point of an xline is the point's opposite.
        /// </summary>
        private static CadEditResult DragDirection(
            CadDocument document,
            DxfEntity entity,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            GeoPoint3 start = entity is DxfXline xline ? xline.BasePoint : ((DxfRay)entity).BasePoint;
            double sign = gripIndex == 2 ? -1.0 : 1.0;
            var way = new GeoVector3(sign * (to.X - start.X), sign * (to.Y - start.Y), 0.0);

            if (
                !Guard.IsFinite(way.X)
                || !Guard.IsFinite(way.Y)
                || !(way.Length > Tolerance.Default.EqualPoint)
                || !Guard.IsFinite(way.Length)
            )
            {
                return CadEditResult.Refuse("A direction needs a point apart from the base point.");
            }

            return Reshape(document, handle, property, was, went, () =>
            {
                switch (document.FindEntity(handle))
                {
                    case DxfXline x:
                        x.UnitDir = way;
                        return true;
                    case DxfRay y:
                        y.UnitDir = way;
                        return true;
                }

                return false;
            });
        }

        /// <summary>
        /// A corner of a 2D solid dragged to a point, its height kept; the third corner of a triangle takes the fourth with it.
        /// </summary>
        private static CadEditResult DragSolid(
            CadDocument document,
            DxfSolid solid,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            bool triangle = SolidCorners(solid) == 3;

            return Reshape(document, handle, property, was, went, () =>
            {
                var s = (DxfSolid)document.FindEntity(handle);
                var corner = new GeoPoint3(to.X, to.Y, s.GetPointAt((short)gripIndex).Z);
                s.SetPointAt((short)gripIndex, corner);

                if (triangle && gripIndex == 2)
                {
                    s.SetPointAt(3, corner);
                }

                return true;
            });
        }

        /// <summary>
        /// A corner of a wipeout's polygon dragged to a point: the polygon is written again with that corner moved, its frame
        /// kept. A wipeout whose boundary is a rectangle becomes a polygon of four corners.
        /// </summary>
        private static CadEditResult DragWipeout(
            CadDocument document,
            DxfWipeout wipeout,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            List<GeoPoint3> corners = WipeoutCorners(wipeout, out List<GeoPoint2> pixels);

            if (!wipeout.PixelToModelTransform.TryGetInverse(out GeoTransform3 toPixel, Tolerance.Default))
            {
                return CadEditResult.Refuse("The frame of the wipeout has no size.");
            }

            GeoPoint3 moved = toPixel.Transform(new GeoPoint3(to.X, to.Y, corners[gripIndex].Z));
            pixels[gripIndex] = new GeoPoint2(moved.X, moved.Y);

            // The boundary is written closed, its first corner again at the end.
            pixels.Add(pixels[0]);

            return Reshape(document, handle, property, was, went, () =>
            {
                ((DxfWipeout)document.FindEntity(handle)).SetClipBoundary(DxfClipBoundaryType.Poly, pixels);
                return true;
            });
        }
    }
}
