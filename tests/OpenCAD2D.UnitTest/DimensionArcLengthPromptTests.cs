using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The words DIMARC asks its location in, as AutoCAD 2021 writes them.</summary>
    public class DimensionArcLengthPromptTests
    {
        [Fact]
        public void TheLocationPromptOfAnArcLengthDimension_SaysOrOnce_AsAutoCadDoes()
        {
            // AutoCAD 2021: "Specify arc length dimension location, or [Mtext/Text/Angle/Partial/Leader]:" for an arc of 90
            // degrees or more; below that the Leader option is left out.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "ARC", "C", P(0, 0), P(100, 0), "A", "180");

            Run(session, "DIMARC", P(0, 100));

            Assert.Equal(
                "Specify arc length dimension location, or [Mtext/Text/Angle/Partial/Leader]:",
                session.Prompt.Text
            );
            session.Escape();
        }
    }
}
