using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Enums;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Autosave while the Block Editor is open: a drawing in BEDIT (named block or &lt;Current Drawing&gt;, saved or
    /// untitled) is skipped and logged so uncommitted block edits are never written to its .autosave copy, while other
    /// modified drawings still autosave and the drawing itself autosaves once BCLOSE ends the session.
    /// </summary>
    public sealed class BlockEditorAutosaveTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string At(string name) => Path.Combine(_folder.FullPath, name);

        private string SettingsFile() => At("settings.json");

        private string AutosaveDir() => At("Autosave");

        private MainViewModel CreateModel()
        {
            var model = new MainViewModel { IsFileListShown = true, SettingsPath = SettingsFile() };
            model.StubDialogs();
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5, AutosaveFolder = AutosaveDir() });
            return model;
        }

        private MainViewModel OpenSavedDrawingWithBlock(out string path)
        {
            MainViewModel model = CreateModel();
            model.NewDrawing();
            MakeBlock(model);
            path = At("plan.dxf");
            Assert.True(model.SaveAs(path));
            Assert.Single(CadDrawingFile.Open(path).BlockTable["B1"]);
            return model;
        }

        private static void MakeBlock(MainViewModel model)
        {
            DrawLine(model, "0,0", "100,100");
            model.Execute("-BLOCK");
            model.Execute("B1");
            model.Execute("0,0");
            model.Execute("L");
            model.Enter();
        }

        private static void DrawLine(MainViewModel model, string first, string second)
        {
            model.Execute("LINE");
            model.Execute(first);
            model.Execute(second);
            model.Enter();
        }

        private static void OpenAndEditB1(MainViewModel model)
        {
            model.Execute("-BEDIT");
            model.Execute("B1");
            Assert.True(model.IsBlockEditing);
            DrawLine(model, "10,10", "50,50");
            Assert.Equal(2, model.Document.Database.BlockTable["B1"].Count());
            Assert.True(model.Document.IsModified);
        }

        private static void CloseWithoutSavingAll(MainViewModel model)
        {
            model.AskSaveAll = _ => CadSaveChoice.DontSave;
            Assert.True(model.ConfirmExit());
        }

        [Fact]
        public void NamedDrawingInBlockEditor_IsSkippedByAutosaveWithLog_AndAutosavedOnceClosed()
        {
            MainViewModel model = OpenSavedDrawingWithBlock(out string path);
            OpenAndEditB1(model);
            string copy = At("plan.autosave.dxf");

            var logged = new List<string>();
            Action<GeometryHelperLogLevel, string, Exception> writerBefore = GeometryHelperLog.Writer;
            bool enabledBefore = GeometryHelperLog.Enable;
            IReadOnlyList<string> duringEdit;
            try
            {
                GeometryHelperLog.Enable = true;
                GeometryHelperLog.Writer = (level, text, exception) =>
                {
                    if (text != null && text.IndexOf(path, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        lock (logged)
                        {
                            logged.Add(GeometryHelperLog.Format(level, text, exception));
                        }
                    }
                };
                duringEdit = model.Autosave();
            }
            finally
            {
                GeometryHelperLog.Writer = writerBefore;
                GeometryHelperLog.Enable = enabledBefore;
            }

            Assert.Empty(duringEdit);
            Assert.False(File.Exists(copy));
            Assert.Contains(logged, line =>
                line.StartsWith("INFO ", StringComparison.Ordinal)
                && line.IndexOf("autosave skipped", StringComparison.OrdinalIgnoreCase) >= 0
                && line.IndexOf("Block Editor", StringComparison.OrdinalIgnoreCase) >= 0
            );

            // Even after BSAVE, the Block Editor is still open: autosave waits until BCLOSE.
            model.Execute("BSAVE");
            Assert.True(model.IsBlockEditing);
            Assert.Empty(model.Autosave());
            Assert.False(File.Exists(copy));

            // Once BCLOSE ends the Block Editor, autosave writes the committed block edit.
            model.Execute("BCLOSE");
            Assert.False(model.IsBlockEditing);
            Assert.Equal(new[] { copy }, model.Autosave());
            Assert.True(File.Exists(copy));
            Assert.Equal(2, CadDrawingFile.Open(copy).BlockTable["B1"].Count());

            CloseWithoutSavingAll(model);
        }

        [Fact]
        public void NamedDrawingAutosavedBeforeBedit_KeepsEarlierCopyUntouched_AndDiscardNeverWritesBlockEdits()
        {
            MainViewModel model = OpenSavedDrawingWithBlock(out _);
            DrawLine(model, "0,0", "20,0");
            string copy = At("plan.autosave.dxf");

            Assert.Equal(new[] { copy }, model.Autosave());
            Assert.Single(CadDrawingFile.Open(copy).BlockTable["B1"]);

            OpenAndEditB1(model);
            Assert.Empty(model.Autosave());
            Assert.Single(CadDrawingFile.Open(copy).BlockTable["B1"]);

            model.Execute("BCLOSE");
            model.Execute("Discard");
            Assert.False(model.IsBlockEditing);
            Assert.Single(model.Document.Database.BlockTable["B1"]);

            Assert.Equal(new[] { copy }, model.Autosave());
            DxfDatabase saved = CadDrawingFile.Open(copy);
            Assert.Single(saved.BlockTable["B1"]);
            Assert.Single(saved.ModelSpace);

            CloseWithoutSavingAll(model);
        }

        [Fact]
        public void NamedDrawingModifiedBeforeBedit_NotYetAutosaved_IsAutosavedAfterBcloseDiscard()
        {
            MainViewModel model = OpenSavedDrawingWithBlock(out _);
            DrawLine(model, "0,0", "20,0");
            string copy = At("plan.autosave.dxf");

            OpenAndEditB1(model);
            Assert.Empty(model.Autosave());
            Assert.False(File.Exists(copy));

            model.Execute("BCLOSE");
            model.Execute("Discard");
            Assert.False(model.IsBlockEditing);
            Assert.True(model.Document.IsModified);

            Assert.Equal(new[] { copy }, model.Autosave());
            DxfDatabase saved = CadDrawingFile.Open(copy);
            Assert.Single(saved.BlockTable["B1"]);
            Assert.Single(saved.ModelSpace);

            CloseWithoutSavingAll(model);
        }

        [Fact]
        public void OnlyTheDrawingInBlockEditorIsSkipped_AnotherModifiedDrawingIsAutosaved()
        {
            MainViewModel model = OpenSavedDrawingWithBlock(out _);
            OpenAndEditB1(model);

            string otherPath = _folder.Write("other.dxf", TestFiles.Room(out _, out _));
            Assert.True(model.Open(otherPath));
            DrawLine(model, "0,0", "30,0");

            // Switch back to plan.dxf (still in the Block Editor) before autosaving.
            model.Activate(model.FileRows.Single(r => !r.IsHeader && r.Label == "plan.dxf"));
            Assert.True(model.IsBlockEditing);

            string otherCopy = At("other.autosave.dxf");
            Assert.Equal(new[] { otherCopy }, model.Autosave());
            Assert.False(File.Exists(At("plan.autosave.dxf")));
            Assert.True(File.Exists(otherCopy));
            Assert.Equal(4, CadDocument.Open(otherCopy).EntityCount);

            CloseWithoutSavingAll(model);
        }

        [Fact]
        public void UntitledDrawingInBlockEditor_IsSkippedByAutosave_AndAutosavedToTestFolderAfterBcloseSave()
        {
            MainViewModel model = CreateModel();
            model.NewDrawing();
            MakeBlock(model);
            OpenAndEditB1(model);

            Assert.Empty(model.Autosave());
            Assert.False(Directory.Exists(AutosaveDir()));

            model.Execute("BCLOSE");
            model.Execute("Save");
            Assert.False(model.IsBlockEditing);

            string copy = Assert.Single(model.Autosave());
            Assert.Equal(
                Path.GetFullPath(AutosaveDir()),
                Path.GetFullPath(Path.GetDirectoryName(copy)),
                StringComparer.OrdinalIgnoreCase
            );
            Assert.Equal(2, CadDrawingFile.Open(copy).BlockTable["B1"].Count());

            CloseWithoutSavingAll(model);
        }

        [Fact]
        public void CurrentDrawingInBlockEditor_IsSkippedByAutosave_AndAutosavedAfterBcloseSave()
        {
            MainViewModel model = OpenSavedDrawingWithBlock(out _);
            string copy = At("plan.autosave.dxf");

            Assert.True(model.Document.OpenBlockEditor(CadBlockEditor.CurrentDrawing).Succeeded);
            Assert.True(model.IsBlockEditing);
            DrawLine(model, "5,5", "25,25");
            Assert.True(model.Document.IsModified);

            Assert.Empty(model.Autosave());
            Assert.False(File.Exists(copy));

            model.Execute("BCLOSE");
            model.Execute("Save");
            Assert.False(model.IsBlockEditing);

            Assert.Equal(new[] { copy }, model.Autosave());
            Assert.Single(CadDrawingFile.Open(copy).ModelSpace);

            CloseWithoutSavingAll(model);
        }

        [Fact]
        public void AutosaveIfDue_SkippedInBlockEditor_DoesNotRestartClock_AndWritesOnNextCheckAfterBclose()
        {
            MainViewModel model = OpenSavedDrawingWithBlock(out _);
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 10, AutosaveFolder = AutosaveDir() });
            string copy = At("plan.autosave.dxf");
            var t0 = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
            DateTime lastAutosave = t0;

            OpenAndEditB1(model);

            // Before SAVETIME has elapsed, nothing runs.
            Assert.Empty(model.AutosaveIfDue(t0.AddMinutes(9), ref lastAutosave));
            Assert.Equal(t0, lastAutosave);

            // At SAVETIME (10 min), the drawing is skipped in BEDIT and the autosave clock does NOT restart.
            Assert.Empty(model.AutosaveIfDue(t0.AddMinutes(10), ref lastAutosave));
            Assert.False(File.Exists(copy));
            Assert.Equal(t0, lastAutosave);

            // Still in BEDIT a minute later: still skipped, clock still unchanged.
            Assert.Empty(model.AutosaveIfDue(t0.AddMinutes(11), ref lastAutosave));
            Assert.False(File.Exists(copy));
            Assert.Equal(t0, lastAutosave);

            // Once BCLOSE saves the block, the very next 1-minute check writes the copy without waiting 10 minutes.
            model.Execute("BCLOSE");
            model.Execute("Save");
            Assert.False(model.IsBlockEditing);

            DateTime afterClose = t0.AddMinutes(12);
            Assert.Equal(new[] { copy }, model.AutosaveIfDue(afterClose, ref lastAutosave));
            Assert.Equal(afterClose, lastAutosave);
            Assert.Equal(2, CadDrawingFile.Open(copy).BlockTable["B1"].Count());

            // Once no drawing was skipped, the clock restarted at afterClose so the next edit waits SAVETIME.
            DrawLine(model, "0,0", "40,0");
            Assert.Empty(model.AutosaveIfDue(afterClose.AddMinutes(1), ref lastAutosave));
            Assert.Equal(afterClose, lastAutosave);

            DateTime nextDue = afterClose.AddMinutes(10);
            Assert.Equal(new[] { copy }, model.AutosaveIfDue(nextDue, ref lastAutosave));
            Assert.Equal(nextDue, lastAutosave);
            Assert.Single(CadDrawingFile.Open(copy).ModelSpace);

            CloseWithoutSavingAll(model);
        }

        [Fact]
        public void AutosaveIfDue_SkippedForRunningCommandOpenGroupOrRefEdit_DoesNotRestartClock_AndWritesOnNextCheck()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var reference = new DxfBlockReference(new GeoPoint3(0, 0, 0), box);
            database.ModelSpace.AppendEntity(reference);
            string path = _folder.Write("box.dxf", database);
            string copy = At("box.autosave.dxf");

            MainViewModel model = CreateModel();
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 10, AutosaveFolder = AutosaveDir() });
            Assert.True(model.Open(path));

            var t0 = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
            DateTime lastAutosave = t0;

            // 1. Running command: skipped at 10 min, clock stays at t0, written at 11 min once command ends.
            DrawLine(model, "0,0", "10,0");
            model.Execute("LINE");
            model.Execute("0,0");
            Assert.True(model.IsCommandRunning);

            Assert.Empty(model.AutosaveIfDue(t0.AddMinutes(10), ref lastAutosave));
            Assert.False(File.Exists(copy));
            Assert.Equal(t0, lastAutosave);

            model.Escape();
            Assert.False(model.IsCommandRunning);

            DateTime t1 = t0.AddMinutes(11);
            Assert.Equal(new[] { copy }, model.AutosaveIfDue(t1, ref lastAutosave));
            Assert.Equal(t1, lastAutosave);
            Assert.Equal(2, CadDrawingFile.Open(copy).ModelSpace.Count());

            // 2. Open undo group: skipped at t1 + 10 min, clock stays at t1, written at t1 + 11 min after EndGroup.
            model.Document.BeginGroup("PYRUN");
            Assert.True(
                model
                    .Document.ApplyEdit("draw", null, scope =>
                        scope.Append(
                            model.Document.ModelSpace,
                            new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0))
                        )
                    )
                    .Succeeded
            );
            Assert.True(model.Document.IsInGroup);

            Assert.Empty(model.AutosaveIfDue(t1.AddMinutes(10), ref lastAutosave));
            Assert.Equal(t1, lastAutosave);

            model.Document.EndGroup();
            Assert.False(model.Document.IsInGroup);

            DateTime t2 = t1.AddMinutes(11);
            Assert.Equal(new[] { copy }, model.AutosaveIfDue(t2, ref lastAutosave));
            Assert.Equal(t2, lastAutosave);
            Assert.Equal(3, CadDrawingFile.Open(copy).ModelSpace.Count());

            // 3. REFEDIT: skipped at t2 + 10 min, clock stays at t2, written at t2 + 11 min after CloseRefEdit.
            Assert.True(model.Document.OpenRefEdit(new[] { reference.Handle }, null).Succeeded);
            Assert.NotNull(model.Document.RefEdit);
            DrawLine(model, "0,10", "50,10");
            DxfEntity drawn = model.Document.ModelSpace.Block.Last();
            Assert.True(model.Document.AddToRefEdit(new[] { drawn.Handle }).Succeeded);

            Assert.Empty(model.AutosaveIfDue(t2.AddMinutes(10), ref lastAutosave));
            Assert.Equal(t2, lastAutosave);

            Assert.True(model.Document.CloseRefEdit(true).Succeeded);
            Assert.Null(model.Document.RefEdit);

            DateTime t3 = t2.AddMinutes(11);
            Assert.Equal(new[] { copy }, model.AutosaveIfDue(t3, ref lastAutosave));
            Assert.Equal(t3, lastAutosave);
            Assert.Equal(2, CadDrawingFile.Open(copy).BlockTable["BOX"].Count());

            CloseWithoutSavingAll(model);
        }
    }
}
