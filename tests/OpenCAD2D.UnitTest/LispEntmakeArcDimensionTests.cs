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
            kind == "DIMENSION" ? new DxfRotatedDimension(0.0, P(0, 200), P(100, 230), P(100, 260), "", style)
            : kind == "ORDINATE" ? new DxfOrdinateDimension(true, P(500, 200), P(500, 250), "", style)
            : kind == "ARC_DIMENSION"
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

        // AutoCAD 2021 keeps of the 70 entmod is given the 128 of words put by hand and the 64 of an ordinate's axis alone. The
        // 32 taken away, MOVE left the picture behind.
        [Theory]
        [InlineData("LARGE_RADIAL_DIMENSION", 1, 41)]
        [InlineData("LARGE_RADIAL_DIMENSION", 128, 169)]
        [InlineData("ARC_DIMENSION", 0, 37)]
        [InlineData("DIMENSION", 1, 32)]
        [InlineData("DIMENSION", 128, 160)]
        [InlineData("DIMENSION", 64, 32)]
        [InlineData("ORDINATE", 70, 102)]
        [InlineData("ORDINATE", 6, 38)]
        public void Entmod_KeepsTheTypeOfADimensionAndItsPictureItsOwn(string kind, int given, int listed)
        {
            CadCommandSession session = NewSession(kind);

            session.Feed("(entmod (subst '(70 . " + given + ") (assoc 70 l) l))");

            Assert.Equal("(70 . " + listed + ")", Ask(session, "(assoc 70 (entget (entlast)))"));
            double Words() =>
                Assert
                    .Single(session.Document.Database.ModelSpace.OfType<DxfDimension>())
                    .DimBlock.OfType<DxfMText>()
                    .Single(w => !w.IsErased)
                    .Location.Y;
            double before = Words();
            session.Feed("(command \"_.MOVE\" \"_ALL\" \"\" \"0,0\" \"0,500\")");
            Assert.Equal(before + 500.0, Words(), 3);
        }

        // AutoCAD 2021 keeps of the group 70 given only the bit of words put by hand (128): type 9 and its own block (32).
        [Theory]
        [InlineData(0, 41)]
        [InlineData(1, 41)]
        [InlineData(32, 41)]
        [InlineData(129, 169)]
        public void EntmakeOfAJoggedDimension_WritesItsOwnType(int given, int listed)
        {
            CadCommandSession session = NewSession("LARGE_RADIAL_DIMENSION");

            session.Feed("(entmake (subst '(70 . " + given + ") (assoc 70 l) (bare l)))");

            Assert.Equal("(70 . " + listed + ")", Ask(session, "(assoc 70 (entget (entlast)))"));
        }

        // AutoCAD 2021 makes the dimension too, and refused the DXF saved of ours ("Unexpected DXF group code: 17").
        [Fact]
        public void EntmakeOfAnArcDimensionWithoutItsFirstPoint_KeepsTheOthersOfItsClass()
        {
            CadCommandSession session = NewSession("ARC_DIMENSION");

            Assert.Equal("T", Ask(session, "(and (entmake (vl-remove-if '(lambda (p) (= (car p) 13)) (bare l))) t)"));

            string[] lines = session.Document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            string[] record = lines
                .Skip(Array.LastIndexOf(lines, "ARC_DIMENSION"))
                .TakeWhile((line, i) => i % 2 == 0 || line.Trim() != "0")
                .ToArray();
            int marker = Array.IndexOf(record, "AcDbArcDimension");
            string[] codes = record.Where((line, i) => i % 2 == 1 && i > marker).Select(code => code.Trim()).ToArray();
            Assert.Contains("14", codes);
            Assert.Contains("15", codes);
        }
    }
}
