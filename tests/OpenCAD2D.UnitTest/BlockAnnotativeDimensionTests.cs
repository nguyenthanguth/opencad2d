using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An annotative dimension made into a block by -BLOCK with a base point off the origin, as AutoCAD 2021 was measured:
    /// the definition's points are moved by the base point, the extension line origins from (100, 50) and (110, 50) to
    /// (0, 0) and (10, 0), the words with them, and an insert at the base point exploded gives the dimension back where it was.
    /// </summary>
    public class BlockAnnotativeDimensionTests
    {
        private static string Points(DxfRotatedDimension dimension) =>
            string.Join(
                " ",
                new[]
                {
                    dimension.XLine1Point,
                    dimension.XLine2Point,
                    dimension.DimLinePoint,
                    dimension.TextPosition,
                }.Select(p => $"{p.X:0.###},{p.Y:0.###}")
            );

        private static string Picture(DxfDimension dimension) =>
            string.Join(
                " ",
                dimension
                    .DimBlock.OfType<DxfLine>()
                    .Select(l =>
                        $"{l.StartPoint.X:0.###},{l.StartPoint.Y:0.###}>{l.EndPoint.X:0.###},{l.EndPoint.Y:0.###}"
                    )
                    .OrderBy(s => s, System.StringComparer.Ordinal)
            );

        [Fact]
        public void ABasePointOffTheOrigin_MovesTheDimension_AndTheInsertExplodedPutsItBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-DIMSTYLE", "AN", "Y", "Notes");
            session.Escape();
            Run(session, "DIMLINEAR", P(100, 50), P(110, 50), P(105, 70));
            DxfRotatedDimension made = All<DxfRotatedDimension>(document.ModelSpace).Single();
            Assert.Equal(DxfAnnotativeStates.True, made.Annotative);
            string points = Points(made);
            string picture = Picture(made);

            Run(session, "-BLOCK", "B", "100,50");
            session.FeedSelection(new[] { made.Handle });
            session.Enter();

            DxfRotatedDimension inside = document.Database.BlockTable["B"].OfType<DxfRotatedDimension>().Single();
            Assert.Equal("0,0 10,0 10,20 5,21.875", Points(inside));
            Assert.Equal(DxfAnnotativeStates.True, inside.Annotative);

            Run(session, "-INSERT", "B", "100,50", "1", "1", "0");
            Run(session, "EXPLODE");
            session.FeedSelection(new[] { All<DxfBlockReference>(document.ModelSpace).Single().Handle });
            session.Enter();

            DxfRotatedDimension back = All<DxfRotatedDimension>(document.ModelSpace).Single();
            Assert.Equal(points, Points(back));
            Assert.Equal(picture, Picture(back));
        }
    }
}
