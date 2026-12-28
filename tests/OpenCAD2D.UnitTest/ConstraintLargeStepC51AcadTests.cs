using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Lines from one point, equal in pairs, one held by GCFIX, another moved: AutoCAD 2021 turns the moved line's partner and
    /// leaves the rest (accoreconsole, 2026-12-28, six lines). A figure past 150 equations does the same as a smaller one.
    /// Also what ERASE says of constrained lines, as AutoCAD says it.
    /// </summary>
    public sealed class ConstraintLargeStepC51AcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return (document, session);
        }

        private static List<DxfLine> Star(CadDocument document, int count)
        {
            var lines = new List<DxfLine>();
            var set = new CadConstraintSet();

            for (int i = 0; i < count; i++)
            {
                double angle = 2.0 * Math.PI * i / count;
                var line = new DxfLine(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(100.0 * Math.Cos(angle), 100.0 * Math.Sin(angle), 0)
                );
                document.Database.ModelSpace.AppendEntity(line);
                lines.Add(line);

                if (i > 0)
                {
                    set.Geometric.Add(
                        new CadGeoConstraint(
                            CadGeoKind.Coincident,
                            new[]
                            {
                                new CadRef(lines[0].Handle, -1, CadPart.Start),
                                new CadRef(line.Handle, -1, CadPart.Start),
                            }
                        )
                    );
                }

                if (i % 2 == 1)
                {
                    set.Geometric.Add(
                        new CadGeoConstraint(
                            CadGeoKind.EqualLength,
                            new[]
                            {
                                new CadRef(lines[i - 1].Handle, -1, CadPart.Whole),
                                new CadRef(line.Handle, -1, CadPart.Whole),
                            }
                        )
                    );
                }
            }

            var shapes = lines.ToDictionary(
                l => l.Handle,
                l => CadConstraintShapes.Of(l),
                StringComparer.OrdinalIgnoreCase
            );
            CadConstraintStore.Write(document.Database, document.Database.ModelSpace, set, shapes, h =>
                lines.FirstOrDefault(l => string.Equals(l.Handle, h, StringComparison.OrdinalIgnoreCase))
            );
            return lines;
        }

        [Theory]
        // 13, 139, 152 and 208 equations.
        [InlineData(6)]
        [InlineData(55)]
        [InlineData(60)]
        [InlineData(80)]
        public void ALineMovedFromAFixedPoint_TurnsItsPartnerAlone(int count)
        {
            (CadDocument document, CadCommandSession session) = Start();
            List<DxfLine> lines = Star(document, count);
            Run(session, "GCFIX", "Object", new[] { lines[1].Handle });
            GeoPoint3[] ends = lines.Select(l => l.EndPoint).ToArray();

            Run(session, "MOVE", new[] { lines[3].Handle }, Enter, P(0, 0), P(7, -4));

            for (int i = 0; i < count; i++)
            {
                Assert.Equal(0.0, lines[i].StartPoint.X, 6);
                Assert.Equal(0.0, lines[i].StartPoint.Y, 6);

                if (i != 2 && i != 3)
                {
                    Assert.Equal(ends[i].X, lines[i].EndPoint.X, 6);
                    Assert.Equal(ends[i].Y, lines[i].EndPoint.Y, 6);
                }
            }

            Assert.Equal(ends[3].X + 7.0, lines[3].EndPoint.X, 6);
            Assert.Equal(ends[3].Y - 4.0, lines[3].EndPoint.Y, 6);
            Assert.Equal(
                lines[3].EndPoint.DistanceTo(lines[3].StartPoint),
                lines[2].EndPoint.DistanceTo(lines[2].StartPoint),
                6
            );
        }

        [Fact]
        public void TheSixLines_AreWhereAutoCadPutsThem()
        {
            (CadDocument document, CadCommandSession session) = Start();
            List<DxfLine> lines = Star(document, 6);
            Run(session, "GCFIX", "Object", new[] { lines[1].Handle });

            Run(session, "MOVE", new[] { lines[3].Handle }, Enter, P(0, 0), P(7, -4));

            // AutoCAD 2021: line 2 ends at (-46.543, 80.6148), line 3 at (-93, -4).
            Assert.Equal(-46.543, lines[2].EndPoint.X, 3);
            Assert.Equal(80.6148, lines[2].EndPoint.Y, 3);
        }

        [Fact]
        public void ErasingConstrainedLines_SaysHowManyConstraintsWent()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Run(session, "LINE", P(0, 0), P(100, 0), Enter, "LINE", P(100, 0), P(130, 30), Enter);
            Run(session, "LINE", P(0, 40), P(100, 40), Enter);
            DxfLine[] lines = document.ModelSpace.Block.OfType<DxfLine>().ToArray();
            Run(session, "GCHORIZONTAL", P(50, 0));
            Run(session, "GCCOINCIDENT", P(90, 0), P(103, 3));
            Run(session, "GCPARALLEL", P(50, 0), P(50, 40));
            Run(session, "DCALIGNED", "Object", P(50, 40), P(50, 60), Enter);

            foreach (
                (int line, string said) in new[] { (0, "3 constraint(s) removed"), (2, "1 constraint(s) removed") }
            )
            {
                int before = session.History.Count;
                Run(session, "ERASE", new[] { lines[line].Handle }, Enter);
                Assert.Contains(session.History.Skip(before).Select(h => h.ToString()), h => h == said);
            }
        }
    }
}
