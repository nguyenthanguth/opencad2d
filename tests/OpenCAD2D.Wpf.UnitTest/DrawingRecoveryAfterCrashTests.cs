using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// DRAWINGRECOVERY after a crash and restart: scanning recent-file folders with no drawing open, deduplicating and
    /// ordering copies deterministically, skipping missing or unusable folders quietly, and skipping copies deleted before
    /// <see cref="MainViewModel.BackupLines(IReadOnlyList{MainViewModel.BackupCopy})"/> reads their size.
    /// </summary>
    public sealed class DrawingRecoveryAfterCrashTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void DrawingRecovery_WithNoDrawingOpen_ListsAutosaveCopyBesideARecentFile()
        {
            string drawing = _folder.Write("plan.dxf", TestFiles.Room(out _, out _));
            string settingsPath = Path.Combine(_folder.FullPath, "settings.json");

            // First session: open, modify, autosave, persist settings, then abandon without closing cleanly (crash).
            var beforeCrash = new MainViewModel();
            beforeCrash.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            Assert.True(beforeCrash.Open(drawing));
            Assert.True(
                beforeCrash
                    .Document.ApplyEdit("LINE", null, scope =>
                        scope.Append(
                            beforeCrash.Document.ModelSpace,
                            new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
                        )
                    )
                    .Succeeded
            );
            string copy = Assert.Single(beforeCrash.Autosave());
            beforeCrash.Settings.Save(settingsPath);

            // Restarted session: no drawing open, recent files loaded from settings.
            var afterRestart = new MainViewModel();
            afterRestart.ApplySettings(GlobalSettings.Load(settingsPath));
            Assert.False(afterRestart.HasDocument);

            afterRestart.Execute("DRAWINGRECOVERY");

            Assert.Contains("Backup files:", afterRestart.History);
            string listed = Assert.Single(afterRestart.History, l => l.Contains(" KB  saved "));
            Assert.StartsWith("  1  plan.autosave.dxf  ", listed);
            Assert.Equal("Open the one wanted with OPEN.", afterRestart.History.Last());

            DrawingRecoveryViewModel palette = null;
            afterRestart.ShowDrawingRecovery = vm => palette = vm;
            afterRestart.Execute("DRM");

            Assert.NotNull(palette);
            BackupFileRow row = Assert.Single(palette.Copies);
            Assert.Equal("plan.autosave.dxf", row.Name);
            Assert.Equal("plan.dxf", row.Original);
            Assert.True(palette.Open());
            Assert.Equal(Path.GetFullPath(copy), Path.GetFullPath(afterRestart.Document.FileName));
        }

        [Fact]
        public void DrawingRecovery_ScansEachFolderOnce_DoesNotListCopiesTwice_AndKeepsTieBrokenOrder()
        {
            string folderB = Path.Combine(_folder.FullPath, "sub_b");
            string folderA = Path.Combine(_folder.FullPath, "sub_a");
            Directory.CreateDirectory(folderB);
            Directory.CreateDirectory(folderA);

            string alpha = Path.Combine(folderA, "alpha.dxf");
            string beta = Path.Combine(folderA, "beta.dxf");
            string plan = Path.Combine(folderB, "plan.dxf");
            TestFiles.Room(out _, out _).Save(alpha);
            TestFiles.Room(out _, out _).Save(beta);
            TestFiles.Room(out _, out _).Save(plan);

            File.Copy(alpha, Path.Combine(folderA, "alpha.autosave.dxf"));
            File.Copy(alpha, Path.Combine(folderA, "alpha.autosave.dwg"));
            File.Copy(alpha, Path.Combine(folderA, "alpha.autosave1.dxf"));
            File.Copy(beta, Path.Combine(folderA, "beta.autosave.dxf"));
            File.Copy(plan, Path.Combine(folderB, "plan.autosave.dxf"));

            var settings = new GlobalSettings();
            var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            settings.NoteFileOpened(plan, start);
            settings.NoteFileOpened(Path.Combine(folderB.ToUpperInvariant(), "other.dxf"), start.AddMinutes(1));
            settings.NoteFileOpened(beta, start.AddMinutes(2));
            settings.NoteFileOpened(alpha, start.AddMinutes(3));

            var model = new MainViewModel();
            model.ApplySettings(settings);
            // Open alpha.dxf so folderA is present in both _files and _settings.RecentFiles.
            Assert.True(model.Open(alpha));

            DrawingRecoveryViewModel palette = null;
            model.ShowDrawingRecovery = vm => palette = vm;
            model.Execute("DRAWINGRECOVERY");

            Assert.NotNull(palette);
            Assert.Equal(
                new[]
                {
                    "alpha.autosave.dwg",
                    "alpha.autosave.dxf",
                    "alpha.autosave1.dxf",
                    "beta.autosave.dxf",
                    "plan.autosave.dxf",
                },
                palette.Copies.Select(c => c.Name)
            );
        }

        [Fact]
        public void DrawingRecovery_SkipsMissingAndUnusableRecentFoldersQuietly()
        {
            string existing = Path.Combine(_folder.FullPath, "present");
            string missing = Path.Combine(_folder.FullPath, "deleted");
            Directory.CreateDirectory(existing);
            string plan = Path.Combine(existing, "plan.dxf");
            TestFiles.Room(out _, out _).Save(plan);
            File.Copy(plan, Path.Combine(existing, "plan.autosave.dxf"));

            var settings = new GlobalSettings();
            var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            settings.NoteFileOpened(Path.Combine(missing, "gone.dxf"), start);
            settings.NoteFileOpened("relative.dxf", start.AddMinutes(1));
            settings.NoteFileOpened(@"C:\", start.AddMinutes(2));
            settings.NoteFileOpened(@"C:\bad|dir\plan.dxf", start.AddMinutes(3));
            settings.NoteFileOpened(plan, start.AddMinutes(4));

            var model = new MainViewModel();
            model.ApplySettings(settings);
            Assert.False(model.HasDocument);

            model.Execute("DRAWINGRECOVERY");

            string listed = Assert.Single(model.History, l => l.Contains(" KB  saved "));
            Assert.StartsWith("  1  plan.autosave.dxf  ", listed);

            // When only missing folders are in recent files, report none quietly.
            var missingOnly = new GlobalSettings();
            missingOnly.NoteFileOpened(Path.Combine(missing, "gone.dxf"), start);
            var emptyModel = new MainViewModel();
            emptyModel.ApplySettings(missingOnly);

            emptyModel.Execute("DRAWINGRECOVERY");

            Assert.Equal("No backup files were found beside the drawings listed.", emptyModel.History.Last());
        }

        [Fact]
        public void BackupLines_SkipsACopyDeletedMeanwhile_AndRenumbersTheRemainingCopies()
        {
            string gone = _folder.Write("gone.autosave.dxf", TestFiles.Room(out _, out _));
            string kept = _folder.Write("kept.autosave.dxf", TestFiles.Room(out _, out _));
            File.Delete(gone);

            var copies = new[]
            {
                new MainViewModel.BackupCopy(gone, "gone", 0),
                new MainViewModel.BackupCopy(kept, "kept", 0),
            };

            string[] lines = MainViewModel
                .BackupLines(copies, out IReadOnlyList<MainViewModel.BackupCopy> listed)
                .ToArray();

            Assert.Equal(2, lines.Length);
            Assert.Equal("Backup files:", lines[0]);
            Assert.StartsWith("  1  kept.autosave.dxf  ", lines[1]);
            Assert.Equal(kept, Assert.Single(listed).Path);
        }

        [Fact]
        public void BackupLines_WhenEveryCopyWasDeletedMeanwhile_ReportsNoBackupFiles()
        {
            string gone = _folder.Write("gone.autosave.dxf", TestFiles.Room(out _, out _));
            File.Delete(gone);

            var copies = new[] { new MainViewModel.BackupCopy(gone, "gone", 0) };

            string[] lines = MainViewModel
                .BackupLines(copies, out IReadOnlyList<MainViewModel.BackupCopy> listed)
                .ToArray();

            Assert.Equal(new[] { "No backup files were found beside the drawings listed." }, lines);
            Assert.Empty(listed);
        }
    }
}
