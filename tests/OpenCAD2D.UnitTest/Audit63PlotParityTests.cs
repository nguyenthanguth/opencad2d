using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for -PLOT and -PAGESETUP (audit63 rows 3, 4, 5, 6, 7, 9, 10, 11, 12, 15):
    /// paper-unit switches keeping the scale ratio, PlotSettingsName group 1 updates, single-number/fraction/architectural
    /// scales and 14 imperial standard scales, Model Visual styles and Quality/custom DPI prompts, plot style '.' clearing
    /// PlotPlotStyles (bit 32), file names with spaces and relative paths, computed Fit scale and Center offset in DXF,
    /// Windows printer Write to file and &lt;None&gt; device default, none_device paper list and margins, and prompt wording/order.
    /// </summary>
    public class Audit63PlotParityTests
    {
        private static CadDocument PlanWithPdf(DxfMeasurementValue measurement = DxfMeasurementValue.Metric)
        {
            CadDocument document = PlotTests.Plan();
            document.Database.Measurement = measurement;

            foreach (DxfLayout layout in document.Database.Layouts)
            {
                layout.PlotConfigurationName = CadPlotSettings.PdfDevice;
            }

            return document;
        }

        // Row 3: Switching Millimeters <-> Inches preserves the paper-unit scale default instead of scaling by 25.4x.
        [Fact]
        public void Row3_SwitchingPaperUnits_PreservesScaleDefaultAndSavedRatio()
        {
            CadDocument document = PlanWithPdf();
            CadSpace layout1 = document.Spaces.First(s => !s.IsModel);
            DxfLayout dxfLayout = layout1.Layout;
            CadCommandSession session = Session(document);

            // Save Layout1 with Millimeters, 1=2, offset 5,10.
            Run(
                session,
                "-PLOT",
                "Y",
                layout1.Name,
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "L",
                "1=2",
                "5,10",
                "Y",
                "monochrome.ctb",
                "Y",
                "N",
                "N",
                "N",
                "out1.pdf",
                "Y",
                "N"
            );
            Assert.False(session.IsRunning);
            Assert.Equal(DxfPlotPaperUnit.Millimeters, dxfLayout.PlotPaperUnits);
            Assert.Equal(1.0, dxfLayout.CustomPrintScale.Numerator, 6);
            Assert.Equal(2.0, dxfLayout.CustomPrintScale.Denominator, 6);

            // Switch to Inches and press Enter at scale: default must be <1:2> (not <0.0394=2>) and saved ratio stays 1:2.
            Run(
                session,
                "-PLOT",
                "Y",
                layout1.Name,
                CadPlotSettings.PdfDevice,
                "ANSI A (11.00 x 8.50 Inches)",
                "I",
                "L",
                "N",
                "E"
            );
            Assert.Equal("Enter plot scale (Plotted Inches=Drawing Units) or [Fit] <1:2>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter plot offset (x,y) or [Center] <0.20,0.39>:", session.PromptText);
            Run(session, "0,0", "Y", "monochrome.ctb", "Y", "N", "N", "N", "out2.pdf", "Y", "N");
            Assert.False(session.IsRunning);
            Assert.Equal(DxfPlotPaperUnit.Inches, dxfLayout.PlotPaperUnits);
            Assert.Equal(1.0, dxfLayout.CustomPrintScale.Numerator, 6);
            Assert.Equal(2.0, dxfLayout.CustomPrintScale.Denominator, 6);
            Assert.Equal(DxfStdScaleType.StdScale1To2, dxfLayout.StdScaleType);

            // Switch back from Inches (custom 1=3) to Millimeters: default must be <1=3> (not <25.4=3>).
            Run(
                session,
                "-PLOT",
                "Y",
                layout1.Name,
                CadPlotSettings.PdfDevice,
                "ANSI A (11.00 x 8.50 Inches)",
                "I",
                "L",
                "N",
                "E",
                "1=3",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "N",
                "N",
                "N",
                "out3.pdf",
                "Y",
                "N"
            );
            Run(
                session,
                "-PLOT",
                "Y",
                layout1.Name,
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E"
            );
            Assert.Equal("Enter plot scale (Plotted Millimeters=Drawing Units) or [Fit] <1=3>:", session.PromptText);
            Run(session, Enter, "0,0", "Y", "monochrome.ctb", "Y", "N", "N", "N", "out4.pdf", "Y", "N");
            Assert.Equal(1.0, dxfLayout.CustomPrintScale.Numerator, 6);
            Assert.Equal(3.0, dxfLayout.CustomPrintScale.Denominator, 6);
        }

        // Row 4: -PLOT Detailed=N saves PlotSettingsName (group 1); -PAGESETUP and -PLOT Detailed=Y / empty setup clear group 1.
        [Fact]
        public void Row4_PlotSettingsNameGroup1_WrittenByNamedDashPlot_ClearedByDashPageSetupAndDetailedDashPlot()
        {
            CadDocument document = PlanWithPdf();
            CadSpace layout1 = document.Spaces.First(s => !s.IsModel);
            DxfLayout dxfLayout = layout1.Layout;
            var setup = new CadPlotSettings
            {
                Paper = CadPaper.Standard.First(p => p.CanonicalName == "ISO_A4_(297.00_x_210.00_MM)"),
                Area = CadPlotArea.Extents,
                FitToPaper = true,
            };
            Assert.True(setup.SaveAsPageSetup(document, "ISO A4 - Scale to Fit", false).Succeeded);

            CadCommandSession session = Session(document);
            Run(
                session,
                "-PLOT",
                "N",
                layout1.Name,
                "iso a4 - scale to fit",
                CadPlotSettings.PdfDevice,
                "p1.pdf",
                "Y",
                "N"
            );
            Assert.False(session.IsRunning);
            Assert.Equal("ISO A4 - Scale to Fit", dxfLayout.PlotSettingsName);

            // -PLOT Detailed=N with empty page setup name and Save=Y clears group 1 back to empty.
            Run(session, "-PLOT", "N", layout1.Name, Enter, CadPlotSettings.PdfDevice, "p1b.pdf", "Y", "N");
            Assert.False(session.IsRunning);
            Assert.Equal(string.Empty, dxfLayout.PlotSettingsName);

            // Re-apply via named -PLOT Detailed=N, then -PAGESETUP clears group 1 back to empty.
            Run(
                session,
                "-PLOT",
                "N",
                layout1.Name,
                "ISO A4 - Scale to Fit",
                CadPlotSettings.PdfDevice,
                "p1c.pdf",
                "Y",
                "N"
            );
            Assert.Equal("ISO A4 - Scale to Fit", dxfLayout.PlotSettingsName);

            // -PAGESETUP clears group 1 back to empty.
            document.CurrentSpace = layout1;
            Run(session, "-PAGESETUP", CadPlotSettings.PdfDevice, "ISO A3 (420.00 x 297.00 MM)");

            for (int i = 0; i < 30 && session.IsRunning; i++)
            {
                Run(session, Enter);
            }

            Assert.False(session.IsRunning);
            Assert.Equal(string.Empty, dxfLayout.PlotSettingsName);

            // Re-apply via SetCurrentPageSetup, then -PLOT Detailed=Y + Save=Y clears group 1.
            Assert.True(CadPlotSettings.SetCurrentPageSetup(document, layout1, "ISO A4 - Scale to Fit").Succeeded);
            Assert.Equal("ISO A4 - Scale to Fit", dxfLayout.PlotSettingsName);
            Run(
                session,
                "-PLOT",
                "Y",
                layout1.Name,
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "L",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "N",
                "N",
                "N",
                "p2.pdf",
                "Y",
                "N"
            );
            Assert.False(session.IsRunning);
            Assert.Equal(string.Empty, dxfLayout.PlotSettingsName);
        }

        // Row 5: Single-number (2, 0.5), fraction (1/2), architectural (1/8"=1', 1/8"=1'-0") scales & 14 imperial StdScaleTypes.
        [Fact]
        public void Row5_SingleNumberFractionArchitecturalScales_AndImperialStandardScaleTypes()
        {
            CadDocument document = PlanWithPdf(DxfMeasurementValue.English);
            DxfLayout model = CadPlotSettings.LayoutOf(document, document.ModelSpace);
            CadCommandSession session = Session(document);

            void SetScale(string units, string scaleInput)
            {
                Run(
                    session,
                    "-PAGESETUP",
                    CadPlotSettings.PdfDevice,
                    "ANSI A (11.00 x 8.50 Inches)",
                    units,
                    "L",
                    "N",
                    "E",
                    scaleInput,
                    "0,0",
                    "Y",
                    "monochrome.ctb",
                    "Y",
                    "A"
                );
                Assert.False(session.IsRunning);
            }

            // Single number "2" -> 1 / 0.5, StdScale2To1 (28), StdScale = 2.0.
            SetScale("M", "2");
            Assert.Equal(1.0, model.CustomPrintScale.Numerator, 6);
            Assert.Equal(0.5, model.CustomPrintScale.Denominator, 6);
            Assert.True(model.UseStandardScale);
            Assert.Equal(DxfStdScaleType.StdScale2To1, model.StdScaleType);
            Assert.Equal(2.0, model.StdScale, 6);

            // Fraction "1/2" -> 1 / 2, StdScale1To2 (17), StdScale = 0.5.
            SetScale("M", "1/2");
            Assert.Equal(1.0, model.CustomPrintScale.Numerator, 6);
            Assert.Equal(2.0, model.CustomPrintScale.Denominator, 6);
            Assert.Equal(DxfStdScaleType.StdScale1To2, model.StdScaleType);
            Assert.Equal(0.5, model.StdScale, 6);

            // Decimal "0.5" -> 1 / 2, StdScale1To2 (17).
            SetScale("I", "0.5");
            Assert.Equal(1.0, model.CustomPrintScale.Numerator, 6);
            Assert.Equal(2.0, model.CustomPrintScale.Denominator, 6);
            Assert.Equal(DxfStdScaleType.StdScale1To2, model.StdScaleType);

            // Architectural 1/8"=1' -> 1 / 96, StdScale1To8InchIs1ft (6), StdScale = 1/96.
            SetScale("I", "1/8\"=1'");
            Assert.Equal(1.0, model.CustomPrintScale.Numerator, 6);
            Assert.Equal(96.0, model.CustomPrintScale.Denominator, 6);
            Assert.True(model.UseStandardScale);
            Assert.Equal(DxfStdScaleType.StdScale1To8InchIs1ft, model.StdScaleType);
            Assert.Equal(1.0 / 96.0, model.StdScale, 6);

            // Next run offers <1/8"=1'> as default.
            Run(session, "-PAGESETUP", CadPlotSettings.PdfDevice, "ANSI A (11.00 x 8.50 Inches)", "I", "L", "N", "E");
            Assert.Equal("Enter plot scale (Plotted Inches=Drawing Units) or [Fit] <1/8\"=1'>:", session.PromptText);
            Run(session, "1/8\"=1'-0\"", "0,0", "Y", "monochrome.ctb", "Y", "A");
            Assert.Equal(DxfStdScaleType.StdScale1To8InchIs1ft, model.StdScaleType);

            // Plain 1=96 also maps to StdScale1To8InchIs1ft (6), 1=12 maps to StdScale1InchIs1ft (12),
            // and scientific notation 1e2 is accepted as 100:1 (StdScale100To1 = 32, measured in AutoCAD 2021).
            SetScale("I", "1=96");
            Assert.Equal(DxfStdScaleType.StdScale1To8InchIs1ft, model.StdScaleType);
            SetScale("I", "1=12");
            Assert.Equal(DxfStdScaleType.StdScale1InchIs1ft, model.StdScaleType);
            SetScale("M", "1e2");
            Assert.Equal(1.0, model.CustomPrintScale.Numerator, 6);
            Assert.Equal(0.01, model.CustomPrintScale.Denominator, 6);
            Assert.Equal(DxfStdScaleType.StdScale100To1, model.StdScaleType);
            Assert.Equal(100.0, model.StdScale, 6);
        }

        // Row 6: Model Shade plot Visual styles sub-prompt and Quality/custom DPI prompts (groups 76, 77, 78).
        [Fact]
        public void Row6_ModelShadePlotVisualStylesAndQualityPrompts_WriteGroups76_77_78()
        {
            CadDocument document = PlanWithPdf();
            DxfLayout model = CadPlotSettings.LayoutOf(document, document.ModelSpace);
            CadCommandSession session = Session(document);

            // Visual styles sub-prompt + Quality -> Draft.
            Run(
                session,
                "-PLOT",
                "Y",
                "Model",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "V"
            );
            Assert.Equal(
                "Enter an option [Wireframe/Hidden/Realistic/Conceptual/Shaded/shade with Edges/shades of Grey/SKetchy/X-ray/Other] <Realistic>:",
                session.PromptText
            );
            Run(session, "C", "vs.pdf");
            Assert.Equal(
                "Save changes to page setup? Or set shade plot quality? [Yes/No/Quality] <N>:",
                session.PromptText
            );
            Run(session, "abc");
            Assert.Equal("Invalid option keyword.", session.History.Last());
            Run(session, "Q");
            Assert.Equal(
                "Enter shade plot quality [Draft/Preview/Normal/pResentation/Maximum/Custom] <Normal>:",
                session.PromptText
            );
            Run(session, "D");
            Assert.Equal("Save changes to page setup? [Yes/No] <No>:", session.PromptText);
            Run(session, "Y", "N");
            Assert.False(session.IsRunning);
            Assert.Equal(DxfPlotSettingsShadePlotType.VisualStyle, model.ShadePlot);
            Assert.Equal(DxfShadePlotResLevel.Draft, model.ShadePlotResLevel);

            // Rendered + Quality -> Custom DPI (validates 100..300) -> writes 76=3, 77=5, 78=150.
            Run(
                session,
                "-PLOT",
                "Y",
                "Model",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "R",
                "ren.pdf",
                "Q",
                "C"
            );
            Assert.Equal("Enter custom dpi <300>:", session.PromptText);
            Run(session, "50");
            Assert.Equal("Requires an integer between 100 and 300.", session.History.Last());
            Run(session, "150", "Y", "N");
            Assert.False(session.IsRunning);
            Assert.Equal(DxfPlotSettingsShadePlotType.Rendered, model.ShadePlot);
            Assert.Equal(DxfShadePlotResLevel.Custom, model.ShadePlotResLevel);
            Assert.Equal((short)150, model.ShadePlotCustomDpi);

            // -PAGESETUP with Visual styles -> Other -> ? / missing name / valid name finishes without asking Quality.
            Run(
                session,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "V",
                "O",
                "NoSuchVS"
            );
            Assert.Equal("The \"NoSuchVS\" visual style does not exist", session.History.Last());
            Run(session, "?");
            Assert.Contains("  \"Conceptual\"", session.History);
            Assert.Contains("  \"Realistic\"", session.History);
            Run(session, "Realistic");
            Assert.False(session.IsRunning);
            Assert.Equal(DxfPlotSettingsShadePlotType.VisualStyle, model.ShadePlot);
        }

        // Row 7: Entering '.' at plot style table name clears both StyleSheet (7) and PlotPlotStyles (bit 32).
        [Fact]
        public void Row7_PlotStyleDot_ClearsStyleSheetAndBit32()
        {
            CadDocument document = PlanWithPdf();
            CadSpace layout1 = document.Spaces.First(s => !s.IsModel);
            DxfLayout dxfLayout = layout1.Layout;
            CadCommandSession session = Session(document);

            Run(
                session,
                "-PLOT",
                "Y",
                layout1.Name,
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                ".",
                "Y",
                "N",
                "N",
                "N",
                "dot.pdf",
                "Y",
                "N"
            );
            Assert.False(session.IsRunning);
            Assert.Equal(string.Empty, dxfLayout.CurrentStyleSheet);
            Assert.False(dxfLayout.PlotPlotStyles);

            // Next run offers <No> at Plot with plot styles?.
            Run(
                session,
                "-PLOT",
                "Y",
                layout1.Name,
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0"
            );
            Assert.Equal("Plot with plot styles? [Yes/No] <No>:", session.PromptText);
            Run(session, Esc);
        }

        // Row 9: Enter file name accepts spaces in script mode and resolves relative paths against the drawing folder.
        [Fact]
        public void Row9_EnterFileName_AllowsSpacesInScriptAndResolvesRelativePath()
        {
            string folder = Path.Combine(TestRun.Folder("plot-row9"), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string drawingPath = Path.Combine(folder, "site plan.dxf");
                CadDocument document = PlanWithPdf();
                document.SaveAs(drawingPath);

                CadCommandSession session = Session(document);
                CadPlotJob job = null;
                session.UiRequested += (sender, e) =>
                {
                    if (e.Name == "-PLOT")
                    {
                        job = e.Plot;
                        e.Handled = true;
                    }
                };

                // File path with spaces fed as a script line (AllowingSpaces).
                string spacedTarget = Path.Combine(folder, "My Plots", "sheet 1.pdf");
                string scriptFile = Path.Combine(folder, "spaced.scr");
                File.WriteAllText(
                    scriptFile,
                    string.Join(
                        "\r\n",
                        "-PLOT",
                        "N",
                        "Model",
                        string.Empty,
                        CadPlotSettings.PdfDevice,
                        spacedTarget,
                        "N",
                        "Y",
                        string.Empty
                    )
                );
                Run(session, "SCRIPT", scriptFile);
                Assert.False(session.IsRunning);
                Assert.NotNull(job);
                Assert.Equal(spacedTarget, job.FileName);

                // Relative file name resolves against the drawing's folder.
                job = null;
                Run(session, "-PLOT", "N", "Model", Enter, CadPlotSettings.PdfDevice, "sheet1.pdf", "N", "Y");
                Assert.False(session.IsRunning);
                Assert.NotNull(job);
                Assert.Equal(Path.Combine(folder, "sheet1.pdf"), job.FileName);

                // PLOT with FILEDIA=0 (AsksFile=true) also accepts spaces and resolves relative paths.
                CadPlotJob dialogPlotJob = null;
                CadCommandSession dialogSession = Session(document);
                dialogSession.UiRequested += (sender, e) =>
                {
                    if (e.Name == "PLOT")
                    {
                        e.Plot.AsksFile = true;
                        e.Handled = true;
                    }
                    else if (e.Name == "-PLOT")
                    {
                        dialogPlotJob = e.Plot;
                        e.Handled = true;
                    }
                };
                Run(dialogSession, "PLOT", "sub plan.pdf");
                Assert.False(dialogSession.IsRunning);
                Assert.NotNull(dialogPlotJob);
                Assert.Equal(Path.Combine(folder, "sub plan.pdf"), dialogPlotJob.FileName);
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException) { }
            }
        }

        // Row 10: Saving Fit / Center writes actual computed CustomPrintScale (142/143), StdScale (147) and PlotOrigin (46/47).
        [Fact]
        public void Row10_FitAndCenter_WriteComputedScaleAndOriginToAcDbPlotSettings()
        {
            CadDocument document = PlanWithPdf();
            DxfLayout model = CadPlotSettings.LayoutOf(document, document.ModelSpace);
            CadCommandSession session = Session(document);

            // ISO A4 (297x210, margins 5/17 -> printable 287x176), Window (10,20)-(90,80) (80x60), MM, Fit, Center.
            // Expected scale = 176/60 = 2.9333333 -> 142=1, 143=0.340909, 147=2.9333333, 46=26.16667, 47=0.
            Run(
                session,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "W",
                "10,20",
                "90,80",
                "F",
                "C",
                "Y",
                "monochrome.ctb",
                "Y",
                "A"
            );
            Assert.False(session.IsRunning);
            double expectedScale = 176.0 / 60.0;
            Assert.Equal(DxfStdScaleType.ScaleToFit, model.StdScaleType);
            Assert.Equal(1.0, model.CustomPrintScale.Numerator, 6);
            Assert.Equal(1.0 / expectedScale, model.CustomPrintScale.Denominator, 4);
            Assert.Equal(expectedScale, model.StdScale, 4);
            Assert.Equal((287.0 - 80.0 * expectedScale) / 2.0, model.PlotOrigin.X, 4);
            Assert.Equal(0.0, model.PlotOrigin.Y, 4);

            // Layout + Fit resets custom scale to 1.0 / 1.0 and StdScale = 1.0.
            CadSpace layout1 = document.Spaces.First(s => !s.IsModel);
            DxfLayout dxfLayout1 = layout1.Layout;
            document.CurrentSpace = layout1;
            Run(
                session,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "L",
                "1=2",
                "5,10",
                "Y",
                "monochrome.ctb",
                "Y",
                "N",
                "N",
                "N"
            );
            Run(
                session,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "L",
                "F",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "N",
                "N",
                "N"
            );
            Assert.Equal(1.0, dxfLayout1.CustomPrintScale.Numerator, 6);
            Assert.Equal(1.0, dxfLayout1.CustomPrintScale.Denominator, 6);
            Assert.Equal(1.0, dxfLayout1.StdScale, 6);
        }

        // Row 11: -PLOT offers <None> when layout has none_device; Windows printer offers <N>, refuses invalid with
        // "Yes or No, please.", refuses Write to file = Y honestly and writes no file.
        [Fact]
        public void Row11_DashPlotNoneDefault_AndWindowsPrinterWriteToFileRefusedHonestly()
        {
            CadDocument document = PlotTests.Plan();
            CadCommandSession session = Session(document);

            // Blank drawing has no plotter configured -> -PLOT offers <None> and Enter refuses plotting.
            Run(session, "-PLOT", "Y", "Model");
            Assert.Equal("Enter an output device name or [?] <None>:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("Can not use None device for plotting.", session.History.Last());

            // Windows printer: Write the plot to a file [Yes/No] <N>:, refuses invalid with "Yes or No, please.",
            // refuses Y honestly without writing any file.
            CadPlotJob requestedJob = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PLOTPRINTERS" && e.Payload is List<CadPlotPrinter> list)
                {
                    list.Add(
                        new CadPlotPrinter("Microsoft Print to PDF", () =>
                            new[] { new CadPaper("Letter", 215.9, 279.4, 6.35, 6.35, 6.35, 6.35) }
                        )
                    );
                    e.Handled = true;
                }
                else if (e.Name == "-PLOT")
                {
                    requestedJob = e.Plot;
                    e.Handled = true;
                }
            };
            Run(session, "-PLOT", "N", "Model", Enter, "Microsoft Print to PDF");
            Assert.Equal("Write the plot to a file [Yes/No] <N>:", session.PromptText);
            Run(session, "abc");
            Assert.Equal("Yes or No, please.", session.History.Last());
            Run(session, "Y");
            Assert.Equal("Plot to file is not supported for this printer.", session.History.Last());
            Assert.Equal("Write the plot to a file [Yes/No] <N>:", session.PromptText);
            Run(session, "N", "N", "Y");
            Assert.False(session.IsRunning);
            Assert.NotNull(requestedJob);
            Assert.Null(requestedJob.FileName);
        }

        // Row 12: -PAGESETUP with None uses none_device's 46-sheet list, Letter default, and 6.35 / 7.5+20 margins.
        [Fact]
        public void Row12_DashPageSetupNoneDevice_UsesNoneDevicePaperListAndMargins()
        {
            CadDocument document = PlanWithPdf();
            DxfLayout model = CadPlotSettings.LayoutOf(document, document.ModelSpace);
            CadCommandSession session = Session(document);

            Run(session, "-PAGESETUP", "None");
            Assert.Equal("Enter paper size or [?] <Letter (8.50 x 11.00 Inches)>:", session.PromptText);
            Run(session, "?");
            int header = Array.LastIndexOf(session.History.ToArray(), "Available media sizes.");
            Assert.True(header >= 0);
            string[] listed = session
                .History.Skip(header + 1)
                .TakeWhile(l => l.StartsWith("  \"", StringComparison.Ordinal))
                .ToArray();
            Assert.Equal(46, listed.Length);
            Assert.Equal("  \"Letter (8.50 x 11.00 Inches)\"", listed[0]);
            Assert.Equal("  \"Legal (8.50 x 14.0 Inches)\"", listed[1]);
            Assert.Equal("  \"Sun Hi-Res (1280.00 x 1600.00 Pixels)\"", listed[45]);

            Run(session, "Letter (8.50 x 11.00 Inches)", "I", "L", "N", "E", "1=1", "0,0", "N", ".", "N", "A");
            Assert.False(session.IsRunning);
            Assert.Equal("none_device", model.PlotConfigurationName);
            Assert.Equal("Letter_(8.50_x_11.00_Inches)", model.CanonicalMediaName);
            Assert.Equal(6.35, model.PlotPaperMargins.MinPoint.X, 4);
            Assert.Equal(6.35, model.PlotPaperMargins.MinPoint.Y, 4);

            // ISO A4 on none_device writes 7.5 / 20.0 mm margins.
            Run(
                session,
                "-PAGESETUP",
                "None",
                "ISO A4 (210.00 x 297.00 MM)",
                "M",
                "P",
                "N",
                "E",
                "1=1",
                "0,0",
                "N",
                ".",
                "N",
                "A"
            );
            Assert.False(session.IsRunning);
            Assert.Equal("ISO_A4_(210.00_x_297.00_MM)", model.CanonicalMediaName);
            Assert.Equal(7.5, model.PlotPaperMargins.MinPoint.X, 4);
            Assert.Equal(20.0, model.PlotPaperMargins.MinPoint.Y, 4);
            Assert.Equal(7.5, model.PlotPaperMargins.MaxPoint.X, 4);
            Assert.Equal(20.0, model.PlotPaperMargins.MaxPoint.Y, 4);

            // Pixel sheet on none_device skips Enter paper units and writes PlotPaperUnits = Pixels.
            Run(
                session,
                "-PAGESETUP",
                "None",
                "VGA (480.00 x 640.00 Pixels)",
                "P",
                "N",
                "E",
                "1=1",
                "0,0",
                "N",
                ".",
                "N",
                "A"
            );
            Assert.False(session.IsRunning);
            Assert.Equal("VGA_(480.00_x_640.00_Pixels)", model.CanonicalMediaName);
            Assert.Equal(DxfPlotPaperUnit.Pixels, model.PlotPaperUnits);
        }

        // Row 15: Minor prompt wording, standard scale ':', device not found, sorted layouts, reject none_device, units/orientation defaults.
        [Fact]
        public void Row15_MinorPromptWording_LayoutOrder_NoneDeviceRefusal_AndUnitsOrientationDefaults()
        {
            CadDocument document = PlanWithPdf(DxfMeasurementValue.English);
            CadCommandSession session = Session(document);

            // (d) Layout(s) in drawing: listed alphabetically.
            Run(session, "-LAYOUT", "N", "Zeta");
            Run(session, "-LAYOUT", "N", "Alpha");
            Run(session, "-PLOT", "Y", "?");
            int layHeader = Array.LastIndexOf(session.History.ToArray(), "Layout(s) in drawing:");
            string[] layouts = session.History.Skip(layHeader + 1).Take(4).ToArray();
            Assert.Equal(new[] { "Alpha", "Layout1", "Model", "Zeta" }, layouts);

            // (c) Unknown device prints <NoSuchDevice> not found.; (e) none_device is refused.
            Run(session, "Model", "NoSuchDevice");
            Assert.Equal("<NoSuchDevice> not found.", session.History.Last());
            Run(session, "none_device");
            Assert.Equal("<none_device> not found.", session.History.Last());

            // (f) Paper units default follows $MEASUREMENT (English -> <Inches>); orientation follows prior PlotRotation.
            Run(session, CadPlotSettings.PdfDevice, "ISO A4 (297.00 x 210.00 MM)");
            Assert.Equal("Enter paper units [Inches/Millimeters] <Inches>:", session.PromptText);
            Run(session, "M", "L", "N", "E", "1=2", "0,0", "Y", "monochrome.ctb", "Y", "A", "r15.pdf");

            // (a) Save changes & Proceed refuse invalid input with "Yes or No, please.".
            Run(session, "abc");
            Assert.Equal("Yes or No, please.", session.History.Last());
            Run(session, "Y", "abc");
            Assert.Equal("Yes or No, please.", session.History.Last());
            Run(session, "N");
            Assert.False(session.IsRunning);

            // (b) Standard scale default uses ':' (<1:2>); (f) switching to portrait paper with PlotRotation=0 defaults to <Portrait>.
            Run(session, "-PLOT", "Y", "Model", CadPlotSettings.PdfDevice, "ANSI A (8.50 x 11.00 Inches)", "I");
            Assert.Equal("Enter drawing orientation [Portrait/Landscape] <Portrait>:", session.PromptText);
            Run(session, "P", "N", "E");
            Assert.Equal("Enter plot scale (Plotted Inches=Drawing Units) or [Fit] <1:2>:", session.PromptText);
            Run(session, Esc);
        }

        // Round 2 Should 3: Setting a standard scale via ApplyTo after a custom scale writes UseStandardScale=true and group 75.
        [Fact]
        public void Round2_ApplyToStandardScaleAfterCustom_RestoresUseStandardScaleAndGroup75()
        {
            CadDocument document = PlanWithPdf();
            CadSpace layout1 = document.Spaces.First(s => !s.IsModel);
            DxfLayout dxfLayout = layout1.Layout;

            CadPlotSettings custom = CadPlotSettings.Read(document, layout1);
            custom.FitToPaper = false;
            custom.PaperUnits = 1.0;
            custom.DrawingUnits = 3.0;
            Assert.True(custom.ApplyTo(document, layout1).Succeeded);
            Assert.False(dxfLayout.UseStandardScale);

            CadPlotSettings standard = CadPlotSettings.Read(document, layout1);
            standard.FitToPaper = false;
            standard.PaperUnits = 1.0;
            standard.DrawingUnits = 2.0;
            Assert.True(standard.ApplyTo(document, layout1).Succeeded);

            Assert.True(dxfLayout.UseStandardScale);
            Assert.Equal(DxfStdScaleType.StdScale1To2, dxfLayout.StdScaleType);
            Assert.Equal(0.5, dxfLayout.StdScale, 6);
        }

        // Round 2 Should 4: Visual style choice creates ACAD_VISUALSTYLE + VISUALSTYLE + group 333 and survives save/reopen.
        [Fact]
        public void Round2_VisualStyleWithoutDictionary_CreatesVisualStyleAndGroup333_SurvivingRoundTrip()
        {
            CadDocument document = PlanWithPdf();
            Assert.Null(document.Database.VisualStyleDictionary);
            CadCommandSession session = Session(document);

            Run(
                session,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "V",
                "C"
            );
            Assert.False(session.IsRunning);
            Assert.NotNull(document.Database.VisualStyleDictionary);
            DxfDBObject conceptual = document.Database.VisualStyleDictionary["Conceptual"];
            Assert.NotNull(conceptual);

            string dxfText = document.Database.ToText();
            Assert.Contains("\n333\n" + conceptual.Handle + "\n", dxfText, StringComparison.Ordinal);

            // Reopen from DXF and verify Visual style default is <Conceptual>.
            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(dxfText), "vs-roundtrip.dxf");
            CadPlotSettings read = CadPlotSettings.Read(reopened, reopened.ModelSpace);
            Assert.Equal(DxfPlotSettingsShadePlotType.VisualStyle, read.ShadePlot);
            Assert.Equal("Conceptual", read.ShadePlotVisualStyle);

            CadCommandSession reopenedSession = Session(reopened);
            Run(
                reopenedSession,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "V"
            );
            Assert.Equal(
                "Enter an option [Wireframe/Hidden/Realistic/Conceptual/Shaded/shade with Edges/shades of Grey/SKetchy/X-ray/Other] <Conceptual>:",
                reopenedSession.PromptText
            );
            Run(reopenedSession, Esc);

            // Switching to Rendered removes group 333 from AcDbPlotSettings.
            Run(
                reopenedSession,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "R"
            );
            Assert.False(reopenedSession.IsRunning);
            CadDocument afterRendered = CadDocument.From(DxfDatabase.Parse(reopened.Database.ToText()), "vs-ren.dxf");
            Assert.Equal(
                string.Empty,
                CadPlotSettings.Read(afterRendered, afterRendered.ModelSpace).ShadePlotVisualStyle
            );
            Assert.DoesNotContain(
                "\n333\n" + conceptual.Handle + "\n",
                afterRendered.Database.ToText(),
                StringComparison.Ordinal
            );
        }

        // Round 2 Nit 5: Layout with 72=0 (Inches) and no paper size does not scale PaperUnits by 25.4 on Read.
        [Fact]
        public void Round2_LayoutWithInchesFlagAndNoPaperSize_OffersOneToOneAfterChoosingMillimeters()
        {
            CadDocument document = PlotTests.Plan();
            DxfLayout model = CadPlotSettings.LayoutOf(document, document.ModelSpace);
            Assert.Equal(DxfPlotPaperUnit.Inches, model.PlotPaperUnits);
            Assert.Equal(0.0, model.PlotPaperSize.X);

            CadCommandSession session = Session(document);
            Run(
                session,
                "-PLOT",
                "Y",
                "Model",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E"
            );
            Assert.Equal("Enter plot scale (Plotted Millimeters=Drawing Units) or [Fit] <1=1>:", session.PromptText);
            Run(session, Esc);
        }

        // Round 2 Nit 6: ApplyTo does not run ComputeFitAndCenter (only -PLOT/-PAGESETUP do).
        [Fact]
        public void Round2_ApplyToWithDisplayFit_DoesNotOverwriteStoredCustomScaleOrOrigin()
        {
            CadDocument document = PlanWithPdf();
            DxfLayout model = CadPlotSettings.LayoutOf(document, document.ModelSpace);
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Display,
                FitToPaper = true,
                Centered = true,
                PaperUnits = 1.0,
                DrawingUnits = 20.0,
                OffsetX = 3.0,
                OffsetY = 4.0,
            };
            Assert.True(settings.ApplyTo(document, document.ModelSpace).Succeeded);

            Assert.Equal(1.0, model.CustomPrintScale.Numerator, 6);
            Assert.Equal(20.0, model.CustomPrintScale.Denominator, 6);
            Assert.Equal(3.0, model.PlotOrigin.X, 6);
            Assert.Equal(4.0, model.PlotOrigin.Y, 6);
        }

        private static List<(int Code, string Value)> VisualStyleSubclassGroups(string dxfText, string handle)
        {
            string[] lines = dxfText.Replace("\r\n", "\n").Split('\n');
            bool inTarget = false;
            bool inSubclass = false;
            var result = new List<(int, string)>();

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (!int.TryParse(lines[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
                {
                    continue;
                }

                string val = lines[i + 1].Trim();

                if (code == 0)
                {
                    if (inTarget)
                    {
                        break;
                    }

                    inTarget = false;
                    inSubclass = false;
                    continue;
                }

                if (code == 5 && string.Equals(val, handle, StringComparison.OrdinalIgnoreCase))
                {
                    inTarget = true;
                    continue;
                }

                if (!inTarget)
                {
                    continue;
                }

                if (code == 100 && val == "AcDbVisualStyle")
                {
                    inSubclass = true;
                    continue;
                }

                if (inSubclass)
                {
                    result.Add((code, val));
                }
            }

            return result;
        }

        private static (int Code, string Value)[] ParseGroupList(string spec)
        {
            var list = new List<(int, string)>();

            foreach (string token in spec.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = token.IndexOf(':');
                int code = int.Parse(token.Substring(0, colon), CultureInfo.InvariantCulture);
                string val = token.Substring(colon + 1);
                list.Add((code, val));
            }

            return list.ToArray();
        }

        private const string AutoCadVisualStyleTail =
            "290:0 176:1 290:1 176:1 290:1 176:1 290:0 176:1 290:0 176:1 290:0 176:1 290:0 176:1 290:0 176:1 290:0 176:1 "
            + "90:50 176:1 40:0.0 176:1 40:1.0 176:1 90:0 176:1 62:18 420:0 176:1 90:50 176:1 90:3 176:1 62:5 420:255 176:1 "
            + "290:0 176:1 90:50 176:1 90:50 176:1 90:50 176:1 290:0 176:1 90:50 176:1 62:256 176:0 40:1.0 176:0 90:2 176:1 "
            + "1:strokes_ogs.tif 176:1 290:0 176:1 40:1.0 176:1 40:1.0 176:1";

        // Round 3 Must fix 1: Each standard visual style writes its own AutoCAD 2021 property values group by group.
        [Fact]
        public void Round3_VisualStyleHiddenAndSketchy_MatchAutoCad2021ValuesGroupByGroup()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "vs-styles.dxf");
            CadCommandSession session = Session(document);

            void SelectStyle(string keyword)
            {
                Run(
                    session,
                    "-PAGESETUP",
                    CadPlotSettings.PdfDevice,
                    "ISO A4 (297.00 x 210.00 MM)",
                    "M",
                    "L",
                    "N",
                    "E",
                    "1=1",
                    "0,0",
                    "Y",
                    "monochrome.ctb",
                    "Y",
                    "V",
                    keyword
                );
                Assert.False(session.IsRunning);
            }

            SelectStyle("H");
            SelectStyle("SK");
            SelectStyle("Shaded");

            string dxfText = document.Database.ToText();
            DxfDBDictionary dict = document.Database.VisualStyleDictionary;
            Assert.NotNull(dict);

            (int, string)[] expectedHidden = ParseGroupList(
                "2:Hidden 70:6 177:3 291:0 70:58 "
                    + "90:1 176:1 90:2 176:1 90:2 176:1 90:0 176:1 40:0.6 176:1 40:30.0 176:1 62:7 420:16777215 176:1 "
                    + "90:2 176:1 90:2 176:1 62:7 176:1 62:257 176:1 90:2 176:1 90:1 176:1 40:40.0 176:1 90:0 176:1 "
                    + "62:257 176:1 40:1.0 176:1 90:1 176:1 90:6 176:1 90:2 176:1 62:7 176:1 90:3 176:1 90:0 176:1 "
                    + "90:0 176:1 290:0 176:1 90:1 176:1 40:0.0 176:1 90:0 176:1 "
                    + AutoCadVisualStyleTail
            );
            (int, string)[] expectedSketchy = ParseGroupList(
                "2:Sketchy 70:24 177:3 291:0 70:58 "
                    + "90:1 176:1 90:2 176:1 90:2 176:1 90:0 176:1 40:0.6 176:1 40:30.0 176:1 62:7 420:16777215 176:1 "
                    + "90:2 176:1 90:2 176:1 62:7 176:1 62:7 176:1 90:1 176:1 90:1 176:1 40:40.0 176:1 90:11 176:1 "
                    + "62:7 176:1 40:1.0 176:1 90:1 176:1 90:6 176:1 90:2 176:1 62:7 176:1 90:6 176:1 90:0 176:1 "
                    + "90:0 176:1 290:0 176:1 90:1 176:1 40:0.0 176:1 90:0 176:1 "
                    + AutoCadVisualStyleTail
            );
            (int, string)[] expectedShaded = ParseGroupList(
                "2:Shaded 70:27 177:3 291:0 70:58 "
                    + "90:2 176:1 90:2 176:1 90:1 176:1 90:2 176:1 40:0.6 176:1 40:30.0 176:1 62:7 420:16777215 176:1 "
                    + "90:0 176:1 90:4 176:1 62:7 176:1 62:257 176:1 90:1 176:1 90:1 176:1 40:1.0 176:1 90:8 176:1 "
                    + "62:257 176:1 40:1.0 176:1 90:1 176:1 90:6 176:1 90:2 176:1 62:8 420:7895160 176:1 90:3 176:1 90:0 176:1 "
                    + "90:0 176:1 290:0 176:1 90:5 176:1 40:0.0 176:1 90:0 176:1 "
                    + AutoCadVisualStyleTail
            );

            Assert.Equal(expectedHidden, VisualStyleSubclassGroups(dxfText, dict["Hidden"].Handle));
            Assert.Equal(expectedSketchy, VisualStyleSubclassGroups(dxfText, dict["Sketchy"].Handle));
            Assert.Equal(expectedShaded, VisualStyleSubclassGroups(dxfText, dict["Shaded"].Handle));
        }

        // Round 3 Must fix 1: An existing VISUALSTYLE entry in the drawing is preserved without rewriting.
        [Fact]
        public void Round3_ExistingVisualStyleInDrawing_IsNotRewritten()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "vs-existing.dxf");
            CadCommandSession session = Session(document);

            // First create Hidden, then alter a distinctive property (crease angle 40.0 -> 77.5) directly in its DXF record.
            Run(
                session,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "V",
                "H"
            );
            Assert.False(session.IsRunning);

            string originalHandle = document.Database.VisualStyleDictionary["Hidden"].Handle;
            string customDxf = document.Database.ToText().Replace("\n 40\n40.0\n", "\n 40\n77.5\n");
            Assert.Contains("\n 40\n77.5\n", customDxf, StringComparison.Ordinal);

            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(customDxf), "vs-existing-reopen.dxf");
            List<(int Code, string Value)> before = VisualStyleSubclassGroups(
                reopened.Database.ToText(),
                originalHandle
            );

            // Re-select Hidden via -PAGESETUP: group 333 must point to the existing handle and its groups must stay untouched.
            CadCommandSession reopenedSession = Session(reopened);
            Run(
                reopenedSession,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "V",
                "H"
            );
            Assert.False(reopenedSession.IsRunning);

            string afterDxf = reopened.Database.ToText();
            Assert.Equal(originalHandle, reopened.Database.VisualStyleDictionary["Hidden"].Handle);
            Assert.Contains("\n333\n" + originalHandle + "\n", afterDxf, StringComparison.Ordinal);
            Assert.Equal(before, VisualStyleSubclassGroups(afterDxf, originalHandle));
        }

        // Round 3 Nit 2: Visual style creation writes valid AutoCAD 2021 R2010 (AC1024) and R2007 (AC1021) records.
        [Fact]
        public void Round3_VisualStyleCreation_WritesValidR2010AndR2007Records()
        {
            // R2010 (AC1024)
            CadDocument r2010 = CadDocument.From(new DxfDatabase("AC1024"), "vs-r2010.dxf");
            CadCommandSession s2010 = Session(r2010);
            Run(
                s2010,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "V",
                "H"
            );
            Assert.False(s2010.IsRunning);
            string h2010 = r2010.Database.VisualStyleDictionary["Hidden"].Handle;
            string dxf2010 = r2010.Database.ToText();
            (int, string)[] expectedR2010 = ParseGroupList(
                "2:Hidden 70:6 177:2 291:0 "
                    + "71:1 176:1 72:2 176:1 73:2 176:1 90:0 176:1 40:0.6 176:1 41:30.0 176:1 63:7 421:16777215 176:1 "
                    + "74:2 176:1 91:2 176:1 64:7 176:1 65:257 176:1 75:2 176:1 175:1 176:1 42:40.0 176:1 92:0 176:1 "
                    + "66:257 176:1 43:1.0 176:1 76:1 176:1 77:6 176:1 78:2 176:1 67:7 176:1 79:3 176:1 170:0 176:1 "
                    + "171:0 176:1 290:0 176:1 93:1 176:1 44:0.0 176:1 173:0 176:1"
            );
            Assert.Equal(expectedR2010, VisualStyleSubclassGroups(dxf2010, h2010));
            CadDocument reopened2010 = CadDocument.From(DxfDatabase.Parse(dxf2010), "vs-r2010-reopen.dxf");
            Assert.Equal("Hidden", CadPlotSettings.Read(reopened2010, reopened2010.ModelSpace).ShadePlotVisualStyle);

            // R2007 (AC1021)
            CadDocument r2007 = CadDocument.From(new DxfDatabase("AC1021"), "vs-r2007.dxf");
            CadCommandSession s2007 = Session(r2007);
            Run(
                s2007,
                "-PAGESETUP",
                CadPlotSettings.PdfDevice,
                "ISO A4 (297.00 x 210.00 MM)",
                "M",
                "L",
                "N",
                "E",
                "1=1",
                "0,0",
                "Y",
                "monochrome.ctb",
                "Y",
                "V",
                "H"
            );
            Assert.False(s2007.IsRunning);
            string h2007 = r2007.Database.VisualStyleDictionary["Hidden"].Handle;
            string dxf2007 = r2007.Database.ToText();
            (int, string)[] expectedR2007 = ParseGroupList(
                "2:Hidden 70:6 71:1 72:2 73:2 90:0 40:-0.6 41:-30.0 62:5 63:7 421:16777215 "
                    + "74:2 91:2 64:7 65:257 75:2 175:1 42:40.0 92:0 66:257 43:1.0 76:1 77:6 78:2 67:7 79:3 "
                    + "170:0 171:0 290:0 174:0 93:1 44:0.0 173:0 291:0 45:0.0"
            );
            Assert.Equal(expectedR2007, VisualStyleSubclassGroups(dxf2007, h2007));
            CadDocument reopened2007 = CadDocument.From(DxfDatabase.Parse(dxf2007), "vs-r2007-reopen.dxf");
            Assert.Equal("Hidden", CadPlotSettings.Read(reopened2007, reopened2007.ModelSpace).ShadePlotVisualStyle);
        }
    }
}
