using System;
using System.Linq;
using GeometryHelper;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the System Variables window needs of the engine: a variable's description, kind, rule and where it is kept, and
    /// setting a value from the text typed in a box, which gives the sentence SETVAR writes for a value it refuses and makes
    /// the change as SETVAR makes it, silently.
    /// </summary>
    public sealed class SystemVariableSetFromTextTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;

            // A session with no window has no OSMODE; the window adds its own, with the same range.
            session.Registry.AddVariable(CadSystemVariable.Integer("OSMODE", 0, 32767, () => 4133, v => { }));
            return session;
        }

        private static string SetvarSentence(string name, string text)
        {
            CadCommandSession typed = Start();
            Run(typed, "SETVAR", name, text);
            return typed.History.Last();
        }

        [Theory]
        [InlineData("OSMODE", "40000", "Requires an integer between 0 and 32767.")]
        [InlineData("OSMODE", "abc", "Requires an integer between 0 and 32767.")]
        [InlineData("LUPREC", "99", "Requires an integer between 0 and 8.")]
        [InlineData("LTSCALE", "-1", "Value must be positive and nonzero.")]
        [InlineData("PSLTSCALE", "2", "Requires 0 or 1 only.")]
        public void AValueSetvarRefuses_GivesTheSentenceSetvarWrites_AndChangesNothing(
            string name,
            string text,
            string sentence
        )
        {
            CadCommandSession session = Start();
            string before = session.Registry.FindVariable(name).GetValue(session);
            int lines = session.History.Count;
            string last = session.LastCommandName;

            string refused = session.Registry.FindVariable(name).SetFromText(session, text);

            Assert.Equal(sentence, refused);
            Assert.Equal(SetvarSentence(name, text), refused);
            Assert.Equal(before, session.Registry.FindVariable(name).GetValue(session));
            Assert.False(session.IsRunning);
            Assert.False(session.Document.CanUndo);
            Assert.Equal(lines, session.History.Count);
            Assert.Equal(last, session.LastCommandName);
        }

        [Fact]
        public void AVariableReadOnly_GivesTheLineSetvarWritesForIt_AndIsNotSet()
        {
            CadCommandSession session = Start();
            CadSystemVariable extmin = session.Registry.FindVariable("EXTMIN");
            string before = extmin.GetValue(session);
            CadCommandSession typed = Start();
            Run(typed, "SETVAR", "EXTMIN");

            string refused = extmin.SetFromText(session, "1,2");

            Assert.Equal(typed.History.Last(), refused);
            // AutoCAD 2021 (accoreconsole) writes it so at LUNITS 2 and LUPREC 4, where GETVAR gives the number.
            Assert.Equal("EXTMIN = 1.0000E+20,1.0000E+20,1.0000E+20 (read only)", refused);
            Assert.Equal(before, extmin.GetValue(session));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AValueOfTheDrawing_IsTakenAsSetvarTakesIt_OneUndoStepNamedSetvar_AndNothingIsWritten()
        {
            CadCommandSession session = Start();
            int lines = session.History.Count;
            CadCommandSession typed = Start();
            Run(typed, "SETVAR", "LTSCALE", "50");

            string refused = session.Registry.FindVariable("LTSCALE").SetFromText(session, "50");

            Assert.Null(refused);
            Assert.Equal(typed.Document.Database.Ltscale, session.Document.Database.Ltscale);
            Assert.Equal(50.0, session.Document.Database.Ltscale);
            Assert.Equal(typed.Document.NextUndo.Name, session.Document.NextUndo.Name);
            Assert.Equal("SETVAR", session.Document.NextUndo.Name);
            Assert.Equal(lines, session.History.Count);
            Assert.False(session.IsRunning);
            Assert.True(session.Document.Undo());
            Assert.False(session.Document.CanUndo);
            Assert.Equal(1.0, session.Document.Database.Ltscale);
        }

        [Fact]
        public void AValueTheAppKeeps_FollowsAutoCadsUndoRule()
        {
            CadCommandSession session = Start();
            CadSystemVariable pickauto = session.Registry.FindVariable("PICKAUTO");
            Assert.False(pickauto.IsInDrawing);

            Assert.Null(pickauto.SetFromText(session, "3"));
            Assert.Equal("3", pickauto.GetValue(session));
            Assert.True(session.Document.CanUndo);
            Assert.True(session.Document.Undo());
            Assert.Equal("5", pickauto.GetValue(session));
            Assert.False(session.Document.CanUndo);

            // ERRNO is not undone in AutoCAD 2021.
            CadSystemVariable errno = session.Registry.FindVariable("ERRNO");
            Assert.Null(errno.SetFromText(session, "7"));
            Assert.Equal("7", errno.GetValue(session));
            Assert.False(session.Document.CanUndo);
        }

        [Fact]
        public void AnAngleInTheDrawingsUnitsAndAPoint_AreReadAsTyped()
        {
            CadCommandSession session = Start();

            Assert.Null(session.Registry.FindVariable("ANGBASE").SetFromText(session, "90"));
            Assert.Equal("90", session.Registry.FindVariable("ANGBASE").GetValue(session));
            Assert.Null(session.Registry.FindVariable("INSBASE").SetFromText(session, "10,20"));
            Assert.Equal("10.0000,20.0000,0.0000", session.Registry.FindVariable("INSBASE").GetValue(session));
            Assert.Equal("Invalid 2D point.", session.Registry.FindVariable("LIMMIN").SetFromText(session, "abc"));
        }

        [Fact]
        public void AnEmptyText_KeepsTheValue_AsEnterDoesAtThePrompt()
        {
            CadCommandSession session = Start();

            Assert.Null(session.Registry.FindVariable("LTSCALE").SetFromText(session, "  "));

            Assert.Equal(1.0, session.Document.Database.Ltscale);
            Assert.False(session.Document.CanUndo);
        }

        [Fact]
        public void ASetFromText_DoesNotMakeSetvarTheCommandEnterRuns_NorTheLastVariable()
        {
            CadCommandSession session = Start();
            Run(session, "LINE", "0,0", "10,0", Enter);
            string last = session.LastCommandName;

            Assert.Null(session.Registry.FindVariable("LTSCALE").SetFromText(session, "2"));

            Assert.Equal(last, session.LastCommandName);
            Assert.Equal(CadCommandOutcome.Completed, session.LastOutcome);
            Run(session, "SETVAR");
            Assert.DoesNotContain("LTSCALE", session.PromptText);
        }

        [Fact]
        public void ASetFromText_RaisesTheReactorsOfSetvar()
        {
            CadCommandSession session = Start();
            Run(
                session,
                "(setq log nil)",
                "(defun cb (r a) (setq log (cons (cons (vlr-current-reaction-name) a) log)))",
                "(vlr-sysvar-reactor nil '((:vlr-sysVarWillChange . cb) (:vlr-sysVarChanged . cb)))"
            );

            Assert.Null(session.Registry.FindVariable("LTSCALE").SetFromText(session, "2"));

            var items = Lisp.LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"));
            items.Reverse();
            Assert.Equal(
                "((:VLR-sysVarWillChange \"LTSCALE\") (:VLR-sysVarChanged \"LTSCALE\" T))",
                Lisp.LispInterpreter.Print(Lisp.LispInterpreter.ListOf(items), true)
            );
        }

        [Fact]
        public void AReactorThatPrints_IsNotTakenForARefusal_AndItsOutputReachesTheHistory()
        {
            CadCommandSession session = Start();
            Run(
                session,
                "(defun cbp (r a) (princ \"printed-by-reactor\"))",
                "(vlr-sysvar-reactor nil '((:vlr-sysVarChanged . cbp)))"
            );
            int lines = session.History.Count;

            Assert.Null(session.Registry.FindVariable("LTSCALE").SetFromText(session, "2"));

            Assert.Equal(2.0, session.Document.Database.Ltscale);
            Assert.Contains(session.History.Skip(lines), l => l.Contains("printed-by-reactor"));
        }

        [Fact]
        public void TheCarrierOfASetFromText_FiresNoCommandReactors_AsAnAutoLispSetvarFiresNone()
        {
            CadCommandSession session = Start();
            Run(
                session,
                "(setq n 0)",
                "(defun cbc (r a) (setq n (1+ n)) (princ \"command-reactor\"))",
                "(vlr-command-reactor nil '((:vlr-commandWillStart . cbc) (:vlr-commandEnded . cbc) (:vlr-commandCancelled . cbc)))"
            );
            int lines = session.History.Count;

            Assert.Null(session.Registry.FindVariable("LTSCALE").SetFromText(session, "2"));
            Assert.Equal(
                "Value must be positive and nonzero.",
                session.Registry.FindVariable("LTSCALE").SetFromText(session, "-1")
            );

            Assert.Equal(0, session.Lisp.GetValue("N"));
            Assert.DoesNotContain(session.History.Skip(lines), l => l.Contains("command-reactor"));
        }

        [Fact]
        public void ATransparentCommandTypedAsAValue_IsRefusedAsSetvarRefusesIt_AndRunsNothing()
        {
            CadCommandSession session = Start();

            string refused = session.Registry.FindVariable("LTSCALE").SetFromText(session, "'ZOOM");

            Assert.Equal("Requires numeric distance or two points.", refused);
            Assert.False(session.IsRunning);
            Assert.False(session.IsTransparent);
            Assert.Equal(1.0, session.Document.Database.Ltscale);
        }

        [Fact]
        public void AHalfTypedFormOfAutoLisp_IsKept_AndASetFromTextSaysItIsWaiting()
        {
            CadCommandSession session = Start();
            Run(session, "(setq half (+ 1");
            Assert.True(session.IsAwaitingLisp);

            string refused = session.Registry.FindVariable("LTSCALE").SetFromText(session, "2");

            Assert.StartsWith("A line of AutoLISP is waiting", refused);
            Assert.True(session.IsAwaitingLisp);
            Assert.Equal(1.0, session.Document.Database.Ltscale);
        }

        [Fact]
        public void ASetFromText_WhileACommandRuns_SaysSoAndSetsNothing()
        {
            CadCommandSession session = Start();
            Run(session, "LINE");

            string refused = session.Registry.FindVariable("LTSCALE").SetFromText(session, "2");

            Assert.Equal("LINE is running.", refused);
            Assert.Equal(1.0, session.Document.Database.Ltscale);
            Assert.True(session.IsRunning);
        }

        [Fact]
        public void EveryVariable_HasADescriptionAKindARuleAndWhereItIsKept()
        {
            CadCommandSession session = Start();
            CadSystemVariable[] all = session.Registry.Variables.ToArray();
            Assert.True(all.Length > 250);

            Assert.All(all, v => Assert.True(v.Description.Length > 0, v.Name + " has no description."));
            Assert.All(all, v => Assert.True(v.Description.Length <= 240, v.Name + "'s description is long."));
            Assert.All(all, v => Assert.True(v.Rule.Length > 0, v.Name + " has no rule."));
            Assert.All(all, v =>
                Assert.Contains(v.KindName, new[] { "Whole number", "Real number", "Text", "Point", "On/off" })
            );
            Assert.All(all, v => Assert.True(Enum.IsDefined(typeof(CadVariableStorage), v.Storage), v.Name));
            Assert.All(all.Where(v => v.IsReadOnly), v => Assert.Equal(CadSystemVariable.ReadOnlyRule, v.Rule));
        }

        [Theory]
        [InlineData("LTSCALE", "A real number above 0.", "Real number", "Drawing")]
        [InlineData("LUPREC", "A whole number from 0 to 8.", "Whole number", "Drawing")]
        [InlineData("PSLTSCALE", "0 or 1.", "Whole number", "Drawing")]
        [InlineData("DIMALT", "0 or 1, or ON / OFF.", "On/off", "Drawing")]
        [InlineData("DIMSCALE", "A real number, 0 or more.", "Real number", "Drawing")]
        [InlineData("INSBASE", "A point: x,y,z.", "Point", "Drawing")]
        [InlineData("LIMMIN", "A point: x,y.", "Point", "Drawing")]
        [InlineData("CLAYER", "A text.", "Text", "Drawing")]
        [InlineData("CMDECHO", "0 or 1.", "Whole number", "NotSaved")]
        [InlineData("CTAB", "A text.", "Text", "Drawing")]
        [InlineData("EXTMIN", CadSystemVariable.ReadOnlyRule, "Point", "Drawing")]
        [InlineData("DWGNAME", CadSystemVariable.ReadOnlyRule, "Text", "NotSaved")]
        [InlineData("VIEWCTR", CadSystemVariable.ReadOnlyRule, "Point", "Drawing")]
        [InlineData("VIEWSIZE", CadSystemVariable.ReadOnlyRule, "Real number", "Drawing")]
        [InlineData("LASTPOINT", "A point: x,y,z.", "Point", "NotSaved")]
        [InlineData("REVCLOUDMINARCLENGTH", "A real number.", "Real number", "App")]
        [InlineData("FRAME", "A whole number from 0 to 2.", "Whole number", "NotSaved")]
        [InlineData("PDFFRAME", "A whole number from 0 to 2.", "Whole number", "Drawing")]
        [InlineData("PDFOSNAP", "0 or 1.", "Whole number", "App")]
        [InlineData("UCSICON", "A whole number from 0 to 3.", "Whole number", "Drawing")]
        [InlineData("UCSVP", "0 or 1.", "Whole number", "Drawing")]
        [InlineData("UCSFOLLOW", "0 or 1.", "Whole number", "Drawing")]
        [InlineData("REVCLOUDMAXARCLENGTH", "A real number.", "Real number", "App")]
        public void TheRuleTheKindAndWhereItIsKept_AreThoseOfTheVariable(
            string name,
            string rule,
            string kind,
            string storage
        )
        {
            CadCommandSession session = Start();
            CadSystemVariable variable = session.Registry.FindVariable(name);

            Assert.Equal(rule, variable.Rule);
            Assert.Equal(kind, variable.KindName);
            Assert.Equal(storage, variable.Storage.ToString());
        }
    }
}
