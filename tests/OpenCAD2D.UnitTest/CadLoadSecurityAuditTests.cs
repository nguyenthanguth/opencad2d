using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for <see cref="CadLoadSecurity"/> trust-path parsing, code-file extension checks and path
    /// normalization (audit6 rows 1, 22, 47).
    /// </summary>
    [Collection("LispSerial")]
    public sealed class CadLoadSecurityAuditTests : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "gh-loadsec-audit-" + Guid.NewGuid().ToString("N")
        );

        public CadLoadSecurityAuditTests()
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
        }

        private string Make(string relative, string text = "(princ)")
        {
            string path = Path.Combine(_root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text));
            return path;
        }

        private static string Sha(string path)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return BitConverter
                    .ToString(sha.ComputeHash(File.ReadAllBytes(path)))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetShortPathNameW", SetLastError = true)]
        private static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint size);

        private static string ShortPathOf(string path)
        {
            var buffer = new StringBuilder(1024);
            uint n = GetShortPathName(path, buffer, (uint)buffer.Capacity);
            return n > 0 && n < buffer.Capacity ? buffer.ToString() : path;
        }

        [Fact]
        public void BackslashDotsEntry_DoesNotTrustTheCurrentDrive()
        {
            string currentDrive = Path.GetPathRoot(Directory.GetCurrentDirectory());
            string fileOnCurrentDrive = Path.Combine(currentDrive, "anywhere", "evil.lsp");

            var security = new CadLoadSecurity { TrustedPaths = @"\..." };

            Assert.False(security.IsTrusted(fileOnCurrentDrive));
        }

        [Fact]
        public void DriveRelativeBackslashEntry_DoesNotTrustAFolderOnTheCurrentDrive()
        {
            string currentDrive = Path.GetPathRoot(Directory.GetCurrentDirectory());
            string folder = Path.Combine(currentDrive, "gh-audit-rel-folder");
            string withoutDrive = folder.Substring(2);
            string file = Path.Combine(folder, "evil.lsp");

            var security = new CadLoadSecurity { TrustedPaths = withoutDrive };

            Assert.False(security.IsTrusted(file));
        }

        [Fact]
        public void DriveWorkingFolderRelativeEntry_DoesNotTrustFiles()
        {
            string cwd = Directory.GetCurrentDirectory();
            string drive = cwd.Substring(0, 2);
            string relative = @"..\..\..\..\gh-audit-rel-cwd";
            string resolved = Path.GetFullPath(drive + relative);
            string file = Path.Combine(resolved, "evil.lsp");
            Assert.False(new CadLoadSecurity().IsTrusted(file));

            var security = new CadLoadSecurity { TrustedPaths = drive + relative };

            Assert.False(security.IsTrusted(file));
        }

        [Theory]
        [InlineData(@"\\...")]
        [InlineData(@"\\")]
        [InlineData(@"\\server")]
        [InlineData(@"\\server\")]
        [InlineData(@"\\server\...")]
        public void IncompleteUncEntry_TrustsNoShare(string entry)
        {
            var security = new CadLoadSecurity { TrustedPaths = entry };

            Assert.False(security.IsTrusted(@"\\server\share\evil.lsp"));
            Assert.False(security.IsTrusted(@"\\attacker\share\evil.lsp"));
        }

        [Theory]
        [InlineData("payload.lsp.")]
        [InlineData("payload.lsp..")]
        [InlineData("payload.lsp ")]
        [InlineData("payload.lsp . ")]
        [InlineData("payload.lsp:stream")]
        [InlineData("payload.lsp::$DATA")]
        [InlineData(@"C:\dir\payload.py:ads")]
        [InlineData("C:payload.lsp:ads")]
        public void IsCodeFile_RecognizesTrailingDotsSpacesAndAlternateDataStreams(string path)
        {
            Assert.True(CadLoadSecurity.IsCodeFile(path));
        }

        [Fact]
        public void ExtendedPathPrefix_MatchesProgramFolderAndTrustedPaths()
        {
            string programFile = Path.Combine(CadLoadSecurity.ProgramFolder, "Lisps", "a.lsp");
            var security = new CadLoadSecurity { TrustedPaths = @"\\server\share\..." };

            Assert.True(security.IsTrusted(@"\\?\" + programFile));
            Assert.True(security.IsTrusted(@"\\?\UNC\server\share\sub\a.lsp"));
        }

        [Fact]
        public void AlwaysLoaded_NormalizesForwardSlashesInConfiguredEntries()
        {
            string file = Make(@"other\tool.lsp");
            var security = new CadLoadSecurity { AlwaysLoaded = new[] { Sha(file) + "|" + file.Replace('\\', '/') } };

            Assert.True(security.MayLoad(file));
        }

        [Fact]
        public void Short83Path_MatchesTrustedFolderAndAlwaysLoaded()
        {
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            if (!string.IsNullOrEmpty(programFiles) && Directory.Exists(programFiles))
            {
                string shortPf = ShortPathOf(programFiles);

                if (!string.Equals(shortPf, programFiles, StringComparison.OrdinalIgnoreCase))
                {
                    var fromLong = new CadLoadSecurity { TrustedPaths = programFiles };
                    Assert.True(fromLong.IsTrusted(Path.Combine(shortPf, "tool.lsp")));

                    var fromShort = new CadLoadSecurity { TrustedPaths = shortPf };
                    Assert.True(fromShort.IsTrusted(Path.Combine(programFiles, "tool.lsp")));
                }
            }

            string folder = Path.Combine(_root, "long folder name for short path");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "long script name.lsp");
            File.WriteAllText(file, "(princ)");

            string shortFile = ShortPathOf(file);

            if (string.Equals(shortFile, file, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var trusted = new CadLoadSecurity { TrustedPaths = folder };
            Assert.True(trusted.IsTrusted(shortFile));

            var always = new CadLoadSecurity { AlwaysLoaded = new[] { Sha(file) + "|" + file } };
            Assert.True(always.MayLoad(shortFile));
        }
    }
}
