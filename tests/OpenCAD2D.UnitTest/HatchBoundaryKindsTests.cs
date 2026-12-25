using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The kinds of object a hatch is bounded by, as AutoCAD 2021 takes them (accoreconsole): a REGION, XLINEs and RAYs, a
    /// WIPEOUT, a flat 3DPOLY and the words of a dimension; a SOLID and a 3DPOLY that is not level bound nothing.
    /// </summary>
    public sealed class HatchBoundaryKindsTests
    {
        private static (CadDocument Doc, CadCommandSession Session) Drawing()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "kinds.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return (document, session);
        }

        private static DxfEntity Last(CadDocument document) => document.ModelSpace.Block.Cast<DxfEntity>().Last();

        private static DxfHatch Hatch(CadDocument document) =>
            Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());

        private static void Rectangle(CadCommandSession session, double x0, double y0, double x1, double y1) =>
            Run(session, "RECTANG", P(x0, y0), P(x1, y1));

        private static void Region(CadDocument document, CadCommandSession session) =>
            Run(session, "REGION", new[] { Last(document).Handle }, Enter);

        private static void Pick(CadCommandSession session, double x, double y) =>
            Run(session, "-HATCH", P(x, y), Enter);

        private static void Select(CadCommandSession session, params string[] handles) =>
            Run(session, "-HATCH", "S", handles, Enter, Enter);

        private static void Same(DxfHatch hatch, int loops, double minX, double minY, double maxX, double maxY)
        {
            Assert.Equal(loops, hatch.NumberOfLoops);
            GeoAabb3 box = hatch.GeometricExtents;
            Assert.Equal(minX, box.Min.X, 6);
            Assert.Equal(minY, box.Min.Y, 6);
            Assert.Equal(maxX, box.Max.X, 6);
            Assert.Equal(maxY, box.Max.Y, 6);
        }

        [Fact]
        public void APointInARegionIsHatched()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Rectangle(session, 20, 20, 80, 80);
            Region(document, session);

            Pick(session, 50, 50);

            Same(Hatch(document), 1, 20, 20, 80, 80);
        }

        [Fact]
        public void ARegionIsAnIsland()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Rectangle(session, 20, 20, 80, 80);
            Region(document, session);
            Rectangle(session, 0, 0, 100, 100);

            Pick(session, 10, 10);

            Same(Hatch(document), 2, 0, 0, 100, 100);
        }

        [Fact]
        public void ARegionSelectedIsHatchedAndFollowsItsMove()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Rectangle(session, 0, 0, 100, 100);
            Region(document, session);
            string region = Last(document).Handle;

            Select(session, region);

            DxfHatch hatch = Hatch(document);
            Same(hatch, 1, 0, 0, 100, 100);
            Assert.True(hatch.Associative);

            Run(session, "MOVE", new[] { region }, Enter, P(0, 0), P(10, 0));

            Same(Hatch(document), 1, 10, 0, 110, 100);
        }

        [Theory]
        [InlineData("H", "V")]
        [InlineData("V", "H")]
        public void XlinesBoundAnArea(string first, string second)
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Run(session, "XLINE", first, P(0, 0), P(100, 100), Enter);
            Run(session, "XLINE", second, P(0, 0), P(100, 100), Enter);

            Pick(session, 50, 50);

            Same(Hatch(document), 1, 0, 0, 100, 100);
        }

        [Fact]
        public void RaysBoundAnAreaAndTheHatchFollowsOne()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Run(session, "RAY", P(0, 0), P(100, 0), Enter);
            Run(session, "RAY", P(0, 0), P(0, 100), Enter);
            Run(session, "LINE", P(100, 0), P(100, 100), P(0, 100), Enter);
            string line = Last(document).Handle;

            Pick(session, 50, 50);

            Same(Hatch(document), 1, 0, 0, 100, 100);

            Run(session, "STRETCH", "C", P(90, 90), P(110, 110), Enter, P(100, 100), P(100, 120));

            Assert.NotNull(line);
            Assert.True(Hatch(document).Associative);
        }

        [Fact]
        public void AnXlineSplitsAnArea()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Rectangle(session, 0, 0, 100, 100);
            Run(session, "XLINE", "V", P(50, 0), Enter);
            string xline = Last(document).Handle;

            Pick(session, 20, 20);

            Same(Hatch(document), 1, 0, 0, 50, 100);

            Run(session, "MOVE", new[] { xline }, Enter, P(0, 0), P(10, 0));

            Same(Hatch(document), 1, 0, 0, 60, 100);
        }

        [Fact]
        public void AnXlineInABlockSplitsAnArea()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Run(session, "XLINE", "V", P(50, 0), Enter);
            Run(session, "-BLOCK", "BX", P(0, 0), new[] { Last(document).Handle }, Enter);
            Run(session, "-INSERT", "BX", P(0, 0), "1", "1", "0");
            Assert.IsType<DxfBlockReference>(Last(document));
            Rectangle(session, 0, 0, 100, 100);

            Pick(session, 20, 20);

            Same(Hatch(document), 1, 0, 0, 50, 100);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ARegionInABlockIsHatched(bool picked)
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Rectangle(session, 0, 0, 100, 100);
            Region(document, session);
            Run(session, "-BLOCK", "BR", P(0, 0), new[] { Last(document).Handle }, Enter);
            Run(session, "-INSERT", "BR", P(0, 0), "1", "1", "0");

            if (picked)
            {
                Pick(session, 50, 50);
            }
            else
            {
                Select(session, Last(document).Handle);
            }

            Same(Hatch(document), 1, 0, 0, 100, 100);
        }

        [Fact]
        public void ASolidIsNoIsland()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Rectangle(session, 0, 0, 100, 100);
            Run(session, "SOLID", P(30, 30), P(70, 30), P(30, 70), P(70, 70), Enter);

            Pick(session, 10, 10);

            Same(Hatch(document), 1, 0, 0, 100, 100);
        }

        [Theory]
        [InlineData("WIPEOUT", 10, 2, 0, 100)]
        [InlineData("WIPEOUT", 50, 1, 30, 70)]
        [InlineData("3DPOLY", 10, 2, 0, 100)]
        [InlineData("3DPOLY", 50, 1, 30, 70)]
        public void AWipeoutAndAFlatThreeDPolylineBound(string command, double at, int loops, double min, double max)
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Rectangle(session, 0, 0, 100, 100);
            Run(session, command, P(30, 30), P(70, 30), P(70, 70), P(30, 70), "C");

            Pick(session, at, at);

            Same(Hatch(document), loops, min, min, max, max);
        }

        [Theory]
        [InlineData("WIPEOUT")]
        [InlineData("3DPOLY")]
        public void AWipeoutAndAFlatThreeDPolylineAreSelected(string command)
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Run(session, command, P(30, 30), P(70, 30), P(70, 70), P(30, 70), "C");

            Select(session, Last(document).Handle);

            Same(Hatch(document), 1, 30, 30, 70, 70);
        }

        [Theory]
        [InlineData(5.0, 5.0, 1)]
        [InlineData(0.0, 10.0, 0)]
        public void AThreeDPolylineBoundsOnlyWhereItIsLevel(double near, double far, int hatches)
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            var polyline = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, near),
                    new GeoPoint3(100, 0, near),
                    new GeoPoint3(100, 100, far),
                    new GeoPoint3(0, 100, far),
                },
                true
            );
            document.Database.ModelSpace.AppendEntity(polyline);
            document = CadDocument.From(document.Database, "level.dxf");
            session = Session(document);
            session.Tolerance = Tolerance.Default;

            Pick(session, 50, 50);

            Assert.Equal(hatches, document.ModelSpace.Block.OfType<DxfHatch>().Count());
        }

        private static (CadDocument Doc, CadCommandSession Session, string Rectangle, string Dimension) Dimensioned()
        {
            (CadDocument document, CadCommandSession session) = Drawing();
            Rectangle(session, 0, 0, 200, 200);
            string rectangle = Last(document).Handle;
            Run(session, "DIMALIGNED", P(20, 100), P(180, 100), P(100, 140));
            return (document, session, rectangle, Last(document).Handle);
        }

        private static void WordsAreAnIsland(DxfHatch hatch)
        {
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox, hatch.LoopTypeAt(1));
        }

        [Fact]
        public void TheWordsOfADimensionAreAnIslandOfAPick()
        {
            (CadDocument document, CadCommandSession session, _, _) = Dimensioned();

            Pick(session, 50, 50);

            WordsAreAnIsland(Hatch(document));
        }

        [Fact]
        public void TheWordsOfADimensionAreAnIslandOfASelectionAndFollowIt()
        {
            (CadDocument document, CadCommandSession session, string rectangle, string dimension) = Dimensioned();

            Select(session, rectangle, dimension);

            WordsAreAnIsland(Hatch(document));

            Run(session, "MOVE", new[] { dimension }, Enter, P(0, 0), P(0, 10));

            DxfHatch hatch = Hatch(document);
            WordsAreAnIsland(hatch);
            Assert.True(hatch.Associative);
        }

        [Fact]
        public void ADimensionAloneBoundsNothing()
        {
            (CadDocument document, CadCommandSession session, _, string dimension) = Dimensioned();

            Select(session, dimension);

            Assert.Empty(document.ModelSpace.Block.OfType<DxfHatch>());
        }
    }
}
