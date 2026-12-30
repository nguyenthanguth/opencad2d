using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>How a display item is drawn: its colour, its line weight and its dashes, all resolved from the entity, its layer and its block.</summary>
    public sealed class DisplayStyle
    {
        /// <summary>Makes a style.</summary>
        /// <param name="rgb">The colour as 0xRRGGBB.</param>
        /// <param name="lineWeight">The line weight in millimetres, nought for the thinnest line.</param>
        /// <param name="dashes">The dash pattern in drawing units, as on and off lengths in turn (an on length of nought is a dot); null for a continuous line.</param>
        public DisplayStyle(int rgb, double lineWeight, double[] dashes)
        {
            Rgb = rgb & 0xFFFFFF;
            LineWeight = lineWeight;
            Dashes = dashes;
        }

        /// <summary>
        /// Makes a style whose dashes start part way along their pattern, for a piece of a line or a curve that was cut from a
        /// longer one and goes on from where the pattern of the whole stood at the piece's start.
        /// </summary>
        /// <param name="rgb">The colour as 0xRRGGBB.</param>
        /// <param name="lineWeight">The line weight in millimetres.</param>
        /// <param name="dashes">The dash pattern in drawing units.</param>
        /// <param name="dashPhase">How far along the pattern the item starts, in drawing units.</param>
        internal DisplayStyle(int rgb, double lineWeight, double[] dashes, double dashPhase)
            : this(rgb, lineWeight, dashes)
        {
            DashPhase = dashPhase;
        }

        /// <summary>
        /// Makes a style whose dashes start part way along their pattern and whose line is drawn on for a stretch at its start
        /// and at its end, for a line or a curve that AutoCAD lays its pattern out along from the middle (<see cref="DashPlacement"/>).
        /// </summary>
        /// <param name="rgb">The colour as 0xRRGGBB.</param>
        /// <param name="lineWeight">The line weight in millimetres.</param>
        /// <param name="dashes">The dash pattern in drawing units.</param>
        /// <param name="dashPhase">How far along the pattern the item starts, in drawing units.</param>
        /// <param name="extendStart">How much of the item's start is drawn on whatever the pattern says, in drawing units.</param>
        /// <param name="extendEnd">How much of the item's end is drawn on whatever the pattern says, in drawing units.</param>
        internal DisplayStyle(
            int rgb,
            double lineWeight,
            double[] dashes,
            double dashPhase,
            double extendStart,
            double extendEnd
        )
            : this(rgb, lineWeight, dashes, dashPhase)
        {
            DashExtendStart = extendStart;
            DashExtendEnd = extendEnd;
        }

        /// <summary>Gets how far along the dash pattern an item starts, in drawing units; nought for an item that starts the pattern.</summary>
        internal double DashPhase { get; }

        /// <summary>Gets how much of the start of an item is drawn on whatever the dashes say, in drawing units: the gap a pattern laid out from the middle would leave there is a dash made longer. Nought for none. For a pattern that starts with a dot it is what the ends take, as <see cref="DashEnds.HasDotEnds"/> says.</summary>
        internal double DashExtendStart { get; }

        /// <summary>Gets how much of the end of an item is drawn on whatever the dashes say, in drawing units. Nought for none.</summary>
        internal double DashExtendEnd { get; }

        /// <summary>
        /// Gets or sets the pattern of the linetype before the layout scaled it, the one a viewport lays out again at the length its
        /// pattern has there (<see cref="Span"/> says along what); null for an item whose <see cref="Dashes"/> are what it is drawn
        /// with. Set once, where the style is made, before any item holds it.
        /// </summary>
        internal double[] ViewportDashes { get; set; }

        /// <summary>
        /// Gets or sets the stretch the pattern was laid out along, which a viewport that changes the length of the pattern lays it
        /// out along again; null for an item whose pattern is not laid out (a piece cut from a longer line: it starts where its
        /// line's pattern stood). Set once, where the style is made, before any item holds it.
        /// </summary>
        internal DashSpan Span { get; set; }

        /// <summary>Gets or sets whether a second item has been given the style: its items then share a look, where the first holds one of its own.</summary>
        internal bool Reused { get; set; }

        /// <summary>
        /// Gets or sets the colour index (1 to 255) the style's colour was set by, which a colour-dependent plot style table is
        /// read by: colours 10, 50, 90, 130, 170, 210 and 255 have the same RGB as 1 to 7 and are told apart only by it. Nought
        /// for a colour that is not one of the index (a true colour, a gradient's middle, a PDF underlay), which bypasses a
        /// colour-dependent plot style table rather than taking the nearest index. Set once, where the style is made, before any
        /// item holds it.
        /// </summary>
        internal int ColorIndex { get; set; }

        /// <summary>
        /// Gets or sets what names the plot style of an item drawn by a block in a drawing of named plot styles, as
        /// <see cref="CadPlotStyleResolver"/> reads it; null for an item of the space itself, whose entity and layer say it.
        /// Set once, where the style is made, as <see cref="ColorIndex"/> is.
        /// </summary>
        internal string PlotStyle { get; set; }

        /// <summary>Gets or sets the resolved opacity of the style for plotting with transparency on (0 transparent to 255 solid); 255 on screen builds.</summary>
        internal byte Alpha { get; set; } = 255;

        /// <summary>Gets or sets how the colour is turned where the item belongs to an underlay (fade, contrast, monochrome, colours adjusted for the background); null for every other item.</summary>
        internal DisplayUnderlayLook Underlay { get; set; }

        /// <summary>Gets the colour as 0xRRGGBB.</summary>
        public int Rgb { get; }

        /// <summary>Gets the line weight in millimetres, nought for the thinnest line.</summary>
        public double LineWeight { get; }

        /// <summary>Gets the dash pattern in drawing units, or null for a continuous line.</summary>
        public double[] Dashes { get; }

        // The looks of this style, by layer: the last asked for, which is the layer of the item before it as often as not, and
        // the rest once a second layer is asked for. A style is shared by a layer's items and by the items of its likes.
        private DisplayLook _last;
        private ConcurrentDictionary<string, DisplayLook> _looks;

        /// <summary>The look of an item of this style on a layer: the one all of them share.</summary>
        internal DisplayLook LookFor(string layer)
        {
            DisplayLook last = _last;

            if (last != null && ReferenceEquals(last.Layer, layer))
            {
                return last;
            }

            if (layer == null)
            {
                return new DisplayLook(this, null);
            }

            ConcurrentDictionary<string, DisplayLook> looks = _looks;

            if (looks != null && looks.TryGetValue(layer, out DisplayLook found))
            {
                _last = found;
                return found;
            }

            // The first layer a style is used on, and the first look of any other: a style on one layer never makes the table.
            lock (this)
            {
                DisplayLook current = _last;

                if (_looks == null)
                {
                    if (current == null)
                    {
                        return _last = new DisplayLook(this, layer);
                    }

                    _looks = new ConcurrentDictionary<string, DisplayLook>();
                    _looks[current.Layer] = current;
                }

                DisplayLook look = _looks.GetOrAdd(layer, key => new DisplayLook(this, key));
                _last = look;
                return look;
            }
        }
    }

    /// <summary>
    /// The style and the layer of the items that have them, with the few things an item may have besides: the clip of a block
    /// and flags. A look shared by items is never changed; an item that sets one of the few makes a look of its own.
    /// </summary>
    internal sealed class DisplayLook
    {
        public DisplayLook(DisplayStyle style, string layer)
        {
            Style = style;
            Layer = layer;
        }

        public DisplayStyle Style { get; }

        public string Layer { get; }

        /// <summary>Whether one item holds the look alone, so that it may be changed.</summary>
        public bool IsOwned { get; private set; }

        public DisplayClipRegion BlockClip;
        public DisplayClipRegion PdfClipFrame;
        public bool IsFrameInside;
        public bool IsClipFrame;
        public bool IsNotPlotted;
        public bool IsHatchFill;
        public bool IsIsoline;
        public DisplaySnapMeta SnapMeta;

        /// <summary>Whether the item is drawn as part of an external reference's content, whatever layer it is on.</summary>
        public bool IsXref;

        /// <summary>
        /// The five flags a <see cref="DisplayPolyline2"/> has (closed, sampled, an ellipse drawn for a circle, and which
        /// corner of its box each end of a chain of two is at), kept here and not in the chain, which they made 8 bytes larger in each of the 780 000 chains of
        /// a drawing of a million entities. A chain takes the look that has its flags, one the other chains of the same
        /// style and layer and the same flags share, so that a chain holds the one reference it held before.
        /// </summary>
        public int Chain { get; private set; }

        // The looks of the same style and layer that have each of the sixty-four values of Chain, made as they are asked for and
        // shared by every look among them: null until a chain of flags is asked for. A look of one item alone has none.
        private DisplayLook[] _chains;

        private static readonly object ChainLock = new object();

        /// <summary>
        /// The look of the same style and layer, and the same state, that has the flags of a chain: this look where it has
        /// them already, one shared by all the chains of those flags and this style and layer where this look is shared, and
        /// this look changed where one item holds it alone.
        /// </summary>
        public DisplayLook WithChain(int chain)
        {
            if (Chain == chain)
            {
                return this;
            }

            if (IsOwned)
            {
                Chain = chain;
                return this;
            }

            DisplayLook[] all = Volatile.Read(ref _chains);
            DisplayLook found = all == null ? null : Volatile.Read(ref all[chain]);

            if (found != null)
            {
                return found;
            }

            lock (ChainLock)
            {
                all = _chains;

                if (all == null)
                {
                    all = new DisplayLook[64];
                    all[Chain] = this;
                    Volatile.Write(ref _chains, all);
                }

                found = all[chain];

                if (found == null)
                {
                    found = new DisplayLook(Style, Layer)
                    {
                        BlockClip = BlockClip,
                        PdfClipFrame = PdfClipFrame,
                        IsFrameInside = IsFrameInside,
                        IsClipFrame = IsClipFrame,
                        IsNotPlotted = IsNotPlotted,
                        IsHatchFill = IsHatchFill,
                        IsIsoline = IsIsoline,
                        SnapMeta = SnapMeta,
                        IsXref = IsXref,
                        ReferenceLayers = ReferenceLayers,
                        Chain = chain,
                        _chains = all,
                    };
                    Volatile.Write(ref all[chain], found);
                }

                return found;
            }
        }

        /// <summary>A shared look of the same style, layer and chain flags clipped by <paramref name="clip"/>.</summary>
        public DisplayLook WithClip(DisplayClipRegion clip) =>
            new DisplayLook(Style, Layer)
            {
                BlockClip = clip,
                Chain = Chain,
                IsXref = IsXref,
                ReferenceLayers = ReferenceLayers,
            };

        // The look of the same style, layer and state that marks an item as drawn from an external reference, made once.
        private DisplayLook _xref;

        /// <summary>
        /// The look of the same style and layer, and the same state, of an item drawn as part of an external reference: this look
        /// where it is one already, one shared by every item of this look where this look is shared, and this look changed where
        /// one item holds it alone.
        /// </summary>
        public DisplayLook WithXref()
        {
            if (IsXref)
            {
                return this;
            }

            if (IsOwned)
            {
                IsXref = true;
                return this;
            }

            DisplayLook found = Volatile.Read(ref _xref);

            if (found != null)
            {
                return found;
            }

            lock (ChainLock)
            {
                return _xref
                    ?? (
                        _xref = new DisplayLook(Style, Layer)
                        {
                            BlockClip = BlockClip,
                            PdfClipFrame = PdfClipFrame,
                            IsFrameInside = IsFrameInside,
                            IsClipFrame = IsClipFrame,
                            IsNotPlotted = IsNotPlotted,
                            IsHatchFill = IsHatchFill,
                            IsIsoline = IsIsoline,
                            SnapMeta = SnapMeta,
                            Chain = Chain,
                            IsXref = true,
                            ReferenceLayers = ReferenceLayers,
                        }
                    );
            }
        }

        /// <summary>
        /// The layers of the block references and external references the item stands in, that of each one's own layer, outermost
        /// last, except the layer of the item itself; null for an item that stands in none. The item is not drawn where any of them
        /// is frozen. The array is never changed once it is held.
        /// </summary>
        public string[] ReferenceLayers;

        // The looks of the same style, layer and state that stand in a reference on a layer, by that layer, made as they are asked
        // for, and the last asked for: the items of one reference come one after the other and ask for the same layer.
        private ConcurrentDictionary<string, DisplayLook> _inside;
        private ReferenceLook _lastInside;

        /// <summary>A look made for a reference's layer, kept by the look it was made from.</summary>
        private sealed class ReferenceLook
        {
            public ReferenceLook(string layer, DisplayLook look)
            {
                Layer = layer;
                Look = look;
            }

            public string Layer { get; }

            public DisplayLook Look { get; }
        }

        /// <summary>
        /// The look of the same style, layer and state, that stands in a block reference or an external reference on a layer: this
        /// look where it stands in one on that layer already or the reference is on the item's own layer, one shared by every
        /// item of this look where this look is shared, and this look changed where one item holds it alone.
        /// </summary>
        /// <param name="layer">The layer of the reference.</param>
        public DisplayLook WithReferenceLayer(string layer)
        {
            if (string.IsNullOrEmpty(layer) || string.Equals(layer, Layer, StringComparison.OrdinalIgnoreCase))
            {
                return this;
            }

            string[] held = ReferenceLayers;

            if (held != null && IndexOfLayer(held, layer) >= 0)
            {
                return this;
            }

            if (IsOwned)
            {
                ReferenceLayers = Appended(held, layer);
                return this;
            }

            ReferenceLook last = Volatile.Read(ref _lastInside);

            if (last != null && ReferenceEquals(last.Layer, layer))
            {
                return last.Look;
            }

            ConcurrentDictionary<string, DisplayLook> inside = Volatile.Read(ref _inside);

            if (inside == null)
            {
                Interlocked.CompareExchange(
                    ref _inside,
                    new ConcurrentDictionary<string, DisplayLook>(StringComparer.OrdinalIgnoreCase),
                    null
                );
                inside = _inside;
            }

            if (!inside.TryGetValue(layer, out DisplayLook found))
            {
                found = AddInside(inside, layer, held);
            }

            Volatile.Write(ref _lastInside, new ReferenceLook(layer, found));
            return found;
        }

        // In a method of its own: the lambda reads the layers held, which would be made an object at every call above, 30 MB
        // of a REGEN of a drawing of 1 100 000 items.
        private DisplayLook AddInside(ConcurrentDictionary<string, DisplayLook> inside, string layer, string[] held) =>
            inside.GetOrAdd(layer, key => new DisplayLook(Style, Layer)
            {
                BlockClip = BlockClip,
                PdfClipFrame = PdfClipFrame,
                IsFrameInside = IsFrameInside,
                IsClipFrame = IsClipFrame,
                IsNotPlotted = IsNotPlotted,
                IsHatchFill = IsHatchFill,
                IsIsoline = IsIsoline,
                SnapMeta = SnapMeta,
                IsXref = IsXref,
                Chain = Chain,
                ReferenceLayers = Appended(held, key),
            });

        private static int IndexOfLayer(string[] layers, string layer)
        {
            for (int i = 0; i < layers.Length; i++)
            {
                if (string.Equals(layers[i], layer, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        private static string[] Appended(string[] layers, string layer)
        {
            if (layers == null)
            {
                return new[] { layer };
            }

            var more = new string[layers.Length + 1];
            Array.Copy(layers, more, layers.Length);
            more[layers.Length] = layer;
            return more;
        }

        /// <summary>
        /// The look of an item that has another style which items share (<see cref="DisplayStyle.Reused"/>): the style's own look
        /// of this layer and these flags where the item has nothing else of its own, else a look of one item alone.
        /// </summary>
        /// <param name="style">The style of the new look.</param>
        public DisplayLook WithSharedStyle(DisplayStyle style) =>
            !IsOwned
            && BlockClip == null
            && PdfClipFrame == null
            && !IsFrameInside
            && !IsClipFrame
            && !IsNotPlotted
            && !IsHatchFill
            && !IsIsoline
            && SnapMeta == null
            && !IsXref
            && ReferenceLayers == null
                ? style.LookFor(Layer).WithChain(Chain)
                : WithStyle(style);

        /// <summary>A look of one item alone, of the same layer and state and the same flags, that has another style.</summary>
        /// <param name="style">The style of the new look.</param>
        public DisplayLook WithStyle(DisplayStyle style) =>
            new DisplayLook(style, Layer)
            {
                IsOwned = true,
                BlockClip = BlockClip,
                PdfClipFrame = PdfClipFrame,
                IsFrameInside = IsFrameInside,
                IsClipFrame = IsClipFrame,
                IsNotPlotted = IsNotPlotted,
                IsHatchFill = IsHatchFill,
                IsIsoline = IsIsoline,
                SnapMeta = SnapMeta,
                IsXref = IsXref,
                ReferenceLayers = ReferenceLayers,
                Chain = Chain,
            };

        /// <summary>A look of the same style and layer, and the same state, that one item may change.</summary>
        public DisplayLook Owned() =>
            new DisplayLook(Style, Layer)
            {
                IsOwned = true,
                BlockClip = BlockClip,
                PdfClipFrame = PdfClipFrame,
                IsFrameInside = IsFrameInside,
                IsClipFrame = IsClipFrame,
                IsNotPlotted = IsNotPlotted,
                IsHatchFill = IsHatchFill,
                IsIsoline = IsIsoline,
                SnapMeta = SnapMeta,
                IsXref = IsXref,
                ReferenceLayers = ReferenceLayers,
                Chain = Chain,
            };
    }

    /// <summary>One thing the canvas draws: a chain of segments, an arc, a fill, or a piece of text, in drawing coordinates, with the entity it came from.</summary>
    public abstract class DisplayItem2
    {
        /// <summary>Makes the base of an item.</summary>
        /// <param name="style">How it is drawn.</param>
        /// <param name="handle">The handle of the entity it came from, shared by every item of that entity.</param>
        /// <param name="layer">The layer it is drawn on.</param>
        protected DisplayItem2(DisplayStyle style, string handle, string layer)
        {
            _look = style != null ? style.LookFor(layer) : new DisplayLook(null, layer);
            Handle = handle;
        }

        // The style and the layer of the item, and what few items have: the clip of a block and the flags below. The look is
        // one object that all the items of a style and a layer share, so that an item holds one reference where it held two
        // and the clip and three flags: 16 bytes on each of the 1 780 000 items of a drawing of 1 000 000 entities. An item
        // that sets one of the few gets a look of its own.
        private DisplayLook _look;

        private DisplayLook Owned() => _look.IsOwned ? _look : (_look = _look.Owned());

        /// <summary>Gives the item another style, keeping its layer, its flags and the rest of its look.</summary>
        internal void Restyle(DisplayStyle style) =>
            _look = style.Reused ? _look.WithSharedStyle(style) : _look.WithStyle(style);

        /// <summary>The flags a <see cref="DisplayPolyline2"/> keeps in its look, as <see cref="DisplayLook.Chain"/> says.</summary>
        internal int ChainFlags => _look.Chain;

        /// <summary>Gives the item the look that has the flags of a chain: the one all the chains of those flags, this style and this layer share.</summary>
        internal void SetChainFlags(int flags) => _look = _look.WithChain(flags);

        /// <summary>Gets how the item is drawn.</summary>
        public DisplayStyle Style => _look.Style;

        /// <summary>Gets the handle of the entity the item came from; an entity inside a block gives the handle of the outermost INSERT.</summary>
        public string Handle { get; }

        /// <summary>Gets the layer the item is drawn on.</summary>
        public string Layer => _look.Layer;

        /// <summary>Gets whether the item is drawn as part of an external reference's content, on any layer.</summary>
        internal bool IsXref => _look.IsXref;

        /// <summary>Marks the item as drawn as part of an external reference's content.</summary>
        internal void MarkXref() => _look = _look.WithXref();

        /// <summary>Marks the item as standing in a block reference or an external reference on a layer, nested ones adding their own.</summary>
        /// <param name="layer">The layer of the reference.</param>
        internal void MarkReferenceLayer(string layer) => _look = _look.WithReferenceLayer(layer);

        /// <summary>
        /// Gets whether the item is left out where the layers given are frozen, as in a viewport: its own layer is one of them, or
        /// the layer of a block reference or an external reference it stands in, a reference on a frozen layer showing nothing of
        /// what it holds.
        /// </summary>
        /// <param name="frozen">The layers frozen; null or empty for none.</param>
        internal bool IsHiddenBy(ISet<string> frozen)
        {
            if (frozen == null || frozen.Count == 0)
            {
                return false;
            }

            if (frozen.Contains(Layer ?? string.Empty))
            {
                return true;
            }

            string[] references = _look.ReferenceLayers;

            if (references != null)
            {
                for (int i = 0; i < references.Length; i++)
                {
                    if (frozen.Contains(references[i]))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Gets the box that holds the item.</summary>
        public abstract DisplayBox Bounds { get; }

        /// <summary>
        /// Gets the part of the plane the item is shown in where the block reference it came from is clipped (XCLIP), or one it
        /// stands in is; null for an item that is shown whole. The canvas draws only what is inside it.
        /// </summary>
        public DisplayClipRegion BlockClip
        {
            get => _look.BlockClip;
            internal set
            {
                if (ReferenceEquals(_look.BlockClip, value))
                {
                    return;
                }

                if (
                    value != null
                    && !_look.IsOwned
                    && _look.Style != null
                    && _look.BlockClip == null
                    && _look.PdfClipFrame == null
                    && !_look.IsFrameInside
                    && !_look.IsClipFrame
                    && !_look.IsNotPlotted
                    && !_look.IsHatchFill
                    && !_look.IsIsoline
                    && _look.SnapMeta == null
                )
                {
                    _look = value.LookFor(_look);
                    return;
                }

                if (value != null || _look.IsOwned || _look.BlockClip != null)
                {
                    Owned().BlockClip = value;
                }
            }
        }

        /// <summary>The box that holds what is shown of the item: its <see cref="Bounds"/>, within the box of its <see cref="BlockClip"/> where it has one.</summary>
        internal DisplayBox VisibleBounds => VisibleBoundsIn(BlockClip);

        /// <summary>The box that holds what is shown of the item under <paramref name="clip"/>: its <see cref="Bounds"/>, within the box of <paramref name="clip"/> where it is non-null.</summary>
        internal DisplayBox VisibleBoundsIn(DisplayClipRegion clip)
        {
            DisplayBox box = Bounds;

            if (clip == null)
            {
                return box;
            }

            DisplayBox c = clip.Bounds;
            return box.IsEmpty || c.IsEmpty
                ? DisplayBox.Empty
                : new DisplayBox(
                    Math.Max(box.MinX, c.MinX),
                    Math.Max(box.MinY, c.MinY),
                    Math.Min(box.MaxX, c.MaxX),
                    Math.Min(box.MaxY, c.MaxY)
                );
        }

        /// <summary>
        /// Gets or sets whether the item is a wall, a symbol or words of a feature control frame, which give the snaps no End,
        /// Mid, Center, Quadrant, Nearest or Perpendicular: AutoCAD 2021 gives a frame's End, Mid, Nearest and Perpendicular on
        /// the rectangles of its rows alone (probes GHTQ2 and GHTH2).
        /// </summary>
        internal bool IsFrameInside
        {
            get => _look.IsFrameInside;
            set
            {
                if (value || _look.IsOwned)
                {
                    Owned().IsFrameInside = value;
                }
            }
        }

        /// <summary>Gets whether the item is the frame of a clip boundary (XCLIP), which is drawn over what the reference shows and not clipped by it.</summary>
        public bool IsClipFrame
        {
            get => _look.IsClipFrame;
            internal set
            {
                if (value || _look.IsOwned)
                {
                    Owned().IsClipFrame = value;
                }
            }
        }

        /// <summary>
        /// Gets or sets the PDF underlay clip region whose own boundary frame this item draws, so object snaps suppress a
        /// fake intersection between a clipped PDF stroke and its own clip frame without affecting nested XCLIP blocks or
        /// other lines sharing a block handle.
        /// </summary>
        internal DisplayClipRegion PdfClipFrame
        {
            get => _look.PdfClipFrame;
            set
            {
                if (value != null || _look.IsOwned || _look.PdfClipFrame != null)
                {
                    Owned().PdfClipFrame = value;
                }
            }
        }

        /// <summary>Gets whether the frame of a clip boundary is left out of a plot, as XCLIPFRAME 2 leaves it.</summary>
        public bool IsNotPlotted
        {
            get => _look.IsNotPlotted;
            internal set
            {
                if (value || _look.IsOwned)
                {
                    Owned().IsNotPlotted = value;
                }
            }
        }

        /// <summary>Gets or sets whether a fill belongs to a SOLID/gradient/background HATCH (which AutoCAD 2021 never snaps to).</summary>
        internal bool IsHatchFill
        {
            get => _look.IsHatchFill;
            set
            {
                if (value || _look.IsOwned)
                {
                    Owned().IsHatchFill = value;
                }
            }
        }

        /// <summary>Gets or sets whether the item is an isoline of a solid or a surface, which object snaps do not take but for the centre of a sphere or a torus (<see cref="SnapMeta"/>).</summary>
        internal bool IsIsoline
        {
            get => _look.IsIsoline;
            set
            {
                if (value || _look.IsOwned)
                {
                    Owned().IsIsoline = value;
                }
            }
        }

        /// <summary>Gets or sets optional analytical snap metadata (ellipse, spline, or closed-bulge geometric center).</summary>
        internal DisplaySnapMeta SnapMeta
        {
            get => _look.SnapMeta;
            set
            {
                if (value != null || _look.IsOwned || _look.SnapMeta != null)
                {
                    Owned().SnapMeta = value;
                }
            }
        }

        /// <summary>
        /// A copy of the item moved along X and Y, as the entity it came from would be drawn moved so; null for an item that
        /// is drawn anew rather than moved, as an image.
        /// </summary>
        internal virtual DisplayItem2 Moved(double dx, double dy) => null;

        /// <summary>The numbers of X and Y in turn moved along X and Y.</summary>
        internal static double[] Moved(IReadOnlyList<double> xy, double dx, double dy)
        {
            var moved = new double[xy.Count];

            for (int i = 0; i + 1 < moved.Length; i += 2)
            {
                moved[i] = xy[i] + dx;
                moved[i + 1] = xy[i + 1] + dy;
            }

            return moved;
        }

        /// <summary>Loops moved along X and Y; none kept as none.</summary>
        internal static IReadOnlyList<double[]> Moved(IReadOnlyList<double[]> rings, double dx, double dy)
        {
            if (rings.Count == 0)
            {
                return rings;
            }

            var moved = new double[rings.Count][];

            for (int i = 0; i < moved.Length; i++)
            {
                moved[i] = Moved(rings[i], dx, dy);
            }

            return moved;
        }

        /// <summary>Gets the distance from a point to the item, the shortest to any part that is drawn; the distance to the nearest edge for a fill, nought inside it.</summary>
        /// <param name="x">The X of the point.</param>
        /// <param name="y">The Y of the point.</param>
        /// <returns>The distance.</returns>
        public abstract double DistanceTo(double x, double y);

        /// <summary>Gets whether the item lies wholly inside a box, as a window selection asks.</summary>
        /// <param name="box">The box.</param>
        /// <returns>True when every part of the item is inside.</returns>
        public virtual bool IsInside(DisplayBox box) => box.Contains(Bounds);

        /// <summary>Gets whether any part of the item touches a box, as a crossing selection asks.</summary>
        /// <param name="box">The box.</param>
        /// <returns>True when the item crosses or lies in the box.</returns>
        public virtual bool Touches(DisplayBox box) => box.Intersects(Bounds);

        internal static double SegmentDistance(double px, double py, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax;
            double dy = by - ay;
            double length2 = dx * dx + dy * dy;
            double t = length2 <= 0.0 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((px - ax) * dx + (py - ay) * dy) / length2));
            double qx = ax + t * dx - px;
            double qy = ay + t * dy - py;
            return Math.Sqrt(qx * qx + qy * qy);
        }

        /// <summary>Whether the segment from (ax, ay) to (bx, by) meets a box, including corners and collinear edges (Liang-Barsky).</summary>
        internal static bool SegmentTouchesBox(double ax, double ay, double bx, double by, DisplayBox box) =>
            DisplayClipRegion.SegmentMeets(box, ax, ay, bx, by);

        /// <summary>Whether a point lies inside a closed ring of x, y pairs by the even-odd ray-casting rule.</summary>
        internal static bool PointInRing(double[] ring, double x, double y)
        {
            int n = ring.Length / 2;
            bool inside = false;

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = ring[2 * i];
                double yi = ring[2 * i + 1];
                double xj = ring[2 * j];
                double yj = ring[2 * j + 1];

                if (RayCrossesEdge(xi, yi, xj, yj, x, y))
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>Whether a point lies inside a closed ring of points by the even-odd ray-casting rule.</summary>
        internal static bool PointInRing(IReadOnlyList<GeoPoint2> ring, double x, double y)
        {
            bool inside = false;

            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                GeoPoint2 a = ring[i];
                GeoPoint2 b = ring[j];

                if (RayCrossesEdge(a.X, a.Y, b.X, b.Y, x, y))
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        internal static bool RayCrossesEdge(double xi, double yi, double xj, double yj, double x, double y) =>
            (yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi;

        /// <summary>Computes the circular arc of a bulged 2D segment from (x0, y0) to (x1, y1); false when degenerate or non-finite.</summary>
        internal static bool TryBulgeArc(
            double x0,
            double y0,
            double x1,
            double y1,
            double bulge,
            out double cx,
            out double cy,
            out double radius,
            out double start,
            out double sweep
        )
        {
            cx = x0;
            cy = y0;
            radius = 0.0;
            start = 0.0;
            sweep = 0.0;

            if (!(Math.Abs(bulge) >= 1E-12) || double.IsInfinity(bulge))
            {
                return false;
            }

            double dx = x1 - x0;
            double dy = y1 - y0;
            double chord = Math.Sqrt(dx * dx + dy * dy);

            if (!(chord > 0.0) || double.IsInfinity(chord))
            {
                return false;
            }

            sweep = 4.0 * Math.Atan(bulge);
            double h =
                Math.Abs(bulge) >= 1E8 ? (chord * 0.25) * (1.0 / bulge - bulge) : chord / 2.0 / Math.Tan(sweep / 2.0);
            cx = (x0 + x1) / 2.0 - dy / chord * h;
            cy = (y0 + y1) / 2.0 + dx / chord * h;
            radius = Math.Sqrt((x0 - cx) * (x0 - cx) + (y0 - cy) * (y0 - cy));

            if (
                double.IsNaN(cx)
                || double.IsInfinity(cx)
                || double.IsNaN(cy)
                || double.IsInfinity(cy)
                || !(radius > 0.0)
                || double.IsInfinity(radius)
            )
            {
                cx = x0;
                cy = y0;
                radius = 0.0;
                start = 0.0;
                sweep = 0.0;
                return false;
            }

            start = Math.Atan2(y0 - cy, x0 - cx);
            return !double.IsNaN(start) && !double.IsInfinity(start);
        }
    }

    /// <summary>A chain of straight segments, open or closed: a LINE, a polyline, a flattened spline or ellipse.</summary>
    public sealed class DisplayPolyline2 : DisplayItem2
    {
        // The box of the chain, always. The vertices as X and Y in turn are _xy, but for a chain of two, which is kept as its
        // box and two flags saying which corner each end is at, with no array (_xy is null): a LINE would otherwise be an
        // object of 96 bytes and an array of 56. The box stays at hand, as a view asks it of every item it culls.
        private readonly double[] _xy;
        private readonly double _a;
        private readonly double _b;
        private readonly double _c;
        private readonly double _d;

        // Whether the chain is closed or sampled or the ellipse of a circle, which corner of its box each end of a chain of two
        // is at, and whether it is the dot of a point, are six flags kept in the look the chain shares with the others of its
        // style, layer and flags (ChainFlags), not in six bools: four bools made a chain of 80 bytes where 72 hold the rest,
        // 6 MB in a drawing of a million entities. One byte would not have shrunk it, for an object is made of whole words.
        private const int ClosedFlag = 1;
        private const int SampledFlag = 2;
        private const int FlipXFlag = 4;
        private const int FlipYFlag = 8;
        private const int OvalFlag = 16;
        private const int PointDotFlag = 32;

        /// <summary>Makes a chain.</summary>
        /// <param name="xy">The vertices as X and Y in turn; at least two.</param>
        /// <param name="closed">Whether the last vertex joins the first.</param>
        /// <param name="style">How it is drawn.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="layer">The layer.</param>
        public DisplayPolyline2(double[] xy, bool closed, DisplayStyle style, string handle, string layer)
            : base(style, handle, layer)
        {
            if (xy == null)
            {
                throw new ArgumentNullException(nameof(xy));
            }

            int flags = closed ? ClosedFlag : 0;
            DisplayBox box = DisplayBox.Empty;

            for (int i = 0; i + 1 < xy.Length; i += 2)
            {
                box = box.Add(xy[i], xy[i + 1]);
            }

            _a = box.MinX;
            _b = box.MinY;
            _c = box.MaxX;
            _d = box.MaxY;

            // Two vertices are the box and two flags where they come back from them bit for bit; a NaN among them does not.
            if (
                xy.Length == 4
                && Flipped(xy[0], xy[2], _a, _c, out bool flipX)
                && Flipped(xy[1], xy[3], _b, _d, out bool flipY)
            )
            {
                flags |= (flipX ? FlipXFlag : 0) | (flipY ? FlipYFlag : 0);
            }
            else
            {
                _xy = xy;
            }

            if (flags != 0)
            {
                SetChainFlags(flags);
            }
        }

        /// <summary>
        /// Makes a chain of two vertices, an open one, the way <see cref="DisplayPolyline2(double[], bool, DisplayStyle, string, string)"/>
        /// makes it of the four numbers, but without the array of them: a LINE made the array of 56 bytes to be dropped by the
        /// constructor, 11 MB of the garbage of 200 000 lines. The box, the flags and the array kept for a NaN are the same.
        /// </summary>
        internal DisplayPolyline2(
            double x0,
            double y0,
            double x1,
            double y1,
            DisplayStyle style,
            string handle,
            string layer
        )
            : base(style, handle, layer)
        {
            DisplayBox box = DisplayBox.Empty.Add(x0, y0).Add(x1, y1);
            _a = box.MinX;
            _b = box.MinY;
            _c = box.MaxX;
            _d = box.MaxY;

            if (Flipped(x0, x1, _a, _c, out bool flipX) && Flipped(y0, y1, _b, _d, out bool flipY))
            {
                if (flipX || flipY)
                {
                    SetChainFlags((flipX ? FlipXFlag : 0) | (flipY ? FlipYFlag : 0));
                }

                return;
            }

            _xy = new[] { x0, y0, x1, y1 };
        }

        /// <summary>Whether two numbers are a box's least and greatest, in that order or turned round, bit for bit; false for neither.</summary>
        private static bool Flipped(double first, double second, double min, double max, out bool turned)
        {
            long f = BitConverter.DoubleToInt64Bits(first);
            long s = BitConverter.DoubleToInt64Bits(second);
            long lo = BitConverter.DoubleToInt64Bits(min);
            long hi = BitConverter.DoubleToInt64Bits(max);
            turned = f == hi && s == lo && f != lo;
            return turned || (f == lo && s == hi);
        }

        /// <summary>Gets the vertices as X and Y in turn. A chain of two keeps no list of them, so each ask makes one: ask once and read it.</summary>
        public IReadOnlyList<double> Xy => _xy ?? new[] { VertexX(0), VertexY(0), VertexX(1), VertexY(1) };

        /// <summary>Gets the number of vertices.</summary>
        public int Count => _xy == null ? 2 : _xy.Length / 2;

        /// <summary>The X of a vertex.</summary>
        internal double VertexX(int index) =>
            _xy != null ? _xy[2 * index] : ((index == 0) != ((ChainFlags & FlipXFlag) != 0) ? _a : _c);

        /// <summary>The Y of a vertex.</summary>
        internal double VertexY(int index) =>
            _xy != null ? _xy[2 * index + 1] : ((index == 0) != ((ChainFlags & FlipYFlag) != 0) ? _b : _d);

        /// <summary>Gets whether the last vertex joins the first.</summary>
        public bool Closed => (ChainFlags & ClosedFlag) != 0;

        /// <summary>
        /// Gets whether the vertices are samples along a curve (an ellipse, a spline, an arc drawn under a skew) rather than
        /// corners of the entity, so that object snaps take only the chain's two ends as endpoints and none of its midpoints.
        /// </summary>
        public bool IsSampled
        {
            get => (ChainFlags & SampledFlag) != 0;
            internal set => SetChainFlags(value ? ChainFlags | SampledFlag : ChainFlags & ~SampledFlag);
        }

        /// <summary>
        /// Whether the chain is the ellipse a circle is drawn as, its points an even number at equal steps round it, so that
        /// the first and the one half way are across its centre from each other, which is its CEN.
        /// </summary>
        internal bool IsOval
        {
            get => (ChainFlags & OvalFlag) != 0;
            set => SetChainFlags(value ? ChainFlags | OvalFlag : ChainFlags & ~OvalFlag);
        }

        /// <summary>
        /// Whether the chain of one vertex is the dot of a POINT (PDMODE 0, a point on Defpoints, the centre of a mark), which
        /// the screen draws as one pixel, as AutoCAD 2021 does.
        /// </summary>
        internal bool IsPointDot
        {
            get => (ChainFlags & PointDotFlag) != 0;
            set => SetChainFlags(value ? ChainFlags | PointDotFlag : ChainFlags & ~PointDotFlag);
        }

        /// <inheritdoc/>
        public override DisplayBox Bounds => new DisplayBox(_a, _b, _c, _d);

        internal override DisplayItem2 Moved(double dx, double dy) =>
            new DisplayPolyline2(Moved(Xy, dx, dy), Closed, Style, Handle, Layer)
            {
                IsSampled = IsSampled,
                IsOval = IsOval,
                IsPointDot = IsPointDot,
                SnapMeta = SnapMeta?.Moved(dx, dy),
            };

        /// <inheritdoc/>
        public override double DistanceTo(double x, double y)
        {
            if (_xy == null)
            {
                return SegmentDistance(x, y, VertexX(0), VertexY(0), VertexX(1), VertexY(1));
            }

            double best = double.PositiveInfinity;
            int n = Count;

            if (n == 1)
            {
                return Math.Sqrt((x - _xy[0]) * (x - _xy[0]) + (y - _xy[1]) * (y - _xy[1]));
            }

            for (int i = 0; i + 1 < n; i++)
            {
                best = Math.Min(
                    best,
                    SegmentDistance(x, y, _xy[2 * i], _xy[2 * i + 1], _xy[2 * i + 2], _xy[2 * i + 3])
                );
            }

            if (Closed && n > 2)
            {
                best = Math.Min(best, SegmentDistance(x, y, _xy[2 * n - 2], _xy[2 * n - 1], _xy[0], _xy[1]));
            }

            return best;
        }

        /// <inheritdoc/>
        public override bool Touches(DisplayBox box)
        {
            if (!box.Intersects(Bounds))
            {
                return false;
            }

            if (_xy == null)
            {
                return SegmentTouchesBox(VertexX(0), VertexY(0), VertexX(1), VertexY(1), box);
            }

            int n = Count;

            if (n == 1)
            {
                return box.Contains(_xy[0], _xy[1]);
            }

            for (int i = 0; i + 1 < n; i++)
            {
                if (SegmentTouchesBox(_xy[2 * i], _xy[2 * i + 1], _xy[2 * i + 2], _xy[2 * i + 3], box))
                {
                    return true;
                }
            }

            return Closed && n > 2 && SegmentTouchesBox(_xy[2 * n - 2], _xy[2 * n - 1], _xy[0], _xy[1], box);
        }
    }

    /// <summary>
    /// Separate straight segments drawn alike, each from its own start to its own end: the lines of a hatch's pattern cut by
    /// its loops, kept as one item so that a hatch of 11 000 dashes is one thing to pick and to draw.
    /// </summary>
    public sealed class DisplaySegments2 : DisplayItem2
    {
        /// <summary>
        /// The most segments of a hatch's pattern a list keeps as numbers. Over it they are kept as the stretches its loops
        /// cut (<see cref="DisplayHatchLines"/>) and worked out each time they are read: a set of 4096 takes 128 KB as
        /// numbers, and 500 walls of AR-CONC, 75 540 lines each, took 1.2 GB.
        /// </summary>
        internal const int MostKept = 4096;

        // The numbers, or null where the segments are those of _lines.
        private readonly double[] _xy;
        private readonly DisplayHatchLines _lines;
        private readonly DisplayBox _bounds;

        // The numbers of _lines once asked for, for as long as someone holds them.
        private readonly WeakReference<double[]> _made;

        /// <summary>Makes a set of segments.</summary>
        /// <param name="xy">The segments, four numbers each: the X and Y of the start, then of the end.</param>
        /// <param name="style">How they are drawn.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="layer">The layer.</param>
        public DisplaySegments2(double[] xy, DisplayStyle style, string handle, string layer)
            : base(style, handle, layer)
        {
            _xy = xy ?? throw new ArgumentNullException(nameof(xy));
            DisplayBox box = DisplayBox.Empty;

            for (int i = 0; i + 3 < xy.Length; i += 4)
            {
                box = box.Add(xy[i], xy[i + 1]).Add(xy[i + 2], xy[i + 3]);
            }

            _bounds = box;
        }

        /// <summary>Makes a set of segments kept as the lines of a hatch: their box worked out, their numbers not kept.</summary>
        internal DisplaySegments2(DisplayHatchLines lines, DisplayStyle style, string handle, string layer)
            : base(style, handle, layer)
        {
            _lines = lines;
            _made = new WeakReference<double[]>(null);
            DisplayBox box = DisplayBox.Empty;
            var tally = new DisplayRules.PatternTally();
            lines.Walk(
                (x0, y0, x1, y1) =>
                {
                    box = box.Add(x0, y0).Add(x1, y1);
                    return tally.Add(x0, y0, x1, y1);
                }
            );
            _bounds = box;
            Tally = tally;
        }

        private DisplaySegments2(
            DisplayHatchLines lines,
            DisplayBox bounds,
            DisplayStyle style,
            string handle,
            string layer
        )
            : base(style, handle, layer)
        {
            _lines = lines;
            _made = new WeakReference<double[]>(null);
            _bounds = bounds;
        }

        /// <summary>
        /// Gets the segments, four numbers each: the start's X and Y, then the end's. Those of a large hatch are worked out
        /// when asked for and kept while they are held, so ask once and read what is given.
        /// </summary>
        public IReadOnlyList<double> Xy => _xy ?? Made();

        /// <summary>Gets the number of segments.</summary>
        public int Count => _xy == null ? _lines.Count : _xy.Length / 4;

        /// <summary>
        /// Gets the tally of a large hatch's segments, taken as they were walked for its box, so that the first frame does not
        /// walk them once more; null where there is none, as for a moved list.
        /// </summary>
        internal DisplayRules.PatternTally Tally { get; }

        /// <summary>Gets whether the numbers are at hand: always for a small set, else while someone holds those last asked for.</summary>
        internal bool HasNumbers => Held() != null;

        private double[] Held()
        {
            if (_xy != null)
            {
                return _xy;
            }

            lock (_made)
            {
                return _made.TryGetTarget(out double[] held) ? held : null;
            }
        }

        private double[] Made()
        {
            lock (_made)
            {
                if (!_made.TryGetTarget(out double[] xy))
                {
                    var made = new double[4 * _lines.Count];
                    int at = 0;
                    _lines.Walk(
                        (x0, y0, x1, y1) =>
                        {
                            made[at++] = x0;
                            made[at++] = y0;
                            made[at++] = x1;
                            made[at++] = y1;
                            return true;
                        }
                    );
                    xy = made;
                    _made.SetTarget(xy);
                }

                return xy;
            }
        }

        /// <summary>Gives every segment in order until the visitor says to stop, keeping no numbers.</summary>
        internal void Walk(SegmentVisitor visit)
        {
            double[] xy = Held();

            if (xy == null)
            {
                _lines.Walk(visit);
                return;
            }

            for (int i = 0; i + 3 < xy.Length; i += 4)
            {
                if (!visit(xy[i], xy[i + 1], xy[i + 2], xy[i + 3]))
                {
                    return;
                }
            }
        }

        /// <summary>
        /// Gives, in order, at least every segment whose box meets <paramref name="box"/>; of a large hatch the lines far from
        /// the box are not worked out. What is given has still to be tested.
        /// </summary>
        internal void WalkNear(DisplayBox box, SegmentVisitor visit)
        {
            if (Held() == null)
            {
                _lines.WalkNear(box, visit);
            }
            else
            {
                Walk(visit);
            }
        }

        /// <summary>
        /// The distance from a point to the segments where it is no more than <paramref name="reach"/>, as
        /// <see cref="DistanceTo"/> gives it; else a number over <paramref name="reach"/>.
        /// </summary>
        internal double DistanceWithin(double x, double y, double reach)
        {
            double best = double.PositiveInfinity;
            WalkNear(new DisplayBox(x - reach, y - reach, x + reach, y + reach), (x0, y0, x1, y1) =>
            {
                best = Math.Min(best, SegmentDistance(x, y, x0, y0, x1, y1));
                return true;
            });
            return best;
        }

        /// <summary>
        /// Gets the loops of the hatch the segments are the pattern of, X and Y in turn, as the display list placed them: the
        /// canvas fills them with a tint where the lines come closer than 2 pixels, as a hatch of ANSI31 at spacing 3 does on
        /// a sheet of 80 metres shown whole. Empty where the segments have no loops.
        /// </summary>
        public IReadOnlyList<double[]> Rings { get; internal set; } = Array.Empty<double[]>();

        /// <inheritdoc/>
        public override DisplayBox Bounds => _bounds;

        internal override DisplayItem2 Moved(double dx, double dy)
        {
            IReadOnlyList<double[]> rings = Moved(Rings, dx, dy);

            if (_xy != null)
            {
                return new DisplaySegments2(Moved(_xy, dx, dy), Style, Handle, Layer) { Rings = rings };
            }

            // A sum never turns the order of two numbers round: the box of the moved lines is the box moved.
            DisplayBox moved = _bounds.IsEmpty
                ? _bounds
                : DisplayBox.Empty.Add(_bounds.MinX + dx, _bounds.MinY + dy).Add(_bounds.MaxX + dx, _bounds.MaxY + dy);
            return new DisplaySegments2(_lines.Moved(dx, dy), moved, Style, Handle, Layer) { Rings = rings };
        }

        /// <inheritdoc/>
        public override double DistanceTo(double x, double y)
        {
            double best = double.PositiveInfinity;
            Walk(
                (x0, y0, x1, y1) =>
                {
                    best = Math.Min(best, SegmentDistance(x, y, x0, y0, x1, y1));
                    return true;
                }
            );
            return best;
        }

        /// <inheritdoc/>
        public override bool Touches(DisplayBox box)
        {
            if (!box.Intersects(_bounds))
            {
                return false;
            }

            bool touches = false;
            WalkNear(box, (x0, y0, x1, y1) =>
            {
                touches = SegmentTouchesBox(x0, y0, x1, y1, box);
                return !touches;
            });
            return touches;
        }
    }

    /// <summary>
    /// A line without end: an XLINE, running both ways through its base point, or a RAY, running on from it. Its box reaches
    /// without end the ways it runs, so that every view it crosses draws it and a pick anywhere along it finds it; the box of
    /// its <see cref="DisplayList2"/> holds its base point alone, as AutoCAD's ZOOM Extents does. The canvas draws the part
    /// the view shows (<see cref="TryClip"/>).
    /// </summary>
    public sealed class DisplayRay2 : DisplayItem2
    {
        private readonly DisplayBox _bounds;

        /// <summary>Makes a line without end.</summary>
        /// <param name="x">The X of the base point.</param>
        /// <param name="y">The Y of the base point.</param>
        /// <param name="dx">The X of the way it runs; the way need not be of unit length.</param>
        /// <param name="dy">The Y of the way it runs.</param>
        /// <param name="bothWays">True for an XLINE, which runs both ways; false for a RAY, which runs on from its base point only.</param>
        /// <param name="style">How it is drawn.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="layer">The layer.</param>
        /// <exception cref="ArgumentException">Thrown when the way has no length or is not a finite number.</exception>
        public DisplayRay2(
            double x,
            double y,
            double dx,
            double dy,
            bool bothWays,
            DisplayStyle style,
            string handle,
            string layer
        )
            : base(style, handle, layer)
        {
            double length = Math.Sqrt(dx * dx + dy * dy);

            if (!(length > 0.0) || double.IsInfinity(length))
            {
                throw new ArgumentException("A line without end needs a finite way of some length.", nameof(dx));
            }

            X = x;
            Y = y;
            Dx = dx / length;
            Dy = dy / length;
            IsBothWays = bothWays;
            _bounds = new DisplayBox(Reach(x, Dx, -1.0), Reach(y, Dy, -1.0), Reach(x, Dx, 1.0), Reach(y, Dy, 1.0));
        }

        /// <summary>Gets the X of the base point.</summary>
        public double X { get; }

        /// <summary>Gets the Y of the base point.</summary>
        public double Y { get; }

        /// <summary>Gets the X of the way it runs, of unit length.</summary>
        public double Dx { get; }

        /// <summary>Gets the Y of the way it runs, of unit length.</summary>
        public double Dy { get; }

        /// <summary>Gets whether it runs both ways, as an XLINE; false for a RAY.</summary>
        public bool IsBothWays { get; }

        internal override DisplayItem2 Moved(double dx, double dy) =>
            new DisplayRay2(X + dx, Y + dy, Dx, Dy, IsBothWays, Style, Handle, Layer);

        /// <summary>
        /// Gets the box the line reaches: without end along each axis it runs along, its base point's along one it runs
        /// across. An XLINE level through (200, 300) has the box from minus to plus infinity in X and from 300 to 300 in Y.
        /// </summary>
        public override DisplayBox Bounds => _bounds;

        /// <inheritdoc/>
        public override double DistanceTo(double x, double y)
        {
            double t = (x - X) * Dx + (y - Y) * Dy;

            if (!IsBothWays && t < 0.0)
            {
                t = 0.0;
            }

            double qx = X + t * Dx - x;
            double qy = Y + t * Dy - y;
            return Math.Sqrt(qx * qx + qy * qy);
        }

        /// <inheritdoc/>
        public override bool Touches(DisplayBox box) => TryClip(box, out _, out _, out _, out _);

        /// <summary>
        /// Gets the part of the line inside a box, as the canvas draws it in the view: an XLINE level through (200, 300) in
        /// the box from (500, 290) to (510, 310) is the segment from (500, 300) to (510, 300). The ends run the way the line does.
        /// </summary>
        /// <param name="box">The box.</param>
        /// <param name="x0">The X of the start of the part.</param>
        /// <param name="y0">The Y of the start of the part.</param>
        /// <param name="x1">The X of the end of the part.</param>
        /// <param name="y1">The Y of the end of the part.</param>
        /// <returns>True when the line meets the box; false, the ends nought, when it passes by.</returns>
        public bool TryClip(DisplayBox box, out double x0, out double y0, out double x1, out double y1)
        {
            x0 = y0 = x1 = y1 = 0.0;

            if (box.IsEmpty)
            {
                return false;
            }

            // The distances along the line between which it lies within the box: each pair of sides cuts the range down.
            double from = IsBothWays ? double.NegativeInfinity : 0.0;
            double to = double.PositiveInfinity;

            if (
                !Narrow(X, Dx, box.MinX, box.MaxX, ref from, ref to)
                || !Narrow(Y, Dy, box.MinY, box.MaxY, ref from, ref to)
            )
            {
                return false;
            }

            x0 = X + from * Dx;
            y0 = Y + from * Dy;
            x1 = X + to * Dx;
            y1 = Y + to * Dy;
            return true;
        }

        /// <summary>Cuts the range of distances along the line down to those at which one coordinate lies between two values.</summary>
        private static bool Narrow(double at, double way, double min, double max, ref double from, ref double to)
        {
            if (way == 0.0)
            {
                return at >= min && at <= max;
            }

            double a = (min - at) / way;
            double b = (max - at) / way;
            from = Math.Max(from, Math.Min(a, b));
            to = Math.Min(to, Math.Max(a, b));
            return from <= to;
        }

        /// <summary>How far one coordinate of the line reaches one way along its axis: without end where the line runs that way, else its base point's.</summary>
        private double Reach(double at, double way, double sign)
        {
            if (way == 0.0)
            {
                return at;
            }

            return way * sign > 0.0 || IsBothWays ? sign * double.PositiveInfinity : at;
        }
    }

    /// <summary>An arc of a circle, or a whole circle; the canvas flattens it to the screen's accuracy.</summary>
    public class DisplayArc2 : DisplayItem2
    {
        private readonly DisplayBox _bounds;

        /// <summary>Makes an arc.</summary>
        /// <param name="cx">The X of the centre.</param>
        /// <param name="cy">The Y of the centre.</param>
        /// <param name="radius">The radius.</param>
        /// <param name="start">The angle of its start in radians, from the X axis.</param>
        /// <param name="sweep">The angle it sweeps in radians, positive counter-clockwise; a magnitude of 2 pi or more is a whole circle.</param>
        /// <param name="style">How it is drawn.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="layer">The layer.</param>
        public DisplayArc2(
            double cx,
            double cy,
            double radius,
            double start,
            double sweep,
            DisplayStyle style,
            string handle,
            string layer
        )
            : base(style, handle, layer)
        {
            Cx = cx;
            Cy = cy;
            Radius = radius;
            Start = start;
            Sweep = Math.Abs(sweep) >= 2.0 * Math.PI - 1E-12 ? (sweep < 0.0 ? -2.0 * Math.PI : 2.0 * Math.PI) : sweep;
            _bounds = ComputeBounds();
        }

        /// <summary>Gets the X of the centre.</summary>
        public double Cx { get; }

        /// <summary>Gets the Y of the centre.</summary>
        public double Cy { get; }

        /// <summary>Gets the radius.</summary>
        public double Radius { get; }

        /// <summary>Gets the angle of the start in radians.</summary>
        public double Start { get; }

        /// <summary>Gets the angle swept in radians, positive counter-clockwise.</summary>
        public double Sweep { get; }

        /// <summary>Gets whether the arc is a whole circle.</summary>
        public bool IsCircle => Math.Abs(Sweep) >= 2.0 * Math.PI - 1E-12;

        internal override DisplayItem2 Moved(double dx, double dy) =>
            new DisplayArc2(Cx + dx, Cy + dy, Radius, Start, Sweep, Style, Handle, Layer)
            {
                SnapMeta = SnapMeta?.Moved(dx, dy),
            };

        /// <inheritdoc/>
        public override DisplayBox Bounds => _bounds;

        /// <summary>Gets the angle of a point seen from the centre, as the arc measures its own, within the sweep or not.</summary>
        /// <param name="x">The X of the point.</param>
        /// <param name="y">The Y of the point.</param>
        /// <returns>Whether the point's direction is within the arc's sweep.</returns>
        public bool CoversDirection(double x, double y)
        {
            if (IsCircle)
            {
                return true;
            }

            double angle = Math.Atan2(y - Cy, x - Cx);
            return Covers(angle);
        }

        /// <summary>Gets the point of the arc at an angle.</summary>
        /// <param name="angle">The angle in radians.</param>
        /// <param name="x">The X of the point.</param>
        /// <param name="y">The Y of the point.</param>
        public void PointAt(double angle, out double x, out double y)
        {
            x = Cx + Radius * Math.Cos(angle);
            y = Cy + Radius * Math.Sin(angle);
        }

        /// <inheritdoc/>
        public override double DistanceTo(double x, double y)
        {
            double dx = x - Cx;
            double dy = y - Cy;
            double distance = Math.Sqrt(dx * dx + dy * dy);

            if (IsCircle || CoversDirection(x, y))
            {
                return Math.Abs(distance - Radius);
            }

            PointAt(Start, out double sx, out double sy);
            PointAt(Start + Sweep, out double ex, out double ey);
            return Math.Min(
                Math.Sqrt((x - sx) * (x - sx) + (y - sy) * (y - sy)),
                Math.Sqrt((x - ex) * (x - ex) + (y - ey) * (y - ey))
            );
        }

        /// <inheritdoc/>
        public override bool Touches(DisplayBox box)
        {
            if (!box.Intersects(_bounds))
            {
                return false;
            }

            return ArcTouchesBox(Cx, Cy, Radius, Start, Sweep, box);
        }

        /// <summary>Exact intersection test between a circular arc and an axis-aligned box without chord flattening.</summary>
        internal static bool ArcTouchesBox(
            double cx,
            double cy,
            double radius,
            double start,
            double sweep,
            DisplayBox box
        )
        {
            if (box.IsEmpty || double.IsNaN(cx) || double.IsNaN(cy) || !(radius >= 0.0) || double.IsNaN(sweep))
            {
                return false;
            }

            if (radius == 0.0)
            {
                return box.Contains(cx, cy);
            }

            bool isCircle = Math.Abs(sweep) >= 2.0 * Math.PI - 1E-12;

            if (isCircle)
            {
                if (box.Contains(cx + radius, cy))
                {
                    return true;
                }
            }
            else
            {
                if (
                    box.Contains(cx + radius * Math.Cos(start), cy + radius * Math.Sin(start))
                    || box.Contains(cx + radius * Math.Cos(start + sweep), cy + radius * Math.Sin(start + sweep))
                )
                {
                    return true;
                }
            }

            double from = sweep >= 0.0 ? start : start + sweep;
            double length = Math.Abs(sweep);

            return VerticalEdgeMeetsArc(box.MinX, box.MinY, box.MaxY, cx, cy, radius, isCircle, from, length)
                || VerticalEdgeMeetsArc(box.MaxX, box.MinY, box.MaxY, cx, cy, radius, isCircle, from, length)
                || HorizontalEdgeMeetsArc(box.MinY, box.MinX, box.MaxX, cx, cy, radius, isCircle, from, length)
                || HorizontalEdgeMeetsArc(box.MaxY, box.MinX, box.MaxX, cx, cy, radius, isCircle, from, length);
        }

        private static bool VerticalEdgeMeetsArc(
            double edgeX,
            double minY,
            double maxY,
            double cx,
            double cy,
            double radius,
            bool isCircle,
            double from,
            double length
        )
        {
            double adx = Math.Abs(edgeX - cx);

            if (adx > radius)
            {
                return false;
            }

            double u = adx / radius;
            double dy = radius * Math.Sqrt(Math.Max(0.0, (1.0 - u) * (1.0 + u)));
            double y1 = cy - dy;
            double y2 = cy + dy;

            if (y1 >= minY && y1 <= maxY && (isCircle || AngleInArc(Math.Atan2(y1 - cy, edgeX - cx), from, length)))
            {
                return true;
            }

            return y2 >= minY && y2 <= maxY && (isCircle || AngleInArc(Math.Atan2(y2 - cy, edgeX - cx), from, length));
        }

        private static bool HorizontalEdgeMeetsArc(
            double edgeY,
            double minX,
            double maxX,
            double cx,
            double cy,
            double radius,
            bool isCircle,
            double from,
            double length
        )
        {
            double ady = Math.Abs(edgeY - cy);

            if (ady > radius)
            {
                return false;
            }

            double u = ady / radius;
            double dx = radius * Math.Sqrt(Math.Max(0.0, (1.0 - u) * (1.0 + u)));
            double x1 = cx - dx;
            double x2 = cx + dx;

            if (x1 >= minX && x1 <= maxX && (isCircle || AngleInArc(Math.Atan2(edgeY - cy, x1 - cx), from, length)))
            {
                return true;
            }

            return x2 >= minX && x2 <= maxX && (isCircle || AngleInArc(Math.Atan2(edgeY - cy, x2 - cx), from, length));
        }

        private static bool AngleInArc(double angle, double from, double length)
        {
            double twoPi = 2.0 * Math.PI;
            double delta = angle - from;
            delta -= Math.Floor(delta / twoPi) * twoPi;
            return delta <= length;
        }

        /// <summary>Gets the points of the arc as a chain whose chords stay within a tolerance of it.</summary>
        /// <param name="tolerance">The greatest distance of the arc from a chord, in drawing units.</param>
        /// <returns>The vertices as X and Y in turn, the start first and the end last.</returns>
        public double[] Flatten(double tolerance)
        {
            int n = FlattenedVertexCount(tolerance);
            var xy = new double[2 * n];
            WriteFlattened(n, xy);
            return xy;
        }

        /// <summary>
        /// Writes the flattened vertices of the arc into a caller-owned reusable buffer (growing it when too small) and
        /// returns the vertex count, sharing the exact chord formula of <see cref="Flatten"/> without per-arc allocations.
        /// </summary>
        internal int FlattenInto(double tolerance, ref double[] buffer)
        {
            int n = FlattenedVertexCount(tolerance);
            int needed = 2 * n;

            if (buffer == null || buffer.Length < needed)
            {
                buffer = new double[Math.Max(needed, 128)];
            }

            WriteFlattened(n, buffer);
            return n;
        }

        private int FlattenedVertexCount(double tolerance)
        {
            double r = Math.Max(Radius, 1E-12);
            double step;

            if (!(tolerance > 0.0) || !(Radius > 0.0))
            {
                step = 2.0 * Math.PI / 4096.0;
            }
            else if (tolerance >= r)
            {
                step = Math.PI / 2.0;
            }
            else
            {
                step = Math.Max(2.0 * Math.Acos(1.0 - tolerance / r), 2.0 * Math.PI / 4096.0);
            }

            double count = Math.Ceiling(Math.Abs(Sweep) / step);
            return double.IsNaN(count) || count >= 4096.0 ? 4097 : Math.Max(2, (int)count + 1);
        }

        private void WriteFlattened(int n, double[] xy)
        {
            for (int i = 0; i < n; i++)
            {
                double angle = Start + Sweep * i / (n - 1);
                xy[2 * i] = Cx + Radius * Math.Cos(angle);
                xy[2 * i + 1] = Cy + Radius * Math.Sin(angle);
            }
        }

        private bool Covers(double angle)
        {
            double sweep = Sweep;
            double from = sweep >= 0.0 ? Start : Start + sweep;
            double length = Math.Abs(sweep);
            double delta = angle - from;
            double twoPi = 2.0 * Math.PI;
            delta -= Math.Floor(delta / twoPi) * twoPi;
            return delta <= length;
        }

        private DisplayBox ComputeBounds()
        {
            if (IsCircle)
            {
                return new DisplayBox(Cx - Radius, Cy - Radius, Cx + Radius, Cy + Radius);
            }

            PointAt(Start, out double sx, out double sy);
            PointAt(Start + Sweep, out double ex, out double ey);
            DisplayBox box = DisplayBox.Empty.Add(sx, sy).Add(ex, ey);

            for (int quadrant = 0; quadrant < 4; quadrant++)
            {
                double angle = quadrant * Math.PI / 2.0;

                if (Covers(angle))
                {
                    PointAt(angle, out double qx, out double qy);
                    box = box.Add(qx, qy);
                }
            }

            return box;
        }
    }

    /// <summary>
    /// A circle or an arc whose quadrants are not those of the UCS: one of a turned block reference, or one mirrored. Only
    /// these carry the angle, 8 bytes each; a drawing's other arcs are <see cref="DisplayArc2"/> as they were.
    /// </summary>
    internal sealed class DisplayTurnedArc2 : DisplayArc2
    {
        internal DisplayTurnedArc2(
            double quadrantAngle,
            double cx,
            double cy,
            double radius,
            double start,
            double sweep,
            DisplayStyle style,
            string handle,
            string layer
        )
            : base(cx, cy, radius, start, sweep, style, handle, layer)
        {
            QuadrantAngle = quadrantAngle;
        }

        /// <summary>
        /// The angle of the first quadrant in radians, from the X axis; not a number where the quadrants follow the UCS
        /// mirrored, at the angle of the UCS taken the other way round; positive infinity where the circle or the arc is of a
        /// reference not uniformly scaled, which AutoCAD 2021 gives no QUA, NEA, PER nor TAN.
        /// </summary>
        internal double QuadrantAngle { get; }

        internal override DisplayItem2 Moved(double dx, double dy) =>
            new DisplayTurnedArc2(QuadrantAngle, Cx + dx, Cy + dy, Radius, Start, Sweep, Style, Handle, Layer)
            {
                SnapMeta = SnapMeta?.Moved(dx, dy),
            };
    }

    /// <summary>A filled area: a hatch, a solid, a wipeout. Its rings are filled by the even-odd rule, so a ring inside another is a hole.</summary>
    public class DisplayFill2 : DisplayItem2
    {
        private readonly List<double[]> _rings;
        private readonly DisplayBox _bounds;

        /// <summary>Makes a fill.</summary>
        /// <param name="rings">The rings, each as X and Y in turn, closed implicitly.</param>
        /// <param name="isMask">Whether the fill hides what is under it and is drawn in the background colour (a WIPEOUT) rather than in the style's colour.</param>
        /// <param name="style">How it is drawn.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="layer">The layer.</param>
        public DisplayFill2(IEnumerable<double[]> rings, bool isMask, DisplayStyle style, string handle, string layer)
            : base(style, handle, layer)
        {
            _rings = new List<double[]>(rings);
            IsMask = isMask;
            DisplayBox box = DisplayBox.Empty;

            foreach (double[] ring in _rings)
            {
                for (int i = 0; i + 1 < ring.Length; i += 2)
                {
                    box = box.Add(ring[i], ring[i + 1]);
                }
            }

            _bounds = box;
        }

        /// <summary>Gets the rings, each as X and Y in turn.</summary>
        public IReadOnlyList<double[]> Rings => _rings;

        /// <summary>Gets whether the fill is a mask drawn in the background colour.</summary>
        public bool IsMask { get; }

        /// <summary>
        /// Gets or sets whether the fill is drawn only and ignored by picking, crossing, fence and spatial indexing
        /// (as AutoCAD 2021 treats a filled MLINE's background fill, which does not select under crossing or pick).
        /// </summary>
        internal bool IsDisplayOnly { get; set; }

        /// <summary>
        /// Gets or sets whether picking, crossing, fence and polygon selection take the fill by its outline only, not by
        /// its area (a WIPEOUT, as AutoCAD 2021: a click inside one 100 by 100 takes nothing of it, a click on its edge
        /// takes it, whatever WIPEOUTFRAME is).
        /// </summary>
        internal bool IsOutlineOnly { get; set; }

        /// <inheritdoc/>
        public override DisplayBox Bounds => _bounds;

        internal override DisplayItem2 Moved(double dx, double dy) =>
            new DisplayFill2(Moved(_rings, dx, dy), IsMask, Style, Handle, Layer)
            {
                IsHatchFill = IsHatchFill,
                IsDisplayOnly = IsDisplayOnly,
                IsOutlineOnly = IsOutlineOnly,
            };

        /// <inheritdoc/>
        public override double DistanceTo(double x, double y)
        {
            if (!IsOutlineOnly && Contains(x, y))
            {
                return 0.0;
            }

            double best = double.PositiveInfinity;

            foreach (double[] ring in _rings)
            {
                int n = ring.Length / 2;

                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    best = Math.Min(
                        best,
                        SegmentDistance(x, y, ring[2 * i], ring[2 * i + 1], ring[2 * j], ring[2 * j + 1])
                    );
                }
            }

            return best;
        }

        /// <summary>Gets whether a point is inside the fill by the even-odd rule.</summary>
        /// <param name="x">The X of the point.</param>
        /// <param name="y">The Y of the point.</param>
        /// <returns>True when the point is inside.</returns>
        public bool Contains(double x, double y)
        {
            bool inside = false;

            foreach (double[] ring in _rings)
            {
                if (PointInRing(ring, x, y))
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <inheritdoc/>
        public override bool Touches(DisplayBox box)
        {
            if (!box.Intersects(_bounds))
            {
                return false;
            }

            if (!IsOutlineOnly && (Contains(box.MinX, box.MinY) || Contains(box.MaxX, box.MaxY)))
            {
                return true;
            }

            foreach (double[] ring in _rings)
            {
                int n = ring.Length / 2;

                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;

                    if (SegmentTouchesBox(ring[2 * i], ring[2 * i + 1], ring[2 * j], ring[2 * j + 1], box))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    /// <summary>The nine predefined gradient shapes AutoCAD draws for a gradient HATCH.</summary>
    public enum DisplayGradientKind
    {
        /// <summary>Linear gradient across the area (LINEAR).</summary>
        Linear,

        /// <summary>Cylindrical gradient peaking along the centre line (CYLINDER).</summary>
        Cylinder,

        /// <summary>Inverted cylindrical gradient lowest along the centre line (INVCYLINDER).</summary>
        InvCylinder,

        /// <summary>Spherical radial gradient peaking at the centre (SPHERICAL).</summary>
        Spherical,

        /// <summary>Inverted spherical radial gradient lowest at the centre (INVSPHERICAL).</summary>
        InvSpherical,

        /// <summary>Hemispherical radial gradient peaking toward one side (HEMISPHERICAL).</summary>
        Hemispherical,

        /// <summary>Inverted hemispherical radial gradient (INVHEMISPHERICAL).</summary>
        InvHemispherical,

        /// <summary>Curved radial gradient peaking toward one side (CURVED).</summary>
        Curved,

        /// <summary>Inverted curved radial gradient (INVCURVED).</summary>
        InvCurved,
    }

    /// <summary>
    /// A filled area shaded by a gradient (a gradient HATCH): its rings, its AutoCAD gradient shape, angle, shift, and
    /// colour stops evaluated in 24-bit TrueColor from the core's gradient evaluation. Keeps its TrueColors under a .ctb
    /// plot style table, matching AutoCAD 2021.
    /// </summary>
    public sealed class DisplayGradient2 : DisplayFill2
    {
        private readonly float[] _stopPositions;
        private readonly int[] _stopColors;

        /// <summary>Makes a gradient fill.</summary>
        /// <param name="rings">The rings, each as X and Y in turn, closed implicitly.</param>
        /// <param name="kind">The gradient shape.</param>
        /// <param name="angle">The gradient angle in radians, counter-clockwise in drawing coordinates.</param>
        /// <param name="shift">AutoCAD's gradient shift (0 centred, 1 shifted).</param>
        /// <param name="stopPositions">Ascending stop positions in [0, 1].</param>
        /// <param name="stopColors">24-bit 0xRRGGBB TrueColor for each stop position.</param>
        /// <param name="style">Fallback style (carrying the gradient's middle colour and resolved opacity).</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="layer">The layer.</param>
        public DisplayGradient2(
            IEnumerable<double[]> rings,
            DisplayGradientKind kind,
            double angle,
            float shift,
            float[] stopPositions,
            int[] stopColors,
            DisplayStyle style,
            string handle,
            string layer
        )
            : base(rings, false, style, handle, layer)
        {
            Kind = kind;
            Angle = double.IsNaN(angle) || double.IsInfinity(angle) ? 0.0 : angle;
            Shift = float.IsNaN(shift) || float.IsInfinity(shift) ? 0f : shift;
            _stopPositions = stopPositions != null && stopPositions.Length > 0 ? stopPositions : new[] { 0f, 1f };
            int fallback = style != null ? style.Rgb : 0xFFFFFF;
            _stopColors =
                stopColors != null && stopColors.Length == _stopPositions.Length
                    ? stopColors
                    : new[] { fallback, fallback };
        }

        /// <summary>Gets the gradient shape.</summary>
        public DisplayGradientKind Kind { get; }

        /// <summary>Gets the gradient angle in radians, counter-clockwise in drawing coordinates.</summary>
        public double Angle { get; }

        /// <summary>Gets AutoCAD's gradient shift (0 centred, 1 shifted).</summary>
        public float Shift { get; }

        /// <summary>Gets the ascending stop positions in [0, 1].</summary>
        public IReadOnlyList<float> StopPositions => _stopPositions;

        /// <summary>Gets the 24-bit 0xRRGGBB TrueColor at each stop position.</summary>
        public IReadOnlyList<int> StopColors => _stopColors;

        /// <summary>Gets or sets whether the enclosing block reference mirrored the gradient plane (negative determinant).</summary>
        internal bool IsReflected { get; set; }

        /// <summary>Maps an AutoCAD gradient name (with or without a <c>GR_</c> prefix) to its <see cref="DisplayGradientKind"/>; unknown names fall back to <see cref="DisplayGradientKind.Linear"/>.</summary>
        /// <param name="name">The gradient name from <c>DxfHatch.GradientName</c>.</param>
        /// <returns>The matching <see cref="DisplayGradientKind"/>.</returns>
        public static DisplayGradientKind KindOf(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return DisplayGradientKind.Linear;
            }

            string clean = name.Trim();

            if (clean.StartsWith("GR_", StringComparison.OrdinalIgnoreCase))
            {
                clean = clean.Substring(3);
            }

            switch (clean.ToUpperInvariant())
            {
                case "CYLINDER":
                case "CYLIN":
                    return DisplayGradientKind.Cylinder;
                case "INVCYLINDER":
                case "INVCYL":
                    return DisplayGradientKind.InvCylinder;
                case "SPHERICAL":
                case "SPHER":
                    return DisplayGradientKind.Spherical;
                case "INVSPHERICAL":
                case "INVSPH":
                    return DisplayGradientKind.InvSpherical;
                case "HEMISPHERICAL":
                case "HEMISP":
                    return DisplayGradientKind.Hemispherical;
                case "INVHEMISPHERICAL":
                case "INVHEM":
                    return DisplayGradientKind.InvHemispherical;
                case "CURVED":
                    return DisplayGradientKind.Curved;
                case "INVCURVED":
                case "INVCUR":
                    return DisplayGradientKind.InvCurved;
                default:
                    return DisplayGradientKind.Linear;
            }
        }

        /// <summary>Evaluates the 24-bit 0xRRGGBB colour along the stop ramp at <paramref name="t"/> in [0, 1].</summary>
        /// <param name="t">The normalised position along the gradient, clamped to [0, 1].</param>
        /// <returns>The interpolated 0xRRGGBB colour.</returns>
        public int EvaluateRgb(float t)
        {
            if (_stopColors.Length == 1 || !(t > _stopPositions[0]))
            {
                return _stopColors[0];
            }

            for (int i = 0; i + 1 < _stopPositions.Length; i++)
            {
                float low = _stopPositions[i];
                float high = _stopPositions[i + 1];

                if (t < high && high > low)
                {
                    float f = (t - low) / (high - low);
                    int a = _stopColors[i];
                    int b = _stopColors[i + 1];
                    int r = (int)(((a >> 16) & 0xFF) + (((b >> 16) & 0xFF) - ((a >> 16) & 0xFF)) * f);
                    int g = (int)(((a >> 8) & 0xFF) + (((b >> 8) & 0xFF) - ((a >> 8) & 0xFF)) * f);
                    int bl = (int)((a & 0xFF) + ((b & 0xFF) - (a & 0xFF)) * f);
                    return (Math.Max(0, Math.Min(255, r)) << 16)
                        | (Math.Max(0, Math.Min(255, g)) << 8)
                        | Math.Max(0, Math.Min(255, bl));
                }
            }

            return _stopColors[_stopColors.Length - 1];
        }

        internal override DisplayItem2 Moved(double dx, double dy) =>
            new DisplayGradient2(
                Moved(Rings, dx, dy),
                Kind,
                Angle,
                Shift,
                _stopPositions,
                _stopColors,
                Style,
                Handle,
                Layer
            )
            {
                IsReflected = IsReflected,
                IsHatchFill = IsHatchFill,
            };
    }

    /// <summary>A piece of text, placed by the point its alignment names; the canvas measures and draws it in a font.</summary>
    public sealed class DisplayText2 : DisplayItem2
    {
        private static readonly long OneBits = BitConverter.DoubleToInt64Bits(1.0);

        private DisplayBox _bounds;

        // The alignment, 0 to 2 along and 0 to 3 up as documented: four bytes of the object where two integers take eight.
        private readonly short _horizontal;
        private readonly short _vertical;
        private readonly bool _backward;

        // What few texts have, in one object made when one is set: an SHX text's strokes, a MTEXT's parts, a measured width and
        // depth, a slant, a width factor other than 1 and the bold and italic of a run. A plain text holds one reference
        // where these took 64 bytes.
        private Extra _extra;

        private sealed class Extra
        {
            public IReadOnlyList<double[]> Strokes;
            public IReadOnlyList<DisplayItem2> Parts;
            public double Width = double.NaN;
            public double Descent;
            public double Oblique;
            public double WidthFactor = 1.0;
            public bool IsBold;
            public bool IsItalic;
            public bool IsVertical;
            public bool HasLocalFrame;
            public double FrameX0;
            public double FrameY0;
            public double FrameX1;
            public double FrameY1;

            public Extra Copy() => (Extra)MemberwiseClone();
        }

        private Extra MakeExtra() => _extra ?? (_extra = new Extra());

        internal double MeasuredWidth => _extra == null ? double.NaN : _extra.Width;

        private double Descent => _extra == null ? 0.0 : _extra.Descent;

        /// <summary>Makes a piece of text.</summary>
        /// <param name="text">The text, one or more lines separated by line feeds, with the format codes of an MTEXT already taken out.</param>
        /// <param name="x">The X of the alignment point.</param>
        /// <param name="y">The Y of the alignment point.</param>
        /// <param name="height">The height of a capital letter.</param>
        /// <param name="rotation">The angle of the baseline in radians.</param>
        /// <param name="widthFactor">The width of a letter relative to its height's usual width; 1 is the font's own.</param>
        /// <param name="horizontal">Where the point lies along the text: 0 left, 1 centre, 2 right.</param>
        /// <param name="vertical">Where the point lies up the text: 0 baseline, 1 bottom, 2 middle, 3 top.</param>
        /// <param name="style">How it is drawn.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="layer">The layer.</param>
        /// <param name="fontName">The font of its text style: the typeface a TrueType style names (Arial), else the file of its font
        /// (romans.shx, arial.ttf); null or empty for the canvas's own.</param>
        /// <param name="oblique">How far the letters lean, in radians clockwise from upright: 0.2618 for the 15 degrees of an
        /// italic look.</param>
        public DisplayText2(
            string text,
            double x,
            double y,
            double height,
            double rotation,
            double widthFactor,
            int horizontal,
            int vertical,
            DisplayStyle style,
            string handle,
            string layer,
            string fontName,
            double oblique
        )
            : this(
                text,
                x,
                y,
                height,
                rotation,
                widthFactor,
                horizontal,
                vertical,
                style,
                handle,
                layer,
                fontName,
                oblique,
                false
            ) { }

        /// <summary>Makes a piece of text that may be drawn backwards, as text in a mirrored block is.</summary>
        /// <param name="text">The text, one or more lines separated by line feeds.</param>
        /// <param name="x">The X of the alignment point.</param>
        /// <param name="y">The Y of the alignment point.</param>
        /// <param name="height">The height of a capital letter.</param>
        /// <param name="rotation">The angle of the baseline in radians.</param>
        /// <param name="widthFactor">The width of a letter relative to its height's usual width; 1 is the font's own.</param>
        /// <param name="horizontal">Where the point lies along the text: 0 left, 1 centre, 2 right.</param>
        /// <param name="vertical">Where the point lies up the text: 0 baseline, 1 bottom, 2 middle, 3 top.</param>
        /// <param name="style">How it is drawn.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="layer">The layer.</param>
        /// <param name="fontName">The font of its text style; null or empty for the canvas's own.</param>
        /// <param name="oblique">How far the letters lean, in radians clockwise from upright.</param>
        /// <param name="backward">Whether it is drawn backwards: see <see cref="IsBackward"/>.</param>
        public DisplayText2(
            string text,
            double x,
            double y,
            double height,
            double rotation,
            double widthFactor,
            int horizontal,
            int vertical,
            DisplayStyle style,
            string handle,
            string layer,
            string fontName,
            double oblique,
            bool backward
        )
            : base(style, handle, layer)
        {
            _backward = backward;
            FontName = string.IsNullOrEmpty(fontName) ? null : fontName;

            if (BitConverter.DoubleToInt64Bits(oblique) != 0L)
            {
                MakeExtra().Oblique = oblique;
            }

            Text = text ?? string.Empty;
            X = x;
            Y = y;
            Height = height;
            Rotation = rotation;
            double factor = !(widthFactor > 0.0) || double.IsInfinity(widthFactor) ? 1.0 : widthFactor;

            if (BitConverter.DoubleToInt64Bits(factor) != OneBits)
            {
                MakeExtra().WidthFactor = factor;
            }

            _horizontal = (short)horizontal;
            _vertical = (short)vertical;
            _bounds = ComputeBounds();
        }

        /// <summary>A text drawn as the strokes of its SHX font's letters, its width measured from their advances and its depth below the baseline the font's.</summary>
        internal DisplayText2(
            string text,
            double x,
            double y,
            double height,
            double rotation,
            double widthFactor,
            int horizontal,
            int vertical,
            DisplayStyle style,
            string handle,
            string layer,
            string fontName,
            double oblique,
            bool backward,
            IReadOnlyList<double[]> strokes,
            double width,
            double descent,
            bool isVertical = false,
            bool hasLocalFrame = false,
            double frameX0 = 0.0,
            double frameY0 = 0.0,
            double frameX1 = 0.0,
            double frameY1 = 0.0
        )
            : this(
                text,
                x,
                y,
                height,
                rotation,
                widthFactor,
                horizontal,
                vertical,
                style,
                handle,
                layer,
                fontName,
                oblique,
                backward
            )
        {
            Extra extra = MakeExtra();
            extra.Strokes = strokes;
            extra.Width = width;
            extra.Descent = descent;
            extra.IsVertical = isVertical;

            if (hasLocalFrame)
            {
                extra.HasLocalFrame = true;
                extra.FrameX0 = frameX0;
                extra.FrameY0 = frameY0;
                extra.FrameX1 = frameX1;
                extra.FrameY1 = frameY1;
            }

            DisplayBox box = ComputeBounds();

            foreach (double[] stroke in strokes)
            {
                for (int i = 0; i + 1 < stroke.Length; i += 2)
                {
                    box = box.Add(stroke[i], stroke[i + 1]);
                }
            }

            _bounds = box;
        }

        /// <summary>
        /// Gets the strokes of the letters where the text is drawn in an SHX font, each a polyline of x, y pairs in the
        /// drawing's coordinates, the text's height, width factor, slant, alignment, angle and turning over already taken,
        /// then the lines a TEXT's <c>%%U</c>, <c>%%K</c> and <c>%%O</c> draw under, through and over its letters, one
        /// segment each; null where the canvas draws the text in <see cref="FontName"/>.
        /// </summary>
        public IReadOnlyList<double[]> Strokes => _extra?.Strokes;

        /// <summary>Gets the text.</summary>
        public string Text { get; }

        /// <summary>Gets the X of the alignment point.</summary>
        public double X { get; }

        /// <summary>Gets the Y of the alignment point.</summary>
        public double Y { get; }

        /// <summary>Gets the height of a capital letter.</summary>
        public double Height { get; }

        /// <summary>Gets the angle of the baseline in radians.</summary>
        public double Rotation { get; }

        /// <summary>Gets the width factor.</summary>
        public double WidthFactor => _extra == null ? 1.0 : _extra.WidthFactor;

        /// <summary>Gets where the point lies along the text: 0 left, 1 centre, 2 right.</summary>
        public int Horizontal => _horizontal;

        /// <summary>Gets where the point lies up the text: 0 baseline, 1 bottom, 2 middle, 3 top.</summary>
        public int Vertical => _vertical;

        /// <summary>Gets the font of the text's style, a typeface or a font file; null for the canvas's own.</summary>
        public string FontName { get; }

        /// <summary>Gets how far the letters lean, in radians clockwise from upright.</summary>
        public double Oblique => _extra == null ? 0.0 : _extra.Oblique;

        /// <summary>
        /// Gets what an MTEXT is drawn as, in place of <see cref="Text"/> drawn whole: its mask (a <see cref="DisplayFill2"/>)
        /// and its frame first, then a text for each run of each line where AutoCAD sets it, in its own font, face, height,
        /// width, slant and colour, the parts of a stacked fraction among them, and a line under, over or through a run its
        /// codes line and for the bar of a fraction; null for a TEXT, drawn whole. The text keeps its words, height and
        /// attachment as one text has them, for what reads it; its box is that of the parts. "AB{\C1;CD}" 2.5 high is drawn
        /// as AB in the MTEXT's colour and CD in red after it; "II II II" 20 wide in letters 10 high as "II II" and, 16.67
        /// below it, "II".
        /// </summary>
        public IReadOnlyList<DisplayItem2> Parts => _extra?.Parts;

        /// <summary>
        /// Gets whether the words are those of a field, which the canvas draws on a grey ground that is not plotted, as AutoCAD does
        /// where FIELDDISPLAY is 1; the ground covers the box of the text.
        /// </summary>
        public bool IsField { get; internal set; }

        /// <summary>
        /// Gets whether the text is shown as its box alone, as AutoCAD shows it where QTEXTMODE is 1: the canvas draws the
        /// rectangle that holds its lines, in the text's colour, and not its letters. The words stay for what reads them.
        /// </summary>
        public bool IsQuick { get; internal set; }

        /// <summary>
        /// Gets whether the text is one of a complex linetype's, set along a line at the places its pattern was laid out for: the
        /// canvas leaves it out inside a viewport that does not draw the pattern as it was laid out.
        /// </summary>
        internal bool IsLinetypeText { get; set; }

        /// <summary>Gets whether the letters are a TEXT's, which are measured with those of a font linked to the face (<see cref="CadTextInk.Of"/>).</summary>
        internal bool IsOfText { get; set; }

        /// <summary>
        /// Gets the family of the linked font a letter of a TEXT is taken from, null for one that is not; null where no letter
        /// of the words can be (<see cref="CadTextInk.LinkedFamilyOf"/>).
        /// </summary>
        internal Func<int, string> LinkedFamily { get; set; }

        /// <summary>Gets whether the canvas draws the letters in the bold face of <see cref="FontName"/>, as a run of an MTEXT coded <c>|b1</c> is drawn.</summary>
        public bool IsBold
        {
            get => _extra != null && _extra.IsBold;
            internal set
            {
                if (value || _extra != null)
                {
                    MakeExtra().IsBold = value;
                }
            }
        }

        /// <summary>Gets whether the canvas draws the letters in the italic face of <see cref="FontName"/>, as a run of an MTEXT coded <c>|i1</c> is drawn.</summary>
        public bool IsItalic
        {
            get => _extra != null && _extra.IsItalic;
            internal set
            {
                if (value || _extra != null)
                {
                    MakeExtra().IsItalic = value;
                }
            }
        }

        /// <summary>
        /// Gets whether the text is drawn backwards: laid out and drawn as always in its own frame (along <see cref="Rotation"/>
        /// and up it), that frame then turned over along its baseline, so that the letters run against <see cref="Rotation"/>
        /// and read as in a mirror. A text in a block inserted mirrored, written backwards or upside down is drawn so; a canvas
        /// draws it by scaling its frame by -1 along the baseline after turning it.
        /// </summary>
        public bool IsBackward => _backward;

        /// <summary>Gets whether the text is laid out vertically in an SHX style (letters stacked top to bottom).</summary>
        internal bool IsVertical => _extra != null && _extra.IsVertical;

        /// <summary>Gets the number of lines of the text.</summary>
        public int LineCount
        {
            get
            {
                int lines = 1;

                foreach (char c in Text)
                {
                    if (c == '\n')
                    {
                        lines++;
                    }
                }

                return lines;
            }
        }

        /// <summary>
        /// Gets the width the text is taken to have for picking and extents: of its widest line, by the advances of its letters
        /// where it is drawn in an SHX font (<see cref="Strokes"/>); else from its height and the number of its letters, 0.6 of
        /// the height a letter, as a monospace font would, the canvas measuring the real width.
        /// </summary>
        public double EstimatedWidth
        {
            get
            {
                double measured = MeasuredWidth;

                if (!double.IsNaN(measured))
                {
                    return measured;
                }

                // The longest line, found by a walk of the letters where a split of the words made a string for each line.
                int longest = 0;
                int length = 0;

                foreach (char c in Text)
                {
                    if (c == '\n')
                    {
                        longest = Math.Max(longest, length);
                        length = 0;
                    }
                    else
                    {
                        length++;
                    }
                }

                longest = Math.Max(longest, length);
                return longest * Height * 0.6 * WidthFactor;
            }
        }

        /// <inheritdoc/>
        public override DisplayBox Bounds => _bounds;

        /// <summary>
        /// A copy of the text moved along X and Y: its point, the strokes of its letters and its parts moved, its words, font
        /// and measure kept, so that a text of 3 000 letters is moved by adding to 6 000 numbers and not laid out again.
        /// Null where a part of it cannot be moved.
        /// </summary>
        internal override DisplayItem2 Moved(double dx, double dy)
        {
            List<DisplayItem2> parts = null;

            if (Parts != null)
            {
                parts = new List<DisplayItem2>(Parts.Count);

                foreach (DisplayItem2 part in Parts)
                {
                    DisplayItem2 moved = part.Moved(dx, dy);

                    if (moved == null)
                    {
                        return null;
                    }

                    parts.Add(moved);
                }
            }

            return new DisplayText2(this, dx, dy, Strokes == null ? null : Moved(Strokes, dx, dy), parts);
        }

        /// <summary>A copy of a text moved along X and Y, with its strokes and parts already moved; its box is the text's moved.</summary>
        private DisplayText2(
            DisplayText2 from,
            double dx,
            double dy,
            IReadOnlyList<double[]> strokes,
            IReadOnlyList<DisplayItem2> parts
        )
            : base(from.Style, from.Handle, from.Layer)
        {
            IsField = from.IsField;
            IsQuick = from.IsQuick;
            IsLinetypeText = from.IsLinetypeText;
            IsOfText = from.IsOfText;
            LinkedFamily = from.LinkedFamily;
            _backward = from._backward;
            FontName = from.FontName;
            Text = from.Text;
            X = from.X + dx;
            Y = from.Y + dy;
            Height = from.Height;
            Rotation = from.Rotation;
            _horizontal = from._horizontal;
            _vertical = from._vertical;
            if (from._extra != null || strokes != null || parts != null)
            {
                Extra extra = from._extra == null ? new Extra() : from._extra.Copy();
                extra.Strokes = strokes;
                extra.Parts = parts;
                _extra = extra;
            }
            IsFrameInside = from.IsFrameInside;
            DisplayBox box = from._bounds;
            _bounds = new DisplayBox(box.MinX + dx, box.MinY + dy, box.MaxX + dx, box.MaxY + dy);
        }

        /// <summary>Gives the text the parts it is drawn as (<see cref="Parts"/>), its box that of the parts; its own where none has a box.</summary>
        internal void SetParts(IReadOnlyList<DisplayItem2> parts)
        {
            MakeExtra().Parts = parts;
            DisplayBox all = DisplayBox.Empty;
            bool any = false;

            foreach (DisplayItem2 part in parts)
            {
                DisplayBox box = part.Bounds;

                if (!box.IsEmpty && box.Width >= 0.0 && box.Height >= 0.0)
                {
                    all = all.Union(box);
                    any = true;
                }
            }

            if (any)
            {
                _bounds = all;
            }
        }

        /// <summary>Gives a text the canvas draws its measured width and its depth below the baseline, for picking and extents, where the letters of its font's file were measured.</summary>
        internal void SetMeasure(double width, double descent)
        {
            Extra extra = MakeExtra();
            extra.Width = width;
            extra.Descent = descent;
            _bounds = ComputeBounds();
        }

        /// <inheritdoc/>
        public override double DistanceTo(double x, double y)
        {
            if (Parts != null)
            {
                double nearest = double.PositiveInfinity;

                foreach (DisplayItem2 part in Parts)
                {
                    nearest = Math.Min(nearest, part.DistanceTo(x, y));
                }

                return nearest;
            }

            // The text's box in its own frame: along the baseline and up it.
            double cos = Math.Cos(-Rotation);
            double sin = Math.Sin(-Rotation);
            double lx = (x - X) * cos - (y - Y) * sin;
            double ly = (x - X) * sin + (y - Y) * cos;
            GetFrame(out double x0, out double y0, out double x1, out double y1);
            double dx = Math.Max(Math.Max(x0 - lx, lx - x1), 0.0);
            double dy = Math.Max(Math.Max(y0 - ly, ly - y1), 0.0);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <inheritdoc/>
        public override bool Touches(DisplayBox box)
        {
            if (box.IsEmpty || !box.Intersects(_bounds))
            {
                return false;
            }

            if (Parts != null)
            {
                foreach (DisplayItem2 part in Parts)
                {
                    if (part.Touches(box))
                    {
                        return true;
                    }
                }

                return false;
            }

            GetFrame(out double x0, out double y0, out double x1, out double y1);
            double cos = Math.Cos(Rotation);
            double sin = Math.Sin(Rotation);
            double c0x = X + x0 * cos - y0 * sin;
            double c0y = Y + x0 * sin + y0 * cos;
            double c1x = X + x1 * cos - y0 * sin;
            double c1y = Y + x1 * sin + y0 * cos;
            double c2x = X + x1 * cos - y1 * sin;
            double c2y = Y + x1 * sin + y1 * cos;
            double c3x = X + x0 * cos - y1 * sin;
            double c3y = Y + x0 * sin + y1 * cos;

            if (
                SegmentTouchesBox(c0x, c0y, c1x, c1y, box)
                || SegmentTouchesBox(c1x, c1y, c2x, c2y, box)
                || SegmentTouchesBox(c2x, c2y, c3x, c3y, box)
                || SegmentTouchesBox(c3x, c3y, c0x, c0y, box)
            )
            {
                return true;
            }

            // Box lies wholly inside the rotated text frame iff one corner of the box does.
            double lx = (box.MinX - X) * cos + (box.MinY - Y) * sin;
            double ly = -(box.MinX - X) * sin + (box.MinY - Y) * cos;
            return lx >= x0 && lx <= x1 && ly >= y0 && ly <= y1;
        }

        /// <summary>
        /// Gets the text's box in its own frame, the origin its alignment point, x along the baseline and y up it: from x0 to x1
        /// the width of its words as the justification puts it, from y0, the foot of the letters that reach below the baseline,
        /// to y1, the top of its first line.
        /// </summary>
        internal void GetFrame(out double x0, out double y0, out double x1, out double y1)
        {
            if (_extra != null && _extra.HasLocalFrame)
            {
                x0 = _extra.FrameX0;
                y0 = _extra.FrameY0;
                x1 = _extra.FrameX1;
                y1 = _extra.FrameY1;
                return;
            }

            double width = EstimatedWidth;
            x0 =
                Horizontal == 0 ? 0.0
                : Horizontal == 1 ? -width / 2.0
                : -width;
            x1 = x0 + width;

            if (IsBackward)
            {
                double left = -x1;
                x1 = -x0;
                x0 = left;
            }

            // The block of lines in its own frame: the first line's capitals reach up to Height, the last baseline is
            // (lines - 1) line steps below the first, and an SHX font's letters down to its depth below that; the vertical mode
            // then says which of its levels is at nought, the bottom that depth.
            double descent = Descent;
            double top = Height;
            double bottom = -(LineCount - 1) * 1.25 * Height;
            double shift =
                Vertical == 0 ? 0.0
                : Vertical == 1 ? -(bottom - descent)
                : Vertical == 2 ? -(top + bottom) / 2.0
                : -top;
            y0 = bottom - descent + shift;
            y1 = top + shift;
        }

        /// <summary>Gets whether a point lies inside or on the boundary of this text's rotated box (not recursing into <see cref="Parts"/>).</summary>
        internal bool Contains(double x, double y)
        {
            double cos = Math.Cos(-Rotation);
            double sin = Math.Sin(-Rotation);
            double lx = (x - X) * cos - (y - Y) * sin;
            double ly = (x - X) * sin + (y - Y) * cos;
            GetFrame(out double x0, out double y0, out double x1, out double y1);
            return lx >= x0 && lx <= x1 && ly >= y0 && ly <= y1;
        }

        /// <summary>Gets the four corners of this text's rotated box as x, y pairs (not recursing into <see cref="Parts"/>).</summary>
        internal double[] Corners()
        {
            GetFrame(out double x0, out double y0, out double x1, out double y1);
            double cos = Math.Cos(Rotation);
            double sin = Math.Sin(Rotation);
            return new[]
            {
                X + x0 * cos - y0 * sin,
                Y + x0 * sin + y0 * cos,
                X + x1 * cos - y0 * sin,
                Y + x1 * sin + y0 * cos,
                X + x1 * cos - y1 * sin,
                Y + x1 * sin + y1 * cos,
                X + x0 * cos - y1 * sin,
                Y + x0 * sin + y1 * cos,
            };
        }

        private DisplayBox ComputeBounds()
        {
            GetFrame(out double x0, out double y0, out double x1, out double y1);
            double cos = Math.Cos(Rotation);
            double sin = Math.Sin(Rotation);
            DisplayBox box = DisplayBox.Empty;

            // The four corners in the order they were taken from the arrays this made for each text (five of them, 190 bytes).
            box = box.Add(X + x0 * cos - y0 * sin, Y + x0 * sin + y0 * cos);
            box = box.Add(X + x1 * cos - y0 * sin, Y + x1 * sin + y0 * cos);
            box = box.Add(X + x1 * cos - y1 * sin, Y + x1 * sin + y1 * cos);
            box = box.Add(X + x0 * cos - y1 * sin, Y + x0 * sin + y1 * cos);
            return box;
        }
    }

    /// <summary>
    /// The picture of an IMAGE: the file it shows laid on the parallelogram of its corner and its two sides, clipped by its
    /// boundary. A picture of 40 by 30 pixels placed at (10, 20) with a pixel 0.25 across is the parallelogram from (10, 20)
    /// along (10, 0) and (0, 7.5). It is never picked by a point: the frame drawn as its own item is, as AutoCAD picks an
    /// image by its frame; a window or a crossing takes it by its box.
    /// </summary>
    public sealed class DisplayImage2 : DisplayItem2
    {
        private readonly DisplayBox _bounds;

        /// <summary>Makes the picture of an image.</summary>
        /// <param name="x">The X of the corner the picture's lower left pixel sits at.</param>
        /// <param name="y">The Y of that corner.</param>
        /// <param name="ux">The X of the side along the picture's width, the whole of it.</param>
        /// <param name="uy">The Y of that side.</param>
        /// <param name="vx">The X of the side up the picture's height, the whole of it.</param>
        /// <param name="vy">The Y of that side.</param>
        /// <param name="clip">The rings it is clipped by, each as X and Y in turn; null where it shows the whole picture.</param>
        /// <param name="clipInverted">Whether it shows what lies outside the rings rather than inside.</param>
        /// <param name="filePath">The full path of the picture file found; null where none was found or it is unloaded.</param>
        /// <param name="fileName">The path the drawing names the picture by, shown in the frame of one not found.</param>
        /// <param name="style">How its frame is drawn.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="layer">The layer.</param>
        public DisplayImage2(
            double x,
            double y,
            double ux,
            double uy,
            double vx,
            double vy,
            IReadOnlyList<double[]> clip,
            bool clipInverted,
            string filePath,
            string fileName,
            DisplayStyle style,
            string handle,
            string layer
        )
            : base(style, handle, layer)
        {
            X = x;
            Y = y;
            Ux = ux;
            Uy = uy;
            Vx = vx;
            Vy = vy;
            Clip = clip;
            IsClipInverted = clipInverted;
            FilePath = filePath;
            FileName = fileName ?? string.Empty;
            DisplayBox box = DisplayBox.Empty;

            if (clip != null && !clipInverted)
            {
                foreach (double[] ring in clip)
                {
                    for (int i = 0; i + 1 < ring.Length; i += 2)
                    {
                        box = box.Add(ring[i], ring[i + 1]);
                    }
                }
            }

            if (box.IsEmpty)
            {
                box = box.Add(x, y).Add(x + ux, y + uy).Add(x + ux + vx, y + uy + vy).Add(x + vx, y + vy);
            }

            _bounds = box;
        }

        /// <summary>Gets the X of the corner the picture's lower left pixel sits at.</summary>
        public double X { get; }

        /// <summary>Gets the Y of that corner.</summary>
        public double Y { get; }

        /// <summary>Gets the X of the side along the picture's width.</summary>
        public double Ux { get; }

        /// <summary>Gets the Y of the side along the picture's width.</summary>
        public double Uy { get; }

        /// <summary>Gets the X of the side up the picture's height.</summary>
        public double Vx { get; }

        /// <summary>Gets the Y of the side up the picture's height.</summary>
        public double Vy { get; }

        /// <summary>Gets the rings the picture is clipped by, each as X and Y in turn; null where it shows the whole picture.</summary>
        public IReadOnlyList<double[]> Clip { get; }

        /// <summary>Gets whether the picture shows what lies outside its rings rather than inside.</summary>
        public bool IsClipInverted { get; }

        /// <summary>Gets the full path of the picture file found; null where none was found or the picture is unloaded.</summary>
        public string FilePath { get; }

        /// <summary>Gets the path the drawing names the picture by.</summary>
        public string FileName { get; }

        /// <summary>Gets whether the picture's transparent pixels let what is under it show (the IMAGE's transparency on).</summary>
        public bool IsTransparent { get; internal set; }

        /// <summary>
        /// Gets whether the picture is bitonal, one bit a pixel as a scanned drawing is: its dark pixels are then drawn in the
        /// colour of the image object and its light ones are the background, which transparency lets what is under it show.
        /// </summary>
        public bool IsBitonal { get; internal set; }

        /// <summary>
        /// Gets whether the picture is drawn with the quality Draft, each pixel a square, rather than High, the pixels blended
        /// where the picture is scaled (the drawing's IMAGEQUALITY).
        /// </summary>
        public bool IsDraft { get; internal set; }

        /// <summary>Gets the brightness of the picture, 0 to 100, 50 as it is.</summary>
        public int Brightness { get; internal set; } = 50;

        /// <summary>Gets the contrast of the picture, 0 to 100, 50 as it is.</summary>
        public int Contrast { get; internal set; } = 50;

        /// <summary>Gets how far the picture is faded into the background, 0 to 100, 0 not at all.</summary>
        public int Fade { get; internal set; }

        /// <summary>Gets the time the picture file was last written, in ticks, when the item was made, so that a picture changed on disk is read again; nought for none.</summary>
        public long FileStamp { get; internal set; }

        /// <inheritdoc/>
        public override DisplayBox Bounds => _bounds;

        /// <summary>
        /// Gets the bytes of the picture of an OLE frame, which the renderer decodes in place of a file: a bitmap file, or a
        /// metafile (a placeable one or an enhanced one) that <see cref="PictureKey"/> says is to be played into a bitmap first;
        /// null for the picture of an IMAGE, which is read from <see cref="FilePath"/>.
        /// </summary>
        public byte[] Picture { get; internal set; }

        /// <summary>Gets what tells the bytes of <see cref="Picture"/> from any others, so that a picture is decoded once however many drawings hold it.</summary>
        public string PictureKey { get; internal set; }

        /// <summary>Gets whether a plot draws the picture in black and white, as the plot quality Monochrome of an OLE frame says.</summary>
        public bool IsMonochrome { get; internal set; }

        /// <summary>Gets whether a point on the picture picks it, as it does for an OLE frame; an IMAGE is picked by its frame alone.</summary>
        public bool IsPickedInside { get; internal set; }

        internal bool Contains(double x, double y)
        {
            if (Clip != null && Clip.Count > 0)
            {
                bool inClip = false;

                for (int r = 0; r < Clip.Count; r++)
                {
                    if (PointInRing(Clip[r], x, y))
                    {
                        inClip = !inClip;
                    }
                }

                return IsClipInverted ? InParallelogram(x, y) && !inClip : inClip;
            }

            return InParallelogram(x, y);
        }

        internal IReadOnlyList<double[]> OutlineRings()
        {
            if (Clip != null && Clip.Count > 0 && !IsClipInverted)
            {
                return Clip;
            }

            var rings = new List<double[]>(1 + (Clip?.Count ?? 0))
            {
                new[] { X, Y, X + Ux, Y + Uy, X + Ux + Vx, Y + Uy + Vy, X + Vx, Y + Vy },
            };

            if (Clip != null && IsClipInverted)
            {
                for (int r = 0; r < Clip.Count; r++)
                {
                    rings.Add(Clip[r]);
                }
            }

            return rings;
        }

        private bool InParallelogram(double x, double y)
        {
            double det = Ux * Vy - Uy * Vx;

            if (!(Math.Abs(det) > 0.0))
            {
                return false;
            }

            double dx = x - X;
            double dy = y - Y;
            double a = (dx * Vy - dy * Vx) / det;
            double b = (Ux * dy - Uy * dx) / det;
            return a >= 0.0 && a <= 1.0 && b >= 0.0 && b <= 1.0;
        }

        /// <summary>
        /// Gets the distance from a point to the picture: infinite for an IMAGE, which is picked by its frame, never by a
        /// point on it; for an OLE frame, nought on the picture and infinite off it.
        /// </summary>
        /// <param name="x">The X of the point.</param>
        /// <param name="y">The Y of the point.</param>
        /// <returns>Nought or infinity.</returns>
        public override double DistanceTo(double x, double y)
        {
            if (!IsPickedInside)
            {
                return double.PositiveInfinity;
            }

            return InParallelogram(x, y) ? 0.0 : double.PositiveInfinity;
        }

        /// <summary>
        /// Gets whether a crossing box takes the picture: an IMAGE where an edge of its outline meets the box, so that a box
        /// wholly inside a picture 200 by 100 takes nothing, as AutoCAD 2021's; an OLE frame where its bounds do.
        /// </summary>
        /// <param name="box">The box.</param>
        /// <returns>True when the box takes it.</returns>
        public override bool Touches(DisplayBox box)
        {
            if (IsPickedInside)
            {
                return base.Touches(box);
            }

            foreach (double[] ring in OutlineRings())
            {
                for (int i = 0, j = ring.Length - 2; i + 1 < ring.Length; j = i, i += 2)
                {
                    if (SegmentTouchesBox(ring[j], ring[j + 1], ring[i], ring[i + 1], box))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
