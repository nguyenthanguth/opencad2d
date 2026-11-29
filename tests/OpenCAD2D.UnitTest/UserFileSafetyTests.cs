using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using OpenCAD2D.Lisp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The files a user saves or exports that hold work of their own (a workbook, a CSV, a data extraction file, a named
    /// filter list, a plot style table) are written in one piece: a temporary file beside them, then the file replaced, so
    /// that a fault inside the write leaves the file as it was. Every path is in a folder of the test's own.
    /// </summary>
    public sealed class UserFileSafetyTests : IDisposable
    {
        private const int OldLength = 6000;
        private const string Key = @"HKEY_CURRENT_USER\Software\Mine";

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-userfile-safety-" + Guid.NewGuid().ToString("N")
        );

        public UserFileSafetyTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private string[] Files() => Directory.GetFiles(_folder).Select(Path.GetFileName).OrderBy(n => n).ToArray();

        private static CadSheet Sheet(string text)
        {
            var sheet = new CadSheet("S");
            sheet.Set(0, 0, CadSheetCell.OfText(text));
            sheet.Set(0, 1, CadSheetCell.OfNumber(12.5));
            return sheet;
        }

        /// <summary>
        /// Holds the file open for reading where it may be replaced (as a program that has it open but lets it be deleted does),
        /// runs the write, and says what that reader saw of the file: a file written over in place shows the reader the new
        /// bytes or none; one replaced by a whole new file leaves the reader the old bytes.
        /// </summary>
        private byte[] WriteWhileHeld(string path, Action write)
        {
            File.WriteAllBytes(path, Enumerable.Repeat((byte)'o', OldLength).ToArray());

            using (
                var reader = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete
                )
            )
            {
                write();
                var seen = new byte[OldLength];
                int count = reader.Read(seen, 0, seen.Length);
                Array.Resize(ref seen, count);
                return seen;
            }
        }

        private void AssertReplacedWhole(string path, Action write)
        {
            byte[] seen = WriteWhileHeld(path, write);

            Assert.Equal(Enumerable.Repeat((byte)'o', OldLength).ToArray(), seen);
            Assert.NotEqual(OldLength, new FileInfo(path).Length);
            Assert.Equal(new[] { Path.GetFileName(path) }, Files());
        }

        [Fact]
        public void ANewWorkbookWriteThatFails_LeavesTheOldFileAsItWas_AndNoTemporaryFile()
        {
            string path = Path.Combine(_folder, "out.xlsx");
            byte[] old = Encoding.ASCII.GetBytes("the workbook the user had");
            File.WriteAllBytes(path, old);

            // A control character is no character of an XML document: the write fails once the file is open.
            Assert.ThrowsAny<ArgumentException>(() => CadWorkbook.Write(path, "Sheet1", Sheet("a\u0001b")));

            Assert.Equal(old, File.ReadAllBytes(path));
            Assert.Equal(new[] { "out.xlsx" }, Files());
        }

        [Fact]
        public void ADataExtractionToXlsxThatFails_LeavesTheOldFileAsItWas()
        {
            string path = Path.Combine(_folder, "parts.xlsx");
            byte[] old = Encoding.ASCII.GetBytes("last week's extraction");
            File.WriteAllBytes(path, old);

            Assert.ThrowsAny<ArgumentException>(() => CadExtraction.WriteFile(path, Sheet("a\u0002b")));

            Assert.Equal(old, File.ReadAllBytes(path));
            Assert.Equal(new[] { "parts.xlsx" }, Files());
        }

        [Fact]
        public void ANewWorkbook_IsWrittenWhole_ReplacingTheOldFileInOnePiece()
        {
            string path = Path.Combine(_folder, "out.xlsx");

            AssertReplacedWhole(path, () => CadWorkbook.Write(path, "Sheet1", Sheet("bolt")));

            using (ZipArchive archive = ZipFile.OpenRead(path))
            {
                Assert.NotNull(archive.GetEntry("xl/worksheets/sheet1.xml"));
            }
        }

        [Fact]
        public void ANewWorkbook_InAFolderThatIsMissing_IsStillRefusedAsAPlainWriteIs()
        {
            string path = Path.Combine(_folder, "nothing", "out.xlsx");

            Assert.Throws<DirectoryNotFoundException>(() => CadWorkbook.Write(path, "Sheet1", Sheet("bolt")));

            Assert.False(Directory.Exists(Path.Combine(_folder, "nothing")));
        }

        [Theory]
        [InlineData(".csv")]
        [InlineData(".txt")]
        [InlineData(".xlsx")]
        public void ADataExtractionFile_IsReplacedInOnePiece(string extension)
        {
            string path = Path.Combine(_folder, "parts" + extension);

            AssertReplacedWhole(path, () => CadExtraction.WriteFile(path, Sheet("bolt")));
        }

        [Fact]
        public void ACsvFileOfADataLink_IsReplacedInOnePiece()
        {
            string path = Path.Combine(_folder, "link.csv");

            AssertReplacedWhole(path, () => CadCsvFile.Write(path, Sheet("bolt")));

            Assert.Equal("bolt,12.5\r\n", File.ReadAllText(path));
        }

        [Fact]
        public void ADataExtractionSettingsFile_IsReplacedInOnePiece()
        {
            string path = Path.Combine(_folder, "parts.dxe");

            AssertReplacedWhole(path, () => new CadExtractionSettings().Save(path));

            Assert.NotNull(CadExtractionSettings.Load(path));
        }

        [Fact]
        public void ANamedFilterListFile_IsReplacedInOnePiece()
        {
            string path = Path.Combine(_folder, "filter.nfl");
            var filter = new CadSelectionFilter { FilePath = path };
            filter.Lines.Add(new CadFilterLine(CadFilterProperty.Layer, "WALLS"));

            AssertReplacedWhole(path, () => Assert.Null(filter.SaveAs("Lines")));
        }

        [Fact]
        public void ACustomDictionaryAfterAWordIsTakenOut_IsReplacedInOnePiece()
        {
            string path = Path.Combine(_folder, "custom.dic");
            string kept = string.Concat(Enumerable.Repeat("beta\n", 1000));
            File.WriteAllText(path, "alpha\n" + kept);
            var dictionary = new CadSpellDictionary(path);
            byte[] old = File.ReadAllBytes(path);
            byte[] seen;

            using (
                var reader = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete
                )
            )
            {
                Assert.Null(dictionary.Remove("alpha"));
                seen = new byte[old.Length];
                Assert.Equal(old.Length, reader.Read(seen, 0, seen.Length));
            }

            Assert.Equal(old, seen);
            Assert.Equal(kept, File.ReadAllText(path));
            Assert.Equal(new[] { "custom.dic" }, Files());
        }

        [Fact]
        public void APlotStyleTable_IsReplacedInOnePiece()
        {
            string path = Path.Combine(_folder, "mine.ctb");

            AssertReplacedWhole(path, () => CadPlotStyleSheet.NewColorDependent().Save(path));

            Assert.NotNull(CadPlotStyleSheet.Load(path));
        }

        [Fact]
        public void AFileInAFolderThatMayNotHaveFilesMade_IsStillWrittenOver_AsAPlainWriteDoes()
        {
            string path = Path.Combine(_folder, "shared.ctb");
            File.WriteAllBytes(path, Enumerable.Repeat((byte)'o', OldLength).ToArray());
            var deny = new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User,
                FileSystemRights.CreateFiles,
                InheritanceFlags.None,
                PropagationFlags.None,
                AccessControlType.Deny
            );
            var folder = new DirectoryInfo(_folder);
            DirectorySecurity security = folder.GetAccessControl();
            security.AddAccessRule(deny);
            folder.SetAccessControl(security);

            try
            {
                // The file may be changed (it took no deny), but no new file may be made beside it: the write goes over the file.
                CadPlotStyleSheet.NewColorDependent().Save(path);
            }
            finally
            {
                security.RemoveAccessRule(deny);
                folder.SetAccessControl(security);
            }

            Assert.NotEqual(OldLength, new FileInfo(path).Length);
            Assert.NotNull(CadPlotStyleSheet.Load(path));
            Assert.Equal(new[] { "shared.ctb" }, Files());
        }

        [Fact]
        public void AFileInAFolderThatMayNotHaveFilesMade_IsLeftAsItWas_WhenItsContentFailsHalfWritten()
        {
            string path = Path.Combine(_folder, "out.xlsx");
            byte[] old = Encoding.ASCII.GetBytes("the workbook the user had");
            File.WriteAllBytes(path, old);
            var deny = new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User,
                FileSystemRights.CreateFiles,
                InheritanceFlags.None,
                PropagationFlags.None,
                AccessControlType.Deny
            );
            var folder = new DirectoryInfo(_folder);
            DirectorySecurity security = folder.GetAccessControl();
            security.AddAccessRule(deny);
            folder.SetAccessControl(security);

            try
            {
                // A control character is no character of an XML document: the write fails once the file is open and part written.
                Assert.ThrowsAny<ArgumentException>(() => CadWorkbook.Write(path, "Sheet1", Sheet("a\u0001b")));
            }
            finally
            {
                security.RemoveAccessRule(deny);
                folder.SetAccessControl(security);
            }

            Assert.Equal(old, File.ReadAllBytes(path));
            Assert.Equal(new[] { "out.xlsx" }, Files());
        }

        [Fact]
        public void APlotStampParameterFile_IsReplacedInOnePiece()
        {
            string path = Path.Combine(_folder, "stamp.pss");

            AssertReplacedWhole(path, () => new CadPlotStamp().SaveParameterFile(path));
        }

        [Fact]
        public void APublishList_IsReplacedInOnePiece()
        {
            string path = Path.Combine(_folder, "set.dsd");

            AssertReplacedWhole(path, () => new CadDsdFile().Write(path));
        }

        [Fact]
        public void TheLispRegistryFile_IsReplacedInOnePiece()
        {
            string path = Path.Combine(_folder, "registry.txt");
            var store = new LispRegistryStore();
            store.Write(Key, "Size", 12);

            AssertReplacedWhole(path, () => store.Save(path));

            Assert.Equal(12, LispRegistryStore.Load(path).Read(Key, "Size"));
        }
    }
}
