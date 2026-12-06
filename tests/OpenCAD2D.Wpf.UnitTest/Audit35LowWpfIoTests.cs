using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit35 LOW WPF findings (#28, #29).
    /// </summary>
    public sealed class Audit35LowWpfIoTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // Row #28
        [Fact]
        public void Row28_ListFolder_ignores_files_with_longer_extensions_like_dwg_old_and_dxf2()
        {
            string realDxf = _folder.Write("plan.dxf", TestFiles.Room(out _, out _));
            File.WriteAllText(Path.Combine(_folder.FullPath, "plan.dwg_old"), "not a dwg");
            File.WriteAllText(Path.Combine(_folder.FullPath, "plan.dxf2"), "not a dxf");

            var model = new MainViewModel();
            model.ApplySettings(new GlobalSettings { DrawingsShowOpenOnly = false });
            Assert.True(model.Open(realDxf));

            string[] listed = model.FileRows.Select(f => f.Label).ToArray();
            Assert.Contains("plan.dxf", listed);
            Assert.DoesNotContain("plan.dwg_old", listed);
            Assert.DoesNotContain("plan.dxf2", listed);
        }

        // Row #29
        [Fact]
        public async Task Row29_RecentDocumentViewModel_handles_bad_path_and_distinguishes_inaccessible_from_not_found()
        {
            string badPath = @"C:\bad|dir\bad|name.dxf";
            string unreachableUnc = @"\\127.0.0.1\nonexistent_a35io_share\master.dxf";

            var model = new MainViewModel();
            GlobalSettings settings = model.Settings.Clone();
            settings.NoteFileOpened(badPath, DateTime.UtcNow);
            settings.NoteFileOpened(unreachableUnc, DateTime.UtcNow.AddMinutes(-1));
            model.ApplySettings(settings);

            RecentDocumentViewModel badItem = model.RecentDocuments.Single(d =>
                string.Equals(d.Path, badPath, StringComparison.OrdinalIgnoreCase)
            );
            Assert.Equal("bad|name.dxf", badItem.Name);

            RecentDocumentViewModel uncItem = model.RecentDocuments.Single(d =>
                string.Equals(d.Path, unreachableUnc, StringComparison.OrdinalIgnoreCase)
            );
            await uncItem.WhenRead();
            Assert.Equal("unavailable", uncItem.ModifiedText);
        }
    }
}
