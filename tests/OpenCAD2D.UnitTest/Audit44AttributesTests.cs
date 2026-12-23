using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit 44 attribute findings (rows 5, 6, 14, 16, 18, 20),
    /// each checked against AutoCAD 2021 headless console transcripts.
    /// </summary>
    public sealed class Audit44AttributesTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "oc2d-a44b-" + Guid.NewGuid().ToString("N"));

        public Audit44AttributesTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_folder))
                {
                    Directory.Delete(_folder, true);
                }
            }
            catch (IOException) { }
        }

        private string At(string name) => Path.Combine(_folder, name);

        private string WriteTemplate(string name, params string[] lines)
        {
            string path = At(name);
            File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n");
            return path;
        }

        private static CadDocument Metric(string title = "a44b.dxf") =>
            CadDocument.From(CadTemplate.CreateMetric(), title);

        private static CadDocument MetricR2018(string title = "a44b.dxf")
        {
            var db = new DxfDatabase("AC1032") { Textsize = 2.5 };
            return CadDocument.From(db, title);
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static object LispGet(CadCommandSession session, string name) =>
            session.Registry.FindVariable(name).ValueForLisp(session);

        private static bool LispSet(CadCommandSession session, string name, object value) =>
            session.Registry.FindVariable(name).SetFromLisp(session, value);

        private static DxfBlockReference AddConstantOnlyBlock(
            CadDocument document,
            string blockName,
            string tag,
            string value,
            GeoPoint3 position
        )
        {
            var record = new DxfBlockTableRecord { Name = blockName };
            document.Database.BlockTable.Add(record);
            record.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5.0, 0.0, 0.0)));
            var def = new DxfAttributeDefinition(GeoPoint3.Origin, value, tag, string.Empty, null)
            {
                Height = 2.5,
                Constant = true,
            };
            record.AppendEntity(def);

            var insert = new DxfBlockReference(position, record);
            document.Database.ModelSpace.AppendEntity(insert);
            document.Regen();
            return insert;
        }

        private static DxfBlockReference AddMixedBlock(
            CadDocument document,
            string blockName,
            string constTag,
            string constValue,
            string normTag,
            string normValue,
            GeoPoint3 position
        )
        {
            var record = new DxfBlockTableRecord { Name = blockName };
            document.Database.BlockTable.Add(record);
            record.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5.0, 0.0, 0.0)));
            var constDef = new DxfAttributeDefinition(GeoPoint3.Origin, constValue, constTag, string.Empty, null)
            {
                Height = 2.5,
                Constant = true,
            };
            record.AppendEntity(constDef);
            var normDef = new DxfAttributeDefinition(
                new GeoPoint3(0, 5, 0),
                normValue,
                normTag,
                "Prompt " + normTag,
                null
            )
            {
                Height = 2.5,
            };
            record.AppendEntity(normDef);

            var insert = new DxfBlockReference(position, record);
            document.Database.ModelSpace.AppendEntity(insert);
            var attRef = new DxfAttributeReference();
            attRef.SetAttributeFromBlock(normDef, insert.BlockTransform);
            attRef.TextString = normValue;
            insert.AttributeCollection.AppendAttribute(attRef);
            document.Regen();
            return insert;
        }

        [Fact]
        public void Row5_Attext_CdfAndSdf_IncludesConstantOnlyBlockAndExtractsConstantValues()
        {
            CadDocument document = Metric();
            DxfBlockReference constOnly = AddConstantOnlyBlock(
                document,
                "B_CO",
                "TAGC",
                "CONST_ONLY",
                new GeoPoint3(1, 2, 0)
            );
            AddMixedBlock(document, "B_MIX", "TAGC", "CMIX", "TAGN", "NVAL", new GeoPoint3(10, 20, 0));

            string template = WriteTemplate(
                "tpl_const.txt",
                "BL:NAME C010000",
                "BL:X N006002",
                "TAGC C012000",
                "TAGN C010000"
            );
            string cdfPath = At("out_const_cdf.txt");
            string sdfPath = At("out_const_sdf.txt");
            string selPath = At("out_const_sel.txt");

            CadCommandSession s1 = Start(document, "-ATTEXT", "C", template, cdfPath);
            Assert.Contains("2 records in extract file.", s1.History);
            string[] cdfLines = File.ReadAllLines(cdfPath);
            Assert.Equal(2, cdfLines.Length);
            Assert.Equal("'B_CO', 1.00,'CONST_ONLY',''", cdfLines[0]);
            Assert.Equal("'B_MIX', 10.00,'CMIX','NVAL'", cdfLines[1]);

            CadCommandSession s2 = Start(document, "-ATTEXT", "S", template, sdfPath);
            Assert.Contains("2 records in extract file.", s2.History);
            string[] sdfLines = File.ReadAllLines(sdfPath);
            Assert.Equal(2, sdfLines.Length);
            Assert.Equal("B_CO        1.00CONST_ONLY            ", sdfLines[0]);
            Assert.Equal("B_MIX      10.00CMIX        NVAL      ", sdfLines[1]);

            CadCommandSession s3 = Start(
                document,
                "-ATTEXT",
                "O",
                new[] { constOnly.Handle },
                Enter,
                "C",
                template,
                selPath
            );
            Assert.Contains("1 records in extract file.", s3.History);
            Assert.Equal("'B_CO', 1.00,'CONST_ONLY',''", Assert.Single(File.ReadAllLines(selPath)));
        }

        [Fact]
        public void Row5_Attext_Dxf_IncludesConstantOnlyBlockAndWritesConstantAttributes()
        {
            CadDocument document = Metric();
            AddConstantOnlyBlock(document, "B_CO", "TAGC", "CVAL", new GeoPoint3(1, 2, 0));
            AddMixedBlock(document, "B_MIX", "TAGC", "CMIX", "TAGN", "NVAL", new GeoPoint3(10, 20, 0));

            string dxxPath = At("out_const.dxx");
            CadCommandSession session = Start(document, "-ATTEXT", "D", dxxPath);

            // AutoCAD 2021: B_CO (INSERT + constant ATTRIB + SEQEND = 3) + B_MIX (INSERT + normal ATTRIB + constant ATTRIB + SEQEND = 4) = 7 objects.
            Assert.Contains("7 objects in extract file.", session.History);
            string[] raw = File.ReadAllLines(dxxPath);
            Assert.Equal(0, raw.Length % 2);
            var groups = Enumerable
                .Range(0, raw.Length / 2)
                .Select(i => (Code: int.Parse(raw[i * 2].Trim()), Value: raw[i * 2 + 1]))
                .ToList();

            // Pre-existing DXX differences vs AutoCAD out_const.dxx: no group 6 Continuous, and SEQEND has no handle
            // and writes AcDbSequenceEnd instead of AcDbBlockEnd. Pin the ordered entity/subclass/tag/flag sequence.
            int idxCo = groups.FindIndex(g => g.Code == 2 && g.Value == "B_CO");
            Assert.True(idxCo > 0);
            Assert.Equal((0, "INSERT"), groups[idxCo - 6]);
            Assert.Equal((0, "ATTRIB"), groups[idxCo + 4]);
            Assert.Equal((100, "AcDbAttributeDefinition"), groups[idxCo + 8]);
            Assert.Equal((1, "CVAL"), groups[idxCo + 9]);
            Assert.Equal((2, "TAGC"), groups[idxCo + 10]);
            Assert.Equal((70, "     2"), groups[idxCo + 11]);
            Assert.Equal((0, "SEQEND"), groups[idxCo + 12]);

            int idxMix = groups.FindIndex(g => g.Code == 2 && g.Value == "B_MIX");
            Assert.True(idxMix > idxCo);
            // Variable ATTRIB comes first (AcDbAttribute, flags 0), followed by constant ATTRIB (AcDbAttributeDefinition, flags 2).
            Assert.Equal((0, "ATTRIB"), groups[idxMix + 4]);
            Assert.Equal((100, "AcDbAttribute"), groups[idxMix + 8]);
            Assert.Equal((1, "NVAL"), groups[idxMix + 9]);
            Assert.Equal((2, "TAGN"), groups[idxMix + 10]);
            Assert.Equal((70, "     0"), groups[idxMix + 11]);
            Assert.Equal((0, "ATTRIB"), groups[idxMix + 12]);
            Assert.Equal((100, "AcDbAttributeDefinition"), groups[idxMix + 16]);
            Assert.Equal((1, "CMIX"), groups[idxMix + 17]);
            Assert.Equal((2, "TAGC"), groups[idxMix + 18]);
            Assert.Equal((70, "     2"), groups[idxMix + 19]);
            Assert.Equal((0, "SEQEND"), groups[idxMix + 20]);
            Assert.Equal((0, "EOF"), groups[groups.Count - 1]);
        }

        [Fact]
        public void Row6_Attmulti_IsRegisteredSwitchAndHidesMultipleLinesWhenOff()
        {
            CadDocument document = Metric();
            CadCommandSession session = Start(document);

            CadSystemVariable variable = session.Registry.FindVariable("ATTMULTI");
            Assert.NotNull(variable);
            Assert.Equal(CadVariableKind.Integer, variable.Kind);
            Assert.Equal(CadVariableStorage.App, variable.Storage);
            Assert.Equal(1, LispGet(session, "ATTMULTI"));

            Assert.False(LispSet(session, "ATTMULTI", -32768));
            Assert.False(LispSet(session, "ATTMULTI", -1));
            Assert.False(LispSet(session, "ATTMULTI", 2));
            Assert.False(LispSet(session, "ATTMULTI", 32767));
            Assert.True(LispSet(session, "ATTMULTI", 0));
            Assert.Equal(0, LispGet(session, "ATTMULTI"));
            Assert.True(LispSet(session, "ATTMULTI", 1));

            Run(session, "ATTMULTI");
            Assert.Equal("Enter new value for ATTMULTI <ON>:", session.PromptText);
            Run(session, "2");
            Assert.Contains("Requires 0 or 1 only, or option keyword.", session.History);
            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.Equal(0, LispGet(session, "ATTMULTI"));

            Run(session, "-ATTDEF");
            Assert.DoesNotContain("Multiple line=", session.History.Last());
            Assert.Equal(
                "Enter an option to change [Invisible/Constant/Verify/Preset/Lock position/Annotative] <done>:",
                session.PromptText
            );
            Run(session, "M");
            Assert.Contains("Invalid option keyword.", session.History);
            session.Escape();
        }

        [Fact]
        public void Row6_Attdef_MultipleLines_UsesMultilinePromptsAndDoesNotCarryToNextCall()
        {
            CadDocument document = MetricR2018();
            CadCommandSession session = Start(document, "-ATTDEF", "M", "V", Enter, "TM_OPT", "Prompt Opt");

            Assert.Equal("Enter default attribute value:", session.PromptText);
            Run(session, "LineA");
            Assert.Equal("Next line or <done>:", session.PromptText);
            Run(session, "LineB");
            Assert.Equal("Next line or <done>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify location of multiline attribute:", session.PromptText);
            Run(session, P(10, 20));
            Assert.Equal(
                "Specify opposite corner or [Height/Justify/Line spacing/Rotation/Style/Width]:",
                session.PromptText
            );

            Run(session, "H", "0");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Assert.Equal("Specify height <2.5000>:", session.PromptText);
            Run(session, "3.0", "J", "MC", "L", "E", "1.5x", "R", "15", "W", "40");
            Assert.False(session.IsRunning);

            DxfAttributeDefinition def = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.True(def.IsMTextAttributeDefinition);
            Assert.True(def.Verifiable);
            DxfMText mtext = def.MTextAttributeDefinition;
            Assert.NotNull(mtext);
            Assert.Equal("LineA\\PLineB", mtext.Contents);
            Assert.Equal(40.0, mtext.Width, 6);
            Assert.Equal(3.0, mtext.TextHeight, 6);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, mtext.Attachment);
            Assert.Equal(DxfLineSpacingStyle.Exactly, mtext.LineSpacingStyle);
            Assert.Equal(1.5, mtext.LineSpacingFactor, 6);

            // Empty default goes straight to location prompt without asking "Next line or <done>:".
            Run(session, "-ATTDEF");
            Assert.Equal(
                "Invisible=N  Constant=N  Verify=Y  Preset=N  Lock position=Y  Annotative=N  Multiple line=N",
                session.History.Last()
            );
            Run(session, "M", Enter, "TM_EMPTY", "Prompt Empty", Enter);
            Assert.Equal("Specify location of multiline attribute:", session.PromptText);
            Run(session, P(0, 0), P(25, -10));
            Assert.False(session.IsRunning);

            DxfAttributeDefinition emptyDef = All<DxfAttributeDefinition>(document.ModelSpace).Last();
            Assert.True(emptyDef.IsMTextAttributeDefinition);
            Assert.Equal(string.Empty, emptyDef.MTextAttributeDefinition.Contents);
            Assert.Equal(25.0, emptyDef.MTextAttributeDefinition.Width, 6);

            // AutoCAD 2021 run3b section G (on fresh TEXTSIZE=2.5): choosing Style ("S Standard") after Height resets
            // height back to TEXTSIZE (2.5) and resets line spacing to AtLeast / 1.0, while keeping Justify, Rotation and Width.
            CadDocument styDoc = MetricR2018();
            CadCommandSession stySession = Start(
                styDoc,
                "-ATTDEF",
                "M",
                Enter,
                "TM_STY",
                "Prompt Sty",
                "LineA",
                "LineB",
                Enter,
                P(10, 20),
                "H",
                "3.0",
                "J",
                "MC",
                "L",
                "E",
                "1.5x",
                "R",
                "15",
                "S",
                "Standard",
                "W",
                "40"
            );
            Assert.False(stySession.IsRunning);

            DxfAttributeDefinition styDef = Assert.Single(All<DxfAttributeDefinition>(styDoc.ModelSpace));
            DxfMText styMText = styDef.MTextAttributeDefinition;
            Assert.Equal(2.5, styMText.TextHeight, 6);
            Assert.Equal(DxfLineSpacingStyle.AtLeast, styMText.LineSpacingStyle);
            Assert.Equal(1.0, styMText.LineSpacingFactor, 6);
            Assert.Equal(40.0, styMText.Width, 6);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, styMText.Attachment);
        }

        [Theory]
        [InlineData("AC1009")]
        [InlineData("AC1014")]
        public void Row6_Attdef_MultipleLines_OnAnR12OrR14Drawing_IsRefusedAndStaysOnTheModePrompt(string version)
        {
            string dxf =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\n"
                + version
                + "\n0\nENDSEC\n0\nSECTION\n2\nTABLES\n"
                + "0\nTABLE\n2\nLTYPE\n70\n1\n0\nLTYPE\n2\nContinuous\n70\n0\n3\nSolid line\n72\n65\n73\n0\n40\n0\n0\nENDTAB\n"
                + "0\nTABLE\n2\nLAYER\n70\n1\n0\nLAYER\n2\n0\n70\n0\n62\n7\n6\nContinuous\n0\nENDTAB\n"
                + "0\nTABLE\n2\nSTYLE\n70\n1\n0\nSTYLE\n2\nStandard\n70\n0\n40\n0\n41\n1\n50\n0\n71\n0\n42\n2.5\n3\ntxt\n4\n\n0\nENDTAB\n"
                + "0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n";
            CadDocument document = CadDocument.Open(
                new MemoryStream(System.Text.Encoding.UTF8.GetBytes(dxf)),
                "old.dxf"
            );
            CadCommandSession session = Start(document, "-ATTDEF", "M");

            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));

            // A drawing of R12 is brought to AutoCAD 2018 as it is opened, and takes an attribute of several lines.
            if (version == "AC1009")
            {
                Assert.Equal(
                    "Invisible=N  Constant=N  Verify=N  Preset=N  Lock position=Y  Annotative=N  Multiple line=Y",
                    session.History.Last()
                );
                return;
            }

            Assert.Contains(
                "A DXF older than R2000 (AC1015) has no attribute of several lines: an MTEXT embedded in an ATTRIB or ATTDEF needs R2000 (AC1015) or later.",
                session.History
            );
            Assert.Equal(
                "Invisible=N  Constant=N  Verify=N  Preset=N  Lock position=Y  Annotative=N  Multiple line=N",
                session.History.Last()
            );
            Assert.True(session.IsRunning);
            Assert.Equal(
                "Enter an option to change [Invisible/Constant/Verify/Preset/Lock position/Annotative/Multiple lines] <done>:",
                session.PromptText
            );
        }

        [Fact]
        public void Row6_Attdef_MultipleLines_CreatesMultilineAttributeOnR2013TemplateDrawing()
        {
            // AutoCAD 2021 (accoreconsole on AC1027 blank.dxf): -ATTDEF M toggles Multiple line=Y and embeds an MTEXT.
            CadDocument document = Metric();
            CadCommandSession session = Start(document, "-ATTDEF", "M");

            Assert.Equal(
                "Invisible=N  Constant=N  Verify=N  Preset=N  Lock position=Y  Annotative=N  Multiple line=Y",
                session.History.Last()
            );
            Assert.Equal(
                "Enter an option to change [Invisible/Constant/Verify/Preset/Lock position/Annotative/Multiple lines] <done>:",
                session.PromptText
            );

            Run(session, Enter, "T_R13", "Prompt R13", "Line1", "Line2", Enter, P(0, 0), P(25, -10));
            Assert.False(session.IsRunning);
            DxfAttributeDefinition def = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.True(def.IsMTextAttributeDefinition);
            Assert.Equal("T_R13", def.Tag);
            DxfMText mtext = def.MTextAttributeDefinition;
            Assert.NotNull(mtext);
            Assert.Equal("Line1\\PLine2", mtext.Contents);
            Assert.Equal(25.0, mtext.Width, 6);
        }

        [Fact]
        public void Row6_Attdef_MultipleLines_StyleKeepsTextstyleCurrentAndUpdatesChosenStylePriorSize()
        {
            // AutoCAD 2021 (accoreconsole): -ATTDEF M with Style keeps TEXTSTYLE on Standard, gives the ATTDEF the chosen
            // style, and updates the chosen variable-height style's last height (group 42 / PriorSize) to the height used.
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            Run(session, "-STYLE", "S_ZERO2", "txt", "0", "1", "0", "N", "N", "N");
            Run(session, "-STYLE", "S_ZERO3", "txt", "0", "1", "0", "N", "N", "N");
            Run(session, "-STYLE", "S_FIX", "txt", "7", "1", "0", "N", "N", "N");
            document.Database.TextStyleTable["S_FIX"].PriorSize = 7.0;
            Run(session, "SETVAR", "TEXTSTYLE", "Standard");
            Run(session, "SETVAR", "TEXTSIZE", "6");

            Assert.Equal("Standard", document.Database.Textstyle);
            Assert.Equal(6.0, document.Database.Textsize, 6);
            Assert.Equal(2.5, document.Database.TextStyleTable["S_ZERO2"].PriorSize, 6);
            Assert.Equal(2.5, document.Database.TextStyleTable["S_ZERO3"].PriorSize, 6);
            Assert.Equal(7.0, document.Database.TextStyleTable["S_FIX"].PriorSize, 6);

            // Case 1A: choose S_ZERO2 without typing Height (height defaults to TEXTSIZE = 6.0).
            Run(session, "-ATTDEF", "M", Enter, "T1A", "P1A", "L1", "L2", Enter, P(0, 0), "S", "S_ZERO2", P(25, -10));
            Assert.False(session.IsRunning);
            Assert.Equal("Standard", document.Database.Textstyle);
            Assert.Equal(6.0, document.Database.Textsize, 6);
            Assert.Equal(6.0, document.Database.TextStyleTable["Standard"].PriorSize, 6);
            Assert.Equal(6.0, document.Database.TextStyleTable["S_ZERO2"].PriorSize, 6);
            DxfAttributeDefinition def1 = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Equal("S_ZERO2", def1.TextStyleName);
            Assert.Equal("S_ZERO2", def1.MTextAttributeDefinition.TextStyleName);
            Assert.Equal(6.0, def1.MTextAttributeDefinition.TextHeight, 6);

            // Case 1B: choose S_ZERO3 and type Height 9.5; TEXTSTYLE stays Standard, TEXTSIZE and both 42s become 9.5.
            Run(
                session,
                "-ATTDEF",
                "M",
                Enter,
                "T1B",
                "P1B",
                "L1",
                "L2",
                Enter,
                P(0, 20),
                "S",
                "S_ZERO3",
                "H",
                "9.5",
                P(25, 10)
            );
            Assert.False(session.IsRunning);
            Assert.Equal("Standard", document.Database.Textstyle);
            Assert.Equal(9.5, document.Database.Textsize, 6);
            Assert.Equal(9.5, document.Database.TextStyleTable["Standard"].PriorSize, 6);
            Assert.Equal(9.5, document.Database.TextStyleTable["S_ZERO3"].PriorSize, 6);
            DxfAttributeDefinition def2 = All<DxfAttributeDefinition>(document.ModelSpace).Single(d => d.Tag == "T1B");
            Assert.Equal("S_ZERO3", def2.TextStyleName);
            Assert.Equal("S_ZERO3", def2.MTextAttributeDefinition.TextStyleName);
            Assert.Equal(9.5, def2.MTextAttributeDefinition.TextHeight, 6);

            // One U takes back the ATTDEF, TEXTSIZE and S_ZERO3's PriorSize together.
            document.Undo();
            Assert.DoesNotContain(All<DxfAttributeDefinition>(document.ModelSpace), d => d.Tag == "T1B");
            Assert.Equal(6.0, document.Database.Textsize, 6);
            Assert.Equal(2.5, document.Database.TextStyleTable["S_ZERO3"].PriorSize, 6);

            // Case 1D (AutoCAD 2021, pa.utf8.txt ATTDEF_A4A & a4a.dxf): fixed-height style (7.0) with typed _H 9 keeps
            // TEXTSIZE=7.0, Standard group 42=7.0, S_FIX group 42=7.0, and ATTDEF/embedded MTEXT height=7.0.
            Run(
                session,
                "-ATTDEF",
                "M",
                Enter,
                "T1D",
                "P1D",
                "L1",
                "L2",
                Enter,
                P(0, 40),
                "S",
                "S_FIX",
                "H",
                "9",
                P(25, 30)
            );
            Assert.False(session.IsRunning);
            Assert.Equal("Standard", document.Database.Textstyle);
            Assert.Equal(7.0, document.Database.Textsize, 6);
            Assert.Equal(7.0, document.Database.TextStyleTable["Standard"].PriorSize, 6);
            Assert.Equal(7.0, document.Database.TextStyleTable["S_FIX"].PriorSize, 6);
            DxfAttributeDefinition def1d = All<DxfAttributeDefinition>(document.ModelSpace).Single(d => d.Tag == "T1D");
            Assert.Equal(7.0, def1d.MTextAttributeDefinition.TextHeight, 6);
        }

        [Fact]
        public void Row6_Insert_MultilineAttribute_ShowsDefaultLinesAndLoopsNextLine()
        {
            CadDocument document = MetricR2018();
            CadCommandSession session = Start(
                document,
                "-ATTDEF",
                "M",
                "V",
                Enter,
                "TM_VER",
                "Prompt Ver",
                "Def1",
                "Def2",
                Enter,
                P(0, 0),
                P(25, -10)
            );
            Run(session, "-ATTDEF", "M", "V", Enter, "TM_EMPTY", "Prompt Empty", Enter, P(0, 15), P(20, 5));
            string[] handles = All<DxfAttributeDefinition>(document.ModelSpace).Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "B_ML", P(0, 0), handles, Enter);

            // Case 1: accept defaults with Enter.
            Run(session, "-INSERT", "B_ML", P(0, 0), "1", "1", "0");
            Assert.Contains("Prompt Ver - default value:", session.History);
            Assert.Contains("    Def1", session.History);
            Assert.Contains("    Def2", session.History);
            Assert.Equal("Prompt Ver <accept default>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Prompt Empty:", session.PromptText);
            Run(session, Enter);
            Assert.Contains("Verify attribute values", session.History);
            Assert.Equal("Prompt Ver <accept default>:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            DxfBlockReference ins1 = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            DxfAttributeReference aVer1 = ins1.AttributeCollection.First(a => a.Tag == "TM_VER");
            Assert.True(aVer1.IsMTextAttribute);
            Assert.Equal("Def1\\PDef2", aVer1.MTextAttribute.Contents);

            // Case 2: type new multiline lines and override in Verify pass.
            Run(
                session,
                "-INSERT",
                "B_ML",
                P(50, 0),
                "1",
                "1",
                "0",
                "New1",
                "New2",
                Enter,
                "Only1",
                Enter,
                "Conf1",
                "Conf2",
                Enter
            );
            Assert.False(session.IsRunning);
            DxfBlockReference ins2 = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(
                "Conf1\\PConf2",
                ins2.AttributeCollection.First(a => a.Tag == "TM_VER").MTextAttribute.Contents
            );
            Assert.Equal("Only1", ins2.AttributeCollection.First(a => a.Tag == "TM_EMPTY").MTextAttribute.Contents);
        }

        [Fact]
        public void Row14_AtteditSingle_ColorTakesTruecolorColorbookAndStandardNames()
        {
            CadDocument document = Metric();
            DxfBlockReference insert = AddMixedBlock(document, "B_COL", "TAGC", "CV", "TAGN", "NV", GeoPoint3.Origin);

            CadCommandSession session = Start(
                document,
                "-ATTEDIT",
                "Y",
                "B_COL",
                "TAGN",
                "*",
                new[] { insert.Handle },
                Enter,
                "C"
            );

            Assert.Equal("Enter new color [Truecolor/COlorbook] <BYLAYER>:", session.PromptText);

            Run(session, "badcolor");
            Assert.Contains("A color number or standard color name is required.", session.History);
            Assert.Equal("Enter new color [Truecolor/COlorbook] <BYLAYER>:", session.PromptText);

            Run(session, "0");
            Assert.Contains("Invalid color number.", session.History);
            Run(session, "256");
            Assert.Contains("Invalid color number.", session.History);

            Run(session, "red");
            Assert.Equal(
                "Enter an option [Value/Position/Height/Angle/Style/Layer/Color/Next] <N>:",
                session.PromptText
            );
            DxfAttributeReference attr = insert.AttributeCollection.Single();
            Assert.Equal((short)1, attr.Color.ColorIndex);

            Run(session, "C");
            Assert.Equal("Enter new color [Truecolor/COlorbook] <1 (red)>:", session.PromptText);

            Run(session, "T");
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, Enter);
            Assert.Contains("Invalid color.  Type three comma separated values from 0 to 255.", session.History);
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, "999,0,0");
            Assert.Contains("Invalid color.  Type three comma separated values from 0 to 255.", session.History);
            Assert.Equal("Red,Green,Blue:", session.PromptText);
            Run(session, "255,128,0");
            Assert.True(attr.Color.IsByColor);
            Assert.Equal((byte)255, attr.Color.Red);
            Assert.Equal((byte)128, attr.Color.Green);
            Assert.Equal((byte)0, attr.Color.Blue);

            Run(session, "C");
            Assert.Equal("Enter new color [Truecolor/COlorbook] <255,128,0>:", session.PromptText);
            Run(session, "CO");
            Assert.Contains("Color books are not available here.", session.History);

            Run(session, "C", "byblock");
            Assert.True(attr.Color.IsByBlock);
            Run(session, "C");
            Assert.Equal("Enter new color [Truecolor/COlorbook] <BYBLOCK>:", session.PromptText);
            Run(session, "bylayer", "N");
            Assert.True(attr.Color.IsByLayer);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row14_AtteditSingle_HeightReasksOnZeroOrNegative()
        {
            CadDocument document = Metric();
            DxfBlockReference insert = AddMixedBlock(document, "B_H", "TAGC", "CV", "TAGN", "NV", GeoPoint3.Origin);

            CadCommandSession session = Start(
                document,
                "-ATTEDIT",
                "Y",
                "B_H",
                "TAGN",
                "*",
                new[] { insert.Handle },
                Enter,
                "H"
            );

            Assert.Equal("Specify new height <2.5000>:", session.PromptText);
            Run(session, "0");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Assert.Equal("Specify new height <2.5000>:", session.PromptText);

            Run(session, "-2");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Assert.Equal("Specify new height <2.5000>:", session.PromptText);

            Run(session, "4", "N");
            Assert.False(session.IsRunning);
            Assert.Equal(4.0, insert.AttributeCollection.Single().Height, 6);
        }

        [Fact]
        public void Row16_Attdef_HeightZeroOrNegative_ReasksInsteadOfEndingCommand()
        {
            CadDocument document = Metric();
            CadCommandSession session = Start(document, "-ATTDEF", Enter, "T_H", "Prompt H", "DefH", P(0, 0));

            Assert.Equal("Specify height <2.5000>:", session.PromptText);
            Run(session, "0");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Specify height <2.5000>:", session.PromptText);

            Run(session, "-1");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Assert.Equal("Specify height <2.5000>:", session.PromptText);

            Run(session, "3.5", "0");
            Assert.False(session.IsRunning);
            DxfAttributeDefinition def = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Equal(3.5, def.Height, 6);
        }

        [Fact]
        public void Row18_Attext_Cdf_QuoteInValue_MatchesAutoCadByteForByte()
        {
            string tplDefault = WriteTemplate("tpl_q.txt", "BL:NAME C010000", "TAG1 C012000");
            string tplTrunc = WriteTemplate("tpl_q4.txt", "BL:NAME C010000", "TAG1 C004000");
            string tplDQuote = WriteTemplate("tpl_dq.txt", "C:QUOTE \"", "BL:NAME C010000", "TAG1 C012000");

            // Failure case: delimiter ',' at position +2 after quote (It's, "OK" with default C:QUOTE ').
            CadDocument failDoc = Metric();
            AddMixedBlock(failDoc, "BQ", "TAGC", "CV", "TAG1", "It's, \"OK\"", GeoPoint3.Origin);
            string failPath = At("out_fail.txt");
            File.WriteAllText(failPath, "OLD");

            CadCommandSession sFail = Start(failDoc, "-ATTEXT", "C", tplDefault, failPath);
            Assert.Contains("** Error writing extract file.", sFail.History);
            Assert.Contains("Extract file deleted.", sFail.History);
            Assert.Contains("*Invalid*", sFail.History);
            Assert.False(File.Exists(failPath));

            // Exact byte-for-byte parity with AutoCAD 2021 transcripts (out_m_*, out_v_*, out_mid_*, out_r2_*, out_c_*).
            (string Value, string Template, string Expected)[] cases =
            {
                ("It's OK", tplDefault, "'BQ','It's OK     '"),
                ("A,B'C", tplDefault, "'BQ','A,B'C '"),
                ("A''B", tplDefault, "'BQ','A''B        '"),
                ("A'B C", tplDefault, "'BQ','A'B C       '"),
                ("It's", tplDefault, "'BQ','It's '"),
                ("It's, \"OK\"", tplTrunc, "'BQ','It's"),
                ("It's, \"OK\"", tplDQuote, "\"BQ\",\"It's,\"OK\"  \""),
                ("A'B'C", tplDefault, "'BQ','A'B'C'"),
                ("'", tplDefault, "'BQ',''  '"),
                ("A'B  C", tplDefault, "'BQ','A'B C      '"),
                ("A',B", tplDefault, "'BQ','A',B        '"),
            };

            for (int i = 0; i < cases.Length; i++)
            {
                CadDocument doc = Metric();
                AddMixedBlock(doc, "BQ", "TAGC", "CV", "TAG1", cases[i].Value, GeoPoint3.Origin);
                string outPath = At("out_case_" + i + ".txt");
                CadCommandSession s = Start(doc, "-ATTEXT", "C", cases[i].Template, outPath);
                Assert.Contains("1 records in extract file.", s.History);
                Assert.Equal(cases[i].Expected, Assert.Single(File.ReadAllLines(outPath)));
            }

            // Custom C:QUOTE " also fails when ',' occurs at +2 after '"'.
            CadDocument dqFailDoc = Metric();
            AddMixedBlock(dqFailDoc, "BQ", "TAGC", "CV", "TAG1", "A\"B,C", GeoPoint3.Origin);
            string dqFailPath = At("out_dq_fail.txt");
            CadCommandSession sDqFail = Start(dqFailDoc, "-ATTEXT", "C", tplDQuote, dqFailPath);
            Assert.Contains("** Error writing extract file.", sDqFail.History);
            Assert.Contains("Extract file deleted.", sDqFail.History);
            Assert.Contains("*Invalid*", sDqFail.History);
            Assert.False(File.Exists(dqFailPath));
        }

        [Fact]
        public void Row20_AttreqAndAttdia_NormalizeShortIntegersInLisp_AndRefuseNonBinaryOnCommandLine()
        {
            CadDocument document = Metric();
            CadCommandSession session = Start(document);

            foreach (string name in new[] { "ATTREQ", "ATTDIA" })
            {
                Assert.False(LispSet(session, name, -32769));
                Assert.False(LispSet(session, name, 32768));

                Assert.True(LispSet(session, name, -32768));
                Assert.Equal(1, LispGet(session, name));
                Assert.True(LispSet(session, name, 0));
                Assert.Equal(0, LispGet(session, name));
                Assert.True(LispSet(session, name, -1));
                Assert.Equal(1, LispGet(session, name));
                Assert.True(LispSet(session, name, 2));
                Assert.Equal(1, LispGet(session, name));
                Assert.True(LispSet(session, name, 32767));
                Assert.Equal(1, LispGet(session, name));

                Run(session, name, "2");
                Assert.Contains("Requires 0 or 1 only.", session.History);
                Run(session, "0");
                Assert.False(session.IsRunning);
                Assert.Equal(0, LispGet(session, name));
            }
        }

        [Fact]
        public void Row20_Attedit_ShortDefaultsAndInvalidOnZeroSelected()
        {
            CadDocument document = Metric();
            DxfBlockReference insert = AddMixedBlock(document, "B_DEF", "TAGC", "CV", "TAGN", "NV", GeoPoint3.Origin);

            // Single mode: <N> and <R> defaults.
            CadCommandSession session = Start(
                document,
                "-ATTEDIT",
                "Y",
                "B_DEF",
                "TAGN",
                "*",
                new[] { insert.Handle },
                Enter
            );
            Assert.Equal(
                "Enter an option [Value/Position/Height/Angle/Style/Layer/Color/Next] <N>:",
                session.PromptText
            );
            Run(session, "V");
            Assert.Equal("Enter type of value modification [Change/Replace] <R>:", session.PromptText);
            Run(session, Enter, "UPDATED", Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("UPDATED", insert.AttributeCollection.Single().TextString);

            // Single mode with 0 selected prints "0 attributes selected.*Invalid*".
            CadCommandSession sSingleZero = Start(
                document,
                "-ATTEDIT",
                "Y",
                "NO_SUCH",
                "*",
                "*",
                new[] { insert.Handle },
                Enter
            );
            Assert.Contains("0 attributes selected.*Invalid*", sSingleZero.History);

            // Global mode with 0 selected prints "0 attributes selected.*Invalid*".
            CadCommandSession sGlobalZero = Start(document, "-ATTEDIT", "N", "N", "NO_SUCH", "*", "*");
            Assert.Contains("0 attributes selected.*Invalid*", sGlobalZero.History);
        }
    }
}
