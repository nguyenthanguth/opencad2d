using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>BLOCKTOXREF's layers as VISRETAIN has them, and its purge, as AutoCAD 2021 leaves them.</summary>
    public partial class ExpressToolsTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void BlockToXref_Layers_FollowVisretain_AndTheUnusedOnesArePurged(bool visretain)
        {
            string folder = Path.Combine(Path.GetTempPath(), "b2x-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "DOOR.dxf");
                var door = new DxfDatabase("AC1027");
                door.LayerTable.Add(new DxfLayerTableRecord { Name = "A", ColorIndex = 1 });
                door.LayerTable.Add(new DxfLayerTableRecord { Name = "B", ColorIndex = 2 });
                DxfLine first = Line(0, 0, 10, 0);
                first.Layer = "A";
                DxfLine second = Line(0, 5, 10, 5);
                second.Layer = "B";
                door.ModelSpace.AppendEntity(first);
                door.ModelSpace.AppendEntity(second);
                door.Save(file);

                CadDocument document = Metric();
                DxfDatabase database = document.Database;
                database.LayerTable.Add(
                    new DxfLayerTableRecord
                    {
                        Name = "A",
                        ColorIndex = 3,
                        IsOff = true,
                        IsLocked = true,
                        IsPlottable = false,
                        LineWeight = DxfLineWeight.LineWeight050,
                    }
                );
                database.LayerTable.Add(
                    new DxfLayerTableRecord
                    {
                        Name = "B",
                        ColorIndex = 4,
                        IsFrozen = true,
                    }
                );
                database.Visretain = visretain;
                DxfLine a = Line(0, 0, 10, 0);
                a.Layer = "A";
                DxfLine b = Line(0, 5, 10, 5);
                b.Layer = "B";
                DxfBlockTableRecord block = Block(document, "DOOR", a, b);
                Add(document, new DxfBlockReference(new GeoPoint3(100, 100, 0), block));
                CadCommandSession session = Session(document);

                Run(session, "BLOCKTOXREF", "DOOR", file, Enter);

                Assert.False(database.LayerTable.Has("A"));
                Assert.False(database.LayerTable.Has("B"));
                DxfLayerTableRecord xa = database.LayerTable["DOOR|A"];
                DxfLayerTableRecord xb = database.LayerTable["DOOR|B"];
                Assert.Equal(visretain ? 3 : 1, xa.ColorIndex);
                Assert.Equal(visretain, xa.IsOff);
                Assert.Equal(visretain, xa.IsLocked);
                Assert.Equal(!visretain, xa.IsPlottable);
                Assert.Equal(visretain ? 4 : 2, xb.ColorIndex);
                Assert.Equal(visretain, xb.IsFrozen);
                Assert.True(document.Undo());
                Assert.True(document.Database.LayerTable.Has("A"));
                Assert.False(document.Database.LayerTable.Has("DOOR|A"));
                Assert.True(document.Redo());
                Assert.False(document.Database.LayerTable.Has("A"));
                Assert.Equal(visretain ? 3 : 1, document.Database.LayerTable["DOOR|A"].ColorIndex);
                AssertReopens(document);

                Run(session, "(command \"-XREF\" \"R\" \"DOOR\")");
                Assert.Equal(visretain ? 3 : 1, document.Database.LayerTable["DOOR|A"].ColorIndex);
                Assert.Equal(visretain, document.Database.LayerTable["DOOR|B"].IsFrozen);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
