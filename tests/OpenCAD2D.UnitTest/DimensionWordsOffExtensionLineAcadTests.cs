using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Words put on or just past an extension line by DIMTEDIT and DIMUPT, as AutoCAD 2021 pushes them out under DIMTMOVE 0:
    /// arrowheads and words 2.5 high, DIMGAP 0.625, "40.00" 8.75 wide on a line 40 long, so the words stand 7.5 out.
    /// </summary>
    public class DimensionWordsOffExtensionLineAcadTests
    {
        private static CadCommandSession Metric(Action<DxfDimStyleTableRecord> set = null)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimexo = 0.625;
            style.Dimexe = 1.25;
            style.Dimdec = 2;
            style.Dimzin = 0;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimatfit = 3;
            style.Dimtmove = 0;
            set?.Invoke(style);
            StandardCurrent(document.Database);
            return Session(document);
        }

        private static DxfDimension Made(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

        private static void Near(double expected, double actual) =>
            Assert.InRange(actual, expected - 1E-3, expected + 1E-3);

        // Along the line from the first origin, the line at the angle given, the point of DIMTEDIT on it.
        private static double Edited(double degrees, double along, Action<DxfDimStyleTableRecord> set = null)
        {
            CadCommandSession session = Metric(set);
            double a = degrees * Math.PI / 180.0;
            var u = new GeoVector2(Math.Cos(a), Math.Sin(a));
            var v = new GeoVector2(-u.Y, u.X);
            var origin = new GeoPoint2(0, 0);
            Run(session, "DIMALIGNED", origin, origin + u * 40.0, origin + u * 20.0 + v * 10.0);
            DxfDimension dimension = Made(session);
            Run(session, "DIMTEDIT", new[] { dimension.Handle }, origin + u * along + v * 10.0);
            return (dimension.TextPosition.X - origin.X) * u.X + (dimension.TextPosition.Y - origin.Y) * u.Y;
        }

        [Fact]
        public void TextPositionXTypedInProperties_IsPushedOffTheExtensionLine()
        {
            // AutoCAD 2021: TextPosition (-1, 20) set on "40.00" over a line 40 long at 20 stands at -7.5.
            CadCommandSession session = Metric();
            Run(session, "DIMLINEAR", P(0, 0), P(40, 0), P(20, 20));
            DxfDimension dimension = Made(session);

            Assert.True(
                CadPropertyEditor.Set(session.Document, new[] { dimension.Handle }, "Text position X", "-1").Succeeded
            );

            Near(-7.5, dimension.TextPosition.X);
        }

        [Fact]
        public void WordsAThousandthInsideTheFirstExtensionLineStay()
        {
            Near(0.001, Edited(0, 0.001));
        }

        // AutoCAD 2021 on a level line of 40: the words put at 47.5 stand there; turned 10 they need more room and move to 47.58
        // (40 + 2.5 + the half of "40.00" and the gap over cos 10), turned 90 or on a line along 30 degrees they stay.
        [Theory]
        [InlineData(0.0, "10", 47.5, true)]
        [InlineData(0.0, "90", 47.5, false)]
        [InlineData(30.0, "40", 47.5, false)]
        public void DimteditAngleMovesWordsOnALevelLineOutAgain(double slope, string turned, double put, bool moves)
        {
            CadCommandSession session = Metric();
            double a = slope * Math.PI / 180.0;
            var u = new GeoVector2(Math.Cos(a), Math.Sin(a));
            var v = new GeoVector2(-u.Y, u.X);
            var origin = new GeoPoint2(0, 0);
            Run(session, "DIMALIGNED", origin, origin + u * 40.0, origin + u * 20.0 + v * 10.0);
            DxfDimension dimension = Made(session);
            Run(session, "DIMTEDIT", new[] { dimension.Handle }, origin + u * put + v * 10.0);
            double before = dimension.TextPosition.X * u.X + dimension.TextPosition.Y * u.Y;

            Run(session, "DIMTEDIT", new[] { dimension.Handle }, "Angle", turned);

            double after = dimension.TextPosition.X * u.X + dimension.TextPosition.Y * u.Y;
            Assert.Equal(moves, after > before + 1E-3);
        }

        [Theory]
        [InlineData(-14.0, -14.0)]
        [InlineData(-7.6, -7.6)]
        [InlineData(-7.4, -7.5)]
        [InlineData(0.0, -7.5)]
        [InlineData(0.5, 0.5)]
        [InlineData(20.0, 20.0)]
        [InlineData(39.5, 39.5)]
        [InlineData(40.0, 47.5)]
        [InlineData(47.4, 47.5)]
        [InlineData(47.6, 47.6)]
        public void WordsOnOrJustPastAnExtensionLineArePushedOut(double given, double stands)
        {
            foreach (double degrees in new[] { 0.0, 30.0, 90.0, 150.0 })
            {
                Near(stands, Edited(degrees, given));
            }
        }

        [Fact]
        public void TheArrowheadCountsTwiceUnderDimatfit0And1_ATickIsTwiceDimtsz()
        {
            Near(-10.0, Edited(0, -1.0, s => s.Dimatfit = 0));
            Near(-10.0, Edited(0, -1.0, s => s.Dimatfit = 1));
            Near(-7.5, Edited(0, -1.0, s => s.Dimatfit = 2));
            Near(-9.0, Edited(0, -1.0, s => s.Dimtsz = 2.0));
        }

        [Fact]
        public void LevelWordsOnASlantingLineTakeLessRoom()
        {
            // AutoCAD 2021 under DIMTOH: DIMASZ and (half the words and the gap) times the cosine of the line's angle.
            Near(-6.8301, Edited(30, -1.0, s => s.Dimtoh = true));
            Near(-5.0, Edited(60, -1.0, s => s.Dimtoh = true));
            Near(-2.5, Edited(90, -1.0, s => s.Dimtoh = true));
            Near(-8.9952, Edited(30, -1.0, s =>
                {
                    s.Dimtoh = true;
                    s.Dimtad = 0;
                }));
        }

        [Fact]
        public void UnderDimtmove1And2TheWordsStayAtThePoint()
        {
            Near(-1.0, Edited(0, -1.0, s => s.Dimtmove = 1));
            Near(-1.0, Edited(0, -1.0, s => s.Dimtmove = 2));
        }

        [Fact]
        public void TurnedWordsTakeTheRoomTheLineHasThroughThem()
        {
            CadCommandSession session = Metric();
            Run(session, "DIMALIGNED", new GeoPoint2(0, 0), new GeoPoint2(40, 0), new GeoPoint2(20, 10));
            DxfDimension dimension = Made(session);
            Run(session, "DIMTEDIT", new[] { dimension.Handle }, "Angle", "30");
            Run(session, "DIMTEDIT", new[] { dimension.Handle }, new GeoPoint2(-1, 10));
            Near(-6.25, dimension.TextPosition.X);
        }

        [Theory]
        [InlineData(-1.0, -7.5)]
        [InlineData(42.0, 47.5)]
        [InlineData(8.0, 8.0)]
        public void DimuptPushesThemTooWhenTheDimensionIsMade(double given, double stands)
        {
            CadCommandSession session = Metric(s => s.Dimupt = true);
            Run(session, "DIMLINEAR", new GeoPoint2(0, 0), new GeoPoint2(40, 0), new GeoPoint2(given, 10));
            Near(stands, Made(session).TextPosition.X);
        }
    }
}
