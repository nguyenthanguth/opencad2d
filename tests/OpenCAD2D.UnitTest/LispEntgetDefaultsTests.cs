using System;
using System.IO;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What AutoCAD 2021's <c>entget</c> lists of a MULTILEADER and an ACAD_TABLE though a file need not hold it (2026-12-25).
    /// </summary>
    public sealed class LispEntgetDefaultsTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private const string LineDefaults =
            "(170 . 1) (92 . -1056964608) (340 . <Entity name: 0>) (171 . -2) (40 . 0.0) (341 . <Entity name: 0>) (93 . 0) (305 . \"}\")";

        private static CadCommandSession NewSession(CadDocument document)
        {
            var session = new CadCommandSession(document);
            session.Feed(
                "(defun codes (from n l / r) (setq l (member from l)) (repeat n (setq r (cons (car l) r) l (cdr l))) (reverse r))"
            );
            return session;
        }

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed("!" + form);
            return session.History[session.History.Count - 1];
        }

        // AC1015 holds none of the groups 270 to 273 and 295; AutoCAD lists them all the same, 295 as 1. A later file holds them,
        // the 295 of MLEADER's 0.
        [Theory]
        [InlineData("AC1032", 0)]
        [InlineData("AC1015", 1)]
        public void AMultileaderListsWhatItsLineKeepsOfItsOwn(string version, int last)
        {
            CadCommandSession made = NewSession(CadDocument.From(CadTemplate.CreateMetric(), "em2d.dxf"));
            made.Feed("(command \"_.MLEADER\" \"0,0\" \"5,5\" \"hello\")");
            string path = Path.Combine(Path.GetTempPath(), "em2d-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                made.Document.Database.Save(path, version);
                CadCommandSession session = NewSession(CadDocument.From(CadDrawingFile.Open(path), path));
                session.Feed("(setq l (entget (entlast)))");

                Assert.EndsWith(
                    LineDefaults + ")",
                    Ask(session, "(codes (assoc 91 (member '(304 . \"LEADER_LINE{\") l)) 9 l)")
                );
                Assert.Equal("(270 . 2)", Ask(session, "(cadr (member '(100 . \"AcDbMLeader\") l))"));
                Assert.Equal("((303 . \"}\") (272 . 9) (273 . 9))", Ask(session, "(codes '(303 . \"}\") 3 l)"));
                Assert.Equal(
                    "((295 . " + last + ") (273 . 9) (272 . 9) (271 . 0))",
                    Ask(session, "(codes (car (reverse l)) 4 (reverse l))")
                );

                // The list goes back as it came.
                Assert.NotEqual("nil", Ask(session, "(entmod l)"));
                Assert.Equal("T", Ask(session, "(equal l (entget (entlast)) 1e-9)"));
            }
            finally
            {
                File.Delete(path);
            }
        }

        // Three leader lines, two of them of one leader: AutoCAD writes 271 once at the end of each leader and 272 and 273 once
        // at the end of the context, the same for a drawing that holds them and one that does not.
        [Theory]
        [InlineData("AC1032")]
        [InlineData("AC1015")]
        public void AMultileaderOfSeveralLinesListsItsDirectionsOnce(string version)
        {
            CadCommandSession made = NewSession(CadDocument.From(CadTemplate.CreateMetric(), "em2d.dxf"));
            made.Feed("(command \"_.MLEADER\" \"0,0\" \"5,5\" \"hello\")");
            made.Feed("(command \"_.AIMLEADEREDITADD\" (entlast) \"-5,8\" \"\")");
            made.Feed("(command \"_.AIMLEADEREDITADD\" (entlast) \"20,-3\" \"\")");
            string path = Path.Combine(Path.GetTempPath(), "em2d-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                made.Document.Database.Save(path, version);
                CadCommandSession session = NewSession(CadDocument.From(CadDrawingFile.Open(path), path));
                session.Feed("(setq l (entget (entlast)))");

                Assert.Equal(
                    "(305 305 271 303 305 271 303 272 273 301 271 272 273)",
                    Ask(
                        session,
                        "(vl-remove-if-not '(lambda (c) (member c '(301 303 305 271 272 273))) (mapcar 'car (member '(100 . \"AcDbMLeader\") l)))"
                    )
                );
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ATableListsWhatEveryBlockReferenceHas()
        {
            CadCommandSession session = NewSession(CadDocument.From(new DxfDatabase("AC1032"), "em2d.dxf"));
            session.Feed("(command \"_.-TABLE\" \"3\" \"2\" \"20,20\")");
            session.Feed("(setq l (entget (entlast)))");

            Assert.Equal(
                "((41 . 1.0) (42 . 1.0) (43 . 1.0) (50 . 0.0) (70 . 0) (71 . 0) (44 . 0.0) (45 . 0.0) (210 0.0 0.0 1.0) (100 . \"AcDbTable\"))",
                Ask(session, "(codes (assoc 41 l) 10 l)")
            );
            Assert.NotEqual("nil", Ask(session, "(entmod l)"));
            Assert.Equal("T", Ask(session, "(equal l (entget (entlast)) 1e-9)"));
        }
    }
}
