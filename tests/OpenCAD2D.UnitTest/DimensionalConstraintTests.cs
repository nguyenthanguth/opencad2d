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
    /// Dimensional constraints (DCLINEAR and the others, DCCONVERT), the parameters they make (d1, rad1, ang1) and the user
    /// parameters of -PARAMETERS, and how an edit of constrained objects carries the others with it or is taken back.
    /// </summary>
    public class DimensionalConstraintTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadConstraintSet SetOf(CadDocument document) =>
            CadConstraints.Open(document, document.ModelSpace).Set;

        private static DxfLine LineAt(CadDocument document, int index) => All<DxfLine>(document.ModelSpace)[index];

        /// <summary>A line from (0, 0) to (10, 1) with a horizontal distance of 10 (d1), its line drawn through (5, 4).</summary>
        private static CadDocument LineOfTen(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Start(
                document,
                "LINE",
                P(0, 0),
                P(10, 1),
                Enter,
                "DCHORIZONTAL",
                P(0, 0),
                P(10, 1),
                P(5, 4),
                Enter
            );
            return document;
        }

        private static CadEditResult Edit(CadDocument document, string handle, Action<DxfEntity> change) =>
            document.ApplyEdit("GRIP", new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle) }, s =>
                change(document.FindEntity(handle))
            );

        [Fact]
        public void DcHorizontal_MakesAParameterAndADimensionOnAutoCadsHiddenLayer()
        {
            CadDocument document = LineOfTen(out _);

            CadConstraintSet set = SetOf(document);
            CadDimConstraint dim = Assert.Single(set.Dimensional);
            Assert.Equal(CadDimKind.Horizontal, dim.Kind);
            Assert.Equal("d1", dim.Name);
            Assert.True(dim.Dynamic);
            Assert.Equal(10.0, set.Parameter("d1").Value, 9);
            Assert.False(set.Parameter("d1").IsUser);

            DxfDimension shown = Assert.IsAssignableFrom<DxfDimension>(document.FindEntity(dim.DimensionHandle));
            Assert.Equal("*ADSK_CONSTRAINTS", shown.Layer);
            Assert.StartsWith("d1=10", shown.DimensionText, StringComparison.Ordinal);
            string text = document.Database.ToText();
            Assert.Contains("ACDBASSOCVARIABLE", text, StringComparison.Ordinal);
            Assert.Contains("ACDBASSOCVALUEDEPENDENCY", text, StringComparison.Ordinal);
            Assert.Contains("ASSOCDIMDEPENDENCYBODY", text, StringComparison.Ordinal);
            Assert.Contains("AcDistanceConstraint", text, StringComparison.Ordinal);
            AssertReopens(document);
        }

        [Fact]
        public void TheDimensionalConstraintsOfAFile_AreReadBack_WithTheirNamesAndValues()
        {
            CadDocument document = LineOfTen(out _);
            CadDocument again = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "again.dxf");

            CadConstraintSet set = SetOf(again);
            Assert.Null(set.Refusal);
            CadDimConstraint dim = Assert.Single(set.Dimensional);
            Assert.Equal(CadDimKind.Horizontal, dim.Kind);
            Assert.Equal("d1", dim.Name);
            Assert.Equal(10.0, set.Parameter("d1").Value, 9);
            Assert.NotNull(again.FindEntity(dim.DimensionHandle));
        }

        [Fact]
        public void ANewValueOfAParameter_StretchesTheLineToIt()
        {
            CadDocument document = LineOfTen(out CadCommandSession session);

            CadEditResult result = CadParameters.Edit(document, "d1", "20");

            Assert.True(result.Succeeded, result.Message);
            DxfLine line = LineAt(document, 0);
            Near(new GeoPoint3(0, 0, 0), line.StartPoint, 1E-6);
            Assert.Equal(20.0, line.EndPoint.X, 6);
            Assert.Equal(1.0, line.EndPoint.Y, 5);
            CadDimConstraint dim = SetOf(document).Dimensional[0];
            Assert.StartsWith(
                "d1=20",
                ((DxfDimension)document.FindEntity(dim.DimensionHandle)).DimensionText,
                StringComparison.Ordinal
            );
            Assert.True(document.Undo());
            Assert.Equal(10.0, LineAt(document, 0).EndPoint.X, 6);
        }

        [Fact]
        public void AnExpressionNamingAnotherParameter_FollowsItWhenItChanges()
        {
            CadDocument document = LineOfTen(out _);
            Assert.True(CadParameters.New(document, "up1", "d1*2+3").Succeeded);

            Assert.Equal(23.0, CadParameters.Rows(document).Single(r => r.Name == "up1").Value, 9);
            Assert.True(CadParameters.Edit(document, "d1", "20").Succeeded);

            Assert.Equal(43.0, CadParameters.Rows(document).Single(r => r.Name == "up1").Value, 9);
            Assert.True(CadParameters.Rows(document).Single(r => r.Name == "up1").IsUser);
        }

        [Fact]
        public void ADimensionDrivenByAnotherParameter_IsSolvedWithIt()
        {
            CadDocument document = Blank();
            Start(
                document,
                "LINE",
                P(0, 0),
                P(10, 0),
                Enter,
                "LINE",
                P(0, 20),
                P(5, 20),
                Enter,
                "DCHORIZONTAL",
                P(0, 0),
                P(10, 0),
                P(5, 4),
                Enter,
                "DCHORIZONTAL",
                P(0, 20),
                P(5, 20),
                P(2, 24),
                "d2=d1/2"
            );

            Assert.Equal(5.0, SetOf(document).Parameter("d2").Value, 9);
            Assert.True(CadParameters.Edit(document, "d1", "30").Succeeded);

            DxfLine second = LineAt(document, 1);
            Assert.Equal(15.0, second.EndPoint.X - second.StartPoint.X, 6);
        }

        [Fact]
        public void AnExpressionThatCannotBeWorkedOut_IsRefusedAndNothingChanges()
        {
            CadDocument document = LineOfTen(out _);
            string before = document.Database.ToText();

            CadEditResult result = CadParameters.Edit(document, "d1", "nothing*2");

            Assert.False(result.Succeeded);
            Assert.Contains("nothing", result.Message, StringComparison.Ordinal);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void TheParametersOfTheCommandLine_ListNewEditRenameAndDeleteAsAutoCadsDo()
        {
            CadDocument document = LineOfTen(out CadCommandSession session);

            Run(session, "-PARAMETERS", "New", "up1", "d1*2+3");
            Run(session, "-PARAMETERS", "?");
            Assert.Contains(session.History, h =>
                h == "Parameter: d1           Expression: 10                    Value: 10.0000"
            );
            Assert.Contains(session.History, h =>
                h == "Parameter: up1          Expression: d1*2+3                Value: 23.0000"
            );

            Run(session, "-PARAMETERS", "Edit", "d1");
            Assert.Contains(session.History, h => h == "Old Expression = 10, Value = 10.0000");
            Run(session, "20");
            Assert.Equal(20.0, LineAt(document, 0).EndPoint.X, 6);

            Run(session, "-PARAMETERS", "Rename", "up1", "twice");
            Assert.Equal("d1*2+3", SetOf(document).Parameter("twice").Expression);

            Run(session, "-PARAMETERS", "Delete", "twice");
            Assert.Null(SetOf(document).Parameter("twice"));
        }

        [Fact]
        public void ADimensionalParameter_CannotBeDeletedWhileItsConstraintStands()
        {
            CadDocument document = LineOfTen(out _);

            CadEditResult result = CadParameters.Delete(document, "d1");

            Assert.False(result.Succeeded);
            Assert.NotNull(SetOf(document).Parameter("d1"));
        }

        [Fact]
        public void ATypedValue_ChangesTheLineAtOnce()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 1), Enter, "DCALIGNED", P(0, 0), P(10, 1), P(5, 8), "d1=25");

            DxfLine line = LineAt(document, 0);
            Assert.Equal(25.0, line.Length, 6);
            Near(new GeoPoint3(0, 0, 0), line.StartPoint, 1E-6);
            Assert.Equal(25.0, SetOf(document).Parameter("d1").Value, 9);
        }

        [Fact]
        public void DcRadiusAndDcDiameter_ResizeCircles_WithTheNamesAutoCadGives()
        {
            CadDocument document = Blank();
            Start(document, "CIRCLE", P(0, 0), "4", "CIRCLE", P(30, 0), "4");
            Start(document, "DCRADIUS", P(4, 0), P(8, 4), "rad1=6");
            Start(document, "DCDIAMETER", P(34, 0), P(38, 4), Enter);

            List<DxfCircle> circles = All<DxfCircle>(document.ModelSpace);
            Assert.Equal(6.0, circles[0].Radius, 6);
            Assert.Equal(4.0, circles[1].Radius, 6);
            CadConstraintSet set = SetOf(document);
            Assert.Equal(new[] { "rad1", "dia1" }, set.Parameters.Select(p => p.Name).ToArray());
            Assert.Equal(8.0, set.Parameter("dia1").Value, 9);
            Assert.Equal(CadDimKind.Radius, set.Dimensional[0].Kind);
            Assert.Equal(CadDimKind.Diameter, set.Dimensional[1].Kind);
            AssertReopens(document);
        }

        [Fact]
        public void DcAngular_MeasuresTheTurnFromTheFirstLineToTheSecond_AndAFiftyTurnsTheSecond()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(60, 0), P(70, 2), Enter, "LINE", P(60, 0), P(66, 8), Enter);
            Start(document, "DCANGULAR", P(65, 1), P(63, 4), P(64, 3), Enter);

            CadConstraintSet set = SetOf(document);
            CadDimConstraint dim = Assert.Single(set.Dimensional);
            Assert.Equal(CadDimKind.Angular, dim.Kind);
            Assert.Equal("ang1", dim.Name);
            Assert.Equal(41.8201698801, set.Parameter("ang1").Value, 6);

            Assert.True(CadParameters.Edit(document, "ang1", "50").Succeeded);

            DxfLine a = LineAt(document, 0);
            DxfLine b = LineAt(document, 1);
            double turn =
                Math.Atan2(b.EndPoint.Y - b.StartPoint.Y, b.EndPoint.X - b.StartPoint.X)
                - Math.Atan2(a.EndPoint.Y - a.StartPoint.Y, a.EndPoint.X - a.StartPoint.X);
            Assert.Equal(50.0, turn * 180.0 / Math.PI, 5);
            Near(new GeoPoint3(70, 2, 0), a.EndPoint, 1E-5);
        }

        [Fact]
        public void TheAnnotationalForm_DrawsTheDimensionOnTheCurrentLayer()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", P(0, 0), P(10, 1), Enter, "CCONSTRAINTFORM", "1");
            Run(session, "DCHORIZONTAL", P(0, 0), P(10, 1), P(5, 4), Enter);

            CadDimConstraint dim = Assert.Single(SetOf(document).Dimensional);
            Assert.False(dim.Dynamic);
            Assert.Equal("0", document.FindEntity(dim.DimensionHandle).Layer);
            Assert.False(document.Database.LayerTable.Has("*ADSK_CONSTRAINTS"));
        }

        [Fact]
        public void ADimensionThatRepeatsTheOthers_IsRefusedAsOverConstraining()
        {
            CadDocument document = LineOfTen(out CadCommandSession session);
            Run(session, "DCHORIZONTAL", P(1, 0.1), P(9, 0.9), P(5, 6), Enter);

            Assert.Single(SetOf(document).Dimensional);
            Assert.Contains(session.History, h => h.Contains("over-constrain", StringComparison.Ordinal));
        }

        [Fact]
        public void DimConstraint_ShowsTheFormAndAsksWhichDimension()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DIMCONSTRAINT");

            Assert.Contains(session.History, h => h == "Current settings:  Constraint form = Dynamic");
            Assert.Equal(
                "Enter a dimensional constraint option [Linear/Horizontal/Vertical/Aligned/ANgular/Radius/Diameter/Form/Convert] <Aligned>:",
                session.PromptText
            );
        }

        [Fact]
        public void DcForm_SetsTheFormTheNextDimensionsAreMadeIn()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DCFORM");

            Assert.Equal("Enter constraint form [Annotational/Dynamic] <Dynamic>:", session.PromptText);
            Run(session, "Annotational");
            Assert.Equal(1, session.Constraints.Form);
        }

        #region An edit of constrained objects

        [Fact]
        public void ADraggedEnd_KeepsItsNewPlace_AndTranslatesTheOtherEndToKeepTheDimension()
        {
            CadDocument document = LineOfTen(out _);
            string handle = LineAt(document, 0).Handle;

            CadEditResult result = Edit(document, handle, e => ((DxfLine)e).EndPoint = new GeoPoint3(15, 4, 0));

            Assert.True(result.Succeeded, result.Message);
            DxfLine line = LineAt(document, 0);
            Near(new GeoPoint3(5, 0, 0), line.StartPoint, 1E-6);
            Near(new GeoPoint3(15, 4, 0), line.EndPoint, 1E-6);
        }

        [Fact]
        public void AMovedLine_CarriesTheLineJoinedToIt()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 0), Enter, "LINE", P(12, 3), P(20, 3), Enter);
            Start(document, "GCCOINCIDENT", P(10, 0), P(12, 3));
            string first = LineAt(document, 0).Handle;

            CadEditResult result = Edit(document, first, e =>
            {
                var line = (DxfLine)e;
                line.StartPoint = new GeoPoint3(5, 5, 0);
                line.EndPoint = new GeoPoint3(15, 5, 0);
            });

            Assert.True(result.Succeeded, result.Message);
            Near(new GeoPoint3(15, 5, 0), LineAt(document, 1).StartPoint, 1E-6);
            Assert.Contains(result.Records, r => r.Handle == LineAt(document, 1).Handle);
            Assert.Equal("GRIP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Near(new GeoPoint3(10, 0, 0), LineAt(document, 1).StartPoint, 1E-6);
        }

        [Fact]
        public void AMovedFixedLine_IsPutBackOntoItsFixedInfiniteLine()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 0), Enter, "GCFIX", "Object", P(5, 0));
            string handle = LineAt(document, 0).Handle;

            CadEditResult result = Edit(document, handle, e =>
            {
                var line = (DxfLine)e;
                line.StartPoint = new GeoPoint3(5, 5, 0);
                line.EndPoint = new GeoPoint3(15, 5, 0);
            });

            Assert.True(result.Succeeded, result.Message);
            Near(new GeoPoint3(5, 0, 0), LineAt(document, 0).StartPoint, 1E-6);
            Near(new GeoPoint3(15, 0, 0), LineAt(document, 0).EndPoint, 1E-6);
        }

        [Fact]
        public void ConstraintsNoPlaceMeets_TakeAnEditBack_WithConstraintsCannotBeSatisfied()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 1), Enter);
            string handle = LineAt(document, 0).Handle;

            // Two constraints that contradict each other, as a file from elsewhere may hold them.
            CadConstraints.Work work = CadConstraints.Open(document, document.ModelSpace);
            work.Take(handle);
            work.Set.Geometric.Add(
                new CadGeoConstraint(CadGeoKind.Horizontal, new[] { new CadRef(handle, -1, CadPart.Whole) })
            );
            work.Set.Geometric.Add(
                new CadGeoConstraint(CadGeoKind.Vertical, new[] { new CadRef(handle, -1, CadPart.Whole) })
            );
            document.ApplyEdit(
                "CONSTRAINT",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, CadConstraints.OwnProperty) },
                s => CadConstraints.Write(work)
            );
            string before = document.Database.ToText();

            CadEditResult result = Edit(document, handle, e => ((DxfLine)e).EndPoint = new GeoPoint3(12, 1, 0));

            Assert.False(result.Succeeded);
            Assert.Equal("Constraints cannot be satisfied.", result.Message);
            Assert.Equal(10.0, LineAt(document, 0).EndPoint.X, 9);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void AnErasedObject_TakesItsConstraintsAndTheirDimensionsWithIt()
        {
            CadDocument document = LineOfTen(out _);
            string handle = LineAt(document, 0).Handle;
            string dimension = SetOf(document).Dimensional[0].DimensionHandle;

            CadEditResult result = document.ApplyEdit(
                "ERASE",
                new[] { new CadEditRecord(CadEditRecordKind.Erased, handle) },
                s => document.FindEntity(handle).Erase()
            );

            Assert.True(result.Succeeded, result.Message);
            Assert.True(SetOf(document).IsEmpty);
            Assert.Null(document.FindEntity(dimension));
            Assert.DoesNotContain("AcDistanceConstraint", document.Database.ToText(), StringComparison.Ordinal);
        }

        #endregion

        #region AUTOCONSTRAIN, DELCONSTRAINT, bars

        [Fact]
        public void AutoConstrain_AppliesWhatTheObjectsNearlyMeet()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 0.05), Enter, "LINE", P(10.005, 0), P(10, 10), Enter);
            string a = LineAt(document, 0).Handle;
            string b = LineAt(document, 1).Handle;

            CadCommandSession session = Start(document, "AUTOCONSTRAIN");
            Assert.Equal("Select objects or [Settings]:", session.PromptText);
            Run(session, new[] { a, b }, Enter);

            CadConstraintSet set = SetOf(document);
            Assert.Contains(set.Geometric, c => c.Kind == CadGeoKind.Horizontal);
            Assert.Contains(set.Geometric, c => c.Kind == CadGeoKind.Vertical);
            Assert.Contains(set.Geometric, c => c.Kind == CadGeoKind.Coincident);
            Assert.Equal(0.0, LineAt(document, 0).EndPoint.Y - LineAt(document, 0).StartPoint.Y, 6);
            Near(LineAt(document, 0).EndPoint, LineAt(document, 1).StartPoint, 1E-6);
        }

        [Fact]
        public void AutoConstrain_LeavesOutWhatTheToleranceDoesNotReach()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 3), Enter);
            CadCommandSession session = Start(document, "AUTOCONSTRAIN");
            Run(session, new[] { LineAt(document, 0).Handle }, Enter);

            Assert.True(SetOf(document).IsEmpty);
        }

        [Fact]
        public void DelConstraint_RemovesEveryConstraintOfTheObjectsSelected()
        {
            CadDocument document = LineOfTen(out CadCommandSession session);
            Run(session, "GCHORIZONTAL", P(5, 1));
            string line = LineAt(document, 0).Handle;
            string dimension = SetOf(document).Dimensional[0].DimensionHandle;

            CadCommandSession again = Start(document, "DELCONSTRAINT");
            Assert.Contains(again.History, h => h == "All constraints will be removed from selected objects\u2026");
            Run(again, new[] { line }, Enter);

            Assert.True(SetOf(document).IsEmpty);
            Assert.Null(document.FindEntity(dimension));
            Assert.Contains(again.History, h => h.EndsWith("constraint(s) removed", StringComparison.Ordinal));
            Assert.Empty(LineAt(document, 0).GetPersistentReactorIds());
        }

        [Fact]
        public void ConstraintBars_ShowTheIconsOfSelectedObjects_UntilHiddenByConstraintBar()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 1), Enter, "GCHORIZONTAL", P(5, 0.5));
            string handle = LineAt(document, 0).Handle;
            CadConstraintSettings settings = new CadConstraintSettings();

            document.ConstraintBars.EndCommand();
            Assert.Empty(document.ConstraintBars.BarsFor(document.ModelSpace, new string[0], settings));
            CadConstraintBar bar = Assert.Single(
                document.ConstraintBars.BarsFor(document.ModelSpace, new[] { handle }, settings)
            );
            Assert.Equal(CadConstraintType.Horizontal, Assert.Single(bar.Icons).Type);
            Assert.Equal(Math.Sqrt(101.0) / 2.0, bar.X, 6);

            CadCommandSession session = Start(document, "CONSTRAINTBAR");
            Run(session, new[] { handle }, Enter);
            Assert.Equal("Enter an option [Show/Hide/Reset]<Show>:", session.PromptText);
            Run(session, "Hide");
            Assert.Empty(document.ConstraintBars.BarsFor(document.ModelSpace, new[] { handle }, settings));
            Assert.True(document.ConstraintBars.IsHidden(handle));

            Run(session, "CONSTRAINTBAR", new[] { handle }, Enter, "Show");
            Assert.Single(document.ConstraintBars.BarsFor(document.ModelSpace, new string[0], settings));
        }

        [Fact]
        public void ConstraintBar_ShowallAndHideall_EndCleanlyOnEmptyDrawingAndToggleBars()
        {
            CadDocument empty = Blank();
            CadCommandSession emptySession = Start(empty, "CONSTRAINTBAR", "_Showall", "CONSTRAINTBAR", "_Hideall");

            Assert.False(emptySession.IsRunning);
            Assert.DoesNotContain(emptySession.History, h => h.StartsWith("Unknown command", StringComparison.Ordinal));

            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 1), Enter, "GCHORIZONTAL", P(5, 0.5));
            string handle = LineAt(document, 0).Handle;
            var settings = new CadConstraintSettings();
            document.ConstraintBars.EndCommand();
            Assert.Empty(document.ConstraintBars.BarsFor(document.ModelSpace, new string[0], settings));

            CadCommandSession session = Start(document, "CONSTRAINTBAR", "Showall");
            Assert.False(session.IsRunning);
            Assert.Single(document.ConstraintBars.BarsFor(document.ModelSpace, new string[0], settings));

            Run(session, "CONSTRAINTBAR", "Hideall");
            Assert.False(session.IsRunning);
            Assert.Empty(document.ConstraintBars.BarsFor(document.ModelSpace, new[] { handle }, settings));
            Assert.True(document.ConstraintBars.IsHidden(handle));
        }

        [Fact]
        public void DcDisplay_ShowallAndHideall_EndCleanlyOnEmptyDrawingAndToggleDynamicConstraints()
        {
            CadDocument empty = Blank();
            CadCommandSession emptySession = Start(empty, "DCDISPLAY", "_Showall", "DCDISPLAY", "_Hideall");

            Assert.False(emptySession.IsRunning);
            Assert.DoesNotContain(emptySession.History, h => h.StartsWith("Unknown command", StringComparison.Ordinal));
            Assert.DoesNotContain(emptySession.History, h => h == "0 found");

            CadDocument document = LineOfTen(out CadCommandSession session);
            string dynamicHandle = SetOf(document).Dimensional[0].DimensionHandle;
            Assert.True(document.FindEntity(dynamicHandle).Visible);

            // An annotational constraint on a second line must stay visible when Hideall hides the dynamic ones.
            Run(session, "LINE", P(0, 10), P(10, 10), Enter, "CCONSTRAINTFORM", "1");
            Run(session, "DCHORIZONTAL", P(0, 10), P(10, 10), P(5, 14), Enter);
            string annotationalHandle = SetOf(document).Dimensional[1].DimensionHandle;
            Assert.True(document.FindEntity(annotationalHandle).Visible);

            Run(session, "DCDISPLAY", "Hideall");
            Assert.False(session.IsRunning);
            Assert.False(document.FindEntity(dynamicHandle).Visible);
            Assert.True(document.FindEntity(annotationalHandle).Visible);

            Assert.True(document.Undo());
            Assert.True(document.FindEntity(dynamicHandle).Visible);

            Run(session, "DCDISPLAY", "_Hideall");
            Assert.False(document.FindEntity(dynamicHandle).Visible);
            Assert.True(document.FindEntity(annotationalHandle).Visible);

            Run(session, "DCDISPLAY", "_Showall");
            Assert.False(session.IsRunning);
            Assert.True(document.FindEntity(dynamicHandle).Visible);
            Assert.True(document.FindEntity(annotationalHandle).Visible);
        }

        [Fact]
        public void DcDisplay_PromptsShowHideWithShowDefault_AndRefusesDisplay()
        {
            CadDocument document = LineOfTen(out CadCommandSession session);
            string line = LineAt(document, 0).Handle;
            string dynamicHandle = SetOf(document).Dimensional[0].DimensionHandle;
            Assert.True(document.FindEntity(dynamicHandle).Visible);

            Run(session, "DCDISPLAY", new[] { line }, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter an option [Show/Hide]<Show>:", session.PromptText);

            Run(session, "D");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid option keyword.", session.History.Last());
            Assert.Equal("Enter an option [Show/Hide]<Show>:", session.PromptText);

            Run(session, "Hide");
            Assert.False(session.IsRunning);
            Assert.False(document.FindEntity(dynamicHandle).Visible);

            Run(session, "DCDISPLAY", new[] { line }, Enter, "S");
            Assert.False(session.IsRunning);
            Assert.True(document.FindEntity(dynamicHandle).Visible);

            // Default on Enter is Show.
            Run(session, "DCDISPLAY", new[] { line }, Enter, "H");
            Assert.False(document.FindEntity(dynamicHandle).Visible);
            Run(session, "DCDISPLAY", new[] { line }, Enter, Enter);
            Assert.False(session.IsRunning);
            Assert.True(document.FindEntity(dynamicHandle).Visible);
        }

        [Fact]
        public void DcDisplay_AtOptionPrompt_AcceptsShowallAndHideall_ForAllDynamicConstraintsOfDrawing()
        {
            CadDocument document = LineOfTen(out CadCommandSession session);
            string line1 = LineAt(document, 0).Handle;
            string dim1 = SetOf(document).Dimensional[0].DimensionHandle;

            // A second dynamic constraint in model space (left unselected) and an annotational constraint.
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            Run(session, "DCHORIZONTAL", P(0, 10), P(10, 10), P(5, 14), Enter);
            string line2 = LineAt(document, 1).Handle;
            string dim2 = SetOf(document).Dimensional[1].DimensionHandle;

            Run(session, "LINE", P(0, 20), P(10, 20), Enter, "CCONSTRAINTFORM", "1");
            Run(session, "DCHORIZONTAL", P(0, 20), P(10, 20), P(5, 24), Enter, "CCONSTRAINTFORM", "0");
            string annotational = SetOf(document).Dimensional[2].DimensionHandle;

            // A dynamic constraint on Layout1 as well: AutoCAD 2021 toggles all dynamic constraints of the drawing.
            CadSpace layout = document.Spaces[1];
            document.CurrentSpace = layout;
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "DCHORIZONTAL", P(0, 0), P(10, 0), P(5, 3), Enter);
            string layoutDim = CadConstraints.Open(document, layout).Set.Dimensional[0].DimensionHandle;
            document.CurrentSpace = document.ModelSpace;

            Assert.True(document.FindEntity(dim1).Visible);
            Assert.True(document.FindEntity(dim2).Visible);
            Assert.True(document.FindEntity(annotational).Visible);
            Assert.True(document.FindEntity(layoutDim).Visible);

            // Selecting only line1 and answering Hideall at [Show/Hide]<Show>: ends the command and hides every dynamic constraint.
            Run(session, "DCDISPLAY", new[] { line1 }, Enter, "Hideall");
            Assert.False(session.IsRunning);
            Assert.False(document.FindEntity(dim1).Visible);
            Assert.False(document.FindEntity(dim2).Visible);
            Assert.False(document.FindEntity(layoutDim).Visible);
            Assert.True(document.FindEntity(annotational).Visible);

            // One undo step restores every space.
            Assert.True(document.Undo());
            Assert.True(document.FindEntity(dim1).Visible);
            Assert.True(document.FindEntity(dim2).Visible);
            Assert.True(document.FindEntity(layoutDim).Visible);

            // Hide only line1, then select only line2 and answer Showall: shows line1 as well.
            Run(session, "DCDISPLAY", new[] { line1 }, Enter, "Hide");
            Assert.False(document.FindEntity(dim1).Visible);
            Assert.True(document.FindEntity(dim2).Visible);

            Run(session, "DCDISPLAY", new[] { line2 }, Enter, "Showall");
            Assert.False(session.IsRunning);
            Assert.True(document.FindEntity(dim1).Visible);
            Assert.True(document.FindEntity(dim2).Visible);
            Assert.True(document.FindEntity(layoutDim).Visible);

            // Underscored forms and unambiguous prefixes work at the option prompt too.
            Run(session, "DCDISPLAY", new[] { line1 }, Enter, "_Hideall");
            Assert.False(session.IsRunning);
            Assert.False(document.FindEntity(dim1).Visible);
            Assert.False(document.FindEntity(dim2).Visible);
            Assert.False(document.FindEntity(layoutDim).Visible);

            Run(session, "DCDISPLAY", new[] { line1 }, Enter, "_Showall");
            Assert.False(session.IsRunning);
            Assert.True(document.FindEntity(dim1).Visible);
            Assert.True(document.FindEntity(dim2).Visible);
            Assert.True(document.FindEntity(layoutDim).Visible);

            Run(session, "DCDISPLAY", new[] { line1 }, Enter, "Hidea");
            Assert.False(session.IsRunning);
            Assert.False(document.FindEntity(dim1).Visible);
            Assert.False(document.FindEntity(dim2).Visible);

            Run(session, "DCDISPLAY", new[] { line1 }, Enter, "Showa");
            Assert.False(session.IsRunning);
            Assert.True(document.FindEntity(dim1).Visible);
            Assert.True(document.FindEntity(dim2).Visible);
        }

        [Fact]
        public void AnIconOfABar_CanBeDeleted_AsOneUndoStep()
        {
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(10, 1), Enter, "GCHORIZONTAL", P(5, 0.5));
            string handle = LineAt(document, 0).Handle;
            CadConstraintBar bar = document
                .ConstraintBars.BarsFor(document.ModelSpace, new[] { handle }, new CadConstraintSettings())
                .Single();

            CadEditResult result = document.ConstraintBars.Delete(document.ModelSpace, bar.Icons[0].Index);

            Assert.True(result.Succeeded, result.Message);
            Assert.True(SetOf(document).IsEmpty);
            Assert.True(document.Undo());
            Assert.Single(SetOf(document).Geometric);
        }

        [Fact]
        public void TheConstraintVariables_StartAsAutoCadStartsThem()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CCONSTRAINTFORM");
            Assert.Equal("Enter new value for CCONSTRAINTFORM <0>:", session.PromptText);
            Run(session, Esc);

            foreach (
                KeyValuePair<string, string> pair in new Dictionary<string, string>
                {
                    ["CONSTRAINTBARDISPLAY"] = "3",
                    ["CONSTRAINTNAMEFORMAT"] = "2",
                    ["CONSTRAINTBARMODE"] = "4095",
                    ["CONSTRAINTSOLVEMODE"] = "1",
                    ["PARAMETERCOPYMODE"] = "1",
                    ["CONSTRAINTINFER"] = "0",
                    ["DYNCONSTRAINTMODE"] = "1",
                }
            )
            {
                session = Start(document, pair.Key);
                Assert.Equal("Enter new value for " + pair.Key + " <" + pair.Value + ">:", session.PromptText);
                Run(session, Esc);
            }

            session = Start(document, "PARAMETERSSTATUS");
            Assert.Contains(session.History, h => h == "PARAMETERSSTATUS = 0 (read only)");
        }

        [Theory]
        [InlineData(200.0, 60.0, false, 100.0)]
        [InlineData(150.0, 25.0, true, 50.0)]
        [InlineData(100.0, 25.0, true, 50.0)]
        [InlineData(0.0, 25.0, true, 50.0)]
        [InlineData(-50.0, 25.0, true, 50.0)]
        [InlineData(50.0, 25.0, false, 100.0)]
        [InlineData(50.0, 80.0, false, 100.0)]
        [InlineData(150.0, 50.0, false, 100.0)]
        [InlineData(110.0, 200.0, false, 100.0)]
        public void DcLinear_PicksHorizontalOrVerticalByLinearAngleRule_AsAutoCad(
            double locX,
            double locY,
            bool vertical,
            double expectedValue
        )
        {
            // AutoCAD 2021 (accoreconsole) DCLINEAR on (0,0)-(100,50) follows DIMLINEAR's span rule:
            // vertical iff x <= 0 or x >= 100 and 0 < y < 50; horizontal everywhere else including corners.
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 0), P(100, 50), Enter, "DCLINEAR", P(0, 0), P(100, 50), P(locX, locY), Enter);

            CadConstraintSet set = SetOf(document);
            CadDimConstraint dim = Assert.Single(set.Dimensional);
            Assert.Equal(vertical ? CadDimKind.Vertical : CadDimKind.Horizontal, dim.Kind);
            Assert.Equal(expectedValue, set.Parameter(dim.Name).Value, 6);
        }

        [Fact]
        public void DcLinear_ObjectModeAndPlumbOrLevelLines_FollowAutoCadSpanRule()
        {
            // Object mode on (0,0)-(100,50) at corner (200,60), beside (150,25) and x-edge (100,25).
            foreach (
                (double x, double y, CadDimKind kind, double value) in new[]
                {
                    (200.0, 60.0, CadDimKind.Horizontal, 100.0),
                    (150.0, 25.0, CadDimKind.Vertical, 50.0),
                    (100.0, 25.0, CadDimKind.Vertical, 50.0),
                }
            )
            {
                CadDocument doc = Blank();
                Start(doc, "LINE", P(0, 0), P(100, 50), Enter, "DCLINEAR", "Object", P(50, 25), P(x, y), Enter);
                CadConstraintSet set = SetOf(doc);
                CadDimConstraint dim = Assert.Single(set.Dimensional);
                Assert.Equal(kind, dim.Kind);
                Assert.Equal(value, set.Parameter(dim.Name).Value, 6);
            }

            // Plumb (0,0)-(0,50) placed above at (50,80) -> Vertical 50; level (0,0)-(100,0) placed beside at (150,25) -> Horizontal 100.
            CadDocument plumb = Blank();
            Start(plumb, "LINE", P(0, 0), P(0, 50), Enter, "DCLINEAR", P(0, 0), P(0, 50), P(50, 80), Enter);
            Assert.Equal(CadDimKind.Vertical, Assert.Single(SetOf(plumb).Dimensional).Kind);
            Assert.Equal(50.0, SetOf(plumb).Parameter("d1").Value, 6);

            CadDocument level = Blank();
            Start(level, "LINE", P(0, 0), P(100, 0), Enter, "DCLINEAR", P(0, 0), P(100, 0), P(150, 25), Enter);
            Assert.Equal(CadDimKind.Horizontal, Assert.Single(SetOf(level).Dimensional).Kind);
            Assert.Equal(100.0, SetOf(level).Parameter("d1").Value, 6);

            // Near-plumb at 1e-6 flips to Vertical 10; 1e-5 keeps Horizontal 1e-5 (measured in AutoCAD 2021).
            CadDocument nearPlumbFlip = Blank();
            Start(
                nearPlumbFlip,
                "LINE",
                P(0, 0),
                P(1E-6, 10),
                Enter,
                "DCLINEAR",
                P(0, 0),
                P(1E-6, 10),
                P(5, 20),
                Enter
            );
            Assert.Equal(CadDimKind.Vertical, Assert.Single(SetOf(nearPlumbFlip).Dimensional).Kind);
            Assert.Equal(10.0, SetOf(nearPlumbFlip).Parameter("d1").Value, 6);

            CadDocument nearPlumbKeep = Blank();
            Start(
                nearPlumbKeep,
                "LINE",
                P(0, 0),
                P(1E-5, 10),
                Enter,
                "DCLINEAR",
                P(0, 0),
                P(1E-5, 10),
                P(5, 20),
                Enter
            );
            Assert.Equal(CadDimKind.Horizontal, Assert.Single(SetOf(nearPlumbKeep).Dimensional).Kind);
            Assert.Equal(1E-5, SetOf(nearPlumbKeep).Parameter("d1").Value, 9);
        }

        #endregion
    }
}
