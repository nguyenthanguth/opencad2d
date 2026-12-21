using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Blocks palette's scale kind: Uniform Scale puts one value on X, Y and Z, Scale gives three boxes, so that a door
    /// mirrored (X -1, Y 1) is placed in one go.
    /// </summary>
    public class BlocksPaletteScaleTests
    {
        private static MainViewModel Open(TestFolder folder)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.WriteText("plan.dxf", CadTemplate.CreateMetric().ToText())));
            model.Execute("-B");
            model.Execute("DOOR");
            model.Execute("0,0");
            model.Execute(string.Empty);
            return model;
        }

        [Fact]
        public void PickingScaleShowsThreeBoxes_AndUniformScaleShowsOne()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                var palette = new BlocksPaletteViewModel(new CadInsertRequest(model.Document), null);

                Assert.Equal(new[] { "Uniform Scale", "Scale" }, palette.ScaleKinds.ToArray());
                Assert.Equal("Uniform Scale", palette.ScaleKind);
                Assert.False(palette.IsScaleSeparate);
                Assert.True(palette.IsScaleUniform);

                palette.ScaleKind = "Scale";

                Assert.True(palette.IsScaleSeparate);
                Assert.False(palette.IsScaleUniform);
                Assert.Equal("1", palette.ScaleX);
                Assert.Equal("1", palette.ScaleY);
                Assert.Equal("1", palette.ScaleZ);

                palette.ScaleKind = "Uniform Scale";

                Assert.False(palette.IsScaleSeparate);
            }
        }

        [Fact]
        public void ScaleWithXMinusOneAndYOne_InsertsAMirroredBlock()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                model.ShowBlocksPalette = palette =>
                {
                    palette.ScaleKind = "Scale";
                    palette.ScaleX = "-1";
                    palette.ScaleY = "1";
                    palette.ScaleZ = "1";
                    Assert.True(palette.Choose(palette.Tiles[0]));
                    return true;
                };

                model.Execute("I");
                model.Execute("500,500");

                DxfBlockReference placed = model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Last();
                Assert.Equal(new GeoVector3(-1, 1, 1), placed.ScaleFactors);
            }
        }

        [Fact]
        public void UniformScalePutsTheValueOnX_Y_AndZ()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                model.ShowBlocksPalette = palette =>
                {
                    palette.ScaleKind = "Scale";
                    palette.ScaleX = "5";
                    palette.ScaleY = "6";
                    palette.ScaleZ = "7";
                    palette.ScaleKind = "Uniform Scale";
                    palette.Scale = "2";
                    Assert.True(palette.Choose(palette.Tiles[0]));
                    return true;
                };

                model.Execute("I");
                model.Execute("500,500");

                DxfBlockReference placed = model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Last();
                Assert.Equal(new GeoVector3(2, 2, 2), placed.ScaleFactors);
            }
        }

        [Fact]
        public void ScaleRefusesANoughtOrAWordInAnyOfTheThreeBoxes_AndTheKindAndValuesAreKeptWhileTheModelLives()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                var palette = new BlocksPaletteViewModel(new CadInsertRequest(model.Document), null);
                palette.ScaleKind = "Scale";

                foreach (string bad in new[] { "0", "abc", "" })
                {
                    palette.ScaleX = "2";
                    palette.ScaleY = "2";
                    palette.ScaleZ = "2";
                    palette.ScaleY = bad;
                    Assert.False(palette.Choose(palette.Tiles[0]));
                    palette.ScaleY = "2";
                    palette.ScaleZ = bad;
                    Assert.False(palette.Choose(palette.Tiles[0]));
                    palette.ScaleZ = "2";
                    palette.ScaleX = bad;
                    Assert.False(palette.Choose(palette.Tiles[0]));
                }

                palette.ScaleX = "-3";
                palette.ScaleY = "4";
                palette.ScaleZ = "5";
                Assert.True(palette.Choose(palette.Tiles[0]));
                Assert.Equal(new GeoVector3(-3, 4, 5), palette.Request.Scale);
                Assert.Equal("Scale", palette.ScaleKind);
                Assert.Equal("-3", palette.ScaleX);
            }
        }

        [Fact]
        public void WithTheScaleCheckBoxOn_XIsAskedThenY()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                model.ShowBlocksPalette = palette =>
                {
                    palette.ScaleKind = "Scale";
                    palette.SpecifyScaleOnScreen = true;
                    Assert.True(palette.Choose(palette.Tiles[0]));
                    return true;
                };

                model.Execute("I");
                model.Execute("500,500");
                Assert.Contains("X scale factor", model.Session.PromptText, StringComparison.Ordinal);
                model.Execute("-1");
                Assert.Contains("Y scale factor", model.Session.PromptText, StringComparison.Ordinal);
                model.Execute("1");

                DxfBlockReference placed = model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Last();
                Assert.Equal(-1.0, placed.ScaleFactors.X, 12);
                Assert.Equal(1.0, placed.ScaleFactors.Y, 12);
            }
        }

        [Fact]
        public void ABlockThatScalesOnlyUniformly_TakesXOnAllThreeAxes_WhateverTheKind()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                model.Document.Database.BlockTable["DOOR"].BlockScaling = DxfBlockScaling.Uniform;
                model.ShowBlocksPalette = palette =>
                {
                    palette.ScaleKind = "Scale";
                    palette.ScaleX = "-2";
                    palette.ScaleY = "1";
                    palette.ScaleZ = "3";
                    Assert.True(palette.Choose(palette.Tiles[0]));
                    return true;
                };

                model.Execute("I");
                model.Execute("500,500");

                DxfBlockReference placed = model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Last();
                Assert.Equal(new GeoVector3(-2, -2, -2), placed.ScaleFactors);
            }
        }

        [Fact]
        public void WithTheScaleCheckBoxOn_AWordOrANoughtInTheUnusedBoxesDoesNotRefuseTheBlock()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                var palette = new BlocksPaletteViewModel(new CadInsertRequest(model.Document), null)
                {
                    ScaleKind = "Scale",
                    ScaleX = "abc",
                    ScaleY = "0",
                    ScaleZ = string.Empty,
                    SpecifyScaleOnScreen = true,
                };

                Assert.True(palette.Choose(palette.Tiles[0]));
                Assert.Equal(new GeoVector3(1, 1, 1), palette.Request.Scale);

                palette.ScaleKind = "Uniform Scale";
                palette.Scale = "x";

                Assert.True(palette.Choose(palette.Tiles[0]));

                palette.SpecifyScaleOnScreen = false;

                Assert.False(palette.Choose(palette.Tiles[0]));
            }
        }
    }
}
