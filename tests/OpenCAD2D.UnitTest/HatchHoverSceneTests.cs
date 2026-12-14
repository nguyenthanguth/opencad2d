using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The hatch preview keeps the graph of the drawing between the moves of the cursor, and builds it anew when the drawing,
    /// the view or HPGAPTOL is not as it was.
    /// </summary>
    public class HatchHoverSceneTests
    {
        private static DxfLine Wall(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static CadPreview Hatching(CadDocument document, out CadCommandSession session)
        {
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "HATCH");
            return session.Prompt.Preview;
        }

        [Fact]
        public void ARoomDrawnWhileTheCursorWaits_IsFoundAtTheNextMove()
        {
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(Wall(0, 0, 100, 0));
            document.Database.ModelSpace.AppendEntity(Wall(100, 0, 100, 100));
            document.Database.ModelSpace.AppendEntity(Wall(100, 100, 0, 100));
            document.Database.ModelSpace.AppendEntity(Wall(0, 100, 0, 0));
            document.Regen();
            CadPreview preview = Hatching(document, out _);

            Assert.NotEmpty(preview.Items(P(50, 50)));
            Assert.Empty(preview.Items(P(250, 50)));

            document.ApplyEdit("room", null, s =>
            {
                s.Append(document.ModelSpace, Wall(200, 0, 300, 0));
                s.Append(document.ModelSpace, Wall(300, 0, 300, 100));
                s.Append(document.ModelSpace, Wall(300, 100, 200, 100));
                s.Append(document.ModelSpace, Wall(200, 100, 200, 0));
            });

            Assert.NotEmpty(preview.Items(P(250, 50)));
            Assert.NotEmpty(preview.Items(P(50, 50)));
        }

        [Fact]
        public void ARoomOpenByAGap_IsFoundOnceHpgaptolReachesIt()
        {
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(Wall(0, 0, 100, 0));
            document.Database.ModelSpace.AppendEntity(Wall(100, 0, 100, 100));
            document.Database.ModelSpace.AppendEntity(Wall(100, 100, 0, 100));
            document.Database.ModelSpace.AppendEntity(Wall(0, 99, 0, 0));
            document.Regen();
            CadPreview preview = Hatching(document, out _);

            Assert.Empty(preview.Items(P(50, 50)));
            document.HatchSettings.GapTolerance = 2.0;

            Assert.NotEmpty(preview.Items(P(50, 50)));
        }
    }
}
