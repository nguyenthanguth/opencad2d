using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.PythonEnvTestSupport;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The packages a tool's venv gets are the ones the question listed (V12 L4): a release that appears between the dry run and the
    /// answer is not installed, and the pins are put back as exact versions without their dependencies. Every pip run is real and
    /// offline, as in <see cref="PythonEnvTests"/>.
    /// </summary>
    public sealed class PythonEnvApprovedSetTests : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "OpenCAD2D.PythonEnvTests",
            Guid.NewGuid().ToString("N")
        );

        public PythonEnvApprovedSetTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_root, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [Fact]
        public void AReleaseThatAppearsWhileTheQuestionIsOpen_IsNotInstalled_TheVersionsListedAre()
        {
            string wheelhouse = Path.Combine(_root, "wheelhouse");
            Wheel(wheelhouse, "late-pkg", "1.0");
            PythonEnvironments environments = Environments(_root, wheelhouse);
            var listed = new List<string>();
            environments.Confirm = (tool, packages) =>
            {
                listed.AddRange(packages.Select(p => p.ToString()));
                Wheel(wheelhouse, "late-pkg", "1.1");
                return true;
            };

            PythonEnvironment environment = environments.Prepare(Tool(_root, "Tool", "late-pkg\n"), MachinePython);

            Assert.True(environment.IsReady, environment.Error);
            Assert.Equal(new[] { "late-pkg 1.0" }, listed);
            Assert.Equal("1.0", Run(environment.Python, "import late_pkg; print(late_pkg.VERSION)"));
        }

        [Fact]
        public void ThePackagesPipNeededAreInstalledAsListed_WithNoDependencyChosenAgain()
        {
            string wheelhouse = Path.Combine(_root, "wheelhouse");
            Wheel(wheelhouse, "base-pkg", "1.0");
            Wheel(wheelhouse, "top-pkg", "1.0", new[] { "base-pkg>=1.0" });
            PythonEnvironments environments = Environments(_root, wheelhouse);
            environments.Confirm = (tool, packages) =>
            {
                Wheel(wheelhouse, "base-pkg", "1.1");
                return true;
            };

            PythonEnvironment environment = environments.Prepare(Tool(_root, "Tool", "top-pkg\n"), MachinePython);

            Assert.True(environment.IsReady, environment.Error);
            Assert.Equal("1.0", Run(environment.Python, "import base_pkg; print(base_pkg.VERSION)"));
            Assert.Equal("1.0", Run(environment.Python, "import top_pkg; print(top_pkg.VERSION)"));
        }

        [Fact]
        public void InstallingTheApprovedSet_PassesNoDepsToPip()
        {
            string wheelhouse = Path.Combine(_root, "wheelhouse");
            var environments = new PythonEnvironments(
                Path.Combine(_root, "envs"),
                Path.Combine(_root, "base"),
                Path.Combine(_root, "python"),
                Path.Combine(_root, "wheels"),
                new[] { "--no-index", "--find-links", wheelhouse }
            );
            string venvPython = Path.Combine(_root, "envs", "Tool-12345678", "Scripts", "python.exe");
            string requirementsFile = Path.Combine(_root, "envs", "Tool-12345678", "opencad2d-requirements.txt");

            string[] args = environments.ApprovedInstallArguments(venvPython, requirementsFile);

            Assert.Equal(
                new[]
                {
                    "-I",
                    "-X",
                    "utf8",
                    "-m",
                    "pip",
                    "--python",
                    venvPython,
                    "install",
                    "--no-deps",
                    "-r",
                    requirementsFile,
                    "--no-index",
                    "--find-links",
                    wheelhouse,
                    "--only-binary",
                    ":all:",
                },
                args
            );
        }
    }
}
