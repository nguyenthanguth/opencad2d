using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXTEND of a DIMORDINATE and TRIM of a linear dimension (DIMLINEAR, DIMALIGNED, DIMROTATED),
    /// measured against AutoCAD 2021's console (accoreconsole).
    /// </summary>
    public sealed class DimensionTrimExtendTests
    {
        private static readonly ObjectSnap Snaps = new ObjectSnap(Tight) { Modes = CadSnapModes.Endpoint };

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static void Snap(CadCommandSession session, GeoPoint2 cursor)
        {
            CadSnapResult result = Snaps.Snap(session.Document.GetPickIndex(session.Document.ModelSpace), cursor, 2.0);
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        private static string Words(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().Single(m => !m.IsErased).Contents;

        [Fact]
        public void ExtendOrdinate_XDatum_ExtendsLeaderEndToBoundaryAhead_RedrawsAndUndoesInOneStep()
        {
            // AutoCAD 2021: X-datum ordinate 13=(10,0), 14=(10,10) extended to horizontal line y=20
            // moves 14 to (10,20), keeps 13=(10,0) and measurement 10.0, redraws the block, and undoes in one step.
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 20), P(30, 20), Enter);
            string boundary = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Start(document, "DIMORDINATE", P(10, 0), "X", P(10, 10));
            string ordHandle = Assert.Single(All<DxfOrdinateDimension>(document.ModelSpace)).Handle;
            string before = document.Database.ToText();

            Start(document, "EXTEND", "O", "S", "B", new[] { boundary }, Enter, P(10, 8), Enter);

            DxfOrdinateDimension after = Entity<DxfOrdinateDimension>(document, ordHandle);
            Near(new GeoPoint3(10, 0, 0), after.DefiningPoint);
            Near(new GeoPoint3(10, 20, 0), after.LeaderEndPoint);
            Assert.Equal(10.0, after.Measurement, 4);
            Assert.True(after.TextPosition.Y > 20.0);
            Assert.Equal("EXTEND", document.NextUndo.Name);

            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());

            // Quick mode, Fence, and Crossing also extend the ordinate to the boundary ahead (AutoCAD 2021 C2).
            Start(document, "EXTEND", P(10, 8), Enter);
            Near(new GeoPoint3(10, 20, 0), Entity<DxfOrdinateDimension>(document, ordHandle).LeaderEndPoint);
            Assert.True(document.Undo());

            Start(document, "EXTEND", "O", "S", "B", new[] { boundary }, Enter, "F", P(8, 8), P(12, 8), Enter, Enter);
            Near(new GeoPoint3(10, 20, 0), Entity<DxfOrdinateDimension>(document, ordHandle).LeaderEndPoint);
            Assert.True(document.Undo());

            Start(document, "EXTEND", "O", "S", "B", new[] { boundary }, Enter, "C", P(8, 7), P(12, 9), Enter);
            Near(new GeoPoint3(10, 20, 0), Entity<DxfOrdinateDimension>(document, ordHandle).LeaderEndPoint);

            // Oblique boundary (0,15)-(20,25) intersects x=10 at (10,20).
            Assert.True(document.Undo());
            CadDocument doc2 = Blank();
            Start(doc2, "LINE", P(0, 15), P(20, 25), Enter);
            string obliqueBnd = Assert.Single(All<DxfLine>(doc2.ModelSpace)).Handle;
            Start(doc2, "DIMORDINATE", P(10, 0), "X", P(10, 10));
            string ord2 = Assert.Single(All<DxfOrdinateDimension>(doc2.ModelSpace)).Handle;
            Start(doc2, "EXTEND", "O", "S", "B", new[] { obliqueBnd }, Enter, P(10, 8), Enter);
            Near(new GeoPoint3(10, 20, 0), Entity<DxfOrdinateDimension>(doc2, ord2).LeaderEndPoint);
        }

        [Fact]
        public void ExtendOrdinate_FeatureEndYDatumJoggedAndEdgeExtend_MatchAutoCad2021()
        {
            // AutoCAD 2021: X-datum 13=(10,0), 14=(10,10), pick near 13 (10,2) with boundary y=-10 moves 13 to (10,-10).
            CadDocument doc1 = Blank();
            Start(doc1, "LINE", P(0, -10), P(30, -10), Enter);
            string bBelow = Assert.Single(All<DxfLine>(doc1.ModelSpace)).Handle;
            Start(doc1, "DIMORDINATE", P(10, 0), "X", P(10, 10));
            string d1 = Assert.Single(All<DxfOrdinateDimension>(doc1.ModelSpace)).Handle;
            Start(doc1, "EXTEND", "O", "S", "B", new[] { bBelow }, Enter, P(10, 2), Enter);
            DxfOrdinateDimension after1 = Entity<DxfOrdinateDimension>(doc1, d1);
            Near(new GeoPoint3(10, -10, 0), after1.DefiningPoint);
            Near(new GeoPoint3(10, 10, 0), after1.LeaderEndPoint);
            Assert.Equal(10.0, after1.Measurement, 4);

            // AutoCAD 2021: Y-datum 13=(0,10), 14=(10,10), boundary x=25 -> 14=(25,10); boundary x=-10 -> 13=(-10,10).
            CadDocument doc2 = Blank();
            Start(doc2, "LINE", P(25, 0), P(25, 30), Enter);
            string bRight = All<DxfLine>(doc2.ModelSpace).Single().Handle;
            Start(doc2, "LINE", P(-10, 0), P(-10, 30), Enter);
            string bLeft = All<DxfLine>(doc2.ModelSpace).Single(l => l.Handle != bRight).Handle;
            Start(doc2, "DIMORDINATE", P(0, 10), "Y", P(10, 10));
            string d2 = Assert.Single(All<DxfOrdinateDimension>(doc2.ModelSpace)).Handle;
            Start(doc2, "EXTEND", "O", "S", "B", new[] { bRight }, Enter, P(8, 10), Enter);
            Near(new GeoPoint3(25, 10, 0), Entity<DxfOrdinateDimension>(doc2, d2).LeaderEndPoint);
            Start(doc2, "EXTEND", "O", "S", "B", new[] { bLeft }, Enter, P(2, 10), Enter);
            Near(new GeoPoint3(-10, 10, 0), Entity<DxfOrdinateDimension>(doc2, d2).DefiningPoint);

            // AutoCAD 2021: jogged X-datum 13=(10,0), 14=(15,10) extends along the chord 13-14:
            // extending 14 to y=20 moves 14 to (20,20); extending 13 to y=-10 moves 13 to (5,-10) and value becomes 5.0.
            CadDocument doc3 = Blank();
            Start(doc3, "LINE", P(0, 20), P(30, 20), Enter);
            string bTop = All<DxfLine>(doc3.ModelSpace).Single().Handle;
            Start(doc3, "LINE", P(0, -10), P(30, -10), Enter);
            string bBot = All<DxfLine>(doc3.ModelSpace).Single(l => l.Handle != bTop).Handle;
            Start(doc3, "DIMORDINATE", P(10, 0), "X", P(15, 10));
            string d3 = Assert.Single(All<DxfOrdinateDimension>(doc3.ModelSpace)).Handle;
            Start(doc3, "EXTEND", "O", "S", "B", new[] { bTop }, Enter, P(15, 9), Enter);
            Near(new GeoPoint3(20, 20, 0), Entity<DxfOrdinateDimension>(doc3, d3).LeaderEndPoint);
            Assert.True(doc3.Undo());
            Start(doc3, "EXTEND", "O", "S", "B", new[] { bBot }, Enter, P(10, 2), Enter);
            DxfOrdinateDimension afterJog = Entity<DxfOrdinateDimension>(doc3, d3);
            Near(new GeoPoint3(5, -10, 0), afterJog.DefiningPoint);
            Near(new GeoPoint3(15, 10, 0), afterJog.LeaderEndPoint);
            Assert.Equal(5.0, afterJog.Measurement, 4);
            Assert.Contains("5", Words(afterJog));

            // Edge=Extend (implied edge extension) extends 13=(10,0) to short line (20,-10)-(30,-10).
            CadDocument doc4 = Blank();
            Start(doc4, "LINE", P(20, -10), P(30, -10), Enter);
            string bShort = Assert.Single(All<DxfLine>(doc4.ModelSpace)).Handle;
            Start(doc4, "DIMORDINATE", P(10, 0), "X", P(10, 10));
            string d4 = Assert.Single(All<DxfOrdinateDimension>(doc4.ModelSpace)).Handle;
            Start(doc4, "EXTEND", "O", "S", "B", new[] { bShort }, Enter, "E", "E", P(10, 2), Enter);
            Near(new GeoPoint3(10, -10, 0), Entity<DxfOrdinateDimension>(doc4, d4).DefiningPoint);
        }

        [Fact]
        public void ExtendOrdinate_NoEdgeAhead_WritesAutoCadWording()
        {
            // AutoCAD 2021: boundary behind opposite end (y=-10 when picking near 14) writes "No edge in that direction.";
            // parallel (x=25), off-line short ((20,20)-(30,20)), already at 14 (y=10) or crossing middle (y=5)
            // write "Path does not intersect with the bounding edge.".
            CadDocument document = Blank();
            Start(document, "LINE", P(0, -10), P(30, -10), Enter);
            string bBehind = All<DxfLine>(document.ModelSpace).Last().Handle;
            Start(document, "LINE", P(25, -20), P(25, 30), Enter);
            string bParallel = All<DxfLine>(document.ModelSpace).Last().Handle;
            Start(document, "LINE", P(20, 20), P(30, 20), Enter);
            string bShort = All<DxfLine>(document.ModelSpace).Last().Handle;
            Start(document, "LINE", P(0, 10), P(30, 10), Enter);
            string bAt14 = All<DxfLine>(document.ModelSpace).Last().Handle;
            Start(document, "LINE", P(0, 5), P(30, 5), Enter);
            string bMid = All<DxfLine>(document.ModelSpace).Last().Handle;
            Start(document, "DIMORDINATE", P(10, 0), "X", P(10, 10));
            string d = Assert.Single(All<DxfOrdinateDimension>(document.ModelSpace)).Handle;

            CadCommandSession sBehind = Start(
                document,
                "EXTEND",
                "O",
                "S",
                "B",
                new[] { bBehind },
                Enter,
                P(10, 8),
                Enter
            );
            Assert.Contains("No edge in that direction.", sBehind.History);
            Near(new GeoPoint3(10, 10, 0), Entity<DxfOrdinateDimension>(document, d).LeaderEndPoint);

            foreach (string edge in new[] { bParallel, bShort, bAt14, bMid })
            {
                CadCommandSession sMiss = Start(
                    document,
                    "EXTEND",
                    "O",
                    "S",
                    "B",
                    new[] { edge },
                    Enter,
                    P(10, 8),
                    Enter
                );
                Assert.Contains("Path does not intersect with the bounding edge.", sMiss.History);
                Near(new GeoPoint3(10, 10, 0), Entity<DxfOrdinateDimension>(document, d).LeaderEndPoint);
            }
        }

        [Fact]
        public void ExtendOrdinate_Associative_KeepsTieForLeaderAndDisassociatesForFeature()
        {
            // AutoCAD 2021: extending 14 of an associative DIMORDINATE keeps associativity (no message, follows MOVE);
            // extending 13 disassociates with "Dimension disassociated.", and Undo restores associativity.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(10, 0), P(10, -5), Enter);
            string line = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(0, 20), P(30, 20), Enter);
            string bTop = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(0, -15), P(30, -15), Enter);
            string bBot = All<DxfLine>(document.ModelSpace).Last().Handle;

            Run(session, "DIMORDINATE");
            Snap(session, P(10.2, -0.1));
            Run(session, "X", P(10, 10));
            string ord = Assert.Single(All<DxfOrdinateDimension>(document.ModelSpace)).Handle;
            Assert.NotNull(Entity<DxfOrdinateDimension>(document, ord).DimAssoc);

            // Extend leader end 14 -> stays associative.
            CadCommandSession s1 = Start(document, "EXTEND", "O", "S", "B", new[] { bTop }, Enter, P(10, 8), Enter);
            Assert.DoesNotContain("Dimension disassociated.", s1.History);
            Assert.NotNull(Entity<DxfOrdinateDimension>(document, ord).DimAssoc);
            Near(new GeoPoint3(10, 20, 0), Entity<DxfOrdinateDimension>(document, ord).LeaderEndPoint);

            document.Selection.Set(new[] { line });
            Start(document, "MOVE", P(0, 0), P(5, 0));
            Near(new GeoPoint3(15, 0, 0), Entity<DxfOrdinateDimension>(document, ord).DefiningPoint);
            Near(new GeoPoint3(15, 20, 0), Entity<DxfOrdinateDimension>(document, ord).LeaderEndPoint);

            Assert.True(document.Undo());
            Assert.True(document.Undo());

            // Extend feature end 13 -> disassociates with "Dimension disassociated.".
            CadCommandSession s2 = Start(document, "EXTEND", "O", "S", "B", new[] { bBot }, Enter, P(10, 2), Enter);
            Assert.Contains("Dimension disassociated.", s2.History);
            DxfOrdinateDimension disassoc = Entity<DxfOrdinateDimension>(document, ord);
            Assert.Null(disassoc.DimAssoc);
            Near(new GeoPoint3(10, -15, 0), disassoc.DefiningPoint);

            document.Selection.Set(new[] { line });
            Start(document, "MOVE", P(0, 0), P(5, 0));
            Near(new GeoPoint3(10, -15, 0), Entity<DxfOrdinateDimension>(document, ord).DefiningPoint);

            // Undo MOVE and EXTEND restores associativity.
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.NotNull(Entity<DxfOrdinateDimension>(document, ord).DimAssoc);
            Near(new GeoPoint3(10, 0, 0), Entity<DxfOrdinateDimension>(document, ord).DefiningPoint);
        }

        [Fact]
        public void TrimDimLinear_HorizontalAndVertical_MovesPickedSideOriginRemeasuresAndUndoesInOneStep()
        {
            // AutoCAD 2021: horiz DIMLINEAR 13=(0,2), 14=(20,4), 10=(20,10), cut x=12:
            // pick right (16,10) -> 14=(12,3.2), 10=(12,10), value=12;
            // pick left (4,10) or (11,10) (left of cut even though nearer 14) -> 13=(12,3.2), value=8;
            // pick right extension line (20,6) -> 14=(12,3.2), value=12.
            CadDocument document = Blank();
            Start(document, "LINE", P(12, -5), P(12, 20), Enter);
            string cut = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Start(document, "DIMLINEAR", P(0, 2), P(20, 4), P(10, 10));
            string dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;
            string before = document.Database.ToText();

            Start(document, "TRIM", "O", "S", "T", new[] { cut }, Enter, P(16, 10), Enter);
            DxfRotatedDimension right = Entity<DxfRotatedDimension>(document, dim);
            Near(new GeoPoint3(0, 2, 0), right.XLine1Point);
            Near(new GeoPoint3(12, 3.2, 0), right.XLine2Point);
            Near(new GeoPoint3(12, 10, 0), right.DimLinePoint);
            Assert.Equal(12.0, right.Measurement, 4);
            Assert.Contains("12", Words(right));
            Assert.Equal("TRIM", document.NextUndo.Name);

            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());

            // Pick left of cutting edge at (11,10) (closer to 14 than 13, but on the left side of x=12).
            Start(document, "TRIM", "O", "S", "T", new[] { cut }, Enter, P(11, 10), Enter);
            DxfRotatedDimension left = Entity<DxfRotatedDimension>(document, dim);
            Near(new GeoPoint3(12, 3.2, 0), left.XLine1Point);
            Near(new GeoPoint3(20, 4, 0), left.XLine2Point);
            Near(new GeoPoint3(20, 10, 0), left.DimLinePoint);
            Assert.Equal(8.0, left.Measurement, 4);

            Assert.True(document.Undo());

            // Pick on right extension line (20,6).
            Start(document, "TRIM", "O", "S", "T", new[] { cut }, Enter, P(20, 6), Enter);
            Near(new GeoPoint3(12, 3.2, 0), Entity<DxfRotatedDimension>(document, dim).XLine2Point);

            // Vertical DIMLINEAR 13=(0,0), 14=(0,20), 10=(10,20), horizontal cut y=12, pick (10,16) -> 14=(0,12), 10=(10,12).
            CadDocument vdoc = Blank();
            Start(vdoc, "LINE", P(-5, 12), P(20, 12), Enter);
            string hcut = Assert.Single(All<DxfLine>(vdoc.ModelSpace)).Handle;
            Start(vdoc, "DIMLINEAR", P(0, 0), P(0, 20), P(10, 10));
            string vdim = Assert.Single(All<DxfRotatedDimension>(vdoc.ModelSpace)).Handle;
            Start(vdoc, "TRIM", "O", "S", "T", new[] { hcut }, Enter, P(10, 16), Enter);
            DxfRotatedDimension vafter = Entity<DxfRotatedDimension>(vdoc, vdim);
            Near(new GeoPoint3(0, 12, 0), vafter.XLine2Point);
            Near(new GeoPoint3(10, 12, 0), vafter.DimLinePoint);
            Assert.Equal(12.0, vafter.Measurement, 4);
        }

        [Fact]
        public void TrimDimLinear_ObliqueEdgeAlignedRotatedObliqueExtOverrideAndMovedText_MatchAutoCad2021()
        {
            // Oblique cutting edge (10,0)-(15,20) across horiz DIMLINEAR (0,0)-(20,0) at y=10:
            // intersects the origin chord at (10,0) (NOT dim line at 12.5), so 14=(10,0), value=10.
            CadDocument docOb = Blank();
            Start(docOb, "LINE", P(10, 0), P(15, 20), Enter);
            string cOb = Assert.Single(All<DxfLine>(docOb.ModelSpace)).Handle;
            Start(docOb, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            string dOb = Assert.Single(All<DxfRotatedDimension>(docOb.ModelSpace)).Handle;
            Start(docOb, "TRIM", "O", "S", "T", new[] { cOb }, Enter, P(17, 10), Enter);
            DxfRotatedDimension afterOb = Entity<DxfRotatedDimension>(docOb, dOb);
            Near(new GeoPoint3(10, 0, 0), afterOb.XLine2Point);
            Near(new GeoPoint3(10, 10, 0), afterOb.DimLinePoint);
            Assert.Equal(10.0, afterOb.Measurement, 4);

            // DIMALIGNED (0,0)-(20,10) at (5,15), cut x=10 -> 14=(10,5), 10=(5,15), value=sqrt(125)=11.1803.
            CadDocument docAl = Blank();
            Start(docAl, "LINE", P(10, -5), P(10, 25), Enter);
            string cAl = Assert.Single(All<DxfLine>(docAl.ModelSpace)).Handle;
            Start(docAl, "DIMALIGNED", P(0, 0), P(20, 10), P(5, 15));
            string dAl = Assert.Single(All<DxfAlignedDimension>(docAl.ModelSpace)).Handle;
            Start(docAl, "TRIM", "O", "S", "T", new[] { cAl }, Enter, P(14, 19.5), Enter);
            DxfAlignedDimension afterAl = Entity<DxfAlignedDimension>(docAl, dAl);
            Near(new GeoPoint3(10, 5, 0), afterAl.XLine2Point);
            Near(new GeoPoint3(5, 15, 0), afterAl.DimLinePoint);
            Assert.Equal(Math.Sqrt(125.0), afterAl.Measurement, 4);

            // DIMROTATED 30 deg (0,0)-(20,10) at (5,15), cut x=10 -> 14=(10,5), value=11.1603.
            CadDocument docRot = Blank();
            Start(docRot, "LINE", P(10, -5), P(10, 25), Enter);
            string cRot = Assert.Single(All<DxfLine>(docRot.ModelSpace)).Handle;
            Start(docRot, "DIMLINEAR", P(0, 0), P(20, 10), "R", "30", P(5, 15));
            string dRot = Assert.Single(All<DxfRotatedDimension>(docRot.ModelSpace)).Handle;
            Start(docRot, "TRIM", "O", "S", "T", new[] { cRot }, Enter, P(14, 19.5), Enter);
            DxfRotatedDimension afterRot = Entity<DxfRotatedDimension>(docRot, dRot);
            Near(new GeoPoint3(10, 5, 0), afterRot.XLine2Point);
            double expectedRot = 10.0 * Math.Cos(Math.PI / 6.0) + 5.0 * Math.Sin(Math.PI / 6.0);
            Assert.Equal(expectedRot, afterRot.Measurement, 4);

            // Oblique extension lines (DIMEDIT Oblique 30): 10 stays along 30 deg slant from new 14=(12,0).
            CadDocument docObl = Blank();
            Start(docObl, "LINE", P(12, -5), P(12, 20), Enter);
            string cObl = Assert.Single(All<DxfLine>(docObl.ModelSpace)).Handle;
            Start(docObl, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            string dObl = Assert.Single(All<DxfRotatedDimension>(docObl.ModelSpace)).Handle;
            Start(docObl, "DIMEDIT", "O", new[] { dObl }, Enter, "30");
            Start(docObl, "TRIM", "O", "S", "T", new[] { cObl }, Enter, P(18, 10), Enter);
            DxfRotatedDimension afterObl = Entity<DxfRotatedDimension>(docObl, dObl);
            Near(new GeoPoint3(12, 0, 0), afterObl.XLine2Point);
            Near(new GeoPoint3(12.0 + 10.0 / Math.Tan(Math.PI / 6.0), 10, 0), afterObl.DimLinePoint);

            // Custom text override and custom text position are preserved.
            CadDocument docTxt = Blank();
            Start(docTxt, "LINE", P(12, -5), P(12, 25), Enter);
            string cTxt = Assert.Single(All<DxfLine>(docTxt.ModelSpace)).Handle;
            Start(docTxt, "DIMLINEAR", P(0, 0), P(20, 0), "T", "CUSTOM", P(10, 10));
            string dTxt = Assert.Single(All<DxfRotatedDimension>(docTxt.ModelSpace)).Handle;
            Start(docTxt, "DIMTEDIT", P(10, 10), P(5, 15));
            Start(docTxt, "TRIM", "O", "S", "T", new[] { cTxt }, Enter, P(16, 15), Enter);
            DxfRotatedDimension afterTxt = Entity<DxfRotatedDimension>(docTxt, dTxt);
            Assert.Equal("CUSTOM", afterTxt.DimensionText);
            Assert.False(afterTxt.UsingDefaultTextPosition);
            Near(new GeoPoint3(5, 15, 0), afterTxt.TextPosition);
            Near(new GeoPoint3(12, 0, 0), afterTxt.XLine2Point);
        }

        [Fact]
        public void TrimDimLinear_SplitRefusalEdgeModeQuickStandardAndShiftSelect_MatchAutoCad2021()
        {
            // Two cutting edges x=6 and x=14: picking middle (10,10) writes "Dimensions may not be split";
            // picking right (17,10) trims to 14; picking left (3,10) trims to 6.
            CadDocument doc = Blank();
            Start(doc, "LINE", P(6, -5), P(6, 20), Enter);
            string c6 = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Start(doc, "LINE", P(14, -5), P(14, 20), Enter);
            string c14 = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Start(doc, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            string dim = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace)).Handle;

            CadCommandSession split = Start(doc, "TRIM", "O", "S", "T", new[] { c6, c14 }, Enter, P(10, 10), Enter);
            Assert.Contains("Dimensions may not be split", split.History);
            Assert.Equal(20.0, Entity<DxfRotatedDimension>(doc, dim).Measurement, 4);

            Start(doc, "TRIM", "O", "S", "T", new[] { c6, c14 }, Enter, P(17, 10), Enter);
            Near(new GeoPoint3(14, 0, 0), Entity<DxfRotatedDimension>(doc, dim).XLine2Point);
            Assert.True(doc.Undo());
            Start(doc, "TRIM", "O", "S", "T", new[] { c6, c14 }, Enter, P(3, 10), Enter);
            Near(new GeoPoint3(6, 0, 0), Entity<DxfRotatedDimension>(doc, dim).XLine1Point);

            // Short cutting edge only crossing dim line (12,8)-(12,15): misses with Edge=None, trims with Edge=Extend.
            CadDocument docEdge = Blank();
            Start(docEdge, "LINE", P(12, 8), P(12, 15), Enter);
            string cDimOnly = All<DxfLine>(docEdge.ModelSpace).Last().Handle;
            Start(docEdge, "LINE", P(-5, 5), P(25, 5), Enter);
            string cHoriz = All<DxfLine>(docEdge.ModelSpace).Last().Handle;
            Start(docEdge, "LINE", P(0, -5), P(0, 20), Enter);
            string cAtOrigin = All<DxfLine>(docEdge.ModelSpace).Last().Handle;
            Start(docEdge, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            string dEdge = Assert.Single(All<DxfRotatedDimension>(docEdge.ModelSpace)).Handle;

            foreach (string edge in new[] { cDimOnly, cHoriz, cAtOrigin })
            {
                CadCommandSession miss = Start(docEdge, "TRIM", "O", "S", "T", new[] { edge }, Enter, P(16, 10), Enter);
                Assert.Contains("Does not intersect with the cutting edge.", miss.History);
                Assert.Equal(20.0, Entity<DxfRotatedDimension>(docEdge, dEdge).Measurement, 4);
            }

            Start(docEdge, "TRIM", "O", "S", "T", new[] { cDimOnly }, Enter, "E", "E", P(16, 10), Enter);
            Near(new GeoPoint3(12, 0, 0), Entity<DxfRotatedDimension>(docEdge, dEdge).XLine2Point);

            // Quick mode: erases a picked linear dimension when no explicit cutting edges are chosen (even with a
            // crossing line); explicit cuTting edges trims to a crossing edge and does NOT erase on a miss.
            CadDocument docQuick = Blank();
            Start(docQuick, "LINE", P(12, -5), P(12, 20), Enter);
            string cQuick = Assert.Single(All<DxfLine>(docQuick.ModelSpace)).Handle;
            Start(docQuick, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            string dQuick = Assert.Single(All<DxfRotatedDimension>(docQuick.ModelSpace)).Handle;
            Start(docQuick, "TRIM", "T", new[] { cQuick }, Enter, P(16, 10), Enter);
            Near(new GeoPoint3(12, 0, 0), Entity<DxfRotatedDimension>(docQuick, dQuick).XLine2Point);
            Assert.True(docQuick.Undo());
            Start(docQuick, "TRIM", P(16, 10), Enter);
            Assert.Null(docQuick.FindEntity(dQuick));

            CadDocument docQuickErase = Blank();
            Start(docQuickErase, "LINE", P(30, -5), P(30, 20), Enter);
            string cFar = Assert.Single(All<DxfLine>(docQuickErase.ModelSpace)).Handle;
            Start(docQuickErase, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            string dErase = Assert.Single(All<DxfRotatedDimension>(docQuickErase.ModelSpace)).Handle;
            CadCommandSession sExplicit = Start(docQuickErase, "TRIM", "T", new[] { cFar }, Enter, P(16, 10), Enter);
            Assert.Contains("Does not intersect with the cutting edge.", sExplicit.History);
            Assert.NotNull(docQuickErase.FindEntity(dErase));

            Start(docQuickErase, "TRIM", P(16, 10), Enter);
            Assert.Null(docQuickErase.FindEntity(dErase));

            // Shift-select: TRIM+Shift extends DIMORDINATE; EXTEND+Shift with explicit boundary edge trims DIMLINEAR.
            CadDocument docShift = Blank();
            Start(docShift, "LINE", P(0, 20), P(30, 20), Enter);
            Start(docShift, "DIMORDINATE", P(10, 0), "X", P(10, 10));
            string ordShift = Assert.Single(All<DxfOrdinateDimension>(docShift.ModelSpace)).Handle;
            CadCommandSession sTrimShift = Start(docShift, "TRIM");
            sTrimShift.Feed(P(10, 8), true);
            Run(sTrimShift, Enter);
            Near(new GeoPoint3(10, 20, 0), Entity<DxfOrdinateDimension>(docShift, ordShift).LeaderEndPoint);

            CadDocument docShift2 = Blank();
            Start(docShift2, "LINE", P(12, -5), P(12, 20), Enter);
            string cShift = Assert.Single(All<DxfLine>(docShift2.ModelSpace)).Handle;
            Start(docShift2, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            string linShift = Assert.Single(All<DxfRotatedDimension>(docShift2.ModelSpace)).Handle;
            CadCommandSession sExtShift = Start(docShift2, "EXTEND", "O", "S", "B", new[] { cShift }, Enter);
            sExtShift.Feed(P(16, 10), true);
            Run(sExtShift, Enter);
            Near(new GeoPoint3(12, 0, 0), Entity<DxfRotatedDimension>(docShift2, linShift).XLine2Point);

            // EXTEND+Shift in Quick mode has no cutting edges, so it trims as TRIM Quick does: the dimension is erased.
            CadDocument docShift3 = Blank();
            Start(docShift3, "LINE", P(12, -5), P(12, 20), Enter);
            Start(docShift3, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            string linQuick = Assert.Single(All<DxfRotatedDimension>(docShift3.ModelSpace)).Handle;
            CadCommandSession sExtQuick = Start(docShift3, "EXTEND");
            sExtQuick.Feed(P(16, 10), true);
            Run(sExtQuick, Enter);
            Assert.Null(docShift3.FindEntity(linQuick));
        }

        [Fact]
        public void TrimDimLinear_Associative_DropsOnlyTrimmedExtensionAndRestoresOnUndo()
        {
            // AutoCAD 2021: 2-of-2 tied DIMLINEAR trimmed on right drops only the right tie and writes
            // "Dimension extension disassociated."; untrimmed left tie still follows MOVE; trimming the
            // remaining left tie writes "Dimension disassociated."; Undo restores both ties.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(0, -5), Enter);
            string lnA = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(20, 0), P(20, -5), Enter);
            string lnB = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(6, -5), P(6, 20), Enter);
            string c6 = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(14, -5), P(14, 20), Enter);
            string c14 = All<DxfLine>(document.ModelSpace).Last().Handle;

            Run(session, "DIMLINEAR");
            Snap(session, P(0.2, -0.1));
            Snap(session, P(19.8, -0.1));
            Run(session, P(10, 10));
            string dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;
            Assert.Equal(2, Entity<DxfRotatedDimension>(document, dim).DimAssoc.PointReferences.Count);

            // First trim: right side (point index 1) dropped, left side (point index 0) kept.
            CadCommandSession s1 = Start(document, "TRIM", "O", "S", "T", new[] { c14 }, Enter, P(17, 10), Enter);
            Assert.Contains("Dimension extension disassociated.", s1.History);
            Assert.DoesNotContain("Dimension disassociated.", s1.History);
            DxfRotatedDimension after1 = Entity<DxfRotatedDimension>(document, dim);
            Near(new GeoPoint3(14, 0, 0), after1.XLine2Point);
            Assert.NotNull(after1.DimAssoc);
            Assert.Equal(0, Assert.Single(after1.DimAssoc.PointReferences).PointIndex);

            // Moving lnA still updates XLine1Point; moving lnB does not change XLine2Point.
            document.Selection.Set(new[] { lnA });
            Start(document, "MOVE", P(0, 0), P(2, 0));
            Near(new GeoPoint3(2, 0, 0), Entity<DxfRotatedDimension>(document, dim).XLine1Point);
            Assert.Equal(12.0, Entity<DxfRotatedDimension>(document, dim).Measurement, 4);

            document.Selection.Set(new[] { lnB });
            Start(document, "MOVE", P(0, 0), P(5, 0));
            Near(new GeoPoint3(14, 0, 0), Entity<DxfRotatedDimension>(document, dim).XLine2Point);

            Assert.True(document.Undo());
            Assert.True(document.Undo());

            // Second trim: left side (the only remaining tie) dropped -> "Dimension disassociated.".
            CadCommandSession s2 = Start(document, "TRIM", "O", "S", "T", new[] { c6 }, Enter, P(3, 10), Enter);
            Assert.Contains("Dimension disassociated.", s2.History);
            DxfRotatedDimension after2 = Entity<DxfRotatedDimension>(document, dim);
            Near(new GeoPoint3(6, 0, 0), after2.XLine1Point);
            Assert.Null(after2.DimAssoc);

            // Undoing both trims restores both ties; moving lnB now updates the dimension again.
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal(2, Entity<DxfRotatedDimension>(document, dim).DimAssoc.PointReferences.Count);
            document.Selection.Set(new[] { lnB });
            Start(document, "MOVE", P(0, 0), P(5, 0));
            Near(new GeoPoint3(25, 0, 0), Entity<DxfRotatedDimension>(document, dim).XLine2Point);
            Assert.Equal(25.0, Entity<DxfRotatedDimension>(document, dim).Measurement, 4);
        }

        [Fact]
        public void TrimDimLinear_OneOfTwoAssociativeInnerUndoLockedLayerAndPreview_WorkCleanly()
        {
            // 1-of-2 associative DIMLINEAR: trimming the untied left side writes no message and keeps the right tie;
            // trimming the only tied right side writes "Dimension disassociated."; inner Undo inside TRIM restores it.
            CadDocument doc = Blank();
            CadCommandSession s = Session(doc);
            s.Tolerance = Tolerance.Default;
            Run(s, "LINE", P(20, 0), P(20, -5), Enter);
            string lnB = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Run(s, "LINE", P(12, -5), P(12, 20), Enter);
            string c12 = All<DxfLine>(doc.ModelSpace).Last().Handle;

            Run(s, "DIMLINEAR", P(0, 0));
            Snap(s, P(19.8, -0.1));
            Run(s, P(10, 10));
            string dim = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace)).Handle;

            CadCommandSession sUntied = Start(doc, "TRIM", "O", "S", "T", new[] { c12 }, Enter, P(4, 10), Enter);
            Assert.DoesNotContain("Dimension disassociated.", sUntied.History);
            Assert.DoesNotContain("Dimension extension disassociated.", sUntied.History);
            Assert.NotNull(Entity<DxfRotatedDimension>(doc, dim).DimAssoc);
            doc.Selection.Set(new[] { lnB });
            Start(doc, "MOVE", P(0, 0), P(5, 0));
            Near(new GeoPoint3(25, 0, 0), Entity<DxfRotatedDimension>(doc, dim).XLine2Point);
            Assert.True(doc.Undo());
            Assert.True(doc.Undo());

            // Inner Undo inside TRIM restores geometry and associativity.
            CadCommandSession sTied = Start(doc, "TRIM", "O", "S", "T", new[] { c12 }, Enter, P(16, 10));
            Near(new GeoPoint3(12, 0, 0), Entity<DxfRotatedDimension>(doc, dim).XLine2Point);
            Assert.Contains("Dimension disassociated.", sTied.History);
            Run(sTied, "U", Enter);
            Assert.NotNull(Entity<DxfRotatedDimension>(doc, dim).DimAssoc);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfRotatedDimension>(doc, dim).XLine2Point);

            // Hover previews for TRIM (linear) and EXTEND (ordinate) return display items without mutating the drawing.
            CadCommandSession trimPrev = Start(doc, "TRIM");
            CadPreview previewTrim = trimPrev.Prompt.Preview;
            Assert.True(previewTrim.Fades);
            Assert.NotEmpty(previewTrim.Items(P(16, 10)));
            Near(new GeoPoint3(20, 0, 0), Entity<DxfRotatedDimension>(doc, dim).XLine2Point);
            trimPrev.Escape();

            CadDocument ordDoc = Blank();
            Start(ordDoc, "LINE", P(0, 20), P(30, 20), Enter);
            Start(ordDoc, "DIMORDINATE", P(10, 0), "X", P(10, 10));
            string ord = Assert.Single(All<DxfOrdinateDimension>(ordDoc.ModelSpace)).Handle;
            CadCommandSession extPrev = Start(ordDoc, "EXTEND");
            CadPreview previewExt = extPrev.Prompt.Preview;
            Assert.False(previewExt.Fades);
            Assert.NotEmpty(previewExt.Items(P(10, 8)));
            Near(new GeoPoint3(10, 10, 0), Entity<DxfOrdinateDimension>(ordDoc, ord).LeaderEndPoint);
            extPrev.Escape();

            // Locked layer refuses both EXTEND of ordinate and TRIM of linear dimension with AutoCAD's count wording.
            Assert.True(CadLayerEditor.SetLocked(ordDoc, "0", true).Succeeded);
            CadCommandSession lockedExt = Start(ordDoc, "EXTEND", P(10, 8), Enter);
            Assert.Contains("1 was on a locked layer.", lockedExt.History);

            Assert.True(CadLayerEditor.SetLocked(doc, "0", true).Succeeded);
            CadCommandSession lockedTrim = Start(doc, "TRIM", P(16, 10), Enter);
            Assert.Contains("1 was on a locked layer.", lockedTrim.History);
        }

        [Fact]
        public void TrimDimLinear_FenceAndCrossing_WriteCannotTrimAndLeaveDimensionUnchanged()
        {
            // Measured in AutoCAD 2021 (item1-trim-dims-clean.txt Cases 2 & 5):
            // TRIM with Fence or Crossing over a DIMLINEAR or DIMALIGNED writes "Cannot TRIM this object."
            // and leaves the dimension untouched in both Standard mode (explicit edge) and Quick mode.
            CadDocument doc = Blank();
            Start(doc, "LINE", P(12, -5), P(12, 50), Enter);
            string cut = Assert.Single(All<DxfLine>(doc.ModelSpace)).Handle;
            Start(doc, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            string lin = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace)).Handle;
            Start(doc, "DIMALIGNED", P(0, 30), P(20, 40), P(10, 45));
            string ali = Assert.Single(All<DxfAlignedDimension>(doc.ModelSpace)).Handle;

            // Standard mode with explicit cutting edge: Fence & Crossing over DIMLINEAR and DIMALIGNED.
            CadCommandSession stdFenceLin = Start(
                doc,
                "TRIM",
                "O",
                "S",
                "T",
                new[] { cut },
                Enter,
                "F",
                P(15, -2),
                P(15, 12),
                Enter,
                Enter
            );
            Assert.Contains("Cannot TRIM this object.", stdFenceLin.History);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfRotatedDimension>(doc, lin).XLine2Point);

            CadCommandSession stdCrossLin = Start(
                doc,
                "TRIM",
                "O",
                "S",
                "T",
                new[] { cut },
                Enter,
                "C",
                P(14, -2),
                P(18, 12),
                Enter
            );
            Assert.Contains("Cannot TRIM this object.", stdCrossLin.History);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfRotatedDimension>(doc, lin).XLine2Point);

            CadCommandSession stdFenceAli = Start(
                doc,
                "TRIM",
                "O",
                "S",
                "T",
                new[] { cut },
                Enter,
                "F",
                P(15, 30),
                P(15, 50),
                Enter,
                Enter
            );
            Assert.Contains("Cannot TRIM this object.", stdFenceAli.History);
            Near(new GeoPoint3(20, 40, 0), Entity<DxfAlignedDimension>(doc, ali).XLine2Point);

            CadCommandSession stdCrossAli = Start(
                doc,
                "TRIM",
                "O",
                "S",
                "T",
                new[] { cut },
                Enter,
                "C",
                P(14, 30),
                P(18, 50),
                Enter
            );
            Assert.Contains("Cannot TRIM this object.", stdCrossAli.History);
            Near(new GeoPoint3(20, 40, 0), Entity<DxfAlignedDimension>(doc, ali).XLine2Point);

            // Quick mode: Fence & Crossing over DIMLINEAR also writes "Cannot TRIM this object." and leaves it.
            CadCommandSession quickFence = Start(doc, "TRIM", "F", P(15, -2), P(15, 12), Enter, Enter);
            Assert.Contains("Cannot TRIM this object.", quickFence.History);
            Assert.NotNull(doc.FindEntity(lin));
            Near(new GeoPoint3(20, 0, 0), Entity<DxfRotatedDimension>(doc, lin).XLine2Point);

            CadCommandSession quickCross = Start(doc, "TRIM", "C", P(14, -2), P(18, 12), Enter);
            Assert.Contains("Cannot TRIM this object.", quickCross.History);
            Assert.NotNull(doc.FindEntity(lin));
            Near(new GeoPoint3(20, 0, 0), Entity<DxfRotatedDimension>(doc, lin).XLine2Point);
        }

        [Fact]
        public void TrimDimLinear_QuickModeAndStandardSelectAll_MatchAutoCad2021()
        {
            // Measured in AutoCAD 2021 (item1-trim-dims-clean.txt Cases 3, 4 & 6):
            // - Quick mode (no explicit cutting edges) erases a picked linear/aligned dimension even when a line crosses it.
            // - Quick mode with explicit cuTting edges trims it to the explicit edge.
            // - Standard mode <select all> (no explicit cutting edges) writes "Does not intersect with the cutting edge."
            CadDocument doc = Blank();
            Start(doc, "LINE", P(12, -5), P(12, 50), Enter);
            string cut = Assert.Single(All<DxfLine>(doc.ModelSpace)).Handle;
            Start(doc, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            string lin = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace)).Handle;
            Start(doc, "DIMALIGNED", P(0, 30), P(20, 40), P(10, 45));
            string ali = Assert.Single(All<DxfAlignedDimension>(doc.ModelSpace)).Handle;

            // Standard mode <select all>: writes "Does not intersect with the cutting edge." and leaves unchanged.
            CadCommandSession stdAll = Start(doc, "TRIM", "O", "S", P(15, 10), Enter);
            Assert.Contains("Does not intersect with the cutting edge.", stdAll.History);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfRotatedDimension>(doc, lin).XLine2Point);

            // Quick mode with explicit cuTting edges: trims to x=12.
            Start(doc, "TRIM", "T", new[] { cut }, Enter, P(15, 10), Enter);
            Near(new GeoPoint3(12, 0, 0), Entity<DxfRotatedDimension>(doc, lin).XLine2Point);
            Assert.True(doc.Undo());
            Near(new GeoPoint3(20, 0, 0), Entity<DxfRotatedDimension>(doc, lin).XLine2Point);

            // Quick mode (no explicit cutting edges): erases both DIMLINEAR and DIMALIGNED despite x=12 crossing them.
            Start(doc, "TRIM", P(15, 10), P(15, 47.5), Enter);
            Assert.Null(doc.FindEntity(lin));
            Assert.Null(doc.FindEntity(ali));
            Assert.True(doc.Undo());
            Assert.NotNull(doc.FindEntity(lin));
            Assert.NotNull(doc.FindEntity(ali));
        }

        [Fact]
        public void TrimAndExtend_OnNegativeZRotatedAndAlignedObliqueDimensions_MatchAutoCad2021()
        {
            // AutoCAD 2021 (accoreconsole, MIRROR3D _XY -> Normal=(0,0,-1)):
            // 1) Rotated (0,500)-(100,500), Rotation=30 deg (world line angle 150 deg), Oblique=225 deg (world ext -75 deg),
            //    DimLinePoint=(118.660254, 430.358984):
            //    - TRIM at x=40 near XLine2 -> 14=(40,500), 10=(47.6795, 471.340), 42=34.6410
            //    - TRIM at x=40 near XLine1 -> 13=(40,500), 10 unchanged, 42=51.9615
            //    - EXTEND to x=140 near XLine2 -> 14=(140,500), 10=(165.9808, 403.0385), 42=121.2436
            //    - EXTEND to x=-40 near XLine1 -> 13=(-40,500), 10 unchanged, 42=121.2436
            CadDocument doc = Blank();
            Start(doc, "LINE", P(40, 450), P(40, 550), Enter);
            string cut = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Start(doc, "LINE", P(140, 450), P(140, 550), Enter);
            string extRight = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Start(doc, "LINE", P(-40, 450), P(-40, 550), Enter);
            string extLeft = All<DxfLine>(doc.ModelSpace).Last().Handle;

            Start(doc, "DIMLINEAR", P(0, 500), P(100, 500), "R", "150", P(50, 470));
            DxfRotatedDimension rot = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            rot.Normal = new GeoVector3(0, 0, -1);
            rot.Rotation = Math.PI / 6.0;
            rot.Oblique = 225.0 * Math.PI / 180.0;
            rot.DimLinePoint = new GeoPoint3(118.6602540378443, 430.3589838486225, 0.0);
            Start(doc, "DIMOVERRIDE", "DIMEXE", "0.18", Enter, new[] { rot.Handle }, Enter);
            string rotHandle = rot.Handle;

            // Pick near XLine2 extension line (near (100, 500) -> (118.66, 430.36)).
            Start(doc, "TRIM", "O", "S", "T", new[] { cut }, Enter, P(109.33, 465.18), Enter);
            DxfRotatedDimension afterTrim2 = Entity<DxfRotatedDimension>(doc, rotHandle);
            Assert.Equal(-1.0, afterTrim2.Normal.Z, 9);
            Near(new GeoPoint3(0, 500, 0), afterTrim2.XLine1Point, 1E-4);
            Near(new GeoPoint3(40, 500, 0), afterTrim2.XLine2Point, 1E-4);
            Near(new GeoPoint3(47.679492, 471.339746, 0), afterTrim2.DimLinePoint, 1E-4);
            Assert.Equal(34.641016, afterTrim2.Measurement, 4);

            Assert.True(doc.Undo());

            // Pick near XLine1 side (on dimension line near (10, 493)).
            Start(doc, "TRIM", "O", "S", "T", new[] { cut }, Enter, P(10.0, 493.08), Enter);
            DxfRotatedDimension afterTrim1 = Entity<DxfRotatedDimension>(doc, rotHandle);
            Assert.Equal(-1.0, afterTrim1.Normal.Z, 9);
            Near(new GeoPoint3(40, 500, 0), afterTrim1.XLine1Point, 1E-4);
            Near(new GeoPoint3(100, 500, 0), afterTrim1.XLine2Point, 1E-4);
            Near(new GeoPoint3(118.660254, 430.358984, 0), afterTrim1.DimLinePoint, 1E-4);
            Assert.Equal(51.961524, afterTrim1.Measurement, 4);

            Assert.True(doc.Undo());

            // EXTEND near XLine2 to x=140.
            Start(doc, "EXTEND", "O", "S", "B", new[] { extRight }, Enter, P(109.33, 465.18), Enter);
            DxfRotatedDimension afterExt2 = Entity<DxfRotatedDimension>(doc, rotHandle);
            Assert.Equal(-1.0, afterExt2.Normal.Z, 9);
            Near(new GeoPoint3(0, 500, 0), afterExt2.XLine1Point, 1E-4);
            Near(new GeoPoint3(140, 500, 0), afterExt2.XLine2Point, 1E-4);
            Near(new GeoPoint3(165.980762, 403.038476, 0), afterExt2.DimLinePoint, 1E-4);
            Assert.Equal(121.243557, afterExt2.Measurement, 4);

            Assert.True(doc.Undo());

            // EXTEND near XLine1 to x=-40.
            Start(doc, "EXTEND", "O", "S", "B", new[] { extLeft }, Enter, P(10.0, 493.08), Enter);
            DxfRotatedDimension afterExt1 = Entity<DxfRotatedDimension>(doc, rotHandle);
            Assert.Equal(-1.0, afterExt1.Normal.Z, 9);
            Near(new GeoPoint3(-40, 500, 0), afterExt1.XLine1Point, 1E-4);
            Near(new GeoPoint3(100, 500, 0), afterExt1.XLine2Point, 1E-4);
            Near(new GeoPoint3(118.660254, 430.358984, 0), afterExt1.DimLinePoint, 1E-4);
            Assert.Equal(121.243557, afterExt1.Measurement, 4);

            // 2) Aligned (0,1000)-(100,1000), Normal=(0,0,-1), Oblique=75 deg (world ext 105 deg), DimLinePoint=(91.961524, 1030):
            //    - TRIM at x=40 near XLine2 -> 14=(40,1000), 10=(31.9615, 1030)
            //    - EXTEND to x=140 near XLine2 -> 14=(140,1000), 10=(131.9615, 1030)
            CadDocument docAli = Blank();
            Start(docAli, "LINE", P(40, 950), P(40, 1050), Enter);
            string cutAli = All<DxfLine>(docAli.ModelSpace).Last().Handle;
            Start(docAli, "LINE", P(140, 950), P(140, 1050), Enter);
            string extAli = All<DxfLine>(docAli.ModelSpace).Last().Handle;

            Start(docAli, "DIMALIGNED", P(0, 1000), P(100, 1000), P(50, 1030));
            DxfAlignedDimension ali = Assert.Single(All<DxfAlignedDimension>(docAli.ModelSpace));
            ali.Normal = new GeoVector3(0, 0, -1);
            ali.Oblique = 75.0 * Math.PI / 180.0;
            ali.DimLinePoint = new GeoPoint3(91.96152422706632, 1030.0, 0.0);
            Start(docAli, "DIMOVERRIDE", "DIMEXE", "0.18", Enter, new[] { ali.Handle }, Enter);
            string aliHandle = ali.Handle;

            Start(docAli, "TRIM", "O", "S", "T", new[] { cutAli }, Enter, P(85, 1030), Enter);
            DxfAlignedDimension aliTrim = Entity<DxfAlignedDimension>(docAli, aliHandle);
            Near(new GeoPoint3(40, 1000, 0), aliTrim.XLine2Point, 1E-4);
            Near(new GeoPoint3(31.961524, 1030, 0), aliTrim.DimLinePoint, 1E-4);

            Assert.True(docAli.Undo());

            Start(docAli, "EXTEND", "O", "S", "B", new[] { extAli }, Enter, P(85, 1030), Enter);
            DxfAlignedDimension aliExt = Entity<DxfAlignedDimension>(docAli, aliHandle);
            Near(new GeoPoint3(140, 1000, 0), aliExt.XLine2Point, 1E-4);
            Near(new GeoPoint3(131.961524, 1030, 0), aliExt.DimLinePoint, 1E-4);
        }
    }
}
