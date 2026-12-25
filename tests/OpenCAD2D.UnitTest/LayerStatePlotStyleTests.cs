using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The plot style of a layer in a layer state of a drawing plotted by named styles. AutoCAD 2021 writes the style's handle
    /// in group 390 and no name in group 1: a state of the layer WALL with the style Heavy reads 390 FF01.
    /// </summary>
    public class LayerStatePlotStyleTests
    {
        private const string HeavyHandle = "FF01";

        private static CadDocument Named()
        {
            var raw = new DxfDatabase("AC1027");
            raw.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            raw.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            string text = raw.ToText().Replace("\r\n", "\n");
            string dictionary = raw.PlotStyleNameDictionary.Handle;
            string normal = "  3\nNormal\n350\n" + raw.PlotStyleNameDictionary.GetAt("Normal").Handle + "\n";
            text = text.Replace(normal, normal + "  3\nHeavy\n350\n" + HeavyHandle + "\n");
            int end = text.LastIndexOf("  0\nENDSEC\n", StringComparison.Ordinal);
            text = text.Insert(
                end,
                "  0\nACDBPLACEHOLDER\n  5\nFF01\n102\n{ACAD_REACTORS\n330\n"
                    + dictionary
                    + "\n102\n}\n330\n"
                    + dictionary
                    + "\n"
            );
            return CadDocument.From(DxfDatabase.Parse(text), "named.dxf");
        }

        // A state of the layer WALL saved, then its plot style given by handle alone, as AutoCAD 2021 writes it.
        private static CadDocument WithTheStateOfAutoCad()
        {
            CadDocument document = Named();
            CadCommandSession session = Session(document);
            document.Database.LayerTable["WALL"].PlotStyleName = "Heavy";
            Run(session, "-LAYER", "stAte", "Save", "S1", Enter, Enter, Enter);
            document.Database.LayerTable["WALL"].PlotStyleName = "Normal";
            DxfXrecord record = CadLayerStates.Find(document.Database, "S1");
            record.Data = record
                .Data.Select(g => g.TypeCode == 1 && g.Value == "Heavy" ? new DxfTypedValue(390, HeavyHandle) : g)
                .ToList();
            return document;
        }

        [Fact]
        public void AStateThatPointsAtTheStyle_RestoresIt()
        {
            CadDocument document = WithTheStateOfAutoCad();

            Run(Session(document), "-LAYER", "stAte", "Restore", "S1", Enter, Enter);

            Assert.Equal("Heavy", document.Database.LayerTable["WALL"].PlotStyleName);
        }

        [Fact]
        public void AStateThatPointsAtTheStyle_IsExportedByItsName()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-las-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "s1.las");

                Run(Session(WithTheStateOfAutoCad()), "-LAYER", "stAte", "EXport", "S1", file, Enter, Enter);

                Assert.Contains("  2\r\nHeavy\r\n", File.ReadAllText(file));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
