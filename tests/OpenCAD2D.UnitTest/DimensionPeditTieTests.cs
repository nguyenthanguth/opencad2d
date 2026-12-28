using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Dimensions tied to the vertices of a polyline through PEDIT Spline and Decurve, with the points AutoCAD 2021 gives
    /// them (accoreconsole): a polyline (0,0) (20,30) (50,10) (70,40) (90,0).
    /// </summary>
    public sealed class DimensionPeditTieTests : IDisposable
    {
        private static readonly (double X, double Y)[] Corners = { (0, 0), (20, 30), (50, 10), (70, 40), (90, 0) };

        public void Dispose() => WaitingRoutines.EndAll();

        private static GeoPoint2 Corner(int i) => P(Corners[i].X, Corners[i].Y);

        private static (CadCommandSession, string) Start(string command, bool closed)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            object[] inputs = new object[] { command }
                .Concat(Enumerable.Range(0, 5).Select(i => (object)Corner(i)))
                .Concat(new[] { closed ? "C" : Enter })
                .ToArray();
            Run(session, inputs);
            DxfEntity made = document.ModelSpace.Block.Last(e => !e.IsErased);
            return (session, made.Handle);
        }

        private static void Snap(CadCommandSession session, GeoPoint2 cursor)
        {
            var snaps = new ObjectSnap(Tight) { Modes = CadSnapModes.Endpoint };
            CadSnapResult result = snaps.Snap(
                session.Document.GetPickIndex(session.Document.ModelSpace),
                cursor,
                0.5,
                session.Prompt.BasePoint,
                session.Prompt.SnapFrom
            );
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        private static string Made(CadCommandSession session, int a, int b)
        {
            Run(session, "DIMALIGNED");
            Snap(session, Corner(a));
            Snap(session, Corner(b));
            Run(session, P(45, -20 - 8 * a));
            return session.Document.ModelSpace.Block.OfType<DxfAlignedDimension>().Last(d => !d.IsErased).Handle;
        }

        private static void Points(CadCommandSession session, string handle, double x1, double y1, double x2, double y2)
        {
            var dimension = Entity<DxfAlignedDimension>(session.Document, handle);
            Near(new GeoPoint3(x1, y1, 0), dimension.XLine1Point, 1E-3);
            Near(new GeoPoint3(x2, y2, 0), dimension.XLine2Point, 1E-3);
        }

        private static void Move(CadCommandSession session, string handle, double x, double y) =>
            Run(session, "MOVE", new[] { handle }, Enter, P(0, 0), P(x, y));

        [Theory]
        [InlineData("PLINE")]
        [InlineData("3DPOLY")]
        public void PeditDecurveAfterSpline_GivesTheTiedPointsBack(string command)
        {
            (CadCommandSession session, string polyline) = Start(command, false);
            string one = Made(session, 0, 4);
            string two = Made(session, 1, 2);

            Run(session, "PEDIT", new[] { polyline }, "S", Enter);
            Run(
                session,
                "PEDIT",
                new[]
                {
                    session
                        .Document.ModelSpace.Block.OfType<DxfCurve>()
                        .Last(e => !e.IsErased && !(e is DxfLine))
                        .Handle,
                },
                "D",
                Enter
            );

            if (command == "PLINE")
            {
                Points(session, one, 0, 0, 90, 0);
                Points(session, two, 20, 30, 50, 10);
            }
            else
            {
                // A 3D polyline's ties to the vertices past the second are gone once it was fitted.
                Points(session, one, 0, 0, 90, 0);
                Points(session, two, 20, 30, 50, 10);
                Assert.Single(Entity<DxfAlignedDimension>(session.Document, two).DimAssoc.PointReferences);
            }
        }

        [Fact]
        public void PeditSplineOfAPolyline_KeepsTheTiesByTheIndexOfTheVertex()
        {
            (CadCommandSession session, string polyline) = Start("PLINE", false);
            string one = Made(session, 0, 4);
            string two = Made(session, 1, 2);
            string three = Made(session, 3, 1);

            Run(session, "PEDIT", new[] { polyline }, "S", Enter);

            Points(session, one, 0, 0, 20.5225, 19.6436);
            Points(session, two, 0, 0, 7.2705, 9.4775);
            Points(session, three, 14.1016, 15.8203, 0, 0);
            AssertReopens(session.Document);
            Move(session, polyline, 5, 7);
            Points(session, two, 5, 7, 12.2705, 16.4775);
        }

        [Fact]
        public void PeditSplineOfA3dPolyline_KeepsTheTiesOfItsFirstVertexAndUntiesTheRest()
        {
            (CadCommandSession session, string polyline) = Start("3DPOLY", false);
            string one = Made(session, 0, 4);
            string two = Made(session, 1, 2);
            string three = Made(session, 3, 1);

            Run(session, "PEDIT", new[] { polyline }, "S", Enter);

            Points(session, one, 0, 0, 90, 0);
            Points(session, two, 0, 0, 50, 10);
            Points(session, three, 70, 40, 0, 0);
            AssertReopens(session.Document);
            Move(session, polyline, 5, 7);
            Points(session, two, 5, 7, 50, 10);
        }

        [Fact]
        public void PeditSplineOfAClosed3dPolyline_TakesEveryTiedVertexToTheStartOfTheCurve()
        {
            (CadCommandSession session, string polyline) = Start("3DPOLY", true);
            string one = Made(session, 0, 4);
            string two = Made(session, 0, 1);

            Run(session, "PEDIT", new[] { polyline }, "S", Enter);

            Points(session, one, 0, 0, 21.6667, 21.6667);
            Points(session, two, 0, 0, 21.6667, 21.6667);
            AssertReopens(session.Document);
        }
    }
}
