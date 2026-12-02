using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A layer added that an INSERT of an external reference was already on: the reference's entities on layer 0 take its look (Plan L + E, P10).</summary>
    public class XrefNewLayerTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "xrefnewlayer-" + Guid.NewGuid().ToString("N")
        );

        public XrefNewLayerTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        /// <summary>host.dxf holds an INSERT of grid.dxf, a line on layer 0, placed on layer NEWL, which the host has no record of.</summary>
        private string Host()
        {
            DxfDatabase grid = CadTemplate.CreateMetric();
            grid.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)));
            grid.Save(Path.Combine(_folder, "grid.dxf"));
            DxfDatabase host = CadTemplate.CreateMetric();
            host.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), host.AttachXref(".\\grid.dxf", "grid"))
            );

            // The INSERT is put on NEWL in the text: a layer set through the API is given a record, and the file has none.
            string text = host.ToText();
            int insert = text.IndexOf("  0\nINSERT\n", StringComparison.Ordinal);
            int layer = text.IndexOf("  8\n0\n", insert, StringComparison.Ordinal);
            string path = Path.Combine(_folder, "host.dxf");
            File.WriteAllText(path, text.Substring(0, layer) + "  8\nNEWL\n" + text.Substring(layer + 6));
            return path;
        }

        private static CadEditResult AddLayer(CadDocument document) =>
            document.ApplyEdit(
                "LAYER",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layer", null, "NEWL")
                    {
                        AddsLayer = true,
                    },
                },
                s => s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "NEWL", ColorIndex = 1 })
            );

        [Fact]
        public void ALayerAddedThatAnXrefInsertIsOn_DrawsThePartsOfTheReferenceOnLayerZeroAsTheLayerSays_LikeARegen()
        {
            string path = Host();
            CadDocument patched = CadDocument.Open(path);
            CadDocument whole = CadDocument.Open(path);
            Assert.False(patched.Database.LayerTable.Has("NEWL"));
            DisplayItem2 before = Assert.Single(patched.GetDisplay(patched.ModelSpace).Items);
            Assert.NotEqual(0xFF0000, before.Style.Rgb);

            Assert.True(AddLayer(patched).Succeeded);
            Assert.True(AddLayer(whole).Succeeded);
            whole.Regen();

            DisplayItem2 expected = Assert.Single(whole.GetDisplay(whole.ModelSpace).Items);
            DisplayItem2 got = Assert.Single(patched.GetDisplay(patched.ModelSpace).Items);
            Assert.True(
                expected.Style.Rgb == 0xFF0000,
                "regen: layer "
                    + expected.Layer
                    + " rgb "
                    + expected.Style.Rgb
                    + " patched: layer "
                    + got.Layer
                    + " rgb "
                    + got.Style.Rgb
                    + " before: "
                    + before.Layer
            );
            Assert.Equal(expected.Style.Rgb, got.Style.Rgb);
            Assert.Equal(expected.Layer, got.Layer);
        }
    }
}
