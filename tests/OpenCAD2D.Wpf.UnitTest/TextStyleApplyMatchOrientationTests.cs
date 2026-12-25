using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Apply of the Text Style dialog keeps Match orientation to layout, which the dialog does not show.</summary>
    public class TextStyleApplyMatchOrientationTests
    {
        [Fact]
        public void Apply_OfAnAnnotativeStyle_KeepsMatchOrientation()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "styles.dxf");
            CadTextStyleSettings settings = CadTextStyleSettings.Of(document.Database.TextStyleTable["Standard"]);
            settings.Annotative = true;
            settings.MatchOrientation = true;
            Assert.True(CadTextStyleEditor.Apply(document, "Standard", settings).Succeeded);
            var dialog = new TextStyleViewModel(document);
            Assert.False(dialog.IsDirty);

            dialog.WidthFactor = "0.8";
            Assert.True(dialog.Apply());

            DxfTextStyleTableRecord style = document.Database.TextStyleTable["Standard"];
            Assert.Equal(0.8, style.XScale);
            Assert.Equal(DxfPaperOrientationStates.True, style.PaperOrientation);
            Assert.NotNull(style.GetXDataForApplication("AcadAnnoPO"));
        }
    }
}
