using System;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// An abort after what a command of a tool may do between its writes: a purge, a rename, a new block and its inserts, a
    /// table, a constraint and an associative dimension followed.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class RichAbortTests : Drawings
    {
        private void Type(params string[] words)
        {
            foreach (string word in words)
            {
                Session.Feed(word);
            }

            Assert.False(Session.IsRunning, words[0] + " still asks: " + Session.Prompt?.Text);
        }

        private string Holds() =>
            string.Join(",", Document.Database.ModelSpace.Where(e => !e.IsErased).Select(e => e.DxfName))
            + " | "
            + string.Join(
                ",",
                Document
                    .Database.BlockTable.Cast<DxfBlockTableRecord>()
                    .Select(b => b.Name)
                    .Where(n => !n.StartsWith('*'))
            )
            + " | "
            + string.Join(",", Document.Database.LayerTable.Cast<DxfLayerTableRecord>().Select(l => l.Name));

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnAbort_GivesBackWhatCommandsDidBetweenItsWrites(bool abort)
        {
            Type("LINE", "0,0", "100,0", "");
            Type("DIMLINEAR", "", "100,0", "50,20");
            Type("LINE", "0,50", "100,60", "");
            Type("GCHORIZONTAL", "50,55");
            Type("CIRCLE", "200,200", "5");
            Type("-BLOCK", "DOOR", "200,200", "205,200", "");
            Type("-INSERT", "DOOR", "300,300", "1", "1", "0");
            Type("-TABLE", "3", "2", "400,400");
            Type("-LAYER", "M", "Spare", "");
            Type("-LAYER", "S", "0", "");
            ObjectId first = Db.GetObjectId(
                false,
                new DatabaseServices.Handle(Convert.ToInt64(Document.Database.ModelSpace.First().Handle, 16)),
                0
            );
            string before = StateButTheSeed();
            string held = Holds();

            Document.BeginGroup("TOOL");

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                ((Line)tr.GetObject(first, OpenMode.ForWrite)).EndPoint = new Point3d(150, 0, 0);
                Type("-PURGE", "LA", "Spare", "N");
                Type("-RENAME", "B", "DOOR", "GATE");
                Type("-INSERT", "GATE", "320,320", "2", "2", "0");
                Type("CIRCLE", "500,500", "5");
                Type("-BLOCK", "KNOB", "500,500", "505,500", "");
                Type("-INSERT", "KNOB", "600,600", "1", "1", "0");
                Type("ERASE", "305,300", "");
                Type("MOVE", "0,50", "", "0,0", "0,5");
                Type("-TABLE", "2", "2", "700,700");
                Assert.NotEqual(held, Holds());

                if (!abort)
                {
                    tr.Commit();
                }
            }

            Document.EndGroup();

            if (!abort)
            {
                Assert.True(Document.Undo());
            }

            Assert.Equal(held, Holds());
            Assert.Equal(before, StateButTheSeed());

            // What was tied still is: the dimension follows the line made longer.
            Change(Db, first, l => l.EndPoint = new Point3d(120, 0, 0));
            var dimension = Document.Database.ModelSpace.OfType<DxfDimension>().First();
            Assert.Equal(120.0, dimension.Measurement, 6);
        }
    }
}
