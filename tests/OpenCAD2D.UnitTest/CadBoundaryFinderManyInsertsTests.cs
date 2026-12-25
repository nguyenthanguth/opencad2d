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
    /// A hatch point picked in a drawing of many block references, or of many RAYs and XLINEs: only the objects near the point
    /// are expanded first, and the endless edges are not cut over one another, but the areas found are those of the whole.
    /// </summary>
    public sealed class CadBoundaryFinderManyInsertsTests
    {
        // A square 10 by 10 with a dimension on its lower side, as a block placed every 20 along 20 columns.
        private static CadDocument Blocks(int count, out DxfDatabase database)
        {
            database = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(database, "blocks.dxf");
            CadCommandSession session = Session(document);
            Run(session, "OSMODE", "0");
            Run(session, "RECTANG", P(0, 0), P(10, 10));
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 4));
            string[] made = database.ModelSpace.OfType<DxfEntity>().Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "B", P(0, 0), made, Enter);

            for (int i = 0; i < count; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3((i % 20) * 20.0, (i / 20) * 20.0, 0), database.BlockTable["B"])
                );
            }

            return document;
        }

        private static string Shape(CadDocument document, GeoPoint2 point)
        {
            var found = CadBoundaryFinder.Find(document, document.ModelSpace, point, Tolerance.Default);
            return found == null
                ? "none"
                : string.Join(";", found.Select(l => $"{l.Area:0.##}/{l.Depth}/{l.IsTextbox}"));
        }

        [Fact]
        public void APointInABlockAmongMany_FindsItsSquareAndTheWordsOfItsDimension()
        {
            CadDocument few = Blocks(10, out _);
            CadDocument many = Blocks(600, out _);
            string alone = Shape(few, new GeoPoint2(45, 7));

            Assert.StartsWith("100/0/False;", alone);
            Assert.EndsWith("/1/True", alone);
            Assert.Equal(alone, Shape(many, new GeoPoint2(45, 7)));
        }

        [Fact]
        public void APointBetweenTheBlocks_FindsNothing()
        {
            Assert.Equal("none", Shape(Blocks(600, out _), new GeoPoint2(55, 55)));
        }

        [Fact]
        public void APointOfABigFrameMadeAsABlock_FindsTheFrameAndEveryBlockInIt()
        {
            CadDocument document = Blocks(400, out DxfDatabase database);
            CadCommandSession session = Session(document);
            Run(session, "OSMODE", "0");
            Run(session, "RECTANG", P(-5, -5), P(400, 400));
            string frame = database.ModelSpace.OfType<DxfPolyline>().Last().Handle;
            Run(session, "-BLOCK", "F", P(0, 0), new[] { frame }, Enter);
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), database.BlockTable["F"]));

            var found = CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(55, 55), Tolerance.Default);

            Assert.Equal(405.0 * 405.0, found[0].Area, 6);
            Assert.Equal(400, found.Count(l => l.Depth == 1));
        }

        [Fact]
        public void ADimensionWordInViewAlone_KeepsItsBlockInTheSearch()
        {
            // The view holds the words of a dimension 4 below a square and none of its lines: the block is taken as shown.
            CadDocument document = Blocks(10, out _);
            var view = new DisplayBox(3.0, 3.0, 7.0, 5.0);

            var found = CadBoundaryFinder.Find(
                document,
                document.ModelSpace,
                new GeoPoint2(5, 8),
                Tolerance.Default,
                view
            );

            Assert.Equal(100.0, found[0].Area, 6);
        }

        [Theory]
        [InlineData(20)]
        [InlineData(40)]
        public void XlinesInAGridAndRaysOverOneAnother_CloseTheirCells(int lines)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < lines; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfXline { BasePoint = new GeoPoint3(i * 10.0, 0, 0), UnitDir = new GeoVector3(0, 1, 0) }
                );
                database.ModelSpace.AppendEntity(
                    new DxfXline { BasePoint = new GeoPoint3(0, i * 10.0, 0), UnitDir = new GeoVector3(1, 0, 0) }
                );
                // Rays over one another along a diagonal, each from further on.
                database.ModelSpace.AppendEntity(
                    new DxfRay { BasePoint = new GeoPoint3(i, i, 0), UnitDir = new GeoVector3(1.0, 1.0, 0).Normalize() }
                );
            }

            CadDocument document = CadDocument.From(database, "grid.dxf");

            // Cell 10 to 20 by 30 to 40 is clear of the diagonal; the diagonal halves cell 20 to 30 both ways.
            Assert.Equal("100/0/False", Shape(document, new GeoPoint2(15, 35)));
            Assert.Equal("50/0/False", Shape(document, new GeoPoint2(26, 23)));
        }

        // Four slanted rays round a cell, short upright lines side by side far off (a sweep along x meets none of their
        // pairs, one along y all), and level rays far below, which touch nothing.
        private static string Slanted(int far, double turn)
        {
            var database = new DxfDatabase("AC1027");

            void Ray(double x, double y, double dx, double dy) =>
                database.ModelSpace.AppendEntity(
                    new DxfRay { BasePoint = new GeoPoint3(x, y, 0), UnitDir = new GeoVector3(dx, dy, 0).Normalize() }
                );

            Ray(0.1, 0.3, 1.0, 0.37 + turn);
            Ray(100.7, 0.2, -0.41 - turn, 1.0);
            Ray(0.2, 30.9, 1.0, -0.13 + turn);
            Ray(5.3, -5.1, 0.07 + turn, 1.0);

            for (int i = 0; i < 20; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(1000 + i, 0, 0), new GeoPoint3(1000 + i, 10, 0))
                );
            }

            for (int i = 0; i < far; i++)
            {
                Ray(-50, -1000 - 10 * i, 1, 0);
            }

            CadDocument document = CadDocument.From(database, "slanted.dxf");
            var found = CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(50, 22), Tolerance.Default);
            Assert.NotNull(found);
            return string.Join(" ", found[0].Vertices.Select(v => FormattableString.Invariant($"{v.X:R},{v.Y:R}")));
        }

        [Fact]
        public void RaysFarFromACell_DoNotChangeTheLastDigitsOfItsCorners()
        {
            for (int i = 0; i < 20; i++)
            {
                double turn = i * 0.0031;
                Assert.Equal(Slanted(30, turn), Slanted(70, turn));
            }
        }
    }
}
