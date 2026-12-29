using System.Linq;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using SampleTool;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The review of the LISP functions and the names of tools' commands.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class LispFunctionReviewTests
    {
        private readonly ITestOutputHelper _output;

        public LispFunctionReviewTests(ITestOutputHelper output) => _output = output;

        private static string Say(CadCommandSession session, string form)
        {
            string said = Tool.Type(session, form);
            return said.Substring(said.LastIndexOf(form) + form.Length).Trim();
        }

        private static int Count(CadCommandSession session) => session.Document.Database.ModelSpace.Count();

        [Fact]
        public void AFunctionCallsAnother_AndItself200Deep()
        {
            CadCommandSession session = Tool.Session();

            _output.WriteLine(Say(session, "(list (m19invoke))"));
            Assert.Equal("(2)", Say(session, "(list (m19invoke))"));
            Assert.Equal("(200)", Say(session, "(list (m19rec 200))"));
            Tool.AssertEnded(session);
        }

        [Theory]
        [InlineData("(list (m19call \"c:m19bad\"))", "(\"5014\")")]
        [InlineData("M19CALL", "called 5014")]
        public void AFunctionCalledThatFails_WritesItsError_AndGivesVoid(string typed, string gives)
        {
            CadCommandSession session = Tool.Session();
            Tool.Type(session, "(defun c:m19bad () (/ 1 0))");

            string said = Tool.Type(session, typed);
            _output.WriteLine(said);

            Assert.Contains("divide by zero", said);
            Assert.Contains(gives, said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AFunctionRunsACommand_AsAutoCadLetsIt()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "(m19line)");
            _output.WriteLine(said);

            Assert.Equal(1, Count(session));
            Tool.Type(session, "U");
            Assert.Equal(0, Count(session));
            Tool.Type(session, "REDO");
            Assert.Equal(1, Count(session));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void ACommandOfAFunctionThatPauses_IsAnswered_AndEscEndsAll()
        {
            CadCommandSession session = Tool.Session();

            Tool.Type(session, "(m19line 1)", "7,0");
            Assert.Equal(1, Count(session));
            Tool.AssertEnded(session);

            string said = Tool.Type(session, "(progn (m19line 1) (princ \"went on\"))", Tool.Esc);
            _output.WriteLine(said);
            Assert.DoesNotContain("Exception", said);
            Assert.Contains("cancel", said.ToLowerInvariant());
            Tool.AssertEnded(session);
        }

        [Fact]
        public void EscAtAQuestion_InATransaction_InVlCatch()
        {
            CadCommandSession session = Tool.Session();

            Tool.Type(session, "(setq a (vl-catch-all-apply 'm19asktr))", Tool.Esc);

            Assert.StartsWith("Cancel", ReviewFunctions.Told.Replace("nothing thrown", "thrown"));
            Assert.Equal(1, Count(session));
            Tool.AssertEnded(session);
        }

        [Theory]
        [InlineData("Cancel")]
        [InlineData("NextCommand")]
        [InlineData("LayoutTab")]
        [InlineData("DrawingClosed")]
        public void AFunctionThatAsks_EndedFromOutside_LeavesNothingOpen(string why)
        {
            CadCommandSession session = Tool.Session();
            Tool.Type(session, "(progn (setq a (m19asktr)) (setq b 1))");

            session.EndCommands((CadEndReason)System.Enum.Parse(typeof(CadEndReason), why));
            _output.WriteLine(ReviewFunctions.Told + "\n" + string.Join("\n", session.History));

            Tool.AssertEnded(session);
            Assert.False(session.IsLispWaiting);
            Assert.StartsWith("Cancel", ReviewFunctions.Told.Replace("nothing thrown", "thrown"));
            // The drawing takes commands again.
            Tool.Type(session, "LINE", "0,0", "1,1", "");
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AnotherCommandStartedWhileAFunctionAsks_Runs()
        {
            CadCommandSession session = Tool.Session();
            Tool.Type(session, "(m19asktr)");

            session.Start("LINE");
            _output.WriteLine(ReviewFunctions.Told + "\n" + string.Join("\n", session.History));
            Tool.Type(session, "0,0", "1,1", "");

            Assert.StartsWith("Cancel", ReviewFunctions.Told.Replace("nothing thrown", "thrown"));
            Assert.Equal(2, Count(session));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AReactorCallsAFunction()
        {
            CadCommandSession session = Tool.Session();
            Tool.Type(
                session,
                "(vl-load-com)",
                "(vlr-command-reactor nil '((:vlr-commandEnded . cb)))",
                "(defun cb (r e) (if (= (car e) \"REGEN\") (setq got (m19invoke))))"
            );

            string said = Tool.Type(session, "REGEN");
            _output.WriteLine(said);

            Assert.Equal("(2)", Say(session, "(list got)"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void TwoDrawings_HaveTheirOwnObjects()
        {
            CadCommandSession first = Tool.Session();
            var second = new CadCommandSession(Tool.Session().Document, first.Registry);

            Assert.Equal("(1 2)", Say(first, "(list (m19count) (m19count))"));
            Assert.Equal("(1)", Say(second, "(list (m19count))"));
            Assert.Equal("(3)", Say(first, "(list (m19count))"));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ToolsUnloaded_GiveBackWhatTheNameHeld(bool firstOut)
        {
            MgdHost.Register();
            var registry = CadCommandRegistry.CreateDefault();
            var session = new CadCommandSession(Tool.Session().Document, registry);
            CadPlugin Load() => CadPlugin.FromAssemblies("Sample", new[] { typeof(ReviewFunctions).Assembly });
            Tool.Type(session, "(defun m19two () \"user\")", "(defun c:m19lcmd () \"mine\")");
            CadPlugin first = Load();
            first.AddTo(registry);
            Assert.Equal("(2)", Say(session, "(list (m19two))"));
            // A defun between the two tools.
            Tool.Type(session, "(defun m19two () \"between\")");
            CadPlugin second = Load();
            second.AddTo(registry);
            Assert.Equal("(2)", Say(session, "(list (m19two))"));

            // The later tool gone, the name is back to the defun it took it from.
            (firstOut ? first : second).RemoveFrom(registry);
            Assert.Equal(firstOut ? "(2)" : "(\"between\")", Say(session, "(list (m19two))"));
            (firstOut ? second : first).RemoveFrom(registry);

            Assert.Equal("(\"between\")", Say(session, "(list (m19two))"));
            Assert.Contains("mine", Tool.Type(session, "M19LCMD"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AFunctionThatAsks_InTheArgumentsOfCommand_AndInAScript()
        {
            CadCommandSession session = Tool.Session();

            Tool.Type(session, "(command \"_.LINE\" \"0,0\" (list (m19asktr) 0.0) \"\")", "7");
            Assert.Equal(2, Count(session));
            Tool.AssertEnded(session);

            string script = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "m19-" + System.Guid.NewGuid() + ".scr"
            );
            System.IO.File.WriteAllText(script, "(setq a (m19asktr))\n8\nLINE 0,0 1,1 \n");

            try
            {
                Tool.Type(session, "FILEDIA", "0", "SCRIPT", script);
                Assert.Equal("(8.0)", Say(session, "(list a)"));
                Assert.Equal(4, Count(session));
                Tool.AssertEnded(session);
            }
            finally
            {
                System.IO.File.Delete(script);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CommandsOfTwoToolsOfOneName_AreThereUntilBothAreUnloaded(bool firstOut)
        {
            MgdHost.Register();
            var registry = CadCommandRegistry.CreateDefault();
            var session = new CadCommandSession(Tool.Session().Document, registry);
            CadPlugin Load() => CadPlugin.FromAssemblies("Sample", new[] { typeof(ReviewFunctions).Assembly });
            CadPlugin first = Load();
            CadPlugin second = Load();
            first.AddTo(registry);
            second.AddTo(registry);

            (firstOut ? first : second).RemoveFrom(registry);
            Assert.Contains("second ran", Tool.Type(session, "M19SAME"));
            Assert.Contains("first ran", Tool.Type(session, "M19GA.M19SAME"));
            (firstOut ? second : first).RemoveFrom(registry);

            Assert.Contains("Unknown command", Tool.Type(session, "M19SAME"));
            Assert.Contains("Unknown command", Tool.Type(session, "M19GA.M19SAME"));
            Tool.AssertEnded(session);
        }

        [Theory]
        [InlineData("R2010")]
        [InlineData("R2018")]
        public void WhatAFunctionDraws_IsSavedAsDxfAndDwg(string version)
        {
            CadCommandSession session = Tool.Session();
            Tool.Type(session, "(m19add)", "(m19line)");
            string keep = System.Environment.GetEnvironmentVariable("M19_AUDIT");

            foreach (string extension in new[] { ".dxf", ".dwg" })
            {
                string path = System.IO.Path.Combine(
                    keep ?? System.IO.Path.GetTempPath(),
                    "m19-" + version + "-" + System.Guid.NewGuid().ToString("N") + extension
                );
                session.Document.SaveAs(path, version == "R2010" ? "AC1024" : "AC1032", null);

                try
                {
                    Assert.Equal(2, CadRecovery.Open(path, out _).Database.ModelSpace.Count());
                }
                finally
                {
                    if (keep == null)
                    {
                        System.IO.File.Delete(path);
                    }
                }
            }
        }

        [Fact]
        public void ACommandNamedAsAnAlias_IsTheTools()
        {
            CadCommandSession session = Tool.Session();

            foreach (string typed in new[] { "C", "(command \"C\")" })
            {
                Assert.Contains("tool C ran", Tool.Type(session, typed));
                Tool.AssertEnded(session);
            }
        }

        [Fact]
        public void AGroupedName_RunsTransparently_AndByEditorCommand()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "LINE", "0,0", "'M19GT.M19CLEAR", "1,1", "");
            Assert.Contains("transparent ran", said);
            Assert.Equal(1, Count(session));
            said = Tool.Type(session, "M19EDITOR");
            _output.WriteLine(said);
            Assert.Contains("second ran", said);
            Assert.Contains("tool C ran", said);
            Tool.AssertEnded(session);
        }
    }
}
