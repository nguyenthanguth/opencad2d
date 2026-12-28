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

        private const string Notes = "(tblobjname \"STYLE\" \"NOTES\")";

        private const string ActiveStyle =
            "(vla-Item (vla-get-TextStyles (vla-get-ActiveDocument (vlax-get-acad-object))) \"NOTES\")";

        private const string LayerItem =
            "(vla-Item (vla-get-Layers (vla-get-ActiveDocument (vlax-get-acad-object))) \"LY\")";

        // A block for each kind of record its picture is drawn by.
        private static DxfDatabase Records()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTES" });
            database.TextStyleTable["NOTES"].FileName = "txt.shx";
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "LY" });

            DxfBlockTableRecord Block(string name, params DxfEntity[] entities)
            {
                var block = new DxfBlockTableRecord { Name = name };
                database.BlockTable.Add(block);

                foreach (DxfEntity entity in entities)
                {
                    block.AppendEntity(entity);
                }

                return block;
            }

            DxfDBText Word(string style) =>
                new DxfDBText
                {
                    Height = 10,
                    TextString = "UNIT",
                    TextStyleName = style,
                };

            DxfLine Line(string layer) =>
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 10, 0)) { Layer = layer };

            Block("NOTED", Word("NOTES"));
            Block("PLAIN", Word("Standard"));
            Block("ZERO", Line("0"));
            Block("OWN", Line("LY"));
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(0, 0, 0));
            leader.AppendVertex(new GeoPoint3(30, 20, 0));
            Block("POINTED", leader);
            leader.DimensionStyle = "Standard";
            return database;
        }

        /// <summary>The open palette shows each block as the drawing has it after a record its picture is drawn by is written.</summary>
        [Theory]
        [InlineData("NOTED", "-STYLE|NOTES|times.ttf|0|1|0|No|No")]
        [InlineData(
            "NOTED",
            "(entmod (subst (cons 3 \"times.ttf\") (assoc 3 (entget " + Notes + ")) (entget " + Notes + ")))"
        )]
        [InlineData("NOTED", "(vl-load-com)|(vla-put-fontFile " + ActiveStyle + " \"times.ttf\")")]
        [InlineData("PLAIN", "-STYLE|Standard|times.ttf|0|1|0|No|No|No")]
        [InlineData("ZERO", "-LAYER|C|1|0|")]
        [InlineData("OWN", "-LAYER|C|3|LY|")]
        [InlineData("OWN", "(entmod (append (entget (tblobjname \"LAYER\" \"LY\")) (list (cons 62 5))))")]
        [InlineData("OWN", "(vl-load-com)|(vla-put-Color " + LayerItem + " 2)")]
        [InlineData("POINTED", "(progn (setvar \"DIMASZ\" 8.0) (command \"_.-DIMSTYLE\" \"_S\" \"Standard\" \"Y\"))")]
        public void TheTilesFollowARecordWritten_AndItsUndo(string block, string lines) =>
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
                    Assert.True(model.Open(folder.Write("records.dxf", Records())));

                    try
                    {
                        BlocksPalettePictureTests.Type(model, "I");
                        string before = BlocksPalettePictureTests.Shown(window)[block];
                        BlocksPalettePictureTests.Type(model, lines.Split('|'));
                        model.Session.EndCommands(CadEndReason.Cancel);
                        BlocksPalettePictureTests.AssertRight(model, window);
                        Assert.NotEqual(before, BlocksPalettePictureTests.Shown(window)[block]);
                        BlocksPalettePictureTests.Type(model, "U");
                        BlocksPalettePictureTests.AssertRight(model, window);
                        Assert.Equal(before, BlocksPalettePictureTests.Shown(window)[block]);
                    }
                    finally
                    {
                        BlocksPaletteWindow.ClosePalette();
                    }
                }
            });

        [Fact]
        public void TheTilesFollowALinetypeLoadedAgainWithOtherDashes_AndItsUndo() =>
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
                    DxfDatabase database = CadTemplate.CreateMetric();
                    var block = new DxfBlockTableRecord { Name = "DASH" };
                    database.BlockTable.Add(block);
                    block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0)));
                    Assert.True(model.Open(folder.Write("dash.dxf", database)));
                    string lin = System.IO.Path.Combine(folder.FullPath, "own.lin");
                    System.IO.File.WriteAllText(lin, "*OWN,own\nA,2,-2\n");

                    try
                    {
                        BlocksPalettePictureTests.Type(model, "-LINETYPE", "L", "OWN", lin, "");
                        BlocksPalettePictureTests.Type(
                            model,
                            "(progn (setq e (entget (entnext (tblobjname \"BLOCK\" \"DASH\"))))"
                                + " (entmod (append e (list (cons 6 \"OWN\")))))",
                            "I"
                        );
                        string before = BlocksPalettePictureTests.Shown(window)["DASH"];
                        System.IO.File.WriteAllText(lin, "*OWN,own\nA,12,-8\n");
                        BlocksPalettePictureTests.Type(model, "-LINETYPE", "L", "OWN", lin, "Y", "");
                        model.Session.EndCommands(CadEndReason.Cancel);
                        BlocksPalettePictureTests.AssertRight(model, window);
                        Assert.True(
                            before != BlocksPalettePictureTests.Shown(window)["DASH"],
                            string.Join("\n", model.History)
                        );
                        BlocksPalettePictureTests.Type(model, "U");
                        BlocksPalettePictureTests.AssertRight(model, window);
                        Assert.Equal(before, BlocksPalettePictureTests.Shown(window)["DASH"]);
                    }
                    finally
                    {
                        BlocksPaletteWindow.ClosePalette();
                    }
                }
            });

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
