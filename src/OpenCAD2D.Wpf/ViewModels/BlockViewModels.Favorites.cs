using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>What a tile of the Blocks palette stands for.</summary>
    public enum BlockTileKind
    {
        /// <summary>A block, or the whole drawing as one block.</summary>
        Block,

        /// <summary>A favorite folder of drawings.</summary>
        Folder,

        /// <summary>A drawing of a favorite folder.</summary>
        Drawing,
    }

    /// <summary>A row of the palette's tiles, three at most, under its heading where it begins a group.</summary>
    internal sealed class BlockTileRow : List<BlockTileViewModel>
    {
        /// <summary>The words over the row, <c>Folders</c> or <c>Blocks</c> on the Favorites tab; null for none.</summary>
        public string Heading { get; set; }
    }

    public sealed partial class BlockTileViewModel
    {
        private bool _isFavorite;
        private bool _canStar;

        /// <summary>Gets what the tile stands for: a block, a folder or a drawing.</summary>
        public BlockTileKind Kind { get; internal set; }

        /// <summary>Gets the drawing a block is in, the folder, or the drawing's file; null where the block is of no file.</summary>
        public string Path { get; internal set; }

        /// <summary>Gets the third line of a tile of the Favorites tab: where it comes from, or why it cannot be used; null on the other tabs.</summary>
        public string Place { get; internal set; }

        /// <summary>Gets whether a favorite's file, folder or block is not there, its picture grey and nothing to insert.</summary>
        public bool IsMissing { get; internal set; }

        /// <summary>Gets whether the block or the folder is a favorite, which its star says.</summary>
        public bool IsFavorite
        {
            get => _isFavorite;
            internal set
            {
                if (Set(ref _isFavorite, value))
                {
                    Raise(nameof(StarTip));
                }
            }
        }

        /// <summary>Gets whether the star can be clicked: not for a block of a drawing never saved.</summary>
        public bool CanStar
        {
            get => _canStar;
            internal set
            {
                if (Set(ref _canStar, value))
                {
                    Raise(nameof(StarTip));
                }
            }
        }

        /// <summary>Gets whether the tile has a star at all: a block with a name, or a folder.</summary>
        public bool HasStar => Kind == BlockTileKind.Folder || (Kind == BlockTileKind.Block && Name.Length > 0);

        /// <summary>Gets the words of the star, <c>Add DOOR_900 to Favorites</c>, or why it is off.</summary>
        public string StarTip =>
            !CanStar ? "Save the drawing first"
            : IsFavorite ? "Remove " + Name + " from Favorites"
            : "Add " + Name + " to Favorites";
    }

    // The favorites of the palette: the star of a block and of a folder, and the Favorites tab. A favorite block is a drawing's
    // path and a block's name, read again from the drawing each time the tab is made.
    public sealed partial class BlocksPaletteViewModel
    {
        private GlobalSettings _favorites = new GlobalSettings();
        private Func<GlobalSettings> _settings;
        private Action<Action<GlobalSettings>> _change;
        private List<BlockTileViewModel> _favoriteTiles;
        private string _favoriteFolder;

        // What each server of the favorites answered when last asked.
        private readonly Dictionary<string, Task<bool>> _servers = new Dictionary<string, Task<bool>>(
            StringComparer.OrdinalIgnoreCase
        );

        // The drawings the favorite blocks are read from, each once while its file is as it was.
        private readonly Dictionary<string, FavoriteSource> _favoriteSources = new Dictionary<string, FavoriteSource>(
            StringComparer.OrdinalIgnoreCase
        );

        // The pictures of a folder's and a drawing's tile: their lines in the middle of a box of the picture's proportion.
        private static readonly ImageSource FolderPicture = Lines("M3 6h6l2 2h10v11H3z");

        private static readonly ImageSource DrawingPicture = Lines("M6 3h9l4 4v14H6zM14 3v5h5");

        private static ImageSource Lines(string path)
        {
            var drawing = new DrawingGroup();
            // A clear box round the lines, so that they are not stretched to the edges of the picture.
            drawing.Children.Add(
                new GeometryDrawing(
                    Brushes.Transparent,
                    null,
                    new RectangleGeometry(new System.Windows.Rect(-6, -2, 36, 28))
                )
            );
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA4, 0xB1)), 1.4)
            {
                LineJoin = PenLineJoin.Round,
            };
            drawing.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse(path)));
            var picture = new DrawingImage(drawing);
            picture.Freeze();
            return picture;
        }

        private sealed class FavoriteSource
        {
            public DateTime Written;
            public DxfDatabase Database;
            public BlockPictures Pictures;
        }

        /// <summary>Gives the palette the settings that keep the favorites; without it they last as long as the palette.</summary>
        /// <param name="settings">The settings in use.</param>
        /// <param name="change">How a change of them is made and written.</param>
        internal void KeepFavoritesIn(Func<GlobalSettings> settings, Action<Action<GlobalSettings>> change)
        {
            _settings = settings;
            _change = change;
            Relist();
        }

        private GlobalSettings Favorites => _settings?.Invoke() ?? _favorites;

        private void Change(Action<GlobalSettings> change)
        {
            if (_change != null)
            {
                _change(change);
            }
            else
            {
                change(_favorites);
            }
        }

        // The file of the drawing inserted into, where it has one.
        private string OwnFile => Request.Document.HasFile ? Request.Document.FileName : null;

        private bool IsOwnFile(string path) =>
            OwnFile != null && string.Equals(path, OwnFile, StringComparison.OrdinalIgnoreCase);

        /// <summary>Gets whether the Favorites tab is shown.</summary>
        public bool IsFavorites => _tab == "Favorites";

        /// <summary>Gets whether the Favorites tab lists the drawings of one folder, with the Favorites link back.</summary>
        public bool IsFavoriteFolderShown => IsFavorites && _favoriteFolder != null;

        /// <summary>Gets whether the Favorites tab has nothing yet, and says how to add one.</summary>
        public bool HasNoFavorites =>
            IsFavorites
            && _favoriteFolder == null
            && Favorites.FavoriteBlocks.Count == 0
            && Favorites.FavoriteFolders.Count == 0;

        /// <summary>Gets whether the folder of the Other drawing tab can be a favorite: a drawing of a file is shown.</summary>
        public bool CanStarFolder => IsOtherDrawing && OtherFolder != null;

        /// <summary>Gets whether the folder of the Other drawing tab is a favorite.</summary>
        public bool IsFolderFavorite => CanStarFolder && Favorites.IsFavoriteFolder(OtherFolder);

        /// <summary>Gets the words of the folder's star.</summary>
        public string FolderStarTip =>
            !CanStarFolder ? "Save the drawing first"
            : IsFolderFavorite ? "Remove folder from Favorites"
            : "Add folder to Favorites";

        private string OtherFolder =>
            _otherFile == null ? null : System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_otherFile));

        /// <summary>The star of the Other drawing tab: keeps its folder among the favorites, or takes it off.</summary>
        public void ToggleFolderFavorite()
        {
            if (CanStarFolder)
            {
                string folder = OtherFolder;
                Flip(
                    Favorites.IsFavoriteFolder(folder),
                    s => s.AddFavoriteFolder(folder),
                    s => s.RemoveFavoriteFolder(folder)
                );
            }
        }

        /// <summary>The star of a tile: keeps its block or folder among the favorites, or takes it off.</summary>
        /// <param name="tile">The tile.</param>
        public void ToggleFavorite(BlockTileViewModel tile)
        {
            if (tile == null || !tile.HasStar || !tile.CanStar)
            {
                return;
            }

            string path = tile.Path;
            string name = tile.Name;

            if (tile.Kind == BlockTileKind.Folder)
            {
                Flip(tile.IsFavorite, s => s.AddFavoriteFolder(path), s => s.RemoveFavoriteFolder(path));
            }
            else
            {
                Flip(tile.IsFavorite, s => s.AddFavoriteBlock(path, name), s => s.RemoveFavoriteBlock(path, name));
            }
        }

        private void Flip(bool listed, Action<GlobalSettings> add, Action<GlobalSettings> remove)
        {
            Change(listed ? remove : add);
            Relist();
        }

        /// <summary>Says again of the stars shown what they are: the drawing may have been saved under a name since.</summary>
        internal void Restar()
        {
            Star(Tiles);
            RaiseFavorites();
        }

        // The favorites are listed again after a change of them; elsewhere the stars alone change.
        private void Relist()
        {
            _favoriteTiles = null;

            if (IsFavorites)
            {
                Refill();
            }
            else
            {
                Star(Tiles);
                RaiseFavorites();
            }
        }

        private void RaiseFavorites()
        {
            Raise(nameof(IsFavorites));
            Raise(nameof(IsFavoriteFolderShown));
            Raise(nameof(HasNoFavorites));
            Raise(nameof(CanStarFolder));
            Raise(nameof(IsFolderFavorite));
            Raise(nameof(FolderStarTip));
        }

        /// <summary>Gets whether Redefine is offered: a favorite block of another drawing whose name the drawing has a block of.</summary>
        /// <param name="tile">The tile.</param>
        /// <returns>Whether it can redefine.</returns>
        public bool CanRedefine(BlockTileViewModel tile) =>
            IsFavorites
            && tile != null
            && tile.Kind == BlockTileKind.Block
            && !tile.IsMissing
            && !IsOwnFile(tile.Path)
            && Request.Document.Database.BlockTable.Has(tile.Name)
            && !Request.Document.Database.BlockTable[tile.Name].IsLayout;

        /// <summary>The Favorites link: back from a folder's drawings to the favorites.</summary>
        public void ShowFavorites()
        {
            _favoriteFolder = null;
            Relist();
        }

        // A tile of a folder lists its drawings, one of a drawing opens it on Other drawing; true where the tile was either.
        private bool Entered(BlockTileViewModel tile)
        {
            if (tile.Kind == BlockTileKind.Folder)
            {
                _favoriteFolder = tile.Path;
                Refill();
                return true;
            }

            if (tile.Kind == BlockTileKind.Drawing)
            {
                OpenOther(tile.Path);
                return true;
            }

            return false;
        }

        // Says of each tile of a block whether it is a favorite, and whether it can be: the drawing it is in has a file.
        private void Star(IEnumerable<BlockTileViewModel> tiles)
        {
            if (IsFavorites)
            {
                return;
            }

            string file = IsOtherDrawing ? _otherFile : OwnFile;
            file = file == null ? null : System.IO.Path.GetFullPath(file);

            foreach (BlockTileViewModel tile in tiles.Where(t => t.HasStar))
            {
                tile.Path = file;
                tile.CanStar = file != null;
                tile.IsFavorite = file != null && Favorites.IsFavoriteBlock(file, tile.Name);
            }
        }

        private IEnumerable<BlockTileViewModel> FavoriteTiles()
        {
            if (_favoriteTiles == null)
            {
                _favoriteTiles = new List<BlockTileViewModel>();

                foreach (string folder in Favorites.FavoriteFolders)
                {
                    bool there = Answers(folder) && Directory.Exists(folder);
                    string name = System.IO.Path.GetFileName(folder.TrimEnd('\\', '/'));
                    _favoriteTiles.Add(
                        new BlockTileViewModel(name.Length == 0 ? folder : name, folder, n => FolderPicture)
                        {
                            Kind = BlockTileKind.Folder,
                            Path = folder,
                            Place = there ? folder : "Folder not found",
                            IsMissing = !there,
                            IsFavorite = true,
                            CanStar = true,
                        }
                    );
                }

                _favoriteTiles.AddRange(Favorites.FavoriteBlocks.Select(FavoriteTile));
            }

            return _favoriteTiles;
        }

        private BlockTileViewModel FavoriteTile(GlobalFavoriteBlock favorite)
        {
            DxfDatabase database = null;
            BlockPictures pictures = null;
            string problem = null;

            if (IsOwnFile(favorite.Path))
            {
                // The drawing inserted into is read as it stands, its edits not yet saved with it.
                database = Request.Document.Database;
                pictures = _currentPictures.IsOf(database)
                    ? _currentPictures
                    : new BlockPictures(database, Request.Document.Fonts, 72, 56);
            }
            else if (!Answers(favorite.Path) || !File.Exists(favorite.Path))
            {
                problem = "File not found";
            }
            else if (SourceOf(favorite.Path) is FavoriteSource source)
            {
                database = source.Database;
                pictures = source.Pictures;
            }
            else
            {
                problem = "File cannot be read";
            }

            DxfBlockTableRecord record = null;

            if (database != null)
            {
                // Asked by its name, not looked for in the list of all of them: 500 favorites of a drawing of 2,000 blocks
                // took 3 s so. What CadBlocks.Named leaves out is no favorite.
                record = database.BlockTable.Has(favorite.Block) ? database.BlockTable[favorite.Block] : null;

                if (
                    record != null
                    && (
                        record.IsLayout
                        || record.IsAnonymous
                        || record.IsFromExternalReference
                        || record.Name.StartsWith("*", StringComparison.Ordinal)
                    )
                )
                {
                    record = null;
                }

                problem = record == null ? "Block not found" : null;
            }

            return new BlockTileViewModel(
                record?.Name ?? favorite.Block,
                record?.Comments ?? favorite.Path,
                record == null ? (Func<string, System.Windows.Media.ImageSource>)(n => null) : pictures.Draw,
                record == null ? null : pictures
            )
            {
                Path = favorite.Path,
                Place = problem ?? System.IO.Path.GetFileName(favorite.Path),
                IsMissing = problem != null,
                IsFavorite = true,
                CanStar = true,
            };
        }

        // A server that does not answer is given up by Windows after some 20 s. It is asked off the window's thread, which
        // waits half a second for it, once: until it answers, its favorites are not found.
        private bool Answers(string path)
        {
            string root;

            try
            {
                root = System.IO.Path.GetPathRoot(path);

                if (
                    string.IsNullOrEmpty(root)
                    || (
                        !root.StartsWith(@"\\", StringComparison.Ordinal)
                        && new DriveInfo(root).DriveType != DriveType.Network
                    )
                )
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                return true;
            }

            if (_servers.TryGetValue(root, out Task<bool> asked) && !(asked.IsCompleted && !asked.Result))
            {
                return asked.IsCompleted;
            }

            _servers[root] = asked = Task.Run(() => Directory.Exists(root));
            return asked.Wait(500) && asked.Result;
        }

        // The drawing of a file, read again only where the file was written since; null where it cannot be read.
        private FavoriteSource SourceOf(string path)
        {
            DateTime written = File.GetLastWriteTimeUtc(path);

            if (_favoriteSources.TryGetValue(path, out FavoriteSource known) && known.Written == written)
            {
                return known;
            }

            known?.Pictures.Stop();
            _favoriteSources.Remove(path);
            DxfDatabase database = ReadDrawing(path);

            if (database == null)
            {
                return null;
            }

            var source = new FavoriteSource
            {
                Written = written,
                Database = database,
                Pictures = new BlockPictures(database, Request.Document.Fonts, 72, 56),
            };
            _favoriteSources.Add(path, source);
            return source;
        }

        // The DWG and DXF files of a favorite folder, by name.
        private IEnumerable<BlockTileViewModel> DrawingTiles(string folder)
        {
            string[] files;

            try
            {
                files = Directory.GetFiles(folder);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn("BlocksPaletteViewModel: the folder " + folder + " was not listed.", exception);
                return new BlockTileViewModel[0];
            }

            return files
                .Where(CadDrawingFile.IsDrawingName)
                .OrderBy(System.IO.Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(System.IO.Path.GetFileName, StringComparer.Ordinal)
                .Select(f => new BlockTileViewModel(System.IO.Path.GetFileName(f), f, n => DrawingPicture)
                {
                    Kind = BlockTileKind.Drawing,
                    Path = f,
                });
        }

        // The line over the tiles of the Favorites tab: "2 folders · 3 blocks", or the folder shown and its drawings.
        private string FavoritesText()
        {
            if (_favoriteFolder != null)
            {
                return _favoriteFolder + " · " + Counted(Tiles.Count, "drawing");
            }

            if (HasNoFavorites)
            {
                return "No favorites";
            }

            return Counted(Favorites.FavoriteFolders.Count, "folder")
                + " · "
                + Counted(Favorites.FavoriteBlocks.Count, "block");
        }

        private static string Counted(int count, string what) =>
            count.ToString(CultureInfo.InvariantCulture) + " " + what + (count == 1 ? string.Empty : "s");
    }
}
