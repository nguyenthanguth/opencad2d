using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A constraint asked twice, and one asked of objects that fixes hold, as AutoCAD 2021's accoreconsole answers them (probes f
    /// and g of C17 and 600 random sets).
    /// </summary>
    public sealed class ConstraintRepeatTests
    {
        private const string Exists = "The constraint already exists on the selected objects.";

        private static CadCommandSession Two()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(100, 30), Enter);
            Run(session, "LINE", P(0, 50), P(100, 90), Enter);
            return session;
        }

        private static CadConstraintSet Set(CadCommandSession session) =>
            CadConstraintStore.Read(session.Document.Database, session.Document.Database.ModelSpace, h =>
                session.Document.FindEntity(h)
            );

        private static DxfLine[] Lines(CadCommandSession session) =>
            All<DxfLine>(session.Document.ModelSpace).ToArray();

        [Theory]
        [InlineData("GCHORIZONTAL")]
        [InlineData("GCPARALLEL")]
        [InlineData("GCEQUAL")]
        [InlineData("GCFIX")]
        public void AConstraintAskedAgain_IsSaidToExist(string command)
        {
            CadCommandSession session = Two();
            object[] first =
                command == "GCHORIZONTAL" ? new object[] { command, P(37, 11.1) }
                : command == "GCFIX" ? new object[] { command, "O", P(37, 11.1) }
                : new object[] { command, P(37, 11.1), P(37, 64.8) };
            Run(session, first);
            int kept = Set(session).Geometric.Count;
            DxfLine one = Lines(session)[0];
            DxfLine two = Lines(session)[1];
            object Middle(DxfLine l) =>
                P(
                    l.StartPoint.X + 0.37 * (l.EndPoint.X - l.StartPoint.X),
                    l.StartPoint.Y + 0.37 * (l.EndPoint.Y - l.StartPoint.Y)
                );

            Run(
                session,
                command == "GCHORIZONTAL" ? new[] { command, Middle(one) }
                    : command == "GCFIX" ? new[] { command, "O", Middle(one) }
                    : new[] { command, Middle(two), Middle(one) }
            );

            Assert.Contains(Exists, session.History);
            Assert.Equal(kept, Set(session).Geometric.Count);
        }

        [Fact]
        public void ARadiusAskedAgain_IsSaidToExist_AfterItsValue()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "CIRCLE", P(0, 0), "20");
            Run(session, "DCRADIUS", P(20, 0), P(40, 40), Enter);

            Run(session, "DCRADIUS", P(20, 0), P(40, 40), Enter);

            Assert.Equal(Exists, session.History.Last());
            Assert.Single(Set(session).Dimensional);
        }

        [Fact]
        public void AHorizontalDimensionAskedAgain_ItsPointsTheOtherWayRound_IsSaidToExist()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(10, 1), Enter);
            Run(session, "DCHORIZONTAL", P(0, 0), P(10, 1), P(5, 4), Enter);

            Run(session, "DCHORIZONTAL", P(10, 1), P(0, 0), P(5, 6), Enter);

            Assert.Equal(Exists, session.History.Last());
            Assert.Single(Set(session).Dimensional);
        }

        [Theory]
        // GCFIX at both ends of each line, or of each line whole, then the constraint.
        [InlineData("GCHORIZONTAL", false)]
        [InlineData("GCHORIZONTAL", true)]
        [InlineData("GCPARALLEL", false)]
        [InlineData("GCPARALLEL", true)]
        [InlineData("GCPERPENDICULAR", false)]
        [InlineData("GCEQUAL", false)]
        public void OfFixedLines_NothingIsAddedAndNothingSaid(string command, bool whole)
        {
            CadCommandSession session = Two();

            if (whole)
            {
                Run(session, "GCFIX", "O", P(37, 11.1));
                Run(session, "GCFIX", "O", P(37, 64.8));
            }
            else
            {
                Run(session, "GCFIX", P(2, 0.6));
                Run(session, "GCFIX", P(98, 29.4));
                Run(session, "GCFIX", P(2, 50.8));
                Run(session, "GCFIX", P(98, 89.2));
            }

            int kept = Set(session).Geometric.Count;
            int lines = session.History.Count;

            Run(
                session,
                command == "GCHORIZONTAL"
                    ? new object[] { command, P(37, 11.1) }
                    : new object[] { command, P(37, 11.1), P(37, 64.8) }
            );

            Assert.Equal(kept, Set(session).Geometric.Count);
            Assert.DoesNotContain(session.History.Skip(lines), l =>
                l.Contains("over-constrain") || l.Contains("cannot be satisfied")
            );
            Assert.Equal(30.0, Lines(session)[0].EndPoint.Y, 9);
        }
    }
}
