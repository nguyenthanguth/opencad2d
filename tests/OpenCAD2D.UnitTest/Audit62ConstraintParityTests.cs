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
        public void H8a_ConstraintInfer_InfersGeometricConstraintsWhenDrawing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CONSTRAINTINFER", "1");
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(10, 0), P(10, 10), Enter);

            CadConstraintSet set = SetOf(document);
            Assert.Contains(set.Geometric, c => c.Kind == CadGeoKind.Horizontal);
            Assert.Contains(set.Geometric, c => c.Kind == CadGeoKind.Vertical);
            Assert.Contains(set.Geometric, c => c.Kind == CadGeoKind.Coincident);
        }

        [Fact]
        public void H8b_DynConstraintModeZero_HidesDynamicConstraints_AndConstraintLayerNeverPlots()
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
            string dimHandle = SetOf(document).Dimensional.Single().DimensionHandle;

            // Even when DYNCONSTRAINTMODE = 1, items on *ADSK_CONSTRAINTS must be marked IsNotPlotted.
            DisplayList2 visibleList = new DisplayBuilder(document.Database, document).Build(
                document.ModelSpace.Block,
                true
            );
            List<DisplayItem2> dimItems = visibleList.Items.Where(i => i.Handle == dimHandle).ToList();
            Assert.NotEmpty(dimItems);
            Assert.All(dimItems, i => Assert.True(i.IsNotPlotted));

            // When DYNCONSTRAINTMODE = 0, dynamic constraints are hidden on screen.
            Run(session, "DYNCONSTRAINTMODE", "0");
            DisplayList2 hiddenList = new DisplayBuilder(document.Database, document).Build(
                document.ModelSpace.Block,
                true
            );
            Assert.DoesNotContain(hiddenList.Items, i => i.Handle == dimHandle);
        }

        [Fact]
        public void H8c_ParameterCopyMode_ControlsWhetherCopyDuplicatesConstraintsAndParameters()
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

            // PARAMETERCOPYMODE = 0: COPY does not duplicate d1.
            Run(session, "PARAMETERCOPYMODE", "0");
            Run(session, "COPY", new[] { lineHandle }, Enter, P(0, 0), P(0, 20), Enter);
            Assert.Single(SetOf(document).Dimensional);

            // PARAMETERCOPYMODE = 1: COPY duplicates constraint as d2.
            Run(session, "PARAMETERCOPYMODE", "1");
            Run(session, "COPY", new[] { lineHandle }, Enter, P(0, 0), P(0, 40), Enter);
            CadConstraintSet after = SetOf(document);
            Assert.Equal(2, after.Dimensional.Count);
            Assert.Contains(after.Parameters, p => p.Name == "d2");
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
        public void H9c_ReadDimension_PreservesIsReferenceFlagFromDxf()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 0), Enter, "DCHORIZONTAL", P(0, 0), P(10, 0), P(5, 3), Enter);
            // Flip the constraint's second group 290 (active flag) from 1 to 0 in DXF to simulate an AutoCAD Reference constraint.
            CadConstraints.Work work = CadConstraints.Open(document, document.ModelSpace);
            work.Set.Dimensional[0].IsReference = true;
            CadConstraints.Write(work);

            CadDocument again = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "ref.dxf");
            CadConstraintSet readBack = SetOf(again);
            Assert.Null(readBack.Refusal);
            Assert.True(Assert.Single(readBack.Dimensional).IsReference);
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

            Run(session, "CONSTRAINTNAMEFORMAT", "0");
            Assert.Equal("d1", dims[0].DimensionText);
            Assert.Equal("d2", dims[1].DimensionText);

            Run(session, "CONSTRAINTNAMEFORMAT", "1");
            Assert.Equal("10.00", dims[0].DimensionText);
            Assert.Equal("20.00", dims[1].DimensionText);

            Run(session, "CONSTRAINTNAMEFORMAT", "2");
            Assert.Equal("d2=d1*2", dims[1].DimensionText);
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

            // GCSMOOTH on two SPLINEs
            Run(session, "GCSMOOTH", P(5, 45), P(15, 35));
            Assert.Contains(SetOf(document).Geometric, c => c.Label == "Smooth");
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
