using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The walk of a drawing stops placing entities at its cap, and says which references it refused.</summary>
    public class FlattenEntityCapTests
    {
        /// <summary>
        /// A block of 40 lines, <paramref name="levels"/> levels of blocks of 40 references to the one below, and one reference
        /// to the top block in model space: 40 to the power of <paramref name="levels"/> + 1 lines when walked in full.
        /// </summary>
        private static CadDocument Nested(int levels)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "nested.dxf");
            DxfDatabase db = document.Database;
            var below = new DxfBlockTableRecord { Name = "B0", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(below);

            for (int i = 0; i < 40; i++)
            {
                below.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
            }

            for (int level = 1; level <= levels; level++)
            {
                var block = new DxfBlockTableRecord { Name = "B" + level, Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(block);

                for (int i = 0; i < 40; i++)
                {
                    block.AppendEntity(new DxfBlockReference(new GeoPoint3(i * 20, 0, 0), below));
                }

                below = block;
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), below));
            return document;
        }

        [Fact]
        public void BlocksNestedThreeDeepOfFortyReferences_AreWalkedToTheCapAndNoFurther()
        {
            CadDocument document = Nested(3);

            CadFlatDrawing flat = CadFlatten.WalkAtMost(document, null, 5000);

            // The references met after the cap are left as one entity each, a few hundred at most.
            Assert.InRange(flat.Entities.Count, 5000, 6000);
            Assert.NotEmpty(flat.Report.Refused);
            Assert.Contains(flat.Report.Refused, text => text.Contains("5 000 entities"));
        }

        [Fact]
        public void ADrawingUnderTheCap_IsWalkedInFull_AndRefusesNothing()
        {
            CadDocument document = Nested(2);

            CadFlatDrawing flat = CadFlatten.Walk(document, null);

            Assert.Equal(64000, flat.Entities.Count);
            Assert.Empty(flat.Report.Refused);
        }

        [Fact]
        public void BlocksNestedFourDeepOfFortyReferences_ReturnWithinTheCap_NotOutOfMemory()
        {
            CadDocument document = Nested(4);

            CadFlatDrawing flat = CadFlatten.WalkAtMost(document, null, 20000);

            Assert.InRange(flat.Entities.Count, 20000, 21000);
            Assert.NotEmpty(flat.Report.Refused);
        }
    }
}
