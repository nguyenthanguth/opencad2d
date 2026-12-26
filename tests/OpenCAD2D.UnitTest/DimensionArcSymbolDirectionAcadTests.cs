using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The arc symbol of DIMARC under DIMTXTDIRECTION, as AutoCAD 2021 drew it in accoreconsole: the words run right to left
    /// and the symbol is turned half round about their middle with them, to their other end (DIMARCSYM 0) or under them
    /// (DIMARCSYM 1).
    /// </summary>
    public class DimensionArcSymbolDirectionAcadTests
    {
        private static (DxfArc Symbol, GeoPoint3 Words) Drawn(int symbol, bool direction)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimarcsym = symbol;
            style.Dimtxtdirection = direction;
            StandardCurrent(document.Database);
            document.ModelSpace.Block.AppendEntity(
                new DxfArc(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 20.0, 0.0, Math.PI / 2.0)
            );
            CadCommandSession session = Session(document);
            Run(session, "DIMARC", "14.142136,14.142136", "20,20");
            DxfDimension made = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            DxfMText words = made.DimBlock.OfType<DxfMText>().Single();
            // The dimension's own arc is centred on the arc measured; the symbol is not.
            DxfArc mark = made.DimBlock.OfType<DxfArc>().Single(a => a.Center.DistanceTo(new GeoPoint3(0, 0, 0)) > 1.0);
            return (mark, words.Location);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void TheSymbolTurnsHalfRoundAboutTheWords(int symbol)
        {
            (DxfArc plain, GeoPoint3 words) = Drawn(symbol, false);
            (DxfArc turned, GeoPoint3 same) = Drawn(symbol, true);
            Assert.True(words.DistanceTo(same) < 1E-6);
            var half = new GeoPoint3(2 * words.X - plain.Center.X, 2 * words.Y - plain.Center.Y, 0);
            Assert.True(turned.Center.DistanceTo(half) < 1E-6, $"{turned.Center} against {half}");
            Assert.Equal(plain.Radius, turned.Radius, 9);
            Assert.True(turned.StartPoint.DistanceTo(Mirrored(plain.StartPoint, words)) < 1E-6);
            Assert.True(turned.EndPoint.DistanceTo(Mirrored(plain.EndPoint, words)) < 1E-6);
        }

        private static GeoPoint3 Mirrored(GeoPoint3 point, GeoPoint3 about) =>
            new GeoPoint3(2 * about.X - point.X, 2 * about.Y - point.Y, 0);
    }
}
