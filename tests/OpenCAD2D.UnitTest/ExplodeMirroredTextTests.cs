using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXPLODE of an INSERT mirrored by its X factor leaves its TEXT readable, as AutoCAD 2021 does with MIRRTEXT 0
    /// (accoreconsole): a TEXT on the left of its baseline as one held by another point.
    /// </summary>
    public class ExplodeMirroredTextTests
    {
        [Theory]
        [InlineData(DxfTextHorizontalMode.TextLeft)]
        [InlineData(DxfTextHorizontalMode.TextRight)]
        public void TheWordsReadFromLeftToRight(DxfTextHorizontalMode mode)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "mirror.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var block = new DxfBlockTableRecord { Name = "M", Units = DxfUnits.Millimeters };
            document.Database.BlockTable.Add(block);
            var text = new DxfDBText { TextString = "Left", Height = 2.5 };

            if (mode != DxfTextHorizontalMode.TextLeft)
            {
                text.HorizontalMode = mode;
                text.AlignmentPoint = new GeoPoint3(20, 0, 0);
            }

            block.AppendEntity(text);
            var insert = new DxfBlockReference(new GeoPoint3(100, 0, 0), block)
            {
                ScaleFactors = new GeoVector3(-1, 1, 1),
            };
            document.ModelSpace.Block.AppendEntity(insert);

            Run(Session(document), "EXPLODE", new[] { insert.Handle }, Enter);

            DxfDBText made = document.ModelSpace.Block.OfType<DxfDBText>().Single();
            Assert.Equal(1.0, made.Normal.Z, 9);
            Assert.False(made.IsMirroredInX);
        }
    }
}
