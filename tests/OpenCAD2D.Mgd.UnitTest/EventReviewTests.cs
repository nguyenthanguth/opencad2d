using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using Exception = System.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The attacks of M29's review on the events of a drawing.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class EventReviewTests : Drawings
    {
        private void Type(params string[] lines) => Tool.Type(Session, lines);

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
        public void A_command_line_free_edit_looks_the_same_to_Changed_with_a_handler_that_reads()
        {
            List<ObjectId> ids = Lines(1);

            string Seen()
            {
                var seen = new List<string>();
                EventHandler<CadDocumentChangedEventArgs> look = (s, e) =>
                    seen.Add(Document.IsModified + " " + Document.CanUndo + " " + Document.IsInGroup);
                Document.Changed += look;
                var line = (DxfLine)Document.Database.ModelSpace.First();
                var record = new CadEditRecord(CadEditRecordKind.PropertyChanged, line.Handle.ToString());
                Document.ApplyEdit("Grip", new[] { record }, scope => { });
                Document.Changed -= look;
                return string.Join(";", seen);
            }

            string alone = Seen();

            Db.ObjectModified += (s, e) => { };
            string heard = Seen();
            Assert.Equal(alone, heard);
        }

        [Fact]
        public void A_handler_that_appends_as_it_is_told_of_an_append_ends_at_the_bound()
        {
            int calls = 0;
            Exception failed = null;
            var thread = new Thread(
                () =>
                {
                    try
                    {
                        CadDocument document = CadDocument.From(new DxfDatabase("AC1032"));
                        var session = new CadCommandSession(document);
                        HostApplicationServices.ActiveDocument = () => document;
                        HostApplicationServices.SessionOf = d => d == document ? session : null;
                        Database db = Database.Of(document);
                        db.ObjectAppended += (s, e) =>
                        {
                            if (e.DBObject is Line)
                            {
                                calls++;
                                Append(db, NewLine(calls));
                            }
                        };
                        Append(db, NewLine(0));
                        Assert.True(document.Undo());
                        Assert.DoesNotContain(document.Database.ModelSpace, e => !e.IsErased);
                    }
                    catch (Exception e)
                    {
                        failed = e;
                    }
                },
                1024 * 1024
            );
            thread.Start();
            thread.Join();
            Assert.Null(failed);
            Assert.InRange(calls, 90, 101);
        }

        [Fact]
        public void An_objects_own_handler_stays_refused_it_after_writing_what_it_holds()
        {
            ObjectId insert;
            ObjectId attribute;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var blocks = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
                var block = new BlockTableRecord { Name = "DOOR" };
                blocks.Add(block);
                tr.AddNewlyCreatedDBObject(block, true);
                var made = new BlockReference(new Point3d(20, 20, 0), block.ObjectId);
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(made);
                tr.AddNewlyCreatedDBObject(made, true);
                var number = new AttributeReference(new Point3d(20, 21, 0), "101", "NO", ObjectId.Null);
                made.AttributeCollection.AppendAttribute(number);
                tr.AddNewlyCreatedDBObject(number, true);
                tr.Commit();
                insert = made.ObjectId;
                attribute = number.ObjectId;
            }

            var told = new List<string>();
            bool once = false;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                DBObject held = tr.GetObject(insert, OpenMode.ForRead);
                held.SubObjectModified += (s, e) => told.Add("sub");
                held.Modified += (s, e) =>
                {
                    if (once)
                    {
                        return;
                    }

                    once = true;

                    using (Transaction inner = Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        ((AttributeReference)inner.GetObject(attribute, OpenMode.ForWrite)).TextString = "102";
                        inner.Commit();
                    }

                    try
                    {
                        ((DBObject)s).UpgradeOpen();
                        told.Add("upgraded");
                    }
                    catch (Runtime.Exception refused)
                    {
                        told.Add(refused.ErrorStatus.ToString());
                    }
                };
                tr.Commit();
            }

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                ((BlockReference)tr.GetObject(insert, OpenMode.ForWrite)).ColorIndex = 3;
                tr.Commit();
            }

            Assert.Equal(new[] { "sub", "WasNotifying" }, told);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void The_copies_of_a_deep_clone_are_opened_and_written_where_it_ends(bool command)
        {
            List<ObjectId> ids = Lines(2);
            var copies = new List<ObjectId>();
            var told = new List<string>();
            Db.BeginDeepCloneTranslation += (s, e) =>
                copies.AddRange(e.IdMapping.Cast<IdPair>().Where(p => p.IsCloned).Select(p => p.Value));
            Db.DeepCloneEnded += (s, e) =>
            {
                try
                {
                    using Transaction tr = Db.TransactionManager.StartTransaction();

                    foreach (ObjectId id in copies)
                    {
                        ((Line)tr.GetObject(id, OpenMode.ForWrite)).ColorIndex = 2;
                    }

                    tr.Commit();
                    told.Add("written");
                }
                catch (Exception refused)
                {
                    told.Add(refused.Message);
                }
            };

            if (command)
            {
                Type("COPY", "ALL", "", "0,0", "0,50", "");
            }
            else
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var mapping = new IdMapping();
                Db.DeepCloneObjects(new ObjectIdCollection(ids.ToArray()), Db.CurrentSpaceId, mapping, false);
                tr.Commit();
            }

            Assert.Equal(new[] { "written" }, told);
            Assert.Equal(new[] { 2, 2 }, copies.Select(id => (int)Line(Db, id).ColorIndex));
        }

        [Fact]
        public void The_drawing_of_a_closed_document_is_let_go_though_it_was_heard()
        {
            var host = new FakeHost(Session);
            var documents = new CadDocuments(host, null) { ReadOnlyOpener = host.Read };
            Session.Documents = documents;
            CadCodeHost.ActiveSession = () => host.SessionOf(host.ActiveDocument);
            CadCodeHost.Documents = () => documents;
            OpenCAD2D.Hosting.MgdHost.Register();

            try
            {
                List<WeakReference> gone = OpenHearClose();

                for (int i = 0; i < 5; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }

                Assert.Equal(0, gone.Count(w => w.IsAlive));
            }
            finally
            {
                CadCodeHost.ActiveSession = null;
                CadCodeHost.Documents = null;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private List<WeakReference> OpenHearClose()
        {
            DocumentCollection manager = Application.DocumentManager;
            Document first = manager.MdiActiveDocument;
            var gone = new List<WeakReference>();

            for (int i = 0; i < 3; i++)
            {
                Document other = manager.Add(string.Empty);
                other.Database.ObjectModified += (s, e) => { };
                var told = new List<string>();
                var seen = new List<string>();
                DocumentCollectionEventHandler look = (s, e) =>
                    seen.Add(
                        "closing "
                            + ReferenceEquals(e.Document, other)
                            + " "
                            + ReferenceEquals(e.Document.Database, other.Database)
                    );
                manager.DocumentToBeDestroyed += look;
                Database held = other.Database;
                other.Database.DatabaseToBeDestroyed += (s, e) => told.Add("destroyed");
                other.Database.Disposed += (s, e) => told.Add("disposed");
                gone.Add(new WeakReference(other.Database));
                manager.MdiActiveDocument = first;
                other.CloseAndDiscard();
                manager.DocumentToBeDestroyed -= look;
                Assert.Equal(new[] { "closing True True", "destroyed", "disposed" }, seen.Concat(told));
            }

            return gone;
        }

        [Fact]
        public void A_handler_of_a_layout_or_state_about_to_change_that_writes_leaves_U_whole()
        {
            HostApplicationServices.WorkingDatabase = Db;
            LayoutManager layouts = LayoutManager.Current;
            var told = new List<string>();

            void Write(string what)
            {
                try
                {
                    Append(Db, NewLine(told.Count));
                    told.Add(what + " written");
                }
                catch (Exception refused)
                {
                    told.Add(what + " " + refused.Message);
                }
            }

            LayoutRenamedEventHandler renaming = (s, e) => Write("renaming");
            LayoutEventHandler removing = (s, e) => Write("removing");
            Type("-LAYOUT", "N", "L9");
            layouts.LayoutToBeRenamed += renaming;
            layouts.LayoutToBeRemoved += removing;

            try
            {
                string start = StateButTheSeed();
                Type("-LAYOUT", "R", "L9", "L10");
                Type("-LAYOUT", "D", "L10");
                Assert.Equal(new[] { "renaming written", "removing written" }, told);
                string end = StateButTheSeed();
                Assert.Equal(2, Entities().Count);
                Assert.True(Document.Undo());
                Assert.True(Document.Undo());
                Assert.Empty(Entities());
                Assert.True(Document.Redo());
                Assert.True(Document.Redo());
                Assert.Equal(end, StateButTheSeed());
            }
            finally
            {
                layouts.LayoutToBeRenamed -= renaming;
                layouts.LayoutToBeRemoved -= removing;
            }
        }

        [Fact]
        public void A_handler_of_a_state_about_to_be_restored_that_writes_leaves_U_whole()
        {
            var states = new LayerStateManager(Db);
            Type("-LAYER", "N", "Walls", "");
            Type("-LAYER", "A", "S", "ST1", "", "", "");
            Type("-LAYER", "C", "1", "Walls", "");
            states.LayerStateToBeRestored += (s, e) => Append(Db, NewLine(0));
            string start = StateButTheSeed();
            Type("-LAYER", "A", "R", "ST1", "", "");
            Assert.Single(Entities());
            string end = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Empty(Entities());
            Assert.True(Document.Redo());
            Assert.Equal(end, StateButTheSeed());
        }

        [Fact]
        public void A_handler_before_the_first_write_may_erase_what_the_command_is_about_to_move()
        {
            List<ObjectId> ids = Lines(3);
            bool once = false;
            string start = StateButTheSeed();
            Db.ObjectOpenedForModify += (s, e) =>
            {
                if (once || e.DBObject.ObjectId != ids[0])
                {
                    return;
                }

                once = true;
                using Transaction tr = Db.TransactionManager.StartOpenCloseTransaction();
                tr.GetObject(ids[2], OpenMode.ForWrite).Erase();
                tr.Commit();
            };

            Type("MOVE", "ALL", "", "0,0", "0,100");
            string end = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(start, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(end, StateButTheSeed());
        }

        [Fact]
        public void A_handler_before_the_first_write_that_upgrades_the_object_leaves_U_whole()
        {
            List<ObjectId> ids = Lines(2);
            var told = new List<string>();
            bool once = false;
            string start = StateButTheSeed();
            Db.ObjectOpenedForModify += (s, e) =>
            {
                if (once)
                {
                    return;
                }

                once = true;

                try
                {
                    e.DBObject.UpgradeOpen();
                    ((Line)e.DBObject).ColorIndex = 5;
                    told.Add("written");
                }
                catch (Runtime.Exception refused)
                {
                    told.Add(refused.ErrorStatus.ToString());
                }
            };

            Type("MOVE", "ALL", "", "0,0", "0,100");
            string end = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(start, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(end, StateButTheSeed());
            Assert.Single(told);
        }

        [Fact]
        public void The_object_given_during_U_and_REDO_is_not_upgraded()
        {
            List<ObjectId> ids = Lines(1);
            Type("MOVE", "ALL", "", "0,0", "0,5");
            var told = new List<string>();

            void Try(string where, DBObject given)
            {
                try
                {
                    given.UpgradeOpen();
                    told.Add(where + " upgraded");
                }
                catch (Runtime.Exception refused)
                {
                    told.Add(where + " " + refused.ErrorStatus);
                }
            }

            Db.ObjectModified += (s, e) => Try("modified", e.DBObject);
            Db.ObjectOpenedForModify += (s, e) => Try("opening", e.DBObject);
            Assert.True(Document.Undo());
            Assert.True(Document.Redo());

            Assert.Equal(
                new[]
                {
                    "opening WasOpenForUndo",
                    "modified WasOpenForUndo",
                    "opening WasOpenForUndo",
                    "modified WasOpenForUndo",
                },
                told
            );
        }

        [Fact]
        public void An_object_U_takes_away_is_refused_to_a_handler_too()
        {
            Type("LINE", "0,0", "10,0", "");
            var told = new List<string>();

            void Try(string where, Action open)
            {
                try
                {
                    open();
                    told.Add(where + " opened");
                }
                catch (Runtime.Exception refused)
                {
                    told.Add(where + " " + refused.ErrorStatus);
                }
                catch (Exception other)
                {
                    told.Add(where + " " + other.GetType().Name);
                }
            }

            Db.ObjectErased += (s, e) =>
            {
                Try("given", e.DBObject.UpgradeOpen);
                Try("got", () =>
                {
                    using Transaction tr = Db.TransactionManager.StartOpenCloseTransaction();
                    tr.GetObject(e.DBObject.ObjectId, OpenMode.ForWrite, true);
                });
            };
            Assert.True(Document.Undo());

            Assert.Equal(new[] { "given WasOpenForUndo", "got WasOpenForUndo" }, told);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public void A_handler_that_upgrades_what_it_is_given_leaves_U_and_REDO_whole(bool written, bool record)
        {
            List<ObjectId> ids = Lines(2);
            string start = StateButTheSeed();
            bool once = false;
            Db.ObjectModified += (s, e) =>
            {
                if (once || e.DBObject is BlockTableRecord != record)
                {
                    return;
                }

                once = true;
                e.DBObject.UpgradeOpen();

                if (written && e.DBObject is Entity entity)
                {
                    entity.ColorIndex = 3;
                }
            };

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                BlockTableRecord space = Space(tr, Db, OpenMode.ForWrite);
                Line line = NewLine(5);
                space.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                ((Line)tr.GetObject(ids[0], OpenMode.ForWrite)).ColorIndex = 4;
                tr.Commit();
            }

            Assert.True(once);
            string end = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(start, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(end, StateButTheSeed());
        }

        [Theory]
        [InlineData("open-close", false)]
        [InlineData("open-close", true)]
        [InlineData("transaction", true)]
        public void An_upgrade_of_the_object_given_is_kept_by_REDO(string how, bool command)
        {
            List<ObjectId> ids = Lines(1);
            string start = StateButTheSeed();
            bool once = false;
            Db.ObjectModified += (s, e) =>
            {
                if (once || e.DBObject is not Line line)
                {
                    return;
                }

                once = true;
                line.UpgradeOpen();
                line.ColorIndex = 6;
            };

            void Write()
            {
                using Transaction tr =
                    how == "open-close"
                        ? Db.TransactionManager.StartOpenCloseTransaction()
                        : Db.TransactionManager.StartTransaction();
                ((Line)tr.GetObject(ids[0], OpenMode.ForWrite)).ColorIndex = 2;
                tr.Commit();
            }

            if (command)
            {
                Command(Write);
            }
            else
            {
                Write();
            }

            Assert.Equal(6, (int)Line(Db, ids[0]).ColorIndex);
            string end = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(start, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(end, StateButTheSeed());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_handler_of_one_drawing_writes_another_whose_handler_upgrades_and_REDO_keeps_both(bool command)
        {
            List<ObjectId> ids = Lines(1);
            CadDocument other = CadDocument.From(new DxfDatabase("AC1032"));
            var session = new CadCommandSession(other);
            HostApplicationServices.SessionOf = d =>
                d == Document ? Session
                : d == other ? session
                : null;
            Database second = Database.Of(other);
            ObjectId there = Append(second, NewLine(0));
            bool once = false;
            second.ObjectModified += (s, e) =>
            {
                if (once || e.DBObject is not Line line)
                {
                    return;
                }

                once = true;
                line.UpgradeOpen();
                line.ColorIndex = 6;
            };
            bool written = false;
            Db.ObjectModified += (s, e) =>
            {
                if (written)
                {
                    return;
                }

                written = true;
                using Transaction tr = second.TransactionManager.StartOpenCloseTransaction();
                ((Line)tr.GetObject(there, OpenMode.ForWrite)).ColorIndex = 2;
                tr.Commit();
            };

            string Text()
            {
                var bytes = new System.IO.MemoryStream();
                other.Database.Save(bytes);
                string[] lines = System.Text.Encoding.Latin1.GetString(bytes.ToArray()).Split('\n');

                for (int i = 0; i + 2 < lines.Length; i++)
                {
                    if (lines[i].Trim() == "$HANDSEED")
                    {
                        lines[i + 2] = string.Empty;
                    }
                }

                return string.Join("\n", lines);
            }

            string start = Text();

            if (command)
            {
                Type("MOVE", "ALL", "", "0,0", "0,5");
            }
            else
            {
                Change(Db, ids[0], line => line.ColorIndex = 1);
            }

            Assert.Equal(6, (int)Line(second, there).ColorIndex);
            string end = Text();
            Assert.True(other.Undo());
            Assert.Equal(start, Text());
            Assert.True(other.Redo());
            Assert.Equal(end, Text());
        }

        [Fact]
        public void Two_handlers_that_upgrade_one_object_one_inside_the_others_write_are_both_of_one_U()
        {
            List<ObjectId> ids = Lines(1);
            string start = StateButTheSeed();
            bool modified = false;
            bool opening = false;
            Db.ObjectModified += (s, e) =>
            {
                if (!modified && e.DBObject is Line line)
                {
                    modified = true;
                    line.UpgradeOpen();
                    line.ColorIndex = 6;
                }
            };
            Db.ObjectOpenedForModify += (s, e) =>
            {
                if (modified && !opening && e.DBObject is Line line)
                {
                    opening = true;
                    line.UpgradeOpen();
                }
            };

            Change(Db, ids[0], line => line.ColorIndex = 2);

            Assert.True(opening);
            Assert.Equal(6, (int)Line(Db, ids[0]).ColorIndex);
            string end = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(start, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(end, StateButTheSeed());
        }

        [Fact]
        public void Operations_cancelled_or_refused_leave_every_Begin_ended()
        {
            var log = new List<string>();
            Db.BeginDeepClone += (s, e) => log.Add("clone");
            Db.DeepCloneEnded += (s, e) => log.Add("cloneEnded");
            Db.DeepCloneAborted += (s, e) => log.Add("cloneAborted");
            Db.BeginInsert += (s, e) => log.Add("insert");
            Db.InsertEnded += (s, e) => log.Add("insertEnded");
            Db.InsertAborted += (s, e) => log.Add("insertAborted");
            Db.WblockNotice += (s, e) => log.Add("wblock");
            Db.WblockEnded += (s, e) => log.Add("wblockEnded");
            Db.WblockAborted += (s, e) => log.Add("wblockAborted");
            Lines(1);
            string folder = System.IO.Directory.CreateTempSubdirectory("m29r").FullName;
            string file = Path.Combine(folder, "a.dxf");
            using (var side = new Database(true, true))
            {
                Append(side, NewLine(0));
                side.DxfOut(file, 16, DwgVersion.AC1032);
            }

            var runs = new (string Name, string[] Lines)[]
            {
                ("copy esc", new[] { "COPY", "ALL", "", "0,0", Tool.Esc }),
                ("mirror esc", new[] { "MIRROR", "ALL", "", "0,0", "1,0", Tool.Esc }),
                ("rotate esc", new[] { "ROTATE", "ALL", "", "0,0", "C", Tool.Esc }),
                ("insert esc", new[] { "-INSERT", file, Tool.Esc }),
                ("insert scale esc", new[] { "-INSERT", file, "0,0", Tool.Esc }),
                ("wblock no folder", new[] { "-WBLOCK", Path.Combine(folder, "no", "b.dwg"), "", "0,0", "ALL", "" }),
                ("wblock esc", new[] { "-WBLOCK", Path.Combine(folder, "b.dwg"), "", "0,0", Tool.Esc }),
                ("block esc", new[] { "-BLOCK", "B1", "0,0", Tool.Esc }),
            };
            var wrong = new List<string>();

            foreach ((string name, string[] lines) in runs)
            {
                log.Clear();
                Type(lines);

                if (Session.IsRunning)
                {
                    Session.Escape();
                }

                foreach (string family in new[] { "clone", "insert", "wblock" })
                {
                    int begun = log.Count(l => l == family);
                    int ended = log.Count(l => l == family + "Ended");
                    int aborted = log.Count(l => l == family + "Aborted");

                    if (begun != ended + aborted)
                    {
                        wrong.Add(name + ": " + string.Join(" ", log));
                    }
                }
            }

            Assert.Empty(wrong);
        }

        [Fact]
        public void A_handler_of_any_event_is_refused_a_point_and_a_command()
        {
            HostApplicationServices.WorkingDatabase = Db;
            var document = new OpenCAD2D.ApplicationServices.Document(Session);
            List<ObjectId> ids = Lines(1);
            var told = new List<string>();

            void Ask(string where)
            {
                try
                {
                    told.Add(where + " point " + document.Editor.GetPoint("\npoint?").Status);
                }
                catch (Exception refused)
                {
                    told.Add(where + " point " + refused.GetType().Name);
                }

                try
                {
                    document.Editor.Command("_.CIRCLE", new Point3d(0, 0, 0), 5);
                    told.Add(where + " command ran");
                }
                catch (Exception refused)
                {
                    told.Add(where + " command " + refused.GetType().Name);
                }
            }

            var asked = new HashSet<string>();

            void Once(string where)
            {
                if (asked.Add(where))
                {
                    Ask(where);
                }
            }

            LayoutEventHandler created = (s, e) => Once("layout");
            LayoutManager.Current.LayoutCreated += created;
            Db.SystemVariableChanged += (s, e) => Once("variable");
            Db.DeepCloneEnded += (s, e) => Once("clone");
            Db.ObjectOpenedForModify += (s, e) => Once("opening");
            Db.ObjectModified += (s, e) => Once("modified");

            try
            {
                Type("MOVE", "ALL", "", "0,0", "0,5");
                Type("COPY", "ALL", "", "0,0", "0,5", "");
                Type("ORTHOMODE", "1");
                Type("-LAYOUT", "N", "L9");
            }
            finally
            {
                LayoutManager.Current.LayoutCreated -= created;
            }

            Assert.DoesNotContain(told, t => t.EndsWith("ran") || t.EndsWith(" OK") || t.EndsWith(" Cancel"));
            Assert.False(Session.IsRunning);
            Assert.Equal(2, Entities().Count);
        }

        // The drawings of a window that shows none.
        private sealed class FakeHost : ICadDocumentHost
        {
            private readonly List<(CadDocument Document, CadCommandSession Session)> _open = new();
            private CadDocument _active;

            public FakeHost(CadCommandSession first)
            {
                _open.Add((first.Document, first));
                _active = first.Document;
            }

            public List<string> Said { get; } = new();

            public IReadOnlyList<CadDocument> Documents => _open.Select(o => o.Document).ToList();

            public CadDocument ActiveDocument => _active;

            public CadDocument Open(string path)
            {
                Said.Add("open " + path);
                return Add();
            }

            public CadDocument Read(string path)
            {
                Said.Add("read " + path);
                return Add();
            }

            public CadDocument New(string template) => Add();

            private CadDocument Add()
            {
                CadDocument document = CadDocument.From(new DxfDatabase("AC1032"));
                var session = new CadCommandSession(document) { Documents = _open[0].Session.Documents };
                _open.Add((document, session));
                _active = document;
                return document;
            }

            public void Activate(CadDocument document) => _active = document;

            public CadCommandSession SessionOf(CadDocument document) =>
                _open.FirstOrDefault(o => ReferenceEquals(o.Document, document)).Session;

            public void Save(CadDocument document) { }

            public void Close(CadDocument document)
            {
                // As the window does before it lets a drawing go.
                SessionOf(document).Documents.RaiseToBeDestroyed(document);
                _open.RemoveAll(o => ReferenceEquals(o.Document, document));
                _active = _open[0].Document;
            }
        }
    }
}
