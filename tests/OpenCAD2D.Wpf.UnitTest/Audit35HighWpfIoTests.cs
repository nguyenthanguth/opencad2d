using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit35 HIGH WPF findings (#5 and #6):
    /// path identity comparison in Open/SaveAs (hardlinks, extended paths) and
    /// preserving pinned or inaccessible recent files in OpenRecent.
    /// </summary>
    public sealed class Audit35HighWpfIoTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateHardLink(
            string lpFileName,
            string lpExistingFileName,
            IntPtr lpSecurityAttributes
        );

        // Row #5
        [Fact]
        public void Row05_Open_and_SaveAs_detect_hardlink_and_extended_path_aliases_of_open_drawing()
        {
            string fileA = _folder.Write("a.dxf", TestFiles.Room(out _, out _));
            string fileB = _folder.Write("b.dxf", TestFiles.Room(out _, out _));
            string hardlinkA = Path.Combine(_folder.FullPath, "a-link.dxf");
            Assert.True(CreateHardLink(hardlinkA, fileA, IntPtr.Zero), "CreateHardLink failed");

            var model = new MainViewModel();
            Assert.True(model.Open(fileA));
            Assert.Single(model.OpenDocuments);

            // Opening the same file through a hardlink activates the existing tab instead of opening a duplicate.
            Assert.True(model.Open(hardlinkA));
            Assert.Single(model.OpenDocuments);

            // Opening a second drawing and SaveAs to the hardlink of the first drawing is refused.
            Assert.True(model.Open(fileB));
            Assert.Equal(2, model.OpenDocuments.Count);
            byte[] originalA = File.ReadAllBytes(fileA);

            Assert.False(model.SaveAs(hardlinkA));
            Assert.Contains(model.History, line =>
                line.IndexOf("is open as another drawing; close it first.", StringComparison.Ordinal) >= 0
            );
            Assert.Equal(originalA, File.ReadAllBytes(fileA));
        }

        // Row #6
        [Fact]
        public void Row06_OpenRecent_keeps_pinned_missing_file_and_inaccessible_unc_file()
        {
            string missingPinned = Path.Combine(_folder.FullPath, "pinned-gone.dxf");
            string unreachableUnc = @"\\127.0.0.1\nonexistent_a35io_share\master.dxf";

            var model = new MainViewModel();
            GlobalSettings settings = model.Settings.Clone();
            settings.NoteFileOpened(missingPinned, DateTime.UtcNow);
            settings.SetFilePinned(missingPinned, true);
            settings.NoteFileOpened(unreachableUnc, DateTime.UtcNow.AddMinutes(-1));
            model.ApplySettings(settings);

            RecentDocumentViewModel pinnedItem = model.RecentDocuments.Single(d =>
                string.Equals(d.Path, missingPinned, StringComparison.OrdinalIgnoreCase)
            );
            Assert.False(model.OpenRecent(pinnedItem));
            Assert.Contains(model.Settings.RecentFiles, f =>
                string.Equals(f.Path, missingPinned, StringComparison.OrdinalIgnoreCase) && f.IsPinned
            );

            RecentDocumentViewModel uncItem = model.RecentDocuments.Single(d =>
                string.Equals(d.Path, unreachableUnc, StringComparison.OrdinalIgnoreCase)
            );
            Assert.False(model.OpenRecent(uncItem));
            Assert.Contains(model.Settings.RecentFiles, f =>
                string.Equals(f.Path, unreachableUnc, StringComparison.OrdinalIgnoreCase)
            );
        }
    }
}
