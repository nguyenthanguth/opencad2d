using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// U-01: the words of a multileader, and the Mtext option of the dimension commands and of DIMEDIT New, are edited in the
    /// in-place MTEXT editor as AutoCAD opens it, where they used to be asked as one typed line. A line typed at the prompt
    /// (a script, AutoLISP, a program) is still the answer, as for MTEXT and LEADER.
    /// </summary>
    public sealed class Cmd10aInPlaceTextTests
    {
        private static void AssertMTextEditor(CadCommandSession session, string promptText)
        {
            Assert.True(session.IsRunning);
            Assert.Equal(promptText, session.PromptText);
            Assert.NotNull(session.Prompt.InPlace);
            Assert.Equal(CadInPlaceKind.MText, session.Prompt.InPlace.Kind);
            Assert.Null(session.Prompt.InPlace.Handle);
        }

        [Fact]
        public void MLeader_ArrowheadFirst_AsksItsWordsInTheMTextEditorAtTheLanding_AndATypedLineIsTheAnswer()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Session(document);

            Run(session, "MLEADER", P(0, 0), P(20, 10));

            AssertMTextEditor(session, "Enter text:");
            Assert.Equal(20.0, session.Prompt.InPlace.Location.X, 6);
            Assert.Equal(10.0, session.Prompt.InPlace.Location.Y, 6);

            Run(session, "Check the beam");

            Assert.False(session.IsRunning);
            Assert.Equal("Check the beam", All<DxfMLeader>(document.ModelSpace).Single().MText.Contents);
        }

        [Fact]
        public void MLeader_ContentFirst_AsksItsWordsInTheMTextEditorAtTheBox()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Session(document);

            Run(session, "MLEADER", "C", P(30, 40), P(45, 30));

            AssertMTextEditor(session, "Enter text:");
            Assert.Equal(30.0, session.Prompt.InPlace.Location.X, 6);
            Assert.Equal(40.0, session.Prompt.InPlace.Location.Y, 6);

            Run(session, "Boxed", P(10, 20));

            Assert.False(session.IsRunning);
            Assert.Equal("Boxed", All<DxfMLeader>(document.ModelSpace).Single().MText.Contents);
        }

        [Fact]
        public void MLeader_AnEmptyAnswerFromTheEditor_DrawsNothing()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Session(document);

            Run(session, "MLEADER", P(0, 0), P(20, 10));
            AssertMTextEditor(session, "Enter text:");
            Run(session, Enter);

            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfMLeader>(document.ModelSpace));
        }

        [Fact]
        public void DimLinear_MtextOption_OpensTheMTextEditorWithTheMeasurementDefaultInItsPrompt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "M");

            AssertMTextEditor(session, "Enter dimension text <100>:");
            Assert.Equal("<>", session.Prompt.InPlace.Value);

            Run(session, "<> TYP", P(50, 20));

            DxfRotatedDimension dimension = All<DxfRotatedDimension>(document.ModelSpace).Single();
            Assert.Equal("<> TYP", dimension.DimensionText);
        }

        [Fact]
        public void DimLinear_TextOption_StaysASingleTypedLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "T");

            Assert.Equal("Enter dimension text <100>:", session.PromptText);
            Assert.Null(session.Prompt.InPlace);
        }

        [Fact]
        public void DimLinear_MtextThenEnter_KeepsTheAssociativeMeasurement()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "M", Enter, P(50, 20));

            Assert.Equal(string.Empty, All<DxfRotatedDimension>(document.ModelSpace).Single().DimensionText);
        }

        [Fact]
        public void DimLinear_MtextWithASingleSpace_KeepsTheSpaceToHideTheText()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), "M", " ", P(50, 20));

            Assert.Equal(" ", All<DxfRotatedDimension>(document.ModelSpace).Single().DimensionText);
        }

        [Fact]
        public void DimRadius_MtextOption_OpensTheMTextEditor()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var circle = new DxfCircle(new GeoPoint3(50, 0, 0), new GeoVector3(0, 0, 1), 10.0);
            document.Database.ModelSpace.AppendEntity(circle);

            Run(session, "DIMRADIUS", new[] { circle.Handle }, "M");

            AssertMTextEditor(session, "Enter dimension text <10>:");
        }

        [Fact]
        public void DimEdit_New_OpensTheMTextEditor_AndTheTextTypedIsTheOverride()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            string handle = All<DxfRotatedDimension>(document.ModelSpace).Single().Handle;

            Run(session, "DIMEDIT", "N");

            AssertMTextEditor(session, "Enter dimension text <<>>:");
            Assert.Equal("<>", session.Prompt.InPlace.Value);

            Run(session, "<> TYP", new[] { handle }, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal("<> TYP", All<DxfRotatedDimension>(document.ModelSpace).Single().DimensionText);
        }
    }
}
