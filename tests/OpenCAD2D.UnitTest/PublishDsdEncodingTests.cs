using System;
using System.IO;
using System.Linq;
using System.Text;
using OpenCAD2D.Lisp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A sheet list file is read, and written for a tool, in the form AutoCAD 2021 writes: the ANSI code page and <c>\U+XXXX</c>.</summary>
    public class PublishDsdEncodingTests
    {
        private static void InFile(byte[] bytes, Action<string> test)
        {
            string path = Path.Combine(Path.GetTempPath(), "dsd" + Guid.NewGuid().ToString("N") + ".dsd");
            File.WriteAllBytes(path, bytes);

            try
            {
                test(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void LettersAutoCADWritesAsEscapes_AreReadAsTheLetters() =>
            InFile(
                Encoding.ASCII.GetBytes(
                    "[DWF6Version]\r\nVer=1\r\n[DWF6Sheet:T\\U+1EA7ng 1]\r\nDWG=C:\\jobs\\b\\U+1EA3n v\\U+1EBD.dwg\r\n"
                        + "Layout=M\\U+1EB7t b\\U+1EB1ng \\U+56F3\r\nSetup=\r\n"
                ),
                path =>
                {
                    CadDsdFile read = CadDsdFile.Read(path);
                    CadDsdSection sheet = read.Sections[1];
                    Assert.Equal("DWF6Sheet:Tầng 1", sheet.Name);
                    Assert.Equal("C:\\jobs\\bản vẽ.dwg", sheet.Get("DWG"));
                    Assert.Equal("Mặt bằng 図", sheet.Get("Layout"));
                }
            );

        [Fact]
        public void AListIsWrittenInTheAnsiCodePage_LettersItLacksEscaped_AndReadBack() => InFile(new byte[0], path =>
            {
                var list = new CadDsdFile();
                var section = new CadDsdSection("DWF6Version");
                section.Set("Ver", "1");
                section.Set("Name", "é 図.dwg");
                list.Sections.Add(section);
                list.WriteAsAutoCad(path);

                byte[] written = File.ReadAllBytes(path);
                Assert.Equal(LispTextEncoding.AnsiWithEscapes().GetBytes(list.ToText()), written);
                Assert.Contains("\\U+56F3.dwg", Encoding.ASCII.GetString(written));
                Assert.DoesNotContain((byte)0, written);
                Assert.Equal("é 図.dwg", CadDsdFile.Read(path).Sections[0].Get("Name"));
            });
    }
}
