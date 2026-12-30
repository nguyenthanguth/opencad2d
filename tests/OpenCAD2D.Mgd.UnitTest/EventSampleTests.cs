using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Two patterns tools hang on the events of a drawing, written as a tool writes them: a text that follows a block
    /// reference, and the ids collected during a command and worked when it ends.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class EventSampleTests : Drawings
    {
        // Each block reference of TAG has its text 5 above it: moved with it, made for a copy of it, erased with it.
        private sealed class FollowingText
        {
            private readonly Database _db;
            private readonly Dictionary<ObjectId, ObjectId> _texts = new Dictionary<ObjectId, ObjectId>();

            internal FollowingText(Database db)
            {
                _db = db;
                db.ObjectAppended += (s, e) => Follow(e.DBObject);
                db.ObjectModified += (s, e) => Follow(e.DBObject);
                db.ObjectErased += (s, e) => Gone(e.DBObject, e.Erased);
            }

            internal ObjectId TextOf(ObjectId block) => _texts[block];

            private void Follow(DBObject changed)
            {
                if (changed is not BlockReference block || block.IsUndoing || block.IsErased)
                {
                    return;
                }

                Point3d above = block.Position + new Vector3d(0, 5, 0);
                using Transaction tr = _db.TransactionManager.StartOpenCloseTransaction();

                if (_texts.TryGetValue(block.ObjectId, out ObjectId known) && !known.IsErased)
                {
                    ((DBText)tr.GetObject(known, OpenMode.ForWrite)).Position = above;
                }
                else
                {
                    var bt = (BlockTable)tr.GetObject(_db.BlockTableId, OpenMode.ForRead);
                    var space = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    var text = new DBText
                    {
                        Position = above,
                        TextString = "tag",
                        Height = 1,
                    };
                    space.AppendEntity(text);
                    tr.AddNewlyCreatedDBObject(text, true);
                    _texts[block.ObjectId] = text.ObjectId;
                }

                tr.Commit();
            }

            private void Gone(DBObject block, bool erased)
            {
                if (
                    block is not BlockReference
                    || block.IsUndoing
                    || !_texts.TryGetValue(block.ObjectId, out ObjectId known)
                )
                {
                    return;
                }

                using Transaction tr = _db.TransactionManager.StartOpenCloseTransaction();
                DBObject text = tr.GetObject(known, OpenMode.ForWrite, true);

                if (text.IsErased != erased)
                {
                    text.Erase(erased);
                }

                tr.Commit();
            }
        }

        private void Type(params string[] lines) => Tool.Type(Session, lines);

        private ObjectId Tag(double x)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var blocks = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForRead);

            if (!blocks.Has("TAG"))
            {
                blocks.UpgradeOpen();
                var made = new BlockTableRecord { Name = "TAG" };
                blocks.Add(made);
                tr.AddNewlyCreatedDBObject(made, true);
                Line side = NewLine(0);
                made.AppendEntity(side);
                tr.AddNewlyCreatedDBObject(side, true);
            }

            var insert = new BlockReference(new Point3d(x, 0, 0), blocks["TAG"]);
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(insert);
            tr.AddNewlyCreatedDBObject(insert, true);
            tr.Commit();
            return insert.ObjectId;
        }

        // Every TAG has one text 5 above it, and no text stands alone.
        private void AssertFollowed()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            BlockTableRecord space = Space(tr, Db, OpenMode.ForRead);
            List<DBObject> there = space.Cast<ObjectId>().Select(id => tr.GetObject(id, OpenMode.ForRead)).ToList();
            List<Point3d> blocks = there.OfType<BlockReference>().Select(b => b.Position).ToList();
            List<Point3d> texts = there.OfType<DBText>().Select(t => t.Position).ToList();
            Assert.Equal(blocks.Count, texts.Count);
            Assert.All(blocks, at => Assert.Contains(texts, t => t.DistanceTo(at + new Vector3d(0, 5, 0)) < 1e-9));
        }

        [Fact]
        public void A_text_follows_its_block_through_commands_LISP_U_and_REDO()
        {
            var follower = new FollowingText(Db);
            ObjectId tag = Tag(0);
            AssertFollowed();

            Type("MOVE", "ALL", "", "0,0", "20,0");
            AssertFollowed();

            Type("(command \"_.MOVE\" \"ALL\" \"\" \"0,0\" \"0,3\")");
            AssertFollowed();

            Type("COPY", tag.Handle.ToString(), "", "0,0", "0,40", "");
            Command(() => new ApplicationServices.Document(Session).Editor.Command("_.MOVE", "_ALL", "", "0,0", "1,1"));
            AssertFollowed();

            Type("ERASE", "ALL", "");
            AssertFollowed();

            int steps = 0;

            while (Document.Undo())
            {
                steps++;
                AssertFollowed();
            }

            for (int i = 0; i < steps; i++)
            {
                Assert.True(Document.Redo());
                AssertFollowed();
            }
        }

        [Fact]
        public void The_ids_collected_during_a_command_are_worked_once_it_ends()
        {
            var collected = new List<ObjectId>();
            Db.ObjectAppended += (s, e) => Collect(collected, e.DBObject);
            Db.ObjectModified += (s, e) => Collect(collected, e.DBObject);
            Session.CommandEnded += (s, e) =>
            {
                List<ObjectId> work = collected.Distinct().Where(id => !id.IsErased).ToList();
                collected.Clear();

                using Transaction tr = Db.TransactionManager.StartTransaction();

                foreach (ObjectId id in work)
                {
                    ((Entity)tr.GetObject(id, OpenMode.ForWrite)).ColorIndex = 2;
                }

                tr.Commit();
                collected.Clear();
            };

            Type("LINE", "0,0", "10,0", "");
            Type("COPY", "ALL", "", "0,0", "0,5", "");

            Assert.All(Document.Database.ModelSpace.Where(e => !e.IsErased), e =>
                Assert.Equal((short)2, e.Color.ColorIndex)
            );
            Assert.Equal(2, Document.Database.ModelSpace.Count(e => !e.IsErased));
        }

        private static void Collect(List<ObjectId> into, DBObject changed)
        {
            if (changed is Line)
            {
                into.Add(changed.ObjectId);
            }
        }
    }
}
