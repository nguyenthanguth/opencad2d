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
    /// What climbs or tilts and still bounds a picked area, as AutoCAD 2021 takes it in the view of the pick (accoreconsole,
    /// <c>-HATCH</c> with a pick point, screen 942 by 534, 2026-12-27): a line that rises no more than half a pixel, a circle
    /// or a polyline whose normal leans no more than 1E-10, a flat spline tilted by no more than 1E-6. The views are those of
    /// ZOOM Center, so the half pixel is the view's height over 1068.
    /// </summary>
    public sealed class BoundaryViewLevelTests
    {
        private static GeoPoint3 P3(double x, double y, double z = 0.0) => new GeoPoint3(x, y, z);

        private static CadDocument Drawing(params DxfEntity[] entities)
        {
            CadDocument document = Blank();

            foreach (DxfEntity entity in entities)
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            return document;
        }

        /// <summary>A square of a side whose right side rises by <paramref name="rise"/>, its corners not meeting in height.</summary>
        private static DxfEntity[] Square(double side, double rise) =>
            new DxfEntity[]
            {
                new DxfLine(P3(0, 0), P3(side, 0)),
                new DxfLine(P3(side, 0), P3(side, side, rise)),
                new DxfLine(P3(side, side), P3(0, side)),
                new DxfLine(P3(0, side), P3(0, 0)),
            };

        /// <summary>Picks inside the area with -HATCH in a view so high about a point: whether a hatch was made.</summary>
        private static bool Hatches(CadDocument document, double height, double x, double y)
        {
            CadCommandSession session = Session(document);
            Run(session, "ZOOM", "C", P(x, y), height.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            Run(session, "-HATCH", "P", "S", P(x, y), Enter);
            return All<DxfHatch>(document.ModelSpace).Count > 0;
        }

        [Theory]
        [InlineData(200.0, 100.0, 0.187, true)]
        [InlineData(200.0, 100.0, 0.19, false)]
        [InlineData(2000.0, 100.0, 1.87, true)]
        [InlineData(2000.0, 100.0, 1.88, false)]
        [InlineData(20.0, 100.0, 0.0186, true)]
        [InlineData(20.0, 100.0, 0.019, false)]
        // A short side: the rise alone counts, not the slope. In a view 0.02 high half a pixel is 1.87E-5.
        [InlineData(0.02, 0.01, 1.8E-5, true)]
        [InlineData(0.02, 0.01, 2.0E-5, false)]
        [InlineData(100000.0, 50000.0, 93.0, true)]
        [InlineData(100000.0, 50000.0, 94.0, false)]
        public void ALineIsTakenWhereItRisesNoMoreThanHalfAPixelOfTheView(
            double height,
            double side,
            double rise,
            bool taken
        )
        {
            Assert.Equal(taken, Hatches(Drawing(Square(side, rise)), height, side / 2, side / 2));
        }

        [Theory]
        [InlineData(0.187, true)]
        [InlineData(0.19, false)]
        public void ALineOfABlockIsMeasuredAsItIsPlaced(double rise, bool taken)
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "SQ" };
            document.Database.BlockTable.Add(block);

            // A tenth of the square, inserted ten times as large: the rise of the block is a tenth of what is placed.
            foreach (DxfEntity side in Square(10, rise / 10))
            {
                block.AppendEntity(side);
            }

            document.Database.ModelSpace.AppendEntity(
                new DxfBlockReference(P3(0, 0), block) { ScaleFactors = new GeoVector3(10, 10, 10) }
            );

            Assert.Equal(taken, Hatches(document, 200.0, 50, 50));
        }

        [Theory]
        // The rise of each side, not of the whole: 0, r, 2r, r round the square.
        [InlineData(0.187, true)]
        [InlineData(0.19, false)]
        public void EachSideOfA3dPolylineIsMeasuredAlone(double rise, bool taken)
        {
            var polyline = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { P3(0, 0), P3(100, 0, rise), P3(100, 100, 2 * rise), P3(0, 100, rise) },
                true
            );

            Assert.Equal(taken, Hatches(Drawing(polyline), 200.0, 50, 50));
        }

        [Fact]
        public void ASideOfA3dPolylineThatClimbsFarIsLeftOutAlone()
        {
            var polyline = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { P3(0, 0), P3(100, 0), P3(100, 100), P3(0, 100), P3(0, 120, 50) },
                false
            );

            Assert.True(Hatches(Drawing(polyline, new DxfLine(P3(0, 100), P3(0, 0))), 200.0, 50, 50));
        }

        private static GeoVector3 Tilted(double angle) => new GeoVector3(Math.Sin(angle), 0.0, Math.Cos(angle));

        [Theory]
        [InlineData("circle", 1E-12, true)]
        [InlineData("circle", 1E-8, false)]
        [InlineData("arc", 1E-12, true)]
        [InlineData("arc", 1E-8, false)]
        [InlineData("polyline", 1E-12, true)]
        [InlineData("polyline", 1E-8, false)]
        public void ACircleAnArcOrAPolylineThatLeansIsLeftOut(string kind, double angle, bool taken)
        {
            DxfEntity[] entities;

            if (kind == "circle")
            {
                entities = new DxfEntity[] { new DxfCircle(P3(0, 0), Tilted(angle), 50) };
            }
            else if (kind == "arc")
            {
                entities = new DxfEntity[]
                {
                    new DxfArc(P3(0, 0), 50, 0.0, Math.PI) { Normal = Tilted(angle) },
                    new DxfLine(P3(-50, 0), P3(50, 0)),
                };
            }
            else
            {
                var polyline = new DxfPolyline();
                polyline.AddVertexAt(0, P(-50, -50), 0, 0, 0);
                polyline.AddVertexAt(1, P(50, -50), 0, 0, 0);
                polyline.AddVertexAt(2, P(50, 50), 0, 0, 0);
                polyline.AddVertexAt(3, P(-50, 50), 0, 0, 0);
                polyline.Closed = true;
                polyline.Normal = Tilted(angle);
                entities = new DxfEntity[] { polyline };
            }

            Assert.Equal(taken, Hatches(Drawing(entities), 150.0, 0, 20));
        }

        [Theory]
        [InlineData(1.3E-3, true)]
        [InlineData(1.5E-3, false)]
        public void ATiltedInsertAnswersByItsPlacedLines(double angle, bool taken)
        {
            // A square of 100 tilted: its sides along X rise 100 sin(angle), 0.14 at 1.4E-3, half a pixel of a view 150 high.
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "SQ" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(P3(-50, -50), P3(50, -50)));
            block.AppendEntity(new DxfLine(P3(50, -50), P3(50, 50)));
            block.AppendEntity(new DxfLine(P3(50, 50), P3(-50, 50)));
            block.AppendEntity(new DxfLine(P3(-50, 50), P3(-50, -50)));
            document.Database.ModelSpace.AppendEntity(
                new DxfBlockReference(P3(0, 0), block) { Normal = Tilted(angle) }
            );

            Assert.Equal(taken, Hatches(document, 150.0, 0, 0));
        }

        /// <summary>A closed cubic spline of nine control points about the origin, on the plane z = x tan(tilt), one of them off it.</summary>
        private static DxfSpline Spline(double half, double tilt, double off)
        {
            double[,] at =
            {
                { -1.0, -1.0 },
                { 0.0, -1.2 },
                { 1.0, -1.0 },
                { 1.2, 0.0 },
                { 1.0, 1.0 },
                { 0.0, 1.2 },
                { -1.0, 1.0 },
                { -1.2, 0.0 },
                { -1.0, -1.0 },
            };
            var points = new GeoPoint3[9];

            for (int i = 0; i < 9; i++)
            {
                double x = at[i, 0] * half;
                points[i] = P3(x, at[i, 1] * half, x * Math.Tan(tilt) + (i == 3 ? off : 0.0));
            }

            return new DxfSpline(
                3,
                false,
                true,
                false,
                points,
                new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 2.0, 3.0, 4.0, 5.0, 6.0, 6.0, 6.0, 6.0 },
                null,
                1E-10,
                1E-9
            );
        }

        [Theory]
        [InlineData(50.0, 0.0, 0.0, true)]
        [InlineData(50.0, 5E-7, 0.0, true)]
        [InlineData(50.0, 2E-6, 0.0, false)]
        [InlineData(50.0, 1E-5, 0.0, false)]
        // A large one whose heights stand further apart than the point tolerance and is still flat enough.
        [InlineData(5000.0, 5E-7, 0.0, true)]
        // Off its plane by more than 1E-10 it is on none, and projected.
        [InlineData(50.0, 2E-6, 1E-7, true)]
        [InlineData(50.0, 1E-4, 1E-3, true)]
        public void AFlatSplineIsTakenTiltedByNoMoreThanAMillionth(double half, double tilt, double off, bool taken)
        {
            Assert.Equal(taken, Hatches(Drawing(Spline(half, tilt, off)), half * 4, 0, 0));
        }

        [Theory]
        [InlineData(200.0, true)]
        [InlineData(20.0, false)]
        public void AHatchFollowsAMoveOfItsBoundaryWhereTheViewOfTheMoveStillTakesIt(double viewOfMove, bool follows)
        {
            // AutoCAD 2021: picked at a view 200 high, a side rising 0.1; moved at 20 high the hatch stays and group 71 is 0.
            CadDocument document = Drawing(Square(100, 0.1));
            CadCommandSession session = Session(document);
            Run(session, "ZOOM", "C", P(50, 50), "200");
            Run(session, "-HATCH", "P", "S", P(50, 50), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.True(hatch.Associative);
            string[] lines = All<DxfLine>(document.ModelSpace).Select(l => l.Handle).ToArray();

            Run(
                session,
                "ZOOM",
                "C",
                P(50, 50),
                viewOfMove.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            Run(session, "MOVE", lines, Enter, P(0, 0), P(10, 0));

            hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(follows, hatch.Associative);
            Assert.Equal(follows ? 10.0 : 0.0, hatch.GeometricExtents.Min.X, 3);
        }

        [Theory]
        // Through a viewport AutoCAD measures by the viewport's VIEWSIZE and its own height in pixels (MSPACE's SCREENSIZE):
        // here a viewport 300 pixels high on a canvas of 600, showing 200, so half a pixel is 0.333.
        [InlineData(0.3, true)]
        [InlineData(0.37, false)]
        public void ThroughAViewportTheHalfPixelIsOfTheViewportsOwnPixels(double rise, bool taken)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "viewport.dxf");

            foreach (DxfEntity entity in Square(100, rise))
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            CadCommandSession session = Session(document);
            Assert.True(document.ShowSpace(layout).Succeeded);
            session.View = new CadView(800, 600);
            Run(session, "MVIEW", P(0, 0), P(200, 150));
            DxfViewport viewport = layout.Block.OfType<DxfViewport>().Last();
            document.WorkThrough(viewport.Handle, "MSPACE");
            session.View.ZoomToHeight(100, 75, 300);
            Run(session, "ZOOM", "C", P(50, 50), "200");

            Run(session, "-HATCH", "P", "S", P(50, 50), Enter);

            Assert.Equal(taken, All<DxfHatch>(document.ModelSpace).Count > 0);
        }

        [Fact]
        public void APickWithNoCommandKeepsTheRuleOfNoView()
        {
            // The finder asked on its own has no view: a side of 100 may rise 0.142 and no more.
            CadDocument document = Drawing(Square(100, 0.15));

            Assert.Null(
                CadBoundaryFinder.Find(document, document.ModelSpace, P(50, 50), new Tolerance(1E-6, 1E-6), null)
            );
        }
    }
}
