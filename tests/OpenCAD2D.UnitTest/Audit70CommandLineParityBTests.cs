using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests for audit70 rows 3, 4, 5, 7 and 10 against AutoCAD 2021 (accoreconsole):
    /// EXPERT 1..5 confirmation suppression across commands, transparent '-PAN, -INSERT in scripts
    /// ignoring ATTDIA=1, OOPS in-place restore preserving handles/order/entlast, and Enter at
    /// MULTIPLE's "Enter command name to repeat:" prompt.
    /// </summary>
    public sealed class Audit70CommandLineParityBTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Eval(CadCommandSession session, string expr) => LispEntityTests.Value(session, expr);

        private static CadView ViewOf(CadCommandSession session)
        {
            var view = new CadView(800, 600);
            view.ZoomTo(new DisplayBox(0, 0, 100, 50));
            session.View = view;
            return view;
        }

        private static GeoPoint2 CenterOf(CadView view) =>
            new GeoPoint2(
                (view.VisibleBox.MinX + view.VisibleBox.MaxX) * 0.5,
                (view.VisibleBox.MinY + view.VisibleBox.MaxY) * 0.5
            );

        // ---- Row 3: EXPERT 1..5 confirmation prompts ----

        [Fact]
        public void Row3_Expert1_SuppressesLayerOffCurrentLayerConfirmation()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // EXPERT = 0: asks confirmation; N keeps layer "0" on.
            Run(session, "EXPERT", "0");
            Run(session, "-LAYER", "OFF", "0");
            Assert.Equal("Really want layer \"0\" (the CURRENT layer) off? <N>", session.PromptText);
            Run(session, "N", Enter);
            Assert.False(document.Database.LayerTable["0"].IsOff);

            // EXPERT = 1: skips confirmation and turns layer "0" off immediately.
            Run(session, "EXPERT", "1");
            int mark = session.History.Count;
            Run(session, "-LAYER", "OFF", "0", Enter);
            Assert.False(session.IsRunning);
            Assert.True(document.Database.LayerTable["0"].IsOff);
            Assert.DoesNotContain(session.History.Skip(mark), line =>
                line.IndexOf("Really want layer", StringComparison.OrdinalIgnoreCase) >= 0
            );
        }

        [Fact]
        public void Row3_Expert2_SuppressesBlockInsertSaveAsAndWblockConfirmations()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-a70b-exp2-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "FILEDIA", "0");

                // Prepare block B_EXP and exported dwg/dxf file.
                Run(session, "LINE", P(0, 0), P(10, 0), Enter);
                Run(session, "-BLOCK", "B_EXP", P(0, 0), "L", Enter);
                Assert.True(document.Database.BlockTable.Has("B_EXP"));

                string wblockFile = Path.Combine(folder, "exp_wblock.dwg");
                Run(session, "-WBLOCK", wblockFile, "B_EXP");
                Assert.True(File.Exists(wblockFile));

                string saveFile = Path.Combine(folder, "exp_save.dwg");
                Run(session, "SAVEAS", "2018", saveFile);
                Assert.True(File.Exists(saveFile));

                // EXPERT = 1: -BLOCK still asks to redefine.
                Run(session, "EXPERT", "1");
                Run(session, "LINE", P(0, 10), P(10, 10), Enter);
                Run(session, "-BLOCK", "B_EXP");
                Assert.Contains("Redefine it?", session.PromptText, StringComparison.Ordinal);
                Run(session, "N");
                Assert.False(session.IsRunning);

                // EXPERT = 2: -BLOCK skips redefine prompt and redefines directly.
                Run(session, "EXPERT", "2");
                int blockMark = session.History.Count;
                Run(session, "-BLOCK", "B_EXP", P(0, 0), "L", Enter);
                Assert.False(session.IsRunning);
                Assert.DoesNotContain(session.History.Skip(blockMark), line =>
                    line.IndexOf("Redefine it?", StringComparison.OrdinalIgnoreCase) >= 0
                );

                // EXPERT = 1: -INSERT B_REDEF=file asks to redefine.
                Run(session, "LINE", P(0, 0), P(5, 0), Enter);
                Run(session, "-BLOCK", "B_REDEF", P(0, 0), "L", Enter);
                Run(session, "EXPERT", "1");
                Run(session, "-INSERT", "B_REDEF=" + wblockFile);
                Assert.Contains("Redefine it?", session.PromptText, StringComparison.Ordinal);
                Run(session, "N");
                Assert.False(session.IsRunning);

                // EXPERT = 2: -INSERT B_REDEF=file skips redefine prompt and inserts directly.
                Run(session, "EXPERT", "2");
                int insertMark = session.History.Count;
                Run(session, "-INSERT", "B_REDEF=" + wblockFile, P(0, 0), "1", "1", "0");
                Assert.False(session.IsRunning);
                Assert.Single(All<DxfBlockReference>(document.ModelSpace));
                Assert.DoesNotContain(session.History.Skip(insertMark), line =>
                    line.IndexOf("Redefine it?", StringComparison.OrdinalIgnoreCase) >= 0
                );

                // EXPERT = 1: SAVEAS to another existing file asks to replace.
                string otherSaveFile = Path.Combine(folder, "exp_other.dwg");
                File.WriteAllText(otherSaveFile, string.Empty);
                Run(session, "EXPERT", "1");
                Run(session, "SAVEAS", "2018", otherSaveFile);
                Assert.Equal("Do you want to replace it? <N>", session.PromptText);
                Run(session, "N");
                Assert.False(session.IsRunning);
                Assert.Equal(0, new FileInfo(otherSaveFile).Length);

                // EXPERT = 2: SAVEAS and SAVE overwrite without asking.
                Run(session, "EXPERT", "2");
                int saveMark = session.History.Count;
                Run(session, "SAVEAS", "2018", otherSaveFile);
                Assert.False(session.IsRunning);
                Assert.True(new FileInfo(otherSaveFile).Length > 0);
                Assert.DoesNotContain(session.History.Skip(saveMark), line =>
                    line.IndexOf("Do you want to replace it?", StringComparison.OrdinalIgnoreCase) >= 0
                );

                string thirdSaveFile = Path.Combine(folder, "exp_third.dwg");
                File.WriteAllText(thirdSaveFile, string.Empty);
                int saveCmdMark = session.History.Count;
                Run(session, "SAVE", thirdSaveFile);
                Assert.False(session.IsRunning);
                Assert.True(new FileInfo(thirdSaveFile).Length > 0);
                Assert.DoesNotContain(session.History.Skip(saveCmdMark), line =>
                    line.IndexOf("Do you want to replace it?", StringComparison.OrdinalIgnoreCase) >= 0
                );

                // -WBLOCK at EXPERT = 2 also continues to skip replace prompt.
                int wblockMark = session.History.Count;
                Run(session, "-WBLOCK", wblockFile, "B_EXP");
                Assert.False(session.IsRunning);
                Assert.DoesNotContain(session.History.Skip(wblockMark), line =>
                    line.IndexOf("replace it?", StringComparison.OrdinalIgnoreCase) >= 0
                );
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void Row3_Expert3_SuppressesLinetypeLoadAndCreateConfirmations()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-a70b-exp3-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string linFile = Path.Combine(folder, "exp_test.lin");
                File.WriteAllText(linFile, "*MYLT,My custom dash\r\nA,5,-2.5\r\n");

                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "FILEDIA", "0");

                // Load MYLT initially.
                Run(session, "-LINETYPE", "L", "MYLT", linFile, Enter);
                Assert.True(document.Database.LinetypeTable.Has("MYLT"));

                // EXPERT = 2: -LINETYPE Load still asks Reload it? <Y>.
                Run(session, "EXPERT", "2");
                Run(session, "-LINETYPE", "L", "MYLT", linFile);
                Assert.Equal("Linetype \"MYLT\" is already loaded.  Reload it? <Y>", session.PromptText);
                Run(session, "N", Enter);

                // EXPERT = 2: -LINETYPE Create still prints check + definition and asks Overwrite? <N>.
                int create2Mark = session.History.Count;
                Run(session, "-LINETYPE", "C", "MYLT", linFile);
                Assert.Equal("Overwrite? <N>", session.PromptText);
                Assert.Contains(session.History.Skip(create2Mark), line =>
                    line == "Wait, checking if linetype already defined..."
                );
                Run(session, "N", Enter, Enter);

                // EXPERT = 3: -LINETYPE Load reloads without prompting.
                Run(session, "EXPERT", "3");
                int load3Mark = session.History.Count;
                Run(session, "-LINETYPE", "L", "MYLT", linFile, Enter);
                Assert.False(session.IsRunning);
                Assert.Contains(session.History.Skip(load3Mark), line => line == "Linetype \"MYLT\" reloaded.");
                Assert.DoesNotContain(session.History.Skip(load3Mark), line =>
                    line.IndexOf("Reload it?", StringComparison.OrdinalIgnoreCase) >= 0
                );

                // EXPERT = 3: -LINETYPE Create of existing linetype prints "Overwriting existing definition.",
                // skips "Wait, checking..." and "Overwrite? <N>", and overwrites the file.
                int create3Mark = session.History.Count;
                Run(session, "-LINETYPE", "C", "MYLT", linFile, "Overwritten desc", "10,-2.5", Enter);
                Assert.False(session.IsRunning);
                List<string> create3Lines = session.History.Skip(create3Mark).ToList();
                Assert.Contains("Overwriting existing definition.", create3Lines);
                Assert.DoesNotContain("Wait, checking if linetype already defined...", create3Lines);
                Assert.DoesNotContain(create3Lines, line => line.IndexOf("Overwrite?", StringComparison.Ordinal) >= 0);
                string updatedLin = File.ReadAllText(linFile);
                Assert.Contains("*MYLT,Overwritten desc", updatedLin, StringComparison.Ordinal);
                Assert.Contains("A,10,-2.5", updatedLin, StringComparison.Ordinal);

                // EXPERT = 3: -LINETYPE Create of a new linetype also omits "Wait, checking...".
                int new3Mark = session.History.Count;
                Run(session, "-LINETYPE", "C", "NEWLT", linFile, "New desc", "5,-2.5", Enter);
                Assert.False(session.IsRunning);
                Assert.DoesNotContain("Wait, checking if linetype already defined...", session.History.Skip(new3Mark));
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void Row3_Expert4_SuppressesUcsVportsAndViewReplaceConfirmations()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            ViewOf(session);

            // Seed existing named UCS, viewport configuration, and named view.
            Run(session, "UCS", "NA", "S", "U_EXP");
            Run(session, "-VPORTS", "S", "VP_EXP");
            Run(session, "-VIEW", "S", "V_T1");

            // EXPERT = 3: all three still ask Replace it? <N>.
            Run(session, "EXPERT", "3");

            Run(session, "UCS", "NA", "S", "U_EXP");
            Assert.Equal("UCS \"U_EXP\" already exists.  Replace it? <N>", session.PromptText);
            Run(session, "N");

            Run(session, "-VPORTS", "S", "VP_EXP");
            Assert.Equal("Viewport configuration \"VP_EXP\" already exists.  Replace it? <N>", session.PromptText);
            Run(session, "N", Enter);

            Run(session, "-VIEW", "S", "V_T1");
            Assert.Equal("View \"V_T1\" already exists.  Replace it? <N>", session.PromptText);
            Run(session, "N");

            // EXPERT = 4: all three replace directly without asking.
            Run(session, "EXPERT", "4");

            int ucsMark = session.History.Count;
            Run(session, "UCS", "NA", "S", "U_EXP");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History.Skip(ucsMark), line =>
                line.IndexOf("Replace it?", StringComparison.OrdinalIgnoreCase) >= 0
            );

            int vpMark = session.History.Count;
            Run(session, "-VPORTS", "S", "VP_EXP");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History.Skip(vpMark), line =>
                line.IndexOf("Replace it?", StringComparison.OrdinalIgnoreCase) >= 0
            );

            int viewMark = session.History.Count;
            Run(session, "-VIEW", "S", "V_T1");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History.Skip(viewMark), line =>
                line.IndexOf("Replace it?", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Assert.Contains("UCSVIEW = 1  UCS will be saved with view", session.History.Skip(viewMark));
        }

        [Fact]
        public void Row3_Expert5_SuppressesDimStyleSaveRedefineConfirmation()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-DIMSTYLE", "S", "DS_EXP");
            Assert.True(document.Database.DimStyleTable.Has("DS_EXP"));

            // EXPERT = 4: still asks redefine.
            Run(session, "EXPERT", "4");
            Run(session, "-DIMSTYLE", "S", "DS_EXP");
            Assert.Equal("That name is already in use, redefine it? <N>:", session.PromptText);
            Run(session, "N", Enter);

            // EXPERT = 5: redefines without prompting.
            Run(session, "EXPERT", "5");
            int mark = session.History.Count;
            Run(session, "-DIMSTYLE", "S", "DS_EXP");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History.Skip(mark), line =>
                line.IndexOf("redefine it?", StringComparison.OrdinalIgnoreCase) >= 0
            );
        }

        [Fact]
        public void Row3_ExpertDescription_ReflectsActiveSuppression()
        {
            string desc = CadVariableDescriptions.Of("EXPERT");
            Assert.False(string.IsNullOrWhiteSpace(desc));
            Assert.DoesNotContain("does not act on it", desc, StringComparison.OrdinalIgnoreCase);
        }

        // ---- Row 4: '-PAN transparent ----

        [Fact]
        public void Row4_TransparentDashPan_RunsInsideLineAndInsideScriptAndAtIdlePrompt()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-a70b-pan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                CadView view = ViewOf(session);
                GeoPoint2 beforeCenter = CenterOf(view);

                // 1. Typed inside LINE.
                int typedMark = session.History.Count;
                Run(session, "LINE", "0,0", "'-PAN", "0,0", "2,2", "10,10", Enter);
                Assert.False(session.IsRunning);
                List<string> typedLines = session.History.Skip(typedMark).ToList();
                Assert.DoesNotContain("** That command may not be invoked transparently **", typedLines);
                Assert.Contains("Resuming LINE command.", typedLines);
                Assert.False(CenterOf(view).IsEqualTo(beforeCenter, Tight));
                DxfLine typedLine = Assert.Single(All<DxfLine>(document.ModelSpace));
                Near(new GeoPoint3(0, 0, 0), typedLine.StartPoint);
                Near(new GeoPoint3(10, 10, 0), typedLine.EndPoint);

                // 2. Inside a .scr script.
                string scrPath = Path.Combine(folder, "transp_pan.scr");
                File.WriteAllText(scrPath, "LINE\r\n0,0\r\n'-PAN\r\n0,0\r\n5,5\r\n20,0\r\n\r\n");
                GeoPoint2 beforeScriptCenter = CenterOf(view);
                int scriptMark = session.History.Count;
                Run(session, "FILEDIA", "0");
                Run(session, "SCRIPT", scrPath);
                Assert.False(session.IsRunning);
                List<string> scriptLines = session.History.Skip(scriptMark).ToList();
                Assert.DoesNotContain("** That command may not be invoked transparently **", scriptLines);
                Assert.Contains("Resuming LINE command.", scriptLines);
                Assert.False(CenterOf(view).IsEqualTo(beforeScriptCenter, Tight));
                Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);

                // 3. At idle Command: prompt.
                GeoPoint2 beforeIdleCenter = CenterOf(view);
                int idleMark = session.History.Count;
                Run(session, "'-PAN", "0,0", "3,3");
                Assert.False(session.IsRunning);
                Assert.DoesNotContain(session.History.Skip(idleMark), line =>
                    line.IndexOf("Unknown command", StringComparison.OrdinalIgnoreCase) >= 0
                );
                Assert.False(CenterOf(view).IsEqualTo(beforeIdleCenter, Tight));
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        // ---- Row 5: -INSERT in .scr ignores ATTDIA = 1 ----

        [Fact]
        public void Row5_DashInsertInScript_WithAttdia1_TakesAttributeValuesFromCommandLineWithoutDialog()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-a70b-attdia-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);

                // Create block B_SCR_ATT with one normal attribute T1 (prompt P1:, default D1).
                Run(session, "-ATTDEF", Enter, "T1", "P1:", "D1", "0,0", "2.5", "0");
                Run(session, "-BLOCK", "B_SCR_ATT", "0,0", "L", Enter);
                Assert.True(document.Database.BlockTable.Has("B_SCR_ATT"));

                bool dialogOpened = false;
                session.UiRequested += (sender, args) =>
                {
                    if (args.Name == "ATTDIA" && args.Payload is CadAttributeValuesRequest req)
                    {
                        dialogOpened = true;
                        req.Rows[0].Value = "DIALOG_VAL";
                        req.Action = CadDialogAction.Ok;
                        args.Handled = true;
                    }
                };

                Run(session, "ATTREQ", "1");
                Run(session, "ATTDIA", "1");
                Run(session, "FILEDIA", "0");

                // Interactive -INSERT with ATTDIA = 1 still uses the dialog handler.
                Run(session, "-INSERT", "B_SCR_ATT", "20,0", "1", "1", "0");
                Assert.True(dialogOpened);
                DxfBlockReference interactiveInsert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
                Assert.Equal("DIALOG_VAL", interactiveInsert.AttributeCollection.Single().TextString);

                // Script -INSERT with ATTDIA = 1 must NOT open the dialog; reads attribute value from script.
                dialogOpened = false;
                string scrPath = Path.Combine(folder, "s_attdia.scr");
                File.WriteAllText(scrPath, "-INSERT\r\nB_SCR_ATT\r\n0,0\r\n1\r\n1\r\n0\r\nSCR_VAL1\r\n");

                int scriptMark = session.History.Count;
                Run(session, "SCRIPT", scrPath);
                Assert.False(session.IsRunning);
                Assert.False(dialogOpened);
                List<string> lines = session.History.Skip(scriptMark).ToList();
                Assert.Contains("Enter attribute values", lines);
                Assert.DoesNotContain(lines, l =>
                    l.IndexOf("Unknown command", StringComparison.OrdinalIgnoreCase) >= 0
                );

                DxfBlockReference scriptInsert = All<DxfBlockReference>(document.ModelSpace)
                    .Single(ins => ins.Position.IsEqualTo(new GeoPoint3(0, 0, 0), Tight));
                DxfAttributeReference attr = Assert.Single(scriptInsert.AttributeCollection);
                Assert.Equal("T1", attr.Tag);
                Assert.Equal("SCR_VAL1", attr.TextString);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        // ---- Row 7: OOPS restores original entities keeping handles, order and entlast ----

        [Fact]
        public void Row7_Oops_PreservesOriginalHandleOrderAndEntlast_AcrossEraseCircleUndoRedoAndBlock()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", "0,0", "10,0", Enter);
            string h1 = All<DxfLine>(document.ModelSpace).Single().Handle;
            Run(session, "LINE", "0,10", "10,10", Enter);
            string h2 = All<DxfLine>(document.ModelSpace).Last().Handle;
            Assert.NotEqual(h1, h2);

            // 1. ERASE first line -> OOPS restores h1 BEFORE h2, keeping handle h1 and entlast = h2.
            Run(session, "ERASE", new[] { h1 }, Enter);
            Assert.Null(document.FindEntity(h1));
            Run(session, "OOPS");

            DxfEntity restored1 = document.FindEntity(h1);
            Assert.IsType<DxfLine>(restored1);
            Assert.Equal(h1, restored1.Handle);
            Assert.Equal("\"LINE\"", Eval(session, "(cdr (assoc 0 (entget (handent \"" + h1 + "\"))))"));
            Assert.Equal("\"" + h2 + "\"", Eval(session, "(cdr (assoc 5 (entget (entlast))))"));
            Assert.Equal("\"" + h1 + "\"", Eval(session, "(cdr (assoc 5 (entget (entnext))))"));
            Assert.Equal(h2, document.LastSelectableHandle());

            // 2. ERASE h1 -> draw CIRCLE h3 -> OOPS restores h1, entlast & SELECT Last remain h3.
            Run(session, "ERASE", new[] { h1 }, Enter);
            Run(session, "CIRCLE", "50,50", "5");
            string h3 = All<DxfCircle>(document.ModelSpace).Single().Handle;
            Run(session, "OOPS");

            Assert.IsType<DxfLine>(document.FindEntity(h1));
            Assert.Equal("\"LINE\"", Eval(session, "(cdr (assoc 0 (entget (handent \"" + h1 + "\"))))"));
            Assert.Equal("\"" + h3 + "\"", Eval(session, "(cdr (assoc 5 (entget (entlast))))"));
            Assert.Equal(h3, document.LastSelectableHandle());

            // 3. U undoes OOPS (h1 gone, h3 stays); REDO restores h1 with handle h1 and entlast = h3.
            Run(session, "U");
            Assert.Null(document.FindEntity(h1));
            Assert.Equal("\"" + h3 + "\"", Eval(session, "(cdr (assoc 5 (entget (entlast))))"));

            Run(session, "REDO");
            Assert.IsType<DxfLine>(document.FindEntity(h1));
            Assert.Equal("\"" + h3 + "\"", Eval(session, "(cdr (assoc 5 (entget (entlast))))"));

            // 4. ERASE h1 -> CIRCLE -> U (reloads database) -> OOPS still restores h1 with handle h1.
            Run(session, "ERASE", new[] { h1 }, Enter);
            Run(session, "CIRCLE", "80,80", "3");
            Run(session, "U");
            Run(session, "OOPS");

            Assert.IsType<DxfLine>(document.FindEntity(h1));
            Assert.Equal("\"" + h3 + "\"", Eval(session, "(cdr (assoc 5 (entget (entlast))))"));

            // 5. -BLOCK erasing h1 & h2 -> draw CIRCLE h4 -> OOPS restores h1 & h2 keeping handles and entlast = h4.
            Run(session, "-BLOCK", "B_OOPS", "0,0", new[] { h1, h2 }, Enter);
            Assert.Null(document.FindEntity(h1));
            Assert.Null(document.FindEntity(h2));
            Run(session, "CIRCLE", "90,90", "2");
            string h4 = All<DxfCircle>(document.ModelSpace).Last().Handle;
            Run(session, "OOPS");

            Assert.IsType<DxfLine>(document.FindEntity(h1));
            Assert.IsType<DxfLine>(document.FindEntity(h2));
            Assert.Equal("\"" + h4 + "\"", Eval(session, "(cdr (assoc 5 (entget (entlast))))"));
            Assert.Equal(h4, document.LastSelectableHandle());
            AssertReopens(document);
        }

        [Fact]
        public void Row7_Oops_PreservesHandlesForBlockReferenceWithAttributesAndPaperSpace()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Block with an attribute so follower ATTRIB/SEQEND handles are also preserved.
            Run(session, "-ATTDEF", Enter, "TAG1", "Prompt1:", "VAL1", "0,0", "2.5", "0");
            Run(session, "-BLOCK", "B_ATTR", "0,0", "L", Enter);
            Run(session, "ATTREQ", "0");
            Run(session, "-INSERT", "B_ATTR", "10,10", "1", "1", "0");

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            string insHandle = insert.Handle;
            string attrHandle = insert.AttributeCollection.Single().Handle;

            Run(session, "ERASE", new[] { insHandle }, Enter);
            Run(session, "LINE", "0,0", "5,0", Enter);
            string lineHandle = All<DxfLine>(document.ModelSpace).Single().Handle;
            Run(session, "OOPS");

            DxfBlockReference restoredIns = Assert.IsType<DxfBlockReference>(document.FindEntity(insHandle));
            Assert.Equal(insHandle, restoredIns.Handle);
            DxfAttributeReference restoredAttr = Assert.Single(restoredIns.AttributeCollection);
            Assert.Equal(attrHandle, restoredAttr.Handle);
            Assert.Equal("VAL1", restoredAttr.TextString);
            Assert.Equal("\"" + lineHandle + "\"", Eval(session, "(cdr (assoc 5 (entget (entlast))))"));
            AssertReopens(document);

            // Paper space layout entity erased, switched to Model, OOPS restores in layout with original handle.
            Run(session, "TILEMODE", "0");
            CadSpace layout = document.CurrentSpace;
            Assert.False(layout.IsModel);
            Run(session, "LINE", "1,1", "10,1", Enter);
            string psHandle = All<DxfLine>(layout).Single().Handle;
            Run(session, "ERASE", new[] { psHandle }, Enter);
            Run(session, "CIRCLE", "20,20", "3");
            string psCircle = All<DxfCircle>(layout).Single().Handle;
            Run(session, "TILEMODE", "1");

            Run(session, "OOPS");

            Assert.IsType<DxfLine>(document.FindEntity(psHandle));
            Assert.Equal(layout.Name, document.FindSpace(psHandle).Name);
            Run(session, "TILEMODE", "0");
            Assert.Equal(psCircle, document.LastSelectableHandle());
            AssertReopens(document);

            // Second paper space layout (*Paper_Space0, DxfSpaceKind.Block): erase, add circle, OOPS keeps handle and order.
            Run(session, "-LAYOUT", "N", "Layout2");
            Run(session, "CTAB", "Layout2");
            CadSpace layout2 = document.CurrentSpace;
            Assert.Equal("Layout2", layout2.Name);
            Run(session, "LINE", "2,2", "12,2", Enter);
            string l2Line = All<DxfLine>(layout2).Single().Handle;
            Run(session, "ERASE", new[] { l2Line }, Enter);
            Run(session, "CIRCLE", "25,25", "4");
            string l2Circle = All<DxfCircle>(layout2).Single().Handle;
            Run(session, "OOPS");

            Assert.IsType<DxfLine>(document.FindEntity(l2Line));
            Assert.Equal("Layout2", document.FindSpace(l2Line).Name);
            Assert.Equal(l2Circle, document.LastSelectableHandle());
            AssertReopens(document);
        }

        // ---- Row 10: Enter at MULTIPLE prompt ----

        [Fact]
        public void Row10_Multiple_EmptyEnterRepeatsMultiplePrompt_AndThenRunsTypedCommand()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "MULTIPLE");
            Assert.Equal("Enter command name to repeat:", session.PromptText);

            // Pressing Enter once repeats MULTIPLE instead of exiting.
            int mark1 = session.History.Count;
            Run(session, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter command name to repeat:", session.PromptText);
            Assert.Contains("MULTIPLE", session.History.Skip(mark1));

            // Pressing Enter a second time repeats MULTIPLE again.
            int mark2 = session.History.Count;
            Run(session, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter command name to repeat:", session.PromptText);
            Assert.Contains("MULTIPLE", session.History.Skip(mark2));

            // Typing POINT repeats POINT until cancelled.
            Run(session, "POINT", "1,1", "2,2");
            Assert.Equal(2, All<DxfDBPoint>(document.ModelSpace).Count);
            Assert.True(session.IsRunning);
            session.Escape();
            Assert.False(session.IsRunning);

            // MULTIPLE -> Enter -> unknown command ends cleanly without re-entering MULTIPLE.
            Run(session, "MULTIPLE", Enter, "NOSUCHMULT");
            Assert.False(session.IsRunning);
        }
    }
}
