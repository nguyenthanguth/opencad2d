using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Ties to the vertices of 3D polylines kept through BREAK, BLOCK with EXPLODE and WBLOCK, and made on a polyline of a
    /// block inserted at a height, as AutoCAD 2021 keeps them (accoreconsole, 2026-12-28).
    /// </summary>
    public sealed class DimensionPolyline3dKeptAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession, string) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Run(
                Session(document),
                "3DPOLY",
                "0,0,0",
                "100,0,10",
                "150,50,20",
                "150,100,0",
                Enter
            );
            return (document, session, document.ModelSpace.Block.OfType<DxfPolyline3d>().Single().Handle);
        }

        private static void Snap(CadCommandSession session, GeoPoint2 cursor)
        {
            var snaps = new ObjectSnap(Tight) { Modes = CadSnapModes.Endpoint };
            CadSnapResult result = snaps.Snap(
                session.Document.GetPickIndex(session.Document.ModelSpace),
                cursor,
                0.5,
                session.Prompt.BasePoint,
                session.Prompt.SnapFrom
            );
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        private static DxfAlignedDimension Made(CadCommandSession session, GeoPoint2 a, GeoPoint2 b, GeoPoint2 line)
        {
            Run(session, "DIMALIGNED");
            Snap(session, a);
            Snap(session, b);
            Run(session, line);
            return session.Document.ModelSpace.Block.OfType<DxfAlignedDimension>().Last(d => !d.IsErased);
        }

        // The three sides of the polyline, one dimension each.
        private static DxfAlignedDimension[] Sides(CadCommandSession session) =>
            new[]
            {
                Made(session, P(0, 0), P(100, 0), P(50, -30)),
                Made(session, P(100, 0), P(150, 50), P(160, -10)),
                Made(session, P(150, 50), P(150, 100), P(180, 75)),
            };

        private static int Ties(DxfDimension dimension) => dimension.DimAssoc?.PointReferences.Count ?? 0;

        private static void Near(double x, double y, double z, GeoPoint3 at)
        {
            Assert.InRange(at.X, x - 1e-6, x + 1e-6);
            Assert.InRange(at.Y, y - 1e-6, y + 1e-6);
            Assert.InRange(at.Z, z - 1e-6, z + 1e-6);
        }

        private static DxfAlignedDimension[] Dimensions(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfAlignedDimension>().Where(d => !d.IsErased).ToArray();

        private static void Lift(CadCommandSession session, CadDocument document) =>
            Run(
                session,
                "MOVE",
                document
                    .ModelSpace.Block.OfType<DxfPolyline3d>()
                    .Where(p => !p.IsErased)
                    .Select(p => p.Handle)
                    .ToArray(),
                Enter,
                "0,0,0",
                "0,5,0"
            );

        private static void Break(CadCommandSession session, string first, string second) =>
            Run(session, "BREAK", P(20, 0), "F", first, second);

        [Theory]
        // Within the first side.
        [InlineData("40,0,4", "60,0,6", "22 22 22")]
        // At a vertex.
        [InlineData("100,0,10", "100,0,10", "22 22 22")]
        // Across a vertex, which goes: its points are tied no more.
        [InlineData("60,0,6", "125,25,15", "1 1 2")]
        // Two vertices of the last pieces.
        [InlineData("125,25,15", "150,75,10", "2 1 1")]
        public void Break_KeepsTheTiesOfThePointsStillOnAVertex(string first, string second, string expected)
        {
            (CadDocument document, CadCommandSession session, _) = Start();
            DxfAlignedDimension[] made = Sides(session);
            Assert.All(made, d => Assert.Equal(2, Ties(d)));

            Break(session, first, second);

            Assert.Equal(expected.Replace("22", "2"), string.Join(" ", made.Select(Ties)));
            Lift(session, document);
            // The first point is on a vertex of every break, and follows it.
            Near(0, 5, 0, made[0].XLine1Point);
        }

        [Fact]
        public void Break_OfTheStart_TakesTheTieToTheBreakPoint()
        {
            (CadDocument document, CadCommandSession session, _) = Start();
            DxfAlignedDimension[] made = Sides(session);

            Break(session, "0,0,0", "60,0,6");

            Assert.Equal("2 2 2", string.Join(" ", made.Select(Ties)));
            // The point goes to the piece's new first vertex, where AutoCAD 2021 cuts.
            GeoPoint3 cut = document.ModelSpace.Block.OfType<DxfPolyline3d>().Single(p => !p.IsErased).First().Position;
            Near(60, 0, 6, cut);
            Near(cut.X, cut.Y, cut.Z, made[0].XLine1Point);
            Lift(session, document);
            Near(cut.X, cut.Y + 5, cut.Z, made[0].XLine1Point);

            Run(session, "U");
            Run(session, "U");
            made = Dimensions(document);
            Near(0, 0, 0, made[0].XLine1Point);
            Assert.Equal("2 2 2", string.Join(" ", made.Select(Ties)));
        }

        [Fact]
        public void BlockInsertedAndExploded_KeepsTheTies()
        {
            (CadDocument document, CadCommandSession session, string path) = Start();
            DxfAlignedDimension[] made = Sides(session);

            Run(session, "-BLOCK", "K", "0,0,0", new[] { path }.Concat(made.Select(d => d.Handle)).ToArray(), Enter);
            Run(session, "-INSERT", "K", "10,20,0", "1", "1", "0");
            Run(
                session,
                "EXPLODE",
                new[] { document.ModelSpace.Block.OfType<DxfBlockReference>().Single(r => !r.IsErased).Handle },
                Enter
            );

            made = Dimensions(document);
            Assert.Equal("2 2 2", string.Join(" ", made.Select(Ties)));
            Lift(session, document);
            Near(10, 25, 0, made[0].XLine1Point);
            Near(110, 25, 10, made[0].XLine2Point);
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void WBlock_KeepsTheTies(string extension)
        {
            (CadDocument document, CadCommandSession session, string path) = Start();
            DxfAlignedDimension[] made = Sides(session);
            string file = Path.Combine(Path.GetTempPath(), "c32wb-" + Guid.NewGuid().ToString("N") + extension);

            try
            {
                Run(
                    session,
                    "-WBLOCK",
                    file,
                    "",
                    "0,0,0",
                    new[] { path }.Concat(made.Select(d => d.Handle)).ToArray(),
                    Enter
                );

                CadDocument written = CadDocument.Open(file);
                DxfAlignedDimension[] three = Dimensions(written);
                Assert.Equal("2 2 2", string.Join(" ", three.Select(Ties)));
                Lift(Session(written), written);
                Near(0, 5, 0, three[0].XLine1Point);
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Theory]
        [InlineData("COPYCLIP")]
        [InlineData("COPYBASE")]
        public void CopiedAndPastedIntoAnotherDrawing_KeepsTheTies(string copy)
        {
            (CadDocument document, CadCommandSession session, string path) = Start();
            DxfAlignedDimension[] made = Sides(session);
            var clipboard = new CadMemoryClipboard();
            session.Clipboard = clipboard;
            string[] all = new[] { path }.Concat(made.Select(d => d.Handle)).ToArray();

            if (copy == "COPYBASE")
            {
                Run(session, copy, "0,0,0", all, Enter);
            }
            else
            {
                Run(session, copy, all, Enter);
            }

            CadDocument other = Blank();
            CadCommandSession there = Session(other);
            there.Clipboard = clipboard;
            Run(there, "PASTECLIP", "20,10");

            DxfAlignedDimension[] three = Dimensions(other);
            Assert.Equal("2 2 2", string.Join(" ", three.Select(Ties)));
            GeoPoint3 first = three[0].XLine1Point;
            Lift(there, other);
            Near(first.X, first.Y + 5, first.Z, three[0].XLine1Point);
        }

        [Fact]
        public void PastedAsABlockAndExploded_KeepsTheTies()
        {
            (CadDocument document, CadCommandSession session, string path) = Start();
            DxfAlignedDimension[] made = Sides(session);
            var clipboard = new CadMemoryClipboard();
            session.Clipboard = clipboard;
            Run(session, "COPYBASE", "0,0,0", new[] { path }.Concat(made.Select(d => d.Handle)).ToArray(), Enter);
            CadDocument other = Blank();
            CadCommandSession there = Session(other);
            there.Clipboard = clipboard;
            Run(there, "PASTEBLOCK", "10,20");
            Run(there, "EXPLODE", new[] { other.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle }, Enter);

            DxfAlignedDimension[] three = Dimensions(other);
            Assert.Equal("2 2 2", string.Join(" ", three.Select(Ties)));
            Lift(there, other);
            Near(10, 25, 0, three[0].XLine1Point);
        }

        [Fact]
        public void AVertexOfAPolylineInABlockAtAHeight_IsTiedAndFollowsTheBlock()
        {
            (CadDocument document, CadCommandSession session, string path) = Start();
            Run(session, "-BLOCK", "H", "0,0,0", new[] { path }, Enter);
            Run(session, "-INSERT", "H", "0,0,50", "1", "1", "0");
            DxfAlignedDimension made = Made(session, P(0, 0), P(100, 0), P(50, -30));

            Assert.Equal(2, Ties(made));
            Near(100, 0, 60, made.XLine2Point);
            Run(
                session,
                "MOVE",
                new[] { document.ModelSpace.Block.OfType<DxfBlockReference>().Single(r => !r.IsErased).Handle },
                Enter,
                "0,0,0",
                "0,7,0"
            );
            Near(100, 7, 60, made.XLine2Point);
        }
    }
}
