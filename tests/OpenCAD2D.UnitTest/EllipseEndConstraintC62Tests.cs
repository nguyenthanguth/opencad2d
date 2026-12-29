using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Constraints at the two ends of an elliptical arc, as AutoCAD 2021's console solved them: the arc of centre (30, 40),
    /// major axis 25 and ratio 0.5 runs from (5, 40) down to (55, 40), beside a line from (0, 0) to (60, 20).
    /// </summary>
    public sealed class EllipseEndConstraintC62Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static readonly GeoPoint2 ArcEnd = P(54.7, 38.13);
        private static readonly GeoPoint2 ArcStart = P(5.3, 38.13);
        private static readonly GeoPoint2 LineEnd = P(54, 18);

        private static (CadCommandSession, DxfEllipse, DxfLine) Start()
        {
            CadDocument document = Blank();
            var arc = new DxfEllipse(
                new GeoPoint3(30, 40, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(25, 0, 0),
                0.5,
                Math.PI,
                2 * Math.PI
            );
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(60, 20, 0));
            document.Database.ModelSpace.AppendEntity(arc);
            document.Database.ModelSpace.AppendEntity(line);
            return (Session(document), arc, line);
        }

        private static void Arc(DxfEllipse arc, double x, double y)
        {
            Near(new GeoPoint3(x, y, 0), arc.Center, 1E-6);
            Near(new GeoPoint3(x - 25, y, 0), arc.StartPoint, 1E-6);
            Near(new GeoPoint3(x + 25, y, 0), arc.EndPoint, 1E-6);
        }

        [Fact]
        public void CoincidentAtTheLineFirst_MovesTheArcWholeToTheLinesEnd()
        {
            (CadCommandSession session, DxfEllipse arc, DxfLine line) = Start();

            Run(session, "GCCOINCIDENT", LineEnd, ArcEnd);

            Arc(arc, 35, 20);
            Near(new GeoPoint3(60, 20, 0), line.EndPoint, 1E-6);
            AssertReopens(session.Document);

            Run(session, "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(5, 7));
            Near(new GeoPoint3(65, 27, 0), arc.EndPoint, 1E-6);
            Run(session, "U");
            Run(session, "U");
            Arc(Entity<DxfEllipse>(session.Document, arc.Handle), 30, 40);
            Run(session, "REDO");
            Arc(Entity<DxfEllipse>(session.Document, arc.Handle), 35, 20);
        }

        [Fact]
        public void CoincidentAtTheArcsStartFirst_MovesTheLineToIt()
        {
            (CadCommandSession session, DxfEllipse arc, DxfLine line) = Start();

            Run(session, "GCCOINCIDENT", ArcEnd, LineEnd);

            Arc(arc, 30, 40);
            Near(new GeoPoint3(-5, 20, 0), line.StartPoint, 1E-6);
            Near(new GeoPoint3(55, 40, 0), line.EndPoint, 1E-6);
        }

        [Fact]
        public void CoincidentAtTheArcsStart_MovesTheArcsStartThere()
        {
            (CadCommandSession session, DxfEllipse arc, _) = Start();

            Run(session, "GCCOINCIDENT", LineEnd, ArcStart);

            Arc(arc, 85, 20);
        }

        [Fact]
        public void FixAtTheArcsEnd_HoldsIt_AndALineComesToIt()
        {
            (CadCommandSession session, DxfEllipse arc, DxfLine line) = Start();

            Run(session, "GCFIX", ArcEnd);
            Run(session, "GCCOINCIDENT", ArcEnd, LineEnd);

            Arc(arc, 30, 40);
            Near(new GeoPoint3(55, 40, 0), line.EndPoint, 1E-6);
            AssertReopens(session.Document);

            Run(session, "MOVE", new[] { arc.Handle }, Enter, P(0, 0), P(20, 30));
            Near(new GeoPoint3(55, 40, 0), arc.EndPoint, 1E-6);
        }

        [Fact]
        public void HorizontalOfTheLinesEndAndTheArcsEnd_MovesTheArcLevelWithIt()
        {
            (CadCommandSession session, DxfEllipse arc, _) = Start();

            Run(session, "GCHORIZONTAL", "2P", LineEnd, ArcEnd);

            Arc(arc, 30, 20);
        }
    }
}
