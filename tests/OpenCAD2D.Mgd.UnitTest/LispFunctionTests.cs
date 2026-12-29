using System.Linq;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Core.Application;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A tool's [LispFunction] called from AutoLISP, held to what AutoCAD 2021 answered.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class LispFunctionTests
    {
        // What the form typed wrote, the line itself left off.
        private static string Say(CadCommandSession session, string form)
        {
            string said = Tool.Type(session, form);
            return said.Substring(said.LastIndexOf(form) + form.Length).Trim();
        }

        private static void Gives(CadCommandSession session, string form, string value) =>
            Assert.Equal(value, Say(session, "(list " + form + ")"));

        [Fact]
        public void AFunctionIsCalled_WithEveryKindOfArgument()
        {
            CadCommandSession session = Tool.Session();

            Gives(session, "(m19kinds)", "(\"none\")");
            Gives(session, "(m19kinds 3 100000 2.5 \"a\")", "(\"5003:3 5010:100000 5001:2.5 5005:a\")");
            Gives(session, "(m19kinds '(1 2 3) '(1.0 2.0))", "(\"5009:(1,2,3) 5002:(1,2)\")");
            Gives(session, "(m19kinds nil T)", "(\"5019: 5021:True\")");
            Gives(session, "(m19kinds '(1 \"a\" \"b\"))", "(\"5016:-1 5003:1 5005:a 5005:b 5017:-1\")");
            Gives(session, "(m19kinds '(1 . 2))", "(\"5016:-1 5003:1 5003:2 5018:-1\")");
            Gives(session, "(m19kinds '(8 . \"0\") '(40 . 1) '(70 . 100000))", "(\"8:0 40:1 70:-31072\")");
            Gives(session, "(m19kinds '(310 . \"AB\"))", "(\"310:AB\")");
            Gives(session, "(m19kinds '(10 1.0 2.0) '(10 20 30))", "(\"10:(1,2,0) 10:(20,30,0)\")");
            Gives(session, "(m19kinds '(-3 (\"X\" (1000 . \"a\"))))", "(\"-3: 1001:X 1000:a\")");
        }

        [Fact]
        public void WhatItReturns_IsAValueOfAutoLisp()
        {
            CadCommandSession session = Tool.Session();

            Gives(session, "(m19answer \"int\") (m19answer \"big\")", "(7 -31072)");
            Gives(session, "(m19answer \"true\") (m19answer \"false\") (m19answer \"other\")", "(T nil nil)");
            Gives(session, "(m19answer \"point\") (m19answer \"value\")", "((1.0 2.0 3.0) 2.5)");
            Gives(session, "(m19answer \"one\") (m19answer \"nil\")", "((1) (nil))");
            Gives(session, "(m19answer \"dot\")", "((1 . 2))");
            Gives(session, "(m19answer \"groups\")", "(((10 1.0 2.0 3.0) (8 . \"0\")))");
            Gives(session, "(m19echo 1 \"b\" '(2 3 \"c\"))", "((1 \"b\" (2 3 \"c\")))");
            Gives(session, "(m19echo)", "(nil)");

            foreach (string refused in new[] { "short", "list" })
            {
                Assert.Contains("ADS request error", Say(session, "(m19answer \"" + refused + "\")"));
            }

            Assert.Contains("unclosed :LB in reslist", Say(session, "(m19answer \"open\")"));
            Assert.Contains("extra :LE element in reslist", Say(session, "(m19answer \"extra\")"));
            Assert.Contains("ADS request error", Say(session, "(m19wrong 1)"));
            Assert.Contains("no function definition", Say(session, "(m19hidden)"));
        }

        [Fact]
        public void NamesAreTaken_AsAutoCadTakesThem()
        {
            CadCommandSession session = Tool.Session();

            Gives(session, "(m19count) (m19tally) (m19count)", "(1 2 3)");
            Gives(session, "(atoms-family 0)", "(\"the tool's\")");
            Gives(session, "(progn (defun m19echo () 5) (m19echo))", "(5)");
            Assert.Contains("typed", Tool.Type(session, "M19LCMD"));
            Assert.Contains("defun ran", Tool.Type(session, "(m19defun)"));
            Assert.Contains("Unknown command", Tool.Type(session, "M19DEFUN"));
        }

        [Fact]
        public void AFunctionThatThrows_GivesAnErrorThatIsCaught()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "(m19throw)");

            Assert.Contains("System.InvalidOperationException: boom here", said);
            Assert.Contains("ADS request error", said);
            Assert.EndsWith("(T)", Say(session, "(list (vl-catch-all-error-p (vl-catch-all-apply 'm19throw)))"));
        }

        [Fact]
        public void AFunctionThatAsks_IsAnsweredByTheNextLine_AndEscIsItsCancel()
        {
            CadCommandSession session = Tool.Session();

            string asked = Tool.Type(session, "(setq a (m19ask))");
            Assert.Contains("How much:", session.Prompt.Text);
            Tool.Type(session, "4.5");
            Gives(session, "a", "(4.5)");

            Tool.Type(session, "(setq b (m19ask))", Tool.Esc);
            Gives(session, "b", "(\"Cancel\")");
            Tool.AssertEnded(session);
        }

        [Fact]
        public void WhatItAdds_IsTakenBackByU_AsWhatEntmakeAdds()
        {
            // The count of objects after a LINE command and the form, after U, and after REDO.
            static int[] Counts(string form)
            {
                CadCommandSession session = Tool.Session();
                Tool.Type(session, "LINE", "0,0", "1,1", "");
                Tool.Type(session, form);
                int added = session.Document.Database.ModelSpace.Count();
                Tool.Type(session, "U");
                int undone = session.Document.Database.ModelSpace.Count();
                Tool.Type(session, "REDO");
                return new[] { added, undone, session.Document.Database.ModelSpace.Count() };
            }

            int[] function = Counts("(m19add)");

            Assert.Equal(2, function[0]);
            Assert.Equal(function[0], function[2]);
            Assert.Equal(Counts("(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 5.0 0.0 0.0)))"), function);
        }

        [Fact]
        public void AFunctionRunsNoCommand_AndSaysWhy()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "(m19command)");

            Assert.Contains("OpenCAD2D.Runtime.Exception: eInvalidInput", said);
            Assert.Empty(session.Document.Database.ModelSpace);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void SymbolsAreSetAndRead_AsAutoCadTakesThem()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "M19SYMBOLS");

            Assert.Contains(
                "Int16=7; Int32=34464; Double=2.5; String=a; Boolean=True; Point3d=(1,2,3); Point2d=(4,5); null; "
                    + "ArgumentException ; ArgumentException ; Exception NullObjectId; ArgumentException ; null; ",
                said
            );
        }

        [Fact]
        public void InvokeCalls_FunctionsOfTools_CommandsOfDefun_AndWhatIsOffered()
        {
            CadCommandSession session = Tool.Session();
            Tool.Type(session, "(defun c:m19made () 1)");
            Tool.Type(
                session,
                "(defun m19offered (x) (* x 2))",
                "(vl-acad-defun 'm19offered)",
                "(defun m19plain (x) x)"
            );

            string said = Tool.Type(session, "M19INVOKE");

            Assert.Contains(
                "m19kinds=5003:4; c:m19lcmd=null; c:m19made=InvalidInput; m19offered=8; m19plain=InvalidInput; "
                    + "c:nothing=InvalidInput; M19TT=InvalidInput; ",
                said
            );
        }

        [Fact]
        public void UnloadedTools_GiveTheirNamesBack()
        {
            MgdHost.Register();
            CadCommandSession session = Tool.Session();
            var registry = CadCommandRegistry.CreateDefault();
            var other = new CadCommandSession(session.Document, registry);
            Tool.Type(other, "(setq before (atoms-family 0))");
            CadPlugin plugin = CadPlugin.FromAssemblies("Sample", new[] { typeof(SampleTool.Commands).Assembly });

            plugin.AddTo(registry);
            Gives(other, "(atoms-family 0)", "(\"the tool's\")");
            Assert.True(plugin.RemoveFrom(registry));

            Gives(other, "(type atoms-family)", "(SUBR)");
            Assert.Contains("no function definition", Say(other, "(m19echo)"));
        }
    }
}
