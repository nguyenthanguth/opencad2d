using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;
using Xunit;
#if NET8_0_OR_GREATER
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
#else
using System.Reflection.Emit;
#endif

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// Regression tests for audit11 plugin loader, project reader, package cache and restorer findings (#6, #14, #39, #40).
    /// </summary>
    public sealed class SourcePluginAudit11Tests : IDisposable
    {
        private readonly PluginFiles _files = new PluginFiles();

        public void Dispose() => _files.Dispose();

#if !NET8_0_OR_GREATER
        [Fact]
        public void AssemblyResolve_WithByteLoadedRequestingAssembly_ReturnsNullInsteadOfThrowing()
        {
            string uniqueName = "Audit11ByteLoaded_" + Guid.NewGuid().ToString("N");
            string dllName = uniqueName + ".dll";
            AssemblyBuilder builder = AppDomain.CurrentDomain.DefineDynamicAssembly(
                new AssemblyName(uniqueName),
                AssemblyBuilderAccess.Save,
                _files.Root
            );
            builder.DefineDynamicModule(uniqueName, dllName);
            builder.Save(dllName);

            byte[] bytes = File.ReadAllBytes(Path.Combine(_files.Root, dllName));
            Assembly fromBytes = Assembly.Load(bytes);

            Assert.False(fromBytes.IsDynamic);
            Assert.Equal(string.Empty, fromBytes.Location);

            MethodInfo resolve = typeof(CadPluginAssemblyLoader).GetMethod(
                "Resolve",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(resolve);
            var handler = (ResolveEventHandler)Delegate.CreateDelegate(typeof(ResolveEventHandler), resolve);

            Assembly result = handler(
                null,
                new ResolveEventArgs("Missing.Audit11.Assembly, Version=1.0.0.0", fromBytes)
            );

            Assert.Null(result);
        }
#endif

#if NET8_0_OR_GREATER
        [Fact]
        public async Task PackageRestorer_StalledHttpServer_TimesOutInsteadOfHanging()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();

            try
            {
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                Task<TcpClient> accept = listener.AcceptTcpClientAsync();
                string url = "http://127.0.0.1:" + port + "/v3/index.json";
                var restorer = new CadPackageRestorer(url, Path.Combine(_files.Root, "packages"))
                {
                    OperationTimeout = TimeSpan.FromMilliseconds(500),
                };
                var errors = new List<CadPluginError>();
                var requests = new[] { new CadPackageRequest("Foo", "1.0.0", 5, 6) };

                Task<List<CadPackageEntry>> work = Task.Run(() =>
                    restorer.Resolve("Stairs", "Stairs.csproj", requests, errors)
                );

                Task finished = await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(5)));
                Assert.True(ReferenceEquals(finished, work), "Resolve hung waiting on a stalled HTTP server.");
                CadPackageSourceException ex = await Assert.ThrowsAsync<CadPackageSourceException>(() => work);
                Assert.Equal("The request timed out.", ex.Message);

                if (accept.IsCompletedSuccessfully)
                {
                    (await accept).Dispose();
                }
            }
            finally
            {
                listener.Stop();
            }
        }

        [Fact]
        public void PluginProject_ReadSources_ExcludesCapitalizedBinAndObjFolders()
        {
            string folder = Path.Combine(_files.Root, "case-bin-obj");
            string csproj = SourceProject.Folder(folder, SourceProject.Csproj(), "Commands.cs", SourceProject.Stairs());
            SourceProject.Write(
                Path.Combine(folder, "Obj", "Debug", "net8.0"),
                "Generated.AssemblyInfo.cs",
                "[assembly: System.Reflection.AssemblyTitleAttribute(\"Dup\")]\n"
            );
            SourceProject.Write(
                Path.Combine(folder, "Bin", "Release"),
                "Stale.cs",
                "namespace Stale { public class Old { } }\n"
            );

            var errors = new List<CadPluginError>();
            var warnings = new List<string>();
            CadPluginProject project = CadPluginProject.Read(csproj, errors, warnings);

            Assert.Empty(errors);
            Assert.Equal(new[] { "Commands.cs" }, project.Sources.Select(s => s.Name).ToArray());
        }

        [Fact]
        public void PluginProject_Inside_AcceptsFilesUnderDriveRootFolder()
        {
            string folder = Path.Combine(_files.Root, "root-check");
            string csproj = SourceProject.Folder(folder, SourceProject.Csproj(), "Commands.cs", SourceProject.Stairs());
            CadPluginProject project = CadPluginProject.Read(csproj, new List<CadPluginError>(), new List<string>());

            PropertyInfo folderProp = typeof(CadPluginProject).GetProperty(
                "Folder",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            MethodInfo insideMethod = typeof(CadPluginProject).GetMethod(
                "Inside",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(folderProp);
            Assert.NotNull(insideMethod);

            folderProp.SetValue(project, @"D:\");
            var inside = (string)insideMethod.Invoke(project, new object[] { "Commands.cs" });
            var self = (string)insideMethod.Invoke(project, new object[] { "." });
            var outside = (string)insideMethod.Invoke(project, new object[] { @"C:\Other\Commands.cs" });

            Assert.Equal(@"D:\Commands.cs", inside);
            Assert.Null(self);
            Assert.Null(outside);
        }

        [Theory]
        [InlineData("[{\"id\":null,\"version\":\"1.0.0\"}]")]
        [InlineData("[{\"id\":\"Foo\",\"version\":null}]")]
        [InlineData("[{\"id\":\"Foo\",\"version\":\"not-a-version\"}]")]
        [InlineData("[{\"id\":\"Foo\",\"version\":\"1.0.0\",\"compile\":null}]")]
        public void PackageSet_CorruptCacheJson_ReResolvesInsteadOfThrowing(string corruptJson)
        {
            var feed = new SourcePluginFeed(Path.Combine(_files.Root, "feed"));
            feed.AddLibrary("Foo", "1.0.0", "1.0");
            string folder = Path.Combine(_files.Root, "dev", "Stairs");
            SourceProject.Write(folder, "Commands.cs", SourceProject.Stairs());
            string csproj = SourceProject.Write(
                folder,
                "Stairs.csproj",
                SourceProject.Csproj(items: new[] { "<PackageReference Include=\"Foo\" Version=\"1.0.0\" />" })
            );

            string pluginCache = Path.Combine(_files.CacheFolder, "Stairs");
            Directory.CreateDirectory(pluginCache);
            string listPath = Path.Combine(pluginCache, CadPackageSet.ListFileName(File.ReadAllBytes(csproj)));
            File.WriteAllText(listPath, corruptJson, new UTF8Encoding(false));

            var restorer = new CadPackageRestorer(feed.Folder, Path.Combine(_files.Root, "packages"));
            var compiler = new CadPluginCompiler(_files.CacheFolder, restorer) { ConfirmDownload = (n, p) => true };

            CadPluginBuild build = compiler.Compile("Stairs", csproj);

            Assert.True(build.Succeeded, string.Join("\n", build.Errors));
        }

        [Fact]
        public void PackageRestorer_IsComplete_WithMalformedVersion_ReturnsFalse()
        {
            var restorer = new CadPackageRestorer(
                Path.Combine(_files.Root, "feed"),
                Path.Combine(_files.Root, "packages")
            );

            Assert.False(restorer.IsComplete("Foo", "not-a-version", null));
            Assert.False(restorer.IsComplete("Foo", null, null));
            Assert.False(restorer.IsComplete(null, "1.0.0", null));
        }
#endif
    }
}
