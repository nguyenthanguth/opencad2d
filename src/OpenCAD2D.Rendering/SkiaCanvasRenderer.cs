using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using GeometryHelper.Dxf;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>How the canvas draws a space.</summary>
    public sealed class CanvasOptions
    {
        /// <summary>Gets or sets the colour of the canvas behind the drawing as 0xRRGGBB; black by default.</summary>
        public int Background { get; set; }

        /// <summary>Gets or sets the colour of the paper of a layout as 0xRRGGBB; white by default.</summary>
        public int Paper { get; set; } = 0xFFFFFF;

        /// <summary>Gets or sets the colour of the canvas behind a block open in the Block Editor as 0xRRGGBB; #3B4049 by default, so that the editor is never taken for model space.</summary>
        public int BlockEditorBackground { get; set; } = 0x3B4049;

        /// <summary>The colour behind a space: the Block Editor's, the canvas's of model space, or the paper of a layout.</summary>
        internal int BackgroundOf(CadSpace space) =>
            space.IsModel ? (space.IsBlockEditor ? BlockEditorBackground : Background) : Paper;

        /// <summary>
        /// Gets or sets whether a layout shows its paper in the paper colour: true by default. False, the paper has the colour of
        /// the canvas round it, as AutoCAD's Display paper background off.
        /// </summary>
        public bool ShowPaperBackground { get; set; } = true;

        /// <summary>Gets or sets whether a layout draws the shadow of its paper: true by default.</summary>
        public bool ShowPaperShadow { get; set; } = true;

        /// <summary>
        /// Gets or sets how far the content of external references is faded towards the background, 0 (none, the default) to 0.9:
        /// AutoCAD's XDWGFADECTL as a share. Every item drawn as part of an external reference is faded, on whatever layer it is,
        /// the reference's layer 0 content (drawn on the INSERT's layer) included.
        /// </summary>
        public double XrefFade { get; set; }

        /// <summary>The options of a picture that is output, not the screen: these, with no printable area drawn.</summary>
        internal CanvasOptions WithoutPrintableArea()
        {
            if (!ShowPrintableArea)
            {
                return this;
            }

            var copy = (CanvasOptions)MemberwiseClone();
            copy.ShowPrintableArea = false;
            return copy;
        }

        /// <summary>Gets or sets whether a layout draws its printable area as a dashed rectangle inside the paper: false by default, as the pictures a plot or an export draws have none.</summary>
        public bool ShowPrintableArea { get; set; }

        /// <summary>
        /// Gets or sets the colours the drawer chose for the elements of the drawing window, by the keys of
        /// <see cref="GlobalSettings.WindowColorKeys"/>, each as 0xRRGGBB; null, the default, draws every element as it always
        /// was. The colour round the paper of a layout is read from it here; the crosshairs, the tracking vector and the
        /// autosnap marker are drawn by the canvas that reads them (<see cref="WindowColorOf"/>).
        /// </summary>
        public IReadOnlyDictionary<string, int> WindowColors { get; set; }

        /// <summary>The colour of the crosshairs on a background where the drawer chose none: light on a dark one, dark on a light one.</summary>
        /// <param name="background">The background as 0xRRGGBB.</param>
        /// <returns>The colour as 0xRRGGBB.</returns>
        public static int AutomaticCrosshair(int background)
        {
            double luminance =
                (
                    0.2126 * ((background >> 16) & 0xFF)
                    + 0.7152 * ((background >> 8) & 0xFF)
                    + 0.0722 * (background & 0xFF)
                ) / 255.0;
            return luminance < 0.5 ? 0xE6E9ED : 0x1A1A1A;
        }

        /// <summary>
        /// The colour the drawer chose for the crosshairs, the tracking vector or the autosnap marker of a space.
        /// </summary>
        /// <param name="space">The space shown.</param>
        /// <param name="element">crosshairs, autotrack or autosnap.</param>
        /// <returns>The colour as 0xRRGGBB; null where none was chosen.</returns>
        internal int? WindowColorOf(CadSpace space, string element)
        {
            string prefix =
                space == null || (space.IsModel && !space.IsBlockEditor) ? "model"
                : space.IsBlockEditor ? "block"
                : "layout";
            return WindowColors != null && WindowColors.TryGetValue(prefix + "." + element, out int rgb)
                ? rgb
                : (int?)null;
        }

        /// <summary>
        /// The options a space is drawn with: these, or for a layout a copy with the colour the drawer chose for the area round the
        /// paper in place of the canvas's, and the paper left out where Display paper background is off.
        /// </summary>
        /// <param name="space">The space shown.</param>
        /// <returns>The options.</returns>
        internal CanvasOptions ForSpace(CadSpace space)
        {
            if (space == null || space.IsModel)
            {
                return this;
            }

            bool ground = WindowColors != null && WindowColors.ContainsKey(GlobalSettings.LayoutUniform);

            if (!ground && ShowPaperBackground)
            {
                return this;
            }

            var copy = (CanvasOptions)MemberwiseClone();

            if (ground)
            {
                copy.Background = WindowColors[GlobalSettings.LayoutUniform];
            }

            if (!ShowPaperBackground)
            {
                copy.Paper = copy.Background;
            }

            return copy;
        }

        /// <summary>
        /// Gets or sets the id mode: where given, every item is drawn in the flat colour this returns for it (0xRRGGBB, 0 being
        /// the ground; a negative number draws nothing), with no antialiasing, no tint, no clip shade and no paper, picture or frame, so that each pixel holds the
        /// id of the item on top of it exactly (<see cref="CadRender.DrawLabels"/>); null, the default, draws the picture.
        /// </summary>
        internal Func<DisplayItem2, int> IdOf { get; set; }

        /// <summary>
        /// Gets or sets the resolver of the plot style table a picture of what a plot draws goes through: every item is drawn in
        /// the colour the table plots it in, and an item a plot leaves out (<see cref="DisplayItem2.IsNotPlotted"/>: one on a layer whose
        /// Plot is off, an image frame shown and not plotted) is left out; null, the default, draws the picture as the canvas does.
        /// </summary>
        internal CadPlotStyleResolver PlotPreview { get; set; }

        /// <summary>Gets or sets the colour of selected entities and their grips as 0xRRGGBB.</summary>
        public int SelectionColor { get; set; } = 0x3D9BFF;

        /// <summary>Gets or sets whether line weights are drawn; off, every line is one pixel wide, as AutoCAD shows a drawing with lineweights hidden.</summary>
        public bool ShowLineWeights { get; set; }

        /// <summary>
        /// Gets or sets whether a text under 5 pixels high is drawn as a solid bar of its colour the size of its box, at least a
        /// pixel each way, as AutoCAD draws a sheet zoomed out; true by default. False, a text under 3 pixels high is left out and
        /// one of 3 to 5 pixels is drawn in its letters. A plot is never affected: it draws every text in its letters.
        /// </summary>
        public bool SmallTextAsBars { get; set; } = true;

        /// <summary>
        /// Gets or sets whether every text is drawn in its letters, however small it is on the screen: one of 1.7 pixels high is
        /// 1.7 pixels of letters, where the canvas draws a bar or nothing. False, the default, is the canvas's level of detail
        /// (<see cref="SmallTextAsBars"/>); true wins over it. A picture drawn so is for a reader that zooms in on it, not for the
        /// screen: a drawing of many small texts takes longer.
        /// </summary>
        public bool EveryTextInLetters { get; set; }

        /// <summary>
        /// Gets or sets the pixel height below which text is drawn as the canvas draws small text (a solid bar when
        /// <see cref="SmallTextAsBars"/> is true, or omitted when false); text at or above this height is drawn in its letters.
        /// Null, the default, uses the canvas's own threshold (5 pixels for bars, 3 when bars are off); 0 draws every text in
        /// its letters, as <see cref="EveryTextInLetters"/> true does.
        /// </summary>
        public double? SmallTextPixels { get; set; }

        internal double EffectiveSmallTextPixels(double canvasDefault) =>
            EveryTextInLetters ? 0.0 : (SmallTextPixels ?? canvasDefault);

        /// <summary>
        /// Gets or sets how much wider than their printed width lineweights are drawn while shown, the Adjust Display Scale of
        /// Lineweight Settings: 1 by default, a 0.50 mm line about 2 pixels wide, 4 at 2.
        /// </summary>
        public double LineweightScale { get; set; } = 1.0;

        /// <summary>Gets or sets the handles of the selected entities, drawn in the selection colour and at least 2 pixels wide; may be null.</summary>
        public IReadOnlyCollection<string> Selected { get; set; }

        /// <summary>Gets or sets the least width of a line in device pixels, whatever its lineweight: 1 by default. The style previews set it to 1.5 device-independent pixels at the display's scale.</summary>
        internal float MinimumLineWidth { get; set; } = 1f;

        /// <summary>Gets or sets the width in device pixels a selected or hovered line is drawn at least: 2 by default.</summary>
        internal float SelectedLineWidth { get; set; } = 2f;

        /// <summary>Gets or sets the opacity (0 to 255) a selected area is filled with: 140 by default, as the canvas shows a selected hatch through; the style previews light an arrowhead solid at 255.</summary>
        internal byte SelectedFillAlpha { get; set; } = 140;

        /// <summary>
        /// Gets or sets how far every item that is not selected is drawn towards the background, from 0 (its own colour, the
        /// default) to 1 (the background): the style previews fade the rest of the sample while a part is lit.
        /// </summary>
        internal double Fade { get; set; }

        /// <summary>
        /// Gets or sets whether locked layers are faded by <see cref="CadDocument.LayerLockFadeControl"/> during screen
        /// rendering: true for the interactive app canvas, false (the default) for headless <see cref="CadRender"/>, MCP
        /// and output jobs so non-screen renders are never faded.
        /// </summary>
        internal bool FadeLockedLayers { get; set; }

        /// <summary>
        /// Gets or sets the handle of the entity under the cursor, drawn one device pixel thicker (and at least 2 pixels wide)
        /// on the canvas in its colour taken halfway to the selection colour, so that a white line under the cursor turns a
        /// light blue; may be null.
        /// </summary>
        public string Hover { get; set; }

        /// <summary>
        /// Gets or sets the handles of the entities previewed for selection (under the cursor or inside a selection box), in
        /// ordinal order, drawn in the hover look (halfway to the selection colour and one device pixel thicker on the canvas);
        /// may be null.
        /// </summary>
        public IReadOnlyCollection<string> Preview { get; set; } = Array.Empty<string>();

        /// <summary>Gets or sets the name of the font the text is drawn in.</summary>
        public string FontName { get; set; } = "Arial";

        /// <summary>Gets or sets what white and black lines (AutoCAD's colour 7) are drawn as on a dark canvas, 0xRRGGBB: white by default.</summary>
        public int VisibleLineColor { get; set; } = 0xFFFFFF;

        /// <summary>Gets or sets the colour of the grips as 0xRRGGBB: #3D9BFF by default.</summary>
        public int GripColor { get; set; } = 0x3D9BFF;

        /// <summary>
        /// Gets or sets the colour of a dynamic block's custom grips as 0xRRGGBB, AutoCAD's GRIPDYNCOLOR: #00BFFF by default,
        /// the colour of index 140 that AutoCAD 2021 starts with.
        /// </summary>
        public int CustomGripColor { get; set; } = 0x00BFFF;

        /// <summary>Gets or sets the colour of hot (selected) grips as 0xRRGGBB (AutoCAD's GRIPHOT): #F85149 by default.</summary>
        internal int GripHotColor { get; set; } = 0xF85149;

        /// <summary>Gets or sets the colour of hovered grips as 0xRRGGBB (AutoCAD's GRIPHOVER): #FF7F7F by default.</summary>
        internal int GripHoverColor { get; set; } = 0xFF7F7F;

        /// <summary>Gets or sets the colour of the outline round a plain grip as 0xRRGGBB (AutoCAD's GRIPCONTOUR): #5A5A5A by default.</summary>
        internal int GripContourColor { get; set; } = 0x5A5A5A;
    }

    /// <summary>
    /// Draws a display list onto a SkiaSharp canvas: lines, arcs flattened to the pixel, fills, text, and the viewports of
    /// a layout clipped to their frames or, for a clipped viewport, the outline of its boundary. It draws what the list holds and asks nothing of the drawing, so it can draw to
    /// a window's bitmap or to a PNG for a test. It draws only the items the view shows, found through the space's
    /// <see cref="PickIndex"/>, and spares the detail no eye could see: an item under half a pixel is one pixel of its colour,
    /// a text under 5 pixels high is drawn as a bar of its colour (<see cref="CanvasOptions.SmallTextAsBars"/>; off, a text
    /// under 3 pixels high is left out), and a hatch whose lines or dots come closer than 2 pixels is filled with a tint of
    /// its colour. A selected or hovered entity drawn by <see cref="Render"/> (<see cref="CanvasOptions.Selected"/>, <see cref="CanvasOptions.Hover"/>) is
    /// always drawn whole; the highlight laid over the scene (<c>RenderHighlight</c>) draws an item under half a pixel as one pixel.
    /// </summary>
    public sealed partial class SkiaCanvasRenderer : IDisposable
    {
        /// <summary>The farthest, in pixels, a chord of the outline of a clipped viewport may lie from its arc.</summary>
        private const double OutlineTolerance = 0.1;

        /// <summary>An item whose box is smaller than this many pixels each way is drawn as one pixel.</summary>
        private const double TinyPixels = 0.5;

        /// <summary>A text less than this many pixels high is not drawn where small texts are not drawn as bars.</summary>
        private const double LeastTextPixels = 3.0;

        /// <summary>
        /// A text less than this many pixels high is drawn as a bar where small texts are bars: the words of a sheet at about
        /// 4.4 pixels a line are bars in AutoCAD 2021 and those at 6.5 are its letters, and between the two is 5.
        /// </summary>
        private const double BarTextPixels = 5.0;

        /// <summary>A hatch whose lines or dots come closer than this many pixels is filled with a tint.</summary>
        private const double DenseHatchPixels = 2.0;

        private static readonly ConditionalWeakTable<DisplaySegments2, PatternSpacings> SpacingsOf =
            new ConditionalWeakTable<DisplaySegments2, PatternSpacings>();

        private readonly struct FaceKey : IEquatable<FaceKey>
        {
            public readonly string Name;
            public readonly string Fallback;
            public readonly byte Flags;

            public FaceKey(string name, string fallback, byte flags)
            {
                Name = name ?? string.Empty;
                Fallback = fallback ?? string.Empty;
                Flags = flags;
            }

            public bool Equals(FaceKey other) =>
                Flags == other.Flags
                && string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Fallback, other.Fallback, StringComparison.OrdinalIgnoreCase);

            public override bool Equals(object obj) => obj is FaceKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = StringComparer.OrdinalIgnoreCase.GetHashCode(Name);
                    hash = (hash * 397) ^ StringComparer.OrdinalIgnoreCase.GetHashCode(Fallback);
                    hash = (hash * 397) ^ Flags;
                    return hash;
                }
            }
        }

        private static readonly ConcurrentDictionary<FaceKey, SKTypeface> Measured =
            new ConcurrentDictionary<FaceKey, SKTypeface>();

        private static readonly ConcurrentDictionary<(SKTypeface, float), SKFont> MeasuredFonts =
            new ConcurrentDictionary<(SKTypeface, float), SKFont>();

        // The em of each face read, and the faces loaded for a family only its files name.
        private static readonly ConditionalWeakTable<SKTypeface, StrongBox<double>> Ems =
            new ConditionalWeakTable<SKTypeface, StrongBox<double>>();

        // The face this thread asked for last and its em: the table above locks on .NET Framework, and the bands ask it for
        // every text they draw, all at once.
        [ThreadStatic]
        private static SKTypeface _lastFace;

        [ThreadStatic]
        private static double _lastEm;

        private static readonly ConditionalWeakTable<SKTypeface, object> FromFamilyFiles =
            new ConditionalWeakTable<SKTypeface, object>();

        /// <summary>The flattening of an arc in a plot, in units of the canvas: a twentieth of a point on a PDF page.</summary>
        private const double PlotArcTolerance = 0.05;

        private readonly Dictionary<FaceKey, SKTypeface> _faces = new Dictionary<FaceKey, SKTypeface>();

        private sealed class KeptFont : IDisposable
        {
            public readonly SKFont Font;
            public float Size;
            public float ScaleX;
            public float SkewX;
            public SKFontEdging Edging;

            public KeptFont(SKTypeface face)
            {
                Font = new SKFont(face);
                Size = Font.Size;
                ScaleX = Font.ScaleX;
                SkewX = Font.SkewX;
                Edging = Font.Edging;
            }

            public void Dispose() => Font.Dispose();
        }

        private static readonly SKFontEdging DefaultFontEdging = ReadDefaultFontEdging();

        private static SKFontEdging ReadDefaultFontEdging()
        {
            using (var probe = new SKFont())
            {
                return probe.Edging;
            }
        }

        /// <summary>Per-renderer reusable fonts keyed by typeface so drawing TrueType text does not allocate and dispose native SKFont handles on every item.</summary>
        private readonly Dictionary<SKTypeface, KeptFont> _fonts = new Dictionary<SKTypeface, KeptFont>();

        /// <summary>Reusable buffers for fallback text runs inside <see cref="DrawLetters"/>.</summary>
        private readonly List<KeyValuePair<string, SKTypeface>> _fallbackRuns =
            new List<KeyValuePair<string, SKTypeface>>();

        private readonly StringBuilder _fallbackBuffer = new StringBuilder();
        private float[] _fallbackWidths = Array.Empty<float>();
        private SKFont[] _fallbackFonts = Array.Empty<SKFont>();

        /// <summary>The rules of the plot being drawn; null on the screen.</summary>
        private PlotRules _plot;

        /// <summary>The pixels of the output a unit of the canvas is, in a plot; see <see cref="RenderPlot"/>.</summary>
        private double _plotPixelsPerUnit = 1.0;

        /// <summary>The colour filter <see cref="RenderFaded"/> sets on its blanking pass; null outside that pass.</summary>
        private SKColorFilter _blankFilter;

        /// <summary>Whether <see cref="RenderFaded"/> is running (blanking or drawing the faded copy).</summary>
        private bool _fading;

        /// <summary>Locked layer names for the current screen render pass; null when locked-layer fading is off or no layers are locked.</summary>
        private HashSet<string> _lockedLayers;

        /// <summary>Fade fraction (0 to 0.9) for locked layers on screen, from LAYLOCKFADECTL.</summary>
        private double _lockedLayerFade;

        /// <summary>
        /// The canvas of the picture a frame is drawn into pixel by pixel through <see cref="RenderSceneBanded"/> (a band's, or the
        /// whole picture's), and the picture it is made over; null elsewhere. A list drawn on it with an identity matrix and a
        /// rectangular clip lets its one-pixel dots be written into the pixels (<see cref="Dots"/>), not drawn.
        /// </summary>
        private SKCanvas _frameCanvas;

        /// <summary>The pixels of the picture <see cref="_frameCanvas"/> draws on, when they are 32-bit blue, green, red, alpha (premultiplied or opaque); zero otherwise.</summary>
        private IntPtr _framePixels;

        /// <summary>The bytes from one row of <see cref="_framePixels"/> to the next.</summary>
        private int _frameRowBytes;

        /// <summary>The columns and rows of the picture <see cref="_framePixels"/> holds.</summary>
        private SKSizeI _frameSize;

        /// <summary>Dedicated fill paint for cached gradient shaders so DrawGradient avoids resetting fill.Shader each item.</summary>
        private SKPaint _gradientFill;

        /// <summary>Anti-aliased paint passed to SKCanvas.DrawAtlas for batched screen gradient tiles.</summary>
        private SKPaint _gradientAtlasPaint;

        /// <summary>Renderer-owned sprite atlas for small rectangular screen gradients (&lt;= 32 px), disposed with this renderer.</summary>
        private GradientAtlas _gradientAtlas;

        /// <summary>Renderer-owned vector shader/path cache for large, rotated, non-rectangular or plotted gradients, disposed with this renderer.</summary>
        private Dictionary<DisplayGradient2, CachedGradient> _gradientShaders;

        private const int GradientAtlasBatchSize = 512;
        private const int MaxCachedGradientShaders = 512;
        private SKRect[] _gradientAtlasSrcs;
        private SKRotationScaleMatrix[] _gradientAtlasXforms;
        private int _gradientAtlasCount;

        /// <summary>The most points kept in the thread-static polyline buffer after a frame finishes; larger ones are released.</summary>
        private const int MaxKeptChainPoints = 16384;

        /// <summary>The passes of this renderer's drawing in the cache of pictures: its pictures are its own scene, kept while it lives.</summary>
        private readonly CadImageCache.Scene _scene = new CadImageCache.Scene();

        // Cached SELECTIONANNODISPLAY alternate-scale display items, rebuilt only when the drawing, space, display list,
        // edit count, active scale, ANNOALLVISIBLE flag or selected handle set changes. Weak references avoid retaining
        // closed drawings between renders.
        private WeakReference<CadDocument> _altDoc;
        private WeakReference<CadSpace> _altSpace;
        private WeakReference<DisplayList2> _altList;
        private int _altEditCount;
        private string _altScale;
        private bool _altAllVisible;
        private bool _altFromSelection;
        private int _altSelectionVersion;
        private HashSet<string> _altHandleSet;
        private IReadOnlyList<DisplayItem2> _altItems;

        /// <summary>Gets how many times this renderer built faded alternate-scale representations (used by caching tests).</summary>
        internal int AlternateScaleBuildCount { get; private set; }

        /// <summary>Drops any cached alternate-scale items so closed or replaced drawings are not retained.</summary>
        internal void ClearAlternateScaleCache()
        {
            _altDoc = null;
            _altSpace = null;
            _altList = null;
            _altEditCount = 0;
            _altScale = null;
            _altAllVisible = false;
            _altFromSelection = false;
            _altSelectionVersion = -1;
            _altHandleSet = null;
            _altItems = null;
        }

        /// <summary>Clears cached alternate-scale items whenever this renderer moves to another document.</summary>
        private void DropStaleAlternateCache(CadDocument document)
        {
            if (
                _altDoc != null
                && (!_altDoc.TryGetTarget(out CadDocument cached) || !ReferenceEquals(cached, document))
            )
            {
                ClearAlternateScaleCache();
            }
        }

        /// <summary>
        /// Draws a plot laid on its sheet, as a PDF page or the preview shows it: the space's display list through the page's
        /// transform and then <paramref name="sheetToCanvas"/>, clipped to the printable area and the area plotted, on white.
        /// It draws as a plotter does, not as the screen: every item whatever its size, every text, a hatch's every line, arcs
        /// flattened to a twentieth of a unit of the canvas, colours through the plot style table, and each line at its
        /// lineweight in millimetres on the sheet (scaled with the plot where asked), the thinnest the device draws where
        /// lineweights are off.
        /// </summary>
        /// <param name="canvas">The canvas, a PDF page or a bitmap.</param>
        /// <param name="document">The document.</param>
        /// <param name="space">The space plotted.</param>
        /// <param name="page">The plot laid on its sheet.</param>
        /// <param name="settings">How it is plotted.</param>
        /// <param name="sheetToCanvas">From the sheet's millimetres, Y upward from its lower left corner, to the canvas.</param>
        /// <param name="lineweightScale">
        /// Units of the canvas per millimetre of lineweight; the scale of <paramref name="sheetToCanvas"/> where 0. An image
        /// sized in pixels gives 96 / 25.4, its lines as wide as at 96 dots an inch.
        /// </param>
        /// <param name="shxText">
        /// Whether the text of an SHX font is written as well as its strokes, in letters of a transparency so near full that no
        /// eye sees them, for a PDF reader's search to find (PDFSHX); false for the page of anything else.
        /// </param>
        /// <param name="pixelsPerUnit">
        /// How many pixels of the output a unit of the canvas is, which an OLE picture is played at: 1 where the canvas is a bitmap or
        /// a preview, and 288 / 72 (4) on a PDF page, whose unit is a point and whose pictures are kept at 288 dots an inch.
        /// </param>
        /// <param name="plotModels">
        /// The lists of model space made for the pages of one PDF so far, which a page drawn from a list made for plotting takes
        /// model space from and adds it to; null where the plot is a page alone.
        /// </param>
        internal void RenderPlot(
            SKCanvas canvas,
            CadDocument document,
            CadSpace space,
            CadPlotPage page,
            CadPlotSettings settings,
            Affine2 sheetToCanvas,
            double lineweightScale = 0.0,
            bool shxText = false,
            double pixelsPerUnit = 1.0,
            CadPlotModels plotModels = null
        )
        {
            if (page.IsEmpty)
            {
                return;
            }

            _plotPixelsPerUnit = pixelsPerUnit;
            DropStaleAlternateCache(document);
            CadImageCache.BeginPass(_scene);
            Affine2 m = page.DrawingToSheet.Then(sheetToCanvas);
            DisplayBox drawn = DisplayBox.Empty;

            foreach (
                double[] corner in new[]
                {
                    new[] { page.Area.MinX, page.Area.MinY },
                    new[] { page.Area.MaxX, page.Area.MaxY },
                }
            )
            {
                drawn = drawn.Add(
                    page.DrawingToSheet.X(corner[0], corner[1]),
                    page.DrawingToSheet.Y(corner[0], corner[1])
                );
            }

            var clip = new DisplayBox(
                Math.Max(drawn.MinX, page.Printable.MinX),
                Math.Max(drawn.MinY, page.Printable.MinY),
                Math.Min(drawn.MaxX, page.Printable.MaxX),
                Math.Min(drawn.MaxY, page.Printable.MaxY)
            );

            if (clip.IsEmpty)
            {
                return;
            }

            float x0 = (float)sheetToCanvas.X(clip.MinX, clip.MinY);
            float y0 = (float)sheetToCanvas.Y(clip.MinX, clip.MinY);
            float x1 = (float)sheetToCanvas.X(clip.MaxX, clip.MaxY);
            float y1 = (float)sheetToCanvas.Y(clip.MaxX, clip.MaxY);
            double perMillimetre = lineweightScale > 0.0 ? lineweightScale : sheetToCanvas.Scale;
            _plot = new PlotRules(
                CadPlotStyleResolver.Create(document, settings),
                settings.PlotLineweights
                    ? perMillimetre * (settings.ScaleLineweights ? page.Scale / settings.PaperUnitMillimetres : 1.0)
                    : 0.0,
                perMillimetre,
                shxText,
                settings.EffectivePlotTransparency
            );
            bool plotOrderDiffers =
                ((document.Database.SortEnts & 32) != 0) != ((document.Database.SortEnts & 16) != 0);
            DisplayList2 display =
                settings.EffectivePlotTransparency || plotOrderDiffers
                    ? document.GetPlotDisplay(space, settings.EffectivePlotTransparency, plotModels)
                    : document.GetDisplay(space);
            canvas.Save();

            try
            {
                canvas.ClipRect(new SKRect(Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1)));
                var options = new CanvasOptions { Background = 0xFFFFFF, Paper = 0xFFFFFF };
                DrawList(
                    canvas,
                    document,
                    space,
                    display,
                    m,
                    page.Area,
                    options,
                    null,
                    null,
                    null,
                    null,
                    null,
                    0xFFFFFF
                );
            }
            finally
            {
                canvas.Restore();
                _plot = null;
            }
        }

        /// <summary>Draws a space of a document.</summary>
        /// <param name="canvas">The canvas to draw on.</param>
        /// <param name="document">The document.</param>
        /// <param name="space">The space to draw.</param>
        /// <param name="view">What part of it is shown and at what zoom.</param>
        /// <param name="options">How to draw it.</param>
        public void Render(SKCanvas canvas, CadDocument document, CadSpace space, CadView view, CanvasOptions options)
        {
            options = options ?? new CanvasOptions();
            Draw(canvas, document, space, view, options, options.Selected, options.Hover, options.Preview);
        }

        /// <summary>
        /// Draws a space with nothing selected or hovered: the scene the canvas keeps and draws its highlights over, so that a
        /// change of the entity under the cursor costs the entity, not the drawing.
        /// </summary>
        internal void RenderScene(
            SKCanvas canvas,
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options
        )
        {
            Draw(canvas, document, space, view, options ?? new CanvasOptions(), null, null);
        }

        /// <summary>
        /// Draws a space with only some of its entities, as PNGOUT writes the objects selected: the scene of
        /// <see cref="RenderScene"/>, its background and a layout's paper, with every other entity left out. A viewport among
        /// them is drawn with what it shows.
        /// </summary>
        /// <param name="canvas">The canvas to draw on.</param>
        /// <param name="document">The document.</param>
        /// <param name="space">The space to draw.</param>
        /// <param name="view">What part of it is shown and at what zoom.</param>
        /// <param name="options">How to draw it.</param>
        /// <param name="handles">The entities drawn.</param>
        internal void RenderOnly(
            SKCanvas canvas,
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options,
            IReadOnlyCollection<string> handles
        )
        {
            Draw(canvas, document, space, view, options ?? new CanvasOptions(), null, null, null, HandleSet(handles));
        }

        /// <summary>
        /// Draws entities highlighted over what the canvas holds, as <see cref="Render"/> draws them selected or hovered: only
        /// their items, in the order of the drawing. A viewport is drawn by its frame and a wipeout by its outline, so that
        /// neither covers what was drawn over it. An item under half a pixel across is not drawn whole, as <see cref="Render"/> draws
        /// a selected one, but as one pixel of the highlight's colour (none where its middle is outside its block's clip); a
        /// wipeout or a text that small draws nothing. An item whose part inside its clip is off the view is left out.
        /// </summary>
        /// <param name="canvas">The canvas holding the scene.</param>
        /// <param name="document">The document.</param>
        /// <param name="space">The space shown.</param>
        /// <param name="view">The view the scene was drawn at.</param>
        /// <param name="options">How the scene was drawn.</param>
        /// <param name="handles">The entities.</param>
        /// <param name="hover">True to draw them as hovered, false as selected.</param>
        /// <param name="pixels">
        /// The pixels the canvas draws on, the whole of them shown unmoved and unclipped, with no layer saved on the canvas (a dot
        /// written into the pixels would bypass the layer's alpha); given, several thousand items are drawn by several threads at
        /// once, pixel for pixel as one draws them, and the dots among the items (a dot is drawn whole, with no clip) are written
        /// straight into the pixels. Null to draw them all on the calling thread, the dots through the canvas.
        /// </param>
        internal void RenderHighlight(
            SKCanvas canvas,
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options,
            IReadOnlyCollection<string> handles,
            bool hover,
            SKPixmap pixels = null
        )
        {
            DropStaleAlternateCache(document);
            LastHighlightTiles = 0;

            if (handles == null || handles.Count == 0)
            {
                return;
            }

            Affine2 m = view.DrawingToScreen;
            double zoom = m.Scale;
            int background = options.BackgroundOf(space);

            if (!(zoom > 0.0) || double.IsInfinity(zoom))
            {
                return;
            }

            if (!hover)
            {
                RenderAlternateAnnotationScales(canvas, document, space, view, options, handles);
            }

            List<DisplayItem2> items = VisibleItems(document, space, view, handles);

            if (
                pixels != null
                && items.Count >= HighlightTilesLeast
                && Environment.ProcessorCount > 1
                && HighlightTiles.TryDraw(this, canvas, pixels, document, items, m, zoom, options, hover, background)
            )
            {
                return;
            }

            try
            {
                using (var stroke = NewStroke())
                using (var fill = NewFill())
                using (var dots = new Dots(new ClipRun(canvas, m, options.IdOf == null)))
                using (var dashes = new DashCache(stroke, _plot?.PerMillimetre ?? 0.0))
                {
                    DirectHighlightDots(canvas, pixels, dots);

                    foreach (DisplayItem2 item in items)
                    {
                        DrawHighlighted(
                            canvas,
                            document,
                            item,
                            m,
                            zoom,
                            options,
                            stroke,
                            fill,
                            dots,
                            hover,
                            background,
                            dashes
                        );
                    }

                    dots.Flush(canvas);
                }
            }
            finally
            {
                TrimChainPath();
            }
        }

        /// <summary>Gets the tiles, one thread each, the last <see cref="RenderHighlight"/> was drawn in; 0 where the calling thread drew it alone.</summary>
        internal int LastHighlightTiles { get; private set; }

        /// <summary>
        /// Has the dots of a highlight written straight into the pixels where the canvas draws on the whole of <paramref name="pixels"/>,
        /// unmoved and unclipped, as <see cref="Dots.Direct"/> says. A dot is drawn whole, with no clip, so each dot batch held back
        /// took off the clip of a block and put it on again for the next item that was not a dot, and a block of thousands of lines
        /// and dots in turn made its clip as many times (14 to 28 microseconds a line at the far view of a sheet, against 1.4 with the
        /// clip left on).
        /// </summary>
        private static void DirectHighlightDots(SKCanvas canvas, SKPixmap pixels, Dots dots)
        {
            if (
                pixels != null
                && pixels.ColorType == SKColorType.Bgra8888
                && pixels.GetPixels() != IntPtr.Zero
                && CoversPixmap(canvas, pixels)
            )
            {
                dots.Direct(pixels.GetPixels(), pixels.RowBytes, new SKRectI(0, 0, pixels.Width, pixels.Height));
            }
        }

        /// <summary>
        /// Whether the canvas draws on the whole of <paramref name="pixels"/>, unmoved and unclipped to anything but a rectangle
        /// that is the whole of them: what a highlight needs to be drawn by several threads, or to have its dots written into the
        /// pixels.
        /// </summary>
        private static bool CoversPixmap(SKCanvas canvas, SKPixmap pixels)
        {
            SKRectI device = canvas.DeviceClipBounds;
            return canvas.TotalMatrix.IsIdentity
                && canvas.IsClipRect
                && device.Left == 0
                && device.Top == 0
                && device.Right == pixels.Width
                && device.Bottom == pixels.Height;
        }

        /// <summary>
        /// Draws entities faded over what the canvas holds, as AutoCAD 2021 draws the objects SCALE, ROTATE or MOVE is about to
        /// move while their copy follows the cursor: each blanked out where it is drawn, then drawn again a share of its own
        /// colour mixed into the background, a white line on black at 0.2 a dark grey of 51.
        /// </summary>
        /// <param name="canvas">The canvas holding the scene.</param>
        /// <param name="document">The document.</param>
        /// <param name="space">The space shown.</param>
        /// <param name="view">The view the scene was drawn at.</param>
        /// <param name="options">How the scene was drawn.</param>
        /// <param name="handles">The entities.</param>
        /// <param name="share">The share of their own colour they keep, from 0 to 1.</param>
        /// <param name="ground">Optional override for the ground colour under the faded objects (e.g. layout paper when fading model space through a viewport).</param>
        internal void RenderFaded(
            SKCanvas canvas,
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options,
            IReadOnlyCollection<string> handles,
            double share,
            int? ground = null
        )
        {
            DropStaleAlternateCache(document);

            if (handles == null || handles.Count == 0)
            {
                return;
            }

            Affine2 m = view.DrawingToScreen;
            double zoom = m.Scale;
            int background = ground ?? options.BackgroundOf(space);

            if (!(zoom > 0.0) || double.IsInfinity(zoom))
            {
                return;
            }

            double clampedShare = double.IsNaN(share) ? 0.0 : Math.Max(0.0, Math.Min(1.0, share));
            List<DisplayItem2> items = VisibleItems(document, space, view, handles);

            if (items.Count == 0)
            {
                return;
            }

            bool axisAligned = IsAxisAligned(m);
            List<DisplayViewport2> fadedViewports = null;

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is DisplayViewport2 vp && ViewportHasModel(vp))
                {
                    if (fadedViewports == null)
                    {
                        fadedViewports = new List<DisplayViewport2>();
                    }

                    fadedViewports.Add(vp);
                }
            }

            DisplayList2 spaceList = null;
            List<int> redrawBefore = null;
            List<int> redrawAfter = null;
            float[] viewportPads = null;
            SKPath[] viewportClips = null;
            SKPath viewportUnionClip = null;

            if (fadedViewports != null)
            {
                spaceList = document.GetDisplay(space);
                PickIndex spaceIndex = document.GetPickIndex(space);
                viewportPads = new float[fadedViewports.Count];

                for (int i = 0; i < fadedViewports.Count; i++)
                {
                    DisplayViewport2 vp = fadedViewports[i];
                    float pad = ViewportBlankPad(document, spaceList, spaceIndex, vp, options);
                    viewportPads[i] = pad;

                    if (vp.Clip != null && pad > 0f)
                    {
                        if (viewportClips == null)
                        {
                            viewportClips = new SKPath[fadedViewports.Count];
                        }

                        viewportClips[i] = ExpandedClipPath(vp, m, zoom, pad);
                    }
                }

                CollectUnfadedOverViewports(
                    document,
                    space,
                    view,
                    handles,
                    fadedViewports,
                    viewportPads,
                    m,
                    zoom,
                    options,
                    clampedShare > 0.0,
                    out spaceList,
                    out redrawBefore,
                    out redrawAfter
                );

                if (fadedViewports.Count > 1 && (redrawBefore.Count > 0 || redrawAfter.Count > 0))
                {
                    viewportUnionClip = BuildViewportUnionPath(
                        fadedViewports,
                        viewportPads,
                        viewportClips,
                        m,
                        zoom,
                        axisAligned
                    );
                }
            }

            _fading = true;
            SKColorFilter canvasBlank = null;

            try
            {
                using (var blank = SKColorFilter.CreateBlendMode(Color(background, 255), SKBlendMode.SrcIn))
                using (var stroke = NewStroke())
                using (var fill = NewFill())
                using (var dashes = new DashCache(stroke, _plot?.PerMillimetre ?? 0.0))
                {
                    // Faded viewports are blanked by filling their clip area (plus frame/boundary pad) with the
                    // colour under them (paper on a layout, canvas background off paper or in model space), then
                    // non-faded space items over that area are redrawn. Other faded items are drawn as selected, at
                    // least two pixels wide, in the colour under them; ColorOf returns Color(ground, 255) directly
                    // while _blankFilter is set, and _blankFilter is used on transparent images.
                    _blankFilter = blank;
                    DisplayBox paper =
                        !space.IsModel && options.Paper != options.Background ? space.PaperBounds : DisplayBox.Empty;
                    int vpCursor = 0;

                    var clip = new ClipRun(canvas, m, options.IdOf == null);

                    try
                    {
                        for (int i = 0; i < items.Count; i++)
                        {
                            DisplayItem2 item = items[i];

                            if (item is DisplayViewport2 viewport && ViewportHasModel(viewport))
                            {
                                clip.Leave();
                                BlankViewport(
                                    canvas,
                                    space,
                                    viewport,
                                    viewportPads[vpCursor],
                                    viewportClips?[vpCursor],
                                    m,
                                    zoom,
                                    axisAligned,
                                    options,
                                    fill,
                                    background
                                );
                                vpCursor++;
                                continue;
                            }

                            if (!paper.IsEmpty && !paper.Contains(item.VisibleBounds))
                            {
                                clip.Leave();

                                if (canvasBlank == null)
                                {
                                    canvasBlank = SKColorFilter.CreateBlendMode(
                                        Color(options.Background, 255),
                                        SKBlendMode.SrcIn
                                    );
                                }

                                BlankLayoutItem(
                                    canvas,
                                    document,
                                    item,
                                    paper,
                                    m,
                                    zoom,
                                    axisAligned,
                                    options,
                                    stroke,
                                    fill,
                                    blank,
                                    canvasBlank,
                                    dashes
                                );
                                _blankFilter = blank;
                                continue;
                            }

                            clip.Enter(item.BlockClip);
                            DrawWhole(
                                canvas,
                                document,
                                item,
                                m,
                                zoom,
                                options,
                                stroke,
                                fill,
                                true,
                                false,
                                background,
                                dashes
                            );
                        }
                    }
                    finally
                    {
                        clip.Leave();
                        _blankFilter = null;
                    }

                    if (clampedShare > 0.0)
                    {
                        if (redrawBefore != null && redrawBefore.Count > 0)
                        {
                            RedrawUnfadedOverViewports(
                                canvas,
                                document,
                                spaceList,
                                redrawBefore,
                                fadedViewports,
                                viewportPads,
                                viewportClips,
                                viewportUnionClip,
                                m,
                                zoom,
                                axisAligned,
                                options,
                                stroke,
                                fill,
                                background,
                                dashes,
                                true
                            );
                        }

                        DrawFadedLayer(
                            canvas,
                            document,
                            items,
                            m,
                            zoom,
                            options,
                            stroke,
                            fill,
                            background,
                            clampedShare,
                            dashes
                        );
                    }

                    if (redrawAfter != null && redrawAfter.Count > 0)
                    {
                        RedrawUnfadedOverViewports(
                            canvas,
                            document,
                            spaceList,
                            redrawAfter,
                            fadedViewports,
                            viewportPads,
                            viewportClips,
                            viewportUnionClip,
                            m,
                            zoom,
                            axisAligned,
                            options,
                            stroke,
                            fill,
                            background,
                            dashes,
                            true
                        );
                    }
                }
            }
            finally
            {
                _fading = false;
                _blankFilter = null;
                canvasBlank?.Dispose();
                viewportUnionClip?.Dispose();

                if (viewportClips != null)
                {
                    for (int i = 0; i < viewportClips.Length; i++)
                    {
                        viewportClips[i]?.Dispose();
                    }
                }

                TrimChainPath();
            }
        }

        /// <summary>
        /// Draws model-space entities faded through an active layout viewport (MSPACE on a layout): blanks them in the
        /// ground colour under the viewport (paper on the sheet, canvas background off paper), draws their faded copy
        /// turned for the paper, and redraws non-faded layout items drawn over the viewport so paper notes and lines
        /// crossing a faded object stay intact.
        /// </summary>
        internal void RenderFadedThrough(
            SKCanvas canvas,
            CadDocument document,
            CadSpace layout,
            DxfViewport through,
            CadView layoutView,
            CadView modelView,
            CanvasOptions options,
            IReadOnlyCollection<string> handles,
            double share
        )
        {
            if (handles == null || handles.Count == 0 || through == null)
            {
                return;
            }

            Affine2 layoutM = layoutView.DrawingToScreen;
            double layoutZoom = layoutM.Scale;

            if (!(layoutZoom > 0.0) || double.IsInfinity(layoutZoom))
            {
                return;
            }

            DisplayList2 spaceList = document.GetDisplay(layout);
            PickIndex index = document.GetPickIndex(layout);
            DisplayViewport2 vp = null;

            if (!string.IsNullOrEmpty(through.Handle))
            {
                List<int> places = index.IndicesOfHandles(new[] { through.Handle });

                for (int i = 0; i < places.Count; i++)
                {
                    if (spaceList.Items[places[i]] is DisplayViewport2 found)
                    {
                        vp = found;
                        break;
                    }
                }
            }

            if (vp == null || !ViewportHasModel(vp))
            {
                return;
            }

            IReadOnlyCollection<string> activeHandles = handles;

            if (vp.FrozenLayers != null && vp.FrozenLayers.Count > 0)
            {
                List<DisplayItem2> visibleModel = VisibleItems(document, document.ModelSpace, modelView, handles);
                var kept = new List<string>(visibleModel.Count);

                for (int i = 0; i < visibleModel.Count; i++)
                {
                    DisplayItem2 item = visibleModel[i];

                    if (!item.IsHiddenBy(vp.FrozenLayers) && item.Handle != null)
                    {
                        kept.Add(item.Handle);
                    }
                }

                if (kept.Count == 0)
                {
                    return;
                }

                activeHandles = kept;
            }

            bool layoutAxisAligned = IsAxisAligned(layoutM);
            var oneVp = new List<DisplayViewport2> { vp };
            float[] zeroPad = { 0f };
            CollectUnfadedOverViewports(
                document,
                layout,
                layoutView,
                new[] { through.Handle },
                oneVp,
                zeroPad,
                layoutM,
                layoutZoom,
                options,
                true,
                out _,
                out _,
                out List<int> overVp
            );

            DisplayBox paper =
                !layout.IsModel && options.Paper != options.Background ? layout.PaperBounds : DisplayBox.Empty;
            double clampedShare = double.IsNaN(share) ? 0.0 : Math.Max(0.0, Math.Min(1.0, share));

            canvas.Save();

            try
            {
                ClipViewport(canvas, vp, layoutM, layoutZoom, layoutAxisAligned, 0f, true);

                // When non-faded layout items sit over the viewport, isolate the blank and faded passes in a layer so
                // those items can be composited back with SrcATop strictly over blanked pixels; pixels the fade did not
                // touch stay untouched and antialiased note edges never darken from a second pass.
                bool isolateForOverVp = overVp.Count > 0;

                if (isolateForOverVp)
                {
                    canvas.SaveLayer();
                }

                try
                {
                    if (paper.IsEmpty || paper.Contains(vp.VisibleBounds))
                    {
                        RenderFaded(
                            canvas,
                            document,
                            document.ModelSpace,
                            modelView,
                            options,
                            activeHandles,
                            clampedShare,
                            options.Paper
                        );
                    }
                    else
                    {
                        if (paper.Intersects(vp.VisibleBounds))
                        {
                            canvas.Save();

                            try
                            {
                                ClipPaper(canvas, paper, layoutM, layoutAxisAligned, SKClipOperation.Intersect);
                                RenderFaded(
                                    canvas,
                                    document,
                                    document.ModelSpace,
                                    modelView,
                                    options,
                                    activeHandles,
                                    0.0,
                                    options.Paper
                                );
                            }
                            finally
                            {
                                canvas.Restore();
                            }

                            canvas.Save();

                            try
                            {
                                ClipPaper(canvas, paper, layoutM, layoutAxisAligned, SKClipOperation.Difference);
                                RenderFaded(
                                    canvas,
                                    document,
                                    document.ModelSpace,
                                    modelView,
                                    options,
                                    activeHandles,
                                    0.0,
                                    options.Background
                                );
                            }
                            finally
                            {
                                canvas.Restore();
                            }
                        }
                        else
                        {
                            RenderFaded(
                                canvas,
                                document,
                                document.ModelSpace,
                                modelView,
                                options,
                                activeHandles,
                                0.0,
                                options.Background
                            );
                        }

                        if (clampedShare > 0.0)
                        {
                            Affine2 modelM = modelView.DrawingToScreen;
                            double modelZoom = modelM.Scale;

                            if (modelZoom > 0.0 && !double.IsInfinity(modelZoom))
                            {
                                List<DisplayItem2> modelItems = VisibleItems(
                                    document,
                                    document.ModelSpace,
                                    modelView,
                                    activeHandles
                                );

                                if (modelItems.Count > 0)
                                {
                                    _fading = true;

                                    try
                                    {
                                        using (var stroke = NewStroke())
                                        using (var fill = NewFill())
                                        using (var dashes = new DashCache(stroke, _plot?.PerMillimetre ?? 0.0))
                                        {
                                            DrawFadedLayer(
                                                canvas,
                                                document,
                                                modelItems,
                                                modelM,
                                                modelZoom,
                                                options,
                                                stroke,
                                                fill,
                                                options.Paper,
                                                clampedShare,
                                                dashes
                                            );
                                        }
                                    }
                                    finally
                                    {
                                        _fading = false;
                                    }
                                }
                            }
                        }
                    }

                    if (isolateForOverVp)
                    {
                        using (var atop = new SKPaint { BlendMode = SKBlendMode.SrcATop })
                        {
                            canvas.SaveLayer(atop);

                            try
                            {
                                using (var stroke = NewStroke())
                                using (var fill = NewFill())
                                using (var dashes = new DashCache(stroke, _plot?.PerMillimetre ?? 0.0))
                                {
                                    RedrawUnfadedOverViewports(
                                        canvas,
                                        document,
                                        spaceList,
                                        overVp,
                                        oneVp,
                                        zeroPad,
                                        null,
                                        null,
                                        layoutM,
                                        layoutZoom,
                                        layoutAxisAligned,
                                        options,
                                        stroke,
                                        fill,
                                        options.BackgroundOf(layout),
                                        dashes,
                                        false
                                    );
                                }
                            }
                            finally
                            {
                                canvas.Restore();
                            }
                        }
                    }
                }
                finally
                {
                    if (isolateForOverVp)
                    {
                        canvas.Restore();
                    }
                }
            }
            finally
            {
                canvas.Restore();
                TrimChainPath();
            }
        }

        private void DrawFadedLayer(
            SKCanvas canvas,
            CadDocument document,
            List<DisplayItem2> items,
            Affine2 m,
            double zoom,
            CanvasOptions options,
            SKPaint stroke,
            SKPaint fill,
            int background,
            double clampedShare,
            DashCache dashes
        )
        {
            using (var layer = new SKPaint { Color = new SKColor(0, 0, 0, (byte)Math.Round(255.0 * clampedShare)) })
            {
                canvas.SaveLayer(layer);
                var clip = new ClipRun(canvas, m, options.IdOf == null);

                try
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        DisplayItem2 item = items[i];
                        clip.Enter(item.BlockClip);
                        DrawWhole(
                            canvas,
                            document,
                            item,
                            m,
                            zoom,
                            options,
                            stroke,
                            fill,
                            false,
                            false,
                            background,
                            dashes
                        );
                    }
                }
                finally
                {
                    clip.Leave();
                    canvas.Restore();
                }
            }
        }

        private static bool ViewportHasModel(DisplayViewport2 viewport) => viewport.ShowsModel;

        private static SKRect ScreenRect(DisplayBox box, Affine2 m, float pad = 0f)
        {
            DisplayBox screen = m.Transform(box);
            return new SKRect(
                (float)screen.MinX - pad,
                (float)screen.MinY - pad,
                (float)screen.MaxX + pad,
                (float)screen.MaxY + pad
            );
        }

        private static float ViewportBlankPad(
            CadDocument document,
            DisplayList2 spaceList,
            PickIndex index,
            DisplayViewport2 viewport,
            CanvasOptions options
        )
        {
            double lineWeight = viewport.Style.LineWeight;

            if (viewport.Clip != null)
            {
                if (
                    document != null
                    && !string.IsNullOrEmpty(viewport.Handle)
                    && document.FindEntity(viewport.Handle) is DxfViewport vpEntity
                    && vpEntity.NonRectClipEntity != null
                    && !string.IsNullOrEmpty(vpEntity.NonRectClipEntity.Handle)
                )
                {
                    List<int> places = index.IndicesOfHandles(new[] { vpEntity.NonRectClipEntity.Handle });

                    for (int i = 0; i < places.Count; i++)
                    {
                        lineWeight = Math.Max(lineWeight, spaceList.Items[places[i]].Style.LineWeight);
                    }
                }
            }
            else if (options.PlotPreview != null && viewport.IsFrameNotPlotted)
            {
                return 0f;
            }

            float width = LineWidth(options, lineWeight);
            return Math.Max(width * 0.5f + 1.5f, options.SelectedLineWidth * 0.5f + 0.5f);
        }

        private static DisplayBox ViewportBlankBounds(DisplayViewport2 viewport, double zoom, float pad)
        {
            DisplayBox raw = viewport.Clip != null ? viewport.VisibleBounds : viewport.Bounds;
            return pad > 0f ? raw.Inflate(pad / zoom) : raw;
        }

        // Returns the thread-static kept _chainPath (via RingsPath): callers must use it immediately and never dispose it.
        private static SKPath ViewportOutlinePath(DisplayViewport2 viewport, Affine2 m, double zoom, float pad) =>
            viewport.Clip != null
                ? RingsPath(viewport.Clip.FlattenAll(OutlineTolerance / zoom), m)
                : RingsPath(new[] { Frame(pad > 0f ? viewport.Bounds.Inflate(pad / zoom) : viewport.Bounds) }, m);

        private static SKPath ExpandedClipPath(DisplayViewport2 viewport, Affine2 m, double zoom, float pad)
        {
            // RingsPath returns the thread-static kept _chainPath (do not dispose basePath).
            SKPath basePath = RingsPath(viewport.Clip.FlattenAll(OutlineTolerance / zoom), m);

            using (
                var rimPaint = new SKPaint
                {
                    IsStroke = true,
                    StrokeWidth = pad * 2f,
                    StrokeJoin = SKStrokeJoin.Miter,
                    StrokeMiter = 4f,
                    StrokeCap = SKStrokeCap.Round,
                }
            )
            using (SKPath rim = rimPaint.GetFillPath(basePath))
            {
                return rim != null ? basePath.Op(rim, SKPathOp.Union) : null;
            }
        }

        private static void ClipViewport(
            SKCanvas canvas,
            DisplayViewport2 viewport,
            Affine2 m,
            double zoom,
            bool axisAligned,
            float pad,
            bool antialias,
            SKPath expandedClip = null
        )
        {
            if (expandedClip != null)
            {
                canvas.ClipPath(expandedClip, SKClipOperation.Intersect, antialias);
            }
            else if (viewport.Clip == null && axisAligned)
            {
                canvas.ClipRect(ScreenRect(viewport.Bounds, m, pad));
            }
            else
            {
                canvas.ClipPath(ViewportOutlinePath(viewport, m, zoom, pad), SKClipOperation.Intersect, antialias);
            }
        }

        private static SKPath BuildViewportUnionPath(
            List<DisplayViewport2> viewports,
            float[] pads,
            SKPath[] expandedClips,
            Affine2 m,
            double zoom,
            bool axisAligned
        )
        {
            SKPath union = null;

            try
            {
                for (int i = 0; i < viewports.Count; i++)
                {
                    DisplayViewport2 vp = viewports[i];
                    float pad = pads[i];
                    SKPath expanded = expandedClips?[i];

                    using (var builder = new SKPathBuilder())
                    {
                        if (expanded != null)
                        {
                            builder.FillType = SKPathFillType.EvenOdd;
                            builder.AddPath(expanded);
                        }
                        else if (vp.Clip == null && axisAligned)
                        {
                            builder.AddRect(ScreenRect(vp.Bounds, m, pad));
                        }
                        else
                        {
                            builder.FillType = SKPathFillType.EvenOdd;
                            builder.AddPath(ViewportOutlinePath(vp, m, zoom, pad));
                        }

                        using (SKPath piece = builder.Detach())
                        {
                            if (union == null)
                            {
                                union = new SKPath(piece);
                            }
                            else
                            {
                                SKPath combined = union.Op(piece, SKPathOp.Union);

                                if (combined != null)
                                {
                                    union.Dispose();
                                    union = combined;
                                }
                                else
                                {
                                    using (var merged = new SKPathBuilder(union))
                                    {
                                        merged.AddPath(piece);
                                        union.Dispose();
                                        union = merged.Detach();
                                    }
                                }
                            }
                        }
                    }
                }

                return union;
            }
            catch
            {
                union?.Dispose();
                throw;
            }
        }

        private void FillGround(
            SKCanvas canvas,
            CadSpace space,
            DisplayBox area,
            Affine2 m,
            CanvasOptions options,
            SKPaint fill,
            int background
        )
        {
            if (space.IsModel)
            {
                fill.Color = Color(background, 255);
                canvas.DrawPaint(fill);
                return;
            }

            DisplayBox paper = space.PaperBounds;

            if (!paper.IsEmpty && paper.Contains(area))
            {
                fill.Color = Color(options.Paper, 255);
                canvas.DrawPaint(fill);
                return;
            }

            fill.Color = Color(options.Background, 255);
            canvas.DrawPaint(fill);
            DrawPaper(canvas, paper, m, options, DisplayBox.Empty);
        }

        private void BlankViewport(
            SKCanvas canvas,
            CadSpace space,
            DisplayViewport2 viewport,
            float pad,
            SKPath expandedClip,
            Affine2 m,
            double zoom,
            bool axisAligned,
            CanvasOptions options,
            SKPaint fill,
            int background
        )
        {
            DisplayBox area = ViewportBlankBounds(viewport, zoom, pad);
            canvas.Save();

            try
            {
                // The blank/redraw mask is already padded past every visible edge; a hard pixel mask (antialias = false)
                // avoids fractional coverage seams where non-faded paper items cross the mask boundary.
                ClipViewport(canvas, viewport, m, zoom, axisAligned, pad, false, expandedClip);
                FillGround(canvas, space, area, m, options, fill, background);
            }
            finally
            {
                canvas.Restore();
            }
        }

        private static void ClipPaper(
            SKCanvas canvas,
            DisplayBox paper,
            Affine2 m,
            bool axisAligned,
            SKClipOperation op
        )
        {
            if (axisAligned)
            {
                canvas.ClipRect(ScreenRect(paper, m), op);
            }
            else
            {
                canvas.ClipPath(RingsPath(new[] { Frame(paper) }, m), op, true);
            }
        }

        private void BlankLayoutItem(
            SKCanvas canvas,
            CadDocument document,
            DisplayItem2 item,
            DisplayBox paper,
            Affine2 m,
            double zoom,
            bool axisAligned,
            CanvasOptions options,
            SKPaint stroke,
            SKPaint fill,
            SKColorFilter paperBlank,
            SKColorFilter canvasBlank,
            DashCache dashes
        )
        {
            if (!paper.Intersects(item.VisibleBounds))
            {
                _blankFilter = canvasBlank;
                DrawItem(
                    canvas,
                    document,
                    item,
                    m,
                    zoom,
                    options,
                    stroke,
                    fill,
                    true,
                    false,
                    options.Background,
                    dashes
                );
                return;
            }

            canvas.Save();

            try
            {
                ClipPaper(canvas, paper, m, axisAligned, SKClipOperation.Intersect);
                _blankFilter = paperBlank;
                DrawItem(canvas, document, item, m, zoom, options, stroke, fill, true, false, options.Paper, dashes);
            }
            finally
            {
                canvas.Restore();
            }

            canvas.Save();

            try
            {
                ClipPaper(canvas, paper, m, axisAligned, SKClipOperation.Difference);
                _blankFilter = canvasBlank;
                DrawItem(
                    canvas,
                    document,
                    item,
                    m,
                    zoom,
                    options,
                    stroke,
                    fill,
                    true,
                    false,
                    options.Background,
                    dashes
                );
            }
            finally
            {
                canvas.Restore();
            }
        }

        private static void CollectUnfadedOverViewports(
            CadDocument document,
            CadSpace space,
            CadView view,
            IReadOnlyCollection<string> handles,
            List<DisplayViewport2> fadedViewports,
            float[] pads,
            Affine2 m,
            double zoom,
            CanvasOptions options,
            bool splitAtViewport,
            out DisplayList2 spaceList,
            out List<int> before,
            out List<int> after
        )
        {
            spaceList = document.GetDisplay(space);
            before = new List<int>();
            after = new List<int>();
            PickIndex index = document.GetPickIndex(space);
            var vpBoxes = new DisplayBox[fadedViewports.Count];
            DisplayBox unionBox = DisplayBox.Empty;
            var vpHandles = new List<string>(fadedViewports.Count);

            for (int i = 0; i < fadedViewports.Count; i++)
            {
                DisplayViewport2 vp = fadedViewports[i];
                DisplayBox box = ViewportBlankBounds(vp, zoom, pads[i]).Inflate(8.0 / zoom);
                vpBoxes[i] = box;
                unionBox = unionBox.Union(box);

                if (!string.IsNullOrEmpty(vp.Handle))
                {
                    vpHandles.Add(vp.Handle);
                }
            }

            DisplayBox visible = view.VisibleBox;
            var clampedUnion = new DisplayBox(
                Math.Max(unionBox.MinX, visible.MinX),
                Math.Max(unionBox.MinY, visible.MinY),
                Math.Min(unionBox.MaxX, visible.MaxX),
                Math.Min(unionBox.MaxY, visible.MaxY)
            );

            if (clampedUnion.IsEmpty)
            {
                return;
            }

            int minVpIndex = int.MaxValue;

            if (splitAtViewport)
            {
                List<int> vpPlaces = index.IndicesOfHandles(vpHandles);

                for (int i = 0; i < vpPlaces.Count; i++)
                {
                    int idx = vpPlaces[i];

                    if (idx < minVpIndex && spaceList.Items[idx] is DisplayViewport2)
                    {
                        minVpIndex = idx;
                    }
                }
            }

            // A text's glyphs can extend past its estimated display box: reuse the bands' TextInks index so notes beside
            // a faded viewport whose letters cross into it are also redrawn.
            TextInks texts = TextsFor(spaceList, options.FontName);
            DisplayBox grown = texts.MaxReach > 0.0 ? clampedUnion.Inflate(texts.MaxReach) : clampedUnion;
            var queryBox = new DisplayBox(
                Math.Max(grown.MinX, visible.MinX),
                Math.Max(grown.MinY, visible.MinY),
                Math.Min(grown.MaxX, visible.MaxX),
                Math.Min(grown.MaxY, visible.MaxY)
            );
            DisplayBox screenBox = m.Transform(clampedUnion);
            var blankRows = new SKRectI(
                (int)Math.Floor(screenBox.MinX),
                (int)Math.Floor(screenBox.MinY),
                (int)Math.Ceiling(screenBox.MaxX),
                (int)Math.Ceiling(screenBox.MaxY)
            );

            HashSet<string> fadedSet = HandleSet(handles);
            IReadOnlyList<DisplayItem2> all = spaceList.Items;
            IReadOnlyList<int> candidates = WithFewTexts(
                index.IndicesIn(queryBox),
                texts,
                all,
                visible,
                m,
                options,
                blankRows
            );

            for (int k = 0; k < candidates.Count; k++)
            {
                int idx = candidates[k];
                DisplayItem2 candidate = all[idx];

                if (candidate.Handle != null && fadedSet.Contains(candidate.Handle))
                {
                    continue;
                }

                bool hits = false;

                if (candidate is DisplayText2 text)
                {
                    DisplayBox ink = DisplayBox.Empty;

                    if (!InkOf(text, options.FontName, ref ink))
                    {
                        hits = true;
                    }
                    else
                    {
                        for (int j = 0; j < vpBoxes.Length; j++)
                        {
                            if (ink.Intersects(vpBoxes[j]))
                            {
                                hits = true;
                                break;
                            }
                        }
                    }
                }
                else if (candidate is DisplayRay2)
                {
                    hits = true;
                }
                else
                {
                    DisplayBox bounds = candidate.VisibleBounds;

                    for (int j = 0; j < vpBoxes.Length; j++)
                    {
                        if (bounds.Intersects(vpBoxes[j]))
                        {
                            hits = true;
                            break;
                        }
                    }
                }

                if (!hits)
                {
                    continue;
                }

                if (splitAtViewport && idx < minVpIndex)
                {
                    before.Add(idx);
                }
                else
                {
                    after.Add(idx);
                }
            }
        }

        private void RedrawUnfadedOverViewports(
            SKCanvas canvas,
            CadDocument document,
            DisplayList2 spaceList,
            List<int> indices,
            List<DisplayViewport2> fadedViewports,
            float[] pads,
            SKPath[] expandedClips,
            SKPath unionClip,
            Affine2 m,
            double zoom,
            bool axisAligned,
            CanvasOptions options,
            SKPaint stroke,
            SKPaint fill,
            int background,
            DashCache dashes,
            bool clip
        )
        {
            bool wasFading = _fading;
            _fading = false;
            canvas.Save();

            try
            {
                if (clip)
                {
                    if (fadedViewports.Count == 1)
                    {
                        ClipViewport(
                            canvas,
                            fadedViewports[0],
                            m,
                            zoom,
                            axisAligned,
                            pads[0],
                            false,
                            expandedClips?[0]
                        );
                    }
                    else
                    {
                        canvas.ClipPath(unionClip, SKClipOperation.Intersect, false);
                    }
                }

                IReadOnlyList<DisplayItem2> all = spaceList.Items;

                using (var dots = new Dots(new ClipRun(canvas, m, true)))
                {
                    for (int k = 0; k < indices.Count; k++)
                    {
                        DisplayItem2 item = all[indices[k]];

                        if (options.PlotPreview != null && item.IsNotPlotted)
                        {
                            continue;
                        }

                        if (IsDot(item, options, zoom))
                        {
                            AddDot(dots, canvas, item, m, options, false, false, background);
                            continue;
                        }

                        dots.Flush(canvas);
                        dots.Clip.Enter(item.BlockClip);
                        DrawWhole(
                            canvas,
                            document,
                            item,
                            m,
                            zoom,
                            options,
                            stroke,
                            fill,
                            false,
                            false,
                            background,
                            dashes
                        );
                    }

                    dots.Flush(canvas);
                }
            }
            finally
            {
                canvas.Restore();
                _fading = wasFading;
            }
        }

        /// <summary>
        /// Draws display items that are not in the drawing over what the canvas holds, each as the scene draws it: the table a
        /// cell of which is typed in, laid out for the words typed.
        /// </summary>
        /// <param name="canvas">The canvas holding the scene.</param>
        /// <param name="document">The document.</param>
        /// <param name="space">The space shown.</param>
        /// <param name="view">The view the scene was drawn at.</param>
        /// <param name="options">How the scene was drawn.</param>
        /// <param name="items">The items.</param>
        internal void RenderItems(
            SKCanvas canvas,
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options,
            IReadOnlyList<DisplayItem2> items
        )
        {
            Affine2 m = view.DrawingToScreen;
            double zoom = m.Scale;

            if (!(zoom > 0.0) || double.IsInfinity(zoom) || items.Count == 0)
            {
                return;
            }

            int background = options.BackgroundOf(space);

            try
            {
                using (var stroke = NewStroke())
                using (var fill = NewFill())
                using (var dashes = new DashCache(stroke, _plot?.PerMillimetre ?? 0.0))
                {
                    var clip = new ClipRun(canvas, m, options.IdOf == null);

                    try
                    {
                        for (int i = 0; i < items.Count; i++)
                        {
                            DisplayItem2 item = items[i];
                            clip.Enter(item.BlockClip);
                            DrawWhole(
                                canvas,
                                document,
                                item,
                                m,
                                zoom,
                                options,
                                stroke,
                                fill,
                                false,
                                false,
                                background,
                                dashes
                            );
                        }
                    }
                    finally
                    {
                        clip.Leave();
                    }
                }
            }
            finally
            {
                TrimChainPath();
            }
        }

        /// <summary>
        /// Draws faded alternate scale representations for selected annotative entities when
        /// <see cref="CadDocument.SelectionAnnoDisplay"/> (<c>SELECTIONANNODISPLAY</c>) is on, matching AutoCAD 2021.
        /// </summary>
        private void RenderAlternateAnnotationScales(
            SKCanvas canvas,
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options,
            IReadOnlyCollection<string> handles
        )
        {
            if (
                document == null
                || space == null
                || options.IdOf != null
                || _plot != null
                || document.SelectionAnnoDisplay == 0
                || handles == null
                || handles.Count == 0
            )
            {
                return;
            }

            DisplayList2 list = document.GetDisplay(space);

            if (list == null || !list.AnnotativeSeen)
            {
                return;
            }

            string activeScale = space.IsModel ? CadAnnotationScale.CurrentScaleName(document) : "1:1";
            bool allVisible = CadLayouts.AnnoAllVisibleOf(document, space);
            int editCount = document.DisplayEditCount;
            IReadOnlyList<DisplayItem2> alternates = CachedAlternateScales(
                document,
                space,
                list,
                editCount,
                activeScale,
                allVisible,
                handles
            );

            if (alternates.Count == 0)
            {
                return;
            }

            double previousFade = options.Fade;
            options.Fade = Math.Max(previousFade, 0.6);

            try
            {
                RenderItems(canvas, document, space, view, options, alternates);
            }
            finally
            {
                options.Fade = previousFade;
            }
        }

        private IReadOnlyList<DisplayItem2> CachedAlternateScales(
            CadDocument document,
            CadSpace space,
            DisplayList2 list,
            int editCount,
            string activeScale,
            bool allVisible,
            IReadOnlyCollection<string> handles
        )
        {
            bool fromSelection = ReferenceEquals(handles, document.Selection.Handles);
            int selectionVersion = document.Selection.Version;

            if (
                _altItems != null
                && _altDoc != null
                && _altDoc.TryGetTarget(out CadDocument cachedDoc)
                && ReferenceEquals(cachedDoc, document)
                && _altSpace != null
                && _altSpace.TryGetTarget(out CadSpace cachedSpace)
                && ReferenceEquals(cachedSpace, space)
                && _altList != null
                && _altList.TryGetTarget(out DisplayList2 cachedList)
                && ReferenceEquals(cachedList, list)
                && _altEditCount == editCount
                && _altAllVisible == allVisible
                && string.Equals(_altScale, activeScale, StringComparison.OrdinalIgnoreCase)
                && MatchesCachedHandles(handles, fromSelection, selectionVersion)
            )
            {
                return _altItems;
            }

            var handleSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in handles)
            {
                if (!string.IsNullOrEmpty(handle))
                {
                    handleSet.Add(handle);
                }
            }

            IReadOnlyList<DisplayItem2> built = new DisplayBuilder(document.Database, document).BuildAlternateScales(
                space.Block,
                handleSet,
                activeScale,
                allVisible
            );
            _altDoc = new WeakReference<CadDocument>(document);
            _altSpace = new WeakReference<CadSpace>(space);
            _altList = new WeakReference<DisplayList2>(list);
            _altEditCount = editCount;
            _altScale = activeScale;
            _altAllVisible = allVisible;
            _altFromSelection = fromSelection;
            _altSelectionVersion = selectionVersion;
            _altHandleSet = handleSet;
            _altItems = built;
            AlternateScaleBuildCount++;
            return built;
        }

        private bool MatchesCachedHandles(IReadOnlyCollection<string> handles, bool fromSelection, int selectionVersion)
        {
            if (fromSelection && _altFromSelection && _altSelectionVersion == selectionVersion)
            {
                return true;
            }

            if (_altHandleSet == null)
            {
                return false;
            }

            if (handles.Count == 1 && _altHandleSet.Count == 1)
            {
                foreach (string only in handles)
                {
                    return !string.IsNullOrEmpty(only) && _altHandleSet.Contains(only);
                }
            }

            return _altHandleSet.SetEquals(handles);
        }

        /// <summary>A case-insensitive handle set, reusing <paramref name="handles"/> where it already is one.</summary>
        private static HashSet<string> HandleSet(IReadOnlyCollection<string> handles) =>
            handles is HashSet<string> set && Equals(set.Comparer, StringComparer.OrdinalIgnoreCase)
                ? set
                : new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);

        /// <summary>The display items of entities that the view shows, in the order of the drawing, each once; of a clipped one, those whose part inside the clip is in the view.</summary>
        internal static List<DisplayItem2> VisibleItems(
            CadDocument document,
            CadSpace space,
            CadView view,
            IReadOnlyCollection<string> handles
        )
        {
            DisplayBox visible = view.VisibleBox;

            if (visible.IsEmpty)
            {
                return new List<DisplayItem2>();
            }

            DisplayList2 list = document.GetDisplay(space);
            IReadOnlyList<DisplayItem2> all = list.Items;
            int total = all.Count;

            if (total == 0)
            {
                return new List<DisplayItem2>();
            }

            // A small selection looks up each handle in the pick index; a large share of the list scans once without
            // allocating per-handle arrays or sorting every index.
            if (PickIndex.LookUpByHandle(handles.Count, total))
            {
                List<int> places = document.GetPickIndex(space).IndicesOfHandles(handles);
                var small = new List<DisplayItem2>(places.Count);

                for (int k = 0; k < places.Count; k++)
                {
                    DisplayItem2 item = all[places[k]];

                    if (item.VisibleBounds.Intersects(visible))
                    {
                        small.Add(item);
                    }
                }

                return small;
            }

            HashSet<string> wanted = HandleSet(handles);
            DisplayBox bounds = list.Bounds;
            bool zoomedIn =
                !visible.Contains(bounds)
                && bounds.Width > 0.0
                && bounds.Height > 0.0
                && visible.Width * visible.Height * 16.0 < bounds.Width * bounds.Height;
            IReadOnlyList<int> shown = zoomedIn ? document.GetPickIndex(space).IndicesIn(visible) : null;
            var items = new List<DisplayItem2>(
                shown != null ? shown.Count
                : visible.Contains(bounds) ? Math.Min(total, handles.Count)
                : 0
            );
            string lastHandle = null;
            bool lastWanted = false;

            void TakeIfWanted(DisplayItem2 item)
            {
                string handle = item.Handle;

                if (string.IsNullOrEmpty(handle))
                {
                    return;
                }

                if (!ReferenceEquals(handle, lastHandle))
                {
                    lastHandle = handle;
                    lastWanted = wanted.Contains(handle);
                }

                if (lastWanted)
                {
                    items.Add(item);
                }
            }

            if (shown != null)
            {
                for (int k = 0; k < shown.Count; k++)
                {
                    DisplayItem2 item = all[shown[k]];

                    // What is shown of a clipped item is within its clip's box.
                    if (item.BlockClip == null || item.VisibleBounds.Intersects(visible))
                    {
                        TakeIfWanted(item);
                    }
                }
            }
            else
            {
                for (int i = 0; i < total; i++)
                {
                    DisplayItem2 item = all[i];

                    if (item.VisibleBounds.Intersects(visible))
                    {
                        TakeIfWanted(item);
                    }
                }
            }

            return items;
        }

        /// <summary>The fewest items drawn highlighted that are shared out among threads; fewer are drawn on the calling thread.</summary>
        private const int HighlightTilesLeast = 4000;

        private static SKPaint NewStroke() =>
            new SKPaint
            {
                IsStroke = true,
                IsAntialias = true,
                StrokeCap = SKStrokeCap.Butt,
                StrokeJoin = SKStrokeJoin.Miter,
            };

        private static SKPaint NewFill() => new SKPaint { IsStroke = false, IsAntialias = true };

        /// <summary>
        /// One item drawn highlighted: a viewport by its frame, a wipeout by its outline, and a picture by its frame or clip,
        /// one under half a pixel as a dot of the highlight's colour, anything else as selected or hovered, under the clip of
        /// its block where it has one. The clip is put on by the run of <paramref name="dots"/>, once for the items that
        /// follow with the same.
        /// </summary>
        private void DrawHighlighted(
            SKCanvas canvas,
            CadDocument document,
            DisplayItem2 item,
            Affine2 m,
            double zoom,
            CanvasOptions options,
            SKPaint stroke,
            SKPaint fill,
            Dots dots,
            bool hover,
            int background,
            DashCache dashes
        )
        {
            if (IsDot(item, options, zoom))
            {
                AddDot(dots, canvas, item, m, options, !hover, hover, background);
                return;
            }

            dots.Flush(canvas);

            if (item is DisplayViewport2 || (item is DisplayFill2 area && area.IsMask) || item is DisplayImage2)
            {
                dots.Clip.Enter(item.BlockClip);
                dashes.Clear();
                stroke.Color = ColorOf(item, options, !hover, hover, background);
                stroke.StrokeWidth = Math.Max(options.MinimumLineWidth, options.SelectedLineWidth);
                IReadOnlyList<double[]> rings =
                    item is DisplayFill2 mask ? mask.Rings
                    : item is DisplayImage2 picture ? PictureOutline(picture)
                    : item is DisplayViewport2 clipped && clipped.Clip != null
                        ? clipped.Clip.FlattenAll(OutlineTolerance / zoom)
                    : new[] { Frame(item.Bounds) };

                canvas.DrawPath(RingsPath(rings, m), stroke);

                return;
            }

            dots.Clip.Enter(item.BlockClip);
            DrawWhole(canvas, document, item, m, zoom, options, stroke, fill, !hover, hover, background, dashes);
        }

        /// <summary>
        /// The highlight of many items drawn by several threads at once, pixel for pixel as one thread draws it. The canvas is
        /// cut into tiles, a thread each; an item whose pixels can only fall in one tile is drawn by that tile's thread, and an
        /// item reaching into several is drawn once every one of those threads has drawn what comes before it, by the last to
        /// get there, while the others wait. An item whose pixels cannot be bounded (a text, a hatch, a ray, a picture) reaches
        /// into every tile, so it is drawn with every other thread waiting. So any two items that may touch a pixel in common
        /// are drawn in the order of the drawing, and each draw is the same draw on the whole canvas a single thread makes: no
        /// tile clips anything, which would move the edges of what crosses its border by a shade. All of a drawing of 100 000
        /// entities selected is highlighted in 150 ms rather than 300 on 24 processors.
        /// </summary>
        private static class HighlightTiles
        {
            /// <summary>The most tiles, and so threads.</summary>
            private const int MostTiles = 16;

            /// <summary>
            /// Draws the items highlighted, as <see cref="DrawHighlighted"/> one after another would, on several threads; false,
            /// drawing nothing, where the canvas is not the whole of <paramref name="pixels"/> unmoved and unclipped, or where
            /// the items are laid so that the threads would mostly wait for each other.
            /// </summary>
            public static bool TryDraw(
                SkiaCanvasRenderer renderer,
                SKCanvas canvas,
                SKPixmap pixels,
                CadDocument document,
                List<DisplayItem2> items,
                Affine2 m,
                double zoom,
                CanvasOptions options,
                bool hover,
                int background
            )
            {
                if (
                    pixels.Width <= 0
                    || pixels.Height <= 0
                    || pixels.RowBytes <= 0
                    || pixels.GetPixels() == IntPtr.Zero
                )
                {
                    return false;
                }

                if (!CoversPixmap(canvas, pixels))
                {
                    return false;
                }

                var probeInfo = new SKImageInfo(pixels.Width, pixels.Height, pixels.ColorType, pixels.AlphaType);

                using (SKSurface probe = SKSurface.Create(probeInfo, pixels.GetPixels(), pixels.RowBytes))
                {
                    if (probe == null)
                    {
                        return false;
                    }
                }

                int n = items.Count;

                // Each item's box in pixels; nought for an item that draws nothing, NaN for one that cannot be bounded.
                var boxes = new double[4 * n];

                for (int i = 0; i < n; i++)
                {
                    if (DrawsNothing(items[i], zoom, renderer, options))
                    {
                        continue;
                    }

                    if (
                        PixelBox(
                            items[i],
                            m,
                            options,
                            hover,
                            out double x0,
                            out double y0,
                            out double x1,
                            out double y1
                        )
                    )
                    {
                        boxes[4 * i] = x0;
                        boxes[4 * i + 1] = y0;
                        boxes[4 * i + 2] = x1;
                        boxes[4 * i + 3] = y1;
                    }
                    else
                    {
                        boxes[4 * i] = double.NaN;
                    }
                }

                // The tiles laid as columns, as rows or as a grid, whichever the threads would finish soonest: a thread waits
                // at each item it shares for the others to reach it, so tiles laid as rows over a drawing made row by row up
                // the sheet draw one after another, and columns draw it side by side.
                int count = Math.Min(MostTiles, Environment.ProcessorCount);
                int grid = (int)Math.Ceiling(Math.Sqrt(count));
                int columns = 0,
                    rows = 0,
                    soonest = int.MaxValue;
                int[] masks = null;

                foreach (
                    int[] layout in new[]
                    {
                        new[] { count, 1 },
                        new[] { 1, count },
                        new[] { grid, Math.Max(1, count / grid) },
                    }
                )
                {
                    int[] laid = Masks(boxes, n, layout[0], layout[1], pixels.Width, pixels.Height, out int finish);

                    if (finish < soonest)
                    {
                        soonest = finish;
                        masks = laid;
                        columns = layout[0];
                        rows = layout[1];
                    }
                }

                if (soonest > n / 2)
                {
                    return false;
                }

                bool drawn = Draw(
                    renderer,
                    pixels,
                    document,
                    items,
                    masks,
                    columns * rows,
                    m,
                    zoom,
                    options,
                    hover,
                    background
                );

                if (drawn)
                {
                    renderer.LastHighlightTiles = columns * rows;
                }

                return drawn;
            }

            /// <summary>
            /// Draws the items across dedicated worker threads, one per tile; returns false without drawing when the
            /// shared worker pool is already busy so the caller falls back cleanly to single-thread drawing rather than
            /// queuing cooperatively spin-waiting tiles on the .NET thread pool.
            /// </summary>
            private static bool Draw(
                SkiaCanvasRenderer renderer,
                SKPixmap pixels,
                CadDocument document,
                List<DisplayItem2> items,
                int[] masks,
                int count,
                Affine2 m,
                double zoom,
                CanvasOptions options,
                bool hover,
                int background
            )
            {
                int n = items.Count;
                var queues = new List<int>[count];

                for (int t = 0; t < count; t++)
                {
                    queues[t] = new List<int>(n / count * 2);
                }

                // How many tiles have still to reach each item, and whether it is drawn.
                var waiting = new int[n];
                var drawn = new int[n];

                for (int i = 0; i < n; i++)
                {
                    for (int t = 0; t < count; t++)
                    {
                        if ((masks[i] & (1 << t)) != 0)
                        {
                            queues[t].Add(i);
                            waiting[i]++;
                        }
                    }
                }

                var info = new SKImageInfo(pixels.Width, pixels.Height, pixels.ColorType, pixels.AlphaType);
                IntPtr address = pixels.GetPixels();
                int rowBytes = pixels.RowBytes;
                Exception failure = null;

                if (!RenderWorkerPool.TryRun(count, t =>
                    {
                        List<int> queue = queues[t];

                        try
                        {
                            using (SKSurface surface = SKSurface.Create(info, address, rowBytes))
                            {
                                if (surface == null)
                                {
                                    throw new InvalidOperationException(
                                        "Could not create a tile surface for highlight rendering."
                                    );
                                }

                                using (SKPaint stroke = NewStroke())
                                using (SKPaint fill = NewFill())
                                using (var dots = new Dots(new ClipRun(surface.Canvas, m, options.IdOf == null)))
                                using (var dashes = new DashCache(stroke, 0.0))
                                {
                                    // The tile draws only items whose pixels lie in its own, or all threads wait at it: a dot
                                    // written here touches no pixel another thread draws.
                                    if (pixels.ColorType == SKColorType.Bgra8888)
                                    {
                                        dots.Direct(address, rowBytes, new SKRectI(0, 0, info.Width, info.Height));
                                    }

                                    foreach (int i in queue)
                                    {
                                        // What this thread has put off is drawn before another may draw an item they share.
                                        bool shared = (masks[i] & (masks[i] - 1)) != 0;

                                        if (shared)
                                        {
                                            dots.Flush(surface.Canvas);
                                        }

                                        if (Interlocked.Decrement(ref waiting[i]) > 0)
                                        {
                                            // Another of its tiles draws it, once that one gets there.
                                            while (Volatile.Read(ref drawn[i]) == 0)
                                            {
                                                if (Volatile.Read(ref failure) != null)
                                                {
                                                    return;
                                                }

                                                Thread.Yield();
                                            }

                                            continue;
                                        }

                                        renderer.DrawHighlighted(
                                            surface.Canvas,
                                            document,
                                            items[i],
                                            m,
                                            zoom,
                                            options,
                                            stroke,
                                            fill,
                                            dots,
                                            hover,
                                            background,
                                            dashes
                                        );

                                        if (shared)
                                        {
                                            dots.Flush(surface.Canvas);
                                        }

                                        Volatile.Write(ref drawn[i], 1);
                                    }

                                    dots.Flush(surface.Canvas);
                                    surface.Canvas.Flush();
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Interlocked.CompareExchange(ref failure, ex, null);
                        }
                    }))
                {
                    return false;
                }

                if (failure != null)
                {
                    throw new InvalidOperationException("The highlight was not drawn: " + failure.Message, failure);
                }

                return true;
            }

            private static int TileIndex(double coordinate, double tileSize, int tiles)
            {
                double tile = Math.Floor(coordinate / tileSize);
                return tile <= 0.0 ? 0
                    : tile >= tiles - 1 ? tiles - 1
                    : (int)tile;
            }

            /// <summary>
            /// The tiles of each item for tiles laid <paramref name="columns"/> by <paramref name="rows"/> over the canvas, every
            /// tile for an item that cannot be bounded; and, counting each item drawn as one step, the step at which the last
            /// thread would finish, each waiting at an item it shares until the others reach it.
            /// </summary>
            private static int[] Masks(
                double[] boxes,
                int n,
                int columns,
                int rows,
                int width,
                int height,
                out int finish
            )
            {
                var masks = new int[n];
                var clocks = new int[columns * rows];
                double tileWidth = (double)width / columns;
                double tileHeight = (double)height / rows;

                for (int i = 0; i < n; i++)
                {
                    int c0 = 0,
                        r0 = 0,
                        c1 = columns - 1,
                        r1 = rows - 1;

                    if (!double.IsNaN(boxes[4 * i]))
                    {
                        c0 = TileIndex(boxes[4 * i], tileWidth, columns);
                        r0 = TileIndex(boxes[4 * i + 1], tileHeight, rows);
                        c1 = TileIndex(boxes[4 * i + 2], tileWidth, columns);
                        r1 = TileIndex(boxes[4 * i + 3], tileHeight, rows);
                    }

                    int mask = 0,
                        at = 0;

                    for (int r = r0; r <= r1; r++)
                    {
                        for (int c = c0; c <= c1; c++)
                        {
                            mask |= 1 << (r * columns + c);
                            at = Math.Max(at, clocks[r * columns + c]);
                        }
                    }

                    for (int r = r0; r <= r1; r++)
                    {
                        for (int c = c0; c <= c1; c++)
                        {
                            clocks[r * columns + c] = at + 1;
                        }
                    }

                    masks[i] = mask;
                }

                finish = 0;

                foreach (int clock in clocks)
                {
                    finish = Math.Max(finish, clock);
                }

                return masks;
            }

            /// <summary>Whether an item draws no pixel: a text of one look under <see cref="LeastTextPixels"/> high on the screen, where small texts are not drawn as bars.</summary>
            private static bool DrawsNothing(
                DisplayItem2 item,
                double zoom,
                SkiaCanvasRenderer renderer,
                CanvasOptions options
            ) =>
                renderer._plot == null
                && !options.SmallTextAsBars
                && item is DisplayText2 text
                && text.Parts == null
                && !text.IsQuick
                && text.Height * zoom < options.EffectiveSmallTextPixels(LeastTextPixels);

            /// <summary>Whether an item is a text of one look the screen draws as a bar, which lies in its box.</summary>
            private static bool IsBar(DisplayItem2 item, double zoom, CanvasOptions options) =>
                options.SmallTextAsBars
                && item is DisplayText2 text
                && text.Parts == null
                && !text.IsQuick
                && text.Height * zoom < options.EffectiveSmallTextPixels(BarTextPixels);

            /// <summary>
            /// The box on the canvas, in pixels, that holds every pixel an item drawn highlighted can touch: its box through the
            /// view, grown by the stroke's reach (half its width, four times over at a mitred corner), the shade of its edge and
            /// a pixel more. A text of one look drawn as a bar (<see cref="CanvasOptions.SmallTextAsBars"/>) is bounded too: the bar
            /// lies in its box. False for an item whose pixels cannot be so bounded: any other text, whose letters may reach past
            /// its box, a hatch, whose tint fills loops its box of lines may not hold, a ray, a picture, a gradient fill when hovered, which
            /// draws through the renderer's one shader cache and paint (a selected one is drawn as a solid fill, with none), and anything else.
            /// </summary>
            private static bool PixelBox(
                DisplayItem2 item,
                Affine2 m,
                CanvasOptions options,
                bool hover,
                out double x0,
                out double y0,
                out double x1,
                out double y1
            )
            {
                x0 = y0 = x1 = y1 = 0.0;

                if (
                    !(
                        item is DisplayPolyline2
                        || item is DisplayArc2
                        || (item is DisplayFill2 && !(hover && item is DisplayGradient2))
                        || item is DisplayViewport2
                        || IsBar(item, m.Scale, options)
                    )
                )
                {
                    return false;
                }

                DisplayBox screen = m.Transform(item.Bounds);
                x0 = screen.MinX;
                y0 = screen.MinY;
                x1 = screen.MaxX;
                y1 = screen.MaxY;
                double baseWidth = Math.Max(
                    options.MinimumLineWidth,
                    options.ShowLineWeights ? LineweightPixels(item.Style.LineWeight, options.LineweightScale) : 1.0
                );
                double width =
                    hover && options.PlotPreview == null && options.IdOf == null
                        ? Math.Max(baseWidth + 1.0, options.SelectedLineWidth)
                        : Math.Max(baseWidth, options.SelectedLineWidth);
                double reach = 2.0 * width + 3.0;
                x0 -= reach;
                y0 -= reach;
                x1 += reach;
                y1 += reach;
                return !double.IsNaN(x0 + y0 + x1 + y1) && !double.IsInfinity(x0 + y0 + x1 + y1);
            }
        }

        private void Draw(
            SKCanvas canvas,
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options,
            IReadOnlyCollection<string> selection,
            string hover,
            IReadOnlyCollection<string> preview = null,
            HashSet<string> only = null
        )
        {
            if (canvas == null)
            {
                throw new ArgumentNullException(nameof(canvas));
            }

            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            DropStaleAlternateCache(document);
            CadImageCache.BeginPass(_scene);
            canvas.Clear(
                Color(
                    options.IdOf != null
                        ? 0
                        : (space.IsBlockEditor ? options.BlockEditorBackground : options.Background),
                    255
                )
            );
            DisplayList2 list = document.GetDisplay(space);
            Affine2 m = view.DrawingToScreen;

            if (!space.IsModel && options.IdOf == null)
            {
                DrawPaper(
                    canvas,
                    space.PaperBounds,
                    m,
                    options,
                    options.ShowPrintableArea ? space.PrintableBounds : DisplayBox.Empty
                );
            }

            HashSet<string> selected = selection == null ? null : HandleSet(selection);
            HashSet<string> previewSet = preview != null && preview.Count > 0 ? HandleSet(preview) : null;
            DrawList(
                canvas,
                document,
                space,
                list,
                m,
                view.VisibleBox,
                options,
                selected,
                hover,
                previewSet,
                only,
                null,
                options.BackgroundOf(space)
            );

            if (only == null && selected != null && selected.Count > 0)
            {
                RenderAlternateAnnotationScales(canvas, document, space, view, options, selected);
            }
        }

        /// <summary>The ring of a box, its four corners.</summary>
        private static double[] Frame(DisplayBox box) =>
            new[] { box.MinX, box.MinY, box.MaxX, box.MinY, box.MaxX, box.MaxY, box.MinX, box.MaxY };

        /// <summary>Releases the typefaces, and lets the cache of pictures know the pictures this drew are no one's scene.</summary>
        public void Dispose()
        {
            ClearAlternateScaleCache();
            _scene.Dispose();

            foreach (SkiaCanvasRenderer helper in _bandHelpers)
            {
                helper.Dispose();
            }

            _bandHelpers.Clear();

            foreach (KeptFont font in _fonts.Values)
            {
                font.Dispose();
            }

            _fonts.Clear();

            foreach (SKTypeface face in _faces.Values)
            {
                face.Dispose();
            }

            _faces.Clear();
            _gradientFill?.Dispose();
            _gradientFill = null;
            _gradientAtlasPaint?.Dispose();
            _gradientAtlasPaint = null;
            _gradientAtlas?.Dispose();
            _gradientAtlas = null;

            if (_gradientShaders != null)
            {
                foreach (CachedGradient cached in _gradientShaders.Values)
                {
                    cached?.Dispose();
                }

                _gradientShaders.Clear();
            }

            ReleaseChainPath();
        }

        private static SKColor Color(int rgb, byte alpha) =>
            new SKColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha);

        private static double Luminance(int rgb) =>
            (0.2126 * ((rgb >> 16) & 0xFF) + 0.7152 * ((rgb >> 8) & 0xFF) + 0.0722 * (rgb & 0xFF)) / 255.0;

        /// <summary>
        /// White drawn on a light background would vanish, as would black on a dark one: AutoCAD's colour 7 turns black on
        /// white paper and white on black. Only white and black are turned; yellow on white paper and blue on black stay as
        /// they are, as AutoCAD shows them. On a dark background both are drawn in the colour Global settings gives visible
        /// lines, white by default.
        /// </summary>
        private static int Visible(int rgb, int background, int onDark = 0xFFFFFF)
        {
            if (Luminance(background) > 0.6 && Luminance(rgb) >= 0.98)
            {
                return 0x000000;
            }

            if (
                Luminance(background) < 0.4
                && (Luminance(rgb) <= 0.02 || (Luminance(rgb) >= 0.98 && onDark != 0xFFFFFF))
            )
            {
                return onDark;
            }

            return rgb;
        }

        private static bool IsAxisAligned(Affine2 m)
        {
            double eps = 1e-12 * Math.Max(1.0, m.Scale);
            return Math.Abs(m.B) <= eps && Math.Abs(m.C) <= eps;
        }

        private void DrawPaper(
            SKCanvas canvas,
            DisplayBox sheet,
            Affine2 m,
            CanvasOptions options,
            DisplayBox printable
        )
        {
            if (sheet.IsEmpty)
            {
                return;
            }

            if (IsAxisAligned(m))
            {
                SKRect rect = ScreenRect(sheet, m);

                if (options.ShowPaperShadow)
                {
                    using (var shadow = new SKPaint { Color = new SKColor(0, 0, 0, 90), IsAntialias = true })
                    {
                        canvas.DrawRect(rect.Left + 4f, rect.Top + 4f, rect.Width, rect.Height, shadow);
                    }
                }

                using (var paper = new SKPaint { Color = Color(options.Paper, 255) })
                {
                    canvas.DrawRect(rect, paper);
                }

                DrawPrintableArea(canvas, sheet, m, options, printable);
                return;
            }

            double[][] ring = { Frame(sheet) };
            var shifted = new Affine2(m.A, m.B, m.C, m.D, m.E + 4.0, m.F + 4.0);

            if (options.ShowPaperShadow)
            {
                using (var shadow = new SKPaint { Color = new SKColor(0, 0, 0, 90), IsAntialias = true })
                {
                    canvas.DrawPath(RingsPath(ring, shifted), shadow);
                }
            }

            using (var paper = new SKPaint { Color = Color(options.Paper, 255), IsAntialias = true })
            {
                canvas.DrawPath(RingsPath(ring, m), paper);
            }

            DrawPrintableArea(canvas, sheet, m, options, printable);
        }

        private static bool SameBox(DisplayBox a, DisplayBox b)
        {
            double tolerance = 1e-9 * Math.Max(1.0, Math.Max(a.MaxX - a.MinX, a.MaxY - a.MinY));
            return Math.Abs(a.MinX - b.MinX) <= tolerance
                && Math.Abs(a.MinY - b.MinY) <= tolerance
                && Math.Abs(a.MaxX - b.MaxX) <= tolerance
                && Math.Abs(a.MaxY - b.MaxY) <= tolerance;
        }

        // The printable area of a layout, a dashed line in the colour that shows on the paper; none where it is the whole sheet.
        private void DrawPrintableArea(
            SKCanvas canvas,
            DisplayBox sheet,
            Affine2 m,
            CanvasOptions options,
            DisplayBox printable
        )
        {
            if (printable.IsEmpty || SameBox(printable, sheet))
            {
                return;
            }

            double[][] ring = { Frame(printable) };

            using (var dashes = SKPathEffect.CreateDash(new[] { 4f, 3f }, 0f))
            using (
                var line = new SKPaint
                {
                    Color = Color(
                        CanvasOptions.AutomaticCrosshair(options.Paper) == 0x1A1A1A ? 0x7A7A7A : 0xB8C0CC,
                        255
                    ),
                    IsStroke = true,
                    StrokeWidth = 1f,
                    IsAntialias = true,
                    PathEffect = dashes,
                }
            )
            {
                canvas.DrawPath(RingsPath(ring, m), line);
            }
        }

        private static double OverlapArea(DisplayBox a, DisplayBox b)
        {
            double w = Math.Min(a.MaxX, b.MaxX) - Math.Max(a.MinX, b.MinX);

            if (!(w > 0.0))
            {
                return 0.0;
            }

            double h = Math.Min(a.MaxY, b.MaxY) - Math.Max(a.MinY, b.MinY);
            return h > 0.0 ? w * h : 0.0;
        }

        /// <summary>
        /// The items of a list the view shows, in the order of the list: through the space's pick index where the list is one
        /// the document indexes, else by looking at each. Items under half a pixel are gathered into runs of single pixels of
        /// one colour, each run drawn before the next item larger than that, so the order holds. Where <paramref name="only"/>
        /// is given, the items of other entities are left out.
        /// </summary>
        private void DrawList(
            SKCanvas canvas,
            CadDocument document,
            CadSpace model,
            DisplayList2 list,
            Affine2 m,
            DisplayBox visible,
            CanvasOptions options,
            HashSet<string> selected,
            string hover,
            HashSet<string> preview,
            HashSet<string> only,
            ISet<string> frozen,
            int background,
            SKRectI? clipRows = null
        )
        {
            double zoom = m.Scale;

            if (!(zoom > 0.0) || double.IsInfinity(zoom))
            {
                return;
            }

            IReadOnlyList<DisplayItem2> items = list.Items;

            // A band of a scene (or a viewport clipped to the canvas) looks only at what can reach its rows: the items
            // whose boxes meet the rows grown by a stroke's reach, and each text that may (its letters are not held by its box).
            bool filterRows = _banded || clipRows.HasValue;
            SKRectI rows = clipRows.HasValue ? clipRows.Value : (_banded ? canvas.DeviceClipBounds : default);
            PickIndex index = IndexOf(document, list, model);

            // The texts are sorted out only for a list a row-clipped draw has an index of: it draws any other through the reach filter alone.
            TextInks texts = filterRows && index != null ? TextsFor(list, options.FontName) : null;
            DisplayBox query = texts != null ? NarrowToRows(visible, rows, m, options, texts.MaxReach) : visible;
            DisplayBox allBounds = list.Bounds;

            // When the query covers more than a sixteenth of the list's bounds (the point where PickIndex.IndicesIn
            // allocates a bool[N] bitmap and sorts all indices), scan items directly with a cheap drawing-space reject
            // before ReachesRows so bands neither allocate bool[N]/List<int> nor walk tens of thousands of grid cells.
            bool fullScan =
                index == null
                || allBounds.IsEmpty
                || query.Contains(allBounds)
                || (
                    allBounds.Width > 0.0
                    && allBounds.Height > 0.0
                    && OverlapArea(query, allBounds) * 16.0 > allBounds.Width * allBounds.Height
                );
            IReadOnlyList<int> shown = fullScan ? null : index.IndicesIn(query);
            List<int> more =
                shown != null && texts != null ? FewTextsForRows(texts, items, visible, m, options, rows) : null;
            bool preRejectQuery = shown == null && filterRows && texts != null;

            // Of a list read in full, a band looks at the boxes kept as floats first (see MakeBoxes), and so touches only the
            // items that may reach it.
            float[] boxes = null;

            if (preRejectQuery)
            {
                BoxesOf.TryGetValue(list, out boxes);
            }

            double queryMinX = query.MinX;
            double queryMinY = query.MinY;
            double queryMaxX = query.MaxX;
            double queryMaxY = query.MaxY;

            // In id mode nothing is antialiased: a pixel holds the id of one item or none.
            bool smooth = options.IdOf == null;
            bool ownLocked =
                _lockedLayers == null
                && options.FadeLockedLayers
                && _plot == null
                && options.PlotPreview == null
                && options.IdOf == null;

            if (ownLocked)
            {
                InitLockedLayers(document, out _lockedLayers, out _lockedLayerFade);
            }

            try
            {
                using (
                    var stroke = new SKPaint
                    {
                        IsStroke = true,
                        IsAntialias = smooth,
                        StrokeCap = SKStrokeCap.Butt,
                        StrokeJoin = SKStrokeJoin.Miter,
                    }
                )
                using (var fill = new SKPaint { IsStroke = false, IsAntialias = smooth })
                using (var dots = new Dots(new ClipRun(canvas, m, smooth)))
                using (var dashes = new DashCache(stroke, _plot?.PerMillimetre ?? 0.0))
                {
                    WriteDotsDirectly(canvas, dots);
                    bool canAtlasGradient =
                        _plot == null
                        && options.PlotPreview == null
                        && _blankFilter == null
                        && !_fading
                        && options.IdOf == null
                        && options.Fade <= 0.0
                        && m.A > 0.0
                        && m.D < 0.0
                        && m.B == 0.0
                        && m.C == 0.0
                        && Math.Abs(m.A + m.D) <= 1E-6 * m.A;

                    int a = 0;
                    int b = 0;
                    int shownCount = shown?.Count ?? items.Count;
                    int moreCount = more?.Count ?? 0;

                    while (a < shownCount || b < moreCount)
                    {
                        int itemIndex;

                        if (shown == null)
                        {
                            itemIndex = a++;
                        }
                        else if (b == moreCount || (a < shownCount && shown[a] < more[b]))
                        {
                            itemIndex = shown[a++];
                        }
                        else
                        {
                            if (a < shownCount && shown[a] == more[b])
                            {
                                a++;
                            }

                            itemIndex = more[b++];
                        }

                        if (boxes != null)
                        {
                            int k = 4 * itemIndex;

                            if (
                                boxes[k + 2] < queryMinX
                                || boxes[k] > queryMaxX
                                || boxes[k + 3] < queryMinY
                                || boxes[k + 1] > queryMaxY
                            )
                            {
                                continue;
                            }
                        }

                        DisplayItem2 item = items[itemIndex];

                        if (
                            preRejectQuery
                            && !(item is DisplayText2)
                            && !(item is DisplayRay2)
                            && !item.Bounds.Intersects(query)
                        )
                        {
                            continue;
                        }

                        // What is shown of a clipped item is within its clip's box: one clipped right off the view is left out.
                        if ((shown == null || item.BlockClip != null) && !item.VisibleBounds.Intersects(visible))
                        {
                            continue;
                        }

                        if (only != null && (item.Handle == null || !only.Contains(item.Handle)))
                        {
                            continue;
                        }

                        if (item.IsHiddenBy(frozen))
                        {
                            continue;
                        }

                        // The frame of a clip boundary is plotted only where XCLIPFRAME is 1.
                        if ((_plot != null || options.PlotPreview != null) && item.IsNotPlotted)
                        {
                            continue;
                        }

                        bool isSelected = selected != null && item.Handle != null && selected.Contains(item.Handle);
                        bool isHover =
                            (hover != null && string.Equals(item.Handle, hover, StringComparison.OrdinalIgnoreCase))
                            || (preview != null && item.Handle != null && preview.Contains(item.Handle));

                        if (!isSelected && !isHover && IsDot(item, options, zoom))
                        {
                            if (!filterRows || DotReachesRows(item, m, rows))
                            {
                                FlushGradientAtlas(canvas);
                                AddDot(dots, canvas, item, m, options, false, false, background);
                            }

                            continue;
                        }

                        if (filterRows && !ReachesRows(item, m, options, rows))
                        {
                            continue;
                        }

                        if (
                            canAtlasGradient
                            && !isSelected
                            && EffectiveFade(options, item) <= 0.0
                            && item is DisplayGradient2 gradItem
                            && TryQueueGradientAtlas(canvas, dots, gradItem, m)
                        )
                        {
                            continue;
                        }

                        FlushGradientAtlas(canvas);
                        dots.Flush(canvas);
                        dots.Clip.Enter(item.BlockClip);
                        DrawWhole(
                            canvas,
                            document,
                            item,
                            m,
                            zoom,
                            options,
                            stroke,
                            fill,
                            isSelected,
                            isHover,
                            background,
                            dashes
                        );
                    }

                    FlushGradientAtlas(canvas);
                    dots.Flush(canvas);
                }
            }
            finally
            {
                if (ownLocked)
                {
                    _lockedLayers = null;
                    _lockedLayerFade = 0.0;
                }

                TrimChainPath();
            }
        }

        /// <summary>
        /// Has the dots of a list written into the pixels of the picture where the canvas is the frame's own (<see cref="_frameCanvas"/>),
        /// drawn with no turn or shift of its own and clipped to a rectangle: a band of rows, or the whole picture. The dots keep to
        /// that rectangle, so a point the canvas would clip is clipped. Any other canvas, a viewport's clip to a ring among them,
        /// leaves the dots to be drawn by the canvas.
        /// </summary>
        private void WriteDotsDirectly(SKCanvas canvas, Dots dots)
        {
            if (
                _framePixels == IntPtr.Zero
                || !ReferenceEquals(canvas, _frameCanvas)
                || !canvas.IsClipRect
                || !canvas.TotalMatrix.IsIdentity
            )
            {
                return;
            }

            SKRectI clip = canvas.DeviceClipBounds;
            clip = SKRectI.Intersect(clip, new SKRectI(0, 0, _frameSize.Width, _frameSize.Height));

            if (!clip.IsEmpty)
            {
                dots.Direct(_framePixels, _frameRowBytes, clip);
            }
        }

        /// <summary>
        /// Collects the names of locked layers and the positive fade fraction from <see cref="CadDocument.LayerLockFadeControl"/>
        /// for a screen render pass; leaves <paramref name="layers"/> null when fading is off or no layer is locked.
        /// </summary>
        private static void InitLockedLayers(CadDocument document, out HashSet<string> layers, out double fade)
        {
            layers = null;
            fade = 0.0;

            if (document == null || document.LayerLockFadeControl <= 0)
            {
                return;
            }

            foreach (DxfLayerTableRecord layer in document.Database.LayerTable)
            {
                if (layer.IsLocked)
                {
                    if (layers == null)
                    {
                        layers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    }

                    layers.Add(layer.Name);
                }
            }

            if (layers != null)
            {
                fade = Math.Min(90, document.LayerLockFadeControl) / 100.0;
            }
        }

        /// <summary>Effective screen fade fraction for an item, combining <see cref="CanvasOptions.Fade"/> with locked-layer fading.</summary>
        private double EffectiveFade(CanvasOptions options, DisplayItem2 item)
        {
            double fade = options.Fade;

            if (
                _lockedLayers != null
                && _lockedLayerFade > 0.0
                && item != null
                && item.Layer != null
                && _lockedLayers.Contains(item.Layer)
            )
            {
                fade = 1.0 - (1.0 - fade) * (1.0 - _lockedLayerFade);
            }

            if (options.XrefFade > 0.0 && item != null && item.IsXref)
            {
                fade = 1.0 - (1.0 - fade) * (1.0 - options.XrefFade);
            }

            return fade;
        }

        /// <summary>
        /// The pick index of the list of a space the document keeps, model space's for a viewport's; null for a list it no longer
        /// keeps. A band of a scene takes it from the indexes made before the bands started, and none for a space not among them,
        /// as asking the document makes one, which only the window's thread may.
        /// </summary>
        private PickIndex IndexOf(CadDocument document, DisplayList2 list, CadSpace space)
        {
            if (document == null || space == null)
            {
                return null;
            }

            PickIndex index;

            if (_bandIndexes != null)
            {
                if (!_bandIndexes.TryGetValue(space, out index))
                {
                    return null;
                }
            }
            else
            {
                index = document.GetPickIndex(space);
            }

            return ReferenceEquals(index.List, list) ? index : null;
        }

        /// <summary>Whether an item is under half a pixel each way; a point, drawn as a dot of 3 pixels, and a viewport never are.</summary>
        private static bool IsTiny(DisplayItem2 item, double zoom)
        {
            if (item is DisplayViewport2 || (item is DisplayPolyline2 chain && chain.Count == 1))
            {
                return false;
            }

            DisplayBox b = item.Bounds;
            return Math.Max(b.Width, b.Height) * zoom < TinyPixels;
        }

        /// <summary>
        /// Whether an item is drawn as a dot, not as itself: one under half a pixel each way on the screen, where letters are not
        /// asked for whatever the size. A plot draws everything as it is.
        /// </summary>
        private bool IsDot(DisplayItem2 item, CanvasOptions options, double zoom) =>
            _plot == null
            && !(
                item is DisplayText2 text
                && text.Height * zoom
                    >= options.EffectiveSmallTextPixels(options.SmallTextAsBars ? BarTextPixels : LeastTextPixels)
            )
            && IsTiny(item, zoom);

        /// <summary>
        /// Adds the dot of an item <see cref="IsDot"/> says is one: a pixel of its colour at the middle of its box. A wipeout that
        /// small shows nothing, and nor does a text of spaces alone or, where small texts are not bars, any text. Where the block
        /// is clipped (XCLIP) the item is shown inside the clip alone, so its dot is too.
        /// </summary>
        private void AddDot(
            Dots dots,
            SKCanvas canvas,
            DisplayItem2 item,
            Affine2 m,
            CanvasOptions options,
            bool isSelected,
            bool isHover,
            int background
        )
        {
            if (
                (item is DisplayText2 words && (!options.SmallTextAsBars || string.IsNullOrWhiteSpace(words.Text)))
                || (item is DisplayFill2 area && area.IsMask)
            )
            {
                return;
            }

            DisplayBox b = item.Bounds;
            double cx = (b.MinX + b.MaxX) / 2.0;
            double cy = (b.MinY + b.MaxY) / 2.0;

            if (item.BlockClip == null || item.BlockClip.Contains(cx, cy))
            {
                dots.Add(
                    canvas,
                    (float)m.X(cx, cy),
                    (float)m.Y(cx, cy),
                    ColorOf(item, options, isSelected, isHover, background)
                );
            }
        }

        /// <summary>
        /// The colour an item is drawn in: its own, turned to show on the background; the
        /// selection colour when selected; its own taken halfway to the selection colour when under the cursor.
        /// </summary>
        private SKColor ColorOf(DisplayItem2 item, CanvasOptions options, bool isSelected, bool isHover, int background)
        {
            if (_blankFilter != null)
            {
                return Color(background, 255);
            }

            if (options.IdOf != null && _plot == null)
            {
                int id = options.IdOf(item);
                return Color(id & 0xFFFFFF, id < 0 ? (byte)0 : (byte)255);
            }

            // What an underlay draws is faded, greyed or turned for the background where it is painted.
            DisplayUnderlayLook underlay = item.Style?.Underlay;

            CadPlotStyleResolver table = _plot?.Resolver ?? options.PlotPreview;

            if (table != null)
            {
                int pen = table.PenFor(item).Rgb;
                byte alpha = _plot != null ? _plot.AlphaFor(item) : (byte)255;
                return Color(underlay == null ? pen : underlay.Apply(pen, 0xFFFFFF), alpha);
            }

            int rgb =
                isSelected ? options.SelectionColor
                : underlay != null ? underlay.Apply(item.Style.Rgb, background)
                : Visible(item.Style.Rgb, background, options.VisibleLineColor);

            double fade = EffectiveFade(options, item);

            if (fade > 0.0 && !isSelected && !isHover)
            {
                int f = (int)Math.Round(fade * 256.0);
                rgb =
                    (((((rgb >> 16) & 0xFF) * (256 - f) + ((background >> 16) & 0xFF) * f) >> 8) << 16)
                    | (((((rgb >> 8) & 0xFF) * (256 - f) + ((background >> 8) & 0xFF) * f) >> 8) << 8)
                    | (((rgb & 0xFF) * (256 - f) + (background & 0xFF) * f) >> 8);
            }

            if (isHover && !isSelected)
            {
                int s = options.SelectionColor;
                rgb =
                    ((((rgb >> 16) & 0xFF) + ((s >> 16) & 0xFF)) / 2 << 16)
                    | ((((rgb >> 8) & 0xFF) + ((s >> 8) & 0xFF)) / 2 << 8)
                    | (((rgb & 0xFF) + (s & 0xFF)) / 2);
            }

            return Color(rgb, 255);
        }

        /// <summary>
        /// Draws an item. Of a block reference clipped (XCLIP) it draws what lies inside the boundary alone: the canvas is clipped
        /// to the ring of the item's <see cref="DisplayItem2.BlockClip"/>, and to the ring of each block it stands in, for the drawing.
        /// </summary>
        private void DrawItem(
            SKCanvas canvas,
            CadDocument document,
            DisplayItem2 item,
            Affine2 m,
            double zoom,
            CanvasOptions options,
            SKPaint stroke,
            SKPaint fill,
            bool isSelected,
            bool isHover,
            int background,
            DashCache dashCache
        )
        {
            if (item.BlockClip == null)
            {
                DrawWhole(
                    canvas,
                    document,
                    item,
                    m,
                    zoom,
                    options,
                    stroke,
                    fill,
                    isSelected,
                    isHover,
                    background,
                    dashCache
                );
                return;
            }

            var clip = new ClipRun(canvas, m, options.IdOf == null);

            try
            {
                clip.Enter(item.BlockClip);
                DrawWhole(
                    canvas,
                    document,
                    item,
                    m,
                    zoom,
                    options,
                    stroke,
                    fill,
                    isSelected,
                    isHover,
                    background,
                    dashCache
                );
            }
            finally
            {
                clip.Leave();
            }
        }

        private void DrawWhole(
            SKCanvas canvas,
            CadDocument document,
            DisplayItem2 item,
            Affine2 m,
            double zoom,
            CanvasOptions options,
            SKPaint stroke,
            SKPaint fill,
            bool isSelected,
            bool isHover,
            int background,
            DashCache dashCache
        )
        {
            // The words of a linetype are set where its pattern was laid out: a viewport that draws the pattern from the start has none.
            if (item is DisplayText2 { IsLinetypeText: true } && !DashesLaidOut)
            {
                return;
            }

            // A selected or hovered entity is only coloured and thickened: its own dashes stay, as AutoCAD keeps a linetype
            // when it highlights.
            SKColor color = ColorOf(item, options, isSelected, isHover, background);
            CadPlotPen pen = _plot?.Resolver.PenFor(item);
            float width =
                _plot != null
                    ? (float)(
                        (pen.HasLineWeight ? pen.LineWeight : Math.Max(item.Style.LineWeight, 0.0))
                        * _plot.LineweightScale
                    )
                : options.ShowLineWeights ? (float)LineweightPixels(item.Style.LineWeight, options.LineweightScale)
                : 1f;

            if (_plot == null)
            {
                width = Math.Max(width, options.MinimumLineWidth);
            }

            SKPathEffect ownedEffect = null;
            bool entityDashes = false;
            bool dotEnds = false;
            double extendStart = 0.0;
            double extendEnd = 0.0;
            stroke.Color = color;
            stroke.StrokeWidth =
                _blankFilter != null ? Math.Max(width + 1f, options.SelectedLineWidth)
                : isSelected ? Math.Max(width, options.SelectedLineWidth)
                : isHover && _plot == null && options.PlotPreview == null && options.IdOf == null
                    ? Math.Max(width + 1f, options.SelectedLineWidth)
                : width;

            if (pen != null && pen.HasLinetype)
            {
                // What the plot style of the item sets: its own linetype, in millimetres of the sheet, kept outside the
                // per-render dash cache and disposed after this item.
                ownedEffect =
                    pen.Dashes == null ? null : DashEffect(pen.Dashes, _plot.PerMillimetre, 0.0, _plot.PerMillimetre);
                dashCache.Bind(ownedEffect);
            }
            else
            {
                DisplayStyle style = item.Style;
                // Inside a viewport that scales the pattern as it draws (its factor is not 1) the pattern of an item is laid out
                // again at the length it has there, as AutoCAD lays out the pattern of the viewport; an item with no stretch to
                // lay it along starts it at its start.
                ViewportDashLayout laid = ViewportDashes.Of(item, style, _dashZoomFactor);
                double[] dashes = laid.Dashes;
                double phase = laid.Phase;
                double dashZoom = zoom * laid.Scale;
                extendStart = laid.ExtendStart;
                extendEnd = laid.ExtendEnd;

                if (_plot != null && pen != null && PenHidesDashes(dashes, dashZoom, stroke.StrokeWidth, pen.LineEnd))
                {
                    dashCache.Clear();
                }
                else if (dashes != null && dashes.Length > 0)
                {
                    // A pattern that starts with a dot is drawn from a way along the item, the pattern as much further on.
                    dotEnds = DashEnds.HasDotEnds(dashes, extendStart, extendEnd);

                    if (dotEnds)
                    {
                        phase += Math.Abs(extendStart) / laid.Scale;
                    }

                    dashCache.Apply(laid.Shared ? style : null, dashes, dashZoom, phase, out ownedEffect);
                    entityDashes = !dotEnds && (extendStart > 0.0 || extendEnd > 0.0);
                    dotEnds &= dashCache.Bound != null;
                }
                else
                {
                    dashCache.Clear();
                }
            }

            if (pen != null)
            {
                // The shape of the line's ends and corners set by the plot style; AutoCAD 2021 plots Object end and
                // join styles round/round while explicit style overrides (butt/square/miter/bevel) still win.
                stroke.StrokeCap =
                    pen.LineEnd == CadPlotLineEnd.Butt ? SKStrokeCap.Butt
                    : pen.LineEnd == CadPlotLineEnd.Square ? SKStrokeCap.Square
                    : SKStrokeCap.Round;
                stroke.StrokeJoin =
                    pen.LineJoin == CadPlotLineJoin.Bevel ? SKStrokeJoin.Bevel
                    : pen.LineJoin == CadPlotLineJoin.Miter || pen.LineJoin == CadPlotLineJoin.Diamond
                        ? SKStrokeJoin.Miter
                    : SKStrokeJoin.Round;
            }

            try
            {
                switch (item)
                {
                    case DisplayPolyline2 chain when dotEnds:
                        DrawBetweenDots(canvas, chain, m, zoom, stroke, dashCache, extendStart, extendEnd);
                        break;
                    case DisplayArc2 arc when dotEnds:
                        DrawBetweenDots(canvas, arc, m, zoom, stroke, dashCache, extendStart, extendEnd);
                        break;
                    case DisplayPolyline2 chain:
                        DrawChain(canvas, chain, m, stroke, fill, color, _plot != null);

                        if (entityDashes)
                        {
                            DrawDashEnds(canvas, chain, m, zoom, stroke, dashCache, extendStart, extendEnd);
                        }

                        break;
                    case DisplaySegments2 segments:
                        DrawSegments(
                            canvas,
                            segments,
                            m,
                            zoom,
                            stroke,
                            fill,
                            color,
                            _plot != null,
                            _blankFilter != null,
                            _banded
                        );
                        break;
                    case DisplayRay2 ray:
                        DrawRay(canvas, ray, m, stroke);
                        break;
                    case DisplayArc2 arc:
                        DrawArc(canvas, arc, m, zoom, stroke, _plot != null ? PlotArcTolerance : 0.3);

                        if (entityDashes)
                        {
                            DrawDashEnds(canvas, arc, m, zoom, stroke, dashCache, extendStart, extendEnd);
                        }

                        break;
                    case DisplayGradient2 gradient:
                        // Hover draws the gradient as normal draw does; selection draws the solid selection fill.
                        DrawGradient(canvas, gradient, m, fill, options, background, isSelected, color);
                        break;
                    case DisplayFill2 area:
                        DrawFill(
                            canvas,
                            area,
                            m,
                            fill,
                            options,
                            background,
                            item.Style.Rgb,
                            isSelected || isHover,
                            color
                        );
                        break;
                    case DisplayText2 text when text.IsQuick:
                        // QTEXTMODE 1: the box of the text in the colour of its line, not its letters.
                        dashCache.Clear();
                        DrawQuickText(canvas, text, m, stroke);
                        break;
                    case DisplayText2 text when text.Parts != null:
                        if (options.IdOf == null)
                        {
                            DrawFieldGround(canvas, text, m);
                        }

                        // An MTEXT of several looks: its runs and their lines, each in its own colour, all in the selection's when selected.
                        foreach (DisplayItem2 part in text.Parts)
                        {
                            DrawItem(
                                canvas,
                                document,
                                part,
                                m,
                                zoom,
                                options,
                                stroke,
                                fill,
                                isSelected,
                                isHover,
                                background,
                                dashCache
                            );
                        }

                        break;
                    case DisplayText2 text:
                        DrawText(canvas, text, m, zoom, stroke, fill, color, options, background, dashCache);
                        break;
                    case DisplayViewport2 viewport:
                        DrawViewport(canvas, document, viewport, m, options, stroke, background, isSelected, isHover);
                        break;
                    case DisplayImage2 _ when options.IdOf != null:
                        // A picture has no id to hold: its pixels are its own colours.
                        break;
                    case DisplayImage2 picture:
                        DrawPicture(canvas, picture, m, stroke, background, isSelected || isHover);
                        break;
                }
            }
            finally
            {
                if (ownedEffect != null)
                {
                    dashCache.Clear();
                    ownedEffect.Dispose();
                }
            }
        }

        private double _dashZoomFactor = 1.0;

        // How many viewports deep the item being drawn is.
        private int _viewportDepth;

        /// <summary>Whether the patterns of the items are drawn as they were laid out: outside a viewport, and inside one that does not scale them (a factor of 1).</summary>
        private bool DashesLaidOut => _viewportDepth == 0 || ViewportDashes.IsLaidOut(_dashZoomFactor);

        /// <summary>
        /// Draws the stretches at the start and at the end of a dashed line or arc that its pattern is laid out to leave drawn on
        /// (<see cref="DisplayStyle.DashExtendStart"/>, or what the viewport's layout makes of it), as plain lines on the dashes
        /// already drawn.
        /// </summary>
        private void DrawDashEnds(
            SKCanvas canvas,
            DisplayItem2 item,
            Affine2 m,
            double zoom,
            SKPaint stroke,
            DashCache dashCache,
            double extendStart,
            double extendEnd
        )
        {
            // A line, which is nearly every item that has ends drawn on, is two plain lines and no arrays.
            if (item is DisplayPolyline2 { Count: 2, Closed: false } line)
            {
                double x0 = line.VertexX(0);
                double y0 = line.VertexY(0);
                double dx = line.VertexX(1) - x0;
                double dy = line.VertexY(1) - y0;
                double length = Math.Sqrt(dx * dx + dy * dy);

                if (!(length > 0.0))
                {
                    return;
                }

                double head = Math.Min(extendStart, length) / length;
                double tail = 1.0 - Math.Min(extendEnd, length) / length;

                SKPathEffect lineDashes = dashCache.Bound;
                dashCache.Clear();

                try
                {
                    if (head > 0.0)
                    {
                        canvas.DrawLine(
                            (float)m.X(x0, y0),
                            (float)m.Y(x0, y0),
                            (float)m.X(x0 + dx * head, y0 + dy * head),
                            (float)m.Y(x0 + dx * head, y0 + dy * head),
                            stroke
                        );
                    }

                    if (tail < 1.0)
                    {
                        canvas.DrawLine(
                            (float)m.X(x0 + dx * tail, y0 + dy * tail),
                            (float)m.Y(x0 + dx * tail, y0 + dy * tail),
                            (float)m.X(x0 + dx, y0 + dy),
                            (float)m.Y(x0 + dx, y0 + dy),
                            stroke
                        );
                    }
                }
                finally
                {
                    dashCache.Bind(lineDashes);
                }

                return;
            }

            double[] xy = item is DisplayArc2 arc
                ? arc.Flatten((_plot != null ? PlotArcTolerance : 0.3) / zoom)
                : ToArray(((DisplayPolyline2)item).Xy);

            if (xy.Length < 4)
            {
                return;
            }

            SKPathEffect dashes = dashCache.Bound;
            dashCache.Clear();

            try
            {
                foreach (double[] end in new[] { DashEnds.Head(xy, extendStart), DashEnds.Tail(xy, extendEnd) })
                {
                    if (end != null)
                    {
                        canvas.DrawPath(ChainPath(end, end.Length / 2, m, false), stroke);
                    }
                }
            }
            finally
            {
                dashCache.Bind(dashes);
            }
        }

        /// <summary>
        /// Draws a line or arc of a pattern that starts with a dot (<see cref="DashEnds.HasDotEnds"/>): the dashes between what
        /// its ends take, and the dot at each end that has one, as long as a dot of the pattern is drawn.
        /// </summary>
        private void DrawBetweenDots(
            SKCanvas canvas,
            DisplayItem2 item,
            Affine2 m,
            double zoom,
            SKPaint stroke,
            DashCache dashCache,
            double extendStart,
            double extendEnd
        )
        {
            double length = DashPlacement.LengthOf(item);
            double from = Math.Abs(extendStart);
            double to = length - Math.Abs(extendEnd);

            if (to > from)
            {
                if (item is DisplayPolyline2 { Count: 2, Closed: false } line)
                {
                    double x0 = line.VertexX(0);
                    double y0 = line.VertexY(0);
                    double dx = (line.VertexX(1) - x0) / length;
                    double dy = (line.VertexY(1) - y0) / length;
                    canvas.DrawLine(
                        (float)m.X(x0 + dx * from, y0 + dy * from),
                        (float)m.Y(x0 + dx * from, y0 + dy * from),
                        (float)m.X(x0 + dx * to, y0 + dy * to),
                        (float)m.Y(x0 + dx * to, y0 + dy * to),
                        stroke
                    );
                }
                else
                {
                    double[] part = DashEnds.Between(FlatOf(item, zoom), from, to);

                    if (part != null)
                    {
                        canvas.DrawPath(ChainPath(part, part.Length / 2, m, false), stroke);
                    }
                }
            }

            double dot = (_plot != null ? PlotLeastDashMillimetres * _plot.PerMillimetre : 0.5) / zoom;
            DrawDashEnds(
                canvas,
                item,
                m,
                zoom,
                stroke,
                dashCache,
                extendStart > 0.0 ? dot : 0.0,
                extendEnd > 0.0 ? dot : 0.0
            );
        }

        // The vertices of a line or an arc as X and Y in turn, a closed chain's back to its first.
        private double[] FlatOf(DisplayItem2 item, double zoom)
        {
            if (item is DisplayArc2 arc)
            {
                return arc.Flatten((_plot != null ? PlotArcTolerance : 0.3) / zoom);
            }

            var chain = (DisplayPolyline2)item;
            double[] xy = ToArray(chain.Xy);

            if (chain.Closed && xy.Length >= 4)
            {
                Array.Resize(ref xy, xy.Length + 2);
                xy[xy.Length - 2] = xy[0];
                xy[xy.Length - 1] = xy[1];
            }

            return xy;
        }

        private static double[] ToArray(IReadOnlyList<double> list)
        {
            var array = new double[list.Count];

            for (int i = 0; i < array.Length; i++)
            {
                array[i] = list[i];
            }

            return array;
        }

        /// <summary>
        /// Gets or sets whether the pictures of images are decoded off the calling thread, the frame alone drawn until one is
        /// ready (<see cref="CadImageCache.Decoded"/>), as the canvas draws them; false, the default, decodes each at once, as a
        /// plot, a test or a screenshot needs.
        /// </summary>
        internal bool LazyImages { get; set; }

        private static double[] PictureFrame(DisplayImage2 picture) =>
            new[]
            {
                picture.X,
                picture.Y,
                picture.X + picture.Ux,
                picture.Y + picture.Uy,
                picture.X + picture.Ux + picture.Vx,
                picture.Y + picture.Uy + picture.Vy,
                picture.X + picture.Vx,
                picture.Y + picture.Vy,
            };

        private static IReadOnlyList<double[]> PictureOutline(DisplayImage2 picture) =>
            picture.Clip != null && !picture.IsClipInverted ? picture.Clip : new[] { PictureFrame(picture) };

        /// <summary>
        /// The pixels the longer side of a picture is drawn across, on the canvas or, in a plot, in the output: a frame 60 by 40
        /// millimetres shown at 4 pixels a millimetre is 240 across. A metafile is played at about that size.
        /// </summary>
        private int PictureTarget(DisplayImage2 picture, Affine2 m)
        {
            double x0 = m.X(picture.X, picture.Y);
            double y0 = m.Y(picture.X, picture.Y);
            double u = Math.Sqrt(
                Math.Pow(m.X(picture.X + picture.Ux, picture.Y + picture.Uy) - x0, 2.0)
                    + Math.Pow(m.Y(picture.X + picture.Ux, picture.Y + picture.Uy) - y0, 2.0)
            );
            double v = Math.Sqrt(
                Math.Pow(m.X(picture.X + picture.Vx, picture.Y + picture.Vy) - x0, 2.0)
                    + Math.Pow(m.Y(picture.X + picture.Vx, picture.Y + picture.Vy) - y0, 2.0)
            );
            double across = Math.Max(u, v) * (_plot != null ? _plotPixelsPerUnit : 1.0);
            return double.IsNaN(across) || across < 1.0 ? 1 : (int)Math.Min(across, int.MaxValue / 2);
        }

        /// <summary>
        /// The picture of an image laid on its parallelogram, clipped by its boundary (outside it where inverted), over the
        /// background where its transparency is off, its brightness, contrast and fade applied; highlighted, its outline drawn over it.
        /// </summary>
        private void DrawPicture(
            SKCanvas canvas,
            DisplayImage2 picture,
            Affine2 m,
            SKPaint stroke,
            int background,
            bool highlighted
        )
        {
            double[] frame = PictureFrame(picture);
            bool blanking = _blankFilter != null;
            bool drewImage = false;

            if (picture.FilePath != null || picture.Picture != null)
            {
                bool wait = _plot != null || !LazyImages;
                SKImage image =
                    picture.Picture != null
                        ? CadImageCache.Get(
                            picture.PictureKey,
                            picture.Picture,
                            wait,
                            _scene,
                            PictureTarget(picture, m),
                            _plot != null
                        )
                        : CadImageCache.Get(picture.FilePath, picture.FileStamp, wait, _scene);

                if (image != null && image.Width > 0 && image.Height > 0)
                {
                    drewImage = true;
                    double x0 = m.X(picture.X, picture.Y);
                    double y0 = m.Y(picture.X, picture.Y);
                    double ux = m.X(picture.X + picture.Ux, picture.Y + picture.Uy) - x0;
                    double uy = m.Y(picture.X + picture.Ux, picture.Y + picture.Uy) - y0;
                    double vx = m.X(picture.X + picture.Vx, picture.Y + picture.Vy) - x0;
                    double vy = m.Y(picture.X + picture.Vx, picture.Y + picture.Vy) - y0;
                    double w = image.Width;
                    double h = image.Height;
                    var matrix = new SKMatrix(
                        (float)(ux / w),
                        (float)(-vx / h),
                        (float)(x0 + vx),
                        (float)(uy / w),
                        (float)(-vy / h),
                        (float)(y0 + vy),
                        0f,
                        0f,
                        1f
                    );
                    canvas.Save();

                    try
                    {
                        canvas.ClipPath(RingsPath(new[] { frame }, m), SKClipOperation.Intersect, true);

                        if (picture.Clip != null)
                        {
                            canvas.ClipPath(
                                RingsPath(picture.Clip, m),
                                picture.IsClipInverted ? SKClipOperation.Difference : SKClipOperation.Intersect,
                                true
                            );
                        }

                        canvas.Concat(in matrix);

                        using (var paint = new SKPaint { IsAntialias = true })
                        {
                            // A plot with transparency on draws the picture as opaque as its layer or its own transparency says.
                            byte alpha = _plot != null ? _plot.AlphaFor(picture) : (byte)255;

                            // The background it blanks under it is left where the picture lets what is under it show.
                            if (!picture.IsTransparent && alpha == 255)
                            {
                                paint.Color = Color(background, 255);
                                canvas.DrawRect(SKRect.Create((float)w, (float)h), paint);
                            }

                            paint.Color = SKColors.Black.WithAlpha(alpha);

                            if (!blanking || picture.IsTransparent)
                            {
                                SKSamplingOptions sampling = picture.IsDraft
                                    ? new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None)
                                    : new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);

                                if (blanking)
                                {
                                    // Transparent image: SrcIn in the background colour blanks only opaque pixels,
                                    // leaving non-faded geometry under clear pixels untouched.
                                    if (picture.IsBitonal)
                                    {
                                        using (SKColorFilter bitonal = Bitonal(stroke.Color))
                                        using (
                                            SKColorFilter composed = SKColorFilter.CreateCompose(_blankFilter, bitonal)
                                        )
                                        {
                                            paint.ColorFilter = composed;
                                            canvas.DrawImage(
                                                image,
                                                SKRect.Create((float)w, (float)h),
                                                SKRect.Create((float)w, (float)h),
                                                sampling,
                                                paint
                                            );
                                            paint.ColorFilter = null;
                                        }
                                    }
                                    else
                                    {
                                        paint.ColorFilter = _blankFilter;
                                        canvas.DrawImage(
                                            image,
                                            SKRect.Create((float)w, (float)h),
                                            SKRect.Create((float)w, (float)h),
                                            sampling,
                                            paint
                                        );
                                        paint.ColorFilter = null;
                                    }
                                }
                                else
                                {
                                    using (
                                        SKColorFilter filter =
                                            _plot != null && picture.IsMonochrome ? Monochrome()
                                            : picture.IsBitonal ? Bitonal(stroke.Color)
                                            : Adjustments(picture, background)
                                    )
                                    {
                                        paint.ColorFilter = filter;
                                        canvas.DrawImage(
                                            image,
                                            SKRect.Create((float)w, (float)h),
                                            SKRect.Create((float)w, (float)h),
                                            sampling,
                                            paint
                                        );
                                        paint.ColorFilter = null;
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        canvas.Restore();
                    }
                }
            }

            if (highlighted && (!blanking || (!picture.IsTransparent && drewImage)))
            {
                canvas.DrawPath(RingsPath(PictureOutline(picture), m), stroke);
            }
        }

        /// <summary>
        /// A colour matrix that turns every pixel black or white by its luminance, brighter than half white, as a plot of an
        /// OLE picture of the quality Monochrome is drawn.
        /// </summary>
        private static SKColorFilter Monochrome()
        {
            // Out = 255 (luminance - a half) + a half of each channel, which clamps to 0 or 1.
            const float steep = 255f;
            const float lr = 0.2126f * steep;
            const float lg = 0.7152f * steep;
            const float lb = 0.0722f * steep;
            const float shift = 0.5f - 0.5f * steep;
            return SKColorFilter.CreateColorMatrix(
                new[] { lr, lg, lb, 0f, shift, lr, lg, lb, 0f, shift, lr, lg, lb, 0f, shift, 0f, 0f, 0f, 1f, 0f }
            );
        }

        /// <summary>
        /// A colour matrix that draws a bitonal picture as AutoCAD does: every pixel the colour of the image object, as opaque
        /// as the pixel is dark, so that the black lines of a scan are drawn in that colour and the white of the page lets
        /// the background (or, with transparency on, what is under the image) show; as opaque as the colour is, that of a plot with
        /// transparency on of an image on a half transparent layer.
        /// </summary>
        private static SKColorFilter Bitonal(SKColor colour) =>
            SKColorFilter.CreateColorMatrix(
                new[]
                {
                    0f,
                    0f,
                    0f,
                    0f,
                    colour.Red / 255f,
                    0f,
                    0f,
                    0f,
                    0f,
                    colour.Green / 255f,
                    0f,
                    0f,
                    0f,
                    0f,
                    colour.Blue / 255f,
                    -0.2126f * (colour.Alpha / 255f),
                    -0.7152f * (colour.Alpha / 255f),
                    -0.0722f * (colour.Alpha / 255f),
                    0f,
                    colour.Alpha / 255f,
                }
            );

        /// <summary>
        /// The brightness, contrast and fade of an image as one colour matrix: contrast scales each channel about its middle by
        /// a fiftieth of the contrast, brightness moves it by a hundredth of what it is over 50, fade takes it that far towards
        /// the background; null for an image at 50, 50 and 0, drawn as it is.
        /// </summary>
        private static SKColorFilter Adjustments(DisplayImage2 picture, int background)
        {
            if (picture.Brightness == 50 && picture.Contrast == 50 && picture.Fade == 0)
            {
                return null;
            }

            float k = picture.Contrast / 50f;
            float shift = 0.5f - 0.5f * k + (picture.Brightness - 50) / 100f;
            float fade = Math.Max(0, Math.Min(100, picture.Fade)) / 100f;
            float keep = 1f - fade;
            float r = ((background >> 16) & 0xFF) / 255f;
            float g = ((background >> 8) & 0xFF) / 255f;
            float b = (background & 0xFF) / 255f;
            return SKColorFilter.CreateColorMatrix(
                new[]
                {
                    keep * k,
                    0f,
                    0f,
                    0f,
                    keep * shift + fade * r,
                    0f,
                    keep * k,
                    0f,
                    0f,
                    keep * shift + fade * g,
                    0f,
                    0f,
                    keep * k,
                    0f,
                    keep * shift + fade * b,
                    0f,
                    0f,
                    0f,
                    1f,
                    0f,
                }
            );
        }

        /// <summary>The smallest dash or gap a plot keeps, in millimetres of the sheet: a dot of a plotter at 600 dots an inch.</summary>
        private const double PlotLeastDashMillimetres = 25.4 / 600.0;

        /// <summary>
        /// Whether a pen of this width cannot show the gaps of a pattern in a plot, so that the line is drawn solid: its widest gap
        /// (every length of an odd pattern, which is taken twice, is a gap in turn) is narrower than the pen and the pen's ends are
        /// round or square, which reach half a width into the gap from each side. A pen of 1 mm over dashes and gaps of 0.4 mm shows
        /// none; dots 0.5 mm apart under a pen of 0.35 mm, or dashes of 0.1 with gaps of 1.0 under a pen of 0.6, keep theirs, and so
        /// does any pen with butt ends.
        /// </summary>
        /// <param name="dashes">The pattern in drawing units, as on and off lengths in turn.</param>
        /// <param name="zoom">The units of the canvas to one drawing unit.</param>
        /// <param name="width">The pen's width in units of the canvas.</param>
        /// <param name="end">How the pen's ends are cut.</param>
        internal static bool PenHidesDashes(double[] dashes, double zoom, double width, CadPlotLineEnd end)
        {
            if (dashes == null || dashes.Length == 0 || !(width > 0.0) || end == CadPlotLineEnd.Butt)
            {
                return false;
            }

            double widest = 0.0;

            for (int i = 0; i < dashes.Length; i++)
            {
                if (dashes.Length % 2 != 0 || i % 2 == 1)
                {
                    widest = Math.Max(widest, Math.Abs(dashes[i]) * zoom);
                }
            }

            return widest < width;
        }

        private static SKPathEffect DashEffect(double[] dashes, double zoom, double phase, double perMillimetre = 0.0)
        {
            float[] intervals = DashIntervals(dashes, zoom, out double total, perMillimetre);

            if (intervals == null)
            {
                return null;
            }

            // A plot keeps each pattern as long as it is, and so does a pattern that starts with a dot, whose last dot is placed by it.
            if (perMillimetre > 0.0 || !(dashes[0] > 0.0))
            {
                float least = perMillimetre > 0.0 ? (float)(PlotLeastDashMillimetres * perMillimetre) : 1f;
                total = KeepPeriod(intervals, dashes, zoom, least);
            }

            double offset = CadRender.IsFinite(phase) ? phase * zoom % total : 0.0;
            float shift = CadRender.IsFinite(offset) ? (float)offset : 0f;
            return SKPathEffect.CreateDash(intervals, shift);
        }

        // Takes what a dash or a dot was made longer by to be seen off the gap after it, where the gap can spare it, so that the
        // dots of DOT stay 6.35 apart on a plot and not 6.39. The sum of the lengths after.
        private static double KeepPeriod(float[] intervals, double[] dashes, double zoom, float leastGap)
        {
            double total = 0.0;

            for (int i = 0; i + 1 < intervals.Length; i += 2)
            {
                float raised = intervals[i] - (float)(dashes[i % dashes.Length] * zoom);

                if (raised > 0f && intervals[i + 1] > leastGap)
                {
                    intervals[i + 1] = Math.Max(intervals[i + 1] - raised, leastGap);
                }

                total += (double)intervals[i] + intervals[i + 1];
            }

            return total;
        }

        /// <summary>
        /// The on and off lengths, in pixels, a dash pattern is drawn with at a zoom: each length of the pattern times the zoom,
        /// an on length at least half a pixel and an off length at least one, an odd pattern taken twice; null for a line drawn
        /// solid, where the zoom or a length is not a finite number or the whole pattern is under 3 pixels. In a plot
        /// (<paramref name="perMillimetre"/> above nought) the lengths are those on the sheet: a dash or gap is kept down to a
        /// 600th of an inch (0.042 mm, 0.12 point on a PDF) and the pattern is solid only where its lengths, added before any is
        /// raised, come to under twice that, so that dashes of 0.4 mm with gaps of 0.4 mm are dashes and not one stroke.
        /// </summary>
        /// <param name="dashes">The pattern in drawing units, as on and off lengths in turn.</param>
        /// <param name="zoom">The pixels to one drawing unit.</param>
        /// <param name="total">The sum of the lengths in pixels; nought for a solid line.</param>
        /// <param name="perMillimetre">The units of the canvas a millimetre of the sheet is, for a plot; nought for the screen.</param>
        internal static float[] DashIntervals(
            double[] dashes,
            double zoom,
            out double total,
            double perMillimetre = 0.0
        )
        {
            total = 0.0;

            if (!CadRender.IsFinite(zoom) || !(zoom > 0.0))
            {
                return null;
            }

            bool plot = CadRender.IsFinite(perMillimetre) && perMillimetre > 0.0;
            double leastDash = plot ? PlotLeastDashMillimetres * perMillimetre : 0.5;
            double leastGap = plot ? PlotLeastDashMillimetres * perMillimetre : 1.0;
            var intervals = new float[dashes.Length % 2 == 0 ? dashes.Length : dashes.Length * 2];
            double plotted = 0.0;

            for (int i = 0; i < intervals.Length; i++)
            {
                double length = dashes[i % dashes.Length] * zoom;

                if (!CadRender.IsFinite(length))
                {
                    total = 0.0;
                    return null;
                }

                float interval = (float)Math.Max(length, i % 2 == 0 ? leastDash : leastGap);

                if (float.IsNaN(interval) || float.IsInfinity(interval))
                {
                    total = 0.0;
                    return null;
                }

                intervals[i] = interval;
                total += interval;
                plotted += length;
            }

            if (!CadRender.IsFinite(total) || (plot ? plotted < 2.0 * leastDash : total < 3.0))
            {
                total = 0.0;
                return null;
            }

            return intervals;
        }

        /// <summary>The width, in pixels, of a line of a line weight in millimetres as the canvas draws it with line weights shown: 96 pixels to the inch times <paramref name="scale"/>, a pixel at the least.</summary>
        /// <param name="lineWeight">The line weight in millimetres.</param>
        /// <param name="scale">The scale of the line weights shown (<see cref="CanvasOptions.LineweightScale"/>).</param>
        internal static double LineweightPixels(double lineWeight, double scale) =>
            Math.Max(1.0, lineWeight * 96.0 / 25.4 * scale);

        /// <summary>The width, in pixels, of a line of a line weight as the canvas draws it under some options: its line weight with line weights shown and a pixel with them off, never under the minimum line width.</summary>
        /// <param name="options">The options the canvas draws with.</param>
        /// <param name="lineWeight">The line weight in millimetres.</param>
        internal static float LineWidth(CanvasOptions options, double lineWeight)
        {
            float width = options.ShowLineWeights ? (float)LineweightPixels(lineWeight, options.LineweightScale) : 1f;
            return Math.Max(width, options.MinimumLineWidth);
        }

        /// <summary>
        /// Per-render cache of <see cref="SKPathEffect"/> dash objects keyed by dash pattern values, zoom and phase, disposed
        /// at the end of the render so dashed items sharing a pattern reuse one native effect instead of creating and disposing
        /// one per item.
        /// </summary>
        private sealed class DashCache : IDisposable
        {
            private const int MaxEntries = 16384;

            private readonly SKPaint _stroke;
            private readonly double _perMillimetre;
            private Dictionary<DashKey, SKPathEffect> _map;
            private double[] _lastDashes;
            private long _lastZoomBits;
            private long _lastPhaseBits;
            private SKPathEffect _lastEffect;
            private SKPathEffect _bound;
            private bool _hasLast;

            public DashCache(SKPaint stroke, double perMillimetre)
            {
                _stroke = stroke;
                _perMillimetre = perMillimetre;
            }

            /// <summary>
            /// Binds the effect of an item's style, found by the style itself where it has been asked for before: the items of a
            /// drawing share a few thousand styles of laid-out dashes (a phase each), and the style is found by one hash of its
            /// address where the dashes, the zoom and the phase are found by hashing all three.
            /// </summary>
            public void Apply(
                DisplayStyle style,
                double[] dashes,
                double zoom,
                double phase,
                out SKPathEffect ownedEffect
            )
            {
                long zoomBits = BitConverter.DoubleToInt64Bits(zoom);

                if (_hasStyle && ReferenceEquals(style, _lastStyle) && zoomBits == _lastStyleZoomBits)
                {
                    ownedEffect = null;
                    Bind(_lastStyleEffect);
                    return;
                }

                int slot = -1;

                if (style != null && _styleKeys != null)
                {
                    int mask = _styleKeys.Length - 1;
                    slot =
                        (System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(style) ^ zoomBits.GetHashCode())
                        & mask;

                    // Open addressing: a slot with no style is where the style would be were it here.
                    while (_styleKeys[slot] != null)
                    {
                        if (ReferenceEquals(_styleKeys[slot], style) && _styleZooms[slot] == zoomBits)
                        {
                            SKPathEffect known = _styleEffects[slot];
                            ownedEffect = null;
                            _hasStyle = true;
                            _lastStyle = style;
                            _lastStyleZoomBits = zoomBits;
                            _lastStyleEffect = known;
                            Bind(known);
                            return;
                        }

                        slot = (slot + 1) & mask;
                    }
                }

                Apply(dashes, zoom, phase, out ownedEffect);

                if (ownedEffect == null && style != null)
                {
                    _hasStyle = true;
                    _lastStyle = style;
                    _lastStyleZoomBits = zoomBits;
                    _lastStyleEffect = _lastEffect;
                    RememberStyle(style, zoomBits, _lastEffect);
                }
            }

            private DisplayStyle _lastStyle;
            private long _lastStyleZoomBits;
            private SKPathEffect _lastStyleEffect;
            private bool _hasStyle;

            // The effects found by style and zoom: a table of slots, half full at most, grown by doubling to the most entries the
            // cache keeps.
            private DisplayStyle[] _styleKeys;
            private long[] _styleZooms;
            private SKPathEffect[] _styleEffects;
            private int _styleCount;

            private void RememberStyle(DisplayStyle style, long zoomBits, SKPathEffect effect)
            {
                if (_styleCount >= MaxEntries)
                {
                    return;
                }

                if (_styleKeys == null || (_styleCount + 1) * 2 > _styleKeys.Length)
                {
                    int size = _styleKeys == null ? 64 : _styleKeys.Length * 2;
                    DisplayStyle[] keys = _styleKeys;
                    long[] zooms = _styleZooms;
                    SKPathEffect[] effects = _styleEffects;
                    _styleKeys = new DisplayStyle[size];
                    _styleZooms = new long[size];
                    _styleEffects = new SKPathEffect[size];

                    for (int i = 0; keys != null && i < keys.Length; i++)
                    {
                        if (keys[i] != null)
                        {
                            Place(keys[i], zooms[i], effects[i]);
                        }
                    }
                }

                Place(style, zoomBits, effect);
                _styleCount++;
            }

            private void Place(DisplayStyle style, long zoomBits, SKPathEffect effect)
            {
                int mask = _styleKeys.Length - 1;
                int slot =
                    (System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(style) ^ zoomBits.GetHashCode()) & mask;

                while (_styleKeys[slot] != null)
                {
                    slot = (slot + 1) & mask;
                }

                _styleKeys[slot] = style;
                _styleZooms[slot] = zoomBits;
                _styleEffects[slot] = effect;
            }

            public void Apply(double[] dashes, double zoom, double phase, out SKPathEffect ownedEffect)
            {
                ownedEffect = null;
                long zoomBits = BitConverter.DoubleToInt64Bits(zoom);
                long phaseBits = BitConverter.DoubleToInt64Bits(phase);
                SKPathEffect effect;

                if (
                    _hasLast
                    && _lastZoomBits == zoomBits
                    && _lastPhaseBits == phaseBits
                    && SameDashes(_lastDashes, dashes)
                )
                {
                    effect = _lastEffect;
                }
                else if (!_hasLast)
                {
                    _lastDashes = dashes;
                    _lastZoomBits = zoomBits;
                    _lastPhaseBits = phaseBits;
                    _lastEffect = effect = DashEffect(dashes, zoom, phase, _perMillimetre);
                    _hasLast = true;
                }
                else
                {
                    if (_map == null)
                    {
                        _map = new Dictionary<DashKey, SKPathEffect>();
                        _map[new DashKey(_lastDashes, _lastZoomBits, _lastPhaseBits)] = _lastEffect;
                    }

                    var key = new DashKey(dashes, zoomBits, phaseBits);

                    if (_map.TryGetValue(key, out SKPathEffect cached))
                    {
                        _lastDashes = dashes;
                        _lastZoomBits = zoomBits;
                        _lastPhaseBits = phaseBits;
                        _lastEffect = effect = cached;
                    }
                    else if (_map.Count >= MaxEntries)
                    {
                        ownedEffect = DashEffect(dashes, zoom, phase, _perMillimetre);
                        Bind(ownedEffect);
                        return;
                    }
                    else
                    {
                        effect = DashEffect(dashes, zoom, phase, _perMillimetre);
                        _map[key] = effect;
                        _lastDashes = dashes;
                        _lastZoomBits = zoomBits;
                        _lastPhaseBits = phaseBits;
                        _lastEffect = effect;
                    }
                }

                Bind(effect);
            }

            /// <summary>The effect the stroke has bound now; null for none.</summary>
            public SKPathEffect Bound => _bound;

            public void Bind(SKPathEffect effect)
            {
                if (!ReferenceEquals(_bound, effect))
                {
                    _stroke.PathEffect = effect;
                    _bound = effect;
                }
            }

            public void Clear()
            {
                if (_bound != null)
                {
                    _stroke.PathEffect = null;
                    _bound = null;
                }
            }

            public void Dispose()
            {
                Clear();

                if (_map != null)
                {
                    foreach (SKPathEffect effect in _map.Values)
                    {
                        effect?.Dispose();
                    }

                    _map.Clear();
                    _map = null;
                }
                else
                {
                    _lastEffect?.Dispose();
                }

                _lastEffect = null;
                _lastDashes = null;
                _hasLast = false;
                _styleKeys = null;
                _styleZooms = null;
                _styleEffects = null;
                _styleCount = 0;
                _lastStyle = null;
                _lastStyleEffect = null;
                _hasStyle = false;
            }

            private static bool SameDashes(double[] left, double[] right)
            {
                if (ReferenceEquals(left, right))
                {
                    return true;
                }

                if (left.Length != right.Length)
                {
                    return false;
                }

                for (int i = 0; i < left.Length; i++)
                {
                    if (BitConverter.DoubleToInt64Bits(left[i]) != BitConverter.DoubleToInt64Bits(right[i]))
                    {
                        return false;
                    }
                }

                return true;
            }

            private readonly struct DashKey : IEquatable<DashKey>
            {
                private readonly double[] _dashes;
                private readonly long _zoomBits;
                private readonly long _phaseBits;
                private readonly int _hash;

                public DashKey(double[] dashes, long zoomBits, long phaseBits)
                {
                    _dashes = dashes;
                    _zoomBits = zoomBits;
                    _phaseBits = phaseBits;
                    unchecked
                    {
                        int h = 17;
                        h = h * 31 + zoomBits.GetHashCode();
                        h = h * 31 + phaseBits.GetHashCode();

                        for (int i = 0; i < dashes.Length; i++)
                        {
                            h = h * 31 + BitConverter.DoubleToInt64Bits(dashes[i]).GetHashCode();
                        }

                        _hash = h;
                    }
                }

                public bool Equals(DashKey other) =>
                    _hash == other._hash
                    && _zoomBits == other._zoomBits
                    && _phaseBits == other._phaseBits
                    && SameDashes(_dashes, other._dashes);

                public override bool Equals(object obj) => obj is DashKey other && Equals(other);

                public override int GetHashCode() => _hash;
            }
        }

        /// <summary>
        /// Draws a chain: a line of two vertices straight, a chain of one (a POINT of PDMODE 0) as a disc 3 pixels across on
        /// the screen and, in a plot, as a dot of the pen (a stroke of no length, as wide as the pen and ended as it is), so a
        /// point of a pen of 0.25 millimetre is a dot of 0.25 and not of 1.06 on a PDF.
        /// </summary>
        private static void DrawChain(
            SKCanvas canvas,
            DisplayPolyline2 chain,
            Affine2 m,
            SKPaint stroke,
            SKPaint fill,
            SKColor color,
            bool plot
        )
        {
            int n = chain.Count;

            // A chain of two is read from the item itself: asked for as a list, it would make an array of four to be read once.
            if (n == 2 && !chain.Closed)
            {
                double x0 = chain.VertexX(0),
                    y0 = chain.VertexY(0);
                double x1 = chain.VertexX(1),
                    y1 = chain.VertexY(1);
                canvas.DrawLine((float)m.X(x0, y0), (float)m.Y(x0, y0), (float)m.X(x1, y1), (float)m.Y(x1, y1), stroke);
                return;
            }

            IReadOnlyList<double> xy = chain.Xy;

            if (n == 1)
            {
                float px = (float)m.X(xy[0], xy[1]);
                float py = (float)m.Y(xy[0], xy[1]);

                if (plot)
                {
                    canvas.DrawLine(px, py, px + PlottedDotLength, py, stroke);
                    return;
                }

                fill.Color = color;
                canvas.DrawCircle(px, py, 1.5f, fill);
                return;
            }

            canvas.DrawPath(ChainPath(xy, n, m, chain.Closed), stroke);
        }

        // The path a chain, an arc or a set of rings is drawn through on each thread, emptied before each, and its points.
        [ThreadStatic]
        private static SKPath _chainPath;

        [ThreadStatic]
        private static SKPoint[] _chainPoints;

        [ThreadStatic]
        private static double[] _arcScratch;

        private static SKPoint[] EnsureChainPoints(int count)
        {
            SKPoint[] points = _chainPoints;

            if (points == null || points.Length < count)
            {
                _chainPoints = points = new SKPoint[Math.Max(count, 64)];
            }

            return points;
        }

        /// <summary>
        /// The thread's kept path holding the first <paramref name="count"/> points of <paramref name="xy"/> (X and Y in turn)
        /// through <paramref name="m"/> as one chain, closed where asked: the path a builder makes of a move to the first point
        /// and lines to the rest, and so drawn pixel for pixel as that. SkiaSharp 4 would have a builder make each path, but
        /// each path it makes is a native object registered under a lock every thread shares: made once an item, the threads
        /// drawing a highlight together took longer than one alone.
        /// </summary>
        private static SKPath ChainPath(IReadOnlyList<double> xy, int count, Affine2 m, bool closed)
        {
            SKPath path = _chainPath ?? (_chainPath = new SKPath());
            SKPoint[] points = EnsureChainPoints(count);

            for (int i = 0; i < count; i++)
            {
                points[i] = new SKPoint((float)m.X(xy[2 * i], xy[2 * i + 1]), (float)m.Y(xy[2 * i], xy[2 * i + 1]));
            }

#pragma warning disable CS0618 // Rewind and AddPoly of SKPath, for SKPathBuilder: see above.
            path.Rewind();
            path.AddPoly(new ReadOnlySpan<SKPoint>(points, 0, count), closed);
#pragma warning restore CS0618
            return path;
        }

        /// <summary>Lets go of the path a worker thread drew through, before the thread ends, or when the renderer is disposed.</summary>
        private static void ReleaseChainPath()
        {
            _chainPath?.Dispose();
            _chainPath = null;
            _chainPoints = null;
            _arcScratch = null;
        }

        /// <summary>Lets go of an unusually large thread-static polyline buffer once a frame finishes so a single huge entity does not stay pinned.</summary>
        private static void TrimChainPath()
        {
            if (_chainPoints != null && _chainPoints.Length > MaxKeptChainPoints)
            {
                ReleaseChainPath();
            }
        }

        /// <summary>
        /// The box of the drawing that a rectangle of the canvas covers: its four corners taken back into the drawing by the
        /// inverse of the view's matrix (the box of a view that is turned holds the whole rectangle). The matrix must have an
        /// inverse.
        /// </summary>
        private static DisplayBox DrawingBoxOf(Affine2 m, double left, double top, double right, double bottom)
        {
            double det = m.Determinant;
            DisplayBox box = DisplayBox.Empty;

            foreach (
                double[] corner in new[]
                {
                    new[] { left, top },
                    new[] { right, top },
                    new[] { right, bottom },
                    new[] { left, bottom },
                }
            )
            {
                double sx = corner[0] - m.E;
                double sy = corner[1] - m.F;
                box = box.Add((m.D * sx - m.C * sy) / det, (m.A * sy - m.B * sx) / det);
            }

            return box;
        }

        /// <summary>
        /// The farthest, in pixels, the stroke of a line of a lineweight (in millimetres) can lie beyond its box on the canvas:
        /// the line is as wide as the lineweight shows (never under <paramref name="least"/>), half of that each side and four
        /// times over at a mitred corner, and three pixels more for the shade of its edge: two widths and three pixels.
        /// </summary>
        private static double StrokeReach(double lineWeight, CanvasOptions options, double least)
        {
            double width = Math.Max(
                least,
                options.ShowLineWeights ? lineWeight * 96.0 / 25.4 * options.LineweightScale : 1.0
            );
            return 2.0 * width + 3.0;
        }

        /// <summary>
        /// An XLINE or a RAY: the part of it the canvas shows, its clip taken back into the drawing and grown by a few pixels.
        /// A dashed one starts a whole number of its patterns from its base point, so that its dashes stay put as the view
        /// pans, as AutoCAD's do.
        /// </summary>
        private void DrawRay(SKCanvas canvas, DisplayRay2 ray, Affine2 m, SKPaint stroke)
        {
            double det = m.Determinant;

            if (!CadRender.IsFinite(det) || Math.Abs(det) <= 1e-300)
            {
                return;
            }

            SKRect clip = canvas.LocalClipBounds;
            double margin = stroke.StrokeWidth + 2.0;
            DisplayBox box = DrawingBoxOf(
                m,
                clip.Left - margin,
                clip.Top - margin,
                clip.Right + margin,
                clip.Bottom + margin
            );

            if (
                box.IsEmpty
                || !CadRender.IsFinite(box.MinX)
                || !CadRender.IsFinite(box.MinY)
                || !CadRender.IsFinite(box.MaxX)
                || !CadRender.IsFinite(box.MaxY)
                || !ray.TryClip(box, out double x0, out double y0, out double x1, out double y1)
            )
            {
                return;
            }

            double[] dashes = ray.Style.Dashes;

            if (stroke.PathEffect != null && dashes != null && dashes.Length > 0)
            {
                double period = 0.0;

                foreach (double dash in dashes)
                {
                    period += Math.Abs(dash);
                }

                period *= (dashes.Length % 2 == 0 ? 1.0 : 2.0) * _dashZoomFactor;
                double along = (x0 - ray.X) * ray.Dx + (y0 - ray.Y) * ray.Dy;

                // Not for a pattern so long on the screen that the start would be pushed far off it.
                if (period > 0.0 && period * m.Scale < 1E5)
                {
                    double start = Math.Floor(along / period) * period;
                    x0 = ray.X + start * ray.Dx;
                    y0 = ray.Y + start * ray.Dy;
                }
            }

            canvas.DrawLine((float)m.X(x0, y0), (float)m.Y(x0, y0), (float)m.X(x1, y1), (float)m.Y(x1, y1), stroke);
        }

        /// <summary>
        /// The lines of a hatch's pattern; where in every direction they run they come closer than 2 pixels (or, for a
        /// dots-only pattern, where the mean dot spacing comes closer than 2 pixels), the hatch's loops are filled with its
        /// colour as thin as the pattern would cover them: lines 1 pixel wide 1.6 apart one way fill 62 per cent, a grid of
        /// them both ways 86. Each dot is drawn as a 1 by 1 rectangle stroked with <paramref name="stroke"/>; measured in
        /// SkiaSharp over a 5 by 5 subpixel grid, one stroked dot covers 3.01 square pixels at width 1 (Skia's thin-stroke
        /// path, scaled as <c>3 * w</c> up to 1) and <c>(1 + w)^2</c> above 1 (6.21 against 6.25 at 1.5, 8.96 against 9.00
        /// at 2, 15.98 against 16.00 at 3), so DOTS at 1.9 pixels apart fills at about 83 per cent (76 per cent at 1.99
        /// pixels against the 69 per cent its drawn dots cover at 2.01). A plot draws every line, and each dot as a disc as wide as the
        /// pen.
        /// </summary>
        private static void DrawSegments(
            SKCanvas canvas,
            DisplaySegments2 segments,
            Affine2 m,
            double zoom,
            SKPaint stroke,
            SKPaint fill,
            SKColor color,
            bool plot,
            bool blanking,
            bool banded
        )
        {
            PatternSpacings pattern = !plot && segments.Rings.Count > 0 ? Spacings(segments) : null;
            double widest = 0.0;
            double bare = 1.0;

            if (pattern != null)
            {
                double width = stroke.StrokeWidth;

                foreach (double spacing in pattern.Values)
                {
                    double pixels = spacing * zoom;
                    widest = Math.Max(widest, pixels);
                    double share = pattern.IsDotsOnly
                        ? Math.Min(
                            1.0,
                            (width <= 1.0 ? 3.0 * width : (1.0 + width) * (1.0 + width)) / (pixels * pixels)
                        )
                        : Math.Min(1.0, width / pixels);
                    bare *= 1.0 - share;
                }
            }

            if (widest > 0.0 && widest < DenseHatchPixels)
            {
                // A tint is a share of the colour: in id mode (no antialiasing) or blanking the area is whole.
                fill.Color =
                    stroke.IsAntialias && !blanking
                        ? color.WithAlpha((byte)Math.Round(color.Alpha * (1.0 - bare)))
                        : color;
                DrawFillPath(canvas, segments.Rings, m, fill, blanking);
                return;
            }

            IReadOnlyList<double> xy = segments.Xy;

            if (!banded)
            {
                // Single-threaded: SKPathBuilder buffers every segment natively with one Detach() instead of triggering
                // SkiaSharp 4's per-segment builder flush on legacy SKPath.MoveTo/LineTo.
                using (var builder = new SKPathBuilder())
                {
                    for (int i = 0; i + 3 < xy.Count; i += 4)
                    {
                        float x0 = (float)m.X(xy[i], xy[i + 1]);
                        float y0 = (float)m.Y(xy[i], xy[i + 1]);
                        float x1 = (float)m.X(xy[i + 2], xy[i + 3]);
                        float y1 = (float)m.Y(xy[i + 2], xy[i + 3]);

                        if (plot ? IsPlottedDot(x0, y0, x1, y1) : IsScreenDot(x0, y0, x1, y1))
                        {
                            if (plot)
                            {
                                builder.MoveTo(x0, y0);
                                builder.LineTo(x0 + PlottedDotLength, y0);
                            }
                            else
                            {
                                builder.AddRect(new SKRect(x0 - 0.5f, y0 - 0.5f, x0 + 0.5f, y0 + 0.5f));
                            }

                            continue;
                        }

                        builder.MoveTo(x0, y0);
                        builder.LineTo(x1, y1);
                    }

                    using (SKPath built = builder.Detach())
                        canvas.DrawPath(built, stroke);
                }

                return;
            }

            // Multi-band: reuse the thread's kept SKPath so concurrent bands do not contend on SkiaSharp 4's global
            // native handle table lock for every hatch item.
            SKPath path = _chainPath ?? (_chainPath = new SKPath());
#pragma warning disable CS0618 // Rewind/MoveTo/LineTo/AddRect on kept SKPath: see ChainPath.
            path.Rewind();

            for (int i = 0; i + 3 < xy.Count; i += 4)
            {
                float x0 = (float)m.X(xy[i], xy[i + 1]);
                float y0 = (float)m.Y(xy[i], xy[i + 1]);
                float x1 = (float)m.X(xy[i + 2], xy[i + 3]);
                float y1 = (float)m.Y(xy[i + 2], xy[i + 3]);

                if (plot ? IsPlottedDot(x0, y0, x1, y1) : IsScreenDot(x0, y0, x1, y1))
                {
                    if (plot)
                    {
                        // A dot of the pattern, a segment of no length, is a dot as wide as the pen on the sheet.
                        path.MoveTo(x0, y0);
                        path.LineTo(x0 + PlottedDotLength, y0);
                    }
                    else
                    {
                        // On the screen it is drawn as a pixel.
                        path.AddRect(new SKRect(x0 - 0.5f, y0 - 0.5f, x0 + 0.5f, y0 + 0.5f));
                    }

                    continue;
                }

                path.MoveTo(x0, y0);
                path.LineTo(x1, y1);
            }
#pragma warning restore CS0618

            canvas.DrawPath(path, stroke);
        }

        /// <summary>Whether a segment of a hatch's pattern is a dot on the screen: under half a pixel along both axes.</summary>
        private static bool IsScreenDot(float x0, float y0, float x1, float y1) =>
            Math.Abs(x1 - x0) < 0.5f && Math.Abs(y1 - y0) < 0.5f;

        /// <summary>Whether a segment of a hatch's pattern is a dot in a plot: of no length (under a thousandth of a unit of the canvas); a short dash keeps its length.</summary>
        private static bool IsPlottedDot(float x0, float y0, float x1, float y1) =>
            Math.Abs(x1 - x0) < 1E-3f && Math.Abs(y1 - y0) < 1E-3f;

        /// <summary>
        /// The length a dot is stroked over in a plot, in units of the canvas: a hundredth of a point on a PDF page. The pen's
        /// ends make it a dot as wide as the pen, a disc where they are round, as a plot style sets them by default, and the
        /// path of it is one more segment, not the four curves of a circle.
        /// </summary>
        private const float PlottedDotLength = 0.01f;

        private static void DrawArc(
            SKCanvas canvas,
            DisplayArc2 arc,
            Affine2 m,
            double zoom,
            SKPaint stroke,
            double pixels
        )
        {
            if (stroke.PathEffect == null && m.IsSimilarity && arc.Radius > 0.0)
            {
                double cx = m.X(arc.Cx, arc.Cy);
                double cy = m.Y(arc.Cx, arc.Cy);
                double r = arc.Radius * m.Scale;

                if (
                    r > 0.0
                    && r < 1E6
                    && Math.Abs(cx) < 1E6
                    && Math.Abs(cy) < 1E6
                    && !double.IsNaN(cx)
                    && !double.IsNaN(cy)
                    && !double.IsNaN(r)
                )
                {
                    if (arc.IsCircle)
                    {
                        canvas.DrawCircle((float)cx, (float)cy, (float)r, stroke);
                        return;
                    }

                    if (!CadRender.IsFinite(arc.Start) || !CadRender.IsFinite(arc.Sweep))
                    {
                        return;
                    }

                    double cos = Math.Cos(arc.Start);
                    double sin = Math.Sin(arc.Start);
                    double dx0 = m.A * cos + m.C * sin;
                    double dy0 = m.B * cos + m.D * sin;
                    float startDeg = (float)(Math.Atan2(dy0, dx0) * (180.0 / Math.PI));
                    float sweepDeg = (float)((m.Determinant < 0.0 ? -arc.Sweep : arc.Sweep) * (180.0 / Math.PI));
                    var oval = new SKRect((float)(cx - r), (float)(cy - r), (float)(cx + r), (float)(cy + r));
                    canvas.DrawArc(oval, startDeg, sweepDeg, false, stroke);
                    return;
                }
            }

            if (
                !CadRender.IsFinite(arc.Radius)
                || !(arc.Radius > 0.0)
                || (!arc.IsCircle && (!CadRender.IsFinite(arc.Start) || !CadRender.IsFinite(arc.Sweep)))
            )
            {
                return;
            }

            double tolerance = pixels / zoom;
            int n = arc.FlattenInto(tolerance, ref _arcScratch);
            canvas.DrawPath(ChainPath(_arcScratch, n, m, arc.IsCircle), stroke);
        }

        /// <summary>
        /// The cached spacings of a hatch's pattern: per-direction line spacings, or the single mean dot spacing for a
        /// pattern of dots alone (<see cref="IsDotsOnly"/> true).
        /// </summary>
        private sealed class PatternSpacings
        {
            public static readonly PatternSpacings Empty = new PatternSpacings(Array.Empty<double>(), false);

            public PatternSpacings(double[] values, bool isDotsOnly)
            {
                Values = values;
                IsDotsOnly = isDotsOnly;
            }

            public double[] Values { get; }

            public bool IsDotsOnly { get; }
        }

        /// <summary>
        /// The mean distance between the lines of a hatch's pattern in each direction they run, to the nearest degree, that
        /// holds a twentieth of their length at least: the area of the loops over the length of the lines that way, worked out
        /// once per hatch. A grid of lines 3 apart both ways over a square 300 by 300 gives 3 and 3; a dash of a tenth of the
        /// length gives a direction of its own, as far apart as its dashes are thin. Where no direction qualifies and the
        /// pattern holds zero-length dots (such as DOTS or AR-SAND), returns the mean dot spacing <c>sqrt(area / dots)</c>
        /// marked as dots-only; patterns that mix dots and dashes keep their dash directions.
        /// </summary>
        private static PatternSpacings Spacings(DisplaySegments2 segments)
        {
            return SpacingsOf.GetValue(segments, s =>
            {
                IReadOnlyList<double> xy = s.Xy;
                var lengths = new double[180];
                double total = 0.0;
                int dots = 0;

                for (int i = 0; i + 3 < xy.Count; i += 4)
                {
                    double dx = xy[i + 2] - xy[i];
                    double dy = xy[i + 3] - xy[i + 1];

                    // A dot is a dash of length 0 whose two ends are the same point placed identically, so exact zero holds.
                    if (dx == 0.0 && dy == 0.0)
                    {
                        dots++;
                        continue;
                    }

                    double length = Math.Sqrt(dx * dx + dy * dy);
                    int degree = ((int)Math.Round(Math.Atan2(dy, dx) * 180.0 / Math.PI) % 180 + 180) % 180;
                    lengths[degree] += length;
                    total += length;
                }

                double area = RingsArea(s.Rings);
                var spacings = new List<double>();

                for (int degree = 0; degree < 180; degree++)
                {
                    if (lengths[degree] > 0.0 && lengths[degree] >= total / 20.0)
                    {
                        spacings.Add(area / lengths[degree]);
                    }
                }

                if (spacings.Count == 0 && dots > 0 && area > 0.0)
                {
                    return new PatternSpacings(new[] { Math.Sqrt(area / dots) }, true);
                }

                return spacings.Count == 0 ? PatternSpacings.Empty : new PatternSpacings(spacings.ToArray(), false);
            });
        }

        /// <summary>
        /// The area rings fill even-odd: a ring inside an odd number of others is a hole. A square 100 by 100 with a column
        /// 10 by 10 inside it fills 9 900.
        /// </summary>
        private static double RingsArea(IReadOnlyList<double[]> rings)
        {
            int count = rings.Count;

            if (count == 0)
            {
                return 0.0;
            }

            double[] bounds = null;

            if (count > 1)
            {
                bounds = new double[4 * count];

                for (int i = 0; i < count; i++)
                {
                    double[] ring = rings[i];
                    int n = ring.Length / 2;

                    if (n < 3)
                    {
                        bounds[4 * i] = double.PositiveInfinity;
                        bounds[4 * i + 1] = double.PositiveInfinity;
                        bounds[4 * i + 2] = double.NegativeInfinity;
                        bounds[4 * i + 3] = double.NegativeInfinity;
                        continue;
                    }

                    double minX = ring[0];
                    double maxX = ring[0];
                    double minY = ring[1];
                    double maxY = ring[1];

                    for (int k = 1; k < n; k++)
                    {
                        double x = ring[2 * k];
                        double y = ring[2 * k + 1];

                        if (x < minX)
                        {
                            minX = x;
                        }
                        else if (x > maxX)
                        {
                            maxX = x;
                        }

                        if (y < minY)
                        {
                            minY = y;
                        }
                        else if (y > maxY)
                        {
                            maxY = y;
                        }
                    }

                    bounds[4 * i] = minX;
                    bounds[4 * i + 1] = minY;
                    bounds[4 * i + 2] = maxX;
                    bounds[4 * i + 3] = maxY;
                }
            }

            double area = 0.0;

            for (int i = 0; i < count; i++)
            {
                double[] ring = rings[i];
                int n = ring.Length / 2;

                if (n < 3)
                {
                    continue;
                }

                double twice = 0.0;

                for (int k = 0; k < n; k++)
                {
                    int next = (k + 1) % n;
                    twice += ring[2 * k] * ring[2 * next + 1] - ring[2 * next] * ring[2 * k + 1];
                }

                int depth = 0;

                if (count > 1)
                {
                    double px = ring[0];
                    double py = ring[1];

                    for (int j = 0; j < count; j++)
                    {
                        if (j == i)
                        {
                            continue;
                        }

                        int b = 4 * j;

                        if (px < bounds[b] || px > bounds[b + 2] || py < bounds[b + 1] || py > bounds[b + 3])
                        {
                            continue;
                        }

                        if (DisplayItem2.PointInRing(rings[j], px, py))
                        {
                            depth++;
                        }
                    }
                }

                area += (depth % 2 == 0 ? 0.5 : -0.5) * Math.Abs(twice);
            }

            return Math.Max(area, 0.0);
        }

        /// <summary>
        /// The rings of a fill as one path on the screen, filled even-odd so that a ring inside another is a hole, held in the
        /// thread's kept path so drawing or clipping many rings does not allocate a native path per item (see <see cref="ChainPath"/>).
        /// </summary>
        private static SKPath RingsPath(IReadOnlyList<double[]> rings, Affine2 m)
        {
            SKPath path = _chainPath ?? (_chainPath = new SKPath());
#pragma warning disable CS0618 // Rewind and AddPoly of SKPath, for SKPathBuilder: see ChainPath.
            path.Rewind();

            for (int r = 0; r < rings.Count; r++)
            {
                double[] ring = rings[r];
                int n = ring.Length / 2;

                if (n < 3)
                {
                    continue;
                }

                SKPoint[] points = EnsureChainPoints(n);

                for (int i = 0; i < n; i++)
                {
                    points[i] = new SKPoint(
                        (float)m.X(ring[2 * i], ring[2 * i + 1]),
                        (float)m.Y(ring[2 * i], ring[2 * i + 1])
                    );
                }

                path.AddPoly(new ReadOnlySpan<SKPoint>(points, 0, n), true);
            }

            // Set FillType after adding the rings: in SkiaSharp 4 Rewind resets FillType to Winding, and setting
            // FillType before AddPoly forces an extra builder flush per item.
            path.FillType = SKPathFillType.EvenOdd;
#pragma warning restore CS0618
            return path;
        }

        private void DrawFill(
            SKCanvas canvas,
            DisplayFill2 area,
            Affine2 m,
            SKPaint fill,
            CanvasOptions options,
            int background,
            int styleRgb,
            bool isSelected,
            SKColor color
        )
        {
            fill.Color = area.IsMask
                ? (options.IdOf != null && _plot == null ? Color(0, 255) : Color(background, 255))
                : (
                    isSelected && _blankFilter == null
                        ? new SKColor(color.Red, color.Green, color.Blue, options.SelectedFillAlpha)
                        : color
                );
            DrawFillPath(canvas, area.Rings, m, fill, _blankFilter != null && !area.IsMask);
        }

        private static void DrawFillPath(
            SKCanvas canvas,
            IReadOnlyList<double[]> rings,
            Affine2 m,
            SKPaint fill,
            bool growBlank
        )
        {
            SKPath path = RingsPath(rings, m);

            if (!growBlank)
            {
                canvas.DrawPath(path, fill);
                return;
            }

            fill.Style = SKPaintStyle.StrokeAndFill;
            fill.StrokeWidth = 2f;
            fill.StrokeJoin = SKStrokeJoin.Round;

            try
            {
                canvas.DrawPath(path, fill);
            }
            finally
            {
                fill.Style = SKPaintStyle.Fill;
            }
        }

        private const int GradientRampSamples = 17;

        private static readonly float[] GradientRampPositions = MakeRampPositions();
        private static readonly float[] CylinderRampT = MakeCylinderRamp(false);
        private static readonly float[] InvCylinderRampT = MakeCylinderRamp(true);
        private static readonly float[] RadialRampT = MakeRadialRamp(false);
        private static readonly float[] InvRadialRampT = MakeRadialRamp(true);

        private static readonly SKSamplingOptions GradientAtlasSampling = new SKSamplingOptions(SKFilterMode.Nearest);

        /// <summary>
        /// Renderer-owned local-origin drawing-space geometry (rectangle or path) and opaque SKShader for a
        /// <see cref="DisplayGradient2"/>, deterministically disposed with its owning <see cref="SkiaCanvasRenderer"/>.
        /// </summary>
        private sealed class CachedGradient : IDisposable
        {
            public readonly double OriginX;
            public readonly double OriginY;
            public readonly bool IsRect;
            public readonly SKRect LocalRect;
            public readonly SKPath Path;
            public readonly SKShader Shader;

            public CachedGradient(double originX, double originY, SKRect localRect, SKShader shader)
            {
                OriginX = originX;
                OriginY = originY;
                IsRect = true;
                LocalRect = localRect;
                Shader = shader;
            }

            public CachedGradient(double originX, double originY, SKPath path, SKShader shader)
            {
                OriginX = originX;
                OriginY = originY;
                Path = path;
                Shader = shader;
            }

            public void Dispose()
            {
                Shader?.Dispose();
                Path?.Dispose();
            }
        }

        /// <summary>
        /// Renderer-owned sprite atlas (up to 256 32x32 cells = 1 MB) holding pre-baked gradient tiles for small rectangular
        /// screen hatches (&lt;= 32 px) so runs of gradient hatches draw in batched <c>SKCanvas.DrawAtlas</c> calls instead of
        /// rebuilding Skia's shader raster pipeline per item. Disposed deterministically with <see cref="SkiaCanvasRenderer"/>;
        /// never shared across renderers or threads. Large on-screen hatches, rotated views, faded passes, plots and
        /// non-rectangular polygons draw directly with their vector <see cref="SKShader"/>.
        /// </summary>
        private sealed class GradientAtlas : IDisposable
        {
            private const int CellSize = 32;
            private const int InnerSize = 30;
            private const int GridCols = 16;
            private const int MaxSlots = GridCols * GridCols;

            private readonly Dictionary<AtlasKey, SKRect> _slots = new Dictionary<AtlasKey, SKRect>();
            private SKSurface _surface;
            private SKImage _snapshot;
            private bool _dirty;
            private int _nextSlot;

            public bool TryGetRect(
                DisplayGradient2 gradient,
                double minX,
                double minY,
                double maxX,
                double maxY,
                out SKRect srcRect
            )
            {
                double w = maxX - minX;
                double h = maxY - minY;

                if (!(w > 1E-12) || !(h > 1E-12))
                {
                    srcRect = default;
                    return false;
                }

                double aspect = w / h;

                if (aspect > 16.0 || aspect < 1.0 / 16.0)
                {
                    srcRect = default;
                    return false;
                }

                var key = new AtlasKey(gradient, aspect);

                if (_slots.TryGetValue(key, out SKRect found))
                {
                    srcRect = found;
                    return true;
                }

                if (_nextSlot >= MaxSlots)
                {
                    srcRect = default;
                    return false;
                }

                ComputeGradientFrame(
                    gradient,
                    minX,
                    minY,
                    maxX,
                    maxY,
                    out double cos,
                    out double sin,
                    out double vx,
                    out double vy,
                    out double spanU,
                    out double spanV,
                    out double originX,
                    out double originY
                );

                if (!(spanU > 1E-12) && !(spanV > 1E-12))
                {
                    srcRect = default;
                    return false;
                }

                double shift = Math.Max(-1.0, Math.Min(1.0, gradient.Shift));

                using (SKShader shader = CreateLocalGradientShader(gradient, cos, sin, vx, vy, spanU, spanV, shift))
                {
                    if (shader == null)
                    {
                        srcRect = default;
                        return false;
                    }

                    if (_surface == null)
                    {
                        _surface = SKSurface.Create(
                            new SKImageInfo(
                                CellSize * GridCols,
                                CellSize * GridCols,
                                SKColorType.Rgba8888,
                                SKAlphaType.Premul
                            )
                        );
                        _surface.Canvas.Clear(SKColors.Transparent);
                    }

                    int slot = _nextSlot++;
                    int col = slot % GridCols;
                    int row = slot / GridCols;
                    float cellX = col * CellSize;
                    float cellY = row * CellSize;
                    float cw = aspect >= 1.0 ? InnerSize : (float)(InnerSize * aspect);
                    float ch = aspect >= 1.0 ? (float)(InnerSize / aspect) : InnerSize;
                    float sx = cellX + 1f;
                    float sy = cellY + 1f;
                    float localLeft = (float)(minX - originX);
                    float localTop = (float)(minY - originY);
                    float localRight = (float)(maxX - originX);
                    float localBottom = (float)(maxY - originY);

                    // Bake local drawing coords (Y-up) into atlas cell (Y-down): local (Left, Bottom) -> (sx, sy).
                    float scale = (float)(cw / w);
                    float tx = sx - localLeft * scale;
                    float ty = sy + localBottom * scale;
                    var localToAtlas = new SKMatrix(scale, 0f, tx, 0f, -scale, ty, 0f, 0f, 1f);

                    SKCanvas ac = _surface.Canvas;
                    ac.Save();

                    try
                    {
                        ac.ClipRect(new SKRect(cellX, cellY, cellX + CellSize, cellY + CellSize));
                        ac.Concat(in localToAtlas);

                        using (
                            var paint = new SKPaint
                            {
                                Style = SKPaintStyle.Fill,
                                IsAntialias = false,
                                Color = SKColors.White,
                                Shader = shader,
                            }
                        )
                        {
                            // Over-draw by 1 texel on all sides so the 1-px gutter carries clamped edge colours.
                            float pad = 2f / scale;
                            var padded = new SKRect(
                                localLeft - pad,
                                localTop - pad,
                                localRight + pad,
                                localBottom + pad
                            );
                            ac.DrawRect(padded, paint);
                        }
                    }
                    finally
                    {
                        ac.Restore();
                    }

                    var rect = new SKRect(sx, sy, sx + cw, sy + ch);
                    _slots[key] = rect;
                    _dirty = true;
                    srcRect = rect;
                    return true;
                }
            }

            public SKImage GetSnapshot()
            {
                if (_dirty || _snapshot == null)
                {
                    _snapshot?.Dispose();
                    _snapshot = _surface?.Snapshot();
                    _dirty = false;
                }

                return _snapshot;
            }

            public void Dispose()
            {
                _snapshot?.Dispose();
                _snapshot = null;
                _surface?.Dispose();
                _surface = null;
                _slots.Clear();
                _nextSlot = 0;
                _dirty = false;
            }

            private readonly struct AtlasKey : IEquatable<AtlasKey>
            {
                private readonly DisplayGradientKind _kind;
                private readonly long _angleMicro;
                private readonly bool _reflected;
                private readonly int _shiftMilli;
                private readonly int _aspectMilli;
                private readonly int _c0;
                private readonly int _c1;
                private readonly float[] _extraPositions;
                private readonly int[] _extraColors;
                private readonly int _hash;

                public AtlasKey(DisplayGradient2 gradient, double aspect)
                {
                    _kind = gradient.Kind;
                    _angleMicro = (long)Math.Round(gradient.Angle * 1000000.0);
                    _reflected = gradient.IsReflected;
                    _shiftMilli = (int)Math.Round(gradient.Shift * 10000.0);
                    _aspectMilli = (int)Math.Round(aspect * 10000.0);
                    IReadOnlyList<float> pos = gradient.StopPositions;
                    IReadOnlyList<int> col = gradient.StopColors;
                    int n = pos.Count;

                    if (n == 2 && pos[0] == 0f && pos[1] == 1f)
                    {
                        _c0 = col[0];
                        _c1 = col[1];
                        _extraPositions = null;
                        _extraColors = null;
                        unchecked
                        {
                            int h = (int)_kind * 397 ^ _angleMicro.GetHashCode();
                            h = h * 397 ^ (_reflected ? 1 : 0);
                            h = h * 397 ^ _shiftMilli;
                            h = h * 397 ^ _aspectMilli;
                            h = h * 397 ^ _c0;
                            h = h * 397 ^ _c1;
                            _hash = h;
                        }
                    }
                    else
                    {
                        _c0 = 0;
                        _c1 = 0;
                        _extraPositions = new float[n];
                        _extraColors = new int[n];
                        unchecked
                        {
                            int h = (int)_kind * 397 ^ _angleMicro.GetHashCode();
                            h = h * 397 ^ (_reflected ? 1 : 0);
                            h = h * 397 ^ _shiftMilli;
                            h = h * 397 ^ _aspectMilli;

                            for (int i = 0; i < n; i++)
                            {
                                _extraPositions[i] = pos[i];
                                _extraColors[i] = col[i];
                                h = h * 397 ^ pos[i].GetHashCode();
                                h = h * 397 ^ col[i];
                            }

                            _hash = h;
                        }
                    }
                }

                public bool Equals(AtlasKey other)
                {
                    if (
                        _hash != other._hash
                        || _kind != other._kind
                        || _angleMicro != other._angleMicro
                        || _reflected != other._reflected
                        || _shiftMilli != other._shiftMilli
                        || _aspectMilli != other._aspectMilli
                        || _c0 != other._c0
                        || _c1 != other._c1
                    )
                    {
                        return false;
                    }

                    if (_extraPositions == null && other._extraPositions == null)
                    {
                        return true;
                    }

                    if (
                        _extraPositions == null
                        || other._extraPositions == null
                        || _extraPositions.Length != other._extraPositions.Length
                    )
                    {
                        return false;
                    }

                    for (int i = 0; i < _extraPositions.Length; i++)
                    {
                        if (_extraPositions[i] != other._extraPositions[i] || _extraColors[i] != other._extraColors[i])
                        {
                            return false;
                        }
                    }

                    return true;
                }

                public override bool Equals(object obj) => obj is AtlasKey other && Equals(other);

                public override int GetHashCode() => _hash;
            }
        }

        private CachedGradient GetOrBuildCachedGradient(DisplayGradient2 gradient)
        {
            if (_gradientShaders == null)
            {
                _gradientShaders = new Dictionary<DisplayGradient2, CachedGradient>();
            }
            else if (_gradientShaders.TryGetValue(gradient, out CachedGradient existing))
            {
                return existing;
            }

            if (_gradientShaders.Count >= MaxCachedGradientShaders)
            {
                foreach (CachedGradient old in _gradientShaders.Values)
                {
                    old?.Dispose();
                }

                _gradientShaders.Clear();
            }

            CachedGradient built = BuildCachedGradient(gradient);
            _gradientShaders[gradient] = built;
            return built;
        }

        private bool TryQueueGradientAtlas(SKCanvas canvas, Dots dots, DisplayGradient2 gradient, Affine2 m)
        {
            if (
                !TryGetAxisAlignedBounds(
                    gradient.Rings,
                    out double minX,
                    out double minY,
                    out double maxX,
                    out double maxY
                )
            )
            {
                return false;
            }

            double dstW = (maxX - minX) * m.A;
            double dstH = (maxY - minY) * (-m.D);

            if (dstW <= 0.0 || dstH <= 0.0 || dstW > 32.0 || dstH > 32.0)
            {
                return false;
            }

            GradientAtlas atlas = _gradientAtlas ?? (_gradientAtlas = new GradientAtlas());

            if (!atlas.TryGetRect(gradient, minX, minY, maxX, maxY, out SKRect srcRect))
            {
                return false;
            }

            if (!ReferenceEquals(gradient.BlockClip, dots.Clip.Active))
            {
                FlushGradientAtlas(canvas);
                dots.Flush(canvas);
                dots.Clip.Enter(gradient.BlockClip);
            }
            else if (_gradientAtlasCount == 0)
            {
                dots.Flush(canvas);
            }

            if (_gradientAtlasSrcs == null)
            {
                _gradientAtlasSrcs = new SKRect[GradientAtlasBatchSize];
                _gradientAtlasXforms = new SKRotationScaleMatrix[GradientAtlasBatchSize];
            }

            float scale = (float)(dstW / srcRect.Width);
            float dstLeft = (float)m.X(minX, maxY);
            float dstTop = (float)m.Y(minX, maxY);
            _gradientAtlasSrcs[_gradientAtlasCount] = srcRect;
            _gradientAtlasXforms[_gradientAtlasCount] = new SKRotationScaleMatrix(scale, 0f, dstLeft, dstTop);
            _gradientAtlasCount++;

            if (_gradientAtlasCount == GradientAtlasBatchSize)
            {
                FlushGradientAtlas(canvas);
            }

            return true;
        }

        private void FlushGradientAtlas(SKCanvas canvas)
        {
            int count = _gradientAtlasCount;

            if (count == 0)
            {
                return;
            }

            _gradientAtlasCount = 0;
            SKImage atlas = _gradientAtlas?.GetSnapshot();

            if (atlas == null)
            {
                return;
            }

            SKPaint paint = _gradientAtlasPaint ?? (_gradientAtlasPaint = new SKPaint { IsAntialias = true });

            if (count == GradientAtlasBatchSize)
            {
                canvas.DrawAtlas(atlas, _gradientAtlasSrcs, _gradientAtlasXforms, GradientAtlasSampling, paint);
            }
            else
            {
                var srcs = new SKRect[count];
                var xforms = new SKRotationScaleMatrix[count];
                Array.Copy(_gradientAtlasSrcs, srcs, count);
                Array.Copy(_gradientAtlasXforms, xforms, count);
                canvas.DrawAtlas(atlas, srcs, xforms, GradientAtlasSampling, paint);
            }
        }

        private static float[] MakeRampPositions()
        {
            var pos = new float[GradientRampSamples];

            for (int i = 0; i < GradientRampSamples; i++)
            {
                pos[i] = i / (float)(GradientRampSamples - 1);
            }

            return pos;
        }

        private static float[] MakeCylinderRamp(bool inverted)
        {
            var t = new float[GradientRampSamples];

            for (int i = 0; i < GradientRampSamples; i++)
            {
                double x = i / (double)(GradientRampSamples - 1);
                float v = (float)Math.Sin(Math.PI * x);
                t[i] = inverted ? 1f - v : v;
            }

            return t;
        }

        private static float[] MakeRadialRamp(bool inverted)
        {
            var t = new float[GradientRampSamples];

            for (int i = 0; i < GradientRampSamples; i++)
            {
                double r = i / (double)(GradientRampSamples - 1);
                float v = (float)Math.Cos(0.5 * Math.PI * r);
                t[i] = inverted ? 1f - v : v;
            }

            return t;
        }

        private static void ComputeGradientFrame(
            DisplayGradient2 gradient,
            double minX,
            double minY,
            double maxX,
            double maxY,
            out double cos,
            out double sin,
            out double vx,
            out double vy,
            out double spanU,
            out double spanV,
            out double originX,
            out double originY
        )
        {
            cos = Math.Cos(gradient.Angle);
            sin = Math.Sin(gradient.Angle);
            vx = gradient.IsReflected ? sin : -sin;
            vy = gradient.IsReflected ? -cos : cos;

            double minU = double.PositiveInfinity,
                maxU = double.NegativeInfinity,
                minV = double.PositiveInfinity,
                maxV = double.NegativeInfinity;
            double[] cx4 = { minX, maxX, maxX, minX };
            double[] cy4 = { minY, minY, maxY, maxY };

            for (int i = 0; i < 4; i++)
            {
                double pu = cx4[i] * cos + cy4[i] * sin;
                double pv = cx4[i] * vx + cy4[i] * vy;

                if (pu < minU)
                {
                    minU = pu;
                }

                if (pu > maxU)
                {
                    maxU = pu;
                }

                if (pv < minV)
                {
                    minV = pv;
                }

                if (pv > maxV)
                {
                    maxV = pv;
                }
            }

            spanU = maxU - minU;
            spanV = maxV - minV;
            double midU = 0.5 * (minU + maxU);
            double midV = 0.5 * (minV + maxV);
            originX = midU * cos + midV * vx;
            originY = midU * sin + midV * vy;
        }

        private static CachedGradient BuildCachedGradient(DisplayGradient2 gradient)
        {
            DisplayBox bounds = gradient.Bounds;

            if (bounds.IsEmpty || (bounds.Width <= 1E-12 && bounds.Height <= 1E-12))
            {
                return null;
            }

            ComputeGradientFrame(
                gradient,
                bounds.MinX,
                bounds.MinY,
                bounds.MaxX,
                bounds.MaxY,
                out double cos,
                out double sin,
                out double vx,
                out double vy,
                out double spanU,
                out double spanV,
                out double originX,
                out double originY
            );

            if (!(spanU > 1E-12) && !(spanV > 1E-12))
            {
                return null;
            }

            double shift = Math.Max(-1.0, Math.Min(1.0, gradient.Shift));

            SKShader shader = CreateLocalGradientShader(gradient, cos, sin, vx, vy, spanU, spanV, shift);

            if (shader == null)
            {
                return null;
            }

            if (
                TryGetAxisAlignedBounds(
                    gradient.Rings,
                    out double rMinX,
                    out double rMinY,
                    out double rMaxX,
                    out double rMaxY
                )
            )
            {
                var localRect = new SKRect(
                    (float)(rMinX - originX),
                    (float)(rMinY - originY),
                    (float)(rMaxX - originX),
                    (float)(rMaxY - originY)
                );
                return new CachedGradient(originX, originY, localRect, shader);
            }

            // Local-origin path keeps single-precision floats accurate even at large world coordinates.
            SKPath path;

            using (var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd })
            {
                foreach (double[] ring in gradient.Rings)
                {
                    int count = ring.Length / 2;

                    if (count < 3)
                    {
                        continue;
                    }

                    builder.MoveTo((float)(ring[0] - originX), (float)(ring[1] - originY));

                    for (int k = 1; k < count; k++)
                    {
                        builder.LineTo((float)(ring[2 * k] - originX), (float)(ring[2 * k + 1] - originY));
                    }

                    builder.Close();
                }

                path = builder.Detach();
            }

            return new CachedGradient(originX, originY, path, shader);
        }

        private static bool TryGetAxisAlignedBounds(
            IReadOnlyList<double[]> rings,
            out double minX,
            out double minY,
            out double maxX,
            out double maxY
        )
        {
            minX = minY = maxX = maxY = 0.0;

            if (rings == null || rings.Count != 1)
            {
                return false;
            }

            double[] ring = rings[0];
            int count = ring.Length / 2;

            if (count == 5 && Math.Abs(ring[0] - ring[8]) <= 1E-9 && Math.Abs(ring[1] - ring[9]) <= 1E-9)
            {
                count = 4;
            }

            if (count != 4)
            {
                return false;
            }

            minX = maxX = ring[0];
            minY = maxY = ring[1];
            bool firstHoriz = false;

            for (int i = 0; i < 4; i++)
            {
                double x0 = ring[2 * i];
                double y0 = ring[2 * i + 1];
                int next = (i + 1) & 3;
                double dx = Math.Abs(ring[2 * next] - x0);
                double dy = Math.Abs(ring[2 * next + 1] - y0);
                bool horiz = dy <= 1E-9 && dx > 1E-9;
                bool vert = dx <= 1E-9 && dy > 1E-9;

                if (!horiz && !vert)
                {
                    return false;
                }

                if (i == 0)
                {
                    firstHoriz = horiz;
                }
                else if (horiz != ((i & 1) == 0 ? firstHoriz : !firstHoriz))
                {
                    return false;
                }

                if (x0 < minX)
                {
                    minX = x0;
                }

                if (x0 > maxX)
                {
                    maxX = x0;
                }

                if (y0 < minY)
                {
                    minY = y0;
                }

                if (y0 > maxY)
                {
                    maxY = y0;
                }
            }

            return maxX > minX && maxY > minY;
        }

        private static SKShader CreateLocalGradientShader(
            DisplayGradient2 gradient,
            double cos,
            double sin,
            double vx,
            double vy,
            double spanU,
            double spanV,
            double shift
        )
        {
            switch (gradient.Kind)
            {
                case DisplayGradientKind.Linear:
                {
                    double halfU = 0.5 * spanU;
                    var p0 = new SKPoint((float)(-halfU * cos), (float)(-halfU * sin));
                    var p1 = new SKPoint((float)(halfU * cos), (float)(halfU * sin));

                    if (Math.Abs(shift) < 1E-6)
                    {
                        int count = gradient.StopPositions.Count;
                        var stops = new SKColor[count];
                        var pos = new float[count];

                        for (int i = 0; i < count; i++)
                        {
                            stops[i] = Color(gradient.StopColors[i], 255);
                            pos[i] = gradient.StopPositions[i];
                        }

                        return SKShader.CreateLinearGradient(p0, p1, stops, pos, SKShaderTileMode.Clamp);
                    }
                    else
                    {
                        float midPos = (float)Math.Max(0.05, Math.Min(0.95, 0.5 - 0.2 * shift));
                        var colors = new SKColor[GradientRampSamples];

                        for (int i = 0; i < GradientRampSamples; i++)
                        {
                            float x = GradientRampPositions[i];
                            float t = x <= midPos ? 0.5f * x / midPos : 0.5f + 0.5f * (x - midPos) / (1f - midPos);
                            colors[i] = Color(gradient.EvaluateRgb(t), 255);
                        }

                        return SKShader.CreateLinearGradient(
                            p0,
                            p1,
                            colors,
                            GradientRampPositions,
                            SKShaderTileMode.Clamp
                        );
                    }
                }
                case DisplayGradientKind.Cylinder:
                case DisplayGradientKind.InvCylinder:
                {
                    double halfU = 0.5 * spanU;
                    var p0 = new SKPoint((float)(-halfU * cos), (float)(-halfU * sin));
                    var p1 = new SKPoint((float)(halfU * cos), (float)(halfU * sin));
                    bool inv = gradient.Kind == DisplayGradientKind.InvCylinder;
                    var colors = new SKColor[GradientRampSamples];

                    if (Math.Abs(shift) < 1E-6)
                    {
                        float[] ramp = inv ? InvCylinderRampT : CylinderRampT;

                        for (int i = 0; i < GradientRampSamples; i++)
                        {
                            colors[i] = Color(gradient.EvaluateRgb(ramp[i]), 255);
                        }
                    }
                    else
                    {
                        double peak = Math.Max(0.05, Math.Min(0.95, 0.5 - 0.2 * shift));

                        for (int i = 0; i < GradientRampSamples; i++)
                        {
                            double x = GradientRampPositions[i];
                            double warped = x <= peak ? 0.5 * x / peak : 0.5 + 0.5 * (x - peak) / (1.0 - peak);
                            float v = (float)Math.Sin(Math.PI * warped);
                            float t = inv ? 1f - v : v;
                            colors[i] = Color(gradient.EvaluateRgb(t), 255);
                        }
                    }

                    return SKShader.CreateLinearGradient(p0, p1, colors, GradientRampPositions, SKShaderTileMode.Clamp);
                }
                default:
                {
                    bool inv =
                        gradient.Kind == DisplayGradientKind.InvSpherical
                        || gradient.Kind == DisplayGradientKind.InvHemispherical
                        || gradient.Kind == DisplayGradientKind.InvCurved;
                    float[] ramp = inv ? InvRadialRampT : RadialRampT;
                    var colors = new SKColor[GradientRampSamples];

                    for (int i = 0; i < GradientRampSamples; i++)
                    {
                        colors[i] = Color(gradient.EvaluateRgb(ramp[i]), 255);
                    }

                    double rMax = Math.Max(spanU, spanV) * 0.5;
                    double gx,
                        gy,
                        ru,
                        rv;

                    if (
                        gradient.Kind == DisplayGradientKind.Spherical
                        || gradient.Kind == DisplayGradientKind.InvSpherical
                    )
                    {
                        ru = Math.Max(rMax, 1E-6);
                        rv = ru;
                        gx = (-0.5 * shift * rMax) * cos + (0.5 * shift * rMax) * vx;
                        gy = (-0.5 * shift * rMax) * sin + (0.5 * shift * rMax) * vy;
                    }
                    else if (
                        gradient.Kind == DisplayGradientKind.Hemispherical
                        || gradient.Kind == DisplayGradientKind.InvHemispherical
                    )
                    {
                        ru = Math.Max(2.0 * rMax, 1E-6);
                        rv = ru;
                        gx = (-0.5 * shift * rMax) * cos - rMax * vx;
                        gy = (-0.5 * shift * rMax) * sin - rMax * vy;
                    }
                    else
                    {
                        ru = Math.Max(1.5 * spanU, 1E-6);
                        rv = Math.Max(spanV, 1E-6);
                        gx = (-0.25 * shift * spanU) * cos - (0.5 * spanV) * vx;
                        gy = (-0.25 * shift * spanU) * sin - (0.5 * spanV) * vy;
                    }

                    var local = new SKMatrix(
                        (float)(ru * cos),
                        (float)(rv * vx),
                        (float)gx,
                        (float)(ru * sin),
                        (float)(rv * vy),
                        (float)gy,
                        0f,
                        0f,
                        1f
                    );
                    return SKShader.CreateRadialGradient(
                        new SKPoint(0f, 0f),
                        1f,
                        colors,
                        GradientRampPositions,
                        SKShaderTileMode.Clamp,
                        local
                    );
                }
            }
        }

        private void DrawGradient(
            SKCanvas canvas,
            DisplayGradient2 gradient,
            Affine2 m,
            SKPaint fill,
            CanvasOptions options,
            int background,
            bool isSelected,
            SKColor fallbackColor
        )
        {
            // Blank-erase, ID picking and selection highlight draw solid just like DisplayFill2.
            if (_blankFilter != null || (options.IdOf != null && _plot == null) || isSelected)
            {
                DrawFill(canvas, gradient, m, fill, options, background, gradient.Style.Rgb, isSelected, fallbackColor);
                return;
            }

            CachedGradient cached = GetOrBuildCachedGradient(gradient);

            if (cached == null)
            {
                DrawFill(canvas, gradient, m, fill, options, background, gradient.Style.Rgb, false, fallbackColor);
                return;
            }

            bool isPlot = _plot != null || options.PlotPreview != null;
            byte alpha = _plot != null ? _plot.AlphaFor(gradient) : (byte)255;
            double tx = m.X(cached.OriginX, cached.OriginY);
            double ty = m.Y(cached.OriginX, cached.OriginY);
            var localToCanvas = new SKMatrix(
                (float)m.A,
                (float)m.C,
                (float)tx,
                (float)m.B,
                (float)m.D,
                (float)ty,
                0f,
                0f,
                1f
            );

            SKPaint gradFill = _gradientFill
                ?? (_gradientFill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true });
            gradFill.IsAntialias = fill.IsAntialias;
            gradFill.Color = Color(0xFFFFFF, alpha);
            gradFill.Shader = cached.Shader;

            SKColorFilter fadeFilter = null;

            double gradFade = EffectiveFade(options, gradient);

            if (!isPlot && gradFade > 0.0)
            {
                byte fadeAlpha = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(gradFade * 255.0)));
                fadeFilter = SKColorFilter.CreateBlendMode(Color(background, fadeAlpha), SKBlendMode.SrcOver);
                gradFill.ColorFilter = fadeFilter;
            }

            canvas.Save();

            try
            {
                canvas.Concat(in localToCanvas);

                if (cached.IsRect)
                {
                    canvas.DrawRect(cached.LocalRect, gradFill);
                }
                else
                {
                    canvas.DrawPath(cached.Path, gradFill);
                }
            }
            finally
            {
                if (fadeFilter != null)
                {
                    gradFill.ColorFilter = null;
                    fadeFilter.Dispose();
                }

                canvas.Restore();
            }
        }

        /// <summary>
        /// Gets whether the canvas has a TrueType typeface of a name, as <see cref="CadFonts"/> asks before it replaces a
        /// style's typeface: Arial on Windows, no typeface of a name no font gives.
        /// </summary>
        /// <param name="family">The typeface.</param>
        /// <returns>True where the font manager matches it, or where only its files name it (Calibri Light).</returns>
        public static bool HasFamily(string family)
        {
            // The typeface matched is not disposed: SkiaSharp may hand back the one the canvas keeps for that family.
            return !string.IsNullOrWhiteSpace(family)
                && (
                    SKFontManager.Default.MatchFamily(family.Trim()) != null
                    || FromFamilyFiles.TryGetValue(DrawnFace(family.Trim(), "Arial", false, false), out _)
                );
        }

        /// <summary>
        /// Gets the family the font manager gives a name, as it names it: <c>Malgun Gothic</c> for the localized <c>맑은 고딕</c>;
        /// null where no font gives one.
        /// </summary>
        /// <param name="family">The name, as a style stores it.</param>
        /// <returns>The family, or null.</returns>
        internal static string MatchedFamily(string family)
        {
            // The typeface matched is not disposed, for the reason HasFamily gives.
            return string.IsNullOrWhiteSpace(family)
                ? null
                : SKFontManager.Default.MatchFamily(family.Trim())?.FamilyName;
        }

        /// <summary>
        /// Measures letters as the canvas draws them, for <see cref="CadTrueTypeFonts.MeasureWidth"/>: the width of the letters one
        /// unit high in the family's face, bold or italic, the canvas's own font (Arial) for none.
        /// </summary>
        /// <param name="family">The family, or a font file.</param>
        /// <param name="bold">Whether bold.</param>
        /// <param name="italic">Whether italic.</param>
        /// <param name="text">The letters.</param>
        /// <returns>The width.</returns>
        public static double MeasureWidth(string family, bool bold, bool italic, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0.0;
            }

            SKTypeface face = DrawnFace(family, "Arial", bold, italic);

            // The size the canvas sets letters one unit high at (see DrawLetters), taken 100 times as large. A letter
            // the face lacks is set at the same size, from the face that has it.
            float size = (float)(EmPerHeightOf(face, family) * 100.0);
            SKFont own = MeasuredFontOf(face, size);
            text = CadGlyphFallback.DrawnDot(own, text);

            // Fast path: when every glyph is in the primary face (ASCII, spaces, or supported Unicode), avoid allocating runs.
            if (CadGlyphFallback.FirstMissingGlyph(own, text) < 0)
            {
                return own.MeasureText(text) / 100.0;
            }

            float width = 0f;

            // A letter the face lacks is as wide as the letter drawn from the face that has it (CadGlyphFallback).
            foreach (KeyValuePair<string, SKTypeface> run in CadGlyphFallback.Runs(face, text))
            {
                width += MeasuredFontOf(run.Value, size).MeasureText(run.Key);
            }

            return width / 100.0;
        }

        private static SKFont MeasuredFontOf(SKTypeface face, float size) =>
            MeasuredFonts.TryGetValue((face, size), out SKFont font)
                ? font
                : MeasuredFonts.GetOrAdd((face, size), key => new SKFont(key.Item1, key.Item2));

        /// <summary>
        /// The face of a name in a look, one for all the program: for the measure, the stamp and the bounds of the
        /// bands, which keep no faces of their own. Not to be disposed.
        /// </summary>
        internal static SKTypeface DrawnFace(string name, string fallback, bool bold, bool italic)
        {
            var key = new FaceKey(name, fallback, (byte)((bold ? 1 : 0) | (italic ? 2 : 0)));

            return Measured.TryGetValue(key, out SKTypeface face)
                ? face
                : Measured.GetOrAdd(key, ResolveFace(name, fallback, bold, italic));
        }

        /// <summary>The em the canvas draws a name at, for <see cref="CadTextInk.CanvasEm"/>.</summary>
        internal static double DrawnEm(string name, bool bold, bool italic) =>
            EmPerHeightOf(DrawnFace(name, "Arial", bold, italic), name);

        /// <summary>
        /// The size TrueType letters are set at, as AutoCAD 2021 sets it: the em, in heights of the text, that puts the
        /// top of the capital A of the face drawn at the height, 2048 / 1466 = 1.397 for Arial. Read once from the
        /// face's own tables, so it is the em of whatever face a name gave (and no scan of the font folders is waited
        /// for). Under an SHX font's name the canvas's face keeps <see cref="CadTextInk.UnreadEmPerHeight"/>, as does a
        /// face with no TrueType outlines.
        /// </summary>
        internal static double EmPerHeightOf(SKTypeface face, string name)
        {
            if (name != null && name.EndsWith(".shx", StringComparison.OrdinalIgnoreCase))
            {
                return CadTextInk.UnreadEmPerHeight;
            }

            if (!ReferenceEquals(face, _lastFace))
            {
                _lastEm = Ems.GetValue(face, ReadEm).Value;
                _lastFace = face;
            }

            return _lastEm;
        }

        /// <summary>The em of a face: its units per em over the <c>yMax</c> of its glyph of A (a symbol font's A at
        /// U+F041).</summary>
        private static StrongBox<double> ReadEm(SKTypeface face)
        {
            var em = new StrongBox<double>(CadTextInk.UnreadEmPerHeight);
            int glyph;

            using (var font = new SKFont(face))
            {
                glyph = font.GetGlyph('A');
                glyph = glyph != 0 ? glyph : font.GetGlyph(0xF041);
            }

            // head: unitsPerEm at 18, the width of loca's entries at 50. A glyph's yMax is 8 bytes into it.
            if (
                glyph == 0
                || !(TableNumber(face, "head", 18, 2) is long units)
                || !(TableNumber(face, "head", 50, 2) is long longOffsets)
            )
            {
                return em;
            }

            int width = longOffsets == 0 ? 2 : 4;

            if (
                TableNumber(face, "loca", glyph * width, width) is long start
                && TableNumber(face, "loca", (glyph + 1) * width, width) is long end
                && end > start
                && TableNumber(face, "glyf", (int)(start * (longOffsets == 0 ? 2 : 1)) + 8, 2) is long top
                && top > 0
                && top < 0x8000
            )
            {
                em.Value = units / (double)top;
            }

            return em;
        }

        /// <summary>An unsigned big-endian number of a table of a face, null where the face has no such
        /// bytes.</summary>
        private static long? TableNumber(SKTypeface face, string table, int offset, int length)
        {
            uint tag = ((uint)table[0] << 24) | ((uint)table[1] << 16) | ((uint)table[2] << 8) | table[3];
            var bytes = new byte[length];
            GCHandle pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);

            try
            {
                if (offset < 0 || !face.TryGetTableData(tag, offset, length, pinned.AddrOfPinnedObject()))
                {
                    return null;
                }
            }
            finally
            {
                pinned.Free();
            }

            long value = 0;

            foreach (byte b in bytes)
            {
                value = (value << 8) | b;
            }

            return value;
        }

        private static SKTypeface ResolveFace(string name, string fallback, bool bold, bool italic)
        {
            string fallbackFamily = string.IsNullOrWhiteSpace(fallback) ? "Arial" : fallback.Trim();
            var style = new SKFontStyle(
                bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
                SKFontStyleWidth.Normal,
                italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright
            );

            SKTypeface FallbackFace() =>
                SKFontManager.Default.MatchFamily(fallbackFamily, style)
                ?? SKTypeface.FromFamilyName(fallbackFamily)
                ?? SKTypeface.Default;

            string trimmed = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            string extension = CadTrueTypeFonts.SafeExtension(trimmed);

            if (trimmed == null || extension == ".shx")
            {
                return FallbackFace();
            }

            if (CadTrueTypeFonts.IsTrueTypeExtension(extension))
            {
                string path = CadTrueTypeFonts.FaceFileOf(trimmed, bold, italic, out int index);
                SKTypeface fromFile = path != null ? SKTypeface.FromFile(path, index) : null;

                if (fromFile != null)
                {
                    // The file is restyled only where a look is asked that it has not: seguisb.ttf, bolder than a style
                    // that asks for no bold, is drawn as it is, not as its family's regular face.
                    if ((bold && !fromFile.IsBold) || (italic && !fromFile.IsItalic))
                    {
                        SKTypeface styled = SKFontManager.Default.MatchFamily(fromFile.FamilyName, style);

                        if (styled != null)
                        {
                            fromFile.Dispose();
                            return styled;
                        }
                    }

                    return fromFile;
                }

                string stem = CadTrueTypeFonts.SafeFileNameWithoutExtension(trimmed);
                SKTypeface matched = string.IsNullOrEmpty(stem) ? null : SKFontManager.Default.MatchFamily(stem, style);
                return matched ?? FallbackFace();
            }

            return SKFontManager.Default.MatchFamily(trimmed, style)
                ?? FaceOfFamilyFile(trimmed, bold, italic, style)
                ?? FallbackFace();
        }

        /// <summary>
        /// The face of a family only the files name, which the font manager does not match: <c>Calibri Light</c>,
        /// <c>Franklin Gothic Medium</c>, <c>Segoe UI Black</c>. Its file of the look asked, else its regular one,
        /// restyled as the file of a style is where bold or italic is asked and the file is not.
        /// </summary>
        private static SKTypeface FaceOfFamilyFile(string family, bool bold, bool italic, SKFontStyle style)
        {
            string path = CadTrueTypeFonts.FaceFileOf(family, bold, italic, out int index);
            SKTypeface face = path == null ? null : SKTypeface.FromFile(path, index);

            if (face == null)
            {
                return null;
            }

            if ((bold && !face.IsBold) || (italic && !face.IsItalic))
            {
                SKTypeface styled = SKFontManager.Default.MatchFamily(face.FamilyName, style);

                if (styled != null)
                {
                    face.Dispose();
                    face = styled;
                }
            }

            FromFamilyFiles.GetValue(face, _ => new object());
            return face;
        }

        /// <summary>The typeface a display text is drawn in (shared by on-screen display, previews, raster and PDF): its font face styled bold or italic where asked.</summary>
        private SKTypeface TypefaceOf(DisplayText2 text, CanvasOptions options)
        {
            SKTypeface regular = Face(text.FontName, options.FontName);

            if (!text.IsBold && !text.IsItalic)
            {
                return regular;
            }

            // A family only its files name has its looks by its files too, not by the family the regular file says it
            // is of.
            return FromFamilyFiles.TryGetValue(regular, out _)
                ? DrawnFace(text.FontName, options.FontName, text.IsBold, text.IsItalic)
                : Styled(regular, text.IsBold, text.IsItalic);
        }

        /// <summary>The bold or italic face of a typeface's family, the typeface itself where the family has none; every lookup is cached in <see cref="_faces"/>.</summary>
        private SKTypeface Styled(SKTypeface regular, bool bold, bool italic)
        {
            if (regular.IsBold == bold && regular.IsItalic == italic)
            {
                return regular;
            }

            byte flags = (byte)(4 | (bold ? 1 : 0) | (italic ? 2 : 0));
            var key = new FaceKey(regular.FamilyName, string.Empty, flags);

            if (!_faces.TryGetValue(key, out SKTypeface face))
            {
                face = SKFontManager.Default.MatchFamily(
                    regular.FamilyName,
                    new SKFontStyle(
                        bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
                        SKFontStyleWidth.Normal,
                        italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright
                    )
                ) ?? regular;
                _faces[key] = face;
            }

            return face;
        }

        /// <summary>
        /// The typeface of a text: the family a TrueType style names; the file a style names, at its full path or in the Fonts
        /// folders of Windows and the user (<see cref="CadTrueTypeFonts.PathOf"/>), else the family of its name; the canvas's
        /// own for an SHX font not drawn by its strokes, and for none.
        /// </summary>
        private SKTypeface Face(string name, string fallback)
        {
            var key = new FaceKey(name, fallback, 0);

            if (!_faces.TryGetValue(key, out SKTypeface face))
            {
                face = ResolveFace(name, fallback, false, false);
                _faces[key] = face;
            }

            return face;
        }

        private SKFont FontFor(SKTypeface face, float size, float scaleX, float skewX, SKFontEdging edging)
        {
            if (!_fonts.TryGetValue(face, out KeptFont kept))
            {
                kept = new KeptFont(face);
                _fonts[face] = kept;
            }

            SKFont font = kept.Font;

            if (kept.Size != size)
            {
                font.Size = size;
                kept.Size = size;
            }

            if (kept.ScaleX != scaleX)
            {
                font.ScaleX = scaleX;
                kept.ScaleX = scaleX;
            }

            if (kept.SkewX != skewX)
            {
                font.SkewX = skewX;
                kept.SkewX = skewX;
            }

            if (kept.Edging != edging)
            {
                font.Edging = edging;
                kept.Edging = edging;
            }

            return font;
        }

        private static double[] TextCorners(DisplayText2 text)
        {
            double cos = Math.Cos(text.Rotation);
            double sin = Math.Sin(text.Rotation);

            if (text.Parts != null)
            {
                double ox = text.X;
                double oy = text.Y;
                double minU = double.MaxValue,
                    minV = double.MaxValue,
                    maxU = double.MinValue,
                    maxV = double.MinValue;
                bool any = false;

                void Project(double wx, double wy)
                {
                    double dx = wx - ox;
                    double dy = wy - oy;
                    double u = dx * cos + dy * sin;
                    double v = -dx * sin + dy * cos;

                    if (u < minU)
                    {
                        minU = u;
                    }

                    if (u > maxU)
                    {
                        maxU = u;
                    }

                    if (v < minV)
                    {
                        minV = v;
                    }

                    if (v > maxV)
                    {
                        maxV = v;
                    }

                    any = true;
                }

                void ProjectPoints(IReadOnlyList<double> pts)
                {
                    for (int i = 0; i + 1 < pts.Count; i += 2)
                    {
                        Project(pts[i], pts[i + 1]);
                    }
                }

                foreach (DisplayItem2 part in text.Parts)
                {
                    if (part is DisplayText2 run)
                    {
                        ProjectPoints(TextCorners(run));
                    }
                    else if (part is DisplayPolyline2 chain)
                    {
                        ProjectPoints(chain.Xy);
                    }
                    else if (part is DisplayFill2 area)
                    {
                        foreach (double[] ring in area.Rings)
                        {
                            ProjectPoints(ring);
                        }
                    }
                    else if (!part.Bounds.IsEmpty)
                    {
                        ProjectPoints(Frame(part.Bounds));
                    }
                }

                if (!any)
                {
                    return Frame(text.Bounds);
                }

                return new[]
                {
                    ox + minU * cos - minV * sin,
                    oy + minU * sin + minV * cos,
                    ox + maxU * cos - minV * sin,
                    oy + maxU * sin + minV * cos,
                    ox + maxU * cos - maxV * sin,
                    oy + maxU * sin + maxV * cos,
                    ox + minU * cos - maxV * sin,
                    oy + minU * sin + maxV * cos,
                };
            }

            text.GetFrame(out double x0, out double y0, out double x1, out double y1);
            return new[]
            {
                text.X + x0 * cos - y0 * sin,
                text.Y + x0 * sin + y0 * cos,
                text.X + x1 * cos - y0 * sin,
                text.Y + x1 * sin + y0 * cos,
                text.X + x1 * cos - y1 * sin,
                text.Y + x1 * sin + y1 * cos,
                text.X + x0 * cos - y1 * sin,
                text.Y + x0 * sin + y1 * cos,
            };
        }

        /// <summary>
        /// The grey ground behind the words of a field (FIELDDISPLAY 1): the box of the text, a light grey that lets the drawing show
        /// through; never plotted, and omitted during <see cref="RenderFaded"/> so it neither brightens nor erases objects behind it.
        /// </summary>
        private void DrawFieldGround(SKCanvas canvas, DisplayText2 text, Affine2 m)
        {
            if (!text.IsField || _plot != null || _fading)
            {
                return;
            }

            double[] corners = TextCorners(text);

            using (var builder = new SKPathBuilder())
            {
                builder.MoveTo((float)m.X(corners[0], corners[1]), (float)m.Y(corners[0], corners[1]));

                for (int i = 2; i + 1 < corners.Length; i += 2)
                {
                    builder.LineTo((float)m.X(corners[i], corners[i + 1]), (float)m.Y(corners[i], corners[i + 1]));
                }

                builder.Close();

                using (SKPath path = builder.Detach())
                using (
                    var ground = new SKPaint
                    {
                        Style = SKPaintStyle.Fill,
                        Color = new SKColor(150, 150, 150, 70),
                        IsAntialias = true,
                    }
                )
                    canvas.DrawPath(path, ground);
            }
        }

        /// <summary>
        /// A text shown as its box (QTEXTMODE 1): the rectangle that holds its lines, turned with the text; for an MTEXT, the
        /// rotated rectangle of its parts.
        /// </summary>
        private static void DrawQuickText(SKCanvas canvas, DisplayText2 text, Affine2 m, SKPaint stroke)
        {
            double[] corners = TextCorners(text);
            stroke.PathEffect = null;

            using (var builder = new SKPathBuilder())
            {
                builder.MoveTo((float)m.X(corners[0], corners[1]), (float)m.Y(corners[0], corners[1]));

                for (int i = 2; i < 8; i += 2)
                {
                    builder.LineTo((float)m.X(corners[i], corners[i + 1]), (float)m.Y(corners[i], corners[i + 1]));
                }

                builder.LineTo((float)m.X(corners[0], corners[1]), (float)m.Y(corners[0], corners[1]));

                using (SKPath path = builder.Detach())
                    canvas.DrawPath(path, stroke);
            }
        }

        /// <summary>
        /// A text too small to read as the bars AutoCAD draws it as: for each of its lines the rectangle that holds it, turned
        /// with the text, filled with its colour and never under a pixel each way, so that a line 0.6 pixels high is still one
        /// pixel of its colour. A line is as wide as the text is wide in proportion to its letters (the longest line takes the
        /// text's own width, the others their share of it), so a paragraph is ragged on the right and has a gap between its lines
        /// where AutoCAD leaves one. A line of spaces alone has no bar.
        /// </summary>
        private static void DrawTextBar(
            SKCanvas canvas,
            DisplayText2 text,
            Affine2 m,
            double zoom,
            SKPaint fill,
            SKColor color
        )
        {
            string words = text.Text;

            if (string.IsNullOrWhiteSpace(words))
            {
                return;
            }

            text.GetFrame(out double x0, out double y0, out double x1, out double y1);
            fill.Color = color;
            double cos = Math.Cos(text.Rotation);
            double sin = Math.Sin(text.Rotation);

            if (words.IndexOf('\n') < 0 || text.IsVertical)
            {
                Bar(canvas, m, text.X, text.Y, cos, sin, zoom, x0, y0, x1, y1, fill);
                return;
            }

            // The longest line is the text's own width; the lines are stepped down as the letters are (1.25 of the height).
            int longest = 0;
            int lines = 0;

            for (int start = 0; start <= words.Length; lines++)
            {
                int end = words.IndexOf('\n', start);
                end = end < 0 ? words.Length : end;
                longest = Math.Max(longest, end - start);
                start = end + 1;
            }

            double step = 1.25 * text.Height;
            double lineHeight = (y1 - y0) - (lines - 1) * step;
            double width = x1 - x0;
            double centre = (x0 + x1) / 2.0;

            // Which edge of the frame the lines hang from: the left of the point for a left-aligned text, the right of it for a
            // right-aligned one, the other way round where the text is backwards.
            int anchor =
                text.Horizontal == 1 ? 1
                : (text.Horizontal == 0) != text.IsBackward ? 0
                : 2;

            for (int i = 0, start = 0; i < lines; i++)
            {
                int end = words.IndexOf('\n', start);
                end = end < 0 ? words.Length : end;

                if (!IsBlank(words, start, end))
                {
                    double w = width * (end - start) / longest;
                    double left =
                        anchor == 0 ? x0
                        : anchor == 2 ? x1 - w
                        : centre - w / 2.0;
                    double top = y1 - i * step;
                    Bar(canvas, m, text.X, text.Y, cos, sin, zoom, left, top - lineHeight, left + w, top, fill);
                }

                start = end + 1;
            }
        }

        /// <summary>Whether the letters of a line, from <paramref name="from"/> up to <paramref name="to"/>, are all spaces.</summary>
        private static bool IsBlank(string text, int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                if (!char.IsWhiteSpace(text[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// A rectangle of a text's frame filled, grown about its middle to a pixel each way where it is less, from its corners
        /// through the text's place and turn and the view: a rectangle where the text lies along a pixel row, as nearly all do,
        /// else the four corners as a path.
        /// </summary>
        private static void Bar(
            SKCanvas canvas,
            Affine2 m,
            double ox,
            double oy,
            double cos,
            double sin,
            double zoom,
            double x0,
            double y0,
            double x1,
            double y1,
            SKPaint fill
        )
        {
            double least = 1.0 / zoom;

            if (x1 - x0 < least)
            {
                double middle = (x0 + x1) / 2.0;
                x0 = middle - least / 2.0;
                x1 = middle + least / 2.0;
            }

            if (y1 - y0 < least)
            {
                double middle = (y0 + y1) / 2.0;
                y0 = middle - least / 2.0;
                y1 = middle + least / 2.0;
            }

            Corner(m, ox, oy, cos, sin, x0, y0, out float ax, out float ay);
            Corner(m, ox, oy, cos, sin, x1, y0, out float bx, out float by);
            Corner(m, ox, oy, cos, sin, x1, y1, out float cx, out float cy);
            Corner(m, ox, oy, cos, sin, x0, y1, out float dx, out float dy);

            if (ax == dx && bx == cx && ay == by && cy == dy)
            {
                float left = Math.Min(ax, bx);
                float top = Math.Min(ay, cy);
                canvas.DrawRect(left, top, Math.Max(ax, bx) - left, Math.Max(ay, cy) - top, fill);
                return;
            }

            SKPath path = _chainPath ?? (_chainPath = new SKPath());
            SKPoint[] points = EnsureChainPoints(4);
            points[0] = new SKPoint(ax, ay);
            points[1] = new SKPoint(bx, by);
            points[2] = new SKPoint(cx, cy);
            points[3] = new SKPoint(dx, dy);
#pragma warning disable CS0618 // Rewind and AddPoly of SKPath, for SKPathBuilder: see ChainPath.
            path.Rewind();
            path.AddPoly(new ReadOnlySpan<SKPoint>(points, 0, 4), true);
#pragma warning restore CS0618
            canvas.DrawPath(path, fill);
        }

        /// <summary>A point of a text's own frame on the canvas: turned about the text's place, then through the view.</summary>
        private static void Corner(
            Affine2 m,
            double ox,
            double oy,
            double cos,
            double sin,
            double x,
            double y,
            out float px,
            out float py
        )
        {
            double wx = ox + x * cos - y * sin;
            double wy = oy + x * sin + y * cos;
            px = (float)m.X(wx, wy);
            py = (float)m.Y(wx, wy);
        }

        private static float SafeSkewX(double oblique)
        {
            if (!CadRender.IsFinite(oblique))
            {
                return 0f;
            }

            double clamped = Math.Max(-MostOblique, Math.Min(MostOblique, oblique));
            return (float)-Math.Tan(clamped);
        }

        private void DrawText(
            SKCanvas canvas,
            DisplayText2 text,
            Affine2 m,
            double zoom,
            SKPaint stroke,
            SKPaint fill,
            SKColor color,
            CanvasOptions options,
            int background,
            DashCache dashCache
        )
        {
            double heightPx = text.Height * zoom;
            double threshold = options.EffectiveSmallTextPixels(
                options.SmallTextAsBars ? BarTextPixels : LeastTextPixels
            );

            if (_plot == null && !options.SmallTextAsBars && heightPx < threshold)
            {
                return;
            }

            if (options.IdOf == null)
            {
                DrawFieldGround(canvas, text, m);
            }

            if (_plot == null && options.SmallTextAsBars && heightPx < threshold)
            {
                DrawTextBar(canvas, text, m, zoom, fill, color);
                return;
            }

            if (text.Strokes != null)
            {
                // The letters of an SHX font as their strokes, of the text's line weight, never dashed, as AutoCAD draws them;
                // on screen their ends and corners are rounded where the line is wide enough to show it, while a plot keeps
                // the plot style's end and join styles already set on stroke.
                dashCache.Clear();
                stroke.PathEffect = null;

                if (_plot == null)
                {
                    bool wide = stroke.StrokeWidth > 1.5f;
                    stroke.StrokeCap = wide ? SKStrokeCap.Round : SKStrokeCap.Butt;
                    stroke.StrokeJoin = wide ? SKStrokeJoin.Round : SKStrokeJoin.Miter;
                }

                SKPath path = _chainPath ?? (_chainPath = new SKPath());
#pragma warning disable CS0618 // Rewind/MoveTo/AddPoly on kept SKPath: see ChainPath.
                path.Rewind();

                for (int s = 0; s < text.Strokes.Count; s++)
                {
                    double[] xy = text.Strokes[s];

                    if (xy == null || xy.Length < 2)
                    {
                        continue;
                    }

                    int count = xy.Length / 2;

                    if (count == 1)
                    {
                        path.MoveTo((float)m.X(xy[0], xy[1]), (float)m.Y(xy[0], xy[1]));
                        continue;
                    }

                    SKPoint[] points = EnsureChainPoints(count);

                    for (int i = 0; i < count; i++)
                    {
                        points[i] = new SKPoint(
                            (float)m.X(xy[2 * i], xy[2 * i + 1]),
                            (float)m.Y(xy[2 * i], xy[2 * i + 1])
                        );
                    }

                    path.AddPoly(new ReadOnlySpan<SKPoint>(points, 0, count), false);
                }
#pragma warning restore CS0618

                canvas.DrawPath(path, stroke);

                if (_plot == null)
                {
                    stroke.StrokeCap = SKStrokeCap.Butt;
                    stroke.StrokeJoin = SKStrokeJoin.Miter;
                }

                if (_plot != null && _plot.ShxText)
                {
                    // PDFSHX: the words again in the canvas's own font, 1 part in 255 opaque, which a PDF writer still writes (an
                    // opacity of nought it leaves out) and no eye sees on a sheet; a reader's search finds them over the strokes.
                    DrawLetters(canvas, text, m, heightPx, fill, color.WithAlpha(1), options);
                }

                return;
            }

            DrawLetters(canvas, text, m, heightPx, fill, color, options);
        }

        /// <summary>The letters of a text in a font of the canvas, from its place, turn, height, width factor, slant and alignment.</summary>
        private void DrawLetters(
            SKCanvas canvas,
            DisplayText2 text,
            Affine2 m,
            double heightPx,
            SKPaint fill,
            SKColor color,
            CanvasOptions options
        )
        {
            double cos = Math.Cos(text.Rotation);
            double sin = Math.Sin(text.Rotation);
            double angle = Math.Atan2(m.B * cos + m.D * sin, m.A * cos + m.C * sin);
            float px = (float)m.X(text.X, text.Y);
            float py = (float)m.Y(text.X, text.Y);

            SKTypeface typeface = TypefaceOf(text, options);
            float fontSize = (float)(heightPx * EmPerHeightOf(typeface, text.FontName ?? options.FontName));
            float scaleX = (float)text.WidthFactor;
            float skewX = SafeSkewX(text.Oblique);
            SKFontEdging edging = fill.IsAntialias ? DefaultFontEdging : SKFontEdging.Alias;
            SKFont font = FontFor(typeface, fontSize, scaleX, skewX, edging);

            fill.Color = color;
            string raw = text.Text;
            bool multiLine = raw.IndexOf('\n') >= 0;
            string[] lines = multiLine ? raw.Split('\n') : null;
            int n = multiLine ? lines.Length : 1;
            double lineStep = heightPx * 1.25;
            double top = heightPx;
            double bottom = -(n - 1) * lineStep;
            double shift =
                text.Vertical == 0 ? 0.0
                : text.Vertical == 1 ? -bottom
                : text.Vertical == 2 ? -(top + bottom) / 2.0
                : -top;
            int horizontal = text.Horizontal;

            canvas.Save();

            try
            {
                canvas.Translate(px, py);
                canvas.RotateRadians((float)angle);

                if (text.IsBackward)
                {
                    canvas.Scale(-1f, 1f);
                }

                for (int i = 0; i < n; i++)
                {
                    string line = CadGlyphFallback.DrawnDot(font, multiLine ? lines[i] : raw);
                    float y = (float)(-shift + i * lineStep);

                    if (CadGlyphFallback.TrySingleFace(font, typeface, line, _fallbackRuns, _fallbackBuffer))
                    {
                        float x = 0f;

                        if (horizontal != 0)
                        {
                            float w = font.MeasureText(line);
                            x = horizontal == 1 ? -w / 2f : -w;
                        }

                        canvas.DrawText(line, x, y, SKTextAlign.Left, font, fill);
                        continue;
                    }

                    int runCount = _fallbackRuns.Count;

                    if (_fallbackFonts.Length < runCount)
                    {
                        _fallbackFonts = new SKFont[runCount];
                        _fallbackWidths = new float[runCount];
                    }

                    float width = 0f;

                    for (int r = 0; r < runCount; r++)
                    {
                        SKTypeface runFace = _fallbackRuns[r].Value;
                        SKFont runFont = ReferenceEquals(runFace, typeface)
                            ? font
                            : FontFor(runFace, fontSize, scaleX, skewX, edging);
                        _fallbackFonts[r] = runFont;

                        // Left-aligned single run needs no measurement; left-aligned multi-run skips measuring the last run.
                        if (horizontal != 0 || r + 1 < runCount)
                        {
                            float w = runFont.MeasureText(_fallbackRuns[r].Key);
                            _fallbackWidths[r] = w;
                            width += w;
                        }
                    }

                    float rx =
                        horizontal == 0 ? 0f
                        : horizontal == 1 ? -width / 2f
                        : -width;

                    for (int r = 0; r < runCount; r++)
                    {
                        canvas.DrawText(_fallbackRuns[r].Key, rx, y, SKTextAlign.Left, _fallbackFonts[r], fill);

                        if (r + 1 < runCount)
                        {
                            rx += _fallbackWidths[r];
                        }
                    }
                }
            }
            finally
            {
                canvas.Restore();
            }
        }

        /// <summary>
        /// The letters of a text in a font of the canvas as the closed outlines they are filled by, in drawing units, laid out
        /// as <see cref="DrawLetters"/> lays them out (place, turn, height, width factor, slant, alignment, lines, the faces a
        /// missing letter falls back to): a command's preview draws its words with them, as the finished text is drawn. The
        /// curves of a letter are cut into 8 chords each.
        /// </summary>
        /// <param name="text">The text, in a font of the canvas.</param>
        /// <param name="options">The canvas's options, which name the font a style names none of.</param>
        /// <returns>The outlines, each a run of X and Y.</returns>
        internal IReadOnlyList<double[]> LetterRings(DisplayText2 text, CanvasOptions options)
        {
            var rings = new List<double[]>();
            double height = text.Height;

            if (!CadRender.IsFinite(height) || !(height > 0.0))
            {
                return rings;
            }

            double cos = Math.Cos(text.Rotation);
            double sin = Math.Sin(text.Rotation);
            SKTypeface typeface = TypefaceOf(text, options);
            string[] lines = text.Text.Split('\n');
            int n = lines.Length;
            double lineStep = height * 1.25;
            double bottom = -(n - 1) * lineStep;
            double shift =
                text.Vertical == 0 ? 0.0
                : text.Vertical == 1 ? -bottom
                : text.Vertical == 2 ? -(height + bottom) / 2.0
                : -height;
            var fonts = new Dictionary<SKTypeface, SKFont>();
            float skewX = SafeSkewX(text.Oblique);
            float fontSize = (float)(height * EmPerHeightOf(typeface, text.FontName ?? options.FontName));

            try
            {
                for (int i = 0; i < n; i++)
                {
                    List<KeyValuePair<string, SKTypeface>> runs = CadGlyphFallback.Runs(typeface, lines[i]);
                    var drawn = new SKFont[runs.Count];
                    float width = 0f;

                    for (int r = 0; r < runs.Count; r++)
                    {
                        if (!fonts.TryGetValue(runs[r].Value, out drawn[r]))
                        {
                            drawn[r] = new SKFont(runs[r].Value, fontSize)
                            {
                                ScaleX = (float)text.WidthFactor,
                                SkewX = skewX,
                            };
                            fonts[runs[r].Value] = drawn[r];
                        }

                        width += drawn[r].MeasureText(runs[r].Key);
                    }

                    float x =
                        text.Horizontal == 0 ? 0f
                        : text.Horizontal == 1 ? -width / 2f
                        : -width;
                    float y = (float)(-shift + i * lineStep);

                    for (int r = 0; r < runs.Count; r++)
                    {
                        using (SKPath letters = drawn[r].GetTextPath(runs[r].Key, new SKPoint(x, y)))
                        using (SKPath.RawIterator walk = letters.CreateRawIterator())
                        {
                            var points = new SKPoint[4];
                            var ring = new List<double>();
                            SKPoint last = default(SKPoint);
                            SKPathVerb verb;

                            while ((verb = walk.Next(points)) != SKPathVerb.Done)
                            {
                                if (verb == SKPathVerb.Move)
                                {
                                    Close(rings, ring);
                                    last = points[0];
                                    Add(ring, last, text, cos, sin);
                                }
                                else if (verb == SKPathVerb.Line)
                                {
                                    last = points[1];
                                    Add(ring, last, text, cos, sin);
                                }
                                else if (verb == SKPathVerb.Quad || verb == SKPathVerb.Conic)
                                {
                                    for (int k = 1; k <= 8; k++)
                                    {
                                        float t = k / 8f;
                                        float u = 1f - t;
                                        Add(
                                            ring,
                                            new SKPoint(
                                                u * u * last.X + 2f * u * t * points[1].X + t * t * points[2].X,
                                                u * u * last.Y + 2f * u * t * points[1].Y + t * t * points[2].Y
                                            ),
                                            text,
                                            cos,
                                            sin
                                        );
                                    }

                                    last = points[2];
                                }
                                else if (verb == SKPathVerb.Cubic)
                                {
                                    for (int k = 1; k <= 8; k++)
                                    {
                                        float t = k / 8f;
                                        float u = 1f - t;
                                        Add(
                                            ring,
                                            new SKPoint(
                                                u * u * u * last.X
                                                    + 3f * u * u * t * points[1].X
                                                    + 3f * u * t * t * points[2].X
                                                    + t * t * t * points[3].X,
                                                u * u * u * last.Y
                                                    + 3f * u * u * t * points[1].Y
                                                    + 3f * u * t * t * points[2].Y
                                                    + t * t * t * points[3].Y
                                            ),
                                            text,
                                            cos,
                                            sin
                                        );
                                    }

                                    last = points[3];
                                }
                            }

                            Close(rings, ring);
                        }

                        x += drawn[r].MeasureText(runs[r].Key);
                    }
                }
            }
            finally
            {
                foreach (SKFont font in fonts.Values)
                {
                    font.Dispose();
                }
            }

            return rings;
        }

        /// <summary>A point of a letter, in the text's own frame (Y down, as the canvas draws it), added to a ring in drawing units.</summary>
        private static void Add(List<double> ring, SKPoint p, DisplayText2 text, double cos, double sin)
        {
            double lx = text.IsBackward ? -p.X : p.X;
            ring.Add(text.X + lx * cos + p.Y * sin);
            ring.Add(text.Y + lx * sin - p.Y * cos);
        }

        /// <summary>Ends the ring being walked: kept where it has three points at least, and emptied.</summary>
        private static void Close(List<double[]> rings, List<double> ring)
        {
            if (ring.Count >= 6)
            {
                rings.Add(ring.ToArray());
            }

            ring.Clear();
        }

        /// <summary>The words of the complex linetypes of a viewport's model space set for its factor, made once for each factor (null for none).</summary>
        private DisplayList2 LinetypeTextsOf(CadDocument document, DisplayViewport2 viewport, double factor) =>
            ViewportDashes.LinetypeTextsOf(
                document,
                viewport,
                factor,
                _plot != null,
                _plot != null && _plot.PlotTransparency
            );

        private void DrawViewport(
            SKCanvas canvas,
            CadDocument document,
            DisplayViewport2 viewport,
            Affine2 m,
            CanvasOptions options,
            SKPaint stroke,
            int background,
            bool isSelected,
            bool isHover
        )
        {
            double zoom = m.Scale;

            if (!(zoom > 0.0) || double.IsInfinity(zoom))
            {
                return;
            }

            bool axisAligned = IsAxisAligned(m);
            SKRect rect = axisAligned ? ScreenRect(viewport.Bounds, m) : default;
            int paperBackground = options.Paper;

            if (ViewportHasModel(viewport))
            {
                Affine2 inner = viewport.ModelToPaper.Then(m);
                double previousDashZoomFactor = _dashZoomFactor;
                CadPlotStyleResolver styles = _plot?.Resolver ?? options.PlotPreview;
                _viewportDepth++;
                canvas.Save();

                try
                {
                    // A layer plots here in the plot style the viewport overrides it with, where it does (VPLAYER PStyle).
                    if (styles != null)
                    {
                        styles.Viewport = viewport.Handle;
                    }

                    // PSLTSCALE = 1 scales model-space linetypes inside this viewport to paper units (1 / viewport.Scale);
                    // MSLTSCALE only applies in Model Space, so divide out any factor baked into the shared model list.
                    _dashZoomFactor = ViewportDashes.FactorOf(viewport);
                    // A viewport clipped by an entity shows model space through the entity's outline, arcs kept to a tenth of a pixel.
                    ClipViewport(canvas, viewport, m, zoom, axisAligned, 0f, options.IdOf == null);

                    SKRect localClip = canvas.LocalClipBounds;

                    if (!localClip.IsEmpty)
                    {
                        DisplayBox visible = viewport.ModelReach;
                        SKRectI? clipRows = null;

                        if (
                            _plot == null
                            && Math.Abs(localClip.Left) < 1e7f
                            && Math.Abs(localClip.Top) < 1e7f
                            && Math.Abs(localClip.Right) < 1e7f
                            && Math.Abs(localClip.Bottom) < 1e7f
                        )
                        {
                            clipRows = SKRectI.Ceiling(localClip);
                        }

                        DrawList(
                            canvas,
                            document,
                            document?.ModelSpace,
                            viewport.Model,
                            inner,
                            visible,
                            options,
                            null,
                            null,
                            null,
                            null,
                            viewport.FrozenLayers,
                            paperBackground,
                            clipRows
                        );

                        // The words of the complex linetypes, which the list set where its patterns were laid out, are set again at the
                        // places the viewport's layout gives them, after the shapes.
                        if (!DashesLaidOut)
                        {
                            DisplayList2 words = LinetypeTextsOf(document, viewport, _dashZoomFactor);

                            if (words != null)
                            {
                                DrawList(
                                    canvas,
                                    document,
                                    document?.ModelSpace,
                                    words,
                                    inner,
                                    visible,
                                    options,
                                    null,
                                    null,
                                    null,
                                    null,
                                    viewport.FrozenLayers,
                                    paperBackground,
                                    clipRows
                                );
                            }
                        }
                    }
                }
                finally
                {
                    _dashZoomFactor = previousDashZoomFactor;

                    if (styles != null)
                    {
                        styles.Viewport = null;
                    }

                    _viewportDepth--;
                    canvas.Restore();
                }
            }

            if (options.IdOf != null)
            {
                return;
            }

            bool previewing =
                isHover && !isSelected && _plot == null && options.PlotPreview == null && options.IdOf == null;

            // The border of a clipped viewport is its boundary entity, which the drawing draws as itself; only a selected
            // or previewed viewport outlines the boundary here (not during RenderFaded blanking, where erasing it would
            // wipe out a non-faded boundary entity).
            if (viewport.Clip != null)
            {
                if (_blankFilter == null && (isSelected || previewing))
                {
                    stroke.Color = isSelected
                        ? Color(options.SelectionColor, 255)
                        : ColorOf(viewport, options, false, true, paperBackground);
                    stroke.StrokeWidth = Math.Max(stroke.StrokeWidth, options.SelectedLineWidth);
                    canvas.DrawPath(RingsPath(viewport.Clip.FlattenAll(OutlineTolerance / zoom), m), stroke);
                }

                return;
            }

            CadPlotStyleResolver framed = _plot?.Resolver ?? options.PlotPreview;

            // A frame on a layer whose Plot is off is not on paper.
            if (framed != null && viewport.IsFrameNotPlotted)
            {
                return;
            }

            // Use the viewport entity's resolved colour, plot style and lineweight already set on stroke by DrawWhole;
            // on a plot AutoCAD 2021 always draws rectangular unclipped viewport borders as a hairline (0.0 mm).
            if (background != paperBackground)
            {
                stroke.Color = ColorOf(viewport, options, isSelected, isHover, paperBackground);
            }

            if (_plot != null)
            {
                stroke.StrokeWidth = 0f;
            }

            if (axisAligned)
            {
                canvas.DrawRect(rect, stroke);
            }
            else
            {
                canvas.DrawPath(RingsPath(new[] { Frame(viewport.Bounds) }, m), stroke);
            }
        }

        /// <summary>The rules a plot is drawn by: the table its colours go through, the units of the canvas a millimetre of lineweight is, nought for the thinnest line, whether the text of an SHX font is also written for a reader to find, and whether plot transparency is enabled.</summary>
        private sealed class PlotRules
        {
            public PlotRules(
                CadPlotStyleResolver resolver,
                double lineweightScale,
                double perMillimetre,
                bool shxText,
                bool plotTransparency
            )
            {
                Resolver = resolver;
                LineweightScale = lineweightScale;
                PerMillimetre = perMillimetre;
                ShxText = shxText;
                PlotTransparency = plotTransparency;
            }

            public CadPlotStyleResolver Resolver { get; }

            public double LineweightScale { get; }

            /// <summary>The units of the canvas a millimetre of the sheet is, for a linetype a plot style sets.</summary>
            public double PerMillimetre { get; }

            public bool ShxText { get; }

            public bool PlotTransparency { get; }

            public byte AlphaFor(DisplayItem2 item) =>
                PlotTransparency && item?.Style != null ? item.Style.Alpha : (byte)255;
        }

        /// <summary>
        /// Single pixels of one colour gathered from items too small to draw, drawn in one call when the colour changes or a
        /// larger item comes: 50 000 items of a sheet shown whole cost a few calls, not 50 000 paths. Where the frame is drawn
        /// into pixels the dots can reach (<see cref="Direct"/>), an opaque dot is written into its pixel at once and nothing waits
        /// for a call: a view of a million items in blocks of a few colours made a call for every 28 dots, and the calls cost more
        /// than the dots.
        /// </summary>
        private sealed class Dots : IDisposable
        {
            private const int CachedLengths = 16;
            private IntPtr _pixels;
            private int _rowBytes;
            private int _left;
            private int _top;
            private int _right;
            private int _bottom;
            private SKPoint[] _points = new SKPoint[64];
            private SKPoint[][] _exact;
            private int _count;
            private readonly SKPaint _paint = new SKPaint
            {
                IsAntialias = false,
                IsStroke = true,
                StrokeWidth = 0f,
            };
            private SKColor _color;

            /// <summary>Initializes dots drawn on the canvas of <paramref name="clip"/>, which they take off before they are drawn, as they are drawn whole.</summary>
            public Dots(ClipRun clip)
            {
                Clip = clip;
            }

            /// <summary>Gets the clip of the run of items the dots are drawn among.</summary>
            public ClipRun Clip { get; }

            /// <summary>
            /// Has the dots written straight into the pixels of a picture of 32-bit blue, green, red, alpha, within a box of it, as the
            /// canvas draws a one-pixel point of an opaque colour there with no smoothing: the pixel the point lies in (its
            /// coordinates rounded down) takes the colour whole. A point outside the box, or not a number, touches none. A colour
            /// not opaque is still drawn by the canvas, after the dots held for it.
            /// </summary>
            /// <param name="pixels">The address of the first pixel of the picture.</param>
            /// <param name="rowBytes">The bytes from one row to the next.</param>
            /// <param name="bounds">The columns and rows, in the picture, the dots may be written in.</param>
            public void Direct(IntPtr pixels, int rowBytes, SKRectI bounds)
            {
                _pixels = pixels;
                _rowBytes = rowBytes;
                _left = bounds.Left;
                _top = bounds.Top;
                _right = bounds.Right;
                _bottom = bounds.Bottom;
            }

            public unsafe void Add(SKCanvas canvas, float x, float y, SKColor color)
            {
                if (_pixels != IntPtr.Zero)
                {
                    if (color.Alpha == 255)
                    {
                        if (_count > 0)
                        {
                            Flush(canvas);
                        }

                        if (x >= _left && x < _right && y >= _top && y < _bottom)
                        {
                            var row = (uint*)((byte*)_pixels + (long)(int)Math.Floor(y) * _rowBytes);
                            row[(int)Math.Floor(x)] =
                                0xFF000000u | ((uint)color.Red << 16) | ((uint)color.Green << 8) | color.Blue;
                        }

                        return;
                    }

                    // Nothing of a transparent colour is seen.
                    if (color.Alpha == 0)
                    {
                        return;
                    }
                }

                if (_count > 0 && color != _color)
                {
                    Flush(canvas);
                }

                _color = color;

                if (_count == _points.Length)
                {
                    Array.Resize(ref _points, _points.Length * 2);
                }

                _points[_count++] = new SKPoint(x, y);
            }

            public void Flush(SKCanvas canvas)
            {
                int count = _count;

                if (count == 0)
                {
                    return;
                }

                Clip.Leave();
                _paint.Color = _color;

                if (count == 1)
                {
                    canvas.DrawPoint(_points[0], _paint);
                }
                else if (count == _points.Length)
                {
                    canvas.DrawPoints(SKPointMode.Points, _points, _paint);
                }
                else if (count <= CachedLengths)
                {
                    if (_exact == null)
                    {
                        _exact = new SKPoint[CachedLengths + 1][];
                    }

                    SKPoint[] exact = _exact[count] ?? (_exact[count] = new SKPoint[count]);
                    Array.Copy(_points, 0, exact, 0, count);
                    canvas.DrawPoints(SKPointMode.Points, exact, _paint);
                }
                else
                {
                    var exact = new SKPoint[count];
                    Array.Copy(_points, 0, exact, 0, count);
                    canvas.DrawPoints(SKPointMode.Points, exact, _paint);
                }

                _count = 0;
            }

            public void Dispose()
            {
                Clip.Leave();
                _paint.Dispose();
            }
        }

        /// <summary>
        /// The clip of a block reference (XCLIP) on a canvas, put on once for a run of items that share it: the canvas is saved and
        /// clipped to the ring of the region and of each region it stands in, and restored where an item under another clip, or
        /// none, comes, or the run ends. Each item then draws the same pixels as under a clip of its own: the clip is the state the
        /// item is drawn in, and put on once is what put on again and again is.
        /// </summary>
        private sealed class ClipRun
        {
            private readonly SKCanvas _canvas;
            private readonly Affine2 _m;
            private readonly bool _smooth;
            private DisplayClipRegion _active;
            private int _saved;

            /// <summary>Initializes a run on a canvas, the rings drawn through <paramref name="m"/>, the edge of the clip antialiased where <paramref name="smooth"/> is true.</summary>
            public ClipRun(SKCanvas canvas, Affine2 m, bool smooth)
            {
                _canvas = canvas;
                _m = m;
                _smooth = smooth;
            }

            /// <summary>Gets the clip region currently active on the canvas, or null when unclipped.</summary>
            public DisplayClipRegion Active => _active;

            /// <summary>Puts on the clip of <paramref name="region"/>, taking off the one that is on if it is another; null leaves the canvas unclipped.</summary>
            public void Enter(DisplayClipRegion region)
            {
                if (ReferenceEquals(region, _active))
                {
                    return;
                }

                Leave();

                if (region == null)
                {
                    return;
                }

                _saved = _canvas.Save();
                _active = region;

                for (; region != null; region = region.Parent)
                {
                    _canvas.ClipPath(RingsPath(new[] { region.Ring }, _m), SKClipOperation.Intersect, _smooth);
                }
            }

            /// <summary>Takes off the clip that is on, if any.</summary>
            public void Leave()
            {
                if (_active != null)
                {
                    _active = null;
                    _canvas.RestoreToCount(_saved);
                }
            }
        }
    }
}
