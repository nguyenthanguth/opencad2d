using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A chain of 500 lines with a GCFIX: a MOVE that can be met and one that cannot are both answered in moments.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ConstraintFixSpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // Lines level and upright in turns, joined end to start, the first one fixed; "square" asks two level lines to be
        // square to each other as well, which no position meets.
        private static (CadDocument, List<DxfLine>) Chain(int count, bool square)
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var lines = new List<DxfLine>();
            var set = new CadConstraintSet();
            var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < count; i++)
            {
                double x = 10.0 * ((i + 1) / 2),
                    y = 10.0 * (i / 2);
                var line =
                    i % 2 == 0
                        ? new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 10, y, 0))
                        : new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x, y + 10, 0));
                db.ModelSpace.AppendEntity(line);
                lines.Add(line);
                shapes[line.Handle] = CadConstraintShapes.Of(line);
                set.Geometric.Add(
                    new CadGeoConstraint(
                        i % 2 == 0 ? CadGeoKind.Horizontal : CadGeoKind.Vertical,
                        new[] { new CadRef(line.Handle, -1, CadPart.Whole) }
                    )
                );

                if (i > 0)
                {
                    set.Geometric.Add(
                        new CadGeoConstraint(
                            CadGeoKind.Coincident,
                            new[]
                            {
                                new CadRef(lines[i - 1].Handle, -1, CadPart.End),
                                new CadRef(line.Handle, -1, CadPart.Start),
                            }
                        )
                    );
                }
            }

            if (square)
            {
                set.Geometric.Add(
                    new CadGeoConstraint(
                        CadGeoKind.Perpendicular,
                        new[]
                        {
                            new CadRef(lines[2].Handle, -1, CadPart.Whole),
                            new CadRef(lines[4].Handle, -1, CadPart.Whole),
                        }
                    )
                );
            }

            var byHandle = lines.ToDictionary(l => l.Handle, l => (DxfEntity)l, StringComparer.OrdinalIgnoreCase);
            CadConstraintStore.Write(db, db.ModelSpace, set, shapes, h =>
                byHandle.TryGetValue(h, out DxfEntity e) ? e : null
            );
            return (document, lines);
        }

        // How many equations are independent is counted before and after a constraint is added: by rows kept to the numbers
        // they reach, a chain of 500 takes its GCFIX in a fraction of the time (4.8 s before on .NET 10).
        [Fact]
        [Trait("Category", "Timing")]
        public void AFixOnALongChain_IsAddedAtOnce()
        {
            (CadDocument document, List<DxfLine> lines) = Chain(500, false);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            // The first command of a process costs what no later one does.
            (CadDocument small, List<DxfLine> few) = Chain(4, false);
            Run(Session(small), "GCFIX", "Object", new[] { few[0].Handle });

            var watch = Stopwatch.StartNew();
            Run(session, "GCFIX", "Object", new[] { lines[0].Handle });
            double first = watch.Elapsed.TotalMilliseconds;

            Assert.Contains(CadConstraints.Open(document, document.ModelSpace).Set.Geometric, g =>
                g.Kind == CadGeoKind.Fix
            );
            Assert.True(first < 2000, "GCFIX in a chain of 500 took " + first.ToString("0") + " ms.");
        }

        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(150, false, 2000)]
        [InlineData(500, false, 6000)]
        [InlineData(500, true, 8000)]
        public void AMoveBesideAFixedLine_IsAnsweredAtOnce(int count, bool square, int limit)
        {
            (CadDocument document, List<DxfLine> lines) = Chain(count, square);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            if (!square)
            {
                Run(session, "GCFIX", "Object", P(5, 0));
            }

            int shown = session.History.Count;
            var watch = Stopwatch.StartNew();

            Run(session, "MOVE", new[] { lines[1].Handle }, Enter, P(0, 0), P(5, -6));

            watch.Stop();
            Assert.True(watch.ElapsedMilliseconds < limit, "MOVE took " + watch.ElapsedMilliseconds + " ms");
            DxfLine moved = document.ModelSpace.Block.OfType<DxfLine>().ElementAt(1);
            Near(square ? P(10, 0) : P(15, 0), P(moved.StartPoint.X, moved.StartPoint.Y), 1E-7);

            if (square)
            {
                Assert.Contains(session.History.Skip(shown), h =>
                    h.ToString().Contains("Constraints cannot be satisfied.")
                );
            }
        }
    }
}
