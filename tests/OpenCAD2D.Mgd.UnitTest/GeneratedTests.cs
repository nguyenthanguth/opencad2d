using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenCAD2D.MgdNames;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The C# made from the tables is in the repository as the generator makes it now.</summary>
    public sealed class GeneratedTests
    {
        internal static string Library
        {
            get
            {
                for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
                {
                    if (File.Exists(Path.Combine(folder.FullName, "OpenCAD2D.slnx")))
                    {
                        return Path.Combine(folder.FullName, "src", "OpenCAD2D.Mgd");
                    }
                }

                throw new InvalidOperationException(
                    "The folder of OpenCAD2D.slnx is not above " + AppContext.BaseDirectory + "."
                );
            }
        }

        [Fact]
        public void TheFilesOfGenerated_AreWhatTheTablesMakeNow()
        {
            SortedDictionary<string, string> made = Generator.Generate(Library);
            string folder = Path.Combine(Library, "Generated");
            List<string> there = Directory.Exists(folder)
                ? Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToList()
                : new List<string>();

            Assert.Equal(made.Keys.ToList(), there);
            foreach ((string name, string text) in made)
            {
                Assert.True(
                    text == File.ReadAllText(Path.Combine(folder, name)),
                    name + " is not what its table makes: run OpenCAD2D.MgdNames generate."
                );
            }
        }

        // What a name split into words can leave behind, and no person writes.
        private static readonly string[] Broken =
        {
            "M text",
            "D text",
            "X ref",
            "DW fx",
            "To64inch",
            "To32inch",
            "To16inch",
            "To8inch",
            "To4inch",
            "To2inch",
            "Internet internet",
            "needs A ",
            "Overrrides",
            "overrrides",
            "Dwf6e",
            "eplot",
            " opt for ",
            "Arg1",
            "Arg2",
            "Accept3d",
            "Solid6",
            "In visible",
            "Undefine shape",
            "auto CAD",
            "Cant ",
            "Dim Blk",
            "Txt ",
            "that the name stands for",
        };

        [Fact]
        public void EverySummaryOfAnEnum_ReadsAsASentence()
        {
            string[] summaries = Generator
                .Generate(Library)
                .Where(f => f.Key.EndsWith(".Enums.g.cs", StringComparison.Ordinal))
                .SelectMany(f => Regex.Matches(f.Value, @"<summary>(.*?)</summary>", RegexOptions.Singleline))
                .Select(m => Regex.Replace(m.Groups[1].Value, @"\s*///\s*|\s+", " ").Trim())
                .ToArray();

            Assert.True(summaries.Length > 3000);
            Assert.DoesNotContain(summaries, s => !s.EndsWith('.') || char.IsLower(s[0]));
            Assert.DoesNotContain(summaries, s => Regex.IsMatch(s, @"^[36] inch "));
            Assert.DoesNotContain(summaries, s => Broken.Any(b => s.Contains(b, StringComparison.Ordinal)));
        }

        [Theory]
        [InlineData("TopLeft", "Top left.")]
        [InlineData("R2010Dxf", "R2010 DXF.")]
        [InlineData("OK", "OK.")]
        [InlineData("NullObjectId", "Null object id.")]
        [InlineData("WindowWPolygon", "Window W polygon.")]
        [InlineData("XrefAttachOperation", "Xref attach operation.")]
        [InlineData("InternetInXref", "Internet in xref.")]
        public void AValueWithNoWordsOfItsOwn_HasItsNameAsASentence(string name, string sentence)
        {
            var table = Path.Combine(Path.GetTempPath(), "mgdnames-" + Guid.NewGuid().ToString("N"));
            string enums = Path.Combine(table, "Tables", "Enums");
            Directory.CreateDirectory(enums);
            try
            {
                File.WriteAllText(
                    Path.Combine(enums, "OpenCAD2D.Sample.tsv"),
                    "enum\tKind\tint\t-\tA kind.\nv\t" + name + "\t1\n"
                );

                string made = Generator.Generate(table)["OpenCAD2D.Sample.Enums.g.cs"];

                Assert.Contains("        /// <summary>" + sentence + "</summary>\n        " + name + " = 1,\n", made);
            }
            finally
            {
                Directory.Delete(table, true);
            }
        }
    }
}
