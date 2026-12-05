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
    public class Audit8Batch2Tests
    {
        private static CadDocument Doc(DxfDatabase db) => CadDocument.From(db, "audit8b2.dxf");

        // #31: CadAssocArray.TotalItems overflow bypassing MostItems check
        [Fact]
        public void AssocArray_TotalItems_DoesNotOverflowLong()
        {
            var array = new CadAssocArray
            {
                Kind = CadArrayKind.Rectangular,
                Columns = 10_000_000,
                Rows = 10_000_000,
                Levels = 100_000,
            };
            Assert.True(array.TotalItems > CadAssocArray.MostItems);
        }

        // #32: Path Array Align=false must not rotate items when path rotates
        [Fact]
        public void PathArray_AlignFalse_DoesNotRotateItemsWhenPathRotates()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "LINE", "0,0", "10,0", Enter);
            string src = All<DxfLine>(doc.ModelSpace)[0].Handle;
            Run(session, "LINE", "0,0", "100,0", Enter);
            string path = All<DxfLine>(doc.ModelSpace)[1].Handle;
            Run(session, "ARRAYPATH", new[] { src }, Enter, P(50, 0), "AS", "Y", "A", "N", "X");
            DxfBlockReference insert = All<DxfBlockReference>(doc.ModelSpace).Single();

            // Rotate path 90 degrees about origin.
            Run(session, "ROTATE", new[] { path }, Enter, "0,0", "90");

            // Explode items via CadArrays.Explode or inspect item transforms: none should be rotated 90 deg.
            CadArrays.Record rec = CadArrays.Find(doc.Database, insert);
            List<DxfEntity> exploded = CadArrays.Explode(doc, rec, insert);
            Assert.NotEmpty(exploded);
            foreach (DxfLine piece in exploded.OfType<DxfLine>())
            {
                // Original source line is horizontal (dy == 0), so with Align=false every item must remain horizontal.
                Assert.True(
                    Math.Abs(piece.EndPoint.Y - piece.StartPoint.Y) < 1e-6,
                    "Expected horizontal item with Align=false, got dy=" + (piece.EndPoint.Y - piece.StartPoint.Y)
                );
            }
        }

        // #82: Path Array along polyline with zero-length bulged segment must not write NaN to DXF
        [Fact]
        public void PathArray_ZeroLengthBulgedSegment_DoesNotWriteNaNToDxf()
        {
            var db = new DxfDatabase("AC1027");
            var src = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 1.0);
            var pl = new DxfPolyline();
            pl.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0, 0);
            pl.AddVertexAt(1, new GeoPoint2(10, 0), 0.5, 0, 0);
            pl.AddVertexAt(2, new GeoPoint2(10, 0), 0.0, 0, 0);
            pl.AddVertexAt(3, new GeoPoint2(20, 0), 0.0, 0, 0);
            db.ModelSpace.AppendEntity(src);
            db.ModelSpace.AppendEntity(pl);
            CadDocument doc = Doc(db);
            CadCommandSession session = Session(doc);
            Run(session, "ARRAYPATH", new[] { src.Handle }, Enter, P(5, 0), "AS", "Y", "X");

            string text = doc.Database.ToText();
            Assert.DoesNotContain("NaN", text, StringComparison.Ordinal);
        }

        // #33: Erasing IntersectionObjectHandle disassociates dimension
        [Fact]
        public void DimAssociation_ErasingSecondIntersectionObject_DisassociatesDimension()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", "0,0", "10,0", Enter);
            Run(session, "LINE", "5,-5", "5,5", Enter);
            List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
            string h1 = lines[0].Handle;
            string h2 = lines[1].Handle;

            // Create dimension and attach intersection reference manually via Reassociate.
            Run(session, "DIMLINEAR", "0,0", "5,0", "5,5");
            DxfDimension dim = All<DxfDimension>(doc.ModelSpace).Single();
            var r0 = new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, h1, 0, 0.0, new GeoPoint3(0, 0, 0), null);
            var r1 = new DxfOsnapPointRef(1, DxfOsnapType.Intersection, h1, 0, 0.0, new GeoPoint3(5, 0, 0), h2);
            doc.ApplyEdit(
                "DIMREASSOCIATE",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, dim.Handle, "DIMASSOC") },
                s =>
                    CadDimAssociation.Reassociate(
                        s.Document,
                        (DxfDimension)s.Document.FindEntity(dim.Handle),
                        new[] { r0, r1 }
                    )
            );

            // Erase line 2 (the IntersectionObjectHandle).
            Run(session, "ERASE", new[] { h2 }, Enter);
            DxfDimension after = All<DxfDimension>(doc.ModelSpace).Single();
            bool stillHasDeadInt =
                after.DimAssoc != null
                && after.DimAssoc.PointReferences.Any(r =>
                    string.Equals(r.IntersectionObjectHandle, h2, StringComparison.OrdinalIgnoreCase)
                );
            Assert.False(stillHasDeadInt, "Dimension still references erased IntersectionObjectHandle");
        }

        // #92: Tiny bulge 1e-320 in polyline must not produce NaN/Infinity in CadDimAssociation
        [Fact]
        public void DimAssociation_TinyBulge_DoesNotProduceNaN()
        {
            var db = new DxfDatabase("AC1027");
            var pl = new DxfPolyline();
            pl.AddVertexAt(0, new GeoPoint2(0, 0), 1e-320, 0, 0);
            pl.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 0, 0);
            db.ModelSpace.AppendEntity(pl);
            CadDocument doc = Doc(db);
            CadCommandSession session = Session(doc);
            Run(session, "DIMLINEAR", "0,0", "10,0", "5,5");
            DxfDimension dim = All<DxfDimension>(doc.ModelSpace).Single();
            var r0 = new DxfOsnapPointRef(0, DxfOsnapType.Midpoint, pl.Handle, 1, 0.5, new GeoPoint3(5, 0, 0), null);
            doc.ApplyEdit(
                "DIMREASSOCIATE",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, dim.Handle, "DIMASSOC") },
                s =>
                    CadDimAssociation.Reassociate(
                        s.Document,
                        (DxfDimension)s.Document.FindEntity(dim.Handle),
                        new[] { r0 }
                    )
            );
            Run(session, "MOVE", new[] { pl.Handle }, Enter, "0,0", "0,10");
            DxfDimension after = All<DxfDimension>(doc.ModelSpace).Single();
            Assert.True(((DxfRotatedDimension)after).XLine1Point.IsValid);
        }

        // #34: CadCalculator recursion depth guard
        [Fact]
        public void Calculator_DeeplyNestedExpression_ThrowsCadCalcException()
        {
            string deepParens = new string('(', 300) + "1" + new string(')', 300);
            Assert.Throws<CadCalcException>(() => CadCalculator.Evaluate(deepParens));
            string deepUnary = new string('-', 300) + "1";
            Assert.Throws<CadCalcException>(() => CadCalculator.Evaluate(deepUnary));
        }

        // #35: CadCalculator ILP coincident line points
        [Fact]
        public void Calculator_IlpCoincidentLinePoints_ThrowsCadCalcException()
        {
            Assert.Throws<CadCalcException>(() =>
                CadCalculator.Evaluate("ilp([1,2,3],[1,2,3],[0,0,0],[1,0,0],[0,1,0])")
            );
        }

        // #36: CadCalculator SQR overflow promotion & ABS
        [Fact]
        public void Calculator_SqrAndAbs_PromoteToRealOnOverflow()
        {
            CadCalcValue sq1 = CadCalculator.Evaluate("sqr(100000)");
            Assert.False(sq1.IsInteger);
            Assert.Equal(1e10, sq1.Number, 1);

            CadCalcValue sq2 = CadCalculator.Evaluate("sqr(sqr(100000))");
            Assert.False(sq2.IsInteger);
            Assert.Equal(1e20, sq2.Number, 1);

            CadCalcValue absMin = CadCalculator.Evaluate("abs(-2147483647-1)");
            Assert.False(absMin.IsInteger);
            Assert.Equal(2147483648.0, absMin.Number, 1);
        }

        // #37: CadCalculator vector overflow & large vector Length
        [Fact]
        public void Calculator_VectorOverflowAndLargeNorm_AreHandled()
        {
            Assert.Throws<CadCalcException>(() => CadCalculator.Evaluate("[1e308,0,0]+[1e308,0,0]"));
            Assert.Throws<CadCalcException>(() => CadCalculator.Evaluate("([1e308,0,0]*2)*0"));
            Assert.Equal("1,0,0", CadCalculator.Evaluate("vec1([0,0],[1e200,0])").ToString());
            Assert.Equal("0,1,0", CadCalculator.Evaluate("nor([1e200,0])").ToString());
        }

        // #38: CadCalculator ILL 3D skew, vertical, and short perpendicular lines
        [Fact]
        public void Calculator_Ill_3DSkewVerticalAndShortLines()
        {
            Assert.Throws<CadCalcException>(() => CadCalculator.Evaluate("ill([0,0,0],[10,0,0],[5,-5,10],[5,5,10])"));
            Assert.Equal("0,0,5", CadCalculator.Evaluate("ill([0,0,0],[0,0,10],[-5,0,5],[5,0,5])").ToString());
            Assert.Equal("0,0,0", CadCalculator.Evaluate("ill([0,0],[1e-7,0],[0,0],[0,1e-7])").ToString());
        }

        // #93 & #94: CadCalculator cvunit inch quote alias and 4-arg ang(apex,p1,p2,p)
        [Fact]
        public void Calculator_CvunitQuoteAlias_AndFourArgAng()
        {
            Assert.Equal("25.4", CadCalculator.Evaluate("cvunit(1, \", mm)").ToString());
            Assert.InRange(CadCalculator.Evaluate("ang([0,0,0],[1,0,10],[0,1,10],[0,0,1])").Number, 8.069, 8.070);
            Assert.InRange(CadCalculator.Evaluate("ang([0,0,0],[1,0,0],[1,1,0],[0,1,0.01])").Number, 44.999, 45.001);
            Assert.InRange(CadCalculator.Evaluate("ang([0,0,10],[1,0,10],[0,1,10],[0,0,1])").Number, 269.999, 270.001);
            Assert.Throws<CadCalcException>(() => CadCalculator.Evaluate("ang([0,0,0],[1,0,0],[1,1,0],[0,1,0])"));
        }

        // #40: CadNamedViews.RestoreInViewport with Width == 0
        [Fact]
        public void NamedViews_RestoreInViewport_ZeroWidthViewport_DoesNotWriteInfinityOrNaN()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            DxfLayout layoutRecord = db
                .LayoutDictionary.Select(e => e.Value)
                .OfType<DxfLayout>()
                .First(l => !string.Equals(l.LayoutName, "Model", StringComparison.OrdinalIgnoreCase));
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(50, 50, 0),
                Width = 0.0,
                Height = 100.0,
                ViewCenter = new GeoPoint2(0, 0),
                ViewHeight = 50.0,
            };
            layoutRecord.BlockTableRecord.AppendEntity(vp);
            var view = new DxfViewTableRecord
            {
                Name = "V1",
                CenterPoint = new GeoPoint2(10, 10),
                Width = 100.0,
                Height = 50.0,
            };
            db.ViewTable.Add(view);
            CadDocument doc = CadDocument.From(db, "views.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            doc.ShowSpace(layout, "LAYOUT");
            CadCommandSession session = Session(doc);
            var ctx = new CadCommandContext(
                session,
                new CadCommand("VIEW", _ => Enumerable.Empty<CadPrompt>()),
                Array.Empty<string>()
            );
            CadNamedViews.RestoreInViewport(ctx, view, vp.Handle);
            DxfViewport after = (DxfViewport)doc.FindEntity(vp.Handle);
            Assert.False(double.IsInfinity(after.ViewHeight) || double.IsNaN(after.ViewHeight));
        }

        // #41, #62, #63: CadUnits overflow fallback, Surveyor fractional seconds, TryLength & TryAngle edge cases
        [Fact]
        public void Units_OverflowFallback_SurveyorDecimals_AndParsingEdges()
        {
            Assert.Equal("1.0000E+18", CadUnits.Length(1e18, 4, 4));
            Assert.Equal("1.0000E+18", CadUnits.Length(1e18, 5, 4));
            Assert.DoesNotContain("-576460", CadUnits.Length(double.NaN, 5, 4), StringComparison.Ordinal);

            Assert.Equal("N 44d59'59.75\" E", CadUnits.Angle((45.0 + 0.25 / 3600.0) * Math.PI / 180.0, 4, 6));

            Assert.True(CadUnits.TryLength(".5\"", 4, out double halfInch));
            Assert.Equal(0.5, halfInch, 9);
            Assert.True(CadUnits.TryLength("1'-.5\"", 4, out double footHalf));
            Assert.Equal(12.5, footHalf, 9);
            Assert.False(CadUnits.TryLength("--1/2", 5, out _));
            Assert.False(CadUnits.TryLength("3-", 5, out _));
            Assert.True(CadUnits.TryAngle(".5d", 1, out double halfDeg));
            Assert.Equal(0.5 * Math.PI / 180.0, halfDeg, 9);
            Assert.True(CadUnits.TryAngle("3", 0, out double deg3));
            Assert.Equal(BitConverter.DoubleToInt64Bits(3.0 * Math.PI / 180.0), BitConverter.DoubleToInt64Bits(deg3));
            Assert.False(CadUnits.TryAngle("N 120d E", 4, out _));
            Assert.False(CadUnits.TryAngle("1e308", 0, out _));
        }

        // #43: CadSystemVariable finite point validation, 4-element rejection, small point undo, EditAngle -1e-17
        [Fact]
        public void SystemVariable_PointValidation_SmallUndo_AndEditAngleWrap()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            GeoPoint2 pointVal = new GeoPoint2(10.0, 10.0);
            CadSystemVariable testPt = CadSystemVariable.Point(
                "TESTPT",
                () => pointVal,
                p =>
                {
                    pointVal = p;
                    return true;
                }
            );
            session.Registry.AddVariable(testPt);
            CadSystemVariable limmin = session.Registry.FindVariable("LIMMIN");
            Assert.False(limmin.SetFromLisp(session, new[] { double.PositiveInfinity, 0.0 }));
            Assert.False(limmin.SetFromLisp(session, new[] { double.NaN, 0.0 }));
            Assert.False(testPt.SetFromLisp(session, new[] { 10.0, 10.0, 0.0, 0.0 }));

            Assert.True(testPt.SetFromLisp(session, new[] { 10.0, 10.0 }));
            int undoBefore = doc.UndoPosition;
            Assert.True(testPt.SetFromLisp(session, new[] { 10.00004, 10.0 }));
            Assert.True(doc.UndoPosition > undoBefore, "Expected undo step for TESTPT change of 4e-5");

            doc.Database.Aunits = 4;
            doc.Database.Angbase = -1e-17;
            CadSystemVariable angbase = session.Registry.FindVariable("ANGBASE");
            Assert.Equal("E", angbase.GetEditText(session, angbase.GetValue(session)));
        }

        // #44, #45, #48, #113, #114, #115, #121: CadConstraintSolver fixes
        [Fact]
        public void ConstraintSolver_MidpointOnCircle_LargeRadius_HighCoordPin_Angular180_CoincidentDist_ArcSym_InternalTan()
        {
            // #44: PointOnCurve(L1.Mid, C1)
            {
                var set = new CadConstraintSet();
                set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("L1", -1, CadPart.Start) })
                    {
                        Place = new[] { 0.0, 0.0 },
                    }
                );
                set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("C1", -1, CadPart.Center) })
                    {
                        Place = new[] { 5.0, 5.0 },
                    }
                );
                set.Dimensional.Add(
                    new CadDimConstraint(CadDimKind.Radius, new[] { new CadRef("C1", -1, CadPart.Whole) }, "r1")
                );
                set.Parameters.Add(new CadParameter("r1", "5", 5.0, false));
                set.Geometric.Add(
                    new CadGeoConstraint(
                        CadGeoKind.PointOnCurve,
                        new[] { new CadRef("L1", -1, CadPart.Mid), new CadRef("C1", -1, CadPart.Whole) }
                    )
                );
                var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
                {
                    ["L1"] = new CadShape("L1", CadShapeKind.Line, new[] { 0.0, 0.0, 10.0, 2.0 }),
                    ["C1"] = new CadShape("C1", CadShapeKind.Circle, new[] { 5.0, 5.0, 5.0 }),
                };
                CadSolveResult res = CadConstraintSolver.Solve(set, shapes, n => 5.0, (h, i) => 1.0);
                Assert.True(res.Succeeded, "Expected PointOnCurve(L1.Mid, C1) to converge");
            }

            // #45: Circle R=10 -> R=100
            {
                var set = new CadConstraintSet();
                set.Dimensional.Add(
                    new CadDimConstraint(CadDimKind.Radius, new[] { new CadRef("C1", -1, CadPart.Whole) }, "rad1")
                );
                set.Parameters.Add(new CadParameter("rad1", "100", 100.0, false));
                var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
                {
                    ["C1"] = new CadShape("C1", CadShapeKind.Circle, new[] { 0.0, 0.0, 10.0 }),
                };
                CadSolveResult res = CadConstraintSolver.Solve(set, shapes, n => 100.0, (h, i) => 1.0);
                Assert.True(res.Succeeded);
                Assert.InRange(res.Values["C1"][2], 99.999, 100.001);
            }

            // #48: Coincident at 500000 with A pinned at 500000.0002 must not pull A back to 500000
            {
                var set = new CadConstraintSet();
                set.Geometric.Add(
                    new CadGeoConstraint(
                        CadGeoKind.Coincident,
                        new[] { new CadRef("A", -1, CadPart.Start), new CadRef("B", -1, CadPart.Start) }
                    )
                );
                var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
                {
                    ["A"] = new CadShape("A", CadShapeKind.Line, new[] { 500000.0002, 0.0, 500010.0002, 0.0 }),
                    ["B"] = new CadShape("B", CadShapeKind.Line, new[] { 500000.0, 0.0, 500000.0, 10.0 }),
                };
                CadSolveResult res = CadConstraintSolver.Solve(set, shapes, null, (h, i) => h == "A" ? 1E30 : 1.0);
                Assert.True(res.Succeeded);
                Assert.InRange(res.Values["A"][0], 500000.00019, 500000.00021);
                Assert.InRange(res.Values["B"][0], 500000.00019, 500000.00021);
            }

            // #113: Angular 90 -> 270; 267.44/272.56 deg are a guard (they pass on round 1 too).
            {
                var set = new CadConstraintSet();
                set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("A", -1, CadPart.Start) })
                    {
                        Place = new[] { 0.0, 0.0 },
                    }
                );
                set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("A", -1, CadPart.End) })
                    {
                        Place = new[] { 10.0, 0.0 },
                    }
                );
                set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("B", -1, CadPart.Start) })
                    {
                        Place = new[] { 0.0, 0.0 },
                    }
                );
                set.Dimensional.Add(
                    new CadDimConstraint(
                        CadDimKind.Angular,
                        new[] { new CadRef("A", -1, CadPart.Whole), new CadRef("B", -1, CadPart.Whole) },
                        "ang1"
                    )
                );
                var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
                {
                    ["A"] = new CadShape("A", CadShapeKind.Line, new[] { 0.0, 0.0, 10.0, 0.0 }),
                    ["B"] = new CadShape("B", CadShapeKind.Line, new[] { 0.0, 0.0, 0.0, 10.0 }),
                };
                foreach (double targetDeg in new[] { 270.0, 267.44, 272.56 })
                {
                    CadSolveResult res = CadConstraintSolver.Solve(set, shapes, n => targetDeg, (h, i) => 1.0);
                    Assert.True(res.Succeeded, "Expected Angular 90->" + targetDeg + " to converge");
                    double bx = res.Values["B"][2] - res.Values["B"][0];
                    double by = res.Values["B"][3] - res.Values["B"][1];
                    double actualDeg = Math.Atan2(by, bx) * 180.0 / Math.PI;
                    if (actualDeg < 0.0)
                    {
                        actualDeg += 360.0;
                    }

                    Assert.InRange(actualDeg, targetDeg - 0.01, targetDeg + 0.01);
                }
            }

            // #114: Aligned distance from coincident points (0,0) and (0,0) to target 5
            {
                var set = new CadConstraintSet();
                set.Dimensional.Add(
                    new CadDimConstraint(
                        CadDimKind.Aligned,
                        new[] { new CadRef("L1", -1, CadPart.Start), new CadRef("L2", -1, CadPart.Start) },
                        "d1"
                    )
                );
                var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
                {
                    ["L1"] = new CadShape("L1", CadShapeKind.Line, new[] { 0.0, 0.0, 10.0, 0.0 }),
                    ["L2"] = new CadShape("L2", CadShapeKind.Line, new[] { 0.0, 0.0, 0.0, 10.0 }),
                };
                CadSolveResult res = CadConstraintSolver.Solve(set, shapes, n => 5.0, (h, i) => 1.0);
                Assert.True(res.Succeeded, "Expected Aligned from coincident points to converge");
                double dx = res.Values["L2"][0] - res.Values["L1"][0];
                double dy = res.Values["L2"][1] - res.Values["L1"][1];
                Assert.InRange(Math.Sqrt(dx * dx + dy * dy), 4.999, 5.001);
            }

            // #115 (NOT REAL per AutoCAD 2021 sym.out/sym2.out): Symmetric on two arcs mirrors centre and radius, keeping B's 0..90 span
            {
                var set = new CadConstraintSet();
                set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("AX", -1, CadPart.Start) })
                    {
                        Place = new[] { 0.0, 0.0 },
                    }
                );
                set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("AX", -1, CadPart.End) })
                    {
                        Place = new[] { 0.0, 10.0 },
                    }
                );
                set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("A1", -1, CadPart.Center) })
                    {
                        Place = new[] { 10.0, 0.0 },
                    }
                );
                set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("A1", -1, CadPart.Start) })
                    {
                        Place = new[] { 15.0, 0.0 },
                    }
                );
                set.Geometric.Add(
                    new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("A1", -1, CadPart.End) })
                    {
                        Place = new[] { 10.0, 5.0 },
                    }
                );
                set.Geometric.Add(
                    new CadGeoConstraint(
                        CadGeoKind.Symmetric,
                        new[]
                        {
                            new CadRef("A1", -1, CadPart.Whole),
                            new CadRef("A2", -1, CadPart.Whole),
                            new CadRef("AX", -1, CadPart.Whole),
                        }
                    )
                );
                // AutoCAD 2021 (sym.out): A2 at (-10, 0) 0..90 deg stays at (-10, 0) with 0..90 deg span (not mirrored to 90..180).
                var shapesAtMirror = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
                {
                    ["AX"] = new CadShape("AX", CadShapeKind.Line, new[] { 0.0, 0.0, 0.0, 10.0 }),
                    ["A1"] = new CadShape("A1", CadShapeKind.Arc, new[] { 10.0, 0.0, 5.0, 15.0, 0.0, 10.0, 5.0 }),
                    ["A2"] = new CadShape("A2", CadShapeKind.Arc, new[] { -10.0, 0.0, 5.0, -5.0, 0.0, -10.0, 5.0 }),
                };
                CadSolveResult resAtMirror = CadConstraintSolver.Solve(set, shapesAtMirror, null, (h, i) => 1.0);
                Assert.True(resAtMirror.Succeeded);
                Assert.InRange(resAtMirror.Values["A2"][0], -10.01, -9.99);
                Assert.InRange(resAtMirror.Values["A2"][3], -5.01, -4.99);
                Assert.InRange(resAtMirror.Values["A2"][5], -10.01, -9.99);
                Assert.InRange(resAtMirror.Values["A2"][6], 4.99, 5.01);

                // AutoCAD 2021 (sym2.out): A2 starting at (-12, 0) moves its centre to (-10, 0) and keeps R=5 without mirroring endpoints.
                var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
                {
                    ["AX"] = new CadShape("AX", CadShapeKind.Line, new[] { 0.0, 0.0, 0.0, 10.0 }),
                    ["A1"] = new CadShape("A1", CadShapeKind.Arc, new[] { 10.0, 0.0, 5.0, 15.0, 0.0, 10.0, 5.0 }),
                    ["A2"] = new CadShape("A2", CadShapeKind.Arc, new[] { -12.0, 0.0, 5.0, -7.0, 0.0, -12.0, 5.0 }),
                };
                CadSolveResult res = CadConstraintSolver.Solve(set, shapes, null, (h, i) => 1.0);
                Assert.True(res.Succeeded);
                Assert.InRange(res.Values["A2"][0], -10.01, -9.99);
                Assert.InRange(res.Values["A2"][1], -0.01, 0.01);
                Assert.InRange(res.Values["A2"][2], 4.99, 5.01);
                Assert.True(res.Values["A2"][3] > -6.0, "Start endpoint must stay on +X side of centre, not mirrored.");
            }

            // #121: Internal tangent when smaller circle grows larger than the other
            {
                var set = new CadConstraintSet();
                set.Dimensional.Add(
                    new CadDimConstraint(CadDimKind.Radius, new[] { new CadRef("A", -1, CadPart.Whole) }, "rad1")
                );
                set.Dimensional.Add(
                    new CadDimConstraint(CadDimKind.Radius, new[] { new CadRef("B", -1, CadPart.Whole) }, "rad2")
                );
                set.Geometric.Add(
                    new CadGeoConstraint(
                        CadGeoKind.Tangent,
                        new[] { new CadRef("A", -1, CadPart.Whole), new CadRef("B", -1, CadPart.Whole) }
                    )
                    {
                        Side = -1,
                    }
                );
                var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase)
                {
                    ["A"] = new CadShape("A", CadShapeKind.Circle, new[] { 0.0, 0.0, 10.0 }),
                    ["B"] = new CadShape("B", CadShapeKind.Circle, new[] { 5.0, 0.0, 5.0 }),
                };
                CadSolveResult res = CadConstraintSolver.Solve(
                    set,
                    shapes,
                    n => n == "rad1" ? 10.0 : 20.0,
                    (h, i) => 1.0
                );
                Assert.True(res.Succeeded, "Expected internal tangent to converge when smaller circle grows larger");
            }
        }

        // #46 & #50: CadConstraintExpression NamesIn divide-by-zero & deep recursion guard
        [Fact]
        public void ConstraintExpression_NamesInDivZero_AndDeepNesting()
        {
            List<string> names = CadConstraintExpression.NamesIn("100 / (p1 - p2)");
            Assert.Equal(new[] { "p1", "p2" }, names);

            string deep = new string('(', 300) + "1" + new string(')', 300);
            Assert.False(CadConstraintExpression.TryEvaluate(deep, null, out _, out string err));
            Assert.False(string.IsNullOrEmpty(err));
        }

        // #47, #49, #51, #117, #118, #119, #120: CadConstraints, CadParameters, CadConstraintBars, CadConstraintShapes
        [Fact]
        public void Constraints_EraseDimensionWithEntity_KeepReferencedParam_AndParamEdgeCases()
        {
            // #47: Erase L1 (GCHORIZONTAL) and D1 (DCALIGNED dimension of L2) together
            {
                CadDocument doc = Blank();
                CadCommandSession session = Session(doc);
                session.Tolerance = Tolerance.Default;
                Run(session, "LINE", P(0, 0), P(10, 0), Enter);
                Run(session, "LINE", P(0, 10), P(10, 10), Enter);
                List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
                Run(session, "GCHORIZONTAL", P(5, 0));
                Run(session, "DCALIGNED", P(0, 10), P(10, 10), P(5, 15), Enter);
                DxfDimension dim = All<DxfDimension>(doc.ModelSpace).Single();
                Run(session, "ERASE", new[] { lines[0].Handle, dim.Handle }, Enter);
                Assert.Single(All<DxfLine>(doc.ModelSpace));
                Assert.Empty(All<DxfDimension>(doc.ModelSpace));
            }

            // #49: Keep d1 when L1 is erased if d2 = d1 * 2 references it
            {
                CadDocument doc = Blank();
                CadCommandSession session = Session(doc);
                session.Tolerance = Tolerance.Default;
                Run(session, "LINE", P(0, 0), P(10, 0), Enter);
                Run(session, "LINE", P(0, 10), P(20, 10), Enter);
                List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
                Run(session, "DCALIGNED", P(0, 0), P(10, 0), P(5, 4), Enter);
                Run(session, "DCALIGNED", P(0, 10), P(20, 10), P(10, 14), Enter);
                Assert.True(CadParameters.Edit(doc, "d2", "d1 * 2").Succeeded);
                Run(session, "ERASE", new[] { lines[0].Handle }, Enter);
                Assert.True(CadParameters.Edit(doc, "d1", "15").Succeeded);
            }

            // #51: Writing constraint on a zero-length line does not emit NaN to DXF
            {
                var db = new DxfDatabase("AC1027");
                var zeroLine = new DxfLine(new GeoPoint3(5, 5, 0), new GeoPoint3(5, 5, 0));
                db.ModelSpace.AppendEntity(zeroLine);
                CadDocument doc = Doc(db);
                CadConstraints.Work work = CadConstraints.Open(doc, doc.ModelSpace);
                work.Take(zeroLine.Handle);
                work.Set.Geometric.Add(
                    new CadGeoConstraint(
                        CadGeoKind.Horizontal,
                        new[] { new CadRef(zeroLine.Handle, -1, CadPart.Whole) }
                    )
                );
                doc.ApplyEdit(
                    "GCHORIZONTAL",
                    new[]
                    {
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            zeroLine.Handle,
                            CadConstraints.OwnProperty
                        ),
                    },
                    s => CadConstraints.Write(work)
                );
                Assert.DoesNotContain("NaN", doc.Database.ToText(), StringComparison.Ordinal);
            }

            // #118: BarDisplay == 0 with ShowAll shows bars
            {
                CadDocument doc = Blank();
                CadCommandSession session = Session(doc);
                session.Tolerance = Tolerance.Default;
                Run(session, "LINE", P(0, 0), P(10, 0), Enter);
                Run(session, "GCHORIZONTAL", P(5, 0));
                var settings = new CadConstraintSettings { BarDisplay = 0 };
                doc.ConstraintBars.ShowAll(doc.ModelSpace);
                Assert.NotEmpty(doc.ConstraintBars.BarsFor(doc.ModelSpace, Array.Empty<string>(), settings));
            }

            // #119 & #120: Rename skips scientific notation exponent 'e'; empty expression refused
            {
                CadDocument doc = Blank();
                CadCommandSession session = Session(doc);
                session.Tolerance = Tolerance.Default;
                Run(session, "LINE", P(0, 0), P(10, 0), Enter);
                Run(session, "GCHORIZONTAL", P(5, 0));
                Assert.False(CadParameters.New(doc, "p1", "").Succeeded);
                CadEditResult r1 = CadParameters.New(doc, "e", "10");
                Assert.True(r1.Succeeded, "New(e): " + r1.Message);
                CadEditResult r2 = CadParameters.New(doc, "d1", "2.5e-3 + e");
                Assert.True(r2.Succeeded, "New(d1): " + r2.Message);
                Assert.False(CadParameters.Edit(doc, "d1", "   ").Succeeded);
                CadEditResult r3 = CadParameters.Rename(doc, "e", "edge");
                Assert.True(r3.Succeeded, "Rename(e): " + r3.Message);
                CadParameterRow row = CadParameters.Rows(doc).Single(r => r.Name == "d1");
                Assert.Equal("2.5e-3 + edge", row.Expression);
            }
        }
    }
}
