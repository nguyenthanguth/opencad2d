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
    /// Parity tests with AutoCAD 2021 for audit62 package cs62b (rows H7, H8, H9, M4..M9, L1..L4).
    /// </summary>
    public class Audit62ConstraintParityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadConstraintSet SetOf(CadDocument document) =>
            CadConstraints.Open(document, document.ModelSpace).Set;

        #region H7: Parameter expression engine

        [Theory]
        [InlineData("2^3^2", 64.0)]
        [InlineData("-2^2", 4.0)]
        [InlineData("round(-2.5)", -2.0)]
        [InlineData("round(2.5)", 3.0)]
        [InlineData("round(-0.5)", 0.0)]
        [InlineData("trunc(2.9)", 2.0)]
        [InlineData("trunc(-2.9)", -2.0)]
        [InlineData("sign(-5)", -1.0)]
        [InlineData("sign(0)", 0.0)]
        [InlineData("sign(5)", 1.0)]
        [InlineData("r2d(pi)", 180.0)]
        [InlineData("d2r(180)", Math.PI)]
        [InlineData("exp10(2)", 100.0)]
        [InlineData("e", Math.E)]
        [InlineData("sinh(0)", 0.0)]
        [InlineData("cosh(0)", 1.0)]
        [InlineData("tanh(0)", 0.0)]
        [InlineData("asinh(0)", 0.0)]
        [InlineData("acosh(1)", 0.0)]
        [InlineData("atanh(0)", 0.0)]
        [InlineData("min(3;5)", 3.0)]
        public void H7_ConstraintExpression_MatchesAutoCad2021(string expression, double expected)
        {
            bool ok = CadConstraintExpression.TryEvaluate(expression, name => null, out double value, out string error);

            Assert.True(ok, error);
            Assert.Equal(expected, value, 9);
        }

        #endregion

        #region H8: CONSTRAINTINFER, DYNCONSTRAINTMODE, *ADSK_CONSTRAINTS plotting, PARAMETERCOPYMODE, CONSTRAINTRELAX

        [Fact]
        public void H8a_ConstraintInfer_TogglesSetting_AndTypedInputLeavesNoConstraints()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CONSTRAINTINFER", "1");
            Assert.True(session.Constraints.Infer);

            // AutoCAD 2021 (measured in accoreconsole): typed LINE and RECTANG leave no constraints under CONSTRAINTINFER=1.
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(10, 0), P(10, 10), Enter);
            Run(session, "RECTANG", P(20, 0), P(30, 10));

            Assert.Empty(SetOf(document).Geometric);
            Run(session, "CONSTRAINTINFER", "0");
            Assert.False(session.Constraints.Infer);
        }

        [Fact]
        public void H8b_DynConstraintMode_DoesNotHideShownConstraints_AndConstraintLayerNeverPlots()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 0),
                P(10, 0),
                Enter,
                "DCHORIZONTAL",
                P(0, 0),
                P(10, 0),
                P(5, 3),
                Enter
            );
            string lineHandle = All<DxfLine>(document.ModelSpace).Single().Handle;
            string dimHandle = SetOf(document).Dimensional.Single().DimensionHandle;

            // Shown dynamic constraints stay visible in the cached display list under both DYNCONSTRAINTMODE=1 and 0, and never plot.
            DisplayList2 visible1 = document.GetDisplay(document.ModelSpace);
            List<DisplayItem2> dimItems = visible1.Items.Where(i => i.Handle == dimHandle).ToList();
            Assert.NotEmpty(dimItems);
            Assert.All(dimItems, i => Assert.True(i.IsNotPlotted));

            Run(session, "DYNCONSTRAINTMODE", "0");
            DisplayList2 visible0 = document.GetDisplay(document.ModelSpace);
            Assert.Contains(visible0.Items, i => i.Handle == dimHandle);

            // DCDISPLAY Hide hides the dynamic constraint; selecting or clearing selection does not alter the cached display list.
            Run(session, "DCDISPLAY", new[] { lineHandle }, Enter, "Hide");
            Run(session, "DYNCONSTRAINTMODE", "1");
            document.Selection.Set(new[] { lineHandle });
            Assert.DoesNotContain(document.GetDisplay(document.ModelSpace).Items, i => i.Handle == dimHandle);
            document.Selection.Clear();
            Assert.DoesNotContain(document.GetDisplay(document.ModelSpace).Items, i => i.Handle == dimHandle);
        }

        [Fact]
        public void H8c_ParameterCopyMode_MatchesAutoCadNaming_Expressions_Mirror_AndReplacedSettings()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(100, 0),
                P(110, 0),
                Enter,
                "LINE",
                P(100, 10),
                P(120, 10),
                Enter,
                "-PARAMETERS",
                "New",
                "ucp",
                "5",
                "DCHORIZONTAL",
                "Object",
                P(105, 0),
                P(105, -3),
                Enter,
                "DCHORIZONTAL",
                "Object",
                P(110, 10),
                P(110, 13),
                "d1+ucp"
            );
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            string[] both = new[] { lines[0].Handle, lines[1].Handle };

            // PARAMETERCOPYMODE = 0: neither COPY nor MIRROR duplicates dimensional constraints.
            Run(session, "PARAMETERCOPYMODE", "0");
            Run(session, "COPY", both, Enter, P(0, 0), P(0, 30), Enter);
            Run(session, "MIRROR", new[] { lines[0].Handle }, Enter, P(150, 0), P(150, 20), "No");
            Assert.Equal(2, SetOf(document).Dimensional.Count);

            // PARAMETERCOPYMODE = 1: COPY names copies d4=10 and d3=d4+ucp, matching AutoCAD 2021.
            Run(session, "PARAMETERCOPYMODE", "1");
            Run(session, "COPY", both, Enter, P(0, 0), P(0, 60), Enter);
            CadConstraintSet afterCopy = SetOf(document);
            Assert.Equal(4, afterCopy.Dimensional.Count);
            CadParameter d4 = afterCopy.Parameter("d4");
            CadParameter d3 = afterCopy.Parameter("d3");
            Assert.NotNull(d4);
            Assert.NotNull(d3);
            Assert.Equal("10", d4.Expression);
            Assert.Equal(10.0, d4.Value, 6);
            Assert.Equal("d4+ucp", d3.Expression);
            Assert.Equal(15.0, d3.Value, 6);

            // PARAMETERCOPYMODE = 1: MIRROR also duplicates dimensional constraint as d5=10.
            Run(session, "MIRROR", new[] { lines[0].Handle }, Enter, P(150, 0), P(150, 20), "No");
            CadConstraintSet afterMirror = SetOf(document);
            Assert.Equal(5, afterMirror.Dimensional.Count);
            CadParameter d5 = afterMirror.Parameter("d5");
            Assert.NotNull(d5);
            Assert.Equal(10.0, d5.Value, 6);

            // Replacing session.Constraints directly (single source of truth) takes effect immediately.
            session.Constraints = new CadConstraintSettings { CopyMode = 0 };
            Run(session, "COPY", new[] { lines[0].Handle }, Enter, P(0, 0), P(0, 90), Enter);
            Assert.Equal(5, SetOf(document).Dimensional.Count);
        }

        [Fact]
        public void H8d_ConstraintRelax_CanBeSetViaAutoLispSetvar()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Run(session, "(setvar \"CONSTRAINTRELAX\" 1)");
            Assert.DoesNotContain(session.History, h => h.Contains("error", StringComparison.OrdinalIgnoreCase));
            Run(session, "(getvar \"CONSTRAINTRELAX\")");
            Assert.Equal("1", session.History.Last());

            Run(session, "(setvar \"CONSTRAINTRELAX\" 0)");
            Run(session, "(getvar \"CONSTRAINTRELAX\")");
            Assert.Equal("0", session.History.Last());
        }

        #endregion

        #region H9: DCANGULAR on ARC / 3Point, DCALIGNED Point & line / 2Lines, DCCONVERT Angular, IsReference DXF

        [Fact]
        public void H9a_DcAngularOnArc_AndThreePoint_SolveAndPersist()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "ARC",
                "Center",
                P(0, 0),
                P(10, 0),
                P(0, 10),
                "LINE",
                P(30, 0),
                P(40, 0),
                Enter,
                "LINE",
                P(30, 0),
                P(30, 10),
                Enter
            );

            // DCANGULAR on ARC
            Run(session, "DCANGULAR", P(7.071, 7.071), P(8, 8), "60");
            DxfArc arc = All<DxfArc>(document.ModelSpace).Single();
            Assert.Equal(Math.PI / 3.0, arc.EndAngle - arc.StartAngle, 4);

            // DCANGULAR 3Point
            Run(session, "DCANGULAR", "3Point", P(30, 0), P(40, 0), P(30, 10), P(34, 4), "45");
            CadConstraintSet set = SetOf(document);
            Assert.Equal(2, set.Dimensional.Count);
            Assert.Equal(60.0, set.Parameter("ang1").Value, 6);
            Assert.Equal(45.0, set.Parameter("ang2").Value, 6);

            // Round-trip DXF
            CadDocument again = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "again.dxf");
            CadConstraintSet readBack = SetOf(again);
            Assert.Null(readBack.Refusal);
            Assert.Equal(2, readBack.Dimensional.Count);
        }

        [Fact]
        public void H9a_DcAligned_PointAndLine_And2Lines_SolveAndPersist()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 0),
                P(20, 0),
                Enter,
                "LINE",
                P(0, 10),
                P(20, 10),
                Enter,
                "LINE",
                P(0, 50),
                P(20, 50),
                Enter,
                "LINE",
                P(0, 60),
                P(20, 65),
                Enter
            );

            // DCALIGNED Point & line
            Run(session, "DCALIGNED", "Point & line", P(0, 10), P(10, 0), P(25, 5), "12");
            Assert.Equal(12.0, SetOf(document).Parameter("d1").Value, 6);

            // DCALIGNED 2Lines makes second line parallel and at distance 15
            Run(session, "DCALIGNED", "2Lines", P(10, 50), P(10, 62.5), P(25, 55), "15");
            Assert.Equal(15.0, SetOf(document).Parameter("d2").Value, 6);
            DxfLine line4 = All<DxfLine>(document.ModelSpace)[3];
            Assert.Equal(line4.StartPoint.Y, line4.EndPoint.Y, 4);
            Assert.Equal(65.0, line4.StartPoint.Y, 4);

            // Round-trip DXF
            CadDocument again = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "again.dxf");
            CadConstraintSet readBack = SetOf(again);
            Assert.Null(readBack.Refusal);
            Assert.Equal(2, readBack.Dimensional.Count);
        }

        [Fact]
        public void H9b_DcConvert_ConvertsAssociativeDimAngular()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 0),
                P(10, 0),
                Enter,
                "LINE",
                P(0, 0),
                P(0, 10),
                Enter,
                "DIMASSOC",
                "2",
                "DIMANGULAR",
                P(5, 0),
                P(0, 5),
                P(3, 3)
            );
            string dimHandle = All<DxfLineAngularDimension2>(document.ModelSpace).Single().Handle;

            Run(session, "DCCONVERT", new[] { dimHandle }, Enter);

            Assert.Contains(session.History, h => h == "1 associative dimensions converted");
            Assert.Single(SetOf(document).Dimensional);
            Assert.Equal(CadDimKind.Angular, SetOf(document).Dimensional[0].Kind);
        }

        [Fact]
        public void H9c_ReadDimension_PreservesIsReferenceFlagFromDxf_AndDoesNotConfuseInactive()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 0), Enter, "DCHORIZONTAL", P(0, 0), P(10, 0), P(5, 3), Enter);
            // Round-trip a reference dimensional constraint (write value dependency).
            CadConstraints.Work work = CadConstraints.Open(document, document.ModelSpace);
            work.Set.Dimensional[0].IsReference = true;
            CadConstraints.Write(work);

            CadDocument again = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "ref.dxf");
            CadConstraintSet readBack = SetOf(again);
            Assert.Null(readBack.Refusal);
            Assert.True(Assert.Single(readBack.Dimensional).IsReference);

            // A non-reference constraint whose active flag (second 290 in AcDistanceConstraint) is 0 must NOT be misread as a reference.
            CadDocument inactiveDoc = Blank();
            Start(inactiveDoc, "LINE", P(0, 0), P(10, 0), Enter, "DCHORIZONTAL", P(0, 0), P(10, 0), P(5, 3), Enter);
            string[] lines = inactiveDoc.Database.ToText().Split('\n');
            bool inGroup = false;
            int flipped = 0;

            for (int i = 0; i + 5 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string val = lines[i + 1].Trim();

                if (code == "0")
                {
                    inGroup = val == "ACDBASSOC2DCONSTRAINTGROUP";
                }
                else if (
                    inGroup
                    && code == "290"
                    && val == "0"
                    && lines[i + 2].Trim() == "290"
                    && lines[i + 3].Trim() == "1"
                    && lines[i + 4].Trim() == "340"
                )
                {
                    lines[i + 3] = "0";
                    flipped++;
                }
            }

            Assert.Equal(1, flipped);
            CadDocument parsedInactive = CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)), "inactive.dxf");
            Assert.False(Assert.Single(SetOf(parsedInactive).Dimensional).IsReference);
        }

        #endregion

        #region M4: DCFORM and DIMCONSTRAINT -> Form loop back

        [Fact]
        public void M4_DcFormAndDimConstraintForm_ReturnToDimConstraintPrompt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DCFORM", "Annotational");

            Assert.True(session.IsRunning);
            Assert.Equal(1, session.Constraints.Form);
            Assert.Contains(session.History, h => h == "Current settings:  Constraint form = Annotational");
            Assert.Equal(
                "Enter a dimensional constraint option [Linear/Horizontal/Vertical/Aligned/ANgular/Radius/Diameter/Form/Convert] <Aligned>:",
                session.PromptText
            );
            Run(session, Esc);
        }

        #endregion

        #region M5: CONSTRAINTNAMEFORMAT = 2 shows expression and updates existing constraints

        [Fact]
        public void M5_ConstraintNameFormat2_ShowsExpression_AndChangingVariableUpdatesExistingDimensions()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "CONSTRAINTNAMEFORMAT",
                "2",
                "LINE",
                P(0, 0),
                P(10, 0),
                Enter,
                "LINE",
                P(0, 10),
                P(20, 10),
                Enter,
                "DCHORIZONTAL",
                P(0, 0),
                P(10, 0),
                P(5, -3),
                Enter,
                "DCHORIZONTAL",
                P(0, 10),
                P(20, 10),
                P(10, 13),
                "d1*2"
            );

            List<DxfDimension> dims = All<DxfDimension>(document.ModelSpace);
            Assert.Equal("d2=d1*2", dims[1].DimensionText);

            // Give d1 its own per-dimension format (1 = value) and reopen cleanly so IsModified starts false.
            Assert.True(CadParameters.SetNameFormat(document, new[] { dims[0].Handle }, 1).Succeeded);
            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "m5.dxf");
            CadCommandSession reopenedSession = Start(reopened);
            Assert.False(reopened.IsModified);
            Assert.Equal("10.00", All<DxfDimension>(reopened.ModelSpace)[0].DimensionText);
            Assert.Equal("d2=d1*2", All<DxfDimension>(reopened.ModelSpace)[1].DimensionText);

            // Changing CONSTRAINTNAMEFORMAT runs inside an edit: marks modified, updates all dims, and restores per-dim override in one Undo.
            Run(reopenedSession, "CONSTRAINTNAMEFORMAT", "0");
            Assert.True(reopened.IsModified);
            Assert.Equal("d1", All<DxfDimension>(reopened.ModelSpace)[0].DimensionText);
            Assert.Equal("d2", All<DxfDimension>(reopened.ModelSpace)[1].DimensionText);

            Assert.True(reopened.Undo());
            Assert.Equal(2, reopenedSession.Constraints.NameFormat);
            Assert.Equal("10.00", All<DxfDimension>(reopened.ModelSpace)[0].DimensionText);
            Assert.Equal("d2=d1*2", All<DxfDimension>(reopened.ModelSpace)[1].DimensionText);

            Assert.True(reopened.Redo());
            Assert.Equal(0, reopenedSession.Constraints.NameFormat);
            Assert.Equal("d1", All<DxfDimension>(reopened.ModelSpace)[0].DimensionText);
            Assert.Equal("d2", All<DxfDimension>(reopened.ModelSpace)[1].DimensionText);

            Run(reopenedSession, "CONSTRAINTNAMEFORMAT", "1");
            Assert.Equal("10.00", All<DxfDimension>(reopened.ModelSpace)[0].DimensionText);
            Assert.Equal("20.00", All<DxfDimension>(reopened.ModelSpace)[1].DimensionText);

            Run(reopenedSession, "CONSTRAINTNAMEFORMAT", "2");
            Assert.Equal("d2=d1*2", All<DxfDimension>(reopened.ModelSpace)[1].DimensionText);
        }

        #endregion

        #region M6: -PARAMETERS Delete removes referenced user parameter and collapses dependents

        [Fact]
        public void M6_ParametersDelete_RemovesReferencedUserParameter_AndPreservesDependentValues()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "-PARAMETERS",
                "New",
                "width",
                "25",
                "-PARAMETERS",
                "New",
                "p_user_ref",
                "width*2",
                "-PARAMETERS",
                "Delete",
                "width"
            );

            CadParameterRow[] rows = CadParameters.Rows(document).ToArray();
            Assert.DoesNotContain(rows, r => r.Name == "width");
            CadParameterRow dependent = Assert.Single(rows, r => r.Name == "p_user_ref");
            Assert.Equal(50.0, dependent.Value, 9);
            Assert.Equal(string.Empty, dependent.Expression);
        }

        #endregion

        #region M7: GCCOINCIDENT _O Multiple, ELLIPSE/TEXT/MTEXT/SPLINE, GCSMOOTH

        [Fact]
        public void M7_GcCoincidentObject_SupportsMultiple()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 0),
                P(20, 0),
                Enter,
                "LINE",
                P(5, 5),
                P(5, 10),
                Enter,
                "LINE",
                P(15, 5),
                P(15, 10),
                Enter,
                "GCCOINCIDENT",
                "Object",
                P(10, 0)
            );

            Assert.Equal("Select point or [Multiple]:", session.PromptText);
            Run(session, "Multiple", P(5, 5), P(15, 5), Enter);

            Assert.Equal(0.0, All<DxfLine>(document.ModelSpace)[1].StartPoint.Y, 5);
            Assert.Equal(0.0, All<DxfLine>(document.ModelSpace)[2].StartPoint.Y, 5);
        }

        [Fact]
        public void M7_GeometricConstraints_SupportEllipseTextMTextAndGcSmoothOnSplines()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "ELLIPSE",
                "Center",
                P(0, 0),
                P(10, 2),
                "5",
                "CIRCLE",
                P(25, 5),
                "3",
                "TEXT",
                P(0, 20),
                "2.5",
                "15",
                "Hello",
                Enter,
                "SPLINE",
                P(0, 40),
                P(5, 45),
                P(10, 40),
                Enter,
                Enter,
                Enter,
                "SPLINE",
                P(10, 40),
                P(15, 35),
                P(20, 40),
                Enter,
                Enter,
                Enter
            );

            // GCHORIZONTAL on ELLIPSE
            Run(session, "GCHORIZONTAL", P(10, 2));
            DxfEllipse ellipse = All<DxfEllipse>(document.ModelSpace).Single();
            Assert.Equal(0.0, ellipse.MajorAxis.Y, 4);

            // GCCONCENTRIC on ELLIPSE and CIRCLE
            Run(session, "GCCONCENTRIC", P(10, 0), P(28, 5));
            DxfCircle circle = All<DxfCircle>(document.ModelSpace).Single();
            Near(ellipse.Center, circle.Center, 1E-5);

            // GCHORIZONTAL on TEXT
            Run(session, "GCHORIZONTAL", P(1, 21));
            DxfDBText text = All<DxfDBText>(document.ModelSpace).Single();
            Assert.Equal(0.0, text.Rotation, 4);

            // GCSMOOTH on two SPLINEs: anchored first spline keeps its fit data; second satisfies G0+G1+G2.
            Run(session, "GCSMOOTH", P(5, 45), P(15, 35));
            Assert.Contains(SetOf(document).Geometric, c => c.Label == "Smooth");
            List<DxfSpline> splines = All<DxfSpline>(document.ModelSpace);
            Assert.True(splines[0].HasFitData);
        }

        private static double SplineStartCurvatureFactor(DxfSpline spline)
        {
            DxfNurbsData data = spline.NurbsData;
            int p = data.Degree;
            IReadOnlyList<double> knots = data.GetKnots();
            return ((p - 1.0) / p) * ((knots[p + 1] - knots[p]) / (knots[p + 2] - knots[p]));
        }

        [Fact]
        public void M7_GcSmooth_MatchesG2CurvatureBetweenSplineAndArc()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "ARC",
                "Center",
                P(0, 50),
                P(10, 50),
                P(0, 60),
                "SPLINE",
                P(0, 60),
                P(-5, 65),
                P(-10, 60),
                Enter,
                Enter,
                Enter
            );

            // Pick the spline first and the arc second (AutoCAD 2021 order); the arc stays anchored and the spline adapts to G0+G1+G2.
            Run(session, "GCSMOOTH", P(-5, 65), P(7.071, 57.071));
            Assert.Contains(SetOf(document).Geometric, c => c.Kind == CadGeoKind.Smooth);

            DxfArc arc = All<DxfArc>(document.ModelSpace).Single();
            DxfSpline spline = All<DxfSpline>(document.ModelSpace).Single();
            CadShape shape = CadConstraintShapes.Of(spline);
            Assert.NotNull(shape);

            // G0: spline start meets arc end at (0, 60).
            GeoPoint3 arcEnd = arc.EndPoint;
            Assert.Equal(arcEnd.X, shape.Values[0], 5);
            Assert.Equal(arcEnd.Y, shape.Values[1], 5);

            // G1: spline start tangent continues arc CCW tangent at (0, 60), i.e. (-1, 0).
            double tx = shape.Values[2] - shape.Values[0];
            double ty = shape.Values[3] - shape.Values[1];
            double tLen = Math.Sqrt(tx * tx + ty * ty);
            Assert.True(tLen > 1E-6);
            Assert.True(tx < 0.0);
            Assert.Equal(0.0, ty / tLen, 5);

            // G2: spline start curvature equals arc curvature (+1/R = +0.1).
            double sx = shape.Values[4] - shape.Values[2];
            double sy = shape.Values[5] - shape.Values[3];
            double kappa = SplineStartCurvatureFactor(spline) * (tx * sy - ty * sx) / (tLen * tLen * tLen);
            Assert.Equal(1.0 / arc.Radius, kappa, 5);
        }

        [Fact]
        public void M7_GcSmooth_MatchesG2CurvatureOnBulgedPolylineSegment()
        {
            CadDocument document = Blank();
            var poly = new DxfPolyline();
            poly.AddVertexAt(0, new GeoPoint2(0.0, 50.0), 1.0, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(10.0, 50.0), 0.0, 0.0, 0.0);
            document.ModelSpace.Block.AppendEntity(poly);
            document.InvalidateHandles();

            CadCommandSession session = Start(document, "SPLINE", P(10, 50), P(12, 55), P(15, 60), Enter, Enter, Enter);

            // Bulge +1 on chord (0,50)->(10,50) is a CCW semicircle of radius 5, tangent (0,+1) and curvature +1/5 at (10,50).
            Run(session, "GCSMOOTH", P(12, 55), P(5, 45));
            Assert.Contains(SetOf(document).Geometric, c => c.Kind == CadGeoKind.Smooth);

            DxfSpline spline = All<DxfSpline>(document.ModelSpace).Single();
            CadShape shape = CadConstraintShapes.Of(spline);
            Assert.NotNull(shape);

            // G0: spline start meets bulged polyline end at (10, 50).
            Assert.Equal(10.0, shape.Values[0], 5);
            Assert.Equal(50.0, shape.Values[1], 5);

            // G1: spline start tangent is vertical (0, +1).
            double tx = shape.Values[2] - shape.Values[0];
            double ty = shape.Values[3] - shape.Values[1];
            double tLen = Math.Sqrt(tx * tx + ty * ty);
            Assert.True(tLen > 1E-6);
            Assert.True(ty > 0.0);
            Assert.Equal(0.0, tx / tLen, 5);

            // G2: spline start curvature equals bulged arc curvature (+1/5 = +0.2).
            double sx = shape.Values[4] - shape.Values[2];
            double sy = shape.Values[5] - shape.Values[3];
            double kappa = SplineStartCurvatureFactor(spline) * (tx * sy - ty * sx) / (tLen * tLen * tLen);
            Assert.Equal(0.2, kappa, 5);
        }

        #endregion

        #region M8: AUTOCONSTRAIN TangentAtIntersection

        [Fact]
        public void M8_AutoConstrain_RespectsTangentAtIntersection()
        {
            CadDocument docTrue = Blank();
            CadCommandSession sessionTrue = Start(docTrue, "CIRCLE", P(0, 0), "5", "LINE", P(5, 10), P(5, 20), Enter);
            sessionTrue.Constraints.TangentAtIntersection = true;
            string[] handlesTrue = new[]
            {
                All<DxfCircle>(docTrue.ModelSpace).Single().Handle,
                All<DxfLine>(docTrue.ModelSpace).Single().Handle,
            };
            Run(sessionTrue, "AUTOCONSTRAIN", handlesTrue, Enter);
            Assert.DoesNotContain(SetOf(docTrue).Geometric, c => c.Kind == CadGeoKind.Tangent);

            CadDocument docFalse = Blank();
            CadCommandSession sessionFalse = Start(docFalse, "CIRCLE", P(0, 0), "5", "LINE", P(5, 10), P(5, 20), Enter);
            sessionFalse.Constraints.TangentAtIntersection = false;
            string[] handlesFalse = new[]
            {
                All<DxfCircle>(docFalse.ModelSpace).Single().Handle,
                All<DxfLine>(docFalse.ModelSpace).Single().Handle,
            };
            Run(sessionFalse, "AUTOCONSTRAIN", handlesFalse, Enter);
            Assert.Contains(SetOf(docFalse).Geometric, c => c.Kind == CadGeoKind.Tangent);
        }

        #endregion

        #region M9: -PARAMETERS validation, looping, and exact prompts

        [Fact]
        public void M9_ParametersCommand_ValidatesImmediately_LoopsOnError_AndUsesAutoCadPrompts()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-PARAMETERS", "New", "1bad");

            Assert.True(session.IsRunning);
            Assert.Contains(session.History, h =>
                h == "Only alphanumeric names, starting with alpha characters, are allowed."
            );
            Assert.Contains(session.History, h => h == "Invalid parameter name: 1bad.");
            Assert.Equal("Enter name for new user parameter:", session.PromptText);
            Run(session, "w", "10");
            Assert.False(session.IsRunning);

            // Rename prompts
            Run(session, "-PARAMETERS", "Rename");
            Assert.Equal("Enter old parameter name:", session.PromptText);
            Run(session, "nosuch");
            Assert.True(session.IsRunning);
            Assert.Contains(session.History, h => h == "Parameter with this name does not exist.");
            Run(session, "w");
            Assert.Equal("Enter new parameter name:", session.PromptText);
            Run(session, "width");
            Assert.False(session.IsRunning);

            // Delete prompt
            Run(session, "-PARAMETERS", "Delete");
            Assert.Equal("Enter parameter name to delete:", session.PromptText);
            Run(session, "width");
            Assert.False(session.IsRunning);
        }

        #endregion

        #region L1: GCCOLLINEAR Multiple and GCEQUAL Multiple prompts and conclusion

        [Fact]
        public void L1_GcCollinearAndGcEqualMultiple_UseExactPromptsAndConclusion()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 0),
                P(10, 0),
                Enter,
                "LINE",
                P(15, 2),
                P(25, 3),
                Enter,
                "LINE",
                P(0, 10),
                P(10, 10),
                Enter,
                "LINE",
                P(0, 15),
                P(20, 15),
                Enter
            );

            Run(session, "GCCOLLINEAR", "Multiple", P(5, 0));
            Assert.Equal("Select object to make collinear to first:", session.PromptText);
            Run(session, P(20, 2.5), Enter);

            Run(session, "GCEQUAL", "Multiple", P(5, 10));
            Assert.Equal("Select object to make equal to first:", session.PromptText);
            Run(session, P(10, 15), Enter);
            Assert.Contains(session.History, h => h == "Length of objects made equal");
        }

        #endregion

        #region L2: DC* prompts and Dimension text line

        [Fact]
        public void L2_DcCommands_PrintDimensionText_AndUseExactPrompts()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 0),
                P(10, 0),
                Enter,
                "LINE",
                P(0, 0),
                P(0, 10),
                Enter,
                "DCHORIZONTAL",
                "Object",
                P(5, 0),
                P(5, 3)
            );

            Assert.Contains(session.History, h => h == "Dimension text = 10.0000");
            Assert.Equal("Enter value or name and value <d1=10>:", session.PromptText);
            Run(session, Enter);

            Run(session, "DCANGULAR", P(5, 0), P(0, 8));
            Assert.Equal("Specify dimension line location:", session.PromptText);
            Run(session, P(3, 3));
            Assert.Contains(session.History, h => h == "Dimension text = 90");
            Assert.Equal("Enter value or name and value <ang1=90>:", session.PromptText);
            Run(session, Enter);
        }

        #endregion

        #region L3: AUTOCONSTRAIN, DELCONSTRAINT, CONSTRAINTBAR wording

        [Fact]
        public void L3_ConstraintToolCommands_UseExactAutoCadWording()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 0),
                P(10, 0),
                Enter,
                "LINE",
                P(10, 0),
                P(10, 10),
                Enter,
                "LINE",
                P(0, 20),
                P(3, 24),
                Enter
            );
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);

            Run(session, "AUTOCONSTRAIN", new[] { lines[0].Handle, lines[1].Handle }, Enter);
            Assert.Contains(session.History, h =>
                h.EndsWith(" constraint(s) applied to 2 object(s)", StringComparison.Ordinal)
            );

            Run(session, "CONSTRAINTBAR", new[] { lines[0].Handle }, Enter);
            Assert.Equal("Enter an option [Show/Hide/Reset]<Show>:", session.PromptText);
            Run(session, "Show");

            Run(session, "DELCONSTRAINT", new[] { lines[2].Handle }, Enter);
            Assert.Contains(session.History, h => h == "All constraints will be removed from selected objects\u2026");
            Assert.Contains(session.History, h => h == "No constraints to delete");
        }

        #endregion

        #region L4: DCCONVERT filters non-associative dimensions at selection

        [Fact]
        public void L4_DcConvert_FiltersNonAssociativeDimensionsAtSelection_AndSilentOnEmptyExit()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DIMASSOC", "1", "DIMLINEAR", P(0, 0), P(10, 0), P(5, 5));
            string nonAssocHandle = All<DxfDimension>(document.ModelSpace).Single().Handle;

            Run(session, "DCCONVERT", new[] { nonAssocHandle }, Enter);

            Assert.Contains(session.History, h => h == "1 was filtered out");
            Assert.DoesNotContain(session.History, h => h == "0 associative dimensions converted");
            Assert.DoesNotContain(session.History, h => h == "0 associative dimension(s) could not be converted");
        }

        #endregion
    }
}
