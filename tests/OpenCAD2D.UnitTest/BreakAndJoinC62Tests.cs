using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// BREAK of a closed POLYLINE drawn as one, the ties of dimensions through JOIN and PEDIT Join, and when JOIN asks
    /// "Convert to circle?", all as AutoCAD 2021's console answered.
    /// </summary>
    public sealed class BreakAndJoinC62Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static DxfPolyline Light(bool closed, params (double X, double Y)[] points)
        {
            var light = new DxfPolyline();

            for (int i = 0; i < points.Length; i++)
            {
                light.AddVertexAt(i, new GeoPoint2(points[i].X, points[i].Y), 0, 0, 0);
            }

            light.Closed = closed;
            return light;
        }

        private static DxfCurve Added(CadDocument document, DxfPolyline light, bool heavy)
        {
            document.Database.ModelSpace.AppendEntity(light);
            return heavy ? light.ConvertTo(true) : (DxfCurve)light;
        }

        private static string Text(double x) => Math.Round(x, 3).ToString(CultureInfo.InvariantCulture);

        private static string Path(DxfEntity entity)
        {
            var heavy = (DxfPolyline2d)entity;
            return string.Join(
                " ",
                heavy.Select(v => Text(heavy.VertexPosition(v).X) + "," + Text(heavy.VertexPosition(v).Y))
            );
        }

        [Theory]
        [InlineData(40, 0, 60, 0, "0,0 40,0|60,0 100,0 100,100 0,100 0,0")]
        [InlineData(60, 0, 40, 0, "0,0 40,0|60,0 100,0 100,100 0,100 0,0")]
        [InlineData(0, 40, 40, 0, "0,0 40,0|0,40 0,0")]
        [InlineData(0, 0, 40, 0, "40,0 100,0 100,100 0,100 0,0")]
        [InlineData(100, 0, 0, 100, "0,0 100,0|0,100 0,0")]
        public void BreakOfAClosedPolylineDrawnAsOne_CutsAtItsStartToo(
            double x1,
            double y1,
            double x2,
            double y2,
            string expected
        )
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            DxfCurve square = Added(document, Light(true, (0, 0), (100, 0), (100, 100), (0, 100)), true);

            Run(session, "BREAK", new[] { square.Handle }, "F", P(x1, y1), P(x2, y2));

            DxfEntity[] left = document.ModelSpace.Block.Where(e => !e.IsErased).ToArray();
            Assert.Equal(expected, string.Join("|", left.Select(Path)));
            Assert.All(left, e => Assert.False(((DxfCurve)e).Closed));
            AssertReopens(document);

            Run(session, "U");
            DxfEntity back = Assert.Single(document.ModelSpace.Block, e => !e.IsErased);
            Assert.True(((DxfCurve)back).Closed);
            Run(session, "REDO");
            Assert.Equal(expected, string.Join("|", document.ModelSpace.Block.Where(e => !e.IsErased).Select(Path)));
        }

        // What each of two dimensions' points is tied to is read by moving everything that is left.
        private static string TiedAfterMove(CadCommandSession session, IReadOnlyList<string> dimensions)
        {
            CadDocument document = session.Document;
            (GeoPoint3 A, GeoPoint3 B) Points(string handle)
            {
                var d = Entity<DxfAlignedDimension>(document, handle);
                return (d.XLine1Point, d.XLine2Point);
            }

            var before = dimensions.Select(Points).ToList();
            string[] all = document
                .ModelSpace.Block.Where(e => !e.IsErased && e is DxfCurve)
                .Select(e => e.Handle)
                .ToArray();
            Run(session, "MOVE", all, Enter, P(0, 0), P(7, 1000));
            string Mark(GeoPoint3 a, GeoPoint3 b) => Math.Abs(b.Y - a.Y - 1000) < 1E-6 ? "T" : "-";
            return string.Join(
                " ",
                dimensions.Select((h, i) => Mark(before[i].A, Points(h).A) + Mark(before[i].B, Points(h).B))
            );
        }

        private static DxfOsnapPointRef End(DxfEntity entity, int point, double x, double y)
        {
            var at = new GeoPoint3(x, y, 0);

            switch (entity)
            {
                case DxfLine line:
                    bool start = line.StartPoint.DistanceTo(at) < 1E-6;
                    return new DxfOsnapPointRef(
                        point,
                        start ? DxfOsnapType.StartPoint : DxfOsnapType.Endpoint,
                        line.Handle,
                        0,
                        start ? 0.0 : 1.0,
                        at,
                        null
                    );
                case DxfPolyline light:
                    int vertex = Enumerable
                        .Range(0, light.NumberOfVertices)
                        .First(i => light.GetPoint3dAt(i).DistanceTo(at) < 1E-6);
                    return CadDimAssociation.Renumbered(CadDimAssociation.VertexOf(light, vertex), point);
                default:
                    var heavy = (DxfPolyline2d)entity;
                    var vertices = heavy.ToList();
                    int to = vertices.FindIndex(v => heavy.VertexPosition(v).DistanceTo(at) < 1E-6);
                    int from = to == 0 ? 0 : to - 1;
                    return CadDimAssociation.OnVertex(
                        point,
                        to == 0 ? DxfOsnapType.StartPoint : DxfOsnapType.Endpoint,
                        heavy.Handle,
                        vertices[from].Handle,
                        from + 1,
                        to == 0 ? 0.0 : 1.0,
                        at
                    );
            }
        }

        private static string Dimension(
            CadCommandSession session,
            DxfEntity first,
            (double X, double Y) a,
            DxfEntity second,
            (double X, double Y) b
        )
        {
            Run(session, "DIMALIGNED", P(a.X, a.Y), P(b.X, b.Y), P(a.X - 5, b.Y + 5));
            var made = session.Document.ModelSpace.Block.OfType<DxfAlignedDimension>().Last(d => !d.IsErased);
            CadDimAssociation.SetAssoc(made, new[] { End(first, 0, a.X, a.Y), End(second, 1, b.X, b.Y) });
            return made.Handle;
        }

        // A runs from (0,0) over (10,0) to (10,10), B from there over (20,10) to (20,20); L a light polyline, H one drawn as
        // one, N two lines. The dimensions: on A's first side, on B's last, and from A's start to B's end.
        [Theory]
        [InlineData("PEDIT", 'L', 'L', "TT TT TT")]
        [InlineData("PEDIT", 'L', 'N', "TT TT TT")]
        [InlineData("PEDIT", 'H', 'N', "TT TT TT")]
        [InlineData("PEDIT", 'H', 'L', "-- TT -T")]
        [InlineData("PEDIT", 'L', 'H', "TT -- T-")]
        [InlineData("JOIN", 'L', 'L', "TT -- T-")]
        [InlineData("JOIN", 'H', 'L', "-- TT -T")]
        [InlineData("JOIN", 'H', 'H', "-- -- --")]
        [InlineData("MULTIPLE", 'H', 'H', "-- -- --")]
        [InlineData("MULTIPLE", 'H', 'L', "-- -- --")]
        [InlineData("MULTIPLE", 'L', 'H', "TT -- T-")]
        public void Join_KeepsTheTiesAutoCadKeeps(string command, char first, char second, string expected)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var a = new[] { (0.0, 0.0), (10.0, 0.0), (10.0, 10.0) };
            var b = new[] { (10.0, 10.0), (20.0, 10.0), (20.0, 20.0) };

            DxfEntity[] Make(char kind, (double, double)[] p)
            {
                if (kind != 'N')
                {
                    return new DxfEntity[] { Added(document, Light(false, p), kind == 'H') };
                }

                var lines = new[] { 0, 1 }
                    .Select(i =>
                        (DxfEntity)
                            new DxfLine(
                                new GeoPoint3(p[i].Item1, p[i].Item2, 0),
                                new GeoPoint3(p[i + 1].Item1, p[i + 1].Item2, 0)
                            )
                    )
                    .ToArray();

                foreach (DxfEntity line in lines)
                {
                    document.Database.ModelSpace.AppendEntity(line);
                }

                return lines;
            }

            DxfEntity[] one = Make(first, a);
            DxfEntity[] two = Make(second, b);
            var dimensions = new[]
            {
                Dimension(session, one[0], (0, 0), one[0], (10, 0)),
                Dimension(session, two[two.Length - 1], (20, 10), two[two.Length - 1], (20, 20)),
                Dimension(session, one[0], (0, 0), two[two.Length - 1], (20, 20)),
            };
            // Read again, as a drawing with its ties already made is.
            document = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "tied.dxf");
            session = Session(document);
            string[] rest = two.Select(e => e.Handle).ToArray();

            switch (command)
            {
                case "PEDIT":
                    Run(session, "PEDIT", new[] { one[0].Handle }, "J", rest, Enter, Enter);
                    break;
                case "JOIN":
                    Run(session, "JOIN", new[] { one[0].Handle }, Enter, rest, Enter);
                    break;
                default:
                    Run(session, "PEDIT", "M", new[] { one[0].Handle, two[0].Handle }, Enter, "J", "0", Enter);
                    break;
            }

            Assert.Single(document.ModelSpace.Block, e => !e.IsErased && e is DxfCurve);
            Assert.Equal(expected, TiedAfterMove(session, dimensions));
            AssertReopens(document);

            // U of the move and of the join gives every tie back.
            Run(session, "U");
            Run(session, "U");
            Assert.All(dimensions, h =>
                Assert.Equal(2, Entity<DxfAlignedDimension>(document, h).DimAssoc.PointReferences.Count)
            );
            Run(session, "REDO");
        }

        private static DxfArc Arc(double from, double to, double x = 0) =>
            new DxfArc(new GeoPoint3(x, 0, 0), 5, from, to);

        private static (bool Asked, string Left) Joined(bool source, params DxfEntity[] entities)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            foreach (DxfEntity entity in entities)
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            string[] handles = entities.Select(e => e.Handle).ToArray();

            if (source)
            {
                Run(session, "JOIN", new[] { handles[0] }, Enter, handles.Skip(1).ToArray(), Enter);
            }
            else
            {
                Run(session, "JOIN", handles, Enter);
            }

            bool asked = session.PromptText != null && session.PromptText.Contains("form a circle");

            if (asked)
            {
                Run(session, "Y");
            }

            string left = string.Join(
                " ",
                document
                    .ModelSpace.Block.Where(e => !e.IsErased)
                    .Select(e =>
                        e is DxfArc arc ? "arc " + Text(arc.StartAngle) + " " + Text(arc.EndAngle) : e.GetType().Name
                    )
                    .OrderBy(t => t, StringComparer.Ordinal)
            );
            return (asked, left);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Join_AsksForACircle_WhereAnArcReachesTheStartOfTheFirst(bool source)
        {
            // The same two arcs of 2 rad in all: the order says whether they are a circle.
            Assert.Equal((false, "arc 0 2"), Joined(source, Arc(0, 1), Arc(1, 2)));
            Assert.Equal((true, "DxfCircle"), Joined(source, Arc(1, 2), Arc(0, 1)));
            Assert.Equal((false, "arc 2 1"), Joined(source, Arc(2, 3), Arc(0, 1)));
            Assert.Equal((true, "DxfCircle"), Joined(source, Arc(1, 2), Arc(0.5, 1.5)));
            Assert.Equal((true, "DxfCircle"), Joined(source, Arc(1, 2), Arc(0, 1), Arc(2, 3)));
            Assert.Equal((true, "DxfCircle"), Joined(source, Arc(1, 2), Arc(0, 2)));
            Assert.Equal((false, "arc 0 2"), Joined(source, Arc(0, 1), Arc(0, 2)));
        }

        [Fact]
        public void Join_OfHalfCirclesPickedWithOtherThings_MakesAPolylineAndAsksNothing()
        {
            var line = new DxfLine(new GeoPoint3(50, 9, 0), new GeoPoint3(60, 19, 0));

            Assert.Equal(
                (false, "DxfLine DxfPolyline"),
                Joined(false, Arc(0, Math.PI), Arc(Math.PI, 2 * Math.PI), line)
            );
            Assert.Equal(
                (false, "DxfPolyline DxfPolyline"),
                Joined(
                    false,
                    Arc(0, Math.PI),
                    Arc(Math.PI, 2 * Math.PI),
                    Arc(0, Math.PI, 50),
                    Arc(Math.PI, 2 * Math.PI, 50)
                )
            );
        }
    }
}
