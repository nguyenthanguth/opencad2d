using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmake</c> makes an ARC_DIMENSION and a LARGE_RADIAL_DIMENSION, from the list <c>entget</c> gives or from the points
    /// alone, as AutoCAD 2021 does (console, 2026-12-24).
    /// </summary>
    public sealed class LispEntmakeArcDimensionTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History[session.History.Count - 1];
        }

        private static CadCommandSession NewSession(string kind)
        {
            var database = new DxfDatabase("AC1032") { Dimstyle = "Standard" };
            DxfDimension dimension = Make(kind, database.DimStyleTable["Standard"]);
            var picture = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(picture);
            dimension.DimBlock = picture;
            database.ModelSpace.AppendEntity(dimension);
            CadDimensionPicture.Redraw(dimension);
            var session = new CadCommandSession(CadDocument.From(database, "arc.dxf"));
            session.Feed("(setq l (entget (entlast)))");
            session.Feed(
                "(defun bare (l) (vl-remove-if '(lambda (p) (member (car p) '(-1 5 330 360 102 160 310))) l))"
            );
            return session;
        }

        private static DxfDimension Make(string kind, DxfDimStyleTableRecord style) =>
            kind == "ARC_DIMENSION"
                ? new DxfArcDimension(P(600, 0), P(650, 0), P(550, 0), P(645, 77.94228634059948), "", style)
                : (DxfDimension)
                    new DxfRadialDimensionLarge(
                        P(600, 0),
                        P(550.0431966814719, -2.077932191843597),
                        P(600, -150),
                        P(599.0638480854395, -75.03893884457169),
                        Math.PI / 4.0,
                        "",
                        style
                    );

        private static GeometryHelper.Geometry.GeoPoint3 P(double x, double y) =>
            new GeometryHelper.Geometry.GeoPoint3(x, y, 0.0);

        // The pictures of an entity that AutoCAD 2021 keeps for programs without its class (92 or 160, 310) are not listed.
        [Fact]
        public void Entget_ListsNoProxyGraphics()
        {
            var database = new DxfDatabase("AC1032");
            string text = database
                .ToText()
                .Replace("\r", string.Empty)
                .Replace(
                    "2\nENTITIES\n",
                    "2\nENTITIES\n0\nLINE\n5\nF1\n100\nAcDbEntity\n8\n0\n160\n4\n310\n01020304\n100\nAcDbLine\n10\n0.0\n20\n0.0\n30\n0.0\n11\n1.0\n21\n1.0\n31\n0.0\n"
                );
            var session = new CadCommandSession(CadDocument.From(DxfDatabase.Parse(text), "proxy.dxf"));

            Assert.Equal(
                "nil",
                Ask(session, "(vl-remove-if-not '(lambda (p) (member (car p) '(92 160 310))) (entget (entlast)))")
            );
            Assert.Equal("(8 . \"0\")", Ask(session, "(assoc 8 (entget (entlast)))"));
        }

        [Theory]
        [InlineData("ARC_DIMENSION", "(bare l)")]
        [InlineData("LARGE_RADIAL_DIMENSION", "(bare l)")]
        [InlineData(
            "ARC_DIMENSION",
            "(list '(0 . \"ARC_DIMENSION\") '(100 . \"AcDbEntity\") '(100 . \"AcDbDimension\") (assoc 10 l) (assoc 70 l) '(100 . \"AcDbArcDimension\") (assoc 13 l) (assoc 14 l) (assoc 15 l))"
        )]
        [InlineData(
            "LARGE_RADIAL_DIMENSION",
            "(list '(0 . \"LARGE_RADIAL_DIMENSION\") '(100 . \"AcDbEntity\") '(100 . \"AcDbDimension\") (assoc 10 l) (assoc 70 l) '(100 . \"AcDbRadialDimensionLarge\") (assoc 13 l) (assoc 14 l) (assoc 15 l))"
        )]
        public void EntmakeOfAnArcOrJoggedDimension_MakesAnotherWithItsPicture(string kind, string list)
        {
            CadCommandSession session = NewSession(kind);

            Assert.Equal("T", Ask(session, "(and (entmake " + list + ") t)"));

            var dimensions = session.Document.Database.ModelSpace.OfType<DxfDimension>().ToList();
            Assert.Equal(2, dimensions.Count);
            Assert.IsType(dimensions[0].GetType(), dimensions[1]);
            Assert.NotEqual(dimensions[0].DimBlock.Name, dimensions[1].DimBlock.Name);
            Assert.Equal(
                dimensions[0].DimBlock.Count(e => !e.IsErased),
                dimensions[1].DimBlock.Count(e => !e.IsErased)
            );

            using (var stream = new MemoryStream())
            {
                session.Document.Database.Save(stream);
                stream.Position = 0;
                Assert.Equal(2, CadDocument.Open(stream).Database.ModelSpace.OfType<DxfDimension>().Count());
            }
        }
    }
}
