using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A variable the app keeps, set by a program as Remote sets it, is kept at once: no command ends after it.</summary>
    public sealed class VariableSetByProgramTests
    {
        [Fact]
        public void AnAppVariableSetThroughTheEditor_IsKeptInTheSettings_AndTheWindowIsTold()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(new GeometryHelper.Dxf.DxfDatabase("AC1027"), "kept.dxf"));
            int told = 0;
            model.SettingsChanged += (s, e) => told++;

            new CadEditor(model.Session).SetVariable("PICKBOX", 9);
            new CadEditor(model.Session).SetVariable("AUTOSNAPSIZE", 12);

            Assert.Equal("12", model.Settings.SavedVariables["AUTOSNAPSIZE"]);
            Assert.True(told > 0);
        }
    }
}
