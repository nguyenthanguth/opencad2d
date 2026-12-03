using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Object snaps on a clipped block reference (XCLIP), pinned to AutoCAD 2021 (accoreconsole, VIEWSIZE=370,
    /// SCREENSIZE=942x534, APERTURE=10 -> world aperture 6.93): the clip frame itself is never snapped to regardless of
    /// XCLIPFRAME; an entity or segment whose visible part does not meet the aperture is never snapped to even when the
    /// aperture meets the clip boundary; and a crossing entity whose visible part meets the aperture snaps to its true
    /// geometric snap points (including an endpoint, midpoint, intersection or centre lying outside the clip), never to
    /// where the entity meets the clip edge.
    /// </summary>
    public class ObjectSnapXClipTests
    {
        private const double Aperture = 6.9;

        private static ObjectSnap Snaps(CadSnapModes modes) => new ObjectSnap(Tight) { Modes = modes };

        private static void Snapped(CadSnapResult result, CadSnapKind kind, double x, double y)
        {
            Assert.Equal(kind, result.Kind);
            Near(P(x, y), result.Point, 1E-6);
        }

        private static CadDocument ClippedBlock(
            out CadCommandSession session,
            out string handle,
            params DxfEntity[] entities
        )
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B1", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);

            foreach (DxfEntity entity in entities)
            {
                block.AppendEntity(entity);
            }

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            handle = insert.Handle;
            CadDocument document = CadDocument.From(database, "xclip-snap.dxf");
            session = Session(document);
            Run(session, "XCLIP", new[] { handle }, Enter, "New boundary", "Rectangular", P(0, 0), P(100, 350));
            return document;
        }

        [Fact]
        public void TheClipFrameItself_IsNeverSnappedTo_RegardlessOfXclipframe()
        {
            CadDocument document = ClippedBlock(
                out CadCommandSession session,
                out _,
                new DxfLine(new GeoPoint3(10, 50, 0), new GeoPoint3(120, 50, 0))
            );

            foreach (string frame in new[] { "0", "1", "2" })
            {
                Run(session, "XCLIPFRAME", frame);
                PickIndex index = document.GetPickIndex(document.ModelSpace);

                // Corner and edge of the clip frame give nothing.
                Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(100, 0), Aperture).Kind);
                Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(index, P(100, 100), Aperture).Kind);

                // Where the line crosses the clip edge gives no intersection.
                Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Intersection).Snap(index, P(99, 50), Aperture).Kind);
            }
        }

        [Fact]
        public void ACrossingLineWhoseVisiblePartIsInTheAperture_SnapsToItsRealEndpointsMidpointAndNearest_AsAutoCadDoes()
        {
            CadDocument document = ClippedBlock(
                out _,
                out _,
                new DxfLine(new GeoPoint3(10, 80, 0), new GeoPoint3(102, 80, 0)),
                new DxfLine(new GeoPoint3(90, 140, 0), new GeoPoint3(114, 140, 0)),
                new DxfLine(new GeoPoint3(83, 170, 0), new GeoPoint3(123, 190, 0)),
                new DxfLine(new GeoPoint3(83, 190, 0), new GeoPoint3(123, 170, 0))
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // Cursor inside clip near the edge: real endpoint (102, 80) outside the clip wins, not the clip edge (100, 80).
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(99, 80), Aperture), CadSnapKind.Endpoint, 102, 80);
            Snapped(
                Snaps(CadSnapModes.Endpoint | CadSnapModes.Nearest).Snap(index, P(99, 80), Aperture),
                CadSnapKind.Endpoint,
                102,
                80
            );
            Snapped(Snaps(CadSnapModes.Nearest).Snap(index, P(99, 80), Aperture), CadSnapKind.Nearest, 99, 80);

            // Cursor just outside the clip while the aperture still meets the visible part (x <= 100).
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(102, 80), Aperture), CadSnapKind.Endpoint, 102, 80);
            Snapped(Snaps(CadSnapModes.Nearest).Snap(index, P(102, 80), Aperture), CadSnapKind.Nearest, 102, 80);
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(105, 80), Aperture), CadSnapKind.Endpoint, 102, 80);

            // Cursor 8 units outside the clip: aperture [101.1, 114.9] reaches hidden end (102, 80) but misses the visible part.
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(108, 80), Aperture).Kind);

            // Hidden midpoint (102, 140) and hidden intersection (103, 180) of crossing lines whose visible parts are in the aperture.
            Snapped(Snaps(CadSnapModes.Midpoint).Snap(index, P(99, 140), Aperture), CadSnapKind.Midpoint, 102, 140);
            Snapped(Snaps(CadSnapModes.Midpoint).Snap(index, P(102, 140), Aperture), CadSnapKind.Midpoint, 102, 140);
            Snapped(
                Snaps(CadSnapModes.Intersection).Snap(index, P(99, 180), Aperture),
                CadSnapKind.Intersection,
                103,
                180
            );
            Snapped(
                Snaps(CadSnapModes.Intersection).Snap(index, P(103, 180), Aperture),
                CadSnapKind.Intersection,
                103,
                180
            );
        }

        [Fact]
        public void EntitiesCompletelyOutsideTheClip_AreNeverSnappedTo_EvenFromInsideTheClipEdge()
        {
            CadDocument document = ClippedBlock(
                out _,
                out _,
                new DxfLine(new GeoPoint3(102, 50, 0), new GeoPoint3(102, 90, 0)),
                new DxfLine(new GeoPoint3(10, 80, 0), new GeoPoint3(102, 80, 0)),
                new DxfDBPoint(new GeoPoint3(95, 20, 0)),
                new DxfDBPoint(new GeoPoint3(103, 30, 0))
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // Hidden vertical line at x = 102 is within aperture 6.9 of cursor inside clip at x = 99, yet never snapped to.
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(index, P(99, 65), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Midpoint).Snap(index, P(99, 70), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(99, 52), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Intersection).Snap(index, P(99, 80), Aperture).Kind);

            // Hidden POINT at (103, 30) gives no node from inside or outside; visible POINT at (95, 20) gives its node.
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Node).Snap(index, P(99, 30), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Node).Snap(index, P(103, 30), Aperture).Kind);
            Snapped(Snaps(CadSnapModes.Node).Snap(index, P(95, 20), Aperture), CadSnapKind.Node, 95, 20);
        }

        [Fact]
        public void AHiddenBranchOfACrossingPolyline_IsNotSnappedToWhenNoVisibleSegmentIsInTheAperture()
        {
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(50, 200), 0, 0, 0);
            polyline.AddVertexAt(1, new GeoPoint2(50, 10), 0, 0, 0);
            polyline.AddVertexAt(2, new GeoPoint2(102, 10), 0, 0, 0);
            polyline.AddVertexAt(3, new GeoPoint2(102, 100), 0, 0, 0);
            CadDocument document = ClippedBlock(out _, out _, polyline);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // Hidden vertical segment (102, 10)-(102, 100) and its hidden end (102, 100) give nothing from inside the clip.
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(index, P(99, 60), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(99, 98), Aperture).Kind);

            // Visible branch at x = 50 snaps as usual.
            Snapped(Snaps(CadSnapModes.Nearest).Snap(index, P(50, 60), Aperture), CadSnapKind.Nearest, 50, 60);
        }

        [Fact]
        public void AClippedCircle_SnapsToItsCenterAndQuadrantsFromTheVisibleArcAlone()
        {
            CadDocument document = ClippedBlock(
                out _,
                out _,
                new DxfCircle(new GeoPoint3(103, 250, 0), new GeoVector3(0, 0, 1), 15.0),
                new DxfCircle(new GeoPoint3(95, 290, 0), new GeoVector3(0, 0, 1), 15.0)
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // C1 (centre outside clip at (103, 250), visible arc at x = 88..100): visible arc yields centre and quadrants.
            Snapped(Snaps(CadSnapModes.Center).Snap(index, P(88, 250), Aperture), CadSnapKind.Center, 103, 250);
            Snapped(Snaps(CadSnapModes.Quadrant).Snap(index, P(88, 250), Aperture), CadSnapKind.Quadrant, 88, 250);
            Snapped(Snaps(CadSnapModes.Quadrant).Snap(index, P(99, 264), Aperture), CadSnapKind.Quadrant, 103, 265);

            // C1 away from visible arc (near hidden centre or on hidden right arc): nothing.
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Center).Snap(index, P(99, 250), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Center).Snap(index, P(103, 250), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Center).Snap(index, P(118, 250), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Quadrant).Snap(index, P(118, 250), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(index, P(118, 250), Aperture).Kind);

            // C2 (centre inside clip at (95, 290), hidden right arc at x = 110): visible left arc snaps; hidden right arc does not.
            Snapped(Snaps(CadSnapModes.Center).Snap(index, P(80, 290), Aperture), CadSnapKind.Center, 95, 290);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Center).Snap(index, P(105, 290), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Quadrant).Snap(index, P(105, 290), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(index, P(105, 290), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Center).Snap(index, P(110, 290), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Quadrant).Snap(index, P(110, 290), Aperture).Kind);
        }

        [Fact]
        public void AnInvertedClipAndANestedClip_FollowTheVisibleRegion()
        {
            CadDocument inverted = ClippedBlock(
                out CadCommandSession invSession,
                out string invHandle,
                new DxfLine(new GeoPoint3(10, 80, 0), new GeoPoint3(102, 80, 0)),
                new DxfLine(new GeoPoint3(102, 50, 0), new GeoPoint3(102, 90, 0))
            );
            Run(
                invSession,
                "XCLIP",
                new[] { invHandle },
                Enter,
                "New boundary",
                "Yes",
                "Invert clip",
                "Rectangular",
                P(0, 0),
                P(100, 350)
            );
            PickIndex invIndex = inverted.GetPickIndex(inverted.ModelSpace);

            // Inside [0, 100] is now hidden; outside at x = 102 is visible.
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(invIndex, P(50, 80), Aperture).Kind);
            Snapped(Snaps(CadSnapModes.Nearest).Snap(invIndex, P(102, 65), Aperture), CadSnapKind.Nearest, 102, 65);
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(invIndex, P(99, 80), Aperture), CadSnapKind.Endpoint, 102, 80);

            // Nested clip: inner block clipped to [0, 80], outer block clipped to [0, 40]. Line at x = 42 is hidden by parent clip.
            var database = new DxfDatabase("AC1027");
            var innerBlock = new DxfBlockTableRecord { Name = "INNER", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(innerBlock);
            innerBlock.AppendEntity(new DxfLine(new GeoPoint3(42, 10, 0), new GeoPoint3(42, 90, 0)));
            innerBlock.AppendEntity(new DxfLine(new GeoPoint3(20, 10, 0), new GeoPoint3(20, 90, 0)));
            var outerBlock = new DxfBlockTableRecord { Name = "OUTER", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(outerBlock);
            var innerInsert = new DxfBlockReference(new GeoPoint3(0, 0, 0), innerBlock);
            outerBlock.AppendEntity(innerInsert);
            innerInsert.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(80, 100) }, GeoTransform3.Identity);
            var outerInsert = new DxfBlockReference(new GeoPoint3(0, 0, 0), outerBlock);
            database.ModelSpace.AppendEntity(outerInsert);
            CadDocument nested = CadDocument.From(database, "nested-xclip-snap.dxf");
            CadCommandSession nestedSession = Session(nested);
            Run(
                nestedSession,
                "XCLIP",
                new[] { outerInsert.Handle },
                Enter,
                "New boundary",
                "Rectangular",
                P(0, 0),
                P(40, 100)
            );
            PickIndex nestedIndex = nested.GetPickIndex(nested.ModelSpace);

            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(nestedIndex, P(39, 50), Aperture).Kind);
            Snapped(Snaps(CadSnapModes.Nearest).Snap(nestedIndex, P(20, 50), Aperture), CadSnapKind.Nearest, 20, 50);
        }

        [Fact]
        public void AClippedRay_SnapsOnlyWhereItsVisiblePortionMeetsTheAperture()
        {
            CadDocument document = ClippedBlock(
                out _,
                out _,
                new DxfRay { BasePoint = new GeoPoint3(102, 50, 0), UnitDir = new GeoVector3(1, 0, 0) },
                new DxfRay { BasePoint = new GeoPoint3(20, 80, 0), UnitDir = new GeoVector3(1, 0, 0) }
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Equal(
                CadSnapKind.None,
                Snaps(CadSnapModes.Endpoint | CadSnapModes.Nearest).Snap(index, P(99, 50), Aperture).Kind
            );
            Snapped(Snaps(CadSnapModes.Nearest).Snap(index, P(50, 80), Aperture), CadSnapKind.Nearest, 50, 80);
        }

        [Fact]
        public void ASegmentOrArcStraddlingANarrowClipStrip_IsStillSnappedTo()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "STRIP", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)));
            block.AppendEntity(new DxfCircle(new GeoPoint3(50, 100, 0), new GeoVector3(0, 0, 1), 20.0));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(database, "strip-xclip-snap.dxf");
            CadCommandSession session = Session(document);

            // Narrow vertical strip x in [49, 51]: cursor at (45, 50) with aperture 10 has foot (45, 50) and both chord
            // ends (35, 50) and (55, 50) outside the strip, yet the chord crosses [49, 51].
            Run(session, "XCLIP", new[] { insert.Handle }, Enter, "New boundary", "Rectangular", P(49, 0), P(51, 200));
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Snapped(Snaps(CadSnapModes.Nearest).Snap(index, P(45, 50), 10.0), CadSnapKind.Nearest, 45, 50);

            // On the circle (50, 100) r=20, top arc crosses [49, 51] near (50, 120). Cursor at (44, 119) with aperture 10
            // has nearest point outside [49, 51] while the aperture span crosses the visible top strip.
            Snapped(Snaps(CadSnapModes.Center).Snap(index, P(44, 119), 10.0), CadSnapKind.Center, 50, 100);
        }

        [Fact]
        public void InsertionSnapOnAClippedBlock_StillFindsTheBasePointFromHiddenLinesNearTheClipAndFromTheFrame()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B5", Origin = new GeoPoint3(50, 50, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(10, 80, 0), new GeoPoint3(96, 80, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(102, 50, 0), new GeoPoint3(102, 90, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(104, 100, 0), new GeoPoint3(104, 140, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(110, 160, 0), new GeoPoint3(110, 200, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(50, 50, 0), block);
            database.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(database, "xclip-ins-snap.dxf");
            CadCommandSession session = Session(document);
            Run(session, "XCLIP", new[] { insert.Handle }, Enter, "New boundary", "Rectangular", P(0, 0), P(100, 350));

            // XCLIPFRAME=2 (default): INS succeeds on visible line, on hidden lines whose aperture meets the clip,
            // and on the frame itself; fails when the aperture box misses the clip.
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(50, 80), Aperture), CadSnapKind.Insertion, 50, 50);
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(102, 65), Aperture), CadSnapKind.Insertion, 50, 50);
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(104, 120), Aperture), CadSnapKind.Insertion, 50, 50);
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(100, 300), Aperture), CadSnapKind.Insertion, 50, 50);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Insertion).Snap(index, P(110, 180), Aperture).Kind);

            // XCLIPFRAME=0: INS still succeeds on the hidden clip frame and within aperture of it (probe4/probe5/probe_p11).
            Run(session, "XCLIPFRAME", "0");
            index = document.GetPickIndex(document.ModelSpace);
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(102, 65), Aperture), CadSnapKind.Insertion, 50, 50);
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(104, 120), Aperture), CadSnapKind.Insertion, 50, 50);
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(100, 300), Aperture), CadSnapKind.Insertion, 50, 50);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Insertion).Snap(index, P(110, 180), Aperture).Kind);
        }

        [Fact]
        public void AtXclipframeZero_InsertionSnapsOnTheHiddenClipFrame_WhileEveryOtherModeReturnsNone()
        {
            // Pinned against AutoCAD 2021 (accoreconsole, VIEWSIZE=370, SCREENSIZE=942x534, APERTURE=10 -> world ~6.93):
            // at XCLIPFRAME=0, INS snaps on the hidden clip frame (including wholly hidden and inverted clips), while
            // END, MID, NEA, INT, APP, GCE, PER, CEN, NOD, QUA and TAN all return none on the hidden frame.
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B11", Origin = new GeoPoint3(50, 50, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(10, 80, 0), new GeoPoint3(96, 80, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(10, 50, 0), new GeoPoint3(120, 50, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(50, 50, 0), block);
            database.ModelSpace.AppendEntity(insert);

            // Loose line crossing the clip edge x=100 at (100, 220).
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(80, 220, 0), new GeoPoint3(120, 220, 0)));

            // Block whose geometry is wholly hidden outside its clip [200,0]..[280,100].
            var emptyBlock = new DxfBlockTableRecord { Name = "B11EMPTY", Origin = new GeoPoint3(250, 50, 0) };
            database.BlockTable.Add(emptyBlock);
            emptyBlock.AppendEntity(new DxfLine(new GeoPoint3(300, 10, 0), new GeoPoint3(320, 10, 0)));
            var emptyInsert = new DxfBlockReference(new GeoPoint3(250, 50, 0), emptyBlock);
            database.ModelSpace.AppendEntity(emptyInsert);

            // Inverted-clip block.
            var invBlock = new DxfBlockTableRecord { Name = "B11INV", Origin = new GeoPoint3(250, 250, 0) };
            database.BlockTable.Add(invBlock);
            invBlock.AppendEntity(new DxfLine(new GeoPoint3(210, 250, 0), new GeoPoint3(230, 250, 0)));
            var invInsert = new DxfBlockReference(new GeoPoint3(250, 250, 0), invBlock);
            database.ModelSpace.AppendEntity(invInsert);

            CadDocument document = CadDocument.From(database, "xclip-hidden-frame-snap.dxf");
            CadCommandSession session = Session(document);
            Run(session, "XCLIP", new[] { insert.Handle }, Enter, "New boundary", "Rectangular", P(0, 0), P(100, 350));
            Run(
                session,
                "XCLIP",
                new[] { emptyInsert.Handle },
                Enter,
                "New boundary",
                "Rectangular",
                P(200, 0),
                P(280, 100)
            );
            Run(
                session,
                "XCLIP",
                new[] { invInsert.Handle },
                Enter,
                "New boundary",
                "Invert clip",
                "Rectangular",
                P(200, 200),
                P(280, 300)
            );
            Run(session, "XCLIPFRAME", "0");
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // INS answers on the hidden frame edge, corner, and within aperture inside or outside the edge.
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(100, 300), Aperture), CadSnapKind.Insertion, 50, 50);
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(100, 0), Aperture), CadSnapKind.Insertion, 50, 50);
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(104, 300), Aperture), CadSnapKind.Insertion, 50, 50);
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(96, 300), Aperture), CadSnapKind.Insertion, 50, 50);
            Snapped(
                Snaps(CadSnapModes.All | CadSnapModes.Insertion).Snap(index, P(100, 300), Aperture),
                CadSnapKind.Insertion,
                50,
                50
            );

            // INS returns none past the aperture and in empty clip interior far from the frame.
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Insertion).Snap(index, P(112, 300), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Insertion).Snap(index, P(50, 300), Aperture).Kind);

            // Every other snap mode returns none on the hidden frame.
            CadSnapModes nonIns =
                CadSnapModes.All | CadSnapModes.Node | CadSnapModes.GeometricCenter | CadSnapModes.ApparentIntersection;
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(100, 0), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(100, 300), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Midpoint).Snap(index, P(100, 175), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(index, P(100, 300), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Intersection).Snap(index, P(100, 50), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Intersection).Snap(index, P(100, 220), Aperture).Kind);
            Assert.Equal(
                CadSnapKind.ExtendedApparentIntersection,
                Snaps(CadSnapModes.ApparentIntersection).Snap(index, P(100, 220), Aperture).Kind
            );
            Assert.Equal(
                CadSnapKind.None,
                Snaps(CadSnapModes.ApparentIntersection).Snap(index, P(100, 300), Aperture).Kind
            );
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.GeometricCenter).Snap(index, P(50, 175), Aperture).Kind);
            Assert.Equal(
                CadSnapKind.None,
                Snaps(CadSnapModes.Perpendicular).Snap(index, P(100, 300), Aperture, P(50, 300)).Kind
            );
            Assert.Equal(CadSnapKind.None, Snaps(nonIns).Snap(index, P(100, 300), Aperture, P(50, 300)).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(nonIns).Snap(index, P(100, 0), Aperture, P(50, 300)).Kind);

            // Wholly hidden clipped block: INS snaps on its hidden frame, non-INS returns none.
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(280, 50), Aperture), CadSnapKind.Insertion, 250, 50);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(280, 0), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(index, P(280, 50), Aperture).Kind);

            // Inverted clipped block: INS snaps on its hidden frame, non-INS returns none.
            Snapped(Snaps(CadSnapModes.Insertion).Snap(index, P(280, 250), Aperture), CadSnapKind.Insertion, 250, 250);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(280, 200), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(index, P(280, 250), Aperture).Kind);

            // Viewport-frozen layer suppresses INS on the hidden frame just as on visible items.
            ObjectSnap hiddenLayerSnap = Snaps(CadSnapModes.Insertion);
            hiddenLayerSnap.HiddenLayers = new System.Collections.Generic.HashSet<string>(
                System.StringComparer.OrdinalIgnoreCase
            )
            {
                "0",
            };
            Assert.Equal(CadSnapKind.None, hiddenLayerSnap.Snap(index, P(100, 300), Aperture).Kind);

            // Nested clipped block at XCLIPFRAME=0: outer hidden frame snaps INS; inner hidden frame outside the outer
            // clip does not.
            var nestedDb = new DxfDatabase("AC1027");
            var innerBlock = new DxfBlockTableRecord { Name = "INNER", Origin = new GeoPoint3(0, 0, 0) };
            nestedDb.BlockTable.Add(innerBlock);
            innerBlock.AppendEntity(new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(20, 10, 0)));
            var outerBlock = new DxfBlockTableRecord { Name = "OUTER", Origin = new GeoPoint3(15, 25, 0) };
            nestedDb.BlockTable.Add(outerBlock);
            var innerInsert = new DxfBlockReference(new GeoPoint3(0, 0, 0), innerBlock);
            outerBlock.AppendEntity(innerInsert);
            innerInsert.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(80, 100) }, GeoTransform3.Identity);
            var outerInsert = new DxfBlockReference(new GeoPoint3(15, 25, 0), outerBlock);
            nestedDb.ModelSpace.AppendEntity(outerInsert);
            CadDocument nestedDoc = CadDocument.From(nestedDb, "nested-hidden-frame-ins.dxf");
            CadCommandSession nestedSession = Session(nestedDoc);
            Run(
                nestedSession,
                "XCLIP",
                new[] { outerInsert.Handle },
                Enter,
                "New boundary",
                "Rectangular",
                P(0, 0),
                P(40, 100)
            );
            Run(nestedSession, "XCLIPFRAME", "0");
            PickIndex nestedIndex = nestedDoc.GetPickIndex(nestedDoc.ModelSpace);

            Snapped(
                Snaps(CadSnapModes.Insertion).Snap(nestedIndex, P(40, 60), Aperture),
                CadSnapKind.Insertion,
                15,
                25
            );
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Insertion).Snap(nestedIndex, P(80, 60), Aperture).Kind);
        }

        [Fact]
        public void AHiddenPolylineSegmentCloserThanACrossingSegment_DoesNotBeatTheCrossingSegment()
        {
            // Probe 5 polyline: (90,245)-(99,245)-(104,245)-(104,260), clip x <= 100.
            // Cursor at (102, 249) is 2 units from the hidden vertical segment (104,245)-(104,260) and 4 units from the
            // crossing segment (99,245)-(104,245): AutoCAD snaps to the crossing segment only.
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(90, 245), 0, 0, 0);
            polyline.AddVertexAt(1, new GeoPoint2(99, 245), 0, 0, 0);
            polyline.AddVertexAt(2, new GeoPoint2(104, 245), 0, 0, 0);
            polyline.AddVertexAt(3, new GeoPoint2(104, 260), 0, 0, 0);
            CadDocument document = ClippedBlock(out _, out _, polyline);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Snapped(Snaps(CadSnapModes.Midpoint).Snap(index, P(102, 249), Aperture), CadSnapKind.Midpoint, 101.5, 245);
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(102, 249), Aperture), CadSnapKind.Endpoint, 104, 245);
            Snapped(Snaps(CadSnapModes.Nearest).Snap(index, P(102, 249), Aperture), CadSnapKind.Nearest, 102, 245);
        }
    }
}
