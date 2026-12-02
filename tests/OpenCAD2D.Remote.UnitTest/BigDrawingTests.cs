using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>The generator of large drawings the tests of Plan L share: the same drawing every time, of the size the spec asks.</summary>
    public class BigDrawingTests
    {
        [Fact]
        public void TwoCallsWithTheSameSpec_GiveTheSameDxfTextByteForByte()
        {
            string first = BigDrawing.Make(BigDrawingSpec.Small).ToText();
            string second = BigDrawing.Make(BigDrawingSpec.Small).ToText();

            Assert.True(first.Length > 100000, "a drawing of this size writes a long text: " + first.Length);
            Assert.Equal(first, second);
        }

        [Fact]
        public void TwoCallsWithASeed_GiveTheSameText_AndAnotherSeedGivesAnother()
        {
            BigDrawingSpec Seeded(int seed)
            {
                BigDrawingSpec spec = BigDrawingSpec.Small;
                spec.Seed = seed;
                return spec;
            }

            string one = BigDrawing.Make(Seeded(7)).ToText();

            Assert.Equal(one, BigDrawing.Make(Seeded(7)).ToText());
            Assert.NotEqual(one, BigDrawing.Make(Seeded(8)).ToText());
            Assert.NotEqual(one, BigDrawing.Make(Seeded(0)).ToText());
        }

        [Fact]
        public void TheSmallDrawing_HasTheCountsTheSpecGives()
        {
            DxfDatabase db = BigDrawing.Make(BigDrawingSpec.Small);
            DxfEntity[] model = db.ModelSpace.Where(e => !e.IsErased).ToArray();

            Assert.Equal(200 + 20, model.Length);
            Assert.Equal(20, model.OfType<DxfBlockReference>().Count());
            Assert.Equal(34, model.OfType<DxfLine>().Count());
            Assert.Equal(34, model.OfType<DxfCircle>().Count());
            Assert.Equal(33, model.OfType<DxfDBText>().Count());
            Assert.Equal(33, model.OfType<DxfMText>().Count());
            Assert.Equal(33, model.OfType<DxfDimension>().Count());
            Assert.Equal(33, model.OfType<DxfHatch>().Count());
            Assert.Equal(
                5,
                db.LayerTable.Count(l => l.Name.StartsWith("L", StringComparison.Ordinal) && l.Name.Length == 4)
            );
            Assert.Equal(
                new[] { "L000", "L001", "L002", "L003", "L004" },
                model.Select(e => e.Layer).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray()
            );
            Assert.Equal(50, db.BlockTable.Count(b => b.Name.StartsWith("B", StringComparison.Ordinal)));
            Assert.Equal(
                new[] { "Layout1", "Sheet1" },
                db.Layouts.Where(l => !l.ModelType).Select(l => l.LayoutName).ToArray()
            );
            // The sheet's own viewport (the paper itself) and the one the generator adds on model space.
            Assert.Equal(
                2,
                db.Layouts.Single(l => l.LayoutName == "Sheet1")
                    .BlockTableRecord.OfType<DxfViewport>()
                    .Count(v => !v.IsErased)
            );
        }

        [Fact]
        public void BlocksNestAsFarAsTheDepthSays_AndNoFurther()
        {
            DxfDatabase db = BigDrawing.Make(BigDrawingSpec.Small);

            // Depth 1: the chains are two blocks long, B0000 inserts B0001, B0001 inserts nothing, B0002 inserts B0003, and so on.
            DxfBlockTableRecord[] blocks = Enumerable
                .Range(0, 50)
                .Select(i => db.BlockTable.Single(b => b.Name == BigDrawing.BlockName(i)))
                .ToArray();

            Assert.Equal(21, blocks[0].Count(e => !e.IsErased));
            Assert.Equal(
                new[] { BigDrawing.BlockName(1) },
                blocks[0].OfType<DxfBlockReference>().Select(r => r.Name).ToArray()
            );
            Assert.Equal(20, blocks[1].Count(e => !e.IsErased));
            Assert.Empty(blocks[1].OfType<DxfBlockReference>());
            Assert.Equal(
                new[] { BigDrawing.BlockName(3) },
                blocks[2].OfType<DxfBlockReference>().Select(r => r.Name).ToArray()
            );
        }

        [Fact]
        public void TheMediumDrawing_HoldsAHundredThousandEntitiesInBlocks_NestedThreeDeep()
        {
            DxfDatabase db = BigDrawing.Make(BigDrawingSpec.Medium);
            DxfBlockTableRecord[] blocks = db
                .BlockTable.Where(b => b.Name.StartsWith("B", StringComparison.Ordinal) && b.Name.Length == 5)
                .ToArray();

            Assert.Equal(2000, blocks.Length);
            Assert.Equal(100000 + 1500, blocks.Sum(b => b.Count(e => !e.IsErased)));
            Assert.Equal(2200, db.ModelSpace.Count(e => !e.IsErased));
            Assert.Equal(
                new[] { "Layout1", "Sheet1", "Sheet2" },
                db.Layouts.Where(l => !l.ModelType).Select(l => l.LayoutName).ToArray()
            );
            DxfBlockTableRecord first = blocks.Single(b => b.Name == "B0000");
            DxfBlockTableRecord fourth = blocks.Single(b => b.Name == "B0003");

            Assert.Single(first.OfType<DxfBlockReference>());
            Assert.Empty(fourth.OfType<DxfBlockReference>());
        }

        [Fact]
        public void ASpecWithNoBlocksAndNoInserts_IsADrawingOfModelEntitiesAlone()
        {
            DxfDatabase db = BigDrawing.Make(new BigDrawingSpec { ModelEntities = 12 });

            Assert.Equal(12, db.ModelSpace.Count(e => !e.IsErased));
            Assert.All(db.ModelSpace, e => Assert.Equal("0", e.Layer));
        }

        [Fact]
        public void ABadSpec_IsRefused()
        {
            Assert.Throws<ArgumentNullException>(() => BigDrawing.Make(null));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                BigDrawing.Make(new BigDrawingSpec { ModelEntities = -1 })
            );
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                BigDrawing.Make(new BigDrawingSpec { InsertsInModel = 3 })
            );
        }
    }
}
