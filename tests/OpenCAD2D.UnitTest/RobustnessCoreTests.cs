using System;
using System.IO;
using System.Text;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Three small faults of the core that a crafted or unusual input brought out (FIX-1 R-B): a PNG whose first chunk claims
    /// a length that runs past the end of the file, the lock file of a sheet set for a user whose name is not ASCII, and the
    /// relative path of an external reference on another server or share.
    /// </summary>
    public sealed class RobustnessCoreTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "robustness-core-" + Guid.NewGuid().ToString("N")
        );

        public RobustnessCoreTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A folder a scanner still holds is left for the system to clear.
            }
        }

        /// <summary>A PNG of 40 bytes, 10 by 10 pixels, whose first chunk (a tEXt) claims the length given.</summary>
        private string PngWithChunkLength(uint length)
        {
            byte[] d = new byte[40];
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(d, 0);
            d[8] = (byte)(length >> 24);
            d[9] = (byte)(length >> 16);
            d[10] = (byte)(length >> 8);
            d[11] = (byte)length;
            Encoding.ASCII.GetBytes("tEXt").CopyTo(d, 12);
            d[19] = 10;
            d[23] = 10;
            string path = Path.Combine(_folder, "chunk-" + length.ToString("X8") + ".png");
            File.WriteAllBytes(path, d);
            return path;
        }

        [Theory]
        [InlineData(0x10000u)]
        [InlineData(0x7FFFFFEBu)]
        [InlineData(0x7FFFFFECu)]
        [InlineData(0x7FFFFFF3u)]
        [InlineData(0x7FFFFFF4u)]
        [InlineData(0x7FFFFFF5u)]
        [InlineData(0x7FFFFFFFu)]
        [InlineData(0x80000000u)]
        [InlineData(0xFFFFFFFFu)]
        public void APngChunkWhoseLengthRunsPastTheEndOfTheFile_IsStoppedAt_NotThrownOn(uint length)
        {
            string path = PngWithChunkLength(length);

            bool read = CadImageFile.TryRead(path, out int width, out int height, out _, out _);

            // The size is the header's, as for any chunk that runs past the end; the chunk is not walked.
            Assert.True(read);
            Assert.Equal(10, width);
            Assert.Equal(10, height);
            Assert.False(CadImageFile.IsBitonal(path));
        }

        [Fact]
        public void TheLockOfAUserWithANonAsciiName_RoundTripsThroughTheFile_AndIsMine()
        {
            const string user = "Th\u1EAFng";
            string dst = Path.Combine(_folder, "Tower.dst");
            File.WriteAllBytes(CadSheetSetLock.PathOf(dst), CadSheetSetLock.Bytes(user, "PC-1"));

            CadSheetSetLock held = CadSheetSetLock.Read(dst);

            Assert.Equal(user, held.UserName);
            Assert.True(held.IsOf(user, "PC-1"));
            Assert.False(held.IsOf("Other", "PC-1"));
            Assert.False(held.IsOf(user, "PC-2"));
        }

        [Fact]
        public void ALockWrittenByAnOlderVersionInAscii_StillCountsAsThatUsersOwn()
        {
            const string user = "Th\u1EAFng";
            string dst = Path.Combine(_folder, "Old.dst");
            File.WriteAllBytes(
                CadSheetSetLock.PathOf(dst),
                Encoding.ASCII.GetBytes("[UserInfo]\r\r\nUserName=Th?ng\r\r\nMachine=PC-1\r\r\n\r\n")
            );

            CadSheetSetLock held = CadSheetSetLock.Read(dst);

            Assert.Equal("Th?ng", held.UserName);
            Assert.True(held.IsOf(user, "PC-1"));
            Assert.False(held.IsOf("Tha?g", "PC-1"));
        }

        [Fact]
        public void AnAsciiNameIsWrittenAsBefore_ByteForByte()
        {
            byte[] bytes = CadSheetSetLock.Bytes("InuYasha", "INUYASHA-MEV");

            Assert.Equal(58, bytes.Length);
            Assert.Equal(
                "[UserInfo]\r\r\nUserName=InuYasha\r\r\nMachine=INUYASHA-MEV\r\r\n\r\n",
                Encoding.ASCII.GetString(bytes)
            );
        }

        private CadSheetSetLock LockOfBytes(string name, byte[] bytes)
        {
            string dst = Path.Combine(_folder, name + ".dst");
            File.WriteAllBytes(CadSheetSetLock.PathOf(dst), bytes);
            return CadSheetSetLock.Read(dst);
        }

        [Fact]
        public void ALockFileWithAUtf8MarkAndABadByteAfterIt_IsReadWithTheBadByteReplaced_NotThrownOn()
        {
            var bytes = new System.Collections.Generic.List<byte> { 0xEF, 0xBB, 0xBF };
            bytes.AddRange(Encoding.ASCII.GetBytes("[UserInfo]\r\r\nUserName=A"));
            bytes.Add(0xFF);
            bytes.AddRange(Encoding.ASCII.GetBytes("\r\r\nMachine=PC\r\r\n"));

            CadSheetSetLock held = LockOfBytes("badbyte", bytes.ToArray());

            Assert.NotNull(held);
            Assert.StartsWith("A", held.UserName, StringComparison.Ordinal);
            Assert.Equal("PC", held.Machine);
            Assert.False(held.IsOf("A", "PC"));
        }

        [Fact]
        public void AnotherUsersLockOnTheSameMachine_WhoseNameDiffersOnlyInLettersOutsideAscii_IsNotMine()
        {
            // Written by this version: the name is whole, so "Thứng" is not "Thắng".
            CadSheetSetLock whole = LockOfBytes("whole", CadSheetSetLock.Bytes("Thứng", "PC-1"));
            Assert.Equal("Thứng", whole.UserName);
            Assert.False(whole.IsOf("Thắng", "PC-1"));

            // A file that is not all ASCII does not get the "?" match, even where the name has a "?" in it.
            CadSheetSetLock mixed = LockOfBytes(
                "mixed",
                new UTF8Encoding(false).GetBytes("[UserInfo]\r\r\nUserName=Th?ng\r\r\nMachine=PC-é\r\r\n\r\n")
            );
            Assert.False(mixed.IsOf("Thắng", "PC-é"));
            Assert.True(mixed.IsOf("Th?ng", "PC-é"));
        }

        [Fact]
        public void TheQuestionMarkMatch_NeedsAnAsciiFile_AFileNameWithAQuestionMark_AndIsNotMadeForTheMachine()
        {
            CadSheetSetLock plain = LockOfBytes(
                "plain",
                Encoding.ASCII.GetBytes("[UserInfo]\r\r\nUserName=Thung\r\r\nMachine=PC-?\r\r\n\r\n")
            );

            // No "?" in the name: it is not a lossy name, so it is nobody's but "Thung".
            Assert.False(plain.IsOf("Thắng", "PC-?"));
            Assert.True(plain.IsOf("Thung", "PC-?"));

            // The machine is compared whole: "PC-?" is not "PC-é".
            CadSheetSetLock old = LockOfBytes(
                "oldmachine",
                Encoding.ASCII.GetBytes("[UserInfo]\r\r\nUserName=Th?ng\r\r\nMachine=PC-?\r\r\n\r\n")
            );
            Assert.False(old.IsOf("Thắng", "PC-é"));
            Assert.True(old.IsOf("Thắng", "PC-?"));
        }

        [Fact]
        public void TheNamesAreComparedInNormalizationFormC_SoADecomposedLetterIsTheComposedOne()
        {
            // a, breve, acute is the decomposed form of U+1EAF, as a lock written in the Vietnamese ANSI page can store it.
            CadSheetSetLock held = LockOfBytes("decomposed", CadSheetSetLock.Bytes("Thắng", "PC-1"));

            Assert.True(held.IsOf("Thắng", "PC-1"));
            Assert.True(held.IsOf("Thắng", "PC-1"));
            Assert.False(held.IsOf("Thang", "PC-1"));
        }

        [Theory]
        [InlineData("\\\\serverA\\share\\dir\\x.dwg", "\\\\serverA\\share\\dir", ".\\x.dwg")]
        [InlineData("\\\\serverA\\share\\other\\x.dwg", "\\\\serverA\\share\\dir", "..\\other\\x.dwg")]
        [InlineData("\\\\serverB\\share\\x.dwg", "\\\\serverA\\share\\dir", "\\\\serverB\\share\\x.dwg")]
        [InlineData("\\\\serverA\\shareB\\x.dwg", "\\\\serverA\\share\\dir", "\\\\serverA\\shareB\\x.dwg")]
        [InlineData("\\\\SERVERA\\SHARE\\x.dwg", "\\\\serverA\\share\\dir", "..\\x.dwg")]
        [InlineData("\\\\serverA\\share\\x.dwg", "D:\\Plans", "\\\\serverA\\share\\x.dwg")]
        [InlineData("D:\\Plans\\x.dwg", "\\\\serverA\\share\\dir", "D:\\Plans\\x.dwg")]
        [InlineData("D:\\Plans\\x.dwg", "d:\\Plans", ".\\x.dwg")]
        public void ARelativePathIsOnlyWrittenWithinTheSameRoot_ServerAndShare_OrDrive(
            string file,
            string folder,
            string expected
        ) => Assert.Equal(expected, CadXrefManager.PathFor(file, CadPathType.Relative, folder));
    }
}
