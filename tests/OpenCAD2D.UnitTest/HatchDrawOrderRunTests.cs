using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -HATCH with separate hatches puts each in the draw order HPDRAWORDER names (0 do not assign, 1 to the back, 2 to the
    /// front, 3 behind its boundary, 4 in front of it) as if the hatches were placed one by one, each seeing the ones before
    /// it, but the table is read and written once for the whole run: 200 separate boundaries in a plan of 30 000 lines took
    /// the table's whole text apart and together again for each hatch.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class HatchDrawOrderRunTests
    {
        private readonly ITestOutputHelper _output;

        public HatchDrawOrderRunTests(ITestOutputHelper output) => _output = output;

        private static DxfPolyline Square(double x, double y, double side)
        {
            var square = new DxfPolyline { Closed = true };
            square.AddVertexAt(0, new GeoPoint2(x, y), 0.0, 0.0, 0.0);
            square.AddVertexAt(1, new GeoPoint2(x + side, y), 0.0, 0.0, 0.0);
            square.AddVertexAt(2, new GeoPoint2(x + side, y + side), 0.0, 0.0, 0.0);
            square.AddVertexAt(3, new GeoPoint2(x, y + side), 0.0, 0.0, 0.0);
            return square;
        }

        private static DxfLine Stroke(double x) => new DxfLine(new GeoPoint3(x, -50, 0), new GeoPoint3(x, -40, 0));

        /// <summary>The names of the entities of the model space in the order they are drawn, a hatch with no name as H and another with none as P.</summary>
        private static string Drawn(CadDocument document, IReadOnlyDictionary<string, string> names)
        {
            DxfDrawOrderTable table = document.ModelSpace.Block.DrawOrderTable;
            IEnumerable<DxfEntity> order = table != null ? table.GetFullDrawOrder() : document.ModelSpace.Block;
            return string.Join(
                " ",
                order.Select(e =>
                    names.TryGetValue(e.Handle, out string name) ? name
                    : e is DxfHatch ? "H"
                    : "P"
                )
            );
        }

        private static CadCommandSession Separate(CadDocument document, int order)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "SETVAR", "HPSEPARATE", "1");
            Run(session, "SETVAR", "HPDRAWORDER", order.ToString(CultureInfo.InvariantCulture));
            return session;
        }

        private static CadCommandSession Hatched(CadDocument document, int order, string[] selection)
        {
            CadCommandSession session = Separate(document, order);
            Run(session, "-HATCH", "S", selection, Enter, Enter);
            return session;
        }

        /// <summary>A, a stroke, B, a stroke and C, three squares apart, whose handles are the names given.</summary>
        private static CadDocument ThreeSquares(out string[] handles, out Dictionary<string, string> names)
        {
            var database = new DxfDatabase("AC1027");
            DxfPolyline a = Square(0, 0, 10);
            DxfPolyline b = Square(30, 0, 10);
            DxfPolyline c = Square(60, 0, 10);
            DxfLine l1 = Stroke(0);
            DxfLine l2 = Stroke(10);
            database.ModelSpace.AppendEntity(a);
            database.ModelSpace.AppendEntity(l1);
            database.ModelSpace.AppendEntity(b);
            database.ModelSpace.AppendEntity(l2);
            database.ModelSpace.AppendEntity(c);
            handles = new[] { a.Handle, b.Handle, c.Handle };
            names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [a.Handle] = "A",
                [b.Handle] = "B",
                [c.Handle] = "C",
                [l1.Handle] = "l1",
                [l2.Handle] = "l2",
            };
            return CadDocument.From(database, "three.dxf");
        }

        [Theory]
        [InlineData(0, "A l1 B l2 C H H H")]
        [InlineData(1, "H H H A l1 B l2 C")]
        [InlineData(2, "A l1 B l2 C H H H")]
        [InlineData(3, "H A l1 H B l2 H C")]
        [InlineData(4, "A H l1 B H l2 C H")]
        public void SeparateHatches_AreDrawnWhereTheOrderPutsEach(int order, string expected)
        {
            CadDocument document = ThreeSquares(out string[] handles, out Dictionary<string, string> names);
            Hatched(document, order, handles);

            Assert.Equal(3, document.ModelSpace.Block.OfType<DxfHatch>().Count());
            Assert.Equal(expected, Drawn(document, names));
        }

        [Theory]
        [InlineData(1, "H H M BL BR l1 TL TR LW RW l2")]
        [InlineData(2, "M BL BR l1 TL TR LW RW l2 H H")]
        [InlineData(3, "H H M BL BR l1 TL TR LW RW l2")]
        [InlineData(4, "M BL BR l1 TL TR LW H RW H l2")]
        public void SeparateHatchesOfTwoRooms_ThatShareAWall_GoWhereTheirSharedBoundaryPutsThem(
            int order,
            string expected
        )
        {
            // Two rooms 50 by 100 side by side, the wall M between them drawn first, so the lowest of both rooms' boundaries.
            var database = new DxfDatabase("AC1027");
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            void Add(string name, double x0, double y0, double x1, double y1)
            {
                var line = new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y1, 0));
                database.ModelSpace.AppendEntity(line);
                names[line.Handle] = name;
            }

            Add("M", 50, 0, 50, 100);
            Add("BL", 0, 0, 50, 0);
            Add("BR", 50, 0, 100, 0);
            Add("l1", 0, 200, 10, 200);
            Add("TL", 0, 100, 50, 100);
            Add("TR", 50, 100, 100, 100);
            Add("LW", 0, 0, 0, 100);
            Add("RW", 100, 0, 100, 100);
            Add("l2", 0, 210, 10, 210);
            CadDocument document = CadDocument.From(database, "rooms.dxf");
            CadCommandSession session = Separate(document, order);
            Run(session, "-HATCH", P(25, 50), P(75, 50), Enter);

            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfHatch>().Count());
            Assert.Equal(expected, Drawn(document, names));
        }

        [Theory]
        [InlineData(0, "R1 R2 l1 P1 H P2 H")]
        [InlineData(1, "H H R1 R2 l1 P1 P2")]
        [InlineData(2, "R1 R2 l1 P1 H P2 H")]
        [InlineData(3, "H R1 H R2 l1 P1 P2")]
        [InlineData(4, "R1 H R2 H l1 P1 P2")]
        public void SeparateHatches_BetweenTheBoundariesTheyKeep_AreDrawnWhereTheOrderPutsEach(
            int order,
            string expected
        )
        {
            // HPBOUNDRETAIN 1 makes a polyline of each area before its hatch, so each hatch is placed with the next one's
            // polyline still to come.
            var database = new DxfDatabase("AC1027");
            DxfPolyline r1 = Square(0, 0, 10);
            DxfPolyline r2 = Square(30, 0, 10);
            DxfLine l1 = Stroke(0);
            database.ModelSpace.AppendEntity(r1);
            database.ModelSpace.AppendEntity(r2);
            database.ModelSpace.AppendEntity(l1);
            CadDocument document = CadDocument.From(database, "kept.dxf");
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [r1.Handle] = "R1",
                [r2.Handle] = "R2",
                [l1.Handle] = "l1",
            };
            CadCommandSession session = Separate(document, order);
            Run(session, "SETVAR", "HPBOUNDRETAIN", "1");
            Run(session, "-HATCH", P(5, 5), P(35, 5), Enter);

            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfHatch>().Count());
            List<DxfPolyline> kept = All<DxfPolyline>(document.ModelSpace)
                .Where(p => !names.ContainsKey(p.Handle))
                .ToList();
            Assert.Equal(2, kept.Count);
            names[kept[0].Handle] = "P1";
            names[kept[1].Handle] = "P2";
            Assert.Equal(expected, Drawn(document, names));
        }

        [Theory]
        [InlineData(0, "C A B l2 l1 HA HB HC")]
        [InlineData(1, "HC HB HA C A B l2 l1")]
        [InlineData(2, "C A B l2 l1 HA HB HC")]
        [InlineData(3, "HC C HA A HB B l2 l1")]
        [InlineData(4, "C HC A HA B HB l2 l1")]
        public void SeparateHatches_InADrawOrderTheDrawingAlreadyHas_AreDrawnWhereTheOrderPutsEach(
            int order,
            string expected
        )
        {
            // A l1 B l2 C with l1 brought to the front and C put under A is C A B l2 l1, as built by hand.
            CadDocument document = ThreeSquares(out string[] handles, out Dictionary<string, string> names);
            DxfDrawOrderTable table = document.ModelSpace.Block.CreateDrawOrderTable();
            DxfEntity Named(string name) => document.FindEntity(names.First(p => p.Value == name).Key);
            table.MoveToTop(new[] { Named("l1") });
            table.MoveBelow(new[] { Named("C") }, Named("A"));
            Assert.Equal("C A B l2 l1", Drawn(document, names));

            Hatched(document, order, handles);

            List<DxfHatch> hatches = document.ModelSpace.Block.OfType<DxfHatch>().ToList();
            Assert.Equal(3, hatches.Count);
            names[hatches[0].Handle] = "HA";
            names[hatches[1].Handle] = "HB";
            names[hatches[2].Handle] = "HC";
            Assert.Equal(expected, Drawn(document, names));
        }

        [Fact]
        public void ASeparateHatchWithNoObjectToGoBy_StaysWhereItIs_WhileTheNextOneIsPutUnderItsSquare()
        {
            // l1 is first in the block but is brought to the front. A boundary drawn has no object
            // to go by, so its hatch stays where it is made, on top of what was made before; the hatch of the square, made
            // after it, is put under the square.
            var database = new DxfDatabase("AC1027");
            DxfLine l1 = Stroke(0);
            DxfPolyline square = Square(30, 0, 10);
            DxfLine l2 = Stroke(10);
            database.ModelSpace.AppendEntity(l1);
            database.ModelSpace.AppendEntity(square);
            database.ModelSpace.AppendEntity(l2);
            database.ModelSpace.CreateDrawOrderTable().MoveToTop(new DxfEntity[] { l1 });
            CadDocument document = CadDocument.From(database, "drawn.dxf");
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [l1.Handle] = "l1",
                [square.Handle] = "S",
                [l2.Handle] = "l2",
            };
            Assert.Equal("S l2 l1", Drawn(document, names));

            CadCommandSession session = Separate(document, 3);
            Run(session, "-HATCH", "W", "Y", "100,0", "110,0", "110,10", "100,10", "C", Enter, P(35, 5), Enter);

            List<DxfHatch> hatches = document.ModelSpace.Block.OfType<DxfHatch>().ToList();
            Assert.Equal(2, hatches.Count);
            DxfPolyline drawn = All<DxfPolyline>(document.ModelSpace).Single(p => !names.ContainsKey(p.Handle));
            names[drawn.Handle] = "P";
            names[hatches[0].Handle] = "H1";
            names[hatches[1].Handle] = "H2";
            Assert.Equal("H2 S l2 l1 P H1", Drawn(document, names));
        }

        [Fact]
        public void SeparateHatches_UndoneInOneStep_LeaveTheOrderAsItWas()
        {
            CadDocument document = ThreeSquares(out string[] handles, out Dictionary<string, string> names);
            Hatched(document, 3, handles);
            document.Undo();

            Assert.Empty(document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal("A l1 B l2 C", Drawn(document, names));
        }

        /// <summary>
        /// A plan of <paramref name="strokes"/> lines with <paramref name="squares"/> squares of 10 in a row among them, the
        /// squares in the order they are drawn.
        /// </summary>
        private static CadDocument Plan(int strokes, int squares, out List<DxfPolyline> drawn)
        {
            var database = new DxfDatabase("AC1027");
            drawn = new List<DxfPolyline>();
            int every = Math.Max(1, strokes / squares);

            for (int i = 0; i < strokes; i++)
            {
                database.ModelSpace.AppendEntity(Stroke(i * 0.5));

                if (i % every == 0 && drawn.Count < squares)
                {
                    DxfPolyline square = Square(drawn.Count * 20, 0, 10);
                    database.ModelSpace.AppendEntity(square);
                    drawn.Add(square);
                }
            }

            return CadDocument.From(database, "plan.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TwoHundredSeparateBoundaries_AreHatchedBehindTheirOwnInUnderTwoSeconds()
        {
            CadDocument document = Plan(30000, 200, out List<DxfPolyline> squares);
            var watch = Stopwatch.StartNew();
            Hatched(document, 3, squares.Select(s => s.Handle).ToArray());
            watch.Stop();
            _output.WriteLine("200 separate hatches, order 3, 30 000 strokes: " + watch.ElapsedMilliseconds + " ms");

            Assert.Equal(200, document.ModelSpace.Block.OfType<DxfHatch>().Count());
            List<DxfEntity> order = document.ModelSpace.Block.DrawOrderTable.GetFullDrawOrder().ToList();
            Assert.Equal(30400, order.Count);

            // Each square has the hatch made of it just under it, whichever of the 200 it is: the hatch under it is the one
            // whose boundary it is.
            foreach (DxfPolyline square in squares)
            {
                int at = order.FindIndex(e => ReferenceEquals(e, square));
                DxfHatch under = Assert.IsType<DxfHatch>(order[at - 1]);
                DxfEntity boundary = Assert.Single(under.GetAssociatedObjects());
                Assert.Equal(square.Handle, boundary.Handle);
            }

            Assert.True(watch.ElapsedMilliseconds < 2000, "took " + watch.ElapsedMilliseconds + " ms");
        }
    }
}
