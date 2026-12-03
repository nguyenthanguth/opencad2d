using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenCAD2D.Plugins;
using Xunit;
#if NET8_0_OR_GREATER
using OpenCAD2D.Wpf.Plugins;
#endif

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// Hardening checks for source plugin cache containment (<see cref="CadPluginManager"/> /
    /// <c>CadPluginCompiler</c>) and exact-folder trust (<see cref="CadPluginManager.IsTrusted"/>).
    /// </summary>
    public sealed class SourcePluginHardeningTests : IDisposable
    {
        private readonly PluginFiles _files = new PluginFiles();

        public void Dispose() => _files.Dispose();

        [Fact]
        public void IsTrusted_IsTrueForATrustedFolderItself_AndItsFilesAndSubfolders_AndFalseForASiblingWithTheSamePrefix()
        {
            string extFolder = Path.Combine(_files.Root, "trusted-ext");
            string sibling = Path.Combine(_files.Root, "trusted-ext-other");

            using (CadPluginManager manager = _files.Manager())
            {
                Assert.True(manager.AddTrustedFolder(extFolder));

                Assert.True(manager.IsTrusted(_files.PluginFolder));
                Assert.True(manager.IsTrusted(_files.PluginFolder + Path.DirectorySeparatorChar));
                Assert.True(manager.IsTrusted(extFolder));
                Assert.True(manager.IsTrusted(extFolder + Path.DirectorySeparatorChar));
                Assert.True(manager.IsTrusted(extFolder.ToUpperInvariant()));
                Assert.True(manager.IsTrusted(Path.Combine(extFolder, "Tool.dll")));
                Assert.True(manager.IsTrusted(Path.Combine(extFolder, "Sub", "Tool.dll")));

                Assert.False(manager.IsTrusted(sibling));
                Assert.False(manager.IsTrusted(Path.Combine(sibling, "Tool.dll")));
                Assert.False(manager.IsTrusted(_files.Root));
            }
        }

        [Fact]
        public void APluginFolderAddedDirectlyToTrustedFolders_LoadsWithoutAsking()
        {
            string folder = _files.SampleFolder(PluginFiles.Manifest(), "trusted-plugin");

            using (CadPluginManager manager = _files.Manager())
            {
                Assert.True(manager.AddTrustedFolder(folder));
                manager.ConfirmUntrusted = p => throw new InvalidOperationException("Not to be asked: " + p);

                CadPluginResult result = manager.Load(folder);

                Assert.True(result.Succeeded, result.ToString());
                Assert.True(result.Plugin.IsTrusted);
                Assert.True(Assert.Single(manager.Log).Trusted);
            }
        }

#if NET8_0_OR_GREATER
        [Fact]
        public void ASourcePluginFolderAddedDirectlyToTrustedFolders_LoadsWithoutAsking_ByCsproj()
        {
            string folder = Path.Combine(_files.Root, "trusted-source");
            string csproj = SourceProject.Folder(
                folder,
                SourceProject.Csproj(),
                "StairsCommands.cs",
                SourceProject.Stairs()
            );

            using (CadPluginManager manager = _files.Manager())
            {
                Assert.True(manager.AddTrustedFolder(folder));
                manager.ConfirmUntrusted = p => throw new InvalidOperationException("Not to be asked: " + p);

                CadPluginResult result = manager.Load(csproj);

                Assert.True(result.Succeeded, result.ToString());
                Assert.True(result.Plugin.IsTrusted);
                Assert.True(Assert.Single(manager.Log).Trusted);
            }
        }

        [Fact]
        public void ASourcePluginNamedDotDotInThePluginsFolder_IsRefused_AndLeavesFilesBesideTheCacheUntouched()
        {
            string cacheParent = Path.Combine(_files.Root, "cache-area");
            string cacheFolder = Path.Combine(cacheParent, "PluginCache");
            Directory.CreateDirectory(cacheParent);
            string marker = Path.Combine(cacheParent, "settings.json");
            File.WriteAllText(marker, "{\"keep\":true}", new UTF8Encoding(false));

            string pluginFolder = Path.Combine(_files.PluginFolder, "Evil");
            SourceProject.Folder(pluginFolder, SourceProject.Csproj(), "StairsCommands.cs", SourceProject.Stairs());
            SourceProject.Write(
                pluginFolder,
                CadPluginManifest.FileName,
                "{ \"name\": \"..\", \"version\": \"1.0.0\" }"
            );

            using (
                var manager = new CadPluginManager(
                    new CadPluginAssemblyLoader(cacheFolder),
                    _files.PluginFolder,
                    _files.SettingsPath,
                    _files.ShadowFolder
                )
            )
            {
                IReadOnlyList<CadPluginResult> results = manager.LoadAtStart();
                CadPluginResult result = Assert.Single(results);

                Assert.False(result.Succeeded);
                Assert.Empty(manager.Plugins);
                Assert.True(File.Exists(marker));
                Assert.Equal("{\"keep\":true}", File.ReadAllText(marker));
                Assert.Equal(new[] { marker }, Directory.GetFiles(cacheParent));
                Assert.False(Directory.Exists(cacheFolder));
            }
        }

        [Theory]
        [InlineData(".")]
        [InlineData("..")]
        [InlineData("...")]
        [InlineData("   ")]
        [InlineData(" . ")]
        [InlineData(".. ")]
        [InlineData("NUL")]
        public void CompilerRefusesPluginNamesThatDoNotResolveStrictlyBelowTheCacheFolder(string name)
        {
            string cacheParent = Path.Combine(_files.Root, "cache-area");
            string cacheFolder = Path.Combine(cacheParent, "PluginCache");
            Directory.CreateDirectory(cacheFolder);
            string parentMarker = Path.Combine(cacheParent, "marker.txt");
            string cacheMarker = Path.Combine(cacheFolder, "marker.txt");
            File.WriteAllText(parentMarker, "parent", new UTF8Encoding(false));
            File.WriteAllText(cacheMarker, "cache", new UTF8Encoding(false));

            string project = SourceProject.Folder(
                Path.Combine(_files.Root, "src-plugin"),
                SourceProject.Csproj(),
                "StairsCommands.cs",
                SourceProject.Stairs()
            );

            var compiler = new CadPluginCompiler(cacheFolder);

            Assert.Throws<CadPluginException>(() => compiler.Compile(name, project));
            Assert.True(File.Exists(parentMarker));
            Assert.True(File.Exists(cacheMarker));
            Assert.Equal(new[] { parentMarker }, Directory.GetFiles(cacheParent));
            Assert.Equal(new[] { cacheMarker }, Directory.GetFiles(cacheFolder));
        }

        [Fact]
        public void CompilerKeepsAWin32TrimmedNameStrictlyInsideTheCacheFolder()
        {
            string cacheParent = Path.Combine(_files.Root, "cache-area");
            string cacheFolder = Path.Combine(cacheParent, "PluginCache");
            Directory.CreateDirectory(cacheFolder);
            string parentMarker = Path.Combine(cacheParent, "marker.txt");
            string cacheMarker = Path.Combine(cacheFolder, "marker.txt");
            File.WriteAllText(parentMarker, "parent", new UTF8Encoding(false));
            File.WriteAllText(cacheMarker, "cache", new UTF8Encoding(false));

            string project = SourceProject.Folder(
                Path.Combine(_files.Root, "src-trimmed"),
                SourceProject.Csproj(),
                "StairsCommands.cs",
                SourceProject.Stairs()
            );

            CadPluginBuild build = new CadPluginCompiler(cacheFolder).Compile("a.", project);

            Assert.True(build.Succeeded, string.Join("\n", build.Errors));
            Assert.Equal(Path.Combine(cacheFolder, "a"), Path.GetDirectoryName(build.AssemblyPath));
            Assert.Equal(new[] { parentMarker }, Directory.GetFiles(cacheParent));
            Assert.Equal(new[] { cacheMarker }, Directory.GetFiles(cacheFolder));
        }
#endif
    }
}
