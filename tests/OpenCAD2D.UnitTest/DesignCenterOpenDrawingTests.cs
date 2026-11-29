using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DesignCenter's Open Drawings tab keeps a <see cref="CadDesignCenterDrawing"/> while the palette stays on the tab. A block
    /// copied out of an open drawing is the block as the drawing holds it when it is copied, not as it was when the tab was
    /// filled: a block redefined in the meantime comes over as redefined, one the drawing no longer has is not listed.
    /// </summary>
    public sealed class DesignCenterOpenDrawingTests
    {
        /// <summary>A drawing with the block TREE, a line 10 long, and in model space a line 25 long to redefine it with.</summary>
        private static CadDocument Library(out string longLine)
        {
            var database = new DxfDatabase("AC1027");
            var tree = new DxfBlockTableRecord { Name = "TREE", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(tree);
            tree.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var longer = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(25, 0, 0));
            database.ModelSpace.AppendEntity(longer);
            longLine = longer.Handle;
            return CadDocument.From(database, "library.dxf");
        }

        private static CadDocument Site() => CadDocument.From(CadTemplate.CreateMetric(), "site.dxf");

        private static double LengthOfTree(CadDocument document) =>
            Assert.Single(document.Database.BlockTable["TREE"].OfType<DxfLine>()).EndPoint.X;

        [Fact]
        public void ABlockRedefinedInTheOpenDrawing_IsCopiedAsRedefined_NotFromTheCopyReadWhenTheTabWasFilled()
        {
            CadDocument library = Library(out string longLine);
            CadDesignCenterDrawing open = CadDesignCenterDrawing.Of(library, "library.dxf");
            CadDocument first = Site();
            CadDesignCenter.Add(first, open, CadDesignCenterKind.Blocks, new[] { "TREE" });
            Assert.Equal(10.0, LengthOfTree(first), 9);

            Run(Session(library), "-BLOCK", "TREE", "Yes", "0,0", new[] { longLine }, Enter);
            Assert.Equal(25.0, LengthOfTree(library), 9);

            CadDocument second = Site();
            CadDesignCenter.Add(second, open, CadDesignCenterKind.Blocks, new[] { "TREE" });

            Assert.Equal(25.0, LengthOfTree(second), 9);
        }

        [Fact]
        public void ABlockCopiedTwiceWithNoChangeBetween_IsReadFromTheSameCopy()
        {
            CadDocument library = Library(out _);
            CadDesignCenterDrawing open = CadDesignCenterDrawing.Of(library, "library.dxf");

            DxfDatabase first = open.WorkingCopy();
            DxfDatabase second = open.WorkingCopy();

            Assert.Same(first, second);
        }

        [Fact]
        public void TheBlocksListed_AreThoseTheDrawingHoldsNow()
        {
            CadDocument library = Library(out string longLine);
            CadDesignCenterDrawing open = CadDesignCenterDrawing.Of(library, "library.dxf");
            Assert.Equal(new[] { "TREE" }, open.Items(CadDesignCenterKind.Blocks).Select(i => i.Name));

            Run(Session(library), "-BLOCK", "SHRUB", "0,0", new[] { longLine }, Enter);
            Assert.Equal(new[] { "SHRUB", "TREE" }, open.Items(CadDesignCenterKind.Blocks).Select(i => i.Name));

            Assert.True(library.Undo());
            Assert.Equal(new[] { "TREE" }, open.Items(CadDesignCenterKind.Blocks).Select(i => i.Name));
        }
    }
}
