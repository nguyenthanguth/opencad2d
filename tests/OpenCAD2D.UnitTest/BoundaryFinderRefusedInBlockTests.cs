using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The areas HATCH and BOUNDARY find where a block holds an entity the finder refuses (a line that climbs, a circle, an
    /// ellipse or a polyline whose plane is not that of the drawing), as AutoCAD 2021 finds them (accoreconsole, <c>-HATCH</c>
    /// with a pick point and Retain boundary on, 2026-12-19): only that entity is left out, as it is where it stands in the
    /// space, and the rest of the block closes its square. Each case was measured with a square of 100 and the refused entity
    /// inside a block, inside a block in a block, and in a MINSERT, far from the square and across it.
    /// </summary>
    public class BoundaryFinderRefusedInBlockTests
    {
        private static readonly DisplayBox View = new DisplayBox(-20, -20, 400, 400);
        private static readonly GeoVector3 Tilted = new GeoVector3(1, 0, 1).Normalize();

        private static GeoPoint3 P3(double x, double y, double z = 0.0) => new GeoPoint3(x, y, z);

        private static void Square(DxfBlockTableRecord block)
        {
            GeoPoint3[] corners = { P3(0, 0), P3(100, 0), P3(100, 100), P3(0, 100) };

            for (int i = 0; i < 4; i++)
            {
                block.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }
        }

        public static IEnumerable<object[]> Refused()
        {
            foreach (
                string kind in new[]
                {
                    "a line that climbs far away",
                    "a line that climbs across the square",
                    "a circle in a tilted plane across the square",
                    "an ellipse in a tilted plane across the square",
                    "a closed polyline in a tilted plane across the square",
                }
            )
            {
                foreach (bool viewed in new[] { false, true })
                {
                    yield return new object[] { kind, viewed };
                }
            }
        }

        private static DxfEntity RefusedEntity(string kind)
        {
            switch (kind)
            {
                case "a line that climbs far away":
                    return new DxfLine(P3(200, 200), P3(210, 200, 50));
                case "a line that climbs across the square":
                    return new DxfLine(P3(50, -10), P3(50, 110, 200));
                case "a circle in a tilted plane across the square":
                    return new DxfCircle(P3(50, 0), Tilted, 40.0);
                case "an ellipse in a tilted plane across the square":
                    return new DxfEllipse(
                        P3(50, 50),
                        new GeoVector3(0, 1, 0),
                        new GeoVector3(40, 0, 40),
                        0.5,
                        0.0,
                        2.0 * Math.PI
                    );
                case "a closed polyline in a tilted plane across the square":
                {
                    var chain = new DxfPolyline { Closed = true, Normal = new GeoVector3(0, 1, 1).Normalize() };
                    chain.AddVertexAt(0, new GeoPoint2(20, 30), 0.0, 0.0, 0.0);
                    chain.AddVertexAt(1, new GeoPoint2(80, 30), 0.0, 0.0, 0.0);
                    chain.AddVertexAt(2, new GeoPoint2(50, 90), 0.0, 0.0, 0.0);
                    return chain;
                }
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a kind");
            }
        }

        private static IReadOnlyList<CadBoundaryLoop> Pick(CadDocument document, double x, double y, bool viewed) =>
            CadBoundaryFinder.Find(
                document,
                document.ModelSpace,
                new GeoPoint2(x, y),
                Tolerance.Default,
                viewed ? View : (DisplayBox?)null
            );

        [Theory]
        [MemberData(nameof(Refused))]
        public void ABlockOfASquareAndAnEntityTheFinderRefuses_ClosesTheSquare(string kind, bool viewed)
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "SQ" };
            db.BlockTable.Add(block);
            Square(block);
            block.AppendEntity(RefusedEntity(kind));
            db.ModelSpace.AppendEntity(new DxfBlockReference(P3(0, 0), block));

            CadBoundaryLoop loop = Assert.Single(Pick(CadDocument.From(db, "refused.dxf"), 10, 50, viewed));

            Assert.Equal(10000.0, loop.Area, 4);
        }

        [Theory]
        [InlineData(0.0, 1.0, false)]
        [InlineData(0.0, 1.0, true)]
        [InlineData(30.0, 2.0, false)]
        [InlineData(30.0, 2.0, true)]
        [InlineData(0.0, -1.0, false)]
        [InlineData(0.0, -1.0, true)]
        public void ABlockOfASquareAndALineThatClimbs_InsertedTurnedStretchedOrMirrored_ClosesTheSquare(
            double degrees,
            double scale,
            bool viewed
        )
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "SQ" };
            db.BlockTable.Add(block);
            Square(block);
            block.AppendEntity(new DxfLine(P3(50, -10), P3(50, 110, 200)));
            db.ModelSpace.AppendEntity(
                new DxfBlockReference(P3(100, 100), block)
                {
                    Rotation = degrees * (Math.PI / 180.0),
                    ScaleFactors = new GeoVector3(scale, scale, 1.0),
                }
            );

            // The centre of the square, wherever the placing puts it.
            double angle = degrees * (Math.PI / 180.0);
            double x = 100 + scale * (50 * Math.Cos(angle) - 50 * Math.Sin(angle));
            double y = 100 + scale * (50 * Math.Sin(angle) + 50 * Math.Cos(angle));

            CadBoundaryLoop loop = Assert.Single(Pick(CadDocument.From(db, "placed.dxf"), x, y, viewed));

            Assert.Equal(10000.0 * scale * scale, loop.Area, 4);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void ABlockInABlock_EachHoldingALineThatClimbs_ClosesTheSquareOfTheInnerOne(
            bool innerClimbs,
            bool viewed
        )
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "IN" };
            db.BlockTable.Add(inner);
            Square(inner);

            if (innerClimbs)
            {
                inner.AppendEntity(new DxfLine(P3(200, 200), P3(210, 200, 50)));
            }

            var outer = new DxfBlockTableRecord { Name = "OUT" };
            db.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(P3(0, 0), inner));
            outer.AppendEntity(new DxfLine(P3(300, 300), P3(310, 300, 50)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(P3(0, 0), outer));

            CadBoundaryLoop loop = Assert.Single(Pick(CadDocument.From(db, "nested.dxf"), 50, 50, viewed));

            Assert.Equal(10000.0, loop.Area, 4);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AMInsertOfASquareAndALineThatClimbs_ClosesTheSquareOfTheSecondColumn(bool viewed)
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "SQ" };
            db.BlockTable.Add(block);
            Square(block);
            block.AppendEntity(new DxfLine(P3(20, 20), P3(30, 20, 50)));
            db.ModelSpace.AppendEntity(new DxfMInsertBlock(P3(0, 0), block, 2, 1, 150.0, 150.0));

            CadBoundaryLoop loop = Assert.Single(Pick(CadDocument.From(db, "minsert.dxf"), 200, 50, viewed));

            Assert.Equal(10000.0, loop.Area, 4);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ALineThatClimbsInTheSpace_CutsNothingOfTheSquareOfABlockItCrosses(bool viewed)
        {
            // The same line in the space is left out as well: the block and the space find the same.
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "SQ" };
            db.BlockTable.Add(block);
            Square(block);
            db.ModelSpace.AppendEntity(new DxfBlockReference(P3(0, 0), block));
            db.ModelSpace.AppendEntity(new DxfLine(P3(50, -10), P3(50, 110, 200)));

            CadBoundaryLoop loop = Assert.Single(Pick(CadDocument.From(db, "space.dxf"), 10, 50, viewed));

            Assert.Equal(10000.0, loop.Area, 4);
        }
    }
}
