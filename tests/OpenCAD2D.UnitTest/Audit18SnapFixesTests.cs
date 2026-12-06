using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit18 findings in ObjectSnap, CadGrips, Constraints, CadDynamicBlocks, and CadTable*.
    /// </summary>
    public class Audit18SnapFixesTests
    {
        private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        private static PickIndex EmptyIndex()
        {
            CadDocument document = Blank();
            return document.GetPickIndex(document.ModelSpace);
        }

        // #4: Tolerance.Default.EqualAngleRad (1 deg) must not disable sub-degree SNAPANG/POLARANG or small clip arc spans.
        [Fact]
        public void ObjectSnap_SubDegreePolarAndSnapAngle_AndSmallClipArcSpan_Work()
        {
            PickIndex empty = EmptyIndex();
            double halfDeg = 0.5 * Math.PI / 180.0;

            var polarSnap = new ObjectSnap(Tolerance.Default) { Polar = true, PolarAngle = halfDeg };
            CadSnapResult polar = polarSnap.Snap(
                empty,
                new GeoPoint2(100.0 * Math.Cos(halfDeg), 100.0 * Math.Sin(halfDeg)),
                5.0,
                GeoPoint2.Origin
            );
            Assert.Equal(CadSnapKind.Polar, polar.Kind);
            Near(new GeoPoint2(100.0 * Math.Cos(halfDeg), 100.0 * Math.Sin(halfDeg)), polar.Point, 1E-6);

            var orthoSnap = new ObjectSnap(Tolerance.Default) { Ortho = true, SnapAngle = halfDeg };
            CadSnapResult ortho = orthoSnap.Snap(empty, new GeoPoint2(100.0, 0.0), 5.0, GeoPoint2.Origin);
            Assert.Equal(CadSnapKind.Ortho, ortho.Kind);
            Assert.True(
                Math.Abs(ortho.Point.Y - 100.0 * Math.Cos(halfDeg) * Math.Sin(halfDeg)) < 1E-6,
                "Expected Ortho to lock onto 0.5 deg SnapAngle, got Y=" + ortho.Point.Y
            );

            // Clipped circle R=1000 at origin, clip box [999.9, 1000.1] x [1, 2], aperture 5 around (1000, 0).
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "BIGCIRC", Origin = GeoPoint3.Origin };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 1000.0));
            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);
            CadDocument doc = CadDocument.From(db, "cliparc.dxf");
            CadCommandSession session = Session(doc);
            Run(session, "XCLIP", new[] { insert.Handle }, Enter, "New boundary", "Rectangular", "999.9,1", "1000.1,2");

            PickIndex index = doc.GetPickIndex(doc.ModelSpace);
            var hitSnap = new ObjectSnap(Tolerance.Default) { Modes = CadSnapModes.Center, SnapOnHit = true };
            CadSnapResult hit = hitSnap.Snap(index, new GeoPoint2(1000.0, 0.0), 5.0);
            Assert.Equal(CadSnapKind.Center, hit.Kind);
            Near(GeoPoint2.Origin, hit.Point, 1E-6);
        }

        // #5: Tiny PolarAngle must not overflow 32-bit int in Tracking or BestPolarRay.
        [Fact]
        public void ObjectSnap_TinyPolarAngle_DoesNotOverflowInt()
        {
            PickIndex empty = EmptyIndex();
            var snap = new ObjectSnap(new Tolerance(1E-6, 1E-6, 1E-12))
            {
                Polar = true,
                Tracking = true,
                PolarAngle = 1E-9,
            };
            snap.AcquireTrackPoint(GeoPoint2.Origin);
            CadSnapResult res = snap.Snap(empty, new GeoPoint2(10.0, 0.0), 5.0, GeoPoint2.Origin);
            Assert.NotEqual(CadSnapKind.None, res.Kind);
        }

        // #6: Temporary tracking point (TT) / OTRACK must still work when running OSNAP is off (IsOn == false).
        [Fact]
        public void ObjectSnap_TrackingWithRunningOsnapOff_StillTracksAcquiredPoint()
        {
            PickIndex empty = EmptyIndex();
            var snap = new ObjectSnap(Tolerance.Default) { IsOn = false, Tracking = true };
            snap.AcquireTrackPoint(new GeoPoint2(2000.0, 0.0));
            CadSnapResult result = snap.Snap(empty, new GeoPoint2(2000.3, 700.0), 5.0);
            Assert.Equal(CadSnapKind.Tracking, result.Kind);
            Near(new GeoPoint2(2000.0, 700.0), result.Point, 1E-6);
        }

        // #10: Dragging center grip of a clipped viewport must respect boundary locked layer and record boundary handle.
        [Fact]
        public void CadGrips_ClippedViewportCenterDrag_RespectsLockedBoundaryAndRecordsBoundary()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED" });
            CadDocument doc = CadDocument.From(db, "clipvp.dxf");
            CadSpace paper = doc.Spaces.First(s => !s.IsModel);
            doc.ShowSpace(paper);
            CadCommandSession session = Session(doc);

            Run(session, "PLINE", "0,0", "50,0", "50,50", "0,50", "C");
            DxfPolyline clip = All<DxfPolyline>(paper).Single();
            Run(session, "MVIEW", "Object", new[] { clip.Handle });
            DxfViewport vp = All<DxfViewport>(paper).First(v => v.NonRectClipEntity != null);

            CadPropertyEditor.Set(doc, new[] { clip.Handle }, "Layer", "LOCKED");
            CadLayerEditor.SetLocked(doc, "LOCKED", true);

            IReadOnlyList<CadGrip> grips = CadGrips.Of(doc.FindEntity(vp.Handle));
            int centerIndex = -1;
            for (int i = 0; i < grips.Count; i++)
            {
                if (grips[i].Kind == CadGripKind.Center)
                {
                    centerIndex = i;
                    break;
                }
            }
            Assert.True(centerIndex >= 0);

            // Locked boundary must refuse the drag and leave both untouched.
            CadEditResult blocked = CadGrips.Drag(doc, vp.Handle, centerIndex, new GeoPoint2(75.0, 25.0));
            Assert.False(blocked.Succeeded);
            var clipAfterBlocked = (DxfPolyline)doc.FindEntity(clip.Handle);
            Near(new GeoPoint2(0.0, 0.0), clipAfterBlocked.GetPoint2dAt(0), 1E-6);

            // Unlock boundary: drag must succeed and include boundary handle in Records.
            CadLayerEditor.SetLocked(doc, "LOCKED", false);
            CadEditResult moved = CadGrips.Drag(doc, vp.Handle, centerIndex, new GeoPoint2(75.0, 25.0));
            Assert.True(moved.Succeeded);
            Assert.Contains(moved.Records, r =>
                string.Equals(r.Handle, clip.Handle, StringComparison.OrdinalIgnoreCase)
            );
            var clipAfterMove = (DxfPolyline)doc.FindEntity(clip.Handle);
            Near(new GeoPoint2(50.0, 0.0), clipAfterMove.GetPoint2dAt(0), 1E-6);
        }

        // #12: Table operations on a locked layer must be refused (CadTableEditor, CadTableDrag).
        [Fact]
        public void CadTableEditor_OnLockedLayer_RefusesEdits()
        {
            var db = new DxfDatabase("AC1027");
            var locked = new DxfLayerTableRecord { Name = "LOCKED" };
            db.LayerTable.Add(locked);
            var table = new DxfTable(new GeoPoint3(0.0, 0.0, 0.0), 3, 2, 10.0, 40.0) { Layer = "LOCKED" };
            db.ModelSpace.AppendEntity(table);
            table.SetTextString(0, 0, "ORIG");
            locked.IsLocked = true;

            CadDocument doc = CadDocument.From(db, "lockedtable.dxf");
            CadEditResult res = CadTableEditor.SetText(doc, table.Handle, 0, 0, "X");
            Assert.False(res.Succeeded);
            Assert.Equal("ORIG", ((DxfTable)doc.FindEntity(table.Handle)).TextString(0, 0));

            CadTableDrag drag = CadTableDrag.Column(doc, table.Handle, 1, true);
            Assert.NotNull(drag);
            drag.Update(new GeoPoint2(60.0, -5.0), false);
            CadEditResult dragRes = drag.Commit();
            Assert.False(dragRes.Succeeded);
        }

        // #25: Deep right-associative Power() recursion must be bounded by MaxDepth (128).
        [Fact]
        public void ConstraintExpression_DeepPowerChain_IsRejectedByDepthLimit()
        {
            string deep = string.Join("^", Enumerable.Repeat("1", 200));
            bool ok = CadConstraintExpression.TryEvaluate(deep, null, out _, out string error);
            Assert.False(ok);
            Assert.False(string.IsNullOrEmpty(error));

            string huge = string.Join("^", Enumerable.Repeat("2", 10000));
            Assert.False(CadConstraintExpression.TryEvaluate(huge, null, out _, out _));
        }

        // #39: LineCircle intersection with distant XLINE origin must stay accurate.
        [Fact]
        public void ObjectSnap_LineCircleIntersection_WithDistantXlineOrigin_FindsBothIntersections()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10.0));
            db.ModelSpace.AppendEntity(
                new DxfXline { BasePoint = new GeoPoint3(1E9, 5.0, 0.0), UnitDir = GeoVector3.XAxis }
            );
            CadDocument doc = CadDocument.From(db, "xlinecirc.dxf");
            PickIndex index = doc.GetPickIndex(doc.ModelSpace);

            var snap = new ObjectSnap(Tolerance.Default) { Modes = CadSnapModes.Intersection };
            double expectedX = Math.Sqrt(75.0);
            CadSnapResult right = snap.Snap(index, new GeoPoint2(expectedX, 5.0), 1.0);
            Assert.Equal(CadSnapKind.Intersection, right.Kind);
            Near(new GeoPoint2(expectedX, 5.0), right.Point, 1E-6);

            CadSnapResult left = snap.Snap(index, new GeoPoint2(-expectedX, 5.0), 1.0);
            Assert.Equal(CadSnapKind.Intersection, left.Kind);
            Near(new GeoPoint2(-expectedX, 5.0), left.Point, 1E-6);
        }

        // #43: Clip boundary shoelace area at large UTM coordinates (1e9, 1e9) must not cancel to zero.
        [Fact]
        public void CadGrips_ClipBoundaryAtLargeCoordinates_CanBeDraggedAndFlipsOutward()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "UTM", Origin = GeoPoint3.Origin };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 10.0, 0.0)));
            var insert = new DxfBlockReference(new GeoPoint3(1E9, 1E9, 0.0), block);
            db.ModelSpace.AppendEntity(insert);
            CadDocument doc = CadDocument.From(db, "utmclip.dxf");
            CadCommandSession session = Session(doc);
            // Create polygonal clip at origin, then shift SPATIAL_FILTER's 10/20 vertices to (1e9, 1e9) as in a UTM DXF.
            Run(
                session,
                "XCLIP",
                new[] { insert.Handle },
                Enter,
                "New boundary",
                "Polygonal",
                P(0.0, 0.0),
                P(5.0, 0.0),
                P(5.0, 5.0),
                P(2.5, 6.0),
                P(0.0, 5.0),
                Enter
            );
            Assert.NotNull(((DxfBlockReference)doc.FindEntity(insert.Handle)).SpatialFilter);
            string[] lines = doc.Database.ToText().Replace("\r\n", "\n").Split('\n');
            bool inFilter = false;
            bool inPoints = false;
            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string val = lines[i + 1].Trim();
                if (code == "0")
                {
                    inFilter = val == "SPATIAL_FILTER";
                    inPoints = false;
                }
                else if (inFilter && code == "70")
                {
                    inPoints = true;
                }
                else if (inFilter && inPoints && (code == "10" || code == "20"))
                {
                    double coord = double.Parse(val, CultureInfo.InvariantCulture) + 1E9;
                    lines[i + 1] = coord.ToString("R", CultureInfo.InvariantCulture);
                }
                else if (inFilter && inPoints && code == "11")
                {
                    inPoints = false;
                }
            }
            doc = CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)), "utmclip2.dxf");

            IReadOnlyList<CadGrip> grips = CadGrips.Of(doc.FindEntity(insert.Handle));
            int flipIndex = -1;
            int vertexIndex = -1;
            for (int i = 0; i < grips.Count; i++)
            {
                if (grips[i].Kind == CadGripKind.ClipFlip)
                {
                    flipIndex = i;
                }
                else if (grips[i].Kind == CadGripKind.ClipVertex && vertexIndex < 0)
                {
                    vertexIndex = i;
                }
            }
            Assert.True(flipIndex >= 0);
            // CCW bottom edge goes +X, so outward (right side) points -Y.
            Assert.True(grips[flipIndex].Direction.Y < -0.5, "Expected outward clip arrow pointing -Y.");

            CadEditResult dragged = CadGrips.Drag(doc, insert.Handle, vertexIndex, new GeoPoint2(1E9 - 1.0, 1E9 - 1.0));
            Assert.True(dragged.Succeeded, dragged.Message);
        }

        // #47: Huge finite coordinates (1e200) must not write +Infinity or NaN in grip drags.
        [Fact]
        public void CadGrips_HugeCoordinates_RefusedInsteadOfWritingInfinityOrNaN()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10.0);
            var line = new DxfLine(GeoPoint3.Origin, new GeoPoint3(1E200, 0.0, 0.0));
            db.ModelSpace.AppendEntity(circle);
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "huge.dxf");

            CadEditResult cRes = CadGrips.Drag(doc, circle.Handle, 1, new GeoPoint2(1.7E308, 1.7E308));
            Assert.False(cRes.Succeeded);
            Assert.True(IsFinite(((DxfCircle)doc.FindEntity(circle.Handle)).Radius));

            // GeometryHelper's vector length no longer overflows: a radius of 1.41E200 is a finite one and is kept as it is.
            cRes = CadGrips.Drag(doc, circle.Handle, 1, new GeoPoint2(1E200, 1E200));
            Assert.True(cRes.Succeeded, cRes.Message);
            Assert.InRange(((DxfCircle)doc.FindEntity(circle.Handle)).Radius / 1E200, 1.4142, 1.4143);

            CadEditResult lRes = CadGrips.Lengthen(doc, line.Handle, 1, new GeoPoint2(2E200, 0.0));
            Assert.False(lRes.Succeeded);
            Assert.True(IsFinite(((DxfLine)doc.FindEntity(line.Handle)).EndPoint.X));
        }

        // #53: CadTableDrag.Update with NaN cursor must not poison widths; InsertBlock with NaN rotation must Refuse cleanly.
        [Fact]
        public void CadTableDrag_AndInsertBlock_RejectNonFiniteInputsCleanly()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B1", Origin = GeoPoint3.Origin };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 2.0));
            var table = new DxfTable(GeoPoint3.Origin, 3, 2, 10.0, 40.0);
            db.ModelSpace.AppendEntity(table);
            CadDocument doc = CadDocument.From(db, "tablenan.dxf");

            CadTableDrag drag = CadTableDrag.Size(doc, table.Handle, true, true);
            Assert.NotNull(drag);
            drag.Update(new GeoPoint2(double.NaN, 0.0), false);
            Assert.All(drag.Widths, w => Assert.True(IsFinite(w)));
            Assert.All(drag.Heights, h => Assert.True(IsFinite(h)));

            doc.BeginGroup("Batch");
            CadEditResult ins = CadTableEditor.InsertBlock(doc, table.Handle, 1, 0, "B1", 1.0, false, double.NaN, null);
            Assert.False(ins.Succeeded);
            Assert.False(doc.IsGroupTakenBack);
            doc.EndGroup();
        }

        // #60: CadConstraints.IsGeometry must trigger Follow when Circumference changes on a constrained circle.
        [Fact]
        public void Constraints_EditCircumferenceOnRadiusConstrainedCircle_IsRefused()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Run(session, "CIRCLE", "0,0", "10");
            DxfCircle circle = All<DxfCircle>(doc.ModelSpace).Single();
            Run(session, "DCRADIUS", P(10.0, 0.0), P(15.0, 15.0), Enter);
            Assert.NotEmpty(CadConstraints.Open(doc, doc.ModelSpace).Set.Dimensional);

            CadPropertyEditor.Set(
                doc,
                new[] { circle.Handle },
                "Circumference",
                (2.0 * Math.PI * 20.0).ToString("R", CultureInfo.InvariantCulture)
            );
            Assert.Equal(10.0, ((DxfCircle)doc.FindEntity(circle.Handle)).Radius, 6);
        }

        // #61: Removing a vertex of a constrained polyline must drop the orphaned edge constraint instead of rolling back.
        [Fact]
        public void Constraints_RemovingVertexOfConstrainedPolyline_DropsOrphanedEdgeConstraint()
        {
            var db = new DxfDatabase("AC1027");
            var pl = new DxfPolyline();
            pl.AddVertexAt(0, new GeoPoint2(0.0, 0.0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(1, new GeoPoint2(10.0, 0.0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(2, new GeoPoint2(10.0, 10.0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(3, new GeoPoint2(20.0, 10.0), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(pl);
            CadDocument doc = CadDocument.From(db, "plremove.dxf");
            CadCommandSession session = Session(doc);

            // Constrain segment 0 ((0,0)-(10,0)) and segment 2 ((10,10)-(20,10)) horizontal.
            Run(session, "GCHORIZONTAL", "5,0");
            Run(session, "GCHORIZONTAL", "15,10");
            Assert.Equal(2, CadConstraints.Open(doc, doc.ModelSpace).Set.Geometric.Count);

            CadEditResult removed = CadGrips.RemoveVertex(doc, pl.Handle, 3);
            Assert.True(removed.Succeeded, removed.Message);
            Assert.Equal(3, ((DxfPolyline)doc.FindEntity(pl.Handle)).NumberOfVertices);

            // The orphaned constraint on removed segment 2 is gone, while segment 0's constraint is kept.
            CadGeoConstraint kept = Assert.Single(CadConstraints.Open(doc, doc.ModelSpace).Set.Geometric);
            Assert.Equal(CadGeoKind.Horizontal, kept.Kind);
            Assert.Equal(0, Assert.Single(kept.Refs).Segment);
        }

        // #62: PointOnCurve at circle center (fixed radius) and concentric Tangent circles (fixed radii) must solve.
        [Fact]
        public void Constraints_PointOnCircleAtCenter_AndConcentricTangentCircles_Solve()
        {
            var db1 = new DxfDatabase("AC1027");
            var c1 = new DxfCircle(new GeoPoint3(5.0, 5.0, 0.0), GeoVector3.ZAxis, 5.0);
            var l1 = new DxfLine(new GeoPoint3(5.0, 5.0, 0.0), new GeoPoint3(15.0, 5.0, 0.0));
            db1.ModelSpace.AppendEntity(c1);
            db1.ModelSpace.AppendEntity(l1);

            var set = new CadConstraintSet();
            set.Geometric.Add(
                new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef(c1.Handle, -1, CadPart.Center) })
                {
                    Place = new[] { 5.0, 5.0 },
                }
            );
            set.Dimensional.Add(
                new CadDimConstraint(CadDimKind.Radius, new[] { new CadRef(c1.Handle, -1, CadPart.Whole) }, "rad1")
            );
            set.Parameters.Add(new CadParameter("rad1", "5", 5.0, false));
            set.Geometric.Add(
                new CadGeoConstraint(
                    CadGeoKind.PointOnCurve,
                    new[] { new CadRef(l1.Handle, -1, CadPart.Start), new CadRef(c1.Handle, -1, CadPart.Whole) }
                )
            );
            var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
            {
                [c1.Handle] = CadConstraintShapes.Of(c1),
                [l1.Handle] = CadConstraintShapes.Of(l1),
            };
            CadSolveResult res1 = CadConstraintSolver.Solve(set, shapes, name => set.Parameter(name)?.Value, null);
            Assert.True(res1.Succeeded, "PointOnCurve at circle center should solve: " + res1.Message);

            // Concentric Tangent circles with fixed radii.
            var db2 = new DxfDatabase("AC1027");
            var ca = new DxfCircle(new GeoPoint3(5.0, 5.0, 0.0), GeoVector3.ZAxis, 3.0);
            var cb = new DxfCircle(new GeoPoint3(5.0, 5.0, 0.0), GeoVector3.ZAxis, 4.0);
            db2.ModelSpace.AppendEntity(ca);
            db2.ModelSpace.AppendEntity(cb);
            var set2 = new CadConstraintSet();
            set2.Geometric.Add(
                new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef(ca.Handle, -1, CadPart.Center) })
                {
                    Place = new[] { 5.0, 5.0 },
                }
            );
            set2.Dimensional.Add(
                new CadDimConstraint(CadDimKind.Radius, new[] { new CadRef(ca.Handle, -1, CadPart.Whole) }, "r1")
            );
            set2.Parameters.Add(new CadParameter("r1", "3", 3.0, false));
            set2.Dimensional.Add(
                new CadDimConstraint(CadDimKind.Radius, new[] { new CadRef(cb.Handle, -1, CadPart.Whole) }, "r2")
            );
            set2.Parameters.Add(new CadParameter("r2", "4", 4.0, false));
            set2.Geometric.Add(
                new CadGeoConstraint(
                    CadGeoKind.Tangent,
                    new[] { new CadRef(ca.Handle, -1, CadPart.Whole), new CadRef(cb.Handle, -1, CadPart.Whole) }
                )
                {
                    Side = 1,
                }
            );
            var shapes2 = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
            {
                [ca.Handle] = CadConstraintShapes.Of(ca),
                [cb.Handle] = CadConstraintShapes.Of(cb),
            };
            CadSolveResult res2 = CadConstraintSolver.Solve(set2, shapes2, name => set2.Parameter(name)?.Value, null);
            Assert.True(res2.Succeeded, "Concentric tangent circles with fixed radii should solve: " + res2.Message);
        }

        // #73: SetProperty must find the visible property when an earlier same-named property is hidden.
        [Fact]
        public void CadDynamicBlocks_SetProperty_FindsVisiblePropertyBehindHiddenSameName()
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "DUP_WIDTH", Origin = GeoPoint3.Origin };
            db.BlockTable.Add(block);
            var line1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var line2 = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0));
            block.AppendEntity(line1);
            block.AppendEntity(line2);

            DxfBlockLinearParameter hiddenParam = block.AddLinearParameter(
                "Width",
                null,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -10,
                null
            );
            block.AddStretchAction(
                hiddenParam,
                new GeoPoint2(90, -10),
                new GeoPoint2(110, 10),
                new DxfEntity[] { line1 }
            );
            DxfBlockLinearParameter visibleParam = block.AddLinearParameter(
                "Width",
                null,
                new GeoPoint3(0, 50, 0),
                new GeoPoint3(100, 50, 0),
                10,
                null
            );
            block.AddStretchAction(
                visibleParam,
                new GeoPoint2(90, 40),
                new GeoPoint2(110, 60),
                new DxfEntity[] { line2 }
            );

            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);

            // Hide the first "Width" parameter (ShowProperties = group 280 in AcDbBlockParameter) via Block Editor.
            CadDocument doc = CadDocument.From(DxfDatabase.Parse(db.ToText()), "dupwidth.dxf");
            Assert.True(doc.OpenBlockEditor("DUP_WIDTH").Succeeded);
            CadAuthoringElement firstParam = doc.BlockEditor.Elements.First(e =>
                string.Equals(e.Handle, hiddenParam.Handle, StringComparison.OrdinalIgnoreCase)
            );
            Assert.True(CadBlockAuthoring.SetProperty(doc, firstParam.Handle, "Show properties", "No").Succeeded);
            Assert.True(doc.CloseBlockEditor(true).Succeeded);

            // Confirm first "Width" is hidden and second is visible in CustomRows.
            var ins = (DxfBlockReference)doc.FindEntity(insert.Handle);
            DxfDynamicBlockReferenceProperty[] widths = ins
                .DynamicBlockReferencePropertyCollection.Where(p => p.PropertyName == "Width")
                .ToArray();
            Assert.Equal(2, widths.Length);
            Assert.False(widths[0].Show);
            Assert.True(widths[1].Show);
            List<CadPropertyRow> rows = CadDynamicBlocks.CustomRows(ins, a => a.ToString(CultureInfo.InvariantCulture));
            Assert.Contains(rows, r => r.Label == "Width");

            CadEditResult res = CadDynamicBlocks.SetProperty(doc, new[] { insert.Handle }, "Width", "250");
            Assert.True(res.Succeeded, res.Message);
            var insAfter = (DxfBlockReference)doc.FindEntity(insert.Handle);
            DxfDynamicBlockReferenceProperty visibleAfter = insAfter.DynamicBlockReferencePropertyCollection.First(p =>
                p.PropertyName == "Width" && p.Show && p.VisibleInCurrentVisibilityState
            );
            Assert.Equal(250.0, Convert.ToDouble(visibleAfter.Value, CultureInfo.InvariantCulture), 6);
        }

        // #89: Spline DxfMLeader (or EnableLanding=false) must not produce a ghost LandingEnd (End) grip.
        [Fact]
        public void CadGrips_SplineMLeaderOrNoLanding_HasNoGhostLandingEndGrip()
        {
            CadDocument doc = BlankWithMLeaderStyle();
            var mleader = new DxfMLeader
            {
                LeaderLineType = DxfLeaderType.SplineLeader,
                EnableLanding = true,
                EnableDogleg = true,
                DoglegLength = 8.0,
            };
            int leader = mleader.AddLeader();
            int line = mleader.AddLeaderLine(leader);
            mleader.AddFirstVertex(line, new GeoPoint3(0.0, 0.0, 0.0));
            mleader.AddLastVertex(line, new GeoPoint3(50.0, 50.0, 0.0));
            mleader.SetDogleg(leader, GeoVector3.XAxis);
            mleader.SetDoglegLength(leader, 8.0);
            mleader.MText = new DxfMText
            {
                Location = new GeoPoint3(60.0, 50.0, 0.0),
                TextHeight = 2.5,
                Contents = "NOTE",
            };
            doc.Database.ModelSpace.AppendEntity(mleader);

            IReadOnlyList<CadGrip> splineGrips = CadGrips.Of(mleader);
            Assert.DoesNotContain(splineGrips, g => g.Kind == CadGripKind.End);

            // Straight leader with EnableLanding = false must also have no End grip.
            mleader.LeaderLineType = DxfLeaderType.StraightLeader;
            mleader.EnableLanding = false;
            IReadOnlyList<CadGrip> noLandingGrips = CadGrips.Of(mleader);
            Assert.DoesNotContain(noLandingGrips, g => g.Kind == CadGripKind.End);
        }

        // #100: Erasing two dependent constrained lines together must not leave orphaned parameter d1.
        [Fact]
        public void Constraints_ErasingTwoDependentLinesTogether_RemovesBothParameters()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "LINE", "0,0", "10,0", Enter);
            Run(session, "LINE", "0,20", "20,20", Enter);
            List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
            string h1 = lines[0].Handle;
            string h2 = lines[1].Handle;

            Run(session, "DCALIGNED", "0,0", "10,0", "5,5", Enter);
            Run(session, "DCALIGNED", "0,20", "20,20", "10,25", "d2=d1*2");

            // Erase both lines in one ERASE command (L1 handle < L2 handle).
            Run(session, "ERASE", new[] { h1, h2 }, Enter);

            CadConstraintSet after = CadConstraintStore.Read(doc.Database, doc.ModelSpace.Block, doc.FindEntity, false);
            Assert.Empty(after.Parameters);
        }

        // #102: Malformed ACDBASSOC2DCONSTRAINTGROUP missing AcDbAssocAction marker must not throw ArgumentOutOfRangeException.
        [Fact]
        public void ConstraintStore_RemoveGroupMissingAcDbAssocActionMarker_DoesNotThrow()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", "0,0", "10,0", Enter);
            Run(session, "GCHORIZONTAL", P(5.0, 0.0));
            Assert.NotEmpty(CadConstraints.Open(doc, doc.ModelSpace).Set.Geometric);

            // Corrupt the ACDBASSOC2DCONSTRAINTGROUP in OBJECTS section by removing its AcDbAssocAction subclass marker.
            string dxf = doc.Database.ToText().Replace("\r\n", "\n");
            int objectsAt = dxf.IndexOf("\nOBJECTS\n", StringComparison.Ordinal);
            Assert.True(objectsAt > 0);
            int groupAt = dxf.IndexOf("\nACDBASSOC2DCONSTRAINTGROUP\n", objectsAt, StringComparison.Ordinal);
            Assert.True(groupAt > 0);
            int markerAt = dxf.IndexOf("\nAcDbAssocAction\n", groupAt, StringComparison.Ordinal);
            Assert.True(markerAt > 0);
            int lineStart = dxf.LastIndexOf('\n', markerAt - 1);
            string corrupted = dxf.Remove(lineStart, markerAt + "\nAcDbAssocAction".Length - lineStart);

            CadDocument doc2 = CadDocument.From(DxfDatabase.Parse(corrupted), "badgroup2.dxf");
            CadConstraintStore.Write(
                doc2.Database,
                doc2.ModelSpace.Block,
                new CadConstraintSet(),
                new Dictionary<string, CadShape>(),
                doc2.FindEntity
            );
        }
    }
}
