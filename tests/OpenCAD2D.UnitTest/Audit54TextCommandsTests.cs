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
    /// Parity tests for audit54 rows H3, H4, H5, H6, M1 and M2 against AutoCAD 2021 (measured in headless accoreconsole):
    /// -TEXT Enter-to-continue after Align (72=3), SCALETEXT on MTEXT with inline \H codes and Match/Reference/Paper prompts,
    /// LIST of TEXT and MTEXT preserving formatting codes, text system variables (TEXTFILL, TEXTEVAL, TSPACEFAC, TSPACETYPE,
    /// MTEXTCOLUMN, MTEXTFIXED, TEXTEDITMODE), control-character decoding (%%c/%%%/%%nnn in TEXT, MTEXT and TXT2MTXT), and
    /// -MTEXT Style reset for height-0 styles plus FlowDirection = ByStyle (72=5).
    /// </summary>
    public class Audit54TextCommandsTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-4, 1E-4);

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void H3_DashTextContinueAfterAlign_SwitchesToLeftWithActualHeightAndStep()
        {
            // AutoCAD 2021 (01-text-dtext.utf8.txt:169-208):
            // TEXTSIZE=12, _.-TEXT _J _A 10,50 50,50 AlignText -> (40 . 5.33333) (72 . 3)
            // _.-TEXT <Enter> AlignContinue -> (10 10.0 41.1111 0.0) (40 . 5.33333) (72 . 0) (73 . 0)
            CadDocument document = Blank();
            document.Database.Textsize = 12.0;
            CadCommandSession session = Start(document, "-TEXT", "J", "A", "10,50", "50,50", "AlignText");

            DxfDBText first = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.Equal(DxfAttachmentPoint.BaseAlign, first.Justify);
            Assert.True(
                first.Height < 11.9,
                "Expected aligned text height to shrink below TEXTSIZE 12, got " + first.Height
            );
            double actualHeight = first.Height;

            Run(session, "-TEXT", Enter, "AlignContinue");

            List<DxfDBText> texts = All<DxfDBText>(document.ModelSpace).ToList();
            Assert.Equal(2, texts.Count);
            DxfDBText continued = texts[1];
            Assert.Equal(DxfAttachmentPoint.BaseLeft, continued.Justify);
            Assert.Equal(DxfTextHorizontalMode.TextLeft, continued.HorizontalMode);
            Assert.Equal(DxfTextVerticalMode.TextBase, continued.VerticalMode);
            Assert.Equal(actualHeight, continued.Height, 4);
            var expectedPos = new GeoPoint3(10.0, 50.0 - actualHeight * 5.0 / 3.0, 0.0);
            Assert.True(
                continued.Position.IsEqualTo(expectedPos, Tol),
                "Expected continue position " + expectedPos + " but got " + continued.Position
            );
            Assert.Equal("\"Align\"", session.Registry.FindVariable("TEXTJUSTIFY").GetValue(session));
        }

        [Fact]
        public void H3_DashTextContinueAfterRotatedAlign_StepsPerpendicularToBaselineTwice()
        {
            // AutoCAD 2021 (probe1.utf8.txt:89-147):
            // 10,50 -> 44.641016,70 (30 deg, len 40), Enter twice -> each line Left (72=0), angle 30 deg,
            // stepped by (sin 30, -cos 30) * actualHeight * 5/3.
            CadDocument document = Blank();
            document.Database.Textsize = 12.0;
            CadCommandSession session = Start(document, "-TEXT", "J", "A", "10,50", "44.641016,70", "AlignRot");

            DxfDBText first = Assert.Single(All<DxfDBText>(document.ModelSpace));
            double actualHeight = first.Height;
            double angle = first.Rotation;
            double stepX = Math.Sin(angle) * actualHeight * 5.0 / 3.0;
            double stepY = -Math.Cos(angle) * actualHeight * 5.0 / 3.0;

            Run(session, "-TEXT", Enter, "AlignRotCont1");
            Run(session, "-TEXT", Enter, "AlignRotCont2");

            List<DxfDBText> texts = All<DxfDBText>(document.ModelSpace).ToList();
            Assert.Equal(3, texts.Count);

            for (int i = 1; i <= 2; i++)
            {
                DxfDBText item = texts[i];
                Assert.Equal(DxfAttachmentPoint.BaseLeft, item.Justify);
                Assert.Equal(actualHeight, item.Height, 4);
                Assert.Equal(angle, item.Rotation, 4);
                var expected = new GeoPoint3(10.0 + i * stepX, 50.0 + i * stepY, 0.0);
                Assert.True(
                    item.Position.IsEqualTo(expected, Tol),
                    "Line " + i + ": expected " + expected + " but got " + item.Position
                );
            }
        }

        [Fact]
        public void H4_ScaleTextOnMText_PreservesInlineAbsoluteHeightCodesWhileScalingBox()
        {
            // AutoCAD 2021 (08-final-probes.utf8.txt:225-239, probe1.utf8.txt:197-212):
            // SCALETEXT _E _S 2 on MTEXT (40=10, 41=80, 46=40, 1="{\H5;Abs5} {\H2x;Rel2x}")
            // -> (40=20, 41=160, 46=80, 1="{\H5;Abs5} {\H2x;Rel2x}").
            var database = new DxfDatabase("AC1032");
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(10.0, 20.0, 0.0),
                TextHeight = 10.0,
                Width = 80.0,
                Height = 40.0,
                Attachment = DxfAttachmentPoint.TopLeft,
                FlowDirection = DxfFlowDirection.ByStyle,
                Rotation = Math.PI / 6.0,
                Contents = @"{\H5;Abs5} {\H2x;Rel2x}",
            };
            database.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(database, "h4.dxf");

            Start(document, "SCALETEXT", new[] { mtext.Handle }, Enter, "E", "S", "2");

            DxfMText scaled = Entity<DxfMText>(document, mtext.Handle);
            Assert.Equal(20.0, scaled.TextHeight, 6);
            Assert.Equal(160.0, scaled.Width, 6);
            Assert.Equal(80.0, scaled.Height, 6);
            Assert.Equal(@"{\H5;Abs5} {\H2x;Rel2x}", scaled.Contents);
        }

        [Fact]
        public void H4_ScaleText_MatchObjectNonTextExitsWithInvalidSelection_ValidPrintsHeight()
        {
            // AutoCAD 2021 (probe4.utf8.txt:74-110):
            // Selecting LINE at Match object prints "*Invalid selection*" and exits command.
            // Selecting valid TEXT prints "Height=10.0000" and "1 objects changed".
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Text(0, 0, 10, "T10", handle: "B1"),
                    TestDrawings.Text(0, 30, 5, "T5", handle: "B2"),
                    TestDrawings.Line(0, 100, 50, 100, handle: "B3")
                ),
                "h4match.dxf"
            );

            CadCommandSession session = Start(document, "SCALETEXT", new[] { "B2" }, Enter, "E", "M", new[] { "B3" });
            Assert.False(session.IsRunning);
            Assert.Contains("*Invalid selection*", session.History);
            Assert.DoesNotContain("Selected object is not a text object.", session.History);
            Assert.Equal(5.0, Entity<DxfDBText>(document, "B2").Height, 6);

            CadCommandSession matched = Start(document, "SCALETEXT", new[] { "B2" }, Enter, "E", "M", new[] { "B1" });
            Assert.False(matched.IsRunning);
            Assert.Contains("Height=10.0000", matched.History);
            Assert.Contains("1 objects changed", matched.History);
            Assert.Equal(10.0, Entity<DxfDBText>(document, "B2").Height, 6);
        }

        [Fact]
        public void H4_ScaleText_DefaultScaleFactorIs2_ReferencePromptsMatchAutoCad_PaperHeightUpdatesModelDefault()
        {
            // AutoCAD 2021 (04c-scale-justify-txt2mtxt.utf8.txt:200,308-310,342,388; probe1.utf8.txt:331-385):
            // Initial scale factor default is <2.0000>; Reference asks "Specify reference length <1>:" and
            // "Specify new length:" (no default); Paper height updates the shared model height default.
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, TestDrawings.Text(0, 0, 10, "T10", handle: "B1")),
                "h4prompts.dxf"
            );
            CadCommandSession session = Start(document, "SCALETEXT", new[] { "B1" }, Enter, "E", "S");
            Assert.Equal("Specify scale factor or [Reference] <2.0000>:", session.PromptText);

            Run(session, "R");
            Assert.Equal("Specify reference length <1>:", session.PromptText);
            Run(session, "5");
            Assert.Equal("Specify new length:", session.PromptText);
            Run(session, "10");
            Assert.False(session.IsRunning);
            Assert.Equal(20.0, Entity<DxfDBText>(document, "B1").Height, 6);

            // Second Reference still defaults to <1>.
            Run(session, "SCALETEXT", new[] { "B1" }, Enter, "E", "S", "R");
            Assert.Equal("Specify reference length <1>:", session.PromptText);
            Run(session, Esc);

            // Paper height updates the next model height default.
            Run(session, "SCALETEXT", new[] { "B1" }, Enter, "E", "P", "7");
            Run(session, "SCALETEXT", new[] { "B1" }, Enter, "E");
            Assert.Equal(
                "Specify new model height or [Paper height/Match object/Scale factor] <7.0000>:",
                session.PromptText
            );
        }

        [Fact]
        public void H5_ListMText_PreservesFormattingCodesAndWritesAutoCadFields()
        {
            // AutoCAD 2021 (05-formatting-list-vars.utf8.txt:103-118; probe2.utf8.txt:176-220).
            CadDocument document = Blank();
            document.Database.Auprec = 0;
            const string raw = @"{\LUnder\l} {\C1;Red} {\H1.5x;Big}\P%%c20 90%%d";
            var m1 = new DxfMText
            {
                Location = new GeoPoint3(10.0, 20.0, 0.0),
                TextHeight = 10.0,
                Width = 120.0,
                Attachment = DxfAttachmentPoint.TopLeft,
                FlowDirection = DxfFlowDirection.LeftToRight,
                LineSpacingStyle = DxfLineSpacingStyle.AtLeast,
                LineSpacingFactor = 1.0,
                Contents = raw,
            };
            var m2 = new DxfMText
            {
                Location = new GeoPoint3(10.0, 40.0, 0.0),
                TextHeight = 10.0,
                Width = 0.0,
                Attachment = DxfAttachmentPoint.MiddleCenter,
                FlowDirection = DxfFlowDirection.ByStyle,
                LineSpacingStyle = DxfLineSpacingStyle.Exactly,
                LineSpacingFactor = 1.5,
                Rotation = Math.PI / 6.0,
                Contents = "ExactMC",
            };
            document.Database.ModelSpace.AppendEntity(m1);
            document.Database.ModelSpace.AppendEntity(m2);

            List<string> lines1 = Start(document, "LIST", new[] { m1.Handle }, Enter).History.ToList();
            Assert.Contains("             Style = \"Standard\"", lines1);
            Assert.Contains("        Annotative: No", lines1);
            Assert.Contains("Location:        X=  10.0000  Y=  20.0000  Z=   0.0000", lines1);
            Assert.Contains("Width:            120.0000", lines1);
            Assert.Contains("Normal:          X=   0.0000  Y=   0.0000  Z=   1.0000", lines1);
            Assert.Contains("Rotation:                0", lines1);
            Assert.Contains("Text height:       10.0000", lines1);
            Assert.Contains("Line spacing:    Multiple (1x =   16.6667)", lines1);
            Assert.Contains("Attachment:      TopLeft", lines1);
            Assert.Contains("Flow direction:  LtoR", lines1);
            Assert.Contains("Contents:        " + raw, lines1);

            List<string> lines2 = Start(document, "LIST", new[] { m2.Handle }, Enter).History.ToList();
            Assert.Contains("Rotation:               30", lines2);
            Assert.Contains("Line spacing:    Exactly (1.5x =   25.0000)", lines2);
            Assert.Contains("Attachment:      MiddleCenter", lines2);
            Assert.Contains("Flow direction:  ByStyle", lines2);
            Assert.Contains("Contents:        ExactMC", lines2);
        }

        [Fact]
        public void H5_ListText_WritesFontFileAlignmentPointRawTextAndGeneration()
        {
            // AutoCAD 2021 (01-text-dtext.utf8.txt:710-723; probe2.utf8.txt:365-500).
            CadDocument document = Blank();
            document.Database.Auprec = 0;

            var br = new DxfDBText
            {
                Position = new GeoPoint3(-416.667, 353.333, 0.0),
                Height = 10.0,
                TextString = "Dia=%%c20 Pct=%%%",
            };
            document.Database.ModelSpace.AppendEntity(br);
            br.Justify = DxfAttachmentPoint.BottomRight;
            br.AlignmentPoint = new GeoPoint3(0.0, 350.0, 0.0);

            var aligned = new DxfDBText
            {
                Position = new GeoPoint3(1.0, 2.0, 0.0),
                Height = 10.0,
                TextString = "A",
                IsMirroredInX = true,
                IsMirroredInY = true,
            };
            document.Database.ModelSpace.AppendEntity(aligned);
            aligned.Justify = DxfAttachmentPoint.BaseAlign;
            aligned.AlignmentPoint = new GeoPoint3(50.0, 2.0, 0.0);

            List<string> brLines = Start(document, "LIST", new[] { br.Handle }, Enter).History.ToList();
            Assert.Contains("             Style = \"Standard\"", brLines);
            Assert.Contains("        Annotative: No", brLines);
            Assert.Contains(brLines, l => l.TrimStart().StartsWith("Font file = ", StringComparison.Ordinal));
            Assert.Contains("      bottom/right point, X=   0.0000  Y= 350.0000  Z=   0.0000", brLines);
            Assert.Contains("            height   10.0000", brLines);
            Assert.Contains("              text Dia=%%c20 Pct=%%%", brLines);
            Assert.Contains("        generation normal", brLines);

            List<string> alignLines = Start(document, "LIST", new[] { aligned.Handle }, Enter).History.ToList();
            Assert.Contains("   aligned between point, X=   1.0000  Y=   2.0000  Z=   0.0000", alignLines);
            Assert.Contains("               and point, X=  50.0000  Y=   2.0000  Z=   0.0000", alignLines);
            Assert.Contains("        generation backwards  upside-down", alignLines);
        }

        [Fact]
        public void H6_TextSystemVariables_RegisteredWithAutoCadDefaultsBoundsAndErrors()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            string[] names =
            {
                "TEXTFILL",
                "TEXTEVAL",
                "TSPACEFAC",
                "TSPACETYPE",
                "MTEXTCOLUMN",
                "MTEXTFIXED",
                "TEXTEDITMODE",
            };

            foreach (string name in names)
            {
                Assert.NotNull(session.Registry.FindVariable(name));
                Assert.False(
                    string.IsNullOrWhiteSpace(CadVariableDescriptions.Of(name)),
                    "Missing description: " + name
                );
            }

            Assert.Equal("1", session.Registry.FindVariable("TEXTFILL").GetValue(session));
            Assert.Equal("0", session.Registry.FindVariable("TEXTEVAL").GetValue(session));
            Assert.Equal("1.0000", session.Registry.FindVariable("TSPACEFAC").GetValue(session));
            Assert.Equal("1", session.Registry.FindVariable("TSPACETYPE").GetValue(session));
            Assert.Equal("2", session.Registry.FindVariable("MTEXTCOLUMN").GetValue(session));
            Assert.Equal("2", session.Registry.FindVariable("MTEXTFIXED").GetValue(session));
            Assert.Equal("0", session.Registry.FindVariable("TEXTEDITMODE").GetValue(session));

            // Bounds and AutoCAD error messages.
            Run(session, "TEXTFILL", "2");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Run(session, "0");
            Assert.Equal("0", session.Registry.FindVariable("TEXTFILL").GetValue(session));

            Run(session, "TSPACETYPE", "0");
            Assert.Contains("Requires 1 or 2 only.", session.History);
            Run(session, "2");
            Assert.Equal("2", session.Registry.FindVariable("TSPACETYPE").GetValue(session));

            Run(session, "MTEXTCOLUMN", "3");
            Assert.Contains("Requires an integer between 0 and 2.", session.History);
            Run(session, "0");
            Assert.Equal("0", session.Registry.FindVariable("MTEXTCOLUMN").GetValue(session));

            Run(session, "MTEXTFIXED", "3");
            Assert.Contains("Requires an integer between 0 and 2.", session.History);
            Run(session, "1");
            Assert.Equal("1", session.Registry.FindVariable("MTEXTFIXED").GetValue(session));

            Run(session, "TSPACEFAC", "0.1");
            Assert.Contains("Cannot set TSPACEFAC to that value.", session.History);
            Assert.Contains("*Invalid*", session.History);
            Run(session, "TSPACEFAC", "1.5");
            Assert.Equal("1.5000", session.Registry.FindVariable("TSPACEFAC").GetValue(session));

            // AutoLISP getvar/setvar round-trip on the new variables.
            Run(session, "(setvar \"TEXTFILL\" 1)");
            Run(session, "(setvar \"MTEXTCOLUMN\" 2)");
            Run(session, "(setvar \"MTEXTFIXED\" 2)");
            Assert.Equal("1", session.Registry.FindVariable("TEXTFILL").GetValue(session));
            Assert.Equal("2", session.Registry.FindVariable("MTEXTCOLUMN").GetValue(session));
            Assert.Equal("2", session.Registry.FindVariable("MTEXTFIXED").GetValue(session));
        }

        [Fact]
        public void H6_TspacefacTspacetypeAndTextEditMode_DriveMTextAndTextEdit()
        {
            // AutoCAD 2021 (probe1.utf8.txt:394-422, 565-626).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "TSPACEFAC", "1.5");
            Run(session, "TSPACETYPE", "2");
            Run(session, "-MTEXT", "0,0", "W", "50", "TestSpace", Enter);

            DxfMText first = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal(DxfLineSpacingStyle.Exactly, first.LineSpacingStyle);
            Assert.Equal(1.5, first.LineSpacingFactor, 6);

            Run(session, "-MTEXT", "0,40", "L", "A", "2x", "W", "50", "TestSpace2", Enter);
            Assert.Equal("2.0000", session.Registry.FindVariable("TSPACEFAC").GetValue(session));
            Assert.Equal("1", session.Registry.FindVariable("TSPACETYPE").GetValue(session));

            Run(session, "TEXTEDITMODE", "1");
            Run(session, "TEXTEDIT");
            Assert.Contains("Current settings: Edit mode = Single", session.History);
            Run(session, "M", "Multiple", Esc);
            Assert.Equal("0", session.Registry.FindVariable("TEXTEDITMODE").GetValue(session));
        }

        [Fact]
        public void H6_TextEval1_EvaluatesAutoLispInDashTextAndDashMText()
        {
            // AutoCAD 2021 (07-deep-probes.utf8.txt:453-485; probe1.utf8.txt:436-561).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "(setq myvar \"HelloVar\")");
            Run(session, "TEXTEVAL", "1");
            Run(session, "-TEXT", "0,0", "10", "0", "(+ 1 2)");
            Run(session, "-TEXT", "0,20", "10", "0", "!myvar");
            Run(session, "-TEXT", "0,40", "10", "0", "PlainWord");
            Run(session, "-MTEXT", "0,60", "W", "50", "(+ 1 2)", Enter);

            List<DxfDBText> texts = All<DxfDBText>(document.ModelSpace).ToList();
            Assert.Equal("3", texts[0].TextString);
            Assert.Equal("HelloVar", texts[1].TextString);
            Assert.Equal("PlainWord", texts[2].TextString);
            Assert.Equal("3", Assert.Single(All<DxfMText>(document.ModelSpace)).Contents);

            Run(session, "TEXTEVAL", "0");
            Run(session, "-TEXT", "0,80", "10", "0", "(+ 1 2)");
            Assert.Equal("(+ 1 2)", All<DxfDBText>(document.ModelSpace).Last().TextString);
        }

        [Fact]
        public void M1_MTextControlChars_DiameterIsU2205AndTriplePercentStaysLiteral()
        {
            // AutoCAD 2021 (08-final-probes.utf8.txt:143-194):
            // MTEXT "%%c %%d %%p %%% %%65" -> %%c=U+2205 (∅), %%d=°, %%p=±, %%% stays literal "%%%", %%65 stays "%%65".
            CadMTextContent parsed = CadMTextContent.Parse("%%c %%d %%p %%% %%65", 10.0);
            Assert.Equal("\u2205 ° ± %%% %%65", parsed.PlainText);

            var database = new DxfDatabase("AC1032");
            database.ModelSpace.AppendEntity(
                new DxfMText
                {
                    Location = new GeoPoint3(0.0, 0.0, 0.0),
                    TextHeight = 10.0,
                    Contents = "%%c %%d %%p %%% %%65",
                }
            );
            CadDocument document = CadDocument.From(database, "m1mtext.dxf");
            string displayed = string.Concat(
                document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Select(t => t.Text)
            );
            Assert.Equal("\u2205 ° ± %%% %%65", displayed);
        }

        [Fact]
        public void M1_DbTextControlChars_DecodesDiameterTriplePercentAndAsciiCodes()
        {
            // AutoCAD 2021 (probe1.utf8.txt:718-734):
            // TEXT decodes %%c->∅, %%%->%, %%65->A, %%066->B; %%%u renders literal "%u" without underlining.
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Text(0, 0, 10, "Dia=%%c20 Pct=%%% A=%%65 B=%%066", handle: "B1"),
                    TestDrawings.Text(0, 30, 10, "%%%u", handle: "B2")
                ),
                "m1text.dxf"
            );

            List<string> words = document
                .GetDisplay(document.ModelSpace)
                .Items.OfType<DisplayText2>()
                .Select(t => t.Text)
                .ToList();
            Assert.Equal("Dia=\u220520 Pct=% A=A B=B", words[0]);
            Assert.Equal("%u", words[1]);
        }

        [Fact]
        public void M1_Txt2Mtxt_ConvertsTriplePercentAndTwoDigitAsciiCodes()
        {
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, TestDrawings.Text(0, 0, 10, "Pct=%%% A=%%65 B=%%066", handle: "B1")),
                "m1txt2mtxt.dxf"
            );

            Start(document, "TXT2MTXT", new[] { "B1" }, Enter);
            DxfMText combined = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal("Pct=% A=A B=B", combined.Contents);
        }

        [Fact]
        public void M1_ExplodeMTextWithPercentCodes_EscapesPercentSignsAsAutoCadDoes()
        {
            // AutoCAD 2021 (08-final-probes.utf8.txt:76-80, 176-186):
            // EXPLODE of MTEXT "%%c %%d %%p %%% %%65" gives TEXT (1 . "∅ ° ± %%%%%%%%% %%%%%%65")
            // and EXPLODE of MTEXT "%%uABC%%u" gives TEXT (1 . "%%%%%%uABC%%%%%%u"),
            // so the exploded TEXT draws the exact same words as the MTEXT did.
            var database = new DxfDatabase("AC1032");
            var mCdp = new DxfMText
            {
                Location = new GeoPoint3(0.0, 60.0, 0.0),
                TextHeight = 10.0,
                Width = 0.0,
                Attachment = DxfAttachmentPoint.TopLeft,
                Contents = "%%c %%d %%p %%% %%65",
            };
            var mUnder = new DxfMText
            {
                Location = new GeoPoint3(0.0, 0.0, 0.0),
                TextHeight = 10.0,
                Width = 0.0,
                Attachment = DxfAttachmentPoint.TopLeft,
                Contents = "%%uABC%%u",
            };
            var mFormatted = new DxfMText
            {
                Location = new GeoPoint3(0.0, 120.0, 0.0),
                TextHeight = 10.0,
                Width = 0.0,
                Attachment = DxfAttachmentPoint.TopLeft,
                Contents = @"{\L50%\l}",
            };
            database.ModelSpace.AppendEntity(mCdp);
            database.ModelSpace.AppendEntity(mUnder);
            database.ModelSpace.AppendEntity(mFormatted);
            CadDocument document = CadDocument.From(database, "m1explode.dxf");

            Start(document, "EXPLODE", new[] { mCdp.Handle }, Enter);
            DxfDBText explodedCdp = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.Equal("\u2205 ° ± %%%%%%%%% %%%%%%65", explodedCdp.TextString);
            DisplayText2 shownCdp = Assert.Single(
                document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>(),
                t => t.Handle == explodedCdp.Handle
            );
            Assert.Equal("\u2205 ° ± %%% %%65", shownCdp.Text);

            Start(document, "EXPLODE", new[] { mUnder.Handle }, Enter);
            DxfDBText explodedUnder = All<DxfDBText>(document.ModelSpace).Last();
            Assert.Equal("%%%%%%uABC%%%%%%u", explodedUnder.TextString);
            DisplayText2 shownUnder = Assert.Single(
                document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>(),
                t => t.Handle == explodedUnder.Handle
            );
            Assert.Equal("%%uABC%%u", shownUnder.Text);

            Start(document, "EXPLODE", new[] { mFormatted.Handle }, Enter);
            DxfDBText explodedFormatted = All<DxfDBText>(document.ModelSpace).Last();
            Assert.Equal("%%U50%%%", explodedFormatted.TextString);
            DisplayText2 shownFormatted = Assert.Single(
                document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>(),
                t => t.Handle == explodedFormatted.Handle
            );
            Assert.Equal("50%", shownFormatted.Text);
        }

        [Fact]
        public void M2_DashMTextStyleWithHeightZero_ResetsHeightToTextSize_AndSetsFlowDirectionByStyle()
        {
            // AutoCAD 2021 (accoreconsole probe1/probe3): TEXTSIZE=10 on Standard, style S_ZERO (40=0, 42=2.5),
            // _.-MTEXT 0,0 _H 15 _S S_ZERO _W 80 -> 40=10.0, 72=5 (ByStyle), TEXTSTYLE=S_ZERO, TEXTSIZE=2.5, S_ZERO 42=2.5.
            CadDocument document = Blank();
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "S_ZERO",
                    FileName = "txt.shx",
                    TextSize = 0.0,
                }
            );
            document.Database.Textsize = 10.0;

            Start(document, "-MTEXT", "0,0", "H", "15", "S", "S_ZERO", "W", "80", "StyleZeroTest", Enter);

            DxfMText mtext = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal(10.0, mtext.TextHeight, 6);
            Assert.Equal(DxfFlowDirection.ByStyle, mtext.FlowDirection);
            Assert.Equal("S_ZERO", mtext.TextStyleName);
            Assert.Equal("S_ZERO", document.Database.Textstyle);
            Assert.Equal(2.5, document.Database.Textsize, 6);
            Assert.Equal(2.5, document.Database.TextStyleTable["S_ZERO"].PriorSize, 6);
            Assert.Equal(10.0, document.Database.TextStyleTable["Standard"].PriorSize, 6);

            // AutoCAD 2021 (accoreconsole probe3 Case B): _H after _S writes TEXTSIZE before switching TEXTSTYLE,
            // updating the old current style's group 42 and then syncing TEXTSIZE from the new style's group 42.
            document.Database.Textstyle = "Standard";
            document.Database.Textsize = 10.0;
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "S_ZERO2",
                    FileName = "txt.shx",
                    TextSize = 0.0,
                }
            );
            document.Database.Textsize = 6.0;

            Start(document, "-MTEXT", "0,50", "H", "15", "S", "S_ZERO2", "H", "12", "W", "80", "StyleZero2Test", Enter);

            DxfMText second = All<DxfMText>(document.ModelSpace).Last();
            Assert.Equal(12.0, second.TextHeight, 6);
            Assert.Equal("S_ZERO2", second.TextStyleName);
            Assert.Equal("S_ZERO2", document.Database.Textstyle);
            Assert.Equal(10.0, document.Database.Textsize, 6);
            Assert.Equal(12.0, document.Database.TextStyleTable["Standard"].PriorSize, 6);
            Assert.Equal(10.0, document.Database.TextStyleTable["S_ZERO2"].PriorSize, 6);
        }
    }
}
