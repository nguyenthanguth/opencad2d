using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The grips of raster images (<see cref="DxfRasterImage"/>), PDF underlays (<see cref="DxfPdfUnderlay"/>), 3D polylines
    /// (<see cref="DxfPolyline3d"/>) and 3D faces (<see cref="DxfFace"/>), and what dragging each does.
    /// </summary>
    public static partial class CadGrips
    {
        /// <summary>
        /// The midpoint and outward/inward arrow direction of a clip boundary's first side, shared by XCLIP, IMAGECLIP and
        /// PDFCLIP boundaries.
        /// </summary>
        private static GeoVector2 ClipFlipDirection(IReadOnlyList<GeoPoint2> world, bool isInverted)
        {
            if (world.Count < 3)
            {
                return default;
            }

            double area = SignedDoubleArea(world);
            GeoVector2 side = world[1] - world[0];
            double length = side.Length;

            if (!(length > 0.0))
            {
                return default;
            }

            double turn = (area > 0.0) != isInverted ? 1.0 : -1.0;
            return new GeoVector2(turn * side.Y / length, -turn * side.X / length);
        }

        /// <summary>
        /// The grips of a raster image (not a wipeout): its clip boundary (flip arrow and corners/vertices) when clipped, or the
        /// four corners of its frame (lower left, upper left, upper right, lower right) when unclipped.
        /// </summary>
        private static void RasterImageGrips(DxfRasterImage image, Action<CadGripKind, GeoPoint2, GeoVector2> add)
        {
            if (image.IsClipped && CadCommands.HasImageClipBoundary(image))
            {
                List<GeoPoint2> world = ImageClipWorldVertices(image);

                if (world.Count >= 3)
                {
                    var middle = new GeoPoint2((world[0].X + world[1].X) / 2.0, (world[0].Y + world[1].Y) / 2.0);
                    add(CadGripKind.ClipFlip, middle, ClipFlipDirection(world, image.IsClipInverted));

                    foreach (GeoPoint2 point in world)
                    {
                        add(CadGripKind.ClipVertex, point, default);
                    }

                    return;
                }
            }

            image.GetOrientation(out GeoPoint3 origin, out GeoVector3 u, out GeoVector3 v);
            double least = Tolerance.Default.EqualPoint;

            if (!(u.Length > least) || !(v.Length > least))
            {
                return;
            }

            GeoPoint3 upperLeft = origin.Add(v);
            GeoPoint3 upperRight = origin.Add(u).Add(v);
            GeoPoint3 lowerRight = origin.Add(u);
            add(CadGripKind.Corner, new GeoPoint2(origin.X, origin.Y), default);
            add(CadGripKind.Corner, new GeoPoint2(upperLeft.X, upperLeft.Y), default);
            add(CadGripKind.Corner, new GeoPoint2(upperRight.X, upperRight.Y), default);
            add(CadGripKind.Corner, new GeoPoint2(lowerRight.X, lowerRight.Y), default);
        }

        private static List<GeoPoint2> ImageClipWorldVertices(DxfRasterImage image)
        {
            IReadOnlyList<GeoPoint3> vertices = image.GetVertices();
            var world = new List<GeoPoint2>(vertices.Count);

            for (int i = 0; i < vertices.Count; i++)
            {
                world.Add(new GeoPoint2(vertices[i].X, vertices[i].Y));
            }

            if (world.Count > 1 && (world[0] - world[world.Count - 1]).Length <= Tolerance.Default.EqualPoint)
            {
                world.RemoveAt(world.Count - 1);
            }

            return world;
        }

        /// <summary>Drags a corner (uniformly scaling about the opposite corner) or a clip vertex of a raster image.</summary>
        private static CadEditResult DragRasterImage(
            CadDocument document,
            DxfRasterImage image,
            string handle,
            CadGrip grip,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            if (grip.Kind == CadGripKind.ClipVertex)
            {
                int vertex = gripIndex - 1;
                List<GeoPoint2> pixels = new List<GeoPoint2>(image.GetClipBoundary());

                if (pixels.Count > 1 && pixels[0].IsEqualTo(pixels[pixels.Count - 1], Tolerance.Default))
                {
                    pixels.RemoveAt(pixels.Count - 1);
                }

                if (vertex < 0 || vertex >= pixels.Count)
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.the-image-has-no-clip-boundary"));
                }

                if (!image.PixelToModelTransform.TryGetInverse(out GeoTransform3 toPixel, Tolerance.Default))
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.the-frame-of-the-image-has"));
                }

                IReadOnlyList<GeoPoint3> world = image.GetVertices();
                double z = vertex < world.Count ? world[vertex].Z : 0.0;
                GeoPoint3 moved3 = toPixel.Transform(new GeoPoint3(to.X, to.Y, z));
                var moved = new GeoPoint2(moved3.X, moved3.Y);

                if (image.ClipBoundaryType == DxfClipBoundaryType.Rectangle && pixels.Count == 4)
                {
                    GeoPoint2 opp = pixels[(vertex + 2) % 4];

                    if (Math.Abs(moved.X - opp.X) <= 1E-9 || Math.Abs(moved.Y - opp.Y) <= 1E-9)
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.boundaries-with-zero-area-are-not"));
                    }

                    double x0 = Math.Min(moved.X, opp.X);
                    double x1 = Math.Max(moved.X, opp.X);
                    double y0 = Math.Min(moved.Y, opp.Y);
                    double y1 = Math.Max(moved.Y, opp.Y);
                    var rect = new List<GeoPoint2>
                    {
                        new GeoPoint2(x0, y0),
                        new GeoPoint2(x0, y1),
                        new GeoPoint2(x1, y1),
                        new GeoPoint2(x1, y0),
                        new GeoPoint2(x0, y0),
                    };
                    return Reshape(document, handle, property, was, went, () =>
                    {
                        ((DxfRasterImage)document.FindEntity(handle)).SetClipBoundary(
                            DxfClipBoundaryType.Rectangle,
                            rect
                        );
                        return true;
                    });
                }

                pixels[vertex] = moved;

                if (Math.Abs(SignedDoubleArea(pixels) / 2.0) <= 1E-9)
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.boundaries-with-zero-area-are-not"));
                }

                pixels.Add(pixels[0]);
                return Reshape(document, handle, property, was, went, () =>
                {
                    ((DxfRasterImage)document.FindEntity(handle)).SetClipBoundary(DxfClipBoundaryType.Poly, pixels);
                    return true;
                });
            }

            if (grip.Kind != CadGripKind.Corner || gripIndex < 0 || gripIndex >= 4)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-image-grip-cannot-be-dragged"));
            }

            image.GetOrientation(out GeoPoint3 origin, out GeoVector3 u, out GeoVector3 v);

            if (!TryScaleFrame(origin, u, v, gripIndex, to, out double factor, out GeoPoint3 newOrigin))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.an-image-needs-a-width-and"));
            }

            GeoVector3 newU = u.Multiply(factor);
            GeoVector3 newV = v.Multiply(factor);
            return Reshape(document, handle, property, was, went, () =>
            {
                ((DxfRasterImage)document.FindEntity(handle)).SetOrientation(newOrigin, newU, newV);
                return true;
            });
        }

        /// <summary>
        /// The page size of a PDF underlay in inches: from its loaded PDF page when <paramref name="document"/> is given and
        /// the file is available, else the 1 by 1 inch fallback frame used by <see cref="DisplayBuilder"/>.
        /// </summary>
        private static void PdfPageInches(
            CadDocument document,
            DxfPdfUnderlay underlay,
            out double width,
            out double height
        )
        {
            width = 1.0;
            height = 1.0;

            if (document != null && underlay.Definition != null)
            {
                PdfPage page = CadPdfCache.PageOf(document, null, underlay.Definition, out _, out _, out _);

                if (page != null && page.Width > 0.0 && page.Height > 0.0)
                {
                    double inchesPerPoint = page.UserUnit / 72.0;
                    width = page.Width * inchesPerPoint;
                    height = page.Height * inchesPerPoint;
                }
            }
        }

        /// <summary>
        /// The grips of a PDF underlay: its clip boundary (flip arrow and corners/vertices) when clipped, or the four corners
        /// of its page frame (lower left, upper left, upper right, lower right) when unclipped.
        /// </summary>
        private static void PdfUnderlayGrips(
            CadDocument document,
            DxfPdfUnderlay underlay,
            Action<CadGripKind, GeoPoint2, GeoVector2> add
        )
        {
            if (underlay.IsClipped && underlay.HasClipBoundary)
            {
                IReadOnlyList<GeoPoint3> frame = underlay.GetClipFrame();

                if (frame.Count >= 3)
                {
                    var world = new List<GeoPoint2>(frame.Count);

                    for (int i = 0; i < frame.Count; i++)
                    {
                        world.Add(new GeoPoint2(frame[i].X, frame[i].Y));
                    }

                    var middle = new GeoPoint2((world[0].X + world[1].X) / 2.0, (world[0].Y + world[1].Y) / 2.0);
                    add(CadGripKind.ClipFlip, middle, ClipFlipDirection(world, underlay.IsClipInverted));

                    foreach (GeoPoint2 point in world)
                    {
                        add(CadGripKind.ClipVertex, point, default);
                    }

                    return;
                }
            }

            PdfPageInches(document, underlay, out double w, out double h);
            GeoTransform3 t = underlay.Transform;
            GeoPoint3 c0 = t.Transform(new GeoPoint3(0.0, 0.0, 0.0));
            GeoPoint3 c1 = t.Transform(new GeoPoint3(0.0, h, 0.0));
            GeoPoint3 c2 = t.Transform(new GeoPoint3(w, h, 0.0));
            GeoPoint3 c3 = t.Transform(new GeoPoint3(w, 0.0, 0.0));
            add(CadGripKind.Corner, new GeoPoint2(c0.X, c0.Y), default);
            add(CadGripKind.Corner, new GeoPoint2(c1.X, c1.Y), default);
            add(CadGripKind.Corner, new GeoPoint2(c2.X, c2.Y), default);
            add(CadGripKind.Corner, new GeoPoint2(c3.X, c3.Y), default);
        }

        /// <summary>Drags a corner (uniformly scaling about the opposite corner) or a clip vertex of a PDF underlay.</summary>
        private static CadEditResult DragPdfUnderlay(
            CadDocument document,
            DxfPdfUnderlay underlay,
            string handle,
            CadGrip grip,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            if (grip.Kind == CadGripKind.ClipVertex)
            {
                int vertex = gripIndex - 1;
                IReadOnlyList<GeoPoint2> raw = underlay.GetClipBoundary();
                IReadOnlyList<GeoPoint3> frame = underlay.GetClipFrame();

                if (raw.Count < 2 || vertex < 0 || vertex >= frame.Count)
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.the-underlay-has-no-clip-boundary"));
                }

                if (!underlay.Transform.TryGetInverse(out GeoTransform3 toPage, Tolerance.Default))
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.the-underlay-transform-is-not-invertible"));
                }

                GeoPoint3 moved3 = toPage.Transform(new GeoPoint3(to.X, to.Y, frame[vertex].Z));
                var moved = new GeoPoint2(moved3.X, moved3.Y);

                if (raw.Count == 2)
                {
                    List<GeoPoint2> corners = Corners(raw[0], raw[1]);
                    GeoPoint2 opp = corners[(vertex + 2) % 4];

                    if (Math.Abs(moved.X - opp.X) <= 1E-9 || Math.Abs(moved.Y - opp.Y) <= 1E-9)
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.boundaries-with-zero-area-are-not"));
                    }

                    var rect = new List<GeoPoint2>
                    {
                        new GeoPoint2(Math.Min(moved.X, opp.X), Math.Min(moved.Y, opp.Y)),
                        new GeoPoint2(Math.Max(moved.X, opp.X), Math.Max(moved.Y, opp.Y)),
                    };
                    return Reshape(document, handle, property, was, went, () =>
                    {
                        ((DxfPdfUnderlay)document.FindEntity(handle)).SetClipBoundary(rect);
                        return true;
                    });
                }

                var poly = new List<GeoPoint2>(raw) { [vertex] = moved };

                if (Math.Abs(SignedDoubleArea(poly) / 2.0) <= 1E-9)
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.boundaries-with-zero-area-are-not"));
                }

                return Reshape(document, handle, property, was, went, () =>
                {
                    ((DxfPdfUnderlay)document.FindEntity(handle)).SetClipBoundary(poly);
                    return true;
                });
            }

            if (grip.Kind != CadGripKind.Corner || gripIndex < 0 || gripIndex >= 4)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-underlay-grip-cannot-be-dragged"));
            }

            PdfPageInches(document, underlay, out double w, out double h);
            GeoTransform3 t = underlay.Transform;
            GeoPoint3 origin = t.Transform(new GeoPoint3(0.0, 0.0, 0.0));
            GeoVector3 u = t.Transform(new GeoPoint3(w, 0.0, 0.0)).Subtract(origin.ToVector()).ToVector();
            GeoVector3 v = t.Transform(new GeoPoint3(0.0, h, 0.0)).Subtract(origin.ToVector()).ToVector();

            if (!TryScaleFrame(origin, u, v, gripIndex, to, out double factor, out GeoPoint3 newOrigin))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.an-underlay-needs-a-scale-above"));
            }

            GeoVector3 scale = underlay.ScaleFactors;
            var newScale = new GeoVector3(scale.X * factor, scale.Y * factor, scale.Z * factor);

            if (
                !(newScale.X > 0.0)
                || !(newScale.Y > 0.0)
                || !(newScale.Z > 0.0)
                || !Guard.IsFinite(newScale.X)
                || !Guard.IsFinite(newScale.Y)
                || !Guard.IsFinite(newScale.Z)
            )
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.an-underlay-needs-a-finite-scale"));
            }

            return Reshape(document, handle, property, was, went, () =>
            {
                var written = (DxfPdfUnderlay)document.FindEntity(handle);
                written.Position = newOrigin;
                written.ScaleFactors = newScale;
                return true;
            });
        }

        /// <summary>
        /// Uniformly scales a frame defined by <paramref name="origin"/> and sides <paramref name="u"/>, <paramref name="v"/>
        /// when corner <paramref name="gripIndex"/> (0 lower-left, 1 upper-left, 2 upper-right, 3 lower-right) is dragged to
        /// <paramref name="to"/>, keeping the opposite corner fixed.
        /// </summary>
        private static bool TryScaleFrame(
            GeoPoint3 origin,
            GeoVector3 u,
            GeoVector3 v,
            int gripIndex,
            GeoPoint2 to,
            out double factor,
            out GeoPoint3 newOrigin
        )
        {
            factor = 0.0;
            newOrigin = origin;
            double det = u.X * v.Y - u.Y * v.X;
            double least = Tolerance.Default.EqualPoint;

            if (!(Math.Abs(det) > 1E-12))
            {
                return false;
            }

            GeoPoint3[] corners = { origin, origin.Add(v), origin.Add(u).Add(v), origin.Add(u) };
            GeoPoint3 kept = corners[(gripIndex + 2) % 4];
            double dx = to.X - kept.X;
            double dy = to.Y - kept.Y;
            double su = Math.Abs((dx * v.Y - dy * v.X) / det);
            double sv = Math.Abs((u.X * dy - u.Y * dx) / det);
            factor = Math.Max(su, sv);

            if (
                !(factor > 0.0)
                || !Guard.IsFinite(factor)
                || !(factor * u.Length > least)
                || !(factor * v.Length > least)
            )
            {
                return false;
            }

            GeoVector3 newU = u.Multiply(factor);
            GeoVector3 newV = v.Multiply(factor);

            switch (gripIndex)
            {
                case 0:
                    newOrigin = kept.Subtract(newU).Subtract(newV);
                    break;
                case 1:
                    newOrigin = kept.Subtract(newU);
                    break;
                case 2:
                    newOrigin = kept;
                    break;
                default:
                    newOrigin = kept.Subtract(newV);
                    break;
            }

            return newOrigin.IsValid;
        }

        /// <summary>The control-frame vertices of a 3D polyline: every vertex when simple, frame vertices only when spline-fitted.</summary>
        internal static List<DxfPolylineVertex3d> FrameOf(DxfPolyline3d poly3d) =>
            poly3d.PolyType == DxfPoly3dType.SimplePoly
                ? poly3d.ToList()
                : poly3d
                    .Where(v =>
                        v.VertexType == DxfVertex3dType.SimpleVertex || v.VertexType == DxfVertex3dType.ControlVertex
                    )
                    .ToList();

        /// <summary>Drags a vertex grip of a 3D polyline, preserving its Z coordinate and refitting when spline-fitted.</summary>
        private static CadEditResult DragPolyline3d(
            CadDocument document,
            DxfPolyline3d poly3d,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            List<DxfPolylineVertex3d> frame = FrameOf(poly3d);

            if (gripIndex < 0 || gripIndex >= frame.Count)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-3d-polyline-has-no-vertex"));
            }

            return Reshape(document, handle, property, was, went, () =>
            {
                var p = (DxfPolyline3d)document.FindEntity(handle);

                if (p.PolyType != DxfPoly3dType.SimplePoly)
                {
                    DxfPoly3dType type = p.PolyType;
                    p.Straighten();
                    List<DxfPolylineVertex3d> simple = p.ToList();
                    GeoPoint3 old = simple[gripIndex].Position;
                    simple[gripIndex].Position = new GeoPoint3(to.X, to.Y, old.Z);
                    p.ConvertToPolyType(type);
                    return true;
                }

                List<DxfPolylineVertex3d> vertices = p.ToList();
                GeoPoint3 wasAt = vertices[gripIndex].Position;
                vertices[gripIndex].Position = new GeoPoint3(to.X, to.Y, wasAt.Z);
                return true;
            });
        }

        /// <summary>
        /// The vertices of a 3D mesh that are points, in the order of the mesh: every one of a polygon mesh, and those of a
        /// polyface mesh before its faces. Grips and STRETCH count by it; <see cref="PointOf"/> and <see cref="Place"/> read and
        /// move one.
        /// </summary>
        internal static List<DxfVertex> MeshVertices(DxfEntity mesh) =>
            mesh is DxfPolygonMesh grid
                ? grid.Cast<DxfVertex>().ToList()
                : ((DxfPolyFaceMesh)mesh).OfType<DxfPolyFaceMeshVertex>().Cast<DxfVertex>().ToList();

        /// <summary>Where a vertex of <see cref="MeshVertices"/> stands.</summary>
        internal static GeoPoint3 PointOf(DxfVertex vertex) =>
            vertex is DxfPolygonMeshVertex grid ? grid.Position : ((DxfPolyFaceMeshVertex)vertex).Position;

        /// <summary>Moves a vertex of <see cref="MeshVertices"/>.</summary>
        internal static void Place(DxfVertex vertex, GeoPoint3 point)
        {
            if (vertex is DxfPolygonMeshVertex grid)
            {
                grid.Position = point;
            }
            else
            {
                ((DxfPolyFaceMeshVertex)vertex).Position = point;
            }
        }

        /// <summary>The points of a 3D mesh its grips stand at: none of a smoothed polygon mesh.</summary>
        private static IReadOnlyList<GeoPoint3> MeshPoints(DxfEntity entity) =>
            entity is DxfPolygonMesh grid && grid.PolyMeshType != DxfPolyMeshType.SimpleMesh
                ? new List<GeoPoint3>()
                : MeshVertices(entity).Select(PointOf).ToList();

        /// <summary>Drags a point of a 3D mesh, preserving its Z coordinate.</summary>
        private static CadEditResult DragMesh(
            CadDocument document,
            DxfEntity mesh,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        ) => Reshape(document, handle, property, was, went, () =>
            {
                DxfVertex vertex = MeshVertices(document.FindEntity(handle))[gripIndex];
                Place(vertex, new GeoPoint3(to.X, to.Y, PointOf(vertex).Z));
                return true;
            });

        /// <summary>The corners of a 3D face its grips stand at: four, or three for a triangle (fourth corner equals third).</summary>
        private static int FaceCorners(DxfFace face) =>
            face.GetVertexAt(3).IsEqualTo(face.GetVertexAt(2), Tolerance.Default) ? 3 : 4;

        /// <summary>Drags a corner of a 3D face, preserving its Z coordinate and keeping a triangle's fourth corner synced.</summary>
        private static CadEditResult DragFace(
            CadDocument document,
            DxfFace face,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            bool triangle = FaceCorners(face) == 3;

            return Reshape(document, handle, property, was, went, () =>
            {
                var f = (DxfFace)document.FindEntity(handle);
                var corner = new GeoPoint3(to.X, to.Y, f.GetVertexAt((short)gripIndex).Z);
                f.SetVertexAt((short)gripIndex, corner);

                if (triangle && gripIndex == 2)
                {
                    f.SetVertexAt(3, corner);
                }

                return true;
            });
        }
    }
}
