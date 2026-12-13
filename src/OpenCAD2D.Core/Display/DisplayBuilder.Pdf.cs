using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The PDF underlays of a drawing, drawn as AutoCAD 2021 shows them: the page's lines, fills, words and pictures, then the frame.</summary>
    internal sealed partial class DisplayBuilder
    {
        /// <summary>Where the page's points go: the page's inches (a point is 1/72 of an inch, or the page's user unit) through the underlay's transform and the block it stands in.</summary>
        private sealed class PdfPlacement
        {
            private readonly Affine2 _m;
            private readonly double _ox;
            private readonly double _oy;
            private readonly double _ax;
            private readonly double _ay;
            private readonly double _bx;
            private readonly double _by;

            public PdfPlacement(DxfPdfUnderlay underlay, Affine2 m, double inchesPerPoint)
            {
                _m = m;
                GeoTransform3 t = underlay.Transform;
                GeoPoint3 o = t.Transform(new GeoPoint3(0.0, 0.0, 0.0));
                GeoPoint3 ex = t.Transform(new GeoPoint3(1.0, 0.0, 0.0));
                GeoPoint3 ey = t.Transform(new GeoPoint3(0.0, 1.0, 0.0));
                _ox = o.X;
                _oy = o.Y;
                _ax = ex.X - o.X;
                _ay = ex.Y - o.Y;
                _bx = ey.X - o.X;
                _by = ey.Y - o.Y;
                InchesPerPoint = inchesPerPoint;
                Unit = Math.Sqrt(_ax * _ax + _ay * _ay) * inchesPerPoint * m.Scale;
            }

            /// <summary>Gets how many inches a point of the page is.</summary>
            public double InchesPerPoint { get; }

            /// <summary>
            /// Gets how many drawing units a point of the page is: the underlay's X scale times the enclosing block's
            /// <see cref="Affine2.Scale"/> (the square root of its absolute determinant, used under non-uniform block scales).
            /// </summary>
            public double Unit { get; }

            /// <summary>The X of a place given in inches from the page's corner.</summary>
            public double XInches(double x, double y) => _m.X(_ox + _ax * x + _bx * y, _oy + _ay * x + _by * y);

            /// <summary>The Y of a place given in inches from the page's corner.</summary>
            public double YInches(double x, double y) => _m.Y(_ox + _ax * x + _bx * y, _oy + _ay * x + _by * y);

            /// <summary>The X of a place given in points of the page.</summary>
            public double X(double x, double y) => XInches(x * InchesPerPoint, y * InchesPerPoint);

            /// <summary>The Y of a place given in points of the page.</summary>
            public double Y(double x, double y) => YInches(x * InchesPerPoint, y * InchesPerPoint);

            /// <summary>The ring of some points, as x and y in turn.</summary>
            public double[] Ring(double[] points)
            {
                var ring = new double[points.Length];

                for (int i = 0; i + 1 < points.Length; i += 2)
                {
                    ring[i] = X(points[i], points[i + 1]);
                    ring[i + 1] = Y(points[i], points[i + 1]);
                }

                return ring;
            }
        }

        /// <summary>
        /// A PDF underlay: the lines, fills, words and pictures of its page at its place, scale and turn, clipped by its boundary,
        /// the layers of the PDF that are on, in the colours its fade, contrast, monochrome and background adjusting make; then its
        /// frame (the boundary, or the page's rectangle) where PDFFRAME shows frames. An underlay whose file is not found, whose
        /// page the file has not, which cannot be read or is switched off (Show underlay off, or unloaded) is drawn as its frame
        /// alone, whatever PDFFRAME says; one not found has its file's name written in its corner, as AutoCAD shows it.
        /// </summary>
        private void DrawPdf(
            DxfPdfUnderlay underlay,
            Frame frame,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName
        )
        {
            DxfPdfDefinition definition = underlay.Definition;
            string saved = definition?.SourceFileName ?? string.Empty;
            bool shown = definition != null && underlay.IsOn && definition.IsLoaded;

            string found = null;
            PdfDocument pdf = null;
            PdfPage page = null;
            PdfScene scene = null;

            if (shown)
            {
                page = CadPdfCache.PageOf(_document, Folder, definition, out pdf, out int number, out found);

                if (page != null)
                {
                    scene = pdf.Scene(number);
                }
            }

            double inchesPerPoint = page == null ? 1.0 / 72.0 : page.UserUnit / 72.0;
            double widthPoints = page == null ? 72.0 : page.Width;
            double heightPoints = page == null ? 72.0 : page.Height;
            var placement = new PdfPlacement(underlay, frame.Matrix, inchesPerPoint);
            DisplayClipRegion root = RootClip(underlay, placement, widthPoints, heightPoints, list.CurrentClip);

            if (scene != null)
            {
                DrawPdfScene(underlay, pdf, scene, placement, root, list, handle, layerName);
            }

            int frames = _document?.PdfFrame ?? 1;

            if (frames == 0 && scene != null)
            {
                return;
            }

            int framesFrom = list.Items.Count;
            double[] ring = FrameRing(underlay, placement, widthPoints, heightPoints);

            if (ring.Length >= 6)
            {
                var frameItem = new DisplayPolyline2(ring, true, style, handle, layerName);

                if (root != null)
                {
                    frameItem.PdfClipFrame = root;
                }

                list.Add(frameItem);
            }

            if (scene == null && shown && found == null && saved.Length > 0 && ring.Length >= 6)
            {
                // Reuse AddCornerLabel; use exact edge vectors for a 4-corner frame and the bounding box for polygonal clips.
                double x,
                    y,
                    ux,
                    uy,
                    vx,
                    vy;

                if (ring.Length == 8)
                {
                    x = ring[0];
                    y = ring[1];
                    ux = ring[2] - ring[0];
                    uy = ring[3] - ring[1];
                    vx = ring[6] - ring[0];
                    vy = ring[7] - ring[1];
                }
                else
                {
                    DisplayBox box = DisplayBox.Empty;

                    for (int i = 0; i + 1 < ring.Length; i += 2)
                    {
                        box = box.Add(ring[i], ring[i + 1]);
                    }

                    x = box.MinX;
                    y = box.MinY;
                    ux = box.Width;
                    uy = 0.0;
                    vx = 0.0;
                    vy = box.Height;
                }

                AddCornerLabel(saved, x, y, ux, uy, vx, vy, list, style, handle, layerName);
            }

            // PDFFRAME 2 shows the frame and leaves it out of a plot; a frame (and missing-file label) for an underlay not drawn is left off a plot too.
            if (frames != 1 || scene == null)
            {
                for (int k = framesFrom; k < list.Items.Count; k++)
                {
                    list.Items[k].IsNotPlotted = true;
                }
            }
        }

        /// <summary>The ring of the underlay's frame in drawing units: its boundary where it is clipped by one, else the page's rectangle; four corners from the lower left, or the corners of a polygon.</summary>
        private static double[] FrameRing(
            DxfPdfUnderlay underlay,
            PdfPlacement placement,
            double widthPoints,
            double heightPoints
        )
        {
            IReadOnlyList<GeoPoint2> boundary = underlay.IsClipped ? underlay.GetClipBoundary() : null;
            double w = widthPoints * placement.InchesPerPoint;
            double h = heightPoints * placement.InchesPerPoint;

            if (boundary == null || boundary.Count < 2)
            {
                return new[]
                {
                    placement.XInches(0.0, 0.0),
                    placement.YInches(0.0, 0.0),
                    placement.XInches(w, 0.0),
                    placement.YInches(w, 0.0),
                    placement.XInches(w, h),
                    placement.YInches(w, h),
                    placement.XInches(0.0, h),
                    placement.YInches(0.0, h),
                };
            }

            List<GeoPoint2> corners = Corners(boundary);
            var ring = new double[2 * corners.Count];

            for (int i = 0; i < corners.Count; i++)
            {
                ring[2 * i] = placement.XInches(corners[i].X, corners[i].Y);
                ring[2 * i + 1] = placement.YInches(corners[i].X, corners[i].Y);
            }

            return ring;
        }

        /// <summary>The corners of a boundary: those of a polygon, the four of a rectangle given by two.</summary>
        private static List<GeoPoint2> Corners(IReadOnlyList<GeoPoint2> boundary)
        {
            if (boundary.Count != 2)
            {
                return new List<GeoPoint2>(boundary);
            }

            double x0 = Math.Min(boundary[0].X, boundary[1].X);
            double x1 = Math.Max(boundary[0].X, boundary[1].X);
            double y0 = Math.Min(boundary[0].Y, boundary[1].Y);
            double y1 = Math.Max(boundary[0].Y, boundary[1].Y);
            return new List<GeoPoint2>
            {
                new GeoPoint2(x0, y0),
                new GeoPoint2(x1, y0),
                new GeoPoint2(x1, y1),
                new GeoPoint2(x0, y1),
            };
        }

        /// <summary>The region an underlay's boundary lets through (PDFCLIP); null where it is not clipped. Inverted, a ring round the page that goes in to the boundary by a slit, as XCLIP keeps one.</summary>
        private static DisplayClipRegion RootClip(
            DxfPdfUnderlay underlay,
            PdfPlacement placement,
            double widthPoints,
            double heightPoints,
            DisplayClipRegion parent
        )
        {
            if (!underlay.IsClipped || !underlay.HasClipBoundary)
            {
                return null;
            }

            double[] ring = FrameRing(underlay, placement, widthPoints, heightPoints);

            if (ring.Length < 6)
            {
                return null;
            }

            if (underlay.IsClipInverted)
            {
                double w = widthPoints * placement.InchesPerPoint;
                double h = heightPoints * placement.InchesPerPoint;
                DisplayBox bounds = DisplayBox
                    .Empty.Add(placement.XInches(0.0, 0.0), placement.YInches(0.0, 0.0))
                    .Add(placement.XInches(w, 0.0), placement.YInches(w, 0.0))
                    .Add(placement.XInches(w, h), placement.YInches(w, h))
                    .Add(placement.XInches(0.0, h), placement.YInches(0.0, h));

                for (int i = 0; i + 1 < ring.Length; i += 2)
                {
                    bounds = bounds.Add(ring[i], ring[i + 1]);
                }

                double pad = Math.Max(Math.Max(bounds.Width, bounds.Height), 1.0);
                bounds = bounds.Inflate(pad);
                double[] outer =
                {
                    bounds.MinX,
                    bounds.MinY,
                    bounds.MaxX,
                    bounds.MinY,
                    bounds.MaxX,
                    bounds.MaxY,
                    bounds.MinX,
                    bounds.MaxY,
                };
                var slit = new List<double>(outer);
                slit.Add(outer[0]);
                slit.Add(outer[1]);
                slit.AddRange(ring);
                slit.Add(ring[0]);
                slit.Add(ring[1]);
                ring = slit.ToArray();
            }

            return new DisplayClipRegion(new DisplayClip2(ring, new double[ring.Length / 2]), parent);
        }

        private void DrawPdfScene(
            DxfPdfUnderlay underlay,
            PdfDocument pdf,
            PdfScene scene,
            PdfPlacement placement,
            DisplayClipRegion root,
            DisplayList2 list,
            string handle,
            string layerName
        )
        {
            var look = new DisplayUnderlayLook(
                underlay.Fade,
                underlay.Contrast,
                underlay.Monochrome,
                underlay.AdjustColorForBackground
            );
            Dictionary<string, bool> overrides = CadPdfLayers.Overrides(underlay);
            var byId = new Dictionary<int, PdfLayer>();

            foreach (PdfLayer layer in pdf.Layers)
            {
                byId[layer.Id] = layer;
            }

            Func<int, bool> isOn = id =>
                !byId.TryGetValue(id, out PdfLayer layer) || CadPdfLayers.IsOn(layer, overrides);
            var styles = new Dictionary<PdfStyleKey, DisplayStyle>();
            var regions = new Dictionary<PdfClipKey, DisplayClipRegion>();
            var chain = new List<PdfClip>();

            foreach (PdfItem item in scene.Items)
            {
                if (item.Oc != null && !item.Oc.IsShown(isOn))
                {
                    continue;
                }

                DisplayBox box = PageBox(item);

                if (box.IsEmpty)
                {
                    continue;
                }

                // The clips the item stands in, outermost first; a rectangle it lies wholly inside clips nothing, one it lies wholly outside hides it.
                chain.Clear();
                bool hidden = false;

                for (PdfClip clip = item.Clip; clip != null; clip = clip.Parent)
                {
                    if (clip.IsBox)
                    {
                        if (
                            box.MaxX < clip.MinX
                            || box.MinX > clip.MaxX
                            || box.MaxY < clip.MinY
                            || box.MinY > clip.MaxY
                        )
                        {
                            hidden = true;
                            break;
                        }

                        if (
                            box.MinX >= clip.MinX
                            && box.MaxX <= clip.MaxX
                            && box.MinY >= clip.MinY
                            && box.MaxY <= clip.MaxY
                        )
                        {
                            continue;
                        }
                    }

                    chain.Add(clip);
                }

                if (hidden)
                {
                    continue;
                }

                DisplayClipRegion region = root ?? list.CurrentClip;

                for (int c = chain.Count - 1; c >= 0; c--)
                {
                    PdfClip clip = chain[c];
                    var clipKey = new PdfClipKey(clip, region);

                    if (!regions.TryGetValue(clipKey, out DisplayClipRegion made))
                    {
                        double[] ring = placement.Ring(clip.Ring);
                        made =
                            ring.Length >= 6
                                ? new DisplayClipRegion(new DisplayClip2(ring, new double[ring.Length / 2]), region)
                                : region;
                        regions[clipKey] = made;
                    }

                    region = made;
                }

                int before = list.Count;
                DisplayClipRegion beforeClip = region != null ? list.PushClipRegion(region) : null;

                try
                {
                    AddPdfItem(item, placement, look, styles, list, handle, layerName, underlay);
                }
                finally
                {
                    if (region != null)
                    {
                        list.PopClip(beforeClip);
                    }
                }

                // The snaps take the lines of a PDF (End, Mid, Int of its strokes) while PDFOSNAP is on; its filled shapes
                // and letters give none, and with PDFOSNAP off nothing does.
                bool snaps = (_document?.PdfOsnap ?? true) && !(item is PdfFill) && !(item is PdfWords);

                if (!snaps)
                {
                    for (int k = before; k < list.Count; k++)
                    {
                        list.Items[k].IsFrameInside = true;
                    }
                }
            }
        }

        /// <summary>The box of an item in page points.</summary>
        private static DisplayBox PageBox(PdfItem item)
        {
            DisplayBox box = DisplayBox.Empty;

            switch (item)
            {
                case PdfStroke stroke:
                    foreach (double[] line in stroke.Lines)
                    {
                        box = Grow(box, line);
                    }

                    break;
                case PdfFill fill:
                    foreach (double[] ring in fill.Rings)
                    {
                        box = Grow(box, ring);
                    }

                    break;
                case PdfWords words:
                    double reach = Math.Max(words.Width, words.Height);
                    box = box.Add(words.X - reach, words.Y - reach).Add(words.X + reach, words.Y + reach);
                    break;
                case PdfPicture picture:
                    double[] m = picture.Matrix;
                    box = box.Add(m[4], m[5])
                        .Add(m[4] + m[0], m[5] + m[1])
                        .Add(m[4] + m[2], m[5] + m[3])
                        .Add(m[4] + m[0] + m[2], m[5] + m[1] + m[3]);
                    break;
            }

            return box;
        }

        private static DisplayBox Grow(DisplayBox box, double[] points)
        {
            for (int i = 0; i + 1 < points.Length; i += 2)
            {
                box = box.Add(points[i], points[i + 1]);
            }

            return box;
        }

        private readonly struct PdfClipKey : IEquatable<PdfClipKey>
        {
            private readonly PdfClip _clip;
            private readonly DisplayClipRegion _parent;

            public PdfClipKey(PdfClip clip, DisplayClipRegion parent)
            {
                _clip = clip;
                _parent = parent;
            }

            public bool Equals(PdfClipKey other) =>
                ReferenceEquals(_clip, other._clip) && ReferenceEquals(_parent, other._parent);

            public override bool Equals(object obj) => obj is PdfClipKey other && Equals(other);

            public override int GetHashCode() =>
                (RuntimeHelpers.GetHashCode(_clip) * 397) ^ RuntimeHelpers.GetHashCode(_parent);
        }

        private readonly struct PdfStyleKey : IEquatable<PdfStyleKey>
        {
            private readonly int _rgb;
            private readonly long _weight;
            private readonly double[] _dashes;
            private readonly long _phase;
            private readonly int _hash;

            public PdfStyleKey(int rgb, double lineWeight, double[] dashes, double phase)
            {
                _rgb = rgb;
                _weight = BitConverter.DoubleToInt64Bits(lineWeight);
                _dashes = dashes;
                _phase = dashes != null ? BitConverter.DoubleToInt64Bits(phase) : 0L;

                int hash = (_rgb * 397) ^ _weight.GetHashCode();

                if (dashes != null)
                {
                    hash = (hash * 397) ^ dashes.Length;

                    for (int i = 0; i < dashes.Length; i++)
                    {
                        hash = (hash * 397) ^ BitConverter.DoubleToInt64Bits(dashes[i]).GetHashCode();
                    }

                    hash = (hash * 397) ^ _phase.GetHashCode();
                }

                _hash = hash;
            }

            public bool Equals(PdfStyleKey other)
            {
                if (_rgb != other._rgb || _weight != other._weight || _phase != other._phase)
                {
                    return false;
                }

                if (ReferenceEquals(_dashes, other._dashes))
                {
                    return true;
                }

                if (_dashes == null || other._dashes == null || _dashes.Length != other._dashes.Length)
                {
                    return false;
                }

                for (int i = 0; i < _dashes.Length; i++)
                {
                    if (BitConverter.DoubleToInt64Bits(_dashes[i]) != BitConverter.DoubleToInt64Bits(other._dashes[i]))
                    {
                        return false;
                    }
                }

                return true;
            }

            public override bool Equals(object obj) => obj is PdfStyleKey other && Equals(other);

            public override int GetHashCode() => _hash;
        }

        private static DisplayStyle PdfStyle(
            Dictionary<PdfStyleKey, DisplayStyle> styles,
            DisplayUnderlayLook look,
            int rgb,
            double lineWeight,
            double[] dashes,
            double phase
        )
        {
            var key = new PdfStyleKey(rgb, lineWeight, dashes, phase);

            if (!styles.TryGetValue(key, out DisplayStyle style))
            {
                style =
                    dashes == null
                        ? new DisplayStyle(rgb, lineWeight, null)
                        : new DisplayStyle(rgb, lineWeight, dashes, phase);
                style.Underlay = look.IsPlain ? null : look;
                styles[key] = style;
            }

            return style;
        }

        private void AddPdfItem(
            PdfItem item,
            PdfPlacement placement,
            DisplayUnderlayLook look,
            Dictionary<PdfStyleKey, DisplayStyle> styles,
            DisplayList2 list,
            string handle,
            string layerName,
            DxfPdfUnderlay underlay
        )
        {
            switch (item)
            {
                case PdfStroke stroke:
                {
                    double[] dashes = null;
                    double unit = placement.Unit;

                    if (stroke.Dash != null && unit > 0.0 && !double.IsInfinity(unit))
                    {
                        dashes = new double[stroke.Dash.Length % 2 == 1 ? stroke.Dash.Length * 2 : stroke.Dash.Length];

                        for (int i = 0; i < dashes.Length; i++)
                        {
                            double d = stroke.Dash[i % stroke.Dash.Length] * unit;

                            if (double.IsNaN(d) || double.IsInfinity(d))
                            {
                                dashes = null;
                                break;
                            }

                            dashes[i] = d;
                        }
                    }

                    double phase = stroke.Phase * unit;

                    if (double.IsNaN(phase) || double.IsInfinity(phase))
                    {
                        phase = 0.0;
                    }

                    DisplayStyle style = PdfStyle(
                        styles,
                        look,
                        stroke.Rgb,
                        Math.Round(stroke.Width * 25.4 / 72.0, 2),
                        dashes,
                        phase
                    );

                    for (int i = 0; i < stroke.Lines.Count; i++)
                    {
                        double[] ring = placement.Ring(stroke.Lines[i]);

                        if (ring.Length >= 4)
                        {
                            list.Add(new DisplayPolyline2(ring, stroke.Closed[i], style, handle, layerName));
                        }
                    }

                    break;
                }
                case PdfFill fill:
                {
                    var rings = new List<double[]>(fill.Rings.Count);

                    foreach (double[] ring in fill.Rings)
                    {
                        rings.Add(placement.Ring(ring));
                    }

                    list.Add(
                        new DisplayFill2(
                            rings,
                            false,
                            PdfStyle(styles, look, fill.Rgb, 0.0, null, 0.0),
                            handle,
                            layerName
                        )
                    );
                    break;
                }
                case PdfWords words:
                {
                    double x0 = placement.X(words.X, words.Y);
                    double y0 = placement.Y(words.X, words.Y);
                    double c = Math.Cos(words.Rotation);
                    double s = Math.Sin(words.Rotation);
                    double ux = placement.X(words.X + c, words.Y + s) - x0;
                    double uy = placement.Y(words.X + c, words.Y + s) - y0;
                    double vx = placement.X(words.X - s, words.Y + c) - x0;
                    double vy = placement.Y(words.X - s, words.Y + c) - y0;
                    double along = Math.Sqrt(ux * ux + uy * uy);
                    double up = Math.Sqrt(vx * vx + vy * vy);

                    if (along > 0.0 && up > 0.0)
                    {
                        double rotation = Orient(
                            new Affine2(ux, uy, vx, vy, 0.0, 0.0),
                            0.0,
                            false,
                            false,
                            out bool backward
                        );

                        list.Add(
                            new DisplayText2(
                                words.Text,
                                x0,
                                y0,
                                words.Height * up,
                                rotation,
                                along / up,
                                0,
                                0,
                                PdfStyle(styles, look, words.Rgb, 0.0, null, 0.0),
                                handle,
                                layerName,
                                words.Family,
                                0.0,
                                backward
                            )
                        );
                    }

                    break;
                }
                case PdfPicture picture:
                {
                    double[] m = picture.Matrix;
                    double x = placement.X(m[4], m[5]);
                    double y = placement.Y(m[4], m[5]);
                    list.Add(
                        new DisplayImage2(
                            x,
                            y,
                            placement.X(m[4] + m[0], m[5] + m[1]) - x,
                            placement.Y(m[4] + m[0], m[5] + m[1]) - y,
                            placement.X(m[4] + m[2], m[5] + m[3]) - x,
                            placement.Y(m[4] + m[2], m[5] + m[3]) - y,
                            null,
                            false,
                            null,
                            string.Empty,
                            PdfStyle(styles, look, 0x808080, 0.0, null, 0.0),
                            handle,
                            layerName
                        )
                        {
                            Picture = picture.Bytes,
                            PictureKey = PdfImages.HasAlpha(picture.Bytes)
                                ? PictureKeyOf(picture.Bytes, PdfImages.AlphaKeyPrefix)
                                : PictureKeyOf(picture.Bytes),
                            IsTransparent = true,
                            Fade = underlay.Fade,
                            IsMonochrome = underlay.Monochrome,
                        }
                    );
                    break;
                }
            }
        }
    }
}
