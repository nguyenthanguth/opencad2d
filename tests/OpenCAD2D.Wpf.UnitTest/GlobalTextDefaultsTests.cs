using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The text height of Global settings given to the command line of each drawing.</summary>
    public sealed class GlobalTextDefaultsTests
    {
        [Fact]
        public void GlobalSettingsAppliedGiveTheCommandLineTheHeightOfTheDimensionText()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
            model.ApplySettings(new GlobalSettings { TextHeight = 3.5 });

            Assert.Equal(3.5, model.Session.Remembered["dim.text.height"]);

            // The height of TEXT is the drawing's TEXTSIZE, not a value of the session.
            Assert.False(model.Session.Remembered.ContainsKey("text.height"));
        }
    }
}
