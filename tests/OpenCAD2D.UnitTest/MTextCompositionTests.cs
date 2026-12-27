using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Letters an input method composes are shown at the caret of the MTEXT editor and are no part of the words until kept.</summary>
    public class MTextCompositionTests
    {
        [Fact]
        public void LettersComposed_AreNoPartOfTheWordsOrTheirUndo_UntilKept()
        {
            var editor = new CadMTextEditor("AB", 2.5);
            editor.MoveTo(1);
            string before = editor.Contents;

            // Vietnamese Telex: v, vi, vie, viee gives viê, vieet gives việt.
            foreach (string shown in new[] { "v", "vi", "vie", "viê", "việ", "việt" })
            {
                editor.Compose(shown, shown.Length);
                Assert.Equal(shown, editor.Composing);
                Assert.Equal(before, editor.Contents);
                Assert.Equal(1, editor.Caret);
                Assert.Equal(2, editor.Length);
            }

            Assert.False(editor.Undo());
            editor.Type("việt");
            Assert.Equal(string.Empty, editor.Composing);
            Assert.Equal("Aviệt" + "B", editor.Contents);
            Assert.True(editor.Undo());
            Assert.Equal("AB", editor.Contents);
        }

        [Fact]
        public void EmptyLetters_DropTheComposition_AndCommitKeepsIt()
        {
            var editor = new CadMTextEditor("AB", 2.5);
            editor.MoveTo(2);
            editor.Compose("にほん", 3);
            editor.Compose(string.Empty, 0);
            Assert.Equal("AB", editor.Contents);
            Assert.False(editor.CommitComposition());

            editor.Compose("zhong", 5);
            Assert.True(editor.CommitComposition());
            Assert.Equal("ABzhong", editor.Contents);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheLayout_MovesTheWordsAfterTheCaret_AndACellWidensPastItsWidth(bool cell)
        {
            var database = new DxfDatabase("AC1027");
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Width = 30.0,
                Contents = "AB",
            };
            database.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(database, "ime.dxf");
            var edit = new CadInPlaceEdit(
                CadInPlaceKind.MText,
                mtext.Handle,
                "AB",
                new GeoPoint2(0, 0),
                2.5,
                0.0,
                30.0,
                mtext.TextStyleName,
                (int)DxfAttachmentPoint.TopLeft
            );

            if (cell)
            {
                edit.TableRow = 0;
                edit.TableColumn = 0;
            }

            var editor = new CadMTextEditor("AB", 2.5);
            editor.MoveTo(1);
            var layout = new CadMTextEditorLayout(document, edit);
            layout.Update(editor, 30.0, 1, 1.0, 0xFFFFFF, 0xFFFFFF);
            double b = layout.XOf(1);

            editor.Compose("xx", 2);
            layout.Update(editor, 30.0, 1, 1.0, 0xFFFFFF, 0xFFFFFF);
            Assert.True(layout.XOf(3) > b);
            Assert.Equal("AxxB", string.Concat(layout.Parts.OfType<DisplayText2>().Select(t => t.Text)));

            editor.Compose("ww ww ww ww ww ww ww ww", 23);
            layout.Update(editor, 30.0, 1, 1.0, 0xFFFFFF, 0xFFFFFF);
            Assert.Equal(cell, layout.LineCount == 1);
        }

        [Fact]
        public void LettersAnShxFontHasNoShapesFor_AreShownInATrueTypeFontWhileComposed()
        {
            using var folder = new FontFolder();
            folder.Write("test.shx", ShxFiles.Unifont());
            var database = new DxfDatabase("AC1027");
            var mtext = new DxfMText
            {
                TextHeight = 2.5,
                Width = 100.0,
                Contents = "{\\Ftest;II}",
            };
            database.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(database, "shx.dxf");
            document.Fonts = new CadFonts(new[] { folder.FullPath }, null, null, f => f == "Arial");
            var edit = new CadInPlaceEdit(
                CadInPlaceKind.MText,
                mtext.Handle,
                mtext.Contents,
                new GeoPoint2(0, 0),
                2.5,
                0.0,
                100.0,
                mtext.TextStyleName,
                (int)DxfAttachmentPoint.TopLeft
            );
            var layout = new CadMTextEditorLayout(document, edit);
            var editor = new CadMTextEditor(mtext.Contents, 2.5);
            editor.MoveTo(2);
            string Fonts() =>
                string.Join(",", layout.Parts.OfType<DisplayText2>().Select(t => t.Text + ":" + t.FontName));

            // test.shx has an I and no kana: the kana are shown in Arial, the letters it has in it still.
            editor.Compose("にほん", 3);
            layout.Update(editor, 100.0, 1, 1.0, 0xFFFFFF, 0xFFFFFF);
            Assert.Equal("II:test.shx,にほん:Arial", Fonts());

            editor.Compose("I", 1);
            layout.Update(editor, 100.0, 1, 1.0, 0xFFFFFF, 0xFFFFFF);
            Assert.Equal("III:test.shx", Fonts());

            // What is kept is the letters alone.
            editor.Compose("にほん", 3);
            editor.Type("にほん");
            Assert.Equal("{\\Ftest|c0;IIにほん}", editor.Contents);
        }
    }
}
