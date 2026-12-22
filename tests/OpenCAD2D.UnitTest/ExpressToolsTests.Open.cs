using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public partial class ExpressToolsTests
    {
        // NCOPY ----------------------------------------------------------------------------------------------------------

        // AutoCAD 2021: under a MINSERT on the layer REF a line on layer 0 stays on layer 0.
        [Fact]
        public void NCopy_KeepsLayerZeroAndByBlockUnderAMinsert()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "REF" });
            DxfLine line = Line(0, 0, 10, 0);
            line.Color = DxfColor.ByBlock;
            DxfBlockTableRecord block = Block(document, "M", line);
            var array = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), block, 2, 2, 20, 20) { Layer = "REF" };
            Add(document, array);

            Run(Session(document), "NCOPY", P(5, 0), Enter, "0,0", "0,500");

            DxfLine copy = Assert.Single(Lines(document));
            Assert.Equal("0", copy.Layer);
            Assert.Equal(DxfColor.ByBlock, copy.Color);
        }

        private static string Picked(Func<CadDocument, DxfEntity> make, double x, double y)
        {
            CadDocument document = Metric();
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), Block(document, "K", make(document)));
            Add(document, insert);
            return document.FindNestedObject(insert, P(x, y), 1.0)?.Entity.GetType().Name ?? "none";
        }

        // AutoCAD 2021: a polyline 20 wide is picked 10 off its centre line, on its border, and not 8 off.
        [Theory]
        [InlineData(10.0, "DxfPolyline")]
        [InlineData(-10.0, "DxfPolyline")]
        [InlineData(8.0, "none")]
        [InlineData(12.0, "none")]
        public void NCopy_PicksAWidePolylineOnItsBorder(double y, string expected)
        {
            DxfPolyline wide = Outline(false, 0, 0, 100, 0);
            wide.SetStartWidthAt(0, 20);
            wide.SetEndWidthAt(0, 20);

            Assert.Equal(expected, Picked(_ => wide, 50, y));
        }

        [Fact]
        public void NCopy_DoesNotPickByTheEmptyCornerOfABox()
        {
            DxfSolid Solid() =>
                new DxfSolid(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(50, 0, 0),
                    new GeoPoint3(0, 50, 0),
                    new GeoPoint3(0, 50, 0)
                );
            DxfHatch Hatch()
            {
                var hatch = new DxfHatch();
                hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
                hatch.AppendLoop(
                    DxfHatchLoopTypes.External,
                    new[] { new GeoPoint2(0, 0), new GeoPoint2(50, 0), new GeoPoint2(0, 50) },
                    null
                );
                return hatch;
            }

            DxfDBText Words() =>
                new DxfDBText
                {
                    TextString = "LONGWORDS",
                    Height = 5,
                    Rotation = Math.PI / 4,
                };

            Assert.Equal("none", Picked(_ => Solid(), 45, 45));
            Assert.Equal("DxfSolid", Picked(_ => Solid(), 10, 10));
            Assert.Equal("none", Picked(_ => Hatch(), 45, 45));
            Assert.Equal("DxfHatch", Picked(_ => Hatch(), 10, 10));
            Assert.Equal("none", Picked(_ => Words(), 2, 25));
            Assert.Equal("DxfDBText", Picked(_ => Words(), 8, 12));
        }

        // FLATTEN --------------------------------------------------------------------------------------------------------

        private static DxfHatch TiltedHatch()
        {
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(10, 0), new GeoPoint2(10, 10) },
                null
            );
            hatch.Normal = new GeoVector3(0, 0.6, 0.8);
            return hatch;
        }

        [Theory]
        [InlineData(true, 1)]
        [InlineData(false, 0)]
        public void Flatten_MakesNoCopyThatWouldGainNothing(bool withLine, int copies)
        {
            CadDocument document = Blank();
            var content = new List<DxfEntity> { TiltedHatch() };

            if (withLine)
            {
                content.Add(Line(0, 0, 10, 0, 0, 5));
            }

            DxfBlockTableRecord block = Block(document, "BH", content.ToArray());
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            Add(document, insert);

            for (int run = 0; run < 3; run++)
            {
                CadCommandSession session = Session(document);
                Run(session, "FLATTEN", new[] { insert.Handle }, Enter, Enter);
                Assert.Contains("1 object(s) could not be flattened.", session.History);
            }

            Assert.Equal(withLine ? "BH-flat-1" : "BH", insert.Name);
            Assert.Equal(copies, document.Database.BlockTable.Count(b => b.Name.Contains("-flat-")));
        }

        // BLOCKREPLACE ---------------------------------------------------------------------------------------------------

        [Fact]
        public void BlockReplace_SaysWhenTheBlockCouldNotBePurged()
        {
            CadDocument document = TwoBlocks(out _, out _);
            CadCommandSession session = Session(document);

            Run(session, "BLOCKREPLACE", "OLD", "NEW", "Y");

            Assert.Contains("Block OLD is still referenced and was not purged.", session.History);
            Assert.True(document.Database.BlockTable.Has("OLD"));
        }
    }

    /// <summary>NCOPY's pick among many references, timed.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class ExpressToolsSpeedTests
    {
        // 5 000 references of a block of 20 lines in one block: only those at the point are gone into.
        [Fact]
        [Trait("Category", "Timing")]
        public void NCopy_PicksAmongManyReferences()
        {
            CadDocument document = Blank();
            var inner = new DxfBlockTableRecord { Name = "IN" };
            document.Database.BlockTable.Add(inner);

            for (int i = 0; i < 20; i++)
            {
                inner.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(8, i, 0)));
            }

            var holder = new DxfBlockTableRecord { Name = "HOLD" };
            document.Database.BlockTable.Add(holder);

            for (int i = 0; i < 5000; i++)
            {
                holder.AppendEntity(new DxfBlockReference(new GeoPoint3(i % 100 * 30, i / 100 * 30, 0), inner));
            }

            var top = new DxfBlockReference(new GeoPoint3(0, 0, 0), holder);
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, top));
            Assert.NotNull(document.FindNestedObject(top, new GeoPoint2(34, 35), 1.0));
            var clock = Stopwatch.StartNew();

            for (int i = 0; i < 5; i++)
            {
                Assert.NotNull(document.FindNestedObject(top, new GeoPoint2(34, 35), 1.0));
            }

            Assert.True(clock.ElapsedMilliseconds < 500, clock.ElapsedMilliseconds / 5 + " ms a pick");
        }
    }
}
