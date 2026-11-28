using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The faults the second review of the core AutoLISP (R6b) found: the ANSI code page of <c>open</c>, <c>load</c> and
    /// <c>load_dialog</c> (the system's, not <see cref="Encoding.Default"/>, which is UTF-8 on .NET 8), <c>vl-file-rename</c>
    /// that kept no target when the move failed, the curve functions on an entity of a block definition, the callbacks a hard
    /// error left in the queue, the end of a reactor's error line, <c>vlr-notification</c>, and the bearing of <c>angtos</c>
    /// mode 4 near an axis. Each was also run in AutoCAD 2021's accoreconsole, the answer written beside the test.
    /// </summary>
    public sealed class LispReviewR6bTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-lisp-r6b-" + Guid.NewGuid().ToString("N")
        );

        public LispReviewR6bTests()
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
            catch (IOException) { }
        }

        private string Slashed(string name) => Path.Combine(_folder, name).Replace('\\', '/');

        // What the evaluation of a form gives, as prin1 writes it; it does not go through the command line.
        private static string Eval(CadCommandSession session, string form)
        {
            LispResult result = session.Lisp.Run(form);
            Assert.False(result.Failed, result.Output);
            return LispInterpreter.Print(result.Value, true);
        }

        // What an evaluation that fails says.
        private static string Failure(CadCommandSession session, string form)
        {
            LispResult result = session.Lisp.Run(form);
            Assert.True(result.Failed, "did not fail: " + form);
            return result.Output;
        }

        private static string[] Lines(CadCommandSession session) => session.History.Select(l => l.TrimEnd()).ToArray();

        #region The ANSI code page

        [Fact]
        public void TheAnsiPageOfALispFile_IsTheSystemsAndNotEncodingDefault()
        {
            // Encoding.Default is the ANSI page on .NET Framework but UTF-8 on .NET 8 (the app): the page is taken from the system.
            Encoding system = CadCodePages.System();

            Assert.NotNull(system);
            Assert.NotSame(Encoding.Default, LispTextEncoding.Ansi);
            Assert.Equal(system.CodePage, LispTextEncoding.Ansi.CodePage);
            Assert.Equal(system.CodePage, LispTextEncoding.AnsiWithEscapes().CodePage);
        }

        [Fact]
        public void AFileInTheAnsiPage_IsReadAsItsLettersByOpenAndLoad()
        {
            Encoding ansi = CadCodePages.System();
            File.WriteAllBytes(Path.Combine(_folder, "a.txt"), ansi.GetBytes("caf\u00E9"));
            File.WriteAllBytes(Path.Combine(_folder, "a.lsp"), ansi.GetBytes("(setq s \"caf\u00E9\")"));
            CadCommandSession session = Session(Blank());

            Assert.Equal("\"caf\u00E9\"", Eval(session, "(read-line (open \"" + Slashed("a.txt") + "\" \"r\"))"));
            Eval(session, "(load \"" + Slashed("a.lsp") + "\")");
            Assert.Equal("\"caf\u00E9\"", Eval(session, "s"));
        }

        [Fact]
        public void AFileWrittenWithNoEncodingNamed_IsAnsiWithEscapesForWhatThePageLacks()
        {
            // AutoCAD 2021 (console): a letter the page lacks is written as \U+XXXX; U+0100 is in no Western or Vietnamese page.
            Encoding ansi = CadCodePages.System();
            string path = Slashed("w.txt");
            CadCommandSession session = Session(Blank());

            Eval(
                session,
                "(progn (setq f (open \"" + path + "\" \"w\")) (write-line \"caf\u00E9 \u0100\" f) (close f))"
            );

            byte[] expected = ansi.GetBytes("caf\u00E9 \\U+0100\r\n");
            Assert.Equal(expected, File.ReadAllBytes(path));
        }

        #endregion

        #region vl-file-rename

        [Fact]
        public void VlFileRename_ThatFails_LeavesTheTargetAsItWas()
        {
            // AutoCAD 2021 (console): the source open in the routine, the rename gives nil and dst.txt is still there.
            File.WriteAllText(Path.Combine(_folder, "src.txt"), "source");
            File.WriteAllText(Path.Combine(_folder, "dst.txt"), "IMPORTANT TARGET");
            CadCommandSession session = Session(Blank());
            Eval(session, "(setq f (open \"" + Slashed("src.txt") + "\" \"a\"))");

            Assert.Equal(
                "nil",
                Eval(session, "(vl-file-rename \"" + Slashed("src.txt") + "\" \"" + Slashed("dst.txt") + "\")")
            );

            Assert.Equal("IMPORTANT TARGET", File.ReadAllText(Path.Combine(_folder, "dst.txt")));
            Assert.True(File.Exists(Path.Combine(_folder, "src.txt")));
            Assert.Equal(2, Directory.GetFiles(_folder).Length);
            Eval(session, "(close f)");
        }

        [Fact]
        public void VlFileRename_OntoAFileThatIsThere_ReplacesIt()
        {
            File.WriteAllText(Path.Combine(_folder, "src.txt"), "source");
            File.WriteAllText(Path.Combine(_folder, "dst.txt"), "old");
            CadCommandSession session = Session(Blank());

            Assert.Equal(
                "T",
                Eval(session, "(vl-file-rename \"" + Slashed("src.txt") + "\" \"" + Slashed("dst.txt") + "\")")
            );

            Assert.Equal("source", File.ReadAllText(Path.Combine(_folder, "dst.txt")));
            Assert.Single(Directory.GetFiles(_folder));
        }

        #endregion

        #region vlax-curve on an entity of a block

        private static CadCommandSession WithBlockLine()
        {
            CadCommandSession session = Session(Blank());
            Eval(session, "(vl-load-com)");
            Eval(session, "(entmake '((0 . \"BLOCK\") (2 . \"B\") (70 . 0) (10 0 0 0)))");
            Eval(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Eval(session, "(entmake '((0 . \"ENDBLK\")))");
            Eval(session, "(setq nl (cdr (assoc -2 (tblsearch \"BLOCK\" \"B\"))))");
            return session;
        }

        [Fact]
        public void TheCurveFunctions_TakeALineOfABlockDefinition()
        {
            // AutoCAD 2021 (console): (10.0 0.0 0.0), 5.0 and (5.0 0.0 0.0), in the block's coordinates.
            CadCommandSession session = WithBlockLine();

            Assert.Equal("(10.0 0.0 0.0)", Eval(session, "(vlax-curve-getEndPoint nl)"));
            Assert.Equal("5.0", Eval(session, "(vlax-curve-getDistAtParam nl 5.0)"));
            Assert.Equal("(5.0 0.0 0.0)", Eval(session, "(vlax-curve-getClosestPointTo nl '(5 3 0))"));
        }

        [Fact]
        public void TheCurveFunctions_StillRefuseAnEntityThatWasErased()
        {
            CadCommandSession session = Session(Blank());
            Eval(session, "(vl-load-com)");
            Eval(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Eval(session, "(setq e (entlast))");
            Eval(session, "(entdel e)");

            Assert.StartsWith("; error: bad argument value: AcDbCurve", Failure(session, "(vlax-curve-getEndPoint e)"));
        }

        #endregion

        #region Reactors

        [Fact]
        public void AfterAHardErrorInACallback_TheCallbacksStillQueuedAreDropped_NotRunInTheNextEvaluation()
        {
            CadCommandSession session = Session(Plan());
            Run(
                session,
                "(setq log nil)",
                "(defun cb1 (r a) (cb1 r a))",
                "(defun cb2 (r a) (setq log (cons (cons 'cb2 a) log)))",
                "(vlr-command-reactor nil '((:vlr-commandEnded . cb1)))",
                "(vlr-command-reactor nil '((:vlr-commandEnded . cb2)))"
            );

            Run(session, "REGEN");

            Assert.Contains(session.History, l => l.Contains("Hard error occurred"));
            string before = Eval(session, "log");

            Assert.Equal("\"0\"", Eval(session, "(getvar \"CLAYER\")"));

            Assert.Equal(before, Eval(session, "log"));
        }

        [Fact]
        public void TheErrorLineOfACallback_EndsWithALineEnd()
        {
            // AutoCAD 2021 (console): in-cb; error: divide by zero, then the next output on the next line.
            CadCommandSession session = Session(Blank());
            Run(session, "(defun bad (r a) (/ 1 0))", "(vlr-sysvar-reactor nil '((:vlr-sysVarChanged . bad)))");

            Run(session, "(setvar \"OSMODE\" 1)");

            string[] lines = Lines(session);
            Assert.Contains("; error: divide by zero", lines);
            Assert.DoesNotContain(lines, l =>
                l.StartsWith("; error: divide by zero", StringComparison.Ordinal)
                && l.Length > "; error: divide by zero".Length
            );
        }

        [Fact]
        public void VlrNotification_OfAReactorThatSetNone_IsTheSymbolThatEqCompares()
        {
            // AutoCAD 2021 (console): (eq (vlr-notification r) 'active-document-only) is T.
            CadCommandSession session = Session(Blank());
            Eval(session, "(setq r (vlr-command-reactor nil '((:vlr-commandEnded . cb))))");

            Assert.Equal("T", Eval(session, "(eq (vlr-notification r) 'active-document-only)"));
            Assert.Equal("ACTIVE-DOCUMENT-ONLY", Eval(session, "(vlr-notification r)"));
        }

        #endregion

        #region angtos mode 4

        [Theory]
        // AutoCAD 2021 (console): the bearing rounded to the places of the precision, and a quarter where that is the quarter.
        [InlineData(1E-7, 2, "E")]
        [InlineData(1E-7, 4, "E")]
        [InlineData(0.0087, 2, "N 89d30' E")]
        [InlineData(1E-7, 0, "N 90d E")]
        [InlineData(0.0001, 0, "N 90d E")]
        [InlineData(0.0088, 0, "N 89d E")]
        public void AngtosOfMode4NearEast_IsTheLetterWhereTheRoundedBearingIsTheQuarter(
            double radians,
            int precision,
            string expected
        )
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal(
                "\"" + expected + "\"",
                Eval(
                    session,
                    "(angtos "
                        + radians.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                        + " 4 "
                        + precision
                        + ")"
                )
            );
        }

        [Theory]
        // AutoCAD 2021 (console, a scan of 0 to 360 degrees every quarter, precision 1 to 8): degrees, precision, text.
        [InlineData(0.001, 4, "N 89d59'56\" E")]
        [InlineData(0.0001, 4, "E")]
        [InlineData(0.0001, 5, "N 89d59'59.6\" E")]
        [InlineData(0.00001, 5, "E")]
        [InlineData(0.000001, 8, "N 89d59'59.9964\" E")]
        [InlineData(0.005, 2, "E")]
        [InlineData(0.01, 2, "N 89d59' E")]
        [InlineData(89.9999, 4, "N")]
        [InlineData(89.999, 4, "N 0d0'4\" E")]
        [InlineData(90.0001, 4, "N")]
        [InlineData(179.9999, 4, "W")]
        [InlineData(180.001, 4, "S 89d59'56\" W")]
        [InlineData(269.9999, 4, "S")]
        [InlineData(270.001, 4, "S 0d0'4\" E")]
        [InlineData(0.5042, 4, "N 89d29'45\" E")]
        public void AngtosOfMode4InDegrees_FollowsAutoCadsTableAroundTheAxes(
            double degrees,
            int precision,
            string expected
        )
        {
            CadCommandSession session = Session(Blank());
            string radians = (degrees * Math.PI / 180.0).ToString(
                "R",
                System.Globalization.CultureInfo.InvariantCulture
            );

            string printed = "\"" + expected.Replace("\"", "\\\"") + "\"";
            Assert.Equal(printed, Eval(session, "(angtos " + radians + " 4 " + precision + ")"));
        }

        #endregion
    }

    /// <summary>The <c>Item</c> of a block, called in a loop: it wraps the member it is asked for, not every member of the block.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LispItemSpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        [Trait("Category", "Timing")]
        public void VlaItemOfAModelSpaceOf20000Lines_AThousandCallsTakeUnderASecond()
        {
            CadDocument document = Blank();

            for (int i = 0; i < 20000; i++)
            {
                document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
            }

            CadCommandSession session = Session(document);
            session.Lisp.Run("(vl-load-com)");
            session.Lisp.Run("(setq ms (vla-get-modelspace (vla-get-activedocument (vlax-get-acad-object))))");
            var watch = Stopwatch.StartNew();

            LispResult result = session.Lisp.Run("(progn (setq i 0) (repeat 1000 (vla-item ms i) (setq i (1+ i))) i)");

            watch.Stop();
            Assert.False(result.Failed, result.Output);
            Assert.Equal("1000", LispInterpreter.Print(result.Value, true));
            Assert.True(
                watch.ElapsedMilliseconds < 1000,
                "1000 calls of vla-item took " + watch.ElapsedMilliseconds + " ms"
            );
        }
    }
}
