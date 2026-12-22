using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Binding and unloading an external reference of many records: the blocks, dimension styles, layers and linetypes of the
    /// reference are renamed or taken out together, one walk of the drawing for each table and not one for each record (a
    /// bind of a reference of 182 blocks and 14 dimension styles took 24 s, and an unload of one of 164 layers and 28
    /// linetypes from a drawing of 608 000 records 62 s).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class XrefBindUnloadSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "xrefbindunloadspeed-" + Guid.NewGuid().ToString("N")
        );

        public XrefBindUnloadSpeedTests(ITestOutputHelper output)
        {
            _output = output;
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

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        [Fact]
        [Trait("Category", "Timing")]
        public void UnloadingAReferenceOf150LayersAnd30Linetypes_ReadsTheDrawingOnce_NotOnceForEachRecord()
        {
            DxfDatabase grid = CadTemplate.CreateMetric();

            for (int k = 0; k < 30; k++)
            {
                var linetype = new DxfLinetypeTableRecord { Name = "T" + Number(k), NumDashes = 2 };
                linetype.SetDashLengthAt(0, 4);
                linetype.SetDashLengthAt(1, -2);
                grid.LinetypeTable.Add(linetype);
            }

            for (int k = 0; k < 150; k++)
            {
                grid.LayerTable.Add(
                    new DxfLayerTableRecord { Name = "L" + Number(k), LinetypeName = "T" + Number(k % 30) }
                );
            }

            string gridPath = Path.Combine(_folder, "xref", "grid.dxf");
            grid.Save(gridPath);

            DxfDatabase plan = CadTemplate.CreateMetric();
            plan.Visretain = false;
            var random = new Random(7);

            for (int i = 0; i < 200000; i++)
            {
                double x = random.NextDouble() * 100000;
                plan.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, i, 0), new GeoPoint3(x + 50, i + 10, 0)) { Layer = "0" }
                );
            }

            // One of the layers of grid has a line of the drawing on it.
            plan.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 1, 0)) { Layer = "ZZ_L5" }
            );
            string path = Path.Combine(_folder, "plans", "host.dxf");
            XrefUnloadRecordsTests.SaveNaming(plan, path, "ZZ_L5", "grid|L5");
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", gridPath, P(0, 0), Enter, Enter, Enter);
            Assert.True(document.Database.LayerTable.Has("grid|L149"));
            Assert.True(document.Database.LinetypeTable.Has("grid|T29"));

            var watch = Stopwatch.StartNew();
            Run(session, "-XREF", "U", "grid");
            double ms = watch.Elapsed.TotalMilliseconds;

            _output.WriteLine(
                "-XREF Unload of 150 layers and 30 linetypes, in a drawing of 200 000 lines: "
                    + ms.ToString("0")
                    + " ms"
            );
            DxfDatabase database = document.Database;
            Assert.Equal(
                new[] { "grid|L5" },
                database.LayerTable.Where(layer => layer.IsDependent).Select(layer => layer.Name)
            );
            Assert.Equal(
                new[] { "grid|T5" },
                database.LinetypeTable.Where(linetype => linetype.IsDependent).Select(linetype => linetype.Name)
            );
            Assert.False(database.LayerTable["grid|L5"].IsResolved);
            Assert.True(ms < 2500, "the unload took " + ms.ToString("0") + " ms, the limit being 2500");

            Assert.True(document.Undo());
            Assert.True(document.Database.LayerTable["grid|L149"].IsResolved);
            Assert.True(document.Database.LinetypeTable["grid|T29"].IsResolved);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void BindingAReferenceOf150BlocksAnd20DimensionStyles_RenamesEachTableInOneWalk_NotOneForEachRecord()
        {
            DxfDatabase grid = CadTemplate.CreateMetric();
            DxfBlockTableRecord previous = null;

            for (int k = 0; k < 150; k++)
            {
                grid.LayerTable.Add(new DxfLayerTableRecord { Name = "L" + Number(k) });
                var block = new DxfBlockTableRecord { Name = "B" + Number(k) };
                grid.BlockTable.Add(block);
                block.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(k + 1, 5, 0)) { Layer = "L" + Number(k) }
                );

                if (previous != null)
                {
                    block.AppendEntity(new DxfBlockReference(new GeoPoint3(1, 1, 0), previous));
                }

                grid.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(k * 10, 0, 0), block));
                previous = block;
            }

            for (int k = 0; k < 20; k++)
            {
                grid.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "D" + Number(k) });
            }

            var random = new Random(7);

            for (int i = 0; i < 60000; i++)
            {
                double x = random.NextDouble() * 100000;
                grid.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, i, 0), new GeoPoint3(x + 50, i + 10, 0))
                    {
                        Layer = "L" + Number(i % 150),
                    }
                );
            }

            string gridPath = Path.Combine(_folder, "xref", "grid.dxf");
            grid.Save(gridPath);

            DxfDatabase plan = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, "plans", "host.dxf");
            plan.Save(path);
            CadDocument document = null;
            string attached = null;

            TimeSpan best = SpeedGuard.AssertWithin(
                3,
                () =>
                {
                    document = CadDocument.Open(path);
                    CadCommandSession session = Session(document);
                    Run(session, "-XREF", "A", gridPath, P(0, 0), Enter, Enter, Enter);
                    attached = document.Database.ToText();
                    Assert.True(document.Database.LayerTable.Has("grid|L149"));

                    return session;
                },
                session => Run(session, "-XREF", "B", "grid")
            );

            _output.WriteLine(
                "-XREF Bind of 150 blocks, 150 layers and 20 dimension styles, 60 000 lines: "
                    + best.TotalMilliseconds.ToString("0")
                    + " ms"
            );
            DxfDatabase database = document.Database;
            Assert.False(database.BlockTable["grid"].IsFromExternalReference);
            Assert.True(database.BlockTable.Has("grid$0$B149"));
            Assert.False(database.BlockTable.Has("B149"));
            Assert.Equal("grid$0$B148", database.BlockTable["grid$0$B149"].OfType<DxfBlockReference>().Single().Name);
            Assert.True(database.DimStyleTable.Has("grid$0$D19"));
            Assert.True(database.LayerTable.Has("grid$0$L149"));
            Assert.Equal(
                Enumerable.Range(0, 150).Select(k => "grid$0$B" + Number(k)),
                database.BlockTable["grid"].OfType<DxfBlockReference>().Select(insert => insert.Name)
            );

            Assert.True(document.Undo());
            Assert.Equal(attached, document.Database.ToText());
        }
    }
}
