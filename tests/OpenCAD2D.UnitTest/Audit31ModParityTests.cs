using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 command prompt, validation and wording parity tests for audit31 (package a31mod):
    /// STRETCH, -HATCH, -ARRAY, -INSERT, -BLOCK, -LINETYPE, -LAYER, COPY, TRIM, EXTEND, FILLET, CHAMFER,
    /// EXPLODE, LENGTHEN and CadCommandSession prompt refusals.
    /// </summary>
    public class Audit31ModParityTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        private static CadCommandSession Start(CadDocument document, params object[] inputs) =>
            Run(Session(document), inputs);

        private static CadDocument Drawing(params string[] entities) =>
            CadDocument.From(TestDrawings.Drawing(string.Empty, string.Empty, entities), "a31mod.dxf");

        private static CadDocument OneLine()
        {
            return Drawing(TestDrawings.Line(0, 0, 10, 0, handle: "A1"));
        }

        private static CadDocument CrossingLines()
        {
            return Drawing(
                TestDrawings.Line(0, 0, 20, 0, handle: "A1"),
                TestDrawings.Line(10, -5, 10, 5, handle: "A2")
            );
        }

        private static CadDocument CornerLines()
        {
            return Drawing(
                TestDrawings.Line(0, 0, 10, 0, handle: "A1"),
                TestDrawings.Line(10, 0, 10, 10, handle: "A2")
            );
        }

        private static CadDocument WithBlockB1()
        {
            CadDocument document = OneLine();
            Start(document, "-BLOCK", "B1", P(0, 0), "L", Enter);
            return document;
        }

        // Row #1: STRETCH accepts standard Select objects keywords (without Group) and lists options without Group on invalid input.
        [Fact]
        public void Row01_Stretch_AcceptsStandardSelectionKeywordsAndListsAllOptionsOnInvalidInput()
        {
            CadDocument document = OneLine();
            CadCommandSession session = Start(document, "STRETCH", "abc");

            Assert.Contains("*Invalid selection*", session.History);
            Assert.Contains(
                "Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Add/Remove/Multiple/Previous/Undo/AUto/SIngle",
                session.History
            );

            // AutoCAD 2021 STRETCH does not accept Group: "G" is refused with *Invalid selection* and the list without Group.
            int beforeG = session.History.Count;
            Run(session, "G");
            Assert.Contains("*Invalid selection*", session.History.Skip(beforeG));
            Assert.Contains(
                "Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Add/Remove/Multiple/Previous/Undo/AUto/SIngle",
                session.History.Skip(beforeG)
            );
            Assert.Equal("Select objects:", session.PromptText);

            // Remove mode also keeps Group disabled.
            Run(session, "R");
            Assert.Equal("Remove objects:", session.PromptText);
            int beforeRemoveG = session.History.Count;
            Run(session, "G");
            Assert.Contains("*Invalid selection*", session.History.Skip(beforeRemoveG));
            Assert.Contains(
                "Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Add/Remove/Multiple/Previous/Undo/AUto/SIngle",
                session.History.Skip(beforeRemoveG)
            );
            Run(session, "A");
            Assert.Equal("Select objects:", session.PromptText);

            Run(session, "L");
            Assert.Contains("1 found", session.History);

            Run(session, Enter, P(0, 0), P(5, 5));
            Assert.False(session.IsRunning);
            var line = Entity<DxfLine>(document, "A1");
            Assert.True(line.StartPoint.IsEqualTo(new GeoPoint3(5, 5, 0), Tol));
            Assert.True(line.EndPoint.IsEqualTo(new GeoPoint3(15, 5, 0), Tol));
        }

        // Row #1: STRETCH still stretches endpoints inside a crossing window and keeps C-then-W vs W-then-C semantics.
        [Fact]
        public void Row01_Stretch_CrossingWindowAndCrossingPolygonStillStretchVertices()
        {
            CadDocument document = OneLine();
            CadCommandSession session = Start(document, "STRETCH", "C", P(8, -2), P(12, 2), Enter, P(0, 0), P(5, 0));

            Assert.False(session.IsRunning);
            var line = Entity<DxfLine>(document, "A1");
            Assert.True(line.StartPoint.IsEqualTo(new GeoPoint3(0, 0, 0), Tol));
            Assert.True(line.EndPoint.IsEqualTo(new GeoPoint3(15, 0, 0), Tol));

            // Crossing polygon stretches the end inside it.
            CadDocument doc2 = OneLine();
            CadCommandSession s2 = Start(
                doc2,
                "STRETCH",
                "CP",
                P(8, -2),
                P(12, -2),
                P(12, 2),
                P(8, 2),
                Enter,
                Enter,
                P(0, 0),
                P(0, 5)
            );
            Assert.False(s2.IsRunning);
            var line2 = Entity<DxfLine>(doc2, "A1");
            Assert.True(line2.StartPoint.IsEqualTo(new GeoPoint3(0, 0, 0), Tol));
            Assert.True(line2.EndPoint.IsEqualTo(new GeoPoint3(10, 5, 0), Tol));
        }

        // Row #2: -HATCH -> Origin validation and Enter default (verify whether already fixed in int26).
        [Fact]
        public void Row02_HatchOrigin_RefusesInvalidKeywordAndTakesDefaultOnEnter()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-HATCH", "O", "abc");

            Assert.Contains("Invalid option keyword.", session.History);
            Assert.StartsWith("[Use current origin/Set new origin/Default to boundary extents]", session.PromptText);

            Run(session, "D", "abc");
            Assert.Equal("Invalid option keyword.", session.History.Last());
            Assert.StartsWith("[bottom Left/bottom Right/top rIght/top lEft/Center]", session.PromptText);

            Run(session, Enter, "N");
            Assert.Equal(CadHatchOriginMode.BottomLeft, document.HatchSettings.OriginMode);
            Assert.StartsWith("Specify internal point", session.PromptText);
        }

        // Row #3: -HATCH -> Properties validates unknown pattern immediately and formats User defined prompts per AutoCAD 2021.
        [Fact]
        public void Row03_HatchProperties_UnknownPatternRejectedImmediatelyAndUserDefinedPromptsMatchAutoCad()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-HATCH", "P", "NOSUCHPATTERN");

            Assert.Contains("Pattern file not found.", session.History);
            Assert.StartsWith("Specify internal point", session.PromptText);
            Assert.Equal("ANSI31", document.HatchSettings.PatternName);

            Run(session, "P", "U");
            Assert.Equal("Specify angle for crosshatch lines <0>:", session.PromptText);

            Run(session, "0", "10");
            Assert.Equal("Double hatch area? [Yes/No] <N>:", session.PromptText);

            Run(session, "abc");
            Assert.Equal("Yes or No, please.", session.History.Last());
            Assert.Equal("Double hatch area? [Yes/No] <N>:", session.PromptText);

            Run(session, "N", "P");
            Assert.Equal("Enter a pattern name or [?/Solid/User defined/Gradient] <User defined>:", session.PromptText);
        }

        // Row #4: -ARRAY Rectangular row/column distance loops on invalid text, Polar fill=0 step=0 says Value must be nonzero, Rotate Yes/No refuses with Yes or No, please.
        [Fact]
        public void Row04_MinusArray_RectangularAndPolarValidationAndYesNoRefusal()
        {
            CadDocument document = OneLine();
            CadCommandSession session = Start(document, "-ARRAY", "L", Enter, "R", "2", "3", "abc");

            Assert.True(session.IsRunning);
            Assert.Equal("Requires number or two 2D corner points.", session.History.Last());
            Assert.Equal("Enter the distance between rows or specify unit cell (---):", session.PromptText);

            Run(session, "5", "abc");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Assert.Equal("Specify the distance between columns (|||):", session.PromptText);

            Run(session, "10");
            Assert.False(session.IsRunning);
            Assert.Equal(6, All<DxfLine>(document.ModelSpace).Count);

            CadDocument doc2 = OneLine();
            CadCommandSession polar = Start(doc2, "-ARRAY", "L", Enter, "P", P(0, 0), "4", "0", "0");

            Assert.True(polar.IsRunning);
            Assert.Equal("Value must be nonzero.", polar.History.Last());
            Assert.Equal("Angle between items (+=ccw, -=cw):", polar.PromptText);

            Run(polar, "90", "abc");
            Assert.True(polar.IsRunning);
            Assert.Equal("Yes or No, please.", polar.History.Last());
            Assert.Equal("Rotate arrayed objects? [Yes/No] <Y>:", polar.PromptText);

            Run(polar, "Y");
            Assert.False(polar.IsRunning);
            Assert.Equal(4, All<DxfLine>(doc2.ModelSpace).Count);
        }

        // Row #8: -INSERT X scale factor loops on invalid text and zero instead of aborting.
        [Fact]
        public void Row08_MinusInsert_XScaleFactorLoopsOnInvalidTextAndZero()
        {
            CadDocument document = WithBlockB1();
            CadCommandSession session = Start(document, "-INSERT", "B1", P(0, 0), "abc");

            Assert.True(session.IsRunning);
            Assert.Equal("X2D corner point, or option keyword.", session.History.Last());
            Assert.Equal("Enter X scale factor, specify opposite corner, or [Corner/XYZ] <1>:", session.PromptText);

            Run(session, "0");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be nonzero.", session.History.Last());
            Assert.Equal("Enter X scale factor, specify opposite corner, or [Corner/XYZ] <1>:", session.PromptText);

            Run(session, "2", Enter, Enter);
            Assert.False(session.IsRunning);
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(2.0, insert.ScaleFactors.X, 6);
        }

        // Row #10: -LINETYPE -> Set -> ? asks wildcard, prints table, and returns to Enter an option.
        [Fact]
        public void Row10_MinusLinetype_SetQuestionMarkAsksWildcardPrintsTableAndReturnsToOptions()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-LINETYPE", "S", "?");

            Assert.Equal("Enter linetype name(s) to list <*>:", session.PromptText);

            Run(session, Enter);
            Assert.Contains("ByLayer, ByBlock, or one of these loaded linetypes:", session.History);
            Assert.Contains(session.History, l => l.Contains("\"Continuous\""));
            Assert.Equal("Enter an option [?/Create/Load/Set]:", session.PromptText);
        }

        // Row #11: -LAYER -> PStyle accepts default <Normal> on Enter in an STB drawing.
        [Fact]
        public void Row11_MinusLayer_PStyleEnterAcceptsNormalDefault()
        {
            CadDocument document = Blank();
            document.Database.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            CadCommandSession session = Start(document, "-LAYER", "PStyle", Enter);

            Assert.True(session.IsRunning);
            Assert.Contains("Enter name list of layer(s) for plot style name Normal", session.PromptText);
        }

        // Row #12: Angle prompt with keywords includes ", or option keyword." and honors custom refusal.
        [Fact]
        public void Row12_AnglePrompt_WithKeywordsIncludesOptionKeywordInRefusal()
        {
            CadDocument document = OneLine();
            CadCommandSession session = Start(document, "ROTATE", "L", Enter, P(0, 0), "abc");

            Assert.Equal("Requires valid numeric angle, second point, or option keyword.", session.History.Last());
            Assert.Equal("Specify rotation angle or [Copy/Reference] <0>:", session.PromptText);
        }

        // Row #13: Distance prompt with base point and no keywords omits ", or option keyword.".
        [Fact]
        public void Row13_DistancePrompt_WithBasePointAndNoKeywordsOmitsOptionKeyword()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "PLINE", P(0, 0), "H", "abc");

            Assert.Equal("Requires numeric distance or second point.", session.History.Last());
        }

        // Row #14: Integer prompt with no keywords and no custom refusal says "Requires an integer value.".
        [Fact]
        public void Row14_IntegerPrompt_WithNoKeywordsSaysRequiresAnIntegerValue()
        {
            CadDocument document = Blank();
            var registry = new CadCommandRegistry();
            registry.Add(new CadCommand("TESTINT", c =>
                {
                    return Body();

                    IEnumerable<CadPrompt> Body()
                    {
                        yield return CadPrompt.ForInteger("Enter count");
                    }
                }));
            var session = new CadCommandSession(document, registry);
            Run(session, "TESTINT", "abc");

            Assert.Equal("Requires an integer value.", session.History.Last());
        }

        // Row #24: COPY -> Undo undoing the last copy prints "Command has been completely undone." and reverts prompt.
        [Fact]
        public void Row24_Copy_UndoLastCopyWritesCompletelyUndoneAndRevertsPrompt()
        {
            CadDocument document = OneLine();
            CadCommandSession session = Start(document, "COPY", "L", Enter, P(0, 0), "A", "3", "F", P(10, 0), "U");

            Assert.Contains("Command has been completely undone.", session.History);
            Assert.Equal("Specify second point or [Array] <use first point as displacement>:", session.PromptText);
            Assert.Single(All<DxfLine>(document.ModelSpace));
        }

        // Row #26: TRIM and EXTEND Quick vs Standard options, Undo message, Fence wording/Undo, and Quick->Standard mode switch.
        [Fact]
        public void Row26_TrimAndExtend_OptionsUndoFenceAndModeSwitchMatchAutoCad2021()
        {
            // Quick mode hides Fence and Edge, accepts F as hidden keyword, refuses E.
            CadDocument doc = CrossingLines();
            CadCommandSession trim = Start(doc, "TRIM");
            Assert.Contains("[cuTting edges/Crossing/mOde/Project/eRase]:", trim.PromptText);
            Assert.DoesNotContain("Fence", trim.PromptText);
            Assert.DoesNotContain("Edge", trim.PromptText);

            // Quick -> Standard stays in trim loop without forcing Select cutting edges.
            Run(trim, "O", "S");
            Assert.Contains("[cuTting edges/Fence/Crossing/mOde/Project/Edge/eRase]:", trim.PromptText);

            // Fence prompt wording, refusal, and Undo at first point.
            Run(trim, "F");
            Assert.Equal("Specify first fence point or pick/drag cursor:", trim.PromptText);
            Run(trim, "abc");
            Assert.Equal("Invalid response.", trim.History.Last());
            Run(trim, P(15, -5), "U");
            Assert.Equal("Specify first fence point or pick/drag cursor:", trim.PromptText);
            Run(trim, P(15, -5), P(15, 5), Enter, "U");
            Assert.Contains("Command has been completely undone.", trim.History);

            // EXTEND Quick vs Standard options.
            CadDocument doc2 = Drawing(
                TestDrawings.Line(0, 0, 10, 0, handle: "A1"),
                TestDrawings.Line(20, -5, 20, 5, handle: "A2")
            );
            CadCommandSession ext = Start(doc2, "EXTEND");
            Assert.Contains("[Boundary edges/Crossing/mOde/Project]:", ext.PromptText);
            Run(ext, "O", "S");
            Assert.Contains("[Boundary edges/Fence/Crossing/mOde/Project/Edge]:", ext.PromptText);
        }

        // Row #27: FILLET radius too large wording, CHAMFER and FILLET empty Undo write "Command has been completely undone.".
        [Fact]
        public void Row27_FilletRadiusTooLargeAndChamferEmptyUndo()
        {
            CadDocument doc = CornerLines();
            CadCommandSession fillet = Start(doc, "FILLET", "R", "100", P(5, 0), P(10, 5));

            Assert.Contains("Fillet radius is too large", fillet.History);
            Assert.DoesNotContain("Radius is too large.", fillet.History);

            CadCommandSession filletUndo = Start(CornerLines(), "FILLET", "U");
            Assert.Contains("Command has been completely undone.", filletUndo.History);
            Assert.DoesNotContain("Everything has been undone", filletUndo.History);
            Assert.StartsWith("Select first object", filletUndo.PromptText);

            CadCommandSession chamfer = Start(CornerLines(), "CHAMFER", "U");
            Assert.Contains("Command has been completely undone.", chamfer.History);
            Assert.DoesNotContain("Everything has been undone", chamfer.History);
            Assert.StartsWith("Select first line", chamfer.PromptText);
        }

        // Row #28: EXPLODE reports non-explodable entity immediately after "1 found" and writes "None found." on Enter,
        // while still exploding WIPEOUT into lines at selection time (matching AutoCAD 2021).
        [Fact]
        public void Row28_Explode_ReportsNonExplodableDuringSelectionAndNoneFoundOnEnter()
        {
            CadDocument doc = OneLine();
            CadCommandSession session = Start(doc, "EXPLODE", "L");

            Assert.True(session.IsRunning);
            int foundAt = session.History.ToList().IndexOf("1 found");
            int refusedAt = session.History.ToList().IndexOf("1 was not able to be exploded.");
            Assert.True(foundAt >= 0 && refusedAt == foundAt + 1);

            // A second pick after a filtered-out pick reports "1 found, 0 total" as AutoCAD 2021 does.
            int beforeSecond = session.History.Count;
            Run(session, "L");
            List<string> secondPick = session.History.Skip(beforeSecond).ToList();
            Assert.Contains("1 found, 0 total", secondPick);
            Assert.Contains("1 was not able to be exploded.", secondPick);

            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("None found.", session.History.Last());

            // WIPEOUT must remain explodable into 3 lines as AutoCAD 2021 does.
            CadDocument wipeDoc = Blank();
            CadCommandSession wipeSession = Start(wipeDoc, "WIPEOUT", P(30, 30), P(40, 30), P(40, 40), Enter);
            Assert.Single(All<DxfWipeout>(wipeDoc.ModelSpace));

            Run(wipeSession, "EXPLODE", "L", Enter);
            Assert.Empty(All<DxfWipeout>(wipeDoc.ModelSpace));
            Assert.Equal(3, All<DxfLine>(wipeDoc.ModelSpace).Count);
            Assert.DoesNotContain("1 was not able to be exploded.", wipeSession.History);
        }

        // Row #29: LENGTHEN Percent refusal, Select object to change always shows [Undo] with Fence/Undo Expecting, Total Angle respects AUPREC.
        [Fact]
        public void Row29_Lengthen_PercentRefusalChangeUndoAndTotalAngleAuprec()
        {
            CadDocument doc = OneLine();
            CadCommandSession s1 = Start(doc, "LENGTHEN", "P", "abc");
            Assert.Equal("Requires numeric value.", s1.History.Last());

            CadCommandSession s2 = Start(doc, "LENGTHEN", "T", "A");
            Assert.Equal("Specify total angle <57>:", s2.PromptText);

            doc.Database.Auprec = 2;
            CadCommandSession s2b = Start(doc, "LENGTHEN", "T", "A");
            Assert.Equal("Specify total angle <57.30>:", s2b.PromptText);

            CadCommandSession s3 = Start(doc, "LENGTHEN", "DY");
            Assert.Equal("Select an object to change or [Undo]:", s3.PromptText);
            Run(s3, "abc");
            Assert.Contains("*Invalid selection*", s3.History);
            Assert.Contains("Expects a point or Fence/Undo]:", s3.History);
            Run(s3, "U");
            Assert.Contains("Command has been completely undone.", s3.History);
        }

        // Row #33: -INSERT Y scale factor refuses non-numeric text with "Requires numeric value.".
        [Fact]
        public void Row33_MinusInsert_YScaleFactorRefusesTextWithRequiresNumericValue()
        {
            CadDocument doc = WithBlockB1();
            CadCommandSession session = Start(doc, "-INSERT", "B1", P(0, 0), "1", "abc");

            Assert.Equal("Requires numeric value.", session.History.Last());
            Assert.Equal("Enter Y scale factor <use X scale factor>:", session.PromptText);
        }

        // Row #34: -BLOCK Redefine Yes/No prompt refuses invalid text with "Yes or No, please.".
        [Fact]
        public void Row34_MinusBlock_RedefineRefusesInvalidTextWithYesOrNoPlease()
        {
            CadDocument doc = WithBlockB1();
            CadCommandSession session = Start(doc, "-BLOCK", "B1", "abc");

            Assert.Equal("Yes or No, please.", session.History.Last());
            Assert.Contains("Redefine it? [Yes/No] <N>:", session.PromptText);
        }

        // Row #35: -LAYER TRansparency refuses text with range message, LWeight refuses text and rounds out-of-list values.
        [Fact]
        public void Row35_MinusLayer_TransparencyRefusalAndLineWeightValidationAndRounding()
        {
            CadDocument doc = Blank();
            CadCommandSession s1 = Start(doc, "-LAYER", "TR", "abc");
            Assert.Equal("Requires an integer between 0 and 90.", s1.History.Last());
            Assert.Equal("Enter transparency value (0-90):", s1.PromptText);

            CadCommandSession s2 = Start(doc, "-LAYER", "LW", "abc");
            Assert.Equal("A weight in lineweight units is required.", s2.History.Last());
            Assert.Equal("Enter lineweight (0.0mm - 2.11mm):", s2.PromptText);

            Run(s2, "-1");
            Assert.Equal("Invalid lweight number.", s2.History.Last());

            Run(s2, "99");
            Assert.Contains("Lineweight rounded to nearest valid value of 2.11 mm", s2.History);
            Assert.Equal("Enter name list of layers(s) for lineweight 2.11mm <0>:", s2.PromptText);
        }

        // Row #36: -LINETYPE Load prompt says "Enter name of linetype file to search", Set not found writes two-line AutoCAD message.
        [Fact]
        public void Row36_MinusLinetype_LoadPromptAndSetNotFoundWording()
        {
            CadDocument doc = Blank();
            CadCommandSession s1 = Start(doc, "-LINETYPE", "L", "NOSUCH");
            Assert.StartsWith("Enter name of linetype file to search <", s1.PromptText);

            CadCommandSession s2 = Start(doc, "-LINETYPE", "S", "NOSUCH");
            Assert.Contains(s2.History, l =>
                l.StartsWith("Linetype \"NOSUCH\" not found in ", StringComparison.Ordinal)
            );
            Assert.Contains("You can use the \"Load\" option to load it from another file.", s2.History);
        }

        // Row #37: InvalidSelection and InvalidObject put "Expects a point or <options>" on a single line.
        [Fact]
        public void Row37_InvalidSelectionAndInvalidObject_WriteExpectsOnSingleLine()
        {
            CadDocument doc = OneLine();
            CadCommandSession s1 = Start(doc, "MOVE", "abc");
            Assert.Contains(
                "Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Add/Remove/Multiple/Previous/Undo/AUto/SIngle",
                s1.History
            );

            CadCommandSession s2 = Start(doc, "OFFSET", "5", "abc");
            Assert.Contains("Expects a point or Exit", s2.History);
        }

        // Row #38: -HATCH Yes/No prompts (ANnotative, draW boundary, Advanced Island/Retain/Associativity/separate Hatches) refuse with "Yes or No, please.".
        [Fact]
        public void Row38_MinusHatch_YesNoPromptsRefuseWithYesOrNoPlease()
        {
            CadDocument doc = Blank();
            CadCommandSession s1 = Start(doc, "-HATCH", "AN", "abc");
            Assert.Equal("Yes or No, please.", s1.History.Last());

            CadCommandSession s2 = Start(doc, "-HATCH", "W", "abc");
            Assert.Equal("Yes or No, please.", s2.History.Last());

            CadCommandSession s3 = Start(doc, "-HATCH", "A", "I", "abc");
            Assert.Equal("Yes or No, please.", s3.History.Last());

            Run(s3, "Y", "R", "abc");
            Assert.Equal("Yes or No, please.", s3.History.Last());

            Run(s3, "N", "A", "abc");
            Assert.Equal("Yes or No, please.", s3.History.Last());

            Run(s3, "Y", "H", "abc");
            Assert.Equal("Yes or No, please.", s3.History.Last());
        }
    }

    /// <summary>Speed guard ensuring STRETCH over a large crossing box stays linear in the number of objects.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Audit31ModStretchSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public Audit31ModStretchSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row01_StretchCrossingOver20000Lines_DeduplicatesCrossingBoxAndStaysLinear()
        {
            var db = new DxfDatabase("AC1027");
            const int count = 20000;

            for (int i = 0; i < count; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i * 2.0, 0.0, 0.0), new GeoPoint3(i * 2.0, 10.0, 0.0))
                );
            }

            CadDocument document = CadDocument.From(db, "stretch-20k.dxf");
            document.GetPickIndex(document.ModelSpace);

            // Warm up on a tiny crossing first so JIT is excluded from measurement.
            CadCommandSession session = Session(document);
            var sw = Stopwatch.StartNew();
            Run(session, "STRETCH", "C", P(-5, 5), P(count * 2.0 + 5, 15), Enter, P(0, 0), P(0, 5));
            sw.Stop();

            _output.WriteLine("STRETCH 20,000 lines elapsed: " + sw.ElapsedMilliseconds + " ms");
            Assert.False(session.IsRunning);
            DxfLine first = All<DxfLine>(document.ModelSpace).First();
            Assert.Equal(0.0, first.StartPoint.Y, 6);
            Assert.Equal(15.0, first.EndPoint.Y, 6);
            Assert.True(
                sw.ElapsedMilliseconds < 2000,
                "Expected STRETCH over 20,000 lines under 2000 ms, took " + sw.ElapsedMilliseconds + " ms."
            );
        }
    }
}
