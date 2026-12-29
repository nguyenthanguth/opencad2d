using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// GCCOINCIDENT of a free object's point, picked first, and a point GCFIX holds: AutoCAD 2021 moves the free line or arc
    /// whole (C64).
    /// </summary>
    public sealed class CoincidentFixedC64Tests
    {
        [Theory]
        [InlineData("56,51")]
        [InlineData("_O")]
        public void AFreeLineGoesWholeToAFixedPoint(string fix)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "(command \"_.LINE\" '(20 60) '(60 50) \"\")", "(command \"_.LINE\" '(0 0) '(45 -5) \"\")");
            Run(
                session,
                fix == "_O" ? "(command \"_.GCFIX\" \"_O\" \"56,51\")" : "(command \"_.GCFIX\" \"" + fix + "\")"
            );

            Run(session, "(command \"_.GCCOINCIDENT\" \"41,-4.6\" \"56,51\")");

            DxfLine moved = All<DxfLine>(document.ModelSpace)[1];
            Near(new GeoPoint3(15, 55, 0), moved.StartPoint, 1E-6);
            Near(new GeoPoint3(60, 50, 0), moved.EndPoint, 1E-6);
        }

        [Fact]
        public void AFreeArcGoesWholeToAFixedPoint()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 30, 0.0, 1.5);
            document.Database.ModelSpace.AppendEntity(arc);
            Run(session, "(command \"_.LINE\" '(20 60) '(60 50) \"\")", "(command \"_.GCFIX\" \"56,51\")");

            Run(session, "(command \"_.GCCOINCIDENT\" \"29.9,1.5\" \"56,51\")");

            Near(new GeoPoint3(30, 50, 0), arc.Center, 1E-6);
            Assert.Equal(30.0, arc.Radius, 6);
            Assert.Equal(1.5, arc.EndAngle, 6);
        }
    }
}
