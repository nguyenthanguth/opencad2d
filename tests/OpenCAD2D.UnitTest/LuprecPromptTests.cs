using System.Linq;
using GeometryHelper.Dxf;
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

        // Each prompt was measured in AutoCAD 2021's console at LUPREC 2: "<5.00>", "<2.50>", "<0.00>", "<0.10>".
        [Theory]
        [InlineData(new[] { "CIRCLE", "0,0", "5", "CIRCLE", "50,0" }, "<5.00>")]
        [InlineData(new[] { "OFFSET", "2.5", "", "OFFSET" }, "<2.50>")]
        [InlineData(new[] { "FILLET", "R", "2.125", "FILLET", "R" }, "<2.13>")]
        [InlineData(new[] { "CHAMFER", "D" }, "<0.00>")]
        [InlineData(new[] { "RECTANG", "F" }, "<0.00>")]
        [InlineData(new[] { "DONUT" }, "<0.50>")]
        [InlineData(new[] { "PLINE", "0,0", "W" }, "<0.00>")]
        [InlineData(new[] { "SKETCH", "I" }, "<0.10>")]
        [InlineData(new[] { "TRACE" }, "<0.05>")]
        [InlineData(new[] { "LENGTHEN", "P" }, "<100.00>")]
        [InlineData(new[] { "LIMITS" }, "<0.00,0.00>")]
        public void APromptThatOffersALength_WritesItWithTheDecimalsOfLuprec(string[] typed, string offered)
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LUPREC", "2");

            foreach (string line in typed)
            {
                Run(session, line.Length == 0 ? Enter : (object)line);
            }

            Assert.Contains(offered, session.PromptText);
        }

        // AutoCAD 2021 writes the linetype scale to four places whatever LUPREC is.
        [Fact]
        public void TheLinetypeScale_StaysAtFourPlaces()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LUPREC", "2", "LTSCALE");

            Assert.Contains("<1.0000>", session.PromptText);
        }

        // At LUNITS 4 and LUPREC 2: a percentage and the factors of DIMOVERRIDE stay decimals, SETVAR's lengths are feet and
        // inches, and its factors keep four places. DIMSCALE is a factor to DIMOVERRIDE and a length to SETVAR.
        [Theory]
        [InlineData(new[] { "LENGTHEN", "P" }, "<100.00>")]
        [InlineData(new[] { "DIMOVERRIDE", "DIMSCALE" }, "<1.00>")]
        [InlineData(new[] { "DIMOVERRIDE", "DIMLFAC" }, "<1.00>")]
        [InlineData(new[] { "DIMOVERRIDE", "DIMTFAC" }, "<1.00>")]
        [InlineData(new[] { "DIMOVERRIDE", "DIMALTF" }, "<0.04>")]
        [InlineData(new[] { "SETVAR", "DIMSCALE" }, "<0'-1\">")]
        [InlineData(new[] { "DIMSCALE" }, "<0'-1\">")]
        [InlineData(new[] { "SETVAR", "FILLETRAD" }, "<0'-10\">")]
        [InlineData(new[] { "SETVAR", "DIMLFAC" }, "<1.0000>")]
        [InlineData(new[] { "SETVAR", "DIMTFAC" }, "<1.0000>")]
        [InlineData(new[] { "SETVAR", "LTSCALE" }, "<1.0000>")]
        [InlineData(new[] { "SETVAR", "CELTSCALE" }, "<1.0000>")]
        [InlineData(new[] { "SETVAR", "HPSCALE" }, "<1.0000>")]
        [InlineData(new[] { "SETVAR", "INSBASE" }, "<0'-0\",0'-0\",0'-0\">")]
        [InlineData(new[] { "SETVAR", "LIMMIN" }, "<0'-0\",0'-0\">")]
        public void AtArchitecturalUnits_OnlyALengthIsWrittenInFeetAndInches(string[] typed, string offered)
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LUPREC", "2", "LUNITS", "4");

            foreach (string line in typed)
            {
                Run(session, line);
            }

            Assert.EndsWith(offered + ":", session.PromptText);
        }

        // SETVAR ELEVATION at LUPREC 2: AutoCAD 2021 offers -5.125, -0.001, 1E20 and -123456789012.345 so.
        [Theory]
        [InlineData("2", "-5.125", "<-5.13>")]
        [InlineData("2", "-0.001", "<0.00>")]
        [InlineData("2", "-123456789012.345", "<-123456789012.35>")]
        [InlineData("2", "1E20", "<1.00E+20>")]
        [InlineData("1", "-5.125", "<-5.13E+00>")]
        [InlineData("3", "-5.125", "<-0'-5.13\">")]
        [InlineData("5", "-5.125", "<-5 1/4>")]
        public void SetvarOffersALength_InTheUnitsOfTheDrawing(string lunits, string elevation, string offered)
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LUPREC", "2", "LUNITS", lunits, "ELEVATION", elevation, "SETVAR", "ELEVATION");

            Assert.EndsWith(offered + ":", session.PromptText);
        }

        [Fact]
        public void EnterTakesTheLengthAsItIs_NotAsItIsOffered()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LUPREC", "0", "CIRCLE", P(0, 0), "2.5", "CIRCLE", P(50, 0), Enter);

            Assert.All(session.Document.Database.ModelSpace.OfType<DxfCircle>(), circle =>
                Assert.Equal(2.5, circle.Radius, 9)
            );
        }
    }
}
