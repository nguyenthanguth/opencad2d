using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>A layer of the drawing as the canvas and the layer box show it.</summary>
    public sealed class CadLayerInfo
    {
        internal CadLayerInfo(DxfLayerTableRecord record)
        {
            Name = record.Name;
            Rgb = record.Color == null ? 0xFFFFFF : record.Color.ColorValue & 0xFFFFFF;
            IsOn = !record.IsOff;
            IsFrozen = record.IsFrozen;
            IsLocked = record.IsLocked;
            Linetype = record.LinetypeName ?? "Continuous";
            int weight = (int)record.LineWeight;
            LineWeight = weight >= 0 ? weight / 100.0 : 0.25;
        }

        /// <summary>Gets the name of the layer.</summary>
        public string Name { get; }

        /// <summary>Gets the colour of the layer as 0xRRGGBB.</summary>
        public int Rgb { get; }

        /// <summary>Gets whether the layer is on.</summary>
        public bool IsOn { get; }

        /// <summary>Gets whether the layer is frozen.</summary>
        public bool IsFrozen { get; }

        /// <summary>Gets whether the layer is locked.</summary>
        public bool IsLocked { get; }

        /// <summary>Gets the name of the layer's linetype.</summary>
        public string Linetype { get; }

        /// <summary>Gets the line weight of the layer in millimetres.</summary>
        public double LineWeight { get; }
    }

    /// <summary>One space of a drawing: model space, or a layout (a sheet of paper with its viewports).</summary>
    public sealed class CadSpace
    {
        private readonly CadDocument _document;
        private DisplayBox? _paper;

        internal CadSpace(
            CadDocument document,
            string name,
            bool isModel,
            DxfBlockTableRecord block,
            DxfLayout layout,
            bool? hadSavedSheetView = null,
            bool? hadConfiguredPageSetup = null,
            bool initializedDefaultPageSetup = false
        )
        {
            _document = document;
            Name = name;
            IsModel = isModel;
            Block = block;
            Layout = layout;
            HadSavedSheetView = hadSavedSheetView
                ?? (!isModel && CadCommands.TrySavedLayoutView(this, out _, out _, out _));
            HadConfiguredPageSetup = hadConfiguredPageSetup ?? (!isModel && CadZoom.HasConfiguredPaperSize(layout));
            InitializedDefaultPageSetup = initializedDefaultPageSetup;
        }

        /// <summary>
        /// Gets whether this layout already carried a valid paper-space viewport 1 when the space was opened or created, so
        /// a viewport 1 synthesized later in the session (for example by MVIEW or UCSICON) does not change the layout's
        /// initial view.
        /// </summary>
        internal bool HadSavedSheetView { get; }

        /// <summary>
        /// Gets whether this layout already carried a configured <see cref="DxfPlotSettings.PlotPaperSize"/> when the
        /// space was opened or created, distinguishing file-loaded page setups (whose first view without a saved
        /// viewport 1 fits paper limits with lower-left pinned to <c>LIMMIN</c>) from layouts unconfigured at load or
        /// configured in the session before their first visit (which fit the paper sheet with factor 1.058).
        /// </summary>
        internal bool HadConfiguredPageSetup { get; }

        /// <summary>
        /// Gets or sets whether an unconfigured layout's first-visit default page setup and paper limits have already
        /// been initialized in this session.
        /// </summary>
        internal bool InitializedDefaultPageSetup { get; set; }

        /// <summary>
        /// Gets or sets the part of the space a named view restored in it shows when the space is next shown, as VIEW Restore
        /// asks of a space other than the one on screen; null where none is waiting. The window zooms to it and sets it null.
        /// </summary>
        public DisplayBox? PendingView { get; set; }

        /// <summary>
        /// Gets or sets the view last recorded for this space as an undo step (<see cref="CadDocument.RecordSpaceView(CadSpace, CadView, DisplayBox, string, bool)"/>): the
        /// one an undo or a redo of a zoom or a pan of the space puts back; null before any was.
        /// </summary>
        internal CadView ShownView { get; set; }

        /// <summary>
        /// Gets the sheet of paper a layout is drawn on, in the units of paper space, as AutoCAD shows it behind the layout:
        /// the paper size of its plot settings about its plotted area, the printable area's lower left corner at the origin,
        /// so that a layout of A3 on its side with margins of 7.5 at the sides and 20 above and below lies from (-7.5, -20) to
        /// (412.5, 277); its limits where it has no paper size; and where it has neither, what it draws with a margin of 2 per
        /// cent of its larger side. Empty for model space, which has no paper.
        /// </summary>
        public DisplayBox PaperBounds
        {
            get
            {
                if (IsModel)
                {
                    return DisplayBox.Empty;
                }

                if (_paper == null)
                {
                    _paper = Paper();
                }

                return _paper.Value;
            }
        }

        /// <summary>
        /// Gets the printable area of a layout in paper-space units (what <c>MVIEW Fit</c> fills, matching AutoCAD 2021),
        /// falling back to <see cref="PaperBounds"/> when the layout has no configured paper size or positive printable area.
        /// Empty for model space.
        /// </summary>
        internal DisplayBox PrintableBounds
        {
            get
            {
                if (IsModel)
                {
                    return DisplayBox.Empty;
                }

                try
                {
                    DisplayBox printable = PrintableBox(Layout);

                    if (!printable.IsEmpty)
                    {
                        return printable;
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException
                        || exception is ArgumentException
                        || exception is FormatException
                        || exception is NotSupportedException
                    )
                {
                    // Fall back to PaperBounds when plot settings cannot be read.
                }

                return PaperBounds;
            }
        }

        /// <summary>
        /// Computes a layout's full sheet bounds in paper-space units from its plot settings (<c>PlotPaperSize</c>,
        /// <c>PlotPaperMargins</c>, <c>PlotOrigin</c>, <c>PlotRotation</c> and <c>PlotPaperUnits</c>); empty when the
        /// layout has no positive configured paper size. Inch values (converted from millimetres by dividing by 25.4)
        /// are rounded to 12 decimal places so exact sheets such as Letter with 0.25 in margins land on <c>-0.25</c>,
        /// <c>10.75</c> and <c>8.25</c> without IEEE-754 division noise.
        /// </summary>
        internal static DisplayBox SheetBox(DxfLayout layout) => PaperBox(layout, printableOnly: false);

        /// <summary>
        /// Computes a layout's printable area in paper-space units from its plot settings (the sheet inset by its
        /// non-printable margins on all four sides, so Letter 11×8.5 in landscape with 0.25 in margins yields
        /// (0, 0)–(10.5, 8.0) and A3 420×297 mm with 7.5 / 20 mm margins yields (0, 0)–(405, 257)); empty when the
        /// layout has no positive configured paper size or the margins leave no positive printable area.
        /// </summary>
        internal static DisplayBox PrintableBox(DxfLayout layout) => PaperBox(layout, printableOnly: true);

        private static DisplayBox PaperBox(DxfLayout layout, bool printableOnly)
        {
            if (layout == null)
            {
                return DisplayBox.Empty;
            }

            GeoPoint2 size = layout.PlotPaperSize;

            if (!Guard.IsFinite(size.X) || !Guard.IsFinite(size.Y) || !(size.X > 0.0) || !(size.Y > 0.0))
            {
                return DisplayBox.Empty;
            }

            // The plot settings are in millimetres; a layout of inches is drawn in inches.
            bool inches = layout.PlotPaperUnits == DxfPlotPaperUnit.Inches;
            double divisor = inches ? 25.4 : 1.0;
            DxfExtents2d margins = layout.PlotPaperMargins;
            GeoPoint2 origin = layout.PlotOrigin;

            if (
                !Guard.IsFinite(margins.MinPoint.X)
                || !Guard.IsFinite(margins.MinPoint.Y)
                || !Guard.IsFinite(origin.X)
                || !Guard.IsFinite(origin.Y)
            )
            {
                return DisplayBox.Empty;
            }

            bool turned =
                layout.PlotRotation == DxfPlotRotation.Degrees090 || layout.PlotRotation == DxfPlotRotation.Degrees270;
            double width = (turned ? size.Y : size.X) / divisor;
            double height = (turned ? size.X : size.Y) / divisor;
            double minX;
            double minY;
            double maxX;
            double maxY;

            if (printableOnly)
            {
                if (!Guard.IsFinite(margins.MaxPoint.X) || !Guard.IsFinite(margins.MaxPoint.Y))
                {
                    return DisplayBox.Empty;
                }

                double leftMargin = (turned ? margins.MinPoint.Y : margins.MinPoint.X) / divisor;
                double bottomMargin = (turned ? margins.MinPoint.X : margins.MinPoint.Y) / divisor;
                double rightMargin = (turned ? margins.MaxPoint.Y : margins.MaxPoint.X) / divisor;
                double topMargin = (turned ? margins.MaxPoint.X : margins.MaxPoint.Y) / divisor;
                double originX = origin.X / divisor;
                double originY = origin.Y / divisor;
                minX = -originX;
                minY = -originY;
                maxX = width - leftMargin - rightMargin - originX;
                maxY = height - bottomMargin - topMargin - originY;

                if (!(maxX > minX) || !(maxY > minY))
                {
                    return DisplayBox.Empty;
                }
            }
            else
            {
                // The margins the turn brings to the left and to the bottom, as AutoCAD 2021 stands the sheet.
                (double atLeft, double atBottom) =
                    layout.PlotRotation == DxfPlotRotation.Degrees090 ? (margins.MaxPoint.Y, margins.MinPoint.X)
                    : layout.PlotRotation == DxfPlotRotation.Degrees180 ? (margins.MaxPoint.X, margins.MaxPoint.Y)
                    : layout.PlotRotation == DxfPlotRotation.Degrees270 ? (margins.MinPoint.Y, margins.MaxPoint.X)
                    : (margins.MinPoint.X, margins.MinPoint.Y);
                double left = (atLeft + origin.X) / divisor;
                double bottom = (atBottom + origin.Y) / divisor;
                minX = -left;
                minY = -bottom;
                maxX = width - left;
                maxY = height - bottom;
            }

            if (inches)
            {
                minX = Math.Round(minX, 12);
                minY = Math.Round(minY, 12);
                maxX = Math.Round(maxX, 12);
                maxY = Math.Round(maxY, 12);
            }

            var box = new DisplayBox(minX, minY, maxX, maxY);
            return box.IsFinite ? box : DisplayBox.Empty;
        }

        private DisplayBox Paper()
        {
            try
            {
                DisplayBox sheet = SheetBox(Layout);

                if (!sheet.IsEmpty)
                {
                    return sheet;
                }

                DxfExtents2d limits = Layout.Limits;

                if (limits.MaxPoint.X > limits.MinPoint.X && limits.MaxPoint.Y > limits.MinPoint.Y)
                {
                    return new DisplayBox(limits.MinPoint.X, limits.MinPoint.Y, limits.MaxPoint.X, limits.MaxPoint.Y);
                }
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    || exception is ArgumentException
                    || exception is FormatException
                    || exception is NotSupportedException
                )
            {
                // A layout whose plot settings cannot be read is given the paper of what it draws.
            }

            DisplayBox drawn = _document.GetDisplay(this).ExtentsBounds;
            return drawn.Inflate(Math.Max(drawn.Width, drawn.Height) * 0.02);
        }

        /// <summary>Gets the document whose space this is.</summary>
        internal CadDocument OwnerDocument => _document;

        /// <summary>Gets the name shown on the tab: Model, or the layout's name.</summary>
        public string Name { get; }

        /// <summary>Gets whether this is model space.</summary>
        public bool IsModel { get; }

        /// <summary>Gets the block whose entities this space holds.</summary>
        public DxfBlockTableRecord Block { get; private set; }

        /// <summary>Gets the layout of a paper space, null for model space.</summary>
        public DxfLayout Layout { get; private set; }

        /// <summary>
        /// Gets whether the Block Editor shows this space now (BEDIT): the block opened, which is drawn as model space is but
        /// on the Block Editor's own background, or model space itself where &lt;Current Drawing&gt; was opened.
        /// </summary>
        public bool IsBlockEditor { get; internal set; }

        /// <summary>Points the space at its block and layout in a drawing read again, as undo reads it.</summary>
        internal void Rebind(DxfBlockTableRecord block, DxfLayout layout)
        {
            Block = block;
            Layout = layout;
            _paper = null;

            if (!IsModel && !HadConfiguredPageSetup)
            {
                InitializedDefaultPageSetup =
                    CadZoom.HasConfiguredPaperSize(layout) && CadCommands.TrySavedLayoutView(this, out _, out _, out _);
            }
        }

        /// <summary>Drops the sheet worked out, so that the next <see cref="PaperBounds"/> reads the plot settings a page setup wrote.</summary>
        internal void ForgetPaper() => _paper = null;

        /// <summary>Gets or sets the handle of the viewport of this layout whose model space is worked in (MSPACE); null on the paper.</summary>
        internal string Through { get; set; }

        /// <summary>Gets or sets the handle of the viewport last worked through, which MSPACE and the MODEL button enter again.</summary>
        internal string LastThrough { get; set; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// A drawing open in the presenter: a <see cref="DxfDatabase"/> with its spaces, the display list of each, the index
    /// that picks in it and the selection. Opening and showing run with no window, so a test can drive them.
    /// </summary>
    public sealed partial class CadDocument
    {
        /// <summary>USERS1 to USERS5: words programs keep while the drawing is open, saved in no file; null where none were set.</summary>
        internal string[] UserTexts { get; } = new string[5];

        /// <summary>The reals a program set that the drawing holds less of.</summary>
        internal CadKeptReals KeptReals { get; } = new CadKeptReals();

        private readonly Dictionary<CadSpace, DisplayList2> _displays = new Dictionary<CadSpace, DisplayList2>();
        private readonly Dictionary<CadSpace, PickIndex> _indexes = new Dictionary<CadSpace, PickIndex>();

        // Associates each live DisplayList2 with its PickIndex via an ephemeron so GetDisplay can update the index in place
        // while patching stale.List (immediately releasing stale.List) and any invalidated/unreferenced display list and its
        // index are collected together without pinning old lists in memory. Between an edit and the next draw of a space,
        // _stale holds stale.List so the old PickIndex also lives until the next draw or full invalidation (accepted).
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<DisplayList2, PickIndex> _indexByList =
            new System.Runtime.CompilerServices.ConditionalWeakTable<DisplayList2, PickIndex>();

        // The display lists edits have changed, kept with what they changed until the space is next drawn; looked up only, never enumerated.
        private readonly Dictionary<CadSpace, StaleDisplay> _stale = new Dictionary<CadSpace, StaleDisplay>();
        private readonly List<CadSpace> _spaces = new List<CadSpace>();

        private DisplayBuilder _builder;

        // The records of the entities by handle: an entity is made of its record where one is asked for, as a drawing read ahead
        // for an undo holds no object for each of its million entities. Guarded by _handleLock together with space mutations
        // during edits and rebinds so a Remote or MCP lookup cannot race with a UI edit or a half-built index.
        private readonly object _handleLock = new object();
        private Dictionary<string, DxfItem> _byHandle;
        private Dictionary<string, DxfBlockTableRecord> _blockByHandle;
        private bool _hasHatch;

        /// <summary>
        /// Draws an entity that is in no space as it would be drawn once added, by the builder that draws the spaces, for a
        /// measure (<see cref="CadMeasure"/>): the items, kept nowhere. The layout an MTEXT is given is not kept, so that a
        /// program that measures a thousand words keeps no thousand layouts.
        /// </summary>
        internal IReadOnlyList<DisplayItem2> BuildLoose(DxfEntity entity) => BuildLoose(entity, onOffLayer: false);

        /// <summary>
        /// Draws an entity as <see cref="BuildLoose(DxfEntity)"/> does; <paramref name="onOffLayer"/> draws it where its
        /// layer is off too, and <paramref name="inserted"/> as an INSERT of its block shows it.
        /// </summary>
        internal IReadOnlyList<DisplayItem2> BuildLoose(DxfEntity entity, bool onOffLayer, bool inserted = false)
        {
            try
            {
                return onOffLayer
                    ? _builder.BuildLooseOnOffLayer(entity, inserted)
                    : _builder.BuildLoose(new[] { entity });
            }
            finally
            {
                if (entity is DxfMText text)
                {
                    lock (_keptGate)
                    {
                        _keptLayouts.Remove(text);
                    }
                }
            }
        }

        /// <summary>
        /// Makes a drawing of no entities to draw one thing in beside this one, whose fonts and folder it takes: the scratch a
        /// measure draws a dimension in (<see cref="CadMeasure"/>), whose picture needs it in a drawing of its own.
        /// </summary>
        /// <param name="database">The scratch's records, which the caller has filled.</param>
        internal CadDocument MakeScratch(DxfDatabase database) =>
            new CadDocument(database, FileName, _hasPath) { Fonts = Fonts };

        /// <summary>The width the display gives the words of a text, as MIRROR measures one it keeps readable.</summary>
        internal double TextWidth(DxfDBText text) => _builder.WidthOf(text);

        /// <summary>The face the display draws a text style's letters in.</summary>
        internal CadFontFace FaceOfStyle(string style) => _builder.FaceOf(style);

        /// <summary>Whether the display lays a text out vertically in an SHX font.</summary>
        internal bool IsVerticalShxText(DxfDBText text) => _builder.IsVerticalShx(text);

        /// <summary>The unrotated local ink box of a vertical SHX text including its oblique angle; false where unavailable.</summary>
        internal bool VerticalShxLocalBox(
            DxfDBText text,
            out double left,
            out double right,
            out double bottom,
            out double top
        ) => _builder.VerticalShxLocalBox(text, out left, out right, out bottom, out top);

        /// <summary>Where a text's words start and their ink runs along its baseline from its point, as the display's fonts read them (<see cref="DisplayBuilder.InkOf"/>); false where they are not read.</summary>
        internal bool TextInk(DxfDBText text, out double start, out double left, out double right)
        {
            // An SHX font is measured in the document's fonts, as textbox is; a TrueType one by its own file.
            using (_builder.IsInShx(text) ? new Lisp.LispActiveX.MeasuringScope(this) : null)
            {
                return _builder.InkOf(text, out start, out left, out right);
            }
        }

        /// <summary>Whether a text's style names a TrueType font's file and no SHX font draws it; the file is not looked for.</summary>
        internal bool IsTrueTypeText(DxfDBText text)
        {
            if (_builder.IsInShx(text) || !Database.TextStyleTable.Has(text.TextStyleName))
            {
                return false;
            }

            string file = Database.TextStyleTable[text.TextStyleName].FileName.Trim();
            return file.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)
                || Fonts.IsFamilyName(file);
        }

        /// <summary>How far below and above its baseline the ink of a text runs, as MIRROR measures it; false where the font's letters are not read.</summary>
        internal bool TextInkHeight(DxfDBText text, out double bottom, out double top)
        {
            using (_builder.IsInShx(text) ? new Lisp.LispActiveX.MeasuringScope(this) : null)
            {
                return _builder.InkHeightOf(text, out bottom, out top);
            }
        }

        // The document that shows each drawing, which the grips and the pieces of an MTEXT ask its layout of: looked up only,
        // and weak, so that a drawing let go lets its document go.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DxfDatabase, CadDocument> ShownBy =
            new System.Runtime.CompilerServices.ConditionalWeakTable<DxfDatabase, CadDocument>();
        private static readonly object ShownByGate = new object();

        private readonly object _keptGate = new object();
        private Dictionary<DxfMText, DisplayBuilder.KeptLayout> _keptLayouts =
            new Dictionary<DxfMText, DisplayBuilder.KeptLayout>();
        private Dictionary<DxfMText, DisplayBuilder.KeptLayout> _keptLayoutsBefore;

        // The extents of the letters of the texts on layers that are off, by handle: no display list holds them, and each is
        // drawn to be measured. Let go where the display lists are: a kept box is no older than the picture.
        private readonly Dictionary<string, GeoAabb3> _offTextExtents = new Dictionary<string, GeoAabb3>(
            StringComparer.OrdinalIgnoreCase
        );

        /// <summary>The extents kept of a text on a layer that is off; false where none are.</summary>
        internal bool TryGetOffTextExtents(string handle, out GeoAabb3 extents)
        {
            lock (_keptGate)
            {
                return _offTextExtents.TryGetValue(handle, out extents);
            }
        }

        /// <summary>Keeps the extents of a text on a layer that is off until it, or what draws it, changes.</summary>
        internal void KeepOffTextExtents(string handle, GeoAabb3 extents)
        {
            lock (_keptGate)
            {
                _offTextExtents[handle] = extents;
            }
        }

        // Lets go of the extents kept of the objects of these handles, and of the attributes of those that are INSERTs.
        private void ForgetOffTextExtents(IEnumerable<string> handles)
        {
            lock (_keptGate)
            {
                if (_offTextExtents.Count == 0)
                {
                    return;
                }

                foreach (string handle in handles)
                {
                    _offTextExtents.Remove(handle);

                    if (FindEntity(handle) is DxfBlockReference insert)
                    {
                        foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                        {
                            _offTextExtents.Remove(attribute.Handle ?? string.Empty);
                        }
                    }
                }
            }
        }

        private void ForgetOffTextExtents()
        {
            lock (_keptGate)
            {
                _offTextExtents.Clear();
            }
        }

        /// <summary>The document last made of a drawing; null for a drawing no document shows.</summary>
        internal static CadDocument Showing(DxfDatabase database) =>
            ShownBy.TryGetValue(database, out CadDocument document) ? document : null;

        /// <summary>The layout of an MTEXT's words as the display draws them, in the document's fonts.</summary>
        internal CadMTextLayout LayoutOf(DxfMText text) => _builder.LayoutOf(text);

        /// <summary>The layout EXPLODE makes its TEXTs of where the drawn one spreads a line, never kept.</summary>
        internal CadMTextLayout ExplodingLayoutOf(DxfMText text) => _builder.LayoutOf(text, null, false, true);

        /// <summary>
        /// The layout an MTEXT was last laid out with, kept from one drawing of it to the next, REGEN too, and taken again only
        /// where its inputs and faces are the same (<see cref="DisplayBuilder.KeptLayout"/>). Those of the MTEXTs laid out since
        /// the REGEN before last are kept, so that an MTEXT erased lets its layout go at the second REGEN after it.
        /// </summary>
        internal DisplayBuilder.KeptLayout KeptLayoutOf(DxfMText text)
        {
            lock (_keptGate)
            {
                if (!_keptLayouts.TryGetValue(text, out DisplayBuilder.KeptLayout kept))
                {
                    if (_keptLayoutsBefore == null || !_keptLayoutsBefore.TryGetValue(text, out kept))
                    {
                        kept = new DisplayBuilder.KeptLayout();
                    }

                    _keptLayouts.Add(text, kept);
                }

                return kept;
            }
        }

        /// <summary>How many MTEXT layout entries are currently held in the kept-layout cache.</summary>
        internal int KeptLayoutCount
        {
            get
            {
                lock (_keptGate)
                {
                    return _keptLayouts.Count;
                }
            }
        }

        /// <summary>Counts held in the builder's stale scaled-model viewport cache (for diagnostics and tests).</summary>
        internal (int Entries, int MaxHandles) StaleScaledModelStats() => _builder.StaleScaledModelStats();

        /// <summary>Lets go of the layouts of the MTEXTs not laid out since the REGEN before, as a REGEN does.</summary>
        private void AgeKeptLayouts()
        {
            ForgetOffTextExtents();

            lock (_keptGate)
            {
                _keptLayoutsBefore = _keptLayouts;
                _keptLayouts = new Dictionary<DxfMText, DisplayBuilder.KeptLayout>();
            }
        }

        /// <summary>
        /// Lets go of every kept layout, as the document is pointed at another drawing (an undo or a redo). They are keyed by the
        /// MTEXT objects of the drawing left and would keep all of it alive: 657 MB for each (move, undo) cycle on a drawing of
        /// 309,000 entities. The MTEXTs of the drawing read are other objects, which none of them is for.
        /// </summary>
        private void ForgetKeptLayouts()
        {
            ForgetOffTextExtents();

            lock (_keptGate)
            {
                _keptLayouts = new Dictionary<DxfMText, DisplayBuilder.KeptLayout>();
                _keptLayoutsBefore = null;
            }
        }

        /// <summary>The layout of the words of an MTEXT being edited, with where each place of the editor stands.</summary>
        internal CadMTextLayout EditorLayoutOf(DxfMText text, CadMTextContent content) =>
            _builder.EditorLayoutOf(text, content);

        /// <summary>The look letters being composed are shown in: <see cref="DisplayBuilder.LookOfComposed"/>.</summary>
        internal CadMTextLook LookOfComposed(DxfMText text, string letters, CadMTextLook look) =>
            _builder.LookOfComposed(text, letters, look);

        /// <summary>The parts of an MTEXT being edited as the canvas draws them, in the MTEXT's own frame.</summary>
        internal List<DisplayItem2> EditorParts(DxfMText text, CadMTextLayout layout, int rgb, int layerRgb) =>
            _builder.EditorParts(text, layout, rgb, layerRgb);

        private void ShowDatabase(DxfDatabase database)
        {
            lock (ShownByGate)
            {
                ShownBy.Remove(database);
                ShownBy.Add(database, this);
            }
        }

        private CadDocument(DxfDatabase database, string fileName, bool hasPath = false)
        {
            Database = database;
            FileName = fileName;
            _hasPath = hasPath;
            _fromR12 = CadR12.IsConverted(database);
            Selection = new CadSelection();

            // Before anything reads or watches the drawing, so that it is opened with them, and unchanged.
            // A drawing of R12 opened as it is stored has no subclass markers, and its empty blocks are pictures as well.
            CadCommands.DrawMissingPictures(
                database,
                !_fromR12 && database.File.HasMarkers && !CadDrawingFile.IsDwgName(fileName)
            );
            _builder = new DisplayBuilder(database, this) { Splices = true };
            ShowDatabase(database);
            var model = new CadSpace(this, "Model", true, database.ModelSpace, null); // not translated: a layout's name
            _spaces.Add(model);

            foreach (DxfLayout layout in LayoutsOf(database))
            {
                var space = new CadSpace(this, layout.LayoutName, false, layout.BlockTableRecord, layout);
                _spaces.Add(space);
                RememberSheetView(space);
            }

            ModelSpace = model;
            AssignCurrentSpace(database.TileMode ? model : DefaultPaperSpace() ?? model, false);

            // The clocks of TIME run from the moment the drawing is opened, so that a save writes the time edited in all.
            _times = new CadDocumentTimes(this);

            // A drawing saved in the middle of an in-place edit opens with the edit still open.
            _refEdit = ResumeRefEdit();

            // The fields of a drawing opened are evaluated again as FIELDEVAL says.
            UpdateFields(CadFieldContexts.Open, CadCommands.VariableLookup(this));

            // Set last, so that nothing done while opening looks for them.
            _referenceStylesDue = true;
        }

        private bool _referenceStylesDue;

        /// <summary>
        /// Makes the records of the styles of the references (<see cref="CadXrefLayers.BringStyles"/>) where they are still
        /// to be made: called before a command, a line of AutoLISP, a request of Remote and an edit, the first that could look
        /// for one, so that opening a drawing reads no reference for it. With 20 small references opening alone took 7 ms
        /// without them and 75 ms with.
        /// </summary>
        internal void EnsureReferenceStyles()
        {
            // Not on the scratch drawing a preview is drawn from, whose edits come with every move of the cursor.
            if (_referenceStylesDue && !IsPreviewScratch)
            {
                _referenceStylesDue = false;
                Xrefs.ReadForStyles(() => CadXrefLayers.BringStyles(this));
            }
        }

        /// <summary>The layouts of a drawing other than model space, in the order of their tabs, a tie by name.</summary>
        private static List<DxfLayout> LayoutsOf(DxfDatabase database)
        {
            var layouts = new List<DxfLayout>();

            foreach (DxfLayout layout in database.Layouts)
            {
                if (
                    !string.Equals(layout.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)
                    && layout.BlockTableRecord != null
                )
                {
                    layouts.Add(layout);
                }
            }

            layouts.Sort(
                (a, b) =>
                {
                    int byTab = a.TabOrder.CompareTo(b.TabOrder);
                    return byTab != 0 ? byTab : string.CompareOrdinal(a.LayoutName, b.LayoutName);
                }
            );
            return layouts;
        }

        /// <summary>
        /// Opens a DWG or DXF file: a DWG of AutoCAD 2000 to 2018 read by <see cref="GeometryHelper.Dwg.DwgReader"/>, as
        /// <see cref="CadDrawingFile.Open(string)"/> reads it, so that <see cref="Save()"/> writes it back as a DWG of AutoCAD 2018.
        /// A DXF whose header leaves out MEASUREMENT, the dimension variables, DIMSTYLE or CELTYPE reads them as AutoCAD does
        /// (MEASUREMENT 0, the dimension style Standard with DIMASZ 0.18, CELTYPE <c>Continuous</c>); those that differ from
        /// the library's own are written into its header, and one older than R2000 is read so for the dimension variables and
        /// DIMSTYLE alone. A DXF of R12, or of no version, written without the HEADER or BLOCKS section, the tables LTYPE,
        /// LAYER, STYLE, APPID or DIMSTYLE, or the dimension style Standard is given them. A drawing made by
        /// <see cref="From(DxfDatabase, string)"/> keeps the library's own.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <returns>The document.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="NotSupportedException">Thrown when the file is a DWG of a version that is not read; the message names it.</exception>
        public static CadDocument Open(string path) => Open(path, null);

        /// <summary>
        /// Opens a DWG or DXF file as <see cref="Open(string)"/> does, telling how far the reading has got as
        /// <see cref="CadDrawingFile.Open(string, IProgress{double})"/> tells it: a share from 0 to 1, never going back, 1 once
        /// read. A <see cref="CadProgressMeter"/> is such a progress.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="progress">What is told how far it has got, on the thread that opens; null for nothing.</param>
        /// <returns>The document.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="NotSupportedException">Thrown when the file is a DWG of a version that is not read; the message names it.</exception>
        public static CadDocument Open(string path, IProgress<double> progress) =>
            Open(path, progress, System.Threading.CancellationToken.None);

        /// <summary>
        /// Opens a DWG or DXF file as <see cref="Open(string, IProgress{double})"/> does, giving it up when a token says so:
        /// the window opens a drawing on a worker thread that Esc and Stop stop. A DXF is looked at every 4 096 records as its
        /// text is walked, its handles scanned and its entities of model space listed (the listing the first display would
        /// otherwise make, 0.3 s at 1 000 000 entities), so that a file of that size, 77 MB, is given up within a few
        /// milliseconds of the stop and not at the end of its reading, which took 0.5 s; a DWG is looked at before each page
        /// of it is unpacked, before each object is read and before each entity and object is written as DXF, and then
        /// every 4 096 records as that DXF is walked, so that one of 300 000 entities, whose reading takes 1.6 s, is given
        /// up within a few milliseconds as well.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="progress">What is told how far the reading has got, on the thread that opens; null for nothing.</param>
        /// <param name="cancellationToken">What stops the opening.</param>
        /// <returns>The document.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="NotSupportedException">Thrown when the file is a DWG of a version that is not read; the message names it.</exception>
        /// <exception cref="OperationCanceledException">Thrown when stopped before the file is read.</exception>
        public static CadDocument Open(
            string path,
            IProgress<double> progress,
            System.Threading.CancellationToken cancellationToken
        )
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            return OpenCore(
                path,
                progress,
                cancellationToken,
                CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(path)),
                hasPath: true
            );
        }

        /// <summary>
        /// Opens a temporary DXF/DWG snapshot while preserving the original drawing's path (so relative external references,
        /// images and fields resolve from the original drawing's folder rather than the temporary folder).
        /// </summary>
        internal static CadDocument OpenSnapshot(string filePath, string originalPath, string name)
        {
            bool hasPath = !string.IsNullOrEmpty(originalPath);
            string displayPath = hasPath
                ? CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(originalPath))
                : name;
            return OpenCore(filePath, null, System.Threading.CancellationToken.None, displayPath, hasPath);
        }

        /// <summary>
        /// Opens a drawing in the version its file is of, a DXF of R12 left of R12: what writes a copy of the drawing in that
        /// version, as eTransmit does, opens it so.
        /// </summary>
        internal static CadDocument OpenAsStored(string path) =>
            OpenCore(
                path,
                null,
                System.Threading.CancellationToken.None,
                CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(path)),
                hasPath: true,
                asStored: true
            );

        private static CadDocument OpenCore(
            string path,
            IProgress<double> progress,
            System.Threading.CancellationToken cancellationToken,
            string fileName,
            bool hasPath,
            bool asStored = false
        )
        {
            bool isDwg;
            DxfDatabase database = asStored
                ? CadDrawingFile.OpenAsStored(path, progress, cancellationToken, out isDwg)
                : CadDrawingFile.Open(path, progress, cancellationToken, out isDwg);
            IReadOnlyList<string> lost = CadReadLoss.Sentences(database);

            // A DXF's header values left out read as AutoCAD's own drawing has them; a DWG's header is whole.
            if (!isDwg)
            {
                database = AsAutoCadReads(database, cancellationToken, asStored);
            }

            // Before anything looks a record up by its handle, and before any undo state.
            lost = lost.Concat(RenumberHandlesGivenTwice(database)).ToArray();

            // A drawing of R2007 or later with no list of scales, of either kind of file, is given the default list.
            CadAnnotationScale.EnsureList(database);

            // AutoCAD 2021 keeps RASTERVARIABLES group 72 in step with $INSUNITS when opening a drawing.
            CadCommands.SyncRasterVariablesUnit(database);

            // The two passes over the records that come next, the scan of the handles WithHandles asks for and the entities of
            // model space the document lists, made here where they can be stopped.
            if (!database.File.IsDetached)
            {
                database.File.KnowHandles(cancellationToken);
                database.File.ReadDrawingAhead(cancellationToken);
            }

            return StoppedAtOnce(Make, cancellationToken);

            CadDocument Make()
            {
                // What the conversion of a drawing of R12 said is told with what could not be read.
                lost = lost.Concat(CadR12.Sentences(database)).ToArray();
                var document = new CadDocument(WithHandles(database, cancellationToken), fileName, hasPath);
                document.ReadLosses = lost.Concat(CadSolids.Opened(document.Database, cancellationToken)).ToArray();

                // AutoCAD 2021 measures a fitted or aligned TEXT of a DXF anew on opening it, and saves what it measured.
                if (!isDwg && !asStored)
                {
                    DisplayBuilder.FitTextsAsRead(document, cancellationToken);
                }

                // A template opened to be edited keeps its description: QSAVE writes it again, and Save As shows it.
                if (isDwg && CadDrawingFile.IsTemplateName(fileName))
                {
                    document.TemplateDescription = CadTemplate.DescriptionOf(path);
                }

                return document;
            }
        }

        // AutoCAD 2021 refuses a drawing that gives one handle to two objects, and the two would be drawn as one here: the
        // later ones are given handles of their own, and the library's sentence that says so is returned.
        internal static string[] RenumberHandlesGivenTwice(DxfDatabase database)
        {
            int said = database.Warnings.Count;
            return database.RenumberHandlesGivenTwice()
                ? database.Warnings.Skip(said).ToArray()
                : Array.Empty<string>();
        }

        /// <summary>
        /// Gets what of the file the drawing was opened from could not be read, a sentence each for the command line; saving
        /// the drawing over the file loses it. Empty where it was read whole.
        /// </summary>
        internal IReadOnlyList<string> ReadLosses { get; set; } = Array.Empty<string>();

        /// <summary>The full path of the damaged file a recovered drawing was read from; null for every other drawing.</summary>
        internal string RecoveredFrom { get; set; }

        /// <summary>Opens a DXF from a stream, reading the header values it leaves out as <see cref="Open(string)"/> does.</summary>
        /// <param name="stream">The stream of the bytes of the file.</param>
        /// <param name="name">A name to show for it; null for none.</param>
        /// <returns>The document.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the stream is null.</exception>
        public static CadDocument Open(Stream stream, string name = null)
        {
            if (stream == null)
            {
                throw new ArgumentNullException(nameof(stream));
            }

            DxfDatabase database = AsAutoCadReads(DxfDatabase.Open(stream));
            string[] renumbered = RenumberHandlesGivenTwice(database);
            CadAnnotationScale.EnsureList(database);
            CadCommands.SyncRasterVariablesUnit(database);
            var document = new CadDocument(WithHandles(database), name);
            document.ReadLosses = renumbered
                .Concat(CadR12.Sentences(database))
                .Concat(CadSolids.Opened(document.Database, default))
                .ToArray();
            return document;
        }

        /// <summary>
        /// Shows a database already in memory. One that writes no handles, as a drawing of R12 written by hand, is shown as a
        /// copy read anew with a handle for each entity, as AutoCAD gives them on opening it; <see cref="Database"/> is then
        /// that copy. The dimensions of the database shown that carry no picture are drawn into it, as they are into a file
        /// opened: each gets its <c>*D</c> block, and no undo step is made.
        /// The document reads the layers and styles once: after changing <see cref="Database"/> itself, not by a command or
        /// an edit of the document, call <see cref="Regen"/> before <see cref="GetDisplay"/>. Without it an object on a layer
        /// added since is drawn in white, with no error. A dimension added since has no picture until
        /// <see cref="CadDimensionPicture.Redraw"/> draws it, and a layout added since is not among <see cref="Spaces"/>.
        /// </summary>
        /// <param name="database">The database; it is drawn into where a dimension has no picture.</param>
        /// <param name="name">A name to show for it; null for none.</param>
        /// <returns>The document.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the database is null.</exception>
        public static CadDocument From(DxfDatabase database, string name = null) => FromSnapshot(database, name, null);

        /// <summary>
        /// Shows a database already in memory while preserving the original drawing's path when known (so relative external
        /// references and images resolve from that drawing's folder).
        /// </summary>
        internal static CadDocument FromSnapshot(DxfDatabase database, string name, string path)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            bool hasPath = !string.IsNullOrEmpty(path);
            return new CadDocument(Settled(database), hasPath ? Path.GetFullPath(path) : name, hasPath);
        }

        /// <summary>
        /// Shows a database already in memory, as <see cref="From(DxfDatabase, string)"/> does, and when <paramref name="hasFile"/>
        /// is true records <paramref name="path"/> as the drawing's file path so relative external references, raster images, fonts
        /// and plot style tables beside the file resolve from its folder.
        /// </summary>
        /// <param name="database">The database.</param>
        /// <param name="path">The path of the file, or a display name when <paramref name="hasFile"/> is false.</param>
        /// <param name="hasFile">Whether <paramref name="path"/> is a file path on disk.</param>
        /// <returns>The document.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the database is null.</exception>
        public static CadDocument From(DxfDatabase database, string path, bool hasFile)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            bool withPath = hasFile && !string.IsNullOrEmpty(path);
            return new CadDocument(Settled(database), withPath ? Path.GetFullPath(path) : path, withPath);
        }

        /// <summary>
        /// A database made in memory, with its handles and the extents of its header brought up to date. An INSERT appended
        /// to it is placed for the extents at their next reading: left to the first edit, which saves the drawing to have
        /// something to undo to, 10 INSERTs of a block of 1 000 lines over 300 000 lines made that edit take 0.34 s in
        /// place of 0.18 s. A drawing read from a file has none waiting.
        /// </summary>
        private static DxfDatabase Settled(DxfDatabase database)
        {
            DxfDatabase handled = WithHandles(database);
            handled.GetHeader("$EXTMIN");
            return handled;
        }

        /// <summary>Gets the drawing.</summary>
        public DxfDatabase Database { get; private set; }

        /// <summary>Gets the full path of the file it was opened from, or the name it was given; null for neither.</summary>
        public string FileName { get; private set; }

        /// <summary>
        /// Gives a drawing with no file of its own another name, as the window numbers two of one name: "room.dxf (recovered)"
        /// and then "room.dxf (recovered 2)". A drawing with a file is named by it.
        /// </summary>
        /// <param name="name">The new name.</param>
        internal void Rename(string name)
        {
            if (_hasPath)
            {
                throw new InvalidOperationException("A drawing with a file is named by its file."); // not translated: for programmers (D9)
            }

            FileName = name;
        }

        /// <summary>Gets the name of the file without its folder, or "Drawing" where it has none.</summary>
        public string Title => TitleOf(FileName);

        internal static string TitleOf(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return "Drawing"; // not translated: a default name
            }

            string trimmed = path.TrimEnd('\\', '/');

            if (trimmed.Length == 0)
            {
                return "Drawing"; // not translated: a default name
            }

            int slash = trimmed.LastIndexOfAny(new[] { '\\', '/' });
            return slash >= 0 ? trimmed.Substring(slash + 1) : trimmed;
        }

        /// <summary>Gets the spaces in the order of their tabs: model space first, then the layouts.</summary>
        public IReadOnlyList<CadSpace> Spaces => _spaces;

        /// <summary>Gets model space.</summary>
        public CadSpace ModelSpace { get; }

        private CadSpace _currentSpace;
        private CadSpace _lastPaperSpace;
        private bool _replayingSettings;

        private readonly struct RememberedLayoutFlags
        {
            internal RememberedLayoutFlags(bool hadSavedSheetView, bool hadConfiguredPageSetup)
            {
                HadSavedSheetView = hadSavedSheetView;
                HadConfiguredPageSetup = hadConfiguredPageSetup;
            }

            internal bool HadSavedSheetView { get; }

            internal bool HadConfiguredPageSetup { get; }
        }

        private readonly Dictionary<string, RememberedLayoutFlags> _savedSheetViews = new Dictionary<
            string,
            RememberedLayoutFlags
        >(StringComparer.OrdinalIgnoreCase);

        /// <summary>Remembers whether a layout carried a saved viewport 1 or configured page setup at open/create, keyed by its layout handle, so delete+undo carries both flags.</summary>
        private void RememberSheetView(CadSpace space)
        {
            if (space != null && !space.IsModel && !string.IsNullOrEmpty(space.Layout?.Handle))
            {
                _savedSheetViews[space.Layout.Handle] = new RememberedLayoutFlags(
                    space.HadSavedSheetView,
                    space.HadConfiguredPageSetup
                );
            }
        }

        /// <summary>Gets the remembered layout open/create flags for <paramref name="layout"/>, or null when never seen.</summary>
        private RememberedLayoutFlags? RememberedSheetView(DxfLayout layout) =>
            !string.IsNullOrEmpty(layout?.Handle)
            && _savedSheetViews.TryGetValue(layout.Handle, out RememberedLayoutFlags flags)
                ? flags
                : (RememberedLayoutFlags?)null;

        /// <summary>
        /// Gets or sets the space the canvas shows; see <see cref="WorkingSpace"/> for the one edits go into. Setting another
        /// space lets go of the selection, as every way of showing a space does: what was selected in one is not the object an
        /// ERASE in the next would mean.
        /// </summary>
        public CadSpace CurrentSpace
        {
            get => _currentSpace;
            set
            {
                bool another = value != _currentSpace;
                AssignCurrentSpace(value, false);

                if (another)
                {
                    Selection.Clear();
                }
            }
        }

        /// <summary>
        /// Puts the header of the drawing in step with a space shown: <c>$TILEMODE</c> says Model or a layout, and
        /// <c>$PSLTSCALE</c> the layout's own setting. A drawing read back by an undo or a redo carries the header of the state
        /// it was kept as, which may be of another space than the one shown.
        /// </summary>
        private void SyncHeaderWithSpace(CadSpace value)
        {
            if (value == null || value.IsBlockEditor || Database == null)
            {
                return;
            }

            if (Database.TileMode != value.IsModel)
            {
                Database.TileMode = value.IsModel;
            }

            DxfLayout layout = CadPlotSettings.LayoutOf(this, value);

            if (layout != null)
            {
                bool psltscale = CadLayouts.PaperSpaceLinetypeScaleOf(layout);

                if (Database.Psltscale != psltscale)
                {
                    Database.Psltscale = psltscale;
                }
            }
        }

        /// <summary>
        /// Sets <see cref="CurrentSpace"/> and clears <see cref="ViewHistory"/> per AutoCAD 2021's measured space-switch rule:
        /// real switches between Model and a layout or between different layouts clear paper-space and viewport lists, and
        /// forward switches into Model clear Model's list while U/REDO landing in Model keeps Model's list; replaying prior
        /// settings during a read-back (<see cref="_replayingSettings"/>), replacing the space object of the same layout
        /// (<c>-LAYOUT Rename</c>), and entering/leaving the Block Editor do not clear lists.
        /// </summary>
        internal void AssignCurrentSpace(CadSpace value, bool fromUndoRedo, bool clearViewHistory = true)
        {
            CadSpace previous = _currentSpace;
            _currentSpace = value;

            if (value != null && !value.IsModel && !value.IsBlockEditor)
            {
                _lastPaperSpace = value;
            }

            SyncHeaderWithSpace(value);

            if (
                _replayingSettings
                || !clearViewHistory
                || previous == null
                || value == null
                || ReferenceEquals(previous, value)
                || previous.IsBlockEditor
                || value.IsBlockEditor
                || (!previous.IsModel && !value.IsModel && ReferenceEquals(previous.Layout, value.Layout))
            )
            {
                return;
            }

            ViewHistory.ClearPaperSpaces();

            if (value.IsModel && !fromUndoRedo)
            {
                ViewHistory.ClearSpace(ModelSpace);
            }
        }

        /// <summary>
        /// Gets the active paper space layout: the layout currently shown, or the last paper layout shown while model space
        /// is current (falling back to the last layout in <see cref="Spaces"/> when <paramref name="preferPaperSpaceBlock"/>
        /// is false, or the layout holding <c>*Paper_Space</c> / first layout when true; null when the drawing has no layouts).
        /// Shared by ActiveX <c>PaperSpace</c>, LISP <c>entnext</c>/<c>entlast</c>, <c>TILEMODE 0</c> and <c>LAYOUT</c>.
        /// </summary>
        internal CadSpace ActivePaperSpace(bool preferPaperSpaceBlock = false)
        {
            if (_currentSpace != null && !_currentSpace.IsModel && !_currentSpace.IsBlockEditor)
            {
                return _currentSpace;
            }

            if (_lastPaperSpace != null && _spaces.Contains(_lastPaperSpace))
            {
                return _lastPaperSpace;
            }

            if (preferPaperSpaceBlock)
            {
                CadSpace first = null;

                foreach (CadSpace space in _spaces)
                {
                    if (space.IsModel || space.IsBlockEditor)
                    {
                        continue;
                    }

                    if (ReferenceEquals(space.Block, Database.PaperSpace))
                    {
                        return space;
                    }

                    if (first == null)
                    {
                        first = space;
                    }
                }

                return first;
            }

            for (int i = _spaces.Count - 1; i >= 0; i--)
            {
                if (!_spaces[i].IsModel)
                {
                    return _spaces[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Gets the layout <c>TILEMODE 0</c> switches to and <c>LAYOUT</c> offers from Model space: the layout currently shown,
        /// else the last layout shown in this session, else the layout holding <c>*Paper_Space</c> (falling back to the first
        /// layout tab), matching AutoCAD 2021.
        /// </summary>
        internal CadSpace DefaultPaperSpace() => ActivePaperSpace(preferPaperSpaceBlock: true);

        /// <summary>Gets the selection.</summary>
        public CadSelection Selection { get; }

        /// <summary>Gets the layers of the drawing.</summary>
        public IReadOnlyList<CadLayerInfo> Layers
        {
            get
            {
                var layers = new List<CadLayerInfo>();

                foreach (DxfLayerTableRecord record in Database.LayerTable)
                {
                    layers.Add(new CadLayerInfo(record));
                }

                return layers;
            }
        }

        /// <summary>
        /// Gets or sets the height of the view, in drawing units, that sizes the points of a relative size (PDSIZE nought or below)
        /// when a space is next drawn, as AutoCAD sizes them by the viewport at a regeneration: with PDSIZE -10 and a view 300
        /// high, each point's symbol is 30 across. A display list already made keeps its sizes until <see cref="Regen"/>; REGEN
        /// sets it from the view of its command line first. Nought, the default, takes the height of the drawing's extents,
        /// else of its limits.
        /// </summary>
        public double PointViewHeight { get; set; }

        /// <summary>
        /// Gets or sets the width, in millimetres, a lineweight of Default is drawn with when a space is next drawn, as AutoCAD's
        /// LWDEFAULT: 0.25 until set. A display list already made keeps its widths until <see cref="Regen"/>.
        /// </summary>
        public double DefaultLineWeight
        {
            get => _defaultLineWeight;
            set
            {
                if (_defaultLineWeight != value)
                {
                    // A list is drawn with the weight set when it was made: none kept from before stands for it now.
                    ForgetEarlierDisplays();
                    _defaultLineWeight = value;
                }
            }
        }

        private double _defaultLineWeight = 0.25;

        private int _oleFrame = 2;

        /// <summary>
        /// Gets or sets whether the frames of OLE objects are drawn and plotted, as AutoCAD's OLEFRAME: 0 for no frame, 1 for
        /// frames shown and plotted, 2, the default, for frames shown and left off a plot. Kept in the drawing's
        /// <c>AcDbVariableDictionary</c> where supported, falling back to memory on older versions. A display list already made
        /// keeps its frames until <see cref="Regen"/>.
        /// </summary>
        public int OleFrame
        {
            get => CadCommands.ReadDrawingIntVariable(Database, "OLEFRAME", 2, _oleFrame, 0, 255);
            set => CadCommands.WriteDrawingIntVariable(Database, "OLEFRAME", value, v => _oleFrame = v);
        }

        /// <summary>
        /// Gets or sets AutoCAD's REVCLOUDGRIPS: whether a revision cloud shows the few grips of the shape it goes round, the
        /// default, or one at each of its vertices as any polyline does (see <see cref="CadGrips.Shown"/>).
        /// A cloud round the rectangle (0, 0) to (60, 40) with arcs 10 long has 8 grips at true, its 20 vertices and the middle
        /// of each arc at false. AutoCAD keeps it in the registry; here it lasts as long as the document is open.
        /// </summary>
        public bool RevCloudGrips { get; set; } = true;

        /// <summary>
        /// Gets or sets AutoCAD's GRIPBLOCK: whether selecting a block reference assigns grips to objects within its block
        /// definition (true, GRIPBLOCK 1) or only to its insertion point, unlocked attributes and clip boundary (false, the
        /// default, GRIPBLOCK 0; see <see cref="CadGrips.Shown"/>). Dragging any sub-entity grip moves the whole block
        /// reference. AutoCAD keeps it in the registry; here it lasts as long as the document is open.
        /// </summary>
        public bool GripBlock { get; set; }

        /// <summary>
        /// Gets or sets which OLE objects are shown and plotted, as AutoCAD's OLEHIDE: 0, the default, those of both spaces, 1
        /// those of paper space only, 2 those of model space only, 3 none. AutoCAD keeps it in the registry; here it lasts as
        /// long as the document is open. A display list already made keeps its objects until <see cref="Regen"/>.
        /// </summary>
        public int OleHide { get; set; }

        /// <summary>
        /// Gets or sets the plot quality new OLE objects take, as AutoCAD's OLEQUALITY: 0 monochrome, 1 low graphics, 2 high
        /// graphics, 3, the default, by the kind of object, which for a picture is high graphics. AutoCAD keeps it in the
        /// registry; here it lasts as long as the document is open.
        /// </summary>
        public int OleQuality { get; set; } = 3;

        /// <summary>
        /// Gets the display list of a space, made on the first call and kept. After an edit, an undo or a redo the list is made
        /// again from the one before: the entities the edit's records name, and those that read a layer it switched or
        /// recoloured, are drawn anew and every other entity keeps its items, so that moving one line of a drawing of a million
        /// entities draws one line, not a million. The list is the one a REGEN would make, item for item; an edit of a table,
        /// a block or a setting that redraws everything (LTSCALE, PDMODE) still draws every entity of the spaces it touched.
        /// Layers shown again after they were hidden (LAYERP after LAYISO) take the items of the list made before they were
        /// hidden, kept while memory allows: 1 100 000 items of a drawing of 38 000 entities in 10 ms for 3 s.
        /// </summary>
        /// <param name="space">The space.</param>
        /// <returns>The items to draw.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the space is null.</exception>
        public DisplayList2 GetDisplay(CadSpace space) => Display(space, _builder);

        /// <summary>
        /// The list <see cref="GetDisplay(CadSpace)"/> gives, for a plot that can be stopped: a list that is not there yet is
        /// made by a builder of its own that looks for the stop, and is kept only when it is whole. The canvas, which may be
        /// painted while the plot's host is asked, makes its lists with its own builder, which nothing stops.
        /// </summary>
        /// <param name="space">The space.</param>
        /// <param name="stop">The meter of the plot; null where nothing stops it.</param>
        /// <returns>The items to draw.</returns>
        /// <exception cref="OperationCanceledException">Thrown when the plot was asked to stop; no list is kept.</exception>
        internal DisplayList2 GetDisplayUnder(CadSpace space, CadProgressMeter stop)
        {
            if (stop == null || space == null || _displays.ContainsKey(space))
            {
                return GetDisplay(space);
            }

            DisplayBuilder builder = NewScreenBuilder(Database);
            builder.Stop = stop;
            builder.Cancellation = stop.Token;
            return Display(space, builder);
        }

        /// <summary>Whether the screen's list of a space is kept: that of a plot stopped part way is not.</summary>
        internal bool KeepsDisplay(CadSpace space) => _displays.ContainsKey(space);

        private DisplayList2 Display(CadSpace space, DisplayBuilder builder)
        {
            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            if (!_displays.TryGetValue(space, out DisplayList2 list))
            {
                if (!space.IsModel)
                {
                    // A viewport draws the display list of model space, which may have been kept from before the builder was made.
                    builder.UseModel(Display(ModelSpace, builder));
                }

                _stale.TryGetValue(space, out StaleDisplay stale);
                StaleDisplay earlier = NearestEarlier(space, builder, stale, out HashSet<string> changed);
                StaleDisplay from = earlier ?? stale;

                if (earlier != null)
                {
                    TakeShownFrom(space, earlier, changed);
                }

                if (from != null)
                {
                    // Only what the edits since the list was made changed is drawn again. The old list may be patched where it
                    // is, so it is let go first: after a patch stopped part way the space is drawn whole.
                    _stale.Remove(space);
                    HashSet<string> layers = earlier == null ? from.Layers : changed;
                    list = builder.Patch(
                        space.Block,
                        ReferenceEquals(space, ModelSpace),
                        from.List,
                        from.Handles,
                        from.List.LayerMask(layers),
                        layers,
                        from.Renamed
                    );

                    // An index that cannot follow stays with its list, which a list kept from before hid its layers is shown by again.
                    DisplayList2 indexed = from.List;

                    // A list kept may have given its index to the one after it: the current list's follows then, warm as it is,
                    // where a new one made the next edit of 300 000 lines take 70 ms for 15.
                    if (!_indexByList.TryGetValue(indexed, out PickIndex kept) && earlier != null && stale != null)
                    {
                        indexed = stale.List;
                        _indexByList.TryGetValue(indexed, out kept);
                    }

                    if (kept != null && kept.TryUpdate(list, from.Handles, layers.Count > 0, earlier == null))
                    {
                        _indexByList.Remove(indexed);
                        _indexByList.Remove(list);
                        _indexByList.Add(list, kept);
                    }
                }
                else
                {
                    // Only model space's own list is the one viewports draw; the Block Editor's block is drawn as model space is, but is not it.
                    list = builder.Build(space.Block, ReferenceEquals(space, ModelSpace));
                    DropShown(space);
                }

                // The canvas may have made the list while the plot's host was asked: that one stays.
                if (builder != _builder && _displays.TryGetValue(space, out DisplayList2 made))
                {
                    return made;
                }

                _displays[space] = list;
            }

            return list;
        }

        /// <summary>
        /// Builds a display list of a space for plotting (honouring <c>SORTENTS</c> bit 32 and optionally resolving
        /// per-entity, ByBlock, layer, xref and viewport transparency when plot transparency is enabled), leaving the
        /// screen display cache untouched.
        /// </summary>
        /// <param name="space">The space.</param>
        /// <param name="resolveAlpha">Whether the list resolves the transparency of every entity, layer and reference.</param>
        /// <param name="models">
        /// The lists of model space made for the pages of one PDF so far: the list of model space the plot of a layout shows
        /// through its viewports, and the plot of model space itself, is taken from it where it holds one and put into it where
        /// it does not, so that the pages of a PDF make it once; null to make it for this plot alone.
        /// </param>
        /// <param name="stop">The meter of the plot, whose stop is heard inside the lists made; null where nothing stops it.</param>
        internal DisplayList2 GetPlotDisplay(
            CadSpace space,
            bool resolveAlpha = true,
            CadPlotModels models = null,
            CadProgressMeter stop = null
        )
        {
            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            bool isModel = ReferenceEquals(space, ModelSpace);
            DisplayList2 model = models?.Find(this, resolveAlpha);

            if (isModel && model != null)
            {
                return model;
            }

            var builder = new DisplayBuilder(Database, this, resolveAlpha: resolveAlpha, isPlot: true)
            {
                Stop = stop,
                Cancellation = stop?.Token ?? default,
                Overrules = CadDrawOverrules.Current,
            };

            if (!space.IsModel)
            {
                if (model == null)
                {
                    model = builder.Build(ModelSpace.Block, true);
                    models?.Keep(this, resolveAlpha, model);
                }

                builder.UseModel(model);
            }

            DisplayList2 made = builder.Build(space.Block, isModel);

            if (isModel)
            {
                models?.Keep(this, resolveAlpha, made);
            }

            return made;
        }

        // The list a picture with plot styles takes where the plot is transparent and TRANSPARENCYDISPLAY off, of the space
        // last pictured so: previews that follow one another make it once (300,000 lines took 400 ms a picture for 210). It
        // is a second list beside the screen's, so it is let go by the next change of the drawing and by the next picture
        // that is no such preview.
        private (CadSpace Space, DisplayList2 List) _preview;

        /// <summary>The list kept for the next preview of a transparent plot; null where none is kept.</summary>
        internal DisplayList2 KeptPreviewDisplay => _preview.List;

        /// <summary>The list <see cref="GetPlotDisplay"/> makes with transparency, kept until <see cref="ForgetPreviewDisplay"/>.</summary>
        /// <param name="space">The space.</param>
        internal DisplayList2 GetPreviewDisplay(CadSpace space)
        {
            if (_preview.List == null || !ReferenceEquals(_preview.Space, space))
            {
                _preview = default;
                _preview = (space, GetPlotDisplay(space, true, null));
            }

            return _preview.List;
        }

        /// <summary>Lets go of the list kept by <see cref="GetPreviewDisplay"/>.</summary>
        internal void ForgetPreviewDisplay() => _preview = default;

        /// <summary>
        /// Gets the index that picks in a space, made on the first call and kept. After small edits whose display list was
        /// patched in place, the index updates in place instead of rebuilding the whole grid; larger edits and regenerations
        /// rebuild it. Its picks put the entity drawn on top first among those at about the same distance while the drawing's
        /// SORTENTS holds its bit 1, read at each call (<see cref="PickIndex.Pick"/>).
        /// </summary>
        /// <param name="space">The space.</param>
        /// <returns>The index.</returns>
        public PickIndex GetPickIndex(CadSpace space)
        {
            if (!_indexes.TryGetValue(space, out PickIndex index))
            {
                DisplayList2 list = GetDisplay(space);

                if (!_indexByList.TryGetValue(list, out index))
                {
                    index = new PickIndex(list);
                    _indexByList.Add(list, index);
                }

                _indexes[space] = index;
            }

            index.ByDrawOrder = (Database.SortEnts & 1) != 0;

            if (space.IsModel && index.TiltedArcs == null)
            {
                index.TiltedArcs = (handle, pieces) => DisplayBuilder.TiltedArcsOf(FindEntity(handle), pieces);
            }

            return index;
        }

        /// <summary>
        /// Gets the index of a space if <see cref="GetPickIndex"/> has made one since the drawing last changed, else null; it
        /// makes none, as a caller that would only use one that is there asks.
        /// </summary>
        /// <param name="space">The space.</param>
        /// <returns>The index, or null.</returns>
        internal PickIndex PeekPickIndex(CadSpace space) =>
            _indexes.TryGetValue(space, out PickIndex index) ? index : null;

        /// <summary>
        /// Makes the display list and the pick index of a space now, as the first <see cref="GetDisplay"/> and
        /// <see cref="GetPickIndex"/> make them, saying how far it has got and stopping when asked: the window does it on a worker
        /// thread for a drawing it opens, so that a drawing of 1 000 000 entities, 7 s to draw, does not hold the window. The
        /// list is the one <see cref="GetDisplay"/> makes, item for item. A document is not safe to use from two threads at
        /// once: nothing else may use it, nor another document's fonts be set, until this returns.
        /// </summary>
        /// <param name="space">The space; a layout draws model space first.</param>
        /// <param name="progress">Told the share of the space's entities drawn, from 0 to 1, every 4 096 of them; null for nothing.</param>
        /// <param name="cancellationToken">Stops the drawing, looked at every 4 096 entities; nothing drawn so far is kept.</param>
        /// <exception cref="ArgumentNullException">Thrown when the space is null.</exception>
        /// <exception cref="OperationCanceledException">Thrown when stopped.</exception>
        public void PrepareDisplay(
            CadSpace space,
            IProgress<double> progress,
            System.Threading.CancellationToken cancellationToken
        )
        {
            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            _builder.Cancellation = cancellationToken;

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (progress != null && !space.IsModel && !_displays.ContainsKey(ModelSpace))
                {
                    int modelCount = ModelSpace.Block.WalkedItems(out _, out _, out _).Count;
                    int layoutCount = space.Block.WalkedItems(out _, out _, out _).Count;
                    int total = modelCount + layoutCount;
                    double split = total > 0 ? (double)modelCount / total : 0.5;
                    double highWater = 0.0;

                    _builder.Progress = new ScaledProgress(v =>
                        ReportMonotonic(progress, 0.0, split, v, ref highWater)
                    );
                    GetDisplay(ModelSpace);
                    cancellationToken.ThrowIfCancellationRequested();
                    _builder.Progress = new ScaledProgress(v =>
                        ReportMonotonic(progress, split, 1.0 - split, v, ref highWater)
                    );
                    GetDisplay(space);
                }
                else
                {
                    _builder.Progress = progress;
                    GetDisplay(space);
                }

                cancellationToken.ThrowIfCancellationRequested();
                GetPickIndex(space);
            }
            finally
            {
                _builder.Progress = null;
                _builder.Cancellation = System.Threading.CancellationToken.None;
            }
        }

        private static void ReportMonotonic(
            IProgress<double> target,
            double offset,
            double span,
            double value,
            ref double highWater
        )
        {
            double clamped = Math.Max(0.0, Math.Min(1.0, value));
            double scaled = offset + clamped * span;

            if (scaled > highWater)
            {
                highWater = scaled;
                target.Report(scaled);
            }
        }

        private sealed class ScaledProgress : IProgress<double>
        {
            private readonly Action<double> _report;

            internal ScaledProgress(Action<double> report) => _report = report;

            public void Report(double value) => _report(value);
        }

        /// <summary>Gets the entity with a handle, or null.</summary>
        /// <param name="handle">The handle.</param>
        /// <returns>The entity.</returns>
        public DxfEntity FindEntity(string handle)
        {
            if (string.IsNullOrEmpty(handle))
            {
                return null;
            }

            lock (_handleLock)
            {
                IndexHandlesLocked();

                // A handle typed with leading zeros names the same object, as for AutoCAD.
                return
                    (
                        _byHandle.TryGetValue(handle, out DxfItem item)
                        || handle[0] == '0' && _byHandle.TryGetValue(handle.TrimStart('0'), out item)
                    )
                    && DxfEntity.Of(item) is DxfEntity found
                    && !found.IsErased
                    ? found
                    : null;
            }
        }

        /// <summary>
        /// <see cref="FindEntity"/>, and an attribute of a block reference besides, which is no entity of a space: found as
        /// (entget) finds it, so that the rows of one are read and written by its handle, as of an attribute picked with Ctrl
        /// in AutoCAD.
        /// </summary>
        internal DxfEntity FindSelectable(string handle)
        {
            if (FindEntity(handle) is DxfEntity found)
            {
                return found;
            }

            DxfItem item = Lisp.LispDrawing.FindItem(this, handle);
            return
                item != null
                && item.Type == "ATTRIB"
                && DxfEntity.Of(item) is DxfAttributeReference attribute
                && !attribute.IsErased
                && attribute.Owner is DxfBlockReference owner
                && FindEntity(owner.Handle) != null
                ? attribute
                : null;
        }

        /// <summary>
        /// Whether an object of the library still stands for its record in a file, so that one kept of a handle is the one a
        /// look-up of the handle gives: false once its place was handed over (FILLET, FLATTEN, <c>HandOverTo</c>), once the
        /// record was written anew as another kind (AUDIT puts a TEXT where an INSERT was), and for a copy in no file. An
        /// object erased stands still. The check is three fields, for one asked at each member of a wrapper.
        /// </summary>
        /// <param name="found">The object.</param>
        /// <returns>True where it stands.</returns>
        internal static bool Stands(DxfDBObject found)
        {
            DxfItem item = found.Item;
            return item != null && !item.File.IsDetached && ReferenceEquals(item.Wrapper, found);
        }

        /// <summary>
        /// The entity of a handle as the index of handles holds it, erased or not: an entity an edit just erased is read still,
        /// its reactors among it, until the index is next made again.
        /// </summary>
        internal DxfEntity FindKept(string handle)
        {
            if (string.IsNullOrEmpty(handle))
            {
                return null;
            }

            lock (_handleLock)
            {
                IndexHandlesLocked();
                return _byHandle.TryGetValue(handle, out DxfItem item) ? DxfEntity.Of(item) : null;
            }
        }

        /// <summary>
        /// The record of the entity of a handle as <see cref="FindKept"/> gives the entity, found only where the index of handles
        /// is made already: false where it is not, which a patch of a display list does not make for itself (a million entities
        /// walked).
        /// </summary>
        internal bool TryPeekKept(string handle, out DxfItem entity)
        {
            entity = null;

            lock (_handleLock)
            {
                if (_byHandle == null)
                {
                    return false;
                }

                if (!string.IsNullOrEmpty(handle))
                {
                    _byHandle.TryGetValue(handle, out entity);
                }

                return true;
            }
        }

        /// <summary>Gets the space an entity of a handle is in, or null where no space holds it.</summary>
        /// <param name="handle">The handle.</param>
        /// <returns>The space.</returns>
        public CadSpace FindSpace(string handle)
        {
            if (string.IsNullOrEmpty(handle))
            {
                return null;
            }

            lock (_handleLock)
            {
                IndexHandlesLocked();

                if (
                    !_byHandle.TryGetValue(handle, out DxfItem item)
                    || !(DxfEntity.Of(item) is DxfEntity found)
                    || found.IsErased
                )
                {
                    return null;
                }

                return _blockByHandle.TryGetValue(handle, out DxfBlockTableRecord block)
                    ? AllSpaces.Find(s => ReferenceEquals(s.Block, block))
                    : null;
            }
        }

        /// <summary>
        /// Gets whether any space of the drawing may contain a <c>HATCH</c> entity, without building or replacing the handle
        /// index (returns true when the handle index is not populated so edits never trigger indexing mid-edit).
        /// </summary>
        internal bool HasHatch
        {
            get
            {
                lock (_handleLock)
                {
                    return _byHandle == null || _hasHatch;
                }
            }
        }

        internal void InvalidateHandles()
        {
            lock (_handleLock)
            {
                _byHandle = null;
                _blockByHandle = null;
                _hasHatch = false;
            }
        }

        private void IndexHandlesLocked()
        {
            if (_byHandle != null)
            {
                return;
            }

            var blocks = new List<DxfBlockTableRecord>();

            foreach (CadSpace space in AllSpaces)
            {
                blocks.Add(space.Block);
            }

            IndexHandles(
                blocks,
                out Dictionary<string, DxfItem> byHandle,
                out Dictionary<string, DxfBlockTableRecord> blockByHandle,
                out bool hasHatch
            );
            _byHandle = byHandle;
            _blockByHandle = blockByHandle;
            _hasHatch = hasHatch;
        }

        /// <summary>
        /// The entities of some spaces by handle, and the space each is in, made once; the first of a handle met in the order
        /// of the spaces given (their tab order) wins. Made on a worker thread too, for a drawing of the undo list read ahead,
        /// which <paramref name="stop"/>, asked every 4 096 entities, stops; false where it stopped. <paramref name="size"/>
        /// sizes the two tables at the start, as the index of the drawing shown, which a step changes little, so that tables of
        /// a million entries are not grown by doubling.
        /// </summary>
        private static bool IndexHandles(
            List<DxfBlockTableRecord> blocks,
            out Dictionary<string, DxfItem> byHandle,
            out Dictionary<string, DxfBlockTableRecord> blockByHandle,
            out bool hasHatch,
            Func<bool> stop = null,
            int size = 0
        )
        {
            byHandle = new Dictionary<string, DxfItem>(size, StringComparer.OrdinalIgnoreCase);
            blockByHandle = new Dictionary<string, DxfBlockTableRecord>(size, StringComparer.OrdinalIgnoreCase);
            hasHatch = false;
            int met = 0;

            foreach (DxfBlockTableRecord block in blocks)
            {
                // The entities as the walk of the block gives them, each by its record.
                foreach (DxfItem item in block.WalkedItems(out _, out _, out _))
                {
                    if (stop != null && (++met & 4095) == 0 && stop())
                    {
                        return false;
                    }

                    string handle = item.IsRemoved ? null : item.Handle;

                    if (!string.IsNullOrEmpty(handle) && !byHandle.ContainsKey(handle))
                    {
                        byHandle[handle] = item;
                        blockByHandle[handle] = block;

                        if (!hasHatch && string.Equals(item.Type, "HATCH", StringComparison.Ordinal))
                        {
                            hasHatch = true;
                        }
                    }
                }
            }

            return true;
        }
    }
}
