using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit 61 rows H3, H4, M4 and L3 (WBLOCK/-WBLOCK default format, overwrite prompt,
    /// entire-drawing preservation/purging, missing-block re-prompts; -INSERT file path handling, extension default,
    /// Xref redefine refusal, *name=file refusal, self-referencing block refusal, and duplicate block messages),
    /// matching AutoCAD 2021.
    /// </summary>
    public sealed class Audit61Ex61bWblockInsertTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-a61ex61b-" + Guid.NewGuid().ToString("N")
        );

        public Audit61Ex61bWblockInsertTests()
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

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private string CreateSourceDwg(string fileName, DxfUnits units, params string[] innerBlockNames)
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.Insunits = units;
            db.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)));

            foreach (string inner in innerBlockNames)
            {
                var record = new DxfBlockTableRecord { Name = inner };
                db.BlockTable.Add(record);
                record.AppendEntity(new DxfCircle(GeoPoint3.Origin, new GeoVector3(0, 0, 1), 2.0));
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(3.0, 0.0, 0.0), record));
            }

            string path = Path.Combine(_folder, fileName);
            CadDrawingFile.Save(db, path);
            return path;
        }

        private static DxfDatabase AddUnusedNamedPlotStyle(DxfDatabase source, string styleName)
        {
            source.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            string text = source.ToText().Replace("\r\n", "\n");
            string dictionary = source.PlotStyleNameDictionary.Handle;
            string normal = "  3\nNormal\n350\n" + source.PlotStyleNameDictionary.GetAt("Normal").Handle + "\n";
            text = text.Replace(normal, normal + "  3\n" + styleName + "\n350\nFF01\n");
            int end = text.LastIndexOf("  0\nENDSEC\n", StringComparison.Ordinal);
            text = text.Insert(
                end,
                "  0\nACDBPLACEHOLDER\n  5\nFF01\n102\n{ACAD_REACTORS\n330\n"
                    + dictionary
                    + "\n102\n}\n330\n"
                    + dictionary
                    + "\n"
            );
            return DxfDatabase.Parse(text);
        }

        [Fact]
        public void H3_DashWblock_DefaultsToDwgWithoutExtension()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)));
            CadDocument document = CadDocument.From(db, Path.Combine(_folder, "source.dwg"));
            string noExt = Path.Combine(_folder, "wb_noext");
            string expectedDwg = noExt + ".dwg";

            CadCommandSession session = Start(document, "-WBLOCK", noExt, "*");

            Assert.False(session.IsRunning);
            Assert.True(File.Exists(expectedDwg));
            Assert.False(File.Exists(noExt + ".dxf"));
            Assert.True(CadDrawingFile.IsDwg(expectedDwg));
        }

        [Fact]
        public void DashWblockOfTheWholeDrawing_WritesNoGroups()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var line = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0));
            db.ModelSpace.AppendEntity(line);
            var group = new DxfGroup("described", true);
            db.GroupDictionary.SetAt("NAMED", group);
            group.Append(line);
            CadDocument document = CadDocument.From(db, Path.Combine(_folder, "grouped.dwg"));
            string output = Path.Combine(_folder, "wb_groups.dwg");

            Run(Start(document), "-WBLOCK", output, "*");

            DxfDatabase written = DwgReader.Open(output);
            Assert.Single(written.ModelSpace);
            Assert.False(written.GroupDictionary?.Contains("NAMED") ?? false);
            Assert.True(document.Database.GroupDictionary.Contains("NAMED"));
        }

        [Fact]
        public void H3_DashWblock_OverwritePromptRejectsInvalidInputAndCancelsOnNo()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)));
            CadDocument document = CadDocument.From(db, Path.Combine(_folder, "source.dwg"));
            string noExt = Path.Combine(_folder, "wb_over_no");
            string expectedDwg = noExt + ".dwg";

            CadCommandSession session = Start(document, "-WBLOCK", noExt, "*");
            Assert.False(session.IsRunning);
            byte[] originalBytes = File.ReadAllBytes(expectedDwg);
            string expectedPrompt = expectedDwg + " already exists, do you want to replace it? [Yes/No] <N>:";

            int before = session.History.Count;
            Run(session, "-WBLOCK", noExt);
            Assert.Equal(expectedPrompt, session.PromptText);
            Run(session, "abc");
            Assert.Contains("Yes or No, please.", session.History.Skip(before));
            Assert.Equal(expectedPrompt, session.PromptText);
            Run(session, "N");
            Assert.False(session.IsRunning);
            Assert.Equal(originalBytes, File.ReadAllBytes(expectedDwg));
        }

        [Fact]
        public void H3_DashWblock_OverwritePromptReplacesOnYes()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)));
            CadDocument document = CadDocument.From(db, Path.Combine(_folder, "source.dwg"));
            string expectedDwg = Path.Combine(_folder, "wb_over_yes.dwg");

            CadCommandSession session = Start(document, "-WBLOCK", expectedDwg, "*");
            Assert.False(session.IsRunning);
            Assert.Single(DwgReader.Open(expectedDwg).ModelSpace.OfType<DxfLine>());

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(5, 5, 0)));
            Run(session, "-WBLOCK", expectedDwg);
            Assert.Equal(expectedDwg + " already exists, do you want to replace it? [Yes/No] <N>:", session.PromptText);
            Run(session, "Y", "*");
            Assert.False(session.IsRunning);
            Assert.Equal(2, DwgReader.Open(expectedDwg).ModelSpace.OfType<DxfLine>().Count());
        }

        [Fact]
        public void H3_DashWblock_Expert2SuppressesOverwritePrompt()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)));
            CadDocument document = CadDocument.From(db, Path.Combine(_folder, "source.dwg"));
            string expectedDwg = Path.Combine(_folder, "wb_over_expert.dwg");

            CadCommandSession session = Start(document, "-WBLOCK", expectedDwg, "*");
            Assert.False(session.IsRunning);
            Assert.Single(DwgReader.Open(expectedDwg).ModelSpace.OfType<DxfLine>());

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(5, 5, 0)));
            int before = session.History.Count;
            Run(session, "EXPERT", "2");
            Run(session, "-WBLOCK", expectedDwg, "*");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History.Skip(before), line => line.Contains("already exists"));
            Assert.Equal(2, DwgReader.Open(expectedDwg).ModelSpace.OfType<DxfLine>().Count());
        }

        [Fact]
        public void H3_DashWblockStar_PreservesHeaderVariablesAndPaperSpace()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.Insunits = DxfUnits.Millimeters;
            db.Measurement = DxfMeasurementValue.English;
            db.Lunits = 4;
            db.Luprec = 3;
            db.Ltscale = 2.5;
            db.Insbase = new GeoPoint3(10.0, 20.0, 0.0);
            db.LayerTable.Add(
                new DxfLayerTableRecord { Name = "L_USED", Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1) }
            );
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_CURR_EMPTY" });
            db.Clayer = "L_CURR_EMPTY";
            db.ModelSpace.AppendEntity(
                new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)) { Layer = "L_USED" }
            );
            db.PaperSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5.0, 5.0, 0.0)) { Layer = "0" });

            CadDocument document = CadDocument.From(db, Path.Combine(_folder, "header.dwg"));
            string outputDwg = Path.Combine(_folder, "wb_header.dwg");

            CadCommandSession session = Start(document, "-WBLOCK", outputDwg, "*");

            Assert.False(session.IsRunning);
            DxfDatabase written = DwgReader.Open(outputDwg);
            Assert.Equal(DxfUnits.Millimeters, written.Insunits);
            Assert.Equal(DxfMeasurementValue.English, written.Measurement);
            Assert.Equal(4, written.Lunits);
            Assert.Equal(3, written.Luprec);
            Assert.Equal(2.5, written.Ltscale, 9);
            Near(new GeoPoint3(10.0, 20.0, 0.0), written.Insbase);
            Assert.Equal("L_CURR_EMPTY", written.Clayer);
            Assert.True(written.LayerTable.Has("L_USED"));
            Assert.True(written.LayerTable.Has("L_CURR_EMPTY"));
            Assert.Single(written.ModelSpace.OfType<DxfLine>());
            Assert.Single(written.PaperSpace.OfType<DxfLine>());
        }

        [Fact]
        public void H3_DashWblockStar_KeepsUnusedDimStyle_AndDropsUnusedSymbolsRegappsAndDictionaryStyles()
        {
            // Measured in AutoCAD 2021 accoreconsole:
            // -WBLOCK * keeps unused DimStyle (DS=Y) and drops unused Layer (LU=N), nested Blocks (BO=N, BN=N),
            // TextStyle (ST=N), Linetype (LT=N), empty Group (G=N), RegApp (APP=N), MlineStyle (ML_UNUSED),
            // TableStyle (TS_UNUSED), MLeaderStyle (MLS_UNUSED), and PlotStyle (PS_UNUSED in STB drawing).
            DxfDatabase db = AddUnusedNamedPlotStyle(CadTemplate.CreateMetric(), "PS_UNUSED");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_USED" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_UNUSED" });
            db.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "LT_UNUSED" });
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "ST_UNUSED" });
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "DS_UNUSED" });

            var nestedBlock = new DxfBlockTableRecord { Name = "B_NESTED" };
            db.BlockTable.Add(nestedBlock);
            nestedBlock.AppendEntity(new DxfCircle(GeoPoint3.Origin, new GeoVector3(0, 0, 1), 1.0));
            var outerBlock = new DxfBlockTableRecord { Name = "B_OUTER" };
            db.BlockTable.Add(outerBlock);
            outerBlock.AppendEntity(new DxfBlockReference(GeoPoint3.Origin, nestedBlock));

            db.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            db.AddMlineStyle("ML_UNUSED", new DxfMlineStyleSettings());
            db.ModelSpace.AppendEntity(
                new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)) { Layer = "L_USED" }
            );

            CadDocument document = CadDocument.From(db, Path.Combine(_folder, "purge_star.dwg"));
            Assert.True(CadTableStyleEditor.Add(document, "TS_UNUSED", null).Succeeded);
            Assert.True(CadMLeaderStyleEditor.AddStandard(document).Succeeded);
            Assert.True(CadMLeaderStyleEditor.Add(document, "MLS_UNUSED", "Standard").Succeeded);

            // Empty group and unused regapp.
            CadCommandSession session = Start(document, "(regapp \"APP_UNUSED\")");
            document.Database.GroupDictionary.SetAt("G_EMPTY", new DxfGroup("empty group", true));

            string outputDwg = Path.Combine(_folder, "wb_purged.dwg");
            Run(session, "-WBLOCK", outputDwg, "*");
            Assert.False(session.IsRunning);

            DxfDatabase written = DwgReader.Open(outputDwg);

            // Dimension styles are kept by AutoCAD 2021 -WBLOCK *.
            Assert.True(written.DimStyleTable.Has("DS_UNUSED"));

            // Used layer kept; unused layer, linetype, text style, nested blocks and empty group dropped.
            Assert.True(written.LayerTable.Has("L_USED"));
            Assert.False(written.LayerTable.Has("L_UNUSED"));
            Assert.False(written.LinetypeTable.Has("LT_UNUSED"));
            Assert.False(written.TextStyleTable.Has("ST_UNUSED"));
            Assert.False(written.BlockTable.Has("B_OUTER"));
            Assert.False(written.BlockTable.Has("B_NESTED"));
            Assert.False(written.GroupDictionary.Contains("G_EMPTY"));

            // Unused mline, table, multileader and plot styles are dropped.
            Assert.False(written.MLStyleDictionary.Contains("ML_UNUSED"));
            Assert.False(written.TableStyleDictionary.Contains("TS_UNUSED"));
            Assert.False(written.MLeaderStyleDictionary.Contains("MLS_UNUSED"));
            Assert.False(written.PlotStyleNameDictionary.Contains("PS_UNUSED"));

            // Unused regapp is dropped.
            CadCommandSession inspect = Start(
                CadDocument.From(written, outputDwg),
                "(tblsearch \"APPID\" \"APP_UNUSED\")"
            );
            Assert.Equal("nil", inspect.History.Last());
        }

        [Fact]
        public void M4_DashWblock_RepromptsOnMissingBlockEqualsMissingBlockAndXrefBlock()
        {
            string xrefPath = CreateSourceDwg("xref_src.dwg", DxfUnits.Millimeters);
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host.dwg"));
            document.Database.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)));
            CadCommandSession session = Start(document, "-XREF", "A", "X_REF=" + xrefPath, P(0, 0), "1", "1", "0");

            const string BlockPrompt =
                "Enter name of existing block or [= (block=output file)/* (whole drawing)] <define new drawing>:";

            // 1. Nonexistent block name prints not found and re-prompts, then accepts *.
            string out1 = Path.Combine(_folder, "wb_bad.dwg");
            int before = session.History.Count;
            Run(session, "-WBLOCK", out1, "NO_SUCH_BLOCK");
            Assert.True(session.IsRunning);
            Assert.Contains("Block \"NO_SUCH_BLOCK\" not found.", session.History.Skip(before));
            Assert.Equal(BlockPrompt, session.PromptText);
            Run(session, "*");
            Assert.False(session.IsRunning);
            Assert.True(File.Exists(out1));

            // 2. "=" with no matching block prints not found and re-prompts, then accepts *.
            string out2 = Path.Combine(_folder, "wb_missing_eq.dwg");
            before = session.History.Count;
            Run(session, "-WBLOCK", out2, "=");
            Assert.True(session.IsRunning);
            Assert.Contains("Block \"wb_missing_eq\" not found.", session.History.Skip(before));
            Assert.Equal(BlockPrompt, session.PromptText);
            Run(session, "*");
            Assert.False(session.IsRunning);
            Assert.True(File.Exists(out2));

            // 3. Externally referenced block prints Cannot WBLOCK externally referenced block. and re-prompts.
            string out3 = Path.Combine(_folder, "wb_xref.dwg");
            before = session.History.Count;
            Run(session, "-WBLOCK", out3, "X_REF");
            Assert.True(session.IsRunning);
            Assert.Contains("Cannot WBLOCK externally referenced block.", session.History.Skip(before));
            Assert.Equal(BlockPrompt, session.PromptText);
            Run(session, "*");
            Assert.False(session.IsRunning);
            Assert.True(File.Exists(out3));
        }

        [Fact]
        public void H4a_DashInsertDwgPathWithoutEquals_ReusesExistingLocalBlockWithoutRedefinePrompt()
        {
            string insSrc = CreateSourceDwg("ins_src.dwg", DxfUnits.Inches, "B_INNER");
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host_a.dwg"));
            CadCommandSession session = Start(document, "ATTREQ", "0");

            Run(session, "-INSERT", insSrc, P(0, 0), "1", "1", "0");
            Assert.False(session.IsRunning);
            Assert.True(document.Database.BlockTable.Has("ins_src"));

            int before = session.History.Count;
            Run(session, "-INSERT", insSrc);
            Assert.DoesNotContain(session.History.Skip(before), line => line.Contains("Redefine"));
            Assert.Equal(
                "Specify insertion point or [Basepoint/Scale/X/Y/Z/Rotate/Explode/REpeat]:",
                session.PromptText
            );
            Run(session, P(50, 0), "1", "1", "0");
            Assert.False(session.IsRunning);
            Assert.Equal(2, All<DxfBlockReference>(document.ModelSpace).Count(r => r.Name == "ins_src"));
        }

        [Fact]
        public void H4b_DashInsertAliasEqualsPathWithoutExtension_DefaultsToDwg()
        {
            CreateSourceDwg("ins_noext.dwg", DxfUnits.Inches, "B_INNER");
            string insSrcNoExt = Path.Combine(_folder, "ins_noext");
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host_b.dwg"));
            CadCommandSession session = Start(document, "ATTREQ", "0");

            Run(session, "-INSERT", "MYALIAS=" + insSrcNoExt, P(100, 0), "1", "1", "0");

            Assert.False(session.IsRunning);
            Assert.True(document.Database.BlockTable.Has("MYALIAS"));
            Assert.Single(All<DxfBlockReference>(document.ModelSpace), r => r.Name == "MYALIAS");
        }

        [Fact]
        public void H4c_DashInsertNameEqualsFileOnXref_PromptsRedefine_ExitsOnNo_AndRefusesOnYes()
        {
            string insSrc = CreateSourceDwg("ins_xref.dwg", DxfUnits.Inches, "B_INNER");
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host_c.dwg"));
            CadCommandSession session = Start(document, "ATTREQ", "0");

            Run(session, "-XREF", "A", "X_TEST=" + insSrc, P(200, 0), "1", "1", "0");
            int countBefore = All<DxfBlockReference>(document.ModelSpace).Count;

            Run(session, "-INSERT", "X_TEST=" + insSrc);
            Assert.Equal("Block \"X_TEST\" already exists. Redefine it? [Yes/No] <N>:", session.PromptText);
            Run(session, "N");
            Assert.False(session.IsRunning);
            Assert.Equal(countBefore, All<DxfBlockReference>(document.ModelSpace).Count);

            int before = session.History.Count;
            Run(session, "-INSERT", "X_TEST=" + insSrc, "Y");
            Assert.False(session.IsRunning);
            Assert.Contains("** Error: Cannot redefine Xrefs or their dependents.", session.History.Skip(before));
            Assert.True(document.Database.BlockTable["X_TEST"].IsFromExternalReference);
            Assert.Equal(countBefore, All<DxfBlockReference>(document.ModelSpace).Count);
        }

        [Fact]
        public void H4d_DashInsertStarNameEqualsFile_RefusesWithTwoLineError()
        {
            string insSrc = CreateSourceDwg("ins_star.dwg", DxfUnits.Millimeters);
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host_d.dwg"));
            CadCommandSession session = Start(document);

            int before = session.History.Count;
            Run(session, "-INSERT", "*NEWEXP=" + insSrc);
            Assert.False(session.IsRunning);
            Assert.Contains("** Error: You may not explode blocks using the", session.History.Skip(before));
            Assert.Contains("\"block name=file name\" syntax.", session.History.Skip(before));
            Assert.False(document.Database.BlockTable.Has("NEWEXP"));

            // Empty right-hand side (*name=) is refused the same way.
            before = session.History.Count;
            Run(session, "-INSERT", "*EMPTY=");
            Assert.False(session.IsRunning);
            Assert.Contains("** Error: You may not explode blocks using the", session.History.Skip(before));
            Assert.Contains("\"block name=file name\" syntax.", session.History.Skip(before));
        }

        [Fact]
        public void H4e_DashInsertFileContainingTargetBlockName_RefusesSelfReference()
        {
            string insSrc = CreateSourceDwg("ins_src_e.dwg", DxfUnits.Inches, "B_INNER");
            string sameBlk = CreateSourceDwg("ins_sameblk.dwg", DxfUnits.Millimeters, "ins_sameblk");
            CadDocument fresh = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "fresh_e.dwg"));
            CadCommandSession session = Start(fresh);

            // New block name=file when file defines that block.
            int before = session.History.Count;
            Run(session, "-INSERT", "B_INNER=" + insSrc);
            Assert.False(session.IsRunning);
            Assert.Contains("Block B_INNER references itself", session.History.Skip(before));
            Assert.Contains("*Invalid*", session.History.Skip(before));
            Assert.False(fresh.Database.BlockTable.Has("B_INNER"));

            // Redefining an existing block name=file when file also defines that block.
            var existingInner = new DxfBlockTableRecord { Name = "B_INNER" };
            fresh.Database.BlockTable.Add(existingInner);
            existingInner.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(99.0, 0.0, 0.0)));
            before = session.History.Count;
            Run(session, "-INSERT", "B_INNER=" + insSrc, "Y");
            Assert.False(session.IsRunning);
            Assert.Contains("Block B_INNER references itself", session.History.Skip(before));
            Assert.Contains("*Invalid*", session.History.Skip(before));
            Assert.IsType<DxfLine>(Assert.Single(fresh.Database.BlockTable["B_INNER"]));

            // Path without "=" when file defines a block matching its stem.
            before = session.History.Count;
            Run(session, "-INSERT", sameBlk);
            Assert.False(session.IsRunning);
            Assert.Contains("Block ins_sameblk references itself", session.History.Skip(before));
            Assert.Contains("*Invalid*", session.History.Skip(before));
            Assert.False(fresh.Database.BlockTable.Has("ins_sameblk"));
        }

        [Fact]
        public void L3_DashInsertDwgFile_PrintsDuplicateDefinitionOfBlockIgnoredMessage()
        {
            string insSrc = CreateSourceDwg("dup_src.dwg", DxfUnits.Millimeters, "B_INNER", "B_EXTRA");

            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host_dup.dwg"));
            var ownInner = new DxfBlockTableRecord { Name = "B_INNER" };
            document.Database.BlockTable.Add(ownInner);
            ownInner.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(50.0, 0.0, 0.0)));

            CadCommandSession session = Start(document);

            // Initial insert prints "Duplicate definition of block B_INNER  ignored." (two spaces before ignored.).
            int before = session.History.Count;
            Run(session, "-INSERT", insSrc, P(0, 0), "1", "1", "0");
            Assert.False(session.IsRunning);
            Assert.Contains("Duplicate definition of block B_INNER  ignored.", session.History.Skip(before));
            Assert.DoesNotContain("Duplicate definition of block B_EXTRA  ignored.", session.History.Skip(before));
            Assert.IsType<DxfLine>(Assert.Single(document.Database.BlockTable["B_INNER"]));

            // Redefine prints duplicate messages for both B_INNER and B_EXTRA before Block "dup_src" redefined.
            before = session.History.Count;
            Run(session, "-INSERT", "dup_src=" + insSrc, "Y", P(20, 0), "1", "1", "0");
            Assert.False(session.IsRunning);
            string[] lines = session.History.Skip(before).ToArray();
            int dupInner = Array.IndexOf(lines, "Duplicate definition of block B_INNER  ignored.");
            int dupExtra = Array.IndexOf(lines, "Duplicate definition of block B_EXTRA  ignored.");
            int redefined = Array.IndexOf(lines, "Block \"dup_src\" redefined");
            Assert.True(dupInner >= 0, string.Join("\n", lines));
            Assert.True(dupExtra > dupInner, string.Join("\n", lines));
            Assert.True(redefined > dupExtra, string.Join("\n", lines));
        }
    }
}
