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
    /// Audit44 xref fixes (rows 2, 3, 9, 11, 15) matched against headless AutoCAD 2021 (accoreconsole R.47.0.0):
    /// VISRETAIN registration, -XREF Unload DXF group 71=1 persistence, -RENAME Block on xrefs and dependent symbols,
    /// -XBIND exiting after one bind/no-match, and XREFTYPE/XLOADCTL/XEDIT with REFEDIT honouring XEDIT 0.
    /// </summary>
    public class XrefAudit44Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "xrefaudit44-" + Guid.NewGuid().ToString("N")
        );

        public XrefAudit44Tests()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "xref"));
            Directory.CreateDirectory(Path.Combine(_folder, "plans"));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private string WriteXrefSource(string fileName = "xref_src.dxf", bool xedit = true)
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.XrefEditEnabled = xedit;

            var dash = new DxfLinetypeTableRecord
            {
                Name = "XDASH",
                AsciiDescription = "Dashed __ __",
                NumDashes = 2,
            };
            dash.SetDashLengthAt(0, 6.0);
            dash.SetDashLengthAt(1, -3.0);
            db.LinetypeTable.Add(dash);

            db.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "XLAY1",
                    ColorIndex = 1,
                    LinetypeName = "XDASH",
                }
            );
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "XLAY2", ColorIndex = 3 });
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "XSTY", FileName = "arial.ttf" });
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "XDIM", Dimtxt = 4.0 });

            var blk = new DxfBlockTableRecord { Name = "XBLK" };
            db.BlockTable.Add(blk);
            blk.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)) { Layer = "XLAY1" });

            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "XLAY1" }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)) { Layer = "XLAY2" }
            );

            string path = Path.Combine(_folder, "xref", fileName);
            db.Save(path);
            return path;
        }

        private CadDocument HostDocument(string fileName = "host.dxf")
        {
            string path = Path.Combine(_folder, "plans", fileName);
            CadTemplate.CreateMetric().Save(path);
            return CadDocument.Open(path);
        }

        [Fact]
        public void Row2_Visretain_IsRegistered_ReadAndSetFromCommandLineAndLisp_AndControlsReload()
        {
            string source = WriteXrefSource();
            CadDocument document = HostDocument();
            CadCommandSession session = Session(document);

            Assert.NotNull(session.Registry.FindVariable("VISRETAIN"));
            Assert.Equal("1", session.Registry.FindVariable("VISRETAIN").GetValue(session));
            Assert.Equal("1", RunLisp(session, "(getvar \"VISRETAIN\")"));

            // AutoCAD 2021 rejects -1 and 2 with "Requires 0 or 1 only."
            Run(session, "VISRETAIN", "2");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Assert.Equal("Enter new value for VISRETAIN <1>:", session.PromptText);
            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.Visretain);
            Assert.Equal("0", RunLisp(session, "(getvar \"VISRETAIN\")"));
            Assert.Equal("70=0", Header(document, "$VISRETAIN"));

            // Undo restores previous header value, Redo reapplies it.
            Assert.True(document.Undo());
            Assert.True(document.Database.Visretain);
            Assert.True(document.Redo());
            Assert.False(document.Database.Visretain);

            // LISP setvar accepts 0/1 and rejects out-of-range.
            Assert.Equal("1", RunLisp(session, "(setvar \"VISRETAIN\" 1)"));
            Assert.True(document.Database.Visretain);
            Assert.Contains(
                "rejected",
                RunLisp(session, "(vl-catch-all-error-message (vl-catch-all-apply 'setvar '(\"VISRETAIN\" 2)))")
            );

            // End-to-end reload: VISRETAIN=1 keeps override color 5, VISRETAIN=0 resets to 1.
            Run(session, "-XREF", "A", source, P(0, 0), Enter, Enter, Enter);
            Run(session, "-LAYER", "C", "5", "xref_src|XLAY1", Enter);
            Assert.Equal(5, document.Database.LayerTable["xref_src|XLAY1"].ColorIndex);

            Run(session, "-XREF", "R", "xref_src");
            Assert.Equal(5, document.Database.LayerTable["xref_src|XLAY1"].ColorIndex);

            Run(session, "VISRETAIN", "0");
            Run(session, "-XREF", "R", "xref_src");
            Assert.Equal(1, document.Database.LayerTable["xref_src|XLAY1"].ColorIndex);
        }

        [Fact]
        public void Row3_MinusXrefUnload_WritesGroup71OnBlock_PersistsThroughDxfAndDwgSaveReopen_AndReloadClearsIt()
        {
            string source = WriteXrefSource();
            CadDocument document = HostDocument();
            CadCommandSession session = Session(document);

            Run(session, "-XREF", "O", "XOVER=" + source, P(0, 0), Enter, Enter, Enter);
            Assert.False(document.Xrefs.IsUnloaded("XOVER"));
            Assert.NotEmpty(document.GetDisplay(document.ModelSpace).Items);

            Run(session, "-XREF", "U", "XOVER");
            Assert.True(document.Xrefs.IsUnloaded("XOVER"));
            Assert.Equal("1", BlockGroup(document.Database, "XOVER", 71));
            Assert.Equal("12", BlockGroup(document.Database, "XOVER", 70));

            // Save DXF and reopen: unloaded status and group 71=1 persist.
            string dxfPath = Path.Combine(_folder, "plans", "unloaded.dxf");
            document.SaveAs(dxfPath);
            CadDocument reopenedDxf = CadDocument.Open(dxfPath);
            Assert.True(reopenedDxf.Xrefs.IsUnloaded("XOVER"));
            Assert.Equal("1", BlockGroup(reopenedDxf.Database, "XOVER", 71));
            CadExternalReference row = Assert.Single(reopenedDxf.Xrefs.GetReferences(), r => r.Name == "XOVER");
            Assert.Equal(CadReferenceStatus.Unloaded, row.Status);
            Assert.Empty(reopenedDxf.GetDisplay(reopenedDxf.ModelSpace).Items);

            // Reload on reopened drawing removes group 71 and restores geometry; Undo brings 71=1 back.
            CadCommandSession reopenedSession = Session(reopenedDxf);
            Run(reopenedSession, "-XREF", "R", "XOVER");
            Assert.False(reopenedDxf.Xrefs.IsUnloaded("XOVER"));
            Assert.Null(BlockGroup(reopenedDxf.Database, "XOVER", 71));
            Assert.Equal("44", BlockGroup(reopenedDxf.Database, "XOVER", 70));
            Assert.NotEmpty(reopenedDxf.GetDisplay(reopenedDxf.ModelSpace).Items);

            Assert.True(reopenedDxf.Undo());
            Assert.True(reopenedDxf.Xrefs.IsUnloaded("XOVER"));
            Assert.Equal("1", BlockGroup(reopenedDxf.Database, "XOVER", 71));

            // Save DWG and reopen: unloaded status persists through DWG round-trip as well.
            string dwgPath = Path.Combine(_folder, "plans", "unloaded.dwg");
            document.SaveAs(dwgPath);
            CadDocument reopenedDwg = CadDocument.Open(dwgPath);
            Assert.True(reopenedDwg.Xrefs.IsUnloaded("XOVER"));
            Assert.Equal("1", BlockGroup(reopenedDwg.Database, "XOVER", 71));
        }

        [Fact]
        public void Row9_MinusRenameBlock_RenamesXref_PrintsCaution_AndRenamesDependentSymbols()
        {
            string source = WriteXrefSource();
            CadDocument document = HostDocument();
            CadCommandSession session = Session(document);

            Run(session, "-XREF", "A", source, P(0, 0), Enter, Enter, Enter);
            Assert.True(document.Database.LayerTable.Has("xref_src|XLAY1"));
            Assert.True(document.Database.LinetypeTable.Has("xref_src|XDASH"));
            Assert.Equal("xref_src|XDASH", document.Database.LayerTable["xref_src|XLAY1"].LinetypeName);

            Run(session, "-RENAME", "B", "xref_src", "XREN");

            Assert.False(session.IsRunning);
            Assert.Contains("Caution! \"xref_src\" is an externally referenced block.", session.History);
            Assert.Contains("Renaming it will also rename its dependent symbols.", session.History);

            Assert.True(document.Database.BlockTable.Has("XREN"));
            Assert.False(document.Database.BlockTable.Has("xref_src"));
            Assert.True(document.Database.BlockTable["XREN"].IsFromExternalReference);

            DxfBlockReference insert = Assert.Single(document.Database.ModelSpace.OfType<DxfBlockReference>());
            Assert.Equal("XREN", insert.Name);

            Assert.True(document.Database.LayerTable.Has("XREN|XLAY1"));
            Assert.True(document.Database.LayerTable.Has("XREN|XLAY2"));
            Assert.False(document.Database.LayerTable.Has("xref_src|XLAY1"));
            Assert.True(document.Database.LayerTable["XREN|XLAY1"].IsDependent);
            Assert.True(document.Database.LayerTable["XREN|XLAY1"].IsResolved);
            Assert.True(document.Database.LinetypeTable.Has("XREN|XDASH"));
            Assert.False(document.Database.LinetypeTable.Has("xref_src|XDASH"));
            Assert.Equal("XREN|XDASH", document.Database.LayerTable["XREN|XLAY1"].LinetypeName);
            Assert.Contains(document.Xrefs.GetDependentBlocks(), b => b.Name == "XREN|XBLK");
            AssertReopens(document);

            Assert.True(document.Undo());
            Assert.True(document.Database.BlockTable.Has("xref_src"));
            Assert.True(document.Database.LayerTable.Has("xref_src|XLAY1"));
            Assert.False(document.Database.LayerTable.Has("XREN|XLAY1"));

            Assert.True(document.Redo());
            Assert.True(document.Database.BlockTable.Has("XREN"));
            Assert.True(document.Database.LayerTable.Has("XREN|XLAY1"));
        }

        [Fact]
        public void Row9_MinusRenameBlock_RenamesUnloadedXref_PreservesUnloadedState_AndRefusesConflict()
        {
            string source = WriteXrefSource();
            CadDocument document = HostDocument();
            CadCommandSession session = Session(document);

            Run(session, "-XREF", "A", "XTEST=" + source, P(0, 0), Enter, Enter, Enter);
            Run(session, "-XREF", "U", "XTEST");
            Assert.True(document.Xrefs.IsUnloaded("XTEST"));

            Run(session, "-RENAME", "B", "XTEST", "XTEST2");

            Assert.False(session.IsRunning);
            Assert.Contains("Caution! \"XTEST\" is an externally referenced block.", session.History);
            Assert.True(document.Database.BlockTable.Has("XTEST2"));
            Assert.True(document.Xrefs.IsUnloaded("XTEST2"));
            Assert.False(document.Xrefs.IsUnloaded("XTEST"));
            Assert.Equal("1", BlockGroup(document.Database, "XTEST2", 71));
            Assert.True(document.Database.LayerTable.Has("XTEST2|XLAY1"));
            Assert.False(document.Database.LayerTable["XTEST2|XLAY1"].IsResolved);

            // Conflict against existing xref block ends with *Invalid*.
            Run(session, "-XREF", "A", source, P(20, 0), Enter, Enter, Enter);
            Run(session, "-RENAME", "B", "xref_src", "XTEST2");
            Assert.Contains("Caution! \"xref_src\" is an externally referenced block.", session.History);
            Assert.Contains("A block named \"XTEST2\" already exists.", session.History);
            Assert.Contains("*Invalid*", session.History);
            Assert.False(session.IsRunning);
            Assert.True(document.Database.BlockTable.Has("xref_src"));
        }

        [Fact]
        public void Row9_MinusRenameBlock_RenamesInjectedDependentStyleDimstyleAndBlockRecords()
        {
            string source = WriteXrefSource();
            CadDocument initial = HostDocument("host_dep.dxf");
            CadCommandSession initialSession = Session(initial);

            Run(initialSession, "-XREF", "A", source, P(0, 0), Enter, Enter, Enter);

            // Seed temporary STYLE, DIMSTYLE and BLOCK records so their handles/markers are valid, then rewrite them in the
            // saved DXF as AutoCAD-style dependent xref_src|* records with group 70 = 48.
            initial.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord { Name = "TMP_XSTY", FileName = "arial.ttf" }
            );
            initial.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "TMP_XDIM", Dimtxt = 4.0 });
            var tmpBlock = new DxfBlockTableRecord { Name = "TMP_XBLK" };
            initial.Database.BlockTable.Add(tmpBlock);
            tmpBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));

            string path = Path.Combine(_folder, "plans", "autocad_style_host.dxf");
            initial.SaveAs(path);

            string rewritten = RewriteToDependentXrefRecords(
                File.ReadAllText(path),
                ("STYLE", "TMP_XSTY", "xref_src|XSTY"),
                ("DIMSTYLE", "TMP_XDIM", "xref_src|XDIM"),
                ("BLOCK_RECORD", "TMP_XBLK", "xref_src|XBLK"),
                ("BLOCK", "TMP_XBLK", "xref_src|XBLK")
            );
            File.WriteAllText(path, rewritten);

            CadDocument document = CadDocument.Open(path);
            Assert.True(document.Database.TextStyleTable.Has("xref_src|XSTY"));
            Assert.True(document.Database.TextStyleTable["xref_src|XSTY"].IsDependent);
            Assert.True(document.Database.TextStyleTable["xref_src|XSTY"].IsResolved);
            Assert.True(document.Database.DimStyleTable.Has("xref_src|XDIM"));
            Assert.True(document.Database.DimStyleTable["xref_src|XDIM"].IsDependent);
            Assert.True(document.Database.DimStyleTable["xref_src|XDIM"].IsResolved);
            Assert.True(document.Database.BlockTable.Has("xref_src|XBLK"));
            Assert.True(document.Database.BlockTable["xref_src|XBLK"].IsDependent);
            Assert.True(document.Database.BlockTable["xref_src|XBLK"].IsResolved);

            CadCommandSession session = Session(document);
            Run(session, "-RENAME", "B", "xref_src", "XREN");

            Assert.False(session.IsRunning);
            Assert.True(document.Database.BlockTable.Has("XREN"));
            Assert.True(document.Database.TextStyleTable.Has("XREN|XSTY"));
            Assert.False(document.Database.TextStyleTable.Has("xref_src|XSTY"));
            Assert.True(document.Database.TextStyleTable["XREN|XSTY"].IsDependent);
            Assert.True(document.Database.TextStyleTable["XREN|XSTY"].IsResolved);

            Assert.True(document.Database.DimStyleTable.Has("XREN|XDIM"));
            Assert.False(document.Database.DimStyleTable.Has("xref_src|XDIM"));
            Assert.True(document.Database.DimStyleTable["XREN|XDIM"].IsDependent);
            Assert.True(document.Database.DimStyleTable["XREN|XDIM"].IsResolved);

            Assert.True(document.Database.BlockTable.Has("XREN|XBLK"));
            Assert.False(document.Database.BlockTable.Has("xref_src|XBLK"));
            Assert.True(document.Database.BlockTable["XREN|XBLK"].IsDependent);
            Assert.True(document.Database.BlockTable["XREN|XBLK"].IsResolved);
            Assert.Equal("48", BlockGroup(document.Database, "XREN|XBLK", 70));

            // No old xref_src| prefix remains in the saved DXF, and reopening works cleanly.
            string afterRename = document.Database.ToText();
            Assert.DoesNotContain("xref_src|", afterRename, StringComparison.OrdinalIgnoreCase);
            AssertReopens(document);

            // Undo restores all three dependent records under xref_src| and Redo renames them back to XREN|.
            Assert.True(document.Undo());
            Assert.True(document.Database.BlockTable.Has("xref_src"));
            Assert.True(document.Database.TextStyleTable.Has("xref_src|XSTY"));
            Assert.False(document.Database.TextStyleTable.Has("XREN|XSTY"));
            Assert.True(document.Database.DimStyleTable.Has("xref_src|XDIM"));
            Assert.False(document.Database.DimStyleTable.Has("XREN|XDIM"));
            Assert.True(document.Database.BlockTable.Has("xref_src|XBLK"));
            Assert.False(document.Database.BlockTable.Has("XREN|XBLK"));

            Assert.True(document.Redo());
            Assert.True(document.Database.TextStyleTable.Has("XREN|XSTY"));
            Assert.True(document.Database.DimStyleTable.Has("XREN|XDIM"));
            Assert.True(document.Database.BlockTable.Has("XREN|XBLK"));
        }

        [Fact]
        public void Row11_MinusXbind_EndsImmediatelyAfterBinding_NoMatch_AndEmptyInput()
        {
            string source = WriteXrefSource();
            CadDocument document = HostDocument();
            CadCommandSession session = Session(document);

            Run(session, "-XREF", "A", source, P(0, 0), Enter, Enter, Enter);

            Run(session, "-XBIND", "LA", "NO_SUCH_LAYER");
            Assert.Equal("No matching Layer names found.", session.History.Last());
            Assert.False(session.IsRunning);

            Run(session, "-XBIND", "LA", Enter);
            Assert.Equal("No matching Layer names found.", session.History.Last());
            Assert.False(session.IsRunning);

            Run(session, "-XBIND", "LA", "xref_src|XLAY1");
            Assert.Equal("1 Layer(s) bound.", session.History.Last());
            Assert.False(session.IsRunning);
            Assert.True(document.Database.LayerTable.Has("xref_src$0$XLAY1"));

            Run(session, "-XBIND", "B", "xref_src|XBLK");
            Assert.Equal("1 Block(s) bound.", session.History.Last());
            Assert.False(session.IsRunning);
            Assert.True(document.Database.BlockTable.Has("xref_src$0$XBLK"));
        }

        [Fact]
        public void Row15_XrefType_XloadCtl_Xedit_AreRegisteredWithAutoCadDefaultsAndRanges_AndXattachUsesXrefType()
        {
            CadDocument document = HostDocument();
            CadCommandSession session = Session(document);

            // XREFTYPE: default 0, range 0..1.
            Assert.NotNull(session.Registry.FindVariable("XREFTYPE"));
            Assert.Equal("0", session.Registry.FindVariable("XREFTYPE").GetValue(session));
            Run(session, "XREFTYPE", "2");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "1");
            Assert.False(session.IsRunning);
            Assert.Equal("1", session.Registry.FindVariable("XREFTYPE").GetValue(session));
            Assert.Equal("1", RunLisp(session, "(getvar \"XREFTYPE\")"));

            // XATTACH honours XREFTYPE=1 as default Overlay; -XREF still defaults to <Attach>.
            CadAttachRequest seen = null;
            Answer<CadAttachRequest>(session, "XATTACH", r => seen = r);
            Run(session, "XATTACH");
            Assert.NotNull(seen);
            Assert.True(seen.IsOverlay);

            Run(session, "-XREF");
            Assert.Contains("<Attach>:", session.PromptText);
            Run(session, Esc);

            // XLOADCTL: default 2, range 0..2.
            Assert.NotNull(session.Registry.FindVariable("XLOADCTL"));
            Assert.Equal("2", session.Registry.FindVariable("XLOADCTL").GetValue(session));
            Run(session, "XLOADCTL", "3");
            Assert.Equal("Requires an integer between 0 and 2.", session.History.Last());
            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.Equal("0", session.Registry.FindVariable("XLOADCTL").GetValue(session));
            Assert.Equal("0", RunLisp(session, "(getvar \"XLOADCTL\")"));

            // XEDIT: default 1, range 0..1, stored in header $XEDIT.
            Assert.NotNull(session.Registry.FindVariable("XEDIT"));
            Assert.Equal("1", session.Registry.FindVariable("XEDIT").GetValue(session));
            Run(session, "XEDIT", "2");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.False(document.Database.XrefEditEnabled);
            Assert.Equal("0", RunLisp(session, "(getvar \"XEDIT\")"));
            Assert.Equal("290=0", Header(document, "$XEDIT"));
        }

        [Fact]
        public void Row15_RefEdit_RefusesExternalReferenceWhenXeditIsZero_AndAllowsWhenOne()
        {
            string lockedSource = WriteXrefSource("locked_xref.dxf", xedit: false);
            string editableSource = WriteXrefSource("editable_xref.dxf", xedit: true);
            CadDocument document = HostDocument();
            CadCommandSession session = Session(document);

            Run(session, "-XREF", "A", lockedSource, P(0, 0), Enter, Enter, Enter);
            string lockedPathName = document.Database.BlockTable["locked_xref"].PathName;
            Run(session, "-REFEDIT", P(5, 0), Enter);
            Assert.Null(document.RefEdit);
            Assert.Contains("Selected Xref Block is NOT editable: " + lockedPathName, session.History);

            // Editable xref ($XEDIT = 1) opens REFEDIT normally.
            Run(session, "-XREF", "A", editableSource, P(30, 0), Enter, Enter, Enter);
            Run(session, "-REFEDIT", P(35, 0), Enter);
            Assert.NotNull(document.RefEdit);
            Assert.Equal("editable_xref", document.RefEdit.Name);
            Run(session, "REFCLOSE", "D");
            Assert.Null(document.RefEdit);
        }

        private static void Answer<T>(CadCommandSession session, string name, Action<T> step)
        {
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == name)
                {
                    step((T)e.Payload);
                    e.Handled = true;
                }
            };
        }

        private static string Header(CadDocument document, string name) =>
            string.Join(";", document.Database.GetHeader(name).Select(g => g.TypeCode + "=" + g.Value.Trim()));

        private static string RunLisp(CadCommandSession session, string expression)
        {
            Run(session, expression);
            return session.History.Last();
        }

        private static string RewriteToDependentXrefRecords(
            string dxf,
            params (string RecordType, string OldName, string NewName)[] rewrites
        )
        {
            string[] lines = dxf.Replace("\r\n", "\n").Split('\n');
            string currentType = null;
            int recordStart = -1;

            void FlushRecord(int end)
            {
                if (recordStart < 0 || currentType == null)
                {
                    return;
                }

                for (int r = 0; r < rewrites.Length; r++)
                {
                    if (rewrites[r].RecordType != currentType)
                    {
                        continue;
                    }

                    bool matched = false;

                    for (int k = recordStart; k + 1 < end; k += 2)
                    {
                        string code = lines[k].Trim();
                        string val = lines[k + 1].Trim();

                        if (
                            (code == "2" || (currentType == "BLOCK" && code == "3"))
                            && string.Equals(val, rewrites[r].OldName, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            lines[k + 1] = rewrites[r].NewName;
                            matched = true;
                        }
                    }

                    if (matched && currentType != "BLOCK_RECORD")
                    {
                        for (int k = recordStart; k + 1 < end; k += 2)
                        {
                            if (lines[k].Trim() == "70")
                            {
                                lines[k + 1] = "48";
                                break;
                            }
                        }
                    }
                }
            }

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() == "0")
                {
                    FlushRecord(i);
                    currentType = lines[i + 1].Trim();
                    recordStart = i;
                }
            }

            FlushRecord(lines.Length);
            return string.Join("\n", lines);
        }

        private static string BlockGroup(DxfDatabase database, string blockName, int code)
        {
            string dxf = database.ToText();
            string[] lines = dxf.Replace("\r\n", "\n").Split('\n');
            bool inBlock = false;
            bool matchedName = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string c = lines[i].Trim();
                string v = lines[i + 1].Trim();

                if (c == "0")
                {
                    if (inBlock && matchedName)
                    {
                        return null;
                    }

                    inBlock = v == "BLOCK";
                    matchedName = false;
                    continue;
                }

                if (!inBlock)
                {
                    continue;
                }

                if (c == "2" && string.Equals(v, blockName, StringComparison.OrdinalIgnoreCase))
                {
                    matchedName = true;
                }

                if (matchedName && c == code.ToString(System.Globalization.CultureInfo.InvariantCulture))
                {
                    return v;
                }
            }

            return null;
        }
    }
}
