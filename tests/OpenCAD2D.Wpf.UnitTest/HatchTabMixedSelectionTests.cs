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

        /// <summary>
        /// Plates 100 by 60, 200 apart, each hatched with the settings <paramref name="kinds"/> give (from the starting
        /// settings: ANSI31 at scale 1), all selected, in that order: the first is the one the tab shows.
        /// </summary>
        private static MainViewModel Hatched(out DxfHatch[] hatches, params Action<CadHatchSettings>[] kinds)
        {
            var database = new DxfDatabase("AC1027");

            for (int n = 0; n < kinds.Length; n++)
            {
                double x = 200.0 * n;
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
            model.OpenDocument(CadDocument.From(database, "kinds.dxf"));

            for (int n = 0; n < kinds.Length; n++)
            {
                model.Document.HatchSettings = new CadHatchSettings();
                kinds[n](model.Document.HatchSettings);
                model.Execute("HATCH");
                model.Execute((200 * n + 5).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",5");
                model.Execute(string.Empty);
            }

            hatches = model
                .Document.ModelSpace.Block.OfType<DxfHatch>()
                .OrderBy(h => h.Handle, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(kinds.Length, hatches.Length);
            model.Document.Selection.Set(hatches.Select(h => h.Handle).ToArray());
            Assert.True(model.HatchEditorTab.IsTabVisible);
            return model;
        }

        private static void Gradient(CadHatchSettings s)
        {
            s.Type = CadHatchType.Gradient;
            s.GradientName = "GR_LINEAR";
        }

        private static void Solid(CadHatchSettings s) => s.Type = CadHatchType.Solid;

        private static void Ansi31(CadHatchSettings s) => s.PatternName = "ANSI31";

        [Fact]
        public void ThePatternChosenInTheGallery_IsGivenToEveryHatchSelected_AGradientOneBecomingAPattern()
        {
            MainViewModel model = Hatched(out DxfHatch[] hatches, Ansi31, Gradient);
            Assert.False(model.HatchTab.IsGradient);

            model.HatchTab.PatternChoice = "ANSI37";

            foreach (DxfHatch hatch in hatches)
            {
                CadHatchSettings own = CadHatchSettings.Of(hatch);
                Assert.Equal(CadHatchType.Pattern, own.Type);
                Assert.Equal("ANSI37", own.PatternName);
            }
        }

        [Fact]
        public void TheGradientChosenInTheGallery_IsGivenToEveryHatchSelected_APatternOneBecomingAGradient()
        {
            MainViewModel model = Hatched(out DxfHatch[] hatches, Gradient, Ansi31);
            Assert.True(model.HatchTab.IsGradient);

            model.HatchTab.PatternChoice = "GR_CYLIN";

            foreach (DxfHatch hatch in hatches)
            {
                CadHatchSettings own = CadHatchSettings.Of(hatch);
                Assert.Equal(CadHatchType.Gradient, own.Type);
                Assert.Equal("GR_CYLIN", own.GradientName);
            }
        }

        [Fact]
        public void TheTypeChosen_IsGivenToEveryHatchSelected_ComparedByEachHatchsOwnType()
        {
            MainViewModel model = Hatched(out DxfHatch[] hatches, Ansi31, Gradient);

            // The tab shows the first hatch, a pattern; choosing Pattern still turns the gradient one into a pattern.
            model.HatchTab.Type = "Pattern";

            Assert.All(hatches, h => Assert.Equal(CadHatchType.Pattern, CadHatchSettings.Of(h).Type));
        }

        [Fact]
        public void PatternChosenWithAPatternAndASolidHatchSelected_MakesBothPatterns_TheSolidOneANamedPattern()
        {
            MainViewModel model = Hatched(out DxfHatch[] hatches, Ansi31, Solid);

            model.HatchTab.Type = "Pattern";

            foreach (DxfHatch hatch in hatches)
            {
                CadHatchSettings own = CadHatchSettings.Of(hatch);
                Assert.Equal(CadHatchType.Pattern, own.Type);
                Assert.Equal("ANSI31", own.PatternName);
            }
        }

        [Fact]
        public void AColourPickedWithAGradientAndAPatternHatchSelected_GoesWhereEachOnesColourIs()
        {
            MainViewModel model = Hatched(out DxfHatch[] hatches, Gradient, Ansi31);
            model.PickColor = dialog =>
            {
                dialog.Red = 10;
                dialog.Green = 20;
                dialog.Blue = 30;
                return true;
            };
            DxfHatch gradient = hatches.Single(h => CadHatchSettings.Of(h).Type == CadHatchType.Gradient);
            DxfHatch pattern = hatches.Single(h => CadHatchSettings.Of(h).Type == CadHatchType.Pattern);

            model.HatchTab.PickColorCommand.Execute(null);

            Assert.Equal(0x0A141E, pattern.Color.ColorValue);
            Assert.Equal(0x0A141E, CadHatchSettings.Of(gradient).GradientColor1.ColorValue);
            Assert.Equal(CadHatchType.Gradient, CadHatchSettings.Of(gradient).Type);

            model.HatchTab.PickBackgroundCommand.Execute(null);

            Assert.Equal(0x0A141E, pattern.BackgroundColor.ColorValue);
            Assert.Equal(0x0A141E, CadHatchSettings.Of(gradient).GradientColor2.ColorValue);
        }

        [Fact]
        public void OneChangeOnSeveralHatches_IsOneUndoStep()
        {
            MainViewModel model = Hatched(out DxfHatch[] hatches, Ansi31, Gradient);
            model.PickColor = dialog =>
            {
                dialog.Red = 1;
                return true;
            };
            string[] handles = hatches.Select(h => h.Handle).ToArray();
            string Look() =>
                string.Join(
                    "|",
                    handles.Select(h =>
                    {
                        var hatch = (DxfHatch)model.Document.FindEntity(h);
                        CadHatchSettings own = CadHatchSettings.Of(hatch);
                        return own.Type
                            + ","
                            + own.Angle
                            + ","
                            + own.GradientColor1.ColorValue
                            + ","
                            + hatch.Color.IsByLayer
                            + ","
                            + hatch.Color.ColorValue;
                    })
                );
            string start = Look();

            model.HatchTab.Angle = "45";
            Assert.NotEqual(start, Look());
            Assert.True(model.Document.Undo());
            Assert.Equal(start, Look());

            model.HatchTab.PickColorCommand.Execute(null);
            Assert.NotEqual(start, Look());
            Assert.True(model.Document.Undo());
            Assert.Equal(start, Look());
        }
    }
}
