using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A Yes or No asked at a prompt takes the answer a script gives it with the underscore of the global words.</summary>
    public sealed class YesNoUnderscoreTests
    {
        [Theory]
        [InlineData("_Y")]
        [InlineData("_Yes")]
        [InlineData("Y")]
        public void DimStyleSaveOverAName_TakesYes(string answer)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "yes.dxf");
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "-DIMSTYLE", "S", "Kept");
            Run(session, "DIMTXT", "7");

            Run(session, "-DIMSTYLE", "S", "Kept", answer);

            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Invalid option keyword.", session.History);
            Assert.Equal(7.0, document.Database.DimStyleTable["Kept"].Dimtxt);
        }
    }
}
