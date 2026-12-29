using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenCAD2D.Viewer
{
    /// <summary>
    /// A display list made into what WPF draws, once, and drawn at any scale: the items in the order of the list, the lines of
    /// one look that follow one another gathered into one geometry. Its units are <see cref="Unit"/> to a drawing unit, with y
    /// down from <see cref="OriginX"/>, <see cref="OriginY"/>: the upper left corner of the extents, or the middle of the window
    /// a scene is made of, so that coordinates far from the drawing's origin keep their digits. What depends on the scale, the
    /// pens, the dashes and the dense hatches, is made as it is drawn.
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

        // Null for a scene of the whole list, laid out from the corner of its extents.
        private readonly ViewerWindow _window;

        // The bitmaps of the images, read once: those of a scene of a window are the whole scene's. Looked up only.
        private readonly Dictionary<DisplayImage2, BitmapSource> _pictures;

        // WPF sets the dashes of a pen under 0.0025 units thick as if it were that thick (50 pixels for 20 at 1 000 pixels a
        // unit): the units of a scene are fine enough that no pen it is drawn with comes under that.
        private const double LeastPen = 1.0 / 400.0;

        /// <summary>
        /// Makes a scene of the whole list or of the items <paramref name="shows"/> takes, laid out from the upper left corner
        /// of <paramref name="view"/> where one is given.
        /// </summary>
        public ViewerScene(
            DisplayList2 list,
            int background,
            bool lineWeights,
            double unit = 0.0,
            DisplayBox? view = null,
            Func<DisplayItem2, bool> shows = null
        )
            : this(
                list,
                background,
                lineWeights,
                null,
                1.0,
                null,
                unit,
                new Dictionary<DisplayImage2, BitmapSource>(),
                view,
                shows
            ) { }

        /// <summary>
        /// Makes a scene of the window of the list alone, its units the pixels of the window's scale; its images are those
        /// <paramref name="whole"/>, the scene of the whole list on the same ground, read.
        /// </summary>
        public ViewerScene(
            DisplayList2 list,
            int background,
            bool lineWeights,
            ViewerWindow window,
            ViewerScene whole,
            Func<DisplayItem2, bool> shows = null
        )
            : this(list, background, lineWeights, null, 1.0, window, window.Scale, whole._pictures, null, shows) { }

        // The model space a viewport shows is a scene of its own, without its frozen layers, its patterns at the viewport's factor.
        private ViewerScene(
            DisplayList2 list,
            int background,
            bool lineWeights,
            ISet<string> frozen,
            double dashFactor,
            ViewerWindow window,
            double unit,
            Dictionary<DisplayImage2, BitmapSource> pictures,
            DisplayBox? view = null,
            Func<DisplayItem2, bool> shows = null
        )
        {
            _window = window;
            _pictures = pictures;
            _background = background;
            _lineWeights = lineWeights;
            _dashFactor = dashFactor;
            DisplayBox extents = list.ExtentsBounds;
            Extents = extents.IsFinite ? extents : DisplayBox.Empty;
            OriginX =
                window != null ? 0.5 * (window.Box.MinX + window.Box.MaxX)
                : view != null ? view.Value.MinX
                : Extents.IsEmpty ? 0.0
                : Extents.MinX;
            OriginY =
                window != null ? 0.5 * (window.Box.MinY + window.Box.MaxY)
                : view != null ? view.Value.MaxY
                : Extents.IsEmpty ? 0.0
                : Extents.MaxY;
            Reach = Extents.IsEmpty ? 0.0 : Math.Max(Extents.Width, Extents.Height);

            // Where no unit is asked, that of the control: no deeper than a window's scene takes over.
            Unit = unit > 0.0 ? unit : UnitFor(Reach > 0.0 ? CadViewer.MostPixels / Reach : 0.0);
            IReadOnlyList<DisplayItem2> items = list.Items;

            for (int i = 0; i < items.Count; i++)
            {
                DisplayItem2 item = items[i];

                // The words of a linetype are set where its pattern was laid out: a viewport that draws it from the start has none.
                if (window != null && IsOutside(item, window.Box))
                {
                    continue;
                }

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

        /// <summary>The units of the scene to one unit of the drawing: 1 for a drawing in millimetres as a rule.</summary>
        public double Unit { get; }

        /// <summary>The units to a drawing unit that keep the pens of a scene shown at up to a scale thick enough for WPF.</summary>
        public static double UnitFor(double scale) =>
            scale * LeastPen > 1.0 && scale < double.MaxValue
                ? Math.Pow(2.0, Math.Ceiling(Math.Log(scale * LeastPen, 2.0)))
                : 1.0;

        public DisplayBox Extents { get; }

        public double OriginX { get; }

        public double OriginY { get; }

        /// <summary>
        /// The greatest length WPF is handed in this scene, in drawing units of the list: the size of the extents, and that of the
        /// model space its viewports show at their scales. Times the scale it is what single precision has to hold.
        /// </summary>
        public double Reach { get; private set; }

        /// <summary>Whether a scene of a window stands for a view at a scale.</summary>
        public bool Serves(DisplayBox visible, double scale) =>
            _window != null
            && _window.Box.Contains(visible)
            && scale <= 2.0 * _window.Scale
            && scale >= 0.5 * _window.Scale
            && (!_window.ScaleBound || scale == _window.Scale);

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

        private Point At(double x, double y) => new Point((x - OriginX) * Unit, (OriginY - y) * Unit);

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

            var made = new StrokeOp(brush, pixels, Unit, dashes, dashScale, phase, round, PeriodOf(dashes, dashScale));
            Push(made, clip);
            _open = made;
            return made;
        }

        // The pattern's length where figures cut to a window are to keep their dashes.
        private double PeriodOf(double[] dashes, double dashScale) => _window?.PeriodOf(dashes, dashScale) ?? 0.0;

        // A dot or an end far outside the window would be drawn millions of pixels off.
        private void Put(DotsOp dots, double x, double y)
        {
            if (_window == null || _window.Box.Contains(x, y))
            {
                dots.Points.Add(At(x, y));
            }
        }

        private void Add(DisplayItem2 item)
        {
            switch (item)
            {
                case DisplayPolyline2 chain when chain.Count == 1:
                    // The dot of a POINT is one pixel, as the app's; a chain of one vertex else is a disc.
                    var dot = chain.IsPointDot
                        ? new DotsOp(BrushOf(item), 1.0, Unit, false, true)
                        : new DotsOp(BrushOf(item), 3.0, Unit, true);
                    Put(dot, chain.VertexX(0), chain.VertexY(0));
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

                var dots = new DotsOp(BrushOf(item), PixelsOf(item), Unit, false);

                if (start > 0.0 && flat.Length >= 2)
                {
                    Put(dots, flat[0], flat[1]);
                }

                if (end > 0.0 && flat.Length >= 2)
                {
                    Put(dots, flat[flat.Length - 2], flat[flat.Length - 1]);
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
                lines.Line(this, chain.VertexX(0), chain.VertexY(0), chain.VertexX(1), chain.VertexY(1));
            }
            else
            {
                IReadOnlyList<double> xy = chain.Xy;
                lines.Chain(this, xy, chain.Closed);
            }
        }

        // The vertices of a line or an arc as X and Y in turn, a closed chain's back to its first.
        private double[] Flat(DisplayArc2 arc, DisplayPolyline2 chain)
        {
            if (arc != null)
            {
                return arc.Flatten(
                    _window == null ? arc.Radius * 1e-4 : Math.Min(arc.Radius * 1e-4, 0.1 / _window.Scale)
                );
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
            // The lines of a large hatch are made when it is first drawn as lines: shown dense it is its loops filled.
            (StrokeOp lines, DotsOp dots, double shortest) =
                segments.Count > DisplaySegments2.MostKept ? (null, null, 0.0) : SegmentsOf(segments, 0.0);
            Geometry loops = segments.Rings.Count > 0 ? Rings(segments.Rings) : null;
            Push(
                new HatchOp(this, segments, loops, lines, dots, shortest, BrushOf(segments), PixelsOf(segments)),
                segments.BlockClip
            );
        }

        // The lines and the dots of a hatch: a segment is a dot where its two ends are the same point, or lie under
        // <paramref name="least"/> apart along both axes. With them the shortest of the lines, as far as it reaches along an axis.
        private (StrokeOp, DotsOp, double) SegmentsOf(DisplaySegments2 segments, double least)
        {
            DisplayStyle style = segments.Style;
            // The canvas draws a dot as one pixel; with lines wider than a pixel it strokes a square, round, a pixel more
            // across than its lines are wide: a square of the same area here, which WPF draws far quicker than 40 000 circles.
            var dots = new DotsOp(
                BrushOf(segments),
                PixelsOf(segments) <= 1.0 ? 1.0 : Math.Sqrt(Math.PI / 4.0) * (1.0 + PixelsOf(segments)),
                Unit,
                false
            );
            var lines = new StrokeOp(
                BrushOf(segments),
                PixelsOf(segments),
                Unit,
                style?.Dashes,
                _dashFactor,
                0.0,
                false,
                PeriodOf(style?.Dashes, _dashFactor)
            );
            double shortest = double.PositiveInfinity;

            segments.Walk(
                (x0, y0, x1, y1) =>
                {
                    double reach = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));

                    // A dot of a pattern is a segment whose two ends are the same point.
                    if (reach < least || (x0 == x1 && y0 == y1))
                    {
                        Put(dots, x0, y0);
                    }
                    else
                    {
                        shortest = Math.Min(shortest, reach);
                        lines.Line(this, x0, y0, x1, y1);
                    }

                    return true;
                }
            );

            lines.Freeze();
            return (lines, dots, shortest);
        }

        private Geometry Rings(IReadOnlyList<double[]> rings)
        {
            var geometry = new StreamGeometry { FillRule = FillRule.EvenOdd };

            using (StreamGeometryContext context = geometry.Open())
            {
                foreach (double[] given in rings)
                {
                    double[] ring = _window == null || given.Length < 6 ? given : _window.Ring(given);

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
                            ramp.M11 * Unit,
                            -ramp.M21 * Unit,
                            ramp.M12 * Unit,
                            -ramp.M22 * Unit,
                            (x + ramp.Dx - OriginX) * Unit,
                            (OriginY - y - ramp.Dy) * Unit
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
            height *= Unit;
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
                    // A letter a TEXT takes from a linked font is drawn in that font, so that it is as wide as measured.
                    List<(ViewerFace Face, string Letters)> runs = ViewerFonts.Runs(
                        face,
                        lines[i],
                        text.LinkedFamily,
                        text.IsBold,
                        text.IsItalic
                    );
                    double width =
                        text.Horizontal == 0 ? 0.0 : runs.Sum(r => r.Face.Width(r.Letters)) * unit * text.WidthFactor;
                    double x =
                        text.Horizontal == 0 ? 0.0
                        : text.Horizontal == 1 ? -width / 2.0
                        : -width;
                    context.PushTransform(
                        new MatrixTransform(unit * text.WidthFactor, 0.0, unit * skew, unit, x, -shift + i * step)
                    );
                    double pen = 0.0;

                    foreach ((ViewerFace runFace, string letters) in runs)
                    {
                        context.PushTransform(new TranslateTransform(pen, 0.0));
                        runFace.Draw(context, letters, brush);
                        context.Pop();
                        pen += runs.Count > 1 ? runFace.Width(letters) : 0.0;
                    }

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
                ViewerWindow window = _window == null ? null : ModelWindow(viewport);
                var model = new ViewerScene(
                    viewport.Model,
                    _background,
                    _lineWeights,
                    viewport.FrozenLayers,
                    ViewportDashes.FactorOf(viewport),
                    window,
                    Unit * viewport.Scale,
                    _pictures
                );
                Reach = Math.Max(Reach, model.Reach * viewport.Scale);

                // The model scene's units (y down from its corner) to these: through model space, the viewport and back.
                Affine2 m = viewport.ModelToPaper;
                double x = model.OriginX;
                double y = model.OriginY;
                double f = Unit / model.Unit;
                var place = new MatrixTransform(
                    m.A * f,
                    -m.B * f,
                    -m.C * f,
                    m.D * f,
                    (m.X(x, y) - OriginX) * Unit,
                    (OriginY - m.Y(x, y)) * Unit
                );
                place.Freeze();
                Push(new ViewportOp(model, viewport, outline, place), viewport.BlockClip);

                // Figures cut into the model's patterns hold for this scale alone.
                if (window != null && window.ScaleBound)
                {
                    _window.Bind();
                }
            }

            // The border of a clipped viewport is its boundary entity, which the drawing draws as itself.
            if (viewport.Clip == null)
            {
                Lines(viewport, null, 1.0, 0.0).Chain(this, DisplayRules.BoxRing(viewport.Bounds), true);
            }
        }

        // The window in the model space a viewport shows: the part of the window on its frame, taken back through it.
        private ViewerWindow ModelWindow(DisplayViewport2 viewport)
        {
            DisplayBox frame = viewport.Bounds;
            double minX = Math.Max(frame.MinX, _window.Box.MinX);
            double minY = Math.Max(frame.MinY, _window.Box.MinY);
            double maxX = Math.Max(minX, Math.Min(frame.MaxX, _window.Box.MaxX));
            double maxY = Math.Max(minY, Math.Min(frame.MaxY, _window.Box.MaxY));
            Affine2 m = viewport.ModelToPaper;
            double det = m.A * m.D - m.B * m.C;
            DisplayBox box = DisplayBox.Empty;

            foreach ((double x, double y) in new[] { (minX, minY), (maxX, minY), (maxX, maxY), (minX, maxY) })
            {
                double dx = x - m.E;
                double dy = y - m.F;
                box = box.Add((m.D * dx - m.C * dy) / det, (m.A * dy - m.B * dx) / det);
            }

            return new ViewerWindow(box, _window.Scale * viewport.Scale);
        }

        private void AddPicture(DisplayImage2 picture)
        {
            if (!_pictures.TryGetValue(picture, out BitmapSource image))
            {
                image = ViewerPictures.Read(picture, RgbOf(BrushOf(picture).Color), _background);
                _pictures.Add(picture, image);
            }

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
            var place = new MatrixTransform(ux * Unit, -uy * Unit, -vx * Unit, vy * Unit, corner.X, corner.Y);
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
            private readonly double _period;
            private readonly double _unit;
            private Pen _pen;
            private double _penScale;

            public StrokeOp(
                SolidColorBrush brush,
                double pixels,
                double unit,
                double[] dashes,
                double dashScale,
                double phase,
                bool round,
                double period
            )
            {
                _period = period;
                _unit = unit;
                Brush = brush;
                Pixels = pixels;
                Dashes = dashes != null && dashes.Length > 0 ? dashes : null;
                DashScale = dashScale;
                Phase = phase;
                Round = round;
                _context = _geometry.Open();
            }

            public void Line(ViewerScene scene, double x0, double y0, double x1, double y1)
            {
                ViewerWindow window = scene._window;

                if (window != null && !(window.Box.Contains(x0, y0) && window.Box.Contains(x1, y1)))
                {
                    Cut(scene, window.Pieces(new[] { x0, y0, x1, y1 }, false, _period));
                    return;
                }

                _context.BeginFigure(scene.At(x0, y0), false, false);
                _context.LineTo(scene.At(x1, y1), true, false);
                Segments++;
            }

            private void Cut(ViewerScene scene, IEnumerable<double[]> pieces)
            {
                foreach (double[] piece in pieces)
                {
                    Figure(scene, piece, false);
                }
            }

            public void Chain(ViewerScene scene, IReadOnlyList<double> xy, bool closed)
            {
                if (xy.Count < 4)
                {
                    return;
                }

                if (scene._window != null && !scene._window.Holds(xy))
                {
                    Cut(scene, scene._window.Pieces(xy, closed, _period));
                    return;
                }

                Figure(scene, xy, closed);
            }

            private void Figure(ViewerScene scene, IReadOnlyList<double> xy, bool closed)
            {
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
                ViewerWindow window = scene._window;

                // An arc that leaves the window, or whose centre WPF could not hold, is drawn as its chords there.
                if (window != null && !(r <= window.Box.Width && window.Box.Contains(arc.Bounds)))
                {
                    Cut(scene, window.ArcPieces(arc, _period));
                    return;
                }

                // A centre further off than the drawing is wide, as of a segment of a polyline all but straight: WPF would not
                // hold it, so it is drawn as chords that leave it by a ten millionth of the drawing's size.
                double wide = Math.Max(scene.Extents.Width, scene.Extents.Height);

                if (window == null && r > wide && wide > 0.0)
                {
                    Figure(scene, arc.Flatten(wide * 1e-7), false);
                    return;
                }
                var size = new Size(r * _unit, r * _unit);
                SweepDirection way = arc.Sweep < 0.0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;

                Point On(double angle)
                {
                    arc.PointAt(angle, out double x, out double y);
                    return scene.At(x, y);
                }

                _context.BeginFigure(On(arc.Start), false, false);

                // In a window as quarters at most: the centre of a half circle is found badly from ends a rounding apart, four
                // pixels off for a circle of 80 about a point 10 000 000 from nought at 100 000 000 pixels a unit.
                if (window != null)
                {
                    int quarters = Math.Max(1, (int)Math.Ceiling(Math.Abs(arc.Sweep) / (Math.PI / 2.0) - 1e-9));

                    for (int i = 1; i <= quarters; i++)
                    {
                        Point to = On(arc.Start + arc.Sweep * i / quarters);
                        _context.ArcTo(to, size, 0.0, false, way, true, i > 1);
                    }

                    Segments += 8;
                    return;
                }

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

                var pen = new Pen(Brush, Pixels * _unit / scale)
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
            private readonly double _unit;
            private readonly bool _snapped;

            public DotsOp(Brush brush, double pixels, double unit, bool round, bool snapped = false)
            {
                _snapped = snapped;
                _unit = unit;
                _brush = brush;
                _pixels = pixels;
                _round = round;
            }

            public override void Draw(DrawingContext context, double scale, DisplayBox visible)
            {
                double half = _pixels * _unit / scale / 2.0;

                foreach (Point p in Points)
                {
                    if (_round)
                    {
                        context.DrawEllipse(_brush, null, p, half, half);
                    }
                    else if (_snapped)
                    {
                        // Its edges are put on the edges of pixels, or a square of one would be smeared faint over four.
                        context.PushGuidelineSet(
                            new GuidelineSet(new[] { p.X - half, p.X + half }, new[] { p.Y - half, p.Y + half })
                        );
                        context.DrawRectangle(_brush, null, new Rect(p.X - half, p.Y - half, 2.0 * half, 2.0 * half));
                        context.Pop();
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
            private readonly SolidColorBrush _brush;
            private readonly double _pixels;

            // Null until first drawn as lines, for a large hatch.
            private StrokeOp _lines;
            private DotsOp _dots;
            private double _shortest;

            // The lines and dots at a scale where some of the dashes are under half a pixel.
            private StrokeOp _nearLines;
            private DotsOp _nearDots;
            private double _nearScale;

            public HatchOp(
                ViewerScene scene,
                DisplaySegments2 segments,
                Geometry loops,
                StrokeOp lines,
                DotsOp dots,
                double shortest,
                SolidColorBrush brush,
                double pixels
            )
            {
                _brush = brush;
                _pixels = pixels;
                _shortest = shortest;
                _scene = scene;
                _segments = segments;
                _loops = loops;
                _lines = lines;
                _dots = dots;
            }

            public override void Draw(DrawingContext context, double scale, DisplayBox visible)
            {
                if (DisplayRules.IsDenseHatch(_segments, scale, _pixels, _pixels <= 1.0, out double bare))
                {
                    Color color = _brush.Color;
                    int alpha = (int)Math.Round(color.A * (1.0 - bare));
                    context.DrawGeometry(_scene.Brush(RgbOf(color), (byte)alpha), null, _loops);
                    return;
                }

                if (_lines == null)
                {
                    (_lines, _dots, _shortest) = _scene.SegmentsOf(_segments, 0.0);
                }

                // A dash under half a pixel would fade away: the canvas draws it as a dot of a pixel.
                if (!(_shortest * scale < 0.5))
                {
                    _lines.Draw(context, scale, visible);
                    _dots.Draw(context, scale, visible);
                    return;
                }

                if (_nearLines == null || _nearScale != scale)
                {
                    (_nearLines, _nearDots, _) = _scene.SegmentsOf(_segments, 0.5 / scale);
                    _nearScale = scale;
                }

                _nearLines.Draw(context, scale, visible);
                _nearDots.Draw(context, scale, visible);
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
                    var pen = new Pen(_brush, _pixels * _scene.Unit / scale) { DashCap = PenLineCap.Flat };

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
