using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A typed INT answered by one object, then another after " and", takes their crossing run on, as AutoCAD 2021 does:
    /// the line (0, 0) to (10, 0) and the line along x = 20 from y 5 to 15 give (20, 0), and of the two crossings of a line
    /// and a circle run on, the one nearest the second point.
    /// </summary>
    public class TypedSnapExtendedIntersectionTests
    {
        private static CadCommandSession Scene(params string[][] commands)
        {
            CadCommandSession session = Session(Blank());

            foreach (string[] command in commands)
            {
                Run(session, command.Cast<object>().ToArray());

                if (session.IsRunning)
                {
                    session.Enter();
                }
            }

            session.SnapAperture = 1.0;
            Run(session, "LINE");
            return session;
        }

        private static GeoPoint3 Taken(CadCommandSession session, string first, string second)
        {
            session.SnapOverride = CadSnapModes.Intersection;
            Run(session, first, second, "@0,100", Enter);
            return All<DxfLine>(session.Document.ModelSpace).Last().StartPoint;
        }

        [Theory]
        [InlineData("5,0", "20,10")]
        [InlineData("20,10", "5,0")]
        public void TwoLinesApart_MeetRunOn(string first, string second)
        {
            CadCommandSession session = Scene(new[] { "LINE", "0,0", "10,0" }, new[] { "LINE", "20,5", "20,15" });

            Near(new GeoPoint3(20, 0, 0), Taken(session, first, second), 1E-9);
        }

        [Theory]
        [InlineData("135,2", "90,0", 90.202)]
        [InlineData("90,0", "135,2", 109.798)]
        public void ALineAndACircle_GiveTheCrossingNearestTheSecondPoint(string first, string second, double x)
        {
            CadCommandSession session = Scene(new[] { "CIRCLE", "100,0", "10" }, new[] { "LINE", "105,2", "140,2" });

            Assert.Equal(x, Taken(session, first, second).X, 3);
        }

        [Fact]
        public void LinesAtTwoHeights_DoNotMeet()
        {
            CadCommandSession session = Scene(
                new[] { "LINE", "0,0,0", "10,0,0" },
                new[] { "LINE", "20,5,5", "20,15,5" }
            );
            session.SnapOverride = CadSnapModes.Intersection;

            Run(session, "5,0", "20,10");

            Assert.Contains("No Intersection found for specified point.", session.History);
        }
    }
}
