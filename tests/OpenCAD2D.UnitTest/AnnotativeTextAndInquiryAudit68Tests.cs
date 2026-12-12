using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Audit68 rows 12-16 parity tests against AutoCAD 2021 (measured in headless accoreconsole):
    /// -ATTDEF with annotative styles, LIST of annotative objects, TEXT/MTEXT height prompts,
    /// -SCALELISTEDIT Add empty ratio, and Match text orientation to layout (AcadAnnoPO + twisted viewports).
    /// </summary>
    public class AnnotativeTextAndInquiryAudit68Tests
    {
        private static CadDocument MetricAt1To50()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "an68c.dxf");
            document.Database.Cannoscale = "1:50";
            document.Database.Textsize = 2.5;
            return document;
        }

        private static DxfTextStyleTableRecord AddAnnotativeStyle(
            CadDocument document,
            string name,
            double fixedHeight = 0.0,
            bool matchOrientation = false
        )
        {
            var style = new DxfTextStyleTableRecord
            {
                Name = name,
                FileName = "txt.shx",
                TextSize = fixedHeight,
            };
            document.Database.TextStyleTable.Add(style);
            style.Annotative = DxfAnnotativeStates.True;

            if (matchOrientation)
            {
                style.XData = new[] { new DxfTypedValue(1001, "AcadAnnoPO"), new DxfTypedValue(1070, "1") };
            }

            return style;
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs) =>
            Run(Session(document), inputs);

        private static double NormalizeAngle(double angle)
        {
            double a = angle % (2.0 * Math.PI);

            if (a <= -Math.PI)
            {
                a += 2.0 * Math.PI;
            }
            else if (a > Math.PI)
            {
                a -= 2.0 * Math.PI;
            }

            return a;
        }

        #region Row 12: -ATTDEF with annotative styles

        [Fact]
        public void Row12_AttdefWithAnnotativeStyle_ShowsModelHeight_PromptsPaperHeight_AndMakesAnnotativeWithoutToggle()
        {
            CadDocument document = MetricAt1To50();
            AddAnnotativeStyle(document, "ATXT");
            document.Database.Textstyle = "ATXT";

            CadCommandSession session = Start(document, "-ATTDEF", Enter, "ATAG", "APrompt", "ADef");

            // AutoCAD 2021 (p1-verify.utf8.txt:93-96): annotative style ATXT shows model height 125.0000 and prompts paper height.
            Assert.Equal(
                "Current text style:  \"ATXT\"  Text height:  125.0000  Justify:  Left",
                session.History.Last()
            );

            Run(session, P(0, 1000));
            Assert.Equal("Specify paper height <2.5000>:", session.PromptText);

            Run(session, "2.5", "0");
            Assert.False(session.IsRunning);

            DxfAttributeDefinition made = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Equal(DxfAnnotativeStates.True, made.Annotative);
            Assert.Equal(125.0, made.Height, 6);
            Assert.Equal(new[] { "1:50" }, made.GetContexts().Select(s => s.Name).ToArray());

            // Fixed-height annotative style (ATXT_FIX, height 3.0): shows 150.0000, skips height prompt, creates H40 = 150.0.
            AddAnnotativeStyle(document, "ATXT_FIX", fixedHeight: 3.0);
            document.Database.Textstyle = "ATXT_FIX";
            Run(session, "-ATTDEF", Enter, "ATAG_FIX", "PFix", "DFix");
            Assert.Equal(
                "Current text style:  \"ATXT_FIX\"  Text height:  150.0000  Justify:  Left",
                session.History.Last()
            );

            Run(session, P(0, 1200));
            Assert.Equal("Specify rotation angle of text <0>:", session.PromptText);
            Run(session, "0");

            DxfAttributeDefinition fixedMade = All<DxfAttributeDefinition>(document.ModelSpace)
                .Single(a => a.Tag == "ATAG_FIX");
            Assert.Equal(DxfAnnotativeStates.True, fixedMade.Annotative);
            Assert.Equal(150.0, fixedMade.Height, 6);

            // Multiline -ATTDEF with annotative style ATXT: _H prompts paper height and scales embedded MTEXT to 125.0.
            document.Database.Textstyle = "ATXT";
            document.Database.Textsize = 2.5;
            Run(session, "-ATTDEF", "M", Enter, "ATAG_M", "PM", "DM", Enter, P(0, 1400), "H");
            Assert.Equal("Specify paper height <2.5000>:", session.PromptText);
            Run(session, "2.5", "W", "200");
            Assert.False(session.IsRunning);

            DxfAttributeDefinition multi = All<DxfAttributeDefinition>(document.ModelSpace)
                .Single(a => a.Tag == "ATAG_M");
            Assert.Equal(DxfAnnotativeStates.True, multi.Annotative);
            Assert.NotNull(multi.MTextAttributeDefinition);
            Assert.Equal(125.0, multi.MTextAttributeDefinition.TextHeight, 6);
        }

        [Fact]
        public void Row12_AttdefWithStandardStyleAndAnnotativeMode_DoesNotMultiplyHeight_AndDoesNotPersistFlag()
        {
            CadDocument document = MetricAt1To50();
            document.Database.Textstyle = "Standard";

            CadCommandSession session = Start(document, "-ATTDEF", "A", Enter, "ATAG2", "APrompt2", "ADef2");

            // AutoCAD 2021 (p1-verify.utf8.txt:154-166): Standard + _A keeps height 2.5000 (not 125.0) and prompts "Specify height".
            Assert.Equal(
                "Current text style:  \"Standard\"  Text height:  2.5000  Justify:  Left",
                session.History.Last()
            );

            Run(session, P(0, 1500));
            Assert.Equal("Specify height <2.5000>:", session.PromptText);

            Run(session, "2.5", "0");
            Assert.False(session.IsRunning);

            DxfAttributeDefinition made = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Equal(DxfAnnotativeStates.True, made.Annotative);
            Assert.Equal(2.5, made.Height, 6);

            // Next -ATTDEF resets Annotative=N (not persisted in attdef.modes).
            Run(session, "-ATTDEF");
            Assert.Equal(
                "Invisible=N  Constant=N  Verify=N  Preset=N  Lock position=Y  Annotative=N  Multiple line=N",
                session.History.Last()
            );

            // AutoCAD 2021 (p4-round2.utf8.txt:251-267): non-annotative fixed-height style NFIX (height 4.0) skips height
            // prompt, creates non-annotative ATTDEF with Height = 4.0, updates TEXTSIZE = 4.0, and LISTs exact ATTDEF spacing.
            var nfix = new DxfTextStyleTableRecord
            {
                Name = "NFIX",
                FileName = "txt.shx",
                TextSize = 4.0,
            };
            document.Database.TextStyleTable.Add(nfix);
            document.Database.Textstyle = "NFIX";
            document.Database.Textsize = 2.5;

            CadCommandSession nfixSession = Start(document, "-ATTDEF", Enter, "TNFIX", "PNFIX", "DNFIX");
            Assert.Equal(
                "Current text style:  \"NFIX\"  Text height:  4.0000  Justify:  Left",
                nfixSession.History.Last()
            );
            Run(nfixSession, P(200, 0));
            Assert.Equal("Specify rotation angle of text <0>:", nfixSession.PromptText);
            Run(nfixSession, "0");
            Assert.False(nfixSession.IsRunning);

            DxfAttributeDefinition fixedPlain = All<DxfAttributeDefinition>(document.ModelSpace)
                .Single(a => a.Tag == "TNFIX");
            Assert.Equal(DxfAnnotativeStates.False, fixedPlain.Annotative);
            Assert.Equal(4.0, fixedPlain.Height, 6);
            Assert.Equal(4.0, document.Database.Textsize, 6);
        }

        #endregion

        #region Row 13: LIST of annotative objects

        [Fact]
        public void Row13_ListAnnotativeTextAttdefMText_PrintsActiveScaleAndPaperModelHeights()
        {
            CadDocument document = MetricAt1To50();
            AddAnnotativeStyle(document, "ATXT");
            document.Database.Textstyle = "ATXT";

            CadCommandSession session = Start(
                document,
                "TEXT",
                P(0, 0),
                "2.5",
                "0",
                "HELLO_ATXT",
                Enter,
                "-MTEXT",
                P(0, 500),
                "H",
                "2.5",
                "W",
                "200",
                "HELLO_AMTEXT",
                Enter,
                "-ATTDEF",
                Enter,
                "ATAG",
                "APrompt",
                "ADef",
                P(0, 1000),
                "2.5",
                "0"
            );

            DxfDBText text = All<DxfDBText>(document.ModelSpace).Single(t => !(t is DxfAttributeDefinition));
            DxfMText mtext = Assert.Single(All<DxfMText>(document.ModelSpace));
            DxfAttributeDefinition attdef = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));

            Run(
                session,
                "-OBJECTSCALE",
                new[] { text.Handle, mtext.Handle, attdef.Handle },
                Enter,
                "A",
                "1:100",
                Enter
            );

            // LIST TEXT at 1:50 (AutoCAD 2021 p1-verify.utf8.txt:677-684).
            int mark = session.History.Count;
            Run(session, "LIST", new[] { text.Handle }, Enter);
            List<string> textLines = session.History.Skip(mark).ToList();
            Assert.Contains("        Annotative: Yes", textLines);
            Assert.Contains("  Annotative scale:  1:50", textLines);
            Assert.Contains(" paper text height    2.5000", textLines);
            Assert.Contains(" model text height  125.0000", textLines);
            Assert.DoesNotContain(textLines, l => l.Contains("            height "));

            // LIST MTEXT at 1:50 (AutoCAD 2021 p1-verify.utf8.txt:706-716).
            mark = session.History.Count;
            Run(session, "LIST", new[] { mtext.Handle }, Enter);
            List<string> mtextLines = session.History.Skip(mark).ToList();
            Assert.Contains("        Annotative: Yes", mtextLines);
            Assert.Contains("  Annotative scale:  1:50", mtextLines);
            Assert.Contains("Paper text height:        2.5000", mtextLines);
            Assert.Contains("Model text height:      125.0000", mtextLines);
            Assert.Contains("Line spacing:    Multiple (1x =    4.1667)", mtextLines);
            Assert.DoesNotContain(mtextLines, l => l.StartsWith("Text height:", StringComparison.Ordinal));

            // LIST ATTDEF at 1:50 (AutoCAD 2021 p1-verify.utf8.txt:736-750; p4-round2.utf8.txt:288-295: 11/12/15 leading spaces).
            mark = session.History.Count;
            Run(session, "LIST", new[] { attdef.Handle }, Enter);
            List<string> attdefLines = session.History.Skip(mark).ToList();
            Assert.Contains("        Annotative: Yes", attdefLines);
            Assert.Contains("  Annotative scale:  1:50", attdefLines);
            Assert.Contains(" paper text height    2.5000", attdefLines);
            Assert.Contains(" model text height  125.0000", attdefLines);
            Assert.Contains("           default ADef", attdefLines);
            Assert.Contains("            prompt APrompt", attdefLines);
            Assert.Contains("               tag ATAG", attdefLines);
            Assert.Contains("             flags normal", attdefLines);

            // Switch CANNOSCALE to 1:100 -> LIST shows active scale 1:100 and model height 250.0000.
            document.Database.Cannoscale = "1:100";
            mark = session.History.Count;
            Run(session, "LIST", new[] { text.Handle }, Enter);
            List<string> at100 = session.History.Skip(mark).ToList();
            Assert.Contains("  Annotative scale:  1:100", at100);
            Assert.Contains(" paper text height    2.5000", at100);
            Assert.Contains(" model text height  250.0000", at100);

            // Switch CANNOSCALE to unsupported 1:20 (ANNOALLVISIBLE=1) -> falls back to default scale 1:50.
            document.Database.Cannoscale = "1:20";
            document.Database.AnnoAllVisible = true;
            mark = session.History.Count;
            Run(session, "LIST", new[] { text.Handle }, Enter);
            List<string> at20 = session.History.Skip(mark).ToList();
            Assert.Contains("  Annotative scale:  1:50", at20);
            Assert.Contains(" model text height  125.0000", at20);
        }

        [Fact]
        public void Row13_ListAnnotativeDimensionInsertLeaderAndMLeader_MatchesAutoCadFormat()
        {
            CadDocument document = MetricAt1To50();
            var dimStyle = new DxfDimStyleTableRecord { Name = "ADIM1" };
            document.Database.DimStyleTable.Add(dimStyle);
            dimStyle.Dimscale = 0.0;
            dimStyle.Annotative = DxfAnnotativeStates.True;
            document.Database.Dimstyle = "ADIM1";
            document.Database.SetDimstyleData(dimStyle);

            CadCommandSession session = Start(document, "DIMLINEAR", P(0, 0), P(500, 0), P(250, 100));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Run(session, "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:100", Enter);

            // DIMENSION LIST at 1:50 (AutoCAD 2021 p3-dim-and-mleader.utf8.txt:105-106).
            int mark = session.History.Count;
            Run(session, "LIST", new[] { dimension.Handle }, Enter);
            List<string> dimLines = session.History.Skip(mark).ToList();
            Assert.Contains("Annotative: Yes", dimLines);
            Assert.Contains("Annotative scale: 1:50", dimLines);

            // Annotative BLOCK + INSERT at user scale 2.0 with attribute (AutoCAD 2021 p2-list-and-po.utf8.txt:97-106).
            var block = new DxfBlockTableRecord
            {
                Name = "ABLK2",
                Units = DxfUnits.Millimeters,
                BlockScaling = DxfBlockScaling.Uniform,
                Explodable = true,
            };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10.0));
            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "BTAG",
                    Prompt = "BPrompt",
                    TextString = "BVAL",
                    Position = new GeoPoint3(10, 0, 0),
                    Height = 2.5,
                }
            );
            block.Annotative = DxfAnnotativeStates.True;

            Run(session, "-INSERT", "ABLK2", P(3500, 0), "2", "0", "BVAL");
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Run(session, "-OBJECTSCALE", new[] { insert.Handle }, Enter, "A", "1:100", Enter);

            // AutoCAD 2021 (p4-round2.utf8.txt:125-217): INSERT at user scale 2 with ATTDEF height 2.5 lists
            // 0.1000/5.0000 at 1:50 and 0.1000/10.0000 at 1:100.
            mark = session.History.Count;
            Run(session, "LIST", new[] { insert.Handle }, Enter);
            List<string> insLines = session.History.Skip(mark).ToList();
            Assert.Contains("       Block Name: \"ABLK2\"", insLines);
            Assert.Contains("        Annotative: Yes", insLines);
            Assert.Contains("  Annotative scale:  1:50", insLines);
            Assert.Contains("   X scale factor:    2.0000", insLines);
            Assert.Contains("   Y scale factor:    2.0000", insLines);
            Assert.Contains("   Z scale factor:    2.0000", insLines);
            Assert.Contains(" paper text height    0.1000", insLines);
            Assert.Contains(" model text height    5.0000", insLines);

            document.Database.Cannoscale = "1:100";
            mark = session.History.Count;
            Run(session, "LIST", new[] { insert.Handle }, Enter);
            List<string> insLines100 = session.History.Skip(mark).ToList();
            Assert.Contains("  Annotative scale:  1:100", insLines100);
            Assert.Contains("   X scale factor:    2.0000", insLines100);
            Assert.Contains(" paper text height    0.1000", insLines100);
            Assert.Contains(" model text height   10.0000", insLines100);
            document.Database.Cannoscale = "1:50";

            // LEADER LIST (AutoCAD 2021 p2-list-and-po.utf8.txt:168-179).
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(4000, 0, 0));
            leader.AppendVertex(new GeoPoint3(4100, 100, 0));
            document.Database.ModelSpace.AppendEntity(leader);
            leader.DimensionStyleName = "Standard";
            leader.IsSplined = true;
            leader.HasArrowHead = false;
            document.Regen();

            mark = session.History.Count;
            Run(session, "LIST", new[] { leader.Handle }, Enter);
            List<string> ldrLines = session.History.Skip(mark).ToList();
            Assert.Contains("associative: no", ldrLines);
            Assert.Contains("Normal:               X=   0.0000  Y=   0.0000  Z=   1.0000", ldrLines);
            Assert.Contains("Horizontal direction: X=   1.0000  Y=   0.0000  Z=   0.0000", ldrLines);
            Assert.Contains("Vertex:        X=4000.0000  Y=   0.0000  Z=   0.0000", ldrLines);
            Assert.Contains("Vertex:        X=4100.0000  Y= 100.0000  Z=   0.0000", ldrLines);
            Assert.Contains("Arrow:     Off", ldrLines);
            Assert.Contains("Path type: Spline", ldrLines);
            Assert.Contains("dimension style: \"Standard\"", ldrLines);
            Assert.Contains("        Annotative: No", ldrLines);

            // MULTILEADER LIST: non-annotative then annotative with 2 scales (AutoCAD 2021 p2-list-and-po.utf8.txt:248-334).
            Run(session, "MLEADER", P(4500, 0), P(4600, 100), "ML_PLAIN");
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));

            mark = session.History.Count;
            Run(session, "LIST", new[] { mleader.Handle }, Enter);
            List<string> mlPlain = session.History.Skip(mark).ToList();
            Assert.Contains("Leader Type:        StraightLeader", mlPlain);
            Assert.Contains("Content Type:       MTextContent", mlPlain);
            Assert.Contains("Landing:            ON", mlPlain);
            Assert.Contains("Leader Number:      0", mlPlain);
            Assert.Contains("Vertex:             X = 4500.0000, Y =    0.0000, Z =    0.0000", mlPlain);
            Assert.Contains("Multileader style:  Standard", mlPlain);
            Assert.Contains("Annotative:         NO", mlPlain);
            Assert.DoesNotContain(mlPlain, l => l.Contains("Annotative scale:"));

            Run(session, "CHPROP", new[] { mleader.Handle }, Enter, "A", "Y", Enter);
            Run(session, "-OBJECTSCALE", new[] { mleader.Handle }, Enter, "A", "1:100", Enter);

            mark = session.History.Count;
            Run(session, "LIST", new[] { mleader.Handle }, Enter);
            List<string> mlAnno = session.History.Skip(mark).ToList();
            Assert.Contains("Annotative:         YES", mlAnno);
            Assert.Contains("  Annotative scale:  1:50", mlAnno);

            document.Database.Cannoscale = "1:100";
            mark = session.History.Count;
            Run(session, "LIST", new[] { mleader.Handle }, Enter);
            List<string> mlAnno100 = session.History.Skip(mark).ToList();
            Assert.Contains("  Annotative scale:  1:100", mlAnno100);
        }

        #endregion

        #region Row 14: TEXT and MTEXT height prompts

        [Fact]
        public void Row14_TextAndMTextWithAnnotativeStyle_ShowModelHeightAndPromptPaperHeight()
        {
            CadDocument document = MetricAt1To50();
            AddAnnotativeStyle(document, "ATXT");
            document.Database.Textstyle = "ATXT";

            // TEXT (AutoCAD 2021 p1-verify.utf8.txt:392-396).
            CadCommandSession session = Start(document, "TEXT");
            Assert.Equal(
                "Current text style:  \"ATXT\"  Text height:  125.0000  Annotative:  Yes  Justify:  Left",
                session.History.Last()
            );

            Run(session, P(0, 0));
            Assert.Equal("Specify paper height <2.5000>:", session.PromptText);

            Run(session, "4.0", "0", "T14_TXT", Enter);
            Assert.Equal(200.0, Assert.Single(All<DxfDBText>(document.ModelSpace)).Height, 6);
            Assert.Equal(4.0, document.Database.Textsize, 6);

            // -MTEXT (AutoCAD 2021 p1-verify.utf8.txt:414-420).
            Run(session, "-MTEXT");
            Assert.Equal(
                "Current text style:  \"ATXT\"  Text height:  200.0000  Annotative:  Yes",
                session.History.Last()
            );

            Run(session, P(0, 500), "H");
            Assert.Equal("Specify paper height <4.0000>:", session.PromptText);

            Run(session, "2.5", "W", "200", "T14_MTXT", Enter);
            Assert.Equal(125.0, Assert.Single(All<DxfMText>(document.ModelSpace)).TextHeight, 6);

            // Switching from Standard to ATXT inside -MTEXT prompts paper height on _H.
            document.Database.Textstyle = "Standard";
            Run(session, "-MTEXT", P(0, 1000), "S", "ATXT", "H");
            Assert.StartsWith("Specify paper height <", session.PromptText, StringComparison.Ordinal);
        }

        #endregion

        #region Row 15: -SCALELISTEDIT Add empty ratio

        [Fact]
        public void Row15_ScaleListEditAdd_EmptyRatio_PrintsInvalidEntryAndReasksRatio()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-SCALELISTEDIT", "R", "Y", "A", "EmptyRatio", Enter);

            // AutoCAD 2021 (p1-verify.utf8.txt:506-507): empty Enter prints Invalid entry and stays at "Enter scale ratio:".
            Assert.Equal(
                "Invalid entry. Expects a ratio entered in the following format: \"1:1\"",
                session.History.Last()
            );
            Assert.Equal("Enter scale ratio:", session.PromptText);

            Run(session, "1:25", "E");
            Assert.False(session.IsRunning);

            DxfAnnotationScale added = (DxfAnnotationScale)
                document
                    .Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                    .GetContext("EmptyRatio");
            Assert.NotNull(added);
            Assert.Equal(1.0, added.PaperUnits, 9);
            Assert.Equal(25.0, added.DrawingUnits, 9);
        }

        #endregion

        #region Row 16: Match text orientation to layout

        [Fact]
        public void Row16_AnnotativeStyleWithMatchOrientation_CopiesAcadAnnoPOToTextMTextAttdefAndChprop()
        {
            CadDocument document = MetricAt1To50();
            AddAnnotativeStyle(document, "ATXTPO", matchOrientation: true);
            document.Database.Textstyle = "ATXTPO";

            CadCommandSession session = Start(
                document,
                "TEXT",
                P(0, 0),
                "2.5",
                "0",
                "PO_TXT",
                Enter,
                "-MTEXT",
                P(0, 500),
                "H",
                "2.5",
                "W",
                "200",
                "PO_MTXT",
                Enter,
                "-ATTDEF",
                Enter,
                "POTAG",
                "POPrompt",
                "PODef",
                P(0, 1000),
                "2.5",
                "0"
            );

            DxfDBText text = All<DxfDBText>(document.ModelSpace).Single(t => !(t is DxfAttributeDefinition));
            DxfMText mtext = Assert.Single(All<DxfMText>(document.ModelSpace));
            DxfAttributeDefinition attdef = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));

            foreach (DxfEntity entity in new DxfEntity[] { text, mtext, attdef })
            {
                Assert.Equal(DxfAnnotativeStates.True, entity.Annotative);
                Assert.Equal(DxfPaperOrientationStates.True, entity.PaperOrientation);
                IReadOnlyList<DxfTypedValue> po = entity.GetXDataForApplication("AcadAnnoPO");
                Assert.NotNull(po);
                Assert.Contains(po, g => g.TypeCode == 1070 && g.Value.Trim() == "1");
            }

            // Turning Annotative off removes AcadAnnoPO; turning it back on via CHPROP restores AcadAnnoPO from ATXTPO.
            Run(session, "CHPROP", new[] { text.Handle }, Enter, "A", "N", Enter);
            Assert.Equal(DxfPaperOrientationStates.False, text.PaperOrientation);
            Run(session, "CHPROP", new[] { text.Handle }, Enter, "A", "Y", Enter);
            Assert.Equal(DxfPaperOrientationStates.True, text.PaperOrientation);
        }

        [Fact]
        public void Row16_PaperOrientationObjectsInTwistedViewport_MatchLayoutOrientation()
        {
            CadDocument document = MetricAt1To50();
            AddAnnotativeStyle(document, "ATXT", matchOrientation: false);
            AddAnnotativeStyle(document, "ATXTPO", matchOrientation: true);

            double thirty = 30.0 * Math.PI / 180.0;
            double fortyFive = 45.0 * Math.PI / 180.0;

            document.Database.Textstyle = "ATXTPO";
            CadCommandSession session = Start(
                document,
                "TEXT",
                P(0, 0),
                "2.5",
                "0",
                "PO_0",
                Enter,
                "TEXT",
                P(0, 300),
                "2.5",
                "30",
                "PO_30",
                Enter,
                "-MTEXT",
                P(0, 600),
                "R",
                "30",
                "H",
                "2.5",
                "W",
                "200",
                "PO_M30",
                Enter
            );

            document.Database.Textstyle = "ATXT";
            Run(session, "TEXT", P(0, 900), "2.5", "0", "NO_PO", Enter);

            var block = new DxfBlockTableRecord
            {
                Name = "ABLK_PO",
                Units = DxfUnits.Millimeters,
                BlockScaling = DxfBlockScaling.Uniform,
            };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)));
            block.Annotative = DxfAnnotativeStates.True;
            block.XData = new[] { new DxfTypedValue(1001, "AcadAnnoPO"), new DxfTypedValue(1070, "1") };
            Run(session, "-INSERT", "ABLK_PO", P(500, 0), "1", "0");

            DxfDBText po0 = All<DxfDBText>(document.ModelSpace).Single(t => t.TextString == "PO_0");
            DxfDBText po30 = All<DxfDBText>(document.ModelSpace).Single(t => t.TextString == "PO_30");
            DxfDBText noPo = All<DxfDBText>(document.ModelSpace).Single(t => t.TextString == "NO_PO");
            DxfMText poM30 = Assert.Single(All<DxfMText>(document.ModelSpace));
            DxfBlockReference poInsert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));

            // Annotative block with Orient=No whose ATTRIB carries its own AcadAnnoPO (PaperOrientation = True).
            var attrOnlyBlock = new DxfBlockTableRecord
            {
                Name = "ABLK_ATTR_PO",
                Units = DxfUnits.Millimeters,
                BlockScaling = DxfBlockScaling.Uniform,
            };
            document.Database.BlockTable.Add(attrOnlyBlock);
            attrOnlyBlock.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 5.0));
            attrOnlyBlock.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "POT1",
                    Prompt = "POP1",
                    TextString = "POV1",
                    Position = new GeoPoint3(10, 0, 0),
                    Height = 2.5,
                    TextStyleName = "ATXTPO",
                }
            );
            attrOnlyBlock.Annotative = DxfAnnotativeStates.True;
            Run(session, "-INSERT", "ABLK_ATTR_PO", P(800, 0), "1", "0", "POV1");
            DxfBlockReference attrOnlyInsert = All<DxfBlockReference>(document.ModelSpace)
                .Single(r => r.Name == "ABLK_ATTR_PO");
            DxfAttributeReference poAttrib = Assert.Single(attrOnlyInsert.AttributeCollection);
            CadCommands.SetPaperOrientation(poAttrib, true);
            Assert.Equal(DxfPaperOrientationStates.False, attrOnlyInsert.PaperOrientation);
            Assert.Equal(DxfPaperOrientationStates.True, poAttrib.PaperOrientation);

            CadSpace paper = document.Spaces.First(s => !s.IsModel);
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(150, 100, 0),
                Width = 200.0,
                Height = 150.0,
            };
            paper.Block.AppendEntity(viewport);
            viewport.ViewCenter = new GeoPoint2(0, 0);
            viewport.ViewHeight = 7500.0;
            viewport.TwistAngle = fortyFive;
            viewport.On = true;

            var builder = new DisplayBuilder(document.Database, document);
            DisplayList2 modelList = builder.Build(document.Database.ModelSpace, true);
            Assert.True(modelList.PaperOrientationSeen);
            DisplayList2 paperList = builder.Build(paper.Block, false);
            DisplayViewport2 drawnVp = paperList
                .Items.OfType<DisplayViewport2>()
                .Single(v => v.Handle == viewport.Handle);
            Assert.Equal(fortyFive, drawnVp.Twist, 6);

            // Counter-rotation sign (-twist) is reasoned from DisplayViewport2.ModelToPaper (+twist), not measured visually
            // in headless accoreconsole: net rotation on paper = drawn.Rotation + viewport.Twist.
            DisplayText2 drawnPo0 = drawnVp.Model.Items.OfType<DisplayText2>().Single(t => t.Handle == po0.Handle);
            DisplayText2 drawnPo30 = drawnVp.Model.Items.OfType<DisplayText2>().Single(t => t.Handle == po30.Handle);
            DisplayText2 drawnNoPo = drawnVp.Model.Items.OfType<DisplayText2>().Single(t => t.Handle == noPo.Handle);
            DisplayText2 drawnPoM30 = drawnVp.Model.Items.OfType<DisplayText2>().Single(t => t.Handle == poM30.Handle);
            DisplayText2 drawnPoAttr = drawnVp
                .Model.Items.OfType<DisplayText2>()
                .Single(t => t.Handle == attrOnlyInsert.Handle && t.Text == "POV1");

            Assert.Equal(0.0, NormalizeAngle(drawnPo0.Rotation + drawnVp.Twist), 6);
            Assert.Equal(thirty, NormalizeAngle(drawnPo30.Rotation + drawnVp.Twist), 6);
            Assert.Equal(fortyFive, NormalizeAngle(drawnNoPo.Rotation + drawnVp.Twist), 6);
            Assert.Equal(thirty, NormalizeAngle(drawnPoM30.Rotation + drawnVp.Twist), 6);
            Assert.Equal(0.0, NormalizeAngle(drawnPoAttr.Rotation + drawnVp.Twist), 6);

            DisplayText2 mtextPart = drawnPoM30.Parts.OfType<DisplayText2>().First();
            Assert.Equal(thirty, NormalizeAngle(mtextPart.Rotation + drawnVp.Twist), 6);

            // Annotative block with AcadAnnoPO: its horizontal line stays horizontal (0 deg) on paper despite 45 deg twist.
            DisplayPolyline2 blockLine = drawnVp
                .Model.Items.OfType<DisplayPolyline2>()
                .Single(l => l.Handle == poInsert.Handle);
            IReadOnlyList<double> xy = blockLine.Xy;
            Affine2 toPaper = drawnVp.ModelToPaper;
            double dx = toPaper.X(xy[2], xy[3]) - toPaper.X(xy[0], xy[1]);
            double dy = toPaper.Y(xy[2], xy[3]) - toPaper.Y(xy[0], xy[1]);
            Assert.Equal(0.0, NormalizeAngle(Math.Atan2(dy, dx)), 6);

            // Drawing with annotative text but NO PaperOrientation reuses the shared model cache in a twisted viewport.
            CadDocument noPoDoc = MetricAt1To50();
            AddAnnotativeStyle(noPoDoc, "ATXT", matchOrientation: false);
            noPoDoc.Database.Textstyle = "ATXT";
            Start(noPoDoc, "TEXT", P(0, 0), "2.5", "0", "ONLY_ANNO", Enter);
            CadSpace noPoPaper = noPoDoc.Spaces.First(s => !s.IsModel);

            // A layout has its own ANNOALLVISIBLE (0 until set, as AutoCAD 2021), and a viewport in one that differs from model
            // space's draws model space again; set to model space's 1, the list is shared.
            CadLayouts.SetAnnoAllVisible(noPoDoc, noPoPaper, true);
            var noPoVp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(150, 100, 0),
                Width = 200.0,
                Height = 150.0,
            };
            noPoPaper.Block.AppendEntity(noPoVp);
            noPoVp.ViewCenter = new GeoPoint2(0, 0);
            noPoVp.ViewHeight = 7500.0;
            noPoVp.TwistAngle = fortyFive;
            noPoVp.On = true;

            var noPoBuilder = new DisplayBuilder(noPoDoc.Database, noPoDoc);
            DisplayList2 noPoModel = noPoBuilder.Build(noPoDoc.Database.ModelSpace, true);
            Assert.True(noPoModel.AnnotativeSeen);
            Assert.False(noPoModel.PaperOrientationSeen);
            DisplayList2 noPoPaperList = noPoBuilder.Build(noPoPaper.Block, false);
            DisplayViewport2 drawnNoPoVp = noPoPaperList
                .Items.OfType<DisplayViewport2>()
                .Single(v => v.Handle == noPoVp.Handle);
            Assert.Same(noPoModel, drawnNoPoVp.Model);
        }

        [Fact]
        public void Row16_PaperOrientationAttributeInPaperOrientationBlock_IsCounterRotatedOnceAtAnotherScale()
        {
            CadDocument document = MetricAt1To50();
            AddAnnotativeStyle(document, "ATXTPO", matchOrientation: true);

            // An annotative block with Orient=Yes whose ATTRIB carries its own AcadAnnoPO: both are counter-rotated, so a viewport
            // twist of 45 degrees must be taken out once, not twice (the attribute, drawn from a copy at the 1:100 context, has no
            // owner to ask). A pin of that behaviour, not a regression test of the ATTRIB reading its own flag: the case
            // that was red before that is the ATTRIB with its own AcadAnnoPO in a block that is not oriented, in
            // Row16_PaperOrientationObjectsInTwistedViewport_MatchLayoutOrientation.
            var block = new DxfBlockTableRecord
            {
                Name = "ABLK_BOTH_PO",
                Units = DxfUnits.Millimeters,
                BlockScaling = DxfBlockScaling.Uniform,
            };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 5.0));
            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "BOTH1",
                    Prompt = "BOTHP1",
                    TextString = "BOTHV1",
                    Position = new GeoPoint3(10, 0, 0),
                    Height = 2.5,
                    TextStyleName = "ATXTPO",
                }
            );
            block.Annotative = DxfAnnotativeStates.True;
            block.XData = new[] { new DxfTypedValue(1001, "AcadAnnoPO"), new DxfTypedValue(1070, "1") };

            CadCommandSession session = Start(document, "-INSERT", "ABLK_BOTH_PO", P(500, 0), "1", "0", "BOTHV1");
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            DxfAttributeReference attribute = Assert.Single(insert.AttributeCollection);
            CadCommands.SetPaperOrientation(attribute, true);
            Assert.Equal(DxfPaperOrientationStates.True, insert.PaperOrientation);
            Assert.Equal(DxfPaperOrientationStates.True, attribute.PaperOrientation);

            Run(session, "-OBJECTSCALE", new[] { insert.Handle }, Enter, "A", "1:100", Enter);

            CadSpace paper = document.Spaces.First(s => !s.IsModel);
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(150, 100, 0),
                Width = 200.0,
                Height = 150.0,
            };
            paper.Block.AppendEntity(viewport);
            viewport.ViewCenter = new GeoPoint2(0, 0);
            viewport.ViewHeight = 15000.0;
            viewport.TwistAngle = 45.0 * Math.PI / 180.0;
            viewport.On = true;

            var builder = new DisplayBuilder(document.Database, document);
            builder.Build(document.Database.ModelSpace, true);
            DisplayList2 paperList = builder.Build(paper.Block, false);
            DisplayViewport2 drawnVp = paperList
                .Items.OfType<DisplayViewport2>()
                .Single(v => v.Handle == viewport.Handle);
            DisplayText2 drawn = drawnVp
                .Model.Items.OfType<DisplayText2>()
                .Single(t => t.Handle == insert.Handle && t.Text == "BOTHV1");

            // Net rotation on paper (as the test above reasons it: drawn rotation plus the twist) is 0, as AutoCAD 2021 keeps it.
            Assert.Equal(0.0, NormalizeAngle(drawn.Rotation + drawnVp.Twist), 6);
        }

        #endregion
    }
}
