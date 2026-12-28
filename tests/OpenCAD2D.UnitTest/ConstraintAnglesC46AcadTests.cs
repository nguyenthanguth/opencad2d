using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What was refused that AutoCAD 2021 takes, with what it came to (accoreconsole, 2026-12-28): angles of three points
    /// on the segments of one polyline, DCALIGNED and DCLINEAR of an ARC, and GCTANGENT of segments that touch already.
    /// </summary>
    public sealed class ConstraintAnglesC46AcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return (document, session);
        }

        private static DxfPolyline Polyline(CadDocument document, params (double X, double Y, double Bulge)[] vertices)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < vertices.Length; i++)
            {
                polyline.AddVertexAt(i, P(vertices[i].X, vertices[i].Y), vertices[i].Bulge, 0, 0);
            }

            document.Database.ModelSpace.AppendEntity(polyline);
            return polyline;
        }

        private static (double, double, double)[] Vertices(int shape) =>
            shape == 1 ? new[] { (0.0, 0.0, 0.0), (40, 0, 0), (60, 30, 0) }
            : shape == 2 ? new[] { (100.0, 0.0, 0.5), (140, 30, 0), (170, 0, 0) }
            : new[] { (70.0, 0.0, 0.0), (100, 0, 0.5), (140, 30, 0) };

        [Theory]
        // The vertex, the two ends and the place of the words; then the vertex that turns and where it comes to.
        [InlineData(1, 40, 0, 0, 0, 60, 30, 30.6, 17.7, 123.690067526, 2, 33.739, 35.5077)]
        [InlineData(2, 140, 30, 100, 0, 170, 0, 138.6, 10, 98.1301023542, 2, 159.1753, -7.8458)]
        [InlineData(3, 100, 0, 70, 0, 140, 30, 93.8, 19, 143.130102354, 2, 91.3176, 49.2404)]
        [InlineData(3, 100, 0, 140, 30, 70, 0, 93.8, 19, 143.130102354, 0, 86.441, 26.7611)]
        public void AnAngleOfThreePointsOnOnePolyline_TurnsThePointPickedThird(
            int shape,
            double vx,
            double vy,
            double ax,
            double ay,
            double bx,
            double by,
            double atX,
            double atY,
            double measured,
            int turned,
            double toX,
            double toY
        )
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, Vertices(shape));
            GeoPoint2[] was = Enumerable.Range(0, 3).Select(i => polyline.GetPoint2dAt(i)).ToArray();

            Run(session, "DCANGULAR", "3Point", P(vx, vy), P(ax, ay), P(bx, by), P(atX, atY), Enter);

            CadConstraintSet set = CadConstraints.Open(document, document.ModelSpace).Set;
            Assert.Single(set.Dimensional);
            Assert.Equal(measured, set.Parameter("ang1").Value, 6);
            Assert.False(set.LacksArm);

            Run(session, "-PARAMETERS", "E", "ang1", "80");

            for (int i = 0; i < 3; i++)
            {
                Near(i == turned ? P(toX, toY) : was[i], polyline.GetPoint2dAt(i), 1E-3);
            }

            Assert.Equal(shape == 2 ? 0.5 : 0.0, polyline.GetBulgeAt(0), 9);
            Assert.Equal(shape == 3 ? 0.5 : 0.0, polyline.GetBulgeAt(1), 9);

            Assert.True(document.Undo());
            Near(was[turned], document.ModelSpace.Block.OfType<DxfPolyline>().Single().GetPoint2dAt(turned), 1E-9);
            Assert.True(document.Redo());
            Near(P(toX, toY), document.ModelSpace.Block.OfType<DxfPolyline>().Single().GetPoint2dAt(turned), 1E-3);
        }

        [Fact]
        public void AnAngleWithoutItsConstructionLine_IsGivenOneAsTheDrawingIsSaved()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Polyline(document, Vertices(1));
            Run(session, "DCANGULAR", "3Point", P(40, 0), P(0, 0), P(60, 30), P(30.6, 17.7), Enter);
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "angle.dxf");
                document.SaveAs(path);

                // As releases to 5.1.0 wrote it: the line from the vertex to the first end, on the vertex's own segment.
                string text = File.ReadAllText(path).Replace("\r\n", "\n");
                const string Right = " 10\n40\n 20\n0\n 30\n0\n 10\n20\n 20\n30\n";
                Assert.Contains(Right, text);
                File.WriteAllText(path, text.Replace(Right, " 10\n40\n 20\n0\n 30\n0\n 10\n-40\n 20\n0\n"));
                CadDocument old = CadDocument.From(CadDrawingFile.Open(path), path);
                Assert.True(CadConstraints.Open(old, old.ModelSpace).Set.LacksArm);

                old.SaveAs(path);

                CadDocument saved = CadDocument.From(CadDrawingFile.Open(path), path);
                CadConstraintSet set = CadConstraints.Open(saved, saved.ModelSpace).Set;
                Assert.False(set.LacksArm);
                Assert.Single(set.Dimensional);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData("DCALIGNED", 55, 100, 25.9807621135, 41.5766, 87.75, 15.5)]
        [InlineData("DCLINEAR", 45, 110, 22.5, 39.5, 86.4952, 16.8059)]
        [InlineData("DCLINEAR", 70, 85, 12.9903810568, 43.75, 95.5, 19.1523)]
        public void ALengthOfAnArc_IsMeasuredBetweenItsEnds_AndKeepsItsStart(
            string command,
            double atX,
            double atY,
            double measured,
            double cx,
            double cy,
            double radius
        )
        {
            (CadDocument document, CadCommandSession session) = Start();
            var arc = new DxfArc(new GeoPoint3(40, 80, 0), 15, 0, 2 * Math.PI / 3);
            document.Database.ModelSpace.AppendEntity(arc);

            Run(session, command, "Object", P(47.5, 92.9904), P(atX, atY), Enter);

            Assert.Equal(measured, CadConstraints.Open(document, document.ModelSpace).Set.Parameter("d1").Value, 6);

            Run(session, "-PARAMETERS", "E", "d1", "31");

            Near(P(cx, cy), P(arc.Center.X, arc.Center.Y), 1E-3);
            Assert.Equal(radius, arc.Radius, 3);
            Near(P(55, 80), P(arc.StartPoint.X, arc.StartPoint.Y), 1E-6);
        }

        private static DxfPolyline Corner(CadDocument document) =>
            Polyline(document, (0, 0, 0), (30, 0, Math.Sqrt(2) - 1), (40, 10, 0), (40, 40, 0));

        private static CadCommandSession Tangent(CadCommandSession session) =>
            Run(session, "GCTANGENT", P(15, 0), P(37.0711, 2.9289), "GCTANGENT", P(37.0711, 2.9289), P(40, 25));

        [Fact]
        public void Tangent_IsTakenWhereSegmentsOfAPolylineTouchAlready()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline corner = Corner(document);

            Tangent(session);

            Assert.Equal(2, CadConstraints.Open(document, document.ModelSpace).Set.Geometric.Count);
            Near(P(30, 0), corner.GetPoint2dAt(1), 1E-9);
            Assert.Equal(Math.Sqrt(2) - 1, corner.GetBulgeAt(1), 9);

            // A second time says nothing new.
            Run(session, "GCTANGENT", P(15, 0), P(37.0711, 2.9289));
            Assert.Equal(2, CadConstraints.Open(document, document.ModelSpace).Set.Geometric.Count);
        }

        [Theory]
        // STRETCH of the far end of each straight segment, where AutoCAD 2021 comes to the same.
        [InlineData(0, 0, 0, 6, 0, 6, 27.9723, 0.2077, 0.4754)]
        [InlineData(40, 40, 6, 3, 0, 0, 30, 0, 0.3638)]
        public void Stretch_KeepsATangentCornerTangent(
            double x,
            double y,
            double dx,
            double dy,
            double x0,
            double y0,
            double x1,
            double y1,
            double bulge
        )
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline corner = Corner(document);
            Tangent(session);

            Run(session, "STRETCH", "C", P(x - 1, y - 1), P(x + 1, y + 1), Enter, P(0, 0), P(dx, dy));

            Near(P(x0, y0), corner.GetPoint2dAt(0), 2E-3);
            Near(P(x1, y1), corner.GetPoint2dAt(1), 2E-3);
            Assert.Equal(bulge, corner.GetBulgeAt(1), 3);
        }

        [Fact]
        public void Tangent_OfSegmentsThatDoNotTouchSo_IsStillRefused()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, (100, 0, 0.5), (140, 30, 0), (170, 30, 0));

            Run(session, "GCTANGENT", P(127.5, 5), P(160, 30));

            Assert.Empty(CadConstraints.Open(document, document.ModelSpace).Set.Geometric);
            Assert.Equal(0.5, polyline.GetBulgeAt(0), 9);
        }
    }
}
