using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>(ssx), the function of SSX: it asks what the command asks and answers "Select objects:" with its set.</summary>
    public partial class ExpressToolsTests
    {
        private static DxfLine[] RedAndWhite(CadDocument document)
        {
            var lines = new[]
            {
                Add(document, Line(0, 0, 100, 0)),
                Add(document, Line(0, 10, 100, 10)),
                Add(document, Line(0, 20, 100, 20)),
            };
            lines[0].ColorIndex = 1;
            lines[1].ColorIndex = 1;
            return lines;
        }

        [Fact]
        public void SsxFunction_AsksTheFilterAndGivesTheSet_NilForNone()
        {
            CadDocument document = Blank();
            RedAndWhite(document);
            CadCommandSession session = Session(document);

            Run(session, "(setq r (ssx))");
            Assert.Equal("Select object <None>:", session.PromptText.Trim());
            Run(session, P(50, 0), Enter, "(sslength r)");

            Assert.Contains(session.History, h => h.StartsWith("2 found.", System.StringComparison.Ordinal));
            Assert.Contains("2", session.History);
            Run(session, "(setq r (ssx))", Enter, Enter, "(null r)");
            Assert.Contains(session.History, h => h.StartsWith("0 found.", System.StringComparison.Ordinal));
            Assert.Contains("T", session.History);
        }

        [Fact]
        public void SsxFunction_AnswersSelectObjects_AndTakesNoArgument()
        {
            CadDocument document = Blank();
            RedAndWhite(document);
            CadCommandSession session = Session(document);

            Run(session, "ERASE", "(ssx)", P(50, 0), "Color", "1", Enter, Enter);

            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.True(document.Undo());
            Assert.Equal(3, All<DxfLine>(document.ModelSpace).Count);
            Run(session, "(ssx (entlast))");
            Assert.Contains(session.History, h => h.Contains("too many arguments"));
        }
    }
}
