using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A block of a drawing as a tile of the Blocks palette: its name and its picture, drawn by the canvas's own renderer
    /// when first shown.
    /// </summary>
    public sealed partial class BlockTileViewModel : ObservableObject
    {
        private readonly Func<string, ImageSource> _draw;
        private readonly BlockPictures _pictures;
        private readonly object _drawing = new object();
        private ImageSource _picture;
        private volatile bool _drawn;
        private volatile bool _dropped;
        private int _queued;
        private int _attempts;
        private bool _isSelected;

        internal BlockTileViewModel(
            string name,
            string description,
            Func<string, ImageSource> draw,
            BlockPictures pictures = null
        )
        {
            Name = name;
            Description = description ?? string.Empty;
            _draw = draw;
            _pictures = pictures;
        }

        /// <summary>Gets the name of the block.</summary>
        public string Name { get; }

        /// <summary>The record of the block the tile was listed for; null where the tile does not say.</summary>
        internal DxfBlockTableRecord Record { get; set; }

        /// <summary>Says the tile is listed no more: a picture of it asked for and not yet drawn is not drawn.</summary>
        internal void Drop() => _dropped = true;

        /// <summary>Gets what the tile is captioned: the name, or "(whole drawing)" for the tile that inserts a whole file.</summary>
        public string DisplayName => Name.Length == 0 ? CadTexts.Get("ui.block.whole-drawing") : Name;

        /// <summary>Gets the description of the block, its tooltip.</summary>
        public string Description { get; }

        /// <summary>Gets the picture of the block, white on black, drawn when first asked; null where it could not be drawn.</summary>
        public ImageSource Picture
        {
            get
            {
                Draw();
                return _picture;
            }
        }

        /// <summary>
        /// Gets the picture of the block as the palette shows it, asked on the window's thread: the picture where it is drawn,
        /// else null at once and the picture drawn off the window's thread, one after another in the order the tiles asked,
        /// <see cref="ObservableObject.PropertyChanged"/> raised for this property as each is drawn. The drawing's text is taken
        /// on the window's thread when the first tile asks, the only time the drawing is read; the rest is done from a copy of
        /// it. A palette over a drawing of 214 blocks opens as soon as its text is taken and its tiles fill in as they are drawn,
        /// where <see cref="Picture"/> holds the window's thread for all of them. A picture that fails to draw is tried once more.
        /// </summary>
        public ImageSource LoadedPicture
        {
            get
            {
                if (_drawn)
                {
                    return _picture;
                }

                if (Interlocked.Exchange(ref _queued, 1) == 0)
                {
                    _pictures?.Prepare(Name);
                    BlockPictureQueue.Run(Load);
                }

                return null;
            }
        }

        /// <summary>Gets or sets whether the tile is the one chosen, framed in the accent.</summary>
        public bool IsSelected
        {
            get => _isSelected;
            set => Set(ref _isSelected, value);
        }

        /// <summary>Draws the picture once, whichever asks first; the other waits for it.</summary>
        private void Draw()
        {
            lock (_drawing)
            {
                if (_drawn)
                {
                    return;
                }

                try
                {
                    _picture = _draw?.Invoke(Name);
                }
                finally
                {
                    _drawn = true;
                }
            }
        }

        /// <summary>
        /// Draws the picture on the queue's thread from the copy of the drawing, and says so; nothing where the pictures were
        /// stopped. A picture that fails is asked for again once, by the window's thread, as it is said to have changed.
        /// </summary>
        private void Load()
        {
            if (_dropped || (_pictures != null && _pictures.IsStopped))
            {
                return;
            }

            try
            {
                lock (_drawing)
                {
                    if (!_drawn)
                    {
                        try
                        {
                            _picture = _pictures != null ? _pictures.DrawPrepared(Name) : _draw?.Invoke(Name);
                            _drawn = true;
                        }
                        catch (Exception exception)
                            when (Interlocked.Increment(ref _attempts) < 2 && !(exception is OutOfMemoryException))
                        {
                            GeometryHelperLog.Debug(
                                "BlockTileViewModel: the block "
                                    + Name
                                    + " was not drawn, once more: "
                                    + exception.Message
                            );
                            Interlocked.Exchange(ref _queued, 0);
                        }
                    }
                }
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Debug(
                    "BlockTileViewModel: the block " + Name + " was not drawn: " + exception.Message
                );
                _drawn = true;
            }

            Raise(nameof(LoadedPicture));
        }
    }

    /// <summary>
    /// The pictures of the blocks of a drawing, each drawn from a copy of the drawing so that the drawing itself is not touched;
    /// the copy and the pictures are kept by <see cref="BlockPictureCache"/> for as long as the drawing is not edited, so that
    /// the next palette, gallery or dialog over it draws no copy and no picture again. The drawing is read only by
    /// <see cref="Prepare"/>, which is called on the thread that edits it.
    /// </summary>
    internal sealed class BlockPictures
    {
        private readonly DxfDatabase _source;
        private readonly CadFonts _fonts;
        private readonly int _width;
        private readonly int _height;
        private readonly object _preparing = new object();
        private BlockPictureCache _cache;
        private volatile bool _stopped;

        // Where the pictures are drawn block by block: each block asked for, copied alone and not yet drawn; else null.
        private ConcurrentDictionary<string, DxfDatabase> _excerpts;

        internal BlockPictures(DxfDatabase source, CadFonts fonts, int width, int height)
        {
            _source = source;
            _fonts = fonts;
            _width = width;
            _height = height;
        }

        /// <summary>
        /// Pictures each drawn from a copy of its block alone, with the blocks and styles it uses, so that a block made or
        /// changed is drawn without the whole drawing being written again, which takes seconds over a big one. A block that
        /// cannot be copied alone is drawn from a copy of the drawing.
        /// </summary>
        internal static BlockPictures BlockByBlock(DxfDatabase source, CadFonts fonts, int width, int height) =>
            new BlockPictures(source, fonts, width, height)
            {
                _excerpts = new ConcurrentDictionary<string, DxfDatabase>(StringComparer.OrdinalIgnoreCase),
            };

        /// <summary>Gets whether <see cref="Stop"/> was called, which the tiles that draw off the window's thread look at.</summary>
        internal bool IsStopped => _stopped;

        /// <summary>Gets whether the pictures are of a drawing's database, which the undo of a table edit replaces by another.</summary>
        internal bool IsOf(DxfDatabase source) => ReferenceEquals(_source, source);

        /// <summary>
        /// Takes the drawing's text for the pictures where no cache holds it for the state the drawing is in: the one place the
        /// drawing is read. The pictures drawn afterwards are of that state, whatever is edited meanwhile.
        /// </summary>
        /// <param name="name">The block about to be drawn, so that a cache that keeps its picture takes no text of the drawing; null where there is none.</param>
        internal void Prepare(string name = null)
        {
            if (_excerpts != null && name != null && Excerpt(name))
            {
                return;
            }

            string key = name == null ? null : BlockPictureCache.Key(name, _width, _height);

            lock (_preparing)
            {
                if (_cache == null || _cache.IsRetired || !_cache.Prepare(_source, key))
                {
                    // The cache held here is of an earlier state of the drawing, or none is held: this state gets its own.
                    _cache = BlockPictureCache.Of(_source, _fonts);
                    _cache.Prepare(_source, key);
                }
            }
        }

        /// <summary>Stops the pictures a palette or gallery has asked to be drawn off the window's thread and not yet begun, as it closes or is made again.</summary>
        internal void Stop() => _stopped = true;

        /// <summary>The picture of a block, the drawing's text taken first, on the calling thread, where it is not held.</summary>
        internal ImageSource Draw(string name)
        {
            Prepare(name);
            return DrawPrepared(name);
        }

        /// <summary>The picture of a block from the copy of the drawing, as <see cref="Prepare"/> left it; the drawing is not read.</summary>
        internal ImageSource DrawPrepared(string name)
        {
            try
            {
                if (_excerpts != null && _excerpts.TryRemove(name, out DxfDatabase excerpt))
                {
                    return CadStylePreview.Block(excerpt, name, _fonts, _width, _height);
                }

                return _cache != null ? _cache.Draw(name, _width, _height) : throw new BlockPictureNotReadyException();
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is FormatException
                )
            {
                GeometryHelperLog.Debug("BlockPictures: the block " + name + " was not drawn: " + exception.Message);
                return null;
            }
        }

        // Copies one block of the drawing into a drawing of its own; false where the library refuses the copy.
        private bool Excerpt(string name)
        {
            try
            {
                DxfBlockTableRecord block = _source.BlockTable[name];
                var excerpt = new DxfDatabase("AC1027");
                var copy = new DxfBlockTableRecord
                {
                    Name = name,
                    Origin = block.Origin,
                    Units = block.Units,
                };
                excerpt.BlockTable.Add(copy);
                CadCommands.TakeRecordsForPicture(excerpt, _source);
                _source.WblockCloneObjects(block.OfType<DxfEntity>().ToList(), copy);
                _excerpts[name] = excerpt;
                return true;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                GeometryHelperLog.Debug("BlockPictures: the block " + name + " was not copied: " + exception.Message);
                _excerpts.TryRemove(name, out _);
                return false;
            }
        }
    }

    /// <summary>A number as a box first showed it: the text, and the exact value the text stands for.</summary>
    internal readonly struct ShownNumber
    {
        internal ShownNumber(string text, double value)
        {
            Text = text;
            Value = value;
        }

        internal string Text { get; }

        internal double Value { get; }
    }

    /// <summary>Numbers as the block dialogs show and read them: invariant, to two places shown, any typed.</summary>
    internal static class BlockNumbers
    {
        internal static string Text(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

        internal static string Plain(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        internal static bool TryRead(string text, out double value) =>
            double.TryParse(
                (text ?? string.Empty).Replace(" ", string.Empty),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value
            )
            && !double.IsNaN(value)
            && !double.IsInfinity(value);

        /// <summary>A number read from a box: the exact value where the text is still as the box first showed it.</summary>
        internal static bool TryRead(string text, ShownNumber shown, out double value)
        {
            if (text == shown.Text)
            {
                value = shown.Value;
                return true;
            }

            return TryRead(text, out value);
        }

        internal static readonly DxfUnits[] Units =
        {
            DxfUnits.Undefined,
            DxfUnits.Inches,
            DxfUnits.Feet,
            DxfUnits.Millimeters,
            DxfUnits.Centimeters,
            DxfUnits.Decimeters,
            DxfUnits.Meters,
            DxfUnits.Kilometers,
            DxfUnits.Yards,
            DxfUnits.Microns,
        };

        /// <summary>A unit as the dialogs name it, AutoCAD's names in British spelling: Millimetres, Unitless.</summary>
        internal static string UnitName(DxfUnits unit)
        {
            switch (unit)
            {
                case DxfUnits.Undefined:
                    return CadTexts.Get("ui.block.unitless");
                case DxfUnits.Millimeters:
                    return CadTexts.Get("ui.block.millimetres");
                case DxfUnits.Centimeters:
                    return CadTexts.Get("ui.block.centimetres");
                case DxfUnits.Decimeters:
                    return CadTexts.Get("ui.block.decimetres");
                case DxfUnits.Meters:
                    return CadTexts.Get("ui.block.metres");
                case DxfUnits.Kilometers:
                    return CadTexts.Get("ui.block.kilometres");
                default:
                    return unit.ToString();
            }
        }

        internal static DxfUnits Unit(string name) => Units.FirstOrDefault(u => UnitName(u) == name);
    }

    /// <summary>
    /// AutoCAD's Block Definition dialog, which BLOCK (B) shows, over the request its command hands the window: the name (a
    /// block of the drawing chosen to define it again), the base point, the objects and what becomes of them, the behaviour,
    /// the unit and the description. A drawing with three objects selected opens on "3 objects selected" and Convert to block.
    /// </summary>
    public sealed class BlockDefinitionViewModel : ObservableObject
    {
        private readonly BlockPictures _pictures;
        private ImageSource _selection;
        private bool _selectionDrawn;
        private string _name;
        private string _x;
        private string _y;
        private string _z;
        private ShownNumber _shownX;
        private ShownNumber _shownY;
        private ShownNumber _shownZ;
        private string _unit;

        /// <summary>Makes the dialog over a request.</summary>
        /// <param name="request">The request of BLOCK.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public BlockDefinitionViewModel(CadBlockDefinitionRequest request)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            Names = CadBlocks.Named(request.Document.Database).Select(b => b.Name).ToList();
            _pictures = new BlockPictures(request.Document.Database, request.Document.Fonts, 44, 44);
            _name = request.Name ?? string.Empty;
            _x = BlockNumbers.Text(request.BasePoint.X);
            _y = BlockNumbers.Text(request.BasePoint.Y);
            _z = BlockNumbers.Text(request.BasePoint.Z);
            _shownX = new ShownNumber(_x, request.BasePoint.X);
            _shownY = new ShownNumber(_y, request.BasePoint.Y);
            _shownZ = new ShownNumber(_z, request.BasePoint.Z);
            _unit = BlockNumbers.UnitName(request.Units);
        }

        /// <summary>Gets the request.</summary>
        public CadBlockDefinitionRequest Request { get; }

        /// <summary>Gets the names of the blocks of the drawing, which the name box offers.</summary>
        public IReadOnlyList<string> Names { get; }

        /// <summary>Gets or sets the name of the block.</summary>
        public string Name
        {
            get => _name;
            set
            {
                if (Set(ref _name, value ?? string.Empty))
                {
                    Raise(nameof(Exists));
                    Raise(nameof(Preview));
                    Raise(nameof(CanOk));
                }
            }
        }

        /// <summary>Gets whether a block of the name is in the drawing already, which OK asks to define again.</summary>
        public bool Exists =>
            Names.Any(n => string.Equals(n, (_name ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Gets the picture of the block of the name, where the drawing has one; for a new one, of the objects selected, as the
        /// block made of them would look; null where there are none, or they are asked after OK.
        /// </summary>
        public ImageSource Preview =>
            Exists
                ? _pictures.Draw(Names.First(n => string.Equals(n, _name.Trim(), StringComparison.OrdinalIgnoreCase)))
                : Selection();

        /// <summary>Gets or sets X of the base point, as typed.</summary>
        public string BaseX
        {
            get => _x;
            set => SetNumber(ref _x, value);
        }

        /// <summary>Gets or sets Y of the base point, as typed.</summary>
        public string BaseY
        {
            get => _y;
            set => SetNumber(ref _y, value);
        }

        /// <summary>Gets or sets Z of the base point, as typed.</summary>
        public string BaseZ
        {
            get => _z;
            set => SetNumber(ref _z, value);
        }

        /// <summary>Gets or sets whether the base point is asked after OK.</summary>
        public bool SpecifyBasePointOnScreen
        {
            get => Request.SpecifyBasePointOnScreen;
            set
            {
                Request.SpecifyBasePointOnScreen = value;
                Raise(nameof(SpecifyBasePointOnScreen));
                Raise(nameof(IsBasePointTyped));
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets whether the base point is typed here, the boxes enabled.</summary>
        public bool IsBasePointTyped => !Request.SpecifyBasePointOnScreen;

        /// <summary>Gets or sets whether the objects are asked after OK.</summary>
        public bool SpecifyObjectsOnScreen
        {
            get => Request.SpecifyObjectsOnScreen;
            set
            {
                Request.SpecifyObjectsOnScreen = value;
                Raise(nameof(SpecifyObjectsOnScreen));
                Raise(nameof(ObjectsText));
                Raise(nameof(HasObjects));
                Raise(nameof(Preview));
            }
        }

        /// <summary>Gets or sets whether the objects stay as they are.</summary>
        public bool IsRetain
        {
            get => Request.ObjectAction == CadBlockObjectAction.Retain;
            set => SetAction(value, CadBlockObjectAction.Retain);
        }

        /// <summary>Gets or sets whether the objects become an INSERT of the block.</summary>
        public bool IsConvert
        {
            get => Request.ObjectAction == CadBlockObjectAction.ConvertToBlock;
            set => SetAction(value, CadBlockObjectAction.ConvertToBlock);
        }

        /// <summary>Gets or sets whether the objects are erased.</summary>
        public bool IsDelete
        {
            get => Request.ObjectAction == CadBlockObjectAction.Delete;
            set => SetAction(value, CadBlockObjectAction.Delete);
        }

        /// <summary>Gets what the objects are: "3 objects selected", "No objects selected", or that they are asked after OK.</summary>
        public string ObjectsText
        {
            get
            {
                if (Request.SpecifyObjectsOnScreen)
                {
                    return CadTexts.Get("ui.block.objects-asked-after-ok");
                }

                int count = Request.Objects?.Count ?? 0;
                return count == 0
                    ? CadTexts.Get("ui.block.no-objects-selected")
                    : CadTexts.Plural("ui.block.objects-selected", count);
            }
        }

        /// <summary>Gets whether objects are given, the dot green; amber where none are.</summary>
        public bool HasObjects => Request.SpecifyObjectsOnScreen || (Request.Objects?.Count ?? 0) > 0;

        /// <summary>Gets or sets whether the INSERTs of the block scale it alike along every axis.</summary>
        public bool ScaleUniformly
        {
            get => Request.ScaleUniformly;
            set
            {
                Request.ScaleUniformly = value;
                Raise(nameof(ScaleUniformly));
            }
        }

        /// <summary>Gets or sets whether the INSERTs of the block may be exploded.</summary>
        public bool AllowExploding
        {
            get => Request.AllowExploding;
            set
            {
                Request.AllowExploding = value;
                Raise(nameof(AllowExploding));
            }
        }

        /// <summary>Gets or sets whether the Block Editor opens on the block once it is made (the "Open in block editor" box).</summary>
        public bool OpenInBlockEditor
        {
            get => Request.OpenInBlockEditor;
            set
            {
                Request.OpenInBlockEditor = value;
                Raise(nameof(OpenInBlockEditor));
            }
        }

        /// <summary>Gets the units the Block unit box offers: Unitless, Inches, Feet, Millimetres and the rest.</summary>
        public IReadOnlyList<string> Units { get; } = BlockNumbers.Units.Select(BlockNumbers.UnitName).ToList();

        /// <summary>Gets or sets the unit of the block, by its name.</summary>
        public string Unit
        {
            get => _unit;
            set => Set(ref _unit, value);
        }

        /// <summary>Gets or sets the description.</summary>
        public string Description
        {
            get => Request.Description;
            set
            {
                Request.Description = (value ?? string.Empty).Replace("\r", string.Empty).Replace("\n", " ");
                Raise(nameof(Description));
            }
        }

        /// <summary>Gets whether OK may be pressed: a name AutoCAD takes and the base point's numbers read.</summary>
        public bool CanOk =>
            CadBlocks.IsName((_name ?? string.Empty).Trim())
            && (
                Request.SpecifyBasePointOnScreen
                || (
                    BlockNumbers.TryRead(_x, out _)
                    && BlockNumbers.TryRead(_y, out _)
                    && BlockNumbers.TryRead(_z, out _)
                )
            );

        /// <summary>Closes the dialog with an action, the values written into the request.</summary>
        /// <param name="action">OK, Cancel, Pick point or Select objects.</param>
        /// <param name="redefine">Whether a block of the name already defined is to be defined again.</param>
        public void Close(CadDialogAction action, bool redefine = false)
        {
            Request.Name = (_name ?? string.Empty).Trim();

            if (
                BlockNumbers.TryRead(_x, _shownX, out double x)
                && BlockNumbers.TryRead(_y, _shownY, out double y)
                && BlockNumbers.TryRead(_z, _shownZ, out double z)
            )
            {
                Request.BasePoint = new GeoPoint3(x, y, z);
            }

            Request.Units = BlockNumbers.Unit(_unit);
            Request.Redefine = redefine;
            Request.Action = action;
        }

        private void SetAction(bool value, CadBlockObjectAction action)
        {
            if (!value)
            {
                return;
            }

            Request.ObjectAction = action;
            Raise(nameof(IsRetain));
            Raise(nameof(IsConvert));
            Raise(nameof(IsDelete));
        }

        /// <summary>
        /// The picture of the objects selected, drawn once: in a drawing of its own, a block made of copies of them about the
        /// base point, drawn as the Blocks palette draws a block. Only the objects selected are copied, with what they bring,
        /// so a drawing of 300 000 lines is not copied for a picture 44 pixels wide. The drawing itself is not touched.
        /// </summary>
        private ImageSource Selection()
        {
            if (Request.SpecifyObjectsOnScreen || _selectionDrawn)
            {
                return Request.SpecifyObjectsOnScreen ? null : _selection;
            }

            _selectionDrawn = true;
            IReadOnlyList<string> objects = Request.Objects ?? Array.Empty<string>();

            if (objects.Count == 0)
            {
                return null;
            }

            try
            {
                DxfDatabase drawing = Request.Document.Database;
                var copy = new DxfDatabase("AC1027");
                var entities = new List<DxfEntity>();

                foreach (string handle in objects)
                {
                    if (
                        drawing.TryGetObject(handle, out DxfDBObject found)
                        && found is DxfEntity entity
                        && !entity.IsErased
                    )
                    {
                        entities.Add(entity);
                    }
                }

                if (entities.Count == 0)
                {
                    return null;
                }

                // A name the drawing has no block of, for the copies of a block of its own called PREVIEW come along with them.
                string name = "PREVIEW";

                for (int i = 1; drawing.BlockTable.Has(name); i++)
                {
                    name = "PREVIEW" + i.ToString(CultureInfo.InvariantCulture);
                }

                var record = new DxfBlockTableRecord { Name = name, Origin = Request.BasePoint };
                copy.BlockTable.Add(record);
                CadCommands.TakeRecordsForPicture(copy, drawing);

                // Only the copies of the objects selected: an annotation a leader points to, or the boundary of a clipped
                // viewport, comes along with a copy into another drawing, which BLOCK leaves out.
                var kept = new HashSet<DxfEntity>(drawing.WblockCloneObjects(entities, record));

                foreach (DxfEntity brought in record.Where(e => !kept.Contains(e)).ToList())
                {
                    brought.Erase();
                }

                _selection = CadStylePreview.Block(copy, name, Request.Document.Fonts, 44, 44);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is FormatException
                )
            {
                GeometryHelperLog.Debug(
                    "BlockDefinitionViewModel: the objects selected were not drawn: " + exception.Message
                );
                _selection = null;
            }

            return _selection;
        }

        private void SetNumber(
            ref string field,
            string value,
            [System.Runtime.CompilerServices.CallerMemberName] string name = null
        )
        {
            if (Set(ref field, value ?? string.Empty, name))
            {
                Raise(nameof(CanOk));
            }
        }
    }

    /// <summary>
    /// AutoCAD's Blocks palette, which INSERT (I) shows, over the request its command hands the window: the blocks of the
    /// drawing, those inserted lately (Recent), or those of another drawing's file (Other drawing), each a tile drawn by the
    /// canvas's own renderer, filtered by the words typed; and the insertion options. Clicking a tile chooses it and starts its
    /// insertion, the palette staying open.
    /// </summary>
    public sealed partial class BlocksPaletteViewModel : ObservableObject
    {
        private readonly IReadOnlyList<string> _recent;
        private readonly List<BlockTileViewModel> _current;
        private List<BlockTileViewModel> _other = new List<BlockTileViewModel>();
        private IReadOnlyList<IReadOnlyList<BlockTileViewModel>> _rows;
        private BlockPictures _currentPictures;
        private BlockPictures _otherPictures;

        // The pictures of the tiles made since the palette was opened.
        private BlockPictures _madePictures;

        // not translated: the tab's identity, compared by its English
        private string _tab = "Current drawing";
        private string _filter = string.Empty;
        private string _otherFile;
        private CadDesignCenterDrawing _otherSource;
        private string _scale = "1";

        // not translated: the tab's identity, compared by its English
        private string _scaleKind = CadTexts.Get("ui.block.uniform-scale");
        private string _scaleX = "1";
        private string _scaleY = "1";
        private string _scaleZ = "1";
        private string _rotation = "0";

        /// <summary>Makes the palette over a request.</summary>
        /// <param name="request">The request of INSERT.</param>
        /// <param name="recent">The names of the blocks inserted lately, the latest first; null for none.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public BlocksPaletteViewModel(CadInsertRequest request, IReadOnlyList<string> recent)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            _recent = recent ?? Array.Empty<string>();
            BlockPictures pictures = _currentPictures = new BlockPictures(
                request.Document.Database,
                request.Document.Fonts,
                72,
                56
            );
            _current = CadBlocks
                .Named(request.Document.Database)
                .Select(b => new BlockTileViewModel(b.Name, b.Comments, pictures.Draw, pictures) { Record = b })
                .ToList();
            Tiles = new ObservableCollection<BlockTileViewModel>();
            Refill();

            // A file the request names already, as Browse… asked on the command line with FILEDIA 0 names it, is shown at once.
            if (request.FileName != null)
            {
                OpenOther(request.FileName);
            }
            else if (request.Source != null)
            {
                OpenOtherDrawing(request.Source);
            }
        }

        /// <summary>
        /// Gets the tiles of <see cref="Tiles"/> three to a row, as the palette lays them out, so that it makes only the rows
        /// seen: of 5 000 blocks, the first seven or so.
        /// </summary>
        public IReadOnlyList<IReadOnlyList<BlockTileViewModel>> Rows => _rows;

        /// <summary>Gets the request.</summary>
        public CadInsertRequest Request { get; }

        /// <summary>
        /// Gets whether the file of Browse… is asked on the command line, as with FILEDIA 0, rather than in the file dialog.
        /// </summary>
        public bool BrowsesOnCommandLine => !Request.FileDialogs;

        /// <summary>Gets the tabs: Current drawing, Recent, Favorites and Other drawing.</summary>
        public IReadOnlyList<string> Tabs { get; } =
            new[]
            {
                CadTexts.Get("ui.block.current-drawing"),
                CadTexts.Get("ui.block.recent"),
                CadTexts.Get("ui.block.favorites"),
                CadTexts.Get("ui.block.other-drawing"),
            };

        /// <summary>Gets or sets the tab shown.</summary>
        public string Tab
        {
            get => _tab;
            set
            {
                if (Set(ref _tab, value ?? Tabs[0]))
                {
                    // The favorites are read again each time the tab is come to: a file may have changed or gone.
                    _favoriteTiles = null;
                    Raise(nameof(IsOtherDrawing));
                    Refill();
                }
            }
        }

        /// <summary>Gets whether the Other drawing tab is shown, with its Browse… button.</summary>
        public bool IsOtherDrawing => _tab == "Other drawing";

        /// <summary>Gets or sets the words the tiles are filtered by, letters of either case alike.</summary>
        public string Filter
        {
            get => _filter;
            set
            {
                if (Set(ref _filter, value ?? string.Empty))
                {
                    Refill();
                }
            }
        }

        /// <summary>Gets the tiles shown.</summary>
        public ObservableCollection<BlockTileViewModel> Tiles { get; }

        /// <summary>Gets the line above the tiles: the drawing's name and how many blocks it has, "plan-level2.dxf · 8 blocks".</summary>
        public string SourceText
        {
            get
            {
                if (IsFavorites)
                {
                    return FavoritesText();
                }

                string file = IsOtherDrawing
                    ? (
                        _otherSource != null ? _otherSource.Name
                        : _otherFile == null ? CadTexts.Get("ui.block.no-drawing-chosen-browse-picks-one")
                        : Path.GetFileName(_otherFile)
                    )
                    : Path.GetFileName(Request.Document.FileName ?? string.Empty);
                int count =
                    IsOtherDrawing ? _other.Count
                    : _tab == "Recent" ? Tiles.Count
                    : _current.Count;
                return CadTexts.Plural("ui.block.blocks", count, file, count.ToString(CultureInfo.InvariantCulture));
            }
        }

        /// <summary>Gets the DWG or DXF file of the Other drawing tab; null before one is chosen.</summary>
        public string OtherFile => _otherFile;

        /// <summary>Lists the blocks of another drawing's file on the Other drawing tab, the whole file first as a block of its name.</summary>
        /// <param name="path">The path of the DWG or DXF file.</param>
        /// <returns>False, nothing changed, where the file cannot be read.</returns>
        public bool OpenOther(string path)
        {
            DxfDatabase other = ReadDrawing(path);

            if (other == null)
            {
                return false;
            }

            _otherFile = path;
            _otherSource = null;
            _otherPictures?.Stop();
            BlockPictures pictures = _otherPictures = new BlockPictures(other, Request.Document.Fonts, 72, 56);
            _other = new List<BlockTileViewModel>
            {
                new BlockTileViewModel(string.Empty, CadTexts.Get("ui.block.the-whole-drawing-as-one-block"), n =>
                    null
                ),
            };
            _other.AddRange(
                CadBlocks.Named(other).Select(b => new BlockTileViewModel(b.Name, b.Comments, pictures.Draw, pictures))
            );
            // not translated: the tab's identity, compared by its English
            Tab = "Other drawing";
            Refill();
            return true;
        }

        private static DxfDatabase ReadDrawing(string path)
        {
            try
            {
                return CadDrawingFile.Open(path);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is FormatException
                    || exception is InvalidDataException
                )
            {
                GeometryHelperLog.Warn("BlocksPaletteViewModel: the drawing " + path + " was not read.", exception);
                return null;
            }
        }

        /// <summary>
        /// Lists the blocks of a drawing open in memory and not saved on the Other drawing tab, as DesignCenter's Insert Block… of
        /// such a drawing shows them: the block chosen is copied into the drawing by INSERT, not before.
        /// </summary>
        private void OpenOtherDrawing(CadDesignCenterDrawing source)
        {
            _otherFile = null;
            _otherSource = source;
            _otherPictures?.Stop();
            BlockPictures pictures = _otherPictures = new BlockPictures(
                source.Database,
                Request.Document.Fonts,
                72,
                56
            );
            _other = CadBlocks
                .Named(source.Database)
                .Select(b => new BlockTileViewModel(b.Name, b.Comments, pictures.Draw, pictures))
                .ToList();
            // not translated: the tab's identity, compared by its English
            Tab = "Other drawing";
            Refill();
        }

        /// <summary>
        /// Carries over what the palette open shows as it takes this model: the filter, the insertion options, the tab unless
        /// one was asked for, and the other drawing's blocks unless the request names a drawing of its own.
        /// </summary>
        /// <param name="previous">The model the palette showed.</param>
        internal void TakeOver(BlocksPaletteViewModel previous)
        {
            string asked = _tab;
            Filter = previous._filter;
            ScaleKind = previous._scaleKind;
            Scale = previous._scale;
            ScaleX = previous._scaleX;
            ScaleY = previous._scaleY;
            ScaleZ = previous._scaleZ;
            Rotation = previous._rotation;
            SpecifyPointOnScreen = previous.SpecifyPointOnScreen;
            SpecifyScaleOnScreen = previous.SpecifyScaleOnScreen;
            SpecifyRotationOnScreen = previous.SpecifyRotationOnScreen;
            Repeat = previous.Repeat;
            Explode = previous.Explode;

            if (Request.FileName == null && Request.Source == null)
            {
                // The other drawing is not read again; its pictures go on being drawn for this model.
                _otherFile = previous._otherFile;
                _otherSource = previous._otherSource;
                _other = previous._other;
                _otherPictures = previous._otherPictures;
                previous._otherPictures = null;
            }

            _favorites = previous._favorites;
            _favoriteFolder = previous._favoriteFolder;
            Tab = asked != Tabs[0] ? asked : previous._tab;
            Refill();
        }

        /// <summary>Gets whether a change of the drawing may have left the tiles behind: a table changed, or a block added or drawn again.</summary>
        /// <param name="change">The change of the request's drawing.</param>
        internal static bool Touches(CadDocumentChangedEventArgs change) =>
            change.TablesChanged
            || change.Records?.Any(r => r.AddsBlock || r.RedrawsUsersOfBlock || r.RedefinesBlock) == true;

        /// <summary>
        /// Whether an edit changes how a tile made before is drawn: a block defined again or its objects changed, or a table
        /// written that drawn things read, as a layer's colour or a text style's font. A layer or a block added under a new
        /// name, a draw order and a layout change none.
        /// </summary>
        internal static bool Redraws(CadEditRecord record) =>
            record.RedrawsUsersOfBlock
            || record.RedefinesBlock
            || (
                record.Kind == CadEditRecordKind.TableChanged
                && !record.AddsBlock
                && !record.AddsLayer
                && !record.DrawsNothing
                && !record.ReordersSpace
                && !record.ChangesLayouts
                // Written under its own name, as a linetype loaded again, which a block that no display has drawn may draw in.
                && (!record.ForgetsNames || (record.OldValue != null && record.OldValue == record.NewValue))
                // Something new under a name, as a block or a style loaded, which nothing drawn before reads.
                && (record.OldValue != null || record.NewValue == null || record.IsLayerLook || record.Redrawn != null)
            );

        /// <summary>
        /// Lists the blocks of the drawing again, keeping the tile and the picture of each block that has the record and the
        /// name it was listed with. Every tile is made again where a block was defined again, as the blocks that place it
        /// are drawn anew with it, or a layer or a style they are drawn by was changed. A tile made is drawn from a copy of its block alone.
        /// </summary>
        /// <param name="redefined">Whether a block of the drawing was defined again.</param>
        internal void Refresh(bool redefined)
        {
            var kept = new Dictionary<DxfBlockTableRecord, BlockTileViewModel>();

            if (redefined)
            {
                _currentPictures.Stop();
                _madePictures?.Stop();
                _madePictures = null;
            }
            else
            {
                foreach (BlockTileViewModel tile in _current)
                {
                    kept[tile.Record] = tile;
                }
            }

            if (_madePictures != null && !_madePictures.IsOf(Request.Document.Database))
            {
                _madePictures.Stop();
                _madePictures = null;
            }

            BlockPictures pictures = _madePictures
                ?? (
                    _madePictures = BlockPictures.BlockByBlock(
                        Request.Document.Database,
                        Request.Document.Fonts,
                        72,
                        56
                    )
                );
            List<BlockTileViewModel> now = CadBlocks
                .Named(Request.Document.Database)
                .Select(b =>
                    kept.TryGetValue(b, out BlockTileViewModel tile)
                    && tile.Name == b.Name
                    && tile.Description == (b.Comments ?? string.Empty)
                        ? tile
                        : new BlockTileViewModel(b.Name, b.Comments, pictures.Draw, pictures) { Record = b }
                )
                .ToList();

            if (now.SequenceEqual(_current))
            {
                return;
            }

            foreach (BlockTileViewModel gone in _current.Except(now))
            {
                gone.Drop();
            }

            _current.Clear();
            _current.AddRange(now);
            Refill();
        }

        /// <summary>Lists the Recent tab again, after a block of the palette was inserted.</summary>
        internal void RefreshRecent()
        {
            if (_tab == "Recent")
            {
                Refill();
            }
        }

        /// <summary>Stops the pictures of the tiles that are asked for and not yet drawn, as the palette closes: the queue's thread draws no more of them.</summary>
        internal void StopDrawing()
        {
            _currentPictures?.Stop();
            _madePictures?.Stop();
            _otherPictures?.Stop();

            foreach (FavoriteSource source in _favoriteSources.Values)
            {
                source.Pictures.Stop();
            }
        }

        /// <summary>Gets or sets whether the insertion point is asked on the canvas.</summary>
        public bool SpecifyPointOnScreen
        {
            get => Request.SpecifyPointOnScreen;
            set
            {
                Request.SpecifyPointOnScreen = value;
                Raise(nameof(SpecifyPointOnScreen));
            }
        }

        /// <summary>Gets or sets whether the scale is asked on the command line.</summary>
        public bool SpecifyScaleOnScreen
        {
            get => Request.SpecifyScaleOnScreen;
            set
            {
                Request.SpecifyScaleOnScreen = value;
                Raise(nameof(SpecifyScaleOnScreen));
            }
        }

        /// <summary>Gets or sets the uniform scale, as typed.</summary>
        public string Scale
        {
            get => _scale;
            set => Set(ref _scale, value ?? string.Empty);
        }

        /// <summary>Gets the kinds of scale, as AutoCAD 2021's Blocks palette lists them: Uniform Scale, one box, and Scale, a box each for X, Y and Z.</summary>
        public IReadOnlyList<string> ScaleKinds { get; } =
            new[] { CadTexts.Get("ui.block.uniform-scale"), CadTexts.Get("ui.block.scale") };

        /// <summary>Gets or sets the kind of scale; Uniform Scale until set. An unknown name is taken as Uniform Scale.</summary>
        public string ScaleKind
        {
            get => _scaleKind;
            set
            {
                string kind = value == ScaleKinds[1] ? ScaleKinds[1] : ScaleKinds[0];

                if (Set(ref _scaleKind, kind))
                {
                    Raise(nameof(IsScaleSeparate));
                    Raise(nameof(IsScaleUniform));
                }
            }
        }

        /// <summary>Gets whether the scale is given as three boxes, X, Y and Z (the kind Scale).</summary>
        public bool IsScaleSeparate => _scaleKind == ScaleKinds[1];

        /// <summary>Gets whether the scale is given as one box (the kind Uniform Scale).</summary>
        public bool IsScaleUniform => !IsScaleSeparate;

        /// <summary>Gets or sets the scale along X, as typed, where the kind is Scale.</summary>
        public string ScaleX
        {
            get => _scaleX;
            set => Set(ref _scaleX, value ?? string.Empty);
        }

        /// <summary>Gets or sets the scale along Y, as typed, where the kind is Scale.</summary>
        public string ScaleY
        {
            get => _scaleY;
            set => Set(ref _scaleY, value ?? string.Empty);
        }

        /// <summary>Gets or sets the scale along Z, as typed, where the kind is Scale.</summary>
        public string ScaleZ
        {
            get => _scaleZ;
            set => Set(ref _scaleZ, value ?? string.Empty);
        }

        /// <summary>Gets or sets whether the rotation is asked on the command line.</summary>
        public bool SpecifyRotationOnScreen
        {
            get => Request.SpecifyRotationOnScreen;
            set
            {
                Request.SpecifyRotationOnScreen = value;
                Raise(nameof(SpecifyRotationOnScreen));
            }
        }

        /// <summary>Gets or sets the rotation in degrees, as typed.</summary>
        public string Rotation
        {
            get => _rotation;
            set => Set(ref _rotation, value ?? string.Empty);
        }

        /// <summary>Gets or sets whether the block is placed again and again until Enter.</summary>
        public bool Repeat
        {
            get => Request.Repeat;
            set
            {
                Request.Repeat = value;
                Raise(nameof(Repeat));
            }
        }

        /// <summary>Gets or sets whether the INSERT is exploded once placed.</summary>
        public bool Explode
        {
            get => Request.Explode;
            set
            {
                Request.Explode = value;
                Raise(nameof(Explode));
            }
        }

        /// <summary>
        /// Chooses a tile: the request given its block, the scale (the one box, or X, Y and Z, by the kind) and rotation typed, and
        /// OK. A tile of a folder lists its drawings and one of a drawing opens it, nothing to insert. False where a number does not read or a scale is nought, a scale asked on the command line excepted (its
        /// boxes are not used, the request then holding 1, 1, 1 where they do not read).
        /// </summary>
        /// <param name="tile">The tile.</param>
        /// <returns>Whether the request is ready to be inserted.</returns>
        public bool Choose(BlockTileViewModel tile)
        {
            double x = 1.0;
            double y = 1.0;
            double z = 1.0;

            if (tile == null || Entered(tile) || tile.IsMissing || !BlockNumbers.TryRead(_rotation, out double degrees))
            {
                return false;
            }

            bool read;

            if (IsScaleSeparate)
            {
                read =
                    BlockNumbers.TryRead(_scaleX, out x)
                    && BlockNumbers.TryRead(_scaleY, out y)
                    && BlockNumbers.TryRead(_scaleZ, out z)
                    && x != 0.0
                    && y != 0.0
                    && z != 0.0;
            }
            else
            {
                read = BlockNumbers.TryRead(_scale, out x) && x != 0.0;
                y = z = x;
            }

            // Where the scale is asked on the command line the boxes are not used, so a word or a nought in them is no fault.
            if (!read)
            {
                if (!Request.SpecifyScaleOnScreen)
                {
                    return false;
                }

                x = y = z = 1.0;
            }

            foreach (BlockTileViewModel other in Tiles)
            {
                other.IsSelected = other == tile;
            }

            Request.Name = tile.Name;
            Request.FileName =
                IsOtherDrawing ? _otherFile
                : IsFavorites && !IsOwnFile(tile.Path) ? tile.Path
                : null;
            Request.Source = IsOtherDrawing ? _otherSource : null;
            Request.Scale = new GeoVector3(x, y, z);
            Request.Rotation = degrees * Math.PI / 180.0;
            Request.Action = CadDialogAction.Ok;
            return true;
        }

        private void Refill()
        {
            IEnumerable<BlockTileViewModel> source;

            if (IsOtherDrawing)
            {
                source = _other;
            }
            else if (IsFavorites)
            {
                source = _favoriteFolder == null ? FavoriteTiles() : DrawingTiles(_favoriteFolder);
            }
            else if (_tab == "Recent")
            {
                source = _recent
                    .Select(n =>
                        _current.FirstOrDefault(t => string.Equals(t.Name, n, StringComparison.OrdinalIgnoreCase))
                    )
                    .Where(t => t != null);
            }
            else
            {
                source = _current;
            }

            Tiles.Clear();

            foreach (BlockTileViewModel tile in source)
            {
                if (
                    _filter.Length == 0
                    || (tile.Name.Length == 0 ? "whole drawing" : tile.Name).IndexOf(
                        _filter,
                        StringComparison.OrdinalIgnoreCase
                    ) >= 0
                )
                {
                    Tiles.Add(tile);
                }
            }

            Star(Tiles);
            var rows = new List<BlockTileRow>();
            string group = null;

            foreach (BlockTileViewModel tile in Tiles)
            {
                string heading =
                    !IsFavorites || _favoriteFolder != null ? null
                    : tile.Kind == BlockTileKind.Folder ? CadTexts.Get("ui.block.folders")
                    : CadTexts.Get("ui.block.blocks-2");

                if (rows.Count == 0 || rows[rows.Count - 1].Count == 3 || heading != group)
                {
                    rows.Add(new BlockTileRow { Heading = heading == group ? null : heading });
                    group = heading;
                }

                rows[rows.Count - 1].Add(tile);
            }

            _rows = rows;
            Raise(nameof(Rows));
            Raise(nameof(SourceText));
            RaiseFavorites();
        }
    }

    /// <summary>
    /// AutoCAD's Write Block dialog, which WBLOCK (W) shows, over the request its command hands the window: the source (a
    /// block, the whole drawing or objects), the base point and objects, and the file written with its unit.
    /// </summary>
    public sealed class WriteBlockViewModel : ObservableObject
    {
        private string _x;
        private string _y;
        private string _z;
        private ShownNumber _shownX;
        private ShownNumber _shownY;
        private ShownNumber _shownZ;
        private string _unit;

        /// <summary>Makes the dialog over a request.</summary>
        /// <param name="request">The request of WBLOCK.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public WriteBlockViewModel(CadWriteBlockRequest request)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            Blocks = CadBlocks.Named(request.Document.Database).Select(b => b.Name).ToList();
            _x = BlockNumbers.Text(request.BasePoint.X);
            _y = BlockNumbers.Text(request.BasePoint.Y);
            _z = BlockNumbers.Text(request.BasePoint.Z);
            _shownX = new ShownNumber(_x, request.BasePoint.X);
            _shownY = new ShownNumber(_y, request.BasePoint.Y);
            _shownZ = new ShownNumber(_z, request.BasePoint.Z);
            _unit = BlockNumbers.UnitName(request.Units);

            if (string.IsNullOrEmpty(request.BlockName) && Blocks.Count > 0)
            {
                request.BlockName = Blocks[0];
            }

            if (string.IsNullOrEmpty(request.FileName))
            {
                string folder = Path.GetDirectoryName(request.Document.FileName ?? string.Empty);
                request.FileName = Path.Combine(
                    string.IsNullOrEmpty(folder)
                        ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                        : folder,
                    "new block.dwg"
                );
            }
        }

        /// <summary>Gets the request.</summary>
        public CadWriteBlockRequest Request { get; }

        /// <summary>
        /// Gets whether the file box's Browse… closes the dialog for the file to be asked on the command line, as with FILEDIA 0,
        /// rather than showing the file dialog: the window then closes it with <see cref="CadDialogAction.Browse"/>.
        /// </summary>
        public bool BrowsesOnCommandLine => !Request.FileDialogs;

        /// <summary>Gets the blocks of the drawing the Block box offers.</summary>
        public IReadOnlyList<string> Blocks { get; }

        /// <summary>Gets or sets whether a block is written.</summary>
        public bool IsBlock
        {
            get => Request.Source == CadWriteBlockSource.Block;
            set => SetSource(value, CadWriteBlockSource.Block);
        }

        /// <summary>Gets or sets whether the whole drawing is written.</summary>
        public bool IsEntireDrawing
        {
            get => Request.Source == CadWriteBlockSource.EntireDrawing;
            set => SetSource(value, CadWriteBlockSource.EntireDrawing);
        }

        /// <summary>Gets or sets whether objects are written, the base point and objects then enabled.</summary>
        public bool IsObjects
        {
            get => Request.Source == CadWriteBlockSource.Objects;
            set => SetSource(value, CadWriteBlockSource.Objects);
        }

        /// <summary>Gets or sets the block written.</summary>
        public string BlockName
        {
            get => Request.BlockName;
            set
            {
                Request.BlockName = value ?? string.Empty;
                Raise(nameof(BlockName));
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets or sets X of the base point, as typed.</summary>
        public string BaseX
        {
            get => _x;
            set => SetText(ref _x, value);
        }

        /// <summary>Gets or sets Y of the base point, as typed.</summary>
        public string BaseY
        {
            get => _y;
            set => SetText(ref _y, value);
        }

        /// <summary>Gets or sets Z of the base point, as typed.</summary>
        public string BaseZ
        {
            get => _z;
            set => SetText(ref _z, value);
        }

        /// <summary>Gets or sets whether the objects stay as they are.</summary>
        public bool IsRetain
        {
            get => Request.ObjectAction == CadBlockObjectAction.Retain;
            set => SetAction(value, CadBlockObjectAction.Retain);
        }

        /// <summary>Gets or sets whether the objects become an INSERT of a block of the file's name.</summary>
        public bool IsConvert
        {
            get => Request.ObjectAction == CadBlockObjectAction.ConvertToBlock;
            set => SetAction(value, CadBlockObjectAction.ConvertToBlock);
        }

        /// <summary>Gets or sets whether the objects are erased from the drawing.</summary>
        public bool IsDelete
        {
            get => Request.ObjectAction == CadBlockObjectAction.Delete;
            set => SetAction(value, CadBlockObjectAction.Delete);
        }

        /// <summary>Gets what the objects are: "3 objects selected" or "No objects selected".</summary>
        public string ObjectsText
        {
            get
            {
                int count = Request.Objects?.Count ?? 0;
                return count == 0
                    ? CadTexts.Get("ui.block.no-objects-selected")
                    : CadTexts.Plural("ui.block.objects-selected", count);
            }
        }

        /// <summary>Gets whether objects are given, the dot green; amber where none are.</summary>
        public bool HasObjects => (Request.Objects?.Count ?? 0) > 0;

        /// <summary>Gets or sets the path of the file written.</summary>
        public string FileName
        {
            get => Request.FileName;
            set
            {
                Request.FileName = value ?? string.Empty;
                Raise(nameof(FileName));
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets the units the Insert units box offers.</summary>
        public IReadOnlyList<string> Units { get; } = BlockNumbers.Units.Select(BlockNumbers.UnitName).ToList();

        /// <summary>Gets or sets the unit of the new drawing, by its name.</summary>
        public string Unit
        {
            get => _unit;
            set => Set(ref _unit, value);
        }

        /// <summary>Gets whether OK may be pressed: a file named, objects given where they are written, the base point read.</summary>
        public bool CanOk =>
            !string.IsNullOrWhiteSpace(Request.FileName)
            && (
                Request.Source != CadWriteBlockSource.Objects
                || (
                    HasObjects
                    && BlockNumbers.TryRead(_x, out _)
                    && BlockNumbers.TryRead(_y, out _)
                    && BlockNumbers.TryRead(_z, out _)
                )
            )
            && (Request.Source != CadWriteBlockSource.Block || !string.IsNullOrEmpty(Request.BlockName));

        /// <summary>Closes the dialog with an action, the values written into the request.</summary>
        /// <param name="action">OK, Cancel, Pick point or Select objects.</param>
        public void Close(CadDialogAction action)
        {
            if (
                BlockNumbers.TryRead(_x, _shownX, out double x)
                && BlockNumbers.TryRead(_y, _shownY, out double y)
                && BlockNumbers.TryRead(_z, _shownZ, out double z)
            )
            {
                Request.BasePoint = new GeoPoint3(x, y, z);
            }

            Request.Units = BlockNumbers.Unit(_unit);
            Request.Action = action;
        }

        private void SetSource(bool value, CadWriteBlockSource source)
        {
            if (!value)
            {
                return;
            }

            Request.Source = source;
            Raise(nameof(IsBlock));
            Raise(nameof(IsEntireDrawing));
            Raise(nameof(IsObjects));
            Raise(nameof(CanOk));
        }

        private void SetAction(bool value, CadBlockObjectAction action)
        {
            if (!value)
            {
                return;
            }

            Request.ObjectAction = action;
            Raise(nameof(IsRetain));
            Raise(nameof(IsConvert));
            Raise(nameof(IsDelete));
        }

        private void SetText(
            ref string field,
            string value,
            [System.Runtime.CompilerServices.CallerMemberName] string name = null
        )
        {
            if (Set(ref field, value ?? string.Empty, name))
            {
                Raise(nameof(CanOk));
            }
        }
    }

    /// <summary>
    /// AutoCAD's Attribute Definition dialog, which ATTDEF (ATT) shows, over the request its command hands the window: the
    /// modes, the tag, prompt and default, the insertion point and the text settings.
    /// </summary>
    public sealed class AttributeDefinitionViewModel : ObservableObject
    {
        private string _height;
        private string _rotation;
        private string _x;
        private string _y;
        private string _z;
        private readonly ShownNumber _shownHeight;
        private readonly ShownNumber _shownRotation;
        private readonly ShownNumber _shownX;
        private readonly ShownNumber _shownY;
        private readonly ShownNumber _shownZ;

        /// <summary>Makes the dialog over a request.</summary>
        /// <param name="request">The request of ATTDEF.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public AttributeDefinitionViewModel(CadAttributeDefinitionRequest request)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            _height = BlockNumbers.Plain(request.Height);
            _rotation = BlockNumbers.Plain(request.Rotation * 180.0 / Math.PI);
            _x = BlockNumbers.Text(request.Point.X);
            _y = BlockNumbers.Text(request.Point.Y);
            _z = BlockNumbers.Text(request.Point.Z);
            _shownHeight = new ShownNumber(_height, request.Height);
            _shownRotation = new ShownNumber(_rotation, request.Rotation);
            _shownX = new ShownNumber(_x, request.Point.X);
            _shownY = new ShownNumber(_y, request.Point.Y);
            _shownZ = new ShownNumber(_z, request.Point.Z);
            Styles = request
                .Document.Database.TextStyleTable.Where(s => !s.IsDependent)
                .Select(s => s.Name)
                .Where(n => n.Length > 0)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// Gets or sets how the dialog asks for a field: the Field dialog, then the field in its markers, or null where it was
        /// cancelled. The % button puts it in the box; with none set the button is grey.
        /// </summary>
        public Func<string> AskField { get; set; }

        /// <summary>Gets whether the % button (Insert field) can be used: the window shows a Field dialog.</summary>
        public bool CanInsertField => AskField != null;

        /// <summary>Gets the request.</summary>
        public CadAttributeDefinitionRequest Request { get; }

        /// <summary>Gets or sets Invisible.</summary>
        public bool Invisible
        {
            get => Request.Invisible;
            set
            {
                Request.Invisible = value;
                Raise(nameof(Invisible));
            }
        }

        /// <summary>Gets or sets Constant.</summary>
        public bool Constant
        {
            get => Request.Constant;
            set
            {
                Request.Constant = value;
                Raise(nameof(Constant));
            }
        }

        /// <summary>Gets or sets Verify.</summary>
        public bool Verify
        {
            get => Request.Verify;
            set
            {
                Request.Verify = value;
                Raise(nameof(Verify));
            }
        }

        /// <summary>Gets or sets Preset.</summary>
        public bool Preset
        {
            get => Request.Preset;
            set
            {
                Request.Preset = value;
                Raise(nameof(Preset));
            }
        }

        /// <summary>Gets or sets Lock position.</summary>
        public bool LockPosition
        {
            get => Request.LockPosition;
            set
            {
                Request.LockPosition = value;
                Raise(nameof(LockPosition));
            }
        }

        /// <summary>Gets or sets Multiple lines.</summary>
        public bool MultipleLines
        {
            get => Request.MultipleLines;
            set
            {
                Request.MultipleLines = value;
                Raise(nameof(MultipleLines));
            }
        }

        /// <summary>Gets or sets the tag.</summary>
        public string Tag
        {
            get => Request.Tag;
            set
            {
                Request.Tag = value ?? string.Empty;
                Raise(nameof(Tag));
                Raise(nameof(CanOk));
                Raise(nameof(Note));
            }
        }

        /// <summary>Gets or sets the prompt.</summary>
        public string Prompt
        {
            get => Request.Prompt;
            set
            {
                Request.Prompt = value ?? string.Empty;
                Raise(nameof(Prompt));
                Raise(nameof(Note));
            }
        }

        /// <summary>Gets or sets the default value.</summary>
        public string Default
        {
            get => Request.Default;
            set
            {
                Request.Default = value ?? string.Empty;
                Raise(nameof(Default));
                Raise(nameof(Note));
            }
        }

        /// <summary>Gets or sets whether the insertion point is asked after OK, the boxes then disabled.</summary>
        public bool SpecifyOnScreen
        {
            get => Request.SpecifyOnScreen;
            set
            {
                Request.SpecifyOnScreen = value;
                Raise(nameof(SpecifyOnScreen));
                Raise(nameof(IsPointTyped));
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets whether the insertion point is typed here.</summary>
        public bool IsPointTyped => !Request.SpecifyOnScreen;

        /// <summary>Gets or sets X of the insertion point, as typed.</summary>
        public string X
        {
            get => _x;
            set
            {
                Set(ref _x, value ?? string.Empty);
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets or sets Y of the insertion point, as typed.</summary>
        public string Y
        {
            get => _y;
            set
            {
                Set(ref _y, value ?? string.Empty);
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets or sets Z of the insertion point, as typed.</summary>
        public string Z
        {
            get => _z;
            set
            {
                Set(ref _z, value ?? string.Empty);
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets the justifications the box offers, by AutoCAD's names: Left, Center, Right, Middle, Top left and the rest.</summary>
        public IReadOnlyList<string> Justifications { get; } = JustificationNames.All;

        /// <summary>Gets or sets the justification, by its name.</summary>
        public string Justification
        {
            get => JustificationNames.Of(Request.Justification);
            set
            {
                Request.Justification = JustificationNames.From(value);
                Raise(nameof(Justification));
            }
        }

        /// <summary>Gets the text styles of the drawing.</summary>
        public IReadOnlyList<string> Styles { get; }

        /// <summary>Gets or sets the text style; Standard where none is given.</summary>
        public string TextStyle
        {
            get => Request.TextStyle ?? "Standard";
            set
            {
                Request.TextStyle = value;
                Raise(nameof(TextStyle));
            }
        }

        /// <summary>Gets or sets the text height, as typed.</summary>
        public string Height
        {
            get => _height;
            set
            {
                Set(ref _height, value ?? string.Empty);
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets or sets the rotation in degrees, as typed.</summary>
        public string Rotation
        {
            get => _rotation;
            set
            {
                Set(ref _rotation, value ?? string.Empty);
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets what OK then does, as the board's note says.</summary>
        public string Note =>
            CadTexts.Format(
                "ui.block.ok-asks-for-the-start-point",
                (string.IsNullOrEmpty(Request.Tag) ? "TAG" : Request.Tag.ToUpperInvariant()),
                (string.IsNullOrEmpty(Request.Prompt) ? Request.Tag : Request.Prompt),
                Request.Default
            );

        /// <summary>Gets whether OK may be pressed: a tag of one word, a height above nought and the numbers read.</summary>
        public bool CanOk =>
            CadBlocks.IsTag((Request.Tag ?? string.Empty).Trim())
            && BlockNumbers.TryRead(_height, out double h)
            && h > 0.0
            && BlockNumbers.TryRead(_rotation, out _)
            && (
                Request.SpecifyOnScreen
                || (
                    BlockNumbers.TryRead(_x, out _)
                    && BlockNumbers.TryRead(_y, out _)
                    && BlockNumbers.TryRead(_z, out _)
                )
            );

        /// <summary>Closes the dialog with an action, the values written into the request.</summary>
        /// <param name="action">OK, Cancel, or the height or rotation to pick.</param>
        public void Close(CadDialogAction action)
        {
            if (BlockNumbers.TryRead(_height, _shownHeight, out double h) && h > 0.0)
            {
                Request.Height = h;
            }

            if (_rotation == _shownRotation.Text)
            {
                Request.Rotation = _shownRotation.Value;
            }
            else if (BlockNumbers.TryRead(_rotation, out double degrees))
            {
                Request.Rotation = degrees * Math.PI / 180.0;
            }

            if (
                BlockNumbers.TryRead(_x, _shownX, out double x)
                && BlockNumbers.TryRead(_y, _shownY, out double y)
                && BlockNumbers.TryRead(_z, _shownZ, out double z)
            )
            {
                Request.Point = new GeoPoint3(x, y, z);
            }

            Request.Action = action;
        }
    }

    /// <summary>
    /// AutoCAD's Edit Attribute Definition dialog, which TEXTEDIT and a double click show for an attribute definition, over the
    /// request the command hands the window: the tag, prompt and default.
    /// </summary>
    public sealed class EditAttributeDefinitionViewModel : ObservableObject
    {
        private readonly string _read;

        /// <summary>Makes the dialog over a request.</summary>
        /// <param name="request">The request of TEXTEDIT.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public EditAttributeDefinitionViewModel(CadAttributeDefinitionEditRequest request)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            _read = request.Tag;
        }

        /// <summary>Gets the request.</summary>
        public CadAttributeDefinitionEditRequest Request { get; }

        /// <summary>Gets or sets what the % button (Insert field) asks: the Field dialog, the field in its markers or null.</summary>
        public Func<string> AskField { get; set; }

        /// <summary>Gets whether the % button may be pressed: there is a Field dialog, and the attribute is of one line.</summary>
        public bool CanInsertField => AskField != null && !Request.MultipleLines;

        /// <summary>Gets or sets the tag.</summary>
        public string Tag
        {
            get => Request.Tag;
            set
            {
                Request.Tag = value ?? string.Empty;
                Raise(nameof(Tag));
                Raise(nameof(CanOk));
            }
        }

        /// <summary>Gets or sets the prompt.</summary>
        public string Prompt
        {
            get => Request.Prompt;
            set
            {
                Request.Prompt = value ?? string.Empty;
                Raise(nameof(Prompt));
            }
        }

        /// <summary>Gets or sets the default value.</summary>
        public string Default
        {
            get => Request.Default;
            set
            {
                Request.Default = value ?? string.Empty;
                Raise(nameof(Default));
            }
        }

        /// <summary>
        /// Gets whether OK may be pressed: a tag of one word, as ATTDEF takes it, or the tag left as it was read, so that the
        /// prompt and default of a definition read with no tag, or one with a space, can still be changed.
        /// </summary>
        public bool CanOk =>
            string.Equals(Request.Tag, _read, StringComparison.Ordinal)
            || CadBlocks.IsTag((Request.Tag ?? string.Empty).Trim());

        /// <summary>Closes the dialog with an action.</summary>
        /// <param name="action">OK or Cancel.</param>
        public void Close(CadDialogAction action) => Request.Action = action;
    }

    /// <summary>The justifications of a text as the dialogs name them, AutoCAD's words.</summary>
    internal static class JustificationNames
    {
        private static readonly KeyValuePair<string, DxfAttachmentPoint>[] Names =
        {
            new KeyValuePair<string, DxfAttachmentPoint>(CadTexts.Get("ui.block.left"), DxfAttachmentPoint.BaseLeft),
            new KeyValuePair<string, DxfAttachmentPoint>(
                CadTexts.Get("ui.block.center"),
                DxfAttachmentPoint.BaseCenter
            ),
            new KeyValuePair<string, DxfAttachmentPoint>(CadTexts.Get("ui.block.right"), DxfAttachmentPoint.BaseRight),
            new KeyValuePair<string, DxfAttachmentPoint>(CadTexts.Get("ui.block.middle"), DxfAttachmentPoint.BaseMid),
            new KeyValuePair<string, DxfAttachmentPoint>(CadTexts.Get("ui.block.top-left"), DxfAttachmentPoint.TopLeft),
            new KeyValuePair<string, DxfAttachmentPoint>(
                CadTexts.Get("ui.block.top-center"),
                DxfAttachmentPoint.TopCenter
            ),
            new KeyValuePair<string, DxfAttachmentPoint>(
                CadTexts.Get("ui.block.top-right"),
                DxfAttachmentPoint.TopRight
            ),
            new KeyValuePair<string, DxfAttachmentPoint>(
                CadTexts.Get("ui.block.middle-left"),
                DxfAttachmentPoint.MiddleLeft
            ),
            new KeyValuePair<string, DxfAttachmentPoint>(
                CadTexts.Get("ui.block.middle-center"),
                DxfAttachmentPoint.MiddleCenter
            ),
            new KeyValuePair<string, DxfAttachmentPoint>(
                CadTexts.Get("ui.block.middle-right"),
                DxfAttachmentPoint.MiddleRight
            ),
            new KeyValuePair<string, DxfAttachmentPoint>(
                CadTexts.Get("ui.block.bottom-left"),
                DxfAttachmentPoint.BottomLeft
            ),
            new KeyValuePair<string, DxfAttachmentPoint>(
                CadTexts.Get("ui.block.bottom-center"),
                DxfAttachmentPoint.BottomCenter
            ),
            new KeyValuePair<string, DxfAttachmentPoint>(
                CadTexts.Get("ui.block.bottom-right"),
                DxfAttachmentPoint.BottomRight
            ),
        };

        internal static IReadOnlyList<string> All { get; } = Names.Select(n => n.Key).ToList();

        internal static string Of(DxfAttachmentPoint point) =>
            Names.FirstOrDefault(n => n.Value == point).Key ?? point.ToString();

        internal static DxfAttachmentPoint From(string name) =>
            Names.FirstOrDefault(n => n.Key == name).Key == null
                ? DxfAttachmentPoint.BaseLeft
                : Names.First(n => n.Key == name).Value;
    }

    /// <summary>One attribute of the Enhanced Attribute Editor's list: its tag, prompt and value, and its text options and properties as typed.</summary>
    public sealed class AttributeRowViewModel : ObservableObject
    {
        private string _height;
        private readonly string _firstHeight;
        private string _rotation;
        private string _width;
        private string _oblique;

        internal AttributeRowViewModel(CadAttributeRow row)
        {
            Row = row;
            _height = BlockNumbers.Plain(row.Height);
            _firstHeight = _height;
            _rotation = BlockNumbers.Plain(row.Rotation * 180.0 / Math.PI);
            _width = BlockNumbers.Plain(row.WidthFactor);
            _oblique = BlockNumbers.Plain(row.Oblique * 180.0 / Math.PI);
        }

        /// <summary>Gets the row of the request.</summary>
        public CadAttributeRow Row { get; }

        /// <summary>Gets the tag.</summary>
        public string Tag => Row.Tag;

        /// <summary>Gets the prompt.</summary>
        public string Prompt => Row.Prompt;

        /// <summary>Gets or sets the value.</summary>
        public string Value
        {
            get => Row.Value;
            set
            {
                Row.Value = value ?? string.Empty;
                Raise(nameof(Value));
            }
        }

        /// <summary>Gets or sets the text style.</summary>
        public string TextStyle
        {
            get => Row.TextStyle;
            set
            {
                Row.TextStyle = value;
                Raise(nameof(TextStyle));
            }
        }

        /// <summary>Gets or sets the justification, by its name.</summary>
        public string Justification
        {
            get => JustificationNames.Of(Row.Justification);
            set
            {
                Row.Justification = JustificationNames.From(value);
                Raise(nameof(Justification));
            }
        }

        /// <summary>Gets whether a height was typed that is not a positive number.</summary>
        internal bool HasWrongHeight =>
            _height != _firstHeight && (!BlockNumbers.TryRead(_height, out double h) || !(h > 0.0));

        /// <summary>Gets whether a width factor was typed that is not a positive number.</summary>
        internal bool HasWrongWidth => !BlockNumbers.TryRead(_width, out double w) || !(w > 0.0);

        /// <summary>Gets whether rotation or oblique angle is not a valid number.</summary>
        internal bool HasWrongNumber =>
            !BlockNumbers.TryRead(_rotation, out _) || !BlockNumbers.TryRead(_oblique, out _);

        /// <summary>Gets or sets the height, as typed.</summary>
        public string Height
        {
            get => _height;
            set
            {
                if (Set(ref _height, value ?? string.Empty) && BlockNumbers.TryRead(_height, out double h))
                {
                    Row.Height = h;
                }
            }
        }

        /// <summary>Gets or sets the rotation in degrees, as typed.</summary>
        public string Rotation
        {
            get => _rotation;
            set
            {
                if (Set(ref _rotation, value ?? string.Empty) && BlockNumbers.TryRead(_rotation, out double d))
                {
                    Row.Rotation = d * Math.PI / 180.0;
                }
            }
        }

        /// <summary>Gets or sets whether the text is written backwards.</summary>
        public bool Backwards
        {
            get => Row.Backwards;
            set
            {
                Row.Backwards = value;
                Raise(nameof(Backwards));
            }
        }

        /// <summary>Gets or sets whether the text is upside down.</summary>
        public bool UpsideDown
        {
            get => Row.UpsideDown;
            set
            {
                Row.UpsideDown = value;
                Raise(nameof(UpsideDown));
            }
        }

        /// <summary>Gets or sets the width factor, as typed.</summary>
        public string WidthFactor
        {
            get => _width;
            set
            {
                if (Set(ref _width, value ?? string.Empty) && BlockNumbers.TryRead(_width, out double w) && w > 0.0)
                {
                    Row.WidthFactor = w;
                }
            }
        }

        /// <summary>Gets or sets the oblique angle in degrees, as typed.</summary>
        public string Oblique
        {
            get => _oblique;
            set
            {
                if (Set(ref _oblique, value ?? string.Empty) && BlockNumbers.TryRead(_oblique, out double d))
                {
                    Row.Oblique = d * Math.PI / 180.0;
                }
            }
        }

        /// <summary>Gets or sets the layer.</summary>
        public string Layer
        {
            get => Row.Layer;
            set
            {
                Row.Layer = value;
                Raise(nameof(Layer));
            }
        }

        /// <summary>Gets or sets the linetype.</summary>
        public string Linetype
        {
            get => Row.Linetype;
            set
            {
                Row.Linetype = value;
                Raise(nameof(Linetype));
            }
        }

        /// <summary>Gets or sets the colour by its name: ByLayer, ByBlock, Red to White, or Color n.</summary>
        public string Color
        {
            get => AttributeEditorViewModel.ColorName(Row.ColorIndex);
            set
            {
                Row.ColorIndex = AttributeEditorViewModel.ColorIndex(value, Row.ColorIndex);
                Raise(nameof(Color));
            }
        }

        /// <summary>Gets or sets the lineweight by its name: ByLayer, ByBlock, Default, or millimetres.</summary>
        public string LineWeight
        {
            get => AttributeEditorViewModel.WeightName(Row.LineWeight);
            set
            {
                Row.LineWeight = AttributeEditorViewModel.Weight(value, Row.LineWeight);
                Raise(nameof(LineWeight));
            }
        }
    }

    /// <summary>
    /// AutoCAD's Enhanced Attribute Editor, which EATTEDIT shows and a double click on an INSERT with attributes opens, over
    /// the request its command hands the window: the block and tag, the tabs Attribute (the list of tag, prompt and value,
    /// and the value of the one chosen), Text Options and Properties. What is typed shows on the canvas at once; Apply keeps
    /// it with the editor open, OK keeps it and closes, Cancel takes back what Apply did not keep, as AutoCAD's.
    /// </summary>
    public sealed class AttributeEditorViewModel : ObservableObject
    {
        private static readonly string[] ColorNames =
        {
            "ByBlock",
            CadTexts.Get("ui.block.red"),
            CadTexts.Get("ui.block.yellow"),
            CadTexts.Get("ui.block.green"),
            CadTexts.Get("ui.block.cyan"),
            CadTexts.Get("ui.block.blue"),
            CadTexts.Get("ui.block.magenta"),
            CadTexts.Get("ui.block.white"),
        };
        private string _tab = "Attribute";
        private string _message = string.Empty;
        private AttributeRowViewModel _selected;

        /// <summary>Makes the editor over a request.</summary>
        /// <param name="request">The request of EATTEDIT.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public AttributeEditorViewModel(CadAttributeEditRequest request)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            Rows = request.Rows.Select(r => new AttributeRowViewModel(r)).ToList();
            _selected = Rows.FirstOrDefault();

            // Whatever is typed into a row shows on the canvas at once; Cancel takes back what Apply did not keep.
            foreach (AttributeRowViewModel row in Rows)
            {
                row.PropertyChanged += (sender, e) => request.Preview();
            }

            DxfDatabase database = request.Document.Database;
            Styles = database
                .TextStyleTable.Where(s => !s.IsDependent)
                .Select(s => s.Name)
                .Where(n => n.Length > 0)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal)
                .ToList();
            Layers = database
                .LayerTable.Select(l => l.Name)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal)
                .ToList();
            Linetypes = database
                .LinetypeTable.Select(l => l.Name)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// Gets or sets how the dialog asks for a field: the Field dialog, then the field in its markers, or null where it was
        /// cancelled. The % button puts it in the box; with none set the button is grey.
        /// </summary>
        public Func<string> AskField { get; set; }

        /// <summary>Gets whether the % button (Insert field) can be used: the window shows a Field dialog.</summary>
        public bool CanInsertField => AskField != null;

        /// <summary>
        /// Gets or sets how Select block asks whether the changes not applied are saved, the block's name given: true to save
        /// them; with none set they are taken back without asking.
        /// </summary>
        public Func<string, bool> AskSaveChanges { get; set; }

        /// <summary>Gets the request.</summary>
        public CadAttributeEditRequest Request { get; }

        /// <summary>Gets the name of the block of the INSERT.</summary>
        public string Block => Request.Block;

        /// <summary>Gets the attributes.</summary>
        public IReadOnlyList<AttributeRowViewModel> Rows { get; }

        /// <summary>Gets or sets the attribute chosen, which the value and the other tabs show.</summary>
        public AttributeRowViewModel Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    Raise(nameof(Tag));
                }
            }
        }

        /// <summary>Gets the tag of the attribute chosen.</summary>
        public string Tag => _selected?.Tag ?? string.Empty;

        /// <summary>Gets the tabs.</summary>
        public IReadOnlyList<string> Tabs { get; } =
            new[]
            {
                CadTexts.Get("ui.block.attribute"),
                CadTexts.Get("ui.block.text-options"),
                CadTexts.Get("ui.block.properties"),
            };

        /// <summary>Gets or sets the tab shown.</summary>
        public string Tab
        {
            get => _tab;
            set
            {
                if (Set(ref _tab, value ?? "Attribute"))
                {
                    Raise(nameof(IsAttributeTab));
                    Raise(nameof(IsTextTab));
                    Raise(nameof(IsPropertiesTab));
                }
            }
        }

        /// <summary>Gets whether the Attribute tab is shown.</summary>
        public bool IsAttributeTab => _tab == "Attribute";

        /// <summary>Gets whether the Text Options tab is shown.</summary>
        public bool IsTextTab => _tab == "Text Options";

        /// <summary>Gets whether the Properties tab is shown.</summary>
        public bool IsPropertiesTab => _tab == "Properties";

        /// <summary>Gets the text styles of the drawing.</summary>
        public IReadOnlyList<string> Styles { get; }

        /// <summary>Gets the justifications.</summary>
        public IReadOnlyList<string> Justifications { get; } = JustificationNames.All;

        /// <summary>Gets the layers of the drawing.</summary>
        public IReadOnlyList<string> Layers { get; }

        /// <summary>Gets the linetypes of the drawing.</summary>
        public IReadOnlyList<string> Linetypes { get; }

        /// <summary>Gets the colours offered: ByLayer, ByBlock and the seven named.</summary>
        public IReadOnlyList<string> Colors { get; } = new[] { "ByLayer" }.Concat(ColorNames).ToList();

        /// <summary>Gets the lineweights offered: ByLayer, ByBlock, Default and AutoCAD's widths in millimetres.</summary>
        public IReadOnlyList<string> LineWeights { get; } =
            new[] { "ByLayer", "ByBlock", CadTexts.Get("ui.block.default") }
                .Concat(
                    new[]
                    {
                        0,
                        5,
                        9,
                        13,
                        15,
                        18,
                        20,
                        25,
                        30,
                        35,
                        40,
                        50,
                        53,
                        60,
                        70,
                        80,
                        90,
                        100,
                        106,
                        120,
                        140,
                        158,
                        200,
                        211,
                    }.Select(w => (w / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm")
                )
                .ToList();

        /// <summary>Closes the editor with an action: OK keeps what was typed, Cancel takes back what Apply did not keep.</summary>
        /// <param name="action">OK, Cancel, Apply or Select block.</param>
        public void Close(CadDialogAction action) => Request.Action = action;

        /// <summary>
        /// Closes the editor as <see cref="Close"/> does, but OK and Select block are refused while a height typed is nought or
        /// less: the reason is in <see cref="Message"/> and the editor stays open.
        /// </summary>
        /// <param name="action">OK, Cancel, Apply or Select block.</param>
        /// <returns>Whether the editor may close.</returns>
        public bool TryClose(CadDialogAction action)
        {
            if (action != CadDialogAction.Cancel && !Check())
            {
                return false;
            }

            // Another block is edited next: what was typed here and not applied is kept only if the answer is yes.
            if (
                action == CadDialogAction.SelectBlock
                && Request.HasUnapplied
                && AskSaveChanges != null
                && AskSaveChanges(Request.Block)
            )
            {
                Request.Apply();
            }

            Close(action);
            return true;
        }

        /// <summary>Apply: what was typed is kept, the editor staying open, so that a Cancel after it takes back only what is typed after it; refused, with the reason in <see cref="Message"/>, while a height typed is nought or less.</summary>
        public void Apply()
        {
            if (Check())
            {
                Request.Apply();
            }
        }

        /// <summary>Gets what Apply or OK refused, in the words of AutoCAD's: "Text height must be set to a positive value."; empty otherwise.</summary>
        public string Message
        {
            get => _message;
            private set
            {
                if (Set(ref _message, value))
                {
                    Raise(nameof(HasMessage));
                    Raise(nameof(HasNoMessage));
                }
            }
        }

        /// <summary>Gets whether <see cref="Message"/> says something.</summary>
        public bool HasMessage => _message.Length > 0;

        /// <summary>Gets whether <see cref="Message"/> says nothing, so that the hint under the tabs is shown.</summary>
        public bool HasNoMessage => _message.Length == 0;

        /// <summary>Whether what is typed can be kept; where it cannot, the message says why.</summary>
        private bool Check()
        {
            if (Rows.Any(r => r.HasWrongHeight))
            {
                Message = CadTexts.Get("ui.block.text-height-must-be-set-to");
                return false;
            }

            if (Rows.Any(r => r.HasWrongWidth))
            {
                Message = CadTexts.Get("ui.block.value-must-be-positive-and-nonzero");
                return false;
            }

            if (Rows.Any(r => r.HasWrongNumber))
            {
                Message = CadTexts.Get("ui.block.requires-a-number");
                return false;
            }

            Message = string.Empty;
            return true;
        }

        internal static string ColorName(int index) =>
            index == 256 ? "ByLayer"
            : index >= 0 && index <= 7 ? ColorNames[index]
            : CadTexts.Format("ui.block.color", index.ToString(CultureInfo.InvariantCulture));

        internal static int ColorIndex(string name, int fallback)
        {
            if (name == "ByLayer")
            {
                return 256;
            }

            int at = Array.IndexOf(ColorNames, name);

            if (at >= 0)
            {
                return at;
            }

            return
                name != null
                && name.StartsWith("Color ", StringComparison.Ordinal)
                && int.TryParse(name.Substring(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                ? index
                : fallback;
        }

        internal static string WeightName(int weight) =>
            weight == -1 ? "ByLayer"
            : weight == -2 ? "ByBlock"
            : weight == -3 ? CadTexts.Get("ui.block.default")
            : (weight / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm";

        internal static int Weight(string name, int fallback)
        {
            switch (name)
            {
                case "ByLayer":
                    return -1;
                case "ByBlock":
                    return -2;
                case "Default":
                    return -3;
            }

            return name != null && BlockNumbers.TryRead(name.Replace(" mm", string.Empty), out double mm)
                ? (int)Math.Round(mm * 100.0)
                : fallback;
        }
    }
}
