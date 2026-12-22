using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The refit of a fitted or aligned TEXT, ATTDEF and ATTRIB made or changed by <c>entmake</c> and <c>entmod</c> (numbers as
    /// AutoCAD 2021's console gave them in opencad2d.shx), <c>acad_truecolordlg</c>, <c>initcommandversion</c>, and members of
    /// the object model (AutoCAD's documented behaviour, the console having no object model).
    /// </summary>
    public sealed class LispLs1Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession InShx(bool vertical = false)
        {
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            database.TextStyleTable["Standard"].IsVertical = vertical;
            return Session(CadDocument.From(database, "shx.dxf"));
        }

        private static CadCommandSession Loaded(CadCommandSession session = null)
        {
            session = session ?? Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq app (vlax-get-acad-object) doc (vla-get-ActiveDocument app))");
            Value(session, "(setq ms (vla-get-ModelSpace doc))");
            return session;
        }

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form.Length > 0 && form[0] != '(' && form[0] != '!' ? "!" + form : form);
            string text = string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
            return Regex.Replace(text, @"(#<VLA-OBJECT \w+) [0-9a-f]{16}>", "$1 @>");
        }

        // rtos, so that a number keeps more digits than the command line writes.
        private static double Number(CadCommandSession session, string form) =>
            double.Parse(Value(session, "(rtos " + form + " 2 8)").Trim('"'), CultureInfo.InvariantCulture);

        private static double Group(CadCommandSession session, int code) =>
            Number(session, "(cdr (assoc " + code + " (entget (entlast))))");

        private static void Near(double expected, double actual) =>
            Assert.InRange(actual, expected - 1E-5, expected + 1E-5);

        private static string Md(int code, string value) =>
            "(progn (setq e (entget (entlast))) (entmod (subst (cons "
            + code
            + " "
            + value
            + ") (assoc "
            + code
            + " e) e)) (princ))";

        private static string Text(int across, string extra = "") =>
            "(progn (entmake (list '(0 . \"TEXT\") (list 10 7.0 3.0 0.0) '(40 . 10.0) '(1 . \"iiii\") '(41 . 0.5) "
            + extra
            + " '(72 . "
            + across
            + ") (list 11 200.0 0.0 0.0))) (princ))";

        #region Fit and Align

        [Fact]
        public void EntmakeAndEntmod_OfAFittedText_RefitItsWidthAndTurn()
        {
            CadCommandSession session = InShx();
            Value(session, Text(5));
            Near(26.441550, Group(session, 41));
            Near(10.0, Group(session, 40));
            Near(6.267643, Group(session, 50));

            Value(session, Md(10, "'(9.0 4.0 0.0)"));
            Near(26.170121, Group(session, 41));
            Near(6.262246, Group(session, 50));
            Value(session, Md(40, "5.0"));
            Near(52.340241, Group(session, 41));
            Value(session, Md(41, "0.7"));
            Near(52.340241, Group(session, 41));
            Value(session, Md(1, "\"iiiiiiii\""));
            Near(24.972795, Group(session, 41));
            Value(session, Md(11, "'(100.0 0.0 0.0)"));
            Near(11.906911, Group(session, 41));
            Near(6.239258, Group(session, 50));
            Value(session, Md(50, "1.0"));
            Near(6.239258, Group(session, 50));
        }

        [Fact]
        public void EntmakeAndEntmod_OfAnAlignedText_RefitItsHeightAndTurn()
        {
            CadCommandSession session = InShx();
            Value(session, Text(3));
            Near(528.830999, Group(session, 40));
            Near(0.5, Group(session, 41));
            Near(6.267643, Group(session, 50));

            Value(session, Md(10, "'(9.0 4.0 0.0)"));
            Near(523.402412, Group(session, 40));
            Value(session, Md(40, "5.0"));
            Near(523.402412, Group(session, 40));
            Value(session, Md(41, "0.7"));
            Near(373.858865, Group(session, 40));
            Value(session, Md(1, "\"iiiiiiii\""));
            Near(178.377106, Group(session, 40));
            Value(session, Md(11, "'(100.0 0.0 0.0)"));
            Near(85.049365, Group(session, 40));
        }

        [Theory]
        [InlineData(5, 41, 1.043257)]
        [InlineData(3, 40, 20.865132)]
        public void Entmod_OfALeftTextSetToFitOrAlign_FitsItToTheSecondPoint(int across, int code, double expected)
        {
            CadCommandSession session = InShx();
            Value(
                session,
                "(progn (entmake (list '(0 . \"TEXT\") (list 10 7.0 3.0 0.0) '(40 . 10.0) '(1 . \"iiii\") '(41 . 0.5))) (princ))"
            );
            Value(session, Md(72, across.ToString(CultureInfo.InvariantCulture)));
            Near(expected, Group(session, code));
            Near(3.546484, Group(session, 50));
        }

        [Fact]
        public void Entmake_OfABackwardOrReversedFittedText_TurnsItAsAutoCad()
        {
            CadCommandSession session = InShx();
            Value(session, Text(5, "'(71 . 2)"));
            Near(3.126050, Group(session, 50));
            Near(26.441550, Group(session, 41));
            Near(10.0, Group(session, 40));
            Value(session, Md(8, "\"0\""));
            Near(26.441550, Group(session, 41));

            Value(session, Text(3, "'(71 . 6)"));
            Near(3.126050, Group(session, 50));
            Near(528.830999, Group(session, 40));
            Near(0.5, Group(session, 41));
            Value(session, Md(41, "1.0"));
            Near(264.4155, Group(session, 40));

            Value(session, Text(5, "'(71 . 4)"));
            Near(6.267643, Group(session, 50));
            Near(26.441550, Group(session, 41));
            Assert.Equal("4", Value(session, "(cdr (assoc 71 (entget (entlast))))"));
            Assert.Equal("(10 7.0 3.0 0.0)", Value(session, "(assoc 10 (entget (entlast)))"));

            Value(
                session,
                "(progn (entmake (list '(0 . \"ATTDEF\") (list 10 7.0 3.0 0.0) '(40 . 10.0) '(1 . \"i\") '(41 . 0.5) '(71 . 2) '(72 . 5) (list 11 200.0 0.0 0.0) '(3 . \"p\") '(2 . \"WWWWWWWW\") '(70 . 0))) (princ))"
            );
            Near(2.218659, Group(session, 41));

            Value(
                session,
                "(progn (entmake (list '(0 . \"TEXT\") (list 10 7.0 3.0 2.0) '(40 . 10.0) '(1 . \"iiii\") '(72 . 5) (list 11 200.0 0.0 5.0))) (princ))"
            );
            Assert.Equal("2.0", Value(session, "(cadddr (assoc 11 (entget (entlast))))"));
        }

        [Theory]
        [InlineData(5, 41, 26.441550)]
        [InlineData(3, 40, 528.830999)]
        public void EntmakeAndEntmod_OfAFittedTextWithAVerticalMode_FitItAndKeepTheMode(
            int across,
            int code,
            double expected
        )
        {
            CadCommandSession session = InShx();
            Value(session, Text(across, "'(73 . 2)"));
            Near(expected, Group(session, code));
            Near(6.267643, Group(session, 50));

            Value(session, Md(8, "\"0\""));
            Near(expected, Group(session, code));
            Assert.Equal("2", Value(session, "(cdr (assoc 73 (entget (entlast))))"));
            Assert.Equal("(10 7.0 3.0 0.0)", Value(session, "(assoc 10 (entget (entlast)))"));
            Assert.Equal("(11 200.0 0.0 0.0)", Value(session, "(assoc 11 (entget (entlast)))"));
        }

        [Theory]
        [InlineData(5, 41, 2.218659, 8.885669)]
        [InlineData(3, 40, 44.373176, 63.469063)]
        public void EntmakeAndEntmod_OfAnAttributeDefinition_FitItByItsTag(
            int across,
            int code,
            double made,
            double changed
        )
        {
            CadCommandSession session = InShx();
            Value(
                session,
                "(progn (entmake (list '(0 . \"ATTDEF\") (list 10 7.0 3.0 0.0) '(40 . 10.0) '(1 . \"i\") '(41 . 0.5) '(72 . "
                    + across
                    + ") (list 11 200.0 0.0 0.0) '(3 . \"p\") '(2 . \"WWWWWWWW\") '(70 . 0))) (princ))"
            );
            Near(made, Group(session, code));

            Value(session, Md(10, "'(9.0 4.0 0.0)"));
            Value(session, Md(across == 5 ? 40 : 41, across == 5 ? "5.0" : "0.7"));
            Value(session, Md(2, "\"WWWW\""));
            Near(changed, Group(session, code));
        }

        [Theory]
        [InlineData(5, 41, 26.441550, 25.231806)]
        [InlineData(3, 40, 528.830999, 180.227185)]
        public void EntmakeAndEntmod_OfAnAttribute_FitItByItsValue(int across, int code, double made, double changed)
        {
            CadCommandSession session = InShx();
            Value(session, "(progn (entmake '((0 . \"BLOCK\") (2 . \"B\") (10 0.0 0.0 0.0) (70 . 2))) (princ))");
            Value(
                session,
                "(progn (entmake '((0 . \"ATTDEF\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"d\") (3 . \"p\") (2 . \"TAG\") (70 . 0))) (princ))"
            );
            Value(session, "(progn (entmake '((0 . \"ENDBLK\"))) (princ))");
            Value(session, "(progn (entmake '((0 . \"INSERT\") (66 . 1) (2 . \"B\") (10 0.0 0.0 0.0))) (princ))");
            Value(
                session,
                "(progn (entmake (list '(0 . \"ATTRIB\") (list 10 7.0 3.0 0.0) '(40 . 10.0) '(41 . 0.5) '(1 . \"iiii\") '(2 . \"TAG\") '(70 . 0) '(72 . "
                    + across
                    + ") (list 11 200.0 0.0 0.0))) (princ))"
            );
            Value(session, "(progn (entmake '((0 . \"SEQEND\"))) (princ))");
            Value(session, "(setq at (entnext (entlast)))");
            string read = "(cdr (assoc " + code + " (entget at)))";
            Near(made, Number(session, read));

            string set = "(progn (setq e (entget at)) (entmod (subst (cons {0} {1}) (assoc {0} e) e)) (princ))";

            if (across == 5)
            {
                Value(session, string.Format(CultureInfo.InvariantCulture, set, 40, "5.0"));
                Near(52.883100, Number(session, read));
            }
            else
            {
                Value(session, string.Format(CultureInfo.InvariantCulture, set, 41, "0.7"));
                Near(377.736428, Number(session, read));
            }

            Value(session, string.Format(CultureInfo.InvariantCulture, set, 1, "\"iiiiiiii\""));
            Near(changed, Number(session, read));
        }

        #endregion

        #region acad_truecolordlg and initcommandversion

        [Theory]
        [InlineData("5", "((62 . 5))", "(62 . 1)")]
        [InlineData("420:16744448", "((62 . 30) (420 . 16744448))", "(420 . 255)")]
        public void AcadTruecolordlg_GivesTheColourTheWindowChose(string answer, string expected, string given)
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<CadColorDialogRequest>();
            session.UiRequested += (sender, e) =>
            {
                if (e.ColorDialog != null)
                {
                    seen.Add(e.ColorDialog);
                    e.Answer = answer;
                    e.Handled = true;
                }
            };

            Assert.Equal(expected, Value(session, "(acad_truecolordlg '" + given + ")"));
            Assert.Equal(expected, Value(session, "(acad_truecolordlg '" + given + " nil '(62 . 3))"));
            Assert.True(seen[0].OffersTrueColor);
            Assert.True(seen[0].OffersByLayerAndByBlock);
            Assert.False(seen[1].OffersByLayerAndByBlock);
        }

        [Fact]
        public void AcadTruecolordlg_StartsOnTheColourGiven()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<CadColorDialogRequest>();
            session.UiRequested += (sender, e) =>
            {
                if (e.ColorDialog != null)
                {
                    seen.Add(e.ColorDialog);
                }
            };

            Value(session, "(acad_truecolordlg '(62 . 12))");
            Value(session, "(acad_truecolordlg '(420 . 255))");

            Assert.Equal(12, seen[0].ColorNumber);
            Assert.Null(seen[0].TrueColor);
            Assert.Equal(255, seen[1].TrueColor);
        }

        [Fact]
        public void AcadTruecolordlg_IsNilWithNoWindowAndForAColourThatIsNone()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("nil", Value(session, "(acad_truecolordlg '(62 . 1))"));
            Assert.Equal("nil", Value(session, "(acad_truecolordlg '(62 . 300))"));
            Assert.Equal("nil", Value(session, "(acad_truecolordlg '(420 . -1))"));
            Assert.Equal("; error: bad argument type: consp 1", Value(session, "(acad_truecolordlg 1)"));
        }

        [Fact]
        public void Initcommandversion_IsTakenAndGivesNil()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("nil", Value(session, "(initcommandversion)"));
            Assert.Equal("nil", Value(session, "(initcommandversion 2)"));
            Assert.Equal("nil", Value(session, "(initcommandversion nil)"));
            Assert.Equal("; error: bad argument type: fixnump: \"2\"", Value(session, "(initcommandversion \"2\")"));
        }

        #endregion

        #region Members of the document and the application

        [Fact]
        public void HandleToObjectAndObjectIdToObject_GiveTheObject()
        {
            CadCommandSession session = Loaded();
            Value(
                session,
                "(progn (command \"_.LINE\" \"0,0\" \"5,0\" \"\") (setq o (vlax-ename->vla-object (entlast))))"
            );

            Assert.Equal("#<VLA-OBJECT IAcadLine @>", Value(session, "(vla-HandleToObject doc (vla-get-Handle o))"));
            Assert.Equal(
                "#<VLA-OBJECT IAcadLine @>",
                Value(session, "(vla-ObjectIdToObject doc (vla-get-ObjectID o))")
            );
            Assert.Equal(
                "; error: Automation Error. Unknown handle",
                Value(session, "(vla-HandleToObject doc \"FFFF\")")
            );
            Assert.Equal(
                "; error: Automation Error. Unknown handle",
                Value(session, "(vla-HandleToObject doc \"zz\")")
            );
            Assert.Equal("T", Value(session, "(vlax-method-applicable-p doc 'HandleToObject)"));
        }

        [Fact]
        public void PurgeAll_PurgesUnusedNamesInOneStepAndKeepsGeometry()
        {
            CadCommandSession session = Loaded();
            Value(session, "(progn (vla-Add (vla-get-Layers doc) \"UNUSED\") (princ))");
            Value(session, "(progn (entmake '((0 . \"LINE\") (10 1.0 1.0 0.0) (11 1.0 1.0 0.0))) (princ))");

            Value(session, "(progn (vla-PurgeAll doc) (princ))");

            Assert.Equal("nil", Value(session, "(tblsearch \"LAYER\" \"UNUSED\")"));
            Assert.Equal("1", Value(session, "(vla-get-Count ms)"));
        }

        [Fact]
        public void SaveAsAndSave_WriteTheDrawing()
        {
            string folder = Path.Combine(Path.GetTempPath(), "ls1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadCommandSession session = Loaded();
                string path = folder.Replace('\\', '/') + "/saved";
                Assert.Equal(
                    "; error: Automation Error. The drawing has no file yet: save it with SaveAs.",
                    Value(session, "(vla-Save doc)")
                );

                Value(session, "(progn (vla-SaveAs doc \"" + path + "\") (princ))");
                Assert.True(File.Exists(path + ".dwg"));
                Assert.Equal("\"saved.dwg\"", Value(session, "(vla-get-Name doc)"));

                Value(session, "(progn (command \"_.LINE\" \"0,0\" \"5,0\" \"\") (vla-Save doc) (princ))");
                Assert.Single(CadDocument.Open(path + ".dwg").ModelSpace.Block);

                Value(session, "(progn (vla-SaveAs doc \"" + path + "r12.dxf\" acR12_dxf) (princ))");
                Assert.Contains("AC1009", File.ReadAllText(path + "r12.dxf"));
                Value(session, "(progn (vla-SaveAs doc \"" + path + "b\" ac2010_dwg) (princ))");
                Assert.StartsWith("AC1024", File.ReadAllText(path + "b.dwg"));
                Assert.Equal(
                    "; error: Automation Error. Invalid argument",
                    Value(session, "(vla-SaveAs doc \"" + path + "c\" 999)")
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void SendCommand_RunsTheWordsOnceTheRoutineEnds()
        {
            CadCommandSession session = Loaded();

            Value(
                session,
                "(progn (vla-SendCommand doc \"_.LINE 0,0 5,0  \") (setq during (vla-get-Count ms)) (princ))"
            );

            Assert.Equal("0", Value(session, "during"));
            Assert.Equal("1", Value(session, "(vla-get-Count ms)"));
            Assert.Null(session.Prompt);

            Value(session, "(defun c:send () (vla-SendCommand doc \"_.CIRCLE\\n0,0\\n2\\n\") (princ))");
            session.Feed("SEND");
            Assert.Equal("2", Value(session, "(vla-get-Count ms)"));
        }

        [Fact]
        public void SendCommand_OfARoutineThatWaited_RunsOnceItEnds()
        {
            CadCommandSession session = Loaded();
            Value(
                session,
                "(defun c:ask () (getpoint \"\\nPoint: \") (vla-SendCommand doc \"_.LINE 0,0 5,0  \") (princ))"
            );

            session.Feed("ASK");
            session.Feed("1,1");

            Assert.Equal("1", Value(session, "(vla-get-Count ms)"));
            Assert.Null(session.Prompt);
        }

        [Theory]
        [InlineData("(chr 27) (chr 27)")]
        [InlineData("(chr 3) (chr 3)")]
        public void SendCommand_TakesTheEscapeCharactersAsEsc(string cancel)
        {
            CadCommandSession session = Loaded();

            Value(session, "(progn (vla-SendCommand doc (strcat " + cancel + " \"_.LINE 0,0 5,0  \")) (princ))");

            Assert.Equal("1", Value(session, "(vla-get-Count ms)"));
            Assert.Null(session.Prompt);
        }

        [Fact]
        public void SendCommand_WithAnEscape_LeavesTheOpenCommand()
        {
            CadCommandSession session = Loaded();
            session.Feed("_.LINE");

            Value(session, "(progn (vla-SendCommand doc (strcat \"9,9\" (chr 27) \"_.CIRCLE 0,0 2 \")) (princ))");

            Assert.Null(session.Prompt);
            Assert.Equal("1", Value(session, "(vla-get-Count ms)"));
            Assert.Equal("\"CIRCLE\"", Value(session, "(cdr (assoc 0 (entget (entlast))))"));
        }

        [Theory]
        [InlineData("_.CIRCLE 0,0 abc 5 ", "CIRCLE")]
        [InlineData("FOOBAR _.LINE 0,0 5,0  ", "LINE")]
        public void SendCommand_ReadsOnAfterAWordRefused(string text, string made)
        {
            CadCommandSession session = Loaded();

            Value(session, "(progn (vla-SendCommand doc \"" + text + "\") (princ))");

            Assert.Null(session.Prompt);
            Assert.Equal("1", Value(session, "(vla-get-Count ms)"));
            Assert.Equal("\"" + made + "\"", Value(session, "(cdr (assoc 0 (entget (entlast))))"));
        }

        [Fact]
        public void SendCommand_OfAnEmptyText_DoesNothing()
        {
            CadCommandSession session = Loaded();
            session.Feed("_.POINT");
            session.Feed("1,1");

            Value(session, "(progn (vla-SendCommand doc \"\") (princ))");

            Assert.Null(session.Prompt);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SendCommand_OfResumeOrOfAScriptThatPauses_IsAsTyped(bool sentScript)
        {
            string script = Path.Combine(Path.GetTempPath(), "ls1-" + Guid.NewGuid().ToString("N") + ".scr");
            File.WriteAllText(script, "FOOBAR\n_.POINT 1,1\n");
            string file = script.Replace('\\', '/');

            try
            {
                CadCommandSession session = Loaded();
                session.Feed("FILEDIA");
                session.Feed("0");

                if (sentScript)
                {
                    // The script the sent text starts pauses at its first word: its rest is there to resume.
                    Value(session, "(progn (vla-SendCommand doc \"_.SCRIPT\\n" + file + "\\n\") (princ))");
                    Assert.Equal("0", Value(session, "(vla-get-Count ms)"));
                    session.Feed("RESUME");
                }
                else
                {
                    // The script paused before is resumed by the sent word, once: there is nothing left after it.
                    session.Feed("_.SCRIPT");
                    session.Feed(file);
                    Value(session, "(progn (vla-SendCommand doc \"RESUME \") (princ))");
                    Assert.Equal("1", Value(session, "(vla-get-Count ms)"));
                    session.Feed("RESUME");
                }

                Assert.Equal("1", Value(session, "(vla-get-Count ms)"));
            }
            finally
            {
                File.Delete(script);
            }
        }

        [Fact]
        public void SendCommand_ThatSendsItselfAgain_StopsAtAHundredAndSaysWhy()
        {
            CadCommandSession session = Loaded();
            Value(
                session,
                "(progn (setq n 0) (defun c:again () (setq n (1+ n)) (vla-SendCommand doc \"AGAIN \") (princ)) (princ))"
            );

            session.Feed("AGAIN");

            Assert.Equal("101", Value(session, "n"));
            Assert.Contains("SendCommand stopped: more than 100 texts, one sending the next.", session.History);
        }

        [Fact]
        public void SendCommand_FromAReactor_RunsOnceTheCommandHasEnded()
        {
            CadCommandSession session = Loaded();
            Value(session, "(vl-load-com)");
            Value(
                session,
                "(defun cb (r a) (if (= (strcase (car a)) \"LINE\") (vla-SendCommand doc \"_.CIRCLE 0,0 2 \")))"
            );
            Value(session, "(progn (vlr-command-reactor nil '((:vlr-commandEnded . cb))) (princ))");

            session.Feed("_.LINE");
            session.Feed("0,0");
            session.Feed("5,0");
            session.Feed("");

            Assert.Null(session.Prompt);
            Assert.Equal("2", Value(session, "(vla-get-Count ms)"));
        }

        [Fact]
        public void SendCommand_FromAReactorOfAVariableTheWindowSets_RunsAtOnce()
        {
            CadCommandSession session = Loaded();
            Value(session, "(defun cb (r a) (vla-SendCommand doc \"_.CIRCLE 0,0 2 \"))");
            Value(session, "(progn (vlr-sysvar-reactor nil '((:vlr-sysVarChanged . cb))) (princ))");

            // No command runs and no routine: the window sets the variable.
            session.Editor.SetVariable("LTSCALE", 2.0);

            Assert.Single(session.Document.ModelSpace.Block);
            Assert.Null(session.Prompt);
        }

        [Fact]
        public void SendCommand_FromAReactorOfAWindowsSave_WaitsForTheNextCommandToEnd()
        {
            string path = Path.Combine(Path.GetTempPath(), "ls1-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                CadCommandSession session = Loaded();
                Value(session, "(defun cb (r a) (vla-SendCommand doc \"_.CIRCLE 0,0 2 \"))");
                Value(session, "(progn (vlr-dwg-reactor nil '((:vlr-saveComplete . cb))) (princ))");

                // Nothing is typed from inside the save's event, and the text is not lost.
                session.Document.SaveAs(path);
                Assert.Empty(session.Document.ModelSpace.Block);
                Assert.DoesNotContain(session.History, l => l.Contains("event handler"));

                session.Feed("_.REGEN");

                Assert.Single(session.Document.ModelSpace.Block);
            }
            finally
            {
                File.Delete(path);
            }
        }

        // A session whose reactor of an event sends a text once.
        private static CadCommandSession Sending(string kind, string reaction, string text)
        {
            CadCommandSession session = Loaded();
            Value(
                session,
                "(defun cb (r a) (if (not sent) (progn (setq sent 1) (vla-SendCommand doc \"" + text + "\"))))"
            );
            Value(session, "(progn (vlr-" + kind + "-reactor nil '((:vlr-" + reaction + " . cb))) (princ))");
            return session;
        }

        [Fact]
        public void SendCommand_HeldFromAnEvent_IsNotTypedIntoTheUsersCommand()
        {
            string path = Path.Combine(Path.GetTempPath(), "ls1-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                CadCommandSession session = Sending("dwg", "saveComplete", "_.POINT 7,7 ");
                session.Document.SaveAs(path);

                session.Feed("_.LINE");
                session.Feed("0,0");
                session.Feed("(princ)");

                Assert.Empty(session.Document.ModelSpace.Block);
                session.Feed("5,0");
                session.Feed("");
                Assert.Equal(
                    new[] { "DxfLine", "DxfDBPoint" },
                    session.Document.ModelSpace.Block.Select(e => e.GetType().Name)
                );
                Assert.Null(session.Prompt);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void SendCommand_HeldWhenTheDrawingCloses_IsDropped()
        {
            string path = Path.Combine(Path.GetTempPath(), "ls1-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                CadCommandSession session = Sending("dwg", "saveComplete", "_.POINT 7,7 ");
                session.Document.SaveAs(path);

                session.RaiseClosing();
                session.Feed("_.REGEN");

                Assert.Empty(session.Document.ModelSpace.Block);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void SendCommand_FromBeginClose_IsDropped()
        {
            CadCommandSession session = Sending("dwg", "beginClose", "_.POINT 7,7 ");

            session.RaiseClosing();

            Assert.Empty(session.Document.ModelSpace.Block);
            Assert.Null(session.Prompt);
        }

        [Fact]
        public void SendCommand_FromLispWillStart_IsTypedOnceTheFormIsDone()
        {
            CadCommandSession session = Sending("lisp", "lispWillStart", "_.LINE 7,7 ");

            session.Feed("(command \"_.CIRCLE\" \"0,0\" 2)");

            Assert.Equal("DxfCircle", Assert.Single(session.Document.ModelSpace.Block).GetType().Name);
            Assert.StartsWith("Specify next point", session.Prompt.Text);
        }

        [Fact]
        public void SendCommand_FromSysVarWillChange_IsTypedOnceTheVariableHasItsValue()
        {
            CadCommandSession session = Sending("sysvar", "sysVarWillChange", "(setq seen (getvar \\\"LTSCALE\\\")) ");

            session.Editor.SetVariable("LTSCALE", 2.0);

            Assert.Equal("2.0", Value(session, "seen"));
        }

        [Fact]
        public void SendCommand_FromUnknownCommand_IsTypedAfterTheLine()
        {
            CadCommandSession session = Sending("command", "unknownCommand", "_.POINT 7,7 ");

            session.Feed("FOOBAR");

            List<string> said = session.History.ToList();
            Assert.Single(session.Document.ModelSpace.Block);
            Assert.True(
                said.FindIndex(l => l.StartsWith("Unknown command", StringComparison.Ordinal))
                    < said.FindIndex(l => l == "Command: _.POINT"),
                string.Join("\n", said)
            );
        }

        [Fact]
        public void SendCommand_OfAScriptInsideAScript_HoldsTheRestUntilItHasRun()
        {
            string inner = Path.Combine(Path.GetTempPath(), "ls1-" + Guid.NewGuid().ToString("N") + ".scr");
            string outer = Path.Combine(Path.GetTempPath(), "ls1-" + Guid.NewGuid().ToString("N") + ".scr");
            File.WriteAllText(inner, "_.POINT 5,5\n");
            File.WriteAllText(
                outer,
                "(vla-SendCommand doc \"_.SCRIPT\\n" + inner.Replace('\\', '/') + "\\n_.POINT 6,6\\n\")\n"
            );

            try
            {
                CadCommandSession session = Loaded();
                session.Feed("FILEDIA");
                session.Feed("0");

                session.Feed("_.SCRIPT");
                session.Feed(outer.Replace('\\', '/'));

                Assert.Equal("2", Value(session, "(vla-get-Count ms)"));
                Assert.Null(session.Prompt);
            }
            finally
            {
                File.Delete(inner);
                File.Delete(outer);
            }
        }

        [Fact]
        public void Entmod_OfAVerticalShxText_LeavesItsFitAndTurn()
        {
            CadCommandSession session = InShx(true);

            // Fonts that read the SHX file, as the app's do, so that the style is known to be drawn down its column.
            session.Document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);

            foreach (int across in new[] { 3, 5 })
            {
                // As a file gives it: turned down its column, not along its two points.
                Value(session, Text(across));
                DxfDBText text = session.Document.ModelSpace.Block.OfType<DxfDBText>().Last();
                text.Rotation = 1.55525;
                Assert.True(session.Document.IsVerticalShxText(text));
                double height = Group(session, 40);
                double width = Group(session, 41);

                Value(session, Md(8, "\"0\""));

                Near(1.55525, Group(session, 50));
                Near(height, Group(session, 40));
                Near(width, Group(session, 41));
            }
        }

        [Fact]
        public void SaveAs_TakesNoSecurityParametersAndRefusesATemplateOrAFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "ls1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadCommandSession session = Loaded();
                string path = folder.Replace('\\', '/') + "/";

                Value(session, "(progn (vla-SaveAs doc \"" + path + "a\" nil nil) (princ))");
                Assert.True(File.Exists(path + "a.dwg"));
                Assert.Equal(
                    "; error: Automation Error. Passwords and signatures are not supported: leave vSecurityParams out",
                    Value(session, "(vla-SaveAs doc \"" + path + "b\" nil T)")
                );
                Assert.Equal(
                    "; error: Automation Error. Invalid argument",
                    Value(session, "(vla-SaveAs doc \"" + path + "\")")
                );
                Assert.Equal(
                    "; error: Automation Error. Invalid argument",
                    Value(session, "(vla-SaveAs doc \"" + path + "t.dwt\")")
                );
                Assert.Equal(
                    "; error: Automation Error. Invalid argument",
                    Value(session, "(vla-SaveAs doc \"" + path + "t.dws\")")
                );
                Assert.Equal(new[] { "a.dwg" }, Directory.GetFiles(folder).Select(Path.GetFileName));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void SaveAsAndSave_TellWhatTheFileLeftOut()
        {
            string folder = Path.Combine(Path.GetTempPath(), "ls1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                var database = new DxfDatabase("AC1027");
                string source = Path.Combine(folder, "host.dxf");
                CadDocument.From(database, "host.dxf").SaveAs(source);
                string text = File.ReadAllText(source);
                string line = text.Contains("\r\n") ? "\r\n" : "\n";
                int end = text.IndexOf(
                    "ENDSEC",
                    text.IndexOf("ENTITIES", StringComparison.Ordinal),
                    StringComparison.Ordinal
                );
                int at = text.LastIndexOf('\n', text.LastIndexOf('\n', end - 1) - 1) + 1;
                string region = string.Join(
                    line,
                    "  0",
                    "REGION",
                    "  5",
                    "FFFF0",
                    "100",
                    "AcDbEntity",
                    "  8",
                    "0",
                    "100",
                    "AcDbModelerGeometry",
                    " 70",
                    "1",
                    string.Empty
                );
                File.WriteAllText(source, text.Insert(at, region));
                CadCommandSession session = Loaded(Session(CadDocument.Open(source)));
                string said = "Left out of the DWG, not written yet: REGION 1.";

                Value(session, "(progn (vla-SaveAs doc \"" + folder.Replace('\\', '/') + "/out\") (princ))");
                Assert.Single(session.History, l => l == said);
                Value(session, "(progn (vla-Save doc) (princ))");
                Assert.Equal(2, session.History.Count(l => l == said));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void SaveAndSaveAs_OfAReadOnlyFile_AreRefused()
        {
            string folder = Path.Combine(Path.GetTempPath(), "ls1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "r.dwg");

            try
            {
                CadCommandSession session = Loaded();
                string lisp = path.Replace('\\', '/');
                Value(session, "(progn (vla-SaveAs doc \"" + lisp + "\") (princ))");
                File.SetAttributes(path, FileAttributes.ReadOnly);
                byte[] before = File.ReadAllBytes(path);

                Value(session, "(progn (command \"_.LINE\" \"0,0\" \"5,0\" \"\") (princ))");
                Assert.StartsWith("; error: Automation Error. ", Value(session, "(vla-Save doc)"));
                Assert.StartsWith("; error: Automation Error. ", Value(session, "(vla-SaveAs doc \"" + lisp + "\")"));
                Assert.Equal(before, File.ReadAllBytes(path));
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void SaveAndSaveAs_InsideRefedit_AreRefused()
        {
            CadCommandSession session = Loaded();
            Value(session, "(progn (entmake '((0 . \"BLOCK\") (2 . \"B\") (10 0.0 0.0 0.0) (70 . 0))) (princ))");
            Value(session, "(progn (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 100.0 0.0 0.0))) (princ))");
            Value(session, "(progn (entmake '((0 . \"ENDBLK\"))) (princ))");
            Value(session, "(progn (entmake '((0 . \"INSERT\") (2 . \"B\") (10 0.0 0.0 0.0))) (princ))");
            Run(session, "-REFEDIT", P(50, 0), "O", "A", "N");
            Assert.True(session.Document.RefEdit != null, string.Join("|", session.History));

            Assert.StartsWith("; error: Automation Error. ", Value(session, "(vla-Save doc)"));
            Assert.StartsWith("; error: Automation Error. ", Value(session, "(vla-SaveAs doc \"never\")"));
        }

        [Fact]
        public void AnEntityAddedAndAPurge_AreEachUndoneByOneU()
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "UNUSED" });
            CadCommandSession session = Loaded(Session(CadDocument.From(database, "purge.dxf")));

            Value(session, "(progn (vla-PurgeAll doc) (princ))");
            Assert.Equal("nil", Value(session, "(tblsearch \"LAYER\" \"UNUSED\")"));
            session.Feed("U");
            Assert.NotEqual("nil", Value(session, "(tblsearch \"LAYER\" \"UNUSED\")"));

            session = Loaded();
            Value(
                session,
                "(progn (vla-AddSolid ms (vlax-3d-point 0 0) (vlax-3d-point 1 0) (vlax-3d-point 0 1) (vlax-3d-point 1 1)) (princ))"
            );
            session.Feed("U");
            Assert.Equal("0", Value(session, "(vla-get-Count ms)"));
        }

        [Fact]
        public void Save_IsRefusedInTheBlockEditorAsQsaveIs()
        {
            CadCommandSession session = Loaded();
            Value(session, "(progn (command \"_.LINE\" \"0,0\" \"5,0\" \"\") (command \"_.-BEDIT\" \"B1\") (princ))");

            Assert.Equal(
                "; error: Automation Error. Not allowed in the Block Editor.",
                Value(session, "(vla-Save doc)")
            );
        }

        [Fact]
        public void TheZooms_MoveTheViewAsZoomDoes()
        {
            CadCommandSession session = Loaded();
            Value(session, "(progn (command \"_.LINE\" \"0,0\" \"100,50\" \"\") (princ))");

            Value(session, "(progn (vla-ZoomWindow app (vlax-3d-point 0 0) (vlax-3d-point 10 10)) (princ))");
            Near(5.0, Number(session, "(car (getvar \"VIEWCTR\"))"));
            double size = Number(session, "(getvar \"VIEWSIZE\")");

            Value(session, "(progn (vla-ZoomScaled app 2.0 acZoomScaledRelative) (princ))");
            Near(size / 2.0, Number(session, "(getvar \"VIEWSIZE\")"));
            Value(session, "(progn (vla-ZoomPrevious app) (princ))");
            Near(size, Number(session, "(getvar \"VIEWSIZE\")"));

            Value(session, "(progn (vla-ZoomCenter app (vlax-3d-point 20 30) 40.0) (princ))");
            Near(20.0, Number(session, "(car (getvar \"VIEWCTR\"))"));
            Near(30.0, Number(session, "(cadr (getvar \"VIEWCTR\"))"));
            Near(40.0, Number(session, "(getvar \"VIEWSIZE\")"));

            Value(session, "(progn (command \"_.ZOOM\" \"_A\") (princ))");
            double all = Number(session, "(getvar \"VIEWSIZE\")");
            Value(
                session,
                "(progn (vla-ZoomWindow app (vlax-3d-point 0 0) (vlax-3d-point 1 1)) (vla-ZoomAll app) (princ))"
            );
            Near(all, Number(session, "(getvar \"VIEWSIZE\")"));

            Value(session, "(progn (command \"_.ZOOM\" \"2\") (princ))");
            double absolute = Number(session, "(getvar \"VIEWSIZE\")");
            Value(session, "(progn (vla-ZoomExtents app) (vla-ZoomScaled app 2.0 acZoomScaledAbsolute) (princ))");
            Near(absolute, Number(session, "(getvar \"VIEWSIZE\")"));
        }

        [Fact]
        public void AddPolylineEllipseRayXlineAndSolid_MakeTheEntities()
        {
            CadCommandSession session = Loaded();
            Value(
                session,
                "(setq pts (vlax-make-safearray vlax-vbDouble '(0 . 8)))(vlax-safearray-fill pts '(0 0 0 10 0 0 10 5 0))"
            );
            Value(session, "(vlax-safearray-fill pts '(0 0 0 10 0 0 10 5 0))");

            Assert.Equal("#<VLA-OBJECT IAcadPolyline @>", Value(session, "(vla-AddPolyline ms pts)"));
            Assert.Equal("\"POLYLINE\"", Value(session, "(cdr (assoc 0 (entget (entlast))))"));
            Assert.Equal(
                "#<VLA-OBJECT IAcadEllipse @>",
                Value(session, "(vla-AddEllipse ms (vlax-3d-point 0 0) (vlax-3d-point 10 0) 0.5)")
            );
            Near(0.5, Group(session, 40));
            Assert.Equal(
                "; error: Automation Error. Invalid argument",
                Value(session, "(vla-AddEllipse ms (vlax-3d-point 0 0) (vlax-3d-point 10 0) 2.0)")
            );
            Assert.Equal(
                "#<VLA-OBJECT IAcadRay @>",
                Value(session, "(vla-AddRay ms (vlax-3d-point 0 0) (vlax-3d-point 3 4))")
            );
            Near(0.6, Number(session, "(cadr (assoc 11 (entget (entlast))))"));
            Assert.Equal(
                "#<VLA-OBJECT IAcadXline @>",
                Value(session, "(vla-AddXline ms (vlax-3d-point 0 0) (vlax-3d-point 0 4))")
            );
            Assert.Equal(
                "#<VLA-OBJECT IAcadSolid @>",
                Value(
                    session,
                    "(vla-AddSolid ms (vlax-3d-point 0 0) (vlax-3d-point 1 0) (vlax-3d-point 0 1) (vlax-3d-point 1 1))"
                )
            );
            Assert.Equal("(13 1.0 1.0 0.0)", Value(session, "(assoc 13 (entget (entlast)))"));
        }

        [Fact]
        public void AddAttribute_MakesADefinitionInABlock()
        {
            CadCommandSession session = Loaded();
            Value(session, "(setq b (vla-Add (vla-get-Blocks doc) (vlax-3d-point 0 0) \"TB\"))");

            Assert.Equal(
                "#<VLA-OBJECT IAcadAttribute @>",
                Value(
                    session,
                    "(setq at (vla-AddAttribute b 3.5 acAttributeModeInvisible \"Number?\" (vlax-3d-point 1 2) \"num\" \"A1\"))"
                )
            );

            Assert.Equal("\"NUM\"", Value(session, "(vla-get-TagString at)"));
            Assert.Equal("\"A1\"", Value(session, "(vla-get-TextString at)"));
            Assert.Equal("\"Number?\"", Value(session, "(vla-get-PromptString at)"));
            Assert.Equal(":vlax-true", Value(session, "(vla-get-Invisible at)"));
            Assert.Equal("3.5", Value(session, "(vla-get-Height at)"));
            Assert.Equal(
                "; error: Automation Error. AddAttribute does not make an attribute of several lines",
                Value(session, "(vla-AddAttribute b 3.5 32 \"p\" (vlax-3d-point 0 0) \"m\" \"v\")")
            );
        }

        [Fact]
        public void TheDimensions_AreMadeWithTheirPictures()
        {
            CadCommandSession session = Loaded();

            Assert.Equal(
                "#<VLA-OBJECT IAcadDimAligned @>",
                Value(session, "(vla-AddDimAligned ms (vlax-3d-point 0 0) (vlax-3d-point 3 4) (vlax-3d-point 0 5))")
            );
            Near(5.0, Group(session, 42));
            Assert.StartsWith("\"*D", Value(session, "(cdr (assoc 2 (entget (entlast))))"));
            Assert.Equal(
                "#<VLA-OBJECT IAcadDimRotated @>",
                Value(session, "(vla-AddDimRotated ms (vlax-3d-point 0 0) (vlax-3d-point 3 4) (vlax-3d-point 0 8) 0.0)")
            );
            Near(3.0, Group(session, 42));
            Assert.Equal(
                "#<VLA-OBJECT IAcadDimRadial @>",
                Value(session, "(vla-AddDimRadial ms (vlax-3d-point 0 0) (vlax-3d-point 6 8) 5.0)")
            );
            Near(10.0, Group(session, 42));
            Assert.Equal(
                "#<VLA-OBJECT IAcadDimDiametric @>",
                Value(session, "(vla-AddDimDiametric ms (vlax-3d-point -6 -8) (vlax-3d-point 6 8) 5.0)")
            );
            Near(20.0, Group(session, 42));
        }

        #endregion
    }
}
