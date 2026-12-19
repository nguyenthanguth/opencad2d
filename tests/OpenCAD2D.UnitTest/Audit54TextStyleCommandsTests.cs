using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit54 package tx54a (rows H2, M3 OpenCAD2D side, M4, M5, L1):
    /// -STYLE (SHX+BigFont comma syntax, TrueType Bold/Italic names, Annotative Match orientation XData,
    /// rejecting missing fonts), -TEXT Style switch PriorSize, -STYLE ? / Style ? listing format,
    /// -PURGE Verify = Yes output, and TEXTEDIT Single invalid-selection message.
    /// </summary>
    public sealed class Audit54TextStyleCommandsTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        private static void Near(double expected, double actual)
        {
            Assert.True(
                Math.Abs(expected - actual) <= Tol.EqualPoint,
                "Expected " + expected + ", got " + actual + "."
            );
        }

        [Fact]
        public void H2a_DashStyle_ShxWithBigFontCommaSyntax_WritesGroup3And4AndShowsInDefaultPrompt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (03-style-rename-purge.utf8.txt:94,121-122): txt.shx,bigfont.shx -> (3 . "txt.shx") (4 . "bigfont.shx").
            Run(session, "-STYLE", "S_BIG", "txt.shx,bigfont.shx", "0", "1", "0", "N", "N", "N");
            Assert.False(session.IsRunning);
            DxfTextStyleTableRecord big = document.Database.TextStyleTable["S_BIG"];
            Assert.Equal("txt.shx", big.FileName);
            Assert.Equal("bigfont.shx", big.BigFontFileName);
            Assert.Equal(string.Empty, big.Font.TypeFace);

            // AutoCAD 2021 (probe1.utf8.txt:35-63): txt,bigfont -> (3 . "txt.shx") (4 . "bigfont.shx").
            Run(session, "-STYLE", "S_BIG_NOEXT", "txt,bigfont", "0", "1", "0", "N", "N", "N");
            Assert.False(session.IsRunning);
            DxfTextStyleTableRecord bigNoExt = document.Database.TextStyleTable["S_BIG_NOEXT"];
            Assert.Equal("txt.shx", bigNoExt.FileName);
            Assert.Equal("bigfont.shx", bigNoExt.BigFontFileName);

            // AutoCAD 2021 (probe5.utf8.txt:35-53): standalone bigfont keeps default primary SHX and sets group 4.
            Run(session, "-STYLE", "S_ONLYBIG", "bigfont", "0", "1", "0", "N", "N", "N");
            Assert.False(session.IsRunning);
            DxfTextStyleTableRecord onlyBig = document.Database.TextStyleTable["S_ONLYBIG"];
            Assert.Equal("txt.shx", onlyBig.FileName);
            Assert.Equal("bigfont.shx", onlyBig.BigFontFileName);

            // AutoCAD 2021 (07-deep-probes.utf8.txt:209): modifying existing S_BIG offers <txt.shx,bigfont.shx>.
            Run(session, "-STYLE", "S_BIG");
            Assert.Equal("Specify font name or font filename (for SHX) <txt.shx,bigfont.shx>:", session.PromptText);

            // AutoCAD 2021 (probe1.utf8.txt:69,96-97): typing txt.shx clears BigFontFileName.
            Run(session, "txt.shx", "0", "1", "0", "N", "N", "N");
            Assert.False(session.IsRunning);
            Assert.Equal("txt.shx", document.Database.TextStyleTable["S_BIG"].FileName);
            Assert.Equal(string.Empty, document.Database.TextStyleTable["S_BIG"].BigFontFileName);

            // AutoCAD 2021 (probe1.utf8.txt:152-157; probe4.utf8.txt:35-36): non-bigfont in second half is refused.
            int before = session.History.Count;
            Run(session, "-STYLE", "S_BIG_BAD", "txt.shx,nosuchbigxyz.shx");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.TextStyleTable.Has("S_BIG_BAD"));
            Assert.Contains(session.History.Skip(before), l =>
                l == "nosuchbigxyz.shx is a normal font, not a bigfont."
            );

            before = session.History.Count;
            Run(session, "-STYLE", "S_BIG_NORM", "txt.shx,txt.shx");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.TextStyleTable.Has("S_BIG_NORM"));
            Assert.Contains(session.History.Skip(before), l => l == "txt.shx is a normal font, not a bigfont.");
        }

        [Fact]
        public void H2b_DashStyle_TrueTypeWithBoldAndItalicNames_WritesFaceFileAndFlagsAndFullFontName()
        {
            string fontsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            Assert.True(
                File.Exists(Path.Combine(fontsFolder, "arialbd.ttf"))
                    && File.Exists(Path.Combine(fontsFolder, "ariali.ttf"))
                    && File.Exists(Path.Combine(fontsFolder, "arialbi.ttf")),
                "Expected Windows Arial Bold/Italic/Bold Italic fonts in " + fontsFolder + "."
            );

            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (03-style-rename-purge.utf8.txt:196,222-224): Arial Bold Italic -> arialbi.ttf, 1071 = 50331682.
            Run(session, "-STYLE", "S_TTF_BI", "Arial Bold Italic", "3.5", "1", "0", "N", "N");
            Assert.False(session.IsRunning);
            DxfTextStyleTableRecord bi = document.Database.TextStyleTable["S_TTF_BI"];
            Assert.Equal("arialbi.ttf", bi.FileName, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("Arial", bi.Font.TypeFace);
            Assert.True(bi.Font.Bold);
            Assert.True(bi.Font.Italic);
            Assert.Contains(
                "1001\nACAD\n1000\nArial\n1071\n50331682\n",
                document.Database.ToText(),
                StringComparison.Ordinal
            );

            // AutoCAD 2021 (probe1.utf8.txt:163-191): Arial Bold -> arialbd.ttf, 1071 = 33554466.
            Run(session, "-STYLE", "S_TTF_B", "Arial Bold", "0", "1", "0", "N", "N");
            Assert.False(session.IsRunning);
            DxfTextStyleTableRecord b = document.Database.TextStyleTable["S_TTF_B"];
            Assert.Equal("arialbd.ttf", b.FileName, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("Arial", b.Font.TypeFace);
            Assert.True(b.Font.Bold);
            Assert.False(b.Font.Italic);

            // AutoCAD 2021 (probe2.utf8.txt:35-63): Arial Italic -> ariali.ttf, 1071 = 16777250.
            Run(session, "-STYLE", "S_TTF_I", "Arial Italic", "0", "1", "0", "N", "N");
            Assert.False(session.IsRunning);
            DxfTextStyleTableRecord it = document.Database.TextStyleTable["S_TTF_I"];
            Assert.Equal("ariali.ttf", it.FileName, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("Arial", it.Font.TypeFace);
            Assert.False(it.Font.Bold);
            Assert.True(it.Font.Italic);

            // AutoCAD 2021 (probe4.utf8.txt:80-108): lowercase "arial bold italic" -> canonical "Arial" Bold Italic.
            Run(session, "-STYLE", "S_CASE", "arial bold italic", "0", "1", "0", "N", "N");
            Assert.False(session.IsRunning);
            DxfTextStyleTableRecord lower = document.Database.TextStyleTable["S_CASE"];
            Assert.Equal("Arial", lower.Font.TypeFace);
            Assert.True(lower.Font.Bold);
            Assert.True(lower.Font.Italic);

            // AutoCAD 2021 (07-deep-probes.utf8.txt:265-266): modifying S_TTF_BI prints Full font name = Arial Bold Italic and offers <Arial>.
            Run(session, "-STYLE", "S_TTF_BI");
            Assert.Equal("Existing style. Full font name = Arial Bold Italic", session.History.Last());
            Assert.Equal("Specify font name or font filename (for SHX) <Arial>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void H2c_DashStyle_AnnotativeMatchOrientation_WritesAndClearsAcadAnnoPoXData()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (03-style-rename-purge.utf8.txt:231-262): Annotative=Y, Match=Y -> AcadAnnotative + AcadAnnoPO (1070 . 1).
            Run(session, "-STYLE", "S_ANNO", "txt.shx", "A", "Y", "Y", "2.5", "1", "0", "N", "N", "N");
            Assert.False(session.IsRunning);
            DxfTextStyleTableRecord anno = document.Database.TextStyleTable["S_ANNO"];
            Assert.Equal(DxfAnnotativeStates.True, anno.Annotative);
            Assert.Equal(DxfPaperOrientationStates.True, anno.PaperOrientation);
            IReadOnlyList<DxfTypedValue> po = anno.GetXDataForApplication("AcadAnnoPO");
            Assert.NotNull(po);
            Assert.Contains(po, g => g.TypeCode == 1070 && g.Value.Trim() == "1");

            // AutoCAD 2021 (07-deep-probes.utf8.txt:305-344): Annotative=Y, Match=N -> AcadAnnotative only, no AcadAnnoPO.
            Run(session, "-STYLE", "S_ANNO_NO", "txt.shx", "A", "Y", "N", "2.5", "1", "0", "N", "N", "N");
            Assert.False(session.IsRunning);
            DxfTextStyleTableRecord annoNo = document.Database.TextStyleTable["S_ANNO_NO"];
            Assert.Equal(DxfAnnotativeStates.True, annoNo.Annotative);
            Assert.Equal(DxfPaperOrientationStates.False, annoNo.PaperOrientation);
            Assert.Null(annoNo.GetXDataForApplication("AcadAnnoPO"));

            // AutoCAD 2021 (probe1.utf8.txt:305-342): modifying S_ANNO defaults Match to <Yes>; answering N removes AcadAnnoPO.
            Run(session, "-STYLE", "S_ANNO", Enter, "A", "Y");
            Assert.Equal("Match text orientation to layout? [Yes/No] <Yes>:", session.PromptText);
            Run(session, "N", Enter, Enter, Enter, Enter, Enter, Enter);
            Assert.False(session.IsRunning);
            anno = document.Database.TextStyleTable["S_ANNO"];
            Assert.Equal(DxfAnnotativeStates.True, anno.Annotative);
            Assert.Equal(DxfPaperOrientationStates.False, anno.PaperOrientation);
            Assert.Null(anno.GetXDataForApplication("AcadAnnoPO"));

            // Setting Match=Y again, then Annotative=N removes AcadAnnoPO.
            Run(session, "-STYLE", "S_ANNO", Enter, "A", "Y", "Y", Enter, Enter, Enter, Enter, Enter, Enter);
            Assert.NotNull(document.Database.TextStyleTable["S_ANNO"].GetXDataForApplication("AcadAnnoPO"));
            Run(session, "-STYLE", "S_ANNO", Enter, "A", "N", Enter, Enter, Enter, Enter, Enter, Enter);
            anno = document.Database.TextStyleTable["S_ANNO"];
            Assert.Equal(DxfAnnotativeStates.False, anno.Annotative);
            Assert.Null(anno.GetXDataForApplication("AcadAnnoPO"));
            AssertReopens(document);
        }

        [Fact]
        public void H2d_DashStyle_NonExistentFont_RefusesAndDoesNotCreateStyle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (03-style-rename-purge.utf8.txt:268-295): unknown bare name -> "Font not available.", no style created.
            int before = session.History.Count;
            Run(session, "-STYLE", "S_BADFONT", "NoSuchFontXYZ123");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.TextStyleTable.Has("S_BADFONT"));
            Assert.Contains(session.History.Skip(before), l => l == "Font not available.");

            // AutoCAD 2021 (07-deep-probes.utf8.txt:280-303): unknown .shx file -> "Font not available.", no style created.
            before = session.History.Count;
            Run(session, "-STYLE", "S_NOSUCHSHX", "nosuchxyz123.shx");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.TextStyleTable.Has("S_NOSUCHSHX"));
            Assert.Contains(session.History.Skip(before), l => l == "Font not available.");

            // AutoCAD 2021 (probe1.utf8.txt:259-265): unknown .ttf file -> "Font file doesn't exist.", no style created.
            before = session.History.Count;
            Run(session, "-STYLE", "S_BADTTF", "nosuchttfxyz.ttf");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.TextStyleTable.Has("S_BADTTF"));
            Assert.Contains(session.History.Skip(before), l => l == "Font file doesn't exist.");

            // AutoCAD 2021 (probe1.utf8.txt:247-253): "Arial Regular" -> "Font not available.", no style created.
            before = session.History.Count;
            Run(session, "-STYLE", "S_ARIAL_REG", "Arial Regular");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.TextStyleTable.Has("S_ARIAL_REG"));
            Assert.Contains(session.History.Skip(before), l => l == "Font not available.");
        }

        [Fact]
        public void M3_DashTextStyleSwitch_KeepsTextsizeWhileGeometryHelperWritesFixedPriorSize()
        {
            // M3 is tracked as a GeometryHelper follow-up: until GeometryHelper writes STYLE group 42 (PriorSize)
            // in step with TEXTSIZE, -TEXT Style keeps TEXTSIZE instead of resetting a new style to 2.5.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "TEXTSIZE", "12");
            Run(session, "-STYLE", "S_A", "txt.shx", "0", "1", "0", "N", "N", "N");
            Run(session, "-STYLE", "Standard", Enter, Enter, Enter, Enter, Enter, Enter, Enter);

            int before = session.History.Count;
            Run(session, "-TEXT", "S", "S_A");
            Assert.Contains(session.History.Skip(before), l => l.Contains("Text height:  12.0000"));
            Run(session, P(0, 0));
            Assert.Equal("Specify height <12.0000>:", session.PromptText);
            Run(session, Enter, "0", "KeepTwelve");
            DxfDBText made = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Near(12.0, made.Height);
            Near(12.0, document.Database.Textsize);
        }

        [Fact]
        public void M4_StyleListing_MatchesAutoCadHeaderColumnOrderTypefaceBigFontGenerationAndCurrentLine()
        {
            string fontsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            Assert.True(
                File.Exists(Path.Combine(fontsFolder, "arialbi.ttf")),
                "Expected Windows Arial Bold Italic font in " + fontsFolder + "."
            );

            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-STYLE", "S_ANNO_EDIT", "txt.shx", "2.5", "1", "0", "N", "N", "N");
            Run(session, "-STYLE", "S_BIG", "txt.shx,bigfont.shx", "0", "1", "0", "N", "N", "N");
            Run(session, "-STYLE", "S_FIX", "romans.shx", "5", "1.5", "15", "Y", "Y", "Y");
            Run(session, "-STYLE", "S_TTF_BI", "Arial Bold Italic", "3.5", "1", "0", "N", "N");

            // AutoCAD 2021 (03-style-rename-purge.utf8.txt:365-406; probe1.utf8.txt:421-444): -STYLE ? *
            int before = session.History.Count;
            Run(session, "-STYLE", "?", "*");
            List<string> dashStyleList = session.History.Skip(before).ToList();
            AssertStyleListing(dashStyleList, "S_TTF_BI");

            // AutoCAD 2021 (probe1.utf8.txt:419-444): -TEXT _S ? *
            before = session.History.Count;
            Run(session, "-TEXT", "S", "?", "*");
            Run(session, Esc);
            List<string> dashTextList = session.History.Skip(before).ToList();
            AssertStyleListing(dashTextList, "S_TTF_BI");

            // -MTEXT _S ? * uses the same unified style listing format.
            before = session.History.Count;
            Run(session, "-MTEXT", P(0, 0), "S", "?", "*");
            Run(session, Esc);
            List<string> dashMTextList = session.History.Skip(before).ToList();
            AssertStyleListing(dashMTextList, "S_TTF_BI");

            // AutoCAD 2021 (probe1.utf8.txt:403-408): -STYLE ? NoSuch*
            before = session.History.Count;
            Run(session, "-STYLE", "?", "NoSuch*");
            List<string> noMatch = session.History.Skip(before).ToList();
            Assert.Contains("Text styles:", noMatch);
            Assert.Contains("  No matching text styles found.", noMatch);
            Assert.Contains("Current text style: \"S_TTF_BI\"", noMatch);
        }

        private static void AssertStyleListing(List<string> lines, string current)
        {
            Assert.Contains("Text styles:", lines);
            string annoLine = "Style name: \"S_ANNO_EDIT\"  Font files: txt.shx";
            string bigLine = "Style name: \"S_BIG\"       Font files: txt.shx,bigfont.shx";
            string fixLine = "Style name: \"S_FIX\"       Font files: romans.shx";
            string ttfLine = "Style name: \"S_TTF_BI\"    Font typeface: Arial Bold Italic";
            string stdLine = "Style name: \"Standard\"    Font files: txt";

            Assert.Contains(annoLine, lines);
            Assert.Contains(bigLine, lines);
            Assert.Contains(fixLine, lines);
            Assert.Contains("   Height: 5.0000  Width factor: 1.5000  Obliquing angle: 15", lines);
            Assert.Contains("   Generation: Backwards Upside-down Vertical", lines);
            Assert.Contains(ttfLine, lines);
            Assert.Contains(stdLine, lines);

            // AutoCAD SORT_STRINGSORT order places underscore names (S_*) before Standard.
            int idxAnno = lines.IndexOf(annoLine);
            int idxBig = lines.IndexOf(bigLine);
            int idxFix = lines.IndexOf(fixLine);
            int idxTtf = lines.IndexOf(ttfLine);
            int idxStd = lines.IndexOf(stdLine);
            Assert.True(idxAnno < idxBig && idxBig < idxFix && idxFix < idxTtf && idxTtf < idxStd);

            Assert.Contains("Current text style: \"" + current + "\"", lines);
            Assert.DoesNotContain("Current text style:  \"" + current + "\"", lines);
        }

        [Fact]
        public void M5_DashPurgeWithVerifyYes_DoesNotPrintDeletingOrDeletedSummary()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-STYLE", "S_TEMP1", "txt.shx", "0", "1", "0", "N", "N", "N");
            Run(session, "-STYLE", "S_TEMP2", "txt.shx", "0", "1", "0", "N", "N", "N");
            Run(session, "-STYLE", "Standard", Enter, Enter, Enter, Enter, Enter, Enter, Enter);

            // AutoCAD 2021 (03-style-rename-purge.utf8.txt:568-576; probe2.utf8.txt:200-205):
            // Verify=Y asks each name and returns straight to Command: without "Deleting ..." or "N ... deleted.".
            int before = session.History.Count;
            Run(session, "-PURGE", "ST", "S_TEMP*", "Y", "Y", "N");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.TextStyleTable.Has("S_TEMP1"));
            Assert.True(document.Database.TextStyleTable.Has("S_TEMP2"));

            List<string> verifyOutput = session.History.Skip(before).ToList();
            Assert.DoesNotContain(verifyOutput, l => l.Contains("Deleting text style"));
            Assert.DoesNotContain(verifyOutput, l => l.Contains("text style deleted."));
            Assert.DoesNotContain(verifyOutput, l => l.Contains("No unreferenced text styles found."));

            // AutoCAD 2021 (probe2.utf8.txt:209-213): Verify=Y with nothing matching prints "No unreferenced text styles found.".
            before = session.History.Count;
            Run(session, "-PURGE", "ST", "NoSuch*", "Y");
            Assert.False(session.IsRunning);
            Assert.Contains("No unreferenced text styles found.", session.History.Skip(before));

            // AutoCAD 2021 (03-style-rename-purge.utf8.txt:505-512): Verify=N still prints Deleting and summary count.
            before = session.History.Count;
            Run(session, "-PURGE", "ST", "S_TEMP*", "N");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.TextStyleTable.Has("S_TEMP2"));
            List<string> noVerifyOutput = session.History.Skip(before).ToList();
            Assert.Contains("Deleting text style \"S_TEMP2\".", noVerifyOutput);
            Assert.Contains("1 text style deleted.", noVerifyOutput);
        }

        [Fact]
        public void L1_TextEditInvalidSelection_SingleModeSaysLastModeAndMultipleSaysLastUndo()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (04-edit-scale-justify-txt2mtxt.utf8.txt:117-118; probe2.utf8.txt:445-460):
            // Single mode invalid selection prints "*Invalid selection*" and "Expects a point or Last/Mode]:".
            Run(session, "TEXTEDIT", "M", "S");
            int before = session.History.Count;
            Run(session, "abc");
            List<string> singleOut = session.History.Skip(before).ToList();
            Assert.Contains("*Invalid selection*", singleOut);
            Assert.Contains("Expects a point or Last/Mode]:", singleOut);

            // AutoCAD 2021 (04b-scale-justify-txt2mtxt.utf8.txt:192-193; probe2.utf8.txt:461-472):
            // Multiple mode invalid selection prints "*Invalid selection*" and "Expects a point or Last/Undo".
            Run(session, "M", "M");
            before = session.History.Count;
            Run(session, "abc");
            List<string> multiOut = session.History.Skip(before).ToList();
            Assert.Contains("*Invalid selection*", multiOut);
            Assert.Contains("Expects a point or Last/Undo", multiOut);

            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        private static CadDocument HeaderlessStandardDrawing()
        {
            const string dxf =
                "0\nSECTION\n2\nTABLES\n"
                + "0\nTABLE\n2\nLTYPE\n70\n1\n0\nLTYPE\n2\nCONTINUOUS\n70\n0\n3\nSolid line\n72\n65\n73\n0\n40\n0\n0\nENDTAB\n"
                + "0\nTABLE\n2\nLAYER\n70\n1\n0\nLAYER\n2\n0\n70\n0\n62\n7\n6\nCONTINUOUS\n0\nENDTAB\n"
                + "0\nTABLE\n2\nSTYLE\n70\n1\n0\nSTYLE\n2\nSTANDARD\n70\n0\n40\n0\n41\n1\n50\n0\n71\n0\n42\n2.5\n3\ntxt\n4\n\n0\nENDTAB\n"
                + "0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n";
            return CadDocument.From(DxfDatabase.Parse(dxf), "headerless.dxf");
        }

        [Fact]
        public void StyleCommand_HeaderlessStandard_SkipsTextstyleSetterWhenAlreadyCurrent()
        {
            CadDocument document = HeaderlessStandardDrawing();
            string before = document.Database.ToText();

            CadCommandSession session = Session(document);
            Run(session, "STYLE", Enter, Enter, Enter, Enter, Enter, Enter, Enter, Enter);

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            UndoSteps.AssertNoEdit(document);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void DashStyleCommand_HeaderlessStandard_SkipsTextstyleSetterWhenAlreadyCurrent()
        {
            CadDocument document = HeaderlessStandardDrawing();
            string before = document.Database.ToText();

            CadCommandSession session = Session(document);
            Run(session, "-STYLE", "STANDARD", Enter, Enter, Enter, Enter, Enter, Enter, Enter);

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            UndoSteps.AssertNoEdit(document);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void TextStyleVariableAndTextStyleOption_HeaderlessStandard_SkipTextstyleSetterWhenAlreadyCurrent()
        {
            CadDocument varDoc = HeaderlessStandardDrawing();
            string varBefore = varDoc.Database.ToText();
            CadCommandSession varSession = Session(varDoc);
            Run(varSession, "SETVAR", "TEXTSTYLE", "STANDARD");

            Assert.False(varSession.IsRunning);
            Assert.DoesNotContain(varSession.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            UndoSteps.AssertNoEdit(varDoc);
            Assert.Equal(varBefore, varDoc.Database.ToText());

            CadDocument textDoc = HeaderlessStandardDrawing();
            string textBefore = textDoc.Database.ToText();
            CadCommandSession textSession = Session(textDoc);
            Run(textSession, "TEXT", "S", "STANDARD", Esc);

            Assert.False(textSession.IsRunning);
            Assert.DoesNotContain(textSession.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            UndoSteps.AssertNoEdit(textDoc);
            Assert.Equal(textBefore, textDoc.Database.ToText());
        }

        [Fact]
        public void CadTemplate_CreateImperial_KeepsStandardPriorSizeInStepWithTextsize_AndSkipsCurrentSetter()
        {
            DxfDatabase database = CadTemplate.CreateImperial();
            Assert.Equal(0.2, database.Textsize, 6);
            Assert.Equal(0.2, database.TextStyleTable["Standard"].PriorSize, 6);

            CadDocument document = CadDocument.From(database, "imperial.dxf");
            string before = document.Database.ToText();
            CadEditResult same = CadTextStyleEditor.SetCurrent(document, "Standard");
            Assert.True(same.Succeeded);
            Assert.Empty(same.Records);
            Assert.False(document.CanUndo);
            Assert.Equal(before, document.Database.ToText());

            // Switching to Annotative and back to Standard keeps TEXTSIZE at 0.2 rather than jumping to 2.5.
            database.Textstyle = "Annotative";
            Assert.Equal(0.2, database.Textsize, 6);
            database.Textstyle = "Standard";
            Assert.Equal(0.2, database.Textsize, 6);
        }

        [Fact]
        public void TextStyleVariable_DanglingHeaderStyle_RewritesToStandard()
        {
            const string dxf =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1027\n9\n$TEXTSTYLE\n7\nFOO\n0\nENDSEC\n"
                + "0\nSECTION\n2\nTABLES\n"
                + "0\nTABLE\n2\nLTYPE\n70\n1\n0\nLTYPE\n2\nContinuous\n70\n0\n3\nSolid line\n72\n65\n73\n0\n40\n0\n0\nENDTAB\n"
                + "0\nTABLE\n2\nLAYER\n70\n1\n0\nLAYER\n2\n0\n70\n0\n62\n7\n6\nContinuous\n0\nENDTAB\n"
                + "0\nTABLE\n2\nSTYLE\n70\n1\n0\nSTYLE\n2\nStandard\n70\n0\n40\n0\n41\n1\n50\n0\n71\n0\n42\n2.5\n3\ntxt\n4\n\n0\nENDTAB\n"
                + "0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n";

            CadDocument varDoc = CadDocument.From(DxfDatabase.Parse(dxf), "dangling.dxf");
            Assert.Equal("FOO", varDoc.Database.Textstyle);
            Assert.Equal("Standard", CadTextStyleEditor.Current(varDoc.Database));

            CadCommandSession varSession = Session(varDoc);
            Run(varSession, "SETVAR", "TEXTSTYLE", "Standard");

            Assert.False(varSession.IsRunning);
            Assert.DoesNotContain(varSession.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.True(varDoc.CanUndo);
            Assert.Equal("Standard", varDoc.Database.Textstyle);
            varDoc.Undo();
            Assert.Equal("FOO", varDoc.Database.Textstyle);

            // TEXT Style also repairs the dangling header through SetTextStyleTyped.
            CadDocument textDoc = CadDocument.From(DxfDatabase.Parse(dxf), "dangling-text.dxf");
            CadCommandSession textSession = Session(textDoc);
            Run(textSession, "TEXT", "S", "Standard", Esc);
            Assert.True(textDoc.CanUndo);
            Assert.Equal("Standard", textDoc.Database.Textstyle);
        }
    }
}
