using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An object given to FILLET, CHAMFER or BREAK by its name alone, with no point it was picked at, as AutoCAD 2021's
    /// accoreconsole answered (C64).
    /// </summary>
    public sealed class EntityNamePickC64Tests
    {
        private static DxfLine Line(CadDocument document, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        private static string Name(DxfEntity entity) => "(handent \"" + entity.Handle + "\")";

        private static void Ends(DxfLine line, double x1, double y1, double x2, double y2)
        {
            Near(new GeoPoint3(x1, y1, 0), line.StartPoint, 1E-6);
            Near(new GeoPoint3(x2, y2, 0), line.EndPoint, 1E-6);
        }

        [Fact]
        public void FilletOfTwoCrossingLinesByTheirNamesKeepsTheLongerParts()
        {
            CadDocument document = Blank();
            DxfLine a = Line(document, 95, 100, 120, 100);
            DxfLine b = Line(document, 100, 95, 100, 120);
            document.Database.Filletrad = 2.0;

            Run(Session(document), "(command \"FILLET\" " + Name(a) + " " + Name(b) + ")");

            Ends(a, 102, 100, 120, 100);
            Ends(b, 100, 102, 100, 120);
            Assert.Single(All<DxfArc>(document.ModelSpace));
        }

        [Fact]
        public void FilletOfLinesCrossingAtTheirMiddlesKeepsTheirEnds()
        {
            CadDocument document = Blank();
            DxfLine a = Line(document, 10, 0, -10, 0);
            DxfLine b = Line(document, 0, 10, 0, -10);
            document.Database.Filletrad = 2.0;

            Run(Session(document), "(command \"FILLET\" " + Name(a) + " " + Name(b) + ")");

            Ends(a, -2, 0, -10, 0);
            Ends(b, 0, -2, 0, -10);
        }

        [Fact]
        public void ChamferOfTwoCrossingLinesByTheirNamesKeepsTheLongerParts()
        {
            CadDocument document = Blank();
            DxfLine a = Line(document, 95, 100, 120, 100);
            DxfLine b = Line(document, 100, 95, 100, 120);
            document.Database.Chamfera = 2.0;
            document.Database.Chamferb = 3.0;

            Run(Session(document), "(command \"CHAMFER\" " + Name(a) + " " + Name(b) + ")");

            Ends(a, 102, 100, 120, 100);
            Ends(b, 100, 103, 100, 120);
        }

        [Fact]
        public void FilletOfObjectsGivenAsSelectionsWithNoPointKeepsTheLongerParts()
        {
            CadDocument document = Blank();
            DxfLine a = Line(document, 95, 100, 120, 100);
            DxfLine b = Line(document, 100, 95, 100, 120);
            document.Database.Filletrad = 2.0;

            Run(Session(document), "FILLET", new[] { a.Handle }, new[] { b.Handle });

            Ends(a, 102, 100, 120, 100);
            Ends(b, 100, 102, 100, 120);
        }

        [Fact]
        public void FilletOfALineAndACircleByTheirNamesIsNotRefused()
        {
            CadDocument document = Blank();
            DxfLine line = Line(document, 90, 105, 130, 105);
            var circle = new DxfCircle(new GeoPoint3(100, 100, 0), GeoVector3.ZAxis, 10);
            document.Database.ModelSpace.AppendEntity(circle);
            document.Database.Filletrad = 1.0;

            Run(Session(document), "(command \"FILLET\" " + Name(line) + " " + Name(circle) + ")");

            Assert.Single(All<DxfArc>(document.ModelSpace));
        }

        [Fact]
        public void BreakOfAnObjectByItsNameAsksItsFirstPoint()
        {
            CadDocument document = Blank();
            DxfLine line = Line(document, 100, 100, 110, 100);

            Run(Session(document), "(command \"BREAK\" " + Name(line) + " '(103 100) '(106 100))");

            double[] ends = All<DxfLine>(document.ModelSpace)
                .SelectMany(l => new[] { l.StartPoint.X, l.EndPoint.X })
                .OrderBy(x => x)
                .ToArray();
            Assert.Equal(new[] { 100.0, 103.0, 106.0, 110.0 }, ends);
        }

        [Fact]
        public void BreakOfALinePickedAtAPointTakesItAsTheFirstPoint()
        {
            CadDocument document = Blank();
            DxfLine line = Line(document, 100, 100, 110, 100);

            Run(Session(document), "(command \"BREAK\" (list " + Name(line) + " '(103 100)) '(106 100))");

            double[] ends = All<DxfLine>(document.ModelSpace)
                .SelectMany(l => new[] { l.StartPoint.X, l.EndPoint.X })
                .OrderBy(x => x)
                .ToArray();
            Assert.Equal(new[] { 100.0, 103.0, 106.0, 110.0 }, ends);
        }
    }
}
