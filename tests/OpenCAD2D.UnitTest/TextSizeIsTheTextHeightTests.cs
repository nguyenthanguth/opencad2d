using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The drawing's <c>$TEXTSIZE</c> is the one text height of the commands, for every host: what TEXT and MTEXT offer, what
    /// TEXTSIZE typed compares with, and what a height typed in TEXT sets, as AutoCAD 2021 keeps it. No window is in these.
    /// </summary>
    public class TextSizeIsTheTextHeightTests
    {
        [Fact]
        public void TextsizeTyped_IsComparedWithTheDrawing_NotWithAHeightAHostLeftForText()
        {
            // A drawing of text 0.2 high, and a host that once gave TEXT 2.5: TEXTSIZE 2.5 typed is a change of 0.2 to 2.5.
            CadDocument document = Blank();
            document.Database.Textsize = 0.2;
            CadCommandSession session = Session(document);
            session.Remembered["text.height"] = 2.5;

            Run(session, "TEXTSIZE", "2.5");

            Assert.Equal(2.5, document.Database.Textsize, 9);
            Assert.True(document.CanUndo);
        }

        [Fact]
        public void TextsizeTypedThenUndone_TextSizeAndTextOfferTheDrawingsHeightAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            double start = document.Database.Textsize;

            Run(session, "TEXTSIZE", "40");
            Assert.Equal(40.0, document.Database.Textsize, 9);
            Assert.True(document.Undo());

            Assert.Equal(start, document.Database.Textsize, 9);
            Run(session, "TEXT", P(0, 0));
            Assert.StartsWith("Specify height <" + start.ToString("0.0000") + ">", session.Prompt.Text);
            Run(session, Esc);
        }

        [Fact]
        public void AHeightTypedInText_IsTextsizeOfTheDrawing_AsAutoCadsIs()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            double start = document.Database.Textsize;

            Run(session, "TEXT", P(0, 0), "7", "0", "Hi", Enter);
            Assert.Equal(7.0, document.Database.Textsize, 9);

            // The height is a part of the command's one step: U takes the text and the height back together.
            Assert.True(document.Undo());
            Assert.Equal(start, document.Database.Textsize, 9);
            Assert.True(document.Redo());
            Assert.Equal(7.0, document.Database.Textsize, 9);

            Run(session, "TEXT", P(0, 20));
            Assert.StartsWith("Specify height <7.0000>", session.Prompt.Text);
            Run(session, Esc);
        }
    }
}
