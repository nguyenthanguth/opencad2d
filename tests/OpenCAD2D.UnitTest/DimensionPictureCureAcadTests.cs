using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Records of dimensions as AutoCAD 2021 wrote them with accoreconsole, drawn again and compared with its pictures, in
    /// millimetres (Arial, DIMTXT and DIMASZ 2.5, DIMGAP and DIMEXO 0.625, DIMEXE 1.25, DIMTAD 1, no decimals): an extension
    /// line of a point on the dimension line, the words after \X, the box of a basic ordinate, dimensions of a turned UCS and one suppressed dimension line of an angle.
    /// </summary>
    public class DimensionPictureCureAcadTests
    {
        // AutoCAD writes the direction of a UCS turned 30 degrees as group 51.
        private const double Turn = 11.0 * Math.PI / 6.0;

        private static DxfDatabase Metric(Action<DxfDimStyleTableRecord> set = null)
        {
            DxfDatabase database = Blank().Database;
            database.TextStyleTable["Standard"].FileName = "arial.ttf";
            DxfDimStyleTableRecord style = database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimexo = 0.625;
            style.Dimexe = 1.25;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = true;
            style.Dimatfit = 3;
            style.Dimdec = 0;
            style.Dimadec = 0;
            style.Dimcen = 2.5;
            style.Dimtxsty = database.TextStyleTable["Standard"];
            set?.Invoke(style);
            StandardCurrent(database);
            return database;
        }

        private static GeoPoint3 At(double x, double y) => new GeoPoint3(x, y, 0.0);

        private static List<DxfEntity> Drawn(DxfDatabase database, DxfDimension dimension)
        {
            var block = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(block);
            dimension.DimBlock = block;
            database.ModelSpace.AppendEntity(dimension);
            Assert.True(CadDimensionPicture.Redraw(dimension));
            return dimension.DimBlock.Where(e => !e.IsErased).ToList();
        }

        private static void HasLine(List<DxfEntity> parts, double x1, double y1, double x2, double y2)
        {
            GeoPoint3 from = At(x1, y1);
            GeoPoint3 to = At(x2, y2);
            Assert.Contains(parts.OfType<DxfLine>(), l =>
                (l.StartPoint.DistanceTo(from) < 1E-2 && l.EndPoint.DistanceTo(to) < 1E-2)
                || (l.StartPoint.DistanceTo(to) < 1E-2 && l.EndPoint.DistanceTo(from) < 1E-2)
            );
        }

        private static DxfMText Words(List<DxfEntity> parts) => Assert.Single(parts.OfType<DxfMText>());

        private static void WordsAt(List<DxfEntity> parts, double x, double y) =>
            Assert.True(Words(parts).Location.DistanceTo(At(x, y)) < 1E-3, Words(parts).Location.ToString());

        [Fact]
        public void APointOnALevelDimensionLineHasItsExtensionLineUpwards()
        {
            DxfDatabase database = Metric();
            var dimension = new DxfRotatedDimension(
                0.0,
                At(0, 0),
                At(30, 10),
                At(30, 10),
                "",
                database.DimStyleTable["Standard"]
            );

            HasLine(Drawn(database, dimension), 30, 10.625, 30, 11.25);
        }

        [Fact]
        public void APointOnAnUprightDimensionLineHasItsExtensionLineToTheLeft()
        {
            DxfDatabase database = Metric();
            var dimension = new DxfRotatedDimension(
                Math.PI / 2.0,
                At(100, 0),
                At(110, 30),
                At(110, 30),
                "",
                database.DimStyleTable["Standard"]
            );

            HasLine(Drawn(database, dimension), 109.375, 30, 108.75, 30);
        }

        [Fact]
        public void TheWordsAfterXOfARadiusAreASecondLine()
        {
            DxfDatabase database = Metric();
            var dimension = new DxfRadialDimension(
                At(200, 0),
                At(209.5242, 3.0478),
                0.0,
                "<>\\Xbelow",
                database.DimStyleTable["Standard"]
            );
            dimension.TextPosition = At(225, 8);

            List<DxfEntity> parts = Drawn(database, dimension);

            Assert.Equal("\\A1;R10\\Pbelow", Words(parts).Contents);
            WordsAt(parts, 225, 8);
            HasLine(parts, 229.819, 9.5421, 211.9053, 3.8097);
        }

        [Fact]
        public void TheWordsAfterXOfARadiusAlongItsLineOutsideAreWrittenUnderIt()
        {
            DxfDatabase database = Metric();
            var dimension = new DxfRadialDimension(
                At(0, 0),
                At(9.3633, 3.5112),
                0.0,
                "<>\\Xbelow",
                database.DimStyleTable["Standard"]
            );
            dimension.TextPosition = At(18.782, 7.043);
            dimension.UsingDefaultTextPosition = true;

            List<DxfEntity> parts = Drawn(database, dimension);

            List<DxfMText> words = parts.OfType<DxfMText>().ToList();
            Assert.Equal(new[] { "\\A1;R10", "\\A1;below" }, words.Select(w => w.Contents).ToArray());
            Assert.True(words[0].Location.DistanceTo(At(18.115, 8.824)) < 2E-3, words[0].Location.ToString());
            Assert.True(words[1].Location.DistanceTo(At(19.448, 5.269)) < 2E-3, words[1].Location.ToString());
            Assert.True(dimension.TextPosition.DistanceTo(At(18.782, 7.043)) < 2E-3);
        }

        [Fact]
        public void TheWordsAfterXOfAnAngleAreASecondLine()
        {
            DxfDatabase database = Metric();
            var dimension = new DxfPoint3AngularDimension(
                At(300, 0),
                At(340, 0),
                At(320, 34.641016151377549),
                At(326.9251, 9.7999),
                "<>\\Xbelow",
                database.DimStyleTable["Standard"]
            );

            List<DxfEntity> parts = Drawn(database, dimension);

            Assert.Equal("\\A1;60\u00B0\\Pbelow", Words(parts).Contents);
            WordsAt(parts, 324.8143, 14.3265);
        }

        [Fact]
        public void ABasicOrdinateHasItsWordsTheGapOffTheLeaderAndABoxAboutThem()
        {
            DxfDatabase database = Metric(s => s.Dimgap = -0.625);
            var dimension = new DxfOrdinateDimension(
                true,
                At(400, 5),
                At(400, 25),
                "",
                database.DimStyleTable["Standard"]
            );

            List<DxfEntity> parts = Drawn(database, dimension);

            WordsAt(parts, 397.4736, 28.4328);
            HasLine(parts, 399.375, 25, 399.375, 31.8656);
            HasLine(parts, 395.5721, 31.8656, 395.5721, 25);
        }

        [Fact]
        public void ALinearDimensionOfATurnedUcsIsDrawnAlongItsAxesAndKeepsItsRecord()
        {
            DxfDatabase database = Metric();
            var dimension = new DxfRotatedDimension(
                Math.PI / 6.0,
                At(500, 0),
                At(534.641, 20),
                At(529.641, 28.6603),
                "",
                database.DimStyleTable["Standard"]
            );
            dimension.HorizontalRotation = Turn;

            List<DxfEntity> parts = Drawn(database, dimension);

            WordsAt(parts, 511.3698, 20.3069);
            Assert.Equal(Math.PI / 6.0, Words(parts).Rotation, 5);
            HasLine(parts, 497.1651, 9.9103, 527.476, 27.4103);
            HasLine(parts, 499.6875, 0.5413, 494.375, 9.7428);
            Assert.Equal(Turn, dimension.HorizontalRotation, 12);
            Assert.Equal(Math.PI / 6.0, dimension.Rotation, 12);
            Assert.True(dimension.XLine1Point.DistanceTo(At(500, 0)) < 1E-9);
            Assert.True(dimension.XLine2Point.DistanceTo(At(534.641, 20)) < 1E-9);
            Assert.True(dimension.DimLinePoint.DistanceTo(At(529.641, 28.6603)) < 1E-9);
        }

        [Fact]
        public void WordsOfAUcsTurnedPastAQuarterReadAlongItsAxes()
        {
            // AutoCAD 2021, a UCS turned 160 degrees: the words run at 200, upright in the UCS, not at 20.
            DxfDatabase database = Metric();
            var dimension = new DxfRotatedDimension(
                10.0 * Math.PI / 9.0,
                At(7000, 1000),
                At(6981.2061, 993.1596),
                At(6978.47, 1000.6771),
                "",
                database.DimStyleTable["Standard"]
            );
            dimension.HorizontalRotation = 8.0 * Math.PI / 9.0;

            List<DxfEntity> parts = Drawn(database, dimension);

            Assert.Equal(10.0 * Math.PI / 9.0, Words(parts).Rotation, 5);
            WordsAt(parts, 6988.5172, 1002.3106);
        }

        [Fact]
        public void ARadiusOfATurnedUcsHasItsWordsTurnedAsAutoCADTurnsThem()
        {
            DxfDatabase database = Metric();
            var dimension = new DxfRadialDimension(
                At(600, 0),
                At(606.3532, 7.7225),
                0.0,
                "",
                database.DimStyleTable["Standard"]
            );
            dimension.HorizontalRotation = Turn;
            dimension.TextPosition = At(610.3535, 15.5777);
            dimension.UsingDefaultTextPosition = true;

            List<DxfEntity> parts = Drawn(database, dimension);

            // Its MTEXT runs (0.6353, 0.7722): 30 degrees of the UCS and the 20.6 of the line in it.
            Assert.Equal(0.88237, Words(parts).Rotation, 4);
            WordsAt(parts, 610.3535, 15.5777);
            HasLine(parts, 614.1138, 17.1556, 607.9415, 9.6531);
        }

        private static double Degrees(double radians) => radians * 180.0 / Math.PI;

        [Fact]
        public void OneSuppressedHalfOfAnAngleLosesItsSideWhereTheArrowheadsAreOutAndTheWordsIn()
        {
            // AutoCAD 2021, 4 degrees at 10 with DIMASZ and DIMTXT 0.18 and DIMSD1: the second tail and arrowhead only.
            DxfDatabase database = Metric(s =>
            {
                s.Dimasz = 0.18;
                s.Dimtxt = 0.18;
                s.Dimgap = 0.09;
                s.Dimexo = 0.0625;
                s.Dimexe = 0.18;
                s.Dimtad = 0;
                s.Dimtih = true;
                s.Dimtoh = true;
                s.Dimtofl = false;
                s.Dimsd1 = true;
            });
            GeoPoint3 Round(double degrees, double radius) =>
                At(radius * Math.Cos(degrees * Math.PI / 180.0), radius * Math.Sin(degrees * Math.PI / 180.0));
            var dimension = new DxfPoint3AngularDimension(
                At(0, 0),
                Round(20, 20),
                Round(24, 20),
                Round(20 + 4.0 / 3.0, 10),
                "",
                database.DimStyleTable["Standard"]
            );

            List<DxfEntity> parts = Drawn(database, dimension);

            DxfArc tail = Assert.Single(parts.OfType<DxfArc>());
            Assert.Equal(25.031, Degrees(tail.StartAngle), 2);
            Assert.Equal(26.063, Degrees(tail.EndAngle), 2);
            DxfSolid head = Assert.Single(parts.OfType<DxfSolid>());
            Assert.Contains(Enumerable.Range(0, 3), i =>
                head.GetPointAt((short)i).DistanceTo(At(9.1355, 4.0674)) < 1E-3
            );
        }

        [Fact]
        public void OneSuppressedHalfOfAnAngleKeepsBothSidesWhereTheFitMovedTheWordsOut()
        {
            // A record of AutoCAD 2021 with DIMSD2: the words stand beside the angle, and both arrowheads and arcs stay.
            DxfDatabase database = Metric(s => s.Dimsd2 = true);
            var dimension = new DxfPoint3AngularDimension(
                At(10000, 22000),
                At(10000.955155, 21992.863637),
                At(10006.659438, 21997.26287),
                At(10004.433944, 21995.957707),
                "",
                database.DimStyleTable["Standard"]
            );

            List<DxfEntity> parts = Drawn(database, dimension);

            Assert.Equal(2, parts.OfType<DxfSolid>().Count());
            Assert.Contains(parts.OfType<DxfArc>(), a =>
                Math.Abs(Degrees(a.StartAngle) - 301.673) < 1E-2 && Math.Abs(Degrees(a.EndAngle) - 313.607) < 1E-2
            );
        }
    }
}
