using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit35 MEDIUM WPF findings (#16, #18, #19).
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

        // Row #18
        [Fact]
        public void Row18_Open_on_reserved_device_path_does_not_throw_through_OpenRecovered_IsDwgFile()
        {
            var model = new MainViewModel();
            string conDxf = Path.Combine(_folder.FullPath, "CON.dxf");

            // CadDocument.Open throws ArgumentException; MainViewModel.Open delegates to OpenRecovered -> IsDwgFile,
            // which must catch ArgumentException/NotSupportedException instead of crashing out of Open.
            bool opened = model.Open(conDxf);
            Assert.False(opened);
            Assert.Contains(model.History, line => line.StartsWith("Cannot open ", StringComparison.Ordinal));
        }

        // Row #19
        [Fact]
        public void Row19_CadGetFileDialog_helpers_handle_invalid_paths_and_missing_directories()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog();
            CadGetFileDialog.ApplyInitialPath(dialog, @"C:\bad|dir\bad|name.dwg", setDirectory: true);
            Assert.True(string.IsNullOrEmpty(dialog.InitialDirectory));

            string missingDir = Path.Combine(_folder.FullPath, "does-not-exist", "plan.dwg");
            Assert.Null(CadGetFileDialog.SafeExistingDirectory(missingDir));
        }
    }
}
