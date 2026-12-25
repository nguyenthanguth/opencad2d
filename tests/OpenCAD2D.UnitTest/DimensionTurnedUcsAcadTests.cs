using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Dimensions made by the DIM commands in a UCS turned about z, compared with those AutoCAD 2021 made in accoreconsole in
    /// the same UCS (160 degrees): group 51, the point of the words and the direction they are drawn in. Points are typed in
    /// the UCS; the records are in the world.
    /// </summary>
    public class DimensionTurnedUcsAcadTests
    {
        private const double Horizontal = 200.0 * Math.PI / 180.0;

        private static CadCommandSession Turned()
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimtxsty = document.Database.TextStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimtxt = 100.0;
            style.Dimasz = 50.0;
            style.Dimgap = 30.0;
            style.Dimexe = 40.0;
            style.Dimexo = 20.0;
            style.Dimdec = 0;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = false;
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "160");
            return session;
        }

        private static DxfDimension Last(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

        private static void At(double x, double y, GeoPoint3 point) =>
            Assert.True(
                Math.Abs(point.X - x) < 0.06 && Math.Abs(point.Y - y) < 0.06,
                string.Format(CultureInfo.InvariantCulture, "({0}, {1}) against ({2}, {3})", x, y, point.X, point.Y)
            );

        private static void Words(DxfDimension dimension, double degrees)
        {
            DxfMText words = dimension.DimBlock.OfType<DxfMText>().First(m => !m.IsErased);
            double turn = words.Rotation - degrees * Math.PI / 180.0;
            Assert.True(Math.Abs(Math.Sin(turn / 2.0)) < 1E-6, (words.Rotation * 180.0 / Math.PI).ToString());
        }

        [Fact]
        public void ALinearDimensionWritesTheUcsAsGroupFiftyOneAndItsWordsReadAlongIt()
        {
            CadCommandSession session = Turned();
            Run(session, "DIMLINEAR", "0,0", "1000,300", "500,800");

            var dimension = (DxfRotatedDimension)Last(session);
            Assert.Equal(Horizontal, dimension.HorizontalRotation, 5);
            At(-1213.31, -409.734, dimension.DimLinePoint);
            At(-771.186, -656.913, dimension.TextPosition);
            Words(dimension, 160.0);
        }

        [Fact]
        public void AnUprightOneAndAnAlignedOneReadAsTheUcsDoes()
        {
            CadCommandSession session = Turned();
            Run(session, "DIMLINEAR", "0,0", "1000,300", "-500,100");
            At(494.744, -339.699, Last(session).TextPosition);
            Words(Last(session), 250.0);

            Run(session, "DIMALIGNED", "2000,0", "3000,300", "2500,800");
            At(-2441.05, 11.6194, Last(session).TextPosition);
            Assert.Equal(Horizontal, Last(session).HorizontalRotation, 5);
        }

        [Fact]
        public void TheTurnOfTheWordsIsGivenInTheUcs()
        {
            CadCommandSession session = Turned();
            Run(session, "DIMLINEAR", "23000,0", "24000,300", "A", "15", "23500,900");

            DxfDimension dimension = Last(session);
            Assert.Equal(15.0 * Math.PI / 180.0, dimension.TextRotation, 5);
            Assert.Equal(Horizontal, dimension.HorizontalRotation, 5);
            At(-22390.6, 7191.75, dimension.TextPosition);
            Words(dimension, 175.0);
        }

        [Fact]
        public void AnAngleAndAContinuedDimensionAreOfTheUcsToo()
        {
            CadCommandSession session = Turned();
            Run(session, "DIMANGULAR", Enter, "7000,0", "8000,0", "7600,800", "7500,200");
            Assert.Equal(Horizontal, Last(session).HorizontalRotation, 5);
            At(-7193.39, 2323.3, Last(session).TextPosition);

            Run(session, "DIMLINEAR", "12000,0", "13000,0", "12500,600");
            Run(session, "DIMCONTINUE", "14000,200", Enter, Enter);
            At(-12918.8, 3977.29, Last(session).TextPosition);
            Assert.Equal(Horizontal, Last(session).HorizontalRotation, 5);
        }

        [Fact]
        public void UndoTakesTheDimensionAway()
        {
            CadCommandSession session = Turned();
            Run(session, "DIMLINEAR", "0,0", "1000,300", "500,800");
            Run(session, "U");
            Assert.DoesNotContain(session.Document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);
            Run(session, "REDO");
            Assert.Equal(Horizontal, Last(session).HorizontalRotation, 5);
        }
    }
}
