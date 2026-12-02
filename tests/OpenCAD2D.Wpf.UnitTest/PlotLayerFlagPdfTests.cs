using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The PDF a plot writes leaves out what a layer's Plot flag leaves out, as AutoCAD 2021's does (probed with accoreconsole):
    /// an INSERT on a layer whose Plot is off plots nothing of its block, whatever layers the block's entities are on.
    /// </summary>
    public class PlotLayerFlagPdfTests
    {
        /// <summary>A block of a line on layer 0, one on PL (red) and one on NP (green, Plot off), inserted on a layer; a cyan line on layer Other beside it.</summary>
        private static byte[] Plot(string insertedOn)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "PL", ColorIndex = 1 });
            database.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "NP",
                    ColorIndex = 3,
                    IsPlottable = false,
                }
            );
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Other", ColorIndex = 4 });
            var block = new DxfBlockTableRecord { Name = "B1", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)) { Layer = "0" });
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(50, 5, 0)) { Layer = "PL" });
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(50, 10, 0)) { Layer = "NP" });
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 100, 0), block) { Layer = insertedOn }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)) { Layer = "Other" }
            );
            CadDocument document = CadDocument.From(database, "plotflag.dxf");
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(-10, -10, 60, 130),
                FitToPaper = true,
                PlotWithPlotStyles = false,
            };

            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, document, document.ModelSpace, settings, DisplayBox.Empty);
                return memory.ToArray();
            }
        }

        /// <summary>The stroke colours, 0 to 255 each, of the page.</summary>
        private static List<(int R, int G, int B)> Strokes(byte[] pdf)
        {
            Encoding latin = Encoding.GetEncoding(28591);
            var colours = new List<(int, int, int)>();

            foreach (
                Match stream in Regex.Matches(
                    latin.GetString(pdf),
                    "stream\r?\n(.*?)endstream",
                    RegexOptions.Singleline
                )
            )
            {
                byte[] bytes = latin.GetBytes(stream.Groups[1].Value);

                if (bytes.Length < 3)
                {
                    continue;
                }

                try
                {
                    using (var from = new MemoryStream(bytes, 2, bytes.Length - 2))
                    using (var deflate = new DeflateStream(from, CompressionMode.Decompress))
                    using (var to = new MemoryStream())
                    {
                        deflate.CopyTo(to);

                        foreach (
                            Match m in Regex.Matches(
                                latin.GetString(to.ToArray()),
                                @"([0-9.]+) ([0-9.]+) ([0-9.]+) RG",
                                RegexOptions.CultureInvariant
                            )
                        )
                        {
                            colours.Add((C(m.Groups[1]), C(m.Groups[2]), C(m.Groups[3])));
                        }
                    }
                }
                catch (InvalidDataException) { }
            }

            return colours;
        }

        private static int C(Group g) =>
            (int)System.Math.Round(double.Parse(g.Value, CultureInfo.InvariantCulture) * 255.0);

        [Fact]
        public void An_insert_on_a_layer_whose_plot_is_off_has_nothing_of_its_block_in_the_pdf()
        {
            List<(int R, int G, int B)> strokes = Strokes(Plot("NP"));

            Assert.Contains((0, 255, 255), strokes);
            Assert.DoesNotContain((255, 0, 0), strokes);
            Assert.DoesNotContain((0, 255, 0), strokes);
        }

        [Fact]
        public void An_insert_on_a_plottable_layer_has_its_plottable_entities_in_the_pdf_and_not_the_one_on_a_layer_whose_plot_is_off()
        {
            List<(int R, int G, int B)> strokes = Strokes(Plot("PL"));

            Assert.Contains((0, 255, 255), strokes);
            Assert.Contains((255, 0, 0), strokes);
            Assert.DoesNotContain((0, 255, 0), strokes);
        }
    }
}
