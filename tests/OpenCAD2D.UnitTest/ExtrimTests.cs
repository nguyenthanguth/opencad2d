using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXTRIM, the Express Tools command: one object picked as the cutting edge, then the side to trim on, the cases of
    /// AutoCAD 2021 measured in its console.
    /// </summary>
    public partial class ExpressToolsTests
    {
        // The three cases AutoCAD 2021 was asked: an open edge from (0, 0) to (10, 0), then a closed outline.
        [Theory]
        [InlineData(10.0, "5,-1 5,0")]
        [InlineData(-10.0, "5,0 5,5", "5,5 30,5", "30,5 30,-60")]
        public void Extrim_JudgesTheSideOnceBesideTheCut(double y, params string[] left)
        {
            CadDocument document = Blank();
            DxfLine edge = Add(document, Line(0, 0, 10, 0));
            DxfPolyline curve = Add(document, Outline(false, 5, -1, 5, 5, 30, 5, 30, -60));

            Trim(document, edge, P(2, y));

            var kept = All<DxfPolyline>(document.ModelSpace);
            var ends = kept.SelectMany(p =>
                    Enumerable
                        .Range(0, p.NumberOfVertices - 1)
                        .Select(i =>
                            FormattableString.Invariant(
                                $"{p.GetPoint2dAt(i).X},{p.GetPoint2dAt(i).Y} {p.GetPoint2dAt(i + 1).X},{p.GetPoint2dAt(i + 1).Y}"
                            )
                        )
                )
                .ToArray();
            Assert.Equal(left, ends);
        }

        [Fact]
        public void Extrim_KeepsThePieceThatOnlyTouchesTheEdgeAtItsEnd()
        {
            CadDocument document = Blank();
            DxfPolyline edge = Add(document, Outline(true, 2, 20, 20, 20, 20, -10, 10, -10, 10, 10, 8, 10, 5, 0));
            Add(document, Line(0, 0, 15, 0));

            Trim(document, edge, P(0, -5));

            Assert.Equal(new[] { "0,0 5,0", "10,0 15,0" }, AllEnds(document));
            AssertReopens(document);
        }

        // Every line across an open zigzag once: what is left lies on the other side of the crossing.
        [Fact]
        public void Extrim_TrimsEveryCrossingOfAnOpenEdgeOnOneSide()
        {
            CadDocument document = Blank();
            DxfPolyline edge = Add(document, Outline(false, 0, 0, 40, 30, 80, -10, 120, 25, 160, 0));
            var lines = new List<DxfLine>();

            for (int i = 0; i < 39; i++)
            {
                double x = 2.0 + 4.0 * i;
                lines.Add(Add(document, Line(x - 1, -60, x + 1, 80)));
            }

            Trim(document, edge, P(80, 70));

            // The side picked is above: every line keeps its lower end only.
            var ends = All<DxfLine>(document.ModelSpace);
            Assert.Equal(39, ends.Count);
            Assert.All(ends, l => Assert.Equal(-60.0, Math.Min(l.StartPoint.Y, l.EndPoint.Y), 9));
            Assert.All(ends, l => Assert.True(Math.Max(l.StartPoint.Y, l.EndPoint.Y) <= 30.0 + 1e-6));
        }

        // AutoCAD 2021: a circle of radius 20 at (50, 50) as the edge, lines y = 55 and x = 45 from 0 to 100.
        [Theory]
        [InlineData(90, 90, 1)]
        [InlineData(55, 55, 2)]
        public void Extrim_TrimsEveryCrossingCurveOnTheSidePicked(double x, double y, int pieces)
        {
            CadDocument document = Blank();
            var circle = Add(document, new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 20.0));
            Add(document, Line(0, 55, 100, 55));
            Add(document, Line(45, 0, 45, 100));
            CadCommandSession session = Session(document);

            Run(session, "EXTRIM");
            Assert.StartsWith("Pick a POLYLINE, LINE, CIRCLE, ARC, ELLIPSE, IMAGE or TEXT", session.PromptText);
            Run(session, P(50, 70));
            Assert.Equal("Specify the side to trim on:", session.PromptText);
            Run(session, P(x, y));

            Assert.False(session.IsRunning);
            Assert.Equal(2 * pieces, Lines(document).Count);
            Assert.Single(All<DxfCircle>(document.ModelSpace));

            double half = Math.Sqrt(400 - 25);
            double[] xs = Lines(document)
                .Where(l => Math.Abs(l.StartPoint.Y - 55) < 1E-9)
                .SelectMany(l => new[] { l.StartPoint.X, l.EndPoint.X })
                .OrderBy(v => v)
                .ToArray();
            double[] expected = pieces == 1 ? new[] { 50 - half, 50 + half } : new[] { 0, 50 - half, 50 + half, 100 };
            Assert.Equal(expected.Length, xs.Length);

            for (int i = 0; i < xs.Length; i++)
            {
                Assert.Equal(expected[i], xs[i], 6);
            }

            Assert.Equal("EXTRIM", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(2, Lines(document).Count);
        }

        [Fact]
        public void Extrim_ByALine_LeavesCurvesOnALockedLayer_AndEndsOnEnter()
        {
            CadDocument document = Blank();
            Add(document, Line(0, 50, 100, 50));
            DxfLine free = Add(document, Line(20, 0, 20, 100));
            DxfLine locked = Add(document, Line(40, 0, 40, 100));
            Lock(document, "REF", locked);
            CadCommandSession session = Session(document);

            Run(session, "EXTRIM", Enter);
            Assert.False(session.IsRunning);

            Run(session, "EXTRIM", P(70, 50), P(70, 10));

            Near(new GeoPoint3(20, 50, 0), free.StartPoint, 1E-9);
            Near(new GeoPoint3(40, 0, 0), locked.StartPoint, 1E-9);
        }

        [Theory]
        [InlineData(3005, 3015, 6000)]
        [InlineData(30050, 30150, 60000)]
        public void Extrim_SeesASmallNotchInALargeOutline(double from, double to, double width)
        {
            CadDocument document = Blank();
            Add(document, Outline(true, 0, 0, from, 0, from, 5, to, 5, to, 0, width, 0, width, 4000, 0, 4000));
            Add(document, Line(from - 5, 2, to + 5, 2));

            Run(Session(document), "EXTRIM", P(0, 2000), P(50, 2000));

            Assert.Equal(new[] { FormattableString.Invariant($"{from},2 {to},2") }, AllEnds(document));
        }

        // A slot with a half circle of radius 10 bulging 10 down from (100, 0) to (120, 0).
        [Fact]
        public void Extrim_FollowsAnArcOfTheOutlineExactly()
        {
            CadDocument document = Blank();
            DxfPolyline edge = Outline(true, 0, 0, 100, 0, 120, 0, 60000, 0, 60000, 40000, 0, 40000);
            edge.SetBulgeAt(1, 1.0);
            Add(document, edge);
            Add(document, Line(90, -5, 130, -5));

            Run(Session(document), "EXTRIM", P(0, 2000), P(-50, 2000));

            double half = Math.Round(Math.Sqrt(100 - 25), 3);
            Assert.Equal(new[] { FormattableString.Invariant($"{110 - half},-5 {110 + half},-5") }, AllEnds(document));
        }

        // AutoCAD 2021: a line y = 20 touching the tip (50, 20) of a notch is cut at the two sides of the outline only.
        [Fact]
        public void Extrim_DoesNotSplitWhereACurveOnlyTouchesTheEdge()
        {
            CadDocument document = Blank();
            Add(document, Outline(true, 0, 0, 100, 0, 100, 50, 60, 50, 50, 20, 40, 50, 0, 50));
            Add(document, Line(-20, 20, 120, 20));

            Run(Session(document), "EXTRIM", P(0, 25), P(-30, 25));

            Assert.Equal(new[] { "0,20 100,20" }, AllEnds(document));
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(Math.PI / 2)]
        public void Extrim_CutsByTheTurnedFrameOfAText(double rotation)
        {
            CadDocument document = Metric();
            DxfDBText words = Add(document, Text("WORDS", 100, 100, rotation));
            double c = Math.Cos(rotation);
            double s = Math.Sin(rotation);
            // A line along the letters, 2 above their baseline, from 50 before the text to 100 after its start.
            DxfLine line = Add(
                document,
                Line(100 - 50 * c - 2 * s, 100 - 50 * s + 2 * c, 100 + 100 * c - 2 * s, 100 + 100 * s + 2 * c)
            );
            CadCommandSession session = Session(document);

            Run(session, "EXTRIM", new[] { words.Handle });
            Assert.Equal("Specify the side to trim on:", session.PromptText);
            Run(session, P(500, 500));

            DxfLine kept = Assert.Single(Lines(document));
            Assert.InRange(kept.Length, 10.0, 30.0);
        }

        private static void Trim(CadDocument document, DxfEntity edge, GeoPoint2 side)
        {
            CadCommandSession session = Session(document);
            Run(session, "EXTRIM", new[] { edge.Handle });
            Run(session, side);
        }

        // A U open upwards, 10 by 10, the line y = 5 across it: the piece between the legs is as far from three sides.
        [Theory]
        [InlineData(false, 0.0, 4.0)]
        [InlineData(true, 0.0, 4.0)]
        [InlineData(false, 0.5, 4.0)]
        [InlineData(true, 0.5, 4.0)]
        [InlineData(false, 0.0, -4.0)]
        [InlineData(true, 0.0, -4.0)]
        [InlineData(false, 0.5, -4.0)]
        [InlineData(true, 0.5, -4.0)]
        public void Extrim_TrimsOneSideOfAnOpenU(bool reversed, double bulge, double x)
        {
            CadDocument document = Blank();
            DxfPolyline edge = reversed
                ? Outline(false, 10, 10, 10, 0, 0, 0, 0, 10)
                : Outline(false, 0, 10, 0, 0, 10, 0, 10, 10);
            edge.SetBulgeAt(1, reversed ? -bulge : bulge);
            Add(document, edge);
            Add(document, Line(-5, 5, 15, 5));

            Trim(document, edge, P(x, 5));

            Assert.Equal(x > 0 ? new[] { "-5,5 0,5", "10,5 15,5" } : new[] { "0,5 10,5" }, AllEnds(document));
        }

        // An arc of 300 degrees of radius 10, the line x = 0 through its centre, which is as far from all of it.
        [Theory]
        [InlineData(5.0, 0.0)]
        [InlineData(5.0, 2.0)]
        [InlineData(15.0, 0.0)]
        public void Extrim_TrimsOneSideOfAnArc(double sideY, double x)
        {
            CadDocument document = Blank();
            var edge = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0.3, 0.3 + 300 * Math.PI / 180);
            Add(document, edge);
            Add(document, Line(x, -20, x, 20));

            Trim(document, edge, P(0, sideY));

            double y = Math.Round(Math.Sqrt(100 - x * x), 3);
            string[] expected =
                sideY < 10
                    ? new[]
                    {
                        FormattableString.Invariant($"{x},-20 {x},{-y}"),
                        FormattableString.Invariant($"{x},{y} {x},20"),
                    }
                    : new[] { FormattableString.Invariant($"{x},{-y} {x},{y}") };
            Assert.Equal(expected.OrderBy(s => s, StringComparer.Ordinal).ToArray(), AllEnds(document));
        }

        // A spline drawn as a U, in both directions: the line y = 5 is cut into the middle and the two ends.
        [Theory]
        [InlineData(false, 5.0, 2)]
        [InlineData(true, 5.0, 2)]
        [InlineData(false, -4.0, 1)]
        [InlineData(true, -4.0, 1)]
        public void Extrim_TrimsOneSideOfAnOpenSpline(bool reversed, double x, int left)
        {
            CadDocument document = Metric();
            var points = new[]
            {
                new GeoPoint3(0, 20, 0),
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(10, 0, 0),
                new GeoPoint3(10, 20, 0),
            };

            if (reversed)
            {
                Array.Reverse(points);
            }

            var spline = new DxfSpline { FitData = new DxfFitData(points, 3, 0.0) };
            Add(document, spline);
            Add(document, Line(-5, 5, 15, 5));

            Trim(document, spline, P(x, 5));

            Assert.Equal(left, Lines(document).Count);
        }

        [Fact]
        public void Extrim_RefusesAnEdgeOfNoLength()
        {
            CadDocument document = Blank();
            DxfLine edge = Add(document, Line(5, 5, 5, 5));
            CadCommandSession session = Session(document);

            Run(session, "EXTRIM", new[] { edge.Handle });

            Assert.Contains("The cutting edge has no length.", session.History);
            Assert.False(session.IsRunning);
        }
    }

    /// <summary>EXTRIM by an edge of 5 000 vertices, timed: only the sides near each curve are asked.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class ExtrimSpeedTests
    {
        [Theory]
        [InlineData(false, 4000)]
        [InlineData(true, 1000)]
        [Trait("Category", "Timing")]
        public void Extrim_ByAnEdgeOfFiveThousandVertices(bool closed, int lines)
        {
            CadDocument document = Blank();
            var edge = new DxfPolyline { Closed = closed };

            for (int i = 0; i < 5000; i++)
            {
                double a = 2 * Math.PI * i / 5000;
                GeoPoint2 at = closed
                    ? new GeoPoint2(20000 * Math.Cos(a), 20000 * Math.Sin(a))
                    : new GeoPoint2(40000.0 * i / 4999, i % 2);
                edge.AddVertexAt(i, at, 0.0, 0.0, 0.0);
            }

            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, edge);

                for (int i = 0; i < lines; i++)
                {
                    double a = 2 * Math.PI * (i + 0.3) / lines;
                    s.Append(
                        document.ModelSpace,
                        closed
                            ? new DxfLine(
                                new GeoPoint3(19990 * Math.Cos(a), 19990 * Math.Sin(a), 0),
                                new GeoPoint3(20010 * Math.Cos(a), 20010 * Math.Sin(a), 0)
                            )
                            : new DxfLine(new GeoPoint3(10 * i + 5, -10, 0), new GeoPoint3(10 * i + 5, 10, 0))
                    );
                }
            });
            CadCommandSession session = Session(document);
            var clock = Stopwatch.StartNew();

            Run(session, "EXTRIM", new[] { edge.Handle });
            Run(session, closed ? P(0, 0) : P(5, 100));

            long took = clock.ElapsedMilliseconds;
            Assert.All(All<DxfLine>(document.ModelSpace), l =>
                Assert.True(l.Length < (closed ? 11 : 11.5), l.Length.ToString())
            );
            // 1.1 s on a free machine; one of every side by every line takes over 20.
            Assert.True(took < 6000, took + " ms");
        }
    }
}
