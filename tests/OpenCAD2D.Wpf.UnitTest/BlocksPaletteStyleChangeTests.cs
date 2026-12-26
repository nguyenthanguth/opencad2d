using System.Linq;
using System.Windows.Interop;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The open Blocks palette after a text style is changed: its pictures hold the words as the style draws them.</summary>
    public sealed class BlocksPaletteStyleChangeTests
    {
        // Asserted with the step's name: the line of a failure in a Release build does not tell which step it was.
        private static void Again(BlockTileViewModel before, BlockTileViewModel now, string step) =>
            Assert.False(ReferenceEquals(before, now), "The tile was not made again " + step + ".");

        [Fact]
        public void TheOpenBlocksPaletteDrawsItsPicturesAgain_AfterATextStyleChange_ItsUndoAndRedo_AndNotAfterAStyleAdded()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    BlocksPaletteWindow window = null;
                    var model = new MainViewModel
                    {
                        SettingsPath = System.IO.Path.Combine(folder.FullPath, "settings.json"),
                    };
                    model.ShowBlocksPalette = palette =>
                    {
                        window = BlocksPaletteWindow.Open(null, model, palette, w =>
                            new WindowInteropHelper(w).EnsureHandle()
                        );
                        return true;
                    };
                    var database = TestFiles.Room(out _, out _);
                    var block = new DxfBlockTableRecord { Name = "UNIT" };
                    database.BlockTable.Add(block);
                    block.AppendEntity(
                        new DxfDBText
                        {
                            Position = new GeoPoint3(0, 0, 0),
                            Height = 10,
                            TextString = "UNIT",
                        }
                    );
                    Assert.True(model.Open(folder.Write("blocks.dxf", database)));

                    try
                    {
                        model.Execute("INSERT");
                        ColorBoxMoreColorsReopenTests.Drain();
                        BlockTileViewModel Tile() => window.Model.Tiles.Single(t => t.Name == "UNIT");
                        BlockTileViewModel first = Tile();

                        Assert.True(CadTextStyleEditor.Add(model.Document, "OTHER", null).Succeeded);
                        ColorBoxMoreColorsReopenTests.Drain();
                        Assert.Same(first, Tile());

                        CadTextStyleSettings wide = CadTextStyleSettings.Of(
                            model.Document.Database.TextStyleTable["Standard"]
                        );
                        wide.WidthFactor = 2.0;
                        Assert.True(CadTextStyleEditor.Apply(model.Document, "Standard", wide).Succeeded);
                        ColorBoxMoreColorsReopenTests.Drain();
                        BlockTileViewModel changed = Tile();
                        Again(first, changed, "after Apply");

                        model.Execute("U");
                        ColorBoxMoreColorsReopenTests.Drain();
                        BlockTileViewModel undone = Tile();
                        Again(changed, undone, "after U");

                        model.Execute("REDO");
                        ColorBoxMoreColorsReopenTests.Drain();
                        BlockTileViewModel redone = Tile();
                        Again(undone, redone, "after REDO");

                        model.Execute(
                            "(entmod (subst (cons 41 3.0) (assoc 41 (entget (tblobjname \"STYLE\" \"Standard\")))"
                                + " (entget (tblobjname \"STYLE\" \"Standard\"))))"
                        );
                        ColorBoxMoreColorsReopenTests.Drain();
                        Assert.Equal(3.0, model.Document.Database.TextStyleTable["Standard"].XScale, 9);
                        Again(redone, Tile(), "after entmod");
                    }
                    finally
                    {
                        BlocksPaletteWindow.ClosePalette();
                    }
                }
            });
        }
    }
}
