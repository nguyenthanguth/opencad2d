using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A multiline of a block inserted exploded (<c>-INSERT *name</c>), which AutoCAD 2021 keeps a multiline.</summary>
    public class InsertExplodedMultilineTests
    {
        [Fact]
        public void AMultilineOfABlockInsertedExploded_IsKept()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            DxfDatabase db = document.Database;
            var block = new DxfBlockTableRecord { Name = "WALLS", Units = DxfUnits.Millimeters };
            db.BlockTable.Add(block);
            var builder = new DxfMlineBuilder(db.AddMlineStyle("HALF", new DxfMlineStyleSettings()));
            builder.Points.Add(new GeoPoint3(0, 0, 0));
            builder.Points.Add(new GeoPoint3(30, 0, 0));
            block.AppendEntity(builder.Build());

            Run(Session(document), "-INSERT", "*WALLS", "100,0", "2", "0");

            DxfUnknownEntity mline = Assert.Single(All<DxfUnknownEntity>(document.ModelSpace));
            Assert.Equal("MLINE", mline.DxfName);
            Assert.Equal(160.0, mline.Explode().Cast<DxfLine>().Max(line => line.EndPoint.X), 6);
        }
    }
}
