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
            Assert.Single(Directory.GetFiles(AutosaveDir(), "*.autosave*"));
            Assert.Equal(2, CadDocument.Open(copy).EntityCount);

            model.AskSaveAll = _ => CadSaveChoice.DontSave;
            Assert.True(model.ConfirmExit());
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
            Assert.Equal(3, Directory.GetFiles(AutosaveDir(), "*.autosave*").Length);

            // Closing appA cleanly removes only appA's copies, leaving appB's copy intact.
            appA.AskSaveAll = _ => CadSaveChoice.DontSave;
            Assert.True(appA.ConfirmExit());
            Assert.All(copiesA, p => Assert.False(File.Exists(p)));
            Assert.True(File.Exists(copyB));

            appB.AskSaveAll = _ => CadSaveChoice.DontSave;
            Assert.True(appB.ConfirmExit());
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

            Assert.True(model.ConfirmExit());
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
            beforeCrash.AbandonAutosaveSessionForTest();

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
            beforeCrash.AbandonAutosaveSessionForTest();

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
            Assert.True(model.ConfirmExit());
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

        [Fact]
        public void Startup_WhileAnotherAppIsAliveWithAutosavedCopies_DoesNotOpenRecoveryManager()
        {
            string drawing = _folder.Write("plan.dxf", TestFiles.Room(out _, out _));
            string settingsPath = SettingsFile();

            var liveApp = new MainViewModel { SettingsPath = settingsPath };
            liveApp.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            Assert.True(liveApp.Open(drawing));
            AddLine(liveApp, 1);
            liveApp.NewDrawing();
            AddLine(liveApp, 2);
            Assert.Equal(2, liveApp.Autosave().Count);
            liveApp.Settings.Save(settingsPath);

            try
            {
                var secondApp = new MainViewModel { SettingsPath = settingsPath };
                var palettes = new List<DrawingRecoveryViewModel>();
                secondApp.ShowDrawingRecovery = vm => palettes.Add(vm);
                secondApp.ApplySettings(GlobalSettings.Load(settingsPath));

                Assert.Empty(palettes);
            }
            finally
            {
                liveApp.AskSaveAll = _ => CadSaveChoice.DontSave;
                liveApp.ConfirmExit();
            }
        }

        [Fact]
        public void Startup_AfterCrash_OffersRecoveryOnceAndNotOnFollowingStart()
        {
            string settingsPath = SettingsFile();
            var beforeCrash = new MainViewModel { SettingsPath = settingsPath };
            beforeCrash.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            beforeCrash.NewDrawing();
            AddLine(beforeCrash, 1);
            string crashCopy = Assert.Single(beforeCrash.Autosave());
            Assert.True(File.Exists(crashCopy));
            beforeCrash.AbandonAutosaveSessionForTest();

            // Simulate the first start after crash (still on disk; user does not delete the crash copy).
            var firstStart = new MainViewModel { SettingsPath = settingsPath };
            var firstPalettes = new List<DrawingRecoveryViewModel>();
            firstStart.ShowDrawingRecovery = vm => firstPalettes.Add(vm);
            firstStart.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            Assert.Single(firstPalettes);

            // Second start: the crash was already offered once, so the palette does not open again.
            var secondStart = new MainViewModel { SettingsPath = settingsPath };
            var secondPalettes = new List<DrawingRecoveryViewModel>();
            secondStart.ShowDrawingRecovery = vm => secondPalettes.Add(vm);
            secondStart.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            Assert.Empty(secondPalettes);
        }

        [Fact]
        public void Startup_WithLegacyNumberedBackupAndNoStaleMarker_DoesNotOpenRecoveryManager()
        {
            string drawing = _folder.Write("plan.dxf", TestFiles.Room(out _, out _));
            string legacy = Path.Combine(_folder.FullPath, "plan.autosave1.dxf");
            File.Copy(drawing, legacy);

            var settings = new GlobalSettings { AutosaveMinutes = 5 };
            settings.NoteFileOpened(drawing, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc));
            string settingsPath = SettingsFile();
            settings.Save(settingsPath);

            var model = new MainViewModel { SettingsPath = settingsPath };
            var palettes = new List<DrawingRecoveryViewModel>();
            model.ShowDrawingRecovery = vm => palettes.Add(vm);
            model.ApplySettings(GlobalSettings.Load(settingsPath));

            Assert.Empty(palettes);

            // Typing DRAWINGRECOVERY still lists the legacy numbered backup on demand.
            model.Execute("DRAWINGRECOVERY");
            DrawingRecoveryViewModel manual = Assert.Single(palettes);
            Assert.Equal("plan.autosave1.dxf", Assert.Single(manual.Copies).Name);
        }

        [Fact]
        public void RelativeAutosaveFolder_IsTreatedAsUnset_SoCopiesGoToDefaultAndAreFoundByRecovery()
        {
            var settings = new GlobalSettings { AutosaveMinutes = 5, AutosaveFolder = "backup" };
            Assert.Equal(GlobalSettings.DefaultAutosaveFolder, settings.EffectiveAutosaveFolder);

            var model = new MainViewModel { SettingsPath = SettingsFile() };
            model.ApplySettings(settings);
            model.NewDrawing();
            AddLine(model, 1);

            string copy = Assert.Single(model.Autosave());
            Assert.Equal(
                Path.GetFullPath(AutosaveDir()),
                Path.GetFullPath(Path.GetDirectoryName(copy)),
                StringComparer.OrdinalIgnoreCase
            );

            DrawingRecoveryViewModel palette = null;
            model.ShowDrawingRecovery = vm => palette = vm;
            model.Execute("DRAWINGRECOVERY");
            Assert.NotNull(palette);
            Assert.Contains(palette.Copies, c =>
                string.Equals(Path.GetFullPath(c.Path), Path.GetFullPath(copy), StringComparison.OrdinalIgnoreCase)
            );

            model.AskSaveAll = _ => CadSaveChoice.DontSave;
            Assert.True(model.ConfirmExit());
        }

        [Fact]
        public void DamagedUntitledRecoveryCopy_IsNotAddedToRecentDocuments()
        {
            string autosave = AutosaveDir();
            Directory.CreateDirectory(autosave);
            string fullDxf = _folder.Write("source.dxf", TestFiles.Room(out _, out _));
            string text = File.ReadAllText(fullDxf);

            // Truncate after the first LINE entity so normal Open fails while CadRecovery can repair and recover it.
            int cut = text.IndexOf("CIRCLE", StringComparison.Ordinal);
            Assert.True(cut > 0);
            string damaged = Path.Combine(autosave, "Drawing1.dwg_a1b2c3d4.autosave.dxf");
            File.WriteAllText(damaged, text.Substring(0, cut));

            var model = new MainViewModel { SettingsPath = SettingsFile() };
            model.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });

            DrawingRecoveryViewModel palette = null;
            model.ShowDrawingRecovery = vm => palette = vm;
            model.Execute("DRAWINGRECOVERY");

            Assert.NotNull(palette);
            Assert.True(palette.Open());
            Assert.True(model.HasDocument);
            Assert.False(model.Document.HasFile);
            Assert.Empty(model.RecentDocuments);
        }

        [Fact]
        public void Startup_AfterAppAClosesNamedDrawingNormallyThenCrashes_DoesNotOfferAppBsLiveCopy()
        {
            string drawing = _folder.Write("plan.dxf", TestFiles.Room(out _, out _));
            string settingsPath = SettingsFile();

            var appA = new MainViewModel { SettingsPath = settingsPath };
            appA.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            Assert.True(appA.Open(drawing));
            AddLine(appA, 1);
            string copyA = Assert.Single(appA.Autosave());
            Assert.True(File.Exists(copyA));

            // App A closes plan.dxf normally (its copy is deleted), then keeps running.
            appA.AskSaveChanges = _ => CadSaveChoice.DontSave;
            Assert.True(appA.CloseDocument());
            Assert.False(File.Exists(copyA));

            // App B opens plan.dxf and autosaves its own live copy at the same path.
            var appB = new MainViewModel { SettingsPath = settingsPath };
            appB.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            Assert.True(appB.Open(drawing));
            AddLine(appB, 2);
            string copyB = Assert.Single(appB.Autosave());
            Assert.Equal(Path.GetFullPath(copyA), Path.GetFullPath(copyB), StringComparer.OrdinalIgnoreCase);

            try
            {
                // App A crashes while App B is still alive.
                appA.AbandonAutosaveSessionForTest();

                // App C starts: A's dead marker must not list the closed drawing, so B's live copy is not offered.
                var appC = new MainViewModel { SettingsPath = settingsPath };
                var palettes = new List<DrawingRecoveryViewModel>();
                appC.ShowDrawingRecovery = vm => palettes.Add(vm);
                appC.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });

                Assert.Empty(palettes);
            }
            finally
            {
                appB.AskSaveAll = _ => CadSaveChoice.DontSave;
                appB.ConfirmExit();
            }
        }

        [Fact]
        public void Startup_AfterNormalExit_LeavesNoSessionMarkerAndDoesNotOpenRecoveryManager()
        {
            string settingsPath = SettingsFile();
            var session = new MainViewModel { SettingsPath = settingsPath };
            session.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });
            session.NewDrawing();
            AddLine(session, 1);

            string copy = Assert.Single(session.Autosave());
            Assert.True(File.Exists(copy));
            Assert.Single(Directory.GetFiles(AutosaveDir(), "session-*.lock"));

            session.AskSaveAll = _ => CadSaveChoice.DontSave;
            Assert.True(session.ConfirmExit());
            Assert.False(File.Exists(copy));
            Assert.Empty(Directory.GetFiles(AutosaveDir(), "session-*.lock"));

            var nextStart = new MainViewModel { SettingsPath = settingsPath };
            var palettes = new List<DrawingRecoveryViewModel>();
            nextStart.ShowDrawingRecovery = vm => palettes.Add(vm);
            nextStart.ApplySettings(new GlobalSettings { AutosaveMinutes = 5 });

            Assert.Empty(palettes);
        }
    }
}
