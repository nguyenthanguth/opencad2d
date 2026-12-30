using System.Collections.Generic;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;
using Xunit;

namespace BoltRows.Tests
{
    public sealed class BoltRowTests
    {
        // The blocks inserted in model space, by the mark each carries.
        private static Dictionary<string, BlockReference> Bolts(Database database, Transaction transaction)
        {
            var bolts = new Dictionary<string, BlockReference>();
            var space = (BlockTableRecord)
                transaction.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(database), OpenMode.ForRead);

            foreach (ObjectId id in space)
            {
                if (transaction.GetObject(id, OpenMode.ForRead) is BlockReference reference)
                {
                    foreach (ObjectId attribute in reference.AttributeCollection)
                    {
                        var mark = (AttributeReference)transaction.GetObject(attribute, OpenMode.ForRead);
                        bolts.Add(mark.TextString, reference);
                    }
                }
            }

            return bolts;
        }

        [Fact]
        public void BoltRows_DrawsTwoRowsOfThree_70Apart()
        {
            using var drawing = new HeadlessDrawing();
            drawing.Load(typeof(BoltRowCommands).Assembly);

            // First and last bolt, 3 bolts in a row, 2 rows, 70 between the rows.
            string said = drawing.Run("BOLTROWS", "0,0", "200,0", "3", "2", "70");

            Assert.False(drawing.IsRunning, said);
            Assert.Contains("6 bolts M16 inserted.", said);
            using Transaction transaction = drawing.Database.TransactionManager.StartTransaction();
            Dictionary<string, BlockReference> bolts = Bolts(drawing.Database, transaction);
            Assert.Equal(6, bolts.Count);
            Assert.Equal("BOLT-M16", bolts["B1"].Name);
            Assert.Equal(100, bolts["B2"].Position.X, 6);
            Assert.Equal(70, bolts["B4"].Position.Y, 6);
        }

        [Fact]
        public void BoltRows_WithEscAtTheCount_DrawsNothing()
        {
            using var drawing = new HeadlessDrawing();
            drawing.Load(typeof(BoltRowCommands).Assembly);

            drawing.Run("BOLTROWS", "0,0", "200,0", "\u001b");

            Assert.False(drawing.IsRunning);
            using Transaction transaction = drawing.Database.TransactionManager.StartTransaction();
            Assert.Empty(Bolts(drawing.Database, transaction));
        }

        [Fact]
        public void BoltRows_TakesADiameter_AndOneUndoTakesItAllBack()
        {
            using var drawing = new HeadlessDrawing();
            drawing.Load(typeof(BoltRowCommands).Assembly);

            string said = drawing.Run("BOLTROWS", "Diameter", "20", "0,0", "0,150", "4", "1");
            Assert.Contains("4 bolts M20 inserted.", said);
            drawing.Run("U");

            using Transaction transaction = drawing.Database.TransactionManager.StartTransaction();
            Assert.Empty(Bolts(drawing.Database, transaction));
        }
    }
}
