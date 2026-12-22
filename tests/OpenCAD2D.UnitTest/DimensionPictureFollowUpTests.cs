using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The pictures of dimensions as AutoCAD 2021 builds them in their blocks, probed in its console: DIMTFILL's mask and
    /// DIMTXTDIRECTION on the words, an ordinate's jog under DIMFXLON, the words moved by their position under DIMTMOVE 0,
    /// and DIMLINEAR's text middle, measurement and its options Mtext, Angle and Rotated.
    /// </summary>
    public class DimensionPictureFollowUpTests
    {
        private const double Gap = 0.625;
        private const double Height = 2.5;
        private const double Arrow = 2.5;
        private const double Lift = Gap + Height / 2.0;

        /// <summary>A blank drawing whose Standard style has ISO-25's sizes, whole numbers, and the variables set as given.</summary>
        private static CadCommandSession Metric(Action<DxfDimStyleTableRecord> set)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = Arrow;
            style.Dimtxt = Height;
            style.Dimgap = Gap;
            style.Dimexo = 0.625;
            style.Dimexe = 1.25;
            style.Dimdec = 0;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = true;
            style.Dimatfit = 3;
            set(style);
            StandardCurrent(document.Database);
            return Session(document);
        }

        private static DxfDimension Made(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

        private static DxfMText Words(DxfDimension dimension) => dimension.DimBlock.OfType<DxfMText>().Single();

        private static List<DxfLine> Lines(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased && l.Layer != "Defpoints").ToList();

        /// <summary>The lines of a picture on the level y, its dimension line, ordered from the left.</summary>
        private static List<DxfLine> OnLevel(DxfDimension dimension, double y) =>
            Lines(dimension)
                .Where(l => Math.Abs(l.StartPoint.Y - y) < 1E-9 && Math.Abs(l.EndPoint.Y - y) < 1E-9)
                .OrderBy(l => Math.Min(l.StartPoint.X, l.EndPoint.X))
                .ToList();

        private static double Left(DxfLine line) => Math.Min(line.StartPoint.X, line.EndPoint.X);

        private static double Right(DxfLine line) => Math.Max(line.StartPoint.X, line.EndPoint.X);

        /// <summary>The value of a group of the record of a handle, as the drawing writes it; null where the record has none.</summary>
        private static string Group(CadDocument document, string handle, int code)
        {
            string[] lines = document.Database.ToText().Split('\n');

            for (int i = 0; i + 3 < lines.Length; i += 2)
            {
                if (lines[i].Trim() != "0" || lines[i + 2].Trim() != "5" || lines[i + 3].Trim() != handle)
                {
                    continue;
                }

                for (int j = i + 2; j + 1 < lines.Length && lines[j].Trim() != "0"; j += 2)
                {
                    if (lines[j].Trim() == code.ToString(CultureInfo.InvariantCulture))
                    {
                        return lines[j + 1].Trim();
                    }
                }

                return null;
            }

            return null;
        }

        [Fact]
        public void Dimtfill1_MasksTheWordsWithTheDrawingsBackground_AsAutoCadWritesTheirMText()
        {
            // AutoCAD 2021 writes the MTEXT of a DIMTFILL 1 dimension with 90 = 3, 63 = 9, 421 = 200,200,200 and 45 = 1.25.
            CadCommandSession session = Metric(s => s.Dimtfill = 1);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));

            DxfMText words = Words(Made(session));
            Assert.True(words.BackgroundFill);
            Assert.True(words.UseBackgroundColor);
            Assert.Equal(1.25, words.BackgroundScaleFactor, 12);
            Assert.Equal(9, words.BackgroundFillColor.ColorIndex);
            Assert.Equal(0xC8C8C8, words.BackgroundFillColor.ColorValue);
            AssertReopens(session.Document);
        }

        [Fact]
        public void Dimtfill2_MasksTheWordsInDimtfillclr_ByLayerAsAutoCadWritesIt()
        {
            CadCommandSession session = Metric(s =>
            {
                s.Dimtfill = 2;
                s.Dimtfillclr = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            });
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));

            DxfMText words = Words(Made(session));
            Assert.True(words.BackgroundFill);
            Assert.False(words.UseBackgroundColor);
            Assert.Equal(1.25, words.BackgroundScaleFactor, 12);
            Assert.True(words.BackgroundFillColor.IsByAci);
            Assert.Equal(1, words.BackgroundFillColor.ColorIndex);

            // AutoCAD 2021 writes DIMTFILLCLR BYLAYER as the index 256.
            session.Document.Database.DimStyleTable["Standard"].Dimtfillclr = DxfColor.ByLayer;
            StandardCurrent(session.Document.Database);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -60));
            words = Words(Made(session));
            Assert.True(words.BackgroundFill);
            Assert.True(words.BackgroundFillColor.IsByLayer);
            AssertReopens(session.Document);
        }

        [Fact]
        public void AFillSetInThePalette_DrawsTheMaskInThePicture_AndNoneTakesItOut()
        {
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            string handle = Made(session).Handle;
            Assert.False(Words(Made(session)).BackgroundFill);

            Assert.True(CadPropertyEditor.Set(session.Document, new[] { handle }, "Fill color", "Red").Succeeded);
            DxfMText words = Words(Entity<DxfDimension>(session.Document, handle));
            Assert.True(words.BackgroundFill);
            Assert.Equal(1, words.BackgroundFillColor.ColorIndex);

            Assert.True(CadPropertyEditor.Set(session.Document, new[] { handle }, "Fill color", "None").Succeeded);
            Assert.False(Words(Entity<DxfDimension>(session.Document, handle)).BackgroundFill);
            AssertReopens(session.Document);
        }

        [Fact]
        public void Dimtxtdirection_TurnsTheWordsHalfRound_OnEveryKind_AsAutoCadWritesThem()
        {
            // AutoCAD 2021: a level dimension's words at 180 degrees, an upright one's (not kept level) and an X datum's at 270,
            // words turned to 30 by the dimension at 210; where they stand does not change.
            CadCommandSession plain = Metric(s => { });
            CadCommandSession session = Metric(s => s.Dimtxtdirection = true);

            foreach (CadCommandSession s in new[] { plain, session })
            {
                Run(s, "DLI", P(0, 0), P(100, 0), P(50, -30));
                Run(s, "DLI", P(0, 0), P(0, 100), P(-30, 50));
                Run(s, "DOR", P(300, 40), P(300, 80));
            }

            List<DxfDimension> turned = session.Document.ModelSpace.Block.OfType<DxfDimension>().ToList();
            List<DxfDimension> kept = plain.Document.ModelSpace.Block.OfType<DxfDimension>().ToList();
            Assert.Equal(Math.PI, Words(turned[0]).Rotation, 9);
            Assert.Equal(1.5 * Math.PI, Words(turned[1]).Rotation, 9);
            Assert.Equal(1.5 * Math.PI, Words(turned[2]).Rotation, 9);

            for (int i = 0; i < 3; i++)
            {
                Near(Words(kept[i]).Location, Words(turned[i]).Location);
            }

            Run(session, "DIMEDIT", "R", "30", new[] { turned[0].Handle }, Enter);
            Assert.Equal(
                210.0,
                Words(Entity<DxfDimension>(session.Document, turned[0].Handle)).Rotation * 180 / Math.PI,
                9
            );
            AssertReopens(session.Document);
        }

        [Fact]
        public void Dimtxtdirection_UnderDimtmove1_PutsTheWordsOnTheOtherSideOfTheirPoint()
        {
            // AutoCAD 2021: "100.0000" 1.0094 wide moved to 30 under DIMTMOVE 1 stands about 29.4953 left to right, 30.5047
            // right to left; the leader and its landing are the same.
            CadCommandSession plain = Metric(s => s.Dimtmove = 1);
            CadCommandSession session = Metric(s =>
            {
                s.Dimtmove = 1;
                s.Dimtxtdirection = true;
            });

            foreach (CadCommandSession s in new[] { plain, session })
            {
                Run(s, "DLI", P(0, 0), P(100, 0), P(50, -20));
                Run(s, "DIMTEDIT", new[] { Made(s).Handle }, P(40, -10));
            }

            double left = Words(Made(plain)).Location.X;
            double right = Words(Made(session)).Location.X;
            Assert.Equal(40 - 2.625, left, 9);
            Assert.Equal(40 + 2.625, right, 9);
            Assert.Equal(Lines(Made(plain)).Count, Lines(Made(session)).Count);
        }

        [Fact]
        public void AJoggedOrdinateUnderDimfxlon_StartsItsLeaderDimfxlBeforeTheJog_AsAutoCad()
        {
            // AutoCAD 2021, arrowheads 0.18: the point (350, 900), the end (370, 940), DIMFXL 10: the first leg from 929.28 to the
            // jog at 939.28; DIMFXL 50 from DIMEXO off the point, 900.0625.
            CadCommandSession session = Metric(s =>
            {
                s.DimfxlenOn = true;
                s.Dimfxlen = 10;
            });
            Run(session, "DOR", P(150, 0), P(170, 40));

            List<DxfLine> leader = Lines(Made(session));
            Assert.Equal(3, leader.Count);
            double jog = 40 - 4 * Arrow;
            Near(new GeoPoint3(150, jog - 10, 0), leader[0].StartPoint);
            Near(new GeoPoint3(150, jog, 0), leader[0].EndPoint);

            session.Document.Database.DimStyleTable["Standard"].Dimfxlen = 50;
            StandardCurrent(session.Document.Database);
            Run(session, "DOR", P(250, 0), P(270, 40));
            Near(new GeoPoint3(250, 0.625, 0), Lines(Made(session))[0].StartPoint);
        }

        [Fact]
        public void TheTextPositionSetInThePaletteUnderDimtmove0_MovesTheDimensionLineThroughIt_AsAutoCad()
        {
            // AutoCAD 2021, DIMTAD 1: X set to 30 keeps Y, the words' middle above the line, and the line moves up to it, the
            // words above it again; Y set moves the line to it. Under DIMTMOVE 1 the line stays.
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, 20));
            string handle = Made(session).Handle;

            Assert.True(CadPropertyEditor.Set(session.Document, new[] { handle }, "Text position X", "30").Succeeded);
            var dimension = Entity<DxfRotatedDimension>(session.Document, handle);
            Assert.Equal(20 + Lift, dimension.DimLinePoint.Y, 9);
            Near(new GeoPoint3(30, 20 + Lift, 0), dimension.TextPosition);
            Near(new GeoPoint3(30, 20 + 2 * Lift, 0), Words(dimension).Location);

            Assert.True(CadPropertyEditor.Set(session.Document, new[] { handle }, "Text position Y", "35").Succeeded);
            dimension = Entity<DxfRotatedDimension>(session.Document, handle);
            Assert.Equal(35, dimension.DimLinePoint.Y, 9);
            Near(new GeoPoint3(30, 35 + Lift, 0), Words(dimension).Location);

            session = Metric(s => s.Dimtmove = 1);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, 20));
            handle = Made(session).Handle;
            Assert.True(CadPropertyEditor.Set(session.Document, new[] { handle }, "Text position Y", "35").Succeeded);
            Assert.Equal(20, Entity<DxfRotatedDimension>(session.Document, handle).DimLinePoint.Y, 9);
            AssertReopens(session.Document);
        }

        [Fact]
        public void DimLinear_WritesTheMiddleOfItsWordsAndItsMeasurement_AsAutoCad()
        {
            // AutoCAD 2021 writes group 11 at the middle of the words and 42 the measurement, the dimension at its default place.
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(0, 0), P(100, 40), P(50, 70));

            DxfDimension dimension = Made(session);
            Assert.True(dimension.UsingDefaultTextPosition);
            Near(Words(dimension).Location, dimension.TextPosition);
            Near(new GeoPoint3(50, 70 + Lift, 0), dimension.TextPosition);
            Assert.Equal(
                100.0,
                double.Parse(Group(session.Document, dimension.Handle, 42), CultureInfo.InvariantCulture)
            );
            AssertReopens(session.Document);
        }

        [Fact]
        public void DimLinear_HasAutoCadsOptions_RotatedMeasuresAlongTheAngleGiven()
        {
            // AutoCAD 2021: 0,0 to 100,0 rotated 30 measures 86.6025, its line through the point given.
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(0, 0), P(100, 0));
            Assert.Equal(
                "Specify dimension line location or\n[Mtext/Text/Angle/Horizontal/Vertical/Rotated]:",
                session.PromptText
            );
            Run(session, "R");
            Assert.Equal("Specify angle of dimension line <0>:", session.PromptText);
            Run(session, "30", P(50, 40));

            var dimension = (DxfRotatedDimension)Made(session);
            Assert.Equal(30.0, dimension.Rotation * 180 / Math.PI, 9);
            Assert.Equal(100 * Math.Cos(Math.PI / 6), dimension.Measurement, 9);
            Assert.StartsWith("Dimension text = 87", session.History.Last(), StringComparison.Ordinal);

            // The line through the point: (50, 40) on it, along 30 degrees.
            GeoPoint3 on = dimension.DimLinePoint;
            Assert.Equal(0.0, (on.X - 50) * Math.Sin(Math.PI / 6) - (on.Y - 40) * Math.Cos(Math.PI / 6), 9);
            AssertReopens(session.Document);
        }

        [Fact]
        public void DimLinear_AngleTurnsTheWords_CentredOnTheLine_ItBrokenByTheirTurnedBox_AsAutoCad()
        {
            // AutoCAD 2021, DIMTAD 1, words turned 45: their middle on the line, which is broken where the turned box and the gap
            // cross it, min((w/2 + gap)/cos 45, (h/2 + gap)/sin 45) each side.
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(0, 0), P(100, 0), "A");
            Assert.Equal("Specify angle of dimension text:", session.PromptText);
            Run(session, "45", P(50, -30));

            DxfDimension dimension = Made(session);
            Assert.Equal(45.0, dimension.TextRotation * 180 / Math.PI, 9);
            Assert.Equal(Math.PI / 4, Words(dimension).Rotation, 9);
            Near(new GeoPoint3(50, -30, 0), Words(dimension).Location);
            double half = Math.Min((2.625 + Gap) / Math.Cos(Math.PI / 4), (Height / 2 + Gap) / Math.Sin(Math.PI / 4));
            List<DxfLine> line = OnLevel(dimension, -30);
            Assert.Equal(2, line.Count);
            Assert.Equal(50 - half, Right(line[0]), 9);
            Assert.Equal(50 + half, Left(line[1]), 9);

            // Drawn again from its variables, the same.
            Assert.True(
                CadPropertyEditor.Set(session.Document, new[] { dimension.Handle }, "Dim line color", "Green").Succeeded
            );
            line = OnLevel(Entity<DxfDimension>(session.Document, dimension.Handle), -30);
            Assert.Equal(50 - half, Right(line[0]), 9);
            AssertReopens(session.Document);
        }

        [Fact]
        public void DimLinearMtext_AsksForTheWordsAsText_AndDimAlignedHasMtextTextAndAngle()
        {
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(0, 0), P(100, 0), "M");
            Assert.Equal("Enter dimension text <100>:", session.PromptText);
            Run(session, "AB <>", P(50, -30));
            Assert.Equal("AB <>", Made(session).DimensionText);

            Run(session, "DAL", P(0, 0), P(100, 40));
            Assert.Equal("Specify dimension line location or\n[Mtext/Text/Angle]:", session.PromptText);
            Run(session, "A", "15", P(40, 60));
            Assert.Equal(15.0, Made(session).TextRotation * 180 / Math.PI, 9);
        }

        [Theory]
        [InlineData(0.0, 0.0, 10.0, 0.0, "90", 5.0, 5.0, 180.0, 10.0, 10.0, 5.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "90", 5.0, -5.0, 180.0, 10.0, 10.0, -5.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "90", 15.0, 5.0, 180.0, 10.0, 10.0, 5.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "90", -5.0, 5.0, 180.0, 10.0, 10.0, 5.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "90", 5.0, 0.0, 180.0, 10.0, 10.0, 0.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "450", 5.0, 5.0, 180.0, 10.0, 10.0, 5.0)]
        [InlineData(10.0, 0.0, 0.0, 0.0, "90", 5.0, 5.0, 180.0, 10.0, 0.0, 5.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "270", 5.0, 5.0, 0.0, 10.0, 10.0, 5.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "270", 5.0, -5.0, 0.0, 10.0, 10.0, -5.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "270", 15.0, 5.0, 0.0, 10.0, 10.0, 5.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "-90", 5.0, 5.0, 0.0, 10.0, 10.0, 5.0)]
        [InlineData(0.0, 0.0, 0.0, 10.0, "0", 5.0, 5.0, 90.0, 10.0, 5.0, 10.0)]
        [InlineData(0.0, 0.0, 0.0, 10.0, "0", -5.0, 5.0, 90.0, 10.0, -5.0, 10.0)]
        [InlineData(0.0, 0.0, 0.0, 10.0, "0", 5.0, 15.0, 90.0, 10.0, 5.0, 10.0)]
        [InlineData(0.0, 0.0, 0.0, 10.0, "180", 5.0, 5.0, 270.0, 10.0, 5.0, 10.0)]
        [InlineData(0.0, 0.0, -10.0, 10.0, "45", 5.0, 5.0, 135.0, 14.142135623730951, -5.0, 15.0)]
        [InlineData(0.0, 0.0, 10.0, -10.0, "45", 5.0, 5.0, 135.0, 14.142135623730951, 15.0, -5.0)]
        [InlineData(0.0, 0.0, -10.0, 10.0, "45", -5.0, 5.0, 135.0, 14.142135623730951, -10.0, 10.0)]
        [InlineData(0.0, 0.0, -10.0, 10.0, "45", -15.0, 15.0, 135.0, 14.142135623730951, -10.0, 10.0)]
        [InlineData(0.0, 0.0, -10.0, 10.0, "225", 5.0, 5.0, 315.0, 14.142135623730951, -5.0, 15.0)]
        [InlineData(
            0.0,
            0.0,
            -5.0,
            8.660254037844386,
            "30",
            5.0,
            5.0,
            120.0,
            10.0,
            0.915063509461096,
            12.075317547305482
        )]
        [InlineData(0.0, 0.0, 5.0, 8.660254037844386, "150", 10.0, 0.0, 240.0, 10.0, 12.5, 4.330127018922193)]
        public void DimLinear_RotatedWithZeroProjection_TurnsNinetyDegreesAndMeasuresTheFullSpan_AsAutoCad(
            double x1,
            double y1,
            double x2,
            double y2,
            string rotationDegrees,
            double locX,
            double locY,
            double expectedDegrees,
            double expectedMeasurement,
            double expectedDimX,
            double expectedDimY
        )
        {
            // AutoCAD 2021 (accoreconsole): DIMLINEAR R 90 on (0,0)-(10,0) at (5,5) creates g50=180, g42=10, g10=(10,5,0);
            // R 0 on (0,0)-(0,10) creates g50=90, g42=10; any R perpendicular to p2-p1 adds 90 degrees mod 360.
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(x1, y1), P(x2, y2), "R", rotationDegrees, P(locX, locY));

            Assert.DoesNotContain(session.History, line => line.Contains("measures nothing"));
            var dimension = (DxfRotatedDimension)Made(session);
            Assert.Equal(expectedDegrees, dimension.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(expectedMeasurement, dimension.Measurement, 6);
            Assert.Equal(string.Empty, dimension.DimensionText);
            Near(new GeoPoint3(x1, y1, 0.0), dimension.XLine1Point);
            Near(new GeoPoint3(x2, y2, 0.0), dimension.XLine2Point);
            Near(new GeoPoint3(expectedDimX, expectedDimY, 0.0), dimension.DimLinePoint);
            Assert.Equal(
                expectedDegrees,
                double.Parse(Group(session.Document, dimension.Handle, 50), CultureInfo.InvariantCulture),
                6
            );
            Assert.Equal(
                expectedMeasurement,
                double.Parse(Group(session.Document, dimension.Handle, 42), CultureInfo.InvariantCulture),
                6
            );
            string expectedText = Math.Round(expectedMeasurement).ToString(CultureInfo.InvariantCulture);
            Assert.Equal("\\A1;" + expectedText, Words(dimension).Contents);
            Assert.Equal("Dimension text = " + expectedText, session.History.Last());
            AssertReopens(session.Document);
        }

        [Fact]
        public void DimLinear_SelectLevelLineWithRotated90_TurnsTo180AndMeasuresFullLength_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): DIMLINEAR <select object> on LINE (0,0)-(10,0) with R 90 at (5,5)
            // creates g50=180, g42=10, g10=(10,5,0), mtxt=10.0000 and prints "Dimension text = 10.0000".
            CadCommandSession session = Metric(s => { });
            Run(session, "L", P(0, 0), P(10, 0), Enter);
            string line = All<DxfLine>(session.Document.ModelSpace).Single().Handle;
            Run(session, "DLI", Enter, new[] { line }, "R", "90", P(5, 5));

            Assert.DoesNotContain(session.History, h => h.Contains("measures nothing"));
            var dimension = (DxfRotatedDimension)Made(session);
            Assert.Equal(180.0, dimension.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(10.0, dimension.Measurement, 6);
            Near(new GeoPoint3(10.0, 5.0, 0.0), dimension.DimLinePoint);
            Assert.Equal("\\A1;10", Words(dimension).Contents);
            Assert.Equal("Dimension text = 10", session.History.Last());
            AssertReopens(session.Document);
        }

        [Fact]
        public void DimLinear_RotatedWithZeroProjectionInTurnedUcs_AddsUcsAngleAndNinetyDegrees_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): UCS Z 30, DIMLINEAR 0,0 10,0 R 90 5,5 gives g50=210, g42=10,
            // g13=(0,0,0), g14=(8.66025,5,0), g10=(6.16025,9.33013,0).
            CadCommandSession session = Metric(s => { });
            Run(session, "UCS", "Z", "30");
            Run(session, "DLI", "0,0", "10,0", "R", "90", "5,5");

            var dimension = (DxfRotatedDimension)Made(session);
            Assert.Equal(210.0, dimension.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(10.0, dimension.Measurement, 6);
            Near(new GeoPoint3(0.0, 0.0, 0.0), dimension.XLine1Point);
            Near(new GeoPoint3(10.0 * Math.Cos(Math.PI / 6.0), 5.0, 0.0), dimension.XLine2Point);
            Near(
                new GeoPoint3(
                    10.0 * Math.Cos(Math.PI / 6.0) - 5.0 * Math.Sin(Math.PI / 6.0),
                    5.0 + 5.0 * Math.Cos(Math.PI / 6.0),
                    0.0
                ),
                dimension.DimLinePoint
            );
            AssertReopens(session.Document);
        }

        [Fact]
        public void DimLinear_VerticalOnLevelOrHorizontalOnPlumb_CreatesZeroDimension_AndAutoKeepsNonZeroAxis_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): explicit V on level points (0,0)-(10,0) at (15,5) creates a 0 dimension
            // (g50=90, g42=0, g10=(15,0,0)); explicit H on plumb points (0,0)-(0,10) at (5,15) creates g50=0, g42=0,
            // g10=(0,15,0); unfixed auto on level points at (20,1) stays horizontal (g50=0, g42=10).
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(0, 0), P(10, 0), "V", P(15, 5));
            var verticalZero = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(90.0, verticalZero.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(0.0, verticalZero.Measurement, 6);
            Near(new GeoPoint3(15.0, 0.0, 0.0), verticalZero.DimLinePoint);
            Assert.Equal("\\A1;0", Words(verticalZero).Contents);
            Assert.Equal("Dimension text = 0", session.History.Last());

            Run(session, "DLI", P(0, 0), P(0, 10), "H", P(5, 15));
            var horizontalZero = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(0.0, horizontalZero.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(0.0, horizontalZero.Measurement, 6);
            Near(new GeoPoint3(0.0, 15.0, 0.0), horizontalZero.DimLinePoint);
            Assert.Equal("\\A1;0", Words(horizontalZero).Contents);

            Run(session, "DLI", P(0, 0), P(10, 0), "R", "90", "V", P(15, 5));
            var rotatedThenVertical = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(90.0, rotatedThenVertical.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(0.0, rotatedThenVertical.Measurement, 6);

            Run(session, "DLI", P(0, 0), P(10, 0), P(20, 1));
            var autoLevel = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(0.0, autoLevel.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(10.0, autoLevel.Measurement, 6);

            Run(session, "DLI", P(0, 0), P(0, 10), P(1, 20));
            var autoPlumb = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(90.0, autoPlumb.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(10.0, autoPlumb.Measurement, 6);

            AssertReopens(session.Document);
        }

        [Theory]
        [InlineData(0.0, 0.0, 10.0, 0.0001, "90", 5.0, 5.0, 180.0, 10.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0001, "90", 20.0, 5.0, 90.0, 0.0001)]
        [InlineData(0.0, 0.0, 10.0, 1.0, "90", 5.0, 5.0, 180.0, 10.0)]
        [InlineData(0.0, 0.0, 10.0, 1E-7, "90", 20.0, 5.0, 180.0, 10.0)]
        [InlineData(0.0, 0.0, 10.0, 0.0, "89", 5.0, 5.0, 179.0, 9.998476951563913)]
        [InlineData(0.0, 0.0, 100.0, 0.0, "60", 50.0, 30.0, 150.0, 86.60254037844386)]
        [InlineData(0.0, 0.0, 100.0, 0.0, "60", 50.0, 5.0, 60.0, 50.0)]
        [InlineData(0.0, 0.0, 100.0, 0.0, "44", -100.0, -100.0, 134.0, 69.46583704589973)]
        [InlineData(0.0, 0.0, 100.0, 0.0, "46", -100.0, -100.0, 46.0, 69.46583704589973)]
        [InlineData(0.0, 0.0, 100.0, 0.0, "300", 50.0, 30.0, 30.0, 86.60254037844386)]
        [InlineData(0.0, 0.0, 100.0, 0.0, "-60", 50.0, 30.0, 30.0, 86.60254037844386)]
        [InlineData(0.0, 0.0, 100.0, 0.0, "0", 150.0, 0.0, 0.0, 100.0)]
        [InlineData(0.0, 0.0, 100.0, 50.0, "180", 130.0, 25.0, 270.0, 50.0)]
        [InlineData(0.0, 0.0, 100.0, 50.0, "180", -30.0, 25.0, 270.0, 50.0)]
        [InlineData(0.0, 0.0, 100.0, 50.0, "180", -30.0, -30.0, 180.0, 100.0)]
        public void DimLinear_RotatedPicksROrRPlus90ByLocationSpan_AsAutoCad(
            double x1,
            double y1,
            double x2,
            double y2,
            string rotationDegrees,
            double locX,
            double locY,
            double expectedDegrees,
            double expectedMeasurement
        )
        {
            // AutoCAD 2021 (accoreconsole): in the frame turned by R, DIMLINEAR R flips to (R + 90) mod 360 when the
            // dimension line location lies outside (or on the edge of) the origins' span along R and strictly inside their
            // span across R, or when the projection along R is zero (<= 1e-6); otherwise it keeps R.
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(x1, y1), P(x2, y2), "R", rotationDegrees, P(locX, locY));

            var dimension = (DxfRotatedDimension)Made(session);
            Assert.Equal(expectedDegrees, dimension.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(expectedMeasurement, dimension.Measurement, 6);
            Assert.Equal(
                expectedDegrees,
                double.Parse(Group(session.Document, dimension.Handle, 50), CultureInfo.InvariantCulture),
                6
            );
            Assert.Equal(
                expectedMeasurement,
                double.Parse(Group(session.Document, dimension.Handle, 42), CultureInfo.InvariantCulture),
                6
            );
            AssertReopens(session.Document);
        }

        [Theory]
        [InlineData(200.0, 60.0, 0.0, 100.0)]
        [InlineData(200.0, 55.0, 0.0, 100.0)]
        [InlineData(-150.0, -5.0, 0.0, 100.0)]
        [InlineData(110.0, 200.0, 0.0, 100.0)]
        [InlineData(500.0, -1.0, 0.0, 100.0)]
        [InlineData(-50.0, 80.0, 0.0, 100.0)]
        [InlineData(-50.0, 25.0, 90.0, 50.0)]
        [InlineData(150.0, 25.0, 90.0, 50.0)]
        [InlineData(50.0, 80.0, 0.0, 100.0)]
        [InlineData(50.0, -30.0, 0.0, 100.0)]
        [InlineData(50.0, 25.0, 0.0, 100.0)]
        [InlineData(99.0, 25.0, 0.0, 100.0)]
        [InlineData(0.0, 25.0, 90.0, 50.0)]
        [InlineData(100.0, 25.0, 90.0, 50.0)]
        [InlineData(0.0001, 25.0, 0.0, 100.0)]
        [InlineData(99.9999, 25.0, 0.0, 100.0)]
        [InlineData(150.0, 0.0, 0.0, 100.0)]
        [InlineData(150.0, 50.0, 0.0, 100.0)]
        [InlineData(-50.0, 0.0, 0.0, 100.0)]
        [InlineData(-50.0, 50.0, 0.0, 100.0)]
        [InlineData(150.0, 0.0001, 90.0, 50.0)]
        [InlineData(150.0, 49.9999, 90.0, 50.0)]
        [InlineData(0.0, 0.0, 0.0, 100.0)]
        [InlineData(100.0, 50.0, 0.0, 100.0)]
        [InlineData(100.0, 0.0, 0.0, 100.0)]
        [InlineData(0.0, 50.0, 0.0, 100.0)]
        public void DimLinear_UnfixedPicksHorizontalOrVerticalBySpanRegionsAndEdges_AsAutoCad(
            double locX,
            double locY,
            double expectedDegrees,
            double expectedMeasurement
        )
        {
            // AutoCAD 2021 (accoreconsole) on (0,0)-(100,50): only points with x <= 0 or x >= 100 and 0 < y < 50 go
            // vertical (90, measuring 50); all 4 corners, inside-both, top/bottom, and y = 0 or y = 50 edges stay
            // horizontal (0, measuring 100).
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(0, 0), P(100, 50), P(locX, locY));

            var dimension = (DxfRotatedDimension)Made(session);
            Assert.Equal(expectedDegrees, dimension.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(expectedMeasurement, dimension.Measurement, 6);
        }

        [Fact]
        public void DimLinear_NearLevelAutoExplicitHVTurnedUcsPreviewAndQdim_MatchAutoCadSpanRule()
        {
            // Near-level (0,0)-(10,0.0001): outside y-span at (30,0.5) stays horizontal (10); strictly inside y-span
            // at (30,0.00005) flips vertical (0.0001); explicit H and V never flip.
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(0, 0), P(10, 0.0001), P(30, 0.5));
            var nearOut = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(0.0, nearOut.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(10.0, nearOut.Measurement, 6);

            Run(session, "DLI", P(0, 0), P(10, 0.0001), P(30, 0.00005));
            var nearIn = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(90.0, nearIn.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(0.0001, nearIn.Measurement, 6);

            Run(session, "DLI", P(0, 0), P(100, 50), "H", P(150, 25));
            var explicitH = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(0.0, explicitH.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(100.0, explicitH.Measurement, 6);

            Run(session, "DLI", P(0, 0), P(100, 50), "V", P(50, 80));
            var explicitV = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(90.0, explicitV.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, explicitV.Measurement, 6);

            Run(session, "DLI", P(0, 0), P(10, 0.0001), "V", P(15, 5));
            var explicitVSmall = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(90.0, explicitVSmall.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(0.0001, explicitVSmall.Measurement, 6);

            // Drag preview matches the made dimension for both unfixed corner (200,60) and Rotated R 60 flip/keep.
            Run(session, "DLI", P(0, 0), P(100, 50));
            PreviewTests.PreviewMakes(session, P(200, 60));
            var previewCorner = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(0.0, previewCorner.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(100.0, previewCorner.Measurement, 6);

            Run(session, "DLI", P(0, 0), P(100, 0), "R", "60");
            PreviewTests.PreviewMakes(session, P(50, 30));
            var previewRotatedFlip = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(150.0, previewRotatedFlip.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(86.60254037844386, previewRotatedFlip.Measurement, 6);

            Run(session, "DLI", P(0, 0), P(100, 0), "R", "60");
            PreviewTests.PreviewMakes(session, P(50, 5));
            var previewRotatedKeep = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(60.0, previewRotatedKeep.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, previewRotatedKeep.Measurement, 6);

            // Turned UCS (Z 30): rule applies in UCS coordinates, writing world angle in [0, 360).
            Run(session, "UCS", "Z", "30");
            Run(session, "DLI", "0,0", "100,50", "200,60");
            var ucsCorner = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(30.0, ucsCorner.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(100.0, ucsCorner.Measurement, 6);

            Run(session, "DLI", "0,0", "100,50", "150,25");
            var ucsSide = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(120.0, ucsSide.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, ucsSide.Measurement, 6);

            Run(session, "DLI", "0,0", "100,0", "R", "60", "50,30");
            var ucsRotFlip = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(180.0, ucsRotFlip.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(86.60254037844386, ucsRotFlip.Measurement, 6);

            Run(session, "DLI", "0,0", "100,0", "R", "60", "50,5");
            var ucsRotKeep = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(90.0, ucsRotKeep.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, ucsRotKeep.Measurement, 6);
            Run(session, "UCS", "W");

            // QDIM goes through LinearAngle: corner (200,60) is horizontal (100), beside (150,25) is vertical (50),
            // and a level line put beside it at (130,2) stays horizontal (100).
            Run(session, "L", P(0, 0), P(100, 50), Enter);
            string diagonal = All<DxfLine>(session.Document.ModelSpace).Last().Handle;
            Run(session, "QDIM", new[] { diagonal }, Enter, P(200, 60));
            var qdimCorner = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(0.0, qdimCorner.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(100.0, qdimCorner.Measurement, 6);

            Run(session, "QDIM", new[] { diagonal }, Enter, P(150, 25));
            var qdimSide = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(270.0, qdimSide.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, qdimSide.Measurement, 6);

            Run(session, "L", P(0, 0), P(100, 0), Enter);
            string levelLine = All<DxfLine>(session.Document.ModelSpace).Last().Handle;
            Run(session, "QDIM", new[] { levelLine }, Enter, P(130, 2));
            var qdimLevel = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(0.0, qdimLevel.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(100.0, qdimLevel.Measurement, 6);

            AssertReopens(session.Document);
        }

        [Fact]
        public void Qdim_OnHorizontalSpanEdgeStaysLevel_AndStrictlyOutsideGoesUpright_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): unlike DIMLINEAR, QDIM stays level on both x-span edges (qdim_100_25,
            // qd_u0, and F_edgeU over (0,0)-(30,80)-(100,20) at (100,40) and (0,40)) and goes upright only strictly
            // outside the x-span while strictly inside the y-span.
            CadCommandSession session = Metric(s => { });
            Run(session, "L", P(0, 0), P(100, 50), Enter);
            string single = All<DxfLine>(session.Document.ModelSpace).Last().Handle;

            foreach (GeoPoint2 edge in new[] { P(100, 25), P(0, 25) })
            {
                Run(session, "QDIM", new[] { single }, Enter, edge);
                var made = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
                Assert.Equal(0.0, made.Rotation * 180.0 / Math.PI, 6);
                Assert.Equal(100.0, made.Measurement, 6);
            }

            foreach (GeoPoint2 outside in new[] { P(100.0001, 25), P(-0.0001, 25) })
            {
                Run(session, "QDIM", new[] { single }, Enter, outside);
                var made = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
                Assert.Equal(270.0, made.Rotation * 180.0 / Math.PI, 6);
                Assert.Equal(50.0, made.Measurement, 6);
            }

            // Two-line chain (0,0)-(30,80)-(100,20), bbox (0,0)-(100,80): F_edgeU at (100,40) and F_u0 at (0,40)
            // make two horizontal dimensions (30 and 70); just outside at (100.0001,40) and (-0.0001,40) make two
            // vertical dimensions (20 and 60).
            Run(session, "L", P(0, 0), P(30, 80), P(100, 20), Enter);
            string[] chain = All<DxfLine>(session.Document.ModelSpace).Skip(1).Select(l => l.Handle).ToArray();

            foreach (GeoPoint2 edge in new[] { P(100, 40), P(0, 40) })
            {
                int before = All<DxfDimension>(session.Document.ModelSpace).Count;
                Run(session, "QDIM", chain, Enter, edge);
                List<DxfRotatedDimension> added = All<DxfDimension>(session.Document.ModelSpace)
                    .Skip(before)
                    .Cast<DxfRotatedDimension>()
                    .ToList();
                Assert.Equal(2, added.Count);
                Assert.All(added, d => Assert.Equal(0.0, d.Rotation * 180.0 / Math.PI, 6));
                Assert.Equal(new[] { 30.0, 70.0 }, added.Select(d => Math.Round(d.Measurement, 6)));
            }

            foreach (GeoPoint2 outside in new[] { P(100.0001, 40), P(-0.0001, 40) })
            {
                int before = All<DxfDimension>(session.Document.ModelSpace).Count;
                Run(session, "QDIM", chain, Enter, outside);
                List<DxfRotatedDimension> added = All<DxfDimension>(session.Document.ModelSpace)
                    .Skip(before)
                    .Cast<DxfRotatedDimension>()
                    .ToList();
                Assert.Equal(2, added.Count);
                Assert.All(added, d => Assert.Equal(270.0, d.Rotation * 180.0 / Math.PI, 6));
                Assert.Equal(new[] { 20.0, 60.0 }, added.Select(d => Math.Round(d.Measurement, 6)));
            }

            AssertReopens(session.Document);
        }

        [Fact]
        public void DimLinear_AfterHorizontalOrVertical_DropsAxisOptionsAndLineBreak_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): after H or V, DIMLINEAR prompts
            // "Specify dimension line location or [Mtext/Text/Angle]:" on one line and refuses H/V/R;
            // after R, all six options stay on the second line until H or V is chosen.
            CadCommandSession session = Metric(s => { });
            Run(session, "DLI", P(0, 0), P(100, 50));
            Assert.Equal(
                "Specify dimension line location or\n[Mtext/Text/Angle/Horizontal/Vertical/Rotated]:",
                session.PromptText
            );

            Run(session, "H");
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "V");
            Assert.Contains("Invalid point input.", session.History.Last());
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "R");
            Assert.Contains("Invalid point input.", session.History.Last());
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "A", "30");
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "T", "abc");
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, P(150, 25));
            var afterH = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(0.0, afterH.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(100.0, afterH.Measurement, 6);
            Assert.Equal("abc", afterH.DimensionText);

            // Explicit V likewise drops H/V/R and the line break, refusing H and R.
            Run(session, "DLI", P(0, 0), P(100, 50), "V");
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);
            Run(session, "H");
            Assert.Contains("Invalid point input.", session.History.Last());
            Run(session, "R");
            Assert.Contains("Invalid point input.", session.History.Last());
            Run(session, "A", "15");
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);
            Run(session, P(50, 80));
            var afterV = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(90.0, afterV.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, afterV.Measurement, 6);

            // Rotated keeps all six options with the line break; choosing V afterwards drops H/V/R.
            Run(session, "DLI", P(0, 0), P(100, 50), "R", "30");
            Assert.Equal(
                "Specify dimension line location or\n[Mtext/Text/Angle/Horizontal/Vertical/Rotated]:",
                session.PromptText
            );
            Run(session, "R", "60");
            Assert.Equal(
                "Specify dimension line location or\n[Mtext/Text/Angle/Horizontal/Vertical/Rotated]:",
                session.PromptText
            );
            Run(session, "V");
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);
            Run(session, P(50, 80));
            var afterRV = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(90.0, afterRV.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, afterRV.Measurement, 6);
        }

        [Fact]
        public void DimAligned_BreaksBeforeKeywordsOnEveryLocationPrompt_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): DIMALIGNED always puts [Mtext/Text/Angle] on a second line,
            // both after two origins (before and after M/T/A) and after <select object>.
            CadCommandSession session = Metric(s => { });
            Run(session, "DAL", P(0, 0), P(100, 40));
            Assert.Equal("Specify dimension line location or\n[Mtext/Text/Angle]:", session.PromptText);

            Run(session, "T", "CUSTOM <>");
            Assert.Equal("Specify dimension line location or\n[Mtext/Text/Angle]:", session.PromptText);

            Run(session, "M", "MTEXT <>");
            Assert.Equal("Specify dimension line location or\n[Mtext/Text/Angle]:", session.PromptText);

            Run(session, "A", "15");
            Assert.Equal("Specify dimension line location or\n[Mtext/Text/Angle]:", session.PromptText);

            Run(session, P(40, 60));
            DxfDimension made = Made(session);
            Assert.Equal("MTEXT <>", made.DimensionText);
            Assert.Equal(15.0, made.TextRotation * 180.0 / Math.PI, 9);

            // Select object branch also puts [Mtext/Text/Angle] on the second line.
            Run(session, "L", P(0, 0), P(100, 40), Enter);
            Run(session, "DAL", Enter, P(50, 20));
            Assert.Equal("Specify dimension line location or\n[Mtext/Text/Angle]:", session.PromptText);
            Run(session, P(40, 60));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void DimRadiusAndDimDiameter_OfferMtextTextAngleOnOneLine_RefuseInvalidInput_AndApplyAngle_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): DIMRADIUS and DIMDIAMETER prompt
            // "Specify dimension line location or [Mtext/Text/Angle]:" on one line, refuse invalid text with
            // "Invalid point input.", accept Mtext, Text and Angle, and rotate the dimension text by Angle.
            CadCommandSession session = Metric(s => { });
            Run(session, "C", P(300, 0), "25");
            Run(session, "A", "C", P(500, 0), P(525, 0), P(500, 25));

            Run(session, "DRA", P(325, 0));
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "BAD");
            Assert.Contains("Invalid point input.", session.History.Last());
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "M");
            Assert.Equal("Enter dimension text <25>:", session.PromptText);
            Run(session, "RM <>");
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "T");
            Assert.Equal("Enter dimension text <25>:", session.PromptText);
            Run(session, "RTXT");
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "A");
            Assert.Equal("Specify angle of dimension text:", session.PromptText);
            Run(session, "20");
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, P(350, 20));
            DxfDimension radiusDim = Made(session);
            Assert.Equal("RTXT", radiusDim.DimensionText);
            Assert.Equal(20.0, radiusDim.TextRotation * 180.0 / Math.PI, 9);
            Assert.Equal(20.0 * Math.PI / 180.0, Words(radiusDim).Rotation, 9);

            // DIMRADIUS on an arc uses the same one-line prompt.
            Run(session, "DRA", P(525, 0));
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);
            Run(session, P(540, 20));
            Assert.False(session.IsRunning);

            // DIMDIAMETER likewise offers [Mtext/Text/Angle] on one line, refuses invalid input, and applies Angle.
            Run(session, "DDI", P(325, 0));
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "BAD");
            Assert.Contains("Invalid point input.", session.History.Last());
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "M", "DM <>");
            Assert.Equal("Specify dimension line location or [Mtext/Text/Angle]:", session.PromptText);

            Run(session, "T", "DTXT", "A", "25", P(350, -20));
            DxfDimension diameterDim = Made(session);
            Assert.Equal("DTXT", diameterDim.DimensionText);
            Assert.Equal(25.0, diameterDim.TextRotation * 180.0 / Math.PI, 9);
            Assert.Equal(25.0 * Math.PI / 180.0, Words(diameterDim).Rotation, 9);

            AssertReopens(session.Document);
        }

        [Fact]
        public void DimAngular_OffersMtextTextAngleQuadrantOnOneLine_RefusesInvalidInput_AndAppliesAngleAndQuadrant_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): DIMANGULAR prompts
            // "Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:" on one line across all four
            // branches (2 lines, arc, circle, vertex), refuses invalid text with "Invalid point input.", accepts
            // Mtext, Text, Angle and Quadrant ("Specify quadrant:" silently re-asks on invalid text or Enter, locks
            // the measured sector and places the dimension text at the chosen location).
            CadCommandSession session = Metric(s => { });
            Run(session, "L", P(0, 0), P(100, 0), Enter);
            Run(session, "L", P(0, 0), P(60, 80), Enter);
            Run(session, "C", P(300, 0), "25");
            Run(session, "A", "C", P(500, 0), P(525, 0), P(500, 25));

            // 1. Two lines: prompt, refusal, Mtext, Text, Angle.
            Run(session, "DAN", P(50, 0), P(30, 40));
            Assert.Equal("Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:", session.PromptText);

            Run(session, "BAD");
            Assert.Contains("Invalid point input.", session.History.Last());
            Assert.Equal("Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:", session.PromptText);

            Run(session, "M", "AM <>");
            Assert.Equal("Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:", session.PromptText);

            Run(session, "T", "ATXT");
            Assert.Equal("Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:", session.PromptText);

            Run(session, "A");
            Assert.Equal("Specify angle of dimension text:", session.PromptText);
            Run(session, "12");
            Assert.Equal("Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:", session.PromptText);

            Run(session, P(50, 20));
            DxfDimension twoLines = Made(session);
            Assert.Equal("ATXT", twoLines.DimensionText);
            Assert.Equal(12.0, twoLines.TextRotation * 180.0 / Math.PI, 9);
            Assert.Equal(12.0 * Math.PI / 180.0, Words(twoLines).Rotation, 9);

            // 2. Two lines with Quadrant: silent re-ask on invalid text / Enter, locked sector measurement, text at pick.
            Run(session, "DAN", P(50, 0), P(30, 40), "Q");
            Assert.Equal("Specify quadrant:", session.PromptText);

            int beforeBad = session.History.Count;
            Run(session, "BAD");
            Assert.Equal("Specify quadrant:", session.PromptText);
            Assert.Equal(beforeBad + 1, session.History.Count);

            int beforeEnter = session.History.Count;
            Run(session, Enter);
            Assert.Equal("Specify quadrant:", session.PromptText);
            Assert.Equal(beforeEnter + 1, session.History.Count);

            Run(session, P(-20, 30));
            Assert.Equal("Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:", session.PromptText);

            Run(session, "T");
            Assert.Equal("Enter dimension text <127>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:", session.PromptText);

            Run(session, P(50, 20));
            var twoLinesQ = (DxfLineAngularDimension2)Made(session);
            Assert.Equal(Math.PI - Math.Atan2(80.0, 60.0), twoLinesQ.Measurement, 9);
            Assert.False(twoLinesQ.UsingDefaultTextPosition);
            Near(new GeoPoint3(50, 20, 0), twoLinesQ.TextPosition);
            Near(new GeoPoint3(-39.8367, 36.2359, 0), twoLinesQ.ArcPoint, 1E-4);

            // 3. Arc with Quadrant outside (270 deg) then location inside (90 deg sector).
            Run(session, "DAN", P(525, 0));
            Assert.Equal("Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:", session.PromptText);
            Run(session, "Q", P(480, -20), P(520, 20));
            var arcQ = (DxfPoint3AngularDimension)Made(session);
            Assert.Equal(1.5 * Math.PI, arcQ.Measurement, 9);
            Assert.False(arcQ.UsingDefaultTextPosition);
            Near(new GeoPoint3(520, 20, 0), arcQ.TextPosition);
            Near(new GeoPoint3(471.716, 0, 0), arcQ.ArcPoint, 1E-3);

            // 4. Circle with Quadrant and Angle.
            Run(session, "DAN", P(325, 0), P(300, 25));
            Assert.Equal("Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:", session.PromptText);
            Run(session, "Q", P(280, -20), "A", "15", P(320, 20));
            var circleQ = (DxfPoint3AngularDimension)Made(session);
            Assert.Equal(1.5 * Math.PI, circleQ.Measurement, 9);
            Assert.Equal(15.0, circleQ.TextRotation * 180.0 / Math.PI, 9);
            Assert.False(circleQ.UsingDefaultTextPosition);
            Near(new GeoPoint3(320, 20, 0), circleQ.TextPosition);
            Near(new GeoPoint3(271.716, 0, 0), circleQ.ArcPoint, 1E-3);

            // 5. Specify vertex with Quadrant and Angle.
            Run(session, "DAN", Enter, P(200, 200), P(250, 200), P(200, 250));
            Assert.Equal("Specify dimension arc line location or [Mtext/Text/Angle/Quadrant]:", session.PromptText);
            Run(session, "Q", P(180, 180), "A", "22", P(230, 230));
            var vertexQ = (DxfPoint3AngularDimension)Made(session);
            Assert.Equal(1.5 * Math.PI, vertexQ.Measurement, 9);
            Assert.Equal(22.0, vertexQ.TextRotation * 180.0 / Math.PI, 9);
            Assert.False(vertexQ.UsingDefaultTextPosition);
            Near(new GeoPoint3(230, 230, 0), vertexQ.TextPosition);
            Near(new GeoPoint3(157.574, 200, 0), vertexQ.ArcPoint, 1E-3);

            AssertReopens(session.Document);
        }

        [Theory]
        [InlineData(50, 20, -39.8367, 36.2359)]
        [InlineData(60, -10, -44.9972, 40.9299)]
        [InlineData(-50, -10, -4.81638, 50.7622)]
        [InlineData(30, -60, -6.33637, 66.7821)]
        [InlineData(-40, 50, -6.0482, 63.745)]
        public void DimAngular_QuadrantWritesTwoThirdsArcPointWhenOutsideNearerFirstRay_AsAutoCad(
            double locX,
            double locY,
            double arcX,
            double arcY
        )
        {
            // AutoCAD 2021 (accoreconsole): with lines (0,0)-(100,0) and (0,0)-(60,80) and Quadrant at (-20,30)
            // locking the 126.87 deg sector (53.13 to 180 deg), AutoCAD writes DXF 16 at two thirds of the sweep when
            // the location lies outside the sector strictly nearer its first ray ((50,20) and (60,-10)), and keeps it
            // at one third when past the second ray ((-50,-10)), equally far from both rays ((30,-60)), or inside ((-40,50)).
            CadCommandSession session = Metric(s => { });
            Run(session, "L", P(0, 0), P(100, 0), Enter);
            Run(session, "L", P(0, 0), P(60, 80), Enter);

            Run(session, "DAN", P(50, 0), P(30, 40), "Q", P(-20, 30), P(locX, locY));
            var dim = (DxfLineAngularDimension2)Made(session);
            Assert.Equal(Math.PI - Math.Atan2(80.0, 60.0), dim.Measurement, 9);
            Assert.False(dim.UsingDefaultTextPosition);
            Near(new GeoPoint3(locX, locY, 0), dim.TextPosition);
            Near(new GeoPoint3(arcX, arcY, 0), dim.ArcPoint, 1E-4);
        }

        [Theory]
        [InlineData("vertex", 180, 180, 213.6808, 237.5877, 200, 160)]
        [InlineData("vertexReversed", 220, 230, 239.3923, 193.0541, 220, 234.641)]
        [InlineData("arc", 480, -20, 513.6808, 37.5877, 500, -40)]
        [InlineData("arc", 510, 10, 486.3192, -37.5877, 520, 34.641)]
        public void DimAngular_QuadrantTwoThirdsArcPointOnVertexAndArc_AsAutoCad(
            string kind,
            double quadX,
            double quadY,
            double locX,
            double locY,
            double arcX,
            double arcY
        )
        {
            // AutoCAD 2021 (accoreconsole, fix3/misc16 review 2): the two-thirds rule also holds for the vertex form
            // (vertex (200,200), ends (250,200) and (200,250), in either pick order, as it follows the counter-clockwise
            // sector) and for an arc centred at (500,0), radius 25, from 0 to 90 degrees. AutoCAD prints 6 figures.
            CadCommandSession session = Metric(s => { });
            if (kind == "arc")
            {
                Run(session, "A", "C", P(500, 0), P(525, 0), P(500, 25));
                Run(session, "DAN", P(517.6777, 17.6777));
            }
            else if (kind == "vertex")
                Run(session, "DAN", Enter, P(200, 200), P(250, 200), P(200, 250));
            else
                Run(session, "DAN", Enter, P(200, 200), P(200, 250), P(250, 200));

            Run(session, "Q", P(quadX, quadY), P(locX, locY));
            var dim = (DxfPoint3AngularDimension)Made(session);
            Assert.False(dim.UsingDefaultTextPosition);
            Near(new GeoPoint3(arcX, arcY, 0), dim.ArcPoint, 1E-3);
        }

        [Fact]
        public void Qdim_UprightWrites270Degrees_WithUnchangedPictureOutwardBaselineAndTurnedUcs_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): QDIM writes upright dimensions at 270 degrees in WCS (300 in UCS Z 30,
            // 30 in UCS Z 120), while drawing the exact same picture as DIMLINEAR's 90-degree vertical dimension and
            // stepping Baseline dimensions outward (+DIMDLI to the right, -DIMDLI to the left).
            CadCommandSession session = Metric(s => { });
            Run(session, "L", P(0, 0), P(100, 50), Enter);
            string line = All<DxfLine>(session.Document.ModelSpace).Single().Handle;

            Run(session, "DLI", P(0, 0), P(100, 50), P(150, 25));
            var linear = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(90.0, linear.Rotation * 180.0 / Math.PI, 6);

            Run(session, "QDIM", new[] { line }, Enter, P(150, 25));
            var qdimRight = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(270.0, qdimRight.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, qdimRight.Measurement, 6);

            // Picture is unchanged: same extension/dimension lines, arrowheads and MTEXT placement and angle.
            List<DxfLine> linearLines = linear.DimBlock.OfType<DxfLine>().ToList();
            List<DxfLine> qdimLines = qdimRight.DimBlock.OfType<DxfLine>().ToList();
            Assert.Equal(linearLines.Count, qdimLines.Count);

            for (int i = 0; i < linearLines.Count; i++)
            {
                Near(linearLines[i].StartPoint, qdimLines[i].StartPoint, 1E-6);
                Near(linearLines[i].EndPoint, qdimLines[i].EndPoint, 1E-6);
            }

            List<DxfSolid> linearArrows = linear.DimBlock.OfType<DxfSolid>().ToList();
            List<DxfSolid> qdimArrows = qdimRight.DimBlock.OfType<DxfSolid>().ToList();
            Assert.Equal(linearArrows.Count, qdimArrows.Count);

            for (int i = 0; i < linearArrows.Count; i++)
            {
                Near(linearArrows[i].GetPointAt(0), qdimArrows[i].GetPointAt(0), 1E-6);
                Near(linearArrows[i].GetPointAt(1), qdimArrows[i].GetPointAt(1), 1E-6);
                Near(linearArrows[i].GetPointAt(2), qdimArrows[i].GetPointAt(2), 1E-6);
            }

            DxfMText linearText = linear.DimBlock.OfType<DxfMText>().Single();
            DxfMText qdimText = qdimRight.DimBlock.OfType<DxfMText>().Single();
            Assert.Equal(linearText.Contents, qdimText.Contents);
            Near(linearText.Location, qdimText.Location, 1E-6);
            Assert.Equal(linearText.Rotation, qdimText.Rotation, 6);

            // Left side also stores 270 degrees.
            Run(session, "QDIM", new[] { line }, Enter, P(-50, 25));
            var qdimLeft = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(270.0, qdimLeft.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, qdimLeft.Measurement, 6);

            // Baseline upright steps outward: +spacing on the right, -spacing on the left.
            DxfDimStyleTableRecord style = session.Document.Database.DimStyleTable["Standard"];
            double spacing = style.Dimdli * (style.Dimscale > 0.0 ? style.Dimscale : 1.0);
            Run(session, "L", P(0, 0), P(30, 80), P(100, 20), Enter);
            string[] chain = All<DxfLine>(session.Document.ModelSpace).Skip(1).Select(l => l.Handle).ToArray();

            int beforeRight = All<DxfDimension>(session.Document.ModelSpace).Count;
            Run(session, "QDIM", chain, Enter, "B", P(150, 25));
            List<DxfRotatedDimension> baseRight = All<DxfDimension>(session.Document.ModelSpace)
                .Skip(beforeRight)
                .Cast<DxfRotatedDimension>()
                .ToList();
            Assert.Equal(2, baseRight.Count);
            Assert.All(baseRight, d => Assert.Equal(270.0, d.Rotation * 180.0 / Math.PI, 6));
            Assert.Equal(
                new[] { 150.0, Math.Round(150.0 + spacing, 6) },
                baseRight.Select(d => Math.Round(d.DimLinePoint.X, 6))
            );

            int beforeLeft = All<DxfDimension>(session.Document.ModelSpace).Count;
            Run(session, "QDIM", chain, Enter, "B", P(-50, 25));
            List<DxfRotatedDimension> baseLeft = All<DxfDimension>(session.Document.ModelSpace)
                .Skip(beforeLeft)
                .Cast<DxfRotatedDimension>()
                .ToList();
            Assert.Equal(2, baseLeft.Count);
            Assert.All(baseLeft, d => Assert.Equal(270.0, d.Rotation * 180.0 / Math.PI, 6));
            Assert.Equal(
                new[] { -50.0, Math.Round(-50.0 - spacing, 6) },
                baseLeft.Select(d => Math.Round(d.DimLinePoint.X, 6))
            );

            // Turned UCS: UCS Z 30 -> 300 degrees; UCS Z 120 -> 30 degrees (mod 360).
            Run(session, "UCS", "Z", "30");
            Run(session, "L", "0,0", "100,50", Enter);
            string ucsLine30 = All<DxfLine>(session.Document.ModelSpace).Last().Handle;
            Run(session, "QDIM", new[] { ucsLine30 }, Enter, "150,25");
            var qdimUcs30 = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(300.0, qdimUcs30.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, qdimUcs30.Measurement, 6);

            Run(session, "UCS", "W");
            Run(session, "UCS", "Z", "120");
            Run(session, "L", "0,0", "100,50", Enter);
            string ucsLine120 = All<DxfLine>(session.Document.ModelSpace).Last().Handle;
            Run(session, "QDIM", new[] { ucsLine120 }, Enter, "150,25");
            var qdimUcs120 = (DxfRotatedDimension)All<DxfDimension>(session.Document.ModelSpace).Last();
            Assert.Equal(30.0, qdimUcs120.Rotation * 180.0 / Math.PI, 6);
            Assert.Equal(50.0, qdimUcs120.Measurement, 6);
            Run(session, "UCS", "W");

            AssertReopens(session.Document);
        }
    }
}
