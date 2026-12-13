using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Hatch Editor tab with two different hatches selected: a value changed in it reaches both hatches, and every other
    /// setting of each hatch stays its own (a BRICK hatch at scale 50 does not become the ANSI31 at scale 10 beside it).
    /// </summary>
    public sealed class HatchTabMixedSelectionTests
    {
        /// <summary>A plate 100 by 60 hatched ANSI31 at scale 10, and one 100 along hatched BRICK at scale 50, angle 15; both selected.</summary>
        private static MainViewModel TwoHatches(out DxfHatch ansi, out DxfHatch brick)
        {
            var database = new DxfDatabase("AC1027");

            foreach (double x in new[] { 0.0, 200.0 })
            {
                GeoPoint3[] corners =
                {
                    new GeoPoint3(x, 0, 0),
                    new GeoPoint3(x + 100, 0, 0),
                    new GeoPoint3(x + 100, 60, 0),
                    new GeoPoint3(x, 60, 0),
                };

                for (int i = 0; i < 4; i++)
                {
                    database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
                }
            }

            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "two.dxf"));
            model.Document.HatchSettings.Scale = 10;
            model.Execute("HATCH");
            model.Execute("5,5");
            model.Execute(string.Empty);
            model.Document.HatchSettings.PatternName = "BRICK";
            model.Document.HatchSettings.Scale = 50;
            model.Document.HatchSettings.Angle = 15;
            model.Execute("HATCH");
            model.Execute("205,5");
            model.Execute(string.Empty);
            List<DxfHatch> hatches = model.Document.ModelSpace.Block.OfType<DxfHatch>().ToList();
            Assert.Equal(2, hatches.Count);
            ansi = hatches.Single(h => h.PatternName == "ANSI31");
            brick = hatches.Single(h => h.PatternName == "BRICK");
            model.Document.Selection.Set(new[] { ansi.Handle, brick.Handle });
            Assert.True(model.HatchEditorTab.IsTabVisible);
            return model;
        }

        [Fact]
        public void TheAngleChangedInTheHatchEditorTab_ReachesBothHatches_AndKeepsTheirPatternsAndScales()
        {
            MainViewModel model = TwoHatches(out DxfHatch ansi, out DxfHatch brick);

            model.HatchTab.Angle = "45";

            Assert.Equal("ANSI31", ansi.PatternName);
            Assert.Equal("BRICK", brick.PatternName);
            Assert.Equal(10.0, ansi.PatternScale, 9);
            Assert.Equal(50.0, brick.PatternScale, 9);
            Assert.Equal(45.0, ansi.PatternAngle * 180.0 / Math.PI, 9);
            Assert.Equal(45.0, brick.PatternAngle * 180.0 / Math.PI, 9);
        }

        [Fact]
        public void TheScaleChangedInTheHatchEditorTab_ReachesBothHatches_AndKeepsTheirPatternsAndAngles()
        {
            MainViewModel model = TwoHatches(out DxfHatch ansi, out DxfHatch brick);
            double ansiAngle = ansi.PatternAngle;
            double brickAngle = brick.PatternAngle;

            model.HatchTab.Scale = "20";

            Assert.Equal("ANSI31", ansi.PatternName);
            Assert.Equal("BRICK", brick.PatternName);
            Assert.Equal(20.0, ansi.PatternScale, 9);
            Assert.Equal(20.0, brick.PatternScale, 9);
            Assert.Equal(ansiAngle, ansi.PatternAngle, 9);
            Assert.Equal(brickAngle, brick.PatternAngle, 9);
        }

        [Fact]
        public void ThePatternChangedInTheHatchEditorTab_ReachesBothHatches_AndKeepsTheirScalesAndAngles()
        {
            MainViewModel model = TwoHatches(out DxfHatch ansi, out DxfHatch brick);
            double ansiAngle = ansi.PatternAngle;
            double brickAngle = brick.PatternAngle;

            model.HatchTab.PatternChoice = "STARS";

            Assert.Equal("STARS", ansi.PatternName);
            Assert.Equal("STARS", brick.PatternName);
            Assert.Equal(10.0, ansi.PatternScale, 9);
            Assert.Equal(50.0, brick.PatternScale, 9);
            Assert.Equal(ansiAngle, ansi.PatternAngle, 9);
            Assert.Equal(brickAngle, brick.PatternAngle, 9);
        }

        [Fact]
        public void AnEditInTheHatchEditorTab_KeepsTheOriginOfEachHatch()
        {
            MainViewModel model = TwoHatches(out DxfHatch ansi, out DxfHatch brick);
            GeoPoint2 ansiOrigin = CadHatchOrigin.Of(ansi, model.Document);
            GeoPoint2 brickOrigin = CadHatchOrigin.Of(brick, model.Document);

            model.HatchTab.Angle = "45";

            Assert.Equal(ansiOrigin.X, CadHatchOrigin.Of(ansi, model.Document).X, 6);
            Assert.Equal(ansiOrigin.Y, CadHatchOrigin.Of(ansi, model.Document).Y, 6);
            Assert.Equal(brickOrigin.X, CadHatchOrigin.Of(brick, model.Document).X, 6);
            Assert.Equal(brickOrigin.Y, CadHatchOrigin.Of(brick, model.Document).Y, 6);
        }
    }
}
