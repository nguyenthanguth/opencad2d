using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// Sources made to have a "using" taken out that something needs, or left with a warning that says what is not so, against
    /// the libraries of <see cref="MissingUsingTests"/>.
    /// </summary>
    [Trait("Category", "Slow")]
    public class UsingAttackTests : IClassFixture<MissingUsingTests.Libraries>
    {
        private const string Plain = "using Autodesk.AutoCAD.Gadgets;\n";
        private const string Static = "using static Autodesk.AutoCAD.Gadgets.Tools;\n";

        private readonly MissingUsingTests.Libraries _libraries;

        public UsingAttackTests(MissingUsingTests.Libraries libraries) => _libraries = libraries;

        // The verdict on the first directive of the first file that names what the library lacks.
        private MissingUsing Judge(params string[] texts)
        {
            List<SourceFile> files = texts
                .Select((t, i) => SourceFile.Read($"{i}.cs", CodeRewriter.CSharp(t).Text, 0))
                .ToList();
            var check = new MissingUsings(
                LibraryNames.Read(new[] { _libraries.Ours }),
                LibraryNames.Read(new[] { _libraries.Acad }),
                files
            );
            foreach (UsingDirective directive in files[0].Usings)
            {
                var scope = directive.Global ? files : new List<SourceFile> { files[0] };
                if (check.Judge(directive, files[0], scope) is MissingUsing judged)
                {
                    return judged;
                }
            }

            return null;
        }

        [Theory]
        [InlineData("class C { Gadget g; }")]
        [InlineData("[Gadget] class C { }")]
        [InlineData("[GadgetAttribute] class C { }")]
        [InlineData("class C { void F(int i) { i.Spin(); } }")]
        [InlineData("class C { void F(object i) { i?.Spin(); } }")]
        [InlineData("class C { void F(int i) { i./* a */Spin(); } }")]
        [InlineData("class C { void F(int i) { Spinning.Spin(i); } }")]
        [InlineData("class C { void F(object i) { System.Action a = i.Spin; } }")]
        [InlineData("/// <summary>A <see cref=\"Gadget\"/>.</summary>\nclass C { }")]
        [InlineData("/** <see cref=\"Gadget\"/> */\nclass C { }")]
        [InlineData("/// <see cref=\"Spinning.Spin\"/>\nclass C { }")]
        [InlineData("/// <see cref=\"System.Collections.Generic.List{Gadget}\"/>\nclass C { }")]
        [InlineData("class C { string s = nameof(Gadget); }")]
        [InlineData("[System.Obsolete(nameof(Gadget))] class C { }")]
        [InlineData("class C { string s = $\"{nameof(Gadget)}\"; }")]
        [InlineData("class C { string s = $\"{typeof(Gadget)}\"; }")]
        [InlineData("class C { string s = $@\"{{x}} {new Gadget()}\"; }")]
        [InlineData("class C { string s = $$\"\"\"{ {{new Gadget()}} }\"\"\"; }")]
        [InlineData("class C {\n#if NEVER\n Gadget g;\n#endif\n}")]
        [InlineData("class C { Widget<int> w; }")]
        [InlineData("class C { object o = Knob.Left; }")]
        [InlineData("class C { Turned t; }")]
        [InlineData("class C { void F() { var g = Make(); g.Spin(); } object Make() => 1; }")]
        [InlineData("class C { @Gadget g; }")]
        [InlineData("class C { object o = (Gadget)null; }")]
        // A tool type of the same name that the file does not see is not what the file means.
        [InlineData("class C { Gadget g; }", "namespace Other { class Gadget { } }")]
        [InlineData("class C { Gadget g; }", "class Other { public class Gadget { } }")]
        [InlineData("class C { Gadget g; }", "namespace A.B { class Gadget { } }")]
        public void What_uses_it_keeps_the_line(string body, string other = "")
        {
            MissingUsing judged = Judge(Plain + body + "\n", other);
            Assert.Equal(UsingVerdict.Used, judged.Verdict);
        }

        [Theory]
        [InlineData("class C { string s = $\"{1:Gadget}\"; }")]
        [InlineData("class C { string s = \"Gadget\"; char c = 'G'; }")]
        [InlineData("class C { } // Gadget")]
        [InlineData("/// <see cref=\"T:Autodesk.AutoCAD.Gadgets.Gadget\"/> Gadget\nclass C { }")]
        [InlineData("class C {\n#region Gadget\n#pragma warning disable Gadget\n#endregion\n}")]
        [InlineData("class C { void F(dynamic d) { d.Turn(); } }")]
        [InlineData("partial class C { void F() { G(); } }", "partial class C { Gadget g; }")]
        [InlineData("class Gadget { } class C { Gadget g; }")]
        [InlineData("namespace N.M { class C { Gadget g; } }", "namespace N { class Gadget { } }")]
        [InlineData("namespace N; class C { Gadget g; }", "namespace N; class Gadget { }")]
        [InlineData("using Other;\nclass C { Gadget g; }", "namespace Other { class Gadget { } }")]
        [InlineData("namespace N { namespace M { class C { Gadget g; } } }", "namespace N.M { class Gadget { } }")]
        [InlineData("class Outer { class Gadget { } Gadget g; }")]
        [InlineData("using Gadget = System.Text.StringBuilder;\nclass C { Gadget g; }")]
        public void What_does_not_use_it_lets_the_line_go(string body, string other = "")
        {
            Assert.Equal(UsingVerdict.Unused, Judge(Plain + body + "\n", other).Verdict);
        }

        [Theory]
        [InlineData("#region Usings\n" + Plain + "#endregion\nclass C { }\n")]
        [InlineData("#if NEVER\n" + Plain + "#endif\nclass C { }\n")]
        [InlineData("#nullable enable\n" + Plain + "class C { }\n")]
        [InlineData("/// <summary><see cref=\"int\"/></summary>\n" + Plain + "class C { }\n")]
        public void A_line_among_directives_is_read(string text)
        {
            Assert.Equal(UsingVerdict.Unused, Judge(text).Verdict);
        }

        [Theory]
        [InlineData(Static + "class C { void F() { Sharpen(); } }", true)]
        [InlineData(Static + "class C { Edge e; }", true)]
        [InlineData(Static + "/// <see cref=\"Sharpen\"/>\nclass C { }", true)]
        [InlineData(Static + "class C { }", false)]
        [InlineData("using G = Autodesk.AutoCAD.Gadgets;\n/// <see cref=\"G.Gadget\"/>\nclass C { }", true)]
        [InlineData("using G = Autodesk.AutoCAD.Gadgets;\nclass C { G::Gadget g; }", true)]
        [InlineData("using G = Autodesk.AutoCAD.Gadgets;\nusing H = G.Gadget;\nclass C { H h; }", true)]
        public void A_using_static_and_an_alias_are_judged_by_all_they_bring(string text, bool used)
        {
            Assert.Equal(used ? UsingVerdict.Used : UsingVerdict.Unused, Judge(text + "\n").Verdict);
        }

        [Theory]
        [InlineData("class C { G.Gadget g; }")]
        [InlineData("using H = G.Gadget;\nclass C { }")]
        [InlineData("/// <see cref=\"G.Gadget\"/>\nclass C { }")]
        public void A_global_alias_is_used_from_another_file(string other)
        {
            MissingUsing judged = Judge("global using G = Autodesk.AutoCAD.Gadgets;\n", other + "\n");
            Assert.Equal(UsingVerdict.Used, judged.Verdict);
        }

        [Fact]
        public void A_prefix_named_in_a_comment_of_xaml_does_not_keep_its_namespace()
        {
            var check = new MissingUsings(
                LibraryNames.Read(new[] { _libraries.Ours }),
                LibraryNames.Read(new[] { _libraries.Acad }),
                Enumerable.Empty<SourceFile>()
            );
            var found = new List<MissingUsing>();
            string text = check.Xaml(
                "<Window xmlns:a=\"clr-namespace:OpenCAD2D.Gadgets\">\n  <!-- <a:Gadget />\n  -->\n</Window>\n",
                "V.xaml",
                found
            );

            Assert.Equal("<Window>\n  <!-- <a:Gadget />\n  -->\n</Window>\n", text);
            Assert.Equal(UsingVerdict.Unused, Assert.Single(found).Verdict);
        }

        [Fact]
        public void A_using_item_of_a_file_beside_the_tool_is_taken_out_in_the_copy()
        {
            using var folder = new TempFolder();
            folder.Write(
                "build/usings.props",
                "<Project><ItemGroup><Using Include=\"Autodesk.AutoCAD.Gadgets\" /></ItemGroup></Project>\n"
            );
            folder.Write(
                "tool/Tool.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <Import Project=\"..\\build\\usings.props\" />\n  <ItemGroup><Reference Include=\"acdbmgd\"><HintPath>"
                    + _libraries.Acad
                    + "</HintPath></Reference></ItemGroup>\n</Project>\n"
            );
            folder.Write("tool/C.cs", "public class C { }\n");

            ConversionReport report = ToolConverter.Convert(
                new ConversionOptions
                {
                    Input = folder.Input,
                    Output = folder.Output,
                    Build = false,
                    OpenCAD2DFolder = Path.GetDirectoryName(_libraries.Ours),
                }
            );

            Assert.Null(report.Refusal);
            string copied = Directory
                .EnumerateFiles(folder.Output, "usings.props", SearchOption.AllDirectories)
                .Select(File.ReadAllText)
                .Single();
            Assert.Contains("<!-- Taken out", copied);
        }
    }
}
