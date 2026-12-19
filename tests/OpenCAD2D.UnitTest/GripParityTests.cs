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
    /// Grip-editing parity with AutoCAD 2021 (audit60 rows H3, H4, M1, M3, M4, L2 and L4): simultaneous multi-grip stretch
    /// on one object, dragging grips of a Display Locked viewport, lengthening a line past its kept end, live STRETCH
    /// previews, clean Undo of Base point and Copy without dirtying DBMOD, the GRIP_* command names, and the grip-menu
    /// prompt options and hidden mode keywords.
    /// </summary>
    public sealed class GripParityTests
    {
        private static KeyValuePair<string, int> Grip(string handle, int index) =>
            new KeyValuePair<string, int>(handle, index);

        private static CadCommandSession GripEdit(CadDocument document, params KeyValuePair<string, int>[] hot)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Assert.True(session.StartGripEdit(hot));
            return session;
        }

        private static CadDocument SingleEntity(DxfEntity entity, out string handle)
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(entity);
            handle = entity.Handle;
            return CadDocument.From(database, "parity.dxf");
        }

        // --- H3: Several hot grips on one object stretched in one step ---

        [Fact]
        public void H3_CircleCenterAndQuadrantHot_InQuadrantFirstOrder_TranslatesAndKeepsRadius()
        {
            // Quadrant first, center second (as Shift+click center then click quadrant produces).
            CadDocument doc = SingleEntity(
                new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0),
                out string h
            );
            doc.Selection.Set(new[] { h });

            Run(GripEdit(doc, Grip(h, 1), Grip(h, 0)), P(15, 0));

            var circle = Entity<DxfCircle>(doc, h);
            Near(new GeoPoint3(10, 0, 0), circle.Center);
            Assert.Equal(5.0, circle.Radius, 9);

            // Dragging left by (-5, 0) previously hit center (0, 0) and was refused.
            doc = SingleEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0), out h);
            doc.Selection.Set(new[] { h });

            Run(GripEdit(doc, Grip(h, 1), Grip(h, 0)), P(0, 0));

            circle = Entity<DxfCircle>(doc, h);
            Near(new GeoPoint3(-5, 0, 0), circle.Center);
            Assert.Equal(5.0, circle.Radius, 9);
        }

        [Fact]
        public void H3_PolylineVertexAndSegmentMiddleHot_MovesEachVertexOnce()
        {
            var poly = new DxfPolyline();
            poly.AddVertexAt(0, P(0, 0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, P(10, 0), 0.0, 0.0, 0.0);
            CadDocument doc = SingleEntity(poly, out string h);
            doc.Selection.Set(new[] { h });

            // Vertex 0 (0, 0) and segment middle 2 (5, 0) both hot, stretched by (+10, 0).
            Run(GripEdit(doc, Grip(h, 0), Grip(h, 2)), P(10, 0));

            var moved = Entity<DxfPolyline>(doc, h);
            Near(P(10, 0), moved.GetPoint2dAt(0));
            Near(P(20, 0), moved.GetPoint2dAt(1));
        }

        [Fact]
        public void H3_ArcBothEndsHot_StretchesSimultaneouslyRegardlessOfOrder()
        {
            CadDocument docA = SingleEntity(
                new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI / 2.0),
                out string hA
            );
            docA.Selection.Set(new[] { hA });
            Run(GripEdit(docA, Grip(hA, 0), Grip(hA, 1)), P(20, 0));

            CadDocument docB = SingleEntity(
                new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI / 2.0),
                out string hB
            );
            docB.Selection.Set(new[] { hB });
            Run(GripEdit(docB, Grip(hB, 1), Grip(hB, 0)), P(10, 10));

            var arcA = Entity<DxfArc>(docA, hA);
            var arcB = Entity<DxfArc>(docB, hB);
            Near(arcA.Center, arcB.Center, 1E-6);
            Assert.Equal(arcA.Radius, arcB.Radius, 6);
            // Both moved endpoints (20, 0) and (10, 10) and kept midpoint (10/sqrt(2), 10/sqrt(2)) lie on the new arc.
            double r = arcA.Radius;
            GeoPoint2 c = P(arcA.Center.X, arcA.Center.Y);
            Assert.Equal(r, (P(20, 0) - c).Length, 6);
            Assert.Equal(r, (P(10, 10) - c).Length, 6);
            double mid = 10.0 / Math.Sqrt(2.0);
            Assert.Equal(r, (P(mid, mid) - c).Length, 6);
        }

        [Fact]
        public void H3_LineEndAndMiddleHot_TranslatesOnce()
        {
            CadDocument doc = SingleEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)), out string h);
            doc.Selection.Set(new[] { h });

            Run(GripEdit(doc, Grip(h, 0), Grip(h, 2)), P(10, 5));

            var line = Entity<DxfLine>(doc, h);
            Near(new GeoPoint3(10, 5, 0), line.StartPoint);
            Near(new GeoPoint3(20, 5, 0), line.EndPoint);
        }

        [Fact]
        public void H3_MTextTwoCornerGripsHot_MovesBothCornersInOrder()
        {
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 100, 0),
                Attachment = DxfAttachmentPoint.TopLeft,
                TextHeight = 2.5,
                Width = 40.0,
                Height = 20.0,
                Contents = "Sample MText",
            };
            CadDocument doc = SingleEntity(mtext, out string h);
            doc.Selection.Set(new[] { h });

            // TopLeft MText grips: 0=TL (0,100), 1=TR (40,100), 2=BL (0,80), 3=BR (40,80).
            // Stretch grips 1 and 2 together by (+10, -5): TR goes to (50, 95) and BL goes to (10, 75),
            // so Location moves to (10, 95) with Width 40 and Height 20 (both corners moved, not only grip 1).
            Run(GripEdit(doc, Grip(h, 1), Grip(h, 2)), P(50, 95));

            var moved = Entity<DxfMText>(doc, h);
            Near(new GeoPoint3(10, 95, 0), moved.Location, 1E-6);
            Assert.Equal(40.0, moved.Width, 6);
            Assert.Equal(20.0, moved.Height, 6);
        }

        // --- H4: Viewport grips when Display Locked ---

        [Fact]
        public void H4_LockedViewport_CornerGripResizesKeepingScale_AndCenterGripMoves()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            doc.CurrentSpace = doc.Spaces[1];
            Run(session, "MV", P(10, 10), P(50, 40));
            string h = All<DxfViewport>(doc.CurrentSpace).Last().Handle;
            DxfViewport vp = Entity<DxfViewport>(doc, h);
            vp.Locked = true;
            double scaleBefore = vp.Height / vp.ViewHeight;
            GeoPoint2 viewCenterBefore = vp.ViewCenter;

            // Corner 2 (50, 40) stretched to (70, 50), matching AutoCAD 2021 VP_LOCKED_STRETCH.
            Assert.True(doc.GripDrag(h, 2, P(70, 50)).Succeeded);
            vp = Entity<DxfViewport>(doc, h);
            Assert.True(vp.Locked);
            Near(new GeoPoint3(40, 30, 0), vp.CenterPoint);
            Assert.Equal(60.0, vp.Width, 9);
            Assert.Equal(40.0, vp.Height, 9);
            Assert.Equal(scaleBefore, vp.Height / vp.ViewHeight, 9);
            Near(
                P(viewCenterBefore.X + 10.0 / scaleBefore, viewCenterBefore.Y + 5.0 / scaleBefore),
                vp.ViewCenter,
                1E-6
            );

            // Center 4 (40, 30) moved to (60, 40), matching AutoCAD 2021 VP_LOCKED_MOVE.
            GeoPoint2 viewCenterAfterResize = vp.ViewCenter;
            Assert.True(doc.GripDrag(h, 4, P(60, 40)).Succeeded);
            vp = Entity<DxfViewport>(doc, h);
            Assert.True(vp.Locked);
            Near(new GeoPoint3(60, 40, 0), vp.CenterPoint);
            Assert.Equal(60.0, vp.Width, 9);
            Assert.Equal(40.0, vp.Height, 9);
            Near(viewCenterAfterResize, vp.ViewCenter, 1E-6);
        }

        // --- M1: LINE Lengthen past the far end ---

        [Fact]
        public void M1_LineLengthenPastFarEnd_FlipsDirection_AndExactFarEndStillRefused()
        {
            CadDocument doc = SingleEntity(
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(30, 50, 0)),
                out string h
            );

            Assert.True(CadGrips.Lengthen(doc, h, 1, P(-10, 50)).Succeeded);
            var line = Entity<DxfLine>(doc, h);
            Near(new GeoPoint3(0, 50, 0), line.StartPoint);
            Near(new GeoPoint3(-10, 50, 0), line.EndPoint);

            // Point coincident with the kept end (zero length) is still refused.
            Assert.False(CadGrips.Lengthen(doc, h, 1, P(0, 50)).Succeeded);
            line = Entity<DxfLine>(doc, h);
            Near(new GeoPoint3(-10, 50, 0), line.EndPoint);
        }

        // --- M3: STRETCH preview in GripEdit ---

        [Fact]
        public void M3_GripStretch_PreviewsDeformedGeometryForOrdinaryEntities_AndMultiGrips()
        {
            CadDocument doc = Plan();
            doc.Selection.Set(new[] { "A1", "A3", "A4", "A5" });

            // LINE end stretch preview
            CadCommandSession sLine = GripEdit(doc, Grip("A1", 1));
            Assert.NotNull(sLine.Prompt.Preview);
            IReadOnlyList<DisplayItem2> lineItems = sLine.Prompt.Preview.Items(P(100, 40));
            Assert.NotEmpty(lineItems);
            Assert.Contains(lineItems.OfType<DisplayPolyline2>(), p =>
            {
                IReadOnlyList<double> xy = p.Xy;
                for (int i = 0; i + 1 < xy.Count; i += 2)
                {
                    if (Math.Abs(xy[i] - 100.0) < 1E-6 && Math.Abs(xy[i + 1] - 40.0) < 1E-6)
                    {
                        return true;
                    }
                }

                return false;
            });
            Run(sLine, Esc);

            // CIRCLE quadrant stretch preview
            CadCommandSession sCircle = GripEdit(doc, Grip("A3", 1));
            Assert.NotNull(sCircle.Prompt.Preview);
            Assert.NotEmpty(sCircle.Prompt.Preview.Items(P(230, 0)));
            Run(sCircle, Esc);

            // ARC end stretch preview
            CadCommandSession sArc = GripEdit(doc, Grip("A4", 1));
            Assert.NotNull(sArc.Prompt.Preview);
            Assert.NotEmpty(sArc.Prompt.Preview.Items(P(300, 35)));
            Run(sArc, Esc);

            // LWPOLYLINE vertex stretch preview
            CadCommandSession sPoly = GripEdit(doc, Grip("A5", 1));
            Assert.NotNull(sPoly.Prompt.Preview);
            Assert.NotEmpty(sPoly.Prompt.Preview.Items(P(120, 110)));
            Run(sPoly, Esc);

            // Multi-entity hot grips preview both entities at once
            CadCommandSession sBoth = GripEdit(doc, Grip("A1", 1), Grip("A3", 0));
            Assert.NotNull(sBoth.Prompt.Preview);
            IReadOnlyList<DisplayItem2> bothItems = sBoth.Prompt.Preview.Items(P(110, 20));
            Assert.True(bothItems.Count >= 2);
            Run(sBoth, Esc);
        }

        [Fact]
        public void M3_StretchPreviewMatchesCommittedResult_ForLineArcWithBothEndsAndEllipse()
        {
            // 1. LINE stretched at grip 1
            CadDocument lineDoc = SingleEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                out string hLine
            );
            lineDoc.Selection.Set(new[] { hLine });
            CadCommandSession sLine = GripEdit(lineDoc, Grip(hLine, 1));
            List<string> linePreview = PreviewTests.Shapes(sLine.Prompt.Preview.Items(P(120, 35)));
            Assert.NotEmpty(linePreview);
            Run(sLine, P(120, 35));
            List<string> lineCommitted = PreviewTests.Shapes(lineDoc.GetDisplay(lineDoc.ModelSpace).Items);
            Assert.Equal(lineCommitted, linePreview);

            // 2. ARC with BOTH ends (0 and 1) hot stretched together
            CadDocument arcDoc = SingleEntity(
                new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI / 2.0),
                out string hArc
            );
            arcDoc.Selection.Set(new[] { hArc });
            CadCommandSession sArc = GripEdit(arcDoc, Grip(hArc, 0), Grip(hArc, 1));
            List<string> arcPreview = PreviewTests.Shapes(sArc.Prompt.Preview.Items(P(20, 0)));
            Assert.NotEmpty(arcPreview);
            Run(sArc, P(20, 0));
            List<string> arcCommitted = PreviewTests.Shapes(arcDoc.GetDisplay(arcDoc.ModelSpace).Items);
            Assert.Equal(arcCommitted, arcPreview);

            // 3. ELLIPSE stretched at its major axis quadrant grip (grip 1)
            CadDocument ellDoc = SingleEntity(
                new DxfEllipse(
                    new GeoPoint3(0, 0, 0),
                    new GeoVector3(0, 0, 1),
                    new GeoVector3(20, 0, 0),
                    0.5,
                    0.0,
                    2.0 * Math.PI
                ),
                out string hEll
            );
            ellDoc.Selection.Set(new[] { hEll });
            CadCommandSession sEll = GripEdit(ellDoc, Grip(hEll, 1));
            List<string> ellPreview = PreviewTests.Shapes(sEll.Prompt.Preview.Items(P(35, 0)));
            Assert.NotEmpty(ellPreview);
            Run(sEll, P(35, 0));
            List<string> ellCommitted = PreviewTests.Shapes(ellDoc.GetDisplay(ellDoc.ModelSpace).Items);
            Assert.Equal(ellCommitted, ellPreview);
        }

        // --- M4: Undo of Base point / Copy and clean BackTo ---

        [Fact]
        public void M4_UndoInGripEdit_RestoresBasePointAndCopy_AndRollingBackCopiesLeavesNoUndoStepOrDbmod()
        {
            CadDocument doc = Plan();
            doc.Selection.Set(new[] { "A3" });
            int circlesBefore = All<DxfCircle>(doc.ModelSpace).Count;

            CadCommandSession session = GripEdit(doc, Grip("A3", 0));
            Near(P(200, 0), session.Prompt.BasePoint.Value);

            // Change Base point, then Undo -> restores base point (200, 0).
            Run(session, "B", P(50, 50));
            Near(P(50, 50), session.Prompt.BasePoint.Value);
            Run(session, "U");
            Near(P(200, 0), session.Prompt.BasePoint.Value);

            // Turn Copy on, then Undo -> turns Copy back off.
            Run(session, "C");
            Assert.Equal("** STRETCH (multiple) **", session.History.Last());
            Run(session, "U");
            Assert.Equal("** STRETCH **", session.History.Last());

            // Turn Copy on, place a copy, Undo it, then eXit -> no undo step and DBMOD clean.
            Run(session, "C", P(240, 0));
            Assert.Equal(circlesBefore + 1, All<DxfCircle>(doc.ModelSpace).Count);
            Run(session, "U");
            Assert.Equal(circlesBefore, All<DxfCircle>(doc.ModelSpace).Count);
            Run(session, "X");

            Assert.False(session.IsRunning);
            Assert.False(doc.CanUndo);
            Assert.False(doc.IsModified);
        }

        // --- L2: GRIP_STRETCH, GRIP_MOVE, GRIP_ROTATE, GRIP_SCALE, GRIP_MIRROR ---

        [Fact]
        public void L2_GripModeCommands_AreRegisteredForGetcname_AndExitQuietlyWithoutHotGrips()
        {
            CadDocument doc = Plan();
            CadCommandSession session = Session(doc);

            string[] names = { "GRIP_STRETCH", "GRIP_MOVE", "GRIP_ROTATE", "GRIP_SCALE", "GRIP_MIRROR" };

            foreach (string name in names)
            {
                Assert.Equal("\"_" + name + "\"", LispEntityTests.Value(session, "(getcname \"" + name + "\")"));
                Assert.Equal("\"" + name + "\"", LispEntityTests.Value(session, "(getcname \"_" + name + "\")"));

                Run(session, "_." + name);
                Assert.False(session.IsRunning);
                UndoSteps.AssertNoEdit(doc);
            }
        }

        // --- L4: Grip-menu prompt options and hidden mode keywords ---

        [Fact]
        public void L4_ConvertToArcAndHatchMenuPrompts_KeepPlainTextAndAcceptHiddenOptionsAndModeKeywords()
        {
            // Convert to Arc: keeps AutoCAD 2021's plain prompt text and accepts Base point, Copy, Undo, eXit and MO as hidden keywords.
            CadDocument rect = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Polyline("0", "R1", true, 0, 0, 0, 100, 0, 0, 100, 50, 0, 0, 50, 0)
                ),
                "l4rect.dxf"
            );
            CadCommandSession sRect = Session(rect);
            sRect.Tolerance = Tolerance.Default;
            rect.Selection.Set(new[] { "R1" });

            Assert.True(sRect.StartGripAction("R1", 4, CadGripAction.ConvertToArc));
            Assert.Equal("Specify midpoint of arc segment:", sRect.PromptText);
            Run(sRect, "B", P(0, 0));
            Near(P(0, 0), sRect.Prompt.BasePoint.Value);
            Run(sRect, "U");
            Near(P(50, 0), sRect.Prompt.BasePoint.Value);
            Run(sRect, "C");
            Assert.Equal("** CONVERT TO ARC (multiple) **", sRect.History.Last());
            Run(sRect, "U");
            Assert.Equal("** CONVERT TO ARC **", sRect.History.Last());
            Run(sRect, "MO");
            Assert.Equal("** MOVE **", sRect.History.Last());
            Run(sRect, "X");
            Assert.False(sRect.IsRunning);

            // Convert to Arc with hidden eXit directly.
            Assert.True(sRect.StartGripAction("R1", 4, CadGripAction.ConvertToArc));
            Run(sRect, "X");
            Assert.False(sRect.IsRunning);
            Assert.False(rect.CanUndo);

            // Hatch Scale, Hatch Angle, Origin Point: keep AutoCAD 2021's plain prompt text and accept hidden options / MO.
            var db = new DxfDatabase("AC1027");
            GeoPoint3[] corners =
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(100, 60, 0),
                new GeoPoint3(0, 60, 0),
            };
            for (int i = 0; i < 4; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }

            CadDocument hDoc = CadDocument.From(db, "l4hatch.dxf");
            hDoc.HatchSettings = new CadHatchSettings
            {
                PatternName = "ANSI32",
                Scale = 2.0,
                Angle = 30.0,
            };
            CadCommandSession sHatch = Session(hDoc);
            sHatch.Tolerance = Tolerance.Default;
            Run(sHatch, "HATCH", P(5, 5), Enter);
            string hHandle = Assert.Single(hDoc.ModelSpace.Block.OfType<DxfHatch>()).Handle;
            hDoc.Selection.Set(new[] { hHandle });

            Assert.True(sHatch.StartGripAction(hHandle, 0, CadGripAction.HatchScale));
            Assert.Equal("Specify hatch scale:", sHatch.PromptText);
            Run(sHatch, "B", P(0, 0));
            Near(P(0, 0), sHatch.Prompt.BasePoint.Value);
            Run(sHatch, "U");
            Near(P(50, 30), sHatch.Prompt.BasePoint.Value);
            Run(sHatch, "C", "4");
            Assert.Equal(2, hDoc.ModelSpace.Block.OfType<DxfHatch>().Count(h => !h.IsErased));
            Run(sHatch, "U", "X");
            Assert.False(sHatch.IsRunning);
            Assert.Single(hDoc.ModelSpace.Block.OfType<DxfHatch>(), h => !h.IsErased);

            Assert.True(sHatch.StartGripAction(hHandle, 0, CadGripAction.HatchAngle));
            Assert.Equal("Specify hatch angle:", sHatch.PromptText);
            Run(sHatch, "MO");
            Assert.Equal("** MOVE **", sHatch.History.Last());
            Run(sHatch, "X");

            Assert.True(sHatch.StartGripAction(hHandle, 0, CadGripAction.HatchOrigin));
            Assert.Equal("Specify origin point:", sHatch.PromptText);
            Run(sHatch, "X");
            Assert.False(sHatch.IsRunning);
        }
    }
}
