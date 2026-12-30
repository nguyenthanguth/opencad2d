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
                list.Write(path);

                byte[] written = File.ReadAllBytes(path);
                Assert.Equal(LispTextEncoding.AnsiWithEscapes().GetBytes(list.ToText()), written);
                Assert.Contains("\\U+56F3.dwg", Encoding.ASCII.GetString(written));
                Assert.DoesNotContain((byte)0, written);
                Assert.Equal("é 図.dwg", CadDsdFile.Read(path).Sections[0].Get("Name"));
            });

        [Theory]
        [InlineData("Ø° 1")]
        [InlineData("Đường Ø12 ± 5 😀 한글 日本")]
        public void TheNamesOfAListWritten_AreReadBack(string name) => InFile(new byte[0], path =>
            {
                var list = new CadDsdFile();
                var section = new CadDsdSection("DWF6Version");
                section.Set("Ver", "1");
                section.Set("Name", name);
                list.Sections.Add(section);
                list.Write(path);

                Assert.Equal(name, CadDsdFile.Read(path).Sections[0].Get("Name"));
            });

        // A list an older version of the app saved, and one an editor marked, are read as before.
        [Theory]
        [InlineData("utf-16")]
        [InlineData("utf-16BE")]
        [InlineData("utf-8 with a mark")]
        [InlineData("utf-8")]
        public void AListOfAnEarlierForm_IsRead(string form)
        {
            Encoding encoding =
                form == "utf-16" ? Encoding.Unicode
                : form == "utf-16BE" ? Encoding.BigEndianUnicode
                : new UTF8Encoding(form == "utf-8 with a mark");
            byte[] bytes = encoding
                .GetPreamble()
                .Concat(encoding.GetBytes("[DWF6Version]\r\nVer=1\r\nName=Mặt bằng 図\r\n"))
                .ToArray();
            InFile(bytes, path => Assert.Equal("Mặt bằng 図", CadDsdFile.Read(path).Sections[0].Get("Name")));
        }

        [Fact]
        public void APasswordAListSaid_IsNotSavedAgain() =>
            InFile(Encoding.ASCII.GetBytes("[DWF6Version]\r\nVer=1\r\n[Target]\r\nType=6\r\nPWD=secret\r\n"), path =>
            {
                var list = new CadPublishList(null);
                list.Load(path, false);
                list.Save(path);

                Assert.DoesNotContain("secret", File.ReadAllText(path));
            });
    }
}
