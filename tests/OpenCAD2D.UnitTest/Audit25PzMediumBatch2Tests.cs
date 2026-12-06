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

        // #89b: XCLIP Polygonal accepts valid small 0.02 x 0.02 triangle (area 2e-4 < EqualPoint 1e-3) and rejects thin sliver 1e6 x 5e-4 (area 250 >> EqualPoint).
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

            // Small valid 0.02 x 0.02 triangle (side 0.02 >> EqualPoint 1e-3, area = 2e-4 < EqualPoint 1e-3).
            Run(session, "XCLIP", new[] { insert.Handle }, Enter, "N", "P", P(0, 0), P(0.02, 0), P(0, 0.02), Enter);
            Assert.False(session.IsRunning);
            Assert.NotNull(((DxfBlockReference)document.FindEntity(insert.Handle)).SpatialFilter);

            // Degenerate thin sliver 1e6 x 5e-4 (area = 250 >> EqualPoint, but altitude ~5e-4 <= EqualPoint 1e-3).
            Run(session, "XCLIP", new[] { insert.Handle }, Enter, "N", "Y", "P", P(0, 0), P(1e6, 0), P(0, 5e-4), Enter);
            Assert.Contains("Boundaries with zero area are not acceptable.", session.History);
        }

        // #98: Deleting Layout1 (*Paper_Space) cleans VP layer overrides; deleting Layout2 clears DxfViewTableRecord.Layout.
        [Fact]
        public void LayoutDelete_CleansOverridesOnPaperSpaceHolderAndClearsViewLayoutOnOtherLayout()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Create Layout2 and switch to it to save a paperspace view on Layout2.
            Run(session, "-LAYOUT", "N", "Layout2");
            Run(session, "CTAB", "Layout2");
            Run(session, "-VIEW", "W", "V_L2", P(0, 0), P(100, 100));
            DxfViewTableRecord viewL2 = document.Database.ViewTable["V_L2"];
            Assert.NotNull(viewL2.Layout);

            // Put a VP color override on a viewport in Layout1 (*Paper_Space).
            Run(session, "CTAB", "Layout1");
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(50, 50, 0),
                Width = 40,
                Height = 30,
                ViewCenter = new GeoPoint2(0, 0),
                ViewHeight = 30,
                On = true,
            };
            document.ApplyEdit("add-vp-l1", null, s =>
            {
                s.Append(document.CurrentSpace, vp);
                s.Database.LayerTable["0"].GetViewportOverrides(vp).Color = DxfColor.FromColorIndex(
                    DxfColorMethod.ByAci,
                    1
                );
            });
            Assert.True(document.Database.LayerTable["0"].HasOverrides);

            // Delete Layout2 -> view V_L2's Layout must be cleared to null.
            Run(session, "-LAYOUT", "D", "Layout2");
            Assert.Null(document.Database.ViewTable["V_L2"].Layout);

            // Delete Layout1 (*Paper_Space holder) -> VP override on layer "0" must be forgotten.
            Run(session, "-LAYOUT", "D", "Layout1");
            Assert.False(document.Database.LayerTable["0"].HasOverrides);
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
