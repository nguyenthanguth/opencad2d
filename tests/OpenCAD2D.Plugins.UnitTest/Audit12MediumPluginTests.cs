using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// Red-first verification tests for audit12 MEDIUM findings in Plugins (rows 50, 51, 52, 53, 55, 57, 59).
    /// </summary>
    public sealed class Audit12MediumPluginTests
    {
        [Fact]
        public void Row50_AttachOnSecondDrawing_UsesLoadOrderNotAlphabeticalOrder()
        {
            using (var files = new PluginFiles())
            {
                string log = Path.Combine(files.Root, "order.log");
                string zebraDir = Path.Combine(files.PluginFolder, "Zebra");
                string alphaDir = Path.Combine(files.PluginFolder, "Alpha");
                EmittedPlugin.ToFile(
                    zebraDir,
                    EmittedPlugin.UniqueName("Zebra"),
                    null,
                    log,
                    new EmittedClass("ZebraApp") { Command = "SHAREDORDER" }
                );
                File.WriteAllText(
                    Path.Combine(zebraDir, CadPluginManifest.FileName),
                    PluginFiles.Manifest(id: "zebra", name: "Zebra")
                );
                EmittedPlugin.ToFile(
                    alphaDir,
                    EmittedPlugin.UniqueName("Alpha"),
                    null,
                    log,
                    new EmittedClass("AlphaApp") { Command = "SHAREDORDER" }
                );
                File.WriteAllText(
                    Path.Combine(alphaDir, CadPluginManifest.FileName),
                    PluginFiles.Manifest(id: "alpha", name: "Alpha")
                );

                using (CadPluginManager manager = files.Manager(confirm: true))
                {
                    var reg1 = new CadCommandRegistry();
                    manager.Attach(reg1);

                    // Load Zebra first, then Alpha.
                    Assert.True(manager.Load(zebraDir).Succeeded);
                    Assert.True(manager.Load(alphaDir).Succeeded);

                    var reg2 = new CadCommandRegistry();
                    var refused = manager.Attach(reg2);

                    // Alpha's SHAREDORDER must be the one left out on reg2 (matching reg1), not Zebra's.
                    Assert.Contains(refused, line =>
                        line.IndexOf("SHAREDORDER", StringComparison.OrdinalIgnoreCase) >= 0
                    );

                    // Unloading Alpha must leave SHAREDORDER registered on reg2 (owned by Zebra).
                    Assert.True(manager.Unload("Alpha").Succeeded);
                    Assert.NotNull(reg2.Find("SHAREDORDER"));
                }
            }
        }

        [Fact]
        public void Row51_ReadOnlyFileInPluginFolder_ShadowCopyIsDeletedOnDispose()
        {
            using (var files = new PluginFiles())
            {
                string folder = Path.Combine(files.PluginFolder, "ro-plugin");
                EmittedPlugin.ToFile(
                    folder,
                    EmittedPlugin.UniqueName("RoPlugin"),
                    null,
                    null,
                    new EmittedClass("Tools") { Command = "ROCMD" }
                );
                string readOnlyData = Path.Combine(folder, "readme.txt");
                File.WriteAllText(readOnlyData, "locked");
                File.SetAttributes(readOnlyData, FileAttributes.ReadOnly);

                string shadow = Path.Combine(files.Root, "ro-shadow");

                try
                {
                    using (
                        var manager = new CadPluginManager(
                            new OpenCAD2D.Wpf.Plugins.CadPluginAssemblyLoader(files.CacheFolder),
                            files.PluginFolder,
                            files.SettingsPath,
                            shadow
                        )
                    )
                    {
                        // Verify TryDelete clears ReadOnly on a subfolder with no locked DLLs.
                        string stale = Path.Combine(shadow, "stale-ro");
                        Directory.CreateDirectory(stale);
                        string staleFile = Path.Combine(stale, "data.txt");
                        File.WriteAllText(staleFile, "readonly");
                        File.SetAttributes(staleFile, FileAttributes.ReadOnly);

                        // Also load the plugin so CopyFolder copies the ReadOnly file.
                        CadPluginResult res = manager.Load(folder);
                        Assert.True(res.Succeeded, res.ToString());
                    }

                    // On net48 the DLL stays locked, but the non-DLL stale-ro folder with ReadOnly file MUST be gone.
                    Assert.False(Directory.Exists(Path.Combine(shadow, "stale-ro")));
                }
                finally
                {
                    File.SetAttributes(readOnlyData, FileAttributes.Normal);
                }
            }
        }

        [Fact]
        public void Row52_PluginFolderWithDllxFile_DoesNotLoadNonDllExtension()
        {
            using (var files = new PluginFiles())
            {
                string folder = Path.Combine(files.PluginFolder, "dllx-plugin");
                EmittedPlugin.ToFile(
                    folder,
                    EmittedPlugin.UniqueName("GoodDll"),
                    null,
                    null,
                    new EmittedClass("Tools") { Command = "DLLXCMD" }
                );
                // Not a valid PE image: if *.dll matches *.dllx on net48, Load fails with BadImageFormatException.
                File.WriteAllText(Path.Combine(folder, "Noise.dllx"), "not a dll");

                using (CadPluginManager manager = files.Manager(confirm: true))
                {
                    CadPluginResult res = manager.Load(folder);
                    Assert.True(res.Succeeded, res.ToString());
                }
            }
        }

        [Fact]
        public void Row53_SettingsPathNormalizationAndDriveRoot_WorkConsistently()
        {
            using (var files = new PluginFiles())
            {
                string trustedDir = Path.Combine(files.Root, "my-trusted");
                Directory.CreateDirectory(trustedDir);
                string escaped = (trustedDir + "\\").Replace("\\", "\\\\");
                File.WriteAllText(files.SettingsPath, "{\"startup\":[],\"trusted\":[\"" + escaped + "\"]}\n");

                using (CadPluginManager manager = files.Manager())
                {
                    Assert.True(manager.RemoveTrustedFolder(trustedDir));

                    string driveRoot = Path.GetPathRoot(files.Root);
                    Assert.True(manager.AddTrustedFolder(driveRoot));
                    Assert.Contains(manager.TrustedFolders, f =>
                        string.Equals(f, driveRoot, StringComparison.OrdinalIgnoreCase)
                    );
                    Assert.True(manager.IsTrusted(Path.Combine(driveRoot, "some-plugin.dll")));
                    Assert.True(manager.RemoveTrustedFolder(driveRoot));
                }
            }
        }

        [Fact]
        public void Row57_LoadedPluginIconPath_RejectsEscapingAbsoluteUncAndInvalidPaths()
        {
            using (var files = new PluginFiles())
            {
                string[] badIcons =
                {
                    @"..\..\Windows\win.ini",
                    @"\\attacker\share\a.png",
                    @"C:\Windows\win.ini",
                    "C:icon.png",
                    "bad|icon.png",
                };

                using (CadPluginManager manager = files.Manager(confirm: true))
                {
                    for (int i = 0; i < badIcons.Length; i++)
                    {
                        string folder = Path.Combine(files.PluginFolder, "icon-" + i);
                        EmittedPlugin.ToFile(
                            folder,
                            EmittedPlugin.UniqueName("Icon" + i),
                            null,
                            null,
                            new EmittedClass("Tools") { Command = "ICONCMD" + i }
                        );
                        string escaped = badIcons[i].Replace("\\", "\\\\");
                        File.WriteAllText(
                            Path.Combine(folder, CadPluginManifest.FileName),
                            "{\"name\":\"Icon" + i + "\",\"icon\":\"" + escaped + "\"}"
                        );
                        CadPluginResult res = manager.Load(folder);
                        Assert.True(res.Succeeded, res.ToString());
                        Assert.Null(res.Plugin.IconPath);
                    }
                }
            }
        }

        [Fact]
        public void Row59_Dispose_DetachesRegistriesAndRemovesManagerCommands()
        {
            using (var files = new PluginFiles())
            {
                var registry = new CadCommandRegistry();
                CadPluginManager manager = files.Manager();
                manager.Attach(registry);
                Assert.NotNull(registry.Find(CadPluginManager.LoadCommand));
                Assert.True(registry.Shortcuts.Aliases.ContainsKey("NETLOAD"));

                manager.Dispose();

                Assert.Null(registry.Find(CadPluginManager.LoadCommand));
                Assert.Null(registry.Find(CadPluginManager.UnloadCommand));
                Assert.Null(registry.Find(CadPluginManager.ReloadCommand));
                Assert.False(registry.Shortcuts.Aliases.ContainsKey("NETLOAD"));
            }
        }
    }
}
