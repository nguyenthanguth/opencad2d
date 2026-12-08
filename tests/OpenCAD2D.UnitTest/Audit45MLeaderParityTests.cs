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
    /// AutoCAD 2021 parity tests for audit45 MLEADER findings (rows #1, #2, #3, #9, #16):
    /// style defaults and default text, vertical/side attachment layout and TextAlignAlwaysLeft,
    /// multi-point/unlimited Landing-first and Content-first leaders with angle constraints,
    /// Options validation loops/messages, and prompt default transitions.
    /// </summary>
    public sealed class Audit45MLeaderParityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfMLeaderStyle AddCustomStyle(
            CadDocument document,
            string name,
            Action<DxfMLeaderStyle> configure
        )
        {
            Assert.True(CadMLeaderStyleEditor.Add(document, name, "Standard").Succeeded);
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, name);
            style.TextHeight = 0.18;
            style.ArrowSize = 0.18;
            style.DoglegLength = 0.36;
            style.LandingGap = 0.09;
            configure(style);
            document.Database.MLeaderstyle = name;
            return style;
        }

        #region Row 1 - Style defaults (MaxPoints, Angles, DefaultMText)

        [Fact]
        public void Row01_MLeader_ReadsMaxPointsAndAngleConstraintsFromCurrentStyle()
        {
            CadDocument document = BlankWithMLeaderStyle();
            AddCustomStyle(document, "CMLS_ANG", s =>
            {
                s.MaxLeaderSegmentsPoints = 3;
                s.FirstSegmentAngleConstraint = DxfAngleConstraint.Degrees045;
                s.SecondSegmentAngleConstraint = DxfAngleConstraint.Degrees030;
            });

            CadCommandSession session = Start(document, "MLEADER", "O", "M");
            Assert.Equal("Enter the maximum points for leader line <3>:", session.PromptText);
            Run(session, Enter, "F");
            Assert.Equal("Enter first angle constraint <45>:", session.PromptText);
            Run(session, Enter, "S");
            Assert.Equal("Enter second angle constraint <30>:", session.PromptText);
            Run(session, Enter, "X");

            // Segment 1 from (0,0) to (10,8) snaps to 45 deg -> (9,9); segment 2 from (9,9) to (19,11) snaps to 0 deg (mult of 30) -> (19,9).
            Run(session, P(0, 0));
            Assert.Equal("Specify next point:", session.PromptText);
            Run(session, P(10, 8));
            Assert.Equal("Specify leader landing location:", session.PromptText);
            Run(session, P(19, 11), "Styled");
            Assert.False(session.IsRunning);

            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.Equal(3, mleader.VerticesCount(0));
            Near(new GeoPoint3(0, 0, 0), mleader.GetVertex(0, 0), 1E-6);
            Near(new GeoPoint3(9, 9, 0), mleader.GetVertex(0, 1), 1E-6);
            Near(new GeoPoint3(19, 9, 0), mleader.GetVertex(0, 2), 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void Row01_MLeader_DefaultMText_PromptsOverwriteInAllPlacementOrders()
        {
            CadDocument document = BlankWithMLeaderStyle();
            AddCustomStyle(document, "CMLS_DEF", s =>
            {
                s.DefaultMText = new DxfMText { Contents = "DEF_NOTE" };
            });

            // Arrowhead first, No (default) keeps DEF_NOTE.
            CadCommandSession session = Start(document, "MLEADER", P(0, 0), P(10, 10));
            Assert.Equal("Overwrite default text [Yes/No] <No>:", session.PromptText);
            Run(session, "N");
            Assert.False(session.IsRunning);
            Assert.Equal("DEF_NOTE", All<DxfMLeader>(document.ModelSpace).Last().MText.Contents);

            // Arrowhead first, Yes asks Enter text:.
            Run(session, "MLEADER", P(0, 20), P(10, 30), "Y");
            Assert.Equal("Enter text:", session.PromptText);
            Run(session, "Custom1");
            Assert.False(session.IsRunning);
            Assert.Equal("Custom1", All<DxfMLeader>(document.ModelSpace).Last().MText.Contents);

            // Landing first also asks Overwrite default text [Yes/No] <No>:.
            Run(session, "MLEADER", "L", P(20, 0), P(0, 0));
            Assert.Equal("Overwrite default text [Yes/No] <No>:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("DEF_NOTE", All<DxfMLeader>(document.ModelSpace).Last().MText.Contents);

            // Content first with DefaultMText offers OVerwrite and uses DEF_NOTE directly when picking a point.
            Run(session, "MLEADER", "C");
            Assert.Equal(
                "Specify insertion point for text or [OVerwrite/leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, P(30, 20), P(10, 0));
            Assert.False(session.IsRunning);
            Assert.Equal("DEF_NOTE", All<DxfMLeader>(document.ModelSpace).Last().MText.Contents);

            // Content first with OVerwrite switches to Specify first corner of text -> opposite corner -> Enter text.
            Run(session, "MLEADER", "OV");
            Assert.Equal(
                "Specify first corner of text or [leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, P(30, 40), P(45, 30), "Overwritten", P(10, 20));
            Assert.False(session.IsRunning);
            Assert.Equal("Overwritten", All<DxfMLeader>(document.ModelSpace).Last().MText.Contents);
            AssertReopens(document);
        }

        #endregion

        #region Row 2 - Vertical attachment, Left/Right attachments, TextAlignAlwaysLeft

        [Fact]
        public void Row02_LandWords_VerticalAttachment_AboveBelowMultilineAndAlwaysLeft()
        {
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            AddCustomStyle(document, "CMLSV", s =>
            {
                s.TextAttachmentDirection = DxfTextAttachmentDirection.AttachmentVertical;
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentCenter, DxfLeaderDirectionType.BottomLeader);
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentCenter, DxfLeaderDirectionType.TopLeader);
            });

            // Above (landing.Y >= arrow.Y): TopCenter at (10, 10 + 0.09 + 0.18 = 10.27), no horizontal dogleg.
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "B-12");
            DxfMLeader above = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopCenter, above.MText.Attachment);
            Assert.Equal(10.0, above.MText.Location.X, 6);
            Assert.Equal(10.27, above.MText.Location.Y, 4);
            Assert.Equal(new GeoPoint3(0, 0, 0), above.GetFirstVertex(0));
            Assert.Equal(new GeoPoint3(10, 10, 0), above.GetLastVertex(0));
            // Explode draws no dogleg DxfLine and a single leader polyline.
            Assert.Empty(above.Explode().OfType<DxfLine>());
            Assert.Single(above.Explode().OfType<DxfPolyline>());

            // Below (landing.Y < arrow.Y): TopCenter at (10, 10 - 0.09 = 9.91), dogleg dir (-1, 0, 0).
            Run(Session(document), "MLEADER", P(0, 20), P(10, 10), "B-12");
            DxfMLeader below = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopCenter, below.MText.Attachment);
            Assert.Equal(10.0, below.MText.Location.X, 6);
            Assert.Equal(9.91, below.MText.Location.Y, 4);
            Assert.Equal(new GeoVector3(-1, 0, 0), below.GetDogleg(0));

            // 2-line above: whole = 0.18 + 5/3 * 0.18 = 0.48 -> Y = 10 + 0.09 + 0.48 = 10.57.
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "L1\\PL2");
            DxfMLeader above2 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(10.57, above2.MText.Location.Y, 4);

            // Vertical + TextAlignAlwaysLeft = true: TopLeft shifted left by half width.
            AddCustomStyle(document, "CMLSV_AL", s =>
            {
                s.TextAttachmentDirection = DxfTextAttachmentDirection.AttachmentVertical;
                s.TextAlignAlwaysLeft = true;
            });
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "B-12");
            DxfMLeader vertAl = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopLeft, vertAl.MText.Attachment);
            Assert.True(vertAl.MText.Location.X < 10.0, $"Expected X < 10.0, got {vertAl.MText.Location.X}");
            Assert.Equal(10.27, vertAl.MText.Location.Y, 4);
            AssertReopens(document);
        }

        [Fact]
        public void Row02_LandWords_HorizontalAttachmentsAndTextAlignAlwaysLeft()
        {
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            AddCustomStyle(document, "CMLS1", s =>
            {
                s.DoglegLength = 1.2;
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentTopOfTop, DxfLeaderDirectionType.LeftLeader);
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentAllLine, DxfLeaderDirectionType.RightLeader);
                s.TextAlignAlwaysLeft = true;
            });

            // Right of arrow (LeftLeader = TopOfTop): Y = 10.0 (not 10.09), X = 10 + 1.2 + 0.09 = 11.29, TopLeft.
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "B-12");
            DxfMLeader rightSide = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopLeft, rightSide.MText.Attachment);
            Assert.Equal(11.29, rightSide.MText.Location.X, 6);
            Assert.Equal(10.0, rightSide.MText.Location.Y, 6);
            Assert.Equal("B-12", rightSide.MText.Contents);

            // Left of arrow (RightLeader = AllLine, TextAlignAlwaysLeft = true):
            // \L prepended, Y = 10 + 0.18 + 0.18/5 = 10.216, TopLeft, X < 40 - 1.29 (= 38.71) by measured width.
            Run(Session(document), "MLEADER", P(50, 0), P(40, 10), "B-12");
            DxfMLeader leftSide = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopLeft, leftSide.MText.Attachment);
            Assert.StartsWith("\\L", leftSide.MText.Contents, StringComparison.Ordinal);
            Assert.Equal(10.216, leftSide.MText.Location.Y, 4);
            Assert.True(
                leftSide.MText.Location.X < 38.71 - 0.1,
                $"Expected X shifted left by text width below 38.71, got {leftSide.MText.Location.X}"
            );

            // AttachmentMiddle (2) on 2-line text: whole = 0.48 -> Y = 10 + 0.24 = 10.24.
            AddCustomStyle(document, "CMLS_MID", s =>
            {
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentMiddle, DxfLeaderDirectionType.LeftLeader);
            });
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "L1\\PL2");
            DxfMLeader mid2 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(10.24, mid2.MText.Location.Y, 4);

            // AttachmentBottomOfBottom (4) on 2-line text: whole = 0.48 -> Y = 10 + 0.48 = 10.48.
            AddCustomStyle(document, "CMLS_BOT", s =>
            {
                s.SetTextAttachmentType(
                    DxfTextAttachmentType.AttachmentBottomOfBottom,
                    DxfLeaderDirectionType.LeftLeader
                );
            });
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "L1\\PL2");
            DxfMLeader bot2 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(10.48, bot2.MText.Location.Y, 4);
            AssertReopens(document);
        }

        #endregion

        #region Row 3 - Maxpoints > 2 and 0 in Landing/Content first, angles, right-side MText, Block landing

        [Fact]
        public void Row03_LandingFirstAndContentFirst_SupportMaxPoints3And4And0AndAngleMapping()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeaderStyle std = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            std.TextHeight = 0.18;
            std.DoglegLength = 0.36;
            std.LandingGap = 0.09;

            // Arrowhead first with Maxpoints = 0 disables angle constraints (F=45, S=30 ignored).
            CadCommandSession session = Start(
                document,
                "MLEADER",
                "O",
                "L",
                "S",
                "C",
                "N",
                "M",
                "0",
                "F",
                "45",
                "S",
                "30",
                "X",
                P(0, 60),
                P(10, 62),
                P(20, 69),
                Enter
            );
            Assert.False(session.IsRunning);
            DxfMLeader ahM0 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, ahM0.VerticesCount(0));
            Near(new GeoPoint3(0, 60, 0), ahM0.GetVertex(0, 0), 1E-6);
            Near(new GeoPoint3(10, 62, 0), ahM0.GetVertex(0, 1), 1E-6);
            Near(new GeoPoint3(20, 69, 0), ahM0.GetVertex(0, 2), 1E-6);

            // Landing first with M=3, F=30, S=45:
            // AutoCAD 2021 probe3b LF_M3_F30_S45: landing (50,20), next (40,24) -> S=45 snaps to (40,20),
            // arrowhead (30,28) -> F=30 snaps to (29.035898, 26.330127).
            Run(session, "MLEADER", "O", "M", "3", "F", "30", "S", "45", "X", "L", P(50, 20));
            Assert.Equal("Specify next point:", session.PromptText);
            Run(session, P(40, 24));
            Assert.Equal("Specify leader arrowhead location:", session.PromptText);
            Run(session, P(30, 28));
            Assert.False(session.IsRunning);
            DxfMLeader lfM3 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, lfM3.VerticesCount(0));
            Near(new GeoPoint3(29.035898, 26.330127, 0), lfM3.GetVertex(0, 0), 1E-4);
            Near(new GeoPoint3(40, 20, 0), lfM3.GetVertex(0, 1), 1E-4);
            Near(new GeoPoint3(50, 20, 0), lfM3.GetVertex(0, 2), 1E-4);

            // Landing first with M=4, F=30, S=45:
            // AutoCAD 2021 probe3b LF_M4_F30_S45: (50,40) -> (40,44) unconstrained -> (30,48) S=45 -> (30,44) -> (20,52) F=30 -> (19.0359, 50.3301).
            Run(session, "MLEADER", "O", "M", "4", "X", P(50, 40), P(40, 44), P(30, 48), P(20, 52));
            Assert.False(session.IsRunning);
            DxfMLeader lfM4 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(4, lfM4.VerticesCount(0));
            Near(new GeoPoint3(19.035898, 50.330127, 0), lfM4.GetVertex(0, 0), 1E-4);
            Near(new GeoPoint3(30, 44, 0), lfM4.GetVertex(0, 1), 1E-4);
            Near(new GeoPoint3(40, 44, 0), lfM4.GetVertex(0, 2), 1E-4);
            Near(new GeoPoint3(50, 40, 0), lfM4.GetVertex(0, 3), 1E-4);

            // Landing first with M=0: asks "Specify next point or [End] <End>:", unconstrained, reversed to arrow..landing.
            Run(session, "MLEADER", "O", "M", "0", "X", P(50, 80));
            Assert.Equal("Specify next point or [End] <End>:", session.PromptText);
            Run(session, P(40, 82), P(30, 90), Enter);
            Assert.False(session.IsRunning);
            DxfMLeader lfM0 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, lfM0.VerticesCount(0));
            Near(new GeoPoint3(30, 90, 0), lfM0.GetVertex(0, 0), 1E-6);
            Near(new GeoPoint3(40, 82, 0), lfM0.GetVertex(0, 1), 1E-6);
            Near(new GeoPoint3(50, 80, 0), lfM0.GetVertex(0, 2), 1E-6);

            // Content first MText with M=3, F=30, S=45:
            // AutoCAD 2021 probe3b CF_MTXT_M3_F30_S45: landing (99.55, -0.09), next (90,4) -> (92.73, 6.73), arrow (80,8) -> (80, 6.73).
            Run(
                session,
                "MLEADER",
                "O",
                "C",
                "M",
                "M",
                "3",
                "F",
                "30",
                "S",
                "45",
                "X",
                "C",
                P(100, 0),
                P(115, -10),
                "CF3"
            );
            Assert.Equal("Specify next point:", session.PromptText);
            Run(session, P(90, 4));
            Assert.Equal("Specify leader arrowhead location:", session.PromptText);
            Run(session, P(80, 8));
            Assert.False(session.IsRunning);
            DxfMLeader cfM3 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, cfM3.VerticesCount(0));
            Near(new GeoPoint3(80, 6.73, 0), cfM3.GetVertex(0, 0), 1E-2);
            Near(new GeoPoint3(92.73, 6.73, 0), cfM3.GetVertex(0, 1), 1E-2);
            Near(new GeoPoint3(99.55, -0.09, 0), cfM3.GetVertex(0, 2), 1E-2);

            // Content first MText with M=0: asks "Specify next point or [End] <End>:", unconstrained.
            Run(session, "MLEADER", "O", "M", "0", "X", P(100, 60), P(115, 50), "CFM0");
            Assert.Equal("Specify next point or [End] <End>:", session.PromptText);
            Run(session, P(90, 62), P(80, 65), Enter);
            Assert.False(session.IsRunning);
            DxfMLeader cfM0 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, cfM0.VerticesCount(0));
            Near(new GeoPoint3(80, 65, 0), cfM0.GetVertex(0, 0), 1E-6);
            Near(new GeoPoint3(90, 62, 0), cfM0.GetVertex(0, 1), 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void Row03_ContentFirst_MTextArrowOnRightAndBlockAngleFromLanding()
        {
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            DxfMLeaderStyle std = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            std.TextHeight = 0.18;
            std.DoglegLength = 0.36;
            std.LandingGap = 0.09;

            // Content first MText box (100,100)-(115,90), "RightArr", arrow on right at (130,110).
            // Text stays anchored near boxLeft=100 (NOT boxRight=115), landing is right of actual text width (<< 115).
            CadCommandSession session = Start(
                document,
                "MLEADER",
                "C",
                P(100, 100),
                P(115, 90),
                "RightArr",
                P(130, 110)
            );
            Assert.False(session.IsRunning);
            DxfMLeader cfRight = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.Equal(DxfAttachmentPoint.TopRight, cfRight.MText.Attachment);
            Assert.True(
                cfRight.MText.Location.X > 100.0 && cfRight.MText.Location.X < 105.0,
                $"Expected MText right edge near boxLeft + actualWidth, got {cfRight.MText.Location.X}"
            );
            Assert.Equal(100.0, cfRight.MText.Location.Y, 4);
            Assert.Equal(cfRight.MText.Location.X + 0.45, cfRight.GetLastVertex(0).X, 4);

            // Content first Block with First angle = 45:
            // AutoCAD 2021 01b:799-804: circle radius 2 at (50,80), dogleg 0.36 -> landing (47.64,80),
            // arrow input (40,70) constrained around landing (47.64,80) at 45 deg -> (38.82, 71.18).
            Run(session, "CIRCLE", P(0, 0), "2", "-BLOCK", "BLK1", P(0, 0), "L", Enter);
            Run(session, "MLEADER", "O", "C", "B", "BLK1", "M", "2", "F", "45", "X", P(50, 80), P(40, 70));
            Assert.False(session.IsRunning);
            DxfMLeader cfBlk = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(47.64, 80, 0), cfBlk.GetLastVertex(0), 1E-4);
            Near(new GeoPoint3(38.82, 71.18, 0), cfBlk.GetFirstVertex(0), 1E-2);
            AssertReopens(document);
        }

        #endregion

        #region Row 9 - Options validation and error messages

        [Fact]
        public void Row09_MLeaderOptions_ValidatesMaxPointsAnglesAndLandingDistance()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "MLEADER", "O", "M");

            // Maxpoints: non-integer -> Requires a positive integer.; negative -> Value must be positive.; 1 -> Invalid Input.
            Run(session, "abc");
            Assert.Equal("Requires a positive integer.", session.History.Last());
            Assert.Equal("Enter the maximum points for leader line <2>:", session.PromptText);

            Run(session, "-1");
            Assert.Equal("Value must be positive.", session.History.Last());
            Assert.Equal("Enter the maximum points for leader line <2>:", session.PromptText);

            Run(session, "1");
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Enter the maximum points for leader line <2>:", session.PromptText);

            Run(session, "0");
            Assert.StartsWith("Enter an option", session.PromptText, StringComparison.Ordinal);

            // Fixed landing distance: negative -> Value must be positive. and loops; 0 accepted.
            Run(session, "A", "Y", "-5");
            Assert.Equal("Value must be positive.", session.History.Last());
            Assert.StartsWith("Specify fixed landing distance <", session.PromptText, StringComparison.Ordinal);
            Run(session, "0");
            Assert.StartsWith("Enter an option", session.PromptText, StringComparison.Ordinal);

            // First angle: only {15, 30, 45, 60, 90, 180} accepted; 0, 10, 20, 120, -15, 360 -> Invalid Input. and loop.
            Run(session, "F");
            foreach (string bad in new[] { "0", "10", "20", "120", "-15", "360" })
            {
                Run(session, bad);
                Assert.Equal("Invalid Input.", session.History.Last());
                Assert.Equal("Enter first angle constraint <0>:", session.PromptText);
            }

            foreach (string good in new[] { "15", "30", "45", "60", "90", "180" })
            {
                Run(session, good);
                Assert.Equal(
                    "Enter an option [Leader type/leader lAnding/Content type/Maxpoints/First angle/Second angle/eXit options] <First angle>:",
                    session.PromptText
                );
                if (good != "180")
                {
                    Run(session, "F");
                }
            }

            // Second angle: same set {15, 30, 45, 60, 90, 180}; rejects 0 and 20 with Invalid Input. and loops.
            Run(session, "S", "0");
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Enter second angle constraint <0>:", session.PromptText);
            Run(session, "20");
            Assert.Equal("Invalid Input.", session.History.Last());
            Run(session, "60");
            Assert.Equal(
                "Enter an option [Leader type/leader lAnding/Content type/Maxpoints/First angle/Second angle/eXit options] <Second angle>:",
                session.PromptText
            );
            Run(session, Esc);
        }

        #endregion

        #region Row 16 - Opposite corner refusal and per-order default transitions

        [Fact]
        public void Row16_MLeaderPrompts_OppositeCornerRefusalAndPerOrderDefaults()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "MLEADER");

            // Switching orders remembers the last keyword picked at each prompt (AutoCAD 2021 probe3:558-587).
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <Options>:",
                session.PromptText
            );
            Run(session, "L");
            Assert.Equal(
                "Specify leader landing location or [leader arrowHead first/Content first/Options] <Options>:",
                session.PromptText
            );
            Run(session, "H");
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <leader Landing first>:",
                session.PromptText
            );
            Run(session, "C");
            Assert.Equal(
                "Specify first corner of text or [leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, "L");
            Assert.Equal(
                "Specify leader landing location or [leader arrowHead first/Content first/Options] <leader arrowHead first>:",
                session.PromptText
            );
            Run(session, "C");
            Assert.Equal(
                "Specify first corner of text or [leader arrowHead first/leader Landing first/Options] <leader Landing first>:",
                session.PromptText
            );

            // Specify opposite corner refuses non-point text with "Point or option keyword required." (AutoCAD 2021 01:142-144).
            Run(session, P(0, 0), "abc");
            Assert.Equal("Point or option keyword required.", session.History.Last());
            Assert.Equal("Specify opposite corner:", session.PromptText);
            Run(session, Esc);

            // In Content first (reached from H -> C so H remembers <Content first>), entering Options and setting
            // Content type = None falls back to Arrowhead first with <Content first> (AutoCAD 2021 probe3b:342-348).
            Run(session, "MLEADER", "O", "C", "N", "X");
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <Content first>:",
                session.PromptText
            );
            Run(session, Esc);
        }

        #endregion
    }
}
