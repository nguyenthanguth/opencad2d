using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Constraints on the straight segments of a polyline with arcs, as AutoCAD 2021 keeps them (accoreconsole, 2026-12-27): a
    /// polyline (0, 0), (100, 0), arc to (100, 60), (40, 60) with its first side horizontal, its (100, 60) on the end of a line
    /// and a line parallel to the first side.
    /// </summary>
    public sealed class ConstraintArcPolylineAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession, DxfPolyline, DxfLine) Start()
        {
            CadDocument document = Blank();
            var polyline = new DxfPolyline(4);

            foreach (GeoPoint2 p in new[] { P(0, 0), P(100, 0), P(100, 60), P(40, 60) })
            {
                polyline.AddVertexAt(polyline.NumberOfVertices, p, polyline.NumberOfVertices == 1 ? 0.5 : 0.0, 0, 0);
            }

            var line = new DxfLine(new GeoPoint3(140, 30, 0), new GeoPoint3(180, 40, 0));
            var level = new DxfLine(new GeoPoint3(0, 120, 0), new GeoPoint3(80, 125, 0));
            document.Database.ModelSpace.AppendEntity(polyline);
            document.Database.ModelSpace.AppendEntity(line);
            document.Database.ModelSpace.AppendEntity(level);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "GCHORIZONTAL", P(50, 0));
            Run(session, "GCCOINCIDENT", P(100, 59), P(140, 30));
            Run(session, "GCPARALLEL", P(50, 0), P(40, 122.5));
            return (document, session, polyline, line);
        }

        private static CadConstraintSet SetOf(CadDocument document) =>
            CadConstraints.Open(document, document.ModelSpace).Set;

        [Fact]
        public void ItsStraightSidesAreConstrained_AndItsArcIsNot()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline _, DxfLine line) = Start();
            Assert.Equal(3, SetOf(document).Geometric.Count);
            Assert.InRange(line.StartPoint.X, 99.999, 100.001);
            Assert.InRange(line.StartPoint.Y, 59.999, 60.001);

            // AutoCAD 2021 fixes the arc segment.
            Run(session, "GCFIX", "O", P(114, 30), Esc);
            Assert.Equal(4, SetOf(document).Geometric.Count);
        }

        [Fact]
        public void ALineErased_LeavesTheOtherConstraints()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline _, DxfLine line) = Start();
            Assert.Equal(3, SetOf(document).Geometric.Count);
            Run(session, "ERASE", new[] { line.Handle }, Enter);

            Assert.Equal(2, SetOf(document).Geometric.Count);
        }

        [Fact]
        public void AStretchedCorner_KeepsThem_AndTheLineFollows()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline, DxfLine line) = Start();
            Run(session, "STRETCH", "C", P(110, 50), P(90, 70), Enter, P(0, 0), P(10, 5));

            Assert.Equal(3, SetOf(document).Geometric.Count);
            Assert.InRange(line.StartPoint.X, 109.999, 110.001);
            Assert.InRange(line.StartPoint.Y, 64.999, 65.001);
            Assert.InRange(polyline.GetPoint2dAt(1).Y, -0.001, 0.001);
        }

        [Fact]
        public void AGripOfAVertex_KeepsThem_AndTheFirstSideStaysLevel()
        {
            (CadDocument document, CadCommandSession _, DxfPolyline polyline, DxfLine _) = Start();
            Assert.True(CadGrips.Drag(document, polyline.Handle, 1, P(100, 15)).Succeeded);

            Assert.Equal(3, SetOf(document).Geometric.Count);
            Assert.InRange(polyline.GetPoint2dAt(0).Y, 14.999, 15.001);
            Assert.InRange(polyline.GetPoint2dAt(1).Y, 14.999, 15.001);
        }

        [Fact]
        public void AConstraintOnAnArc_AsAutoCadMakesThem_IsKeptAsItWasRead()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline, DxfLine _) = Start();
            int Tied() =>
                document
                    .Database.ToText()
                    .Split('\n')
                    .Count(l => l.TrimEnd().EndsWith("Constraint", StringComparison.Ordinal));
            int tied = Tied();

            // As the drawing would be read from AutoCAD: a constrained side is an arc.
            polyline.SetBulgeAt(0, 0.5);
            Run(session, "STRETCH", "C", P(110, 50), P(90, 70), Enter, P(0, 0), P(10, 5));

            Assert.Equal(tied, Tied());

            // AutoCAD 2021 solves them; what is not worked out here is said, not left unmet in silence.
            Assert.Contains(session.History, said => said.Contains("arc segment of a polyline"));
        }
    }
}
