using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// PSOUT defines the outline of a letter once and places it wherever it stands, so that a drawing of many Vietnamese texts
    /// is not as large as all their outlines.
    /// </summary>
    public sealed class PsOutLetterDefinitionTests
    {
        private const string Words = "M\u00E3 Vi\u1EC7t";

        private static string Eps(int count, out CadVectorPicture picture)
        {
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Face", FileName = "arial.ttf" });

            for (int i = 0; i < count; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        TextString = Words,
                        Height = 5.0 + (i % 3),
                        Rotation = 0.3 * (i % 5),
                        Oblique = 0.2 * (i % 2),
                        WidthFactor = 0.8,
                        Position = new GeoPoint3(20.0 * i, 3.0 * i, 0.0),
                        TextStyleName = "Face",
                    }
                );
            }

            CadDocument document = CadDocument.From(database);
            picture = CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty);
            byte[] eps = CadEpsWriter.Write(picture, new DisplayBox(0.0, 0.0, 500.0, 100.0), 2.0, 1000.0, 200.0, "one");
            return Encoding.ASCII.GetString(eps);
        }

        [Fact]
        public void TwoHundredTexts_DefineEachLetterOnce_AndStaySmall()
        {
            string one = Eps(1, out _);
            string many = Eps(200, out _);

            // Some thirty bytes a letter placed, not its whole outline.
            Assert.True(many.Length < one.Length + (200 * 7 * 90), one.Length + " " + many.Length);
        }

        [Fact]
        public void EveryLetterStandsWhereItsOutlineStands()
        {
            string eps = Eps(6, out CadVectorPicture picture);
            var glyphs = Regex
                .Matches(eps, "^/(g[0-9]+)\\{\n(.*?)\\}bind def$", RegexOptions.Multiline | RegexOptions.Singleline)
                .Cast<Match>()
                .ToDictionary(m => m.Groups[1].Value, m => Points(m.Groups[2].Value), StringComparer.Ordinal);
            var placed = new List<double[]>();

            foreach (Match m in Regex.Matches(eps, "^\\[([^\\]]*)\\] /(g[0-9]+) load G$", RegexOptions.Multiline))
            {
                double[] matrix = m.Groups[1].Value.Split(' ').Select(Number).ToArray();
                placed.AddRange(
                    glyphs[m.Groups[2].Value]
                        .Select(p =>
                            new[]
                            {
                                (matrix[0] * p[0]) + (matrix[2] * p[1]) + matrix[4],
                                (matrix[1] * p[0]) + (matrix[3] * p[1]) + matrix[5],
                            }
                        )
                );
            }

            List<double[]> wanted = picture
                .Items.OfType<CadVectorText>()
                .SelectMany(text =>
                    CadTextOutlines.Contours(
                        new DisplayText2(
                            text.Text,
                            text.X,
                            text.Y,
                            text.Height,
                            text.Rotation,
                            text.WidthFactor,
                            text.Align,
                            0,
                            default,
                            null,
                            null,
                            text.Face,
                            text.Oblique
                        )
                    )
                )
                .SelectMany(ring =>
                    Enumerable.Range(0, ring.Length / 2).Select(i => new[] { ring[2 * i], ring[(2 * i) + 1] })
                )
                .ToList();

            Assert.Equal(wanted.Count, placed.Count);
            Assert.True(wanted.Count > 500);
            // The box of 500 by 100 units at 2 points a unit, centred in the 1000 by 200 points of the output.
            Assert.All(
                wanted.Zip(placed, (w, p) => Math.Max(Math.Abs((2.0 * w[0]) - p[0]), Math.Abs((2.0 * w[1]) - p[1]))),
                off => Assert.True(off < 0.002, off.ToString(CultureInfo.InvariantCulture))
            );
        }

        private static double Number(string word) => double.Parse(word, CultureInfo.InvariantCulture);

        private static List<double[]> Points(string body) =>
            Regex
                .Matches(body, "(-?[0-9.]+) (-?[0-9.]+) [ml]\\b")
                .Cast<Match>()
                .Select(m => new[] { Number(m.Groups[1].Value), Number(m.Groups[2].Value) })
                .ToList();
    }
}
