#if NET8_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.IO;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>A plugin given as C# source obeys SECURELOAD and TRUSTEDPATHS too, by the .csproj that stands for its folder.</summary>
    public sealed class SourcePluginLoadSecurityTests : IDisposable
    {
        private readonly PluginFiles _files = new PluginFiles();

        public void Dispose() => _files.Dispose();

        private string Stairs()
        {
            string folder = Path.Combine(_files.Root, "dev", "Stairs");
            SourceProject.Folder(folder, SourceProject.Csproj(), "StairsCommands.cs", SourceProject.Stairs());
            return folder;
        }

        private CadPluginManager Secured(CadLoadSecurity security) =>
            new CadPluginManager(
                new Wpf.Plugins.CadPluginAssemblyLoader(_files.CacheFolder),
                _files.PluginFolder,
                _files.SettingsPath,
                _files.ShadowFolder
            )
            {
                LoadSecurity = security,
            };

        [Fact]
        public void ASourcePluginOutsideTheTrustedFoldersIsAskedAboutByItsCsprojAndLoadsOnceItsFolderIsTrusted()
        {
            string folder = Stairs();
            var asked = new List<string>();
            var security = new CadLoadSecurity
            {
                SecureLoad = 1,
                Ask = p =>
                {
                    asked.Add(p);
                    return CadLoadAnswer.DoNotLoad;
                },
            };

            using (CadPluginManager manager = Secured(security))
            {
                Assert.False(manager.Load(folder).Succeeded);
                Assert.Equal(new[] { Path.Combine(folder, "Stairs.csproj") }, asked);

                security.TrustedPaths = folder;
                CadPluginResult loaded = manager.Load(folder);

                Assert.True(loaded.Succeeded, loaded.ToString());
                Assert.Single(asked);
            }
        }

        [Fact]
        public void AlwaysLoadOfASourcePluginIsLostByAnEditToItsCodeAndTheFilesOfBinAndObjAreNotAskedAbout()
        {
            string folder = Stairs();
            string source = Path.Combine(folder, "StairsCommands.cs");
            string csproj = Path.Combine(folder, "Stairs.csproj");
            SourceProject.Write(folder, Path.Combine("obj", "Generated.cs"), "// not part of the build\n");
            var asked = new List<string>();
            var security = new CadLoadSecurity
            {
                SecureLoad = 1,
                Ask = p =>
                {
                    asked.Add(p);
                    return CadLoadAnswer.AlwaysLoad;
                },
            };

            using (CadPluginManager manager = Secured(security))
            {
                Assert.True(manager.Load(folder).Succeeded);
                Assert.Equal(new[] { csproj, source }, asked);

                Assert.True(manager.Reload("Stairs").Succeeded);
                Assert.Equal(2, asked.Count);

                File.AppendAllText(source, "// edited\n");

                Assert.True(manager.Reload("Stairs").Succeeded);
                Assert.Equal(new[] { csproj, source, source }, asked);
            }
        }

        [Fact]
        public void ASourcePluginOutsideTheTrustedFoldersIsRefusedAtSecureLoad2WithoutBuildingIt()
        {
            string folder = Stairs();

            using (CadPluginManager manager = Secured(new CadLoadSecurity { SecureLoad = 2 }))
            {
                CadPluginResult refused = manager.Load(folder);

                Assert.False(refused.Succeeded);
                Assert.Equal(
                    folder
                        + " is outside the trusted folders, and SECURELOAD 2 loads from them only. Add its folder to TRUSTEDPATHS.",
                    refused.Message
                );
                Assert.False(Directory.Exists(Path.Combine(folder, "bin")));
                Assert.False(Directory.Exists(Path.Combine(folder, "obj")));
                Assert.False(
                    Directory.Exists(_files.ShadowFolder)
                        && Directory.GetFileSystemEntries(_files.ShadowFolder).Length > 0
                );
                Assert.False(
                    Directory.Exists(_files.CacheFolder)
                        && Directory.GetFileSystemEntries(_files.CacheFolder).Length > 0
                );
            }
        }
    }
}
#endif
