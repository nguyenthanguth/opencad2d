using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>CLIPIT, the Express Tools command: a block, xref or image clipped by a curve or a text.</summary>
    internal static partial class CadCommands
    {
        private const string ClipItErrorKey = "clipit.error";

        /// <summary>
        /// CLIPIT: the outline of a circle, arc, ellipse, polyline, spline or text made a polygonal clip of a block reference or
        /// xref (XCLIP) or an image (IMAGECLIP), curves flattened to within the error distance asked for. A circle of radius 10
        /// at an error of 0.1 is a polygon of 32 corners.
        /// </summary>
        private static IEnumerable<CadPrompt> ClipIt(CadCommandContext c)
        {
            CadPrompt ask = CadPrompt.ForEntity(CadTexts.Get("cmd.clip-it.pick-a-polyline-circle-arc-ellipse"));
            DxfEntity edge = null;

            while (edge == null)
            {
                yield return ask;

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                edge = c.Document.FindEntity(c.Input.Handles[0]);

                // The curves that bound an area, and texts: a line, ray, xline or leader has no outline to clip by.
                if (
                    !(
                        edge is DxfCircle
                        || edge is DxfArc
                        || edge is DxfEllipse
                        || edge is DxfPolyline
                        || edge is DxfPolyline2d
                        || edge is DxfPolyline3d
                        || edge is DxfSpline
                        || edge is DxfDBText
                        || edge is DxfMText
                    )
                )
                {
                    edge = null;
                }
            }

            ask = CadPrompt.ForEntity(CadTexts.Get("cmd.clip-it.pick-an-image-a-wipeout-or"));
            DxfEntity target = null;

            while (target == null)
            {
                yield return ask;

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                target = c.Document.FindEntity(c.Input.Handles[0]);

                if (target is DxfWipeout)
                {
                    c.Write(CadTexts.Get("cmd.clip-it.a-wipeout-cant-be-clipped"));
                    target = null;
                }
                else if (!(target is DxfBlockReference || target is DxfRasterImage))
                {
                    target = null;
                }
                else if (CadLayerEditor.IsLocked(c.Database, target.Layer))
                {
                    c.Write(CadTexts.Get("cmd.clip-it.1-was-on-a-locked-layer"));
                    target = null;
                }
            }

            double error = c.Remembered(ClipItErrorKey, ClipItDefaultError(edge));
            string places = "F" + Math.Max(0, Math.Min(8, (int)c.Database.Luprec));

            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.clip-it.enter-maximum-allowable-error-distance-for"),
                    defaultValue: error.ToString(places, CultureInfo.InvariantCulture)
                );

                if (c.Input.IsNone)
                {
                    break;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (c.Input.Number > 0.0)
                {
                    error = c.Input.Number;
                    break;
                }

                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
            }

            c.Remember(ClipItErrorKey, error);
            List<GeoPoint2> outline = ClipItOutline(c, edge, error);

            if (outline.Count < 3)
            {
                c.Write(CadTexts.Get("cmd.clip-it.invalid-clipping-boundary"));
                yield break;
            }

            if (target is DxfRasterImage image)
            {
                ClipImageBy(c, image, outline);
                yield break;
            }

            if (!new GeoPolygon2(outline).IsSimple(c.Session.Tolerance))
            {
                c.Write(CadTexts.Get("cmd.clip-it.invalid-bounding-entity-cannot-self-intersect"));
                yield break;
            }

            string handle = target.Handle;
            c.Apply(Reshaped(new[] { handle }), s =>
            {
                var reference = (DxfBlockReference)s.Document.FindEntity(handle);
                reference.ClipToBy(outline, GeoTransform3.Identity, s.Document.XrefBaseOf(reference));
            });
        }

        // A thousandth of the outline's size, to two figures: what AutoCAD takes from the pixel of the view.
        private static double ClipItDefaultError(DxfEntity edge)
        {
            double size;

            try
            {
                GeoAabb3 box = edge.GeometricExtents;
                size = box.IsEmpty ? 0.0 : Math.Max(box.Max.X - box.Min.X, box.Max.Y - box.Min.Y) / 1000.0;
            }
            catch (InvalidOperationException)
            {
                size = 0.0;
            }

            if (!(size > 0.0))
            {
                return 1.0;
            }

            double unit = Math.Pow(10.0, Math.Floor(Math.Log10(size)) - 1.0);
            return Math.Round(size / unit) * unit;
        }

        private static void ClipImageBy(CadCommandContext c, DxfRasterImage image, List<GeoPoint2> outline)
        {
            GeoTransform3 toPixels;

            try
            {
                toPixels = image.PixelToModelTransform.Inverse(c.Session.Tolerance);
            }
            catch (InvalidOperationException)
            {
                c.Write(CadTexts.Get("cmd.clip-it.invalid-clipping-boundary"));
                return;
            }

            List<GeoPoint2> pixels = ClipPolygonToImage(
                outline
                    .Select(p => toPixels.Transform(new GeoPoint3(p.X, p.Y, 0.0)))
                    .Select(p => new GeoPoint2(p.X, p.Y))
                    .ToList(),
                image.ImageWidth,
                image.ImageHeight
            );

            if (pixels.Count < 3)
            {
                c.Write(CadTexts.Get("cmd.clip-it.invalid-clipping-boundary"));
                return;
            }

            pixels.Add(pixels[0]);
            string handle = image.Handle;
            c.Apply(new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Clip boundary") }, s => // not translated: the name of an edit, read by programs
            {
                var clipped = (DxfRasterImage)s.Document.FindEntity(handle);
                clipped.SetClipBoundary(DxfClipBoundaryType.Poly, pixels);
                clipped.IsClipped = true;
            });
        }

        // The corners of a polygon within the error distance of the edge, the last not repeating the first.
        private static List<GeoPoint2> ClipItOutline(CadCommandContext c, DxfEntity edge, double error)
        {
            var points = new List<GeoPoint2>();

            if (edge is DxfCurve curve)
            {
                double first = curve.StartParam;
                double last = curve.EndParam;
                // A polyline's parameter counts its segments; another curve's is cut into 16 pieces.
                bool segments = curve is DxfPolyline || curve is DxfPolyline2d || curve is DxfPolyline3d;
                int pieces = segments ? Math.Max(1, (int)Math.Round(last - first)) : 16;
                GeoPoint3 from = curve.GetPointAtParameter(first);
                points.Add(new GeoPoint2(from.X, from.Y));

                for (int i = 0; i < pieces; i++)
                {
                    double a = first + (last - first) * i / pieces;
                    double b = i == pieces - 1 ? last : first + (last - first) * (i + 1) / pieces;
                    GeoPoint3 to = curve.GetPointAtParameter(b);
                    Halve(curve, a, from, b, to, error, 0, points);
                    from = to;
                }
            }
            else if (TryWordBox(c.Document, edge, out WordBox box))
            {
                points.AddRange(box.Corners(0.0, 0.0));
            }

            double same = c.Session.Tolerance.EqualPoint;
            var outline = new List<GeoPoint2>();

            foreach (GeoPoint2 point in points)
            {
                if (outline.Count == 0 || outline[outline.Count - 1].DistanceTo(point) > same)
                {
                    outline.Add(point);
                }
            }

            if (outline.Count > 1 && outline[outline.Count - 1].DistanceTo(outline[0]) <= same)
            {
                outline.RemoveAt(outline.Count - 1);
            }

            return outline;
        }

        // Adds the points after "from" up to "to", halving the parameters while the curve stands further than the error
        // from the chord.
        private static void Halve(
            DxfCurve curve,
            double a,
            GeoPoint3 from,
            double b,
            GeoPoint3 to,
            double error,
            int depth,
            List<GeoPoint2> points
        )
        {
            double middle = (a + b) / 2.0;
            GeoPoint3 on = curve.GetPointAtParameter(middle);
            var start = new GeoPoint2(from.X, from.Y);
            GeoVector2 chord = new GeoPoint2(to.X, to.Y) - start;
            GeoVector2 off = new GeoPoint2(on.X, on.Y) - start;
            double away = chord.Length > 0.0 ? Math.Abs(chord.X * off.Y - chord.Y * off.X) / chord.Length : off.Length;

            if (away > error && depth < 12)
            {
                Halve(curve, a, from, middle, on, error, depth + 1, points);
                Halve(curve, middle, on, b, to, error, depth + 1, points);
                return;
            }

            points.Add(new GeoPoint2(to.X, to.Y));
        }
    }
}
