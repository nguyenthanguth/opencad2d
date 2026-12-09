using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// WPF Rename dialog parity tests for audit51 package un51b (row 12).
    /// </summary>
    public sealed class Audit51Un51bWpfTests
    {
        [Fact]
        public void Row12_RenameViewModel_RefusesReservedAndProtectedTargetNames()
        {
            using (var folder = new TestFolder())
            {
                var db = new DxfDatabase("AC1027");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
                var dashed = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
                dashed.SetDashLengthAt(0, 12.5);
                dashed.SetDashLengthAt(1, -6.25);
                db.LinetypeTable.Add(dashed);

                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("reserved.dxf", db)));
                Assert.True(CadTableStyleEditor.Add(model.Document, "TS1", null).Succeeded);

                bool checkedAll = false;
                model.ShowRename = dialog =>
                {
                    // Layer -> "0" must be refused immediately in the dialog.
                    dialog.Kind = "Layers";
                    dialog.Item = "WALLS";
                    dialog.NewName = "0";
                    Assert.False(dialog.RenameTo());
                    Assert.Equal("\"0\" already exists.", dialog.Message);

                    // Linetype -> "Continuous", "ByLayer", "ByBlock" must be refused immediately.
                    dialog.Kind = "Linetypes";
                    dialog.Item = "DASHED";
                    dialog.NewName = "Continuous";
                    Assert.False(dialog.RenameTo());
                    Assert.Equal("\"Continuous\" already exists.", dialog.Message);

                    dialog.NewName = "ByLayer";
                    Assert.False(dialog.RenameTo());
                    Assert.Equal("Invalid name.", dialog.Message);

                    dialog.NewName = "ByBlock";
                    Assert.False(dialog.RenameTo());
                    Assert.Equal("Invalid name.", dialog.Message);

                    // Table style -> "Standard" must be refused immediately.
                    dialog.Kind = "Table styles";
                    dialog.Item = "TS1";
                    dialog.NewName = "Standard";
                    Assert.False(dialog.RenameTo());
                    Assert.Equal("\"Standard\" already exists.", dialog.Message);

                    // Wildcard rename to a reserved name must also be refused.
                    dialog.Kind = "Linetypes";
                    dialog.OldName = "DASH*";
                    dialog.NewName = "ByLayer";
                    Assert.False(dialog.RenameTo());
                    Assert.Equal("Invalid name.", dialog.Message);

                    checkedAll = true;
                    return false;
                };

                model.Execute("RENAME");
                Assert.True(checkedAll);
            }
        }

        [Fact]
        public void Row12_RenameViewModel_ChainedWildcardRenames_ExecuteInSafeOrderOnOk()
        {
            using (var folder = new TestFolder())
            {
                var db = new DxfDatabase("AC1027");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "AA" });
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "A" }
                );
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0)) { Layer = "AA" }
                );

                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("chain.dxf", db)));

                model.ShowRename = dialog =>
                {
                    dialog.Kind = "Layers";
                    dialog.OldName = "A*";
                    dialog.NewName = "AA*";
                    Assert.True(dialog.RenameTo());
                    Assert.Equal(new[] { "AA", "AAA" }, dialog.Items);
                    return true;
                };

                model.Execute("RENAME");

                Assert.False(model.Document.Database.LayerTable.Has("A"));
                Assert.True(model.Document.Database.LayerTable.Has("AA"));
                Assert.True(model.Document.Database.LayerTable.Has("AAA"));
                DxfLine[] lines = model.Document.ModelSpace.Block.OfType<DxfLine>().ToArray();
                Assert.Equal("AA", lines[0].Layer);
                Assert.Equal("AAA", lines[1].Layer);
            }
        }

        [Fact]
        public void Row12_RenameViewModel_ListsAndRenamesStandardTextAndDimensionStyles()
        {
            using (var folder = new TestFolder())
            {
                var db = new DxfDatabase("AC1027");
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("std-style.dxf", db)));

                model.ShowRename = dialog =>
                {
                    dialog.Kind = "Text styles";
                    Assert.Contains("Standard", dialog.Items);
                    dialog.Item = "Standard";
                    dialog.NewName = "MY_STD_TXT";
                    Assert.True(dialog.RenameTo());

                    dialog.Kind = "Dimension styles";
                    Assert.Contains("Standard", dialog.Items);
                    dialog.Item = "Standard";
                    dialog.NewName = "MY_STD_DIM";
                    Assert.True(dialog.RenameTo());
                    return true;
                };

                model.Execute("RENAME");

                Assert.True(model.Document.Database.TextStyleTable.Has("MY_STD_TXT"));
                Assert.True(model.Document.Database.DimStyleTable.Has("MY_STD_DIM"));
            }
        }
    }
}
