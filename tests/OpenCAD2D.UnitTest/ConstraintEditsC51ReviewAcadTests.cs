using System;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the review of C51 measured in AutoCAD 2021 (accoreconsole, 2026-12-28): an equal length stays through a cut that
    /// leaves the two lengths equal still, as a corner filleted or chamfered alike does, and goes where it does not.
    /// </summary>
    public sealed class ConstraintEditsC51ReviewAcadTests
    {
        private static (CadDocument, CadCommandSession) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return (document, session);
        }

        private static CadConstraintSet Constraints(CadDocument document) =>
            CadConstraints.Open(document, document.ModelSpace).Set;

        private static DxfLine Line(CadDocument document, double x0, double y0, double x1, double y1)
        {
            var line = new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y1, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        private static void Polyline(CadDocument document, bool closed, params double[] xy)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < xy.Length / 2; i++)
            {
                polyline.AddVertexAt(i, P(xy[2 * i], xy[2 * i + 1]), 0, 0, 0);
            }

            polyline.Closed = closed;
            document.Database.ModelSpace.AppendEntity(polyline);
        }

        [Theory]
        [InlineData("FILLET", "10", null, 1)]
        [InlineData("CHAMFER", "10", "10", 1)]
        [InlineData("CHAMFER", "10", "20", 2)]
        public void TwoEqualLinesCutAtTheirCorner_StayEqualWhereTheyStillAre(
            string command,
            string first,
            string second,
            int removed
        )
        {
            (CadDocument document, CadCommandSession session) = Start();
            Line(document, 0, 0, 100, 0);
            Line(document, 100, 0, 100, 100);
            Run(session, "GCEQUAL", P(50, 0), P(100, 30));
            Run(session, "GCCOINCIDENT", P(80, 0), P(100, 12));

            if (second == null)
            {
                Run(session, command, "Radius", first, P(50, 0), P(100, 30));
            }
            else
            {
                Run(session, command, "Distance", first, second, P(50, 0), P(100, 30));
            }

            Assert.Contains(removed + " constraint(s) removed", session.History);
            Assert.Equal(2 - removed, Constraints(document).Geometric.Count(g => g.Kind == CadGeoKind.EqualLength));

            Assert.True(document.Undo());
            Assert.Equal(2, Constraints(document).Geometric.Count);
            Assert.True(document.Redo());
            Assert.Equal(2 - removed, Constraints(document).Geometric.Count);
        }

        [Theory]
        [InlineData(false, "FILLET", "10", null, 1)]
        [InlineData(false, "CHAMFER", "10", "10", 1)]
        [InlineData(false, "CHAMFER", "10", "20", 0)]
        [InlineData(true, "FILLET", "10", null, 1)]
        public void TwoEqualSegmentsOfAPolylineCutAlike_StayEqual(
            bool whole,
            string command,
            string first,
            string second,
            int kept
        )
        {
            (CadDocument document, CadCommandSession session) = Start();

            if (whole)
            {
                Polyline(document, true, 0, 0, 100, 0, 100, 100, 0, 100);
                Run(session, "GCEQUAL", P(50, 0), P(50, 100));
                Run(session, command, "Radius", first, "Polyline", P(80, 0));
            }
            else
            {
                Polyline(document, false, 0, 0, 100, 0, 100, 100);
                Run(session, "GCEQUAL", P(50, 0), P(100, 30));

                if (second == null)
                {
                    Run(session, command, "Radius", first, P(80, 0), P(100, 20));
                }
                else
                {
                    Run(session, command, "Distance", first, second, P(80, 0), P(100, 20));
                }
            }

            CadConstraintSet set = Constraints(document);
            Assert.Null(set.Refusal);
            Assert.Equal(kept, set.Geometric.Count);

            if (kept == 1)
            {
                Assert.Equal(new[] { 0, whole ? 4 : 2 }, set.Geometric[0].Refs.Select(r => r.Segment).OrderBy(s => s));
            }
            else
            {
                Assert.Contains("1 constraint(s) removed", session.History);
            }
        }

        // A ray of an angle of three points that runs along no segment is drawn as a construction line from the vertex, and
        // counts against no segment in the sector written. With the other sector AutoCAD 2021's AUDIT found 1 error in the
        // DWG, and a value changed there threw the vertex to (274, 132).
        [Theory]
        [InlineData(false, 140, 60, 0, 0, 100, 0, 121, 43.5, "0")]
        [InlineData(true, 0, 0, 0, 80, 100, 0, 17.7, 17.7, "2")]
        public void AnAngleWithARayDrawnAsALine_IsWrittenWithTheSectorOfAutoCad(
            bool closed,
            double vx,
            double vy,
            double ax,
            double ay,
            double bx,
            double by,
            double atX,
            double atY,
            string sector
        )
        {
            (CadDocument document, CadCommandSession session) = Start();

            if (closed)
            {
                Polyline(document, true, 0, 0, 100, 0, 120, 80, 0, 80);
            }
            else
            {
                Polyline(document, false, 0, 0, 100, 0, 140, 60);
            }

            Run(session, "DCANGULAR", "3Point", P(vx, vy), P(ax, ay), P(bx, by), P(atX, atY), Enter);

            string text = document.Database.ToText().Replace("\r", string.Empty);
            string group = text.Substring(text.LastIndexOf("\nACDBASSOC2DCONSTRAINTGROUP\n", StringComparison.Ordinal));
            Match written = Regex.Match(group, "\n *340\n[0-9A-F]+\n *340\n[0-9A-F]+\n *280\n *([0-9])\n");
            Assert.True(written.Success);
            Assert.Equal(sector, written.Groups[1].Value);
        }

        // Two points picked on one segment name that segment, where a vertex is also the end of the one beside it.
        [Theory]
        [InlineData(130, 60, 100, 0, 1)]
        [InlineData(200, 60, 130, 60, 2)]
        [InlineData(100, 0, 130, 60, 1)]
        public void TwoPointsOfOneSegment_AreBothNamedOnIt(double ax, double ay, double bx, double by, int segment)
        {
            (CadDocument document, CadCommandSession session) = Start();
            Polyline(document, false, 0, 0, 100, 0, 130, 60, 200, 60);

            Run(session, "DCALIGNED", P(ax, ay), P(bx, by), P(150, 20), Enter);

            CadDimConstraint made = Assert.Single(Constraints(document).Dimensional);
            Assert.All(made.Refs, r => Assert.Equal(segment, r.Segment));
            Assert.NotEqual(made.Refs[0].Part, made.Refs[1].Part);
        }
    }
}
