using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the review of C40 asked AutoCAD 2021 (accoreconsole, 2026-12-28): an object GCFIX holds whole is held as its
    /// line or circle, so that its ends go along it after what is joined to them; a constraint on a polyline segment goes
    /// with its vertices when vertices are put in or the polyline is reversed.
    /// </summary>
    public sealed class ConstraintReviewC40AcadTests : IDisposable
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

        private static void Runs(DxfLine line, double x0, double y0, double x1, double y1)
        {
            Near(P(x0, y0), P(line.StartPoint.X, line.StartPoint.Y), 1E-4);
            Near(P(x1, y1), P(line.EndPoint.X, line.EndPoint.Y), 1E-4);
        }

        private static void Move(CadCommandSession session, DxfEntity entity, double dx, double dy) =>
            Run(session, "MOVE", new[] { entity.Handle }, Enter, P(0, 0), P(dx, dy));

        // A line from (0, 0) to (60, 10) fixed by Object, and one joined to its end.
        private static (CadCommandSession, DxfLine, DxfLine) Joined(double x, double y, bool vertical = false)
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine first = Line(document, 0, 0, 60, 10);
            DxfLine second = Line(document, 60, 10, x, y);
            Run(session, "GCCOINCIDENT", P(54, 9), vertical ? P(60, 22) : P(60 + (x - 60) / 5, 10 + (y - 10) / 5));

            if (vertical)
            {
                Run(session, "GCVERTICAL", P(60, 40));
            }

            Run(session, "GCFIX", "Object", P(30, 5));
            Assert.Equal(vertical ? 3 : 2, CadConstraints.Open(document, document.ModelSpace).Set.Geometric.Count);
            return (session, first, second);
        }

        [Fact]
        public void TheEndOfAFixedLine_GoesAlongIt_AfterTheLineJoinedToIt()
        {
            (CadCommandSession session, DxfLine first, DxfLine second) = Joined(90, 55);

            Move(session, second, 12, 2);

            Runs(first, 0, 0, 72, 12);
            Runs(second, 72, 12, 102, 57);

            Assert.True(session.Document.Undo());
            DxfLine[] lines = session.Document.ModelSpace.Block.OfType<DxfLine>().ToArray();
            Runs(lines[0], 0, 0, 60, 10);
            Runs(lines[1], 60, 10, 90, 55);
            Assert.True(session.Document.Redo());
            lines = session.Document.ModelSpace.Block.OfType<DxfLine>().ToArray();
            Runs(lines[0], 0, 0, 72, 12);
            Runs(lines[1], 72, 12, 102, 57);
        }

        [Theory]
        [InlineData(5, -6)]
        [InlineData(12, 2.001)]
        public void TheEndOfAFixedLine_Stays_WhereTheJointIsMovedOffTheLine(double dx, double dy)
        {
            (CadCommandSession session, DxfLine first, DxfLine second) = Joined(90, 55);

            Move(session, second, dx, dy);

            Runs(first, 0, 0, 60, 10);
            Runs(second, 60, 10, 90 + dx, 55 + dy);
        }

        [Fact]
        public void TheEndOfAFixedLine_GoesAlongIt_WhereAVerticalLineKeepsItsX()
        {
            (CadCommandSession session, DxfLine first, DxfLine second) = Joined(60, 70, vertical: true);

            Move(session, second, 5, 0);

            Runs(first, 0, 0, 65, 65.0 / 6.0);
            Runs(second, 65, 65.0 / 6.0, 65, 70);
        }

        [Fact]
        public void TheEndOfAFixedLine_Stays_WhereAVerticalLineIsMovedAlongItself()
        {
            (CadCommandSession session, DxfLine first, DxfLine second) = Joined(60, 70, vertical: true);

            Move(session, second, 0, -6);

            Runs(first, 0, 0, 60, 10);
            Runs(second, 60, 10, 60, 64);
        }

        [Fact]
        public void TheEndOfAFixedLine_GoesAlongIt_WhereAHorizontalLineIsMovedDown()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfLine first = Line(document, 0, 0, 60, 10);
            DxfLine second = Line(document, 60, 10, 110, 10);
            Run(session, "GCCOINCIDENT", P(54, 9), P(70, 10));
            Run(session, "GCHORIZONTAL", P(90, 10));
            Run(session, "GCFIX", "Object", P(30, 5));

            Move(session, second, 5, -6);

            Runs(first, 0, 0, 24, 4);
            Runs(second, 24, 4, 115, 4);
        }

        [Fact]
        public void TheEndOfAFixedArc_GoesRoundItsCircle_AfterTheLineJoinedToIt()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfArc arc = Add(document, new DxfArc(new GeoPoint3(40, 30, 0), 20, 0, Math.PI / 2));
            DxfLine line = Line(document, 60, 30, 90, 55);
            Run(session, "GCCOINCIDENT", P(59, 36), P(66, 35));
            Run(session, "GCFIX", "Object", P(54.1, 44.1));

            Move(session, line, -10, 20 * Math.Sin(Math.PI / 3));

            Near(P(40, 30), P(arc.Center.X, arc.Center.Y), 1E-4);
            Assert.Equal(20.0, arc.Radius, 4);
            Assert.Equal(60.0, arc.StartAngle * 180 / Math.PI, 3);
            Assert.Equal(90.0, arc.EndAngle * 180 / Math.PI, 3);
            Runs(line, 50, 30 + 20 * Math.Sin(Math.PI / 3), 80, 55 + 20 * Math.Sin(Math.PI / 3));
        }

        private static DxfPolyline Polyline(CadDocument document, params (double X, double Y, double Bulge)[] at)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < at.Length; i++)
            {
                polyline.AddVertexAt(i, P(at[i].X, at[i].Y), at[i].Bulge, 0, 0);
            }

            return Add(document, polyline);
        }

        private static void Vertices(DxfPolyline polyline, params (double X, double Y)[] at)
        {
            Assert.Equal(at.Length, polyline.NumberOfVertices);

            for (int i = 0; i < at.Length; i++)
            {
                Near(P(at[i].X, at[i].Y), polyline.GetPoint2dAt(i), 1E-3);
            }
        }

        [Fact]
        public void TheEndOfAFixedSegment_GoesAlongIt_AfterTheLineJoinedToIt()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, (0, 0, 0), (60, 10, 0), (70, -30, 0));
            DxfLine line = Line(document, 60, 10, 90, 55);
            Run(session, "GCCOINCIDENT", P(54, 9), P(66, 19));
            Run(session, "GCFIX", "Object", P(30, 5));

            Move(session, line, 12, 2);

            Near(P(0, 0), polyline.GetPoint2dAt(0), 1E-4);
            Near(P(72, 12), polyline.GetPoint2dAt(1), 1E-4);
            Runs(line, 72, 12, 102, 57);
        }

        private static (CadDocument, CadCommandSession, DxfPolyline) Radius()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, (0, 0, 0), (100, 0, 0.5), (140, 30, 0));
            Run(session, "DCRADIUS", P(127.5, 5), P(130, -5), Enter);
            return (document, session, polyline);
        }

        [Fact]
        public void ARadiusOfAnArcSegment_StaysWithIt_WhenAVertexIsPutInBeforeIt()
        {
            (_, CadCommandSession session, DxfPolyline polyline) = Radius();

            Run(session, "PEDIT", new[] { polyline.Handle }, "E", "I", P(50, 10), "X", Enter);
            Run(session, "-PARAMETERS", "E", "rad1", "40");

            Vertices(polyline, (0, 0), (50, 10), (97.55, -8.4), (148.75, 30));
            Assert.Equal(0.5, polyline.GetBulgeAt(2), 6);
        }

        [Fact]
        public void ARadiusOfAnArcSegment_StaysWithIt_WhenThePolylineIsReversed()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, (100, 0, 0.5), (140, 30, 0), (170, 0, 0));
            Run(session, "DCRADIUS", P(127.5, 5), P(130, -5), Enter);

            Run(session, "PEDIT", new[] { polyline.Handle }, "R", Enter);
            Run(session, "-PARAMETERS", "E", "rad1", "40");

            Vertices(polyline, (170, 0), (148.75, 30), (97.55, -8.4));
            Assert.Equal(-0.5, polyline.GetBulgeAt(1), 6);
        }

        [Fact]
        public void ARadiusOfAnArcSegment_StaysWithIt_WhenAGripAddsAVertexBeforeIt_AndUndoes()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline polyline) = Radius();

            Assert.True(CadGrips.AddVertex(document, polyline.Handle, 0, P(50, 10)).Succeeded);
            Run(session, "-PARAMETERS", "E", "rad1", "40");
            DxfPolyline now = document.ModelSpace.Block.OfType<DxfPolyline>().Single();
            Vertices(now, (0, 0), (50, 10), (97.55, -8.4), (148.75, 30));

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Vertices(document.ModelSpace.Block.OfType<DxfPolyline>().Single(), (0, 0), (100, 0), (140, 30));
            Assert.True(document.Redo());
            Assert.True(document.Redo());
            Vertices(
                document.ModelSpace.Block.OfType<DxfPolyline>().Single(),
                (0, 0),
                (50, 10),
                (97.55, -8.4),
                (148.75, 30)
            );
        }

        // A drawing made in AutoCAD holds DIMRADIUS of an arc segment associated with it; DCCONVERT takes it.
        [Theory]
        [InlineData(false, "rad1", 31.25)]
        [InlineData(true, "dia1", 62.5)]
        public void DcConvert_TakesTheRadiusOrDiameterOfAnArcSegment(bool diameter, string name, double value)
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, (100, 0, 0.5), (140, 30, 0), (170, 0, 0));
            var on = new GeoPoint3(127.5, 5, 0);
            var opposite = new GeoPoint3(90, 55, 0);
            DxfDimension dimension = diameter
                ? (DxfDimension)new DxfDiametricDimension(on, opposite, 0, string.Empty, null)
                : new DxfRadialDimension(new GeoPoint3(108.75, 30, 0), on, 0, string.Empty, null);
            var picture = new DxfBlockTableRecord { Name = "*D" };
            document.Database.BlockTable.Add(picture);
            dimension.DimBlock = picture;
            document.ModelSpace.Block.AppendEntity(dimension);
            dimension.SetDimAssoc(
                new[] { new DxfOsnapPointRef(0, DxfOsnapType.Nearest, polyline.Handle, 1, 0.5, on, null) }
            );

            Run(session, "DCCONVERT", new[] { dimension.Handle }, Enter);

            CadDimConstraint made = Assert.Single(CadConstraints.Open(document, document.ModelSpace).Set.Dimensional);
            Assert.Equal(name, made.Name);
            Run(
                session,
                "-PARAMETERS",
                "E",
                name,
                (value * 1.28).ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            Vertices(polyline, (97.55, -8.4), (148.75, 30), (170, 0));
        }

        private static double Length(DxfPolyline polyline, int segment) =>
            (polyline.GetPoint2dAt(segment + 1) - polyline.GetPoint2dAt(segment)).Length;

        // DCALIGNED on the second segment, 50 long, of (0, 0), (100, 0), (140, 30).
        private static (CadCommandSession, DxfPolyline) Aligned()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, (0, 0, 0), (100, 0, 0), (140, 30, 0));
            Run(session, "DCALIGNED", "Object", P(120, 15), P(110, 30), Enter);
            return (session, polyline);
        }

        [Fact]
        public void ADimensionOfASegment_StaysWithIt_WhenAVertexIsPutInBeforeIt()
        {
            (CadCommandSession session, DxfPolyline polyline) = Aligned();

            Run(session, "PEDIT", new[] { polyline.Handle }, "E", "I", P(50, 10), "X", Enter);
            Vertices(polyline, (0, 0), (50, 10), (100, 0), (140, 30));
            Run(session, "-PARAMETERS", "E", "d1", "60");

            Assert.Equal(60.0, Length(polyline, 2), 6);
        }

        [Fact]
        public void ADimensionOfASegment_StaysWithIt_WhenThePolylineIsReversed()
        {
            (CadCommandSession session, DxfPolyline polyline) = Aligned();

            Run(session, "PEDIT", new[] { polyline.Handle }, "R", Enter);
            Run(session, "-PARAMETERS", "E", "d1", "60");

            Assert.Equal(60.0, Length(polyline, 0), 6);
        }

        // AutoCAD 2021 keeps a constraint on the segment that starts at its first vertex when a vertex goes in on it.
        [Fact]
        public void ARadiusOfAnArcSegment_GoesWithItsFirstHalf_WhenAVertexIsPutInOnIt()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, (100, 0, 0.5), (140, 30, 0), (170, 0, 0));
            Run(session, "DCRADIUS", P(127.5, 5), P(130, -5), Enter);

            Run(session, "PEDIT", new[] { polyline.Handle }, "E", "I", P(100, 30), "X", Enter);
            Run(session, "-PARAMETERS", "E", "rad1", "40");

            Vertices(polyline, (107.6761, -4.2), (107.6761, 34.2), (140, 30), (170, 0));
        }

        // AutoCAD 2021 takes a reversed segment's start and end as they run now, and moves what is joined to them.
        [Fact]
        public void APointJoinedToASegment_GoesToItsNewStart_WhenThePolylineIsReversed()
        {
            (CadDocument document, CadCommandSession session) = Start();
            DxfPolyline polyline = Polyline(document, (0, 0, 0), (100, 0, 0), (140, 30, 0));
            DxfLine line = Line(document, 0, 0, -30, 40);
            Run(session, "GCCOINCIDENT", P(5, 0), P(-4, 5.33));

            Run(session, "PEDIT", new[] { polyline.Handle }, "R", Enter);

            Vertices(polyline, (140, 30), (100, 0), (0, 0));
            Runs(line, 100, 0, 70, 40);
        }

        // A rectangle with rounded corners, tangent all round: with the circles of its corners held, one corner was thrown
        // 470 away by a vertex stretched 8. AutoCAD 2021 moved no vertex more than 6.
        [Fact]
        public void AStretchOfARoundedRectangle_ThrowsNoVertexFarOff()
        {
            (CadDocument document, CadCommandSession session) = Start();
            const double b = 0.414213562373;
            (double X, double Y, double Bulge)[] at =
            {
                (4.333315998, 3.323123438, 0),
                (61.061163455, 3.323123438, b),
                (73.540540145, 15.802500128, 0),
                (73.540540145, 61.973175086, b),
                (61.061163455, 74.452551776, 0),
                (4.333315998, 74.452551776, b),
                (-8.146060691, 61.973175086, 0),
                (-8.146060691, 15.802500128, b),
            };
            DxfPolyline polyline = Polyline(document, at);
            polyline.Closed = true;

            // As AutoCAD 2021 made them; the presenter's GCTANGENT refuses one on segments that are tangent already.
            var set = new CadConstraintSet();

            for (int i = 0; i < 8; i++)
            {
                set.Geometric.Add(
                    new CadGeoConstraint(
                        CadGeoKind.Tangent,
                        new[]
                        {
                            new CadRef(polyline.Handle, i, CadPart.Whole),
                            new CadRef(polyline.Handle, (i + 1) % 8, CadPart.Whole),
                        }
                    )
                );
            }

            set.Geometric.Add(
                new CadGeoConstraint(CadGeoKind.Horizontal, new[] { new CadRef(polyline.Handle, 0, CadPart.Whole) })
            );
            var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
            {
                [polyline.Handle] = CadConstraintShapes.Of(polyline),
            };
            CadConstraintStore.Write(document.Database, document.Database.ModelSpace, set, shapes, handle =>
                handle == polyline.Handle ? polyline : null
            );
            Assert.Equal(9, CadConstraints.Open(document, document.ModelSpace).Set.Geometric.Count);

            Run(session, "STRETCH", "C", P(3.833316, 2.823123), P(4.833316, 3.823123), Enter, P(0, 0), P(4, 7));

            for (int i = 0; i < at.Length; i++)
            {
                Assert.True((polyline.GetPoint2dAt(i) - P(at[i].X, at[i].Y)).Length < 20.0, "vertex " + i);
            }
        }
    }
}
