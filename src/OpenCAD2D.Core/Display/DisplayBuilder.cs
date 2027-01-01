using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Turns the entities of one space into a <see cref="DisplayList2"/>: each entity into the lines, arcs, fills and text
    /// the canvas draws, with its colour, line weight and dashes resolved from the entity, its layer and the blocks it sits
    /// in. Blocks are followed through their INSERTs under one matrix, a dimension through its block, a viewport through
    /// model space.
    /// </summary>
    internal sealed partial class DisplayBuilder
    {
        private const int MaxDepth = 12;
        private const int MaxHatchLines = 250000;
        private const double SplineSegments = 128.0;

        /// <summary>The fonts of a builder made with no document: off, every style drawn as the canvas draws it.</summary>
        private static readonly CadFonts FontsOff = new CadFonts(null, null, null);

        private readonly DxfDatabase _database;
        private readonly CadDocument _document;

        // The library's token of the layer table as the layers were last read from it, another once it is written.
        private object _layersToken;

        private readonly Dictionary<string, LayerState> _layers = new Dictionary<string, LayerState>(
            StringComparer.OrdinalIgnoreCase
        );

        // The layer name <see cref="LayerNamed"/> answered last, with the answer, found again by the very string: the entities
        // that follow one another on a layer share one, and each is asked for in turn. Cleared with a build.
        private string _lastNamed;
        private LayerState _lastState;

        /// <summary>
        /// What <see cref="Draw"/> learned of the layers of the last entities it drew, found again by the string their records
        /// gave for the layer, which the entities of one look share: the entities of a drawing that alternate between three
        /// layers find each in these few, where the name was looked up in three dictionaries (the shared spelling, the layer,
        /// its bit in the list), some 20 ns an entity. The slots are filled one after the other and then written over in
        /// turn; cleared with a build.
        /// </summary>
        private readonly LayerSlot[] _layerSlots = new LayerSlot[LayerSlotCount];

        private int _layerSlotNext;

        private const int LayerSlotCount = 8;

        /// <summary>A layer as the entities of one record string of it are drawn: where they stand and what they read there.</summary>
        private sealed class LayerSlot
        {
            /// <summary>The string the record gave for the layer, null where it gave none.</summary>
            public string Raw;

            /// <summary>Whether the layer is 0, which an entity of a block takes from the INSERT (<see cref="Block"/>).</summary>
            public bool UsesBlock;

            /// <summary>The layer the block's entities of layer 0 were drawn on when the slot was made.</summary>
            public string Block;

            /// <summary>The name as <see cref="LayerOf"/> gives it, one string for each spelling.</summary>
            public string Shared;

            /// <summary>The layer as it is drawn, null where the drawing has none by that name.</summary>
            public LayerState State;

            /// <summary>The sequential index of the layer in the list being built, where <see cref="HasBit"/>.</summary>
            public int Index;

            /// <summary>The bit of the layer in the list being built, where <see cref="HasBit"/>.</summary>
            public ulong Bit;

            public bool HasBit;
        }

        // A layer of a drawing referenced as drawn: what the drawing showing it changed, the rest its own; made once, looked up only.
        private readonly Dictionary<string, LayerState> _merged = new Dictionary<string, LayerState>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly Dictionary<string, double[]> _dashes = new Dictionary<string, double[]>(
            StringComparer.OrdinalIgnoreCase
        );
        private const int DashSlotCount = 128;
        private const int MaxDashedStyles = 256;
        private DashSlot[] _dashSlots;
        private Dictionary<DashedStyleKey, DisplayStyle> _dashedStyles;
        private readonly Dictionary<string, TextFont> _fonts = new Dictionary<string, TextFont>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly double _ltScale;
        private readonly bool _msLtScale = true;
        private readonly int _pdmode;
        private readonly int _attmode;
        private readonly double _pdsize;

        // FILLMODE: whether solids and wide polylines are filled (1) or drawn by their outlines (0), and whether hatches are drawn (1) or hidden (0).
        private readonly bool _fill = true;

        // QTEXTMODE: whether texts are shown as their boxes alone (1) or as their letters (0).
        private readonly bool _quick;
        private double _pointViewHeight = 1.0;
        private readonly DisplayStyle _defaultStyle = new DisplayStyle(0xFFFFFF, 0.0, null);

        /// <summary>The patterns of the hatches met in the <see cref="Build"/> running; looked up only, never listed.</summary>
        private readonly Dictionary<DxfHatch, HatchPattern> _patterns = new Dictionary<DxfHatch, HatchPattern>();
        private DisplayList2 _modelCache;

        /// <summary>The block <see cref="ContentOf"/> answered last, kept with its content (null for a block that cannot be listed whole) for the INSERT after one of the same block, which a drawing of 100 000 of them asks for in turn; cleared with <see cref="_orders"/>.</summary>
        private DxfBlockTableRecord _lastBlock;
        private BlockContent _lastContent;

        /// <summary>The most entries a per-build cache keeps its backing table for after a build; past this a fresh table lets the large array go.</summary>
        private const int KeptCacheEntries = 256;

        /// <summary>The entities of each block met in the <see cref="Build"/> running in the order they are drawn, by handle; looked up only, never listed.</summary>
        private Dictionary<string, BlockContent> _orders = new Dictionary<string, BlockContent>(
            StringComparer.OrdinalIgnoreCase
        );

        /// <summary>The styles of no dashes made, one for each colour and weight; looked up only, never listed.</summary>
        private readonly Dictionary<PlainStyle, DisplayStyle> _plainStyles = new Dictionary<PlainStyle, DisplayStyle>();

        /// <summary>The list the <see cref="Patch"/> running fills, and the bits of the layers the entity being drawn has read.</summary>
        private DisplayList2 _building;
        private ulong _runLayers;
        private int _runOverflowSingle = -1;
        private List<int> _runOverflowMany;
        private bool _runHasZ;
        private double _runMinZ;
        private double _runMaxZ;

        /// <summary>The handles of the anonymous blocks and other entities the entity being drawn has read; null for none yet. The first <see cref="_runOwnReads"/> are the entity's own depth-0 pictures.</summary>
        private List<string> _runReads;
        private Dictionary<string, int> _runReadsIndex;
        private int _runOwnReads;

        /// <summary>The handles of the objects of blocks no INSERT draws while a reference is edited in place, the ones the copies in the drawing stand for; null for none.</summary>
        private HashSet<string> _refHidden;

        // Building the Block Editor's space: how its construction geometry is drawn, and whether Hide all has taken it out.
        private DisplayStyle _constructionStyle;
        private bool _constructionHidden;

        /// <summary>The handles of the layout's other viewports that VPMAX turned off while a viewport is maximized; null when no viewport of the space is maximized.</summary>
        private HashSet<string> _maximizedOff;

        // The layers frozen in the sheet's own viewport (VPLAYER in paper space), which the paper's objects on them leave out;
        // null where it has none, and for model space.
        private HashSet<string> _sheetFrozen;

        // The layers the sheet's own viewport overrides (VPLAYER in paper space), as the paper's objects on them are drawn;
        // null where it overrides none, and for model space.
        private Dictionary<string, LayerState> _sheetLooks;

        // The sheet what is built of a block of no layout is drawn on, for a preview (AsOnSheetOf); null for none.
        private DxfViewport _previewSheet;

        /// <summary>One less than how many entities of a space are drawn between two reports of <see cref="Progress"/>, a power of two.</summary>
        private const int ReportEvery = 4095;

        /// <summary>How many entities of a space made whole are drawn before the room its list needs is judged from them, see <see cref="DisplayList2.Reserve"/>.</summary>
        private const int ReserveAfter = 4096;

        /// <summary>Gets or sets what is told the share of a space's entities drawn, every 4 096; null for nothing.</summary>
        internal IProgress<double> Progress { get; set; }

        /// <summary>Gets or sets what stops a space being drawn, looked at every 4 096 entities.</summary>
        internal System.Threading.CancellationToken Cancellation { get; set; }

        /// <summary>
        /// The meter of the plot the list is made for, asked at each look so that Esc and a client that goes away are heard
        /// inside a list; null in every list the canvas shows, which nothing stops. <see cref="Cancellation"/> is its token.
        /// </summary>
        internal CadProgressMeter Stop { get; set; }

        private void LookForStop()
        {
            Stop?.ThrowIfCancelled();
            Cancellation.ThrowIfCancellationRequested();
        }

        /// <summary>The builders of the drawings external references show, by block name and file: looked up only, never listed.</summary>
        private readonly Dictionary<string, DisplayBuilder> _referenced = new Dictionary<string, DisplayBuilder>(
            StringComparer.OrdinalIgnoreCase
        );

        /// <summary>The builder of the drawing that references this one; null for the document's own drawing.</summary>
        private readonly DisplayBuilder _host;

        /// <summary>What the layers of a drawing referenced are named after in the drawing that shows it, GRID| for GRID's; null for the document's own.</summary>
        private readonly string _prefix;

        /// <summary>The folder of the drawing a referenced one is in, which its own references are found from; null for the document's own, whose folder is read as it stands (<see cref="Folder"/>).</summary>
        private readonly string _folder;

        /// <summary>The name of the space being built; null outside <see cref="Patch"/> (for example in <see cref="BuildLoose(IEnumerable{DxfEntity})"/>).</summary>
        private string _spaceName;
        private bool _psltscale;
        private double _msLtFactor = 1.0;

        /// <summary>The name of the space being drawn, carried through external references from the host builder.</summary>
        private string SpaceName => _host != null ? _host.SpaceName : _spaceName;

        /// <summary>The model-space linetype scale factor (from MSLTSCALE and CANNOSCALE) for the space being built.</summary>
        private double ActiveModelSpaceLinetypeScale =>
            _host != null ? _host.ActiveModelSpaceLinetypeScale : _msLtFactor;

        /// <summary>The folder references are found from: of the drawing referenced, or of the document's own as it stands now (saved since this builder was made, or not).</summary>
        private string Folder => _host == null ? _document?.DrawingFolder : _folder;

        /// <summary>Whether the frames of images are drawn (IMAGEFRAME 1 or 2), as AutoCAD 2021 draws them until set off.</summary>
        private readonly bool _imageFrames = true;

        /// <summary>Whether the frames of images are shown but not plotted (IMAGEFRAME 2).</summary>
        private readonly bool _imageFramesNotPlotted;

        /// <summary>Whether images are drawn in draft quality (IMAGEQUALITY Draft), each pixel a square.</summary>
        private readonly bool _imageDraft;

        /// <summary>Whether the frames of wipeouts are drawn (WIPEOUTFRAME 1 or 2), as AutoCAD 2021 draws them until set off.</summary>
        private readonly bool _wipeoutFrames = true;

        /// <summary>Whether the frames of wipeouts are shown but not plotted (WIPEOUTFRAME 2).</summary>
        private readonly bool _wipeoutFramesNotPlotted;

        /// <summary>The document's VISRETAIN: whether the records of the layers of its references give every property (1), or only those changed since they were last read (0).</summary>
        private readonly bool _visretain;

        /// <summary>The width, in millimetres, a lineweight of Default is drawn with: the document's LWDEFAULT, 0.25 with none.</summary>
        private readonly double _defaultWeight;

        /// <summary>Whether entity, ByBlock, layer, xref and viewport transparency is resolved onto styles (true only for plots with plot transparency enabled; false on screen builds so entity.Transparency is never read).</summary>
        private readonly bool _resolveAlpha;

        /// <summary>Whether this builder is producing a plot display list rather than a screen display list.</summary>
        private readonly bool _isPlot;

        /// <summary>Whether this build follows <see cref="DxfDrawOrderTable"/> according to AutoCAD's <c>SORTENTS</c> bits (16 for REGENs, 32 for plotting).</summary>
        private bool UsesDrawOrder => _database == null || (_database.SortEnts & (_isPlot ? 32 : 16)) != 0;

        public DisplayBuilder(
            DxfDatabase database,
            CadDocument document = null,
            bool resolveAlpha = false,
            bool isPlot = false
        )
            : this(database, document, null, null, null, resolveAlpha, isPlot) { }

        /// <summary>Makes the builder of a drawing an external reference shows, its layers named after the reference.</summary>
        private DisplayBuilder(
            DxfDatabase database,
            CadDocument document,
            DisplayBuilder host,
            string prefix,
            string folder,
            bool resolveAlpha,
            bool isPlot
        )
        {
            _database = database;
            _document = document;
            _host = host;
            _prefix = prefix;
            _folder = folder;
            _resolveAlpha = resolveAlpha;
            _isPlot = isPlot;
            _defaultWeight = document?.DefaultLineWeight ?? 0.25;
            double scale = 1.0;

            // VISRETAIN of the document's drawing, which every drawing it references is shown under.
            try
            {
                _visretain = host == null ? database.Visretain : host._visretain;
            }
            catch (Exception)
            {
                _visretain = true;
            }

            try
            {
                scale = database.Ltscale;
            }
            catch (Exception)
            {
                scale = 1.0;
            }

            // The LTSCALE of the drawing that shows a reference scales its dashes, as AutoCAD scales them, not the one the
            // referenced drawing was saved with.
            _ltScale =
                host != null ? host._ltScale
                : scale > 0.0 && !double.IsInfinity(scale) ? scale
                : 1.0;

            try
            {
                _msLtScale = host == null ? database.MsLtScale : host._msLtScale;
            }
            catch (Exception)
            {
                _msLtScale = true;
            }

            // How points are drawn and whether fills and words are, read once as LTSCALE is: a change of PDMODE, PDSIZE,
            // FILLMODE or QTEXTMODE makes a new builder. A referenced drawing is drawn by those of the drawing that shows it, as
            // AutoCAD draws it.
            try
            {
                _pdmode = host == null ? database.Pdmode : host._pdmode;
                double pdsize = host == null ? database.Pdsize : host._pdsize;
                _pdsize = double.IsNaN(pdsize) || double.IsInfinity(pdsize) ? 0.0 : pdsize;
                _fill = host == null ? database.Fillmode : host._fill;
                _quick = host == null ? database.Qtextmode : host._quick;
            }
            catch (Exception)
            {
                _pdmode = 0;
                _pdsize = 0.0;
            }

            // How attributes are shown, read once the same way: ATTDISP makes a new builder.
            try
            {
                _attmode = host == null ? database.Attmode : host._attmode;
            }
            catch (Exception)
            {
                _attmode = 1;
            }

            _layersToken = database.File.LayersToken;

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                _layers[Prefixed(layer.Name)] = new LayerState(layer, _defaultWeight, _resolveAlpha);
            }

            if (host != null)
            {
                _imageFrames = host._imageFrames;
                _imageFramesNotPlotted = host._imageFramesNotPlotted;
                _imageDraft = host._imageDraft;
                _wipeoutFrames = host._wipeoutFrames;
                _wipeoutFramesNotPlotted = host._wipeoutFramesNotPlotted;
                return;
            }

            try
            {
                if (
                    database.NamedObjectsDictionary?.Contains("ACAD_IMAGE_VARS") == true
                    && database.NamedObjectsDictionary.GetAt("ACAD_IMAGE_VARS") is DxfRasterVariables variables
                )
                {
                    _imageFrames = variables.ImageFrame != DxfFrameSetting.ImageFrameOff;
                    _imageFramesNotPlotted = variables.ImageFrame == DxfFrameSetting.ImageFrameOnNoPlot;
                    _imageDraft = variables.ImageQuality == DxfImageQuality.Draft;
                }
            }
            catch (Exception)
            {
                _imageFrames = true;
                _imageFramesNotPlotted = false;
                _imageDraft = false;
            }

            try
            {
                int wipeoutFrame = CadCommands.WipeoutFrameOf(database);
                _wipeoutFrames = wipeoutFrame != 0;
                _wipeoutFramesNotPlotted = wipeoutFrame == 2;
            }
            catch (Exception)
            {
                _wipeoutFrames = true;
                _wipeoutFramesNotPlotted = false;
            }
        }

        /// <summary>Gives the builder the display list of model space its viewports draw, made before it or kept from another builder.</summary>
        internal void UseModel(DisplayList2 model)
        {
            if (ReferenceEquals(_modelCache, model))
            {
                return;
            }

            _modelCache = model;
            _scaledModels = null;
            _staleScaledModels = null;
        }

        /// <summary>
        /// Whether the layer table has been written since the layers were last read: the library makes a layer with no record
        /// of an edit for an entity put on a name the table has not (the Defpoints of a first dimension), and copies the layers
        /// of objects pasted, a red or a frozen one among them.
        /// </summary>
        internal bool LayersWritten => !ReferenceEquals(_layersToken, _database.File.LayersToken);

        /// <summary>
        /// Takes in the layers the drawing has gained since the builder was made, as the entities an edit puts on a layer it just
        /// added need them, and leaves every layer it knows, and everything it has read of the blocks, as it was: the builder of
        /// a drawing a layer was added to is not made again.
        /// </summary>
        internal void TakeNewLayers()
        {
            _layersToken = _database.File.LayersToken;
            _looks = null;

            foreach (DxfLayerTableRecord layer in _database.LayerTable)
            {
                string name = Prefixed(layer.Name);

                if (!_layers.ContainsKey(name))
                {
                    _layers[name] = new LayerState(layer, _defaultWeight, _resolveAlpha);
                }
            }

            ForgetLayerSlots();
        }

        /// <summary>
        /// Forgets the layers last found, here and in the builders of the external references: a reference's entities on layer 0
        /// take the layer its INSERT is on, found through this builder, and a layer with no record then (a null state) must be
        /// found again once the layer has one.
        /// </summary>
        private void ForgetLayerSlots()
        {
            _lastNamed = null;
            _lastState = null;
            _byColor = null;
            Array.Clear(_layerSlots, 0, _layerSlots.Length);
            _layerSlotNext = 0;
            _merged.Clear();

            foreach (DisplayBuilder referenced in _referenced.Values)
            {
                referenced.ForgetLayerSlots();
            }
        }

        private CadLayerLooks _looks;

        /// <summary>How the layers the builder has read are drawn, as values: made on the first call and kept.</summary>
        internal CadLayerLooks Looks
        {
            get
            {
                if (_looks == null)
                {
                    _looks = new CadLayerLooks(_layers.Count);

                    // Each name is written once, whatever order the table gives them in.
                    foreach (KeyValuePair<string, LayerState> pair in _layers)
                    {
                        LayerState state = pair.Value;
                        _looks.Add(
                            pair.Key,
                            new CadLayerLooks.Look(
                                state.Visible,
                                state.Frozen,
                                state.Plottable,
                                state.Rgb,
                                state.ColorIndex,
                                state.LineWeight,
                                state.Linetype,
                                state.Alpha,
                                state.Overrides ?? -1
                            )
                        );
                    }
                }

                return _looks;
            }
        }

        internal bool IsLayerVisible(string name)
        {
            LayerState state = LayerNamed(name ?? "0");
            return state == null || state.Visible;
        }

        /// <summary>
        /// The layer of a name as it is drawn: the drawing's own; in a drawing referenced, a record of the drawing that shows
        /// it first (GRID|WALLS as AutoCAD keeps it there, or the layer of the INSERT a layer 0 takes), then its own. Under
        /// VISRETAIN 1 the record gives every property, as AutoCAD 2021 keeps it with VISRETAINMODE 0, its default, which syncs
        /// none on reload: GRID|WALLS green in the record stays green when the file makes WALLS blue. Under VISRETAIN 0 it gives
        /// only those the drawing changed since the file was last read, marked in its <see cref="CadXrefLayers"/> bits, the
        /// rest read from the file: GRID|WALLS made red in the drawing is drawn red, and left as it was, as the file has it.
        /// </summary>
        private LayerState LayerNamed(string name)
        {
            if (ReferenceEquals(name, _lastNamed))
            {
                return _lastState;
            }

            LayerState found = FindLayer(name);
            _lastNamed = name;
            _lastState = found;
            return found;
        }

        private LayerState FindLayer(string name)
        {
            if (_host != null)
            {
                LayerState shown = _host.LayerNamed(name);

                if (shown != null)
                {
                    if (_visretain || !shown.Record.IsDependent || !_layers.TryGetValue(name, out LayerState own))
                    {
                        return shown;
                    }

                    if (!_merged.TryGetValue(name, out LayerState merged))
                    {
                        merged = new LayerState(shown, own, shown.Overrides ?? 0);
                        _merged[name] = merged;
                    }

                    return merged;
                }
            }

            if (_sheetLooks != null && _sheetLooks.TryGetValue(name, out LayerState onSheet))
            {
                return onSheet;
            }

            return _layers.TryGetValue(name, out LayerState state) ? state : null;
        }

        /// <summary>A layer's name as the drawing showing it names it: GRID|WALLS for WALLS of the reference GRID; 0 and every layer of the document's own drawing as they are.</summary>
        private string Prefixed(string layer) => _prefix == null || layer == "0" ? layer : _prefix + layer;

        /// <summary>
        /// The layers an entity is drawn differently on by this builder than by an older one of the same drawing: switched on
        /// or off, frozen or thawed, given another colour, lineweight or linetype, added or taken away; in ordinal order.
        /// </summary>
        internal List<string> LayersChangedSince(DisplayBuilder older)
        {
            var changed = new List<string>();

            foreach (KeyValuePair<string, LayerState> pair in _layers)
            {
                if (!older._layers.TryGetValue(pair.Key, out LayerState was) || !pair.Value.DrawsAs(was))
                {
                    changed.Add(pair.Key);
                }
            }

            foreach (KeyValuePair<string, LayerState> pair in older._layers)
            {
                if (!_layers.ContainsKey(pair.Key))
                {
                    changed.Add(pair.Key);
                }
            }

            changed.Sort(StringComparer.Ordinal);
            return changed;
        }

        public DisplayList2 Build(DxfBlockTableRecord space, bool isModel) => Patch(space, isModel, null, null, 0);

        /// <summary>
        /// Whether what is built stands for the content of an INSERT, as the picture of a block dragged to be inserted does: an
        /// attribute definition then shows its value, where one of a space shows its tag.
        /// </summary>
        internal bool ShowsAsInserted { get; set; }

        // The scale annotative objects are drawn at: the annotation scale of model space (CANNOSCALE) in model space, 1:1 in a
        // layout, or a viewport's own where model space is drawn through it; and whether the objects that are not shown at it
        // are drawn anyway (ANNOALLVISIBLE).
        private DxfAnnotationScale _annotationScale;
        private bool _allVisible = true;
        private string _scaleOverride;
        private double _viewportTwist;
        private Dictionary<string, DisplayList2> _scaledModels;
        private Dictionary<string, StaleModelEntry> _staleScaledModels;

        private const int MaxStaleScaledModels = 32;
        private const int MaxStaleModelAge = 12;
        private const int MaxStaleModelHandles = 256;
        private const int MaxStaleModelLayers = 16;

        private sealed class StaleModelEntry
        {
            public DisplayList2 List;
            public HashSet<string> Handles;
            public HashSet<string> Layers;
            public int Age;
        }

        // The projection a space is drawn through when it is the model space a viewport with a 3D view shows (null: drawn as it
        // is, in plan), and the matrix of the root frame that goes with it: the image of the plan of the world, by which what the
        // projection does not take (text, hatches, blocks) is placed.
        private GeoTransform3 _projection;
        private Affine2 _rootMatrix = Affine2.Identity;

        /// <summary>
        /// Takes the scale annotative objects are drawn at for a space about to be built, and gives its key, the scale's name and
        /// ANNOALLVISIBLE, which a list made at another scale does not share its runs across; null where the drawing has no list
        /// of scales or the scale.
        /// </summary>
        private string AnnotationScaleOf(DxfBlockTableRecord space)
        {
            _annotationScale = null;

            try
            {
                bool isModel = string.Equals(space?.Name, "*Model_Space", StringComparison.OrdinalIgnoreCase);
                string name = isModel ? _scaleOverride ?? _database.Cannoscale : "1:1";
                _annotationScale = DxfObjectContextCollection.Find(_database, name);
                _allVisible = _allVisibleOverride
                    ?? (
                        _document != null && SpaceOf(space) is CadSpace cadSpace
                            ? CadLayouts.AnnoAllVisibleOf(_document, cadSpace)
                            : CadLayouts.AnnoAllVisibleOf(_database, LayoutOf(space))
                    );
            }
            catch (Exception)
            {
                _annotationScale = null;
                _allVisible = true;
            }

            if (_annotationScale == null)
            {
                return _viewportTwist == 0.0
                    ? null
                    : "twist=" + _viewportTwist.ToString("R", CultureInfo.InvariantCulture);
            }

            string key = _annotationScale.Name + (_allVisible ? "|all" : "|only");
            return _viewportTwist == 0.0
                ? key
                : key + "|twist=" + _viewportTwist.ToString("R", CultureInfo.InvariantCulture);
        }

        private static double NormalizeViewportTwist(double angle)
        {
            if (double.IsNaN(angle) || double.IsInfinity(angle))
            {
                return 0.0;
            }

            double normalized = Math.IEEERemainder(angle, 2.0 * Math.PI);
            return Math.Abs(normalized) < 1E-12 ? 0.0 : normalized;
        }

        private static bool IsPaperOriented(DxfEntity entity) =>
            entity != null
            && entity.Annotative == DxfAnnotativeStates.True
            && entity.PaperOrientation == DxfPaperOrientationStates.True;

        /// <summary>
        /// Whether an entity should be counter-rotated by <c>-_viewportTwist</c> so its orientation matches the layout paper
        /// (counter-rotation sign is reasoned from <see cref="DisplayViewport2.ModelToPaper"/> applying <c>+Twist</c>, not
        /// measured visually in headless accoreconsole): applies to top-level annotative entities with
        /// <see cref="DxfPaperOrientationStates.True"/> and to annotative ATTRIBs with their own PaperOrientation flag whose
        /// owning block reference is not itself paper-oriented.
        /// </summary>
        private bool ShouldMatchPaperOrientation(DxfEntity entity, Frame frame)
        {
            if (_viewportTwist == 0.0)
            {
                return false;
            }

            // An ATTRIB of an INSERT is drawn from a copy (at another scale, or at its own context) that has no owner and none
            // of the data that makes it annotative, so its answer is the one DrawAttributes read from the ATTRIB itself.
            if (entity is DxfAttributeReference && frame.Depth == 1)
            {
                return _attributeMatchesPaper;
            }

            return IsPaperOriented(entity) && frame.Depth == 0 && frame.RootHandle == null;
        }

        // Whether the ATTRIB of an INSERT being drawn is counter-rotated by the viewport's twist: it has its own flag and its
        // INSERT, which is turned back as a whole, has not.
        private bool _attributeMatchesPaper;

        internal static double ScaleRatioOf(DxfAnnotationScale scale)
        {
            if (scale == null || !(scale.PaperUnits > 0.0) || !(scale.DrawingUnits > 0.0))
            {
                return 1.0;
            }

            double factor = scale.DrawingUnits / scale.PaperUnits;
            return factor > 0.0 && !double.IsInfinity(factor) && !double.IsNaN(factor) ? factor : 1.0;
        }

        /// <summary>
        /// The model-space linetype scale multiplier (1 / CANNOSCALEVALUE = DrawingUnits / PaperUnits) when building Model
        /// Space with MSLTSCALE enabled; 1.0 in Paper Space, viewports, or when MSLTSCALE is off.
        /// </summary>
        private double ModelSpaceLinetypeScaleFactor(bool isModel) =>
            isModel && _msLtScale ? ScaleRatioOf(_annotationScale) : 1.0;

        /// <summary>
        /// The model-space linetype scale multiplier for loose/preview builds (<see cref="BuildLoose(IEnumerable{DxfEntity}, Affine2)"/>
        /// and <see cref="BuildTable"/>), using <c>CANNOSCALE</c> when the document's active space is Model Space and <c>MSLTSCALE</c> is on.
        /// </summary>
        private double LooseModelSpaceLinetypeScale()
        {
            bool inModel = _document == null || _document.CurrentSpace == null || _document.CurrentSpace.IsModel;

            if (!inModel || !_msLtScale)
            {
                return 1.0;
            }

            try
            {
                return ScaleRatioOf(DxfObjectContextCollection.Find(_database, _database.Cannoscale));
            }
            catch (Exception)
            {
                return 1.0;
            }
        }

        /// <summary>
        /// Whether an annotative object of a space is drawn, and the number its sizes are multiplied by to be those at the scale
        /// of the space (<see cref="DxfDBObject.TryFactorAt"/>); an object of a block, which AutoCAD draws at its INSERT's scale,
        /// is drawn as it is read.
        /// </summary>
        /// <summary>
        /// Resolves <see cref="_annotationScale"/> into <paramref name="entity"/>'s origin database when
        /// <paramref name="entity"/> is a detached clone carrying <c>CopiedContexts</c> from another drawing; returns
        /// <see cref="_annotationScale"/> directly for same-database entities, or null when the origin drawing lacks the scale.
        /// </summary>
        private DxfAnnotationScale ScaleForEntity(DxfDBObject entity)
        {
            if (_annotationScale == null || entity?.Item == null)
            {
                return _annotationScale;
            }

            if (entity.Item.CopiedContexts != null)
            {
                DxfDatabase originDb = entity.Item.File?.Origin?.Database;

                if (originDb != null && !ReferenceEquals(originDb, _database))
                {
                    return DxfObjectContextCollection.Find(originDb, _annotationScale.Name);
                }
            }

            return _annotationScale;
        }

        // Whether a frame is that of the entities of a space itself, those of a referenced drawing's model space in one
        // included: the annotation scale is theirs, and not a block's.
        private static bool AtSpaceLevel(Frame frame) =>
            frame.IsReferencedSpace || (frame.Depth == 0 && frame.RootHandle == null);

        private bool Annotated(DxfEntity entity, Frame frame, out double factor)
        {
            factor = 1.0;

            if (_annotationScale == null || !AtSpaceLevel(frame))
            {
                return true;
            }

            bool hasCopied = entity.Item.CopiedContexts != null;
            bool hasContexts = hasCopied || entity.Item.File.ExtensionDictionaryOf(entity.Item) != null;
            _sawAnnotative |= hasContexts && entity.Annotative == DxfAnnotativeStates.True;

            if (hasContexts && IsPaperOriented(entity))
            {
                _sawPaperOrientation = true;
            }

            DxfAnnotationScale scale = ScaleForEntity(entity);
            return scale != null ? entity.TryFactorAt(scale, _allVisible, out factor) : _allVisible;
        }

        /// <summary>
        /// Whether an annotative LEADER or TOLERANCE read from a file is visible at the space's current annotation scale:
        /// hidden when annotative, not supporting <see cref="_annotationScale"/> and <c>ANNOALLVISIBLE</c> is off.
        /// </summary>
        private bool AnnotativeVisible(DxfEntity entity, Frame frame)
        {
            if (_annotationScale == null || !AtSpaceLevel(frame))
            {
                return true;
            }

            if (entity.Item == null || entity.Item.File.ExtensionDictionaryOf(entity.Item) == null)
            {
                return true;
            }

            bool annotative = entity.Annotative == DxfAnnotativeStates.True;
            _sawAnnotative |= annotative;
            return _allVisible || !annotative || entity.HasContext(_annotationScale);
        }

        private bool _sawAnnotative;
        private bool _sawPaperOrientation;

        /// <summary>
        /// The name of the scale a viewport shows model space at, where annotative objects were met and it is another than the
        /// one model space is drawn at: the scale of the drawing's list the viewport's custom scale is (1:50 for 0.02), null
        /// for none.
        /// </summary>
        private string ViewportScale(DxfViewport viewport)
        {
            if (_modelCache == null || !_modelCache.AnnotativeSeen)
            {
                return null;
            }

            try
            {
                string matched = CadAnnotationScale.ViewportScaleName(_database, viewport);
                return matched == null || string.Equals(matched, _database.Cannoscale, StringComparison.Ordinal)
                    ? null
                    : matched;
            }
            catch (Exception)
            {
                // A viewport of no scale shows model space as it is drawn.
            }

            return null;
        }

        /// <summary>
        /// Draws entities that are in no space, as a command's preview makes them before it adds one: each as it would be drawn
        /// once appended to the space, in the order given; one that cannot be drawn gives nothing.
        /// </summary>
        internal IReadOnlyList<DisplayItem2> BuildLoose(IEnumerable<DxfEntity> entities) =>
            BuildLoose(entities, Affine2.Identity);

        /// <summary>
        /// Clears the per-build caches (<see cref="_patterns"/>, <see cref="_orders"/>, <see cref="_sampled"/>,
        /// <see cref="_lastBlock"/>, <see cref="_lastContent"/>) here and in the builders of external references, so
        /// block contents are neither held after a build nor read stale after a block edit.
        /// </summary>
        private void ClearBuildCaches()
        {
            _ownPlotStyles.Clear();
            _plotStyled.Clear();
            _patterns.Clear();

            if (_orders.Count > KeptCacheEntries)
            {
                _orders = new Dictionary<string, BlockContent>(StringComparer.OrdinalIgnoreCase);
            }
            else
            {
                _orders.Clear();
            }

            _sampled.Clear();
            _blockLayers.Clear();
            _lastBlock = null;
            _lastContent = null;
            _fitFontPath = null;
            _fitStyles.Clear();

            foreach (DisplayBuilder referenced in _referenced.Values)
            {
                referenced.ClearBuildCaches();
            }
        }

        /// <summary>Whether an exception is the cancellation requested for the build running.</summary>
        private bool IsBuildCancellation(Exception exception) =>
            exception is OperationCanceledException canceled
            && Cancellation.IsCancellationRequested
            && canceled.CancellationToken == Cancellation;

        /// <summary>
        /// Draws each entity into <paramref name="list"/> under <paramref name="frame"/> and clears the per-build caches afterwards.
        /// </summary>
        private void DrawEach(IEnumerable<DxfEntity> entities, Frame frame, DisplayList2 list)
        {
            try
            {
                int count = 0;

                foreach (DxfEntity entity in entities)
                {
                    if ((count++ & ReportEvery) == 0)
                    {
                        LookForStop();
                    }

                    try
                    {
                        Draw(entity, frame, list, null);
                    }
                    catch (Exception exception) when (!IsBuildCancellation(exception))
                    {
                        // One entity that cannot be drawn never stops the others.
                    }
                }
            }
            finally
            {
                ClearBuildCaches();
            }
        }

        /// <summary>
        /// Draws a table with other entities than its block holds, as the block is drawn at the table's point: the layer, colour
        /// and lineweight of the table for what the entities leave by block, and the table's handle on every item. A table
        /// previewed at other row heights is drawn so.
        /// </summary>
        internal IReadOnlyList<DisplayItem2> BuildTable(DxfTable table, IEnumerable<DxfEntity> picture)
        {
            if (_pdmode != 0 && _pdsize <= 0.0)
            {
                _pointViewHeight = ViewHeightOf(_database, _document);
            }

            double previousMsLtFactor = _msLtFactor;
            _msLtFactor = LooseModelSpaceLinetypeScale();

            try
            {
                var list = new DisplayList2 { PointViewHeight = _pointViewHeight, FontFolder = _document?.FontFolder };
                var root = new Frame(Affine2.Identity, _defaultWeight);
                string layerName = LayerOf(table, root);
                LayerState layerState = LayerNamed(layerName);
                DisplayStyle style = StyleOf(table, root, layerState);
                GeoPoint3 at = table.Position;
                Frame inner = ChildFrame(
                    root,
                    Affine2.Translation(at.X, at.Y).Then(root.Matrix),
                    table,
                    table.Handle,
                    layerName,
                    layerState,
                    style
                );

                DrawEach(picture, inner, list);

                return list.Items;
            }
            finally
            {
                _msLtFactor = previousMsLtFactor;
            }
        }

        // Set while a text on a layer that is off is drawn to be measured.
        private bool _drawHiddenLayers;

        /// <summary>
        /// Draws one entity as <see cref="BuildLoose(IEnumerable{DxfEntity})"/> does, on a layer that is off too: the
        /// extents of a drawing take what such a layer holds. <paramref name="inserted"/> draws it as an INSERT of its block
        /// shows it, a constant attribute definition by its value.
        /// </summary>
        internal IReadOnlyList<DisplayItem2> BuildLooseOnOffLayer(DxfEntity entity, bool inserted)
        {
            _drawHiddenLayers = true;
            bool shown = ShowsAsInserted;
            ShowsAsInserted = shown || inserted;

            try
            {
                return BuildLoose(new[] { entity });
            }
            finally
            {
                _drawHiddenLayers = false;
                ShowsAsInserted = shown;
            }
        }

        /// <summary>Draws entities as <see cref="BuildLoose(IEnumerable{DxfEntity})"/> does, each moved by a transformation, as the objects of a paste are drawn where the cursor would put them.</summary>
        internal IReadOnlyList<DisplayItem2> BuildLoose(IEnumerable<DxfEntity> entities, Affine2 under) =>
            Loose(under, (root, list) => DrawEach(entities, root, list));

        // A list of what is in no space, drawn under a transformation with the space's scales.
        private IReadOnlyList<DisplayItem2> Loose(Affine2 under, Action<Frame, DisplayList2> draw)
        {
            if (_pdmode != 0 && _pdsize <= 0.0)
            {
                _pointViewHeight = ViewHeightOf(_database, _document);
            }

            double previousMsLtFactor = _msLtFactor;
            DxfAnnotationScale previousScale = _annotationScale;
            bool previousAllVisible = _allVisible;
            _msLtFactor = LooseModelSpaceLinetypeScale();

            if (_annotationScale == null && _database != null)
            {
                try
                {
                    string name = _scaleOverride
                        ?? (_document != null ? CadAnnotationScale.CurrentScaleName(_document) : _database.Cannoscale);
                    _annotationScale = DxfObjectContextCollection.Find(_database, name);
                    _allVisible = _allVisibleOverride
                        ?? (
                            _document != null
                                ? CadLayouts.AnnoAllVisibleOf(_document, _document.CurrentSpace)
                                : CadLayouts.AnnoAllVisibleOf(_database, null)
                        );
                }
                catch (Exception)
                {
                    _annotationScale = null;
                    _allVisible = true;
                }
            }

            try
            {
                var list = new DisplayList2 { PointViewHeight = _pointViewHeight, FontFolder = _document?.FontFolder };
                var root = new Frame(under, _defaultWeight);

                draw(root, list);

                return list.Items;
            }
            finally
            {
                _msLtFactor = previousMsLtFactor;
                _annotationScale = previousScale;
                _allVisible = previousAllVisible;
            }
        }

        /// <summary>
        /// Draws a space again from the list made of it before an edit: the entities whose handles are in
        /// <paramref name="handles"/>, those that read a layer of <paramref name="layers"/> (bits from the older list's
        /// <see cref="DisplayList2.LayerMask"/>), those of no handle and those the older list did not draw are drawn anew, and
        /// every other entity's items are taken from the older list as they stand, so that a MOVE of one line in a drawing of
        /// a million entities draws one line. The list is the one <see cref="Build"/> would make, item for item, as long as the
        /// handles and layers name everything the edits changed; where the older list is null, drawn at another height of the
        /// view for points of a relative size or another font folder, or holds two entities of one handle out of their order,
        /// every entity is drawn anew.
        /// </summary>
        public DisplayList2 Patch(
            DxfBlockTableRecord space,
            bool isModel,
            DisplayList2 older,
            ISet<string> handles,
            ulong layers,
            IReadOnlyCollection<string> changedLayers = null,
            ICollection<string> renamedFrom = null
        )
        {
            // A point of a relative size takes the view as it stands when its space is drawn, as AutoCAD's at a regeneration.
            if (_pdmode != 0 && _pdsize <= 0.0)
            {
                _pointViewHeight = ViewHeightOf(_database, _document);
            }

            string fontFolder = _document?.FontFolder;
            string annotation = AnnotationScaleOf(space);
            // A block has no sheet of its own: one dragged over a layout takes the sheet it is dragged on (AsOnSheetOf).
            DxfViewport sheet = isModel ? null : SheetViewportOf(space) ?? _previewSheet;
            HashSet<string> sheetFrozen = FrozenOnSheet(sheet);
            List<DxfLayerViewportProperties> sheetLooks = LooksIn(_database, sheet);
            string sheetLooksKey = sheetLooks == null ? null : ModelOverrideKey(null, "sheet", sheetLooks);
            double msLtFactor = ModelSpaceLinetypeScaleFactor(isModel);

            if (
                older != null
                && (
                    older.PointViewHeight != _pointViewHeight
                    || !string.Equals(older.FontFolder, fontFolder, StringComparison.Ordinal)
                    || !string.Equals(older.AnnotationKey, annotation, StringComparison.Ordinal)
                    || older.ModelSpaceLinetypeScale != msLtFactor
                    || !SameLayers(older.SheetFrozen, sheetFrozen)
                    || !string.Equals(older.SheetLooksKey, sheetLooksKey, StringComparison.Ordinal)
                )
            )
            {
                older = null;
            }

            bool[] overflowChanged =
                older != null && changedLayers != null && (layers & DisplayList2.OverflowLayerBit) != 0
                    ? older.OverflowLayerSet(changedLayers)
                    : null;

            _overruleStopped = false;
            var list = new DisplayList2(older)
            {
                PointViewHeight = _pointViewHeight,
                FontFolder = fontFolder,
                AnnotationKey = annotation,
                ModelSpaceLinetypeScale = msLtFactor,
                SheetFrozen = sheetFrozen,
                SheetLooksKey = sheetLooksKey,
            };
            HashSet<string> previousSheetFrozen = _sheetFrozen;
            _sheetFrozen = sheetFrozen;
            Dictionary<string, LayerState> previousSheetLooks = _sheetLooks;
            DrawLayersAs(StatesOf(sheetLooks));
            var root = new Frame(_rootMatrix, _defaultWeight) { Transform3D = _projection };
            string previousSpace = _spaceName;
            HashSet<string> previousMaximizedOff = _maximizedOff;
            bool previousPsltscale = _psltscale;
            double previousMsLtFactor = _msLtFactor;
            _spaceName = space?.Name;
            _maximizedOff = MaximizedTurnedOff(space);
            _psltscale = !isModel && LayoutPsltscaleOf(space);
            _msLtFactor = msLtFactor;

            // The per-build caches are kept for this build only: an edit between two builds may have changed a hatch or a block.
            ClearBuildCaches();
            _sawAnnotative = false;
            _sawPaperOrientation = false;
            _lastNamed = null;
            _lastState = null;
            _byColor = null;
            Array.Clear(_layerSlots, 0, _layerSlots.Length);
            _layerSlotNext = 0;
            _building = list;

            // The entities the Block Editor's visibility state hides are not drawn, nor picked; those it shows are, though the
            // block keeps them invisible as its first state hides them.
            HashSet<string> shown = null,
                hidden = null;
            _document?.StateSetsOf(space, out shown, out hidden);
            _refHidden = _document?.RefEditHiddenOriginals();
            ReadConstructionStyle(space);
            bool splices = Splices && isModel && hidden == null && shown == null && _refHidden == null;
            LayerSplice splice = splices ? SpliceFor(older, changedLayers, renamedFrom) : null;

            if (splices)
            {
                list.Looks = Looks;
            }

            try
            {
                // The entities in the order they are drawn: the draw order's where the block has one or the Block Editor hides
                // some, else the records of the block as they stand, an entity made of a record only where it is drawn.
                IReadOnlyList<DxfEntity> content = null;
                IReadOnlyList<DxfItem> items = null;
                DxfSpace source = null;
                int version = 0;
                bool hasColumns = false;
                DrawOrderStamp order = null;
                DxfSpace ordered = null;
                int orderedVersion = 0;

                if (hidden == null && shown == null)
                {
                    DxfDrawOrderTable table = null;

                    if (UsesDrawOrder)
                    {
                        try
                        {
                            table = space.DrawOrderTable;
                        }
                        catch (Exception)
                        {
                            // A draw order that cannot be read leaves the block in its own order.
                        }
                    }

                    // A list drawn in the order of the table as it stands is patched where it is, the order it has kept; any other
                    // is drawn again in the order the table gives.
                    if (
                        older != null
                        && TryPatchInPlace(
                            space,
                            older,
                            list,
                            handles,
                            layers,
                            overflowChanged,
                            renamedFrom,
                            root,
                            table,
                            splice
                        )
                    )
                    {
                        list.EndPatch(older);
                        CarryBlockZ(list, older, handles, isModel);
                        list.AnnotativeSeen = _sawAnnotative || older.AnnotativeSeen;
                        list.PaperOrientationSeen = _sawPaperOrientation || older.PaperOrientationSeen;

                        if (isModel)
                        {
                            bool canCarryStale = layers == 0 || (changedLayers != null && changedLayers.Count > 0);
                            UpdateModelCache(list, canCarryStale, handles, changedLayers);
                        }

                        return list;
                    }

                    if (table != null)
                    {
                        try
                        {
                            order = DrawOrderStamp.Of(table);
                            ordered = space.EntitySpace;
                            orderedVersion = ordered?.Version ?? 0;
                            content = table.GetFullDrawOrder();
                        }
                        catch (Exception)
                        {
                            order = null;
                        }
                    }

                    if (content == null)
                    {
                        items = space.WalkedItems(out source, out version, out hasColumns);
                    }
                }
                else
                {
                    content = ContentOf(space)?.Entities ?? new List<DxfEntity>(space);
                }

                Dictionary<string, int> byHandle = null;

                // The runs of the older list the entities met: the insertion points of a run not met, of an entity erased or hidden
                // since, are not carried on.
                int runCount = older == null ? 0 : older.RunCount;
                bool[] met = older == null ? null : new bool[runCount];
                int metCount = 0;
                int next = 0;
                HashSet<string> keys = older == null ? null : KeysOf(older, handles);
                bool[] readsKey = older == null ? null : RunsReading(older, keys);
                HandleFilter filter = handles == null || handles.Count == 0 ? null : new HandleFilter(handles);
                List<int> skipped = null;

                // The runs of the older list taken whole, in a stretch of runs that follow one another there: a stretch is taken
                // by one copy when the next entity is drawn again or the walk is done.
                int stretchFirst = 0,
                    stretchCount = 0;
                int total = items != null ? items.Count : content.Count;

                for (int index = 0; index < total; index++)
                {
                    if (((index + 1) & ReportEvery) == 0)
                    {
                        LookForStop();
                        Progress?.Report((double)(index + 1) / total);
                    }

                    // A list made whole is given the room its first entities show it will need, once, in place of growing.
                    if (index == ReserveAfter && older == null && total > 2 * ReserveAfter)
                    {
                        list.Reserve(total);
                    }

                    DxfItem item = items == null ? null : items[index];
                    DxfEntity entity = items == null ? content[index] : null;
                    string handle = items == null ? HandleOf(entity) : HandleOf(item);

                    // BVMODE 1: what the Block Editor's state hides is drawn all the same, greyed.
                    bool greyed = hidden != null && handle != null && hidden.Contains(handle);

                    if (greyed && !_document.ShowHiddenObjects)
                    {
                        continue;
                    }

                    if (older != null && !string.IsNullOrEmpty(handle))
                    {
                        // The entities stand in the older list's order but where an edit added or erased one, so its runs
                        // are walked along with them, and looked up by handle only once the two part.
                        int found = Locate(older, handle, next, ref skipped, ref byHandle, out bool twice);

                        if (twice || (found >= 0 && met[found]))
                        {
                            // Two entities of one handle out of their order, or a duplicate handle matching an already-taken run.
                            return Patch(space, isModel, null, null, 0);
                        }

                        if (found >= 0)
                        {
                            next = found + 1;
                            met[found] = true;
                            metCount++;

                            bool edited =
                                (filter != null && filter.MayContain(handle) && handles.Contains(handle))
                                || (readsKey != null && readsKey[found]);

                            if (!older.RunReadsLayer(found, layers, overflowChanged) && !edited)
                            {
                                if (stretchCount > 0 && found == stretchFirst + stretchCount)
                                {
                                    stretchCount++;
                                }
                                else
                                {
                                    list.CopyRuns(older, stretchFirst, stretchCount);
                                    stretchFirst = found;
                                    stretchCount = 1;
                                }

                                continue;
                            }

                            if (splice != null && !edited)
                            {
                                list.CopyRuns(older, stretchFirst, stretchCount);
                                stretchCount = 0;

                                if (TrySplice(splice, found, entity, item, root, list))
                                {
                                    continue;
                                }
                            }

                            // Drawn again: its points are those it keeps now.
                            list.DropInsertions(older.RunAt(found));
                            list.NoteDropped(older, found);
                        }
                    }

                    list.CopyRuns(older, stretchFirst, stretchCount);
                    stretchCount = 0;
                    int firstOfRun = list.Count;
                    DrawRun(
                        entity,
                        item,
                        handle,
                        root,
                        list,
                        greyed || (shown != null && handle != null && shown.Contains(handle))
                    );

                    if (greyed)
                    {
                        Grey(list, firstOfRun);
                    }
                }

                list.CopyRuns(older, stretchFirst, stretchCount);

                // An entity erased or hidden since the older list was made leaves its points behind in the copy of the older list's.
                if (met != null && metCount < runCount)
                {
                    for (int i = 0; i < runCount; i++)
                    {
                        if (!met[i])
                        {
                            list.DropInsertions(older.RunAt(i));
                            list.NoteDropped(older, i);
                        }
                    }
                }

                if (older != null)
                {
                    list.EndPatch(older);
                    CarryBlockZ(list, older, keys, readsKey, isModel);
                }

                // Every entity of the block was walked, in the order its records stand: the next patch can find the entity of a
                // run by its place, while the block's entities are the same ones.
                if (
                    items != null
                    && !hasColumns
                    && source != null
                    && source.Version == version
                    && list.IsTiled
                    && list.RunCount == items.Count
                )
                {
                    list.SourceSpace = source;
                    list.SourceVersion = version;
                }

                // The entities were drawn in the order of the draw order table, one run for each entity of the space: the next
                // patch keeps that order while the table is the one it was drawn from, and finds an entity of a run by its handle.
                if (order != null && content != null && hidden == null && shown == null)
                {
                    list.DrawOrder = order;

                    if (
                        ordered != null
                        && ordered.Version == orderedVersion
                        && list.IsTiled
                        && list.RunCount == ordered.Count
                    )
                    {
                        list.SourceSpace = ordered;
                        list.SourceVersion = orderedVersion;
                    }
                }
            }
            finally
            {
                _spaceName = previousSpace;
                _maximizedOff = previousMaximizedOff;
                _sheetFrozen = previousSheetFrozen;
                DrawLayersAs(previousSheetLooks);
                _constructionStyle = null;
                _psltscale = previousPsltscale;
                _msLtFactor = previousMsLtFactor;
                _building = null;
                _refHidden = null;
                ClearBuildCaches();

                // The groups of the last text, read ahead of its drawing, are not held by the thread.
                DxfFile.ReleaseTextStash();
            }

            LookForStop();

            list.AnnotativeSeen = _sawAnnotative || (older != null && older.AnnotativeSeen);
            list.PaperOrientationSeen = _sawPaperOrientation || (older != null && older.PaperOrientationSeen);

            // A list made whole grew by doubling: up to half of its arrays empty. A patch is sized as the list it patches.
            if (older == null)
            {
                list.TrimExcess();
            }

            if (isModel)
            {
                bool canCarryStale =
                    older != null && (layers == 0 || (changedLayers != null && changedLayers.Count > 0));
                UpdateModelCache(list, canCarryStale, handles, changedLayers);
            }

            return list;
        }

        private void UpdateModelCache(
            DisplayList2 list,
            bool patched,
            ISet<string> handles,
            IReadOnlyCollection<string> changedLayers
        )
        {
            bool hasHandles = handles != null && handles.Count > 0;
            bool hasLayers = changedLayers != null && changedLayers.Count > 0;

            if (
                !patched
                || (hasHandles && handles.Count > MaxStaleModelHandles)
                || (hasLayers && changedLayers.Count > MaxStaleModelLayers)
            )
            {
                _staleScaledModels = null;
            }
            else if ((_scaledModels != null && _scaledModels.Count > 0) || _staleScaledModels != null)
            {
                if (_staleScaledModels != null)
                {
                    List<string> evict = null;

                    foreach (KeyValuePair<string, StaleModelEntry> pair in _staleScaledModels)
                    {
                        if (_scaledModels != null && _scaledModels.ContainsKey(pair.Key))
                        {
                            continue;
                        }

                        StaleModelEntry entry = pair.Value;
                        entry.Age++;

                        if (entry.Age > MaxStaleModelAge)
                        {
                            evict = evict ?? new List<string>();
                            evict.Add(pair.Key);
                            continue;
                        }

                        if (hasHandles)
                        {
                            entry.Handles = entry.Handles ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            entry.Handles.UnionWith(handles);

                            if (entry.Handles.Count > MaxStaleModelHandles)
                            {
                                evict = evict ?? new List<string>();
                                evict.Add(pair.Key);
                                continue;
                            }
                        }

                        if (hasLayers)
                        {
                            entry.Layers = entry.Layers ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            entry.Layers.UnionWith(changedLayers);

                            if (entry.Layers.Count > MaxStaleModelLayers)
                            {
                                evict = evict ?? new List<string>();
                                evict.Add(pair.Key);
                            }
                        }
                    }

                    if (evict != null)
                    {
                        for (int i = 0; i < evict.Count; i++)
                        {
                            _staleScaledModels.Remove(evict[i]);
                        }
                    }
                }

                if (_scaledModels != null && _scaledModels.Count > 0)
                {
                    _staleScaledModels = _staleScaledModels
                        ?? new Dictionary<string, StaleModelEntry>(StringComparer.Ordinal);

                    foreach (KeyValuePair<string, DisplayList2> pair in _scaledModels)
                    {
                        _staleScaledModels[pair.Key] = new StaleModelEntry
                        {
                            List = pair.Value,
                            Handles = hasHandles
                                ? new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase)
                                : null,
                            Layers = hasLayers
                                ? new HashSet<string>(changedLayers, StringComparer.OrdinalIgnoreCase)
                                : null,
                            Age = 1,
                        };
                    }
                }

                if (_staleScaledModels != null && _staleScaledModels.Count > MaxStaleScaledModels)
                {
                    var keys = new List<string>(_staleScaledModels.Keys);
                    keys.Sort(
                        (a, b) =>
                        {
                            int cmp = _staleScaledModels[b].Age.CompareTo(_staleScaledModels[a].Age);
                            return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a, b);
                        }
                    );
                    int drop = _staleScaledModels.Count - MaxStaleScaledModels;

                    for (int i = 0; i < drop; i++)
                    {
                        _staleScaledModels.Remove(keys[i]);
                    }
                }

                if (_staleScaledModels != null && _staleScaledModels.Count == 0)
                {
                    _staleScaledModels = null;
                }
            }

            _modelCache = list;
            _scaledModels = null;
        }

        internal (int Entries, int MaxHandles) StaleScaledModelStats()
        {
            if (_staleScaledModels == null || _staleScaledModels.Count == 0)
            {
                return (0, 0);
            }

            int maxHandles = 0;

            foreach (StaleModelEntry entry in _staleScaledModels.Values)
            {
                int count = entry.Handles?.Count ?? 0;

                if (count > maxHandles)
                {
                    maxHandles = count;
                }
            }

            return (_staleScaledModels.Count, maxHandles);
        }

        private bool TryClaimStaleModel(string key, out StaleModelEntry entry)
        {
            if (_staleScaledModels != null && _staleScaledModels.TryGetValue(key, out entry))
            {
                _staleScaledModels.Remove(key);

                if (_staleScaledModels.Count == 0)
                {
                    _staleScaledModels = null;
                }

                return true;
            }

            entry = null;
            return false;
        }

        /// <summary>
        /// What an edit of the entities of some handles can change beyond them: the handles themselves, and the depth-0
        /// anonymous pictures those entities own and drew, so that a copy of a dimension or a block drawing its picture is
        /// drawn again when the original moves the picture, without redrawing sibling INSERTs of a shared named block that
        /// only hold nested anonymous blocks. Null where no handle is named.
        /// </summary>
        private static HashSet<string> KeysOf(DisplayList2 older, ISet<string> handles)
        {
            if (handles == null || handles.Count == 0)
            {
                return null;
            }

            var keys = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);

            for (int entry = 0; entry < older.ReadingRuns; entry++)
            {
                int own = older.OwnReadCount(entry);

                if (own == 0)
                {
                    continue;
                }

                string handle = older.RunHandle(older.ReadRun(entry));

                if (!string.IsNullOrEmpty(handle) && handles.Contains(handle))
                {
                    string[] reads = older.ReadOf(entry);

                    for (int i = 0; i < own; i++)
                    {
                        keys.Add(reads[i]);
                    }
                }
            }

            return keys;
        }

        /// <summary>
        /// Hands the summaries of block references' heights the older list holds on to the list an in-place patch made of it, as
        /// the other overload does for the keys and the runs a patch that walked the space found.
        /// </summary>
        private static void CarryBlockZ(DisplayList2 list, DisplayList2 older, ISet<string> handles, bool isModel)
        {
            if (!isModel || older.BlockZCache == null || older.BlockZCache.Count == 0)
            {
                return;
            }

            HashSet<string> keys = KeysOf(older, handles);
            CarryBlockZ(list, older, keys, RunsReading(older, keys), isModel);
        }

        /// <summary>
        /// Hands the summaries of block references' heights the older list holds (<see cref="DisplayList2.BlockZCache"/>, which the
        /// Intersection snap fills, 2.7 s for a block of 22 346 entities) on to the list a patch made of it, for every reference
        /// the edit did not name and no entity it named drew a picture of. An edit that changes a block's definition is no patch
        /// of this kind, it draws every entity of the space anew (see <c>CadDocument.Invalidate</c>), and so does an edit of a
        /// layout. A summary is of the block as the older list saw it and of the reference's own place, which the edit's
        /// handles name: those it names are dropped and made again by the next snap.
        /// </summary>
        private static void CarryBlockZ(
            DisplayList2 list,
            DisplayList2 older,
            HashSet<string> keys,
            bool[] reading,
            bool isModel
        )
        {
            if (!isModel || older.BlockZCache == null || older.BlockZCache.Count == 0)
            {
                return;
            }
            var kept = new Dictionary<string, object>(StringComparer.Ordinal);

            foreach (KeyValuePair<string, object> summary in older.BlockZCache)
            {
                if (keys == null || !keys.Contains(summary.Key))
                {
                    kept.Add(summary.Key, summary.Value);
                }
            }

            if (reading != null)
            {
                for (int run = 0; run < reading.Length; run++)
                {
                    string handle = reading[run] ? older.RunHandle(run) : null;

                    if (!string.IsNullOrEmpty(handle))
                    {
                        kept.Remove(handle);
                    }
                }
            }

            list.BlockZCache = kept;
        }

        /// <summary>The runs of the older list that read one of the keys an edit can have changed, marked; null where none did.</summary>
        private static bool[] RunsReading(DisplayList2 older, HashSet<string> keys)
        {
            if (keys == null)
            {
                return null;
            }

            bool[] reading = null;

            for (int entry = 0; entry < older.ReadingRuns; entry++)
            {
                foreach (string read in older.ReadOf(entry))
                {
                    if (keys.Contains(read))
                    {
                        reading = reading ?? new bool[older.RunCount];
                        reading[older.ReadRun(entry)] = true;
                        break;
                    }
                }
            }

            return reading;
        }

        /// <summary>Notes that the entity being drawn read an anonymous block or another entity, by its handle; <paramref name="own"/> marks an anonymous block drawn directly at depth 0, which an edit of this entity can change.</summary>
        private void Read(string handle, bool own = false)
        {
            if (_building == null || string.IsNullOrEmpty(handle))
            {
                return;
            }

            _runReads = _runReads ?? new List<string>();
            int at = -1;

            if (_runReadsIndex != null)
            {
                if (!_runReadsIndex.TryGetValue(handle, out at))
                {
                    at = -1;
                }
            }
            else
            {
                for (int i = 0; i < _runReads.Count; i++)
                {
                    if (string.Equals(_runReads[i], handle, StringComparison.OrdinalIgnoreCase))
                    {
                        at = i;
                        break;
                    }
                }
            }

            if (at < 0)
            {
                at = _runReads.Count;
                _runReads.Add(handle);

                if (_runReadsIndex != null)
                {
                    _runReadsIndex[handle] = at;
                }
                else if (_runReads.Count >= 8)
                {
                    _runReadsIndex = new Dictionary<string, int>(16, StringComparer.OrdinalIgnoreCase);

                    for (int i = 0; i < _runReads.Count; i++)
                    {
                        _runReadsIndex[_runReads[i]] = i;
                    }
                }
            }

            if (own && at >= _runOwnReads)
            {
                string swapped = _runReads[_runOwnReads];
                _runReads[at] = swapped;
                _runReads[_runOwnReads] = handle;

                if (_runReadsIndex != null)
                {
                    _runReadsIndex[swapped] = at;
                    _runReadsIndex[handle] = _runOwnReads;
                }

                _runOwnReads++;
            }
        }

        /// <summary>The handle of an entity of the space; null for none, or for one whose record cannot be read, which is drawn anew.</summary>
        private static string HandleOf(DxfEntity entity)
        {
            try
            {
                return entity?.Handle;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The handle of an entity given by its record; null for none, or for one whose record cannot be read, which is drawn anew.</summary>
        private static string HandleOf(DxfItem item)
        {
            try
            {
                return item.HandleForDisplay;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool SameHandle(string run, string handle) =>
            ReferenceEquals(run, handle) || string.Equals(run, handle, StringComparison.OrdinalIgnoreCase);

        /// <summary>How many runs ahead of the next one are looked at for an entity whose handle is not the next run's: an entity erased leaves its run just ahead of the entity that followed it.</summary>
        private const int Lookahead = 16;

        /// <summary>
        /// The most cells a MINSERT is drawn in, and the most pieces it adds to a display, as many as the entities an export
        /// of a drawing gives at most: a block of two lines in 1 000 columns by 1 000 rows is drawn whole, a billion cells
        /// are not.
        /// </summary>
        private const int MostArrayPieces = 2000000;

        /// <summary>How many runs passed over are kept to be looked at again, before the runs are looked up by handle instead.</summary>
        private const int MostSkipped = 64;

        /// <summary>
        /// The run of the older list that an entity of a handle is, -1 where it has none: the next run where the handle is its,
        /// else the first of the few runs ahead of it, else one passed over, else by the handle of every run, which is only made
        /// where the runs ahead are too many to look at. <paramref name="twice"/> is set where two runs share a handle, which
        /// cannot be told apart by it.
        /// </summary>
        private static int Locate(
            DisplayList2 older,
            string handle,
            int next,
            ref List<int> skipped,
            ref Dictionary<string, int> byHandle,
            out bool twice
        )
        {
            twice = false;
            int count = older.RunCount;

            if (next < count && SameHandle(older.RunHandle(next), handle))
            {
                return next;
            }

            if (byHandle == null)
            {
                int end = Math.Min(count, next + 1 + Lookahead);

                for (int i = next + 1; i < end; i++)
                {
                    if (SameHandle(older.RunHandle(i), handle))
                    {
                        skipped = skipped ?? new List<int>();

                        for (int passed = next; passed < i; passed++)
                        {
                            skipped.Add(passed);
                        }

                        return i;
                    }
                }

                if (end >= count && (skipped == null || skipped.Count <= MostSkipped))
                {
                    // Every run still ahead has been looked at: the entity is one of those passed over, or new.
                    if (skipped != null)
                    {
                        foreach (int passed in skipped)
                        {
                            if (SameHandle(older.RunHandle(passed), handle))
                            {
                                return passed;
                            }
                        }
                    }

                    return -1;
                }

                byHandle = RunsByHandle(older);

                if (byHandle == null)
                {
                    twice = true;
                    return -1;
                }
            }

            return byHandle.TryGetValue(handle, out int found) ? found : -1;
        }

        // The objects of the records of the space as they are drawn, one of each of the few classes aimed at each record in turn, where no
        // object is made for the record to keep: a display of a million entities kept 28 MB of objects it never read again.
        private readonly DxfEntity.Glance _glance = new DxfEntity.Glance();

        /// <summary>Draws an entity and closes its run: its record, where the entity is not made yet; the run is kept whether it draws or not.</summary>
        private void DrawRun(DxfEntity entity, DxfItem item, string handle, Frame root, DisplayList2 list, bool shown)
        {
            int start = list.Count;
            StartRun(list);

            try
            {
                Draw(entity ?? _glance.At(item), root, list, null, shown);
            }
            catch (Exception exception) when (!IsBuildCancellation(exception))
            {
                // One entity that cannot be drawn never stops the others.
            }

            if (_runHasZ && (_runMinZ != 0.0 || _runMaxZ != 0.0))
            {
                list.AddRunZ(handle, _runMinZ, _runMaxZ);
            }

            int[] overflowMany =
                _runOverflowMany != null && _runOverflowMany.Count > 0 ? _runOverflowMany.ToArray() : null;
            list.AddRun(
                handle,
                start,
                _runLayers,
                _runReads?.ToArray(),
                _runOwnReads,
                _runOverflowSingle,
                overflowMany
            );
            list.AddSplice(TakeRunSplice());
        }

        private void NoteRunZ(double z, Frame frame)
        {
            if (double.IsNaN(z) || double.IsInfinity(z))
            {
                return;
            }

            NoteWorldZ(frame.ZOffset + z * frame.ZScale);
        }

        private void NotePointZ(GeoPoint3 point, Frame frame)
        {
            GeoTransform3 m = frame.Transform3D;

            if (m == null)
            {
                NoteRunZ(point.Z, frame);
                return;
            }

            NoteWorldZ(m[2, 0] * point.X + m[2, 1] * point.Y + m[2, 2] * point.Z + m[2, 3]);
        }

        private void NoteBoxZ(GeoAabb3 box, Frame frame)
        {
            if (box.IsEmpty)
            {
                return;
            }

            GeoTransform3 m = frame.Transform3D;

            if (m == null)
            {
                NoteRunZ(box.Min.Z, frame);
                NoteRunZ(box.Max.Z, frame);
                return;
            }

            double zx = m[2, 0];
            double zy = m[2, 1];
            double zz = m[2, 2];
            double zt = m[2, 3];
            double minZ =
                (zx >= 0.0 ? zx * box.Min.X : zx * box.Max.X)
                + (zy >= 0.0 ? zy * box.Min.Y : zy * box.Max.Y)
                + (zz >= 0.0 ? zz * box.Min.Z : zz * box.Max.Z)
                + zt;
            double maxZ =
                (zx >= 0.0 ? zx * box.Max.X : zx * box.Min.X)
                + (zy >= 0.0 ? zy * box.Max.Y : zy * box.Min.Y)
                + (zz >= 0.0 ? zz * box.Max.Z : zz * box.Min.Z)
                + zt;
            NoteWorldZ(minZ);
            NoteWorldZ(maxZ);
        }

        private void NoteWorldZ(double worldZ)
        {
            if (double.IsNaN(worldZ) || double.IsInfinity(worldZ))
            {
                return;
            }

            DisplayBuilder target = _host;

            if (target == null)
            {
                target = this;

                if (_building != null)
                {
                    NoteChainHeight(worldZ);
                }
            }
            else
            {
                while (target._host != null)
                {
                    target = target._host;
                }
            }

            if (!target._runHasZ)
            {
                target._runHasZ = true;
                target._runMinZ = worldZ;
                target._runMaxZ = worldZ;
            }
            else
            {
                if (worldZ < target._runMinZ)
                {
                    target._runMinZ = worldZ;
                }

                if (worldZ > target._runMaxZ)
                {
                    target._runMaxZ = worldZ;
                }
            }
        }

        private void NoteRunOverflowLayer(int index)
        {
            if (_runOverflowSingle < 0)
            {
                _runOverflowSingle = index;
                return;
            }

            if (_runOverflowSingle == index)
            {
                return;
            }

            if (_runOverflowMany == null)
            {
                _runOverflowMany = new List<int>(4) { _runOverflowSingle, index };
                return;
            }

            if (_runOverflowMany.Count == 0)
            {
                _runOverflowMany.Add(_runOverflowSingle);
                _runOverflowMany.Add(index);
                return;
            }

            if (!_runOverflowMany.Contains(index))
            {
                _runOverflowMany.Add(index);
            }
        }

        /// <summary>The most entities an edit may name for a patch to find their places among the runs, each by a walk of the block's records.</summary>
        private const int MostNamed = 12;

        /// <summary>
        /// Draws a space again from the list made of it, without walking its entities, where the entities are the ones the
        /// list was made from but for those erased and those added: the list kept the block's records and their version, which
        /// counts each entity added and each erased, and an entity added stands last. Then the run of an entity is the run at
        /// its place, allowing for the runs of those erased, so that the entities an edit names, those that read a layer it
        /// changed and those that read what the named ones drew are found by their places, drawn again and the runs between
        /// them taken by stretches, the entities added drawn last. False, with nothing done, where that cannot be known: no
        /// handle index to find the named entities by, many of them, an entity added or erased that no handle names, one with no
        /// handle, or an MTEXT that lists linked columns, which the walk of the block leaves out. Where the block has a draw
        /// order <paramref name="table"/> and the list was drawn in the order of that table as it stands now, the runs are not
        /// at the places of the entities: each is found by its handle, and an entity added stands last only where the table
        /// gives it a sort handle that puts it there (<see cref="DrawOrderStamp.StandsLast"/>); a list drawn in any other order
        /// is not patched so, nor one in which an entity at the end of the block already has a run (an entity put back at its
        /// place by OOPS is counted as added), one named that has none, or two runs share the handle of an entity to draw again.
        /// One write of the order is patched all the same: the one that put the entities added just above one entity
        /// (<see cref="CadDocument.Placed"/>), whose runs are drawn after its run.
        /// </summary>
        private bool TryPatchInPlace(
            DxfBlockTableRecord space,
            DisplayList2 older,
            DisplayList2 list,
            ISet<string> handles,
            ulong layers,
            bool[] overflowChanged,
            ICollection<string> renamedFrom,
            Frame root,
            DxfDrawOrderTable table,
            LayerSplice splice
        )
        {
            DxfSpace entities = space.EntitySpace;
            DrawOrderStamp order = older.DrawOrder;

            if (
                entities == null
                || _document == null
                || !ReferenceEquals(older.SourceSpace, entities)
                || !older.IsTiled
                || older.UnnamedRuns != 0
            )
            {
                return false;
            }

            CadDrawPlaced placed = null;

            if (table == null ? order != null : order == null || !order.Is(table))
            {
                placed = _document.Placed;

                if (
                    table == null
                    || placed == null
                    || !ReferenceEquals(placed.Block, space)
                    || !ReferenceEquals(placed.Before, order?.Lineage)
                    || !ReferenceEquals(placed.After, DrawOrderStamp.LineageOf(table))
                    || (placed.Before == null && !InHandleOrder(older))
                )
                {
                    return false;
                }

                order = DrawOrderStamp.Of(table);
            }

            // Each entity added to the space or erased from it since the list was made moved the version by one, and an entity
            // added stands last: so how many were added and how many erased follow from the two counts, the entities added are
            // the last of the space, and the runs of those erased are the ones no entity stands at.
            int steps = entities.Version - older.SourceVersion;
            int gain = entities.Count - older.RunCount;

            if (steps < 0 || ((steps + gain) & 1) != 0)
            {
                return false;
            }

            int added = (steps + gain) / 2;
            int erased = (steps - gain) / 2;
            int head = entities.Count - added;

            if (added < 0 || erased < 0 || erased > MostNamed || head < 0 || head != older.RunCount - erased)
            {
                return false;
            }

            // An entity restored to its old place (OOPS) is no entity added at the end, though the version counts it so: the entities
            // at the end of the block are those added only where none of them has a run.
            if (table != null && added > 0 && !TailHasNoRun(older, entities, head))
            {
                return false;
            }

            // The place of the run after which the entities added are drawn: that of the entity they were put above.
            int above = -1;

            if (placed != null)
            {
                if (
                    added != placed.Made.Count
                    || !_document.TryPeekKept(placed.Original, out DxfItem original)
                    || original == null
                )
                {
                    return false;
                }

                for (int i = 0; i < added; i++)
                {
                    if (!SameHandle(HandleOf(entities[head + i]), placed.Made[i]))
                    {
                        return false;
                    }
                }

                List<int> found = RunsOf(older, new List<DxfItem> { original }, true);

                if (found == null || found.Count != 1)
                {
                    return false;
                }

                above = found[0];
            }

            // In the order of a table an entity added stands last only where its sort handle puts it there.
            for (int i = head; table != null && placed == null && i < entities.Count; i++)
            {
                if (!order.StandsLast(older, table, HandleOf(entities[i])))
                {
                    return false;
                }
            }

            HashSet<DxfItem> last = null;

            if (added > MostNamed)
            {
                last = new HashSet<DxfItem>();

                for (int i = head; i < entities.Count; i++)
                {
                    last.Add(entities[i]);
                }
            }

            var existing = new List<KeyValuePair<int, DxfItem>>();
            var gone = new List<DxfItem>();

            if (handles != null)
            {
                foreach (string handle in handles)
                {
                    if (!_document.TryPeekKept(handle, out DxfItem item))
                    {
                        return false;
                    }

                    if (item == null)
                    {
                        continue;
                    }

                    if (DxfBlockTableRecord.ListsLinkedColumns(item))
                    {
                        return false;
                    }

                    if (item.IsRemoved)
                    {
                        gone.Add(item);
                        continue;
                    }

                    // An entity added is drawn anew whatever is said of it; any other is found among the entities before them.
                    if (
                        added > 0
                        && (last != null ? last.Contains(item) : entities.IndexOf(item, head, entities.Count) >= 0)
                    )
                    {
                        continue;
                    }

                    // The place of the entity among the others, which in the order of a table is not that of its run: the run is
                    // found by the handle below.
                    int place = table != null ? 0 : entities.IndexOf(item, 0, head);

                    if (place >= 0)
                    {
                        if (existing.Count >= MostNamed)
                        {
                            return false;
                        }

                        existing.Add(new KeyValuePair<int, DxfItem>(place, item));
                    }
                }
            }

            // Any newly appended entity with linked columns requires a full walk so its column MTEXTs are not drawn twice.
            for (int i = head; i < entities.Count; i++)
            {
                if (DxfBlockTableRecord.ListsLinkedColumns(entities[i]))
                {
                    return false;
                }
            }

            // The runs of the entities erased, by their handles: one walk of the runs finds them all.
            List<int> goneRuns = gone.Count == 0 ? new List<int>() : RunsOf(older, gone, table != null);

            if (goneRuns == null || goneRuns.Count != erased)
            {
                return false;
            }

            // The run of an entity before the erased: its place plus the erased runs that stood at or before it; in the order of
            // a table, where the runs do not stand at the places, the run its handle is of.
            var dirty = new List<int>(goneRuns);
            int named = 0;

            if (table != null)
            {
                List<int> found =
                    existing.Count == 0
                        ? new List<int>()
                        : RunsOf(older, existing.ConvertAll(pair => pair.Value), true);

                // An entity the edit names that is not erased has a run, else it is not the entity the list was drawn from.
                if (found == null || found.Count != existing.Count)
                {
                    return false;
                }

                dirty.AddRange(found);
                named = dirty.Count;
            }
            else
            {
                foreach (KeyValuePair<int, DxfItem> pair in existing)
                {
                    int run = pair.Key;

                    foreach (int away in goneRuns)
                    {
                        if (away <= run)
                        {
                            run++;
                        }
                    }

                    if (!SameHandle(older.RunHandle(run), HandleOf(pair.Value)))
                    {
                        return false;
                    }

                    dirty.Add(run);
                }
            }

            // The runs the edit names or whose reads it changed: drawn whole, whatever layers were switched with it.
            var edited = splice == null ? null : new HashSet<int>(dirty);
            bool[] readsKey = RunsReading(older, KeysOf(older, handles));

            if (readsKey != null)
            {
                for (int run = 0; run < readsKey.Length; run++)
                {
                    if (readsKey[run])
                    {
                        dirty.Add(run);
                        edited?.Add(run);
                    }
                }
            }

            // An entity of a layer that is switched off or frozen draws nothing: a run that read that layer alone, and no other,
            // is made again as an empty run, as Draw would make it, by the copy of the runs between the runs drawn again, and
            // is not among them (unless an edit names it).
            ulong hidden = 0;
            bool[] overflowHidden = null;

            if (layers != 0)
            {
                // What read a name a layer was renamed from may be on another name now, and shown, though a hidden layer has
                // taken the old one.
                // A layer thawed that is off still is another matter: what was frozen on it read it alone, though a reference
                // on it may show what it holds on other layers now.
                bool Hidden(string name) =>
                    !IsLayerVisible(name) && !(renamedFrom?.Contains(name) ?? false) && !Thawed(older.Looks, name);

                ulong lowLayers = overflowChanged != null ? (layers & ~DisplayList2.OverflowLayerBit) : layers;
                hidden = lowLayers != 0 ? older.LayerMaskWhere(Hidden, lowLayers) : 0;
                overflowHidden = overflowChanged != null ? older.OverflowLayerSetWhere(Hidden, overflowChanged) : null;
                older.AddRunsReading(layers, dirty, hidden, overflowChanged, overflowHidden);
            }

            bool beyond = dirty.Count > named;

            // The runs that read a layer come in order, and are most of them where a layer is switched.
            for (int i = 1; i < dirty.Count; i++)
            {
                if (dirty[i - 1] > dirty[i])
                {
                    dirty.Sort();
                    break;
                }
            }

            // In the order of a table the entity of a run is found by its handle, before anything is drawn. The runs the edit names
            // are known to be of a handle of their own (RunsOf); those that read a layer or what was named are not, and where two
            // runs share a handle one entity cannot be told from the other.
            Dictionary<int, DxfItem> again = null;

            if (table != null)
            {
                if (beyond && RunsByHandle(older) == null)
                {
                    return false;
                }

                again = new Dictionary<int, DxfItem>();

                foreach (int run in dirty)
                {
                    if (again.ContainsKey(run) || goneRuns.Contains(run))
                    {
                        continue;
                    }

                    if (
                        !_document.TryPeekKept(older.RunHandle(run), out DxfItem found)
                        || found == null
                        || found.IsRemoved
                    )
                    {
                        return false;
                    }

                    again[run] = found;
                }
            }

            int taken = 0;
            int before = -1;

            void DrawAdded()
            {
                for (int i = head; i < entities.Count; i++)
                {
                    DxfItem fresh = entities[i];
                    DrawRun(null, fresh, HandleOf(fresh), root, list, false);
                }
            }

            // The runs before a place, as they are; the entities put above one of them after its run.
            void CopyTo(int end)
            {
                if (above >= taken && above < end)
                {
                    list.CopyRunsHiding(older, taken, above + 1 - taken, hidden, overflowHidden);
                    DrawAdded();
                    taken = above + 1;
                }

                list.CopyRunsHiding(older, taken, end - taken, hidden, overflowHidden);
            }

            foreach (int run in dirty)
            {
                if (run == before)
                {
                    continue;
                }

                before = run;
                CopyTo(run);

                if (splice != null && !edited.Contains(run))
                {
                    int place = run;

                    foreach (int away in goneRuns)
                    {
                        if (away < run)
                        {
                            place--;
                        }
                    }

                    if (TrySplice(splice, run, null, table != null ? again[run] : entities[place], root, list))
                    {
                        taken = run + 1;

                        if (run == above)
                        {
                            DrawAdded();
                        }

                        continue;
                    }
                }

                // Drawn again, or gone: its points are those it keeps now, none for an entity erased.
                list.DropInsertions(older, run);
                list.NoteDropped(older, run);

                if (!goneRuns.Contains(run))
                {
                    int current = run;

                    foreach (int away in goneRuns)
                    {
                        if (away < run)
                        {
                            current--;
                        }
                    }

                    DxfItem redraw = table != null ? again[run] : entities[current];
                    DrawRun(null, redraw, HandleOf(redraw), root, list, false);
                }

                taken = run + 1;

                if (run == above)
                {
                    DrawAdded();
                }
            }

            CopyTo(older.RunCount);

            // Any other entity added stands last, in the order they were added.
            if (placed == null)
            {
                DrawAdded();
            }

            if (list.IsTiled && list.RunCount == entities.Count)
            {
                list.SourceSpace = entities;
                list.SourceVersion = entities.Version;
            }

            list.DrawOrder = order;
            list.PatchedInPlace = true;
            return true;
        }

        /// <summary>
        /// Whether the runs of a list stand in the order of their handles, as a table with no other order draws them: a list
        /// drawn with no table follows the block, which a file may write otherwise.
        /// </summary>
        private static bool InHandleOrder(DisplayList2 list)
        {
            ulong last = 0UL;

            for (int run = 0; run < list.RunCount; run++)
            {
                if (
                    !ulong.TryParse(
                        list.RunHandle(run),
                        NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture,
                        out ulong handle
                    )
                    || handle <= last
                )
                {
                    return false;
                }

                last = handle;
            }

            return true;
        }

        /// <summary>
        /// A quick look at whether an entity's handle can be one of those an edit named, by its last two letters: false is
        /// sure, true is to be asked of the set. Handles are told apart by their letters whatever the case, as the set tells
        /// them, so a handle with a letter beyond ASCII is always asked.
        /// </summary>
        private sealed class HandleFilter
        {
            private readonly bool[] _ends = new bool[1024];
            private readonly bool _always;

            public HandleFilter(IEnumerable<string> handles)
            {
                foreach (string handle in handles)
                {
                    if (
                        handle == null
                        || handle.Length < 2
                        || handle[handle.Length - 1] >= 0x80
                        || handle[handle.Length - 2] >= 0x80
                    )
                    {
                        _always = true;
                        return;
                    }

                    _ends[Key(handle)] = true;
                }
            }

            public bool MayContain(string handle)
            {
                if (
                    _always
                    || handle.Length < 2
                    || handle[handle.Length - 1] >= 0x80
                    || handle[handle.Length - 2] >= 0x80
                )
                {
                    return true;
                }

                return _ends[Key(handle)];
            }

            private static int Key(string handle) =>
                ((handle[handle.Length - 1] & 0x1F) << 5) | (handle[handle.Length - 2] & 0x1F);
        }

        /// <summary>
        /// The runs of the older list that stand for some entities, in order, found in one walk of the runs by the handles the
        /// entities have; null where one has none. An entity that has no run is simply not among them. Where
        /// <paramref name="whole"/> is set every run is looked at, and null is given where two runs share a handle of one of the
        /// entities, which a run cannot then be told from.
        /// </summary>
        private static List<int> RunsOf(DisplayList2 older, List<DxfItem> items, bool whole = false)
        {
            var handles = new List<string>(items.Count);

            foreach (DxfItem item in items)
            {
                string handle = HandleOf(item);

                if (string.IsNullOrEmpty(handle))
                {
                    return null;
                }

                handles.Add(handle);
            }

            var filter = new HandleFilter(handles);
            var runs = new List<int>(handles.Count);
            bool[] met = whole ? new bool[handles.Count] : null;

            for (int run = 0; run < older.RunCount && (whole || runs.Count < handles.Count); run++)
            {
                string handle = older.RunHandle(run);

                if (!filter.MayContain(handle))
                {
                    continue;
                }

                for (int i = 0; i < handles.Count; i++)
                {
                    if (SameHandle(handle, handles[i]))
                    {
                        if (whole && met[i])
                        {
                            return null;
                        }

                        if (whole)
                        {
                            met[i] = true;
                        }

                        runs.Add(run);
                        break;
                    }
                }
            }

            return runs;
        }

        /// <summary>
        /// Whether none of the entities at the end of a space, from <paramref name="head"/>, has a run in the older list: those
        /// the version counts as added are then added. False too where one has no handle.
        /// </summary>
        private static bool TailHasNoRun(DisplayList2 older, DxfSpace entities, int head)
        {
            if (entities.Count - head <= MostNamed)
            {
                var tail = new List<DxfItem>(entities.Count - head);

                for (int i = head; i < entities.Count; i++)
                {
                    tail.Add(entities[i]);
                }

                List<int> met = RunsOf(older, tail);
                return met != null && met.Count == 0;
            }

            var handles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = head; i < entities.Count; i++)
            {
                string handle = HandleOf(entities[i]);

                if (string.IsNullOrEmpty(handle))
                {
                    return false;
                }

                handles.Add(handle);
            }

            for (int run = 0; run < older.RunCount; run++)
            {
                string handle = older.RunHandle(run);

                if (!string.IsNullOrEmpty(handle) && handles.Contains(handle))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The place of each run by its handle; null where two runs share a handle.</summary>
        private static Dictionary<string, int> RunsByHandle(DisplayList2 older)
        {
            var byHandle = new Dictionary<string, int>(older.RunCount, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < older.RunCount; i++)
            {
                string handle = older.RunHandle(i);

                if (string.IsNullOrEmpty(handle))
                {
                    continue;
                }

                if (byHandle.ContainsKey(handle))
                {
                    return null;
                }

                byHandle[handle] = i;
            }

            return byHandle;
        }

        /// <summary>
        /// The entities of a block in the order they are drawn: that of its draw order (SORTENTSTABLE, as DRAWORDER writes it),
        /// the back first, or the order of the block where it has none. Read once a build for each block, so that a block
        /// inserted 8 000 times is listed once, not 8 000 times; null where the block cannot be listed whole, to be walked as
        /// it stands each time.
        /// </summary>
        private BlockContent ContentOf(DxfBlockTableRecord block)
        {
            if (ReferenceEquals(block, _lastBlock))
            {
                return _lastContent;
            }

            // A block of a file with no table of block records, one of R12 or written by hand, has no handle: it is kept by its
            // name, which no other block of a drawing has, and not listed again for each INSERT of it.
            string handle = block.Handle ?? NameKeyOf(block);

            if (handle != null && _orders.TryGetValue(handle, out BlockContent known))
            {
                _lastBlock = block;
                _lastContent = known;
                return known;
            }

            IReadOnlyList<DxfEntity> ordered = null;

            if (UsesDrawOrder)
            {
                try
                {
                    ordered = block.DrawOrderTable?.GetFullDrawOrder();
                }
                catch (Exception)
                {
                    // A draw order that cannot be read leaves the block in its own order.
                }
            }

            if (ordered == null)
            {
                try
                {
                    // Listed one by one, the stop looked at every 4 096: making the million entity objects of a large space is
                    // 0.6 s of the opening before its first entity is drawn.
                    var listed = new List<DxfEntity>();

                    foreach (DxfEntity entity in block)
                    {
                        if ((listed.Count & ReportEvery) == 0)
                        {
                            LookForStop();
                        }

                        listed.Add(entity);
                    }

                    ordered = listed;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception)
                {
                    ordered = null;
                }
            }

            BlockContent content =
                ordered == null ? null : new BlockContent(ordered, IsAnonymous(block), IsAnonymousU(block));

            if (handle != null)
            {
                _orders[handle] = content;
                _lastBlock = block;
                _lastContent = content;
            }

            return content;
        }

        /// <summary>The key a block with no handle is kept by in <see cref="_orders"/>: its name after a character no handle has; null where the block has none.</summary>
        private static string NameKeyOf(DxfBlockTableRecord block)
        {
            try
            {
                string name = block.Name;
                return name == null ? null : "\u0001" + name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Whether a block is anonymous (*D1, *T2, *U3): flagged so, or named with a star.</summary>
        private static bool IsAnonymous(DxfBlockTableRecord block)
        {
            try
            {
                return block.IsAnonymous
                    || (block.Name != null && block.Name.StartsWith("*", StringComparison.Ordinal));
            }
            catch (Exception)
            {
                return true;
            }
        }

        /// <summary>Whether a block is an anonymous <c>*U</c> block (as associative arrays and dynamic blocks use).</summary>
        private static bool IsAnonymousU(DxfBlockTableRecord block)
        {
            try
            {
                return block.Name != null && block.Name.StartsWith("*U", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>The entities of a block in the order they are drawn, and whether each is shown, worked out the first time an INSERT meets it.</summary>
        private sealed class BlockContent
        {
            public BlockContent(IReadOnlyList<DxfEntity> entities, bool isAnonymous, bool isAnonymousU)
            {
                Entities = entities;
                Shown = new sbyte[entities.Count];
                IsAnonymous = isAnonymous;
                IsAnonymousU = isAnonymousU;
            }

            public IReadOnlyList<DxfEntity> Entities { get; }

            public bool IsAnonymous { get; }

            public bool IsAnonymousU { get; }

            /// <summary>For each entity 1 where it is shown, -1 where it is hidden (group 60), 0 until known.</summary>
            public sbyte[] Shown { get; }

            /// <summary>Cached whole-block local bounds state for pre-draw clip culling during this build (0 unknown, 1 finite, 2 empty, 3 finite with text, -1 unbounded).</summary>
            public sbyte BlockBoundsState;

            /// <summary>Cached conservative local 2D box of this block when <see cref="BlockBoundsState"/> is 1 or 3.</summary>
            public DisplayBox LocalBounds;

            /// <summary>Per-entity cached local bounds state for pre-draw clip culling, allocated lazily when a clip is active.</summary>
            public sbyte[] EntityBoundsState;

            /// <summary>Per-entity cached conservative local 2D box, allocated alongside <see cref="EntityBoundsState"/>.</summary>
            public DisplayBox[] EntityBounds;

            /// <summary>
            /// Handles of anonymous blocks referenced directly or nested inside this block (including itself if anonymous),
            /// populated alongside bounded whole-block bounds so culling this block still records its nested reads; null for none.
            /// </summary>
            public string[] AnonymousReads;
        }

        private sealed class LayerState
        {
            public LayerState(DxfLayerTableRecord record, double defaultWeight, bool resolveAlpha)
            {
                Frozen = record.IsFrozen;
                Visible = !record.IsOff && !Frozen;
                Rgb = SafeRgb(record.Color);
                ColorIndex = IndexOfColor(record.Color);
                int weight = (int)record.LineWeight;
                LineWeight = weight >= 0 ? weight / 100.0 : defaultWeight;
                Linetype = record.LinetypeName ?? "Continuous";
                Alpha = resolveAlpha && record.Transparency.IsByAlpha ? record.Transparency.Alpha : (byte)255;
                Record = record;
                Plottable = record.IsPlottable && !IsNonPlottedLayer(record.Name);
                Overrides = record.IsDependent ? CadXrefLayers.Overrides(record) : null;
            }

            /// <summary>
            /// A layer of a drawing referenced as the drawing showing it keeps it: what that drawing changed (the bits of
            /// <see cref="CadXrefLayers"/>) from its record, the rest from the drawing referenced.
            /// </summary>
            public LayerState(LayerState shown, LayerState own, int overrides)
            {
                bool off = (overrides & CadXrefLayers.Off) != 0 ? shown.Record.IsOff : own.Record.IsOff;
                bool frozen = (overrides & CadXrefLayers.Frozen) != 0 ? shown.Record.IsFrozen : own.Record.IsFrozen;
                Frozen = frozen;
                Visible = !off && !frozen;
                Rgb = (overrides & CadXrefLayers.Color) != 0 ? shown.Rgb : own.Rgb;
                ColorIndex = (overrides & CadXrefLayers.Color) != 0 ? shown.ColorIndex : own.ColorIndex;
                LineWeight = (overrides & CadXrefLayers.LineWeight) != 0 ? shown.LineWeight : own.LineWeight;
                Linetype = (overrides & CadXrefLayers.Linetype) != 0 ? shown.Linetype : own.Linetype;
                Alpha = (overrides & CadXrefLayers.Transparency) != 0 ? shown.Alpha : own.Alpha;
                Plottable = (overrides & CadXrefLayers.Plot) != 0 ? shown.Plottable : own.Plottable;
                Record = shown.Record;
            }

            /// <summary>A layer as one viewport shows it: its colour, lineweight, linetype and transparency there.</summary>
            public LayerState(
                DxfLayerTableRecord record,
                DxfLayerViewportProperties look,
                double defaultWeight,
                bool resolveAlpha
            )
                : this(record, defaultWeight, resolveAlpha)
            {
                Rgb = SafeRgb(look.Color);
                ColorIndex = IndexOfColor(look.Color);
                int weight = (int)look.LineWeight;
                LineWeight = weight >= 0 ? weight / 100.0 : defaultWeight;
                Linetype = look.Linetype ?? "Continuous";
                Alpha = resolveAlpha && look.Transparency.IsByAlpha ? look.Transparency.Alpha : (byte)255;

                int vpOverrides = Overrides ?? 0;

                if (look.IsColorOverridden)
                {
                    vpOverrides |= CadXrefLayers.Color;
                }

                if (look.IsLineWeightOverridden)
                {
                    vpOverrides |= CadXrefLayers.LineWeight;
                }

                if (look.IsLinetypeOverridden)
                {
                    vpOverrides |= CadXrefLayers.Linetype;
                }

                if (resolveAlpha && look.IsTransparencyOverridden)
                {
                    vpOverrides |= CadXrefLayers.Transparency;
                }

                if (vpOverrides != 0)
                {
                    Overrides = vpOverrides;
                }
            }

            public bool Visible { get; }

            /// <summary>Whether the layer is frozen, which hides all a reference on it holds, where off hides only what is on the layer.</summary>
            public bool Frozen { get; }

            /// <summary>
            /// Whether an entity on this layer is plotted: its Plot is on. Defpoints never is, as AutoCAD 2021 has it: it refuses a
            /// drawing that gives Defpoints a Plot of on ("Invalid AcDbLayerTableRecord plot flag for DEFPOINTS layer").
            /// </summary>
            public bool Plottable { get; }

            public int Rgb { get; }

            /// <summary>The colour index of the layer's colour, 1 to 255; nought where it is a true colour.</summary>
            public int ColorIndex { get; }

            public double LineWeight { get; }

            public string Linetype { get; }

            public byte Alpha { get; }

            public DxfLayerTableRecord Record { get; }

            /// <summary>For a layer of an external reference, the properties the drawing changed of it; null where it keeps none, or is the drawing's own.</summary>
            public int? Overrides { get; }

            /// <summary>Whether an entity on this layer is drawn as on another: both shown or both hidden, of one colour, lineweight, opacity and linetype.</summary>
            public bool DrawsAs(LayerState other) =>
                Visible == other.Visible
                && Frozen == other.Frozen
                && Plottable == other.Plottable
                && Rgb == other.Rgb
                && ColorIndex == other.ColorIndex
                && LineWeight.Equals(other.LineWeight)
                && Alpha == other.Alpha
                && string.Equals(Linetype, other.Linetype, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class Frame
        {
            public Frame(Affine2 matrix, double defaultLineWeight = 0.25)
            {
                Matrix = matrix;
                BlockRgb = 0xFFFFFF;
                BlockColorIndex = 7;
                BlockLineWeight = defaultLineWeight;
                BlockLinetype = "Continuous";
            }

            public Affine2 Matrix { get; set; }

            /// <summary>This frame with a transformation in the plane applied before its own, for what an overrule draws.</summary>
            public Frame Under(Affine2 moved)
            {
                var made = (Frame)MemberwiseClone();
                made.Matrix = moved.Then(Matrix);
                made.Turn = null;
                return made;
            }

            /// <summary>How the frame's reference stands, for the quadrants of its circles; read when the first one asks.</summary>
            public FrameTurn? Turn { get; set; }

            public string RootHandle { get; set; }

            public string BlockLayer { get; set; }

            /// <summary>Whether the block this frame draws is on a layer whose Plot is off, or stands in one that is: all it draws is left out of a plot, as AutoCAD leaves it, whatever layer its entities are on.</summary>
            public bool NotPlotted { get; set; }

            public int BlockRgb { get; set; }

            /// <summary>The colour index of <see cref="BlockRgb"/>, as <see cref="DisplayStyle.ColorIndex"/>; nought where it has none.</summary>
            public int BlockColorIndex { get; set; }

            public double BlockLineWeight { get; set; }

            public byte BlockAlpha { get; set; } = 255;

            public string BlockLinetype { get; set; }

            /// <summary>The plot style of the reference whose block this frame draws (<see cref="PlotStyleToken"/>); null outside a block and in a drawing of colour-dependent styles.</summary>
            public string BlockPlotStyle { get; set; }

            /// <summary>The builder whose linetype table owns <see cref="BlockLinetype"/>; null for the builder drawing the entity.</summary>
            public DisplayBuilder BlockLinetypeSource { get; set; }

            /// <summary>
            /// Whether this is the frame of the model space of a referenced drawing inserted in a space, directly or through
            /// other references: AutoCAD draws its annotative objects at the scale of the space, as the space's own.
            /// </summary>
            public bool IsReferencedSpace { get; set; }

            /// <summary>The frame of the block this one stands in; null on the frame of the entities of the space itself.</summary>
            public Frame Parent { get; private set; }

            /// <summary>The block whose entities this frame draws, set by <see cref="DrawBlock"/>; null for a frame that draws no block (the space, an xref, the attributes of a reference).</summary>
            public DxfBlockTableRecord Block { get; set; }

            /// <summary>Tells whether <paramref name="block"/> is one of the blocks this frame stands in or draws: a block that holds an INSERT of itself, directly or through others, as a damaged file can.</summary>
            public bool Holds(DxfBlockTableRecord block)
            {
                for (Frame frame = this; frame != null; frame = frame.Parent)
                {
                    if (ReferenceEquals(frame.Block, block))
                    {
                        return true;
                    }
                }

                return false;
            }

            public int Depth { get; set; }

            /// <summary>Cumulative Z translation of enclosing blocks into world space.</summary>
            public double ZOffset { get; set; }

            /// <summary>Cumulative Z scale of enclosing blocks into world space.</summary>
            public double ZScale { get; set; } = 1.0;

            /// <summary>Full 3D block-to-world transform when any enclosing block or xref has a non-Z normal; null on flat frames.</summary>
            public GeoTransform3 Transform3D { get; set; }

            /// <summary>
            /// The clipping planes (XCLIP Clipdepth) of the references this block stands in, in the coordinates of its own
            /// entities; null where none has any.
            /// </summary>
            public IReadOnlyList<DxfSpatialFilter.Slab> Slabs { get; set; }

            public GeoTransform3 WorldTransform3D() => Transform3D ?? LiftAffine3D(Matrix, ZScale, ZOffset);

            public Frame Child(Affine2 matrix) =>
                new Frame(matrix, BlockLineWeight)
                {
                    RootHandle = RootHandle,
                    BlockLayer = BlockLayer,
                    NotPlotted = NotPlotted,
                    BlockRgb = BlockRgb,
                    BlockColorIndex = BlockColorIndex,
                    BlockAlpha = BlockAlpha,
                    BlockLinetype = BlockLinetype,
                    BlockPlotStyle = BlockPlotStyle,
                    BlockLinetypeSource = BlockLinetypeSource,
                    Depth = Depth + 1,
                    Parent = this,
                    ZOffset = ZOffset,
                    ZScale = ZScale,
                    Transform3D = Transform3D,
                };
        }

        private static GeoTransform3 LiftAffine3D(Affine2 m, double zScale, double zOffset) =>
            new GeoTransform3(
                new double[4, 4]
                {
                    { m.A, m.C, 0.0, m.E },
                    { m.B, m.D, 0.0, m.F },
                    { 0.0, 0.0, zScale, zOffset },
                    { 0.0, 0.0, 0.0, 1.0 },
                }
            );

        private static void ApplyChildZ(
            Frame parent,
            Frame inner,
            Affine2 placed,
            double zOffset,
            double zScale,
            GeoTransform3 placed3D
        )
        {
            if (parent.Transform3D == null && placed3D == null)
            {
                inner.ZOffset = parent.ZOffset + zOffset * parent.ZScale;
                inner.ZScale = parent.ZScale * zScale;
                inner.Transform3D = null;
                return;
            }

            GeoTransform3 child3D = placed3D ?? LiftAffine3D(placed, zScale, zOffset);
            GeoTransform3 world3D = parent.WorldTransform3D().Multiply(child3D);
            inner.Transform3D = world3D;
            inner.ZOffset = world3D[2, 3];
            inner.ZScale = world3D[2, 2];
        }

        private Frame ChildFrame(
            Frame frame,
            Affine2 matrix,
            DxfEntity owner,
            string handle,
            string layerName,
            LayerState layer,
            DisplayStyle style
        )
        {
            string blockLinetype = LinetypeOf(owner, frame, layer, out DisplayBuilder linetypeSource);
            Frame inner = frame.Child(matrix);
            inner.RootHandle = handle;
            inner.BlockLayer = layerName;
            inner.NotPlotted |= !Plots(layerName);
            inner.BlockRgb = style.Rgb;
            inner.BlockColorIndex = style.ColorIndex;
            inner.BlockLineWeight = style.LineWeight;
            inner.BlockAlpha = style.Alpha;
            inner.BlockLinetype = blockLinetype;
            inner.BlockLinetypeSource = linetypeSource ?? this;
            inner.BlockPlotStyle =
                owner == null || (_byColor ?? (_byColor = _database.PlotStyleMode)).Value
                    ? frame.BlockPlotStyle
                    : PlotStyleToken(owner, frame.BlockPlotStyle, Prefixed(owner.Layer ?? "0"));
            return inner;
        }

        /// <summary>
        /// What names the plot style of an entity, as AutoCAD 2021 plots the objects of blocks: its own style; by ByBlock that
        /// of the reference it is in (Normal outside one); by ByLayer its layer's. The layer of a reference is its own, layer 0
        /// too (<paramref name="layer"/>), while that of an object on layer 0 is the one it is drawn on (empty).
        /// </summary>
        private string PlotStyleToken(DxfEntity entity, string block, string layer)
        {
            // The entities of a block are asked once for every reference to it: what they hold is read once a build.
            if (!_ownPlotStyles.TryGetValue(entity.Item, out (string Type, string Token) own))
            {
                DxfFile file = entity.Item.File;
                string held = file.CommonValueOf(entity.Item, 380)?.Trim();
                string named = held == null || held == "3" ? file.CommonValueOf(entity.Item, 390)?.Trim() : null;
                _ownPlotStyles.Add(entity.Item, own = (held, named == null ? null : TokenOfHandle(named)));
            }

            string type = own.Type;

            if (type == "1")
            {
                return block ?? CadPlotStyleResolver.NormalToken;
            }

            if (type == "2")
            {
                return CadPlotStyleResolver.NormalToken;
            }

            if (own.Token != null)
            {
                return own.Token;
            }

            if (layer.Length == 0)
            {
                return string.Empty;
            }

            if (!_layerTokens.TryGetValue(layer, out string token))
            {
                _layerTokens.Add(layer, token = CadPlotStyleResolver.LayerToken + layer);
            }

            return token;
        }

        private readonly Dictionary<string, string> _layerTokens = new Dictionary<string, string>(
            StringComparer.Ordinal
        );

        private readonly Dictionary<DxfItem, (string Type, string Token)> _ownPlotStyles =
            new Dictionary<DxfItem, (string Type, string Token)>();

        // A handle of the drawing drawn stays one, its name looked up as the plot is made. A referenced drawing's handles mean
        // nothing in the host, so its style goes by name.
        private string TokenOfHandle(string handle)
        {
            if (ReferenceEquals(_database, _document.Database))
            {
                return CadPlotStyleResolver.HandleToken + handle;
            }

            foreach (
                DxfDBDictionaryEntry entry in (IEnumerable<DxfDBDictionaryEntry>)_database.PlotStyleNameDictionary
                    ?? Array.Empty<DxfDBDictionaryEntry>()
            )
            {
                if (string.Equals(entry.Value?.Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    return CadPlotStyleResolver.NameToken + entry.Key;
                }
            }

            return CadPlotStyleResolver.NormalToken;
        }

        // Whether the drawing plots by colour, read once a build: the header is asked for every reference otherwise.
        private bool? _byColor;

        // A style as above, saying what names its plot style: one object for each of the two.
        private DisplayStyle WithPlotStyle(DisplayStyle style, string plotStyle)
        {
            if (plotStyle == null)
            {
                return style;
            }

            if (!_plotStyled.TryGetValue((style, plotStyle), out DisplayStyle named))
            {
                named = new DisplayStyle(style.Rgb, style.LineWeight, style.Dashes, style.DashPhase)
                {
                    ColorIndex = style.ColorIndex,
                    Alpha = style.Alpha,
                    PlotStyle = plotStyle,
                };
                _plotStyled.Add((style, plotStyle), named);
            }

            return named;
        }

        private readonly Dictionary<(DisplayStyle, string), DisplayStyle> _plotStyled =
            new Dictionary<(DisplayStyle, string), DisplayStyle>();

        private static string LinetypeOf(DxfEntity entity, Frame frame, LayerState layer, out DisplayBuilder source)
        {
            source = null;
            string linetype = entity?.Linetype;

            if (
                string.IsNullOrEmpty(linetype) || string.Equals(linetype, "ByLayer", StringComparison.OrdinalIgnoreCase)
            )
            {
                return layer != null ? layer.Linetype : "Continuous";
            }

            if (string.Equals(linetype, "ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                source = frame.BlockLinetypeSource;
                return frame.BlockLinetype;
            }

            return linetype;
        }

        private static int SafeRgb(DxfColor color)
        {
            if (color == null)
            {
                return 0xFFFFFF;
            }

            return color.ColorValue & 0xFFFFFF;
        }

        /// <summary>The colour index a colour is set by, for a plot style table: 1 to 255 for a colour of the index, 7 where absent, nought for a true colour, BYLAYER or BYBLOCK.</summary>
        private static int IndexOfColor(DxfColor color) =>
            color == null ? 7
            : (color.IsByAci || color.IsForeground) && color.ColorIndex >= 1 && color.ColorIndex <= 255
                ? color.ColorIndex
            : 0;

        private string LayerOf(DxfEntity entity, Frame frame)
        {
            string layer = entity.Layer ?? "0";
            string name = layer == "0" && frame.BlockLayer != null ? frame.BlockLayer : Prefixed(layer);

            // Read from the entity's groups, the name is a new string each time: kept once for each name, the items of a
            // drawing of 100 000 entities share four strings and not 100 000 (3.2 MB).
            if (!_layerNames.TryGetValue(name, out string shared))
            {
                shared = name;
                _layerNames.Add(name, name);
            }

            return shared;
        }

        /// <summary>
        /// The layer of an entity as <see cref="LayerOf"/> names it and <see cref="LayerNamed"/> finds it, with its bit in the
        /// list being built, from the slots of the layers drawn last where the string its record gave for the layer is one of them.
        /// </summary>
        private LayerSlot LayerSlotOf(DxfEntity entity, Frame frame)
        {
            string raw = entity.Item.Layer;
            string block = frame.BlockLayer;
            LayerSlot[] slots = _layerSlots;

            for (int i = 0; i < slots.Length; i++)
            {
                LayerSlot found = slots[i];

                if (found == null)
                {
                    break;
                }

                if (ReferenceEquals(found.Raw, raw) && (!found.UsesBlock || ReferenceEquals(found.Block, block)))
                {
                    return found;
                }
            }

            // Not among them: found the long way, into an empty slot or over the one longest kept.
            LayerSlot slot = slots[_layerSlotNext] ?? (slots[_layerSlotNext] = new LayerSlot());
            _layerSlotNext = (_layerSlotNext + 1) % slots.Length;
            slot.Raw = raw;
            slot.UsesBlock = (entity.Layer ?? "0") == "0";
            slot.Block = block;
            slot.Shared = LayerOf(entity, frame);
            slot.State = LayerNamed(slot.Shared);
            slot.Bit = 0;
            slot.HasBit = false;
            return slot;
        }

        /// <summary>The layer names met by <see cref="LayerOf"/>, each once, by their letters as they are: layers of another case are other names.</summary>
        private readonly Dictionary<string, string> _layerNames = new Dictionary<string, string>(
            StringComparer.Ordinal
        );

        private static void ResolveColor(DxfColor color, Frame frame, LayerState layer, out int rgb, out int index)
        {
            if (color == null || color.IsByLayer)
            {
                rgb = layer != null ? layer.Rgb : 0xFFFFFF;
                index = layer != null ? layer.ColorIndex : 7;
            }
            else if (color.IsByBlock)
            {
                rgb = frame.BlockRgb;
                index = frame.BlockColorIndex;
            }
            else
            {
                rgb = SafeRgb(color);
                index = IndexOfColor(color);
            }
        }

        private static byte ResolveAlpha(DxfEntity entity, Frame frame, LayerState layer)
        {
            DxfTransparency tr = entity.Transparency;

            if (tr.IsByAlpha)
            {
                return tr.Alpha;
            }

            if (tr.IsByBlock)
            {
                return frame.BlockAlpha;
            }

            return layer != null ? layer.Alpha : (byte)255;
        }

        private DisplayStyle StyleOf(DxfEntity entity, Frame frame, LayerState layer)
        {
            ResolveColor(entity.Color, frame, layer, out int rgb, out int index);
            byte alpha = _resolveAlpha ? ResolveAlpha(entity, frame, layer) : (byte)255;

            double weight;
            int raw = (int)entity.LineWeight;

            if (raw >= 0)
            {
                weight = raw / 100.0;
            }
            else if (raw == (int)DxfLineWeight.ByBlock)
            {
                weight = frame.BlockLineWeight;
            }
            else if (raw == (int)DxfLineWeight.ByLineWeightDefault)
            {
                weight = _defaultWeight;
            }
            else
            {
                weight = layer != null ? layer.LineWeight : _defaultWeight;
            }

            string linetype = LinetypeOf(entity, frame, layer, out DisplayBuilder linetypeSource);

            // The entity's own linetype scale is read only for a linetype that has dashes to scale.
            double[] dashes = null;
            bool reusedDashes = false;

            if (!IsContinuous(linetype))
            {
                double entityScale = entity.LinetypeScale;
                double resolvedScale =
                    (entityScale > 0.0 && !double.IsInfinity(entityScale) ? entityScale : 1.0)
                    * frame.Matrix.Scale
                    * ActiveModelSpaceLinetypeScale;
                dashes = (linetypeSource ?? this).DashesOf(linetype, resolvedScale, out reusedDashes);
            }

            if (dashes != null)
            {
                if (!reusedDashes || alpha != 255)
                {
                    return WithPlotStyle(
                        new DisplayStyle(rgb, weight, dashes) { ColorIndex = index, Alpha = alpha },
                        PlotStyleOf(entity, frame)
                    );
                }

                return WithPlotStyle(DashedStyleOf(rgb, weight, index, dashes), PlotStyleOf(entity, frame));
            }

            return WithPlotStyle(PlainStyleOf(rgb, weight, index, alpha), PlotStyleOf(entity, frame));
        }

        private string PlotStyleOf(DxfEntity entity, Frame frame) =>
            frame.BlockPlotStyle == null ? null : PlotStyleToken(entity, frame.BlockPlotStyle, string.Empty);

        private DisplayStyle DashedStyleOf(int rgb, double weight, int colorIndex, double[] dashes)
        {
            var key = new DashedStyleKey(rgb, weight, colorIndex, dashes);

            if (_lastDashedStyle != null && _lastDashedKey.Equals(key))
            {
                return _lastDashedStyle;
            }

            _dashedStyles = _dashedStyles ?? new Dictionary<DashedStyleKey, DisplayStyle>();

            if (!_dashedStyles.TryGetValue(key, out DisplayStyle style))
            {
                style = new DisplayStyle(rgb, weight, dashes) { ColorIndex = colorIndex };

                if (_dashedStyles.Count < MaxDashedStyles)
                {
                    _dashedStyles[key] = style;
                }
            }

            _lastDashedKey = key;
            _lastDashedStyle = style;
            return style;
        }

        private DashedStyleKey _lastDashedKey;
        private DisplayStyle _lastDashedStyle;

        private struct DashSlot
        {
            public double[] Pattern;
            public long FactorBits;
            public double[] Scaled;
        }

        private readonly struct DashedStyleKey : IEquatable<DashedStyleKey>
        {
            private readonly int _rgb;
            private readonly long _weight;
            private readonly int _index;
            private readonly double[] _dashes;

            public DashedStyleKey(int rgb, double weight, int colorIndex, double[] dashes)
            {
                _rgb = rgb;
                _index = colorIndex;
                _weight = BitConverter.DoubleToInt64Bits(weight);
                _dashes = dashes;
            }

            public bool Equals(DashedStyleKey other) =>
                _rgb == other._rgb
                && _index == other._index
                && _weight == other._weight
                && ReferenceEquals(_dashes, other._dashes);

            public override bool Equals(object obj) => obj is DashedStyleKey other && Equals(other);

            public override int GetHashCode() =>
                (((((_rgb * 397) ^ _index) * 397) ^ _weight.GetHashCode()) * 397) ^ RuntimeHelpers.GetHashCode(_dashes);
        }

        private static int DashSlotIndex(int patternHash, long factorBits)
        {
            int h = (patternHash * 397) ^ (int)factorBits ^ (int)(factorBits >> 32);
            return (int)(((uint)h * 2654435761u) >> 25);
        }

        /// <summary>
        /// A style of no dashes is one object for each colour, weight and opacity, not one for each item: a drawing of a million
        /// entities holds a few hundred, not four million. The styles the hatches and MTEXTs make of their own, a gradient's
        /// middle colour, the lines of a pattern and the runs of an MTEXT in a colour, are the same objects.
        /// </summary>
        private DisplayStyle PlainStyleOf(int rgb, double weight, int colorIndex = 0, byte alpha = 255)
        {
            var key = new PlainStyle(rgb, weight, colorIndex, alpha);

            // The entities that follow one another mostly share a colour and a weight: the style asked for last is answered as it was.
            if (_lastPlainStyle != null && _lastPlainKey.Equals(key))
            {
                return _lastPlainStyle;
            }

            if (!_plainStyles.TryGetValue(key, out DisplayStyle style))
            {
                style = new DisplayStyle(rgb, weight, null) { ColorIndex = colorIndex, Alpha = alpha };
                _plainStyles[key] = style;
            }

            _lastPlainKey = key;
            _lastPlainStyle = style;
            return style;
        }

        private PlainStyle _lastPlainKey;
        private DisplayStyle _lastPlainStyle;

        /// <summary>The colour, opacity and the bits of the weight of a style of no dashes.</summary>
        private readonly struct PlainStyle : IEquatable<PlainStyle>
        {
            private readonly int _rgb;
            private readonly long _weight;
            private readonly int _index;
            private readonly byte _alpha;

            public PlainStyle(int rgb, double weight, int colorIndex, byte alpha)
            {
                _rgb = rgb;
                _index = colorIndex;
                _alpha = alpha;
                _weight = BitConverter.DoubleToInt64Bits(weight);
            }

            public bool Equals(PlainStyle other) =>
                _rgb == other._rgb && _index == other._index && _alpha == other._alpha && _weight == other._weight;

            public override bool Equals(object obj) => obj is PlainStyle other && Equals(other);

            public override int GetHashCode() =>
                (((((_rgb * 397) ^ _index) * 397) ^ _alpha) * 397) ^ _weight.GetHashCode();
        }

        private static bool IsContinuous(string linetype) =>
            string.IsNullOrEmpty(linetype) || string.Equals(linetype, "Continuous", StringComparison.OrdinalIgnoreCase);

        private string _lastPatternLinetype;
        private double[] _lastPattern;
        private int _lastPatternHash;
        private string _lastDashLinetype;
        private long _lastDashScaleBits;
        private double[] _lastDashResult;

        private double[] DashesOf(string linetype, double scale, out bool reused)
        {
            reused = false;

            if (IsContinuous(linetype))
            {
                return null;
            }

            long scaleBits = BitConverter.DoubleToInt64Bits(scale);

            if (ReferenceEquals(linetype, _lastDashLinetype) && scaleBits == _lastDashScaleBits)
            {
                reused = _lastDashResult != null;
                return _lastDashResult;
            }

            double[] pattern;
            int patternHash;

            if (ReferenceEquals(linetype, _lastPatternLinetype))
            {
                pattern = _lastPattern;
                patternHash = _lastPatternHash;
            }
            else
            {
                if (!_dashes.TryGetValue(linetype, out pattern))
                {
                    pattern = null;
                    _document?.NoteLinetypeRead(linetype);

                    try
                    {
                        DxfLinetypeTableRecord record = _database.LinetypeTable[linetype];
                        int n = record.NumDashes;

                        if (n > 0)
                        {
                            var runs = new List<double>(n);
                            bool firstOn = true;
                            bool lastOn = true;
                            bool valid = true;

                            for (int i = 0; i < n; i++)
                            {
                                double raw = record.DashLengthAt(i);

                                if (double.IsNaN(raw) || double.IsInfinity(raw))
                                {
                                    valid = false;
                                    break;
                                }

                                bool on = raw >= 0.0;
                                double length = Math.Abs(raw);

                                if (runs.Count == 0)
                                {
                                    firstOn = on;
                                    lastOn = on;
                                    runs.Add(length);
                                }
                                else if (on == lastOn)
                                {
                                    runs[runs.Count - 1] += length;
                                }
                                else
                                {
                                    lastOn = on;
                                    runs.Add(length);
                                }
                            }

                            if (valid && runs.Count >= 2)
                            {
                                if (runs.Count % 2 != 0)
                                {
                                    runs[0] += runs[runs.Count - 1];
                                    runs.RemoveAt(runs.Count - 1);
                                }

                                if (!firstOn)
                                {
                                    double firstOff = runs[0];
                                    runs.RemoveAt(0);
                                    runs.Add(firstOff);
                                }

                                pattern = runs.ToArray();
                            }
                        }
                    }
                    catch (Exception)
                    {
                        pattern = null;
                    }

                    _dashes[linetype] = pattern;
                }

                patternHash = pattern != null ? RuntimeHelpers.GetHashCode(pattern) : 0;
                _lastPatternLinetype = linetype;
                _lastPattern = pattern;
                _lastPatternHash = patternHash;
            }

            if (pattern == null)
            {
                return null;
            }

            if (!(scale > 0.0) || double.IsInfinity(scale))
            {
                return null;
            }

            double factor = _ltScale * scale;

            if (!(factor > 0.0) || double.IsInfinity(factor))
            {
                return null;
            }

            long factorBits = BitConverter.DoubleToInt64Bits(factor);
            _dashSlots = _dashSlots ?? new DashSlot[DashSlotCount];
            int slot = DashSlotIndex(patternHash, factorBits);
            int alt = slot ^ 1;
            ref DashSlot entry = ref _dashSlots[slot];

            if (ReferenceEquals(entry.Pattern, pattern) && entry.FactorBits == factorBits)
            {
                _lastDashLinetype = linetype;
                _lastDashScaleBits = scaleBits;
                _lastDashResult = entry.Scaled;
                reused = true;
                return entry.Scaled;
            }

            ref DashSlot altEntry = ref _dashSlots[alt];

            if (ReferenceEquals(altEntry.Pattern, pattern) && altEntry.FactorBits == factorBits)
            {
                _lastDashLinetype = linetype;
                _lastDashScaleBits = scaleBits;
                _lastDashResult = altEntry.Scaled;
                reused = true;
                return altEntry.Scaled;
            }

            var result = new double[pattern.Length];

            for (int i = 0; i < pattern.Length; i++)
            {
                double dash = pattern[i] * factor;

                if (double.IsNaN(dash) || double.IsInfinity(dash))
                {
                    return null;
                }

                result[i] = dash;
            }

            NoteLinetypeText(linetype, factor, result);

            if (entry.Pattern != null && altEntry.Pattern == null)
            {
                altEntry.Pattern = pattern;
                altEntry.FactorBits = factorBits;
                altEntry.Scaled = result;
            }
            else
            {
                entry.Pattern = pattern;
                entry.FactorBits = factorBits;
                entry.Scaled = result;
            }
            _lastDashLinetype = linetype;
            _lastDashScaleBits = scaleBits;
            _lastDashResult = result;
            return result;
        }

        /// <summary>What a text style is drawn in: its SHX font found, else the name of its typeface or file the canvas takes; with the document's fonts off, the typeface it names, else the file of its font, the name null where it has neither.</summary>
        internal CadFontFace FaceOf(string styleName) => Style(styleName).Face;

        /// <summary>The slant of a text style's letters in radians.</summary>
        private double ObliqueOf(string styleName) => Style(styleName).Oblique;

        /// <summary>How wide a text style's letters are for their height: 1 where the style gives none or is not found.</summary>
        private double WidthFactorOf(string styleName) => Style(styleName).WidthFactor;

        private TextFont Style(string styleName)
        {
            string key = styleName ?? string.Empty;

            if (!_fonts.TryGetValue(key, out TextFont font))
            {
                _document?.NoteTextStyleRead(key);
                font = new TextFont(null, 0.0, 1.0);

                try
                {
                    DxfTextStyleTableRecord record = _database.TextStyleTable[
                        string.IsNullOrEmpty(styleName) ? "Standard" : styleName
                    ];

                    if (record != null)
                    {
                        DxfFontDescriptor descriptor = record.Font;
                        font = new TextFont(
                            Resolve(
                                record.FileName,
                                record.BigFontFileName,
                                descriptor.TypeFace,
                                descriptor.Bold,
                                descriptor.Italic
                            ),
                            record.ObliquingAngle,
                            record.XScale,
                            record.IsVertical
                        );
                    }
                }
                catch (Exception)
                {
                    font = new TextFont(null, 0.0, 1.0);
                }

                _fonts[key] = font;
            }

            return font;
        }

        /// <summary>
        /// The face of an MTEXT's font code before its words, found as a style's font is; null where it has none or the
        /// document's fonts are off, its style's face then drawn.
        /// </summary>
        private CadFontFace FaceOfCode(string name, bool shx)
        {
            if (_document == null || _document.Fonts.IsOff || name == null)
            {
                return null;
            }

            return FaceOfFont(name, shx);
        }

        /// <summary>The face of a font as the document's fonts find it, a font not found said once on its <see cref="CadDocument.FontMissing"/>.</summary>
        private CadFontFace Resolve(
            string fileName,
            string bigFontFileName,
            string typeface,
            bool bold = false,
            bool italic = false
        )
        {
            CadFontFace face = (_document?.Fonts ?? FontsOff).Resolve(
                fileName,
                bigFontFileName,
                typeface,
                _document?.FontFolder,
                out string report,
                bold,
                italic,
                CadFonts.DrawingCodePage(_database)
            );

            if (report != null)
            {
                _document?.SayFontMissing(report);
            }

            return face;
        }

        private sealed class TextFont
        {
            public TextFont(CadFontFace face, double oblique, double widthFactor, bool isVertical = false)
            {
                Face = face ?? new CadFontFace(null, null, null, null);
                Oblique = oblique;
                WidthFactor = widthFactor > 0.0 && !double.IsInfinity(widthFactor) ? widthFactor : 1.0;
                IsVertical = isVertical;
            }

            public CadFontFace Face { get; }

            public double Oblique { get; }

            public double WidthFactor { get; }

            public bool IsVertical { get; }
        }

        /// <summary>Whether a text style is drawn vertically in an SHX font (consistent across display, picking, extents and MIRROR).</summary>
        private static bool IsVerticalShx(TextFont style) => style.IsVertical && style.Face.Shx != null;

        /// <summary>Whether the display lays a text out vertically in an SHX font.</summary>
        internal bool IsVerticalShx(DxfDBText text) => IsVerticalShx(Style(text.TextStyleName));

        /// <summary>Whether a layer's name is Defpoints, or that of a reference's (<c>GRID|Defpoints</c>).</summary>
        private static bool IsDefpoints(string name) =>
            name != null
            && (
                string.Equals(name, "Defpoints", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("|Defpoints", StringComparison.OrdinalIgnoreCase)
            );

        /// <summary>Whether a layer's name is AutoCAD's dynamic constraint layer (<c>*ADSK_CONSTRAINTS</c> or a reference's).</summary>
        private static bool IsConstraintLayer(string name) =>
            name != null
            && (
                string.Equals(name, CadConstraintStore.DynamicLayer, StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("|" + CadConstraintStore.DynamicLayer, StringComparison.OrdinalIgnoreCase)
            );

        /// <summary>Whether a layer is never plotted regardless of its layer record's plot flag (Defpoints and *ADSK_CONSTRAINTS).</summary>
        private static bool IsNonPlottedLayer(string name) => IsDefpoints(name) || IsConstraintLayer(name);

        /// <summary>Whether what is on a layer is plotted: its Plot is on; a layer with no record is, except Defpoints and *ADSK_CONSTRAINTS.</summary>
        private bool Plots(string layerName)
        {
            LayerState state = LayerNamed(layerName);
            return state == null ? !IsNonPlottedLayer(layerName) : state.Plottable;
        }

        /// <summary>
        /// Draws an entity under a frame, and marks what it drew as left out of a plot (<see cref="DisplayItem2.IsNotPlotted"/>)
        /// where it is on a layer whose Plot is off, or in a block inserted on one: an INSERT on such a layer plots nothing of
        /// its block, as AutoCAD 2021 plots it, whatever layers the block's entities are on. The frame of a viewport on one is
        /// left out (<see cref="DisplayViewport2.IsFrameNotPlotted"/>) and the viewport still shows its model space.
        /// </summary>
        private void Draw(DxfEntity entity, Frame frame, DisplayList2 list, string forcedHandle, bool shown = false)
        {
            if (_walk != null && !_walk.Drawing)
            {
                Walk(entity, frame, list, forcedHandle, shown);
                return;
            }

            int from = list.Items.Count;

            // Construction geometry is kept invisible, and only the Block Editor draws it, dashed and grey.
            bool construction =
                _constructionStyle != null && frame.Depth == 0 && entity != null && CadConstructionGeometry.Is(entity);

            if (construction)
            {
                if (_constructionHidden)
                {
                    return;
                }

                shown = true;
            }

            int chain = _chain.Count;
            (int Frames, int Extents) apart = list.ApartMark;

            if (Overrules == null || !DrawOverruled(entity, frame, list, forcedHandle, shown))
            {
                DrawEntity(entity, frame, list, forcedHandle, shown);
            }

            if (construction)
            {
                for (int k = from; k < list.Items.Count; k++)
                {
                    list.Items[k].Restyle(_constructionStyle);
                }
            }

            if (System.Threading.Volatile.Read(ref s_anyLinetypeText) != 0)
            {
                AddLinetypeText(list, from);
            }

            if (list.Items.Count != from && _building != null)
            {
                NoteSensitivity(entity, list, from, chain);
            }

            if (list.ApartMark != apart && _building != null)
            {
                list.TagApart(apart, _chain);
            }

            PopChain(chain);

            if (list.Items.Count == from)
            {
                return;
            }

            if (!frame.NotPlotted)
            {
                LayerSlot slot = LayerSlotOf(entity, frame);

                if (slot.State == null ? !IsNonPlottedLayer(slot.Shared) : slot.State.Plottable)
                {
                    return;
                }
            }

            MarkNotPlotted(list, from);
        }

        private static void MarkNotPlotted(DisplayList2 list, int from)
        {
            for (int k = from; k < list.Items.Count; k++)
            {
                if (list.Items[k] is DisplayViewport2 viewport)
                {
                    viewport.IsFrameNotPlotted = true;
                }
                else
                {
                    list.Items[k].IsNotPlotted = true;
                }
            }
        }

        // The dashes follow the size of the block, so that a plate 100 long and a wall 10 000 long both show them.
        private void ReadConstructionStyle(DxfBlockTableRecord space)
        {
            CadBlockEditor editor = _document?.BlockEditor;
            _constructionStyle = null;

            if (editor == null || editor.IsCurrentDrawing || !ReferenceEquals(editor.Space.Block, space))
            {
                return;
            }

            double extent = CadBlockAuthoring.ExtentOf(space);
            double dash = extent > 0.0 ? extent / 100.0 : 1.0;
            _constructionStyle = new DisplayStyle(ConstructionGrey, 0.0, new[] { dash, dash });
            _constructionHidden = editor.ConstructionHidden;
        }

        private const int ConstructionGrey = 0x8A94A3;

        /// <summary>Draws the items added to a list from the one given on in grey, each with its own weight and dashes.</summary>
        private static void Grey(DisplayList2 list, int first)
        {
            for (int i = first; i < list.Items.Count; i++)
            {
                DisplayStyle style = list.Items[i].Style;
                list.Items[i].Restyle(new DisplayStyle(ConstructionGrey, style.LineWeight, style.Dashes));
            }
        }

        // The layer counts in what the run being drawn read, so that a change of it draws the entity again.
        private void NoteLayer(LayerSlot slot)
        {
            string layerName = slot.Shared;

            if (_building != null)
            {
                if (!slot.HasBit)
                {
                    int idx = _building.LayerIndex(layerName);
                    slot.Index = idx;
                    slot.Bit = 1UL << Math.Min(idx, 63);
                    slot.HasBit = true;
                }

                _runLayers |= slot.Bit;

                if (slot.Index >= 63)
                {
                    NoteRunOverflowLayer(slot.Index);
                }
            }
            else
            {
                NoteInRoot(layerName);
            }
        }

        // A layer read by name alone, of which there is no slot.
        private void NoteLayerName(string layerName)
        {
            if (_building != null)
            {
                int idx = _building.LayerIndex(layerName);
                _runLayers |= 1UL << Math.Min(idx, 63);

                if (idx >= 63)
                {
                    NoteRunOverflowLayer(idx);
                }
            }
            else
            {
                NoteInRoot(layerName);
            }
        }

        // What an external reference draws counts in the run of its INSERT, so that a change of grid|GRID in the drawing
        // showing it draws the INSERT anew.
        private void NoteInRoot(string layerName)
        {
            if (_host == null)
            {
                return;
            }

            DisplayBuilder root = _host;

            while (root._host != null)
            {
                root = root._host;
            }

            if (root._building != null)
            {
                int idx = root._building.LayerIndex(layerName);
                root._runLayers |= 1UL << Math.Min(idx, 63);

                if (idx >= 63)
                {
                    root.NoteRunOverflowLayer(idx);
                }
            }
        }

        /// <summary>Draws an entity under a frame; <paramref name="shown"/> where its block has found it shown already, so that it is not read again.</summary>
        private void DrawEntity(DxfEntity entity, Frame frame, DisplayList2 list, string forcedHandle, bool shown)
        {
            if (entity == null || frame.Depth > MaxDepth || CadTextBorders.IsBorder(entity))
            {
                return;
            }

            LayerSlot slot = LayerSlotOf(entity, frame);
            string layerName = slot.Shared;

            NoteLayer(slot);

            // The layer first: an entity's own visibility is read from its groups, near a microsecond each, which an entity on a layer
            // switched off or frozen never needs.
            LayerState layerState = slot.State;

            // A reference's entities are drawn by a builder of its own, under the sheet of the builder showing it.
            DisplayBuilder sheet = this;

            while (sheet._host != null)
            {
                sheet = sheet._host;
            }

            bool frozenOnSheet = sheet._sheetFrozen != null && sheet._sheetFrozen.Contains(layerName);
            bool hidden =
                (layerState != null && !layerState.Visible && !_drawHiddenLayers)
                || frozenOnSheet
                // The definition points of a dimension gone into through a layer off go with the dimension.
                || (_inOffDimension && entity is DxfDBPoint && IsDefpoints(entity.Layer));
            // A viewport of the sheet on such a layer loses its frame only and still shows its model space, as AutoCAD 2021's.
            bool frameHidden = hidden && frame.Depth == 0 && entity is DxfViewport;
            // A layer that is off hides what lies on it: a reference on one is gone into where it holds anything of another.
            bool through =
                hidden
                && !frozenOnSheet
                && layerState?.Frozen == false
                && (shown || entity.Visible)
                && ShowsThroughOff(entity);

            if ((hidden && !frameHidden && !through) || (!shown && !entity.Visible))
            {
                if (hidden && !frozenOnSheet && layerState?.Frozen == false)
                {
                    NoteHiddenLayers(entity);
                }

                if (hidden && frame.Depth > 0 && _building != null && layerState != null && !layerState.Visible)
                {
                    NoteGap(slot.Index, list);
                }

                return;
            }

            if (HasNoAnnotationScale(entity))
            {
                return;
            }

            // A curve of the space itself, most entities of most drawings, stands in nothing and draws on its own layer alone.
            if (
                _building != null
                && (
                    frame.Depth > 0
                    || !(entity is DxfLine || entity is DxfArc || entity is DxfCircle || entity is DxfPolyline)
                )
            )
            {
                PushChain(slot.Index, layerName);
            }

            string handle = forcedHandle ?? frame.RootHandle ?? entity.Handle ?? string.Empty;
            DisplayStyle style = StyleOf(entity, frame, layerState);

            if (style.Dashes != null)
            {
                style = Continued(style, entity, frame);
            }

            // The curves nearly every drawing is made of, which no case below is about, go to their shapes at once: the cases
            // would test each against some seventeen classes, four of them unsealed, whose casts walk the bases of the entity.
            if (entity is DxfLine || entity is DxfArc || entity is DxfCircle)
            {
                goto Shapes;
            }

            if (entity is DxfPolyline polyline)
            {
                // Only a polyline that has a width is drawn by its own code, as the last case below does.
                Affine2 wideUnder =
                    frame.Depth > 0 && frame.Transform3D != null && IsFlat(polyline.Normal)
                        ? LiftedMatrix(frame.Transform3D, polyline.Elevation, frame.Matrix)
                        : frame.Matrix;

                if (
                    polyline.HasWidth
                    && AddWide(
                        polyline,
                        wideUnder,
                        frame.Depth == 0 ? _projection : null,
                        list,
                        style,
                        handle,
                        layerName
                    )
                )
                {
                    if (frame.Transform3D == null)
                    {
                        NoteRunZ(polyline.Elevation, frame);
                    }
                    else
                    {
                        IReadOnlyList<object> wideShapes = polyline.GeometryOrOne(out object wideOne);

                        if (wideShapes == null)
                        {
                            NoteShapeZ(wideOne, frame);
                        }
                        else
                        {
                            for (int i = 0; i < wideShapes.Count; i++)
                            {
                                NoteShapeZ(wideShapes[i], frame);
                            }
                        }
                    }

                    return;
                }

                goto Shapes;
            }

            switch (entity)
            {
                case DxfViewport viewport:
                    DrawViewport(viewport, frame, list, style, handle, layerName, frameHidden);
                    return;
                case DxfDimension dimension:
                {
                    // An annotative dimension of the space is drawn by the picture of the scale of the space, as AutoCAD draws it.
                    DxfBlockTableRecord picture = dimension.DimBlock;

                    if (_annotationScale != null && AtSpaceLevel(frame))
                    {
                        _sawAnnotative |=
                            dimension.Item.File.ExtensionDictionaryOf(dimension.Item) != null
                            && dimension.Annotative == DxfAnnotativeStates.True;

                        if (!dimension.TryPictureAt(_annotationScale, _allVisible, out picture))
                        {
                            return;
                        }
                    }

                    if (picture == null)
                    {
                        return;
                    }

                    int firstOfDimension = list.Count;
                    bool wasInOffDimension = _inOffDimension;
                    _inOffDimension |= through;

                    try
                    {
                        if (
                            TryDimensionPlacing(dimension, picture, out Affine2 placement, out GeoTransform3 dimPlacing)
                        )
                        {
                            DrawBlock(
                                picture,
                                placement,
                                dimension,
                                frame,
                                list,
                                handle,
                                layerName,
                                style,
                                PlacedSlabs(frame.Slabs, dimPlacing, null, 0.0, 0.0, 0.0)
                            );
                        }
                        else
                        {
                            DrawBlock(
                                picture,
                                Affine2.Identity,
                                dimension,
                                frame,
                                list,
                                handle,
                                layerName,
                                style,
                                frame.Slabs
                            );
                        }

                        // AutoCAD 2021: INS snaps to the dimension's single text position (DXF group 11), which is hidden with the
                        // words where the dimension is gone into through a layer off.
                        if (
                            !_inOffDimension
                            && frame.RootHandle == null
                            && forcedHandle == null
                            && (_walk == null || _walk.Drawing)
                        )
                        {
                            // At a scale other than the default's the words are where that scale holds them.
                            GeoPoint3 tp = string.Equals(
                                picture.Name,
                                dimension.DimBlock?.Name,
                                StringComparison.OrdinalIgnoreCase
                            )
                                ? dimension.TextPosition
                                : CadCommands.WordsAtScale(dimension, _annotationScale);

                            if (frame.Depth == 0 && _projection != null)
                            {
                                tp = _projection.Transform(tp);
                                list.AddInsertionPoint(handle, tp.X, tp.Y);
                            }
                            else
                            {
                                list.AddInsertionPoint(handle, frame.Matrix.X(tp.X, tp.Y), frame.Matrix.Y(tp.X, tp.Y));
                            }
                        }
                    }
                    finally
                    {
                        _inOffDimension = wasInOffDimension;
                    }

                    // As a reference's: a viewport that freezes the layer hides what the block holds on others.
                    if (through)
                    {
                        MarkReferenceItems(list, firstOfDimension, layerName);
                    }

                    return;
                }
                case DxfBlockReference reference:
                    // An INSERT with no contexts and no clip is read from its record in one pass.
                    bool read = reference.TryReadForDisplay(out DxfBlockReference.DisplayRead placing);

                    // The snap Insertion takes the point of an INSERT of the space itself, not of one nested in a block.
                    if (frame.RootHandle == null && forcedHandle == null)
                    {
                        DxfBlockTableRecord targetBlock = read ? placing.Block : reference.BlockTableRecord;
                        GeoPoint3 at =
                            _database != null
                            && targetBlock != null
                            && ContentOf(targetBlock)?.IsAnonymousU == true
                            && reference.GetPersistentReactorIds().Count > 0
                            && CadArrays.TryPolarOrigin(_database, reference, out GeoPoint3 polarOrigin)
                                ? reference.BlockTransform.Transform(polarOrigin)
                                : (read ? placing.Position : reference.Position);
                        list.AddInsertionPoint(handle, frame.Matrix.X(at.X, at.Y), frame.Matrix.Y(at.X, at.Y));
                    }

                    // Everything the reference adds to the list is marked with its layer, so that freezing the layer in a viewport
                    // hides what it holds on other layers too.
                    int firstOfReference = list.Count;
                    DrawInsert(reference, read, placing, frame, list, handle, layerName, style);

                    MarkReferenceItems(list, firstOfReference, layerName);

                    // One on a layer off that showed nothing is not drawn at all, so snap Insertion finds no point of it.
                    if (through && list.Count == firstOfReference && frame.RootHandle == null && forcedHandle == null)
                    {
                        list.DropInsertions(handle);
                    }

                    return;
                case DxfAttributeDefinition definition when frame.RootHandle != null && !definition.Constant:
                    // An INSERT shows the values of its ATTRIBs, not the definitions of its block, as AutoCAD shows it; a constant
                    // definition, which has no ATTRIB, shows its value.
                    return;
                case DxfAttributeDefinition definition
                    when definition.Constant
                        && (frame.RootHandle != null && !frame.IsReferencedSpace || ShowsAsInserted)
                        && !(_attmode == 2 || (_attmode == 1 && !definition.Invisible)):
                    // ATTDISP hides a constant definition of an inserted block as it hides an ATTRIB.
                    return;
                case DxfDBText several when LinesOfAttribute(several, frame) is DxfMText lines:
                {
                    // An attribute of several lines is the MTEXT it holds, its words laid out as that is.
                    int before = list.Count;

                    if (!Annotated(several, frame, out double linesFactor))
                    {
                        return;
                    }

                    if (linesFactor != 1.0)
                    {
                        lines.TextHeight *= linesFactor;
                        lines.Width *= linesFactor;
                    }

                    DrawMText(lines, frame, list, style, handle, layerName);
                    MarkField(several, before, list);

                    if (
                        several is DxfAttributeReference
                        && list.Count > before
                        && list.Items[list.Count - 1] is DisplayText2 first
                    )
                    {
                        list.AddInsertionPoint(handle, first.X, first.Y);
                        NotePoint(first.X, first.Y);
                    }

                    return;
                }

                case DxfDBText text:
                {
                    int before = list.Count;

                    if (!Annotated(text, frame, out double textFactor))
                    {
                        return;
                    }

                    TextContextOverride? textCtx = null;

                    if (
                        _annotationScale != null
                        && AtSpaceLevel(frame)
                        && TryReadTextContext(text, _annotationScale, _allVisible, out TextContextOverride resolvedText)
                    )
                    {
                        textCtx = resolvedText;
                    }

                    GeoPoint2 held = DrawText(text, frame, list, style, handle, layerName, textFactor, textCtx);
                    MarkField(text, before, list);

                    // A TEXT of the space and an ATTRIB shown give the snap Insertion the point they are placed by.
                    if (
                        (text is DxfAttributeReference || (frame.RootHandle == null && forcedHandle == null))
                        && list.Count > before
                        && list.Items[list.Count - 1] is DisplayText2
                    )
                    {
                        list.AddInsertionPoint(handle, held.X, held.Y);

                        if (text is DxfAttributeReference)
                        {
                            NotePoint(held.X, held.Y);
                        }
                    }

                    return;
                }

                case DxfMText mtext:
                {
                    int before = list.Count;

                    if (!Annotated(mtext, frame, out double wordsFactor))
                    {
                        return;
                    }

                    DxfMText words =
                        _annotationScale != null && AtSpaceLevel(frame)
                            ? MTextAtScale(mtext, _annotationScale, _allVisible, wordsFactor)
                            : mtext;

                    DrawMText(words, frame, list, style, handle, layerName, mtext);
                    MarkField(mtext, before, list);

                    if (
                        frame.RootHandle == null
                        && forcedHandle == null
                        && list.Count > before
                        && list.Items[list.Count - 1] is DisplayText2 drawn
                    )
                    {
                        list.AddInsertionPoint(handle, drawn.X, drawn.Y);
                    }

                    return;
                }
                case DxfHatch hatch:
                {
                    if (!Annotated(hatch, frame, out double lineFactor))
                    {
                        return;
                    }

                    DxfHatch lines = hatch;

                    if (_annotationScale != null && AtSpaceLevel(frame))
                    {
                        bool hasContext =
                            hatch.Item != null
                            && (
                                hatch.Item.CopiedContexts != null
                                || hatch.Item.File.ExtensionDictionaryOf(hatch.Item) != null
                            )
                            && hatch.Annotative == DxfAnnotativeStates.True;

                        if (hasContext)
                        {
                            var copy = (DxfHatch)hatch.Clone();

                            if (TryApplyHatchContext(hatch, copy, _annotationScale, _allVisible))
                            {
                                lines = copy;
                            }
                            else if (lineFactor != 1.0)
                            {
                                DxfDBObject.ScaleHatchLines(copy.Item, lineFactor);
                                lines = copy;
                            }
                        }
                        else if (lineFactor != 1.0)
                        {
                            lines = (DxfHatch)hatch.Clone();
                            DxfDBObject.ScaleHatchLines(lines.Item, lineFactor);
                        }
                    }
                    else if (lineFactor != 1.0)
                    {
                        // Drawn at the scale of the space on a copy whose pattern lines are those at that scale.
                        lines = (DxfHatch)hatch.Clone();
                        DxfDBObject.ScaleHatchLines(lines.Item, lineFactor);
                    }

                    DrawHatch(lines, frame, layerState, list, style, handle, layerName);
                    return;
                }
                case DxfMLeader mleader:
                {
                    // An annotative multileader of the space is drawn by the context data of the scale of the space, as AutoCAD draws it.
                    DxfMLeader drawn = mleader;

                    if (_annotationScale != null && AtSpaceLevel(frame))
                    {
                        _sawAnnotative |=
                            mleader.Item.File.ExtensionDictionaryOf(mleader.Item) != null
                            && mleader.Annotative == DxfAnnotativeStates.True;

                        if (
                            !mleader.TryContextDataAt(
                                _annotationScale,
                                _allVisible,
                                out List<KeyValuePair<int, string>> data
                            )
                        )
                        {
                            return;
                        }

                        if (data != null)
                        {
                            drawn = (DxfMLeader)mleader.Clone();
                            drawn.SetContextData(data);
                        }
                    }

                    // Its leader lines are drawn cut at their breaks (DIMBREAK), as AutoCAD draws them.
                    IReadOnlyList<DxfEntity> parts;
                    bool framed = drawn.EnableFrameText;

                    // The frame is drawn here, round the ink of the words as drawn, so the library is given no fonts to measure
                    // one with, where the drawing has some of its own, and it is drawn once.
                    DxfDatabase measured =
                        !framed ? null
                        : mleader.IsResident ? mleader.Item.File.Database
                        : mleader.Item.File.NamingDrawing?.Database;

                    using (string.IsNullOrEmpty(measured?.FontSearchPath) ? null : measured.BorrowFonts(string.Empty))
                    {
                        parts = drawn.ExplodeBroken();
                    }

                    foreach (DxfEntity part in parts)
                    {
                        Draw(part, frame, list, handle, shown);
                    }

                    if (
                        framed
                        && parts.Count > 0
                        && parts[0] is DxfMText content
                        && TextFrame(content, LayoutOf(content), drawn, LayoutOf) is DxfPolyline border
                    )
                    {
                        border.Color = TextFrameColour(drawn);
                        Draw(border, frame, list, handle, shown);
                    }

                    return;
                }
                case DxfUnknownEntity region when region.DxfName == "REGION":
                    // A region is drawn by the curves of its loops, as AutoCAD's 2D wireframe draws it.
                    if (TryExplode(region, out IReadOnlyList<DxfEntity> loops))
                    {
                        foreach (DxfEntity part in loops)
                        {
                            Draw(part, frame, list, handle, shown);
                        }
                    }
                    else
                    {
                        // One the library gives no loops of, as a region edged by a spline, is drawn by its edges, as a solid.
                        DrawSolid(region, frame, list, style, handle, layerName);
                    }

                    return;
                case DxfTolerance tolerance:
                {
                    if (!AnnotativeVisible(tolerance, frame))
                    {
                        return;
                    }

                    // A feature control frame is drawn by its lines, symbols and words, laid out in the drawing's fonts; the snaps
                    // End and Mid take the rectangles of its rows alone, and Insertion its point, as AutoCAD 2021 gives them.
                    CadToleranceFrame laid = CadToleranceFrame.Of(tolerance, t => LayoutOf(t, null, false));

                    for (int i = 0; i < laid.Parts.Count; i++)
                    {
                        int before = list.Count;
                        Draw(laid.Parts[i], frame, list, handle, shown);

                        for (int k = before; i >= laid.OutlineCount && k < list.Count; k++)
                        {
                            list.Items[k].IsFrameInside = true;
                        }
                    }

                    if (frame.RootHandle == null && forcedHandle == null)
                    {
                        GeoPoint3 at = tolerance.Location;
                        list.AddInsertionPoint(handle, frame.Matrix.X(at.X, at.Y), frame.Matrix.Y(at.X, at.Y));
                    }

                    return;
                }
                case DxfTable table:
                {
                    // A table is drawn by the block AutoCAD drew it with, placed at its point: the block's entities stand turned
                    // along the table's direction already, as AutoCAD draws them and TransformBy carries them.
                    GeoPoint3 at = table.Position;
                    int firstOfTable = list.Count;
                    DrawBlock(
                        table.BlockTableRecord,
                        Affine2.Translation(at.X, at.Y),
                        table,
                        frame,
                        list,
                        handle,
                        layerName,
                        style,
                        ShiftedSlabs(frame.Slabs, at.X, at.Y, at.Z),
                        null,
                        at.Z,
                        1.0
                    );

                    if (through)
                    {
                        MarkReferenceItems(list, firstOfTable, layerName);
                    }

                    return;
                }

                case DxfEntity grid
                    when (grid is DxfPolygonMesh || grid is DxfPolyFaceMesh)
                        && TryExplode(grid, out IReadOnlyList<DxfEntity> cells):
                    // A polygon mesh is drawn by the edges of its cells, of a smoothed one those of its surface; a polyface
                    // mesh by those of its faces.
                    foreach (DxfEntity part in cells)
                    {
                        Draw(part, frame, list, handle, shown);
                    }

                    return;
                case DxfLeader leader when !AnnotativeVisible(leader, frame):
                    return;
                case DxfLeader leader
                    when ReadAnnotation(leader) && TryExplode(Sized(leader, frame), out IReadOnlyList<DxfEntity> parts):
                    // A leader is drawn as AutoCAD breaks it: its arrowhead, then its line or spline.
                    foreach (DxfEntity part in parts)
                    {
                        Draw(part, frame, list, handle, shown);
                    }

                    return;
                case DxfUnknownEntity body when CadSolids.Is(body):
                    DrawSolid(body, frame, list, style, handle, layerName);
                    return;
                case DxfUnknownEntity mline
                    when mline.DxfName == "MLINE" && TryExplode(mline, out IReadOnlyList<DxfEntity> mlineParts):
                    // A multiline is drawn as AutoCAD draws it: its style fill behind the lines of each element, its caps and joints.
                    DrawMlineFill(mline, frame, layerState, style, list, handle, layerName);

                    foreach (DxfEntity part in mlineParts)
                    {
                        Draw(part, frame, list, handle, shown);
                    }

                    return;
                // A point on Defpoints is the dot of PDMODE 0 whatever PDMODE is, as a dimension's definition points are.
                case DxfDBPoint point when _pdmode != 0 && !IsDefpoints(point.Layer):
                    AddPoint(
                        point,
                        frame.Matrix,
                        frame.Depth == 0 ? _projection : null,
                        list,
                        style,
                        handle,
                        layerName
                    );
                    NotePointZ(point.Position, frame);
                    return;
                case DxfRasterImage picture when !(picture is DxfWipeout):
                    DrawImage(picture, frame, list, style, handle, layerName);
                    return;
                case DxfOle2Frame ole:
                    DrawOle(ole, frame, list, style, handle, layerName);
                    return;
                case DxfPdfUnderlay pdf:
                    DrawPdf(pdf, frame, list, style, handle, layerName);
                    return;
            }

            Shapes:
            // An arc that starts where it ends has no shape of its own: GeometryHelper takes it for the whole circle.
            if (entity is DxfArc unswept && IsUnswept(unswept))
            {
                AddDot(
                    entity,
                    frame,
                    lifting: frame.Depth > 0 ? frame.Transform3D : null,
                    frame.Depth == 0 ? _projection : null,
                    frame.Depth == 0 && _projection != null ? Affine2.Identity : frame.Matrix,
                    list,
                    style,
                    handle,
                    layerName
                );
                return;
            }

            IReadOnlyList<object> shapes = entity.GeometryOrOne(out object one);
            bool mask = entity is DxfWipeout;
            bool fill = entity is DxfSolid && _fill;

            _inBlock = frame.Depth > 0;
            _turnFrame = _inBlock ? frame : null;

            // Through a viewport with a 3D view, the shapes of the space itself, which have their heights, are taken into the
            // display coordinates whole and drawn by their first two: the frame's matrix would take only the plan of the world.
            Affine2 under = frame.Matrix;
            GeoTransform3 projection = frame.Depth == 0 ? _projection : null;

            if (projection != null)
            {
                under = Affine2.Identity;
            }

            // The shapes of a block tilted out of the plan, or of one seen through a 3D view, stand off by their heights.
            GeoTransform3 lifting = frame.Depth > 0 ? frame.Transform3D : null;

            int beforeShapes = list.Count;

            // The items of an entity with dashes are kept off the list until the pattern is laid out along them.
            bool placeDashes = style.Dashes != null && DashesPlaced(entity);

            if (
                placeDashes
                && shapes == null
                && entity is DxfLine
                && lifting == null
                && Projected(one, projection) is GeoLine3 placedLine
            )
            {
                NoteShapeZ(one, frame);
                AddPlacedLine(placedLine, under, list, style, handle, layerName);
                _inBlock = false;
                _turnFrame = null;
                return;
            }

            if (placeDashes)
            {
                // Whatever an entity that threw left behind is not the next one's.
                _placing.Clear();
                list.BeginCapture(_placing);
            }

            try
            {
                // The one shape most entities have is taken bare, and a list is walked by place: neither makes an enumerator.
                if (shapes == null)
                {
                    NoteShapeZ(one, frame);
                    Affine2 at = under;
                    object drawn = lifting == null ? Projected(one, projection) : Lifted(one, lifting, ref at);
                    AddShape(drawn, at, list, style, handle, layerName, fill, mask);
                }
                else
                {
                    for (int i = 0; i < shapes.Count; i++)
                    {
                        NoteShapeZ(shapes[i], frame);
                        Affine2 at = under;
                        object drawn =
                            lifting == null ? Projected(shapes[i], projection) : Lifted(shapes[i], lifting, ref at);
                        AddShape(drawn, at, list, style, handle, layerName, fill, mask);
                    }
                }
            }
            finally
            {
                if (placeDashes)
                {
                    list.EndCapture();
                }
            }

            if (placeDashes)
            {
                PlaceDashes(entity, list, style);
            }

            if (list.Count == beforeShapes)
            {
                AddDot(entity, frame, lifting, projection, under, list, style, handle, layerName);
            }

            // Attach the parametric ellipse snap metadata without changing the base display vertices (including elliptical arcs,
            // which GeometryOrOne represents as a GeoSpline3).
            if (entity is DxfEllipse ellipseEntity && !ellipseEntity.IsNull && list.Count > beforeShapes)
            {
                DisplaySnapMeta meta = new DisplaySnapMeta
                {
                    Ellipse = BuildSnapEllipse(ellipseEntity, under, projection),
                };
                meta.Ellipse.HasNoQuadrants = !IsUniform(_turnFrame);

                for (int i = beforeShapes; i < list.Count; i++)
                {
                    if (list.Items[i] is DisplayPolyline2 poly)
                    {
                        poly.SnapMeta = meta;
                    }
                }
            }

            // In a method of its own: a local function here would have the three it reads made an object for every entity drawn,
            // 100 MB of a REGEN of a drawing of 1 100 000 items.
            if (entity is DxfHelix helix)
            {
                MarkHelix(helix, list, beforeShapes, lifting, projection, under);
            }

            _inBlock = false;
            _turnFrame = null;
        }

        // A helix is drawn as its spline; CEN takes the centre of its base and MID the point half way along its length, which a
        // raised one has elsewhere than half way round what is seen from above.
        private static void MarkHelix(
            DxfHelix helix,
            DisplayList2 list,
            int beforeShapes,
            GeoTransform3 lifting,
            GeoTransform3 projection,
            Affine2 under
        )
        {
            GeoPoint2 Seen(GeoPoint3 point)
            {
                if (lifting != null)
                {
                    point = lifting.Transform(point);
                    return new GeoPoint2(point.X, point.Y);
                }

                point = projection == null ? point : projection.Transform(point);
                return new GeoPoint2(under.X(point.X, point.Y), under.Y(point.X, point.Y));
            }

            for (int i = beforeShapes; i < list.Count; i++)
            {
                // A helix of no data has no spline, and neither point.
                if (list.Items[i] is DisplayPolyline2 poly && poly.SnapMeta?.Spline != null)
                {
                    double half = helix.GetDistanceAtParameter(helix.EndParam) / 2.0;
                    poly.SnapMeta.Spline.Middle = Seen(helix.GetPointAtDist(half));
                    poly.SnapMeta.CurveCenter = Seen(helix.AxisBasePoint);
                }
            }
        }

        // An annotative leader is drawn by its points at the scale of the space, its arrow and hook as large as that scale asks.
        private DxfLeader Sized(DxfLeader leader, Frame frame) =>
            _annotationScale != null && AtSpaceLevel(frame)
                ? CadAnnotativeLeaders.At(leader, ScaleForEntity(leader), allVisible: true)
                : leader;

        /// <summary>Notes the words a leader points to, whose place and width its hook runs on by; always true.</summary>
        private bool ReadAnnotation(DxfLeader leader)
        {
            if (_building != null)
            {
                try
                {
                    Read(leader.Annotation?.Handle);
                }
                catch (Exception)
                {
                    // A leader whose annotation cannot be read points to none.
                }
            }

            return true;
        }

        private static bool TryExplode(DxfEntity entity, out IReadOnlyList<DxfEntity> parts)
        {
            try
            {
                parts = entity.Explode();
                return parts.Count > 0;
            }
            catch (Exception)
            {
                parts = null;
                return false;
            }
        }

        private void DrawInsert(
            DxfBlockReference reference,
            bool read,
            DxfBlockReference.DisplayRead placing,
            Frame frame,
            DisplayList2 list,
            string handle,
            string layerName,
            DisplayStyle style
        )
        {
            DxfBlockTableRecord block = read ? placing.Block : reference.BlockTableRecord;

            if (block == null)
            {
                return;
            }

            Affine2 own;
            double insertZOffset;
            double insertZScale;
            GeoTransform3 insertTransform3D = null;

            if (read)
            {
                own = new Affine2(placing.A, placing.B, placing.C, placing.D, placing.Tx, placing.Ty);
                insertZOffset = placing.Position.Z;
                insertZScale = 1.0;

                if (
                    reference.Item.File.TryInsertGroups(reference.Item, out DxfFile.InsertGroups g)
                    && (
                        (
                            g.Have
                            & (
                                DxfFile.InsertGroups.HasNormalX
                                | DxfFile.InsertGroups.HasNormalY
                                | DxfFile.InsertGroups.HasNormalZ
                                | DxfFile.InsertGroups.HasScaleZ
                            )
                        ) != 0
                    )
                )
                {
                    bool hasNormal =
                        (
                            g.Have
                            & (
                                DxfFile.InsertGroups.HasNormalX
                                | DxfFile.InsertGroups.HasNormalY
                                | DxfFile.InsertGroups.HasNormalZ
                            )
                        ) != 0;

                    if (hasNormal && !(g.NormalX == 0.0 && g.NormalY == 0.0 && g.NormalZ > 0.0))
                    {
                        GeoTransform3 transform = reference.BlockTransform;
                        insertZOffset = transform[2, 3];
                        insertZScale = transform[2, 2];

                        if (transform[2, 0] != 0.0 || transform[2, 1] != 0.0)
                        {
                            insertTransform3D = transform;
                        }
                    }
                    else
                    {
                        insertZScale = (g.Have & DxfFile.InsertGroups.HasScaleZ) != 0 ? g.ScaleZ : 1.0;
                        insertZOffset = placing.Position.Z - block.Origin.Z * insertZScale;
                    }
                }
                else if (block.Origin.Z != 0.0)
                {
                    insertZOffset = placing.Position.Z - block.Origin.Z;
                }
            }
            else
            {
                GeoTransform3 transform = reference.BlockTransform;
                own = new Affine2(
                    transform[0, 0],
                    transform[1, 0],
                    transform[0, 1],
                    transform[1, 1],
                    transform[0, 3],
                    transform[1, 3]
                );
                insertZOffset = transform[2, 3];
                insertZScale = transform[2, 2];

                if (transform[2, 0] != 0.0 || transform[2, 1] != 0.0)
                {
                    insertTransform3D = transform;
                }
            }

            if (block.IsFromExternalReference)
            {
                // What a drawing referenced draws is noted by a builder of its own, which keeps no gaps.
                _runInexact = true;
                _runWhole = true;

                if (_walk != null)
                {
                    _walk.Failed = true;
                    return;
                }

                DrawXref(
                    reference,
                    block,
                    own,
                    frame,
                    list,
                    handle,
                    layerName,
                    style,
                    insertZOffset,
                    insertZScale,
                    insertTransform3D
                );
                return;
            }

            // The point the paper-orientation untwist turns about: the INSERT's own, or its context's where it stands at that.
            GeoPoint3 turnPoint = reference.Position;

            // An INSERT of an annotative block that stands in the space is drawn at the scale of the space: its block, and its
            // attributes out from its point, multiplied by the default's scale over that one.
            double scaled = 1.0;

            if (!read && _annotationScale != null && AtSpaceLevel(frame))
            {
                bool hasCopied = reference.Item.CopiedContexts != null;
                bool blockPaperOriented =
                    block.Annotative == DxfAnnotativeStates.True
                    && block.PaperOrientation == DxfPaperOrientationStates.True;
                _sawAnnotative |=
                    blockPaperOriented
                    || (
                        (hasCopied || reference.Item.File.ExtensionDictionaryOf(reference.Item) != null)
                        && reference.Annotative == DxfAnnotativeStates.True
                    );
                _sawPaperOrientation |= blockPaperOriented;
                DxfAnnotationScale insertScale = ScaleForEntity(reference);

                if (insertScale == null)
                {
                    if (!_allVisible)
                    {
                        return;
                    }
                }
                else if (!reference.TryInsertFactorAt(insertScale, _allVisible, out scaled))
                {
                    return;
                }

                if (
                    TryBuildInsertContextTransform(
                        reference,
                        block,
                        _annotationScale,
                        _allVisible,
                        out GeoTransform3 ctxTransform,
                        out GeoPoint3 contextPosition
                    )
                )
                {
                    turnPoint = contextPosition;
                    own = new Affine2(
                        ctxTransform[0, 0],
                        ctxTransform[1, 0],
                        ctxTransform[0, 1],
                        ctxTransform[1, 1],
                        ctxTransform[0, 3],
                        ctxTransform[1, 3]
                    );
                    insertZOffset = ctxTransform[2, 3];
                    insertZScale = ctxTransform[2, 2];
                    insertTransform3D = ctxTransform[2, 0] != 0.0 || ctxTransform[2, 1] != 0.0 ? ctxTransform : null;
                }
                else if (scaled != 1.0)
                {
                    GeoPoint3 origin = block.Origin;
                    own = new Affine2(
                        scaled,
                        0.0,
                        0.0,
                        scaled,
                        origin.X * (1.0 - scaled),
                        origin.Y * (1.0 - scaled)
                    ).Then(own);

                    if (insertTransform3D != null)
                    {
                        insertTransform3D = insertTransform3D.Multiply(
                            new GeoTransform3(
                                new double[4, 4]
                                {
                                    { scaled, 0.0, 0.0, origin.X * (1.0 - scaled) },
                                    { 0.0, scaled, 0.0, origin.Y * (1.0 - scaled) },
                                    { 0.0, 0.0, scaled, origin.Z * (1.0 - scaled) },
                                    { 0.0, 0.0, 0.0, 1.0 },
                                }
                            )
                        );
                    }

                    insertZOffset += origin.Z * (1.0 - scaled) * insertZScale;
                    insertZScale *= scaled;
                }
            }

            Affine2? paperUntwist = null;

            if (!read && ShouldMatchPaperOrientation(reference, frame))
            {
                Affine2 untwist = Affine2
                    .Translation(-turnPoint.X, -turnPoint.Y)
                    .Then(Affine2.ScaleRotate(1.0, 1.0, -_viewportTwist))
                    .Then(Affine2.Translation(turnPoint.X, turnPoint.Y));
                own = own.Then(untwist);
                paperUntwist = untwist;
            }

            int columns = 1;
            int rows = 1;
            double columnSpacing = 0.0;
            double rowSpacing = 0.0;
            double rotation = 0.0;

            if (reference is DxfMInsertBlock array)
            {
                columns = Math.Max(1, (int)array.Columns);
                rows = Math.Max(1, (int)array.Rows);
                columnSpacing = array.ColumnSpacing;
                rowSpacing = array.RowSpacing;
                rotation = array.Rotation;
            }

            double cos = Math.Cos(rotation);
            double sin = Math.Sin(rotation);
            IReadOnlyList<GeoPoint2> clip = read ? null : ClipOf(reference);
            IReadOnlyList<GeoPoint2> section = clip;
            DxfSpatialFilter.Slab slab = null;

            if (clip != null)
            {
                reference.GetClipView(reference.DrawnFilter, clip, out section, out slab);
            }

            // The planes of the blocks this INSERT stands in, carried into its block; none outside a clipped block with planes.
            IReadOnlyList<DxfSpatialFilter.Slab> held = frame.Slabs;
            GeoTransform3 carried = held == null ? null : reference.BlockTransform;

            // The steps from a cell to the next along the columns and the rows lie in the plan, turned by the angle of the array,
            // unless its plane is tilted out of the plan: they then lean out of it, and a cell stands off by their length in it, at
            // a height (AutoCAD 2021, PNGOUT: the rows of an array of a plane tilted 45 degrees, 40 apart, stand 28.28 apart).
            GeoVector3 column = default;
            GeoVector3 row = default;
            bool leaning = (columns > 1 || rows > 1) && TryTiltedSteps(reference, out column, out row);
            int cellsDrawn = 0;
            int first = list.Items.Count;

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++, cellsDrawn++)
                {
                    if ((cellsDrawn & 255) == 0)
                    {
                        LookForStop();
                    }

                    // An array too big to draw whole goes on to its far corners alone, which keep its extents.
                    if (cellsDrawn >= MostArrayPieces || list.Items.Count - first >= MostArrayPieces)
                    {
                        if (r > 0 && r < rows - 1)
                        {
                            r = rows - 1;
                            c = 0;
                        }
                        else if (c > 0 && c < columns - 1)
                        {
                            c = columns - 1;
                        }
                    }

                    double dx = c * columnSpacing;
                    double dy = r * rowSpacing;
                    double shiftX = dx * cos - dy * sin;
                    double shiftY = dx * sin + dy * cos;
                    double shiftZ = 0.0;

                    if (leaning)
                    {
                        shiftX = dx * column.X + dy * row.X;
                        shiftY = dx * column.Y + dy * row.Y;
                        shiftZ = dx * column.Z + dy * row.Z;
                    }

                    Affine2 placed = own.Then(Affine2.Translation(shiftX, shiftY));

                    // The block clipped (XCLIP) shows inside its boundary alone, the frame of the boundary drawn over it. A clip
                    // tilted out of the block's plane shows the block where its prism cuts the plane, and the frame stands over
                    // the boundary itself.
                    DisplayClipRegion before = null;
                    GeoTransform3 cell3D =
                        insertTransform3D == null ? null
                        : shiftX == 0.0 && shiftY == 0.0 && shiftZ == 0.0 ? insertTransform3D
                        : GeoTransform3.Translation(new GeoVector3(shiftX, shiftY, shiftZ)).Multiply(insertTransform3D);
                    GeoTransform3 heighted =
                        clip == null
                            ? null
                            : HeightedPlacing(frame, placed, insertZScale, insertZOffset + shiftZ, cell3D);
                    Affine2 clipPlacing = heighted == null ? placed.Then(frame.Matrix) : PlanOf(heighted, 0.0);
                    DisplayClip2 frameRing = clip == null ? null : WorldRing(clip, clipPlacing);

                    // Seen through a 3D view, or in a tilted block, the boundary stands off by the height of what it cuts.
                    bool tilted = !ReferenceEquals(section, clip) || heighted != null;
                    DisplayClip2 ring = tilted ? null : frameRing;
                    SectionLevels levels = tilted
                        ? new SectionLevels(
                            reference,
                            reference.DrawnFilter,
                            clipPlacing,
                            frameRing,
                            heighted,
                            ReferenceEquals(section, clip) ? clip : null
                        )
                        : null;

                    if (ring != null)
                    {
                        before = list.PushClip(ring);
                    }

                    try
                    {
                        DisplayClipRegion activeClip = list.CurrentClip;

                        if (
                            activeClip != null
                            && levels == null
                            && (frame.Depth > 0 || rows > 1 || columns > 1)
                            && ShouldCullBlock(block, placed.Then(frame.Matrix), activeClip)
                        )
                        {
                            list.NotePreDrawCulled();
                            RecordBlockAnonymousReads(block, own: frame.Depth == 0);
                        }
                        else
                        {
                            DrawBlock(
                                block,
                                placed,
                                reference,
                                frame,
                                list,
                                handle,
                                layerName,
                                style,
                                PlacedSlabs(held, carried, slab, shiftX, shiftY, shiftZ),
                                levels,
                                insertZOffset + shiftZ,
                                insertZScale,
                                cell3D
                            );
                        }
                    }
                    finally
                    {
                        levels?.Leave(list);

                        if (ring != null)
                        {
                            list.PopClip(before);
                        }

                        if (frameRing != null && (_walk == null || _walk.Drawing))
                        {
                            DrawClipFrame(frameRing, list, handle, layerName, style);
                        }
                    }
                }
            }

            if (clip != null)
            {
                DisplayClipRegion before = list.PushClip(WorldRing(section, own.Then(frame.Matrix)));

                try
                {
                    DrawInsertAttributes(reference, frame, list, handle, layerName, style, scaled, paperUntwist);
                }
                finally
                {
                    list.PopClip(before);
                }

                return;
            }

            if (read && !reference.HasFollowers)
            {
                return;
            }

            DrawInsertAttributes(reference, frame, list, handle, layerName, style, scaled, paperUntwist);
        }

        private void DrawInsertAttributes(
            DxfBlockReference reference,
            Frame frame,
            DisplayList2 list,
            string handle,
            string layerName,
            DisplayStyle style,
            double scaled,
            Affine2? paperUntwist
        )
        {
            if (!paperUntwist.HasValue)
            {
                DrawAttributes(reference, frame, list, handle, layerName, style, scaled);
                return;
            }

            Affine2 previous = frame.Matrix;
            frame.Matrix = paperUntwist.Value.Then(previous);

            try
            {
                DrawAttributes(reference, frame, list, handle, layerName, style, scaled);
            }
            finally
            {
                frame.Matrix = previous;
            }
        }

        /// <summary>
        /// The boundary a block reference is clipped to (XCLIP) as a ring in the coordinates of its block, null where it has none or
        /// its clip is off.
        /// </summary>
        private IReadOnlyList<GeoPoint2> ClipOf(DxfBlockReference reference)
        {
            DxfSpatialFilter filter = reference.DrawnFilter;
            return filter != null && filter.IsEnabled
                ? CadSpatialClips.ShownOutline(_document, reference, filter)
                : null;
        }

        /// <summary>A ring of a block carried by a placing into drawing units, its edges straight.</summary>
        private static DisplayClip2 WorldRing(IReadOnlyList<GeoPoint2> ring, Affine2 placing)
        {
            int n = ring.Count;
            var xy = new double[2 * n];

            for (int i = 0; i < n; i++)
            {
                xy[2 * i] = placing.X(ring[i].X, ring[i].Y);
                xy[2 * i + 1] = placing.Y(ring[i].X, ring[i].Y);
            }

            return new DisplayClip2(xy, new double[n]);
        }

        /// <summary>
        /// The frame of a clip boundary, drawn over what the reference shows in the reference's own look while XCLIPFRAME is not
        /// 0: a closed chain along the ring, picked as the reference, and left out of a plot where XCLIPFRAME is 2.
        /// </summary>
        private void DrawClipFrame(
            DisplayClip2 ring,
            DisplayList2 list,
            string handle,
            string layerName,
            DisplayStyle style
        )
        {
            // The frame lies on the reference's layer: off, it is not there, and showing the layer again draws the reference whole.
            if (!IsDrawnLayer(layerName))
            {
                _runInexact = true;
                return;
            }

            int shown;

            try
            {
                shown = _database.XclipFrame;
            }
            catch (Exception)
            {
                shown = 0;
            }

            double[] xy = ring.Flatten(1.0);
            var frame = new DisplayPolyline2(xy, true, style, handle, layerName)
            {
                IsClipFrame = true,
                IsNotPlotted = shown != 1,
            };

            if (shown == 0)
            {
                // AutoCAD 2021 hides the boundary at XCLIPFRAME 0 without plotting it, yet still allows selecting the
                // reference by its frame even when the clip hides all of the block's geometry.
                list.AddHiddenClipFrame(frame);
                return;
            }

            list.Add(frame);
        }

        /// <summary>
        /// An INSERT of an external reference: the model space of the drawing it names, found and read by the document's
        /// <see cref="CadXrefManager"/>, drawn under the INSERT with its base point ($INSBASE) at the insertion point, picked as
        /// the INSERT, its layers named after the reference (GRID|WALLS) and its layer 0 taking the INSERT's, as AutoCAD shows
        /// one. Its own references are followed, but not its overlays, nor a drawing being drawn already. One unloaded shows
        /// nothing; one not found or not read shows its path at the insertion point, as AutoCAD shows it.
        /// </summary>
        private void DrawXref(
            DxfBlockReference reference,
            DxfBlockTableRecord block,
            Affine2 own,
            Frame frame,
            DisplayList2 list,
            string handle,
            string layerName,
            DisplayStyle style,
            double insertZOffset,
            double insertZScale,
            GeoTransform3 insertTransform3D
        )
        {
            if (_document == null || (_host != null && block.IsFromOverlayReference))
            {
                return;
            }

            CadXrefManager xrefs = _document.Xrefs;
            CadXrefContent content = xrefs.ContentOf(block, Folder, out string missing);

            if (content == null)
            {
                if (missing != null && IsDrawnLayer(layerName))
                {
                    DrawMissing(missing, reference, own, frame, list, handle, layerName, style);
                }

                return;
            }

            if (!xrefs.Enter(content))
            {
                return;
            }

            // Everything the reference adds to the list is marked as its content, so that the canvas fades it (XDWGFADECTL).
            int firstOfXref = list.Count;

            try
            {
                string key = block.Name + "|" + content.FullPath;

                if (
                    !_referenced.TryGetValue(key, out DisplayBuilder builder)
                    || !ReferenceEquals(builder._database, content.Database)
                )
                {
                    builder = new DisplayBuilder(
                        content.Database,
                        _document,
                        this,
                        block.Name + "|",
                        System.IO.Path.GetDirectoryName(content.FullPath),
                        _resolveAlpha,
                        _isPlot
                    );
                    _referenced[key] = builder;
                }

                builder.Cancellation = Cancellation;
                builder.Stop = Stop;
                TakeScaleTo(builder);

                // The drawing's base point comes to the insertion point, in place of the origin of the block that names it.
                GeoPoint3 origin = block.Origin;
                GeoPoint3 basePoint = GeoPoint3.Origin;

                try
                {
                    basePoint = content.Database.Insbase;
                }
                catch (Exception)
                {
                    basePoint = GeoPoint3.Origin;
                }

                Affine2 placed = Affine2.Translation(origin.X - basePoint.X, origin.Y - basePoint.Y).Then(own);
                Frame inner = ChildFrame(
                    frame,
                    placed.Then(frame.Matrix),
                    reference,
                    handle,
                    layerName,
                    LayerNamed(layerName),
                    style
                );
                double xrefZOffset = insertZOffset + (origin.Z - basePoint.Z) * insertZScale;
                GeoTransform3 xref3D =
                    insertTransform3D == null ? null
                    : origin.X == basePoint.X && origin.Y == basePoint.Y && origin.Z == basePoint.Z ? insertTransform3D
                    : insertTransform3D.Multiply(
                        GeoTransform3.Translation(
                            new GeoVector3(origin.X - basePoint.X, origin.Y - basePoint.Y, origin.Z - basePoint.Z)
                        )
                    );
                ApplyChildZ(frame, inner, placed, xrefZOffset, insertZScale, xref3D);
                inner.IsReferencedSpace = AtSpaceLevel(frame);
                IReadOnlyList<GeoPoint2> clip = ClipOf(reference);
                IReadOnlyList<GeoPoint2> section = clip;
                DxfSpatialFilter.Slab planes = null;

                if (clip != null)
                {
                    reference.GetClipView(reference.DrawnFilter, clip, out section, out planes);
                }

                // The planes (Clipdepth) of the blocks this reference stands in, in the coordinates of the drawing's own entities:
                // its base point, not the origin of the block that names it, is what stands at the insertion point. Its own are
                // kept in the drawing's coordinates already, as its boundary is.
                IReadOnlyList<DxfSpatialFilter.Slab> held = frame.Slabs;
                inner.Slabs = PlacedSlabs(
                    held == null
                        ? null
                        : ShiftedSlabs(
                            PlacedSlabs(held, reference.BlockTransform, null, 0.0, 0.0, 0.0),
                            origin.X - basePoint.X,
                            origin.Y - basePoint.Y,
                            origin.Z - basePoint.Z
                        ),
                    GeoTransform3.Identity,
                    planes,
                    0.0,
                    0.0,
                    0.0
                );

                if (clip == null)
                {
                    builder.DrawReferenced(inner, list, _document.RefEditHiddenInFile(content.FullPath));
                    MarkXrefItems(list, firstOfXref);
                    return;
                }

                // Clipped (XCLIP), the drawing shows inside the boundary alone, and the frame of the boundary is drawn over it. The
                // boundary is in the drawing's own coordinates, so it is placed as its content is: with the drawing's base point
                // at the insertion point, and goes with the content when that base point changes.
                GeoTransform3 heighted = HeightedPlacing(frame, placed, insertZScale, xrefZOffset, xref3D);
                Affine2 world = heighted == null ? placed.Then(frame.Matrix) : PlanOf(heighted, 0.0);
                DisplayClip2 frameRing = WorldRing(clip, world);
                bool tilted = !ReferenceEquals(section, clip) || heighted != null;
                DisplayClip2 ring = tilted ? null : frameRing;
                SectionLevels levels = tilted
                    ? new SectionLevels(
                        reference,
                        reference.DrawnFilter,
                        world,
                        frameRing,
                        heighted,
                        ReferenceEquals(section, clip) ? clip : null
                    )
                    : null;
                DisplayClipRegion before = ring != null ? list.PushClip(ring) : null;

                try
                {
                    builder.DrawReferenced(inner, list, _document.RefEditHiddenInFile(content.FullPath), levels);
                }
                finally
                {
                    levels?.Leave(list);

                    if (ring != null)
                    {
                        list.PopClip(before);
                    }
                }

                MarkXrefItems(list, firstOfXref);
                DrawClipFrame(frameRing, list, handle, layerName, style);
            }
            finally
            {
                if (_referenced.TryGetValue(block.Name + "|" + content.FullPath, out DisplayBuilder drawn))
                {
                    _sawAnnotative |= drawn._sawAnnotative;
                }

                xrefs.Leave();
            }
        }

        // Gives the builder of a referenced drawing what the space being drawn takes its annotative objects and points at: the
        // scale of the referenced drawing that is named as this one (where it has none, this one, which nothing there is shown
        // at), ANNOALLVISIBLE, and the height of the view.
        private void TakeScaleTo(DisplayBuilder builder)
        {
            builder._annotationScale =
                _annotationScale == null
                    ? null
                    : DxfObjectContextCollection.Find(builder._database, _annotationScale.Name) ?? _annotationScale;
            builder._allVisible = _allVisible;
            builder._pointViewHeight = _pointViewHeight;
            builder._sawAnnotative = false;
        }

        /// <summary>Marks the items added to a list from the one given on as standing in a block reference or an external reference on a layer.</summary>
        private static void MarkReferenceItems(DisplayList2 list, int first, string layerName)
        {
            if (string.IsNullOrEmpty(layerName))
            {
                return;
            }

            IReadOnlyList<DisplayItem2> items = list.Items;

            for (int i = first; i < items.Count; i++)
            {
                items[i].MarkReferenceLayer(layerName);
            }
        }

        /// <summary>Marks the items added to a list from the one given on as the content of an external reference.</summary>
        private static void MarkXrefItems(DisplayList2 list, int first)
        {
            IReadOnlyList<DisplayItem2> items = list.Items;

            for (int i = first; i < items.Count; i++)
            {
                items[i].MarkXref();
            }
        }

        /// <summary>The model space of a drawing referenced, drawn into the list of the drawing showing it under a frame.</summary>
        private void DrawReferenced(Frame frame, DisplayList2 list, HashSet<string> hidden, SectionLevels levels = null)
        {
            DrawBlockEntities(
                _database.ModelSpace,
                ContentOf(_database.ModelSpace),
                frame,
                list,
                hidden,
                frame.Slabs,
                levels
            );
        }

        /// <summary>Shared entity loop for drawing either a block or a referenced model space with cancellation, culling, prism cuts and slabs.</summary>
        private void DrawBlockEntities(
            DxfBlockTableRecord block,
            BlockContent content,
            Frame frame,
            DisplayList2 list,
            HashSet<string> hidden,
            IReadOnlyList<DxfSpatialFilter.Slab> slabs,
            SectionLevels levels,
            int[] places = null
        )
        {
            if (content == null)
            {
                int count = 0;

                foreach (DxfEntity entity in block)
                {
                    if ((count++ & ReportEvery) == 0)
                    {
                        LookForStop();
                    }

                    if (hidden != null && hidden.Contains(HandleOf(entity) ?? string.Empty))
                    {
                        continue;
                    }

                    try
                    {
                        List<DxfEntity> prism = levels?.Cut(entity);

                        if (prism != null)
                        {
                            levels.Leave(list);
                            DrawParts(prism, slabs, frame, list, false);
                            continue;
                        }

                        levels?.Enter(entity, list);

                        if (slabs == null)
                        {
                            Draw(entity, frame, list, null);
                        }
                        else
                        {
                            DrawSliced(slabs, entity, frame, list, false);
                        }
                    }
                    catch (Exception exception) when (!IsBuildCancellation(exception))
                    {
                        // One entity of a block or drawing referenced that cannot be drawn never stops the others.
                    }
                }

                return;
            }

            IReadOnlyList<DxfEntity> entities = content.Entities;
            sbyte[] shown = content.Shown;
            DisplayClipRegion clip = list.CurrentClip;
            bool canCull = clip != null && levels == null;
            bool similarity = canCull && frame.Matrix.IsSimilarity;

            int walked = places?.Length ?? entities.Count;

            for (int n = 0; n < walked; n++)
            {
                if ((n & ReportEvery) == 0)
                {
                    LookForStop();
                }

                int i = places == null ? n : places[n];

                try
                {
                    DxfEntity entity = entities[i];

                    if (hidden != null && hidden.Contains(HandleOf(entity) ?? string.Empty))
                    {
                        continue;
                    }

                    if (shown[i] == 0 && entity != null)
                    {
                        shown[i] = entity.Visible ? (sbyte)1 : (sbyte)-1;
                    }

                    if (shown[i] < 0)
                    {
                        continue;
                    }

                    if (canCull && ShouldCullEntity(content, i, frame.Matrix, similarity, clip))
                    {
                        list.NotePreDrawCulled();
                        continue;
                    }

                    List<DxfEntity> prism = levels?.Cut(entity);

                    if (prism != null)
                    {
                        levels.Leave(list);
                        DrawParts(prism, slabs, frame, list, shown[i] > 0);
                        continue;
                    }

                    levels?.Enter(entity, list);

                    if (slabs == null)
                    {
                        Draw(entity, frame, list, null, shown[i] > 0);
                    }
                    else
                    {
                        DrawSliced(slabs, entity, frame, list, shown[i] > 0);
                    }
                }
                catch (Exception exception) when (!IsBuildCancellation(exception))
                {
                    // One entity of a block or drawing referenced that cannot be drawn never stops the others.
                }
            }
        }

        /// <summary>The path of an external reference not found, written at its insertion point in the drawing's text height.</summary>
        private void DrawMissing(
            string path,
            DxfBlockReference reference,
            Affine2 own,
            Frame frame,
            DisplayList2 list,
            string handle,
            string layerName,
            DisplayStyle style
        )
        {
            double height = 2.5;

            try
            {
                height = _database.Textsize > 0.0 ? _database.Textsize : 2.5;
            }
            catch (Exception)
            {
                height = 2.5;
            }

            GeoPoint3 at = reference.Position;
            Affine2 m = frame.Matrix;
            list.Add(
                Text(
                    FaceOf(null),
                    path,
                    m.X(at.X, at.Y),
                    m.Y(at.X, at.Y),
                    height * own.Scale * m.Scale,
                    own.Rotation + m.Rotation,
                    1.0,
                    0,
                    0,
                    style,
                    handle,
                    layerName,
                    0.0,
                    false
                )
            );
        }

        /// <summary>
        /// An IMAGE: its picture (<see cref="DisplayImage2"/>), the file its definition names found as an external reference is,
        /// then its frame where IMAGEFRAME shows frames. A picture unloaded, not found or not shown (its Show image off) is drawn
        /// as its frame alone, whatever IMAGEFRAME says; one not found has its file's name written in its corner, as AutoCAD
        /// shows it.
        /// </summary>
        private void DrawImage(
            DxfRasterImage image,
            Frame frame,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName
        )
        {
            image.GetOrientation(out GeoPoint3 origin, out GeoVector3 u, out GeoVector3 v);
            NotePointZ(origin, frame);
            NotePointZ(origin + u, frame);
            NotePointZ(origin + v, frame);
            NotePointZ(origin + u + v, frame);
            Affine2 m = frame.Matrix;
            double x = m.X(origin.X, origin.Y);
            double y = m.Y(origin.X, origin.Y);
            double ux = m.X(origin.X + u.X, origin.Y + u.Y) - x;
            double uy = m.Y(origin.X + u.X, origin.Y + u.Y) - y;
            double vx = m.X(origin.X + v.X, origin.Y + v.Y) - x;
            double vy = m.Y(origin.X + v.X, origin.Y + v.Y) - y;
            double[] ring = null;
            IReadOnlyList<GeoPoint3> corners = image.GetVertices();

            if (image.IsClipped && CadCommands.HasImageClipBoundary(image) && corners.Count >= 4)
            {
                ring = new double[2 * (corners.Count - 1)];

                for (int i = 0; i + 1 < corners.Count; i++)
                {
                    ring[2 * i] = m.X(corners[i].X, corners[i].Y);
                    ring[2 * i + 1] = m.Y(corners[i].X, corners[i].Y);
                }
            }

            DxfRasterImageDef definition = image.ImageDef;
            string saved = definition?.SourceFileName ?? string.Empty;
            string found = null;
            bool loaded = definition != null && image.ShowImage && definition.IsLoaded;

            if (loaded && _document != null)
            {
                found = _document.Xrefs.Locate(saved, Folder);
            }

            var picture = new DisplayImage2(
                x,
                y,
                ux,
                uy,
                vx,
                vy,
                ring == null ? null : new[] { ring },
                ring != null && image.IsClipInverted,
                found,
                saved,
                style,
                handle,
                layerName
            )
            {
                IsTransparent = image.ImageTransparency,
                IsBitonal = found != null && CadImageFile.IsBitonal(found),
                IsDraft = _imageDraft,
                Brightness = image.Brightness,
                Contrast = image.Contrast,
                Fade = image.Fade,
                FileStamp = Stamp(found),
            };
            list.Add(picture);

            if (!_imageFrames && found != null)
            {
                return;
            }

            int framesFrom = list.Items.Count;

            foreach (object shape in image.GetGeometry())
            {
                AddShape(shape, m, list, style, handle, layerName, false, false);
            }

            if (found == null && loaded && saved.Length > 0)
            {
                // The file's name in the corner of the frame, a tenth of its shorter side high.
                AddCornerLabel(saved, x, y, ux, uy, vx, vy, list, style, handle, layerName);
            }

            // IMAGEFRAME 2 shows the frame and leaves it out of a plot; IMAGEFRAME 0 leaves the fallback frame (and missing-file label) off a plot too.
            if (_imageFramesNotPlotted || !_imageFrames)
            {
                for (int k = framesFrom; k < list.Items.Count; k++)
                {
                    list.Items[k].IsNotPlotted = true;
                }
            }
        }

        /// <summary>Writes a label in the lower-left corner of a frame, a tenth of its shorter side high.</summary>
        private void AddCornerLabel(
            string label,
            double x,
            double y,
            double ux,
            double uy,
            double vx,
            double vy,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName
        )
        {
            if (string.IsNullOrEmpty(label))
            {
                return;
            }

            double width = Math.Sqrt(ux * ux + uy * uy);
            double height = Math.Sqrt(vx * vx + vy * vy);
            double size = Math.Min(width, height) / 10.0;

            if (!(size > 0.0))
            {
                return;
            }

            double ax = ux / width;
            double ay = uy / width;
            double bx = vx / height;
            double by = vy / height;
            list.Add(
                Text(
                    FaceOf(null),
                    label,
                    x + (ax + bx) * size / 2.0,
                    y + (ay + by) * size / 2.0,
                    size,
                    Math.Atan2(uy, ux),
                    1.0,
                    0,
                    0,
                    style,
                    handle,
                    layerName,
                    0.0,
                    false
                )
            );
        }

        /// <summary>The last write time of a file in ticks, so that a picture changed on disk is read again; nought for none.</summary>
        private static long Stamp(string path)
        {
            if (path == null)
            {
                return 0L;
            }

            try
            {
                return System.IO.File.GetLastWriteTimeUtc(path).Ticks;
            }
            catch (Exception)
            {
                return 0L;
            }
        }

        /// <summary>
        /// The ATTRIBs of an INSERT, its values, as a title block shows them: each a text where the file places it, in the
        /// space of the INSERT (its own place, turn and scale are in the ATTRIB already), under the frame the INSERT is in,
        /// picked as the INSERT, ByBlock taking the INSERT's look; an invisible one left out, as ATTMODE 1 has it (every one is shown under 2,
        /// none under 0). A MINSERT shows them once.
        /// </summary>
        private void DrawAttributes(
            DxfBlockReference reference,
            Frame frame,
            DisplayList2 list,
            string handle,
            string layerName,
            DisplayStyle style,
            double scaled = 1.0
        )
        {
            Frame inner = ChildFrame(frame, frame.Matrix, reference, handle, layerName, LayerNamed(layerName), style);
            int count = 0;

            foreach (DxfAttributeReference attribute in reference.AttributeCollection)
            {
                try
                {
                    if ((count++ & ReportEvery) == 0)
                    {
                        LookForStop();
                    }

                    if (!attribute.IsErased && (_attmode == 2 || (_attmode == 1 && !attribute.Invisible)))
                    {
                        if (
                            frame.Depth == 0
                            && attribute.Item.File.ExtensionDictionaryOf(attribute.Item) != null
                            && IsPaperOriented(attribute)
                        )
                        {
                            _sawPaperOrientation = true;
                        }

                        DxfAttributeReference shownAttribute;
                        DxfAnnotationScale attrScale =
                            _annotationScale != null && AtSpaceLevel(frame) ? ScaleForEntity(attribute) : null;
                        double attrFactor = 1.0;

                        if (
                            _annotationScale != null
                            && AtSpaceLevel(frame)
                            && (
                                attrScale != null
                                    ? attribute.TryFactorAt(attrScale, _allVisible, out attrFactor)
                                    : _allVisible
                            )
                            && TryReadTextContext(
                                attribute,
                                _annotationScale,
                                _allVisible,
                                out TextContextOverride attrCtx
                            )
                        )
                        {
                            shownAttribute = AttributeFromContext(attribute, attrFactor, attrCtx);
                        }
                        else
                        {
                            shownAttribute =
                                scaled == 1.0 ? attribute : AttributeAt(attribute, reference.Position, scaled);
                        }

                        _attributeMatchesPaper = IsPaperOriented(attribute) && !IsPaperOriented(reference);

                        try
                        {
                            Draw(shownAttribute, inner, list, null);
                        }
                        finally
                        {
                            _attributeMatchesPaper = false;
                        }
                    }
                }
                catch (Exception exception) when (!IsBuildCancellation(exception))
                {
                    // One attribute that cannot be drawn never stops the others.
                }
            }
        }

        /// <summary>
        /// The MTEXT an attribute of several lines holds where it is drawn: of an ATTRIB, and of a constant definition shown
        /// by an INSERT of its block; null for one of one line, and for a definition that shows its tag.
        /// </summary>
        private DxfMText LinesOfAttribute(DxfDBText text, Frame frame)
        {
            if (text is DxfAttributeReference reference)
            {
                return reference.IsMTextAttribute ? reference.MTextAttribute : null;
            }

            return
                text is DxfAttributeDefinition definition
                && definition.IsMTextAttributeDefinition
                && definition.Constant
                && (frame.RootHandle != null || ShowsAsInserted)
                ? definition.MTextAttributeDefinition
                : null;
        }

        /// <summary>
        /// An attribute of an INSERT of an annotative block as it stands at another scale: a copy whose point is moved out from the
        /// INSERT's by the factor and whose height is multiplied by it, as AutoCAD 2021 moves an attribute: (300, 1003) of an INSERT at
        /// (300, 1000) is at (300, 1150) at 1:50 for one that stands at 1:1.
        /// </summary>
        private static DxfAttributeReference AttributeAt(
            DxfAttributeReference attribute,
            GeoPoint3 insert,
            double factor
        )
        {
            var copy = (DxfAttributeReference)attribute.Clone();
            GeoPoint3 at = attribute.Position;
            copy.Position = new GeoPoint3(
                insert.X + (at.X - insert.X) * factor,
                insert.Y + (at.Y - insert.Y) * factor,
                at.Z
            );

            if (
                attribute.HorizontalMode != DxfTextHorizontalMode.TextLeft
                || attribute.VerticalMode != DxfTextVerticalMode.TextBase
            )
            {
                GeoPoint3 align = attribute.AlignmentPoint;
                copy.AlignmentPoint = new GeoPoint3(
                    insert.X + (align.X - insert.X) * factor,
                    insert.Y + (align.Y - insert.Y) * factor,
                    align.Z
                );
            }

            copy.Height = attribute.Height * factor;
            MoveLines(copy);
            return copy;
        }

        /// <summary>Puts the MTEXT of a copy of an attribute of several lines where its text now stands.</summary>
        private static void MoveLines(DxfAttributeReference copy)
        {
            if (copy.IsMTextAttribute)
            {
                copy.UpdateMTextAttribute();
            }
        }

        private void DrawBlock(
            DxfBlockTableRecord block,
            Affine2 placement,
            DxfEntity owner,
            Frame frame,
            DisplayList2 list,
            string handle,
            string layerName,
            DisplayStyle style,
            IReadOnlyList<DxfSpatialFilter.Slab> slabs = null,
            SectionLevels levels = null,
            double zOffset = 0.0,
            double zScale = 1.0,
            GeoTransform3 transform3D = null
        )
        {
            // A block that holds an INSERT of itself, directly or through others, draws nothing at the inner one, as AutoCAD's AUDIT
            // leaves it once the reference is deleted: without this each level multiplies the work (4 inserts, 12 levels, 16.7 million).
            if (block == null || frame.Holds(block))
            {
                return;
            }

            int[] places = null;

            if (_walk != null && !_walk.Drawing)
            {
                BlockContent walked = ContentOf(block);
                places = PlacesOf(block, walked, _walk.Splice.Acting.Contains(layerName));

                if (places != null && places.Length == 0)
                {
                    return;
                }

                // A block cut by the planes of a clip is drawn whole.
                if (slabs != null || levels != null)
                {
                    _walk.Failed = true;
                    return;
                }
            }

            Frame inner = ChildFrame(
                frame,
                placement.Then(frame.Matrix),
                owner,
                handle,
                layerName,
                LayerNamed(layerName),
                style
            );
            inner.Block = block;
            inner.Slabs = slabs;
            ApplyChildZ(frame, inner, placement, zOffset, zScale, transform3D);

            BlockContent content = ContentOf(block);

            if (_building != null && (content?.IsAnonymous ?? IsAnonymous(block)))
            {
                // A dimension's or a table's picture may be shared with a copy, and moved by an edit of the other; only a
                // direct depth-0 block belongs to the entity being drawn, while deeper ones are still recorded so edits to
                // their top-level owner redraw nested readers too.
                Read(block.Handle, own: frame.Depth == 0);
            }

            DrawBlockEntities(block, content, inner, list, _refHidden, slabs, levels, places);
        }

        private static bool SameLayers(HashSet<string> one, HashSet<string> other) =>
            one == null ? other == null : other != null && one.SetEquals(other);

        /// <summary>The sheet's own viewport of a layout's block; null where it has none.</summary>
        private DxfViewport SheetViewportOf(DxfBlockTableRecord space) =>
            LayoutOf(space)?.GetViewports().FirstOrDefault(v => v.Number == 1);

        /// <summary>The names of the layers frozen in the sheet viewport; null where there are none.</summary>
        private static HashSet<string> FrozenOnSheet(DxfViewport sheet)
        {
            IReadOnlyList<DxfLayerTableRecord> frozen = sheet?.GetFrozenLayers();
            return frozen == null || frozen.Count == 0
                ? null
                : new HashSet<string>(frozen.Select(l => l.Name), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>How the layers a viewport overrides look in it, in the order of the layer table; null where it overrides none.</summary>
        private static List<DxfLayerViewportProperties> LooksIn(DxfDatabase database, DxfViewport viewport)
        {
            if (viewport == null)
            {
                return null;
            }

            List<DxfLayerViewportProperties> looks = null;

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                if (layer.HasViewportOverrides(viewport))
                {
                    looks = looks ?? new List<DxfLayerViewportProperties>();
                    looks.Add(layer.GetViewportOverrides(viewport));
                }
            }

            return looks;
        }

        /// <summary>The layers as a viewport's overrides have them, by name; null for none.</summary>
        private Dictionary<string, LayerState> StatesOf(List<DxfLayerViewportProperties> looks)
        {
            if (looks == null)
            {
                return null;
            }

            var states = new Dictionary<string, LayerState>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfLayerViewportProperties look in looks)
            {
                states[look.Layer.Name] = new LayerState(look.Layer, look, _defaultWeight, _resolveAlpha);
            }

            return states;
        }

        /// <summary>
        /// Has what is drawn loose from here on drawn as the paper of the drawing's current layout draws it, for a preview:
        /// left out on a layer the sheet's own viewport freezes, and in that viewport's overrides of the layer, so that a
        /// rectangle dragged on a layer VPLAYER made green on the sheet is green. Model space, a floating viewport worked
        /// through and the Block Editor draw it as it is.
        /// </summary>
        /// <param name="document">The drawing previewed in, whose layers are read; this builder may draw a copy of its objects.</param>
        /// <returns>This builder.</returns>
        internal DisplayBuilder AsOnSheetOf(CadDocument document)
        {
            DxfViewport sheet = CadViewportLayerEditor.SheetViewport(document.WorkingSpace);
            _previewSheet = sheet;
            _sheetFrozen = FrozenOnSheet(sheet);
            DrawLayersAs(StatesOf(LooksIn(document.Database, sheet)));
            return this;
        }

        /// <summary>Has the layers of the sheet's overrides drawn so from here on, null for the layers as they are.</summary>
        private void DrawLayersAs(Dictionary<string, LayerState> looks)
        {
            if (!ReferenceEquals(looks, _sheetLooks))
            {
                _sheetLooks = looks;
                ForgetLayerSlots();
            }
        }

        /// <summary>
        /// The handles of the other viewports of <paramref name="space"/> that VPMAX turned off while a viewport of that
        /// layout is maximized; null when no viewport of the space is currently maximized.
        /// </summary>
        private HashSet<string> MaximizedTurnedOff(DxfBlockTableRecord space)
        {
            IReadOnlyList<string> turnedOff = _document?.MaximizedTurnedOff(space);
            return turnedOff == null || turnedOff.Count == 0
                ? null
                : new HashSet<string>(turnedOff, StringComparer.OrdinalIgnoreCase);
        }

        // Set while the block of a dimension on a layer off is drawn.
        private bool _inOffDimension;

        private void DrawViewport(
            DxfViewport viewport,
            Frame frame,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName,
            bool frameHidden
        )
        {
            if (
                (viewport.Number <= 1 && viewport.Id <= 1)
                || (
                    !viewport.On
                    && _maximizedOff != null
                    && !string.IsNullOrEmpty(viewport.Handle)
                    && _maximizedOff.Contains(viewport.Handle)
                )
                || _modelCache == null
                || !(viewport.Width > 0.0)
                || double.IsInfinity(viewport.Width)
                || !(viewport.Height > 0.0)
                || double.IsInfinity(viewport.Height)
                || !(viewport.ViewHeight > 0.0)
                || double.IsInfinity(viewport.ViewHeight)
            )
            {
                return;
            }

            var frozen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfLayerTableRecord layer in viewport.GetFrozenLayers())
            {
                frozen.Add(layer.Name);
            }

            double scale = viewport.Height / viewport.ViewHeight;
            GeoPoint3 center = viewport.CenterPoint;
            NotePointZ(center, frame);
            GeoPoint2 view = CadViewports.FromView(viewport, viewport.ViewCenter);
            double twist = viewport.TwistAngle;
            GeoTransform3 projection = viewport.On ? CadViewports.ProjectionOf(viewport) : null;

            if (projection != null)
            {
                // The model it shows is drawn in the display coordinates before the twist, about the target: the view's centre
                // untwisted is the point at the middle of the frame.
                view = new GeoPoint2(view.X - viewport.ViewTarget.X, view.Y - viewport.ViewTarget.Y);
            }

            // A viewport turned off (MVIEW OFF) still keeps its border visible and selectable while showing no model content.
            DisplayList2 shownModel = viewport.On ? ModelSeenThrough(viewport, projection) : new DisplayList2();
            DisplayClip2 outline =
                _document != null ? _document.ShownClipOutline(viewport) : CadViewportClips.OutlineOf(viewport);

            var drawn = new DisplayViewport2(
                center.X,
                center.Y,
                viewport.Width,
                viewport.Height,
                view.X,
                view.Y,
                scale,
                twist,
                shownModel,
                frozen,
                style,
                handle,
                layerName
            )
            {
                Clip = outline,
                PaperSpaceLinetypeScale = _psltscale,
                IsFrameHidden = frameHidden,
            };

            // A viewport drawn under a transform, as a paste or scale/rotate preview makes it, follows CadViewportPreview rules.
            Affine2 under = frame.Matrix;

            if (!under.IsIdentity)
            {
                if (!(under.Scale > 0.0) || double.IsInfinity(under.Scale))
                {
                    return;
                }

                GeoPoint3 target = viewport.ViewTarget;
                drawn = CadViewportPreview.After(drawn, under, new GeoPoint2(target.X, target.Y));
            }

            list.Add(drawn);
        }

        /// <summary>Reads the owning layout's per-layout PSLTSCALE flag (bit 1 of AcDbLayout group 70) for a paper-space block.</summary>
        private bool LayoutPsltscaleOf(DxfBlockTableRecord space)
        {
            DxfLayout layout = LayoutOf(space);
            return layout != null && !layout.ModelType
                ? CadLayouts.PaperSpaceLinetypeScaleOf(layout)
                : _database.Psltscale;
        }

        /// <summary>
        /// The display list of model space a viewport shows: that of model space as it stands, or, where a layer looks otherwise
        /// in the viewport (its colour, linetype or lineweight overridden there, as the Layer manager's VP columns set them),
        /// model space drawn again with those layers as the viewport has them, as AutoCAD regenerates each viewport. Through a
        /// viewport whose view is not a plan (<paramref name="projection"/>), model space drawn again through the projection, in
        /// the viewport's display coordinates, once for each view and scale the viewports have.
        /// </summary>
        private DisplayList2 ModelSeenThrough(DxfViewport viewport, GeoTransform3 projection)
        {
            List<DxfLayerViewportProperties> looks = LooksIn(_database, viewport);
            string scaleName = ViewportScale(viewport);
            bool visibilityDiffers =
                _modelCache != null && _modelCache.AnnotativeSeen && _allVisible != _database.AnnoAllVisible;
            double twist =
                _modelCache != null && _modelCache.PaperOrientationSeen
                    ? NormalizeViewportTwist(viewport.TwistAngle)
                    : 0.0;

            if (projection != null && _database.ModelSpace != null)
            {
                return ModelProjected(viewport, projection, looks, scaleName, twist);
            }

            if (
                (looks == null && scaleName == null && !visibilityDiffers && twist == 0.0)
                || _database.ModelSpace == null
            )
            {
                return _modelCache;
            }

            string annoKey = visibilityDiffers
                ? (scaleName ?? _database.Cannoscale) + (_allVisible ? "|all" : "|only")
                : scaleName;
            string twistPrefix = twist == 0.0 ? null : "twist=" + twist.ToString("R", CultureInfo.InvariantCulture);
            string baseKey =
                twistPrefix == null ? annoKey
                : annoKey == null ? twistPrefix
                : annoKey + "|" + twistPrefix;
            string key = looks == null ? baseKey : ModelOverrideKey(annoKey, twistPrefix, looks);
            _scaledModels = _scaledModels ?? new Dictionary<string, DisplayList2>(StringComparer.Ordinal);

            if (_scaledModels.TryGetValue(key, out DisplayList2 cached))
            {
                return cached;
            }

            DisplayBuilder inner = new DisplayBuilder(_database, _document, _resolveAlpha, _isPlot)
            {
                Overrules = Overrules,
                _scaleOverride = scaleName,
                _allVisibleOverride = _allVisible,
                _viewportTwist = twist,
                Cancellation = Cancellation,
                Stop = Stop,
            };

            if (looks != null)
            {
                foreach (DxfLayerViewportProperties look in looks)
                {
                    inner._layers[look.Layer.Name] = new LayerState(look.Layer, look, _defaultWeight, _resolveAlpha);
                }
            }

            DisplayList2 drawn;

            if (TryClaimStaleModel(key, out StaleModelEntry stale))
            {
                drawn = inner.Patch(
                    _database.ModelSpace,
                    false,
                    stale.List,
                    stale.Handles,
                    stale.Layers != null ? stale.List.LayerMask(stale.Layers) : 0,
                    stale.Layers
                );
            }
            else if (looks != null && twist == 0.0)
            {
                DisplayList2 baseList =
                    scaleName == null && !visibilityDiffers ? _modelCache : ScaledPlanModel(scaleName, annoKey);

                if (baseList != null)
                {
                    var overrideLayers = new string[looks.Count];

                    for (int i = 0; i < looks.Count; i++)
                    {
                        overrideLayers[i] = looks[i].Layer.Name;
                    }

                    drawn = inner.Patch(
                        _database.ModelSpace,
                        false,
                        baseList,
                        null,
                        baseList.LayerMask(overrideLayers),
                        overrideLayers
                    );
                }
                else
                {
                    drawn = inner.Build(_database.ModelSpace, false);
                }
            }
            else
            {
                drawn = inner.Build(_database.ModelSpace, false);
            }

            _scaledModels[key] = drawn;
            return drawn;
        }

        private DisplayList2 ScaledPlanModel(string scaleName, string cacheKey)
        {
            _scaledModels = _scaledModels ?? new Dictionary<string, DisplayList2>(StringComparer.Ordinal);

            if (_scaledModels.TryGetValue(cacheKey, out DisplayList2 scaled))
            {
                return scaled;
            }

            var inner = new DisplayBuilder(_database, _document, _resolveAlpha, _isPlot)
            {
                Overrules = Overrules,
                _scaleOverride = scaleName,
                _allVisibleOverride = _allVisible,
                Cancellation = Cancellation,
                Stop = Stop,
            };

            if (TryClaimStaleModel(cacheKey, out StaleModelEntry stale))
            {
                scaled = inner.Patch(
                    _database.ModelSpace,
                    false,
                    stale.List,
                    stale.Handles,
                    stale.Layers != null ? stale.List.LayerMask(stale.Layers) : 0,
                    stale.Layers
                );
            }
            else
            {
                scaled = inner.Build(_database.ModelSpace, false);
            }

            _scaledModels[cacheKey] = scaled;
            return scaled;
        }

        private static string ModelOverrideKey(
            string scaleName,
            string viewPrefix,
            IReadOnlyList<DxfLayerViewportProperties> looks
        )
        {
            var sorted = new List<DxfLayerViewportProperties>(looks);
            sorted.Sort(
                (a, b) =>
                {
                    int cmp = StringComparer.OrdinalIgnoreCase.Compare(a.Layer.Name, b.Layer.Name);
                    return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.Layer.Name, b.Layer.Name);
                }
            );

            var sb = new StringBuilder();
            sb.Append(viewPrefix ?? "ov");
            sb.Append('|');
            sb.Append(scaleName ?? string.Empty);

            for (int i = 0; i < sorted.Count; i++)
            {
                DxfLayerViewportProperties look = sorted[i];
                sb.Append('|');
                sb.Append(look.Layer.Name);
                sb.Append(':');
                sb.Append(look.IsColorOverridden ? '1' : '0');
                sb.Append(',');
                sb.Append(SafeRgb(look.Color).ToString("X6", CultureInfo.InvariantCulture));
                sb.Append(',');
                sb.Append(IndexOfColor(look.Color));
                sb.Append(',');
                sb.Append(look.IsLineWeightOverridden ? '1' : '0');
                sb.Append(',');
                sb.Append((int)look.LineWeight);
                sb.Append(',');
                sb.Append(look.IsLinetypeOverridden ? '1' : '0');
                sb.Append(',');
                sb.Append(look.Linetype ?? "Continuous");
                sb.Append(',');
                sb.Append(look.IsTransparencyOverridden ? '1' : '0');
                sb.Append(',');
                sb.Append(look.Transparency.IsByAlpha ? look.Transparency.Alpha : -1);
            }

            return sb.ToString();
        }

        /// <summary>
        /// The display list of model space seen through a viewport whose view is not a plan: model space drawn through the
        /// projection, its shapes taken into the display coordinates and drawn by their first two, what the projection does not
        /// take (text, hatches, blocks) placed as the plan of the world is, with the layers as the viewport has them.
        /// </summary>
        private DisplayList2 ModelProjected(
            DxfViewport viewport,
            GeoTransform3 projection,
            List<DxfLayerViewportProperties> looks,
            string scaleName,
            double twist
        )
        {
            // Kept in the table of the scaled models, which a change of model space updates, under a key no scale's name has.
            GeoVector3 direction = viewport.ViewDirection;
            GeoPoint3 target = viewport.ViewTarget;
            string viewKey = string.Join(
                "|",
                "view",
                scaleName ?? string.Empty,
                _allVisible ? "all" : "only",
                twist == 0.0 ? string.Empty : twist.ToString("R", CultureInfo.InvariantCulture),
                direction.X.ToString("R", CultureInfo.InvariantCulture),
                direction.Y.ToString("R", CultureInfo.InvariantCulture),
                direction.Z.ToString("R", CultureInfo.InvariantCulture),
                target.X.ToString("R", CultureInfo.InvariantCulture),
                target.Y.ToString("R", CultureInfo.InvariantCulture),
                target.Z.ToString("R", CultureInfo.InvariantCulture)
            );
            string key = looks == null ? viewKey : ModelOverrideKey(scaleName, viewKey, looks);
            _scaledModels = _scaledModels ?? new Dictionary<string, DisplayList2>(StringComparer.Ordinal);

            if (_scaledModels.TryGetValue(key, out DisplayList2 drawn))
            {
                return drawn;
            }

            // The plan of the world as the projection shows it: where (x, y, 0) goes, and the way x and y run from there.
            GeoPoint3 origin = projection.Transform(new GeoPoint3(0.0, 0.0, 0.0));
            GeoPoint3 along = projection.Transform(new GeoPoint3(1.0, 0.0, 0.0));
            GeoPoint3 up = projection.Transform(new GeoPoint3(0.0, 1.0, 0.0));
            var inner = new DisplayBuilder(_database, _document, _resolveAlpha, _isPlot)
            {
                Overrules = Overrules,
                _scaleOverride = scaleName,
                _allVisibleOverride = _allVisible,
                _viewportTwist = twist,
                _projection = projection,
                Cancellation = Cancellation,
                Stop = Stop,
                _rootMatrix = new Affine2(
                    along.X - origin.X,
                    along.Y - origin.Y,
                    up.X - origin.X,
                    up.Y - origin.Y,
                    origin.X,
                    origin.Y
                ),
            };

            if (looks != null)
            {
                foreach (DxfLayerViewportProperties look in looks)
                {
                    inner._layers[look.Layer.Name] = new LayerState(look.Layer, look, _defaultWeight, _resolveAlpha);
                }
            }

            if (TryClaimStaleModel(key, out StaleModelEntry stale))
            {
                drawn = inner.Patch(
                    _database.ModelSpace,
                    false,
                    stale.List,
                    stale.Handles,
                    stale.Layers != null ? stale.List.LayerMask(stale.Layers) : 0,
                    stale.Layers
                );
            }
            else
            {
                drawn = inner.Build(_database.ModelSpace, false);
            }

            _scaledModels[key] = drawn;
            return drawn;
        }

        /// <summary>A shape taken through a projection, which is a rotation and a move: the shape in the display coordinates; the shape as it is where there is none.</summary>
        private static object Projected(object shape, GeoTransform3 projection)
        {
            if (projection == null)
            {
                return shape;
            }

            switch (shape)
            {
                case GeoPoint3 point:
                    return projection.Transform(point);
                case GeoLine3 line:
                    return line.TransformBy(projection);
                case GeoRay3 ray:
                    return ray.TransformBy(projection);
                case GeoXLine3 xline:
                    return xline.TransformBy(projection);
                case GeoArc3 arc:
                    return arc.TransformBy(projection);
                case GeoCircle3 circle:
                    return circle.TransformBy(projection);
                case GeoPolylineArc3 chain:
                    return chain.TransformBy(projection);
                case GeoPolygonArc3 ring:
                    return ring.TransformBy(projection);
                case GeoFace3 face:
                    return face.TransformBy(projection);
                case GeoPolyline3 polyline:
                    return polyline.TransformBy(projection);
                case GeoPolygon3 polygon:
                    return polygon.TransformBy(projection);
                case GeoTriangle3 triangle:
                    return triangle.TransformBy(projection);
                case GeoEllipse3 ellipse:
                    return ellipse.TransformBy(projection);
                case GeoSpline3 spline:
                    return spline.TransformBy(projection);
                default:
                    return shape;
            }
        }

        // Draws a TEXT and gives the point it is held by, as it stands on the page: what Insertion snaps to.
        private GeoPoint2 DrawText(
            DxfDBText text,
            Frame frame,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName,
            double heightFactor = 1.0,
            TextContextOverride? contextOverride = null
        )
        {
            // The spaces before and after the words kept: AutoCAD justifies the words by them (mirror-insert GHMI1), "ABC " on the
            // right of its baseline a space further left than "ABC".
            // Its properties read in one pass of its groups, where each read alone looks for its own through them.
            DxfDBText.DisplayRead read = text.ReadForDisplay();

            // An attribute definition of a space shows its tag; a constant one of an INSERT its value.
            string said =
                frame.RootHandle == null && !ShowsAsInserted && text is DxfAttributeDefinition
                    ? CadDefinitionWords.Of(text)
                    : read.TextString;
            string value = DecodeDbText(Trimmed(said ?? string.Empty, '\n', '\n'), out byte[] marks);

            // A TEXT of spaces alone draws nothing and, in a TrueType font, takes its room in the extents all the same, as AutoCAD
            // 2021 has it: "   " of arial.ttf 10 high at (100, 50) puts EXTMAX at (111.64, 62.65). In an SHX font it takes none.
            bool blank = string.IsNullOrWhiteSpace(value);

            if (
                string.IsNullOrEmpty(value)
                || !(read.Height > 0.0)
                || double.IsInfinity(read.Height)
                || (blank && (value.IndexOf('\n') >= 0 || !IsFoundTrueType(Style(read.TextStyleName).Face)))
            )
            {
                return default;
            }

            DxfTextHorizontalMode horizontalMode =
                contextOverride.HasValue && contextOverride.Value.HasHorizontalMode
                    ? contextOverride.Value.HorizontalMode
                    : read.HorizontalMode;
            bool simple =
                horizontalMode == DxfTextHorizontalMode.TextLeft && read.VerticalMode == DxfTextVerticalMode.TextBase;
            GeoPoint3 at;

            if (contextOverride.HasValue)
            {
                TextContextOverride ctx = contextOverride.Value;

                if (
                    simple
                    || horizontalMode == DxfTextHorizontalMode.TextAlign
                    || horizontalMode == DxfTextHorizontalMode.TextFit
                )
                {
                    at = ctx.HasPosition ? ctx.Position : text.Position;
                }
                else
                {
                    at = ctx.HasAlignment ? ctx.AlignmentPoint : read.At;
                }
            }
            else
            {
                at =
                    horizontalMode == DxfTextHorizontalMode.TextAlign || horizontalMode == DxfTextHorizontalMode.TextFit
                        ? text.Position
                        : read.At;
            }

            NotePointZ(at, frame);
            int horizontal;

            switch (horizontalMode)
            {
                case DxfTextHorizontalMode.TextCenter:
                case DxfTextHorizontalMode.TextMid:
                    horizontal = 1;
                    break;
                case DxfTextHorizontalMode.TextRight:
                    horizontal = 2;
                    break;
                default:
                    horizontal = 0;
                    break;
            }

            int vertical;

            switch (read.VerticalMode)
            {
                case DxfTextVerticalMode.TextBottom:
                    vertical = 1;
                    break;
                case DxfTextVerticalMode.TextVerticalMid:
                    vertical = 2;
                    break;
                case DxfTextVerticalMode.TextTop:
                    vertical = 3;
                    break;
                default:
                    // Middle (72 of 4) holds the text by the middle of its words up and down as well as across, as AutoCAD
                    // 2021's JUSTIFYTEXT writes it: "HELLO" 5 high and 23.33 wide from (10, 10) is held by (21.67, 12.5).
                    vertical = horizontalMode == DxfTextHorizontalMode.TextMid ? 2 : 0;
                    break;
            }

            Affine2 m = frame.Matrix;
            double textHeight = read.Height * heightFactor;
            double widthFactor = read.WidthFactor;
            double textRotation =
                contextOverride.HasValue && contextOverride.Value.HasRotation
                    ? contextOverride.Value.Rotation
                    : read.Rotation;

            if (
                contextOverride.HasValue
                && (
                    horizontalMode == DxfTextHorizontalMode.TextAlign || horizontalMode == DxfTextHorizontalMode.TextFit
                )
                && read.VerticalMode == DxfTextVerticalMode.TextBase
            )
            {
                TextContextOverride ctx = contextOverride.Value;

                if (ctx.HasPosition && ctx.HasAlignment)
                {
                    double cdx = ctx.OcsAlignX - ctx.OcsPosX;
                    double cdy = ctx.OcsAlignY - ctx.OcsPosY;
                    double ctxSpan = Math.Sqrt(cdx * cdx + cdy * cdy);
                    var axes = new DxfOcsTransform.Axes(text.Normal);
                    GeoPoint3 ownPos = text.Position;
                    GeoPoint3 ownAlign = text.AlignmentPoint;
                    GeoVector3 ocsPos = axes.FromWorld(new GeoVector3(ownPos.X, ownPos.Y, ownPos.Z));
                    GeoVector3 ocsAlign = axes.FromWorld(new GeoVector3(ownAlign.X, ownAlign.Y, ownAlign.Z));
                    double sdx = ocsAlign.X - ocsPos.X;
                    double sdy = ocsAlign.Y - ocsPos.Y;
                    double shownSpan = Math.Sqrt(sdx * sdx + sdy * sdy);

                    if (ctxSpan > 1E-12)
                    {
                        textRotation = Math.Atan2(cdy, cdx);

                        if (shownSpan > 1E-12)
                        {
                            if (horizontalMode == DxfTextHorizontalMode.TextAlign)
                            {
                                textHeight = read.Height * (ctxSpan / shownSpan);
                            }
                            else
                            {
                                widthFactor = read.WidthFactor * (ctxSpan / (shownSpan * heightFactor));
                            }
                        }
                    }
                }
            }

            if (
                !contextOverride.HasValue
                && (
                    horizontalMode == DxfTextHorizontalMode.TextAlign || horizontalMode == DxfTextHorizontalMode.TextFit
                )
                && read.VerticalMode == DxfTextVerticalMode.TextBase
                && heightFactor == 1.0
                && TryFitToPoints(text, out double fit, out double direction)
            )
            {
                if (horizontalMode == DxfTextHorizontalMode.TextAlign)
                {
                    textHeight *= fit;
                }
                else
                {
                    widthFactor *= fit;
                }

                textRotation = direction;
            }

            bool upsideDown = read.IsMirroredInY;
            GeoVector3 normal = read.Normal;

            if (Math.Abs(normal.X) > 1E-9 || Math.Abs(normal.Y) > 1E-9)
            {
                // A TEXT on a tilted plane is seen as the plane's axes are seen in plan: its turn is measured in the plane, and
                // the letters are squeezed and leaned as the plane is.
                // Seen edge on, the plane has no area in plan, and the letters none either: AutoCAD shows the text as a line as
                // long as it, which a hair of area keeps.
                double flat = GeometryHelper.Tolerance.Default.EqualVector;
                var axes = new DxfOcsTransform.Axes(
                    Math.Abs(normal.Z) < flat
                        ? new GeoVector3(normal.X, normal.Y, normal.Z < 0.0 ? -flat : flat)
                        : normal
                );
                GeoVector3 right = axes.ToWorld(GeoVector3.XAxis);
                GeoVector3 up = axes.ToWorld(GeoVector3.YAxis);
                m = new Affine2(
                    m.A * right.X + m.C * right.Y,
                    m.B * right.X + m.D * right.Y,
                    m.A * up.X + m.C * up.Y,
                    m.B * up.X + m.D * up.Y,
                    m.E,
                    m.F
                );
            }
            // A TEXT seen from below, normal (0, 0, -1), as MIRROR and EXPLODE leave a mirrored one: its turn is measured from
            // the negative X axis, clockwise, and its letters stand to the right of the way they run.
            else if (CadMTextEdit.FacesDown(normal))
            {
                textRotation = Math.PI - textRotation;
                upsideDown = !upsideDown;
            }

            if (ShouldMatchPaperOrientation(text, frame))
            {
                textRotation -= _viewportTwist;
            }

            double turn = OrientStretched(
                m,
                textRotation,
                read.IsMirroredInX,
                upsideDown,
                read.Oblique,
                out bool backward,
                out double heightScale,
                out double widthRatio,
                out double slant
            );
            TextFont textStyle = Style(read.TextStyleName);
            CadFontFace face = textStyle.Face;
            // The point is in world coordinates: placed by the block's matrix, not by the plane's.
            double anchorX = frame.Matrix.X(at.X, at.Y);
            double anchorY = frame.Matrix.Y(at.X, at.Y);
            bool middleOfWords =
                horizontalMode == DxfTextHorizontalMode.TextMid && read.VerticalMode == DxfTextVerticalMode.TextBase;

            // An SHX font's letters are set down to its depth below the baseline already, where they are held by the bottom.
            if (
                (middleOfWords || (vertical == 1 && face.Shx == null))
                && !IsVerticalShx(textStyle)
                && Rise(face, face.Bold, face.Italic, value, middleOfWords) is double heights
            )
            {
                // How far above the point held by the baseline is.
                double rise = heights * textHeight * (upsideDown ? -1.0 : 1.0);
                double upX = -Math.Sin(textRotation) * rise;
                double upY = Math.Cos(textRotation) * rise;
                anchorX += m.A * upX + m.C * upY;
                anchorY += m.B * upX + m.D * upY;
                // The anchor is on the baseline now; left at bottom, a text with a measured depth would be raised by it again.
                vertical = vertical == 1 && value.IndexOf('\n') >= 0 ? 1 : 0;
            }

            // Words centred or on the right are placed by the sum of their advances where they are drawn (and the canvas, the
            // plot and the viewer each do): moved to where the box AutoCAD justifies by puts them.
            if (horizontal != 0 && JustifyShift(face, value, horizontal) is double over && over != 0.0)
            {
                double along = over * textHeight * widthFactor * (read.IsMirroredInX ? -1.0 : 1.0);
                double alongX = Math.Cos(textRotation) * along;
                double alongY = Math.Sin(textRotation) * along;
                anchorX += m.A * alongX + m.C * alongY;
                anchorY += m.B * alongX + m.D * alongY;
            }

            DisplayText2 shown = Text(
                face,
                value,
                anchorX,
                anchorY,
                textHeight * heightScale,
                turn,
                widthFactor * widthRatio,
                horizontal,
                vertical,
                style,
                handle,
                layerName,
                slant,
                backward,
                marks,
                IsVerticalShx(textStyle)
            );

            OfText(shown, face);

            if (shown.Parts == null)
            {
                MeasureTrueType(shown, face);
            }

            shown.IsQuick = _quick;
            list.Add(shown);
            return new GeoPoint2(frame.Matrix.X(at.X, at.Y), frame.Matrix.Y(at.X, at.Y));
        }

        /// <summary>Whether a face is a TrueType font the drawing finds, whose letters are read from its own file.</summary>
        private static bool IsFoundTrueType(CadFontFace face) =>
            face.Shx == null
            && HasOwnLetters(face, face.Bold, face.Italic)
            && CadTextInk.Of(face, face.Bold, face.Italic).TrueType != null;

        /// <summary>
        /// How far, in heights at the width factor 1, the words of a TrueType TEXT centred or on the right stand from where
        /// the sum of their advances alone puts them: AutoCAD 2021 justifies by the box from the start of the baseline to the
        /// last pen, the ink past either counted, so that "jf" of arial.ttf 10 high on the right has its j 92.53 from a point
        /// at 100, not 93.02, its f reaching 0.48 past its advance. Of the ink only that left of the first letter and right of
        /// the last counts, so that "f." of timesi.ttf ends at its dot. Nought where no ink reaches past them, and for an SHX
        /// font or one whose letters are not read, which are placed as they are.
        /// </summary>
        private static double? JustifyShift(CadFontFace face, string words, int horizontal)
        {
            if (face.Shx != null || words.IndexOf('\n') >= 0 || !HasOwnLetters(face, face.Bold, face.Italic))
            {
                return null;
            }

            CadTextInk ink = CadTextInk.Of(face, face.Bold, face.Italic);

            if (ink.TrueType == null)
            {
                return null;
            }

            double pen = 0.0;
            double left = 0.0;
            double right = 0.0;
            bool first = true;
            int at = 0;

            while (at < words.Length)
            {
                CadTextInk.Letter letter = ink.Next(words, ref at);

                if (letter.HasInk)
                {
                    left = first ? Math.Min(0.0, pen + letter.Left) : left;
                    right = pen + letter.Right;
                    first = false;
                }

                pen += letter.Advance;
            }

            double past = Math.Max(0.0, right - pen);
            return horizontal == 1 ? -(left + past) / 2.0 : -past;
        }

        private string _fitFontPath;

        // What was found for a fitted text, kept with it: measuring one copies it, which over 20,000 texts took 540 ms of every
        // build. The library writes a new record for every change of a text and never changes the bytes of one, so the record
        // stands for all the text says (a command, UNDO and a program alike); what the factor is measured from besides are its
        // style, the fonts and the search path. A font file rewritten on disk is not seen, as the fonts read are kept too.
        private sealed class FitMeasure
        {
            internal byte[] Bytes;
            internal int Start;
            internal int End;
            internal CadFonts Fonts;
            internal string Searched;
            internal string StyleName;
            internal FitStyle Style;

            // Whether the text is annotative, asked when the figure is first wanted again; null until then.
            internal bool? Annotative;

            // The factor of TryFitToPoints, nought where there is nothing to fit, and the turn it gives.
            internal double Factor;
            internal double Direction;
        }

        // What of a text style the measure reads: its files, its flags and the typeface its extended data names.
        private struct FitStyle : IEquatable<FitStyle>
        {
            private string _file;
            private string _bigFile;
            private string _typeFace;
            private bool _bold;
            private bool _italic;
            private bool _shapes;
            private bool _vertical;

            internal static FitStyle Of(DxfTextStyleTableRecord style)
            {
                if (style == null)
                {
                    return default;
                }

                DxfFontDescriptor face = style.Font;
                return new FitStyle
                {
                    _file = style.FileName,
                    _bigFile = style.BigFontFileName,
                    _typeFace = face.TypeFace,
                    _bold = face.Bold,
                    _italic = face.Italic,
                    _shapes = style.IsShapeFile,
                    _vertical = style.IsVertical,
                };
            }

            public bool Equals(FitStyle other) =>
                _bold == other._bold
                && _italic == other._italic
                && _shapes == other._shapes
                && _vertical == other._vertical
                && string.Equals(_file, other._file, StringComparison.Ordinal)
                && string.Equals(_bigFile, other._bigFile, StringComparison.Ordinal)
                && string.Equals(_typeFace, other._typeFace, StringComparison.Ordinal);
        }

        private static readonly ConditionalWeakTable<DxfDBText, FitMeasure> s_fits =
            new ConditionalWeakTable<DxfDBText, FitMeasure>();

        // The styles the fitted texts of a build name, each read once for it.
        private readonly Dictionary<string, FitStyle> _fitStyles = new Dictionary<string, FitStyle>(
            StringComparer.OrdinalIgnoreCase
        );

        private FitStyle FitStyleOf(string name)
        {
            if (!_fitStyles.TryGetValue(name, out FitStyle style))
            {
                DxfTextStyleTable styles = _database.TextStyleTable;
                style = FitStyle.Of(styles.Has(name) ? styles[name] : null);
                _fitStyles.Add(name, style);
            }

            return style;
        }

        // A TEXT set to Fit or Aligned of a DXF as AutoCAD 2021 computes it on opening, whatever height and width factor its
        // groups give: the factor the one or the other is multiplied by to bring the words from the first point to the second,
        // by the measure the library fits a text with (that of a copy, so that nothing of the drawing changes), and their turn.
        // False for a DWG, which AutoCAD opens as stored, and where there is nothing to fit: a definition, a mirrored or a
        // vertical text, two points at one place, and words the drawing's fonts do not measure.
        /// <summary>
        /// Writes into the fitted and aligned TEXT and ATTRIB of a drawing opened from a DXF the width factor or the height
        /// that fills its two points, where they are not so already, as AutoCAD 2021 does on opening: "Steel column" in
        /// txt.shx, 5 high from (0, 0) to (100, 0) set to Fit with a width factor of 1 is saved with 1.875. Only a text whose
        /// letters are read is measured; one in a font that is not found keeps what the file says, and so does one with %%c in
        /// Ebrima, Gadugi, Leelawadee UI, Segoe UI Light or Segoe UI Semibold, whose diameter sign AutoCAD draws from a linked
        /// font at a size the library does not measure ("%%c" of ebrima.ttf 100 high is 143.17 wide).
        /// </summary>
        /// <param name="document">The document opened.</param>
        /// <param name="cancellationToken">What stops the opening.</param>
        internal static void FitTextsAsRead(CadDocument document, System.Threading.CancellationToken cancellationToken)
        {
            var builder = new DisplayBuilder(document.Database, document);
            int seen = 0;

            foreach (DxfBlockTableRecord record in document.Database.BlockTable)
            {
                foreach (DxfEntity entity in record)
                {
                    if ((++seen & 4095) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    if (entity is DxfDBText own)
                    {
                        builder.FitTextAsRead(own);
                    }
                    else if (entity is DxfBlockReference reference)
                    {
                        foreach (DxfAttributeReference attribute in reference.AttributeCollection)
                        {
                            builder.FitTextAsRead(attribute);
                        }
                    }
                }
            }
        }

        // The families whose list of linked fonts opens with a scaled entry: the library measures their %%c by the face's own
        // U+00D8, where AutoCAD 2021 draws a linked letter.
        private static readonly string[] ScaledLinks =
        {
            "Ebrima",
            "Gadugi",
            "Leelawadee UI", // not translated: a font name
            "Segoe UI Light", // not translated: a font name
            "Segoe UI Semibold", // not translated: a font name
        };

        private void FitTextAsRead(DxfDBText text)
        {
            if (
                (
                    text.HorizontalMode != DxfTextHorizontalMode.TextAlign
                    && text.HorizontalMode != DxfTextHorizontalMode.TextFit
                )
                || (
                    text.TextString.IndexOf("%%c", StringComparison.OrdinalIgnoreCase) >= 0
                    && _document.IsTrueTypeText(text)
                    && HasScaledLinks(Style(text.TextStyleName).Face)
                )
                || !TryFitAsRead(text, out double fit)
                || Math.Abs(fit - 1.0) <= 1E-9
            )
            {
                return;
            }

            if (text.HorizontalMode == DxfTextHorizontalMode.TextAlign)
            {
                text.Height *= fit;
            }
            else
            {
                text.WidthFactor *= fit;
            }
        }

        // The factor of TryFitToPoints, and one of an attribute definition too, which the display fits its own way: AutoCAD
        // 2021 fits one of model space by its tag and one of a block by its default value on opening a DXF.
        private bool TryFitAsRead(DxfDBText text, out double factor)
        {
            if (!(text is DxfAttributeDefinition))
            {
                return TryFitToPoints(text, out factor, out _);
            }

            var measure = new FitMeasure { StyleName = text.TextStyleName };
            MeasureFit(text, measure);
            factor = measure.Factor;
            return factor > 0.0 && !double.IsInfinity(factor);
        }

        private static bool HasScaledLinks(CadFontFace face)
        {
            string family = CadTextInk.Of(face, face.Bold, face.Italic).TrueType?.TypeFace;
            return ScaledLinks.Contains(family, StringComparer.OrdinalIgnoreCase);
        }

        private bool TryFitToPoints(DxfDBText text, out double factor, out double direction)
        {
            factor = 1.0;
            direction = 0.0;

            if (_document == null || CadDrawingFile.IsDwgName(_document.FileName) || text is DxfAttributeDefinition)
            {
                return false;
            }

            DxfItem item = text.Item;
            DxfFile.Rec record = item.File.RecordAt(item, 0);

            // An annotative text's points and height stand in objects of their own, which change while its record does not:
            // it is measured every time.
            if (
                !s_fits.TryGetValue(text, out FitMeasure kept)
                || !ReferenceEquals(kept.Bytes, record.Bytes)
                || kept.Start != record.Start
                || kept.End != record.End
                || !ReferenceEquals(kept.Fonts, _document.Fonts)
                || !string.Equals(kept.Searched, _database.FontSearchPath, StringComparison.Ordinal)
                || !kept.Style.Equals(FitStyleOf(kept.StyleName))
                || (kept.Annotative ?? (kept.Annotative = text.Annotative == DxfAnnotativeStates.True)).Value
            )
            {
                string styleName = text.TextStyleName;
                kept = new FitMeasure
                {
                    Bytes = record.Bytes,
                    Start = record.Start,
                    End = record.End,
                    Fonts = _document.Fonts,
                    Searched = _database.FontSearchPath,
                    StyleName = styleName,
                    Style = FitStyleOf(styleName),
                };
                MeasureFit(text, kept);

                // Two builds may measure one text at once: either's figure is the same.
                lock (s_fits)
                {
                    s_fits.Remove(text);
                    s_fits.Add(text, kept);
                }
            }

            factor = kept.Factor;
            direction = kept.Direction;
            return factor > 0.0 && !double.IsInfinity(factor);
        }

        private void MeasureFit(DxfDBText text, FitMeasure measure)
        {
            if (text.IsDefaultAlignment || IsVerticalShx(Style(measure.StyleName)))
            {
                return;
            }

            var axes = new DxfOcsTransform.Axes(text.Normal);
            GeoPoint3 first = text.Position;
            GeoPoint3 second = text.AlignmentPoint;
            GeoVector3 from = axes.FromWorld(new GeoVector3(first.X, first.Y, first.Z));
            GeoVector3 to = axes.FromWorld(new GeoVector3(second.X, second.Y, second.Z));

            if (!(Math.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y)) > 1E-9))
            {
                return;
            }

            measure.Direction = Math.Atan2(to.Y - from.Y, to.X - from.X);

            // The folders are put together once for a build: a drawing may hold thousands of such texts.
            _fitFontPath = _fitFontPath ?? Lisp.LispActiveX.MeasuringScope.PathOf(_document);

            using (new Lisp.LispActiveX.MeasuringScope(_document, _database, _fitFontPath))
            {
                // The library fits only words on their baseline, and AutoCAD 2021 fits those of a vertical mode the same.
                var fitted = (DxfDBText)text.Clone();

                if (fitted.VerticalMode != DxfTextVerticalMode.TextBase)
                {
                    fitted.VerticalMode = DxfTextVerticalMode.TextBase;
                }

                // AutoCAD 2021 fits backwards and upside-down words too: their width is that of the words read straight.
                fitted.IsMirroredInX = false;
                fitted.IsMirroredInY = false;

                if (fitted.IsMeasured)
                {
                    fitted.Realign(inNoFile: true);
                    measure.Factor =
                        text.HorizontalMode == DxfTextHorizontalMode.TextAlign
                            ? fitted.Height / text.Height
                            : fitted.WidthFactor / text.WidthFactor;
                }
            }
        }

        /// <summary>
        /// How far above the point it is held by the baseline of a TEXT held by its bottom or by the middle of its words is,
        /// in heights: as AutoCAD 2021 holds them, the bottom of a TrueType text is the font's descent below the baseline
        /// (0.296 of the height for arial.ttf; the strokes of an SHX text are set the font's depth up already, so this is not
        /// asked of one held by its bottom); Middle is the middle of the ink of the words themselves, "Hgpx" of arial.ttf 10
        /// high having its baseline 3.53 below the point and "HHH" 5. Null where the style's letters are not read, neither a loaded SHX font
        /// nor a TrueType file of the name: the words of the face drawn in its place are then held as their box is.
        /// </summary>
        internal static double? Rise(CadFontFace face, bool bold, bool italic, string words, bool middleOfWords)
        {
            if (!HasOwnLetters(face, bold, italic))
            {
                return null;
            }

            if (middleOfWords)
            {
                CadTextInk ink = CadTextInk.Of(face, bold, italic);
                double low = double.MaxValue;
                double high = double.MinValue;
                int at = 0;

                while (at < words.Length)
                {
                    CadTextInk.Letter letter = ink.Next(words, ref at);

                    if (letter.HasInk)
                    {
                        low = Math.Min(low, letter.Bottom);
                        high = Math.Max(high, letter.Top);
                    }
                }

                return high < low ? -0.5 : -(low + high) / 2.0;
            }

            return CadTextInk.Cell(face.Name, bold, italic, out _, out double descent) ? descent : 0.0;
        }

        // Which font names are of TrueType files the machine has: one table for each of regular, bold, italic and both, as
        // CadTextInk keeps its sizes, since on .NET Framework a key of the three together costs several times a string's.
        private static readonly ConcurrentDictionary<string, bool>[] OwnLetters =
        {
            new ConcurrentDictionary<string, bool>(),
            new ConcurrentDictionary<string, bool>(),
            new ConcurrentDictionary<string, bool>(),
            new ConcurrentDictionary<string, bool>(),
        };

        /// <summary>
        /// Whether a face's letters are read: an SHX font that is loaded, or a TrueType file found by its name. An SHX font that
        /// is not loaded is not, though Windows may hold a TrueType file of its name, "txt" among them.
        /// </summary>
        internal static bool HasOwnLetters(CadFontFace face, bool bold, bool italic)
        {
            if (face.Shx != null)
            {
                return true;
            }

            string name = face.Name;

            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            // Kept by name: every TEXT held by its bottom asks, and a name that is a path asks the disk. A path with no file
            // yet is not kept, so that the file is found once it is there.
            ConcurrentDictionary<string, bool> own = OwnLetters[(bold ? 1 : 0) + (italic ? 2 : 0)];

            if (own.TryGetValue(name, out bool kept))
            {
                return kept;
            }

            string extension = CadTrueTypeFonts.SafeExtension(name);
            bool found =
                extension != ".shx"
                && !(string.IsNullOrEmpty(extension) && CadCommands.IsKnownAutoCadShx(name))
                && CadTrueTypeFonts.FaceFileOf(name, bold, italic, out _) != null;

            if (found || !CadTrueTypeFonts.IsTrueTypePath(name) || !Path.IsPathRooted(name))
            {
                own[name] = found;
            }

            return found;
        }

        // The letters are a TEXT's: a letter its face lacks may be one of a font linked to the face. Asked for where a letter
        // can be, so that a face's file is not read for plain words.
        private static void OfText(DisplayText2 shown, CadFontFace face)
        {
            shown.IsOfText = true;

            if (face.Shx == null && shown.Text != null && shown.Text.Any(c => c >= 0x2000))
            {
                shown.LinkedFamily = CadTextInk.Of(face, face.Bold, face.Italic, true).LinkedFamilyOf;
            }
        }

        /// <summary>
        /// Gives a text of Korean, Chinese or Japanese letters drawn in a TrueType font the width of its widest line as its
        /// letters are set, by the file's advances or the canvas's measure, in place of 0.6 of its height a letter: those
        /// letters are a full em wide, so that the guess leaves the right of a line to be neither picked nor crossed. The
        /// words of other letters keep the guess, which AutoCAD's own rows of TEXTALIGN are matched with; an SHX text is
        /// measured by its strokes already.
        /// </summary>
        private static void MeasureTrueType(DisplayText2 shown, CadFontFace face)
        {
            string words = shown.Text;

            if (face.Shx != null || !(HasFullWidth(words) || string.IsNullOrWhiteSpace(words)))
            {
                return;
            }

            CadTextInk ink = CadTextInk.Of(face, face.Bold, face.Italic, shown.IsOfText);
            double widest = 0.0;
            double line = 0.0;
            int at = 0;

            while (at < words.Length)
            {
                if (words[at] == '\n')
                {
                    widest = Math.Max(widest, line);
                    line = 0.0;
                    at++;
                }
                else
                {
                    line += ink.Next(words, ref at).Advance;
                }
            }

            widest = Math.Max(widest, line);

            if (widest > 0.0)
            {
                // The canvas sets the letters of a file it reads by its own measure, which the file's advances are brought to as MTEXT
                // draws its runs (CadTextInk.DrawFactor, 1 where the face is not read).
                shown.SetMeasure(widest * shown.Height * shown.WidthFactor / ink.DrawFactor, 0.0);
            }
        }

        /// <summary>Whether the words have a letter that is a full em wide: Hangul, Han (the extensions B to G, past the first plane, among them), kana or a full-width form.</summary>
        private static bool HasFullWidth(string words)
        {
            for (int i = 0; i < words.Length; i++)
            {
                int c = words[i];

                if (char.IsHighSurrogate(words[i]) && i + 1 < words.Length && char.IsLowSurrogate(words[i + 1]))
                {
                    c = char.ConvertToUtf32(words[i], words[i + 1]);
                    i++;
                }

                if (
                    (c >= 0x1100 && c <= 0x11FF)
                    || (c >= 0x2E80 && c <= 0xD7FF)
                    || (c >= 0xF900 && c <= 0xFAFF)
                    || (c >= 0xFF00 && c <= 0xFFEF)
                    || (c >= 0x20000 && c <= 0x3FFFF)
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Decodes a single-line TEXT string in one left-to-right pass, as AutoCAD 2021 draws it: <c>%%U</c>, <c>%%K</c> and
        /// <c>%%O</c> toggle underline (1), strikeout (2) and overline (4) in <paramref name="marks"/>; <c>%%d</c>/<c>%%p</c>/
        /// <c>%%c</c> decode to <c>°</c>, <c>±</c>, <c>∅</c> (U+2205); <c>%%%</c> decodes to <c>%</c>; and <c>%%n</c>..
        /// <c>%%nnn</c> (1 to 3 digits) decodes to the character of that code.
        /// </summary>
        internal static string DecodeDbText(string value, out byte[] marks)
        {
            marks = null;

            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            if (value.IndexOf("%%", StringComparison.Ordinal) < 0 && value.IndexOf('\r') < 0)
            {
                return value;
            }

            var words = new StringBuilder(value.Length);
            var lined = new List<byte>(value.Length);
            byte now = 0;
            bool anyMark = false;

            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];

                if (ch == '\r')
                {
                    continue;
                }

                if (ch == '%' && i + 2 < value.Length && value[i + 1] == '%')
                {
                    char code = char.ToLowerInvariant(value[i + 2]);
                    byte mark = (byte)(
                        code == 'u' ? 1
                        : code == 'k' ? 2
                        : code == 'o' ? 4
                        : 0
                    );

                    if (mark != 0)
                    {
                        now ^= mark;
                        anyMark = true;
                        i += 2;
                        continue;
                    }

                    if (code == 'd' || code == 'p' || code == 'c')
                    {
                        words.Append(
                            code == 'd' ? '°'
                            : code == 'p' ? '±'
                            : '\u2205'
                        );
                        lined.Add(now);
                        i += 2;
                        continue;
                    }

                    if (CadMTextContent.TryReadTextPercentCode(value, i, out char decoded, out int consumed))
                    {
                        if (decoded != '\0')
                        {
                            words.Append(decoded);
                            lined.Add(now);
                        }

                        i += consumed - 1;
                        continue;
                    }
                }

                words.Append(ch);
                lined.Add(now);
            }

            if (anyMark)
            {
                marks = lined.ToArray();
            }

            return words.ToString();
        }

        /// <summary>Marks the text just drawn as that of a field, where the document draws fields on a grey ground and the text holds one.</summary>
        private void MarkField(DxfEntity text, int before, DisplayList2 list)
        {
            if (
                _document == null
                || !_document.FieldDisplay
                || list.Count <= before
                || !(list.Items[list.Count - 1] is DisplayText2 drawn)
                || !CadFields.Has(text)
            )
            {
                return;
            }

            drawn.IsField = true;
        }

        /// <summary>
        /// The width the display gives the words of a text (<see cref="DisplayText2.EstimatedWidth"/>), in the text's own units:
        /// by the advances of its SHX font's letters, or of its TrueType font's where it is of Korean, Chinese or Japanese letters
        /// (<see cref="MeasureTrueType"/>), else 0.6 of its height a letter; nought for a text of no words.
        /// </summary>
        internal double WidthOf(DxfDBText text)
        {
            string value = Trimmed(DecodeDbText(CadDefinitionWords.Of(text), out _), '\n', ' ');

            if (value.Length == 0 || !(text.Height > 0.0))
            {
                return 0.0;
            }

            TextFont textStyle = Style(text.TextStyleName);
            CadFontFace face = textStyle.Face;
            DisplayText2 shown = Text(
                face,
                value,
                0.0,
                0.0,
                text.Height,
                0.0,
                text.WidthFactor,
                0,
                0,
                null,
                null,
                null,
                text.Oblique,
                false,
                null,
                IsVerticalShx(textStyle)
            );
            OfText(shown, face);
            MeasureTrueType(shown, face);
            return shown.EstimatedWidth;
        }

        /// <summary>Whether the display draws a text in an SHX font.</summary>
        internal bool IsInShx(DxfDBText text) => FaceOf(text.TextStyleName).Shx != null;

        /// <summary>
        /// Where the words of a text start and where their ink runs, along its baseline from the point it is placed by, in the
        /// text's own units, as AutoCAD 2021's MIRROR measures them with MIRRTEXT 0 (probed in its console): in an SHX font by the
        /// box <c>textbox</c> gives (<see cref="ShxBox"/>), in which an arc is reached by the points it bulges to and not by the
        /// strokes the display draws, the words justified by that box; in a TrueType font by the outlines of its
        /// file, the ink read as though the words started after any spaces before them, as AutoCAD reads it, and the words
        /// justified by their advances, centred from the ink's left where it is left of their start. "ABC" of arial.ttf 2.5 high
        /// on the left is inked from -0.0051 to 7.0430; centred, it starts at -3.5880. "ABC123" of opencad2d.shx 10 high on the
        /// left is inked from 1.0000 to 42.2488, the strokes of its 3 ending at 41.4954. False where the font's letters are not read.
        /// </summary>
        internal bool InkOf(DxfDBText text, out double start, out double left, out double right)
        {
            start = 0.0;
            left = 0.0;
            right = 0.0;

            // The spaces before and after the words kept, which AutoCAD justifies by and the display leaves out.
            string value = DecodeDbText(CadDefinitionWords.Of(text), out _);

            if (value.Trim().Length == 0 || !(text.Height > 0.0))
            {
                return false;
            }

            TextFont textStyle = Style(text.TextStyleName);
            CadFontFace face = textStyle.Face;
            bool verticalStyle = IsVerticalShx(textStyle);
            double factor = text.WidthFactor <= 0.0 ? 1.0 : text.WidthFactor;
            int horizontal =
                text.HorizontalMode == DxfTextHorizontalMode.TextCenter
                || text.HorizontalMode == DxfTextHorizontalMode.TextMid
                    ? 1
                : text.HorizontalMode == DxfTextHorizontalMode.TextRight ? 2
                : 0;

            if (face.Shx != null)
            {
                if (verticalStyle)
                {
                    start = 0.0;

                    if (ShxBox(text, out left, out right, out _, out _))
                    {
                        return true;
                    }

                    return ShxInk(face, value, text.Height, factor, 0, true, out left, out right, out _, out _);
                }

                if (ShxBox(text, out double boxLeft, out double boxRight, out _, out _))
                {
                    // The words are justified by that box, or from their start to their last pen where they end in a space.
                    double justifyLeft = boxLeft;
                    double justifyRight = boxRight;

                    if (value[value.Length - 1] == ' ')
                    {
                        ShxText.Strokes(
                            face,
                            value,
                            0.0,
                            0.0,
                            text.Height,
                            0.0,
                            factor,
                            0,
                            0,
                            0.0,
                            false,
                            0.0,
                            out double run
                        );
                        justifyLeft = Math.Min(0.0, boxLeft);
                        justifyRight = Math.Max(run, boxRight);
                    }

                    start =
                        horizontal == 0 ? 0.0
                        : horizontal == 1 ? -(justifyLeft + justifyRight) / 2.0
                        : -justifyRight;
                    left = start + boxLeft;
                    right = start + boxRight;
                    return true;
                }

                // The font the display draws in is not one the drawing's fonts find: by the strokes the display draws. The ink
                // from where the words start, then from the point they are justified at: the difference is their start.
                if (
                    !ShxInk(face, value, text.Height, factor, 0, false, out double from, out _, out _, out _)
                    || !ShxInk(face, value, text.Height, factor, horizontal, false, out left, out right, out _, out _)
                )
                {
                    return false;
                }

                start = left - from;
                return true;
            }

            CadTextInk ink = CadTextInk.Of(face, face.Bold, face.Italic, true);

            if (!ink.IsRead)
            {
                return false;
            }

            double size = text.Height * factor;
            double pen = 0.0;
            double skipped = 0.0;
            double first = double.MaxValue;
            double inkLeft = double.MaxValue;
            double inkRight = double.MinValue;
            bool begun = false;
            int i = 0;

            while (i < value.Length)
            {
                CadTextInk.Letter letter = ink.Next(value, ref i);

                if (letter.HasInk)
                {
                    begun = true;
                    first = Math.Min(first, pen + letter.Left);
                    inkLeft = Math.Min(inkLeft, pen - skipped + letter.Left);
                    inkRight = Math.Max(inkRight, pen - skipped + letter.Right);
                }
                else if (!begun)
                {
                    skipped += letter.Advance;
                }

                pen += letter.Advance;
            }

            if (inkLeft > inkRight)
            {
                return false;
            }

            double advance = pen * size;
            start =
                horizontal == 0 ? 0.0
                : horizontal == 1 ? -(advance + Math.Min(0.0, first * size)) / 2.0
                : -advance;
            left = start + (inkLeft * size);
            right = start + (inkRight * size);
            return true;
        }

        /// <summary>
        /// How far below and above its baseline the ink of a text runs, as AutoCAD 2021's MIRROR measures it with MIRRTEXT 0
        /// (probed in its console, mirror-insert GHMI1): in an SHX font by the box <c>textbox</c> gives (<see cref="ShxBox"/>), in
        /// a TrueType font by the outlines of its file. "Q1" of arial.ttf 1.5 high reaches below its baseline by the tail of its
        /// Q, so that it is turned over about a line 0.705 above its baseline, not 0.75; "ABC123" of opencad2d.shx 10 high is
        /// boxed from -0.6299 to 10.7063, the arcs of its C, 2 and 3 reaching past the strokes' 0 and 10. False where the font's
        /// letters are not read, and where the words have no ink.
        /// </summary>
        internal bool InkHeightOf(DxfDBText text, out double bottom, out double top)
        {
            bottom = double.MaxValue;
            top = double.MinValue;
            string value = DecodeDbText(CadDefinitionWords.Of(text), out _);

            if (value.Trim().Length == 0 || !(text.Height > 0.0))
            {
                return false;
            }

            TextFont textStyle = Style(text.TextStyleName);
            CadFontFace face = textStyle.Face;

            if (face.Shx == null)
            {
                // A TrueType font only where the style names one: an SHX font the display has not, drawn in another, is not
                // measured by that other, whose letters stand unlike the missing font's.
                CadTextInk ink = CadTextInk.Of(face, face.Bold, face.Italic);

                if (!ink.IsRead || !NamesTrueType(text.TextStyleName))
                {
                    return false;
                }

                int i = 0;

                while (i < value.Length)
                {
                    CadTextInk.Letter letter = ink.Next(value, ref i);

                    if (letter.HasInk)
                    {
                        bottom = Math.Min(bottom, letter.Bottom * text.Height);
                        top = Math.Max(top, letter.Top * text.Height);
                    }
                }

                return bottom <= top;
            }

            if (ShxBox(text, out _, out _, out bottom, out top))
            {
                return true;
            }

            // The font the display draws in is not one the drawing's fonts find: by the strokes the display draws.
            double factor = text.WidthFactor <= 0.0 ? 1.0 : text.WidthFactor;
            return ShxInk(
                face,
                value,
                text.Height,
                factor,
                0,
                IsVerticalShx(textStyle),
                out _,
                out _,
                out bottom,
                out top
            );
        }

        /// <summary>Whether a text style names a TrueType font: a file of .ttf, .ttc or .otf, or a typeface; false for one not found.</summary>
        private bool NamesTrueType(string styleName)
        {
            try
            {
                DxfTextStyleTableRecord record = _database.TextStyleTable[
                    string.IsNullOrEmpty(styleName) ? "Standard" : styleName
                ];

                if (record == null)
                {
                    return false;
                }

                string file = record.FileName ?? string.Empty;
                return file.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                    || file.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase)
                    || file.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)
                    || !string.IsNullOrEmpty(record.Font.TypeFace)
                    || (_document?.Fonts.IsFamilyName(file.Trim()) == true && FaceOf(styleName).Shx == null);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// The box the words of a text fill in the SHX font of its style, upright and unslanted, from where they start, as the
        /// drawing's fonts measure it for <c>textbox</c> and the bounding box of the text (its <c>GeometricExtents</c>), which
        /// AutoCAD 2021 mirrors a text by: a box of the strokes and of the points the arcs bulge to, "ABC123" of opencad2d.shx
        /// 10 high from (1.0000, -0.6299) to (42.2488, 10.7063) where its strokes run from y 0 to 10. False where the drawing's
        /// fonts do not find the font (<see cref="CadDocument.TextInk"/> has them set to look in the document's folders), and
        /// where the words have no ink.
        /// </summary>
        private static bool ShxBox(DxfDBText text, out double left, out double right, out double bottom, out double top)
        {
            left = right = bottom = top = 0.0;

            try
            {
                // Measured on a copy turned back to nought, as the entity is not touched.
                var copy = (DxfDBText)CadDefinitionWords.Shown(text).Clone();
                copy.Rotation = 0.0;
                copy.Oblique = 0.0;
                copy.IsMirroredInX = false;
                copy.IsMirroredInY = false;

                // One seen from below is measured as from above, where its words run along X.
                if (CadMTextEdit.FacesDown(copy.Normal))
                {
                    copy.Normal = GeoVector3.ZAxis;
                }

                GeoAabb3 box = copy.GeometricExtents;

                if (box.IsEmpty || (box.Max - box.Min).Length <= GeometryHelper.Tolerance.Default.EqualPoint)
                {
                    return false;
                }

                GeoPoint3 at = copy.Position;
                left = box.Min.X - at.X;
                right = box.Max.X - at.X;
                bottom = box.Min.Y - at.Y;
                top = box.Max.Y - at.Y;
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>
        /// The unrotated local ink box of a vertical SHX text relative to its anchor point, preserving
        /// <see cref="DxfDBText.Oblique"/>, <see cref="DxfDBText.WidthFactor"/> and <see cref="DxfDBText.HorizontalMode"/>;
        /// false where the text is not vertical SHX or has no ink.
        /// </summary>
        internal bool VerticalShxLocalBox(
            DxfDBText text,
            out double left,
            out double right,
            out double bottom,
            out double top
        )
        {
            left = right = bottom = top = 0.0;
            string value = DecodeDbText(CadDefinitionWords.Of(text), out _);

            if (value.Trim().Length == 0 || !(text.Height > 0.0))
            {
                return false;
            }

            TextFont textStyle = Style(text.TextStyleName);

            if (!IsVerticalShx(textStyle))
            {
                return false;
            }

            double factor = text.WidthFactor <= 0.0 ? 1.0 : text.WidthFactor;
            int horizontal =
                text.HorizontalMode == DxfTextHorizontalMode.TextCenter
                || text.HorizontalMode == DxfTextHorizontalMode.TextMid
                    ? 1
                : text.HorizontalMode == DxfTextHorizontalMode.TextRight ? 2
                : 0;
            return ShxInk(
                textStyle.Face,
                value,
                text.Height,
                factor,
                horizontal,
                true,
                out left,
                out right,
                out bottom,
                out top,
                text.Oblique
            );
        }

        /// <summary>The ink box of some words in an SHX font, upright, from the point they are justified at; false where they have none.</summary>
        private static bool ShxInk(
            CadFontFace face,
            string value,
            double height,
            double factor,
            int horizontal,
            bool verticalStyle,
            out double left,
            out double right,
            out double bottom,
            out double top,
            double oblique = 0.0
        )
        {
            List<double[]> strokes = ShxText.Strokes(
                face,
                value,
                0.0,
                0.0,
                height,
                0.0,
                factor,
                horizontal,
                0,
                oblique,
                false,
                0.0,
                out _,
                out bool hasFrame,
                out double frameX0,
                out double frameY0,
                out double frameX1,
                out double frameY1,
                null,
                verticalStyle
            );

            if (verticalStyle)
            {
                left = frameX0;
                right = frameX1;
                bottom = frameY0;
                top = frameY1;
                return hasFrame;
            }

            left = double.MaxValue;
            right = double.MinValue;
            bottom = double.MaxValue;
            top = double.MinValue;

            foreach (double[] stroke in strokes)
            {
                for (int p = 0; p + 1 < stroke.Length; p += 2)
                {
                    left = Math.Min(left, stroke[p]);
                    right = Math.Max(right, stroke[p]);
                    bottom = Math.Min(bottom, stroke[p + 1]);
                    top = Math.Max(top, stroke[p + 1]);
                }
            }

            return left <= right && bottom <= top;
        }

        /// <summary>
        /// A text drawn in a face: by the canvas in the face's name where it is no SHX font; else as the strokes of its letters
        /// (<see cref="ShxText"/>), its width that of their advances and its frame reaching down to the font's depth below the
        /// baseline, by which a text aligned at its bottom stands, as AutoCAD stands one.
        /// </summary>
        private static DisplayText2 Text(
            CadFontFace face,
            string value,
            double x,
            double y,
            double height,
            double rotation,
            double widthFactor,
            int horizontal,
            int vertical,
            DisplayStyle style,
            string handle,
            string layerName,
            double oblique,
            bool backward,
            byte[] marks = null,
            bool verticalStyle = false
        )
        {
            if (face.Shx == null)
            {
                var drawn = new DisplayText2(
                    value,
                    x,
                    y,
                    height,
                    rotation,
                    widthFactor,
                    horizontal,
                    vertical,
                    style,
                    handle,
                    layerName,
                    face.Name,
                    oblique,
                    backward
                )
                {
                    IsBold = face.Bold,
                    IsItalic = face.Italic,
                };

                if (marks != null && HasAnyMark(marks))
                {
                    return WithTrueTypeMarks(
                        drawn,
                        face,
                        value,
                        x,
                        y,
                        height,
                        rotation,
                        widthFactor,
                        horizontal,
                        vertical,
                        style,
                        handle,
                        layerName,
                        oblique,
                        backward,
                        marks
                    );
                }

                return drawn;
            }

            double factor = widthFactor <= 0.0 ? 1.0 : widthFactor;
            double descent = height * face.Shx.Below / face.Shx.Above;
            List<double[]> strokes = ShxText.Strokes(
                face,
                value,
                x,
                y,
                height,
                rotation,
                factor,
                horizontal,
                vertical,
                oblique,
                backward,
                descent,
                out double width,
                out bool hasFrame,
                out double frameX0,
                out double frameY0,
                out double frameX1,
                out double frameY1,
                marks,
                verticalStyle
            );
            return new DisplayText2(
                value,
                x,
                y,
                height,
                rotation,
                factor,
                horizontal,
                vertical,
                style,
                handle,
                layerName,
                face.Name,
                oblique,
                backward,
                strokes,
                width,
                descent,
                verticalStyle,
                verticalStyle && hasFrame,
                frameX0,
                frameY0,
                frameX1,
                frameY1
            );
        }

        /// <summary>Whether words of a TEXT are lined under, over or through, by <c>%%u</c>, <c>%%o</c> or <c>%%k</c>.</summary>
        internal static bool HasLineCodes(string words)
        {
            DecodeDbText(words, out byte[] marks);
            return marks != null && HasAnyMark(marks);
        }

        private static bool HasAnyMark(byte[] marks)
        {
            for (int i = 0; i < marks.Length; i++)
            {
                if (marks[i] != 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Wraps a TrueType text that carries <c>%%u</c>, <c>%%k</c> or <c>%%o</c> marks with its underline,
        /// strikethrough and overline strokes (<see cref="DisplayText2.Parts"/>), matching SHX and MTEXT levels.
        /// </summary>
        private static DisplayText2 WithTrueTypeMarks(
            DisplayText2 whole,
            CadFontFace face,
            string value,
            double x,
            double y,
            double height,
            double rotation,
            double widthFactor,
            int horizontal,
            int vertical,
            DisplayStyle style,
            string handle,
            string layerName,
            double oblique,
            bool backward,
            byte[] marks
        )
        {
            OfText(whole, face);
            MeasureTrueType(whole, face);
            var inner = new DisplayText2(
                value,
                x,
                y,
                height,
                rotation,
                widthFactor,
                horizontal,
                vertical,
                style,
                handle,
                layerName,
                face.Name,
                oblique,
                backward
            )
            {
                IsBold = face.Bold,
                IsItalic = face.Italic,
            };
            OfText(inner, face);
            MeasureTrueType(inner, face);

            double factor = widthFactor <= 0.0 ? 1.0 : widthFactor;
            CadTextInk ink = CadTextInk.Of(face, face.Bold, face.Italic, true);
            bool useInk = ink.IsRead;
            double inkScale = useInk ? height * factor / ink.DrawFactor : 0.6 * height * factor;
            double cos = Math.Cos(rotation);
            double sin = Math.Sin(rotation);
            double slant = Math.Tan(oblique);
            DisplayStyle lineStyle =
                style == null || style.Dashes == null
                    ? style
                    : new DisplayStyle(style.Rgb, style.LineWeight, null)
                    {
                        ColorIndex = style.ColorIndex,
                        PlotStyle = style.PlotStyle,
                        Alpha = style.Alpha,
                    };

            // Count lines so vertical alignment matches SkiaCanvasRenderer.DrawText.
            int lineCount = 1;

            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] == '\n')
                {
                    lineCount++;
                }
            }

            double lineStep = height * 1.25;
            double top = height;
            double bottom = -(lineCount - 1) * lineStep;
            double shift =
                vertical == 0 ? 0.0
                : vertical == 1 ? -bottom
                : vertical == 2 ? -(top + bottom) / 2.0
                : -top;

            var parts = new List<DisplayItem2> { inner };
            int pos = 0;

            for (int lineIndex = 0; lineIndex < lineCount; lineIndex++)
            {
                int lineEnd = value.IndexOf('\n', pos);
                if (lineEnd < 0)
                {
                    lineEnd = value.Length;
                }

                var lefts = new List<double>();
                var advances = new List<double>();
                var lined = new List<byte>();
                double pen = 0.0;
                bool anyLined = false;
                int cursor = pos;

                while (cursor < lineEnd)
                {
                    int charAt = cursor;
                    double advance;

                    if (useInk)
                    {
                        advance = ink.Next(value, ref cursor).Advance * inkScale;
                    }
                    else
                    {
                        if (
                            char.IsHighSurrogate(value[cursor])
                            && cursor + 1 < lineEnd
                            && char.IsLowSurrogate(value[cursor + 1])
                        )
                        {
                            cursor += 2;
                        }
                        else
                        {
                            cursor++;
                        }

                        advance = inkScale;
                    }

                    byte mark = charAt < marks.Length ? marks[charAt] : (byte)0;
                    lefts.Add(pen);
                    advances.Add(advance);
                    lined.Add(mark);
                    anyLined |= mark != 0;
                    pen += advance;
                }

                if (anyLined)
                {
                    double left =
                        horizontal == 0 ? 0.0
                        : horizontal == 1 ? -pen / 2.0
                        : -pen;
                    double baseline = shift - (lineIndex * lineStep);

                    foreach (byte mark in new byte[] { 1, 2, 4 })
                    {
                        double up =
                            (
                                mark == 1 ? -0.2
                                : mark == 2 ? 0.5
                                : 1.2
                            ) * height;

                        for (int k = 0; k < lined.Count; k++)
                        {
                            if ((lined[k] & mark) == 0)
                            {
                                continue;
                            }

                            int last = k;

                            while (last + 1 < lined.Count && (lined[last + 1] & mark) != 0)
                            {
                                last++;
                            }

                            double from = left + lefts[k] + (up * slant);
                            double to = left + lefts[last] + advances[last] + (up * slant);
                            double ly = baseline + up;
                            double fx = backward ? -from : from;
                            double tx = backward ? -to : to;
                            parts.Add(
                                new DisplayPolyline2(
                                    new[]
                                    {
                                        x + (fx * cos) - (ly * sin),
                                        y + (fx * sin) + (ly * cos),
                                        x + (tx * cos) - (ly * sin),
                                        y + (tx * sin) + (ly * cos),
                                    },
                                    false,
                                    lineStyle,
                                    handle,
                                    layerName
                                )
                            );
                            k = last;
                        }
                    }
                }

                pos = lineEnd + 1;
            }

            if (parts.Count > 1)
            {
                whole.SetParts(parts);
            }

            return whole;
        }

        private void DrawMText(
            DxfMText text,
            Frame frame,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName,
            DxfMText cacheKey = null
        )
        {
            string value = CleanText(text.Text);

            if (value.Length == 0 || !(text.TextHeight > 0.0) || double.IsInfinity(text.TextHeight))
            {
                return;
            }

            GeoPoint3 at = text.Location;
            NotePointZ(at, frame);
            int attach = (int)text.Attachment;
            int horizontal =
                attach == 2 || attach == 5 || attach == 8 ? 1
                : attach == 3 || attach == 6 || attach == 9 ? 2
                : 0;
            int vertical =
                attach <= 3 ? 3
                : attach <= 6 ? 2
                : 1;
            GeoVector3 direction = text.ReadingDirection;
            double twistOffset = ShouldMatchPaperOrientation(cacheKey ?? text, frame) ? _viewportTwist : 0.0;
            double rotation = Math.Atan2(direction.Y, direction.X) - twistOffset;
            Affine2 own = frame.Matrix;

            bool projected = TryProjectPlane(text, own, out Affine2 seen);

            if (projected)
            {
                frame.Matrix = seen;
            }

            Affine2 m = frame.Matrix;

            // Seen from below (MIRROR with MIRRTEXT 1), its up is on the other side of its direction, as CadMTextEdit.Axes has it.
            // The projection of a tilted plane has the side it is seen from in it already.
            bool below = text.Normal.Z < 0.0 && !projected;
            double turn = OrientStretched(
                m,
                rotation,
                false,
                below,
                ObliqueOf(text.TextStyleName),
                out bool backward,
                out double heightScale,
                out double widthRatio,
                out double _
            );
            string contents = text.Contents;
            string styleName = text.TextStyleName;
            ReadMTextCodes(
                contents,
                WidthFactorOf(styleName),
                out string fontName,
                out bool shx,
                out double widthFactor
            );
            CadFontFace face = FaceOfCode(fontName, shx) ?? FaceOf(styleName);

            // The text keeps its words, height and attachment as one text has them, for what reads it; it is drawn by its parts,
            // the words laid out as AutoCAD lays them.
            var whole = new DisplayText2(
                value,
                m.X(at.X, at.Y),
                m.Y(at.X, at.Y),
                text.TextHeight * heightScale,
                turn,
                widthFactor * widthRatio,
                horizontal,
                vertical,
                style,
                handle,
                layerName,
                face.Name,
                ObliqueOf(styleName),
                backward
            )
            {
                IsBold = face.Bold,
                IsItalic = face.Italic,
            };
            CadMTextLayout layout = LayoutOf(text, cacheKey ?? text, true);
            whole.SetMeasure(layout.ActualWidth * (heightScale * widthRatio), 0.0);
            whole.SetParts(
                MTextParts(text, layout, frame, style, handle, layerName, rotationOffset: -twistOffset, below: below)
            );
            whole.IsQuick = _quick;
            list.Add(whole);
            frame.Matrix = own;
        }

        // An MTEXT on a tilted plane is seen as AutoCAD 2021 has it, its plane projected to the plan, as a TEXT's is: "Abc Qj"
        // of arial.ttf 10 high on the normal (1, 1, 1), its direction (-1, 1, 0), reaches 34.32 up from its point, not 13.12
        // down. The matrix given places what is laid out turned by the direction's angle in plan, as the parts are.
        private static bool TryProjectPlane(DxfMText text, Affine2 m, out Affine2 seen)
        {
            seen = m;
            GeoVector3 normal = text.Normal;

            if (!(Math.Abs(normal.X) > 1E-9 || Math.Abs(normal.Y) > 1E-9))
            {
                return false;
            }

            // Seen edge on, the plane keeps a hair of area, as a TEXT's does.
            double flat = GeometryHelper.Tolerance.Default.EqualVector;
            var axes = new DxfOcsTransform.Axes(
                Math.Abs(normal.Z) < flat ? new GeoVector3(normal.X, normal.Y, normal.Z < 0.0 ? -flat : flat) : normal
            );
            GeoVector3 n = axes.ToWorld(GeoVector3.ZAxis);
            GeoVector3 direction = text.ReadingDirection;
            double out1 = (direction.X * n.X) + (direction.Y * n.Y) + (direction.Z * n.Z);
            var along = new GeoVector3(
                direction.X - (out1 * n.X),
                direction.Y - (out1 * n.Y),
                direction.Z - (out1 * n.Z)
            );
            double length = Math.Sqrt((along.X * along.X) + (along.Y * along.Y) + (along.Z * along.Z));

            if (!(length > flat))
            {
                return false;
            }

            along = new GeoVector3(along.X / length, along.Y / length, along.Z / length);
            GeoVector3 up = n.CrossProduct(along);
            double angle = Math.Atan2(direction.Y, direction.X);
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            double a = (along.X * cos) - (up.X * sin);
            double b = (along.Y * cos) - (up.Y * sin);
            double c = (along.X * sin) + (up.X * cos);
            double d = (along.Y * sin) + (up.Y * cos);
            GeoPoint3 at = text.Location;
            double e = at.X - ((a * at.X) + (c * at.Y));
            double f = at.Y - ((b * at.X) + (d * at.Y));
            seen = new Affine2(
                (m.A * a) + (m.C * b),
                (m.B * a) + (m.D * b),
                (m.A * c) + (m.C * d),
                (m.B * c) + (m.D * d),
                m.X(e, f),
                m.Y(e, f)
            );
            return true;
        }

        /// <summary>
        /// Reads the leading font (<c>\f</c>/<c>\F</c>) and width-factor (<c>\W</c>) codes before the first word of an MTEXT
        /// in a single scan.
        /// </summary>
        private static void ReadMTextCodes(
            string contents,
            double styleFactor,
            out string fontName,
            out bool shx,
            out double widthFactor
        )
        {
            fontName = null;
            shx = false;
            widthFactor = styleFactor;
            int i = 0;

            while (i < contents.Length)
            {
                if (contents[i] == '{')
                {
                    i++;
                    continue;
                }

                if (contents[i] != '\\' || i + 1 >= contents.Length)
                {
                    break;
                }

                char code = contents[i + 1];

                if ("LlOoKk".IndexOf(code) >= 0)
                {
                    i += 2;
                    continue;
                }

                if (code == 'S' || !CadMTextCodes.TryRead(contents, i, out CadMTextCode read))
                {
                    break;
                }

                if (code == 'f' || code == 'F')
                {
                    string font = read.Value.Split('|')[0].Trim();

                    if (font.Length > 0)
                    {
                        fontName = font;
                        shx = code == 'F';
                    }
                }
                else if (code == 'W')
                {
                    // As the content reads it: no number is the narrowest, 0.1, and so is any below it.
                    widthFactor = read.HasNumber
                        ? Math.Max(0.1, read.Times ? widthFactor * read.Number : read.Number)
                        : 0.1;
                }

                i = read.End;
            }
        }

        /// <summary>
        /// The angle a text's baseline is drawn at under a frame, and whether it is drawn backwards: written backwards (its flag
        /// 2), upside down (its flag 4), or in a block inserted mirrored, as AutoCAD draws text in a mirrored block, MIRRTEXT
        /// applying to MIRROR alone. Upside down is backwards turned half round. A text none of these turn over is drawn at its
        /// own angle and the frame's, as before.
        /// </summary>
        private static double Orient(Affine2 m, double rotation, bool backward, bool upsideDown, out bool drawnBackward)
        {
            if (!backward && !upsideDown && m.Determinant >= 0.0 && m.IsSimilarity)
            {
                drawnBackward = false;
                return rotation + m.Rotation;
            }

            // The way the letters run and the way up, each turned over as the text says, carried by the frame.
            double cos = Math.Cos(rotation);
            double sin = Math.Sin(rotation);
            double ax = backward ? -cos : cos;
            double ay = backward ? -sin : sin;
            double bx = upsideDown ? sin : -sin;
            double by = upsideDown ? -cos : cos;
            double runX = m.A * ax + m.C * ay;
            double runY = m.B * ax + m.D * ay;
            double upX = m.A * bx + m.C * by;
            double upY = m.B * bx + m.D * by;
            double turn = Math.Atan2(runY, runX);
            drawnBackward = runX * upY - runY * upX < 0.0;

            if (!drawnBackward)
            {
                return turn;
            }

            // Drawn backwards, the letters run against the angle: the angle half a turn round, kept within a turn of nought.
            turn += Math.PI;
            return turn > Math.PI ? turn - 2.0 * Math.PI : turn;
        }

        /// <summary>
        /// <see cref="Orient(Affine2, double, bool, bool, out bool)"/> for a text that a frame may stretch unevenly (a block
        /// inserted with X and Y scales that differ), and what it changes of the letters: where the frame turns, mirrors and
        /// scales alike this is that call, <paramref name="height"/> the frame's scale, <paramref name="widthRatio"/> 1 and
        /// <paramref name="slant"/> the lean it was given. Where it does not, the letters stand as the block draws them: the
        /// baseline and the up direction (leaning as the text does) are carried through the frame, the height is that of the up
        /// direction across the baseline, the width factor takes the stretch along the baseline over it, and the lean carries
        /// what the frame shears. A block 2 along X and 1 along Y shows a text 2.5 high with a width factor of 1 as 2.5 high
        /// with a factor of 2; one 1 along X and 2 along Y, as 5 high with a factor of 0.5. These agree with the TEXT AutoCAD
        /// 2021's EXPLODE writes for such a block (measured in accoreconsole), with two exceptions: for a text with an oblique
        /// angle EXPLODE gives the same lean but a height and a width factor that carry a factor of the cosine of the angle
        /// (2.462 and 2.031 for 2.5 and 1 at 10 degrees in X 2, Y 1), which is not reproduced; and for a block turned over
        /// (X 3, Y -2, a text at 20 degrees) it writes the height 5.171 and width factor 1.403 as here but an oblique angle of
        /// 0, where this draws the letters backward at 166.4 degrees leaning -15 degrees, the same picture by the frame.
        /// </summary>
        /// <param name="m">The frame's transformation.</param>
        /// <param name="rotation">The text's own angle, in radians.</param>
        /// <param name="backward">Whether the text is written backwards.</param>
        /// <param name="upsideDown">Whether the text is written upside down.</param>
        /// <param name="oblique">The text's own lean, in radians clockwise from upright.</param>
        /// <param name="drawnBackward">Whether the letters come out backwards.</param>
        /// <param name="height">What the text's height is multiplied by.</param>
        /// <param name="widthRatio">What the text's width factor is multiplied by.</param>
        /// <param name="slant">The lean the letters are drawn with, in radians clockwise from upright.</param>
        /// <returns>The angle the baseline is drawn at, in radians.</returns>
        private static double OrientStretched(
            Affine2 m,
            double rotation,
            bool backward,
            bool upsideDown,
            double oblique,
            out bool drawnBackward,
            out double height,
            out double widthRatio,
            out double slant
        )
        {
            height = m.Scale;
            widthRatio = 1.0;
            slant = oblique;

            if (m.IsSimilarity)
            {
                return Orient(m, rotation, backward, upsideDown, out drawnBackward);
            }

            // The way the letters run and the way up (leaning as the text does), each turned over as the text says, carried by
            // the frame.
            double cos = Math.Cos(rotation);
            double sin = Math.Sin(rotation);
            double ax = backward ? -cos : cos;
            double ay = backward ? -sin : sin;
            double bx = upsideDown ? sin : -sin;
            double by = upsideDown ? -cos : cos;
            double lean = Math.Abs(oblique) <= 1.5 ? Math.Tan(oblique) : 0.0;
            double runX = m.A * ax + m.C * ay;
            double runY = m.B * ax + m.D * ay;
            double upX = m.A * (bx + lean * ax) + m.C * (by + lean * ay);
            double upY = m.B * (bx + lean * ax) + m.D * (by + lean * ay);
            double run = Math.Sqrt(runX * runX + runY * runY);
            double across = (runX * upY - runY * upX) / run;

            if (!(run > 1E-12) || !(Math.Abs(across) > 1E-12))
            {
                return Orient(m, rotation, backward, upsideDown, out drawnBackward);
            }

            double turn = Math.Atan2(runY, runX);
            drawnBackward = across < 0.0;
            height = Math.Abs(across);
            widthRatio = run / height;
            slant = Math.Atan((upX * runX + upY * runY) / run / height);

            if (!drawnBackward)
            {
                return turn;
            }

            turn += Math.PI;
            return turn > Math.PI ? turn - 2.0 * Math.PI : turn;
        }

        private void DrawHatch(
            DxfHatch hatch,
            Frame frame,
            LayerState layer,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layerName
        )
        {
            var rings = new List<double[]>();
            var ringTypes = new List<DxfHatchLoopTypes>();
            int loops = hatch.NumberOfLoops;

            if (loops > 0)
            {
                if (frame.Transform3D == null)
                {
                    NoteRunZ(hatch.Elevation, frame);
                }
                else
                {
                    try
                    {
                        NoteBoxZ(hatch.GeometricExtents, frame);
                    }
                    catch (Exception)
                    {
                        NoteRunZ(hatch.Elevation, frame);
                    }
                }
            }

            for (int i = 0; i < loops; i++)
            {
                DxfHatchLoop loop = hatch.GetLoopAt(i);

                if (
                    (loop.LoopType & (DxfHatchLoopTypes.Textbox | DxfHatchLoopTypes.External))
                    == (DxfHatchLoopTypes.Textbox | DxfHatchLoopTypes.External)
                )
                {
                    continue;
                }

                var chain = new List<double>();

                if (loop.IsPolyline)
                {
                    FlattenInto(loop.Polyline, frame.Matrix, chain);
                }
                else
                {
                    foreach (object curve in loop.Curves)
                    {
                        FlattenInto(curve, frame.Matrix, chain);
                    }
                }

                if (chain.Count >= 6)
                {
                    rings.Add(chain.ToArray());
                    ringTypes.Add(loop.LoopType);
                }
            }

            // A colour fills the closed loops alone, as AutoCAD 2021 plots it: an open polyline beside one is not filled, one
            // inside it cuts nothing out, and open loops alone are filled with nothing.
            bool IsOpen(DxfHatchLoopTypes type) => (type & DxfHatchLoopTypes.NotClosed) != 0;
            List<double[]> filled = rings;
            List<DxfHatchLoopTypes> filledTypes = ringTypes;

            if (ringTypes.Exists(IsOpen))
            {
                filled = rings.Where((ring, i) => !IsOpen(ringTypes[i])).ToList();
                filledTypes = ringTypes.Where(type => !IsOpen(type)).ToList();
            }

            if (rings.Count > 1)
            {
                DxfHatchStyle islands = hatch.HatchStyle;

                if (islands != DxfHatchStyle.Normal)
                {
                    bool same = ReferenceEquals(filled, rings);
                    rings = RingsOfStyle(rings, ringTypes, islands);
                    filled = same ? rings : RingsOfStyle(filled, filledTypes, islands);
                }
            }

            if (rings.Count == 0)
            {
                return;
            }

            if (!_fill)
            {
                // When FILLMODE is 0, AutoCAD 2021 draws nothing for any hatch (solid, gradient or patterned). Its
                // extents are not consistent there (left out when made at FILLMODE 0, kept when switched from 1); the
                // boundary box is kept here for ZOOM Extents and ZOOM Object.
                AddHiddenRingBounds(list, handle, rings);
                return;
            }

            if (filled.Count == 0 && (hatch.IsGradient || hatch.IsSolidFill))
            {
                AddHiddenRingBounds(list, handle, rings);
                return;
            }

            if (hatch.IsGradient)
            {
                // Evaluate the gradient stops through the core's EvaluateGradientColorAt (which handles both one-colour
                // ShadeTintValue and two-colour gradients identically to AutoCAD 2021).
                int mid = style.Rgb;
                float[] stopPositions;
                int[] stopColors;

                try
                {
                    DxfColor midColor = hatch.EvaluateGradientColorAt(0.5f);
                    mid = midColor == null ? mid : midColor.ColorValue & 0xFFFFFF;
                    DxfGradientColor[] raw = hatch.GetGradientColors();
                    var positions = new List<float>(4) { 0f };

                    if (raw != null)
                    {
                        for (int i = 0; i < raw.Length; i++)
                        {
                            float v = raw[i].Value;

                            if (v > 1E-5f && v < 1f - 1E-5f)
                            {
                                positions.Add(v);
                            }
                        }
                    }

                    positions.Add(1f);
                    positions.Sort();

                    // Deduplicate stops within 1e-5 so SkiaSharp always receives strictly non-decreasing positions.
                    var uniquePos = new List<float>(positions.Count);
                    var uniqueRgb = new List<int>(positions.Count);

                    for (int i = 0; i < positions.Count; i++)
                    {
                        float p = positions[i];

                        if (uniquePos.Count > 0 && p - uniquePos[uniquePos.Count - 1] < 1E-5f)
                        {
                            continue;
                        }

                        DxfColor evaluated = hatch.EvaluateGradientColorAt(p);
                        uniquePos.Add(p);
                        uniqueRgb.Add(evaluated == null ? mid : evaluated.ColorValue & 0xFFFFFF);
                    }

                    stopPositions = uniquePos.ToArray();
                    stopColors = uniqueRgb.ToArray();
                }
                catch (Exception)
                {
                    mid = style.Rgb;
                    stopPositions = new[] { 0f, 1f };
                    stopColors = new[] { mid, mid };
                }

                double u0x = Math.Cos(hatch.GradientAngle);
                double u0y = Math.Sin(hatch.GradientAngle);
                double ux = frame.Matrix.A * u0x + frame.Matrix.C * u0y;
                double uy = frame.Matrix.B * u0x + frame.Matrix.D * u0y;
                double angle = Math.Atan2(uy, ux);
                bool reflected = frame.Matrix.Determinant < 0.0;
                list.Add(
                    new DisplayGradient2(
                        filled,
                        DisplayGradient2.KindOf(hatch.GradientName),
                        angle,
                        hatch.GradientShift,
                        stopPositions,
                        stopColors,
                        WithPlotStyle(PlainStyleOf(mid, style.LineWeight, 0, style.Alpha), style.PlotStyle),
                        handle,
                        layerName
                    )
                    {
                        IsReflected = reflected,
                        IsHatchFill = true,
                    }
                );
                return;
            }

            if (hatch.IsSolidFill)
            {
                AddFilled(list, filled, style, handle, layerName, hatchFill: true);
                return;
            }

            HatchPattern pattern = PatternOf(hatch);

            if (pattern.Kind == HatchPatternKind.Solid)
            {
                // Past MaxHatchLines (ours; AutoCAD's HPMAXLINES is 100 000), a pattern is drawn as AutoCAD 2021 draws one past
                // its limit: a solid fill when FILLMODE is 1 (FILLMODE 0 already returned above with extents only).
                AddFilled(list, filled, style, handle, layerName, hatchFill: true);
                return;
            }

            // A pattern hatch with a background colour fills behind its lines on screen and in plots, taking the same colour
            // resolution (ACI, TrueColor, ByLayer, ByBlock) and plot-style mapping as any other fill.
            DxfColor background = hatch.BackgroundColor;
            bool hasBackground = background != null && !background.IsNone && filled.Count > 0;

            if (hasBackground)
            {
                ResolveColor(background, frame, layer, out int bgRgb, out int bgIndex);
                AddFilled(
                    list,
                    filled,
                    WithPlotStyle(PlainStyleOf(bgRgb, style.LineWeight, bgIndex, style.Alpha), style.PlotStyle),
                    handle,
                    layerName,
                    hatchFill: true
                );
            }

            if (pattern.Kind == HatchPatternKind.Empty)
            {
                if (!hasBackground)
                {
                    // A pattern the drawing holds no lines of, or whose lines miss every loop, draws nothing, as in AutoCAD 2021;
                    // its rings still count towards ZOOM Extents and ZOOM Object.
                    AddHiddenRingBounds(list, handle, rings);
                }

                return;
            }

            if (pattern.Kind == HatchPatternKind.Boundary)
            {
                // Fallback when reading the pattern throws an unexpected error: draw the boundary rings.
                foreach (double[] ring in rings)
                {
                    list.Add(new DisplayPolyline2(ring, true, style, handle, layerName));
                }

                return;
            }

            // The pattern's own dashes are in its lines; the hatch's linetype is not laid over them, as AutoCAD lays none.
            DisplayStyle plain = WithPlotStyle(
                PlainStyleOf(style.Rgb, style.LineWeight, style.ColorIndex, style.Alpha),
                style.PlotStyle
            );
            DisplaySegments2 segments =
                pattern.Lines.Count > DisplaySegments2.MostKept
                    ? new DisplaySegments2(
                        new DisplayHatchLines(pattern.Lines, pattern.Ecs, pattern.Elevation, frame.Matrix),
                        plain,
                        handle,
                        layerName
                    )
                    : new DisplaySegments2(PatternLines(pattern, frame.Matrix), plain, handle, layerName);
            segments.Rings = rings;
            list.Add(segments);
        }

        /// <summary>
        /// The rings of a hatch that its style fills, as AutoCAD fills them (measured by exploding a hatch of ANSI lines in
        /// accoreconsole) and as the core cuts a pattern by them: where any loop is flagged as the style takes (external for
        /// Ignore; external or outermost, which AutoCAD sets on the islands just inside the outermost loop, for Outer) those
        /// alone; else, for a hatch whose loops carry no such flag, those lying within no other ring (Ignore) or within at most
        /// one (Outer). A hatch of the Normal style keeps them all, filled by the even-odd rule.
        /// </summary>
        private static List<double[]> RingsOfStyle(
            List<double[]> rings,
            List<DxfHatchLoopTypes> types,
            DxfHatchStyle style
        )
        {
            DxfHatchLoopTypes wanted =
                style == DxfHatchStyle.Outer
                    ? DxfHatchLoopTypes.External | DxfHatchLoopTypes.Outermost
                    : DxfHatchLoopTypes.External;
            int deepest = style == DxfHatchStyle.Outer ? 1 : 0;
            var kept = new List<double[]>(rings.Count);

            if (types.Exists(t => (t & wanted) != 0))
            {
                for (int i = 0; i < rings.Count; i++)
                {
                    if ((types[i] & wanted) != 0)
                    {
                        kept.Add(rings[i]);
                    }
                }

                return kept;
            }

            // No loop says which it is: by how deep each lies. A ring can only lie within one whose box holds its own, so only
            // those are looked at, and five thousand loops side by side cost the boxes alone.
            double tolerance = RingTolerance;
            var boxes = new double[rings.Count][];

            for (int i = 0; i < rings.Count; i++)
            {
                boxes[i] = BoxOfRing(rings[i]);
            }

            for (int i = 0; i < rings.Count; i++)
            {
                int depth = 0;

                for (int j = 0; j < rings.Count && depth <= deepest; j++)
                {
                    if (
                        j != i
                        && boxes[j][0] <= boxes[i][0] + tolerance
                        && boxes[j][1] <= boxes[i][1] + tolerance
                        && boxes[j][2] >= boxes[i][2] - tolerance
                        && boxes[j][3] >= boxes[i][3] - tolerance
                        && RingWithin(rings[i], rings[j])
                        // Two rings each within the other, as one loop given twice, count once: the later within the earlier.
                        && (j < i || !RingWithin(rings[j], rings[i]))
                    )
                    {
                        depth++;
                    }
                }

                if (depth <= deepest)
                {
                    kept.Add(rings[i]);
                }
            }

            return kept;
        }

        private static double RingTolerance => GeometryHelper.Tolerance.Default.EqualPoint;

        private static double[] BoxOfRing(double[] ring)
        {
            var box = new[] { double.MaxValue, double.MaxValue, double.MinValue, double.MinValue };

            for (int k = 0; k + 1 < ring.Length; k += 2)
            {
                box[0] = Math.Min(box[0], ring[k]);
                box[1] = Math.Min(box[1], ring[k + 1]);
                box[2] = Math.Max(box[2], ring[k]);
                box[3] = Math.Max(box[3], ring[k + 1]);
            }

            return box;
        }

        /// <summary>
        /// Whether a ring lies within another, as the core's hatch counts how deep a loop lies: where more of the points it is
        /// drawn through (up to 32 of its corners) and the middles between them lie inside the other than outside it by the
        /// even-odd rule, those within the point tolerance of the other's edge not counted; where all of them are on that edge,
        /// the middle of its corners decides. So an island that shares two edges with the outer loop, a square 50 in the corner
        /// of one 100, lies within it by the corner that is not on the edge. (The core's own test is private to its hatch; this
        /// is its rule on the rings drawn.)
        /// </summary>
        private static bool RingWithin(double[] inner, double[] outer)
        {
            int corners = inner.Length / 2;
            int step = Math.Max(1, corners / 32);
            int inside = 0;
            int outside = 0;

            void Count(double x, double y)
            {
                if (DistanceToRing(outer, x, y) <= RingTolerance)
                {
                    return;
                }

                if (DisplayItem2.PointInRing(outer, x, y))
                {
                    inside++;
                }
                else
                {
                    outside++;
                }
            }

            for (int k = 0; k < corners; k += step)
            {
                int next = (k + 1) % corners;
                Count(inner[2 * k], inner[2 * k + 1]);
                Count((inner[2 * k] + inner[2 * next]) / 2.0, (inner[2 * k + 1] + inner[2 * next + 1]) / 2.0);
            }

            if (inside + outside == 0)
            {
                double cx = 0.0;
                double cy = 0.0;

                for (int k = 0; k < corners; k++)
                {
                    cx += inner[2 * k] / corners;
                    cy += inner[2 * k + 1] / corners;
                }

                return DisplayItem2.PointInRing(outer, cx, cy);
            }

            return inside > outside;
        }

        private static double DistanceToRing(double[] ring, double x, double y)
        {
            int corners = ring.Length / 2;
            double least = double.MaxValue;

            for (int k = 0, p = corners - 1; k < corners; p = k++)
            {
                least = Math.Min(
                    least,
                    DisplayItem2.SegmentDistance(x, y, ring[2 * p], ring[2 * p + 1], ring[2 * k], ring[2 * k + 1])
                );
            }

            return least;
        }

        /// <summary>Records the bounding box of a hatch's flattened rings as an extents-only entry on <paramref name="list"/>.</summary>
        private static void AddHiddenRingBounds(DisplayList2 list, string handle, IReadOnlyList<double[]> rings)
        {
            DisplayBox box = DisplayBox.Empty;

            foreach (double[] ring in rings)
            {
                for (int i = 0; i + 1 < ring.Length; i += 2)
                {
                    box = box.Add(ring[i], ring[i + 1]);
                }
            }

            list.AddHiddenBounds(handle, box);
        }

        /// <summary>
        /// The cached <see cref="HatchPattern"/> for <paramref name="hatch"/>: read once per <see cref="Build"/> however many
        /// INSERTs show it, so a wall block of 3 hatches inserted 1 500 times reads 3.
        /// </summary>
        private HatchPattern PatternOf(DxfHatch hatch)
        {
            if (!_patterns.TryGetValue(hatch, out HatchPattern pattern))
            {
                pattern = ReadPattern(hatch);
                _patterns[hatch] = pattern;
            }

            return pattern;
        }

        /// <summary>The lines of a hatch's pattern placed in the drawing under <paramref name="m"/>.</summary>
        private static double[] PatternLines(HatchPattern pattern, Affine2 m)
        {
            var xy = new double[pattern.Lines.Count * 4];
            int at = 0;
            pattern.Lines.Lay(
                (a, b) =>
                {
                    Place(pattern.Ecs, m, a.X, a.Y, pattern.Elevation, out xy[at], out xy[at + 1]);
                    Place(pattern.Ecs, m, b.X, b.Y, pattern.Elevation, out xy[at + 2], out xy[at + 3]);
                    at += 4;
                }
            );
            return xy;
        }

        /// <summary>
        /// The lines of a hatch's pattern cut by its loops, as <see cref="DxfHatch.GetHatchLinesData"/> gives them in the
        /// hatch's own system, with that system; <see cref="HatchPattern.Empty"/> where the hatch holds no pattern definitions,
        /// has zero spacing or zero dash period, or no line meets its loops; <see cref="HatchPattern.Solid"/> where it would
        /// draw more than <see cref="MaxHatchLines"/> (which a rough count from the spacing and the dashes refuses before the
        /// lines are worked out); and <see cref="HatchPattern.Boundary"/> when reading the pattern throws.
        /// </summary>
        private static HatchPattern ReadPattern(DxfHatch hatch)
        {
            try
            {
                int definitions = hatch.NumberOfPatternDefinitions;

                if (definitions == 0)
                {
                    return HatchPattern.Empty;
                }

                GeoAabb3 extents = hatch.GeometricExtents;

                if (extents.IsEmpty)
                {
                    return HatchPattern.Empty;
                }

                double dx = extents.Max.X - extents.Min.X;
                double dy = extents.Max.Y - extents.Min.Y;
                double dz = extents.Max.Z - extents.Min.Z;
                double diagonal = Math.Sqrt(dx * dx + dy * dy + dz * dz);

                if (double.IsNaN(diagonal) || double.IsInfinity(diagonal))
                {
                    return HatchPattern.Empty;
                }

                double estimate = 0.0;

                // For a flat hatch the lines of a family cross the box of its area by how far it reaches square to them, and
                // each runs no further than the longest chord of the box that way: a band 30000 by 150 is 150 across a level
                // family and 30000 along it, and 173 along a family at 60 degrees, not its diagonal both ways. A tilted one
                // is judged by the diagonal.
                bool flat = dz <= diagonal * 1E-9;

                for (int i = 0; i < definitions; i++)
                {
                    DxfPatternDefinition definition = hatch.GetPatternDefinitionAt(i);
                    double offset = Math.Sqrt(
                        definition.OffsetX * definition.OffsetX + definition.OffsetY * definition.OffsetY
                    );
                    double spacing = Math.Abs(
                        Math.Cos(definition.Angle) * definition.OffsetY
                            - Math.Sin(definition.Angle) * definition.OffsetX
                    );

                    if (
                        !(offset > 0.0)
                        || double.IsInfinity(offset)
                        || !(spacing > offset * 1E-12)
                        || double.IsInfinity(spacing)
                    )
                    {
                        return HatchPattern.Empty;
                    }

                    if (spacing <= diagonal * 1E-9)
                    {
                        return HatchPattern.Solid;
                    }

                    double cos = Math.Abs(Math.Cos(definition.Angle));
                    double sin = Math.Abs(Math.Sin(definition.Angle));
                    double across = flat ? dx * sin + dy * cos : diagonal;
                    // The longest chord a line of the family has across the box.
                    double along = flat
                        ? Math.Min(cos > 0.0 ? dx / cos : diagonal, sin > 0.0 ? dy / sin : diagonal)
                        : diagonal;
                    double perLine = 1.0;
                    IReadOnlyList<double> dashes = definition.GetDashes();

                    if (dashes.Count > 0)
                    {
                        double period = 0.0;

                        foreach (double dash in dashes)
                        {
                            if (double.IsNaN(dash) || double.IsInfinity(dash))
                            {
                                return HatchPattern.Empty;
                            }

                            period += Math.Abs(dash);
                        }

                        if (!(period > 0.0) || double.IsInfinity(period))
                        {
                            return HatchPattern.Empty;
                        }

                        perLine =
                            period <= diagonal * 1E-9 ? double.PositiveInfinity : (along / period + 1.0) * dashes.Count;
                    }

                    estimate += (across / spacing + 1.0) * perLine;
                }

                if (double.IsNaN(estimate))
                {
                    return HatchPattern.Empty;
                }

                if (estimate > 4.0 * MaxHatchLines)
                {
                    return HatchPattern.Solid;
                }

                // Laid through the hatch, which keeps no lines for it: GetHatchLinesData would hold 32 bytes a line for as
                // long as the drawing is open.
                DxfHatch.LineRuns lines = hatch.HatchLineRuns();

                if (lines.Count == 0)
                {
                    return HatchPattern.Empty;
                }

                if (lines.Count > MaxHatchLines)
                {
                    return HatchPattern.Solid;
                }

                return new HatchPattern(lines, hatch.Ecs, hatch.Elevation);
            }
            catch (Exception)
            {
                return HatchPattern.Boundary;
            }
        }

        private enum HatchPatternKind
        {
            Lines,
            Empty,
            Solid,
            Boundary,
        }

        /// <summary>The lines of a hatch's pattern in its own system, the system and its elevation, as read once.</summary>
        private sealed class HatchPattern
        {
            /// <summary>A pattern that draws nothing (no definitions, zero spacing/period, or no line crossing any loop).</summary>
            public static readonly HatchPattern Empty = new HatchPattern(
                null,
                default(GeoTransform3),
                0.0,
                HatchPatternKind.Empty
            );

            /// <summary>A pattern over <see cref="MaxHatchLines"/> that falls back to a solid fill (or nothing when FILLMODE is 0).</summary>
            public static readonly HatchPattern Solid = new HatchPattern(
                null,
                default(GeoTransform3),
                0.0,
                HatchPatternKind.Solid
            );

            /// <summary>Fallback drawn by its boundary rings when reading the pattern throws.</summary>
            public static readonly HatchPattern Boundary = new HatchPattern(
                null,
                default(GeoTransform3),
                0.0,
                HatchPatternKind.Boundary
            );

            public HatchPattern(DxfHatch.LineRuns lines, GeoTransform3 ecs, double elevation)
                : this(lines, ecs, elevation, HatchPatternKind.Lines) { }

            private HatchPattern(DxfHatch.LineRuns lines, GeoTransform3 ecs, double elevation, HatchPatternKind kind)
            {
                Lines = lines;
                Ecs = ecs;
                Elevation = elevation;
                Kind = kind;
            }

            public DxfHatch.LineRuns Lines { get; }

            public GeoTransform3 Ecs { get; }

            public double Elevation { get; }

            public HatchPatternKind Kind { get; }
        }

        /// <summary>A point of an entity's own system taken to the world and then into the drawing.</summary>
        private static void Place(
            GeoTransform3 ecs,
            Affine2 m,
            double x,
            double y,
            double z,
            out double px,
            out double py
        )
        {
            double wx = ecs[0, 0] * x + ecs[0, 1] * y + ecs[0, 2] * z + ecs[0, 3];
            double wy = ecs[1, 0] * x + ecs[1, 1] * y + ecs[1, 2] * z + ecs[1, 3];
            px = m.X(wx, wy);
            py = m.Y(wx, wy);
        }

        private static string CleanText(string value, bool trim = true)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            // Words with no code and no carriage return in them are the words as they stand: no builder, no second string.
            string cleaned = NeedsCleaning(value) ? Cleaned(value) : value;
            return trim ? Trimmed(cleaned, '\n', ' ') : cleaned;
        }

        /// <summary>Whether <see cref="Cleaned"/> would change the words: they have a carriage return, or a code for a degree, a plus-minus or a diameter sign.</summary>
        private static bool NeedsCleaning(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];

                if (c == '\r')
                {
                    return true;
                }

                if (c == '%' && i + 2 < value.Length && value[i + 1] == '%')
                {
                    char code = char.ToLowerInvariant(value[i + 2]);

                    if (code == 'd' || code == 'p' || code == 'c')
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>The words without the characters <paramref name="first"/> and <paramref name="second"/> at either end, as <c>Trim</c> of the two cuts them, but the characters are not put in an array of their own for each call.</summary>
        private static string Trimmed(string value, char first, char second)
        {
            int start = 0;
            int end = value.Length;

            while (start < end && (value[start] == first || value[start] == second))
            {
                start++;
            }

            while (end > start && (value[end - 1] == first || value[end - 1] == second))
            {
                end--;
            }

            if (start == 0 && end == value.Length)
            {
                return value;
            }

            return start == end ? string.Empty : value.Substring(start, end - start);
        }

        private static string Cleaned(string value)
        {
            var builder = new StringBuilder(value.Length);

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];

                if (c == '%' && i + 2 < value.Length && value[i + 1] == '%')
                {
                    char code = char.ToLowerInvariant(value[i + 2]);

                    if (code == 'd')
                    {
                        builder.Append('°');
                        i += 2;
                        continue;
                    }

                    if (code == 'p')
                    {
                        builder.Append('±');
                        i += 2;
                        continue;
                    }

                    if (code == 'c')
                    {
                        builder.Append('\u2205');
                        i += 2;
                        continue;
                    }
                }

                if (c == '\r')
                {
                    continue;
                }

                builder.Append(c);
            }

            return builder.ToString();
        }

        private static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
