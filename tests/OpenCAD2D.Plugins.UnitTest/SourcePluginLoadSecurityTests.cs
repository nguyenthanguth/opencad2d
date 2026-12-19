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
            }
        }
    }
}
#endif
