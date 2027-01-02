using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The grips on the clip boundary of a block reference (XCLIP), as AutoCAD 2021's <c>GetGripPoints</c> gives them.</summary>
    public static partial class CadGrips
    {
        /// <summary>The boundary of a clip as its grips see it: the corners of a rectangle or the vertices of a polygon, in the clip coordinate system.</summary>
        private sealed class ClipShape
        {
            public DxfSpatialFilter Filter;

            /// <summary>The corners of a rectangle from the least x and y, counter-clockwise, or the vertices of a polygon in order.</summary>
            public List<GeoPoint2> Vertices;

            public bool IsRectangle;

            /// <summary>Whether the clip is turned inside out: kept as a keyhole in the filter.</summary>
            public bool IsInverted;

            /// <summary>The boundary as the filter keeps it before it is inverted: two corners for a rectangle, else the polygon.</summary>
            public List<GeoPoint2> Boundary
            {
                get
                {
                    if (IsRectangle)
                    {
                        return new List<GeoPoint2> { Vertices[0], Vertices[2] };
                    }

                    return Vertices;
                }
            }
        }

        /// <summary>Reads the clip boundary of a reference; null where it has none or the boundary has too few points.</summary>
        private static ClipShape ReadClip(DxfBlockReference insert)
        {
            DxfSpatialFilter filter = insert.DrawnFilter;

            if (filter == null)
            {
                return null;
            }

            IReadOnlyList<GeoPoint2> points = filter.Points;
            var shape = new ClipShape { Filter = filter };
            double tolerance = Tolerance.Default.EqualPoint;

            if (points.Count == 2)
            {
                shape.IsRectangle = true;
                shape.Vertices = Corners(points[0], points[1]);
            }
            else if (CadXClips.TryUninvert(points, out IReadOnlyList<GeoPoint2> polygon))
            {
                shape.IsInverted = true;
                IReadOnlyList<GeoPoint2> corners = CadXClips.AsRectangle(polygon, tolerance);
                shape.IsRectangle = corners.Count == 2;
                shape.Vertices = shape.IsRectangle ? Corners(corners[0], corners[1]) : new List<GeoPoint2>(polygon);
            }
            else
            {
                shape.Vertices = new List<GeoPoint2>(points);
            }

            return shape.Vertices.Count >= 3 ? shape : null;
        }

        /// <summary>The four corners of the rectangle between two, from the least x and y round counter-clockwise.</summary>
        private static List<GeoPoint2> Corners(GeoPoint2 a, GeoPoint2 b)
        {
            double x0 = Math.Min(a.X, b.X);
            double x1 = Math.Max(a.X, b.X);
            double y0 = Math.Min(a.Y, b.Y);
            double y1 = Math.Max(a.Y, b.Y);
            return new List<GeoPoint2>
            {
                new GeoPoint2(x0, y0),
                new GeoPoint2(x1, y0),
                new GeoPoint2(x1, y1),
                new GeoPoint2(x0, y1),
            };
        }

        /// <summary>
        /// The grips of a clipped reference: the arrow at the middle of the first side of the boundary, pointing across it to
        /// what the clip hides (outwards for the part outside the boundary, inwards for a clip turned inside out), then the
        /// corners or vertices in order. Nothing for a reference that is not clipped.
        /// </summary>
        private static void ClipGrips(DxfBlockReference insert, Action<CadGripKind, GeoPoint2, GeoVector2> add)
        {
            ClipShape shape = ReadClip(insert);

            if (shape == null)
            {
                return;
            }

            var world = new List<GeoPoint2>(shape.Vertices.Count);

            for (int i = 0; i < shape.Vertices.Count; i++)
            {
                GeoPoint3 point = insert.ClipPointInWorld(shape.Filter, shape.Vertices[i]);
                world.Add(new GeoPoint2(point.X, point.Y));
            }

            var middle = new GeoPoint2((world[0].X + world[1].X) / 2.0, (world[0].Y + world[1].Y) / 2.0);
            add(CadGripKind.ClipFlip, middle, ClipFlipDirection(world, shape.IsInverted));

            foreach (GeoPoint2 point in world)
            {
                add(CadGripKind.ClipVertex, point, default);
            }
        }

        /// <summary>
        /// Moves a corner or vertex of a clip boundary to a point of the drawing, as AutoCAD 2021's <c>MoveGripPointsAt</c> does
        /// (probes GHXE3): a rectangle's corner takes its two sides, the opposite corner staying, and the rectangle is kept in
        /// order where the corner crosses it; a polygon's vertex alone moves. A clip turned inside out stays so, its keyhole
        /// made anew about the box that holds the reference. A boundary of no area is refused. The cursor is taken on the plane
        /// that is level with the plan through the grip, and the vertex moves by the parts of that offset along the boundary's
        /// own X and Y axes, as AutoCAD 2021 moves one of a clip made in a system tilted out of the plan (probes GHXC3a): the
        /// offset (5, 3, 0) of the corner (10, 10) of a boundary tilted 30 degrees about X gives (15, 10 + 3 cos 30).
        /// </summary>
        private static CadEditResult DragClipVertex(
            CadDocument document,
            DxfBlockReference insert,
            string handle,
            string property,
            string was,
            string went,
            int vertex,
            GeoPoint2 to
        )
        {
            ClipShape shape = ReadClip(insert);

            if (shape == null || vertex < 0 || vertex >= shape.Vertices.Count)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-reference-has-no-clip-boundary"));
            }

            GeoPoint3 now = insert.ClipPointInWorld(shape.Filter, shape.Vertices[vertex]);

            if (
                !TryPlanClipVertices(
                    insert,
                    new[] { vertex },
                    to - new GeoPoint2(now.X, now.Y),
                    out List<GeoPoint2> boundary,
                    out string refusal
                )
            )
            {
                return CadEditResult.Refuse(refusal);
            }

            return Reshape(document, handle, property, was, went, () =>
            {
                var written = (DxfBlockReference)document.FindEntity(handle);
                DxfSpatialFilter filter = written.SpatialFilter;
                SetClipBoundary(document, written, filter, boundary, shape.IsInverted);
                return true;
            });
        }

        private static bool TryPlanClipVertices(
            DxfBlockReference insert,
            IReadOnlyList<int> vertices,
            GeoVector2 offset,
            out List<GeoPoint2> boundary,
            out string refusal
        )
        {
            boundary = null;
            refusal = null;
            ClipShape shape = ReadClip(insert);

            if (shape == null)
            {
                refusal = CadTexts.Get("error.grips.the-clip-boundary-cannot-be-moved");
                return false;
            }

            var movedMap = new Dictionary<int, GeoPoint2>(vertices.Count);

            for (int i = 0; i < vertices.Count; i++)
            {
                int v = vertices[i];

                if (v < 0 || v >= shape.Vertices.Count)
                {
                    continue;
                }

                GeoPoint3 now = insert.ClipPointInWorld(shape.Filter, shape.Vertices[v]);

                if (
                    !insert.TryClipPointOfWorld(
                        shape.Filter,
                        new GeoPoint3(now.X + offset.X, now.Y + offset.Y, now.Z),
                        out GeoPoint2 moved
                    )
                )
                {
                    refusal = CadTexts.Get("error.grips.the-clip-boundary-cannot-be-moved-2");
                    return false;
                }

                movedMap[v] = moved;
            }

            if (movedMap.Count == 0)
            {
                refusal = CadTexts.Get("error.grips.the-clip-boundary-cannot-be-moved");
                return false;
            }

            double least = Tolerance.Default.EqualPoint;

            if (shape.IsRectangle)
            {
                GeoPoint2 low = shape.Vertices[0];
                GeoPoint2 high = shape.Vertices[2];
                double x0 =
                    movedMap.TryGetValue(0, out GeoPoint2 p0) ? p0.X
                    : movedMap.TryGetValue(3, out GeoPoint2 p3) ? p3.X
                    : low.X;
                double x1 =
                    movedMap.TryGetValue(1, out GeoPoint2 p1) ? p1.X
                    : movedMap.TryGetValue(2, out GeoPoint2 p2) ? p2.X
                    : high.X;
                double y0 =
                    movedMap.TryGetValue(0, out GeoPoint2 q0) ? q0.Y
                    : movedMap.TryGetValue(1, out GeoPoint2 q1) ? q1.Y
                    : low.Y;
                double y1 =
                    movedMap.TryGetValue(2, out GeoPoint2 q2) ? q2.Y
                    : movedMap.TryGetValue(3, out GeoPoint2 q3) ? q3.Y
                    : high.Y;

                if (Math.Abs(x1 - x0) <= least || Math.Abs(y1 - y0) <= least)
                {
                    refusal = CadTexts.Get("error.grips.boundaries-with-zero-area-are-not");
                    return false;
                }

                boundary = new List<GeoPoint2>
                {
                    new GeoPoint2(Math.Min(x0, x1), Math.Min(y0, y1)),
                    new GeoPoint2(Math.Max(x0, x1), Math.Max(y0, y1)),
                };
                return true;
            }

            boundary = new List<GeoPoint2>(shape.Vertices);

            foreach (KeyValuePair<int, GeoPoint2> entry in movedMap)
            {
                boundary[entry.Key] = entry.Value;
            }

            double area = SignedDoubleArea(boundary);

            if (Math.Abs(area / 2.0) <= least)
            {
                refusal = CadTexts.Get("error.grips.boundaries-with-zero-area-are-not");
                return false;
            }

            return true;
        }

        /// <summary>Twice the signed area of a polygon, shifted by its first vertex so large coordinates do not cancel.</summary>
        private static double SignedDoubleArea(IReadOnlyList<GeoPoint2> points)
        {
            if (points.Count < 3)
            {
                return 0.0;
            }

            GeoPoint2 origin = points[0];
            double area = 0.0;

            for (int i = 1; i + 1 < points.Count; i++)
            {
                double ax = points[i].X - origin.X;
                double ay = points[i].Y - origin.Y;
                double bx = points[i + 1].X - origin.X;
                double by = points[i + 1].Y - origin.Y;
                area += ax * by - bx * ay;
            }

            return area;
        }

        /// <summary>
        /// Writes a boundary into a filter as the grips leave it: as it stands, or turned inside out, its ring and what tells
        /// AutoCAD that it is one (<see cref="CadSpatialClips.MarkInverted"/>). Run inside an edit.
        /// </summary>
        private static void SetClipBoundary(
            CadDocument document,
            DxfBlockReference insert,
            DxfSpatialFilter filter,
            IReadOnlyList<GeoPoint2> boundary,
            bool inverted
        )
        {
            filter.SetPoints(inverted ? Keyhole(document, insert, filter, boundary) : boundary);

            if (inverted)
            {
                CadSpatialClips.MarkInverted(filter, boundary);
            }
        }

        /// <summary>
        /// A boundary turned inside out: its polygon with the slit and the box that holds the reference, as
        /// <see cref="CadXClips.Inverted"/> makes it, the box taken from the reference's extents as it stands, carried back to
        /// where the clip system found it.
        /// </summary>
        private static IReadOnlyList<GeoPoint2> Keyhole(
            CadDocument document,
            DxfBlockReference insert,
            DxfSpatialFilter filter,
            IReadOnlyList<GeoPoint2> boundary
        )
        {
            // The block of an external reference holds nothing here: the slit goes round the drawing referenced.
            if (CadSpatialClips.InvertedRing(document, insert, filter, boundary) is IReadOnlyList<GeoPoint2> ring)
            {
                return ring;
            }

            double minX = double.MaxValue,
                minY = double.MaxValue,
                maxX = double.MinValue,
                maxY = double.MinValue;
            GeoAabb3 box;

            try
            {
                box = insert.GeometricExtents;
            }
            catch (InvalidOperationException)
            {
                box = GeoAabb3.Empty;
            }

            if (!box.IsEmpty)
            {
                GeoPoint3[] corners =
                {
                    new GeoPoint3(box.Min.X, box.Min.Y, box.Min.Z),
                    new GeoPoint3(box.Max.X, box.Min.Y, box.Min.Z),
                    new GeoPoint3(box.Max.X, box.Max.Y, box.Min.Z),
                    new GeoPoint3(box.Min.X, box.Max.Y, box.Min.Z),
                    new GeoPoint3(box.Min.X, box.Min.Y, box.Max.Z),
                    new GeoPoint3(box.Max.X, box.Min.Y, box.Max.Z),
                    new GeoPoint3(box.Max.X, box.Max.Y, box.Max.Z),
                    new GeoPoint3(box.Min.X, box.Max.Y, box.Max.Z),
                };

                foreach (GeoPoint3 corner in corners)
                {
                    if (insert.TryClipPointOfWorld(filter, corner, out GeoPoint2 inClip))
                    {
                        minX = Math.Min(minX, inClip.X);
                        maxX = Math.Max(maxX, inClip.X);
                        minY = Math.Min(minY, inClip.Y);
                        maxY = Math.Max(maxY, inClip.Y);
                    }
                }
            }

            // No extents, or none that could be carried: the boundary's own box.
            if (minX > maxX)
            {
                foreach (GeoPoint2 point in boundary)
                {
                    minX = Math.Min(minX, point.X);
                    maxX = Math.Max(maxX, point.X);
                    minY = Math.Min(minY, point.Y);
                    maxY = Math.Max(maxY, point.Y);
                }
            }

            return CadXClips.Inverted(boundary, new GeoPoint2(minX, minY), new GeoPoint2(maxX, maxY));
        }

        /// <summary>
        /// Clicks the arrow of a clipped reference, as AutoCAD 2021's clip frame does: the clip is turned inside out, so that
        /// what the boundary held is hidden and what lay outside it shown, or back; one undo step through
        /// <see cref="CadDocument.ApplyEdit"/>. A clip turned inside out is kept as a keyhole in the boundary, a rectangle kept
        /// as two corners again when it is turned back.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The handle of the block reference.</param>
        /// <param name="gripIndex">The index of the arrow, as <see cref="Of"/> gives it.</param>
        /// <returns>What came of it: refused for an entity on a locked layer, or a grip that is not the arrow of a clip.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult ClickClipFlip(CadDocument document, string handle, int gripIndex)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            DxfEntity entity = document.FindEntity(handle);

            if (entity == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.grips.the-drawing-has-no-block-reference", handle));
            }

            if (CadLayerEditor.IsLocked(document.Database, entity.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            IReadOnlyList<CadGrip> grips = Shown(document, entity);

            if (gripIndex < 0 || gripIndex >= grips.Count || grips[gripIndex].Kind != CadGripKind.ClipFlip)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-grip-is-not-the-arrow"));
            }

            if (entity is DxfRasterImage raster && !(raster is DxfWipeout))
            {
                if (!raster.IsClipInverted && !document.Database.File.Supports(1024))
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.inverted-image-clipping-requires-r2010-or"));
                }

                bool wasInverted = raster.IsClipInverted;
                return Reshape(
                    document,
                    handle,
                    "Grip " + gripIndex, // not translated: the name of an edit, read by programs
                    wasInverted ? "Inside mode" : "Outside mode", // not translated: the name of an edit, read by programs
                    wasInverted ? "Outside mode" : "Inside mode", // not translated: the name of an edit, read by programs
                    () =>
                    {
                        ((DxfRasterImage)document.FindEntity(handle)).IsClipInverted = !wasInverted;
                        return true;
                    }
                );
            }

            if (entity is DxfPdfUnderlay underlay)
            {
                bool wasInverted = underlay.IsClipInverted;
                return Reshape(
                    document,
                    handle,
                    "Grip " + gripIndex, // not translated: the name of an edit, read by programs
                    wasInverted ? "Inside mode" : "Outside mode", // not translated: the name of an edit, read by programs
                    wasInverted ? "Outside mode" : "Inside mode", // not translated: the name of an edit, read by programs
                    () =>
                    {
                        ((DxfPdfUnderlay)document.FindEntity(handle)).IsClipInverted = !wasInverted;
                        return true;
                    }
                );
            }

            if (!(entity is DxfBlockReference insert))
            {
                return CadEditResult.Refuse(CadTexts.Format("error.grips.the-drawing-has-no-block-reference", handle));
            }

            ClipShape shape = ReadClip(insert);
            bool inverted = shape.IsInverted;
            List<GeoPoint2> inner = shape.Boundary;
            return Reshape(
                document,
                handle,
                "Grip " + gripIndex, // not translated: the name of an edit, read by programs
                inverted ? "Inside mode" : "Outside mode", // not translated: the name of an edit, read by programs
                inverted ? "Outside mode" : "Inside mode", // not translated: the name of an edit, read by programs
                () =>
                {
                    var written = (DxfBlockReference)document.FindEntity(handle);
                    DxfSpatialFilter filter = written.SpatialFilter;
                    SetClipBoundary(document, written, filter, inner, !inverted);
                    return true;
                }
            );
        }
    }
}
