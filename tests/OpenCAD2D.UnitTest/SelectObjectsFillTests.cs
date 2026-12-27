using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The heights of the ends count for a solid or gradient fill alone: AutoCAD 2021 hatches four level lines at heights 0,
    /// 5, 9 and 2 selected in any order with a pattern, and only selected head to tail with SOLID or a gradient; Add
    /// boundaries of HATCHEDIT takes them in any order into a solid hatch too (accoreconsole, 2026-12-27).
    /// </summary>
    public sealed class SelectObjectsFillTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Line(CadDocument d, double x1, double y1, double x2, double y2, double z)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, z), new GeoPoint3(x2, y2, z));
            d.Database.ModelSpace.AppendEntity(line);
            return line.Handle;
        }

        // Selected from the last side to the first.
        private static string[] Reversed(CadDocument d) =>
            new[]
            {
                Line(d, 0, 100, 0, 0, 2),
                Line(d, 100, 100, 0, 100, 9),
                Line(d, 100, 0, 100, 100, 5),
                Line(d, 0, 0, 100, 0, 0),
            };

        [Theory]
        [InlineData("ANSI31", true)]
        [InlineData("SOLID", false)]
        [InlineData("Gradient", false)]
        public void TheHeightsCountForASolidFillAlone(string fill, bool hatched)
        {
            CadDocument d = Blank();
            CadHatchSettings settings = d.HatchSettings.Clone();
            settings.Type =
                fill == "ANSI31" ? CadHatchType.Pattern
                : fill == "SOLID" ? CadHatchType.Solid
                : CadHatchType.Gradient;
            d.HatchSettings = settings;

            Run(Session(d), "-HATCH", "Select objects", Reversed(d), Enter, Enter, Esc);

            Assert.Equal(hatched, All<DxfHatch>(d.ModelSpace).Any());
        }

        [Fact]
        public void AddBoundariesOfASolidHatchTakesThemInAnyOrder()
        {
            CadDocument d = Blank();
            CadHatchSettings settings = d.HatchSettings.Clone();
            settings.Type = CadHatchType.Solid;
            d.HatchSettings = settings;
            var circle = new DxfCircle { Center = new GeoPoint3(300, 50, 0), Radius = 40 };
            d.Database.ModelSpace.AppendEntity(circle);
            string[] lines = Reversed(d);
            CadCommandSession session = Run(
                Session(d),
                "-HATCH",
                "Select objects",
                new[] { circle.Handle },
                Enter,
                Enter,
                Esc
            );
            DxfHatch hatch = All<DxfHatch>(d.ModelSpace).Single();

            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "ADd boundaries", "Select objects", lines, Enter, Enter);

            Assert.Equal(2, All<DxfHatch>(d.ModelSpace).Single().NumberOfLoops);
        }

        [Fact]
        public void APatternHatchOfSteppedLinesFollowsACornerStretched()
        {
            CadDocument d = Blank();
            string[] lines = Reversed(d);
            CadCommandSession session = Run(Session(d), "-HATCH", "Select objects", lines, Enter, Enter, Esc);
            Assert.True(All<DxfHatch>(d.ModelSpace).Single().Associative);

            // The corner at (100, 100), where the lines at heights 5 and 9 end, taken to (120, 120).
            Run(session, "STRETCH", "C", P(90, 90), P(110, 110), Enter, "0,0", "20,20");

            DxfHatch hatch = All<DxfHatch>(d.ModelSpace).Single();
            Assert.True(hatch.Associative);
            Assert.Equal(12000.0, hatch.Area, 6);
        }

        // A level 3D polyline of one side at a height, for each side of the square that "P" names, else a line.
        [Theory]
        [InlineData("PPPP", false)]
        [InlineData("PPPL", true)]
        [InlineData("PLPL", true)]
        public void ALoopOf3dPolylinesAloneIsJoinedOverNoStepByAPatternEither(string kinds, bool hatched)
        {
            CadDocument d = Blank();
            GeoPoint2[] corners = { P(0, 0), P(100, 0), P(100, 100), P(0, 100) };
            double[] heights = { 0, 5, 9, 2 };
            var handles = new string[4];

            for (int i = 0; i < 4; i++)
            {
                GeoPoint2 a = corners[i];
                GeoPoint2 b = corners[(i + 1) % 4];

                if (kinds[i] == 'L')
                {
                    handles[i] = Line(d, a.X, a.Y, b.X, b.Y, heights[i]);
                    continue;
                }

                var space = new DxfPolyline3d();
                d.Database.ModelSpace.AppendEntity(space);
                space.AppendVertex(new DxfPolylineVertex3d(new GeoPoint3(a.X, a.Y, heights[i])));
                space.AppendVertex(new DxfPolylineVertex3d(new GeoPoint3(b.X, b.Y, heights[i])));
                handles[i] = space.Handle;
            }

            Run(Session(d), "-HATCH", "Select objects", handles, Enter, Enter, Esc);

            Assert.Equal(hatched, All<DxfHatch>(d.ModelSpace).Any());
        }
    }
}
