using System;
using System.IO;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// Red-first verification tests for audit12 HIGH findings in CadPluginManager (rows 13, 14, 15).
    /// </summary>
    public sealed class Audit12HighPluginTests
    {
        [Fact]
        public void Row13_ReloadThatFailsAfterUnload_StillRaisesPluginsChanged()
        {
            using (var files = new PluginFiles())
            {
                string folder = files.SampleFolder(PluginFiles.Manifest(name: "FailReload"), "fail-reload");

                using (CadPluginManager manager = files.Manager(confirm: true))
                {
                    CadPluginResult first = manager.Load(folder);
                    Assert.True(first.Succeeded, first.ToString());
                    Assert.True(first.Plugin.IsLoaded);

                    // Break the manifest so Reload fails after UnloadQuietly.
                    File.WriteAllText(Path.Combine(folder, CadPluginManifest.FileName), "{ not json");

                    int changes = 0;
                    manager.PluginsChanged += (_, __) => changes++;

                    CadPluginResult reloaded = manager.Reload("FailReload");

                    Assert.False(reloaded.Succeeded);
                    Assert.False(first.Plugin.IsLoaded);
                    Assert.Equal(1, changes);
                }
            }
        }

        [Fact]
        public void Row14_TwoManagersInSameProcess_UseDistinctDefaultShadowFolders()
        {
            using (var files1 = new PluginFiles())
            using (var files2 = new PluginFiles())
            {
                var loader1 = new CadPluginAssemblyLoader(files1.CacheFolder);
                var loader2 = new CadPluginAssemblyLoader(files2.CacheFolder);
                using (var m1 = new CadPluginManager(loader1, files1.PluginFolder, files1.SettingsPath))
                using (var m2 = new CadPluginManager(loader2, files2.PluginFolder, files2.SettingsPath))
                {
                    Assert.False(
                        string.Equals(m1.ShadowFolder, m2.ShadowFolder, StringComparison.OrdinalIgnoreCase),
                        "Two managers in the same process must not share ShadowFolder: " + m1.ShadowFolder
                    );

                    Directory.CreateDirectory(m1.ShadowFolder);
                    Directory.CreateDirectory(m2.ShadowFolder);
                    m1.Dispose();
                    Assert.True(Directory.Exists(m2.ShadowFolder));
                }
            }
        }

        [Fact]
        public void Row15_PluginNameWithTrailingDotOrReservedDeviceName_LoadsIntoSafeShadowFolder()
        {
            using (var files = new PluginFiles())
            {
                string folder = Path.Combine(files.PluginFolder, "acme-dot");
                EmittedPlugin.ToFile(
                    folder,
                    EmittedPlugin.UniqueName("AcmeDot"),
                    null,
                    null,
                    new EmittedClass("Tools") { Command = "ACMEDOTCMD" }
                );
                File.WriteAllText(
                    Path.Combine(folder, CadPluginManifest.FileName),
                    PluginFiles.Manifest(name: "Acme Inc.")
                );

                using (CadPluginManager manager = files.Manager(confirm: true))
                {
                    CadPluginResult loaded = manager.Load(folder);
                    Assert.True(loaded.Succeeded, loaded.ToString());
                    Assert.Equal("Acme Inc.", loaded.Plugin.Name);
                    Assert.Empty(loaded.Warnings);
                }
            }
        }
    }
}
