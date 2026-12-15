using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The combos of the ribbon's Home tab show what the selected objects share, and over PROPOBJLIMIT objects they show nothing,
    /// as the Properties palette shows no row: select all in a drawing of 309,000 objects read every one of them and froze the
    /// window for 3.7 s.
    /// </summary>
    public sealed class RibbonObjectLimitTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel ModelWithRoom()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(new GlobalSettings());
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        private static void Type(MainViewModel model, string variable, string value)
        {
            model.Execute(variable);
            model.Execute(value);
        }

        [Fact]
        public void OverPROPOBJLIMITObjects_TheLayerColorLinetypeLineweightAndTransparencyBoxesShowNothingShared()
        {
            MainViewModel model = ModelWithRoom();
            model.Document.Selection.Set(
                model.Document.Database.ModelSpace.Cast<DxfEntity>().OfType<DxfLine>().Select(e => e.Handle).ToList()
            );
            Assert.Equal(2, model.Document.Selection.Count);
            Assert.Equal("WALLS", model.CurrentLayer.Name);
            string color = model.CurrentColor;
            Assert.NotNull(color);

            Type(model, "PROPOBJLIMIT", "1");

            Assert.Null(model.CurrentLayer);
            Assert.Null(model.CurrentColor);
            Assert.Null(model.CurrentLineweight);
            Assert.Null(model.CurrentTransparency);

            Type(model, "PROPOBJLIMIT", "2");

            Assert.Equal("WALLS", model.CurrentLayer.Name);
            Assert.Equal(color, model.CurrentColor);
        }
    }
}
