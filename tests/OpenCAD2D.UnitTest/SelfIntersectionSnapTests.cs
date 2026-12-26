using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// INT and APP typed where a polyline crosses itself, as AutoCAD 2021 takes them by accoreconsole: the bowtie (0, 0),
    /// (10, 10), (10, 0), (0, 10) gives (5, 5) at once.
    /// </summary>
    public class SelfIntersectionSnapTests
    {
        [Theory]
        [InlineData(CadSnapModes.Intersection)]
        [InlineData(CadSnapModes.ApparentIntersection)]
        public void TypedAtTheCrossingOfOnePolyline_TakesIt(CadSnapModes mode)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", "0,0", "10,10", "10,0", "0,10", Enter);
            session.SnapAperture = 1.0;
            Run(session, "LINE");
            session.SnapOverride = mode;

            Run(session, "5.2,5.1", "20,20", Enter);

            DxfLine line = All<DxfLine>(session.Document.ModelSpace).Single();
            Assert.Equal(5, line.StartPoint.X, 9);
            Assert.Equal(5, line.StartPoint.Y, 9);
        }

        [Theory]
        // A vertex between two sides is an intersection of them, as AutoCAD 2021 takes it; an end and a point of one side are not.
        [InlineData("10,10", true)]
        [InlineData("0,0", false)]
        [InlineData("2.5,2.5", false)]
        public void TypedOnOnePolyline_TakesAVertexBetweenTwoSides_AndAsksForASecondObjectElsewhere(
            string at,
            bool taken
        )
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", "0,0", "10,10", "10,0", "0,10", Enter);
            session.SnapAperture = 1.0;
            Run(session, "LINE");
            session.SnapOverride = CadSnapModes.Intersection;

            Run(session, at);

            Assert.Equal(taken ? "Specify next point or [Undo]:" : " and", session.PromptText);
        }

        public static TheoryData<string, DxfEntity, string> Uncrossed()
        {
            var arcs = new DxfPolyline();
            arcs.AddVertexAt(0, new GeoPoint2(0, 0), 1, 0, 0);
            arcs.AddVertexAt(1, new GeoPoint2(20, 0), 0, 0, 0);
            var wide = new DxfPolyline();
            wide.AddVertexAt(0, new GeoPoint2(0, 0), 0, 2, 2);
            wide.AddVertexAt(1, new GeoPoint2(20, 0), 0, 2, 2);
            return new TheoryData<string, DxfEntity, string>
            {
                {
                    "ellipse",
                    new DxfEllipse(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, new GeoVector3(20, 0, 0), 0.5, 0, 0),
                    "20,0.05"
                },
                {
                    "ellipse inside",
                    new DxfEllipse(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, new GeoVector3(20, 0, 0), 0.5, 0, 0),
                    "0,10"
                },
                { "circle", new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10), "10,0" },
                { "arc side", arcs, "10,-10" },
                { "wide side", wide, "10,0.5" },
                { "line", new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)), "10,0" },
            };
        }

        [Theory]
        [MemberData(nameof(Uncrossed))]
        public void TypedOnOneObjectThatNeverMeetsItself_AsksForASecondObject(string name, DxfEntity entity, string at)
        {
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(entity);
            CadCommandSession session = Session(CadDocument.From(document.Database, name + ".dxf"));
            session.SnapAperture = 1.0;
            Run(session, "LINE");
            session.SnapOverride = CadSnapModes.Intersection;

            Run(session, at);

            Assert.Equal(" and", session.PromptText);
        }

        [Fact]
        public void TypedAtACrossingInsideAMirroredBlock_TakesIt()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "X" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(0, 10, 0)));
            document.Database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { ScaleFactors = new GeoVector3(-1, 1, 1) }
            );
            CadCommandSession session = Session(CadDocument.From(document.Database, "block.dxf"));
            session.SnapAperture = 1.0;
            Run(session, "LINE");
            session.SnapOverride = CadSnapModes.Intersection;

            Run(session, "-5.2,5.1", "20,20", Enter);

            DxfLine line = All<DxfLine>(session.Document.ModelSpace).Single();
            Assert.Equal(-5, line.StartPoint.X, 9);
            Assert.Equal(5, line.StartPoint.Y, 9);
        }
    }
}
