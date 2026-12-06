using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public class Audit25PzMediumBatch2Tests
    {
        // #78a: PEDIT single Join with 0 segments added must not push empty undo mark, and 0-vertex DxfPolyline must not throw.
        [Fact]
        public void Pedit_SingleJoinNoOpAndZeroVertex_PreservesUndoAndDoesNotThrow()
        {
            var database = new DxfDatabase("AC1027");
            var poly = new DxfPolyline();
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            poly.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            var disjoint = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(10, 50, 0));
            var empty = new DxfPolyline();
            database.ModelSpace.AppendEntity(poly);
            database.ModelSpace.AppendEntity(disjoint);
            database.ModelSpace.AppendEntity(empty);

            CadDocument document = CadDocument.From(database, "pedit-78a.dxf");
            CadCommandSession session = Session(document);

            // Width 5, then Join (disjoint -> 0 added), then Undo -> must undo Width 5 back to 0!
            Run(session, "PEDIT", new[] { poly.Handle }, "W", "5", "J", new[] { disjoint.Handle }, Enter, "U", "X");
            Assert.False(session.IsRunning);
            Assert.Equal(0.0, ((DxfPolyline)document.FindEntity(poly.Handle)).GetStartWidthAt(0), 6);

            // Single Join on 0-vertex polyline must not throw InvalidOperationException.
            Run(session, "PEDIT", new[] { empty.Handle }, "J", new[] { disjoint.Handle }, Enter, "X");
            Assert.False(session.IsRunning);
            Assert.Equal(CadCommandOutcome.Completed, session.LastOutcome);
        }

        // #78b: PEDIT -> Edit vertex -> Tangent converts typed UCS angle to WCS via Ucs.AngleToWorld (measured in AutoCAD 2021).
        [Fact]
        public void Pedit_EditVertexTangentUnderRotatedUcs_StoresWorldTangentAngle()
        {
            var database = new DxfDatabase("AC1027");
            var heavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0), new GeoPoint3(20, 0, 0) },
                0.0,
                false,
                0.0,
                0.0,
                new double[3]
            );
            database.ModelSpace.AppendEntity(heavy);
            CadDocument document = CadDocument.From(database, "pedit-78b.dxf");
            CadCommandSession session = Session(document);

            Run(session, "UCS", "Z", "45");
            Run(session, "PEDIT", new[] { heavy.Handle }, "E", "T", "0", "X", "F", "X");

            Assert.False(session.IsRunning);
            DxfPolyline2d after = Assert.Single(All<DxfPolyline2d>(document.ModelSpace));
            DxfVertex2d first = after.First();
            Assert.True(first.TangentUsed);
            Assert.Equal(Math.PI / 4.0, first.Tangent, 6);
        }

        // #84: ARRAYPATH Measure -> Items refuses 0 and negative distance with "Value must be positive and nonzero." and reprompts.
        [Fact]
        public void ArrayPath_MeasureItemsNonPositiveDistance_RefusesAndReprompts()
        {
            CadDocument document = Blank();
            var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var item = new DxfCircle { Center = new GeoPoint3(0, 0, 0), Radius = 2.0 };
            document.ApplyEdit("setup", null, s =>
            {
                s.Append(document.ModelSpace, path);
                s.Append(document.ModelSpace, item);
            });
            CadCommandSession session = Session(document);

            Run(
                session,
                "ARRAYPATH",
                new[] { item.Handle },
                Enter,
                new[] { path.Handle },
                "I",
                "0",
                "-5",
                "10",
                Enter,
                "X"
            );

            Assert.False(session.IsRunning);
            Assert.Equal(
                2,
                session.History.Count(l =>
                    string.Equals(l, "Value must be positive and nonzero.", StringComparison.Ordinal)
                )
            );
        }

        // #87b: DIMCENTER aligns center mark to rotated UCS and places lines at circle's Z elevation (measured in AutoCAD 2021).
        [Fact]
        public void DimCenter_RotatedUcsAndElevatedCircle_AlignsToUcsAtCircleZ()
        {
            var database = new DxfDatabase("AC1027");
            var circle = new DxfCircle { Center = new GeoPoint3(50, 80, 10), Radius = 10.0 };
            database.ModelSpace.AppendEntity(circle);
            CadDocument document = CadDocument.From(database, "dimcenter-87.dxf");
            CadCommandSession session = Session(document);

            Run(session, "UCS", "Z", "45");
            Run(session, "DIMCENTER", new[] { circle.Handle });

            Assert.False(session.IsRunning);
            DxfLine[] marks = All<DxfLine>(document.ModelSpace).ToArray();
            Assert.Equal(2, marks.Length);
            Assert.All(marks, l =>
            {
                Assert.Equal(10.0, l.StartPoint.Z, 6);
                Assert.Equal(10.0, l.EndPoint.Z, 6);
            });
            // One mark runs at +45 deg (dx == dy) and the other at +135 deg (dx == -dy).
            GeoVector3 v0 = marks[0].EndPoint - marks[0].StartPoint;
            Assert.Equal(Math.Abs(v0.X), Math.Abs(v0.Y), 6);
        }

        // #89a: XCLIP Clipdepth after moving clipped block reference computes depth in current BlockTransform, not stale filter.Origin.
        [Fact]
        public void XClip_ClipdepthAfterMovingReference_MeasuresRelativeToMovedReference()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B1" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);

            // Attach a vertical clip plane (RotationY(-pi/2) maps world +X to clip +Z, so Normal = (1,0,0), Origin = (0,0,0)).
            GeoTransform3 worldToClip = GeoTransform3.RotationY(-Math.PI / 2.0);
            insert.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(10, 10) }, worldToClip);

            // Move the block reference by (+100, 0, 0).
            insert.TransformBy(GeoTransform3.Translation(new GeoVector3(100, 0, 0)));

            CadDocument document = CadDocument.From(database, "xclip-depth.dxf");
            CadCommandSession session = Session(document);

            // Pick front at (110, 0) (depth +10 relative to moved block at x=100) and back at (95, 0) (depth -5).
            Run(session, "XCLIP", new[] { insert.Handle }, Enter, "C", P(110, 0), P(95, 0));

            Assert.False(session.IsRunning);
            DxfSpatialFilter updated = ((DxfBlockReference)document.FindEntity(insert.Handle)).SpatialFilter;
            Assert.NotNull(updated.FrontClip);
            Assert.NotNull(updated.BackClip);
            Assert.Equal(10.0, updated.FrontClip.Value, 6);
            Assert.Equal(-5.0, updated.BackClip.Value, 6);
        }

        // #89b: XCLIP Polygonal uses a thickness check (twice area over longest side vs EqualPoint), accepting a valid 0.02 x 0.02 triangle and rejecting the measured 1e8 x 1e-12 sliver with the zero-area message (AutoCAD 2021 probe7).
        [Fact]
        public void XClip_PolygonalAreaCheck_AcceptsTinyTriangleAndRejectsThinSliver()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B2" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);

            CadDocument document = CadDocument.From(database, "xclip-area.dxf");
            CadCommandSession session = Session(document);

            // Small valid 0.02 x 0.02 triangle (accepted by AutoCAD 2021 probe7; area 2e-4 < EqualPoint 1e-3, thickness ~0.0141 > EqualPoint).
            Run(session, "XCLIP", new[] { insert.Handle }, Enter, "N", "P", P(0, 0), P(0.02, 0), P(0, 0.02), Enter);
            Assert.False(session.IsRunning);
            Assert.NotNull(((DxfBlockReference)document.FindEntity(insert.Handle)).SpatialFilter);

            // Measured degenerate sliver 1e8 x 1e-12 (rejected by AutoCAD 2021 probe7 with "Boundaries with zero area are not acceptable.").
            Run(
                session,
                "XCLIP",
                new[] { insert.Handle },
                Enter,
                "N",
                "Y",
                "P",
                P(0, 0),
                P(1e8, 0),
                P(0, 1e-12),
                Enter
            );
            Assert.Contains("Boundaries with zero area are not acceptable.", session.History);
            Assert.DoesNotContain("Self-intersecting clip boundaries are not acceptable.", session.History);
        }

        // Follow-up (a25pz REVIEW-3 / probe7 + fu5-acad probe_xclip2..6, probe_r2 + rva31d3fu5-acad sel):
        // XCLIP matches AutoCAD 2021's measured cutoffs across Polygonal, Rectangular and Select polyline:
        // - Polygonal/Rectangular accept squares down to 1e-6 and thin slivers down to 1e-6 thick (1e6 x 5e-4, 1e8 x 1e-6),
        //   while rejecting 8e-7 squares, 100 x 9e-7 and 1e6 x 1e-7 slivers as zero area and 1e-8 segments as zero length.
        // - Select polyline accepts squares down to 1e-6 and slivers thicker than ~7.5e-7 * longestSide (1e6 x 1, 1e3 x 1e-3,
        //   100 x 1e-4), while rejecting 8e-7 squares, 100 x 9e-7, 1e6 x 0.5, 1e6 x 5e-4 and 1e6 x 1e-6 as zero area.
        // - Near-touching boundaries accept a 1e-10 gap and refuse a 1e-12 gap as self-intersecting.
        [Fact]
        public void XClip_TinyAndSliverBoundaries_MatchAutoCadRelativeTolerance()
        {
            CadCommandSession FreshSession(out CadDocument doc, out string insertHandle)
            {
                var db = new DxfDatabase("AC1027");
                var block = new DxfBlockTableRecord { Name = "B3" };
                db.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                var ins = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
                db.ModelSpace.AppendEntity(ins);
                doc = CadDocument.From(db, "xclip-rel.dxf");
                insertHandle = ins.Handle;
                return Session(doc);
            }

            void RunSelectPolyline(bool expectAccepted, string expectedMessage, params GeoPoint2[] vertices)
            {
                CadCommandSession sp = FreshSession(out CadDocument dp, out string hp);
                var pl = new DxfPolyline { Closed = true };

                for (int i = 0; i < vertices.Length; i++)
                {
                    pl.AddVertexAt(i, vertices[i], 0, 0, 0);
                }

                dp.Database.ModelSpace.AppendEntity(pl);
                dp.Regen();
                Run(sp, "XCLIP", new[] { hp }, Enter, "N", "S", new[] { pl.Handle });

                if (expectAccepted)
                {
                    Assert.NotNull(((DxfBlockReference)dp.FindEntity(hp)).SpatialFilter);
                }
                else
                {
                    Assert.Null(((DxfBlockReference)dp.FindEntity(hp)).SpatialFilter);
                    Assert.Contains(expectedMessage, sp.History);
                }
            }

            // 1. Polygonal 1e-5 x 1e-5 square and triangle (probe7 / probe_xclip2): accepted.
            CadCommandSession s1 = FreshSession(out CadDocument d1, out string h1);
            Run(s1, "XCLIP", new[] { h1 }, Enter, "N", "P", P(0, 0), P(1e-5, 0), P(1e-5, 1e-5), P(0, 1e-5), Enter);
            Assert.False(s1.IsRunning);
            Assert.NotNull(((DxfBlockReference)d1.FindEntity(h1)).SpatialFilter);
            Assert.DoesNotContain("Invalid point, polygon segment is zero length.", s1.History);
            Assert.DoesNotContain("Boundaries with zero area are not acceptable.", s1.History);

            CadCommandSession s1t = FreshSession(out CadDocument d1t, out string h1t);
            Run(s1t, "XCLIP", new[] { h1t }, Enter, "N", "P", P(0, 0), P(1e-5, 0), P(0, 1e-5), Enter);
            Assert.False(s1t.IsRunning);
            Assert.NotNull(((DxfBlockReference)d1t.FindEntity(h1t)).SpatialFilter);

            // 2. Polygonal 1e6 x 5e-4 triangle (probe7): accepted.
            CadCommandSession s2 = FreshSession(out CadDocument d2, out string h2);
            Run(s2, "XCLIP", new[] { h2 }, Enter, "N", "P", P(0, 0), P(1e6, 0), P(0, 5e-4), Enter);
            Assert.False(s2.IsRunning);
            Assert.NotNull(((DxfBlockReference)d2.FindEntity(h2)).SpatialFilter);
            Assert.DoesNotContain("Boundaries with zero area are not acceptable.", s2.History);
            Assert.DoesNotContain("Self-intersecting clip boundaries are not acceptable.", s2.History);

            // 3. Polygonal 1e-6 x 1e-6 square, 100 x 1e-6 and 1e8 x 1e-6 slivers (probe_xclip3/4): accepted.
            CadCommandSession s3 = FreshSession(out CadDocument d3, out string h3);
            Run(s3, "XCLIP", new[] { h3 }, Enter, "N", "P", P(0, 0), P(1e-6, 0), P(1e-6, 1e-6), P(0, 1e-6), Enter);
            Assert.NotNull(((DxfBlockReference)d3.FindEntity(h3)).SpatialFilter);

            CadCommandSession s3b = FreshSession(out CadDocument d3b, out string h3b);
            Run(s3b, "XCLIP", new[] { h3b }, Enter, "N", "P", P(0, 0), P(100, 0), P(0, 1e-6), Enter);
            Assert.NotNull(((DxfBlockReference)d3b.FindEntity(h3b)).SpatialFilter);

            CadCommandSession s4 = FreshSession(out CadDocument d4, out string h4);
            Run(s4, "XCLIP", new[] { h4 }, Enter, "N", "P", P(0, 0), P(1e8, 0), P(0, 1e-6), Enter);
            Assert.NotNull(((DxfBlockReference)d4.FindEntity(h4)).SpatialFilter);

            // 4. Polygonal 8e-7 square, 100 x 9e-7 sliver and 1e-7 square (probe_xclip2/3/4): refused as zero area.
            CadCommandSession s5a = FreshSession(out CadDocument d5a, out string h5a);
            Run(s5a, "XCLIP", new[] { h5a }, Enter, "N", "P", P(0, 0), P(8e-7, 0), P(8e-7, 8e-7), P(0, 8e-7), Enter);
            Assert.Null(((DxfBlockReference)d5a.FindEntity(h5a)).SpatialFilter);
            Assert.Contains("Boundaries with zero area are not acceptable.", s5a.History);

            CadCommandSession s5b = FreshSession(out CadDocument d5b, out string h5b);
            Run(s5b, "XCLIP", new[] { h5b }, Enter, "N", "P", P(0, 0), P(100, 0), P(0, 9e-7), Enter);
            Assert.Null(((DxfBlockReference)d5b.FindEntity(h5b)).SpatialFilter);
            Assert.Contains("Boundaries with zero area are not acceptable.", s5b.History);

            CadCommandSession s5 = FreshSession(out CadDocument d5, out string h5);
            Run(s5, "XCLIP", new[] { h5 }, Enter, "N", "P", P(0, 0), P(1e-7, 0), P(1e-7, 1e-7), P(0, 1e-7), Enter);
            Assert.Null(((DxfBlockReference)d5.FindEntity(h5)).SpatialFilter);
            Assert.Contains("Boundaries with zero area are not acceptable.", s5.History);
            Assert.DoesNotContain("Invalid point, polygon segment is zero length.", s5.History);

            // 5. Polygonal 1e-8 segment (probe_xclip2): refused at point entry as zero length.
            CadCommandSession s6 = FreshSession(out CadDocument d6, out string h6);
            Run(s6, "XCLIP", new[] { h6 }, Enter, "N", "P", P(0, 0), P(1e-8, 0), Enter);
            Assert.Null(((DxfBlockReference)d6.FindEntity(h6)).SpatialFilter);
            Assert.Contains("Invalid point, polygon segment is zero length.", s6.History);

            // 6. Rectangular 1e-5 x 1e-5, 1e-6 x 1e-6 and 1e6 x 5e-4 accepted; 8e-7 x 8e-7 and 1e-7 x 1e-7 refused as zero area.
            CadCommandSession sr1 = FreshSession(out CadDocument dr1, out string hr1);
            Run(sr1, "XCLIP", new[] { hr1 }, Enter, "N", "R", P(0, 0), P(1e-5, 1e-5));
            Assert.NotNull(((DxfBlockReference)dr1.FindEntity(hr1)).SpatialFilter);

            CadCommandSession sr1b = FreshSession(out CadDocument dr1b, out string hr1b);
            Run(sr1b, "XCLIP", new[] { hr1b }, Enter, "N", "R", P(0, 0), P(1e-6, 1e-6));
            Assert.NotNull(((DxfBlockReference)dr1b.FindEntity(hr1b)).SpatialFilter);

            CadCommandSession sr2 = FreshSession(out CadDocument dr2, out string hr2);
            Run(sr2, "XCLIP", new[] { hr2 }, Enter, "N", "R", P(0, 0), P(1e6, 5e-4));
            Assert.NotNull(((DxfBlockReference)dr2.FindEntity(hr2)).SpatialFilter);

            CadCommandSession sr3a = FreshSession(out CadDocument dr3a, out string hr3a);
            Run(sr3a, "XCLIP", new[] { hr3a }, Enter, "N", "R", P(0, 0), P(8e-7, 8e-7));
            Assert.Null(((DxfBlockReference)dr3a.FindEntity(hr3a)).SpatialFilter);
            Assert.Contains("Boundaries with zero area are not acceptable.", sr3a.History);

            CadCommandSession sr3 = FreshSession(out CadDocument dr3, out string hr3);
            Run(sr3, "XCLIP", new[] { hr3 }, Enter, "N", "R", P(0, 0), P(1e-7, 1e-7));
            Assert.Null(((DxfBlockReference)dr3.FindEntity(hr3)).SpatialFilter);
            Assert.Contains("Boundaries with zero area are not acceptable.", sr3.History);

            // 7. Select polyline (sel.out.txt + probe_r2.out.txt): accepts 1e-5/1e-6 squares and 1e-6-ratio slivers
            //    (1e6 x 1, 1e3 x 1e-3, 100 x 1e-4); refuses 8e-7 square, 100 x 9e-7, 1e6 x 0.5, 1e6 x 5e-4, 1e6 x 1e-6 and 1e-7 square.
            const string ZeroArea = "Boundaries with zero area are not acceptable.";
            RunSelectPolyline(
                true,
                null,
                new GeoPoint2(0, 0),
                new GeoPoint2(1e-5, 0),
                new GeoPoint2(1e-5, 1e-5),
                new GeoPoint2(0, 1e-5)
            );
            RunSelectPolyline(
                true,
                null,
                new GeoPoint2(0, 0),
                new GeoPoint2(1e-6, 0),
                new GeoPoint2(1e-6, 1e-6),
                new GeoPoint2(0, 1e-6)
            );
            RunSelectPolyline(true, null, new GeoPoint2(0, 0), new GeoPoint2(1e6, 0), new GeoPoint2(0, 1.0));
            RunSelectPolyline(true, null, new GeoPoint2(0, 0), new GeoPoint2(1e3, 0), new GeoPoint2(0, 1e-3));
            RunSelectPolyline(true, null, new GeoPoint2(0, 0), new GeoPoint2(100, 0), new GeoPoint2(0, 1e-4));

            RunSelectPolyline(
                false,
                ZeroArea,
                new GeoPoint2(0, 0),
                new GeoPoint2(8e-7, 0),
                new GeoPoint2(8e-7, 8e-7),
                new GeoPoint2(0, 8e-7)
            );
            RunSelectPolyline(false, ZeroArea, new GeoPoint2(0, 0), new GeoPoint2(100, 0), new GeoPoint2(0, 9e-7));
            RunSelectPolyline(false, ZeroArea, new GeoPoint2(0, 0), new GeoPoint2(1e6, 0), new GeoPoint2(0, 0.5));
            RunSelectPolyline(false, ZeroArea, new GeoPoint2(0, 0), new GeoPoint2(1e6, 0), new GeoPoint2(0, 5e-4));
            RunSelectPolyline(false, ZeroArea, new GeoPoint2(0, 0), new GeoPoint2(1e6, 0), new GeoPoint2(0, 1e-6));
            RunSelectPolyline(
                false,
                ZeroArea,
                new GeoPoint2(0, 0),
                new GeoPoint2(1e-7, 0),
                new GeoPoint2(1e-7, 1e-7),
                new GeoPoint2(0, 1e-7)
            );

            // 8. Near-touching self-intersection cutoff (probe_r2.out.txt): 1e-10 gap accepted, 1e-12 gap refused (Polygonal & Select polyline).
            const string SelfInt = "Self-intersecting clip boundaries are not acceptable.";
            CadCommandSession sg1 = FreshSession(out CadDocument dg1, out string hg1);
            Run(
                sg1,
                "XCLIP",
                new[] { hg1 },
                Enter,
                "N",
                "P",
                P(0, 0),
                P(10, 0),
                P(10, 10),
                P(5, 1e-10),
                P(0, 10),
                Enter
            );
            Assert.NotNull(((DxfBlockReference)dg1.FindEntity(hg1)).SpatialFilter);

            CadCommandSession sg2 = FreshSession(out CadDocument dg2, out string hg2);
            Run(
                sg2,
                "XCLIP",
                new[] { hg2 },
                Enter,
                "N",
                "P",
                P(0, 0),
                P(10, 0),
                P(10, 10),
                P(5, 1e-12),
                P(0, 10),
                Enter
            );
            Assert.Null(((DxfBlockReference)dg2.FindEntity(hg2)).SpatialFilter);
            Assert.Contains(SelfInt, sg2.History);

            RunSelectPolyline(
                true,
                null,
                new GeoPoint2(0, 0),
                new GeoPoint2(10, 0),
                new GeoPoint2(10, 10),
                new GeoPoint2(5, 1e-10),
                new GeoPoint2(0, 10)
            );
            RunSelectPolyline(
                false,
                SelfInt,
                new GeoPoint2(0, 0),
                new GeoPoint2(10, 0),
                new GeoPoint2(10, 10),
                new GeoPoint2(5, 1e-12),
                new GeoPoint2(0, 10)
            );
        }

        // #98: Deleting a non-primary layout (Layout2) strips the dangling group 330 layout handle from ADSK_XREC_VTRVIEWINFO on its saved views.
        [Fact]
        public void LayoutDelete_ClearsDanglingViewLayoutHandleOnNonPrimaryLayout()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Create Layout2 and save a paperspace view on Layout2 (writes group 330 -> Layout2 handle in ADSK_XREC_VTRVIEWINFO).
            Run(session, "-LAYOUT", "N", "Layout2");
            Run(session, "CTAB", "Layout2");
            Run(session, "-VIEW", "W", "V_L2", P(0, 0), P(100, 100));
            DxfViewTableRecord viewBefore = document.Database.ViewTable["V_L2"];
            Assert.NotNull(viewBefore.Layout);
            DxfXrecord infoBefore = (DxfXrecord)viewBefore.ExtensionDictionary.GetAt("ADSK_XREC_VTRVIEWINFO");
            Assert.Contains(infoBefore.Data, g => g.TypeCode == 330);

            // Delete Layout2 -> V_L2 stays in ViewTable with Layout == null AND no dangling group 330 handle in ADSK_XREC_VTRVIEWINFO.
            Run(session, "-LAYOUT", "D", "Layout2");
            DxfViewTableRecord viewAfter = document.Database.ViewTable["V_L2"];
            Assert.Null(viewAfter.Layout);
            DxfXrecord infoAfter = (DxfXrecord)viewAfter.ExtensionDictionary.GetAt("ADSK_XREC_VTRVIEWINFO");
            Assert.DoesNotContain(infoAfter.Data, g => g.TypeCode == 330);
        }

        // #100: -VIEW Window rejects infinite box; -VIEW Settings Layer snapshot accepts C/Cancel.
        [Fact]
        public void View_WindowRejectsInfiniteBoxAndLayerSnapshotAcceptsCancelKeyword()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-VIEW", "W", "V_INF", P(-1e308, 0), P(1e308, 10));
            Assert.False(session.IsRunning);
            Assert.False(document.Database.ViewTable.Has("V_INF"));

            Run(session, "-VIEW", "S", "V1");
            Run(session, "-VIEW", "E", "L", "V1", "C");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Invalid option keyword.", session.History);
        }

        // #103: SAVE / SAVEAS / DXFOUT with FILEDIA=0 resolve relative paths against DrawingFolder, not process CWD.
        [Fact]
        public void SaveAndSaveAsAndDxfOut_RelativePathWithFileDiaZero_ResolvesAgainstDrawingFolder()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "opencad2d-a25pz-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string origPath = Path.Combine(tempDir, "orig.dxf");
                CadDocument document = Blank();
                document.SaveAs(origPath);

                CadCommandSession session = Session(document);
                Run(session, "SETVAR", "FILEDIA", "0");

                // SAVEAS on DXF asks format (<DXF> -> Enter), DXF precision (<16> -> Enter), then file name.
                Run(session, "SAVEAS", Enter, Enter, "rel-saveas.dxf");
                Assert.False(session.IsRunning);
                Assert.True(File.Exists(Path.Combine(tempDir, "rel-saveas.dxf")));

                // SAVE relative name "rel-save.dxf" -> must land in tempDir, not CWD!
                Run(session, "SAVE", "rel-save.dxf");
                Assert.False(session.IsRunning);
                Assert.True(File.Exists(Path.Combine(tempDir, "rel-save.dxf")));

                // DXFOUT relative name "rel-dxfout.dxf" -> must land in tempDir, not CWD!
                Run(session, "DXFOUT", "rel-dxfout.dxf", Enter);
                Assert.False(session.IsRunning);
                Assert.True(File.Exists(Path.Combine(tempDir, "rel-dxfout.dxf")));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }

                // Clean up any stray files accidentally written to CWD during red run.
                foreach (string stray in new[] { "rel-saveas.dxf", "rel-save.dxf", "rel-dxfout.dxf" })
                {
                    if (File.Exists(stray))
                    {
                        File.Delete(stray);
                    }
                }
            }
        }
    }
}
