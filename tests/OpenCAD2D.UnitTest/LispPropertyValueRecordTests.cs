using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Values <c>setpropertyvalue</c> sets on a text style, a layer and a linetype, as AutoCAD 2021
    /// sets and reads them back (accoreconsole).
    /// </summary>
    public sealed class LispPropertyValueRecordTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static CadCommandSession Records()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(progn (command \"_.-STYLE\" \"S\" \"txt.shx\" \"0\" \"1\" \"0\" \"_N\" \"_N\" \"_N\") (command \"_.-LINETYPE\" \"_L\" \"DASHED\" \"acad.lin\" \"\") (command \"_.-LAYER\" \"_N\" \"L\" \"\") (princ))"
            );
            Value(
                session,
                "(progn (setq st (tblobjname \"STYLE\" \"S\") lt (tblobjname \"LTYPE\" \"DASHED\") ly (tblobjname \"LAYER\" \"L\")) (princ))"
            );
            return session;
        }

        [Theory]
        [InlineData("st", "BigFontFileName", "\"bigfont.shx\"", "\"bigfont.shx\"")]
        [InlineData("st", "IsShapeFile", "1", "1")]
        [InlineData("st", "IsVertical", "1", "1")]
        [InlineData("st", "Annotative", "1", "1")]
        [InlineData("ly", "LineWeight", "-1", "-1")]
        [InlineData("ly", "LineWeight", "-2", "-2")]
        [InlineData("lt", "IsScaledToFit", "1", "1")]
        public void ARecordTakesTheValueAndGivesItBack(string record, string name, string set, string read)
        {
            CadCommandSession session = Records();

            Assert.Equal("nil", Value(session, "(setpropertyvalue " + record + " \"" + name + "\" " + set + ")"));
            Assert.Equal(read, Value(session, "(getpropertyvalue " + record + " \"" + name + "\")"));
        }
    }
}
