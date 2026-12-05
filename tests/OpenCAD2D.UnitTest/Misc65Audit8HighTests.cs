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
    /// <summary>Regression tests for audit8 HIGH findings in package misc65.</summary>
    public sealed class Misc65Audit8HighTests
    {
        private sealed class RefusingGate : ICadEditGate
        {
            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                reason = "blocked";
                return false;
            }
        }

        // Row 13: CadLayerEditor.Translate thaws VP-frozen layers inside the single LAYTRANS ApplyEdit.
        [Fact]
        public void Row13_TranslateThawsViewportFrozenLayerInSameUndoStep_AndHonorsEditGate()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "OLD-WALL", ColorIndex = 1 });
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "OLD-WALL" }
            );
            CadDocument document = CadDocument.From(db, "laytrans-vp.dxf");
            Assert.NotNull(
                CadLayouts.AddViewport(document, "Layout1", new[] { 0.0, 0.0, 100.0, 100.0 }, "1:1", null, null)
            );
            DxfViewport viewport = CadViewportLayerEditor.LayoutViewports(document).First();
            string vpHandle = viewport.Handle;
            Assert.True(
                CadViewportLayerEditor
                    .SetFrozen(document, new[] { vpHandle }, new[] { "OLD-WALL" }, true, "VPLAYER")
                    .Succeeded
            );
            Assert.True(
                Entity<DxfViewport>(document, vpHandle)
                    .IsLayerFrozenInViewport(document.Database.LayerTable["OLD-WALL"])
            );
            CadUndoStep stepBefore = document.NextUndo;

            var target = new CadTranslateLayer("WALL") { Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3) };
            var mappings = new[] { new CadLayerMapping("OLD-WALL", target) };
            var settings = new CadLayerTranslatorSettings();

            // When EditGate refuses LAYTRANS, the viewport must stay frozen and no extra undo step is committed.
            document.EditGate = new RefusingGate();
            CadEditResult blocked = CadLayerEditor.Translate(document, mappings, settings, null);
            Assert.True(blocked.Refused);
            Assert.Same(stepBefore, document.NextUndo);
            Assert.True(
                Entity<DxfViewport>(document, vpHandle)
                    .IsLayerFrozenInViewport(document.Database.LayerTable["OLD-WALL"])
            );

            // When allowed, LAYTRANS is one undo step and one Undo restores the viewport freeze.
            document.EditGate = null;
            CadEditResult result = CadLayerEditor.Translate(document, mappings, settings, null);
            Assert.True(result.Succeeded);
            Assert.Equal("LAYTRANS", document.NextUndo.Name);

            document.Undo();
            Assert.Same(stepBefore, document.NextUndo);
            Assert.True(
                Entity<DxfViewport>(document, vpHandle)
                    .IsLayerFrozenInViewport(document.Database.LayerTable["OLD-WALL"])
            );
        }

        // Row 16: CadGrips refuses failed writes without committing empty undo steps; LengthenLanding checks lock and role.
        [Fact]
        public void Row16_LengthenLanding_RefusesNegativeLockedAndContentGrip_WithoutEmptyUndoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "MLEADER", P(0, 100), P(20, 120), "NOTE");
            string handle = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;
            CadUndoStep stepBefore = document.NextUndo;

            // Negative landing length (dragging landing grip past the content end): refused, no empty undo step.
            CadEditResult negative = CadGrips.LengthenLanding(document, handle, 1, P(100, 120));
            Assert.True(negative.Refused);
            Assert.Same(stepBefore, document.NextUndo);

            // Content grip (index 3, Leader == -1): refused cleanly without throwing.
            CadEditResult onContent = CadGrips.LengthenLanding(document, handle, 3, P(10, 120));
            Assert.True(onContent.Refused);
            Assert.Same(stepBefore, document.NextUndo);

            // Locked layer: refused without modifying the multileader.
            document.Database.LayerTable["0"].IsLocked = true;
            CadEditResult locked = CadGrips.LengthenLanding(document, handle, 1, P(10, 120));
            Assert.True(locked.Refused);
            Assert.Same(stepBefore, document.NextUndo);
        }

        [Fact]
        public void Row16_SplineDragOntoAdjacentFitPointAndInvalidAddVertex_RefuseWithoutEmptyUndoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "SPLINE", P(0, 0), P(10, 10), Enter);
            string splineHandle = Assert.Single(All<DxfSpline>(document.ModelSpace)).Handle;
            Run(session, "PLINE", P(0, 0), P(10, 0), P(20, 0), Enter);
            string plineHandle = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            CadUndoStep stepBefore = document.NextUndo;

            CadEditResult badSpline = CadGrips.Drag(document, splineHandle, 0, P(10, 10));
            Assert.True(badSpline.Refused);
            Assert.Same(stepBefore, document.NextUndo);

            CadEditResult badAdd = CadGrips.AddVertex(document, plineHandle, 0, new GeoPoint2(double.NaN, 0));
            Assert.True(badAdd.Refused);
            Assert.Same(stepBefore, document.NextUndo);
        }

        // Row 17: CircleThrough at large world coordinates preserves precision.
        [Fact]
        public void Row17_CircleThroughAtLargeCoordinates_ComputesAccurateCenterAndRadius()
        {
            const double shift = 1e9;
            var a = new GeoPoint2(shift, shift);
            var b = new GeoPoint2(shift + 10.0, shift + 10.0);
            var c = new GeoPoint2(shift + 20.0, shift);

            Assert.True(CadGrips.CircleThrough(a, b, c, out GeoPoint2 center, out double radius));
            Assert.InRange(Math.Abs(center.X - (shift + 10.0)), 0.0, 1e-6);
            Assert.InRange(Math.Abs(center.Y - shift), 0.0, 1e-6);
            Assert.InRange(Math.Abs(radius - 10.0), 0.0, 1e-6);
        }

        // Row 19: LoadNfl returns syntax error instead of NullReferenceException on numeric -4 element.
        [Fact]
        public void Row19_LoadNfl_ReturnsSyntaxErrorForNumericOperatorElement()
        {
            var filter = new CadSelectionFilter();
            string bad =
                "Filter.nfl  --  Do not edit this file.\n"
                + ":ai_lisp|BAD\n"
                + "(-4 . 5)\n"
                + "(40 . 10.0)\n"
                + ":ai_str|BAD\n"
                + "Circle Radius\t\t>\t10.0000\n";

            string error = filter.LoadNfl(bad);
            Assert.Equal("Syntax error in Named Filter List file.  Delete filter.nfl.", error);
        }

        // Row 26: CadTableEditor.Wanted does not produce NaN when spanned rows have zero height.
        [Fact]
        public void Row26_WantedDistributesMergedNeedAcrossZeroHeightSpannedRows()
        {
            var heights = new[] { 10.0, 0.0, 0.0 };
            var needs = new List<KeyValuePair<DxfCellRange, double>>
            {
                new KeyValuePair<DxfCellRange, double>(new DxfCellRange(1, 0, 2, 0), 10.0),
            };

            double[] wanted = CadTableEditor.Wanted(heights, needs);

            Assert.Equal(10.0, wanted[0], 6);
            Assert.Equal(5.0, wanted[1], 6);
            Assert.Equal(5.0, wanted[2], 6);
        }

        // Row 29: Setting MText-only properties on a BlockContent or NoneContent multileader refuses cleanly without NRE.
        [Fact]
        public void Row29_PropertyEditorSetMTextPropertiesOnNonMTextMLeader_RefusesWithoutThrowing()
        {
            CadDocument document = BlankWithMLeaderStyle();
            var mleader = new DxfMLeader { ContentType = DxfContentType.NoneContent };
            document.Database.ModelSpace.AppendEntity(mleader);
            document = CadDocument.From(document.Database, "mleader-none.dxf");
            string handle = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;

            foreach (
                (string label, string value) in new[]
                {
                    ("Contents", "Note"),
                    ("Text style", "Standard"),
                    ("Rotation", "45"),
                    ("Defined width", "10"),
                }
            )
            {
                CadEditResult result = CadPropertyEditor.Set(document, new[] { handle }, label, value);
                Assert.True(result.Refused, label);
            }
        }

        // Row 39: Adding a child filter under a legacy ACAD_LAYERFILTERS parent promotes the parent instead of throwing NRE.
        [Fact]
        public void Row39_AddPropertyUnderLegacyLayerFilterParent_PromotesParentAndAddsChild()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(db, "legacy-parent.dxf");
            DxfLayerTable table = document.Database.LayerTable;
            table.CreateExtensionDictionary();
            table.ExtensionDictionary.SetAt("ACAD_LAYERFILTERS", new DxfDBDictionary());
            DxfDBDictionary old = (DxfDBDictionary)table.ExtensionDictionary.GetAt("ACAD_LAYERFILTERS");
            old.SetAt("Dim", new DxfXrecord());
            old.GetAt("Dim").XData = new[]
            {
                new DxfTypedValue(1001, "ACAD"),
                new DxfTypedValue(1000, "( NAME== \"*dim\" )"),
            };

            CadEditResult result = CadLayerFilters.AddProperty(document, new[] { "Dim" }, "Red", "COLOR==\"1\"");

            Assert.True(result.Succeeded, result.Message);
            CadLayerFilter dim = Assert.Single(CadLayerFilters.Read(document.Database));
            Assert.Equal("Dim", dim.Name);
            Assert.False(dim.IsLegacy);
            CadLayerFilter red = Assert.Single(dim.Children);
            Assert.Equal("Red", red.Name);
            Assert.Equal("COLOR==\"1\"", red.Expression);
        }
    }
}
