using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What a hatch point costs in a big drawing.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class CadBoundaryFinderSpeedTests
    {
        private static CadDocument Placed(int count, bool ray)
        {
            var database = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(database, "speed.dxf");
            CadCommandSession session = Session(document);
            Run(session, "OSMODE", "0");
            Run(session, "RECTANG", P(0, 0), P(10, 10));

            if (ray)
            {
                Run(session, "RAY", P(9, 9), P(9.5, 9.5), Enter);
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
                        new GeoPoint3((i % 140) * 20.0, (i / 140) * 20.0, 0),
                        database.BlockTable["B"]
                    )
                );
            }

            return document;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void APickInOneOfFiveThousandBlocks_ExpandsThoseNearIt()
        {
            CadDocument document = Placed(5000, false);

            SpeedGuard.AssertWithin(0.25, () =>
                Assert.NotNull(
                    CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(45, 7), Tolerance.Default)
                )
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void APickAmongFourThousandBlocksOfARay_DoesNotCutEveryRayWithEveryOther()
        {
            CadDocument document = Placed(4000, true);

            SpeedGuard.AssertWithin(2.5, () =>
                Assert.Null(
                    CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(15, 17), Tolerance.Default)
                )
            );
        }
    }
}
