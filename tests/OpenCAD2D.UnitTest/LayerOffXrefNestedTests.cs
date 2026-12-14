using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LAYOFF and LAYFRZ in a reference that places another: where the layer of the object picked has no record in the
    /// drawing the layer of the reference the object is in is turned off, not that of the reference picked; a reference
    /// nested whose drawing has nothing in model space does not stop the pick; and text in a reference placed mirrored is
    /// found where it is drawn.
    /// </summary>
    public class LayerOffXrefNestedTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "layoffnest-" + Guid.NewGuid().ToString("N")
        );

        public LayerOffXrefNestedTests()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "xref"));
            Directory.CreateDirectory(Path.Combine(_folder, "plans"));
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

        private static readonly GeoVector3 Up = GeoVector3.ZAxis;

        private string PathOf(string name) => Path.Combine(_folder, "xref", name + ".dxf");

        /// <summary>b.dxf: a line on WALL from (0, 0) to (1 000, 0).</summary>
        private void B()
        {
            DxfDatabase b = CadTemplate.CreateMetric();
            b.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            b.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "WALL" }
            );
            b.Save(PathOf("b"));
        }

        /// <summary>a.dxf: a circle on FURN at (500, 300), and the drawing named inner attached at (0, 1 000) on FURN.</summary>
        private string A(string inner = "b", string insertLayer = "FURN")
        {
            DxfDatabase a = CadTemplate.CreateMetric();
            a.LayerTable.Add(new DxfLayerTableRecord { Name = "FURN" });
            a.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(500, 300, 0), Up, 50) { Layer = "FURN" });
            a.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 1000, 0), a.AttachXref(inner + ".dxf", inner))
                {
                    Layer = insertLayer,
                }
            );
            string path = PathOf("a");
            a.Save(path);
            return path;
        }

        /// <summary>A host with layers HOSTL and CUR, the file attached on HOSTL at the origin as given, CUR current.</summary>
        private CadDocument Host(string file, params object[] placing)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HOSTL" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "CUR" });
            string path = Path.Combine(_folder, "plans", "host.dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);
            Assert.True(CadLayerEditor.SetCurrent(document, "HOSTL").Succeeded);
            Run(
                Session(document),
                new object[] { "-XREF", "A", file, P(0, 0) }
                    .Concat(placing.Length == 0 ? new object[] { Enter, Enter, Enter } : placing)
                    .ToArray()
            );
            Assert.True(CadLayerEditor.SetCurrent(document, "CUR").Succeeded);
            return document;
        }

        /// <summary>Takes the record of a layer out of the drawing, as a file a program that keeps none wrote has none.</summary>
        private static void Forget(CadDocument document, string layer)
        {
            if (document.Database.LayerTable.Has(layer))
            {
                document.Database.LayerTable[layer].Erase();
            }
        }

        private static string Off(CadDocument document) =>
            string.Join(
                " ",
                document
                    .Database.LayerTable.Cast<DxfLayerTableRecord>()
                    .Where(l => l.IsOff || l.IsFrozen)
                    .Select(l => l.Name)
                    .OrderBy(n => n, StringComparer.Ordinal)
            );

        [Theory]
        [InlineData("LAYOFF")]
        [InlineData("LAYFRZ")]
        public void ALayerOfTheNestedReferenceTheDrawingHasNoRecordOf_FallsBackToTheLayerOfTheNestedReference(
            string command
        )
        {
            B();
            CadDocument document = Host(A());
            Forget(document, "b|WALL");
            CadCommandSession session = Session(document);

            Run(session, command, P(500, 1000));

            Assert.Equal("a|FURN", Off(document));
            Assert.Contains(
                "Layer \"b|WALL\" is not in the drawing: the layer of the external reference is used.",
                session.History
            );
        }

        [Theory]
        [InlineData("LAYOFF")]
        [InlineData("LAYFRZ")]
        public void ANestedReferenceOnLayer0_FallsBackToTheLayerOfTheReferencePicked_NotToLayer0(string command)
        {
            B();
            CadDocument document = Host(A(insertLayer: "0"));
            Forget(document, "b|WALL");

            Run(Session(document), command, P(500, 1000));

            Assert.Equal("HOSTL", Off(document));
        }

        [Fact]
        public void WhereTheDrawingHasNoRecordOfTheNestedReferencesLayerEither_TheLayerOfTheReferencePickedIsUsed()
        {
            B();
            CadDocument document = Host(A());
            Forget(document, "b|WALL");
            Forget(document, "a|FURN");

            Run(Session(document), "LAYOFF", P(500, 1000));

            Assert.Equal("HOSTL", Off(document));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ANestedReferenceWithNothingInModelSpace_DoesNotStopThePicksAroundIt(bool paperSpaceOnly)
        {
            DxfDatabase empty = CadTemplate.CreateMetric();
            empty.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });

            if (paperSpaceOnly)
            {
                empty.PaperSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "WALL" }
                );
            }

            empty.Save(PathOf("b"));

            // a places the empty b before its circle, on a layer of its own, so that a box of b that is no box at all would be met
            // first and could not be told from a point's.
            DxfDatabase a = CadTemplate.CreateMetric();
            a.LayerTable.Add(new DxfLayerTableRecord { Name = "FURN" });
            a.LayerTable.Add(new DxfLayerTableRecord { Name = "REF" });
            a.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 1000, 0), a.AttachXref("b.dxf", "b")) { Layer = "REF" }
            );
            a.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(500, 300, 0), Up, 50) { Layer = "FURN" });
            a.Save(PathOf("a"));
            CadDocument document = Host(PathOf("a"));
            CadCommandSession session = Session(document);

            Run(session, "LAYOFF", P(550, 300));

            Assert.Equal("a|FURN", Off(document));
        }

        [Theory]
        [InlineData("1", 500, 300)]
        [InlineData("-1", -500, 300)]
        [InlineData("-1", -500.5, 300.5)]
        public void TextInAReference_IsPickedAtItsPointWhereItIsDrawn(string scale, double x, double y)
        {
            DxfDatabase grid = CadTemplate.CreateMetric();
            grid.LayerTable.Add(new DxfLayerTableRecord { Name = "TXT" });
            grid.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "ABCDEF",
                    Position = new GeoPoint3(500, 300, 0),
                    Height = 50,
                    Layer = "TXT",
                }
            );
            string file = PathOf("grid");
            grid.Save(file);
            CadDocument document = Host(file, scale, "1", Enter);
            CadCommandSession session = Session(document);

            Run(session, "LAYOFF", P(x, y));

            Assert.Equal("grid|TXT", Off(document));
        }
    }
}
