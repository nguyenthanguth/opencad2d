using System;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// V11: SaveCommandUse and SettingsChanged (and ChangeSettings / GlobalSettingsViewModel.Ok) must read-modify-write only
    /// the changed keys under a file lock, so a second running copy of the app does not lose the other copy's saved changes.
    /// Every test writes only inside <see cref="TestFolder"/>, never <c>%AppData%</c>.
    /// </summary>
    public sealed class SettingsConcurrentSaveV11Tests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel CopyAt(string path)
        {
            var model = new MainViewModel { SettingsPath = path };
            model.ApplySettings(GlobalSettings.Load(path));
            return model;
        }

        [Fact]
        public void ChangeSettings_PreservesUnrelatedChangesSavedByAnotherCopy()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            new GlobalSettings
            {
                PickboxPixels = 5,
                GripSize = 5,
                DrawingsShowOpenOnly = false,
            }.Save(path);

            MainViewModel copyA = CopyAt(path);
            MainViewModel copyB = CopyAt(path);

            // Copy B changes PickboxPixels and saves.
            copyB.ChangeSettings(s => s.PickboxPixels = 14, "copy B changed pickbox");
            Assert.Equal(14, GlobalSettings.Load(path).PickboxPixels);

            // Copy A changes an unrelated key and saves: Copy B's PickboxPixels must survive.
            copyA.ChangeSettings(s => s.DrawingsShowOpenOnly = true, "copy A changed drawings filter");

            GlobalSettings onDisk = GlobalSettings.Load(path);
            Assert.Equal(14, onDisk.PickboxPixels);
            Assert.True(onDisk.DrawingsShowOpenOnly);
        }

        [Fact]
        public void GlobalSettingsDialogOk_PreservesUnrelatedChangesSavedByAnotherCopy()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            new GlobalSettings { PickboxPixels = 5, GripSize = 5 }.Save(path);

            MainViewModel copyA = CopyAt(path);
            MainViewModel copyB = CopyAt(path);

            // Copy B changes PickboxPixels and saves while Copy A has the old settings loaded.
            copyB.ChangeSettings(s => s.PickboxPixels = 17, "copy B changed pickbox");

            // Copy A opens Global Settings, changes only Grip size, and clicks OK.
            GlobalSettingsViewModel dialog = copyA.CreateGlobalSettings("Appearance");
            GlobalSettingRow gripRow = dialog.Row("Appearance", "Grip size");
            gripRow.Value = "9";
            Assert.True(dialog.Ok());

            GlobalSettings onDisk = GlobalSettings.Load(path);
            Assert.Equal(17, onDisk.PickboxPixels);
            Assert.Equal(9, onDisk.GripSize);
        }

        [Fact]
        public void SaveCommandUseAndSettingsChanged_PreserveOtherCopysSettingsAndMergeCommandCounts()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            new GlobalSettings
            {
                PickboxPixels = 5,
                GripSize = 5,
                AperturePixels = 10,
            }.Save(path);

            MainViewModel copyA = CopyAt(path);
            MainViewModel copyB = CopyAt(path);
            CadAppHost.AttachSettingsPersistence(copyA);
            CadAppHost.AttachSettingsPersistence(copyB);

            string drawingA = _folder.Write("a.dxf", TestFiles.Room(out _, out _));
            string drawingB = _folder.Write("b.dxf", TestFiles.Room(out _, out _));
            Assert.True(copyA.Open(drawingA));
            Assert.True(copyB.Open(drawingB));

            // Copy B sets PICKBOX=12 (raises SettingsChanged), runs CIRCLE, and flushes command uses.
            copyB.Execute("PICKBOX");
            copyB.Execute("12");
            copyB.Execute("CIRCLE");
            copyB.Escape();
            copyB.SaveCommandUse();

            // Copy A sets GRIPSIZE=8 (raises SettingsChanged), runs LINE twice + CIRCLE once, and flushes SaveCommandUse.
            copyA.Execute("GRIPSIZE");
            copyA.Execute("8");
            copyA.Execute("LINE");
            copyA.Escape();
            copyA.Execute("LINE");
            copyA.Escape();
            copyA.Execute("CIRCLE");
            copyA.Escape();
            copyA.SaveCommandUse();

            GlobalSettings onDisk = GlobalSettings.Load(path);
            Assert.Equal(12, onDisk.PickboxPixels);
            Assert.Equal(8, onDisk.GripSize);
            Assert.Equal(10, onDisk.AperturePixels);
            Assert.Equal(2, onDisk.CommandUses["LINE"]);
            Assert.Equal(2, onDisk.CommandUses["CIRCLE"]);
            Assert.False(File.Exists(path + ".lock"));
        }

        [Fact]
        public void ConcurrentSavesFromTwoThreads_AreSerializedUnderTheFileLockWithoutLosingKeys()
        {
            string path = Path.Combine(_folder.FullPath, "concurrent-settings.json");
            new GlobalSettings
            {
                PickboxPixels = 5,
                GripSize = 5,
                AperturePixels = 10,
            }.Save(path);

            GlobalSettings a = GlobalSettings.Load(path);
            GlobalSettings b = GlobalSettings.Load(path);
            Exception errorA = null;
            Exception errorB = null;

            var threadA = new System.Threading.Thread(() =>
            {
                try
                {
                    for (int i = 6; i <= 20; i++)
                    {
                        a.PickboxPixels = i;
                        a.SaveChanged(path);
                    }
                }
                catch (Exception ex)
                {
                    errorA = ex;
                }
            });
            var threadB = new System.Threading.Thread(() =>
            {
                try
                {
                    for (int i = 6; i <= 20; i++)
                    {
                        b.GripSize = i;
                        b.SaveChanged(path);
                    }
                }
                catch (Exception ex)
                {
                    errorB = ex;
                }
            });

            threadA.Start();
            threadB.Start();
            WpfTestSync.JoinOrFail(threadA);
            WpfTestSync.JoinOrFail(threadB);

            Assert.Null(errorA);
            Assert.Null(errorB);

            GlobalSettings onDisk = GlobalSettings.Load(path);
            Assert.False(onDisk.DidNotParse);
            Assert.Equal(20, onDisk.PickboxPixels);
            Assert.Equal(20, onDisk.GripSize);
            Assert.Equal(10, onDisk.AperturePixels);
            Assert.False(File.Exists(path + ".lock"));
        }

        [Fact]
        public void GlobalSettingsDialogOk_DoesNotDoubleCountCommandUsesSavedWhileDialogWasOpen()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            new GlobalSettings
            {
                PickboxPixels = 5,
                GripSize = 5,
                AperturePixels = 10,
            }.Save(path);

            MainViewModel copyA = CopyAt(path);
            MainViewModel copyB = CopyAt(path);
            CadAppHost.AttachSettingsPersistence(copyA);
            CadAppHost.AttachSettingsPersistence(copyB);

            string drawing = _folder.Write("a.dxf", TestFiles.Room(out _, out _));
            Assert.True(copyA.Open(drawing));

            // Open Global Settings on Copy A.
            GlobalSettingsViewModel dialog = copyA.CreateGlobalSettings("Appearance");

            // While the dialog is open: Copy A runs LINE and flushes command uses, Copy A also changes APERTURE
            // (moving the live baseline forward), and Copy B saves PickboxPixels = 17.
            copyA.Execute("LINE");
            copyA.Escape();
            copyA.SaveCommandUse();
            copyA.Execute("APERTURE");
            copyA.Execute("16");
            copyB.ChangeSettings(s => s.PickboxPixels = 17, "copy B changed pickbox");

            Assert.Equal(1, GlobalSettings.Load(path).CommandUses["LINE"]);

            // Copy A changes Grip size in the dialog and clicks OK.
            dialog.Row("Appearance", "Grip size").Value = "9";
            Assert.True(dialog.Ok());

            GlobalSettings afterOk = GlobalSettings.Load(path);
            Assert.Equal(1, afterOk.CommandUses["LINE"]);
            Assert.Equal(9, afterOk.GripSize);
            Assert.Equal(17, afterOk.PickboxPixels);
            Assert.Equal(16, afterOk.AperturePixels);

            // Running LINE once more and flushing must move the count from 1 to 2, not 3.
            copyA.Execute("LINE");
            copyA.Escape();
            copyA.SaveCommandUse();

            GlobalSettings afterNext = GlobalSettings.Load(path);
            Assert.Equal(2, afterNext.CommandUses["LINE"]);
        }

        [Fact]
        public void MissingShxDoNotShowAgain_PreservesUnrelatedChangesSavedByAnotherCopy()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            new GlobalSettings { PickboxPixels = 5, ShowMissingShxDialog = true }.Save(path);

            MainViewModel copyA = CopyAt(path);
            MainViewModel copyB = CopyAt(path);

            // Copy B changes PickboxPixels and saves while Copy A still has the earlier settings loaded.
            copyB.ChangeSettings(s => s.PickboxPixels = 19, "copy B changed pickbox");

            // Copy A opens a drawing with a missing SHX font and ticks Do not show again.
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable["Standard"].FileName = CadFonts.BuiltInName + ".shx";
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Dims", FileName = "romand.shx" });
            string drawing = _folder.Write("missing-shx.dxf", database);

            copyA.ShowMissingShx = dialog =>
            {
                dialog.DoNotShowAgain = true;
                return true;
            };
            Assert.True(copyA.Open(drawing));

            GlobalSettings onDisk = GlobalSettings.Load(path);
            Assert.False(onDisk.ShowMissingShxDialog);
            Assert.Equal(19, onDisk.PickboxPixels);
        }

        [Fact]
        public void WithLock_FallsBackToNamedMutexAndSaves_WhenFolderDeniesFileCreation()
        {
            string sub = Path.Combine(_folder.FullPath, "readonly-lock");
            Directory.CreateDirectory(sub);
            string path = Path.Combine(sub, "settings.json");
            new GlobalSettings { PickboxPixels = 5, GripSize = 5 }.Save(path);

            GlobalSettings settings = GlobalSettings.Load(path);
            settings.PickboxPixels = 14;

            using (new SecurityKit.ReadOnlyFolder(sub))
            {
                settings.SaveChanged(path);
                Assert.False(File.Exists(path + ".lock"));
                Assert.Equal(14, GlobalSettings.Load(path).PickboxPixels);
                Assert.Equal(5, GlobalSettings.Load(path).GripSize);

                settings.GripSize = 9;
                settings.Save(path);
                Assert.False(File.Exists(path + ".lock"));
            }

            GlobalSettings onDisk = GlobalSettings.Load(path);
            Assert.Equal(14, onDisk.PickboxPixels);
            Assert.Equal(9, onDisk.GripSize);
            Assert.Equal(new[] { "settings.json" }, Directory.GetFiles(sub).Select(Path.GetFileName).ToArray());
        }

        [Fact]
        public void WithLock_NamedMutexFallback_SerializesConcurrentSavesAndHandlesAbandonedMutex()
        {
            string sub = Path.Combine(_folder.FullPath, "readonly-mutex");
            Directory.CreateDirectory(sub);
            string path = Path.Combine(sub, "settings.json");
            new GlobalSettings
            {
                PickboxPixels = 5,
                GripSize = 5,
                AperturePixels = 10,
            }.Save(path);

            string mutexName = CadSettingsFile.FallbackMutexName(path);
            Assert.StartsWith("Local\\OpenCAD2D.Settings.", mutexName, StringComparison.Ordinal);
            Assert.Equal("Local\\OpenCAD2D.Settings.".Length + 64, mutexName.Length);

            using (new SecurityKit.ReadOnlyFolder(sub))
            {
                // Two concurrent copies serialize through the named mutex without losing each other's keys.
                GlobalSettings a = GlobalSettings.Load(path);
                GlobalSettings b = GlobalSettings.Load(path);
                Exception errorA = null;
                Exception errorB = null;

                var threadA = new Thread(() =>
                {
                    try
                    {
                        for (int i = 6; i <= 15; i++)
                        {
                            a.PickboxPixels = i;
                            a.SaveChanged(path);
                        }
                    }
                    catch (Exception ex)
                    {
                        errorA = ex;
                    }
                });
                var threadB = new Thread(() =>
                {
                    try
                    {
                        for (int i = 6; i <= 15; i++)
                        {
                            b.GripSize = i;
                            b.SaveChanged(path);
                        }
                    }
                    catch (Exception ex)
                    {
                        errorB = ex;
                    }
                });

                threadA.Start();
                threadB.Start();
                WpfTestSync.JoinOrFail(threadA);
                WpfTestSync.JoinOrFail(threadB);

                Assert.Null(errorA);
                Assert.Null(errorB);

                GlobalSettings afterConcurrent = GlobalSettings.Load(path);
                Assert.Equal(15, afterConcurrent.PickboxPixels);
                Assert.Equal(15, afterConcurrent.GripSize);
                Assert.Equal(10, afterConcurrent.AperturePixels);

                // Holding the named mutex blocks a save until released (proving the fallback is locked, not unlocked).
                using (var held = new ManualResetEventSlim(false))
                using (var release = new ManualResetEventSlim(false))
                using (var saveStarted = new ManualResetEventSlim(false))
                {
                    bool released = false;
                    bool acquired = false;
                    Exception holderError = null;
                    var holder = new Thread(() =>
                    {
                        try
                        {
                            using (var m = new Mutex(false, mutexName))
                            {
                                acquired = m.WaitOne(30000);

                                if (!acquired)
                                {
                                    return;
                                }

                                try
                                {
                                    held.Set();
                                    release.Wait(30000);
                                    Volatile.Write(ref released, true);
                                }
                                finally
                                {
                                    m.ReleaseMutex();
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            holderError = ex;
                        }
                    });
                    holder.Start();

                    try
                    {
                        Assert.True(held.Wait(30000));

                        GlobalSettings waiting = GlobalSettings.Load(path);
                        waiting.AperturePixels = 18;
                        Exception saveError = null;
                        var saving = new Thread(() =>
                        {
                            try
                            {
                                saveStarted.Set();
                                waiting.SaveChanged(path);
                            }
                            catch (Exception ex)
                            {
                                saveError = ex;
                            }
                        });
                        saving.Start();

                        try
                        {
                            Assert.True(saveStarted.Wait(30000));
                            Assert.False(
                                saving.Join(250),
                                "SaveChanged completed while the named mutex was still held."
                            );
                            release.Set();
                            Assert.True(
                                saving.Join(30000),
                                "SaveChanged did not finish after the named mutex was released."
                            );
                            Assert.Null(saveError);
                            Assert.True(Volatile.Read(ref released));
                        }
                        finally
                        {
                            release.Set();
                            Assert.True(saving.Join(30000));
                        }
                    }
                    finally
                    {
                        release.Set();
                        Assert.True(holder.Join(30000));
                    }

                    Assert.Null(holderError);
                    Assert.True(acquired);
                }

                Assert.Equal(18, GlobalSettings.Load(path).AperturePixels);

                // An abandoned mutex from a crashed copy is treated as acquired rather than failing the save.
                using (var keepAlive = new Mutex(false, mutexName))
                {
                    bool abandoned = false;
                    Exception abandonerError = null;
                    var abandoner = new Thread(() =>
                    {
                        try
                        {
                            using (var m = new Mutex(false, mutexName))
                            {
                                abandoned = m.WaitOne(30000);
                                // Intentionally exit without ReleaseMutex to abandon the mutex.
                            }
                        }
                        catch (Exception ex)
                        {
                            abandonerError = ex;
                        }
                    });
                    abandoner.Start();
                    Assert.True(abandoner.Join(30000));
                    Assert.Null(abandonerError);
                    Assert.True(abandoned);

                    GlobalSettings afterAbandon = GlobalSettings.Load(path);
                    afterAbandon.AperturePixels = 20;
                    afterAbandon.SaveChanged(path);
                    GC.KeepAlive(keepAlive);
                }

                Assert.Equal(20, GlobalSettings.Load(path).AperturePixels);
                Assert.False(File.Exists(path + ".lock"));
            }
        }

        [Fact]
        public void GlobalSettingsApplyAndOk_KeepPaletteBoundsStatusBarItemsAndToggleChangedWhileOpen()
        {
            string path = Path.Combine(_folder.FullPath, "settings-partial.json");
            new GlobalSettings
            {
                GripSize = 5,
                PropertiesWidth = 280,
                LayerManagerWidth = 560,
                DynamicInput = false,
                StatusBarItems = new[] { "Quick Properties", "Selection Cycling" },
            }.Save(path);

            MainViewModel model = CopyAt(path);
            CadAppHost.AttachSettingsPersistence(model);

            // Open Global Settings while those initial values are in force.
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Appearance");

            // While the dialog is open, other paths update palette bounds, status bar items and a toggle.
            model.KeepPanelLayout(
                model.Settings.FileListWidth,
                420,
                model.Settings.SidePanelWidth,
                model.Settings.FileListOnRight,
                model.Settings.PropertiesOnLeft
            );
            model.ChangeSettings(
                s =>
                {
                    s.LayerManagerWidth = 720;
                    s.StatusBarItems = new[] { "LineWeight", "Quick Properties" };
                    s.DynamicInput = true;
                },
                "outside paths while dialog open"
            );

            // Dialog changes only Grip size and presses Apply: live settings must keep all outside changes.
            dialog.Row("Appearance", "Grip size").Value = "9";
            Assert.True(dialog.Apply());

            Assert.Equal(9, model.Settings.GripSize);
            Assert.Equal(420, model.Settings.PropertiesWidth);
            Assert.Equal(720, model.Settings.LayerManagerWidth);
            Assert.Equal(new[] { "LineWeight", "Quick Properties" }, model.Settings.StatusBarItems);
            Assert.True(model.Settings.DynamicInput);

            // Press OK: both live settings and the file on disk keep every outside change and the dialog's edit.
            Assert.True(dialog.Ok());

            Assert.Equal(9, model.Settings.GripSize);
            Assert.Equal(420, model.Settings.PropertiesWidth);
            Assert.Equal(720, model.Settings.LayerManagerWidth);
            Assert.Equal(new[] { "LineWeight", "Quick Properties" }, model.Settings.StatusBarItems);
            Assert.True(model.Settings.DynamicInput);

            GlobalSettings onDisk = GlobalSettings.Load(path);
            Assert.Equal(9, onDisk.GripSize);
            Assert.Equal(420, onDisk.PropertiesWidth);
            Assert.Equal(720, onDisk.LayerManagerWidth);
            Assert.Equal(new[] { "LineWeight", "Quick Properties" }, onDisk.StatusBarItems);
            Assert.True(onDisk.DynamicInput);
        }

        [Fact]
        public void GlobalSettingsOk_WithoutPriorLoad_StillPreservesKeysNewerOnDisk()
        {
            string path = Path.Combine(_folder.FullPath, "settings-unloaded.json");
            new GlobalSettings
            {
                GripSize = 5,
                PropertiesWidth = 280,
                DynamicInput = false,
            }.Save(path);

            // A MainViewModel that never called GlobalSettings.Load(path) opens Global Settings.
            var model = new MainViewModel { SettingsPath = path };
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Appearance");

            // Another path writes newer values directly to the fake settings store on disk.
            GlobalSettings external = GlobalSettings.Load(path);
            external.PropertiesWidth = 440;
            external.DynamicInput = true;
            external.Save(path);

            dialog.Row("Appearance", "Grip size").Value = "11";
            Assert.True(dialog.Ok());

            GlobalSettings onDisk = GlobalSettings.Load(path);
            Assert.Equal(11, onDisk.GripSize);
            Assert.Equal(440, onDisk.PropertiesWidth);
            Assert.True(onDisk.DynamicInput);
        }
    }
}
