using System;
using System.Collections.Generic;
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
    /// What the full review of the core document, undo, save, recover, variables, clipboard and constraints found (R7): a save
    /// that keeps the old file as the .bak (ISAVEBAK), SAVEAS, QSAVE and DXFOUT asking before they replace a file, RECOVER of a
    /// DWG, the marks of UNDO, UNDO Control One after REDO, a DXF copy of a drawing with objects isolated, the editing time kept
    /// by a save, a viewport copied into model space, and the constraint solver far from the origin.
    /// </summary>
    public class CoreReviewR7Tests
    {
        private static string NewFolder() => TestRun.Folder("r7", Guid.NewGuid().ToString("N"));

        private static CadDocument OneLine()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 100.0));
            return CadDocument.From(database, "plan.dxf");
        }

        private static IEnumerable<string> Files(string folder) =>
            Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal);

        // ----- 1: a save is atomic, and keeps the old file as the .bak -----

        /// <summary>A session whose ISAVEBAK is the one the window keeps in Global settings: the variable a command reads.</summary>
        private static CadCommandSession WithIsavebak(CadDocument document, bool on)
        {
            CadCommandSession session = Session(document);
            bool keep = on;
            session.Registry.AddVariable(
                CadSystemVariable.Integer("ISAVEBAK", 0, 1, () => keep ? 1 : 0, v => keep = v != 0)
            );
            return session;
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void QsaveWithIsavebak1_KeepsTheOldFileAsTheBak_AndLeavesNoTemporaryFile(string extension)
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan" + extension);
            CadDocument document = OneLine();
            document.SaveAs(path);
            byte[] first = File.ReadAllBytes(path);
            Assert.DoesNotContain("plan.bak", Files(folder));
            CadCommandSession session = WithIsavebak(document, true);

            Run(session, "CIRCLE", P(500, 500), "30", "QSAVE");

            Assert.Equal(first, File.ReadAllBytes(Path.Combine(folder, "plan.bak")));
            Assert.NotEqual(first, File.ReadAllBytes(path));
            Assert.Equal(
                new[] { "plan.bak", "plan" + extension }.OrderBy(n => n, StringComparer.Ordinal),
                Files(folder)
            );
        }

        [Fact]
        public void TheSaveCommandsFollowIsavebak_ButThePublicSaveApiKeepsNoBak()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            CadDocument document = OneLine();
            document.SaveAs(path);
            CadCommandSession session = WithIsavebak(document, false);

            Run(session, "CIRCLE", P(500, 500), "30", "QSAVE");
            Assert.Equal(new[] { "plan.dxf" }, Files(folder));

            Run(session, "ISAVEBAK", "1", "CIRCLE", P(900, 500), "30");
            document.Save();
            Assert.Equal(new[] { "plan.dxf" }, Files(folder));

            Run(session, "CIRCLE", P(300, 300), "30", "QSAVE");
            Assert.Equal(new[] { "plan.bak", "plan.dxf" }, Files(folder));

            // A session with no ISAVEBAK (no window) keeps none, as the public Save does.
            File.Delete(Path.Combine(folder, "plan.bak"));
            CadCommandSession bare = Session(document);
            Run(bare, "CIRCLE", P(100, 300), "30", "QSAVE");
            Assert.Equal(new[] { "plan.dxf" }, Files(folder));
        }

        [Fact]
        public void TypedSaveAsOntoTheOwnFile_WithIsavebak1_KeepsTheBak()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            CadDocument document = OneLine();
            document.SaveAs(path);
            CadCommandSession session = WithIsavebak(document, true);
            Run(session, "FILEDIA", "0", "CIRCLE", P(500, 500), "30");

            Run(session, "SAVEAS", Enter, Enter, path);

            Assert.False(session.IsRunning);
            Assert.Equal(new[] { "plan.bak", "plan.dxf" }, Files(folder));
        }

        [Fact]
        public void GlobalSettings_KeepTheBakSetting_OnByDefault_AndWriteItToTheFile()
        {
            string path = Path.Combine(NewFolder(), "settings.json");
            Assert.True(new GlobalSettings().SaveBackup);

            new GlobalSettings { SaveBackup = false }.Save(path);

            Assert.False(GlobalSettings.Load(path).SaveBackup);
        }

        [Fact]
        public void ASaveThatCannotReplaceTheFile_LeavesTheOldBytes_NoTemporaryFile_AndTheDrawingModified()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            CadDocument document = OneLine();
            document.SaveAs(path);
            byte[] first = File.ReadAllBytes(path);
            Run(Session(document), "CIRCLE", P(500, 500), "30");
            Assert.True(document.IsModified);

            // A reader that shares no deletion keeps the file from being replaced, after the new one is whole.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.ThrowsAny<IOException>(() => document.SaveAs(path));
            }

            Assert.Equal(first, File.ReadAllBytes(path));
            Assert.Equal(new[] { "plan.dxf" }, Files(folder));
            Assert.True(document.IsModified);
        }

        // ----- 2: a typed save asks before it replaces a file -----

        private static CadCommandSession TypedSession(CadDocument document)
        {
            CadCommandSession session = Session(document);
            Run(session, "FILEDIA", "0");
            return session;
        }

        [Fact]
        public void TypedSaveAsOntoAnotherFile_AsksToReplaceIt_NLeavesItBe_AndYWritesIt()
        {
            string folder = NewFolder();
            string other = Path.Combine(folder, "other.dxf");
            File.WriteAllText(other, "precious");
            CadDocument document = OneLine();
            CadCommandSession session = TypedSession(document);

            Run(session, "SAVEAS", Enter, Enter, other);

            Assert.Contains("A drawing with this name already exists.", session.History);
            Assert.StartsWith("Do you want to replace it? <N>", session.PromptText, StringComparison.Ordinal);
            Assert.Equal("precious", File.ReadAllText(other));

            Run(session, "N");

            Assert.False(session.IsRunning);
            Assert.Equal("precious", File.ReadAllText(other));
            Assert.False(document.HasFile);

            Run(session, "SAVEAS", Enter, Enter, other, "Y");

            Assert.False(session.IsRunning);
            Assert.Contains("SECTION", File.ReadAllText(other));
            Assert.Equal(other, document.FileName);
        }

        [Fact]
        public void TypedSaveAsOntoTheDrawingsOwnFile_DoesNotAsk()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            CadDocument document = OneLine();
            document.SaveAs(path);
            CadCommandSession session = TypedSession(document);

            Run(session, "SAVEAS", Enter, Enter, path);

            Assert.False(session.IsRunning);
            Assert.DoesNotContain("A drawing with this name already exists.", session.History);
        }

        [Fact]
        public void QsaveOfANewDrawing_AsksToReplaceAFileOfTheName()
        {
            string folder = NewFolder();
            string other = Path.Combine(folder, "other.dwg");
            File.WriteAllText(other, "precious");
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "Drawing1.dwg");
            CadCommandSession session = TypedSession(document);

            Run(session, "QSAVE", Enter, other);

            Assert.StartsWith("Do you want to replace it? <N>", session.PromptText, StringComparison.Ordinal);
            Run(session, Enter);
            Assert.Equal("precious", File.ReadAllText(other));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void TypedDxfoutOntoAFile_AsksToReplaceIt_AndAScriptAnsweringYWorks()
        {
            string folder = NewFolder();
            string other = Path.Combine(folder, "copy.dxf");
            File.WriteAllText(other, "precious");
            CadDocument document = OneLine();
            CadCommandSession session = TypedSession(document);

            Run(session, "DXFOUT", other, Enter);

            Assert.StartsWith("Do you want to replace it? <N>", session.PromptText, StringComparison.Ordinal);
            Run(session, "N");
            Assert.Equal("precious", File.ReadAllText(other));
            Assert.False(session.IsRunning);

            Run(session, "DXFOUT", other, Enter, "Y");

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, line =>
                line.StartsWith("Unknown command", StringComparison.Ordinal)
            );
            Assert.Contains("SECTION", File.ReadAllText(other));
        }

        // ----- 3: RECOVER opens a DWG -----

        [Fact]
        public void RecoverOfADwg_OpensItsEntities_AsADocumentOfNoFile()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dwg");
            OneLine().SaveAs(path);

            CadDocument recovered = CadRecovery.Open(path, out DxfRepairReport report);

            Assert.Equal("plan.dwg (recovered)", recovered.Title);
            Assert.False(recovered.HasFile);
            Assert.Equal(2, recovered.Database.ModelSpace.Count());
            Assert.False(CadRecovery.NothingRecovered(report));
        }

        [Fact]
        public void TheRecoverCommandOnADwg_SaysNothingIsLeftOut_AndShowsTheDrawing()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dwg");
            OneLine().SaveAs(path);
            CadCommandSession session = Session(Blank());

            Run(session, "RECOVER", path);

            Assert.DoesNotContain(session.History, line =>
                line.StartsWith("Nothing could be recovered", StringComparison.Ordinal)
            );
            Assert.Contains("The recovered drawing plan.dwg (recovered) is shown by the window.", session.History);
        }

        // ----- 4, 5: UNDO Mark and Back, UNDO Control One after REDO -----

        private static void Erase(CadCommandSession session, string handle) =>
            Run(session, "E", new[] { handle }, Enter);

        [Fact]
        public void UndoBack_UsesUpTheMark_AndTheNextBackAsksToUndoEverything()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Erase(session, "A1");
            Run(session, "UNDO", "M");
            Erase(session, "A2");

            Run(session, "UNDO", "B");

            Assert.Equal("Mark encountered", session.History.Last());
            Assert.NotNull(document.FindEntity("A2"));
            Assert.Null(document.FindEntity("A1"));

            Erase(session, "A3");
            Run(session, "UNDO", "B");

            Assert.Equal("This will undo everything. OK? <Y>", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Everything has been undone", session.History.Last());
            Assert.NotNull(document.FindEntity("A1"));
            Assert.NotNull(document.FindEntity("A3"));
        }

        [Fact]
        public void UndoMarks_Stack_TheLatestTakenFirst()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Erase(session, "A1");
            Run(session, "UNDO", "M");
            Erase(session, "A2");
            Run(session, "UNDO", "M");
            Erase(session, "A3");

            Run(session, "UNDO", "B");
            Assert.NotNull(document.FindEntity("A3"));
            Assert.Null(document.FindEntity("A2"));
            Assert.Equal("Mark encountered", session.History.Last());

            Run(session, "UNDO", "B");
            Assert.NotNull(document.FindEntity("A2"));
            Assert.Null(document.FindEntity("A1"));
            Assert.Equal("Mark encountered", session.History.Last());
        }

        [Fact]
        public void AMarkWhoseStepWasUndone_IsGone_AndBackAsksToUndoEverything()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Erase(session, "A1");
            Run(session, "UNDO", "M");
            Run(session, "U");
            Erase(session, "A2");
            Erase(session, "A3");

            Run(session, "UNDO", "B");

            Assert.Equal("This will undo everything. OK? <Y>", session.PromptText);
            Run(session, Enter);
            Assert.NotNull(document.FindEntity("A1"));
            Assert.NotNull(document.FindEntity("A2"));
            Assert.NotNull(document.FindEntity("A3"));
        }

        // ----- P4: UNDO Control None and One keep no undo list, and REDO is off, as AutoCAD 2021's (accoreconsole) -----

        [Fact]
        public void ControlOne_PutsAStepUndoneBack_AsAutoCadSays_ButForgetsTheRedoListMadeBeforeOne()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Erase(session, "A1");
            Erase(session, "A2");
            Erase(session, "A3");
            Run(session, "U", "U", "UNDO", "C", "O", "REDO", "REDO");

            Assert.Equal("Nothing to redo", session.History.Last());
            Assert.NotNull(document.FindEntity("A3"));
            Assert.Null(document.FindEntity("A1"));

            Erase(session, "A3");
            Run(session, "U");
            Assert.NotNull(document.FindEntity("A3"));
            Assert.Equal("Everything has been undone", session.History.Last());

            // AutoCAD 2021 (accoreconsole) puts a step undone under One back: "<step>", "Everything has been redone", the drawing as it was.
            Assert.True(document.CanRedo);
            string label = document.NextRedoLabel;
            Run(session, "REDO");

            Assert.Equal("Everything has been redone", session.History.Last());
            Assert.Equal(label, session.History.Reverse().Skip(1).First());
            Assert.Null(document.FindEntity("A3"));
            Assert.False(document.CanRedo);

            Run(session, "REDO");

            Assert.Equal("Nothing to redo", session.History.Last());

            Run(session, "U");

            Assert.NotNull(document.FindEntity("A3"));
            Assert.Null(document.FindEntity("A1"));

            Run(session, "U");

            Assert.Null(document.FindEntity("A1"));
        }

        [Fact]
        public void ControlNone_TurnsRedoOff_AsAutoCadSays_AndAStepUndoneBeforeIsNotPutBack()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Erase(session, "A1");
            Erase(session, "A2");
            Run(session, "U", "UNDO", "C", "N", "REDO");

            Assert.Equal("REDO command disabled. Use UNDO C to turn it on.", session.History.Last());
            Assert.NotNull(document.FindEntity("A2"));
            Assert.False(document.CanRedo);
            Assert.False(document.Redo());
        }

        [Theory]
        [InlineData("N", 1)]
        [InlineData("O", 2)]
        [InlineData("A", 41)]
        public void FortyEdits_KeepAsManyDrawingsAsTheUndoControlLetsBeUndone(string control, int kept)
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Run(session, "UNDO", "C", control);

            for (int i = 0; i < 40; i++)
            {
                Run(session, "CIRCLE", P(10 * i, 10 * i), "5");
            }

            Assert.Equal(kept, document.KeptStateCount);
        }

        [Fact]
        public void ControlOne_AfterManyEdits_StillUndoesTheLastAndGivesTheDrawingBackAsItWas()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Run(session, "UNDO", "C", "O");

            for (int i = 0; i < 12; i++)
            {
                Run(session, "CIRCLE", P(10 * i, 10 * i), "5");
            }

            int before = document.Database.ModelSpace.Count();
            Run(session, "U");

            Assert.Equal(before - 1, document.Database.ModelSpace.Count());
            Assert.False(document.CanUndo);
        }

        // ----- P4: the drawing's Filename follows a Save As, a DXF written through a stream included -----

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void SaveAs_GivesTheDatabaseTheNewPathAsItsFilename_ASaveToTheSameFileKeepingIt(string extension)
        {
            string folder = NewFolder();
            string first = Path.Combine(folder, "plan" + extension);
            string second = Path.Combine(folder, "other", "copy" + extension);
            Directory.CreateDirectory(Path.GetDirectoryName(second));
            CadDocument document = OneLine();

            document.SaveAs(first);
            Assert.Equal(first, document.Database.Filename);

            document.SaveAs(second);
            Assert.Equal(second, document.Database.Filename);

            document.Save();
            Assert.Equal(second, document.Database.Filename);
        }

        private static void AddLine(CadDocument document) =>
            document.ApplyEdit("LINE", null, s =>
                s.Append(s.Document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 1, 0)))
            );

        [Fact]
        public void TheFilenameOfASaveAs_SurvivesAnUndo_ARedo_AndAGroupCancelled_ForTheDrawingIsReadBackFromBytes()
        {
            string folder = NewFolder();
            string second = Path.Combine(folder, "other", "copy.dxf");
            Directory.CreateDirectory(Path.GetDirectoryName(second));
            CadDocument document = OneLine();
            document.SaveAs(second);

            AddLine(document);
            Assert.True(document.Undo());
            Assert.Equal(second, document.Database.Filename);

            Assert.True(document.Redo());
            Assert.Equal(second, document.Database.Filename);

            document.BeginGroup("LINE");
            AddLine(document);
            document.CancelGroup();
            Assert.Equal(second, document.Database.Filename);
        }

        [Fact]
        public void TheFilenameOfASaveAs_IsNotTakenBackByARedoOfADrawingReadAheadBeforeIt()
        {
            string folder = NewFolder();
            string first = Path.Combine(folder, "a", "plan.dxf");
            string second = Path.Combine(folder, "b", "plan.dxf");
            Directory.CreateDirectory(Path.GetDirectoryName(first));
            Directory.CreateDirectory(Path.GetDirectoryName(second));
            OneLine().SaveAs(first);
            CadDocument document = CadDocument.Open(first);
            AddLine(document);
            Assert.True(document.Undo());
            Assert.True(document.Redo());
            Assert.True(document.Undo());
            // The drawing the undo left, with the path it had, is what the read ahead for the redo takes whole: wait for it.
            WaitForReadAhead(document);

            document.SaveAs(second);
            Assert.True(document.Redo());

            Assert.Equal(second, document.Database.Filename);
        }

        private static void WaitForReadAhead(CadDocument document) =>
            (
                (System.Threading.Tasks.Task)
                    typeof(CadDocument)
                        .GetField(
                            "_reading",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
                        )
                        .GetValue(document)
            ).Wait();

        [Fact]
        public void TheFilenameOfAnOpenedDrawing_SurvivesAnUndo()
        {
            string path = Path.Combine(NewFolder(), "plan.dxf");
            OneLine().SaveAs(path);
            CadDocument document = CadDocument.Open(path);
            Assert.Equal(path, document.Database.Filename);

            AddLine(document);
            Assert.True(document.Undo());

            Assert.Equal(path, document.Database.Filename);
        }

        [Fact]
        public void ACopyOfTheDrawing_LeavesTheFilenameAsItWas()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            CadDocument document = OneLine();
            document.SaveAs(path);

            document.SaveCopy(Path.Combine(folder, "copy.dxf"), null);

            Assert.Equal(path, document.Database.Filename);
        }

        // ----- P4: a viewport configuration kept outside the drawing is taken back with the drawing edit of its step -----

        private static void MakeStepOfConfigurationAndLine(CadDocument document, Action<CadDocument> end)
        {
            document.BeginGroup("VPORTS");
            document.TiledViewports.Save("Mine");
            document.ApplyEdit("LINE", null, s =>
                s.Append(s.Document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 1, 0)))
            );
            end(document);
        }

        [Fact]
        public void AViewportConfigurationSavedInTheStepOfADrawingEdit_IsTakenBackByUAndPutAgainByRedo()
        {
            CadDocument document = Plan();
            MakeStepOfConfigurationAndLine(document, d => d.EndGroup());
            Assert.NotNull(document.TiledViewports.Saved("Mine"));

            Assert.True(document.Undo());

            Assert.Null(document.TiledViewports.Saved("Mine"));

            Assert.True(document.Redo());

            Assert.NotNull(document.TiledViewports.Saved("Mine"));
        }

        [Fact]
        public void AViewportConfigurationSavedInAGroupThatIsCancelled_IsTakenBackWithIt()
        {
            CadDocument document = Plan();
            MakeStepOfConfigurationAndLine(document, d => d.CancelGroup());

            Assert.Null(document.TiledViewports.Saved("Mine"));
        }

        [Fact]
        public void AViewportConfigurationSavedInAGroupWhoseLaterEditFails_IsTakenBackWithIt()
        {
            CadDocument document = Plan();
            document.BeginGroup("VPORTS");
            document.TiledViewports.Save("Mine");
            CadEditResult failed = document.ApplyEdit("LINE", null, s => throw new ArgumentException("no"));
            document.EndGroup();

            Assert.False(failed.Succeeded);
            Assert.Null(document.TiledViewports.Saved("Mine"));
        }

        // ----- 7: a DXF copy shows what isolation hid -----

        [Fact]
        public void ADxfCopyOfADrawingWithObjectsIsolated_WritesThemShown_AsASaveDoes()
        {
            string folder = NewFolder();
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Run(session, "ISOLATEOBJECTS", new[] { "A1" }, Enter);
            Assert.False(Entity<DxfLine>(document, "A2").Visible);

            document.SaveCopy(Path.Combine(folder, "copy.dxf"), null);

            Assert.All(DxfDatabase.Open(Path.Combine(folder, "copy.dxf")).ModelSpace.OfType<DxfLine>(), line =>
                Assert.True(line.Visible, line.Handle)
            );
            Assert.False(Entity<DxfLine>(document, "A2").Visible);
        }

        // ----- 9: the editing time and the user timer are kept by a save -----

        [Fact]
        public void ASaveWritesTheEditingTimeAndTheTimer_AndAReopenedDrawingCountsOnFromThem()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            DxfDatabase database = new DxfDatabase("AC1027");

            // An hour and a half of editing is 0.0625 of a day; the timer has run an hour.
            database.SetHeader("$TDINDWG", new DxfTypedValue(40, "0.0625"));
            database.SetHeader("$TDUSRTIMER", new DxfTypedValue(40, "0.0416666667"));
            database.SetHeader("$USRTIMER", new DxfTypedValue(70, "1"));
            CadDocument document = CadDocument.From(database, "plan.dxf");
            var now = new DateTime(2026, 11, 17, 8, 0, 0);
            document.Times.Clock = () => now;
            document.Times.OpenedAt = now;
            now = now.AddHours(1);

            document.SaveAs(path);
            now = now.AddMinutes(30);
            document.SaveAs(path);

            DxfDatabase saved = DxfDatabase.Open(path);
            Assert.Equal(TimeSpan.FromHours(3.0).TotalMilliseconds, saved.Tdindwg.TotalMilliseconds, 3.0);
            Assert.Equal(TimeSpan.FromHours(2.5).TotalMilliseconds, saved.Tdusrtimer.TotalMilliseconds, 3.0);
            Assert.True(saved.Usrtimer);

            CadDocument reopened = CadDocument.From(saved, "plan.dxf");
            var later = new DateTime(2026, 12, 1, 9, 0, 0);
            reopened.Times.Clock = () => later;
            reopened.Times.OpenedAt = later;
            Assert.Equal(TimeSpan.FromHours(3.0).TotalMilliseconds, reopened.Times.Editing.TotalMilliseconds, 3.0);
            Assert.Equal(TimeSpan.FromHours(3.0).TotalMilliseconds, document.Times.Editing.TotalMilliseconds, 3.0);
        }

        // ----- 11: a viewport is no object of model space -----

        [Fact]
        public void ViewportsCopiedOnALayout_AreLeftOutOfModelSpaceByPasteclip_AndSaid()
        {
            CadDocument source = Blank();
            CadCommandSession drawing = Session(source);
            Run(drawing, "REC", P(0, 0), P(2000, 1000));
            source.CurrentSpace = source.Spaces[1];
            Run(drawing, "MV", P(10, 10), P(210, 110));
            string handle = All<DxfViewport>(source.CurrentSpace).Last().Handle;
            var clipboard = new CadMemoryClipboard();
            drawing.Clipboard = clipboard;
            Run(drawing, "COPYCLIP", new[] { handle }, Enter);

            CadDocument other = Blank();
            CadCommandSession pasting = Session(other);
            pasting.Clipboard = clipboard;
            Run(pasting, "PASTECLIP", P(0, 0));

            Assert.Empty(other.Database.ModelSpace.OfType<DxfViewport>());
            Assert.Contains(
                "Viewports cannot be pasted in model space: PASTECLIP pastes them in a layout.",
                pasting.History
            );
        }

        // ----- 8: the constraint solver far from the origin -----

        private static CadShape Line(string handle, double x1, double y1, double x2, double y2) =>
            new CadShape(handle, CadShapeKind.Line, new[] { x1, y1, x2, y2 });

        private static CadShape Circle(string handle, double x, double y, double r) =>
            new CadShape(handle, CadShapeKind.Circle, new[] { x, y, r });

        private static CadRef Whole(string handle) => new CadRef(handle, -1, CadPart.Whole);

        private static CadSolveResult Solve(CadConstraintSet set, CadShape[] shapes, string anchor)
        {
            var map = shapes.ToDictionary(s => s.Handle, StringComparer.OrdinalIgnoreCase);
            CadConstraintSolver.Weighter weight = (handle, index) =>
            {
                double w = map[handle].Kind == CadShapeKind.Line && index < 2 ? 1E12 : 1.0;
                return string.Equals(handle, anchor, StringComparison.OrdinalIgnoreCase) ? w * 1E24 : w;
            };
            return CadConstraintSolver.Solve(set, map, null, weight);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(1E6)]
        [InlineData(5E8)]
        [InlineData(2.3E9)]
        public void AParallelConstraint_SolvesAwayFromTheOrigin(double offset)
        {
            var set = new CadConstraintSet();
            set.Geometric.Add(new CadGeoConstraint(CadGeoKind.Parallel, new[] { Whole("A"), Whole("B") }));

            CadSolveResult result = Solve(
                set,
                new[]
                {
                    Line("A", offset, offset, offset + 10, offset + 1),
                    Line("B", offset, offset + 5, offset + 8, offset + 7),
                },
                "A"
            );

            Assert.True(result.Succeeded, result.Message);
            double[] a = result.Values["A"];
            double[] b = result.Values["B"];
            double cross = (a[2] - a[0]) * (b[3] - b[1]) - (a[3] - a[1]) * (b[2] - b[0]);
            Assert.True(Math.Abs(cross) < 1E-3, "cross " + cross);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(2.3E9)]
        public void AFixedPoint_GoesWhereItWasPlaced_AwayFromTheOrigin(double offset)
        {
            var set = new CadConstraintSet();
            set.Geometric.Add(
                new CadGeoConstraint(CadGeoKind.Fix, new[] { new CadRef("A", -1, CadPart.Start) })
                {
                    Place = new[] { offset + 1.0, offset + 2.0 },
                }
            );

            CadSolveResult result = Solve(set, new[] { Line("A", offset, offset, offset + 10, offset) }, null);

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(offset + 1.0, result.Values["A"][0], 3);
            Assert.Equal(offset + 2.0, result.Values["A"][1], 3);
            Assert.Equal(offset + 10.0, result.Values["A"][2], 3);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(1E6)]
        [InlineData(5E8)]
        [InlineData(2.3E9)]
        public void ATangentConstraint_SolvesAwayFromTheOrigin(double offset)
        {
            var set = new CadConstraintSet();
            set.Geometric.Add(new CadGeoConstraint(CadGeoKind.Tangent, new[] { Whole("C"), Whole("L") }) { Side = -1 });

            CadSolveResult result = Solve(
                set,
                new[]
                {
                    Circle("C", offset, offset, 5),
                    Line("L", offset - 10, offset + 5.5, offset + 10, offset + 5.5),
                },
                "C"
            );

            Assert.True(result.Succeeded, result.Message);
            double[] l = result.Values["L"];
            double length = Math.Sqrt((l[2] - l[0]) * (l[2] - l[0]) + (l[3] - l[1]) * (l[3] - l[1]));
            double across = Math.Abs((l[2] - l[0]) * (offset - l[1]) - (l[3] - l[1]) * (offset - l[0])) / length;
            Assert.Equal(5.0, across, 3);
        }

        [Fact]
        public void AGcHorizontalCorrectionOfATenthOfAMillimetre_ATwoPointThreeBillionOut_IsApplied()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            double y = 2.3E9;
            Run(session, "LINE", P(5E8, y), P(5E8 + 10, y + 0.1), Enter);

            Run(session, "GCHORIZONTAL", P(5E8 + 5, y + 0.05));

            DxfLine line = All<DxfLine>(document.ModelSpace).Single();
            Assert.Equal(y, line.StartPoint.Y, 3);
            Assert.Equal(y, line.EndPoint.Y, 3);
            Assert.Equal(5E8 + 10, line.EndPoint.X, 3);
        }

        [Fact]
        public void TheSolutionsDifference_IsATenthOfAMillimetre_FarFromTheOrigin_AndRoundingIsNone()
        {
            Assert.True(CadConstraintShapes.Differ(new[] { 2.3E9 }, new[] { 2.3E9 + 0.1 }));
            Assert.False(CadConstraintShapes.Differ(new[] { 2.3E9 }, new[] { 2.3E9 + 2E-7 }));
            Assert.False(CadConstraintShapes.Differ(new[] { 10.0 }, new[] { 10.0 + 1E-12 }));
        }
    }
}
