using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A constraint asked of objects that GCFIX holds, as AutoCAD 2021's accoreconsole answers it (probes fx and fx2 of C17's
    /// review): of two fixed lines, circles or arcs nothing is added and nothing said; with one of them free it is added and the
    /// free one moves.
    /// </summary>
    public sealed class FixedObjectConstraintTests
    {
        private const string Lines = "L 0 0 100 30;L 0 50 100 90";
        private const string Circles = "C 0 0 20;C 100 0 30";

        private static CadCommandSession Start()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static int Count(CadCommandSession session)
        {
            CadConstraintSet set = CadConstraintStore.Read(
                session.Document.Database,
                session.Document.Database.ModelSpace,
                h => session.Document.FindEntity(h)
            );
            return set.Geometric.Count + set.Dimensional.Count;
        }

        private static string F(double d) => (System.Math.Round(d, 3) + 0.0).ToString(CultureInfo.InvariantCulture);

        // The points of the lines and polylines, the centres and radii of the circles and arcs, in the order drawn.
        private static string Geometry(CadCommandSession session)
        {
            var parts = new List<string>();

            foreach (DxfEntity e in session.Document.ModelSpace.Block.Where(e => !e.IsErased))
            {
                if (e is DxfLine l)
                {
                    parts.Add($"{F(l.StartPoint.X)},{F(l.StartPoint.Y)} {F(l.EndPoint.X)},{F(l.EndPoint.Y)}");
                }
                else if (e is DxfPolyline p)
                {
                    parts.AddRange(
                        Enumerable.Range(0, p.NumberOfVertices).Select(p.GetPoint2dAt).Select(v => $"{F(v.X)},{F(v.Y)}")
                    );
                }
                else if (e is DxfCircle c)
                {
                    parts.Add($"{F(c.Center.X)},{F(c.Center.Y)} r{F(c.Radius)}");
                }
                else if (e is DxfArc a)
                {
                    parts.Add($"{F(a.Center.X)},{F(a.Center.Y)} r{F(a.Radius)}");
                }
            }

            return string.Join(" ", parts);
        }

        private static void Draw(CadCommandSession session, string what)
        {
            foreach (string one in what.Split(';'))
            {
                string[] w = one.Split(' ');
                double N(int i) => double.Parse(w[i], CultureInfo.InvariantCulture);

                switch (w[0])
                {
                    case "L":
                        Run(session, "LINE", P(N(1), N(2)), P(N(3), N(4)), Enter);
                        break;
                    case "PL":
                        Run(session, "PLINE", P(0, 0), P(100, 30), P(150, 0), Enter);
                        break;
                    case "C":
                        Run(session, "CIRCLE", P(N(1), N(2)), w[3]);
                        break;
                    default:
                        Run(session, "ARC", "C", P(N(1), N(2)), P(N(1) + N(3), N(2)), P(N(1), N(2) + N(3)));
                        break;
                }
            }
        }

        private static bool Complains(string line) =>
            line.Contains("over-constrain")
            || line.Contains("cannot be satisfied")
            || line.Contains("inconsistent")
            || line.Contains("already exists");

        [Theory]
        // What is drawn, the constraint, and the points picked to fix each object whole and then to pick it.
        [InlineData(Lines, "GCCOLLINEAR", 37, 11.1, 37, 64.8)]
        [InlineData("L 0 0 100 0;L 120 0 180 0", "GCCOLLINEAR", 37, 0, 150, 0)]
        [InlineData(Circles, "GCCONCENTRIC", 0, 20, 100, 30)]
        [InlineData(Circles, "GCEQUAL", 0, 20, 100, 30)]
        [InlineData(Circles, "GCTANGENT", 0, 20, 100, 30)]
        [InlineData("C 0 0 20;C 0 0 30", "GCCONCENTRIC", 0, 20, 0, 30)]
        [InlineData("C 0 0 20;C 50 0 30", "GCTANGENT", 0, 20, 50, 30)]
        [InlineData("L -60 20 60 20;C 0 0 20", "GCTANGENT", 30, 20, 0, -20)]
        [InlineData("L -60 50 60 50;C 0 0 20", "GCTANGENT", 30, 50, 0, -20)]
        [InlineData("A 0 0 20;A 100 0 30", "GCCONCENTRIC", 14.142, 14.142, 121.213, 21.213)]
        [InlineData("A 0 0 20;A 100 0 30", "GCEQUAL", 14.142, 14.142, 121.213, 21.213)]
        public void OfTwoObjectsFixedWhole_NothingIsAddedAndNothingSaid(
            string drawn,
            string command,
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            CadCommandSession session = Start();
            Draw(session, drawn);
            Run(session, "GCFIX", "O", P(x1, y1));
            Run(session, "GCFIX", "O", P(x2, y2));
            Assert.Equal(2, Count(session));
            string before = Geometry(session);
            int said = session.History.Count;

            Run(session, command, P(x1, y1), P(x2, y2));

            Assert.Equal(2, Count(session));
            Assert.Equal(before, Geometry(session));
            Assert.DoesNotContain(session.History.Skip(said), Complains);
        }

        [Theory]
        // One object fixed, the other moves: where AutoCAD 2021 puts the two.
        [InlineData(Lines, "GCCOLLINEAR", 37, 11.1, 37, 64.8, "0,0 100,30 13.761,4.128 116.923,35.077")]
        [InlineData(Circles, "GCCONCENTRIC", 0, 20, 100, 30, "0,0 r20 0,0 r30")]
        [InlineData(Circles, "GCEQUAL", 0, 20, 100, 30, "0,0 r20 100,0 r20")]
        public void WithTheSecondFree_ItIsAddedAndTheSecondMoves(
            string drawn,
            string command,
            double x1,
            double y1,
            double x2,
            double y2,
            string moved
        )
        {
            CadCommandSession session = Start();
            Draw(session, drawn);
            Run(session, "GCFIX", "O", P(x1, y1));

            Run(session, command, P(x1, y1), P(x2, y2));

            Assert.Equal(2, Count(session));
            Assert.Equal(moved, Geometry(session));
        }

        [Theory]
        // GCEQUAL of objects fixed whole is added: their ends are free to run along them.
        [InlineData(Lines, 37, 11.1, 37, 64.8, "0,0 100,30 0,50 96.936,88.774")]
        public void EqualLengthOfTwoFixedWhole_IsAdded(
            string drawn,
            double x1,
            double y1,
            double x2,
            double y2,
            string moved
        )
        {
            CadCommandSession session = Start();
            Draw(session, drawn);
            Run(session, "GCFIX", "O", P(x1, y1));
            Run(session, "GCFIX", "O", P(x2, y2));

            Run(session, "GCEQUAL", P(x1, y1), P(x2, y2));

            Assert.Equal(3, Count(session));
            Assert.Equal(moved, Geometry(session));
        }

        [Fact]
        public void TwoPointsOfLinesFixedWhole_AreMadeLevel_ByRunningAlongThem()
        {
            CadCommandSession session = Start();
            Draw(session, Lines);
            Run(session, "GCFIX", "O", P(37, 11.1));
            Run(session, "GCFIX", "O", P(37, 64.8));

            Run(session, "GCHORIZONTAL", "2P", P(99, 29.7), P(99, 89.6));

            Assert.Equal(3, Count(session));
            Assert.Equal("0,0 100,30 0,50 -50,30", Geometry(session));
        }

        [Fact]
        public void InTheBlockEditor_ACollinearOfTwoFixedLinesAddsNothing()
        {
            CadCommandSession session = Start();
            Draw(session, Lines);
            Run(session, "-BLOCK", "TWO", P(0, 0), "ALL", Enter);
            Run(session, "-BEDIT", "TWO");
            Run(session, "GCFIX", "O", P(37, 11.1));
            Run(session, "GCFIX", "O", P(37, 64.8));
            DxfBlockTableRecord block = session.Document.Database.BlockTable["TWO"];
            int held = block.GeometricConstraints.Count;
            int said = session.History.Count;

            Run(session, "GCCOLLINEAR", P(37, 11.1), P(37, 64.8));

            Assert.Equal(2, held);
            Assert.Equal(held, block.GeometricConstraints.Count);
            Assert.DoesNotContain(session.History.Skip(said), Complains);
        }
    }
}
