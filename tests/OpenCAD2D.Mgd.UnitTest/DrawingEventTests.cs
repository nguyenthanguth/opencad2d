using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The events of a drawing that are not of one write: its records, its copies, inserts, wblocks and references, its
    /// layouts and layer states, and what a handler may do (M29, measured in AutoCAD 2021).
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class DrawingEventTests : Drawings
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("m29").FullName;
        private readonly List<string> _log = new List<string>();

        private string File_(string name) => Path.Combine(_folder, name);

        private List<string> Told()
        {
            var told = _log.ToList();
            _log.Clear();
            return told;
        }

        private void Type(params string[] lines) => Tool.Type(Session, lines);

        private static string Kind(DBObject of) => of.GetType().Name;

        private void Hear(Database db)
        {
            db.ObjectAppended += (s, e) => _log.Add("appended " + Kind(e.DBObject));
            db.ObjectModified += (s, e) => _log.Add("modified " + Kind(e.DBObject));
            db.ObjectErased += (s, e) => _log.Add((e.Erased ? "erased " : "unerased ") + Kind(e.DBObject));
        }

        private static ObjectId Layer(Database db, string name)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var table = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
            var made = new LayerTableRecord { Name = name };
            ObjectId id = table.Add(made);
            tr.AddNewlyCreatedDBObject(made, true);
            tr.Commit();
            return id;
        }

        private ObjectId Door(out ObjectId attribute)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var blocks = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
            var block = new BlockTableRecord { Name = "DOOR" };
            blocks.Add(block);
            tr.AddNewlyCreatedDBObject(block, true);
            Line side = NewLine(0);
            block.AppendEntity(side);
            tr.AddNewlyCreatedDBObject(side, true);
            var insert = new BlockReference(new Point3d(20, 20, 0), block.ObjectId);
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(insert);
            tr.AddNewlyCreatedDBObject(insert, true);
            var number = new AttributeReference(new Point3d(20, 21, 0), "101", "NO", ObjectId.Null);
            insert.AttributeCollection.AppendAttribute(number);
            tr.AddNewlyCreatedDBObject(number, true);
            tr.Commit();
            attribute = number.ObjectId;
            return insert.ObjectId;
        }

        [Fact]
        public void A_drawing_in_the_background_tells_of_its_objects()
        {
            using var side = new Database(true, true);
            Hear(side);
            ObjectId id = Append(side, NewLine(0));
            Assert.Equal(new[] { "modified BlockTableRecord", "appended Line", "modified Line" }, Told());

            Change(side, id, line => line.ColorIndex = 1);
            Assert.Equal(new[] { "modified Line" }, Told());

            using (Transaction tr = side.TransactionManager.StartTransaction())
            {
                tr.GetObject(id, OpenMode.ForWrite).Erase();
                tr.Commit();
            }

            Assert.Equal(new[] { "erased Line" }, Told());

            Layer(side, "Walls");
            Assert.Equal(new[] { "appended LayerTableRecord", "modified LayerTableRecord" }, Told());

            // As AutoCAD 2021, an abort there takes nothing back and tells nothing.
            ObjectId other = Append(side, NewLine(1));
            Told();
            Change(side, other, line => line.ColorIndex = 2, commit: false);
            Assert.Empty(Told());

#pragma warning disable CS0618
            var opened = (Line)other.Open(OpenMode.ForWrite);
#pragma warning restore CS0618
            opened.ColorIndex = 3;
            opened.Close();
            Assert.Equal(new[] { "modified Line" }, Told());
        }

        [Fact]
        public void An_object_opened_for_write_and_left_is_told_modified_to_the_drawing_alone()
        {
            ObjectId id = Append(Db, NewLine(0));
            Hear(Db);
            var closed = new List<ObjectId>();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                DBObject line = tr.GetObject(id, OpenMode.ForRead);
                line.Modified += (s, e) => _log.Add("object modified");
                line.ObjectClosed += (s, e) => closed.Add(e.Id);
                tr.Commit();
            }

            Assert.Empty(Told());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(id, OpenMode.ForWrite);
                tr.Commit();
            }

            Assert.Equal(new[] { "modified Line" }, Told());
            Assert.Equal(new[] { id }, closed);
        }

        [Fact]
        public void A_record_changed_in_place_is_told_modified_by_a_tool_a_command_and_U()
        {
            ObjectId walls = Layer(Db, "Walls");
            var told = new List<string>();
            Db.ObjectModified += (s, e) =>
            {
                if (e.DBObject is LayerTableRecord layer)
                {
                    told.Add(layer.Name + " " + layer.Color.ColorIndex + (layer.IsUndoing ? " undoing" : string.Empty));
                }
            };

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var layer = (LayerTableRecord)tr.GetObject(walls, OpenMode.ForWrite);
                layer.Color = Colors.Color.FromColorIndex(Colors.ColorMethod.ByAci, 3);
                tr.Commit();
            }

            Assert.Equal(new[] { "Walls 3" }, told);
            told.Clear();
            Type("-LAYER", "C", "1", "Walls", "");
            Assert.Equal(new[] { "Walls 1" }, told);
            told.Clear();
            Type("U");
            Assert.Equal(new[] { "Walls 3 undoing" }, told);
        }

        [Fact]
        public void A_handler_of_the_drawing_upgrades_the_object_given_and_one_of_the_object_may_not()
        {
            ObjectId id = Append(Db, NewLine(0));
            bool once = false;
            var flags = new List<string>();
            var refused = new List<ErrorStatus>();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                DBObject line = tr.GetObject(id, OpenMode.ForRead);
                line.Modified += (s, e) =>
                {
                    var self = (DBObject)s;
                    flags.Add("object " + self.IsNotifying + " " + self.IsReallyClosing + " " + self.IsNotifyEnabled);
                    refused.Add(Assert.Throws<Exception>(self.UpgradeOpen).ErrorStatus);
                };
                tr.Commit();
            }

            Db.ObjectModified += (s, e) =>
            {
                DBObject given = e.DBObject;
                flags.Add("drawing " + given.IsNotifying + " " + given.IsReallyClosing);

                if (once)
                {
                    return;
                }

                once = true;
                given.UpgradeOpen();
                ((Entity)given).ColorIndex = 5;
                given.DowngradeOpen();
            };
            Command(() => Change(Db, id, line => line.ColorIndex = 1));

            Assert.Equal(5, Line(Db, id).ColorIndex);
            Assert.All(refused, status => Assert.Equal(ErrorStatus.WasNotifying, status));
            Assert.Equal("object True False False", flags[0]);
            Assert.Equal("drawing False True", flags[1]);

            // What the handler wrote is of the edit's own step.
            Assert.True(Document.Undo());
            Assert.Equal(256, Line(Db, id).ColorIndex);
        }

        [Fact]
        public void The_extended_data_written_is_told_before_the_change()
        {
            ObjectId id = Append(Db, NewLine(0));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var apps = (RegAppTable)tr.GetObject(Db.RegAppTableId, OpenMode.ForWrite);
                var app = new RegAppTableRecord { Name = "M29" };
                apps.Add(app);
                tr.AddNewlyCreatedDBObject(app, true);
                DBObject line = tr.GetObject(id, OpenMode.ForRead);
                line.ModifiedXData += (s, e) => _log.Add("xdata");
                line.Modified += (s, e) => _log.Add("modified");
                tr.Commit();
            }

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var line = (Line)tr.GetObject(id, OpenMode.ForWrite);
                line.XData = new ResultBuffer(new TypedValue(1001, "M29"), new TypedValue(1000, "a"));
                tr.Commit();
            }

            Assert.Equal(new[] { "xdata", "modified" }, Told());
            Change(Db, id, line => line.ColorIndex = 1);
            Assert.Equal(new[] { "modified" }, Told());
        }

        [Fact]
        public void An_attribute_changed_is_told_as_a_sub_object_of_its_block_reference()
        {
            ObjectId door = Door(out ObjectId number);
            Hear(Db);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                DBObject insert = tr.GetObject(door, OpenMode.ForRead);
                insert.Modified += (s, e) => _log.Add("insert modified");
                insert.SubObjectModified += (s, e) => _log.Add("sub " + Kind(e.DBObject));
                tr.Commit();
            }

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                ((AttributeReference)tr.GetObject(number, OpenMode.ForWrite)).TextString = "102";
                tr.Commit();
            }

            Assert.Equal(new[] { "modified AttributeReference", "sub AttributeReference" }, Told());

            // A command that moves the reference moves its attribute with it.
            Type("MOVE", "ALL", "", "0,0", "0,5");
            Assert.Contains("sub AttributeReference", _log);
            Assert.Contains("insert modified", _log);
        }

        [Fact]
        public void A_copy_tells_Copied_and_the_deep_clone_events_with_the_pairs()
        {
            ObjectId id = Append(Db, NewLine(0));
            var copies = new List<ObjectId>();
            var pairs = new List<IdPair>();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(id, OpenMode.ForRead).Copied += (s, e) => copies.Add(e.DBObject.ObjectId);
                tr.Commit();
            }

            Db.BeginDeepClone += (s, e) => _log.Add("begin " + e.IdMapping.Cast<IdPair>().Count());
            Db.BeginDeepCloneTranslation += (s, e) =>
            {
                pairs.AddRange(e.IdMapping.Cast<IdPair>());
                _log.Add("translation " + e.IdMapping.DeepCloneContext);
            };
            Db.DeepCloneEnded += (s, e) => _log.Add("ended");

            Type("COPY", "ALL", "", "0,0", "0,5", "");

            Assert.Equal(new[] { "begin 0", "translation Copy", "ended" }, Told());
            IdPair pair = Assert.Single(pairs);
            Assert.Equal(id, pair.Key);
            Assert.Equal(new[] { pair.Value }, copies);

            copies.Clear();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var mapping = new IdMapping();
                var space = Space(tr, Db, OpenMode.ForWrite);
                Db.DeepCloneObjects(new ObjectIdCollection(new[] { id }), space.ObjectId, mapping, false);
                tr.Commit();
                Assert.Equal(new[] { mapping[id].Value }, copies);
            }

            Assert.Equal(new[] { "begin 0", "translation Objects", "ended" }, Told());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var line = (Line)tr.GetObject(id, OpenMode.ForRead);
                copies.Clear();
                using var clone = (DBObject)line.Clone();
                Assert.Single(copies);
                tr.Commit();
            }
        }

        private void HearTransfers(Database db)
        {
            db.BeginInsert += (s, e) => _log.Add("begin insert");
            db.InsertMappingAvailable += (s, e) => _log.Add("insert mapping");
            db.InsertEnded += (s, e) => _log.Add("insert ended");
            db.BeginDeepClone += (s, e) => _log.Add("begin clone");
            db.BeginDeepCloneTranslation += (s, e) => _log.Add("translation");
            db.DeepCloneEnded += (s, e) => _log.Add("clone ended");
            db.WblockNotice += (s, e) => _log.Add("notice");
            db.BeginWblockBlock += (s, e) => _log.Add("wblock block");
            db.BeginWblockEntireDatabase += (s, e) => _log.Add("wblock all");
            db.BeginWblockSelectedObjects += (s, e) => _log.Add("wblock selected " + e.InsertionPoint.X);
            db.WblockEnded += (s, e) => _log.Add("wblock ended");
        }

        [Fact]
        public void Wblock_and_insert_are_told_in_AutoCADs_order_for_commands_and_tools()
        {
            Append(Db, NewLine(0));
            HearTransfers(Db);
            int made = 0;
            EventHandler constructed = (s, e) => made++;
            Database.DatabaseConstructed += constructed;

            try
            {
                string file = File_("part.dwg");
                Type("-WBLOCK", file, "", "0,0", "ALL", "");
                Assert.Equal(
                    new[]
                    {
                        "notice",
                        "begin clone",
                        "wblock selected 0",
                        "translation",
                        "clone ended",
                        "wblock ended",
                    },
                    Told()
                );
                Type("U");
                Told();

                Type("-INSERT", file, "3,3", "1", "1", "0");
                Assert.Equal(
                    new[]
                    {
                        "begin insert",
                        "begin clone",
                        "insert mapping",
                        "translation",
                        "clone ended",
                        "insert ended",
                    },
                    Told()
                );

                made = 0;
                using (Database whole = Db.Wblock())
                {
                    Assert.Equal(new[] { "notice" }, Told());
                    Assert.Equal(1, made);
                    Db.Insert("WHOLE", whole, false);
                    Assert.Equal(
                        new[]
                        {
                            "begin insert",
                            "begin clone",
                            "insert mapping",
                            "translation",
                            "clone ended",
                            "insert ended",
                        },
                        Told()
                    );
                }
            }
            finally
            {
                Database.DatabaseConstructed -= constructed;
            }
        }

        [Fact]
        public void A_DXF_written_or_read_a_drawing_read_and_one_let_go_are_told()
        {
            Db.BeginDxfOut += (s, e) => _log.Add("begin dxfout");
            Db.DxfOutComplete += (s, e) => _log.Add("dxfout");
            Type("DXFOUT", File_("copy.dxf"), "16");
            Assert.Equal(new[] { "begin dxfout", "dxfout" }, Told());
            Db.DxfOut(File_("tool.dxf"), 16, DwgVersion.Current);
            Assert.Equal(new[] { "begin dxfout", "dxfout" }, Told());

            using (var side = new Database(true, true))
            {
                side.SaveAs(File_("side.dwg"), DwgVersion.Current);
            }

            var read = new Database(false, true);
            read.BeginDxfIn += (s, e) => _log.Add("begin dxfin");
            read.DxfInComplete += (s, e) => _log.Add("dxfin");
            read.DwgFileOpened += (s, e) => _log.Add("opened " + Path.GetFileName(e.FileName));
            read.DatabaseToBeDestroyed += (s, e) => _log.Add("going");
            read.Disposed += (s, e) => _log.Add("gone");
            read.DxfIn(File_("tool.dxf"), null);
            Assert.Equal(new[] { "begin dxfin", "dxfin" }, Told());
            read.Dispose();
            Assert.Equal(new[] { "going", "gone" }, Told());

            var opened = new Database(false, true);
            opened.DwgFileOpened += (s, e) => _log.Add("opened " + Path.GetFileName(e.FileName));
            opened.ReadDwgFile(File_("side.dwg"), FileOpenMode.OpenForReadAndAllShare, true, null);
            Assert.Equal(new[] { "opened side.dwg" }, Told());
            opened.Dispose();
        }

        [Fact]
        public void A_variable_given_another_value_is_told_to_the_drawing()
        {
            Db.SystemVariableWillChange += (s, e) => _log.Add("will " + e.Name);
            Db.SystemVariableChanged += (s, e) => _log.Add("did " + e.Name);
            Type("LTSCALE", "2.5");
            Assert.Equal(new[] { "will LTSCALE", "did LTSCALE" }, Told());
        }

        [Fact]
        public void An_external_reference_attached_reloaded_unloaded_and_detached_is_told()
        {
            string file = File_("grid.dwg");

            using (var side = new Database(true, true))
            {
                Append(side, NewLine(0));
                side.SaveAs(file, DwgVersion.Current);
            }

            Db.XrefSubCommandStart += (s, e) => _log.Add("start " + e.xrefOp + " " + string.Join(",", e.btrNames));
            Db.XrefBeginAttached += (s, e) => _log.Add("attach " + Path.GetFileName(e.FileName));
            Db.BeginDeepClone += (s, e) => _log.Add("clone " + e.IdMapping.DeepCloneContext);
            Db.DeepCloneEnded += (s, e) => _log.Add("clone ended");
            Db.XrefBeginOtherAttached += (s, e) => _log.Add("other");
            Db.XrefAttachEnded += (s, e) => _log.Add("attached");
            Db.XrefSubCommandEnd += (s, e) => _log.Add("end " + e.xrefOp + " " + e.btrIds.Count);

            Type("-XREF", "A", file, "0,0", "1", "1", "0");
            Assert.Equal(
                new[]
                {
                    "start XrefAttachOperation grid",
                    "attach grid.dwg",
                    "clone SymbolTableMerge",
                    "clone ended",
                    "other",
                    "attached",
                    "end XrefAttachOperation 0",
                },
                Told()
            );
            Type("-XREF", "R", "*");
            Assert.Contains("start XrefReloadOperation grid", _log);
            Assert.Contains("end XrefReloadOperation 1", _log);
            Told();
            Type("-XREF", "D", "*");
            Assert.Equal(new[] { "start XrefDetachOperation grid", "end XrefDetachOperation 1" }, Told());
        }

        private void HearLayouts(LayoutManager layouts)
        {
            layouts.LayoutCreated += Created;
            layouts.LayoutToBeRenamed += Renaming;
            layouts.LayoutRenamed += Renamed;
            layouts.LayoutToBeCopied += Copying;
            layouts.LayoutCopied += Copied;
            layouts.LayoutToBeRemoved += Removing;
            layouts.LayoutRemoved += Removed;
            layouts.LayoutSwitched += Switched;
        }

        private void DeafToLayouts(LayoutManager layouts)
        {
            layouts.LayoutCreated -= Created;
            layouts.LayoutToBeRenamed -= Renaming;
            layouts.LayoutRenamed -= Renamed;
            layouts.LayoutToBeCopied -= Copying;
            layouts.LayoutCopied -= Copied;
            layouts.LayoutToBeRemoved -= Removing;
            layouts.LayoutRemoved -= Removed;
            layouts.LayoutSwitched -= Switched;
        }

        private void Created(object s, LayoutEventArgs e) => _log.Add("created " + e.Name);

        private void Renaming(object s, LayoutRenamedEventArgs e) => _log.Add("renaming " + e.Name + " " + e.NewName);

        private void Renamed(object s, LayoutRenamedEventArgs e) => _log.Add("renamed " + e.Name + " " + e.NewName);

        private void Copying(object s, LayoutEventArgs e) => _log.Add("copying " + e.Name);

        private void Copied(object s, LayoutCopiedEventArgs e) => _log.Add("copied " + e.Name + " " + e.NewName);

        private void Removing(object s, LayoutEventArgs e) => _log.Add("removing " + e.Name);

        private void Removed(object s, LayoutEventArgs e) => _log.Add("removed " + e.Name);

        private void Switched(object s, LayoutEventArgs e) => _log.Add("switched " + e.Name);

        [Fact]
        public void The_layouts_are_told_by_the_commands_and_by_a_tool()
        {
            HostApplicationServices.WorkingDatabase = Db;
            LayoutManager layouts = LayoutManager.Current;
            HearLayouts(layouts);

            try
            {
                Type("-LAYOUT", "N", "L9");
                Assert.Equal(new[] { "created L9" }, Told());
                Type("-LAYOUT", "R", "L9", "L10");
                Assert.Equal(new[] { "renaming L9 L10", "renamed L9 L10" }, Told());
                Type("-LAYOUT", "C", "L10", "L11");
                Assert.Equal(new[] { "copying L10", "copied L10 L11" }, Told());
                Type("-LAYOUT", "S", "L11");
                Assert.Equal(new[] { "switched L11" }, Told());
                Type("TILEMODE", "1");
                Assert.Equal(new[] { "switched Model" }, Told());
                Type("-LAYOUT", "D", "L11");
                Assert.Equal(new[] { "removing L11", "removed L11" }, Told());

                layouts.CreateLayout("A1");
                Assert.Equal(new[] { "created A1" }, Told());
                layouts.RenameLayout("A1", "A2");
                Assert.Equal(new[] { "renaming A1 A2", "renamed A1 A2" }, Told());
                layouts.CopyLayout("A2", "A3");
                Assert.Equal(new[] { "copying A2", "copied A2 A3" }, Told());
                layouts.CurrentLayout = "A3";
                Assert.Equal(new[] { "switched A3" }, Told());
                layouts.DeleteLayout("A3");
                Assert.Contains("removing A3", _log);
                Assert.Contains("removed A3", _log);
                Told();
                Assert.Throws<Exception>(() => layouts.CreateLayout("A2"));
                Assert.Empty(Told());
            }
            finally
            {
                DeafToLayouts(layouts);
            }
        }

        [Fact]
        public void The_layer_states_are_told_by_the_commands_and_by_a_tool()
        {
            Layer(Db, "Walls");
            var states = new LayerStateManager(Db);
            states.LayerStateCreated += (s, e) => _log.Add("created " + e.Name);
            states.LayerStateToBeRenamed += (s, e) => _log.Add("renaming " + e.Name + " " + e.NewName);
            states.LayerStateRenamed += (s, e) => _log.Add("renamed " + e.Name + " " + e.NewName);
            states.LayerStateToBeRestored += (s, e) => _log.Add("restoring " + e.Name);
            states.LayerStateRestored += (s, e) => _log.Add("restored " + e.Name);
            states.LayerStateToBeDeleted += (s, e) => _log.Add("deleting " + e.Name);
            states.LayerStateDeleted += (s, e) => _log.Add("deleted " + e.Name);

            Type("-LAYER", "A", "S", "ST1", "", "", "");
            Assert.Equal(new[] { "created ST1" }, Told());
            Type("-LAYER", "A", "R", "ST1", "", "");
            Assert.Equal(new[] { "restoring ST1", "restored ST1" }, Told());
            Type("-LAYER", "A", "N", "ST1", "ST2", "", "");
            Assert.Equal(new[] { "renaming ST1 ST2", "renamed ST1 ST2" }, Told());
            Type("-LAYER", "A", "D", "ST2", "", "");
            Assert.Equal(new[] { "deleting ST2", "deleted ST2" }, Told());

            states.SaveLayerState("S1", LayerStateMasks.On, ObjectId.Null);
            Assert.Equal(new[] { "created S1" }, Told());
            states.RenameLayerState("S1", "S2");
            Assert.Equal(new[] { "renaming S1 S2", "renamed S1 S2" }, Told());
            states.RestoreLayerState("S2", ObjectId.Null, 0, LayerStateMasks.On);
            Assert.Equal(new[] { "restoring S2", "restored S2" }, Told());
            states.DeleteLayerState("S2");
            Assert.Equal(new[] { "deleting S2", "deleted S2" }, Told());
        }

        [Fact]
        public void A_handler_that_throws_during_U_stops_nothing()
        {
            ObjectId id = Append(Db, NewLine(0));
            Type("MOVE", "ALL", "", "0,0", "0,5");
            Db.ObjectModified += (s, e) => throw new InvalidOperationException("boom");
            int second = 0;
            Db.ObjectModified += (s, e) => second++;
            Type("U");
            Assert.Equal(1, second);
            Assert.Equal(0, Line(Db, id).StartPoint.Y);
        }

        [Fact]
        public void A_handler_of_ObjectOpenedForModify_that_writes_another_is_of_the_edits_step()
        {
            ObjectId moved = Append(Db, NewLine(0));
            ObjectId noted = Append(Db, NewLine(30));
            string failed = null;
            Db.ObjectOpenedForModify += (s, e) =>
            {
                if (e.DBObject.ObjectId == moved)
                {
                    try
                    {
                        using Transaction tr = Db.TransactionManager.StartOpenCloseTransaction();
                        ((Line)tr.GetObject(noted, OpenMode.ForWrite)).ColorIndex = 1;
                        tr.Commit();
                    }
                    catch (System.Exception refused)
                    {
                        failed = refused.ToString();
                    }
                }
            };

            // A command's edit, and an edit outside any command, as the Properties palette makes.
            Type("MOVE", "ALL", "", "0,0", "0,5");
            Assert.Null(failed);
            Assert.Equal(1, Line(Db, noted).ColorIndex);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void What_a_handler_writes_for_an_edit_outside_a_command_is_one_U_with_it(bool atTheOpening)
        {
            ObjectId edited = Append(Db, NewLine(0));
            ObjectId noted = Append(Db, NewLine(30));
            Action write = () =>
            {
                using Transaction tr = Db.TransactionManager.StartOpenCloseTransaction();
                ((Line)tr.GetObject(noted, OpenMode.ForWrite)).ColorIndex = 1;
                tr.Commit();
            };
            bool done = false;
            ObjectEventHandler handler = (s, e) =>
            {
                if (e.DBObject.ObjectId == edited && !done)
                {
                    done = true;
                    write();
                }
            };

            if (atTheOpening)
            {
                Db.ObjectOpenedForModify += handler;
            }
            else
            {
                Db.ObjectModified += handler;
            }

            // As the Properties palette and a grip make an edit: with no command around it.
            string handle = edited.Handle.ToString();
            CadEditResult result = Document.ApplyEdit(
                "PROPERTIES",
                new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle) },
                scope =>
                    Document.Database.ModelSpace.Single(x => x.Handle == handle).Color =
                        GeometryHelper.Dxf.DxfColor.FromColorIndex(GeometryHelper.Dxf.DxfColorMethod.ByAci, 3)
            );
            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(3, Line(Db, edited).ColorIndex);
            Assert.Equal(1, Line(Db, noted).ColorIndex);

            Assert.True(Document.Undo());
            Assert.Equal(256, Line(Db, edited).ColorIndex);
            Assert.Equal(256, Line(Db, noted).ColorIndex);
        }

        [Fact]
        public void A_handler_sends_a_command_that_runs_once_the_running_one_ends()
        {
            var document = new OpenCAD2D.ApplicationServices.Document(Session);
            Append(Db, NewLine(0));
            bool sent = false;
            Db.ObjectModified += (s, e) =>
            {
                if (!sent)
                {
                    sent = true;
                    document.SendStringToExecute("_.CIRCLE 0,0 5 ", true, false, false);
                }
            };

            Type("MOVE", "ALL", "", "0,0", "0,5");

            Assert.Equal(new[] { "LINE", "CIRCLE" }, Entities());
        }

        [Fact]
        public void A_handler_that_asks_a_point_or_runs_a_command_is_refused_and_the_edit_stands()
        {
            var document = new OpenCAD2D.ApplicationServices.Document(Session);
            var told = new List<string>();
            bool once = false;
            Db.ObjectAppended += (s, e) =>
            {
                if (once)
                {
                    return;
                }

                once = true;

                try
                {
                    told.Add("point " + document.Editor.GetPoint("\npoint?").Status);
                }
                catch (System.Exception refused)
                {
                    told.Add("point " + refused.GetType().Name);
                }

                try
                {
                    document.Editor.Command("_.CIRCLE", new Point3d(0, 0, 0), 5);
                    told.Add("command ran");
                }
                catch (System.Exception refused)
                {
                    told.Add("command " + refused.GetType().Name);
                }
            };

            Type("LINE", "0,0", "10,0", "");

            Assert.Equal(new[] { "point InvalidOperationException", "command Exception" }, told);
            Assert.Contains("LINE", Entities());
        }

        [Fact]
        public void A_handler_of_the_drawing_may_start_a_transaction_and_read_and_write()
        {
            ObjectId noted = Append(Db, NewLine(30));
            bool once = false;
            Db.ObjectAppended += (s, e) =>
            {
                if (once)
                {
                    return;
                }

                once = true;
                using Transaction tr = Db.TransactionManager.StartTransaction();
                ((Line)tr.GetObject(noted, OpenMode.ForWrite)).ColorIndex = 2;
                tr.Commit();
            };

            // AutoCAD 2021 fails here (a NullReferenceException out of Commit); here the write is made.
            Append(Db, NewLine(0));

            Assert.Equal(2, Line(Db, noted).ColorIndex);
        }
    }
}
