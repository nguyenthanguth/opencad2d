using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit13 code faults, each verified against AutoCAD 2021 (accoreconsole): ARRAYEDIT polar
    /// EXpression, -PDFATTACH page prompt, VPMAX/VPMIN preserving already-off viewports, PICKFIRST re-prompting when all
    /// filtered out in TEXTALIGN/MLEADERALIGN/XCLIP, clipping prompts of XCLIP/PDFCLIP/IMAGECLIP, -PARAMETERS ? column
    /// width and TEXTALIGN Pick first point without colon, AutoLISP angtos/angtof reading ANGBASE/ANGDIR, CMDACTIVE bit 4
    /// in scripts, and CadVariableDescriptions for OSNAPZ/SPLINETYPE/SPLINESEGS/CMDACTIVE.
    /// </summary>
    public sealed class Audit13CodeFaultsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "a13code-" + Guid.NewGuid().ToString("N")
        );

        public Audit13CodeFaultsTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        private string SamplePdf(string name = "sample.pdf")
        {
            var file = new PdfTestFile();
            int pages = file.Reserve();
            int one = file.AddStream(string.Empty, "1 0 0 rg 20 20 100 50 re f");
            int a = file.Add(
                "<< /Type /Page /Parent " + pages + " 0 R /MediaBox [0 0 200 100] /Contents " + one + " 0 R >>"
            );
            file.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + a + " 0 R] >>");
            int root = file.Add("<< /Type /Catalog /Pages " + pages + " 0 R >>");
            string path = Path.Combine(_folder, name);
            File.WriteAllBytes(path, file.Build(root));
            return path;
        }

        private string SamplePng(string name = "sample.png")
        {
            string path = Path.Combine(_folder, name);

            using (var bitmap = new SKBitmap(new SKImageInfo(8, 8, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                bitmap.Erase(SKColors.Blue);

                using (SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
                {
                    File.WriteAllBytes(path, data.ToArray());
                }
            }

            return path;
        }

        // Finding 1: ARRAYEDIT polar Angle between / Fill angle must handle [EXpression].
        [Fact]
        public void ArrayEdit_Polar_AngleBetweenAndFillAngle_HandleExpression()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(0, 0), "5");
            string circle = Assert.Single(All<DxfCircle>(document.ModelSpace)).Handle;
            Run(session, "ARRAYPOLAR", new[] { circle }, Enter, P(20, 0), "eXit");
            string arrayHandle = Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Handle;

            // AutoCAD 2021 (p1.utf8.txt:49-58, probe2.out, rev-a13code-acad/neg.out, probe_r2_array.out):
            // Angle between refuses typed 0 / -20 ("Value must be positive and nonzero.") and EX 0 / -30
            // ("The parameter cannot be set to 0 or negative value.  Enter a positive number or expression.").
            Run(session, "ARRAYEDIT", new[] { arrayHandle }, "Angle between");
            Assert.Equal("Specify angle between items or [EXpression] <60>:", session.PromptText);

            Run(session, "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify angle between items or [EXpression] <60>:", session.PromptText);

            Run(session, "-20");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Specify angle between items or [EXpression] <60>:", session.PromptText);

            Run(session, "EXpression");
            Assert.Equal("Enter expression<60>:", session.PromptText);

            Run(session, "0");
            Assert.Equal(
                "The parameter cannot be set to 0 or negative value.  Enter a positive number or expression.",
                session.History.Last()
            );
            Assert.Equal("Enter expression<60>:", session.PromptText);

            Run(session, "-30");
            Assert.Equal(
                "The parameter cannot be set to 0 or negative value.  Enter a positive number or expression.",
                session.History.Last()
            );
            Assert.Equal("Enter expression<60>:", session.PromptText);

            Run(session, "30+15");

            CadArrays.Record recordAfterBetween = CadArrays.Find(
                document.Database,
                Entity<DxfBlockReference>(document, arrayHandle)
            );
            CadAssocArray afterBetween = CadArrays.ReadArray(document, recordAfterBetween, out _);
            Assert.NotNull(afterBetween);
            Assert.Equal(45.0 * Math.PI / 180.0, afterBetween.Between, 9);
            Assert.False(afterBetween.Clockwise);
            Assert.Equal(225.0 * Math.PI / 180.0, afterBetween.Fill, 9);

            // Fill angle refuses typed 0, takes typed -180 as clockwise, and normalizes EXpression -180 modulo 360
            // into (0, 360] while remembering the entered expression (AutoCAD 2021 a9hat probe_r2_polar).
            Run(session, "Fill angle", "0");
            Assert.Equal(
                "The parameter cannot be set to 0.  Enter a non-zero number or expression.",
                session.History.Last()
            );
            Assert.Equal("Specify the angle to fill (+=ccw, -=cw) or [EXpression] <225>:", session.PromptText);

            Run(session, "-180");

            CadArrays.Record recordAfterTypedNegFill = CadArrays.Find(
                document.Database,
                Entity<DxfBlockReference>(document, arrayHandle)
            );
            CadAssocArray afterTypedNegFill = CadArrays.ReadArray(document, recordAfterTypedNegFill, out _);
            Assert.NotNull(afterTypedNegFill);
            Assert.True(afterTypedNegFill.Clockwise);
            Assert.Equal(180.0 * Math.PI / 180.0, afterTypedNegFill.Fill, 9);
            Assert.Equal(36.0 * Math.PI / 180.0, afterTypedNegFill.Between, 9);

            Run(session, "Fill angle", "EXpression");
            Assert.Equal("Enter expression<180>:", session.PromptText);
            Run(session, "-180");

            CadArrays.Record recordAfterExNegFill = CadArrays.Find(
                document.Database,
                Entity<DxfBlockReference>(document, arrayHandle)
            );
            CadAssocArray afterExNegFill = CadArrays.ReadArray(document, recordAfterExNegFill, out _);
            Assert.NotNull(afterExNegFill);
            Assert.False(afterExNegFill.Clockwise);
            Assert.Equal(180.0 * Math.PI / 180.0, afterExNegFill.Fill, 9);
            Assert.Equal(36.0 * Math.PI / 180.0, afterExNegFill.Between, 9);

            Run(session, "Fill angle", "EXpression");
            Assert.Equal("Enter expression<-180>:", session.PromptText);
            Run(session, "180+90", "eXit");

            CadArrays.Record recordAfterFill = CadArrays.Find(
                document.Database,
                Entity<DxfBlockReference>(document, arrayHandle)
            );
            CadAssocArray afterFill = CadArrays.ReadArray(document, recordAfterFill, out _);
            Assert.NotNull(afterFill);
            Assert.False(afterFill.Clockwise);
            Assert.Equal(270.0 * Math.PI / 180.0, afterFill.Fill, 9);
            Assert.Equal(54.0 * Math.PI / 180.0, afterFill.Between, 9);
            Assert.False(session.IsRunning);

            // ARRAYPOLAR create Angle between follows the same AutoCAD 2021 rules (probe_r2_array.out).
            CadDocument createDoc = Blank();
            CadCommandSession createSession = Session(createDoc);
            Run(createSession, "CIRCLE", P(0, 0), "5");
            string createCircle = Assert.Single(All<DxfCircle>(createDoc.ModelSpace)).Handle;
            Run(createSession, "ARRAYPOLAR", new[] { createCircle }, Enter, P(20, 0), "Angle between", "-20");
            Assert.Equal("Value must be positive and nonzero.", createSession.History.Last());
            Assert.Equal("Specify angle between items or [EXpression] <60>:", createSession.PromptText);
            Run(createSession, "EXpression", "0");
            Assert.Equal(
                "The parameter cannot be set to 0 or negative value.  Enter a positive number or expression.",
                createSession.History.Last()
            );
            Run(createSession, "-30");
            Assert.Equal(
                "The parameter cannot be set to 0 or negative value.  Enter a positive number or expression.",
                createSession.History.Last()
            );
            Run(createSession, "30", "eXit");
            Assert.False(createSession.IsRunning);
        }

        // Round 3 decisions 1-3: small angles (0.5 deg) accepted for typed and EXpression inputs in both
        // ARRAYPOLAR create and ARRAYEDIT polar, and Fill angle > EXpression 0 keeps fill silently and returns
        // to the option prompt (AutoCAD 2021 rev2-a13code-acad/small.out, probe_r2_array.out).
        [Fact]
        public void ArrayPolarAndEdit_SmallAnglesAndFillExpressionZero_MatchAutoCad()
        {
            // ARRAYPOLAR create: Angle between 0.5, Fill angle 0.5, Fill angle > EXpression 0.
            CadDocument createDoc = Blank();
            CadCommandSession createSession = Session(createDoc);
            Run(createSession, "CIRCLE", P(0, 0), "5");
            string createCircle = Assert.Single(All<DxfCircle>(createDoc.ModelSpace)).Handle;

            Run(createSession, "ARRAYPOLAR", new[] { createCircle }, Enter, P(20, 0), "Angle between", "0.5");
            Assert.StartsWith("Select grip to edit array", createSession.PromptText, StringComparison.Ordinal);

            // Next Angle between offers <0.5>, Enter keeps 0.5.
            Run(createSession, "Angle between");
            Assert.Equal("Specify angle between items or [EXpression] <0.5>:", createSession.PromptText);
            Run(createSession, Enter, "Fill angle", "0.5");
            Assert.StartsWith("Select grip to edit array", createSession.PromptText, StringComparison.Ordinal);

            int beforeCreateZeroEx = createSession.History.Count;
            Run(createSession, "Fill angle", "EXpression", "0");
            Assert.StartsWith("Select grip to edit array", createSession.PromptText, StringComparison.Ordinal);
            Assert.DoesNotContain(createSession.History.Skip(beforeCreateZeroEx), line =>
                line.IndexOf("cannot be set to 0", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Run(createSession, "eXit");
            Assert.False(createSession.IsRunning);

            DxfBlockReference createdInsert = Assert.Single(All<DxfBlockReference>(createDoc.ModelSpace));
            CadAssocArray createdArray = CadArrays.ReadArray(
                createDoc,
                CadArrays.Find(createDoc.Database, createdInsert),
                out _
            );
            Assert.NotNull(createdArray);
            Assert.Equal(0.5 * Math.PI / 180.0, createdArray.Fill, 9);

            // ARRAYEDIT polar: EXpression 0.5 -> eXit keeps Between = 0.5 deg; typed 0.5 for Angle between & Fill;
            // Fill angle > EXpression 0 keeps fill silently and returns to the option prompt.
            CadDocument editDoc = Blank();
            CadCommandSession editSession = Session(editDoc);
            Run(editSession, "CIRCLE", P(0, 0), "5");
            string editCircle = Assert.Single(All<DxfCircle>(editDoc.ModelSpace)).Handle;
            Run(editSession, "ARRAYPOLAR", new[] { editCircle }, Enter, P(20, 0), "eXit");
            string arrayHandle = Assert.Single(All<DxfBlockReference>(editDoc.ModelSpace)).Handle;

            Run(editSession, "ARRAYEDIT", new[] { arrayHandle }, "Angle between", "EXpression", "0.5", "eXit");
            Assert.False(editSession.IsRunning);
            CadAssocArray afterExSmall = CadArrays.ReadArray(
                editDoc,
                CadArrays.Find(editDoc.Database, Entity<DxfBlockReference>(editDoc, arrayHandle)),
                out _
            );
            Assert.NotNull(afterExSmall);
            Assert.Equal(0.5 * Math.PI / 180.0, afterExSmall.Between, 9);

            Run(editSession, "ARRAYEDIT", new[] { arrayHandle }, "Angle between", "0.5");
            Assert.StartsWith("Enter an option", editSession.PromptText, StringComparison.Ordinal);
            Run(editSession, "Fill angle", "0.5");
            Assert.StartsWith("Enter an option", editSession.PromptText, StringComparison.Ordinal);

            int beforeEditZeroEx = editSession.History.Count;
            Run(editSession, "Fill angle", "EXpression", "0");
            Assert.StartsWith("Enter an option", editSession.PromptText, StringComparison.Ordinal);
            Assert.DoesNotContain(editSession.History.Skip(beforeEditZeroEx), line =>
                line.IndexOf("cannot be set to 0", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Run(editSession, "eXit");
            Assert.False(editSession.IsRunning);

            CadAssocArray afterEditSmall = CadArrays.ReadArray(
                editDoc,
                CadArrays.Find(editDoc.Database, Entity<DxfBlockReference>(editDoc, arrayHandle)),
                out _
            );
            Assert.NotNull(afterEditSmall);
            Assert.Equal(0.5 * Math.PI / 180.0, afterEditSmall.Fill, 9);
        }

        // Finding 2: -PDFATTACH page prompt must not double "or".
        [Fact]
        public void PdfAttachTyped_PromptsPageNumberWithSingleOr()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            string pdf = SamplePdf();

            Run(session, "-PDFATTACH", pdf);

            Assert.Equal("Enter page number or [?] <1>:", session.PromptText);
            Run(session, Esc);
        }

        // Finding 3: VPMAX/VPMIN (and MinimizedForOutput) must keep viewports that were already off as off.
        [Fact]
        public void VpmaxAndVpmin_KeepAlreadyOffViewportOff()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 90));
            Run(session, "MV", P(130, 10), P(230, 90));
            Run(session, "MV", P(250, 10), P(350, 90));

            DxfViewport[] vps = All<DxfViewport>(document.CurrentSpace).Where(v => v.Number > 1).ToArray();
            Assert.Equal(3, vps.Length);
            string keptMax = vps[0].Handle;
            string wasOn = vps[1].Handle;
            string wasOff = vps[2].Handle;

            var view = new CadView(1000, 600);
            view.ZoomTo(new DisplayBox(0, 0, 400, 240), 0.0);
            session.View = view;

            // Turn the third viewport off before VPMAX (AutoCAD 2021 p3.utf8.txt:62-99).
            Assert.True(CadPropertyEditor.Set(document, new[] { wasOff }, "On", "No").Succeeded);
            Assert.False(Entity<DxfViewport>(document, wasOff).On);
            Assert.True(Entity<DxfViewport>(document, wasOn).On);

            Run(session, "VPMAX", (object)new[] { keptMax });
            Assert.False(Entity<DxfViewport>(document, wasOn).On);
            Assert.False(Entity<DxfViewport>(document, wasOff).On);

            // MinimizedForOutput (plot/save while maximized) must also keep wasOff off.
            using (document.MinimizedForOutput())
            {
                Assert.True(Entity<DxfViewport>(document, wasOn).On);
                Assert.False(Entity<DxfViewport>(document, wasOff).On);
            }

            Run(session, "VPMIN");
            Assert.True(Entity<DxfViewport>(document, wasOn).On);
            Assert.False(Entity<DxfViewport>(document, wasOff).On);
        }

        // Finding 4: TEXTALIGN, MLEADERALIGN, XCLIP must ask again when PICKFIRST is all filtered out.
        [Fact]
        public void TextAlign_MLeaderAlign_And_XClip_AskAgainWhenPickfirstIsAllFilteredOut()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;

            // TEXTALIGN: AutoCAD 2021 (p2.utf8.txt:140-147) writes 1 found, 1 was filtered out, then asks again.
            document.Selection.Set(new[] { line });
            Run(session, "TEXTALIGN");
            Assert.True(session.IsRunning);
            Assert.Equal("Select text objects to align [alIgnment/Options]:", session.PromptText);
            Assert.Contains("1 found", session.History);
            Assert.Contains("1 was filtered out.", session.History);
            Run(session, Esc);

            // MLEADERALIGN: AutoCAD 2021 (p2.utf8.txt:156-161) writes 1 found, 1 was filtered out, then asks again.
            document.Selection.Set(new[] { line });
            Run(session, "MLEADERALIGN");
            Assert.True(session.IsRunning);
            Assert.Equal("Select multileaders:", session.PromptText);
            Run(session, Esc);

            // XCLIP: AutoCAD 2021 (p2.utf8.txt:184-190) writes 1 found, 1 was ineligible for clipping., then asks again;
            // Enter at the re-prompt writes None found. and ends.
            document.Selection.Set(new[] { line });
            Run(session, "XCLIP");
            Assert.True(session.IsRunning);
            Assert.Equal("Select objects:", session.PromptText);
            Assert.Contains("1 was ineligible for clipping.", session.History);
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("None found.", session.History.Last());
        }

        // Finding 5: XCLIP default <New>, and XCLIP/PDFCLIP/IMAGECLIP boundary prompt with colon + newline before [.
        [Fact]
        public void XClip_PdfClip_And_ImageClip_ShowAutoCadClippingPrompts()
        {
            const string expectedBoundary =
                "Specify clipping boundary or select invert option:\n[Select polyline/Polygonal/Rectangular/Invert clip] <Rectangular>:";

            // XCLIP
            CadDocument xdoc = Blank();
            CadCommandSession xsession = Session(xdoc);
            Run(xsession, "LINE", P(0, 0), P(10, 0), Enter);
            string line = Assert.Single(All<DxfLine>(xdoc.ModelSpace)).Handle;
            Run(xsession, "-BLOCK", "B1", P(0, 0), new[] { line }, Enter);
            Run(xsession, "-INSERT", "B1", P(0, 0), "1", "1", "0");
            string blockRef = Assert.Single(All<DxfBlockReference>(xdoc.ModelSpace)).Handle;

            Run(xsession, "XCLIP", new[] { blockRef }, Enter);
            Assert.Equal(
                "Enter clipping option\n[ON/OFF/Clipdepth/Delete/generate Polyline/New boundary] <New>:",
                xsession.PromptText
            );
            Run(xsession, Enter);
            Assert.Equal(expectedBoundary, xsession.PromptText);
            Run(xsession, Esc);

            // PDFCLIP
            CadDocument pdoc = Blank();
            CadCommandSession psession = Session(pdoc);
            string pdf = SamplePdf();
            Run(psession, "-PDFATTACH", pdf, "1", P(0, 0), "25.4", "0");
            string underlay = Assert.Single(All<DxfPdfUnderlay>(pdoc.ModelSpace)).Handle;

            Run(psession, "PDFCLIP", new[] { underlay }, "New");
            Assert.Equal(expectedBoundary, psession.PromptText);
            Run(psession, Esc);

            // IMAGECLIP
            CadDocument idoc = Blank();
            CadCommandSession isession = Session(idoc);
            string png = SamplePng();
            Run(isession, "-IMAGE", "Attach", png, P(0, 0), "10", "0");
            string image = Assert.Single(All<DxfRasterImage>(idoc.ModelSpace)).Handle;

            Run(isession, "IMAGECLIP", new[] { image }, "New");
            Assert.Equal(expectedBoundary, isession.PromptText);
            Run(isession, Esc);
        }

        // Finding 6: -PARAMETERS ? name column 13 wide; TEXTALIGN Pick first point has no colon.
        [Fact]
        public void ParametersList_PadsNameColumnTo13_AndTextAlignPickFirstPointHasNoColon()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-PARAMETERS", "New", "d1", "10");
            Run(session, "-PARAMETERS", "?");
            Assert.Contains(
                "Parameter: d1           Expression: 10                    Value: 10.0000",
                session.History
            );

            Run(session, "-TEXT", P(0, 0), "2.5", "0", "HELLO");
            string text = Assert.Single(All<DxfDBText>(document.ModelSpace)).Handle;
            Run(session, "TEXTALIGN", new[] { text }, Enter, "Point");
            Assert.Equal("Pick first point", session.PromptText);
            Run(session, Esc);
        }

        // Finding 7: AutoLISP angtos/angtof read drawing ANGBASE and ANGDIR (AutoCAD 2021 probe.out:64-77).
        [Fact]
        public void LispAngtosAndAngtof_ReadDrawingAngbaseAndAngdir()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "(setvar \"ANGBASE\" (/ pi 2))");
            Run(session, "(setvar \"ANGDIR\" 1)");

            Assert.Equal("\"90\"", session.Lisp.Run("(angtos 0.0 0 0)").Output);
            Assert.Equal("1.5708", session.Lisp.Run("(angtof \"0\" 0)").Output);
            Assert.Equal("\"0\"", session.Lisp.Run("(angtos (/ pi 2) 0 0)").Output);
            Assert.Equal("0.0", session.Lisp.Run("(angtof \"90\" 0)").Output);
        }

        // Finding 8: CMDACTIVE sets bit 4 while a script runs (4 at Command prompt, 5 with a command running).
        [Fact]
        public void CmdActive_SetsBit4WhileScriptRuns_And5WithACommandRunning()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            string scriptPath = Path.Combine(_folder, "cmdactive.scr");
            File.WriteAllText(
                scriptPath,
                "(setq a (getvar \"CMDACTIVE\"))\nLINE\n0,0\n(setq b (getvar \"CMDACTIVE\"))\n10,0\n\n"
            );

            Run(session, "SCRIPT", scriptPath);

            Assert.Equal("4", session.Lisp.Run("a").Output);
            Assert.Equal("5", session.Lisp.Run("b").Output);
            Assert.Equal("0", session.Lisp.Run("(getvar \"CMDACTIVE\")").Output);
            Assert.Contains("4 a script", CadVariableDescriptions.Of("CMDACTIVE"), StringComparison.Ordinal);
        }

        // Finding 10: CadVariableDescriptions for OSNAPZ, SPLINETYPE and SPLINESEGS must not say "not acted on".
        [Theory]
        [InlineData("OSNAPZ")]
        [InlineData("SPLINETYPE")]
        [InlineData("SPLINESEGS")]
        public void VariableDescriptions_ForActedOnVariables_DoNotSayNotActedOn(string name)
        {
            string description = CadVariableDescriptions.Of(name);
            Assert.False(string.IsNullOrWhiteSpace(description));
            Assert.DoesNotContain("does not act on it", description, StringComparison.OrdinalIgnoreCase);
        }
    }
}
