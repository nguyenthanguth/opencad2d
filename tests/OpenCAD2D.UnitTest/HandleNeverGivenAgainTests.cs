using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A handle once given is not given again after U, as AutoCAD 2021's console answers: a line 156 undone, the next line is
    /// 157, the old entity name gives nil, and a file saved after U keeps <c>$HANDSEED</c> above what was given.
    /// </summary>
    public sealed class HandleNeverGivenAgainTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c29h-" + Guid.NewGuid().ToString("N"));

        public HandleNeverGivenAgainTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private static CadCommandSession Start() => Session(CadDocument.From(new DxfDatabase("AC1027"), "blank.dxf"));

        private static void Line(CadCommandSession session, int x)
        {
            session.Feed("LINE");
            session.Feed(x + ",0");
            session.Feed(x + ",5");
            session.Feed(string.Empty);
        }

        private static string Last(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfLine>().Last(l => !l.IsErased).Handle;

        private static string Answer(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History.Last().TrimEnd();
        }

        [Theory]
        [InlineData("U")]
        [InlineData("UNDO|1")]
        [InlineData("UNDO|B|Y")]
        public void AnOldEntityNameNeverPointsAtAnotherObject(string undo)
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Line(session, 2);
            session.Feed("(progn (setq b (entlast)) (princ))");
            string given = Last(session.Document);

            foreach (string word in undo.Split('|'))
            {
                session.Feed(word);
            }

            Line(session, 7);

            Assert.NotEqual(given, Last(session.Document));
            Assert.Equal("nil", Answer(session, "(entget b)"));
            Assert.Equal("nil", Answer(session, "(handent \"" + given + "\")"));
        }

        [Fact]
        public void RedoStillBringsTheObjectBackUnderItsOwnHandle_AndTheNextPassesBoth()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Line(session, 2);
            string second = Last(session.Document);
            session.Feed("U");
            Line(session, 7);
            string third = Last(session.Document);
            session.Feed("U");
            session.Feed("REDO");
            Assert.Equal(third, Last(session.Document));
            session.Feed("U");
            session.Feed("U");
            Line(session, 8);

            Assert.DoesNotContain(Last(session.Document), new[] { second, third });
        }

        [Fact]
        public void AResetToASnapshotStillGivesTheSameHandlesAgain_AfterAU()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            CadSnapshot snapshot = session.Document.TakeSnapshot();
            Line(session, 2);
            string given = Last(session.Document);
            session.Feed("U");

            session.Document.Reset(snapshot);
            Line(session, 7);

            Assert.Equal(given, Last(session.Document));
        }

        [Fact]
        public void TheFileSavedAfterAUKeepsItsSeedAboveWhatWasGiven()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Line(session, 2);
            string given = Last(session.Document);
            session.Feed("U");
            string path = Path.Combine(_folder, "after.dxf");

            session.Document.SaveAs(path);

            DxfDatabase read = DxfDatabase.Open(path);
            Assert.True(Convert.ToUInt64(read.Handseed, 16) > Convert.ToUInt64(given, 16), read.Handseed);
            CadCommandSession again = Session(CadDocument.Open(path));
            Line(again, 9);
            Assert.NotEqual(given, Last(again.Document));
        }

        [Fact]
        public void UndoStillGivesTheDrawingBackToTheByte_AfterTheHandlesPassed()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Line(session, 2);
            session.Feed("U");
            string before = session.Document.Database.ToText();
            Line(session, 7);

            session.Feed("U");

            Assert.Equal(before, session.Document.Database.ToText());
        }
    }
}
