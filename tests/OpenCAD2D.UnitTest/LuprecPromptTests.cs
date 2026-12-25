using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The prompts that offer a current number show the decimals of LUPREC, as AutoCAD 2021's do.</summary>
    public class LuprecPromptTests
    {
        [Fact]
        public void ZoomCentreOffersTheHeightWithTheDecimalsOfLuprec()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LUPREC", "2", "ZOOM", "C", P(0, 0), "100", "ZOOM", "C", P(0, 0));

            Assert.Equal("Enter magnification or height <100.00>:", session.PromptText);
        }

        [Fact]
        public void SplineditOffersTheWeightAndTheFitToleranceWithTheDecimalsOfLuprec()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LUPREC", "2", "SPLINE", P(0, 0), P(10, 10), P(20, 0), P(30, 10), Enter);
            Run(session, "SPLINEDIT", "L", "F", "L");

            Assert.Equal("Enter fit tolerance <1.00E-10>:", session.PromptText);

            Run(session, Enter, "X", "E", "W");
            Assert.StartsWith("Enter new weight (current = 1.00) or ", session.PromptText);
        }
    }
}
