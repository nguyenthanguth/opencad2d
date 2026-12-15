using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>-PURGE LAyers</c> erases the layers together (one reading of the drawing for them all), and what it gave one by one
    /// it still gives: three unused layers are purged in one undo step, which U brings back whole and REDO purges again; two
    /// layers a file holds whose names differ only in case (<c>aa</c> and <c>AA</c>, which AutoCAD's own files may hold) are
    /// both purged.
    /// </summary>
    public class PurgeLayersTogetherTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "purgelayers-" + Guid.NewGuid().ToString("N")
        );

        public PurgeLayersTogetherTests()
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

        private static string Names(CadDocument document) =>
            string.Join(
                " ",
                document
                    .Database.LayerTable.Cast<DxfLayerTableRecord>()
                    .Select(l => l.Name)
                    .Where(n => n != "0")
                    .OrderBy(n => n, StringComparer.Ordinal)
            );

        private CadDocument Open(DxfDatabase database)
        {
            string path = Path.Combine(_folder, "drawing.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        [Fact]
        public void ThreeUnusedLayersPurged_AreBroughtBackTogetherByU_AndPurgedAgainByRedo()
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            foreach (string name in new[] { "KEEP", "U1", "U2", "U3" })
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = name });
            }

            database.ModelSpace.AppendEntity(
                new DxfLine(
                    new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                    new GeometryHelper.Geometry.GeoPoint3(10, 0, 0)
                )
                {
                    Layer = "KEEP",
                }
            );
            CadDocument document = Open(database);

            Run(Session(document), "-PURGE", "LA", "U*", "N");
            Assert.Equal("KEEP", Names(document));

            Assert.True(document.Undo());
            Assert.Equal("KEEP U1 U2 U3", Names(document));

            Assert.True(document.Redo());
            Assert.Equal("KEEP", Names(document));
        }

        [Fact]
        public void TwoLayersWhoseNamesDifferOnlyInCase_AreBothPurged()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "aa" });
            string text = database.ToText();
            int at = text.IndexOf("  2\naa\n", StringComparison.Ordinal);
            int start = text.LastIndexOf("  0\nLAYER\n", at, StringComparison.Ordinal);
            int end = text.IndexOf("  0\n", at, StringComparison.Ordinal);
            string copy = text.Substring(start, end - start).Replace("  2\naa\n", "  2\nAA\n");
            int handle = copy.IndexOf("  5\n", StringComparison.Ordinal) + 4;
            copy = copy.Substring(0, handle) + "ABCD1" + copy.Substring(copy.IndexOf('\n', handle));
            string path = Path.Combine(_folder, "twins.dxf");
            File.WriteAllText(path, text.Insert(end, copy));
            CadDocument document = CadDocument.Open(path);
            Assert.Equal("AA aa", Names(document));

            Run(Session(document), "-PURGE", "LA", "*", "N");

            Assert.Equal("", Names(document));
        }
    }
}
