using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenCAD2D.Viewer
{
    /// <summary>
    /// A display list made into what WPF draws, once, and drawn at any scale: the items in the order of the list, the lines of
    /// one look that follow one another gathered into one geometry. Its units are drawing units with y down from the upper
    /// left corner of the extents (<see cref="OriginX"/>, <see cref="OriginY"/>), so that coordinates far from the drawing's
    /// origin keep their digits. What depends on the scale, the pens, the dashes and the dense hatches, is made as it is drawn.
    /// </summary>
    internal sealed class ViewerScene
    {
        // The most segments of one geometry: WPF strokes and culls many small geometries better than one of a whole drawing.
        private const int MostSegments = 2000;

        private readonly List<Op> _ops = new List<Op>();
        private readonly Dictionary<DisplayClipRegion, Geometry> _clips = new Dictionary<DisplayClipRegion, Geometry>();
        private readonly Dictionary<uint, SolidColorBrush> _brushes = new Dictionary<uint, SolidColorBrush>();
        private readonly int _background;
        private readonly bool _lineWeights;
        private readonly double _dashFactor;
        private StrokeOp _open;

        /// <summary>
        /// Makes a scene of the whole list or of the items <paramref name="shows"/> takes, laid out from the upper left corner
        /// of <paramref name="view"/> where one is given.
        /// </summary>
        public ViewerScene(
            DisplayList2 list,
            int background,
            bool lineWeights,
            DisplayBox? view = null,
            Func<DisplayItem2, bool> shows = null
        )
            : this(list, background, lineWeights, null, 1.0, view, shows) { }

        // The model space a viewport shows is a scene of its own, without its frozen layers, its patterns at the viewport's factor.
        private ViewerScene(
            DisplayList2 list,
            int background,
            bool lineWeights,
            ISet<string> frozen,
            double dashFactor,
            DisplayBox? view = null,
            Func<DisplayItem2, bool> shows = null
        )
        {
            _background = background;
            _lineWeights = lineWeights;
            _dashFactor = dashFactor;
            DisplayBox extents = list.ExtentsBounds;
            Extents = extents.IsFinite ? extents : DisplayBox.Empty;
            OriginX =
                view != null ? view.Value.MinX
                : Extents.IsEmpty ? 0.0
                : Extents.MinX;
            OriginY =
                view != null ? view.Value.MaxY
                : Extents.IsEmpty ? 0.0
                : Extents.MaxY;
            IReadOnlyList<DisplayItem2> items = list.Items;

            for (int i = 0; i < items.Count; i++)
            {
                DisplayItem2 item = items[i];

                // The words of a linetype are set where its pattern was laid out: a viewport that draws it from the start has none.
                if (shows != null && !shows(item))
                {
                    continue;
                }

                if (
                    !item.IsHiddenBy(frozen)
                    && !(item is DisplayText2 { IsLinetypeText: true } && !ViewportDashes.IsLaidOut(dashFactor))
                )
                {
                    Add(item);
                }
            }

            Close();
        }

        public DisplayBox Extents { get; }

        public double OriginX { get; }

        public double OriginY { get; }

        // A ray has no box. The box of a text is a guess of 0.6 of its height a letter: one outside by it is measured by its
        // letters, as the extents take it, and asked to lie a height of its own further off.
        public static bool IsOutside(DisplayItem2 item, DisplayBox window)
        {
            DisplayBox box = item.Bounds;

            if (item is DisplayRay2 || box.IsEmpty || box.Intersects(window))
            {
                return false;
            }

            return !(item is DisplayText2 text)
                || !CadTextExtents.Of(text).Union(box).Inflate(2.0 * Math.Abs(text.Height)).Intersects(window);
        }

        public static int RgbOf(Color color) => (color.R << 16) | (color.G << 8) | color.B;

        /// <summary>Draws the scene at a scale, in WPF units a drawing unit; rays are drawn as far as <paramref name="visible"/>.</summary>
        public void Draw(DrawingContext context, double scale, DisplayBox visible)
        {
            DisplayClipRegion clip = null;
            int pushed = 0;

            foreach (Op op in _ops)
            {
                if (!ReferenceEquals(op.Clip, clip))
                {
                    for (; pushed > 0; pushed--)
                    {
                        context.Pop();
                    }

                    for (clip = op.Clip; clip != null; clip = clip.Parent)
                    {
                        context.PushClip(_clips[clip]);
                        pushed++;
                    }

                    clip = op.Clip;
                }

                op.Draw(context, scale, visible);
            }

            for (; pushed > 0; pushed--)
            {
                context.Pop();
            }
        }

        private Point At(double x, double y) => new Point(x - OriginX, OriginY - y);

        private SolidColorBrush Brush(int rgb, byte alpha = 255)
        {
            uint key = ((uint)alpha << 24) | (uint)rgb;

            if (!_brushes.TryGetValue(key, out SolidColorBrush brush))
            {
                brush = new SolidColorBrush(Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
                brush.Freeze();
                _brushes[key] = brush;
            }

            return brush;
        }

        // The colour an item is drawn in: its own, turned to show on the ground.
        private SolidColorBrush BrushOf(DisplayItem2 item)
        {
            DisplayStyle style = item.Style;

            if (style == null)
            {
                return Brush(DisplayRules.Visible(0xFFFFFF, _background));
            }

            int rgb =
                style.Underlay != null
                    ? style.Underlay.Apply(style.Rgb, _background)
                    : DisplayRules.Visible(style.Rgb, _background);
            return Brush(rgb, style.Alpha);
        }

        private double PixelsOf(DisplayItem2 item) =>
            _lineWeights && item.Style != null ? DisplayRules.LineweightPixels(item.Style.LineWeight, 1.0) : 1.0;

        private void Push(Op op, DisplayClipRegion clip)
        {
            Close();
            op.Clip = Known(clip);
            _ops.Add(op);
        }

        private DisplayClipRegion Known(DisplayClipRegion clip)
        {
            for (DisplayClipRegion region = clip; region != null; region = region.Parent)
            {
                if (!_clips.ContainsKey(region))
                {
                    _clips[region] = Rings(new[] { region.Ring });
                }
            }

            return clip;
        }

        private void Close()
        {
            _open?.Freeze();
            _open = null;
        }

        // The gathering of lines of a look; the one open is gone on with where it is of the same look and not full.
        private StrokeOp Lines(DisplayItem2 item, double[] dashes, double dashScale, double phase, bool round = false)
        {
            SolidColorBrush brush = BrushOf(item);
            double pixels = PixelsOf(item);
            DisplayClipRegion clip = item.BlockClip;

            if (
                _open != null
                && _open.Segments < MostSegments
                && ReferenceEquals(_open.Brush, brush)
                && ReferenceEquals(_open.Clip, clip)
                && ReferenceEquals(_open.Dashes, dashes)
                && _open.Pixels == pixels
                && _open.DashScale == dashScale
                && _open.Phase == phase
                && _open.Round == round
            )
            {
                return _open;
            }

            var made = new StrokeOp(brush, pixels, dashes, dashScale, phase, round);
            Push(made, clip);
            _open = made;
            return made;
        }

        private void Add(DisplayItem2 item)
        {
            switch (item)
            {
                case DisplayPolyline2 chain when chain.Count == 1:
                    var dot = new DotsOp(BrushOf(item), 3.0, true);
                    dot.Points.Add(At(chain.VertexX(0), chain.VertexY(0)));
                    Push(dot, item.BlockClip);
                    break;
                case DisplayPolyline2 chain:
                    AddCurve(chain);
                    break;
                case DisplayArc2 arc:
                    if (arc.Radius > 0.0 && !double.IsInfinity(arc.Radius))
                    {
                        AddCurve(arc);
                    }

                    break;
                case DisplaySegments2 segments:
                    AddSegments(segments);
                    break;
                case DisplayRay2 ray:
                    ViewportDashLayout laid =
                        item.Style == null ? default : ViewportDashes.Of(item, item.Style, _dashFactor);
                    Push(new RayOp(this, ray, BrushOf(item), PixelsOf(item), laid), item.BlockClip);
                    break;
                case DisplayGradient2 gradient:
                    Push(new FillOp(Rings(gradient.Rings), GradientOf(gradient) ?? BrushOf(item)), item.BlockClip);
                    break;
                case DisplayFill2 area:
                    Brush brush = area.IsMask ? Brush(_background) : BrushOf(item);
                    Push(new FillOp(Rings(area.Rings), brush), item.BlockClip);
                    break;
                case DisplayText2 text:
                    AddText(text);
                    break;
                case DisplayViewport2 viewport:
                    AddViewport(viewport);
                    break;
                case DisplayImage2 picture:
                    AddPicture(picture);
                    break;
            }
        }

        // A line or an arc, dashed as its pattern was laid out on it.
        private void AddCurve(DisplayItem2 item)
        {
            DisplayStyle style = item.Style;
            ViewportDashLayout laid = style == null ? default : ViewportDashes.Of(item, style, _dashFactor);
            double[] dashes = laid.Dashes != null && laid.Dashes.Length > 0 ? laid.Dashes : null;
            var arc = item as DisplayArc2;
            var chain = item as DisplayPolyline2;

            if (dashes == null)
            {
                Trace(Lines(item, null, 1.0, 0.0), arc, chain);
                return;
            }

            double start = laid.ExtendStart;
            double end = laid.ExtendEnd;

            // A pattern that starts with a dot: the dashes between what its ends take, and a dot at each end that has one.
            if (DashEnds.HasDotEnds(dashes, start, end))
            {
                double[] flat = Flat(arc, chain);
                double length = DashPlacement.LengthOf(item);
                double[] between = DashEnds.Between(flat, Math.Abs(start), length - Math.Abs(end));

                if (between != null)
                {
                    Lines(item, dashes, laid.Scale, laid.Phase + Math.Abs(start) / laid.Scale)
                        .Chain(this, between, false);
                }

                var dots = new DotsOp(BrushOf(item), PixelsOf(item), false);

                if (start > 0.0 && flat.Length >= 2)
                {
                    dots.Points.Add(At(flat[0], flat[1]));
                }

                if (end > 0.0 && flat.Length >= 2)
                {
                    dots.Points.Add(At(flat[flat.Length - 2], flat[flat.Length - 1]));
                }

                Push(dots, item.BlockClip);
                return;
            }

            Trace(Lines(item, dashes, laid.Scale, laid.Phase), arc, chain);

            // The stretches at the ends that the layout leaves drawn on, as plain lines on the dashes.
            if (start > 0.0 || end > 0.0)
            {
                double[] flat = Flat(arc, chain);

                foreach (double[] part in new[] { DashEnds.Head(flat, start), DashEnds.Tail(flat, end) })
                {
                    if (part != null)
                    {
                        Lines(item, null, 1.0, 0.0).Chain(this, part, false);
                    }
                }
            }
        }

        private void Trace(StrokeOp lines, DisplayArc2 arc, DisplayPolyline2 chain)
        {
            if (arc != null)
            {
                lines.Arc(this, arc);
            }
            else if (chain.Count == 2 && !chain.Closed)
            {
                lines.Line(At(chain.VertexX(0), chain.VertexY(0)), At(chain.VertexX(1), chain.VertexY(1)));
            }
            else
            {
                IReadOnlyList<double> xy = chain.Xy;
                lines.Chain(this, xy, chain.Closed);
            }
        }

        // The vertices of a line or an arc as X and Y in turn, a closed chain's back to its first.
        private static double[] Flat(DisplayArc2 arc, DisplayPolyline2 chain)
        {
            if (arc != null)
            {
                return arc.Flatten(arc.Radius * 1e-4);
            }

            IReadOnlyList<double> xy = chain.Xy;
            var flat = new double[xy.Count + (chain.Closed ? 2 : 0)];

            for (int i = 0; i < flat.Length; i++)
            {
                flat[i] = xy[i % xy.Count];
            }

            return flat;
        }

        private void AddSegments(DisplaySegments2 segments)
        {
            IReadOnlyList<double> xy = segments.Xy;
            DisplayStyle style = segments.Style;
            var dots = new DotsOp(BrushOf(segments), 1.0, false);
            var lines = new StrokeOp(BrushOf(segments), PixelsOf(segments), style?.Dashes, _dashFactor, 0.0, false);

            for (int i = 0; i + 3 < xy.Count; i += 4)
            {
                // A dot of a pattern is a segment whose two ends are the same point.
                if (xy[i] == xy[i + 2] && xy[i + 1] == xy[i + 3])
                {
                    dots.Points.Add(At(xy[i], xy[i + 1]));
                }
                else
                {
                    lines.Line(At(xy[i], xy[i + 1]), At(xy[i + 2], xy[i + 3]));
                }
            }

            lines.Freeze();
            Geometry loops = segments.Rings.Count > 0 ? Rings(segments.Rings) : null;
            Push(new HatchOp(this, segments, loops, lines, dots), segments.BlockClip);
        }

        private Geometry Rings(IReadOnlyList<double[]> rings)
        {
            var geometry = new StreamGeometry { FillRule = FillRule.EvenOdd };

            using (StreamGeometryContext context = geometry.Open())
            {
                foreach (double[] ring in rings)
                {
                    if (ring.Length < 6)
                    {
                        continue;
                    }

                    context.BeginFigure(At(ring[0], ring[1]), true, true);

                    for (int i = 2; i + 1 < ring.Length; i += 2)
                    {
                        context.LineTo(At(ring[i], ring[i + 1]), true, false);
                    }
                }
            }

            geometry.Freeze();
            return geometry;
        }

        private Brush GradientOf(DisplayGradient2 gradient)
        {
            DisplayBox box = gradient.Bounds;

            if (box.IsEmpty || (box.Width <= 1E-12 && box.Height <= 1E-12))
            {
                return null;
            }

            DisplayRules.GradientFrame(
                gradient,
                box.MinX,
                box.MinY,
                box.MaxX,
                box.MaxY,
                out double cos,
                out double sin,
                out double vx,
                out double vy,
                out double spanU,
                out double spanV,
                out double x,
                out double y
            );

            if (!(spanU > 1E-12) && !(spanV > 1E-12))
            {
                return null;
            }

            GradientRamp ramp = DisplayRules.RampOf(gradient, cos, sin, vx, vy, spanU, spanV);
            var stops = new GradientStopCollection(ramp.Colors.Length);

            for (int i = 0; i < ramp.Colors.Length; i++)
            {
                stops.Add(new GradientStop(Brush(ramp.Colors[i]).Color, ramp.Positions[i]));
            }

            GradientBrush brush = ramp.IsRadial
                ? (GradientBrush)
                    new RadialGradientBrush(stops)
                    {
                        Center = new Point(0.0, 0.0),
                        GradientOrigin = new Point(0.0, 0.0),
                        RadiusX = 1.0,
                        RadiusY = 1.0,
                        // The unit circle laid on the gradient's ellipse, y down.
                        Transform = new MatrixTransform(
                            ramp.M11,
                            -ramp.M21,
                            ramp.M12,
                            -ramp.M22,
                            x + ramp.Dx - OriginX,
                            OriginY - y - ramp.Dy
                        ),
                    }
                : new LinearGradientBrush(stops)
                {
                    StartPoint = At(x + ramp.X0, y + ramp.Y0),
                    EndPoint = At(x + ramp.X1, y + ramp.Y1),
                };
            brush.MappingMode = BrushMappingMode.Absolute;
            brush.Freeze();
            return brush;
        }

        private void AddText(DisplayText2 text)
        {
            if (text.IsQuick)
            {
                Lines(text, null, 1.0, 0.0).Chain(this, DisplayRules.TextCorners(text), true);
                return;
            }

            if (text.IsField)
            {
                Push(new FillOp(Rings(new[] { DisplayRules.TextCorners(text) }), Brush(0x969696, 70)), text.BlockClip);
            }

            if (text.Parts != null)
            {
                foreach (DisplayItem2 part in text.Parts)
                {
                    Add(part);
                }
            }
            else if (text.Strokes != null)
            {
                // The letters of an SHX font as their strokes, never dashed, their ends rounded.
                StrokeOp lines = Lines(text, null, 1.0, 0.0, true);

                foreach (double[] stroke in text.Strokes)
                {
                    if (stroke != null && stroke.Length >= 4)
                    {
                        lines.Chain(this, stroke, false);
                    }
                }
            }
            else
            {
                AddLetters(text);
            }
        }

        // The letters of a text in a font of Windows, from its place, turn, height, width factor, slant and alignment.
        private void AddLetters(DisplayText2 text)
        {
            double height = text.Height;

            if (!(height > 0.0) || double.IsInfinity(height))
            {
                return;
            }

            ViewerFace face = ViewerFonts.Face(text.FontName, text.IsBold, text.IsItalic);
            double unit =
                height * ViewerFonts.EmPerHeight(text.FontName ?? "Arial", text.IsBold, text.IsItalic) / ViewerFonts.Em;
            double oblique = text.Oblique;
            double skew =
                double.IsNaN(oblique) || double.IsInfinity(oblique)
                    ? 0.0
                    : -Math.Tan(Math.Max(-1.5, Math.Min(1.5, oblique)));
            string[] lines = text.Text.Split('\n');
            double step = height * 1.25;
            double shift = DisplayRules.LineShift(text.Vertical, height, -(lines.Length - 1) * step);
            Brush brush = BrushOf(text);
            var made = new DrawingGroup();

            using (DrawingContext context = made.Open())
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    double width = text.Horizontal == 0 ? 0.0 : face.Width(lines[i]) * unit * text.WidthFactor;
                    double x =
                        text.Horizontal == 0 ? 0.0
                        : text.Horizontal == 1 ? -width / 2.0
                        : -width;
                    context.PushTransform(
                        new MatrixTransform(unit * text.WidthFactor, 0.0, unit * skew, unit, x, -shift + i * step)
                    );
                    face.Draw(context, lines[i], brush);
                    context.Pop();
                }
            }

            var place = Matrix.Identity;

            if (text.IsBackward)
            {
                place.Scale(-1.0, 1.0);
            }

            place.Rotate(-text.Rotation * 180.0 / Math.PI);
            Point at = At(text.X, text.Y);
            place.Translate(at.X, at.Y);
            made.Transform = new MatrixTransform(place);
            made.Freeze();
            Push(new LettersOp(made), text.BlockClip);
        }

        private void AddViewport(DisplayViewport2 viewport)
        {
            Geometry outline =
                viewport.Clip != null
                    ? Rings(viewport.Clip.FlattenAll(viewport.Height * 1e-4))
                    : Rings(new[] { DisplayRules.BoxRing(viewport.Bounds) });

            if (viewport.ShowsModel)
            {
                var model = new ViewerScene(
                    viewport.Model,
                    _background,
                    _lineWeights,
                    viewport.FrozenLayers,
                    ViewportDashes.FactorOf(viewport)
                );

                // The model scene's units (y down from its corner) to these: through model space, the viewport and back.
                Affine2 m = viewport.ModelToPaper;
                double x = model.OriginX;
                double y = model.OriginY;
                var place = new MatrixTransform(m.A, -m.B, -m.C, m.D, m.X(x, y) - OriginX, OriginY - m.Y(x, y));
                place.Freeze();
                Push(new ViewportOp(model, viewport, outline, place), viewport.BlockClip);
            }

            // The border of a clipped viewport is its boundary entity, which the drawing draws as itself.
            if (viewport.Clip == null)
            {
                Lines(viewport, null, 1.0, 0.0).Chain(this, DisplayRules.BoxRing(viewport.Bounds), true);
            }
        }

        private void AddPicture(DisplayImage2 picture)
        {
            BitmapSource image = ViewerPictures.Read(picture, RgbOf(BrushOf(picture).Color), _background);

            if (image == null)
            {
                return;
            }

            double x = picture.X;
            double y = picture.Y;
            double ux = picture.Ux;
            double uy = picture.Uy;
            double vx = picture.Vx;
            double vy = picture.Vy;
            Geometry frame = Rings(new[] { new[] { x, y, x + ux, y + uy, x + ux + vx, y + uy + vy, x + vx, y + vy } });
            Geometry outline = frame;

            if (picture.Clip != null)
            {
                outline = new CombinedGeometry(
                    picture.IsClipInverted ? GeometryCombineMode.Exclude : GeometryCombineMode.Intersect,
                    frame,
                    Rings(picture.Clip)
                );
                outline.Freeze();
            }

            // The unit square of the picture, its upper left corner first, laid on the parallelogram.
            Point corner = At(x + vx, y + vy);
            var place = new MatrixTransform(ux, -uy, -vx, vy, corner.X, corner.Y);
            place.Freeze();
            Brush ground = picture.IsTransparent ? null : Brush(_background);
            Push(new PictureOp(image, outline, place, ground), picture.BlockClip);
        }

        private abstract class Op
        {
            public DisplayClipRegion Clip;

            public abstract void Draw(DrawingContext context, double scale, DisplayBox visible);
        }

        // Lays a pattern on a pen: its lengths and its start in drawing units, the zoom that takes them to pixels.
        private static void Dash(Pen pen, double[] dashes, double zoom, double phase, double pixels)
        {
            float[] intervals =
                dashes == null || dashes.Length == 0 ? null : DisplayRules.DashIntervals(dashes, zoom, out _);

            if (intervals == null)
            {
                return;
            }

            // WPF counts dashes in thicknesses of the pen.
            var lengths = new double[intervals.Length];
            double period = 0.0;

            for (int i = 0; i < lengths.Length; i++)
            {
                lengths[i] = intervals[i] / pixels;
                period += lengths[i];
            }

            pen.DashStyle = new DashStyle(lengths, phase * zoom / pixels % period);
        }

        private sealed class StrokeOp : Op
        {
            public readonly SolidColorBrush Brush;
            public readonly double Pixels;
            public readonly double[] Dashes;
            public readonly double DashScale;
            public readonly double Phase;
            public readonly bool Round;
            public int Segments;
            private StreamGeometry _geometry = new StreamGeometry();
            private StreamGeometryContext _context;
            private Pen _pen;
            private double _penScale;

            public StrokeOp(
                SolidColorBrush brush,
                double pixels,
                double[] dashes,
                double dashScale,
                double phase,
                bool round
            )
            {
                Brush = brush;
                Pixels = pixels;
                Dashes = dashes != null && dashes.Length > 0 ? dashes : null;
                DashScale = dashScale;
                Phase = phase;
                Round = round;
                _context = _geometry.Open();
            }

            public void Line(Point a, Point b)
            {
                _context.BeginFigure(a, false, false);
                _context.LineTo(b, true, false);
                Segments++;
            }

            public void Chain(ViewerScene scene, IReadOnlyList<double> xy, bool closed)
            {
                if (xy.Count < 4)
                {
                    return;
                }

                _context.BeginFigure(scene.At(xy[0], xy[1]), false, closed);

                for (int i = 2; i + 1 < xy.Count; i += 2)
                {
                    _context.LineTo(scene.At(xy[i], xy[i + 1]), true, false);
                    Segments++;
                }
            }

            public void Arc(ViewerScene scene, DisplayArc2 arc)
            {
                double r = arc.Radius;
                var size = new Size(r, r);
                SweepDirection way = arc.Sweep < 0.0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;

                Point On(double angle)
                {
                    arc.PointAt(angle, out double x, out double y);
                    return scene.At(x, y);
                }

                _context.BeginFigure(On(arc.Start), false, false);

                // A whole circle as two halves: an arc from a point to itself is nothing.
                if (arc.IsCircle)
                {
                    _context.ArcTo(On(arc.Start + Math.PI), size, 0.0, false, way, true, true);
                    _context.ArcTo(On(arc.Start), size, 0.0, false, way, true, true);
                }
                else
                {
                    bool large = Math.Abs(arc.Sweep) > Math.PI;
                    _context.ArcTo(On(arc.Start + arc.Sweep), size, 0.0, large, way, true, false);
                }

                Segments += 8;
            }

            public void Freeze()
            {
                ((IDisposable)_context).Dispose();
                _context = null;
                _geometry.Freeze();
            }

            public Pen PenAt(double scale)
            {
                if (_pen != null && _penScale == scale)
                {
                    return _pen;
                }

                var pen = new Pen(Brush, Pixels / scale)
                {
                    StartLineCap = Round ? PenLineCap.Round : PenLineCap.Flat,
                    EndLineCap = Round ? PenLineCap.Round : PenLineCap.Flat,
                    DashCap = PenLineCap.Flat,
                    LineJoin = Round ? PenLineJoin.Round : PenLineJoin.Miter,
                    MiterLimit = 4.0,
                };

                Dash(pen, Dashes, scale * DashScale, Phase, Pixels);
                pen.Freeze();
                _pen = pen;
                _penScale = scale;
                return pen;
            }

            public override void Draw(DrawingContext context, double scale, DisplayBox visible) =>
                context.DrawGeometry(null, PenAt(scale), _geometry);
        }

        private sealed class FillOp : Op
        {
            private readonly Geometry _area;
            private readonly Brush _brush;

            public FillOp(Geometry area, Brush brush)
            {
                _area = area;
                _brush = brush;
            }

            public override void Draw(DrawingContext context, double scale, DisplayBox visible) =>
                context.DrawGeometry(_brush, null, _area);
        }

        // Points drawn a number of pixels across whatever the scale: a point, or the dots of a pattern.
        private sealed class DotsOp : Op
        {
            public readonly List<Point> Points = new List<Point>();
            private readonly Brush _brush;
            private readonly double _pixels;
            private readonly bool _round;

            public DotsOp(Brush brush, double pixels, bool round)
            {
                _brush = brush;
                _pixels = pixels;
                _round = round;
            }

            public override void Draw(DrawingContext context, double scale, DisplayBox visible)
            {
                double half = _pixels / scale / 2.0;

                foreach (Point p in Points)
                {
                    if (_round)
                    {
                        context.DrawEllipse(_brush, null, p, half, half);
                    }
                    else
                    {
                        context.DrawRectangle(_brush, null, new Rect(p.X - half, p.Y - half, 2.0 * half, 2.0 * half));
                    }
                }
            }
        }

        // The lines of a hatch, or its loops filled where the lines come closer than 2 pixels.
        private sealed class HatchOp : Op
        {
            private readonly ViewerScene _scene;
            private readonly DisplaySegments2 _segments;
            private readonly Geometry _loops;
            private readonly StrokeOp _lines;
            private readonly DotsOp _dots;

            public HatchOp(ViewerScene scene, DisplaySegments2 segments, Geometry loops, StrokeOp lines, DotsOp dots)
            {
                _scene = scene;
                _segments = segments;
                _loops = loops;
                _lines = lines;
                _dots = dots;
            }

            public override void Draw(DrawingContext context, double scale, DisplayBox visible)
            {
                if (DisplayRules.IsDenseHatch(_segments, scale, _lines.Pixels, out double bare))
                {
                    Color color = _lines.Brush.Color;
                    int alpha = (int)Math.Round(color.A * (1.0 - bare));
                    context.DrawGeometry(_scene.Brush(RgbOf(color), (byte)alpha), null, _loops);
                    return;
                }

                _lines.Draw(context, scale, visible);
                _dots.Draw(context, scale, visible);
            }
        }

        // A ray or a line without end, drawn as far as what is seen.
        private sealed class RayOp : Op
        {
            private readonly ViewerScene _scene;
            private readonly DisplayRay2 _ray;
            private readonly Brush _brush;
            private readonly double _pixels;
            private readonly ViewportDashLayout _laid;

            public RayOp(ViewerScene scene, DisplayRay2 ray, Brush brush, double pixels, ViewportDashLayout laid)
            {
                _scene = scene;
                _ray = ray;
                _brush = brush;
                _pixels = pixels;
                _laid = laid;
            }

            public override void Draw(DrawingContext context, double scale, DisplayBox visible)
            {
                if (
                    visible.IsFinite
                    && _ray.TryClip(visible, out double x0, out double y0, out double x1, out double y1)
                )
                {
                    var pen = new Pen(_brush, _pixels / scale) { DashCap = PenLineCap.Flat };

                    // The pattern starts at the line's own point, so that it stays where it is as the view is moved.
                    double along = (x0 - _ray.X) * _ray.Dx + (y0 - _ray.Y) * _ray.Dy;

                    if (_laid.Scale > 0.0)
                    {
                        Dash(pen, _laid.Dashes, scale * _laid.Scale, along / _laid.Scale, _pixels);
                    }

                    context.DrawLine(pen, _scene.At(x0, y0), _scene.At(x1, y1));
                }
            }
        }

        private sealed class LettersOp : Op
        {
            private readonly Drawing _letters;

            public LettersOp(Drawing letters) => _letters = letters;

            public override void Draw(DrawingContext context, double scale, DisplayBox visible) =>
                context.DrawDrawing(_letters);
        }

        private sealed class PictureOp : Op
        {
            private readonly ImageSource _image;
            private readonly Geometry _outline;
            private readonly Transform _place;
            private readonly Brush _ground;

            public PictureOp(ImageSource image, Geometry outline, Transform place, Brush ground)
            {
                _image = image;
                _outline = outline;
                _place = place;
                _ground = ground;
            }

            public override void Draw(DrawingContext context, double scale, DisplayBox visible)
            {
                context.PushClip(_outline);

                // Where the image's transparency is off it hides what is under it.
                if (_ground != null)
                {
                    context.DrawGeometry(_ground, null, _outline);
                }

                context.PushTransform(_place);
                context.DrawImage(_image, new Rect(0.0, 0.0, 1.0, 1.0));
                context.Pop();
                context.Pop();
            }
        }

        private sealed class ViewportOp : Op
        {
            private readonly ViewerScene _model;
            private readonly DisplayViewport2 _viewport;
            private readonly Geometry _outline;
            private readonly Transform _place;

            public ViewportOp(ViewerScene model, DisplayViewport2 viewport, Geometry outline, Transform place)
            {
                _model = model;
                _viewport = viewport;
                _outline = outline;
                _place = place;
            }

            public override void Draw(DrawingContext context, double scale, DisplayBox visible)
            {
                context.PushClip(_outline);
                context.PushTransform(_place);
                _model.Draw(context, scale * _viewport.Scale, _viewport.ModelReach);
                context.Pop();
                context.Pop();
            }
        }
    }
}
