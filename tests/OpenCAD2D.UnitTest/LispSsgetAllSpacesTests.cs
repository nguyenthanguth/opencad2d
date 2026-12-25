using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>(ssget "_A")</c> takes the objects of every space, as AutoCAD 2021's does (measured in accoreconsole): all but
    /// those of frozen layers, the ones on locked and off layers too.
    /// </summary>
    public sealed class LispSsgetAllSpacesTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form.Length > 0 && form[0] != '(' && form[0] != '!' ? "!" + form : form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static CadCommandSession Drawing()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(command \"_.-LAYER\" \"_N\" \"FRZ,LOCKD,OFFL\" \"\")");
            Value(
                session,
                "(defun mk (lay pap y) (entmakex (list '(0 . \"LINE\") (cons 8 lay) (cons 67 pap) (cons 10 (list 0.0 y 0.0)) (cons 11 (list 10.0 y 0.0)))))"
            );
            Value(session, "(mk \"0\" 0 0.0)");
            Value(session, "(mk \"FRZ\" 0 1.0)");
            Value(session, "(mk \"LOCKD\" 0 2.0)");
            Value(session, "(mk \"OFFL\" 0 3.0)");
            Value(session, "(mk \"0\" 1 4.0)");
            Value(session, "(command \"_.-LAYER\" \"_F\" \"FRZ\" \"_LO\" \"LOCKD\" \"_OFF\" \"OFFL\" \"\")");
            Value(
                session,
                "(defun layers (f / s i r) (setq s (ssget f '((0 . \"LINE\"))) i 0) (if s (repeat (sslength s) (setq r (cons (strcat (cdr (assoc 8 (entget (ssname s i)))) \":\" (cdr (assoc 410 (entget (ssname s i))))) r) i (1+ i)))) r)"
            );
            return session;
        }

        [Theory]
        [InlineData("_A", "(\"0:Model\" \"LOCKD:Model\" \"OFFL:Model\" \"0:Layout1\")")]
        [InlineData("A", "(\"0:Model\" \"LOCKD:Model\" \"OFFL:Model\" \"0:Layout1\")")]
        [InlineData("_X", "(\"0:Model\" \"FRZ:Model\" \"LOCKD:Model\" \"OFFL:Model\" \"0:Layout1\")")]
        public void TheAllModesTakeEverySpace(string mode, string expected)
        {
            CadCommandSession session = Drawing();

            Assert.Equal(expected, Value(session, "(layers \"" + mode + "\")"));

            Value(session, "(setvar \"TILEMODE\" 0)");
            Assert.Equal(expected, Value(session, "(layers \"" + mode + "\")"));
        }

        // AutoCAD 2021: a command given (ssget "_A") takes what is in the current space only ("1 was not in current space.")
        // and leaves the paper space viewport.
        [Theory]
        [InlineData(0, "_.ERASE")]
        [InlineData(1, "_.ERASE")]
        [InlineData(0, "_.MOVE")]
        [InlineData(1, "_.MOVE")]
        [InlineData(0, "_.COPY")]
        [InlineData(1, "_.COPY")]
        public void ACommandGivenEverythingLeavesTheOtherSpacesAlone(int paper, string command)
        {
            CadCommandSession session = Drawing();
            Value(session, "(setvar \"TILEMODE\" 0)");
            Value(session, "(command \"_.MVIEW\" \"0,0\" \"200,200\")");
            Value(session, "(setvar \"TILEMODE\" " + (1 - paper) + ")");
            Value(
                session,
                "(defun all ( / s i e r) (setq s (ssget \"_X\") i 0) (if s (repeat (sslength s) (setq e (entget (ssname s i)) r (cons (strcat (cdr (assoc 0 e)) \":\" (cdr (assoc 410 e)) \":\" (rtos (cadr (assoc 10 e)) 2 2) \",\" (rtos (caddr (assoc 10 e)) 2 2)) r) i (1+ i)))) r)"
            );
            string before = Value(session, "(all)");
            string points = command == "_.ERASE" ? "" : " \"0,0\" \"0,50\"" + (command == "_.COPY" ? " \"\"" : "");

            Value(session, "(command \"" + command + "\" (ssget \"_A\") \"\"" + points + ")");
            string after = Value(session, "(all)");

            string other = paper == 1 ? ":Model:" : ":Layout1:";
            Assert.Equal(Of(before, other), Of(after, other));
            Assert.NotEqual(before, after);

            // The viewport of the sheet itself is left where it is.
            Assert.Equal(1, Sheet(session));
        }

        private static string Of(string state, string space) =>
            string.Join(
                " ",
                state
                    .Split(new[] { '"' }, StringSplitOptions.RemoveEmptyEntries)
                    .Where(part => part.Contains(space))
                    .OrderBy(part => part, StringComparer.Ordinal)
            );

        private static int Sheet(CadCommandSession session) =>
            session
                .Document.Spaces.First(space => !space.IsModel)
                .Block.OfType<GeometryHelper.Dxf.DxfViewport>()
                .Count(viewport => !viewport.IsErased && viewport.Number == 1);
    }
}
