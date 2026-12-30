using System;
using System.IO;
using OpenCAD2D.Hosting;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The drawing with no window, used as a tool's tests would not mean to: it ends in words and never hangs.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class HeadlessDrawingAttackTests
    {
        private static HeadlessDrawing Drawing()
        {
            var drawing = new HeadlessDrawing();
            drawing.Load(typeof(SampleTool.Commands).Assembly);
            return drawing;
        }

        [Fact]
        public void A_tool_that_throws_says_so_and_the_drawing_goes_on()
        {
            using HeadlessDrawing drawing = Drawing();

            string said = drawing.Run("BOOM", "x");

            Assert.False(drawing.IsRunning, said);
            Assert.Contains("boom", said);
            Assert.Contains("reads=document.", drawing.Run("WDREAD"));
        }

        [Fact]
        public void A_question_left_unanswered_is_the_last_line_said()
        {
            using HeadlessDrawing drawing = Drawing();

            string said = drawing.Run("TT");

            Assert.True(drawing.IsRunning);
            Assert.Contains("First point", said);
        }

        [Fact]
        public void A_dialog_of_the_tool_ends_in_words()
        {
            using HeadlessDrawing drawing = Drawing();
            SampleTool.Commands.ShowDialog = () =>
                ApplicationServices.Application.ShowModalDialog(new System.Windows.Forms.Form());

            try
            {
                string said = drawing.Run("DIALOG");

                Assert.False(drawing.IsRunning, said);
                Assert.Contains("needs the window", said);
            }
            finally
            {
                SampleTool.Commands.ShowDialog = null;
            }
        }

        [Fact]
        public void Dispose_ends_a_command_that_asks_again_when_it_is_told_Cancel()
        {
            HeadlessDrawing drawing = Drawing();
            drawing.Run("STUBBORN");
            int before = CadCodeRun.Threads;
            Assert.True(before > 0);

            drawing.Dispose();

            Assert.Equal(before - 1, CadCodeRun.Threads);
        }

        [Fact]
        public void A_drawing_let_go_says_so_and_may_be_let_go_again()
        {
            HeadlessDrawing drawing = Drawing();

            drawing.Dispose();
            drawing.Dispose();

            Assert.Throws<ObjectDisposedException>(() => drawing.Run("TT"));
            Assert.Throws<ObjectDisposedException>(() => drawing.Load(typeof(SampleTool.Commands).Assembly));
        }

        [Fact]
        public void The_tool_in_two_drawings_keeps_its_handlers_until_the_last_is_let_go()
        {
            HeadlessDrawing first = Drawing();
            using HeadlessDrawing second = Drawing();
            second.Run("WDHOOK");

            first.Dispose();

            Assert.Contains("appended.", second.Run("LINE", "0,0", "5,5", ""));
        }

        [Fact]
        public void A_file_that_is_not_there_is_an_IOException()
        {
            Assert.ThrowsAny<IOException>(() => new HeadlessDrawing("Z:/nowhere/none.dwg"));
        }
    }
}
