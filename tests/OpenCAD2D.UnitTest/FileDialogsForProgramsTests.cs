using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// With FILEDIA 1 a command run by AutoLISP (<c>command</c>), by a script or by a program (a Remote client, a Python tool)
    /// asks for its file on the command line and opens no file dialog, as AutoCAD 2021 does: <c>(command "_.SAVEAS" "2018"
    /// "D:/out.dwg")</c> saves the file. A command the user types still opens the dialog.
    /// </summary>
    public sealed class FileDialogsForProgramsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "filedia-" + Guid.NewGuid().ToString("N")
        );

        public FileDialogsForProgramsTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            WaitingRoutines.EndAll();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private static CadCommandSession Watched(CadDocument document, List<string> asked)
        {
            CadCommandSession session = Session(document);
            // A request with a payload is the file already typed, handed to the window to save; the dialog is the request with none.
            session.UiRequested += (sender, e) =>
            {
                if (e.Payload == null)
                {
                    asked.Add(e.Name);
                }
            };
            return session;
        }

        private string PathOf(string name) => Path.Combine(_folder, name).Replace('\\', '/');

        [Fact]
        public void SaveAsFromACommandCallOfAutoLisp_AsksNoDialogWithFiledia1_AndSavesTheFile()
        {
            var asked = new List<string>();
            CadCommandSession session = Watched(Blank(), asked);
            string file = PathOf("from-lisp.dwg");

            Run(session, "(command \"_.SAVEAS\" \"2018\" \"" + file + "\")");

            Assert.DoesNotContain("SAVEAS", asked);
            Assert.True(File.Exists(file));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void SaveAsFromVlCmdf_AsksNoDialogWithFiledia1()
        {
            var asked = new List<string>();
            CadCommandSession session = Watched(Blank(), asked);
            string file = PathOf("from-vlcmdf.dwg");

            Run(session, "(vl-cmdf \"_.SAVEAS\" \"2018\" \"" + file + "\")");

            Assert.DoesNotContain("SAVEAS", asked);
            Assert.True(File.Exists(file));
        }

        [Fact]
        public void SaveAsTypedByTheUser_StillAsksTheDialogWithFiledia1()
        {
            var asked = new List<string>();
            CadCommandSession session = Watched(Blank(), asked);

            Run(session, "SAVEAS");

            Assert.Contains("SAVEAS", asked);
        }

        [Fact]
        public void SaveAsInAScript_AsksNoDialogWithFiledia1_AndSavesTheFile()
        {
            var asked = new List<string>();
            CadCommandSession session = Watched(Blank(), asked);
            string file = PathOf("from-script.dwg");
            string script = PathOf("run.scr");
            File.WriteAllText(script, "_.SAVEAS\n2018\n" + file + "\n");

            Run(session, "SCRIPT", script);

            Assert.DoesNotContain("SAVEAS", asked);
            Assert.True(File.Exists(file));
        }

        [Fact]
        public void SaveAsFedByAProgram_AsksNoDialogWithFiledia1_AndTheCommandLineGivesItsFormat()
        {
            var asked = new List<string>();
            CadCommandSession session = Watched(Blank(), asked);

            session.FeedForProgram(() =>
            {
                session.Feed("SAVEAS");
                return true;
            });

            Assert.DoesNotContain("SAVEAS", asked);
            Assert.StartsWith("Enter file format", session.PromptText, StringComparison.Ordinal);
        }

        [Fact]
        public void TheValueOfFiledia_IsStillOneWhereARoutineAsksIt_AndInsideACommandItRuns()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("1", session.Lisp.Run("(getvar \"FILEDIA\")").Output);

            // FILEDIA run as a command by a routine offers the value it holds, 1, not the 0 the routine's rule gives dialogs.
            Run(session, "(command \"_.FILEDIA\")");
            Assert.Contains("<1>", session.PromptText, StringComparison.Ordinal);
        }
    }
}
