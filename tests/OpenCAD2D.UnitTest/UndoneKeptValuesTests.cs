using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The values a command leaves for its next run, undone and redone as AutoCAD 2021 does.</summary>
    public class UndoneKeptValuesTests
    {
        private static string Value(CadCommandSession session, string name)
        {
            Run(session, "(strcat \"<\" (vl-princ-to-string (getvar \"" + name + "\")) \">\")");
            return session.History[session.History.Count - 1];
        }

        [Theory]
        [InlineData("CIRCLERAD", "(command \"CIRCLE\" \"0,0\" \"5\")", "(command \"CIRCLE\" \"0,0\" \"7\")")]
        [InlineData(
            "POLYSIDES",
            "(command \"POLYGON\" \"4\" \"0,0\" \"I\" \"5\")",
            "(command \"POLYGON\" \"7\" \"0,0\" \"I\" \"5\")"
        )]
        [InlineData(
            "DONUTID",
            "(command \"DONUT\" \"0.5\" \"1\" \"0,0\" \"\")",
            "(command \"DONUT\" \"2\" \"3\" \"0,0\" \"\")"
        )]
        [InlineData(
            "OFFSETDIST",
            "(command \"LINE\" \"0,0\" \"10,0\" \"\")",
            "(command \"OFFSET\" \"4\" \"5,0\" \"5,5\" \"\")"
        )]
        [InlineData(
            "HPNAME",
            "(command \"-HATCH\" \"P\" \"ANSI33\" \"1\" \"0\" \"\")",
            "(command \"-HATCH\" \"P\" \"STEEL\" \"1\" \"0\" \"\")"
        )]
        [InlineData(
            "HPSCALE",
            "(command \"-HATCH\" \"P\" \"ANSI31\" \"2\" \"0\" \"\")",
            "(command \"-HATCH\" \"P\" \"ANSI31\" \"3\" \"0\" \"\")"
        )]
        [InlineData(
            "HPANG",
            "(command \"-HATCH\" \"P\" \"ANSI31\" \"1\" \"0\" \"\")",
            "(command \"-HATCH\" \"P\" \"ANSI31\" \"1\" \"45\" \"\")"
        )]
        public void AValueACommandLeaves_GoesBackWithU_AndForwardWithRedo(string name, string first, string second)
        {
            CadCommandSession session = Session(Blank());
            Run(session, first);
            string before = Value(session, name);
            Run(session, second);
            string after = Value(session, name);
            Assert.NotEqual(before, after);

            Run(session, "U");
            Assert.Equal(before, Value(session, name));
            Run(session, "REDO");
            Assert.Equal(after, Value(session, name));
        }
    }
}
