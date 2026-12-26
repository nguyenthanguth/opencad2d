using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A hatch point on open space between many blocks, which has a straight way out past all of them.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class HatchPickOpenSpaceTests
    {
        // Squares of 10, each with a dimension or a wipeout, in rows 20 apart.
        private static CadDocument Placed(int count, bool wipeout)
        {
            var database = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(database, "open.dxf");
            CadCommandSession session = Session(document);
            Run(session, "OSMODE", "0");
            Run(session, "RECTANG", P(0, 0), P(10, 10));

            if (wipeout)
            {
                Run(session, "WIPEOUT", P(2, 6), P(4, 6), P(4, 8), Enter);
            }
            else
            {
                Run(session, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 4));
            }

            string[] made = database.ModelSpace.OfType<DxfEntity>().Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "B", P(0, 0), made, Enter);

            for (int i = 0; i < count; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfBlockReference(
                        new GeoPoint3((i % 100) * 20.0, (i / 100) * 20.0, 0),
                        database.BlockTable["B"]
                    )
                );
            }

            return document;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        [Trait("Category", "Timing")]
        public void APickInTheAisle_DoesNotTraceTheWholeDrawing(bool wipeout)
        {
            CadDocument document = Placed(10000, wipeout);

            SpeedGuard.AssertWithin(0.4, () =>
                Assert.Null(
                    CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(1015, 1015), Tolerance.Default)
                )
            );
        }

        // Blocks that hold a RAY along +X beside a side of 5: the rays of a row lie on one another, and tracing them all cuts
        // each at the start of every other.
        [Fact]
        [Trait("Category", "Timing")]
        public void APickBelowRowsOfBlocksWithRays_DoesNotTraceThem()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "R" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfRay { BasePoint = GeoPoint3.Origin, UnitDir = GeoVector3.XAxis });
            block.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(0, 5, 0)));

            for (int i = 0; i < 20000; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3((i % 100) * 20.0, (i / 100) * 20.0, 0), block)
                );
            }

            CadDocument document = CadDocument.From(database, "rays.dxf");

            SpeedGuard.AssertWithin(0.6, () =>
                Assert.Null(
                    CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(500, -30), Tolerance.Default)
                )
            );
        }

        [Fact]
        public void APointInARoomRoundTheBlocks_StillFindsTheRoomAndTheSquares()
        {
            CadDocument document = Placed(300, false);
            CadCommandSession session = Session(document);
            Run(session, "OSMODE", "0");
            Run(session, "RECTANG", P(-5, -5), P(1995, 55));

            var found = CadBoundaryFinder.Find(
                document,
                document.ModelSpace,
                new GeoPoint2(1015, 15),
                Tolerance.Default
            );

            Assert.NotNull(found);
            Assert.Equal(2000.0 * 60.0, found[0].Area, 6);
            Assert.Equal(300, found.Count(l => l.Depth == 1));
        }

        [Fact]
        public void APointOnOpenSpaceBesideAFewBlocks_IsOnNoArea()
        {
            CadDocument document = Placed(8, false);

            Assert.Null(CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(15, 5), Tolerance.Default));
            Assert.NotNull(
                CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(25, 7), Tolerance.Default)
            );
        }
    }
}
