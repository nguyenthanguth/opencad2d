using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What BSAVE makes of the INSERTs of a block whose parameters were all erased in the Block Editor.</summary>
    public class BlockAuthoringSaveTests
    {
        /// <summary>
        /// A block with a line 0 to 100 and a stretch of 100 to 200 on one of its two INSERTs: with the parameter erased and a line
        /// to 300 drawn, BSAVE leaves a block that is no dynamic one, and both INSERTs show it.
        /// </summary>
        [Fact]
        public void EveryParameterErasedAndSaved_TheInsertsShowTheBlockAgain()
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "BAR", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            block.AppendEntity(line);
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 500, 0), block));
            CadDocument document = CadDocument.From(db, "bar.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "-BEDIT", "BAR");
            Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -20));
            Run(session, "BACTION", "Stretch", P(50, -20), P(100, 0), P(90, -10), P(110, 10));
            Run(session, new[] { line.Handle }, Enter, Enter);
            Run(session, "BSAVE", "BCLOSE");
            All<DxfBlockReference>(document.ModelSpace)[0]
                .DynamicBlockReferencePropertyCollection.First(p => !p.ReadOnly)
                .Value = 200.0;
            Assert.Equal(200.0, Right(document, 0), 6);

            Run(session, "-BEDIT", "BAR");
            Run(session, "ERASE", P(50, -20), Enter);
            Assert.True(document.BlockEditor.Elements.Count == 0, string.Join(" | ", session.History));
            Run(session, "LINE", P(0, 0), P(300, 0), Enter);
            Run(session, "BSAVE", "BCLOSE");

            Assert.False(document.Database.BlockTable["BAR"].IsDynamicBlock);
            Assert.All(All<DxfBlockReference>(document.ModelSpace), insert =>
                Assert.Equal("BAR", insert.BlockTableRecord.Name)
            );
            Assert.Equal(300.0, Right(document, 0), 6);
            Assert.Equal(300.0, Right(document, 1), 6);
        }

        private static double Right(CadDocument document, int insert) =>
            All<DxfBlockReference>(document.ModelSpace)[insert]
                .BlockTableRecord.OfType<DxfLine>()
                .Max(l => l.EndPoint.X);
    }
}
