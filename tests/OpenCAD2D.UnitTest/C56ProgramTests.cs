using System;
using System.IO;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Programs as AutoCAD 2021's accoreconsole ran them (package c56): where the prompts of a <c>command</c> stand when
    /// its arguments ask the user, the lines of a SCRIPT a routine ran, and who may run <c>command</c>.
    /// </summary>
    public sealed class C56ProgramTests : IDisposable
    {
        // Ends a routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>The lines after the form's own echo, the form fed and then each answer.</summary>
        private static string Transcript(string form, params string[] answers)
        {
            CadCommandSession session = Session(Blank());
            session.Feed("(setvar \"FILEDIA\" 0)");
            int before = session.History.Count;
            session.Feed(form);

            foreach (string answer in answers)
            {
                if (answer.Length == 0)
                {
                    session.Enter();
                }
                else
                {
                    session.Feed(answer);
                }
            }

            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static string Lines(params string[] lines) => string.Join("\n", lines);

        private const string First = "Specify first point:";
        private const string Next = "Specify next point or [Undo]:";
        private const string Close = "Specify next point or [Close/Undo]:";

        [Fact]
        public void AGetFunctionAsksAfterTheCommandsPrompt()
        {
            Assert.Equal(
                Lines("_.LINE", First + " PA: 30,1", Next + " 5,5", Next, "Command: nil"),
                Transcript("(command \"_.LINE\" (getpoint \"PA: \") \"5,5\" \"\")", "30,1")
            );
            Assert.Equal(
                Lines("_.LINE", First + " 1,1", Next + " PB: 30,2", Next, "Command: nil"),
                Transcript("(command \"_.LINE\" \"1,1\" (getpoint \"PB: \") \"\")", "30,2")
            );
        }

        [Fact]
        public void TwoGetFunctionsOfOneCall()
        {
            Assert.Equal(
                Lines(
                    "_.LINE",
                    First + " 1,1",
                    Next + " 2,2",
                    Next + " PC: 30,3",
                    Close + " PD: 30,4",
                    Close,
                    "Command: nil"
                ),
                Transcript(
                    "(command \"_.LINE\" \"1,1\" \"2,2\" (getpoint \"PC: \") (getpoint \"PD: \") \"\")",
                    "30,3",
                    "30,4"
                )
            );
        }

        [Theory]
        // A number or a text the user typed is echoed again, alone; a point writes nothing.
        [InlineData(
            "(command \"_.CIRCLE\" \"0,0\" (getdist \"DA: \"))",
            "5",
            "Specify radius of circle or [Diameter]: DA: 5|5"
        )]
        [InlineData(
            "(command \"_.CIRCLE\" \"0,0\" (getreal \"RM: \"))",
            "2",
            "Specify radius of circle or [Diameter]: RM: 2|2"
        )]
        public void ARadiusAsked(string form, string answer, string expected)
        {
            string text = Transcript(form, answer);

            Assert.Contains(expected.Replace("|", "\n"), text);
        }

        [Theory]
        // getpoint with no message, and a routine's text before the argument is given.
        [InlineData(
            "(command \"_.LINE\" (getpoint) \"3,3\" \"\")",
            "30,7",
            "Specify first point: 30,7|Specify next point or [Undo]: 3,3"
        )]
        [InlineData(
            "(command \"_.LINE\" (progn (princ \"Q1\") \"1,1\") \"2,2\" \"\")",
            "",
            "Specify first point: Q11,1|Specify next point or [Undo]: 2,2"
        )]
        [InlineData(
            "(command \"_.LINE\" (progn (princ \"\\n\") \"1,1\") \"2,2\" \"\")",
            "",
            "Specify first point:|1,1|Specify next point or [Undo]: 2,2"
        )]
        [InlineData(
            "(progn (command \"_.LINE\") (princ \"abc\") (command \"1,1\" \"2,2\" \"\"))",
            "",
            "Specify first point: abc1,1|Specify next point or [Undo]: 2,2"
        )]
        [InlineData(
            "(progn (command \"_.LINE\") (setq p (getpoint \"X: \")) (command \"2,2\" \"\"))",
            "30,1",
            "Specify first point: X: 30,1|2,2|Specify next point or [Undo]:"
        )]
        [InlineData(
            "(command \"_.LINE\" (progn (getpoint \"X: \") \"1,1\") \"2,2\" \"\")",
            "30,1",
            "Specify first point: X: 30,1|1,1|Specify next point or [Undo]: 2,2"
        )]
        [InlineData(
            "(command \"_.LINE\" (progn (getpoint \"X: \") (car 1)))",
            "30,1",
            "Specify first point: X: 30,1|; error: bad argument type: consp 1"
        )]
        [InlineData("(command \"_.LINE\" (exit))", "", "Specify first point: ; error: quit / exit abort")]
        [InlineData(
            "(progn (command \"_.LINE\") (getint \"N: \") (princ))",
            "5",
            "Specify first point: N: 5|Specify first point:"
        )]
        public void ThePromptAndWhatFollowsIt(string form, string answer, string expected)
        {
            string text = answer.Length == 0 ? Transcript(form) : Transcript(form, answer);

            Assert.Contains(expected.Replace("|", "\n"), text);
        }

        [Fact]
        public void EntselAsAnArgumentIsEchoedOnce()
        {
            string text = Transcript(
                "(progn (command \"_.LINE\" \"0,0\" \"10,0\" \"\") (command \"_.ERASE\" (entsel \"EA: \") \"\"))",
                "5,0"
            );

            Assert.Contains("Select objects: EA: 5,0\n1 found\nSelect objects:", text);
        }

        [Theory]
        // The value of command, vl-cmdf or command-s is no function, and command is refused by name by the vl- functions.
        [InlineData("(vl-catch-all-apply 'command (list \"_.REGEN\"))", "bad order function: COMMAND")]
        [InlineData("(vl-catch-all-apply (function command) nil)", "bad order function: COMMAND")]
        [InlineData("(vl-some 'command '(\"_.REGEN\"))", "bad order function: COMMAND")]
        [InlineData("(vl-every 'command '(\"_.REGEN\"))", "bad order function: COMMAND")]
        [InlineData("(vl-member-if 'command '(\"_.REGEN\"))", "bad order function: COMMAND")]
        [InlineData("(vl-remove-if 'command '(\"_.REGEN\"))", "bad order function: COMMAND")]
        [InlineData("(vl-remove-if-not 'command '(\"_.REGEN\"))", "bad order function: COMMAND")]
        [InlineData("(vl-sort '(\"a\" \"b\") 'command)", "bad order function: COMMAND")]
        [InlineData("(vl-sort-i '(\"a\" \"b\") 'command)", "bad order function: COMMAND")]
        [InlineData("(progn (setq cc command) (cc \"_.REGEN\"))", "cannot apply special form: COMMAND")]
        public void CommandRefused(string form, string error)
        {
            CadCommandSession session = Session(Blank());

            string text = Value(session, form);

            Assert.Equal("; error: " + error, text);
        }

        [Theory]
        [InlineData("(apply command '(\"_.REGEN\"))", "COMMAND")]
        [InlineData("(vl-catch-all-apply command '(\"_.REGEN\"))", "COMMAND")]
        [InlineData("(mapcar command '(\"_.REGEN\"))", "COMMAND")]
        [InlineData("(apply vl-cmdf '(\"_.REGEN\"))", "VL-CMDF")]
        [InlineData("(apply command-s '(\"_.REGEN\"))", "COMMAND-S")]
        public void TheValueOfACommandFunctionIsNoFunction(string form, string name)
        {
            string text = Value(Session(Blank()), form);

            Assert.StartsWith("; error: bad function: #<SUBR", text);
            Assert.Contains(name, text);
        }

        [Theory]
        [InlineData("(apply 'command '(\"_.LINE\" \"0,0\" \"1,1\" \"\"))")]
        [InlineData("(mapcar 'command '(\"_.LINE\") '(\"0,0\") '(\"1,1\") '(\"\"))")]
        [InlineData("(vl-catch-all-apply 'apply (list 'command (list \"_.LINE\" \"0,0\" \"1,1\" \"\")))")]
        [InlineData("(vl-catch-all-apply 'vl-cmdf (list \"_.LINE\" \"0,0\" \"1,1\" \"\"))")]
        [InlineData("(vl-catch-all-apply 'command-s (list \"_.LINE\" \"0,0\" \"1,1\" \"\"))")]
        [InlineData("(progn (setq cc 'command) (apply cc (list \"_.LINE\" \"0,0\" \"1,1\" \"\")))")]
        [InlineData("(progn (setq cc vl-cmdf) (cc \"_.LINE\" \"0,0\" \"1,1\" \"\"))")]
        [InlineData("(vl-catch-all-apply '(lambda () (command \"_.LINE\" \"0,0\" \"1,1\" \"\")) nil)")]
        public void CommandStillRuns(string form)
        {
            CadCommandSession session = Session(Blank());

            Value(session, form);

            Assert.Equal("1", Value(session, "(sslength (ssget \"_X\"))"));
        }

        [Fact]
        public void TheOuterCatchSeesBadOrderFunction()
        {
            string text = Value(
                Session(Blank()),
                "(vl-catch-all-error-message (vl-catch-all-apply '(lambda () (vl-catch-all-apply 'command nil)) nil))"
            );

            Assert.Equal("\"bad order function: COMMAND\"", text);
        }

        // Runs a routine after SCRIPT of the lines given, the answers typed after it.
        private static string Scripted(string lines, string after, params string[] answers)
        {
            string script = Path.Combine(Path.GetTempPath(), "c56-" + Guid.NewGuid().ToString("N") + ".scr");
            File.WriteAllText(script, lines);

            try
            {
                return Transcript(
                    "(progn (command \"_.SCRIPT\" \"" + script.Replace('\\', '/') + "\") " + after + ")",
                    answers
                );
            }
            finally
            {
                File.Delete(script);
            }
        }

        [Theory]
        [InlineData("7,7\n", "(prin1 (getpoint \"P1: \"))", "Command: P1: 7,7|(7.0 7.0 0.0)")]
        [InlineData(
            "hello world\nsecond\n",
            "(prin1 (list (getstring T \"S1: \") (getstring \"S2: \")))",
            "(\"hello world\" \"second\")"
        )]
        [InlineData(
            "5\n2.5\n3\nAll\n",
            "(setq a (getint \"I: \") b (getreal \"R: \") c (getdist \"D: \"))(initget \"All\")(prin1 (list a b c (getkword \"K: \")))",
            "(5 2.5 3.0 \"All\")"
        )]
        [InlineData("\n6,6\n", "(prin1 (list (getpoint \"P1: \") (getpoint \"P2: \")))", "(nil (6.0 6.0 0.0))")]
        [InlineData(
            "7,7\n8,8\n",
            "(getpoint \"P1: \")(car 1)",
            "; error: bad argument type: consp 1|Command: 8,8|Unknown command"
        )]
        [InlineData(
            "7,7\n(princ \"LEFT\")\n",
            "(defun c:zz () (prin1 (getpoint \"P1: \"))) (c:zz)",
            "(7.0 7.0 0.0)|Command: (princ \"LEFT\")"
        )]
        public void AScriptsLinesAnswerTheRoutine(string lines, string after, string expected)
        {
            string text = Scripted(lines, after);

            Assert.Contains(expected.Replace("|", "\n"), text);
        }

        [Theory]
        // A line the prompt refuses stops the script, and the user answers.
        [InlineData(
            "abc\n8,8\n",
            "(prin1 (getpoint \"P1: \"))(princ)",
            "Command: P1: abc|Invalid point.|P1: 30,1|(30.0 1.0 0.0)"
        )]
        [InlineData(
            "(princ 1)\n8,8\n",
            "(prin1 (getpoint \"P1: \"))(princ)",
            "Can't reenter LISP.|Invalid point.|P1: 30,1"
        )]
        public void ARefusedLineStopsTheScript(string lines, string after, string expected)
        {
            string text = Scripted(lines, after, "30,1");

            Assert.Contains(expected.Replace("|", "\n"), text);
            Assert.DoesNotContain("Unknown command \"8,8\"", text);
        }

        [Fact]
        public void APauseReadsTheScriptAndSsgetAndEntselDo()
        {
            string text = Scripted("8,8\n", "(command \"_.LINE\" pause \"4,4\" \"\")");
            Assert.Contains(First + " 8,8\n" + Next + " 4,4", text);

            text = Scripted(
                "0.5,0\n0.5,0\n\n",
                "(command \"_.LINE\" \"0,0\" \"1,0\" \"\") (setq e (entsel \"E1: \") g (ssget)) (prin1 (list (if e T) (if g (sslength g))))"
            );
            Assert.Contains("(T 1)", text);
        }

        [Theory]
        // AutoCAD 2021 (c56 review): a second SCRIPT takes the place of the one that runs, and its lines answer what the
        // routine asks then; nothing of it waits for a later command, and the lines of the first are dropped.
        [InlineData(
            "9,9\n",
            "6,6\n",
            "(progn (command \"_.SCRIPT\" \"$A\") (setq p (getpoint \"P: \")) (command \"_.SCRIPT\" \"$B\") (setq q (getpoint \"Q: \"))(prin1 (list p q))(princ))",
            "((9.0 9.0 0.0) (6.0 6.0 0.0))"
        )]
        [InlineData(
            "(c:zz)\n8,8\n",
            "6,6\n",
            "(progn (defun c:zz () (command \"_.SCRIPT\" \"$B\") (prin1 (getpoint \"Z: \"))(princ)) (command \"_.SCRIPT\" \"$A\"))",
            "(6.0 6.0 0.0)"
        )]
        [InlineData(
            "(command \"_.SCRIPT\" \"$B\")\n8,8\n",
            "(princ \"SECOND\")\n",
            "(command \"_.SCRIPT\" \"$A\")",
            "SECOND"
        )]
        public void ASecondScriptTakesThePlaceOfTheFirst(string first, string second, string form, string expected)
        {
            string stem = Path.Combine(Path.GetTempPath(), "c56-" + Guid.NewGuid().ToString("N"));
            string a = stem + "a.scr";
            string b = stem + "b.scr";
            File.WriteAllText(a, first.Replace("$B", b.Replace('\\', '/')));
            File.WriteAllText(b, second);

            try
            {
                CadCommandSession session = Session(Blank());
                session.Feed("(setvar \"FILEDIA\" 0)");
                session.Feed(form.Replace("$A", a.Replace('\\', '/')).Replace("$B", b.Replace('\\', '/')));
                string text = string.Join("\n", session.History);

                Assert.Contains(expected, text);
                Assert.DoesNotContain("Unknown command \"8,8\"", text);
                Assert.False(session.IsScriptPending);
                Assert.False(session.IsLispWaiting);
            }
            finally
            {
                File.Delete(a);
                File.Delete(b);
            }
        }

        [Fact]
        public void CmdactiveSaysAScriptWaits()
        {
            string text = Scripted("7,7\n", "(prin1 (getvar \"CMDACTIVE\"))(princ)");

            Assert.Contains("4\nCommand: 7,7", text);
        }
    }
}
