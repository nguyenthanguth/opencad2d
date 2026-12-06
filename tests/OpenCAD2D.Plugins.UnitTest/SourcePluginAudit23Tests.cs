#if NET8_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NuGet.Frameworks;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Versioning;
using OpenCAD2D.Wpf;
using OpenCAD2D.Wpf.Plugins;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// Regression tests for audit23 findings in Plugins (#25, #26).
    /// </summary>
    public sealed class Audit23MediumPluginTests : IDisposable
    {
        private readonly string _root;

        public Audit23MediumPluginTests()
        {
            _root = Path.Combine(Path.GetTempPath(), "gk", "plugins", "a23", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_root))
                {
                    Directory.Delete(_root, true);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ---- #25: Intermediate pass NU1202 errors must not fail resolution once a later pass upgrades the package ----

        [Fact]
        public void Audit23_25_Resolve_ClearsIntermediatePassErrors_WhenLaterPassUpgradesPackage()
        {
            var feed = new SourcePluginFeed(Path.Combine(_root, "feed"));
            string packages = Path.Combine(_root, "packages");

            // A 1.0.0 only has a net45 dependency group (incompatible with net8.0 -> NU1202 on pass 2).
            var a1 = new PackageBuilder
            {
                Id = "PkgA",
                Version = NuGetVersion.Parse("1.0.0"),
                Description = "A 1.0",
            };
            a1.Authors.Add("tests");
            a1.DependencyGroups.Add(
                new PackageDependencyGroup(
                    NuGetFramework.Parse("net45"),
                    new[] { new PackageDependency("UnusedOld", VersionRange.Parse("1.0.0")) }
                )
            );
            using (FileStream s = File.Create(Path.Combine(feed.Folder, "PkgA.1.0.0.nupkg")))
            {
                a1.Save(s);
            }

            // A 2.0.0 supports net8.0 cleanly.
            feed.AddLibrary("PkgA", "2.0.0", "2.0");
            // P 1.0.0 asks for A >= 1.0.0 (pass 1 chooses A 1.0.0 -> pass 2 hits NU1202 on A 1.0.0).
            feed.AddLibrary("PkgP", "1.0.0", "1.0", needs: SourcePluginFeed.Dep("PkgA", "1.0.0"));
            // Q 1.0.0 -> R 1.0.0 -> A >= 2.0.0 (pass 2 chooses R 1.0.0 -> pass 3 upgrades A to 2.0.0 cleanly).
            feed.AddLibrary("PkgR", "1.0.0", "1.0", needs: SourcePluginFeed.Dep("PkgA", "2.0.0"));
            feed.AddLibrary("PkgQ", "1.0.0", "1.0", needs: SourcePluginFeed.Dep("PkgR", "1.0.0"));

            var restorer = new CadPackageRestorer(feed.Folder, packages);
            var errors = new List<CadPluginError>();
            List<CadPackageEntry> resolved = restorer.Resolve(
                "Tool",
                "Tool.csproj",
                new[] { new CadPackageRequest("PkgP", "1.0.0", 5, 5), new CadPackageRequest("PkgQ", "1.0.0", 6, 5) },
                errors
            );

            Assert.Empty(errors);
            Assert.NotNull(resolved);
            CadPackageEntry a = Assert.Single(resolved, e => e.Id == "PkgA");
            Assert.Equal("2.0.0", a.Version);
        }

        // ---- #26: PackageReference without Include (e.g. Update="Foo") must not create an empty-id request ----

        [Fact]
        public void Audit23_26_CadPluginProject_IgnoresPackageReferenceUpdateWithoutInclude()
        {
            string folder = Path.Combine(_root, "proj");
            Directory.CreateDirectory(folder);
            string csproj = Path.Combine(folder, "Demo.csproj");
            File.WriteAllText(
                csproj,
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n"
                    + "  <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>\n"
                    + "  <ItemGroup>\n"
                    + "    <PackageReference Update=\"Newtonsoft.Json\" Version=\"13.0.3\" />\n"
                    + "  </ItemGroup>\n"
                    + "</Project>\n"
            );

            var errors = new List<CadPluginError>();
            var warnings = new List<string>();
            CadPluginProject project = CadPluginProject.Read(csproj, errors, warnings);

            Assert.Empty(errors);
            Assert.Empty(project.Packages);
        }

        // ---- #65: CadPluginRoslyn error path formatting preserves relative path at drive root ----

        [Fact]
        public void Audit23_65_CadPluginRoslyn_RelativePath_HandlesDriveRootFolder()
        {
            var method = typeof(CadPluginRoslyn).GetMethod(
                "RelativePath",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic
            );
            Assert.NotNull(method);

            string rel = (string)method.Invoke(null, new object[] { @"D:\", @"D:\Sub\A.cs" });
            Assert.Equal(@"Sub\A.cs", rel);
        }
    }
}
#endif
