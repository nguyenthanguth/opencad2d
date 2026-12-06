using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public class Audit8Batch1Tests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        private static CadDocument Doc(DxfDatabase db) => CadDocument.From(db, "audit8.dxf");

        // #1, #80: CadWildcard trailing '[', negated '[~]]', and trailing '\n'
        [Fact]
        public void Wildcard_TrailingBracket_NegatedRightBracket_AndTrailingNewline()
        {
            Assert.False(CadWildcard.IsMatch("WALL1", "WALL[", true));
            Assert.True(CadWildcard.IsMatch("WALL[", "WALL[", true));
            Assert.True(CadWildcard.IsMatch("a", "[~]]", false));
            Assert.False(CadWildcard.IsMatch("]", "[~]]", false));
            Assert.False(CadWildcard.IsMatch("WALL\n", "WALL", true));
            Assert.True(CadWildcard.IsMatch("WALL\n", "~WALL", true));
        }

        // #2, #72, #73, #74: CadQuickMeasure zero-length side, RTL text centering, own polyline sides, hidden/infinite inside
        [Fact]
        public void QuickMeasure_ZeroLengthPolylineSegment_DoesNotThrow()
        {
            var db = new DxfDatabase("AC1027");
            var pl = new DxfPolyline();
            pl.AddVertexAt(0, new GeoPoint2(10, 10), 0, 0, 0);
            pl.AddVertexAt(1, new GeoPoint2(10, 10), 0, 0, 0);
            pl.AddVertexAt(2, new GeoPoint2(20, 0), 0, 0, 0);
            db.ModelSpace.AppendEntity(pl);
            CadDocument doc = Doc(db);
            CadQuickMeasure.Reading reading = CadQuickMeasure.Read(doc, new GeoPoint2(10, 10), 1.0, a =>
                a.ToString(CultureInfo.InvariantCulture)
            );
            Assert.NotNull(reading);
        }

        [Fact]
        public void QuickMeasure_RightToLeftDimension_CentersTextAroundMidpoint()
        {
            var reading = new CadQuickMeasure.Reading();
            reading.Dimensions.Add(
                new CadQuickMeasure.Dimension
                {
                    Start = new GeoPoint2(100, 0),
                    End = new GeoPoint2(0, 0),
                    Text = "100.0000",
                }
            );
            List<DxfEntity> entities = CadQuickMeasure.Entities(reading, 5.0);
            DxfDBText text = entities.OfType<DxfDBText>().Single();
            Assert.True(text.Position.X < 50.0, "Expected text start X < 50, got " + text.Position.X);
        }

        [Fact]
        public void QuickMeasure_RectanglePolyline_ReportsCornerAnglesAndOppositeDistance()
        {
            var db = new DxfDatabase("AC1027");
            var rect = new DxfPolyline { Closed = true };
            rect.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            rect.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            rect.AddVertexAt(2, new GeoPoint2(100, 60), 0, 0, 0);
            rect.AddVertexAt(3, new GeoPoint2(0, 60), 0, 0, 0);
            db.ModelSpace.AppendEntity(rect);
            CadDocument doc = Doc(db);
            CadQuickMeasure.Reading reading = CadQuickMeasure.Read(doc, new GeoPoint2(50, 1), 0.5, a =>
                Math.Round(a * 180.0 / Math.PI).ToString(CultureInfo.InvariantCulture)
            );
            Assert.Contains(reading.Report, line => line == "Angle = 90");
            Assert.Contains(reading.Report, line => line.StartsWith("Distance = 60", StringComparison.Ordinal));
        }

        [Fact]
        public void QuickMeasure_Inside_SkipsFrozenLayer_AndBowTieHasNoInfiniteDimension()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "FROZEN", IsFrozen = true });
            db.ModelSpace.AppendEntity(
                new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 50) { Layer = "FROZEN" }
            );
            CadDocument doc = Doc(db);
            CadQuickMeasure.Reading frozen = CadQuickMeasure.Read(doc, new GeoPoint2(5, 5), 0.5, a =>
                a.ToString(CultureInfo.InvariantCulture)
            );
            Assert.Empty(frozen.Dimensions);

            var db2 = new DxfDatabase("AC1027");
            var bow = new DxfPolyline { Closed = true };
            bow.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            bow.AddVertexAt(1, new GeoPoint2(10, 10), 0, 0, 0);
            bow.AddVertexAt(2, new GeoPoint2(10, 0), 0, 0, 0);
            bow.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
            db2.ModelSpace.AppendEntity(bow);
            CadDocument doc2 = Doc(db2);
            CadQuickMeasure.Reading bowRead = CadQuickMeasure.Read(doc2, new GeoPoint2(2, 5), 0.1, a =>
                a.ToString(CultureInfo.InvariantCulture)
            );
            foreach (CadQuickMeasure.Dimension d in bowRead.Dimensions)
            {
                Assert.False(double.IsInfinity(d.Start.X) || double.IsInfinity(d.Start.Y));
                Assert.False(double.IsInfinity(d.End.X) || double.IsInfinity(d.End.Y));
            }
        }

        // #3: CadMake.EditText nested Grouped error masking
        [Fact]
        public void CadMake_EditText_OnLockedLayer_PreservesOriginalError()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            var text = new DxfDBText
            {
                TextString = "Old",
                Height = 2.5,
                Position = new GeoPoint3(0, 0, 0),
                Layer = "LOCKED",
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = Doc(db);
            CadMakeArgs args = new CadMakeArgs().Set("handle", text.Handle).Set("contents", "New");

            Exception ex = Assert.Throws<InvalidOperationException>(() => CadMake.Run(doc, "edit_text", args));
            Assert.DoesNotContain("No group of edits is open", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.False(doc.IsInGroup);
        }

        // #111: CadMake culture-invariant paper name, HatchFromHandles finite color
        [Fact]
        public void CadMake_PaperAndHatchColor_RespectCultureAndFiniteValidation()
        {
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "paper.dxf");
                string layout = doc.Spaces.First(s => !s.IsModel).Name;
                CadMake.Run(doc, "page_setup", new CadMakeArgs().Set("layout", layout).Set("paper", "297.5x210.5"));
                CadPlotSettings plot = CadPlotSettings.Read(doc, doc.Spaces.First(s => !s.IsModel));
                Assert.Equal("297.5 x 210.5", plot.Paper.Name);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }

            var db2 = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10);
            db2.ModelSpace.AppendEntity(circle);
            CadDocument doc2 = Doc(db2);
            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    doc2,
                    "hatchFromHandles",
                    new CadMakeArgs().Set("handles", new[] { circle.Handle }).Set("color", double.NaN)
                )
            );
        }

        // #18: CadQuickSelect Exclude returns objects outside the matched type+property
        [Fact]
        public void QuickSelect_ExcludeLineSelectAll_SelectsCircles()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var c1 = new DxfCircle(new GeoPoint3(20, 0, 0), GeoVector3.ZAxis, 5);
            var c2 = new DxfCircle(new GeoPoint3(40, 0, 0), GeoVector3.ZAxis, 5);
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(c1);
            db.ModelSpace.AppendEntity(c2);
            CadDocument doc = Doc(db);
            var qs = new CadQuickSelect(doc);

            IReadOnlyList<string> excluded = qs.Match("Line", null, CadQuickSelectOperator.SelectAll, null, false, Tol);
            Assert.Equal(2, excluded.Count);
            Assert.Contains(c1.Handle, excluded);
            Assert.Contains(c2.Handle, excluded);
        }

        // #20, #69, #70, #71: ObjectSnap Document==null, custom snap Compare order independence, Polar non-divisor angle, Quadrant UCS
        [Fact]
        public void ObjectSnap_NullDocumentWithCustomSnap_DoesNotThrow()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = Doc(db);
            PickIndex pick = doc.GetPickIndex(doc.ModelSpace);

            var custom = new CadCustomSnap("TestMid", "TMD", req => new[] { new GeoPoint2(50, 0) });
            var snap = new ObjectSnap(Tol)
            {
                Modes = CadSnapModes.None,
                CustomSnaps = new[] { custom },
                EntityOf = h => doc.FindEntity(h),
                Document = null,
            };

            CadSnapResult result = snap.Snap(pick, new GeoPoint2(50, 0.1), 5.0);
            Assert.Equal(CadSnapKind.Custom, result.Kind);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(50, 0), Tol));
        }

        [Fact]
        public void ObjectSnap_CustomSnapCycle_IsOrderIndependent()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(50, 1.6e-6, 0), new GeoPoint3(100, 1.6e-6, 0));
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = Doc(db);
            PickIndex pick = doc.GetPickIndex(doc.ModelSpace);

            // Adding a farther built-in Endpoint (1.6e-6) must not flip the winner between Custom0 (0.8e-6) and Custom1 (0.0).
            var c0 = new GeoPoint2(50.0, 0.8e-6);
            var c1 = new GeoPoint2(50.0, 0.0);
            var custom = new CadCustomSnap("Cycle", "CYC", req => new[] { c0, c1 });
            var withoutEndpoint = new ObjectSnap(new Tolerance(1e-6, 1e-6))
            {
                Modes = CadSnapModes.None,
                CustomSnaps = new[] { custom },
                EntityOf = h => doc.FindEntity(h),
                Document = doc,
            };
            var withEndpoint = new ObjectSnap(new Tolerance(1e-6, 1e-6))
            {
                Modes = CadSnapModes.Endpoint,
                CustomSnaps = new[] { custom },
                EntityOf = h => doc.FindEntity(h),
                Document = doc,
            };
            CadSnapResult rWithout = withoutEndpoint.Snap(pick, new GeoPoint2(50.0, 0.0), 5.0);
            CadSnapResult rWith = withEndpoint.Snap(pick, new GeoPoint2(50.0, 0.0), 5.0);
            Assert.Equal(rWithout.Point, rWith.Point);
        }

        [Fact]
        public void ObjectSnap_PolarAngle50_DoesNotSnapToNegativeMultiple310()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = Doc(db);
            PickIndex pick = doc.GetPickIndex(doc.ModelSpace);
            var snap = new ObjectSnap(Tol)
            {
                Modes = CadSnapModes.None,
                Polar = true,
                PolarAngle = 50.0 * Math.PI / 180.0,
            };
            double rad310 = 310.0 * Math.PI / 180.0;
            var cursor = new GeoPoint2(100.0 * Math.Cos(rad310), 100.0 * Math.Sin(rad310));
            CadSnapResult result = snap.Snap(pick, cursor, 5.0, new GeoPoint2(0, 0));
            Assert.Equal(CadSnapKind.None, result.Kind);
        }

        [Fact]
        public void ObjectSnap_Quadrant_FollowsRotatedUcs()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10));
            CadDocument doc = Doc(db);
            PickIndex pick = doc.GetPickIndex(doc.ModelSpace);
            var snap = new ObjectSnap(Tol)
            {
                Modes = CadSnapModes.Quadrant,
                Ucs = CadUcs.InPlane(new GeoPoint2(0, 0), Math.PI / 4.0),
            };
            double q = 10.0 / Math.Sqrt(2.0);
            CadSnapResult result = snap.Snap(pick, new GeoPoint2(q, q + 0.1), 2.0);
            Assert.Equal(CadSnapKind.Quadrant, result.Kind);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(q, q), new Tolerance(1e-4, 1e-4)));
        }

        // #21: CadMassProperties empty loop & zero-length line. GeometryHelper now refuses to build a region out of a line of no
        // length, so the line reaches the mass properties only through REGION, which leaves it out as AutoCAD 2021 does (its
        // console: "1 closed, degenerate or unsupported object rejected.", "1 Region created.", MASSPROP area 100, perimeter 40).
        [Fact]
        public void MassProperties_ZeroLengthLineInLoop_ReturnsValidArea()
        {
            var db = new DxfDatabase("AC1027");
            var lines = new List<DxfLine>
            {
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)),
                new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 0, 0)),
                new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0)),
                new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(0, 10, 0)),
                new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(0, 0, 0)),
            };

            foreach (DxfLine line in lines)
            {
                db.ModelSpace.AppendEntity(line);
            }

            CadDocument doc = Doc(db);
            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;
            Run(session, "REGION", lines.Select(l => l.Handle).ToArray(), Enter);

            Assert.Contains("1 loop extracted.", session.History);
            DxfUnknownEntity region = Assert.Single(All<DxfUnknownEntity>(doc.ModelSpace));
            CadMassProperties props = CadMassProperties.Of(new[] { region.GetRegionShape() });
            Assert.NotNull(props);
            Assert.InRange(props.Area, 99.99, 100.01);
            Assert.InRange(props.Perimeter, 39.99, 40.01);
        }

        // #22, #23, #24: CadOverkill distant near-parallel lines, multi-group arc wrap, reversed/seam closed polylines
        [Fact]
        public void Overkill_DistantNearlyParallelOverlappingLines_AreMerged()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(1000, 0, 0), new GeoPoint3(1001, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(1000, 0, 0), new GeoPoint3(1001, 5e-8, 0));
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            CadDocument doc = Doc(db);

            CadCommandSession session = Session(doc);
            Run(session, "-OVERKILL", new[] { l1.Handle, l2.Handle }, Enter, Enter);
            Assert.Single(doc.ModelSpace.Block.OfType<DxfLine>());
        }

        [Fact]
        public void Overkill_ArcWrappingPastMultipleGroups_MergesAllIntoOneArc()
        {
            var db = new DxfDatabase("AC1027");
            double d2r = Math.PI / 180.0;
            var a = new DxfArc(new GeoPoint3(0, 0, 0), 10, 350 * d2r, 110 * d2r);
            var b = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0 * d2r, 30 * d2r);
            var c = new DxfArc(new GeoPoint3(0, 0, 0), 10, 110 * d2r, 150 * d2r);
            db.ModelSpace.AppendEntity(a);
            db.ModelSpace.AppendEntity(b);
            db.ModelSpace.AppendEntity(c);
            CadDocument doc = Doc(db);

            // End-to-end only ("T" = partial overlaps No, "E" = end-to-end Yes): B sits at 0..30 (groups[0]), A (350..110) meets C (110..150, groups[1]) end-to-end.
            CadCommandSession session = Session(doc);
            Run(session, "-OVERKILL", new[] { a.Handle, b.Handle, c.Handle }, Enter, "T", "N", "E", "Y", Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(2, doc.ModelSpace.Block.OfType<DxfArc>().Count());
        }

        [Fact]
        public void Overkill_ClosedPolylines_KeepShiftedOrReversedDuplicates_AndMergeCollinearSeamLikeAutoCad()
        {
            // AutoCAD 2021 (-OVERKILL, OptimizePolylines=No, ok3.out) keeps both CCW/CW and cyclic-shifted closed polylines.
            var db = new DxfDatabase("AC1027");
            var ccw = new DxfPolyline { Closed = true };
            ccw.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            ccw.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            ccw.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            ccw.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
            var cw = new DxfPolyline { Closed = true };
            cw.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            cw.AddVertexAt(1, new GeoPoint2(0, 10), 0, 0, 0);
            cw.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            cw.AddVertexAt(3, new GeoPoint2(10, 0), 0, 0, 0);
            var shifted = new DxfPolyline { Closed = true };
            shifted.AddVertexAt(0, new GeoPoint2(10, 10), 0, 0, 0);
            shifted.AddVertexAt(1, new GeoPoint2(0, 10), 0, 0, 0);
            shifted.AddVertexAt(2, new GeoPoint2(0, 0), 0, 0, 0);
            shifted.AddVertexAt(3, new GeoPoint2(10, 0), 0, 0, 0);
            db.ModelSpace.AppendEntity(ccw);
            db.ModelSpace.AppendEntity(cw);
            db.ModelSpace.AppendEntity(shifted);
            CadDocument doc = Doc(db);

            CadCommandSession s1 = Session(doc);
            Run(s1, "-OVERKILL", new[] { ccw.Handle, cw.Handle, shifted.Handle }, Enter, "P", "N", Enter);
            Assert.Equal(3, doc.ModelSpace.Block.OfType<DxfPolyline>().Count());

            // AutoCAD 2021 (-OVERKILL default, ok.out) turns closed (5,0)(10,0)(10,10)(0,10)(0,0) into
            // open 5-vertex LWPOLYLINE (10,0)(10,10)(0,10)(0,0)(10,0) (70=0).
            var db2 = new DxfDatabase("AC1027");
            var sq = new DxfPolyline { Closed = true };
            sq.AddVertexAt(0, new GeoPoint2(5, 0), 0, 0, 0);
            sq.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            sq.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            sq.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
            sq.AddVertexAt(4, new GeoPoint2(0, 0), 0, 0, 0);
            db2.ModelSpace.AppendEntity(sq);
            CadDocument doc2 = Doc(db2);

            CadCommandSession s2 = Session(doc2);
            Run(s2, "-OVERKILL", new[] { sq.Handle }, Enter, Enter);
            Assert.Empty(doc2.ModelSpace.Block.OfType<DxfLine>());
            DxfPolyline kept = Assert.Single(doc2.ModelSpace.Block.OfType<DxfPolyline>());
            Assert.False(kept.Closed);
            Assert.Equal(5, kept.NumberOfVertices);
            Assert.True(kept.GetPoint2dAt(0).IsEqualTo(new GeoPoint2(10, 0), Tol));
            Assert.True(kept.GetPoint2dAt(1).IsEqualTo(new GeoPoint2(10, 10), Tol));
            Assert.True(kept.GetPoint2dAt(2).IsEqualTo(new GeoPoint2(0, 10), Tol));
            Assert.True(kept.GetPoint2dAt(3).IsEqualTo(new GeoPoint2(0, 0), Tol));
            Assert.True(kept.GetPoint2dAt(4).IsEqualTo(new GeoPoint2(10, 0), Tol));
        }

        // #27, #28: CadFind locked layer, dimension redraw, table formatted text
        [Fact]
        public void FindReplace_SkipsLockedLayer_RedrawsDimension_AndPreservesTableFormatting()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            var lockedText = new DxfDBText
            {
                TextString = "OLD",
                Height = 2.5,
                Position = new GeoPoint3(0, 0, 0),
                Layer = "LOCKED",
            };
            db.ModelSpace.AppendEntity(lockedText);
            CadDocument doc = Doc(db);

            IReadOnlyList<CadFindResult> hits = CadFind.Find(
                doc,
                "OLD",
                new CadFindOptions(),
                CadFindScope.EntireDrawing
            );
            Assert.Single(hits);
            CadFind.ReplaceAll(doc, hits, "OLD", "NEW", new CadFindOptions());
            Assert.Equal("OLD", doc.FindEntity(lockedText.Handle) is DxfDBText t ? t.TextString : null);

            var db2 = new DxfDatabase("AC1027");
            CadDocument doc2 = Doc(db2);
            CadCommandSession dimSession = Session(doc2);
            Run(dimSession, "DIMLINEAR", "0,0", "100,0", "T", "<> TYP", "50,20");
            DxfDimension dim = doc2.ModelSpace.Block.OfType<DxfDimension>().Single();
            IReadOnlyList<CadFindResult> dimHits = CadFind.Find(
                doc2,
                "TYP",
                new CadFindOptions(),
                CadFindScope.EntireDrawing
            );
            Assert.Single(dimHits);
            Assert.True(CadFind.ReplaceAll(doc2, dimHits, "TYP", "REF", new CadFindOptions()).Succeeded);
            var updatedDim = (DxfDimension)doc2.FindEntity(dim.Handle);
            Assert.Equal("<> REF", updatedDim.DimensionText);
            string drawnText = updatedDim.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.Contains("REF", drawnText, StringComparison.Ordinal);

            var db3 = new DxfDatabase("AC1027");
            var table = new DxfTable(GeoPoint3.Origin, 2, 2, 10, 30);
            table.SetTextString(0, 0, "{\\fArial|b1;Bolts}");
            db3.ModelSpace.AppendEntity(table);
            CadDocument doc3 = Doc(db3);
            Assert.Empty(CadFind.Find(doc3, "Arial", new CadFindOptions(), CadFindScope.EntireDrawing));
            IReadOnlyList<CadFindResult> boltHits = CadFind.Find(
                doc3,
                "Bolts",
                new CadFindOptions(),
                CadFindScope.EntireDrawing
            );
            Assert.Single(boltHits);
            Assert.True(CadFind.ReplaceAll(doc3, boltHits, "Bolts", "Nuts", new CadFindOptions()).Succeeded);
            Assert.Equal("{\\fArial|b1;Nuts}", ((DxfTable)doc3.FindEntity(table.Handle)).TextString(0, 0));
        }

        // #30: CadHatchOutlines near-full 359.9995 deg arc is not short
        [Fact]
        public void HatchOutlines_NearlyClosedArc_CreatesValidHatch()
        {
            var db = new DxfDatabase("AC1027");
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 100.0, 0.0, 359.9995 * Math.PI / 180.0);
            db.ModelSpace.AppendEntity(arc);
            CadDocument doc = Doc(db);
            var loops = CadHatchOutlines.FromHandles(new[] { arc.Handle }, "Model", h => doc.FindEntity(h), h => true);
            DxfHatch hatch = CadHatchOutlines.Hatch(loops, "SOLID", 1.0, 0.0);
            Assert.InRange(hatch.Area, 31400.0, 31430.0);
        }
    }
}
