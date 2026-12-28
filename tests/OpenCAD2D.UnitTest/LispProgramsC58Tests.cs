using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What programs get as AutoCAD 2021 gives it (accoreconsole, 2026-12-29): a number <c>command</c> gives at a point
    /// prompt, function values given to <c>apply</c> and the functions of lists, and <c>command</c> and <c>vl-cmdf</c> held
    /// by other names.
    /// </summary>
    public sealed class LispProgramsC58Tests
    {
        // What an expression gives, as prin1 writes it, or the words of its error.
        private static string Value(string expression)
        {
            CadCommandSession session = Run(
                Session(Blank()),
                "(progn (setq r (vl-catch-all-apply (function (lambda () "
                    + expression
                    + ")))) (if (vl-catch-all-error-p r) (vl-catch-all-error-message r) (vl-prin1-to-string r)))"
            );
            return session.History.Last().Trim('"');
        }

        [Theory]
        [InlineData("(command \"LINE\" \"1,1\" 3 \"\")", 4)]
        [InlineData("(command \"LINE\" \"1,1\" \"3\" \"\")", 4)]
        [InlineData("(command \"LINE\" \"1,1\" -2.5 \"\")", -1.5)]
        public void ANumberCommandGivesAtAPointPrompt_IsADistanceTowardsTheCursor(string form, double x)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Cursor = P(1001, 1);

            Run(session, form);

            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(1, 1, 0), line.StartPoint);
            Near(new GeoPoint3(x, 1, 0), line.EndPoint);
        }

        [Fact]
        public void ANumberAtTheFirstPointPrompt_IsADistanceFromTheLastPoint()
        {
            // AutoCAD 2021: (command "LINE" 5 "1,1" "") begins 5 from the last point towards the cursor.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "(setvar \"LASTPOINT\" '(10 20 0))");
            session.Cursor = P(1010, 20);

            Run(session, "(command \"LINE\" 5 \"1,1\" \"\")");

            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(15, 20, 0), line.StartPoint);
        }

        [Theory]
        [InlineData("(apply car '((1 2)))")]
        [InlineData("(mapcar car '((1 2) (3 4)))")]
        [InlineData("(apply + '(1 2))")]
        [InlineData("(mapcar 1+ '(1 2))")]
        [InlineData("(vl-sort '(3 1 2) <)")]
        [InlineData("(vl-sort-i '(3 1 2) <)")]
        [InlineData("(vl-remove-if numberp '(1 a))")]
        [InlineData("(vl-some numberp '(1 a))")]
        [InlineData("(vl-every numberp '(1 2))")]
        [InlineData("(vl-member-if minusp '(1 -2))")]
        [InlineData("(mapcar (lambda (a) a) '(3))")]
        [InlineData("(vl-sort '(3 1 2) (lambda (a b) (< a b)))")]
        [InlineData("(vl-catch-all-apply (lambda () 1) nil)")]
        [InlineData("(apply (car (list car)) '((1 2)))")]
        [InlineData("(progn (defun myf (a) a) (apply myf '(3)))")]
        public void AFunctionValue_IsNoFunctionToApply(string expression)
        {
            Assert.StartsWith("bad function: #<SUBR @", Value(expression));
        }

        [Theory]
        [InlineData("(apply 'car '((1 2)))", "1")]
        [InlineData("(apply (function car) '((1 2)))", "1")]
        [InlineData("(vl-sort '(3 1 2) '<)", "(1 2 3)")]
        [InlineData("(mapcar (function (lambda (a) a)) '(3))", "(3)")]
        [InlineData("(apply '(lambda (a) a) '(3))", "3")]
        [InlineData("(progn (setq f car) (f '(1 2)))", "1")]
        [InlineData("((car (list car)) '(1 2))", "1")]
        [InlineData("(progn (setq f +) (apply 'f '(1 2)))", "3")]
        [InlineData("(progn (setq f (function (lambda (a) a))) (apply f '(3)))", "3")]
        [InlineData("(progn (defun myf (a) (* a 2)) (mapcar 'myf '(3 4)))", "(6 8)")]
        public void ANameOrAList_IsAFunction(string expression, string expected)
        {
            Assert.Equal(expected, Value(expression));
        }

        [Theory]
        [InlineData("(progn (setq vl-cmdf command) (vl-cmdf \"LINE\" \"0,0\" \"5,5\" \"\"))")]
        [InlineData("(progn (setq vl-cmdf command) (apply 'vl-cmdf (list \"LINE\" \"0,0\" \"5,5\" \"\")))")]
        public void TheNameGivenCommand_CallsNothing(string expression)
        {
            Assert.Equal("cannot apply special form: COMMAND", Value(expression));
        }

        [Fact]
        public void CommandGivenTheValueOfVlCmdf_Runs()
        {
            CadDocument document = Blank();

            Run(Session(document), "(progn (setq command vl-cmdf) (command \"LINE\" \"0,0\" \"7,7\" \"\"))");

            Assert.Single(All<DxfLine>(document.ModelSpace));
        }
    }
}
