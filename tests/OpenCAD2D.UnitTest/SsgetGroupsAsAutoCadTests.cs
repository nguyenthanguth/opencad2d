using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The sets <c>ssget</c> gives of the members of a group and of a hatch under PICKSTYLE, as AutoCAD 2021 gives them in
    /// accoreconsole: lines a (0, 0), b (0, 20), red, and c (0, 40), each 10 long, are one group, d (0, 60) is in none.
    /// </summary>
    public class SsgetGroupsAsAutoCadTests
    {
        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed("(progn (princ \"\\n#V \") (prin1 " + form + ") (princ))");
            return session.History.Skip(before).Last(l => l.StartsWith("#V ", StringComparison.Ordinal)).Substring(3);
        }

        private static CadCommandSession Grouped(int style)
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1032"), "groups.dxf"));
            session.Feed("(setvar \"OSMODE\" 0)");
            session.Feed(
                "(defun ln (y) (entmakex (list '(0 . \"LINE\") (list 10 0.0 (float y) 0.0) (list 11 10.0 (float y) 0.0))))"
            );
            session.Feed("(progn (setq a (ln 0) b (ln 20) c (ln 40) d (ln 60)) (princ))");
            session.Feed("(progn (entmod (append (entget b) '((62 . 1)))) (princ))");
            session.Feed("(command \"_.-GROUP\" \"_C\" \"*\" \"\" a b c \"\")");
            session.Feed("(command \"_.ZOOM\" \"_C\" \"5,30\" 120)");
            session.Feed(
                "(defun w (s / i r) (if s (progn (setq i 0 r \"\") (repeat (sslength s) (setq r (strcat r (cond ((eq (ssname s i) a) \"a\") ((eq (ssname s i) b) \"b\") ((eq (ssname s i) c) \"c\") (T \"d\"))) i (1+ i))) r)))"
            );
            session.Feed("(setvar \"PICKSTYLE\" " + style + ")");
            return session;
        }

        [Theory]
        [InlineData("(ssget '(5.0 0.0))", "abc")]
        [InlineData("(ssget '(5.0 20.0))", "bac")]
        [InlineData("(ssget \"_W\" '(-2.0 -5.0) '(12.0 5.0))", "abc")]
        [InlineData("(ssget \"_C\" '(6.0 -5.0) '(4.0 5.0))", "abc")]
        [InlineData("(ssget \"_WP\" '((-2.0 -5.0) (12.0 -5.0) (12.0 5.0) (-2.0 5.0)))", "abc")]
        [InlineData("(ssget \"_CP\" '((4.0 -5.0) (6.0 -5.0) (6.0 5.0) (4.0 5.0)))", "abc")]
        [InlineData("(ssget \"_F\" '((5.0 -5.0) (5.0 5.0)))", "abc")]
        // The members are gathered first and filtered then.
        [InlineData("(ssget '(5.0 0.0) '((62 . 1)))", "b")]
        [InlineData("(ssget \"_W\" '(-2.0 -5.0) '(12.0 5.0) '((62 . 1)))", "b")]
        public void Ssget_TakesTheWholeGroup_WherePickStyleSelectsGroups(string form, string expected)
        {
            foreach (int style in new[] { 1, 3 })
            {
                Assert.Equal("\"" + expected + "\"", Value(Grouped(style), "(w " + form + ")"));
            }
        }

        [Theory]
        [InlineData("(ssget '(5.0 0.0))", "\"a\"")]
        [InlineData("(ssget \"_W\" '(-2.0 -5.0) '(12.0 5.0))", "\"a\"")]
        [InlineData("(ssget '(5.0 0.0) '((62 . 1)))", "nil")]
        public void Ssget_TakesTheMemberAlone_WherePickStyleSelectsNoGroups(string form, string expected)
        {
            foreach (int style in new[] { 0, 2 })
            {
                Assert.Equal(expected, Value(Grouped(style), "(w " + form + ")"));
            }
        }

        [Fact]
        public void SsgetLast_OfAGroupMember_TakesItsGroup()
        {
            CadCommandSession session = Grouped(1);
            session.Feed("(command \"_.ERASE\" d \"\")");

            Assert.Equal("\"cab\"", Value(session, "(w (ssget \"_L\"))"));
        }

        [Fact]
        public void Ssnamex_NumbersTheMembersAGroupAdds9()
        {
            CadCommandSession session = Grouped(1);

            Assert.Equal("(1 9 9)", Value(session, "(mapcar 'car (ssnamex (ssget '(5.0 0.0))))"));
        }

        // "+." asks for points alone and takes no group with them; ":S" and ":E" do.
        [Theory]
        [InlineData("+.:S", "\"a\"")]
        [InlineData("+.:E:S", "\"a\"")]
        [InlineData("_:S", "\"abc\"")]
        [InlineData("_:E:S", "\"abc\"")]
        public void AnAskedSsget_TakesTheGroup_ButWherePointsAloneAreAsked(string mode, string expected)
        {
            CadCommandSession session = Grouped(1);
            session.Feed("(setq s (ssget \"" + mode + "\"))");
            session.Feed("5,0");

            Assert.Equal(expected, Value(session, "(w s)"));
        }

        [Theory]
        [InlineData(0, "1")]
        [InlineData(1, "1")]
        [InlineData(2, "2")]
        [InlineData(3, "2")]
        public void Ssget_AtAHatch_TakesItsBoundary_WherePickStyleSelectsHatchBoundaries(int style, string count)
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1032"), "hatch.dxf"));
            session.Feed("(setvar \"OSMODE\" 0)");
            session.Feed("(command \"_.PLINE\" \"0,0\" \"20,0\" \"20,20\" \"0,20\" \"_C\")");
            session.Feed("(setq a (entlast))");
            session.Feed("(command \"_.ZOOM\" \"_C\" \"10,10\" 60)");
            session.Feed("(command \"_.-HATCH\" \"_P\" \"_U\" \"0\" \"2\" \"_N\" \"_S\" a \"\" \"\")");
            session.Feed("(setvar \"PICKSTYLE\" " + style + ")");

            Assert.Equal(count, Value(session, "(sslength (ssget '(7.0 8.0)))"));
        }
    }
}
