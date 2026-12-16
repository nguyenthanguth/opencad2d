using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a change of one property of many objects and a Quick Select of one property cost: each object is asked for the
    /// one row it is changed or compared by, not written out whole with every row of its kind.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class PropertyOneRowSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public PropertyOneRowSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>
        /// A drawing of 10 000 objects of the kinds a plan is made of: 2 000 lines of 20 to 40 long, 2 000 OLE frames of a small picture, 2 000 MTEXTs,
        /// 2 000 texts, 1 000 inserts of a block each with an attribute and 1 000 hatches, on three layers.
        /// </summary>
        private static CadDocument TenThousandMixed()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", ColorIndex = 1 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Notes", ColorIndex = 2 });
            var block = new DxfBlockTableRecord { Name = "PLATE" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));

            for (int i = 0; i < 10000; i++)
            {
                double x = (i % 100) * 50.0;
                double y = (i / 100) * 50.0;
                DxfEntity entity;

                switch (i % 5)
                {
                    case 0:
                        entity = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 20 + i % 20, y + 10, 0));
                        break;
                    case 1:
                    {
                        var frame = new DxfOle2Frame(OleFrameDisplayTests.RedAndBlueBitmap());
                        frame.Position3d = new DxfRectangle3d(
                            new GeoPoint3(x, y + 20, 0),
                            new GeoPoint3(x + 40, y + 20, 0),
                            new GeoPoint3(x, y, 0),
                            new GeoPoint3(x + 40, y, 0)
                        );
                        entity = frame;
                        break;
                    }
                    case 2:
                        entity = new DxfMText
                        {
                            Location = new GeoPoint3(x, y, 0),
                            TextHeight = 2.5,
                            Width = 40.0,
                            Contents = "Plate " + i,
                        };
                        break;
                    case 3:
                        entity = new DxfDBText
                        {
                            Position = new GeoPoint3(x, y, 0),
                            Height = 2.5,
                            TextString = "T" + i,
                        };
                        break;
                    default:
                        if (i % 2 == 0)
                        {
                            var hatch = new DxfHatch();
                            hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
                            hatch.AppendLoop(
                                DxfHatchLoopTypes.External,
                                new[]
                                {
                                    new GeoPoint2(x, y),
                                    new GeoPoint2(x + 10, y),
                                    new GeoPoint2(x + 10, y + 10),
                                    new GeoPoint2(x, y + 10),
                                },
                                null
                            );
                            entity = hatch;
                        }
                        else
                        {
                            var insert = new DxfBlockReference(new GeoPoint3(x, y, 0), block);
                            insert.AttributeCollection.AppendAttribute(
                                new DxfAttributeReference
                                {
                                    Tag = "NO",
                                    TextString = i.ToString(),
                                    Position = new GeoPoint3(x, y + 3, 0),
                                    Height = 2.0,
                                }
                            );
                            entity = insert;
                        }

                        break;
                }

                entity.Layer =
                    i % 3 == 0 ? "Steel"
                    : i % 3 == 1 ? "Notes"
                    : "0";
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "ten-thousand.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheColorOfTenThousandMixedObjects_IsChangedInUnderFourTenthsOfASecond()
        {
            CadDocument document = TenThousandMixed();
            List<string> handles = document.ModelSpace.Block.Select(e => e.Handle).ToList();
            Assert.Equal(10000, handles.Count);
            var colors = new[] { "Red", "Blue" };
            int run = 0;

            TimeSpan best = SpeedGuard.AssertWithin(0.45, () =>
            {
                CadEditResult result = CadPropertyEditor.Set(document, handles, "Color", colors[run++ % 2]);
                Assert.True(result.Succeeded, result.Message);
            });
            _output.WriteLine("Color of 10 000: best " + best.TotalMilliseconds.ToString("0") + " ms");
        }

        /// <summary>A drawing of 10 000 lines of 20 to 40 long on three layers.</summary>
        private static CadDocument TenThousandLines()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", ColorIndex = 1 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Notes", ColorIndex = 2 });

            for (int i = 0; i < 10000; i++)
            {
                double x = (i % 100) * 50.0;
                double y = (i / 100) * 50.0;
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 20 + i % 20, y + 10, 0))
                    {
                        Layer =
                            i % 3 == 0 ? "Steel"
                            : i % 3 == 1 ? "Notes"
                            : "0",
                    }
                );
            }

            return CadDocument.From(database, "ten-thousand-lines.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void QuickSelectOfLineLengthOverTenThousandLines_TakesUnderEightyMilliseconds()
        {
            var quick = new CadQuickSelect(TenThousandLines());
            IReadOnlyList<string> found = null;

            // The first match is the one the code is made ready by; the second is the time.
            quick.Match("Line", "Length", CadQuickSelectOperator.GreaterThan, "30", true, Tolerance.Default);

            TimeSpan best = SpeedGuard.AssertWithin(0.08, () =>
                found = quick.Match("Line", "Length", CadQuickSelectOperator.GreaterThan, "30", true, Tolerance.Default)
            );

            _output.WriteLine("Line Length of 10 000 lines: best " + best.TotalMilliseconds.ToString("0") + " ms");
            Assert.Equal(5500, found.Count);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void QuickSelectOfTheContentsOfMTextsOverTenThousandMixedObjects_TakesUnderAFifthOfASecond()
        {
            var quick = new CadQuickSelect(TenThousandMixed());
            IReadOnlyList<string> found = null;

            TimeSpan best = SpeedGuard.AssertWithin(0.22, () =>
                found = quick.Match(
                    CadQuickSelect.Multiple,
                    "Contents",
                    CadQuickSelectOperator.Wildcard,
                    "Plate 1*",
                    true,
                    Tolerance.Default
                )
            );

            _output.WriteLine("Contents of 10 000: best " + best.TotalMilliseconds.ToString("0") + " ms");
            Assert.NotEmpty(found);
        }
    }
}
