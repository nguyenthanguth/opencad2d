using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The constraint group of a polyline whose later segment is written first (a dimension made on it first, one picked end
    /// to start, an angle of three points): each coincidence joins two points at one place, as AutoCAD 2021 writes them
    /// (accoreconsole, 2026-12-28); the wrong ends gave AUDIT 1 in a DWG.
    /// </summary>
    public sealed class ConstraintPolylineOrderC51AcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return (document, session);
        }

        private static void Polyline(CadDocument document, params (double X, double Y, double Bulge)[] vertices)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < vertices.Length; i++)
            {
                polyline.AddVertexAt(i, P(vertices[i].X, vertices[i].Y), vertices[i].Bulge, 0, 0);
            }

            document.Database.ModelSpace.AppendEntity(polyline);
        }

        // A node of the group: its class, the ids it is tied to and the groups of its own, in the order written.
        private sealed class Node
        {
            public string Class;
            public List<int> Tied;
            public List<(int Code, string Value)> Body;

            public (double X, double Y) Point(int code, int which)
            {
                List<int> at = Enumerable.Range(0, Body.Count).Where(i => Body[i].Code == code).ToList();
                double Number(int i) => double.Parse(Body[i].Value, CultureInfo.InvariantCulture);
                return (Number(at[which]), Number(at[which] + 1));
            }
        }

        // The nodes of the one constraint group of a drawing: their classes first, then what each holds, both by id from 1.
        private static List<Node> Nodes(CadDocument document)
        {
            string[] lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            int start = Array.LastIndexOf(lines, "ACDBASSOC2DCONSTRAINTGROUP");
            var groups = new List<(int Code, string Value)>();

            for (int i = start + 1; i + 1 < lines.Length && lines[i].Trim() != "0"; i += 2)
            {
                groups.Add((int.Parse(lines[i].Trim(), CultureInfo.InvariantCulture), lines[i + 1].Trim()));
            }

            var nodes = new List<Node>();
            int at = 0;

            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i].Code == 1 && groups[i].Value.StartsWith("Ac", StringComparison.Ordinal))
                {
                    nodes.Add(new Node { Class = groups[i].Value });
                    at = i + 2;
                }
            }

            for (int k = 0; k < nodes.Count; k++)
            {
                string id = (k + 1).ToString(CultureInfo.InvariantCulture);
                string next = (k + 2).ToString(CultureInfo.InvariantCulture);

                while (!(groups[at].Code == 90 && groups[at].Value == id))
                {
                    at++;
                }

                int count = int.Parse(groups[at + 1].Value, CultureInfo.InvariantCulture);
                nodes[k].Tied = Enumerable
                    .Range(0, count)
                    .Select(i => int.Parse(groups[at + 2 + i].Value, CultureInfo.InvariantCulture))
                    .ToList();
                at += 2 + count;
                int end = at;

                while (
                    end + 1 < groups.Count
                    && !(groups[end].Code == 90 && groups[end].Value == next && groups[end + 1].Code == 90)
                )
                {
                    end++;
                }

                nodes[k].Body = groups.GetRange(at, end - at);
            }

            return nodes;
        }

        // Where an implicit point stands: the start or the end of the line or arc it is of.
        private static (double X, double Y) Place(List<Node> nodes, int id)
        {
            Node point = nodes[id - 1];
            int type = int.Parse(point.Body.First(g => g.Code == 280).Value, CultureInfo.InvariantCulture);
            Node owner = nodes[int.Parse(point.Body.Last(g => g.Code == 90).Value, CultureInfo.InvariantCulture) - 1];
            return owner.Class == "AcConstrainedBoundedLine"
                ? type == 0
                    ? owner.Point(10, 2)
                    : owner.Point(11, 0)
                : type == 0
                    ? owner.Point(10, 3)
                    : owner.Point(11, 0);
        }

        private static void JoinsAtOnePlace(List<Node> nodes)
        {
            List<Node> joins = nodes.Where(n => n.Class == "AcPointCoincidenceConstraint").ToList();
            Assert.NotEmpty(joins);

            foreach (Node join in joins)
            {
                (double x, double y) = Place(nodes, join.Tied[0]);
                (double u, double v) = Place(nodes, join.Tied[1]);
                Assert.Equal(x, u, 6);
                Assert.Equal(y, v, 6);
            }
        }

        [Fact]
        public void DimensionsOnTheLaterSegmentFirst_JoinTheSegmentsWhereTheyMeet()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Polyline(document, (10, 10, 0), (40, 10, 0), (40, 30, 0));

            Run(session, "DCALIGNED", "Object", P(40, 20), P(60, 20), Enter);
            Run(session, "DCALIGNED", "Object", P(25, 10), P(25, 0), Enter);

            Assert.Equal(2, CadConstraints.Open(document, document.ModelSpace).Set.Dimensional.Count);
            List<Node> nodes = Nodes(document);
            JoinsAtOnePlace(nodes);
            // The later segment is written first, as AutoCAD writes it, and held by its start to the first one's end.
            Assert.Equal(
                (40.0, 10.0),
                Place(nodes, nodes.First(n => n.Class == "AcPointCoincidenceConstraint").Tied[0])
            );
        }

        [Fact]
        public void ADimensionPickedEndToStart_JoinsTheSegmentsWhereTheyMeet()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Polyline(document, (10, 10, 0), (40, 10, 0), (40, 30, 0));

            Run(session, "DCHORIZONTAL", P(40, 30), P(10, 10), P(25, 0), Enter);

            Assert.Single(CadConstraints.Open(document, document.ModelSpace).Set.Dimensional);
            JoinsAtOnePlace(Nodes(document));
        }

        [Theory]
        // AutoCAD writes the later segment of the two first, whatever point is picked third.
        [InlineData(1, 40, 0, 0, 0, 60, 30)]
        [InlineData(3, 100, 0, 70, 0, 140, 30)]
        [InlineData(3, 100, 0, 140, 30, 70, 0)]
        [InlineData(2, 140, 30, 100, 0, 170, 0)]
        public void AnAngleOfThreePoints_WritesTheLaterSegmentFirst(
            int shape,
            double vx,
            double vy,
            double ax,
            double ay,
            double bx,
            double by
        )
        {
            (CadDocument document, CadCommandSession session) = Start();
            Polyline(
                document,
                shape == 1 ? new[] { (0.0, 0.0, 0.0), (40, 0, 0), (60, 30, 0) }
                    : shape == 2 ? new[] { (100.0, 0.0, 0.5), (140, 30, 0), (170, 0, 0) }
                    : new[] { (70.0, 0.0, 0.0), (100, 0, 0.5), (140, 30, 0) }
            );

            Run(session, "DCANGULAR", "3Point", P(vx, vy), P(ax, ay), P(bx, by), P(93.8, 19), Enter);

            Assert.Single(CadConstraints.Open(document, document.ModelSpace).Set.Dimensional);
            List<Node> nodes = Nodes(document);
            JoinsAtOnePlace(nodes);
            Node first = nodes[0];
            (double x, double y) = first.Class == "AcConstrainedBoundedLine" ? first.Point(10, 2) : first.Point(10, 3);
            (double wx, double wy) =
                shape == 1 ? (40.0, 0.0)
                : shape == 2 ? (140.0, 30.0)
                : (100.0, 0.0);
            Assert.Equal(wx, x, 6);
            Assert.Equal(wy, y, 6);
        }
    }
}
