using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The text height of Global settings and the dimensions, as TEXTSIZE: of a new drawing, never of one open.</summary>
    public sealed class GlobalDimensionTextHeightTests
    {
        [Fact]
        public void TheTextHeightIsTheDimtxtOfANewMetricDrawingAndGoesOverNoStyle()
        {
            var model = new MainViewModel();
            var open = CadDocument.From(new DxfDatabase("AC1027"), "a.dxf");
            double before = open.Database.DimStyleTable[open.Database.Dimstyle].Dimtxt;
            model.OpenDocument(open);
            model.ApplySettings(new GlobalSettings { TextHeight = 3.5 });

            Assert.False(model.Session.Remembered.ContainsKey("dim.text.height"));
            Assert.Equal(before, open.Database.DimStyleTable[open.Database.Dimstyle].Dimtxt, 9);

            DxfDatabase made = model.NewDrawingWithNoTemplate(metric: true).Database;

            Assert.Equal(3.5, made.DimStyleTable[made.Dimstyle].Dimtxt, 9);
            Assert.Equal(3.5, made.Dimtxt, 9);
            Assert.Equal(3.5, made.Textsize, 9);
        }

        [Fact]
        public void ANewImperialDrawingKeepsItsTemplatesDimtxt()
        {
            var model = new MainViewModel();
            model.ApplySettings(new GlobalSettings { TextHeight = 3.5 });

            DxfDatabase made = model.NewDrawingWithNoTemplate(metric: false).Database;

            Assert.Equal(0.18, made.DimStyleTable[made.Dimstyle].Dimtxt, 9);
        }
    }
}
