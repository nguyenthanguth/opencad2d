using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Enums;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A value the drawing cannot hold, refused inside a routine, costs that edit alone: what the routine did before it
    /// stays and what it does after is done, as AutoCAD 2021 refuses a value and goes on.
    /// </summary>
    public sealed class RefusedValueInARoutineTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        [Theory]
        [InlineData("(vla-put-fontFile (vlax-ename->vla-object st) \"a\\nb\")")]
        [InlineData("(entmod (subst (cons 71 999) (assoc 71 (entget st)) (entget st)))")]
        [InlineData("(setpropertyvalue st \"FileName\" \"a\\rb\")")]
        [InlineData("(setpropertyvalue lt \"Comments\" \"a\\nb\")")]
        [InlineData("(setvar \"DIMPOST\" \"a\\nb\")")]
        public void TheLinesBeforeAndAfterARefusedValueStay(string refused)
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(progn (vl-load-com) (command \"_.-STYLE\" \"S\" \"txt.shx\" \"0\" \"1\" \"0\" \"_N\" \"_N\" \"_N\") (command \"_.-LINETYPE\" \"_L\" \"DASHED\" \"acad.lin\" \"\") (princ))"
            );

            Value(
                session,
                "(progn (setq st (tblobjname \"STYLE\" \"S\") lt (tblobjname \"LTYPE\" \"DASHED\"))"
                    + " (entmake '((0 . \"POINT\") (10 1.0 0.0)))"
                    + " (vl-catch-all-apply '(lambda () "
                    + refused
                    + "))"
                    + " (entmake '((0 . \"POINT\") (10 2.0 0.0))) (princ))"
            );

            Assert.Equal(
                new[] { 1.0, 2.0 },
                All<DxfDBPoint>(session.Document.ModelSpace).Select(p => p.Position.X).ToArray()
            );

            Run(session, "UNDO", "1");
            Assert.Empty(All<DxfDBPoint>(session.Document.ModelSpace));
        }

        /// <summary>A fault of ours would reach the same catch as a refused value, so the log says each one.</summary>
        [Fact]
        public void ARefusedValueIsSaidInTheLog()
        {
            CadCommandSession session = Session(Blank());
            var warned = new List<Exception>();
            Action<GeometryHelperLogLevel, string, Exception> writer = GeometryHelperLog.Writer;
            GeometryHelperLog.Writer = (level, message, exception) =>
            {
                if (level == GeometryHelperLogLevel.Warn && message.Contains("Properties probe"))
                {
                    warned.Add(exception);
                }
            };

            try
            {
                session.Document.BeginGroup("Routine");
                session.Document.EndGroup();
                session.OpenLispStep();
                session.Document.ApplyEdit("Properties probe", null, s => throw new ArgumentException("No."));
                session.CloseLispStep();
            }
            finally
            {
                GeometryHelperLog.Writer = writer;
            }

            Assert.IsType<ArgumentException>(Assert.Single(warned));
        }

        /// <summary>
        /// A routine run inside a program's own group does not change what the group does after it: an edit of the group that
        /// fails still takes the whole group back (<see cref="CadDocument.BeginGroup"/>).
        /// </summary>
        [Fact]
        public void AProgramsGroupIsStillTakenBackWholeAfterARoutineRanInIt()
        {
            CadCommandSession session = Session(Blank());
            CadDocument document = session.Document;

            document.BeginGroup("Program");
            session.Feed("(progn (entmake '((0 . \"POINT\") (10 1.0 0.0))) (princ))");
            document.ApplyEdit("Point", null, s => throw new ArgumentException("No."));

            Assert.True(document.IsGroupTakenBack);
            document.EndGroup();
            Assert.Empty(All<DxfDBPoint>(document.ModelSpace));
        }
    }
}
