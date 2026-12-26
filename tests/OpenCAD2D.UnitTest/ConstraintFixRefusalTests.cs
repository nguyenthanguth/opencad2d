using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// GCFIX and angle constraints as AutoCAD 2021's accoreconsole answers them: a second object fixed that the first and a
    /// relation already hold is refused; the line that is not held turns though the other is tied to more; a pick on a
    /// constraint dimension takes the object under it.
    /// </summary>
    public sealed class ConstraintFixRefusalTests
    {
        private const string Refused =
            "Dimensional value or resultant geometry is inconsistent with existing configuration";

        private static CadCommandSession Drawing()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            return session;
        }

        [Theory]
        // The relation between the lines, the second line, the point picked on it, and the relation's own command.
        [InlineData("GCPARALLEL", "0,40", "100,40", 37, 40)]
        [InlineData("GCPERPENDICULAR", "0,40", "0,100", 0, 70)]
        [InlineData("DCANGULAR", "70,70", "0,0", 44.1, 44.1)]
        public void ASecondFixedObject_ThatTheRelationHolds_IsRefused(
            string relation,
            string from,
            string to,
            double x,
            double y
        )
        {
            CadCommandSession session = Drawing();
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", from, to, Enter);

            if (relation == "DCANGULAR")
            {
                Run(session, relation, P(37, 0), P(x, y), P(90, 20), Enter);
            }
            else
            {
                Run(session, relation, P(37, 0), P(x, y));
            }

            Run(session, "GCFIX", "O", P(37, 0));
            Assert.DoesNotContain(session.History, h => h.Contains(Refused, StringComparison.Ordinal));

            Run(session, "GCFIX", "O", P(x, y));

            Assert.Contains(session.History, h => h.Contains(Refused, StringComparison.Ordinal));
        }

        // AutoCAD takes these: the redundancy is of HORIZONTAL, which it does not count, or of a fixed point.
        [Fact]
        public void AFixRedundantWithHorizontalOnly_IsTaken()
        {
            CadCommandSession session = Drawing();
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", "0,40", "100,40", Enter);
            Run(session, "GCHORIZONTAL", P(37, 0));
            Run(session, "GCPARALLEL", P(37, 0), P(37, 40));
            Run(session, "GCFIX", P(1, 0));
            Run(session, "GCFIX", "O", P(37, 0));
            Run(session, "GCFIX", "O", P(37, 40));

            Assert.DoesNotContain(session.History, h => h.Contains(Refused, StringComparison.Ordinal));
        }

        [Fact]
        public void AFirstLineInACoincidentChain_TurnsWithItAgainstAFixedSecond()
        {
            CadCommandSession session = Drawing();
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", "70,70", "0,0", Enter);
            Run(session, "LINE", "100,0", "160,40", Enter);
            Run(session, "DCANGULAR", P(37, 0), P(44.1, 44.1), P(90, 20), Enter);
            Run(session, "GCCOINCIDENT", P(80, 0), P(115, 10));
            Run(session, "GCFIX", "O", P(44.1, 44.1));

            Run(session, "-PARAMETERS", "E", "ang1", "30");

            Same(
                All<DxfLine>(session.Document.ModelSpace),
                new[] { 0, 0, 96.5926, 25.8819 },
                new double[] { 70, 70, 0, 0 },
                new[] { 96.5926, 25.8819, 144.1954, 80.0481 }
            );
        }

        [Fact]
        public void AFirstLineWithALength_TurnsAgainstAFixedSecond()
        {
            CadCommandSession session = Drawing();
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", "70,70", "0,0", Enter);
            Run(session, "DCANGULAR", P(37, 0), P(44.1, 44.1), P(90, 20), Enter);
            Run(session, "DCALIGNED", "Object", P(80, 0), P(50, -20), Enter);
            Run(session, "GCFIX", "O", P(44.1, 44.1));

            Run(session, "-PARAMETERS", "E", "ang1", "30");

            Same(
                All<DxfLine>(session.Document.ModelSpace),
                new[] { 0, 0, 96.5926, 25.8819 },
                new double[] { 70, 70, 0, 0 }
            );
        }

        [Fact]
        public void APickOnAConstraintDimension_TakesTheLineUnderIt()
        {
            CadCommandSession session = Drawing();
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", "70,70", "0,0", Enter);
            Run(session, "DCANGULAR", P(37, 0), P(44.1, 44.1), P(90, 20), Enter);
            Run(session, "DCALIGNED", P(0, 0), P(70, 70), P(20, 60), Enter);

            // (70, 70) is the end of the line and the tip of the length's arrowhead.
            Run(session, "GCFIX", P(70, 70));

            Assert.DoesNotContain(session.History, h => h.Contains("Invalid selection", StringComparison.Ordinal));
        }

        private static void Same(System.Collections.Generic.IEnumerable<DxfLine> lines, params double[][] expected)
        {
            double[] want = expected.SelectMany(e => e).ToArray();
            double[] found = lines
                .SelectMany(l => new[] { l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y })
                .ToArray();

            Assert.True(
                want.Length == found.Length && want.Zip(found, (e, f) => Math.Abs(e - f)).All(d => d <= 0.001),
                "found " + string.Join(" ", found.Select(v => v.ToString("0.####")))
            );
        }
    }
}
