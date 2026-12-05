using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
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
            threadA.Join();
            threadB.Join();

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
        public void WithLock_ThrowsUnauthorizedAccess_WhenWriteIsDeniedOnLockFileOnly()
        {
            string path = Path.Combine(_folder.FullPath, "locked-only.json");
            new GlobalSettings { PickboxPixels = 5 }.Save(path);

            string lockPath = path + ".lock";
            File.WriteAllBytes(lockPath, Array.Empty<byte>());
            var lockInfo = new FileInfo(lockPath);
            var deny = new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User,
                FileSystemRights.Write | FileSystemRights.Delete,
                AccessControlType.Deny
            );
            FileSecurity security = lockInfo.GetAccessControl();
            security.AddAccessRule(deny);
            lockInfo.SetAccessControl(security);

            try
            {
                GlobalSettings settings = GlobalSettings.Load(path);
                settings.PickboxPixels = 14;

                Assert.Throws<UnauthorizedAccessException>(() => settings.SaveChanged(path));

                // Through ChangeSettings, the error is logged and SettingsSaveFailed is set without overwriting disk.
                MainViewModel model = CopyAt(path);
                model.ChangeSettings(s => s.PickboxPixels = 14, "deny lock write test");
                Assert.True(model.SettingsSaveFailed);
                Assert.Equal(5, GlobalSettings.Load(path).PickboxPixels);
            }
            finally
            {
                security.RemoveAccessRule(deny);
                lockInfo.SetAccessControl(security);
                File.Delete(lockPath);
            }
        }

        [Fact]
        public void WithLock_ThrowsUnauthorizedAccess_WhenLockFileCannotBeCreatedInReadOnlyFolder()
        {
            string sub = Path.Combine(_folder.FullPath, "readonly-lock");
            Directory.CreateDirectory(sub);
            string path = Path.Combine(sub, "settings.json");
            new GlobalSettings { PickboxPixels = 5 }.Save(path);

            GlobalSettings settings = GlobalSettings.Load(path);
            settings.PickboxPixels = 14;

            using (new SecurityKit.ReadOnlyFolder(sub))
            {
                Assert.Throws<UnauthorizedAccessException>(() => settings.SaveChanged(path));
            }

            Assert.Equal(5, GlobalSettings.Load(path).PickboxPixels);
        }
    }
}
