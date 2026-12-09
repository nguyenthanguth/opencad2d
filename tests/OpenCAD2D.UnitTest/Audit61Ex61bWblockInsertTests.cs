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

        [Fact]
        public void H3_DashWblock_DefaultsToDwg_PromptsOnOverwrite_AndPreservesPaperSpaceHeaderWhilePurgingUnused()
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
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_UNUSED" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_CURR_EMPTY" });
            db.Clayer = "L_CURR_EMPTY";

            var unusedBlock = new DxfBlockTableRecord { Name = "B_UNUSED" };
            db.BlockTable.Add(unusedBlock);
            unusedBlock.AppendEntity(new DxfCircle(GeoPoint3.Origin, new GeoVector3(0, 0, 1), 2.0));

            db.ModelSpace.AppendEntity(
                new DxfLine(GeoPoint3.Origin, new GeoPoint3(10.0, 0.0, 0.0)) { Layer = "L_USED" }
            );
            db.PaperSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5.0, 5.0, 0.0)) { Layer = "0" });

            CadDocument document = CadDocument.From(db, Path.Combine(_folder, "source.dwg"));
            string noExt = Path.Combine(_folder, "wb_noext");
            string expectedDwg = noExt + ".dwg";

            // 1. Default format without extension is .dwg, not .dxf.
            CadCommandSession session = Start(document, "-WBLOCK", noExt, "*");
            Assert.False(session.IsRunning);
            Assert.True(File.Exists(expectedDwg));
            Assert.False(File.Exists(noExt + ".dxf"));
            Assert.True(CadDrawingFile.IsDwg(expectedDwg));

            // 2. -WBLOCK * preserves header settings, Paper Space entities, and current layer, while purging unused symbols.
            DxfDatabase written = DwgReader.Open(expectedDwg);
            Assert.Equal(DxfUnits.Millimeters, written.Insunits);
            Assert.Equal(DxfMeasurementValue.English, written.Measurement);
            Assert.Equal(4, written.Lunits);
            Assert.Equal(3, written.Luprec);
            Assert.Equal(2.5, written.Ltscale, 9);
            Near(new GeoPoint3(10.0, 20.0, 0.0), written.Insbase);
            Assert.Equal("L_CURR_EMPTY", written.Clayer);
            Assert.True(written.LayerTable.Has("L_USED"));
            Assert.True(written.LayerTable.Has("L_CURR_EMPTY"));
            Assert.False(written.LayerTable.Has("L_UNUSED"));
            Assert.False(written.BlockTable.Has("B_UNUSED"));
            Assert.Single(written.ModelSpace.OfType<DxfLine>());
            Assert.Single(written.PaperSpace.OfType<DxfLine>());

            // 3. Existing file prompts to replace, rejects invalid text with "Yes or No, please.", cancels on N, replaces on Y.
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

            // Answering Yes replaces the file.
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(5, 5, 0)) { Layer = "L_USED" }
            );
            Run(session, "-WBLOCK", expectedDwg, "Y", "*");
            Assert.False(session.IsRunning);
            Assert.Equal(2, DwgReader.Open(expectedDwg).ModelSpace.OfType<DxfLine>().Count());

            // EXPERT >= 2 suppresses the overwrite prompt.
            Run(session, "EXPERT", "2");
            Run(session, "-WBLOCK", expectedDwg, "*");
            Assert.False(session.IsRunning);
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
        public void H4_DashInsertDwgFile_MatchesAllFiveAutoCad2021Behaviours()
        {
            string insSrc = CreateSourceDwg("ins_src.dwg", DxfUnits.Inches, "B_INNER");
            string insSrcNoExt = Path.Combine(_folder, "ins_src");
            string sameBlk = CreateSourceDwg("ins_sameblk.dwg", DxfUnits.Millimeters, "ins_sameblk");

            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host.dwg"));
            CadCommandSession session = Start(document, "ATTREQ", "0");

            // (a) First -INSERT path imports block; second -INSERT path without "=" uses local block without asking Redefine.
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

            // (b) Missing extension on right-hand side of "=" defaults to .dwg.
            Run(session, "-INSERT", "MYALIAS=" + insSrcNoExt, P(100, 0), "1", "1", "0");
            Assert.False(session.IsRunning);
            Assert.True(document.Database.BlockTable.Has("MYALIAS"));

            // (c) name=file when name is an Xref asks Redefine; N exits without placing; Y prints error and leaves Xref intact.
            Run(session, "-XREF", "A", "X_TEST=" + insSrc, P(200, 0), "1", "1", "0");
            int countBeforeXrefInsert = All<DxfBlockReference>(document.ModelSpace).Count;

            Run(session, "-INSERT", "X_TEST=" + insSrc);
            Assert.Equal("Block \"X_TEST\" already exists. Redefine it? [Yes/No] <N>:", session.PromptText);
            Run(session, "N");
            Assert.False(session.IsRunning);
            Assert.Equal(countBeforeXrefInsert, All<DxfBlockReference>(document.ModelSpace).Count);

            before = session.History.Count;
            Run(session, "-INSERT", "X_TEST=" + insSrc, "Y");
            Assert.False(session.IsRunning);
            Assert.Contains("** Error: Cannot redefine Xrefs or their dependents.", session.History.Skip(before));
            Assert.True(document.Database.BlockTable["X_TEST"].IsFromExternalReference);
            Assert.Equal(countBeforeXrefInsert, All<DxfBlockReference>(document.ModelSpace).Count);

            // (d) *name=file (and *name=) is refused with AutoCAD's two-line error.
            before = session.History.Count;
            Run(session, "-INSERT", "*NEWEXP=" + insSrc);
            Assert.False(session.IsRunning);
            Assert.Contains("** Error: You may not explode blocks using the", session.History.Skip(before));
            Assert.Contains("\"block name=file name\" syntax.", session.History.Skip(before));
            Assert.False(document.Database.BlockTable.Has("NEWEXP"));

            // (e) name=file when file contains a block named name (both new and redefine) is refused as self-referencing.
            CadDocument fresh = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "fresh.dwg"));
            CadCommandSession freshSession = Start(fresh);
            before = freshSession.History.Count;
            Run(freshSession, "-INSERT", "B_INNER=" + insSrc);
            Assert.False(freshSession.IsRunning);
            Assert.Contains("Block B_INNER references itself", freshSession.History.Skip(before));
            Assert.Contains("*Invalid*", freshSession.History.Skip(before));
            Assert.False(fresh.Database.BlockTable.Has("B_INNER"));

            // Also when host already has B_INNER and user answers Y to Redefine.
            var existingInner = new DxfBlockTableRecord { Name = "B_INNER" };
            fresh.Database.BlockTable.Add(existingInner);
            existingInner.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(99.0, 0.0, 0.0)));
            before = freshSession.History.Count;
            Run(freshSession, "-INSERT", "B_INNER=" + insSrc, "Y");
            Assert.False(freshSession.IsRunning);
            Assert.Contains("Block B_INNER references itself", freshSession.History.Skip(before));
            Assert.Contains("*Invalid*", freshSession.History.Skip(before));
            Assert.IsType<DxfLine>(Assert.Single(fresh.Database.BlockTable["B_INNER"]));

            // And without "=" when file contains a block matching its stem.
            before = freshSession.History.Count;
            Run(freshSession, "-INSERT", sameBlk);
            Assert.False(freshSession.IsRunning);
            Assert.Contains("Block ins_sameblk references itself", freshSession.History.Skip(before));
            Assert.Contains("*Invalid*", freshSession.History.Skip(before));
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
