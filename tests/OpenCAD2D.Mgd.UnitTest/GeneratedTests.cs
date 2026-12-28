using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        [Theory]
        [InlineData("TopLeft", "Top left.")]
        [InlineData("R2010Dxf", "R2010 DXF.")]
        [InlineData("OK", "OK.")]
        [InlineData("NullObjectId", "Null object id.")]
        [InlineData("WindowWPolygon", "Window W polygon.")]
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
