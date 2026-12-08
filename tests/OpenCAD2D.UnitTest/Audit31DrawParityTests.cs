using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 command-line prompt and validation parity tests for audit31 draw, text, dimension, style and spline
    /// findings (rows #5, #6, #7, #9, #15-#23, #30-#32, #39-#40).
    /// </summary>
    public sealed class Audit31DrawParityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        #region HIGH #5 - MLEADER

        [Fact]
        public void Row05_MLeader_InvalidTextAtArrowheadAndLanding_WritesInvalidInput()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "MLEADER", "abc");

            Assert.True(session.IsRunning);
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <Options>:",
                session.PromptText
            );

            Run(session, P(0, 0), "abc");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Specify leader landing location:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void Row05_MLeader_OptionsLoop_SupportsSubOptionsAndDrawsWithOverrides()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "MLEADER", "O");

            Assert.True(session.IsRunning);
            Assert.Equal(
                "Enter an option [Leader type/leader lAnding/Content type/Maxpoints/First angle/Second angle/eXit options] <eXit options>:",
                session.PromptText
            );

            Run(session, "abc");
            Assert.Equal("Invalid option keyword.", session.History.Last());

            Run(session, "L");
            Assert.Equal("Select a leader type [Straight/sPline/None] <Straight>:", session.PromptText);
            Run(session, "P");
            Assert.Equal(
                "Enter an option [Leader type/leader lAnding/Content type/Maxpoints/First angle/Second angle/eXit options] <Leader type>:",
                session.PromptText
            );

            Run(session, "A");
            Assert.Equal("Use landing [Yes/No] <Yes>:", session.PromptText);
            Run(session, "Y");
            Assert.StartsWith("Specify fixed landing distance <", session.PromptText, StringComparison.Ordinal);
            Run(session, "5");
            Assert.Equal(
                "Enter an option [Leader type/leader lAnding/Content type/Maxpoints/First angle/Second angle/eXit options] <leader lAnding>:",
                session.PromptText
            );

            Run(session, "M", "abc");
            Assert.Equal("Requires a positive integer.", session.History.Last());
            Run(session, "3");
            Assert.Equal(
                "Enter an option [Leader type/leader lAnding/Content type/Maxpoints/First angle/Second angle/eXit options] <Maxpoints>:",
                session.PromptText
            );

            Run(session, "C");
            Assert.Equal("Select a content type [Block/Mtext/None] <Mtext>:", session.PromptText);
            Run(session, "N");
            Assert.Equal(
                "Enter an option [Leader type/leader lAnding/Content type/Maxpoints/First angle/Second angle/eXit options] <Content type>:",
                session.PromptText
            );

            Run(session, "X");
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <Options>:",
                session.PromptText
            );

            Run(session, P(0, 0));
            Assert.Equal("Specify next point:", session.PromptText);
            Run(session, P(5, 5));
            Assert.Equal("Specify leader landing location:", session.PromptText);
            Run(session, P(10, 10));

            Assert.False(session.IsRunning);
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.Equal(DxfContentType.NoneContent, mleader.ContentType);
            Assert.Equal(DxfLeaderType.SplineLeader, mleader.LeaderLineType);
        }

        [Fact]
        public void Row05_MLeader_LandingFirstAndContentFirst_PromptAndCreateMLeader()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "MLEADER", "L");

            Assert.True(session.IsRunning);
            Assert.Equal(
                "Specify leader landing location or [leader arrowHead first/Content first/Options] <Options>:",
                session.PromptText
            );
            Run(session, "abc");
            Assert.Equal("Invalid Input.", session.History.Last());

            Run(session, P(20, 10));
            Assert.Equal("Specify leader arrowhead location:", session.PromptText);
            Run(session, P(0, 0), "Note L");
            Assert.False(session.IsRunning);

            DxfMLeader landed = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.Equal("Note L", landed.MText.Text);

            // Remembers landing-first order on next MLEADER, and switches to Content first on C.
            Run(session, "MLEADER");
            Assert.Equal(
                "Specify leader landing location or [leader arrowHead first/Content first/Options] <Options>:",
                session.PromptText
            );
            Run(session, "C");
            Assert.Equal(
                "Specify first corner of text or [leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, "abc");
            Assert.Equal("Point or option keyword required.", session.History.Last());
            Run(session, P(30, 20), P(50, 10), "Note C", P(10, 0));
            Assert.False(session.IsRunning);
            Assert.Equal(2, All<DxfMLeader>(document.ModelSpace).Count());
        }

        [Fact]
        public void Row05_R2_MLeader_NoneLeaderAndNoneContent_NextRunStillPromptsAndRemembersOptions()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "MLEADER", "O", "L", "N", "C", "N", "X");

            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfMLeader>(document.ModelSpace));

            // The next MLEADER must NOT exit immediately: AutoCAD 2021 (ml.txt) asks the arrowhead prompt.
            Run(session, "MLEADER");
            Assert.True(session.IsRunning);
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <Options>:",
                session.PromptText
            );

            // Options still shows <None> for both Leader type and Content type.
            Run(session, "O", "L");
            Assert.Equal("Select a leader type [Straight/sPline/None] <None>:", session.PromptText);
            Run(session, Enter, "C");
            Assert.Equal("Select a content type [Block/Mtext/None] <None>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void Row05_R2_MLeader_DefaultPathWithoutOptions_PreservesStyleEnableLanding()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            style.EnableDogleg = false;
            style.EnableLanding = true;

            CadCommandSession session = Start(document, "MLEADER", P(0, 0), P(20, 10), "Hi");
            Assert.False(session.IsRunning);

            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.True(mleader.EnableLanding);
            Assert.False(mleader.EnableDogleg);
        }

        [Fact]
        public void Row05_R2_MLeader_AngleConstraint_ProjectsOntoSnappedRayAsAutoCAD()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "MLEADER", "O", "C", "N", "F", "45", "X", P(0, 0));

            // Preview at (50, 100) must match the projected landing (75, 75) made when picked.
            PreviewTests.PreviewMakes(session, P(50, 100));
            Assert.False(session.IsRunning);

            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Near(new GeoPoint3(0, 0, 0), mleader.GetVertex(0, 0), 1E-6);
            Near(new GeoPoint3(75, 75, 0), mleader.GetVertex(0, 1), 1E-6);
        }

        [Fact]
        public void Row05_R2_MLeader_BlockContentFirst_MaxpointsZero_LeaderNone_AndContentFirstDefault()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "CIRCLE", P(0, 0), "2", "-BLOCK", "B1", P(0, 0), "L", Enter);

            // Block content first: prompt is "Specify insertion point for block or [...]".
            Run(session, "MLEADER", "O", "C", "B", "B1", "X", "C");
            Assert.Equal(
                "Specify insertion point for block or [leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, P(20, 10));
            Assert.Equal("Specify leader arrowhead location:", session.PromptText);
            Run(session, P(0, 0));
            Assert.False(session.IsRunning);

            DxfMLeader blockLeader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Near(new GeoPoint3(20, 10, 0), blockLeader.BlockPosition, 1E-6);
            Assert.Equal(1, blockLeader.LeaderCount);
            Near(new GeoPoint3(0, 0, 0), blockLeader.GetVertex(0, 0), 1E-6);
            // Standard dogleg = 8, B1 circle radius = 2, insertion = (20, 10) -> landing = (20 - 8 - 2, 10) = (10, 10).
            Near(new GeoPoint3(10, 10, 0), blockLeader.GetVertex(0, 1), 1E-6);

            // Leader type None with Mtext switches immediately to "Specify first corner of text or [...]".
            Run(session, "MLEADER", "O", "C", "M", "L", "N", "X");
            Assert.Equal(
                "Specify first corner of text or [leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, P(30, 20));
            Assert.Equal("Specify opposite corner:", session.PromptText);
            Run(session, P(50, 10), "NoLeader");
            Assert.False(session.IsRunning);
            DxfMLeader noLeader = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(DxfLeaderType.InVisibleLeader, noLeader.LeaderLineType);
            Assert.Equal(0, noLeader.LeaderCount);
            Assert.Equal(30.0, noLeader.MText.Location.X, 6);
            Assert.Equal(20.0, noLeader.MText.Width, 6);

            // Maxpoints 0 shows "Specify next point or [End] <End>:".
            Run(session, "MLEADER", "O", "L", "S", "C", "N", "M", "0", "X", P(0, 0));
            Assert.Equal("Specify next point or [End] <End>:", session.PromptText);
            Run(session, P(5, 5), P(10, 5), Enter);
            Assert.False(session.IsRunning);
            DxfMLeader unlimited = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, unlimited.VerticesCount(0));

            // Content first chosen while Content type = None remembers <Content first> default across runs.
            Run(session, "MLEADER", "C");
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <Content first>:",
                session.PromptText
            );
            Run(session, Esc, "MLEADER");
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <Content first>:",
                session.PromptText
            );
            Run(session, Esc);
        }

        [Fact]
        public void Row05_R2_MLeader_ContentFirstMText_PlacesBoxAtPickedCorners()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "MLEADER", "C", P(30, 20), P(50, 10), "BoxText", P(0, 0));

            Assert.False(session.IsRunning);
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.NotNull(mleader.MText);
            // Words stand at the picked left corner X=30 (not shifted past X=30 by gap+dogleg).
            Assert.Equal(30.0, mleader.MText.Location.X, 6);
            Assert.Equal(20.0, mleader.MText.Width, 6);
        }

        [Fact]
        public void Row05_R3_MLeader_BlockContentFirstLanding_LeaderNoneNoRoot_AndMlRun4Order_MatchAutoCAD()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            style.DoglegLength = 0.36;

            CadCommandSession session = Start(document, "CIRCLE", P(0, 0), "2", "-BLOCK", "B1", P(0, 0), "L", Enter);

            // AutoCAD 2021 mleader-r2.txt run 1: B1 (radius 2) at (20, 10), arrow (0, 0), dogleg 0.36 -> landing (17.64, 10).
            Run(session, "MLEADER", "O", "C", "B", "B1", "X", "C", P(20, 10), P(0, 0));
            Assert.False(session.IsRunning);
            DxfMLeader blockLeader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Near(new GeoPoint3(20, 10, 0), blockLeader.BlockPosition, 1E-6);
            Assert.Equal(1, blockLeader.LeaderCount);
            Near(new GeoPoint3(0, 0, 0), blockLeader.GetVertex(0, 0), 1E-6);
            Near(new GeoPoint3(17.64, 10, 0), blockLeader.GetVertex(0, 1), 1E-6);

            // AutoCAD 2021 mleader-r2.txt run 2: Leader type None + Block B1 at (30, 20) -> no leader root, BlockPosition (30, 20).
            Run(session, "MLEADER", "O", "L", "N", "C", "B", "B1", "X");
            Assert.Equal(
                "Specify insertion point for block or [leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, P(30, 20));
            Assert.False(session.IsRunning);
            DxfMLeader noLeaderBlock = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(30, 20, 0), noLeaderBlock.BlockPosition, 1E-6);
            Assert.Equal(0, noLeaderBlock.LeaderCount);
            Assert.Equal(0, noLeaderBlock.LeaderLineCount);
            AssertReopens(document);

            // AutoCAD 2021 ml.txt run 1 -> run 4: after None/None exit, setting Content type Block without re-picking
            // Leader type None keeps arrowhead-first prompt, then C asks "Specify insertion point for block or [...]".
            Run(session, "MLEADER", "O", "L", "N", "C", "N", "X");
            Assert.False(session.IsRunning);

            Run(session, "MLEADER", "O", "C", "B", "B1", "X");
            Assert.True(session.IsRunning);
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <Options>:",
                session.PromptText
            );
            Run(session, "C");
            Assert.Equal(
                "Specify insertion point for block or [leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, Esc);
        }

        #endregion

        #region HIGH #6 - -MTEXT

        [Fact]
        public void Row06_MinusMText_HeightWidthLineSpacingStyleColumnsAndOppositeCorner_ValidateAndLoop()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-MTEXT", P(0, 0));

            // Enter at opposite corner refuses and loops.
            Run(session, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("2D point or option keyword required.", session.History.Last());
            Assert.Equal(
                "Specify opposite corner or [Height/Justify/Line spacing/Rotation/Style/Width/Columns]:",
                session.PromptText
            );

            // Height rejects 0 and -5 with Value must be positive and nonzero. and loops.
            Run(session, "H", "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify height <2.5000>:", session.PromptText);
            Run(session, "-5");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify height <2.5000>:", session.PromptText);
            Run(session, "5");
            Assert.Equal(
                "Specify opposite corner or [Height/Justify/Line spacing/Rotation/Style/Width/Columns]:",
                session.PromptText
            );

            // Line spacing loops on invalid/out-of-range and rejects negative with Value must be positive.
            Run(session, "L", "E", "1.5");
            Assert.Equal(
                "Please specify a line spacing value between 2.0833 (0.25x) and 33.3333 (4x), inclusive.",
                session.History.Last()
            );
            Assert.Equal("Enter line spacing factor or distance <1x>:", session.PromptText);
            Run(session, "-1");
            Assert.Equal("Value must be positive.", session.History.Last());
            Assert.Equal("Enter line spacing factor or distance <1x>:", session.PromptText);
            Run(session, "1.5x");
            Assert.Equal(
                "Specify opposite corner or [Height/Justify/Line spacing/Rotation/Style/Width/Columns]:",
                session.PromptText
            );

            // Style rejects unknown style with "Invalid style name" and loops.
            Run(session, "S", "NOSUCH");
            Assert.Equal("Invalid style name", session.History.Last());
            Assert.Equal("Enter style name or [?] <Standard>:", session.PromptText);
            Run(session, "Standard");
            Assert.Equal(
                "Specify opposite corner or [Height/Justify/Line spacing/Rotation/Style/Width/Columns]:",
                session.PromptText
            );

            // Width rejects -1 with Value must be positive. and loops (does not exit).
            Run(session, "W", "-1");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive.", session.History.Last());
            Assert.Equal("Specify width:", session.PromptText);
            Run(session, "50", "Hello", Enter);
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfMText>(document.ModelSpace));
        }

        [Fact]
        public void Row06_MinusMText_Columns_ValidateAndLoop()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-MTEXT", P(0, 0), "C", "S");

            Run(session, "abc");
            Assert.Equal("Requires numeric value.", session.History.Last());
            Assert.Equal("Specify total width: <200.0000>:", session.PromptText);

            Run(session, "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Run(session, "-1");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Run(session, "200");

            // Number of columns loops silently on abc, 0, -1.
            int beforeCount = session.History.Count;
            Run(session, "abc");
            Assert.Equal("Specify number of columns: <2>:", session.PromptText);
            Assert.Equal(beforeCount + 1, session.History.Count);
            Run(session, "0");
            Assert.Equal("Specify number of columns: <2>:", session.PromptText);
            Run(session, "-1");
            Assert.Equal("Specify number of columns: <2>:", session.PromptText);
            Run(session, "2");

            // Gutter width rejects abc and -1.
            Run(session, "abc");
            Assert.Equal("Requires numeric value.", session.History.Last());
            Run(session, "-1");
            Assert.Equal("Value must be positive.", session.History.Last());
            Run(session, "10");

            // Column height rejects abc, 0, -1.
            Run(session, "abc");
            Assert.Equal("Requires numeric value.", session.History.Last());
            Run(session, "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Run(session, "-1");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Run(session, "20", "ColText", Enter);

            Assert.False(session.IsRunning);
            DxfMText mtext = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal(DxfColumnType.StaticColumns, mtext.ColumnType);
        }

        #endregion

        #region HIGH #7 - DIMRADIUS / DIMDIAMETER

        [Fact]
        public void Row07_DimRadiusAndDimDiameter_NonArcOrCirclePick_LoopsSelectPrompt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", P(20, 0), P(30, 0), Enter, "CIRCLE", P(0, 0), "10");

            Run(session, "DIMRADIUS", P(25, 0));
            Assert.True(session.IsRunning);
            Assert.Equal("Select arc or circle:", session.PromptText);
            Assert.Contains("Object selected is not a circle or arc.", session.History);

            Run(session, P(10, 0), P(15, 0));
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfRadialDimension>(document.ModelSpace));

            Run(session, "DIMDIAMETER", P(25, 0));
            Assert.True(session.IsRunning);
            Assert.Equal("Select arc or circle:", session.PromptText);
            Run(session, P(0, 10), P(0, 15));
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfDiametricDimension>(document.ModelSpace));
        }

        #endregion

        #region HIGH #9 - -STYLE

        [Fact]
        public void Row09_DashStyle_HeightWidthAndYesNoPrompts_ValidateAndLoop()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-STYLE", "S1", "txt.shx");

            // Annotative Yes/No refuses abc with "Yes or No, please."
            Run(session, "A", "abc");
            Assert.Equal("Yes or No, please.", session.History.Last());
            Assert.Equal("Create annotative text style [Yes/No] <Yes>:", session.PromptText);
            Run(session, "N");

            // Height refuses -1 with "Value must be positive." and loops (does not exit).
            Run(session, "-1");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive.", session.History.Last());
            Assert.Equal("Specify height of text or [Annotative] <0.0000>:", session.PromptText);
            Run(session, "0");

            // Width factor refuses abc with "Requires numeric value.", 0 and -1 immediately with "Value must be positive and nonzero."
            Run(session, "abc");
            Assert.Equal("Requires numeric value.", session.History.Last());
            Assert.Equal("Specify width factor <1.0000>:", session.PromptText);
            Run(session, "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify width factor <1.0000>:", session.PromptText);
            Run(session, "-1");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify width factor <1.0000>:", session.PromptText);
            Run(session, "1", "0");

            // Backwards, upside-down, vertical refuse abc with "Yes or No, please."
            Run(session, "abc");
            Assert.Equal("Yes or No, please.", session.History.Last());
            Run(session, "N", "abc");
            Assert.Equal("Yes or No, please.", session.History.Last());
            Run(session, "N", "abc");
            Assert.Equal("Yes or No, please.", session.History.Last());
            Run(session, "N");

            Assert.False(session.IsRunning);
            Assert.True(document.Database.TextStyleTable.Has("S1"));
        }

        #endregion

        #region MEDIUM #15 - LINE

        [Fact]
        public void Row15_Line_EnterWithNoPriorSegmentAndUndoAtFirstPoint_MatchAutoCAD()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", Enter);

            Assert.True(session.IsRunning);
            Assert.Equal("No line or arc to continue.", session.History.Last());
            Assert.Equal("Specify first point:", session.PromptText);

            Run(session, P(0, 0), "U");
            Assert.True(session.IsRunning);
            Assert.Equal("All segments already undone.", session.History.Last());
            Assert.Equal("Specify first point:", session.PromptText);

            Run(session, P(10, 0), P(20, 10), Enter);
            Assert.False(session.IsRunning);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(10, 0, 0), line.StartPoint);
            Near(new GeoPoint3(20, 10, 0), line.EndPoint);
        }

        #endregion

        #region MEDIUM #16 & #17 - PLINE

        [Fact]
        public void Row16_Pline_NegativeHalfwidthAndWidth_RefuseImmediatelyAndLoop()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "PLINE", P(0, 0), "H", "-1");

            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive.", session.History.Last());
            Assert.Equal("Specify starting half-width <0.0000>:", session.PromptText);

            Run(session, "2", "-1");
            Assert.Equal("Value must be positive.", session.History.Last());
            Assert.Equal("Specify ending half-width <2.0000>:", session.PromptText);

            Run(session, "2", "W", "-1");
            Assert.Equal("Value must be positive.", session.History.Last());
            Assert.Equal("Specify starting width <4.0000>:", session.PromptText);

            Run(session, "0", "0", P(10, 0), Enter);
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfPolyline>(document.ModelSpace));
        }

        [Fact]
        public void Row17_Pline_ArcIncludedAngle_ZeroAnd360RefuseNonzeroAndLoop()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "PLINE", P(0, 0), "A", "A", "0");

            Assert.True(session.IsRunning);
            Assert.Equal("Value must be nonzero.", session.History.Last());
            Assert.Equal("Specify included angle:", session.PromptText);

            Run(session, "360");
            Assert.Equal("Value must be nonzero.", session.History.Last());
            Assert.Equal("Specify included angle:", session.PromptText);

            Run(session, "90", P(10, 0));
            // Also check Radius -> Angle path.
            Run(session, "R", "10", "A", "0");
            Assert.Equal("Value must be nonzero.", session.History.Last());
            Assert.Equal("Specify included angle:", session.PromptText);
            Run(session, "360");
            Assert.Equal("Value must be nonzero.", session.History.Last());
            Run(session, "90", "0", Enter);
            Assert.False(session.IsRunning);
        }

        #endregion

        #region MEDIUM #18 - CIRCLE

        [Fact]
        public void Row18_Circle_3PCollinear_2PCoincident_AndTtrRefusal_MatchAutoCAD()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CIRCLE", "3P", P(0, 0), P(10, 0), P(20, 0));
            Assert.False(session.IsRunning);
            Assert.Equal("*Invalid*", session.History.Last());

            Run(session, "CIRCLE", "2P", P(0, 0), P(0, 0));
            Assert.False(session.IsRunning);
            Assert.Equal("*Invalid*", session.History.Last());

            Run(session, "CIRCLE", "T", "abc");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires a TAN object-snap and selection of Circle, Arc, or Line.", session.History.Last());

            Run(session, P(100, 100));
            Assert.True(session.IsRunning);
            Assert.Equal("Requires a TAN object-snap and selection of Circle, Arc, or Line.", session.History.Last());
            Run(session, Esc);
        }

        #endregion

        #region MEDIUM #19 - ARC

        [Fact]
        public void Row19_Arc_ZeroRadiusZeroChordAndCollinear3P_MatchAutoCAD()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "ARC", P(0, 0), "E", P(10, 0), "R", "0");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be nonzero.", session.History.Last());
            Assert.StartsWith("Specify radius of arc", session.PromptText, StringComparison.Ordinal);
            Run(session, "10");
            Assert.False(session.IsRunning);

            Run(session, "ARC", "C", P(0, 0), P(10, 0), "L", "0");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be nonzero.", session.History.Last());
            Assert.StartsWith("Specify length of chord", session.PromptText, StringComparison.Ordinal);
            Run(session, "10");
            Assert.False(session.IsRunning);

            Run(session, "ARC", P(0, 0), P(10, 0), P(20, 0));
            Assert.False(session.IsRunning);
            Assert.Equal("*Invalid*", session.History.Last());
        }

        #endregion

        #region MEDIUM #20 - RECTANG Area

        [Fact]
        public void Row20_Rectang_AreaRefusalAndZeroLengthWidthExit_MatchAutoCAD()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "RECTANG", P(0, 0), "A", "abc");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires numeric value.", session.History.Last());

            Run(session, "50", "L", "0");
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));

            Run(session, "RECTANG", P(0, 0), "A", "50", "W", "0");
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
        }

        #endregion

        #region MEDIUM #21 - POLYGON

        [Fact]
        public void Row21_Polygon_ZeroAndNegativeRadius_RefusePositiveAndNonzeroAndLoop()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "POLYGON", "6", P(0, 0), "I", "0");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify radius of circle:", session.PromptText);

            Run(session, "-5");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify radius of circle:", session.PromptText);

            Run(session, "10");
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfPolyline>(document.ModelSpace));
        }

        #endregion

        #region MEDIUM #22 - ELLIPSE

        [Fact]
        public void Row22_Ellipse_ZeroAndNegativeOtherAxis_RefusePositiveAndNonzeroAndLoop()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "ELLIPSE", P(0, 0), P(10, 0), "0");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify distance to other axis or [Rotation]:", session.PromptText);

            Run(session, "-5");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify distance to other axis or [Rotation]:", session.PromptText);

            Run(session, "3");
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfEllipse>(document.ModelSpace));
        }

        #endregion

        #region MEDIUM #23 - SPLINE Object

        [Fact]
        public void Row23_Spline_ObjectPrompt_MatchesMethodFitAndCv()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "SPLINE", "O");
            Assert.True(session.IsRunning);
            Assert.Equal("Select spline-fit polyline:", session.PromptText);
            Run(session, Esc);

            Run(session, "SPLINE", "M", "CV", "O");
            Assert.True(session.IsRunning);
            Assert.Equal("Select polyline:", session.PromptText);
            Run(session, Esc);
        }

        #endregion

        #region MEDIUM #30 - TEXT / -TEXT Style

        [Fact]
        public void Row30_MinusText_StyleUnknownName_ReportsAndLoopsPrompt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-TEXT", "S", "NOSUCH");

            Assert.True(session.IsRunning);
            Assert.Equal("Cannot find text style \"NOSUCH\".", session.History.Last());
            Assert.Equal("Enter style name or [?] <Standard>:", session.PromptText);

            Run(session, "Standard");
            Assert.Equal("Specify start point of text or [Justify/Style]:", session.PromptText);
            Run(session, Esc);
        }

        #endregion

        #region MEDIUM #31 - Dimensions (DIMLINEAR, DIMALIGNED, DIMRADIUS, DIMANGULAR)

        [Fact]
        public void Row31_Dimensions_RefusalsMeasuredOutputAndAngularNonAssociative_MatchAutoCAD()
        {
            CadDocument document = Blank();
            StandardCurrent(document.Database);
            document.Database.Dimzin = 0;
            document.Database.DimStyleTable["Standard"].Dimzin = 0;
            CadCommandSession session = Start(document, "DIMLINEAR", "abc");
            Assert.Equal("Invalid point input.", session.History.Last());

            Run(session, P(0, 0), "abc");
            Assert.Equal("Invalid point input.", session.History.Last());

            Run(session, P(10, 0), "T", "Custom", "A", "abc");
            Assert.Equal("Invalid Input.", session.History.Last());
            Run(session, "45", "R", "abc");
            Assert.Equal("Invalid Input.", session.History.Last());
            Run(session, "0", P(5, 5));
            Assert.False(session.IsRunning);
            // Measured value, not custom override "Custom".
            Assert.Equal("Dimension text = 10.0000", session.History.Last());

            // DIMALIGNED: Invalid point input, Invalid Input on angle, measured value on T override.
            Run(session, "DIMALIGNED", "abc");
            Assert.Equal("Invalid point input.", session.History.Last());
            Run(session, P(0, 0), "abc");
            Assert.Equal("Invalid point input.", session.History.Last());
            Run(session, P(10, 10), "T", "Custom", "A", "abc");
            Assert.Equal("Invalid Input.", session.History.Last());
            Run(session, "0", P(5, 10));
            Assert.Equal("Dimension text = 14.1421", session.History.Last());

            // DIMRADIUS / DIMDIAMETER: no "R" or "%%c" prefix in "Dimension text = ...".
            Run(session, "CIRCLE", P(50, 0), "10");
            Run(session, "DIMRADIUS", P(60, 0));
            Assert.Contains("Dimension text = 10.0000", session.History);
            Assert.DoesNotContain("Dimension text = R10.0000", session.History);
            Run(session, P(65, 0));

            Run(session, "DIMDIAMETER", P(50, 10));
            Assert.Contains("Dimension text = 20.0000", session.History);
            Assert.DoesNotContain("Dimension text = %%c20.0000", session.History);
            Run(session, P(50, 15));

            // DIMANGULAR <specify vertex>: Invalid point input, Non-associative dimension created, measured value.
            Run(session, "DIMANGULAR", Enter, "abc");
            Assert.Equal("Invalid point input.", session.History.Last());
            Run(session, P(0, 0), "abc");
            Assert.Equal("Invalid point input.", session.History.Last());
            Run(session, P(10, 0), "abc");
            Assert.Equal("Invalid point input.", session.History.Last());
            Run(session, P(0, 10));
            Assert.Contains("Non-associative dimension created.", session.History);
            Run(session, "T", "Custom", "A", "abc");
            Assert.Equal("Invalid Input.", session.History.Last());
            Run(session, "0", P(5, 5));
            Assert.Equal("Dimension text = 90", session.History.Last());
        }

        #endregion

        #region MEDIUM #32 - QLEADER

        [Fact]
        public void Row32_QLeader_InvalidTextAtFirstNextAndWidth_WritesInvalidInput()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "QLEADER", "abc");
            Assert.Equal("Invalid Input.", session.History.Last());

            Run(session, P(0, 0), "abc");
            Assert.Equal("Invalid Input.", session.History.Last());

            Run(session, P(10, 10), P(20, 10), "abc");
            Assert.Equal("Invalid Input.", session.History.Last());
            Run(session, Esc);
        }

        #endregion

        #region LOW #39 & #40 (in-scope draw/curve/spline wording)

        [Fact]
        public void Row39_DrawPolylineArcEllipse_MinorRefusalAndInvalidWording_MatchAutoCAD()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "PLINE", P(0, 0), "abc");
            Assert.Equal("2D point or option keyword required.", session.History.Last());

            Run(session, "A", "abc");
            Assert.Equal("2D point or option keyword required.", session.History.Last());

            // PLINE Arc Angle Radius refuses abc with "two points".
            Run(session, "A", "90", "R", "abc");
            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Run(session, Esc);

            // PLINE Arc Second pt collinear prints plain "*Invalid*".
            Run(session, "PLINE", P(0, 0), "A", "S", P(5, 0), P(10, 0));
            Assert.Equal("*Invalid*", session.History.Last());
            Run(session, Esc);

            // ARC Enter with no prior line/arc prints "No line or arc to continue." then "*Invalid*".
            CadDocument fresh = Blank();
            CadCommandSession freshSession = Start(fresh, "ARC", Enter);
            Assert.False(freshSession.IsRunning);
            Assert.Equal("*Invalid*", freshSession.History.Last());
            Assert.Equal("No line or arc to continue.", freshSession.History[freshSession.History.Count - 2]);

            // ARC Center endpoint refuses abc with "2D point or option keyword required.".
            Run(freshSession, "ARC", "C", P(0, 0), P(10, 0), "abc");
            Assert.Equal("2D point or option keyword required.", freshSession.History.Last());
            Run(freshSession, Esc);

            // ELLIPSE Rotation 90 prints plain "*Invalid*".
            Run(freshSession, "ELLIPSE", P(0, 0), P(10, 0), "R", "90");
            Assert.False(freshSession.IsRunning);
            Assert.Equal("*Invalid*", freshSession.History.Last());
        }

        [Fact]
        public void Row40_Spline_CvSecondPointAndFitToleranceRefusals_MatchAutoCAD()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "SPLINE", "M", "CV", P(0, 0), "abc");
            Assert.Equal("Point or option keyword required.", session.History.Last());
            Run(session, Esc);

            Run(session, "SPLINE", "M", "F", P(0, 0), "L", "abc");
            Assert.Equal("Requires numeric distance or second point.", session.History.Last());
            Run(session, Esc);
        }

        #endregion
    }
}
