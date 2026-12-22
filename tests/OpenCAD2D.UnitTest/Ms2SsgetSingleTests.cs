using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Package ms2, <c>ssget</c> of one pick (<c>":S"</c>) answered with an option typed, as measured in AutoCAD 2021
    /// (accoreconsole, <c>.claude/tmp/ms2</c> s1 and s2): the call ends with what the option took and writes no "found" line.
    /// </summary>
    public sealed class Ms2SsgetSingleTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Theory]
        [InlineData(":E:S", "ALL", "5")]
        [InlineData(":S", "ALL", "5")]
        [InlineData(":S:E", "all", "5")]
        [InlineData(":E:S", "L", "1")]
        public void SsgetSingle_WithAnOptionTyped_EndsWithItsObjects_AndSaysNoFound(
            string mode,
            string typed,
            string count
        )
        {
            CadCommandSession session = Q5();

            Value(session, "(setq s (ssget \"" + mode + "\"))");
            Run(session, typed);

            Assert.False(session.IsRunning);
            Assert.Equal(count, Value(session, "(sslength s)"));
            Assert.DoesNotContain(session.History, line => line.Trim().EndsWith(" found", StringComparison.Ordinal));
        }

        [Fact]
        public void SsgetSingle_AllThatTheFilterRefuses_EndsWithNil_AndSaysNoFound()
        {
            CadCommandSession session = Q5();

            Value(session, "(setq s (ssget \":E:S\" '((0 . \"ARC\"))))");
            Run(session, "ALL");

            Assert.False(session.IsRunning);
            Assert.Equal("nil", Value(session, "!s"));
            Assert.DoesNotContain(session.History, line => line.Trim().EndsWith(" found", StringComparison.Ordinal));
        }
    }
}
