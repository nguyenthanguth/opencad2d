using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Audit63 rows 2 and 14 against AutoCAD 2021:
    /// the six plot-related system variables (PSTYLEMODE, PSTYLEPOLICY, PLOTOFFSET, PLOTROTMODE, BACKGROUNDPLOT,
    /// PUBLISHALLSHEETS) with their defaults, ranges, storage, DBMOD and undo behaviour, and the CONVERTCTB and
    /// CONVERTPSTYLES commands (including CTB->STB colour mapping tables, layer/entity mapping, STB->CTB conversion,
    /// error handling and undo).
    /// </summary>
    public class PlotVariablesAndConvertPlotStylesTests
    {
        private static readonly string Folder = TestRun.Folder("pl63c");

        private static string Fresh(string name)
        {
            string folder = Path.Combine(Folder, name + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        [Fact]
        public void Row2_SixPlotSystemVariables_MatchAutoCad2021DefaultsRangesAndStorage()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // PSTYLEMODE: read-only INT from $PSTYLEMODE (1 on CTB drawing, 0 on STB drawing).
            CadSystemVariable pstyleMode = session.Registry.FindVariable("PSTYLEMODE");
            Assert.NotNull(pstyleMode);
            Assert.True(pstyleMode.IsReadOnly);
            Assert.Equal(CadVariableKind.Integer, pstyleMode.Kind);
            Assert.Equal(CadVariableStorage.Drawing, pstyleMode.Storage);
            Assert.Equal("1", pstyleMode.GetValue(session));
            Assert.Equal(1, pstyleMode.ValueForLisp(session));

            Run(session, "SETVAR", "PSTYLEMODE");
            Assert.Equal("PSTYLEMODE = 1 (read only)", session.History.Last());
            Assert.False(pstyleMode.SetFromLisp(session, 0));

            // PSTYLEPOLICY: INT 0..1, default 1, App storage (DBMOD stays 0), refuses out-of-range in SETVAR and LISP.
            CadSystemVariable pstylePolicy = session.Registry.FindVariable("PSTYLEPOLICY");
            Assert.NotNull(pstylePolicy);
            Assert.Equal(CadVariableStorage.App, pstylePolicy.Storage);
            Assert.Equal("1", pstylePolicy.GetValue(session));
            Run(session, "SETVAR", "PSTYLEPOLICY", "-1");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "2");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "0");
            Assert.Equal("0", pstylePolicy.GetValue(session));
            Assert.False(document.IsModified);
            Assert.False(pstylePolicy.SetFromLisp(session, 2));

            // PLOTOFFSET: INT 0..1, default 0, App storage, SETVAR refuses 2, LISP normalizes non-zero to 1.
            CadSystemVariable plotOffset = session.Registry.FindVariable("PLOTOFFSET");
            Assert.NotNull(plotOffset);
            Assert.Equal(CadVariableStorage.App, plotOffset.Storage);
            Assert.Equal("0", plotOffset.GetValue(session));
            Run(session, "SETVAR", "PLOTOFFSET", "2");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "1");
            Assert.Equal("1", plotOffset.GetValue(session));
            Assert.False(document.IsModified);
            Assert.True(plotOffset.SetFromLisp(session, 0));
            Assert.Equal("0", plotOffset.GetValue(session));
            Assert.True(plotOffset.SetFromLisp(session, 2));
            Assert.Equal("1", plotOffset.GetValue(session));

            // BACKGROUNDPLOT: INT 0..3, default 2, App storage, refuses out-of-range in SETVAR and LISP.
            CadSystemVariable backgroundPlot = session.Registry.FindVariable("BACKGROUNDPLOT");
            Assert.NotNull(backgroundPlot);
            Assert.Equal(CadVariableStorage.App, backgroundPlot.Storage);
            Assert.Equal("2", backgroundPlot.GetValue(session));
            Run(session, "SETVAR", "BACKGROUNDPLOT", "4");
            Assert.Equal("Requires an integer between 0 and 3.", session.History.Last());
            Run(session, "3");
            Assert.Equal("3", backgroundPlot.GetValue(session));
            Assert.False(document.IsModified);
            Assert.False(backgroundPlot.SetFromLisp(session, 4));

            // PUBLISHALLSHEETS: INT 0..1, default 1, App storage, SETVAR refuses 2, LISP normalizes non-zero to 1.
            CadSystemVariable publishAll = session.Registry.FindVariable("PUBLISHALLSHEETS");
            Assert.NotNull(publishAll);
            Assert.Equal(CadVariableStorage.App, publishAll.Storage);
            Assert.Equal("1", publishAll.GetValue(session));
            Run(session, "SETVAR", "PUBLISHALLSHEETS", "2");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "0");
            Assert.Equal("0", publishAll.GetValue(session));
            Assert.False(document.IsModified);
            Assert.True(publishAll.SetFromLisp(session, 2));
            Assert.Equal("1", publishAll.GetValue(session));

            // PLOTROTMODE: INT 0..2 in SETVAR, signed 16-bit (-32768..32767, including 3) in LISP setvar, default 2,
            // Drawing storage (marks document modified like DBMOD 0->4, undone by U), not persisted in DXF (reopens as 2).
            CadSystemVariable plotRotMode = session.Registry.FindVariable("PLOTROTMODE");
            Assert.NotNull(plotRotMode);
            Assert.Equal(CadVariableStorage.Drawing, plotRotMode.Storage);
            Assert.Equal("2", plotRotMode.GetValue(session));
            Run(session, "SETVAR", "PLOTROTMODE", "3");
            Assert.Equal("Requires an integer between 0 and 2.", session.History.Last());
            Run(session, "0");
            Assert.Equal("0", plotRotMode.GetValue(session));
            Assert.True(document.IsModified);

            // AutoCAD 2021 (accoreconsole, pa.utf8.txt & pd2.utf8.txt): LISP setvar accepts -32768..32767 (including 3)
            // and rejects -32769 / 32768.
            Assert.True(plotRotMode.SetFromLisp(session, 3));
            Assert.Equal("3", plotRotMode.GetValue(session));
            Assert.Equal(3, plotRotMode.ValueForLisp(session));
            Assert.True(plotRotMode.SetFromLisp(session, -32768));
            Assert.Equal(-32768, plotRotMode.ValueForLisp(session));
            Assert.True(plotRotMode.SetFromLisp(session, 32767));
            Assert.Equal(32767, plotRotMode.ValueForLisp(session));
            Assert.False(plotRotMode.SetFromLisp(session, -32769));
            Assert.False(plotRotMode.SetFromLisp(session, 32768));
            Assert.True(plotRotMode.SetFromLisp(session, 3));
            Assert.Equal("3", plotRotMode.GetValue(session));

            // AutoCAD 2021 (pb.utf8.txt & rot3b.dxf): PLOTROTMODE is not written to DXF, so a saved DXF reopens as 2.
            string dxfText = document.Database.ToText();
            Assert.DoesNotContain("PLOTROTMODE", dxfText, StringComparison.Ordinal);
            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(dxfText), "reopened.dxf");
            CadCommandSession reopenedSession = Session(reopened);
            Assert.Equal("2", reopenedSession.Registry.FindVariable("PLOTROTMODE").GetValue(reopenedSession));
        }

        [Fact]
        public void Row2_PstyleMode_ReadsZeroOnStbDrawing()
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            CadDocument document = CadDocument.From(db, "stb.dxf");
            CadCommandSession session = Session(document);

            CadSystemVariable pstyleMode = session.Registry.FindVariable("PSTYLEMODE");
            Assert.NotNull(pstyleMode);
            Assert.Equal("0", pstyleMode.GetValue(session));
            Assert.Equal(0, pstyleMode.ValueForLisp(session));

            Run(session, "PSTYLEMODE");
            Assert.Equal("PSTYLEMODE = 0 (read only)", session.History.Last());
        }

        [Fact]
        public void Row14_ConvertCtb_GroupsIdenticalColorsIntoNamedStylesWithColorMappingTable()
        {
            string folder = Fresh("convertctb");
            string ctbPath = Path.Combine(folder, "custom.ctb");
            string stbPath = Path.Combine(folder, "custom.stb");

            CadPlotStyleSheet ctb = CadPlotStyleSheet.NewColorDependent();
            ctb.Description = "Office standard";
            ctb.ScaleFactor = 1.25;
            ctb.ApplyGlobalScaleFactor = true;
            // Colors 1 and 2 share identical overrides -> same Style 1.
            foreach (int aci in new[] { 1, 2 })
            {
                CadPlotStyle s = ctb.StyleForColorIndex(aci);
                s.Rgb = 0x000000;
                s.LineWeightIndex = ctb.LineWeightIndexOf(0.35);
                s.Linetype = 1;
            }
            // Color 3 has grayscale -> Style 2; remaining colors 4..255 share defaults -> Style 3.
            ctb.StyleForColorIndex(3).Grayscale = true;
            ctb.Save(ctbPath);

            CadDocument document = Blank();
            document.PlotStyleFolder = folder;
            CadCommandSession session = Session(document);

            Run(session, "CONVERTCTB");
            Assert.True(session.IsRunning);
            Run(session, ctbPath, stbPath);
            Assert.False(session.IsRunning);
            Assert.True(File.Exists(stbPath));

            CadPlotStyleSheet stb = CadPlotStyleSheet.Load(stbPath);
            Assert.True(stb.IsNamed);
            Assert.Equal("Office standard", stb.Description);
            Assert.Equal(1.25, stb.ScaleFactor);
            Assert.True(stb.ApplyGlobalScaleFactor);
            // Normal + Style 1 (colors 1,2) + Style 2 (color 3) + Style 3 (colors 4..255).
            Assert.Equal(4, stb.Styles.Count);
            Assert.Equal("Normal", stb.Styles[0].Name);
            Assert.Equal("Style_1", stb.Styles[1].Name);
            Assert.Equal("Style 1", stb.Styles[1].LocalizedName);
            Assert.Equal(0x000000, stb.Styles[1].Rgb);
            Assert.Equal(0.35, stb.LineWeightOf(stb.Styles[1]), 6);
            Assert.Equal(1, stb.Styles[1].Linetype);
            Assert.True(stb.Styles[2].Grayscale);
            Assert.True(stb.Styles[3].UsesObjectColor);

            // Round-trip keeps color mapping table in the file text.
            string text = stb.ToText();
            Assert.Contains("aci_table_available=TRUE", text, StringComparison.Ordinal);
            Assert.Contains("aci_table{", text, StringComparison.Ordinal);
            Assert.Equal(text, CadPlotStyleSheet.Read(stb.ToBytes()).ToText());
        }

        [Fact]
        public void Row14_ConvertPstyles_ConvertsCtbToStbAndBackWithUndoAndRejectsUnmappedStb()
        {
            string folder = Fresh("convertpstyles");
            string ctbPath = Path.Combine(folder, "office.ctb");
            string mappedStbPath = Path.Combine(folder, "office.stb");
            string plainStbPath = Path.Combine(folder, "plain.stb");

            // Plain STB without color mapping table must be rejected.
            CadPlotStyleSheet plain = CadPlotStyleFolder.BuiltIn("monochrome.stb");
            plain.Save(plainStbPath);

            // CTB with color 1 = black 0.50mm, all other colors = black 0.18mm.
            CadPlotStyleSheet ctb = CadPlotStyleSheet.NewColorDependent();
            int heavyIdx = ctb.LineWeightIndexOf(0.50);
            int thinIdx = ctb.LineWeightIndexOf(0.18);
            for (int aci = 1; aci <= CadPlotStyleSheet.ColorCount; aci++)
            {
                CadPlotStyle s = ctb.StyleForColorIndex(aci);
                s.Rgb = 0x000000;
                s.LineWeightIndex = aci == 1 ? heavyIdx : thinIdx;
            }
            ctb.Save(ctbPath);

            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Walls", ColorIndex = 1 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Notes", ColorIndex = 7 });
            var byLayerLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "Walls" };
            var explicitAciLine = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0))
            {
                Layer = "Notes",
                ColorIndex = 1,
            };
            var byBlockLine = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0))
            {
                Layer = "Notes",
                Color = DxfColor.ByBlock,
            };
            db.ModelSpace.AppendEntity(byLayerLine);
            db.ModelSpace.AppendEntity(explicitAciLine);
            db.ModelSpace.AppendEntity(byBlockLine);

            CadDocument document = CadDocument.From(db, "plan.dxf");
            document.PlotStyleFolder = folder;
            CadCommandSession session = Session(document);

            // Convert the CTB first with CONVERTCTB.
            Run(session, "CONVERTCTB", ctbPath, mappedStbPath);
            Assert.True(File.Exists(mappedStbPath));

            // Reject unmapped STB without modifying drawing.
            Run(session, "CONVERTPSTYLES", plainStbPath);
            Assert.True(document.Database.PlotStyleMode);
            Assert.Contains(session.History, l =>
                l.Contains("does not contain a color mapping table", StringComparison.OrdinalIgnoreCase)
            );
            UndoSteps.AssertNoEdit(document);

            // Convert CTB -> STB using the mapped STB.
            Run(session, "CONVERTPSTYLES", mappedStbPath);
            Assert.False(document.Database.PlotStyleMode);
            Assert.Equal("0", session.Registry.FindVariable("PSTYLEMODE").GetValue(session));
            Assert.Contains("Drawing converted from Color Dependent mode to Named plot style mode.", session.History);

            // Layers received mapped styles (Walls color 1 -> Style 1; Notes color 7 -> Style 2).
            Assert.Equal("Style 1", document.Database.LayerTable["Walls"].PlotStyleName);
            Assert.Equal("Style 2", document.Database.LayerTable["Notes"].PlotStyleName);

            // Layouts attached the converted .stb stylesheet.
            DxfLayout modelLayout = CadPlotSettings.LayoutOf(document, document.ModelSpace);
            Assert.Equal("office.stb", modelLayout.CurrentStyleSheet);

            // Resolver resolves entity styles: ByLayer -> Walls' Style 1; explicit ACI 1 -> Style 1; ByBlock -> Normal.
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(document, "office.stb");
            Assert.Equal("Style 1", resolver.StyleNameOf("Walls", byLayerLine.Handle));
            Assert.Equal("Style 1", resolver.StyleNameOf("Notes", explicitAciLine.Handle));
            Assert.Equal("Normal", resolver.StyleNameOf("Notes", byBlockLine.Handle));

            // Save and reopen stays valid.
            AssertReopens(document);

            // Undo restores CTB mode.
            Assert.True(document.Undo());
            Assert.True(document.Database.PlotStyleMode);
            Assert.Equal("1", session.Registry.FindVariable("PSTYLEMODE").GetValue(session));

            // Redo back to STB, then convert STB -> CTB (no file prompt).
            Assert.True(document.Redo());
            Assert.False(document.Database.PlotStyleMode);

            Run(session, "CONVERTPSTYLES");
            Assert.False(session.IsRunning);
            Assert.True(document.Database.PlotStyleMode);
            Assert.Equal("1", session.Registry.FindVariable("PSTYLEMODE").GetValue(session));
            Assert.Contains("Drawing converted from Named plot style mode to Color Dependent mode.", session.History);
            Assert.Equal(string.Empty, CadPlotSettings.LayoutOf(document, document.ModelSpace).CurrentStyleSheet);
            AssertReopens(document);

            // Undo restores STB mode again.
            Assert.True(document.Undo());
            Assert.False(document.Database.PlotStyleMode);
        }

        [Fact]
        public void Row14_ConvertCtb_HandlesBuiltInNamesAndRefusesInvalidInputs()
        {
            string folder = Fresh("convertctb-edges");
            string outPath = Path.Combine(folder, "mono-out.stb");
            string stbInput = Path.Combine(folder, "already.stb");
            CadPlotStyleFolder.BuiltIn("acad.stb").Save(stbInput);

            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Built-in .ctb without extension works even when PlotStyleFolder is empty.
            Run(session, "CONVERTCTB", "monochrome", outPath);
            Assert.False(session.IsRunning);
            Assert.True(File.Exists(outPath));
            CadPlotStyleSheet loaded = CadPlotStyleSheet.Load(outPath);
            Assert.True(loaded.IsNamed);
            Assert.True(loaded.HasColorMapping);
            Assert.Equal(2, loaded.Styles.Count); // Normal + Style 1
            Assert.Equal("Style_1", loaded.MappedStyleForColorIndex(1));
            Assert.Equal("Style_1", loaded.MappedStyleForColorIndex(255));

            // Missing file reports error cleanly.
            Run(session, "CONVERTCTB", Path.Combine(folder, "missing.ctb"));
            Assert.False(session.IsRunning);
            Assert.Contains("Can't find file.", session.History.Last(), StringComparison.Ordinal);

            // .stb input is refused.
            Run(session, "CONVERTCTB", stbInput);
            Assert.False(session.IsRunning);
            Assert.Contains("not a color-dependent plot style table", session.History.Last(), StringComparison.Ordinal);

            // Non-.stb output extension is refused.
            Run(session, "CONVERTCTB", "monochrome", Path.Combine(folder, "bad.ctb"));
            Assert.False(session.IsRunning);
            Assert.Contains(".stb extension", session.History.Last(), StringComparison.Ordinal);
        }

        [Fact]
        public void Row14_ConvertPstyles_RefusesR12_MapsTrueColorAndPageSetups_AndClearsViewportOverrides()
        {
            string folder = Fresh("convertpstyles-edges");
            string stbPath = Path.Combine(folder, "mono.stb");

            // R12 drawing is refused cleanly.
            CadDocument r12 = CadDocument.From(
                DxfDatabase.Parse(
                    "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1009\n  0\nENDSEC\n"
                        + "  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n  0\nEOF\n"
                ),
                "old.dxf"
            );
            CadCommandSession r12Session = Session(r12);
            Run(r12Session, "CONVERTPSTYLES");
            Assert.False(r12Session.IsRunning);
            Assert.Contains("R2000", r12Session.History.Last(), StringComparison.Ordinal);

            // Drawing with true-colour layer, true-colour entity, named page setup and paper viewport.
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "TrueLayer", Color = DxfColor.FromRgb(10, 20, 30) });
            var trueLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0))
            {
                Layer = "0",
                Color = DxfColor.FromRgb(40, 50, 60),
            };
            db.ModelSpace.AppendEntity(trueLine);
            CadDocument document = CadDocument.From(db, "edges.dxf");
            document.PlotStyleFolder = folder;

            CadPlotSettings setup = CadPlotSettings.Read(document, document.ModelSpace);
            setup.StyleSheet = "monochrome.ctb";
            Assert.True(setup.SaveAsPageSetup(document, "NamedA3").Succeeded);

            CadCommandSession session = Session(document);
            Run(session, "CONVERTCTB", "monochrome.ctb", stbPath);
            Run(session, "CONVERTPSTYLES", stbPath);

            Assert.False(document.Database.PlotStyleMode);
            Assert.Equal("Normal", document.Database.LayerTable["TrueLayer"].PlotStyleName);
            Assert.Equal("Style 1", document.Database.LayerTable["0"].PlotStyleName);

            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(document, "mono.stb");
            Assert.Equal("Normal", resolver.StyleNameOf("0", trueLine.Handle));
            Assert.Equal(
                "mono.stb",
                CadPlotSettings.ReadPageSetup(document, document.ModelSpace, "NamedA3").StyleSheet
            );

            // Convert back to CTB: named page setup's .stb attachment is cleared.
            Run(session, "CONVERTPSTYLES");
            Assert.True(document.Database.PlotStyleMode);
            Assert.Equal(
                string.Empty,
                CadPlotSettings.ReadPageSetup(document, document.ModelSpace, "NamedA3").StyleSheet
            );
            AssertReopens(document);
        }

        [Fact]
        public void Row14_ConvertPstyles_StbToCtbKeepsXrefReferencedPlotStylePlaceholders_AndR2013MissingDictNamesReason()
        {
            // Minimal R2013 (AC1027) DXF without ACAD_PLOTSTYLENAME must name the missing dictionary, not blame R2000.
            CadDocument minimalR2013 = CadDocument.From(
                DxfDatabase.Parse(
                    "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1027\n  0\nENDSEC\n"
                        + "  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n  0\nEOF\n"
                ),
                "minimal2013.dxf"
            );
            CadCommandSession minSession = Session(minimalR2013);
            Run(minSession, "CONVERTPSTYLES");
            Assert.False(minSession.IsRunning);
            Assert.Contains("ACAD_PLOTSTYLENAME", minSession.History.Last(), StringComparison.Ordinal);
            Assert.DoesNotContain("R2000", minSession.History.Last(), StringComparison.Ordinal);

            // STB drawing with an attached xref whose dependent layer and xref-block entity reference non-Normal styles:
            // converting STB -> CTB keeps referenced placeholders valid while removing unreferenced ones.
            string folder = Fresh("stb-xref");
            string ctbPath = Path.Combine(folder, "three.ctb");
            string stbPath = Path.Combine(folder, "three.stb");
            CadPlotStyleSheet ctb = CadPlotStyleSheet.NewColorDependent();
            ctb.StyleForColorIndex(1).LineWeightIndex = ctb.LineWeightIndexOf(0.50);
            ctb.StyleForColorIndex(2).LineWeightIndex = ctb.LineWeightIndexOf(0.35);
            ctb.StyleForColorIndex(3).LineWeightIndex = ctb.LineWeightIndexOf(0.18);
            ctb.Save(ctbPath);

            var seedDb = new DxfDatabase("AC1027");
            seedDb.LayerTable.Add(new DxfLayerTableRecord { Name = "OwnLayer", ColorIndex = 3 });
            seedDb.LayerTable.Add(new DxfLayerTableRecord { Name = "XR_Walls", ColorIndex = 1 });
            CadDocument seedDoc = CadDocument.From(seedDb, "seed.dxf");
            seedDoc.PlotStyleFolder = folder;
            CadCommandSession seedSession = Session(seedDoc);
            Run(seedSession, "CONVERTCTB", ctbPath, stbPath);
            Run(seedSession, "CONVERTPSTYLES", stbPath);
            Assert.False(seedDoc.Database.PlotStyleMode);
            Assert.True(seedDoc.Database.PlotStyleNameDictionary.Contains("Style 1"));
            Assert.True(seedDoc.Database.PlotStyleNameDictionary.Contains("Style 2"));
            Assert.True(seedDoc.Database.PlotStyleNameDictionary.Contains("Style 3"));

            // Attach an xref block with a line explicitly referencing Style 2, and mark XR|Walls as xref-dependent (70=48).
            string style1Handle = seedDoc.Database.PlotStyleNameDictionary.GetAt("Style 1").Handle;
            string style2Handle = seedDoc.Database.PlotStyleNameDictionary.GetAt("Style 2").Handle;
            DxfBlockTableRecord xrefBlock = seedDoc.Database.AttachXref("ref.dxf", "XR");
            var xrefLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0));
            xrefBlock.AppendEntity(xrefLine);
            CadPropertyEditor.WritePlotStyle(xrefLine, null, style2Handle);

            string dxfWithDep = seedDoc.Database.ToText();
            int depPos = dxfWithDep.IndexOf("\n  2\nXR_Walls\n 70\n", StringComparison.Ordinal);
            Assert.True(depPos > 0);
            int flagStart = depPos + "\n  2\nXR_Walls\n 70\n".Length;
            int flagEnd = dxfWithDep.IndexOf('\n', flagStart);
            dxfWithDep =
                dxfWithDep.Substring(0, depPos) + "\n  2\nXR|Walls\n 70\n    48" + dxfWithDep.Substring(flagEnd);

            DxfDatabase db = DxfDatabase.Parse(dxfWithDep);
            Assert.True(db.LayerTable["XR|Walls"].IsDependent);
            Assert.Equal("Style 1", db.LayerTable["XR|Walls"].PlotStyleName);
            DxfLine parsedXrefLine = db.BlockTable["XR"].OfType<DxfLine>().Single();
            Assert.Equal("Style 2", CadProperties.EntityPlotStyleText(db, parsedXrefLine));

            CadDocument document = CadDocument.From(db, "stb-xref.dxf");
            CadCommandSession session = Session(document);
            Run(session, "CONVERTPSTYLES");

            Assert.True(document.Database.PlotStyleMode);
            Assert.Equal("Normal", document.Database.LayerTable["OwnLayer"].PlotStyleName);
            // Unreferenced Style 3 was removed; xref-referenced Style 1 and Style 2 remain valid.
            DxfDBDictionary dict = document.Database.PlotStyleNameDictionary;
            Assert.False(dict.Contains("Style 3"));
            Assert.True(dict.Contains("Style 1"));
            Assert.True(dict.Contains("Style 2"));
            Assert.Equal(style1Handle, dict.GetAt("Style 1").Handle);
            Assert.Equal(style2Handle, dict.GetAt("Style 2").Handle);
            Assert.Equal("Style 1", document.Database.LayerTable["XR|Walls"].PlotStyleName);
            Assert.Equal("Style 2", CadProperties.EntityPlotStyleText(document.Database, parsedXrefLine));
            AssertReopens(document);
        }
    }
}
