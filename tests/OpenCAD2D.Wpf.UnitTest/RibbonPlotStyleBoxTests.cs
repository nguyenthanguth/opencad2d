using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Plot Style box of Home > Properties (UI-14) follows <see cref="MainViewModel"/> alone (no window, no clipboard,
    /// isolated settings): live in a drawing of named plot styles, greyed as ByColor in one plotted by colour.
    /// </summary>
    public sealed class RibbonPlotStyleBoxTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened(DxfDatabase db, string name)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write(name, db)));
            return model;
        }

        /// <summary>A drawing of named plot styles whose model layout names monochrome.stb, with two lines.</summary>
        private static DxfDatabase NamedWithTwoLines(out DxfLine first, out DxfLine second)
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));

            foreach (DxfLayout layout in db.Layouts.Where(l => l.ModelType || l.LayoutName == "Model"))
            {
                layout.CurrentStyleSheet = "monochrome.stb";
            }

            first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            second = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0));
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);
            return db;
        }

        [Fact]
        public void PlotStyleBox_IsLiveInANamedDrawing_ListsTheTable_AndSetsCplotstyleOrTheSelectedObjects()
        {
            DxfDatabase db = NamedWithTwoLines(out DxfLine first, out DxfLine second);
            MainViewModel model = Opened(db, "plot-style-box.dxf");
            string h1 = first.Handle;
            string h2 = second.Handle;

            Assert.True(model.CanChoosePlotStyle);
            Assert.Equal("ByLayer", model.CurrentPlotStyle);
            Assert.Equal(
                new[] { "ByLayer", "ByBlock", "Normal", "Style 1", "Select Plot Style..." },
                model.CurrentPlotStyleOptions
            );

            // Nothing selected: sets CPLOTSTYLE and leaves the lines alone.
            model.CurrentPlotStyle = "Style 1";
            Assert.Equal("Style 1", model.CurrentPlotStyle);
            Assert.Equal("Style 1", CadCurrentPlotStyle.Text(model.Document.Database));
            Assert.Equal(
                "ByLayer",
                CadProperties.EntityPlotStyleText(model.Document.Database, model.Document.FindEntity(h1))
            );

            // One line selected: shows its own style, and a pick sets it and not CPLOTSTYLE, in one undo step.
            model.Document.Selection.Set(new[] { h1 });
            Assert.Equal("ByLayer", model.CurrentPlotStyle);
            model.CurrentPlotStyle = "Normal";
            Assert.Equal("Normal", model.CurrentPlotStyle);
            Assert.Equal(
                "Normal",
                CadProperties.EntityPlotStyleText(model.Document.Database, model.Document.FindEntity(h1))
            );
            Assert.Equal("Style 1", CadCurrentPlotStyle.Text(model.Document.Database));

            // A style of the table, then Normal again.
            model.CurrentPlotStyle = "Style 1";
            Assert.Equal("Style 1", model.CurrentPlotStyle);
            model.CurrentPlotStyle = "Normal";

            // Two that differ: blank.
            model.Document.Selection.Set(new[] { h1, h2 });
            Assert.Null(model.CurrentPlotStyle);

            model.Document.Selection.Set(new[] { h1 });
            Assert.True(model.Document.Undo());
            Assert.Equal("Style 1", model.CurrentPlotStyle);
            Assert.True(model.Document.Undo());
            Assert.Equal("Normal", model.CurrentPlotStyle);
        }

        [Fact]
        public void PlotStyleBox_ReadsByColorForASelectionOverPropobjlimit_InADrawingPlottedByColor()
        {
            var db = new DxfDatabase("AC1027");
            var first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var second = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0));
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);
            MainViewModel model = Opened(db, "plot-style-box-limit.dxf");
            model.Execute("PROPOBJLIMIT");
            model.Execute("1");
            model.Document.Selection.Set(new[] { first.Handle, second.Handle });

            // Over the limit the boxes share nothing and are blank; the Plot Style box is not, as the drawing has one answer.
            Assert.Null(model.CurrentLineweight);
            Assert.Equal("ByColor", model.CurrentPlotStyle);
        }

        [Fact]
        public void PlotStyleBox_StaysGreyedOnByColor_InADrawingPlottedByColor()
        {
            var db = new DxfDatabase("AC1027");
            MainViewModel model = Opened(db, "plot-style-box-colour.dxf");

            Assert.False(model.CanChoosePlotStyle);
            Assert.Equal("ByColor", model.CurrentPlotStyle);
            Assert.Equal(new[] { "ByColor" }, model.CurrentPlotStyleOptions);

            model.CurrentPlotStyle = "Normal";
            Assert.Equal("ByColor", model.CurrentPlotStyle);
        }
    }
}
