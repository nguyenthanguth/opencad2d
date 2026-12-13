using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The text of a complex linetype kept upright (U of acad.lin, flag 8 of group 74: AutoCAD 2021 writes GAS_LINE's gap as
    /// <c>74 10</c>) is turned half round about its middle where its direction points to the left (cosine below nought; straight
    /// up and straight down are not turned), as AutoCAD's PDF plots of GAS_LINE show: a line that runs right to left reads left to
    /// right, and on an arc the text is turned by 31 degrees where the tangent runs at 211. The tests read the flag from a DXF
    /// the drawing is saved to and opened from, so they hold with a GeometryHelper that cannot yet write the flag as well as with
    /// one that can.
    /// </summary>
    public class Om1LinetypeUprightTests
    {
        private static CadDocument UprightGasDrawing()
        {
            CadDocument made = Blank();
            CadLinetypes.Load(
                made,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == "GAS_LINE"),
                CadLinetypeFile.BuiltInName
            );
            string text = made.Database.ToText();

            // The gap that carries GAS is the one 74 of 2 or 10 of the record.
            string upright = text.Replace(" 74\n2\n 75\n0\n", " 74\n10\n 75\n0\n");
            Assert.Contains(" 74\n10\n 75\n0\n", upright);

            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(upright)))
            {
                CadDocument document = CadDocument.Open(stream, "upright.dxf");

                // A font the ink of the words can be measured in.
                document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
                return document;
            }
        }

        private static DisplayList2 Drawn(DxfEntity entity)
        {
            CadDocument document = UprightGasDrawing();
            entity.Linetype = "GAS_LINE";
            document.Database.ModelSpace.AppendEntity(entity);
            return new DisplayBuilder(document.Database, document).Build(document.Database.ModelSpace, true);
        }

        /// <summary>The middle of the ink of GAS 2.54 high in Standard, in the text's own axes.</summary>
        private static void Middle(out double x, out double y)
        {
            CadDocument document = UprightGasDrawing();
            var builder = new DisplayBuilder(document.Database, document);
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "GAS",
                Height = 2.54,
                TextStyleName = "STANDARD",
            };
            Assert.True(builder.InkOf(text, out _, out double left, out double right));
            Assert.True(builder.InkHeightOf(text, out double bottom, out double top));
            x = (left + right) / 2.0;
            y = (bottom + top) / 2.0;
        }

        private static double Turn(double angle) => Math.IEEERemainder(angle, 2.0 * Math.PI);

        [Fact]
        public void ALineThatRunsRightToLeft_HasItsTextReadFromLeftToRight_ThroughTheSameMiddle()
        {
            Middle(out double cx, out double cy);

            DisplayList2 list = Drawn(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(0, 0, 0)));

            DisplayText2[] texts = list.Items.OfType<DisplayText2>().OrderByDescending(t => t.X).ToArray();
            Assert.Equal(4, texts.Length);

            // GAS is set at 13.17, 37.3, 61.43 and 85.56 from the start of the line, 100 (17.78, 41.91, 66.04 and 90.17 less the 4.61 the
            // pattern starts before the line, as AutoCAD lays it out). Unturned its start would be at x = 100 - d
            // - (-2.54) and y = 1.27 (its offset turned half round with the line) and its middle at that less the middle (cx, cy);
            // turned about that middle it keeps the place and reads along the X axis.
            double[] along = { 13.17, 37.3, 61.43, 85.56 };

            for (int i = 0; i < 4; i++)
            {
                DisplayText2 text = texts[i];
                Assert.Equal(0.0, Turn(text.Rotation), 9);
                // The phase of a pattern is kept to 1/4096 of its length (0.006): a few thousandths.
                Assert.InRange(
                    text.X,
                    100 - along[i] + 2.54 - cx - cx - 0.005,
                    100 - along[i] + 2.54 - cx - cx + 0.005
                );
                Assert.Equal(1.27 - cy - cy, text.Y, 6);
            }
        }

        [Fact]
        public void ALineThatRunsLeftToRight_IsNotTurned()
        {
            DisplayList2 list = Drawn(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));

            Assert.All(list.Items.OfType<DisplayText2>(), t => Assert.Equal(0.0, Turn(t.Rotation), 9));
        }

        [Fact]
        public void ALineThatRunsStraightDown_IsNotTurned_AndOneThatRunsStraightUpIsNot()
        {
            DisplayText2 down = Assert.Single(
                Drawn(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, -30, 0))).Items.OfType<DisplayText2>()
            );
            DisplayText2 up = Assert.Single(
                Drawn(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 30, 0))).Items.OfType<DisplayText2>()
            );

            Assert.Equal(-Math.PI / 2.0, Turn(down.Rotation), 9);
            Assert.Equal(Math.PI / 2.0, Turn(up.Rotation), 9);

            // Down: the line's left is to the east, so the start is at (-1.27, -14.365 + 2.54): 30 is a pattern of 24.13 and 5.87, which
            // starts 3.415 before the line.
            Assert.Equal(-1.27, down.X, 9);
            Assert.InRange(down.Y, -14.365 + 2.54 - 0.005, -14.365 + 2.54 + 0.005);
        }

        [Fact]
        public void ACircle_HasEveryTextReadableFromLeftToRight_AndTheFirstTurnedAsAutoCadTurnsIt()
        {
            DisplayList2 list = Drawn(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 20.0));

            DisplayText2[] texts = list.Items.OfType<DisplayText2>().ToArray();
            Assert.Equal(5, texts.Length);
            Assert.All(texts, t => Assert.True(Math.Cos(t.Rotation) > -1E-9, "turned " + t.Rotation));

            // 125.66 round is 5.2 patterns of 24.13, laid out as 5 of 25.13 (the pattern is stretched by 1.0415, to go round whole times),
            // so the first is at 18.52 round, 53.05 degrees, where the tangent runs at 143.05: it is turned half round, to 323.05.
            double first = 17.78 * (2.0 * Math.PI * 20.0 / (5.0 * 24.13)) / 20.0 + Math.PI / 2.0 + Math.PI;
            Assert.Contains(texts, t => Math.Abs(Turn(t.Rotation - first)) < 1E-6);
        }

        [Fact]
        public void APatternThatStartsWithAGap_CountsTheTextsFromWhereItsFirstDashBegins()
        {
            // A gap of 4 carrying T, a dash of 6, a gap of 2: the display's pattern starts at the dash (6 on, 6 off), 4 into the
            // linetype, so T, which is at 4, is at the start of the dash: at 0, 12 and 24 along a line 30 long.
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var record = new DxfLinetypeTableRecord { Name = "LEADGAP", NumDashes = 3 };
            record.SetDashLengthAt(0, -4.0);
            record.SetTextAt(0, "T");
            record.SetShapeStyleAt(0, db.TextStyleTable["Standard"]);
            record.SetShapeScaleAt(0, 2.0);
            record.SetDashLengthAt(1, 6.0);
            record.SetDashLengthAt(2, -2.0);
            db.LinetypeTable.Add(record);
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0)) { Linetype = "LEADGAP" }
            );

            DisplayList2 list = new DisplayBuilder(db, document).Build(db.ModelSpace, true);

            DisplayPolyline2 line = list.Items.OfType<DisplayPolyline2>().Single();
            Assert.Equal(new[] { 6.0, 6.0 }, line.Style.Dashes);
            Assert.Equal(
                new[] { 0.0, 12.0, 24.0 },
                list.Items.OfType<DisplayText2>().OrderBy(t => t.X).Select(t => Math.Round(t.X, 9)).ToArray()
            );
        }

        [Fact]
        public void TheBuiltInGasLine_IsWrittenToADrawingWithItsTextUpright()
        {
            CadDocument document = Blank();
            CadLinetypes.Load(
                document,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == "GAS_LINE"),
                CadLinetypeFile.BuiltInName
            );

            Assert.True(document.Database.LinetypeTable["GAS_LINE"].ShapeIsUprightAt(1));
        }
    }
}
