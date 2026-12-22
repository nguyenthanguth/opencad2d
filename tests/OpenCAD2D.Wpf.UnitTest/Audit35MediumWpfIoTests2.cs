using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit35 MEDIUM WPF findings (#16, #17, #18, #19).
    /// </summary>
    public sealed class Audit35MediumWpfIoTests2 : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // Row #16
        [Fact]
        public void Row16_DropFiles_handles_invalid_path_and_treats_lsp_or_dwg_directory_as_unassociated()
        {
            string room = _folder.Write("room.dxf", TestFiles.Room(out _, out _));
            string lspDir = Path.Combine(_folder.FullPath, "demo.lsp");
            string dwgDir = Path.Combine(_folder.FullPath, "arch.dwg");
            Directory.CreateDirectory(lspDir);
            Directory.CreateDirectory(dwgDir);

            var messages = new System.Collections.Generic.List<string>();
            var model = new MainViewModel { ShowDropMessage = (title, message) => messages.Add(message) };
            Assert.True(model.Open(room));

            // 1. Invalid path character must not throw out of DropFiles.
            model.DropFiles(new[] { @"C:\bad|path\demo.lsp" });

            // 2. Dropping a directory named demo.lsp must show No association, not run (LOAD ...).
            model.DropFiles(new[] { lspDir });
            Assert.Contains(messages, m => m.StartsWith("No association..", StringComparison.Ordinal));
            Assert.DoesNotContain(model.History, line =>
                line.IndexOf("(LOAD", StringComparison.OrdinalIgnoreCase) >= 0
            );

            // 3. Dropping a directory named arch.dwg must not try to Open or -INSERT it.
            messages.Clear();
            model.DropFiles(new[] { dwgDir });
            Assert.Contains(messages, m => m.StartsWith("No association..", StringComparison.Ordinal));
            Assert.Single(model.OpenDocuments);
        }

        // Row #17
        [Fact]
        public void Row17_Cancelled_background_open_disposes_xref_watchers_so_xref_folder_can_be_deleted()
        {
            OnWindowThread(() =>
            {
                string xrefDir = Path.Combine(_folder.FullPath, "xref-watched");
                Directory.CreateDirectory(xrefDir);
                string partPath = Path.Combine(xrefDir, "part.dxf");
                DxfDatabase part = CadTemplate.CreateMetric();
                part.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                CadDrawingFile.Save(part, partPath);

                DxfDatabase host = CadTemplate.CreateMetric();
                host.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 0, 0), host.AttachXref(partPath, "PART"))
                );
                string hostPath = Path.Combine(_folder.FullPath, "host.dxf");
                CadDrawingFile.Save(host, hostPath);

                var reached = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                CadDocument captured = null;
                var model = new MainViewModel();
                model.PrepareOpeningDisplay = (doc, space, progress, stop) =>
                {
                    captured = doc;
                    doc.Xrefs.WatchFiles = true;
                    doc.PrepareDisplay(space, progress, stop);
                    reached.TrySetResult(true);
                    stop.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
                    stop.ThrowIfCancellationRequested();
                };

                Task<bool> opened = model.OpenAsync(hostPath);
                Assert.True(Wait(reached.Task), "Background open did not reach PrepareDisplay.");
                Assert.True(model.CancelOpening());
                Assert.False(Wait(opened));

                // TellClosed must dispose document.Xrefs (stopping watching and ignoring subsequent WatchFiles = true).
                Assert.NotNull(captured);
                Assert.False(captured.Xrefs.WatchFiles);
                captured.Xrefs.WatchFiles = true;
                Assert.False(captured.Xrefs.WatchFiles);
            });
        }

        // Row #18
        [Fact]
        public void Row18_Recover_without_document_and_OpenRecovered_handle_overlong_damaged_dxf_path()
        {
            string deep = _folder.FullPath;

            while (deep.Length < 255)
            {
                deep = Path.Combine(deep, "recover_long_dir_12345");
            }

            Directory.CreateDirectory(CadSettingsFile.LongDirectoryIfNeeded(deep));
            string validPath = Path.Combine(_folder.FullPath, "seed.dxf");
            DxfDatabase seed = CadTemplate.CreateMetric();
            seed.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)));
            CadDrawingFile.Save(seed, validPath);
            string dxfText = File.ReadAllText(validPath);
            // Truncate EOF so normal Open fails and RECOVER repairs it.
            int eof = dxfText.LastIndexOf("EOF", StringComparison.Ordinal);
            string damagedText = eof > 0 ? dxfText.Substring(0, eof) : dxfText;

            string longDamaged = deep + "\\damaged.dxf";
            Assert.True(longDamaged.Length >= 265, "Path length=" + longDamaged.Length);
            File.WriteAllText(CadSettingsFile.LongIfNeeded(longDamaged), damagedText);

            var model = new MainViewModel { AskGetFile = _ => longDamaged };
            model.Execute("RECOVER");

            Assert.True(
                model.HasDocument,
                "RECOVER without a document must recover a damaged DXF over 260 characters."
            );
            Assert.Equal("damaged.dxf (recovered)", model.Title);
        }

        // Row #19
        [Fact]
        public void Row19_File_dialogs_handle_invalid_paths_missing_directories_and_overlong_paths_without_throwing()
        {
            string badPath = @"C:\bad|dir\bad|name.dwg";
            string missingPath = Path.Combine(_folder.FullPath, "does-not-exist", "plan.dwg");
            string overlongPath = Path.Combine(_folder.FullPath, new string('a', 265) + ".dwg");

            // 1. CadWorkspace Open, Plot, Image, and Export dialogs.
            Microsoft.Win32.OpenFileDialog openBad = CadWorkspace.BuildOpenDialog(badPath);
            Assert.True(string.IsNullOrEmpty(openBad.InitialDirectory));
            Microsoft.Win32.OpenFileDialog openMissing = CadWorkspace.BuildOpenDialog(missingPath);
            Assert.True(string.IsNullOrEmpty(openMissing.InitialDirectory));

            Microsoft.Win32.SaveFileDialog plotBad = CadWorkspace.BuildPlotFileDialog(
                Path.Combine(_folder.FullPath, "no-such-folder"),
                badPath
            );
            Assert.True(string.IsNullOrEmpty(plotBad.InitialDirectory));

            Microsoft.Win32.SaveFileDialog imageBad = CadWorkspace.BuildImageFileDialog(
                Path.Combine(_folder.FullPath, "no-such-folder"),
                badPath
            );
            Assert.True(string.IsNullOrEmpty(imageBad.InitialDirectory));

            var exportJob = new CadExportJob("Export Data", new[] { "PDF (*.pdf)" }, "PDF (*.pdf)", overlongPath);
            Microsoft.Win32.FileDialog exportOverlong = CadWorkspace.BuildExportFileDialog(exportJob);
            Assert.True(string.IsNullOrEmpty(exportOverlong.InitialDirectory));

            // 2. AttachReferenceWindow dialog.
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric());
            var attachVm = new AttachReferenceViewModel(new CadAttachRequest(doc, CadAttachKind.Xref));
            Microsoft.Win32.OpenFileDialog attachBad = AttachReferenceWindow.BuildChooseDialog(attachVm, badPath);
            Assert.True(string.IsNullOrEmpty(attachBad.InitialDirectory));

            // 3. PlotStampWindow dialogs.
            Assert.True(string.IsNullOrEmpty(PlotStampWindow.BuildLogFileDialog(badPath).InitialDirectory));
            Assert.True(string.IsNullOrEmpty(PlotStampWindow.BuildLoadParametersDialog(badPath).InitialDirectory));
            Assert.True(string.IsNullOrEmpty(PlotStampWindow.BuildSaveParametersDialog(missingPath).InitialDirectory));

            // 4. PlotStyleEditorWindow dialog.
            Assert.True(string.IsNullOrEmpty(PlotStyleEditorWindow.BuildSaveAsDialog(false, badPath).InitialDirectory));
            Assert.True(
                string.IsNullOrEmpty(PlotStyleEditorWindow.BuildSaveAsDialog(true, missingPath).InitialDirectory)
            );

            // 5. PublishWindow dialog.
            Assert.True(string.IsNullOrEmpty(PublishWindow.BuildSaveListDialog(badPath).InitialDirectory));

            // 6. SheetSetPublishOptionsWindow dialog.
            Assert.True(
                string.IsNullOrEmpty(SheetSetPublishOptionsWindow.BuildPdfFileDialog(badPath).InitialDirectory)
            );
        }

        private static void OnWindowThread(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        private static bool Wait(Task<bool> opened)
        {
            var frame = new DispatcherFrame();
            opened.ContinueWith(_ => frame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
            var timeout = new DispatcherTimer(
                TimeSpan.FromSeconds(30),
                DispatcherPriority.Normal,
                (s, e) => frame.Continue = false,
                Dispatcher.CurrentDispatcher
            );
            Dispatcher.PushFrame(frame);
            timeout.Stop();
            Assert.True(opened.IsCompleted, "The opening did not end within 30 seconds.");
            return opened.Result;
        }
    }
}
