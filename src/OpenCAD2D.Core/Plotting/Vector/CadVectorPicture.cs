using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>One thing a vector picture draws, with the colour it is drawn in.</summary>
    internal abstract class CadVectorItem
    {
        protected CadVectorItem(int rgb)
        {
            Rgb = rgb & 0xFFFFFF;
        }

        /// <summary>The colour as 0xRRGGBB, as it shows on a white sheet: white is already black.</summary>
        public int Rgb { get; }

        /// <summary>What the item is cut to: the frame or the outline of the viewport it is seen through; null for an item that is drawn whole.</summary>
        public CadVectorClip Clip { get; internal set; }
    }

    /// <summary>A line of straight pieces: a line, a polyline, an arc taken in short chords, the stroke of a letter of an SHX font.</summary>
    internal sealed class CadVectorStroke : CadVectorItem
    {
        public CadVectorStroke(
            double[] xy,
            bool closed,
            int rgb,
            double weight,
            double[] dashes,
            double dashPhase = 0.0
        )
            : base(rgb)
        {
            Xy = xy;
            Closed = closed;
            Weight = weight;
            Dashes = dashes;
            DashPhase = dashPhase;
        }

        /// <summary>The vertices as X and Y in turn, in drawing units.</summary>
        public double[] Xy { get; }

        /// <summary>Whether the last vertex joins the first.</summary>
        public bool Closed { get; }

        /// <summary>The line weight in millimetres; nought for the thinnest line.</summary>
        public double Weight { get; }

        /// <summary>The dashes in drawing units, on and off in turn; null for a continuous line.</summary>
        public double[] Dashes { get; }

        /// <summary>How far along the dashes the first vertex is, in drawing units; nought for a line that starts its pattern.</summary>
        public double DashPhase { get; }
    }

    /// <summary>An area filled with its colour by the even-odd rule: a ring inside another is a hole.</summary>
    internal sealed class CadVectorFill : CadVectorItem
    {
        public CadVectorFill(IReadOnlyList<double[]> rings, int rgb)
            : base(rgb)
        {
            Rings = rings;
        }

        /// <summary>The rings, each as X and Y in turn, closed implicitly.</summary>
        public IReadOnlyList<double[]> Rings { get; }
    }

    /// <summary>
    /// One line of words in a font of the system, set on its baseline. A text of several lines is several of these, each
    /// already put where its baseline goes.
    /// </summary>
    internal sealed class CadVectorText : CadVectorItem
    {
        public CadVectorText(
            string text,
            double x,
            double y,
            double height,
            double rotation,
            int align,
            string face,
            bool bold,
            bool italic,
            double widthFactor,
            double oblique,
            int rgb
        )
            : base(rgb)
        {
            Text = text;
            X = x;
            Y = y;
            Height = height;
            Rotation = rotation;
            Align = align;
            Face = face;
            Bold = bold;
            Italic = italic;
            WidthFactor = widthFactor;
            Oblique = oblique;
        }

        /// <summary>The words of the line, with no line feed.</summary>
        public string Text { get; }

        /// <summary>The X of the point on the baseline the line is aligned to.</summary>
        public double X { get; }

        /// <summary>The Y of the point on the baseline the line is aligned to.</summary>
        public double Y { get; }

        /// <summary>The height of a capital letter, in drawing units.</summary>
        public double Height { get; }

        /// <summary>The angle of the baseline in radians, counter-clockwise.</summary>
        public double Rotation { get; }

        /// <summary>Where the point lies along the line: 0 at its start, 1 at its middle, 2 at its end.</summary>
        public int Align { get; }

        /// <summary>The family of the font: Arial.</summary>
        public string Face { get; }

        /// <summary>Whether the letters are bold.</summary>
        public bool Bold { get; }

        /// <summary>Whether the letters are italic.</summary>
        public bool Italic { get; }

        /// <summary>The width of a letter relative to the font's own; 1 for none.</summary>
        public double WidthFactor { get; }

        /// <summary>How far the letters lean, in radians clockwise from upright.</summary>
        public double Oblique { get; }

        /// <summary>The height of the font's em, the top of its capital A at <see cref="Height"/>
        /// (<see cref="CadTextInk.EmPerHeight"/>).</summary>
        public double Em => Height * CadTextInk.EmPerHeight(Face, Bold, Italic);
    }

    /// <summary>
    /// What the vector writers (WMFOUT, PSOUT, SVGOUT) put on their pages: the display list of a space (or the objects
    /// asked for), flattened to lines, fills and single lines of text with their colours, line weights and dashes resolved,
    /// in drawing units with Y up. A colour that would vanish on the white sheet (white, within 2 per cent of it) is black,
    /// as it plots; a mask (a wipeout) is a white fill. A viewport of a layout is its frame (a hairline, left out where its layer
    /// is not plotted and where VPCLIP gave it an outline, the outline being an object of its own) and the model space it shows,
    /// put on the sheet through the viewport's scale and twist, each item with the clip of the frame or the outline
    /// (<see cref="CadVectorItem.Clip"/>), the layers frozen in the viewport left out, and the patterns laid out at the length they
    /// have there (<see cref="ViewportDashes"/>), as the canvas and the PDF writer draw it. Left out: the pictures of images, the
    /// grey ground of a field, and the tint of a hatch's loops. The part of a block outside its XCLIP is left out by its
    /// vertices: a line is cut where its vertices leave the clip, a fill or a text is kept where its box's middle is inside.
    /// </summary>
    internal sealed class CadVectorPicture
    {
        /// <summary>The cell of a line step between two lines of a text, as the canvas sets it: 1.25 capital heights.</summary>
        private const double LineStep = 1.25;

        private readonly List<CadVectorItem> _items = new List<CadVectorItem>();

        /// <summary>The viewport whose model space is being added, null while the items of the space itself are.</summary>
        private Through _through;

        /// <summary>What the dashes of the item being added are multiplied by, besides the scale of the viewport: its factor and the squeeze of a closed curve.</summary>
        private double _dashScale = 1.0;

        /// <summary>What takes the items of a viewport's model space to the sheet.</summary>
        private sealed class Through
        {
            public Through(DisplayViewport2 viewport, double factor, CadVectorClip clip)
            {
                M = viewport.ModelToPaper;
                Scale = viewport.Scale;
                Twist = viewport.Twist;
                Factor = factor;
                Reach = viewport.ModelReach;
                Clip = clip;
            }

            /// <summary>Takes a point of model space to the sheet.</summary>
            public Affine2 M { get; }

            /// <summary>The paper length of a unit of model space.</summary>
            public double Scale { get; }

            /// <summary>The angle the view is turned by, in radians.</summary>
            public double Twist { get; }

            /// <summary>What the patterns of model space are multiplied by in the viewport.</summary>
            public double Factor { get; }

            /// <summary>The box of model space that can show through the frame, for the lines without end to be cut to.</summary>
            public DisplayBox Reach { get; }

            /// <summary>What the viewport cuts to.</summary>
            public CadVectorClip Clip { get; }
        }

        private CadVectorPicture() { }

        /// <summary>The things the picture draws, in the order of the drawing, the first at the bottom.</summary>
        public IReadOnlyList<CadVectorItem> Items => _items;

        /// <summary>The box of the picture, in drawing units: the window asked for, or the box that holds what is drawn; empty where nothing is.</summary>
        public DisplayBox Box { get; private set; } = DisplayBox.Empty;

        /// <summary>The number of items of the display list left out for want of a vector form: images, and viewports with no scale or frame to show model space through.</summary>
        public int Skipped { get; private set; }

        /// <summary>Whether nothing is drawn.</summary>
        public bool IsEmpty => _items.Count == 0 || Box.IsEmpty;

        /// <summary>Makes the picture of a space.</summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space.</param>
        /// <param name="handles">The handles of the objects drawn; null or empty for all of them.</param>
        /// <param name="window">The part of the space drawn, in drawing units; an empty box for the box of what is drawn.</param>
        /// <returns>The picture.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the space is null.</exception>
        public static CadVectorPicture Of(
            CadDocument document,
            CadSpace space,
            IReadOnlyCollection<string> handles,
            DisplayBox window
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            var picture = new CadVectorPicture();
            HashSet<string> wanted =
                handles == null || handles.Count == 0 ? null : new HashSet<string>(handles, StringComparer.Ordinal);
            DisplayBox box = DisplayBox.Empty;
            var rays = new List<DisplayRay2>();

            CadProgressMeter stop = CadProgressMeter.Current;

            foreach (DisplayItem2 item in document.GetShownDisplayUnder(space, stop).Items)
            {
                stop?.ThrowIfCancelled();

                if (
                    item.IsNotPlotted
                    || (wanted != null && (item.Handle == null || !wanted.Contains(item.Handle)))
                    || (!window.IsEmpty && !(item is DisplayRay2) && !item.Bounds.Intersects(window))
                )
                {
                    continue;
                }

                if (item is DisplayImage2 || (item is DisplayViewport2 absent && !absent.ShowsModel))
                {
                    picture.Skipped++;
                    continue;
                }

                if (item is DisplayRay2 ray)
                {
                    rays.Add(ray);
                    continue;
                }

                box = box.Union(CadTextExtents.Of(item));

                if (item is DisplayViewport2 viewport)
                {
                    picture.AddViewport(document, viewport);
                    continue;
                }

                picture.Add(item);
            }

            picture.Box = window.IsEmpty ? box : window;

            // A line without end runs as far as the picture does, which is known only now. (Those of a viewport run as far as the model
            // space it shows, and are added where they stand.)
            foreach (DisplayRay2 ray in rays)
            {
                if (
                    !picture.Box.IsEmpty
                    && ray.TryClip(picture.Box, out double x0, out double y0, out double x1, out double y1)
                )
                {
                    picture.AddRay(ray, new[] { x0, y0, x1, y1 });
                }
            }

            return picture;
        }

        /// <summary>A line without end, cut to the part that is drawn, as a line of its own.</summary>
        private void AddRay(DisplayRay2 ray, double[] xy)
        {
            DisplayStyle style = ray.Style;
            ViewportDashLayout laid = Laid(ray, style);
            Emit(xy, false, Visible(style), WeightOf(style), laid.Dashes, 0.0);
            _dashScale = 1.0;
        }

        /// <summary>
        /// A viewport of a layout: the model space it shows, through its frame or its outline, and then its frame. The items of model
        /// space that the viewport's frozen layers hide are left out, and so are those a plot leaves out; where the viewport draws the
        /// patterns longer or shorter than the list laid them out, the words of the complex linetypes are those set for it.
        /// </summary>
        private void AddViewport(CadDocument document, DisplayViewport2 viewport)
        {
            double factor = ViewportDashes.FactorOf(viewport);
            bool scaled = !ViewportDashes.IsLaidOut(factor);
            var through = new Through(viewport, factor, ClipOf(viewport));
            DisplayBox reach = through.Reach;
            _through = through;

            try
            {
                DisplayList2 words = scaled
                    ? ViewportDashes.LinetypeTextsOf(document, viewport, factor, true, false)
                    : null;
                AddModel(viewport, viewport.Model, words, reach, scaled);
            }
            finally
            {
                _through = null;
            }

            // The border of a clipped viewport is its outline, an object of its own; a frame on a layer that is not plotted is not on paper.
            if (viewport.Clip == null && !viewport.IsFrameNotPlotted && !viewport.IsFrameHidden)
            {
                DisplayBox frame = viewport.Bounds;
                _items.Add(
                    new CadVectorStroke(
                        new[]
                        {
                            frame.MinX,
                            frame.MinY,
                            frame.MaxX,
                            frame.MinY,
                            frame.MaxX,
                            frame.MaxY,
                            frame.MinX,
                            frame.MaxY,
                        },
                        true,
                        Visible(viewport.Style),
                        0.0,
                        null
                    )
                );
            }
        }

        private void AddModel(
            DisplayViewport2 viewport,
            DisplayList2 list,
            DisplayList2 words,
            DisplayBox reach,
            bool scaled
        )
        {
            IReadOnlyList<DisplayItem2> items = list.Items;
            int wordCount = words?.Count ?? 0;

            // Each word set again for the viewport comes right after the item it belongs to.
            for (int i = 0, w = 0; i < items.Count || w < wordCount; )
            {
                DisplayItem2 item = w < wordCount && words.WordsAfter[w] < i ? words.Items[w++] : null;

                if (item == null && i < items.Count)
                {
                    item = items[i++];
                }
                else if (item == null)
                {
                    item = words.Items[w++];
                }

                if (item.IsNotPlotted || item.IsHiddenBy(viewport.FrozenLayers))
                {
                    continue;
                }

                // A line without end runs as far as the model space that can show through the frame, and is drawn where it stands.
                if (item is DisplayRay2 ray)
                {
                    if (ray.TryClip(reach, out double x0, out double y0, out double x1, out double y1))
                    {
                        AddRay(ray, new[] { x0, y0, x1, y1 });
                    }

                    continue;
                }

                // The words of a pattern are set where the list laid it out: a viewport that draws it from the start has none of them.
                if (
                    !item.VisibleBounds.Intersects(reach)
                    || (scaled && item is DisplayText2 { IsLinetypeText: true })
                    || item is DisplayViewport2
                )
                {
                    continue;
                }

                if (item is DisplayImage2)
                {
                    Skipped++;
                    continue;
                }

                Add(item);
            }
        }

        /// <summary>What a viewport is cut to: its frame, or its outline where VPCLIP gave it one, flattened to a hundred-thousandth of its size.</summary>
        private static CadVectorClip ClipOf(DisplayViewport2 viewport)
        {
            if (viewport.Clip != null)
            {
                double tolerance = Math.Max(Math.Max(viewport.Width, viewport.Height) * 1E-5, 1E-9);
                return new CadVectorClip(viewport.Clip.FlattenAll(tolerance), viewport.VisibleBounds, false);
            }

            DisplayBox frame = viewport.Bounds;
            return new CadVectorClip(
                new[]
                {
                    new[]
                    {
                        frame.MinX,
                        frame.MinY,
                        frame.MaxX,
                        frame.MinY,
                        frame.MaxX,
                        frame.MaxY,
                        frame.MinX,
                        frame.MaxY,
                    },
                },
                frame,
                true
            );
        }

        private static double WeightOf(DisplayStyle style) => style == null ? 0.0 : Math.Max(0.0, style.LineWeight);

        /// <summary>The colour an item is drawn in on the white sheet: its own, and black for white and what is within 2 per cent of it.</summary>
        private static int Visible(DisplayStyle style)
        {
            int rgb = style == null ? 0 : style.Rgb;
            return CadPlotStyles.IsNearWhite(rgb) ? 0x000000 : rgb;
        }

        /// <summary>The pattern of an item as the viewport being added draws it, or as its style has it outside one; none for an item with no style.</summary>
        private ViewportDashLayout Laid(DisplayItem2 item, DisplayStyle style)
        {
            if (style == null)
            {
                return default;
            }

            ViewportDashLayout laid = ViewportDashes.Of(item, style, _through == null ? 1.0 : _through.Factor);
            _dashScale = laid.Scale;
            return laid;
        }

        /// <summary>Adds an item to the picture, put through the viewport being added when there is one.</summary>
        private void Add(DisplayItem2 item)
        {
            DisplayClipRegion clip = item.BlockClip;
            DisplayStyle style = item.Style;
            int rgb = Visible(style);
            double weight = WeightOf(style);
            ViewportDashLayout laid =
                item is DisplayPolyline2 || item is DisplaySegments2 || item is DisplayArc2
                    ? Laid(item, style)
                    : default;

            switch (item)
            {
                case DisplayPolyline2 chain when DashEnds.HasDotEnds(laid.Dashes, laid.ExtendStart, laid.ExtendEnd):
                    AddBetweenDots(chain.Xy, laid, rgb, weight, clip);
                    break;
                case DisplayPolyline2 chain:
                    AddStroke(chain.Xy, chain.Closed, rgb, weight, laid.Dashes, clip, laid.Phase);
                    AddDashEnds(chain.Xy, laid, rgb, weight, clip);
                    break;
                case DisplaySegments2 segments:
                    // Those of a large hatch are not kept by the display list for the picture.
                    segments.Walk(
                        (x0, y0, x1, y1) =>
                        {
                            AddStroke(new[] { x0, y0, x1, y1 }, false, rgb, weight, laid.Dashes, clip);
                            return true;
                        }
                    );

                    break;
                case DisplayArc2 arc:
                    double[] around = arc.Flatten(Math.Max(arc.Radius * 1E-4, 1E-9));

                    if (DashEnds.HasDotEnds(laid.Dashes, laid.ExtendStart, laid.ExtendEnd))
                    {
                        AddBetweenDots(around, laid, rgb, weight, clip);
                        break;
                    }

                    AddStroke(around, false, rgb, weight, laid.Dashes, clip, laid.Phase);
                    AddDashEnds(around, laid, rgb, weight, clip);
                    break;
                case DisplayFill2 fill:
                    AddFill(fill, clip);
                    break;
                case DisplayText2 text:
                    AddText(text, rgb, weight, clip);
                    break;
            }

            _dashScale = 1.0;
        }

        /// <summary>The stretches at the ends of a line that its laid-out pattern leaves drawn on, as lines of their own with no dashes.</summary>
        private void AddDashEnds(
            IReadOnlyList<double> xy,
            ViewportDashLayout laid,
            int rgb,
            double weight,
            DisplayClipRegion clip
        )
        {
            if (laid.Dashes == null || (!(laid.ExtendStart > 0.0) && !(laid.ExtendEnd > 0.0)))
            {
                return;
            }

            var all = new double[xy.Count];

            for (int i = 0; i < all.Length; i++)
            {
                all[i] = xy[i];
            }

            foreach (double[] end in new[] { DashEnds.Head(all, laid.ExtendStart), DashEnds.Tail(all, laid.ExtendEnd) })
            {
                if (end != null)
                {
                    AddStroke(end, false, rgb, weight, null, clip);
                }
            }
        }

        /// <summary>
        /// A line of a pattern that starts with a dot (<see cref="DashEnds.HasDotEnds"/>): the dashes between what its ends take,
        /// and a stroke 1/256 of a pattern long, a dot, at each end that has one.
        /// </summary>
        private void AddBetweenDots(
            IReadOnlyList<double> xy,
            ViewportDashLayout laid,
            int rgb,
            double weight,
            DisplayClipRegion clip
        )
        {
            var all = new double[xy.Count];

            for (int i = 0; i < all.Length; i++)
            {
                all[i] = xy[i];
            }

            double length = 0.0;

            for (int i = 2; i + 1 < all.Length; i += 2)
            {
                double dx = all[i] - all[i - 2];
                double dy = all[i + 1] - all[i - 1];
                length += Math.Sqrt(dx * dx + dy * dy);
            }

            double from = Math.Abs(laid.ExtendStart);
            double[] part = DashEnds.Between(all, from, length - Math.Abs(laid.ExtendEnd));

            if (part != null)
            {
                AddStroke(part, false, rgb, weight, laid.Dashes, clip, laid.Phase + from / laid.Scale);
            }

            double dot = DashPlacement.PeriodOf(laid.Dashes) * laid.Scale / 256.0;

            foreach (
                double[] end in new[]
                {
                    laid.ExtendStart > 0.0 ? DashEnds.Head(all, dot) : null,
                    laid.ExtendEnd > 0.0 ? DashEnds.Tail(all, dot) : null,
                }
            )
            {
                if (end != null)
                {
                    AddStroke(end, false, rgb, weight, null, clip);
                }
            }
        }

        /// <summary>A line as it is, or cut into the runs of its vertices that lie inside a clip.</summary>
        private void AddStroke(
            IReadOnlyList<double> xy,
            bool closed,
            int rgb,
            double weight,
            double[] dashes,
            DisplayClipRegion clip,
            double dashPhase = 0.0
        )
        {
            if (xy.Count < 4)
            {
                return;
            }

            if (clip == null)
            {
                var all = new double[xy.Count];

                for (int i = 0; i < all.Length; i++)
                {
                    all[i] = xy[i];
                }

                Emit(all, closed, rgb, weight, dashes, dashPhase);
                return;
            }

            var run = new List<double>();
            List<double> firstRun = null;
            int count = xy.Count / 2;
            bool firstInside = closed && clip.Contains(xy[0], xy[1]);

            for (int i = 0; i < count; i++)
            {
                if (clip.Contains(xy[2 * i], xy[2 * i + 1]))
                {
                    run.Add(xy[2 * i]);
                    run.Add(xy[2 * i + 1]);
                }
                else
                {
                    if (firstInside && firstRun == null && i > 0)
                    {
                        firstRun = new List<double>(run);
                        run.Clear();
                    }
                    else
                    {
                        EndRun(run, rgb, weight, dashes, dashPhase);
                    }
                }
            }

            if (closed && run.Count == xy.Count)
            {
                Emit(run.ToArray(), true, rgb, weight, dashes, dashPhase);
                return;
            }

            if (firstRun != null)
            {
                if (run.Count > 0)
                {
                    run.AddRange(firstRun);
                    EndRun(run, rgb, weight, dashes, dashPhase);
                }
                else
                {
                    EndRun(firstRun, rgb, weight, dashes, dashPhase);
                }

                return;
            }

            EndRun(run, rgb, weight, dashes, dashPhase);
        }

        private void EndRun(List<double> run, int rgb, double weight, double[] dashes, double dashPhase)
        {
            if (run.Count >= 4)
            {
                Emit(run.ToArray(), false, rgb, weight, dashes, dashPhase);
            }

            run.Clear();
        }

        /// <summary>
        /// Adds a line to the picture. Seen through a viewport, its vertices are put on the sheet, and its dashes and their phase made as
        /// long there as the viewport draws them (the scale of the viewport and what <see cref="_dashScale"/> adds to it).
        /// </summary>
        private void Emit(double[] xy, bool closed, int rgb, double weight, double[] dashes, double dashPhase)
        {
            if (_through != null)
            {
                Affine2 m = _through.M;
                var placed = new double[xy.Length];

                for (int i = 0; i + 1 < xy.Length; i += 2)
                {
                    placed[i] = m.X(xy[i], xy[i + 1]);
                    placed[i + 1] = m.Y(xy[i], xy[i + 1]);
                }

                xy = placed;

                if (dashes != null)
                {
                    double k = _through.Scale * _dashScale;
                    var scaled = new double[dashes.Length];

                    for (int i = 0; i < scaled.Length; i++)
                    {
                        scaled[i] = dashes[i] * k;
                    }

                    dashes = scaled;
                    dashPhase *= k;
                }
            }

            Put(new CadVectorStroke(xy, closed, rgb, weight, dashes, dashPhase));
        }

        /// <summary>Adds an item to the picture with the clip of the viewport it is seen through.</summary>
        private void Put(CadVectorItem item)
        {
            if (_through != null)
            {
                item.Clip = _through.Clip;
            }

            _items.Add(item);
        }

        private void AddFill(DisplayFill2 fill, DisplayClipRegion clip)
        {
            if (clip != null)
            {
                DisplayBox bounds = fill.Bounds;

                if (
                    bounds.IsEmpty
                    || !clip.Contains((bounds.MinX + bounds.MaxX) / 2.0, (bounds.MinY + bounds.MaxY) / 2.0)
                )
                {
                    return;
                }
            }

            if (fill.Rings.Count > 0)
            {
                Put(new CadVectorFill(Seen(fill.Rings), fill.IsMask ? 0xFFFFFF : Visible(fill.Style)));
            }
        }

        // Rings as the sheet has them: through a viewport where they are seen through one.
        private IReadOnlyList<double[]> Seen(IReadOnlyList<double[]> rings)
        {
            if (_through == null)
            {
                return rings;
            }

            Affine2 m = _through.M;
            var placed = new List<double[]>(rings.Count);

            foreach (double[] ring in rings)
            {
                var moved = new double[ring.Length];

                for (int i = 0; i + 1 < ring.Length; i += 2)
                {
                    moved[i] = m.X(ring[i], ring[i + 1]);
                    moved[i + 1] = m.Y(ring[i], ring[i + 1]);
                }

                placed.Add(moved);
            }

            return placed;
        }

        // Whether a text has a letter drawn from a font linked to its face, as %%c of Tahoma is: a viewer of the file would
        // take the face's own, or another font's.
        private static bool HasLinkedLetter(DisplayText2 text) =>
            text.LinkedFamily != null && text.Text.Any(c => c >= 0x2000 && text.LinkedFamily(c) != null);

        private void AddText(DisplayText2 text, int rgb, double weight, DisplayClipRegion clip)
        {
            if (clip != null)
            {
                DisplayBox bounds = text.Bounds;

                if (
                    bounds.IsEmpty
                    || !clip.Contains((bounds.MinX + bounds.MaxX) / 2.0, (bounds.MinY + bounds.MaxY) / 2.0)
                )
                {
                    return;
                }
            }

            if (text.IsQuick)
            {
                DisplayBox box = text.Bounds;
                Emit(
                    new[] { box.MinX, box.MinY, box.MaxX, box.MinY, box.MaxX, box.MaxY, box.MinX, box.MaxY },
                    true,
                    rgb,
                    weight,
                    null,
                    0.0
                );
                return;
            }

            if (text.Parts != null)
            {
                foreach (DisplayItem2 part in text.Parts)
                {
                    Add(part);
                }

                return;
            }

            if (text.Strokes != null)
            {
                foreach (double[] stroke in text.Strokes)
                {
                    AddStroke(stroke, false, rgb, weight, null, null);
                }

                return;
            }

            // Written as the outlines the canvas and the PDF draw, the linked font's letters among them.
            if (HasLinkedLetter(text) && CadTextOutlines.Contours(text) is List<double[]> outlines)
            {
                if (outlines.Count > 0)
                {
                    Put(new CadVectorFill(Seen(outlines), rgb));
                }

                return;
            }

            string[] lines = text.Text.Split('\n');
            int n = lines.Length;
            double height = text.Height;
            double step = LineStep * height;
            double bottom = -(n - 1) * step;
            double shift =
                text.Vertical == 0 ? 0.0
                : text.Vertical == 1 ? -bottom
                : text.Vertical == 2 ? -(height + bottom) / 2.0
                : -height;
            double sin = Math.Sin(text.Rotation);
            double cos = Math.Cos(text.Rotation);
            string face = FaceOf(text.FontName);

            for (int i = 0; i < n; i++)
            {
                string line = lines[i].TrimEnd('\r');

                if (line.Length == 0)
                {
                    continue;
                }

                // The baseline of line i lies shift - i * step above the point, along the text's up.
                double up = shift - i * step;
                double x = text.X - up * sin;
                double y = text.Y + up * cos;
                double size = height;
                double turn = text.Rotation;

                // Seen through a viewport the letters are as many times as high as the viewport's scale, turned with its view.
                if (_through != null)
                {
                    double placedX = _through.M.X(x, y);
                    y = _through.M.Y(x, y);
                    x = placedX;
                    size *= _through.Scale;
                    turn += _through.Twist;
                }

                Put(
                    new CadVectorText(
                        line,
                        x,
                        y,
                        size,
                        turn,
                        text.Horizontal,
                        face,
                        text.IsBold,
                        text.IsItalic,
                        text.WidthFactor,
                        text.Oblique,
                        rgb
                    )
                );
            }
        }

        /// <summary>The family a text's font names: the family of a TrueType style, the family of the file of one, Arial for an SHX font or none.</summary>
        private static string FaceOf(string fontName)
        {
            if (string.IsNullOrEmpty(fontName))
            {
                return "Arial";
            }

            string extension;

            try
            {
                extension = System.IO.Path.GetExtension(fontName).ToLowerInvariant();
            }
            catch (ArgumentException)
            {
                return fontName;
            }

            if (extension == ".ttf" || extension == ".ttc" || extension == ".otf")
            {
                return CadTrueTypeFonts.FamilyOf(fontName) ?? System.IO.Path.GetFileNameWithoutExtension(fontName);
            }

            return extension == ".shx" || extension == ".pfb" || extension == ".pfa" ? "Arial" : fontName;
        }
    }
}
