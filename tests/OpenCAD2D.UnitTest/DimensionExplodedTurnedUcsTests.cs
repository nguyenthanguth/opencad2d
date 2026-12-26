using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A dimension DIMASSOC 0 makes as parts in a turned UCS is laid out along its axes, as the dimension made under DIMASSOC 2
    /// and exploded is.
    /// </summary>
    public class DimensionExplodedTurnedUcsTests
    {
        private static List<DxfEntity> Made(int dimassoc)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "turned.dxf");
            StandardCurrent(document.Database);
            document.Database.DimAssoc = dimassoc;
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30");
            Run(session, "DIMTIH", "1");

            if (dimassoc == 0)
            {
                Run(session, "DIMALIGNED", "0,0", "0,10", "-4,5", Enter);
            }
            else
            {
                Run(session, "DIMALIGNED", "0,0", "0,10", "-4,5");
                DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
                Run(session, "EXPLODE", new[] { dimension.Handle }, Enter);
            }

            return document.ModelSpace.Block.Where(e => !e.IsErased).ToList();
        }

        [Fact]
        public void NothingOfTheDimensionDrawnOnTheWayIsKept()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "turned.dxf");
            StandardCurrent(document.Database);
            document.Database.DimAssoc = 0;
            int blocks = document.Database.BlockTable.Count();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30");
            Run(session, "DIMALIGNED", "0,0", "0,10", "-4,5", Enter);
            int made = document.ModelSpace.Block.Count(e => !e.IsErased);

            Run(session, "U");
            Assert.DoesNotContain(document.ModelSpace.Block, e => !e.IsErased);
            Run(session, "REDO");

            Assert.Equal(made, document.ModelSpace.Block.Count(e => !e.IsErased));
            Assert.Equal(blocks, document.Database.BlockTable.Count());
            Assert.DoesNotContain(document.ModelSpace.Block, e => !e.IsErased && e is DxfDimension);
            string folder = System.Environment.GetEnvironmentVariable("D2_SAVE");

            if (!string.IsNullOrEmpty(folder))
            {
                document.Database.Save(System.IO.Path.Combine(folder, "turned.dxf"));
            }
        }

        [Fact]
        public void ThePartsAreThoseOfTheDimensionDrawnInTheUcs()
        {
            List<DxfEntity> parts = Made(0);
            List<DxfEntity> expected = Made(2);

            Assert.Empty(parts.OfType<DxfDimension>());
            DxfMText words = parts.OfType<DxfMText>().Single();
            DxfMText wanted = expected.OfType<DxfMText>().Single();
            Assert.Equal(wanted.Rotation, words.Rotation, 6);
            Assert.Equal(wanted.Location.X, words.Location.X, 6);
            Assert.Equal(wanted.Location.Y, words.Location.Y, 6);
            Assert.Equal(expected.OfType<DxfLine>().Count(), parts.OfType<DxfLine>().Count());
        }
    }
}
