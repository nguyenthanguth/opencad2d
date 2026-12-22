using System;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The letters of a TrueType text in the Encapsulated PostScript of PSOUT, whose base fonts hold Latin-1 alone.</summary>
    public sealed class PsOutLettersTests
    {
        private static string Eps(string words, string fontFile)
        {
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Face", FileName = fontFile });
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = words,
                    Height = 7.2,
                    TextStyleName = "Face",
                }
            );
            CadDocument document = CadDocument.From(database);
            CadVectorPicture picture = CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty);
            byte[] eps = CadEpsWriter.Write(picture, new DisplayBox(0.0, 0.0, 100.0, 20.0), 1.0, 100.0, 20.0, "one");
            return Encoding.ASCII.GetString(eps);
        }

        [Fact]
        public void TheDiameterSign_IsTheBaseFontsSlashedO()
        {
            string eps = Eps("%%c40", "arial.ttf");

            Assert.Contains("(\\33040) show", eps);
            Assert.Contains("/Helvetica-Latin1 /Helvetica L1\n", eps);
        }

        [Theory]
        [InlineData("M\u00E3 Vi\u1EC7t", "arial.ttf")]
        [InlineData("\u0111\u01B0\u1EDDng", "times.ttf")]
        public void AWordWithALetterBeyondLatin1_IsDrawnAsTheOutlinesOfItsFace(string words, string fontFile)
        {
            string eps = Eps(words, fontFile);

            Assert.DoesNotContain("\\077", eps);
            Assert.DoesNotContain("show grestore", eps);
            string[] lines = eps.Split('\n');
            int fill = Array.IndexOf(lines, "fill");
            Assert.True(fill > 0, eps);
            Assert.True(lines.Take(fill).Count(l => l.EndsWith(" c", StringComparison.Ordinal)) >= words.Length - 1);
        }

        [Theory]
        [InlineData(".VnTime", "M\u00B7", true)]
        [InlineData("VNI-Times", "Ma\u00F8", true)]
        [InlineData(".VnTime", "abc", false)]
        [InlineData("Arial", "M\u00E3", false)]
        public void ALetterBeyondAsciiOfATcvnOrVniFace_IsDrawnAsOutlines(string face, string words, bool outlines) =>
            Assert.Equal(outlines, CadEpsWriter.NeedsOutlines(words, face));

        [Fact]
        public void ALatin1Word_IsStillText()
        {
            Assert.Contains("(M\\343) show grestore", Eps("M\u00E3", "arial.ttf"));
        }
    }
}
