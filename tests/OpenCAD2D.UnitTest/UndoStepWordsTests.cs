using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words U, UNDO, REDO write for steps of typed forms and routines, as AutoCAD 2021 writes them (its console, c41): a
    /// command a form ran that changed something is "(Lisp Expression) GROUP"; a command that changes something after an open
    /// group is one step with it, "CIRCLE GROUP TE"; a routine that ran no command names the next step; '_.REDRAW and '_.ZOOM
    /// typed at the Command prompt are "'.REDRAW" and "'.ZOOM"; an unknown command closes the open group.
    /// </summary>
    public sealed class UndoStepWordsTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start()
        {
            CadCommandSession session = Session(CadDocument.From(CadTemplate.CreateMetric(), "words.dxf"));
            session.Feed("(vl-load-com)");
            session.Feed("(defun c:te () (command \"DIST\" \"0,0\" \"1,1\") (princ))");
            session.Feed("(defun c:tn () (princ))");
            session.Feed(
                "(defun c:tl () (entmake (list (cons 0 \"LINE\") (list 10 7.0 0.0 0.0) (list 11 7.0 5.0 0.0))) (princ))"
            );
            session.Feed("(defun c:tz () (command \"ZOOM\" \"E\") (princ))");
            return session;
        }

        private static void Line(CadCommandSession session, int x) => Run(session, "LINE", P(x, 0), P(x, 5), Enter);

        private static int Lines(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfLine>().Count();

        // What a command wrote after its echo, blank lines and prompts left out.
        private static string Say(CadCommandSession session, params object[] typed)
        {
            int before = session.History.Count;

            if (typed.Length == 1 && typed[0] is string one)
            {
                session.Feed(one);
            }
            else
            {
                Run(session, typed);
            }

            return string.Join(
                "|",
                session
                    .History.Skip(before + 1)
                    .Select(l => l.Trim())
                    .Where(l =>
                        l.Length > 0
                        && !l.StartsWith("Command:")
                        && !l.StartsWith("Current settings")
                        && !l.StartsWith("Enter ")
                    )
            );
        }

        [Theory]
        [InlineData("(command \"LINE\" \"3,0\" \"3,5\" \"\")")]
        [InlineData("(command \"SETVAR\" \"USERI1\" 7)")]
        [InlineData("(command \"UCS\" \"Z\" 30)")]
        [InlineData("(command \"LIST\" (entlast) \"\")")]
        [InlineData("(command \"AREA\" \"0,0\" \"10,0\" \"10,10\" \"\")")]
        public void ACommandOfATypedFormThatChangedSomethingIsALispExpressionGroup(string command)
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Line(session, 2);
            session.Feed("(progn " + command + " (princ))");

            Assert.Equal("(Lisp Expression) GROUP", Say(session, "U"));
            Assert.Equal("GROUP (Lisp Expression)|Everything has been redone", Say(session, "REDO"));
            Assert.Equal("(Lisp Expression) GROUP LINE LINE", Say(session, "UNDO", "3").Split('|')[0]);
            Assert.Equal(0, Lines(session));
        }

        [Fact]
        public void ACommandThatChangedNothingKeepsItsWords()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            session.Feed("(progn (command \"REGEN\") (princ))");
            Assert.Equal("(Lisp Expression)", Say(session, "U"));
            Assert.Equal("GROUP", Say(session, "U"));
        }

        [Fact]
        public void AChangingCommandAfterAnOpenGroupIsOneStepWithIt()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Run(session, "TE");
            Run(session, "CIRCLE", P(5, 5), "1");

            Assert.Equal("CIRCLE GROUP TE", Say(session, "U"));
            Assert.Empty(session.Document.ModelSpace.Block.OfType<DxfCircle>());
            Assert.Equal(1, Lines(session));
            Assert.Equal("GROUP TE CIRCLE|Everything has been redone", Say(session, "REDO"));
            Assert.Single(session.Document.ModelSpace.Block.OfType<DxfCircle>());
            Say(session, "U");
            Assert.StartsWith("LINE", Say(session, "U"));
        }

        [Fact]
        public void AFormOfARegenAndALineIsOneStep()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            session.Feed("(progn (command \"REGEN\") (command \"LINE\" \"3,0\" \"3,5\" \"\") (princ))");

            Assert.Equal("(Lisp Expression) GROUP (Lisp Expression)", Say(session, "U"));
            Assert.Equal(1, Lines(session));
            Assert.Equal("GROUP (Lisp Expression) (Lisp Expression)|Everything has been redone", Say(session, "REDO"));
            Assert.Equal(2, Lines(session));
        }

        [Theory]
        [InlineData("ID", "TN")]
        [InlineData("LINE", "TN")]
        [InlineData("SETVAR", "TN")]
        [InlineData("TE", "TN")]
        [InlineData("TZ", "TN GROUP")]
        [InlineData("REDRAW", "TN")]
        public void ARoutineThatRanNoCommandNamesTheNextStep(string next, string words)
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Run(session, "TN");

            switch (next)
            {
                case "ID":
                    Run(session, "ID", P(1, 1));
                    break;
                case "LINE":
                    Line(session, 2);
                    break;
                case "SETVAR":
                    Run(session, "SETVAR", "USERI1", "3");
                    break;
                default:
                    Run(session, next);
                    break;
            }

            Assert.Equal(words, Say(session, "U").Split('|')[0]);
        }

        [Fact]
        public void TheNameIsTakenOnceAndForgottenByU()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Run(session, "TN");
            Assert.Equal("LINE", Say(session, "U").Split('|')[0]);
            Line(session, 2);
            Assert.Equal("LINE", Say(session, "U").Split('|')[0]);
            Run(session, "TL");
            Line(session, 3);
            Line(session, 4);
            Assert.Equal("LINE", Say(session, "U").Split('|')[0]);
            Assert.Equal("TL", Say(session, "U").Split('|')[0]);
        }

        [Fact]
        public void AnUnknownCommandClosesTheOpenGroup()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Line(session, 2);
            session.Feed("(progn (command \"REGEN\") (princ))");
            Run(session, "FOOBAR");

            Assert.Equal("GROUP (Lisp Expression) LINE LINE", Say(session, "UNDO", "3").Split('|')[0]);
            Assert.Equal(0, Lines(session));
        }

        [Fact]
        public void RedrawTypedTransparentlyIsAStepOfItsOwn()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            session.Feed("(progn (command \"REGEN\") (princ))");
            Run(session, "'_.REDRAW");

            Assert.Equal("'.REDRAW", Say(session, "U"));
            Assert.Equal("GROUP (Lisp Expression)", Say(session, "U"));
            Assert.StartsWith("LINE", Say(session, "U"));
        }

        [Fact]
        public void RedrawInsideACommandIsNoStepAndGoesOn()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Run(session, "LINE", P(3, 0), "'_.REDRAW", P(3, 5), Enter);

            Assert.DoesNotContain(session.History, l => l.Contains("transparently"));
            Assert.Equal(2, Lines(session));
            Assert.Equal("LINE", Say(session, "U"));
            Assert.Equal(1, Lines(session));
            Assert.StartsWith("LINE", Say(session, "U"));
        }

        [Fact]
        public void ZoomTypedTransparentlyAtTheCommandPromptIsNamedSo()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Line(session, 200);
            Run(session, "'_.ZOOM", "W", P(-5, -5), P(5, 5));

            Assert.Equal("'.ZOOM", Say(session, "U"));
        }
    }
}
