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
    [Collection("LispSerial")]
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
    }
}
