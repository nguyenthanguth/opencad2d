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
    /// What SCALE, BREAK, TRIM, EXTEND, FILLET and CHAMFER leave of constrained objects, with what AutoCAD 2021 came to
    /// (accoreconsole, 2026-12-28): a dimensioned size stays through a SCALE; a constraint on an end that is cut away or moved
    /// goes, one on a whole object stays; a segment a BREAK takes to the new polyline takes its constraints along.
    /// </summary>
    public sealed class ConstraintEditsC46AcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return (document, session);
        }

        private static T Add<T>(CadDocument document, T entity)
            where T : DxfEntity
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity;
        }

        private static DxfLine Line(CadDocument document, double x0, double y0, double x1, double y1) =>
            Add(document, new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y1, 0)));

        private static DxfArc Arc(CadDocument document) =>
            Add(document, new DxfArc(new GeoPoint3(40, 80, 0), 15, 0, 2 * Math.PI / 3));

        private static CadConstraintSet Constraints(CadDocument document) =>
            CadConstraints.Open(document, document.ModelSpace).Set;

        private static int Coincidences(CadDocument document) =>
            Constraints(document).Geometric.Count(g => g.Kind == CadGeoKind.Coincident);

        private static void Runs(DxfLine line, double x0, double y0, double x1, double y1)
        {
            Near(P(x0, y0), P(line.StartPoint.X, line.StartPoint.Y), 1E-4);
            Near(P(x1, y1), P(line.EndPoint.X, line.EndPoint.Y), 1E-4);
        }

        private static void Scale(CadCommandSession session, DxfEntity entity, double x, double y, string by) =>
            Run(session, "SCALE", new[] { entity.Handle }, Enter, P(x, y), by);

        [Theory]
        // Twice about the origin: the chord, 52, no longer fits a radius of 15, the start and the sweep are kept.
        [InlineData("DCRADIUS", "2", 0, 0, 95, 160, 0.0, 120.0)]
        // Half about its start: the ends stay where scaled, about a new centre.
        [InlineData("DCRADIUS", "0.5", 55, 80, 42.6146, 71.5382, 34.3411, 85.6589)]
        [InlineData("DCDIAMETER", "0.8", 0, 0, 29.5917, 59.8287, 16.1462, 103.8538)]
        public void Scale_OfADimensionedArc_KeepsItsRadius(
            string command,
            string by,
            double x,
            double y,
            double cx,
            double cy,
            double from,
            double to
        )
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfArc arc = Arc(document);
            Run(session, command, P(47.5, 92.9904), P(60, 100), Enter);

            Scale(session, arc, x, y, by);

            Assert.Equal(15.0, arc.Radius, 6);
            Near(P(cx, cy), P(arc.Center.X, arc.Center.Y), 1E-3);
            Assert.Equal(from, arc.StartAngle * 180 / Math.PI, 3);
            Assert.Equal(to, arc.EndAngle * 180 / Math.PI, 3);
        }

        [Fact]
        public void Scale_OfALineWithALength_KeepsItsStartAndItsLength()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine line = Line(document, 10, 10, 40, 20);
            Run(session, "DCALIGNED", "Object", P(25, 15), P(20, 30), Enter);

            Scale(session, line, 0, 0, "2");

            Runs(line, 20, 20, 50, 30);

            Assert.True(document.Undo());
            Runs(document.ModelSpace.Block.OfType<DxfLine>().Single(), 10, 10, 40, 20);
            Assert.True(document.Redo());
            Runs(document.ModelSpace.Block.OfType<DxfLine>().Single(), 20, 20, 50, 30);
        }

        // A level line from (0, 0) to (100, 0) with a line joined to each end.
        private static (CadDocument, CadCommandSession, DxfLine[]) Joined(double? edge = null)
        {
            (CadDocument document, CadCommandSession session) = Start();
            var lines = new[]
            {
                Line(document, -20, -20, 0, 0),
                Line(document, 0, 0, 100, 0),
                Line(document, 100, 0, 130, 30),
            };

            // The edge TRIM and EXTEND run to is drawn before any command reads the drawing.
            if (edge is double x)
            {
                Line(document, x, -30, x, 30);
            }

            Run(session, "GCHORIZONTAL", P(50, 0));
            Run(session, "GCCOINCIDENT", P(-4, -4), P(20, 0));
            Run(session, "GCCOINCIDENT", P(80, 0), P(106, 6));
            Assert.Equal(2, Coincidences(document));
            return (document, session, lines);
        }

        private static void Untouched(DxfLine[] lines)
        {
            Runs(lines[0], -20, -20, 0, 0);
            Runs(lines[2], 100, 0, 130, 30);
        }

        [Theory]
        [InlineData("BREAK", 30, 60, 0, 30, 1)]
        [InlineData("BREAKATPOINT", 40, 40, 0, 40, 1)]
        [InlineData("BREAK", 30, 130, 0, 30, 1)]
        [InlineData("BREAK", 30, -30, 30, 100, 1)]
        public void Break_DropsTheCoincidenceOfAnEndItTakesAway(
            string command,
            double first,
            double second,
            double from,
            double to,
            int left
        )
        {
            (CadDocument document, CadCommandSession session, DxfLine[] lines) = Joined();

            Run(session, command, P(first, 0), P(second, 0));

            Runs(lines[1], from, 0, to, 0);
            Untouched(lines);
            Assert.Equal(left, Coincidences(document));
            Assert.Contains(Constraints(document).Geometric, g => g.Kind == CadGeoKind.Horizontal);
        }

        [Theory]
        [InlineData("TRIM", 60.0, 80.0, 0.0, 60.0)]
        [InlineData("EXTEND", 160.0, 90.0, 0.0, 160.0)]
        public void TrimAndExtend_DropTheCoincidenceOfTheEndTheyMove(
            string command,
            double edge,
            double pick,
            double from,
            double to
        )
        {
            (CadDocument document, CadCommandSession session, DxfLine[] lines) = Joined(edge);

            Run(session, command, P(pick, 0), Enter);

            Runs(lines[1], from, 0, to, 0);
            Untouched(lines);
            Assert.Equal(1, Coincidences(document));

            Assert.True(document.Undo());
            Assert.Equal(2, Coincidences(document));
            Assert.True(document.Redo());
            Assert.Equal(1, Coincidences(document));
        }

        [Theory]
        [InlineData("FILLET", "Radius")]
        [InlineData("CHAMFER", "Distance")]
        public void FilletAndChamfer_DropWhatHeldTheEndsTheyCut(string command, string option)
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine level = Line(document, 0, 0, 100, 0);
            DxfLine upright = Line(document, 100, 0, 100, 60);
            Run(session, "GCHORIZONTAL", P(50, 0));
            Run(session, "GCVERTICAL", P(100, 30));
            Run(session, "GCCOINCIDENT", P(80, 0), P(100, 12));
            Run(session, "DCALIGNED", "Object", P(50, 0), P(50, 20), Enter);

            if (command == "FILLET")
            {
                Run(session, command, option, "10", P(50, 0), P(100, 30));
            }
            else
            {
                Run(session, command, option, "10", "10", P(50, 0), P(100, 30));
            }

            Runs(level, 0, 0, 90, 0);
            Runs(upright, 100, 10, 100, 60);
            Assert.Equal(0, Coincidences(document));
            Assert.Empty(Constraints(document).Dimensional);
            Assert.Equal(2, Constraints(document).Geometric.Count);
            Assert.DoesNotContain(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);
        }

        [Fact]
        public void BreakAtPoint_OfAPolyline_TakesTheConstraintsOfAWholeSegmentAlong()
        {
            (CadDocument document, CadCommandSession session) = Start();
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, P(100, 0), 0, 0, 0);
            polyline.AddVertexAt(2, P(100, 50), 0, 0, 0);
            Add(document, polyline);
            DxfLine joined = Line(document, 100, 50, 130, 80);
            Run(session, "GCHORIZONTAL", P(50, 0));
            Run(session, "GCVERTICAL", P(100, 25));
            Run(session, "GCCOINCIDENT", P(100, 40), P(106, 56));

            Run(session, "BREAKATPOINT", P(40, 0), P(40, 0));

            CadConstraintSet set = Constraints(document);
            DxfPolyline[] pieces = document.ModelSpace.Block.OfType<DxfPolyline>().Where(p => !p.IsErased).ToArray();
            Assert.Equal(2, pieces.Length);
            CadRef level = Assert.Single(set.Geometric, g => g.Kind == CadGeoKind.Horizontal).Refs[0];
            CadRef upright = Assert.Single(set.Geometric, g => g.Kind == CadGeoKind.Vertical).Refs[0];
            Assert.Equal((pieces[0].Handle, 0), (level.Handle, level.Segment));
            Assert.Equal((pieces[1].Handle, 1), (upright.Handle, upright.Segment));

            Run(session, "MOVE", new[] { joined.Handle }, Enter, P(0, 0), P(3, 7));

            Near(P(103, 57), pieces[1].GetPoint2dAt(2), 1E-6);
            Near(P(103, 7), pieces[1].GetPoint2dAt(1), 1E-6);
        }

        [Fact]
        public void Break_OfADimensionedCircle_TakesTheRadiusOff()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Add(document, new DxfCircle(new GeoPoint3(40, 80, 0), GeoVector3.ZAxis, 15));
            Run(session, "DCRADIUS", P(55, 80), P(60, 100), Enter);

            Run(session, "BREAK", P(55, 80), P(40, 95));

            Assert.Single(document.ModelSpace.Block.OfType<DxfArc>());
            Assert.Empty(Constraints(document).Dimensional);
            Assert.DoesNotContain(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);
        }

        [Fact]
        public void AChainOfLinesBesideAFixedOne_IsSolvedByTheRowsThatPassOverZeros()
        {
            // 80 lines, 160 equations and more: the figure is large enough to be solved sparsely.
            (CadDocument document, CadCommandSession session) = Start();
            var lines = new DxfLine[80];

            for (int i = 0; i < lines.Length; i++)
            {
                double x = 10.0 * ((i + 1) / 2),
                    y = 10.0 * (i / 2);
                lines[i] = i % 2 == 0 ? Line(document, x, y, x + 10, y) : Line(document, x, y, x, y + 10);
            }

            Run(session, "GCFIX", "Object", P(5, 0));

            for (int i = 0; i < lines.Length; i++)
            {
                Run(session, i % 2 == 0 ? "GCHORIZONTAL" : "GCVERTICAL", Middle(lines[i]));

                if (i > 0)
                {
                    Run(session, "GCCOINCIDENT", Toward(lines[i - 1], 0.8), Toward(lines[i], 0.2));
                }
            }

            Run(session, "MOVE", new[] { lines[1].Handle }, Enter, P(0, 0), P(5, -6));

            Runs(lines[0], 0, 0, 15, 0);
            Runs(lines[1], 15, 0, 15, 4);
            Runs(lines[2], 15, 4, 25, 4);
        }

        private static GeoPoint2 Toward(DxfLine line, double share) =>
            P(
                line.StartPoint.X + share * (line.EndPoint.X - line.StartPoint.X),
                line.StartPoint.Y + share * (line.EndPoint.Y - line.StartPoint.Y)
            );

        private static GeoPoint2 Middle(DxfLine line) => Toward(line, 0.5);
    }
}
