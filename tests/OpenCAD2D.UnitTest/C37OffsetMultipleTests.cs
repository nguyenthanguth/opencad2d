using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// OFFSET Multiple as AutoCAD 2021 works it (measured with accoreconsole): each offset is of the object picked, as many
    /// distances from it as picks have gone to that side; a pick that makes nothing ends the object; with Erase the object goes
    /// when the next one is asked for. Every number is in millimetres.
    /// </summary>
    public sealed class C37OffsetMultipleTests
    {
        private static CadCommandSession Circle(out CadDocument document, out string handle)
        {
            document = Blank();
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 100.0);
            document.Database.ModelSpace.AppendEntity(circle);
            handle = circle.Handle;
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;
            return session;
        }

        private static double[] Radii(CadDocument document) =>
            All<DxfCircle>(document.ModelSpace).Select(c => Math.Round(c.Radius, 9)).OrderBy(r => r).ToArray();

        [Fact]
        public void PicksOnOneSideAndTheOther_AreCountedForEachSide()
        {
            CadCommandSession session = Circle(out CadDocument document, out string handle);

            // Out, out, in, out: 110, 120, 90, 130.
            Run(session, "OFFSET", "10", new[] { handle }, "M", P(0, 200), P(0, 200), P(0, 0), P(0, 200), "Exit");

            Assert.Equal(new[] { 90.0, 100.0, 110.0, 120.0, 130.0 }, Radii(document));
        }

        [Fact]
        public void APickBetweenTheObjectAndTheLastOffset_IsOutsideTheObject()
        {
            CadCommandSession session = Circle(out CadDocument document, out string handle);

            Run(session, "OFFSET", "10", new[] { handle }, "M", P(0, 200), P(0, 105), "Exit");

            Assert.Equal(new[] { 100.0, 110.0, 120.0 }, Radii(document));
        }

        [Fact]
        public void APickThatMakesNothing_EndsTheObject()
        {
            CadCommandSession session = Circle(out CadDocument document, out string handle);

            // 40 inside gives 60, then 20, then nothing: the command asks for the next object.
            Run(session, "OFFSET", "40", new[] { handle }, "M", P(0, 0), P(0, 0), P(0, 0));

            Assert.Contains("Cannot offset that object.", session.History);
            Assert.StartsWith("Select object to offset", session.Prompt.Message);
            Assert.Equal(new[] { 20.0, 60.0, 100.0 }, Radii(document));
        }

        [Fact]
        public void WithEraseOn_TheObjectGoesWhenTheNextOneIsAskedFor_AndUBringsItBack()
        {
            CadCommandSession session = Circle(out CadDocument document, out string handle);

            Run(session, "OFFSET", "Erase", "Yes", "10", new[] { handle }, "M", P(0, 200), P(0, 200), Enter);

            Assert.Equal(new[] { 110.0, 120.0 }, Radii(document));

            Run(session, "Undo", "Exit");

            Assert.Equal(new[] { 100.0, 110.0, 120.0 }, Radii(document));
        }

        [Fact]
        public void WithEraseOn_ExitLeavesTheObject()
        {
            CadCommandSession session = Circle(out CadDocument document, out string handle);

            Run(session, "OFFSET", "Erase", "Yes", "10", new[] { handle }, "M", P(0, 200), "Exit");

            Assert.Equal(new[] { 100.0, 110.0 }, Radii(document));
        }

        [Fact]
        public void TheSecondPickOfASplineThatSplits_OffsetsTheSplineTwiceTheDistance()
        {
            // A waisted closed spline: 12 inside it comes apart into two loops, and 24 inside is four curves.
            var points = new[]
            {
                new GeoPoint3(-100, 0, 0),
                new GeoPoint3(-50, -30, 0),
                new GeoPoint3(0, -8, 0),
                new GeoPoint3(50, -30, 0),
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(50, 30, 0),
                new GeoPoint3(0, 8, 0),
                new GeoPoint3(-50, 30, 0),
                new GeoPoint3(-100, 0, 0),
            };
            List<string> Made(params object[] after)
            {
                CadDocument document = Blank();
                var spline = new DxfSpline
                {
                    FitData = new DxfFitData(points.Take(8).ToArray(), 3, 0.0) { Periodic = true },
                };
                document.Database.ModelSpace.AppendEntity(spline);
                CadCommandSession session = Session(document);
                session.Tolerance = Tight;
                Run(
                    session,
                    new object[] { "OFFSET", after[0], new[] { spline.Handle } }
                        .Concat(after.Skip(1))
                        .ToArray()
                );
                return All<DxfSpline>(document.ModelSpace)
                    .Where(s => s.Handle != spline.Handle)
                    .Select(s =>
                        s.GetDistanceAtParameter(s.EndParam)
                            .ToString("F6", System.Globalization.CultureInfo.InvariantCulture)
                    )
                    .ToList();
            }

            List<string> once = Made("12", P(-60, 0), "Exit");
            List<string> twice = Made("24", P(-60, 0), "Exit");
            List<string> multiple = Made("12", "M", P(-60, 0), P(-60, 0), "Exit");

            Assert.NotEmpty(once);
            Assert.NotEmpty(twice);
            Assert.Equal(once.Concat(twice).OrderBy(l => l), multiple.OrderBy(l => l));
        }
    }
}
