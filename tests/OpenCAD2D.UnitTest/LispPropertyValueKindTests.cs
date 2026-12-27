using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The properties of a table, a multileader and a 3DFACE that <c>setpropertyvalue</c> sets and reads, as AutoCAD 2021
    /// does (accoreconsole).
    /// </summary>
    public sealed class LispPropertyValueKindTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static CadCommandSession Objects()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(progn (command \"_.-TABLE\" \"3\" \"2\" \"110,190\") (setq tb (entlast)) (princ))");
            Value(session, "(command \"_.MLEADER\" \"40,160\" \"55,172\" \"ML text\")");
            Value(session, "(setq ml (entlast))");
            Value(
                session,
                "(progn (entmake '((0 . \"3DFACE\") (10 0.0 0.0) (11 1.0 0.0) (12 1.0 1.0) (13 0.0 1.0))) (setq fc (entlast)) (princ))"
            );
            return session;
        }

        [Theory]
        [InlineData("ml", "ExtendLeaderToText", "0", "0")]
        [InlineData("ml", "MText/TextHeight", "0.5", "0.5")]
        [InlineData("ml", "MText/Width", "5.0", "5.0")]
        [InlineData("ml", "MText/Width", "-2.0", "0.0")]
        [InlineData("ml", "MText/LineSpacingFactor", "1.5", "1.5")]
        [InlineData("ml", "MText/LineSpacingStyle", "2", "2")]
        [InlineData("ml", "MText/BackgroundFill", "1", "1")]
        [InlineData("fc", "VisibilityEdge2", "0", "0")]
        [InlineData("tb", "Direction/X", "0.0", "0.0")]
        public void AValueSetIsReadBack(string target, string name, string set, string read)
        {
            CadCommandSession session = Objects();
            Value(session, "(setpropertyvalue tb \"Direction\" '(1.0 1.0 0.0))");

            Assert.Equal("nil", Value(session, "(setpropertyvalue " + target + " \"" + name + "\" " + set + ")"));
            Assert.Equal(read, Value(session, "(getpropertyvalue " + target + " \"" + name + "\")"));
        }

        [Theory]
        [InlineData("ml", "MText/TextHeight", "0.0")]
        [InlineData("ml", "MText/LineSpacingFactor", "0.2")]
        [InlineData("ml", "MText/LineSpacingFactor", "4.1")]
        [InlineData("ml", "MText/LineSpacingStyle", "3")]
        [InlineData("tb", "Width", "0.0")]
        public void AValueOutOfRangeIsRefused(string target, string name, string set) =>
            Assert.Contains(
                "ADS request error",
                Value(Objects(), "(setpropertyvalue " + target + " \"" + name + "\" " + set + ")")
            );

        [Fact]
        public void ATableScalesItsColumnsAndRowsToTheSizeGivenAndDumps()
        {
            CadCommandSession session = Objects();

            Value(session, "(setpropertyvalue tb \"Width\" (* 2.0 (getpropertyvalue tb \"Width\")))");
            Assert.Equal(
                Value(session, "(getpropertyvalue tb \"Columns\" 0 \"Width\")"),
                Value(session, "(getpropertyvalue tb \"Columns\" 2 \"Width\")")
            );
            Value(session, "(setq h (getpropertyvalue tb \"Height\"))");
            Value(session, "(setpropertyvalue tb \"Height\" (* 2.0 h))");
            Assert.Equal("T", Value(session, "(equal (getpropertyvalue tb \"Height\") (* 2.0 h) 1e-6)"));
            Assert.DoesNotContain("error", Value(session, "(dumpallproperties tb)"));
        }

        /// <summary>
        /// As AutoCAD 2021 (accoreconsole, a table of 4 columns 10 wide): <c>"Columns" i "Width"</c> sets column i and every
        /// column after it, and reads the width of the last, whatever i; rows the same.
        /// </summary>
        [Theory]
        [InlineData("Columns", "Width", 142, 30.0, 40.0)]
        [InlineData("Rows", "Height", 141, 13.0, 17.0)]
        public void AColumnOrRowSetSetsThoseAfterItAndTheLastIsRead(
            string collection,
            string member,
            int code,
            double first,
            double second
        )
        {
            CadCommandSession session = Objects();
            string One(int i) => "\"" + collection + "\" " + i + " \"" + member + "\"";
            double[] Stored() =>
                Value(session, "(mapcar 'cdr (vl-remove-if-not '(lambda (p) (= (car p) " + code + ")) (entget tb)))")
                    .Trim('(', ')')
                    .Split(' ')
                    .Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture))
                    .ToArray();
            double[] before = Stored();
            int count = before.Length;

            Value(session, "(setpropertyvalue tb " + One(1) + " " + first.ToString("0.0") + ")");

            double[] after = Stored();
            Assert.Equal(before[0], after[0]);
            Assert.All(after.Skip(1), v => Assert.Equal(first, v));

            Value(session, "(setpropertyvalue tb " + One(count - 1) + " " + second.ToString("0.0") + ")");

            Assert.Equal(first, Stored()[count - 2]);
            Assert.Equal(second.ToString("0.0"), Value(session, "(getpropertyvalue tb " + One(0) + ")"));
            Assert.Equal(second.ToString("0.0"), Value(session, "(getpropertyvalue tb " + One(count - 1) + ")"));
            Assert.Equal("nil", Value(session, "(getpropertyvalue tb " + One(count) + ")"));
        }
    }
}
