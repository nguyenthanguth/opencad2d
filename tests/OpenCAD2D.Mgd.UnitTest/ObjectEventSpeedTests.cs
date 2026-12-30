using System;
using System.Collections.Generic;
using System.Diagnostics;
using OpenCAD2D.DatabaseServices;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The cost of the events of objects where nobody listens any more.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class ObjectEventSpeedTests : Drawings
    {
        private List<ObjectId> Lines(int count)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            BlockTableRecord space = Space(tr, Db, OpenMode.ForWrite);
            var ids = new List<ObjectId>();

            for (int i = 0; i < count; i++)
            {
                Line line = NewLine(i);
                space.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                ids.Add(line.ObjectId);
            }

            tr.Commit();
            return ids;
        }

        [Fact]
        public void Handlers_hung_and_taken_off_many_objects_cost_a_later_write_nothing()
        {
            List<ObjectId> ids = Lines(20000);
            EventHandler nothing = (s, e) => { };

            long Write()
            {
                var watch = Stopwatch.StartNew();
                using Transaction tr = Db.TransactionManager.StartTransaction();

                foreach (ObjectId id in ids)
                {
                    ((Line)tr.GetObject(id, OpenMode.ForWrite)).ColorIndex = 1 + (int)(watch.ElapsedTicks % 5);
                }

                tr.Commit();
                return watch.ElapsedMilliseconds;
            }

            Write();
            long before = Write();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in ids)
                {
                    DBObject line = tr.GetObject(id, OpenMode.ForRead);
                    line.Modified += nothing;
                    line.Modified -= nothing;
                }

                tr.Commit();
            }

            long after = Write();
            Assert.True(after < before * 3 + 500, "before " + before + " ms, after " + after + " ms");
        }
    }
}
