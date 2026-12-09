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
    /// Parity tests for audit60 rows H9, H10, M2, M5, M6, M7, L1 and L3 against AutoCAD 2021.
    /// </summary>
    public sealed class GripParityGp60dTests
    {
        private static string[] Texts(CadDocument document, string handle, int grip) =>
            CadGripMenus.Of(document, handle, grip).Select(i => i.Text).ToArray();

        private static CadDocument WithLinearDim(out CadCommandSession session, out string handle)
        {
            CadDocument document = Blank();
            document.Database.DimStyleTable["Standard"].Dimtad = 1;
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            handle = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;
            return document;
        }

        private static CadDocument WithHatchedRect(
            bool associative,
            DxfHatchPatternType patternType = DxfHatchPatternType.PreDefined,
            string patternName = "ANSI31",
            bool gradient = false
        )
        {
            CadDocument document = Blank();
            var hatch = new DxfHatch { Associative = associative };

            if (gradient)
            {
                hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, "LINEAR");
                hatch.GradientAngle = 0.0;
            }
            else if (patternType == DxfHatchPatternType.UserDefined)
            {
                hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
                hatch.PatternSpace = 2.0;
            }
            else
            {
                hatch.SetHatchPattern(patternType, patternName);
                hatch.PatternScale = 2.0;
            }

            hatch.AppendLoop(DxfHatchLoopTypes.External, new[] { P(0, 0), P(100, 0), P(100, 60), P(0, 60) }, null);
            document.Database.ModelSpace.AppendEntity(hatch);
            return document;
        }

        private static bool[] Flips(CadDocument document, string handle)
        {
            string[] lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            var flips = new bool[2];

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() != "0" || lines[i + 1].Trim() != "DIMENSION")
                {
                    continue;
                }

                string h = null;
                var f = new bool[2];

                for (int j = i + 2; j + 1 < lines.Length && int.Parse(lines[j].Trim()) != 0; j += 2)
                {
                    int code = int.Parse(lines[j].Trim());

                    if (code == 5)
                    {
                        h = lines[j + 1].Trim();
                    }
                    else if (code == 74 || code == 75)
                    {
                        f[code - 74] = lines[j + 1].Trim() == "1";
                    }
                }

                if (string.Equals(h, handle, StringComparison.OrdinalIgnoreCase))
                {
                    return f;
                }
            }

            return flips;
        }

        // --- H9 ---

        [Fact]
        public void H9_NonLinearDimensionHoverMenus_OfferFlipArrowContinueAndBaseline()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "CIRCLE", P(0, 0), "10");
            Run(session, "DIMRADIUS", P(10, 0), P(15, 5));
            DxfRadialDimension radial = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            Assert.Contains("Flip Arrow", Texts(document, radial.Handle, 0));
            Assert.True(session.StartGripAction(radial.Handle, 0, CadGripAction.FlipArrow));
            Assert.False(session.IsRunning);
            Assert.True(Flips(document, radial.Handle)[1]);

            Run(session, "DIMDIAMETER", P(-10, 0), P(-15, -5));
            DxfDiametricDimension diam = Assert.Single(All<DxfDiametricDimension>(document.ModelSpace));
            Assert.Contains("Flip Arrow", Texts(document, diam.Handle, 0));
            Assert.Contains("Flip Arrow", Texts(document, diam.Handle, 1));
            Assert.True(session.StartGripAction(diam.Handle, 0, CadGripAction.FlipArrow));
            Assert.True(Flips(document, diam.Handle)[1]);

            Run(session, "LINE", P(80, 0), P(100, 0), Enter);
            Run(session, "LINE", P(80, 0), P(90, 15), Enter);
            Run(session, "DIMANGULAR", P(90, 0), P(85, 7.5), P(92, 5));
            DxfLineAngularDimension2 angular = Assert.Single(All<DxfLineAngularDimension2>(document.ModelSpace));
            IReadOnlyList<CadGrip> angGrips = CadGrips.Of(angular);
            int arcIdx = angGrips.Single(g => g.Kind == CadGripKind.DimensionLine).Index;
            Assert.Contains("Flip Arrow", Texts(document, angular.Handle, arcIdx));
            Assert.Contains("Continue Dimension", Texts(document, angular.Handle, arcIdx));
            Assert.Contains("Baseline Dimension", Texts(document, angular.Handle, arcIdx));
            Assert.True(session.StartGripAction(angular.Handle, arcIdx, CadGripAction.FlipArrow));
            Assert.True(Flips(document, angular.Handle)[0]);

            Assert.True(session.StartGripAction(angular.Handle, arcIdx, CadGripAction.ContinueDimension));
            Run(session, P(80, 20), Enter);
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfPoint3AngularDimension>(document.ModelSpace));

            Run(session, "DIMORDINATE", P(0, 40), P(0, 55));
            DxfOrdinateDimension ord = Assert.Single(All<DxfOrdinateDimension>(document.ModelSpace));
            Assert.Contains("Continue Dimension", Texts(document, ord.Handle, 0));
            Assert.Contains("Baseline Dimension", Texts(document, ord.Handle, 0));
            Assert.True(session.StartGripAction(ord.Handle, 0, CadGripAction.ContinueDimension));
            Run(session, P(15, 40), Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(2, All<DxfOrdinateDimension>(document.ModelSpace).Count);
        }

        [Fact]
        public void H9_OneTapDimensionHoverActions_ExecuteImmediatelyWithoutExtraPick()
        {
            CadDocument document = WithLinearDim(out CadCommandSession session, out string handle);

            // Flip Arrow from hover menu executes immediately without prompting for a pick.
            Assert.True(session.StartGripAction(handle, 2, CadGripAction.FlipArrow));
            Assert.False(session.IsRunning);
            Assert.True(Flips(document, handle)[0]);

            // Center Vertically from hover menu executes immediately (DIMTAD 0).
            Assert.True(session.StartGripAction(handle, 4, CadGripAction.CenterVertically));
            Assert.False(session.IsRunning);
            Assert.Equal(0, Entity<DxfRotatedDimension>(document, handle).Dimtad);

            // Above Dim Line from hover menu executes immediately (DIMTAD 1).
            Assert.True(session.StartGripAction(handle, 4, CadGripAction.AboveDimLine));
            Assert.False(session.IsRunning);
            Assert.Equal(1, Entity<DxfRotatedDimension>(document, handle).Dimtad);

            // Move text off default, then Reset Text Position executes immediately.
            Assert.True(session.StartGripAction(handle, 4, CadGripAction.MoveTextOnly));
            Run(session, P(60, -50));
            Assert.False(Entity<DxfRotatedDimension>(document, handle).UsingDefaultTextPosition);
            Assert.True(session.StartGripAction(handle, 4, CadGripAction.ResetTextPosition));
            Assert.False(session.IsRunning);
            Assert.True(Entity<DxfRotatedDimension>(document, handle).UsingDefaultTextPosition);
        }

        // --- H10 ---

        [Fact]
        public void H10_SplineHasMethodSwitchGrip_TangentDirection_RefineVertices_AndCvAddOutsideDomain()
        {
            var database = new DxfDatabase("AC1027");
            var fit = new DxfSpline();
            database.ModelSpace.AppendEntity(fit);
            fit.FitData = new DxfFitData(
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0), new GeoPoint3(200, 0, 0) },
                3,
                0.0
            );
            var cv = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(50, 100, 0),
                    new GeoPoint3(100, 0, 0),
                    new GeoPoint3(150, 100, 0),
                    new GeoPoint3(200, 0, 0),
                },
                new[] { 0.0, 0, 0, 0, 0.5, 1, 1, 1, 1 },
                null,
                0,
                0
            );
            database.ModelSpace.AppendEntity(cv);
            CadDocument document = CadDocument.From(database, "spline.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // Method switch grip beside the first point: 3 fit points + 1 method switch grip.
            IReadOnlyList<CadGrip> fitGrips = CadGrips.Of(fit);
            Assert.Equal(4, fitGrips.Count);
            Assert.Equal(CadGripKind.SplineMethod, fitGrips[3].Kind);
            Assert.Contains("Show Control Vertices", Texts(document, fit.Handle, 3));
            Assert.Contains("Tangent Direction", Texts(document, fit.Handle, 0));
            Assert.Contains("Tangent Direction", Texts(document, fit.Handle, 2));
            Assert.DoesNotContain("Tangent Direction", Texts(document, fit.Handle, 1));

            // Tangent Direction updates StartTangent on fit spline.
            Assert.True(session.StartGripAction(fit.Handle, 0, CadGripAction.TangentDirection));
            Assert.Equal("** TANGENT DIRECTION **", session.History.Last());
            Assert.StartsWith("Specify tangent direction", session.PromptText, StringComparison.Ordinal);
            Run(session, P(20, 0));
            Assert.True(Entity<DxfSpline>(document, fit.Handle).FitData.TangentsExist);
            Assert.Equal(1.0, Entity<DxfSpline>(document, fit.Handle).FitData.StartTangent.X, 6);

            // Show Control Vertices switches fit spline to CV spline.
            Assert.True(session.StartGripAction(fit.Handle, 3, CadGripAction.ShowControlVertices));
            Assert.False(Entity<DxfSpline>(document, fit.Handle).HasFitData);

            // Refine Vertices on CV spline adds a control vertex while keeping curve shape.
            Assert.Contains("Refine Vertices", Texts(document, cv.Handle, 1));
            Assert.Contains("Show Fit Points", Texts(document, cv.Handle, 5));
            GeoPoint3 midBefore = cv.GetPointAtParameter(0.5);
            Assert.True(session.StartGripAction(cv.Handle, 1, CadGripAction.RefineVertices));
            Assert.False(session.IsRunning);
            DxfSpline cvAfterRefine = Entity<DxfSpline>(document, cv.Handle);
            Assert.Equal(6, cvAfterRefine.NumControlPoints);
            Near(midBefore, cvAfterRefine.GetPointAtParameter(0.5), 1E-6);

            // Show Fit Points converts CV spline to fit spline.
            Assert.True(session.StartGripAction(cv.Handle, 6, CadGripAction.ShowFitPoints));
            Assert.True(Entity<DxfSpline>(document, cv.Handle).HasFitData);
            Assert.True(document.Undo());
            Assert.False(Entity<DxfSpline>(document, cv.Handle).HasFitData);
            Assert.True(document.Undo());
            Assert.Equal(5, Entity<DxfSpline>(document, cv.Handle).NumControlPoints);

            // AddVertex on CV spline works even when point is beyond the end of the curve.
            Assert.True(CadGrips.AddVertex(document, cv.Handle, 4, P(260, 40)).Succeeded);
            Assert.Equal(6, Entity<DxfSpline>(document, cv.Handle).NumControlPoints);
            Near(new GeoPoint3(260, 40, 0), Entity<DxfSpline>(document, cv.Handle).GetControlPointAt(5), 1E-6);
        }

        [Fact]
        public void H10_HatchBoundaryMenus_UserDefinedSpacing_GradientAngle_AndNegativeNormal()
        {
            CadDocument doc = WithHatchedRect(false);
            string h = Assert.Single(All<DxfHatch>(doc.ModelSpace)).Handle;
            Assert.Equal(new[] { "Stretch Vertex", "Add Vertex", "Remove Vertex" }, Texts(doc, h, 1));
            Assert.Equal(new[] { "Stretch", "Add Vertex", "Convert to Arc" }, Texts(doc, h, 2));

            // Execute AddVertex, ConvertToArc, ConvertToLine, RemoveVertex on non-associative hatch boundary.
            Assert.True(CadGrips.AddVertex(doc, h, 1, P(50, -10)).Succeeded);
            Assert.Equal(11, CadGrips.Of(Entity<DxfHatch>(doc, h)).Count);
            Assert.True(CadGrips.RemoveVertex(doc, h, 3).Succeeded);
            Assert.Equal(9, CadGrips.Of(Entity<DxfHatch>(doc, h)).Count);
            Assert.True(CadGrips.ConvertToArc(doc, h, 2, P(50, -20)).Succeeded);
            Assert.Contains("Convert to Line", Texts(doc, h, 2));
            Assert.True(CadGrips.ConvertToLine(doc, h, 2).Succeeded);
            Assert.Contains("Convert to Arc", Texts(doc, h, 2));

            CadDocument userDoc = WithHatchedRect(false, DxfHatchPatternType.UserDefined, "_USER");
            string uh = Assert.Single(All<DxfHatch>(userDoc.ModelSpace)).Handle;
            Assert.Contains("Hatch Spacing", Texts(userDoc, uh, 0));
            Assert.True(CadGrips.ChangeHatchSpacing(userDoc, uh, 5.0).Succeeded);
            Assert.Equal(5.0, Entity<DxfHatch>(userDoc, uh).PatternSpace, 9);

            CadDocument gradDoc = WithHatchedRect(false, gradient: true);
            string gh = Assert.Single(All<DxfHatch>(gradDoc.ModelSpace)).Handle;
            Assert.Contains("Hatch Angle", Texts(gradDoc, gh, 0));
            Assert.True(CadGrips.ChangeHatchAngle(gradDoc, gh, Math.PI / 4.0).Succeeded);
            Assert.Equal(Math.PI / 4.0, Entity<DxfHatch>(gradDoc, gh).GradientAngle, 9);

            // Negative normal non-associative hatch still exposes boundary grips.
            CadDocument negDoc = WithHatchedRect(false);
            DxfHatch neg = Assert.Single(All<DxfHatch>(negDoc.ModelSpace));
            neg.Normal = new GeoVector3(0, 0, -1);
            Assert.Equal(9, CadGrips.Of(neg).Count);

            // Ellipse loop non-associative hatch exposes 4 quadrant grips after center.
            var ellipseDb = new DxfDatabase("AC1027");
            var eh = new DxfHatch { Associative = false };
            eh.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            eh.AppendLoop(
                new DxfHatchLoop(
                    DxfHatchLoopTypes.External,
                    new object[]
                    {
                        new GeoEllipse3(
                            new GeoPoint3(0, 0, 0),
                            new GeoVector3(0, 0, 1),
                            new GeoVector3(1, 0, 0),
                            40.0,
                            20.0
                        ),
                    }
                )
            );
            ellipseDb.ModelSpace.AppendEntity(eh);
            Assert.Equal(5, CadGrips.Of(eh).Count);
        }

        [Fact]
        public void H10_RevCloudWithFewGrips_HasPolygonalHoverMenu()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REVCLOUDARCVARIANCE", "0", "REVCLOUDAPPROXARCLEN", "10");
            Run(session, "REVCLOUD", P(0, 0), P(60, 40));
            DxfPolyline cloud = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.True(document.RevCloudGrips);

            Assert.Contains("Add Vertex", Texts(document, cloud.Handle, 0));
            Assert.Contains("Remove Vertex", Texts(document, cloud.Handle, 0));
            Assert.Contains("Convert to Arc", Texts(document, cloud.Handle, 1));

            Assert.True(CadGrips.AddVertex(document, cloud.Handle, 0, P(-20, 20)).Succeeded);
            Assert.Equal(10, CadGrips.Shown(document, Entity<DxfPolyline>(document, cloud.Handle)).Count);
            Assert.True(CadGrips.RemoveVertex(document, cloud.Handle, 2).Succeeded);
            Assert.Equal(8, CadGrips.Shown(document, Entity<DxfPolyline>(document, cloud.Handle)).Count);
            Assert.True(CadGrips.ConvertToArc(document, cloud.Handle, 1, P(-10, 20)).Succeeded);
        }

        // --- M5 ---

        [Fact]
        public void M5_MLeaderHasTextWidthGrip_AndRemoveLeaderOnArrowheadRemovesImmediately()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "MLEADER", P(0, 100), P(20, 120), "NOTE");
            DxfMLeader ml = Assert.Single(All<DxfMLeader>(document.ModelSpace));

            // With no defined text width (Width == 0), no invented text-width grip is added (4 grips).
            Assert.Equal(4, CadGrips.Of(ml).Count);

            // With a defined text width, grip 4 is the text-width triangle at exact defined width.
            DxfMText defined = ml.MText;
            defined.Width = 25.0;
            ml.MText = defined;
            IReadOnlyList<CadGrip> grips = CadGrips.Of(ml);
            Assert.Equal(5, grips.Count);
            Assert.Equal(CadGripKind.MLeaderTextWidth, grips[4].Kind);
            Assert.True(grips[4].Direction.Length > 0.5);
            GeoPoint2 loc = grips[3].Point;
            Near(P(loc.X + 25.0, loc.Y), grips[4].Point);

            // Dragging the text width triangle sets MText wrapping width.
            Assert.True(CadGrips.Drag(document, ml.Handle, 4, P(loc.X + 40.0, loc.Y)).Succeeded);
            Assert.Equal(40.0, Entity<DxfMLeader>(document, ml.Handle).MText.Width, 6);
            Assert.True(document.Undo());

            // Add a second leader line, then Remove Leader on arrowhead grip removes that leader immediately.
            Assert.True(session.StartGripAction(ml.Handle, 1, CadGripAction.AddLeader));
            Run(session, P(0, 80), Enter);
            Assert.Equal(2, Entity<DxfMLeader>(document, ml.Handle).LeaderLineCount);

            Assert.True(session.StartGripAction(ml.Handle, 1, CadGripAction.RemoveLeader));
            Assert.False(session.IsRunning);
            Assert.Equal(1, Entity<DxfMLeader>(document, ml.Handle).LeaderLineCount);
        }

        // --- M7 ---

        [Fact]
        public void M7_NonAssociativeHatchBoundaryMidpoints_UseSegmentMiddleWithDirection()
        {
            CadDocument document = WithHatchedRect(false);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            IReadOnlyList<CadGrip> grips = CadGrips.Of(hatch);

            Assert.Equal(CadGripKind.SegmentMiddle, grips[2].Kind);
            Assert.Equal(1.0, grips[2].Direction.X, 9);
            Assert.Equal(0.0, grips[2].Direction.Y, 9);
            Assert.Equal(CadGripKind.SegmentMiddle, grips[4].Kind);
            Assert.Equal(0.0, grips[4].Direction.X, 9);
            Assert.Equal(1.0, grips[4].Direction.Y, 9);
        }

        // --- L1 ---

        [Fact]
        public void L1_HatchOriginTitle_PrintsHatchOrigin()
        {
            CadDocument document = Blank();
            GeoPoint3[] corners =
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(100, 60, 0),
                new GeoPoint3(0, 60, 0),
            };

            for (int i = 0; i < 4; i++)
            {
                document.Database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }

            document.HatchSettings = new CadHatchSettings
            {
                PatternName = "ANSI31",
                Scale = 2.0,
                Angle = 0.0,
            };
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "HATCH", P(5, 5), Enter);
            string handle = Assert.Single(All<DxfHatch>(document.ModelSpace)).Handle;

            Assert.True(session.StartGripAction(handle, 0, CadGripAction.HatchOrigin));
            Assert.Equal("** HATCH ORIGIN **", session.History.Last());
        }

        // --- L3 ---

        [Fact]
        public void L3_RayDragRecordsViewDependentWasPoint_AndOleHasCenterMoveGrip()
        {
            CadDocument document = Blank();
            var ray = new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };
            document.Database.ModelSpace.AppendEntity(ray);
            CadCommandSession session = Session(document);
            session.GripUnitsPerPixel = 0.1; // 60 px * 0.1 = 6.0 units from origin

            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(ray.Handle, 1) }));
            Run(session, P(6, 6));
            Assert.Equal("6,0", document.NextUndo.Records[0].OldValue);

            // OLE frame has 4 corners + 1 center move grip at (30, 30).
            CadDocument oleDoc = OleFrameDisplayTests.Drawing(out DxfOle2Frame frame);
            IReadOnlyList<CadGrip> oleGrips = CadGrips.Of(frame);
            Assert.Equal(5, oleGrips.Count);
            Assert.Equal(CadGripKind.Center, oleGrips[4].Kind);
            Near(P(30, 30), oleGrips[4].Point);

            Assert.True(CadGrips.Drag(oleDoc, frame.Handle, 4, P(40, 50)).Succeeded);
            GeoAabb3 box = Entity<DxfOle2Frame>(oleDoc, frame.Handle).GeometricExtents;
            Assert.Equal(20.0, box.Min.X, 6);
            Assert.Equal(40.0, box.Min.Y, 6);
            Assert.Equal(60.0, box.Max.X, 6);
            Assert.Equal(60.0, box.Max.Y, 6);
        }

        // --- Round 2 review tests ---

        [Fact]
        public void R2_RevCloudWithRevCloudGripsZero_AddVertexWithCopyAddsBothPoints()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "REVCLOUDARCVARIANCE", "0", "REVCLOUDAPPROXARCLEN", "10", "REVCLOUDGRIPS", "0");
            Run(session, "REVCLOUD", P(0, 0), P(60, 40));
            DxfPolyline cloud = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(20, cloud.NumberOfVertices);

            // Grip 20 is the middle of segment 0; Add Vertex + Copy adds (-2,4) and (-2,7) at indices 1 and 2.
            Assert.True(session.StartGripAction(cloud.Handle, 20, CadGripAction.AddVertex));
            Run(session, "Copy", P(-2, 4), P(-2, 7), Esc);

            DxfPolyline after = Entity<DxfPolyline>(document, cloud.Handle);
            Assert.Equal(22, after.NumberOfVertices);
            Near(P(-2, 4), after.GetPoint2dAt(1));
            Near(P(-2, 7), after.GetPoint2dAt(2));
        }

        [Fact]
        public void R2_DiametricFlipArrow_OnFarChordGrip_FlipsSecondArrow75()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CIRCLE", P(0, 0), "10");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Run(session, "DIMDIAMETER", new[] { circle.Handle }, P(-15, -5));
            DxfDiametricDimension dia = Assert.Single(All<DxfDiametricDimension>(document.ModelSpace));

            // Measured in AutoCAD 2021 accoreconsole: picking at far chord (grip 1) flips group 75 (74=0, 75=1).
            Assert.True(session.StartGripAction(dia.Handle, 1, CadGripAction.FlipArrow));
            Assert.False(session.IsRunning);
            Assert.Equal(new[] { false, true }, Flips(document, dia.Handle));
        }

        [Fact]
        public void R2_SplineMethodGrip_UsesFourGripSizesOffset_AndStartGripEditRefusesStretch()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "SPLINE", P(0, 0), P(40, 20), P(80, 0), Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));

            IReadOnlyList<CadGrip> grips = CadGrips.Of(spline);
            CadGrip method = grips.Single(g => g.Kind == CadGripKind.SplineMethod);

            // Probed in AutoCAD 2021: 4 grip sizes right of and below the first point (4 * 5 = 20 at default GRIPSIZE 5).
            Near(P(20, -20), method.Point);

            // Clicking / starting a grip STRETCH on SplineMethod must not start a STRETCH command.
            Assert.False(session.StartGripEdit(new[] { new KeyValuePair<string, int>(spline.Handle, method.Index) }));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void R2_RemoveHatchBoundaryVertex_OnThreeVertexLoopWithArc_RefusesToLeaveTwoPoints()
        {
            var database = new DxfDatabase("AC1027");
            var hatch = new DxfHatch { Associative = false };
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            hatch.AppendLoop(
                new DxfHatchLoop(
                    DxfHatchLoopTypes.Polyline,
                    new GeoPolygonArc3(
                        new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0), new GeoPoint3(50, 60, 0) },
                        new[] { 0.0, 0.0, 0.4 },
                        new[] { new GeoVector3(0, 0, 1), new GeoVector3(0, 0, 1), new GeoVector3(0, 0, 1) }
                    )
                )
            );
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database, "hatch3.dxf");

            // Vertex 0 is grip 1 (grip 0 is hatch center). Removing it would leave only 2 vertices.
            CadGripMenuItem remove = CadGripMenus
                .Of(document, hatch.Handle, 1)
                .Single(i => i.Action == CadGripAction.RemoveVertex);
            Assert.False(remove.Enabled);
            Assert.False(CadGrips.RemoveVertex(document, hatch.Handle, 1).Succeeded);
        }
    }
}
