using System;
using System.IO;
using System.Linq;
using System.Text;
using OpenCAD2D.Dcl;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for verified audit3 LOW findings in <c>LispDrawing*.cs</c>.
    /// </summary>
    public sealed class LispDrawingAuditLowTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-lisp-audit-low-" + Guid.NewGuid().ToString("N")
        );

        public LispDrawingAuditLowTests()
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

        private static string Value(CadCommandSession session, string form) => LispEntityTests.Value(session, form);

        private static string Eval(CadCommandSession session, string code)
        {
            LispResult result = session.Lisp.Run(code);
            return result.Failed ? "error: " + result.Error : LispInterpreter.Print(result.Value, true);
        }

        [Fact]
        public void Row126_EntmakeLwpolylineWith3DVertices_StripsZTo2D()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(setq e (entmakex '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") "
                    + "(90 . 2) (10 0.0 0.0 5.0) (10 10.0 0.0 5.0)))) "
                    + "(assoc 10 (entget e))"
            );

            Assert.Equal("(10 0.0 0.0)", result);
        }

        [Fact]
        public void Row127_StyleWrappedObliqueAngleAndShapeFlag_MatchAutoCad()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(entmake '((0 . \"STYLE\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbTextStyleTableRecord\") (2 . \"ST127\") (70 . 0) (3 . \"txt\"))) "
                    + "(setq st (entget (tblobjname \"STYLE\" \"ST127\"))) "
                    + "(setq r1 (not (null (entmod (subst '(50 . 6.0213859) (assoc 50 st) st))))) "
                    + "(setq r2 (entmake '((0 . \"STYLE\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbTextStyleTableRecord\") (2 . \"ST127SHP\") (70 . 1) (3 . \"ltypeshp.shx\")))) "
                    + "(list r1 r2)"
            );

            Assert.Equal("(T nil)", result);
        }

        [Fact]
        public void Row129_FailedSpecialEntmakeDuringOpenBlock_CancelsPendingBlock()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(setq r1 (not (null (entmake '((0 . \"BLOCK\") (2 . \"B129\") (70 . 0) (10 0 0 0)))))) "
                    + "(setq r2 (entmake '((0 . \"VERTEX\") (10 0 0 0)))) "
                    + "(setq r3 (entmake '((0 . \"ENDBLK\")))) "
                    + "(list r1 r2 r3)"
            );

            Assert.Equal("(T nil nil)", result);
        }

        [Fact]
        public void Row130_SsnamexWithNaNOrIntMinValue_RejectsNaNAndAcceptsMinInt()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(setq ss (ssadd e))");
            Value(session, "(setq nan (- (exp 1000) (exp 1000)))");

            Assert.StartsWith("error: Invalid integer value:", Eval(session, "(ssnamex ss nan)"));
            Assert.Equal("1", Eval(session, "(length (ssnamex ss (- -2147483647 1)))"));
        }

        [Fact]
        public void Row132_VlaxCurveGetParamAtPoint_WorksAtLargeCoordinates()
        {
            // Defensive hardening (tolerance scaled by coordinate magnitude); passes on base 770fce15 as well.
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            string result = Eval(
                session,
                "(setq c (entmakex '((0 . \"CIRCLE\") (10 1e10 1e10 0.0) (40 . 1.0)))) "
                    + "(setq p (vlax-curve-getPointAtParam c 1.0)) "
                    + "(not (null (vlax-curve-getParamAtPoint c p)))"
            );

            Assert.Equal("T", result);
        }

        [Fact]
        public void Row136_EntmakexXrecordWithDottedTail_ThrowsError()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(session, "(entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") . 5))");

            Assert.StartsWith("error:", result);
        }

        [Fact]
        public void Row138_VlaxLdataPutWithInvalidKey_DoesNotCreateEmptyDictionary()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(vlax-ldata-put \"NEWDICT138\" \"bad<key\" 1)");

            Assert.Equal("nil", Eval(session, "(dictsearch (namedobjdict) \"NEWDICT138\")"));
        }

        [Fact]
        public void Row141_PointOf_RejectsNaNAndInfinityCoordinates()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(setq nan (- (exp 1000) (exp 1000)))");

            Assert.StartsWith("error:", Eval(session, "(setvar \"LASTPOINT\" (list nan 0.0))"));
            Assert.StartsWith("error:", Eval(session, "(trans (list nan 0.0 0.0) 0 1)"));
        }

        [Fact]
        public void Row142_GetvarWithLeadingOrTrailingSpaces_ReturnsNil()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("(nil \"0\")", Eval(session, "(list (getvar \" CLAYER \") (getvar \"CLAYER\"))"));
        }

        [Fact]
        public void Row144_GrvecsWithPerspectiveMatrix_DividesByFourthRowW()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(grvecs '((1.0 0.0) (2.0 0.0)) '((1.0 0.0 0.0 0.0) (0.0 1.0 0.0 0.0) (0.0 0.0 1.0 0.0) (0.0 0.0 0.0 0.5)))"
            );

            Assert.Single(session.TemporaryVectors);
            Assert.Equal(2.0, session.TemporaryVectors[0].From.X, 9);
            Assert.Equal(4.0, session.TemporaryVectors[0].To.X, 9);
        }
    }
}
