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
    /// Untitled drawings autosaved to the autosave folder (Drawing1, Drawing2), cleaned up on normal close or save, kept
    /// across a crash, and offered once automatically by the Drawing Recovery Manager at start.
    /// </summary>
    public sealed class UntitledAutosaveAndRecoveryTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string SettingsFile() => Path.Combine(_folder.FullPath, "settings.json");

        private string AutosaveDir() => Path.Combine(_folder.FullPath, "Autosave");

        private static void AddLine(MainViewModel model, double y = 0)
        {
            CadDocument document = model.Document;
            Assert.True(
                document
                    .ApplyEdit("LINE", null, scope =>
                        scope.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)))
                    )
                    .Succeeded
            );
        }

        [Fact]
        public void UntitledDrawing_IsAutosavedToTheAutosaveFolder_AndOverwrittenOnNextAutosave()
        {
            var model = new MainViewModel { SettingsPath = SettingsFile() };
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            model.NewDrawing();
            Assert.False(model.Document.HasFile);

            // An unmodified untitled drawing needs no copy yet.
            Assert.Empty(model.Autosave());

            AddLine(model, 1);
            IReadOnlyList<string> first = model.Autosave();

            string copy = Assert.Single(first);
            Assert.True(File.Exists(copy));
            Assert.Equal(
                Path.GetFullPath(AutosaveDir()),
                Path.GetFullPath(Path.GetDirectoryName(copy)),
                StringComparer.OrdinalIgnoreCase
            );
            Assert.Contains("Drawing1", Path.GetFileName(copy), StringComparison.OrdinalIgnoreCase);

            // Second autosave with no new edit writes nothing.
            Assert.Empty(model.Autosave());

            // Another edit overwrites the same copy rather than creating a second file.
            AddLine(model, 2);
            IReadOnlyList<string> second = model.Autosave();
            Assert.Equal(new[] { copy }, second);
            Assert.Single(Directory.GetFiles(AutosaveDir()));
            Assert.Equal(2, CadDocument.Open(copy).EntityCount);
        }

        [Fact]
        public void TwoUntitledDrawings_GetTwoDistinctCopies_AndTwoRunningAppsDoNotClash()
        {
            var appA = new MainViewModel { SettingsPath = SettingsFile() };
            appA.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            appA.NewDrawing();
            AddLine(appA, 1);
            appA.NewDrawing();
            AddLine(appA, 2);

            IReadOnlyList<string> copiesA = appA.Autosave();
            Assert.Equal(2, copiesA.Count);
            Assert.Equal(2, copiesA.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Contains(copiesA, p => Path.GetFileName(p).Contains("Drawing1"));
            Assert.Contains(copiesA, p => Path.GetFileName(p).Contains("Drawing2"));

            // A second app instance with its own Drawing1 writes a distinct copy that does not clash with appA's.
            var appB = new MainViewModel { SettingsPath = SettingsFile() };
            appB.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            appB.NewDrawing();
            AddLine(appB, 3);

            string copyB = Assert.Single(appB.Autosave());
            Assert.DoesNotContain(copyB, copiesA, StringComparer.OrdinalIgnoreCase);
            Assert.Equal(3, Directory.GetFiles(AutosaveDir()).Length);

            // Closing appA cleanly removes only appA's copies, leaving appB's copy intact.
            appA.AskSaveAll = _ => CadSaveChoice.DontSave;
            Assert.True(appA.ConfirmExit());
            Assert.All(copiesA, p => Assert.False(File.Exists(p)));
            Assert.True(File.Exists(copyB));
        }

        [Fact]
        public void UntitledAutosaveCopy_IsDeletedOnNormalCloseAndSaveAs()
        {
            var model = new MainViewModel { SettingsPath = SettingsFile() };
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            model.NewDrawing();
            AddLine(model, 1);

            string copy = Assert.Single(model.Autosave());
            Assert.True(File.Exists(copy));

            model.AskSaveChanges = _ => CadSaveChoice.DontSave;
            Assert.True(model.CloseDocument());
            Assert.False(File.Exists(copy));

            // Saving an untitled drawing via SaveAs also removes its untitled autosave copy.
            model.NewDrawing();
            AddLine(model, 2);
            string secondCopy = Assert.Single(model.Autosave());
            Assert.True(File.Exists(secondCopy));

            string savedPath = Path.Combine(_folder.FullPath, "saved.dxf");
            Assert.True(model.SaveAs(savedPath));
            Assert.False(File.Exists(secondCopy));
        }

        [Fact]
        public void Startup_WithCrashCopiesLeftBehind_OpensRecoveryManagerOnce_AndRecoversUntitledDrawing()
        {
            // First session: create and modify an untitled drawing, autosave, then abandon (crash).
            var beforeCrash = new MainViewModel { SettingsPath = SettingsFile() };
            beforeCrash.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            beforeCrash.NewDrawing();
            AddLine(beforeCrash, 1);
            AddLine(beforeCrash, 2);
            string crashCopy = Assert.Single(beforeCrash.Autosave());
            Assert.True(File.Exists(crashCopy));

            // Next start: recovery palette opens automatically once.
            var afterRestart = new MainViewModel { SettingsPath = SettingsFile() };
            var palettes = new List<DrawingRecoveryViewModel>();
            afterRestart.ShowDrawingRecovery = vm => palettes.Add(vm);
            afterRestart.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });

            DrawingRecoveryViewModel palette = Assert.Single(palettes);
            BackupFileRow row = Assert.Single(palette.Copies);
            Assert.Equal(Path.GetFullPath(crashCopy), Path.GetFullPath(row.Path), StringComparer.OrdinalIgnoreCase);
            Assert.Equal("Drawing1.dwg", row.Original);

            // Reapplying settings later (e.g. from Options) does not pop recovery again.
            afterRestart.ApplySettings(new GlobalSettings { AutosaveMinutes = 10 });
            Assert.Single(palettes);

            // Opening the untitled crash copy opens it as an untitled drawing (HasFile == false) without polluting Recent.
            Assert.True(palette.Open());
            Assert.True(afterRestart.HasDocument);
            Assert.False(afterRestart.Document.HasFile);
            Assert.Equal("Drawing1.dwg", afterRestart.Document.Title);
            Assert.Equal(2, afterRestart.Document.EntityCount);
            Assert.Empty(afterRestart.RecentDocuments);
        }

        [Fact]
        public void Startup_WithNamedCrashCopyBesideRecentFile_OpensRecoveryManagerOnce()
        {
            string drawing = _folder.Write("plan.dxf", TestFiles.Room(out _, out _));
            string settingsPath = SettingsFile();

            var beforeCrash = new MainViewModel { SettingsPath = settingsPath };
            beforeCrash.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            Assert.True(beforeCrash.Open(drawing));
            AddLine(beforeCrash, 1);
            string copy = Assert.Single(beforeCrash.Autosave());
            beforeCrash.Settings.Save(settingsPath);

            var afterRestart = new MainViewModel { SettingsPath = settingsPath };
            var palettes = new List<DrawingRecoveryViewModel>();
            afterRestart.ShowDrawingRecovery = vm => palettes.Add(vm);
            afterRestart.ApplySettings(GlobalSettings.Load(settingsPath));

            DrawingRecoveryViewModel palette = Assert.Single(palettes);
            BackupFileRow row = Assert.Single(palette.Copies);
            Assert.Equal("plan.autosave.dxf", row.Name);
            Assert.Equal("plan.dxf", row.Original);
            Assert.True(palette.Open());
            Assert.Equal(Path.GetFullPath(copy), Path.GetFullPath(afterRestart.Document.FileName));
        }

        [Fact]
        public void Startup_WithNoCrashCopies_DoesNotOpenRecoveryManager()
        {
            var model = new MainViewModel { SettingsPath = SettingsFile() };
            var palettes = new List<DrawingRecoveryViewModel>();
            model.ShowDrawingRecovery = vm => palettes.Add(vm);
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });

            Assert.Empty(palettes);
        }

        [Fact]
        public void AutosaveFolderSetting_DefaultsToLocalAppDataAutosave_PersistsInJson_AndRoutesUntitledCopies()
        {
            string expectedDefault = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenCAD2D",
                "Autosave"
            );
            Assert.Equal(expectedDefault, GlobalSettings.DefaultAutosaveFolder);
            Assert.Equal(string.Empty, new GlobalSettings().AutosaveFolder);
            Assert.Equal(expectedDefault, new GlobalSettings().EffectiveAutosaveFolder);

            string customFolder = Path.Combine(_folder.FullPath, "custom-autosave");
            string settingsPath = SettingsFile();
            new GlobalSettings { AutosaveMinutes = 5, AutosaveFolder = customFolder }.Save(settingsPath);
            GlobalSettings loaded = GlobalSettings.Load(settingsPath);
            Assert.Equal(customFolder, loaded.AutosaveFolder);
            Assert.Equal(customFolder, loaded.EffectiveAutosaveFolder);

            var model = new MainViewModel { SettingsPath = settingsPath };
            model.ApplySettings(loaded);
            model.NewDrawing();
            AddLine(model, 1);
            string copy = Assert.Single(model.Autosave());
            Assert.Equal(
                Path.GetFullPath(customFolder),
                Path.GetFullPath(Path.GetDirectoryName(copy)),
                StringComparer.OrdinalIgnoreCase
            );

            // Command-line DRAWINGRECOVERY also finds and opens the untitled copy as an untitled drawing.
            var afterRestart = new MainViewModel { SettingsPath = settingsPath };
            afterRestart.ApplySettings(loaded);
            afterRestart.NewDrawing();
            afterRestart.Execute("DRAWINGRECOVERY");
            Assert.Contains(afterRestart.History, l => l.Contains("Drawing1.dwg_") && l.Contains(" KB  saved "));
            afterRestart.Execute("1");
            Assert.False(afterRestart.Document.HasFile);
            Assert.Equal(1, afterRestart.Document.EntityCount);

            // Switching to DWG format writes a .dwg copy and normal close removes both formats written in this run.
            model.ApplySettings(
                new GlobalSettings
                {
                    AutosaveMinutes = 5,
                    AutosaveFormat = "DWG",
                    AutosaveFolder = customFolder,
                }
            );
            AddLine(model, 2);
            string dwgCopy = Assert.Single(model.Autosave());
            Assert.EndsWith(".autosave.dwg", dwgCopy, StringComparison.OrdinalIgnoreCase);

            model.AskSaveChanges = _ => CadSaveChoice.DontSave;
            Assert.True(model.CloseDocument());
            Assert.False(File.Exists(copy));
            Assert.False(File.Exists(dwgCopy));
        }

        [Fact]
        public void UntitledDrawing_IsNotAutosavedWhenSavetimeIsZero()
        {
            string customFolder = Path.Combine(_folder.FullPath, "off-autosave");
            var model = new MainViewModel { SettingsPath = SettingsFile() };
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 0, AutosaveFolder = customFolder });
            model.NewDrawing();
            AddLine(model, 1);

            Assert.Empty(model.Autosave());
            Assert.False(Directory.Exists(customFolder));
        }
    }
}
