using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.Converter
{
    public class CodeRewriterTests
    {
        private static string Rewrite(string code) => CodeRewriter.CSharp(code).Text;

        [Theory]
        [InlineData("using Autodesk.AutoCAD.DatabaseServices;", "using OpenCAD2D.DatabaseServices;")]
        [InlineData(
            "using Autodesk.AutoCAD.Runtime;\nusing Autodesk.Windows;",
            "using OpenCAD2D.Runtime;\nusing OpenCAD2D.UI;"
        )]
        [InlineData("using AcDb = Autodesk.AutoCAD.DatabaseServices;", "using AcDb = OpenCAD2D.DatabaseServices;")]
        [InlineData(
            "using static Autodesk.AutoCAD.ApplicationServices.Core.Application;",
            "using static OpenCAD2D.ApplicationServices.Core.Application;"
        )]
        [InlineData("using Autodesk.AutoCAD.Ribbon;", "using OpenCAD2D.Ribbon;")]
        [InlineData("global::Autodesk.AutoCAD.Geometry.Point3d p;", "global::OpenCAD2D.Geometry.Point3d p;")]
        [InlineData(
            "[assembly: Autodesk.AutoCAD.Runtime.CommandClass(typeof(A))]",
            "[assembly: OpenCAD2D.Runtime.CommandClass(typeof(A))]"
        )]
        [InlineData(
            "var n = nameof(Autodesk.AutoCAD.DatabaseServices.Line);",
            "var n = nameof(OpenCAD2D.DatabaseServices.Line);"
        )]
        [InlineData(
            "#if OLD\n  don't build: Autodesk.AutoCAD.Colors.Color c;\n#endif",
            "#if OLD\n  don't build: OpenCAD2D.Colors.Color c;\n#endif"
        )]
        [InlineData(
            "#region Autodesk.AutoCAD's own\nusing Autodesk.AutoCAD.Runtime;",
            "#region Autodesk.AutoCAD's own\nusing OpenCAD2D.Runtime;"
        )]
        [InlineData(
            "/// <see cref=\"Autodesk.AutoCAD.DatabaseServices.Line\"/>",
            "/// <see cref=\"OpenCAD2D.DatabaseServices.Line\"/>"
        )]
        [InlineData(
            "var s = $\"{typeof(Autodesk.AutoCAD.DatabaseServices.Line).Name}: {x:0.0}\";",
            "var s = $\"{typeof(OpenCAD2D.DatabaseServices.Line).Name}: {x:0.0}\";"
        )]
        [InlineData(
            "var c = '\"'; Autodesk.AutoCAD.Geometry.Point2d p;",
            "var c = '\"'; OpenCAD2D.Geometry.Point2d p;"
        )]
        [InlineData(
            "var s = @\"a\"\"b\"; Autodesk.AutoCAD.Geometry.Point2d p;",
            "var s = @\"a\"\"b\"; OpenCAD2D.Geometry.Point2d p;"
        )]
        [InlineData(
            "var s = \"\"\"\n a \" Autodesk.AutoCAD \n\"\"\"; Autodesk.AutoCAD.Geometry.Point2d p;",
            "var s = \"\"\"\n a \" Autodesk.AutoCAD \n\"\"\"; OpenCAD2D.Geometry.Point2d p;"
        )]
        // A quote written twice, and a backslash before the closing one: read as two strings they run on.
        [InlineData(
            "var s = @\"\"\"\\\"; Autodesk.AutoCAD.Geometry.Point2d p;",
            "var s = @\"\"\"\\\"; OpenCAD2D.Geometry.Point2d p;"
        )]
        public void Names_of_AutoCAD_in_code_become_ours(string code, string expected) =>
            Assert.Equal(expected, Rewrite(code));

        [Theory]
        [InlineData("// using Autodesk.AutoCAD.Runtime;")]
        [InlineData("/* Autodesk.AutoCAD.Runtime */")]
        [InlineData("using Autodesk.AutoCAD.Interop.Common;")]
        [InlineData("using Company.Autodesk.AutoCAD;")]
        [InlineData("var key = @\"Software\\Autodesk\\AutoCAD\";")]
        [InlineData("var s = $\"Autodesk.AutoCAD {1}\";")]
        [InlineData("var s = \"Needs Autodesk.AutoCAD 2021.\";")]
        public void Comments_prose_and_other_names_are_left(string code) => Assert.Equal(code, Rewrite(code));

        [Theory]
        [InlineData("Autodesk.AutoCAD.DatabaseServices.Line", "OpenCAD2D.DatabaseServices.Line")]
        [InlineData(
            "Autodesk.AutoCAD.DatabaseServices.Line, acdbmgd, Version=24.0.0.0",
            "OpenCAD2D.DatabaseServices.Line, OpenCAD2D.Mgd"
        )]
        [InlineData("Autodesk.AutoCAD.", "OpenCAD2D.")]
        public void A_string_that_is_a_name_of_AutoCAD_is_changed_and_told(string from, string to)
        {
            Rewritten result = CodeRewriter.CSharp($"Type.GetType(\"{from}\");");

            Assert.Equal($"Type.GetType(\"{to}\");", result.Text);
            Assert.Equal(CodeNoteKind.StringChanged, Assert.Single(result.Notes).Kind);
        }

        [Fact]
        public void A_name_split_over_lines_keeps_the_lines()
        {
            Assert.Equal("using OpenCAD2D\r\n\r\n.Runtime;", Rewrite("using Autodesk\r\n    .AutoCAD\r\n.Runtime;"));
        }

        [Fact]
        public void What_calls_AutoCAD_itself_is_told_with_its_line()
        {
            Rewritten result = CodeRewriter.CSharp(
                "[DllImport(\"acad.exe\")]\n[DllImport(\"accore.dll\")]\n[DllImport(\"user32.dll\")]\nMarshal.GetActiveObject(\"AutoCAD.Application.24\");\nusing Autodesk.AutoCAD.Interop;"
            );

            Assert.Equal(
                new[]
                {
                    (CodeNoteKind.Native, 1),
                    (CodeNoteKind.Native, 2),
                    (CodeNoteKind.Com, 4),
                    (CodeNoteKind.NameLeft, 5),
                },
                result.Notes.Select(n => (n.Kind, n.Line))
            );
        }

        [Fact]
        public void Xaml_namespaces_and_their_assemblies_are_changed()
        {
            string xaml =
                "<Window xmlns:r=\"clr-namespace:Autodesk.Windows;assembly=AdWindows\" xmlns:g=\"clr-namespace:Autodesk.AutoCAD.Geometry;assembly=acdbmgd\" Title=\"Autodesk.AutoCAD\"/>";

            Assert.Equal(
                "<Window xmlns:r=\"clr-namespace:OpenCAD2D.UI;assembly=OpenCAD2D.Mgd\" xmlns:g=\"clr-namespace:OpenCAD2D.Geometry;assembly=OpenCAD2D.Mgd\" Title=\"Autodesk.AutoCAD\"/>",
                CodeRewriter.Xaml(xaml).Text
            );
        }

        [Theory]
        [InlineData("utf-8", true)]
        [InlineData("utf-8", false)]
        [InlineData("utf-16", true)]
        [InlineData("utf-16 big endian", true)]
        [InlineData("code page", false)]
        public void A_file_keeps_its_encoding_mark_and_line_endings(string name, bool mark)
        {
            using var folder = new TempFolder();
            const string Text = "using Autodesk.AutoCAD.Runtime;\r\n// Chiều dài\r\n";
            byte[] Bytes(string text)
            {
                if (name == "code page")
                {
                    // Bytes above 127 that are not UTF-8, as Windows-1258 writes them.
                    return text.Replace("Chiều dài", "Chi\u00ea\u00ecu da\u00ccn").Select(c => (byte)c).ToArray();
                }

                Encoding encoding =
                    name == "utf-16" ? Encoding.Unicode
                    : name == "utf-16 big endian" ? Encoding.BigEndianUnicode
                    : new UTF8Encoding(mark);
                return (mark ? encoding.GetPreamble() : System.Array.Empty<byte>())
                    .Concat(encoding.GetBytes(text))
                    .ToArray();
            }

            string path = folder.Write("a.cs", Bytes(Text));
            SourceText source = SourceText.Read(path);
            source.Write(path, CodeRewriter.CSharp(source.Text).Text);

            Assert.Equal(Bytes(Text.Replace("Autodesk.AutoCAD", "OpenCAD2D")), System.IO.File.ReadAllBytes(path));
        }
    }
}
