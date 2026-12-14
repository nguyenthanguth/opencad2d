using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Where the dashes of a linetype fall on a line, an arc, a circle, an ellipse and a polyline, as AutoCAD 2021 draws them
    /// (PDF plots of accoreconsole, DWG To PDF, 1:1, read for the end of every dash): not from the start of the line but laid
    /// out so that the first dash and the last are alike. DASHED is a dash of 12.7 and a gap of 6.35, CENTER 31.75, 6.35, 6.35,
    /// 6.35, HIDDEN 6.35 and 3.175, GAS_LINE 12.7, 5.08 (GAS) and 6.35, all at LTSCALE 1 in millimetres. The numbers of each test
    /// are those of the plot, to 0.05 (the dashes of a plot lie 0.01 to 0.04 inside the pattern worked out, and a line plotted is 0.02
    /// short at its end; a curve is taken in chords).
    /// </summary>
    public class Par2DashPlacementTests
    {
        private const double Near = 0.05;

        private static readonly Tolerance Tol = Tolerance.Default;

        internal static CadDocument Document(double ltscale = 1.0, params string[] linetypes)
        {
            CadDocument document = Blank();
            document.Database.Measurement = DxfMeasurementValue.Metric;
            document.Database.Ltscale = ltscale;
            CadLinetypes.Load(
                document,
                CadLinetypeFile.BuiltIn.Where(l => linetypes.Contains(l.Name)),
                CadLinetypeFile.BuiltInName
            );
            return document;
        }

        internal static DisplayList2 Drawn(DxfEntity entity, string linetype = "DASHED", double ltscale = 1.0)
        {
            CadDocument document = Document(ltscale, linetype);
            entity.Linetype = linetype;
            document.Database.ModelSpace.AppendEntity(entity);
            return new DisplayBuilder(document.Database, document).Build(document.Database.ModelSpace, true);
        }

        internal static DxfLine Line(double x0, double y0, double x1, double y1) =>
            new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y1, 0));

        internal static DxfPolyline Polyline(bool closed, bool plinegen, double[] xy, double[] bulges = null)
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < xy.Length / 2; i++)
            {
                polyline.AddVertexAt(
                    i,
                    new GeoPoint2(xy[2 * i], xy[2 * i + 1]),
                    bulges == null ? 0.0 : bulges[i],
                    0.0,
                    0.0
                );
            }

            polyline.Closed = closed;
            polyline.Plinegen = plinegen;
            return polyline;
        }

        internal static double LengthOf(DisplayItem2 item)
        {
            if (item is DisplayArc2 arc)
            {
                return Math.Abs(arc.Sweep) * arc.Radius;
            }

            var chain = (DisplayPolyline2)item;
            double sum = 0.0;
            int count = chain.Count;

            for (int i = 0; i + 1 < count; i++)
            {
                sum += Math.Sqrt(
                    Math.Pow(chain.VertexX(i + 1) - chain.VertexX(i), 2)
                        + Math.Pow(chain.VertexY(i + 1) - chain.VertexY(i), 2)
                );
            }

            if (chain.Closed)
            {
                sum += Math.Sqrt(
                    Math.Pow(chain.VertexX(0) - chain.VertexX(count - 1), 2)
                        + Math.Pow(chain.VertexY(0) - chain.VertexY(count - 1), 2)
                );
            }

            return sum;
        }

        /// <summary>The stretches along an item, from its start, that are drawn: its dashes from the phase of its pattern, and the ends drawn on.</summary>
        internal static List<(double From, double To)> RunsOf(DisplayItem2 item)
        {
            double length = LengthOf(item);
            DisplayStyle style = item.Style;
            var runs = new List<(double From, double To)>();

            if (style.Dashes == null)
            {
                runs.Add((0.0, length));
                return runs;
            }

            double[] dashes = style.Dashes;
            double at = -style.DashPhase;
            int k = 0;

            while (at < length)
            {
                double next = at + dashes[k % dashes.Length];

                if (k % 2 == 0 && next > at)
                {
                    runs.Add((Math.Max(at, 0.0), Math.Min(next, length)));
                }

                at = next;
                k++;
            }

            if (style.DashExtendStart > 0.0)
            {
                runs.Add((0.0, Math.Min(style.DashExtendStart, length)));
            }

            if (style.DashExtendEnd > 0.0)
            {
                runs.Add((Math.Max(0.0, length - style.DashExtendEnd), length));
            }

            runs.Sort((a, b) => a.From.CompareTo(b.From));
            var merged = new List<(double From, double To)>();

            foreach ((double from, double to) in runs)
            {
                if (to <= from + 1E-6)
                {
                    continue;
                }

                if (merged.Count > 0 && from <= merged[merged.Count - 1].To + 1E-9)
                {
                    merged[merged.Count - 1] = (
                        merged[merged.Count - 1].From,
                        Math.Max(merged[merged.Count - 1].To, to)
                    );
                }
                else
                {
                    merged.Add((from, to));
                }
            }

            return merged;
        }

        /// <summary>The drawn stretches of a list's items one after the other, as along the entity from its start.</summary>
        internal static List<(double From, double To)> RunsAlong(DisplayList2 list)
        {
            var all = new List<(double From, double To)>();
            double before = 0.0;

            foreach (DisplayItem2 item in list.Items.Where(i => i is DisplayPolyline2 || i is DisplayArc2))
            {
                foreach ((double from, double to) in RunsOf(item))
                {
                    if (all.Count > 0 && from + before <= all[all.Count - 1].To + 0.01)
                    {
                        all[all.Count - 1] = (all[all.Count - 1].From, to + before);
                    }
                    else
                    {
                        all.Add((from + before, to + before));
                    }
                }

                before += LengthOf(item);
            }

            return all;
        }

        private static (double From, double To)[] Parse(string runs) =>
            runs.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(r => r.Split('-'))
                .Select(p =>
                    (double.Parse(p[0], CultureInfo.InvariantCulture), double.Parse(p[1], CultureInfo.InvariantCulture))
                )
                .ToArray();

        private static void AssertRuns(
            string expected,
            IReadOnlyList<(double From, double To)> actual,
            double near = Near
        )
        {
            (double From, double To)[] want = Parse(expected);
            string got = string.Join(
                " ",
                actual.Select(r =>
                    r.From.ToString("0.00", CultureInfo.InvariantCulture)
                    + "-"
                    + r.To.ToString("0.00", CultureInfo.InvariantCulture)
                )
            );
            Assert.True(want.Length == actual.Count, "expected " + expected + " but got " + got);

            for (int i = 0; i < want.Length; i++)
            {
                Assert.True(
                    Math.Abs(want[i].From - actual[i].From) <= near && Math.Abs(want[i].To - actual[i].To) <= near,
                    "expected " + expected + " but got " + got
                );
            }
        }

        [Fact]
        public void ADashedLineOneHundredLong_StartsItsPatternSoThatItsFirstDashAndItsLastAreAlike()
        {
            // 100 is five patterns of 19.05 and 4.75: the pattern starts (4.75 - 12.7) / 2 = 3.975 before the line.
            DisplayList2 list = Drawn(Line(0, 0, 100, 0));

            AssertRuns("0-8.71 15.06-27.76 34.11-46.81 53.16-65.86 72.21-84.91 91.26-100", RunsAlong(list));
        }

        [Fact]
        public void ADashedLineSixtyLong_HasAShortDashAtEachEnd()
        {
            AssertRuns("0-7.74 14.09-26.79 33.14-45.84 52.19-60", RunsAlong(Drawn(Line(0, 0, 60, 0))));
        }

        [Fact]
        public void ADashedLineOneHundredAndFiftyLong_HasItsFirstDashAndItsLastMadeLonger()
        {
            // 150 is seven patterns and 16.65: the pattern starts 1.975 after the line, and AutoCAD draws that stretch on, so
            // the first dash runs 0 to 14.675 and the last the same from the other end.
            DisplayList2 list = Drawn(Line(0, 0, 150, 0));

            AssertRuns(
                "0-14.64 20.99-33.69 40.04-52.74 59.09-71.79 78.14-90.84 97.19-109.89 116.24-128.94 135.29-150",
                RunsAlong(list)
            );
        }

        [Fact]
        public void ALineThatRunsUp_IsLaidOutAlongItsOwnLength()
        {
            AssertRuns(
                "0-8.71 15.06-27.76 34.11-46.81 53.16-65.86 72.21-84.91 91.26-100",
                RunsAlong(Drawn(Line(5, 5, 5, 105)))
            );
        }

        [Fact]
        public void ACenterLineTwoHundredLong_StartsWithALongDashMadeLonger()
        {
            // 200 is three patterns of 50.8 and 47.6: the pattern starts (47.6 - 31.75) / 2 = 7.925 after the line, drawn on.
            AssertRuns(
                "0-39.66 46.01-52.36 58.71-90.46 96.81-103.16 109.51-141.26 147.61-153.96 160.31-200",
                RunsAlong(Drawn(Line(0, 0, 200, 0), "CENTER"))
            );
        }

        [Fact]
        public void ACenterLineOneHundredAndTwentyLong_StartsWithAShortenedLongDash()
        {
            AssertRuns(
                "0-25.05 31.40-37.75 44.10-75.85 82.20-88.55 94.90-120",
                RunsAlong(Drawn(Line(0, 0, 120, 0), "CENTER"))
            );
        }

        [Fact]
        public void AHiddenLineFortyLong_IsLaidOutByItsOwnPattern()
        {
            AssertRuns(
                "0-4.10 7.27-13.62 16.80-23.15 26.32-32.67 35.85-40",
                RunsAlong(Drawn(Line(0, 0, 40, 0), "HIDDEN"))
            );
        }

        [Fact]
        public void ALineAtTwiceTheLinetypeScale_IsLaidOutByTheScaledPattern()
        {
            // DASHED at LTSCALE 2 is 25.4 and 12.7, a pattern of 38.1: 100 is two of them and 23.8.
            AssertRuns("0-24.59 37.29-62.69 75.39-100", RunsAlong(Drawn(Line(0, 0, 100, 0), "DASHED", 2.0)));
        }

        [Fact]
        public void ALineShorterThanOnePattern_IsDrawnContinuous()
        {
            // The pattern is 19.05: 15 is drawn whole, and so is 19.0; 19.1 has two dashes.
            Assert.Null(Assert.Single(Drawn(Line(0, 0, 15, 0)).Items).Style.Dashes);
            Assert.Null(Assert.Single(Drawn(Line(0, 0, 19.0, 0)).Items).Style.Dashes);
            AssertRuns("0-6.34 12.69-19.1", RunsAlong(Drawn(Line(0, 0, 19.1, 0))));
        }

        [Fact]
        public void ALineJustTheLengthOfOnePattern_HasADashAtEachEnd()
        {
            // 19.05 is one pattern and none over: the pattern starts 6.35 before the line.
            AssertRuns("0-6.35 12.7-19.05", RunsAlong(Drawn(Line(0, 0, 19.05, 0))));
        }

        [Fact]
        public void AGasLineOneHundredLong_HasItsDashesAndItsGasTextsWhereAutoCadSetsThem()
        {
            DisplayList2 list = Drawn(Line(0, 0, 100, 0), "GAS_LINE");

            AssertRuns("0-8.08 19.51-32.21 43.64-56.34 67.77-80.47 91.90-100", RunsAlong(list));

            DisplayText2[] texts = list.Items.OfType<DisplayText2>().OrderBy(t => t.X).ToArray();
            Assert.Equal(4, texts.Length);
            Assert.Equal(new[] { 10.62, 34.75, 58.88, 83.01 }, texts.Select(t => t.X).ToArray(), new Near01());
        }

        [Fact]
        public void AGasLineTwentyLong_IsContinuousWithNoText()
        {
            DisplayList2 list = Drawn(Line(0, 0, 20, 0), "GAS_LINE");

            Assert.Null(Assert.Single(list.Items, i => !(i is DisplayText2)).Style.Dashes);
            Assert.Empty(list.Items.OfType<DisplayText2>());
        }

        [Fact]
        public void AnArc_IsLaidOutAlongItsLengthAsALineIs()
        {
            // Radius 30 from 100 to 220 degrees, 62.83 long: dashes 12.7 long but for a stretch cut off each end.
            var arc = new DxfArc(new GeoPoint3(50, 50, 0), 30.0, 100.0 * Math.PI / 180.0, 220.0 * Math.PI / 180.0);

            AssertRuns("0-9.21 15.57-28.31 34.63-47.34 53.66-62.83", RunsAlong(Drawn(arc)), 0.08);
        }

        [Fact]
        public void AnArcOneHundredAndFortySixLong_HasItsEndDashesMadeLonger()
        {
            var arc = new DxfArc(new GeoPoint3(150, 50, 0), 40.0, 120.0 * Math.PI / 180.0, 330.0 * Math.PI / 180.0);

            AssertRuns(
                "0-13.03 19.37-32.06 38.42-51.11 57.44-70.12 76.47-89.17 95.53-108.23 114.59-127.27 133.61-146.61",
                RunsAlong(Drawn(arc)),
                0.08
            );
        }

        [Fact]
        public void AHalfCircleInCenter_IsLaidOutAlongItsLength()
        {
            var arc = new DxfArc(new GeoPoint3(270, 50, 0), 40.0, 0.0, Math.PI);

            AssertRuns(
                "0-27.90 34.26-40.64 46.99-78.76 85.10-91.46 97.82-125.66",
                RunsAlong(Drawn(arc, "CENTER")),
                0.08
            );
        }

        [Fact]
        public void AnArcShorterThanOnePattern_IsDrawnContinuous()
        {
            var arc = new DxfArc(new GeoPoint3(350, 50, 0), 20.0, 0.0, 40.0 * Math.PI / 180.0);

            Assert.Null(Assert.Single(Drawn(arc).Items).Style.Dashes);
        }

        [Fact]
        public void ACircleOfRadiusTwenty_GoesRoundSevenPatternsStartingAtItsAngleZero()
        {
            // 125.66 round is 6.6 patterns of 19.05, taken as 7: each is 17.95 long, its dash 11.97 and its gap 5.98.
            DisplayList2 list = Drawn(new DxfCircle(new GeoPoint3(60, 150, 0), new GeoVector3(0, 0, 1), 20.0));

            AssertRuns(
                "0-11.97 17.95-29.92 35.90-47.87 53.86-65.83 71.81-83.78 89.76-101.73 107.71-119.68",
                RunsOf(Assert.Single(list.Items)),
                0.1
            );
        }

        [Fact]
        public void ACircleOfRadiusTen_GoesRoundThreePatterns()
        {
            DisplayList2 list = Drawn(new DxfCircle(new GeoPoint3(130, 150, 0), new GeoVector3(0, 0, 1), 10.0));

            AssertRuns("0-13.96 20.94-34.90 41.89-55.85", RunsOf(Assert.Single(list.Items)), 0.1);
        }

        [Fact]
        public void ACircleThatIsOnePatternAround_GoesRoundTwice()
        {
            // The number of patterns is at least 2, and is the length over the pattern rounded: 19.05 round is 2 of 9.525.
            double radius = 19.05 / (2.0 * Math.PI);
            DisplayList2 list = Drawn(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), radius));

            AssertRuns("0-6.35 9.525-15.875", RunsOf(Assert.Single(list.Items)), 0.05);
        }

        [Fact]
        public void ACircleTwoAndAHalfPatternsAround_IsRoundedToTwoOrThreeByWhichSideOfTheHalfItIsOn()
        {
            double Radius(double patterns) => patterns * 19.05 / (2.0 * Math.PI);
            int Dashes(double patterns) =>
                RunsOf(
                    Assert.Single(
                        Drawn(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), Radius(patterns))).Items
                    )
                ).Count;

            Assert.Equal(2, Dashes(2.49));
            Assert.Equal(3, Dashes(2.51));
            Assert.Equal(2, Dashes(1.7));
            Assert.Equal(3, Dashes(3.45));
            Assert.Equal(4, Dashes(3.55));
        }

        [Fact]
        public void ACircleShorterThanOnePattern_IsDrawnContinuous()
        {
            // Radius 3 is 18.85 round, 0.99 of the pattern.
            DisplayList2 list = Drawn(new DxfCircle(new GeoPoint3(175, 150, 0), new GeoVector3(0, 0, 1), 3.0));

            Assert.Null(Assert.Single(list.Items).Style.Dashes);
        }

        [Fact]
        public void ACenterCircle_HasItsPatternSqueezedToGoRoundWholeTimes()
        {
            // Radius 25 is 157.08 round, 3.09 patterns of 50.8: 3 of 52.36, whose long dash is 32.72.
            DisplayList2 list = Drawn(
                new DxfCircle(new GeoPoint3(350, 150, 0), new GeoVector3(0, 0, 1), 25.0),
                "CENTER"
            );

            AssertRuns(
                "0-32.74 39.30-45.87 52.41-85.14 91.66-98.19 104.76-137.44 143.96-150.54",
                RunsOf(Assert.Single(list.Items)),
                0.1
            );
        }

        [Fact]
        public void AnEllipse_GoesRoundWholeTimesAndAHalfEllipseIsLaidOutAsAnArc()
        {
            var whole = new DxfEllipse(
                new GeoPoint3(220, 240, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(30, 0, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            DisplayPolyline2 chain = Assert.IsType<DisplayPolyline2>(Assert.Single(Drawn(whole).Items));

            // 145.33 round is 7.63 patterns, taken as 8: each 18.17 long with a dash of 12.11, from the start.
            AssertRuns(
                "0-12.11 18.19-30.30 36.37-48.49 54.54-66.66 72.72-84.77 90.81-102.90 108.96-121.07 127.11-139.22",
                RunsOf(chain),
                0.1
            );

            var half = new DxfEllipse(
                new GeoPoint3(330, 240, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(40, 0, 0),
                0.5,
                0.0,
                Math.PI
            );
            AssertRuns(
                "0-7.13 13.53-26.21 32.58-45.28 51.63-64.37 70.73-83.41 89.79-96.88",
                RunsAlong(Drawn(half)),
                0.1
            );
        }

        [Fact]
        public void AnOpenPolylineWithPlinegenOff_StartsThePatternAtEachSegment()
        {
            // Segments of 70, 50 and 70: each is laid out alone, 70 as 0-12.76 19.11-31.81 38.16-50.86 57.21-70 and 50 as 0-12.3 18.65-31.35 37.7-50.
            DisplayList2 list = Drawn(Polyline(false, false, new double[] { 0, 0, 70, 0, 70, 50, 0, 50 }));
            DisplayItem2[] items = list.Items.ToArray();

            Assert.Equal(3, items.Length);
            AssertRuns("0-12.76 19.11-31.81 38.16-50.86 57.21-70", RunsOf(items[0]));
            AssertRuns("0-12.27 18.62-31.32 37.67-50", RunsOf(items[1]));
            AssertRuns("0-12.76 19.11-31.81 38.16-50.86 57.21-70", RunsOf(items[2]));
        }

        [Fact]
        public void AClosedPolylineWithPlinegenOff_StartsThePatternAtEachSegmentAndTheClosingOneToo()
        {
            DisplayList2 list = Drawn(Polyline(true, false, new double[] { 0, 0, 70, 0, 70, 50, 0, 50 }));
            DisplayItem2[] items = list.Items.ToArray();

            Assert.Equal(4, items.Length);
            AssertRuns("0-12.76 19.11-31.81 38.16-50.86 57.21-70", RunsOf(items[0]));
            AssertRuns("0-12.27 18.62-31.32 37.67-50", RunsOf(items[1]));
            AssertRuns("0-12.76 19.11-31.81 38.16-50.86 57.21-70", RunsOf(items[2]));
            AssertRuns("0-12.27 18.62-31.32 37.67-50", RunsOf(items[3]));
        }

        [Fact]
        public void APolylineWithPlinegenOffWhoseSegmentsAreShorterThanThePattern_IsDrawnContinuous()
        {
            DisplayList2 list = Drawn(Polyline(true, false, new double[] { 0, 0, 15, 0, 15, 15, 0, 15 }));

            Assert.All(list.Items, item => Assert.Null(item.Style.Dashes));
        }

        [Fact]
        public void AnOpenPolylineWithPlinegenOn_IsLaidOutAsOneLineThroughItsCornersAndArcs()
        {
            // 60, an arc of 46.36 (bulge 0.5 on 40) and 60: 166.36 long, laid out as a line of that length is, the dashes going on over the corners.
            DisplayList2 list = Drawn(
                Polyline(false, true, new double[] { 0, 0, 60, 0, 60, 40, 0, 40 }, new[] { 0.0, 0.5, 0.0, 0.0 })
            );

            AssertRuns(
                "0-13.32 19.67-32.37 38.72-51.42 57.77-70.47 76.78-89.51 95.89-108.64 114.99-127.69 134.04-146.74 153.09-166.36",
                RunsAlong(list),
                0.08
            );
        }

        [Fact]
        public void AClosedPolylineWithPlinegenOn_GoesRoundWholeTimesFromItsSecondVertex()
        {
            // 70 by 50 is 240 round: 12.6 patterns, taken as 13 of 18.46, the first dash starting at the end of the first segment (70).
            DisplayList2 list = Drawn(Polyline(true, true, new double[] { 0, 0, 70, 0, 70, 50, 0, 50 }));

            AssertRuns(
                "0-8.45 14.59-26.91 33.04-45.36 51.50-63.82 69.96-82.27 88.45-100.72 106.91-119.22 125.42-137.74 143.87-156.19 162.33-174.65 180.79-193.10 199.24-211.56 217.70-230.02 236.16-240",
                RunsOf(Assert.Single(list.Items)),
                0.06
            );
        }

        [Fact]
        public void AClosedPolylineWithAnArcAndPlinegenOn_GoesRoundWholeTimesFromTheEndOfItsFirstSegment()
        {
            // 60, an arc of 46.36, 60 and 40: 206.36 round, 10.8 patterns, taken as 11 of 18.76, the first dash starting at 60.
            DisplayList2 list = Drawn(
                Polyline(true, true, new double[] { 0, 0, 60, 0, 60, 40, 0, 40 }, new[] { 0.0, 0.5, 0.0, 0.0 })
            );

            AssertRuns(
                "3.71-16.20 22.46-34.99 41.21-53.75 59.97-72.45 78.72-91.27 97.51-110.08 116.30-128.83 135.10-147.59 153.85-166.38 172.60-185.13 191.39-203.88",
                RunsAlong(list),
                0.1
            );
        }

        [Fact]
        public void AClosedPolylineWithPlinegenOn_StartsAtItsSecondVertexWhicheverCornerThatIs()
        {
            // 30 by 20, 100 round: 5 patterns of 20. From (30, 0) the second vertex is at 20 along; from (0, 0) it is at 30.
            DisplayList2 second20 = Drawn(Polyline(true, true, new double[] { 30, 0, 30, 20, 0, 20, 0, 0 }));
            DisplayList2 second30 = Drawn(Polyline(true, true, new double[] { 0, 0, 30, 0, 30, 20, 0, 20 }));

            AssertRuns(
                "0-13.30 19.95-33.35 40.04-53.39 60.04-73.31 79.96-93.29",
                RunsOf(Assert.Single(second20.Items)),
                0.1
            );
            AssertRuns(
                "0-3.33 9.97-23.31 30.00-43.30 49.95-63.34 70.03-83.39 90-100",
                RunsOf(Assert.Single(second30.Items)),
                0.1
            );
        }

        [Fact]
        public void LinesOfTheSameLength_ShareTheirStyleAndLinesOfAnotherLengthDoNot()
        {
            CadDocument document = Document(1.0, "DASHED");

            for (int i = 0; i < 3; i++)
            {
                DxfLine line = Line(0, i * 10, 100, i * 10);
                line.Linetype = "DASHED";
                document.Database.ModelSpace.AppendEntity(line);
            }

            DxfLine other = Line(0, 50, 150, 50);
            other.Linetype = "DASHED";
            document.Database.ModelSpace.AppendEntity(other);
            DisplayList2 list = new DisplayBuilder(document.Database, document).Build(
                document.Database.ModelSpace,
                true
            );

            Assert.Same(list.Items[1].Style, list.Items[2].Style);
            Assert.NotSame(list.Items[1].Style, list.Items[3].Style);
            Assert.Equal(list.Items[0].Style.DashPhase, list.Items[1].Style.DashPhase);
        }

        [Fact]
        public void ADashedLineOnAPlot_StartsItsDashesWhereTheDisplayDoes()
        {
            CadDocument document = Document(1.0, "DASHED");
            DxfLine line = Line(0, 0, 100, 0);
            line.Linetype = "DASHED";
            document.Database.ModelSpace.AppendEntity(line);
            CadVectorPicture picture = CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty);

            string svg = Encoding.UTF8.GetString(CadSvgWriter.Write(picture));

            // 3.975, the phase kept to 1/4096 of the pattern (0.0046).
            Match offset = Regex.Match(svg, "stroke-dashoffset=\"([0-9.]+)\"");
            Assert.True(offset.Success, svg);
            Assert.InRange(
                double.Parse(offset.Groups[1].Value, CultureInfo.InvariantCulture),
                3.975 - 0.003,
                3.975 + 0.003
            );
        }

        [Fact]
        public void ADashedLineWhoseEndsAreDrawnOn_HasThemAsLinesOfTheirOwnOnAPlot()
        {
            CadDocument document = Document(1.0, "DASHED");
            DxfLine line = Line(0, 0, 150, 0);
            line.Linetype = "DASHED";
            document.Database.ModelSpace.AppendEntity(line);
            CadVectorPicture picture = CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty);

            CadVectorStroke[] strokes = picture.Items.OfType<CadVectorStroke>().ToArray();
            CadVectorStroke[] solid = strokes.Where(s => s.Dashes == null).OrderBy(s => s.Xy[0]).ToArray();

            Assert.Equal(3, strokes.Length);
            Assert.Equal(2, solid.Length);
            Assert.Equal(0.0, solid[0].Xy[0], 6);
            Assert.InRange(solid[0].Xy[2], 1.975 - 0.003, 1.975 + 0.003);
            Assert.InRange(solid[1].Xy[0], 148.025 - 0.012, 148.025 + 0.003);
            Assert.Equal(150.0, solid[1].Xy[2], 6);
        }

        [Fact]
        public void AGasLineRectangleWithPlinegenOn_HasOneGasForEachPatternAroundIt()
        {
            // 140 round is 5.8 patterns of 24.13, taken as 6 (of 23.33): GAS six times, as the pattern goes round the corners.
            DisplayList2 list = Drawn(Polyline(true, true, new double[] { 0, 0, 40, 0, 40, 30, 0, 30 }), "GAS_LINE");

            Assert.Equal(6, list.Items.OfType<DisplayText2>().Count());
        }

        /// <summary>A model space of one red DASHED line, drawn 4 pixels to the millimetre from x = -5 to 155, and whether the pixel at each of the given places along it is inked.</summary>
        private static bool[] Inked(double x0, double x1, double[] at)
        {
            CadDocument document = Document(1.0, "DASHED");
            DxfLine line = Line(x0, 0, x1, 0);
            line.Linetype = "DASHED";
            line.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            document.Database.ModelSpace.AppendEntity(line);
            var bitmap = new SKBitmap(640, 40, SKColorType.Rgba8888, SKAlphaType.Premul);
            var view = new CadView(640, 40);
            view.ZoomTo(new DisplayBox(-5.0, -5.0, 155.0, 5.0), 0.0);

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.Render(
                    canvas,
                    document,
                    document.ModelSpace,
                    view,
                    new CanvasOptions { Background = 0x000000, Paper = 0x000000 }
                );
            }

            using (bitmap)
            {
                return at.Select(mm =>
                    {
                        double x = view.DrawingToScreen.X(mm, 0.0);
                        double y = view.DrawingToScreen.Y(mm, 0.0);

                        for (int dy = -2; dy <= 2; dy++)
                        {
                            SKColor c = bitmap.GetPixel((int)Math.Round(x), (int)Math.Round(y) + dy);

                            if (c.Red >= 64 && c.Green < 32 && c.Blue < 32)
                            {
                                return true;
                            }
                        }

                        return false;
                    })
                    .ToArray();
            }
        }

        [Fact]
        public void TheCanvasDrawsADashedLineWithItsEndDrawnOnAndItsDashesWhereTheyAreLaidOut()
        {
            // 150 long: drawn on 0 to 14.675 (the dash is 12.7 and 1.975 of gap drawn on), gap 14.675 to 21.025, dash to 33.725.
            bool[] ink = Inked(0, 150, new[] { 1.0, 10.0, 17.0, 25.0, 34.0, 148.0, 149.5 });

            Assert.Equal(new[] { true, true, false, true, false, true, true }, ink);
        }

        [Fact]
        public void TheCanvasDrawsADashedLineOneHundredLongWithItsFirstDashShort()
        {
            // 100 long: dashes 0 to 8.725, 15.075 to 27.775: the old pattern from the start would be inked at 10.
            bool[] ink = Inked(0, 100, new[] { 5.0, 10.0, 20.0, 30.0 });

            Assert.Equal(new[] { true, false, true, false }, ink);
        }

        /// <summary>
        /// A layout with one viewport 100 by 100 on the sheet that shows a model space of one red line in a linetype from x = 0 to 100
        /// along y = 0, at <paramref name="scale"/> (1 shows the model as it is; 2 shows half of it twice as big), PSLTSCALE 1: rendered
        /// 4 pixels to the millimetre. Gives the bitmap and the pixel row of the line.
        /// </summary>
        private static SKBitmap ThroughAViewport(string linetype, double scale, out int lineY)
        {
            CadDocument document = Document(1.0, linetype);
            document.Database.Psltscale = true;
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            DxfLine line = Line(0, 0, 100, 0);
            line.Linetype = linetype;
            line.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            var viewport = new DxfViewport();

            document.ApplyEdit("setup", null, s =>
            {
                s.Append(document.ModelSpace, line);

                if (!layout.Block.OfType<DxfViewport>().Any())
                {
                    s.Append(layout, new DxfViewport { Width = 297, Height = 210 });
                }

                viewport.SetDatabaseDefaults(s.Database);
                s.Append(layout, viewport);
                viewport.CenterPoint = new GeoPoint3(50, 50, 0);
                viewport.Width = 100;
                viewport.Height = 100;
                viewport.ViewCenter = new GeoPoint2(50, 0);
                viewport.ViewHeight = 100.0 / scale;
                viewport.On = true;
            });
            CadCommandSession session = Session(document);
            Run(session, "TILEMODE", "0");
            Run(session, "PSLTSCALE", "1");

            var bitmap = new SKBitmap(400, 400, SKColorType.Rgba8888, SKAlphaType.Premul);
            var view = new CadView(400, 400);
            view.ZoomTo(new DisplayBox(0.0, 0.0, 100.0, 100.0), 0.0);
            DisplayViewport2 drawn = Assert.Single(document.GetDisplay(layout).Items.OfType<DisplayViewport2>(), v =>
                v.Handle == viewport.Handle
            );
            lineY = (int)Math.Round(drawn.ModelToPaper.Then(view.DrawingToScreen).Y(50.0, 0.0));

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.Render(
                    canvas,
                    document,
                    layout,
                    view,
                    new CanvasOptions { Background = 0x000000, Paper = 0x000000 }
                );
            }

            return bitmap;
        }

        private static bool Red(SKColor c) => c.Red >= 64 && c.Green < 32 && c.Blue < 32;

        /// <summary>Whether the pixels of a column of the bitmap, <paramref name="from"/> to <paramref name="to"/> rows away from the line, hold any red.</summary>
        private static bool RedAt(SKBitmap bitmap, int x, int lineY, int from, int to)
        {
            for (int dy = from; dy <= to; dy++)
            {
                if (Red(bitmap.GetPixel(x, lineY + dy)) || Red(bitmap.GetPixel(x, lineY - dy)))
                {
                    return true;
                }
            }

            return false;
        }

        [Fact]
        public void AViewportThatDoesNotScaleThePattern_DrawsAPatternAsItWasLaidOut_AndItsGasTextsWhereTheyAreSet()
        {
            // At scale 1 with PSLTSCALE 1 the pattern is drawn as it is in model space: the 100 line has dashes 0 to 8.7 and 15.1 to
            // 27.8 and GAS in the gap at 10.6, where the pattern from the start would have a dash at 10 and none at 17.
            using (SKBitmap bitmap = ThroughAViewport("DASHED", 1.0, out int dashedY))
            {
                Assert.False(RedAt(bitmap, 40, dashedY, 0, 1), "x = 10");
                Assert.True(RedAt(bitmap, 68, dashedY, 0, 1), "x = 17");
            }

            using (SKBitmap bitmap = ThroughAViewport("GAS_LINE", 1.0, out int gasY))
            {
                int ink = 0;

                for (int x = 44; x < 56; x++)
                {
                    ink += RedAt(bitmap, x, gasY, 3, 5) ? 1 : 0;
                }

                Assert.True(ink >= 4, "GAS in the gap at x = 11 to 14, rows of ink " + ink);
            }
        }

        [Fact]
        public void AViewportThatScalesThePattern_LaysItOutAgain_AndSetsTheGasTextsAtItsPlaces()
        {
            // At scale 2 the pattern is half as long on the model (PSLTSCALE 1), 12.065: GAS_LINE 100 is eight patterns and 3.48, so the
            // pattern starts (3.48 - 6.35) / 2 = 1.43 before the line and the texts, which the list set for its own layout (at 10.63
            // ...), are set again at 8.89 - 1.43 - 1.27 = 6.19, 18.26 ...: those of the viewport are drawn, the others left out. (par3
            // has them pinned to the AutoCAD plot; here the ink above and below the line.)
            using (SKBitmap bitmap = ThroughAViewport("GAS_LINE", 2.0, out int lineY))
            {
                int ink = 0;

                for (int x = 0; x < 400; x++)
                {
                    ink += RedAt(bitmap, x, lineY, 3, 12) ? 1 : 0;
                }

                Assert.True(ink > 15, "columns of ink beside the line " + ink);
            }
        }

        [Fact]
        public void TheGasTextsOfALaidOutLine_AreToldFromOtherTexts_ThoseOfAShortLineDoNotExist()
        {
            DisplayList2 list = Drawn(Line(0, 0, 100, 0), "GAS_LINE");

            Assert.All(list.Items.OfType<DisplayText2>(), t => Assert.True(t.IsLinetypeText));
        }

        [Fact]
        public void APolylineOfWhichTheFirstItemIsShorterThanTheStretchDrawnOn_HasItGoOnIntoTheNextItem()
        {
            // An arc 1 long and 149 of line, PLINEGEN on: 150 long as a line is, so 1.975 drawn on at the start, more than the arc.
            DisplayList2 list = Drawn(
                Polyline(false, true, new double[] { 0, 0, 1, 0, 150, 0 }, new[] { 0.1, 0.0, 0.0 })
            );

            DisplayItem2[] items = list.Items.ToArray();
            Assert.IsType<DisplayArc2>(items[0]);
            List<(double From, double To)> runs = RunsAlong(list);

            Assert.True(
                runs.Count == 8,
                string.Join(" ", runs.Select(r => r.From.ToString("0.000") + "-" + r.To.ToString("0.000")))
            );
            Assert.Equal(0.0, runs[0].From, 6);
            Assert.InRange(runs[0].To, 14.64, 14.72);
            Assert.InRange(runs[7].To, 150.0, 150.01);
        }

        [Fact]
        public void AClosedPolylineWhoseFirstItemIsAChainOfSamples_StartsItsPatternAtItsSecondVertex()
        {
            // A block drawn 2 wide to 1 high keeps no arcs, only samples: the first side of 30 is 60 long, where the pattern starts.
            CadDocument document = Document(1.0, "DASHED");
            var block = new DxfBlockTableRecord { Name = "SKEW" };
            document.Database.BlockTable.Add(block);
            DxfPolyline ring = Polyline(
                true,
                true,
                new double[] { 0, 0, 30, 0, 30, 20, 0, 20 },
                new[] { 0.0, 0.0, 0.3, 0.0 }
            );
            ring.Linetype = "DASHED";
            block.AppendEntity(ring);
            document.Database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { ScaleFactors = new GeoVector3(2, 1, 1) }
            );
            DisplayList2 list = new DisplayBuilder(document.Database, document).Build(
                document.Database.ModelSpace,
                true
            );

            DisplayPolyline2 chain = Assert.IsType<DisplayPolyline2>(Assert.Single(list.Items));
            Assert.True(chain.IsSampled);
            List<(double From, double To)> runs = RunsOf(chain);

            Assert.Contains(runs, r => Math.Abs(r.From - 60.0) < 0.05);
        }

        [Fact]
        public void ASegmentOfNoLengthOfAPolylineWithPlinegenOff_IsLeftOut()
        {
            // 50 long, a segment of none, 50 long, and an arc: three items, not four (a plot makes a dot of a segment of no length).
            DisplayList2 list = Drawn(
                Polyline(
                    false,
                    false,
                    new double[] { 0, 0, 50, 0, 50, 1E-9, 50, 50, 0, 50 },
                    new[] { 0.0, 0.0, 0.0, 0.0, 0.0 }.Select((b, i) => i == 3 ? 0.3 : b).ToArray()
                )
            );

            Assert.Equal(3, list.Items.Count);
        }

        [Fact]
        public void TheItemsOfAnEntityThatThrew_DoNotGoOnToTheNextOne()
        {
            CadDocument document = Document(1.0, "DASHED");
            DxfLine line = Line(0, 0, 100, 0);
            line.Linetype = "DASHED";
            document.Database.ModelSpace.AppendEntity(line);
            var builder = new DisplayBuilder(document.Database, document);
            FieldInfo placing = typeof(DisplayBuilder).GetField(
                "_placing",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            var left = (List<DisplayItem2>)placing.GetValue(builder);

            // What an entity that threw while its items were kept apart leaves behind.
            left.Add(new DisplayPolyline2(new double[] { 500, 500, 600, 600 }, false, null, "x", "0"));
            DisplayList2 list = builder.Build(document.Database.ModelSpace, true);

            Assert.Equal(line.Handle, Assert.Single(list.Items).Handle);
        }

        [Fact]
        public void LinesOfNearlyTheSameLength_ShareTheirStyle_ByAPhaseKeptToAQuarterOfAThousandthOfAPattern()
        {
            CadDocument document = Document(1.0, "DASHED");

            for (int i = 0; i < 200; i++)
            {
                DxfLine line = Line(0, i * 10, 100 + i * 0.000001, i * 10);
                line.Linetype = "DASHED";
                document.Database.ModelSpace.AppendEntity(line);
            }

            DisplayList2 list = new DisplayBuilder(document.Database, document).Build(
                document.Database.ModelSpace,
                true
            );

            Assert.Single(list.Items.Skip(1).Select(i => i.Style).Distinct());
        }

        private sealed class Near01 : IEqualityComparer<double>
        {
            public bool Equals(double x, double y) => Math.Abs(x - y) <= 0.015;

            public int GetHashCode(double obj) => 0;
        }
    }
}
