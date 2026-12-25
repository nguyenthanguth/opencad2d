using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TAN and PER deferred on objects of model space seen through a viewport of a layout, solved on the sheet as those of
    /// the sheet are, as AutoCAD 2021 does: a viewport 200 by 200 about (100, 100) at 1:1 looking at (30, 0) shows the model
    /// circle of 10 about (0, 0) about (70, 100), that of 20 about (60, 0) about (130, 100), and the line along y = -40 at
    /// y = 60. The numbers are AutoCAD 2021's, by accoreconsole.
    /// </summary>
    public class DeferredViewportSnapTests
    {
        private static CadCommandSession Sheet()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 10));
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(60, 0, 0), new GeoVector3(0, 0, 1), 20));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-30, -40, 0), new GeoPoint3(100, -40, 0)));
            var sheet = new DxfLayout { LayoutName = "L" };
            sheet.AddToLayoutDictionary(database, null);
            sheet.Initialize();
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 200,
                Height = 200,
            };
            sheet.BlockTableRecord.AppendEntity(viewport);
            viewport.ViewCenter = new GeoPoint2(30, 0);
            viewport.ViewHeight = 200;
            viewport.On = true;
            CadDocument document = CadDocument.From(database, "sheet.dxf");
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "L");
            CadCommandSession session = Session(document);
            session.SnapAperture = 1.0;
            return session;
        }

        private static void Point(CadCommandSession session, string point)
        {
            if (point.StartsWith("tan ") || point.StartsWith("per "))
            {
                session.SnapOverride = point.StartsWith("tan") ? CadSnapModes.Tangent : CadSnapModes.Perpendicular;
                point = point.Substring(4);
            }

            Run(session, point);
        }

        [Theory]
        [InlineData("tan 70,110", "90,140", 62.282202113, 106.358898944, 90, 140)]
        [InlineData("per 70,110", "90,140", 74.472135955, 108.944271910, 90, 140)]
        [InlineData("per 90,60", "90,140", 90, 60, 90, 140)]
        [InlineData("tan 70,110", "tan 130,120", 68.333333333, 109.860132972, 126.666666667, 119.720265944)]
        [InlineData("tan 70,110", "tan 130,80", 75, 108.660254038, 120, 82.679491924)]
        [InlineData("per 70,110", "per 125,119.36492", 80, 100, 110, 100)]
        [InlineData("tan 70,110", "per 90,60", 80, 100, 80, 60)]
        [InlineData("per 90,60", "tan 135,119.36492", 150, 60, 150, 100)]
        [InlineData("per 90,60", "tan 125,119.36492", 110, 60, 110, 100)]
        [InlineData("tan 62,94", "per 160,60", 60, 100, 60, 60)]
        [InlineData("tan 78,94", "per 50,60", 80, 100, 80, 60)]
        public void Line_ThroughAViewport_IsAutoCads(
            string first,
            string second,
            double x0,
            double y0,
            double x1,
            double y1
        )
        {
            CadCommandSession session = Sheet();
            Run(session, "LINE");
            Point(session, first);
            Point(session, second);
            Run(session, Enter);

            DxfLine line = All<DxfLine>(session.Document.WorkingSpace).Last();
            Assert.Equal(x0, line.StartPoint.X, 6);
            Assert.Equal(y0, line.StartPoint.Y, 6);
            Assert.Equal(x1, line.EndPoint.X, 6);
            Assert.Equal(y1, line.EndPoint.Y, 6);
        }

        [Theory]
        [InlineData("tan 70,110", "tan 130,120", 115, 100, 35)]
        [InlineData("tan 70,110", "90,140", 82.236067977, 124.472135955, 17.360679775)]
        [InlineData("90,140", "tan 70,110", 82.236067977, 124.472135955, 17.360679775)]
        [InlineData("per 90,60", "90,140", 90, 100, 40)]
        public void CircleTwoPoints_ThroughAViewport_IsAutoCads(
            string first,
            string second,
            double x,
            double y,
            double radius
        )
        {
            CadCommandSession session = Sheet();
            Run(session, "CIRCLE", "2P");
            Point(session, first);
            Point(session, second);

            DxfCircle circle = All<DxfCircle>(session.Document.WorkingSpace).Last();
            Assert.Equal(x, circle.Center.X, 6);
            Assert.Equal(y, circle.Center.Y, 6);
            Assert.Equal(radius, circle.Radius, 6);
        }

        [Theory]
        [InlineData("tan 70,110", "tan 130,120", "tan 90,60", 83.484692283, 88.030615433, 28.030615433)]
        [InlineData("tan 70,110", "90,140", "120,140", 105, 115.856032501, 28.424130006)]
        public void CircleThreePoints_ThroughAViewport_IsAutoCads(
            string first,
            string second,
            string third,
            double x,
            double y,
            double radius
        )
        {
            CadCommandSession session = Sheet();
            Run(session, "CIRCLE", "3P");
            Point(session, first);
            Point(session, second);
            Point(session, third);

            DxfCircle circle = All<DxfCircle>(session.Document.WorkingSpace).Last();
            Assert.Equal(x, circle.Center.X, 6);
            Assert.Equal(y, circle.Center.Y, 6);
            Assert.Equal(radius, circle.Radius, 6);
        }

        [Theory]
        [InlineData("70,110", "130,120", 89.166666667, 156.856300345)]
        [InlineData("70,110", "90,60", 108.729833462, 110)]
        public void CircleTtr_ThroughAViewport_IsAutoCads(string first, string second, double x, double y)
        {
            CadCommandSession session = Sheet();
            Run(session, "CIRCLE", "T", first, second, "50");

            DxfCircle circle = All<DxfCircle>(session.Document.WorkingSpace).Last();
            Assert.Equal(x, circle.Center.X, 6);
            Assert.Equal(y, circle.Center.Y, 6);
            Assert.Equal(50, circle.Radius, 6);
        }
    }
}
