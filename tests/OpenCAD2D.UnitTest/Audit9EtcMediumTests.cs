using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public class Audit9EtcMediumTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        private sealed class FuncGate : ICadEditGate
        {
            private readonly Func<CadEditRecord, string> _check;

            public FuncGate(Func<CadEditRecord, string> check) => _check = check;

            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                reason = _check(record);
                return reason == null;
            }
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tol;
            return Run(session, inputs);
        }

        private static string Var(CadCommandSession session, string name) =>
            session.Registry.FindVariable(name).GetValue(session);

        // #51: REGION spatial hash does not overflow long at large coordinates (1e15)
        [Fact]
        public void Region_AtLargeCoordinates_ExtractsLoopWithoutSpatialHashOverflow()
        {
            const double x0 = 1e15;
            var db = new DxfDatabase("AC1027");
            var lines = new[]
            {
                new DxfLine(new GeoPoint3(x0, 0, 0), new GeoPoint3(x0 + 100, 0, 0)),
                new DxfLine(new GeoPoint3(x0 + 100, 0, 0), new GeoPoint3(x0 + 100, 100, 0)),
                new DxfLine(new GeoPoint3(x0 + 100, 100, 0), new GeoPoint3(x0, 100, 0)),
                new DxfLine(new GeoPoint3(x0, 100, 0), new GeoPoint3(x0, 0, 0)),
            };

            foreach (DxfLine l in lines)
            {
                db.ModelSpace.AppendEntity(l);
            }

            CadDocument doc = CadDocument.From(db, "region-far.dxf");
            CadCommandSession session = Start(doc, "REGION", lines.Select(l => l.Handle).ToArray(), Enter);

            Assert.Contains("1 loop extracted.", session.History);
        }

        // #54: CHANGE on Text/Block shows rotation in UCS and measures height from the new moved anchor
        [Fact]
        public void Change_OnTextUnderRotatedUcsAndMoved_UsesUcsRotationDefaultAndNewAnchorForHeight()
        {
            var db = new DxfDatabase("AC1027");
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 5.0,
                Rotation = Math.PI / 6.0, // 30 deg WCS == 0 deg in UCS rotated 30 deg
                TextString = "Hello",
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db, "change-text-ucs.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;

            Run(session, "UCS", "Z", "30");
            Run(session, "CHANGE", new[] { text.Handle }, Enter, Enter, "100,0", Enter, "100,10");

            Assert.Equal("Specify new rotation angle <0>:", session.PromptText);
            Run(session, Enter, Enter);

            DxfDBText updated = doc.ModelSpace.Block.OfType<DxfDBText>().Single();
            Assert.Equal(10.0, updated.Height, 6);
        }

        // #55: ERASE does not overwrite OOPS buffer when EraseAll is refused by EditGate
        [Fact]
        public void Erase_WhenRefusedByEditGate_DoesNotOverwritePreviousOopsBuffer()
        {
            var db = new DxfDatabase("AC1027");
            var lineA = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var lineB = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            db.ModelSpace.AppendEntity(lineA);
            db.ModelSpace.AppendEntity(lineB);
            CadDocument doc = CadDocument.From(db, "erase-oops-gate.dxf");

            Start(doc, "ERASE", new[] { lineA.Handle }, Enter);
            Assert.Single(doc.ModelSpace.Block.OfType<DxfLine>());

            doc.EditGate = new FuncGate(r =>
                r.Kind == CadEditRecordKind.Erased && r.Handle == lineB.Handle ? "Blocked." : null
            );
            Start(doc, "ERASE", new[] { lineB.Handle }, Enter);
            doc.EditGate = CadEditGate.AllowAll;

            Start(doc, "OOPS");
            Assert.Equal(2, doc.ModelSpace.Block.OfType<DxfLine>().Count());
        }

        // #55 (N2): when ERASE succeeds but CaptureErased returns null,
        // the stale OOPS buffer from an earlier erase is cleared.
        [Fact]
        public void Erase_WhenCaptureFailsAndEraseSucceeds_ClearsStaleOopsBuffer()
        {
            var seed = new DxfDatabase("AC1027");
            var seedLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            seed.ModelSpace.AppendEntity(seedLine);
            string dxf = seed.ToText().Replace("\r\n", "\n");
            // Inject a VIEWPORT with id 69 = 1 into ModelSpace ENTITIES:
            // CopyToClipboard skips any viewport with Number == 1 (returning null),
            // while Erase() succeeds because it is not a layout sheet viewport.
            const string entitiesMarker = "\n  2\nENTITIES\n";
            int entStart = dxf.IndexOf(entitiesMarker, StringComparison.Ordinal);
            int entEnd = dxf.IndexOf("\n  0\nENDSEC\n", entStart, StringComparison.Ordinal);
            string vpText =
                "\n  0\nVIEWPORT\n  5\nF001\n100\nAcDbEntity\n  8\n0\n100\nAcDbViewport\n"
                + " 10\n50.0\n 20\n50.0\n 30\n0.0\n 40\n40.0\n 41\n30.0\n 68\n1\n 69\n1";
            dxf = dxf.Substring(0, entEnd) + vpText + dxf.Substring(entEnd);

            DxfDatabase db = DxfDatabase.Parse(dxf);
            DxfLine lineA = db.ModelSpace.OfType<DxfLine>().Single();
            DxfViewport uncapturable = db.ModelSpace.OfType<DxfViewport>().Single();
            Assert.Equal(1, uncapturable.Number);

            CadDocument doc = CadDocument.From(db, "erase-oops-clear.dxf");

            Start(doc, "ERASE", new[] { lineA.Handle }, Enter);
            Assert.DoesNotContain(doc.ModelSpace.Block.OfType<DxfLine>(), l => l.Handle == lineA.Handle);

            CadCommandSession eraseSecond = Start(doc, "ERASE", new[] { uncapturable.Handle }, Enter);
            Assert.True(uncapturable.IsErased, string.Join(" | ", eraseSecond.History));

            Start(doc, "OOPS");
            Assert.Empty(doc.ModelSpace.Block.OfType<DxfLine>());
        }

        // #56 (part 1): COPY Array makes all copies in one ApplyEdit call instead of count-1 calls
        [Fact]
        public void CopyArray_AppliesAllCopiesInSingleEditTransaction()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "copy-array-batch.dxf");
            int changedEvents = 0;
            doc.Changed += (s, e) =>
            {
                if (e.Kind == CadChangeKind.Edit)
                {
                    changedEvents++;
                }
            };

            Start(doc, "COPY", new[] { line.Handle }, Enter, P(0, 0), "Array", "20", P(10, 0), Enter);

            Assert.Equal(20, doc.ModelSpace.Block.OfType<DxfLine>().Count());
            Assert.Equal(1, changedEvents);
        }

        // #57: SCALE Reference rejects overflowing scale factor (+Infinity)
        [Fact]
        public void Scale_ReferenceWithOverflowingRatio_IsRefusedAndDoesNotCorruptEntity()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "scale-inf.dxf");

            CadCommandSession session = Start(
                doc,
                "SCALE",
                new[] { line.Handle },
                Enter,
                P(0, 0),
                "Reference",
                "1e-10",
                "1" + new string('0', 305),
                "2"
            );

            Assert.Contains("Value must be positive and nonzero.", session.History);
            DxfLine after = doc.ModelSpace.Block.OfType<DxfLine>().Single();
            Assert.False(double.IsInfinity(after.EndPoint.X));
            Assert.False(double.IsNaN(after.EndPoint.X));
        }

        // #65: -GROUP Order prevents int overflow in from + many and rejects empty group cleanly
        [Fact]
        public void GroupOrder_WithIntOverflowMany_IsRejectedWithoutException()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0));
            var l3 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            db.ModelSpace.AppendEntity(l3);
            CadDocument doc = CadDocument.From(db, "group-order.dxf");

            Start(doc, "-GROUP", "Create", "G1", Enter, new[] { l1.Handle, l2.Handle, l3.Handle }, Enter);
            CadCommandSession session = Start(doc, "-GROUP", "Order", "G1", "1", "1", "2147483647");

            Assert.Contains("Requires a value of 1 to 2.", session.History);
            Assert.DoesNotContain(session.History, l => l.Contains("failed"));
        }

        [Fact]
        public void GroupOrder_OnEmptyGroup_DoesNotPromptZeroToMinusOne()
        {
            var db = new DxfDatabase("AC1027");
            var group = new DxfGroup("Empty", true);
            db.GroupDictionary.SetAt("EMPTY", group);
            CadDocument doc = CadDocument.From(db, "group-empty.dxf");

            CadCommandSession session = Start(doc, "-GROUP", "Order", "EMPTY");

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, l => l.Contains("(0--1)"));
        }

        // #66: GripStretch in Copy mode removes duplicate if GripDrag fails
        [Fact]
        public void GripStretch_CopyMode_WhenDragFails_DoesNotLeaveDuplicateEntity()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 10.0);
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "grip-copy-fail.dxf");
            doc.Selection.Set(new[] { circle.Handle });

            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(circle.Handle, 1) }));
            Run(session, "Copy", P(0, 0), Enter);

            Assert.Single(doc.ModelSpace.Block.OfType<DxfCircle>());
        }

        // #90: -LAYER Ltype ? lists loaded linetypes instead of reporting Linetype "?" not found
        [Fact]
        public void Layer_LtypeQuestionMark_ListsLoadedLinetypes()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "layer-lt-list.dxf");

            CadCommandSession session = Start(doc, "-LAYER", "Ltype", "?", Enter, Enter);

            Assert.Contains("Loaded linetypes:", session.History);
            Assert.DoesNotContain(session.History, l => l.Contains("not found"));
        }

        // #91: -OBJECTSCALE ? lists scales and re-prompts option instead of silently switching to Add
        [Fact]
        public void ObjectScale_QuestionMark_ListsScalesAndRePromptsOption()
        {
            var db = new DxfDatabase("AC1027");
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 5.0,
                TextString = "Anno",
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db, "objscale-q.dxf");
            CadPropertyEditor.Set(doc, new[] { text.Handle }, "Annotative", "Yes");

            CadCommandSession session = Start(doc, "-OBJECTSCALE", new[] { text.Handle }, Enter, "?");

            Assert.Equal("Enter an option [Add/Delete/?] <Add>:", session.PromptText);
            Assert.Contains(session.History, l => l.Contains("1:1"));
        }

        // #92: AREA Add/Subtract updates the AREA system variable to the cumulative sum
        [Fact]
        public void Area_AddAndSubtract_UpdatesAreaSystemVariableToTotal()
        {
            var db = new DxfDatabase("AC1027");
            var rect = new DxfPolyline { Closed = true };
            rect.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            rect.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            rect.AddVertexAt(2, new GeoPoint2(100, 50), 0, 0, 0);
            rect.AddVertexAt(3, new GeoPoint2(0, 50), 0, 0, 0);
            db.ModelSpace.AppendEntity(rect);
            var circle = new DxfCircle(new GeoPoint3(50, 25, 0), new GeoVector3(0, 0, 1), 10.0);
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "area-total.dxf");

            CadCommandSession session = Start(
                doc,
                "AREA",
                "Add area",
                "Object",
                new[] { rect.Handle },
                Enter,
                "Subtract area",
                "Object",
                new[] { circle.Handle },
                Enter,
                Enter
            );

            double expected = 5000.0 - Math.PI * 100.0;
            Assert.Equal(expected, double.Parse(Var(session, "AREA"), CultureInfo.InvariantCulture), 4);
        }

        // #93: AREA Object and LIST on an open polyline close the chord to compute area
        [Fact]
        public void AreaAndList_OnOpenPolyline_ComputeClosedChordArea()
        {
            var db = new DxfDatabase("AC1027");
            var pl = new DxfPolyline { Closed = false };
            pl.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            pl.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            pl.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            db.ModelSpace.AppendEntity(pl);
            CadDocument doc = CadDocument.From(db, "area-open-pline.dxf");

            CadCommandSession areaSession = Start(doc, "AREA", "Object", new[] { pl.Handle });
            Assert.Contains("Area = 50.0000, Length = 20.0000", areaSession.History);

            CadCommandSession listSession = Start(doc, "LIST", new[] { pl.Handle }, Enter);
            Assert.Contains(listSession.History, l => l.Contains("area   50.0000"));
        }

        // #93 (B2): AREA Object refuses circular arcs (as AutoCAD 2021 does) and keeps chord area on elliptical arcs
        [Fact]
        public void AreaObject_OnCircularArc_RefusesAsHavingNoArea_AndDoesNotAddToTotal()
        {
            var db = new DxfDatabase("AC1027");
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI);
            db.ModelSpace.AppendEntity(arc);
            CadDocument doc = CadDocument.From(db, "area-arc.dxf");

            CadCommandSession plain = Start(doc, "AREA", "Object", new[] { arc.Handle });
            Assert.Contains("Selected object does not have an area", plain.History);

            CadCommandSession add = Start(doc, "AREA", "Add area", "Object", new[] { arc.Handle }, Enter, Enter);
            Assert.Contains("Selected object does not have an area", add.History);
            Assert.Equal(0.0, double.Parse(Var(add, "AREA"), CultureInfo.InvariantCulture), 6);
        }

        [Fact]
        public void AreaObject_OnEllipticalArc_ReportsChordArea()
        {
            var db = new DxfDatabase("AC1027");
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 0, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(20, 0, 0),
                0.5,
                0.0,
                Math.PI
            );
            db.ModelSpace.AppendEntity(ellipse);
            CadDocument doc = CadDocument.From(db, "area-elliptical-arc.dxf");

            CadCommandSession session = Start(doc, "AREA", "Object", new[] { ellipse.Handle });
            Assert.Contains(session.History, l => l.StartsWith("Area = 314.1593, Length = ", StringComparison.Ordinal));
        }

        // #94: LIST on DxfRegion reports bounding box in current UCS
        [Fact]
        public void List_OnRegionUnderShiftedUcs_ReportsBoundingBoxInUcs()
        {
            var db = new DxfDatabase("AC1027");
            var box = new DxfPolyline { Closed = true };
            box.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            box.AddVertexAt(1, new GeoPoint2(40, 0), 0, 0, 0);
            box.AddVertexAt(2, new GeoPoint2(40, 30), 0, 0, 0);
            box.AddVertexAt(3, new GeoPoint2(0, 30), 0, 0, 0);
            var region = DxfUnknownEntity.CreateRegion(DxfRegionShape.Create(new DxfCurve[] { box }, null, Tol), db);
            db.ModelSpace.AppendEntity(region);
            CadDocument doc = CadDocument.From(db, "list-region-ucs.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;

            Run(session, "UCS", "100,0", Enter);
            Run(session, "LIST", new[] { region.Handle }, Enter);

            Assert.Contains(session.History, l => l.Contains("Lower Bound X = -100.0000"));
            Assert.Contains(session.History, l => l.Contains("Upper Bound X = -60.0000"));
        }

        // #95: TIME with SAVETIME = 0 reports <disabled> instead of 10 minutes
        [Fact]
        public void Time_WhenSaveTimeIsZero_ReportsDisabled()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "time-savetime0.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;
            session.Registry.AddVariable(CadSystemVariable.ReadOnly("SAVETIME", CadVariableKind.Integer, s => "0"));

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "TIME", Enter);

            Assert.Contains(session.History, l => l.Contains("Next automatic save in:") && l.Contains("<disabled>"));
        }

        // #97: AUTOCONSTRAIN JoinOf does not treat an open polyline's last-to-first ends as joined
        [Fact]
        public void AutoConstrain_OnOpenPolylineWithCloseEnds_CreatesCoincidentConstraint()
        {
            var db = new DxfDatabase("AC1027");
            var pl = new DxfPolyline { Closed = false };
            pl.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            pl.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            pl.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            pl.AddVertexAt(3, new GeoPoint2(0.05, 0.05), 0, 0, 0);
            db.ModelSpace.AppendEntity(pl);
            CadDocument doc = CadDocument.From(db, "autoconstrain-open.dxf");

            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;
            session.Constraints.AutoDistance = 0.2;
            Run(session, "AUTOCONSTRAIN", new[] { pl.Handle }, Enter);

            CadConstraintSet set = CadConstraintStore.Read(doc.Database, doc.ModelSpace.Block, doc.FindEntity);
            Assert.Contains(set.Geometric, g => g.Kind == CadGeoKind.Coincident);
        }

        // #98: AUTOCONSTRAIN does not claim applied or leak constraint bars when EditGate refuses
        [Fact]
        public void AutoConstrain_WhenEditGateRefuses_DoesNotLeakBarsOrClaimApplied()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0.01, 0));
            db.ModelSpace.AppendEntity(l1);
            CadDocument doc = CadDocument.From(db, "autoconstrain-gate.dxf");
            doc.EditGate = new FuncGate(r => "Blocked.");

            CadCommandSession session = Start(doc, "AUTOCONSTRAIN", new[] { l1.Handle }, Enter);

            Assert.DoesNotContain(session.History, l => l.Contains("1 constraint(s) applied."));
            Assert.Contains("Blocked.", session.History);
        }

        // #101: COPYTOLAYER rolls back created copies/layer when setting layer is refused by EditGate
        [Fact]
        public void CopyToLayer_WhenPropertySetRefused_RollsBackCopies()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "DEST" });
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "copytolayer-rollback.dxf");
            doc.EditGate = new FuncGate(r =>
                r.Kind == CadEditRecordKind.PropertyChanged && r.Property == "Layer" ? "Blocked." : null
            );

            Start(doc, "COPYTOLAYER", new[] { line.Handle }, Enter, "DEST");

            Assert.Single(doc.ModelSpace.Block.OfType<DxfLine>());
        }

        // #101 (part 2): LAYDEL rolls back viewport thaw if DeleteWithObjects is refused by EditGate
        [Fact]
        public void LayDel_WhenDeleteRefused_RollsBackViewportThaw()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            var onA = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "A" };
            db.ModelSpace.AppendEntity(onA);
            CadDocument doc = CadDocument.From(db, "laydel-rollback.dxf");
            CadCommandSession setup = Session(doc);
            doc.CurrentSpace = doc.Spaces[1];
            Run(setup, "MV", P(10, 10), P(210, 110));
            DxfViewport vp = All<DxfViewport>(doc.CurrentSpace).Last();
            vp.FreezeLayersInViewport(new[] { doc.Database.LayerTable["A"] });
            doc = CadDocument.From(doc.Database, "laydel-rollback.dxf");

            doc.EditGate = new FuncGate(r =>
                r.Kind == CadEditRecordKind.Erased && r.Handle == onA.Handle ? "Blocked." : null
            );

            Start(doc, "LAYDEL", "Name", "A", Enter, "Yes");

            DxfViewport afterVp = All<DxfViewport>(doc.Spaces[1]).Last();
            Assert.Contains(afterVp.GetFrozenLayers(), l => l.Name == "A");
        }

        // #103: MEASUREGEOM Angle accepts a DxfCircle and asks for second angle endpoint
        [Fact]
        public void MeasureGeomAngle_OnCircle_PromptsSecondEndpointAndReportsAngle()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 10.0);
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "mg-angle-circle.dxf");

            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;
            Run(session, "MEASUREGEOM", "Angle", P(10, 0));
            Assert.Equal("Specify second angle endpoint:", session.PromptText);
            Run(session, P(0, 10), "eXit");

            Assert.Contains("Angle = 90°", session.History);
        }

        // #104 (B1/B2): LIMMIN, LIMMAX and LIMCHECK in a layout agree with LIMITS ($PLIMMIN/$PLIMMAX + $LIMCHECK)
        // and refuse writes across SETVAR, typed variable name, System Variables window (SetFromText), and LISP setvar.
        [Fact]
        public void LimitsVariables_InLayout_AgreeWithLimitsAndRefuseWrite()
        {
            var db = new DxfDatabase("AC1027");
            db.Limmin = new GeoPoint2(1, 2);
            db.Limmax = new GeoPoint2(500, 400);
            db.Limcheck = false;
            db.Plimcheck = false;
            CadDocument doc = CadDocument.From(db, "paper-limits.dxf");
            CadSpace layout1 = doc.Spaces[1];
            doc.ShowSpace(layout1);

            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;

            Assert.True(CadLimits.Of(doc, out GeoPoint2 expectedMinPt, out GeoPoint2 expectedMaxPt));
            Assert.Equal(new GeoPoint2(-0.25, -0.25), expectedMinPt);
            string expectedMin =
                expectedMinPt.X.ToString("F4", CultureInfo.InvariantCulture)
                + ","
                + expectedMinPt.Y.ToString("F4", CultureInfo.InvariantCulture);
            string expectedMax =
                expectedMaxPt.X.ToString("F4", CultureInfo.InvariantCulture)
                + ","
                + expectedMaxPt.Y.ToString("F4", CultureInfo.InvariantCulture);

            // LIMMIN/LIMMAX match CadLimits.Of (-0.2500,-0.2500 on Letter Layout1) and what LIMITS prompts.
            Assert.Equal("-0.2500,-0.2500", Var(session, "LIMMIN"));
            Assert.Equal(expectedMax, Var(session, "LIMMAX"));
            Run(session, "LIMITS");
            Assert.Contains("<" + expectedMin + ">:", session.PromptText);

            // LIMITS ON turns on the same flag LIMCHECK reads.
            Run(session, "ON");
            Assert.Equal("1", Var(session, "LIMCHECK"));
            Assert.True(doc.Database.Limcheck);

            // Writing LIMMAX / LIMMIN in a layout is refused across SETVAR, typed name, SetFromText, and LISP setvar,
            // and leaves both layout and Model space limits untouched.
            Run(session, "SETVAR", "LIMMAX");
            Assert.Contains("LIMMAX = " + expectedMax + " (read only)", session.History);
            Assert.Contains("Cannot set LIMMAX when paper margins or background are displayed.", session.History);

            Run(session, "LIMMIN");
            Assert.Contains("LIMMIN = " + expectedMin + " (read only)", session.History);
            Assert.Contains("Cannot set LIMMIN when paper margins or background are displayed.", session.History);

            Assert.Equal(
                "Cannot set LIMMAX when paper margins or background are displayed.",
                session.Registry.FindVariable("LIMMAX").SetFromText(session, "100,80")
            );
            Assert.Equal(
                "Cannot set LIMMIN when paper margins or background are displayed.",
                session.Registry.FindVariable("LIMMIN").SetFromText(session, "1,2")
            );

            Assert.False(session.Registry.FindVariable("LIMMAX").SetFromLisp(session, new[] { 100.0, 80.0 }));
            Assert.False(session.Registry.FindVariable("LIMMIN").SetFromLisp(session, new[] { 1.0, 2.0 }));

            Assert.Equal(expectedMin, Var(session, "LIMMIN"));
            Assert.Equal(expectedMax, Var(session, "LIMMAX"));
            Assert.Equal(new GeoPoint2(1, 2), doc.Database.Limmin);
            Assert.Equal(new GeoPoint2(500, 400), doc.Database.Limmax);
        }

        // #105 (part 2): CANNOSCALE matches case-insensitively and stores canonical scale name
        [Fact]
        public void CannoScale_MatchesCaseInsensitivelyAndStoresCanonicalName()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "cannoscale-case.dxf");

            CadCommandSession session = Start(doc, "-SCALELISTEDIT", "Add", "Custom", "1:2", "Exit");
            Run(session, "SETVAR", "CANNOSCALE", "custom");

            Assert.Equal("Custom", doc.Database.Cannoscale);
        }

        // #106: CompareRegAppNames with lone surrogate in APPID name does not throw ArgumentException
        [Fact]
        public void CompareRegAppNames_WithLoneSurrogateInAppId_DoesNotThrow()
        {
            int order = CadCommands.CompareRegAppNames("BAD\uD800APP", "GOODAPP");
            Assert.NotEqual(0, order);
        }

        // #107: ImportLayerStates (invalid file) and RemoveHyperlinks (non-matching index) do not mark modified / empty undo
        [Fact]
        public void ImportLayerStates_InvalidFile_LeavesAStepOfNoEditsAndDoesNotMarkModified()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "las-invalid.dxf");
            string tmp = Path.Combine(Path.GetTempPath(), "not-a-las-" + Guid.NewGuid().ToString("N") + ".las");
            File.WriteAllText(tmp, "not a layer states file");
            try
            {
                CadCommandSession session = Start(doc, "-LAYER", "stAte", "Import", tmp, Enter, Enter);
                Assert.Contains(session.History, l => l.Contains("is not a layer states file"));
                UndoSteps.AssertNoEdit(doc);
                Assert.False(doc.IsModified);
            }
            finally
            {
                if (File.Exists(tmp))
                {
                    File.Delete(tmp);
                }
            }
        }

        [Fact]
        public void RemoveHyperlinks_WithNonMatchingIndex_LeavesAStepOfNoEditsAndDoesNotMarkModified()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            line.Hyperlinks.Add(new DxfHyperLink { Name = "https://example.com/1" });
            line.Hyperlinks.Add(new DxfHyperLink { Name = "https://example.com/2" });
            CadDocument doc = CadDocument.From(db, "hyperlink-remove-none.dxf");

            Start(doc, "-HYPERLINK", "Remove", new[] { line.Handle }, Enter, "99");

            UndoSteps.AssertNoEdit(doc);
            Assert.False(doc.IsModified);
        }

        // #108: RemoveLayout when a layout has null BlockTableRecord does not throw NullReferenceException
        [Fact]
        public void RemoveLayout_WhenBlockTableRecordIsNull_DoesNotThrow()
        {
            var raw = new DxfDatabase("AC1027");
            DxfLayout layout1 = raw.Layouts.First(l =>
                !string.Equals(l.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)
            );
            string blockHandle = layout1.BlockTableRecord.Handle;
            string dxf = raw.ToText().Replace("\r\n", "\n");
            // Break the layout's 330 pointer to its block table record so BlockTableRecord resolves to null.
            dxf = dxf.Replace("330\n" + blockHandle + "\n", "330\nFFFF9\n");
            DxfDatabase db = DxfDatabase.Parse(dxf);
            DxfLayout broken = db.Layouts.First(l =>
                !string.Equals(l.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)
            );
            Assert.Null(broken.BlockTableRecord);

            CadCommands.RemoveLayout(db, broken, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

            Assert.DoesNotContain(db.Layouts, l => ReferenceEquals(l, broken));
        }

        // #109: VPCLIP refuses the sheet viewport (Number == 1)
        [Fact]
        public void VpClip_RefusesSheetViewportNumberOne()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "vpclip-sheet.dxf");
            CadCommandSession setup = Session(doc);
            doc.CurrentSpace = doc.Spaces[1];
            Run(setup, "MV", P(10, 10), P(210, 110));
            DxfViewport sheetVp = All<DxfViewport>(doc.CurrentSpace).First(v => v.Number == 1);

            CadCommandSession session = Start(doc, "VPCLIP", new[] { sheetVp.Handle });

            Assert.Contains("Object selected was not a viewport.", session.History);
            Assert.Equal("Select viewport to clip:", session.PromptText);
        }
    }
}
