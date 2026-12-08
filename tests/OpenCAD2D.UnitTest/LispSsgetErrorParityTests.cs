using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for AutoLISP <c>ssget</c> colon-mode and fence error messages
    /// (follow-up of audit34 <c>a34lisp</c> review 3, package <c>fu8</c>), verified against
    /// AutoCAD 2021 headless <c>accoreconsole.exe</c>.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispSsgetErrorParityTests : IDisposable
    {
        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
        }

        private static CadCommandSession NewSession() => Session(CadDocument.From(new DxfDatabase("AC1027"), null));

        private static string SessionErr(CadCommandSession session, string expression)
        {
            LispResult result = session.Lisp.Run(expression);
            Assert.True(result.Failed, "Expected error for: " + expression + ", got: " + result.Output);
            return result.Error;
        }

        private static string Value(CadCommandSession session, string expression)
        {
            LispResult result = session.Lisp.Run(expression);
            Assert.False(result.Failed, "Unexpected error for: " + expression + ", got: " + result.Error);
            return result.Output;
        }

        [Theory]
        // AutoCAD 2021 (rvlisp3-acad/p6-acad.txt, p7-acad.txt; fu8-acad/probe-acad.txt):
        // The twelve colon-mode forms from REVIEW-3 item 2.
        [InlineData("(ssget \":SC\")", "bad point argument")]
        [InlineData("(ssget \":WW\")", "bad point argument")]
        [InlineData("(ssget \":C:U\")", "bad point argument")]
        [InlineData("(ssget \"+.:C\")", "bad point argument")]
        [InlineData("(ssget \"+.:W\")", "bad point argument")]
        [InlineData("(ssget \":FF\")", "bad list of points")]
        [InlineData("(ssget \":C:F\")", "bad point argument")]
        [InlineData("(ssget \":F:C\")", "bad point argument")]
        [InlineData("(ssget \":F\" 5)", "bad point argument")]
        [InlineData("(ssget \":F\" \"x\")", "bad point argument")]
        [InlineData("(ssget \":F\" '((0 0) 5))", "bad point argument")]
        [InlineData("(ssget \":F\" '(0 0))", "bad list of points")]
        public void SsgetColonModes_Review3TwelveForms_MatchAutoCad2021(string expression, string expectedError)
        {
            CadCommandSession session = NewSession();
            Assert.Equal(expectedError, SessionErr(session, expression));
        }

        [Theory]
        // AutoCAD 2021 (rvlisp3-acad/p6-acad.txt, p7-acad.txt; fu8-acad/probe-acad.txt, probe2-acad.txt, probe3-acad.txt):
        // Additional colon-mode C/W/F combinations, +. forms, point-argument checks, and LEFT selecting :C cases.
        [InlineData("(ssget \":c\")", "bad point argument")]
        [InlineData("(ssget \"_:C\")", "bad point argument")]
        [InlineData("(ssget \":W\" '(0 0) 5)", "bad point argument")]
        [InlineData("(ssget \":W\" '(0 0) \"x\")", "bad point argument")]
        [InlineData("(ssget \":W\" '(0 0) nil)", "bad point argument")]
        [InlineData("(ssget \":W\" '((0 . \"LINE\")))", "bad point argument")]
        [InlineData("(ssget \":C\" '((0 . \"LINE\")))", "bad point argument")]
        [InlineData("(ssget \":W\" '(0 0 0) '(1 1 0))", "bad ssget mode string")]
        [InlineData("(ssget \":W\" '(0 0) '(1 1) '((0 . \"LINE\")))", "bad ssget mode string")]
        [InlineData("(ssget \":D:W\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \":W:U\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \":C:U\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \":CC\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \":SC\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \":C:F\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \":F:C\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \":C:W\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \":W:C\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \"+.:W\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \"+.:C:U\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \"+.:F\")", "bad list of points")]
        [InlineData("(ssget \"+.:F\" 5)", "bad point argument")]
        [InlineData("(ssget \"+.:F\" '(0 0))", "bad list of points")]
        [InlineData("(ssget \"+.:F\" '((0 0) (1 1)))", "bad ssget mode string")]
        [InlineData("(ssget \":W:F\")", "bad point argument")]
        [InlineData("(ssget \":F:W\")", "bad point argument")]
        [InlineData("(ssget \":C:W\")", "bad point argument")]
        [InlineData("(ssget \":W:C\")", "bad point argument")]
        [InlineData("(ssget \":W:W\")", "bad point argument")]
        [InlineData("(ssget \":L:W\")", "bad point argument")]
        [InlineData("(ssget \":C:S:C\")", "bad point argument")]
        [InlineData("(ssget \":F:U\" '((0 0) (1 1)))", "bad ssget mode string")]
        [InlineData("(ssget \":F\" '((0 0)))", "bad ssget mode string")]
        [InlineData("(ssget \":F\" '(0 0 0))", "bad list of points")]
        [InlineData("(ssget \":F\" '(0))", "bad point argument")]
        [InlineData("(ssget \":F\" '(0 0 0 0))", "bad point argument")]
        [InlineData("(ssget \":F\" '((0 0) (1)))", "bad list of points")]
        [InlineData("(ssget \":F\" '((0 0) . 5))", "bad argument type: consp 5")]
        [InlineData("(ssget \":F:L\")", "bad ssget mode string")]
        [InlineData("(ssget \":F:X\")", "bad ssget mode string")]
        [InlineData("(ssget \":F:P\")", "bad ssget mode string")]
        [InlineData("(ssget \":F:I\")", "bad ssget mode string")]
        [InlineData("(ssget \":FOOL\")", "bad ssget mode string")]
        // Selecting cases (:C, :C:S, :S:C with two points) remain LEFT as bad point argument.
        [InlineData("(ssget \":C\" '(0 0) '(1 1))", "bad point argument")]
        [InlineData("(ssget \":C:S\" '(0 0) '(1 1))", "bad point argument")]
        [InlineData("(ssget \":S:C\" '(0 0) '(1 1))", "bad point argument")]
        public void SsgetColonModes_EdgeFormsAndLeftCases_MatchExpectedErrors(string expression, string expectedError)
        {
            CadCommandSession session = NewSession();
            Assert.Equal(expectedError, SessionErr(session, expression));
        }

        [Theory]
        // AutoCAD 2021 (rvlisp3-acad/p7-acad.txt f-5, f-pt, f-str, f-mix; fu8-acad/probe-acad.txt, probe2-acad.txt):
        // Plain F (and WP/CP) point-list validation errors.
        [InlineData("(ssget \"F\" '(0 0))", "bad list of points")]
        [InlineData("(ssget \"F\" '(0 0 0))", "bad list of points")]
        [InlineData("(ssget \"F\" 5)", "bad point argument")]
        [InlineData("(ssget \"F\" \"x\")", "bad point argument")]
        [InlineData("(ssget \"F\" '((0 0) 5))", "bad point argument")]
        [InlineData("(ssget \"F\" nil)", "bad list of points")]
        [InlineData("(ssget \"F\")", "bad list of points")]
        [InlineData("(ssget \"F\" '(0))", "bad point argument")]
        [InlineData("(ssget \"F\" '(0 0 0 0))", "bad point argument")]
        [InlineData("(ssget \"F\" '((0 0) (1)))", "bad list of points")]
        [InlineData("(ssget \"F\" '((0 0) . 5))", "bad argument type: consp 5")]
        [InlineData("(ssget \"WP\" '(0 0))", "bad list of points")]
        [InlineData("(ssget \"CP\" '(0 0))", "bad list of points")]
        [InlineData("(ssget \"WP\" '((0 0) 5))", "bad point argument")]
        [InlineData("(ssget \"CP\" 5)", "bad point argument")]
        public void SsgetPlainFenceAndPolygon_BadPointListForms_MatchAutoCad2021(
            string expression,
            string expectedError
        )
        {
            CadCommandSession session = NewSession();
            Assert.Equal(expectedError, SessionErr(session, expression));
        }

        [Theory]
        // AutoCAD 2021 (fu8-acad/probe-acad.txt [e-pc2], probe4-acad.txt [pc2]/[pcs2]/[psc2]):
        // "+.:C", "+.:C:S" and "+.:S:C" with two points return nil (matching AutoCAD and base).
        [InlineData("(ssget \"+.:C\" '(0 0) '(1 1))")]
        [InlineData("(ssget \"+.:C:S\" '(0 0) '(1 1))")]
        [InlineData("(ssget \"+.:S:C\" '(0 0) '(1 1))")]
        public void SsgetPlusDotCrossingWithTwoPoints_ReturnsNil(string expression)
        {
            CadCommandSession session = NewSession();
            Assert.Equal("nil", Value(session, expression));
        }

        [Theory]
        // AutoCAD 2021 (rv-dimfu/lisp-acad.txt [w_5args], fu8-acad/probe4-acad.txt [w-nil-5]/[c-nil-5]/[w-bad-5]/[c-bad-5]):
        // Plain W and C extra arguments after a nil filter raise too many arguments; non-list 4th arg raises bad argument type.
        [InlineData("(ssget \"W\" '(0 0) '(1 1) nil 5)", "too many arguments")]
        [InlineData("(ssget \"C\" '(0 0) '(1 1) nil 5)", "too many arguments")]
        [InlineData("(ssget \"W\" '(0 0) '(1 1) 1 5)", "bad argument type")]
        [InlineData("(ssget \"C\" '(0 0) '(1 1) 1 5)", "bad argument type")]
        public void SsgetPlainWindowAndCrossing_ExtraArguments_MatchAutoCad2021(string expression, string expectedError)
        {
            CadCommandSession session = NewSession();
            Assert.Equal(expectedError, SessionErr(session, expression));
        }

        [Theory]
        // AutoCAD 2021 (fu8-acad/probe4-acad.txt [w-fl-5]/[c-fl-5]): W/C with a filter list ignore trailing args.
        [InlineData("(ssget \"W\" '(0 0) '(1 1) '((0 . \"LINE\")) 5)")]
        [InlineData("(ssget \"C\" '(0 0) '(1 1) '((0 . \"LINE\")) 5)")]
        public void SsgetPlainWindowAndCrossing_TrailingArgAfterFilter_DoesNotRaise(string expression)
        {
            CadCommandSession session = NewSession();
            Assert.Equal("nil", Value(session, expression));
        }
    }
}
