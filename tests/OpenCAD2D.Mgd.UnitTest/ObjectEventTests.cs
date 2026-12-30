using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The events of the objects of a drawing, in AutoCAD 2021's order (measured for M29).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ObjectEventTests : Drawings
    {
        private readonly List<string> _log = new List<string>();

        private void Hear(Database db)
        {
            db.ObjectOpenedForModify += (s, e) => Log("opening", e.DBObject);
            db.ObjectAppended += (s, e) => Log("appended", e.DBObject);
            db.ObjectModified += (s, e) => Log("modified", e.DBObject);
            db.ObjectErased += (s, e) => Log(e.Erased ? "erased" : "unerased", e.DBObject);
            db.ObjectUnappended += (s, e) => Log("unappended", e.DBObject);
            db.ObjectReappended += (s, e) => Log("reappended", e.DBObject);
        }

        private void Log(string what, DBObject of) => _log.Add(what + (of.IsUndoing ? " undoing" : string.Empty));

        private List<string> Told()
        {
            var told = _log.ToList();
            _log.Clear();
            return told;
        }

        private void Type(params string[] lines) => Tool.Type(Session, lines);

        private ObjectId Text(double y)
        {
            var text = new DBText
            {
                Position = new Point3d(0, y, 0),
                TextString = "x",
                Height = 1,
            };
            return Append(Db, text);
        }

        private int ColorOf(ObjectId id) => Line(Db, id).ColorIndex;

        [Fact]
        public void A_tool_is_told_of_what_its_transaction_appends_changes_erases_and_brings_back()
        {
            Hear(Db);
            ObjectId id = Append(Db, NewLine(0));
            // AutoCAD 2021 tells the space's block record and the object opened as the object is appended, and the record
            // modified before the object appended to it (measured: M29).
            Assert.Equal(new[] { "opening", "opening", "modified", "appended", "modified" }, Told());

            var seen = new List<int>();
            Db.ObjectOpenedForModify += (s, e) => seen.Add(((Line)e.DBObject).ColorIndex);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var line = (Line)tr.GetObject(id, OpenMode.ForWrite);
                Assert.Empty(_log);
                line.ColorIndex = 1;
                Assert.Equal(new[] { "opening" }, Told());
                line.ColorIndex = 2;
                Assert.Empty(_log);
                tr.Commit();
            }

            // The handler reads what the line had before the write.
            Assert.Equal(new[] { 256 }, seen);
            Assert.Equal(new[] { "modified" }, Told());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(id, OpenMode.ForWrite).Erase();
                tr.Commit();
            }

            Assert.Equal(new[] { "opening", "erased" }, Told());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(id, OpenMode.ForWrite, true).Erase(false);
                tr.Commit();
            }

            Assert.Equal(new[] { "opening", "unerased" }, Told());
        }

        [Fact]
        public void A_handler_stays_on_its_object_after_the_transaction_it_was_added_in()
        {
            ObjectId id = Append(Db, NewLine(0));
            ObjectId closed = ObjectId.Null;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                DBObject line = tr.GetObject(id, OpenMode.ForRead);
                line.OpenedForModify += (s, e) => _log.Add("opening");
                line.Modified += (s, e) => _log.Add("modified");
                line.Erased += (s, e) => _log.Add("erased " + e.Erased);
                line.ObjectClosed += (s, e) => closed = e.Id;
                tr.Commit();
            }

            Change(Db, id, line => line.ColorIndex = 1);
            Assert.Equal(new[] { "opening", "modified" }, Told());
            Assert.Equal(id, closed);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(id, OpenMode.ForWrite).Erase();
                tr.Commit();
            }

            Assert.Equal(new[] { "opening", "erased True", "modified" }, Told());
        }

        [Fact]
        public void The_commands_of_the_app_U_and_REDO_are_told()
        {
            Hear(Db);
            Type("LINE", "0,0", "10,0", "");
            // AutoCAD 2021 tells the space's block record modified before what is appended to it (measured: M29).
            Assert.Equal(new[] { "modified", "appended", "modified" }, Told());

            Type("MOVE", "ALL", "", "0,0", "0,5");
            Assert.Equal(new[] { "opening", "modified" }, Told());

            Type("U");
            Assert.Equal(new[] { "opening undoing", "modified undoing" }, Told());

            Type("U");
            Assert.Equal(
                new[] { "opening undoing", "unappended undoing", "modified undoing", "erased undoing" },
                Told()
            );

            Type("REDO");
            Assert.Contains("reappended undoing", _log);
            Assert.Contains("unerased undoing", _log);
            _log.Clear();

            Type("ERASE", "ALL", "");
            Assert.Equal(new[] { "opening", "erased" }, Told());
        }

        [Fact]
        public void What_a_handler_writes_is_one_U_with_the_command_that_it_answers()
        {
            ObjectId line = Append(Db, NewLine(0));
            ObjectId text = Text(3);
            Follow(line, text);

            Type("MOVE", "ALL", "", "0,0", "0,5");
            Assert.Equal(6, Read<DBText>(Db, text, t => t).Position.Y);

            // REDO follows U with nothing between, as in AutoCAD.
            Type("U");
            Type("REDO");
            Assert.Equal(6, Read<DBText>(Db, text, t => t).Position.Y);
            Assert.Equal(5, Line(Db, line).StartPoint.Y);

            Type("U");
            Assert.Equal(3, Read<DBText>(Db, text, t => t).Position.Y);
            Assert.Equal(0, Line(Db, line).StartPoint.Y);
        }

        [Fact]
        public void What_a_handler_writes_for_an_edit_in_no_command_is_one_U_with_it()
        {
            ObjectId line = Append(Db, NewLine(0));
            ObjectId text = Text(1);
            Follow(line, text);
            string before = StateButTheSeed();

            Change(Db, line, l => l.StartPoint = new Point3d(0, 5, 0));
            Assert.Equal(6, Read<DBText>(Db, text, t => t).Position.Y);

            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
        }

        // Keeps the text one above the start of the line.
        private void Follow(ObjectId line, ObjectId text) =>
            Db.ObjectModified += (s, e) =>
            {
                if (e.DBObject.ObjectId != line || e.DBObject.IsUndoing)
                {
                    return;
                }

                using Transaction tr = Db.TransactionManager.StartTransaction();
                var moved = (Line)tr.GetObject(line, OpenMode.ForRead);
                var label = (DBText)tr.GetObject(text, OpenMode.ForWrite);
                label.Position = moved.StartPoint + new Vector3d(0, 1, 0);
                tr.Commit();
            };

        [Fact]
        public void The_object_that_called_a_handler_is_refused_it_and_so_is_every_write_during_U()
        {
            ObjectId line = Append(Db, NewLine(0));
            ObjectId other = Append(Db, NewLine(1));
            var refused = new List<string>();

            void Try(ObjectId id)
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();

                try
                {
                    ((Line)tr.GetObject(id, OpenMode.ForWrite)).ColorIndex = 3;
                    refused.Add("written");
                }
                catch (Runtime.Exception exception)
                {
                    refused.Add(exception.ErrorStatus.ToString());
                }

                tr.Commit();
            }

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(line, OpenMode.ForRead).Modified += (s, e) => Try(line);
                tr.Commit();
            }

            Db.ObjectModified += (s, e) =>
            {
                if (e.DBObject.ObjectId == line)
                {
                    Try(line);
                }
            };
            Change(Db, line, l => l.ColorIndex = 1);
            Assert.Equal(new[] { ErrorStatus.WasNotifying.ToString(), ErrorStatus.WasOpenForRead.ToString() }, refused);

            refused.Clear();
            Db.ObjectModified += (s, e) =>
            {
                if (e.DBObject.IsUndoing)
                {
                    Try(other);
                }
            };
            Type("U");
            Assert.Contains(ErrorStatus.WasOpenForUndo.ToString(), refused);
            Assert.DoesNotContain("written", refused);
            Assert.Equal(256, ColorOf(line));
            Assert.Equal(256, ColorOf(other));
        }

        [Fact]
        public void A_handler_that_writes_what_it_is_told_of_in_a_circle_ends()
        {
            ObjectId first = Append(Db, NewLine(0));
            ObjectId second = Append(Db, NewLine(1));
            int calls = 0;
            Db.ObjectModified += (s, e) =>
            {
                calls++;
                ObjectId next = e.DBObject.ObjectId == first ? second : first;

                using Transaction tr = Db.TransactionManager.StartTransaction();

                try
                {
                    ((Line)tr.GetObject(next, OpenMode.ForWrite)).ColorIndex = 1 + (calls % 5);
                }
                catch (Runtime.Exception exception) when (exception.ErrorStatus == ErrorStatus.WasOpenForRead) { }

                tr.Commit();
            };

            Change(Db, first, l => l.ColorIndex = 6);
            Assert.Equal(2, calls);
        }

        [Fact]
        public void A_handler_that_throws_stops_neither_the_others_nor_the_edit()
        {
            ObjectId id = Append(Db, NewLine(0));
            int ran = 0;
            Db.ObjectModified += (s, e) => throw new InvalidOperationException("boom");
            Db.ObjectModified += (s, e) => ran++;

            Change(Db, id, l => l.ColorIndex = 1);

            Assert.Equal(1, ran);
            Assert.Equal(1, ColorOf(id));
        }

        [Fact]
        public void An_abort_tells_the_object_it_was_cancelled_and_takes_back_what_was_added()
        {
            ObjectId id = Append(Db, NewLine(0));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(id, OpenMode.ForRead).Cancelled += (s, e) => _log.Add("cancelled");
                tr.Commit();
            }

            Hear(Db);
            Change(Db, id, l => l.ColorIndex = 1, commit: false);
            Assert.Equal(new[] { "opening", "cancelled" }, Told());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Line line = NewLine(1);
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                tr.Abort();
            }

            // As AutoCAD 2021: the space's block record and the line are told opened as it is appended.
            Assert.Equal(new[] { "opening", "opening", "unappended", "erased" }, Told());
        }

        [Fact]
        public void U_to_the_start_and_REDO_to_the_end_give_the_same_drawing_with_a_handler_that_writes()
        {
            ObjectId line = Append(Db, NewLine(0));
            ObjectId text = Text(3);
            Follow(line, text);
            var random = new Random(29);

            for (int life = 0; life < 200; life++)
            {
                string start = StateButTheSeed();
                int steps = 1 + random.Next(4);

                for (int step = 0; step < steps; step++)
                {
                    var by = new Point3d(random.Next(-9, 10), random.Next(1, 10), 0);

                    if (random.Next(2) == 0)
                    {
                        Type("MOVE", "ALL", "", "0,0", by.X + "," + by.Y);
                    }
                    else
                    {
                        Change(Db, line, l => l.EndPoint = l.StartPoint + new Vector3d(by.X, by.Y, 0));
                    }
                }

                string end = StateButTheSeed();

                for (int step = 0; step < steps; step++)
                {
                    Assert.True(Document.Undo());
                }

                Assert.Equal(start, StateButTheSeed());

                for (int step = 0; step < steps; step++)
                {
                    Assert.True(Document.Redo());
                }

                Assert.Equal(end, StateButTheSeed());
            }
        }

        [Fact]
        public void A_tool_that_collects_ids_and_works_them_at_the_end_hears_COPY_and_AutoLISP()
        {
            ObjectId line = Append(Db, NewLine(0));
            var collected = new List<ObjectId>();
            var worked = new List<int>();
            Db.ObjectAppended += (s, e) => collected.Add(e.DBObject.ObjectId);
            Db.ObjectModified += (s, e) => collected.Add(e.DBObject.ObjectId);
            Session.CommandEnded += (s, e) =>
            {
                worked.Add(collected.Distinct().Count());
                collected.Clear();
            };

            Type("COPY", "ALL", "", "0,0", "0,5", "");
            Assert.Equal(new[] { 1 }, worked);

            worked.Clear();
            Type("(command \"_.MOVE\" \"ALL\" \"\" \"0,0\" \"0,1\")");
            Assert.Equal(new[] { 2 }, worked);

            collected.Clear();
            Type("(entmod (subst '(62 . 1) (assoc 62 (entget (entlast))) (append (entget (entlast)) '((62 . 1)))))");
            Assert.Single(collected.Distinct());
            Assert.NotEqual(ObjectId.Null, line);
        }

        [Fact]
        public void A_save_is_told_and_one_to_a_folder_there_is_not_is_not()
        {
            var told = new List<string>();
            Db.BeginSave += (s, e) => told.Add("begin " + Path.GetFileName(e.FileName));
            Db.SaveComplete += (s, e) => told.Add("saved " + Path.GetFileName(e.FileName));
            Db.AbortSave += (s, e) => told.Add("aborted");
            string folder = System.IO.Directory.CreateTempSubdirectory().FullName;

            try
            {
                Db.SaveAs(Path.Combine(folder, "a.dwg"), DwgVersion.AC1032);
                Assert.Equal(new[] { "begin a.dwg", "saved a.dwg" }, told);

                told.Clear();
                Assert.Throws<Runtime.Exception>(() =>
                    Db.SaveAs(Path.Combine(folder, "no", "b.dwg"), DwgVersion.AC1032)
                );
                Assert.Empty(told);
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void The_handlers_of_a_plugin_that_ended_are_gone()
        {
            ObjectId id = Append(Db, NewLine(0));
            Hear(Db);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(id, OpenMode.ForRead).Modified += (s, e) => _log.Add("object");
                tr.Commit();
            }

            ApplicationServices.EventList.Forget(new[] { typeof(ObjectEventTests).Assembly });
            Change(Db, id, l => l.ColorIndex = 1);

            Assert.Empty(_log);
        }
    }
}
