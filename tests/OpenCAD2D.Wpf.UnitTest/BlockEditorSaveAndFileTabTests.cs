using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Saves refused in the Block Editor (U56-01), untitled Save ending a running command before SaveAsRequested
    /// (U56-14), and file tab menu New... running NEW with Select Template (U56-09).
    /// </summary>
    public sealed class BlockEditorSaveAndFileTabTests : IDisposable
    {
        private sealed class InlineDispatcher : ICadRemoteDispatcher
        {
            public void Invoke(Action action) => action();
        }

        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void InBlockEditor_SaveSaveAsSaveAllAndSaveAsTemplate_AreRefusedWithFileUnchangedAndNoSaveAsRequested()
        {
            MainViewModel model = OpenSavedDrawingWithBlockInBedit(out string path);
            int saveAsRequests = 0;
            int templateOptions = 0;
            model.SaveAsRequested += (sender, e) => saveAsRequests++;
            model.ShowTemplateOptions = dialog =>
            {
                templateOptions++;
                return false;
            };

            int before = model.History.Count;
            Assert.False(model.Save());
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Single(CadDrawingFile.Open(path).BlockTable["B1"]);
            Assert.True(model.Document.IsModified);
            Assert.Equal(0, saveAsRequests);

            before = model.History.Count;
            model.SaveCommand.Execute(null);
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Single(CadDrawingFile.Open(path).BlockTable["B1"]);
            Assert.Equal(0, saveAsRequests);

            before = model.History.Count;
            model.RequestSaveAs();
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Equal(0, saveAsRequests);

            string otherPath = Path.Combine(_folder.FullPath, "copy.dxf");
            before = model.History.Count;
            Assert.False(model.SaveAs(otherPath));
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.False(File.Exists(otherPath));

            string templatePath = Path.Combine(_folder.FullPath, "tpl.dwt");
            before = model.History.Count;
            Assert.False(model.SaveAs(templatePath, CadExportJob.Template));
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Equal(0, templateOptions);
            Assert.False(File.Exists(templatePath));

            before = model.History.Count;
            Assert.False(model.SaveAllDocuments());
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Single(CadDrawingFile.Open(path).BlockTable["B1"]);
            Assert.Equal(0, saveAsRequests);

            before = model.History.Count;
            model.SaveAsTemplate();
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Equal(0, saveAsRequests);

            FileRowViewModel row = model.FileRows.Single(r => !r.IsHeader && r.Label == "plan.dxf");
            before = model.History.Count;
            Run(model.FileRowMenu(row), "Save");
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Single(CadDrawingFile.Open(path).BlockTable["B1"]);
            Assert.Equal(0, saveAsRequests);
        }

        [Fact]
        public void InBlockEditor_OnUntitledDrawing_SaveRequestSaveAsAndSaveAsTemplate_DoNotRaiseSaveAsRequested()
        {
            var model = new MainViewModel();
            model.StubDialogs();
            model.NewDrawing();
            MakeBlockAndEditInBedit(model);
            int saveAsRequests = 0;
            model.SaveAsRequested += (sender, e) => saveAsRequests++;

            int before = model.History.Count;
            Assert.False(model.Save());
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Equal(0, saveAsRequests);

            before = model.History.Count;
            model.RequestSaveAs();
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Equal(0, saveAsRequests);

            before = model.History.Count;
            model.SaveAsTemplate();
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Equal(0, saveAsRequests);
        }

        [Fact]
        public void InBlockEditor_CloseAnsweredSave_FailsAndKeepsDrawingAndBlockEditorOpen()
        {
            MainViewModel model = OpenSavedDrawingWithBlockInBedit(out string path);
            model.AskSaveChanges = document => CadSaveChoice.Save;
            model.AskSaveAll = list => CadSaveChoice.Save;

            int before = model.History.Count;
            Assert.False(model.CloseDocument());
            Assert.True(model.HasDocument);
            Assert.True(model.IsBlockEditing);
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Single(CadDrawingFile.Open(path).BlockTable["B1"]);

            before = model.History.Count;
            Assert.False(model.ConfirmExit());
            Assert.True(model.HasDocument);
            Assert.True(model.IsBlockEditing);
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Single(CadDrawingFile.Open(path).BlockTable["B1"]);
        }

        [Fact]
        public void UntitledSave_DuringRunningCommand_EndsCommandBeforeSaveAsRequested()
        {
            var model = new MainViewModel();
            model.StubDialogs();
            model.NewDrawing();
            model.Execute("LINE");
            model.Execute("0,0");
            Assert.True(model.IsCommandRunning);

            var runningAtSaveAs = new List<bool>();
            model.SaveAsRequested += (sender, e) => runningAtSaveAs.Add(model.IsCommandRunning);

            model.Save();

            Assert.Equal(new[] { false }, runningAtSaveAs);
            Assert.False(model.IsCommandRunning);
        }

        [Fact]
        public void UntitledSave_WhileSavingForRun_KeepsCommandRunningAtSaveAsRequested()
        {
            var model = new MainViewModel();
            model.StubDialogs();
            model.NewDrawing();
            model.Execute("LINE");
            model.Execute("0,0");
            Assert.True(model.IsCommandRunning);

            var runningAtSaveAs = new List<bool>();
            model.SaveAsRequested += (sender, e) => runningAtSaveAs.Add(model.IsCommandRunning);

            model.Session.SavingForRun = true;
            try
            {
                model.Save();
            }
            finally
            {
                model.Session.SavingForRun = false;
            }

            Assert.Equal(new[] { true }, runningAtSaveAs);
            Assert.True(model.IsCommandRunning);
        }

        [Fact]
        public void FileRowMenuAndFileListMenu_New_RunsNewWithSelectTemplate()
        {
            var model = new MainViewModel { IsFileListShown = true };
            model.StubDialogs();
            model.NewDrawing();
            FileRowViewModel row = model.FileRows.Single(r => !r.IsHeader);

            var shown = new List<bool>();
            model.ShowSelectTemplate = dialog =>
            {
                shown.Add(model.IsCommandRunning);
                return false;
            };

            model.Execute("LINE");
            model.Execute("0,0");
            Assert.True(model.IsCommandRunning);

            Run(model.FileRowMenu(row), "New...");

            Assert.Equal(new[] { false }, shown);
            Assert.Equal(1, model.FileRows.Count(r => r.IsOpen));

            model.Execute("LINE");
            model.Execute("0,0");
            Assert.True(model.IsCommandRunning);

            Run(model.FileListMenu(), "New...");

            Assert.Equal(new[] { false, false }, shown);
            Assert.Equal(1, model.FileRows.Count(r => r.IsOpen));
        }

        [Fact]
        public void InBlockEditor_SaveAll_SavesOtherModifiedDrawingWhileRefusingDrawingInBlockEditor()
        {
            MainViewModel model = OpenSavedDrawingWithBlockInBedit(out string planPath);
            string otherPath = _folder.Write("other.dxf", TestFiles.Room(out _, out _));
            Assert.True(model.Open(otherPath));
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("50,0");
            model.Enter();
            Assert.True(model.Document.IsModified);
            Assert.Equal(3, CadDocument.Open(otherPath).EntityCount);

            // Switch back to plan.dxf (still in the Block Editor) and run Save All.
            model.Activate(model.FileRows.Single(r => !r.IsHeader && r.Label == "plan.dxf"));
            Assert.True(model.IsBlockEditing);

            int before = model.History.Count;
            Assert.False(model.SaveAllDocuments());
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(before));
            Assert.Single(CadDrawingFile.Open(planPath).BlockTable["B1"]);
            Assert.True(model.IsBlockEditing);
            Assert.True(model.Document.IsModified);
            Assert.Equal(4, CadDocument.Open(otherPath).EntityCount);
            Assert.False(model.FileRows.Single(r => !r.IsHeader && r.Label == "other.dxf").HasUnsavedChanges);
        }

        [Fact]
        public void InBlockEditor_RemoteSaveAndSaveAs_ThrowNotAllowed_AndSaveCopyStillWrites()
        {
            MainViewModel model = OpenSavedDrawingWithBlockInBedit(out string planPath);
            var host = new CadAppRemoteHost(model, () => "plan.dxf - OpenCAD2D", Dispatcher.CurrentDispatcher);
            string files = Path.Combine(_folder.FullPath, "remote");
            string saveAsPath = Path.Combine(_folder.FullPath, "remote-saveas.dxf");
            string copyPath = Path.Combine(_folder.FullPath, "remote-copy.dxf");

            using (var server = new CadRemoteServer(host, new InlineDispatcher(), files, "u56a"))
            {
                server.Start();

                using (var app = new CadApplication(CadApplication.GetRunning(files).Single()))
                {
                    CadRemoteDocument remote = app.ActiveDocument;

                    CadRemoteException saveError = Assert.Throws<CadRemoteException>(() => remote.Save());
                    Assert.Contains(CadBlockEditor.NotAllowed, saveError.Message, StringComparison.Ordinal);
                    Assert.Single(CadDrawingFile.Open(planPath).BlockTable["B1"]);

                    CadRemoteException saveAsError = Assert.Throws<CadRemoteException>(() => remote.SaveAs(saveAsPath));
                    Assert.Contains(CadBlockEditor.NotAllowed, saveAsError.Message, StringComparison.Ordinal);
                    Assert.False(File.Exists(saveAsPath));

                    CadRemoteSavedCopy copy = remote.SaveCopy(copyPath, "dxf", null, true);
                    Assert.Equal(copyPath, copy.Path, ignoreCase: true);
                    Assert.True(File.Exists(copyPath));
                    Assert.Single(CadDrawingFile.Open(planPath).BlockTable["B1"]);
                    Assert.True(model.Document.IsModified);
                }
            }
        }

        private MainViewModel OpenSavedDrawingWithBlockInBedit(out string path)
        {
            var model = new MainViewModel { IsFileListShown = true };
            model.StubDialogs();
            model.NewDrawing();
            MakeBlock(model);
            path = Path.Combine(_folder.FullPath, "plan.dxf");
            Assert.True(model.SaveAs(path));
            Assert.Single(CadDrawingFile.Open(path).BlockTable["B1"]);
            OpenAndEditB1InBedit(model);
            Assert.Equal(2, model.Document.Database.BlockTable["B1"].Count());
            return model;
        }

        private static void MakeBlockAndEditInBedit(MainViewModel model)
        {
            MakeBlock(model);
            OpenAndEditB1InBedit(model);
        }

        private static void MakeBlock(MainViewModel model)
        {
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("100,100");
            model.Enter();
            model.Execute("-BLOCK");
            model.Execute("B1");
            model.Execute("0,0");
            model.Execute("L");
            model.Enter();
        }

        private static void OpenAndEditB1InBedit(MainViewModel model)
        {
            model.Execute("-BEDIT");
            model.Execute("B1");
            Assert.True(model.IsBlockEditing);
            model.Execute("LINE");
            model.Execute("10,10");
            model.Execute("50,50");
            model.Enter();
            Assert.True(model.Document.IsModified);
        }

        private static void Run(IEnumerable<CadMenuItemViewModel> menu, string header)
        {
            CadMenuItemViewModel item = menu.Single(i => i.Header == header);
            Assert.True(item.Command.CanExecute(null));
            item.Command.Execute(null);
        }
    }
}
