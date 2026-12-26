using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>REFCLOSE saves the order DRAWORDER put the working set in, where nothing else was changed.</summary>
    public sealed class RefEditDrawOrderTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "refedit-" + Guid.NewGuid().ToString("N"));

        public RefEditDrawOrderTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // A line, a circle and a point, drawn in that order.
        private static void Fill(DxfBlockTableRecord block)
        {
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            block.AppendEntity(new DxfCircle(new GeoPoint3(50, 0, 0), GeoVector3.ZAxis, 10.0));
            block.AppendEntity(new DxfDBPoint(new GeoPoint3(50, 10, 0)));
        }

        // The kinds of the objects of a block in the order they are drawn in.
        private static string Order(DxfBlockTableRecord block) =>
            string.Join(
                " ",
                (block.DrawOrderTable?.GetFullDrawOrder() ?? block.Cast<DxfEntity>())
                    .Where(e => !e.IsErased)
                    .Select(e => e.GetType().Name.Substring(3))
            );

        private static CadCommandSession Opened(CadDocument document)
        {
            CadCommandSession session = Session(document);
            Run(session, "REFEDIT", P(1100, 0), Enter);
            Assert.True(document.RefEdit != null, string.Join("\n", session.History));
            return session;
        }

        private static CadDocument Host()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "THREE" };
            database.BlockTable.Add(block);
            Fill(block);
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 0, 0), block));
            return CadDocument.From(database, "three.dxf");
        }

        [Fact]
        public void RefcloseSaveAfterDrawOrderAlone_DrawsTheBlockInThatOrder()
        {
            CadDocument document = Host();
            CadCommandSession session = Opened(document);
            Run(session, "DRAWORDER", new[] { All<DxfDBPoint>(document.ModelSpace).Single().Handle }, Enter, "Back");

            Run(session, "REFCLOSE", Enter);

            Assert.True(document.RefEdit == null, string.Join("\n", session.History));
            Assert.Equal("DBPoint Line Circle", Order(document.Database.BlockTable["THREE"]));
            AssertReopens(document);

            // Edited again, the copies are drawn in the block's order, and a save without a change keeps it.
            session = Opened(document);
            Assert.Equal(
                "DBPoint Line Circle",
                string.Join(
                    " ",
                    document
                        .ModelSpace.Block.DrawOrderTable.GetFullDrawOrder()
                        .Where(e => !e.IsErased && !(e is DxfBlockReference))
                        .Select(e => e.GetType().Name.Substring(3))
                )
            );
            Run(session, "REFCLOSE", Enter);
            Assert.Equal("DBPoint Line Circle", Order(document.Database.BlockTable["THREE"]));
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal("Line Circle DBPoint", Order(document.Database.BlockTable["THREE"]));
        }

        [Fact]
        public void RefcloseSaveAfterDrawOrderAlone_OfAReference_WritesTheOrderIntoItsFile()
        {
            DxfDatabase part = CadTemplate.CreateMetric();
            Fill(part.ModelSpace);
            part.Save(Path.Combine(_folder, "part.dxf"));
            DxfDatabase host = CadTemplate.CreateMetric();
            DxfBlockTableRecord xref = host.AttachXref("part.dxf", "PART");
            host.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 0, 0), xref));
            string path = Path.Combine(_folder, "host.dxf");
            CadDocument.From(host, "host.dxf").SaveAs(path, "AC1032", null);
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Opened(document);
            Run(session, "DRAWORDER", new[] { All<DxfDBPoint>(document.ModelSpace).Single().Handle }, Enter, "Back");

            Run(session, "REFCLOSE", Enter);

            Assert.True(document.RefEdit == null, string.Join("\n", session.History));
            DxfDatabase written = DxfDatabase.Open(Path.Combine(_folder, "part.dxf"));
            Assert.Equal("DBPoint Line Circle", Order(written.ModelSpace));
        }
    }
}
