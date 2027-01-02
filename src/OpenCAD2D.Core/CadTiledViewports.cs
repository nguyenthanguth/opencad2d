using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Export;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// A tiled viewport of model space, as a record of AutoCAD's VPORT table: where it lies in the drawing area, from
    /// (0, 0) at the lower left to (1, 1) at the upper right (groups 10, 20, 11 and 21), and the view it shows (its centre,
    /// 12 and 22, and its height, 40, its width the height times the aspect, 41).
    /// </summary>
    public sealed class CadTiledViewport
    {
        internal CadTiledViewport(
            int id,
            double left,
            double bottom,
            double right,
            double top,
            GeoPoint2 center,
            double height,
            double width,
            bool ucsPerViewport = true,
            int viewMode = 0
        )
        {
            Id = id;
            Left = left;
            Bottom = bottom;
            Right = right;
            Top = top;
            Center = center;
            Height = height;
            Width = width;
            UcsPerViewport = ucsPerViewport;
            ViewMode = viewMode;
        }

        /// <summary>Gets the number of the viewport, as AutoCAD's CVPORT gives the current one: 2, 3, 4 and on.</summary>
        public int Id { get; }

        /// <summary>Gets the left edge, a share of the drawing area's width from 0 to 1.</summary>
        public double Left { get; }

        /// <summary>Gets the bottom edge, a share of the drawing area's height from 0 to 1.</summary>
        public double Bottom { get; }

        /// <summary>Gets the right edge.</summary>
        public double Right { get; }

        /// <summary>Gets the top edge.</summary>
        public double Top { get; }

        /// <summary>Gets or sets the centre of the view, in drawing units; the window sets it as the view moves.</summary>
        public GeoPoint2 Center { get; set; }

        /// <summary>Gets or sets the height of the view, in drawing units.</summary>
        public double Height { get; set; }

        /// <summary>Gets or sets the width of the view, in drawing units.</summary>
        public double Width { get; set; }

        /// <summary>Gets or sets whether this tile keeps its own UCS (UCSVP, VPORT group 65); true by default.</summary>
        internal bool UcsPerViewport { get; set; }

        /// <summary>Gets or sets the raw view mode flags (VPORT group 71); bit 8 is UCSFOLLOW.</summary>
        internal int ViewMode { get; set; }

        /// <summary>
        /// The groups of the viewport's record: what AutoCAD keeps for each viewport beside its corners and view, as the view
        /// direction, the snap, the grid, UCSICON, the visual style, the lens and the UCS. Those of the current tile are in the
        /// first <c>*Active</c> record itself, which the variables read and write; this is them as they were when the tile was
        /// last left.
        /// </summary>
        internal IReadOnlyList<DxfTypedValue> Own { get; set; }

        /// <summary>Gets or sets whether this tile follows UCS changes to plan (UCSFOLLOW, VPORT group 71 bit 8).</summary>
        // The distances of the front and back clip from the target (groups 43 and 44); ViewMode tells which clip.
        internal double FrontClipDistance { get; set; }

        internal double BackClipDistance { get; set; }

        internal bool UcsFollowModeOn
        {
            get => (ViewMode & 8) != 0;
            set => ViewMode = value ? (ViewMode | 8) : (ViewMode & ~8);
        }

        /// <summary>Gets the corners as -VPORTS ? writes them: "0.5000,0.0000 1.0000,1.0000".</summary>
        public string Corners => F(Left) + "," + F(Bottom) + " " + F(Right) + "," + F(Top);

        internal CadTiledViewport With(int id, double left, double bottom, double right, double top) =>
            new CadTiledViewport(id, left, bottom, right, top, Center, Height, Width, UcsPerViewport, ViewMode)
            {
                FrontClipDistance = FrontClipDistance,
                BackClipDistance = BackClipDistance,
                Own = Own,
            };

        internal CadTiledViewport Copy() => With(Id, Left, Bottom, Right, Top);

        internal bool Same(CadTiledViewport other) =>
            Math.Abs(Left - other.Left) < 1E-9
            && Math.Abs(Bottom - other.Bottom) < 1E-9
            && Math.Abs(Right - other.Right) < 1E-9
            && Math.Abs(Top - other.Top) < 1E-9;

        private static string F(double value) => value.ToString("0.0000", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The tiled viewports model space is shown through, as AutoCAD's VPORTS makes them: the <c>*Active</c> records of the
    /// drawing's VPORT table, the current one first (CVPORT), and the configurations saved under a name (records of that
    /// name). Read from the drawing when first asked for; each change by a command is one undo step; the views and the
    /// tiles are written into the drawing when it is saved.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each viewport keeps its own view direction, snap, grid, UCSICON, visual style, lens and, with UCSVP 1, UCS and elevation,
    /// as AutoCAD 2021's do: a switch of tiles brings them, and each record is saved with its own. A new tile starts with those of
    /// the tile it is made from, a join keeps those of the dominant one.
    /// </para>
    /// <para>
    /// -VPORTS 2 Vertical splits the current viewport in two: the current one is the right half, the new one the left, each
    /// showing what the current one showed, the whole of its view fitted into the new shape. SIngle keeps the current
    /// viewport alone; Save and Restore keep and bring back a configuration by name.
    /// </para>
    /// </remarks>
    public sealed class CadTiledViewports
    {
        /// <summary>The most tiles AutoCAD makes in model space, its MAXACTVP of 64.</summary>
        public const int MaxTiles = 64;

        /// <summary>The name AutoCAD keeps the tiles under while Toggle shows the current one alone.</summary>
        internal const string ToggledName = "*Multiple";

        private readonly CadDocument _document;
        private readonly List<CadTiledViewport> _tiles = new List<CadTiledViewport>();
        private readonly SortedDictionary<string, List<CadTiledViewport>> _saved = new SortedDictionary<
            string,
            List<CadTiledViewport>
        >(StringComparer.OrdinalIgnoreCase);
        private bool _changed;

        // The settings there have been, which the text of a state names by their number.
        private readonly List<IReadOnlyList<DxfTypedValue>> _kept = new List<IReadOnlyList<DxfTypedValue>>();

        // Set once the drawing has had them written: a drawing kept for undo before then lacks them.
        private bool _written;

        internal CadTiledViewports(CadDocument document)
        {
            _document = document;
            Read(document.Database);
        }

        /// <summary>Raised when the tiles change, or another becomes the current one.</summary>
        public event EventHandler Changed;

        /// <summary>Gets the tiles, the current one first, the others in the order they were made.</summary>
        public IReadOnlyList<CadTiledViewport> Tiles => _tiles;

        /// <summary>Gets the current tile, the one picks, zooms and commands work in.</summary>
        public CadTiledViewport Current => _tiles[0];

        /// <summary>Gets whether model space is shown through more than one tile.</summary>
        public bool IsTiled => _tiles.Count > 1;

        /// <summary>Gets the names of the configurations saved, in ordinal order, AutoCAD's own <c>*Multiple</c> left out.</summary>
        public IReadOnlyList<string> Names =>
            _saved.Keys.Where(n => !n.StartsWith("*", StringComparison.Ordinal)).ToList();

        /// <summary>
        /// Gets or sets the width of the drawing area over its height, which the window sets as it is sized: a new tile's view
        /// is fitted to its shape by it. 1.6 until the window sets it.
        /// </summary>
        public double AreaAspect { get; set; } = 1.6;

        /// <summary>
        /// Gets or sets where the Viewports dialog applies a configuration at first, as -VPORTS MOde sets it: false the whole display
        /// (the default), true the current viewport. -VPORTS 2, 3 and 4 split the current viewport whichever it is, as AutoCAD 2021's
        /// do (probed with one to seven viewports).
        /// </summary>
        public bool AppliesToCurrentViewport { get; set; }

        /// <summary>
        /// Gets or sets what reads the view the window shows in the current tile into it (its centre, width and height), called
        /// before the tiles change and before they are saved, so that a new tile starts from the view as it is; null where no
        /// window shows them.
        /// </summary>
        public Action<CadTiledViewport> ReadView { get; set; }

        /// <summary>Gets the tiles of a configuration saved, the one current when it was saved first; null for none of the name.</summary>
        /// <param name="name">The name, letters of either case the same.</param>
        /// <returns>The tiles.</returns>
        public IReadOnlyList<CadTiledViewport> Saved(string name) =>
            name != null && _saved.TryGetValue(name, out List<CadTiledViewport> tiles) ? tiles : null;

        /// <summary>Finds a tile by its CVPORT id, or returns <see cref="Current"/> where none matches.</summary>
        internal CadTiledViewport FindById(int id) => _tiles.FirstOrDefault(t => t.Id == id) ?? Current;

        /// <summary>
        /// The current tile with its clipping as the drawing has it: while the tiles are not changed since they were read or
        /// written, the first <c>*Active</c> record says it.
        /// </summary>
        internal CadTiledViewport ClipNow()
        {
            CadTiledViewport tile = Current;
            DxfViewportTable table = _document.Database.ViewportTable;

            if (!_changed && table.Has("*Active"))
            {
                DxfViewportTableRecord record = table["*Active"];
                tile.ViewMode =
                    (tile.ViewMode & ~22)
                    | (record.FrontClipEnabled ? 2 : 0)
                    | (record.BackClipEnabled ? 4 : 0)
                    | (record.FrontClipAtEye ? 0 : 16);
                tile.FrontClipDistance = record.FrontClipDistance;
                tile.BackClipDistance = record.BackClipDistance;
            }

            return tile;
        }

        /// <summary>
        /// Gives the current tile the clipping of a view restored into it, as AutoCAD 2021's -VIEW Restore does on the Model
        /// tab: a view clipped 30 in front clips the tile there, an unclipped one takes a tile's clip away. Nothing where
        /// neither clips. In the command's undo step.
        /// </summary>
        internal void GiveClip(DxfViewTableRecord view, string command)
        {
            CadTiledViewport tile = ClipNow();

            if (!view.FrontClipEnabled && !view.BackClipEnabled && (tile.ViewMode & 6) == 0)
            {
                return;
            }

            int id = tile.Id;
            (int Mode, double Front, double Back) was = (tile.ViewMode, tile.FrontClipDistance, tile.BackClipDistance);
            (int Mode, double Front, double Back) wanted = (
                (tile.ViewMode & ~22)
                    | (view.FrontClipEnabled ? 2 : 0)
                    | (view.BackClipEnabled ? 4 : 0)
                    | (view.FrontClipAtEye ? 0 : 16),
                view.FrontClipDistance,
                view.BackClipDistance
            );
            _document.ApplySetting(
                command,
                CadDocument.VportsProperty,
                () =>
                {
                    CadTiledViewport now = FindById(id);
                    return string.Join(
                        " ",
                        now.ViewMode.ToString(CultureInfo.InvariantCulture),
                        now.FrontClipDistance.ToString("R", CultureInfo.InvariantCulture),
                        now.BackClipDistance.ToString("R", CultureInfo.InvariantCulture)
                    );
                },
                () => SetClip(id, wanted),
                (document, forward) => document.TiledViewports.SetClip(id, forward ? wanted : was),
                false
            );
        }

        private void SetClip(int id, (int Mode, double Front, double Back) clip)
        {
            CadTiledViewport tile = FindById(id);
            tile.ViewMode = clip.Mode;
            tile.FrontClipDistance = clip.Front;
            tile.BackClipDistance = clip.Back;
            _changed = true;
        }

        /// <summary>Gets the handle of the VPORT record of the current tile, the first <c>*Active</c>; null for none.</summary>
        internal string ActiveRecordHandle()
        {
            DxfFile file = _document.Database.File;
            DxfItem found = file.TableItems("VPORT")
                .FirstOrDefault(i =>
                    !i.IsRemoved
                    && string.Equals(file.ValueOf(i, 2)?.Trim(), "*Active", StringComparison.OrdinalIgnoreCase)
                );
            return found == null ? null : file.HandleOf(found);
        }

        /// <summary>Marks the VPORT table state dirty so the next save writes it into the drawing.</summary>
        internal void MarkChanged() => _changed = true;

        /// <summary>Makes another tile the current one, as a click in it does in AutoCAD: no undo step, as switching viewports is not.</summary>
        /// <param name="id">The number of the tile.</param>
        /// <returns>Whether there is such a tile; nothing changes for the current one.</returns>
        public bool MakeCurrent(int id)
        {
            int index = _tiles.FindIndex(t => t.Id == id);

            if (index < 0)
            {
                return false;
            }

            if (index > 0)
            {
                ReadView?.Invoke(Current);
                Leave();
                CadTiledViewport tile = _tiles[index];
                _tiles.RemoveAt(index);
                _tiles.Insert(0, tile);
                _changed = true;
                Enter();
                Changed?.Invoke(this, EventArgs.Empty);
            }

            return true;
        }

        /// <summary>
        /// Splits the current tile, or the whole drawing area, into the configuration given, as -VPORTS 2, 3 and 4 and the
        /// Viewports dialog do: <paramref name="count"/> 2 with Horizontal or Vertical, 3 with Horizontal, Vertical, Above,
        /// Below, Left or Right, 4 into four equal tiles. One undo step.
        /// </summary>
        /// <param name="count">2, 3 or 4.</param>
        /// <param name="arrangement">The arrangement keyword; ignored for 4.</param>
        /// <param name="whole">True to split the whole drawing area (Apply to: Display), the other tiles going; false to split
        /// the current tile only (Apply to: Current Viewport, as -VPORTS does).</param>
        /// <returns>Null where done, else what AutoCAD says: "The specified division would create too many viewports.".</returns>
        public string Split(int count, string arrangement, bool whole)
        {
            if (count < 2 || count > 4)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, "A viewport is split into 2, 3 or 4.");
            }

            List<double[]> pieces = Pieces(count, arrangement ?? string.Empty);

            if (pieces == null)
            {
                throw new ArgumentException("No such arrangement: " + arrangement + ".", nameof(arrangement));
            }

            return Split(pieces, whole, null);
        }

        /// <summary>
        /// The standard configurations of the Viewports dialog, in the order of its list: Single, Two: Vertical, Two:
        /// Horizontal, Three: Right, Three: Left, Three: Above, Three: Below, Three: Vertical, Three: Horizontal, Four: Equal,
        /// Four: Right and Four: Left.
        /// </summary>
        public static IReadOnlyList<string> StandardNames { get; } =
            Array.AsReadOnly(
                new[]
                {
                    CadTexts.Get("cmd.tiled-viewports.single"),
                    CadTexts.Get("cmd.tiled-viewports.two-vertical"),
                    CadTexts.Get("cmd.tiled-viewports.two-horizontal"),
                    CadTexts.Get("cmd.tiled-viewports.three-right"),
                    CadTexts.Get("cmd.tiled-viewports.three-left"),
                    CadTexts.Get("cmd.tiled-viewports.three-above"),
                    CadTexts.Get("cmd.tiled-viewports.three-below"),
                    CadTexts.Get("cmd.tiled-viewports.three-vertical"),
                    CadTexts.Get("cmd.tiled-viewports.three-horizontal"),
                    CadTexts.Get("cmd.tiled-viewports.four-equal"),
                    CadTexts.Get("cmd.tiled-viewports.four-right"),
                    CadTexts.Get("cmd.tiled-viewports.four-left"),
                }
            );

        /// <summary>
        /// Gets the tiles of a standard configuration as shares of the area split, (0, 0) to (1, 1), the one that stays current
        /// first, for the dialog's preview; null for a name of none.
        /// </summary>
        /// <param name="name">A name of <see cref="StandardNames"/>.</param>
        /// <returns>The boxes.</returns>
        public static IReadOnlyList<DisplayBox> PiecesOf(string name)
        {
            List<double[]> pieces = name == "Single" ? Rows(new[] { 0.0, 0.0, 1.0, 1.0 }) : StandardPieces(name);
            return pieces?.Select(p => new DisplayBox(p[0], p[1], p[2], p[3])).ToList();
        }

        /// <summary>
        /// Gets the normalized rectangles of a 2, 3 or 4 viewport split (for <c>MVIEW</c> 2/3/4 and <c>-VPORTS</c>), the
        /// dominant piece first, in (0, 0)–(1, 1); null when the arrangement is unknown.
        /// </summary>
        internal static IReadOnlyList<DisplayBox> SplitPieces(int count, string arrangement)
        {
            List<double[]> pieces = Pieces(count, arrangement ?? string.Empty);
            return pieces?.Select(p => new DisplayBox(p[0], p[1], p[2], p[3])).ToList();
        }

        /// <summary>
        /// Applies a standard configuration of the Viewports dialog to the whole drawing area (Apply to: Display) or to the
        /// current tile (Apply to: Current Viewport); Single with Display keeps the current tile alone, with Current Viewport
        /// changes nothing. One undo step.
        /// </summary>
        /// <param name="name">A name of <see cref="StandardNames"/>.</param>
        /// <param name="whole">Whether the whole drawing area is split.</param>
        /// <returns>Null where done or nothing to do, else what AutoCAD says.</returns>
        /// <exception cref="ArgumentException">Thrown when the name is none of <see cref="StandardNames"/>.</exception>
        public string SplitAs(string name, bool whole) => SplitAs(name, whole, null);

        /// <summary>
        /// Applies a standard configuration as <see cref="SplitAs(string, bool)"/>, each new tile showing the model view its
        /// entry of the views names, as the Viewports dialog's Change view to gives it: the view's centre, its width and height
        /// fitted into the tile's shape. An entry that is null, *Current* or no model view of the drawing keeps the view the
        /// tile was split from; Single with a view shows it in the tile kept. One undo step.
        /// </summary>
        /// <param name="name">A name of <see cref="StandardNames"/>.</param>
        /// <param name="whole">Whether the whole drawing area is split.</param>
        /// <param name="views">The view of each new tile, in the order of <see cref="PiecesOf"/>; null for none.</param>
        /// <returns>Null where done or nothing to do, else what AutoCAD says.</returns>
        /// <exception cref="ArgumentException">Thrown when the name is none of <see cref="StandardNames"/>.</exception>
        public string SplitAs(string name, bool whole, IReadOnlyList<string> views)
        {
            if (name == "Single")
            {
                if (!whole)
                {
                    return null;
                }

                if (FindView(views, 0) == null)
                {
                    Single();
                    return null;
                }

                return Split(new List<double[]> { new[] { 0.0, 0.0, 1.0, 1.0 } }, true, views);
            }

            List<double[]> pieces = StandardPieces(name);

            if (pieces == null)
            {
                throw new ArgumentException("No standard configuration " + name + ".", nameof(name));
            }

            return Split(pieces, whole, views);
        }

        /// <summary>
        /// Four: Right and Four: Left of the whole drawing area, made as AutoCAD 2021's ribbon makes them (its macro
        /// <c>(ai_tiledvp 4 "_R")</c>): SIngle, 2 and 2 again, the current tile picked and the two beside it joined, 3 Horizontal on
        /// the half left, then the tile in the middle current. The Viewports dialog's Four: Right and Four: Left
        /// (<see cref="SplitAs(string, bool)"/>) have the same tiles with the top one of the three current. The large tile is
        /// three quarters wide, the three others a quarter each, a third high; the numbers the tiles get here are those AutoCAD
        /// gives, whichever tile was current before. One undo step.
        /// </summary>
        internal string FourWithLargeTile(bool largeOnLeft)
        {
            _document.BeginGroup("VPORTS");

            try
            {
                Single();
                Split(2, "Vertical", false);

                // Four: Right splits the right half again, picks the third tile and joins the second to it; Four: Left picks the
                // second tile, the left half, splits it again and joins the second to it. Then 3 Horizontal on the half that is left.
                if (largeOnLeft)
                {
                    Split(2, "Vertical", false);
                    MakeCurrent(_tiles[2].Id);
                }
                else
                {
                    MakeCurrent(_tiles[1].Id);
                    Split(2, "Vertical", false);
                }

                string refused = Join(Current.Id, _tiles[largeOnLeft ? 2 : 1].Id);

                if (refused != null)
                {
                    return refused;
                }

                MakeCurrent(_tiles[1].Id);
                refused = Split(3, "Horizontal", false);

                // The tile in the middle of the three made current, as a change of its own so that Redo ends on it.
                ReadView?.Invoke(Current);
                Change(() =>
                {
                    CadTiledViewport middle = _tiles[3];
                    _tiles.RemoveAt(3);
                    _tiles.Insert(0, middle);
                });
                return refused;
            }
            finally
            {
                _document.EndGroup();
            }
        }

        /// <summary>
        /// Shows model views in the tiles as they are, as the Viewports dialog's Change view to does with *Active Model
        /// Configuration* picked: each tile, in the order of <see cref="Tiles"/>, the view its entry names, its centre kept and
        /// its size fitted to the tile; an entry that is null, *Current* or no model view leaves its tile as it is. One undo
        /// step; nothing where no entry names a view.
        /// </summary>
        /// <param name="views">The view of each tile.</param>
        /// <returns>Whether any tile changed.</returns>
        public bool ShowViews(IReadOnlyList<string> views)
        {
            if (
                views == null
                || !Enumerable.Range(0, Math.Min(views.Count, _tiles.Count)).Any(i => FindView(views, i) != null)
            )
            {
                return false;
            }

            ReadView?.Invoke(Current);
            Change(() =>
            {
                for (int i = 0; i < _tiles.Count; i++)
                {
                    ShowView(_tiles[i], FindView(views, i));
                }
            });
            return true;
        }

        /// <summary>
        /// Renames a configuration saved, as Rename on the Viewports dialog's Named Viewports tab does. One undo step.
        /// </summary>
        /// <param name="name">The name it has, either case.</param>
        /// <param name="newName">The name it takes.</param>
        /// <returns>Null where renamed, where the name is the same or where no configuration has the name; else what AutoCAD
        /// says: "Invalid viewport configuration name." for an empty name or one with any of &lt; &gt; / \ " : ; ? * | , = `,
        /// or "Viewport configuration "Plan" already exists.".</returns>
        public string Rename(string name, string newName)
        {
            string wanted = (newName ?? string.Empty).Trim();
            string was = Names.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

            if (was == null)
            {
                return null;
            }

            if (!CadLayerEditor.IsLayerName(wanted))
            {
                return CadTexts.Get("cmd.tiled-viewports.invalid-viewport-configuration-name");
            }

            string other = Names.FirstOrDefault(n =>
                string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(n, was, StringComparison.OrdinalIgnoreCase)
            );

            if (other != null)
            {
                return CadTexts.Format("cmd.tiled-viewports.viewport-configuration-already-exists", other);
            }

            if (string.Equals(wanted, was, StringComparison.Ordinal))
            {
                return null;
            }

            ChangeSaved(() =>
            {
                List<CadTiledViewport> tiles = _saved[was];
                _saved.Remove(was);
                _saved[wanted] = tiles;
            });
            return null;
        }

        /// <summary>The model view an entry of the views names; null for none, for *Current* and for a name no model view has.</summary>
        private DxfViewTableRecord FindView(IReadOnlyList<string> views, int index)
        {
            string name = views != null && index < views.Count ? views[index] : null;

            if (string.IsNullOrEmpty(name) || name.StartsWith("*", StringComparison.Ordinal))
            {
                return null;
            }

            return _document
                .Database.ViewTable.Where(v => !v.IsPaperspaceView)
                .FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Shows a model view in a tile, its centre kept and its size fitted to the tile's shape; nothing for none.</summary>
        private void ShowView(CadTiledViewport tile, DxfViewTableRecord view)
        {
            if (view != null)
            {
                Fit(tile, new CadTiledViewport(0, 0.0, 0.0, 1.0, 1.0, view.CenterPoint, view.Height, view.Width));
            }
        }

        private static List<double[]> StandardPieces(string name)
        {
            string[] words = (name ?? string.Empty).Split(new[] { ": " }, StringSplitOptions.None);

            if (words.Length != 2)
            {
                return null;
            }

            int count =
                words[0] == "Two" ? 2
                : words[0] == "Three" ? 3
                : words[0] == "Four" ? 4
                : 0;
            return count == 0 ? null : Pieces(count, words[1] == "Equal" ? string.Empty : words[1]);
        }

        private string Split(List<double[]> pieces, bool whole, IReadOnlyList<string> views) =>
            Split(pieces, whole, views, false);

        private string Split(List<double[]> pieces, bool whole, IReadOnlyList<string> views, bool keep)
        {
            ReadView?.Invoke(Current);
            int kept = whole ? 0 : _tiles.Count - 1;

            if (kept + pieces.Count > MaxTiles)
            {
                return CadTexts.Get("cmd.tiled-viewports.the-specified-division-would-create-too");
            }

            CadTiledViewport current = Current;
            double l = whole ? 0.0 : current.Left;
            double b = whole ? 0.0 : current.Bottom;
            double w = (whole ? 1.0 : current.Right) - l;
            double h = (whole ? 1.0 : current.Top) - b;

            Change(() =>
            {
                List<CadTiledViewport> others = whole ? new List<CadTiledViewport>() : _tiles.Skip(1).ToList();
                var made = new List<CadTiledViewport>();
                var used = new HashSet<int>(others.Select(t => t.Id)) { current.Id };

                for (int i = 0; i < pieces.Count; i++)
                {
                    double[] p = pieces[i];
                    int id = i == 0 ? current.Id : Free(used);
                    used.Add(id);
                    CadTiledViewport tile = current.With(id, l + p[0] * w, b + p[1] * h, l + p[2] * w, b + p[3] * h);
                    Fit(tile, current);
                    ShowView(tile, FindView(views, i));
                    made.Add(tile);
                }

                _tiles.Clear();
                _tiles.Add(made[0]);

                // The current tile first, then those there were, then the new ones, as AutoCAD lists them.
                _tiles.AddRange(others);
                _tiles.AddRange(made.Skip(1));

                if (keep)
                {
                    _saved[ToggledName] = _tiles.Select(t => t.Copy()).ToList();
                }
            });
            return null;
        }

        /// <summary>Shows model space through the current tile alone, as -VPORTS SIngle; nothing where it is alone already. One undo step.</summary>
        /// <returns>Whether anything changed.</returns>
        public bool Single()
        {
            if (!IsTiled)
            {
                return false;
            }

            ReadView?.Invoke(Current);
            Change(() => KeepCurrentAlone());
            return true;
        }

        /// <summary>
        /// Toggle of -VPORTS: the current tile alone, the others kept under <c>*Multiple</c>, where there are several; the
        /// tiles kept brought back where it is alone and some are kept, and where none are, four equal tiles (a drawing with
        /// one viewport, toggled in AutoCAD 2021, shows the four it keeps as <c>*Multiple</c>). One undo step.
        /// </summary>
        /// <returns>Whether anything changed.</returns>
        public bool Toggle()
        {
            ReadView?.Invoke(Current);

            if (IsTiled)
            {
                Change(() =>
                {
                    _saved[ToggledName] = _tiles.Select(t => t.Copy()).ToList();
                    KeepCurrentAlone();
                });
                return true;
            }

            if (!_saved.ContainsKey(ToggledName))
            {
                return Split(Pieces(4, string.Empty), true, null, true) == null;
            }

            Change(() => Bring(_saved[ToggledName], Current.Id));
            return true;
        }

        /// <summary>
        /// Gets whether <see cref="Toggle"/> would make the four tiles it keeps, which AutoCAD 2021 says by four regenerations: the
        /// drawing shows one tile and none are kept under <c>*Multiple</c>.
        /// </summary>
        internal bool ToggleMakesFour => !IsTiled && !_saved.ContainsKey(ToggledName);

        /// <summary>Saves the tiles under a name, replacing a configuration of that name, as -VPORTS Save. One undo step.</summary>
        /// <param name="name">The name.</param>
        /// <exception cref="ArgumentException">Thrown when the name is empty or not a valid AutoCAD symbol table name.</exception>
        public void Save(string name)
        {
            string wanted = (name ?? string.Empty).Trim();

            if (!CadLayerEditor.IsLayerName(wanted))
            {
                throw new ArgumentException("Invalid viewport configuration name.", nameof(name));
            }

            ReadView?.Invoke(Current);
            ChangeSaved(() => _saved[wanted] = _tiles.Select(t => t.Copy()).ToList());
        }

        /// <summary>Brings back a configuration saved, the views saved in it, its first tile current, as -VPORTS Restore. One undo step.</summary>
        /// <param name="name">The name.</param>
        /// <returns>Whether a configuration of the name was there.</returns>
        public bool Restore(string name)
        {
            IReadOnlyList<CadTiledViewport> saved = Saved(name);

            if (saved == null)
            {
                return false;
            }

            Change(() => Bring(saved));
            return true;
        }

        /// <summary>
        /// Deletes the configurations whose names match a pattern (wild cards and commas taken), as -VPORTS Delete, <c>*Multiple</c>
        /// among them (AutoCAD 2021's <c>*</c> deleted three of "Z", "A" and it). One undo step.
        /// </summary>
        /// <param name="pattern">The pattern.</param>
        /// <returns>How many were deleted.</returns>
        public int Delete(string pattern)
        {
            List<string> names = _saved.Keys.Where(n => CadWildcard.IsMatch(n, pattern ?? string.Empty, true)).ToList();

            if (names.Count > 0)
            {
                ChangeSaved(() => names.ForEach(n => _saved.Remove(n)));
            }

            return names.Count;
        }

        /// <summary>
        /// Joins two tiles into one, as -VPORTS Join: the dominant one keeps its number and its view and takes the place of
        /// both. One undo step.
        /// </summary>
        /// <param name="dominant">The number of the tile that stays.</param>
        /// <param name="other">The number of the tile joined to it.</param>
        /// <returns>Null where joined, else what AutoCAD says: "The selected viewports must be distinct." or "The selected
        /// viewports do not form a rectangle.".</returns>
        public string Join(int dominant, int other)
        {
            ReadView?.Invoke(Current);
            CadTiledViewport a = _tiles.Find(t => t.Id == dominant);
            CadTiledViewport b = _tiles.Find(t => t.Id == other);

            if (a == null || b == null || a == b)
            {
                return CadTexts.Get("cmd.tiled-viewports.the-selected-viewports-must-be-distinct");
            }

            bool sideBySide =
                Near(a.Bottom, b.Bottom) && Near(a.Top, b.Top) && (Near(a.Right, b.Left) || Near(b.Right, a.Left));
            bool stacked =
                Near(a.Left, b.Left) && Near(a.Right, b.Right) && (Near(a.Top, b.Bottom) || Near(b.Top, a.Bottom));

            if (!sideBySide && !stacked)
            {
                return CadTexts.Get("cmd.tiled-viewports.the-selected-viewports-do-not-form");
            }

            Change(() =>
            {
                CadTiledViewport joined = a.With(
                    a.Id,
                    Math.Min(a.Left, b.Left),
                    Math.Min(a.Bottom, b.Bottom),
                    Math.Max(a.Right, b.Right),
                    Math.Max(a.Top, b.Top)
                );
                Fit(joined, a);
                int at = _tiles.IndexOf(a);
                _tiles[at] = joined;
                _tiles.Remove(b);

                if (at != 0)
                {
                    _tiles.Remove(joined);
                    _tiles.Insert(0, joined);
                }
            });
            return null;
        }

        /// <summary>Writes "Current configuration:" and the configurations matching a pattern, as -VPORTS ? does.</summary>
        /// <param name="pattern">The names to list; "*" for all.</param>
        /// <returns>The lines.</returns>
        public IReadOnlyList<string> List(string pattern)
        {
            var lines = new List<string> { CadTexts.Get("cmd.tiled-viewports.current-configuration") };

            foreach (CadTiledViewport tile in _tiles)
            {
                lines.Add(CadTexts.Line("cmd.tiled-viewports.id", tile.Id.ToString(CultureInfo.InvariantCulture)));
                lines.Add(CadTexts.Line("cmd.tiled-viewports.corners", tile.Corners));
            }

            // The configurations in the order of their names, AutoCAD's own *Multiple first of them, as AutoCAD 2021 lists
            // them; "No matching viewport configurations found." where none matches.
            bool any = false;

            foreach (string name in _saved.Keys.Where(n => CadWildcard.IsMatch(n, pattern ?? "*", true)))
            {
                any = true;
                lines.Add(CadTexts.Line("cmd.tiled-viewports.configuration", name));
                lines.AddRange(_saved[name].Select(t => "    " + t.Corners));
            }

            if (!any)
            {
                lines.Add(CadTexts.Get("cmd.tiled-viewports.no-matching-viewport-configurations-found"));
            }

            return lines;
        }

        /// <summary>The tiles and configurations as text, for an undo step to put back.</summary>
        internal string State()
        {
            var text = new StringBuilder();
            Write(text, string.Empty, _tiles);
            WriteSaved(text);
            return text.ToString();
        }

        /// <summary>The saved configurations alone as text, for an undo step that leaves the active tiles as they are.</summary>
        private string SavedState()
        {
            var text = new StringBuilder();
            WriteSaved(text);
            return text.ToString();
        }

        private void WriteSaved(StringBuilder text)
        {
            foreach (KeyValuePair<string, List<CadTiledViewport>> pair in _saved)
            {
                Write(text, pair.Key, pair.Value);
            }
        }

        private CadTiledViewport ParseTile(string[] f)
        {
            double D(int i) => double.Parse(f[i], CultureInfo.InvariantCulture);
            bool ucsVp = f.Length <= 10 || f[10] != "0";
            int viewMode = f.Length > 11 ? int.Parse(f[11], CultureInfo.InvariantCulture) : 0;
            return new CadTiledViewport(
                int.Parse(f[1], CultureInfo.InvariantCulture),
                D(2),
                D(3),
                D(4),
                D(5),
                new GeoPoint2(D(6), D(7)),
                D(8),
                D(9),
                ucsVp,
                viewMode
            )
            {
                FrontClipDistance = f.Length > 12 ? D(12) : 0.0,
                BackClipDistance = f.Length > 13 ? D(13) : 0.0,
                Own =
                    f.Length > 14 && int.Parse(f[14], CultureInfo.InvariantCulture) is int own && own >= 0
                        ? _kept[own]
                        : null,
            };
        }

        /// <summary>Puts back the tiles and configurations <see cref="State"/> wrote.</summary>
        internal void Load(string state)
        {
            // Put again on a drawing read back, the split must not take from the tiles what each was given since it was made,
            // nor make another current.
            Dictionary<int, IReadOnlyList<DxfTypedValue>> live = null;
            int current = 0;

            if (_document.IsReplayingSettings)
            {
                live = _tiles.ToDictionary(tile => tile.Id, tile => tile.Own);
                current = Current.Id;
            }

            _tiles.Clear();
            _saved.Clear();

            foreach (string line in state.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = line.Split('|');
                CadTiledViewport tile = ParseTile(f);
                string key = UnescapeStateName(f[0]);

                if (key.Length == 0)
                {
                    _tiles.Add(tile);
                }
                else
                {
                    if (!_saved.TryGetValue(key, out List<CadTiledViewport> list))
                    {
                        _saved[key] = list = new List<CadTiledViewport>();
                    }

                    list.Add(tile);
                }
            }

            if (live != null)
            {
                foreach (CadTiledViewport tile in _tiles)
                {
                    if (live.TryGetValue(tile.Id, out IReadOnlyList<DxfTypedValue> own))
                    {
                        tile.Own = own;
                    }
                }

                int at = _tiles.FindIndex(tile => tile.Id == current);

                if (at > 0)
                {
                    CadTiledViewport kept = _tiles[at];
                    _tiles.RemoveAt(at);
                    _tiles.Insert(0, kept);
                }
            }

            _changed = true;
            Enter();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// The drawing was read again: with several tiles, every record of it is given its tile's settings and the current
        /// one's are shown. An undo or a redo keeps what the tiles hold (<see cref="LeaveForRead"/> before the reading); an
        /// edit taken back has the current tile take its record's, from the one of its corners in the drawing read, which may
        /// hold the tiles in another order.
        /// </summary>
        /// <param name="kept">Whether the drawing was read by an undo or a redo.</param>
        internal void Rebound(bool kept)
        {
            if (!IsTiled)
            {
                return;
            }

            DxfFile file = _document.Database.File;
            CadTiledViewport current = Current;
            DxfItem found = kept
                ? null
                : ActiveItems(file)
                    .FirstOrDefault(i =>
                        Near(Number(file, i, 10, 0.0), current.Left)
                        && Near(Number(file, i, 20, 0.0), current.Bottom)
                        && Near(Number(file, i, 11, 1.0), current.Right)
                        && Near(Number(file, i, 21, 1.0), current.Top)
                    );

            if (found != null)
            {
                current.Own = Kept(file, found, current.Own);

                // The elevation of the drawing read may be another tile's, the one current when it was kept.
                if (current.UcsPerViewport)
                {
                    _document.Database.Elevation = Number(file, found, 146, 0.0);
                }
            }

            // The UCS of an undo or a redo is the one shown; that of an edit taken back is put back by its own records.
            Enter(kept);
        }

        /// <summary>
        /// Before an undo or a redo reads the drawing again: the current tile keeps what it shows. With one tile nothing is
        /// written into the drawing, its record only read, for a split the reading puts again to start from.
        /// </summary>
        internal void LeaveForRead()
        {
            if (IsTiled)
            {
                Leave();
                return;
            }

            DxfFile file = _document.Database.File;
            Keep(file, ActiveItems(file));
        }

        /// <summary>
        /// At the end of a step: the groups of the tiles' records the step changed, each with its tile, what it was and what it
        /// is; null where nothing of a tile's own changed. With one tile the record is only read, as <see cref="LeaveForRead"/>
        /// reads it.
        /// </summary>
        internal IReadOnlyList<CadTileChange> Changes()
        {
            var was = _tiles.Select(t => (t.Id, t.Own)).ToList();
            LeaveForRead();
            List<CadTileChange> changes = null;

            foreach ((int id, IReadOnlyList<DxfTypedValue> before) in was)
            {
                IReadOnlyList<DxfTypedValue> now = _tiles.Find(t => t.Id == id)?.Own;

                if (before == null || now == null || ReferenceEquals(before, now))
                {
                    continue;
                }

                foreach (int code in Order.Distinct())
                {
                    // The corners and the view are the tile itself, which zooms and splits take along.
                    if (GeometryCodes.Contains(code))
                    {
                        continue;
                    }

                    DxfTypedValue? old = Group(before, code);
                    DxfTypedValue? given = Group(now, code);

                    if (!Equals(old?.Value, given?.Value))
                    {
                        (changes ?? (changes = new List<CadTileChange>())).Add(new CadTileChange(id, code, old, given));
                    }
                }
            }

            return changes;
        }

        private static string Text(DxfTypedValue group) => Convert.ToString(group.Value, CultureInfo.InvariantCulture);

        // The first group of a code, null where there is none.
        private static DxfTypedValue? Group(IReadOnlyList<DxfTypedValue> groups, int code)
        {
            foreach (DxfTypedValue group in groups)
            {
                if (group.TypeCode == code)
                {
                    return group;
                }
            }

            return null;
        }

        /// <summary>Gives the tiles back what a step changed of their settings, or gives them the change again.</summary>
        internal void Put(IReadOnlyList<CadTileChange> changes, bool forward)
        {
            bool written = false;

            foreach (IGrouping<int, CadTileChange> ofTile in changes.GroupBy(c => c.Tile))
            {
                CadTiledViewport tile = _tiles.Find(t => t.Id == ofTile.Key);

                if (tile == null)
                {
                    continue;
                }

                var own = new List<DxfTypedValue>(tile.Own ?? Array.Empty<DxfTypedValue>());

                foreach (CadTileChange change in ofTile)
                {
                    DxfTypedValue? value = forward ? change.After : change.Before;
                    int at = own.FindIndex(g => g.TypeCode == change.Code);

                    if (value == null)
                    {
                        if (at >= 0)
                        {
                            own.RemoveAt(at);
                        }
                    }
                    else if (at >= 0)
                    {
                        own[at] = value.Value;
                    }
                    else
                    {
                        own.Add(value.Value);
                    }
                }

                _kept.Add(own);
                tile.Own = own;
                written = true;

                if (!IsTiled)
                {
                    // The one tile's record is the drawing's own: only what the step changed is written into it.
                    DxfFile file = _document.Database.File;
                    DxfItem first = ActiveItems(file).FirstOrDefault();
                    var values = ofTile
                        .Select(c => Group(own, c.Code))
                        .Where(g => g != null)
                        .Select(g => new KeyValuePair<int, string>(g.Value.TypeCode, Text(g.Value)))
                        .ToList();

                    if (first != null)
                    {
                        Set(file, first, values);
                    }
                }
            }

            // The records are written as the tiles hold them, so a save has nothing of this to write anew.
            if (written && IsTiled)
            {
                Enter();
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        // Writes groups into a record, one that holds the number already left as it is written there ("10.0" stays so).
        private static void Set(DxfFile file, DxfItem record, List<KeyValuePair<int, string>> values)
        {
            values.RemoveAll(p =>
                Numbers.TryRead(file.ValueOf(record, p.Key), out double held)
                && Numbers.TryRead(p.Value, out double given)
                && held.Equals(given)
            );

            if (values.Count > 0)
            {
                file.SetValues(record, values, Order, false);
            }
        }

        // The groups of a record that are its corners, view centre and size, not a setting of its own.
        private static readonly int[] GeometryCodes = { 2, 70, 100, 10, 20, 11, 21, 12, 22, 40, 41, 65, 71, 43, 44 };

        private static double Number(DxfFile file, DxfItem item, int code, double fallback) =>
            Numbers.TryRead(file.ValueOf(item, code), out double v) && Guard.IsFinite(v) ? v : fallback;

        private static List<DxfItem> ActiveItems(DxfFile file) =>
            file.TableItems("VPORT")
                .Where(i =>
                    !i.IsRemoved
                    && string.Equals(file.ValueOf(i, 2)?.Trim(), "*Active", StringComparison.OrdinalIgnoreCase)
                )
                .ToList();

        // The data groups of a record, the same list as before where they have not changed.
        private IReadOnlyList<DxfTypedValue> Kept(DxfFile file, DxfItem item, IReadOnlyList<DxfTypedValue> was)
        {
            List<DxfTypedValue> groups = file.GroupsOf(item).Where(g => IsData(g.TypeCode)).ToList();

            if (
                was != null
                && was.Count == groups.Count
                && !was.Where((g, i) => g.TypeCode != groups[i].TypeCode || !Equals(g.Value, groups[i].Value)).Any()
            )
            {
                return was;
            }

            _kept.Add(groups);
            return groups;
        }

        private static bool IsData(int code) =>
            code != 0 && code != 5 && code != 100 && code != 102 && code != 330 && code != 360 && code < 1000;

        /// <summary>
        /// Before another tile is current, or the tiles change: the UCS, elevation and UCSICON shown are written into the first
        /// <c>*Active</c> record, and the current tile keeps that record's settings.
        /// </summary>
        /// <param name="saving">Set by a save of a drawing with one tile, whose record is given a UCS only where it has
        /// one: the header holds it, and a record with none is written as it was read.</param>
        private void Leave(bool saving = false)
        {
            DxfFile file = _document.Database.File;
            List<DxfItem> records = ActiveItems(file);

            if (records.Count > 0)
            {
                _document.Ucs.WriteTile(
                    file,
                    records[0],
                    Current.UcsPerViewport && (!saving || file.ValueOf(records[0], 111) != null)
                );
                Keep(file, records);
            }
        }

        // The records stand in the order of the tiles; where their number is not the tiles', only the current one's is known.
        private void Keep(DxfFile file, List<DxfItem> records)
        {
            int count = records.Count == _tiles.Count ? records.Count : Math.Min(1, records.Count);

            for (int i = 0; i < count; i++)
            {
                _tiles[i].Own = Kept(file, records[i], _tiles[i].Own);
            }
        }

        /// <summary>
        /// Another tile is current, or the tiles changed: the <c>*Active</c> records are given the tiles, each with its own
        /// settings, the current one first, and the UCS, elevation and UCSICON of that one are shown.
        /// </summary>
        private void Enter(bool readUcs = true)
        {
            DxfFile file = _document.Database.File;
            List<DxfItem> records = ActiveItems(file);

            if (records.Count == 0)
            {
                return;
            }

            Place(file, records, 0);

            if (readUcs)
            {
                _document.Ucs.ReadTile(file, ActiveItems(file)[0], Current.UcsPerViewport);
            }
        }

        /// <summary>
        /// Writes the tiles from <paramref name="from"/> on into the <c>*Active</c> records, each into the one in its place,
        /// with its own settings; records are added and removed only where their number is not the tiles'.
        /// </summary>
        private void Place(DxfFile file, List<DxfItem> records, int from)
        {
            IReadOnlyList<DxfTypedValue> template = file.GroupsOf(records[0]);

            for (int i = from; i < _tiles.Count; i++)
            {
                CadTiledViewport tile = _tiles[i];

                if (i >= records.Count)
                {
                    Add(file, tile.Own ?? template, "*Active", tile);
                    continue;
                }

                List<KeyValuePair<int, string>> values = Values(tile, null);
                var given = new HashSet<int>(values.Select(p => p.Key)) { 2, 70 };

                foreach (DxfTypedValue group in tile.Own ?? Array.Empty<DxfTypedValue>())
                {
                    if (Order.Contains(group.TypeCode) && given.Add(group.TypeCode))
                    {
                        values.Add(new KeyValuePair<int, string>(group.TypeCode, Text(group)));
                    }
                }

                // A tile with no UCS of its own in its record holds the DXF defaults, the World UCS at elevation 0: a group the
                // record it is written into has from another tile is not left standing.
                foreach (int code in UcsCodes)
                {
                    if (file.ValueOf(records[i], code) != null && given.Add(code))
                    {
                        values.Add(new KeyValuePair<int, string>(code, code == 111 || code == 122 ? "1" : "0"));
                    }
                }

                Set(file, records[i], values);
            }

            foreach (DxfItem item in records.Skip(_tiles.Count))
            {
                file.RemoveTableRecord(item, "VPORT");
            }
        }

        /// <summary>Puts back only the saved configurations <see cref="SavedState"/> wrote, keeping the active tiles and their views untouched.</summary>
        private void LoadSaved(string state)
        {
            _saved.Clear();

            foreach (string line in state.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = line.Split('|');
                string key = UnescapeStateName(f[0]);

                if (key.Length == 0)
                {
                    continue;
                }

                if (!_saved.TryGetValue(key, out List<CadTiledViewport> list))
                {
                    _saved[key] = list = new List<CadTiledViewport>();
                }

                list.Add(ParseTile(f));
            }

            _changed = true;
        }

        /// <summary>
        /// Writes the tiles and the configurations into the drawing's VPORT table where they changed since it was read, as
        /// AutoCAD saves them: the current tile into the first <c>*Active</c> record, which keeps the snap and grid, the others
        /// and each configuration as copies of it with their own corners and views.
        /// </summary>
        internal void WriteTo(DxfDatabase database)
        {
            ClipNow();

            // The current tile's record holds the UCS shown, as AutoCAD 2021 saves it with its viewport.
            if (ReferenceEquals(database, _document.Database) && _document.Ucs.ChangedSystem(true) != null)
            {
                Leave(!IsTiled);
            }

            if (IsTiled && ReadView != null)
            {
                ReadView(Current);
                _changed = true;
            }

            bool own = ReferenceEquals(database, _document.Database);

            if (!_changed && (own || !_written))
            {
                return;
            }

            DxfFile file = database.File;
            List<DxfItem> records = file.TableItems("VPORT").Where(i => !i.IsRemoved).ToList();
            DxfItem first = records.FirstOrDefault(i =>
                string.Equals(file.ValueOf(i, 2)?.Trim(), "*Active", StringComparison.OrdinalIgnoreCase)
            );

            if (first == null)
            {
                database.ViewportTable.EnsureActive();
                records = file.TableItems("VPORT").Where(i => !i.IsRemoved).ToList();
                first = records.FirstOrDefault(i =>
                    string.Equals(file.ValueOf(i, 2)?.Trim(), "*Active", StringComparison.OrdinalIgnoreCase)
                );

                if (first == null)
                {
                    return;
                }
            }

            // The records of configurations are written anew; those of the tiles keep their places.
            List<DxfItem> active = ActiveItems(file);

            foreach (DxfItem item in records.Except(active))
            {
                file.RemoveTableRecord(item, "VPORT");
            }

            // The current tile's record holds its settings already, a change since it was last left included.
            file.SetValues(first, Values(Current, null), Order, false);
            IReadOnlyList<DxfTypedValue> template = file.GroupsOf(first);
            Place(file, active, 1);

            foreach (KeyValuePair<string, List<CadTiledViewport>> pair in _saved)
            {
                foreach (CadTiledViewport tile in pair.Value)
                {
                    Add(file, tile.Own ?? template, pair.Key, tile);
                }
            }

            // A copy of the drawing, as the autosave of a waiting command writes, leaves them for the drawing's own next save.
            _changed &= !own;
            _written |= own;
        }

        // The groups of a record that hold its UCS and elevation.
        private static readonly int[] UcsCodes = { 110, 120, 130, 111, 121, 131, 112, 122, 132, 79, 146 };

        // The groups of AcDbViewportTableRecord the tiles write, in the order AutoCAD 2021 gives them.
        internal static readonly IReadOnlyList<int> Order = Array.AsReadOnly(
            new[]
            {
                100,
                100,
                2,
                70,
                10,
                20,
                11,
                21,
                12,
                22,
                13,
                23,
                14,
                24,
                15,
                25,
                16,
                26,
                36,
                17,
                27,
                37,
                40,
                41,
                42,
                43,
                44,
                50,
                51,
                71,
                72,
                73,
                74,
                75,
                76,
                77,
                78,
                281,
                65,
                110,
                120,
                130,
                111,
                121,
                131,
                112,
                122,
                132,
                79,
                146,
                345,
                346,
                348,
                60,
                61,
                292,
                282,
                141,
                142,
                63,
                421,
                431,
                332,
                333,
                361,
            }
        );

        private static void Add(DxfFile file, IReadOnlyList<DxfTypedValue> template, string name, CadTiledViewport tile)
        {
            Dictionary<int, string> values = Values(tile, name).ToDictionary(p => p.Key, p => p.Value);
            var groups = template
                .Where(g => IsData(g.TypeCode))
                .Select(g =>
                    values.TryGetValue(g.TypeCode, out string value)
                        ? new KeyValuePair<int, string>(g.TypeCode, value)
                        : new KeyValuePair<int, string>(g.TypeCode, Text(g))
                )
                .ToList();

            // Each where Order has it, before the first group that comes after it there.
            foreach (int code in Order.Distinct())
            {
                if (values.TryGetValue(code, out string value) && !groups.Any(g => g.Key == code))
                {
                    int rank = Rank(code);
                    int at = groups.FindIndex(g => Rank(g.Key) > rank);
                    groups.Insert(at < 0 ? groups.Count : at, new KeyValuePair<int, string>(code, value));
                }
            }

            file.AddTableRecord("VPORT", "AcDbViewportTableRecord", b =>
            {
                foreach (KeyValuePair<int, string> group in groups)
                {
                    b.Group(group.Key, group.Value);
                }
            });
        }

        // Where Order has a code; a code it has not comes after every one of it.
        private static int Rank(int code)
        {
            for (int i = 0; i < Order.Count; i++)
            {
                if (Order[i] == code)
                {
                    return i;
                }
            }

            return int.MaxValue;
        }

        private static List<KeyValuePair<int, string>> Values(CadTiledViewport tile, string name)
        {
            var values = new List<KeyValuePair<int, string>>();

            if (name != null)
            {
                values.Add(new KeyValuePair<int, string>(2, name));
            }

            void Put(int code, double value) =>
                values.Add(new KeyValuePair<int, string>(code, Numbers.Exact(value + 0.0)));

            Put(10, tile.Left);
            Put(20, tile.Bottom);
            Put(11, tile.Right);
            Put(21, tile.Top);
            Put(12, tile.Center.X);
            Put(22, tile.Center.Y);
            Put(40, tile.Height);
            Put(41, tile.Height > 0.0 ? tile.Width / tile.Height : 1.0);
            Put(43, tile.FrontClipDistance);
            Put(44, tile.BackClipDistance);
            values.Add(new KeyValuePair<int, string>(71, tile.ViewMode.ToString(CultureInfo.InvariantCulture)));
            values.Add(new KeyValuePair<int, string>(65, tile.UcsPerViewport ? "1" : "0"));
            return values;
        }

        private void Read(DxfDatabase database)
        {
            DxfFile file = database.File;

            foreach (DxfItem item in file.TableItems("VPORT").Where(i => !i.IsRemoved))
            {
                string name = file.ValueOf(item, 2)?.Trim() ?? string.Empty;
                double R(int code, double fallback) =>
                    Numbers.TryRead(file.ValueOf(item, code), out double v) && Guard.IsFinite(v) ? v : fallback;
                int Int(int code, int fallback) =>
                    int.TryParse(
                        file.ValueOf(item, code)?.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int v
                    )
                        ? v
                        : fallback;
                double height = R(40, 10.0);
                double width = height * R(41, 1.0);
                bool ucsPerViewport = Int(65, 1) != 0;
                int viewMode = Int(71, 0);
                bool active = string.Equals(name, "*Active", StringComparison.OrdinalIgnoreCase);
                List<CadTiledViewport> list = active ? _tiles : null;

                if (!active && name.Length > 0)
                {
                    if (!_saved.TryGetValue(name, out list))
                    {
                        _saved[name] = list = new List<CadTiledViewport>();
                    }
                }

                if (list == null)
                {
                    continue;
                }

                int id = active ? _tiles.Count + 2 : 0;
                list.Add(
                    new CadTiledViewport(
                        id,
                        R(10, 0.0),
                        R(20, 0.0),
                        R(11, 1.0),
                        R(21, 1.0),
                        new GeoPoint2(R(12, 0.0), R(22, 0.0)),
                        height,
                        width,
                        ucsPerViewport,
                        viewMode
                    )
                    {
                        FrontClipDistance = R(43, 0.0),
                        BackClipDistance = R(44, 0.0),
                        Own = Kept(file, item, null),
                    }
                );
            }

            if (_tiles.Count == 0)
            {
                _tiles.Add(new CadTiledViewport(2, 0.0, 0.0, 1.0, 1.0, GeoPoint2.Origin, 10.0, 10.0));
            }
        }

        private void Change(Action change)
        {
            Leave();
            string before = State();
            string after = null;
            _document.ApplySetting(
                CadDocument.VportsProperty,
                CadDocument.VportsProperty,
                State,
                () =>
                {
                    change();
                    _changed = true;
                    after = State();
                    Enter();
                },
                (document, forward) => document.TiledViewports.Load(forward ? after : before),
                false
            );
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Changes only the saved configurations, keeping the active tiles and every tile's live view untouched.</summary>
        private void ChangeSaved(Action change)
        {
            Leave();
            string before = SavedState();
            string after = null;
            _document.ApplySetting(
                CadDocument.VportsProperty,
                CadDocument.VportsProperty,
                SavedState,
                () =>
                {
                    change();
                    _changed = true;
                    after = SavedState();
                },
                (document, forward) => document.TiledViewports.LoadSaved(forward ? after : before),
                false
            );
        }

        private void KeepCurrentAlone()
        {
            CadTiledViewport current = Current;
            // AutoCAD 2021 numbers the tile left alone 3 when the current one was 2, and 2 for any other.
            CadTiledViewport alone = current.With(current.Id == 2 ? 3 : 2, 0.0, 0.0, 1.0, 1.0);
            Fit(alone, current);
            _tiles.Clear();
            _tiles.Add(alone);
        }

        private void Bring(IReadOnlyList<CadTiledViewport> saved) => Bring(saved, 0);

        /// <summary>Puts saved tiles in place; with a number given (the tile alone), the first takes it and the others the free numbers in order.</summary>
        private void Bring(IReadOnlyList<CadTiledViewport> saved, int firstId)
        {
            _tiles.Clear();
            var used = new HashSet<int>();

            if (firstId >= 2)
            {
                used.Add(firstId);
            }

            for (int i = 0; i < saved.Count; i++)
            {
                CadTiledViewport tile = saved[i];
                int id =
                    firstId >= 2 ? (i == 0 ? firstId : Free(used))
                    : tile.Id >= 2 && used.Add(tile.Id) ? tile.Id
                    : Free(used);
                used.Add(id);
                _tiles.Add(tile.With(id, tile.Left, tile.Bottom, tile.Right, tile.Top));
            }
        }

        /// <summary>Fits the view a tile showed into the shape of the tile made from it, its centre kept, as AutoCAD does.</summary>
        private void Fit(CadTiledViewport tile, CadTiledViewport from)
        {
            double areaAspect = Guard.IsFinite(AreaAspect) && AreaAspect > 0.0 ? AreaAspect : 1.0;
            double tileWidth = Math.Max(1E-9, tile.Right - tile.Left);
            double tileHeight = Math.Max(1E-9, tile.Top - tile.Bottom);
            double aspect = tileWidth * areaAspect / tileHeight;
            double width = from.Width;
            double height = from.Height;

            if (width > height * aspect)
            {
                height = width / aspect;
            }
            else
            {
                width = height * aspect;
            }

            tile.Center = from.Center;
            tile.Width = width;
            tile.Height = height;
        }

        private static int Free(HashSet<int> used)
        {
            int id = 2;

            while (used.Contains(id))
            {
                id++;
            }

            return id;
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 1E-9;

        private static string EscapeStateName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return string.Empty;
            }

            return name.Replace("%", "%25").Replace("|", "%7C").Replace("\r", "%0D").Replace("\n", "%0A");
        }

        private static string UnescapeStateName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.IndexOf('%') < 0)
            {
                return name ?? string.Empty;
            }

            return name.Replace("%0A", "\n").Replace("%0D", "\r").Replace("%7C", "|").Replace("%25", "%");
        }

        private void Write(StringBuilder text, string name, IEnumerable<CadTiledViewport> tiles)
        {
            string escaped = EscapeStateName(name);

            foreach (CadTiledViewport t in tiles)
            {
                text.Append(escaped)
                    .Append('|')
                    .Append(t.Id.ToString(CultureInfo.InvariantCulture))
                    .Append('|')
                    .Append(
                        string.Join(
                            "|",
                            new[]
                            {
                                t.Left,
                                t.Bottom,
                                t.Right,
                                t.Top,
                                t.Center.X,
                                t.Center.Y,
                                t.Height,
                                t.Width,
                            }.Select(v => v.ToString("R", CultureInfo.InvariantCulture))
                        )
                    )
                    .Append('|')
                    .Append(t.UcsPerViewport ? '1' : '0')
                    .Append('|')
                    .Append(t.ViewMode.ToString(CultureInfo.InvariantCulture))
                    .Append('|')
                    .Append(t.FrontClipDistance.ToString("R", CultureInfo.InvariantCulture))
                    .Append('|')
                    .Append(t.BackClipDistance.ToString("R", CultureInfo.InvariantCulture))
                    .Append('|')
                    .Append(_kept.IndexOf(t.Own).ToString(CultureInfo.InvariantCulture))
                    .Append('\n');
            }
        }

        /// <summary>The pieces of a split, as shares of the tile split (left, bottom, right, top), the one that stays current first and the new ones in the order AutoCAD 2021 numbers them.</summary>
        private static List<double[]> Pieces(int count, string arrangement)
        {
            const double Third = 1.0 / 3.0;
            string a = arrangement.ToUpperInvariant();

            switch (count)
            {
                case 2:
                    return a == "HORIZONTAL" ? Rows(new[] { 0.0, 0.5, 1.0, 1.0 }, new[] { 0.0, 0.0, 1.0, 0.5 })
                        : a == "VERTICAL" ? Rows(new[] { 0.5, 0.0, 1.0, 1.0 }, new[] { 0.0, 0.0, 0.5, 1.0 })
                        : null;
                case 3:
                    switch (a)
                    {
                        case "HORIZONTAL":
                            return Rows(
                                new[] { 0.0, 2 * Third, 1.0, 1.0 },
                                new[] { 0.0, 0.0, 1.0, Third },
                                new[] { 0.0, Third, 1.0, 2 * Third }
                            );
                        case "VERTICAL":
                            return Rows(
                                new[] { 2 * Third, 0.0, 1.0, 1.0 },
                                new[] { 0.0, 0.0, Third, 1.0 },
                                new[] { Third, 0.0, 2 * Third, 1.0 }
                            );
                        case "ABOVE":
                            return Rows(
                                new[] { 0.0, 0.5, 1.0, 1.0 },
                                new[] { 0.0, 0.0, 0.5, 0.5 },
                                new[] { 0.5, 0.0, 1.0, 0.5 }
                            );
                        case "BELOW":
                            return Rows(
                                new[] { 0.0, 0.0, 1.0, 0.5 },
                                new[] { 0.5, 0.5, 1.0, 1.0 },
                                new[] { 0.0, 0.5, 0.5, 1.0 }
                            );
                        case "LEFT":
                            return Rows(
                                new[] { 0.0, 0.0, 0.5, 1.0 },
                                new[] { 0.5, 0.5, 1.0, 1.0 },
                                new[] { 0.5, 0.0, 1.0, 0.5 }
                            );
                        case "RIGHT":
                            return Rows(
                                new[] { 0.5, 0.0, 1.0, 1.0 },
                                new[] { 0.0, 0.5, 0.5, 1.0 },
                                new[] { 0.0, 0.0, 0.5, 0.5 }
                            );
                        default:
                            return null;
                    }
                default:
                    // Four: Right and Four: Left of the dialog, as AutoCAD 2021's: a tile three quarters wide, three a quarter
                    // wide and a third high on the side named, the top one of them current.
                    if (a == "RIGHT" || a == "LEFT")
                    {
                        double x0 = a == "RIGHT" ? 0.75 : 0.0;
                        double big = a == "RIGHT" ? 0.0 : 0.25;
                        return Rows(
                            new[] { x0, 2 * Third, x0 + 0.25, 1.0 },
                            new[] { big, 0.0, big + 0.75, 1.0 },
                            new[] { x0, 0.0, x0 + 0.25, Third },
                            new[] { x0, Third, x0 + 0.25, 2 * Third }
                        );
                    }

                    return a.Length > 0
                        ? null
                        : Rows(
                            new[] { 0.5, 0.0, 1.0, 0.5 },
                            new[] { 0.5, 0.5, 1.0, 1.0 },
                            new[] { 0.0, 0.5, 0.5, 1.0 },
                            new[] { 0.0, 0.0, 0.5, 0.5 }
                        );
            }
        }

        private static List<double[]> Rows(params double[][] rows) => new List<double[]>(rows);
    }

    /// <summary>
    /// What VPORTS asks a window for in a layout, AutoCAD's Viewports dialog of one page: the window fills in the configuration
    /// picked, and the command then asks where its viewports go.
    /// </summary>
    internal sealed class CadLayoutViewports
    {
        internal CadLayoutViewports(CadTiledViewports tiles) => Tiles = tiles;

        /// <summary>Gets the tiles of model space, *Active Model Configuration*.</summary>
        internal CadTiledViewports Tiles { get; }

        /// <summary>Gets or sets the viewports picked, as shares of the area they are made in, the one to be current first; null where the dialog was cancelled.</summary>
        internal IReadOnlyList<DisplayBox> Pieces { get; set; }

        /// <summary>Gets or sets the view of each of <see cref="Pieces"/>: a named view of the drawing, else what a new viewport shows.</summary>
        internal IReadOnlyList<string> Views { get; set; }

        /// <summary>Gets or sets the room between two viewports side by side, in the units of the paper.</summary>
        internal double Spacing { get; set; }
    }
}
