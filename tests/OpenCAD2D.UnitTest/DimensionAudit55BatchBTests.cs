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
    /// Audit55 package dm55b (H4, H5, M9, M10, M11, L4, L5): DIMBASELINE spacing under DIMCONTINUEMODE,
    /// QDIM (existing dimensions, Staggered odd count, Baseline middle datum, remembered mode, seTtings
    /// Intersection priority, Radius/Diameter LeaderLength), DIMANGULAR re-prompting and Quadrant XDATA,
    /// DIM Ordinate loop and Layer option, and DIMCONTINUE/DIMBASELINE/QDIM wording.
    /// </summary>
    public class DimensionAudit55BatchBTests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        private static bool Same(double expected, double actual) => Math.Abs(expected - actual) <= Tol.EqualPoint;

        [Fact]
        public void H4_DimBaseline_UsesCurrentDimdliWithBaseScale_WhenDimContinueModeIs1()
        {
            // AutoCAD 2021 (01-h4-l4-m9.utf8.txt:120-184):
            // Base dim in style S_DLI (DIMDLI=5.0, DIMSCALE=2.0) at Y=5.0; current style Standard (DIMDLI=0.38, DIMSCALE=1.0).
            // Mode 1: spacing = current $DIMDLI * base DIMSCALE -> 0.38 * 2.0 = 0.76 (Y=5.76, 6.52);
            // after DIMDLI=3.0 -> 3.0 * 2.0 = 6.0 (Y=11.0). Mode 0: 3.0 * 1.0 = 3.0 (Y=8.0).
            CadDocument document = Blank();
            document.Database.DimStyleTable["Standard"].Dimdli = 0.38;
            CadCommandSession session = Session(document);
            Run(session, "DIMCONTINUEMODE", "1", "DIMDLI", "5", "DIMSCALE", "2");
            Run(session, "-DIMSTYLE", "S", "S_DLI");
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 5));
            DxfRotatedDimension baseDim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            Run(session, "-DIMSTYLE", "R", "Standard");
            Run(session, "DIMBASELINE", "S", new[] { baseDim.Handle }, P(20, 0), P(30, 0), Enter, Enter);

            List<DxfRotatedDimension> dims = All<DxfRotatedDimension>(document.ModelSpace);
            Assert.Equal(3, dims.Count);
            Assert.True(Same(5.76, dims[1].DimLinePoint.Y), $"Expected 5.76, got {dims[1].DimLinePoint.Y}");
            Assert.True(Same(6.52, dims[2].DimLinePoint.Y), $"Expected 6.52, got {dims[2].DimLinePoint.Y}");

            Run(session, "DIMDLI", "3");
            Run(session, "DIMBASELINE", "S", new[] { baseDim.Handle }, P(40, 0), Enter, Enter);
            DxfRotatedDimension dli3Mode1 = All<DxfRotatedDimension>(document.ModelSpace).Last();
            Assert.True(Same(11.0, dli3Mode1.DimLinePoint.Y), $"Expected 11.0, got {dli3Mode1.DimLinePoint.Y}");

            Run(session, "DIMCONTINUEMODE", "0");
            Run(session, "DIMBASELINE", "S", new[] { baseDim.Handle }, P(50, 0), Enter, Enter);
            DxfRotatedDimension dli3Mode0 = All<DxfRotatedDimension>(document.ModelSpace).Last();
            Assert.True(Same(8.0, dli3Mode0.DimLinePoint.Y), $"Expected 8.0, got {dli3Mode0.DimLinePoint.Y}");
        }

        [Fact]
        public void H5a_QDim_EditsExistingLinearAndOrdinateDimensions_AndReplacesThem()
        {
            // AutoCAD 2021 (03b:1052-1113, 02:502-602, 03:535-564):
            // Selecting existing linear or ordinate dimensions in QDIM extracts their origin points,
            // erases the selected dimensions, and creates the new dimensions in one undo step.
            CadDocument document = Blank();
            document.Database.DimStyleTable["Standard"].Dimdli = 0.38;
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 100), P(10, 100), P(5, 105));
            Run(session, "DLI", P(10, 100), P(25, 100), P(17, 105));
            List<DxfRotatedDimension> beforeLinear = All<DxfRotatedDimension>(document.ModelSpace);
            string[] linearHandles = beforeLinear.Select(d => d.Handle).ToArray();
            double spacing = beforeLinear[0].GetDimstyleData().Dimdli;

            Run(session, "QDIM", linearHandles, Enter, "B", P(12, 112));

            List<DxfRotatedDimension> afterLinear = All<DxfRotatedDimension>(document.ModelSpace);
            Assert.Equal(2, afterLinear.Count);
            Assert.All(linearHandles, h => Assert.DoesNotContain(afterLinear, d => d.Handle == h));
            Assert.Equal(new[] { 10.0, 25.0 }, afterLinear.Select(d => Math.Round(d.Measurement, 9)));
            Assert.True(Same(112.0, afterLinear[0].DimLinePoint.Y));
            Assert.True(Same(112.0 + spacing, afterLinear[1].DimLinePoint.Y));

            Assert.True(document.Undo());
            Assert.Equal(linearHandles, All<DxfRotatedDimension>(document.ModelSpace).Select(d => d.Handle).ToArray());

            Run(session, "DOR", P(0, 150), P(0, 160));
            Run(session, "DOR", P(15, 150), P(15, 160));
            string[] ordHandles = All<DxfOrdinateDimension>(document.ModelSpace).Select(d => d.Handle).ToArray();

            Run(session, "QDIM", ordHandles, Enter, "O", P(5, 168));

            List<DxfOrdinateDimension> afterOrd = All<DxfOrdinateDimension>(document.ModelSpace);
            Assert.Equal(2, afterOrd.Count);
            Assert.All(ordHandles, h => Assert.DoesNotContain(afterOrd, d => d.Handle == h));
            Assert.Equal(new[] { 0.0, 15.0 }, afterOrd.Select(d => Math.Round(d.Measurement, 9)));
            Assert.All(afterOrd, d => Assert.True(Same(168.0, d.LeaderEndPoint.Y)));
        }

        [Fact]
        public void H5b_QDim_StaggeredWithOddPointCount_DropsLastPointAndPairsEvenPrefix()
        {
            // AutoCAD 2021 (08:1147-1166, 02:185-269):
            // 3 pts (0,10,25) -> 1 dim 0..10; 5 pts (0,10,25,35,50) -> 2 dims 10..25 (step 0) and 0..35 (step 1).
            CadDocument document = Blank();
            document.Database.DimStyleTable["Standard"].Dimdli = 0.38;
            CadCommandSession session = Session(document);
            Run(
                session,
                "L",
                P(0, 0),
                P(0, 10),
                Enter,
                "L",
                P(10, 0),
                P(10, 10),
                Enter,
                "L",
                P(25, 0),
                P(25, 10),
                Enter,
                "L",
                P(35, 0),
                P(35, 10),
                Enter,
                "L",
                P(50, 0),
                P(50, 10),
                Enter
            );
            string[] allLines = All<DxfLine>(document.ModelSpace).Select(l => l.Handle).ToArray();

            Run(session, "QDIM", allLines.Take(3).ToArray(), Enter, "S", P(12, 20));
            DxfRotatedDimension stag3 = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.True(Same(10.0, stag3.Measurement), $"Expected 10.0, got {stag3.Measurement}");
            Assert.True(Same(0.0, stag3.XLine1Point.X));
            Assert.True(Same(10.0, stag3.XLine2Point.X));

            double spacing = stag3.GetDimstyleData().Dimdli;
            Run(session, "QDIM", allLines, Enter, "S", P(12, 40));
            List<DxfRotatedDimension> stag5 = All<DxfRotatedDimension>(document.ModelSpace).Skip(1).ToList();
            Assert.Equal(2, stag5.Count);
            Assert.True(Same(15.0, stag5[0].Measurement), $"Expected 15.0, got {stag5[0].Measurement}");
            Assert.True(Same(10.0, stag5[0].XLine1Point.X));
            Assert.True(Same(25.0, stag5[0].XLine2Point.X));
            Assert.True(Same(40.0, stag5[0].DimLinePoint.Y));
            Assert.True(Same(35.0, stag5[1].Measurement), $"Expected 35.0, got {stag5[1].Measurement}");
            Assert.True(Same(0.0, stag5[1].XLine1Point.X));
            Assert.True(Same(35.0, stag5[1].XLine2Point.X));
            Assert.True(Same(40.0 + spacing, stag5[1].DimLinePoint.Y));
        }

        [Fact]
        public void H5c_QDim_BaselineWithMiddleDatumPoint_StepsLeftAndRightIndependently()
        {
            // AutoCAD 2021 (03b:653-705, 02:356-408):
            // 5 pts (0,10,25,35,50), datumPoint=(25,0), Baseline at Y=70:
            // Left outward: 25..10 at Y=70.0 (step 0), 25..0 at Y=70+spacing (step 1).
            // Right outward: 25..35 at Y=70.0 (step 0), 25..50 at Y=70+spacing (step 1).
            CadDocument document = Blank();
            document.Database.DimStyleTable["Standard"].Dimdli = 0.38;
            CadCommandSession session = Session(document);
            Run(
                session,
                "L",
                P(0, 0),
                P(0, 10),
                Enter,
                "L",
                P(10, 0),
                P(10, 10),
                Enter,
                "L",
                P(25, 0),
                P(25, 10),
                Enter,
                "L",
                P(35, 0),
                P(35, 10),
                Enter,
                "L",
                P(50, 0),
                P(50, 10),
                Enter
            );
            string[] lines = All<DxfLine>(document.ModelSpace).Select(l => l.Handle).ToArray();

            Run(session, "QDIM", lines, Enter, "P", P(25, 0), "B", P(10, 70));

            List<DxfRotatedDimension> dims = All<DxfRotatedDimension>(document.ModelSpace);
            Assert.Equal(4, dims.Count);
            double spacing = dims[0].GetDimstyleData().Dimdli;

            DxfRotatedDimension to10 = Assert.Single(dims, d => Same(10.0, d.XLine2Point.X));
            DxfRotatedDimension to0 = Assert.Single(dims, d => Same(0.0, d.XLine2Point.X));
            DxfRotatedDimension to35 = Assert.Single(dims, d => Same(35.0, d.XLine2Point.X));
            DxfRotatedDimension to50 = Assert.Single(dims, d => Same(50.0, d.XLine2Point.X));

            Assert.True(Same(70.0, to10.DimLinePoint.Y), $"25..10 Y={to10.DimLinePoint.Y}");
            Assert.True(Same(70.0 + spacing, to0.DimLinePoint.Y), $"25..0 Y={to0.DimLinePoint.Y}");
            Assert.True(Same(70.0, to35.DimLinePoint.Y), $"25..35 Y={to35.DimLinePoint.Y}");
            Assert.True(Same(70.0 + spacing, to50.DimLinePoint.Y), $"25..50 Y={to50.DimLinePoint.Y}");
        }

        [Fact]
        public void M11_QDim_RemembersLinearMode_AppliesIntersectionPriority_AndWritesZeroRadialLeaderLength()
        {
            // AutoCAD 2021 (03b:578,653,731,946,1006; 02:617-675; 04:206,292):
            // 1. Remembers last linear/ordinate mode (not Radius/Diameter); single circle defaults to <Radius>.
            // 2. seTtings Intersection ties shared corner points with DxfOsnapType.Intersection (72=6).
            // 3. Radius/Diameter dimensions write LeaderLength = 0.0 (DXF group 40).
            CadDocument document = Blank();
            document.Database.DimStyleTable["Standard"].Dimdli = 0.38;
            CadCommandSession session = Session(document);
            Run(
                session,
                "L",
                P(30, 20),
                P(40, 20),
                Enter,
                "L",
                P(40, 10),
                P(40, 20),
                Enter,
                "C",
                P(80, 20),
                "8",
                "C",
                P(110, 20),
                "5"
            );
            string[] lines = All<DxfLine>(document.ModelSpace).Select(l => l.Handle).ToArray();
            string[] circles = All<DxfCircle>(document.ModelSpace).Select(c => c.Handle).ToArray();

            // 1a. Mode Staggered is remembered on the next QDIM call.
            Run(session, "QDIM", lines, Enter, "S", P(35, 30));
            Run(session, "QDIM", lines, Enter);
            Assert.Contains("<Staggered>:", session.PromptText, StringComparison.Ordinal);
            session.Escape();

            // 1b. Radius/Diameter on 2 circles does NOT overwrite remembered Staggered; LeaderLength is 0.0.
            Run(session, "QDIM", circles, Enter, "R", P(95, 35));
            Run(session, "QDIM", circles, Enter, "D", P(95, 5));
            Assert.All(All<DxfRadialDimension>(document.ModelSpace), d => Assert.True(Same(0.0, d.LeaderLength)));
            Assert.All(All<DxfDiametricDimension>(document.ModelSpace), d => Assert.True(Same(0.0, d.LeaderLength)));

            Run(session, "QDIM", lines, Enter);
            Assert.Contains("<Staggered>:", session.PromptText, StringComparison.Ordinal);
            session.Escape();

            // 1c. Single circle defaults to <Radius>.
            Run(session, "QDIM", new[] { circles[0] }, Enter);
            Assert.Contains("<Radius>:", session.PromptText, StringComparison.Ordinal);
            session.Escape();

            // 2. seTtings Intersection ties the corner (40,20) with DxfOsnapType.Intersection.
            Run(session, "QDIM", lines, Enter, "T", "E", "C", P(35, 35));
            DxfRotatedDimension endpointDim = All<DxfRotatedDimension>(document.ModelSpace).Last();
            Assert.DoesNotContain(endpointDim.DimAssoc.PointReferences, r =>
                r != null && r.OsnapType == DxfOsnapType.Intersection
            );

            Run(session, "QDIM", lines, Enter, "T", "I", "C", P(35, 42));
            DxfRotatedDimension intersectionDim = All<DxfRotatedDimension>(document.ModelSpace).Last();
            Assert.Contains(intersectionDim.DimAssoc.PointReferences, r =>
                r != null
                && r.OsnapType == DxfOsnapType.Intersection
                && !string.IsNullOrEmpty(r.ObjectHandle)
                && !string.IsNullOrEmpty(r.IntersectionObjectHandle)
            );
        }

        [Fact]
        public void M9_DimAngular_RepromptsOnWrongPick_SaysParallelOnSameLine_AndWritesQuadrantExtensionXData()
        {
            // AutoCAD 2021 (01b:457,589-605; 03:118-190; 01:662-664):
            // 1. Step 1 invalid pick says "Object selected is not a line, arc or circle." and re-prompts.
            // 2. Step 2 invalid pick says "Object selected is not a line." and re-prompts.
            // 3. Same line at step 2 says "Lines are parallel." and exits.
            // 4. Locking Quadrant writes XDATA ACAD_DSTYLE_DIMANGULAR_EXTENSION (1070 387, 1070 1).
            CadDocument document = Blank();
            document.Database.DimStyleTable["Standard"].Dimdli = 0.38;
            CadCommandSession session = Session(document);
            Run(
                session,
                "POINT",
                P(40, 5),
                "L",
                P(20, 0),
                P(30, 0),
                Enter,
                "L",
                P(20, 0),
                P(20, 10),
                Enter,
                "A",
                P(50, 0),
                P(55, 5),
                P(50, 10)
            );
            string pt = Assert.Single(All<DxfDBPoint>(document.ModelSpace)).Handle;
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            string arc = Assert.Single(All<DxfArc>(document.ModelSpace)).Handle;

            // Step 1 wrong pick re-prompts, then valid line 1, step 2 wrong pick re-prompts, then same line says parallel & exits.
            Run(session, "DIMANGULAR", new[] { pt });
            Assert.True(session.IsRunning);
            Assert.Equal("Object selected is not a line, arc or circle.", session.History.Last());
            Assert.Equal("Select arc, circle, line, or <specify vertex>:", session.PromptText);

            Run(session, new[] { lines[0].Handle }, new[] { arc });
            Assert.True(session.IsRunning);
            Assert.Equal("Object selected is not a line.", session.History.Last());
            Assert.Equal("Select second line:", session.PromptText);

            Run(session, (object)new[] { lines[0].Handle });
            Assert.False(session.IsRunning);
            Assert.Equal("Lines are parallel.", session.History.Last());

            // Quadrant locked on 2-line angular (placed outside) and 3-point angular (placed inside).
            Run(session, "DIMANGULAR", new[] { lines[0].Handle }, new[] { lines[1].Handle }, "Q", P(25, 5), P(15, -5));
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(10, 0), P(0, 10), "Q", P(5, 5), P(7, 7));

            DxfLineAngularDimension2 twoLine = Assert.Single(All<DxfLineAngularDimension2>(document.ModelSpace));
            DxfPoint3AngularDimension threePt = Assert.Single(All<DxfPoint3AngularDimension>(document.ModelSpace));
            foreach (DxfDimension dim in new DxfDimension[] { twoLine, threePt })
            {
                IReadOnlyList<DxfTypedValue> ext = dim.GetXDataForApplication("ACAD_DSTYLE_DIMANGULAR_EXTENSION");
                Assert.NotNull(ext);
                Assert.Equal(new[] { 1001, 1070, 1070 }, ext.Select(v => (int)v.TypeCode));
                Assert.Equal("387", ext[1].Value.Trim());
                Assert.Equal("1", ext[2].Value.Trim());
            }

            AssertReopens(document);
        }

        [Fact]
        public void M10_DimCommand_OrdinateLoopsWithUndo_AndLayerMatchesAutoCadPromptAndLoop()
        {
            // AutoCAD 2021 (05:790-871; 03:615-734; 04:405-512):
            // 1. DIM -> Ordinate loops "Specify feature location or [Undo]:"; leader prompt has Undo to cancel point;
            //    Undo or Enter at feature prompt returns to DIM main prompt; DIM Undo then undoes created dims one by one.
            // 2. DIM -> Layer prompts:
            //    Enter layer name or select object to specify layer to place dimensions or . for use current [?/eXit] <"Use Current">:
            //    supports ?, layer name, ., entity pick, eXit/Enter, and loops until eXit/Enter.
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "MYLAY" });
            CadCommandSession session = Session(document);
            Run(session, "L", P(0, 170), P(10, 170), Enter);
            DxfLine layLine = Assert.Single(All<DxfLine>(document.ModelSpace));
            layLine.Layer = "MYLAY";

            // 1. DIM -> Ordinate loop + Undo
            Run(session, "DIM", "O");
            Assert.Equal("Specify feature location or [Undo]:", session.PromptText);
            Run(session, P(10, 140));
            Assert.Equal("Specify leader endpoint or [Xdatum/Ydatum/Mtext/Text/Angle/Undo]:", session.PromptText);
            Run(session, P(10, 150));
            Assert.Equal("Specify feature location or [Undo]:", session.PromptText);

            // Second ordinate, then third cancelled via Undo at leader endpoint prompt
            Run(session, P(20, 140), P(20, 150), P(30, 140), "U");
            Assert.Equal("Specify feature location or [Undo]:", session.PromptText);
            Assert.Equal(2, All<DxfOrdinateDimension>(document.ModelSpace).Count);

            // Undo at feature prompt returns to DIM main prompt without erasing the 2 dims; DIM's Undo erases the 2nd.
            Run(session, "U");
            Assert.StartsWith("Select objects or specify first extension line origin", session.PromptText);
            Assert.Equal(2, All<DxfOrdinateDimension>(document.ModelSpace).Count);
            Run(session, "U");
            Assert.Single(All<DxfOrdinateDimension>(document.ModelSpace));

            // 2. DIM -> Layer prompt, ?, name, ., object pick, eXit
            Run(session, "L");
            Assert.Equal(
                "Enter layer name or select object to specify layer to place dimensions or . for use current [?/eXit] <\"Use Current\">:",
                session.PromptText
            );
            Run(session, "?");
            Assert.Contains("MYLAY", session.History);
            Assert.Contains("<\"Use Current\">:", session.PromptText, StringComparison.Ordinal);

            Run(session, "MYLAY");
            Assert.Equal(
                "Enter layer name or select object to specify layer to place dimensions or . for use current [?/eXit] <\"MYLAY\">:",
                session.PromptText
            );
            Assert.Equal("MYLAY", session.DimLayer);

            Run(session, ".");
            Assert.Contains("<\"Use Current\">:", session.PromptText, StringComparison.Ordinal);
            Assert.Null(session.DimLayer);

            Run(session, P(5, 170));
            Assert.Contains("<\"MYLAY\">:", session.PromptText, StringComparison.Ordinal);
            Assert.Equal("MYLAY", session.DimLayer);

            Run(session, "X");
            Assert.StartsWith("Select objects or specify first extension line origin", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void L4_L5_DimChainAndQDim_PromptAndMessageWordingMatchAutoCad()
        {
            // AutoCAD 2021 (03b:63,213,285,809; 03:613; 01:219):
            // L4: linear/angular DIMCONTINUE/DIMBASELINE -> "Specify second extension line origin or [Select/Undo] <Select>:"
            //     ordinate DIMCONTINUE/DIMBASELINE -> "Specify feature location or [Undo/Select] <Select>:"
            // L5: QDIM empty -> "No objects found to dimension."
            //     QDIM Edit Remove -> "One dimension point removed" (no trailing period)
            CadDocument document = Blank();
            document.Database.DimStyleTable["Standard"].Dimdli = 0.38;
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(10, 0), P(5, 5));

            Run(session, "DIMCONTINUE");
            Assert.Equal("Specify second extension line origin or [Select/Undo] <Select>:", session.PromptText);
            session.Escape();

            Run(session, "DIMBASELINE");
            Assert.Equal("Specify second extension line origin or [Select/Undo] <Select>:", session.PromptText);
            session.Escape();

            Run(session, "DOR", P(0, 40), P(0, 50));
            Run(session, "DIMCONTINUE");
            Assert.Equal("Specify feature location or [Undo/Select] <Select>:", session.PromptText);
            session.Escape();

            Run(session, "POINT", P(100, 100));
            string pt = Assert.Single(All<DxfDBPoint>(document.ModelSpace)).Handle;
            Run(session, "QDIM", new[] { pt }, Enter);
            Assert.Equal("No objects found to dimension.", session.History.Last());

            Run(session, "L", P(0, 80), P(10, 80), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "QDIM", new[] { line }, Enter, "E", P(10, 80), "X", Enter);
            Assert.Contains("One dimension point removed", session.History);
            Assert.DoesNotContain("One dimension point removed.", session.History);
        }
    }
}
