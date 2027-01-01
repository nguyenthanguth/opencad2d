using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The grips of the boundary of a hatch that follows no objects (not associative), as AutoCAD 2021's GetGripPoints gives
    /// them after the grip of the middle: for each loop a grip on each vertex followed by one in the middle of the segment
    /// that leaves it, or the four quadrants of a loop that is one circle.
    /// </summary>
    public static partial class CadGrips
    {
        /// <summary>One loop of a hatch as its grips see it, in the plan: the points and bulges of a chain of lines and arcs, or a circle.</summary>
        internal sealed class HatchBoundary
        {
            /// <summary>The index of the loop in the hatch.</summary>
            internal int Loop { get; set; }

            /// <summary>What the loop is, as the hatch has it.</summary>
            internal DxfHatchLoopTypes Type { get; set; }

            /// <summary>Whether the loop is a polyline; else it is edges.</summary>
            internal bool IsPolyline { get; set; }

            /// <summary>Whether the loop is one whole circle.</summary>
            internal bool IsCircle { get; set; }

            /// <summary>Whether the loop is one whole ellipse.</summary>
            internal bool IsEllipse { get; set; }

            /// <summary>Whether the loop is one closed spline.</summary>
            internal bool IsSpline { get; set; }

            /// <summary>Whether the hatch lies on the inverted plan (Normal.Z &lt; 0).</summary>
            internal bool Below { get; set; }

            internal GeoPoint2 Center { get; set; }

            internal double Radius { get; set; }

            internal GeoEllipse3 Ellipse { get; set; }

            internal GeoSpline3 Spline { get; set; }

            internal double Elevation { get; set; }

            /// <summary>The vertices of a chain, closed back to the first, in the hatch's own plane.</summary>
            internal List<GeoPoint2> Points { get; } = new List<GeoPoint2>();

            /// <summary>The bulge of the segment that leaves each vertex, above nought where it runs counter-clockwise.</summary>
            internal List<double> Bulges { get; } = new List<double>();

            /// <summary>How many grips the loop has.</summary>
            internal int GripCount =>
                IsCircle || IsEllipse ? 4
                : IsSpline ? Spline.ControlPoints.Count
                : 2 * Points.Count;
        }

        /// <summary>
        /// The loops of a hatch that have grips: none for an associative hatch or one out of the plan.
        /// </summary>
        private static List<HatchBoundary> HatchBoundaries(DxfHatch hatch)
        {
            var boundaries = new List<HatchBoundary>();

            if (hatch.Associative || !IsPlan(hatch.Normal))
            {
                return boundaries;
            }

            bool below = hatch.Normal.Z < 0.0;

            for (int i = 0; i < hatch.NumberOfLoops; i++)
            {
                try
                {
                    HatchBoundary boundary = ReadBoundary(hatch.GetLoopAt(i), i, below, forGrips: true);

                    if (boundary != null)
                    {
                        boundaries.Add(boundary);
                    }
                }
                catch (InvalidOperationException)
                {
                    // An edge that is no shape: the loop has no grips.
                }
            }

            return boundaries;
        }

        internal static HatchBoundary BoundaryOf(DxfHatchLoop loop, int index) =>
            ReadBoundary(loop, index, below: false, forGrips: false);

        private static HatchBoundary ReadBoundary(DxfHatchLoop loop, int index, bool below, bool forGrips)
        {
            var boundary = new HatchBoundary
            {
                Loop = index,
                Type = loop.LoopType,
                IsPolyline = loop.IsPolyline,
                Below = below,
            };
            var edges = new List<GeoEdge3>();

            if (loop.IsPolyline)
            {
                if (!(loop.Polyline is GeoPolygonArc3 polygon))
                {
                    return null;
                }

                for (int i = 0; i < polygon.EdgeCount; i++)
                {
                    edges.Add(polygon.GetEdgeAt(i));
                }
            }
            else if (loop.Curves.Count == 1 && loop.Curves[0] is GeoCircle3 circle)
            {
                if ((!forGrips && circle.Normal.Z <= 0.0) || !IsPlan(circle.Normal))
                {
                    return null;
                }

                boundary.IsCircle = true;
                boundary.Center = new GeoPoint2(circle.Center.X, circle.Center.Y);
                boundary.Radius = circle.Radius;
                boundary.Elevation = circle.Center.Z;
                return boundary;
            }
            else if (forGrips && loop.Curves.Count == 1 && loop.Curves[0] is GeoEllipse3 ellipse)
            {
                if (!IsPlan(ellipse.Normal))
                {
                    return null;
                }

                boundary.IsEllipse = true;
                boundary.Ellipse = ellipse;
                boundary.Center = new GeoPoint2(ellipse.Center.X, ellipse.Center.Y);
                boundary.Elevation = ellipse.Center.Z;
                return boundary;
            }
            else if (forGrips && loop.Curves.Count == 1 && loop.Curves[0] is GeoSpline3 spline)
            {
                if (spline.ControlPoints.Count < 2)
                {
                    return null;
                }

                boundary.IsSpline = true;
                boundary.Spline = spline;
                boundary.Elevation = spline.ControlPoints[0].Z;
                return boundary;
            }
            else
            {
                foreach (object curve in loop.Curves)
                {
                    switch (curve)
                    {
                        case GeoLine3 line:
                            edges.Add(new GeoEdge3(line.StartPoint, line.EndPoint));
                            break;
                        case GeoArc3 arc:
                            edges.Add(new GeoEdge3(arc));
                            break;
                        case GeoEdge3 edge:
                            edges.Add(edge);
                            break;
                        default:
                            return null;
                    }
                }
            }

            if (edges.Count < 2)
            {
                return null;
            }

            // The edges must run end to end and close, each arc counter-clockwise or clockwise seen from above.
            Tolerance tolerance = Tolerance.Default;

            for (int i = 0; i < edges.Count; i++)
            {
                GeoEdge3 edge = edges[i];

                if (!edge.EndPoint.IsEqualTo(edges[(i + 1) % edges.Count].StartPoint, tolerance))
                {
                    return null;
                }

                double bulge = 0.0;

                if (edge.Bulge != 0.0)
                {
                    if (!IsPlan(edge.Normal))
                    {
                        return null;
                    }

                    bulge = edge.Bulge * (edge.Normal.Z > 0.0 ? 1.0 : -1.0);
                }

                boundary.Points.Add(new GeoPoint2(edge.StartPoint.X, edge.StartPoint.Y));
                boundary.Bulges.Add(bulge);
            }

            boundary.Elevation = edges[0].StartPoint.Z;
            return boundary;
        }

        /// <summary>Finds which boundary loop and local grip index a hatch grip corresponds to; false for grip 0 or out of range.</summary>
        internal static bool TryHatchBoundaryGrip(DxfHatch hatch, int gripIndex, out HatchBoundary found, out int local)
        {
            found = null;
            local = -1;

            if (gripIndex < 1)
            {
                return false;
            }

            int first = 1;

            foreach (HatchBoundary boundary in HatchBoundaries(hatch))
            {
                int at = gripIndex - first;
                first += boundary.GripCount;

                if (at >= 0 && at < boundary.GripCount)
                {
                    found = boundary;
                    local = at;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether a polyline/edge hatch boundary can lose a vertex while keeping at least three vertices.</summary>
        internal static bool HatchBoundaryCanRemoveVertex(HatchBoundary boundary) =>
            boundary != null
            && !boundary.IsCircle
            && !boundary.IsEllipse
            && !boundary.IsSpline
            && boundary.Points.Count > 3;

        /// <summary>Adds the grips of a hatch's boundary in the order AutoCAD 2021 gives them; <paramref name="add"/> takes a kind, a point and a bar direction.</summary>
        private static void HatchBoundaryGrips(DxfHatch hatch, Action<CadGripKind, GeoPoint2, GeoVector2> add)
        {
            foreach (HatchBoundary boundary in HatchBoundaries(hatch))
            {
                bool below = boundary.Below;

                if (boundary.IsCircle)
                {
                    // East, west, north and south, as AutoCAD 2021 gives them.
                    GeoPoint2 c = Own(boundary.Center, below);
                    double r = boundary.Radius;
                    add(CadGripKind.Quadrant, new GeoPoint2(c.X + r, c.Y), default);
                    add(CadGripKind.Quadrant, new GeoPoint2(c.X - r, c.Y), default);
                    add(CadGripKind.Quadrant, new GeoPoint2(c.X, c.Y + r), default);
                    add(CadGripKind.Quadrant, new GeoPoint2(c.X, c.Y - r), default);
                    continue;
                }

                if (boundary.IsEllipse)
                {
                    GeoEllipse3 e = boundary.Ellipse;
                    GeoPoint2 c = Own(new GeoPoint2(e.Center.X, e.Center.Y), below);
                    GeoVector2 major = new GeoVector2(e.MajorAxis.X, e.MajorAxis.Y) * e.MajorRadius;
                    GeoVector2 minor = new GeoVector2(e.MinorAxis.X, e.MinorAxis.Y) * e.MinorRadius;

                    if (below)
                    {
                        major = new GeoVector2(-major.X, major.Y);
                        minor = new GeoVector2(-minor.X, minor.Y);
                    }

                    add(CadGripKind.Quadrant, c + major, default);
                    add(CadGripKind.Quadrant, c + minor, default);
                    add(CadGripKind.Quadrant, c - major, default);
                    add(CadGripKind.Quadrant, c - minor, default);
                    continue;
                }

                if (boundary.IsSpline)
                {
                    foreach (GeoPoint3 cp in boundary.Spline.ControlPoints)
                    {
                        add(CadGripKind.Vertex, Own(new GeoPoint2(cp.X, cp.Y), below), default);
                    }

                    continue;
                }

                int n = boundary.Points.Count;

                for (int i = 0; i < n; i++)
                {
                    GeoPoint2 from = boundary.Points[i];
                    GeoPoint2 to = boundary.Points[(i + 1) % n];
                    GeoVector2 chord = to - from;
                    double length = chord.Length;
                    var along = length > 0.0 ? new GeoVector2(chord.X / length, chord.Y / length) : default;
                    add(CadGripKind.Vertex, Own(from, below), default);
                    add(
                        CadGripKind.SegmentMiddle,
                        Own(SegmentMiddle(from, to, boundary.Bulges[i]), below),
                        below ? new GeoVector2(-along.X, along.Y) : along
                    );
                }
            }
        }

        /// <summary>
        /// Drags a grip of a hatch's boundary, as MoveGripPointsAt of AutoCAD 2021 does (probed in its console): a vertex moves
        /// alone, its bulges kept; the middle of a straight segment takes both its ends along; that of an arc segment bends the
        /// arc through the point; a quadrant of a circle makes its radius the distance to the point. The pattern is laid again
        /// in the new boundary, its origin kept. One undo step.
        /// </summary>
        private static CadEditResult DragHatchBoundary(
            CadDocument document,
            DxfHatch hatch,
            string handle,
            int gripIndex,
            CadGrip grip,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            int first = 1;
            DxfHatchLoop made = null;
            int loop = -1;

            foreach (HatchBoundary boundary in HatchBoundaries(hatch))
            {
                int local = gripIndex - first;
                first += boundary.GripCount;

                if (local < 0 || local >= boundary.GripCount)
                {
                    continue;
                }

                loop = boundary.Loop;
                bool below = boundary.Below;
                GeoPoint2 ownTo = Own(to, below);

                if (boundary.IsCircle)
                {
                    double radius = (ownTo - boundary.Center).Length;

                    if (!(radius > 0.0) || !Guard.IsFinite(radius))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.a-circle-needs-a-radius-above"));
                    }

                    made = new DxfHatchLoop(
                        boundary.Type,
                        new object[]
                        {
                            new GeoCircle3(
                                new GeoPoint3(boundary.Center.X, boundary.Center.Y, boundary.Elevation),
                                new GeoVector3(0.0, 0.0, 1.0),
                                radius
                            ),
                        }
                    );
                    break;
                }

                if (boundary.IsEllipse)
                {
                    GeoEllipse3 e = boundary.Ellipse;
                    double r = (ownTo - boundary.Center).Length;

                    if (!(r > Tolerance.Default.EqualPoint) || !Guard.IsFinite(r))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.an-ellipse-needs-axes-above-nought"));
                    }

                    bool majorGrip = local == 0 || local == 2;
                    double alongRadius = majorGrip ? r : e.MajorRadius;
                    double acrossRadius = majorGrip ? e.MinorRadius : r;
                    bool swapped = acrossRadius > alongRadius;
                    GeoVector3 axis = swapped ? e.MinorAxis : e.MajorAxis;
                    double majorR = swapped ? acrossRadius : alongRadius;
                    double minorR = swapped ? alongRadius : acrossRadius;
                    made = new DxfHatchLoop(
                        boundary.Type,
                        new object[] { new GeoEllipse3(e.Center, e.Normal, axis, majorR, minorR) }
                    );
                    break;
                }

                if (boundary.IsSpline)
                {
                    GeoSpline3 s = boundary.Spline;
                    var cps = new List<GeoPoint3>(s.ControlPoints);
                    cps[local] = new GeoPoint3(ownTo.X, ownTo.Y, cps[local].Z);

                    if (
                        cps.Count > 1
                        && (local == 0 || local == cps.Count - 1)
                        && s.ControlPoints[0].IsEqualTo(s.ControlPoints[cps.Count - 1], Tolerance.Default)
                    )
                    {
                        cps[0] = cps[local];
                        cps[cps.Count - 1] = cps[local];
                    }

                    try
                    {
                        made = new DxfHatchLoop(
                            boundary.Type,
                            new object[] { new GeoSpline3(s.Degree, cps, s.Knots, s.IsRational ? s.Weights : null) }
                        );
                    }
                    catch (ArgumentException)
                    {
                        return CadEditResult.Refuse(
                            CadTexts.Get("error.grips.the-spline-boundary-cannot-be-stretched")
                        );
                    }

                    break;
                }

                int n = boundary.Points.Count;
                int segment = local / 2;
                int next = (segment + 1) % n;
                var points = new List<GeoPoint2>(boundary.Points);
                var bulges = new List<double>(boundary.Bulges);

                if (local % 2 == 0)
                {
                    points[segment] = ownTo;
                }
                else if (Math.Abs(bulges[segment]) < 1E-12)
                {
                    // A straight segment is moved whole, its two vertices with it, as AutoCAD's Stretch moves it.
                    GeoVector2 shifted = ownTo - Own(grip.Point, below);
                    points[segment] = points[segment] + shifted;
                    points[next] = points[next] + shifted;
                }
                else if (!BulgeThrough(points[segment], ownTo, points[next], out double bent))
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.the-three-points-of-the-arc"));
                }
                else
                {
                    bulges[segment] = bent;
                }

                try
                {
                    made = HatchLoopOf(boundary, points, bulges);
                }
                catch (ArgumentException)
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.the-boundary-cannot-be-that-shape"));
                }

                break;
            }

            if (made == null)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-grip-cannot-be-dragged"));
            }

            return Reshape(document, handle, property, was, went, () =>
            {
                var edited = (DxfHatch)document.FindEntity(handle);
                edited.RemoveLoopAt(loop);
                edited.InsertLoopAt(loop, made);
                return true;
            });
        }

        /// <summary>The loop of a boundary with its points and bulges changed: a polyline as one, edges as lines and arcs.</summary>
        private static DxfHatchLoop HatchLoopOf(HatchBoundary boundary, List<GeoPoint2> points, List<double> bulges)
        {
            var up = new GeoVector3(0.0, 0.0, 1.0);
            var vertices = new List<GeoPoint3>(points.Count);

            foreach (GeoPoint2 point in points)
            {
                vertices.Add(new GeoPoint3(point.X, point.Y, boundary.Elevation));
            }

            if (boundary.IsPolyline)
            {
                var normals = new List<GeoVector3>(points.Count);

                foreach (double bulge in bulges)
                {
                    normals.Add(up);
                }

                return new DxfHatchLoop(boundary.Type, new GeoPolygonArc3(vertices, bulges, normals));
            }

            var edges = new List<object>(points.Count);

            for (int i = 0; i < points.Count; i++)
            {
                GeoPoint3 end = vertices[(i + 1) % points.Count];
                edges.Add(
                    Math.Abs(bulges[i]) < 1E-12
                        ? new GeoEdge3(vertices[i], end)
                        : new GeoEdge3(vertices[i], end, bulges[i], up)
                );
            }

            return new DxfHatchLoop(boundary.Type, edges);
        }

        /// <summary>Inserts a vertex into a non-associative hatch boundary loop after the segment of <paramref name="gripIndex"/>; also previews on a copy.</summary>
        internal static bool InsertHatchVertexAt(DxfHatch hatch, int gripIndex, GeoPoint2 point)
        {
            if (
                hatch == null
                || !point.IsValid
                || !TryHatchBoundaryGrip(hatch, gripIndex, out HatchBoundary boundary, out int local)
                || boundary.IsCircle
                || boundary.IsEllipse
                || boundary.IsSpline
            )
            {
                return false;
            }

            int n = boundary.Points.Count;
            int after = local / 2;
            GeoPoint2 own = Own(point, boundary.Below);
            var points = new List<GeoPoint2>(boundary.Points);
            var bulges = new List<double>(boundary.Bulges);
            GeoPoint2 a = points[after];
            GeoPoint2 b = points[(after + 1) % n];
            double bulge = bulges[after];
            SplitSegment(a, own, b, bulge, 0.0, 0.0, out double first, out double second, out _);
            bulges[after] = first;
            points.Insert(after + 1, own);
            bulges.Insert(after + 1, second);

            try
            {
                DxfHatchLoop made = HatchLoopOf(boundary, points, bulges);
                hatch.RemoveLoopAt(boundary.Loop);
                hatch.InsertLoopAt(boundary.Loop, made);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static CadEditResult AddHatchBoundaryVertex(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 point
        )
        {
            var hatch = (DxfHatch)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, hatch.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            if (
                !TryHatchBoundaryGrip(hatch, gripIndex, out HatchBoundary boundary, out int local)
                || boundary.IsCircle
                || boundary.IsEllipse
                || boundary.IsSpline
            )
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.grips.the-hatch-has-no-editable-boundary", gripIndex)
                );
            }

            if (!InsertHatchVertexAt((DxfHatch)hatch.Clone(), gripIndex, point))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-vertex-cannot-be-added-there"));
            }

            GeoPoint2 was = Of(hatch)[gripIndex].Point;
            return Reshape(
                document,
                handle,
                "Add vertex", // not translated: the name of an edit, read by programs
                CadCommands.Values(was.X, was.Y),
                CadCommands.Values(point.X, point.Y),
                () => InsertHatchVertexAt((DxfHatch)document.FindEntity(handle), gripIndex, point)
            );
        }

        private static CadEditResult RemoveHatchBoundaryVertex(CadDocument document, string handle, int gripIndex)
        {
            var hatch = (DxfHatch)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, hatch.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            if (
                !TryHatchBoundaryGrip(hatch, gripIndex, out HatchBoundary boundary, out int local)
                || local % 2 != 0
                || boundary.IsCircle
                || boundary.IsEllipse
                || boundary.IsSpline
            )
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.only-a-boundary-vertex-can-be"));
            }

            if (!HatchBoundaryCanRemoveVertex(boundary))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.a-hatch-boundary-keeps-at-least"));
            }

            int vertex = local / 2;
            var points = new List<GeoPoint2>(boundary.Points);
            var bulges = new List<double>(boundary.Bulges);
            int before = vertex > 0 ? vertex - 1 : points.Count - 1;
            bulges[before] = 0.0;
            points.RemoveAt(vertex);
            bulges.RemoveAt(vertex);
            DxfHatchLoop made;

            try
            {
                made = HatchLoopOf(boundary, points, bulges);
            }
            catch (ArgumentException)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-boundary-cannot-lose-that-vertex"));
            }

            GeoPoint2 was = Of(hatch)[gripIndex].Point;
            return Reshape(document, handle, "Remove vertex", CadCommands.Values(was.X, was.Y), null, () => // not translated: the name of an edit, read by programs
            {
                var h = (DxfHatch)document.FindEntity(handle);
                h.RemoveLoopAt(boundary.Loop);
                h.InsertLoopAt(boundary.Loop, made);
                return true;
            });
        }

        /// <summary>Bends a straight segment of a non-associative hatch boundary through <paramref name="point"/>; also previews on a copy.</summary>
        internal static bool BendHatchSegmentAt(DxfHatch hatch, int gripIndex, GeoPoint2 point)
        {
            if (
                hatch == null
                || !point.IsValid
                || !TryHatchBoundaryGrip(hatch, gripIndex, out HatchBoundary boundary, out int local)
                || local % 2 == 0
                || boundary.IsCircle
                || boundary.IsEllipse
                || boundary.IsSpline
            )
            {
                return false;
            }

            int segment = local / 2;

            if (Math.Abs(boundary.Bulges[segment]) >= 1E-12)
            {
                return false;
            }

            GeoPoint2 own = Own(point, boundary.Below);
            int next = (segment + 1) % boundary.Points.Count;

            if (!BulgeThrough(boundary.Points[segment], own, boundary.Points[next], out double bulge))
            {
                return false;
            }

            var bulges = new List<double>(boundary.Bulges);
            bulges[segment] = bulge;

            try
            {
                DxfHatchLoop made = HatchLoopOf(boundary, boundary.Points, bulges);
                hatch.RemoveLoopAt(boundary.Loop);
                hatch.InsertLoopAt(boundary.Loop, made);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static CadEditResult ConvertHatchBoundaryToArc(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 point
        )
        {
            var hatch = (DxfHatch)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, hatch.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            if (
                !TryHatchBoundaryGrip(hatch, gripIndex, out HatchBoundary boundary, out int local)
                || local % 2 == 0
                || boundary.IsCircle
                || boundary.IsEllipse
                || boundary.IsSpline
            )
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.only-the-middle-of-a-boundary"));
            }

            if (Math.Abs(boundary.Bulges[local / 2]) >= 1E-12)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-segment-is-an-arc-already"));
            }

            if (!BendHatchSegmentAt((DxfHatch)hatch.Clone(), gripIndex, point))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-three-points-of-the-arc"));
            }

            GeoPoint2 was = Of(hatch)[gripIndex].Point;
            return Reshape(
                document,
                handle,
                "Convert to arc", // not translated: the name of an edit, read by programs
                CadCommands.Values(was.X, was.Y),
                CadCommands.Values(point.X, point.Y),
                () => BendHatchSegmentAt((DxfHatch)document.FindEntity(handle), gripIndex, point)
            );
        }

        private static CadEditResult ConvertHatchBoundaryToLine(CadDocument document, string handle, int gripIndex)
        {
            var hatch = (DxfHatch)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, hatch.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            if (
                !TryHatchBoundaryGrip(hatch, gripIndex, out HatchBoundary boundary, out int local)
                || local % 2 == 0
                || boundary.IsCircle
                || boundary.IsEllipse
                || boundary.IsSpline
            )
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.only-the-middle-of-an-arc"));
            }

            int segment = local / 2;

            if (Math.Abs(boundary.Bulges[segment]) < 1E-12)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.only-the-middle-of-an-arc"));
            }

            var bulges = new List<double>(boundary.Bulges);
            bulges[segment] = 0.0;
            DxfHatchLoop made = HatchLoopOf(boundary, boundary.Points, bulges);
            GeoPoint2 was = Of(hatch)[gripIndex].Point;
            return Reshape(document, handle, "Convert to line", CadCommands.Values(was.X, was.Y), null, () => // not translated: the name of an edit, read by programs
            {
                var h = (DxfHatch)document.FindEntity(handle);
                h.RemoveLoopAt(boundary.Loop);
                h.InsertLoopAt(boundary.Loop, made);
                return true;
            });
        }
    }
}
