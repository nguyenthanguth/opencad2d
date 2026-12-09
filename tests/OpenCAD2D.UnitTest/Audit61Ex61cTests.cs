using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for audit61 package ex61c: -PURGE on locked layers (H6), SAVEAS/DXFOUT options,
    /// Template/Standards/Precision/Binary/Objects/Preview/format detection (H7, M5, M6, L1), RECOVER with FILEDIA (H8),
    /// and EXPORT / -EXPORT / EXPORTEPLOTFORMAT (M1).
    /// </summary>
    public class Audit61Ex61cTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "ex61c-" + Guid.NewGuid().ToString("N")
        );

        public Audit61Ex61cTests()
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
                // A file held briefly by a watcher is left for the system to clear.
            }
        }

        private static CadCommandSession NewDwg(out CadDocument document)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(1.23456789, 2.34567891, 5.0), new GeoPoint3(10.98765432, 20.87654321, 0.0))
            );
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 10.0));
            document = CadDocument.From(database, "Drawing1.dwg");
            CadCommandSession session = Session(document);
            Run(session, "FILEDIA", "0");
            return session;
        }

        private static string Magic(string path) => Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 6);

        #region H6 — -PURGE on locked layers

        [Fact]
        public void PurgeZeroLengthEmptyTextAndAll_KeepEntitiesOnLockedLayers()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "L_LOCK", IsLocked = true });
            var lockedZero = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 0, 0)) { Layer = "L_LOCK" };
            var lockedEmptyText = new DxfDBText
            {
                Layer = "L_LOCK",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.0,
                TextString = string.Empty,
            };
            var freeZero = new DxfLine(new GeoPoint3(5, 5, 0), new GeoPoint3(5, 5, 0)) { Layer = "0" };
            var freeEmptyText = new DxfDBText
            {
                Layer = "0",
                Position = new GeoPoint3(5, 5, 0),
                Height = 2.0,
                TextString = string.Empty,
            };
            database.ModelSpace.AppendEntity(lockedZero);
            database.ModelSpace.AppendEntity(lockedEmptyText);
            database.ModelSpace.AppendEntity(freeZero);
            database.ModelSpace.AppendEntity(freeEmptyText);

            CadDocument document = CadDocument.From(database, "locked-purge.dwg");
            CadCommandSession session = Session(document);

            Run(session, "-PURGE", "Z");
            Assert.NotNull(document.FindEntity(lockedZero.Handle));
            Assert.Null(document.FindEntity(freeZero.Handle));

            Run(session, "-PURGE", "E");
            Assert.NotNull(document.FindEntity(lockedEmptyText.Handle));
            Assert.Null(document.FindEntity(freeEmptyText.Handle));

            Run(session, "-PURGE", "A", "*", "N");
            Assert.NotNull(document.FindEntity(lockedZero.Handle));
            Assert.NotNull(document.FindEntity(lockedEmptyText.Handle));
        }

        #endregion

        #region H7, M5, M6, L1 — SAVEAS and DXFOUT

        [Fact]
        public void SaveAsTemplateTyped_SavesImmediatelyWithoutDescriptionOrMeasurementPrompts_AndRecognizesDwtAsCurrentFormat()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string dwtPath = Path.Combine(_folder, "sa_tmpl.dwt");

            Run(session, "SAVEAS", "_T", dwtPath);

            Assert.False(session.IsRunning);
            Assert.Equal(dwtPath, document.FileName);
            Assert.Equal("AC1032", Magic(dwtPath));
            Assert.DoesNotContain("Enter template description:", session.History);

            Run(session, "SAVEAS");
            Assert.Contains("Current file format: AutoCAD Drawing Template (*.dwt)", session.History);
            Assert.EndsWith("/Standards/DXF/Template] <Template>:", session.PromptText, StringComparison.Ordinal);
        }

        [Fact]
        public void SaveAsStandardsTyped_WritesDwsFile_AndRecognizesDwsAsCurrentFormat()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string dwsPath = Path.Combine(_folder, "sa_std.dws");

            Run(session, "SAVEAS", "_S", dwsPath);

            Assert.False(session.IsRunning);
            Assert.True(File.Exists(dwsPath));
            Assert.Equal(dwsPath, document.FileName);
            Assert.Equal("AC1032", Magic(dwsPath));

            Run(session, "SAVEAS");
            Assert.Contains("Current file format: AutoCAD Drawing Standards (*.dws)", session.History);
            Assert.EndsWith("/Standards/DXF/Template] <Standards>:", session.PromptText, StringComparison.Ordinal);
        }

        [Fact]
        public void SaveAsDxfAndDxfout_OfferAllFourOptions_RoundCoordinatesToPrecision_RememberPrecision_AndWarn()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string dxfP4 = Path.Combine(_folder, "sa_p4.dxf");

            Run(session, "SAVEAS", "_D");
            Assert.Contains(
                "Current DXF settings: Precision= 16 Format= ASCII Preview= No Version= 2018",
                session.History
            );
            Assert.Equal(
                "Enter decimal places of accuracy (0 to 16) or [Binary/select Objects/Preview/Version] <16>:",
                session.PromptText
            );

            Run(session, "4", dxfP4);
            Assert.False(session.IsRunning);
            Assert.Contains(
                "Warning:  You have specified a lower precision for the DXF file, which may result in loss of drawing accuracy.",
                session.History
            );

            string p4Text = File.ReadAllText(dxfP4);
            Assert.Contains("1.2346", p4Text);
            Assert.Contains("2.3457", p4Text);
            Assert.Contains("10.9877", p4Text);
            Assert.Contains("20.8765", p4Text);
            Assert.DoesNotContain("1.23456789", p4Text);

            // Next DXFOUT remembers Precision= 4 in Current DXF settings and offers Save drawing as <...dxf>:.
            string dxfP3 = Path.Combine(_folder, "dxfout_p3.dxf");
            Run(session, "DXFOUT");
            Assert.Equal("Save drawing as <" + dxfP4 + ">:", session.PromptText);
            Run(session, dxfP3);
            Assert.Contains(
                "Current DXF settings: Precision= 4 Format= ASCII Preview= No Version= 2018",
                session.History
            );
            Run(session, "3");
            Assert.False(session.IsRunning);

            string p3Text = File.ReadAllText(dxfP3);
            Assert.Contains("1.235", p3Text);
            Assert.Contains("10.988", p3Text);
        }

        [Fact]
        public void SaveAsDxf_SelectObjects_Preview_AndBinaryOptionsWorkAsAutoCad2021()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string selPath = Path.Combine(_folder, "sel_only.dxf");
            string binPath = Path.Combine(_folder, "bin_out.dxf");

            Run(session, "SAVEAS", "_D", "_P");
            Assert.Equal("Save thumbnail preview image? [Yes/No] <Yes>:", session.PromptText);
            Run(session, "_Y");
            Assert.Equal(
                "Enter decimal places of accuracy (0 to 16) or [Binary/select Objects/Preview/Version] <16>:",
                session.PromptText
            );

            Run(session, "_O", "_L", Enter);
            Assert.Equal(
                "Enter decimal places of accuracy (0 to 16) or [Binary/Preview/Version] <16>:",
                session.PromptText
            );
            Run(session, "16", selPath);
            Assert.False(session.IsRunning);

            DxfDatabase selDb = DxfDatabase.Open(selPath);
            Assert.Single(selDb.ModelSpace.OfType<DxfCircle>());
            Assert.Empty(selDb.ModelSpace.OfType<DxfLine>());

            // Binary option immediately proceeds to Save drawing as and writes AutoCAD Binary DXF header.
            Run(session, "SAVEAS", "_D");
            Assert.Contains(
                "Current DXF settings: Precision= 16 Format= ASCII Preview= Yes Version= 2018",
                session.History
            );
            Run(session, "_B", binPath);
            Assert.False(session.IsRunning);
            byte[] binBytes = File.ReadAllBytes(binPath);
            Assert.StartsWith(
                "AutoCAD Binary DXF",
                Encoding.ASCII.GetString(binBytes, 0, 18),
                StringComparison.Ordinal
            );
        }

        [Fact]
        public void SaveAsDxfGivenDwgName_AppendsDxf_AndReplacePromptRepeatsWithoutColonOnInvalidInput()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string basePath = Path.Combine(_folder, "test_dxf_ext.dwg");
            string expectedPath = basePath + ".dxf";

            Run(session, "SAVEAS", "_D", "16", basePath);
            Assert.False(session.IsRunning);
            Assert.True(File.Exists(expectedPath));
            Assert.Equal(expectedPath, document.FileName);

            // Replace prompt: no colon after <N>, loops with "Yes or No, please." on invalid input.
            string otherPath = Path.Combine(_folder, "existing.dwg");
            File.WriteAllText(otherPath, "original");
            Run(session, "SAVEAS", "2018", otherPath);
            Assert.Equal("Do you want to replace it? <N>", session.PromptText);

            Run(session, "abc");
            Assert.True(session.IsRunning);
            Assert.Contains("Yes or No, please.", session.History);
            Assert.Equal("Do you want to replace it? <N>", session.PromptText);

            Run(session, "_N");
            Assert.False(session.IsRunning);
            Assert.Equal("original", File.ReadAllText(otherPath));
        }

        #endregion

        #region H8 — RECOVER with FILEDIA

        [Fact]
        public void Recover_HonorsFiledia1Dialog_AndWithFiledia0RepromptsAppendsDwgAndPrintsAuditFrame()
        {
            string validDwg = Path.Combine(_folder, "valid_src.dwg");
            DxfDatabase srcDb = CadTemplate.CreateMetric();
            srcDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDrawingFile.Save(srcDb, validDwg);

            // 1. FILEDIA = 1 asks GETFILED dialog first.
            CadDocument shown1 = null;
            bool getFiledAsked = false;
            CadCommandSession s1 = Session(Blank());
            s1.UiRequested += (sender, e) =>
            {
                if (e.Name == "GETFILED" && e.GetFile != null)
                {
                    getFiledAsked = true;
                    e.Answer = validDwg;
                    e.Handled = true;
                }
                else if (e.Name == "RECOVER")
                {
                    shown1 = e.Document;
                    e.Handled = true;
                }
            };

            Run(s1, "RECOVER");
            Assert.True(getFiledAsked);
            Assert.False(s1.IsRunning);
            Assert.NotNull(shown1);
            Assert.Contains("Auditing Header", s1.History);
            Assert.Contains(s1.History, l => l.StartsWith("Total errors found ", StringComparison.Ordinal));

            // 2. FILEDIA = 0 uses AutoCAD prompt, repeats on missing file, appends .dwg for bare name.
            CadDocument shown2 = null;
            CadCommandSession s2 = Session(Blank());
            Run(s2, "FILEDIA", "0");
            s2.UiRequested += (sender, e) =>
            {
                if (e.Name == "RECOVER")
                {
                    shown2 = e.Document;
                    e.Handled = true;
                }
            };

            Run(s2, "RECOVER");
            Assert.Equal("Enter name of drawing to open:", s2.PromptText);

            Run(s2, Path.Combine(_folder, "no_such_file.dwg"));
            Assert.True(s2.IsRunning);
            Assert.Contains("Cannot find the specified drawing file.", s2.History);
            Assert.Equal("Enter name of drawing to open:", s2.PromptText);

            Run(s2, Path.Combine(_folder, "valid_src"));
            Assert.False(s2.IsRunning);
            Assert.NotNull(shown2);
            Assert.Equal("valid_src.dwg (recovered)", shown2.Title);
            Assert.Contains("Auditing Header", s2.History);
            Assert.Contains("Erased 0 objects", s2.History);
        }

        #endregion

        #region M1 — EXPORTEPLOTFORMAT, EXPORT FILEDIA=0, -EXPORT overwrite

        [Fact]
        public void ExportEplotFormatSystemVariable_AcceptsZeroToThree_AndDrivesDashExportDefault()
        {
            CadCommandSession session = NewDwg(out _);

            Assert.NotNull(session.Registry.FindVariable("EXPORTEPLOTFORMAT"));
            Run(session, "(setvar \"EXPORTEPLOTFORMAT\" 0)");
            Assert.Equal("0", session.Registry.FindVariable("EXPORTEPLOTFORMAT").GetValue(session));

            Run(session, "-EXPORT");
            Assert.Equal("Enter file format [Dwf/dwfX/Pdf] <Pdf>", session.PromptText);
            Run(session, Esc);

            Run(session, "(setvar \"EXPORTEPLOTFORMAT\" 1)");
            Run(session, "-EXPORT");
            Assert.Equal("Enter file format [Dwf/dwfX/Pdf] <Dwf>", session.PromptText);
            Run(session, Esc);

            Run(session, "(setvar \"EXPORTEPLOTFORMAT\" 3)");
            Assert.Equal("3", session.Registry.FindVariable("EXPORTEPLOTFORMAT").GetValue(session));
            Run(session, "-EXPORT");
            Assert.Equal("Enter file format [Dwf/dwfX/Pdf] <dwfX>", session.PromptText);
            Run(session, Esc);

            Run(session, "SETVAR", "EXPORTEPLOTFORMAT", "4");
            Assert.True(session.IsRunning);
            Assert.Equal("3", session.Registry.FindVariable("EXPORTEPLOTFORMAT").GetValue(session));
        }

        [Fact]
        public void ExportWithFiledia0_UsesAutoCadPromptAndDwfDefault_AndDashExportAsksBeforeOverwritingExistingPdf()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string ownPath = Path.Combine(_folder, "plan.dwg");
            document.SaveAs(ownPath);

            Run(session, "EXPORT");
            Assert.Equal(
                "Enter file name (extension defines export type) <" + Path.Combine(_folder, "plan.dwf") + ">:",
                session.PromptText
            );
            Run(session, Esc);

            // -EXPORT with FILEDIA=0 asks to replace an existing PDF file.
            string existingPdf = Path.Combine(_folder, "existing.pdf");
            File.WriteAllText(existingPdf, "keep-pdf");
            var written = new List<object>();
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PLOT")
                {
                    written.Add(e.Payload);
                    e.Handled = true;
                }
            };

            Run(session, "-EXPORT", "P", "E", "N", existingPdf);
            Assert.True(session.IsRunning);
            Assert.Contains("A drawing with this name already exists.", session.History);
            Assert.Equal("Do you want to replace it? <N>", session.PromptText);

            Run(session, "_N");
            Assert.False(session.IsRunning);
            Assert.Empty(written);
            Assert.Equal("keep-pdf", File.ReadAllText(existingPdf));
        }

        #endregion
    }
}
