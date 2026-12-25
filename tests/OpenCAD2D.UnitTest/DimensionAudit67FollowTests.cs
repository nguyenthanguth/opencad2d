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
    /// Regression tests for audit67 package da67b (rows 2, 3, 4, 5, 8, 13): how associative dimensions follow edits,
    /// verified against AutoCAD 2021 headless accoreconsole transcripts.
    /// </summary>
    public class DimensionAudit67FollowTests
    {
        private static readonly ObjectSnap Snaps = new ObjectSnap(Tolerance.Default)
        {
            Modes =
                CadSnapModes.Endpoint
                | CadSnapModes.Midpoint
                | CadSnapModes.Center
                | CadSnapModes.Quadrant
                | CadSnapModes.Intersection,
        };

        private static void Snap(CadCommandSession session, GeoPoint2 cursor)
        {
            CadSnapResult result = Snaps.Snap(session.Document.GetPickIndex(session.Document.ModelSpace), cursor, 2.0);
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        private static string Words(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().Single(m => !m.IsErased).Contents;

        private static List<string> CaptureOutput(CadCommandSession session, Action action)
        {
            int mark = session.History.Count;
            action();
            return session.History.Skip(mark).ToList();
        }

        [Fact]
        public void Row2_StretchOneOriginOfDimLinear_KeepsOtherOriginTied_AndWritesExtensionDisassociated()
        {
            // AutoCAD 2021 (p2a-edits.utf8.txt:400-425): STRETCH one origin of DIMLINEAR (without the line) by (0,15)
            // writes "Dimension extension disassociated." and keeps assoc90=2 (point 1 still tied to the line).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 100), P(100, 100), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "DIMLINEAR");
            Snap(session, P(0.3, 100.2));
            Snap(session, P(99.7, 100.2));
            Run(session, P(50, 120));
            string dimHandle = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;
            Assert.Equal(3, Entity<DxfRotatedDimension>(document, dimHandle).DimAssoc.AssociativityFlags);

            List<string> lines = CaptureOutput(session, () =>
                Run(session, "STRETCH", "C", P(-5, 95), P(5, 105), "R", new[] { line }, Enter, P(0, 0), P(0, 15))
            );

            var dim = Entity<DxfRotatedDimension>(document, dimHandle);
            Near(new GeoPoint3(0, 115, 0), dim.XLine1Point);
            Near(new GeoPoint3(100, 100, 0), dim.XLine2Point);
            Assert.NotNull(dim.DimAssoc);
            Assert.Equal(2, dim.DimAssoc.AssociativityFlags);
            Assert.Contains("Dimension extension disassociated.", lines);

            // Moving the line still moves the remaining tied origin (point 1) while point 0 stays put.
            document.Selection.Set(new[] { line });
            Run(session, "MOVE", P(0, 0), P(0, 20));
            dim = Entity<DxfRotatedDimension>(document, dimHandle);
            Near(new GeoPoint3(0, 115, 0), dim.XLine1Point);
            Near(new GeoPoint3(100, 120, 0), dim.XLine2Point);
            Assert.Equal(2, dim.DimAssoc.AssociativityFlags);
        }

        [Fact]
        public void Row2_GripDragOneOriginOfDimLinear_KeepsOtherOriginTied()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 100), P(100, 100), Enter);
            Run(session, "DIMLINEAR");
            Snap(session, P(0.3, 100.2));
            Snap(session, P(99.7, 100.2));
            Run(session, P(50, 120));
            string dimHandle = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;

            CadEditResult result = document.GripDrag(dimHandle, 0, P(0, 115));

            Assert.True(result.Succeeded);
            var dim = Entity<DxfRotatedDimension>(document, dimHandle);
            Near(new GeoPoint3(0, 115, 0), dim.XLine1Point);
            Near(new GeoPoint3(100, 100, 0), dim.XLine2Point);
            Assert.NotNull(dim.DimAssoc);
            Assert.Equal(2, dim.DimAssoc.AssociativityFlags);
            Assert.Contains("Dimension extension disassociated.", result.Notices);
        }

        [Fact]
        public void Row8_MoveDimAlone_EraseTiedLines_AndExplodePolyline_WriteAutoCadDisassociationNotices()
        {
            // AutoCAD 2021 (p2a-edits:390, p2b-modify:702-703,729, p3c-trans-update:749, probe-model:93):
            // - All ties dropped: "Dimension disassociated."
            // - 1 tie dropped with >=1 remaining: "Dimension extension disassociated."
            // - N>1 ties dropped with >=1 remaining: "<N> dimension extensions disassociated."
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // 1. MOVE dim alone -> "Dimension disassociated."
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            Run(session, "DIMLINEAR");
            Snap(session, P(0.2, 0.1));
            Snap(session, P(99.8, 0.1));
            Run(session, P(50, 15));
            string dMove = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;
            document.Selection.Set(new[] { dMove });
            List<string> moveOut = CaptureOutput(session, () => Run(session, "MOVE", P(0, 0), P(0, 10)));
            Assert.Null(Entity<DxfRotatedDimension>(document, dMove).DimAssoc);
            Assert.Contains("Dimension disassociated.", moveOut);

            // 2. ERASE line tied to both ends of dBoth, 1 end of dOne, and 1 line (2 of 4 pts) of 2-line DIMANGULAR.
            // Draw l2 before l1 so l1 is the newest entity at (0,50) when dBoth snaps both ends to l1.
            Run(session, "LINE", P(0, 50), P(0, 110), Enter);
            string l2 = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(0, 50), P(50, 50), Enter);
            string l1 = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(80, 50), P(130, 50), Enter);
            string l3 = All<DxfLine>(document.ModelSpace).Last().Handle;

            // dBoth: both ends on l1
            Run(session, "DIMLINEAR");
            Snap(session, P(0.2, 50.1));
            Snap(session, P(49.8, 50.1));
            Run(session, P(25, 65));
            string dBoth = All<DxfRotatedDimension>(document.ModelSpace).Last().Handle;

            // dOne: point 0 on l1, point 1 on l3
            Run(session, "DIMLINEAR");
            Snap(session, P(49.8, 50.1));
            Snap(session, P(129.8, 50.1));
            Run(session, P(90, 75));
            string dOne = All<DxfRotatedDimension>(document.ModelSpace).Last().Handle;

            // dAng2: 2-line DIMANGULAR on l1 and l2 (4 tied points)
            Run(session, "DIMANGULAR", new[] { l1 }, new[] { l2 }, P(25, 80));
            string dAng2 = Assert.Single(All<DxfLineAngularDimension2>(document.ModelSpace)).Handle;

            // dPart: partial DIMLINEAR (only point 0 on l1, point 1 unsnapped) -> losing last tie says "Dimension disassociated."
            Run(session, "DIMLINEAR");
            Snap(session, P(49.8, 50.1));
            Run(session, P(80, 50), P(65, 35));
            string dPart = All<DxfRotatedDimension>(document.ModelSpace).Last().Handle;
            Assert.Equal(1, Entity<DxfRotatedDimension>(document, dPart).DimAssoc.AssociativityFlags);

            document.Selection.Set(new[] { l1 });
            List<string> eraseOut = CaptureOutput(session, () => Run(session, "ERASE"));
            Assert.Null(Entity<DxfRotatedDimension>(document, dBoth).DimAssoc);
            Assert.Null(Entity<DxfRotatedDimension>(document, dPart).DimAssoc);
            Assert.Equal(2, Entity<DxfRotatedDimension>(document, dOne).DimAssoc.AssociativityFlags);
            Assert.Equal(2, Entity<DxfLineAngularDimension2>(document, dAng2).DimAssoc.PointReferences.Count);
            Assert.Equal(2, eraseOut.Count(l => l == "Dimension disassociated."));
            Assert.Contains("Dimension extension disassociated.", eraseOut);
            Assert.Contains("2 dimension extensions disassociated.", eraseOut);

            // 3. EXPLODE polyline -> "Dimension disassociated."
            Run(session, "PLINE", P(0, 200), P(100, 200), P(100, 250), Enter);
            string pl = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            Run(session, "DIMLINEAR");
            Snap(session, P(0.2, 200.1));
            Snap(session, P(99.8, 200.1));
            Run(session, P(50, 215));
            string dPl = All<DxfRotatedDimension>(document.ModelSpace).Last().Handle;
            document.Selection.Set(new[] { pl });
            List<string> explodeOut = CaptureOutput(session, () => Run(session, "EXPLODE"));
            Assert.Null(Entity<DxfRotatedDimension>(document, dPl).DimAssoc);
            Assert.Contains("Dimension disassociated.", explodeOut);
        }

        [Fact]
        public void Row13_MirrorArcAcrossHorizontal_SwapsDimArcStartEndRefs_AndKeepsArcDimensionUnflipped()
        {
            // AutoCAD 2021 (p3b-details.utf8.txt:704-777): MIRROR (Erase source = Yes) of arc (400,0)-(420,20)-(440,0)
            // across y=0 swaps 72=13<->72=1 in DIMARC's DIMASSOC, keeping 13=(440,0), 14=(400,0), 10=(440,34.641).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "ARC", P(400, 0), P(420, 20), P(440, 0));
            string arcHandle = Assert.Single(All<DxfArc>(document.ModelSpace)).Handle;
            Run(session, "DIMARC", new[] { arcHandle }, P(420, 40));
            string dimHandle = Assert.Single(All<DxfArcDimension>(document.ModelSpace)).Handle;
            DxfArcDimension before = Entity<DxfArcDimension>(document, dimHandle);
            Assert.Equal(DxfOsnapType.StartPoint, before.DimAssoc.PointReferences[0].OsnapType);
            Assert.Equal(DxfOsnapType.Endpoint, before.DimAssoc.PointReferences[1].OsnapType);
            GeoPoint3 arcPtBefore = before.ArcPoint;

            document.Selection.Set(new[] { arcHandle });
            Run(session, "MIRROR", P(400, 0), P(440, 0), "Y");

            DxfArcDimension after = Entity<DxfArcDimension>(document, dimHandle);
            Assert.NotNull(after.DimAssoc);
            Assert.Equal(7, after.DimAssoc.AssociativityFlags);
            Assert.Equal(DxfOsnapType.Endpoint, after.DimAssoc.PointReferences[0].OsnapType);
            Assert.Equal(DxfOsnapType.StartPoint, after.DimAssoc.PointReferences[1].OsnapType);
            Near(new GeoPoint3(440, 0, 0), after.XLine1Point);
            Near(new GeoPoint3(400, 0, 0), after.XLine2Point);
            Near(new GeoPoint3(420, 0, 0), after.CenterPoint);
            Near(arcPtBefore, after.ArcPoint, 1E-3);
        }

        [Fact]
        public void Row13_MirrorArcAcrossVertical_SwapsStartEndRefsOnDimArcDimLinearAndDimAngular()
        {
            // AutoCAD 2021 (probe-model2.utf8.txt:506-574): MIRROR (Erase source = Yes) of arc (300,100)-(320,120)-(340,100)
            // across x=350 swaps 72=13<->72=1 on DIMARC, DIMLINEAR and DIMANGULAR.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "ARC", P(300, 100), P(320, 120), P(340, 100));
            string arcHandle = Assert.Single(All<DxfArc>(document.ModelSpace)).Handle;

            Run(session, "DIMARC", new[] { arcHandle }, P(320, 140));
            string dArc = Assert.Single(All<DxfArcDimension>(document.ModelSpace)).Handle;

            Run(session, "DIMLINEAR");
            Snap(session, P(300.2, 100.1));
            Snap(session, P(339.8, 100.1));
            Run(session, P(320, 85));
            string dLin = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;

            Run(session, "DIMANGULAR", new[] { arcHandle }, P(320, 130));
            string dAng = Assert.Single(All<DxfPoint3AngularDimension>(document.ModelSpace)).Handle;

            document.Selection.Set(new[] { arcHandle });
            Run(session, "MIRROR", P(350, 0), P(350, 200), "Y");

            DxfArcDimension arcDim = Entity<DxfArcDimension>(document, dArc);
            Assert.Equal(DxfOsnapType.Endpoint, arcDim.DimAssoc.PointReferences[0].OsnapType);
            Assert.Equal(DxfOsnapType.StartPoint, arcDim.DimAssoc.PointReferences[1].OsnapType);
            Near(new GeoPoint3(360, 100, 0), arcDim.XLine1Point);
            Near(new GeoPoint3(400, 100, 0), arcDim.XLine2Point);
            Near(new GeoPoint3(380, 100, 0), arcDim.CenterPoint);
            Assert.True(arcDim.ArcPoint.Y > 100.0);

            DxfRotatedDimension linDim = Entity<DxfRotatedDimension>(document, dLin);
            Assert.Equal(DxfOsnapType.StartPoint, linDim.DimAssoc.PointReferences[0].OsnapType);
            Assert.Equal(DxfOsnapType.Endpoint, linDim.DimAssoc.PointReferences[1].OsnapType);
            Near(new GeoPoint3(400, 100, 0), linDim.XLine1Point);
            Near(new GeoPoint3(360, 100, 0), linDim.XLine2Point);

            DxfPoint3AngularDimension angDim = Entity<DxfPoint3AngularDimension>(document, dAng);
            Assert.Equal(DxfOsnapType.Endpoint, angDim.DimAssoc.PointReferences[0].OsnapType);
            Assert.Equal(DxfOsnapType.StartPoint, angDim.DimAssoc.PointReferences[1].OsnapType);
            Near(new GeoPoint3(360, 100, 0), angDim.XLine1Point);
            Near(new GeoPoint3(400, 100, 0), angDim.XLine2Point);
            Near(new GeoPoint3(380, 100, 0), angDim.CenterPoint);
            Assert.True(angDim.ArcPoint.Y > 100.0);
        }

        [Fact]
        public void Row5_BreakLineInMiddle_TransfersFarEndRefToNewLine_AndKeepsMeasurement()
        {
            // AutoCAD 2021 (p3b-details.utf8.txt:551-609, probe-model2.utf8.txt:94-109): BREAK splitting a line
            // (both 2-point gap and 1-point @) transfers the far endpoint reference to the newly created line,
            // keeping 13=(0,-50), 14=(100,-50), 42=100.0, assoc90=3; TRIM middle still shrinks to 40.0.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, -50), P(100, -50), Enter);
            string oldLine = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "DIMLINEAR");
            Snap(session, P(0.2, -50.1));
            Snap(session, P(99.8, -50.1));
            Run(session, P(50, -35));
            string dimHandle = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;

            Run(session, "BREAK", P(40, -50), P(60, -50));

            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            Assert.Equal(2, lines.Count);
            string newLine = lines.Single(l => l.Handle != oldLine).Handle;
            var dim = Entity<DxfRotatedDimension>(document, dimHandle);
            Assert.NotNull(dim.DimAssoc);
            Assert.Equal(3, dim.DimAssoc.AssociativityFlags);
            Assert.Equal(oldLine, dim.DimAssoc.PointReferences[0].ObjectHandle);
            Assert.Equal(newLine, dim.DimAssoc.PointReferences[1].ObjectHandle);
            Near(new GeoPoint3(0, -50, 0), dim.XLine1Point);
            Near(new GeoPoint3(100, -50, 0), dim.XLine2Point);
            Assert.Equal(100.0, dim.Measurement, 6);

            // Moving the new piece moves the transferred endpoint with it.
            document.Selection.Set(new[] { newLine });
            Run(session, "MOVE", P(0, 0), P(20, 0));
            dim = Entity<DxfRotatedDimension>(document, dimHandle);
            Near(new GeoPoint3(120, -50, 0), dim.XLine2Point);
            Assert.Equal(120.0, dim.Measurement, 6);

            // 1-point BREAK (@) also transfers the far endpoint reference.
            Run(session, "LINE", P(0, 200), P(100, 200), Enter);
            string old1Pt = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "DIMLINEAR");
            Snap(session, P(0.2, 200.1));
            Snap(session, P(99.8, 200.1));
            Run(session, P(50, 215));
            string d1Pt = All<DxfRotatedDimension>(document.ModelSpace).Last().Handle;
            Run(session, "BREAK", P(50, 200), "@");
            string new1Pt = All<DxfLine>(document.ModelSpace).Last().Handle;
            Assert.NotEqual(old1Pt, new1Pt);
            var dim1Pt = Entity<DxfRotatedDimension>(document, d1Pt);
            Assert.Equal(old1Pt, dim1Pt.DimAssoc.PointReferences[0].ObjectHandle);
            Assert.Equal(new1Pt, dim1Pt.DimAssoc.PointReferences[1].ObjectHandle);
            Assert.Equal(100.0, dim1Pt.Measurement, 6);

            // MID and NEA stay on old line (probe-model2.utf8.txt:172-187).
            Run(session, "LINE", P(0, 250), P(100, 250), Enter);
            string oldMid = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "DIMLINEAR");
            Snap(session, P(50.1, 250.1));
            Run(session, "NEA", P(80, 250), P(65, 265));
            string dMid = All<DxfRotatedDimension>(document.ModelSpace).Last().Handle;
            Run(session, "BREAK", P(40, 250), P(60, 250));
            var dimMid = Entity<DxfRotatedDimension>(document, dMid);
            Assert.Equal(oldMid, dimMid.DimAssoc.PointReferences[0].ObjectHandle);
            Near(new GeoPoint3(20, 250, 0), dimMid.XLine1Point);
        }

        [Fact]
        public void Row5_BreakArcAndPolylineInMiddle_TransfersFarEndRefToNewPiece()
        {
            // AutoCAD 2021 (probe-model2.utf8.txt:241-364): BREAK splitting an ARC or LWPOLYLINE transfers
            // the endpoint reference to the new piece (updating GsMarker on polyline), keeping 42 unchanged.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "ARC", P(0, 300), P(50, 350), P(100, 300));
            string oldArc = Assert.Single(All<DxfArc>(document.ModelSpace)).Handle;
            Run(session, "DIMLINEAR");
            Snap(session, P(0.2, 300.1));
            Snap(session, P(99.8, 300.1));
            Run(session, P(50, 360));
            string dArcLin = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;
            Run(session, "DIMARC", new[] { oldArc }, P(50, 375));
            string dArcLen = Assert.Single(All<DxfArcDimension>(document.ModelSpace)).Handle;

            Run(session, "BREAK", P(25, 343.3013), P(75, 343.3013));

            List<DxfArc> arcs = All<DxfArc>(document.ModelSpace);
            Assert.Equal(2, arcs.Count);
            string newArc = arcs.Single(a => a.Handle != oldArc).Handle;
            var arcLin = Entity<DxfRotatedDimension>(document, dArcLin);
            Assert.Equal(newArc, arcLin.DimAssoc.PointReferences[0].ObjectHandle);
            Assert.Equal(oldArc, arcLin.DimAssoc.PointReferences[1].ObjectHandle);
            Assert.Equal(100.0, arcLin.Measurement, 6);

            var arcLen = Entity<DxfArcDimension>(document, dArcLen);
            Assert.Equal(oldArc, arcLen.DimAssoc.PointReferences[0].ObjectHandle);
            Assert.Equal(newArc, arcLen.DimAssoc.PointReferences[1].ObjectHandle);
            Assert.Equal(oldArc, arcLen.DimAssoc.PointReferences[2].ObjectHandle);
            Assert.Equal(50.0 * Math.PI, arcLen.Measurement, 3);

            // LWPOLYLINE break: 2-segment polyline (0,400)-(50,400)-(100,400) broken at (30,400)-(70,400).
            Run(session, "PLINE", P(0, 400), P(50, 400), P(100, 400), Enter);
            string oldPl = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            Run(session, "DIMLINEAR");
            Snap(session, P(0.2, 400.1));
            Snap(session, P(99.8, 400.1));
            Run(session, P(50, 415));
            string dPl = All<DxfRotatedDimension>(document.ModelSpace).Last().Handle;

            Run(session, "BREAK", P(30, 400), P(70, 400));

            List<DxfPolyline> polys = All<DxfPolyline>(document.ModelSpace);
            Assert.Equal(2, polys.Count);
            string newPl = polys.Single(p => p.Handle != oldPl).Handle;
            var plDim = Entity<DxfRotatedDimension>(document, dPl);
            Assert.Equal(oldPl, plDim.DimAssoc.PointReferences[0].ObjectHandle);
            Assert.Equal(newPl, plDim.DimAssoc.PointReferences[1].ObjectHandle);
            Assert.Equal(1, plDim.DimAssoc.PointReferences[1].GsMarker);
            Near(new GeoPoint3(0, 400, 0), plDim.XLine1Point);
            Near(new GeoPoint3(100, 400, 0), plDim.XLine2Point);
            Assert.Equal(100.0, plDim.Measurement, 6);
        }

        private static CadDocument TransSpaceSheet(
            out CadCommandSession session,
            out DxfViewport viewport,
            out string lineA,
            out string lineB,
            out string circle,
            out string arc
        )
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var lA = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var lB = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 60, 0));
            var c = new DxfCircle(new GeoPoint3(50, 30, 0), GeoVector3.ZAxis, 15.0);
            var a = new DxfArc(new GeoPoint3(20, 40, 0), 10.0, 0.0, Math.PI);
            database.ModelSpace.AppendEntity(lA);
            database.ModelSpace.AppendEntity(lB);
            database.ModelSpace.AppendEntity(c);
            database.ModelSpace.AppendEntity(a);
            lineA = lA.Handle;
            lineB = lB.Handle;
            circle = c.Handle;
            arc = a.Handle;
            var sheet = new DxfLayout { LayoutName = "L" };
            sheet.AddToLayoutDictionary(database, null);
            sheet.Initialize();
            viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(60, 60, 0),
                Width = 100,
                Height = 100,
            };
            sheet.BlockTableRecord.AppendEntity(viewport);
            viewport.ViewCenter = new GeoPoint2(50, 30);
            viewport.ViewHeight = 200;
            viewport.On = true;
            CadDocument document = CadDocument.From(database, "trans.dxf");
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "L");
            session = Session(document);
            return document;
        }

        private static void ClickThrough(CadCommandSession session, GeoPoint2 cursor)
        {
            CadDocument document = session.Document;
            CadSpace space = document.CurrentSpace;
            CadSnapResult own = Snaps.Snap(document.GetPickIndex(space), cursor, 2.0);
            CadSnapResult result = CadViewportSnap.Through(document, space, Snaps, own, cursor, 2.0, null, null);
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        [Fact]
        public void Row3_TransSpatialDimOrdinate_TiesViewportOriginAndFeature_AndUpdatesOnDimRegen()
        {
            // AutoCAD 2021 (probe-trans2.utf8.txt:148-165, 645-663): trans-spatial DIMORDINATE sets 90=3 (bit 0: 72=0, 331=vp;
            // bit 1: 72=1, 331=vp, 331=ent), Origin=paper(0,0)=(35,45), DIMLFAC=-2.0, 42=100.0; DIMREGEN at 1:1 moves Origin
            // to (10,30), DefiningPoint to (110,30), LeaderEndPoint to (110,20) (X only) and DIMLFAC to -1.0.
            CadDocument document = TransSpaceSheet(
                out CadCommandSession session,
                out DxfViewport viewport,
                out string lineA,
                out _,
                out _,
                out _
            );

            Run(session, "DIMORDINATE");
            ClickThrough(session, P(85.2, 45.1));
            Run(session, P(85, 20));

            DxfOrdinateDimension ord = Assert.Single(All<DxfOrdinateDimension>(document.CurrentSpace));
            Assert.NotNull(ord.DimAssoc);
            Assert.True(ord.DimAssoc.IsTransSpace);
            Assert.Equal(3, ord.DimAssoc.AssociativityFlags);
            Assert.Equal(2, ord.DimAssoc.PointReferences.Count);
            Assert.Equal(0, ord.DimAssoc.PointReferences[0].PointIndex);
            Assert.Equal(DxfOsnapType.None, ord.DimAssoc.PointReferences[0].OsnapType);
            Assert.Equal(viewport.Handle, ord.DimAssoc.PointReferences[0].ObjectHandle);
            Assert.Equal(1, ord.DimAssoc.PointReferences[1].PointIndex);
            Assert.Equal(viewport.Handle, ord.DimAssoc.PointReferences[1].ViewportHandle);
            Assert.Equal(lineA, ord.DimAssoc.PointReferences[1].ObjectHandle);
            Near(new GeoPoint3(35, 45, 0), ord.Origin, 1E-6);
            Near(new GeoPoint3(85, 45, 0), ord.DefiningPoint, 1E-6);
            Near(new GeoPoint3(85, 20, 0), ord.LeaderEndPoint, 1E-6);
            Assert.Equal(-2.0, ord.Dimlfac, 6);
            Assert.StartsWith("100", Words(ord));

            Assert.True(document.SetViewportView(viewport.Handle, P(50, 30), 100.0, "ZOOM").Succeeded);
            Run(session, "DIMREGEN");

            ord = Entity<DxfOrdinateDimension>(document, ord.Handle);
            Near(new GeoPoint3(10, 30, 0), ord.Origin, 1E-6);
            Near(new GeoPoint3(110, 30, 0), ord.DefiningPoint, 1E-6);
            Near(new GeoPoint3(110, 20, 0), ord.LeaderEndPoint, 1E-6);
            Assert.Equal(-1.0, ord.Dimlfac, 6);
            Assert.StartsWith("100", Words(ord));
        }

        [Fact]
        public void Row3_TransSpatialDimRadiusDiameterAndJogged_TieThroughViewport_AndScaleRadiusOnDimRegen()
        {
            // AutoCAD 2021 (p3e-trans2:213-222, 355-365; probe-trans2:185-197, 667-679; probe-trans3:134-146, 414-426):
            // trans-spatial DIMRADIUS/DIMDIAMETER/DIMJOGGED tie 90=2, 70=1, 72=3, (331=vp, 331=circle), DIMLFAC=-2.0 at 1:2,
            // and DIMREGEN at 1:1 doubles paper chord radius (7.5->15.0) and sets DIMLFAC=-1.0 keeping model 42=15/30/15.
            CadDocument document = TransSpaceSheet(
                out CadCommandSession session,
                out DxfViewport viewport,
                out _,
                out _,
                out string circle,
                out _
            );

            Run(session, "DIMRADIUS", P(67.5, 60), P(80, 75));
            DxfRadialDimension rad = Assert.Single(All<DxfRadialDimension>(document.CurrentSpace));
            Assert.NotNull(rad.DimAssoc);
            Assert.True(rad.DimAssoc.IsTransSpace);
            Assert.Equal(2, rad.DimAssoc.AssociativityFlags);
            Assert.Equal(viewport.Handle, rad.DimAssoc.PointReferences[0].ViewportHandle);
            Assert.Equal(circle, rad.DimAssoc.PointReferences[0].ObjectHandle);
            Assert.Equal(-2.0, rad.Dimlfac, 6);
            Assert.Equal(7.5, (rad.ChordPoint - rad.Center).Length, 6);
            Assert.Contains("15", Words(rad), StringComparison.Ordinal);

            Run(session, "DIMDIAMETER", P(52.5, 60), P(40, 75));
            DxfDiametricDimension dia = Assert.Single(All<DxfDiametricDimension>(document.CurrentSpace));
            Assert.NotNull(dia.DimAssoc);
            Assert.True(dia.DimAssoc.IsTransSpace);
            Assert.Equal(2, dia.DimAssoc.AssociativityFlags);
            Assert.Equal(viewport.Handle, dia.DimAssoc.PointReferences[0].ViewportHandle);
            Assert.Equal(circle, dia.DimAssoc.PointReferences[0].ObjectHandle);
            Assert.Equal(-2.0, dia.Dimlfac, 6);
            Assert.Equal(15.0, (dia.ChordPoint - dia.FarChordPoint).Length, 6);
            Assert.Contains("30", Words(dia), StringComparison.Ordinal);

            Run(session, "DIMJOGGED", P(60, 67.5), P(55, 55), P(75, 70), P(65, 62));
            DxfRadialDimensionLarge jog = Assert.Single(All<DxfRadialDimensionLarge>(document.CurrentSpace));
            Assert.NotNull(jog.DimAssoc);
            Assert.True(jog.DimAssoc.IsTransSpace);
            Assert.Equal(2, jog.DimAssoc.AssociativityFlags);
            Assert.Equal(viewport.Handle, jog.DimAssoc.PointReferences[0].ViewportHandle);
            Assert.Equal(circle, jog.DimAssoc.PointReferences[0].ObjectHandle);
            Assert.Equal(-2.0, jog.Dimlfac, 6);
            Assert.Equal(7.5, (jog.ChordPoint - jog.Center).Length, 6);
            Assert.Contains("15", Words(jog), StringComparison.Ordinal);

            Assert.True(document.SetViewportView(viewport.Handle, P(50, 30), 100.0, "ZOOM").Succeeded);
            Run(session, "DIMREGEN");

            rad = Entity<DxfRadialDimension>(document, rad.Handle);
            Assert.Equal(-1.0, rad.Dimlfac, 6);
            Assert.Equal(15.0, (rad.ChordPoint - rad.Center).Length, 6);
            Assert.Contains("15", Words(rad), StringComparison.Ordinal);

            dia = Entity<DxfDiametricDimension>(document, dia.Handle);
            Assert.Equal(-1.0, dia.Dimlfac, 6);
            Assert.Equal(30.0, (dia.ChordPoint - dia.FarChordPoint).Length, 6);
            Assert.Contains("30", Words(dia), StringComparison.Ordinal);

            jog = Entity<DxfRadialDimensionLarge>(document, jog.Handle);
            Assert.Equal(-1.0, jog.Dimlfac, 6);
            Assert.Equal(15.0, (jog.ChordPoint - jog.Center).Length, 6);
            Assert.Contains("15", Words(jog), StringComparison.Ordinal);
        }

        [Fact]
        public void Row3_TransSpatialDimArcAndDimAngular_TieThroughViewport_AndUpdateOnDimRegen()
        {
            // AutoCAD 2021 (probe-trans2:253-333, 699-755; probe-trans3:201-227, 446-472):
            // trans-spatial DIMARC ties 90=7 with DIMLFAC=-2.0; DIMANGULAR (3-pt, 2-line, arc) ties trans-spatial without DIMLFAC.
            CadDocument document = TransSpaceSheet(
                out CadCommandSession session,
                out DxfViewport viewport,
                out string lineA,
                out string lineB,
                out _,
                out string arc
            );

            // 1. DIMANGULAR 2-line picking model lines through viewport (before 3-pt adds overlapping paper extension lines)
            Run(session, "DIMANGULAR", P(70, 45), P(35, 60), P(50, 50));
            DxfLineAngularDimension2 ang2 = Assert.Single(All<DxfLineAngularDimension2>(document.CurrentSpace));
            Assert.NotNull(ang2.DimAssoc);
            Assert.True(ang2.DimAssoc.IsTransSpace);
            Assert.Equal(15, ang2.DimAssoc.AssociativityFlags);
            Assert.All(ang2.DimAssoc.PointReferences, r => Assert.Equal(viewport.Handle, r.ViewportHandle));
            Assert.Equal(
                new[] { lineB, lineB, lineA, lineA },
                ang2.DimAssoc.PointReferences.Select(r => r.ObjectHandle)
            );
            Assert.Equal(Math.PI / 2.0, ang2.Measurement, 6);

            // 2. DIMANGULAR picking model arc through viewport
            Run(session, "DIMANGULAR", P(45, 70), P(45, 85));
            DxfPoint3AngularDimension angArc = Assert.Single(All<DxfPoint3AngularDimension>(document.CurrentSpace));
            Assert.NotNull(angArc.DimAssoc);
            Assert.True(angArc.DimAssoc.IsTransSpace);
            Assert.Equal(7, angArc.DimAssoc.AssociativityFlags);
            Assert.Equal(Math.PI, angArc.Measurement, 6);

            // 3. DIMARC picking model arc through viewport
            Run(session, "DIMARC", P(45, 70), P(45, 80));
            DxfArcDimension arcDim = Assert.Single(All<DxfArcDimension>(document.CurrentSpace));
            Assert.NotNull(arcDim.DimAssoc);
            Assert.True(arcDim.DimAssoc.IsTransSpace);
            Assert.Equal(7, arcDim.DimAssoc.AssociativityFlags);
            Assert.All(arcDim.DimAssoc.PointReferences, r => Assert.Equal(viewport.Handle, r.ViewportHandle));
            Assert.All(arcDim.DimAssoc.PointReferences, r => Assert.Equal(arc, r.ObjectHandle));
            Assert.Equal(-2.0, arcDim.Dimlfac, 6);
            Near(new GeoPoint3(50, 65, 0), arcDim.XLine1Point, 1E-6);
            Near(new GeoPoint3(40, 65, 0), arcDim.XLine2Point, 1E-6);
            Near(new GeoPoint3(45, 65, 0), arcDim.CenterPoint, 1E-6);
            Assert.Contains("31.42", Words(arcDim).Replace(',', '.'), StringComparison.Ordinal);

            // 4. DIMANGULAR 3-point snapped through viewport
            Run(session, "DIMANGULAR", Enter);
            ClickThrough(session, P(35.1, 45.1));
            ClickThrough(session, P(85.1, 45.1));
            ClickThrough(session, P(35.1, 75.1));
            Run(session, P(55, 55));
            DxfPoint3AngularDimension ang3 = All<DxfPoint3AngularDimension>(document.CurrentSpace).Last();
            Assert.NotEqual(angArc.Handle, ang3.Handle);
            Assert.NotNull(ang3.DimAssoc);
            Assert.True(ang3.DimAssoc.IsTransSpace);
            Assert.Equal(7, ang3.DimAssoc.AssociativityFlags);
            Assert.Equal(1.0, ang3.Dimlfac, 6);
            Assert.Equal(Math.PI / 2.0, ang3.Measurement, 6);

            // Zoom viewport 1:2 -> 1:1 and DIMREGEN
            Assert.True(document.SetViewportView(viewport.Handle, P(50, 30), 100.0, "ZOOM").Succeeded);
            Run(session, "DIMREGEN");

            arcDim = Entity<DxfArcDimension>(document, arcDim.Handle);
            Assert.Equal(-1.0, arcDim.Dimlfac, 6);
            Near(new GeoPoint3(40, 70, 0), arcDim.XLine1Point, 1E-6);
            Near(new GeoPoint3(20, 70, 0), arcDim.XLine2Point, 1E-6);
            Near(new GeoPoint3(30, 70, 0), arcDim.CenterPoint, 1E-6);
            Assert.Contains("31.42", Words(arcDim).Replace(',', '.'), StringComparison.Ordinal);

            ang3 = Entity<DxfPoint3AngularDimension>(document, ang3.Handle);
            Near(new GeoPoint3(110, 30, 0), ang3.XLine1Point, 1E-6);
            Near(new GeoPoint3(10, 90, 0), ang3.XLine2Point, 1E-6);
            Near(new GeoPoint3(10, 30, 0), ang3.CenterPoint, 1E-6);
            Assert.Equal(Math.PI / 2.0, ang3.Measurement, 6);

            angArc = Entity<DxfPoint3AngularDimension>(document, angArc.Handle);
            Near(new GeoPoint3(40, 70, 0), angArc.XLine1Point, 1E-6);
            Near(new GeoPoint3(20, 70, 0), angArc.XLine2Point, 1E-6);
            Near(new GeoPoint3(30, 70, 0), angArc.CenterPoint, 1E-6);
            Assert.Equal(Math.PI, angArc.Measurement, 6);
        }

        [Fact]
        public void Row4_DimStyleApplyDimUpdateAndDimOverrideClear_PreserveTransSpaceDimlfacAndAssoc()
        {
            // AutoCAD 2021 (p3e-trans2.utf8.txt:403-450, probe-trans3.utf8.txt:342-408): -DIMSTYLE Apply, DIMUPDATE and
            // DIMOVERRIDE Clear keep negative trans-spatial DIMLFAC, ACAD_DIMASSOC_* XDATA and associativity.
            CadDocument document = TransSpaceSheet(out CadCommandSession session, out _, out _, out _, out _, out _);

            Run(session, "DIMLINEAR");
            ClickThrough(session, P(35.1, 45.1));
            ClickThrough(session, P(85.1, 45.1));
            Run(session, P(60, 30));
            string linHandle = Assert.Single(All<DxfRotatedDimension>(document.CurrentSpace)).Handle;

            Run(session, "DIMRADIUS", P(67.5, 60), P(80, 75));
            string radHandle = Assert.Single(All<DxfRadialDimension>(document.CurrentSpace)).Handle;

            Run(session, "DIMTXT", "5", "-DIMSTYLE", "S", "BIG3");

            Run(session, "-DIMSTYLE", "A", new[] { linHandle }, Enter);
            var lin = Entity<DxfRotatedDimension>(document, linHandle);
            Assert.NotNull(lin.DimAssoc);
            Assert.True(lin.DimAssoc.IsTransSpace);
            Assert.Equal(3, lin.DimAssoc.AssociativityFlags);
            Assert.Equal("BIG3", lin.DimensionStyleName);
            Assert.Equal(5.0, lin.Dimtxt, 6);
            Assert.Equal(-2.0, lin.Dimlfac, 6);
            Assert.NotNull(lin.GetXDataForApplication("ACAD_DIMASSOC_DIMLFAC"));
            Assert.StartsWith("100", Words(lin));

            Run(session, "DIMUPDATE", new[] { radHandle }, Enter);
            var rad = Entity<DxfRadialDimension>(document, radHandle);
            Assert.NotNull(rad.DimAssoc);
            Assert.True(rad.DimAssoc.IsTransSpace);
            Assert.Equal(2, rad.DimAssoc.AssociativityFlags);
            Assert.Equal("BIG3", rad.DimensionStyleName);
            Assert.Equal(-2.0, rad.Dimlfac, 6);
            Assert.Contains("15", Words(rad), StringComparison.Ordinal);

            Run(session, "DIMOVERRIDE", "C", new[] { linHandle }, Enter);
            lin = Entity<DxfRotatedDimension>(document, linHandle);
            Assert.NotNull(lin.DimAssoc);
            Assert.Equal(-2.0, lin.Dimlfac, 6);
            Assert.StartsWith("100", Words(lin));
        }

        [Fact]
        public void Row4_PropertyChangedOnTransSpatialDimBeforeDimRegen_DoesNotDisassociate()
        {
            // AutoCAD 2021 (probe-trans3.utf8.txt:291-409): after zooming a viewport 1:2 -> 1:1 without DIMREGEN:
            // - CHPROP (S5_CHPROP_PRE) keeps DimAssoc, old paper points and DIMLFAC=-2.0.
            // - -DIMSTYLE Apply (S5_APPLY_PRE), DIMUPDATE and DIMOVERRIDE Clear re-evaluate DIMLFAC to -1.0 (and
            //   ACAD_DIMASSOC_* XDATA) and re-place the dimension against the viewport's current scale and view.
            CadDocument document = TransSpaceSheet(
                out CadCommandSession session,
                out DxfViewport viewport,
                out _,
                out _,
                out _,
                out _
            );

            Run(session, "DIMLINEAR");
            ClickThrough(session, P(35.1, 45.1));
            ClickThrough(session, P(85.1, 45.1));
            Run(session, P(60, 30));
            string linHandle = Assert.Single(All<DxfRotatedDimension>(document.CurrentSpace)).Handle;

            Run(session, "DIMLINEAR");
            ClickThrough(session, P(35.1, 45.1));
            ClickThrough(session, P(85.1, 45.1));
            Run(session, P(60, 35));
            string ovrHandle = All<DxfRotatedDimension>(document.CurrentSpace).Last().Handle;

            Run(session, "DIMRADIUS", P(67.5, 60), P(80, 75));
            string radHandle = Assert.Single(All<DxfRadialDimension>(document.CurrentSpace)).Handle;

            // Zoom viewport 1:2 -> 1:1 without running DIMREGEN yet.
            Assert.True(document.SetViewportView(viewport.Handle, P(50, 30), 100.0, "ZOOM").Succeeded);

            // CHPROP color must keep DimAssoc, old position and DIMLFAC=-2.0 (AutoCAD S5_CHPROP_PRE).
            Run(session, "CHPROP", new[] { linHandle }, Enter, "C", "1", Enter);
            var afterChprop = Entity<DxfRotatedDimension>(document, linHandle);
            Assert.NotNull(afterChprop.DimAssoc);
            Assert.True(afterChprop.DimAssoc.IsTransSpace);
            Assert.Equal(3, afterChprop.DimAssoc.AssociativityFlags);
            Near(new GeoPoint3(35, 45, 0), afterChprop.XLine1Point, 1E-6);
            Near(new GeoPoint3(85, 45, 0), afterChprop.XLine2Point, 1E-6);
            Near(new GeoPoint3(85, 30, 0), afterChprop.DimLinePoint, 1E-6);
            Assert.Equal(-2.0, afterChprop.Dimlfac, 6);

            // -DIMSTYLE Apply before DIMREGEN updates DIMLFAC to -1.0 and re-places the dimension (AutoCAD S5_APPLY_PRE).
            Run(session, "DIMTXT", "5", "-DIMSTYLE", "S", "BIG3");
            Run(session, "-DIMSTYLE", "A", new[] { linHandle }, Enter);
            var afterApply = Entity<DxfRotatedDimension>(document, linHandle);
            Assert.NotNull(afterApply.DimAssoc);
            Assert.True(afterApply.DimAssoc.IsTransSpace);
            Assert.Equal(3, afterApply.DimAssoc.AssociativityFlags);
            Assert.Equal("BIG3", afterApply.DimensionStyleName);
            Assert.Equal(5.0, afterApply.Dimtxt, 6);
            Near(new GeoPoint3(10, 30, 0), afterApply.XLine1Point, 1E-6);
            Near(new GeoPoint3(110, 30, 0), afterApply.XLine2Point, 1E-6);
            Near(new GeoPoint3(110, 15, 0), afterApply.DimLinePoint, 1E-6);
            Assert.Equal(-1.0, afterApply.Dimlfac, 6);
            IReadOnlyList<DxfTypedValue> calcXData = afterApply.GetXDataForApplication("ACAD_DIMASSOC_CALC_DIMLFAC");
            IReadOnlyList<DxfTypedValue> dimlfacXData = afterApply.GetXDataForApplication("ACAD_DIMASSOC_DIMLFAC");
            Assert.NotNull(calcXData);
            Assert.NotNull(dimlfacXData);
            Assert.Equal(-1.0, double.Parse(calcXData[1].Value, System.Globalization.CultureInfo.InvariantCulture), 6);
            Assert.Equal(
                -1.0,
                double.Parse(dimlfacXData[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                6
            );
            Assert.StartsWith("100", Words(afterApply));

            // DIMUPDATE before DIMREGEN updates DIMRADIUS chord radius and DIMLFAC to 1:1.
            Run(session, "DIMUPDATE", new[] { radHandle }, Enter);
            var afterUpdate = Entity<DxfRadialDimension>(document, radHandle);
            Assert.NotNull(afterUpdate.DimAssoc);
            Assert.True(afterUpdate.DimAssoc.IsTransSpace);
            Assert.Equal("BIG3", afterUpdate.DimensionStyleName);
            Assert.Equal(-1.0, afterUpdate.Dimlfac, 6);
            Assert.Equal(15.0, (afterUpdate.ChordPoint - afterUpdate.Center).Length, 6);
            Assert.Contains("15", Words(afterUpdate), StringComparison.Ordinal);

            // DIMOVERRIDE Clear before DIMREGEN updates DIMLFAC to -1.0 and re-places the dimension to 1:1.
            Run(session, "DIMOVERRIDE", "C", new[] { ovrHandle }, Enter);
            var afterClear = Entity<DxfRotatedDimension>(document, ovrHandle);
            Assert.NotNull(afterClear.DimAssoc);
            Assert.True(afterClear.DimAssoc.IsTransSpace);
            Near(new GeoPoint3(10, 30, 0), afterClear.XLine1Point, 1E-6);
            Near(new GeoPoint3(110, 30, 0), afterClear.XLine2Point, 1E-6);
            Near(new GeoPoint3(110, 20, 0), afterClear.DimLinePoint, 1E-6);
            Assert.Equal(-1.0, afterClear.Dimlfac, 6);
            Assert.StartsWith("100", Words(afterClear));
        }

        [Fact]
        public void Row4_DimStyleApplyOnTransSpatialDimAngularAndDimArcBeforeDimRegen_MatchesAutoCad()
        {
            // AutoCAD 2021 (da68-acad/probe-da68-3.utf8.txt E5 & nit40-acad/probe-ang-apply3.utf8.txt):
            // After zooming a viewport 1:2 -> 1:1 without DIMREGEN, -DIMSTYLE Apply re-places trans-spatial DIMANGULAR
            // (arc and 2-line) and DIMARC against the zoomed viewport identically to DIMREGEN, keeping associativity and
            // updating DIMARC's DIMLFAC from -2 to -1.
            //
            // DIMARC group 10 (ArcPoint) & group 11 (TextPosition) in ISO-25 (arial.ttf, DIMDEC=2, DIMTAD=1, DIMTIH=0):
            // - At 1:2 (DIMTXT=2.5): 10=(52.5, 77.9904) (60 deg, r 15 from (45,65)), 11=(45, 82.1274).
            // - At 1:1 after Apply BIG3 (DIMTXT=5.0): "31,42" still fits inside -> 10=(37.5, 82.9904) (60 deg, r 15 from
            //   (30,70)), 11=(30, 88.6298).
            // - At 1:1 after Apply BIG7 (DIMTXT=7.0, no further zoom): text overflows -> 10 moves from 60 deg to 120 deg
            //   (22.5, 82.9904) and 11 moves outside to (47.4972, 54.4809).
            CadDocument document = TransSpaceSheet(
                out CadCommandSession session,
                out DxfViewport viewport,
                out _,
                out _,
                out _,
                out _
            );

            // 1. DIMANGULAR 2-line at 1:2 (paper lines (35,45)-(85,45) and (35,45)-(35,75), vertex (35,45))
            Run(session, "DIMANGULAR", P(70, 45), P(35, 60), P(50, 50));
            DxfLineAngularDimension2 ang2 = Assert.Single(All<DxfLineAngularDimension2>(document.CurrentSpace));
            GeoVector3 ang2OffsetBefore = ang2.ArcPoint - new GeoPoint3(35, 45, 0);

            // 2. DIMANGULAR on model arc (center (20,40) R=10 -> paper center (45,65) R=5, arc point at radius 20)
            Run(session, "DIMANGULAR", P(45, 70), P(45, 85));
            DxfPoint3AngularDimension angArc = Assert.Single(All<DxfPoint3AngularDimension>(document.CurrentSpace));
            double angArcRadiusBefore = (angArc.ArcPoint - angArc.CenterPoint).Length;

            // 3. DIMARC on model arc (paper center (45,65) R=5, DIMLFAC=-2.0, arc length 10*pi = 31.4159)
            Run(session, "DIMARC", P(45, 70), P(45, 80));
            DxfArcDimension arcDim = Assert.Single(All<DxfArcDimension>(document.CurrentSpace));
            double arcDimRadiusBefore = (arcDim.ArcPoint - arcDim.CenterPoint).Length;
            Assert.Equal(-2.0, arcDim.Dimlfac, 6);
            Near(new GeoPoint3(52.5, 77.9904, 0), arcDim.ArcPoint, 1E-3);
            Near(new GeoPoint3(45.0, 82.1274, 0), arcDim.TextPosition, 5E-2);

            // Zoom viewport 1:2 -> 1:1 without DIMREGEN, then -DIMSTYLE Apply BIG3 (DIMTXT=5.0).
            Assert.True(document.SetViewportView(viewport.Handle, P(50, 30), 100.0, "ZOOM").Succeeded);
            Run(session, "DIMTXT", "5", "-DIMSTYLE", "S", "BIG3");
            Run(session, "-DIMSTYLE", "A", new[] { angArc.Handle, ang2.Handle, arcDim.Handle }, Enter);

            // DIMANGULAR (arc): origins and center move to 1:1 paper positions; arc point keeps paper radius from center.
            angArc = Entity<DxfPoint3AngularDimension>(document, angArc.Handle);
            Assert.NotNull(angArc.DimAssoc);
            Assert.True(angArc.DimAssoc.IsTransSpace);
            Assert.Equal(7, angArc.DimAssoc.AssociativityFlags);
            Assert.Equal("BIG3", angArc.DimensionStyleName);
            Near(new GeoPoint3(40, 70, 0), angArc.XLine1Point, 1E-6);
            Near(new GeoPoint3(20, 70, 0), angArc.XLine2Point, 1E-6);
            Near(new GeoPoint3(30, 70, 0), angArc.CenterPoint, 1E-6);
            Assert.Equal(angArcRadiusBefore, (angArc.ArcPoint - angArc.CenterPoint).Length, 6);
            Near(
                new GeoPoint3(
                    30.0 + angArcRadiusBefore * Math.Cos(Math.PI / 3.0),
                    70.0 + angArcRadiusBefore * Math.Sin(Math.PI / 3.0),
                    0.0
                ),
                angArc.ArcPoint,
                1E-6
            );
            Assert.Equal(Math.PI, angArc.Measurement, 6);

            // DIMANGULAR (2-line): line endpoints move to 1:1 paper positions; arc point keeps exact offset from vertex (10,30).
            ang2 = Entity<DxfLineAngularDimension2>(document, ang2.Handle);
            Assert.NotNull(ang2.DimAssoc);
            Assert.True(ang2.DimAssoc.IsTransSpace);
            Assert.Equal(15, ang2.DimAssoc.AssociativityFlags);
            Assert.Equal("BIG3", ang2.DimensionStyleName);
            Near(new GeoPoint3(10, 30, 0), ang2.XLine1Start, 1E-6);
            Near(new GeoPoint3(10, 90, 0), ang2.XLine1End, 1E-6);
            Near(new GeoPoint3(10, 30, 0), ang2.XLine2Start, 1E-6);
            Near(new GeoPoint3(110, 30, 0), ang2.XLine2End, 1E-6);
            Near(new GeoPoint3(10, 30, 0) + ang2OffsetBefore, ang2.ArcPoint, 1E-6);
            Assert.Equal(Math.PI / 2.0, ang2.Measurement, 6);

            // DIMARC: origins and center move to 1:1 paper positions; under ISO-25 DIMTXT=5.0 text still fits inside, so
            // group 10 stays at 60 deg (37.5, 82.9904) and group 11 stands at (30, 88.6298); DIMLFAC & XDATA -> -1.0.
            arcDim = Entity<DxfArcDimension>(document, arcDim.Handle);
            Assert.NotNull(arcDim.DimAssoc);
            Assert.True(arcDim.DimAssoc.IsTransSpace);
            Assert.Equal(7, arcDim.DimAssoc.AssociativityFlags);
            Assert.Equal("BIG3", arcDim.DimensionStyleName);
            Near(new GeoPoint3(40, 70, 0), arcDim.XLine1Point, 1E-6);
            Near(new GeoPoint3(20, 70, 0), arcDim.XLine2Point, 1E-6);
            Near(new GeoPoint3(30, 70, 0), arcDim.CenterPoint, 1E-6);
            Assert.Equal(arcDimRadiusBefore, (arcDim.ArcPoint - arcDim.CenterPoint).Length, 6);
            Near(
                new GeoPoint3(
                    30.0 + arcDimRadiusBefore * Math.Cos(Math.PI / 3.0),
                    70.0 + arcDimRadiusBefore * Math.Sin(Math.PI / 3.0),
                    0.0
                ),
                arcDim.ArcPoint,
                1E-6
            );
            Near(new GeoPoint3(30.0, 88.6298, 0), arcDim.TextPosition, 5E-2);
            Assert.Equal(-1.0, arcDim.Dimlfac, 6);
            IReadOnlyList<DxfTypedValue> arcCalc = arcDim.GetXDataForApplication("ACAD_DIMASSOC_CALC_DIMLFAC");
            IReadOnlyList<DxfTypedValue> arcFac = arcDim.GetXDataForApplication("ACAD_DIMASSOC_DIMLFAC");
            Assert.NotNull(arcCalc);
            Assert.NotNull(arcFac);
            Assert.Equal(-1.0, double.Parse(arcCalc[1].Value, System.Globalization.CultureInfo.InvariantCulture), 6);
            Assert.Equal(-1.0, double.Parse(arcFac[1].Value, System.Globalization.CultureInfo.InvariantCulture), 6);
            Assert.Contains("31.42", Words(arcDim).Replace(',', '.'), StringComparison.Ordinal);

            // Running DIMREGEN afterwards leaves all three dimensions at the exact same points.
            GeoPoint3 angArcPt = angArc.ArcPoint;
            GeoPoint3 ang2Pt = ang2.ArcPoint;
            GeoPoint3 arcDimPt = arcDim.ArcPoint;
            Run(session, "DIMREGEN");
            Near(angArcPt, Entity<DxfPoint3AngularDimension>(document, angArc.Handle).ArcPoint, 1E-6);
            Near(ang2Pt, Entity<DxfLineAngularDimension2>(document, ang2.Handle).ArcPoint, 1E-6);
            Near(arcDimPt, Entity<DxfArcDimension>(document, arcDim.Handle).ArcPoint, 1E-6);

            // Apply BIG7 (DIMTXT=7.0) with no viewport zoom: text overflows, moving group 10 from 60 deg to 120 deg
            // (22.5, 82.9904) and group 11 outside to (47.4972, 54.4809), matching AutoCAD 2021.
            Run(session, "DIMTXT", "7", "-DIMSTYLE", "S", "BIG7");
            Run(session, "-DIMSTYLE", "A", new[] { arcDim.Handle }, Enter);
            arcDim = Entity<DxfArcDimension>(document, arcDim.Handle);
            Near(
                new GeoPoint3(
                    30.0 + arcDimRadiusBefore * Math.Cos(2.0 * Math.PI / 3.0),
                    70.0 + arcDimRadiusBefore * Math.Sin(2.0 * Math.PI / 3.0),
                    0.0
                ),
                arcDim.ArcPoint,
                1E-3
            );
            Near(new GeoPoint3(47.4972, 54.4809, 0), arcDim.TextPosition, 5E-2);
        }

        [Fact]
        public void Row4_DimStyleApplyOnTransSpatialDimArcInStandardStyleWithDimtxt5_MovesGroup10To120DegAndGroup11Outside_AsAutoCad()
        {
            // AutoCAD 2021 (Standard in arial.ttf, DIMDEC=4, DIMTIH=1, DIMTAD=0, DIMASZ=0.18, DIMGAP=0.09):
            // Same trans-spatial sheet (1:2 -> 1:1) with Standard style: applying BIG3 (DIMTXT=5.0) overflows the
            // semicircle, moving group 10 from 60 deg to 120 deg (22.5, 82.9904) and group 11 outside right to
            // (66.7897, 69.82) (+36.7897, -0.18 from center (30,70)). The 11 value is the model-space probe D1 in arial
            // (.claude/tmp/da68-acad); the trans-spatial nit40 probe used the txt font and gave +37.602.
            CadDocument document = TransSpaceSheet(
                out CadCommandSession session,
                out DxfViewport viewport,
                out _,
                out _,
                out _,
                out _
            );
            StandardCurrent(document.Database);
            Run(session, "DIMARC", P(45, 70), P(45, 80));
            DxfArcDimension arcDim = Assert.Single(All<DxfArcDimension>(document.CurrentSpace));
            Near(new GeoPoint3(52.5, 77.9904, 0), arcDim.ArcPoint, 1E-3);
            Near(new GeoPoint3(45.0, 80.0, 0), arcDim.TextPosition, 1E-3);

            Assert.True(document.SetViewportView(viewport.Handle, P(50, 30), 100.0, "ZOOM").Succeeded);
            Run(session, "DIMTXT", "5", "-DIMSTYLE", "S", "BIG3");
            Run(session, "-DIMSTYLE", "A", new[] { arcDim.Handle }, Enter);

            arcDim = Entity<DxfArcDimension>(document, arcDim.Handle);
            Near(new GeoPoint3(22.5, 82.9904, 0), arcDim.ArcPoint, 1E-3);
            Near(new GeoPoint3(66.7897, 69.82, 0), arcDim.TextPosition, 5E-2);
        }

        [Fact]
        public void CopyAndRenumbered_OnDimensionTiedToXrefObject_KeepXrefHandles301And302()
        {
            // ghda67 review nit 5: CadDimAssociation.Copy / Renumbered / WithoutLastPoint rebuild DxfOsnapPointRef
            // through GeometryHelper's internal constructor and must preserve DXF groups 301 and 302 (xref handles).
            var database = new DxfDatabase("AC1027");
            var host = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            database.ModelSpace.AppendEntity(host);
            var block = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(block);
            var dim = new DxfRotatedDimension(
                0.0,
                host.StartPoint,
                host.EndPoint,
                new GeoPoint3(100, 20, 0),
                string.Empty,
                null
            )
            {
                DimBlock = block,
            };
            database.ModelSpace.AppendEntity(dim);
            dim.SetDimAssoc(
                new[]
                {
                    new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, host.Handle, 0, 0.0, host.StartPoint, null),
                    new DxfOsnapPointRef(1, DxfOsnapType.Endpoint, host.Handle, 0, 1.0, host.EndPoint, null),
                }
            );

            // Inject AutoCAD 2021's exact xref layout (group 301 after 91, group 302 after 92) and parse back.
            string dxf = database.ToText().Replace("\r\n", "\n");
            string dimHandle = dim.Handle;
            string hostHandle = host.Handle;
            int bodyAt = dxf.IndexOf("100\nAcDbDimAssoc\n", StringComparison.Ordinal);
            Assert.True(bodyAt >= 0);
            int bodyEnd = dxf.IndexOf("\n  0\n", bodyAt, StringComparison.Ordinal);
            Assert.True(bodyEnd > bodyAt);

            string xrefBody =
                "100\nAcDbDimAssoc\n330\n"
                + dimHandle
                + "\n 90\n3\n 70\n0\n 71\n0\n"
                + "  1\nAcDbOsnapPointRef\n 72\n6\n331\n"
                + hostHandle
                + "\n 73\n2\n 91\n0\n301\n155\n 40\n0.5\n 10\n0.0\n 20\n0.0\n 30\n0.0\n332\n"
                + hostHandle
                + "\n 74\n2\n 92\n0\n302\n156\n 75\n0\n"
                + "  1\nAcDbOsnapPointRef\n 72\n1\n331\n"
                + hostHandle
                + "\n 73\n2\n 91\n0\n301\n155\n 40\n1.0\n 10\n0.0\n 20\n0.0\n 30\n2E+50\n 75\n0";
            DxfDatabase parsed = DxfDatabase.Parse(dxf.Substring(0, bodyAt) + xrefBody + dxf.Substring(bodyEnd));
            CadDocument document = CadDocument.From(parsed, "xref-dim.dxf");
            CadCommandSession session = Session(document);

            var readDim = Entity<DxfRotatedDimension>(document, dimHandle);
            DxfOsnapPointRef[] originalRefs = readDim.DimAssoc.PointReferences.ToArray();
            Assert.Equal(2, originalRefs.Length);

            // 1. Renumbered & WithoutLastPoint must keep groups 301 and 302.
            DxfOsnapPointRef renumbered = CadDimAssociation.Renumbered(originalRefs[0], 1);
            DxfOsnapPointRef stripped = CadDimAssociation.WithoutLastPoint(originalRefs[1]);
            readDim.SetDimAssoc(new[] { CadDimAssociation.Renumbered(stripped, 0), renumbered });
            string afterRenumber = parsed.ToText().Replace("\r\n", "\n");
            Assert.Contains("331\n" + hostHandle + "\n 73\n2\n 91\n0\n301\n155\n 40\n1\n", afterRenumber);
            Assert.Contains("331\n" + hostHandle + "\n 73\n2\n 91\n0\n301\n155\n 40\n0.5\n", afterRenumber);
            Assert.Contains("332\n" + hostHandle + "\n 74\n2\n 92\n0\n302\n156\n 75\n0\n", afterRenumber);

            // 2. COPY of the dimension together with its host object must keep groups 301 and 302 on the copied DIMASSOC.
            readDim.SetDimAssoc(originalRefs);
            Run(session, "COPY", new[] { hostHandle, dimHandle }, Enter, P(0, 0), P(0, 50), Enter);
            DxfLine copiedHost = All<DxfLine>(document.ModelSpace).Single(l => l.Handle != hostHandle);
            DxfRotatedDimension copiedDim = All<DxfRotatedDimension>(document.ModelSpace)
                .Single(d => d.Handle != dimHandle);
            Assert.NotNull(copiedDim.DimAssoc);
            string afterCopy = parsed.ToText().Replace("\r\n", "\n");
            Assert.Contains("331\n" + copiedHost.Handle + "\n 73\n2\n 91\n0\n301\n155\n 40\n0.5\n", afterCopy);
            Assert.Contains("332\n" + copiedHost.Handle + "\n 74\n2\n 92\n0\n302\n156\n 75\n0\n", afterCopy);
            Assert.Contains("331\n" + copiedHost.Handle + "\n 73\n2\n 91\n0\n301\n155\n 40\n1\n", afterCopy);
        }

        [Fact]
        public void Row8_EntmodDisassociatingDimensionOrHatch_WritesNoticeAfterReturnValue()
        {
            // AutoCAD 2021: (entmod ...) returns its modified DXF list first, then prints the idle "Command:" prompt,
            // and writes "Dimension disassociated." (or "Dimension extension disassociated.") after that "Command:" line.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // 1. Diametric dimension disassociated by entmod at the Command prompt, followed by another command.
            Run(session, "CIRCLE", P(10, 20), "15");
            Run(session, "DIMDIAMETER", P(10, 35), P(10, 45));
            string dimHandle = Assert.Single(All<DxfDiametricDimension>(document.ModelSpace)).Handle;
            Assert.NotNull(Entity<DxfDiametricDimension>(document, dimHandle).DimAssoc);
            Run(session, "(setq dd (entlast) dld (entget dd))");

            List<string> dimLines = CaptureOutput(session, () =>
            {
                Run(session, "(entmod (subst (cons 15 (cdr (assoc 10 dld))) (assoc 15 dld) dld))");
                Run(session, "REGEN");
            });
            Assert.Null(Entity<DxfDiametricDimension>(document, dimHandle).DimAssoc);
            int dimEchoIndex = dimLines.FindIndex(l => l.StartsWith("Command: (entmod", StringComparison.Ordinal));
            int dimListIndex = dimLines.FindIndex(l => l.StartsWith("((-1 .", StringComparison.Ordinal));
            int dimCommandIndex = dimLines.FindIndex(dimListIndex + 1, l => l == "Command:");
            int dimNoticeIndex = dimLines.FindIndex(l => l == "Dimension disassociated.");
            int dimNextCommandIndex = dimLines.FindIndex(l => l == "Command: REGEN");
            Assert.True(dimEchoIndex >= 0, "Expected entmod echo in history.");
            Assert.Equal(dimEchoIndex + 1, dimListIndex);
            Assert.Equal(dimListIndex + 1, dimCommandIndex);
            Assert.Equal(dimCommandIndex + 1, dimNoticeIndex);
            Assert.Equal(dimNoticeIndex + 1, dimNextCommandIndex);
            Assert.Single(dimLines, l => l == "Dimension disassociated.");

            // 2. Linear dimension with one extension moved in (progn (entmod ...) ...) prints after "Command:".
            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            Run(session, "DIMLINEAR");
            Snap(session, P(0.2, 0.1));
            Snap(session, P(19.8, 0.1));
            Run(session, P(10, 10));
            Assert.Equal(3, Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).DimAssoc.AssociativityFlags);
            Run(session, "(setq dl (entlast) dll (entget dl))");
            List<string> extLines = CaptureOutput(session, () =>
                Run(
                    session,
                    "(progn (entmod (subst (cons 13 '(5.0 0.0 0.0)) (assoc 13 dll) dll)) (princ \"\\nIN\\n\") 123)"
                )
            );
            int extValueIndex = extLines.FindIndex(l => l == "123");
            int extCommandIndex = extLines.FindIndex(extValueIndex + 1, l => l == "Command:");
            int extNoticeIndex = extLines.FindIndex(l => l == "Dimension extension disassociated.");
            Assert.True(extValueIndex >= 0, "Expected progn return value in history.");
            Assert.Equal(extValueIndex + 1, extCommandIndex);
            Assert.Equal(extCommandIndex + 1, extNoticeIndex);
            Assert.Single(extLines, l => l == "Dimension extension disassociated.");

            // 3. Routine that waits on (getpoint) after entmod holds the notice until the form returns to "Command:".
            Run(session, "CIRCLE", P(50, 20), "10");
            Run(session, "DIMDIAMETER", P(50, 30), P(50, 35));
            Run(session, "(setq dd2 (entlast) dld2 (entget dd2))");
            int beforeWait = session.History.Count;
            Run(
                session,
                "(progn (entmod (subst (cons 15 (cdr (assoc 10 dld2))) (assoc 15 dld2) dld2)) (getpoint \"\\nPick pt: \"))"
            );
            Assert.DoesNotContain("Dimension disassociated.", session.History.Skip(beforeWait));
            Run(session, "1,1");
            List<string> waitLines = session.History.Skip(beforeWait).ToList();
            int waitValueIndex = waitLines.FindIndex(l => l == "(1.0 1.0 0.0)");
            int waitCommandIndex = waitLines.FindIndex(waitValueIndex + 1, l => l == "Command:");
            int waitNoticeIndex = waitLines.FindIndex(l => l == "Dimension disassociated.");
            Assert.True(waitValueIndex >= 0, "Expected getpoint return value in history.");
            Assert.Equal(waitValueIndex + 1, waitCommandIndex);
            Assert.Equal(waitCommandIndex + 1, waitNoticeIndex);
            Assert.Single(waitLines, l => l == "Dimension disassociated.");

            // 4. c: command calling entmod prints "Command:" then "Dimension disassociated." once the command finishes.
            Run(session, "CIRCLE", P(50, 60), "10");
            Run(session, "DIMDIAMETER", P(50, 70), P(50, 75));
            Run(session, "(setq dd3 (entlast) dld3 (entget dd3))");
            Run(
                session,
                "(defun c:testem () (entmod (subst (cons 15 (cdr (assoc 10 dld3))) (assoc 15 dld3) dld3)) (princ))"
            );
            List<string> cCmdLines = CaptureOutput(session, () => Run(session, "testem"));
            Assert.Equal(new[] { "Command: testem", "Command:", "Dimension disassociated." }, cCmdLines);

            // 5a. entmod typed at an active command's prompt prints after that command's next prompt, before the next input
            // (AutoCAD 2021: Specify next point or [Undo]: / Dimension disassociated. before 20,0).
            Run(session, "CIRCLE", P(90, 20), "5");
            Run(session, "DIMDIAMETER", P(90, 25), P(90, 30));
            Run(session, "(setq dd4 (entlast) dld4 (entget dd4))");
            int beforeLine = session.History.Count;
            Run(
                session,
                "LINE",
                "0,0",
                "(progn (entmod (subst (cons 15 (cdr (assoc 10 dld4))) (assoc 15 dld4) dld4)) '(10.0 0.0 0.0))"
            );
            List<string> lineMid = session.History.Skip(beforeLine).ToList();
            int midVal = lineMid.FindIndex(l => l == "(10.0 0.0 0.0)");
            int midPrompt = lineMid.FindIndex(midVal + 1, l => l == "Specify next point or [Undo]:");
            int midNotice = lineMid.FindIndex(l => l == "Dimension disassociated.");
            Assert.True(midVal >= 0, "Expected LISP point return value in LINE history.");
            Assert.Equal(midVal + 1, midPrompt);
            Assert.Equal(midPrompt + 1, midNotice);
            Run(session, "20,0", "30,0", Enter);
            List<string> lineLines = session.History.Skip(beforeLine).ToList();
            int nextPtIndex = lineLines.FindIndex(l => l == "Specify next point or [Undo]: 20,0");
            Assert.True(nextPtIndex > midNotice, "Expected 'Dimension disassociated.' before next point '20,0'.");
            Assert.Single(lineLines, l => l == "Dimension disassociated.");

            // 5b. getpoint wait with entmod inside LINE holds notice during Pick:, then prints after LINE's next prompt, before 20,10.
            Run(session, "CIRCLE", P(120, 20), "5");
            Run(session, "DIMDIAMETER", P(120, 25), P(120, 30));
            Run(session, "(setq dd5 (entlast) dld5 (entget dd5))");
            int beforeWaitLine = session.History.Count;
            Run(
                session,
                "LINE",
                "0,10",
                "(progn (entmod (subst (cons 15 (cdr (assoc 10 dld5))) (assoc 15 dld5) dld5)) (getpoint \"\\nPick: \"))"
            );
            Assert.DoesNotContain("Dimension disassociated.", session.History.Skip(beforeWaitLine));
            Run(session, "10,10");
            List<string> waitLineMid = session.History.Skip(beforeWaitLine).ToList();
            int wlVal = waitLineMid.FindIndex(l => l == "(10.0 10.0 0.0)");
            int wlPrompt = waitLineMid.FindIndex(wlVal + 1, l => l == "Specify next point or [Undo]:");
            int wlNotice = waitLineMid.FindIndex(l => l == "Dimension disassociated.");
            Assert.True(wlVal >= 0, "Expected getpoint return value in LINE history.");
            Assert.Equal(wlVal + 1, wlPrompt);
            Assert.Equal(wlPrompt + 1, wlNotice);
            Run(session, "20,10", "30,10", Enter);
            List<string> waitLineAll = session.History.Skip(beforeWaitLine).ToList();
            int wlNextPt = waitLineAll.FindIndex(l => l == "Specify next point or [Undo]: 20,10");
            Assert.True(wlNextPt > wlNotice, "Expected 'Dimension disassociated.' before '20,10'.");
            Assert.Single(waitLineAll, l => l == "Dimension disassociated.");

            // 5c. entmod at LINE prompt followed by _U prints after LINE's next prompt, before _U.
            Run(session, "CIRCLE", P(150, 20), "5");
            Run(session, "DIMDIAMETER", P(150, 25), P(150, 30));
            Run(session, "(setq dd6 (entlast) dld6 (entget dd6))");
            int beforeUndoLine = session.History.Count;
            Run(
                session,
                "LINE",
                "0,20",
                "(progn (entmod (subst (cons 15 (cdr (assoc 10 dld6))) (assoc 15 dld6) dld6)) '(10.0 20.0 0.0))",
                "_U",
                "15,20",
                Enter
            );
            List<string> undoLineAll = session.History.Skip(beforeUndoLine).ToList();
            int ulVal = undoLineAll.FindIndex(l => l == "(10.0 20.0 0.0)");
            int ulPrompt = undoLineAll.FindIndex(ulVal + 1, l => l == "Specify next point or [Undo]:");
            int ulNotice = undoLineAll.FindIndex(l => l == "Dimension disassociated.");
            int ulUndo = undoLineAll.FindIndex(l => l == "Specify next point or [Undo]: _U");
            Assert.True(ulVal >= 0, "Expected LISP return value in LINE/_U history.");
            Assert.Equal(ulVal + 1, ulPrompt);
            Assert.Equal(ulPrompt + 1, ulNotice);
            Assert.Equal(ulNotice + 1, ulUndo);
            Assert.Single(undoLineAll, l => l == "Dimension disassociated.");

            // 6. Associative hatch on a closed LWPOLYLINE opened by entmod (70 . 0): AutoCAD 2021 drops associativity
            // (71: 1 -> 0) and writes "Command:" followed by "Hatch boundary associativity removed.".
            Run(session, "RECTANG", "100,0", "120,20");
            string rectHandle = All<DxfPolyline>(document.ModelSpace).Last().Handle;
            Run(session, "-HATCH", "P", "SOLID", "A", "A", "Y", Enter, "S", new[] { rectHandle }, Enter, Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.True(hatch.Associative);
            Run(session, $"(setq rl (entget (handent \"{rectHandle}\")))");

            List<string> hatchLines = CaptureOutput(session, () =>
                Run(session, "(entmod (subst '(70 . 0) (assoc 70 rl) rl))")
            );
            Assert.False(hatch.Associative);
            int hatchListIndex = hatchLines.FindIndex(l => l.StartsWith("((-1 .", StringComparison.Ordinal));
            int hatchCommandIndex = hatchLines.FindIndex(hatchListIndex + 1, l => l == "Command:");
            int hatchNoticeIndex = hatchLines.FindIndex(l => l == "Hatch boundary associativity removed.");
            Assert.True(hatchListIndex >= 0, "Expected entmod return list in history.");
            Assert.Equal(hatchListIndex + 1, hatchCommandIndex);
            Assert.Equal(hatchCommandIndex + 1, hatchNoticeIndex);
            Assert.Single(hatchLines, l => l == "Hatch boundary associativity removed.");
        }

        [Fact]
        public void Row8_UnclosedPolylineWhoseEndsMeet_KeepsHatchAssociativeWhenLastVertexMoves()
        {
            // AutoCAD 2021: PLINE 30,0 50,0 50,20 30,20 30,0 <Enter> (group 70 = 0), -HATCH ANSI31 Select objects,
            // then entmod moving the last vertex off the first keeps the hatch associative (71 = 1), its loop flagged not
            // closed, and prints no notice (CONSTRAINTINFER 0 and 1). A SOLID fill loses its association there instead.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "PLINE", "30,0", "50,0", "50,20", "30,20", "30,0", Enter);
            DxfPolyline unclosed = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.False(unclosed.Closed);
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", "S", new[] { unclosed.Handle }, Enter, Enter);
            DxfHatch hatchR2 = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.True(hatchR2.Associative);
            Assert.Equal(400.0, hatchR2.Area, 3);

            Run(
                session,
                "(defun rep1 (old new lst / done) (mapcar '(lambda (x) (if (and (not done) (equal x old)) (progn (setq done T) new) x)) lst))"
            );
            Run(
                session,
                $"(setq p2 (reverse (rep1 '(10 30.0 0.0) '(10 25.0 -5.0) (reverse (entget (handent \"{unclosed.Handle}\"))))))"
            );
            List<string> r2Lines = CaptureOutput(session, () => Run(session, "(entmod p2)"));
            Assert.True(hatchR2.Associative);
            // The loop opened with its boundary: a loop not closed has no area, and it is drawn out to the vertex that moved.
            Assert.Throws<InvalidOperationException>(() => hatchR2.Area);
            Assert.Equal(25.0, hatchR2.GeometricExtents.Min.X, 9);
            Assert.Equal(-5.0, hatchR2.GeometricExtents.Min.Y, 9);
            Assert.DoesNotContain("Hatch boundary associativity removed.", r2Lines);
        }

        [Fact]
        public void Row8_PeditOpenThenUndoOnHatchBoundary_KeepsHatchAssociativeAndWritesNoNotice()
        {
            // AutoCAD 2021 (.claude/tmp/nit41-review3/rv3.utf8.txt R4): PEDIT O, U, Enter on a closed RECTANG hatch
            // boundary leaves the polyline closed (70 = 1), the hatch associative (71 = 1) and writes no notice.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "RECTANG", "0,0", "20,20");
            string rect = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            Run(session, "-HATCH", "P", "SOLID", "A", "A", "Y", Enter, "S", new[] { rect }, Enter, Enter);
            string hatch = Assert.Single(All<DxfHatch>(document.ModelSpace)).Handle;

            int beforePedit = session.History.Count;
            Run(session, "PEDIT", new[] { rect }, "O", "U", Enter);

            Assert.False(session.IsRunning);
            Assert.True(((DxfPolyline)document.FindEntity(rect)).Closed);
            Assert.True(((DxfHatch)document.FindEntity(hatch)).Associative);
            Assert.DoesNotContain("Hatch boundary associativity removed.", session.History.Skip(beforePedit));
        }

        [Fact]
        public void Row8_PeditOpenOnClosedPolylineHatchBoundary_DefersNoticeUntilPeditEnds()
        {
            // AutoCAD 2021 (rv2 R1): PEDIT Open on a closed RECTANG hatch boundary drops associativity (70=0, 71=0)
            // and writes "Hatch boundary associativity removed." after PEDIT ends, not after the O prompt.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "RECTANG", "0,0", "20,20");
            DxfPolyline closedRect = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.True(closedRect.Closed);
            Run(session, "-HATCH", "P", "SOLID", "A", "A", "Y", Enter, "S", new[] { closedRect.Handle }, Enter, Enter);
            DxfHatch hatchR1 = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.True(hatchR1.Associative);

            int beforePedit = session.History.Count;
            Run(session, "PEDIT", new[] { closedRect.Handle }, "O");
            Assert.True(session.IsRunning);
            Assert.DoesNotContain("Hatch boundary associativity removed.", session.History.Skip(beforePedit));

            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.False(((DxfPolyline)document.FindEntity(closedRect.Handle)).Closed);
            Assert.False(((DxfHatch)document.FindEntity(hatchR1.Handle)).Associative);

            List<string> peditLines = session.History.Skip(beforePedit).ToList();
            int openEchoIndex = peditLines.FindIndex(l => l.EndsWith(": O", StringComparison.Ordinal));
            int exitPromptIndex = peditLines.FindIndex(openEchoIndex + 1, l =>
                l.StartsWith("Enter an option [Close/", StringComparison.Ordinal)
            );
            int noticeIndex = peditLines.FindIndex(l => l == "Hatch boundary associativity removed.");
            Assert.True(openEchoIndex >= 0, "Expected PEDIT Open echo in history.");
            Assert.True(exitPromptIndex > openEchoIndex, "Expected PEDIT exit prompt after Open.");
            Assert.Equal(exitPromptIndex + 1, noticeIndex);
            Assert.Single(peditLines, l => l == "Hatch boundary associativity removed.");
        }
    }
}
