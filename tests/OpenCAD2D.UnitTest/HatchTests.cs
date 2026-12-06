using System;
using System.IO;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    public class HatchTests
    {
        private static readonly GeoPoint2[] Square =
        {
            new GeoPoint2(0, 0),
            new GeoPoint2(30, 0),
            new GeoPoint2(30, 20),
            new GeoPoint2(0, 20),
        };

        /// <summary>A square 30 by 20 hatched with lines of its own at 45 degrees, the spacing given.</summary>
        private static DisplayList2 UserHatch(double spacing, Action<DxfHatch> more = null)
        {
            var database = new DxfDatabase("AC1018");
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            hatch.PatternAngle = Math.PI / 4.0;
            hatch.PatternSpace = spacing;
            hatch.AppendLoop(DxfHatchLoopTypes.External, Square, null);
            database.ModelSpace.AppendEntity(hatch);
            more?.Invoke(hatch);
            CadDocument document = CadDocument.From(database);
            return document.GetDisplay(document.ModelSpace);
        }

        [Fact]
        public void ASquareHatchedWithLinesAt45DegreesDrawsItsElevenLinesInsideItAndNotItsBoundary()
        {
            DisplayList2 list = UserHatch(3.175);

            DisplaySegments2 lines = Assert.IsType<DisplaySegments2>(Assert.Single(list.Items));
            Assert.Equal(11, lines.Count);
            Assert.Null(lines.Style.Dashes);

            for (int i = 0; i < lines.Count; i++)
            {
                double x0 = lines.Xy[4 * i];
                double y0 = lines.Xy[4 * i + 1];
                double x1 = lines.Xy[4 * i + 2];
                double y1 = lines.Xy[4 * i + 3];
                Assert.InRange(x0, -1E-9, 30 + 1E-9);
                Assert.InRange(y1, -1E-9, 20 + 1E-9);
                Assert.Equal(1.0, (y1 - y0) / (x1 - x0), 9);
            }
        }

        [Theory]
        [InlineData(0.0001)]
        [InlineData(0.00001)]
        public void AHatchWhoseLinesWouldPassTwoHundredFiftyThousandIsFilledSolid(double spacing)
        {
            // 360 000 lines at the first spacing, worked out and refused; 3 600 000 at the second, refused by their count first.
            DisplayList2 list = UserHatch(spacing);

            DisplayFill2 fill = Assert.IsType<DisplayFill2>(Assert.Single(list.Items));
            Assert.Equal(30.0, fill.Bounds.MaxX, 9);
            Assert.Equal(20.0, fill.Bounds.MaxY, 9);
            Assert.NotEmpty(new PickIndex(list).Crossing(new DisplayBox(10, 8, 20, 12)));
        }

        /// <summary>A rectangle 1000 by 500 of a millimetre drawing hatched with a built-in pattern at scale 1, as HATCH makes it.</summary>
        private static DisplayList2 RectangleWith(string pattern)
        {
            var database = new DxfDatabase("AC1018");
            var hatch = new DxfHatch();
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database);
            document.HatchSettings.PatternName = pattern;
            Assert.Null(document.HatchSettings.ApplyTo(hatch, database, document));
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(1000, 0), new GeoPoint2(1000, 500), new GeoPoint2(0, 500) },
                null
            );
            return document.GetDisplay(document.ModelSpace);
        }

        [Fact]
        public void ARectangle1000By500HatchedWithCrossAtScale1_DrawsItsCrossesAndNotItsBoundary()
        {
            // 79 rows of 157 dashes and 157 columns of 79: some 25 000 lines, past the old cap of 20 000, under the 100 000 of
            // AutoCAD's HPMAXLINES.
            DisplayList2 list = RectangleWith("CROSS");

            DisplaySegments2 lines = Assert.IsType<DisplaySegments2>(Assert.Single(list.Items));
            Assert.InRange(lines.Count, 24000, 26000);
        }

        public static TheoryData<string> BuiltInPatterns()
        {
            var names = new TheoryData<string>();

            foreach (CadHatchPattern pattern in CadPatternFile.BuiltIn)
            {
                names.Add(pattern.Name);
            }

            return names;
        }

        [Theory]
        [MemberData(nameof(BuiltInPatterns))]
        public void EveryBuiltInPatternAtScale1OverARectangle1000By500_DrawsItsLines(string name)
        {
            DisplayList2 list = RectangleWith(name);

            DisplaySegments2 lines = Assert.IsType<DisplaySegments2>(Assert.Single(list.Items));
            Assert.True(lines.Count > 0, name + " drew no line");
        }

        [Theory]
        [InlineData("ANSI31")]
        [InlineData("UNKNOWN_PAT_XYZ_999")]
        public void APatternTheDrawingHoldsNoLinesOfDrawsNothingAndCannotBePicked(string patternName)
        {
            var database = new DxfDatabase("AC1018");
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, patternName);
            hatch.AppendLoop(DxfHatchLoopTypes.External, Square, null);
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Empty(list.Items);
            Assert.Empty(index.Pick(15, 0, 1.0));
            Assert.Empty(index.Window(new DisplayBox(-5, -5, 35, 25)));
            Assert.Empty(index.Crossing(new DisplayBox(-5, -5, 35, 25)));
            Assert.Equal(30.0, list.Bounds.MaxX, 9);
            Assert.Equal(20.0, list.Bounds.MaxY, 9);
            DisplayBox objectBox = CadZoom.ObjectsBox(document, document.ModelSpace, new[] { hatch.Handle });
            Assert.Equal(30.0, objectBox.MaxX, 9);
            Assert.Equal(20.0, objectBox.MaxY, 9);
        }

        [Fact]
        public void AGradientIsFilledWithTheColourHalfwayAlongIt()
        {
            var database = new DxfDatabase("AC1018");
            var hatch = new DxfHatch();
            hatch.AppendLoop(DxfHatchLoopTypes.External, Square, null);
            database.ModelSpace.AppendEntity(hatch);
            hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, "LINEAR");
            CadDocument document = CadDocument.From(database);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            DisplayGradient2 fill = Assert.IsType<DisplayGradient2>(Assert.Single(list.Items));
            Assert.Equal(DisplayGradientKind.Linear, fill.Kind);
            Assert.Equal(hatch.EvaluateGradientColorAt(0.5f).ColorValue & 0xFFFFFF, fill.Style.Rgb);
            Assert.Equal((127 << 16) | (127 << 8) | 204, fill.Style.Rgb);
            Assert.Equal(hatch.EvaluateGradientColorAt(0f).ColorValue & 0xFFFFFF, fill.StopColors[0]);
            Assert.Equal(
                hatch.EvaluateGradientColorAt(1f).ColorValue & 0xFFFFFF,
                fill.StopColors[fill.StopColors.Count - 1]
            );
        }

        [Fact]
        public void AHatchSeenFromBelowDrawsItsLinesMirroredIntoTheWorld()
        {
            // The same square in the plane whose normal points down: its own x runs along the world's -x.
            DisplayList2 list = UserHatch(3.175, hatch => hatch.Normal = new GeoVector3(0, 0, -1));

            DisplaySegments2 lines = Assert.IsType<DisplaySegments2>(Assert.Single(list.Items));
            Assert.Equal(11, lines.Count);
            Assert.InRange(lines.Bounds.MaxX, -1E-9, 1E-9);
            Assert.Equal(-30.0, lines.Bounds.MinX, 9);
            Assert.Equal(-1.0, (lines.Xy[3] - lines.Xy[1]) / (lines.Xy[2] - lines.Xy[0]), 9);
        }

        [Fact]
        public void APickOnAPatternLineTakesTheHatchAndOneBetweenTheLinesDoesNot()
        {
            var database = new DxfDatabase("AC1018");
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            hatch.PatternAngle = 0.0;
            hatch.PatternSpace = 5.0;
            hatch.AppendLoop(DxfHatchLoopTypes.External, Square, null);
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Equal(new[] { hatch.Handle }, index.Pick(12, 10.1, 0.3));
            Assert.Empty(index.Pick(12, 12.5, 0.3));
        }

        /// <summary>An ANGLE-like hatch whose pattern lines (698.5 mm apart) all pass outside its 300 by 200 loop.</summary>
        private static DxfHatch ZeroLineHatch()
        {
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANGLE");
            hatch.PatternScale = 100.0;
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[]
                {
                    new GeoPoint2(100, 100),
                    new GeoPoint2(400, 100),
                    new GeoPoint2(400, 300),
                    new GeoPoint2(100, 300),
                },
                null
            );
            hatch.SetPatternDefinitions(
                new[]
                {
                    new DxfPatternDefinition(0.0, 0.0, 0.0, 0.0, 698.5, new[] { 400.0, -298.5 }),
                    new DxfPatternDefinition(Math.PI / 2.0, 0.0, 0.0, -698.5, 0.0, new[] { 400.0, -298.5 }),
                }
            );
            return hatch;
        }

        [Fact]
        public void APatternWhoseLinesMissEveryLoopDrawsNothingAndCannotBePicked()
        {
            var database = new DxfDatabase("AC1027");
            DxfHatch hatch = ZeroLineHatch();
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database);
            var editor = new CadEditor(new CadCommandSession(document));

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Empty(list.Items);
            Assert.Empty(index.Pick(100, 200, 5.0));
            Assert.Empty(index.Pick(250, 200, 5.0));
            Assert.Empty(index.Window(new DisplayBox(50, 50, 450, 350)));
            Assert.Empty(index.Crossing(new DisplayBox(50, 50, 450, 350)));

            // The hatch still exists in the drawing with sane geometric extents and can be selected by ALL / Quick Select.
            GeoAabb3 extents = hatch.GeometricExtents;
            Assert.Equal(100.0, extents.Min.X, 9);
            Assert.Equal(100.0, extents.Min.Y, 9);
            Assert.Equal(400.0, extents.Max.X, 9);
            Assert.Equal(300.0, extents.Max.Y, 9);
            Assert.Equal(new[] { hatch.Handle }, editor.SelectAll());
            var quick = new CadQuickSelect(document);
            Assert.Equal(
                new[] { hatch.Handle },
                quick.Match(
                    "Hatch",
                    string.Empty,
                    CadQuickSelectOperator.SelectAll,
                    string.Empty,
                    true,
                    Tolerance.Default
                )
            );
        }

        [Fact]
        public void ADegenerateZeroAreaLoopWithValidPatternDrawsNothing()
        {
            var database = new DxfDatabase("AC1027");
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            hatch.PatternScale = 50.0;
            var loop = new DxfHatchLoop(
                DxfHatchLoopTypes.External,
                new GeoPolylineArc3(new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(0.01, 0, 0), new GeoPoint3(0, 0, 0) })
            );
            hatch.AppendLoop(loop);
            hatch.SetPatternDefinitions(
                new[] { new DxfPatternDefinition(Math.PI / 4.0, 0.0, 0.0, -112.2532, 112.2532, Array.Empty<double>()) }
            );
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Empty(list.Items);
            Assert.Empty(index.Crossing(new DisplayBox(-1, -1, 1, 1)));
        }

        [Fact]
        public void AnEmptyPatternHatchInsideABlockDrawsNothingAcrossMultipleInserts()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "EMPTY_HATCH_BLK" };
            database.BlockTable.Add(block);
            block.AppendEntity(ZeroLineHatch());
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 0, 0), block));
            CadDocument document = CadDocument.From(database);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Empty(list.Items);
            Assert.Empty(index.Crossing(new DisplayBox(50, 50, 450, 350)));
            Assert.Empty(index.Crossing(new DisplayBox(1050, 50, 1450, 350)));
        }

        [Fact]
        public void AZeroLineHatchCountsInZoomExtentsAndZoomObjectAsInAutoCAD()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANGLE");
            hatch.PatternScale = 100.0;
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[]
                {
                    new GeoPoint2(1100, 1100),
                    new GeoPoint2(1200, 1100),
                    new GeoPoint2(1200, 1200),
                    new GeoPoint2(1100, 1200),
                },
                null
            );
            hatch.SetPatternDefinitions(
                new[] { new DxfPatternDefinition(0.0, 0.0, 0.0, 0.0, 500.0, new[] { 400.0, -100.0 }) }
            );
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // Only the line is drawn and pickable; the zero-line hatch adds no display item.
            Assert.Single(list.Items);
            Assert.Empty(index.Crossing(new DisplayBox(1050, 1050, 1250, 1250)));

            // ZOOM Extents and ZOOM Object still include the undrawn hatch's boundary box, as AutoCAD 2021 does.
            DisplayBox extents = CadZoom.Extents(document, document.ModelSpace);
            Assert.Equal(0.0, extents.MinX, 9);
            Assert.Equal(0.0, extents.MinY, 9);
            Assert.Equal(1200.0, extents.MaxX, 9);
            Assert.Equal(1200.0, extents.MaxY, 9);

            DisplayBox objectBox = CadZoom.ObjectsBox(document, document.ModelSpace, new[] { hatch.Handle });
            Assert.Equal(1100.0, objectBox.MinX, 9);
            Assert.Equal(1100.0, objectBox.MinY, 9);
            Assert.Equal(1200.0, objectBox.MaxX, 9);
            Assert.Equal(1200.0, objectBox.MaxY, 9);

            // Erasing the hatch and patching shrinks extents back to the line alone.
            new CadEditor(new CadCommandSession(document)).Erase(new[] { hatch });
            DisplayBox afterErase = CadZoom.Extents(document, document.ModelSpace);
            Assert.Equal(10.0, afterErase.MaxX, 9);
            Assert.Equal(10.0, afterErase.MaxY, 9);
        }

        [Fact]
        public void AnEdgeLoopHatchKeepsItsFullSixteenPointRingAsOnMain()
        {
            static DxfHatchLoop FourEdgeSquare() =>
                new DxfHatchLoop(
                    DxfHatchLoopTypes.External,
                    new object[]
                    {
                        new GeoLine3(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0)),
                        new GeoLine3(new GeoPoint3(30, 0, 0), new GeoPoint3(30, 20, 0)),
                        new GeoLine3(new GeoPoint3(30, 20, 0), new GeoPoint3(0, 20, 0)),
                        new GeoLine3(new GeoPoint3(0, 20, 0), new GeoPoint3(0, 0, 0)),
                    }
                );

            double[] expectedRing = { 0, 0, 30, 0, 30, 0, 30, 20, 30, 20, 0, 20, 0, 20, 0, 0 };

            var solidDb = new DxfDatabase("AC1018");
            var solidHatch = new DxfHatch();
            solidHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            solidHatch.AppendLoop(FourEdgeSquare());
            solidDb.ModelSpace.AppendEntity(solidHatch);
            CadDocument solidDoc = CadDocument.From(solidDb);
            DisplayFill2 fill = Assert.IsType<DisplayFill2>(
                Assert.Single(solidDoc.GetDisplay(solidDoc.ModelSpace).Items)
            );
            Assert.Equal(expectedRing, Assert.Single(fill.Rings));

            var patternDb = new DxfDatabase("AC1018");
            var patternHatch = new DxfHatch();
            patternHatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            patternHatch.PatternAngle = Math.PI / 4.0;
            patternHatch.PatternSpace = 3.175;
            patternHatch.AppendLoop(FourEdgeSquare());
            patternDb.ModelSpace.AppendEntity(patternHatch);
            CadDocument patternDoc = CadDocument.From(patternDb);
            DisplaySegments2 segments = Assert.IsType<DisplaySegments2>(
                Assert.Single(patternDoc.GetDisplay(patternDoc.ModelSpace).Items)
            );
            Assert.Equal(expectedRing, Assert.Single(segments.Rings));
            Assert.Equal(11, segments.Count);
        }

        [Fact]
        public void AHatchOverTheLineLimitWithFillmodeZeroDrawsNothingAndCannotBePicked()
        {
            var database = new DxfDatabase("AC1027");
            database.Fillmode = false;
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            hatch.PatternAngle = Math.PI / 4.0;
            hatch.PatternSpace = 0.00001;
            hatch.AppendLoop(DxfHatchLoopTypes.External, Square, null);
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Empty(list.Items);
            Assert.Empty(index.Crossing(new DisplayBox(-1, -1, 31, 21)));
            Assert.Equal(30.0, list.Bounds.MaxX, 9);
            Assert.Equal(20.0, list.Bounds.MaxY, 9);
        }

        [Theory]
        [InlineData(0.0, false)]
        [InlineData(50.0, true)]
        public void AZeroSpacingOrZeroPeriodPatternDrawsNothingAsInAutoCAD(double offsetY, bool zeroPeriodDashes)
        {
            var database = new DxfDatabase("AC1027");
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            hatch.AppendLoop(DxfHatchLoopTypes.External, Square, null);
            hatch.SetPatternDefinitions(
                new[]
                {
                    new DxfPatternDefinition(
                        0.0,
                        0.0,
                        0.0,
                        0.0,
                        offsetY,
                        zeroPeriodDashes ? new[] { 0.0, 0.0 } : Array.Empty<double>()
                    ),
                }
            );
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Empty(list.Items);
            Assert.Empty(index.Crossing(new DisplayBox(-1, -1, 31, 21)));
            Assert.Equal(30.0, list.Bounds.MaxX, 9);
            Assert.Equal(20.0, list.Bounds.MaxY, 9);
        }

        [Theory]
        [InlineData(0.0, 0.0, 10.0, 0.0, 0.0, false)]
        [InlineData(0.0, 0.0, 10.0, 5.0, 0.0, false)]
        [InlineData(45.0, 0.0, 0.0, 5.0, 5.0, false)]
        [InlineData(90.0, 15.0, 0.0, 0.0, 5.0, false)]
        [InlineData(0.0, 0.0, 10.0, 5.0, 0.0, true)]
        [InlineData(0.0, 0.0, 10.0, 0.0, 0.0, true)]
        public void AZeroPerpendicularSpacingPatternDrawsNothingWithOrWithoutAlongOffset(
            double angleDegrees,
            double baseX,
            double baseY,
            double offsetX,
            double offsetY,
            bool dashed
        )
        {
            // AutoCAD 2021 (accoreconsole): group 78 pattern lines with 45/46 = (0,0) or with non-zero offset purely
            // along the line (0 deg with 45=5, 46=0; 45 deg with 45=5, 46=5; dashed or solid) draw nothing (ssget C/W
            // = 0, EXPLODE = 0 lines), and -HATCH refuses .pat files with delta-y = 0 at 0 deg or 90 deg.
            // The 90 deg row (45=0, 46=5) is a deliberate deviation: read from DXF, AutoCAD 2021 fills it solid at
            // FILLMODE 1 (nothing at 0), only because its cos(90 deg) leaves a spacing of about 6e-17; ours counts a
            // spacing within 1e-12 of the offset length as zero and draws nothing, as AutoCAD does for the same .pat.
            var database = new DxfDatabase("AC1027");
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ZTEST");
            hatch.AppendLoop(DxfHatchLoopTypes.External, Square, null);
            hatch.SetPatternDefinitions(
                new[]
                {
                    new DxfPatternDefinition(
                        angleDegrees * Math.PI / 180.0,
                        baseX,
                        baseY,
                        offsetX,
                        offsetY,
                        dashed ? new[] { 4.0, -2.0 } : Array.Empty<double>()
                    ),
                }
            );
            database.ModelSpace.AppendEntity(hatch);

            // Round-trip through DXF as well so group 78/45/46 parsing is exercised end-to-end.
            DxfDatabase reopened;

            using (var memory = new MemoryStream())
            {
                database.Save(memory);
                memory.Position = 0;
                reopened = DxfDatabase.Open(memory);
            }

            CadDocument document = CadDocument.From(reopened);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Empty(list.Items);
            Assert.Empty(index.Crossing(new DisplayBox(5, 5, 25, 15)));
            Assert.Empty(index.Window(new DisplayBox(-1, -1, 31, 21)));
            Assert.Equal(0.0, list.Bounds.MinX, 9);
            Assert.Equal(0.0, list.Bounds.MinY, 9);
            Assert.Equal(30.0, list.Bounds.MaxX, 9);
            Assert.Equal(20.0, list.Bounds.MaxY, 9);
        }

        [Theory]
        [InlineData(5.0, 0.0, false)]
        [InlineData(0.0, 0.0, false)]
        [InlineData(5.0, 0.0, true)]
        [InlineData(0.0, 0.0, true)]
        public void AMixedPatternWithAZeroSpacingLineDrawsNothingAsInAutoCAD(
            double zeroOffsetX,
            double zeroOffsetY,
            bool validFirst
        )
        {
            // AutoCAD 2021 (accoreconsole): a two-line hatch where one line has zero perpendicular spacing (either
            // (5,0) or (0,0), before or after a valid (0,5) line) draws nothing (crossInt=0, win=0, EXPLODE=0 lines).
            var zeroLine = new DxfPatternDefinition(0.0, 0.0, 10.0, zeroOffsetX, zeroOffsetY, Array.Empty<double>());
            var validLine = new DxfPatternDefinition(0.0, 0.0, 0.0, 0.0, 5.0, Array.Empty<double>());

            var database = new DxfDatabase("AC1027");
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ZMIX");
            hatch.AppendLoop(DxfHatchLoopTypes.External, Square, null);
            hatch.SetPatternDefinitions(validFirst ? new[] { validLine, zeroLine } : new[] { zeroLine, validLine });
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Empty(list.Items);
            Assert.Empty(index.Crossing(new DisplayBox(5, 5, 25, 15)));
            Assert.Equal(30.0, list.Bounds.MaxX, 9);
            Assert.Equal(20.0, list.Bounds.MaxY, 9);
        }

        [Theory]
        [InlineData("SOLID")]
        [InlineData("GRADIENT")]
        [InlineData("ANSI31")]
        public void AHatchWithFillmodeZeroDrawsNothingCannotBePickedOrSnappedAndKeepsExtents(string kind)
        {
            // AutoCAD 2021 (accoreconsole): with FILLMODE 0 after REGEN, SOLID, gradient and patterned hatches draw
            // nothing (ssget C/W/pt = 0, osnap = nil) while remaining in ssget X and ZOOM Extents / ZOOM Object.
            var database = new DxfDatabase("AC1027");
            database.Fillmode = true;
            var hatch = new DxfHatch();

            if (kind == "SOLID")
            {
                hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            }
            else if (kind == "GRADIENT")
            {
                hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, "LINEAR");
            }
            else
            {
                hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
                hatch.PatternAngle = Math.PI / 4.0;
                hatch.PatternSpace = 3.175;
            }

            hatch.AppendLoop(DxfHatchLoopTypes.External, Square, null);
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database);

            DisplayList2 fillOneBefore = document.GetDisplay(document.ModelSpace);
            DisplayItem2 beforeItem = Assert.Single(fillOneBefore.Items);

            CadCommandSession session = EditingDrawings.Session(document);
            EditingDrawings.Run(session, "FILLMODE", "0");

            DisplayList2 fillZero = document.GetDisplay(document.ModelSpace);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Empty(fillZero.Items);
            Assert.Empty(index.Pick(0.0, 10.0, 1.0));
            Assert.Empty(index.Pick(15.0, 10.0, 1.0));
            Assert.Empty(index.Crossing(new DisplayBox(-1.0, 9.0, 1.0, 11.0)));
            Assert.Empty(index.Crossing(new DisplayBox(10.0, 5.0, 20.0, 15.0)));
            Assert.Empty(index.Window(new DisplayBox(-1.0, -1.0, 31.0, 21.0)));

            var snap = new ObjectSnap(Tolerance.Default)
            {
                Modes = CadSnapModes.Endpoint | CadSnapModes.Midpoint | CadSnapModes.Nearest,
            };
            Assert.Equal(CadSnapKind.None, snap.Snap(index, new GeoPoint2(0.0, 0.0), 2.0).Kind);
            Assert.Equal(CadSnapKind.None, snap.Snap(index, new GeoPoint2(15.0, 0.0), 2.0).Kind);

            Assert.Equal(new[] { hatch.Handle }, new CadEditor(session).SelectAll());
            Assert.Equal(0.0, fillZero.Bounds.MinX, 9);
            Assert.Equal(0.0, fillZero.Bounds.MinY, 9);
            Assert.Equal(30.0, fillZero.Bounds.MaxX, 9);
            Assert.Equal(20.0, fillZero.Bounds.MaxY, 9);
            DisplayBox objectBox = CadZoom.ObjectsBox(document, document.ModelSpace, new[] { hatch.Handle });
            Assert.Equal(0.0, objectBox.MinX, 9);
            Assert.Equal(30.0, objectBox.MaxX, 9);
            Assert.Equal(20.0, objectBox.MaxY, 9);

            // FILLMODE 1 brings back the exact same display item bit-for-bit.
            EditingDrawings.Run(session, "FILLMODE", "1");
            DisplayItem2 afterItem = Assert.Single(document.GetDisplay(document.ModelSpace).Items);
            Assert.Equal(beforeItem.GetType(), afterItem.GetType());
            Assert.Equal(beforeItem.Style.Rgb, afterItem.Style.Rgb);

            if (beforeItem is DisplayFill2 beforeFill)
            {
                var afterFill = Assert.IsAssignableFrom<DisplayFill2>(afterItem);
                Assert.Equal(Assert.Single(beforeFill.Rings), Assert.Single(afterFill.Rings));
            }
        }
    }
}
