using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// On a .NET 8 host without a <c>longPathAware</c> manifest (as <c>OpenCAD2D.exe</c> and <c>OpenCAD2D.Mcp.exe</c> ship),
    /// file-identity checks must still detect the open drawing's own file when either the own file or the target path exceeds
    /// 260 characters (deep folder, administrative share, or directory junction).
    /// </summary>
    public class McpLongPathIdentityTests
    {
        private readonly ITestOutputHelper _output;

        public McpLongPathIdentityTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static void CreateJunction(string linkPath, string targetPath)
        {
            var start = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c mklink /J \"" + linkPath + "\" \"" + targetPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using Process process = Process.Start(start);
            process.WaitForExit(15000);
            Assert.Equal(0, process.ExitCode);
        }

        private static string WriteSampleDxf(string path)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDocument.From(db).SaveAs(path);
            return path;
        }

        private static void DeleteTreeQuietly(string root)
        {
            try
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [Fact]
        public async Task DeepOwnFileOver260Chars_IsRefusedThroughJunctionAndLocalhostAdminShare()
        {
            string root = TestFolder.Make("longid-deep");
            string deep = root;

            for (int i = 0; i < 6; i++)
            {
                deep = Path.Combine(deep, "project folder number " + i + " padding");
            }

            string junc = Path.Combine(root, "j");

            try
            {
                Directory.CreateDirectory(deep);
                string deepOwn = WriteSampleDxf(Path.Combine(deep, "own.dxf"));
                Assert.True(deepOwn.Length > 260, "Expected own path over 260 chars, got " + deepOwn.Length);

                CreateJunction(junc, deep);
                string juncTarget = Path.Combine(junc, "own.dxf");
                byte[] before = File.ReadAllBytes(deepOwn);

                // Direct McpKit.Target refusal through the short junction to the deep folder.
                ArgumentException juncRefused = Assert.Throws<ArgumentException>(() =>
                    McpKit.Target(juncTarget, ".dxf", true, deepOwn, createFolder: false)
                );
                Assert.Contains("own file", juncRefused.Message);

                // End-to-end MCP save_as refusal with overwrite: true; file bytes must remain unchanged.
                await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = deepOwn });
                await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 99.0, 99.0 }));

                string mcpJunc = await harness.FailAsync("save_as", ("path", juncTarget), ("overwrite", true));
                Assert.Contains("own file", mcpJunc);
                Assert.Equal(before, File.ReadAllBytes(deepOwn));

                string shareTail = deepOwn[0] + @"$\" + deepOwn.Substring(3);
                string adminPlain = @"\\localhost\" + shareTail;
                string adminExt = @"\\?\UNC\localhost\" + shareTail;

                if (!File.Exists(adminPlain))
                {
                    _output.WriteLine(
                        "SKIPPED admin-share assertions: administrative share "
                            + adminPlain
                            + " is not reachable on this machine."
                    );
                    return;
                }

                Assert.True(adminPlain.Length > 260);
                Assert.True(adminExt.Length > 260);

                ArgumentException adminPlainRefused = Assert.Throws<ArgumentException>(() =>
                    McpKit.Target(adminPlain, ".dxf", true, deepOwn, createFolder: false)
                );
                Assert.Contains("own file", adminPlainRefused.Message);

                ArgumentException adminExtRefused = Assert.Throws<ArgumentException>(() =>
                    McpKit.Target(adminExt, ".dxf", true, deepOwn, createFolder: false)
                );
                Assert.Contains("own file", adminExtRefused.Message);

                string mcpAdminPlain = await harness.FailAsync("save_as", ("path", adminPlain), ("overwrite", true));
                Assert.Contains("own file", mcpAdminPlain);

                string mcpAdminExt = await harness.FailAsync("save_as", ("path", adminExt), ("overwrite", true));
                Assert.Contains("own file", mcpAdminExt);

                Assert.Equal(before, File.ReadAllBytes(deepOwn));
            }
            finally
            {
                if (Directory.Exists(junc))
                {
                    Directory.Delete(junc);
                }

                DeleteTreeQuietly(root);
            }
        }

        [Fact]
        public async Task ShortOwnFile_IsRefusedThroughLongJunctionLoopOver320Chars()
        {
            string root = TestFolder.Make("longid-loop");
            string real = Path.Combine(root, "real");
            string loop = Path.Combine(real, "loop");

            try
            {
                Directory.CreateDirectory(real);
                string shortOwn = WriteSampleDxf(Path.Combine(real, "own.dxf"));
                Assert.True(shortOwn.Length < 200);

                CreateJunction(loop, real);

                string loopedDir = real;

                while (Path.Combine(loopedDir, "own.dxf").Length < 327)
                {
                    loopedDir = Path.Combine(loopedDir, "loop");
                }

                string longLoopTarget = Path.Combine(loopedDir, "own.dxf");
                Assert.True(
                    longLoopTarget.Length >= 327,
                    "Expected loop target >= 327 chars, got " + longLoopTarget.Length
                );

                byte[] before = File.ReadAllBytes(shortOwn);

                ArgumentException refused = Assert.Throws<ArgumentException>(() =>
                    McpKit.Target(longLoopTarget, ".dxf", true, shortOwn, createFolder: false)
                );
                Assert.Contains("own file", refused.Message);

                await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = shortOwn });
                await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 88.0, 88.0 }));

                string mcpLoop = await harness.FailAsync("save_as", ("path", longLoopTarget), ("overwrite", true));
                Assert.Contains("own file", mcpLoop);
                Assert.Equal(before, File.ReadAllBytes(shortOwn));
            }
            finally
            {
                // Remove the self-referencing junction before deleting root so recursive deletion does not follow it.
                if (Directory.Exists(loop))
                {
                    Directory.Delete(loop);
                }

                DeleteTreeQuietly(root);
            }
        }

        private static void RunIcacls(string arguments)
        {
            var start = new ProcessStartInfo
            {
                FileName = "icacls.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using Process process = Process.Start(start);
            process.WaitForExit(15000);
            Assert.Equal(0, process.ExitCode);
        }

        [Fact]
        public async Task Save_ToSelfReferencingJunction_FailsAndLeavesOwnFileUnchanged()
        {
            string root = TestFolder.Make("save-selfjunc");
            string self = Path.Combine(root, "self");

            try
            {
                string own = WriteSampleDxf(Path.Combine(root, "own.dxf"));
                CreateJunction(self, self);
                string badTarget = Path.Combine(self, "copy.dxf");
                byte[] before = File.ReadAllBytes(own);

                ArgumentException targetErr = Assert.Throws<ArgumentException>(() =>
                    McpKit.SaveTarget(badTarget, false, own)
                );
                Assert.Contains("Cannot tell whether", targetErr.Message);

                await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = own });
                await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 55.0, 55.0 }));

                string failed = await harness.FailAsync("save", ("path", badTarget), ("overwrite", false));
                Assert.Contains("Cannot tell whether", failed);
                Assert.Equal(before, File.ReadAllBytes(own));
            }
            finally
            {
                if (Directory.Exists(self))
                {
                    Directory.Delete(self);
                }

                DeleteTreeQuietly(root);
            }
        }

        [Fact]
        public async Task Save_ToDenyAclTarget_FailsAndLeavesOwnFileUnchanged()
        {
            string root = TestFolder.Make("save-denyacl");
            string denied = Path.Combine(root, "denied.dxf");
            string user = Environment.UserName;
            bool aclSet = false;

            try
            {
                string own = WriteSampleDxf(Path.Combine(root, "own.dxf"));
                File.WriteAllText(denied, "keep-denied");
                RunIcacls("\"" + denied + "\" /deny \"" + user + ":(F)\"");
                aclSet = true;

                byte[] before = File.ReadAllBytes(own);

                ArgumentException saveTargetErr = Assert.Throws<ArgumentException>(() =>
                    McpKit.SaveTarget(denied, false, own)
                );
                Assert.Contains("Cannot tell whether", saveTargetErr.Message);

                ArgumentException saveTargetOverwriteErr = Assert.Throws<ArgumentException>(() =>
                    McpKit.SaveTarget(denied, true, own)
                );
                Assert.Contains("Cannot tell whether", saveTargetOverwriteErr.Message);

                ArgumentException targetErr = Assert.Throws<ArgumentException>(() =>
                    McpKit.Target(denied, ".dxf", true, own, createFolder: false)
                );
                Assert.Contains("Cannot tell whether", targetErr.Message);

                await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = own });
                await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 44.0, 44.0 }));

                string failed = await harness.FailAsync("save", ("path", denied), ("overwrite", false));
                Assert.Contains("Cannot tell whether", failed);
                Assert.Equal(before, File.ReadAllBytes(own));
            }
            finally
            {
                if (aclSet)
                {
                    try
                    {
                        RunIcacls("\"" + denied + "\" /remove:d \"" + user + "\"");
                    }
                    catch (Exception) { }
                }

                DeleteTreeQuietly(root);
            }
        }
    }
}
