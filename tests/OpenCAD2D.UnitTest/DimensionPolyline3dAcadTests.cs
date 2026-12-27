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
    /// Associative dimensions on the vertices of a 3D polyline, as AutoCAD 2021 (accoreconsole, 2026-12-27): tied by the
    /// vertex a segment starts at, following a moved vertex, a copy and U.
    /// </summary>
    public sealed class DimensionPolyline3dAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession, DxfPolyline3d) Start()
        {
            CadDocument document = Blank();
            CadCommandSession session = Run(Session(document), "3DPOLY", "0,0,0", "100,0,10", "150,50,20", Enter);
            return (document, session, document.ModelSpace.Block.OfType<DxfPolyline3d>().Single());
        }

        private static void Snap(CadCommandSession session, CadSnapModes mode, GeoPoint2 cursor)
        {
            var snaps = new ObjectSnap(Tight) { Modes = mode };
            CadSnapResult result = snaps.Snap(
                session.Document.GetPickIndex(session.Document.ModelSpace),
                cursor,
                3.0,
                session.Prompt.BasePoint,
                session.Prompt.SnapFrom
            );
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        private static DxfAlignedDimension Snapped(CadCommandSession session)
        {
            Run(session, "DIMALIGNED");
            Snap(session, CadSnapModes.Endpoint, P(1, 0));
            Snap(session, CadSnapModes.Endpoint, P(99, 0));
            Run(session, P(50, -30));
            return session.Document.ModelSpace.Block.OfType<DxfAlignedDimension>().Last(d => !d.IsErased);
        }

        private static void Near(double x, double y, double z, GeoPoint3 at)
        {
            Assert.InRange(at.X, x - 1e-6, x + 1e-6);
            Assert.InRange(at.Y, y - 1e-6, y + 1e-6);
            Assert.InRange(at.Z, z - 1e-6, z + 1e-6);
        }

        [Fact]
        public void ADimensionSnappedToTwoVertices_FollowsAStretchedOne_AndUBringsItBack()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline3d _) = Start();
            DxfAlignedDimension made = Snapped(session);
            Assert.NotNull(made.DimAssoc);
            Assert.Equal(2, made.DimAssoc.PointReferences.Count);

            Run(session, "STRETCH", "C", P(110, -10), P(90, 10), Enter, P(0, 0), P(0, -15));
            Near(100, -15, 10, made.XLine2Point);
            Assert.Contains(made.DimBlock.OfType<DxfMText>(), t =>
                !t.IsErased && t.Contents.Replace(',', '.').Contains("101.12")
            );

            Run(session, "U");
            made = document.ModelSpace.Block.OfType<DxfAlignedDimension>().Single(d => !d.IsErased);
            Near(100, 0, 10, made.XLine2Point);
            Run(session, "REDO");
            made = document.ModelSpace.Block.OfType<DxfAlignedDimension>().Single(d => !d.IsErased);
            Near(100, -15, 10, made.XLine2Point);
        }

        [Fact]
        public void ADimensionOfASelectedSegment_IsTiedToIt()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline3d path) = Start();
            Run(session, "DIMALIGNED", Enter);
            Run(session, P(125, 25));
            Run(session, P(100, 60));

            DxfAlignedDimension made = document.ModelSpace.Block.OfType<DxfAlignedDimension>().Single();
            Near(100, 0, 10, made.XLine1Point);
            Near(150, 50, 20, made.XLine2Point);
            Assert.Equal(2, made.DimAssoc.PointReferences.Count);
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void TheTieOutlivesSaveAndOpen_AndACopyFollowsItsOwnVertex(string extension)
        {
            (CadDocument document, CadCommandSession session, DxfPolyline3d path) = Start();
            DxfAlignedDimension made = Snapped(session);
            string file = Path.Combine(Path.GetTempPath(), "c28p3d-" + Guid.NewGuid().ToString("N") + extension);

            try
            {
                document.SaveAs(file, "AC1032", null);
                CadDocument again = CadDocument.Open(file);
                CadCommandSession other = Session(again);
                Run(
                    other,
                    "COPY",
                    again.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray(),
                    Enter,
                    P(0, 0),
                    P(0, 200),
                    Enter
                );
                Run(other, "STRETCH", "C", P(110, 190), P(90, 210), Enter, P(0, 0), P(0, -15));

                DxfAlignedDimension[] two = again.ModelSpace.Block.OfType<DxfAlignedDimension>().ToArray();
                Assert.Equal(2, two.Length);
                Near(100, 0, 10, two[0].XLine2Point);
                Near(100, 185, 10, two[1].XLine2Point);
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void AVertexPutIn_LeavesEachTieOnTheVertexItNamed()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline3d path) = Start();
            Run(session, "DIMALIGNED");
            Snap(session, CadSnapModes.Endpoint, P(150, 50));
            Snap(session, CadSnapModes.Endpoint, P(99, 0));
            Run(session, P(160, -10));
            DxfAlignedDimension made = document.ModelSpace.Block.OfType<DxfAlignedDimension>().Single();

            Run(session, "PEDIT", P(50, 0), "E", "I", "50,-10,0", "X", Enter);
            Run(session, "MOVE", new[] { path.Handle }, Enter, "0,0,0", "0,5,0");

            Near(150, 55, 20, made.XLine1Point);
            Near(50, -5, 0, made.XLine2Point);
        }

        [Fact]
        public void AVertexTakenOut_LeavesTheTiesOfTheOthersOnThem()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline3d path) = Start();
            DxfAlignedDimension made = Snapped(session);

            // From the first vertex straight to the third: AutoCAD 2021 then runs the dimension of the first side to it.
            Run(session, "PEDIT", P(50, 0), "E", "S", "N", "N", "G", "X", Enter);
            Run(session, "MOVE", new[] { path.Handle }, Enter, "0,0,0", "0,5,0");

            Near(0, 5, 0, made.XLine1Point);
            Near(150, 55, 20, made.XLine2Point);
        }

        [Fact]
        public void AVertexTakenOut_DoesNotMoveTheTieOfALaterSideToAnother()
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
            DxfPolyline3d path = document.ModelSpace.Block.OfType<DxfPolyline3d>().Single();
            Run(session, "DIMALIGNED");
            Snap(session, CadSnapModes.Endpoint, P(150, 50));
            Snap(session, CadSnapModes.Endpoint, P(150, 99));
            Run(session, P(180, 75));
            DxfAlignedDimension made = document.ModelSpace.Block.OfType<DxfAlignedDimension>().Single();

            // The vertex its first point was named by goes: AutoCAD 2021 leaves that point, and the other on its vertex.
            Run(session, "PEDIT", P(50, 0), "E", "S", "N", "N", "G", "X", Enter);
            Run(session, "MOVE", new[] { path.Handle }, Enter, "0,0,0", "0,5,0");

            Near(150, 50, 20, made.XLine1Point);
            Near(150, 105, 0, made.XLine2Point);
        }

        [Fact]
        public void ThePolylineErased_LeavesTheDimensionAsItWas_TiedToNothing()
        {
            (CadDocument _, CadCommandSession session, DxfPolyline3d path) = Start();
            DxfAlignedDimension made = Snapped(session);
            Run(session, "ERASE", new[] { path.Handle }, Enter);

            Assert.Null(made.DimAssoc);
            Near(100, 0, 10, made.XLine2Point);
        }
    }
}
