using System;
using OpenCAD2D.EditorInput;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Runs what a tool's command does as the command Q of a session, and types its answers.</summary>
    internal static class CommandRun
    {
        public static CadCommandSession Session(Action<Editor> code, string name = "Q")
        {
            CadCommandSession session = Tool.Session();
            var document = new ApplicationServices.Document(session);
            session.Registry.Add(
                new CadCommand(name, c =>
                    CadCodeRun.Body(c, () => DatabaseServices.ToolRun.Run(() => code(document.Editor)))
                )
            );
            return session;
        }

        /// <summary>Runs the code and gives what the command line wrote for the lines typed.</summary>
        public static string Say(Action<Editor> code, params string[] lines)
        {
            Exception thrown = null;
            CadCommandSession session = Session(editor =>
            {
                try
                {
                    code(editor);
                }
                catch (Exception exception)
                {
                    thrown = exception;
                }
            });
            session.Feed("Q");
            string said = Tool.Type(session, lines);
            Assert.True(thrown == null, thrown?.ToString() + "\n" + said);
            Tool.AssertEnded(session);
            return said;
        }
    }
}
