using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An annotative dimension brought from another drawing has a picture of its own at every scale: each context names a block
    /// the drawing has, and no two the same one, as AutoCAD 2021 asks ("Invalid dimension block name.").
    /// </summary>
    public class DimensionCopiedRoutesTests
    {
        private static DxfDimension Dimension(CadDocument document)
        {
            document.Database.Cannoscale = "1:50";
            CadCommandSession session = Run(Session(document), "DIMLINEAR", P(0, 0), P(2000, 0), P(1000, 400));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Run(Run(session, "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:100"), Enter);
            return dimension;
        }

        private static void HasItsOwnPictures(DxfDatabase database, DxfDimension dimension)
        {
            List<string> names = CadCommands
                .ReadAnnotationScaleContexts(dimension)
                .Select(c =>
                    CadCommands.ReadContextValues(c.Item, "AcDbDimensionObjectContextData", new[] { 2 })[2].Trim()
                )
                .ToList();
            Assert.Equal(2, names.Count);
            Assert.Equal(2, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(names, n => Assert.True(database.BlockTable.Has(n), n + " is not there"));
        }

        [Theory]
        [InlineData("Save")]
        [InlineData("Discard")]
        public void RefEditKeepsABlocksDimensionsWithAPictureForEachScale(string close)
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            DxfDimension dimension = Dimension(document);
            Run(Session(document), "-BLOCK", "B", P(0, 0), new[] { dimension.Handle }, Enter);
            Run(Session(document), "-INSERT", "B", P(0, 0), "1", "1", "0");
            Run(Session(document), "-REFEDIT", P(1000, 400), "O", "A", "REFCLOSE", close);
            DxfDimension kept = Assert.Single(document.Database.BlockTable["B"].OfType<DxfDimension>(), d =>
                !d.IsErased
            );
            HasItsOwnPictures(document.Database, kept);
        }

        [Fact]
        public void RefEditShowsAWorkingSetsDimensionsWithAPictureForEachScale()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            DxfDimension dimension = Dimension(document);
            Run(Session(document), "-BLOCK", "B", P(0, 0), new[] { dimension.Handle }, Enter);
            Run(Session(document), "-INSERT", "B", P(0, 0), "1", "1", "0");
            Run(Session(document), "-REFEDIT", P(1000, 400), "O", "A");
            DxfDimension edited = Assert.Single(All<DxfDimension>(document.ModelSpace));
            HasItsOwnPictures(document.Database, edited);
        }
    }
}
