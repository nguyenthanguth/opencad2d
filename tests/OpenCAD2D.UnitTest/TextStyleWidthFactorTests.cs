using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The width factor and the slant of a new TEXT, DTEXT and MTEXT are the current text style's, as AutoCAD 2021 gives them: a
    /// style 0.7 wide makes text 0.7 wide, an MTEXT opens its words with no width code, and no host setting overrides the style.
    /// </summary>
    public class TextStyleWidthFactorTests
    {
        private static CadDocument WithStyle(double width, double slant)
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "NARROW",
                    FileName = "txt",
                    XScale = width,
                    ObliquingAngle = slant,
                }
            );
            document.Database.Textstyle = "NARROW";
            return document;
        }

        [Theory]
        [InlineData(0.7)]
        [InlineData(1.0)]
        [InlineData(1.5)]
        public void ANewTextHasTheWidthFactorOfTheCurrentStyle(double width)
        {
            CadDocument document = WithStyle(width, 0.0);
            CadCommandSession session = Session(document);

            Run(session, "DT", P(0, 0), "2.5", "0", "BEAM B-12", Enter);
            Run(session, "TEXT", P(0, 20), "2.5", "0", "PLATE", Enter);
            Run(session, "-TEXT", P(0, 40), "2.5", "0", "SLAB");

            Assert.Equal(3, All<DxfDBText>(document.ModelSpace).Count);
            Assert.All(All<DxfDBText>(document.ModelSpace), t => Assert.Equal(width, t.WidthFactor, 9));
        }

        [Fact]
        public void ANewTextHasTheSlantOfTheCurrentStyle()
        {
            double slant = 15.0 * Math.PI / 180.0;
            CadDocument document = WithStyle(0.7, slant);
            CadCommandSession session = Session(document);

            Run(session, "TEXT", P(0, 20), "2.5", "0", "PLATE", Enter);

            DxfDBText text = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.Equal(slant, text.Oblique, 9);
            Assert.Equal(0.7, text.WidthFactor, 9);
        }

        [Fact]
        public void AnMTextHasNoWidthCodeAndIsDrawnAtTheWidthOfItsStyle()
        {
            CadDocument document = WithStyle(0.7, 0.0);
            CadCommandSession session = Session(document);

            Run(session, "T", P(0, 40), P(50, 30), "PLATE");

            DxfMText mtext = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal("PLATE", mtext.Contents);
            DisplayText2 shown = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();
            Assert.Equal(0.7, shown.WidthFactor, 9);
        }

        [Fact]
        public void AValueTheHostRemembersForTheWidthDoesNotOverrideTheStyle()
        {
            CadDocument document = WithStyle(0.7, 0.0);
            CadCommandSession session = Session(document);
            session.Remembered["text.widthFactor"] = 0.8;

            Run(session, "DT", P(0, 0), "2.5", "0", "BEAM B-12", Enter);
            Run(session, "T", P(0, 40), P(50, 30), "PLATE");

            Assert.Equal(0.7, Assert.Single(All<DxfDBText>(document.ModelSpace)).WidthFactor, 9);
            Assert.Equal("PLATE", Assert.Single(All<DxfMText>(document.ModelSpace)).Contents);
        }
    }
}
