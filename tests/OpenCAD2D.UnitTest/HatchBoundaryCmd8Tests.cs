using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The hatch and boundary commands against AutoCAD 2021 (package cmd8): the ISO patterns under AutoCAD's names, -BOUNDARY
    /// collecting its areas until Enter, the boundary -HATCH retains as a region or the polyline PLINETYPE asks, and -HATCH
    /// taking the settings as they are when it makes the hatch. The retained boundary and the transparent 'HPSCALE were read
    /// from AutoCAD 2021's console; its -BOUNDARY returns at once there, so that one follows AutoCAD's documented behaviour.
    /// </summary>
    public sealed class HatchBoundaryCmd8Tests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        /// <summary>A drawing of four lines round each square given, by its least corner and side.</summary>
        private static CadDocument Squares(params double[] squares)
        {
            var database = new DxfDatabase("AC1027");

            for (int s = 0; s + 2 < squares.Length; s += 3)
            {
                double x = squares[s];
                double y = squares[s + 1];
                double side = squares[s + 2];
                GeoPoint3[] corners =
                {
                    new GeoPoint3(x, y, 0),
                    new GeoPoint3(x + side, y, 0),
                    new GeoPoint3(x + side, y + side, 0),
                    new GeoPoint3(x, y + side, 0),
                };

                for (int i = 0; i < 4; i++)
                {
                    database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
                }
            }

            return CadDocument.From(database, "squares.dxf");
        }

        private static List<DxfUnknownEntity> Regions(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfUnknownEntity>().Where(e => e.DxfName == "REGION").ToList();

        private static DxfHatch OnlyHatch(CadDocument document) => Assert.Single(All<DxfHatch>(document.ModelSpace));

        #region F-06 the ISO hatch patterns

        [Fact]
        public void TheIsoPatterns_AreNamedAsAutoCadNamesThem_AcadIso02W100ToAcadIso15W100()
        {
            string[] wanted = Enumerable.Range(2, 14).Select(i => "ACAD_ISO" + i.ToString("00") + "W100").ToArray();

            Assert.Equal(48, CadPatternFile.BuiltIn.Count);
            Assert.Equal(
                wanted,
                CadPatternFile.BuiltIn.Select(p => p.Name).Where(n => n.IndexOf("ISO", StringComparison.Ordinal) >= 0)
            );
            Assert.All(wanted, n => Assert.NotNull(CadPatternFile.FindBuiltIn(n)));
        }

        [Fact]
        public void TheBareIsoNamesOfBefore_StillFindTheSamePattern()
        {
            CadHatchPattern iso = CadPatternFile.FindBuiltIn("ACAD_ISO02W100");

            Assert.NotNull(iso);
            Assert.Same(iso, CadPatternFile.FindBuiltIn("ISO02W100"));
            Assert.Same(CadPatternFile.FindBuiltIn("ACAD_ISO15W100"), CadPatternFile.FindBuiltIn("iso15w100"));
            Assert.Null(CadPatternFile.FindBuiltIn("ISO99W100"));
            Assert.Null(CadPatternFile.FindBuiltIn("ISO"));
        }

        [Fact]
        public void AnIsoPattern_IsNotScaledToInches_InADrawingOfInches()
        {
            CadHatchPattern iso = CadPatternFile.FindBuiltIn("ACAD_ISO02W100");

            Assert.Same(iso, CadPatternFile.InUnitsOf(iso, DxfMeasurementValue.English));
            Assert.Equal(12.0, iso.Lines[0].Dashes[0], 9);
        }

        [Fact]
        public void HpnameTakesAutoCadsIsoName_AndAHatchMadeWithItKeepsTheNameThroughTheDxf()
        {
            CadDocument document = Squares(0, 0, 100);
            CadCommandSession session = Start(document, "HPNAME", "ACAD_ISO02W100");

            Assert.Equal("ACAD_ISO02W100", document.HatchSettings.PatternName);
            Run(session, "HPNAME");
            Assert.Equal("Enter new value for HPNAME <\"ACAD_ISO02W100\">:", session.PromptText);
            Run(session, Enter, "-HATCH", P(50, 50), Enter);

            DxfHatch hatch = OnlyHatch(document);
            Assert.Equal("ACAD_ISO02W100", hatch.PatternName);
            Assert.True(hatch.NumberOfPatternDefinitions > 0);

            DxfDatabase again = DxfDatabase.Parse(document.Database.ToText());
            DxfHatch back = Assert.Single(again.ModelSpace.OfType<DxfHatch>());
            Assert.Equal("ACAD_ISO02W100", back.PatternName);
            Assert.Equal(hatch.NumberOfPatternDefinitions, back.NumberOfPatternDefinitions);
        }

        [Fact]
        public void HpnameTakenAsTheBareOldName_IsKeptUnderAutoCadsName()
        {
            CadDocument document = Squares(0, 0, 100);
            Start(document, "HPNAME", "ISO03W100", "-HATCH", P(50, 50), Enter);

            Assert.Equal("ACAD_ISO03W100", document.HatchSettings.PatternName);
            Assert.Equal("ACAD_ISO03W100", OnlyHatch(document).PatternName);
        }

        [Fact]
        public void TheShippedToolPalette_OffersTheIsoPatternsUnderAutoCadsNames()
        {
            CadToolPalettes set = CadToolPalettes.CreateStarter();
            CadToolPalette iso = set.Palettes.Single(p => p.Name == "ISO Hatches");

            Assert.Equal(14, iso.Tools.Count);
            Assert.Equal("ACAD_ISO02W100", iso.Tools[0].Pattern);
            Assert.Equal("ACAD_ISO15W100", iso.Tools[13].Pattern);
        }

        #endregion

        #region F-19 -BOUNDARY

        [Fact]
        public void BoundaryTyped_MakesNothingAtThePick_AndEverythingAtEnter_WithOneMessage()
        {
            CadDocument document = Squares(0, 0, 100, 200, 0, 100);
            CadCommandSession session = Start(document, "-BOUNDARY", P(50, 50), P(250, 50));

            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
            Assert.DoesNotContain(session.History, line =>
                line.StartsWith("BOUNDARY created", StringComparison.Ordinal)
            );

            Run(session, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(2, All<DxfPolyline>(document.ModelSpace).Count);
            Assert.Single(session.History, line => line.StartsWith("BOUNDARY created", StringComparison.Ordinal));
            Assert.Contains("BOUNDARY created 2 polylines", session.History);

            // One undo step takes both.
            document.Undo();
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
        }

        [Fact]
        public void BoundaryTyped_EscMakesNothing()
        {
            CadDocument document = Squares(0, 0, 100, 200, 0, 100);
            CadCommandSession session = Start(document, "-BOUNDARY", P(50, 50), P(250, 50), Esc);

            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
            Assert.DoesNotContain(session.History, line =>
                line.StartsWith("BOUNDARY created", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void BoundaryTyped_TwoPicksInOneArea_MakeOnePolyline()
        {
            CadDocument document = Squares(0, 0, 100);
            CadCommandSession session = Start(document, "-BOUNDARY", P(20, 20), P(70, 60), Enter);

            Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Contains("This area has already been specified.", session.History);
            Assert.Contains("BOUNDARY created 1 polyline", session.History);
        }

        [Fact]
        public void BoundaryTyped_RegionsAreMadeAtEnterToo_AndAnAreaPickedTwiceMakesOne()
        {
            CadDocument document = Squares(0, 0, 100, 200, 0, 100);
            CadCommandSession session = Start(document, "HPBOUND", "0", "-BOUNDARY", P(50, 50), P(60, 40), P(250, 50));

            Assert.Empty(Regions(document));

            Run(session, Enter);

            Assert.Equal(2, Regions(document).Count);
            Assert.Contains("BOUNDARY created 2 regions", session.History);
        }

        [Fact]
        public void BoundaryTyped_EnterAtOnceMakesNothing()
        {
            CadDocument document = Squares(0, 0, 100);
            CadCommandSession session = Start(document, "-BOUNDARY", Enter);

            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
        }

        #endregion

        #region F-22 the boundary -HATCH retains

        [Fact]
        public void HatchRetain_WithHpbound0_KeepsARegion_AndNoPolyline()
        {
            CadDocument document = Squares(0, 0, 100);
            CadCommandSession session = Start(
                document,
                "HPBOUND",
                "0",
                "-HATCH",
                "A",
                "R",
                "Y",
                Enter,
                P(50, 50),
                Enter
            );

            DxfUnknownEntity region = Assert.Single(Regions(document));
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
            Assert.Empty(All<DxfPolyline2d>(document.ModelSpace));
            Assert.Equal(10000.0, region.GetRegionShape().Area, 4);
            Assert.Contains("1 loop extracted.", session.History);
            Assert.Contains("1 Region created.", session.History);
            Assert.Same(region, Assert.Single(OnlyHatch(document).GetAssociatedObjectsAt(0)));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void HatchRetain_WithHpbound1_KeepsThePolylinePlinetypeAsks(int plineType)
        {
            CadDocument document = Squares(0, 0, 100);
            Start(document, "PLINETYPE", plineType.ToString(), "-HATCH", "A", "R", "Y", Enter, P(50, 50), Enter);

            Assert.Empty(Regions(document));

            if (plineType == 0)
            {
                DxfPolyline2d heavy = Assert.Single(All<DxfPolyline2d>(document.ModelSpace));
                Assert.True(heavy.Closed);
                Assert.Empty(All<DxfPolyline>(document.ModelSpace));
                Assert.Same(heavy, Assert.Single(OnlyHatch(document).GetAssociatedObjectsAt(0)));
            }
            else
            {
                DxfPolyline light = Assert.Single(All<DxfPolyline>(document.ModelSpace));
                Assert.True(light.Closed);
                Assert.Empty(All<DxfPolyline2d>(document.ModelSpace));
            }
        }

        [Fact]
        public void HatchRetain_OfAnAreaWithAnIsland_KeepsOneBoundaryPerLoop_OfTheKindAsked()
        {
            CadDocument asRegions = Squares(0, 0, 100);
            asRegions.Database.ModelSpace.AppendEntity(
                new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 10)
            );
            Start(asRegions, "HPBOUND", "0", "-HATCH", "A", "R", "Y", Enter, P(20, 20), Enter);

            Assert.Equal(2, Regions(asRegions).Count);
            Assert.Empty(All<DxfPolyline>(asRegions.ModelSpace));

            CadDocument asPolylines = Squares(0, 0, 100);
            asPolylines.Database.ModelSpace.AppendEntity(
                new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 10)
            );
            Start(asPolylines, "PLINETYPE", "0", "-HATCH", "A", "R", "Y", Enter, P(20, 20), Enter);

            Assert.Empty(Regions(asPolylines));
            Assert.Equal(2, All<DxfPolyline2d>(asPolylines.ModelSpace).Count);
        }

        #endregion

        #region F-24 -HATCH reads the settings as they are

        [Fact]
        public void HatchTyped_ATransparentHpscaleWhileItWaits_IsTheScaleOfTheHatch()
        {
            CadDocument document = Squares(0, 0, 100);
            CadCommandSession session = Start(document, "HPSCALE", "1", "-HATCH", "'HPSCALE", "3", P(50, 50), Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(3.0, OnlyHatch(document).PatternScale, 9);
            Assert.Equal(3.0, document.HatchSettings.Scale, 9);
        }

        [Fact]
        public void HatchTyped_ATransparentHpnameWhileItWaits_IsThePatternOfTheHatch()
        {
            CadDocument document = Squares(0, 0, 100);
            CadCommandSession session = Start(
                document,
                "HPNAME",
                "ANSI31",
                "-HATCH",
                "'HPNAME",
                "CROSS",
                P(50, 50),
                Enter
            );

            Assert.False(session.IsRunning);
            Assert.Equal("CROSS", OnlyHatch(document).PatternName);
        }

        [Fact]
        public void HatchTyped_ATransparentHpscale_SurvivesAKeywordThatWritesTheSettingsBack()
        {
            CadDocument document = Squares(0, 0, 100);
            Start(document, "HPSCALE", "1", "-HATCH", "'HPSCALE", "3", "AN", "N", P(50, 50), Enter);

            Assert.Equal(3.0, OnlyHatch(document).PatternScale, 9);
            Assert.Equal(3.0, document.HatchSettings.Scale, 9);
        }

        #endregion

        #region round 2

        /// <summary>A square 100 by 100 hatched with its retained REGION (HPBOUND 0); the hatch and the region.</summary>
        private static CadDocument HatchedWithRegion(out DxfHatch hatch, out DxfUnknownEntity region)
        {
            CadDocument document = Squares(0, 0, 100);
            Start(document, "HPBOUND", "0", "-HATCH", "A", "R", "Y", Enter, P(50, 50), Enter);
            hatch = OnlyHatch(document);
            region = Assert.Single(Regions(document));
            return document;
        }

        private static (double MinX, double MinY, double MaxX, double MaxY) BoxOfLoop(DxfHatch hatch)
        {
            CadGrips.HatchBoundary shape = CadGrips.BoundaryOf(hatch.GetLoopAt(0), 0);
            return (
                shape.Points.Min(p => p.X),
                shape.Points.Min(p => p.Y),
                shape.Points.Max(p => p.X),
                shape.Points.Max(p => p.Y)
            );
        }

        [Fact]
        public void ARegionBoundaryMoved_KeepsTheHatchAssociative_AndTheHatchFollowsIt()
        {
            CadDocument document = HatchedWithRegion(out DxfHatch hatch, out DxfUnknownEntity region);
            CadCommandSession session = Start(document);

            Run(session, "MOVE", new[] { region.Handle }, Enter, P(0, 0), P(100, 0));

            Assert.True(hatch.Associative);
            Assert.Same(region, Assert.Single(hatch.GetAssociatedObjectsAt(0)));
            var box = BoxOfLoop(hatch);
            Assert.Equal(100.0, box.MinX, 4);
            Assert.Equal(200.0, box.MaxX, 4);
            Assert.Equal(0.0, box.MinY, 4);
            Assert.Equal(100.0, box.MaxY, 4);
        }

        [Fact]
        public void ARegionBoundaryScaledAndRotated_KeepsTheHatchAssociative()
        {
            CadDocument document = HatchedWithRegion(out DxfHatch hatch, out DxfUnknownEntity region);
            CadCommandSession session = Start(document);

            Run(session, "SCALE", new[] { region.Handle }, Enter, P(0, 0), "2");

            Assert.True(hatch.Associative);
            var box = BoxOfLoop(hatch);
            Assert.Equal(200.0, box.MaxX, 4);
            Assert.Equal(200.0, box.MaxY, 4);

            Run(session, "ROTATE", new[] { region.Handle }, Enter, P(0, 0), "90");

            Assert.True(hatch.Associative);
            box = BoxOfLoop(hatch);
            Assert.Equal(-200.0, box.MinX, 4);
            Assert.Equal(0.0, box.MaxX, 4);
            Assert.Equal(200.0, box.MaxY, 4);
        }

        [Fact]
        public void ARegionBoundaryErased_StillTakesTheHatchOffItsObjects()
        {
            CadDocument document = HatchedWithRegion(out DxfHatch hatch, out DxfUnknownEntity region);
            CadCommandSession session = Start(document);

            Run(session, "ERASE", new[] { region.Handle }, Enter);

            Assert.False(hatch.Associative);
        }

        [Fact]
        public void TheIsoPatterns_AreLaidAsIso128LaysThem_TheDotsHalfALong()
        {
            double[] Dashes(string name, int line) => CadPatternFile.FindBuiltIn(name).Lines[line].Dashes.ToArray();

            Assert.Equal(new[] { 24.0, -3.0, 0.5, -3.0 }, Dashes("ACAD_ISO04W100", 0));
            Assert.Equal(new[] { 12.0, -3.0, 0.5, -3.0, 0.5, -3.0 }, Dashes("ACAD_ISO12W100", 0));
            Assert.Equal(new[] { 0.5, -3.0 }, Dashes("ACAD_ISO07W100", 0));

            // 06 repeats every 37.5: the long dash and its gap, then the three dots from 27 along.
            CadHatchPattern iso06 = CadPatternFile.FindBuiltIn("ACAD_ISO06W100");
            Assert.Equal(new[] { 24.0, -13.5 }, Dashes("ACAD_ISO06W100", 0));
            Assert.Equal(new[] { 0.5, -3.0, 0.5, -3.0, 0.5, -30.0 }, Dashes("ACAD_ISO06W100", 1));
            Assert.Equal(27.0, iso06.Lines[1].BaseX, 9);
            Assert.All(iso06.Lines, l => Assert.Equal(37.5, l.Dashes.Sum(d => Math.Abs(d)), 9));

            // 13, 14 and 15 are two lines of one period each: 37, 25.5 and 40.5.
            Assert.All(CadPatternFile.FindBuiltIn("ACAD_ISO13W100").Lines, l =>
                Assert.Equal(37.0, l.Dashes.Sum(d => Math.Abs(d)), 9)
            );
            Assert.All(CadPatternFile.FindBuiltIn("ACAD_ISO14W100").Lines, l =>
                Assert.Equal(25.5, l.Dashes.Sum(d => Math.Abs(d)), 9)
            );
            Assert.All(CadPatternFile.FindBuiltIn("ACAD_ISO15W100").Lines, l =>
                Assert.Equal(40.5, l.Dashes.Sum(d => Math.Abs(d)), 9)
            );
        }

        [Fact]
        public void TheHatchSettingsOfAHatchWithABareOldIsoName_HoldAutoCadsName()
        {
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ISO02W100");

            Assert.Equal("ACAD_ISO02W100", CadHatchSettings.Of(hatch).PatternName);

            var custom = new DxfHatch();
            custom.SetHatchPattern(DxfHatchPatternType.CustomDefined, "ISO02W100");
            Assert.Equal("ISO02W100", CadHatchSettings.Of(custom).PatternName);
        }

        #endregion
    }
}
