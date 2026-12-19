using System;
using System.Linq;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The editor's revision, which goes up with the words and stands still for the caret, and the runs <see cref="CadMTextEditor.Content"/>
    /// gathers its letters into.
    /// </summary>
    public class MTextEditorRevisionTests
    {
        [Fact]
        public void CaretAndSelectionMoves_RaiseChanged_ButKeepTheRevision()
        {
            var editor = new CadMTextEditor("AB CD", 2.5, "Arial", false);
            int raised = 0;
            editor.Changed += (s, e) => raised++;
            int revision = editor.Revision;

            editor.MoveTo(2);
            editor.MoveTo(4, true);
            editor.Select(1, 2);
            editor.SelectAll();

            Assert.Equal(4, raised);
            Assert.Equal(revision, editor.Revision);
        }

        [Fact]
        public void TypingLooksAndUndo_RaiseTheRevision()
        {
            var editor = new CadMTextEditor("AB CD", 2.5, "Arial", false);
            editor.Select(3, 2);
            int revision = editor.Revision;

            editor.SetBold(true);
            Assert.True(editor.Revision > revision);
            revision = editor.Revision;

            editor.Type("x");
            Assert.True(editor.Revision > revision);
            revision = editor.Revision;

            editor.Undo();
            Assert.True(editor.Revision > revision);
            revision = editor.Revision;

            editor.SetFrame(editor.Frame.WithWidth(40.0));
            Assert.True(editor.Revision > revision);
        }

        [Fact]
        public void Content_GathersLettersOfOneLookIntoARun_AndBreaksThemAtALookACodeAndAParagraph()
        {
            var editor = new CadMTextEditor(@"AB CD\PEF", 2.5, "Arial", false);
            editor.Select(3, 2);
            editor.SetBold(true);
            editor.MoveTo(5);
            editor.InsertSymbol("\u00B0", "%%d");
            editor.Type("gh");

            CadMTextParagraph[] paragraphs = editor.Content.Paragraphs.ToArray();
            Assert.Equal(2, paragraphs.Length);
            Assert.Equal(new[] { "AB ", "CD", "\u00B0", "gh" }, paragraphs[0].Runs.Select(r => r.Text).ToArray());
            Assert.Equal(new string[] { null, null, "%%d", null }, paragraphs[0].Runs.Select(r => r.Code).ToArray());
            Assert.True(paragraphs[0].Runs[1].Look.Bold);
            Assert.False(paragraphs[0].Runs[0].Look.Bold);
            Assert.Equal(new[] { "EF" }, paragraphs[1].Runs.Select(r => r.Text).ToArray());
            Assert.Equal(
                @"AB {\fArial|b1|i0|c0|p34;CD}{\fArial|b1|i0|c0|p34;%%d}{\fArial|b1|i0|c0|p34;gh}\PEF",
                editor.Contents
            );
        }
    }
}
