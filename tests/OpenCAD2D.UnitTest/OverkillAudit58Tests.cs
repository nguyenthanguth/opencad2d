using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit58 OVERKILL / -OVERKILL findings (H2, H3, H4, L1),
    /// pinned against AutoCAD 2021 headless accoreconsole measurements.
    /// </summary>
    public class OverkillAudit58Tests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-4, 1E-6);

        private static CadDocument Blank() => CadDocument.From(new DxfDatabase("AC1027"), "overkill-audit58.dxf");

        private static CadCommandSession Start(CadDocument doc)
        {
            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;
            return session;
        }

        private static string[] AllHandles(CadDocument doc) =>
            doc.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        private static readonly ObjectSnap EndpointSnaps = new ObjectSnap(Tol) { Modes = CadSnapModes.Endpoint };

        private static void Snap(CadCommandSession session, GeoPoint2 cursor)
        {
            CadSnapResult result = EndpointSnaps.Snap(
                session.Document.GetPickIndex(session.Document.ModelSpace),
                cursor,
                2.0
            );
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        private static CadCommandSession RunOverkill(CadDocument doc, params object[] options)
        {
            CadCommandSession session = Start(doc);
            Run(session, "-OVERKILL", AllHandles(doc), Enter);
            Run(session, options);
            Run(session, "D");
            Assert.False(session.IsRunning);
            return session;
        }

        // AutoCAD 2021 deletes the first of two MINSERTs of 3 by 2 that differ in their column spacing alone, 20 and 30
        // (C47); they draw different things, and both are kept here on purpose.
        [Fact]
        public void MInsertsThatDifferInSpacingAlone_AreBothKept()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);
            session.Feed("(entmake (list '(0 . \"BLOCK\") '(2 . \"B\") '(70 . 0) '(10 0.0 0.0 0.0)))");
            session.Feed("(entmake (list '(0 . \"LINE\") '(10 0.0 0.0 0.0) '(11 5.0 0.0 0.0)))");
            session.Feed("(entmake (list '(0 . \"ENDBLK\")))");
            Run(session, "MINSERT", "B", "0,0", "1", "1", "0", "2", "3", "10", "20");
            Run(session, "MINSERT", "B", "0,0", "1", "1", "0", "2", "3", "10", "30");
            Assert.Equal(2, AllHandles(doc).Length);

            RunOverkill(doc);

            Assert.Equal(
                new[] { 20.0, 30.0 },
                doc.ModelSpace.Block.OfType<DxfMInsertBlock>()
                    .Where(m => !m.IsErased)
                    .Select(m => m.ColumnSpacing)
                    .OrderBy(x => x)
                    .ToArray()
            );
        }

        // ---- L1: -OVERKILL prompt wording and non-numeric tolerance refusal ----

        [Fact]
        public void L1_Overkill_SegmentWidthPromptAndNonNumericToleranceMessage_MatchAutoCad2021()
        {
            CadDocument doc = Blank();
            doc.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadCommandSession session = Start(doc);
            Run(session, "-OVERKILL", AllHandles(doc), Enter);

            Run(session, "P", "D");
            Assert.Equal("Ignore segment widths [Yes/No] <No>:", session.PromptText);
            Run(session, "N", "Y");

            Run(session, "O");
            Assert.Equal("Specify tolerance for object comparison precision <0.000001>:", session.PromptText);
            Run(session, "abc");
            Assert.Contains("Requires numeric value.", session.History);
            Assert.Contains("The tolerance value must be numeric and non-negative.", session.History);
            Assert.Equal("Specify tolerance for object comparison precision <0.000001>:", session.PromptText);

            Run(session, Esc);
            Assert.False(session.IsRunning);
        }

        // ---- H2: entity types AutoCAD 2021 de-duplicates ----

        [Fact]
        public void H2_Overkill_DeletesDuplicatesOfTextMTextEllipseSplinePoly2dInsertSolidMlineDimension()
        {
            // 1. TEXT (identical deleted, later stays; different case kept; shifted within half tol deleted)
            {
                CadDocument doc = Blank();
                var t1 = new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.5,
                    TextString = "ABC",
                };
                var t2 = new DxfDBText
                {
                    Position = new GeoPoint3(0.00002, 0, 0),
                    Height = 2.5,
                    TextString = "ABC",
                };
                var tCase = new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.5,
                    TextString = "abc",
                };
                doc.Database.ModelSpace.AppendEntity(t1);
                doc.Database.ModelSpace.AppendEntity(t2);
                doc.Database.ModelSpace.AppendEntity(tCase);

                CadCommandSession s = RunOverkill(doc, "O", "0.0001");
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.True(t1.IsErased);
                Assert.False(t2.IsErased);
                Assert.False(tCase.IsErased);
            }

            // 2. MTEXT (identical deleted; different width kept)
            {
                CadDocument doc = Blank();
                var m1 = new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 2.5,
                    Width = 10.0,
                    Contents = "MABC",
                };
                var m2 = new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 2.5,
                    Width = 10.0,
                    Contents = "MABC",
                };
                var mWide = new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 2.5,
                    Width = 20.0,
                    Contents = "MABC",
                };
                doc.Database.ModelSpace.AppendEntity(m1);
                doc.Database.ModelSpace.AppendEntity(m2);
                doc.Database.ModelSpace.AppendEntity(mWide);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.True(m1.IsErased);
                Assert.False(m2.IsErased);
                Assert.False(mWide.IsErased);
            }

            // 3. ELLIPSE (identical deleted; flipped major axis kept; end-to-end elliptical arcs NOT combined)
            {
                CadDocument doc = Blank();
                var e1 = new DxfEllipse(
                    new GeoPoint3(0, 0, 0),
                    GeoVector3.ZAxis,
                    new GeoVector3(10, 0, 0),
                    0.5,
                    0.0,
                    2.0 * Math.PI
                );
                var e2 = new DxfEllipse(
                    new GeoPoint3(0, 0, 0),
                    GeoVector3.ZAxis,
                    new GeoVector3(10, 0, 0),
                    0.5,
                    0.0,
                    2.0 * Math.PI
                );
                var eFlip = new DxfEllipse(
                    new GeoPoint3(0, 0, 0),
                    GeoVector3.ZAxis,
                    new GeoVector3(-10, 0, 0),
                    0.5,
                    0.0,
                    2.0 * Math.PI
                );
                var ea1 = new DxfEllipse(
                    new GeoPoint3(50, 0, 0),
                    GeoVector3.ZAxis,
                    new GeoVector3(10, 0, 0),
                    0.5,
                    0.0,
                    Math.PI / 2.0
                );
                var ea2 = new DxfEllipse(
                    new GeoPoint3(50, 0, 0),
                    GeoVector3.ZAxis,
                    new GeoVector3(10, 0, 0),
                    0.5,
                    Math.PI / 2.0,
                    Math.PI
                );
                doc.Database.ModelSpace.AppendEntity(e1);
                doc.Database.ModelSpace.AppendEntity(e2);
                doc.Database.ModelSpace.AppendEntity(eFlip);
                doc.Database.ModelSpace.AppendEntity(ea1);
                doc.Database.ModelSpace.AppendEntity(ea2);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.True(e1.IsErased);
                Assert.False(e2.IsErased);
                Assert.False(eFlip.IsErased);
                Assert.False(ea1.IsErased);
                Assert.False(ea2.IsErased);
            }

            // 4. SPLINE (identical and reversed deleted)
            {
                CadDocument doc = Blank();
                CadCommandSession s = Start(doc);
                Run(s, "SPLINE", P(0, 0), P(5, 10), P(10, 0), Enter);
                Run(s, "SPLINE", P(0, 0), P(5, 10), P(10, 0), Enter);
                Run(s, "SPLINE", P(10, 0), P(5, 10), P(0, 0), Enter);
                Assert.Equal(3, All<DxfSpline>(doc.ModelSpace).Count);

                s = RunOverkill(doc);
                Assert.Contains("2 duplicate(s) deleted", s.History);
                Assert.Single(All<DxfSpline>(doc.ModelSpace));
            }

            // 5. Heavy 2D POLYLINE (identical & reversed deleted; collinear optimized)
            {
                CadDocument doc = Blank();
                var p1 = new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0) },
                    0.0,
                    false,
                    0.0,
                    0.0,
                    null
                );
                var p2 = new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[] { new GeoPoint3(10, 10, 0), new GeoPoint3(10, 0, 0), new GeoPoint3(0, 0, 0) },
                    0.0,
                    false,
                    0.0,
                    0.0,
                    null
                );
                var pCol = new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[]
                    {
                        new GeoPoint3(0, 50, 0),
                        new GeoPoint3(5, 50, 0),
                        new GeoPoint3(10, 50, 0),
                        new GeoPoint3(10, 60, 0),
                    },
                    0.0,
                    false,
                    0.0,
                    0.0,
                    null
                );
                doc.Database.ModelSpace.AppendEntity(p1);
                doc.Database.ModelSpace.AppendEntity(p2);
                doc.Database.ModelSpace.AppendEntity(pCol);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.True(p1.IsErased);
                Assert.False(p2.IsErased);
                Assert.Equal(3, pCol.Count());
            }

            // 6. INSERT (same attributes deleted; different attribute value kept)
            {
                CadDocument doc = Blank();
                var block = new DxfBlockTableRecord { Name = "OVB" };
                doc.Database.BlockTable.Add(block);
                block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 2.0));
                var ins1 = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
                ins1.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference
                    {
                        Tag = "T1",
                        TextString = "AAA",
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 1.0,
                    }
                );
                var ins2 = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
                ins2.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference
                    {
                        Tag = "T1",
                        TextString = "AAA",
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 1.0,
                    }
                );
                var insDiff = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
                insDiff.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference
                    {
                        Tag = "T1",
                        TextString = "BBB",
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 1.0,
                    }
                );
                doc.Database.ModelSpace.AppendEntity(ins1);
                doc.Database.ModelSpace.AppendEntity(ins2);
                doc.Database.ModelSpace.AppendEntity(insDiff);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.True(ins1.IsErased);
                Assert.False(ins2.IsErased);
                Assert.False(insDiff.IsErased);
            }

            // 7. SOLID (identical deleted; swapped corners kept)
            {
                CadDocument doc = Blank();
                var s1 = new DxfSolid(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(0, 10, 0),
                    new GeoPoint3(10, 10, 0)
                );
                var s2 = new DxfSolid(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(0, 10, 0),
                    new GeoPoint3(10, 10, 0)
                );
                var sSwap = new DxfSolid(
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(0, 10, 0)
                );
                doc.Database.ModelSpace.AppendEntity(s1);
                doc.Database.ModelSpace.AppendEntity(s2);
                doc.Database.ModelSpace.AppendEntity(sSwap);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.True(s1.IsErased);
                Assert.False(s2.IsErased);
                Assert.False(sSwap.IsErased);
            }

            // 8. MLINE (identical deleted; reversed kept)
            {
                CadDocument doc = Blank();
                CadCommandSession s = Start(doc);
                Run(s, "MLINE", P(0, 0), P(20, 0), Enter);
                Run(s, "MLINE", P(0, 0), P(20, 0), Enter);
                Run(s, "MLINE", P(20, 0), P(0, 0), Enter);
                Assert.Equal(3, doc.ModelSpace.Block.Count(e => !e.IsErased && CadMlineEdit.IsMline(e)));

                s = RunOverkill(doc);
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.Equal(2, doc.ModelSpace.Block.Count(e => !e.IsErased && CadMlineEdit.IsMline(e)));
            }

            // 9. DIMLINEAR (identical deleted; different text override or location kept)
            {
                CadDocument doc = Blank();
                CadCommandSession s = Start(doc);
                Run(s, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 5));
                Run(s, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 5));
                Run(s, "DIMLINEAR", P(0, 0), P(10, 0), "T", "OVR", P(5, 5));
                Run(s, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 8));
                Assert.Equal(4, All<DxfRotatedDimension>(doc.ModelSpace).Count);

                s = RunOverkill(doc);
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.Equal(3, All<DxfRotatedDimension>(doc.ModelSpace).Count);
            }
        }

        [Fact]
        public void H2_Overkill_DeletesDuplicatesOfAdditionalAutoCadTypes_AndLeavesRaysAndXlines()
        {
            CadDocument doc = Blank();
            doc.Database.ModelSpace.AppendEntity(
                new DxfFace(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(0, 10, 0),
                    true,
                    true,
                    true,
                    true
                )
            );
            doc.Database.ModelSpace.AppendEntity(
                new DxfFace(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(0, 10, 0),
                    true,
                    true,
                    true,
                    true
                )
            );
            doc.Database.ModelSpace.AppendEntity(
                new DxfPolyline3d(
                    DxfPoly3dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 5), new GeoPoint3(10, 10, 5) },
                    false
                )
            );
            doc.Database.ModelSpace.AppendEntity(
                new DxfPolyline3d(
                    DxfPoly3dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 5), new GeoPoint3(10, 10, 5) },
                    false
                )
            );
            doc.Database.ModelSpace.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "DEF", "TAG", "PRM", null) { Height = 2.5 }
            );
            doc.Database.ModelSpace.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "DEF", "TAG", "PRM", null) { Height = 2.5 }
            );
            doc.Database.ModelSpace.AppendEntity(
                new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = GeoVector3.XAxis }
            );
            doc.Database.ModelSpace.AppendEntity(
                new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = GeoVector3.XAxis }
            );
            doc.Database.ModelSpace.AppendEntity(
                new DxfXline { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = GeoVector3.XAxis }
            );
            doc.Database.ModelSpace.AppendEntity(
                new DxfXline { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = GeoVector3.XAxis }
            );

            CadCommandSession s = RunOverkill(doc);
            Assert.Contains("3 duplicate(s) deleted", s.History);
            Assert.Single(All<DxfFace>(doc.ModelSpace));
            Assert.Single(All<DxfPolyline3d>(doc.ModelSpace));
            Assert.Single(All<DxfAttributeDefinition>(doc.ModelSpace));
            Assert.Equal(2, All<DxfRay>(doc.ModelSpace).Count);
            Assert.Equal(2, All<DxfXline>(doc.ModelSpace).Count);
        }

        // ---- H3: polyline arc segments (bulges) in Optimize polylines ----

        [Fact]
        public void H3_Overkill_MergesConsecutiveCoCircularPolylineArcs_CcwCw270AndWidths()
        {
            double b90 = Math.Tan(Math.PI / 8.0);
            double b270 = Math.Tan(3.0 * Math.PI / 8.0);

            // 1. Two consecutive CCW 90° arcs -> 180° (bulge 1.0)
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline();
                pl.AddVertexAt(0, new GeoPoint2(10, 0), b90, 0, 0);
                pl.AddVertexAt(1, new GeoPoint2(0, 10), b90, 0, 0);
                pl.AddVertexAt(2, new GeoPoint2(-10, 0), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(2, pl.NumberOfVertices);
                Assert.True(pl.GetPoint2dAt(0).IsEqualTo(new GeoPoint2(10, 0), Tol));
                Assert.True(pl.GetPoint2dAt(1).IsEqualTo(new GeoPoint2(-10, 0), Tol));
                Assert.Equal(1.0, pl.GetBulgeAt(0), 5);
            }

            // 2. Two consecutive CW 90° arcs -> -180° (bulge -1.0)
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline();
                pl.AddVertexAt(0, new GeoPoint2(10, 0), -b90, 0, 0);
                pl.AddVertexAt(1, new GeoPoint2(0, -10), -b90, 0, 0);
                pl.AddVertexAt(2, new GeoPoint2(-10, 0), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(2, pl.NumberOfVertices);
                Assert.Equal(-1.0, pl.GetBulgeAt(0), 5);
            }

            // 3. Three consecutive CCW 90° arcs -> 270° (bulge tan(67.5°))
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline();
                pl.AddVertexAt(0, new GeoPoint2(10, 0), b90, 0, 0);
                pl.AddVertexAt(1, new GeoPoint2(0, 10), b90, 0, 0);
                pl.AddVertexAt(2, new GeoPoint2(-10, 0), b90, 0, 0);
                pl.AddVertexAt(3, new GeoPoint2(0, -10), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("2 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(2, pl.NumberOfVertices);
                Assert.Equal(b270, pl.GetBulgeAt(0), 4);
            }

            // 4. Closed 4x90° full-circle polyline -> stays closed 2-vertex circle.
            // Deliberate departure from AutoCAD 2021: on both the closed 4-vertex circle (H3d) and open 5-vertex circle (H3e),
            // AutoCAD 2021 writes "3 overlapping object(s) or segment(s) deleted" and leaves an open 2-vertex 270° arc (70=0),
            // silently dropping a quarter of the circle. OpenCAD2D writes "2 overlapping object(s) or segment(s) deleted" and
            // preserves the full closed circle (270° + 90°, Closed = true) so no geometry is lost.
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline { Closed = true };
                pl.AddVertexAt(0, new GeoPoint2(10, 0), b90, 0, 0);
                pl.AddVertexAt(1, new GeoPoint2(0, 10), b90, 0, 0);
                pl.AddVertexAt(2, new GeoPoint2(-10, 0), b90, 0, 0);
                pl.AddVertexAt(3, new GeoPoint2(0, -10), b90, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("2 overlapping object(s) or segment(s) deleted", s.History);
                Assert.True(pl.Closed);
                Assert.Equal(2, pl.NumberOfVertices);
                Assert.Equal(b270, pl.GetBulgeAt(0), 4);
                Assert.Equal(b90, pl.GetBulgeAt(1), 4);
            }

            // 5. With both Combine Partial=No and End-to-end=No: arcs stay unmerged (matches AutoCAD 2021)
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline();
                pl.AddVertexAt(0, new GeoPoint2(10, 0), b90, 0, 0);
                pl.AddVertexAt(1, new GeoPoint2(0, 10), b90, 0, 0);
                pl.AddVertexAt(2, new GeoPoint2(-10, 0), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);

                RunOverkill(doc, "P", "Y", "T", "N", "E", "N");
                Assert.Equal(3, pl.NumberOfVertices);
            }

            // 6. Different segment widths: kept separate unless Ignore segment widths = Yes
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline();
                pl.AddVertexAt(0, new GeoPoint2(10, 0), b90, 1.0, 1.0);
                pl.AddVertexAt(1, new GeoPoint2(0, 10), b90, 2.0, 2.0);
                pl.AddVertexAt(2, new GeoPoint2(-10, 0), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);

                RunOverkill(doc, "P", "D", "N", "Y");
                Assert.Equal(3, pl.NumberOfVertices);

                CadCommandSession s = RunOverkill(doc, "P", "D", "Y", "Y");
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(2, pl.NumberOfVertices);
            }
        }

        [Fact]
        public void H3_Overkill_ResolvesPolylineArcsAgainstLooseArcsCirclesAndOtherPolylines()
        {
            double b90 = Math.Tan(Math.PI / 8.0);

            // 1. Polyline 0..180 arc + exact loose ARC 0..180 -> ARC deleted, polyline kept whole
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline();
                pl.AddVertexAt(0, new GeoPoint2(10, 0), 1.0, 0, 0);
                pl.AddVertexAt(1, new GeoPoint2(-10, 0), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);
                doc.Database.ModelSpace.AppendEntity(new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI));

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Single(All<DxfPolyline>(doc.ModelSpace));
                Assert.Empty(All<DxfArc>(doc.ModelSpace));
            }

            // 2. Polyline arc 0..90 + overlapping loose ARC 45..135 -> polyline cut, ARC grows to 0..135
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline();
                pl.AddVertexAt(0, new GeoPoint2(10, 0), b90, 0, 0);
                pl.AddVertexAt(1, new GeoPoint2(0, 10), 0, 0, 0);
                pl.AddVertexAt(2, new GeoPoint2(0, 20), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);
                var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10.0, Math.PI / 4.0, 3.0 * Math.PI / 4.0);
                doc.Database.ModelSpace.AppendEntity(arc);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(2, pl.NumberOfVertices);
                Assert.True(pl.GetPoint2dAt(0).IsEqualTo(new GeoPoint2(0, 10), Tol));
                Assert.Equal(0.0, arc.StartAngle, 4);
                Assert.Equal(3.0 * Math.PI / 4.0, arc.EndAngle, 4);
            }

            // 3. Polyline arc 0..90 + CIRCLE -> polyline loses arc segment, CIRCLE stays
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline();
                pl.AddVertexAt(0, new GeoPoint2(10, 0), b90, 0, 0);
                pl.AddVertexAt(1, new GeoPoint2(0, 10), 0, 0, 0);
                pl.AddVertexAt(2, new GeoPoint2(0, 20), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);
                doc.Database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10.0));

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(2, pl.NumberOfVertices);
                Assert.Single(All<DxfCircle>(doc.ModelSpace));
            }

            // 4. Two polylines overlapping on an arc -> both cut, loose ARC created; Break=No keeps both whole
            {
                double r45 = 10.0 * Math.Sqrt(0.5);
                CadDocument doc = Blank();
                var pl1 = new DxfPolyline();
                pl1.AddVertexAt(0, new GeoPoint2(10, 0), b90, 0, 0);
                pl1.AddVertexAt(1, new GeoPoint2(0, 10), 0, 0, 0);
                pl1.AddVertexAt(2, new GeoPoint2(0, 20), 0, 0, 0);
                var pl2 = new DxfPolyline();
                pl2.AddVertexAt(0, new GeoPoint2(r45, r45), b90, 0, 0);
                pl2.AddVertexAt(1, new GeoPoint2(-r45, r45), 0, 0, 0);
                pl2.AddVertexAt(2, new GeoPoint2(-20, r45), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl1);
                doc.Database.ModelSpace.AppendEntity(pl2);

                CadCommandSession s = RunOverkill(doc, "P", "B", "N", "Y");
                Assert.Contains("0 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Empty(All<DxfArc>(doc.ModelSpace));

                s = RunOverkill(doc, "P", "B", "Y", "Y");
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                DxfArc created = Assert.Single(All<DxfArc>(doc.ModelSpace));
                Assert.Equal(0.0, created.StartAngle, 4);
                Assert.Equal(3.0 * Math.PI / 4.0, created.EndAngle, 4);
                Assert.Equal(2, pl1.NumberOfVertices);
                Assert.Equal(2, pl2.NumberOfVertices);
            }

            // 5. Polyline arc 30..120 inside larger ARC 0..180: Break=No keeps whole; Break=Yes cuts arc segment
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline();
                pl.AddVertexAt(0, new GeoPoint2(10.0 * Math.Cos(Math.PI / 6.0), 5.0), b90, 0, 0);
                pl.AddVertexAt(1, new GeoPoint2(-5.0, 10.0 * Math.Sin(2.0 * Math.PI / 3.0)), 0, 0, 0);
                pl.AddVertexAt(2, new GeoPoint2(-5.0, 20.0), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);
                doc.Database.ModelSpace.AppendEntity(new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI));

                CadCommandSession s = RunOverkill(doc, "P", "B", "N", "Y");
                Assert.Contains("0 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(3, pl.NumberOfVertices);

                s = RunOverkill(doc, "P", "B", "Y", "Y");
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(2, pl.NumberOfVertices);
            }

            // 6. Polyline doubling back on itself along an arc -> cut in two
            {
                CadDocument doc = Blank();
                var pl = new DxfPolyline();
                pl.AddVertexAt(0, new GeoPoint2(10, 0), 1.0, 0, 0);
                pl.AddVertexAt(1, new GeoPoint2(-10, 0), -b90, 0, 0);
                pl.AddVertexAt(2, new GeoPoint2(0, 10), 0, 0, 0);
                pl.AddVertexAt(3, new GeoPoint2(0, 20), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(pl);

                CadCommandSession s = RunOverkill(doc);
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(2, All<DxfPolyline>(doc.ModelSpace).Count);
            }
        }

        // ---- H4: Associativity option ----

        [Fact]
        public void H4_Overkill_MaintainAssociativity_ProtectsDimensionAssociatedLinesAndDimensions()
        {
            // 1. End-to-end line with associative DIMLINEAR: Associativity=Yes keeps both; Associativity=No merges
            {
                CadDocument doc = Blank();
                var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
                var l2 = new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(20, 0, 0));
                doc.Database.ModelSpace.AppendEntity(l1);
                doc.Database.ModelSpace.AppendEntity(l2);
                CadCommandSession s = Start(doc);
                Run(s, "DIMLINEAR", Enter, P(5, 0), P(5, 5));
                DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
                Assert.NotNull(dim.DimAssoc);

                s = RunOverkill(doc, "A", "Y");
                Assert.Contains("0 overlapping object(s) or segment(s) deleted", s.History);
                Assert.False(l1.IsErased);
                Assert.False(l2.IsErased);
                Assert.NotNull(dim.DimAssoc);

                s = RunOverkill(doc, "A", "N");
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.False(l1.IsErased);
                Assert.True(l2.IsErased);
            }

            // 2. Identical duplicate of associative line: associative line kept, plain duplicate deleted
            {
                CadDocument doc = Blank();
                var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
                doc.Database.ModelSpace.AppendEntity(l1);
                CadCommandSession s = Start(doc);
                Run(s, "DIMLINEAR", Enter, P(5, 0), P(5, 5));
                Run(s, "COPY", new[] { l1.Handle }, Enter, P(0, 0), P(0, 0));
                DxfLine l2 = All<DxfLine>(doc.ModelSpace).Single(e => e.Handle != l1.Handle);

                s = RunOverkill(doc, "A", "Y");
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.False(l1.IsErased);
                Assert.True(l2.IsErased);
            }

            // 3. Two identical associative DIMLINEARs: Associativity=Yes keeps both; Associativity=No deletes one
            {
                CadDocument doc = Blank();
                var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
                doc.Database.ModelSpace.AppendEntity(l1);
                CadCommandSession s = Start(doc);
                Run(s, "DIMLINEAR", Enter, P(5, 0), P(5, 5));
                Run(s, "DIMLINEAR", Enter, P(5, 0), P(5, 5));
                Assert.Equal(2, All<DxfRotatedDimension>(doc.ModelSpace).Count);

                s = RunOverkill(doc, "A", "Y");
                Assert.Contains("0 duplicate(s) deleted", s.History);
                Assert.Equal(2, All<DxfRotatedDimension>(doc.ModelSpace).Count);

                s = RunOverkill(doc, "A", "N");
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            }

            // 4. Associative line inside larger plain line: Associativity=Yes keeps both; Associativity=No deletes it
            {
                CadDocument doc = Blank();
                var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
                doc.Database.ModelSpace.AppendEntity(l1);
                CadCommandSession s = Start(doc);
                Run(s, "DIMLINEAR", Enter, P(5, 0), P(5, 5));
                Run(s, "LINE", P(-5, 0), P(15, 0), Enter);
                DxfLine l2 = All<DxfLine>(doc.ModelSpace).Single(e => e.Handle != l1.Handle);

                s = RunOverkill(doc, "A", "Y");
                Assert.Contains("0 overlapping object(s) or segment(s) deleted", s.History);
                Assert.False(l1.IsErased);
                Assert.False(l2.IsErased);

                s = RunOverkill(doc, "A", "N");
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.True(l1.IsErased);
                Assert.False(l2.IsErased);

                int overlapIdx = s
                    .History.ToList()
                    .FindIndex(h => h == "1 overlapping object(s) or segment(s) deleted");
                int disassocIdx = s.History.ToList().FindIndex(h => h == "Dimension disassociated.");
                Assert.True(disassocIdx > overlapIdx, "Expected 'Dimension disassociated.' after the overlap count.");
            }

            // 5. Partial untie: dimension tied to two separate lines, OVERKILL with A=No deletes one line only
            // AutoCAD 2021 (05-round3.utf8.txt:398-400) writes 'Dimension extension disassociated.' after the overlap count.
            {
                CadDocument doc = Blank();
                var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
                var l2 = new DxfLine(new GeoPoint3(20, 0, 0), new GeoPoint3(30, 0, 0));
                doc.Database.ModelSpace.AppendEntity(l1);
                doc.Database.ModelSpace.AppendEntity(l2);
                CadCommandSession s = Start(doc);
                Run(s, "DIMLINEAR");
                Snap(s, P(0.1, 0.1));
                Snap(s, P(29.9, 0.1));
                Run(s, P(15, 5));
                DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
                Assert.NotNull(dim.DimAssoc);
                Assert.Equal(2, dim.DimAssoc.PointReferences.Count);

                Run(s, "LINE", P(-5, 0), P(15, 0), Enter);
                s = RunOverkill(doc, "A", "N");
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.True(l1.IsErased);
                Assert.False(l2.IsErased);
                Assert.NotNull(dim.DimAssoc);

                int overlapIdx = s
                    .History.ToList()
                    .FindIndex(h => h == "1 overlapping object(s) or segment(s) deleted");
                int extIdx = s.History.ToList().FindIndex(h => h == "Dimension extension disassociated.");
                Assert.True(
                    extIdx > overlapIdx,
                    "Expected 'Dimension extension disassociated.' after the overlap count on partial untie."
                );
                Assert.DoesNotContain("Dimension disassociated.", s.History);
            }
        }

        [Fact]
        public void H4_Overkill_MaintainAssociativity_ProtectsHatchBoundariesAndAssociativeHatches()
        {
            // 1. Associative hatch boundary polyline + plain duplicate created AFTER it: boundary kept, dup deleted
            {
                CadDocument doc = Blank();
                var hp1 = new DxfPolyline { Closed = true };
                hp1.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
                hp1.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
                hp1.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
                hp1.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(hp1);
                CadCommandSession s = Start(doc);
                Run(s, "-HATCH", "S", new[] { hp1.Handle }, Enter, Enter);
                DxfHatch hatch = Assert.Single(All<DxfHatch>(doc.ModelSpace));
                Assert.True(hatch.Associative);

                Run(s, "COPY", new[] { hp1.Handle }, Enter, P(0, 0), P(0, 0));
                DxfPolyline dup = All<DxfPolyline>(doc.ModelSpace).Single(e => e.Handle != hp1.Handle);

                s = RunOverkill(doc, "A", "Y");
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.False(hp1.IsErased);
                Assert.True(dup.IsErased);
                Assert.True(hatch.Associative);
            }

            // 2. Associative hatch boundary with collinear vertex: Associativity=Yes keeps 5 verts; No optimizes to 4
            {
                CadDocument doc = Blank();
                var hp1 = new DxfPolyline { Closed = true };
                hp1.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
                hp1.AddVertexAt(1, new GeoPoint2(5, 0), 0, 0, 0);
                hp1.AddVertexAt(2, new GeoPoint2(10, 0), 0, 0, 0);
                hp1.AddVertexAt(3, new GeoPoint2(10, 10), 0, 0, 0);
                hp1.AddVertexAt(4, new GeoPoint2(0, 10), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(hp1);
                CadCommandSession s = Start(doc);
                Run(s, "-HATCH", "S", new[] { hp1.Handle }, Enter, Enter);
                DxfHatch hatch = Assert.Single(All<DxfHatch>(doc.ModelSpace));
                Assert.True(hatch.Associative);

                s = RunOverkill(doc, "A", "Y");
                Assert.Contains("0 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(5, hp1.NumberOfVertices);

                s = RunOverkill(doc, "A", "N");
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(4, hp1.NumberOfVertices);
                Assert.True(hatch.Associative);
            }

            // 3. Two identical associative hatches: Associativity=Yes keeps both; Associativity=No deletes one
            {
                CadDocument doc = Blank();
                var hp1 = new DxfPolyline { Closed = true };
                hp1.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
                hp1.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
                hp1.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
                hp1.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(hp1);
                CadCommandSession s = Start(doc);
                Run(s, "-HATCH", "S", new[] { hp1.Handle }, Enter, Enter);
                Run(s, "-HATCH", "S", new[] { hp1.Handle }, Enter, Enter);
                Assert.Equal(2, All<DxfHatch>(doc.ModelSpace).Count);

                s = RunOverkill(doc, "A", "Y");
                Assert.Contains("0 duplicate(s) deleted", s.History);
                Assert.Equal(2, All<DxfHatch>(doc.ModelSpace).Count);

                s = RunOverkill(doc, "A", "N");
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.Single(All<DxfHatch>(doc.ModelSpace));

                int overlapIdx = s
                    .History.ToList()
                    .FindIndex(h => h == "0 overlapping object(s) or segment(s) deleted");
                int hatchNoticeIdx = s.History.ToList().FindIndex(h => h == "Hatch boundary associativity removed.");
                Assert.True(
                    hatchNoticeIdx > overlapIdx,
                    "Expected 'Hatch boundary associativity removed.' after the overlap count."
                );
            }
        }

        [Fact]
        public void H2_Overkill_LargeTolerance_DoesNotDeleteDistinctScalesRatiosHeightsOrWidths()
        {
            // P1: INSERT scale 1.0 vs 1.4 at tolerance 1.0 -> both kept (AutoCAD 2021 probe.utf8.txt:83)
            {
                CadDocument doc = Blank();
                var block = new DxfBlockTableRecord { Name = "BB" };
                doc.Database.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
                doc.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
                doc.Database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), block)
                    {
                        ScaleFactors = new GeoVector3(1.4, 1.4, 1.4),
                    }
                );

                CadCommandSession s = RunOverkill(doc, "O", "1.0");
                Assert.Contains("0 duplicate(s) deleted", s.History);
                Assert.Equal(2, All<DxfBlockReference>(doc.ModelSpace).Count);
            }

            // C1 & C2 controls: INSERT 0.3 apart at tol 1.0 -> 1 deleted; scale 1.0 vs 1.0000001 at tol 1.0 -> 1 deleted
            {
                CadDocument doc = Blank();
                var block = new DxfBlockTableRecord { Name = "BB" };
                doc.Database.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
                doc.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
                doc.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0.3, 0, 0), block));
                CadCommandSession s = RunOverkill(doc, "O", "1.0");
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.Single(All<DxfBlockReference>(doc.ModelSpace));

                CadDocument doc2 = Blank();
                var block2 = new DxfBlockTableRecord { Name = "BB" };
                doc2.Database.BlockTable.Add(block2);
                block2.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
                doc2.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block2));
                doc2.Database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), block2)
                    {
                        ScaleFactors = new GeoVector3(1.0000001, 1.0000001, 1.0000001),
                    }
                );
                CadCommandSession s2 = RunOverkill(doc2, "O", "1.0");
                Assert.Contains("1 duplicate(s) deleted", s2.History);
                Assert.Single(All<DxfBlockReference>(doc2.ModelSpace));
            }

            // TEXT-only and MTEXT-only blocks at different scales (1 vs 3) at default tolerance -> kept
            {
                CadDocument docTextBlk = Blank();
                var lbl = new DxfBlockTableRecord { Name = "LBL" };
                docTextBlk.Database.BlockTable.Add(lbl);
                lbl.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 2.5,
                        TextString = "LABEL",
                    }
                );
                docTextBlk.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), lbl));
                docTextBlk.Database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), lbl) { ScaleFactors = new GeoVector3(3.0, 3.0, 1.0) }
                );
                CadCommandSession sTextBlk = RunOverkill(docTextBlk);
                Assert.Contains("0 duplicate(s) deleted", sTextBlk.History);
                Assert.Equal(2, All<DxfBlockReference>(docTextBlk.ModelSpace).Count);

                CadDocument docMTextBlk = Blank();
                var mlbl = new DxfBlockTableRecord { Name = "MLBL" };
                docMTextBlk.Database.BlockTable.Add(mlbl);
                mlbl.AppendEntity(
                    new DxfMText
                    {
                        Location = new GeoPoint3(0, 0, 0),
                        TextHeight = 2.5,
                        Contents = "LABEL",
                    }
                );
                docMTextBlk.Database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), mlbl));
                docMTextBlk.Database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), mlbl) { ScaleFactors = new GeoVector3(3.0, 3.0, 1.0) }
                );
                CadCommandSession sMTextBlk = RunOverkill(docMTextBlk);
                Assert.Contains("0 duplicate(s) deleted", sMTextBlk.History);
                Assert.Equal(2, All<DxfBlockReference>(docMTextBlk.ModelSpace).Count);
            }

            // P2 & P5: ELLIPSE ratio 0.5 vs 0.9 at tol 1.0 -> kept; ratio 0.5 vs 0.5000001 (major 100) at tol 1e-6 -> kept
            {
                CadDocument doc = Blank();
                doc.Database.ModelSpace.AppendEntity(
                    new DxfEllipse(
                        new GeoPoint3(0, 0, 0),
                        GeoVector3.ZAxis,
                        new GeoVector3(100, 0, 0),
                        0.5,
                        0.0,
                        2.0 * Math.PI
                    )
                );
                doc.Database.ModelSpace.AppendEntity(
                    new DxfEllipse(
                        new GeoPoint3(0, 0, 0),
                        GeoVector3.ZAxis,
                        new GeoVector3(100, 0, 0),
                        0.9,
                        0.0,
                        2.0 * Math.PI
                    )
                );
                CadCommandSession s = RunOverkill(doc, "O", "1.0");
                Assert.Contains("0 duplicate(s) deleted", s.History);
                Assert.Equal(2, All<DxfEllipse>(doc.ModelSpace).Count);

                CadDocument docTiny = Blank();
                docTiny.Database.ModelSpace.AppendEntity(
                    new DxfEllipse(
                        new GeoPoint3(0, 0, 0),
                        GeoVector3.ZAxis,
                        new GeoVector3(100, 0, 0),
                        0.5,
                        0.0,
                        2.0 * Math.PI
                    )
                );
                docTiny.Database.ModelSpace.AppendEntity(
                    new DxfEllipse(
                        new GeoPoint3(0, 0, 0),
                        GeoVector3.ZAxis,
                        new GeoVector3(100, 0, 0),
                        0.5000001,
                        0.0,
                        2.0 * Math.PI
                    )
                );
                CadCommandSession sTiny = RunOverkill(docTiny, "O", "0.000001");
                Assert.Contains("0 duplicate(s) deleted", sTiny.History);
                Assert.Equal(2, All<DxfEllipse>(docTiny.ModelSpace).Count);
            }

            // P3, T4a, C3, C5 & T3: TEXT width factor compared via NearExact (keeps P3 0.6, T4a 0.95, and C3 0.99;
            // C3 at tol 1.0 is a deliberate keep-side departure from AutoCAD 2021 which deletes 0.99 at tol 1.0 but
            // keeps 0.95 even at tol 2.0). Height + rendered length keep C5 (2.5 vs 2.9 on "ABC") and delete T3 (0.1 vs 0.15 on "A").
            {
                CadDocument docW = Blank();
                docW.Database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 2.5,
                        WidthFactor = 1.0,
                        TextString = "ABC",
                    }
                );
                docW.Database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 2.5,
                        WidthFactor = 0.6,
                        TextString = "ABC",
                    }
                );
                CadCommandSession sW = RunOverkill(docW, "O", "1.0");
                Assert.Contains("0 duplicate(s) deleted", sW.History);
                Assert.Equal(2, All<DxfDBText>(docW.ModelSpace).Count);

                // T4a (04-round2-tol.utf8.txt:120-154): width 1.0 vs 0.95 at tol 1.0 -> 0 deleted, 2 left (matches AutoCAD)
                CadDocument docT4a = Blank();
                docT4a.Database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 2.5,
                        WidthFactor = 1.0,
                        TextString = "ABC",
                    }
                );
                docT4a.Database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 2.5,
                        WidthFactor = 0.95,
                        TextString = "ABC",
                    }
                );
                CadCommandSession sT4a = RunOverkill(docT4a, "O", "1.0");
                Assert.Contains("0 duplicate(s) deleted", sT4a.History);
                Assert.Equal(2, All<DxfDBText>(docT4a.ModelSpace).Count);

                // C3 (keep-side departure): AutoCAD deletes width 0.99 at tol 1.0; OpenCAD2D keeps distinct width factors exact.
                CadDocument docWCtrl = Blank();
                docWCtrl.Database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 2.5,
                        WidthFactor = 1.0,
                        TextString = "ABC",
                    }
                );
                docWCtrl.Database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 2.5,
                        WidthFactor = 0.99,
                        TextString = "ABC",
                    }
                );
                CadCommandSession sWCtrl = RunOverkill(docWCtrl, "O", "1.0");
                Assert.Contains("0 duplicate(s) deleted", sWCtrl.History);
                Assert.Equal(2, All<DxfDBText>(docWCtrl.ModelSpace).Count);

                CadDocument docH = Blank();
                docH.Database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 2.5,
                        TextString = "ABC",
                    }
                );
                docH.Database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 2.9,
                        TextString = "ABC",
                    }
                );
                CadCommandSession sH = RunOverkill(docH, "O", "1.0");
                Assert.Contains("0 duplicate(s) deleted", sH.History);
                Assert.Equal(2, All<DxfDBText>(docH.ModelSpace).Count);

                // T3 (04-round2-tol.utf8.txt:89-117): small "A" height 0.1 vs 0.15 at tol 1.0 -> 1 deleted (matches AutoCAD)
                CadDocument docT3 = Blank();
                docT3.Database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 0.1,
                        TextString = "A",
                    }
                );
                docT3.Database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 0.15,
                        TextString = "A",
                    }
                );
                CadCommandSession sT3 = RunOverkill(docT3, "O", "1.0");
                Assert.Contains("1 duplicate(s) deleted", sT3.History);
                Assert.Single(All<DxfDBText>(docT3.ModelSpace));
            }

            // MTEXT height 2.5 vs 2.9 (M1: matches AutoCAD) and line spacing 1.0 vs 1.4 at tol 1.0 (known keep-side
            // departure from AutoCAD 2021 M2 in 04-round2-tol.utf8.txt:440-451, where AutoCAD deletes one).
            {
                CadDocument doc = Blank();
                doc.Database.ModelSpace.AppendEntity(
                    new DxfMText
                    {
                        Location = new GeoPoint3(0, 0, 0),
                        TextHeight = 2.5,
                        LineSpacingFactor = 1.0,
                        Contents = "MABC",
                    }
                );
                doc.Database.ModelSpace.AppendEntity(
                    new DxfMText
                    {
                        Location = new GeoPoint3(0, 0, 0),
                        TextHeight = 2.9,
                        LineSpacingFactor = 1.0,
                        Contents = "MABC",
                    }
                );
                doc.Database.ModelSpace.AppendEntity(
                    new DxfMText
                    {
                        Location = new GeoPoint3(0, 0, 0),
                        TextHeight = 2.5,
                        LineSpacingFactor = 1.4,
                        Contents = "MABC",
                    }
                );
                CadCommandSession s = RunOverkill(doc, "O", "1.0");
                Assert.Contains("0 duplicate(s) deleted", s.History);
                Assert.Equal(3, All<DxfMText>(doc.ModelSpace).Count);
            }
        }

        [Fact]
        public void H4_Overkill_MaintainAssociativity_ProtectsArrayCenterMarkAndViewportClip()
        {
            // 1. Center mark tied to a circle: duplicate circle keeps the center-mark circle; two center-marked circles stay under A Y
            {
                CadDocument doc = Blank();
                var c1 = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10.0);
                doc.Database.ModelSpace.AppendEntity(c1);
                CadCommandSession s = Start(doc);
                Run(s, "CENTERMARK", P(10, 0), Enter);
                Run(s, "COPY", new[] { c1.Handle }, Enter, P(0, 0), P(0, 0));
                DxfCircle c2 = All<DxfCircle>(doc.ModelSpace).Single(e => e.Handle != c1.Handle);

                s = RunOverkill(doc, "A", "Y");
                Assert.Contains("1 duplicate(s) deleted", s.History);
                Assert.False(c1.IsErased);
                Assert.True(c2.IsErased);
            }

            // 2. Associative path array on a path line + end-to-end line: A Y keeps both; A N merges
            {
                CadDocument doc = Blank();
                var seed = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 1.0);
                var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
                doc.Database.ModelSpace.AppendEntity(seed);
                doc.Database.ModelSpace.AppendEntity(path);
                CadCommandSession s = Start(doc);
                Run(s, "ARRAYPATH", new[] { seed.Handle }, Enter, P(5, 0), "X");
                Run(s, "LINE", P(10, 0), P(20, 0), Enter);
                DxfLine ext = All<DxfLine>(doc.ModelSpace).Single(e => e.Handle != path.Handle);

                s = RunOverkill(doc, "A", "Y");
                Assert.Contains("0 overlapping object(s) or segment(s) deleted", s.History);
                Assert.False(path.IsErased);
                Assert.False(ext.IsErased);

                s = RunOverkill(doc, "A", "N");
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.False(path.IsErased);
                Assert.True(ext.IsErased);
            }

            // 3. Viewport clip boundary polyline with collinear vertex: A Y keeps 5 vertices; A N optimizes to 4
            {
                CadDocument doc = Blank();
                CadSpace sheet = doc.Spaces.First(sp => !sp.IsModel);
                var clip = new DxfPolyline { Closed = true };
                clip.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
                clip.AddVertexAt(1, new GeoPoint2(5, 0), 0, 0, 0);
                clip.AddVertexAt(2, new GeoPoint2(10, 0), 0, 0, 0);
                clip.AddVertexAt(3, new GeoPoint2(10, 10), 0, 0, 0);
                clip.AddVertexAt(4, new GeoPoint2(0, 10), 0, 0, 0);
                sheet.Block.AppendEntity(clip);

                doc.CurrentSpace = sheet;
                CadCommandSession s = Start(doc);
                Run(s, "MV", P(0, 0), P(20, 20));
                string vpHandle = All<DxfViewport>(sheet).Last().Handle;
                Run(s, "VPCLIP", new[] { vpHandle }, new[] { clip.Handle });
                Assert.Equal(clip.Handle, Entity<DxfViewport>(doc, vpHandle).NonRectClipEntity.Handle);

                string[] sheetHandles = sheet.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();
                Run(s, "-OVERKILL", sheetHandles, Enter, "A", "Y", "D");
                Assert.Contains("0 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(5, clip.NumberOfVertices);

                Run(s, "-OVERKILL", sheetHandles, Enter, "A", "N", "D");
                Assert.Contains("1 overlapping object(s) or segment(s) deleted", s.History);
                Assert.Equal(4, clip.NumberOfVertices);
            }
        }
    }

    /// <summary>Timing guard for OVERKILL on 10 000 lines, kept isolated in <see cref="ViewerSpeedCollection"/>.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class OverkillAudit58SpeedTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-4, 1E-6);
        private readonly ITestOutputHelper _output;

        public OverkillAudit58SpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TenThousandLines_OverkillTimingMeasurement()
        {
            const int total = 10000;
            const int runs = 5;
            var times = new List<double>();

            for (int r = 0; r <= runs; r++)
            {
                var db = new DxfDatabase("AC1027");

                for (int i = 0; i < total / 2; i++)
                {
                    db.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(0, i * 3.0, 0), new GeoPoint3(100, i * 3.0, 0))
                    );
                    db.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(50, i * 3.0, 0), new GeoPoint3(150, i * 3.0, 0))
                    );
                }

                CadDocument doc = CadDocument.From(db, "overkill-10k.dxf");
                string[] handles = doc.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();
                CadCommandSession session = Session(doc);
                session.Tolerance = Tol;
                Run(session, "-OVERKILL", handles, Enter);

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                var watch = Stopwatch.StartNew();
                Run(session, "D");
                watch.Stop();

                Assert.False(session.IsRunning);
                Assert.Equal(total / 2, All<DxfLine>(doc.ModelSpace).Count);

                if (r > 0)
                {
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }
            }

            times.Sort();
            double median = times[times.Count / 2];
            _output.WriteLine(
                "10 000 lines OVERKILL: median "
                    + median.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms ("
                    + string.Join(", ", times.Select(t => t.ToString("0.0", CultureInfo.InvariantCulture)))
                    + " ms)"
            );
            Assert.True(
                median < 650.0,
                "10 000 lines took " + median.ToString("0.0", CultureInfo.InvariantCulture) + " ms (limit 650 ms)."
            );
        }
    }
}
