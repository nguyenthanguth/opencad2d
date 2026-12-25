using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An attribute of several lines is drawn as the MTEXT it holds, its lines one under the other, as EXPLODE and BURST give
    /// it, and not as one flat line of its words.
    /// </summary>
    public class MultilineAttributeDisplayTests
    {
        private static CadDocument Inserted(out CadCommandSession session, string mode = "M")
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "ml.dxf");
            session = Session(document);
            Run(session, "-ATTDEF", mode, Enter, "TAG", "Prompt", "Def1", "Def2", Enter, P(0, 0), P(25, -10));
            string[] handles = document
                .ModelSpace.Block.OfType<DxfAttributeDefinition>()
                .Select(e => e.Handle)
                .ToArray();
            Run(session, "-BLOCK", "ML", P(0, 0), handles, Enter);
            Run(session, "-INSERT", "ML", P(100, 50), "1", "1", "0", Enter);
            Assert.True(
                document
                    .ModelSpace.Block.OfType<DxfBlockReference>()
                    .Single()
                    .AttributeCollection.Single()
                    .IsMTextAttribute
            );
            return document;
        }

        private static DisplayText2 Words(CadDocument document, string handle) =>
            Assert.Single(document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>(), t =>
                t.Handle == handle
            );

        [Fact]
        public void TheLinesStandAsThoseOfTheMTextItHolds()
        {
            CadDocument document = Inserted(out CadCommandSession session);
            DxfBlockReference insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Single();
            DisplayText2 shown = Words(document, insert.Handle);

            Run(session, "BURST", new[] { insert.Handle }, Enter);
            DxfMText lines = document.ModelSpace.Block.OfType<DxfMText>().Single();
            DisplayText2 burst = Words(document, lines.Handle);

            Assert.Equal(burst.Text, shown.Text);
            Assert.Equal(burst.X, shown.X, 6);
            Assert.Equal(burst.Y, shown.Y, 6);
            Assert.Equal(burst.Height, shown.Height, 6);
            Assert.Equal(burst.Parts.Count, shown.Parts.Count);
            Assert.True(shown.Parts.OfType<DisplayText2>().Select(p => p.Y).Distinct().Count() > 1);
        }

        [Theory]
        [InlineData("OFF", false)]
        [InlineData("ON", true)]
        public void AttdispHidesAndShowsItsLines(string mode, bool shown)
        {
            CadDocument document = Inserted(out CadCommandSession session);
            string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            Run(session, "ATTDISP", mode);

            Assert.Equal(
                shown,
                document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Any(t => t.Handle == insert)
            );
        }

        [Fact]
        public void TheBoxOfTheInsertHoldsBothLines()
        {
            CadDocument document = Inserted(out CadCommandSession _);
            string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            DisplayText2 words = Words(document, insert);
            double lowest = words.Parts.OfType<DisplayText2>().Min(p => p.Y);
            double highest = words.Parts.OfType<DisplayText2>().Max(p => p.Y);

            Assert.True(highest - lowest > words.Height, (highest - lowest).ToString());
        }
    }
}
