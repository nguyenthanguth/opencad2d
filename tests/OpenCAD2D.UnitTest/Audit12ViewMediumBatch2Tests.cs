using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit12 MEDIUM findings 44-49.</summary>
    public sealed class Audit12ViewMediumBatch2Tests
    {
        // Row 44: PickIndex.Pick and Crossing must not independently match hidden geometry and empty clip space.
        [Fact]
        public void PickIndex_PickAndCrossing_RequireVisibleClippedGeometryToMeetQuery()
        {
            var style = new DisplayStyle(0xFFFFFF, 0.25, null);

            // Crossing: diagonal line (0,15)->(15,0) clipped to [0,10]^2 (visible part is (5,10)->(10,5), y >= 5).
            // Box [0,0,15,3] touches hidden segment (12,3)->(15,0) and empty clip [0,0,10,3], NOT visible part.
            var clip10 = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 10.0, 0.0, 10.0, 10.0, 0.0, 10.0 }, new double[4]),
                null
            );
            var list1 = new DisplayList2();
            list1.Add(
                new DisplayPolyline2(new[] { 0.0, 15.0, 15.0, 0.0 }, false, style, "DIAG", "0") { BlockClip = clip10 }
            );
            var idx1 = new PickIndex(list1);

            Assert.Empty(idx1.Crossing(new DisplayBox(0, 0, 15, 3)));
            Assert.Equal(new[] { "DIAG" }, idx1.Crossing(new DisplayBox(6, 6, 9, 9)));

            // Pick: polyline (0,0)->(10,0)->(10,10) clipped to [0,8]^2.
            // Pick at (9, 5) with tol 1.1 reaches clip edge x=8 (dist 1.0) and hidden segment x=10 (dist 1.0),
            // but visible part (0,0)->(8,0) is 5+ units away.
            var clip8 = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 8.0, 0.0, 8.0, 8.0, 0.0, 8.0 }, new double[4]),
                null
            );
            var list2 = new DisplayList2();
            list2.Add(
                new DisplayPolyline2(new[] { 0.0, 0.0, 10.0, 0.0, 10.0, 10.0 }, false, style, "POLY", "0")
                {
                    BlockClip = clip8,
                }
            );
            var idx2 = new PickIndex(list2);

            Assert.Empty(idx2.Pick(9.0, 5.0, 1.1));
            Assert.Equal(new[] { "POLY" }, idx2.Pick(4.0, 0.5, 1.0));
        }

        // Row 45: CadSelection.Set must filter out null handles.
        [Fact]
        public void CadSelection_Set_IgnoresNullHandles()
        {
            var selection = new CadSelection();
            selection.Set(new[] { "A1", null, "A2" });

            Assert.Equal(2, selection.Count);
            Assert.DoesNotContain(null, selection.Handles);
            Assert.True(selection.Contains("A1"));
            Assert.True(selection.Contains("A2"));
        }

        // Row 46: DxfArc Total angle must not produce NaN for Radius == 0 and must show 360 for a full sweep.
        [Fact]
        public void CadProperties_ArcTotalAngle_HandlesZeroRadiusAndFullSweep()
        {
            var db = new DxfDatabase("AC1027");
            var zeroRadius = new DxfArc
            {
                Center = new GeoPoint3(0, 0, 0),
                Radius = 0.0,
                StartAngle = 0.0,
                EndAngle = Math.PI / 2.0,
                Layer = "0",
            };
            db.ModelSpace.AppendEntity(zeroRadius);

            var fullSweep = new DxfArc
            {
                Center = new GeoPoint3(10, 0, 0),
                Radius = 5.0,
                StartAngle = 0.0,
                EndAngle = 0.0,
                Layer = "0",
            };
            db.ModelSpace.AppendEntity(fullSweep);

            CadDocument doc = CadDocument.From(db, "arcs.dxf");
            string zeroTotal = FindRow(
                CadProperties.Describe(doc, doc.ModelSpace, new[] { zeroRadius.Handle }),
                "Total angle"
            );
            string fullTotal = FindRow(
                CadProperties.Describe(doc, doc.ModelSpace, new[] { fullSweep.Handle }),
                "Total angle"
            );

            Assert.Equal("90", zeroTotal);
            Assert.Equal("360", fullTotal);
        }

        // Row 47: Dim scale linear (DIMLFAC) must accept negative non-zero values (valid for paper-space dims).
        [Fact]
        public void CadProperties_DimScaleLinear_AcceptsNegativeValuesAndRejectsZero()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfDimension dim = All<DxfDimension>(doc.ModelSpace).Single();

            CadEditResult neg = CadPropertyEditor.Set(doc, new[] { dim.Handle }, "Dim scale linear", "-25");
            Assert.True(neg.Succeeded, neg.Message);
            Assert.Equal(-25.0, Entity<DxfDimension>(doc, dim.Handle).Dimlfac, 9);

            CadEditResult zero = CadPropertyEditor.Set(doc, new[] { dim.Handle }, "Dim scale linear", "0");
            Assert.False(zero.Succeeded);
        }

        // Row 48: Angular dim Precision with Dimadec == -1 (stored via style/SetDimstyleData, while entity setter refuses -1
        // as AutoCAD 2021 .NET does and SETVAR DIMADEC -1 stays allowed) must use Dimdec, and ParsePrecision must reject "0.".
        [Fact]
        public void CadProperties_AngularPrecision_UsesDimdecWhenDimadecIsMinusOneAndRejectsTrailingDot()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 0), P(7, 4), Enter);
            DxfLine[] lines = All<DxfLine>(doc.ModelSpace).ToArray();
            Run(session, "DIMANGULAR", new[] { lines[0].Handle }, new[] { lines[1].Handle }, P(8, 2));
            DxfDimension ang = All<DxfDimension>(doc.ModelSpace).Single();
            CadEditResult edit = doc.ApplyEdit(
                "SET",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, ang.Handle, "Precision", null, null) },
                s =>
                {
                    var d = (DxfDimension)s.Document.FindEntity(ang.Handle);
                    Assert.Throws<ArgumentOutOfRangeException>(() => d.Dimadec = -1);
                    DxfDimStyleTableRecord stored = d.GetDimstyleData();
                    stored.Dimdec = 4;
                    stored.Dimadec = -1;
                    d.SetDimstyleData(stored);
                }
            );
            Assert.True(edit.Succeeded, edit.Message);
            Assert.Equal(-1, Entity<DxfDimension>(doc, ang.Handle).Dimadec);

            string shown = FindRow(CadProperties.Describe(doc, doc.ModelSpace, new[] { ang.Handle }), "Precision");
            Assert.Equal("0.0000", shown);

            // SETVAR path keeps DIMADEC -1 allowed (copies current DIMDEC, as AutoCAD 2021 does).
            Run(session, "SETVAR", "DIMDEC", "4");
            Run(session, "SETVAR", "DIMADEC", "-1");
            Assert.Equal(4, doc.Database.Dimadec);

            CadEditResult bad = CadPropertyEditor.Set(doc, new[] { ang.Handle }, "Precision", "0.");
            Assert.False(bad.Succeeded);
        }

        // Row 49: SharedGeneral and Merge compare DXF table names (Layer, Linetype) case-insensitively.
        [Fact]
        public void CadProperties_SharedGeneralAndDescribe_CompareLayerAndLinetypeCaseInsensitively()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Walls" });
            db.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASHED" });
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                Layer = "Walls",
                Linetype = "DASHED",
            };
            var l2 = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0))
            {
                Layer = "WALLS",
                Linetype = "Dashed",
            };
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            CadDocument doc = CadDocument.From(db, "case.dxf");
            string[] handles = { l1.Handle, l2.Handle };

            CadSharedGeneral shared = CadProperties.SharedGeneral(doc, handles);
            Assert.NotEqual(CadPropertyRow.VariesText, shared.Layer);
            Assert.NotEqual(CadPropertyRow.VariesText, shared.Linetype);

            CadSelectionInfo described = CadProperties.Describe(doc, doc.ModelSpace, handles);
            Assert.NotEqual(CadPropertyRow.VariesText, FindRow(described, "Layer"));
            Assert.NotEqual(CadPropertyRow.VariesText, FindRow(described, "Linetype"));
        }

        private static string FindRow(CadSelectionInfo set, string label) =>
            set.Groups.SelectMany(g => g.Rows).First(r => r.Label == label).Value;
    }
}
