using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The favorites of the Blocks palette (design boards BlocksPalette...): the star on a block and on a folder, the
    /// Favorites tab, what its tiles say of a file or a block that is gone, and its menu: Insert, Redefine, Remove.
    /// </summary>
    public sealed class BlocksPaletteFavoritesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder.FullPath, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static DxfDatabase Database(double radius, params string[] blocks)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            foreach (string block in blocks)
            {
                var record = new DxfBlockTableRecord { Name = block, Units = DxfUnits.Millimeters };
                database.BlockTable.Add(record);
                record.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), radius));
            }

            return database;
        }

        private MainViewModel Open(string name, params string[] blocks)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write(name, Database(10.0, blocks))));
            return model;
        }

        private static BlocksPaletteViewModel Palette(MainViewModel model) => model.NewBlocksPalette();

        private static BlockTileViewModel Tile(BlocksPaletteViewModel palette, string name) =>
            palette.Tiles.Single(t => t.Name == name);

        private static string[] Lines(BlocksPaletteViewModel palette) =>
            palette.Tiles.Select(t => t.Name + " / " + t.Place).ToArray();

        private static double Radius(MainViewModel model, string block) =>
            model.Document.Database.BlockTable[block].OfType<DxfCircle>().Single().Radius;

        [Fact]
        public void TheStarOfABlockPutsItOnTheFavoritesTabAndInTheSettingsFile()
        {
            MainViewModel model = Open("plan.dxf", "GB", "NORTH");
            BlocksPaletteViewModel palette = Palette(model);
            Assert.Equal(new[] { "Current drawing", "Recent", "Favorites", "Other drawing" }, palette.Tabs);
            BlockTileViewModel tile = Tile(palette, "GB");
            Assert.True(tile.HasStar);
            Assert.True(tile.CanStar);
            Assert.False(tile.IsFavorite);
            Assert.Equal("Add GB to Favorites", tile.StarTip);

            palette.ToggleFavorite(tile);

            Assert.True(tile.IsFavorite);
            Assert.Equal("Remove GB from Favorites", tile.StarTip);
            GlobalFavoriteBlock kept = Assert.Single(GlobalSettings.Load(model.SettingsPath).FavoriteBlocks);
            Assert.Equal(model.Document.FileName, kept.Path);
            Assert.Equal("GB", kept.Block);
            palette.Tab = "Favorites";
            Assert.Equal(new[] { "GB / plan.dxf" }, Lines(palette));
            Assert.Equal("0 folders · 1 block", palette.SourceText);

            palette.ToggleFavorite(Tile(palette, "GB"));
            Assert.Empty(palette.Tiles);
            Assert.True(palette.HasNoFavorites);
            Assert.Equal("No favorites", palette.SourceText);
            Assert.Empty(GlobalSettings.Load(model.SettingsPath).FavoriteBlocks);
        }

        [Fact]
        public void ABlockOfADrawingNeverSavedCannotBeAFavorite()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.OpenDocument(CadDocument.From(Database(10.0, "GB"), string.Empty));
            BlocksPaletteViewModel palette = Palette(model);
            BlockTileViewModel tile = Tile(palette, "GB");

            Assert.False(tile.CanStar);
            Assert.Equal("Save the drawing first", tile.StarTip);
            palette.ToggleFavorite(tile);
            Assert.Empty(model.Settings.FavoriteBlocks);
        }

        [Fact]
        public void TheFolderStarOfOtherDrawingKeepsTheFolderAndItsTileListsTheDrawings()
        {
            string library = Path.Combine(_folder.FullPath, "Library");
            Directory.CreateDirectory(library);
            Database(1.0, "A").Save(Path.Combine(library, "Symbols.dxf"));
            Database(1.0, "B").Save(Path.Combine(library, "Doors.dxf"));
            File.WriteAllText(Path.Combine(library, "notes.txt"), "not a drawing");
            MainViewModel model = Open("plan.dxf");
            BlocksPaletteViewModel palette = Palette(model);
            Assert.False(palette.CanStarFolder);
            Assert.True(palette.OpenOther(Path.Combine(library, "Doors.dxf")));
            Assert.True(palette.CanStarFolder);
            Assert.False(palette.IsFolderFavorite);

            palette.ToggleFolderFavorite();

            Assert.True(palette.IsFolderFavorite);
            Assert.Equal("Remove folder from Favorites", palette.FolderStarTip);
            palette.Tab = "Favorites";
            BlockTileViewModel folder = Assert.Single(palette.Tiles);
            Assert.Equal(BlockTileKind.Folder, folder.Kind);
            Assert.Equal("Library", folder.Name);
            Assert.Equal(library, folder.Place);
            Assert.Equal("1 folder · 0 blocks", palette.SourceText);

            Assert.False(palette.Choose(folder));
            Assert.True(palette.IsFavoriteFolderShown);
            Assert.Equal(new[] { "Doors.dxf", "Symbols.dxf" }, palette.Tiles.Select(t => t.Name));
            Assert.Equal(library + " · 2 drawings", palette.SourceText);
            palette.Filter = "sym";
            Assert.Equal(new[] { "Symbols.dxf" }, palette.Tiles.Select(t => t.Name));
            palette.Filter = string.Empty;

            Assert.False(palette.Choose(palette.Tiles[1]));
            Assert.Equal("Other drawing", palette.Tab);
            Assert.Equal(new[] { string.Empty, "A" }, palette.Tiles.Select(t => t.Name));
            palette.Tab = "Favorites";
            Assert.True(palette.IsFavoriteFolderShown);
            palette.ShowFavorites();
            Assert.False(palette.IsFavoriteFolderShown);
            Assert.Equal(new[] { "Library" }, palette.Tiles.Select(t => t.Name));
        }

        [Fact]
        public void AFileGoneRenamedOrWithoutTheBlockSaysSoAndOnlyRemoveWorks()
        {
            string library = _folder.Write("lib.dxf", Database(5.0, "A", "B"));
            MainViewModel model = Open("plan.dxf");
            model.ChangeSettings(
                s =>
                {
                    s.AddFavoriteBlock(library, "A");
                    s.AddFavoriteBlock(library, "GONE");
                    s.AddFavoriteBlock(Path.Combine(_folder.FullPath, "moved.dxf"), "A");
                    s.AddFavoriteBlock(_folder.WriteText("broken.dxf", "not a drawing at all"), "A");
                    s.AddFavoriteFolder(Path.Combine(_folder.FullPath, "nowhere"));
                },
                "a test"
            );
            BlocksPaletteViewModel palette = Palette(model);
            palette.Tab = "Favorites";

            Assert.Equal(
                new[]
                {
                    "nowhere / Folder not found",
                    "A / lib.dxf",
                    "GONE / Block not found",
                    "A / File not found",
                    "A / File cannot be read",
                },
                Lines(palette)
            );
            Assert.Equal(new[] { true, false, true, true, true }, palette.Tiles.Select(t => t.IsMissing));
            Assert.False(palette.Choose(palette.Tiles[2]));
            Assert.False(palette.Choose(palette.Tiles[3]));
            Assert.False(palette.CanRedefine(palette.Tiles[3]));
            palette.ToggleFavorite(palette.Tiles[3]);
            Assert.Equal(4, palette.Tiles.Count);

            // The filter reads the names of folders and blocks alike.
            palette.Filter = "no";
            Assert.Equal(new[] { "nowhere" }, palette.Tiles.Select(t => t.Name));
        }

        [Fact]
        public void ABlockOfAFavoriteIsInsertedFromItsFileAsItIsNow()
        {
            string library = _folder.Write("lib.dxf", Database(5.0, "A"));
            MainViewModel model = Open("plan.dxf");
            model.ChangeSettings(s => s.AddFavoriteBlock(library, "a"), "a test");
            BlocksPaletteViewModel palette = Palette(model);
            palette.Tab = "Favorites";
            BlockTileViewModel tile = Tile(palette, "A");

            // The file written again after the tab was listed: what is inserted is what it holds.
            Database(7.0, "A").Save(library);
            Assert.True(palette.Choose(tile));
            Assert.Equal(library, palette.Request.FileName);
            Assert.Equal("A", palette.Request.Name);
            model.InsertFromPalette(palette.Request);
            model.Execute("0,0");

            Assert.Equal(7.0, Radius(model, "A"), 9);
            Assert.Single(model.Document.ModelSpace.Block.OfType<DxfBlockReference>());
        }

        [Fact]
        public void RedefineTakesTheFilesDefinitionPlacesNothingAndUndoes()
        {
            string library = _folder.Write("lib with space.dxf", Database(5.0, "GB"));
            MainViewModel model = Open("plan.dxf", "GB");
            model.ChangeSettings(
                s =>
                {
                    s.AddFavoriteBlock(library, "GB");
                    s.AddFavoriteBlock(model.Document.FileName, "GB");
                },
                "a test"
            );
            BlocksPaletteViewModel palette = Palette(model);
            palette.Tab = "Favorites";
            Assert.True(palette.CanRedefine(palette.Tiles[0]));
            // The drawing's own block has nothing to take.
            Assert.False(palette.CanRedefine(palette.Tiles[1]));
            Assert.True(palette.Choose(palette.Tiles[1]));
            Assert.Null(palette.Request.FileName);

            model.RedefineFromFavorite(library, "GB");

            Assert.False(model.Session.IsRunning);
            Assert.Equal(5.0, Radius(model, "GB"), 9);
            Assert.Empty(model.Document.ModelSpace.Block.OfType<DxfBlockReference>());
            model.Execute("U");
            Assert.Equal(10.0, Radius(model, "GB"), 9);
            model.Execute("REDO");
            Assert.Equal(5.0, Radius(model, "GB"), 9);
        }

        [Fact]
        public void TheWindowShowsTheStarTheTabAndTheMenu()
        {
            string library = _folder.Write("lib.dxf", Database(5.0, "A"));
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                MainViewModel model = Open("plan.dxf", "GB");
                BlocksPaletteViewModel palette = Palette(model);
                var window = new BlocksPaletteWindow(palette);

                try
                {
                    var root = (FrameworkElement)window.Content;

                    void Layout()
                    {
                        root.Measure(new Size(440, 800));
                        root.Arrange(new Rect(0, 0, 440, 800));
                        root.UpdateLayout();
                    }

                    System.Windows.Controls.Primitives.ToggleButton Named(string name) =>
                        RibbonWave4Harness
                            .Descendants(root)
                            .OfType<System.Windows.Controls.Primitives.ToggleButton>()
                            .Single(b => b.Name == name);

                    List<string> Menu(BlockTileViewModel tile)
                    {
                        var menu = new ContextMenu();
                        window.Fill(menu, tile);
                        return menu
                            .Items.OfType<MenuItem>()
                            .Select(i => (string)i.Header + (i.IsEnabled ? string.Empty : " (off)"))
                            .ToList();
                    }

                    Layout();
                    // The star shows on the tile pointed at or focused alone, until the block is a favorite.
                    Assert.Equal(Visibility.Collapsed, Named("Star").Visibility);
                    Assert.Equal(new[] { "Insert", "Add to Favorites" }, Menu(Tile(palette, "GB")));
                    palette.ToggleFavorite(Tile(palette, "GB"));
                    Layout();
                    Assert.Equal(Visibility.Visible, Named("Star").Visibility);
                    Assert.Equal(new[] { "Insert", "Remove from Favorites" }, Menu(Tile(palette, "GB")));

                    model.ChangeSettings(s => s.AddFavoriteBlock(library, "A"), "a test");
                    palette.Tab = "Favorites";
                    Layout();
                    Assert.Equal(
                        new[] { "Insert", "Redefine (off)", "Remove from Favorites" },
                        Menu(Tile(palette, "A"))
                    );
                    Assert.Contains(RibbonWave4Harness.Descendants(root).OfType<TextBlock>(), t =>
                        t.Text == "Blocks" && t.Visibility == Visibility.Visible
                    );

                    palette.ToggleFavorite(Tile(palette, "A"));
                    palette.ToggleFavorite(Tile(palette, "GB"));
                    Layout();
                    Assert.Contains(RibbonWave4Harness.Descendants(root).OfType<TextBlock>(), t =>
                        t.Text == "No favorites yet" && t.IsVisible == false && t.Visibility == Visibility.Visible
                    );
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }
}
