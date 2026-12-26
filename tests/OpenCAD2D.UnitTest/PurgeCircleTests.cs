using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -PURGE takes a circle of blocks and styles that nothing outside it uses, as AutoCAD 2021 (accoreconsole): the dimension
    /// style D1 with the arrow block A, whose definition holds an INSERT of B, which holds a dimension in D1.
    /// </summary>
    public partial class PurgeCircleTests
    {
        private const string Circle =
            "(progn (entmake '((0 . \"BLOCK\") (2 . \"A\") (70 . 0) (10 0.0 0.0 0.0)))"
            + " (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 -1.0 0.0 0.0))) (entmake '((0 . \"ENDBLK\")))"
            + " (command \"_.-DIMSTYLE\" \"_S\" \"D1\") (command \"_.DIMLINEAR\" \"0,0\" \"10,0\" \"5,5\")"
            + " (command \"_.-BLOCK\" \"B\" \"0,0\" (entlast) \"\") (command \"_.-DIMSTYLE\" \"_R\" \"Standard\")"
            + " (command \"_.-INSERT\" \"B\" \"0,0\" \"1\" \"1\" \"0\")"
            + " (command \"_.-BLOCK\" \"A\" \"_Y\" \"0,0\" (entlast) \"\") (command \"_.-DIMSTYLE\" \"_R\" \"D1\")"
            + " (setvar \"DIMBLK\" \"A\") (command \"_.-DIMSTYLE\" \"_S\" \"D1\" \"Y\") (setvar \"DIMBLK\" \".\")"
            + " (command \"_.-DIMSTYLE\" \"_R\" \"Standard\"))";

        private const string Held =
            "(list (if (tblsearch \"BLOCK\" \"A\") 1 0) (if (tblsearch \"BLOCK\" \"B\") 1 0)"
            + " (if (tblsearch \"DIMSTYLE\" \"D1\") 1 0))";

        [Fact]
        public void TheWholeCircleGoes()
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);
            session.Feed(Held);
            Assert.Equal("(1 1 1)", session.History[session.History.Count - 1]);

            session.Feed("(command \"_.-PURGE\" \"_A\" \"*\" \"_N\")");
            session.Feed(Held);

            Assert.Equal("(0 0 0)", session.History[session.History.Count - 1]);
        }

        // AutoCAD 2021: -PURGE Blocks or Dimstyles alone, and -PURGE All that verifies each name, ask nothing of a circle.
        [Theory]
        [InlineData("(command \"_.-PURGE\" \"_B\" \"*\" \"_N\")")]
        [InlineData("(command \"_.-PURGE\" \"_D\" \"*\" \"_N\")")]
        [InlineData("(command \"_.-PURGE\" \"_A\" \"*\" \"_Y\")")]
        public void OneKindOrVerifyingKeepsTheCircle(string purge)
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);

            session.Feed(purge);

            // Verifying asks about the other things nothing uses, none of them of the circle: left there.
            session.Escape();
            session.Feed(Held);

            Assert.Equal("(1 1 1)", session.History[session.History.Count - 1]);
        }

        [Fact]
        public void OneUndoBringsTheCircleBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Feed(Circle);
            string before = document.Database.ToText();

            session.Feed("(command \"_.-PURGE\" \"_A\" \"*\" \"_N\")");
            string after = document.Database.ToText();
            session.Feed("(command \"_.U\")");

            Assert.Equal(before, document.Database.ToText());
            Assert.True(document.Redo());
            Assert.Equal(after, document.Database.ToText());
            AssertReopens(document);
        }

        [Fact]
        public void PurgeAllOfTheObjectModelTakesTheCircle()
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);

            session.Feed("(progn (vl-load-com) (vla-PurgeAll (vla-get-ActiveDocument (vlax-get-acad-object))))");
            session.Feed(Held);

            Assert.Equal("(0 0 0)", session.History[session.History.Count - 1]);
        }

        [Fact]
        public void AnUndoGroupRoundAPurgeGivesTheCircleBackAtOnce()
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);

            session.Feed(
                "(progn (command \"_.UNDO\" \"_BE\") (command \"_.-PURGE\" \"_A\" \"*\" \"_N\") (command \"_.UNDO\" \"_E\"))"
            );
            Assert.Equal("(0 0 0)", Answer(session));
            session.Feed("(command \"_.U\")");

            Assert.Equal("(1 1 1)", Answer(session));
        }

        private static void Dialog(CadCommandSession session, Action<CadPurgeRequest> press)
        {
            void Shown(object sender, CadUiRequestEventArgs e)
            {
                if (e.Name == "PURGE")
                {
                    press((CadPurgeRequest)e.Payload);
                    e.Handled = true;
                }
            }

            session.UiRequested += Shown;
            Run(session, "PURGE");
            session.UiRequested -= Shown;
        }

        private static CadPurgeItem[] All(CadPurgeRequest request) =>
            request.Purgeable.SelectMany(k => k.Items).ToArray();

        private static string Answer(CadCommandSession session)
        {
            session.Feed(Held);
            return session.History[session.History.Count - 1];
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PurgeAllOfTheDialogTakesTheCircle_AndOneUndoBringsItBack(bool nested)
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);

            Dialog(session, request =>
            {
                request.PurgeNested = nested;
                request.Purge(All(request));
            });

            Assert.Equal("(0 0 0)", Answer(session));
            session.Feed("(command \"_.U\")");
            Assert.Equal("(1 1 1)", Answer(session));
        }

        // A block nothing inserts beside the circle does not hide it.
        [Fact]
        public void AFreeBlockBesideDoesNotHideTheCircle()
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);
            session.Feed(Free);
            string[] listed = null;

            Dialog(session, request => listed = All(request).Select(i => i.Name).ToArray());

            Assert.Contains("FREE", listed);
            Assert.Contains("A", listed);
            Assert.Contains("B", listed);
            Assert.Contains("D1", listed);
        }

        [Fact]
        public void CheckingTheFreeBlockAloneLeavesTheCircle()
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);
            session.Feed(Free);

            Dialog(session, request =>
            {
                request.PurgeNested = true;
                request.Purge(All(request).Where(i => i.Name == "FREE").ToArray());
            });

            Assert.Equal("(1 1 1)", Answer(session));
            Assert.Equal("nil", Eval(session, "(tblsearch \"BLOCK\" \"FREE\")"));
        }

        // A block the free one inserts is nested in it, not free beside it: it goes after it, in a pass of its own.
        [Fact]
        public void ABlockInsideAFreeOneGoesAfterIt()
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Nested);
            string[] listed = null;

            Dialog(session, request => listed = All(request).Select(i => i.Name).ToArray());

            Assert.Contains("OUTER", listed);
            Assert.DoesNotContain("INNER", listed);
        }

        // Part of a circle cannot go: nothing of it does, and nothing is left half erased.
        [Fact]
        public void APartOfTheCircleIsNotPurged()
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);
            string before = session.Document.Database.ToText();

            Dialog(session, request => request.Purge(All(request).Where(i => i.Name == "D1").ToArray()));

            Assert.Equal("(1 1 1)", Answer(session));
            Assert.Equal(before, session.Document.Database.ToText());
        }

        private static string Eval(CadCommandSession session, string form) =>
            LispEntityTests.Value(session, form).Trim();

        private const string Free =
            "(progn (entmake '((0 . \"BLOCK\") (2 . \"FREE\") (70 . 0) (10 0.0 0.0 0.0)))"
            + " (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0))) (entmake '((0 . \"ENDBLK\"))))";

        private const string Nested =
            "(progn (entmake '((0 . \"BLOCK\") (2 . \"INNER\") (70 . 0) (10 0.0 0.0 0.0)))"
            + " (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0))) (entmake '((0 . \"ENDBLK\")))"
            + " (entmake '((0 . \"BLOCK\") (2 . \"OUTER\") (70 . 0) (10 0.0 0.0 0.0)))"
            + " (entmake '((0 . \"INSERT\") (2 . \"INNER\") (10 0.0 0.0 0.0))) (entmake '((0 . \"ENDBLK\"))))";
    }
}
