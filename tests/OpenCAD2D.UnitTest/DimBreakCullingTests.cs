using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DIMBREAK Auto leaves out the objects whose box does not meet the dimension's, which must never be one that can break it:
    /// a block holding a short line far away and an xline (or a ray) based far away that runs through the dimension breaks it as that xline alone does.
    /// </summary>
    public class DimBreakCullingTests
    {
        private static CadDocument WithDimension(out string handle)
        {
            CadDocument document = Blank();
            Run(Session(document), "DLI", P(0, 0), P(100, 0), P(50, -30));
            handle = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;
            return document;
        }

        private static List<string> Picture(CadDocument document) =>
            Assert
                .Single(All<DxfRotatedDimension>(document.ModelSpace))
                .DimBlock.OfType<DxfLine>()
                .Where(l => !l.IsErased && l.Layer != "Defpoints")
                .Select(l =>
                    string.Join(
                        ",",
                        new[] { l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y }.Select(v =>
                            v.ToString("R", CultureInfo.InvariantCulture)
                        )
                    )
                )
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ABlockHoldingAnInfiniteLineThroughTheDimension_BreaksItAsTheLineAloneDoes(bool ray)
        {
            DxfEntity Infinite() =>
                ray
                    ? new DxfRay { BasePoint = new GeoPoint3(5000, -15, 0), UnitDir = new GeoVector3(-1, 0, 0) }
                    : (DxfEntity)
                        new DxfXline { BasePoint = new GeoPoint3(5000, -15, 0), UnitDir = new GeoVector3(1, 0, 0) };

            CadDocument alone = WithDimension(out string aloneHandle);
            alone.Database.ModelSpace.AppendEntity(Infinite());
            CadDocument inBlock = WithDimension(out string blockHandle);
            var block = new DxfBlockTableRecord { Name = "FAR" };
            inBlock.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(10000, 10000, 0), new GeoPoint3(10010, 10000, 0)));
            block.AppendEntity(Infinite());
            inBlock.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));

            int unbroken = Picture(alone).Count;
            Run(Session(alone), "DIMBREAK", new[] { aloneHandle }, Enter);
            Run(Session(inBlock), "DIMBREAK", new[] { blockHandle }, Enter);

            List<string> expected = Picture(alone);
            Assert.True(expected.Count > unbroken, "the line must break the dimension");
            Assert.Equal(expected, Picture(inBlock));
        }

        private static CadDocument ThreeCrossingDimensions(out string[] handles)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            Run(session, "DLI", P(30, -50), P(30, 40), P(-20, 0));
            Run(session, "DLI", P(70, -50), P(70, 40), P(120, 0));
            document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(-30, -15, 0), new GeoPoint3(130, -15, 0))
            );
            handles = All<DxfRotatedDimension>(document.ModelSpace).Select(d => d.Handle).ToArray();
            Assert.Equal(3, handles.Length);
            return document;
        }

        private static List<string> Pictures(CadDocument document) =>
            All<DxfRotatedDimension>(document.ModelSpace)
                .OrderBy(d => d.Handle, StringComparer.Ordinal)
                .SelectMany(d =>
                    d.DimBlock.OfType<DxfLine>()
                        .Where(l => !l.IsErased && l.Layer != "Defpoints")
                        .Select(l =>
                            d.Handle
                            + ":"
                            + string.Join(
                                ",",
                                new[] { l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y }.Select(v =>
                                    v.ToString("R", CultureInfo.InvariantCulture)
                                )
                            )
                        )
                        .OrderBy(x => x, StringComparer.Ordinal)
                )
                .ToList();

        [Fact]
        public void DimbreakMultipleAtTheObjectsOfTheSpace_BreaksEachDimensionAsOneAtATimeDoes()
        {
            CadDocument one = ThreeCrossingDimensions(out string[] oneHandles);
            CadDocument many = ThreeCrossingDimensions(out string[] manyHandles);
            Assert.Equal(oneHandles, manyHandles);
            List<string> unbroken = Pictures(many);

            foreach (string handle in oneHandles)
            {
                Run(Session(one), "DIMBREAK", new[] { handle }, Enter);
            }

            CadCommandSession session = Session(many);
            Run(session, "DIMBREAK", "M", manyHandles, Enter);
            Run(session, Enter);

            Assert.NotEqual(unbroken, Pictures(many));
            Assert.Equal(Pictures(one), Pictures(many));
        }
    }
}
