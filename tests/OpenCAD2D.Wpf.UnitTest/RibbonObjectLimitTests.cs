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

        private MainViewModel Opened(DxfDatabase db)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(new GlobalSettings());
            Assert.True(model.Open(_folder.Write("styles.dxf", db)));
            return model;
        }

        [Fact]
        public void OverPROPOBJLIMITObjects_TheTextStyleBoxIsBlank_AndAPickRestylesTheSelectedTexts()
        {
            var db = new DxfDatabase("AC1027");
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Notes", FileName = "txt" });
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Title", FileName = "txt" });
            db.Textstyle = "Notes";
            var handles = new System.Collections.Generic.List<string>();

            for (int i = 0; i < 3; i++)
            {
                var mtext = new DxfMText
                {
                    Contents = "T" + i,
                    TextHeight = 2.5,
                    TextStyleName = "Standard",
                    Location = new GeometryHelper.Geometry.GeoPoint3(0, i * 10, 0),
                };
                db.ModelSpace.AppendEntity(mtext);
                handles.Add(mtext.Handle);
            }

            MainViewModel model = Opened(db);
            model.Document.Selection.Set(handles);
            Assert.Equal("Standard", model.CurrentTextStyle);

            Type(model, "PROPOBJLIMIT", "2");

            // Not the drawing's current style, which a pick would then set in place of the texts' own.
            Assert.Null(model.CurrentTextStyle);

            model.CurrentTextStyle = "Title";

            Assert.All(handles, h => Assert.Equal("Title", ((DxfMText)model.Document.FindEntity(h)).TextStyleName));
            Assert.Equal("Notes", CadTextStyleEditor.Current(model.Document.Database));
            Assert.True(model.Document.Undo());
            Assert.All(handles, h => Assert.Equal("Standard", ((DxfMText)model.Document.FindEntity(h)).TextStyleName));
        }

        [Fact]
        public void OverPROPOBJLIMITObjects_TheDimensionStyleBoxIsBlank_AndAPickRestylesTheSelectedLeaders()
        {
            var db = new DxfDatabase("AC1027");
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Arch" });
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "OC_25" });
            db.Dimstyle = "Standard";
            var handles = new System.Collections.Generic.List<string>();

            for (int i = 0; i < 3; i++)
            {
                var leader = new DxfLeader { DimensionStyleName = "Arch" };
                leader.AppendVertex(new GeometryHelper.Geometry.GeoPoint3(0, i * 40, 0));
                leader.AppendVertex(new GeometryHelper.Geometry.GeoPoint3(20, i * 40 + 20, 0));
                db.ModelSpace.AppendEntity(leader);
                handles.Add(leader.Handle);
            }

            MainViewModel model = Opened(db);
            model.Document.Selection.Set(handles);
            Assert.Equal("Arch", model.CurrentDimStyle);

            Type(model, "PROPOBJLIMIT", "2");

            Assert.Null(model.CurrentDimStyle);

            model.CurrentDimStyle = "OC_25";

            Assert.All(handles, h =>
                Assert.Equal("OC_25", ((DxfLeader)model.Document.FindEntity(h)).DimensionStyleName)
            );
            Assert.Equal("Standard", CadDimStyleEditor.Current(model.Document.Database));
        }
    }
}
