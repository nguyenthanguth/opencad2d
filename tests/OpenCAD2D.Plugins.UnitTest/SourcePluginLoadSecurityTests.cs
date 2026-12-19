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

        [Theory]
        [InlineData(CadLoadAnswer.AlwaysLoad)]
        [InlineData(CadLoadAnswer.LoadOnce)]
        public void ASourcePluginIsAskedAboutOnceByItsCsprojAndAnEditToAnySourceAsksAgainOnceButNotOneInBinOrObj(
            CadLoadAnswer answer
        )
        {
            string folder = Stairs();
            string csproj = Path.Combine(folder, "Stairs.csproj");
            string deeper = SourceProject.Write(folder, Path.Combine("Helpers", "Extra.cs"), "// helper\n");
            string generated = SourceProject.Write(
                folder,
                Path.Combine("obj", "Generated.cs"),
                "// not part of the build\n"
            );
            var asked = new List<string>();
            var security = new CadLoadSecurity
            {
                SecureLoad = 1,
                Ask = p =>
                {
                    asked.Add(p);
                    return answer;
                },
            };

            using (CadPluginManager manager = Secured(security))
            {
                Assert.True(manager.Load(folder).Succeeded);
                Assert.Equal(new[] { csproj }, asked);

                // Nothing edited: no question.
                Assert.True(manager.Reload("Stairs").Succeeded);
                Assert.Equal(new[] { csproj }, asked);

                // A file the build leaves out: no question.
                File.AppendAllText(generated, "// edited\n");
                Assert.True(manager.Reload("Stairs").Succeeded);
                Assert.Equal(new[] { csproj }, asked);

                // An edit to a source of the folder, or of a folder below it: one question, then none.
                File.AppendAllText(Path.Combine(folder, "StairsCommands.cs"), "// edited\n");
                Assert.True(manager.Reload("Stairs").Succeeded);
                Assert.Equal(new[] { csproj, csproj }, asked);
                Assert.True(manager.Reload("Stairs").Succeeded);
                Assert.Equal(2, asked.Count);

                File.AppendAllText(deeper, "// edited\n");
                Assert.True(manager.Reload("Stairs").Succeeded);
                Assert.Equal(new[] { csproj, csproj, csproj }, asked);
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
