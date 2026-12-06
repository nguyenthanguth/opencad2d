using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit26 findings #36, #69, and #70 in CadDrawingFile, CadPaths, and ShellNotice.</summary>
    public sealed class Audit26CoreFilePathsTests
    {
        private static void RunIcacls(string args)
        {
            using (
                Process p = Process.Start(
                    new ProcessStartInfo("icacls.exe", args)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    }
                )
            )
            {
                p.WaitForExit(15000);
            }
        }

        // Audit26 #36: Unreadable folder containing existing file of different name could hold a symlink to target -> Unknown,
        // while a non-reparse deny-ACL file inside a readable folder still returns Different against an unrelated file.
        [Fact]
        public void CadPaths_CompareFiles_UnreadableParentFolderWithDifferentFileName_ReturnsUnknown()
        {
            string root = Path.Combine(Path.GetTempPath(), "oc2d-a26-36-" + Guid.NewGuid().ToString("N"));
            string lockedDir = Path.Combine(root, "locked");
            string workDir = Path.Combine(root, "work");
            Directory.CreateDirectory(lockedDir);
            Directory.CreateDirectory(workDir);
            string aliasPath = Path.Combine(lockedDir, "alias.dwg");
            string deniedRegularFile = Path.Combine(workDir, "denied-regular.dwg");
            string realPath = Path.Combine(workDir, "real.dwg");
            string user = Environment.UserName;
            bool dirAclSet = false;
            bool fileAclSet = false;

            try
            {
                File.WriteAllText(aliasPath, "alias");
                File.WriteAllText(deniedRegularFile, "regular");
                File.WriteAllText(realPath, "real");
                RunIcacls("\"" + lockedDir + "\" /deny \"" + user + ":(OI)(CI)(F)\"");
                dirAclSet = true;
                RunIcacls("\"" + deniedRegularFile + "\" /deny \"" + user + ":(F)\"");
                fileAclSet = true;

                Assert.Equal(CadFileComparison.Unknown, CadPaths.CompareFiles(aliasPath, realPath));
                Assert.Equal(CadFileComparison.Different, CadPaths.CompareFiles(deniedRegularFile, realPath));
            }
            finally
            {
                if (fileAclSet)
                {
                    try
                    {
                        RunIcacls("\"" + deniedRegularFile + "\" /remove:d \"" + user + "\"");
                    }
                    catch (Exception) { }
                }

                if (dirAclSet)
                {
                    try
                    {
                        RunIcacls("\"" + lockedDir + "\" /remove:d \"" + user + "\"");
                    }
                    catch (Exception) { }
                }

                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        // Audit26 #69: ClearReadOnly preserves Hidden and other attributes while clearing ReadOnly.
        [Fact]
        public void CadDrawingFile_ClearReadOnly_PreservesHiddenAttribute()
        {
            string root = Path.Combine(Path.GetTempPath(), "oc2d-a26-69a-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                string bak = Path.Combine(root, "plan.bak");
                File.WriteAllText(bak, "V0");
                File.SetAttributes(bak, FileAttributes.ReadOnly | FileAttributes.Hidden);

                MethodInfo clearMethod = typeof(CadDrawingFile).GetMethod(
                    "ClearReadOnly",
                    BindingFlags.Static | BindingFlags.NonPublic
                );
                Assert.NotNull(clearMethod);
                clearMethod.Invoke(null, new object[] { bak });

                FileAttributes after = File.GetAttributes(bak);
                Assert.Equal(0, (int)(after & FileAttributes.ReadOnly));
                Assert.NotEqual(0, (int)(after & FileAttributes.Hidden));
                File.SetAttributes(bak, FileAttributes.Normal);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        // Audit26 #69: ShellNotice.FolderChanged strips \\?\ extended prefix before sending to shell/observer.
        [Fact]
        public void ShellNotice_FolderChanged_StripsExtendedPrefix()
        {
            string plain = @"C:\work\drawings";
            string observed = null;
            ShellNotice.Observer = folder => observed = folder;
            try
            {
                ShellNotice.FolderChanged(@"\\?\" + plain);
            }
            finally
            {
                ShellNotice.Observer = null;
            }

            Assert.Equal(plain, observed);
        }

        // Audit26 #70: Missing paths mixing '/' or '..' with 8.3 short parent names must still compare Same.
        [Fact]
        public void CadPaths_CompareFiles_BothMissingWithForwardSlashesAndShortName_ReturnsSame()
        {
            string unique = "oc2d-a26-missing-" + Guid.NewGuid().ToString("N") + ".dwg";
            string shortSide = @"\\?\C:\PROGRA~1\" + unique;
            string longForwardSide = @"C:/Program Files/sub/../" + unique;

            Assert.Equal(CadFileComparison.Same, CadPaths.CompareFiles(shortSide, longForwardSide));
        }
    }
}
