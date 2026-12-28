using System;
using System.IO;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Programs as AutoCAD 2021's accoreconsole ran them (package c52): <c>command</c> one argument at a time,
    /// <c>command-s</c> inside a waiting command, a script a <c>command</c> runs, a new drawing's multiline style and
    /// materials, CMLSTYLE after <c>dictrename</c> and the <c>entget</c> of a BLOCK_RECORD.
    /// </summary>
    public sealed class C52ProgramTests : IDisposable
    {
        // Ends a routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private const string Count = "(if (setq z (ssget \"_X\")) (sslength z) 0)";

        private static CadCommandSession Drawn() => Session(Blank());

        [Theory]
        // The arguments before the one that fails are given to the command, which waits.
        [InlineData("(command \"_.LINE\" \"1,1\" \"2,2\" (car 1) \"\")", "1", "1")]
        [InlineData("(command \"_.LINE\" \"1,1\" \"2,2\" \"3,1\" (foo) \"4,4\" \"\")", "2", "1")]
        [InlineData("(command \"_.CIRCLE\" \"1,1\" (car 1))", "0", "1")]
        // command-s evaluates them all first, and so does vl-cmdf.
        [InlineData("(command-s \"_.LINE\" \"1,1\" \"2,2\" (car 1) \"\")", "0", "0")]
        [InlineData("(vl-cmdf \"_.LINE\" \"1,1\" \"2,2\" (car 1) \"\")", "0", "0")]
        public void AnArgumentThatFails(string form, string lines, string active)
        {
            CadCommandSession session = Drawn();

            Run(session, form);

            Assert.Equal(active, session.IsRunning ? "1" : "0");
            session.Escape();
            Assert.Equal(lines, Value(session, Count));
        }

        [Fact]
        public void ApplyStillGivesCommandItsValues()
        {
            CadCommandSession session = Drawn();

            Value(session, "(apply 'command (list \"_.LINE\" '(0.0 0.0) '(5.0 5.0) \"\"))");

            Assert.Equal("1", Value(session, Count));
        }

        [Theory]
        // The command named runs inside the one waiting, which goes on: LINE 0,0 to 3,3 and the other line.
        [InlineData("(command-s \"_.LINE\" \"1,1\" \"2,2\" \"\")", "2")]
        public void CommandSInsideAWaitingCommand(string inner, string objects)
        {
            CadCommandSession session = Drawn();

            Run(session, "(progn (command \"_.LINE\" \"0,0\") " + inner + " (command \"3,3\" \"\") (princ))");

            Assert.False(session.IsRunning, session.PromptText);
            Assert.Equal(objects, Value(session, Count));
        }

        [Theory]
        // One its arguments leave unfinished waits for the user, as at the top; the waiting command goes on after it.
        [InlineData("\"_.CIRCLE\" \"5,5\"", "2", "2")]
        [InlineData("\"_.CIRCLE\" \"5,5\"", "<Esc>", "1")]
        // The same command inside itself.
        [InlineData("\"_.LINE\" \"0,8\"", "1,8|", "2")]
        public void CommandSInsideAWaitingCommand_LeftUnfinished(string inner, string typed, string objects)
        {
            CadCommandSession session = Drawn();
            Run(
                session,
                "(progn (command \"_.LINE\" \"0,0\") (command-s " + inner + ") (command \"3,3\" \"\") (princ))"
            );

            Assert.True(session.IsRunning);

            foreach (string input in typed.Split('|'))
            {
                if (input == "<Esc>")
                {
                    session.Escape();
                }
                else
                {
                    Run(session, input.Length == 0 ? Enter : (object)input);
                }
            }

            WaitingRoutines.EndAll();
            Assert.False(session.IsRunning, session.PromptText);
            Assert.Equal(objects, Value(session, Count));
        }

        [Fact]
        public void AScriptOfACommand_ReadsItsLinesOfAutoLispOnceTheRoutineIsDone()
        {
            string script = Path.Combine(Path.GetTempPath(), "c52-" + Guid.NewGuid().ToString("N") + ".scr");
            File.WriteAllText(script, "(command \"_.LINE\" \"1,1\")\n2,2\n\n");

            try
            {
                CadCommandSession session = Drawn();
                Value(session, "(setvar \"FILEDIA\" 0)");

                Run(session, "(command \"_.SCRIPT\" \"" + script.Replace('\\', '/') + "\")");

                Assert.DoesNotContain(session.History, l => l.Contains("Unknown command"));
                Assert.Equal("1", Value(session, Count));
            }
            finally
            {
                File.Delete(script);
            }
        }

        [Fact]
        public void ANewDrawingHasTheStandardMultilineStyleAndTheThreeMaterials()
        {
            CadCommandSession session = Session(CadDocument.From(CadTemplate.CreateMetric(), "new.dxf"));

            Assert.Equal(
                "\"STANDARD\"",
                Value(
                    session,
                    "(cdr (assoc 2 (dictsearch (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_MLINESTYLE\"))) \"Standard\")))"
                )
            );
            Assert.Equal(
                "(0.5 -0.5)",
                Value(
                    session,
                    "(mapcar 'cdr (vl-remove-if-not '(lambda (g) (= 49 (car g))) (dictsearch (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_MLINESTYLE\"))) \"Standard\")))"
                )
            );
            Assert.Equal(
                "(\"ByBlock\" \"ByLayer\" \"Global\")",
                Value(
                    session,
                    "(mapcar 'cdr (vl-remove-if-not '(lambda (g) (= 3 (car g))) (dictsearch (namedobjdict) \"ACAD_MATERIAL\")))"
                )
            );
        }

        [Fact]
        public void CmlstyleFollowsDictrenameOfTheCurrentStyle()
        {
            CadCommandSession session = Session(CadDocument.From(CadTemplate.CreateMetric(), "new.dxf"));
            Value(session, "(setq sl (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_MLINESTYLE\"))))");

            Value(session, "(dictrename sl \"Standard\" \"Foo\")");
            Value(session, "(dictrename sl \"Foo\" \"Bar\")");

            Assert.Equal("\"BAR\"", Value(session, "(getvar \"CMLSTYLE\")"));
        }

        [Fact]
        public void EntgetOfABlockRecord_ListsTheBlocksBeginningAndItsReferences()
        {
            CadCommandSession session = Drawn();
            Value(session, "(command \"_.LINE\" \"0,0\" \"10,0\" \"\")");
            Value(session, "(command \"_.-BLOCK\" \"BB\" \"0,0\" (entlast) \"\")");
            Value(session, "(command \"_.-INSERT\" \"BB\" \"0,0\" \"1\" \"1\" \"0\")");
            Value(session, "(command \"_.-INSERT\" \"BB\" \"0,5\" \"1\" \"1\" \"0\")");
            Value(session, "(setq r (entget (cdr (assoc 330 (entget (tblobjname \"BLOCK\" \"BB\"))))))");

            Assert.Equal(
                "(-1 0 330 5 100 100 2 360 340 102 331 331 102 70 280 281)",
                Value(session, "(mapcar 'car r)")
            );
            Assert.Equal("T", Value(session, "(= (cdr (assoc 360 r)) (tblobjname \"BLOCK\" \"BB\"))"));
            Assert.Equal("T", Value(session, "(= (cdr (assoc 331 (reverse r))) (entlast))"));
            // entmod takes the list back as it gave it.
            Assert.Equal("T", Value(session, "(if (entmod r) T)"));
        }

        [Fact]
        public void EntgetOfABlockRecordAFileHoldsTheReferencesOf_ListsTheDrawingsOwnOnce()
        {
            // A file AutoCAD saved holds {BLKREFS in the record: it is what the drawing had then.
            CadCommandSession session = Drawn();
            Value(session, "(command \"_.LINE\" \"0,0\" \"10,0\" \"\")");
            Value(session, "(command \"_.-BLOCK\" \"BB\" \"0,0\" (entlast) \"\")");
            Value(session, "(command \"_.-INSERT\" \"BB\" \"0,0\" \"1\" \"1\" \"0\")");
            string insert = Value(session, "(cdr (assoc 5 (entget (entlast))))").Trim('"');
            string path = Path.Combine(Path.GetTempPath(), "c52-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                session.Document.SaveAs(path);
                string[] lines = File.ReadAllLines(path);
                int record = Array.FindIndex(lines, l => l == "BB");
                int layout = Array.FindIndex(lines, record, l => l.Trim() == "340") + 2;
                File.WriteAllLines(
                    path,
                    lines
                        .Take(layout)
                        .Concat(new[] { "102", "{BLKREFS", "331", insert, "102", "}" })
                        .Concat(lines.Skip(layout))
                );
                session = Session(CadDocument.From(CadDrawingFile.Open(path), path));
                Value(session, "(setq r (entget (cdr (assoc 330 (entget (tblobjname \"BLOCK\" \"BB\"))))))");

                Assert.Equal(
                    "(-1 0 330 5 100 100 2 360 340 102 331 102 70 280 281)",
                    Value(session, "(mapcar 'car r)")
                );
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
