using System;
using System.Globalization;
using System.Reflection;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A path is only relative to a folder within one root, a drive or a server and share (FIX-1 R-B): the paths written for a
    /// data link's workbook, a sheet set's file reference and a drawing's link to its set keep what they gave within a root,
    /// and give the full path (or nothing) for a file on another drive, server or share.
    /// </summary>
    public sealed class PathRootTests
    {
        [Theory]
        [InlineData("D:\\Plans\\a", "D:\\Plans\\a\\parts.csv", "parts.csv")]
        [InlineData("D:\\Plans\\a", "D:\\Plans\\a\\x\\parts.csv", "x\\parts.csv")]
        [InlineData("D:\\Plans\\a", "D:\\Plans\\x\\parts.csv", "..\\x\\parts.csv")]
        [InlineData("D:\\Plans\\a\\", "D:\\parts.csv", "..\\..\\parts.csv")]
        [InlineData("D:\\Plans\\a", "E:\\Plans\\parts.csv", "E:\\Plans\\parts.csv")]
        [InlineData("\\\\srv\\sh\\a", "\\\\srv\\sh\\a\\parts.csv", "parts.csv")]
        [InlineData("\\\\srv\\sh\\a", "\\\\srv\\sh\\x\\parts.csv", "..\\x\\parts.csv")]
        [InlineData("\\\\srv\\sh\\a", "\\\\srvB\\sh\\parts.csv", "\\\\srvB\\sh\\parts.csv")]
        [InlineData("\\\\srv\\sh\\a", "\\\\srv\\shB\\parts.csv", "\\\\srv\\shB\\parts.csv")]
        [InlineData("\\\\srv\\sh\\a", "D:\\parts.csv", "D:\\parts.csv")]
        public void ADataLinksRelativePath_IsWrittenWithinOneRoot_AndIsTheFullPathOtherwise(
            string folder,
            string file,
            string expected
        ) => Assert.Equal(expected, CadDataLinks.RelativePath(folder, file));

        [Theory]
        [InlineData("D:\\Plans\\Sets\\a.dwg", "D:\\Plans", ".\\Sets\\a.dwg")]
        [InlineData("D:\\Plans\\a.dwg", "D:\\Plans\\Sets", "..\\a.dwg")]
        [InlineData("E:\\a.dwg", "D:\\Plans", null)]
        [InlineData("\\\\srv\\sh\\x\\a.dwg", "\\\\srv\\sh\\Sets", "..\\x\\a.dwg")]
        [InlineData("\\\\srv\\shB\\a.dwg", "\\\\srv\\sh\\Sets", null)]
        [InlineData("\\\\srvB\\sh\\a.dwg", "\\\\srv\\sh\\Sets", null)]
        public void AFileReferencesRelativeName_IsWrittenWithinOneRoot_AndIsNothingOtherwise(
            string path,
            string setFolder,
            string expected
        ) => Assert.Equal(expected, CadFileReference.FromPath(path, setFolder).RelativeFileName);

        private static string Moved(string drawingName, string setName, string here)
        {
            Type type = typeof(CadSheetSetHint);
            object hint = Activator.CreateInstance(
                type,
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new object[] { setName, drawingName, "Layout1", "1A", 1, 0, "2026/01/01 00:00:00.000" },
                CultureInfo.InvariantCulture
            );
            MethodInfo moved = typeof(CadSheetSetFields).GetMethod(
                "Moved",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            return (string)moved.Invoke(null, new[] { hint, here });
        }

        [Theory]
        [InlineData(
            "D:\\Plans\\Sheets\\a.dwg",
            "D:\\Plans\\Set\\s.dst",
            "E:\\Copy\\Sheets\\a.dwg",
            "E:\\Copy\\Set\\s.dst"
        )]
        [InlineData("D:\\Plans\\a.dwg", "D:\\Plans\\s.dst", "E:\\Copy\\Deep\\a.dwg", "E:\\Copy\\Deep\\s.dst")]
        [InlineData("D:\\Plans\\a.dwg", "E:\\Sets\\s.dst", "D:\\Moved\\a.dwg", null)]
        [InlineData(
            "\\\\srv\\sh\\Sheets\\a.dwg",
            "\\\\srv\\sh\\Set\\s.dst",
            "\\\\srv\\sh\\Copy\\Sheets\\a.dwg",
            "\\\\srv\\sh\\Copy\\Set\\s.dst"
        )]
        [InlineData("\\\\srv\\sh\\Sheets\\a.dwg", "\\\\srv\\shB\\Set\\s.dst", "\\\\srv\\sh\\Copy\\Sheets\\a.dwg", null)]
        [InlineData("\\\\srv\\sh\\Sheets\\a.dwg", "\\\\srvB\\sh\\Set\\s.dst", "\\\\srv\\sh\\Copy\\Sheets\\a.dwg", null)]
        public void ADrawingsLinkToItsSet_IsMovedWithTheDrawingWithinOneRoot_AndNotAcrossRoots(
            string drawingName,
            string setName,
            string here,
            string expected
        ) => Assert.Equal(expected, Moved(drawingName, setName, here));

        [Theory]
        [InlineData(null, "")]
        [InlineData("", "")]
        [InlineData("C:\\", "")]
        [InlineData("C:\\bad|dir\\a.dwg", "")]
        [InlineData("C:\\Plans\\Sheets\\a.dwg", "C:\\Plans\\Sheets")]
        [InlineData("sub\\a.dwg", "sub")]
        public void SafeDirectoryName_ReturnsFolderOrEmptyWithoutThrowing(string path, string expected) =>
            Assert.Equal(expected, CadPaths.SafeDirectoryName(path));

        [Fact]
        public void SafeDirectoryName_AndTryFullPath_HandleInvalidAndOverlongPaths()
        {
            string overlong = "C:\\" + new string('a', 300) + "\\file.dwg";

            Assert.Equal(string.Empty, CadPaths.SafeDirectoryName("   "));
            Assert.Equal(string.Empty, CadPaths.SafeDirectoryName(overlong));

            Assert.Null(CadPaths.TryFullPath(null));
            Assert.Null(CadPaths.TryFullPath(string.Empty));
            Assert.Null(CadPaths.TryFullPath("   "));
            Assert.Null(CadPaths.TryFullPath("C:\\bad|file.dxe"));
            Assert.Null(CadPaths.TryFullPath("C:\\bad:name.dxe"));
            Assert.Null(CadPaths.TryFullPath(overlong));
            Assert.Equal("C:\\Plans\\file.dxe", CadPaths.TryFullPath("C:\\Plans\\sub\\..\\file.dxe"));
        }
    }
}
