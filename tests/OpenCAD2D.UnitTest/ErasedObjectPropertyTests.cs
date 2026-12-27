using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>getpropertyvalue</c> of an erased object, which AutoCAD 2021 answers (accoreconsole): an erased line 10 long still
    /// reads 10.
    /// </summary>
    public sealed class ErasedObjectPropertyTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        [Theory]
        [InlineData("(entdel e)")]
        [InlineData("(command \"_.ERASE\" e \"\")")]
        public void APropertyOfAnErasedLineIsRead(string erase)
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(progn (entmake '((0 . \"LINE\") (10 0.0 0.0) (11 10.0 0.0))) (setq e (entlast)) (princ))");
            Value(session, erase);

            Assert.Equal("nil", Value(session, "(entget e)"));
            Assert.Equal("10.0", Value(session, "(getpropertyvalue e \"Length\")"));
            Assert.Equal("1", Value(session, "(ispropertyreadonly e \"Length\")"));
        }
    }
}
