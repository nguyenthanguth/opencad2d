using System;
using System.IO;
using System.Linq;
using System.Text;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a file handed over by <c>vl-load-all</c> writes, and what the reactors it raises write, is shown by the drawing that
    /// loads it, as AutoCAD 2021's accoreconsole shows it for the drawing that called vl-load-all (probe a of C17): REACTOR USERI1
    /// then FILE-OUTPUT.
    /// </summary>
    /// <remarks>
    /// Alone after the parallel classes: every drawing open in the process loads the file and shows what it writes, those of the
    /// tests beside it too (CI, 2026-12-27: LispSelectionTests read BEFORE_.LINE).
    /// </remarks>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LoadAllReactorOutputTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-loadall-" + Guid.NewGuid().ToString("N")
        );

        public LoadAllReactorOutputTests()
        {
            LispApplication.Reset();
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            LispApplication.Reset();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        [Fact]
        public void AFileAnotherDrawingLoadedAll_AndTheReactorItRaises_AreSeenInThisDrawing()
        {
            string path = Path.Combine(_folder, "ghlaout.lsp");
            File.WriteAllText(path, "(setvar \"USERI1\" 7)\n(princ \"\\nFILE-OUTPUT\")\n", new UTF8Encoding(false));
            var session = new CadCommandSession(Blank()) { PickAperture = 1.0 };
            Run(
                session,
                "(defun cb (r a) (princ (strcat \"\\nREACTOR \" (car a))))",
                "(vlr-sysvar-reactor nil '((:vlr-sysVarChanged . cb)))",
                "(setvar \"SECURELOAD\" 0)"
            );
            var other = new CadCommandSession(Blank()) { PickAperture = 1.0 };
            Run(other, "(setvar \"SECURELOAD\" 0)", "(vl-load-all \"" + path.Replace('\\', '/') + "\")");

            Run(session, "(+ 1 2)");

            string said = string.Join("\n", session.History);
            Assert.Contains("REACTOR USERI1", said);
            Assert.Contains("FILE-OUTPUT", said);
            Assert.True(
                said.IndexOf("REACTOR USERI1", StringComparison.Ordinal)
                    < said.IndexOf("FILE-OUTPUT", StringComparison.Ordinal)
            );
            Assert.Equal("3", session.History.Last());
        }

        private string File_(string name, string text)
        {
            string path = Path.Combine(_folder, name);
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return path.Replace('\\', '/');
        }

        private static CadCommandSession Drawing()
        {
            var session = new CadCommandSession(Blank()) { PickAperture = 1.0 };
            Run(session, "(setvar \"SECURELOAD\" 0)");
            return session;
        }

        private static int Times(CadCommandSession session, string words) =>
            session.History.SelectMany(line => line.Split('\n')).Count(line => line.Trim() == words);

        [Fact]
        public void EachLineIsShownOnce_ThroughAnErrorInOneFile_AndACommandInAnother()
        {
            string first = File_(
                "ghla1.lsp",
                "(princ \"\\nBEFORE\")\n(command \"_.LINE\" '(0 0) '(1 1) \"\")\n(princ \"\\nBETWEEN\")\n(if (= (getvar \"USERI3\") 1) (car 5))\n(princ \"\\nNEVER\")\n"
            );
            string second = File_("ghla2.lsp", "(princ \"\\nSECOND\")\n");
            CadCommandSession here = Drawing();
            CadCommandSession there = Drawing();
            // The first file fails in this drawing alone.
            Run(here, "(setvar \"USERI3\" 1)");
            Run(there, "(vl-load-all \"" + first + "\")", "(vl-load-all \"" + second + "\")");

            Run(here, "(+ 1 2)");
            Run(here, "(+ 2 2)");

            Assert.Equal(1, Times(here, "BEFORE_.LINE"));
            Assert.Equal(1, Times(here, "BETWEEN"));
            Assert.Equal(1, Times(here, "SECOND"));
            Assert.Equal(0, Times(here, "NEVER"));
            Assert.Equal(1, Times(there, "BEFORE_.LINE"));
            Assert.Contains("SECOND", string.Join("\n", there.History));
        }

        [Fact]
        public void AFileAReactorLoadsAll_IsShownOnceInEachDrawing()
        {
            string file = File_("ghla3.lsp", "(princ \"\\nBYREACTOR\")\n");
            CadCommandSession here = Drawing();
            CadCommandSession there = Drawing();
            Run(here, "(+ 0 0)");
            Run(
                there,
                "(defun cb (r a) (if (= (car a) \"USERI2\") (vl-load-all \"" + file + "\")))",
                "(vlr-sysvar-reactor nil '((:vlr-sysVarChanged . cb)))",
                "(setvar \"USERI2\" 3)"
            );

            Run(here, "(+ 1 2)");

            Assert.Equal(1, Times(here, "BYREACTOR"));
            // The drawing that loads writes the value of the SETVAR on the same line, as princ leaves it.
            Assert.Equal(1, Times(there, "BYREACTOR3"));
        }
    }
}
